using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace DeadSignalNative
{
    internal sealed partial class GameForm
    {
        internal static void RunPresentationLoopSelfTest()
        {
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
            UiFrameTimerTests.Run();
            string previous = Profile.TestDataDirectory;
            Profile.TestDataDirectory = Path.Combine(Path.GetTempPath(), "dead-signal-present-loop-" + Guid.NewGuid().ToString("N"));
            try
            {
                foreach (string map in new[] { "colditz", "bunker" })
                foreach (bool split in new[] { false, true })
                foreach (bool vsync in new[] { false, true })
                    RunPresentationLoopCase(map, split, vsync);
            }
            finally { Profile.TestDataDirectory = previous; ShooterCanvas.Active = null; }
            Console.WriteLine("Production game-loop presentation PASS: full child coverage, menu/resume, resize, minimize/restore, VSync on/off, solo/split, no watchdog fallback.");
        }

        private static void RunPresentationLoopCase(string map, bool split, bool vsync)
        {
            Exception failure = null;
            using (var restoreTimer = new System.Windows.Forms.Timer { Interval = 350 })
            using (var form = new GameForm(true, new Profile { Username = "PresentOne", ProfileId = "present-one", TotalXp = 10000, VSync = vsync }, true))
            {
                form.selectedMapIndex = map == "colditz" ? 1 : 0;
                form.LoadContentForCurrentMap();
                if (split)
                {
                    form.splitScreenActive = true;
                    form.splitSecondProfile = new Profile { Username = "PresentTwo", ProfileId = "present-two" };
                    form.splitSecondPlayer = new SplitScreenPlayerState { Username = "PresentTwo", ProfileId = "present-two",
                        ControllerSlot = -1, Weapons = Weapon.CreateLoadout(form.content) };
                }
                form.ResetRun(); form.running = true; form.paused = false; form.gameOver = false;
                form.audio.Enabled = false; form.currentRunId = ""; form.wave = 8;
                form.pendingWave = 0; form.spawnLeft = 0; form.onlineReady = false; form.profileDirectoryReady = false;
                form.controllerPromptInFlight = form.splitScreenPromptInFlight = true;
                for (int i = 0; i < 16; i++) form.SpawnZombie();
                int index = 0;
                foreach (var enemy in form.zombies)
                {
                    double side = (index % 5 - 2) * .5, front = 3.0 + index / 5 * .5;
                    enemy.X = form.playerX + Math.Cos(form.playerAngle) * front - Math.Sin(form.playerAngle) * side;
                    enemy.Y = form.playerY + Math.Sin(form.playerAngle) * front + Math.Cos(form.playerAngle) * side;
                    enemy.SpawnRise = 1; index++;
                }
                form.playerHp = 1000;
                if (split) form.splitSecondPlayer.Hp = 1000;
                form.ApplyRendererMode(DeadSignalRendererSettings.ExperimentalGpu, false);
                form.Text = "Dead Signal presentation regression: " + map + (split ? " split" : " solo");
                form.ClientSize = new Size(960, 540); form.StartPosition = FormStartPosition.CenterScreen;
                form.DoubleBuffered = true;
                form.SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, true);
                form.CalculateGameRect();
                form.Resize += delegate { form.CalculateGameRect(); };
                form.performance.ToggleOverlay();
                var wall = new Stopwatch();
                var intervals = new List<double>(); var work = new List<double>();
                double angle = form.playerAngle, lastPresent = 0;
                int lastSerial = -1, acknowledged = 0;
                bool menuChecked = false, resized = false, fullscreen = false, minimized = false, restored = false, vsyncApplied = false;
                int phase = 0; double menuStarted = 0;
                int finalSwaps = 0; string graphics = "";
                restoreTimer.Tick += delegate
                {
                    restoreTimer.Stop();
                    form.WindowState = FormWindowState.Normal;
                    form.Activate();
                    restored = true; lastPresent = 0;
                };
                form.timer.Tick += delegate
                {
                    try
                    {
                        double t = wall.Elapsed.TotalSeconds;
                        var gpu = form.renderer as ExperimentalGpuDeadSignalRenderer;
                        RequireShooter(gpu != null, "Game loop fell back from OpenGL.");
                        RequireShooter(form.rendererFallbackCount == 0, "Gameplay watchdog falsely fell back.");
                        if (form.WindowState != FormWindowState.Minimized && !form.IsMenuVisible() && form.generatedFrameSerial != lastSerial && form.generatedFrameSerial > 0)
                        {
                            RequireShooter(form.presentedFrameSerial == form.generatedFrameSerial, "Generated frame was not presented in the production tick.");
                            RequireShooter(gpu.LastLiveStatus != null && gpu.LastLiveStatus.FrameShellOk && gpu.LiveSurfaceVisible, "GPU surface failed.");
                            double now = wall.Elapsed.TotalMilliseconds;
                            if (t > 1.5 && (t < 3.7 || t > 5.3) && lastPresent > 0 && now - lastPresent < 1000)
                            { intervals.Add(now - lastPresent); work.Add(form.performance.TickWorkMs); }
                            lastPresent = now; lastSerial = form.generatedFrameSerial; acknowledged++;
                            finalSwaps = gpu.LastLiveStatus.SwapCount; graphics = gpu.LastLiveStatus.GlRenderer;
                            vsyncApplied = gpu.LastLiveStatus.VSyncApplied;
                        }
                        if (phase == 0 && t >= 4)
                        {
                            form.paused = true; form.menuPage = NativeMenuPage.Main; phase = 1; menuStarted = t;
                            lastPresent = 0;
                        }
                        else if (phase == 1)
                        {
                            if (gpu.LiveSurfaceVisible && gpu.LastLiveStatus != null && gpu.LastLiveStatus.FrameShellOk &&
                                gpu.LastLiveStatus.FrameWidth == form.ClientSize.Width && gpu.LastLiveStatus.FrameHeight == form.ClientSize.Height)
                                menuChecked = true;
                            if (t - menuStarted >= 1 && menuChecked) { form.paused = false; phase = 2; }
                        }
                        if (t > 6 && !resized) { form.ClientSize = new Size(1280, 720); resized = true; }
                        if (t > 8 && !fullscreen)
                        {
                            form.FormBorderStyle = FormBorderStyle.None;
                            form.Bounds = Screen.PrimaryScreen.Bounds; fullscreen = true;
                        }
                        if (t > 9.5 && !minimized)
                        {
                            form.WindowState = FormWindowState.Minimized;
                            minimized = true; lastPresent = 0; restoreTimer.Start();
                        }
                        form.playerHp = 1000;
                        if (split) { form.splitSecondPlayer.Hp = 1000; form.splitSecondPlayer.Angle = angle - Math.Sin(t * .7) * .65; }
                        form.playerAngle = angle + Math.Sin(t * .8) * .65;
                        if (t >= 12)
                        {
                            RequireShooter(acknowledged > 80 && finalSwaps >= acknowledged, "Live loop stopped swapping.");
                            RequireShooter(menuChecked && resized && fullscreen && minimized && restored, "Presentation transitions not covered.");
                            if (map == "bunker" && split && vsync)
                            {
                                string previousFailure = Environment.GetEnvironmentVariable("DEAD_SIGNAL_SHOOTER_FORCE_FAILURE");
                                int acknowledgedBeforeFailure = form.presentedFrameSerial;
                                form.generatedFrameSerial++;
                                try
                                {
                                    Environment.SetEnvironmentVariable("DEAD_SIGNAL_SHOOTER_FORCE_FAILURE", "1");
                                    RequireShooter(!form.PresentReadyGameplayFrame(), "Injected GPU failure was acknowledged.");
                                    RequireShooter(form.presentedFrameSerial == acknowledgedBeforeFailure && !gpu.LiveSurfaceVisible,
                                        "Failed GPU frame advanced presentation or concealed fallback.");
                                    DeadSignalRendererSettings.ConsumeFallbackDiagnostics(); // Synthetic fault must not submit a real-player diagnostic.
                                    using (var image = new Bitmap(form.ClientSize.Width, form.ClientSize.Height))
                                    using (var graphicsTarget = System.Drawing.Graphics.FromImage(image))
                                        form.OnPaint(new PaintEventArgs(graphicsTarget, form.ClientRectangle));
                                    RequireShooter(form.shooterDirectFrame.CpuReady && form.presentedFrameSerial == form.generatedFrameSerial,
                                        "CPU fallback did not reconstruct and acknowledge the failed frame.");
                                }
                                finally { Environment.SetEnvironmentVariable("DEAD_SIGNAL_SHOOTER_FORCE_FAILURE", previousFailure); }
                                Console.WriteLine("Live frame failure PASS: no false acknowledgement, child hidden, real CPU fallback reconstructs and presents.");
                            }
                            form.timer.Stop(); form.Close();
                        }
                    }
                    catch (Exception ex) { failure = ex; form.timer.Stop(); form.Close(); }
                };
                form.Shown += delegate { wall.Start(); form.clock.Restart(); form.EnableHighResolutionFrameTimer(); form.timer.Start(); };
                try { Application.Run(form); }
                finally
                {
                    form.timer.Stop(); form.DisableHighResolutionFrameTimer();
                    if (form.renderer != null) form.renderer.Dispose();
                    form.ClearShooterCapture(); form.assets.Dispose(); form.audio.Dispose(); form.socketClient.Dispose();
                    form.performance.Dispose(); form.frame.Dispose(); form.splitViewFrame.Dispose(); form.menuHitScratch.Dispose();
                    form.drawCache.Dispose(); form.timer.Dispose();
                }
                if (failure != null) throw new InvalidOperationException(map + " presentation loop failed.", failure);
                RequireShooter(intervals.Count > 40, "Insufficient real-loop presentation samples.");
                intervals.Sort(); work.Sort();
                Console.WriteLine(map + (split ? "/split" : "/solo") + " vsync=" + vsync + " applied=" + vsyncApplied + " real window loop: acknowledged=" + acknowledged + " swaps=" + finalSwaps +
                    " interval median=" + intervals[intervals.Count / 2].ToString("F2") + "ms p95=" + intervals[(int)(intervals.Count * .95)].ToString("F2") +
                    "ms max=" + intervals[intervals.Count - 1].ToString("F2") + "ms; tick work median=" + work[work.Count / 2].ToString("F2") +
                    "ms; fallback=0; GPU=" + graphics);
            }
        }
    }
}
