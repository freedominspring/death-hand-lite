using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace DeadSignalNative
{
    // Optional standalone runner; production entry points are unchanged. Parent may call Run().
    internal static class ShooterCanvasTests
    {
#if SHOOTER_CANVAS_TEST_MAIN
        [STAThread]
        private static int Main()
        {
            try { Run(); return 0; }
            catch (Exception ex) { Console.Error.WriteLine(ex); return 1; }
        }
#endif

        internal static void Run()
        {
            using (var surface = new TestSurface()) {
                surface.Size = new Size(16, 16);
                IntPtr handle = surface.Handle;
                using (var context = new DeadSignalOpenGlContext(surface)) {
                    string error;
                    bool ok = context.RunWithCurrent(delegate(DeadSignalOpenGlFunctionLoader loader) {
                        CheckCapture(loader, false);
                        CheckCapture(loader, true);
                        CheckGeometry(loader);
                        CheckClipBarrier(loader);
                        CheckOutlineBatch(loader);
                        CheckSparseAnimationCrop(loader);
                        ShooterCanvasClippingTests.CheckRecording(delegate(ShooterGpuFrame expected, ShooterGpuFrame actual) {
                            using(var gpu=new ShooterGpuBackend()) {
                                gpu.Compose(loader,expected);byte[] reference=Read(loader,gpu);
                                gpu.Compose(loader,actual);byte[] pixels=Read(loader,gpu);
                                Require(reference.Length==pixels.Length,"Clipping changed image dimensions.");
                                for(int i=0;i<pixels.Length;i++)Require(reference[i]==pixels[i],"Clipping RGBA mismatch at byte "+i);
                            }
                        });
                        string glError = loader.DrainErrors("Shooter Canvas regression");
                        Require(string.IsNullOrEmpty(glError), glError);
                    }, out error);
                    Require(ok, "Hidden Canvas GL tests failed: " + error);
                }
            }
            Console.WriteLine("Shooter Canvas PASS: bounded raster layers, CPU/GPU parity, convex/direct-line geometry, concave ear clipping, transformed clips, SetClip raster ordering and restored state.");
        }

        private static void CheckSparseAnimationCrop(DeadSignalOpenGlFunctionLoader loader)
        {
            using (var atlas = new Bitmap(256, 128, PixelFormat.Format32bppPArgb))
            using (var full = new ShooterGpuBackend())
            using (var cropped = new ShooterGpuBackend())
            {
                cropped.MaxCachedTextures = 4; cropped.MaxCachedTextureBytes = 16384;
                for (int y = 0; y < atlas.Height; y++) for (int x = 0; x < atlas.Width; x++)
                    atlas.SetPixel(x, y, Color.FromArgb(96 + (x % 128), x % 256, y * 2, (x ^ y) % 256));
                long evictions = 0;
                for (int pose = 0; pose < 24; pose++)
                {
                    var reference = new ShooterGpuFrame(160, 120);
                    var actual = new ShooterGpuFrame(160, 120);
                    var source = new Rectangle((pose % 8) * 32, ((pose / 8) % 4) * 32, 32, 32);
                    using (var transform = new Matrix())
                    using (var view = new Matrix(0.9f, 0, 0, 0.9f, 5.25f, 4.5f))
                    {
                        transform.RotateAt(pose * 13, new PointF(80, 60));
                        var child = new ShooterGpuFrame(160, 120);
                        var command = child.AddImage(atlas, new RectangleF(pose % 3 == 0 ? 114 : 45, 27, pose % 3 == 0 ? -69 : 69, 61),
                            source, new Rectangle(10, 8, 138, 102), transform, Color.FromArgb(179, 255, 255, 255), 0, false, pose % 2 != 0);
                        reference.Append(child, view, new Rectangle(0, 0, 160, 120));
                        command.PreferSourceCrop = true;
                        actual.Append(child, view, new Rectangle(0, 0, 160, 120));
                        Require(actual.Commands[0].PreferSourceCrop, "Viewport append lost sparse-frame upload policy.");
                        full.Compose(loader, reference); byte[] expected = Read(loader, full);
                        cropped.Compose(loader, actual); byte[] pixels = Read(loader, cropped);
                        for (int i = 0; i < pixels.Length; i++)
                            Require(Math.Abs(expected[i] - pixels[i]) <= 1, "Sparse animation crop changed RGBA at pose " + pose + " byte " + i);
                        Require(cropped.LastLargestTextureUploadBytes == 32 * 32 * 4, "Sparse animation uploaded a complete atlas.");
                        evictions += cropped.LastTextureEvictions;
                        cropped.Compose(loader, actual);
                        Require(cropped.LastTextureUploads == 0, "Repeated reaction frame was uploaded again.");
                        actual.Commands[0].Revision = pose + 1;
                        cropped.Compose(loader, actual);
                        Require(cropped.LastTextureUploads == 1, "Reaction frame revision was ignored.");
                    }
                    reference.Clear(); actual.Clear();
                }
                Require(evictions > 0, "Sparse animation fixture did not test eviction.");
            }
            Console.WriteLine("Sparse reaction upload PASS: 24 RGBA comparisons within one rounding unit, nearest/linear, mirrored/rotated/viewport clips, warm reuse, revisions and bounded eviction.");
        }

        private static void CheckCapture(DeadSignalOpenGlFunctionLoader loader, bool transformed)
        {
            const int w = 960, h = 540;
            ShooterCanvas.Capture previous = ShooterCanvas.Active;
            using (var target = new Bitmap(w, h, PixelFormat.Format32bppPArgb))
            using (var expected = new Bitmap(w, h, PixelFormat.Format32bppPArgb))
            using (var capture = new ShooterCanvas.Capture())
            using (var gpu = new ShooterGpuBackend())
            {
                try {
                    capture.Register(target); ShooterCanvas.Active = capture;
                    using (var canvas = ShooterCanvas.FromImage(target))
                    using (var cpu = Graphics.FromImage(expected)) {
                        Color background = Color.FromArgb(255, 9, 13, 21);
                        canvas.Clear(background); cpu.Clear(background);
                        canvas.SmoothingMode = cpu.SmoothingMode = SmoothingMode.AntiAlias;
                        canvas.InterpolationMode = cpu.InterpolationMode = InterpolationMode.NearestNeighbor;
                        canvas.PixelOffsetMode = cpu.PixelOffsetMode = PixelOffsetMode.Default;
                        if (transformed) DrawTransformed(canvas, cpu);
                        else DrawMarkers(canvas, cpu);
                    }
                    int expectedLayers = transformed ? 4 : 40;
                    Require(capture.Owned.Count == expectedLayers, "Fallback layer count changed: " + capture.Owned.Count);
                    long totalArea = 0;
                    int maximumArea = 0;
                    foreach (Bitmap layer in capture.Owned) {
                        int area = checked(layer.Width * layer.Height);
                        Require(area < w * h / 64, "Small marker fallback allocated a near-full-frame bitmap: " + layer.Width + "x" + layer.Height);
                        Require(layer.PixelFormat == PixelFormat.Format32bppPArgb, "Fallback layer lost premultiplied pixel format.");
                        totalArea += area; maximumArea = Math.Max(maximumArea, area);
                    }
                    Require(totalArea < w * h / 4, "Aggregate small-marker fallback area exceeded one quarter frame.");
                    ShooterGpuFrame frame = capture.Frames[target];
                    int images = 0;
                    foreach (var command in frame.Commands) if (command.Image != null) {
                        Require(capture.Owned.Contains(command.Image), "Raster command does not reference its owned cropped layer.");
                        Require(command.SourceBounds == new RectangleF(0, 0, command.Image.Width, command.Image.Height),
                            "Cropped layer UV bounds do not match its actual pixel dimensions.");
                        images++;
                    }
                    Require(images == expectedLayers, "Fallback commands lost a marker or split a single crop unexpectedly.");
                    gpu.Compose(loader, frame);
                    ComparePixels(expected, Read(loader, gpu));
                    gpu.Compose(loader, frame);
                    Require(gpu.LastTextureUploads == 0, "Unchanged captured fallback layers were uploaded again.");
                    Console.WriteLine("Canvas " + (transformed ? "transformed/clip" : "40 map markers")
                        + ": " + images + " crops, max area=" + maximumArea + ", total area=" + totalArea
                        + " vs full frame=" + (w * h) + "; CPU/GPU parity PASS.");
                }
                finally { ShooterCanvas.Active = previous; }
            }
        }

        private static void DrawMarkers(ShooterCanvas canvas, Graphics cpu)
        {
            using (var pen = new Pen(Color.FromArgb(208, 242, 186, 43), 1.5f))
            for (int i = 0; i < 40; i++) {
                RectangleF rect = new RectangleF(30 + i % 8 * 100, 25 + i / 8 * 85, 14, 10);
                canvas.DrawEllipse(pen, rect); cpu.DrawEllipse(pen, rect);
                Require(canvas.Commands != null, "Canvas did not register the marker target."); // Flush each marker as in interleaved map drawing.
            }
        }

        private static void DrawTransformed(ShooterCanvas canvas, Graphics cpu)
        {
            GraphicsState canvasState = canvas.Save(), cpuState = cpu.Save();
            using (var transform = new Matrix(1.5f, 0, 0, 1.25f, 350, 110))
            using (var ellipsePen = new Pen(Color.FromArgb(192, 224, 87, 160), 3f))
            using (var pathPen = new Pen(Color.FromArgb(184, 60, 205, 171), 2f))
            using (var dashPen = new Pen(Color.FromArgb(216, 227, 235, 248), 2f))
            using (var path = new GraphicsPath())
            {
                canvas.Transform = transform; cpu.Transform = transform;
                Rectangle clip = new Rectangle(0, 0, 18, 22);
                canvas.SetClip(clip); cpu.SetClip(clip);
                RectangleF ellipse = new RectangleF(-4, 2, 28, 16);
                canvas.DrawEllipse(ellipsePen, ellipse); cpu.DrawEllipse(ellipsePen, ellipse);
                Require(canvas.Commands != null, "Transformed ellipse was not captured.");
                path.AddBezier(new PointF(-3, 17), new PointF(5, -4), new PointF(16, 30), new PointF(23, 5));
                canvas.DrawPath(pathPen, path); cpu.DrawPath(pathPen, path);
                Require(canvas.Commands != null, "Transformed path was not captured.");
                dashPen.DashStyle = DashStyle.DashDot;
                canvas.DrawLine(dashPen, -6, 11, 28, 15); cpu.DrawLine(dashPen, -6, 11, 28, 15);
                Require(canvas.Commands != null, "Transformed dashed line was not captured.");
                canvas.Restore(canvasState); cpu.Restore(cpuState);
                canvas.DrawEllipse(ellipsePen, 850, 30, 12, 12); cpu.DrawEllipse(ellipsePen, 850, 30, 12, 12);
                Require(canvas.Commands != null, "Restored ellipse was not captured.");
            }
        }

        private static void ComparePixels(Bitmap expected, byte[] actual)
        {
            int w = expected.Width, h = expected.Height;
            int[] pixels = new int[w * h];
            BitmapData bits = expected.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadOnly, PixelFormat.Format32bppPArgb);
            try {
                for (int y = 0; y < h; y++) Marshal.Copy(IntPtr.Add(bits.Scan0, y * bits.Stride), pixels, y * w, w);
            }
            finally { expected.UnlockBits(bits); }
            for (int i = 0; i < pixels.Length; i++) {
                int color = pixels[i], at = i * 4;
                int r = (color >> 16) & 255, g = (color >> 8) & 255, b = color & 255, a = (int)((uint)color >> 24);
                if (Math.Abs(actual[at] - r) > 2 || Math.Abs(actual[at + 1] - g) > 2
                    || Math.Abs(actual[at + 2] - b) > 2 || Math.Abs(actual[at + 3] - a) > 2)
                    throw new Exception("Canvas CPU/GPU pixel mismatch at " + (i % w) + "," + (i / w)
                        + ": GPU=" + actual[at] + "," + actual[at + 1] + "," + actual[at + 2] + "," + actual[at + 3]
                        + "; CPU=" + r + "," + g + "," + b + "," + a);
            }
        }

        private static void CheckGeometry(DeadSignalOpenGlFunctionLoader loader)
        {
            PointF[][] shapes = new PointF[][] {
                new PointF[] { new PointF(4,4), new PointF(36,4), new PointF(4,36) },
                new PointF[] { new PointF(4,4), new PointF(36,4), new PointF(36,36), new PointF(4,36) },
                new PointF[] { new PointF(4,16), new PointF(36,16), new PointF(36,24), new PointF(4,24) },
                new PointF[] { new PointF(4,4), new PointF(36,20), new PointF(4,36), new PointF(12,20) },
                new PointF[] { new PointF(4,4), new PointF(36,4), new PointF(36,20), new PointF(20,20), new PointF(20,36), new PointF(4,36) }
            };
            int[] areas = new int[] { 512, 1024, 256, 384, 768 };
            int[] clippedAreas = new int[] { 128, 256, 128, 224, 192 };
            int cases = 0;
            for (int shape = 0; shape < shapes.Length; shape++)
            foreach (bool clipped in new bool[] { false, true })
            foreach (bool reversed in new bool[] { false, true })
            using (var target = new Bitmap(96, 96, PixelFormat.Format32bppPArgb))
            using (var capture = new ShooterCanvas.Capture())
            using (var gpu = new ShooterGpuBackend())
            using (var matrix = new Matrix(2, 0, 0, 2, 8, 6))
            using (var brush = new SolidBrush(Color.FromArgb(128, 255, 64, 32)))
            using (var pen = new Pen(brush.Color, 8))
            {
                ShooterCanvas.Capture previous = ShooterCanvas.Active;
                try {
                    capture.Register(target); ShooterCanvas.Active = capture;
                    PointF[] polygon = (PointF[])shapes[shape].Clone();
                    if (reversed) Array.Reverse(polygon);
                    using (var canvas = ShooterCanvas.FromImage(target)) {
                        canvas.Transform = matrix;
                        if (clipped) canvas.SetClip(new Rectangle(12, 12, 16, 16));
                        if (shape == 2) canvas.DrawLine(pen, reversed ? 36 : 4, 20, reversed ? 4 : 36, 20);
                        else canvas.FillPolygon(brush, polygon);
                    }
                    ShooterGpuFrame frame = capture.Frames[target];
                    Require(capture.Owned.Count == 0, "Solid geometry unexpectedly used bitmap raster fallback.");
                    Require(frame.Commands.Count > 0, "Canvas fast path dropped visible geometry.");
                    if (shape < 3) Require(frame.Commands.Count == 1, "Convex triangle/quad/direct line was not recorded as one command.");
                    else if (!clipped) Require(frame.Commands.Count == polygon.Length - 2, "Concave polygon no longer uses ear-clipped triangles.");
                    Rectangle screenClip = clipped ? new Rectangle(32, 30, 32, 32) : new Rectangle(0, 0, 96, 96);
                    double area = 0;
                    foreach (var command in frame.Commands) {
                        Require(command.Image == null && !command.SourceCopy, "Solid polygon/line state changed.");
                        if (!clipped) Require(command.UvPixels == null && command.Colors.Length == 1,
                            "Unclipped solid fast path lost null UVs or compact uniform color.");
                        for (int i = 0; i < command.Points.Length; i++) {
                            PointF p = command.Points[i];
                            Require(p.X >= screenClip.Left && p.X <= screenClip.Right && p.Y >= screenClip.Top && p.Y <= screenClip.Bottom,
                                "Clipped vertex escaped the transformed clip rectangle.");
                        }
                        for (int i = 0; i < command.Points.Length; i += 3) {
                            PointF a = command.Points[i], b = command.Points[i+1], c = command.Points[i+2];
                            area += Math.Abs((double)(b.X-a.X)*(c.Y-a.Y) - (double)(b.Y-a.Y)*(c.X-a.X)) * 0.5;
                        }
                    }
                    Require(area == 4 * (clipped ? clippedAreas[shape] : areas[shape]), "Triangulation/clipping changed exact polygon area for shape " + shape);
                    matrix.TransformPoints(polygon);
                    gpu.Compose(loader, frame);
                    CheckPolygonInterior(Read(loader, gpu), polygon, screenClip);
                    cases++;
                }
                finally { ShooterCanvas.Active = previous; }
            }
            Console.WriteLine("Canvas geometry: " + cases + " winding/clip cases PASS; exact areas/clip bounds, single convex commands, concave holes and no bitmap fallbacks.");
        }

        private static void CheckPolygonInterior(byte[] pixels, PointF[] polygon, Rectangle clip)
        {
            int visible = 0;
            for (int y = 0; y < 96; y++) for (int x = 0; x < 96; x++) {
                double px = x + 0.5, py = y + 0.5;
                bool inside = false, edge = false;
                for (int i = 0, j = polygon.Length - 1; i < polygon.Length; j = i++) {
                    PointF a = polygon[j], b = polygon[i];
                    double cross = (b.X-a.X)*(py-a.Y) - (b.Y-a.Y)*(px-a.X);
                    if (Math.Abs(cross) < 0.000001 && px >= Math.Min(a.X,b.X) && px <= Math.Max(a.X,b.X)
                        && py >= Math.Min(a.Y,b.Y) && py <= Math.Max(a.Y,b.Y)) edge = true;
                    if ((a.Y > py) != (b.Y > py) && px < (b.X-a.X)*(py-a.Y)/(b.Y-a.Y) + a.X) inside = !inside;
                }
                // Exact-edge pixels follow GL's top-left rule; the independent oracle checks all
                // other pixel centers, including concave holes and every pixel outside the clip.
                if (edge) continue;
                inside = inside && clip.Contains(x, y);
                int at = (y * 96 + x) * 4;
                int r = inside ? 128 : 0, g = inside ? 32 : 0, bValue = inside ? 16 : 0, alpha = inside ? 128 : 0;
                Require(Math.Abs(pixels[at]-r) <= 1 && Math.Abs(pixels[at+1]-g) <= 1 && Math.Abs(pixels[at+2]-bValue) <= 1
                    && Math.Abs(pixels[at+3]-alpha) <= 1, "Canvas polygon interior/clip/blend mismatch at " + x + "," + y);
                if (inside) visible++;
            }
            Require(visible > 100, "Geometry regression did not exercise visible pixels.");
        }

        private static void CheckClipBarrier(DeadSignalOpenGlFunctionLoader loader)
        {
            int cases = 0;
            foreach (bool text in new bool[] { false, true })
            foreach (bool pathClip in new bool[] { false, true })
            foreach (CombineMode mode in new CombineMode[] { CombineMode.Replace, CombineMode.Intersect })
            using (var target = new Bitmap(256, 96, PixelFormat.Format32bppPArgb))
            using (var expected = new Bitmap(256, 96, PixelFormat.Format32bppPArgb))
            using (var capture = new ShooterCanvas.Capture())
            using (var gpu = new ShooterGpuBackend())
            using (var font = new Font(FontFamily.GenericSansSerif, 12, FontStyle.Regular, GraphicsUnit.Pixel))
            using (var white = new SolidBrush(Color.White))
            using (var green = new SolidBrush(Color.Lime))
            using (var pen = new Pen(Color.White, 2))
            using (var path = new GraphicsPath())
            {
                ShooterCanvas.Capture previous = ShooterCanvas.Active;
                try {
                    capture.Register(target); ShooterCanvas.Active = capture;
                    using (var canvas = ShooterCanvas.FromImage(target))
                    using (var cpu = Graphics.FromImage(expected)) {
                        canvas.Clear(Color.Transparent); cpu.Clear(Color.Transparent);
                        canvas.SmoothingMode = cpu.SmoothingMode = SmoothingMode.AntiAlias;
                        canvas.TextRenderingHint = cpu.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
                        if (text) { canvas.DrawString("MAP", font, white, 10, 10); cpu.DrawString("MAP", font, white, 10, 10); }
                        else { canvas.DrawEllipse(pen, 10, 10, 24, 18); cpu.DrawEllipse(pen, 10, 10, 24, 18); }
                        // Do not touch canvas.Commands here: it would flush and conceal the bug.
                        Require(capture.Owned.Count == 0, "Pending-raster ordering regression accidentally pre-flushed.");
                        Rectangle clip = new Rectangle(140, 20, 24, 30);
                        if (pathClip) {
                            path.AddRectangle(clip);
                            canvas.SetClip(path, mode); cpu.SetClip(path, mode);
                        } else { canvas.SetClip(clip, mode); cpu.SetClip(clip, mode); }
                        Require(capture.Owned.Count == 1 && capture.Frames[target].Commands.Exists(command => command.Image != null),
                            "SetClip failed to record the pending raster under its original clip.");
                        canvas.FillRectangle(green, 120, 0, 80, 80); cpu.FillRectangle(green, 120, 0, 80, 80);
                    }
                    gpu.Compose(loader, capture.Frames[target]);
                    byte[] pixels = Read(loader, gpu);
                    ComparePixels(expected, pixels);
                    int visibleBeforeClip = 0;
                    for (int y = 0; y < 60; y++) for (int x = 0; x < 100; x++)
                        if (pixels[(y * 256 + x) * 4 + 3] > 0) visibleBeforeClip++;
                    Require(visibleBeforeClip > 10, "New clip erased earlier " + (text ? "text" : "ellipse") + " pixels.");
                    cases++;
                }
                finally { ShooterCanvas.Active = previous; }
            }
            Console.WriteLine("Canvas SetClip ordering: " + cases + " pending text/ellipse + rect/path replace/intersect cases PASS; prior pixels remain visible outside new clip.");
        }

        private static void CheckOutlineBatch(DeadSignalOpenGlFunctionLoader loader)
        {
            for(int pose=0;pose<8;pose++) {
                byte[] reference=null;int referenceCommands=0;
                for(int mode=0;mode<2;mode++) {
                    using(var target=new Bitmap(128,96,PixelFormat.Format32bppPArgb))
                    using(var capture=new ShooterCanvas.Capture())
                    using(var gpu=new ShooterGpuBackend())
                    using(var pen=new Pen(Color.FromArgb(117,211,72,35),pose%2==0?1f:2.75f)) {
                        var previous=ShooterCanvas.Active;
                        try {
                            capture.Register(target);ShooterCanvas.Active=capture;
                            using(var canvas=ShooterCanvas.FromImage(target)) {
                                canvas.Clear(Color.FromArgb(255,15,26,37));
                                if(pose>=2){canvas.TranslateTransform(8,4);canvas.ScaleTransform(.8f,1.15f);canvas.RotateTransform(7);}
                                if(pose==5)canvas.SetClip(new Rectangle(25,16,48,54));
                                if(pose==6)pen.DashStyle=DashStyle.Dash;
                                var points=new[]{new PointF(13.25f,11.5f),new PointF(109.3f,16.8f),
                                    new PointF(97.9f,81.1f),new PointF(24.2f,73.6f)};
                                if(pose==7)points[2]=points[1];
                                if(mode==0)for(int i=0;i<points.Length;i++)canvas.DrawLine(pen,points[i],points[(i+1)%points.Length]);
                                else canvas.DrawPolygon(pen,points);
                            }
                            var frame=capture.Frames[target];
                            gpu.Compose(loader,frame);byte[] pixels=Read(loader,gpu);
                            if(mode==0){reference=pixels;referenceCommands=frame.Commands.Count;}
                            else {
                                Require(pixels.Length==reference.Length,"Outline dimensions changed.");
                                for(int i=0;i<pixels.Length;i++)Require(pixels[i]==reference[i],"Batched outline pixel mismatch: pose "+pose+" byte "+i);
                                if(pose!=5 && pose!=6)Require(frame.Commands.Count==2 && referenceCommands>2,
                                    "Solid outline did not combine its ordered edge commands.");
                            }
                        }finally{ShooterCanvas.Active=previous;}
                    }
                }
            }
            Console.WriteLine("Canvas outline batch: 8 exact RGBA reference comparisons; alpha overlaps, transform, degenerate edges, clips and dashed fallback PASS.");
        }

        private static byte[] Read(DeadSignalOpenGlFunctionLoader loader, ShooterGpuBackend gpu)
        {
            var gen = loader.GetDelegate<Gen>("glGenFramebuffers");
            var bind = loader.GetDelegate<Bind>("glBindFramebuffer");
            var attach = loader.GetDelegate<Attach>("glFramebufferTexture2D");
            var delete = loader.GetDelegate<Delete>("glDeleteFramebuffers");
            var read = loader.GetDelegate<ReadPixels>("glReadPixels");
            int previous; glGetIntegerv(0x8CA6, out previous);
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
            finally { bind(0x8D40, previous); delete(1, ref fbo); }
        }

        private static void Require(bool condition, string message) { if (!condition) throw new Exception(message); }
        private sealed class TestSurface : Control
        {
            protected override CreateParams CreateParams { get { var p = base.CreateParams; p.ClassStyle |= 0x20; return p; } }
        }
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate void Gen(int count, out int id);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate void Delete(int count, ref int id);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate void Bind(uint target, int id);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate void Attach(uint target, uint attachment, uint textureTarget, int texture, int level);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate void ReadPixels(int x, int y, int width, int height, uint format, uint type, byte[] pixels);
        [DllImport("opengl32.dll")] private static extern void glGetIntegerv(uint name, out int value);
    }
}
