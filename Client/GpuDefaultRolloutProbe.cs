using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;

namespace DeadSignalNative
{
    internal static class GpuDefaultRolloutProbe
    {
        private const int Width = 960;
        private const int Height = 540;
        private const double DiffPassPercent = 0.02;

        public static void Run(string buildName)
        {
            string cleanBuild = string.IsNullOrWhiteSpace(buildName) ? "Client" : buildName.Trim();
            string root = AppDomain.CurrentDomain.BaseDirectory;
            string stamp = DateTime.UtcNow.ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture);
            string outputDir = Path.Combine(root, "diagnostics", "gpu_default_rollout", "gpu_default_rollout_" + SafeName(cleanBuild) + "_" + stamp);
            Directory.CreateDirectory(outputDir);

            List<RolloutCheck> checks = new List<RolloutCheck>();
            AddCheck(checks, "Default renderer is Auto GPU", DeadSignalRendererSettings.DefaultRenderer == DeadSignalRendererSettings.AutoGpu && new Profile().RendererMode == DeadSignalRendererSettings.AutoGpu, "Fresh profiles should request Auto GPU compatibility presentation.");
            AddCheck(checks, "Auto GPU resolves to GPU candidate", DeadSignalRendererSettings.EffectiveRenderer(DeadSignalRendererSettings.AutoGpu) == DeadSignalRendererSettings.ExperimentalGpu, "Auto mode should select the GPU candidate when the renderer can be created.");
            AddCheck(checks, "Unknown renderer values fall back safely", DeadSignalRendererSettings.Normalize("broken_renderer") == DeadSignalRendererSettings.Gdi, "Bad save-file values should route to GDI.");
            AddCheck(checks, "Renderer cycle includes all modes", DeadSignalRendererSettings.Next(DeadSignalRendererSettings.AutoGpu) == DeadSignalRendererSettings.Gdi && DeadSignalRendererSettings.Next(DeadSignalRendererSettings.Gdi) == DeadSignalRendererSettings.ExperimentalGpu && DeadSignalRendererSettings.Next(DeadSignalRendererSettings.ExperimentalGpu) == DeadSignalRendererSettings.AutoGpu, "Settings menu should cycle Auto GPU, GDI, and Experimental GPU.");
            AddCheck(checks, "Render scale normalizes", DeadSignalRendererSettings.RenderScaleValue("90") == 0.90 && DeadSignalRendererSettings.NormalizeRenderScale("0.67") == "67", "Render scale choices are clamped to supported values.");
            AddCheck(checks, "Texture filtering normalizes", DeadSignalRendererSettings.NormalizeTextureFiltering("linear") == DeadSignalRendererSettings.FilterLinear && DeadSignalRendererSettings.NormalizeTextureFiltering("weird") == DeadSignalRendererSettings.FilterNearest, "Filtering should stay in known modes.");
            AddCheck(checks, "Split quality normalizes", DeadSignalRendererSettings.NormalizeSplitScreenQuality("max_fps") == DeadSignalRendererSettings.SplitQualityPerformance && DeadSignalRendererSettings.SplitScreenQualityLabel("balanced") == "Balanced", "Split-screen quality maps cleanly to menu labels.");
            AddCheck(checks, "FPS cap normalizes", DeadSignalRendererSettings.FpsCapValue("144") == 144 && DeadSignalRendererSettings.FpsCapValue("unlimited") == 0 && DeadSignalRendererSettings.NormalizeFpsCap("bad") == DeadSignalRendererSettings.Fps60, "Frame pacing settings remain bounded.");

            string gdiPath = Path.Combine(outputDir, "fallback_gdi.png");
            string autoPath = Path.Combine(outputDir, "fallback_auto_gpu.png");
            double diff = CaptureFallbackDiff(gdiPath, autoPath);
            AddCheck(checks, "Auto GPU compatibility presentation matches GDI", diff <= DiffPassPercent, "Auto GPU should present the completed compatibility frame unless an explicit OpenGL diagnostic flag is enabled. Diff=" + diff.ToString("0.0000", CultureInfo.InvariantCulture) + "%.");

            string clientVersion = NativeServerClient.ProtocolVersion;
            string socketVersion = SocketProtocolVersion();
            string versionTxt = ReadTrimmed(Path.Combine(root, "VERSION.txt"));
            string serverText = SafeReadAllText(ServerFileFor(root));
            AddCheck(checks, "Client version constants agree", clientVersion == socketVersion && clientVersion == versionTxt, "HTTP, socket, and client VERSION.txt should agree.");
            AddCheck(checks, "Adjacent server version matches client", !string.IsNullOrEmpty(serverText) && serverText.IndexOf("SERVER_VERSION = \"" + clientVersion + "\"", StringComparison.Ordinal) >= 0, "Server should reject mismatched clients and accept this build.");

            string csvPath = Path.Combine(outputDir, "gpu_default_rollout.csv");
            string reportPath = Path.Combine(outputDir, "gpu_default_rollout_report.md");
            WriteCsv(csvPath, checks);
            WriteReport(reportPath, cleanBuild, checks, diff, gdiPath, autoPath);

            bool passed = true;
            for (int i = 0; i < checks.Count; i++) if (!checks[i].Passed) passed = false;

            Console.WriteLine("GPU default rollout probe complete.");
            Console.WriteLine("Folder: " + outputDir);
            Console.WriteLine("Report: " + reportPath);
            Console.WriteLine("CSV: " + csvPath);
            for (int i = 0; i < checks.Count; i++)
            {
                RolloutCheck c = checks[i];
                Console.WriteLine(c.Name + ": " + (c.Passed ? "pass" : "fail"));
            }
            if (!passed) throw new InvalidOperationException("GPU default rollout probe failed. See report: " + reportPath);
        }

        private static double CaptureFallbackDiff(string gdiPath, string autoPath)
        {
            using (Bitmap source = new Bitmap(Width, Height, PixelFormat.Format32bppPArgb))
            {
                using (Graphics g = Graphics.FromImage(source))
                {
                    Configure(g);
                    g.Clear(Color.FromArgb(9, 10, 13));
                    using (LinearGradientBrush sky = new LinearGradientBrush(new Rectangle(0, 0, Width, Height / 2), Color.FromArgb(30, 50, 64), Color.FromArgb(7, 9, 13), 90f))
                    using (LinearGradientBrush floor = new LinearGradientBrush(new Rectangle(0, Height / 2, Width, Height / 2), Color.FromArgb(45, 40, 34), Color.FromArgb(9, 8, 7), 90f))
                    {
                        g.FillRectangle(sky, 0, 0, Width, Height / 2);
                        g.FillRectangle(floor, 0, Height / 2, Width, Height / 2);
                    }
                    using (SolidBrush wall = new SolidBrush(Color.FromArgb(210, 122, 114, 95)))
                    using (SolidBrush zombie = new SolidBrush(Color.FromArgb(230, 98, 150, 72)))
                    using (SolidBrush ui = new SolidBrush(Color.FromArgb(210, 18, 16, 13)))
                    using (Pen gold = new Pen(Color.FromArgb(230, 194, 142, 50), 3f))
                    {
                        for (int i = 0; i < 28; i++)
                        {
                            int x = i * 38;
                            int h = 80 + (i * 31 % 210);
                            g.FillRectangle(wall, x, Height / 2 - h / 2, 34, h);
                        }
                        for (int i = 0; i < 10; i++)
                        {
                            int x = 140 + i * 74;
                            int y = 342 + (i % 3) * 26;
                            g.FillEllipse(zombie, x, y, 42, 70);
                        }
                        g.FillRectangle(ui, 0, Height - 78, Width, 78);
                        g.DrawLine(gold, 0, Height - 78, Width, Height - 78);
                    }
                    using (Font font = new Font("Consolas", 20f, FontStyle.Bold))
                    using (SolidBrush text = new SolidBrush(Color.FromArgb(245, 238, 206)))
                    {
                        g.DrawString("AUTO GPU ROLLOUT FRAME", font, text, 28, 26);
                    }
                }

                using (Bitmap gdi = Present(source, DeadSignalRendererSettings.Gdi))
                using (Bitmap auto = Present(source, DeadSignalRendererSettings.AutoGpu))
                {
                    gdi.Save(gdiPath, ImageFormat.Png);
                    auto.Save(autoPath, ImageFormat.Png);
                    return PixelDifferencePercent(gdi, auto);
                }
            }
        }

        private static Bitmap Present(Bitmap source, string rendererMode)
        {
            Bitmap target = new Bitmap(Width, Height, PixelFormat.Format32bppPArgb);
            using (IDeadSignalRenderer renderer = DeadSignalRendererSettings.Create(rendererMode))
            using (Graphics g = Graphics.FromImage(target))
            {
                Configure(g);
                g.Clear(Color.Black);
                renderer.Present(g, new DeadSignalRenderPresentContext(source, new Rectangle(0, 0, Width, Height), true, null, true, null, 1.0, DeadSignalRendererSettings.FilterNearest, false));
            }
            return target;
        }

        private static void Configure(Graphics g)
        {
            g.CompositingQuality = CompositingQuality.HighSpeed;
            g.SmoothingMode = SmoothingMode.None;
            g.InterpolationMode = InterpolationMode.NearestNeighbor;
            g.PixelOffsetMode = PixelOffsetMode.Half;
        }

        private static double PixelDifferencePercent(Bitmap a, Bitmap b)
        {
            if (a.Width != b.Width || a.Height != b.Height) return 100.0;
            long total = (long)a.Width * a.Height;
            long different = 0;
            for (int y = 0; y < a.Height; y++)
            {
                for (int x = 0; x < a.Width; x++)
                {
                    if (a.GetPixel(x, y).ToArgb() != b.GetPixel(x, y).ToArgb()) different++;
                }
            }
            return total <= 0 ? 100.0 : different * 100.0 / total;
        }

        private static string SocketProtocolVersion()
        {
            FieldInfo field = typeof(NativeSocketIoClient).GetField("ProtocolVersion", BindingFlags.NonPublic | BindingFlags.Static);
            object value = field == null ? null : field.GetValue(null);
            return value == null ? "" : value.ToString();
        }

        private static string ServerFileFor(string root)
        {
            string serverDir = Path.GetFullPath(Path.Combine(root, "..", "Server"));
            string native = Path.Combine(serverDir, "server.js");
            if (File.Exists(native)) return native;
            string local = Path.Combine(serverDir, "local_server.js");
            if (File.Exists(local)) return local;
            return native;
        }

        private static void AddCheck(List<RolloutCheck> checks, string name, bool passed, string detail)
        {
            checks.Add(new RolloutCheck(name, passed, detail));
        }

        private static void WriteCsv(string path, List<RolloutCheck> checks)
        {
            using (StreamWriter writer = new StreamWriter(path, false, Encoding.UTF8))
            {
                writer.WriteLine("check,passed,detail");
                for (int i = 0; i < checks.Count; i++)
                {
                    RolloutCheck c = checks[i];
                    writer.WriteLine(Csv(c.Name) + "," + (c.Passed ? "1" : "0") + "," + Csv(c.Detail));
                }
            }
        }

        private static void WriteReport(string path, string buildName, List<RolloutCheck> checks, double diff, string gdiPath, string autoPath)
        {
            using (StreamWriter writer = new StreamWriter(path, false, Encoding.UTF8))
            {
                writer.WriteLine("# GPU Default Rollout Probe");
                writer.WriteLine();
                writer.WriteLine("Build: `" + buildName + "`");
                writer.WriteLine("Date UTC: `" + DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture) + "`");
                writer.WriteLine("Default renderer: `" + DeadSignalRendererSettings.Label(DeadSignalRendererSettings.DefaultRenderer) + "`");
                writer.WriteLine("Effective renderer: `" + DeadSignalRendererSettings.Label(DeadSignalRendererSettings.EffectiveRenderer(DeadSignalRendererSettings.DefaultRenderer)) + "`");
                writer.WriteLine();
                writer.WriteLine("Version 0.199 restores Auto GPU compatibility presentation as the default because the OpenGL live composition path still contains diagnostic geometry. The OpenGL live candidate remains available only when explicitly enabled for testing.");
                writer.WriteLine();
                writer.WriteLine("## Fallback Presentation");
                writer.WriteLine();
                writer.WriteLine("- GDI capture: `" + Path.GetFileName(gdiPath) + "`");
                writer.WriteLine("- Auto GPU capture: `" + Path.GetFileName(autoPath) + "`");
                writer.WriteLine("- Pixel diff: `" + diff.ToString("0.0000", CultureInfo.InvariantCulture) + "%`");
                writer.WriteLine();
                writer.WriteLine("## Checks");
                writer.WriteLine();
                writer.WriteLine("| Check | Result | Detail |");
                writer.WriteLine("|---|---|---|");
                for (int i = 0; i < checks.Count; i++)
                {
                    RolloutCheck c = checks[i];
                    writer.WriteLine("| " + EscapeMd(c.Name) + " | " + (c.Passed ? "pass" : "fail") + " | " + EscapeMd(c.Detail) + " |");
                }
            }
        }

        private static string SafeReadAllText(string path)
        {
            try { return File.Exists(path) ? File.ReadAllText(path) : ""; }
            catch { return ""; }
        }

        private static string ReadTrimmed(string path)
        {
            return SafeReadAllText(path).Trim();
        }

        private static string SafeName(string value)
        {
            string text = string.IsNullOrWhiteSpace(value) ? "client" : value.Trim().ToLowerInvariant();
            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                if (char.IsLetterOrDigit(c)) sb.Append(c);
                else if (sb.Length == 0 || sb[sb.Length - 1] != '_') sb.Append('_');
            }
            return sb.ToString().Trim('_');
        }

        private static string Csv(string value)
        {
            return "\"" + (value ?? "").Replace("\"", "\"\"") + "\"";
        }

        private static string EscapeMd(string value)
        {
            return (value ?? "").Replace("|", "\\|");
        }

        private sealed class RolloutCheck
        {
            public readonly string Name;
            public readonly bool Passed;
            public readonly string Detail;

            public RolloutCheck(string name, bool passed, string detail)
            {
                Name = name ?? "";
                Passed = passed;
                Detail = detail ?? "";
            }
        }
    }
}
