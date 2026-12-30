using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace DeadSignalNative
{
    // Standalone runner: csc /define:SHOOTER_GPU_COMMAND_TEST_MAIN /main:DeadSignalNative.ShooterGpuCommandTests
    // with the normal client sources/references. No game assets, network, forms shown or production data.
    internal static class ShooterGpuCommandTests
    {
#if SHOOTER_GPU_COMMAND_TEST_MAIN
        [STAThread]
        private static int Main()
        {
            try { Run(); return 0; }
            catch (Exception ex) { Console.Error.WriteLine(ex); return 1; }
        }
#endif

        internal static void Run()
        {
            CheckRecording();
            CheckAppendEquivalence();
            BenchmarkAppend();
            using (var surface = new TestSurface())
            {
                surface.Size = new Size(64, 64);
                IntPtr handle = surface.Handle;
                using (var context = new DeadSignalOpenGlContext(surface))
                {
                    string error;
                    bool ok = context.RunWithCurrent(delegate(DeadSignalOpenGlFunctionLoader loader)
                    {
                        using (var gpu = new ShooterGpuBackend())
                        {
                            CheckBlending(loader, gpu);
                            CheckTextures(loader, gpu);
                            CheckLargeAtlasCrops(loader);
                            CheckTransforms(loader, gpu);
                            CheckBatching(loader, gpu);
                            CheckMixedBatches(loader);
                            CheckLimitsAndLifetime(loader, gpu);
                            CheckStateAndPresentation(loader, gpu);
                            CheckCustomPasses(loader);
                            string glError = loader.DrainErrors("Shooter GPU command tests");
                            Require(string.IsNullOrEmpty(glError), glError);
                        }
                    }, out error);
                    Require(ok, "Hidden GL tests failed: " + error);
                    Console.WriteLine("Shooter GPU commands PASS: recording, blends, gradients, atlas clamps, ARGB/PArgb, lossless 32768-wide sheet crops, transforms, scissor, mixed solid/atlas batching, revisions, eviction, limits, state, resize, presenter, ordered custom passes and cleanup. "
                        + context.Status.Vendor + " / " + context.Status.Renderer + " / " + context.Status.Version);
                }
            }
        }

        private static void CheckRecording()
        {
            var frame = new ShooterGpuFrame(16, 16);
            bool threw = false;
            try { frame.AddTriangles(null, new PointF[4], null, null, new Rectangle(0, 0, 16, 16)); }
            catch (ArgumentException) { threw = true; }
            Require(threw, "Incomplete triangles accepted.");
            frame.AddClear(Color.Red); frame.AddClear(Color.Transparent);
            Require(frame.Commands.Count == 2 && frame.Commands[1].SourceCopy, "Clear order lost.");
            frame.Clear(); Require(frame.Commands.Count == 0, "Clear did not reset recording.");
            frame.AddClear(Color.Green, new Rectangle(2, 3, 4, 5));
            using (var matrix = new Matrix(2, 0, 0, 3, 5, 7)) {
                var joined = new ShooterGpuFrame(64, 64);
                joined.Append(frame, matrix, new Rectangle(0, 0, 64, 64));
                Require(joined.Commands[0].Points[0] == new PointF(9, 16), "Append affine transform wrong.");
                Require(joined.Commands[0].Scissor == new Rectangle(9, 16, 8, 15), "Append scissor wrong.");
                Require(frame.Commands[0].Points[0] == new PointF(2, 3), "Append mutated source geometry.");
            }
        }

        private static void CheckBlending(DeadSignalOpenGlFunctionLoader loader, ShooterGpuBackend gpu)
        {
            var frame = new ShooterGpuFrame(16, 16);
            frame.AddClear(Color.FromArgb(128, 0, 0, 255));
            Solid(frame, new RectangleF(0, 0, 8, 16), Color.FromArgb(128, 255, 0, 0));
            gpu.Compose(loader, frame);
            byte[] pixels = Read(loader, gpu);
            Pixel(pixels, 16, 2, 2, 128, 0, 64, 192, "premultiplied source over");
            Pixel(pixels, 16, 12, 2, 0, 0, 128, 128, "premultiplied clear");
            frame.AddClear(Color.Transparent, new Rectangle(0, 0, 4, 4));
            gpu.Compose(loader, frame);
            Pixel(Read(loader, gpu), 16, 1, 1, 0, 0, 0, 0, "transparent source copy");
            frame.Clear(Color.FromArgb(64, 0, 0, 255));
            Solid(frame, new RectangleF(0, 0, 16, 16), Color.FromArgb(128, 255, 0, 0)).BlendMode = ShooterGpuBlendMode.Additive;
            gpu.Compose(loader, frame);
            Pixel(Read(loader, gpu), 16, 3, 3, 128, 0, 64, 192, "additive");
            frame.Clear(Color.Blue);
            Solid(frame, new RectangleF(0, 0, 16, 16), Color.FromArgb(128, 255, 0, 0)).BlendMode = ShooterGpuBlendMode.Opaque;
            gpu.Compose(loader, frame);
            Pixel(Read(loader, gpu), 16, 3, 3, 128, 0, 0, 128, "opaque replacement");
            frame.Clear();
            frame.AddTriangles(null, new PointF[] { new PointF(0, 0), new PointF(16, 0), new PointF(0, 16) },
                null, new Color[] { Color.Red, Color.Lime, Color.FromArgb(128, 0, 0, 255) }, new Rectangle(0, 0, 16, 16));
            gpu.Compose(loader, frame);
            // Pixel center (2.5,2.5), barycentric weights (11/16,2.5/16,2.5/16).
            Pixel(Read(loader, gpu), 16, 2, 2, 175, 40, 20, 235, "premultiplied vertex gradient");
        }

        private static void CheckAppendEquivalence()
        {
            Matrix[] matrices = new Matrix[] { null, new Matrix(), new Matrix(1, 0, 0, 1, 17, -3),
                new Matrix(0.5f, 0, 0, 0.75f, 320, 8), new Matrix(-1, 0, 0, 0.5f, 640, 12),
                new Matrix(1, 0.25f, -0.5f, 1, 10, 20), new Matrix(0.8660254f, 0.5f, -0.5f, 0.8660254f, 3.125f, -2.25f),
                new Matrix(-1.8369702e-16f, -1, 1, -1.8369702e-16f, 640, 360) };
            var source = new ShooterGpuFrame(640, 360);
            try {
                for (int i = 0; i < 240; i++) {
                    var c = source.AddTriangles(null, new PointF[] { new PointF(i * 0.37f - 12.125f, i * 0.21f - 7.5f),
                        new PointF(99.875f, i * 0.13f), new PointF(i * 0.07f, 170.375f) }, null,
                        new Color[] { Color.Red, Color.FromArgb(128, 0, 255, 0), Color.Blue },
                        i % 19 == 0 ? Rectangle.Empty : i % 2 == 0 ? new Rectangle(i / 2, i / 2, 100, 50) : new Rectangle(0, 0, 640, 360));
                    c.Transform = matrices[i % matrices.Length];
                    c.Revision = i; c.Linear = i % 2 == 0;
                    c.BlendMode = (ShooterGpuBlendMode)(i % 4);
                }
                var custom = source.AddCustom(NoOpTransformedPass, new Rectangle(0, 0, 640, 360));
                custom.Transform = custom.OwnedTransform = new Matrix(1, 0.125f, 0, 1, 2, 3);
                foreach (Matrix viewport in matrices) {
                    var actual = new ShooterGpuFrame(1280, 720);
                    var expected = new ShooterGpuFrame(1280, 720);
                    var nested = new ShooterGpuFrame(1280, 720);
                    var nestedExpected = new ShooterGpuFrame(1280, 720);
                    try {
                        Rectangle clip = new Rectangle(2, 1, 1200, 700);
                        actual.Append(source, viewport, clip); LegacyAppend(expected, source, viewport, clip);
                        CompareAppendedFrames(expected, actual);
                        nested.Append(actual, matrices[3], clip); LegacyAppend(nestedExpected, expected, matrices[3], clip);
                        CompareAppendedFrames(nestedExpected, nested);
                        Require(!ReferenceEquals(custom.Transform, actual.Commands[240].Transform), "Append borrowed a custom-owned matrix.");
                    }
                    finally { actual.Clear(); expected.Clear(); nested.Clear(); nestedExpected.Clear(); }
                }
                var identities = new ShooterGpuFrame(640, 360);
                var joined = new ShooterGpuFrame(640, 360);
                var a = identities.AddClear(Color.Red);
                var b = identities.AddClear(Color.Blue); b.Transform = matrices[1];
                joined.Append(identities, matrices[1], new Rectangle(0, 0, 640, 360));
                Require(ReferenceEquals(a.Points, joined.Commands[0].Points) && ReferenceEquals(b.Points, joined.Commands[1].Points),
                    "Identity Append did not share immutable point arrays.");
                Require(!ReferenceEquals(a, joined.Commands[0]), "Identity Append shared mutable command state.");
                joined.Commands[0].Scissor = Rectangle.Empty;
                Require(a.Scissor.Width == 640, "Appended command edits changed source command state.");
                joined.Clear(); identities.Clear();
                Require(matrices[1].IsIdentity && custom.Transform.Elements.Length == 6, "Clearing appended frames disposed a source matrix.");
                Console.WriteLine("Append equivalence PASS: exact native-GDI points/scissors, nested transforms, >64 clip keys, identity sharing, custom ownership.");
            }
            finally {
                source.Clear();
                foreach (Matrix matrix in matrices) if (matrix != null) matrix.Dispose();
            }
        }

        private static void CompareAppendedFrames(ShooterGpuFrame expected, ShooterGpuFrame actual)
        {
            Require(expected.Commands.Count == actual.Commands.Count, "Append changed command count/order.");
            for (int i = 0; i < expected.Commands.Count; i++) {
                var a = expected.Commands[i]; var b = actual.Commands[i];
                Require(a.Scissor == b.Scissor, "Append changed native-GDI scissor at command " + i + ": " + a.Scissor + " != " + b.Scissor);
                Require(ReferenceEquals(a.Image, b.Image) && ReferenceEquals(a.UvPixels, b.UvPixels) && ReferenceEquals(a.Colors, b.Colors)
                    && a.Revision == b.Revision && a.Linear == b.Linear && a.BlendMode == b.BlendMode
                    && a.SourceBounds == b.SourceBounds && ReferenceEquals(a.TextureTransform, b.TextureTransform)
                    && a.Custom == b.Custom && a.CustomTransformed == b.CustomTransformed && a.ReleaseCustom == b.ReleaseCustom,
                    "Append changed command metadata/order at " + i);
                if (a.Points != null) for (int p = 0; p < a.Points.Length; p++)
                    Require(a.Points[p] == b.Points[p], "Append changed native-GDI point at command " + i + ", vertex " + p
                        + ": " + a.Points[p].X.ToString("R") + "," + a.Points[p].Y.ToString("R")
                        + " != " + b.Points[p].X.ToString("R") + "," + b.Points[p].Y.ToString("R"));
                if (a.Transform != null) {
                    float[] x = a.Transform.Elements, y = b.Transform.Elements;
                    for (int k = 0; k < 6; k++) Require(x[k] == y[k], "Append changed custom matrix composition.");
                } else Require(b.Transform == null, "Append did not bake geometry transform.");
            }
        }

        // Frozen pre-optimization behavior: both the exact-equivalence oracle and CPU timing baseline.
        private static void LegacyAppend(ShooterGpuFrame destination, ShooterGpuFrame source, Matrix transform, Rectangle clip)
        {
            foreach (var original in source.Commands) {
                var command = original.Copy(); command.OwnedTransform = null;
                if (original.Points != null) {
                    command.Points = (PointF[])original.Points.Clone();
                    if (original.Transform != null) original.Transform.TransformPoints(command.Points);
                    if (transform != null) transform.TransformPoints(command.Points);
                }
                command.Transform = null;
                if (original.CustomTransformed != null && (original.Transform != null || transform != null)) {
                    command.OwnedTransform = original.Transform == null ? new Matrix() : original.Transform.Clone();
                    if (transform != null) command.OwnedTransform.Multiply(transform, MatrixOrder.Append);
                    command.Transform = command.OwnedTransform;
                }
                Rectangle scissor = Rectangle.Intersect(original.Scissor, new Rectangle(0, 0, source.Width, source.Height));
                if (scissor.Width <= 0 || scissor.Height <= 0) scissor = Rectangle.Empty;
                else if (transform != null && !transform.IsIdentity) {
                    RectangleF r = scissor;
                    PointF[] corners = new PointF[] { new PointF(r.Left, r.Top), new PointF(r.Right, r.Top),
                        new PointF(r.Right, r.Bottom), new PointF(r.Left, r.Top), new PointF(r.Right, r.Bottom), new PointF(r.Left, r.Bottom) };
                    transform.TransformPoints(corners);
                    float left = corners[0].X, top = corners[0].Y, right = left, bottom = top;
                    for (int p = 1; p < corners.Length; p++) {
                        left = Math.Min(left, corners[p].X); top = Math.Min(top, corners[p].Y);
                        right = Math.Max(right, corners[p].X); bottom = Math.Max(bottom, corners[p].Y);
                    }
                    scissor = Rectangle.FromLTRB((int)Math.Floor(left), (int)Math.Floor(top), (int)Math.Ceiling(right), (int)Math.Ceiling(bottom));
                }
                command.Scissor = Rectangle.Intersect(clip, scissor);
                destination.Commands.Add(command);
            }
        }

        private static void BenchmarkAppend()
        {
            var source = new ShooterGpuFrame(640, 360);
            PointF[] points = new PointF[] { new PointF(1.25f, 2.5f), new PointF(50, 20), new PointF(8, 80) };
            Rectangle clip = new Rectangle(0, 0, 1280, 720);
            for (int i = 0; i < 10000; i++) source.AddTriangles(null, points, null, null, new Rectangle(0, 0, 640, 360));
            var a = new ShooterGpuFrame(1280, 720); var b = new ShooterGpuFrame(1280, 720); var c = new ShooterGpuFrame(1280, 720);
            double[] legacy = new double[8], optimized = new double[8];
            using (var first = new Matrix(0.5f, 0, 0, 0.5f, 320, 0))
            using (var second = new Matrix(1, 0, 0, 1, 0, 180))
            for (int run = 0; run < 10; run++) for (int pass = 0; pass < 2; pass++) {
                bool fast = (run + pass) % 2 == 0;
                a.Clear(); b.Clear(); c.Clear();
                long started = Stopwatch.GetTimestamp();
                if (fast) { a.Append(source, first, clip); b.Append(a, second, clip); c.Append(b, null, clip); }
                else { LegacyAppend(a, source, first, clip); LegacyAppend(b, a, second, clip); LegacyAppend(c, b, null, clip); }
                double ms = (Stopwatch.GetTimestamp() - started) * 1000.0 / Stopwatch.Frequency;
                if (run >= 2) (fast ? optimized : legacy)[run - 2] = ms;
                Require(c.Commands.Count == 10000, "Append benchmark lost commands.");
            }
            a.Clear(); b.Clear(); c.Clear(); source.Clear();
            Array.Sort(legacy); Array.Sort(optimized);
            Console.WriteLine("Append synthetic 10000 commands, three stages: native-GDI reference median=" + legacy[4].ToString("F2")
                + "ms; managed median=" + optimized[4].ToString("F2") + "ms (not live frame timing).");
        }

        private static void NoOpTransformedPass(DeadSignalOpenGlFunctionLoader loader, int width, int height, Matrix transform, Rectangle clip) { }

        private static void CheckTextures(DeadSignalOpenGlFunctionLoader loader, ShooterGpuBackend gpu)
        {
            using (var atlas = new Bitmap(4, 2, PixelFormat.Format32bppArgb))
            using (var premultiplied = new Bitmap(2, 2, PixelFormat.Format32bppPArgb))
            using (var rgb = new Bitmap(2, 2, PixelFormat.Format24bppRgb))
            {
                for (int y = 0; y < 2; y++) for (int x = 0; x < 4; x++)
                    atlas.SetPixel(x, y, x == 1 ? Color.FromArgb(128, 255, 0, 0) : Color.Lime);
                using (var g = Graphics.FromImage(premultiplied)) g.Clear(Color.FromArgb(128, 255, 0, 0));
                using (var g = Graphics.FromImage(rgb)) g.Clear(Color.Blue);
                var frame = new ShooterGpuFrame(16, 16);
                Rectangle clip = new Rectangle(0, 0, 16, 16);
                frame.AddImage(atlas, new RectangleF(0, 0, 8, 8), new RectangleF(1, 0, 1, 2), clip);
                frame.AddImage(atlas, new RectangleF(8, 0, 8, 8), new RectangleF(1, 0, 1, 2), clip, null, null, 0, false, true);
                frame.AddImage(premultiplied, new RectangleF(0, 8, 8, 8), new RectangleF(0, 0, 2, 2), clip);
                frame.AddImage(rgb, new RectangleF(8, 8, 8, 8), new RectangleF(0, 0, 2, 2), clip);
                gpu.Compose(loader, frame);
                byte[] pixels = Read(loader, gpu);
                for (int x = 0; x < 16; x++) Pixel(pixels, 16, x, 3, 128, 0, 0, 128, "atlas neighbor clamp nearest/linear");
                Pixel(pixels, 16, 2, 10, 128, 0, 0, 128, "PArgb not double premultiplied");
                Pixel(pixels, 16, 10, 10, 0, 0, 255, 255, "RGB conversion");
                Require(gpu.LastTextureUploads == 3, "Initial image identity upload count wrong.");
                gpu.Compose(loader, frame); Require(gpu.LastTextureUploads == 0, "Unchanged textures uploaded again.");
                atlas.SetPixel(1, 0, Color.Blue); atlas.SetPixel(1, 1, Color.Blue);
                frame.Commands[0].Revision = frame.Commands[1].Revision = 1;
                gpu.Compose(loader, frame);
                Require(gpu.LastTextureUploads == 1, "Mutable image revision did not upload once.");
                Pixel(Read(loader, gpu), 16, 3, 3, 0, 0, 255, 255, "revised bitmap");
                using (var uv = new Matrix(1, 0, 0, 1, 1, 0)) {
                    frame.Clear();
                    var command = frame.AddImage(atlas, new RectangleF(0, 0, 16, 16), new RectangleF(0, 0, 1, 2), clip, null, null, 1);
                    command.SourceBounds = new RectangleF(0, 0, 4, 2); command.TextureTransform = uv;
                    gpu.Compose(loader, frame);
                    Pixel(Read(loader, gpu), 16, 8, 8, 0, 0, 255, 255, "texture affine transform");
                }
            }
            CheckNegativeStride(loader, gpu);
        }

        private static void CheckNegativeStride(DeadSignalOpenGlFunctionLoader loader, ShooterGpuBackend gpu)
        {
            IntPtr memory = Marshal.AllocHGlobal(16);
            try {
                // Scan0 points at the logical top row; a negative stride walks backward in memory.
                Marshal.Copy(new int[] { unchecked((int)0xFF0000FF), unchecked((int)0xFF0000FF),
                    unchecked((int)0xFFFF0000), unchecked((int)0xFFFF0000) }, 0, memory, 4);
                using (var bitmap = new Bitmap(2, 2, -8, PixelFormat.Format32bppPArgb, IntPtr.Add(memory, 8))) {
                    var frame = new ShooterGpuFrame(8, 8);
                    frame.AddImage(bitmap, new RectangleF(0, 0, 8, 8), new RectangleF(0, 0, 2, 2), new Rectangle(0, 0, 8, 8));
                    gpu.Compose(loader, frame);
                    byte[] pixels = Read(loader, gpu);
                    Pixel(pixels, 8, 1, 1, 255, 0, 0, 255, "negative stride top row");
                    Pixel(pixels, 8, 1, 6, 0, 0, 255, 255, "negative stride bottom row");
                }
            } finally { Marshal.FreeHGlobal(memory); }
        }

        private static void CheckLargeAtlasCrops(DeadSignalOpenGlFunctionLoader loader)
        {
            foreach (PixelFormat format in new PixelFormat[] { PixelFormat.Format32bppPArgb,
                PixelFormat.Format32bppArgb, PixelFormat.Format24bppRgb })
            using (var sheet = new Bitmap(32768, 4, format))
            using (var gpu = new ShooterGpuBackend())
            {
                int alpha = format == PixelFormat.Format24bppRgb ? 255 : 128;
                for (int y = 1; y < 3; y++) {
                    sheet.SetPixel(32759, y, Color.Lime);
                    for (int x = 0; x < 4; x++) {
                        sheet.SetPixel(32760 + x, y, x < 2 ? Color.FromArgb(alpha, 255, 0, 0) : Color.Blue);
                        sheet.SetPixel(32764 + x, y, Color.Lime);
                    }
                }
                var frame = new ShooterGpuFrame(32, 8);
                Rectangle clip = new Rectangle(0, 0, 32, 8);
                RectangleF source = new RectangleF(32760, 1, 4, 2);
                frame.AddImage(sheet, new RectangleF(0, 0, 16, 8), source, clip);
                frame.AddImage(sheet, new RectangleF(16, 0, 16, 8), source, clip);
                gpu.Compose(loader, frame);
                Require(gpu.LastTextureUploads == 1 && gpu.LastTextureCropUploads == 1 && gpu.LastDrawCalls == 1
                    && gpu.CachedTextureCount == 1 && gpu.CachedTextureBytes == 32,
                    "32768 sheet did not use one batched, 4x2 lossless crop: " + format);
                byte[] pixels = Read(loader, gpu);
                Pixel(pixels, 32, 0, 3, alpha, 0, 0, alpha, "large sheet cropped first texel " + format);
                Pixel(pixels, 32, 15, 3, 0, 0, 255, 255, "large sheet cropped last texel " + format);
                frame.Commands[1].Linear = true;
                gpu.Compose(loader, frame);
                Require(gpu.LastTextureUploads == 0 && gpu.LastTextureCropUploads == 0, "Crop was uploaded again for filtering change.");
                pixels = Read(loader, gpu);
                Pixel(pixels, 32, 16, 3, alpha, 0, 0, alpha, "large crop linear left neighbor guard");
                Pixel(pixels, 32, 31, 3, 0, 0, 255, 255, "large crop linear right neighbor guard");
                for (int y = 1; y < 3; y++) sheet.SetPixel(32760, y, Color.Yellow);
                frame.Commands[0].Revision = frame.Commands[1].Revision = 1;
                gpu.Compose(loader, frame);
                Require(gpu.LastTextureUploads == 1 && gpu.LastTextureCropUploads == 1 && gpu.CachedTextureBytes == 32,
                    "Crop revision was not updated in place exactly once.");
                Pixel(Read(loader, gpu), 32, 0, 3, 255, 255, 0, 255, "revised crop first texel");
                frame.Clear();
                frame.AddImage(sheet, new RectangleF(0, 0, 32, 8), new RectangleF(32764, 1, 4, 2), clip, null, null, 1);
                gpu.Compose(loader, frame);
                Require(gpu.CachedTextureCount == 2 && gpu.CachedTextureBytes == 64 && gpu.LastTextureCropUploads == 1,
                    "Different source crops collided in texture cache.");
                Pixel(Read(loader, gpu), 32, 10, 3, 0, 255, 0, 255, "second sprite frame crop");
                gpu.MaxCachedTextures = 0;
                frame.Clear(); gpu.Compose(loader, frame);
                Require(gpu.CachedTextureCount == 0 && gpu.CachedTextureBytes == 0 && gpu.LastTextureEvictions == 2,
                    "Cropped textures escaped shared cache eviction limits.");
                sheet.SetPixel(32760, 1, Color.Red);
            }
        }

        private static void CheckTransforms(DeadSignalOpenGlFunctionLoader loader, ShooterGpuBackend gpu)
        {
            var child = new ShooterGpuFrame(8, 8);
            child.AddClear(Color.Lime);
            child.AddClear(Color.Red, new Rectangle(0, 0, 4, 4));
            var frame = new ShooterGpuFrame(32, 16);
            frame.AddClear(Color.Blue);
            using (var matrix = new Matrix(2, 0, 0, 1, 8, 4)) frame.Append(child, matrix, new Rectangle(10, 0, 12, 16));
            gpu.Compose(loader, frame);
            byte[] pixels = Read(loader, gpu);
            Pixel(pixels, 32, 9, 5, 0, 0, 255, 255, "viewport clip outside");
            Pixel(pixels, 32, 10, 5, 255, 0, 0, 255, "viewport transform/order");
            Pixel(pixels, 32, 18, 9, 0, 255, 0, 255, "viewport transformed clear");
            Pixel(pixels, 32, 23, 9, 0, 0, 255, 255, "viewport right clip");
            using (var matrix = new Matrix(1, 0, 0.5f, 1, 8, 2)) {
                frame.Clear();
                Solid(frame, new RectangleF(0, 0, 4, 4), Color.Red).Transform = matrix;
                gpu.Compose(loader, frame);
                pixels = Read(loader, gpu);
                Pixel(pixels, 32, 10, 3, 255, 0, 0, 255, "sheared vertices");
                Pixel(pixels, 32, 1, 1, 0, 0, 0, 0, "transparent frame initialization");
            }
        }

        private static void CheckBatching(DeadSignalOpenGlFunctionLoader loader, ShooterGpuBackend gpu)
        {
            using (var atlas = new Bitmap(2, 1)) {
                atlas.SetPixel(0, 0, Color.Red); atlas.SetPixel(1, 0, Color.Lime);
                var frame = new ShooterGpuFrame(128, 16);
                for (int x = 0; x < 128; x++) frame.AddImage(atlas, new RectangleF(x, 0, 1, 16),
                    new RectangleF(x % 2, 0, 1, 1), new Rectangle(0, 0, 128, 16));
                gpu.Compose(loader, frame);
                Require(gpu.LastDrawCalls == 1 && gpu.LastGeometryUploads == 1 && gpu.LastVertexCount == 768,
                    "Atlas strips were not combined into one VBO draw.");
                byte[] pixels = Read(loader, gpu);
                Pixel(pixels, 128, 40, 4, 255, 0, 0, 255, "batched red source region");
                Pixel(pixels, 128, 41, 4, 0, 255, 0, 255, "batched green source region");
                frame.Commands[64].SourceCopy = true;
                gpu.Compose(loader, frame); Require(gpu.LastDrawCalls == 3, "State boundary order not preserved.");
                for (int i = 0; i < 4; i++) { gpu.Compose(loader, frame); Require(gpu.LastTextureUploads == 0, "Steady frame uploads bitmap."); }
            }
        }

        private static void CheckLimitsAndLifetime(DeadSignalOpenGlFunctionLoader loader, ShooterGpuBackend gpu)
        {
            using (var first = new Bitmap(2, 2))
            using (var second = new Bitmap(2, 2))
            {
                gpu.MaxCachedTextures = 1;
                gpu.MaxCachedTextureBytes = 16;
                gpu.MaxUnusedFrames = 0;
                var frame = new ShooterGpuFrame(8, 8);
                frame.AddImage(first, new RectangleF(0, 0, 4, 8), new RectangleF(0, 0, 2, 2), new Rectangle(0, 0, 8, 8));
                frame.AddImage(second, new RectangleF(4, 0, 4, 8), new RectangleF(0, 0, 2, 2), new Rectangle(0, 0, 8, 8));
                gpu.Compose(loader, frame);
                Require(gpu.CachedTextureCount == 1 && gpu.CachedTextureBytes == 16, "Texture cache limits exceeded.");
                first.SetPixel(0, 0, Color.Red); // Eviction must never dispose the caller's bitmap.
                frame.Clear(); gpu.Compose(loader, frame);
                Require(gpu.CachedTextureCount == 0 && gpu.LastTextureEvictions == 1, "Unused-frame eviction failed.");
                second.SetPixel(0, 0, Color.Blue);
                gpu.MaxCachedTextures = 256; gpu.MaxCachedTextureBytes = 128L * 1024 * 1024; gpu.MaxUnusedFrames = 180;
            }
            using (var tooWide = new Bitmap(gpu.MaxTextureSize + 1, 1)) {
                var frame = new ShooterGpuFrame(8, 8);
                frame.AddImage(tooWide, new RectangleF(0, 0, 8, 8), new RectangleF(0, 0, tooWide.Width, 1), new Rectangle(0, 0, 8, 8));
                bool rejected = false;
                try { gpu.Compose(loader, frame); }
                catch (InvalidOperationException ex) { rejected = ex.Message.Contains("GL_MAX_TEXTURE_SIZE"); }
                Require(rejected && gpu.LastTextureUploads == 0, "Oversized source region not rejected before upload.");
                tooWide.SetPixel(tooWide.Width - 1, 0, Color.FromArgb(255, 64, 16));
                frame.Clear();
                frame.AddImage(tooWide, new RectangleF(0, 0, 8, 8), new RectangleF(tooWide.Width - 1, 0, 1, 1), new Rectangle(0, 0, 8, 8));
                gpu.Compose(loader, frame);
                Require(gpu.LastTextureUploads == 1 && gpu.LastTextureCropUploads == 1,
                    "Sheet exceeding actual GL limit was not cropped before upload.");
                Pixel(Read(loader, gpu), 8, 4, 4, 255, 64, 16, 255, "last texel beyond GL maximum width");
            }
            using (var image = new Bitmap(1, 1)) {
                var frame = new ShooterGpuFrame(2, 2);
                frame.AddImage(image, new RectangleF(0, 0, 2, 2), new RectangleF(0, 0, 1, 1), new Rectangle(0, 0, 2, 2));
                var disposable = new ShooterGpuBackend();
                disposable.Compose(loader, frame); disposable.Dispose(); disposable.Dispose();
                image.SetPixel(0, 0, Color.Red);
                Require(disposable.ColorTextureId == 0 && disposable.CachedTextureCount == 0, "Dispose did not release GL resources.");
                bool rejected = false;
                try { disposable.Compose(loader, frame); } catch (ObjectDisposedException) { rejected = true; }
                Require(rejected, "Disposed backend accepted a frame.");
            }
        }

        private static void CheckMixedBatches(DeadSignalOpenGlFunctionLoader loader)
        {
            using (var atlas = new Bitmap(2, 1, PixelFormat.Format32bppPArgb))
            using (var other = new Bitmap(2, 1, PixelFormat.Format32bppArgb))
            using (var gpu = new ShooterGpuBackend())
            {
                atlas.SetPixel(0, 0, Color.FromArgb(128, 255, 0, 0)); atlas.SetPixel(1, 0, Color.FromArgb(192, 0, 255, 0));
                other.SetPixel(0, 0, Color.Blue); other.SetPixel(1, 0, Color.Yellow);
                var walls = new ShooterGpuFrame(256, 16);
                Rectangle clip = new Rectangle(0, 0, walls.Width, walls.Height);
                Solid(walls, clip, Color.FromArgb(96, 0, 0, 255));
                for (int x = 0; x < 128; x++) {
                    // Overlap neighboring columns so texture/shade reordering would change pixels.
                    walls.AddImage(atlas, new RectangleF(x * 2, 0, 3, 16), new RectangleF(x % 2, 0, 1, 1), clip);
                    Solid(walls, new RectangleF(x * 2, 0, 3, 16), Color.FromArgb(64, 0, 0, 0));
                    Solid(walls, new RectangleF(x * 2, 0, 4, 16), Color.FromArgb(48, 70, 100, 220));
                }
                walls.AddTriangles(null, new PointF[] { new PointF(0, 0), new PointF(256, 0), new PointF(0, 16) },
                    null, new Color[] { Color.FromArgb(32, 255, 0, 0), Color.FromArgb(96, 0, 255, 0),
                        Color.FromArgb(64, 0, 0, 255) }, clip);
                CheckMixedReference(loader, gpu, walls, 1, "overlapping wall strips/shades/tints/gradient");
                gpu.Compose(loader, walls);
                Require(gpu.LastDrawCalls == 1 && gpu.LastTextureUploads == 0 && gpu.LastGeometryUploads == 1,
                    "Steady mixed wall batch uploaded textures or split draws.");
                Require(gpu.LastImageDimensionQueries == 1, "Repeated wall commands queried GDI image dimensions per command.");
                Console.WriteLine("Mixed wall regression: " + walls.Commands.Count + " ordered commands -> 1 draw, one VBO upload; exact RGBA match to per-command draws.");

                foreach (ShooterGpuBlendMode blend in new ShooterGpuBlendMode[] { ShooterGpuBlendMode.SourceOver,
                    ShooterGpuBlendMode.SourceCopy, ShooterGpuBlendMode.Opaque, ShooterGpuBlendMode.Additive })
                foreach (bool linear in new bool[] { false, true }) {
                    var frame = MixedPair(atlas, atlas);
                    foreach (var c in frame.Commands) { c.BlendMode = blend; c.Linear = linear; }
                    CheckMixedReference(loader, gpu, frame, 1, "mixed " + blend + "/linear=" + linear);
                }

                CheckMixedReference(loader, gpu, MixedPair(atlas, other), 2, "different bitmap identities");
                var boundary = MixedPair(atlas, atlas);
                boundary.Commands[3].Revision = 1;
                CheckMixedReference(loader, gpu, boundary, 2, "revision boundary");
                boundary = MixedPair(atlas, atlas); boundary.Commands[3].Linear = true;
                CheckMixedReference(loader, gpu, boundary, 3, "filter boundaries around solid overlays");
                boundary = MixedPair(atlas, atlas); boundary.Commands[3].Scissor = new Rectangle(0, 0, 8, 16);
                CheckMixedReference(loader, gpu, boundary, 3, "scissor boundaries");
                boundary = MixedPair(atlas, atlas); boundary.Commands[3].BlendMode = ShooterGpuBlendMode.Additive;
                CheckMixedReference(loader, gpu, boundary, 3, "blend boundaries");
                boundary = MixedPair(atlas, atlas);
                boundary.Commands.Insert(3, new ShooterGpuCommand { Custom = NoOpPass, Scissor = new Rectangle(0, 0, 16, 16) });
                CheckMixedReference(loader, gpu, boundary, 2, "custom pass barrier");
                gpu.AtlasCropThreshold = 1;
                CheckMixedReference(loader, gpu, MixedPair(atlas, atlas), 2, "different resident crop regions");
            }
        }

        private static ShooterGpuFrame MixedPair(Bitmap first, Bitmap second)
        {
            var frame = new ShooterGpuFrame(16, 16);
            Rectangle clip = new Rectangle(0, 0, 16, 16);
            Solid(frame, clip, Color.FromArgb(48, 180, 30, 220));
            frame.AddImage(first, clip, new RectangleF(0, 0, 1, 1), clip);
            Solid(frame, clip, Color.FromArgb(64, 0, 0, 0));
            frame.AddImage(second, clip, new RectangleF(1, 0, 1, 1), clip);
            Solid(frame, clip, Color.FromArgb(80, 30, 140, 240));
            return frame;
        }

        private static void CheckMixedReference(DeadSignalOpenGlFunctionLoader loader, ShooterGpuBackend gpu,
            ShooterGpuFrame frame, int expectedDraws, string label)
        {
            gpu.Compose(loader, frame);
            Require(gpu.LastDrawCalls == expectedDraws && gpu.LastGeometryUploads == 1,
                label + ": expected " + expectedDraws + " draws; got " + gpu.LastDrawCalls);
            byte[] actual = Read(loader, gpu);
            using (var referenceGpu = new ShooterGpuBackend()) {
                referenceGpu.AtlasCropThreshold = gpu.AtlasCropThreshold;
                var reference = new ShooterGpuFrame(frame.Width, frame.Height);
                int triangleCommands = 0;
                foreach (var command in frame.Commands) {
                    reference.Commands.Add(command.Copy());
                    // Force each triangle command to draw separately without changing any pixels.
                    reference.AddCustom(NoOpPass, new Rectangle(0, 0, frame.Width, frame.Height));
                    if (command.Custom == null && command.CustomTransformed == null) triangleCommands++;
                }
                referenceGpu.Compose(loader, reference);
                Require(referenceGpu.LastDrawCalls == triangleCommands, "Reference commands unexpectedly batched.");
                byte[] expected = Read(loader, referenceGpu);
                for (int i = 0; i < actual.Length; i++) if (actual[i] != expected[i])
                    throw new Exception(label + ": RGBA byte " + i + " differs: " + actual[i] + " != " + expected[i]);
            }
        }

        private static void NoOpPass(DeadSignalOpenGlFunctionLoader loader, int width, int height) { }

        private static void CheckStateAndPresentation(DeadSignalOpenGlFunctionLoader loader, ShooterGpuBackend gpu)
        {
            var frame = new ShooterGpuFrame(64, 64);
            frame.AddClear(Color.Blue); frame.AddClear(Color.Red, new Rectangle(0, 0, 64, 32));
            DeadSignalWglNative.glViewport(2, 3, 17, 19);
            glEnable(0x0C11); glScissor(1, 1, 1, 1); glColorMask(0, 0, 0, 0);
            gpu.Compose(loader, frame);
            int[] state = new int[4];
            glGetIntegerv(0x0BA2, state);
            Require(state[0] == 2 && state[1] == 3 && state[2] == 17 && state[3] == 19, "Viewport state not restored.");
            glGetIntegerv(0x0C23, state); Require(state[0] == 0 && state[3] == 0, "Color mask not restored.");
            glDisable(0x0C11); glColorMask(1, 1, 1, 1);
            byte[] pixels = Read(loader, gpu);
            Pixel(pixels, 64, 8, 8, 255, 0, 0, 255, "ambient state isolation");
            Pixel(pixels, 64, 8, 48, 0, 0, 255, 255, "FBO vertical orientation");
            {
                var presenter = new DeadSignalOpenGlProductionFramePresenter(loader);
                DeadSignalWglNative.glViewport(0, 0, 64, 64);
                presenter.RenderTexture(gpu.ColorTextureId, 64, 64, new RectangleF(0, 0, 64, 64), false, false, true, true);
                Color top = presenter.ReadPixel(8, 8, 64), bottom = presenter.ReadPixel(8, 48, 64);
                Require(top.R > 250 && top.B < 3 && bottom.B > 250 && bottom.R < 3, "Existing presenter flipY contract wrong.");
            }
            frame = new ShooterGpuFrame(7, 11); frame.AddClear(Color.Lime);
            gpu.Compose(loader, frame);
            Require(gpu.Width == 7 && gpu.Height == 11, "FBO resize dimensions wrong.");
            Pixel(Read(loader, gpu), 7, 6, 10, 0, 255, 0, 255, "FBO resize last pixel");
        }

        private static ShooterGpuCommand Solid(ShooterGpuFrame frame, RectangleF r, Color color)
        {
            return frame.AddTriangles(null, new PointF[] { new PointF(r.Left, r.Top), new PointF(r.Right, r.Top),
                new PointF(r.Right, r.Bottom), new PointF(r.Left, r.Top), new PointF(r.Right, r.Bottom), new PointF(r.Left, r.Bottom) },
                null, new Color[] { color }, new Rectangle(0, 0, frame.Width, frame.Height));
        }

        private static void CheckCustomPasses(DeadSignalOpenGlFunctionLoader loader)
        {
            int draws = 0, releases = 0;
            Action<DeadSignalOpenGlFunctionLoader> release = delegate(DeadSignalOpenGlFunctionLoader owner) {
                Require(ReferenceEquals(owner, loader), "Custom cleanup loader identity changed."); releases++;
            };
            using (var gpu = new ShooterGpuBackend())
            {
                var child = new ShooterGpuFrame(8, 8);
                child.AddCustom(delegate(DeadSignalOpenGlFunctionLoader owner, int w, int h, Matrix transform, Rectangle clip) {
                    Require(ReferenceEquals(owner, loader) && w == 16 && h == 16, "Custom target/loader contract wrong.");
                    PointF[] origin = new PointF[] { new PointF(0, 0) };
                    transform.TransformPoints(origin);
                    Require(origin[0] == new PointF(4, 4) && clip == new Rectangle(4, 4, 8, 8), "Appended custom transform/scissor wrong.");
                    draws++;
                    DeadSignalWglNative.glClearColor(0, 1, 0, 1);
                    DeadSignalWglNative.glClear(0x00004000);
                    loader.GetDelegate<Bind>("glBindFramebuffer")(0x8D40, 0);
                    loader.GetDelegate<Bind>("glBindBuffer")(0x8892, 0);
                    loader.GetDelegate<Capability>("glUseProgram")(0);
                    loader.GetDelegate<Capability>("glActiveTexture")(0x84C1);
                    loader.GetDelegate<PixelStore>("glPixelStorei")(0x0CF2, 1);
                    glDisable(0x0C11); glColorMask(0, 0, 0, 0);
                    DeadSignalWglNative.glViewport(0, 0, 1, 1);
                }, new Rectangle(0, 0, 8, 8), null, release);
                var frame = new ShooterGpuFrame(16, 16);
                frame.AddClear(Color.Red);
                using (var matrix = new Matrix(1, 0, 0, 1, 4, 4)) frame.Append(child, matrix, new Rectangle(0, 0, 16, 16));
                Solid(frame, new RectangleF(8, 0, 8, 16), Color.Blue);
                for (int i = 0; i < 2; i++) {
                    gpu.Compose(loader, frame);
                    byte[] pixels = Read(loader, gpu);
                    Pixel(pixels, 16, 1, 1, 255, 0, 0, 255, "triangles before custom");
                    Pixel(pixels, 16, 5, 5, 0, 255, 0, 255, "ordered custom draw/scissor");
                    Pixel(pixels, 16, 10, 5, 0, 0, 255, 255, "triangles after custom/state reset");
                    Require(gpu.LastDrawCalls == 2 && gpu.LastGeometryUploads == 1, "Custom barrier changed upload/draw count.");
                }
                frame.Clear(); child.Clear();
            }
            Require(draws == 2 && releases == 1, "Custom release registration was not deduplicated.");
            using (var gpu = new ShooterGpuBackend()) {
                var frame = new ShooterGpuFrame(8, 8);
                frame.AddCustom(delegate(DeadSignalOpenGlFunctionLoader owner, int w, int h) {
                    throw new InvalidOperationException("synthetic custom failure");
                }, new Rectangle(0, 0, 8, 8), release);
                bool rejected = false;
                try { gpu.Compose(loader, frame); }
                catch (InvalidOperationException ex) { rejected = ex.Message == "synthetic custom failure"; }
                Require(rejected, "Custom failure did not propagate to the CPU fallback boundary.");
                frame.Clear(Color.Red); gpu.Compose(loader, frame);
                Pixel(Read(loader, gpu), 8, 1, 1, 255, 0, 0, 255, "composition after custom failure");
            }
            Require(releases == 2, "Failed custom pass resources were not released.");
        }

        private static byte[] Read(DeadSignalOpenGlFunctionLoader loader, ShooterGpuBackend gpu)
        {
            var gen = loader.GetDelegate<Gen>("glGenFramebuffers");
            var bind = loader.GetDelegate<Bind>("glBindFramebuffer");
            var attach = loader.GetDelegate<Attach>("glFramebufferTexture2D");
            var delete = loader.GetDelegate<Delete>("glDeleteFramebuffers");
            var read = loader.GetDelegate<ReadPixels>("glReadPixels");
            int[] previous = new int[1]; glGetIntegerv(0x8CA6, previous);
            int fbo; gen(1, out fbo);
            try {
                bind(0x8D40, fbo); attach(0x8D40, 0x8CE0, 0x0DE1, gpu.ColorTextureId, 0);
                byte[] raw = new byte[gpu.Width * gpu.Height * 4];
                read(0, 0, gpu.Width, gpu.Height, 0x1908, 0x1401, raw);
                byte[] topFirst = new byte[raw.Length];
                for (int y = 0; y < gpu.Height; y++) Buffer.BlockCopy(raw, (gpu.Height - 1 - y) * gpu.Width * 4,
                    topFirst, y * gpu.Width * 4, gpu.Width * 4);
                return topFirst;
            }
            finally { bind(0x8D40, previous[0]); delete(1, ref fbo); }
        }

        private static void Pixel(byte[] pixels, int width, int x, int y, int r, int g, int b, int a, string label)
        {
            int p = (y * width + x) * 4;
            Require(Math.Abs(pixels[p] - r) <= 2 && Math.Abs(pixels[p + 1] - g) <= 2
                && Math.Abs(pixels[p + 2] - b) <= 2 && Math.Abs(pixels[p + 3] - a) <= 2,
                label + " at " + x + "," + y + ": actual " + pixels[p] + "," + pixels[p + 1] + "," + pixels[p + 2] + "," + pixels[p + 3]
                + " expected " + r + "," + g + "," + b + "," + a);
        }

        private static void Require(bool condition, string message) { if (!condition) throw new Exception(message); }
        private sealed class TestSurface : Control
        {
            protected override CreateParams CreateParams { get { var p = base.CreateParams; p.ClassStyle |= 0x20; return p; } }
        }

        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate void Gen(int count, out int id);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate void Delete(int count, ref int id);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate void Bind(uint target, int id);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate void Capability(uint value);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate void PixelStore(uint name, int value);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate void Attach(uint target, uint attachment, uint textureTarget, int texture, int level);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate void ReadPixels(int x, int y, int width, int height, uint format, uint type, byte[] pixels);
        [DllImport("opengl32.dll")] private static extern void glGetIntegerv(uint name, int[] values);
        [DllImport("opengl32.dll")] private static extern void glEnable(uint name);
        [DllImport("opengl32.dll")] private static extern void glDisable(uint name);
        [DllImport("opengl32.dll")] private static extern void glScissor(int x, int y, int w, int h);
        [DllImport("opengl32.dll")] private static extern void glColorMask(byte r, byte g, byte b, byte a);
    }
}
