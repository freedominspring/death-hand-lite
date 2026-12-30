using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Windows.Forms;
using System.Web.Script.Serialization;

namespace DeadSignalNative
{
    internal sealed partial class GameForm
    {
        internal static void RunHordeXpOnlineSelfTest(string configuration)
        {
            Dictionary<string, object> config = new JavaScriptSerializer().DeserializeObject(File.ReadAllText(configuration)) as Dictionary<string, object>;
            string previous = Profile.TestDataDirectory;
            Profile.TestDataDirectory = Path.Combine(Path.GetTempPath(), "death-hand-horde-xp-" + Guid.NewGuid().ToString("N"));
            try
            {
                foreach (string map in new[] { "bunker", "colditz" })
                    RunAuthorityFixture(delegate(GameForm f)
                    {
                        f.timer.Stop();
                        f.profile.ServerUrl = NetText(config, "serverUrl"); f.profile.ServerCode = NetText(config, "serverCode");
                        f.profile.Username = NetText(config, "username"); f.profile.Token = NetText(config, "token"); f.profile.UserId = NetText(config, "userId");
                        f.profile.ProfileId = "xp-primary-" + map;
                        AuthorityCheck(f.serverClient.Login().Ok, "XP fixture login");
                        string canonicalHandle = f.profile.Username;
                        f.profile.Save();
                        AuthorityCheck(f.profile.Username == canonicalHandle, "Saving truncated the server profile handle");
                        int p1Baseline = f.profile.TotalXp;
                        f.selectedMapIndex = map == "bunker" ? 0 : 1;
                        f.activeGameMode = f.pendingGameMode = HordeGameMode; f.deathmatchActive = false;
                        f.online.InLobby = false; f.online.LobbyCode = "";
                        f.onlineReady = true; f.LoadContentForCurrentMap();
                        f.splitSecondProfile = new Profile { ProfileId = "xp-second-" + map,
                            Username = NetText(config, "guestUsername"), Token = NetText(config, "guestToken"), UserId = NetText(config, "guestUserId"),
                            ServerUrl = f.profile.ServerUrl, ServerCode = f.profile.ServerCode };
                        NativeServerClient guest = new NativeServerClient(f.splitSecondProfile);
                        AuthorityCheck(guest.Login().Ok, "XP companion login");
                        int p2Baseline = f.splitSecondProfile.TotalXp;
                        f.splitScreenActive = true;
                        f.splitSecondPlayer = new SplitScreenPlayerState { Username = f.splitSecondProfile.Username,
                            ProfileId = f.splitSecondProfile.ProfileId, Weapons = Weapon.CreateLoadout(f.content) };
                        AuthorityCheck(f.TryStartServerRun(), "XP run start: " + f.menuStatus);
                        f.ResetRun(); f.running = true; f.audio.Enabled = false; f.spawnLeft = 0;
                        AuthorityCheck(f.splitCombatRunId.Length > 0, "XP companion run start: " + f.menuStatus);
                        AuthorityCheck(f.HordeRewardTracking(), "Hosted XP tracking not active after ResetRun");
                        int i = 0;
                        for (int currentWave = 1; currentWave <= 4; currentWave++)
                        {
                          f.wave = currentWave; f.pendingWave = 0;
                          int budget = f.SpawnBudgetForWave(currentWave);
                          for (int entry = 0; entry < budget; entry++, i++)
                          {
                            Thread.Sleep(300);
                            f.combatTime = (DateTime.UtcNow - f.runStartedAt).TotalSeconds;
                            ZombieCategoryDef category = f.content.Zombies[0];
                            Zombie enemy = new Zombie { X = f.playerX + 2, Y = f.playerY, Hp = 0, MaxHp = category.Hp,
                                Category = category, Reward = category.Reward, PointReward = category.Points };
                            f.zombies.Add(enemy); f.EnsureHordeEnemyRegistered(enemy);
                            f.RecordShotTelemetry(f.weapons[0], 0, 6, 5, f.playerAngle, 0, false, "", "", "", 0, false);
                            f.FlushShotTelemetry(true);
                            int firstBefore = f.profile.DisplayTotalXp, secondBefore = f.splitSecondProfile.DisplayTotalXp;
                            if (i % 2 == 0) f.FinalizeZombieDeathCore(f.zombies.Count - 1, enemy);
                            else AuthorityCheck(f.TryRunWithSplitFeedbackPlayer(2, delegate { f.FinalizeZombieDeathCore(f.zombies.Count - 1, enemy); }), "P2 gameplay state swap");
                            AuthorityCheck(i % 2 == 0 ? f.splitSecondProfile.DisplayTotalXp == secondBefore : f.profile.DisplayTotalXp == firstBefore,
                                "XP kill crossed profiles");
                            Application.DoEvents();
                          }
                          f.spawnLeft = 0; f.StartWaveClearSequence(); Application.DoEvents();
                          AuthorityCheck(f.HordeRewardTracking(), "Hosted XP tracking stopped at wave " + currentWave + ": " + f.menuStatus);
                        }
                        int p1Expected = f.profile.DisplayTotalXp, p2Expected = f.splitSecondProfile.DisplayTotalXp;
                        AuthorityCheck(p1Expected > p1Baseline && p2Expected > p2Baseline, "XP gains missing");
                        AuthorityCheck(f.profile.DisplayLevel >= 2 && f.splitSecondProfile.DisplayLevel >= 2, "Both profiles must eventually reach level 2");
                        f.running = false; f.gameOver = true;
                        f.onlineReady = false;
                        AuthorityCheck(f.HordeRewardTracking(), "Hosted run lost its reward authority while disconnected at finish");
                        Console.WriteLine("XP queued before finish: " + f.CapturePendingHordeCommands().Count + "/" + f.splitPendingCommands.Count + " " + f.menuStatus);
                        f.FinishServerRun();
                        DateTime deadline = DateTime.UtcNow.AddSeconds(45);
                        while ((f.pendingRunFinish != null || f.pendingSplitFinish != null) && DateTime.UtcNow < deadline)
                        { f.UpdatePendingRunFinish(0.02); Application.DoEvents(); Thread.Sleep(20); }
                        AuthorityCheck(f.pendingRunFinish == null && f.pendingSplitFinish == null, "XP save timeout: " + f.menuStatus);
                        AuthorityCheck(f.profile.TotalXp == p1Expected, "P1 preview/settlement XP: expected " + p1Expected + " got " + f.profile.TotalXp + " " + f.menuStatus);
                        AuthorityCheck(f.splitSecondProfile.TotalXp == p2Expected, "P2 preview/settlement XP: expected " + p2Expected + " got " + f.splitSecondProfile.TotalXp);
                        AuthorityCheck(f.serverClient.Login().Ok && guest.Login().Ok, "XP reload login");
                        AuthorityCheck(f.profile.TotalXp == p1Expected && f.splitSecondProfile.TotalXp == p2Expected, "XP reload lost gain");
                        Console.WriteLine(ClientEdition + " " + map + " actual kills/P2 wave XP/ordered telemetry/finish/re-login PASS (XP " + p1Expected + "/" + p2Expected + ")");
                    });
            }
            finally { Profile.TestDataDirectory = previous; }
        }
    }
}
