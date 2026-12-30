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
    internal static class GpuSpritePassProbe
    {
        public static void Run(string buildName)
        {
            string cleanBuild = string.IsNullOrWhiteSpace(buildName) ? "Client" : buildName.Trim();
            string root = AppDomain.CurrentDomain.BaseDirectory;
            string stamp = DateTime.UtcNow.ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture);
            string outputDir = Path.Combine(root, "diagnostics", "gpu_sprite_pass", "gpu_sprite_pass_" + SafeName(cleanBuild) + "_" + stamp);
            Directory.CreateDirectory(outputDir);

            List<GpuSpriteSource> sprites = BuildProbeSprites();
            Exception failure = null;
            string nearestWindowed = Path.Combine(outputDir, "gpu_sprite_pass_nearest_windowed.png");
            string linearWindowed = Path.Combine(outputDir, "gpu_sprite_pass_linear_windowed.png");
            string nearestLarge = Path.Combine(outputDir, "gpu_sprite_pass_nearest_fullscreen_scale.png");
            GpuSpriteValidation nearestValidation = null;
            GpuSpriteValidation linearValidation = null;
            GpuSpriteValidation largeValidation = null;

            using (Form form = new Form())
            using (GpuSpritePassControl control = new GpuSpritePassControl(sprites))
            {
                form.Text = cleanBuild + " GPU Sprite Pass Probe";
                form.StartPosition = FormStartPosition.CenterScreen;
                form.ClientSize = new Size(960, 540);
                control.Dock = DockStyle.Fill;
                form.Controls.Add(control);
                form.Shown += delegate
                {
                    try
                    {
                        Application.DoEvents();
                        nearestValidation = control.CaptureFrame(nearestWindowed, false);
                        linearValidation = control.CaptureFrame(linearWindowed, true);
                        form.ClientSize = new Size(1280, 720);
                        Application.DoEvents();
                        largeValidation = control.CaptureFrame(nearestLarge, false);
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

            if (failure != null) throw new InvalidOperationException("GPU sprite pass probe failed.", failure);
            if (nearestValidation == null || linearValidation == null || largeValidation == null) throw new InvalidOperationException("GPU sprite pass probe did not produce validation data.");
            if (!nearestValidation.AlphaBlendPassed || !linearValidation.AlphaBlendPassed || !largeValidation.AlphaBlendPassed) throw new InvalidOperationException("GPU sprite pass alpha validation failed.");

            string manifestPath = Path.Combine(outputDir, "gpu_sprite_pass_manifest.csv");
            using (StreamWriter writer = new StreamWriter(manifestPath, false))
            {
                writer.WriteLine("label,source_path,atlas_x,atlas_y,atlas_w,atlas_h");
                for (int i = 0; i < sprites.Count; i++)
                {
                    GpuSpriteSource sprite = sprites[i];
                    writer.WriteLine(string.Join(",",
                        Csv(sprite.Label),
                        Csv(sprite.SourcePath),
                        sprite.AtlasRect.X.ToString(CultureInfo.InvariantCulture),
                        sprite.AtlasRect.Y.ToString(CultureInfo.InvariantCulture),
                        sprite.AtlasRect.Width.ToString(CultureInfo.InvariantCulture),
                        sprite.AtlasRect.Height.ToString(CultureInfo.InvariantCulture)));
                }
            }

            string reportPath = Path.Combine(outputDir, "gpu_sprite_pass_report.md");
            using (StreamWriter writer = new StreamWriter(reportPath, false))
            {
                writer.WriteLine("# GPU 2D Sprite Pass Probe");
                writer.WriteLine();
                writer.WriteLine("Build: `" + cleanBuild + "`");
                writer.WriteLine("Date UTC: `" + DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture) + "`");
                writer.WriteLine();
                writer.WriteLine("This probe uploads a small sprite atlas to the WGL/OpenGL test renderer and draws textured quads with alpha blending. The actual game world remains on the GDI renderer.");
                writer.WriteLine();
                writer.WriteLine("## Captures");
                writer.WriteLine();
                writer.WriteLine("- `gpu_sprite_pass_nearest_windowed.png`");
                writer.WriteLine("- `gpu_sprite_pass_linear_windowed.png`");
                writer.WriteLine("- `gpu_sprite_pass_nearest_fullscreen_scale.png`");
                writer.WriteLine();
                writer.WriteLine("## Validation");
                writer.WriteLine();
                writer.WriteLine("| Capture | Sampling | Size | Alpha corners |");
                writer.WriteLine("|---|---|---:|---|");
                WriteValidationRow(writer, nearestValidation);
                WriteValidationRow(writer, linearValidation);
                WriteValidationRow(writer, largeValidation);
                writer.WriteLine();
                writer.WriteLine("## Test Mode");
                writer.WriteLine();
                writer.WriteLine("Set `DEAD_SIGNAL_GPU_SPRITE_TEST=1` before launching the client and choose `Experimental GPU` to show a small GPU sprite overlay while the real game frame continues to be presented by GDI.");
            }

            Console.WriteLine("GPU sprite pass probe complete.");
            Console.WriteLine("Folder: " + outputDir);
            Console.WriteLine("Report: " + reportPath);
            Console.WriteLine("Nearest alpha validation: " + nearestValidation.AlphaBlendPassed.ToString(CultureInfo.InvariantCulture));
            Console.WriteLine("Linear alpha validation: " + linearValidation.AlphaBlendPassed.ToString(CultureInfo.InvariantCulture));
            Console.WriteLine("Fullscreen-scale alpha validation: " + largeValidation.AlphaBlendPassed.ToString(CultureInfo.InvariantCulture));
        }

        private static List<GpuSpriteSource> BuildProbeSprites()
        {
            DeadSignalTextureRegistry registry = DeadSignalTextureRegistry.Build();
            List<GpuSpriteSource> sprites = new List<GpuSpriteSource>();
            sprites.Add(GpuSpriteSource.CreateGeneratedAlphaTest());
            AddFirst(registry, sprites, "ui_icons", "input_controller_x");
            AddFirst(registry, sprites, "cards", "pink_pistol_card");
            AddFirst(registry, sprites, "pickups", "pickup");
            AddFirst(registry, sprites, "effects", "impact");
            AddFirst(registry, sprites, "weapons", "weapon_anim_sheet");
            AddFirst(registry, sprites, "zombies", "zombie_variant");
            AddFirst(registry, sprites, "soldiers", "colditz_guard_variant");
            if (sprites.Count < 4)
            {
                for (int i = 0; i < registry.Entries.Count && sprites.Count < 8; i++)
                {
                    TextureRegistryEntry entry = registry.Entries[i];
                    if (entry.Missing || entry.Width <= 0 || entry.Height <= 0) continue;
                    AddImageSprite(sprites, entry);
                }
            }
            GpuSpriteAtlasBuilder.BuildAtlas(sprites);
            return sprites;
        }

        private static void AddFirst(DeadSignalTextureRegistry registry, List<GpuSpriteSource> sprites, string group, string contains)
        {
            for (int i = 0; i < registry.Entries.Count; i++)
            {
                TextureRegistryEntry entry = registry.Entries[i];
                if (entry.Missing || entry.Width <= 0 || entry.Height <= 0) continue;
                if (!string.Equals(entry.AtlasGroup, group, StringComparison.OrdinalIgnoreCase)) continue;
                if ((entry.SourcePath ?? "").IndexOf(contains, StringComparison.OrdinalIgnoreCase) < 0 && (entry.Id ?? "").IndexOf(contains, StringComparison.OrdinalIgnoreCase) < 0) continue;
                AddImageSprite(sprites, entry);
                return;
            }
        }

        private static void AddImageSprite(List<GpuSpriteSource> sprites, TextureRegistryEntry entry)
        {
            string full = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, entry.SourcePath.Replace('/', Path.DirectorySeparatorChar));
            if (!File.Exists(full)) return;
            try
            {
                using (Bitmap raw = new Bitmap(full))
                {
                    Bitmap bitmap = new Bitmap(96, 96, PixelFormat.Format32bppPArgb);
                    using (Graphics g = Graphics.FromImage(bitmap))
                    {
                        g.Clear(Color.Transparent);
                        g.InterpolationMode = InterpolationMode.NearestNeighbor;
                        Rectangle dest = Fit(raw.Width, raw.Height, 96, 96);
                        g.DrawImage(raw, dest);
                    }
                    ClearEdgeBackground(bitmap);
                    sprites.Add(new GpuSpriteSource(Path.GetFileNameWithoutExtension(entry.SourcePath), entry.SourcePath, bitmap, false));
                }
            }
            catch
            {
            }
        }

        private static Rectangle Fit(int sourceW, int sourceH, int targetW, int targetH)
        {
            if (sourceW <= 0 || sourceH <= 0) return new Rectangle(0, 0, targetW, targetH);
            double scale = Math.Min((double)targetW / sourceW, (double)targetH / sourceH);
            int w = Math.Max(1, (int)Math.Round(sourceW * scale));
            int h = Math.Max(1, (int)Math.Round(sourceH * scale));
            return new Rectangle((targetW - w) / 2, (targetH - h) / 2, w, h);
        }

        private static void ClearEdgeBackground(Bitmap bitmap)
        {
            int width = bitmap.Width;
            int height = bitmap.Height;
            bool[] visited = new bool[width * height];
            int[] queue = new int[width * height];
            int head = 0;
            int tail = 0;
            Action<int, int> enqueue = delegate(int x, int y)
            {
                if (x < 0 || y < 0 || x >= width || y >= height) return;
                int index = y * width + x;
                if (visited[index]) return;
                Color c = bitmap.GetPixel(x, y);
                if (!IsDisposableEdgeBackground(c)) return;
                visited[index] = true;
                queue[tail++] = index;
            };
            for (int x = 0; x < width; x++)
            {
                enqueue(x, 0);
                enqueue(x, height - 1);
            }
            for (int y = 1; y < height - 1; y++)
            {
                enqueue(0, y);
                enqueue(width - 1, y);
            }
            while (head < tail)
            {
                int index = queue[head++];
                int x = index % width;
                int y = index / width;
                bitmap.SetPixel(x, y, Color.Transparent);
                enqueue(x + 1, y);
                enqueue(x - 1, y);
                enqueue(x, y + 1);
                enqueue(x, y - 1);
            }
        }

        private static bool IsDisposableEdgeBackground(Color c)
        {
            if (c.A < 16) return true;
            if (c.G > 205 && c.R < 70 && c.B < 90) return true;
            if (c.R > 222 && c.G > 222 && c.B > 214) return true;
            return false;
        }

        private static void WriteValidationRow(StreamWriter writer, GpuSpriteValidation validation)
        {
            writer.WriteLine("| `" + Path.GetFileName(validation.FileName) + "` | `" + validation.Sampling + "` | " + validation.Width.ToString(CultureInfo.InvariantCulture) + "x" + validation.Height.ToString(CultureInfo.InvariantCulture) + " | " + (validation.AlphaBlendPassed ? "pass" : "fail") + " |");
        }

        private static string Csv(string value)
        {
            value = value ?? "";
            return "\"" + value.Replace("\"", "\"\"") + "\"";
        }

        private static string SafeName(string value)
        {
            foreach (char c in Path.GetInvalidFileNameChars()) value = value.Replace(c, '_');
            return value.Replace(' ', '_');
        }
    }

    internal sealed class GpuSpritePassControl : Control
    {
        private const int AtlasSize = 512;
        private readonly List<GpuSpriteSource> sprites;
        private Bitmap atlas;
        private IntPtr deviceContext = IntPtr.Zero;
        private IntPtr renderContext = IntPtr.Zero;
        private bool initialized;
        private bool initializationFailed;
        private int textureId;
        private bool textureReady;
        private Rectangle alphaProbeRect;

        public GpuSpritePassControl(List<GpuSpriteSource> sprites)
        {
            this.sprites = sprites ?? GpuSpriteSource.CreateOverlaySprites();
            if (this.sprites.Count == 0) this.sprites.Add(GpuSpriteSource.CreateGeneratedAlphaTest());
            GpuSpriteAtlasBuilder.BuildAtlas(this.sprites);
            atlas = GpuSpriteAtlasBuilder.ComposeAtlas(this.sprites, AtlasSize, AtlasSize);
            SetStyle(ControlStyles.Opaque | ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint, true);
            BackColor = Color.Black;
        }

        public static GpuSpritePassControl CreateOverlayControl()
        {
            return new GpuSpritePassControl(GpuSpriteSource.CreateOverlaySprites());
        }

        public bool RenderOverlay(bool linear)
        {
            if (IsDisposed || !IsHandleCreated || Width <= 0 || Height <= 0) return false;
            if (!EnsureOpenGl()) return false;
            if (!wglMakeCurrent(deviceContext, renderContext)) return false;
            RenderScene(linear);
            bool swapped = SwapBuffers(deviceContext);
            wglMakeCurrent(IntPtr.Zero, IntPtr.Zero);
            return swapped;
        }

        public GpuSpriteValidation CaptureFrame(string path, bool linear)
        {
            if (!IsHandleCreated) CreateControl();
            if (!EnsureOpenGl()) throw new InvalidOperationException("OpenGL context could not be created for GPU sprite pass.");
            if (!wglMakeCurrent(deviceContext, renderContext)) throw new InvalidOperationException("OpenGL context could not be made current.");
            RenderScene(linear);
            Bitmap bitmap = ReadPixels();
            bool swapped = SwapBuffers(deviceContext);
            wglMakeCurrent(IntPtr.Zero, IntPtr.Zero);
            if (!swapped) throw new InvalidOperationException("OpenGL sprite pass could not swap buffers.");
            bitmap.Save(path, ImageFormat.Png);
            bool alphaOk = ValidateAlphaProbe(bitmap);
            GpuSpriteValidation validation = new GpuSpriteValidation(path, linear ? "linear" : "nearest", bitmap.Width, bitmap.Height, alphaOk);
            bitmap.Dispose();
            return validation;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            RenderOverlay(false);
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
            if (atlas != null)
            {
                atlas.Dispose();
                atlas = null;
            }
            for (int i = 0; i < sprites.Count; i++) sprites[i].Dispose();
            base.Dispose(disposing);
        }

        private void RenderScene(bool linear)
        {
            EnsureTexture(linear);
            glViewport(0, 0, Math.Max(1, Width), Math.Max(1, Height));
            glDisable(GL_DEPTH_TEST);
            glMatrixMode(GL_PROJECTION);
            glLoadIdentity();
            glOrtho(0.0, Width, Height, 0.0, -1.0, 1.0);
            glMatrixMode(GL_MODELVIEW);
            glLoadIdentity();
            glClearColor(0.015f, 0.018f, 0.024f, 1.0f);
            glClear(GL_COLOR_BUFFER_BIT);
            DrawCheckerboard();
            glEnable(GL_BLEND);
            glBlendFunc(GL_SRC_ALPHA, GL_ONE_MINUS_SRC_ALPHA);
            glEnable(GL_TEXTURE_2D);
            glBindTexture(GL_TEXTURE_2D, textureId);
            glColor4f(1f, 1f, 1f, 1f);
            int count = Math.Min(8, sprites.Count);
            float scale = Math.Max(0.72f, Math.Min(1.35f, Width / 960f));
            float size = 92f * scale;
            float gap = 18f * scale;
            float startX = 38f * scale;
            float y = 86f * scale;
            for (int i = 0; i < count; i++)
            {
                float x = startX + i * (size + gap);
                if (x + size > Width - 24) break;
                DrawSprite(sprites[i], x, y, size, size);
                if (sprites[i].AlphaProbe)
                {
                    alphaProbeRect = new Rectangle((int)Math.Round(x), (int)Math.Round(y), (int)Math.Round(size), (int)Math.Round(size));
                }
            }
            glDisable(GL_TEXTURE_2D);
            glDisable(GL_BLEND);
            DrawBars(linear);
        }

        private void DrawCheckerboard()
        {
            int tile = Math.Max(16, Width / 40);
            for (int y = 0; y < Height; y += tile)
            {
                for (int x = 0; x < Width; x += tile)
                {
                    bool alt = ((x / tile) + (y / tile)) % 2 == 0;
                    glColor4f(alt ? 0.12f : 0.07f, alt ? 0.13f : 0.08f, alt ? 0.15f : 0.10f, 1f);
                    DrawSolidQuad(x, y, Math.Min(tile, Width - x), Math.Min(tile, Height - y));
                }
            }
        }

        private void DrawBars(bool linear)
        {
            glColor4f(linear ? 0.18f : 0.74f, linear ? 0.54f : 0.62f, linear ? 0.88f : 0.24f, 1f);
            DrawSolidQuad(0, 0, Width, Math.Max(8, Height / 48));
            DrawSolidQuad(0, Height - Math.Max(8, Height / 48), Width, Math.Max(8, Height / 48));
            glColor4f(0.96f, 0.82f, 0.42f, 1f);
            DrawSolidQuad(34, 38, Math.Max(160, Width / 4), 5);
            DrawSolidQuad(34, 46, Math.Max(90, Width / 7), 5);
        }

        private void DrawSprite(GpuSpriteSource sprite, float x, float y, float w, float h)
        {
            Rectangle r = sprite.AtlasRect;
            float u0 = r.X / (float)AtlasSize;
            float v0 = r.Y / (float)AtlasSize;
            float u1 = (r.X + r.Width) / (float)AtlasSize;
            float v1 = (r.Y + r.Height) / (float)AtlasSize;
            glBegin(GL_QUADS);
            glTexCoord2f(u0, v0); glVertex2f(x, y);
            glTexCoord2f(u1, v0); glVertex2f(x + w, y);
            glTexCoord2f(u1, v1); glVertex2f(x + w, y + h);
            glTexCoord2f(u0, v1); glVertex2f(x, y + h);
            glEnd();
        }

        private static void DrawSolidQuad(float x, float y, float w, float h)
        {
            glBegin(GL_QUADS);
            glVertex2f(x, y);
            glVertex2f(x + w, y);
            glVertex2f(x + w, y + h);
            glVertex2f(x, y + h);
            glEnd();
        }

        private bool ValidateAlphaProbe(Bitmap bitmap)
        {
            if (bitmap == null || alphaProbeRect.Width <= 0 || alphaProbeRect.Height <= 0) return false;
            int sx = Math.Max(0, Math.Min(bitmap.Width - 1, alphaProbeRect.X + Math.Max(2, alphaProbeRect.Width / 16)));
            int sy = Math.Max(0, Math.Min(bitmap.Height - 1, alphaProbeRect.Y + Math.Max(2, alphaProbeRect.Height / 16)));
            Color c = bitmap.GetPixel(sx, sy);
            return !(c.R < 16 && c.G < 16 && c.B < 16);
        }

        private void EnsureTexture(bool linear)
        {
            if (textureReady)
            {
                glBindTexture(GL_TEXTURE_2D, textureId);
                SetTextureSampling(linear);
                return;
            }
            int[] ids = new int[1];
            glGenTextures(1, ids);
            textureId = ids[0];
            glBindTexture(GL_TEXTURE_2D, textureId);
            SetTextureSampling(linear);
            byte[] pixels = BitmapToRgba(atlas);
            GCHandle handle = GCHandle.Alloc(pixels, GCHandleType.Pinned);
            try
            {
                glTexImage2D(GL_TEXTURE_2D, 0, GL_RGBA, atlas.Width, atlas.Height, 0, GL_RGBA, GL_UNSIGNED_BYTE, handle.AddrOfPinnedObject());
            }
            finally
            {
                handle.Free();
            }
            textureReady = true;
        }

        private static void SetTextureSampling(bool linear)
        {
            int filter = linear ? GL_LINEAR : GL_NEAREST;
            glTexParameteri(GL_TEXTURE_2D, GL_TEXTURE_MIN_FILTER, filter);
            glTexParameteri(GL_TEXTURE_2D, GL_TEXTURE_MAG_FILTER, filter);
            glTexParameteri(GL_TEXTURE_2D, GL_TEXTURE_WRAP_S, GL_CLAMP);
            glTexParameteri(GL_TEXTURE_2D, GL_TEXTURE_WRAP_T, GL_CLAMP);
        }

        private Bitmap ReadPixels()
        {
            int w = Math.Max(1, Width);
            int h = Math.Max(1, Height);
            byte[] pixels = new byte[w * h * 4];
            GCHandle handle = GCHandle.Alloc(pixels, GCHandleType.Pinned);
            try
            {
                glReadPixels(0, 0, w, h, GL_RGBA, GL_UNSIGNED_BYTE, handle.AddrOfPinnedObject());
            }
            finally
            {
                handle.Free();
            }
            Bitmap bitmap = new Bitmap(w, h, PixelFormat.Format32bppPArgb);
            for (int y = 0; y < h; y++)
            {
                int sourceY = h - 1 - y;
                for (int x = 0; x < w; x++)
                {
                    int o = (sourceY * w + x) * 4;
                    bitmap.SetPixel(x, y, Color.FromArgb(pixels[o + 3], pixels[o], pixels[o + 1], pixels[o + 2]));
                }
            }
            return bitmap;
        }

        private static byte[] BitmapToRgba(Bitmap bitmap)
        {
            byte[] rgba = new byte[bitmap.Width * bitmap.Height * 4];
            for (int y = 0; y < bitmap.Height; y++)
            {
                for (int x = 0; x < bitmap.Width; x++)
                {
                    Color c = bitmap.GetPixel(x, y);
                    int o = (y * bitmap.Width + x) * 4;
                    rgba[o] = c.R;
                    rgba[o + 1] = c.G;
                    rgba[o + 2] = c.B;
                    rgba[o + 3] = c.A;
                }
            }
            return rgba;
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
            if (renderContext != IntPtr.Zero && deviceContext != IntPtr.Zero)
            {
                wglMakeCurrent(deviceContext, renderContext);
                if (textureId != 0)
                {
                    int[] ids = new int[] { textureId };
                    glDeleteTextures(1, ids);
                    textureId = 0;
                }
                wglMakeCurrent(IntPtr.Zero, IntPtr.Zero);
            }
            if (renderContext != IntPtr.Zero)
            {
                wglDeleteContext(renderContext);
                renderContext = IntPtr.Zero;
            }
            if (deviceContext != IntPtr.Zero)
            {
                ReleaseDC(Handle, deviceContext);
                deviceContext = IntPtr.Zero;
            }
            initialized = false;
            textureReady = false;
        }

        private const int PFD_TYPE_RGBA = 0;
        private const int PFD_MAIN_PLANE = 0;
        private const uint PFD_DRAW_TO_WINDOW = 0x00000004;
        private const uint PFD_SUPPORT_OPENGL = 0x00000020;
        private const uint PFD_DOUBLEBUFFER = 0x00000001;
        private const uint GL_COLOR_BUFFER_BIT = 0x00004000;
        private const uint GL_DEPTH_TEST = 0x0B71;
        private const uint GL_TEXTURE_2D = 0x0DE1;
        private const uint GL_BLEND = 0x0BE2;
        private const uint GL_SRC_ALPHA = 0x0302;
        private const uint GL_ONE_MINUS_SRC_ALPHA = 0x0303;
        private const uint GL_PROJECTION = 0x1701;
        private const uint GL_MODELVIEW = 0x1700;
        private const uint GL_QUADS = 0x0007;
        private const int GL_TEXTURE_MIN_FILTER = 0x2801;
        private const int GL_TEXTURE_MAG_FILTER = 0x2800;
        private const int GL_TEXTURE_WRAP_S = 0x2802;
        private const int GL_TEXTURE_WRAP_T = 0x2803;
        private const int GL_NEAREST = 0x2600;
        private const int GL_LINEAR = 0x2601;
        private const int GL_CLAMP = 0x2900;
        private const int GL_RGBA = 0x1908;
        private const int GL_UNSIGNED_BYTE = 0x1401;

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
        private static extern void glBlendFunc(uint sfactor, uint dfactor);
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
        private static extern void glTexCoord2f(float s, float t);
        [DllImport("opengl32.dll")]
        private static extern void glVertex2f(float x, float y);
        [DllImport("opengl32.dll")]
        private static extern void glColor4f(float red, float green, float blue, float alpha);
        [DllImport("opengl32.dll")]
        private static extern void glGenTextures(int n, int[] textures);
        [DllImport("opengl32.dll")]
        private static extern void glDeleteTextures(int n, int[] textures);
        [DllImport("opengl32.dll")]
        private static extern void glBindTexture(uint target, int texture);
        [DllImport("opengl32.dll")]
        private static extern void glTexParameteri(uint target, int pname, int param);
        [DllImport("opengl32.dll")]
        private static extern void glTexImage2D(uint target, int level, int internalformat, int width, int height, int border, int format, int type, IntPtr pixels);
        [DllImport("opengl32.dll")]
        private static extern void glReadPixels(int x, int y, int width, int height, int format, int type, IntPtr pixels);
    }

    internal static class GpuSpriteAtlasBuilder
    {
        public static void BuildAtlas(List<GpuSpriteSource> sprites)
        {
            int x = 0;
            int y = 0;
            int rowH = 0;
            const int padding = 4;
            const int atlasW = 512;
            for (int i = 0; i < sprites.Count; i++)
            {
                GpuSpriteSource sprite = sprites[i];
                int w = Math.Max(1, sprite.Bitmap.Width);
                int h = Math.Max(1, sprite.Bitmap.Height);
                if (x > 0 && x + w > atlasW)
                {
                    x = 0;
                    y += rowH + padding;
                    rowH = 0;
                }
                sprite.AtlasRect = new Rectangle(x, y, w, h);
                x += w + padding;
                if (h > rowH) rowH = h;
            }
        }

        public static Bitmap ComposeAtlas(List<GpuSpriteSource> sprites, int width, int height)
        {
            Bitmap atlas = new Bitmap(width, height, PixelFormat.Format32bppPArgb);
            using (Graphics g = Graphics.FromImage(atlas))
            {
                g.Clear(Color.Transparent);
                g.CompositingMode = CompositingMode.SourceOver;
                g.InterpolationMode = InterpolationMode.NearestNeighbor;
                for (int i = 0; i < sprites.Count; i++)
                {
                    GpuSpriteSource sprite = sprites[i];
                    g.DrawImageUnscaled(sprite.Bitmap, sprite.AtlasRect.X, sprite.AtlasRect.Y);
                }
            }
            return atlas;
        }
    }

    internal sealed class GpuSpriteSource : IDisposable
    {
        public readonly string Label;
        public readonly string SourcePath;
        public readonly Bitmap Bitmap;
        public readonly bool AlphaProbe;
        public Rectangle AtlasRect;

        public GpuSpriteSource(string label, string sourcePath, Bitmap bitmap, bool alphaProbe)
        {
            Label = label ?? "";
            SourcePath = sourcePath ?? "";
            Bitmap = bitmap;
            AlphaProbe = alphaProbe;
        }

        public static GpuSpriteSource CreateGeneratedAlphaTest()
        {
            Bitmap bitmap = new Bitmap(96, 96, PixelFormat.Format32bppPArgb);
            using (Graphics g = Graphics.FromImage(bitmap))
            {
                g.Clear(Color.Transparent);
                g.SmoothingMode = SmoothingMode.None;
                using (SolidBrush red = new SolidBrush(Color.FromArgb(255, 226, 48, 54)))
                using (SolidBrush gold = new SolidBrush(Color.FromArgb(255, 248, 204, 88)))
                using (Pen black = new Pen(Color.FromArgb(230, 12, 12, 12), 5f))
                {
                    g.FillEllipse(red, 18, 18, 60, 60);
                    g.DrawEllipse(black, 18, 18, 60, 60);
                    g.FillRectangle(gold, 43, 10, 10, 76);
                    g.FillRectangle(gold, 10, 43, 76, 10);
                }
            }
            return new GpuSpriteSource("generated_alpha_probe", "generated://alpha_probe", bitmap, true);
        }

        public static List<GpuSpriteSource> CreateOverlaySprites()
        {
            List<GpuSpriteSource> sprites = new List<GpuSpriteSource>();
            sprites.Add(CreateGeneratedAlphaTest());
            Bitmap blue = new Bitmap(96, 96, PixelFormat.Format32bppPArgb);
            using (Graphics g = Graphics.FromImage(blue))
            {
                g.Clear(Color.Transparent);
                using (SolidBrush b = new SolidBrush(Color.FromArgb(235, 66, 184, 246))) g.FillRectangle(b, 16, 16, 64, 64);
                using (Pen p = new Pen(Color.White, 6f)) g.DrawRectangle(p, 16, 16, 64, 64);
            }
            sprites.Add(new GpuSpriteSource("generated_hud_quad", "generated://hud_quad", blue, false));
            Bitmap green = new Bitmap(96, 96, PixelFormat.Format32bppPArgb);
            using (Graphics g = Graphics.FromImage(green))
            {
                g.Clear(Color.Transparent);
                using (SolidBrush b = new SolidBrush(Color.FromArgb(235, 97, 235, 139))) g.FillPolygon(b, new Point[] { new Point(48, 8), new Point(88, 78), new Point(8, 78) });
                using (Pen p = new Pen(Color.FromArgb(240, 8, 24, 18), 5f)) g.DrawPolygon(p, new Point[] { new Point(48, 8), new Point(88, 78), new Point(8, 78) });
            }
            sprites.Add(new GpuSpriteSource("generated_sprite_quad", "generated://sprite_quad", green, false));
            BuildAtlas(sprites);
            return sprites;
        }

        private static void BuildAtlas(List<GpuSpriteSource> sprites)
        {
            GpuSpriteAtlasBuilder.BuildAtlas(sprites);
        }

        public void Dispose()
        {
            if (Bitmap != null) Bitmap.Dispose();
        }
    }

    internal sealed class GpuSpriteValidation
    {
        public readonly string FileName;
        public readonly string Sampling;
        public readonly int Width;
        public readonly int Height;
        public readonly bool AlphaBlendPassed;

        public GpuSpriteValidation(string fileName, string sampling, int width, int height, bool alphaBlendPassed)
        {
            FileName = fileName ?? "";
            Sampling = sampling ?? "";
            Width = width;
            Height = height;
            AlphaBlendPassed = alphaBlendPassed;
        }
    }
}
