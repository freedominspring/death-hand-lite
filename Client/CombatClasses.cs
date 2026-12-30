using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Threading;

namespace DeadSignalNative
{
    internal sealed partial class GameForm
    {
        private string classMode = "horde_survival";
        private int classSlot = 1, classWeaponSlot = 1, classPerkSlot;
        private bool classPlayerTwo, classSaveBusy;
        private CombatClass classDraft;
        private NativeMenuPage classReturnPage;
        private readonly CombatClass[] deployedClasses = new CombatClass[2];
        private DateTime nextCombatLiveSync;
        private bool combatLiveSyncBusy;
        private static readonly string[] ClassPerkIds = { "quick_hands", "steady_aim", "endurance", "blast_shield" };
        private static readonly string[] ClassPerkNames = { "Quick Hands", "Steady Aim", "Endurance", "Blast Shield" };
        private static readonly int[] ClassPerkUnlocks = { 1, 5, 12, 20 };

        private Profile ClassOwner { get { return classPlayerTwo && splitSecondProfile != null ? splitSecondProfile : profile; } }
        private string ClassMap { get { return CurrentMap().Id; } }
        private CombatProgression ClassProgress(Profile owner) { return owner.CombatProgressFor(ClientOfflineProgressionAllowed()); }
        private bool IsClassPage(NativeMenuPage page)
        {
            return page == NativeMenuPage.Classes || page == NativeMenuPage.ClassEditor || page == NativeMenuPage.ClassWeapon
                || page == NativeMenuPage.ClassPerk || page == NativeMenuPage.ClassSight;
        }

        private CombatClass SelectedCombatClass(Profile owner, string mode, string map)
        {
            if (owner == null) return null;
            CombatProgression progress = ClassProgress(owner);
            string id;
            if (!progress.Selected.TryGetValue(mode + ":" + map, out id)) return null;
            foreach (CombatClass c in progress.Classes)
                if (c.Id == id && c.Mode == mode && c.MapId == map) return c;
            return null;
        }

        private int ClassWeaponIndex(string id, Weapon[] inventory)
        {
            if (inventory != null) for (int i = 0; i < inventory.Length; i++)
                if (inventory[i] != null && inventory[i].Id == id) return i;
            return -1;
        }

        private bool ClassWeaponUnlocked(int index, Profile owner)
        {
            return index >= 0 && index < weapons.Length && owner.DisplayLevel >= DeathmatchWeaponUnlockLevel(index);
        }

        private CombatClass DefaultCombatClass(Profile owner, string mode, string map, string id)
        {
            int sidearm = 0, primary = Math.Min(1, weapons.Length - 1);
            for (int i = 0; i < weapons.Length; i++) if (IsDeathmatchPistolIndex(i) && ClassWeaponUnlocked(i, owner)) { sidearm = i; break; }
            for (int i = 0; i < weapons.Length; i++) if (!IsDeathmatchPistolIndex(i) && ClassWeaponUnlocked(i, owner)) { primary = i; break; }
            return new CombatClass { Id = id, Name = "Class " + id, Mode = mode, MapId = map,
                PrimaryId = weapons[primary].Id, SidearmId = weapons[sidearm].Id, PerkIds = new string[0], RedDotWeaponIds = new string[0] };
        }

        private void OpenCombatClasses(NativeMenuPage from)
        {
            classReturnPage = from;
            classMode = deathmatchActive || pendingGameMode == DeathmatchGameMode ? DeathmatchGameMode : HordeGameMode;
            classPlayerTwo = false;
            menuPage = NativeMenuPage.Classes; menuIndex = 0;
            if (!running)
            {
                if (classMode == DeathmatchGameMode) PrepareDeathmatchArsenal();
                else LoadContentForCurrentMap();
            }
            menuStatus = running ? "Saved changes apply on your next deployment." : "Choose a class to customize.";
            if (!ClientOfflineProgressionAllowed()) RefreshCombatProgress(ClassOwner);
        }

        private void RefreshCombatProgress(Profile owner)
        {
            string identity = owner.ProfileId;
            ThreadPool.QueueUserWorkItem(delegate {
                NativeServerClient client = new NativeServerClient(owner);
                NativeServerResult result = client.FetchCombatProgression();
                RunOnUi(delegate {
                    if (result.Ok && client.ApplyCombatProgressResponse(result.ProfileResponse)) owner.Save();
                    if (result.Ok) SyncCombatClassPreview(owner);
                    if (ClassOwner.ProfileId != identity || !IsClassPage(menuPage)) return;
                    if (!result.Ok) menuStatus = "Class sync failed: " + result.Error;
                    InvalidateMenuHitTargets(); Invalidate();
                });
            });
        }

        private void UpdateLiveCombatProgress()
        {
            if (!running || gameOver || !onlineReady || ClientOfflineProgressionAllowed() || IsExplorationSmp()
                || combatLiveSyncBusy || DateTime.UtcNow < nextCombatLiveSync) return;
            List<Profile> owners = new List<Profile>();
            if (!NetworkMatchActive && !string.IsNullOrEmpty(currentRunId)) owners.Add(profile);
            if (splitScreenActive && splitSecondProfile != null && !string.IsNullOrEmpty(splitCombatRunId)) owners.Add(splitSecondProfile);
            if (owners.Count == 0) return;
            combatLiveSyncBusy = true; nextCombatLiveSync = DateTime.UtcNow.AddSeconds(3);
            string run = currentRunId;
            ThreadPool.QueueUserWorkItem(delegate {
                bool failed = false;
                try
                {
                    foreach (Profile owner in owners)
                    {
                        NativeServerClient client = new NativeServerClient(owner);
                        NativeServerResult result = client.FetchCombatProgression();
                        if (!result.Ok) failed = true;
                        RunOnUi(delegate {
                            if (running && currentRunId == run && result.Ok) client.ApplyCombatProgressResponse(result.ProfileResponse);
                        });
                    }
                }
                catch (Exception) { failed = true; }
                finally
                {
                    RunOnUi(delegate {
                        combatLiveSyncBusy = false;
                        if (failed) nextCombatLiveSync = DateTime.UtcNow.AddSeconds(10);
                    });
                }
            });
        }

        private string ClassPerkEffect(string id, Profile owner)
        {
            int xp; ClassProgress(owner).PerkXp.TryGetValue(id, out xp);
            int level = CombatProgressionRules.PerkLevel(xp);
            double percent = id == "quick_hands" || id == "steady_aim" ? 8 + level - 1 : 10 + 1.5 * (level - 1);
            string effect = id == "quick_hands" ? "reload time" : id == "steady_aim" ? "spread" : id == "endurance" ? "sprint drain" : "explosion damage";
            return effect + " -" + percent.ToString("0.#", CultureInfo.InvariantCulture) + "%";
        }

        private string[] CombatClassMenuItems()
        {
            if (menuPage == NativeMenuPage.Classes)
            {
                List<string> rows = new List<string>();
                rows.Add("Mode: " + (classMode == DeathmatchGameMode ? "Deathmatch" : "Zombies"));
                rows.Add("Player: " + ClassOwner.Username);
                CombatClass selected = SelectedCombatClass(ClassOwner, classMode, ClassMap);
                for (int slot = 1; slot <= 5; slot++) rows.Add((selected != null && selected.Id == slot.ToString() ? "Active " : "Edit ") + "Class " + slot);
                rows.Add("Back"); return rows.ToArray();
            }
            if (classDraft == null) return new[] { "Back" };
            if (menuPage == NativeMenuPage.ClassEditor)
                return new[] { "Primary: " + ClassWeaponName(classDraft.PrimaryId), "Sidearm: " + ClassWeaponName(classDraft.SidearmId),
                    "Perk 1: " + ClassPerkName(classDraft.PerkIds.Length > 0 ? classDraft.PerkIds[0] : ""),
                    "Perk 2: " + (ClassOwner.DisplayLevel < 10 ? "Locked Lv 10" : ClassPerkName(classDraft.PerkIds.Length > 1 ? classDraft.PerkIds[1] : "")),
                    "Red-dot sights", "Save & Equip Class", "Back" };
            if (menuPage == NativeMenuPage.ClassWeapon)
            {
                List<string> rows = new List<string>();
                foreach (int i in ClassChoices()) rows.Add((ClassWeaponUnlocked(i, ClassOwner) ? "" : "Locked Lv " + DeathmatchWeaponUnlockLevel(i) + ": ") + weapons[i].Name);
                rows.Add("Back"); return rows.ToArray();
            }
            if (menuPage == NativeMenuPage.ClassPerk)
            {
                List<string> rows = new List<string> { "No perk" };
                for (int i = 0; i < ClassPerkIds.Length; i++) rows.Add((ClassOwner.DisplayLevel < ClassPerkUnlocks[i] ? "Locked Lv " + ClassPerkUnlocks[i] + ": " : "") + ClassPerkNames[i] + " / " + ClassPerkEffect(ClassPerkIds[i], ClassOwner));
                rows.Add("Back"); return rows.ToArray();
            }
            List<string> sights = new List<string>();
            foreach (string id in new[] { classDraft.PrimaryId, classDraft.SidearmId })
                sights.Add(ClassWeaponName(id) + ": " + (!CombatProgressionRules.CanMountRedDot(id) ? "Fixed sights" : CombatWeaponLevel(ClassOwner, id) < 3 ? "Unlocks weapon Lv 3" : Array.IndexOf(classDraft.RedDotWeaponIds, id) >= 0 ? "Red Dot" : "Iron Sights"));
            sights.Add("Back"); return sights.ToArray();
        }

        private List<int> ClassChoices()
        {
            var indices = new List<int>();
            for (int i=0; i<weapons.Length; ++i)
                if ((classMode == DeathmatchGameMode || MultiplayerArmory.Find(weapons[i].Id) == null)
                    && IsDeathmatchPistolIndex(i) == (classWeaponSlot == 1)) indices.Add(i);
            indices.Sort(delegate(int a, int b) {
                int cmp = DeathmatchWeaponUnlockLevel(a).CompareTo(DeathmatchWeaponUnlockLevel(b));
                return cmp == 0 ? a.CompareTo(b) : cmp;
            });
            return indices;
        }

        private string ClassWeaponName(string id)
        {
            int index = ClassWeaponIndex(id, weapons); return index < 0 ? id : weapons[index].Name;
        }

        private static string ClassPerkName(string id)
        {
            int index = Array.IndexOf(ClassPerkIds, id); return index < 0 ? "None" : ClassPerkNames[index];
        }

        private void SelectCombatClassItem(string item)
        {
            if (classSaveBusy) { menuStatus = "Saving class..."; return; }
            if (menuPage == NativeMenuPage.Classes)
            {
                if (menuIndex == 0)
                {
                    if (running) { menuStatus = "Finish the match before changing class modes."; return; }
                    classMode = classMode == DeathmatchGameMode ? HordeGameMode : DeathmatchGameMode;
                    LoadContentForCurrentMap();
                    if (classMode == DeathmatchGameMode) PrepareDeathmatchArsenal();
                }
                else if (menuIndex == 1)
                {
                    if (splitSecondProfile == null) { menuStatus = "Choose a second profile in Split Screen first."; return; }
                    classPlayerTwo = !classPlayerTwo;
                    if (!ClientOfflineProgressionAllowed()) RefreshCombatProgress(ClassOwner);
                }
                else if (menuIndex >= 2 && menuIndex < 7)
                {
                    classSlot = menuIndex - 1;
                    classDraft = DefaultCombatClass(ClassOwner, classMode, ClassMap, classSlot.ToString(CultureInfo.InvariantCulture));
                    foreach (CombatClass saved in ClassProgress(ClassOwner).Classes)
                        if (saved.Id == classDraft.Id && saved.Mode == classMode && saved.MapId == ClassMap) classDraft = CombatClass.FromPayload(saved.ToPayload());
                    menuPage = NativeMenuPage.ClassEditor; menuIndex = 0;
                }
                return;
            }
            if (menuPage == NativeMenuPage.ClassEditor)
            {
                if (menuIndex < 2) { classWeaponSlot = menuIndex; menuPage = NativeMenuPage.ClassWeapon; menuIndex = 0; }
                else if (menuIndex < 4)
                {
                    if (menuIndex == 3 && ClassOwner.DisplayLevel < 10) { menuStatus = "Second perk slot unlocks at player level 10."; return; }
                    classPerkSlot = menuIndex - 2; menuPage = NativeMenuPage.ClassPerk; menuIndex = 0;
                }
                else if (menuIndex == 4) { menuPage = NativeMenuPage.ClassSight; menuIndex = 0; }
                else if (menuIndex == 5) SaveCombatClassDraft();
                return;
            }
            if (menuPage == NativeMenuPage.ClassWeapon)
            {
                List<int> choices = ClassChoices();
                if (menuIndex < 0 || menuIndex >= choices.Count) { menuPage = NativeMenuPage.ClassEditor; menuIndex = classWeaponSlot; return; }
                int index = choices[menuIndex];
                Weapon chosen = weapons[index];
                if (!ClassWeaponUnlocked(index, ClassOwner)) { menuStatus = "Unlocks at player level " + DeathmatchWeaponUnlockLevel(index); return; }
                if (classWeaponSlot == 1) classDraft.SidearmId = chosen.Id; else classDraft.PrimaryId = chosen.Id;
                classDraft.RedDotWeaponIds = Array.FindAll(classDraft.RedDotWeaponIds,
                    id => id == classDraft.PrimaryId || id == classDraft.SidearmId);
                menuPage = NativeMenuPage.ClassEditor; menuIndex = classWeaponSlot; return;
            }
            if (menuPage == NativeMenuPage.ClassPerk)
            {
                string id = menuIndex == 0 ? "" : ClassPerkIds[Math.Min(3, menuIndex - 1)];
                if (menuIndex > 0 && ClassOwner.DisplayLevel < ClassPerkUnlocks[menuIndex - 1]) { menuStatus = "Perk is still locked."; return; }
                string[] ids = new string[2];
                Array.Copy(classDraft.PerkIds, ids, Math.Min(2, classDraft.PerkIds.Length));
                if (!string.IsNullOrEmpty(id) && ids[1 - classPerkSlot] == id) { menuStatus = "Choose two different perks."; return; }
                ids[classPerkSlot] = id;
                List<string> equipped = new List<string>(); foreach (string perk in ids) if (!string.IsNullOrEmpty(perk)) equipped.Add(perk);
                classDraft.PerkIds = equipped.ToArray(); menuPage = NativeMenuPage.ClassEditor; menuIndex = classPerkSlot + 2; return;
            }
            if (menuPage == NativeMenuPage.ClassSight && menuIndex < 2)
            {
                string id = menuIndex == 0 ? classDraft.PrimaryId : classDraft.SidearmId;
                if (!CombatProgressionRules.CanMountRedDot(id)) { menuStatus = "This weapon uses fixed sights."; return; }
                if (CombatWeaponLevel(ClassOwner, id) < 3) { menuStatus = "Red Dot unlocks at weapon level 3. Zombies wall buys can fit it for match points earlier."; return; }
                List<string> ids = new List<string>(classDraft.RedDotWeaponIds);
                if (!ids.Remove(id)) ids.Add(id); classDraft.RedDotWeaponIds = ids.ToArray();
            }
        }

        private void SaveCombatClassDraft()
        {
            CombatClass draft = CombatClass.FromPayload(classDraft.ToPayload());
            // Attachments follow the selected weapons, never a stale removed primary.
            List<string> sights = new List<string>();
            foreach (string id in draft.RedDotWeaponIds)
                if ((id == draft.PrimaryId || id == draft.SidearmId) && CombatProgressionRules.CanMountRedDot(id)) sights.Add(id);
            draft.RedDotWeaponIds = sights.ToArray();
            Profile owner = ClassOwner;
            if (ClientOfflineProgressionAllowed())
            {
                CombatProgression progress = ClassProgress(owner);
                string error;
                if (!progress.SaveClass(draft, owner.DisplayLevel, out error)) { menuStatus = error; return; }
                progress.SelectClass(draft.Id, draft.Mode, draft.MapId); owner.Save();
                SyncCombatClassPreview(owner);
                menuStatus = draft.Name + " equipped for your next deployment (private offline)."; return;
            }
            classSaveBusy = true; menuStatus = "Saving class to server...";
            ThreadPool.QueueUserWorkItem(delegate {
                NativeServerClient client = new NativeServerClient(owner);
                NativeServerResult result = client.SaveCombatClass(draft);
                if (result.Ok) result = client.SelectCombatClass(draft.Id, draft.Mode, draft.MapId);
                RunOnUi(delegate {
                    if (result.Ok && client.ApplyCombatProgressResponse(result.ProfileResponse)) owner.Save();
                    if (result.Ok) SyncCombatClassPreview(owner);
                    classSaveBusy = false;
                    if (ClassOwner == owner) menuStatus = result.Ok ? draft.Name + " equipped for your next deployment." : "Class save failed: " + result.Error;
                    InvalidateMenuHitTargets(); Invalidate();
                });
            });
        }

        private bool BackCombatClasses()
        {
            if (!IsClassPage(menuPage)) return false;
            if (menuPage == NativeMenuPage.Classes)
            {
                menuPage = classReturnPage;
                if (!running && ShouldUseDeathmatchCombinedArsenal()) PrepareDeathmatchArsenal();
            }
            else menuPage = menuPage == NativeMenuPage.ClassEditor ? NativeMenuPage.Classes : NativeMenuPage.ClassEditor;
            menuIndex = 0; return true;
        }

        private void SyncCombatClassPreview(Profile owner)
        {
            if (running || owner != profile || classMode != DeathmatchGameMode) return;
            CombatClass selected = SelectedCombatClass(owner, DeathmatchGameMode, CurrentMap().Id);
            if (selected == null) return;
            int primary = ClassWeaponIndex(selected.PrimaryId, weapons), sidearm = ClassWeaponIndex(selected.SidearmId, weapons);
            if (primary >= 0 && sidearm >= 0) { deathmatchWeaponAIndex = primary; deathmatchWeaponBIndex = sidearm; }
        }

        private bool EditActiveClassWeapon(int slot)
        {
            CombatClass selected = SelectedCombatClass(profile, DeathmatchGameMode, CurrentMap().Id);
            if (selected == null) return false;
            OpenCombatClasses(NativeMenuPage.Deathmatch);
            classDraft = selected.DeepClone(); classWeaponSlot = slot;
            menuPage = NativeMenuPage.ClassWeapon; menuIndex = 0;
            return true;
        }

        private int CombatWeaponLevel(Profile owner, string id)
        {
            int xp; ClassProgress(owner).WeaponXp.TryGetValue(id ?? "", out xp);
            return CombatProgressionRules.WeaponLevel(xp);
        }

        private void ApplyNetworkCombatClass(Dictionary<string, object> self)
        {
            Dictionary<string, object> runtime = NetObject(self, "combatRuntime");
            if (runtime == null) return;
            CombatClass selected = CombatClass.FromPayload(NetValue(runtime, "selectedClass"));
            deployedClasses[0] = selected;
            CombatProgression progress = profile.GetOnlineCombatProgress();
            foreach (string field in new[] { "weaponXp", "perkXp" })
            {
                Dictionary<string, object> values = NetObject(runtime, field);
                if (values == null) continue;
                Dictionary<string, int> target = field == "weaponXp" ? progress.WeaponXp : progress.PerkXp;
                foreach (string id in values.Keys) target[id] = Math.Max(0, NetInt(values, id));
            }
        }

        private double CombatPerkStrength(int player, string id)
        {
            CombatClass active = deployedClasses[player == 2 ? 1 : 0];
            if (active == null || Array.IndexOf(active.PerkIds, id) < 0) return 0;
            Profile owner = player == 2 ? splitSecondProfile : profile;
            if (owner == null) return 0;
            int xp; ClassProgress(owner).PerkXp.TryGetValue(id, out xp);
            int level = CombatProgressionRules.PerkLevel(xp);
            return id == "quick_hands" || id == "steady_aim" ? 0.08 + 0.01 * (level - 1) : 0.10 + 0.015 * (level - 1);
        }

        private void DeployCombatClass(Profile owner, Weapon[] inventory, int player, bool applyWeapons)
        {
            if (owner == null || inventory == null || IsExplorationSmp()) return;
            string mode = deathmatchActive ? DeathmatchGameMode : HordeGameMode;
            CombatClass selected = SelectedCombatClass(owner, mode, CurrentMap().Id);
            if (selected != null) selected = CombatClass.FromPayload(selected.ToPayload());
            deployedClasses[player == 2 ? 1 : 0] = selected;
            ApplyDeployedCombatClass(owner, inventory, player, applyWeapons);
        }

        private void ApplyDeployedCombatClass(Profile owner, Weapon[] inventory, int player, bool applyWeapons)
        {
            CombatClass selected = deployedClasses[player == 2 ? 1 : 0];
            if (selected == null || owner == null || inventory == null) return;
            int primary = ClassWeaponIndex(selected.PrimaryId, inventory), sidearm = ClassWeaponIndex(selected.SidearmId, inventory);
            if (applyWeapons && primary >= 0 && sidearm >= 0)
            {
                ApplyDeathmatchLoadoutCore(inventory, primary, sidearm);
                if (player == 2 && splitSecondPlayer != null) splitSecondPlayer.WeaponIndex = primary; else weaponIndex = primary;
            }
            foreach (Weapon w in inventory) w.RedDotEquipped = CombatProgressionRules.CanMountRedDot(w.Id) && Array.IndexOf(selected.RedDotWeaponIds, w.Id) >= 0 && CombatWeaponLevel(owner, w.Id) >= 3;
        }

        private void AwardOfflineCombatKill(string weaponId, bool headshot)
        {
            if (!ClientOfflineProgressionAllowed() || IsExplorationSmp()) return;
            Profile owner = ActiveProgressProfile(); CombatProgression progress = ClassProgress(owner);
            bool weaponKill = CombatProgressionRules.IsWeaponId(weaponId);
            int xp = weaponKill ? progress.GetWeaponXp(weaponId) : 0;
            int before = CombatProgressionRules.WeaponLevel(xp);
            if (weaponKill) progress.AddWeaponXp(weaponId, headshot ? 35 : 25);
            CombatClass active = deployedClasses[ActiveSplitPlayerIndex() == 2 ? 1 : 0];
            if (active != null) foreach (string perk in active.PerkIds)
            { progress.AddPerkXp(perk, 15); }
            int after = weaponKill ? CombatWeaponLevel(owner, weaponId) : 1;
            if (after > before) SetMessage(ClassWeaponName(weaponId) + " weapon level " + after + (after == 3 && CombatProgressionRules.CanMountRedDot(weaponId) ? " / RED DOT UNLOCKED" : ""), 2);
        }

        private int RedDotWallBuyCost(Weapon w) { return 500 + (int)Math.Ceiling(Math.Max(0, w.BuyCost) * 0.25 / 50.0) * 50; }

        private void DrawWallRedDotPrompt(Graphics g, Rectangle rect, double x, double y, Weapon[] inventory)
        {
            if (!WallBuysAllowedInCurrentMode()) return;
            WallBuyDef buy = NearestWallBuyAt(x, y, 1.25);
            if (buy == null || inventory == null || buy.Weapon < 0 || buy.Weapon >= inventory.Length) return;
            Weapon w = inventory[buy.Weapon];
            if (!w.Owned || w.RedDotEquipped || !CombatProgressionRules.CanMountRedDot(w.Id)) return;
            DrawKeyPromptBox(g, rect, PromptInputLabel("wallSight"), PromptInputAssetKey("wallSight"), "Fit Red Dot", RedDotWallBuyCost(w) + " match points", MenuFocus, false);
        }

        private bool BuyWallRedDot()
        {
            if (!running || paused || gameOver || playerHp <= 0 || !WallBuysAllowedInCurrentMode()) return false;
            WallBuyDef buy = NearestWallBuy(1.25);
            if (buy == null || buy.Weapon < 0 || buy.Weapon >= weapons.Length) return false;
            Weapon w = weapons[buy.Weapon];
            if (!w.Owned) { SetMessage("Buy " + w.Name + " first", 1); return true; }
            if (!CombatProgressionRules.CanMountRedDot(w.Id)) { SetMessage("This weapon uses fixed sights", 1); return true; }
            if (w.RedDotEquipped) { SetMessage(w.Name + " red dot already fitted", 1); return true; }
            int cost = RedDotWallBuyCost(w);
            if (points < cost) { SetMessage("Red dot costs " + cost + " points", 1); return true; }
            if (NetworkCoopActive) { CoopQueue(CoopData("type", "redDot", "weaponIndex", buy.Weapon, "availablePoints", points)); SetMessage("Requesting red dot...", 1); return true; }
            points -= cost; w.RedDotEquipped = true;
            IncrementRunCounter(runUpgradesPurchased, w.Name + " red dot");
            SetMessage(w.Name + " red dot fitted", 1.2); audio.Play("powerup"); return true;
        }

        private void DrawCombatClassDetails(Graphics g, Rectangle rect)
        {
            Profile owner = ClassOwner;
            MenuText(g, owner.Username.ToUpperInvariant() + " / " + (classMode == DeathmatchGameMode ? "DEATHMATCH" : "ZOMBIES"), new Rectangle(rect.X, rect.Y, rect.Width, 20), 10, MenuFocus, true);
            MenuText(g, classDraft != null && menuPage != NativeMenuPage.Classes ? classDraft.Name : "CREATE A CLASS", new Rectangle(rect.X, rect.Y + 24, rect.Width, 32), 22, MenuInk, true);
            MenuText(g, CurrentMap().Name + "   /   PLAYER LEVEL " + owner.DisplayLevel, new Rectangle(rect.X, rect.Y + 60, rect.Width, 22), 10, MenuMuted);
            int y = rect.Y + 90;
            if (menuPage == NativeMenuPage.ClassWeapon)
            {
                List<int> choices = ClassChoices();
                if (menuIndex >= 0 && menuIndex < choices.Count)
                {
                    int i = choices[menuIndex];
                    Weapon w = weapons[i];
                    MenuText(g, w.Name, new Rectangle(rect.X,y,rect.Width,36), 18, MenuInk, true);
                    MenuText(g, DeathmatchWeaponSummary(i), new Rectangle(rect.X,y+42,rect.Width,52), 11, MenuMuted, false, true);
                    MenuText(g, "WEAPON LV " + CombatWeaponLevel(owner,w.Id) + " / 20   " +
                        (CombatProgressionRules.CanMountRedDot(w.Id) ? "RED DOT AT LV 3" : "FIXED SIGHTS"),
                        new Rectangle(rect.X,y+98,rect.Width,28), 10, MenuFocus);
                    return;
                }
            }
            CombatClass shown = classDraft != null && menuPage != NativeMenuPage.Classes ? classDraft : SelectedCombatClass(owner, classMode, ClassMap);
            if (shown == null)
            {
                MenuText(g, "Default loadout active", new Rectangle(rect.X, y, rect.Width, 32), 15, MenuInk, true);
                MenuText(g, "Weapon mastery and equipped perks grow through combat. Unlock weapons with your shared player level.", new Rectangle(rect.X, y + 45, rect.Width, 90), 11, MenuMuted, false, true); return;
            }
            foreach (string id in new[] { shown.PrimaryId, shown.SidearmId })
            {
                int level = CombatWeaponLevel(owner, id);
                MenuRule(g, rect.X, y, rect.Width);
                MenuText(g, ClassWeaponName(id), new Rectangle(rect.X, y + 4, rect.Width, 24), 15, MenuInk, true);
                MenuText(g, "WEAPON LV " + level + " / 20   DAMAGE +" + (level - 1) + "%   " + (Array.IndexOf(shown.RedDotWeaponIds, id) >= 0 ? "RED DOT" : "IRON SIGHTS"), new Rectangle(rect.X, y + 29, rect.Width, 20), 9, MenuFocus);
                int xp = ClassProgress(owner).GetWeaponXp(id);
                DrawClassXp(g, new Rectangle(rect.X, y + 53, rect.Width, 4), xp, CombatProgressionRules.WeaponXpForLevel(level), CombatProgressionRules.WeaponXpForLevel(Math.Min(20, level + 1)));
                y += 65;
            }
            for (int i = 0; i < shown.PerkIds.Length; i++)
            {
                int xp; ClassProgress(owner).PerkXp.TryGetValue(shown.PerkIds[i], out xp);
                int level = CombatProgressionRules.PerkLevel(xp);
                MenuText(g, ClassPerkName(shown.PerkIds[i]) + " / LV " + level + " / " + ClassPerkEffect(shown.PerkIds[i], owner), new Rectangle(rect.X, y, rect.Width, 22), 10, MenuInk, true);
                DrawClassXp(g, new Rectangle(rect.X, y + 25, rect.Width, 3), xp, CombatProgressionRules.PerkXpForLevel(level), CombatProgressionRules.PerkXpForLevel(Math.Min(10, level + 1))); y += 34;
            }
        }

        private static void DrawClassXp(Graphics g, Rectangle rect, int xp, int start, int end)
        {
            double ratio = end <= start ? 1 : Math.Max(0, Math.Min(1, (xp - start) / (double)(end - start)));
            using (SolidBrush track = new SolidBrush(Color.FromArgb(59, 64, 65))) g.FillRectangle(track, rect);
            using (SolidBrush fill = new SolidBrush(MenuFocus)) g.FillRectangle(fill, rect.X, rect.Y, (int)(rect.Width * ratio), rect.Height);
        }
    }
}
