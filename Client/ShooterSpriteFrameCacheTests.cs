using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Web.Script.Serialization;

namespace DeadSignalNative
{
    internal static class ShooterSpriteFrameCacheTests
    {
#if SHOOTER_SPRITE_ISOLATED_TESTS
        // Compile only this file, ShooterSpriteFrameCache.cs and DrawingResourceCache.cs
        // with /define:SHOOTER_SPRITE_ISOLATED_TESTS and System.Drawing/Core/Web.Extensions.
        // Optional arguments: client root (read-only asset coverage), --timing (sprite-only).
        private static int Main(string[] args)
        {
            try
            {
                string root = null;
                bool timing = false;
                foreach (string arg in args)
                    if (arg == "--timing") timing = true; else root = Path.GetFullPath(arg);
                Run(root, timing);
                return 0;
            }
            catch (Exception error) { Console.Error.WriteLine(error); return 1; }
        }
#endif

        internal static void Run(string clientRoot, bool timing)
        {
            TestLifetimeAndBounds();
            TestPreparedLifetimeAndBounds();
            int cases = TestSyntheticParity();
            if (clientRoot != null) cases += TestAssetParity(clientRoot, timing);
            else Require(!timing, "Timing requires a client root.");
            Console.WriteLine("PASS: " + cases + " exact BGRA comparisons; raw/prepared cache reuse, LRU byte/entry limits, revision/owner invalidation, disposal and fallbacks.");
        }

        private static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }

        private static Bitmap Pattern(int width, int height)
        {
            Bitmap image = new Bitmap(width, height, PixelFormat.Format32bppPArgb);
            Rectangle rect = new Rectangle(0, 0, width, height);
            BitmapData bits = image.LockBits(rect, ImageLockMode.WriteOnly, PixelFormat.Format32bppPArgb);
            try
            {
                byte[] row = new byte[width * 4];
                for (int y = 0; y < height; y++)
                {
                    for (int x = 0; x < width; x++)
                    {
                        int alpha = (x * 19 + y * 31) & 255;
                        if (x % 7 == 0) alpha = 255;
                        if (y % 11 == 0) alpha = 0;
                        row[x * 4] = (byte)((x * 7 + y * 3) % (alpha + 1));
                        row[x * 4 + 1] = (byte)((x * 11 + y * 5) % (alpha + 1));
                        row[x * 4 + 2] = (byte)((x * 13 + y * 17) % (alpha + 1));
                        row[x * 4 + 3] = (byte)alpha;
                    }
                    Marshal.Copy(row, 0, IntPtr.Add(bits.Scan0, y * bits.Stride), row.Length);
                }
            }
            finally { image.UnlockBits(bits); }
            return image;
        }

        private static Bitmap Get(ShooterSpriteFrameCache cache, Bitmap sheet, Rectangle source)
        {
            return cache.GetFrame(sheet, ref source);
        }

        private static void RequireDisposed(Bitmap image)
        {
            try { image.GetPixel(0, 0); }
            catch (ArgumentException) { return; }
            throw new InvalidOperationException("Evicted frame was not disposed.");
        }

        private static void TestLifetimeAndBounds()
        {
            using (Bitmap sheet = Pattern(60, 40))
            using (Bitmap other = Pattern(60, 40))
            using (var cache = new ShooterSpriteFrameCache(1152, 2))
            {
                object owner = new object();
                cache.Synchronize(owner, 1);
                Rectangle a = new Rectangle(2, 2, 10, 10), b = new Rectangle(20, 2, 10, 10), c = new Rectangle(38, 2, 10, 10);
                Bitmap first = Get(cache, sheet, a);
                Bitmap second = Get(cache, sheet, b);
                Require(ReferenceEquals(first, Get(cache, sheet, a)), "Cache miss on identical frame.");
                Bitmap third = Get(cache, sheet, c);
                RequireDisposed(second);
                Require(cache.Count == 2 && cache.ResidentBytes == 1152, "Entry/byte bound failed.");
                Require(ReferenceEquals(first, Get(cache, sheet, a)), "LRU evicted the hot frame.");
                cache.Synchronize(owner, 1);
                Require(ReferenceEquals(first, Get(cache, sheet, a)), "Stable revision invalidated a frame.");
                cache.Synchronize(owner, 2);
                RequireDisposed(first);
                RequireDisposed(third);
                Require(cache.Count == 0 && cache.ResidentBytes == 0, "Revision did not clear.");
                Bitmap old = Get(cache, sheet, a);
                sheet.SetPixel(3, 3, Color.Magenta);
                cache.Synchronize(owner, 3);
                Bitmap updated = Get(cache, sheet, a);
                RequireDisposed(old);
                Require(updated.GetPixel(2, 2).ToArgb() == Color.Magenta.ToArgb(), "Same-sheet edit remained stale.");
                cache.Synchronize(new object(), 3);
                RequireDisposed(updated);
                Bitmap fromFirst = Get(cache, sheet, a);
                Bitmap fromOther = Get(cache, other, a);
                Require(!ReferenceEquals(fromFirst, fromOther), "Different sheets collided.");
                cache.Clear();
                RequireDisposed(fromFirst);
                RequireDisposed(fromOther);
                Require(sheet.GetPixel(3, 3).ToArgb() == Color.Magenta.ToArgb(), "Cache disposed/changed its source.");
                Require(cache.Count == 0 && cache.ResidentBytes == 0, "Clear retained frames.");

                Rectangle[] rejected = {
                    new Rectangle(-1, 0, 8, 8), new Rectangle(0, -1, 8, 8),
                    new Rectangle(59, 0, 8, 8), new Rectangle(0, 39, 8, 8),
                    new Rectangle(0, 0, 0, 8), new Rectangle(0, 0, -1, 8),
                    new Rectangle(int.MaxValue, 0, 8, 8), new Rectangle(0, 0, 60, 40),
                    new Rectangle(1, 1, 30, 30)
                };
                foreach (Rectangle invalid in rejected)
                {
                    Rectangle source = invalid;
                    Require(ReferenceEquals(cache.GetFrame(sheet, ref source), sheet) && source == invalid, "Fallback changed source.");
                }
                Require(cache.Count == 0, "Fallback cached an invalid/oversize frame.");
            }
            using (Bitmap sheet = Pattern(60, 40))
            using (var bytesOnly = new ShooterSpriteFrameCache(600, 20))
            using (var disabled = new ShooterSpriteFrameCache(0, 0))
            using (var format = new Bitmap(60, 40, PixelFormat.Format32bppArgb))
            {
                Bitmap first = Get(bytesOnly, sheet, new Rectangle(2, 2, 10, 10));
                Get(bytesOnly, sheet, new Rectangle(20, 2, 10, 10));
                RequireDisposed(first);
                Require(bytesOnly.Count == 1 && bytesOnly.ResidentBytes <= 600, "Byte-only eviction failed.");
                Rectangle source = new Rectangle(2, 2, 10, 10);
                Require(ReferenceEquals(Get(disabled, sheet, source), sheet), "Disabled cache did not fall back.");
                Require(ReferenceEquals(Get(bytesOnly, format, source), format), "Non-premultiplied format did not fall back.");
                bytesOnly.Dispose();
                bytesOnly.Dispose();
                Require(bytesOnly.Count == 0, "Dispose is not idempotent.");
            }
        }

        private static void TestPreparedLifetimeAndBounds()
        {
            using (Bitmap sheet = Pattern(60, 40))
            using (Bitmap other = Pattern(60, 40))
            using (Bitmap third = Pattern(60, 40))
            using (var cache = new ShooterSpriteFrameCache(4096, 2, 1352))
            using (var resources = new DrawingResourceCache())
            {
                Rectangle source = new Rectangle(2, 2, 10, 10);
                ImageAttributes alpha = resources.AlphaAttributes(.84f);
                object owner = new object();
                cache.Synchronize(owner, 1);
                Bitmap first = cache.Prepare(sheet, source, alpha);
                Bitmap second = cache.Prepare(other, source, alpha);
                Require(ReferenceEquals(first, cache.Prepare(sheet, source, alpha)), "Prepared surface was not reused.");
                Bitmap last = cache.Prepare(third, source, alpha);
                RequireDisposed(second);
                Require(cache.PreparedCount == 2 && cache.PreparedBytes == 1352, "Prepared byte bound failed.");
                cache.Synchronize(owner, 1);
                Require(ReferenceEquals(first, cache.Prepare(sheet, source, alpha)), "Stable revision lost prepared surface.");
                cache.Synchronize(owner, 2);
                RequireDisposed(first);
                RequireDisposed(last);
                Require(cache.PreparedCount == 0 && cache.PreparedBytes == 0 && cache.Count == 0, "Revision retained prepared pixels.");
                first = cache.Prepare(sheet, source, alpha);
                Rectangle grownSource = new Rectangle(3, 2, 10, 10);
                Bitmap grown = cache.Prepare(sheet, grownSource, alpha);
                RequireDisposed(first);
                Require(grown.Width == 14 && grown.Height == 13, "Prepared surface did not grow without shifting origin.");
                Require(cache.Prepare(sheet, new Rectangle(30, 20, 10, 10), alpha) == null, "Oversize preparation did not fall back.");
                Require(cache.PreparedBytes <= 1352 && cache.ResidentBytes <= 4096, "Fallback exceeded byte budgets.");
                cache.Synchronize(new object(), 2);
                RequireDisposed(grown);
                first = cache.Prepare(sheet, source, alpha);
                cache.Clear();
                RequireDisposed(first);
                Require(cache.PreparedBytes == 0 && cache.PreparedCount == 0 && cache.Count == 0, "Clear retained asset references/surfaces.");
                Require(sheet.Width == 60 && sheet.GetPixel(3, 3).A > 0, "Preparation disposed its source.");
            }
            using (Bitmap sheet = Pattern(60, 40))
            using (Bitmap other = Pattern(60, 40))
            using (var cache = new ShooterSpriteFrameCache(4096, 1, 4096))
            using (var resources = new DrawingResourceCache())
            {
                Rectangle source = new Rectangle(2, 2, 10, 10);
                Bitmap first = cache.Prepare(sheet, source, resources.AlphaAttributes(.3f));
                Bitmap second = cache.Prepare(other, source, resources.AlphaAttributes(.3f));
                RequireDisposed(first);
                Require(cache.PreparedCount == 1, "Prepared entry cap failed.");
                cache.Dispose();
                RequireDisposed(second);
                cache.Dispose();
            }
        }

        private static int TestSyntheticParity()
        {
            int cases = 0;
            using (var cache = new ShooterSpriteFrameCache())
            using (var resources = new DrawingResourceCache())
            using (Bitmap sheet = Pattern(92, 248))
            {
                // All atlas edges and every animation row; transparent and fractional-alpha pixels.
                for (int row = 0; row < 8; row++)
                    for (int column = 0; column < 4; column++)
                        for (int pose = 0; pose < 8; pose++)
                        {
                            Rectangle source = new Rectangle(column * 23, row * 31, 23, 31);
                            CompareDraw(sheet, source, cache, resources, row * 32 + column * 8 + pose, "synthetic");
                            cases++;
                        }
            }
            return cases;
        }

        private static int TestAssetParity(string root, bool timing)
        {
            int cases = 0;
            var json = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };
            foreach (string map in new[] { "dead_signal_content.json", "dead_signal_content_colditz.json" })
            {
                var content = json.Deserialize<Dictionary<string, object>>(File.ReadAllText(Path.Combine(root, "content", map)));
                var categories = (System.Collections.ICollection)content["zombieCategories"];
                int columns = categories.Count;
                var assets = (Dictionary<string, object>)content["assets"];
                foreach (string key in new[] { "zombieVariantSheet", "zombieAttackSheet", "zombieReactionSheet" })
                {
                    object relative;
                    if (!assets.TryGetValue(key, out relative)) continue;
                    using (Bitmap sheet = LoadPrepared(Path.Combine(root, (string)relative)))
                    using (var cache = new ShooterSpriteFrameCache())
                    using (var resources = new DrawingResourceCache())
                    {
                        int cellWidth = sheet.Width / columns;
                        int rows = key == "zombieReactionSheet" ? 8 : key == "zombieAttackSheet" ? 4 : sheet.Height >= cellWidth * 3 ? 3 : 2;
                        object authoredRows;
                        if (key == "zombieVariantSheet" && content.TryGetValue("zombieVariantRows", out authoredRows))
                            rows = Convert.ToInt32(authoredRows);
                        int cellHeight = sheet.Height / rows;
                        for (int column = 0; column < columns; column++)
                        {
                            int columnRows = rows;
                            var category = (Dictionary<string, object>)((System.Collections.IList)categories)[column];
                            if (key == "zombieVariantSheet" && category.TryGetValue("variantRows", out authoredRows))
                                columnRows = Convert.ToInt32(authoredRows);
                            int columnHeight = sheet.Height / columnRows;
                            for (int row = 0; row < columnRows; row++)
                            {
                                Rectangle source = new Rectangle(column * cellWidth, row * columnHeight, cellWidth, columnHeight);
                                CompareDraw(sheet, source, cache, resources, cases, map + "/" + key + "/" + column + "/" + row);
                                cases++;
                            }
                        }
                        Console.WriteLine("Exact pixels: " + map + "/" + key + " (" + columns + "x" + rows + ", authored per-column rows)");
                        if (timing && map == "dead_signal_content_colditz.json" && key == "zombieVariantSheet")
                            TimeSprites(sheet, columns, cellHeight, cache, resources);
                    }
                }
            }
            return cases;
        }

        private static Bitmap LoadPrepared(string path)
        {
            using (Bitmap raw = new Bitmap(path))
            {
                Bitmap result = new Bitmap(raw.Width, raw.Height, PixelFormat.Format32bppPArgb);
                using (Graphics g = Graphics.FromImage(result))
                {
                    g.CompositingMode = CompositingMode.SourceCopy;
                    g.InterpolationMode = InterpolationMode.NearestNeighbor;
                    g.DrawImageUnscaled(raw, 0, 0);
                }
                return result;
            }
        }

        private static void Configure(Graphics g)
        {
            g.SmoothingMode = SmoothingMode.None;
            g.CompositingQuality = CompositingQuality.HighSpeed;
            g.PixelOffsetMode = PixelOffsetMode.Half;
            g.InterpolationMode = InterpolationMode.NearestNeighbor;
        }

        private static void CompareDraw(Bitmap sheet, Rectangle source, ShooterSpriteFrameCache cache,
            DrawingResourceCache resources, int pose, string name)
        {
            using (Bitmap expected = Pattern(180, 144))
            using (Bitmap actual = (Bitmap)expected.Clone())
            {
                Render(expected, sheet, source, null, resources, pose);
                Render(actual, sheet, source, cache, resources, pose);
                EqualPixels(expected, actual, name + " pose=" + pose);
            }
        }

        private static void Render(Bitmap target, Bitmap sheet, Rectangle source, ShooterSpriteFrameCache cache,
            DrawingResourceCache resources, int pose)
        {
            using (Graphics g = Graphics.FromImage(target))
            {
                Configure(g);
                if (pose % 17 == 0) g.CompositingMode = CompositingMode.SourceCopy;
                GraphicsState state = g.Save();
                // Split viewport clips, disjoint wall strips, full occlusion and rotated clips.
                int clip = pose % 5;
                if (clip == 1) g.SetClip(new Rectangle(22, 12, 91, 114));
                if (clip == 2)
                    using (var region = new Region(new Rectangle(0, 0, target.Width, target.Height)))
                    {
                        for (int strip = 5; strip < target.Width; strip += 17) region.Exclude(new Rectangle(strip, 0, 7, target.Height));
                        g.SetClip(region, CombineMode.Intersect);
                    }
                if (clip == 3) g.SetClip(Rectangle.Empty);
                if (clip == 4)
                    using (var path = new GraphicsPath())
                    {
                        path.AddPolygon(new[] { new Point(12, 5), new Point(169, 22), new Point(156, 133), new Point(21, 120) });
                        g.SetClip(path);
                    }

                int[] sizes = { 28, 29, 67, 128, 191, 329, 330 };
                float[] angles = { 0f, 3.151268f, -2.291831f, 15.7f, -52.71f, 77.35f, -61.88f };
                float[] alphas = { 1f, .84f, .3f, .9849f, .985f, 0f, .5734f, .999f };
                int size = sizes[pose % sizes.Length];
                float x = pose % 9 == 0 ? -20.25f : pose % 11 == 0 ? 170.5f : 90.25f;
                float y = pose % 13 == 0 ? -15.5f : 72.75f;
                g.TranslateTransform(x, y);
                g.RotateTransform(angles[(pose / 2) % angles.Length]);
                float flip = pose % 2 == 0 ? 1 : -1;
                g.ScaleTransform(flip * (pose % 3 == 0 ? .72f : 1.18f), pose % 4 == 0 ? .28f : 1.035f);
                Rectangle dest = new Rectangle(-size / 2, -size / 2, size, size);
                Draw(g, sheet, source, dest, alphas[pose % alphas.Length], cache, resources);
                // Layered translucent sprites must retain source-over ordering and alpha.
                if (pose % 7 == 0) Draw(g, sheet, source, new Rectangle(-size / 2 + 7, -size / 2 - 3, size, size), .42f, cache, resources);
                g.Restore(state);
                g.FillRectangle(resources.Brush(Color.FromArgb(121, 203, 19, 107)), 2, 3, 7, 9);
            }
        }

        private static void Draw(Graphics g, Bitmap sheet, Rectangle source, Rectangle dest, float alpha,
            ShooterSpriteFrameCache cache, DrawingResourceCache resources)
        {
            if (cache != null && alpha < .985f)
            {
                Bitmap prepared = cache.Prepare(sheet, source, resources.AlphaAttributes(alpha));
                if (prepared != null) { sheet = prepared; alpha = 1f; }
            }
            // Match DrawProfiledImageAlpha and ShooterCanvas's immediate-mode overloads.
            if (alpha >= .985f) g.DrawImage(sheet, (RectangleF)dest, (RectangleF)source, GraphicsUnit.Pixel);
            else g.DrawImage(sheet, dest, source.X, source.Y, source.Width, source.Height,
                GraphicsUnit.Pixel, resources.AlphaAttributes(alpha));
        }

        private static void EqualPixels(Bitmap expected, Bitmap actual, string name)
        {
            Rectangle rect = new Rectangle(0, 0, expected.Width, expected.Height);
            BitmapData a = expected.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format32bppPArgb);
            try
            {
                BitmapData b = actual.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format32bppPArgb);
                try
                {
                    byte[] left = new byte[rect.Width * 4], right = new byte[left.Length];
                    for (int y = 0; y < rect.Height; y++)
                    {
                        Marshal.Copy(IntPtr.Add(a.Scan0, y * a.Stride), left, 0, left.Length);
                        Marshal.Copy(IntPtr.Add(b.Scan0, y * b.Stride), right, 0, right.Length);
                        for (int x = 0; x < left.Length; x++)
                            if (left[x] != right[x]) throw new InvalidOperationException(name + ": pixel mismatch at " + (x / 4) + "," + y + " channel " + (x % 4) + ": " + left[x] + " != " + right[x]);
                    }
                }
                finally { actual.UnlockBits(b); }
            }
            finally { expected.UnlockBits(a); }
        }

        private static void TimeSprites(Bitmap sheet, int columns, int cellHeight,
            ShooterSpriteFrameCache cache, DrawingResourceCache resources)
        {
            using (Bitmap target = new Bitmap(960, 540, PixelFormat.Format32bppPArgb))
            using (Graphics g = Graphics.FromImage(target))
            {
                Configure(g);
                double[] oldTimes = new double[7], newTimes = new double[7];
                for (int pass = -1; pass < oldTimes.Length; pass++)
                    for (int order = 0; order < 2; order++)
                    {
                        bool optimized = ((Math.Max(0, pass) + order) & 1) != 0;
                        g.Clear(Color.FromArgb(32, 41, 53));
                        Stopwatch watch = Stopwatch.StartNew();
                        for (int i = 0; i < 16; i++)
                        {
                            GraphicsState state = g.Save();
                            g.TranslateTransform(350 + (i % 5) * 42.25f, 260 + (i / 5) * 12.5f);
                            g.RotateTransform(i % 2 == 0 ? 3.15f : -2.29f);
                            g.ScaleTransform(i % 2 == 0 ? .72f : -1f, .92f);
                            Draw(g, sheet, new Rectangle(i % columns * (sheet.Width / columns), 0, sheet.Width / columns, cellHeight),
                                new Rectangle(-165, -165, 330, 330), .84f, optimized ? cache : null, resources);
                            g.Restore(state);
                        }
                        watch.Stop();
                        if (pass >= 0) (optimized ? newTimes : oldTimes)[pass] = watch.Elapsed.TotalMilliseconds;
                    }
                Array.Sort(oldTimes);
                Array.Sort(newTimes);
                Console.WriteLine("ISOLATED 16-sprite median: atlas=" + oldTimes[3].ToString("F2") +
                    "ms cached=" + newTimes[3].ToString("F2") + "ms; full clients/world not measured.");
            }
        }
    }
}

