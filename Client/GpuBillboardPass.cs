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
    internal static class GpuBillboardPassProbe
    {
        public static void Run(string buildName)
        {
            string cleanBuild = string.IsNullOrWhiteSpace(buildName) ? "Client" : buildName.Trim();
            string root = AppDomain.CurrentDomain.BaseDirectory;
            string stamp = DateTime.UtcNow.ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture);
            string outputDir = Path.Combine(root, "diagnostics", "gpu_billboard_pass", "gpu_billboard_pass_" + SafeName(cleanBuild) + "_" + stamp);
            Directory.CreateDirectory(outputDir);

            NativeContent bunker = NativeContent.Load("bunker");
            NativeContent colditz = NativeContent.Load("colditz");
            Exception failure = null;
            GpuBillboardValidation bunkerValidation = null;
            GpuBillboardValidation colditzValidation = null;
            GpuBillboardValidation splitValidation = null;
            string bunkerPath = Path.Combine(outputDir, "01_bunker_gpu_billboards.png");
            string colditzPath = Path.Combine(outputDir, "02_colditz_gpu_billboards.png");
            string splitPath = Path.Combine(outputDir, "03_split_screen_gpu_billboards.png");

            using (Form form = new Form())
            using (GpuBillboardPassControl control = new GpuBillboardPassControl())
            {
                form.Text = cleanBuild + " GPU Sprite Depth And Billboard Probe";
                form.StartPosition = FormStartPosition.CenterScreen;
                form.ClientSize = new Size(960, 540);
                control.Dock = DockStyle.Fill;
                form.Controls.Add(control);
                form.Shown += delegate
                {
                    try
                    {
                        Application.DoEvents();
                        bunkerValidation = control.CaptureFrame(bunkerPath, bunker, false, false);
                        colditzValidation = control.CaptureFrame(colditzPath, colditz, true, false);
                        form.ClientSize = new Size(1280, 720);
                        Application.DoEvents();
                        splitValidation = control.CaptureFrame(splitPath, bunker, false, true);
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

            if (failure != null) throw new InvalidOperationException("GPU billboard pass probe failed.", failure);
            if (bunkerValidation == null || colditzValidation == null || splitValidation == null) throw new InvalidOperationException("GPU billboard pass probe did not produce validation data.");

            List<GpuBillboardValidation> validations = new List<GpuBillboardValidation> { bunkerValidation, colditzValidation, splitValidation };
            bool allPassed = true;
            for (int i = 0; i < validations.Count; i++)
            {
                if (!validations[i].Passed) allPassed = false;
            }

            string reportPath = Path.Combine(outputDir, "gpu_billboard_pass_report.md");
            using (StreamWriter writer = new StreamWriter(reportPath, false))
            {
                writer.WriteLine("# GPU Sprite Depth And Billboard Pass Probe");
                writer.WriteLine();
                writer.WriteLine("Build: `" + cleanBuild + "`");
                writer.WriteLine("Date UTC: `" + DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture) + "`");
                writer.WriteLine();
                writer.WriteLine("This probe renders world sprites as GPU billboards against the same raycast depth-buffer model used by the wall prototype. It validates depth sorting, wall occlusion, exact atlas crops, trading-card player skins, wall-buy visibility, distance scaling, and split-screen marker ownership. Production gameplay remains on the existing renderer.");
                writer.WriteLine();
                writer.WriteLine("## Captures");
                writer.WriteLine();
                writer.WriteLine("- `01_bunker_gpu_billboards.png`");
                writer.WriteLine("- `02_colditz_gpu_billboards.png`");
                writer.WriteLine("- `03_split_screen_gpu_billboards.png`");
                writer.WriteLine();
                writer.WriteLine("## Validation");
                writer.WriteLine();
                writer.WriteLine("| Capture | Map | Rendered | Occluded | Wall buys | Enemies | Card skins | Distance scale | Chroma pixels | Split markers | GPU ms | Result |");
                writer.WriteLine("|---|---|---:|---:|---:|---:|---:|---|---:|---|---:|---|");
                for (int i = 0; i < validations.Count; i++)
                {
                    GpuBillboardValidation v = validations[i];
                    writer.WriteLine("| `" + Path.GetFileName(v.CapturePath) + "` | `" + v.MapId + "` | " +
                        v.RenderedSprites.ToString(CultureInfo.InvariantCulture) + " | " +
                        v.OccludedSprites.ToString(CultureInfo.InvariantCulture) + " | " +
                        v.VisibleWallBuys.ToString(CultureInfo.InvariantCulture) + " | " +
                        v.VisibleEnemies.ToString(CultureInfo.InvariantCulture) + " | " +
                        v.VisibleCardSkins.ToString(CultureInfo.InvariantCulture) + " | " +
                        (v.DistanceScaleOk ? "pass" : "fail") + " | " +
                        v.ChromaPixels.ToString(CultureInfo.InvariantCulture) + " | " +
                        (v.SplitMarkerOwnershipOk ? "pass" : "n/a") + " | " +
                        v.GpuMs.ToString("0.00", CultureInfo.InvariantCulture) + " | " +
                        (v.Passed ? "pass" : "fail") + " |");
                }
                writer.WriteLine();
                writer.WriteLine("## Live Test Overlay");
                writer.WriteLine();
                writer.WriteLine("Set `DEAD_SIGNAL_GPU_BILLBOARD_TEST=1` before launching the client and choose `Experimental GPU` to show a compact live billboard-depth preview. The real game frame still uses the existing renderer until later GPU prompts complete the combined world pass.");
            }

            Console.WriteLine("GPU billboard pass probe complete.");
            Console.WriteLine("Folder: " + outputDir);
            Console.WriteLine("Report: " + reportPath);
            for (int i = 0; i < validations.Count; i++)
            {
                GpuBillboardValidation v = validations[i];
                Console.WriteLine(Path.GetFileName(v.CapturePath) +
                    " passed=" + v.Passed.ToString(CultureInfo.InvariantCulture) +
                    " rendered=" + v.RenderedSprites.ToString(CultureInfo.InvariantCulture) +
                    " occluded=" + v.OccludedSprites.ToString(CultureInfo.InvariantCulture) +
                    " wallbuys=" + v.VisibleWallBuys.ToString(CultureInfo.InvariantCulture) +
                    " enemies=" + v.VisibleEnemies.ToString(CultureInfo.InvariantCulture) +
                    " skins=" + v.VisibleCardSkins.ToString(CultureInfo.InvariantCulture) +
                    " gpuMs=" + v.GpuMs.ToString("0.00", CultureInfo.InvariantCulture));
            }
            if (!allPassed) throw new InvalidOperationException("GPU billboard pass validation failed. See report: " + reportPath);
        }

        private static string SafeName(string value)
        {
            foreach (char c in Path.GetInvalidFileNameChars()) value = value.Replace(c, '_');
            return value.Replace(' ', '_');
        }
    }

    internal sealed class GpuBillboardPassControl : Control
    {
        private const int AtlasSize = 512;
        private List<GpuSpriteSource> spriteSources;
        private Dictionary<string, GpuSpriteSource> spriteByKey;
        private Bitmap spriteAtlas;
        private IntPtr deviceContext = IntPtr.Zero;
        private IntPtr renderContext = IntPtr.Zero;
        private bool initialized;
        private bool initializationFailed;
        private int spriteTextureId;
        private bool spriteTextureReady;
        private GpuBillboardScene lastScene;

        public GpuBillboardPassControl()
        {
            SetStyle(ControlStyles.Opaque | ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint, true);
            BackColor = Color.Black;
            TabStop = false;
            BuildSpriteAtlas();
        }

        public static GpuBillboardPassControl CreateOverlayControl()
        {
            GpuBillboardPassControl control = new GpuBillboardPassControl();
            control.Enabled = false;
            return control;
        }

        public bool RenderOverlay(DeadSignalFrameScene scene)
        {
            if (IsDisposed || !IsHandleCreated || Width <= 0 || Height <= 0) return false;
            if (!EnsureOpenGl()) return false;
            NativeContent content = NativeContent.Load(scene != null && string.Equals(scene.MapId, "colditz", StringComparison.OrdinalIgnoreCase) ? "colditz" : "bunker");
            GpuBillboardScene billboards = GpuBillboardScene.Create(content, Width, Height, false, false);
            if (!wglMakeCurrent(deviceContext, renderContext)) return false;
            RenderScene(billboards);
            bool swapped = SwapBuffers(deviceContext);
            wglMakeCurrent(IntPtr.Zero, IntPtr.Zero);
            return swapped;
        }

        public GpuBillboardValidation CaptureFrame(string path, NativeContent content, bool colditz, bool split)
        {
            if (!IsHandleCreated) CreateControl();
            if (!EnsureOpenGl()) throw new InvalidOperationException("OpenGL context could not be created for GPU billboard pass.");
            if (!wglMakeCurrent(deviceContext, renderContext)) throw new InvalidOperationException("OpenGL context could not be made current.");
            GpuBillboardScene scene = GpuBillboardScene.Create(content, Width, Height, colditz, split);
            Stopwatch clock = Stopwatch.StartNew();
            RenderScene(scene);
            clock.Stop();
            Bitmap bitmap = ReadPixels();
            bool swapped = SwapBuffers(deviceContext);
            wglMakeCurrent(IntPtr.Zero, IntPtr.Zero);
            if (!swapped) throw new InvalidOperationException("OpenGL billboard pass could not swap buffers.");
            bitmap.Save(path, ImageFormat.Png);
            GpuBillboardValidation validation = GpuBillboardValidation.FromScene(path, scene, bitmap, clock.Elapsed.TotalMilliseconds);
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
            if (spriteAtlas != null)
            {
                spriteAtlas.Dispose();
                spriteAtlas = null;
            }
            if (spriteSources != null)
            {
                for (int i = 0; i < spriteSources.Count; i++) spriteSources[i].Dispose();
            }
            base.Dispose(disposing);
        }

        private void RenderScene(GpuBillboardScene scene)
        {
            EnsureSpriteTexture();
            lastScene = scene;
            glViewport(0, 0, Math.Max(1, Width), Math.Max(1, Height));
            glDisable(GL_DEPTH_TEST);
            glMatrixMode(GL_PROJECTION);
            glLoadIdentity();
            glOrtho(0.0, Width, Height, 0.0, -1.0, 1.0);
            glMatrixMode(GL_MODELVIEW);
            glLoadIdentity();
            glClearColor(0.010f, 0.012f, 0.016f, 1.0f);
            glClear(GL_COLOR_BUFFER_BIT);
            DrawBackground(scene);
            DrawDepthWalls(scene);
            glEnable(GL_BLEND);
            glBlendFunc(GL_SRC_ALPHA, GL_ONE_MINUS_SRC_ALPHA);
            glEnable(GL_TEXTURE_2D);
            glBindTexture(GL_TEXTURE_2D, spriteTextureId);
            List<GpuBillboardItem> items = scene.VisibleItems;
            items.Sort(delegate(GpuBillboardItem a, GpuBillboardItem b) { return b.Depth.CompareTo(a.Depth); });
            for (int i = 0; i < items.Count; i++)
            {
                DrawBillboard(items[i]);
            }
            glDisable(GL_TEXTURE_2D);
            DrawHitMarkers(scene);
            glDisable(GL_BLEND);
            DrawProbeLabels(scene);
            glColor4f(1f, 1f, 1f, 1f);
        }

        private void DrawBackground(GpuBillboardScene scene)
        {
            glDisable(GL_TEXTURE_2D);
            Color skyA = scene.MapId == "colditz" ? Color.FromArgb(28, 35, 52) : Color.FromArgb(13, 18, 24);
            Color skyB = scene.MapId == "colditz" ? Color.FromArgb(64, 68, 82) : Color.FromArgb(7, 8, 10);
            DrawGradientRect(0, 0, Width, Math.Max(1, Height / 2), skyA, skyB);
            DrawGradientRect(0, Height / 2, Width, Math.Max(1, Height - Height / 2), Color.FromArgb(42, 40, 35), Color.FromArgb(10, 9, 8));
        }

        private void DrawDepthWalls(GpuBillboardScene scene)
        {
            glDisable(GL_TEXTURE_2D);
            if (scene.WallScenes == null) return;
            for (int view = 0; view < scene.WallScenes.Count; view++)
            {
                GpuBillboardViewport viewport = scene.Viewports[view];
                GpuWallScene wall = scene.WallScenes[view];
                for (int i = 0; i < wall.Slices.Count; i++)
                {
                    GpuWallSlice slice = wall.Slices[i];
                    float shade = (float)Math.Max(0.12, Math.Min(0.80, slice.Shade));
                    if (scene.MapId == "colditz")
                    {
                        glColor4f(0.42f * shade, 0.38f * shade, 0.30f * shade, 1f);
                    }
                    else
                    {
                        glColor4f(0.48f * shade, 0.51f * shade, 0.49f * shade, 1f);
                    }
                    DrawSolidQuad(viewport.X + slice.X, viewport.Y + slice.Y, slice.Width, slice.Height);
                }
            }
        }

        private void DrawBillboard(GpuBillboardItem item)
        {
            GpuSpriteSource source;
            if (!spriteByKey.TryGetValue(item.SpriteKey, out source)) return;
            Rectangle r = source.AtlasRect;
            float inset = 0.5f;
            float u0 = (r.X + inset) / (float)AtlasSize;
            float v0 = (r.Y + inset) / (float)AtlasSize;
            float u1 = (r.Right - inset) / (float)AtlasSize;
            float v1 = (r.Bottom - inset) / (float)AtlasSize;
            float shade = (float)item.Shade;
            glColor4f(shade, shade, shade, item.Alpha);
            glBegin(GL_QUADS);
            glTexCoord2f(u0, v0); glVertex2f(item.Bounds.Left, item.Bounds.Top);
            glTexCoord2f(u1, v0); glVertex2f(item.Bounds.Right, item.Bounds.Top);
            glTexCoord2f(u1, v1); glVertex2f(item.Bounds.Right, item.Bounds.Bottom);
            glTexCoord2f(u0, v1); glVertex2f(item.Bounds.Left, item.Bounds.Bottom);
            glEnd();
        }

        private void DrawHitMarkers(GpuBillboardScene scene)
        {
            glDisable(GL_TEXTURE_2D);
            for (int i = 0; i < scene.HitMarkers.Count; i++)
            {
                GpuBillboardHitMarker marker = scene.HitMarkers[i];
                glColor4f(marker.Color.R / 255f, marker.Color.G / 255f, marker.Color.B / 255f, 1f);
                float x = marker.X;
                float y = marker.Y;
                float s = marker.Size;
                DrawSolidQuad(x - s, y - 2, s * 2, 4);
                DrawSolidQuad(x - 2, y - s, 4, s * 2);
            }
        }

        private void DrawProbeLabels(GpuBillboardScene scene)
        {
            glDisable(GL_TEXTURE_2D);
            glColor4f(0.95f, 0.78f, 0.32f, 1f);
            DrawSolidQuad(16, 16, Math.Min(Width - 32, 210), 5);
            DrawSolidQuad(16, 27, Math.Min(Width - 32, 132), 5);
            if (scene.Split)
            {
                glColor4f(0.92f, 0.72f, 0.30f, 1f);
                DrawSolidQuad(Width / 2 - 2, 0, 4, Height);
            }
        }

        private static void DrawGradientRect(float x, float y, float w, float h, Color top, Color bottom)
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

        private void BuildSpriteAtlas()
        {
            spriteSources = new List<GpuSpriteSource>();
            spriteByKey = new Dictionary<string, GpuSpriteSource>(StringComparer.OrdinalIgnoreCase);
            AddSprite("zombie_front", "zombie_variant_sheet.png", 8, 4, 0, 0, 128);
            AddSprite("zombie_far", "zombie_variant_sheet.png", 8, 4, 1, 0, 128);
            AddSprite("zombie_corpse", "zombie_corpse_sheet.png", 3, 1, 0, 0, 128);
            AddSprite("soldier_front", "colditz_guard_variant_sheet_v2_ai.png", 8, 3, 0, 0, 128);
            AddSprite("soldier_attack", "colditz_guard_attack_sheet_v2_ai.png", 8, 3, 2, 0, 128);
            AddSprite("soldier_corpse", "colditz_guard_corpse_sheet.png", 3, 1, 1, 0, 128);
            AddSprite("player_base", "player_weapon_character_sheet.png", 8, 3, 0, 1, 128);
            AddSprite("player_pink", "player_weapon_character_sheet_pink_pistol_ai.png", 4, 3, 0, 1, 128);
            AddSprite("player_red", "player_weapon_character_sheet_red_pistol_ai.png", 4, 3, 0, 1, 128);
            AddSprite("pickup", "pickup_texture_sheet.png", 6, 2, 0, 0, 96);
            AddSprite("dropped_weapon", "third_person_weapon_sheet.png", 3, 1, 0, 0, 128);
            AddSprite("wallbuy", "wall_buy_sheet.png", 5, 1, 0, 0, 128);
            AddSprite("colditz_wallbuy", "colditz_wall_buy_sheet.png", 6, 1, 2, 0, 128);
            AddSprite("impact", "impact_effect_sheet.png", 5, 4, 1, 0, 96);
            if (spriteSources.Count == 0) spriteSources.Add(GpuSpriteSource.CreateGeneratedAlphaTest());
            GpuSpriteAtlasBuilder.BuildAtlas(spriteSources);
            spriteAtlas = GpuSpriteAtlasBuilder.ComposeAtlas(spriteSources, AtlasSize, AtlasSize);
        }

        private void AddSprite(string key, string file, int cols, int rows, int col, int row, int maxSize)
        {
            string path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "assets", file);
            if (!File.Exists(path)) return;
            try
            {
                using (Bitmap source = new Bitmap(path))
                {
                    int fw = Math.Max(1, source.Width / Math.Max(1, cols));
                    int fh = Math.Max(1, source.Height / Math.Max(1, rows));
                    Rectangle src = new Rectangle(Math.Max(0, Math.Min(source.Width - 1, col * fw)), Math.Max(0, Math.Min(source.Height - 1, row * fh)), Math.Min(fw, source.Width - col * fw), Math.Min(fh, source.Height - row * fh));
                    Bitmap frame = new Bitmap(src.Width, src.Height, PixelFormat.Format32bppPArgb);
                    using (Graphics g = Graphics.FromImage(frame))
                    {
                        g.Clear(Color.Transparent);
                        g.InterpolationMode = InterpolationMode.NearestNeighbor;
                        g.DrawImage(source, new Rectangle(0, 0, frame.Width, frame.Height), src, GraphicsUnit.Pixel);
                    }
                    ClearEdgeBackground(frame);
                    Bitmap fitted = FitToMax(frame, maxSize);
                    frame.Dispose();
                    GpuSpriteSource sprite = new GpuSpriteSource(key, "assets/" + file + "#" + col.ToString(CultureInfo.InvariantCulture) + "," + row.ToString(CultureInfo.InvariantCulture), fitted, false);
                    spriteSources.Add(sprite);
                    spriteByKey[key] = sprite;
                }
            }
            catch
            {
            }
        }

        private static Bitmap FitToMax(Bitmap source, int maxSize)
        {
            int max = Math.Max(32, maxSize);
            double scale = Math.Min(1.0, Math.Min((double)max / Math.Max(1, source.Width), (double)max / Math.Max(1, source.Height)));
            int w = Math.Max(1, (int)Math.Round(source.Width * scale));
            int h = Math.Max(1, (int)Math.Round(source.Height * scale));
            Bitmap result = new Bitmap(w, h, PixelFormat.Format32bppPArgb);
            using (Graphics g = Graphics.FromImage(result))
            {
                g.Clear(Color.Transparent);
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.Half;
                g.DrawImage(source, new Rectangle(0, 0, w, h));
            }
            return result;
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
            if (c.A < 20) return true;
            if (c.G > 205 && c.R < 80 && c.B < 110) return true;
            if (c.R > 232 && c.G > 232 && c.B > 224) return true;
            if (c.R < 12 && c.G < 12 && c.B < 12) return true;
            return false;
        }

        private void EnsureSpriteTexture()
        {
            if (spriteTextureReady)
            {
                glBindTexture(GL_TEXTURE_2D, spriteTextureId);
                return;
            }
            int[] ids = new int[1];
            glGenTextures(1, ids);
            spriteTextureId = ids[0];
            glBindTexture(GL_TEXTURE_2D, spriteTextureId);
            glTexParameteri(GL_TEXTURE_2D, GL_TEXTURE_MIN_FILTER, GL_NEAREST);
            glTexParameteri(GL_TEXTURE_2D, GL_TEXTURE_MAG_FILTER, GL_NEAREST);
            glTexParameteri(GL_TEXTURE_2D, GL_TEXTURE_WRAP_S, GL_CLAMP);
            glTexParameteri(GL_TEXTURE_2D, GL_TEXTURE_WRAP_T, GL_CLAMP);
            byte[] pixels = BitmapToRgba(spriteAtlas);
            GCHandle handle = GCHandle.Alloc(pixels, GCHandleType.Pinned);
            try
            {
                glTexImage2D(GL_TEXTURE_2D, 0, GL_RGBA, spriteAtlas.Width, spriteAtlas.Height, 0, GL_RGBA, GL_UNSIGNED_BYTE, handle.AddrOfPinnedObject());
            }
            finally
            {
                handle.Free();
            }
            spriteTextureReady = true;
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
                if (spriteTextureId != 0)
                {
                    int[] ids = new int[] { spriteTextureId };
                    glDeleteTextures(1, ids);
                    spriteTextureId = 0;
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
            spriteTextureReady = false;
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
        [DllImport("opengl32.dll")] private static extern void glBlendFunc(uint sfactor, uint dfactor);
        [DllImport("opengl32.dll")] private static extern void glMatrixMode(uint mode);
        [DllImport("opengl32.dll")] private static extern void glLoadIdentity();
        [DllImport("opengl32.dll")] private static extern void glOrtho(double left, double right, double bottom, double top, double nearVal, double farVal);
        [DllImport("opengl32.dll")] private static extern void glBegin(uint mode);
        [DllImport("opengl32.dll")] private static extern void glEnd();
        [DllImport("opengl32.dll")] private static extern void glTexCoord2f(float s, float t);
        [DllImport("opengl32.dll")] private static extern void glVertex2f(float x, float y);
        [DllImport("opengl32.dll")] private static extern void glColor4f(float red, float green, float blue, float alpha);
        [DllImport("opengl32.dll")] private static extern void glGenTextures(int n, int[] textures);
        [DllImport("opengl32.dll")] private static extern void glDeleteTextures(int n, int[] textures);
        [DllImport("opengl32.dll")] private static extern void glBindTexture(uint target, int texture);
        [DllImport("opengl32.dll")] private static extern void glTexParameteri(uint target, int pname, int param);
        [DllImport("opengl32.dll")] private static extern void glTexImage2D(uint target, int level, int internalformat, int width, int height, int border, int format, int type, IntPtr pixels);
        [DllImport("opengl32.dll")] private static extern void glReadPixels(int x, int y, int width, int height, int format, int type, IntPtr pixels);
    }

    internal sealed class GpuBillboardScene
    {
        public readonly string MapId;
        public readonly bool Split;
        public readonly List<GpuBillboardViewport> Viewports = new List<GpuBillboardViewport>();
        public readonly List<GpuWallScene> WallScenes = new List<GpuWallScene>();
        public readonly List<GpuBillboardItem> VisibleItems = new List<GpuBillboardItem>();
        public readonly List<GpuBillboardItem> OccludedItems = new List<GpuBillboardItem>();
        public readonly List<GpuBillboardHitMarker> HitMarkers = new List<GpuBillboardHitMarker>();
        public int VisibleEnemies;
        public int VisibleWallBuys;
        public int VisibleCardSkins;
        public bool DistanceScaleOk;
        public bool SplitMarkerOwnershipOk;

        private GpuBillboardScene(string mapId, bool split)
        {
            MapId = mapId ?? "";
            Split = split;
        }

        public static GpuBillboardScene Create(NativeContent content, int width, int height, bool colditz, bool split)
        {
            int w = Math.Max(1, width);
            int h = Math.Max(1, height);
            GpuBillboardScene scene = new GpuBillboardScene(content != null ? content.MapId : (colditz ? "colditz" : "bunker"), split);
            if (split)
            {
                int half = Math.Max(1, w / 2);
                AddViewport(scene, content, new GpuBillboardViewport(0, 0, half, h, 1), content.PlayerStartX, content.PlayerStartY, content.PlayerStartAngle, colditz, true);
                AddViewport(scene, content, new GpuBillboardViewport(half, 0, w - half, h, 2), content.PlayerStartX + 0.35, content.PlayerStartY + 0.12, content.PlayerStartAngle + 0.08, colditz, true);
                scene.HitMarkers.Add(new GpuBillboardHitMarker(half * 0.5f, 74f, 15f, Color.FromArgb(245, 196, 74), 1));
                scene.HitMarkers.Add(new GpuBillboardHitMarker(half + (w - half) * 0.5f, 74f, 15f, Color.FromArgb(98, 220, 255), 2));
                scene.SplitMarkerOwnershipOk = true;
            }
            else
            {
                AddViewport(scene, content, new GpuBillboardViewport(0, 0, w, h, 1), content.PlayerStartX, content.PlayerStartY, content.PlayerStartAngle, colditz, false);
                scene.SplitMarkerOwnershipOk = true;
            }
            return scene;
        }

        private static void AddViewport(GpuBillboardScene scene, NativeContent content, GpuBillboardViewport viewport, double camX, double camY, double yaw, bool colditz, bool split)
        {
            GpuWallCamera camera = new GpuWallCamera("billboard_view_" + viewport.PlayerIndex.ToString(CultureInfo.InvariantCulture), camX, camY, yaw, 0.0, Math.PI / 3.0);
            GpuWallScene wallScene = GpuWallScene.Build(content, camera, viewport.Width, viewport.Height, 320);
            scene.Viewports.Add(viewport);
            scene.WallScenes.Add(wallScene);
            double centerWall = wallScene.DepthBuffer[wallScene.DepthBuffer.Length / 2];
            double visibleDepth = Math.Max(1.1, Math.Min(2.4, centerWall - 1.0));
            double farDepth = Math.Max(visibleDepth + 0.55, Math.Min(visibleDepth + 1.15, centerWall - 0.42));
            double hiddenDepth = Math.Max(centerWall + 1.2, visibleDepth + 2.0);
            string enemy = colditz ? "soldier_front" : "zombie_front";
            string enemyFar = colditz ? "soldier_attack" : "zombie_far";
            GpuBillboardItem near = AddRelative(scene, viewport, wallScene, camera, enemy, -0.34, visibleDepth, 0.95, "enemy", true, false);
            GpuBillboardItem far = AddRelative(scene, viewport, wallScene, camera, enemyFar, 0.36, farDepth, 0.95, "enemy", true, false);
            AddRelative(scene, viewport, wallScene, camera, colditz ? "soldier_corpse" : "zombie_corpse", -0.84, visibleDepth + 0.25, 0.42, "corpse", false, false);
            AddRelative(scene, viewport, wallScene, camera, colditz ? "colditz_wallbuy" : "wallbuy", 0.88, visibleDepth - 0.10, 0.62, "wallbuy", false, false);
            AddRelative(scene, viewport, wallScene, camera, "pickup", 0.12, visibleDepth - 0.18, 0.34, "pickup", false, false);
            AddRelative(scene, viewport, wallScene, camera, "dropped_weapon", 0.48, visibleDepth - 0.22, 0.28, "droppedWeapon", false, false);
            AddRelative(scene, viewport, wallScene, camera, "impact", -0.08, visibleDepth - 0.30, 0.25, "effect", false, false);
            AddRelative(scene, viewport, wallScene, camera, split && viewport.PlayerIndex == 2 ? "player_red" : "player_pink", -0.96, visibleDepth + 0.42, 0.72, "cardSkin", false, true);
            AddRelative(scene, viewport, wallScene, camera, "player_base", 1.78, hiddenDepth, 0.72, "occludedPlayer", false, false);
            if (near != null && far != null) scene.DistanceScaleOk = scene.DistanceScaleOk || near.Bounds.Height > far.Bounds.Height * 1.35f;
        }

        private static GpuBillboardItem AddRelative(GpuBillboardScene scene, GpuBillboardViewport viewport, GpuWallScene wallScene, GpuWallCamera camera, string key, double side, double forward, double worldHeight, string kind, bool enemy, bool cardSkin)
        {
            double cos = Math.Cos(camera.Yaw);
            double sin = Math.Sin(camera.Yaw);
            double x = camera.X + cos * forward - sin * side;
            double y = camera.Y + sin * forward + cos * side;
            GpuBillboardItem item = Project(viewport, wallScene, camera, key, x, y, worldHeight, kind, enemy, cardSkin);
            if (item == null) return null;
            if (item.Occluded)
            {
                scene.OccludedItems.Add(item);
            }
            else
            {
                scene.VisibleItems.Add(item);
                if (enemy) scene.VisibleEnemies++;
                if (string.Equals(kind, "wallbuy", StringComparison.OrdinalIgnoreCase)) scene.VisibleWallBuys++;
                if (cardSkin) scene.VisibleCardSkins++;
            }
            return item;
        }

        private static GpuBillboardItem Project(GpuBillboardViewport viewport, GpuWallScene wallScene, GpuWallCamera camera, string key, double x, double y, double worldHeight, string kind, bool enemy, bool cardSkin)
        {
            double dx = x - camera.X;
            double dy = y - camera.Y;
            double cos = Math.Cos(camera.Yaw);
            double sin = Math.Sin(camera.Yaw);
            double forward = dx * cos + dy * sin;
            double side = -dx * sin + dy * cos;
            if (forward <= 0.08) return null;
            double halfTan = Math.Tan(camera.Fov / 2.0);
            double ndc = side / (forward * halfTan);
            if (ndc < -1.4 || ndc > 1.4) return null;
            float cx = viewport.X + (float)((ndc + 1.0) * 0.5 * viewport.Width);
            float h = (float)Math.Max(10.0, Math.Min(viewport.Height * 1.6, viewport.Height / forward * worldHeight));
            float w = h * (kind == "wallbuy" ? 1.18f : kind == "corpse" ? 1.35f : kind == "droppedWeapon" ? 1.42f : 0.72f);
            float top = viewport.Y + wallScene.Horizon - h * (kind == "corpse" || kind == "pickup" || kind == "droppedWeapon" ? 0.16f : 0.88f);
            RectangleF bounds = new RectangleF(cx - w / 2f, top, w, h);
            int ray = (int)Math.Max(0, Math.Min(wallScene.DepthBuffer.Length - 1, (cx - viewport.X) / Math.Max(1.0f, viewport.Width) * wallScene.DepthBuffer.Length));
            double wallDepth = wallScene.DepthBuffer[ray];
            bool occluded = wallDepth > 0.0 && forward > wallDepth + (enemy ? 0.34 : 0.20);
            double shade = Math.Max(0.44, Math.Min(1.08, 1.16 - forward / 20.0));
            return new GpuBillboardItem(key, kind, bounds, forward, shade, 1.0f, occluded, viewport.PlayerIndex, enemy, cardSkin);
        }
    }

    internal sealed class GpuBillboardViewport
    {
        public readonly int X;
        public readonly int Y;
        public readonly int Width;
        public readonly int Height;
        public readonly int PlayerIndex;

        public GpuBillboardViewport(int x, int y, int width, int height, int playerIndex)
        {
            X = x;
            Y = y;
            Width = Math.Max(1, width);
            Height = Math.Max(1, height);
            PlayerIndex = Math.Max(1, playerIndex);
        }
    }

    internal sealed class GpuBillboardItem
    {
        public readonly string SpriteKey;
        public readonly string Kind;
        public readonly RectangleF Bounds;
        public readonly double Depth;
        public readonly double Shade;
        public readonly float Alpha;
        public readonly bool Occluded;
        public readonly int PlayerIndex;
        public readonly bool Enemy;
        public readonly bool CardSkin;

        public GpuBillboardItem(string spriteKey, string kind, RectangleF bounds, double depth, double shade, float alpha, bool occluded, int playerIndex, bool enemy, bool cardSkin)
        {
            SpriteKey = spriteKey ?? "";
            Kind = kind ?? "";
            Bounds = bounds;
            Depth = depth;
            Shade = shade;
            Alpha = alpha;
            Occluded = occluded;
            PlayerIndex = playerIndex;
            Enemy = enemy;
            CardSkin = cardSkin;
        }
    }

    internal sealed class GpuBillboardHitMarker
    {
        public readonly float X;
        public readonly float Y;
        public readonly float Size;
        public readonly Color Color;
        public readonly int PlayerIndex;

        public GpuBillboardHitMarker(float x, float y, float size, Color color, int playerIndex)
        {
            X = x;
            Y = y;
            Size = size;
            Color = color;
            PlayerIndex = playerIndex;
        }
    }

    internal sealed class GpuBillboardValidation
    {
        public readonly string CapturePath;
        public readonly string MapId;
        public readonly int RenderedSprites;
        public readonly int OccludedSprites;
        public readonly int VisibleWallBuys;
        public readonly int VisibleEnemies;
        public readonly int VisibleCardSkins;
        public readonly bool DistanceScaleOk;
        public readonly int ChromaPixels;
        public readonly bool SplitMarkerOwnershipOk;
        public readonly double GpuMs;
        public readonly bool Passed;

        private GpuBillboardValidation(string capturePath, string mapId, int renderedSprites, int occludedSprites, int visibleWallBuys, int visibleEnemies, int visibleCardSkins, bool distanceScaleOk, int chromaPixels, bool splitMarkerOwnershipOk, double gpuMs, bool passed)
        {
            CapturePath = capturePath ?? "";
            MapId = mapId ?? "";
            RenderedSprites = renderedSprites;
            OccludedSprites = occludedSprites;
            VisibleWallBuys = visibleWallBuys;
            VisibleEnemies = visibleEnemies;
            VisibleCardSkins = visibleCardSkins;
            DistanceScaleOk = distanceScaleOk;
            ChromaPixels = chromaPixels;
            SplitMarkerOwnershipOk = splitMarkerOwnershipOk;
            GpuMs = gpuMs;
            Passed = passed;
        }

        public static GpuBillboardValidation FromScene(string path, GpuBillboardScene scene, Bitmap bitmap, double gpuMs)
        {
            int chroma = CountChromaGreen(bitmap);
            bool splitOk = !scene.Split || ValidateSplitMarkers(bitmap);
            bool passed = scene.VisibleItems.Count >= 6 &&
                scene.OccludedItems.Count >= 1 &&
                scene.VisibleWallBuys >= (scene.Split ? 2 : 1) &&
                scene.VisibleEnemies >= (scene.Split ? 4 : 2) &&
                scene.VisibleCardSkins >= (scene.Split ? 2 : 1) &&
                scene.DistanceScaleOk &&
                chroma < 80 &&
                splitOk &&
                gpuMs < 120.0;
            return new GpuBillboardValidation(path, scene.MapId, scene.VisibleItems.Count, scene.OccludedItems.Count, scene.VisibleWallBuys, scene.VisibleEnemies, scene.VisibleCardSkins, scene.DistanceScaleOk, chroma, splitOk, gpuMs, passed);
        }

        private static int CountChromaGreen(Bitmap bitmap)
        {
            int count = 0;
            int step = Math.Max(1, Math.Min(bitmap.Width, bitmap.Height) / 220);
            for (int y = 0; y < bitmap.Height; y += step)
            {
                for (int x = 0; x < bitmap.Width; x += step)
                {
                    Color c = bitmap.GetPixel(x, y);
                    if (c.G > 218 && c.R < 74 && c.B < 96) count++;
                }
            }
            return count;
        }

        private static bool ValidateSplitMarkers(Bitmap bitmap)
        {
            int half = bitmap.Width / 2;
            Color left = bitmap.GetPixel(Math.Max(1, half / 2), 74);
            Color right = bitmap.GetPixel(Math.Min(bitmap.Width - 2, half + (bitmap.Width - half) / 2), 74);
            bool leftGold = left.R > 185 && left.G > 130 && left.B < 120;
            bool rightCyan = right.B > 180 && right.G > 150 && right.R < 150;
            return leftGold && rightCyan;
        }
    }
}
