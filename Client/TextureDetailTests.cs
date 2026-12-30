using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Web.Script.Serialization;

namespace DeadSignalNative
{
    internal sealed partial class GameForm
    {
        internal static void RunTextureDetailSelfTest()
        {
            string previous = Profile.TestDataDirectory;
            Profile.TestDataDirectory = Path.Combine(Path.GetTempPath(), "dead-signal-texture-" + Guid.NewGuid().ToString("N"));
            string output = Path.Combine(Directory.GetCurrentDirectory(), "outputs", "diagnostics", "texture_detail", ClientEdition);
            Directory.CreateDirectory(output);
            var results = new List<object>();
            try {
                foreach (string map in new[] { "bunker", "colditz" })
                using (var form = new GameForm(true, new Profile { Username = "TextureTest", ProfileId = "texture-test" }))
                using (var surface = new ShooterFloorTestSurface()) {
                    form.selectedMapIndex = map == "bunker" ? 0 : 1;
                    form.LoadContentForCurrentMap(); form.ResetRun();
                    form.running = true; form.paused = false; form.gameOver = false;
                    form.audio.Enabled = false; form.currentRunId = "";
                    form.ApplyRendererMode(DeadSignalRendererSettings.ExperimentalGpu, false);
                    surface.Size = new Size(BaseRenderWidth, BaseRenderHeight); IntPtr handle = surface.Handle;
                    using (var context = new DeadSignalOpenGlContext(surface)) {
                        string error;
                        bool ok = context.RunWithCurrent(delegate(DeadSignalOpenGlFunctionLoader loader) {
                            using (var gpu = new ShooterGpuBackend()) {
                                // First use must draw detail without allocating the old floor FBO.
                                form.CheckTextureFloorOracle(loader, gpu, output, map);
                                RequireShooterFloor(ShooterFloorPass.DetailTestCounters(loader)[1] == 0,
                                    "Detailed floor allocated an intermediate render target.");
                                form.profile.TextureResolution = "low";
                                form.RenderFrame();
                                int detailBefore = ShooterFloorPass.DetailTestCounters(loader)[0];
                                gpu.Compose(loader, form.shooterDirectFrame.Commands);
                                RequireShooterFloor(ShooterFloorPass.DetailTestCounters(loader)[0] == detailBefore,
                                    "Low-quality preset unexpectedly used the detailed floor.");
                                form.profile.TextureResolution = "medium";
                                foreach (bool split in new[] { false, true }) {
                                    form.splitScreenActive = split;
                                    if (split) {
                                        form.splitSecondProfile = new Profile { Username = "TextureTwo", ProfileId = "texture-two" };
                                        form.splitSecondPlayer = new SplitScreenPlayerState { Username = "TextureTwo", ProfileId = "texture-two",
                                            Weapons = Weapon.CreateLoadout(form.content) };
                                        form.ResetRun(); form.running = true;
                                        form.splitSecondPlayer.Angle += 1.1;
                                    }
                                    form.wave = 8; form.spawnLeft = 0; form.pendingWave = 0;
                                    for (int i = form.zombies.Count; i < 16; i++) form.SpawnZombie();
                                    form.profile.TextureResolution = "medium";
                                    double startAngle = form.playerAngle;
                                    var oldTimes = new List<double>(); var detailTimes = new List<double>();
                                    int uploads = 0;
                                    int[] warmFloor = null;
                                    for (int i = 0; i < 72; i++) {
                                        // Reverse order each pair to reduce warmup/order bias.
                                        for (int j = 0; j < 2; j++) {
                                            bool detail = (i + j) % 2 == 0;
                                            form.shooterLegacyFloorSampling = !detail;
                                            form.playerAngle = startAngle + Math.Sin(i * .031) * .43;
                                            var watch = Stopwatch.StartNew();
                                            form.RenderFrame();
                                            RequireShooterFloor(form.shooterDirectFrame != null && form.shooterDirectFrame.Ready,
                                                "Texture test lost the production GPU frame.");
                                            gpu.Compose(loader, form.shooterDirectFrame.Commands);
                                            TextureGlFinish(); // Test-only GPU completion; never in gameplay.
                                            watch.Stop();
                                            if (i >= 12) {
                                                (detail ? detailTimes : oldTimes).Add(watch.Elapsed.TotalMilliseconds);
                                                uploads += gpu.LastTextureUploads;
                                            }
                                            if (i == 11 && j == 1) warmFloor = ShooterFloorPass.TestCounters(loader);
                                            if (i == 71) using (Bitmap image = TextureReadGpu(loader, gpu))
                                                image.Save(Path.Combine(output, map + (split ? "_split_" : "_solo_")
                                                    + (detail ? "detail" : "legacy") + ".png"));
                                        }
                                    }
                                    oldTimes.Sort(); detailTimes.Sort();
                                    int[] finalFloor = ShooterFloorPass.TestCounters(loader);
                                    int floorUploads = finalFloor[0] + finalFloor[1] - warmFloor[0] - warmFloor[1];
                                    var row = new Dictionary<string, object> {
                                        { "map", map }, { "split", split }, { "samplesPerPath", detailTimes.Count },
                                        { "legacyMedianMs", oldTimes[oldTimes.Count / 2] },
                                        { "detailMedianMs", detailTimes[detailTimes.Count / 2] },
                                        { "legacyP95Ms", oldTimes[(int)(oldTimes.Count * .95)] },
                                        { "detailP95Ms", detailTimes[(int)(detailTimes.Count * .95)] },
                                        { "steadyBitmapUploads", uploads }, { "gpuCacheBytes", gpu.CachedTextureBytes },
                                        { "steadyFloorUploads", floorUploads },
                                        { "renderer", context.Status.Renderer }, { "version", context.Status.Version }
                                    };
                                    results.Add(row);
                                    Console.WriteLine(map + (split ? "/split" : "/solo") + " completed GPU record+render A/B: legacy median="
                                        + ((double)row["legacyMedianMs"]).ToString("F2") + "ms p95="
                                        + ((double)row["legacyP95Ms"]).ToString("F2") + "ms; detail median="
                                        + ((double)row["detailMedianMs"]).ToString("F2") + "ms p95="
                                        + ((double)row["detailP95Ms"]).ToString("F2") + "ms; bitmap uploads=" + uploads);
                                    RequireShooterFloor(floorUploads == 0, "Warm moving views uploaded floor map/atlas.");
                                    form.ClearShooterCapture();
                                }
                                string glError = loader.DrainErrors("Texture detail");
                                RequireShooterFloor(string.IsNullOrEmpty(glError), glError);
                            }
                            RequireShooterFloor(ShooterFloorPass.TestCounters(loader)[3] == 0, "Floor context resources retained.");
                        }, out error);
                        RequireShooterFloor(ok, "Texture detail GPU failed: " + error);
                    }
                    form.ClearShooterCapture();
                }
                File.WriteAllText(Path.Combine(output, "results.json"), new JavaScriptSerializer().Serialize(results));
                Console.WriteLine("Texture detail PASS: native floor/ceiling oracle, split cameras, warm floor uploads=0, no extra detail target. " + output);
            } finally { Profile.TestDataDirectory = previous; ShooterCanvas.Active = null; }
        }

        private void CheckTextureFloorOracle(DeadSignalOpenGlFunctionLoader loader, ShooterGpuBackend gpu, string output, string map)
        {
            using (var reference = new Bitmap(RenderWidth, RenderHeight, PixelFormat.Format32bppPArgb))
            using (var target = new Bitmap(RenderWidth, RenderHeight, PixelFormat.Format32bppPArgb)) {
                foreach (bool interior in new[] { false, true })
                foreach (int pose in new[] { 0, 1, 2 }) {
                    RoomDef room = null;
                    foreach (RoomDef candidate in content.Rooms)
                        if (candidate.Exterior != interior) { room = candidate; break; }
                    if (room == null) continue;
                    profile.TextureResolution = pose == 0 ? "medium" : pose == 1 ? "high" : "ultra";
                    renderCameraX = room.X + room.W * .5; renderCameraY = room.Y + room.H * .5;
                    renderCameraX += pose * .071; renderCameraY -= pose * .043;
                    playerAngle = .37 + pose * .83; dayTime = pose * 65; combatTime = pose * .7;
                    int horizon = RenderHeight / 2 + 17 + pose * 29;
                    using (var transform = new System.Drawing.Drawing2D.Matrix()) {
                    if (pose == 2) transform.RotateAt(3.5f, new PointF(RenderWidth * .5f, RenderHeight * .5f));
                    ConfigurePerformanceViewportFloorBuffers(RenderWidth, RenderHeight);
                    floorFrameReady = false;
                    using (var draw = ShooterCanvas.FromImage(reference)) {
                        draw.Clear(Color.Magenta); draw.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.Half;
                        draw.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.NearestNeighbor;
                        draw.Transform = transform;
                        DrawPerspectiveFloor(draw, horizon);
                    }
                    using (var capture = new ShooterCanvas.Capture()) {
                        capture.Register(target); ShooterCanvas.Active = capture;
                        try {
                            using (var draw = ShooterCanvas.FromImage(target)) {
                                draw.Clear(Color.Magenta);
                                draw.Transform = transform;
                                RequireShooterFloor(CaptureShooterFloor(draw, horizon), "Native floor did not capture.");
                            }
                            gpu.Compose(loader, capture.Frames[target]);
                        } finally { ShooterCanvas.Active = null; }
                        using (Bitmap actual = TextureReadGpu(loader, gpu)) {
                            double mean, bad; CompareShooterImages(reference, actual, out mean, out bad);
                            Console.WriteLine(map + (interior ? "/interior" : "/exterior")
                                + "/" + pose + " native floor oracle delta=" + mean.ToString("F3") + " bad=" + bad.ToString("P3"));
                            RequireShooterFloor(mean < .6 && bad < .005, "Native-resolution floor changed projection/lighting or sky masking.");
                            actual.Save(Path.Combine(output, map + (interior ? "_ceiling" : "_floor") + "_" + pose + "_oracle.png"));
                        }
                    }
                    }
                }
                ApplyTextureResolution("medium", false);
            }
        }

        private static Bitmap TextureReadGpu(DeadSignalOpenGlFunctionLoader loader, ShooterGpuBackend gpu)
        {
            TextureGen gen = loader.GetDelegate<TextureGen>("glGenFramebuffers");
            TextureBind bind = loader.GetDelegate<TextureBind>("glBindFramebuffer");
            TextureAttach attach = loader.GetDelegate<TextureAttach>("glFramebufferTexture2D");
            TextureDelete delete = loader.GetDelegate<TextureDelete>("glDeleteFramebuffers");
            TextureRead read = loader.GetDelegate<TextureRead>("glReadPixels");
            int old; TextureGetInteger(0x8CA6, out old); int fbo; gen(1, out fbo);
            Bitmap image = new Bitmap(gpu.Width, gpu.Height, PixelFormat.Format32bppPArgb);
            try {
                bind(0x8D40, fbo); attach(0x8D40, 0x8CE0, 0x0DE1, gpu.ColorTextureId, 0);
                int[] pixels = new int[gpu.Width * gpu.Height];
                read(0, 0, gpu.Width, gpu.Height, 0x80E1, 0x1401, pixels);
                BitmapData data = image.LockBits(new Rectangle(0, 0, image.Width, image.Height), ImageLockMode.WriteOnly, PixelFormat.Format32bppPArgb);
                try { for (int y = 0; y < image.Height; y++) Marshal.Copy(pixels, (image.Height - 1 - y) * image.Width,
                    IntPtr.Add(data.Scan0, y * data.Stride), image.Width); }
                finally { image.UnlockBits(data); }
                return image;
            } catch { image.Dispose(); throw; }
            finally { bind(0x8D40, old); delete(1, ref fbo); }
        }

        [DllImport("opengl32.dll", EntryPoint = "glFinish")] private static extern void TextureGlFinish();
        [DllImport("opengl32.dll", EntryPoint = "glGetIntegerv")] private static extern void TextureGetInteger(uint name, out int value);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate void TextureGen(int n, out int id);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate void TextureBind(uint target, int id);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate void TextureAttach(uint target, uint attachment, uint textureTarget, int texture, int level);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate void TextureDelete(int n, ref int id);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate void TextureRead(int x, int y, int w, int h, uint format, uint type, int[] pixels);
    }
}
