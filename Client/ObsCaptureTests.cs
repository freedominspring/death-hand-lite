using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace DeadSignalNative
{
    internal static class ObsCaptureTests
    {
        public static void Run(string buildName)
        {
            string output = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "diagnostics", "obs_capture");
            Directory.CreateDirectory(output);
            using (Form form = new Form())
            using (DeadSignalOpenGlProductionPresentControl control = new DeadSignalOpenGlProductionPresentControl())
            using (Bitmap game = SolidFrame(128, 72, Color.FromArgb(20, 115, 165)))
            using (Bitmap capture = new Bitmap(384, 256, PixelFormat.Format32bppPArgb))
            {
                form.Text = buildName + " OBS Composition Self-Test";
                form.ClientSize = capture.Size;
                control.Bounds = form.ClientRectangle;
                form.Controls.Add(control);
                form.Show();
                control.CreateControl();
                control.GameplayViewport = new Rectangle(0, 8, 384, 216);
                using (Bitmap overlay = Footer(384, 256)) control.SetWindowOverlay(overlay);
                CheckDrawable(form, control);
                Require(control.CaptureBitmapForObsTest(game, capture).FrameShellOk, "Bitmap gameplay did not present.");
                CheckPixels(capture, Color.FromArgb(20, 115, 165));
                capture.Save(Path.Combine(output, "bitmap_window.png"), ImageFormat.Png);
                int uploaded = control.WindowOverlayUploads;
                Require(control.PresentFrame(game, false, "nearest").FrameShellOk, "Cached bitmap present failed.");
                Require(control.WindowOverlayUploads == uploaded, "Unchanged window overlay uploaded again.");

                ShooterDirectFrame shooter = new ShooterDirectFrame();
                shooter.Commands = new ShooterGpuFrame(128, 72);
                shooter.Commands.AddClear(Color.FromArgb(40, 150, 65));
                shooter.Ready = true; shooter.Serial = 1;
                try
                {
                    Require(control.PresentShooterFrame(shooter, false, "nearest", capture).FrameShellOk,
                        "GPU shooter window did not present.");
                    CheckPixels(capture, Color.FromArgb(40, 150, 65));
                    capture.Save(Path.Combine(output, "shooter_window.png"), ImageFormat.Png);
                    Require(control.WindowOverlayUploads == uploaded, "Shooter present reuploaded an unchanged UI raster.");

                    using (Bitmap menu = SolidFrame(384, 256, Color.FromArgb(95, 40, 115)))
                    {
                        using (Graphics graphics = Graphics.FromImage(menu))
                        using (SolidBrush brush = new SolidBrush(Color.Cyan)) graphics.FillRectangle(brush, 12, 12, 48, 32);
                        Require(control.PresentWindowFrame(menu, false, "nearest", true, capture).FrameShellOk,
                            "Full-client menu did not present.");
                        Require(Close(capture.GetPixel(24, 24), Color.Cyan), "Menu top-left marker was letterboxed or hidden.");
                        Require(Close(capture.GetPixel(192, 246), Color.FromArgb(95, 40, 115)),
                            "Stale gameplay footer covered the menu.");
                        capture.Save(Path.Combine(output, "menu_window.png"), ImageFormat.Png);
                    }
                    Require(control.PresentShooterFrame(shooter, false, "nearest", capture).FrameShellOk,
                        "Menu-to-shooter resume failed.");
                    CheckPixels(capture, Color.FromArgb(40, 150, 65));
                    control.RecreateSmpHandleForTest();
                    CheckDrawable(form, control);
                    Require(control.PresentShooterFrame(shooter, false, "nearest", capture).FrameShellOk,
                        "Recreated drawable did not present.");
                    CheckPixels(capture, Color.FromArgb(40, 150, 65));
                    Require(control.WindowOverlayUploads == uploaded + 1, "Recreated context did not restore its UI texture.");

                    control.SetWindowOverlay(null);
                    Require(control.PresentShooterFrame(shooter, false, "nearest", capture).FrameShellOk, "Cleared overlay failed.");
                    Require(Close(capture.GetPixel(192, 246), Color.Black), "Cleared footer remained in the drawable.");
                    string previous = Environment.GetEnvironmentVariable("DEAD_SIGNAL_SHOOTER_FORCE_FAILURE");
                    try
                    {
                        Environment.SetEnvironmentVariable("DEAD_SIGNAL_SHOOTER_FORCE_FAILURE", "1");
                        Require(control.PresentShooterFrame(shooter, false, "nearest").Failed, "Forced GPU failure was ignored.");
                    }
                    finally { Environment.SetEnvironmentVariable("DEAD_SIGNAL_SHOOTER_FORCE_FAILURE", previous); }
                    Require(control.PresentShooterFrame(shooter, false, "nearest").FrameShellOk, "GPU failed to recover after diagnostic failure.");

                    form.ClientSize = new Size(480, 320);
                    control.Bounds = form.ClientRectangle;
                    control.GameplayViewport = new Rectangle(0, 10, 480, 270);
                    using (Bitmap overlay = Footer(480, 320)) control.SetWindowOverlay(overlay);
                    using (Bitmap resized = new Bitmap(480, 320, PixelFormat.Format32bppPArgb))
                    {
                        Require(control.PresentShooterFrame(shooter, false, "nearest", resized).FrameShellOk, "Resized capture failed.");
                        Require(Close(resized.GetPixel(240, 300), Color.Gold), "Resized footer did not fill the full-client drawable.");
                        Require(Close(resized.GetPixel(240, 145), Color.FromArgb(40, 150, 65)), "Resized gameplay viewport was misplaced.");
                        resized.Save(Path.Combine(output, "resized_window.png"), ImageFormat.Png);
                    }
                }
                finally { shooter.Dispose(); }
            }
            Console.WriteLine("OBS composition self-test PASS: own DC/root HWND, transparent input, bitmap/shooter/menu/footer, cached UI, handle recreation, resize and GPU failure recovery.");
            Console.WriteLine("Evidence: " + output);
            Console.WriteLine("These are GL backbuffer tests, not proof of an OBS hook. Run the isolated OBS preview test for that.");
        }

        public static void RunPreview(string buildName, int durationSeconds = 90)
        {
            using (Form form = new Form())
            using (DeadSignalOpenGlProductionPresentControl control = new DeadSignalOpenGlProductionPresentControl())
            using (Timer timer = new Timer())
            using (Bitmap menu = SolidFrame(640, 400, Color.FromArgb(85, 35, 110)))
            {
                form.Text = "Death Hand OBS Capture Probe " + buildName;
                form.ClientSize = menu.Size;
                form.StartPosition = FormStartPosition.CenterScreen;
                control.Bounds = form.ClientRectangle;
                form.Controls.Add(control);
                control.GameplayViewport = new Rectangle(0, 0, 640, 360);
                using (Bitmap overlay = Footer(640, 400)) control.SetWindowOverlay(overlay);
                using (Graphics graphics = Graphics.FromImage(menu))
                using (SolidBrush brush = new SolidBrush(Color.Cyan))
                {
                    graphics.FillRectangle(brush, 16, 16, 160, 80);
                    graphics.FillRectangle(Brushes.Gold, 0, 376, 640, 24);
                }
                ShooterDirectFrame frame = new ShooterDirectFrame();
                frame.Commands = new ShooterGpuFrame(320, 180); frame.Ready = true;
                Stopwatch elapsed = Stopwatch.StartNew();
                timer.Interval = 33;
                timer.Tick += delegate
                {
                    if (elapsed.Elapsed.TotalSeconds > Math.Max(30, Math.Min(600, durationSeconds))) { form.Close(); return; }
                    bool showMenu = ((int)elapsed.Elapsed.TotalSeconds / 5) % 2 == 0;
                    if (showMenu) control.PresentWindowFrame(menu, false, "nearest");
                    else
                    {
                        frame.Serial++;
                        frame.Commands.Clear(Color.FromArgb(20, 115, 165));
                        frame.Commands.AddClear(Color.Red, new Rectangle((frame.Serial * 3) % 260, 60, 60, 60));
                        control.PresentShooterFrame(frame, false, "nearest");
                    }
                };
                form.Shown += delegate { timer.Start(); };
                try { Application.Run(form); }
                finally { timer.Stop(); frame.Dispose(); }
            }
        }

#if OBS_CAPTURE_STANDALONE
        [STAThread]
        public static int Main(string[] args)
        {
            try
            {
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                if (args.Length > 0 && args[0] == "--obs-capture-preview") RunPreview("Standalone", args.Length > 1 ? int.Parse(args[1]) : 90);
                else Run("Standalone");
                return 0;
            }
            catch (Exception exception) { Console.Error.WriteLine(exception); return 1; }
        }
#endif

        private static Bitmap SolidFrame(int width, int height, Color color)
        {
            Bitmap frame = new Bitmap(width, height, PixelFormat.Format32bppPArgb);
            using (Graphics graphics = Graphics.FromImage(frame)) graphics.Clear(color);
            return frame;
        }

        private static Bitmap Footer(int width, int height)
        {
            Bitmap frame = SolidFrame(width, height, Color.Transparent);
            using (Graphics graphics = Graphics.FromImage(frame))
            {
                graphics.FillRectangle(Brushes.Gold, 0, height - 24, width, 24);
                using (SolidBrush translucent = new SolidBrush(Color.FromArgb(128, 255, 0, 0)))
                    graphics.FillRectangle(translucent, 16, 64, 24, 24);
            }
            return frame;
        }

        private static void CheckPixels(Bitmap capture, Color gameplay)
        {
            Require(Close(capture.GetPixel(192, 116), gameplay), "Gameplay disappeared beneath a window overlay.");
            Require(Close(capture.GetPixel(192, 246), Color.Gold), "GDI-style footer is missing from the GL backbuffer.");
            Require(Close(capture.GetPixel(192, 2), Color.Black), "Gameplay viewport origin did not preserve its top letterbox.");
            Color blended = capture.GetPixel(24, 72);
            Require(Math.Abs(blended.R - (128 + gameplay.R * 127 / 255)) <= 3 &&
                Math.Abs(blended.G - gameplay.G * 127 / 255) <= 3, "Premultiplied UI overlay blend is incorrect.");
        }

        private static void CheckDrawable(Form form, DeadSignalOpenGlProductionPresentControl control)
        {
            IntPtr first = DeadSignalWglNative.GetDC(control.Handle), second = DeadSignalWglNative.GetDC(control.Handle);
            try
            {
                Require(first != IntPtr.Zero && first == second, "OpenGL child does not have a stable own DC.");
                Require(WindowFromDC(first) == control.Handle, "Device context no longer resolves to its child HWND.");
                Require(GetAncestor(control.Handle, 2) == form.Handle, "OBS cannot resolve the drawable's root HWND.");
                Require(SendMessage(control.Handle, 0x0084, IntPtr.Zero, IntPtr.Zero) == new IntPtr(-1),
                    "OpenGL child swallowed parent input hit-testing.");
                Require(!control.TabStop, "OpenGL child entered the keyboard tab order.");
            }
            finally { DeadSignalWglNative.ReleaseDC(control.Handle, first); DeadSignalWglNative.ReleaseDC(control.Handle, second); }
        }

        private static bool Close(Color a, Color b)
        {
            return Math.Abs(a.R - b.R) <= 3 && Math.Abs(a.G - b.G) <= 3 && Math.Abs(a.B - b.B) <= 3 && Math.Abs(a.A - b.A) <= 3;
        }
        private static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }
        [DllImport("user32.dll")] private static extern IntPtr WindowFromDC(IntPtr dc);
        [DllImport("user32.dll")] private static extern IntPtr GetAncestor(IntPtr window, uint flags);
        [DllImport("user32.dll")] private static extern IntPtr SendMessage(IntPtr window, uint message, IntPtr wParam, IntPtr lParam);
    }

    internal sealed partial class DeadSignalOpenGlProductionPresentControl
    {
        internal DeadSignalOpenGlProductionPresentStatus CaptureBitmapForObsTest(Bitmap frame, Bitmap capture)
        {
            return PresentFrameCore(frame, false, "nearest", true, false, capture);
        }
    }
}
