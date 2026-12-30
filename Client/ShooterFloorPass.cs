using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Runtime.Serialization;
using System.Windows.Forms;

namespace DeadSignalNative
{
    internal sealed partial class GameForm
    {
        // Parent: at the start of DrawPerspectiveFloor, if (CaptureShooterFloor(g, horizon)) return;
        // Parent: call InvalidateShooterFloorMap() after in-place texture/room/cache edits.
        // Replacing BuildRenderTextureCaches arrays is detected automatically.
        // Canvas.AddCustom must flush, retain a matrix snapshot, and preserve the view clip.
        // Backend invokes ReleaseCustom with its owning context current; no GameForm GL disposal hook.
        private ShooterFloorPass.Map shooterFloorMap;
        private long shooterFloorAtlasRevision;
        private bool shooterLegacyFloorSampling;

        private void InvalidateShooterFloorMap(bool atlasChanged = false)
        {
            shooterFloorMap = null;
            if (atlasChanged) unchecked { shooterFloorAtlasRevision++; }
        }

        private bool CaptureShooterFloor(ShooterCanvas canvas, int horizon)
        {
            if (canvas == null || !canvas.Recording || !running || paused || gameOver || IsExplorationSmp()) return false;
            if (assets == null || content == null || floorBufferWidth <= 0 || floorBufferHeight <= 0) return false;
            Bitmap atlas = assets["textureAtlas"];
            if (atlas == null || floorTextureDayCache == null || exteriorCellCache == null) return false;
            if (shooterFloorMap == null || !shooterFloorMap.Matches(content, atlas, floorTextureDayCache,
                floorTextureNightCache, ceilingTextureCache, floorAArgbCache, floorBArgbCache,
                ceilingAArgbCache, ceilingBArgbCache, bunkerAccentArgbCache, exteriorCellCache))
                shooterFloorMap = BuildShooterFloorMap(atlas);

            // Every legal in-map camera, lean, split view and current quality preset fits this domain.
            // Do not approximate the unbounded double-precision variant hash for an unsupported camera.
            double reach = RenderHeight * 0.52 + 1.0;
            if (!shooterFloorMap.Covers(renderCameraX, renderCameraY, reach)) return false;
            double fov = CurrentFov();
            bool detail = profile != null && !shooterLegacyFloorSampling
                && Profile.NormalizeTextureResolution(profile.TextureResolution) != "low";
            int sampleWidth = detail ? RenderWidth : floorBufferWidth;
            int sampleHeight = detail ? RenderHeight : floorBufferHeight;
            ShooterFloorPass.Parameters p = new ShooterFloorPass.Parameters {
                Map = shooterFloorMap, Width = RenderWidth, Height = RenderHeight,
                BufferWidth = sampleWidth, BufferHeight = sampleHeight, Horizon = horizon, Detail = detail,
                CameraX = renderCameraX, CameraY = renderCameraY,
                LeftX = Math.Cos(playerAngle - fov / 2.0), LeftY = Math.Sin(playerAngle - fov / 2.0),
                RightX = Math.Cos(playerAngle + fov / 2.0), RightY = Math.Sin(playerAngle + fov / 2.0),
                Ceiling = true, Night = DayNight() > 0.55,
                Sun = content.HasAuthoredDeathmatchSpawns?0.96:DaySun(), Bunker = IsBunkerMap(), Flicker = IsBunkerMap() ? BunkerFlicker() : 0.0,
                FirstFloorRow = ShooterFloorPass.RowBoundary(sampleHeight, RenderHeight, horizon + 1.0, true),
                CeilingRows = ShooterFloorPass.RowBoundary(sampleHeight, RenderHeight, horizon - 1.0, false)
            };
            canvas.AddCustom(p.Render, ShooterFloorPass.Release);
            return true;
        }

        private ShooterFloorPass.Map BuildShooterFloorMap(Bitmap atlas)
        {
            int padding = (int)Math.Ceiling(BaseRenderHeight * 0.52) + 8;
            ShooterFloorPass.Map map = new ShooterFloorPass.Map(content, atlas, padding,
                floorTextureDayCache, floorTextureNightCache, ceilingTextureCache,
                floorAArgbCache, floorBArgbCache, ceilingAArgbCache, ceilingBArgbCache,
                bunkerAccentArgbCache, exteriorCellCache);
            map.AtlasRevision = shooterFloorAtlasRevision;
            RoomDef fallback = RoomAtCell(-1, -1);
            map.FallbackPresent = fallback != null;
            if (fallback != null) {
                map.FallbackExterior = fallback.Exterior;
                map.FallbackFloorA = fallback.FloorA; map.FallbackFloorB = fallback.FloorB;
                map.FallbackCeilA = fallback.CeilA; map.FallbackCeilB = fallback.CeilB;
                map.FallbackAccent = BunkerRoomAccent(fallback);
            }
            // This is map preparation, not a per-frame pixel rasterizer. In particular, the outside
            // variant choices must use the CPU's double Sin/hash, never an approximate GLSL float hash.
            for (int y = -padding; y < content.MapH + padding; y++)
                for (int x = -padding; x < content.MapW + padding; x++) {
                    if (content.IsInside(x, y) || fallback == null) continue;
                    map.Outside[(y + padding) * map.OutsideWidth + x + padding] = ShooterFloorPass.PackIndices(
                        CachedFloorTexture(x, y, false), CachedFloorTexture(x, y, true),
                        CachedCeilingTexture(x, y), fallback.Exterior);
                }
            return map;
        }

        // Hidden, opt-in GL fixture. All readback and CPU reference rasterization stays here.
        internal static void RunShooterFloorSelfTest()
        {
            using (ShooterFloorFixture fixture = new ShooterFloorFixture())
            using (ShooterFloorTestSurface surface = new ShooterFloorTestSurface())
            {
                surface.Size = new Size(192, 108);
                IntPtr handle = surface.Handle;
                using (DeadSignalOpenGlContext context = new DeadSignalOpenGlContext(surface)) {
                    string error;
                    bool ok = context.RunWithCurrent(delegate(DeadSignalOpenGlFunctionLoader loader) {
                        using (ShooterGpuBackend gpu = new ShooterGpuBackend()) {
                            fixture.Check(loader, gpu, 2.15, 2.35, 0.27, 54, 0.0, 0.0, "bunker interior");
                            fixture.Check(loader, gpu, 6.125, 2.175, 2.16, 57, 25.0, 1.7, "exterior/day");
                            fixture.Check(loader, gpu, 0.05, 1.37, 3.32, 49, 110.0, 3.6, "outside fallback/night");
                            fixture.Check(loader, gpu, 2.31, 6.21, -0.63, 60, 70.0, 0.3, "accent ceiling");
                            fixture.Form.content.MapId = "colditz";
                            fixture.Check(loader, gpu, 1.13, 2.31, 0.73, 52, 10.0, 0.0, "non-bunker ceiling");
                            int[] warm = ShooterFloorPass.TestCounters(loader);
                            for (int i = 0; i < 4; i++)
                                fixture.Check(loader, gpu, 1.13, 2.31, 0.73, 52, 10.0, 0.0, "warm");
                            int[] after = ShooterFloorPass.TestCounters(loader);
                            RequireShooterFloor(warm[0] == after[0] && warm[1] == after[1], "Warm draws upload map/atlas.");
                            fixture.Check(loader, gpu, 6.21, 6.31, -1.17, 56, 120.0, 2.0, "changed camera/light");
                            after = ShooterFloorPass.TestCounters(loader);
                            RequireShooterFloor(warm[0] == after[0] && warm[1] == after[1], "Camera/light changes upload map/atlas.");
                            fixture.Form.content.Rooms[0].FloorA = Color.FromArgb(77, 153, 221);
                            fixture.Form.BuildRenderTextureCaches();
                            fixture.Check(loader, gpu, 0.05, 1.37, 3.32, 49, 110.0, 3.6, "map revision");
                            after = ShooterFloorPass.TestCounters(loader);
                            RequireShooterFloor(after[0] == warm[0] + 1 && after[1] == warm[1], "Map revision upload ownership.");
                            fixture.CheckTransforms(loader, gpu);
                            foreach (int viewWidth in new[] { 960, 480 })
                                using (ShooterFloorFixture full = new ShooterFloorFixture(viewWidth, 540)) {
                                    int[] widths = { 128, 192, 240, 320 }, heights = { 72, 108, 135, 180 };
                                    for (int i = 0; i < widths.Length; i++) {
                                        full.TestBufferWidth = widths[i]; full.TestBufferHeight = heights[i];
                                        full.Check(loader, gpu, 1.17, 2.31, 0.73, 271, 35.0, 1.13,
                                            "full viewport " + viewWidth + " / floor " + widths[i]);
                                    }
                                }
                            fixture.Form.paused = true;
                            RequireShooterFloor(!fixture.Capture(54).Commands.Exists(c => c.CustomTransformed != null),
                                "Paused path captured a GPU floor.");
                            fixture.Form.paused = false;
                            fixture.Form.explorationSmpActive = true;
                            RequireShooterFloor(!fixture.Capture(54).Commands.Exists(c => c.CustomTransformed != null),
                                "SMP path captured a GPU floor.");
                            string glError = loader.DrainErrors("Shooter floor parity");
                            RequireShooterFloor(string.IsNullOrEmpty(glError), glError);
                        }
                        RequireShooterFloor(ShooterFloorPass.TestCounters(loader)[3] == 0, "Context release retained floor state.");
                        ShooterFloorPass.Release(loader);
                    }, out error);
                    RequireShooterFloor(ok, "Hidden GL floor parity failed: " + error);
                    Console.WriteLine("Shooter floor GPU/CPU parity PASS; warm uploads=0, split/transform/order, map/light revisions, context cleanup. "
                        + context.Status.Renderer + " / " + context.Status.Version);
                }
            }
        }

        private static void RequireShooterFloor(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException("Shooter floor: " + message);
        }

        private sealed class ShooterFloorTestSurface : Control
        {
            protected override CreateParams CreateParams
            {
                get { CreateParams p = base.CreateParams; p.ClassStyle |= 0x20; return p; }
            }
        }

        private sealed class ShooterFloorFixture : IDisposable
        {
            internal readonly GameForm Form;
            private readonly Bitmap target, reference;
            internal int TestBufferWidth = 48, TestBufferHeight = 27;
            private readonly List<ShooterGpuFrame> testFrames = new List<ShooterGpuFrame>();

            internal ShooterFloorFixture(int width = 192, int height = 108)
            {
                target = new Bitmap(width, height, PixelFormat.Format32bppPArgb);
                reference = new Bitmap(width, height, PixelFormat.Format32bppPArgb);
                Form = (GameForm)FormatterServices.GetUninitializedObject(typeof(GameForm));
                GC.SuppressFinalize(Form);
                typeof(GameForm).GetField("performance", BindingFlags.Instance | BindingFlags.NonPublic)
                    .SetValue(Form, new PerformanceProfiler("ShooterFloorSelfTest"));
                Form.content = new NativeContent { MapId = "bunker", MapW = 8, MapH = 8 };
                for (int i = 0; i < 4; i++) Form.content.Rooms.Add(new RoomDef {
                    Id = i == 0 ? "core" : i == 2 ? "lab" : "courtyard",
                    X = (i % 2) * 4, Y = (i / 2) * 4, W = 4, H = 4, Exterior = (i % 2) != 0,
                    FloorTex = i * 3, FloorNightTex = i * 3 + 2, WallTex = i == 2 ? -1 : i + 7,
                    FloorA = Color.FromArgb(97 + i * 15, 85, 71), FloorB = Color.FromArgb(37, 59 + i * 12, 89),
                    CeilA = Color.FromArgb(107, 113, 121 + i * 8), CeilB = Color.FromArgb(41, 67, 79)
                });
                Form.assets = new NativeAssets();
                Bitmap atlas = new Bitmap(40, 120, PixelFormat.Format32bppArgb);
                for (int y = 0; y < atlas.Height; y++) for (int x = 0; x < atlas.Width; x++)
                    atlas.SetPixel(x, y, (x + y) % 7 == 0 ? Color.Transparent :
                        Color.FromArgb((x + y) % 11 == 0 ? 128 : 255,
                            (x * 17 + y * 3) % 256, (x * 7 + y * 11) % 256, (x * 13 + y * 5) % 256));
                Form.assets.SetImage("textureAtlas", atlas);
                Form.activeRenderWidth = width; Form.activeRenderHeight = height;
                Form.running = true;
                Form.BuildRenderTextureCaches();
                Form.ConfigurePerformanceViewportFloorBuffers(48, 27);
            }

            internal ShooterGpuFrame Capture(int horizon)
            {
                ShooterCanvas.Capture previous = ShooterCanvas.Active;
                using (ShooterCanvas.Capture capture = new ShooterCanvas.Capture()) {
                    capture.Register(target); ShooterCanvas.Active = capture;
                    try {
                        using (ShooterCanvas canvas = ShooterCanvas.FromImage(target)) {
                            canvas.Clear(Color.Transparent);
                            Form.CaptureShooterFloor(canvas, horizon);
                            ShooterGpuFrame result = new ShooterGpuFrame(target.Width, target.Height);
                            result.Append(canvas.Commands, null, new Rectangle(0, 0, target.Width, target.Height));
                            testFrames.Add(result);
                            return result;
                        }
                    } finally { ShooterCanvas.Active = previous; }
                }
            }

            private int[] Reference(int horizon, Matrix transform = null)
            {
                Form.ConfigurePerformanceViewportFloorBuffers(TestBufferWidth, TestBufferHeight);
                Form.floorFrameReady = false;
                using (Graphics g = Graphics.FromImage(reference)) {
                    g.Clear(Color.Transparent); g.PixelOffsetMode = PixelOffsetMode.Half;
                    g.InterpolationMode = InterpolationMode.NearestNeighbor;
                    if (transform != null) g.Transform = transform;
                    Form.DrawPerspectiveFloor(g, horizon);
                }
                return ReadBitmap(reference);
            }

            internal void Check(DeadSignalOpenGlFunctionLoader loader, ShooterGpuBackend gpu,
                double x, double y, double angle, int horizon, double time, double flicker, string label)
            {
                Form.playerX = Form.renderCameraX = x; Form.playerY = Form.renderCameraY = y;
                Form.playerAngle = angle; Form.dayTime = time; Form.combatTime = flicker; Form.adsAmount = 0.23;
                int[] expected = Reference(horizon);
                ShooterGpuFrame frame = Capture(horizon);
                RequireShooterFloor(frame.Commands.Exists(c => c.CustomTransformed != null), label + ": missing custom command.");
                gpu.Compose(loader, frame);
                Compare(ReadGpu(loader, gpu), expected, label);
            }

            internal void CheckTransforms(DeadSignalOpenGlFunctionLoader loader, ShooterGpuBackend gpu)
            {
                int horizon = 54;
                Form.playerX = Form.renderCameraX = 1.37; Form.playerY = Form.renderCameraY = 2.21;
                Form.playerAngle = 0.47;
                int[] left = Reference(horizon);
                ShooterGpuFrame p1 = Capture(horizon);
                Form.playerX = Form.renderCameraX = 6.17; Form.playerY = Form.renderCameraY = 5.31;
                Form.playerAngle = -1.27;
                int[] right = Reference(horizon);
                ShooterGpuFrame p2 = Capture(horizon);
                ShooterGpuFrame frame = new ShooterGpuFrame(384, 108);
                using (Matrix identity = new Matrix()) frame.Append(p1, identity, new Rectangle(0, 0, 192, 108));
                using (Matrix translate = new Matrix(1, 0, 0, 1, 192, 0))
                    frame.Append(p2, translate, new Rectangle(192, 0, 192, 108));
                int[] expected = new int[384 * 108];
                for (int y = 0; y < 108; y++) {
                    Array.Copy(left, y * 192, expected, y * 384, 192);
                    Array.Copy(right, y * 192, expected, y * 384 + 192, 192);
                }
                gpu.Compose(loader, frame); Compare(ReadGpu(loader, gpu), expected, "split Append");

                // An integer translation exercises inverse placement and exact effective scissor.
                frame = new ShooterGpuFrame(192, 108);
                using (Matrix transform = new Matrix(1, 0, 0, 1, 7, -3))
                    frame.Append(p1, transform, new Rectangle(15, 4, 160, 96));
                expected = new int[192 * 108];
                for (int y = 4; y < 100; y++) for (int x = 15; x < 175; x++)
                    expected[y * 192 + x] = left[(y + 3) * 192 + x - 7];
                frame.AddClear(Color.Magenta, new Rectangle(20, 20, 3, 3));
                for (int y = 20; y < 23; y++) for (int x = 20; x < 23; x++)
                    expected[y * 192 + x] = Color.Magenta.ToArgb();
                gpu.Compose(loader, frame); Compare(ReadGpu(loader, gpu), expected, "transform/scissor/order");
                Form.playerX = Form.renderCameraX = 1.37; Form.playerY = Form.renderCameraY = 2.21;
                Form.playerAngle = 0.47;
                using (Matrix rotated = new Matrix()) {
                    rotated.RotateAt(4.0f, new PointF(96, 54));
                    rotated.Translate(2.0f, -1.0f, MatrixOrder.Append);
                    frame.Clear();
                    frame.Append(p1, rotated, new Rectangle(0, 0, 192, 108));
                    expected = Reference(horizon, rotated);
                    gpu.Compose(loader, frame);
                    Compare(ReadGpu(loader, gpu), expected, "camera roll/lean", rotated);
                }
            }

            private static int[] ReadBitmap(Bitmap image)
            {
                BitmapData data = image.LockBits(new Rectangle(0, 0, image.Width, image.Height),
                    ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
                try {
                    int[] result = new int[image.Width * image.Height];
                    for (int y = 0; y < image.Height; y++)
                        Marshal.Copy(IntPtr.Add(data.Scan0, y * data.Stride), result, y * image.Width, image.Width);
                    return result;
                } finally { image.UnlockBits(data); }
            }

            private static int[] ReadGpu(DeadSignalOpenGlFunctionLoader loader, ShooterGpuBackend gpu)
            {
                TestGen gen = loader.GetDelegate<TestGen>("glGenFramebuffers");
                TestBind bind = loader.GetDelegate<TestBind>("glBindFramebuffer");
                TestAttach attach = loader.GetDelegate<TestAttach>("glFramebufferTexture2D");
                TestDelete delete = loader.GetDelegate<TestDelete>("glDeleteFramebuffers");
                TestRead read = loader.GetDelegate<TestRead>("glReadPixels");
                int old; TestGetInteger(0x8CA6, out old);
                int framebuffer; gen(1, out framebuffer);
                try {
                    bind(0x8D40, framebuffer); attach(0x8D40, 0x8CE0, 0x0DE1, gpu.ColorTextureId, 0);
                    int[] raw = new int[gpu.Width * gpu.Height], top = new int[raw.Length];
                    read(0, 0, gpu.Width, gpu.Height, 0x80E1, 0x1401, raw);
                    for (int y = 0; y < gpu.Height; y++)
                        Array.Copy(raw, (gpu.Height - 1 - y) * gpu.Width, top, y * gpu.Width, gpu.Width);
                    return top;
                } finally { bind(0x8D40, old); delete(1, ref framebuffer); }
            }

            private static void Compare(int[] actual, int[] expected, string label, Matrix affine = null)
            {
                RequireShooterFloor(actual.Length == expected.Length, label + " size.");
                int bad = 0, worst = 0, first = -1;
                float[] inverse = null;
                if (affine != null) using (Matrix matrix = affine.Clone()) {
                    matrix.Invert(); inverse = matrix.Elements;
                }
                for (int i = 0; i < actual.Length; i++) {
                    int delta = 0;
                    for (int shift = 0; shift < 32; shift += 8)
                        delta = Math.Max(delta, Math.Abs(((actual[i] >> shift) & 255) - ((expected[i] >> shift) & 255)));
                    worst = Math.Max(worst, delta);
                    if (delta > 1) {
                        // GL/GDI coverage differs only on a transformed image's outermost pixel.
                        if (inverse != null) {
                            double x = i % 192 + 0.5, y = i / 192 + 0.5;
                            double sx = x * inverse[0] + y * inverse[2] + inverse[4];
                            double sy = x * inverse[1] + y * inverse[3] + inverse[5];
                            if (Math.Min(Math.Min(Math.Abs(sx), Math.Abs(sx - 192)),
                                Math.Min(Math.Abs(sy), Math.Abs(sy - 108))) < 1.0) continue;
                            // GDI's affine fixed-point sampler can select the other nearest texel
                            // within 0.002 source pixels of an exact sample boundary.
                            double tx = sx * 0.25, ty = sy * 0.25;
                            if (Math.Min(Math.Abs(tx - Math.Round(tx)), Math.Abs(ty - Math.Round(ty))) < 0.002) continue;
                        }
                        bad++; if (first < 0) first = i;
                    }
                }
                RequireShooterFloor(bad == 0, label + ": " + bad + " mismatched pixels; worst=" + worst
                    + " first=" + first + (first < 0 ? "" : " actual=" + actual[first].ToString("X8") + " CPU=" + expected[first].ToString("X8")));
            }

            public void Dispose()
            {
                foreach (ShooterGpuFrame frame in testFrames) frame.Clear();
                Form.DisposePerformanceViewportCaches(); Form.assets.Dispose();
                Form.performance.Dispose(); target.Dispose(); reference.Dispose();
            }

            [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate void TestGen(int count, out int id);
            [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate void TestBind(uint target, int id);
            [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate void TestAttach(uint target, uint attachment, uint textureTarget, int texture, int level);
            [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate void TestDelete(int count, ref int id);
            [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate void TestRead(int x, int y, int w, int h, uint format, uint type, int[] data);
            [DllImport("opengl32.dll", EntryPoint = "glGetIntegerv")] private static extern void TestGetInteger(uint name, out int value);
        }
    }

    internal static class ShooterFloorPass
    {
        internal sealed class Map
        {
            internal readonly NativeContent Content;
            internal readonly Bitmap Atlas;
            internal long AtlasRevision;
            internal readonly int Width, Height, Padding, OutsideWidth, OutsideHeight;
            internal readonly int[] Cells, Outside;
            private readonly int[][] sources;
            private readonly bool[] exterior;
            internal bool FallbackPresent, FallbackExterior;
            internal Color FallbackFloorA, FallbackFloorB, FallbackCeilA, FallbackCeilB, FallbackAccent;

            internal Map(NativeContent content, Bitmap atlas, int padding, int[] day, int[] night,
                int[] ceiling, int[] floorA, int[] floorB, int[] ceilA, int[] ceilB, int[] accent, bool[] outside)
            {
                Content = content; Atlas = atlas; Width = content.MapW; Height = content.MapH; Padding = padding;
                sources = new[] { day, night, ceiling, floorA, floorB, ceilA, ceilB, accent };
                exterior = outside;
                int count = checked(Width * Height);
                if (Width <= 0 || Height <= 0 || outside.Length != count) throw new ArgumentException("Invalid floor map.");
                foreach (int[] array in sources)
                    if (array == null || array.Length != count) throw new ArgumentException("Incomplete floor lookup.");
                Cells = new int[checked(count * 6)];
                for (int i = 0; i < count; i++) {
                    Cells[i] = PackIndices(day[i], night[i], ceiling[i], outside[i]);
                    Cells[count + i] = floorA[i]; Cells[count * 2 + i] = floorB[i];
                    Cells[count * 3 + i] = ceilA[i]; Cells[count * 4 + i] = ceilB[i];
                    Cells[count * 5 + i] = accent[i];
                }
                OutsideWidth = checked(Width + padding * 2); OutsideHeight = checked(Height + padding * 2);
                Outside = new int[checked(OutsideWidth * OutsideHeight)];
            }

            internal bool Matches(NativeContent content, Bitmap atlas, int[] day, int[] night, int[] ceiling,
                int[] floorA, int[] floorB, int[] ceilA, int[] ceilB, int[] accent, bool[] outside)
            {
                return ReferenceEquals(Content, content) && Width == content.MapW && Height == content.MapH
                    && ReferenceEquals(Atlas, atlas) && ReferenceEquals(exterior, outside)
                    && ReferenceEquals(sources[0], day) && ReferenceEquals(sources[1], night)
                    && ReferenceEquals(sources[2], ceiling) && ReferenceEquals(sources[3], floorA)
                    && ReferenceEquals(sources[4], floorB) && ReferenceEquals(sources[5], ceilA)
                    && ReferenceEquals(sources[6], ceilB) && ReferenceEquals(sources[7], accent);
            }

            internal bool Covers(double x, double y, double reach)
            {
                return x - reach >= -Padding && y - reach >= -Padding
                    && x + reach < Width + Padding && y + reach < Height + Padding;
            }
        }

        // Binary-search the exact CPU double comparison at a horizon edge. This is two scalar
        // boundaries (not row/pixel rasterization); all projection and shading runs in the shader.
        internal static int RowBoundary(int rows, int height, double threshold, bool strict)
        {
            int low = 0, high = rows;
            while (low < high) {
                int mid = low + (high - low) / 2;
                double y = (mid + 0.5) / rows * height;
                if (strict ? y > threshold : y >= threshold) high = mid;
                else low = mid + 1;
            }
            return low;
        }

        internal static int PackIndices(int day, int night, int ceiling, bool exterior)
        {
            int d = Math.Max(0, Math.Min(47, day)) + 1;
            int n = Math.Max(0, Math.Min(47, night)) + 1;
            int c = ceiling < 0 ? 0 : Math.Min(47, ceiling) + 1;
            return unchecked((exterior ? (int)0xff000000 : 0) | (d << 16) | (n << 8) | c);
        }

        internal sealed class Parameters
        {
            internal Map Map;
            internal int Width, Height, BufferWidth, BufferHeight, Horizon, FirstFloorRow, CeilingRows;
            internal double CameraX, CameraY, LeftX, LeftY, RightX, RightY, Sun, Flicker;
            internal bool Ceiling, Night, Bunker, Detail;
            internal void Render(DeadSignalOpenGlFunctionLoader loader, int width, int height, Matrix transform, Rectangle clip)
            {
                State state;
                if (!states.TryGetValue(loader, out state)) {
                    state = new State(loader);
                    states.Add(loader, state);
                }
                state.Render(this, width, height, transform, clip);
            }
        }

        // Context-affine, owned by the backend's deduplicated ReleaseCustom hook.
        private static readonly Dictionary<DeadSignalOpenGlFunctionLoader, State> states =
            new Dictionary<DeadSignalOpenGlFunctionLoader, State>();
        internal static void Release(DeadSignalOpenGlFunctionLoader loader)
        {
            State state;
            if (!states.TryGetValue(loader, out state)) return;
            states.Remove(loader);
            state.Dispose();
        }

        internal static int[] TestCounters(DeadSignalOpenGlFunctionLoader loader)
        {
            State state;
            return states.TryGetValue(loader, out state)
                ? new[] { state.MapUploads, state.AtlasUploads, state.Draws, 1 } : new int[4];
        }

        internal static int[] DetailTestCounters(DeadSignalOpenGlFunctionLoader loader)
        {
            State state;
            return states.TryGetValue(loader, out state)
                ? new[] { state.DetailDraws, state.TargetAllocations } : new int[2];
        }

        private sealed class State : IDisposable
        {
            private const uint Texture = 0x0DE1, Fbo = 0x8D40, Buffer = 0x8892;
            private readonly DeadSignalOpenGlFunctionLoader loader;
            private readonly Gen genTextures, genFramebuffers, genBuffers;
            private readonly Delete deleteTextures, deleteFramebuffers, deleteBuffers;
            private readonly Bind bindTexture, bindFramebuffer, bindBuffer;
            private readonly TexImage texImage;
            private readonly TexParameter texParameter;
            private readonly Attach attach;
            private readonly CheckFbo checkFbo;
            private readonly BufferData bufferData;
            private readonly Attribute enableAttribute, disableAttribute;
            private readonly AttributePointer attributePointer;
            private readonly Draw draw;
            private readonly Capability activeTexture, useProgram;
            private readonly GetUniform getUniform;
            private readonly Uniform1 uniform1;
            private readonly Uniform2 uniform2;
            private readonly Uniform4 uniform4;
            private DeadSignalOpenGlShaderProgram floorProgram, compositeProgram, detailProgram;
            private readonly Dictionary<string, int> uniforms = new Dictionary<string, int>();
            private readonly Dictionary<string, int> detailUniforms = new Dictionary<string, int>();
            private DeadSignalOpenGlShaderProgram activeFloorProgram;
            private int atlasTexture, cellTexture, outsideTexture, floorTexture, framebuffer, vertexBuffer;
            private int bufferWidth, bufferHeight;
            private Map map;
            private Bitmap atlas;
            private long atlasRevision;
            internal int MapUploads, AtlasUploads, Draws;
            internal int DetailDraws, TargetAllocations;

            internal State(DeadSignalOpenGlFunctionLoader api)
            {
                loader = api;
                genTextures = api.GetDelegate<Gen>("glGenTextures");
                genFramebuffers = api.GetDelegate<Gen>("glGenFramebuffers");
                genBuffers = api.GetDelegate<Gen>("glGenBuffers");
                deleteTextures = api.GetDelegate<Delete>("glDeleteTextures");
                deleteFramebuffers = api.GetDelegate<Delete>("glDeleteFramebuffers");
                deleteBuffers = api.GetDelegate<Delete>("glDeleteBuffers");
                bindTexture = api.GetDelegate<Bind>("glBindTexture");
                bindFramebuffer = api.GetDelegate<Bind>("glBindFramebuffer");
                bindBuffer = api.GetDelegate<Bind>("glBindBuffer");
                texImage = api.GetDelegate<TexImage>("glTexImage2D");
                texParameter = api.GetDelegate<TexParameter>("glTexParameteri");
                attach = api.GetDelegate<Attach>("glFramebufferTexture2D");
                checkFbo = api.GetDelegate<CheckFbo>("glCheckFramebufferStatus");
                bufferData = api.GetDelegate<BufferData>("glBufferData");
                enableAttribute = api.GetDelegate<Attribute>("glEnableVertexAttribArray");
                disableAttribute = api.GetDelegate<Attribute>("glDisableVertexAttribArray");
                attributePointer = api.GetDelegate<AttributePointer>("glVertexAttribPointer");
                draw = api.GetDelegate<Draw>("glDrawArrays");
                activeTexture = api.GetDelegate<Capability>("glActiveTexture");
                useProgram = api.GetDelegate<Capability>("glUseProgram");
                getUniform = api.GetDelegate<GetUniform>("glGetUniformLocation");
                uniform1 = api.GetDelegate<Uniform1>("glUniform1i");
                uniform2 = api.GetDelegate<Uniform2>("glUniform2f");
                uniform4 = api.GetDelegate<Uniform4>("glUniform4f");
            }

            internal void Render(Parameters p, int width, int height, Matrix transform, Rectangle clip)
            {
                int oldFramebuffer, oldProgram, oldBuffer, oldUnpack;
                glGetIntegerv(0x8CA6, out oldFramebuffer); glGetIntegerv(0x8B8D, out oldProgram);
                glGetIntegerv(0x8894, out oldBuffer); glGetIntegerv(0x88EF, out oldUnpack);
                glPushAttrib(0x000fffff); glPushClientAttrib(0x00000003);
                try {
                    activeTexture(0x84C0); bindBuffer(0x88EC, 0);
                    glPixelStorei(0x0CF5, 4); glPixelStorei(0x0CF2, 0); glPixelStorei(0x0CF3, 0); glPixelStorei(0x0CF4, 0);
                    EnsurePrograms(p.Detail);
                    EnsureMap(p.Map);
                    if (p.Detail) {
                        activeFloorProgram = detailProgram;
                        bindFramebuffer(Fbo, oldFramebuffer);
                        DeadSignalWglNative.glViewport(0, 0, width, height);
                        glEnable(0x0C11); glScissor(clip.X, height - clip.Bottom, clip.Width, clip.Height);
                    } else {
                        activeFloorProgram = floorProgram;
                        EnsureTarget(p.BufferWidth, p.BufferHeight);
                        bindFramebuffer(Fbo, framebuffer);
                        DeadSignalWglNative.glViewport(0, 0, bufferWidth, bufferHeight);
                        glDisable(0x0C11);
                    }
                    glDisable(0x0BE2); glDisable(0x0B71); glDisable(0x0B44);
                    glDisable(0x0BD0); glDisable(0x0BC0);
                    glColorMask(1, 1, 1, 1);
                    activeFloorProgram.Use();
                    BindSampler(0, atlasTexture); BindSampler(1, cellTexture); BindSampler(2, outsideTexture);
                    uniform1(U("uCells"), 1); uniform1(U("uOutside"), 2);
                    uniform2(U("uViewport"), p.Detail ? width : bufferWidth, p.Detail ? height : bufferHeight);
                    uniform4(U("uProjection"), p.Width, p.Height, p.BufferWidth, p.BufferHeight);
                    uniform4(U("uCamera"), (float)p.CameraX, (float)p.CameraY, (float)p.LeftX, (float)p.LeftY);
                    if (!p.Detail) uniform4(U("uCameraLow"), Low(p.CameraX), Low(p.CameraY), Low(p.LeftX), Low(p.LeftY));
                    uniform2(U("uSpan"), (float)(p.RightX - p.LeftX), (float)(p.RightY - p.LeftY));
                    if (!p.Detail) uniform2(U("uSpanLow"), Low(p.RightX - p.LeftX), Low(p.RightY - p.LeftY));
                    uniform2(U("uNumerator"), (float)(p.Height * 0.52), Low(p.Height * 0.52));
                    uniform4(U("uTileScale"), (float)0.72, Low(0.72), (float)0.68, Low(0.68));
                    uniform4(U("uLight"), (float)p.Sun, (float)p.Flicker, p.Bunker ? 1 : 0, p.Night ? 1 : 0);
                    uniform2(U("uPlane"), p.Horizon, p.Ceiling ? 1 : 0);
                    uniform2(U("uRows"), p.FirstFloorRow, p.CeilingRows);
                    uniform2(U("uMapSize"), map.Width, map.Height);
                    uniform4(U("uOutsideSize"), map.OutsideWidth, map.OutsideHeight, map.Padding, map.FallbackPresent ? 1 : 0);
                    uniform2(U("uAtlasSize"), atlas.Width, atlas.Height);
                    SetColor("uFloorA", map.FallbackFloorA); SetColor("uFloorB", map.FallbackFloorB);
                    SetColor("uCeilA", map.FallbackCeilA); SetColor("uCeilB", map.FallbackCeilB);
                    SetColor("uAccent", map.FallbackAccent);
                    if (p.Detail) {
                        // One native-resolution pass; no extra render target, scale pass or readback.
                        Quad(activeFloorProgram, p.Width, p.Height, transform);
                        DetailDraws++; Draws++;
                        return;
                    }
                    Quad(floorProgram, bufferWidth, bufferHeight, null);
                    bindFramebuffer(Fbo, oldFramebuffer);
                    DeadSignalWglNative.glViewport(0, 0, width, height);
                    glEnable(0x0C11); glScissor(clip.X, height - clip.Bottom, clip.Width, clip.Height);
                    glEnable(0x0BE2); glBlendFunc(1, 0x0303);
                    compositeProgram.Use();
                    BindSampler(0, floorTexture);
                    uniform2(getUniform(compositeProgram.Id, "uViewport"), width, height);
                    uniform2(getUniform(compositeProgram.Id, "uBuffer"), bufferWidth, bufferHeight);
                    double inverseX = bufferWidth / (double)p.Width;
                    double fixedInverseX = Math.Round(inverseX * 65536.0) / 65536.0;
                    uniform2(getUniform(compositeProgram.Id, "uNearestBias"),
                        fixedInverseX < inverseX ? -0.0001f : 0.0001f, 0.0001f);
                    Quad(compositeProgram, p.Width, p.Height, transform);
                    Draws++;
                }
                finally {
                    bindFramebuffer(Fbo, oldFramebuffer);
                    useProgram((uint)oldProgram); bindBuffer(Buffer, oldBuffer);
                    glPopClientAttrib(); bindBuffer(0x88EC, oldUnpack); glPopAttrib();
                }
            }

            private int U(string name)
            {
                int location;
                Dictionary<string, int> locations = activeFloorProgram == detailProgram ? detailUniforms : uniforms;
                if (!locations.TryGetValue(name, out location)) {
                    location = getUniform(activeFloorProgram.Id, name);
                    if (location < 0) throw new InvalidOperationException("Missing floor uniform " + name);
                    locations.Add(name, location);
                }
                return location;
            }

            private static float Low(double value) { return (float)(value - (double)(float)value); }
            private void SetColor(string name, Color c) { uniform4(U(name), c.R, c.G, c.B, c.A); }
            private void BindSampler(int unit, int texture) { activeTexture((uint)(0x84C0 + unit)); bindTexture(Texture, texture); }

            private void EnsurePrograms(bool detail)
            {
                try {
                    if (vertexBuffer == 0) {
                        genTextures(1, out atlasTexture); genTextures(1, out cellTexture);
                        genTextures(1, out outsideTexture); genTextures(1, out floorTexture);
                        genFramebuffers(1, out framebuffer); genBuffers(1, out vertexBuffer);
                    }
                    if (detail) {
                        if (detailProgram == null) detailProgram = new DeadSignalOpenGlShaderProgram(loader, VertexShader,
                            "#version 120\n#define DETAIL_FLOOR\n" + FloorShader.Substring("#version 120".Length));
                    } else if (floorProgram == null) {
                        floorProgram = new DeadSignalOpenGlShaderProgram(loader, VertexShader, FloorShader);
                        compositeProgram = new DeadSignalOpenGlShaderProgram(loader, VertexShader, CompositeShader);
                    }
                }
                catch { Dispose(); throw; }
            }

            private void EnsureMap(Map next)
            {
                if (!ReferenceEquals(atlas, next.Atlas) || atlasRevision != next.AtlasRevision) {
                    using (Bitmap clone = new Bitmap(next.Atlas.Width, next.Atlas.Height, PixelFormat.Format32bppArgb)) {
                        // Identical straight-ARGB conversion to NativeAssets.CacheTextureAtlas.
                        using (Graphics g = Graphics.FromImage(clone)) {
                            g.InterpolationMode = InterpolationMode.NearestNeighbor;
                            g.DrawImageUnscaled(next.Atlas, 0, 0);
                        }
                        BitmapData data = clone.LockBits(new Rectangle(0, 0, clone.Width, clone.Height),
                            ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
                        try {
                            int[] pixels = new int[checked(clone.Width * clone.Height)];
                            for (int y = 0; y < clone.Height; y++)
                                Marshal.Copy(IntPtr.Add(data.Scan0, y * data.Stride), pixels, y * clone.Width, clone.Width);
                            Upload(atlasTexture, clone.Width, clone.Height, pixels);
                        } finally { clone.UnlockBits(data); }
                    }
                    atlas = next.Atlas; atlasRevision = next.AtlasRevision; AtlasUploads++;
                }
                if (ReferenceEquals(map, next)) return;
                Upload(cellTexture, next.Width, checked(next.Height * 6), next.Cells);
                Upload(outsideTexture, next.OutsideWidth, next.OutsideHeight, next.Outside);
                map = next; MapUploads++;
            }

            private void Upload(int texture, int width, int height, int[] pixels)
            {
                int max; glGetIntegerv(0x0D33, out max);
                if (width > max || height > max) throw new InvalidOperationException("Floor lookup exceeds GL_MAX_TEXTURE_SIZE.");
                activeTexture(0x84C0); bindTexture(Texture, texture); TextureParameters();
                GCHandle pin = default(GCHandle);
                try {
                    if (pixels != null) pin = GCHandle.Alloc(pixels, GCHandleType.Pinned);
                    texImage(Texture, 0, 0x8058, width, height, 0, 0x80E1, 0x1401,
                        pixels == null ? IntPtr.Zero : pin.AddrOfPinnedObject());
                } finally { if (pin.IsAllocated) pin.Free(); }
            }

            private void TextureParameters()
            {
                texParameter(Texture, 0x2801, 0x2600); texParameter(Texture, 0x2800, 0x2600);
                texParameter(Texture, 0x2802, 0x812F); texParameter(Texture, 0x2803, 0x812F);
            }

            private void EnsureTarget(int width, int height)
            {
                if (width == bufferWidth && height == bufferHeight) return;
                Upload(floorTexture, width, height, null);
                bindFramebuffer(Fbo, framebuffer);
                attach(Fbo, 0x8CE0, Texture, floorTexture, 0);
                glDrawBuffer(0x8CE0); glReadBuffer(0x8CE0);
                if (checkFbo(Fbo) != 0x8CD5) throw new InvalidOperationException("Floor framebuffer incomplete.");
                bufferWidth = width; bufferHeight = height;
                TargetAllocations++;
            }

            private void Quad(DeadSignalOpenGlShaderProgram program, int width, int height, Matrix transform)
            {
                PointF[] p = { new PointF(0, 0), new PointF(width, 0), new PointF(width, height),
                    new PointF(0, 0), new PointF(width, height), new PointF(0, height) };
                if (transform != null) transform.TransformPoints(p);
                float[] uv = { 0, 0, 1, 0, 1, 1, 0, 0, 1, 1, 0, 1 };
                float[] v = new float[24];
                for (int i = 0; i < 6; i++) {
                    v[i * 4] = p[i].X; v[i * 4 + 1] = p[i].Y;
                    v[i * 4 + 2] = uv[i * 2]; v[i * 4 + 3] = uv[i * 2 + 1];
                }
                bindBuffer(Buffer, vertexBuffer);
                bufferData(Buffer, new IntPtr(v.Length * 4), v, 0x88E0);
                enableAttribute(program.PositionLocation); enableAttribute(program.TexCoordLocation);
                attributePointer(program.PositionLocation, 2, 0x1406, 0, 16, IntPtr.Zero);
                attributePointer(program.TexCoordLocation, 2, 0x1406, 0, 16, new IntPtr(8));
                try { draw(0x0004, 0, 6); }
                finally { disableAttribute(program.PositionLocation); disableAttribute(program.TexCoordLocation); }
            }

            public void Dispose()
            {
                if (floorProgram != null) { floorProgram.Dispose(); floorProgram = null; }
                if (compositeProgram != null) { compositeProgram.Dispose(); compositeProgram = null; }
                if (detailProgram != null) { detailProgram.Dispose(); detailProgram = null; }
                if (atlasTexture != 0) deleteTextures(1, ref atlasTexture);
                if (cellTexture != 0) deleteTextures(1, ref cellTexture);
                if (outsideTexture != 0) deleteTextures(1, ref outsideTexture);
                if (floorTexture != 0) deleteTextures(1, ref floorTexture);
                if (framebuffer != 0) deleteFramebuffers(1, ref framebuffer);
                if (vertexBuffer != 0) deleteBuffers(1, ref vertexBuffer);
                atlasTexture = cellTexture = outsideTexture = floorTexture = framebuffer = vertexBuffer = 0;
                map = null; atlas = null; bufferWidth = bufferHeight = 0; uniforms.Clear(); detailUniforms.Clear();
            }
        }

        private const string VertexShader = @"#version 120
attribute vec2 aPosition, aTexCoord;
uniform vec2 uViewport;
varying vec2 vUv;
void main() {
    gl_Position = vec4(aPosition.x * 2.0 / uViewport.x - 1.0, 1.0 - aPosition.y * 2.0 / uViewport.y, 0.0, 1.0);
    vUv = aTexCoord;
}";
        private const string CompositeShader = @"#version 120
uniform sampler2D uTexture;
uniform vec2 uBuffer, uNearestBias;
varying vec2 vUv;
void main() {
    // Match GDI+ horizontal fixed-point step rounding at exact nearest/Half boundaries.
    vec2 pixel = clamp(floor(vUv * uBuffer + uNearestBias), vec2(0.0), uBuffer - 1.0);
    vec2 uv = (pixel + 0.5) / uBuffer;
    gl_FragColor = texture2D(uTexture, vec2(uv.x, 1.0 - uv.y));
}
";
        private const string FloorShader = @"#version 120
uniform sampler2D uTexture, uCells, uOutside;
uniform vec4 uProjection, uCamera, uCameraLow, uTileScale, uLight, uOutsideSize;
uniform vec2 uViewport, uSpan, uSpanLow, uNumerator, uPlane, uRows, uMapSize, uAtlasSize;
uniform vec4 uFloorA, uFloorB, uCeilA, uCeilB, uAccent;
varying vec2 vUv;
vec4 cell(vec2 c, float band) {
    return floor(texture2D(uCells, vec2((c.x + 0.5) / uMapSize.x,
        (c.y + 0.5 + band * uMapSize.y) / (uMapSize.y * 6.0))) * 255.0 + 0.5);
}
vec3 roundEven(vec3 x) {
    vec3 n = floor(x);
    vec3 f = x - n;
    return n + step(vec3(0.5), f) - (vec3(1.0) - mod(n, 2.0)) * vec3(equal(f, vec3(0.5)));
}
// Double-single projection avoids changing cell/atlas texel at near-horizon sample boundaries.
vec2 dsAdd(vec2 a, vec2 b) {
    float s = a.x + b.x;
    float v = s - a.x;
    float e = ((a.x - (s - v)) + (b.x - v)) + a.y + b.y;
    float hi = s + e;
    return vec2(hi, e - (hi - s));
}
vec2 dsMul(vec2 a, vec2 b) {
    float ac = a.x * 4097.0, bc = b.x * 4097.0;
    float ah = ac - (ac - a.x), bh = bc - (bc - b.x);
    float al = a.x - ah, bl = b.x - bh;
    float p = a.x * b.x;
    float e = ((ah * bh - p) + ah * bl + al * bh) + al * bl;
    e += a.x * b.y + a.y * b.x;
    return dsAdd(vec2(p, 0.0), vec2(e, 0.0));
}
vec2 dsDiv(vec2 a, vec2 b) {
    float q = a.x / b.x;
    vec2 r = dsAdd(a, -dsMul(b, vec2(q, 0.0)));
    return dsAdd(vec2(q, 0.0), vec2((r.x + r.y) / b.x, 0.0));
}
float dsFloor(vec2 a) {
    float n = floor(a.x);
    return n - ((a.x == n && a.y < 0.0) ? 1.0 : 0.0);
}
vec4 atlasSample(float index, vec2 worldX, vec2 worldY, bool floorRow) {
    index = clamp(index, 0.0, 47.0);
    vec2 size = max(vec2(1.0), floor(uAtlasSize / vec2(4.0, 12.0)));
    vec2 origin = vec2(mod(index, 4.0), floor(index / 4.0)) * size;
    size = min(size, uAtlasSize - origin);
    if (size.x <= 0.0 || size.y <= 0.0) return vec4(0.0);
    vec2 scale = floorRow ? uTileScale.xy : uTileScale.zw;
#ifdef DETAIL_FLOOR
    vec2 pixel = mod(floor(vec2(worldX.x, worldY.x) * size * scale.x), size);
#else
    vec2 pixel = mod(vec2(dsFloor(dsMul(dsMul(worldX, vec2(size.x, 0.0)), scale)),
        dsFloor(dsMul(dsMul(worldY, vec2(size.y, 0.0)), scale))), size);
#endif
    return floor(texture2D(uTexture, (origin + pixel + 0.5) / uAtlasSize) * 255.0 + 0.5);
}
void main() {
    vec2 sampleIndex = floor(vUv * uProjection.zw);
    float screenY = (sampleIndex.y + 0.5) / uProjection.w * uProjection.y;
    bool floorRow = sampleIndex.y >= uRows.x;
    bool ceilingRow = sampleIndex.y < uRows.y;
    if (!floorRow && !ceilingRow) {
#ifdef DETAIL_FLOOR
        discard;
#else
        gl_FragColor = vec4(0.0); return;
#endif
    }
#ifdef DETAIL_FLOOR
    float distance = uNumerator.x / max(1.0, abs(screenY - uPlane.x));
    vec2 world = uCamera.xy + distance * (uCamera.zw + uSpan * (sampleIndex.x / uProjection.z));
    vec2 worldX = vec2(world.x, 0.0), worldY = vec2(world.y, 0.0);
    vec2 c = floor(world);
#else
    vec2 screen = dsMul(dsDiv(vec2(sampleIndex.y + 0.5, 0.0), vec2(uProjection.w, 0.0)),
        vec2(uProjection.y, 0.0));
    vec2 offset = dsAdd(screen, vec2(-uPlane.x, 0.0));
    if (offset.x < 0.0) offset = -offset;
    if (offset.x < 1.0) offset = vec2(1.0, 0.0);
    vec2 dist = dsDiv(uNumerator, offset);
    float distance = dist.x + dist.y;
    vec2 stepX = dsDiv(dsMul(dist, vec2(uSpan.x, uSpanLow.x)), vec2(uProjection.z, 0.0));
    vec2 stepY = dsDiv(dsMul(dist, vec2(uSpan.y, uSpanLow.y)), vec2(uProjection.z, 0.0));
    vec2 worldX = dsAdd(dsAdd(vec2(uCamera.x, uCameraLow.x), dsMul(dist, vec2(uCamera.z, uCameraLow.z))),
        dsMul(stepX, vec2(sampleIndex.x, 0.0)));
    vec2 worldY = dsAdd(dsAdd(vec2(uCamera.y, uCameraLow.y), dsMul(dist, vec2(uCamera.w, uCameraLow.w))),
        dsMul(stepY, vec2(sampleIndex.x, 0.0)));
    vec2 c = vec2(dsFloor(worldX), dsFloor(worldY));
#endif
    bool inside = c.x >= 0.0 && c.y >= 0.0 && c.x < uMapSize.x && c.y < uMapSize.y;
    vec4 indices;
    vec3 a, b, accent;
    if (inside) {
        indices = cell(c, 0.0);
        a = cell(c, floorRow ? 1.0 : 3.0).rgb;
        b = cell(c, floorRow ? 2.0 : 4.0).rgb;
        accent = cell(c, 5.0).rgb;
    } else {
        if (uOutsideSize.w < 0.5) {
#ifdef DETAIL_FLOOR
            discard;
#else
            gl_FragColor = vec4(0.0); return;
#endif
        }
        indices = floor(texture2D(uOutside, (c + uOutsideSize.z + 0.5) / uOutsideSize.xy) * 255.0 + 0.5);
        a = floorRow ? uFloorA.rgb : uCeilA.rgb;
        b = floorRow ? uFloorB.rgb : uCeilB.rgb;
        accent = uAccent.rgb;
    }
    bool exterior = indices.a > 0.5;
    if (!floorRow && exterior) {
#ifdef DETAIL_FLOOR
        discard;
#else
        gl_FragColor = vec4(0.0); return;
#endif
    }
    float tex = (floorRow ? (uLight.w > 0.5 ? indices.g : indices.r) : indices.b) - 1.0;
    vec4 sampleColor = (!floorRow && tex < 0.0) ? vec4(0.0) : atlasSample(tex, worldX, worldY, floorRow);
    vec3 color = sampleColor.rgb;
    if (all(equal(sampleColor, vec4(0.0)))) {
        float amount = clamp(distance / (floorRow ? 26.0 : 24.0), 0.0, 1.0);
        color = inside ? floor(a * (1.0 - amount) + b * amount) : roundEven(a + (b - a) * amount);
    }
    float shade;
    if (floorRow) {
        shade = clamp(1.16 - distance / 22.0, 0.3, 1.0);
        if (exterior) shade *= 0.52 + (1.16 - 0.52) * uLight.x;
        else if (uLight.z > 0.5) {
            shade *= clamp(0.68 + uLight.y * 0.11 - distance / 90.0, 0.43, 0.82);
            float tint = 0.035 + uLight.y * 0.028;
            color = floor(color * (1.0 - tint) + accent * tint);
        }
    } else {
        shade = clamp(0.92 - distance / 34.0, 0.22, 0.82);
        if (uLight.z > 0.5) {
            shade *= clamp(0.64 + uLight.y * 0.1 - distance / 96.0, 0.38, 0.78);
            float tint = 0.04 + uLight.y * 0.03;
            color = floor(color * (1.0 - tint) + accent * tint);
        } else color = floor(color * 0.94 + a * 0.06);
    }
    gl_FragColor = vec4(floor(clamp(color * shade, 0.0, 255.0)) / 255.0, 1.0);
}";
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate void Gen(int count, out int value);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate void Delete(int count, ref int value);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate void Bind(uint target, int value);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate void TexImage(uint target, int level, int format, int w, int h, int border, uint sourceFormat, uint type, IntPtr data);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate void TexParameter(uint target, uint name, int value);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate void Attach(uint target, uint attachment, uint textureTarget, int texture, int level);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate uint CheckFbo(uint target);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate void BufferData(uint target, IntPtr size, float[] data, uint usage);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate void Attribute(int index);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate void AttributePointer(int index, int size, uint type, byte normalized, int stride, IntPtr offset);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate void Draw(uint mode, int first, int count);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate void Capability(uint value);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int GetUniform(int program, string name);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate void Uniform1(int location, int value);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate void Uniform2(int location, float x, float y);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate void Uniform4(int location, float x, float y, float z, float w);
        [DllImport("opengl32.dll")] private static extern void glGetIntegerv(uint name, out int value);
        [DllImport("opengl32.dll")] private static extern void glPushAttrib(uint mask);
        [DllImport("opengl32.dll")] private static extern void glPopAttrib();
        [DllImport("opengl32.dll")] private static extern void glPushClientAttrib(uint mask);
        [DllImport("opengl32.dll")] private static extern void glPopClientAttrib();
        [DllImport("opengl32.dll")] private static extern void glPixelStorei(uint name, int value);
        [DllImport("opengl32.dll")] private static extern void glEnable(uint value);
        [DllImport("opengl32.dll")] private static extern void glDisable(uint value);
        [DllImport("opengl32.dll")] private static extern void glColorMask(byte r, byte g, byte b, byte a);
        [DllImport("opengl32.dll")] private static extern void glScissor(int x, int y, int width, int height);
        [DllImport("opengl32.dll")] private static extern void glBlendFunc(uint source, uint dest);
        [DllImport("opengl32.dll")] private static extern void glDrawBuffer(uint value);
        [DllImport("opengl32.dll")] private static extern void glReadBuffer(uint value);
    }
}
