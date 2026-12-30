using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Windows.Forms;

namespace DeadSignalNative
{
    internal sealed partial class GameForm
    {
        private static void CheckGameBranding(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }

        private Point GameBrandingTestHitPoint(MenuHitTarget hit)
        {
            CheckGameBranding(hit != null, "Requested branding menu action has no visible mouse target.");
            Rectangle viewport = gameRect;
            Rectangle target = hit.Rect;
            return new Point(viewport.X + (target.X + target.Width / 2) * viewport.Width / RenderWidth,
                viewport.Y + (target.Y + target.Height / 2) * viewport.Height / RenderHeight);
        }

        private void RenderGameBrandingTestMenu(Bitmap target)
        {
            WindowState = FormWindowState.Normal;
            ClientSize = target.Size;
            CalculateGameRect();
            using (Graphics g = Graphics.FromImage(target))
            {
                OnPaint(new PaintEventArgs(g, new Rectangle(Point.Empty, target.Size)));
            }
        }

        internal static void RunGameBrandingSelfTest()
        {
            string previous = Profile.TestDataDirectory;
            Profile.TestDataDirectory = Path.Combine(Path.GetTempPath(), "death-hand-branding-" + Guid.NewGuid().ToString("N"));
            string output = Path.Combine(Directory.GetCurrentDirectory(), "outputs", "diagnostics",
                "branding_" + NativeServerClient.ProtocolVersion.Replace('.', '_'), ClientEdition);
            Directory.CreateDirectory(output);
            try
            {
                using (GameForm form = new GameForm(true, new Profile { Username = "Operator", ProfileId = "branding-test" }))
                using (Bitmap reference = new Bitmap(1280, 720, PixelFormat.Format32bppPArgb))
                using (Bitmap gpu = new Bitmap(1280, 720, PixelFormat.Format32bppPArgb))
                using (DeadSignalOpenGlProductionPresentControl control = new DeadSignalOpenGlProductionPresentControl())
                {
                    form.LoadContentForCurrentMap();
                    form.ApplyRendererMode(DeadSignalRendererSettings.Gdi, false);
                    form.onlineReady = false;
                    form.onlineMessage = "";
                    form.running = false;
                    form.paused = false;
                    form.gameOver = false;
                    CheckGameBranding(GameBrandingLabel == "Death Hand " + NativeServerClient.ProtocolVersion + " by Melodium House",
                        "Branding does not derive its version from the client protocol.");
                    CheckGameBranding(GameDeveloperCredit == "Developed by Joseph Leo Hickey III (JLH3)" &&
                        GamePublisherCredit == "Published by Melodium House", "Credits attribution changed.");

                    int navigationChecks = 0;
                    foreach (NativeMenuPage entry in new[] { NativeMenuPage.Main, NativeMenuPage.Profiles,
                        NativeMenuPage.Profile, NativeMenuPage.Settings, NativeMenuPage.Pause })
                    {
                        form.running = entry == NativeMenuPage.Pause;
                        form.paused = form.running;
                        foreach (string input in new[] { "keyboard", "controller", "mouse" })
                        {
                            form.menuPage = entry;
                            form.menuIndex = Array.IndexOf(form.MenuItems(), "Credits");
                            int selected = form.menuIndex;
                            CheckGameBranding(selected >= 0, entry + " has no Credits action.");
                            string[] original = form.GameMenuItemsWithoutCredits();
                            foreach (string action in original)
                                CheckGameBranding(Array.IndexOf(form.MenuItems(), action) >= 0, entry + " lost an existing action: " + action);
                            form.menuStatus = "Return state";
                            form.modernNoticeOpen = false;
                            form.InvalidateMenuHitTargets();
                            form.RenderGameBrandingTestMenu(reference);
                            if (input == "keyboard") form.HandleMenuKey(new KeyEventArgs(Keys.Enter));
                            else if (input == "controller")
                            {
                                form.profile.ControllerEnabled = true;
                                form.previousControllerState = new NativeGamepadState { Connected = true };
                                form.controllerState = new NativeGamepadState { Connected = true, Buttons = NativeXInput.A };
                                form.UpdateControllerMenu(0.2);
                            }
                            else
                            {
                                MenuHitTarget hit = form.menuHitTargets.Find(delegate(MenuHitTarget h)
                                    { return h.Kind == "menu" && h.MenuItemIndex == selected; });
                                CheckGameBranding(form.HandleMenuClick(form.GameBrandingTestHitPoint(hit)), "Credits mouse selection failed.");
                            }
                            CheckGameBranding(form.menuPage == NativeMenuPage.Credits && form.menuIndex == 0,
                                input + " did not open Credits from " + entry);
                            CheckGameBranding(!form.mouseActive && form.MenuItems().Length == 1 && form.MenuItems()[0] == "Back",
                                "Credits captures the gameplay mouse or lacks a Back action.");
                            form.RenderGameBrandingTestMenu(reference);
                            if (input == "keyboard") form.HandleMenuKey(new KeyEventArgs(Keys.Escape));
                            else if (input == "controller")
                            {
                                form.previousControllerState = new NativeGamepadState { Connected = true };
                                form.controllerState = new NativeGamepadState { Connected = true, Buttons = NativeXInput.B };
                                form.UpdateControllerMenu(0.2);
                            }
                            else
                            {
                                MenuHitTarget hit = form.menuHitTargets.Find(delegate(MenuHitTarget h) { return h.Kind == "menuBack"; });
                                CheckGameBranding(form.HandleMenuClick(form.GameBrandingTestHitPoint(hit)), "Credits mouse Back failed.");
                            }
                            CheckGameBranding(form.menuPage == entry && form.menuIndex == selected && form.menuStatus == "Return state",
                                input + " did not restore Credits entry state.");
                            CheckGameBranding(form.paused == (entry == NativeMenuPage.Pause), "Credits changed the match pause state.");
                            navigationChecks++;
                        }
                    }

                    form.running = false; form.paused = false;
                    form.menuPage = NativeMenuPage.Main; form.menuIndex = 0; form.menuStatus = "";
                    form.controllerState = new NativeGamepadState();
                    form.modernControllerHints = false;
                    form.RenderGameBrandingTestMenu(reference);
                    reference.Save(Path.Combine(output, "main_menu_reference.png"), ImageFormat.Png);
                    control.Size = reference.Size;
                    IntPtr handle = control.Handle;
                    control.CaptureGameBrandingMenu(reference, gpu);
                    gpu.Save(Path.Combine(output, "main_menu_gpu_upload.png"), ImageFormat.Png);
                    double mean, bad;
                    CompareShooterImages(reference, gpu, out mean, out bad);
                    CheckGameBranding(mean < 0.6 && bad < 0.005, "Menu GPU upload differs from actual menu reference.");

                    form.menuIndex = Array.IndexOf(form.MenuItems(), "Credits");
                    form.ExecuteMenuAction();
                    form.RenderGameBrandingTestMenu(reference);
                    reference.Save(Path.Combine(output, "credits_reference.png"), ImageFormat.Png);
                    control.CaptureGameBrandingMenu(reference, gpu);
                    gpu.Save(Path.Combine(output, "credits_gpu_upload.png"), ImageFormat.Png);
                    CompareShooterImages(reference, gpu, out mean, out bad);
                    CheckGameBranding(mean < 0.6 && bad < 0.005, "Credits GPU upload differs from actual menu reference.");

                    foreach (Size size in new[] { new Size(960, 540), new Size(1280, 720), new Size(1920, 1080), new Size(2560, 1080) })
                    using (Bitmap layout = new Bitmap(size.Width, size.Height, PixelFormat.Format32bppPArgb))
                    {
                        form.RenderGameBrandingTestMenu(layout);
                        Rectangle footer = form.GameBrandingFooterBounds();
                        Rectangle viewport = form.gameRect;
                        CheckGameBranding(!viewport.IntersectsWith(footer), "Branding overlaps the game/HUD viewport at " + size);
                        CheckGameBranding(footer.Left == 0 && footer.Bottom == size.Height,
                            "Branding is not anchored to the window bottom-left.");
                        CheckGameBranding(form.menuHitTargets.TrueForAll(delegate(MenuHitTarget h)
                            { return h.Rect.Left >= 0 && h.Rect.Top >= 0 && h.Rect.Right <= form.RenderWidth && h.Rect.Bottom <= form.RenderHeight; }),
                            "Credits navigation target escaped the viewport.");
                        using (Graphics g = Graphics.FromImage(layout))
                            CheckGameBranding(g.MeasureString(GameBrandingLabel, form.MenuFont(8.5f)).Width < size.Width - 140,
                                "Full branding text does not fit at " + size);
                        layout.Save(Path.Combine(output, "credits_" + size.Width + "x" + size.Height + ".png"), ImageFormat.Png);
                    }

                    // The footer lives outside the GL child, never inside a P1/P2 HUD or a world framebuffer.
                    foreach (string mode in new[] { HordeGameMode, DeathmatchGameMode, ExplorationSmpGameMode })
                    foreach (bool split in new[] { false, true })
                    {
                        form.activeGameMode = mode; form.splitScreenActive = split;
                        form.CalculateGameRect();
                        Rectangle viewport = form.gameRect;
                        CheckGameBranding(!viewport.IntersectsWith(form.GameBrandingFooterBounds()),
                            "Branding would cover " + mode + (split ? " split-screen" : " solo") + " gameplay.");
                    }
                    Console.WriteLine("Branding self-test PASS: " + navigationChecks + " keyboard/controller/mouse entry/back paths; four layouts; all-mode solo/split footer isolation; actual menu/credits production-present upload parity.");
                    Console.WriteLine("Menus use the existing high-resolution GDI UI in production; GPU-upload captures verify the real UI bitmap through the production GL presenter, not a separate GPU menu.");
                    Console.WriteLine("Clean screenshots: " + output);
                    form.ClearShooterCapture(); form.assets.Dispose(); form.audio.Dispose(); form.socketClient.Dispose();
                    form.frame.Dispose(); form.menuHitScratch.Dispose(); form.performance.Dispose(); form.drawCache.Dispose(); form.timer.Dispose();
                }
            }
            finally { Profile.TestDataDirectory = previous; ShooterCanvas.Active = null; }
        }
    }

    internal sealed partial class DeadSignalOpenGlProductionPresentControl
    {
        internal void CaptureGameBrandingMenu(Bitmap source, Bitmap capture)
        {
            DeadSignalOpenGlProductionPresentStatus status = PresentFrame(source, false, DeadSignalRendererSettings.FilterNearest, true);
            if (!status.FrameShellOk) throw new InvalidOperationException("Branding menu GL presentation failed: " + status.Error);
            string error;
            bool ok = context.Render(Color.Black, false, delegate(DeadSignalOpenGlFunctionLoader loader, int w, int h)
            {
                presenter.Render(frameTexture, w, h, AspectFit(source.Width, source.Height, w, h), false, false);
                CaptureSmpBackbuffer(loader, capture, w, h);
            }, out error);
            if (!ok) throw new InvalidOperationException("Branding menu GL capture failed: " + error);
        }
    }
}
