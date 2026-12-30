using System;
using System.Collections.Generic;
using System.IO;

namespace DeadSignalNative
{
    internal sealed partial class GameForm
    {
        internal static void RunCombatOnlineSelfTest(string configuration)
        {
            Dictionary<string, object> config = new System.Web.Script.Serialization.JavaScriptSerializer().DeserializeObject(File.ReadAllText(configuration)) as Dictionary<string, object>;
            string previous = Profile.TestDataDirectory;
            Profile.TestDataDirectory = Path.Combine(Path.GetTempPath(), "dead-signal-combat-online-" + Guid.NewGuid().ToString("N"));
            try
            {
                RunAuthorityFixture(delegate(GameForm f) {
                    f.profile.ServerUrl = NetText(config, "serverUrl"); f.profile.ServerCode = NetText(config, "serverCode");
                    f.profile.Username = NetText(config, "username"); f.profile.Token = NetText(config, "token"); f.profile.UserId = NetText(config, "userId");
                    NativeServerResult fetched = f.serverClient.FetchCombatProgression();
                    AuthorityCheck(fetched.Ok, "live progression fetch: " + fetched.Error);
                    f.serverClient.ApplyCombatProgressResponse(fetched.ProfileResponse);
                    f.activeGameMode = f.pendingGameMode = HordeGameMode; f.deathmatchActive = false; f.selectedMapIndex = 0;
                    f.onlineReady = true; f.running = false; f.LoadContentForCurrentMap();
                    CombatClass c = f.DefaultCombatClass(f.profile, HordeGameMode, "bunker", "5"); c.PerkIds = new[] { "quick_hands" };
                    NativeServerResult saved = f.serverClient.SaveCombatClass(c);
                    AuthorityCheck(saved.Ok, "live class save: " + saved.Error);
                    f.serverClient.ApplyCombatProgressResponse(saved.ProfileResponse);
                    AuthorityCheck(f.SelectedCombatClass(f.profile, HordeGameMode, "bunker").Id == "5", "live selected class missing");
                    f.profile.Save();
                    f.splitSecondProfile = new Profile { ProfileId = "online-companion", Username = NetText(config, "guestUsername"),
                        Token = NetText(config, "guestToken"), UserId = NetText(config, "guestUserId"), ServerUrl = f.profile.ServerUrl, ServerCode = f.profile.ServerCode };
                    NativeServerClient guest = new NativeServerClient(f.splitSecondProfile);
                    NativeServerResult initial = guest.FetchCombatProgression();
                    AuthorityCheck(initial.Ok, "live companion fetch"); guest.ApplyCombatProgressResponse(initial.ProfileResponse);
                    int before = f.splitSecondProfile.GetOnlineCombatProgress().GetWeaponXp("bunker_pistol");
                    int perkBefore = f.splitSecondProfile.GetOnlineCombatProgress().GetPerkXp("quick_hands");
                    int p1Before = f.profile.GetOnlineCombatProgress().GetWeaponXp("bunker_pistol");
                    f.splitScreenActive = true; f.StartSplitCombatRun();
                    AuthorityCheck(f.splitCombatRunId.Length > 0, "live companion run missing: " + f.menuStatus);
                    f.splitScreenUpdatingSecondPlayer = true;
                    f.RouteSplitCombatEvent(new NativeWorldEvent { Type = "kill", WeaponId = "bunker_pistol", WeaponIndex = 0,
                        Wave = 1, X = 5.5, Y = 5.5, Category = "rotter" });
                    f.splitScreenUpdatingSecondPlayer = false;
                    using (System.Threading.ManualResetEvent finished = new System.Threading.ManualResetEvent(false))
                    {
                        f.QueueSplitCombatWork(delegate { finished.Set(); });
                        AuthorityCheck(finished.WaitOne(20000), "live companion sync timeout");
                    }
                    fetched = guest.FetchCombatProgression(); guest.ApplyCombatProgressResponse(fetched.ProfileResponse);
                    AuthorityCheck(fetched.Ok && f.splitSecondProfile.GetOnlineCombatProgress().GetWeaponXp("bunker_pistol") == before + 25, "P2 mastery not durably awarded");
                    System.Threading.Thread.Sleep(80);
                    f.splitScreenUpdatingSecondPlayer = true;
                    f.RouteSplitCombatEvent(new NativeWorldEvent { Type = "kill", NoWeaponMastery = true, WeaponIndex = -1,
                        Wave = 1, X = 5.5, Y = 5.5, Category = "rotter" });
                    f.splitScreenUpdatingSecondPlayer = false;
                    using (System.Threading.ManualResetEvent finished = new System.Threading.ManualResetEvent(false))
                    { f.QueueSplitCombatWork(delegate { finished.Set(); }); AuthorityCheck(finished.WaitOne(20000), "companion melee sync timeout"); }
                    fetched = guest.FetchCombatProgression(); guest.ApplyCombatProgressResponse(fetched.ProfileResponse);
                    AuthorityCheck(fetched.Ok && f.splitSecondProfile.GetOnlineCombatProgress().GetWeaponXp("bunker_pistol") == before + 25
                        && f.splitSecondProfile.GetOnlineCombatProgress().GetPerkXp("quick_hands") == perkBefore + 30, "melee credited held gun or lost perk XP");
                    fetched = f.serverClient.FetchCombatProgression(); f.serverClient.ApplyCombatProgressResponse(fetched.ProfileResponse);
                    AuthorityCheck(f.profile.GetOnlineCombatProgress().GetWeaponXp("bunker_pistol") == p1Before, "P2 mastery credited P1");
                    f.splitSecondProfile.GetOnlineCombatProgress().WeaponXp["bunker_pistol"] = before;
                    f.running = true; f.currentRunId = "live-sync-fixture"; f.nextCombatLiveSync = DateTime.MinValue;
                    f.UpdateLiveCombatProgress();
                    AuthorityCheck(f.combatLiveSyncBusy, "live mastery synchronization did not start");
                    DateTime timeout = DateTime.UtcNow.AddSeconds(20);
                    while (f.combatLiveSyncBusy && DateTime.UtcNow < timeout)
                    { System.Windows.Forms.Application.DoEvents(); System.Threading.Thread.Sleep(10); }
                    AuthorityCheck(!f.combatLiveSyncBusy && f.splitSecondProfile.GetOnlineCombatProgress().GetWeaponXp("bunker_pistol") == before + 25,
                        "live synchronization did not apply P2 server mastery");
                    AuthorityCheck(f.profile.GetOnlineCombatProgress().GetWeaponXp("bunker_pistol") == p1Before, "live synchronization crossed profiles");
                    f.running = false;
                    f.splitSecondPlayer = new SplitScreenPlayerState(); f.runStartedAt = DateTime.UtcNow;
                    f.FinishSplitCombatRun(true);
                    using (System.Threading.ManualResetEvent finished = new System.Threading.ManualResetEvent(false))
                    { f.QueueSplitCombatWork(delegate { finished.Set(); }); AuthorityCheck(finished.WaitOne(20000), "companion finish timeout"); }
                    Console.WriteLine(ClientEdition + " compiled client real class endpoints/P2 separate run/mastery isolation PASS");
                });
            }
            finally { Profile.TestDataDirectory = previous; }
        }

        internal static void RunLiteClassTest()
        {
            string old = Profile.TestDataDirectory;
            Profile.TestDataDirectory = Path.Combine(Path.GetTempPath(), "lite-classes-" + Guid.NewGuid().ToString("N"));
            try
            {
                foreach (string map in new[] { "bunker", "colditz" })
                foreach (bool dm in new[] { false, true })
                using (var f = new GameForm(true, Profile.CreateNew("Class Test", ""), deferTestAssets:true, rustHosted:true))
                {
                    TestCombatClassDeployment(f, map, dm);
                    Console.WriteLine("Lite class deploy, perks, mastery, picker and respawn PASS: " + map + " DM=" + dm);
                }
            }
            finally { Profile.TestDataDirectory = old; }
        }

        internal static void RunCombatClassesSelfTest()
        {
            string previous = Profile.TestDataDirectory;
            Profile.TestDataDirectory = Path.Combine(Path.GetTempPath(), "dead-signal-classes-" + Guid.NewGuid().ToString("N"));
            try
            {
                foreach (string map in new[] { "bunker", "colditz" })
                {
                    foreach (bool dm in new[] { false, true })
                        RunAuthorityFixture(delegate(GameForm form) { TestCombatClassDeployment(form, map, dm); });
                    TestCoopWallSights(map);
                }
                Console.WriteLine(ClientEdition + " classes/modes/maps/P2/mastery/perks/respawn/wall sights PASS");
            }
            finally { Profile.TestDataDirectory = previous; }
        }

        private static void TestCombatClassDeployment(GameForm f, string map, bool dm)
        {
            f.online.InLobby = false; f.onlineReady = false; f.audio.Enabled = false;
            f.selectedMapIndex = map == "bunker" ? 0 : 1;
            f.pendingGameMode = f.activeGameMode = dm ? DeathmatchGameMode : HordeGameMode;
            f.deathmatchActive = dm; f.running = false;
            f.LoadContentForCurrentMap(); if (dm) f.PrepareDeathmatchArsenal();
            f.profile.UserId = "class-p1"; f.profile.ServerCode = "TEST01";
            f.profile.TotalXp = Profile.TotalXpForLevel(100); f.profile.Level = 100;
            f.profile.BeginExperiencePreview("", false);
            f.splitSecondProfile = new Profile { ProfileId = "class-p2", UserId = "class-p2", Username = "ClassTwo", ServerCode = "TEST01", ServerUrl = f.profile.ServerUrl,
                TotalXp = Profile.TotalXpForLevel(100), Level = 100 };
            f.splitSecondPlayer = new SplitScreenPlayerState { Username = "ClassTwo", Weapons = Weapon.CreateLoadout(f.content) };
            f.classMode = f.activeGameMode;
            CombatClass one = f.DefaultCombatClass(f.profile, f.activeGameMode, map, "1");
            if (dm)
            {
                f.classDraft = one.DeepClone();
                f.classDraft.RedDotWeaponIds = new[] { one.PrimaryId, one.SidearmId };
                AuthorityCheck(f.weapons.Length == 29 && f.weapons[11].Id == Beacon70.Id, "legacy class indices changed");
                for (int slot = 0; slot < 2; slot++)
                {
                    f.classWeaponSlot = slot;
                    List<int> choices = f.ClassChoices();
                    AuthorityCheck(choices.Count == (slot == 0 ? 23 : 6), "incorrect slot count");
                    int rank = 0;
                    for (int row = 0; row < choices.Count; row++)
                    {
                        int index = choices[row];
                        Weapon w = f.weapons[index];
                        AuthorityCheck(rank <= f.DeathmatchWeaponUnlockLevel(index), "class sort");
                        rank = f.DeathmatchWeaponUnlockLevel(index);
                        f.menuPage = NativeMenuPage.ClassWeapon; f.menuIndex = row;
                        f.SelectCombatClassItem(w.Name);
                        var saved = CombatClass.FromPayload(f.classDraft.ToPayload());
                        AuthorityCheck((slot == 0 ? saved.PrimaryId : saved.SidearmId) == w.Id, "class round trip: " + w.Id);
                        var addition = MultiplayerArmory.Find(w.Id);
                        if (addition != null)
                            AuthorityCheck(rank == addition.Level && CombatProgressionRules.CanMountRedDot(w.Id) == (addition.Pose != 3), "extra rules: " + w.Id);
                    }
                }
            }
            else foreach (Weapon w in f.weapons) AuthorityCheck(MultiplayerArmory.Find(w.Id) == null, "multiplayer item in Horde");
            CombatClass two = one.DeepClone(); two.Id = "2";
            two.PerkIds = new[] { "steady_aim", "endurance" };
            one.PerkIds = new[] { "quick_hands", "blast_shield" };
            for (int i = f.weapons.Length - 1; i >= 0; i--)
                if (!f.IsDeathmatchPistolIndex(i) && f.weapons[i].Id != one.PrimaryId) { two.PrimaryId = f.weapons[i].Id; break; }
            bool offline = f.ClientOfflineProgressionAllowed();
            CombatProgression p1 = f.profile.CombatProgressFor(offline), p2 = f.splitSecondProfile.CombatProgressFor(offline);
            p1.WeaponXp[one.PrimaryId] = 19000; p1.PerkXp["quick_hands"] = 6750;
            one.RedDotWeaponIds = new[] { one.PrimaryId };
            string error;
            AuthorityCheck(p1.SaveClass(one, 100, out error) && p1.SelectClass("1", one.Mode, map), "P1 class save " + error);
            AuthorityCheck(p2.SaveClass(two, 100, out error) && p2.SelectClass("2", two.Mode, map), "P2 class save " + error);
            f.DeployCombatClass(f.profile, f.weapons, 1, true);
            f.DeployCombatClass(f.splitSecondProfile, f.splitSecondPlayer.Weapons, 2, true);
            int primary = f.ClassWeaponIndex(one.PrimaryId, f.weapons);
            AuthorityCheck(f.weapons[primary].Owned && f.weapons[primary].RedDotEquipped, "class primary/optic not applied");
            AuthorityCheck(f.CountOwnedClassWeapons(f.weapons) == 2 && f.CountOwnedClassWeapons(f.splitSecondPlayer.Weapons) == 2, "class must spawn with two weapons");
            AuthorityCheck(f.CombatPerkStrength(1, "quick_hands") > 0.16 && f.CombatPerkStrength(2, "quick_hands") == 0, "P1 perk leaked to P2");
            AuthorityCheck(f.CombatPerkStrength(2, "steady_aim") == 0.08 && f.CombatWeaponLevel(f.splitSecondProfile, one.PrimaryId) == 1, "P2 independent progression");
            double damage = f.WeaponEffectiveDamage(f.weapons[primary]);
            p1.WeaponXp[one.PrimaryId] = 0;
            AuthorityCheck(Math.Abs(damage / f.WeaponEffectiveDamage(f.weapons[primary]) - 1.19) < 0.00001, "mastery damage cap");
            p1.WeaponXp[one.PrimaryId] = 19000;
            f.weapons[primary].Owned = false;
            f.ApplyDeployedCombatClass(f.profile, f.weapons, 1, true);
            AuthorityCheck(f.weapons[primary].Owned && f.weaponIndex == primary, "respawn did not restore class");
            p1.Classes[0].PrimaryId = two.PrimaryId;
            AuthorityCheck(f.deployedClasses[0].PrimaryId == one.PrimaryId, "editing live class changed deployment");
            f.running = true; f.paused = f.gameOver = false; f.playerHp = 100;
            f.RebuildWorldState();
            WallBuyDef buy = f.content.WallBuys[0];
            f.playerX = buy.X; f.playerY = buy.Y;
            f.weapons[buy.Weapon].Owned = true; f.weapons[buy.Weapon].RedDotEquipped = false;
            f.points = 10000;
            bool purchased = f.BuyWallRedDot();
            if (dm) AuthorityCheck(!purchased && f.points == 10000, "deathmatch wall sights enabled");
            else
            {
                AuthorityCheck(purchased && f.points == 10000 - f.RedDotWallBuyCost(f.weapons[buy.Weapon]) && f.weapons[buy.Weapon].RedDotEquipped, "wall sight purchase failed");
                int balance = f.points; f.BuyWallRedDot();
                AuthorityCheck(f.points == balance, "duplicate sight charged twice");
            }
            AuthorityCheck(f.profile.BindingFor("wallSight") == System.Windows.Forms.Keys.H, "default wall sight key");
            f.menuPage = NativeMenuPage.Classes; f.classPlayerTwo = false;
            AuthorityCheck(f.CombatClassMenuItems().Length == 8, "five class slots unavailable");
            f.running = false; f.classDraft = one.DeepClone(); f.menuPage = NativeMenuPage.ClassEditor;
            string output = Path.Combine(Environment.CurrentDirectory, "outputs", "diagnostics", "combat_classes", ClientEdition);
            Directory.CreateDirectory(output);
            foreach (System.Drawing.Size size in new[] { new System.Drawing.Size(960, 540), new System.Drawing.Size(1280, 720) })
                using (System.Drawing.Bitmap image = new System.Drawing.Bitmap(size.Width, size.Height))
                {
                    f.TestRenderMenu(image);
                    AuthorityCheck(f.menuHitTargets.Exists(delegate(MenuHitTarget hit) { return hit.Kind == "menu"; }), "class controls not clickable");
                    image.Save(Path.Combine(output, map + (dm ? "_dm_" : "_zombies_") + size.Width + ".png"));
                }
            if (dm)
            {
                f.OpenCombatClasses(NativeMenuPage.Deathmatch);
                f.menuIndex = 0; f.SelectCombatClassItem("Mode");
                AuthorityCheck(f.classMode == HordeGameMode, "class mode did not switch to zombies");
                foreach (Weapon weapon in f.weapons)
                    AuthorityCheck(CombatProgressionRules.IsMapWeapon(weapon.Id, map), "deathmatch weapon leaked into zombie editor");
                AuthorityCheck(f.DefaultCombatClass(f.profile, HordeGameMode, map, "3").ToPayload() != null, "mode switch produced invalid default class");
                f.BackCombatClasses();
                AuthorityCheck(f.weapons.Length == 29 && f.menuPage == NativeMenuPage.Deathmatch, "deathmatch editor return lost combined arsenal");
            }
        }

        private static void TestCoopWallSights(string map)
        {
            GameForm host = CreateCoopFixture("host", map), guest = CreateCoopFixture("guest", map);
            try
            {
                host.ApplyCoopExchange(CoopTestResponse(host, guest, null, null));
                guest.ApplyCoopExchange(CoopTestResponse(host, guest, null, null));
                WallBuyDef buy = host.content.WallBuys[0];
                RoomDef room = host.content.RoomAt(buy.X, buy.Y); if (room != null) host.roomUnlockCache[room.Id] = true;
                CoopMember member = host.CoopPlayer(guest.profile.UserId);
                member.X = buy.X; member.Y = buy.Y; member.Hp = 100; member.Points = 10000; member.Seen = DateTime.UtcNow;
                Dictionary<string, object> request = CoopData("type", "redDot", "weaponIndex", buy.Weapon, "availablePoints", 10000);
                host.ApplyCoopWorldCommand(request, member);
                AuthorityCheck(member.RedDotSpend == 0, "host sold sight for unowned weapon");
                member.OwnedWeaponIds.Add(host.weapons[buy.Weapon].Id);
                host.ApplyCoopWorldCommand(request, member); host.ApplyCoopWorldCommand(request, member);
                int cost = host.RedDotWallBuyCost(host.weapons[buy.Weapon]);
                AuthorityCheck(member.RedDotSpend == cost && member.RedDots.Contains(buy.Weapon), "host sight purchase duplicate/cost");
                Dictionary<string, object> checkpoint = CoopTestCheckpoint(host);
                guest.points = 10000; guest.weapons[buy.Weapon].Owned = true;
                guest.ApplyCoopCheckpoint(checkpoint); guest.ApplyCoopLocalLedger();
                int balance = guest.points; guest.ApplyCoopCheckpoint(checkpoint); guest.ApplyCoopLocalLedger();
                AuthorityCheck(guest.points == balance && guest.weapons[buy.Weapon].RedDotEquipped, "guest sight ACK replay charged twice or lost optic");
            }
            finally { DisposeCoopFixture(guest); DisposeCoopFixture(host); }
        }

        private int CountOwnedClassWeapons(Weapon[] values)
        {
            int result = 0; foreach (Weapon w in values) if (w.Owned) result++; return result;
        }
    }
}
