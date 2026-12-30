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
    internal static class GpuColditzCastlePassProbe
    {
        public static void Run(string buildName)
        {
            string cleanBuild = string.IsNullOrWhiteSpace(buildName) ? "Client" : buildName.Trim();
            string root = AppDomain.CurrentDomain.BaseDirectory;
            string stamp = DateTime.UtcNow.ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture);
            string outputDir = Path.Combine(root, "diagnostics", "gpu_colditz_castle_pass", "gpu_colditz_castle_pass_" + SafeName(cleanBuild) + "_" + stamp);
            Directory.CreateDirectory(outputDir);

            NativeContent content = NativeContent.Load("colditz");
            Exception failure = null;
            List<GpuCastleValidation> validations = new List<GpuCastleValidation>();
            using (NativeAssets assets = NativeAssets.Load(content))
            using (Form form = new Form())
            using (GpuColditzCastlePassControl control = new GpuColditzCastlePassControl(content, assets))
            {
                form.Text = cleanBuild + " GPU Colditz Castle Mesh Probe";
                form.StartPosition = FormStartPosition.CenterScreen;
                form.ClientSize = new Size(1280, 720);
                control.Dock = DockStyle.Fill;
                form.Controls.Add(control);
                form.Shown += delegate
                {
                    try
                    {
                        Application.DoEvents();
                        validations.Add(control.CaptureFrame(Path.Combine(outputDir, "01_colditz_castle_mesh_courtyard.png"), GpuCastleProbeScenario.CourtyardBase));
                        validations.Add(control.CaptureFrame(Path.Combine(outputDir, "02_colditz_castle_mesh_shifted_camera.png"), GpuCastleProbeScenario.ShiftedCamera));
                        validations.Add(control.CaptureFrame(Path.Combine(outputDir, "03_colditz_castle_mesh_lod_culling.png"), GpuCastleProbeScenario.LodAndCulling));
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

            if (failure != null) throw new InvalidOperationException("GPU Colditz castle mesh probe failed.", failure);
            if (validations.Count != 3) throw new InvalidOperationException("GPU Colditz castle mesh probe did not produce validation data.");

            double scaleError = Math.Abs(validations[0].MainGateScaleFactor - validations[1].MainGateScaleFactor);
            double relativeScaleError = scaleError / Math.Max(1.0, Math.Abs(validations[0].MainGateScaleFactor));
            bool allPassed = relativeScaleError <= 0.045;
            for (int i = 0; i < validations.Count; i++)
            {
                validations[i].RelativeScaleError = relativeScaleError;
                if (!validations[i].Passed) allPassed = false;
            }

            string reportPath = Path.Combine(outputDir, "gpu_colditz_castle_pass_report.md");
            using (StreamWriter writer = new StreamWriter(reportPath, false))
            {
                writer.WriteLine("# GPU Colditz Castle Mesh Pass Probe");
                writer.WriteLine();
                writer.WriteLine("Build: `" + cleanBuild + "`");
                writer.WriteLine("Date UTC: `" + DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture) + "`");
                writer.WriteLine();
                writer.WriteLine("This probe replaces the camera-dependent Colditz scenic castle layer with stable world-space mesh segments for the experimental GPU path. Wall, roof, tower, parapet, and arch faces are real textured quads/boxes, then culled and simplified by distance before rendering.");
                writer.WriteLine();
                writer.WriteLine("## Captures");
                writer.WriteLine();
                for (int i = 0; i < validations.Count; i++) writer.WriteLine("- `" + Path.GetFileName(validations[i].CapturePath) + "`");
                writer.WriteLine();
                writer.WriteLine("## Validation");
                writer.WriteLine();
                writer.WriteLine("| Capture | Scenario | Meshes | Visible | Culled | LOD0 | LOD1 | LOD2 | Textured | Gate scale | Scale drift | GPU ms | Result |");
                writer.WriteLine("|---|---|---:|---:|---:|---:|---:|---:|---|---:|---:|---:|---|");
                for (int i = 0; i < validations.Count; i++)
                {
                    GpuCastleValidation v = validations[i];
                    writer.WriteLine("| `" + Path.GetFileName(v.CapturePath) + "` | `" + v.Scenario + "` | " +
                        v.Meshes.ToString(CultureInfo.InvariantCulture) + " | " +
                        v.VisibleMeshes.ToString(CultureInfo.InvariantCulture) + " | " +
                        v.CulledMeshes.ToString(CultureInfo.InvariantCulture) + " | " +
                        v.Lod0Meshes.ToString(CultureInfo.InvariantCulture) + " | " +
                        v.Lod1Meshes.ToString(CultureInfo.InvariantCulture) + " | " +
                        v.Lod2Meshes.ToString(CultureInfo.InvariantCulture) + " | " +
                        (v.RequiredTexturesOk ? "pass" : "fail") + " | " +
                        v.MainGateScaleFactor.ToString("0.000", CultureInfo.InvariantCulture) + " | " +
                        (v.RelativeScaleError * 100.0).ToString("0.00", CultureInfo.InvariantCulture) + "% | " +
                        v.GpuMs.ToString("0.00", CultureInfo.InvariantCulture) + " | " +
                        (v.Passed ? "pass" : "fail") + " |");
                }
                writer.WriteLine();
                writer.WriteLine("## Live Test Overlay");
                writer.WriteLine();
                writer.WriteLine("Set `DEAD_SIGNAL_GPU_CASTLE_TEST=1` before launching the client and choose `Experimental GPU` to show a compact Colditz castle mesh preview. Production gameplay still uses the current renderer until the later combined GPU world pass is complete.");
            }

            Console.WriteLine("GPU Colditz castle mesh pass probe complete.");
            Console.WriteLine("Folder: " + outputDir);
            Console.WriteLine("Report: " + reportPath);
            for (int i = 0; i < validations.Count; i++)
            {
                GpuCastleValidation v = validations[i];
                Console.WriteLine(Path.GetFileName(v.CapturePath) +
                    " passed=" + v.Passed.ToString(CultureInfo.InvariantCulture) +
                    " visible=" + v.VisibleMeshes.ToString(CultureInfo.InvariantCulture) +
                    " culled=" + v.CulledMeshes.ToString(CultureInfo.InvariantCulture) +
                    " lod0=" + v.Lod0Meshes.ToString(CultureInfo.InvariantCulture) +
                    " lod1=" + v.Lod1Meshes.ToString(CultureInfo.InvariantCulture) +
                    " lod2=" + v.Lod2Meshes.ToString(CultureInfo.InvariantCulture) +
                    " scale=" + v.MainGateScaleFactor.ToString("0.000", CultureInfo.InvariantCulture) +
                    " gpuMs=" + v.GpuMs.ToString("0.00", CultureInfo.InvariantCulture));
            }
            if (!allPassed) throw new InvalidOperationException("GPU Colditz castle mesh validation failed. See report: " + reportPath);
        }

        private static string SafeName(string value)
        {
            foreach (char c in Path.GetInvalidFileNameChars()) value = value.Replace(c, '_');
            return value.Replace(' ', '_');
        }
    }

    internal enum GpuCastleProbeScenario
    {
        CourtyardBase,
        ShiftedCamera,
        LodAndCulling,
        Overlay
    }

    internal sealed class GpuColditzCastlePassControl : Control
    {
        private const int TextureCell = 256;
        private const double NearPlane = 0.55;
        private const double FarPlane = 115.0;
        private readonly NativeContent content;
        private readonly NativeAssets assets;
        private readonly bool ownsAssets;
        private Bitmap castleAtlas;
        private IntPtr deviceContext = IntPtr.Zero;
        private IntPtr renderContext = IntPtr.Zero;
        private bool initialized;
        private bool initializationFailed;
        private int textureId;
        private bool textureUploaded;
        private GpuCastleScene lastScene;

        public GpuColditzCastlePassControl()
            : this(NativeContent.Load("colditz"), null, true)
        {
        }

        public GpuColditzCastlePassControl(NativeContent content, NativeAssets assets)
            : this(content, assets, false)
        {
        }

        private GpuColditzCastlePassControl(NativeContent content, NativeAssets assets, bool ownAssets)
        {
            this.content = content ?? NativeContent.Load("colditz");
            if (assets == null)
            {
                this.assets = NativeAssets.Load(this.content);
                ownsAssets = true;
            }
            else
            {
                this.assets = assets;
                ownsAssets = ownAssets;
            }
            SetStyle(ControlStyles.Opaque | ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint, true);
            BackColor = Color.Black;
            TabStop = false;
            BuildTextureAtlas();
        }

        public static GpuColditzCastlePassControl CreateOverlayControl()
        {
            GpuColditzCastlePassControl control = new GpuColditzCastlePassControl();
            control.Enabled = false;
            return control;
        }

        public bool RenderOverlay(DeadSignalFrameScene scene)
        {
            if (scene != null && !string.Equals(scene.MapId, "colditz", StringComparison.OrdinalIgnoreCase)) return false;
            if (IsDisposed || !IsHandleCreated || Width <= 0 || Height <= 0) return false;
            if (!EnsureOpenGl()) return false;
            if (!wglMakeCurrent(deviceContext, renderContext)) return false;
            GpuCastleScene castleScene = GpuCastleScene.Build(CameraFromScene(scene), Width, Height, GpuCastleProbeScenario.Overlay);
            RenderScene(castleScene);
            bool swapped = SwapBuffers(deviceContext);
            wglMakeCurrent(IntPtr.Zero, IntPtr.Zero);
            return swapped;
        }

        public GpuCastleValidation CaptureFrame(string path, GpuCastleProbeScenario scenario)
        {
            if (!IsHandleCreated) CreateControl();
            if (!EnsureOpenGl()) throw new InvalidOperationException("OpenGL context could not be created for GPU Colditz castle mesh pass.");
            if (!wglMakeCurrent(deviceContext, renderContext)) throw new InvalidOperationException("OpenGL context could not be made current.");
            GpuCastleCamera camera = CameraForScenario(scenario);
            GpuCastleScene scene = GpuCastleScene.Build(camera, Width, Height, scenario);
            Stopwatch clock = Stopwatch.StartNew();
            RenderScene(scene);
            clock.Stop();
            Bitmap bitmap = ReadPixels();
            bool swapped = SwapBuffers(deviceContext);
            wglMakeCurrent(IntPtr.Zero, IntPtr.Zero);
            if (!swapped) throw new InvalidOperationException("OpenGL Colditz castle mesh pass could not swap buffers.");
            bitmap.Save(path, ImageFormat.Png);
            GpuCastleValidation validation = GpuCastleValidation.FromScene(path, scene, bitmap, clock.Elapsed.TotalMilliseconds, RequiredTexturesOk());
            bitmap.Dispose();
            return validation;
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
            if (castleAtlas != null)
            {
                castleAtlas.Dispose();
                castleAtlas = null;
            }
            if (ownsAssets && assets != null) assets.Dispose();
            base.Dispose(disposing);
        }

        private GpuCastleCamera CameraFromScene(DeadSignalFrameScene scene)
        {
            if (scene != null &&
                scene.Cameras != null &&
                scene.Cameras.Length > 0 &&
                scene.Cameras[0] != null)
            {
                FrameSceneCamera cam = scene.Cameras[0];
                return new GpuCastleCamera("live", cam.X, cam.Y, cam.Yaw, cam.Pitch, cam.Fov > 0.01 ? cam.Fov : Math.PI / 3.0);
            }
            return CameraForScenario(GpuCastleProbeScenario.Overlay);
        }

        private static GpuCastleCamera CameraForScenario(GpuCastleProbeScenario scenario)
        {
            if (scenario == GpuCastleProbeScenario.ShiftedCamera) return new GpuCastleCamera("shifted", 42.2, 39.7, -1.56, 0.02, Math.PI / 3.05);
            if (scenario == GpuCastleProbeScenario.LodAndCulling) return new GpuCastleCamera("lod", 70.5, 42.5, -2.58, -0.01, Math.PI / 3.1);
            if (scenario == GpuCastleProbeScenario.Overlay) return new GpuCastleCamera("overlay", 43.1, 42.0, -1.58, 0.0, Math.PI / 3.0);
            return new GpuCastleCamera("courtyard", 42.1, 42.2, -1.58, 0.0, Math.PI / 3.0);
        }

        private void BuildTextureAtlas()
        {
            if (castleAtlas != null) castleAtlas.Dispose();
            castleAtlas = new Bitmap(TextureCell * 3, TextureCell, PixelFormat.Format32bppPArgb);
            using (Graphics g = Graphics.FromImage(castleAtlas))
            {
                g.CompositingMode = CompositingMode.SourceCopy;
                g.Clear(Color.Transparent);
                g.CompositingMode = CompositingMode.SourceOver;
                g.SmoothingMode = SmoothingMode.None;
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                DrawTextureCell(g, 0, assets == null ? null : assets["castleStoneTexture"], Color.FromArgb(118, 116, 102), Color.FromArgb(43, 49, 59), false);
                DrawTextureCell(g, 1, assets == null ? null : assets["castleRoofTexture"], Color.FromArgb(126, 70, 48), Color.FromArgb(48, 31, 30), true);
                DrawTextureCell(g, 2, assets == null ? null : assets["castleGateTexture"], Color.FromArgb(54, 42, 30), Color.FromArgb(12, 10, 8), false);
            }
        }

        private static void DrawTextureCell(Graphics g, int cell, Bitmap source, Color a, Color b, bool roof)
        {
            Rectangle dest = new Rectangle(cell * TextureCell, 0, TextureCell, TextureCell);
            if (source != null)
            {
                g.DrawImage(source, dest, new Rectangle(0, 0, source.Width, source.Height), GraphicsUnit.Pixel);
                return;
            }

            using (LinearGradientBrush brush = new LinearGradientBrush(dest, a, b, roof ? 25f : 90f))
            {
                g.FillRectangle(brush, dest);
            }
            using (Pen mortar = new Pen(Color.FromArgb(120, 18, 18, 16), 2f))
            using (Pen hi = new Pen(Color.FromArgb(90, 205, 198, 166), 1f))
            {
                for (int y = dest.Y + 24; y < dest.Bottom; y += roof ? 34 : 28)
                {
                    g.DrawLine(mortar, dest.X, y, dest.Right, y);
                    g.DrawLine(hi, dest.X, y + 1, dest.Right, y + 1);
                }
                for (int y = dest.Y; y < dest.Bottom; y += roof ? 34 : 28)
                {
                    int stagger = ((y / Math.Max(1, roof ? 34 : 28)) % 2) * 24;
                    for (int x = dest.X + stagger; x < dest.Right; x += roof ? 42 : 48)
                    {
                        g.DrawLine(mortar, x, y, x, Math.Min(dest.Bottom, y + (roof ? 34 : 28)));
                    }
                }
            }
        }

        private bool RequiredTexturesOk()
        {
            return castleAtlas != null &&
                assets != null &&
                assets.Has("castleStoneTexture") &&
                assets.Has("castleRoofTexture") &&
                assets.Has("castleGateTexture");
        }

        private void RenderScene(GpuCastleScene scene)
        {
            lastScene = scene;
            EnsureTexture();
            glViewport(0, 0, Math.Max(1, Width), Math.Max(1, Height));
            glClearColor(0.012f, 0.018f, 0.030f, 1.0f);
            glClearDepth(1.0);
            glClear(GL_COLOR_BUFFER_BIT | GL_DEPTH_BUFFER_BIT);
            DrawBackground(scene);

            glMatrixMode(GL_PROJECTION);
            glLoadIdentity();
            double aspect = Math.Max(0.1, Width / (double)Math.Max(1, Height));
            double nearTop = Math.Tan(scene.Camera.Fov * 0.5) * NearPlane;
            glFrustum(-nearTop * aspect, nearTop * aspect, -nearTop, nearTop, NearPlane, FarPlane);
            glMatrixMode(GL_MODELVIEW);
            glLoadIdentity();

            glEnable(GL_DEPTH_TEST);
            glDepthFunc(GL_LEQUAL);
            glEnable(GL_TEXTURE_2D);
            glBindTexture(GL_TEXTURE_2D, textureId);
            glTexParameteri(GL_TEXTURE_2D, GL_TEXTURE_MIN_FILTER, GL_LINEAR);
            glTexParameteri(GL_TEXTURE_2D, GL_TEXTURE_MAG_FILTER, GL_LINEAR);
            glBegin(GL_QUADS);
            for (int i = 0; i < scene.Segments.Count; i++)
            {
                GpuCastleSegment segment = scene.Segments[i];
                if (!segment.Visible) continue;
                DrawSegment(scene.Camera, segment);
            }
            glEnd();
            glDisable(GL_TEXTURE_2D);
            glDisable(GL_DEPTH_TEST);
            glColor4f(1f, 1f, 1f, 1f);
            DrawOverlayBars(scene);
        }

        private void DrawBackground(GpuCastleScene scene)
        {
            glDisable(GL_DEPTH_TEST);
            glDisable(GL_TEXTURE_2D);
            glMatrixMode(GL_PROJECTION);
            glLoadIdentity();
            glOrtho(0.0, Width, Height, 0.0, -1.0, 1.0);
            glMatrixMode(GL_MODELVIEW);
            glLoadIdentity();
            DrawSolidRect(0, 0, Width, Height * 0.58f, Color.FromArgb(27, 39, 58), Color.FromArgb(11, 17, 28));
            DrawSolidRect(0, Height * 0.58f, Width, Height * 0.42f, Color.FromArgb(23, 26, 25), Color.FromArgb(4, 5, 5));
            float moonX = Width * 0.77f;
            float moonY = Height * 0.14f;
            DrawSolidRect(moonX - 14f, moonY - 14f, 28f, 28f, Color.FromArgb(176, 187, 194), Color.FromArgb(88, 99, 112));
        }

        private void DrawOverlayBars(GpuCastleScene scene)
        {
            glMatrixMode(GL_PROJECTION);
            glLoadIdentity();
            glOrtho(0.0, Width, Height, 0.0, -1.0, 1.0);
            glMatrixMode(GL_MODELVIEW);
            glLoadIdentity();
            DrawSolidRect(18, 18, 236, 36, Color.FromArgb(28, 25, 20), Color.FromArgb(11, 10, 8));
            float visibleRatio = scene.Segments.Count <= 0 ? 0f : scene.VisibleMeshes / (float)scene.Segments.Count;
            DrawSolidRect(28, 41, 216f * visibleRatio, 4, Color.FromArgb(210, 162, 74), Color.FromArgb(122, 82, 36));
        }

        private void DrawSegment(GpuCastleCamera camera, GpuCastleSegment segment)
        {
            float shade = (float)segment.Shade;
            if (segment.LodLevel == 1) shade *= 0.92f;
            if (segment.LodLevel == 2) shade *= 0.84f;
            glColor4f(shade, shade, shade, segment.Alpha);
            float u0 = segment.TextureIndex / 3.0f + 0.003f;
            float u1 = (segment.TextureIndex + 1) / 3.0f - 0.003f;
            float v0 = 0.004f;
            float v1 = 0.996f;
            DrawVertex(camera, segment.X0, segment.Y0, segment.Z0, u0, v1);
            DrawVertex(camera, segment.X1, segment.Y1, segment.Z1, u1, v1);
            DrawVertex(camera, segment.X2, segment.Y2, segment.Z2, u1, v0);
            DrawVertex(camera, segment.X3, segment.Y3, segment.Z3, u0, v0);
        }

        private void DrawVertex(GpuCastleCamera camera, double x, double y, double z, float u, float v)
        {
            GpuCastleCameraPoint p = GpuCastleScene.ToCamera(camera, x, y, z);
            glTexCoord2f(u, v);
            glVertex3f((float)p.Side, (float)p.Up, (float)-p.Forward);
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

        private void EnsureTexture()
        {
            if (textureUploaded) return;
            if (castleAtlas == null) BuildTextureAtlas();
            byte[] rgba = BitmapToRgba(castleAtlas);
            int[] textures = new int[1];
            glGenTextures(1, textures);
            textureId = textures[0];
            glBindTexture(GL_TEXTURE_2D, textureId);
            glTexParameteri(GL_TEXTURE_2D, GL_TEXTURE_MIN_FILTER, GL_LINEAR);
            glTexParameteri(GL_TEXTURE_2D, GL_TEXTURE_MAG_FILTER, GL_LINEAR);
            glTexParameteri(GL_TEXTURE_2D, GL_TEXTURE_WRAP_S, GL_CLAMP);
            glTexParameteri(GL_TEXTURE_2D, GL_TEXTURE_WRAP_T, GL_CLAMP);
            glTexImage2D(GL_TEXTURE_2D, 0, (int)GL_RGBA, castleAtlas.Width, castleAtlas.Height, 0, GL_RGBA, GL_UNSIGNED_BYTE, rgba);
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
                    IntPtr source = data.Stride >= 0
                        ? IntPtr.Add(data.Scan0, y * data.Stride)
                        : IntPtr.Add(data.Scan0, (bitmap.Height - 1 - y) * -data.Stride);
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
                    IntPtr target = data.Stride >= 0
                        ? IntPtr.Add(data.Scan0, y * data.Stride)
                        : IntPtr.Add(data.Scan0, (height - 1 - y) * -data.Stride);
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

        private const int PFD_TYPE_RGBA = 0;
        private const int PFD_MAIN_PLANE = 0;
        private const uint PFD_DRAW_TO_WINDOW = 0x00000004;
        private const uint PFD_SUPPORT_OPENGL = 0x00000020;
        private const uint PFD_DOUBLEBUFFER = 0x00000001;
        private const uint GL_COLOR_BUFFER_BIT = 0x00004000;
        private const uint GL_DEPTH_BUFFER_BIT = 0x00000100;
        private const uint GL_DEPTH_TEST = 0x0B71;
        private const uint GL_TEXTURE_2D = 0x0DE1;
        private const uint GL_QUADS = 0x0007;
        private const uint GL_PROJECTION = 0x1701;
        private const uint GL_MODELVIEW = 0x1700;
        private const uint GL_RGBA = 0x1908;
        private const uint GL_UNSIGNED_BYTE = 0x1401;
        private const uint GL_TEXTURE_MIN_FILTER = 0x2801;
        private const uint GL_TEXTURE_MAG_FILTER = 0x2800;
        private const uint GL_TEXTURE_WRAP_S = 0x2802;
        private const uint GL_TEXTURE_WRAP_T = 0x2803;
        private const uint GL_LEQUAL = 0x0203;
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
                pfd.cDepthBits = 24;
                pfd.cStencilBits = 0;
                pfd.iLayerType = PFD_MAIN_PLANE;
                return pfd;
            }
        }

        [DllImport("user32.dll")]
        private static extern IntPtr GetDC(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern int ReleaseDC(IntPtr hWnd, IntPtr hDc);

        [DllImport("gdi32.dll", SetLastError = true)]
        private static extern int ChoosePixelFormat(IntPtr hdc, ref PIXELFORMATDESCRIPTOR ppfd);

        [DllImport("gdi32.dll", SetLastError = true)]
        private static extern bool SetPixelFormat(IntPtr hdc, int iPixelFormat, ref PIXELFORMATDESCRIPTOR ppfd);

        [DllImport("gdi32.dll")]
        private static extern bool SwapBuffers(IntPtr hdc);

        [DllImport("opengl32.dll")]
        private static extern IntPtr wglCreateContext(IntPtr hdc);

        [DllImport("opengl32.dll")]
        private static extern bool wglMakeCurrent(IntPtr hdc, IntPtr hglrc);

        [DllImport("opengl32.dll")]
        private static extern bool wglDeleteContext(IntPtr hglrc);

        [DllImport("opengl32.dll")]
        private static extern void glViewport(int x, int y, int width, int height);

        [DllImport("opengl32.dll")]
        private static extern void glClearColor(float red, float green, float blue, float alpha);

        [DllImport("opengl32.dll")]
        private static extern void glClearDepth(double depth);

        [DllImport("opengl32.dll")]
        private static extern void glClear(uint mask);

        [DllImport("opengl32.dll")]
        private static extern void glDisable(uint cap);

        [DllImport("opengl32.dll")]
        private static extern void glEnable(uint cap);

        [DllImport("opengl32.dll")]
        private static extern void glDepthFunc(uint func);

        [DllImport("opengl32.dll")]
        private static extern void glMatrixMode(uint mode);

        [DllImport("opengl32.dll")]
        private static extern void glLoadIdentity();

        [DllImport("opengl32.dll")]
        private static extern void glOrtho(double left, double right, double bottom, double top, double nearVal, double farVal);

        [DllImport("opengl32.dll")]
        private static extern void glFrustum(double left, double right, double bottom, double top, double nearVal, double farVal);

        [DllImport("opengl32.dll")]
        private static extern void glBegin(uint mode);

        [DllImport("opengl32.dll")]
        private static extern void glEnd();

        [DllImport("opengl32.dll")]
        private static extern void glVertex2f(float x, float y);

        [DllImport("opengl32.dll")]
        private static extern void glVertex3f(float x, float y, float z);

        [DllImport("opengl32.dll")]
        private static extern void glTexCoord2f(float s, float t);

        [DllImport("opengl32.dll")]
        private static extern void glColor4f(float red, float green, float blue, float alpha);

        [DllImport("opengl32.dll")]
        private static extern void glGenTextures(int n, int[] textures);

        [DllImport("opengl32.dll")]
        private static extern void glBindTexture(uint target, int texture);

        [DllImport("opengl32.dll")]
        private static extern void glTexParameteri(uint target, uint pname, int param);

        [DllImport("opengl32.dll")]
        private static extern void glTexImage2D(uint target, int level, int internalformat, int width, int height, int border, uint format, uint type, byte[] pixels);

        [DllImport("opengl32.dll")]
        private static extern void glReadPixels(int x, int y, int width, int height, uint format, uint type, byte[] pixels);
    }

    internal sealed class GpuCastleCamera
    {
        public readonly string Name;
        public readonly double X;
        public readonly double Y;
        public readonly double Yaw;
        public readonly double Pitch;
        public readonly double Fov;
        public readonly double EyeHeight;

        public GpuCastleCamera(string name, double x, double y, double yaw, double pitch, double fov)
        {
            Name = name ?? "";
            X = x;
            Y = y;
            Yaw = yaw;
            Pitch = pitch;
            Fov = fov <= 0.01 ? Math.PI / 3.0 : fov;
            EyeHeight = 1.28;
        }
    }

    internal sealed class GpuCastleScene
    {
        private const double NearPlane = 0.55;
        private const double FarPlane = 115.0;

        public readonly GpuCastleCamera Camera;
        public readonly int Width;
        public readonly int Height;
        public readonly GpuCastleProbeScenario Scenario;
        public readonly List<GpuCastleSegment> Segments;
        public readonly int VisibleMeshes;
        public readonly int CulledMeshes;
        public readonly int Lod0Meshes;
        public readonly int Lod1Meshes;
        public readonly int Lod2Meshes;
        public readonly double MainGateScaleFactor;

        private GpuCastleScene(GpuCastleCamera camera, int width, int height, GpuCastleProbeScenario scenario, List<GpuCastleSegment> segments, int visible, int culled, int lod0, int lod1, int lod2, double mainGateScale)
        {
            Camera = camera;
            Width = Math.Max(1, width);
            Height = Math.Max(1, height);
            Scenario = scenario;
            Segments = segments;
            VisibleMeshes = visible;
            CulledMeshes = culled;
            Lod0Meshes = lod0;
            Lod1Meshes = lod1;
            Lod2Meshes = lod2;
            MainGateScaleFactor = mainGateScale;
        }

        public static GpuCastleScene Build(GpuCastleCamera camera, int width, int height, GpuCastleProbeScenario scenario)
        {
            if (camera == null) camera = new GpuCastleCamera("fallback", 42.0, 42.0, -1.58, 0.0, Math.PI / 3.0);
            List<GpuCastleSegment> segments = new List<GpuCastleSegment>(260);
            AddFacade(segments, camera, "south-wall", 24.7, 20.8, 60.2, 20.8, 0.05, 4.45, 0, 0.98f);
            AddFacade(segments, camera, "main-gate", 38.4, 20.61, 46.1, 20.61, 0.05, 2.42, 2, 1.0f);
            AddArch(segments, camera, "main-gate-arch", 42.25, 20.58, 7.4, 0.18, 2.2, 3.42, 2, 0.98f);
            AddFacade(segments, camera, "north-wall", 24.5, 49.8, 60.6, 49.8, 0.05, 4.9, 0, 0.96f);
            AddFacade(segments, camera, "west-wall", 23.8, 20.8, 23.8, 49.8, 0.05, 3.95, 0, 0.92f);
            AddFacade(segments, camera, "east-wall", 60.4, 20.8, 60.4, 49.8, 0.05, 4.25, 0, 0.92f);
            AddFacade(segments, camera, "outer-sentry-wall", 55.8, 31.2, 89.4, 31.2, 0.05, 4.35, 0, 0.94f);
            AddFacade(segments, camera, "terrace-wall", 55.4, 59.0, 89.6, 59.0, 0.05, 3.75, 0, 0.88f);
            AddFacade(segments, camera, "east-terrace-return", 90.1, 31.2, 90.1, 59.0, 0.05, 4.0, 0, 0.88f);

            AddFacade(segments, camera, "south-roof", 24.7, 20.72, 60.2, 20.72, 4.23, 4.82, 1, 0.98f);
            AddFacade(segments, camera, "north-roof", 24.5, 49.72, 60.6, 49.72, 4.68, 5.28, 1, 0.96f);
            AddFacade(segments, camera, "sentry-roof", 55.8, 31.12, 89.4, 31.12, 4.18, 4.78, 1, 0.94f);
            AddFacade(segments, camera, "terrace-roof", 55.4, 58.92, 89.6, 58.92, 3.56, 4.12, 1, 0.9f);

            AddParapet(segments, camera, "south-parapet", 25.2, 20.48, 59.7, 20.48, 4.86, 5.22, 0.92f);
            AddParapet(segments, camera, "north-parapet", 25.0, 50.06, 60.0, 50.06, 5.18, 5.54, 0.9f);
            AddParapet(segments, camera, "sentry-parapet", 56.2, 30.88, 88.9, 30.88, 4.78, 5.12, 0.88f);

            AddTower(segments, camera, "southwest-tower", 26.8, 22.7, 3.5, 3.5, 5.5, 0.96f);
            AddTower(segments, camera, "southeast-tower", 57.7, 22.7, 3.4, 3.4, 5.75, 0.96f);
            AddTower(segments, camera, "inner-sentry-tower", 57.3, 33.0, 3.8, 3.5, 5.25, 0.92f);
            AddTower(segments, camera, "outer-sentry-tower", 88.7, 33.4, 3.8, 3.5, 5.1, 0.9f);
            AddTower(segments, camera, "terrace-tower", 88.6, 57.2, 3.8, 3.5, 4.85, 0.88f);

            int visible = 0;
            int culled = 0;
            int lod0 = 0;
            int lod1 = 0;
            int lod2 = 0;
            for (int i = 0; i < segments.Count; i++)
            {
                GpuCastleSegment s = segments[i];
                s.Visible = IsVisible(camera, s, width, height);
                if (s.Visible) visible++; else culled++;
                if (s.LodLevel == 0) lod0++;
                else if (s.LodLevel == 1) lod1++;
                else lod2++;
            }
            segments.Sort(delegate(GpuCastleSegment a, GpuCastleSegment b) { return b.Depth.CompareTo(a.Depth); });
            double gateScale = ComputeGateScale(camera, width, height);
            return new GpuCastleScene(camera, width, height, scenario, segments, visible, culled, lod0, lod1, lod2, gateScale);
        }

        private static void AddFacade(List<GpuCastleSegment> segments, GpuCastleCamera camera, string id, double x1, double y1, double x2, double y2, double z0, double z1, int texture, float alpha)
        {
            double dx = x2 - x1;
            double dy = y2 - y1;
            double len = Math.Sqrt(dx * dx + dy * dy);
            if (len <= 0.02) return;
            double midX = (x1 + x2) * 0.5;
            double midY = (y1 + y2) * 0.5;
            double dist = Distance(camera.X, camera.Y, midX, midY);
            int lod = dist > 42.0 ? 2 : dist > 28.0 ? 1 : 0;
            double segmentLength = texture == 1 ? 2.6 : lod == 2 ? 4.8 : lod == 1 ? 2.8 : 1.45;
            int horizontal = Math.Max(1, Math.Min(lod == 0 ? 40 : lod == 1 ? 24 : 14, (int)Math.Ceiling(len / segmentLength)));
            int vertical = texture == 1 ? 1 : lod == 2 ? 1 : lod == 1 ? 2 : Math.Max(1, Math.Min(4, (int)Math.Ceiling(Math.Abs(z1 - z0) / 1.15)));
            for (int i = 0; i < horizontal; i++)
            {
                double t0 = i / (double)horizontal;
                double t1 = (i + 1) / (double)horizontal;
                double sx0 = Lerp(x1, x2, t0);
                double sy0 = Lerp(y1, y2, t0);
                double sx1 = Lerp(x1, x2, t1);
                double sy1 = Lerp(y1, y2, t1);
                for (int row = 0; row < vertical; row++)
                {
                    double rz0 = Lerp(z0, z1, row / (double)vertical);
                    double rz1 = Lerp(z0, z1, (row + 1) / (double)vertical);
                    double shade = 0.76 + 0.18 * Math.Max(0.0, Math.Abs(dx) / Math.Max(0.01, len)) + (i % 4) * 0.012 - row * 0.015;
                    AddQuad(segments, camera, id + "-" + i.ToString(CultureInfo.InvariantCulture) + "-" + row.ToString(CultureInfo.InvariantCulture),
                        sx0, sy0, rz0, sx1, sy1, rz0, sx1, sy1, rz1, sx0, sy0, rz1, texture, shade, alpha, lod);
                }
            }
        }

        private static void AddParapet(List<GpuCastleSegment> segments, GpuCastleCamera camera, string id, double x1, double y1, double x2, double y2, double z0, double z1, float alpha)
        {
            AddFacade(segments, camera, id, x1, y1, x2, y2, z0, z1, 0, alpha);
        }

        private static void AddArch(List<GpuCastleSegment> segments, GpuCastleCamera camera, string id, double cx, double y, double w, double d, double z0, double z1, int texture, float alpha)
        {
            double x0 = cx - w * 0.5;
            double x1 = cx + w * 0.5;
            double cap = Math.Max(0.34, w * 0.17);
            AddQuad(segments, camera, id + "-left", x0, y, z0, x0 + cap, y, z0, x0 + cap, y, z1, x0, y, z1, texture, 0.86, alpha, 0);
            AddQuad(segments, camera, id + "-right", x1 - cap, y, z0, x1, y, z0, x1, y, z1, x1 - cap, y, z1, texture, 0.84, alpha, 0);
            AddQuad(segments, camera, id + "-top", x0, y - d * 0.18, z1 - 0.46, x1, y - d * 0.18, z1 - 0.46, x1, y - d * 0.18, z1, x0, y - d * 0.18, z1, texture, 0.92, alpha, 0);
        }

        private static void AddTower(List<GpuCastleSegment> segments, GpuCastleCamera camera, string id, double cx, double cy, double w, double d, double h, float alpha)
        {
            double x0 = cx - w * 0.5;
            double x1 = cx + w * 0.5;
            double y0 = cy - d * 0.5;
            double y1 = cy + d * 0.5;
            double dist = Distance(camera.X, camera.Y, cx, cy);
            int lod = dist > 42.0 ? 2 : dist > 28.0 ? 1 : 0;
            AddQuad(segments, camera, id + "-front", x0, y0, 0.05, x1, y0, 0.05, x1, y0, h, x0, y0, h, 0, 0.96, alpha, lod);
            AddQuad(segments, camera, id + "-right", x1, y0, 0.05, x1, y1, 0.05, x1, y1, h, x1, y0, h, 0, 0.78, alpha, lod);
            AddQuad(segments, camera, id + "-back", x1, y1, 0.05, x0, y1, 0.05, x0, y1, h, x1, y1, h, 0, 0.86, alpha, lod);
            AddQuad(segments, camera, id + "-left", x0, y1, 0.05, x0, y0, 0.05, x0, y0, h, x0, y1, h, 0, 0.72, alpha, lod);
            AddQuad(segments, camera, id + "-roof", x0 - 0.14, y0 - 0.14, h, x1 + 0.14, y0 - 0.14, h, x1 + 0.14, y1 + 0.14, h + 0.46, x0 - 0.14, y1 + 0.14, h + 0.46, 1, 0.85, alpha, lod);
        }

        private static void AddQuad(List<GpuCastleSegment> segments, GpuCastleCamera camera, string id, double x0, double y0, double z0, double x1, double y1, double z1, double x2, double y2, double z2, double x3, double y3, double z3, int texture, double shade, float alpha, int lod)
        {
            GpuCastleSegment segment = new GpuCastleSegment(id, x0, y0, z0, x1, y1, z1, x2, y2, z2, x3, y3, z3, texture, shade, alpha, lod);
            segment.Depth = AverageForward(camera, segment);
            segments.Add(segment);
        }

        private static bool IsVisible(GpuCastleCamera camera, GpuCastleSegment s, int width, int height)
        {
            if (s.Depth < NearPlane || s.Depth > FarPlane) return false;
            GpuCastleCameraPoint a = ToCamera(camera, s.X0, s.Y0, s.Z0);
            GpuCastleCameraPoint b = ToCamera(camera, s.X1, s.Y1, s.Z1);
            GpuCastleCameraPoint c = ToCamera(camera, s.X2, s.Y2, s.Z2);
            GpuCastleCameraPoint d = ToCamera(camera, s.X3, s.Y3, s.Z3);
            if (a.Forward < NearPlane && b.Forward < NearPlane && c.Forward < NearPlane && d.Forward < NearPlane) return false;
            double tanHalf = Math.Tan(camera.Fov * 0.5);
            double aspect = Math.Max(0.1, width / (double)Math.Max(1, height));
            int inside = 0;
            GpuCastleCameraPoint[] pts = new[] { a, b, c, d };
            for (int i = 0; i < pts.Length; i++)
            {
                GpuCastleCameraPoint p = pts[i];
                if (p.Forward <= NearPlane) continue;
                double nx = p.Side / (p.Forward * tanHalf * aspect);
                double ny = p.Up / (p.Forward * tanHalf);
                if (nx >= -1.28 && nx <= 1.28 && ny >= -1.18 && ny <= 1.18) inside++;
            }
            return inside > 0;
        }

        public static GpuCastleCameraPoint ToCamera(GpuCastleCamera camera, double x, double y, double z)
        {
            double dx = x - camera.X;
            double dy = y - camera.Y;
            double cos = Math.Cos(camera.Yaw);
            double sin = Math.Sin(camera.Yaw);
            double forward = dx * cos + dy * sin;
            double side = -dx * sin + dy * cos;
            double up = z - camera.EyeHeight + camera.Pitch * Math.Max(0.0, forward);
            return new GpuCastleCameraPoint(forward, side, up);
        }

        private static double AverageForward(GpuCastleCamera camera, GpuCastleSegment s)
        {
            return (ToCamera(camera, s.X0, s.Y0, s.Z0).Forward +
                ToCamera(camera, s.X1, s.Y1, s.Z1).Forward +
                ToCamera(camera, s.X2, s.Y2, s.Z2).Forward +
                ToCamera(camera, s.X3, s.Y3, s.Z3).Forward) * 0.25;
        }

        private static double ComputeGateScale(GpuCastleCamera camera, int width, int height)
        {
            GpuCastleCameraPoint bottom = ToCamera(camera, 42.25, 20.61, 0.05);
            GpuCastleCameraPoint top = ToCamera(camera, 42.25, 20.61, 2.42);
            if (bottom.Forward <= NearPlane || top.Forward <= NearPlane) return 0.0;
            double tanHalf = Math.Tan(camera.Fov * 0.5);
            double screenBottom = height * 0.5 - (bottom.Up / bottom.Forward) / tanHalf * height * 0.5;
            double screenTop = height * 0.5 - (top.Up / top.Forward) / tanHalf * height * 0.5;
            double screenHeight = Math.Abs(screenBottom - screenTop);
            return screenHeight * bottom.Forward / Math.Max(0.001, 2.37);
        }

        private static double Lerp(double a, double b, double t)
        {
            return a + (b - a) * t;
        }

        private static double Distance(double x1, double y1, double x2, double y2)
        {
            double dx = x2 - x1;
            double dy = y2 - y1;
            return Math.Sqrt(dx * dx + dy * dy);
        }
    }

    internal sealed class GpuCastleSegment
    {
        public readonly string Id;
        public readonly double X0;
        public readonly double Y0;
        public readonly double Z0;
        public readonly double X1;
        public readonly double Y1;
        public readonly double Z1;
        public readonly double X2;
        public readonly double Y2;
        public readonly double Z2;
        public readonly double X3;
        public readonly double Y3;
        public readonly double Z3;
        public readonly int TextureIndex;
        public readonly double Shade;
        public readonly float Alpha;
        public readonly int LodLevel;
        public bool Visible;
        public double Depth;

        public GpuCastleSegment(string id, double x0, double y0, double z0, double x1, double y1, double z1, double x2, double y2, double z2, double x3, double y3, double z3, int textureIndex, double shade, float alpha, int lodLevel)
        {
            Id = id ?? "";
            X0 = x0;
            Y0 = y0;
            Z0 = z0;
            X1 = x1;
            Y1 = y1;
            Z1 = z1;
            X2 = x2;
            Y2 = y2;
            Z2 = z2;
            X3 = x3;
            Y3 = y3;
            Z3 = z3;
            TextureIndex = Math.Max(0, Math.Min(2, textureIndex));
            Shade = Math.Max(0.2, Math.Min(1.25, shade));
            Alpha = Math.Max(0.0f, Math.Min(1.0f, alpha));
            LodLevel = Math.Max(0, Math.Min(2, lodLevel));
        }
    }

    internal sealed class GpuCastleCameraPoint
    {
        public readonly double Forward;
        public readonly double Side;
        public readonly double Up;

        public GpuCastleCameraPoint(double forward, double side, double up)
        {
            Forward = forward;
            Side = side;
            Up = up;
        }
    }

    internal sealed class GpuCastleValidation
    {
        public string CapturePath;
        public string Scenario;
        public int Meshes;
        public int VisibleMeshes;
        public int CulledMeshes;
        public int Lod0Meshes;
        public int Lod1Meshes;
        public int Lod2Meshes;
        public bool RequiredTexturesOk;
        public double MainGateScaleFactor;
        public double RelativeScaleError;
        public double GpuMs;
        public bool Passed;

        public static GpuCastleValidation FromScene(string path, GpuCastleScene scene, Bitmap bitmap, double gpuMs, bool requiredTexturesOk)
        {
            int brightPixels = CountBrightStonePixels(bitmap);
            GpuCastleValidation validation = new GpuCastleValidation();
            validation.CapturePath = path;
            validation.Scenario = scene == null ? "" : scene.Scenario.ToString();
            validation.Meshes = scene == null || scene.Segments == null ? 0 : scene.Segments.Count;
            validation.VisibleMeshes = scene == null ? 0 : scene.VisibleMeshes;
            validation.CulledMeshes = scene == null ? 0 : scene.CulledMeshes;
            validation.Lod0Meshes = scene == null ? 0 : scene.Lod0Meshes;
            validation.Lod1Meshes = scene == null ? 0 : scene.Lod1Meshes;
            validation.Lod2Meshes = scene == null ? 0 : scene.Lod2Meshes;
            validation.RequiredTexturesOk = requiredTexturesOk;
            validation.MainGateScaleFactor = scene == null ? 0.0 : scene.MainGateScaleFactor;
            validation.GpuMs = gpuMs;
            validation.Passed = validation.Meshes >= 80 &&
                validation.VisibleMeshes >= 18 &&
                validation.CulledMeshes >= 1 &&
                validation.Lod0Meshes >= 12 &&
                validation.Lod1Meshes >= 4 &&
                validation.Lod2Meshes >= 1 &&
                validation.MainGateScaleFactor > 100.0 &&
                validation.RequiredTexturesOk &&
                brightPixels > 1800 &&
                validation.GpuMs < 180.0;
            return validation;
        }

        private static int CountBrightStonePixels(Bitmap bitmap)
        {
            if (bitmap == null) return 0;
            int count = 0;
            int step = Math.Max(1, bitmap.Width / 320);
            for (int y = 0; y < bitmap.Height; y += step)
            {
                for (int x = 0; x < bitmap.Width; x += step)
                {
                    Color c = bitmap.GetPixel(x, y);
                    if (c.R > 56 && c.G > 48 && c.B > 38 && Math.Abs(c.R - c.G) < 58) count++;
                }
            }
            return count;
        }
    }
}
