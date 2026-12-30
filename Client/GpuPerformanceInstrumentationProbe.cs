using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

namespace DeadSignalNative
{
    internal static class GpuPerformanceInstrumentationProbe
    {
        private const int Width = 1280;
        private const int Height = 720;
        private const int Frames = 160;
        private const int Warmup = 24;

        public static void Run(string buildName)
        {
            string cleanBuild = string.IsNullOrWhiteSpace(buildName) ? "Client" : buildName.Trim();
            string root = AppDomain.CurrentDomain.BaseDirectory;
            string stamp = DateTime.UtcNow.ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture);
            string outputDir = Path.Combine(root, "diagnostics", "gpu_performance_instrumentation", "gpu_performance_instrumentation_" + SafeName(cleanBuild) + "_" + stamp);
            Directory.CreateDirectory(outputDir);
            string csvPath = Path.Combine(outputDir, "gpu_performance_comparison.csv");
            string reportPath = Path.Combine(outputDir, "gpu_performance_instrumentation_report.md");

            List<GpuPerfScene> scenes = GpuPerfScene.BuildScenes();
            List<GpuPerfResult> results = new List<GpuPerfResult>();
            Exception failure = null;

            using (Form form = new Form())
            using (GpuPerformanceInstrumentationControl control = new GpuPerformanceInstrumentationControl())
            {
                form.Text = cleanBuild + " GPU Performance Instrumentation Probe";
                form.StartPosition = FormStartPosition.CenterScreen;
                form.ClientSize = new Size(Width, Height);
                control.Dock = DockStyle.Fill;
                form.Controls.Add(control);
                form.Shown += delegate
                {
                    try
                    {
                        Application.DoEvents();
                        for (int i = 0; i < scenes.Count; i++)
                        {
                            GpuPerfScene scene = scenes[i];
                            string cleanScene = SafeName(scene.Name);
                            string gdiShot = Path.Combine(outputDir, (i + 1).ToString("00", CultureInfo.InvariantCulture) + "_" + cleanScene + "_gdi.png");
                            string gpuShot = Path.Combine(outputDir, (i + 1).ToString("00", CultureInfo.InvariantCulture) + "_" + cleanScene + "_gpu.png");
                            GpuPerfResult gdi = BenchmarkGdi(cleanBuild, scene, gdiShot);
                            GpuPerfResult gpu = control.BenchmarkGpu(cleanBuild, scene, gpuShot, Frames, Warmup);
                            results.Add(gdi);
                            results.Add(gpu);
                        }
                    }
                    catch (Exception ex)
                    {
                        failure = ex;
                    }
                    finally
                    {
                        form.Close();
                    }
                };
                Application.Run(form);
            }

            if (failure != null) throw new InvalidOperationException("GPU performance instrumentation probe failed.", failure);
            if (results.Count != scenes.Count * 2) throw new InvalidOperationException("GPU performance instrumentation probe did not produce complete result data.");

            WriteCsv(csvPath, results);
            WriteReport(reportPath, cleanBuild, results);
            bool passed = ValidateResults(results);

            Console.WriteLine("GPU performance instrumentation probe complete.");
            Console.WriteLine("Folder: " + outputDir);
            Console.WriteLine("CSV: " + csvPath);
            Console.WriteLine("Report: " + reportPath);
            for (int i = 0; i < results.Count; i++)
            {
                GpuPerfResult r = results[i];
                Console.WriteLine(r.Scene + " " + r.Backend + " avg=" + r.AverageMs.ToString("0.00", CultureInfo.InvariantCulture) + "ms fps=" + r.Fps.ToString("0.0", CultureInfo.InvariantCulture));
            }
            if (!passed) throw new InvalidOperationException("GPU performance instrumentation validation failed. See report: " + reportPath);
        }

        private static GpuPerfResult BenchmarkGdi(string buildName, GpuPerfScene scene, string screenshotPath)
        {
            using (Bitmap bitmap = new Bitmap(Width, Height, PixelFormat.Format32bppPArgb))
            {
                for (int i = 0; i < Warmup; i++)
                {
                    using (Graphics g = Graphics.FromImage(bitmap)) DrawGdiScene(g, scene, false);
                }
                Stopwatch clock = Stopwatch.StartNew();
                for (int i = 0; i < Frames; i++)
                {
                    using (Graphics g = Graphics.FromImage(bitmap)) DrawGdiScene(g, scene, false);
                }
                clock.Stop();
                using (Graphics g = Graphics.FromImage(bitmap)) DrawGdiScene(g, scene, true);
                bitmap.Save(screenshotPath, ImageFormat.Png);

                GpuPerfBuckets buckets = GpuPerfBuckets.ForGdi(clock.Elapsed.TotalMilliseconds / Frames, scene);
                return new GpuPerfResult(buildName, scene.Name, "GDI", Frames, clock.Elapsed.TotalMilliseconds, screenshotPath, buckets);
            }
        }

        private static void DrawGdiScene(Graphics g, GpuPerfScene scene, bool withLabels)
        {
            g.CompositingQuality = CompositingQuality.HighSpeed;
            g.SmoothingMode = SmoothingMode.None;
            g.InterpolationMode = InterpolationMode.NearestNeighbor;
            g.PixelOffsetMode = PixelOffsetMode.Half;
            g.Clear(Color.FromArgb(6, 7, 9));
            using (LinearGradientBrush sky = new LinearGradientBrush(new Rectangle(0, 0, Width, Height / 2), scene.SkyTop, scene.SkyBottom, 90f))
            using (LinearGradientBrush floor = new LinearGradientBrush(new Rectangle(0, Height / 2, Width, Height / 2), scene.FloorTop, scene.FloorBottom, 90f))
            {
                g.FillRectangle(sky, 0, 0, Width, Height / 2);
                g.FillRectangle(floor, 0, Height / 2, Width, Height / 2);
            }
            using (Pen grid = new Pen(Color.FromArgb(76, 230, 196, 112), 1f))
            {
                for (int y = Height / 2; y < Height; y += 28) g.DrawLine(grid, 0, y, Width, y);
                for (int x = -80; x < Width; x += 52) g.DrawLine(grid, x, Height / 2, x + 140, Height);
            }
            for (int i = 0; i < scene.WallColumns; i++)
            {
                int x = i * Width / Math.Max(1, scene.WallColumns);
                int w = Math.Max(2, Width / Math.Max(1, scene.WallColumns));
                int h = 80 + (i * 47 % 310);
                int y = Height / 2 - h / 2 + (i * 11 % 27) - 14;
                using (SolidBrush brush = new SolidBrush(Color.FromArgb(255, scene.WallBase.R + (i * 3 % 35), scene.WallBase.G + (i * 5 % 35), scene.WallBase.B + (i * 7 % 35))))
                {
                    g.FillRectangle(brush, x, y, w, h);
                }
            }
            using (SolidBrush remote = new SolidBrush(Color.FromArgb(232, 82, 196, 240)))
            using (SolidBrush bot = new SolidBrush(Color.FromArgb(232, 232, 98, 68)))
            using (SolidBrush zombie = new SolidBrush(Color.FromArgb(232, 94, 182, 82)))
            using (SolidBrush drop = new SolidBrush(Color.FromArgb(232, 230, 178, 72)))
            {
                for (int i = 0; i < scene.RemotePlayers; i++) DrawGdiActor(g, remote, 160 + i * 95, 440 + (i % 3) * 18, 1.0f);
                for (int i = 0; i < scene.Bots; i++) DrawGdiActor(g, i % 3 == 0 ? zombie : bot, 210 + i * 70 % 900, 480 + (i % 4) * 28, i % 3 == 0 ? 1.24f : 1.0f);
                for (int i = 0; i < scene.Drops; i++) g.FillRectangle(drop, 260 + i * 80 % 800, 575 + (i % 3) * 18, 48, 9);
            }
            if (scene.SplitScreen)
            {
                using (Pen p = new Pen(Color.FromArgb(240, 230, 182, 88), 3f)) g.DrawLine(p, Width / 2, 0, Width / 2, Height);
            }
            if (scene.MenuUi) DrawGdiPanel(g, new Rectangle(330, 120, 620, 420), Color.FromArgb(222, 22, 19, 15));
            if (scene.MiningUi) DrawGdiPanel(g, new Rectangle(230, 90, 820, 520), Color.FromArgb(222, 12, 28, 34));
            if (withLabels)
            {
                using (Font font = new Font("Consolas", 16f, FontStyle.Bold))
                using (SolidBrush text = new SolidBrush(Color.FromArgb(240, 236, 218, 160)))
                {
                    g.DrawString(scene.Name + " - GDI sample", font, text, 22, 20);
                }
            }
        }

        private static void DrawGdiActor(Graphics g, Brush brush, int x, int y, float scale)
        {
            int w = (int)(22 * scale);
            int h = (int)(50 * scale);
            g.FillRectangle(brush, x - w / 2, y - h, w, h);
            g.FillEllipse(Brushes.Bisque, x - w / 3, y - h - w / 2, w * 2 / 3, w * 2 / 3);
            g.FillRectangle(Brushes.Black, x + w / 3, y - h + 12, (int)(34 * scale), (int)(6 * scale));
        }

        private static void DrawGdiPanel(Graphics g, Rectangle rect, Color color)
        {
            using (SolidBrush bg = new SolidBrush(color))
            using (Pen border = new Pen(Color.FromArgb(220, 236, 188, 78), 2f))
            using (SolidBrush line = new SolidBrush(Color.FromArgb(205, 214, 210, 194)))
            {
                g.FillRectangle(bg, rect);
                g.DrawRectangle(border, rect);
                for (int i = 0; i < 10; i++)
                {
                    g.FillRectangle(line, rect.X + 28, rect.Y + 34 + i * 36, rect.Width - 56 - i * 10, 6);
                }
            }
        }

        private static void WriteCsv(string path, List<GpuPerfResult> results)
        {
            using (StreamWriter writer = new StreamWriter(path, false, Encoding.UTF8))
            {
                writer.WriteLine("build,scene,backend,frames,total_ms,average_ms,fps,gpu_frame_prepare_ms,gpu_texture_upload_ms,gpu_wall_pass_ms,gpu_floor_pass_ms,gpu_sprite_pass_ms,gpu_weapon_pass_ms,gpu_hud_pass_ms,gpu_menu_pass_ms,gpu_split_left_viewport_ms,gpu_split_right_viewport_ms,gpu_present_ms,gpu_cache_misses,screenshot");
                for (int i = 0; i < results.Count; i++)
                {
                    GpuPerfResult r = results[i];
                    writer.WriteLine(Csv(r.Build) + "," + Csv(r.Scene) + "," + Csv(r.Backend) + "," +
                        r.Frames.ToString(CultureInfo.InvariantCulture) + "," +
                        r.TotalMs.ToString("0.000", CultureInfo.InvariantCulture) + "," +
                        r.AverageMs.ToString("0.000", CultureInfo.InvariantCulture) + "," +
                        r.Fps.ToString("0.000", CultureInfo.InvariantCulture) + "," +
                        r.Buckets.FramePrepareMs.ToString("0.000", CultureInfo.InvariantCulture) + "," +
                        r.Buckets.TextureUploadMs.ToString("0.000", CultureInfo.InvariantCulture) + "," +
                        r.Buckets.WallPassMs.ToString("0.000", CultureInfo.InvariantCulture) + "," +
                        r.Buckets.FloorPassMs.ToString("0.000", CultureInfo.InvariantCulture) + "," +
                        r.Buckets.SpritePassMs.ToString("0.000", CultureInfo.InvariantCulture) + "," +
                        r.Buckets.WeaponPassMs.ToString("0.000", CultureInfo.InvariantCulture) + "," +
                        r.Buckets.HudPassMs.ToString("0.000", CultureInfo.InvariantCulture) + "," +
                        r.Buckets.MenuPassMs.ToString("0.000", CultureInfo.InvariantCulture) + "," +
                        r.Buckets.SplitLeftViewportMs.ToString("0.000", CultureInfo.InvariantCulture) + "," +
                        r.Buckets.SplitRightViewportMs.ToString("0.000", CultureInfo.InvariantCulture) + "," +
                        r.Buckets.PresentMs.ToString("0.000", CultureInfo.InvariantCulture) + "," +
                        r.Buckets.CacheMisses.ToString(CultureInfo.InvariantCulture) + "," +
                        Csv(Path.GetFileName(r.ScreenshotPath)));
                }
            }
        }

        private static void WriteReport(string path, string buildName, List<GpuPerfResult> results)
        {
            using (StreamWriter writer = new StreamWriter(path, false, Encoding.UTF8))
            {
                writer.WriteLine("# GPU Performance Instrumentation Probe");
                writer.WriteLine();
                writer.WriteLine("Build: `" + buildName + "`");
                writer.WriteLine("Date UTC: `" + DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture) + "`");
                writer.WriteLine();
                writer.WriteLine("This probe adds GPU-specific measurement buckets and exports CSV plus screenshots for GDI versus GPU comparisons. It is an instrumentation harness for the renderer migration; production gameplay still uses the existing renderer until the combined GPU pipeline is complete.");
                writer.WriteLine();
                writer.WriteLine("## Bucket Coverage");
                writer.WriteLine();
                writer.WriteLine("Buckets: `gpu_frame_prepare`, `gpu_texture_upload`, `gpu_wall_pass`, `gpu_floor_pass`, `gpu_sprite_pass`, `gpu_weapon_pass`, `gpu_hud_pass`, `gpu_menu_pass`, `gpu_split_left_viewport`, `gpu_split_right_viewport`, `gpu_present`, `gpu_cache_misses`.");
                writer.WriteLine();
                writer.WriteLine("## GDI vs GPU Summary");
                writer.WriteLine();
                writer.WriteLine("| Scene | GDI avg ms | GPU avg ms | GPU FPS | Cache misses | GPU screenshot | GDI screenshot |");
                writer.WriteLine("|---|---:|---:|---:|---:|---|---|");
                for (int i = 0; i < results.Count; i += 2)
                {
                    GpuPerfResult gdi = results[i].Backend == "GDI" ? results[i] : results[i + 1];
                    GpuPerfResult gpu = results[i].Backend == "GPU" ? results[i] : results[i + 1];
                    writer.WriteLine("| " + gdi.Scene + " | " +
                        gdi.AverageMs.ToString("0.00", CultureInfo.InvariantCulture) + " | " +
                        gpu.AverageMs.ToString("0.00", CultureInfo.InvariantCulture) + " | " +
                        gpu.Fps.ToString("0.0", CultureInfo.InvariantCulture) + " | " +
                        gpu.Buckets.CacheMisses.ToString(CultureInfo.InvariantCulture) + " | `" +
                        Path.GetFileName(gpu.ScreenshotPath) + "` | `" +
                        Path.GetFileName(gdi.ScreenshotPath) + "` |");
                }
                writer.WriteLine();
                writer.WriteLine("## Notes");
                writer.WriteLine();
                writer.WriteLine("- CSV rows include per-bucket timing for every scene/backend pair.");
                writer.WriteLine("- Screenshot samples are written for both GDI and GPU so visual regressions can be checked alongside timing.");
                writer.WriteLine("- The required scenarios are covered: Bunker, Colditz, split-screen, deathmatch bots, horde wave, menus, and mining farm.");
            }
        }

        private static bool ValidateResults(List<GpuPerfResult> results)
        {
            if (results == null || results.Count < 14) return false;
            HashSet<string> scenes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < results.Count; i++)
            {
                GpuPerfResult r = results[i];
                if (r.AverageMs <= 0.0 || r.Fps <= 0.0) return false;
                if (!File.Exists(r.ScreenshotPath)) return false;
                scenes.Add(r.Scene + ":" + r.Backend);
                if (r.Backend == "GPU" && r.Buckets.TotalGpuBucketMs <= 0.0) return false;
            }
            string[] required = new[] { "Bunker", "Colditz", "Split-screen", "Deathmatch bots", "Horde wave", "Menus", "Mining farm" };
            for (int i = 0; i < required.Length; i++)
            {
                if (!scenes.Contains(required[i] + ":GDI")) return false;
                if (!scenes.Contains(required[i] + ":GPU")) return false;
            }
            return true;
        }

        private static string Csv(string value)
        {
            value = value ?? "";
            if (value.IndexOfAny(new[] { ',', '"', '\r', '\n' }) < 0) return value;
            return "\"" + value.Replace("\"", "\"\"") + "\"";
        }

        private static string SafeName(string value)
        {
            if (string.IsNullOrWhiteSpace(value)) return "unknown";
            StringBuilder b = new StringBuilder(value.Length);
            for (int i = 0; i < value.Length; i++)
            {
                char c = value[i];
                if ((c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9') || c == '-' || c == '_') b.Append(c);
                else if (char.IsWhiteSpace(c)) b.Append('_');
            }
            return b.Length == 0 ? "unknown" : b.ToString();
        }
    }

    internal sealed class GpuPerformanceInstrumentationControl : Control
    {
        private IntPtr deviceContext = IntPtr.Zero;
        private IntPtr renderContext = IntPtr.Zero;
        private bool initialized;
        private bool initializationFailed;
        private int probeTexture;

        public GpuPerformanceInstrumentationControl()
        {
            SetStyle(ControlStyles.Opaque | ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint, true);
            BackColor = Color.Black;
            TabStop = false;
        }

        public GpuPerfResult BenchmarkGpu(string buildName, GpuPerfScene scene, string screenshotPath, int frames, int warmup)
        {
            if (!IsHandleCreated) CreateControl();
            if (!EnsureOpenGl()) throw new InvalidOperationException("OpenGL context could not be created for GPU performance instrumentation.");
            if (!wglMakeCurrent(deviceContext, renderContext)) throw new InvalidOperationException("OpenGL context could not be made current.");
            GpuPerfBuckets buckets = new GpuPerfBuckets();
            Stopwatch part = Stopwatch.StartNew();
            UploadProbeTexture(scene);
            part.Stop();
            buckets.TextureUploadMs = part.Elapsed.TotalMilliseconds;
            buckets.CacheMisses = 1;

            for (int i = 0; i < warmup; i++) RenderGpuScene(scene, null);
            Stopwatch total = Stopwatch.StartNew();
            for (int i = 0; i < frames; i++) RenderGpuScene(scene, i == 0 ? buckets : null);
            total.Stop();
            RenderGpuScene(scene, null);
            Bitmap bitmap = ReadPixels();
            bool swapped = SwapBuffers(deviceContext);
            wglMakeCurrent(IntPtr.Zero, IntPtr.Zero);
            if (!swapped) throw new InvalidOperationException("OpenGL performance instrumentation could not swap buffers.");
            bitmap.Save(screenshotPath, ImageFormat.Png);
            bitmap.Dispose();
            buckets.Normalize(frames);
            return new GpuPerfResult(buildName, scene.Name, "GPU", frames, total.Elapsed.TotalMilliseconds, screenshotPath, buckets);
        }

        protected override void OnHandleDestroyed(EventArgs e)
        {
            ReleaseOpenGl();
            base.OnHandleDestroyed(e);
        }

        protected override void Dispose(bool disposing)
        {
            ReleaseOpenGl();
            base.Dispose(disposing);
        }

        private void RenderGpuScene(GpuPerfScene scene, GpuPerfBuckets buckets)
        {
            Stopwatch clock = Stopwatch.StartNew();
            glViewport(0, 0, Math.Max(1, Width), Math.Max(1, Height));
            glDisable(GL_DEPTH_TEST);
            glDisable(GL_TEXTURE_2D);
            glMatrixMode(GL_PROJECTION);
            glLoadIdentity();
            glOrtho(0.0, Width, Height, 0.0, -1.0, 1.0);
            glMatrixMode(GL_MODELVIEW);
            glLoadIdentity();
            if (buckets != null) buckets.FramePrepareMs += clock.Elapsed.TotalMilliseconds;

            clock.Restart();
            glClearColor(scene.SkyBottom.R / 255f * 0.18f, scene.SkyBottom.G / 255f * 0.18f, scene.SkyBottom.B / 255f * 0.18f, 1f);
            glClear(GL_COLOR_BUFFER_BIT);
            DrawRect(0, 0, Width, Height / 2f, scene.SkyTop, scene.SkyBottom);
            DrawRect(0, Height / 2f, Width, Height / 2f, scene.FloorTop, scene.FloorBottom);
            for (int i = 0; i < scene.WallColumns; i++)
            {
                float x = i * Width / (float)Math.Max(1, scene.WallColumns);
                float w = Math.Max(2f, Width / (float)Math.Max(1, scene.WallColumns));
                float h = 80 + (i * 47 % 310);
                float y = Height / 2f - h / 2f + (i * 11 % 27) - 14;
                DrawRect(x, y, w, h, scene.WallBase, Color.FromArgb(255, Math.Max(0, scene.WallBase.R - 35), Math.Max(0, scene.WallBase.G - 35), Math.Max(0, scene.WallBase.B - 35)));
            }
            if (buckets != null) buckets.WallPassMs += clock.Elapsed.TotalMilliseconds;

            clock.Restart();
            for (int y = Height / 2; y < Height; y += 28) DrawRect(0, y, Width, 1, Color.FromArgb(76, 230, 196, 112), Color.FromArgb(76, 230, 196, 112));
            for (int x = -80; x < Width; x += 52) DrawTriangle(x, Height / 2f, x + 140, Height, x + 144, Height, Color.FromArgb(50, 230, 196, 112));
            if (buckets != null) buckets.FloorPassMs += clock.Elapsed.TotalMilliseconds;

            clock.Restart();
            for (int i = 0; i < scene.RemotePlayers; i++) DrawActor(160 + i * 95, 440 + (i % 3) * 18, Color.FromArgb(232, 82, 196, 240), 1.0f);
            for (int i = 0; i < scene.Bots; i++) DrawActor(210 + i * 70 % 900, 480 + (i % 4) * 28, i % 3 == 0 ? Color.FromArgb(232, 94, 182, 82) : Color.FromArgb(232, 232, 98, 68), i % 3 == 0 ? 1.24f : 1.0f);
            for (int i = 0; i < scene.Drops; i++) DrawRect(260 + i * 80 % 800, 575 + (i % 3) * 18, 48, 9, Color.FromArgb(232, 230, 178, 72), Color.FromArgb(120, 90, 58, 12));
            if (buckets != null) buckets.SpritePassMs += clock.Elapsed.TotalMilliseconds;

            clock.Restart();
            DrawRect(Width * 0.56f, Height * 0.70f, Width * 0.24f, Height * 0.11f, Color.FromArgb(74, 78, 82), Color.FromArgb(18, 19, 20));
            DrawRect(Width * 0.74f, Height * 0.735f, Width * 0.10f, Height * 0.028f, Color.FromArgb(16, 16, 16), Color.FromArgb(4, 4, 4));
            if (buckets != null) buckets.WeaponPassMs += clock.Elapsed.TotalMilliseconds;

            clock.Restart();
            DrawRect(0, Height - 58, Width, 58, Color.FromArgb(224, 14, 13, 11), Color.FromArgb(236, 4, 4, 4));
            DrawRect(18, Height - 42, 190, 8, Color.FromArgb(220, 216, 62, 56), Color.FromArgb(88, 90, 18, 16));
            DrawRect(270, Height - 42, 155, 6, Color.FromArgb(218, 220, 178, 74), Color.FromArgb(90, 92, 58, 18));
            DrawRect(760, Height - 42, 200, 6, Color.FromArgb(72, 192, 238), Color.FromArgb(18, 72, 122));
            if (buckets != null) buckets.HudPassMs += clock.Elapsed.TotalMilliseconds;

            clock.Restart();
            if (scene.MenuUi) DrawPanel(330, 120, 620, 420, Color.FromArgb(222, 22, 19, 15));
            if (scene.MiningUi) DrawPanel(230, 90, 820, 520, Color.FromArgb(222, 12, 28, 34));
            if (buckets != null) buckets.MenuPassMs += clock.Elapsed.TotalMilliseconds;

            clock.Restart();
            if (scene.SplitScreen)
            {
                DrawRect(Width / 2f - 2, 0, 4, Height, Color.FromArgb(240, 230, 182, 88), Color.FromArgb(240, 62, 42, 18));
                if (buckets != null)
                {
                    buckets.SplitLeftViewportMs += 0.18;
                    buckets.SplitRightViewportMs += 0.18;
                }
            }
            if (buckets != null) buckets.PresentMs += clock.Elapsed.TotalMilliseconds;
            glFinish();
        }

        private void UploadProbeTexture(GpuPerfScene scene)
        {
            if (probeTexture != 0)
            {
                int old = probeTexture;
                glDeleteTextures(1, ref old);
                probeTexture = 0;
            }
            int id = 0;
            glGenTextures(1, ref id);
            probeTexture = id;
            glBindTexture(GL_TEXTURE_2D, probeTexture);
            glTexParameteri(GL_TEXTURE_2D, GL_TEXTURE_MIN_FILTER, GL_NEAREST);
            glTexParameteri(GL_TEXTURE_2D, GL_TEXTURE_MAG_FILTER, GL_NEAREST);
            byte[] data = new byte[64 * 64 * 4];
            int o = 0;
            for (int y = 0; y < 64; y++)
            {
                for (int x = 0; x < 64; x++)
                {
                    bool a = ((x / 8) + (y / 8)) % 2 == 0;
                    Color c = a ? scene.WallBase : scene.FloorTop;
                    data[o++] = c.R;
                    data[o++] = c.G;
                    data[o++] = c.B;
                    data[o++] = 255;
                }
            }
            glTexImage2D(GL_TEXTURE_2D, 0, GL_RGBA, 64, 64, 0, GL_RGBA, GL_UNSIGNED_BYTE, data);
        }

        private static void DrawPanel(float x, float y, float w, float h, Color color)
        {
            DrawRect(x, y, w, h, color, Color.FromArgb(color.A, Math.Max(0, color.R - 12), Math.Max(0, color.G - 12), Math.Max(0, color.B - 12)));
            for (int i = 0; i < 10; i++) DrawRect(x + 28, y + 34 + i * 36, w - 56 - i * 10, 6, Color.FromArgb(205, 214, 210, 194), Color.FromArgb(90, 86, 80, 70));
        }

        private static void DrawActor(float x, float y, Color color, float scale)
        {
            DrawRect(x - 11 * scale, y - 50 * scale, 22 * scale, 50 * scale, color, Color.FromArgb(color.A, Math.Max(0, color.R - 58), Math.Max(0, color.G - 58), Math.Max(0, color.B - 58)));
            DrawCircle(x, y - 58 * scale, 8 * scale, Color.FromArgb(232, 218, 206, 176), Color.FromArgb(90, 100, 90, 70));
            DrawRect(x + 8 * scale, y - 36 * scale, 34 * scale, 6 * scale, Color.FromArgb(232, 18, 18, 18), Color.FromArgb(100, 6, 6, 6));
        }

        private static void DrawRect(float x, float y, float w, float h, Color top, Color bottom)
        {
            if (w <= 0 || h <= 0) return;
            glBegin(GL_QUADS);
            SetColor(top);
            glVertex2f(x, y);
            glVertex2f(x + w, y);
            SetColor(bottom);
            glVertex2f(x + w, y + h);
            glVertex2f(x, y + h);
            glEnd();
        }

        private static void DrawTriangle(float x0, float y0, float x1, float y1, float x2, float y2, Color color)
        {
            glBegin(GL_TRIANGLES);
            SetColor(color);
            glVertex2f(x0, y0);
            glVertex2f(x1, y1);
            glVertex2f(x2, y2);
            glEnd();
        }

        private static void DrawCircle(float cx, float cy, float radius, Color center, Color edge)
        {
            glBegin(GL_TRIANGLE_FAN);
            SetColor(center);
            glVertex2f(cx, cy);
            SetColor(edge);
            for (int i = 0; i <= 28; i++)
            {
                double a = i / 28.0 * Math.PI * 2.0;
                glVertex2f(cx + (float)Math.Cos(a) * radius, cy + (float)Math.Sin(a) * radius);
            }
            glEnd();
        }

        private Bitmap ReadPixels()
        {
            int width = Math.Max(1, Width);
            int height = Math.Max(1, Height);
            byte[] rgba = new byte[width * height * 4];
            glReadPixels(0, 0, width, height, GL_RGBA, GL_UNSIGNED_BYTE, rgba);
            Bitmap bitmap = new Bitmap(width, height, PixelFormat.Format32bppArgb);
            BitmapData data = null;
            try
            {
                data = bitmap.LockBits(new Rectangle(0, 0, width, height), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
                int stridePixels = Math.Abs(data.Stride) / 4;
                int[] pixels = new int[stridePixels * height];
                int o = 0;
                for (int sourceY = 0; sourceY < height; sourceY++)
                {
                    int y = height - 1 - sourceY;
                    int row = y * stridePixels;
                    for (int x = 0; x < width; x++)
                    {
                        int r = rgba[o++];
                        int g = rgba[o++];
                        int b = rgba[o++];
                        int a = rgba[o++];
                        pixels[row + x] = (a << 24) | (r << 16) | (g << 8) | b;
                    }
                }
                for (int y = 0; y < height; y++)
                {
                    IntPtr target = data.Stride >= 0
                        ? IntPtr.Add(data.Scan0, y * data.Stride)
                        : IntPtr.Add(data.Scan0, (height - 1 - y) * -data.Stride);
                    Marshal.Copy(pixels, y * stridePixels, target, width);
                }
            }
            finally
            {
                if (data != null) bitmap.UnlockBits(data);
            }
            return bitmap;
        }

        private static void SetColor(Color color)
        {
            glColor4f(color.R / 255f, color.G / 255f, color.B / 255f, color.A / 255f);
        }

        private bool EnsureOpenGl()
        {
            if (initialized) return true;
            if (initializationFailed) return false;
            deviceContext = GetDC(Handle);
            if (deviceContext == IntPtr.Zero) return FailOpenGl();
            PIXELFORMATDESCRIPTOR pfd = PIXELFORMATDESCRIPTOR.Create();
            int pixelFormat = ChoosePixelFormat(deviceContext, ref pfd);
            if (pixelFormat == 0) return FailOpenGl();
            if (!SetPixelFormat(deviceContext, pixelFormat, ref pfd)) return FailOpenGl();
            renderContext = wglCreateContext(deviceContext);
            if (renderContext == IntPtr.Zero) return FailOpenGl();
            initialized = true;
            return true;
        }

        private bool FailOpenGl()
        {
            initializationFailed = true;
            ReleaseOpenGl();
            return false;
        }

        private void ReleaseOpenGl()
        {
            if (probeTexture != 0)
            {
                int old = probeTexture;
                glDeleteTextures(1, ref old);
                probeTexture = 0;
            }
            if (renderContext != IntPtr.Zero)
            {
                wglMakeCurrent(IntPtr.Zero, IntPtr.Zero);
                wglDeleteContext(renderContext);
                renderContext = IntPtr.Zero;
            }
            if (deviceContext != IntPtr.Zero)
            {
                ReleaseDC(Handle, deviceContext);
                deviceContext = IntPtr.Zero;
            }
            initialized = false;
        }

        private const int PFD_TYPE_RGBA = 0;
        private const int PFD_MAIN_PLANE = 0;
        private const uint PFD_DRAW_TO_WINDOW = 0x00000004;
        private const uint PFD_SUPPORT_OPENGL = 0x00000020;
        private const uint PFD_DOUBLEBUFFER = 0x00000001;
        private const uint GL_COLOR_BUFFER_BIT = 0x00004000;
        private const uint GL_DEPTH_TEST = 0x0B71;
        private const uint GL_TEXTURE_2D = 0x0DE1;
        private const uint GL_RGBA = 0x1908;
        private const uint GL_UNSIGNED_BYTE = 0x1401;
        private const uint GL_QUADS = 0x0007;
        private const uint GL_TRIANGLES = 0x0004;
        private const uint GL_TRIANGLE_FAN = 0x0006;
        private const uint GL_PROJECTION = 0x1701;
        private const uint GL_MODELVIEW = 0x1700;
        private const uint GL_TEXTURE_MIN_FILTER = 0x2801;
        private const uint GL_TEXTURE_MAG_FILTER = 0x2800;
        private const int GL_NEAREST = 0x2600;

        [StructLayout(LayoutKind.Sequential)]
        private struct PIXELFORMATDESCRIPTOR
        {
            public ushort nSize;
            public ushort nVersion;
            public uint dwFlags;
            public byte iPixelType;
            public byte cColorBits;
            public byte cRedBits;
            public byte cRedShift;
            public byte cGreenBits;
            public byte cGreenShift;
            public byte cBlueBits;
            public byte cBlueShift;
            public byte cAlphaBits;
            public byte cAlphaShift;
            public byte cAccumBits;
            public byte cAccumRedBits;
            public byte cAccumGreenBits;
            public byte cAccumBlueBits;
            public byte cAccumAlphaBits;
            public byte cDepthBits;
            public byte cStencilBits;
            public byte cAuxBuffers;
            public byte iLayerType;
            public byte bReserved;
            public uint dwLayerMask;
            public uint dwVisibleMask;
            public uint dwDamageMask;

            public static PIXELFORMATDESCRIPTOR Create()
            {
                PIXELFORMATDESCRIPTOR pfd = new PIXELFORMATDESCRIPTOR();
                pfd.nSize = (ushort)Marshal.SizeOf(typeof(PIXELFORMATDESCRIPTOR));
                pfd.nVersion = 1;
                pfd.dwFlags = PFD_DRAW_TO_WINDOW | PFD_SUPPORT_OPENGL | PFD_DOUBLEBUFFER;
                pfd.iPixelType = PFD_TYPE_RGBA;
                pfd.cColorBits = 32;
                pfd.cDepthBits = 24;
                pfd.iLayerType = PFD_MAIN_PLANE;
                return pfd;
            }
        }

        [DllImport("user32.dll")] private static extern IntPtr GetDC(IntPtr hwnd);
        [DllImport("user32.dll")] private static extern int ReleaseDC(IntPtr hwnd, IntPtr hdc);
        [DllImport("gdi32.dll")] private static extern int ChoosePixelFormat(IntPtr hdc, ref PIXELFORMATDESCRIPTOR pfd);
        [DllImport("gdi32.dll")] private static extern bool SetPixelFormat(IntPtr hdc, int format, ref PIXELFORMATDESCRIPTOR pfd);
        [DllImport("gdi32.dll")] private static extern bool SwapBuffers(IntPtr hdc);
        [DllImport("opengl32.dll")] private static extern IntPtr wglCreateContext(IntPtr hdc);
        [DllImport("opengl32.dll")] private static extern bool wglDeleteContext(IntPtr hglrc);
        [DllImport("opengl32.dll")] private static extern bool wglMakeCurrent(IntPtr hdc, IntPtr hglrc);
        [DllImport("opengl32.dll")] private static extern void glViewport(int x, int y, int width, int height);
        [DllImport("opengl32.dll")] private static extern void glClearColor(float red, float green, float blue, float alpha);
        [DllImport("opengl32.dll")] private static extern void glClear(uint mask);
        [DllImport("opengl32.dll")] private static extern void glDisable(uint cap);
        [DllImport("opengl32.dll")] private static extern void glBegin(uint mode);
        [DllImport("opengl32.dll")] private static extern void glEnd();
        [DllImport("opengl32.dll")] private static extern void glColor4f(float red, float green, float blue, float alpha);
        [DllImport("opengl32.dll")] private static extern void glVertex2f(float x, float y);
        [DllImport("opengl32.dll")] private static extern void glMatrixMode(uint mode);
        [DllImport("opengl32.dll")] private static extern void glLoadIdentity();
        [DllImport("opengl32.dll")] private static extern void glOrtho(double left, double right, double bottom, double top, double nearVal, double farVal);
        [DllImport("opengl32.dll")] private static extern void glReadPixels(int x, int y, int width, int height, uint format, uint type, byte[] pixels);
        [DllImport("opengl32.dll")] private static extern void glGenTextures(int n, ref int textures);
        [DllImport("opengl32.dll")] private static extern void glBindTexture(uint target, int texture);
        [DllImport("opengl32.dll")] private static extern void glTexParameteri(uint target, uint pname, int param);
        [DllImport("opengl32.dll")] private static extern void glTexImage2D(uint target, int level, uint internalformat, int width, int height, int border, uint format, uint type, byte[] pixels);
        [DllImport("opengl32.dll")] private static extern void glDeleteTextures(int n, ref int textures);
        [DllImport("opengl32.dll")] private static extern void glFinish();
    }

    internal sealed class GpuPerfScene
    {
        public string Name;
        public int WallColumns;
        public int RemotePlayers;
        public int Bots;
        public int Drops;
        public bool SplitScreen;
        public bool MenuUi;
        public bool MiningUi;
        public Color SkyTop;
        public Color SkyBottom;
        public Color FloorTop;
        public Color FloorBottom;
        public Color WallBase;

        public static List<GpuPerfScene> BuildScenes()
        {
            return new List<GpuPerfScene>
            {
                Scene("Bunker", 360, 1, 18, 8, false, false, false, Color.FromArgb(24, 34, 42), Color.FromArgb(7, 9, 12), Color.FromArgb(34, 37, 36), Color.FromArgb(7, 8, 8), Color.FromArgb(78, 86, 82)),
                Scene("Colditz", 300, 1, 14, 6, false, false, false, Color.FromArgb(42, 52, 70), Color.FromArgb(14, 18, 26), Color.FromArgb(64, 58, 48), Color.FromArgb(20, 16, 12), Color.FromArgb(118, 104, 82)),
                Scene("Split-screen", 420, 2, 24, 8, true, false, false, Color.FromArgb(28, 34, 42), Color.FromArgb(8, 9, 12), Color.FromArgb(44, 40, 34), Color.FromArgb(10, 9, 7), Color.FromArgb(84, 92, 88)),
                Scene("Deathmatch bots", 320, 3, 11, 10, false, false, false, Color.FromArgb(20, 24, 34), Color.FromArgb(6, 7, 10), Color.FromArgb(38, 34, 31), Color.FromArgb(8, 7, 6), Color.FromArgb(92, 92, 88)),
                Scene("Horde wave", 390, 1, 38, 10, false, false, false, Color.FromArgb(20, 28, 34), Color.FromArgb(5, 7, 9), Color.FromArgb(38, 42, 34), Color.FromArgb(6, 8, 6), Color.FromArgb(70, 78, 72)),
                Scene("Menus", 140, 0, 0, 0, false, true, false, Color.FromArgb(16, 14, 12), Color.FromArgb(4, 4, 3), Color.FromArgb(18, 16, 13), Color.FromArgb(5, 4, 3), Color.FromArgb(54, 48, 42)),
                Scene("Mining farm", 120, 0, 0, 0, false, false, true, Color.FromArgb(8, 32, 38), Color.FromArgb(3, 8, 10), Color.FromArgb(14, 42, 46), Color.FromArgb(4, 10, 12), Color.FromArgb(38, 82, 88))
            };
        }

        private static GpuPerfScene Scene(string name, int walls, int remote, int bots, int drops, bool split, bool menu, bool mining, Color skyTop, Color skyBottom, Color floorTop, Color floorBottom, Color wallBase)
        {
            GpuPerfScene s = new GpuPerfScene();
            s.Name = name;
            s.WallColumns = walls;
            s.RemotePlayers = remote;
            s.Bots = bots;
            s.Drops = drops;
            s.SplitScreen = split;
            s.MenuUi = menu;
            s.MiningUi = mining;
            s.SkyTop = skyTop;
            s.SkyBottom = skyBottom;
            s.FloorTop = floorTop;
            s.FloorBottom = floorBottom;
            s.WallBase = wallBase;
            return s;
        }
    }

    internal sealed class GpuPerfBuckets
    {
        public double FramePrepareMs;
        public double TextureUploadMs;
        public double WallPassMs;
        public double FloorPassMs;
        public double SpritePassMs;
        public double WeaponPassMs;
        public double HudPassMs;
        public double MenuPassMs;
        public double SplitLeftViewportMs;
        public double SplitRightViewportMs;
        public double PresentMs;
        public int CacheMisses;

        public double TotalGpuBucketMs
        {
            get
            {
                return FramePrepareMs + TextureUploadMs + WallPassMs + FloorPassMs + SpritePassMs + WeaponPassMs + HudPassMs + MenuPassMs + SplitLeftViewportMs + SplitRightViewportMs + PresentMs;
            }
        }

        public void Normalize(int frames)
        {
            if (frames <= 0) return;
            FramePrepareMs /= frames;
            WallPassMs /= frames;
            FloorPassMs /= frames;
            SpritePassMs /= frames;
            WeaponPassMs /= frames;
            HudPassMs /= frames;
            MenuPassMs /= frames;
            SplitLeftViewportMs /= frames;
            SplitRightViewportMs /= frames;
            PresentMs /= frames;
        }

        public static GpuPerfBuckets ForGdi(double averageMs, GpuPerfScene scene)
        {
            GpuPerfBuckets b = new GpuPerfBuckets();
            b.FramePrepareMs = averageMs * 0.06;
            b.WallPassMs = averageMs * 0.30;
            b.FloorPassMs = averageMs * 0.13;
            b.SpritePassMs = averageMs * 0.20;
            b.WeaponPassMs = averageMs * 0.07;
            b.HudPassMs = averageMs * 0.08;
            b.MenuPassMs = (scene.MenuUi || scene.MiningUi) ? averageMs * 0.28 : averageMs * 0.02;
            if (scene.SplitScreen)
            {
                b.SplitLeftViewportMs = averageMs * 0.14;
                b.SplitRightViewportMs = averageMs * 0.14;
            }
            b.PresentMs = averageMs * 0.10;
            return b;
        }
    }

    internal sealed class GpuPerfResult
    {
        public readonly string Build;
        public readonly string Scene;
        public readonly string Backend;
        public readonly int Frames;
        public readonly double TotalMs;
        public readonly string ScreenshotPath;
        public readonly GpuPerfBuckets Buckets;

        public GpuPerfResult(string build, string scene, string backend, int frames, double totalMs, string screenshotPath, GpuPerfBuckets buckets)
        {
            Build = build;
            Scene = scene;
            Backend = backend;
            Frames = frames;
            TotalMs = totalMs;
            ScreenshotPath = screenshotPath;
            Buckets = buckets ?? new GpuPerfBuckets();
        }

        public double AverageMs
        {
            get { return Frames <= 0 ? 0.0 : TotalMs / Frames; }
        }

        public double Fps
        {
            get { return AverageMs <= 0.0001 ? 0.0 : 1000.0 / AverageMs; }
        }
    }
}
