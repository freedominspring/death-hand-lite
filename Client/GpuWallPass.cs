using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace DeadSignalNative
{
    internal static class GpuWallPassProbe
    {
        public static void Run(string buildName)
        {
            string cleanBuild = string.IsNullOrWhiteSpace(buildName) ? "Client" : buildName.Trim();
            string root = AppDomain.CurrentDomain.BaseDirectory;
            string stamp = DateTime.UtcNow.ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture);
            string outputDir = Path.Combine(root, "diagnostics", "gpu_wall_pass", "gpu_wall_pass_" + SafeName(cleanBuild) + "_" + stamp);
            Directory.CreateDirectory(outputDir);

            NativeContent content = NativeContent.Load("bunker");
            if (content == null || !string.Equals(content.MapId, "bunker", StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException("GPU wall pass probe requires Bunker content.");
            }

            Exception failure = null;
            GpuWallValidation primaryValidation = null;
            GpuWallValidation shiftedValidation = null;
            GpuWallScene primaryScene = null;
            GpuWallScene shiftedScene = null;
            string gpuPrimaryPath = Path.Combine(outputDir, "01_bunker_gpu_wall_quads.png");
            string cpuReferencePath = Path.Combine(outputDir, "02_bunker_gdi_wall_reference.png");
            string gpuShiftedPath = Path.Combine(outputDir, "03_bunker_gpu_wall_quads_shifted.png");
            string depthPath = Path.Combine(outputDir, "04_bunker_depth_buffer_debug.png");

            using (NativeAssets assets = NativeAssets.Load(content))
            using (Form form = new Form())
            using (GpuWallPassControl control = new GpuWallPassControl(content, assets))
            {
                form.Text = cleanBuild + " GPU Raycast Wall Mesh Prototype Probe";
                form.StartPosition = FormStartPosition.CenterScreen;
                form.ClientSize = new Size(960, 540);
                control.Dock = DockStyle.Fill;
                form.Controls.Add(control);
                form.Shown += delegate
                {
                    try
                    {
                        Application.DoEvents();
                        GpuWallCamera primary = new GpuWallCamera("bunker_start", content.PlayerStartX, content.PlayerStartY, content.PlayerStartAngle, 0.0, Math.PI / 3.0);
                        GpuWallCamera shifted = new GpuWallCamera("bunker_texture_stability", content.PlayerStartX + 0.04, content.PlayerStartY + 0.02, content.PlayerStartAngle + 0.008, 0.0, Math.PI / 3.0);
                        primaryValidation = control.CaptureFrame(gpuPrimaryPath, cpuReferencePath, depthPath, primary, false);
                        primaryScene = primaryValidation.Scene;
                        shiftedValidation = control.CaptureFrame(gpuShiftedPath, null, null, shifted, false);
                        shiftedScene = shiftedValidation.Scene;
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

            if (failure != null) throw new InvalidOperationException("GPU wall pass probe failed.", failure);
            if (primaryValidation == null || shiftedValidation == null || primaryScene == null || shiftedScene == null)
            {
                throw new InvalidOperationException("GPU wall pass probe did not produce validation data.");
            }
            GpuWallTextureStability stability = GpuWallTextureStability.Compare(primaryScene, shiftedScene);
            if (!primaryValidation.Passed || !shiftedValidation.Passed || !stability.Passed)
            {
                throw new InvalidOperationException("GPU wall pass validation failed.");
            }

            string depthCsvPath = Path.Combine(outputDir, "bunker_wall_depth_buffer.csv");
            WriteDepthCsv(depthCsvPath, primaryScene);
            string reportPath = Path.Combine(outputDir, "gpu_wall_pass_report.md");
            using (StreamWriter writer = new StreamWriter(reportPath, false))
            {
                writer.WriteLine("# GPU Raycast Wall Mesh Prototype Probe");
                writer.WriteLine();
                writer.WriteLine("Build: `" + cleanBuild + "`");
                writer.WriteLine("Date UTC: `" + DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture) + "`");
                writer.WriteLine("Map: `bunker`");
                writer.WriteLine();
                writer.WriteLine("This probe keeps the raycast visibility/depth logic and emits one textured OpenGL wall quad per ray slice. Gameplay remains on the GDI renderer while this pass is validated.");
                writer.WriteLine();
                writer.WriteLine("## Captures");
                writer.WriteLine();
                writer.WriteLine("- `01_bunker_gpu_wall_quads.png`");
                writer.WriteLine("- `02_bunker_gdi_wall_reference.png`");
                writer.WriteLine("- `03_bunker_gpu_wall_quads_shifted.png`");
                writer.WriteLine("- `04_bunker_depth_buffer_debug.png`");
                writer.WriteLine("- `bunker_wall_depth_buffer.csv`");
                writer.WriteLine();
                writer.WriteLine("## Validation");
                writer.WriteLine();
                writer.WriteLine("| Capture | Ray slices | Depth usable | Mean GPU/GDI delta | Max GPU/GDI delta | Result |");
                writer.WriteLine("|---|---:|---|---:|---:|---|");
                WriteValidationRow(writer, primaryValidation);
                WriteValidationRow(writer, shiftedValidation);
                writer.WriteLine();
                writer.WriteLine("## Texture Stability");
                writer.WriteLine();
                writer.WriteLine("- Stable matching slices: `" + stability.StableMatches.ToString(CultureInfo.InvariantCulture) + "`");
                writer.WriteLine("- Compared slices: `" + stability.ComparedSlices.ToString(CultureInfo.InvariantCulture) + "`");
                writer.WriteLine("- Largest local texture coordinate jump: `" + stability.MaxOffsetJump.ToString("0.0000", CultureInfo.InvariantCulture) + "`");
                writer.WriteLine("- Result: `" + (stability.Passed ? "pass" : "fail") + "`");
                writer.WriteLine();
                writer.WriteLine("## Live Test Overlay");
                writer.WriteLine();
                writer.WriteLine("Set `DEAD_SIGNAL_GPU_WALL_TEST=1` before launching the client and choose `Experimental GPU` to show a small live Bunker wall-pass preview while the main game frame continues to use the existing renderer.");
            }

            Console.WriteLine("GPU wall pass probe complete.");
            Console.WriteLine("Folder: " + outputDir);
            Console.WriteLine("Report: " + reportPath);
            Console.WriteLine("Primary validation: " + primaryValidation.Passed.ToString(CultureInfo.InvariantCulture));
            Console.WriteLine("Shifted validation: " + shiftedValidation.Passed.ToString(CultureInfo.InvariantCulture));
            Console.WriteLine("Texture stability: " + stability.Passed.ToString(CultureInfo.InvariantCulture));
        }

        private static void WriteValidationRow(StreamWriter writer, GpuWallValidation validation)
        {
            writer.WriteLine("| `" + Path.GetFileName(validation.GpuCapturePath) + "` | " +
                validation.Scene.Slices.Count.ToString(CultureInfo.InvariantCulture) + " | " +
                (validation.DepthUsable ? "yes" : "no") + " | " +
                validation.MeanColorDelta.ToString("0.00", CultureInfo.InvariantCulture) + " | " +
                validation.MaxColorDelta.ToString("0.00", CultureInfo.InvariantCulture) + " | " +
                (validation.Passed ? "pass" : "fail") + " |");
        }

        private static void WriteDepthCsv(string path, GpuWallScene scene)
        {
            using (StreamWriter writer = new StreamWriter(path, false))
            {
                writer.WriteLine("ray,x,width,depth,tile_x,tile_y,tile,side,texture,offset");
                for (int i = 0; i < scene.Slices.Count; i++)
                {
                    GpuWallSlice slice = scene.Slices[i];
                    writer.WriteLine(string.Join(",",
                        i.ToString(CultureInfo.InvariantCulture),
                        slice.X.ToString(CultureInfo.InvariantCulture),
                        slice.Width.ToString(CultureInfo.InvariantCulture),
                        slice.Depth.ToString("0.0000", CultureInfo.InvariantCulture),
                        slice.TileX.ToString(CultureInfo.InvariantCulture),
                        slice.TileY.ToString(CultureInfo.InvariantCulture),
                        slice.Tile.ToString(CultureInfo.InvariantCulture),
                        slice.Side.ToString(CultureInfo.InvariantCulture),
                        slice.Texture.ToString(CultureInfo.InvariantCulture),
                        slice.TextureU.ToString("0.0000", CultureInfo.InvariantCulture)));
                }
            }
        }

        private static string SafeName(string value)
        {
            foreach (char c in Path.GetInvalidFileNameChars()) value = value.Replace(c, '_');
            return value.Replace(' ', '_');
        }
    }

    internal sealed class GpuWallPassControl : Control
    {
        private readonly NativeContent content;
        private readonly NativeAssets assets;
        private readonly bool ownsAssets;
        private IntPtr deviceContext = IntPtr.Zero;
        private IntPtr renderContext = IntPtr.Zero;
        private bool initialized;
        private bool initializationFailed;
        private int textureId;
        private bool textureUploaded;
        private int textureWidth;
        private int textureHeight;
        private GpuWallCamera overlayCamera;

        public GpuWallPassControl()
            : this(NativeContent.Load("bunker"), null, true)
        {
        }

        public GpuWallPassControl(NativeContent content, NativeAssets assets)
            : this(content, assets, false)
        {
        }

        private GpuWallPassControl(NativeContent content, NativeAssets assets, bool ownAssets)
        {
            this.content = content ?? NativeContent.Load("bunker");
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
        }

        public static GpuWallPassControl CreateOverlayControl()
        {
            GpuWallPassControl control = new GpuWallPassControl();
            control.Enabled = false;
            return control;
        }

        public bool RenderOverlay(DeadSignalFrameScene scene)
        {
            overlayCamera = CameraFromScene(scene);
            if (IsDisposed || !IsHandleCreated || Width <= 0 || Height <= 0) return false;
            if (!EnsureOpenGl()) return false;
            if (!wglMakeCurrent(deviceContext, renderContext)) return false;
            GpuWallScene wallScene = GpuWallScene.Build(content, overlayCamera, Width, Height, 160);
            RenderWallScene(wallScene, false, false);
            bool swapped = SwapBuffers(deviceContext);
            wglMakeCurrent(IntPtr.Zero, IntPtr.Zero);
            return swapped;
        }

        public GpuWallValidation CaptureFrame(string gpuPath, string cpuReferencePath, string depthPath, GpuWallCamera camera, bool linear)
        {
            if (!IsHandleCreated) CreateControl();
            if (!EnsureOpenGl()) throw new InvalidOperationException("OpenGL context could not be created for GPU wall pass.");
            if (!wglMakeCurrent(deviceContext, renderContext)) throw new InvalidOperationException("OpenGL context could not be made current.");

            GpuWallScene scene = GpuWallScene.Build(content, camera, Width, Height, 320);
            RenderWallScene(scene, linear, false);
            Bitmap gpu = ReadPixels();
            bool swapped = SwapBuffers(deviceContext);
            wglMakeCurrent(IntPtr.Zero, IntPtr.Zero);
            if (!swapped) throw new InvalidOperationException("OpenGL wall pass could not swap buffers.");
            gpu.Save(gpuPath, ImageFormat.Png);

            Bitmap reference = GpuWallReferenceRenderer.Render(scene, assets);
            GpuWallImageDelta delta = GpuWallImageDelta.Compare(gpu, reference);
            if (!string.IsNullOrEmpty(cpuReferencePath)) reference.Save(cpuReferencePath, ImageFormat.Png);
            if (!string.IsNullOrEmpty(depthPath))
            {
                using (Bitmap depth = GpuWallReferenceRenderer.RenderDepth(scene))
                {
                    depth.Save(depthPath, ImageFormat.Png);
                }
            }
            bool depthUsable = scene.DepthUsable;
            bool colorClose = delta.Mean <= 8.0 && delta.Max <= 245.0;
            bool passed = depthUsable && colorClose && scene.Slices.Count >= 240;
            reference.Dispose();
            gpu.Dispose();
            return new GpuWallValidation(gpuPath, scene, depthUsable, delta.Mean, delta.Max, passed);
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

        private GpuWallCamera CameraFromScene(DeadSignalFrameScene scene)
        {
            if (scene != null &&
                string.Equals(scene.MapId, "bunker", StringComparison.OrdinalIgnoreCase) &&
                scene.Cameras != null &&
                scene.Cameras.Length > 0 &&
                scene.Cameras[0] != null)
            {
                FrameSceneCamera cam = scene.Cameras[0];
                return new GpuWallCamera("live", cam.X, cam.Y, cam.Yaw, cam.Pitch, cam.Fov > 0.01 ? cam.Fov : Math.PI / 3.0);
            }
            return new GpuWallCamera("overlay", content.PlayerStartX, content.PlayerStartY, content.PlayerStartAngle, 0.0, Math.PI / 3.0);
        }

        private void RenderWallScene(GpuWallScene scene, bool linear, bool depthDebug)
        {
            EnsureTexture(linear);
            glViewport(0, 0, Math.Max(1, Width), Math.Max(1, Height));
            glDisable(GL_DEPTH_TEST);
            glMatrixMode(GL_PROJECTION);
            glLoadIdentity();
            glOrtho(0.0, Width, Height, 0.0, -1.0, 1.0);
            glMatrixMode(GL_MODELVIEW);
            glLoadIdentity();
            glClearColor(0.008f, 0.010f, 0.012f, 1.0f);
            glClear(GL_COLOR_BUFFER_BIT);
            DrawBackground(scene);
            if (assets == null || !assets.Has("textureAtlas")) return;
            glEnable(GL_TEXTURE_2D);
            glBindTexture(GL_TEXTURE_2D, textureId);
            glTexParameteri(GL_TEXTURE_2D, GL_TEXTURE_MIN_FILTER, linear ? GL_LINEAR : GL_NEAREST);
            glTexParameteri(GL_TEXTURE_2D, GL_TEXTURE_MAG_FILTER, linear ? GL_LINEAR : GL_NEAREST);
            glBegin(GL_QUADS);
            for (int i = 0; i < scene.Slices.Count; i++)
            {
                GpuWallSlice slice = scene.Slices[i];
                RectangleF tex = assets.TextureAtlasRect(slice.Texture);
                if (tex == RectangleF.Empty || textureWidth <= 0 || textureHeight <= 0) continue;
                float sx = (float)(tex.X + Clamp(slice.TextureU, 0.0, 0.999) * tex.Width);
                float u0 = sx / textureWidth;
                float u1 = (sx + Math.Max(1.0f, tex.Width / 96.0f)) / textureWidth;
                float v0 = tex.Y / textureHeight;
                float v1 = tex.Bottom / textureHeight;
                float shade = (float)slice.Shade;
                glColor4f(shade, shade, shade, 1f);
                glTexCoord2f(u0, v0); glVertex2f(slice.X, slice.Y);
                glTexCoord2f(u1, v0); glVertex2f(slice.X + slice.Width, slice.Y);
                glTexCoord2f(u1, v1); glVertex2f(slice.X + slice.Width, slice.Y + slice.Height);
                glTexCoord2f(u0, v1); glVertex2f(slice.X, slice.Y + slice.Height);
            }
            glEnd();
            glDisable(GL_TEXTURE_2D);
            glColor4f(1f, 1f, 1f, 1f);
        }

        private void DrawBackground(GpuWallScene scene)
        {
            glDisable(GL_TEXTURE_2D);
            DrawSolidRect(0, 0, Width, Math.Max(1, scene.Horizon), Color.FromArgb(16, 20, 27), Color.FromArgb(5, 7, 10));
            DrawSolidRect(0, scene.Horizon, Width, Math.Max(1, Height - scene.Horizon), Color.FromArgb(23, 21, 18), Color.FromArgb(3, 3, 3));
        }

        private static void DrawSolidRect(float x, float y, float w, float h, Color top, Color bottom)
        {
            if (w <= 0 || h <= 0) return;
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

        private static double Clamp(double value, double min, double max)
        {
            if (value < min) return min;
            if (value > max) return max;
            return value;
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
        private static extern void glClear(uint mask);

        [DllImport("opengl32.dll")]
        private static extern void glDisable(uint cap);

        [DllImport("opengl32.dll")]
        private static extern void glEnable(uint cap);

        [DllImport("opengl32.dll")]
        private static extern void glMatrixMode(uint mode);

        [DllImport("opengl32.dll")]
        private static extern void glLoadIdentity();

        [DllImport("opengl32.dll")]
        private static extern void glOrtho(double left, double right, double bottom, double top, double nearVal, double farVal);

        [DllImport("opengl32.dll")]
        private static extern void glBegin(uint mode);

        [DllImport("opengl32.dll")]
        private static extern void glEnd();

        [DllImport("opengl32.dll")]
        private static extern void glVertex2f(float x, float y);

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

    internal sealed class GpuWallCamera
    {
        public readonly string Name;
        public readonly double X;
        public readonly double Y;
        public readonly double Yaw;
        public readonly double Pitch;
        public readonly double Fov;

        public GpuWallCamera(string name, double x, double y, double yaw, double pitch, double fov)
        {
            Name = name ?? "";
            X = x;
            Y = y;
            Yaw = yaw;
            Pitch = pitch;
            Fov = fov <= 0.01 ? Math.PI / 3.0 : fov;
        }
    }

    internal sealed class GpuWallScene
    {
        public readonly int Width;
        public readonly int Height;
        public readonly int Horizon;
        public readonly GpuWallCamera Camera;
        public readonly List<GpuWallSlice> Slices;
        public readonly double[] DepthBuffer;

        private GpuWallScene(int width, int height, int horizon, GpuWallCamera camera, List<GpuWallSlice> slices, double[] depthBuffer)
        {
            Width = width;
            Height = height;
            Horizon = horizon;
            Camera = camera;
            Slices = slices;
            DepthBuffer = depthBuffer;
        }

        public bool DepthUsable
        {
            get
            {
                if (DepthBuffer == null || DepthBuffer.Length == 0) return false;
                int finite = 0;
                double min = double.MaxValue;
                double max = 0.0;
                for (int i = 0; i < DepthBuffer.Length; i++)
                {
                    double d = DepthBuffer[i];
                    if (double.IsNaN(d) || double.IsInfinity(d) || d <= 0.0) continue;
                    finite++;
                    if (d < min) min = d;
                    if (d > max) max = d;
                }
                return finite >= DepthBuffer.Length * 9 / 10 && min < 20.0 && max > min;
            }
        }

        public static GpuWallScene Build(NativeContent content, GpuWallCamera camera, int width, int height, int rayCount)
        {
            int w = Math.Max(1, width);
            int h = Math.Max(1, height);
            int count = Math.Max(32, rayCount);
            int horizon = (int)Math.Round(h / 2.0 + camera.Pitch);
            double[] depth = new double[count];
            List<GpuWallSlice> slices = new List<GpuWallSlice>(count);
            double strip = w / (double)count;
            double leftAngle = camera.Yaw - camera.Fov / 2.0;
            for (int ray = 0; ray < count; ray++)
            {
                double rayAngle = leftAngle + ((ray + 0.5) / count) * camera.Fov;
                double dirX = Math.Cos(rayAngle);
                double dirY = Math.Sin(rayAngle);
                GpuWallRayHit hit = CastRay(content, dirX, dirY, camera.X, camera.Y);
                double corrected = Math.Max(0.08, hit.Distance * Math.Cos(rayAngle - camera.Yaw));
                depth[ray] = corrected;
                int wallH = Math.Min(h * 6, (int)(h / corrected));
                int y = horizon - wallH / 2;
                int x = (int)Math.Floor(ray * strip);
                int nextX = (int)Math.Ceiling((ray + 1) * strip);
                int sliceW = Math.Max(1, nextX - x);
                int texture = WallTexture(content, hit);
                double shade = WallShade(corrected, hit.Side);
                slices.Add(new GpuWallSlice(x, y, sliceW, wallH, corrected, hit.TileX, hit.TileY, hit.Tile, hit.Side, texture, hit.Offset, shade));
            }
            return new GpuWallScene(w, h, horizon, camera, slices, depth);
        }

        private static GpuWallRayHit CastRay(NativeContent content, double rayDirX, double rayDirY, double originX, double originY)
        {
            int mapX = FastFloor(originX);
            int mapY = FastFloor(originY);
            double deltaDistX = Math.Abs(rayDirX) < 0.000001 ? 1e30 : Math.Abs(1.0 / rayDirX);
            double deltaDistY = Math.Abs(rayDirY) < 0.000001 ? 1e30 : Math.Abs(1.0 / rayDirY);
            int stepX;
            int stepY;
            double sideDistX;
            double sideDistY;
            if (rayDirX < 0)
            {
                stepX = -1;
                sideDistX = (originX - mapX) * deltaDistX;
            }
            else
            {
                stepX = 1;
                sideDistX = (mapX + 1.0 - originX) * deltaDistX;
            }
            if (rayDirY < 0)
            {
                stepY = -1;
                sideDistY = (originY - mapY) * deltaDistY;
            }
            else
            {
                stepY = 1;
                sideDistY = (mapY + 1.0 - originY) * deltaDistY;
            }
            int side = 0;
            double distance = 0.0;
            while (distance < 72.0)
            {
                if (sideDistX < sideDistY)
                {
                    distance = sideDistX;
                    sideDistX += deltaDistX;
                    mapX += stepX;
                    side = 1;
                }
                else
                {
                    distance = sideDistY;
                    sideDistY += deltaDistY;
                    mapY += stepY;
                    side = 0;
                }
                int tile = TileAt(content, mapX, mapY);
                if (tile > 0)
                {
                    double x = originX + rayDirX * distance;
                    double y = originY + rayDirY * distance;
                    return new GpuWallRayHit(Math.Max(0.01, distance), mapX, mapY, side, tile, x, y, side == 1 ? y - Math.Floor(y) : x - Math.Floor(x));
                }
            }
            return new GpuWallRayHit(72.0, 0, 0, 0, 0, 0.0, 0.0, 0.0);
        }

        private static int TileAt(NativeContent content, int x, int y)
        {
            if (content == null || !content.IsInside(x, y)) return 1;
            for (int i = 0; i < content.Doors.Count; i++)
            {
                DoorDef door = content.Doors[i];
                if (x >= door.X && x < door.X + door.W && y >= door.Y && y < door.Y + door.H) return 4;
            }
            return content.BaseMap[x, y];
        }

        private static int WallTexture(NativeContent content, GpuWallRayHit hit)
        {
            if (hit.Tile == 4) return 3;
            RoomDef room = RoomForCell(content, hit.TileX, hit.TileY);
            return TextureVariantForCell(room.WallTex, hit.TileX, hit.TileY, 31.0, 0.48);
        }

        private static RoomDef RoomForCell(NativeContent content, int x, int y)
        {
            double px = x + 0.5;
            double py = y + 0.5;
            for (int i = 0; i < content.Rooms.Count; i++)
            {
                RoomDef room = content.Rooms[i];
                if (px >= room.X && px < room.X + room.W && py >= room.Y && py < room.Y + room.H) return room;
            }
            return content.Rooms.Count > 0 ? content.Rooms[0] : new RoomDef { WallTex = 0 };
        }

        private static int TextureVariantForCell(int baseIndex, int x, int y, double salt, double chance)
        {
            if (baseIndex < 0 || baseIndex >= 16) return baseIndex;
            double hash = Math.Sin(x * 127.1 + y * 311.7 + salt * 74.7) * 43758.5453;
            hash -= Math.Floor(hash);
            return hash < chance ? baseIndex + 16 : baseIndex;
        }

        private static double WallShade(double corrected, int side)
        {
            double shadeAlpha = Clamp((corrected - 2.0) * 6.5, 0.0, 118.0);
            double shade = 1.0 - shadeAlpha / 255.0;
            if (side == 1) shade *= 1.0 - 42.0 / 255.0;
            return Clamp(shade, 0.33, 1.0);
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

    internal sealed class GpuWallSlice
    {
        public readonly int X;
        public readonly int Y;
        public readonly int Width;
        public readonly int Height;
        public readonly double Depth;
        public readonly int TileX;
        public readonly int TileY;
        public readonly int Tile;
        public readonly int Side;
        public readonly int Texture;
        public readonly double TextureU;
        public readonly double Shade;

        public GpuWallSlice(int x, int y, int width, int height, double depth, int tileX, int tileY, int tile, int side, int texture, double textureU, double shade)
        {
            X = x;
            Y = y;
            Width = width;
            Height = height;
            Depth = depth;
            TileX = tileX;
            TileY = tileY;
            Tile = tile;
            Side = side;
            Texture = texture;
            TextureU = textureU;
            Shade = shade;
        }
    }

    internal sealed class GpuWallRayHit
    {
        public readonly double Distance;
        public readonly int TileX;
        public readonly int TileY;
        public readonly int Side;
        public readonly int Tile;
        public readonly double WorldX;
        public readonly double WorldY;
        public readonly double Offset;

        public GpuWallRayHit(double distance, int tileX, int tileY, int side, int tile, double worldX, double worldY, double offset)
        {
            Distance = distance;
            TileX = tileX;
            TileY = tileY;
            Side = side;
            Tile = tile;
            WorldX = worldX;
            WorldY = worldY;
            Offset = offset;
        }
    }

    internal static class GpuWallReferenceRenderer
    {
        public static Bitmap Render(GpuWallScene scene, NativeAssets assets)
        {
            Bitmap bitmap = new Bitmap(scene.Width, scene.Height, PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(bitmap))
            {
                g.SmoothingMode = SmoothingMode.None;
                g.CompositingQuality = CompositingQuality.HighSpeed;
                g.PixelOffsetMode = PixelOffsetMode.Half;
                g.InterpolationMode = InterpolationMode.NearestNeighbor;
                using (LinearGradientBrush sky = new LinearGradientBrush(new Rectangle(0, 0, scene.Width, Math.Max(1, scene.Horizon)), Color.FromArgb(16, 20, 27), Color.FromArgb(5, 7, 10), 90f))
                {
                    g.FillRectangle(sky, 0, 0, scene.Width, Math.Max(1, scene.Horizon));
                }
                using (LinearGradientBrush floor = new LinearGradientBrush(new Rectangle(0, scene.Horizon, scene.Width, Math.Max(1, scene.Height - scene.Horizon)), Color.FromArgb(23, 21, 18), Color.FromArgb(3, 3, 3), 90f))
                {
                    g.FillRectangle(floor, 0, scene.Horizon, scene.Width, Math.Max(1, scene.Height - scene.Horizon));
                }
                for (int i = 0; i < scene.Slices.Count; i++)
                {
                    GpuWallSlice slice = scene.Slices[i];
                    Rectangle dest = new Rectangle(slice.X, slice.Y, slice.Width, slice.Height);
                    if (assets != null && assets.Has("textureAtlas"))
                    {
                        assets.DrawAtlasStrip(g, slice.Texture, (float)slice.TextureU, dest, 1f);
                        int alpha = (int)Math.Round((1.0 - slice.Shade) * 255.0);
                        if (alpha > 0)
                        {
                            using (SolidBrush shade = new SolidBrush(Color.FromArgb(Math.Max(0, Math.Min(230, alpha)), 0, 0, 0)))
                            {
                                g.FillRectangle(shade, dest);
                            }
                        }
                    }
                    else
                    {
                        using (SolidBrush fallback = new SolidBrush(Color.FromArgb(110, 98, 88)))
                        {
                            g.FillRectangle(fallback, dest);
                        }
                    }
                }
            }
            return bitmap;
        }

        public static Bitmap RenderDepth(GpuWallScene scene)
        {
            Bitmap bitmap = new Bitmap(scene.Width, scene.Height, PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(bitmap))
            {
                g.Clear(Color.FromArgb(10, 12, 14));
                for (int i = 0; i < scene.Slices.Count; i++)
                {
                    GpuWallSlice slice = scene.Slices[i];
                    int bright = (int)Math.Round(255.0 * (1.0 - Math.Min(1.0, slice.Depth / 36.0)));
                    Color c = Color.FromArgb(255, bright, Math.Max(18, bright / 2), 255 - bright / 3);
                    using (SolidBrush brush = new SolidBrush(c))
                    {
                        g.FillRectangle(brush, slice.X, 0, slice.Width, scene.Height);
                    }
                }
            }
            return bitmap;
        }
    }

    internal sealed class GpuWallValidation
    {
        public readonly string GpuCapturePath;
        public readonly GpuWallScene Scene;
        public readonly bool DepthUsable;
        public readonly double MeanColorDelta;
        public readonly double MaxColorDelta;
        public readonly bool Passed;

        public GpuWallValidation(string gpuCapturePath, GpuWallScene scene, bool depthUsable, double meanColorDelta, double maxColorDelta, bool passed)
        {
            GpuCapturePath = gpuCapturePath ?? "";
            Scene = scene;
            DepthUsable = depthUsable;
            MeanColorDelta = meanColorDelta;
            MaxColorDelta = maxColorDelta;
            Passed = passed;
        }
    }

    internal sealed class GpuWallImageDelta
    {
        public readonly double Mean;
        public readonly double Max;

        public GpuWallImageDelta(double mean, double max)
        {
            Mean = mean;
            Max = max;
        }

        public static GpuWallImageDelta Compare(Bitmap a, Bitmap b)
        {
            if (a == null || b == null || a.Width != b.Width || a.Height != b.Height) return new GpuWallImageDelta(999.0, 999.0);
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
            return new GpuWallImageDelta(count == 0 ? 999.0 : total / count, max);
        }
    }

    internal sealed class GpuWallTextureStability
    {
        public readonly int StableMatches;
        public readonly int ComparedSlices;
        public readonly double MaxOffsetJump;
        public readonly bool Passed;

        private GpuWallTextureStability(int stableMatches, int comparedSlices, double maxOffsetJump, bool passed)
        {
            StableMatches = stableMatches;
            ComparedSlices = comparedSlices;
            MaxOffsetJump = maxOffsetJump;
            Passed = passed;
        }

        public static GpuWallTextureStability Compare(GpuWallScene a, GpuWallScene b)
        {
            int count = Math.Min(a.Slices.Count, b.Slices.Count);
            int compared = 0;
            int stable = 0;
            double maxJump = 0.0;
            for (int i = 0; i < count; i++)
            {
                GpuWallSlice left = a.Slices[i];
                GpuWallSlice right = b.Slices[i];
                if (left.TileX != right.TileX || left.TileY != right.TileY || left.Side != right.Side || left.Texture != right.Texture) continue;
                compared++;
                double jump = Math.Abs(left.TextureU - right.TextureU);
                jump = Math.Min(jump, 1.0 - jump);
                if (jump > maxJump) maxJump = jump;
                if (jump < 0.28) stable++;
            }
            bool passed = compared >= Math.Max(32, count / 5) && stable >= compared * 4 / 5 && maxJump < 0.55;
            return new GpuWallTextureStability(stable, compared, maxJump, passed);
        }
    }
}
