using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

namespace DeadSignalNative
{
    internal static class ShooterCanvasClippingTests
    {
#if SHOOTER_CANVAS_CLIPPING_TEST_MAIN
        private static int Main()
        {
            try { CheckRecording(null); Benchmark(); return 0; }
            catch (Exception ex) { Console.Error.WriteLine(ex); return 1; }
        }
#endif

        internal static void CheckRecording(Action<ShooterGpuFrame, ShooterGpuFrame> comparePixels)
        {
            int draws = 0;
            var random = new Random(2792026);
            var previous = ShooterCanvas.Active;
            using (var target = new Bitmap(160, 120, PixelFormat.Format32bppPArgb))
            using (var texture = new Bitmap(16, 16, PixelFormat.Format32bppPArgb))
            using (var capture = new ShooterCanvas.Capture()) {
                for (int y = 0; y < 16; y++) for (int x = 0; x < 16; x++)
                    texture.SetPixel(x, y, Color.FromArgb(48 + x * 13, x * 16, y * 16, (x ^ y) * 16));
                capture.Register(target);
                try {
                    ShooterCanvas.Active = capture;
                    for (int pose = 0; pose < 96; pose++) {
                        capture.Reset();
                        var expected = new ShooterGpuFrame(160, 120);
                        var clips = new List<PointF[]>();
                        using (var canvas = ShooterCanvas.FromImage(target))
                        using (var matrix = Pose(pose % 6)) {
                            float[] m = matrix.Elements;
                            canvas.Transform = matrix;
                            bool linear = pose % 2 == 0;
                            canvas.InterpolationMode = linear ? InterpolationMode.Bilinear : InterpolationMode.NearestNeighbor;
                            if (pose % 4 != 0) {
                                var clip = new Rectangle(7, 11, pose % 4 == 3 ? 0 : 130, 86);
                                canvas.SetClip(clip); clips.Add(Transform(Corners(clip), m));
                            }
                            var saved = canvas.Save();
                            if (pose % 4 == 2) using (var path = new GraphicsPath()) {
                                PointF[] polygon = { new PointF(12, 31), new PointF(115, 8), new PointF(135, 93), new PointF(30, 109) };
                                path.AddPolygon(polygon); canvas.SetClip(path, CombineMode.Intersect);
                                clips.Add(Transform(polygon, m));
                            }
                            for (int i = 0; i < 24; i++) {
                                if (i == 12) {
                                    canvas.Restore(saved);
                                    if (pose % 4 == 2) clips.RemoveAt(clips.Count - 1);
                                }
                                float x = random.Next(-40, 170), y = random.Next(-30, 120);
                                float w = random.Next(1, 90), h = random.Next(1, 75);
                                var quad = new[] { new PointF(x, y), new PointF(x + w, y + .375f),
                                    new PointF(x + w * .73f, y + h), new PointF(x - w * .13f, y + h * .91f) };
                                if (i % 5 == 0) Array.Reverse(quad);
                                if (i % 11 == 0) quad[2] = quad[1];
                                float alpha = (i % 5) * .25f;
                                Rectangle source = new Rectangle(i % 4, i % 3, 9, 11);
                                canvas.DrawTextureQuad(texture, source, quad, alpha);
                                var affine = new[] { quad[0], quad[1], new PointF(quad[1].X + quad[3].X - quad[0].X,
                                    quad[1].Y + quad[3].Y - quad[0].Y), quad[3] };
                                clips.Add(Transform(quad, m));
                                LegacyAdd(expected, texture, Transform(affine, m), Corners(source),
                                    Repeat(Color.FromArgb((int)(alpha * 255), 255, 255, 255), 4), clips, false, linear);
                                clips.RemoveAt(clips.Count - 1);

                                var rect = new RectangleF(x, y, w, h);
                                var color = Color.FromArgb(93, 173, 51, 221);
                                using (var brush = new SolidBrush(color)) canvas.FillRectangle(brush, rect);
                                LegacyAdd(expected, null, Transform(Corners(rect), m), null, Repeat(color, 4), clips, false, false);
                                using (var gradient = new LinearGradientBrush(rect, Color.Red, Color.Blue, 0f)) {
                                    canvas.FillRectangle(gradient, rect);
                                    PointF[] sample = Corners(rect);
                                    using (var inverse = gradient.Transform) { inverse.Invert(); inverse.TransformPoints(sample); }
                                    var colors = new Color[4];
                                    for (int k = 0; k < 4; k++) colors[k] = Mix(Color.Red, Color.Blue,
                                        Math.Max(0, Math.Min(1, (sample[k].X - gradient.Rectangle.X) / gradient.Rectangle.Width)));
                                    LegacyAdd(expected, null, Transform(Corners(rect), m), null, colors, clips, false, false);
                                }
                                draws += 3;
                            }
                            Compare(expected, canvas.Commands);
                            if (comparePixels != null && pose < 12) comparePixels(expected, canvas.Commands);
                        }
                        expected.Clear();
                    }
                    CheckGrowth(target,capture);
                }
                finally { ShooterCanvas.Active = previous; }
            }
            Console.WriteLine("Canvas clipping PASS: " + draws + " draws, exact points/UVs/colors/order/metadata; 96 poses, reversed/degenerate quads, nested/empty clips, gradients and Save/Restore.");
        }

        private static void CheckGrowth(Bitmap target,ShooterCanvas.Capture capture)
        {
            capture.Reset();
            var expected=new ShooterGpuFrame(160,120);
            using(var canvas=ShooterCanvas.FromImage(target))
            using(var brush=new SolidBrush(Color.FromArgb(73,119,211,97))) {
                foreach(int count in new[]{3,48,4,32,3,64})using(var path=new GraphicsPath()) {
                    var clip=new PointF[count];
                    for(int i=0;i<count;i++) {
                        double angle=i*Math.PI*2/count;
                        clip[i]=new PointF(80+(float)Math.Cos(angle)*50,60+(float)Math.Sin(angle)*40);
                    }
                    path.AddPolygon(clip);canvas.SetClip(path,CombineMode.Replace);
                    var rectangle=new RectangleF(1,1,158,118);
                    canvas.FillRectangle(brush,rectangle);
                    LegacyAdd(expected,null,Corners(rectangle),null,Repeat(brush.Color,4),new List<PointF[]>{clip},false,false);
                }
                Compare(expected,canvas.Commands);
                Require(canvas.Commands.Commands[5].Points.Length>100,"Growth fixture did not exceed the initial clipping buffer.");
            }
            expected.Clear();
            Console.WriteLine("Canvas clipping buffer growth/reuse PASS: 3/48/4/32/3/64-edge clips, prior command arrays unchanged.");
        }

        private static Matrix Pose(int pose)
        {
            switch (pose) {
                case 1: return new Matrix(1, 0, 0, 1, 13.25f, -7.5f);
                case 2: return new Matrix(.5f, 0, 0, .75f, 80, 15);
                case 3: return new Matrix(-1, 0, 0, 1, 150, 0);
                case 4: return new Matrix(.8660254f, .5f, -.5f, .8660254f, 15, -9);
                case 5: return new Matrix(1, .125f, -.375f, 1, 9, -3);
                default: return new Matrix();
            }
        }

        private static void Compare(ShooterGpuFrame expected, ShooterGpuFrame actual)
        {
            Require(expected.Commands.Count == actual.Commands.Count, "Clipping changed command count.");
            for (int i = 0; i < expected.Commands.Count; i++) {
                var a = expected.Commands[i]; var b = actual.Commands[i];
                Require(ReferenceEquals(a.Image, b.Image) && a.SourceBounds == b.SourceBounds && a.Revision == b.Revision
                    && a.Scissor == b.Scissor && a.Linear == b.Linear && a.BlendMode == b.BlendMode
                    && a.Transform == b.Transform && a.TextureTransform == b.TextureTransform, "Clipping metadata differs: " + i);
                Require(a.Points.Length == b.Points.Length && a.Colors.Length == b.Colors.Length
                    && (a.UvPixels == null) == (b.UvPixels == null), "Clipping array lengths differ: " + i);
                for (int p = 0; p < a.Points.Length; p++) {
                    Require(a.Points[p] == b.Points[p], "Clipping point differs: " + i + "/" + p);
                    if (a.UvPixels != null) Require(a.UvPixels[p] == b.UvPixels[p], "Clipping UV differs: " + i + "/" + p);
                }
                for (int c = 0; c < a.Colors.Length; c++) Require(a.Colors[c] == b.Colors[c], "Clipping color differs: " + i + "/" + c);
            }
        }

        // Frozen allocation-heavy clipping path, independent of the production scratch buffers.
        private sealed class Vertex
        {
            internal PointF P, U; internal Color C;
            internal Vertex(PointF p, PointF u, Color c) { P = p; U = u; C = c; }
        }

        private static void LegacyAdd(ShooterGpuFrame frame, Bitmap image, PointF[] points, PointF[] uv,
            Color[] colors, List<PointF[]> clips, bool copy, bool linear)
        {
            if (clips.Count == 0) {
                int count = (points.Length - 2) * 3;
                var positions = new PointF[count]; var texels = uv == null ? null : new PointF[count];
                bool uniform = true;
                for (int i = 1; i < colors.Length; i++) if (colors[i] != colors[0]) { uniform = false; break; }
                var tint = uniform ? new[] { colors[0] } : new Color[count]; int cursor = 0;
                for (int i = 1; i < points.Length - 1; i++) for (int corner = 0; corner < 3; corner++) {
                    int source = corner == 0 ? 0 : corner == 1 ? i : i + 1;
                    positions[cursor] = points[source];
                    if (texels != null) texels[cursor] = uv[source];
                    if (!uniform) tint[cursor] = colors[source]; cursor++;
                }
                var direct = frame.AddTriangles(image, positions, texels, tint, new Rectangle(0, 0, frame.Width, frame.Height), 0, copy, linear);
                if (image != null && uv != null) direct.SourceBounds = TextureBounds(uv);
                return;
            }
            var vertices = new List<Vertex>(points.Length);
            for (int i = 0; i < points.Length; i++) vertices.Add(new Vertex(points[i], uv == null ? PointF.Empty : uv[i], colors[i]));
            foreach (var bounds in clips) {
                if (bounds.Length < 3) continue;
                double area = 0;
                for (int i = 0; i < bounds.Length; i++) { var a = bounds[i]; var b = bounds[(i + 1) % bounds.Length]; area += a.X * b.Y - b.X * a.Y; }
                float sign = area >= 0 ? 1 : -1;
                for (int e = 0; e < bounds.Length && vertices.Count > 0; e++) {
                    PointF a = bounds[e], b = bounds[(e + 1) % bounds.Length];
                    var output = new List<Vertex>(); Vertex prev = vertices[vertices.Count - 1];
                    float pd = sign * ((b.X - a.X) * (prev.P.Y - a.Y) - (b.Y - a.Y) * (prev.P.X - a.X));
                    foreach (Vertex next in vertices) {
                        float nd = sign * ((b.X - a.X) * (next.P.Y - a.Y) - (b.Y - a.Y) * (next.P.X - a.X));
                        if ((pd >= 0) != (nd >= 0)) { float t = pd / (pd - nd); output.Add(new Vertex(Mix(prev.P, next.P, t), Mix(prev.U, next.U, t), Mix(prev.C, next.C, t))); }
                        if (nd >= 0) output.Add(next); prev = next; pd = nd;
                    }
                    vertices = output;
                }
            }
            if (vertices.Count < 3) return;
            int n = (vertices.Count - 2) * 3;
            var p = new PointF[n]; var u = new PointF[n]; var c = new Color[n]; int at = 0;
            for (int i = 1; i < vertices.Count - 1; i++) foreach (Vertex v in new[] { vertices[0], vertices[i], vertices[i + 1] }) { p[at] = v.P; u[at] = v.U; c[at++] = v.C; }
            var command = frame.AddTriangles(image, p, u, c, new Rectangle(0, 0, frame.Width, frame.Height), 0, copy, linear);
            if (image != null && uv != null) command.SourceBounds = TextureBounds(uv);
        }

        private static PointF[] Transform(PointF[] points, float[] m)
        {
            var copy = new PointF[points.Length];
            for (int i = 0; i < points.Length; i++) copy[i] = new PointF(points[i].X * m[0] + points[i].Y * m[2] + m[4], points[i].X * m[1] + points[i].Y * m[3] + m[5]);
            return copy;
        }
        private static PointF[] Corners(RectangleF r) { return new[] { new PointF(r.Left, r.Top), new PointF(r.Right, r.Top), new PointF(r.Right, r.Bottom), new PointF(r.Left, r.Bottom) }; }
        private static Color[] Repeat(Color c, int n) { var result = new Color[n]; for (int i = 0; i < n; i++) result[i] = c; return result; }
        private static PointF Mix(PointF a, PointF b, float t) { return new PointF(a.X + (b.X - a.X) * t, a.Y + (b.Y - a.Y) * t); }
        private static Color Mix(Color a, Color b, float t) { return Color.FromArgb((int)(a.A + (b.A - a.A) * t), (int)(a.R + (b.R - a.R) * t), (int)(a.G + (b.G - a.G) * t), (int)(a.B + (b.B - a.B) * t)); }
        private static RectangleF TextureBounds(PointF[] uv)
        {
            float minX = uv[0].X, maxX = minX, minY = uv[0].Y, maxY = minY;
            foreach (var t in uv) { minX = Math.Min(minX, t.X); maxX = Math.Max(maxX, t.X); minY = Math.Min(minY, t.Y); maxY = Math.Max(maxY, t.Y); }
            return RectangleF.FromLTRB(minX, minY, maxX, maxY);
        }

        private static void Benchmark()
        {
            var counter = typeof(GC).GetMethod("GetAllocatedBytesForCurrentThread", Type.EmptyTypes);
            Func<long> allocated = counter == null ? null : (Func<long>)Delegate.CreateDelegate(typeof(Func<long>), counter);
            using (var target = new Bitmap(960, 540, PixelFormat.Format32bppPArgb))
            using (var texture = new Bitmap(16, 16, PixelFormat.Format32bppPArgb))
            using (var capture = new ShooterCanvas.Capture()) {
                var quads = new PointF[128][];
                for (int i = 0; i < quads.Length; i++) {
                    float x = i % 16 * 51, y = i / 16 * 53;
                    quads[i] = new[] { new PointF(x + .125f, y), new PointF(x + 81, y + 3), new PointF(x + 67, y + 69), new PointF(x - 5, y + 57) };
                }
                capture.Register(target); var previous = ShooterCanvas.Active;
                try {
                    ShooterCanvas.Active = capture;
                    foreach (bool nested in new[] { false, true }) {
                        var elapsed = new double[11]; var bytes = new long[11];
                        for (int run = 0; run < 14; run++) {
                            capture.Reset();
                            using (var canvas = ShooterCanvas.FromImage(target)) {
                                canvas.InterpolationMode = InterpolationMode.NearestNeighbor;
                                if (nested) canvas.SetClip(new Rectangle(90, 40, 680, 380));
                                long before = allocated == null ? 0 : allocated();
                                long start = Stopwatch.GetTimestamp();
                                for (int i = 0; i < 4096; i++) canvas.DrawTextureQuad(texture, new Rectangle(1, 2, 13, 11), quads[i % quads.Length], .73f);
                                long duration = Stopwatch.GetTimestamp() - start;
                                long used = allocated == null ? 0 : allocated() - before;
                                Require(canvas.Commands.Commands.Count > 0, "Benchmark recorded no geometry.");
                                if (run >= 3) { elapsed[run - 3] = duration * 1000.0 / Stopwatch.Frequency; bytes[run - 3] = used; }
                            }
                        }
                        Array.Sort(elapsed); Array.Sort(bytes);
                        Console.WriteLine("Canvas synthetic 4096 textured quads, " + (nested ? "nested clip" : "quad clip")
                            + ": median=" + elapsed[5].ToString("F3") + "ms; allocated=" + (allocated == null ? "unavailable" : bytes[5].ToString()) + " bytes (CPU recording only, not live-frame timing).");
                    }
                }
                finally { ShooterCanvas.Active = previous; }
            }
        }

        private static void Require(bool value, string message) { if (!value) throw new Exception(message); }
    }
}
