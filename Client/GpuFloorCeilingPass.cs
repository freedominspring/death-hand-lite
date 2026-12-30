using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace DeadSignalNative
{
    internal static class GpuFloorCeilingPassProbe
    {
        public static void Run(string buildName)
        {
            string cleanBuild = string.IsNullOrWhiteSpace(buildName) ? "Client" : buildName.Trim();
            string root = AppDomain.CurrentDomain.BaseDirectory;
            string stamp = DateTime.UtcNow.ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture);
            string outputDir = Path.Combine(root, "diagnostics", "gpu_floor_ceiling_pass", "gpu_floor_ceiling_pass_" + SafeName(cleanBuild) + "_" + stamp);
            Directory.CreateDirectory(outputDir);

            NativeContent bunker = NativeContent.Load("bunker");
            NativeContent colditz = NativeContent.Load("colditz");
            Exception failure = null;
            List<GpuFloorValidation> validations = new List<GpuFloorValidation>();

            using (NativeAssets bunkerAssets = NativeAssets.Load(bunker))
            using (NativeAssets colditzAssets = NativeAssets.Load(colditz))
            using (Form form = new Form())
            using (GpuFloorCeilingPassControl control = new GpuFloorCeilingPassControl())
            {
                form.Text = cleanBuild + " GPU Perspective Floors And Ceilings Probe";
                form.StartPosition = FormStartPosition.CenterScreen;
                form.ClientSize = new Size(960, 540);
                control.Dock = DockStyle.Fill;
                form.Controls.Add(control);
                form.Shown += delegate
                {
                    try
                    {
                        Application.DoEvents();
                        validations.Add(control.CaptureFrame(
                            Path.Combine(outputDir, "01_bunker_gpu_floor_ceiling.png"),
                            Path.Combine(outputDir, "02_bunker_cpu_floor_ceiling_reference.png"),
                            bunker,
                            bunkerAssets,
                            new GpuFloorCamera("bunker_start", bunker.PlayerStartX, bunker.PlayerStartY, bunker.PlayerStartAngle, 0.0, Math.PI / 3.0),
                            false,
                            6,
                            12));

                        validations.Add(control.CaptureFrame(
                            Path.Combine(outputDir, "03_bunker_gpu_floor_ceiling_shifted.png"),
                            null,
                            bunker,
                            bunkerAssets,
                            new GpuFloorCamera("bunker_shifted", bunker.PlayerStartX + 0.10, bunker.PlayerStartY + 0.05, bunker.PlayerStartAngle + 0.018, 0.0, Math.PI / 3.0),
                            false,
                            6,
                            12));

                        GpuFloorCamera colditzInterior = CameraForRoom(colditz, "chapel", "colditz_chapel");
                        validations.Add(control.CaptureFrame(
                            Path.Combine(outputDir, "04_colditz_interior_gpu_floor_ceiling.png"),
                            Path.Combine(outputDir, "05_colditz_interior_cpu_floor_ceiling_reference.png"),
                            colditz,
                            colditzAssets,
                            colditzInterior,
                            false,
                            6,
                            12));

                        GpuFloorCamera colditzExterior = CameraForExterior(colditz);
                        validations.Add(control.CaptureFrame(
                            Path.Combine(outputDir, "06_colditz_exterior_gpu_sky_floor.png"),
                            null,
                            colditz,
                            colditzAssets,
                            colditzExterior,
                            true,
                            6,
                            12));

                        form.ClientSize = new Size(1280, 720);
                        Application.DoEvents();
                        validations.Add(control.CaptureSplitFrame(
                            Path.Combine(outputDir, "07_split_screen_gpu_floor_ceiling.png"),
                            bunker,
                            bunkerAssets,
                            new GpuFloorCamera("split_left", bunker.PlayerStartX, bunker.PlayerStartY, bunker.PlayerStartAngle, 0.0, Math.PI / 3.0),
                            new GpuFloorCamera("split_right", bunker.PlayerStartX + 1.25, bunker.PlayerStartY + 0.75, bunker.PlayerStartAngle + 0.35, 0.0, Math.PI / 3.0),
                            false,
                            8,
                            16));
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

            if (failure != null) throw new InvalidOperationException("GPU floor/ceiling pass probe failed.", failure);
            bool allPassed = true;
            for (int i = 0; i < validations.Count; i++)
            {
                if (!validations[i].Passed) allPassed = false;
            }

            string reportPath = Path.Combine(outputDir, "gpu_floor_ceiling_pass_report.md");
            using (StreamWriter writer = new StreamWriter(reportPath, false))
            {
                writer.WriteLine("# GPU Perspective Floors And Ceilings Probe");
                writer.WriteLine();
                writer.WriteLine("Build: `" + cleanBuild + "`");
                writer.WriteLine("Date UTC: `" + DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture) + "`");
                writer.WriteLine();
                writer.WriteLine("This probe renders floors and ceilings as OpenGL screen-space geometry with world-anchored texture coordinates. It avoids the production per-frame CPU floor bitmap path while preserving the existing GDI renderer as the default.");
                writer.WriteLine();
                writer.WriteLine("## Captures");
                writer.WriteLine();
                writer.WriteLine("- `01_bunker_gpu_floor_ceiling.png`");
                writer.WriteLine("- `02_bunker_cpu_floor_ceiling_reference.png`");
                writer.WriteLine("- `03_bunker_gpu_floor_ceiling_shifted.png`");
                writer.WriteLine("- `04_colditz_interior_gpu_floor_ceiling.png`");
                writer.WriteLine("- `05_colditz_interior_cpu_floor_ceiling_reference.png`");
                writer.WriteLine("- `06_colditz_exterior_gpu_sky_floor.png`");
                writer.WriteLine("- `07_split_screen_gpu_floor_ceiling.png`");
                writer.WriteLine();
                writer.WriteLine("## Validation");
                writer.WriteLine();
                writer.WriteLine("| Capture | Map | Floor quads | Ceiling quads | Sky pixels | Textures | GPU ms | CPU ref ms | Mean delta | Max delta | Result |");
                writer.WriteLine("|---|---|---:|---:|---:|---:|---:|---:|---:|---:|---|");
                for (int i = 0; i < validations.Count; i++)
                {
                    GpuFloorValidation v = validations[i];
                    writer.WriteLine("| `" + v.CaptureName + "` | `" + v.MapId + "` | " +
                        v.FloorQuads.ToString(CultureInfo.InvariantCulture) + " | " +
                        v.CeilingQuads.ToString(CultureInfo.InvariantCulture) + " | " +
                        v.SkyPixels.ToString(CultureInfo.InvariantCulture) + " | " +
                        v.UniqueTextures.ToString(CultureInfo.InvariantCulture) + " | " +
                        v.GpuRenderMs.ToString("0.00", CultureInfo.InvariantCulture) + " | " +
                        v.CpuReferenceMs.ToString("0.00", CultureInfo.InvariantCulture) + " | " +
                        v.MeanDelta.ToString("0.00", CultureInfo.InvariantCulture) + " | " +
                        v.MaxDelta.ToString("0.00", CultureInfo.InvariantCulture) + " | " +
                        (v.Passed ? "pass" : "fail") + " |");
                }
                writer.WriteLine();
                writer.WriteLine("## Live Test Overlay");
                writer.WriteLine();
                writer.WriteLine("Set `DEAD_SIGNAL_GPU_FLOOR_TEST=1` before launching the client and choose `Experimental GPU` to show a compact live floor/ceiling preview. The real game frame still uses the existing renderer until later GPU prompts complete the world pass.");
            }

            Console.WriteLine("GPU floor/ceiling pass probe complete.");
            Console.WriteLine("Folder: " + outputDir);
            Console.WriteLine("Report: " + reportPath);
            for (int i = 0; i < validations.Count; i++)
            {
                GpuFloorValidation v = validations[i];
                Console.WriteLine(v.CaptureName +
                    " passed=" + v.Passed.ToString(CultureInfo.InvariantCulture) +
                    " floor=" + v.FloorQuads.ToString(CultureInfo.InvariantCulture) +
                    " ceiling=" + v.CeilingQuads.ToString(CultureInfo.InvariantCulture) +
                    " sky=" + v.SkyPixels.ToString(CultureInfo.InvariantCulture) +
                    " textures=" + v.UniqueTextures.ToString(CultureInfo.InvariantCulture) +
                    " gpuMs=" + v.GpuRenderMs.ToString("0.00", CultureInfo.InvariantCulture) +
                    " cpuMs=" + v.CpuReferenceMs.ToString("0.00", CultureInfo.InvariantCulture) +
                    " meanDelta=" + v.MeanDelta.ToString("0.00", CultureInfo.InvariantCulture) +
                    " maxDelta=" + v.MaxDelta.ToString("0.00", CultureInfo.InvariantCulture));
            }
            if (!allPassed) throw new InvalidOperationException("GPU floor/ceiling validation failed. See report: " + reportPath);
        }

        private static GpuFloorCamera CameraForRoom(NativeContent content, string id, string name)
        {
            for (int i = 0; i < content.Rooms.Count; i++)
            {
                RoomDef room = content.Rooms[i];
                if (!string.Equals(room.Id, id, StringComparison.OrdinalIgnoreCase)) continue;
                return new GpuFloorCamera(name, room.X + room.W * 0.52, room.Y + room.H * 0.58, -Math.PI / 2.0, 0.0, Math.PI / 3.0);
            }
            return new GpuFloorCamera(name, content.PlayerStartX, content.PlayerStartY, content.PlayerStartAngle, 0.0, Math.PI / 3.0);
        }

        private static GpuFloorCamera CameraForExterior(NativeContent content)
        {
            for (int i = 0; i < content.Rooms.Count; i++)
            {
                RoomDef room = content.Rooms[i];
                if (!room.Exterior) continue;
                return new GpuFloorCamera("colditz_exterior", room.X + room.W * 0.52, room.Y + room.H * 0.50, -Math.PI / 2.0, -18.0, Math.PI / 3.0);
            }
            return new GpuFloorCamera("colditz_exterior", content.PlayerStartX, content.PlayerStartY, content.PlayerStartAngle, -18.0, Math.PI / 3.0);
        }

        private static string SafeName(string value)
        {
            foreach (char c in Path.GetInvalidFileNameChars()) value = value.Replace(c, '_');
            return value.Replace(' ', '_');
        }
    }

    internal sealed class GpuFloorCeilingPassControl : Control
    {
        private NativeContent content;
        private NativeAssets assets;
        private string loadedMapId = "";
        private bool ownsAssets;
        private IntPtr deviceContext = IntPtr.Zero;
        private IntPtr renderContext = IntPtr.Zero;
        private bool initialized;
        private bool initializationFailed;
        private int textureId;
        private bool textureUploaded;
        private int textureWidth;
        private int textureHeight;

        public GpuFloorCeilingPassControl()
        {
            SetStyle(ControlStyles.Opaque | ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint, true);
            BackColor = Color.Black;
            TabStop = false;
        }

        public static GpuFloorCeilingPassControl CreateOverlayControl()
        {
            GpuFloorCeilingPassControl control = new GpuFloorCeilingPassControl();
            control.Enabled = false;
            return control;
        }

        public bool RenderOverlay(DeadSignalFrameScene scene)
        {
            string mapId = scene != null && !string.IsNullOrWhiteSpace(scene.MapId) ? scene.MapId : "bunker";
            EnsureContent(mapId, null, null);
            GpuFloorCamera camera = CameraFromScene(scene);
            if (IsDisposed || !IsHandleCreated || Width <= 0 || Height <= 0) return false;
            if (!EnsureOpenGl()) return false;
            if (!wglMakeCurrent(deviceContext, renderContext)) return false;
            GpuFloorScene floorScene = GpuFloorScene.Build(content, camera, Width, Height, false, 6, 12);
            Stopwatch sw = Stopwatch.StartNew();
            RenderScenes(new[] { new GpuFloorViewportScene(floorScene, 0, 0) }, false);
            sw.Stop();
            bool swapped = SwapBuffers(deviceContext);
            wglMakeCurrent(IntPtr.Zero, IntPtr.Zero);
            return swapped;
        }

        public GpuFloorValidation CaptureFrame(string gpuPath, string cpuReferencePath, NativeContent mapContent, NativeAssets mapAssets, GpuFloorCamera camera, bool night, int rowStep, int colStep)
        {
            EnsureContent(mapContent.MapId, mapContent, mapAssets);
            if (!IsHandleCreated) CreateControl();
            if (!EnsureOpenGl()) throw new InvalidOperationException("OpenGL context could not be created for GPU floor/ceiling pass.");
            if (!wglMakeCurrent(deviceContext, renderContext)) throw new InvalidOperationException("OpenGL context could not be made current.");
            EnsureTexture(false);
            GpuFloorScene scene = GpuFloorScene.Build(content, camera, Width, Height, night, rowStep, colStep);
            Stopwatch gpuClock = Stopwatch.StartNew();
            RenderScenes(new[] { new GpuFloorViewportScene(scene, 0, 0) }, false);
            gpuClock.Stop();
            Bitmap gpu = ReadPixels();
            bool swapped = SwapBuffers(deviceContext);
            wglMakeCurrent(IntPtr.Zero, IntPtr.Zero);
            if (!swapped) throw new InvalidOperationException("OpenGL floor/ceiling pass could not swap buffers.");
            gpu.Save(gpuPath, ImageFormat.Png);

            Stopwatch cpuClock = Stopwatch.StartNew();
            Bitmap reference = GpuFloorReferenceRenderer.Render(scene, assets);
            cpuClock.Stop();
            GpuFloorImageDelta delta = GpuFloorImageDelta.Compare(gpu, reference);
            if (!string.IsNullOrEmpty(cpuReferencePath)) reference.Save(cpuReferencePath, ImageFormat.Png);
            GpuFloorValidation validation = GpuFloorValidation.FromScene(Path.GetFileName(gpuPath), scene, gpuClock.Elapsed.TotalMilliseconds, cpuClock.Elapsed.TotalMilliseconds, delta.Mean, delta.Max);
            reference.Dispose();
            gpu.Dispose();
            return validation;
        }

        public GpuFloorValidation CaptureSplitFrame(string gpuPath, NativeContent mapContent, NativeAssets mapAssets, GpuFloorCamera left, GpuFloorCamera right, bool night, int rowStep, int colStep)
        {
            EnsureContent(mapContent.MapId, mapContent, mapAssets);
            if (!IsHandleCreated) CreateControl();
            if (!EnsureOpenGl()) throw new InvalidOperationException("OpenGL context could not be created for split GPU floor/ceiling pass.");
            if (!wglMakeCurrent(deviceContext, renderContext)) throw new InvalidOperationException("OpenGL context could not be made current.");
            EnsureTexture(false);
            int half = Math.Max(1, Width / 2);
            GpuFloorScene leftScene = GpuFloorScene.Build(content, left, half, Height, night, rowStep, colStep);
            GpuFloorScene rightScene = GpuFloorScene.Build(content, right, Width - half, Height, night, rowStep, colStep);
            Stopwatch gpuClock = Stopwatch.StartNew();
            RenderScenes(new[] { new GpuFloorViewportScene(leftScene, 0, 0), new GpuFloorViewportScene(rightScene, half, 0) }, true);
            gpuClock.Stop();
            Bitmap gpu = ReadPixels();
            bool swapped = SwapBuffers(deviceContext);
            wglMakeCurrent(IntPtr.Zero, IntPtr.Zero);
            if (!swapped) throw new InvalidOperationException("OpenGL split floor/ceiling pass could not swap buffers.");
            gpu.Save(gpuPath, ImageFormat.Png);
            int floor = leftScene.FloorQuads + rightScene.FloorQuads;
            int ceiling = leftScene.CeilingQuads + rightScene.CeilingQuads;
            int sky = leftScene.SkyPixels + rightScene.SkyPixels;
            int textures = Math.Max(leftScene.UniqueTextureCount, rightScene.UniqueTextureCount);
            bool passed = floor > 500 && ceiling > 200 && textures >= 3 && gpuClock.Elapsed.TotalMilliseconds < 120.0;
            gpu.Dispose();
            return new GpuFloorValidation(Path.GetFileName(gpuPath), mapContent.MapId, floor, ceiling, sky, textures, gpuClock.Elapsed.TotalMilliseconds, 0.0, 0.0, 0.0, passed);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            RenderOverlay(null);
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
        }

        protected override void OnHandleDestroyed(EventArgs e)
        {
            ReleaseOpenGl();
            base.OnHandleDestroyed(e);
        }

        protected override void Dispose(bool disposing)
        {
            ReleaseOpenGl();
            if (ownsAssets && assets != null) assets.Dispose();
            base.Dispose(disposing);
        }

        private void EnsureContent(string mapId, NativeContent suppliedContent, NativeAssets suppliedAssets)
        {
            string id = string.Equals(mapId, "colditz", StringComparison.OrdinalIgnoreCase) ? "colditz" : "bunker";
            bool supplied = suppliedContent != null && suppliedAssets != null;
            if (content != null && assets != null && string.Equals(loadedMapId, id, StringComparison.OrdinalIgnoreCase))
            {
                if (supplied && object.ReferenceEquals(content, suppliedContent) && object.ReferenceEquals(assets, suppliedAssets)) return;
                if (!supplied) return;
            }
            if (ownsAssets && assets != null) assets.Dispose();
            content = suppliedContent ?? NativeContent.Load(id);
            assets = suppliedAssets ?? NativeAssets.Load(content);
            ownsAssets = !supplied;
            loadedMapId = id;
            textureUploaded = false;
        }

        private GpuFloorCamera CameraFromScene(DeadSignalFrameScene scene)
        {
            if (scene != null && scene.Cameras != null && scene.Cameras.Length > 0 && scene.Cameras[0] != null)
            {
                FrameSceneCamera cam = scene.Cameras[0];
                return new GpuFloorCamera("live", cam.X, cam.Y, cam.Yaw, cam.Pitch, cam.Fov > 0.01 ? cam.Fov : Math.PI / 3.0);
            }
            return new GpuFloorCamera("overlay", content.PlayerStartX, content.PlayerStartY, content.PlayerStartAngle, 0.0, Math.PI / 3.0);
        }

        private void RenderScenes(GpuFloorViewportScene[] scenes, bool divider)
        {
            EnsureTexture(false);
            glViewport(0, 0, Math.Max(1, Width), Math.Max(1, Height));
            glDisable(GL_DEPTH_TEST);
            glMatrixMode(GL_PROJECTION);
            glLoadIdentity();
            glOrtho(0.0, Width, Height, 0.0, -1.0, 1.0);
            glMatrixMode(GL_MODELVIEW);
            glLoadIdentity();
            glClearColor(0.010f, 0.012f, 0.014f, 1.0f);
            glClear(GL_COLOR_BUFFER_BIT);
            for (int i = 0; i < scenes.Length; i++)
            {
                DrawSceneBackground(scenes[i]);
            }
            if (assets != null && assets.Has("textureAtlas"))
            {
                glEnable(GL_TEXTURE_2D);
                glBindTexture(GL_TEXTURE_2D, textureId);
                glTexParameteri(GL_TEXTURE_2D, GL_TEXTURE_MIN_FILTER, GL_NEAREST);
                glTexParameteri(GL_TEXTURE_2D, GL_TEXTURE_MAG_FILTER, GL_NEAREST);
                DrawSceneQuadArrays(scenes);
                glDisable(GL_TEXTURE_2D);
            }
            if (divider && scenes.Length > 1)
            {
                glDisable(GL_TEXTURE_2D);
                DrawSolidRect(scenes[1].OffsetX - 2, 0, 4, Height, Color.FromArgb(222, 196, 136), Color.FromArgb(112, 83, 42));
            }
            glColor4f(1f, 1f, 1f, 1f);
        }

        private void DrawSceneBackground(GpuFloorViewportScene viewport)
        {
            GpuFloorScene scene = viewport.Scene;
            int ox = viewport.OffsetX;
            int oy = viewport.OffsetY;
            DrawSolidRect(ox, oy, scene.Width, Math.Max(1, scene.Horizon), scene.SkyTop, scene.SkyBottom);
            DrawSolidRect(ox, oy + scene.Horizon, scene.Width, Math.Max(1, scene.Height - scene.Horizon), scene.FloorTop, scene.FloorBottom);
        }

        private void DrawSceneQuadArrays(GpuFloorViewportScene[] scenes)
        {
            int quadCount = 0;
            for (int s = 0; s < scenes.Length; s++)
            {
                GpuFloorScene scene = scenes[s].Scene;
                for (int i = 0; i < scene.Quads.Count; i++)
                {
                    GpuFloorQuad q = scene.Quads[i];
                    RectangleF tex = assets.TextureAtlasRect(q.Texture);
                    if (tex == RectangleF.Empty || textureWidth <= 0 || textureHeight <= 0) continue;
                    quadCount++;
                }
            }

            if (quadCount <= 0) return;
            int vertexCount = quadCount * 4;
            float[] xy = new float[vertexCount * 2];
            float[] uv = new float[vertexCount * 2];
            float[] color = new float[vertexCount * 4];
            int vi = 0;
            for (int s = 0; s < scenes.Length; s++)
            {
                GpuFloorViewportScene viewport = scenes[s];
                GpuFloorScene scene = viewport.Scene;
                for (int i = 0; i < scene.Quads.Count; i++)
                {
                    GpuFloorQuad q = scene.Quads[i];
                    RectangleF tex = assets.TextureAtlasRect(q.Texture);
                    if (tex == RectangleF.Empty || textureWidth <= 0 || textureHeight <= 0) continue;
                    float shade = (float)q.Shade;
                    AddQuadVertex(xy, uv, color, ref vi, viewport.OffsetX + q.X0, viewport.OffsetY + q.Y0, tex, q.U00, q.V00, shade);
                    AddQuadVertex(xy, uv, color, ref vi, viewport.OffsetX + q.X1, viewport.OffsetY + q.Y0, tex, q.U10, q.V10, shade);
                    AddQuadVertex(xy, uv, color, ref vi, viewport.OffsetX + q.X1, viewport.OffsetY + q.Y1, tex, q.U11, q.V11, shade);
                    AddQuadVertex(xy, uv, color, ref vi, viewport.OffsetX + q.X0, viewport.OffsetY + q.Y1, tex, q.U01, q.V01, shade);
                }
            }

            GCHandle xyHandle = GCHandle.Alloc(xy, GCHandleType.Pinned);
            GCHandle uvHandle = GCHandle.Alloc(uv, GCHandleType.Pinned);
            GCHandle colorHandle = GCHandle.Alloc(color, GCHandleType.Pinned);
            try
            {
                glEnableClientState(GL_VERTEX_ARRAY);
                glEnableClientState(GL_TEXTURE_COORD_ARRAY);
                glEnableClientState(GL_COLOR_ARRAY);
                glVertexPointer(2, GL_FLOAT, 0, xyHandle.AddrOfPinnedObject());
                glTexCoordPointer(2, GL_FLOAT, 0, uvHandle.AddrOfPinnedObject());
                glColorPointer(4, GL_FLOAT, 0, colorHandle.AddrOfPinnedObject());
                glDrawArrays(GL_QUADS, 0, vertexCount);
            }
            finally
            {
                glDisableClientState(GL_COLOR_ARRAY);
                glDisableClientState(GL_TEXTURE_COORD_ARRAY);
                glDisableClientState(GL_VERTEX_ARRAY);
                xyHandle.Free();
                uvHandle.Free();
                colorHandle.Free();
            }
        }

        private void AddQuadVertex(float[] xy, float[] uv, float[] color, ref int vertexIndex, float x, float y, RectangleF tex, double u, double v, float shade)
        {
            int xyIndex = vertexIndex * 2;
            int colorIndex = vertexIndex * 4;
            xy[xyIndex] = x;
            xy[xyIndex + 1] = y;
            uv[xyIndex] = (float)((tex.X + PositiveFraction(u) * tex.Width) / textureWidth);
            uv[xyIndex + 1] = (float)((tex.Y + PositiveFraction(v) * tex.Height) / textureHeight);
            color[colorIndex] = shade;
            color[colorIndex + 1] = shade;
            color[colorIndex + 2] = shade;
            color[colorIndex + 3] = 1f;
            vertexIndex++;
        }

        private static void DrawSolidRect(float x, float y, float w, float h, Color top, Color bottom)
        {
            if (w <= 0 || h <= 0) return;
            glDisable(GL_TEXTURE_2D);
            glBegin(GL_QUADS);
            glColor4f(top.R / 255f, top.G / 255f, top.B / 255f, top.A / 255f);
            glVertex2f(x, y);
            glVertex2f(x + w, y);
            glColor4f(bottom.R / 255f, bottom.G / 255f, bottom.B / 255f, bottom.A / 255f);
            glVertex2f(x + w, y + h);
            glVertex2f(x, y + h);
            glEnd();
            glColor4f(1f, 1f, 1f, 1f);
        }

        private void EnsureTexture(bool linear)
        {
            if (textureUploaded) return;
            Bitmap atlas = assets == null ? null : assets["textureAtlas"];
            if (atlas == null) return;
            textureWidth = atlas.Width;
            textureHeight = atlas.Height;
            byte[] rgba = BitmapToRgba(atlas);
            int[] textures = new int[1];
            glGenTextures(1, textures);
            textureId = textures[0];
            glBindTexture(GL_TEXTURE_2D, textureId);
            glTexParameteri(GL_TEXTURE_2D, GL_TEXTURE_MIN_FILTER, linear ? GL_LINEAR : GL_NEAREST);
            glTexParameteri(GL_TEXTURE_2D, GL_TEXTURE_MAG_FILTER, linear ? GL_LINEAR : GL_NEAREST);
            glTexParameteri(GL_TEXTURE_2D, GL_TEXTURE_WRAP_S, GL_CLAMP);
            glTexParameteri(GL_TEXTURE_2D, GL_TEXTURE_WRAP_T, GL_CLAMP);
            glTexImage2D(GL_TEXTURE_2D, 0, (int)GL_RGBA, textureWidth, textureHeight, 0, GL_RGBA, GL_UNSIGNED_BYTE, rgba);
            textureUploaded = true;
        }

        private static byte[] BitmapToRgba(Bitmap bitmap)
        {
            Rectangle rect = new Rectangle(0, 0, bitmap.Width, bitmap.Height);
            BitmapData data = null;
            try
            {
                data = bitmap.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
                int stridePixels = Math.Abs(data.Stride) / 4;
                int[] pixels = new int[stridePixels * bitmap.Height];
                for (int y = 0; y < bitmap.Height; y++)
                {
                    IntPtr source = data.Stride >= 0 ? IntPtr.Add(data.Scan0, y * data.Stride) : IntPtr.Add(data.Scan0, (bitmap.Height - 1 - y) * -data.Stride);
                    Marshal.Copy(source, pixels, y * stridePixels, bitmap.Width);
                }
                byte[] rgba = new byte[bitmap.Width * bitmap.Height * 4];
                int o = 0;
                for (int y = 0; y < bitmap.Height; y++)
                {
                    int row = y * stridePixels;
                    for (int x = 0; x < bitmap.Width; x++)
                    {
                        int argb = pixels[row + x];
                        rgba[o++] = (byte)((argb >> 16) & 255);
                        rgba[o++] = (byte)((argb >> 8) & 255);
                        rgba[o++] = (byte)(argb & 255);
                        rgba[o++] = (byte)((argb >> 24) & 255);
                    }
                }
                return rgba;
            }
            finally
            {
                if (data != null) bitmap.UnlockBits(data);
            }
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
                    IntPtr target = data.Stride >= 0 ? IntPtr.Add(data.Scan0, y * data.Stride) : IntPtr.Add(data.Scan0, (height - 1 - y) * -data.Stride);
                    Marshal.Copy(pixels, y * stridePixels, target, width);
                }
            }
            finally
            {
                if (data != null) bitmap.UnlockBits(data);
            }
            return bitmap;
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
            textureUploaded = false;
            textureId = 0;
        }

        private static double PositiveFraction(double value)
        {
            double f = value - Math.Floor(value);
            return f < 0.0 ? f + 1.0 : f;
        }

        private const int PFD_TYPE_RGBA = 0;
        private const int PFD_MAIN_PLANE = 0;
        private const uint PFD_DRAW_TO_WINDOW = 0x00000004;
        private const uint PFD_SUPPORT_OPENGL = 0x00000020;
        private const uint PFD_DOUBLEBUFFER = 0x00000001;
        private const uint GL_COLOR_BUFFER_BIT = 0x00004000;
        private const uint GL_DEPTH_TEST = 0x0B71;
        private const uint GL_TEXTURE_2D = 0x0DE1;
        private const uint GL_QUADS = 0x0007;
        private const uint GL_PROJECTION = 0x1701;
        private const uint GL_MODELVIEW = 0x1700;
        private const uint GL_RGBA = 0x1908;
        private const uint GL_UNSIGNED_BYTE = 0x1401;
        private const uint GL_FLOAT = 0x1406;
        private const uint GL_VERTEX_ARRAY = 0x8074;
        private const uint GL_COLOR_ARRAY = 0x8076;
        private const uint GL_TEXTURE_COORD_ARRAY = 0x8078;
        private const uint GL_TEXTURE_MIN_FILTER = 0x2801;
        private const uint GL_TEXTURE_MAG_FILTER = 0x2800;
        private const uint GL_TEXTURE_WRAP_S = 0x2802;
        private const uint GL_TEXTURE_WRAP_T = 0x2803;
        private const int GL_NEAREST = 0x2600;
        private const int GL_LINEAR = 0x2601;
        private const int GL_CLAMP = 0x2900;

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
            public sbyte iLayerType;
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
                pfd.cDepthBits = 0;
                pfd.cStencilBits = 0;
                pfd.iLayerType = PFD_MAIN_PLANE;
                return pfd;
            }
        }

        [DllImport("user32.dll")] private static extern IntPtr GetDC(IntPtr hWnd);
        [DllImport("user32.dll")] private static extern int ReleaseDC(IntPtr hWnd, IntPtr hDc);
        [DllImport("gdi32.dll", SetLastError = true)] private static extern int ChoosePixelFormat(IntPtr hdc, ref PIXELFORMATDESCRIPTOR ppfd);
        [DllImport("gdi32.dll", SetLastError = true)] private static extern bool SetPixelFormat(IntPtr hdc, int iPixelFormat, ref PIXELFORMATDESCRIPTOR ppfd);
        [DllImport("gdi32.dll")] private static extern bool SwapBuffers(IntPtr hdc);
        [DllImport("opengl32.dll")] private static extern IntPtr wglCreateContext(IntPtr hdc);
        [DllImport("opengl32.dll")] private static extern bool wglMakeCurrent(IntPtr hdc, IntPtr hglrc);
        [DllImport("opengl32.dll")] private static extern bool wglDeleteContext(IntPtr hglrc);
        [DllImport("opengl32.dll")] private static extern void glViewport(int x, int y, int width, int height);
        [DllImport("opengl32.dll")] private static extern void glClearColor(float red, float green, float blue, float alpha);
        [DllImport("opengl32.dll")] private static extern void glClear(uint mask);
        [DllImport("opengl32.dll")] private static extern void glDisable(uint cap);
        [DllImport("opengl32.dll")] private static extern void glEnable(uint cap);
        [DllImport("opengl32.dll")] private static extern void glMatrixMode(uint mode);
        [DllImport("opengl32.dll")] private static extern void glLoadIdentity();
        [DllImport("opengl32.dll")] private static extern void glOrtho(double left, double right, double bottom, double top, double nearVal, double farVal);
        [DllImport("opengl32.dll")] private static extern void glBegin(uint mode);
        [DllImport("opengl32.dll")] private static extern void glEnd();
        [DllImport("opengl32.dll")] private static extern void glVertex2f(float x, float y);
        [DllImport("opengl32.dll")] private static extern void glTexCoord2f(float s, float t);
        [DllImport("opengl32.dll")] private static extern void glColor4f(float red, float green, float blue, float alpha);
        [DllImport("opengl32.dll")] private static extern void glEnableClientState(uint array);
        [DllImport("opengl32.dll")] private static extern void glDisableClientState(uint array);
        [DllImport("opengl32.dll")] private static extern void glVertexPointer(int size, uint type, int stride, IntPtr pointer);
        [DllImport("opengl32.dll")] private static extern void glTexCoordPointer(int size, uint type, int stride, IntPtr pointer);
        [DllImport("opengl32.dll")] private static extern void glColorPointer(int size, uint type, int stride, IntPtr pointer);
        [DllImport("opengl32.dll")] private static extern void glDrawArrays(uint mode, int first, int count);
        [DllImport("opengl32.dll")] private static extern void glGenTextures(int n, int[] textures);
        [DllImport("opengl32.dll")] private static extern void glBindTexture(uint target, int texture);
        [DllImport("opengl32.dll")] private static extern void glTexParameteri(uint target, uint pname, int param);
        [DllImport("opengl32.dll")] private static extern void glTexImage2D(uint target, int level, int internalformat, int width, int height, int border, uint format, uint type, byte[] pixels);
        [DllImport("opengl32.dll")] private static extern void glReadPixels(int x, int y, int width, int height, uint format, uint type, byte[] pixels);
    }

    internal sealed class GpuFloorCamera
    {
        public readonly string Name;
        public readonly double X;
        public readonly double Y;
        public readonly double Yaw;
        public readonly double Pitch;
        public readonly double Fov;

        public GpuFloorCamera(string name, double x, double y, double yaw, double pitch, double fov)
        {
            Name = name ?? "";
            X = x;
            Y = y;
            Yaw = yaw;
            Pitch = pitch;
            Fov = fov <= 0.01 ? Math.PI / 3.0 : fov;
        }
    }

    internal sealed class GpuFloorViewportScene
    {
        public readonly GpuFloorScene Scene;
        public readonly int OffsetX;
        public readonly int OffsetY;

        public GpuFloorViewportScene(GpuFloorScene scene, int offsetX, int offsetY)
        {
            Scene = scene;
            OffsetX = offsetX;
            OffsetY = offsetY;
        }
    }

    internal sealed class GpuFloorScene
    {
        public readonly NativeContent Content;
        public readonly GpuFloorCamera Camera;
        public readonly int Width;
        public readonly int Height;
        public readonly int Horizon;
        public readonly bool Night;
        public readonly List<GpuFloorQuad> Quads;
        public readonly Color SkyTop;
        public readonly Color SkyBottom;
        public readonly Color FloorTop;
        public readonly Color FloorBottom;
        public readonly int SkyPixels;
        public readonly int FloorQuads;
        public readonly int CeilingQuads;
        public readonly int UniqueTextureCount;

        private GpuFloorScene(NativeContent content, GpuFloorCamera camera, int width, int height, int horizon, bool night, List<GpuFloorQuad> quads, Color skyTop, Color skyBottom, Color floorTop, Color floorBottom, int skyPixels, int floorQuads, int ceilingQuads, int uniqueTextureCount)
        {
            Content = content;
            Camera = camera;
            Width = width;
            Height = height;
            Horizon = horizon;
            Night = night;
            Quads = quads;
            SkyTop = skyTop;
            SkyBottom = skyBottom;
            FloorTop = floorTop;
            FloorBottom = floorBottom;
            SkyPixels = skyPixels;
            FloorQuads = floorQuads;
            CeilingQuads = ceilingQuads;
            UniqueTextureCount = uniqueTextureCount;
        }

        public static GpuFloorScene Build(NativeContent content, GpuFloorCamera camera, int width, int height, bool night, int rowStep, int colStep)
        {
            int w = Math.Max(1, width);
            int h = Math.Max(1, height);
            int horizon = Math.Max(8, Math.Min(h - 8, (int)Math.Round(h / 2.0 + camera.Pitch)));
            RoomDef cameraRoom = RoomAt(content, camera.X, camera.Y);
            bool cameraExterior = cameraRoom != null && cameraRoom.Exterior;
            Color skyTop = cameraExterior ? Color.FromArgb(night ? 18 : 78, night ? 24 : 130, night ? 44 : 176) : cameraRoom.CeilA;
            Color skyBottom = cameraExterior ? Color.FromArgb(night ? 34 : 169, night ? 48 : 185, night ? 75 : 181) : cameraRoom.CeilB;
            Color floorTop = cameraRoom.FloorA;
            Color floorBottom = cameraRoom.FloorB;
            List<GpuFloorQuad> quads = new List<GpuFloorQuad>(Math.Max(128, (w / Math.Max(1, colStep)) * (h / Math.Max(1, rowStep)) / 2));
            HashSet<int> textures = new HashSet<int>();
            int floorCount = 0;
            int ceilingCount = 0;
            int skyPixels = cameraExterior ? w * horizon : 0;
            rowStep = Math.Max(1, rowStep);
            colStep = Math.Max(1, colStep);
            for (int y = 0; y < h; y += rowStep)
            {
                int y1 = Math.Min(h, y + rowStep);
                double midY = (y + y1) * 0.5;
                bool floorRow = midY > horizon + 1.0;
                bool ceilingRow = midY < horizon - 1.0;
                if (!floorRow && !ceilingRow) continue;
                for (int x = 0; x < w; x += colStep)
                {
                    int x1 = Math.Min(w, x + colStep);
                    GpuFloorWorldPoint c = WorldAt(camera, w, h, horizon, (x + x1) * 0.5, midY, floorRow);
                    int cellX = FastFloor(c.X);
                    int cellY = FastFloor(c.Y);
                    RoomDef room = RoomAtCell(content, cellX, cellY);
                    if (room == null) continue;
                    bool exterior = room.Exterior;
                    int texture;
                    double shade;
                    if (floorRow)
                    {
                        texture = FloorTextureForCell(room, cellX, cellY, night);
                        shade = exterior ? 0.86 : Clamp(1.12 - c.Distance / 26.0, 0.30, 0.96);
                        floorCount++;
                    }
                    else
                    {
                        if (!cameraExterior)
                        {
                            room = cameraRoom;
                            exterior = false;
                        }
                        if (exterior)
                        {
                            skyPixels += (x1 - x) * (y1 - y);
                            continue;
                        }
                        texture = CeilingTextureForCell(room, cellX, cellY);
                        if (texture < 0) continue;
                        shade = Clamp(0.88 - c.Distance / 32.0, 0.22, 0.78);
                        ceilingCount++;
                    }

                    GpuFloorWorldPoint p00 = WorldAt(camera, w, h, horizon, x, y, floorRow);
                    GpuFloorWorldPoint p10 = WorldAt(camera, w, h, horizon, x1, y, floorRow);
                    GpuFloorWorldPoint p11 = WorldAt(camera, w, h, horizon, x1, y1, floorRow);
                    GpuFloorWorldPoint p01 = WorldAt(camera, w, h, horizon, x, y1, floorRow);
                    quads.Add(new GpuFloorQuad(x, y, x1, y1, texture, p00.X * 0.72, p00.Y * 0.72, p10.X * 0.72, p10.Y * 0.72, p11.X * 0.72, p11.Y * 0.72, p01.X * 0.72, p01.Y * 0.72, shade, floorRow));
                    textures.Add(texture);
                }
            }
            return new GpuFloorScene(content, camera, w, h, horizon, night, quads, skyTop, skyBottom, floorTop, floorBottom, skyPixels, floorCount, ceilingCount, textures.Count);
        }

        public int TextureAtPixel(int sx, int sy, out bool floorRow, out bool sky)
        {
            floorRow = sy > Horizon + 1;
            sky = false;
            bool ceilingRow = sy < Horizon - 1;
            if (!floorRow && !ceilingRow) return -1;
            GpuFloorWorldPoint p = WorldAt(Camera, Width, Height, Horizon, sx + 0.5, sy + 0.5, floorRow);
            int cellX = FastFloor(p.X);
            int cellY = FastFloor(p.Y);
            RoomDef room = RoomAtCell(Content, cellX, cellY);
            if (room == null) return -1;
            if (floorRow) return FloorTextureForCell(room, cellX, cellY, Night);
            RoomDef cameraRoom = RoomAt(Content, Camera.X, Camera.Y);
            if (cameraRoom != null && !cameraRoom.Exterior) return CeilingTextureForCell(cameraRoom, cellX, cellY);
            if (room.Exterior)
            {
                sky = true;
                return -1;
            }
            return CeilingTextureForCell(room, cellX, cellY);
        }

        public int TextureForWorldPoint(double worldX, double worldY, bool floorRow, out bool sky)
        {
            sky = false;
            int cellX = FastFloor(worldX);
            int cellY = FastFloor(worldY);
            RoomDef room = RoomAtCell(Content, cellX, cellY);
            if (room == null) return -1;
            if (floorRow) return FloorTextureForCell(room, cellX, cellY, Night);
            RoomDef cameraRoom = RoomAt(Content, Camera.X, Camera.Y);
            if (cameraRoom != null && !cameraRoom.Exterior) return CeilingTextureForCell(cameraRoom, cellX, cellY);
            if (room.Exterior)
            {
                sky = true;
                return -1;
            }
            return CeilingTextureForCell(room, cellX, cellY);
        }

        public static GpuFloorWorldPoint WorldAt(GpuFloorCamera camera, int width, int height, int horizon, double sx, double sy, bool floorRow)
        {
            double leftAngle = camera.Yaw - camera.Fov / 2.0;
            double rightAngle = camera.Yaw + camera.Fov / 2.0;
            double leftX = Math.Cos(leftAngle);
            double leftY = Math.Sin(leftAngle);
            double rightX = Math.Cos(rightAngle);
            double rightY = Math.Sin(rightAngle);
            double planeOffset = floorRow ? sy - horizon : horizon - sy;
            double rowDistance = (height * 0.52) / Math.Max(1.0, planeOffset);
            double t = Clamp(sx / Math.Max(1.0, width), 0.0, 1.0);
            double rayX = leftX + (rightX - leftX) * t;
            double rayY = leftY + (rightY - leftY) * t;
            return new GpuFloorWorldPoint(camera.X + rowDistance * rayX, camera.Y + rowDistance * rayY, rowDistance);
        }

        private static RoomDef RoomAt(NativeContent content, double x, double y)
        {
            for (int i = 0; i < content.Rooms.Count; i++)
            {
                RoomDef room = content.Rooms[i];
                if (x >= room.X && x < room.X + room.W && y >= room.Y && y < room.Y + room.H) return room;
            }
            return content.Rooms.Count > 0 ? content.Rooms[0] : new RoomDef();
        }

        private static RoomDef RoomAtCell(NativeContent content, int x, int y)
        {
            double px = x + 0.5;
            double py = y + 0.5;
            for (int i = 0; i < content.Rooms.Count; i++)
            {
                RoomDef room = content.Rooms[i];
                if (px >= room.X && px < room.X + room.W && py >= room.Y && py < room.Y + room.H) return room;
            }
            return content.Rooms.Count > 0 ? content.Rooms[0] : null;
        }

        private static int FloorTextureForCell(RoomDef room, int x, int y, bool night)
        {
            int baseIndex = room.Exterior && night ? room.FloorNightTex : room.FloorTex;
            if (baseIndex < 0) baseIndex = room.FloorTex;
            double chance = room.Id == "core" ? 0.34 : room.Id == "archive" ? 0.58 : 0.48;
            return TextureVariantForCell(baseIndex, x, y, 13.0 + room.X * 0.17 + room.Y * 0.11, chance);
        }

        private static int CeilingTextureForCell(RoomDef room, int x, int y)
        {
            if (room == null || room.Exterior) return -1;
            int baseIndex = room.WallTex >= 0 ? room.WallTex : room.FloorTex;
            double chance = room.Id == "attic" ? 0.62 : room.Id == "chapel" ? 0.42 : 0.32;
            return TextureVariantForCell(baseIndex, x, y, 41.0 + room.X * 0.23 + room.Y * 0.19, chance);
        }

        private static int TextureVariantForCell(int baseIndex, int x, int y, double salt, double chance)
        {
            if (baseIndex < 0 || baseIndex >= 16) return baseIndex;
            double hash = Math.Sin(x * 127.1 + y * 311.7 + salt * 74.7) * 43758.5453;
            hash -= Math.Floor(hash);
            return hash < chance ? baseIndex + 16 : baseIndex;
        }

        private static int FastFloor(double value)
        {
            int i = (int)value;
            return value < i ? i - 1 : i;
        }

        private static double Clamp(double value, double min, double max)
        {
            if (value < min) return min;
            if (value > max) return max;
            return value;
        }
    }

    internal struct GpuFloorWorldPoint
    {
        public readonly double X;
        public readonly double Y;
        public readonly double Distance;

        public GpuFloorWorldPoint(double x, double y, double distance)
        {
            X = x;
            Y = y;
            Distance = distance;
        }
    }

    internal sealed class GpuFloorQuad
    {
        public readonly float X0;
        public readonly float Y0;
        public readonly float X1;
        public readonly float Y1;
        public readonly int Texture;
        public readonly double U00;
        public readonly double V00;
        public readonly double U10;
        public readonly double V10;
        public readonly double U11;
        public readonly double V11;
        public readonly double U01;
        public readonly double V01;
        public readonly double Shade;
        public readonly bool Floor;

        public GpuFloorQuad(float x0, float y0, float x1, float y1, int texture, double u00, double v00, double u10, double v10, double u11, double v11, double u01, double v01, double shade, bool floor)
        {
            X0 = x0;
            Y0 = y0;
            X1 = x1;
            Y1 = y1;
            Texture = texture;
            U00 = u00;
            V00 = v00;
            U10 = u10;
            V10 = v10;
            U11 = u11;
            V11 = v11;
            U01 = u01;
            V01 = v01;
            Shade = shade;
            Floor = floor;
        }
    }

    internal static class GpuFloorReferenceRenderer
    {
        public static Bitmap Render(GpuFloorScene scene, NativeAssets assets)
        {
            Bitmap bitmap = new Bitmap(scene.Width, scene.Height, PixelFormat.Format32bppArgb);
            int[] pixels = new int[scene.Width * scene.Height];
            for (int y = 0; y < scene.Height; y++)
            {
                double bgT = y < scene.Horizon ? y / (double)Math.Max(1, scene.Horizon) : (y - scene.Horizon) / (double)Math.Max(1, scene.Height - scene.Horizon);
                int bg = y < scene.Horizon ? BlendArgb(scene.SkyTop.ToArgb(), scene.SkyBottom.ToArgb(), bgT) : BlendArgb(scene.FloorTop.ToArgb(), scene.FloorBottom.ToArgb(), bgT);
                int row = y * scene.Width;
                for (int x = 0; x < scene.Width; x++) pixels[row + x] = bg;
            }
            for (int y = 0; y < scene.Height; y++)
            {
                bool floorRow;
                bool sky;
                for (int x = 0; x < scene.Width; x++)
                {
                    int tex = scene.TextureAtPixel(x, y, out floorRow, out sky);
                    if (tex < 0 || sky) continue;
                    GpuFloorWorldPoint p = GpuFloorScene.WorldAt(scene.Camera, scene.Width, scene.Height, scene.Horizon, x + 0.5, y + 0.5, floorRow);
                    int sample = assets.SampleAtlasTiledArgb(tex, p.X, p.Y, floorRow ? 0.72 : 0.68);
                    if (sample == 0) continue;
                    double shade = floorRow ? Clamp(1.12 - p.Distance / 26.0, 0.30, 0.96) : Clamp(0.88 - p.Distance / 32.0, 0.22, 0.78);
                    pixels[y * scene.Width + x] = ShadeArgb(sample, shade);
                }
            }
            BitmapData data = null;
            try
            {
                data = bitmap.LockBits(new Rectangle(0, 0, scene.Width, scene.Height), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
                int stridePixels = Math.Abs(data.Stride) / 4;
                for (int y = 0; y < scene.Height; y++)
                {
                    IntPtr target = data.Stride >= 0 ? IntPtr.Add(data.Scan0, y * data.Stride) : IntPtr.Add(data.Scan0, (scene.Height - 1 - y) * -data.Stride);
                    Marshal.Copy(pixels, y * scene.Width, target, scene.Width);
                }
            }
            finally
            {
                if (data != null) bitmap.UnlockBits(data);
            }
            return bitmap;
        }

        private static int ShadeArgb(int argb, double shade)
        {
            int r = (int)Clamp(((argb >> 16) & 255) * shade, 0.0, 255.0);
            int g = (int)Clamp(((argb >> 8) & 255) * shade, 0.0, 255.0);
            int b = (int)Clamp((argb & 255) * shade, 0.0, 255.0);
            return unchecked((int)0xff000000) | (r << 16) | (g << 8) | b;
        }

        private static int BlendArgb(int a, int b, double amount)
        {
            amount = Clamp(amount, 0.0, 1.0);
            double inv = 1.0 - amount;
            int r = (int)Clamp(((a >> 16) & 255) * inv + ((b >> 16) & 255) * amount, 0.0, 255.0);
            int g = (int)Clamp(((a >> 8) & 255) * inv + ((b >> 8) & 255) * amount, 0.0, 255.0);
            int blue = (int)Clamp((a & 255) * inv + (b & 255) * amount, 0.0, 255.0);
            return unchecked((int)0xff000000) | (r << 16) | (g << 8) | blue;
        }

        private static double Clamp(double value, double min, double max)
        {
            if (value < min) return min;
            if (value > max) return max;
            return value;
        }
    }

    internal sealed class GpuFloorValidation
    {
        public readonly string CaptureName;
        public readonly string MapId;
        public readonly int FloorQuads;
        public readonly int CeilingQuads;
        public readonly int SkyPixels;
        public readonly int UniqueTextures;
        public readonly double GpuRenderMs;
        public readonly double CpuReferenceMs;
        public readonly double MeanDelta;
        public readonly double MaxDelta;
        public readonly bool Passed;

        public GpuFloorValidation(string captureName, string mapId, int floorQuads, int ceilingQuads, int skyPixels, int uniqueTextures, double gpuRenderMs, double cpuReferenceMs, double meanDelta, double maxDelta, bool passed)
        {
            CaptureName = captureName ?? "";
            MapId = mapId ?? "";
            FloorQuads = floorQuads;
            CeilingQuads = ceilingQuads;
            SkyPixels = skyPixels;
            UniqueTextures = uniqueTextures;
            GpuRenderMs = gpuRenderMs;
            CpuReferenceMs = cpuReferenceMs;
            MeanDelta = meanDelta;
            MaxDelta = maxDelta;
            Passed = passed;
        }

        public static GpuFloorValidation FromScene(string captureName, GpuFloorScene scene, double gpuMs, double cpuMs, double meanDelta, double maxDelta)
        {
            bool hasFloors = scene.FloorQuads > 500;
            bool hasCeilingsOrSky = scene.CeilingQuads > 150 || scene.SkyPixels > scene.Width * 20;
            bool enoughTextures = scene.UniqueTextureCount >= 2;
            bool closeEnough = meanDelta < 42.0 && maxDelta < 252.0;
            bool fasterThanCpu = cpuMs <= 0.0 || gpuMs < cpuMs;
            bool passed = hasFloors && hasCeilingsOrSky && enoughTextures && closeEnough && fasterThanCpu;
            return new GpuFloorValidation(captureName, scene.Content.MapId, scene.FloorQuads, scene.CeilingQuads, scene.SkyPixels, scene.UniqueTextureCount, gpuMs, cpuMs, meanDelta, maxDelta, passed);
        }
    }

    internal sealed class GpuFloorImageDelta
    {
        public readonly double Mean;
        public readonly double Max;

        public GpuFloorImageDelta(double mean, double max)
        {
            Mean = mean;
            Max = max;
        }

        public static GpuFloorImageDelta Compare(Bitmap a, Bitmap b)
        {
            if (a == null || b == null || a.Width != b.Width || a.Height != b.Height) return new GpuFloorImageDelta(999.0, 999.0);
            double total = 0.0;
            double max = 0.0;
            int count = 0;
            for (int y = 0; y < a.Height; y += 2)
            {
                for (int x = 0; x < a.Width; x += 2)
                {
                    Color ca = a.GetPixel(x, y);
                    Color cb = b.GetPixel(x, y);
                    double d = (Math.Abs(ca.R - cb.R) + Math.Abs(ca.G - cb.G) + Math.Abs(ca.B - cb.B)) / 3.0;
                    total += d;
                    if (d > max) max = d;
                    count++;
                }
            }
            return new GpuFloorImageDelta(count == 0 ? 999.0 : total / count, max);
        }
    }
}
