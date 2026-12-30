using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;

namespace DeadSignalNative
{
    internal sealed partial class GameForm
    {
        private static int TestVisibleXp(Profile value)
        {
            PropertyInfo display = typeof(Profile).GetProperty("DisplayTotalXp");
            return display == null ? value.TotalXp : (int)display.GetValue(value, null);
        }

        private static void TestProfileRefresh(GameForm form, int xp, long order = -1)
        {
            Dictionary<string, object> payload = new Dictionary<string, object> {
                { "profile", new Dictionary<string, object> {
                    { "xp", xp }, { "level", Profile.LevelFromXp(xp) }
                } }
            };
            if (order >= 0) payload["_clientProfileResponseOrder"] = order;
            typeof(NativeServerClient).GetMethod("ApplyProfileResponse", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(form.serverClient, new object[] { payload });
        }

        internal static void RunExperienceRefreshSelfTest()
        {
            Profile preview = new Profile { TotalXp = 10000 };
            preview.BeginExperiencePreview("current");
            preview.AddExperiencePreview(80);
            preview.EndExperiencePreview("older");
            if (preview.DisplayTotalXp != 10080) throw new Exception("Old finish cleared a newer run preview.");
            preview.CopyFrom(new Profile { TotalXp = 200 });
            if (preview.DisplayTotalXp != 200) throw new Exception("Preview leaked across profile switch.");
            preview.TotalXp = int.MaxValue - 1;
            preview.BeginExperiencePreview("overflow");
            preview.AddExperiencePreview(100);
            if (preview.DisplayTotalXp != int.MaxValue) throw new Exception("XP overflow wrapped to level one.");
            string previous = Profile.TestDataDirectory;
            Profile.TestDataDirectory = Path.Combine(Path.GetTempPath(), "dead-signal-xp-test-" + Guid.NewGuid().ToString("N"));
            try
            {
                foreach (string map in new[] { "bunker", "colditz" })
                foreach (int baseline in new[] { 0, 10000 })
                using (GameForm form = new GameForm(true, new Profile { Username = "XpAudit", ProfileId = "xp-audit-" + baseline }))
                {
                    form.selectedMapIndex = map == "bunker" ? 0 : 1;
                    form.LoadContentForCurrentMap();
                    form.profile.TotalXp = baseline;
                    form.profile.Level = Profile.LevelFromXp(baseline);
                    form.ResetRun();
                    int previousXp = baseline;
                    for (int i = 0; i < 4; i++)
                    {
                        Zombie enemy = new Zombie { X = form.playerX + 2, Y = form.playerY, Hp = 0, MaxHp = 100 };
                        form.zombies.Add(enemy);
                        form.FinalizeZombieDeathCore(form.zombies.Count - 1, enemy);
                        int earned = TestVisibleXp(form.profile);
                        if (earned <= previousXp) throw new Exception("Zombie kill did not grant visible XP.");
                        for (int refresh = 0; refresh < 3; refresh++) TestProfileRefresh(form, baseline);
                        if (TestVisibleXp(form.profile) != earned)
                            throw new Exception("REPRODUCED: profile refresh erased zombie XP (" + earned + " -> " + TestVisibleXp(form.profile) + ").");
                        if (Profile.LevelFromXp(TestVisibleXp(form.profile)) < Profile.LevelFromXp(baseline))
                            throw new Exception("Existing level was lost.");
                        previousXp = earned;
                    }
                    int oldLevel = form.profile.DisplayLevel;
                    form.AwardExperience(Profile.TotalXpForLevel(oldLevel + 1));
                    if (form.profile.DisplayLevel <= oldLevel) throw new Exception("Live level-up missing.");
                    form.levelPopupTimer = 0;
                    TestProfileRefresh(form, baseline);
                    form.AwardExperience(1);
                    if (form.levelPopupTimer != 0) throw new Exception("Refresh repeated the level-up popup.");
                    form.splitSecondProfile = new Profile();
                    int firstXp = form.profile.DisplayTotalXp;
                    form.splitScreenUpdatingSecondPlayer = true;
                    form.AwardExperience(60);
                    form.splitScreenUpdatingSecondPlayer = false;
                    if (form.profile.DisplayTotalXp != firstXp || form.splitSecondProfile.TotalXp != 60) throw new Exception("Split-screen XP crossed profiles.");
                    form.profile.Save();
                    if (Profile.LoadById(form.profile.ProfileId).TotalXp != baseline)
                        throw new Exception("Provisional online XP was saved as confirmed XP.");
                    MethodInfo end = typeof(Profile).GetMethod("EndExperiencePreview");
                    int confirmed = baseline + 120;
                    Dictionary<string, object> finish = new Dictionary<string, object> { { "ok", true }, { "accepted", true }, { "profile", new Dictionary<string, object> { { "xp", confirmed }, { "level", Profile.LevelFromXp(confirmed) } } } };
                    NativeServerResult socketFinish = (NativeServerResult)typeof(NativeSocketIoClient).GetMethod("ResultFromResponse", BindingFlags.Static | BindingFlags.NonPublic).Invoke(null, new object[] { finish });
                    form.serverClient.ApplyFinishedProfile(socketFinish.ProfileResponse);
                    end.Invoke(form.profile, new object[] { "" });
                    TestProfileRefresh(form, baseline, 0);
                    if (TestVisibleXp(form.profile) != confirmed) throw new Exception("Finish double-counted the preview or a stale reply undid it.");
                    TestProfileRefresh(form, confirmed);
                    if (TestVisibleXp(form.profile) != confirmed) throw new Exception("Duplicate finish changed XP.");
                    form.ResetRun();
                    form.AwardExperience(120);
                    TestProfileRefresh(form, confirmed);
                    end.Invoke(form.profile, new object[] { "" });
                    if (TestVisibleXp(form.profile) != confirmed) throw new Exception("Rejected/abandoned XP retained.");
                    if (string.Equals(ClientEdition, "local", StringComparison.Ordinal))
                    {
                        form.currentRunId = "local-run-xp-offline-test";
                        form.ResetRun();
                        int offlineBase = form.profile.TotalXp;
                        form.AwardExperience(25);
                        if (form.profile.TotalXp != offlineBase + 25 || form.profile.DisplayTotalXp != offlineBase + 25)
                            throw new Exception("Private offline progression changed.");
                    }
                    Console.WriteLine(map + " XP kills/refresh/level-up/split isolation/save/settlement/stale reply PASS (base " + baseline + ")");
                    if (baseline == 0)
                    {
                        form.currentRunId = ""; form.online.InLobby = false; form.deathmatchActive = false;
                        form.splitScreenActive = form.splitScreenUpdatingSecondPlayer = false;
                        form.profile.TotalXp = 0; form.profile.Level = 1;
                        form.ResetRun();
                        for (int kill = 0; kill < 24; kill++)
                        {
                            form.combatTime = (kill + 1) * 2.0;
                            ZombieCategoryDef category = form.content.Zombies[0];
                            Zombie enemy = new Zombie { X = form.playerX + 2, Y = form.playerY, Hp = 0, MaxHp = category.Hp,
                                Category = category, Reward = category.Reward, PointReward = category.Points };
                            form.zombies.Add(enemy); form.FinalizeZombieDeathCore(form.zombies.Count - 1, enemy);
                        }
                        if (form.profile.DisplayTotalXp != 1200 || form.profile.DisplayLevel != 2)
                            throw new Exception("Twenty-four actual ordinary kills did not reach level 2 at 1,200 XP.");
                        form.splitSecondProfile = new Profile(); form.splitSecondProfile.BeginExperiencePreview("wave-p2");
                        form.splitSecondPlayer = new SplitScreenPlayerState();
                        form.splitScreenActive = form.running = true;
                        form.StartWaveClearSequence(); form.StartWaveClearSequence();
                        if (form.profile.DisplayTotalXp != 1328 || form.splitSecondProfile.DisplayTotalXp != 128
                            || form.splitSecondPlayer.Score != 255 || form.splitSecondPlayer.XpHudLastGain != 128)
                            throw new Exception("Wave XP missing, duplicated or credited to the wrong split profile.");
                        form.splitScreenActive = false;
                        Console.WriteLine(map + " actual 24-kill level 2 and P2 wave XP/idempotency PASS");
                    }
                    form.assets.Dispose(); form.audio.Dispose(); form.socketClient.Dispose();
                    form.frame.Dispose(); form.performance.Dispose(); form.drawCache.Dispose(); form.timer.Dispose();
                }
            }
            finally { Profile.TestDataDirectory = previous; }
        }
    }
}
