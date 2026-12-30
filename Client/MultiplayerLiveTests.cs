using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;

namespace DeadSignalNative
{
    internal sealed partial class GameForm
    {
        private static void CheckMultiplayer(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }

        internal static void RunMultiplayerLiveSelfTest()
        {
            RunMultiplayerAuthorityClientSelfTest();
            Profile.TestDataDirectory = Path.Combine(Path.GetTempPath(), "dead-signal-multiplayer-" + Guid.NewGuid().ToString("N"));
            foreach (string map in new[] { "bunker", "colditz" })
            using (GameForm form = new GameForm(true, new Profile { Username = "TestOne", ProfileId = "test-one" }))
            {

                form.selectedMapIndex = map == "bunker" ? 0 : 1;
                form.LoadContentForCurrentMap();
                form.splitSecondProfile = new Profile { Username = "TestTwo", ProfileId = "test-two" };
                form.splitScreenActive = true;
                form.splitSecondPlayer = new SplitScreenPlayerState { Username = "TestTwo", ProfileId = "test-two", Weapons = Weapon.CreateLoadout(form.content) };
                form.activeGameMode = HordeGameMode;
                form.ResetRun();
                form.running = true;
                form.paused = false;

                form.hordeBots.Clear();
                form.SaveActivePlayerTo(form.splitPlayerScratch);

                form.AddHitMarkerForPlayer(2, 0.7);
                CheckMultiplayer(form.hitMarkerTimer == 0 && form.splitSecondPlayer.HitMarkerTimer > 0, "P2 marker leaked to P1");
                form.SetFullMapOpenForPlayer(2, true);
                CheckMultiplayer(!form.fullMapOpen && form.splitSecondPlayer.FullMapOpen, "P2 map leaked to P1");
                form.SetFullMapOpenForPlayer(2, false);
                int r1 = form.weapons[0].Reserve, r2 = form.splitSecondPlayer.Weapons[0].Reserve;
                form.BeginWave(2);
                CheckMultiplayer(form.weapons[0].Reserve > r1 && form.splitSecondPlayer.Weapons[0].Reserve > r2, "Wave ammo not awarded to both players");

                // Exercise the same interaction path used by controller X and keyboard E.
                WallBuyDef buy = form.content.WallBuys[0];
                form.worldDoors.Clear();
                form.playerX = buy.X; form.playerY = buy.Y;
                form.points = 10000;
                form.weapons[buy.Weapon].Owned = false;
                form.Interact();
                CheckMultiplayer(form.points < 10000 && form.weapons[buy.Weapon].Owned, "P1 wall-buy failed");
                int p1Points = form.points;
                form.SaveActivePlayerTo(form.splitPlayerScratch);
                form.ApplyPlayerState(form.splitSecondPlayer);
                form.splitScreenUpdatingSecondPlayer = true;
                form.playerX = buy.X; form.playerY = buy.Y;
                form.points = 9000; form.weapons[buy.Weapon].Owned = false;
                form.Interact();
                CheckMultiplayer(form.points < 9000 && form.weapons[buy.Weapon].Owned, "P2 wall-buy failed");
                form.SaveActivePlayerTo(form.splitSecondPlayer);
                form.splitScreenUpdatingSecondPlayer = false;
                form.ApplyPlayerState(form.splitPlayerScratch);
                CheckMultiplayer(form.points == p1Points, "P2 purchase debited P1");

                form.splitSecondPlayer.Hp = 0;
                form.HandlePlayerDown(2);
                CheckMultiplayer(form.playerHp > 0 && form.splitSecondPlayer.DownAnnounced, "Horde P2 death affected P1");
                form.SaveActivePlayerTo(form.splitPlayerScratch);
                form.ApplyPlayerState(form.splitSecondPlayer);
                form.amuletHealTimer = 1.0;
                form.UpdateAmuletHeal(0.1);
                CheckMultiplayer(form.playerHp == 0 && form.amuletHealTimer == 0, "Healing resurrected a dead player");
                form.SaveActivePlayerTo(form.splitSecondPlayer);
                form.ApplyPlayerState(form.splitPlayerScratch);
                form.BeginWave(3);
                CheckMultiplayer(form.splitSecondPlayer.Hp > 0 && !form.splitSecondPlayer.DownAnnounced, "Horde next-wave revival failed");

                form.pendingGameMode = DeathmatchGameMode;
                form.activeGameMode = DeathmatchGameMode;
                form.deathmatchMode = "splitscreen";
                form.LoadContentForCurrentMap();
                form.ResetRun();
                CheckMultiplayer(form.deathmatchActive && form.wave == 0, "Fixture did not enter deathmatch");
                int count = form.pickups.Count;
                form.BeginDeathmatchRespawn(true);
                int drops = form.pickups.Count;
                CheckMultiplayer(drops > count && form.playerHp > 0 && form.splitSecondPlayer.Hp == 0, "P2 death drops/health isolation failed");
                form.BeginDeathmatchRespawn(true);
                CheckMultiplayer(form.pickups.Count == drops, "Duplicate P2 death drops");
                form.RenderSplitScreenGameplayFrame();
                Color blackout = form.frame.GetPixel(BaseRenderWidth * 3 / 4, BaseRenderHeight / 4);
                CheckMultiplayer(blackout.R < 8 && blackout.G < 8 && blackout.B < 8, "Dead P2 viewport not black");
                CheckMultiplayer(form.splitPlayerScratch.Username == "TestOne", "P1 HUD name was replaced");
                form.UpdateDeathmatchPlayerRespawns(DeathmatchRespawnSeconds + 0.1);
                CheckMultiplayer(form.splitSecondPlayer.Hp == 100 && !form.splitSecondPlayer.DownAnnounced, "Actual P2 respawn failed");
                form.BeginDeathmatchRespawn(false);
                form.UpdateDeathmatchPlayerRespawns(DeathmatchRespawnSeconds + 0.1);
                CheckMultiplayer(form.playerHp == 100 && !form.playerDownAnnounced, "Actual P1 respawn failed");
                form.playerX = buy.X; form.playerY = buy.Y;
                int before = form.points;
                form.Interact();
                CheckMultiplayer(form.points == before, "Deathmatch allowed a purchase");

                form.BeginTextEntry(TextEntryMode.ChatMessage);
                form.keys.Add(System.Windows.Forms.Keys.W);
                CheckMultiplayer(!form.ActionDown("forward") && form.ControllerMoveForwardAxis() == 0, "Chat moves the player");
                form.keys.Clear(); form.textEntryMode = TextEntryMode.None;
                form.RebuildCrowdSpatialIndexes();
                List<double> samples = new List<double>();
                for (int i = 0; i < 40; i++)
                {
                    Stopwatch timer = Stopwatch.StartNew();
                    form.RenderSplitScreenGameplayFrame();
                    if (i >= 8) samples.Add(timer.Elapsed.TotalMilliseconds);
                }
                samples.Sort();
                Console.WriteLine(map + " actual split-screen CPU render: median " + samples[samples.Count/2].ToString("F1") + "ms; p95 " + samples[(int)(samples.Count*0.95)].ToString("F1") + "ms. Excludes GPU presentation/network/controller hardware.");
                string output = Path.Combine(Directory.GetCurrentDirectory(), "outputs", "diagnostics", "multiplayer_0_386");
                Directory.CreateDirectory(output);
                form.frame.Save(Path.Combine(output, ClientEdition + "_" + map + "_split.png"));
                Console.WriteLine(map + " real split-player wall buys, independent markers/maps/points, wave ammo, death drops and respawns PASS");
                form.assets.Dispose(); form.audio.Dispose(); form.socketClient.Dispose();
                form.frame.Dispose(); form.splitViewFrame.Dispose(); form.menuHitScratch.Dispose();
                form.performance.Dispose(); form.drawCache.Dispose(); form.timer.Dispose();
            }
            Profile.TestDataDirectory = null;
        }
    }
}
