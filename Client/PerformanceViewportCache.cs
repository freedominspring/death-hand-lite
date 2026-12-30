using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Reflection;
using System.Runtime.Serialization;

namespace DeadSignalNative
{
    internal sealed partial class GameForm
    {
        // Parent hooks (both editions, use method anchors rather than line numbers):
        // RenderSingleGameplayView: SelectPerformanceViewportCache() after the null-g guard.
        // ApplyTextureResolution: replace its floor allocation block with
        // ConfigurePerformanceViewportFloorBuffers(width, height).
        // BuildRenderTextureCaches: InvalidatePerformanceViewportCaches(true) before rebuilding.
        // OnTick: replace the floorRenderCooldown decrement with AdvancePerformanceViewportClocks(dt).
        // OnFormClosed: replace BOTH direct floor/castle Dispose calls with DisposePerformanceViewportCaches().
        // Constructor: add Disposed += delegate { DisposePerformanceViewportCaches(); }.
        // Explicit shared lighting/texture edits: InvalidatePerformanceViewportLighting().
        // Keep ClearCastleGeometryCache LOCAL to the selected view (EnsureCastleGeometryFrame calls it).
        // No end-of-view hook: active fields retain exclusive ownership until the next selection.
        private PerformanceViewportCacheState[] performanceViewportCaches;
        private int performanceViewportCacheIndex;
        private int performanceViewportFloorWidth;
        private int performanceViewportFloorHeight;
        private bool performanceViewportCachesDisposed;
        private bool performanceViewportLightingKnown;
        private int performanceViewportLightingKey;
        private long performanceViewportLightingRevision;

        private sealed class PerformanceViewportCacheState
        {
            internal Bitmap FloorFrame, CastleFrame;
            internal int[] FloorPixels;
            internal int FloorWidth, FloorHeight;
            internal bool FloorReady, CastleReady, FloorNight;
            internal int FloorReuseTicks;
            internal double FloorCooldown;
            internal double FloorX = double.NaN, FloorY = double.NaN;
            internal double FloorAngle = double.NaN, FloorFov = double.NaN;
            internal int FloorHorizon = int.MinValue;
            internal double CastleX = double.NaN, CastleY = double.NaN;
            internal double CastleAngle = double.NaN, CastleFov = double.NaN;
            internal int CastleHorizon = int.MinValue, CastleNightBucket = int.MinValue;
            internal double[] RowDistance, RowShade, RowStepX, RowStepY, RowStartX, RowStartY;
            internal byte[] RowMode;
            internal int ViewWidth, ViewHeight;

            // The selected slot is empty; only the legacy GameForm fields own its resources.
            // Swapping, instead of copying references, prevents stale owners after local resize/dispose.
            internal void Swap(GameForm form)
            {
                form.floorFrame = SwapViewportValue(ref FloorFrame, form.floorFrame);
                form.floorPixels = SwapViewportValue(ref FloorPixels, form.floorPixels);
                form.floorBufferWidth = SwapViewportValue(ref FloorWidth, form.floorBufferWidth);
                form.floorBufferHeight = SwapViewportValue(ref FloorHeight, form.floorBufferHeight);
                form.floorFrameReady = SwapViewportValue(ref FloorReady, form.floorFrameReady);
                form.floorFrameReuseTicks = SwapViewportValue(ref FloorReuseTicks, form.floorFrameReuseTicks);
                form.floorRenderCooldown = SwapViewportValue(ref FloorCooldown, form.floorRenderCooldown);
                form.floorCacheCameraX = SwapViewportValue(ref FloorX, form.floorCacheCameraX);
                form.floorCacheCameraY = SwapViewportValue(ref FloorY, form.floorCacheCameraY);
                form.floorCacheAngle = SwapViewportValue(ref FloorAngle, form.floorCacheAngle);
                form.floorCacheFov = SwapViewportValue(ref FloorFov, form.floorCacheFov);
                form.floorCacheHorizon = SwapViewportValue(ref FloorHorizon, form.floorCacheHorizon);
                form.floorCacheNight = SwapViewportValue(ref FloorNight, form.floorCacheNight);
                form.castleGeometryFrame = SwapViewportValue(ref CastleFrame, form.castleGeometryFrame);
                form.castleGeometryFrameReady = SwapViewportValue(ref CastleReady, form.castleGeometryFrameReady);
                form.castleCacheCameraX = SwapViewportValue(ref CastleX, form.castleCacheCameraX);
                form.castleCacheCameraY = SwapViewportValue(ref CastleY, form.castleCacheCameraY);
                form.castleCacheAngle = SwapViewportValue(ref CastleAngle, form.castleCacheAngle);
                form.castleCacheFov = SwapViewportValue(ref CastleFov, form.castleCacheFov);
                form.castleCacheHorizon = SwapViewportValue(ref CastleHorizon, form.castleCacheHorizon);
                form.castleCacheNightBucket = SwapViewportValue(ref CastleNightBucket, form.castleCacheNightBucket);
                form.floorRowDistanceCache = SwapViewportValue(ref RowDistance, form.floorRowDistanceCache);
                form.floorRowBaseShadeCache = SwapViewportValue(ref RowShade, form.floorRowBaseShadeCache);
                form.floorRowStepXCache = SwapViewportValue(ref RowStepX, form.floorRowStepXCache);
                form.floorRowStepYCache = SwapViewportValue(ref RowStepY, form.floorRowStepYCache);
                form.floorRowStartXCache = SwapViewportValue(ref RowStartX, form.floorRowStartXCache);
                form.floorRowStartYCache = SwapViewportValue(ref RowStartY, form.floorRowStartYCache);
                form.floorRowModeCache = SwapViewportValue(ref RowMode, form.floorRowModeCache);
            }

            internal void Invalidate(bool releaseBuffers)
            {
                FloorReady = CastleReady = false;
                FloorReuseTicks = 0;
                FloorCooldown = 0.0;
                FloorX = FloorY = FloorAngle = FloorFov = double.NaN;
                CastleX = CastleY = CastleAngle = CastleFov = double.NaN;
                FloorHorizon = CastleHorizon = CastleNightBucket = int.MinValue;
                FloorNight = false;
                if (!releaseBuffers) return;
                Bitmap floor = FloorFrame, castle = CastleFrame;
                FloorFrame = CastleFrame = null;
                FloorPixels = null;
                RowDistance = RowShade = RowStepX = RowStepY = RowStartX = RowStartY = null;
                RowMode = null;
                FloorWidth = FloorHeight = ViewWidth = ViewHeight = 0;
                try { if (floor != null) floor.Dispose(); }
                finally { if (castle != null && !ReferenceEquals(floor, castle)) castle.Dispose(); }
            }

            internal void EnsureFloor(int width, int height)
            {
                if (FloorFrame != null && FloorWidth == width && FloorHeight == height) return;
                int count = checked(width * height);
                // Allocate before releasing the old buffer, including the failure path.
                int[] pixels = new int[count];
                double[] distance = new double[height], shade = new double[height];
                double[] stepX = new double[height], stepY = new double[height];
                double[] startX = new double[height], startY = new double[height];
                byte[] mode = new byte[height];
                Bitmap frame = new Bitmap(width, height, PixelFormat.Format32bppPArgb);
                if (FloorFrame != null) FloorFrame.Dispose();
                FloorFrame = frame;
                FloorPixels = pixels;
                FloorWidth = width;
                FloorHeight = height;
                RowDistance = distance; RowShade = shade;
                RowStepX = stepX; RowStepY = stepY;
                RowStartX = startX; RowStartY = startY; RowMode = mode;
                FloorReady = false;
                FloorReuseTicks = 0;
                FloorCooldown = 0.0;
            }
        }

        private static T SwapViewportValue<T>(ref T left, T right)
        {
            T previous = left;
            left = right;
            return previous;
        }

        private void EnsurePerformanceViewportCacheSlots()
        {
            if (performanceViewportCachesDisposed) throw new ObjectDisposedException("PerformanceViewportCaches");
            if (performanceViewportCaches != null) return;
            performanceViewportCaches = new[] {
                new PerformanceViewportCacheState(),
                new PerformanceViewportCacheState(),
                new PerformanceViewportCacheState()
            };
            performanceViewportCacheIndex = 0;
        }

        private void SelectPerformanceViewportCache()
        {
            EnsurePerformanceViewportCacheSlots();
            // These are camera owners, not left/right panels. Spectating P2 uses index 2.
            int index = splitScreenActive && (splitScreenRenderPlayerIndex == 1 || splitScreenRenderPlayerIndex == 2)
                ? splitScreenRenderPlayerIndex : 0;
            if (index != performanceViewportCacheIndex)
            {
                performanceViewportCaches[performanceViewportCacheIndex].Swap(this);
                performanceViewportCaches[index].Swap(this);
                performanceViewportCacheIndex = index;
            }

            RefreshPerformanceViewportLighting();
            PerformanceViewportCacheState selected = performanceViewportCaches[index];
            selected.Swap(this);
            try
            {
                if (selected.ViewWidth != RenderWidth || selected.ViewHeight != RenderHeight)
                {
                    selected.Invalidate(true);
                    selected.ViewWidth = RenderWidth;
                    selected.ViewHeight = RenderHeight;
                }
                selected.EnsureFloor(
                    performanceViewportFloorWidth > 0 ? performanceViewportFloorWidth : DefaultFloorBufferWidth,
                    performanceViewportFloorHeight > 0 ? performanceViewportFloorHeight : DefaultFloorBufferHeight);
            }
            finally { selected.Swap(this); }
        }

        private void ConfigurePerformanceViewportFloorBuffers(int width, int height)
        {
            if (width <= 0 || height <= 0 || (long)width * height > int.MaxValue)
                throw new ArgumentOutOfRangeException("width", "Invalid floor buffer dimensions.");
            EnsurePerformanceViewportCacheSlots();
            if (performanceViewportFloorWidth != width || performanceViewportFloorHeight != height)
            {
                InvalidatePerformanceViewportCaches(true);
                performanceViewportFloorWidth = width;
                performanceViewportFloorHeight = height;
            }
            PerformanceViewportCacheState selected = performanceViewportCaches[performanceViewportCacheIndex];
            selected.Swap(this);
            try { selected.EnsureFloor(width, height); }
            finally { selected.Swap(this); }
        }

        private void InvalidatePerformanceViewportCaches(bool releaseBuffers)
        {
            EnsurePerformanceViewportCacheSlots();
            PerformanceViewportCacheState selected = performanceViewportCaches[performanceViewportCacheIndex];
            selected.Swap(this);
            try
            {
                for (int i = 0; i < performanceViewportCaches.Length; i++)
                    performanceViewportCaches[i].Invalidate(releaseBuffers);
            }
            finally { selected.Swap(this); }
        }

        private void RefreshPerformanceViewportLighting()
        {
            if (content == null) return;
            // Match bounded shading precision, not simulation ticks or camera-dependent OutdoorNightPower().
            int sun = (int)Math.Round(DaySun() * 64.0);
            int flicker = IsBunkerMap() ? (int)Math.Round(BunkerFlicker() * 32.0) : 0;
            int night = (int)Math.Round(Clamp((DayNight() - 0.28) / 0.72, 0.0, 1.0) * 12.0);
            int key = sun | (flicker << 7) | ((DayNight() > 0.55 ? 1 : 0) << 13)
                | (night << 14) | ((IsBunkerMap() ? 1 : 0) << 18);
            if (performanceViewportLightingKnown && key == performanceViewportLightingKey) return;
            performanceViewportLightingKnown = true;
            performanceViewportLightingKey = key;
            InvalidatePerformanceViewportLighting();
        }

        private void InvalidatePerformanceViewportLighting()
        {
            InvalidatePerformanceViewportCaches(false);
            unchecked { performanceViewportLightingRevision++; }
        }

        private void AdvancePerformanceViewportClocks(double dt)
        {
            if (dt <= 0.0 || double.IsNaN(dt) || double.IsInfinity(dt) || performanceViewportCachesDisposed) return;
            floorRenderCooldown = Math.Max(0.0, floorRenderCooldown - dt);
            if (performanceViewportCaches == null) return;
            for (int i = 0; i < performanceViewportCaches.Length; i++)
                if (i != performanceViewportCacheIndex)
                    performanceViewportCaches[i].FloorCooldown = Math.Max(0.0, performanceViewportCaches[i].FloorCooldown - dt);
        }

        private void DisposePerformanceViewportCaches()
        {
            if (performanceViewportCachesDisposed) return;
            try { InvalidatePerformanceViewportCaches(true); }
            finally { performanceViewportCachesDisposed = true; }
        }

        // All instrumentation below is opt-in and fixture-local, never on the production draw path.
        internal static void RunPerformanceViewportCacheSelfTest()
        {
            using (PerformanceViewportCacheFixture test = new PerformanceViewportCacheFixture())
            {
                GameForm form = test.Form;
                test.Draw(1, 32.0);
                Bitmap p1Floor = form.floorFrame, p1Castle = form.castleGeometryFrame;
                int[] p1Pixels = form.floorPixels, sharedLookup = form.floorTextureDayCache;
                double[] p1Rows = form.floorRowStartXCache;
                form.floorFrameReuseTicks = 7;
                form.floorRenderCooldown = 0.06;
                test.Draw(2, 48.0);
                CheckViewportCache(!ReferenceEquals(p1Floor, form.floorFrame)
                    && !ReferenceEquals(p1Castle, form.castleGeometryFrame)
                    && !ReferenceEquals(p1Pixels, form.floorPixels)
                    && !ReferenceEquals(p1Rows, form.floorRowStartXCache), "P1/P2 share mutable buffers.");
                CheckViewportCache(ReferenceEquals(sharedLookup, form.floorTextureDayCache), "Shared lookup was copied.");
                form.floorRenderCooldown = 0.03;
                form.AdvancePerformanceViewportClocks(0.02);
                test.Select(1, 32.0);
                CheckViewportCache(form.floorFrameReuseTicks == 7 && Math.Abs(form.floorRenderCooldown - 0.04) < 0.00001,
                    "P1 reuse clock was overwritten or not advanced.");
                test.Select(2, 48.0);
                CheckViewportCache(Math.Abs(form.floorRenderCooldown - 0.01) < 0.00001, "P2 clock did not advance exactly once.");

                for (int i = 0; i < 12; i++) { test.Draw(1, 32.0); test.Draw(2, 48.0); }
                test.Expect(1, 1, 1); test.Expect(2, 1, 1);
                test.Draw(1, 34.0);
                test.Draw(2, 48.0);
                test.Expect(1, 2, 2); test.Expect(2, 1, 1);
                test.Draw(2, 48.0); // P1's panel spectating P2, then the same camera in P2's panel.
                test.Draw(2, 48.0);
                test.Expect(2, 1, 1);
                form.splitScreenActive = false;
                test.Draw(0, 12.0);
                CheckViewportCache(!ReferenceEquals(form.floorFrame, p1Floor), "Solo borrowed P1 buffers.");
                form.splitScreenActive = true;
                test.Draw(1, 34.0); test.Draw(2, 48.0);
                test.Expect(1, 2, 2); test.Expect(2, 1, 1);

                long revision = form.performanceViewportLightingRevision;
                form.InvalidatePerformanceViewportLighting();
                test.Draw(1, 34.0); test.Draw(2, 48.0);
                test.Expect(1, 3, 3); test.Expect(2, 2, 2);
                CheckViewportCache(form.performanceViewportLightingRevision == revision + 1, "Lighting revision changed per view.");
                form.dayTime = 60.0;
                test.Draw(1, 34.0); test.Draw(2, 48.0);
                test.Expect(1, 4, 4); test.Expect(2, 3, 3);
                test.Draw(1, 34.0); test.Draw(2, 48.0);
                test.Expect(1, 4, 4); test.Expect(2, 3, 3);

                // An inactive camera must not keep disposed frames after settings/map changes.
                form.ConfigurePerformanceViewportFloorBuffers(40, 24);
                CheckViewportBitmapDisposed(p1Floor);
                CheckViewportBitmapDisposed(p1Castle);
                test.Draw(1, 34.0); test.Draw(2, 48.0);
                CheckViewportCache(form.floorBufferWidth == 40 && form.floorPixels.Length == 960, "Resolution was not applied to P2.");
                test.Expect(1, 5, 5); test.Expect(2, 4, 4);
                form.ConfigurePerformanceViewportFloorBuffers(40, 24);
                test.Draw(1, 34.0); test.Draw(2, 48.0);
                test.Expect(1, 5, 5); test.Expect(2, 4, 4);

                form.activeRenderWidth = 156; // Resize one camera; P2's dimensions are restored below.
                test.Draw(1, 34.0);
                form.activeRenderWidth = 160;
                test.Draw(2, 48.0);
                test.Expect(1, 6, 6); test.Expect(2, 4, 4);
                test.Draw(1, 34.0);
                test.Expect(1, 7, 7);
                form.ClearCastleGeometryCache(); // The legacy local clear must not clear other slots.
                test.Draw(1, 34.0); test.Draw(2, 48.0);
                test.Expect(1, 7, 8); test.Expect(2, 4, 4);

                Bitmap beforeMap = form.floorFrame;
                form.InvalidatePerformanceViewportCaches(true);
                form.content.Rooms[0].FloorA = Color.Red;
                form.BuildRenderTextureCaches();
                CheckViewportBitmapDisposed(beforeMap);
                test.Draw(1, 34.0); test.Draw(2, 48.0);
                test.Expect(1, 8, 9); test.Expect(2, 5, 5);

                form.running = false;
                test.Draw(1, 35.0); test.Draw(2, 49.0);
                test.Expect(1, 9, 10); test.Expect(2, 6, 6);
                form.InvalidatePerformanceViewportLighting(); // Must bypass both inactive cooldowns.
                test.Draw(1, 35.0); test.Draw(2, 49.0);
                test.Expect(1, 10, 11); test.Expect(2, 7, 7);
                form.content.MapId = "bunker";
                form.RefreshPerformanceViewportLighting();
                revision = form.performanceViewportLightingRevision;
                form.combatTime = 1.0;
                form.RefreshPerformanceViewportLighting();
                CheckViewportCache(form.performanceViewportLightingRevision == revision + 1 && !form.floorFrameReady,
                    "Bunker flicker did not invalidate the shared revision.");
                test.Select(1, 35.0);
                CheckViewportCache(!form.floorFrameReady && !form.castleGeometryFrameReady, "Hidden view missed shared lighting.");

                List<Bitmap> owned = new List<Bitmap>();
                for (int i = 0; i < 3; i++)
                {
                    form.splitScreenRenderPlayerIndex = i;
                    form.SelectPerformanceViewportCache();
                    if (form.floorFrame != null) owned.Add(form.floorFrame);
                    if (form.castleGeometryFrame != null) owned.Add(form.castleGeometryFrame);
                }
                form.DisposePerformanceViewportCaches();
                form.DisposePerformanceViewportCaches();
                CheckViewportCache(form.floorFrame == null && form.castleGeometryFrame == null && form.floorPixels == null,
                    "Disposed cache retained active resources.");
                foreach (Bitmap bitmap in owned) CheckViewportBitmapDisposed(bitmap);
                foreach (PerformanceViewportCacheState slot in form.performanceViewportCaches)
                    CheckViewportCache(slot.FloorFrame == null && slot.CastleFrame == null && slot.RowDistance == null,
                        "Disposed cache retained inactive resources.");
                bool rejected = false;
                try { form.SelectPerformanceViewportCache(); }
                catch (ObjectDisposedException) { rejected = true; }
                CheckViewportCache(rejected, "Selection resurrected disposed buffers.");
            }
            Console.WriteLine("F04 viewport cache PASS: CPU warm reuse, isolated movement, solo/spectating, clocks, lighting, resize/map/settings, disposal.");
        }

        private static void CheckViewportCache(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException("F04: " + message);
        }

        private static void CheckViewportBitmapDisposed(Bitmap bitmap)
        {
            bool disposed = false;
            try { bitmap.GetPixel(0, 0); }
            catch (ArgumentException) { disposed = true; }
            CheckViewportCache(disposed, "A replaced or disposed bitmap is still live.");
        }

        private sealed class PerformanceViewportCacheFixture : IDisposable
        {
            internal readonly GameForm Form;
            private readonly Bitmap target = new Bitmap(160, 96, PixelFormat.Format32bppPArgb);
            private readonly int[] floorRasters = new int[3], castleRasters = new int[3];
            private const int Marker = unchecked((int)0xff01fe03);

            internal PerformanceViewportCacheFixture()
            {
                // Avoid the GameForm constructor: no profile, timers, assets on disk, sockets, or window.
                Form = (GameForm)FormatterServices.GetUninitializedObject(typeof(GameForm));
                GC.SuppressFinalize(Form);
                typeof(GameForm).GetField("performance", BindingFlags.Instance | BindingFlags.NonPublic)
                    .SetValue(Form, new PerformanceProfiler("ViewportCacheSelfTest"));
                typeof(GameForm).GetField("castleFaceProjectionBuffer", BindingFlags.Instance | BindingFlags.NonPublic)
                    .SetValue(Form, new List<CastleFaceProjection>());
                Form.content = new NativeContent { MapId = "colditz", MapW = 100, MapH = 80 };
                Form.content.Rooms.Add(new RoomDef {
                    Id = "courtyard", X = 0, Y = 0, W = 100, H = 80, Exterior = true,
                    FloorA = Color.Gray, FloorB = Color.DarkGray
                });
                Form.assets = new NativeAssets();
                Bitmap atlas = new Bitmap(8, 24, PixelFormat.Format32bppPArgb);
                using (Graphics g = Graphics.FromImage(atlas)) g.Clear(Color.Gray);
                Form.assets.SetImage("textureAtlas", atlas);
                Form.activeRenderWidth = 160; Form.activeRenderHeight = 96;
                Form.splitScreenActive = true; Form.running = true;
                Form.BuildRenderTextureCaches();
                Form.ConfigurePerformanceViewportFloorBuffers(32, 18);
            }

            internal void Select(int index, double x)
            {
                Form.splitScreenRenderPlayerIndex = index;
                Form.playerX = Form.renderCameraX = x;
                Form.playerY = Form.renderCameraY = 38.0;
                Form.playerAngle = -Math.PI / 2.0 + index * 0.12;
                Form.adsAmount = index * 0.1;
                Form.pitch = index * 6.0;
                Form.SelectPerformanceViewportCache();
            }

            internal void Draw(int index, double x)
            {
                Select(index, x);
                using (Graphics g = Graphics.FromImage(target))
                {
                    Form.DrawPerspectiveFloor(g, Form.ViewCenterY());
                    Form.DrawColditzCastleGeometry(g, Form.content.Rooms[0], Form.ViewCenterY());
                }
                CheckViewportCache(Form.floorFrameReady && Form.castleGeometryFrameReady, "Fixture did not execute both CPU rasterizers.");
                // Rasterization clears these sentinels; cache-hit draws leave them untouched.
                if (Form.floorPixels[0] != Marker) floorRasters[index]++;
                if (Form.castleGeometryFrame.GetPixel(0, 0).ToArgb() != Marker) castleRasters[index]++;
                Form.floorPixels[0] = Marker;
                Form.castleGeometryFrame.SetPixel(0, 0, Color.FromArgb(Marker));
            }

            internal void Expect(int index, int floor, int castle)
            {
                CheckViewportCache(floorRasters[index] == floor && castleRasters[index] == castle,
                    "View " + index + " raster counts floor/castle " + floorRasters[index] + "/" + castleRasters[index]
                    + ", expected " + floor + "/" + castle + ".");
            }

            public void Dispose()
            {
                Form.DisposePerformanceViewportCaches();
                Form.assets.Dispose();
                Form.performance.Dispose();
                target.Dispose();
            }
        }
    }
}
