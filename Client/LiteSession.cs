using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;

namespace DeadSignalNative
{
    internal static class LiteOffline { internal static readonly bool Enabled = true; }

    internal static class LiteProfilePin
    {
        internal static bool Valid(string pin)
        {
            if (pin == null || pin.Length < 4 || pin.Length > 8) return false;
            foreach (char digit in pin) if (digit < '0' || digit > '9') return false;
            return true;
        }

        internal static string Encode(string pin)
        {
            if (!Valid(pin)) throw new ArgumentException("Use 4 to 8 digits.");
            byte[] salt = new byte[16];
            using (var random = RandomNumberGenerator.Create()) random.GetBytes(salt);
            return Convert.ToBase64String(salt) + ":" + Convert.ToBase64String(Derive(pin, salt));
        }

        private static byte[] Derive(string pin, byte[] salt)
        {
            using (var hash = new Rfc2898DeriveBytes(pin, salt, 120000, HashAlgorithmName.SHA256)) return hash.GetBytes(32);
        }

        internal static bool Matches(string record, string pin)
        {
            if (!Valid(pin) || string.IsNullOrEmpty(record) || record.Length > 80) return false;
            try
            {
                string[] parts = record.Split(':');
                if (parts.Length != 2) return false;
                byte[] salt = Convert.FromBase64String(parts[0]), expected = Convert.FromBase64String(parts[1]);
                if (salt.Length != 16 || expected.Length != 32) return false;
                byte[] actual = Derive(pin, salt);
                int difference = 0;
                for (int i = 0; i < actual.Length; i++) difference |= actual[i] ^ expected[i];
                return difference == 0;
            }
            catch (FormatException) { return false; }
        }
    }

    internal sealed partial class GameForm
    {
        private int liteDeathmatchBots = 5;
        private int liteSkill;
        private bool liteBotRevive = true, liteBotPickups = true, liteCompetitiveHorde;
        private bool liteHumansOnly;
        private int liteRank;
        private static readonly string[] LiteRankOptions = { "Total score", "Total kills", "Best wave" };
        private bool liteSuppressPadUntilNeutral;
        private int litePads, liteLastPadNotice = -1;
        private double liteDevicePoll;
        private string litePinOwner, liteVerifiedPinOwner;
        private bool litePinSecond;
        private int litePinOperation;
        private DateTime liteNextPinAttempt;
        private string liteResultTitle = "";
        private readonly List<LiteResult> liteResults = new List<LiteResult>();
        private int liteResultIndex;
        private NativeMenuPage liteBotReturn;
        private static readonly string[] LiteSkills = { "Mixed", "Beginner", "Average", "Strong" };

        private sealed class LiteResult
        {
            internal string Name, Award;
            internal List<LiteAchievement> NewAchievements;
            internal int Kills, Points, Score;
        }

        internal static void LiteProfileAccessSelfTest()
        {
            string hash = LiteProfilePin.Encode("0123");
            if (!LiteProfilePin.Matches(hash, "0123") || LiteProfilePin.Matches(hash, "1230") ||
                LiteProfilePin.Matches("invalid", "0123") || hash == LiteProfilePin.Encode("0123") ||
                LiteProfilePin.Valid("123") || LiteProfilePin.Valid("1234abcd"))
                throw new InvalidOperationException("PIN regression.");
            if (LitePointsResult("One", 450, "Two", 900) != "Two wins" ||
                LitePointsResult("One", 900, "Two", 900) != "Tie")
                throw new InvalidOperationException("Competitive Zombies result regression.");
            Console.WriteLine("Lite PIN and competitive points checks passed.");
            LocalJsonStore.RunLiteEconomySelfTest();
            RunLiteResultsSelfTest();
        }

        private static void RunLiteResultsSelfTest()
        {
            string previous = Profile.TestDataDirectory;
            Profile.TestDataDirectory = Path.Combine(Path.GetTempPath(), "death-hand-lite-results-" + Guid.NewGuid().ToString("N"));
            try
            {
                using (var form = new GameForm(true, new Profile { Username = "First", ProfileId = "lite-fixture" },
                    deferTestAssets: true))
                {
                    form.splitSecondProfile = Profile.CreateNew("Second", "");
                    form.deathmatchActive = false;
                    form.liteCompetitiveHorde = form.splitScreenActive = true;
                    form.running = true;
                    form.LiteUnlock(form.profile, "lights-out");
                    form.LiteUnlock(form.profile, "lights-out");
                    if (!form.liteToastQueue.ContainsKey(form.profile.ProfileId) ||
                        form.liteToastQueue[form.profile.ProfileId].Count != 1 ||
                        form.liteToastQueue.ContainsKey(form.splitSecondProfile.ProfileId))
                        throw new InvalidOperationException("Achievement popups were duplicated or leaked across seats.");
                    form.points = 450; form.kills = 11; form.score = 1230;
                    form.splitSecondPlayer = new SplitScreenPlayerState { Username = "Second", Points = 900, Score = 900, HordeKills = 6 };
                    form.hordeBots.Add(new DeathmatchBot { Username = "Test Bot", Kills = 25, Points = 700, Score = 1800 });
                    form.LiteCaptureResults();
                    if (form.liteResultTitle != "Second wins" || form.liteResults.Count != 3 ||
                        form.liteResults[0].Kills != 11 || form.liteResults[1].Kills != 6 ||
                        form.liteResults[0].NewAchievements == null || form.liteResults[0].NewAchievements[0].Id != "lights-out" ||
                        form.liteResults[1].NewAchievements == null || form.liteResults[1].NewAchievements[0].Id != "penny-pincher" ||
                        form.liteResults[2].Award != "25+ eliminations" || form.menuPage != NativeMenuPage.LiteResults)
                        throw new InvalidOperationException("Competitive results used the wrong player stats.");
                    form.LiteMenuAction("Next Player");
                    form.LiteMenuAction("Next Player");
                    if (form.liteResultIndex != 2) throw new InvalidOperationException("Bot result is not selectable.");
                    using (Bitmap canvas = new Bitmap(520, 320))
                    using (Graphics graphics = Graphics.FromImage(canvas))
                        form.DrawLiteResult(graphics, new Rectangle(0, 0, canvas.Width, canvas.Height));
                    form.LiteMenuAction("Next Player");
                    if (form.liteResultIndex != 0) throw new InvalidOperationException("Result cycling did not wrap.");
                    form.timer.Dispose();
                    form.audio.Dispose();
                    form.socketClient.Dispose();
                    form.assets.Dispose();
                    form.performance.Dispose();
                    form.drawCache.Dispose();
                }
                Console.WriteLine("Lite achievement popup isolation, competitive results, bot page, result navigation, and card rendering passed.");
            }
            finally { Profile.TestDataDirectory = previous; }
        }

        private static string LitePointsResult(string p1, int p1Points, string p2, int p2Points)
        {
            if (p1Points == p2Points) return "Tie";
            return (p1Points > p2Points ? p1 : p2) + " wins";
        }

        private int LiteDeathmatchCount()
        {
            return Math.Min(splitScreenActive ? 10 : 11, liteDeathmatchBots);
        }

        private bool LiteControllerOnly { get { return splitScreenActive && running && !IsMenuVisible(); } }
        private bool LiteSplitControllersReady()
        {
            return splitSecondPlayer != null && profile.ControllerSlot != splitSecondPlayer.ControllerSlot &&
                ReadConnectedController(profile.ControllerSlot) && ReadConnectedController(splitSecondPlayer.ControllerSlot);
        }

        private static bool ReadConnectedController(int slot)
        {
            return slot >= 0 && slot < 4 && NativeXInput.IsConnected(slot);
        }

        private bool LiteNameAvailable(string requested)
        {
            string name = Profile.CleanUsername(requested);
            foreach (ProfileSummary existing in CachedProfileSummaries())
                if (LocalJsonStore.SameLiteHandle(existing.Username, name))
                { menuStatus = "That profile already exists. Choose it or enter a different name."; return false; }
            return true;
        }
        private bool LitePinEntry { get { return textEntryMode == TextEntryMode.LitePin; } }
        private string LiteVisibleEntry { get { return LitePinEntry ? new string('*', textEntryValue.Length) : textEntryValue; } }

        private static string LitePinPath(Profile p)
        {
            return Path.Combine(Profile.DataRoot, "profiles", p.ProfileId + ".pin");
        }

        private bool LiteCheckProfileAccess(Profile p, bool second)
        {
            if (string.Equals(p.ProfileId, liteVerifiedPinOwner, StringComparison.Ordinal))
            {
                liteVerifiedPinOwner = null;
                return true;
            }
            if (!File.Exists(LitePinPath(p))) return true;
            LiteBeginPin(p, 0, second);
            return false;
        }

        private void LiteBeginPin(Profile p, int operation, bool second)
        {
            litePinOwner = p.ProfileId;
            litePinSecond = second;
            litePinOperation = operation;
            BeginTextEntry(TextEntryMode.LitePin);
            controllerTextIndex = ControllerTextCharacters.IndexOf('0');
        }

        private void LiteCompletePin(string pin)
        {
            Profile target = Profile.LoadById(litePinOwner);
            if (target == null) { menuStatus = "Profile not found."; return; }
            string path = LitePinPath(target);
            try
            {
                if (litePinOperation == 2)
                {
                    if (File.Exists(path)) { menuStatus = "PIN already exists. Remove it first."; return; }
                    if (!LiteProfilePin.Valid(pin)) { menuStatus = "Choose 4 to 8 digits."; return; }
                    using (var output = new StreamWriter(new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None)))
                        output.Write(LiteProfilePin.Encode(pin));
                    menuStatus = "Access PIN set.";
                    return;
                }
                if (DateTime.UtcNow < liteNextPinAttempt) { menuStatus = "Wait before trying again."; return; }
                if (!File.Exists(path) || new FileInfo(path).Length > 80 || !LiteProfilePin.Matches(File.ReadAllText(path), pin))
                {
                    liteNextPinAttempt = DateTime.UtcNow.AddSeconds(2);
                    menuStatus = "Incorrect access PIN.";
                    return;
                }
                if (litePinOperation == 1)
                {
                    File.Delete(path);
                    menuStatus = "Access PIN removed.";
                    return;
                }
                liteVerifiedPinOwner = target.ProfileId;
                if (litePinSecond) SelectSplitSecondProfileFromMenu(target.Username);
                else if (SwitchLocalProfile(target.ProfileId)) CompleteProfileActivationMenu();
                liteVerifiedPinOwner = null;
            }
            catch (IOException) { menuStatus = "Profile PIN could not be read or saved."; }
            catch (UnauthorizedAccessException) { menuStatus = "Profile PIN storage is not writable."; }
        }

        private void LiteRefreshControllers(double dt)
        {
            liteDevicePoll -= dt;
            if (liteDevicePoll > 0) return;
            liteDevicePoll = 0.35;
            List<int> slots = ConnectedControllerSlots();
            litePads = slots.Count;
            if (splitScreenActive && running)
            {
                bool ready = splitSecondPlayer != null && slots.Contains(profile.ControllerSlot) &&
                    slots.Contains(splitSecondPlayer.ControllerSlot);
                if (!ready && !paused)
                {
                    TogglePauseFromInput();
                    menuStatus = "Controller disconnected. Reconnect both assigned controllers.";
                }
                return;
            }
            if (profile.ControllerEnabled) RecoverControllerSlotIfNeeded();
            if (IsMenuVisible() && !profile.ControllerEnabled && !controllerPromptShown && slots.Count > 0)
            {
                controllerPromptShown = true;
                liteSuppressPadUntilNeutral = EnableControllerSlot(FirstClaimableConnectedControllerSlot(), false);
            }
            if (liteLastPadNotice != litePads)
            {
                liteLastPadNotice = litePads;
                if (!running && litePads >= 2) menuStatus = "Two controllers ready for split screen.";
            }
        }

        private string[] LiteBotMenuItems()
        {
            return new[] { HordeBotMenuLabel(), "Deathmatch Bots: " + liteDeathmatchBots,
                "Bot Skill: " + LiteSkills[liteSkill], "Survival Revives: " + (liteBotRevive ? "On" : "Off"),
                "Survival Loot: " + (liteBotPickups ? "On" : "Off"), "Back" };
        }

        private bool ChangeBotSetting(string item, int step)
        {
            if (item.StartsWith("Zombie Bots:",StringComparison.Ordinal))
                hordeBotCount = (hordeBotCount + step + HordeBotMaxCount + 1) % (HordeBotMaxCount + 1);
            else if (item.StartsWith("Deathmatch Bots:",StringComparison.Ordinal))
                liteDeathmatchBots = (liteDeathmatchBots + step + 12) % 12;
            else if (item.StartsWith("Bot Skill:",StringComparison.Ordinal))
                liteSkill = (liteSkill + step + LiteSkills.Length) % LiteSkills.Length;
            else if (item.StartsWith("Survival Revives:",StringComparison.Ordinal)) liteBotRevive = !liteBotRevive;
            else if (item.StartsWith("Survival Loot:",StringComparison.Ordinal)) liteBotPickups = !liteBotPickups;
            else return false;
            InvalidateMenuHitTargets();
            Invalidate();
            return true;
        }

        private bool LiteMenuAction(string item)
        {
            if (item == "Export All Profiles" || item == "Import Save")
            { LiteTransferSave(item == "Export All Profiles"); return true; }
            if (item == "Achievements")
            { menuPage = NativeMenuPage.LiteAchievements; menuIndex = 0; return true; }
            if (menuPage == NativeMenuPage.Leaderboard && item.StartsWith("Rank by:", StringComparison.Ordinal))
            {
                liteRank = (liteRank + 1) % LiteRankOptions.Length;
                RefreshLeaderboard(online.LeaderboardScope);
                menuIndex = 1;
                return true;
            }
            if (menuPage == NativeMenuPage.Leaderboard && (item == "Humans Only" || item == "Show Bots"))
            {
                liteHumansOnly = item == "Humans Only";
                RefreshLeaderboard(online.LeaderboardScope);
                return true;
            }
            if (menuPage == NativeMenuPage.LiteResults && item == "Back")
            { ReturnToMainMenuFromRun(); return true; }
            if (item == "Bot Setup")
            {
                liteBotReturn = menuPage; menuPage = NativeMenuPage.LiteBots; menuIndex = 0; return true;
            }
            if (menuPage == NativeMenuPage.LiteBots && item != "Back") return ChangeBotSetting(item,1);
            if (item == "Competitive Zombies")
            {
                pendingGameMode = HordeGameMode;
                liteCompetitiveHorde = true;
                BeginSplitScreenSetup();
                return true;
            }
            if (item == "Set Access PIN" || item == "Remove Access PIN" || item == "Set Player 2 PIN" || item == "Remove Player 2 PIN")
            {
                Profile target = item.Contains("Player 2") ? splitSecondProfile : profile;
                if (target != null && !running) LiteBeginPin(target, item.StartsWith("Remove") ? 1 : 2, false);
                return true;
            }
            if (item == "Activate Farm Crew")
            {
                PerformanceQueueEconomy(client => client.ActivateLiteFarmCrew(), "Farm crew on duty.",
                    NativeMenuPage.Economy, true, false, false);
                return true;
            }
            if (menuPage != NativeMenuPage.LiteResults) return false;
            if (item == "Leaderboard") { RefreshLeaderboard("global"); menuIndex = 0; return true; }
            if (item == "Next Player" && liteResults.Count > 0) liteResultIndex = (liteResultIndex + 1) % liteResults.Count;
            else if (item == "Previous Player" && liteResults.Count > 0) liteResultIndex = (liteResultIndex + liteResults.Count - 1) % liteResults.Count;
            else if (item == "Continue") { ReturnToMainMenuFromRun(); }
            return true;
        }

        private void LiteCaptureResults()
        {
            liteResults.Clear();
            liteResultIndex = 0;
            liteResultTitle = deathmatchActive ? deathmatchWinner + (TeamsInPlay || deathmatchWinner == "Draw" ? "" : " wins") : "Survival complete";
            bool versus = liteCompetitiveHorde && splitScreenActive && splitSecondPlayer != null && !deathmatchActive;
            bool activeSecond = splitScreenActive && splitScreenUpdatingSecondPlayer && splitSecondPlayer != null;
            int onePoints = activeSecond ? splitPlayerScratch.Points : points;
            int twoPoints = activeSecond ? points : splitSecondPlayer == null ? 0 : splitSecondPlayer.Points;
            if (versus) liteResultTitle = LitePointsResult(profile.Username, onePoints, splitSecondPlayer.Username, twoPoints);
            if (versus && onePoints != twoPoints)
                LiteUnlock(onePoints > twoPoints ? profile : splitSecondProfile, "penny-pincher");
            LiteAddResult(profile.Username, activeSecond && !deathmatchActive ? splitPlayerScratch.HordeKills : kills,
                activeSecond ? splitPlayerScratch.Score : score, onePoints, profile);
            if (splitScreenActive && splitSecondPlayer != null)
                LiteAddResult(splitSecondPlayer.Username, deathmatchActive ? deathmatchPlayer2Kills : activeSecond ? kills : splitSecondPlayer.HordeKills,
                    activeSecond ? score : splitSecondPlayer.Score, twoPoints, splitSecondProfile);
            foreach (DeathmatchBot bot in deathmatchActive ? deathmatchBots : hordeBots)
            {
                int botScore = LiteBotMatchScore(bot, deathmatchActive);
                LiteAddResult(bot.Username + " [Bot]", bot.Kills, botScore, deathmatchActive ? botScore : bot.Points);
            }
            menuPage = NativeMenuPage.LiteResults;
        }

        internal static int LiteBotMatchScore(DeathmatchBot bot, bool deathmatch)
        {
            return deathmatch ? Math.Max(0, bot.Kills) * 100 : Math.Max(0, bot.Score);
        }

        private void LiteAddResult(string name, int eliminations, int resultScore, int balance, Profile owner = null)
        {
            string award = eliminations >= 25 ? "25+ eliminations" : eliminations >= 10 ? "Double digits" :
                eliminations > 0 ? "On the board" : "Match complete";
            List<LiteAchievement> earned = null;
            if (owner != null) liteMatchUnlocks.TryGetValue(owner.ProfileId, out earned);
            liteResults.Add(new LiteResult { Name = name, Kills = eliminations, Score = resultScore, Points = balance,
                Award = award, NewAchievements = earned == null ? null : new List<LiteAchievement>(earned) });
        }

        private void DrawLiteResult(Graphics g, Rectangle rect)
        {
            if (liteResults.Count == 0) return;
            LiteResult entry = liteResults[liteResultIndex];
            g.FillRectangle(drawCache.Brush(Color.FromArgb(25, 33, 36)), rect);
            g.FillRectangle(drawCache.Brush(MenuFocus), rect.X, rect.Y, rect.Width, 3);
            MenuText(g, liteResultTitle, new Rectangle(rect.X, rect.Y, rect.Width, 40), 21, MenuFocus, true, true);
            MenuText(g, entry.Name, new Rectangle(rect.X, rect.Y + 54, rect.Width, 52), 24, MenuInk, true, true);
            MenuText(g, entry.Award, new Rectangle(rect.X + 12, rect.Y + 116, rect.Width - 24, 28), 14, MenuFocus, true);
            int statWidth = (rect.Width - 24) / 3;
            string[] values = { entry.Kills.ToString("N0"), entry.Score.ToString("N0"), entry.Points.ToString("N0") };
            string[] labels = { "KILLS", "SCORE", "POINTS LEFT" };
            for (int i = 0; i < labels.Length; i++)
            {
                int left = rect.X + 12 + statWidth * i;
                MenuText(g, values[i], new Rectangle(left, rect.Y + 156, statWidth, 34), 18, MenuInk, true);
                MenuText(g, labels[i], new Rectangle(left, rect.Y + 191, statWidth, 24), 9, MenuMuted, true);
            }
            if (entry.NewAchievements != null && entry.NewAchievements.Count > 0 && rect.Height >= 297)
                MenuText(g, "NEW  |  " + string.Join(" / ", entry.NewAchievements.ConvertAll(item => item.Name).ToArray()),
                    new Rectangle(rect.X + 12, rect.Y + 223, rect.Width - 24, 44), 9, MenuFocus, true, true);
            MenuText(g, (liteResultIndex + 1) + " / " + liteResults.Count, new Rectangle(rect.X + 12, rect.Y + Math.Min(269, rect.Height - 27), rect.Width - 24, 26), 10, MenuMuted);
        }

        private void DrawLiteLiveComparison(Graphics g, Rectangle view)
        {
            if (splitSecondPlayer == null || splitPlayerScratch == null) return;
            int width = Math.Min(view.Width - 20, 265);
            if (width < 130) return;
            Rectangle panel = new Rectangle(view.Right - width - 10, view.Y + 98, width, 41);
            g.FillRectangle(drawCache.Brush(Color.FromArgb(226, 16, 24, 27)), panel);
            int twoKills = deathmatchActive ? deathmatchPlayer2Kills : splitSecondPlayer.HordeKills;
            int oneKills = deathmatchActive ? kills : splitPlayerScratch.HordeKills;
            MenuText(g, "P1   " + oneKills + " Kills   " + splitPlayerScratch.Score + " Score   " + splitPlayerScratch.Points + " Pts",
                new Rectangle(panel.X + 7, panel.Y, width - 14, 20), 9, MenuInk, true);
            MenuText(g, "P2   " + twoKills + " Kills   " + splitSecondPlayer.Score + " Score   " + splitSecondPlayer.Points + " Pts",
                new Rectangle(panel.X + 7, panel.Y + 20, width - 14, 20), 9, MenuFocus, true);
        }
    }
}
