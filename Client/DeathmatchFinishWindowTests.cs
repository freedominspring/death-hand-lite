using System;
using System.Diagnostics;
using System.Drawing;
using System.Windows.Forms;

namespace DeadSignalNative
{
    internal sealed partial class GameForm
    {
        private static void TestDeathmatchFinishWindow(string map, bool split)
        {
            Exception failure = null;
            using (var form = new GameForm(true, new Profile { Username = "FinishWindow", ProfileId = "finish-window",
                ServerUrl = "http://127.0.0.1:1" }, true))
            {
                form.selectedMapIndex = map == "bunker" ? 0 : 1;
                form.pendingGameMode = form.activeGameMode = DeathmatchGameMode;
                form.LoadContentForCurrentMap();
                if (split)
                {
                    form.splitScreenActive = true;
                    form.splitSecondProfile = new Profile { Username = "FinishWindowTwo", ProfileId = "finish-window-two" };
                    form.splitSecondPlayer = new SplitScreenPlayerState { Username = "FinishWindowTwo",
                        ProfileId = "finish-window-two", Weapons = Weapon.CreateLoadout(form.content) };
                }
                form.ResetRun(); form.running = true; form.paused = form.gameOver = false;
                form.audio.Enabled = false; form.currentRunId = ""; form.playerHp = 10000;
                if (split) form.splitSecondPlayer.Hp = 10000;
                form.controllerPromptInFlight = form.splitScreenPromptInFlight = true;
                form.profileDirectoryReady = false;
                form.ClientSize = new Size(960, 540); form.CalculateGameRect();
                form.ApplyRendererMode(DeadSignalRendererSettings.ExperimentalGpu, false);
                var wall = new Stopwatch();
                long triggerSwapCount = 0;
                bool triggered = false, menuPainted = false;
                form.timer.Tick += delegate
                {
                    try
                    {
                        var gpu = form.renderer as ExperimentalGpuDeadSignalRenderer;
                        AuthorityCheck(gpu != null && form.rendererFallbackCount == 0, "win lost OpenGL renderer");
                        if (!triggered && wall.Elapsed.TotalSeconds > 1 && form.presentedFrameSerial > 2)
                        {
                            triggerSwapCount = gpu.LastLiveStatus == null ? 0 : gpu.LastLiveStatus.SwapCount;
                            form.kills = DeathmatchScoreLimit; form.score = 5000; triggered = true;
                        }
                        // Production OpenGL presents result menus on the same live surface.
                        var present = gpu.LastLiveStatus;
                        if (triggered && form.gameOver && form.IsMenuVisible() && gpu.LiveSurfaceVisible &&
                            present != null && present.FrameShellOk && present.SwapCount > triggerSwapCount &&
                            present.FrameWidth == form.ClientSize.Width && present.FrameHeight == form.ClientSize.Height)
                        {
                            AuthorityCheck(!form.running && form.paused, "win results did not stop gameplay");
                            using (var image = new Bitmap(960, 540))
                            using (var graphics = System.Drawing.Graphics.FromImage(image))
                                form.OnPaint(new PaintEventArgs(graphics, form.ClientRectangle));
                            AuthorityCheck(form.menuHitTargets.Count > 0, "win results have no interactive controls");
                            menuPainted = true; form.timer.Stop(); form.Close();
                        }
                        if (wall.Elapsed.TotalSeconds > 12) throw new InvalidOperationException("win never reached usable results: triggered=" +
                            triggered + " gameOver=" + form.gameOver + " menu=" + form.IsMenuVisible() + " live=" + gpu.LiveSurfaceVisible +
                            " targets=" + form.menuHitTargets.Count);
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
                if (failure != null) throw new InvalidOperationException(map + " finish window failed", failure);
                AuthorityCheck(triggered && menuPainted, "production win transition was not tested");
                Console.WriteLine(map + (split ? "/split" : "/solo") + " OpenGL win -> interactive results PASS");
            }
        }
    }
}

