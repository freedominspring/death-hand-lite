using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;

namespace DeadSignalNative
{
    internal static class NativeFramePresenter
    {
        private const int SRCCOPY = 0x00CC0020;
        private const int COLORONCOLOR = 3;
        private const int HALFTONE = 4;

        [DllImport("gdi32.dll", SetLastError = true)]
        private static extern bool StretchBlt(IntPtr hdcDest, int xDest, int yDest, int widthDest, int heightDest, IntPtr hdcSrc, int xSrc, int ySrc, int widthSrc, int heightSrc, int rasterOperation);

        [DllImport("gdi32.dll", SetLastError = true)]
        private static extern int SetStretchBltMode(IntPtr hdc, int mode);

        [DllImport("gdi32.dll", SetLastError = true)]
        private static extern bool SetBrushOrgEx(IntPtr hdc, int x, int y, IntPtr point);

        [DllImport("gdi32.dll", SetLastError = true)]
        private static extern IntPtr CreateCompatibleDC(IntPtr hdc);

        [DllImport("gdi32.dll", SetLastError = true)]
        private static extern IntPtr SelectObject(IntPtr hdc, IntPtr obj);

        [DllImport("gdi32.dll", SetLastError = true)]
        private static extern bool DeleteObject(IntPtr obj);

        [DllImport("gdi32.dll", SetLastError = true)]
        private static extern bool DeleteDC(IntPtr hdc);

        public static bool Enabled
        {
            get
            {
                string value = (Environment.GetEnvironmentVariable("DEAD_SIGNAL_RENDER_PRESENT") ?? "").Trim().ToLowerInvariant();
                return value == "stretchblt" || value == "native" || value == "win32";
            }
        }

        public static bool Present(Graphics target, Bitmap source, Rectangle destination, bool highQuality)
        {
            if (target == null || source == null || destination.Width <= 0 || destination.Height <= 0) return false;
            IntPtr targetHdc = IntPtr.Zero;
            IntPtr sourceHdc = IntPtr.Zero;
            IntPtr sourceBitmap = IntPtr.Zero;
            IntPtr oldSourceObject = IntPtr.Zero;
            try
            {
                targetHdc = target.GetHdc();
                sourceHdc = CreateCompatibleDC(targetHdc);
                if (sourceHdc == IntPtr.Zero) return false;
                sourceBitmap = source.GetHbitmap();
                if (sourceBitmap == IntPtr.Zero) return false;
                oldSourceObject = SelectObject(sourceHdc, sourceBitmap);
                if (oldSourceObject == IntPtr.Zero) return false;
                SetStretchBltMode(targetHdc, highQuality ? HALFTONE : COLORONCOLOR);
                if (highQuality) SetBrushOrgEx(targetHdc, 0, 0, IntPtr.Zero);
                return StretchBlt(
                    targetHdc,
                    destination.X,
                    destination.Y,
                    destination.Width,
                    destination.Height,
                    sourceHdc,
                    0,
                    0,
                    source.Width,
                    source.Height,
                    SRCCOPY);
            }
            catch
            {
                return false;
            }
            finally
            {
                if (sourceHdc != IntPtr.Zero && oldSourceObject != IntPtr.Zero) SelectObject(sourceHdc, oldSourceObject);
                if (sourceBitmap != IntPtr.Zero) DeleteObject(sourceBitmap);
                if (sourceHdc != IntPtr.Zero) DeleteDC(sourceHdc);
                if (targetHdc != IntPtr.Zero) target.ReleaseHdc(targetHdc);
            }
        }
    }

    internal static class RendererUpgradeProbe
    {
        private const int SourceWidth = 960;
        private const int SourceHeight = 540;
        private const int TargetWidth = 1920;
        private const int TargetHeight = 1080;
        private const int WarmupFrames = 48;
        private const int BenchmarkFrames = 420;

        public static void Run(string buildName)
        {
            string cleanBuild = string.IsNullOrWhiteSpace(buildName) ? "Client" : buildName.Trim();
            string outputDir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "diagnostics", "performance");
            Directory.CreateDirectory(outputDir);
            string stamp = DateTime.UtcNow.ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture);
            string csvPath = Path.Combine(outputDir, "renderer_probe_" + SafeName(cleanBuild) + "_" + stamp + ".csv");
            string reportPath = Path.ChangeExtension(csvPath, ".md");

            using (Bitmap source = BuildSourceFrame())
            using (Bitmap gdiTarget = new Bitmap(TargetWidth, TargetHeight, PixelFormat.Format32bppPArgb))
            using (Bitmap nativeTarget = new Bitmap(TargetWidth, TargetHeight, PixelFormat.Format32bppPArgb))
            {
                Rectangle targetRect = new Rectangle(0, 0, TargetWidth, TargetHeight);
                ProbeResult gdi = Benchmark("gdi_drawimage_nearest", BenchmarkFrames, WarmupFrames, delegate
                {
                    using (Graphics g = Graphics.FromImage(gdiTarget))
                    {
                        g.CompositingQuality = CompositingQuality.HighSpeed;
                        g.SmoothingMode = SmoothingMode.None;
                        g.InterpolationMode = InterpolationMode.NearestNeighbor;
                        g.PixelOffsetMode = PixelOffsetMode.Half;
                        g.DrawImage(source, targetRect);
                    }
                });
                ProbeResult native = Benchmark("win32_stretchblt_coloroncolor", BenchmarkFrames, WarmupFrames, delegate
                {
                    using (Graphics g = Graphics.FromImage(nativeTarget))
                    {
                        if (!NativeFramePresenter.Present(g, source, targetRect, false))
                        {
                            throw new InvalidOperationException("StretchBlt presenter failed.");
                        }
                    }
                });

                double diffPct = PixelDifferencePercent(gdiTarget, nativeTarget);
                using (StreamWriter writer = new StreamWriter(csvPath, false))
                {
                    writer.WriteLine("build,backend,frames,total_ms,average_ms,fps,visual_diff_percent");
                    WriteCsv(writer, cleanBuild, gdi, diffPct);
                    WriteCsv(writer, cleanBuild, native, diffPct);
                }

                using (StreamWriter writer = new StreamWriter(reportPath, false))
                {
                    writer.WriteLine("# Renderer Upgrade Probe");
                    writer.WriteLine();
                    writer.WriteLine("Build: `" + cleanBuild + "`");
                    writer.WriteLine("Date UTC: `" + DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture) + "`");
                    writer.WriteLine();
                    writer.WriteLine("This is an isolated present-path prototype. It does not replace the raycaster, floor renderer, sprite renderer, HUD, menus, art, or gameplay. Set `DEAD_SIGNAL_RENDER_PRESENT=stretchblt` to opt into the Windows-native final-frame presenter for live testing.");
                    writer.WriteLine();
                    writer.WriteLine("| Backend | Avg ms | FPS | Visual diff |");
                    writer.WriteLine("|---|---:|---:|---:|");
                    writer.WriteLine("| GDI+ DrawImage | " + gdi.AverageMs.ToString("0.###", CultureInfo.InvariantCulture) + " | " + gdi.Fps.ToString("0.##", CultureInfo.InvariantCulture) + " | " + diffPct.ToString("0.####", CultureInfo.InvariantCulture) + "% |");
                    writer.WriteLine("| Win32 StretchBlt | " + native.AverageMs.ToString("0.###", CultureInfo.InvariantCulture) + " | " + native.Fps.ToString("0.##", CultureInfo.InvariantCulture) + " | " + diffPct.ToString("0.####", CultureInfo.InvariantCulture) + "% |");
                    writer.WriteLine();
                    writer.WriteLine("Adoption rule: keep this prototype opt-in unless the benchmark and live `paint_present` profiler section both show a clear win without visual regressions.");
                    writer.WriteLine();
                    writer.WriteLine("Dependency impact: no new install dependency. This uses built-in Windows GDI through P/Invoke and falls back to the existing GDI+ path if the call fails.");
                }

                Console.WriteLine("Renderer probe complete.");
                Console.WriteLine("CSV: " + csvPath);
                Console.WriteLine("Report: " + reportPath);
                Console.WriteLine("GDI+ avg: " + gdi.AverageMs.ToString("0.###", CultureInfo.InvariantCulture) + " ms");
                Console.WriteLine("StretchBlt avg: " + native.AverageMs.ToString("0.###", CultureInfo.InvariantCulture) + " ms");
                Console.WriteLine("Visual diff: " + diffPct.ToString("0.####", CultureInfo.InvariantCulture) + "%");
            }
        }

        private static ProbeResult Benchmark(string name, int frames, int warmup, Action draw)
        {
            for (int i = 0; i < warmup; i++) draw();
            Stopwatch sw = Stopwatch.StartNew();
            for (int i = 0; i < frames; i++) draw();
            sw.Stop();
            return new ProbeResult(name, frames, sw.Elapsed.TotalMilliseconds);
        }

        private static Bitmap BuildSourceFrame()
        {
            Bitmap bitmap = new Bitmap(SourceWidth, SourceHeight, PixelFormat.Format32bppPArgb);
            using (Graphics g = Graphics.FromImage(bitmap))
            {
                g.Clear(Color.FromArgb(8, 9, 12));
                using (LinearGradientBrush sky = new LinearGradientBrush(new Rectangle(0, 0, SourceWidth, SourceHeight / 2), Color.FromArgb(26, 33, 44), Color.FromArgb(7, 9, 12), 90f))
                using (LinearGradientBrush floor = new LinearGradientBrush(new Rectangle(0, SourceHeight / 2, SourceWidth, SourceHeight / 2), Color.FromArgb(25, 28, 31), Color.FromArgb(4, 5, 6), 90f))
                {
                    g.FillRectangle(sky, 0, 0, SourceWidth, SourceHeight / 2);
                    g.FillRectangle(floor, 0, SourceHeight / 2, SourceWidth, SourceHeight / 2);
                }
                for (int i = 0; i < 320; i++)
                {
                    int x = i * 3;
                    int h = 80 + (i * 17 % 310);
                    int y = SourceHeight / 2 - h / 2 + ((i * 7) % 23) - 11;
                    Color c = Color.FromArgb(255, 55 + (i * 5) % 80, 54 + (i * 3) % 72, 52 + (i * 11) % 76);
                    using (SolidBrush brush = new SolidBrush(c))
                    {
                        g.FillRectangle(brush, x, y, 3, h);
                    }
                }
                using (Pen grid = new Pen(Color.FromArgb(90, 220, 190, 115), 1f))
                {
                    for (int y = SourceHeight / 2; y < SourceHeight; y += 24) g.DrawLine(grid, 0, y, SourceWidth, y);
                    for (int x = 0; x < SourceWidth; x += 40) g.DrawLine(grid, x, SourceHeight / 2, x + 90, SourceHeight);
                }
                using (SolidBrush glow = new SolidBrush(Color.FromArgb(210, 215, 44, 38)))
                using (SolidBrush gold = new SolidBrush(Color.FromArgb(235, 230, 178, 76)))
                {
                    for (int i = 0; i < 24; i++)
                    {
                        int size = 14 + (i * 9 % 46);
                        int x = 48 + (i * 73) % (SourceWidth - 96);
                        int y = 92 + (i * 41) % (SourceHeight - 160);
                        g.FillEllipse(i % 3 == 0 ? glow : gold, x, y, size, size);
                    }
                }
            }
            return bitmap;
        }

        private static double PixelDifferencePercent(Bitmap a, Bitmap b)
        {
            if (a.Width != b.Width || a.Height != b.Height) return 100.0;
            long changed = 0;
            long total = (long)a.Width * a.Height;
            Rectangle rect = new Rectangle(0, 0, a.Width, a.Height);
            BitmapData ad = null;
            BitmapData bd = null;
            try
            {
                ad = a.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format32bppPArgb);
                bd = b.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format32bppPArgb);
                int aStride = Math.Abs(ad.Stride);
                int bStride = Math.Abs(bd.Stride);
                int aBytes = aStride * a.Height;
                int bBytes = bStride * b.Height;
                byte[] ab = new byte[aBytes];
                byte[] bb = new byte[bBytes];
                Marshal.Copy(ad.Scan0, ab, 0, aBytes);
                Marshal.Copy(bd.Scan0, bb, 0, bBytes);
                for (int y = 0; y < a.Height; y++)
                {
                    int ar = y * aStride;
                    int br = y * bStride;
                    for (int x = 0; x < a.Width; x++)
                    {
                        int ao = ar + x * 4;
                        int bo = br + x * 4;
                        if (ab[ao] != bb[bo] || ab[ao + 1] != bb[bo + 1] || ab[ao + 2] != bb[bo + 2] || ab[ao + 3] != bb[bo + 3]) changed++;
                    }
                }
            }
            finally
            {
                if (ad != null) a.UnlockBits(ad);
                if (bd != null) b.UnlockBits(bd);
            }
            return total <= 0 ? 0.0 : changed * 100.0 / total;
        }

        private static void WriteCsv(StreamWriter writer, string build, ProbeResult result, double visualDiff)
        {
            writer.WriteLine(string.Join(",",
                Csv(build),
                Csv(result.Name),
                result.Frames.ToString(CultureInfo.InvariantCulture),
                result.TotalMs.ToString("0.###", CultureInfo.InvariantCulture),
                result.AverageMs.ToString("0.###", CultureInfo.InvariantCulture),
                result.Fps.ToString("0.###", CultureInfo.InvariantCulture),
                visualDiff.ToString("0.####", CultureInfo.InvariantCulture)));
        }

        private static string Csv(string value)
        {
            return "\"" + (value ?? "").Replace("\"", "\"\"") + "\"";
        }

        private static string SafeName(string value)
        {
            foreach (char c in Path.GetInvalidFileNameChars()) value = value.Replace(c, '_');
            return value.Replace(' ', '_');
        }

        private sealed class ProbeResult
        {
            public readonly string Name;
            public readonly int Frames;
            public readonly double TotalMs;

            public ProbeResult(string name, int frames, double totalMs)
            {
                Name = name;
                Frames = Math.Max(1, frames);
                TotalMs = Math.Max(0.001, totalMs);
            }

            public double AverageMs
            {
                get { return TotalMs / Frames; }
            }

            public double Fps
            {
                get { return AverageMs > 0.0001 ? 1000.0 / AverageMs : 0.0; }
            }
        }
    }
}
