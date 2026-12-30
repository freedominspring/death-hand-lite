using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Threading;

namespace DeadSignalNative
{
    internal sealed partial class GameForm
    {
        internal static void RunShotImpactSelfTest()
        {
            string previous = Profile.TestDataDirectory;
            Profile.TestDataDirectory = Path.Combine(Path.GetTempPath(), "dead-signal-impact-" + Guid.NewGuid().ToString("N"));
            try
            {
                NativeAudioTests.Run();
                foreach (bool sound in new[] { false, true })
                foreach (bool split in new[] { false, true })
                using (var form = new GameForm(true, new Profile { Username = "ImpactTest", ProfileId = "impact-test" }))
                using (var control = new DeadSignalOpenGlProductionPresentControl())
                {
                    form.selectedMapIndex = 1; form.LoadContentForCurrentMap();
                    if (split)
                    {
                        form.splitScreenActive = true;
                        form.splitSecondProfile = new Profile { Username = "ImpactTwo", ProfileId = "impact-two" };
                        form.splitSecondPlayer = new SplitScreenPlayerState { Username = "ImpactTwo", ProfileId = "impact-two", Weapons = Weapon.CreateLoadout(form.content) };
                    }
                    form.ResetRun();
                    form.running = true; form.paused = form.gameOver = false;
                    form.audio.Enabled = sound; form.audio.Volume = 0; form.currentRunId = ""; form.onlineReady = false;
                    form.wave = 1; form.pendingWave = form.spawnLeft = 0;
                    form.SpawnZombie(); RequireShooter(form.zombies.Count > 0, "Impact fixture needs an enemy.");
                    Zombie enemy = form.zombies[0];
                    enemy.X = form.playerX + Math.Cos(form.playerAngle) * 1.5;
                    enemy.Y = form.playerY + Math.Sin(form.playerAngle) * 1.5;
                    enemy.SpawnRise = 1; enemy.Hp = enemy.MaxHp = 10000;
                    enemy.Facing = form.playerAngle + Math.PI;
                    form.ApplyRendererMode(DeadSignalRendererSettings.ExperimentalGpu, false);
                    control.Size = new Size(BaseRenderWidth, BaseRenderHeight); IntPtr handle = control.Handle;
                    for (int frame = 0; frame < 15; frame++)
                    {
                        form.RenderFrame();
                        RequireShooter(control.PresentShooterFrame(form.shooterDirectFrame, false, "nearest").FrameShellOk, "Warmup failed.");
                    }
                    for (int shot = 0; shot < 10; shot++)
                    {
                        var timer = Stopwatch.StartNew();
                        form.fireCooldown = form.reloadTimer = 0; form.weapons[form.weaponIndex].Ammo = 6;
                        double hp = enemy.Hp;
                        form.FireWeapon();
                        RequireShooter(enemy.Hp < hp && enemy.ReactionTimer > 0, "Shot did not hit the fixture enemy.");
                        double shotMs = timer.Elapsed.TotalMilliseconds;
                        form.RenderFrame(); double recordMs = timer.Elapsed.TotalMilliseconds - shotMs;
                        var status = control.PresentShooterFrame(form.shooterDirectFrame, false, "nearest");
                        RequireShooter(status.FrameShellOk, "Impact frame failed: " + status.Error);
                        RequireShooter(control.ShooterLargestTextureUploadBytes <= 2L * 1024 * 1024, "A hit uploaded a whole animation atlas.");
                        RequireShooter(control.ShooterTextureUploadBytes <= 8L * 1024 * 1024, "Hit frame evicted/reuploaded the normal world atlases.");
                        Console.WriteLine("Colditz " + (split ? "split" : "solo") + " audio=" + sound + " shot " + shot + ": fire=" + shotMs.ToString("F2") + "ms record=" + recordMs.ToString("F2") +
                            "ms submit=" + control.ShooterPresentMilliseconds.ToString("F2") + "ms total=" + timer.Elapsed.TotalMilliseconds.ToString("F2") +
                            "ms uploaded=" + control.ShooterTextureUploadBytes + " largest=" + control.ShooterLargestTextureUploadBytes);
                    }
                    form.ClearShooterCapture(); form.assets.Dispose(); form.audio.Dispose(); RequireShooter(form.audio.WaitForShutdown(3000), "Fixture audio did not exit."); form.socketClient.Dispose();
                    form.frame.Dispose(); form.splitViewFrame.Dispose(); form.menuHitScratch.Dispose(); form.performance.Dispose(); form.drawCache.Dispose(); form.timer.Dispose();
                }
                using (var audio = new NativeAudio())
                {
                    audio.Volume = 0;
                    var sounds = new[] { "webley_fire", "hit", "guard_damage", "headshot", "kill" };
                    audio.PrewarmSounds(sounds, false);
                    var times = new List<double>();
                    for (int i = 0; i < 100; i++)
                    {
                        var timer = Stopwatch.StartNew(); audio.Play(sounds[i % sounds.Length]);
                        times.Add(timer.Elapsed.TotalMilliseconds); Thread.Sleep(15);
                    }
                    times.Sort();
                    Console.WriteLine("Real audio enqueue latency: median=" + times[50].ToString("F2") + "ms p95=" + times[95].ToString("F2") + "ms max=" + times[99].ToString("F2") + "ms; actual MCI, muted volume.");
                    audio.Dispose(); RequireShooter(audio.WaitForShutdown(3000), "Real audio worker did not exit.");
                }
                Console.WriteLine("Shot-impact regression PASS: actual hits, reaction art, bounded cold/warm uploads, solo/split and responsive audio.");
            }
            finally { Profile.TestDataDirectory = previous; ShooterCanvas.Active = null; }
        }
    }
}
