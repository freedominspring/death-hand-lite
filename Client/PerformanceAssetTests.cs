using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;
#if !PERFORMANCE_ASSET_ISOLATED_TESTS
using System.Runtime.InteropServices;
using System.Windows.Forms;
#endif

namespace DeadSignalNative
{
    internal static class PerformanceAssetTests
    {
        public static string Run()
        {
            TestLazyAssets();
            TestSubset();
            TestOwnershipAndRevision();
            TestPresentMetrics();
            TestBackgroundCsv();
#if PERFORMANCE_ASSET_ISOLATED_TESTS
            TestCanvasForwarding();
#else
            TestRealCanvasRecording();
            TestSameBitmapGpuRevision();
#endif
            return "PASS: lazy assets, subset/import, UI budget, ownership/revision, present timing, bounded asynchronous CSV";
        }

        private static NativeContent Fixture()
        {
            NativeContent content = new NativeContent();
            foreach (string key in new[] { "weaponSheet", "weaponAdsSheet", "smpEnemySheet", "castleBackdrop",
                "input_controller_a", "input_controller_b", "redPistolCard", "missing" })
                content.Assets[key] = key + ".png";
            return content;
        }

        public static string RunRealAssets(string clientRoot)
        {
            int checkedImages = 0;
            foreach (string manifest in new[] { "dead_signal_content.json", "dead_signal_content_colditz.json" })
            {
                JavaScriptSerializer serializer = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };
                Dictionary<string, object> document = serializer.Deserialize<Dictionary<string, object>>(
                    File.ReadAllText(Path.Combine(clientRoot, "content", manifest)));
                Dictionary<string, object> paths = (Dictionary<string, object>)document["assets"];
                NativeContent content = new NativeContent();
                foreach (KeyValuePair<string, object> pair in paths) content.Assets[pair.Key] = Path.Combine(clientRoot, Convert.ToString(pair.Value));
                using (NativeAssets assets = NativeAssets.CreateDeferred(content, clientRoot, null, true))
                {
                    assets.WarmActiveAssets();
                    int activeCount = 0;
                    foreach (KeyValuePair<string, string> pair in content.Assets)
                    {
                        if (!assets.ShouldPrewarm(pair.Key)) continue;
                        activeCount++;
                        Bitmap loaded = assets[pair.Key];
                        Assert(loaded != null, "Real active image missing: " + pair.Key);
                        using (Bitmap raw = new Bitmap(Path.Combine(clientRoot, pair.Value)))
                        {
                            if (pair.Key != "amuletShardSprite")
                                Assert(raw.Size == loaded.Size, "Game art resolution changed: " + pair.Key);
                            else Assert(loaded.Width > 320 || loaded.Height > 320, "Amulet art was downsampled.");
                        }
                        checkedImages++;
                    }
                    Assert(assets.ResidentImageCount == activeCount, "Real startup loaded deferred SMP/UI art.");
                    foreach (string key in new[] { "weaponSheet", "weaponAdsSheet", "weaponRedPistolSheet", "weaponAdsRedPistolSheet", "playerWeaponPinkPistolSheet", "playerWeaponRedPistolSheet" })
                        Assert(assets.Has(key), "Weapon/card skin key missing: " + key);
                    int promptCount = 0;
                    foreach (string file in Directory.GetFiles(Path.Combine(clientRoot, "assets", "ui", "input_prompts"), "*.png"))
                    {
                        string key = Path.GetFileNameWithoutExtension(file);
                        Bitmap icon = assets[key];
                        if (icon == null) continue; // Authored extras outside the registered prompt catalog.
                        promptCount++;
                        using (Bitmap raw = new Bitmap(file)) Assert(raw.Size == icon.Size, "Input prompt resolution changed: " + key);
                        checkedImages++;
                        assets.TrimDeferredUiCache(0);
                    }
                    Assert(promptCount == 28, "A registered input prompt is missing or failed to decode.");
                    foreach (string key in new[] { "pinkPistolCard", "redPistolCard", "redPistolPreview" })
                        Assert(assets.Has(key), "Deferred card key missing: " + key);
                    if (content.Assets.ContainsKey("smpEnemyActionSheet"))
                    {
                        Bitmap smp = assets["smpEnemyActionSheet"];
                        Assert(smp != null && smp.GetPixel(0, 0).A == 0, "Deferred SMP transparency regressed.");
                    }
                }
                using (NativeAssets subset = NativeAssets.LoadSubset(content, NativeAssets.DeathmatchWeaponKeys))
                {
                    int weaponCount = 0;
                    foreach (string key in NativeAssets.DeathmatchWeaponKeys)
                        if (content.Assets.ContainsKey(key)) { Assert(subset.Has(key), "Real deathmatch weapon image missing: " + key); weaponCount++; checkedImages++; }
                    Assert(subset.ResidentImageCount == weaponCount && !subset.Has("textureAtlas") && !subset.Has("castleBackdrop") && !subset.Has("smpEnemyActionSheet") && !subset.Has("input_controller_a"),
                        "Real deathmatch subset loaded unrelated art.");
                }
            }
            return "PASS: real manifests, full-resolution game art, weapon/card keys, prompt images, deferred SMP cleanup; " + checkedImages + " images checked";
        }

        private static void TestLazyAssets()
        {
            Dictionary<string, int> loads = new Dictionary<string, int>();
            Func<string, string, Bitmap> decode = delegate(string key, string path)
            {
                int count;
                loads.TryGetValue(key, out count);
                loads[key] = count + 1;
                if (key == "missing") return null;
                Bitmap image = new Bitmap(32, 24, PixelFormat.Format32bppPArgb);
                image.SetPixel(16, 12, Color.FromArgb(255, 20, 60, 140));
                return image;
            };
            using (NativeAssets assets = NativeAssets.CreateDeferred(Fixture(), "", decode, false))
            {
                Assert(assets.ResidentImageCount == 0, "Deferred staging decoded pixels.");
                assets.WarmActiveAssets();
                Assert(!loads.ContainsKey("smpEnemySheet") && !loads.ContainsKey("input_controller_a") && !loads.ContainsKey("redPistolCard"),
                    "Active warm loaded unused SMP/UI images.");
                using (assets.ResidentOnlyPrewarmScope())
                    Assert(assets["smpEnemySheet"] == null && assets["redPistolCard"] == null, "Prewarm forced deferred decode.");
                Bitmap smp = assets["smpEnemySheet"];
                Assert(smp.Width == 32 && smp.Height == 24 && smp.GetPixel(16, 12).B == 140, "Deferred art lost dimensions/pixels.");
                Bitmap first = assets["input_controller_a"];
                long revision = assets.Revision;
                Bitmap second = assets["input_controller_b"];
                Assert(first.GetPixel(16, 12).B == 140, "A later lookup evicted a borrowed image mid-draw.");
                assets.TrimDeferredUiCache(32 * 24 * 4);
                Assert(assets.ResidentUiBytes <= 32 * 24 * 4 && assets.Revision > revision, "UI cache not bounded/versioned.");
                AssertDisposed(first);
                Assert(second.GetPixel(16, 12).B == 140, "LRU removed newer image.");
                Assert(assets["input_controller_a"].Width == 32 && loads["input_controller_a"] == 2, "Evicted key was lost.");
                Assert(!assets.Has("missing") && !assets.Has("missing") && loads["missing"] == 1, "Failed image retried per frame.");
                Assert(!assets.Has("never-registered"), "Unknown key changed lookup behavior.");
                assets.TrimDeferredUiCache(0);
                Assert(assets.ResidentUiBytes == 0 && smp.GetPixel(16, 12).B == 140, "UI trim damaged game art.");
            }
        }

        private static void TestSubset()
        {
            NativeContent sourceContent = Fixture();
            // No matching file exists; subset still must not register/decode unrelated keys.
            using (NativeAssets subset = NativeAssets.LoadSubset(sourceContent, NativeAssets.DeathmatchWeaponKeys))
            {
                Assert(subset.ResidentImageCount == 0 && !subset.Has("smpEnemySheet") && !subset.Has("input_controller_a"),
                    "Subset included unrelated map/UI assets.");
            }
            using (NativeAssets target = NativeAssets.CreateDeferred(new NativeContent(), "", delegate { return null; }, false))
            {
                Bitmap original;
                using (NativeAssets source = NativeAssets.CreateDeferred(sourceContent, "", delegate { return new Bitmap(15, 9, PixelFormat.Format32bppPArgb); }, false))
                {
                    original = source["weaponSheet"];
                    original.SetPixel(5, 4, Color.FromArgb(255, 27, 76, 125));
                    target.ImportSubset(source, new[] { "weaponSheet" });
                    Assert(!object.ReferenceEquals(original, target["weaponSheet"]), "Imported bitmap aliases source owner.");
                }
                AssertDisposed(original);
                Assert(target["weaponSheet"].Width == 15 && target["weaponSheet"].Height == 9 &&
                    target["weaponSheet"].GetPixel(5, 4).ToArgb() == Color.FromArgb(255, 27, 76, 125).ToArgb(),
                    "Import changed full-resolution pixels or was disposed with source.");
            }
        }

        private static void TestOwnershipAndRevision()
        {
            NativeAssets assets = NativeAssets.CreateDeferred(Fixture(), "", delegate { return new Bitmap(8, 8); }, false);
            long initial = assets.Revision;
            Bitmap old = assets["weaponSheet"];
            Assert(assets.Revision > initial, "Lazy load did not increment revision.");
            long loaded = assets.Revision;
            Assert(object.ReferenceEquals(old, assets["weaponSheet"]) && assets.Revision == loaded, "Cache hit churned revision.");
            Exception crossThread = null;
            Thread thread = new Thread(delegate()
            {
                try { Bitmap image = assets["weaponSheet"]; } catch (Exception ex) { crossThread = ex; }
            });
            thread.Start();
            thread.Join();
            Assert(crossThread is InvalidOperationException, "Cross-thread bitmap access was accepted.");
            Bitmap replacement = new Bitmap(8, 8);
            assets.SetImage("weaponSheet", replacement);
            AssertDisposed(old);
            Assert(assets.Revision > loaded && object.ReferenceEquals(assets["weaponSheet"], replacement), "Replacement revision missing.");
            assets.SetImage(null, null);
#if PERFORMANCE_ASSET_ISOLATED_TESTS
            int notifications = ShooterCanvas.ImageChangeNotifications;
#endif
            assets.SetImage("weaponSheet", replacement);
#if PERFORMANCE_ASSET_ISOLATED_TESTS
            Assert(ShooterCanvas.ImageChangeNotifications == notifications + 1, "Same-image replacement did not notify the canvas.");
#endif
            Assert(replacement.GetPixel(0, 0).A == 0, "Same-image replacement disposed its input.");
            long beforeDispose = assets.Revision;
            assets.Dispose();
            assets.Dispose();
            Assert(assets.Revision == beforeDispose + 1, "Dispose is not idempotent/versioned.");
            AssertDisposed(replacement);
            bool rejected = false;
            try { Bitmap image = assets["weaponSheet"]; } catch (ObjectDisposedException) { rejected = true; }
            Assert(rejected, "Disposed asset owner allowed resurrection.");
        }

        private static void EndTick(PerformanceProfiler profiler, long started)
        {
            profiler.EndFrame(started, "fixture", "test", true, false, 0, 0, 0, 0, 0, 0, 960, 540);
        }

        private static void TestPresentMetrics()
        {
            long now = 1;
            using (PerformanceProfiler profiler = new PerformanceProfiler("test", delegate { return now; }, 60000))
            {
                profiler.ToggleOverlay();
                Assert(double.IsNaN(profiler.PresentedFps), "Profiler invented FPS without presents.");
                profiler.RecordFrameGenerated();
                profiler.RecordPresent(true);
                for (int i = 0; i < 60; i++)
                {
                    long tick = profiler.BeginFrame(0.016, 1.0 / 60);
                    now += 300; // 5ms CPU work, 60Hz successful presents.
                    EndTick(profiler, tick);
                    profiler.RecordFrameGenerated();
                    now += 700;
                    profiler.RecordPresent(true);
                }
                Near(profiler.PresentedFps, 60, "5ms CPU tick was reported as 200 FPS.");
                Near(profiler.AveragePresentedFps, 60, "Average did not follow wall-time presents.");
                Near(profiler.TickWorkMs, 5, "Tick work mixed in paint/wait.");
                Near(profiler.PresentP99Ms, 1000.0 / 60, "Visible percentile used tick work.");
                now += 12000;
                long paint = profiler.BeginSection("paint_present");
                now += 600;
                profiler.EndSection("paint_present", paint);
                Near(profiler.PaintWorkMs, 10, "Paint work was lost outside the active tick.");
                profiler.RecordPresent(false);
                Assert(profiler.FailedPresents == 1 && profiler.SuccessfulPresents == 61, "Failed present counted as successful.");
                Assert(profiler.PresentedFps <= 5.001, "Stalled presentation kept stale high FPS.");
                now += 2400;
                profiler.RecordPresent(true);
                Near(profiler.PresentIntervalMs, 250, "Failed paint delay excluded from interval.");
                Near(profiler.PresentP99Ms, 250, "Delayed paint did not worsen visible p99.");
                Near(profiler.TickWorkMs, 5, "Paint stall contaminated tick work.");

                profiler.RecordFrameGenerated();
                profiler.RecordFrameGenerated();
                profiler.RecordFrameGenerated();
                now += 1000;
                profiler.RecordPresent(true);
                Assert(profiler.CoalescedFrames == 2 && profiler.RepeatedPresents == 1, "Coalesced/repeated paints counted incorrectly.");
                long clamped = profiler.BeginFrame(0.002, 1.25);
                Near(profiler.RawTickIntervalMs, 1250, "Raw dt was clamped.");
                Near(profiler.SimulationDtMs, 2, "Simulation dt was changed.");
                now += 300;
                EndTick(profiler, clamped);

                profiler.ToggleOverlay();
                now += 600000;
                profiler.ToggleOverlay();
                Assert(double.IsNaN(profiler.PresentP99Ms), "New diagnostic session retained stale samples.");
                long first = profiler.BeginFrame(0.01);
                now += 300;
                EndTick(profiler, first);
                now += 700;
                long next = profiler.BeginFrame(0.01);
                Near(profiler.RawTickIntervalMs, 1000.0 / 60, "Default raw tick interval not measured.");
                EndTick(profiler, next);
            }
        }

        private static void TestBackgroundCsv()
        {
            using (BlockingWriter writer = new BlockingWriter())
            using (PerformanceProfiler.AsyncCsvSink sink = new PerformanceProfiler.AsyncCsvSink(writer, 2))
            {
                try
                {
                    Assert(sink.TryEnqueue("first") && writer.Entered.WaitOne(5000), "CSV worker did not start.");
                    Assert(sink.TryEnqueue("second") && sink.TryEnqueue("third"), "Producer blocked behind disk.");
                    Assert(!sink.TryEnqueue("overflow") && sink.DroppedRows == 1, "CSV queue not bounded/honest.");
                    Assert(writer.WriterThread != Thread.CurrentThread.ManagedThreadId, "CSV write ran on frame thread.");
                }
                finally { writer.Release.Set(); }
            }
            using (FailingWriter writer = new FailingWriter())
            using (PerformanceProfiler.AsyncCsvSink sink = new PerformanceProfiler.AsyncCsvSink(writer))
            {
                sink.TryEnqueue("failure");
                sink.Dispose();
                Assert(sink.Error.Contains("test disk failure"), "Background CSV failure hidden.");
            }
        }

        private sealed class BlockingWriter : TextWriter
        {
            internal readonly ManualResetEvent Entered = new ManualResetEvent(false);
            internal readonly ManualResetEvent Release = new ManualResetEvent(false);
            internal int WriterThread;
            public override Encoding Encoding { get { return Encoding.UTF8; } }
            public override void WriteLine(string value)
            {
                WriterThread = Thread.CurrentThread.ManagedThreadId;
                Entered.Set();
                if (!Release.WaitOne(5000)) throw new TimeoutException("Test writer was not released.");
            }
        }

        private sealed class FailingWriter : TextWriter
        {
            public override Encoding Encoding { get { return Encoding.UTF8; } }
            public override void WriteLine(string value) { throw new IOException("test disk failure"); }
        }

#if !PERFORMANCE_ASSET_ISOLATED_TESTS
        private static void TestSameBitmapGpuRevision()
        {
            Exception failure = null;
            Thread thread = new Thread(delegate()
            {
                try
                {
                    using (AssetRevisionSurface surface = new AssetRevisionSurface())
                    {
                        surface.Size = new Size(16, 16);
                        IntPtr handle = surface.Handle;
                        using (DeadSignalOpenGlContext context = new DeadSignalOpenGlContext(surface))
                        {
                            string error;
                            bool ok = context.RunWithCurrent(delegate(DeadSignalOpenGlFunctionLoader loader)
                            {
                                using (NativeAssets assets = NativeAssets.CreateDeferred(new NativeContent(), "", null, false))
                                using (Bitmap target = new Bitmap(8, 8, PixelFormat.Format32bppPArgb))
                                using (ShooterGpuBackend gpu = new ShooterGpuBackend())
                                {
                                    Bitmap source = new Bitmap(8, 8, PixelFormat.Format32bppPArgb);
                                    using (Graphics draw = Graphics.FromImage(source)) draw.Clear(Color.Red);
                                    assets.SetImage("castleStoneTexture", source);
                                    long assetRevision = assets.Revision;
                                    int first = DrawAssetRevisionFrame(loader, gpu, target, source, Color.Red, 1);
                                    // The previous capture is retired before any borrowed pixels change.
                                    using (Graphics draw = Graphics.FromImage(source)) draw.Clear(Color.Blue);
                                    assets.SetImage("castleStoneTexture", source);
                                    Assert(object.ReferenceEquals(source, assets["castleStoneTexture"]) && assets.Revision > assetRevision,
                                        "Same-bitmap update changed ownership or failed to advance the asset revision.");
                                    int second = DrawAssetRevisionFrame(loader, gpu, target, source, Color.Blue, 1);
                                    Assert(second > first, "Same-bitmap update retained the old GPU command revision.");
                                    int third = DrawAssetRevisionFrame(loader, gpu, target, source, Color.Blue, 0);
                                    Assert(third == second, "Unchanged bitmap acquired a new command revision.");
                                    string glError = loader.DrainErrors("Asset revision regression");
                                    Assert(string.IsNullOrEmpty(glError), glError);
                                }
                            }, out error);
                            Assert(ok, "Hidden asset revision GL test failed: " + error);
                        }
                    }
                }
                catch (Exception ex) { failure = ex; }
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            thread.Join();
            if (failure != null) throw new InvalidOperationException("Same-bitmap GPU revision regression failed.", failure);
        }

        private static int DrawAssetRevisionFrame(DeadSignalOpenGlFunctionLoader loader, ShooterGpuBackend gpu,
            Bitmap target, Bitmap source, Color expected, int expectedUploads)
        {
            ShooterCanvas.Capture previous = ShooterCanvas.Active;
            using (ShooterCanvas.Capture capture = new ShooterCanvas.Capture())
            {
                try
                {
                    capture.Register(target);
                    ShooterCanvas.Active = capture;
                    using (ShooterCanvas canvas = ShooterCanvas.FromImage(target))
                        canvas.DrawImageAlpha(source, new RectangleF(0, 0, 8, 8), new RectangleF(0, 0, 8, 8), 1);
                    ShooterCanvas.Active = previous;
                    ShooterGpuFrame recorded = capture.Frames[target];
                    Assert(recorded.Commands.Count == 1 && object.ReferenceEquals(recorded.Commands[0].Image, source),
                        "Revision test did not record the original borrowed bitmap.");
                    gpu.Compose(loader, recorded);
                    Assert(gpu.LastTextureUploads == expectedUploads, "Bitmap update/reuse uploaded an unexpected number of textures.");
                    Assert(ReadAssetRevisionPixel(loader, gpu).ToArgb() == expected.ToArgb(), "GPU retained stale bitmap pixels.");
                    return recorded.Commands[0].Revision;
                }
                finally { ShooterCanvas.Active = previous; }
            }
        }

        private static Color ReadAssetRevisionPixel(DeadSignalOpenGlFunctionLoader loader, ShooterGpuBackend gpu)
        {
            AssetGenFramebuffer gen = loader.GetDelegate<AssetGenFramebuffer>("glGenFramebuffers");
            AssetBindFramebuffer bind = loader.GetDelegate<AssetBindFramebuffer>("glBindFramebuffer");
            AssetAttachTexture attach = loader.GetDelegate<AssetAttachTexture>("glFramebufferTexture2D");
            AssetDeleteFramebuffer delete = loader.GetDelegate<AssetDeleteFramebuffer>("glDeleteFramebuffers");
            AssetReadPixels read = loader.GetDelegate<AssetReadPixels>("glReadPixels");
            int previous;
            glGetIntegerv(0x8CA6, out previous);
            int fbo;
            gen(1, out fbo);
            try
            {
                bind(0x8D40, fbo);
                attach(0x8D40, 0x8CE0, 0x0DE1, gpu.ColorTextureId, 0);
                byte[] pixel = new byte[4];
                read(4, 4, 1, 1, 0x1908, 0x1401, pixel);
                return Color.FromArgb(pixel[3], pixel[0], pixel[1], pixel[2]);
            }
            finally { bind(0x8D40, previous); delete(1, ref fbo); }
        }

        private sealed class AssetRevisionSurface : Control
        {
            protected override CreateParams CreateParams
            {
                get { CreateParams parameters = base.CreateParams; parameters.ClassStyle |= 0x20; return parameters; }
            }
        }

        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate void AssetGenFramebuffer(int count, out int id);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate void AssetDeleteFramebuffer(int count, ref int id);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate void AssetBindFramebuffer(uint target, int id);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate void AssetAttachTexture(uint target, uint attachment, uint textureTarget, int texture, int level);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate void AssetReadPixels(int x, int y, int width, int height, uint format, uint type, byte[] pixels);
        [DllImport("opengl32.dll")] private static extern void glGetIntegerv(uint name, out int value);

        private static void TestRealCanvasRecording()
        {
            ShooterCanvas.Capture previous = ShooterCanvas.Active;
            using (NativeAssets assets = NativeAssets.CreateDeferred(new NativeContent(), "", delegate { return null; }, false))
            using (Bitmap surface = new Bitmap(40, 40))
            using (ShooterCanvas.Capture capture = new ShooterCanvas.Capture())
            {
                try
                {
                    capture.Register(surface);
                    ShooterCanvas.Active = capture;
                    assets.SetImage("textureAtlas", new Bitmap(40, 120, PixelFormat.Format32bppPArgb));
                    assets.SetImage("weaponSheet", new Bitmap(60, 12, PixelFormat.Format32bppPArgb));
                    using (ShooterCanvas canvas = ShooterCanvas.FromImage(surface))
                    {
                        assets.DrawAtlasStrip(canvas, 5, 0.5f, new Rectangle(2, 3, 4, 5), 0.4f);
                        assets.DrawHorizontalFrame(canvas, "weaponSheet", 99, 3, new RectangleF(1.4f, 2.6f, 7.1f, 8.2f), 0.6f);
                        ShooterGpuFrame recorded = canvas.Commands;
                        Assert(recorded.Commands.Count == 2, "Asset draw unexpectedly rasterized external GDI layers.");
                        ShooterGpuCommand atlas = recorded.Commands[0], sprite = recorded.Commands[1];
                        Assert(object.ReferenceEquals(atlas.Image, assets["textureAtlas"]) && atlas.SourceBounds == new RectangleF(15, 10, 1, 10) && atlas.Colors[0].A == 102,
                            "Real GPU atlas crop/alpha differs from GDI.");
                        Assert(object.ReferenceEquals(sprite.Image, assets["weaponSheet"]) && sprite.SourceBounds == new RectangleF(40, 0, 20, 12) && sprite.Colors[0].A == 153 && sprite.Points[0] == new PointF(1, 3),
                            "Real GPU horizontal frame crop/alpha/rounding differs from GDI.");
                    }
                }
                finally { ShooterCanvas.Active = previous; }
            }
        }
#else
        private static void TestCanvasForwarding()
        {
            using (NativeAssets assets = NativeAssets.CreateDeferred(new NativeContent(), "", delegate { return null; }, false))
            using (Bitmap surface = new Bitmap(40, 40))
            using (Graphics cpu = Graphics.FromImage(surface))
            {
                assets.SetImage("textureAtlas", new Bitmap(40, 120, PixelFormat.Format32bppPArgb));
                assets.SetImage("weaponSheet", new Bitmap(60, 12, PixelFormat.Format32bppPArgb));
                ShooterCanvas canvas = new ShooterCanvas(cpu, true);
                Rectangle dest = new Rectangle(2, 3, 4, 5);
                assets.DrawAtlasStrip(canvas, 5, 0.5f, dest, 0.4f);
                Assert(canvas.Source == new RectangleF(15, 10, 1, 10) && canvas.Destination == dest && canvas.Alpha == 0.4f,
                    "GPU atlas forwarding changed crop/destination/alpha.");
                assets.DrawAtlasStrip(canvas, -1, -1, dest, 0.995f);
                Assert(canvas.Source == new RectangleF(0, 0, 1, 10) && canvas.Alpha == 1, "GPU atlas clamp/opaque threshold changed.");
                assets.DrawHorizontalFrame(canvas, "weaponSheet", 99, 3, new RectangleF(1.4f, 2.6f, 7.1f, 8.2f), 0.6f);
                Assert(canvas.Source == new RectangleF(40, 0, 20, 12) && canvas.Destination == new RectangleF(1, 3, 7, 8) && canvas.Alpha == 0.6f,
                    "GPU horizontal frame crop/rounding/alpha changed.");
                canvas.Recording = false;
                assets.DrawAtlasStrip(canvas, 0, 0, dest, 1);
                assets.DrawHorizontalFrame(canvas, "weaponSheet", 0, 3, dest, 1);
                Assert(canvas.Calls == 3, "CPU canvas route recorded GPU commands.");
            }
        }
#endif

        private static void AssertDisposed(Bitmap image)
        {
            bool disposed = false;
            try { image.GetPixel(0, 0); } catch (ArgumentException) { disposed = true; }
            Assert(disposed, "Bitmap was not disposed.");
        }

        private static void Assert(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }

        private static void Near(double actual, double expected, string message)
        {
            Assert(!double.IsNaN(actual) && Math.Abs(actual - expected) < 0.001, message);
        }
    }

#if PERFORMANCE_ASSET_ISOLATED_TESTS
    internal sealed class ShooterCanvas
    {
        internal static int ImageChangeNotifications;
        internal static void NoteChanged(Image image) { if (image != null) Interlocked.Increment(ref ImageChangeNotifications); }
        private readonly Graphics graphics;
        internal bool Recording;
        internal RectangleF Source, Destination;
        internal float Alpha;
        internal int Calls;
        internal ShooterCanvas(Graphics graphics, bool recording) { this.graphics = graphics; Recording = recording; }
        public static implicit operator Graphics(ShooterCanvas canvas) { return canvas.graphics; }
        internal void DrawImageAlpha(Image image, RectangleF destination, RectangleF source, float alpha)
        {
            Source = source; Destination = destination; Alpha = alpha; Calls++;
        }
    }

    // Only for the no-server, in-memory compilation of these three owned source files.
    internal sealed class NativeContent
    {
        public Dictionary<string, string> Assets = new Dictionary<string, string>();
    }
#else
    internal sealed partial class GameForm
    {
        internal static void RunPerformanceAssetSelfTest() { PerformanceAssetTests.Run(); }

        internal static string RunF05MemoryMeasurements(int cycles, bool eagerEquivalent)
        {
            if (cycles < 3 || cycles > 12) throw new ArgumentOutOfRangeException("cycles");
            string previousData = Profile.TestDataDirectory;
            Profile.TestDataDirectory = Path.Combine(Path.GetTempPath(), "dead-signal-f05-isolated-" + Guid.NewGuid().ToString("N"));
            GameForm form = null;
            F05MemoryProbe probe = new F05MemoryProbe();
            try
            {
                F05MemoryProbe.Collect();
                probe.Measure("baseline", "", 0, delegate { }, delegate { return null; });
                probe.Measure("startup_load", "bunker", 0, delegate { form = new GameForm(true); }, delegate { return form.assets; });
                if (form.timer.Enabled || form.audio != null || form.socketClient != null || form.Visible)
                    throw new InvalidOperationException("Memory fixture enabled production runtime activity.");
                probe.Measure("startup_prewarm", "bunker", 0, delegate { form.F05PrewarmCurrentContent("f05_memory_startup"); }, delegate { return form.assets; });
                if (eagerEquivalent)
                {
                    probe.Measure("eager_equivalent", "bunker", 0, delegate { form.F05LoadAllMemoryFixtureAssets(); }, delegate { return form.assets; });
                }
                for (int cycle = 1; cycle <= cycles; cycle++)
                {
                    foreach (string map in new[] { "colditz", "bunker" })
                    {
                        form.selectedMapIndex = map == "bunker" ? 0 : 1;
                        form.deathmatchActive = false;
                        form.menuPage = NativeMenuPage.Main;
                        probe.Retired.Add(new WeakReference(form.assets));
                        probe.Measure("map_switch", map, cycle, delegate { form.LoadContentForCurrentMap(); }, delegate { return form.assets; });
                        if (form.content.MapId != map || form.lastPrewarmReport == null || form.lastPrewarmReport.HasWarnings)
                            throw new InvalidOperationException("Map switch did not complete cleanly: " + map + "; " + form.menuStatus);
                        probe.Measure("combined_first", map, cycle, delegate { form.PrepareDeathmatchArsenal(); }, delegate { return form.assets; });
                        long revision = form.assets.Revision;
                        probe.Measure("combined_repeat_20", map, cycle, delegate
                        {
                            for (int repeat = 0; repeat < 20; repeat++) form.PrepareDeathmatchArsenal();
                        }, delegate { return form.assets; });
                        if (form.assets.Revision != revision || !DeathmatchArsenalAlreadyCombined(form.content))
                            throw new InvalidOperationException("Repeated combined arsenal rebuilt or lost its images.");
                    }
                }
                if (eagerEquivalent)
                {
                    form.selectedMapIndex = 1;
                    probe.Retired.Add(new WeakReference(form.assets));
                    probe.Measure("map_switch_before_eager", "colditz", cycles + 1, delegate { form.LoadContentForCurrentMap(); }, delegate { return form.assets; });
                    probe.Measure("eager_equivalent", "colditz", cycles + 1, delegate { form.F05LoadAllMemoryFixtureAssets(); }, delegate { return form.assets; });
                }
                Dictionary<string, string> footprints = new Dictionary<string, string>();
                foreach (Dictionary<string, object> row in probe.Rows)
                {
                    string stage = (string)row["stage"];
                    if (stage != "map_switch" && stage != "combined_repeat_20") continue;
                    string key = stage + ":" + row["map"];
                    string footprint = row["decoded_asset_mib"] + ":" + row["derived_asset_mib"] + ":" + row["resident_images"];
                    string previous;
                    if (footprints.TryGetValue(key, out previous) && previous != footprint)
                        throw new InvalidOperationException("Repeated operation grew asset residency: " + key);
                    footprints[key] = footprint;
                    if ((int)row["resident_smp_images"] != 0 || (int)row["resident_ui_images"] != 0 || (int)row["retired_asset_owners_alive"] != 0)
                        throw new InvalidOperationException("Normal map/arsenal operation retained deferred or retired assets.");
                }
                probe.Retired.Add(new WeakReference(form.assets));
                form.F05DisposeMemoryFixture();
                form = null;
                probe.Measure("disposed", "", cycles, delegate { }, delegate { return null; });
                foreach (WeakReference retired in probe.Retired)
                    if (retired.IsAlive) throw new InvalidOperationException("Disposed asset owner remained rooted after final collection.");
                Dictionary<string, object> report = new Dictionary<string, object>();
                report["client_root"] = AppDomain.CurrentDomain.BaseDirectory;
                report["cycles"] = cycles;
                report["notes"] = "Unshown GameForm(true), no timer/network/audio/GPU context; actual map and arsenal methods. Peaks sampled every 20ms (lower bounds). Post-GC is a diagnostic retention checkpoint, not normal gameplay. Eager-equivalent uses current decoder and all catalog images, not the old executable.";
                report["rows"] = probe.Rows;
                return new JavaScriptSerializer { MaxJsonLength = int.MaxValue }.Serialize(report);
            }
            finally
            {
                if (form != null) form.F05DisposeMemoryFixture();
                Profile.TestDataDirectory = previousData;
            }
        }

        private void F05LoadAllMemoryFixtureAssets()
        {
            foreach (string key in content.Assets.Keys)
                if (assets[key] == null) throw new InvalidOperationException("Eager-equivalent image missing: " + key);
            string[] files = (string[])typeof(NativeAssets).GetField("InputPromptImageFiles", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static).GetValue(null);
            foreach (string file in files)
                if (assets[Path.GetFileNameWithoutExtension(file)] == null) throw new InvalidOperationException("Eager-equivalent prompt missing: " + file);
        }

        private void F05DisposeMemoryFixture()
        {
            timer.Stop();
            ClearShooterCapture();
            if (assets != null) { assets.Dispose(); assets = null; }
            ClearPinkWeaponSkinCache();
            ClearPlayerSheetFrameCache();
            ClearCastleGeometryCache();
            ClearStaticMapLayerCaches();
            ClearSplitMapCoveredWorldCaches();
            ClearStaticUiLayerCaches();
            frame.Dispose();
            splitViewFrame.Dispose();
            menuHitScratch.Dispose();
            if (minimapStaticFrame != null) minimapStaticFrame.Dispose();
            if (floorFrame != null) floorFrame.Dispose();
            foreach (SolidBrush brush in wallShadeBrushes) brush.Dispose();
            wallSideShadeBrush.Dispose();
            drawCache.Dispose();
            performance.Dispose();
            timer.Dispose();
            Dispose(); // Never Close(): OnFormClosed saves profiles and assumes the live runtime.
        }

    }

    public sealed class PerformanceAssetMemoryDomain : MarshalByRefObject
    {
        public override object InitializeLifetimeService() { return null; }

        public string Run(string expectedRoot, int cycles, bool eagerEquivalent)
        {
            string root = Path.GetFullPath(AppDomain.CurrentDomain.BaseDirectory).TrimEnd(Path.DirectorySeparatorChar);
            if (!string.Equals(root, Path.GetFullPath(expectedRoot).TrimEnd(Path.DirectorySeparatorChar), StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Memory probe must use the requested client asset root.");
            string result = null;
            Exception failure = null;
            Thread ui = new Thread(delegate()
            {
                try { result = GameForm.RunF05MemoryMeasurements(cycles, eagerEquivalent); }
                catch (Exception ex) { failure = ex; }
            });
            ui.SetApartmentState(ApartmentState.STA);
            ui.Start();
            ui.Join();
            if (failure != null) throw new InvalidOperationException("Isolated asset memory probe failed.", failure);
            return result;
        }
    }

    internal sealed class F05MemoryProbe
    {
        internal readonly List<Dictionary<string, object>> Rows = new List<Dictionary<string, object>>();
        internal readonly List<WeakReference> Retired = new List<WeakReference>();
        private static readonly System.Reflection.BindingFlags Fields = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
        private const double MiB = 1048576.0;

        internal static void Collect()
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();
        }

        internal void Measure(string stage, string map, int cycle, Action operation, Func<NativeAssets> assets)
        {
            double elapsed;
            long rawPrivate, rawWorking;
            F05ProcessSampler sampler = new F05ProcessSampler();
            try
            {
                System.Diagnostics.Stopwatch clock = System.Diagnostics.Stopwatch.StartNew();
                operation();
                clock.Stop();
                elapsed = clock.Elapsed.TotalMilliseconds;
                using (System.Diagnostics.Process process = System.Diagnostics.Process.GetCurrentProcess())
                {
                    process.Refresh();
                    rawPrivate = process.PrivateMemorySize64;
                    rawWorking = process.WorkingSet64;
                }
            }
            finally { sampler.Dispose(); }
            Collect();
            Dictionary<string, object> row = new Dictionary<string, object>();
            row["stage"] = stage; row["map"] = map; row["cycle"] = cycle;
            row["operation_ms"] = Math.Round(elapsed, 2);
            row["private_pre_gc_mib"] = Math.Round(rawPrivate / MiB, 2);
            row["working_set_pre_gc_mib"] = Math.Round(rawWorking / MiB, 2);
            using (System.Diagnostics.Process process = System.Diagnostics.Process.GetCurrentProcess())
            {
                process.Refresh();
                row["private_post_gc_mib"] = Math.Round(process.PrivateMemorySize64 / MiB, 2);
                row["working_set_post_gc_mib"] = Math.Round(process.WorkingSet64 / MiB, 2);
            }
            row["sampled_peak_private_mib"] = Math.Round(sampler.PeakPrivate / MiB, 2);
            row["sampled_peak_working_set_mib"] = Math.Round(sampler.PeakWorking / MiB, 2);
            row["managed_post_gc_mib"] = Math.Round(GC.GetTotalMemory(false) / MiB, 2);
            NativeAssets owner = assets();
            long decoded = 0, derived = 0;
            int count = 0, smp = 0, ui = 0;
            if (owner != null)
            {
                Dictionary<string, Bitmap> images = (Dictionary<string, Bitmap>)typeof(NativeAssets).GetField("images", Fields).GetValue(owner);
                foreach (KeyValuePair<string, Bitmap> pair in images)
                {
                    decoded += pair.Value.Width * (long)pair.Value.Height * 4;
                    count++;
                    if (pair.Key.StartsWith("smp", StringComparison.OrdinalIgnoreCase)) smp++;
                    else if (!owner.ShouldPrewarm(pair.Key)) ui++;
                }
                int[] atlas = (int[])typeof(NativeAssets).GetField("textureAtlasPixels", Fields).GetValue(owner);
                if (atlas != null) derived += atlas.LongLength * 4;
                Dictionary<string, Bitmap> frames = (Dictionary<string, Bitmap>)typeof(NativeAssets).GetField("smpFrameCache", Fields).GetValue(owner);
                foreach (Bitmap image in frames.Values) derived += image.Width * (long)image.Height * 4;
            }
            row["decoded_asset_mib"] = Math.Round(decoded / MiB, 3);
            row["derived_asset_mib"] = Math.Round(derived / MiB, 3);
            row["resident_images"] = count; row["resident_smp_images"] = smp; row["resident_ui_images"] = ui;
            int alive = 0;
            foreach (WeakReference retired in Retired) if (retired.IsAlive) alive++;
            row["retired_asset_owners_alive"] = alive;
            Rows.Add(row);
            Console.WriteLine("F05 " + stage + " " + map + " #" + cycle + ": decoded=" + row["decoded_asset_mib"] +
                "MiB private(after GC)=" + row["private_post_gc_mib"] + "MiB peak=" + row["sampled_peak_private_mib"] + "MiB retired-alive=" + alive);
        }
    }

    internal sealed class F05ProcessSampler : IDisposable
    {
        private readonly ManualResetEvent stop = new ManualResetEvent(false);
        private readonly Thread worker;
        internal long PeakPrivate, PeakWorking;

        internal F05ProcessSampler()
        {
            worker = new Thread(delegate()
            {
                using (System.Diagnostics.Process process = System.Diagnostics.Process.GetCurrentProcess())
                {
                    do
                    {
                        process.Refresh();
                        PeakPrivate = Math.Max(PeakPrivate, process.PrivateMemorySize64);
                        PeakWorking = Math.Max(PeakWorking, process.WorkingSet64);
                    } while (!stop.WaitOne(20));
                }
            });
            worker.IsBackground = true;
            worker.Start();
        }

        public void Dispose() { stop.Set(); worker.Join(); stop.Dispose(); }
    }

#endif
}
