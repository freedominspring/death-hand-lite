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
    internal enum GpuUiPrototypeScene
    {
        Hud,
        ProfilePause,
        ClassLeaderboardCards,
        MiningFarm,
        LiveOverlay
    }

    internal static class GpuUiPassProbe
    {
        public static void Run(string buildName)
        {
            string cleanBuild = string.IsNullOrWhiteSpace(buildName) ? "Client" : buildName.Trim();
            string root = AppDomain.CurrentDomain.BaseDirectory;
            string stamp = DateTime.UtcNow.ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture);
            string outputDir = Path.Combine(root, "diagnostics", "gpu_ui_pass", "gpu_ui_pass_" + SafeName(cleanBuild) + "_" + stamp);
            Directory.CreateDirectory(outputDir);

            Exception failure = null;
            List<GpuUiValidation> validations = new List<GpuUiValidation>();
            using (Form form = new Form())
            using (GpuUiPassControl control = new GpuUiPassControl())
            {
                form.Text = cleanBuild + " GPU HUD/Menu Prototype Probe";
                form.StartPosition = FormStartPosition.CenterScreen;
                form.ClientSize = new Size(1280, 720);
                control.Dock = DockStyle.Fill;
                form.Controls.Add(control);
                form.Shown += delegate
                {
                    try
                    {
                        Application.DoEvents();
                        validations.Add(control.CaptureFrame(Path.Combine(outputDir, "01_hud_nearest_windowed.png"), GpuUiPrototypeScene.Hud, false));
                        validations.Add(control.CaptureFrame(Path.Combine(outputDir, "02_profile_pause_nearest_windowed.png"), GpuUiPrototypeScene.ProfilePause, false));
                        validations.Add(control.CaptureFrame(Path.Combine(outputDir, "03_class_leaderboard_cards_nearest_windowed.png"), GpuUiPrototypeScene.ClassLeaderboardCards, false));
                        form.ClientSize = new Size(1600, 900);
                        Application.DoEvents();
                        validations.Add(control.CaptureFrame(Path.Combine(outputDir, "04_mining_farm_linear_fullscreen_scale.png"), GpuUiPrototypeScene.MiningFarm, true));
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

            if (failure != null) throw new InvalidOperationException("GPU UI pass probe failed.", failure);
            for (int i = 0; i < validations.Count; i++)
            {
                if (!validations[i].Readable) throw new InvalidOperationException("GPU UI validation failed for " + validations[i].FileName);
            }

            string reportPath = Path.Combine(outputDir, "gpu_ui_pass_report.md");
            using (StreamWriter writer = new StreamWriter(reportPath, false))
            {
                writer.WriteLine("# GPU HUD And Menu Prototype Probe");
                writer.WriteLine();
                writer.WriteLine("Build: `" + cleanBuild + "`");
                writer.WriteLine("Date UTC: `" + DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture) + "`");
                writer.WriteLine();
                writer.WriteLine("This probe draws HUD panels, profile/pause menu surfaces, class/leaderboard/card browsing, and mining-farm UI using the WGL/OpenGL test renderer. Gameplay and production menus still keep the GDI fallback path.");
                writer.WriteLine();
                writer.WriteLine("## Captures");
                writer.WriteLine();
                writer.WriteLine("- `01_hud_nearest_windowed.png`");
                writer.WriteLine("- `02_profile_pause_nearest_windowed.png`");
                writer.WriteLine("- `03_class_leaderboard_cards_nearest_windowed.png`");
                writer.WriteLine("- `04_mining_farm_linear_fullscreen_scale.png`");
                writer.WriteLine();
                writer.WriteLine("## Validation");
                writer.WriteLine();
                writer.WriteLine("| Capture | Scene | Sampling | Size | UI pixels | Result |");
                writer.WriteLine("|---|---|---|---:|---:|---|");
                for (int i = 0; i < validations.Count; i++)
                {
                    GpuUiValidation v = validations[i];
                    writer.WriteLine("| `" + Path.GetFileName(v.FileName) + "` | `" + v.Scene + "` | `" + v.Sampling + "` | " + v.Width.ToString(CultureInfo.InvariantCulture) + "x" + v.Height.ToString(CultureInfo.InvariantCulture) + " | " + v.VisiblePixels.ToString(CultureInfo.InvariantCulture) + " | " + (v.Readable ? "pass" : "fail") + " |");
                }
                writer.WriteLine();
                writer.WriteLine("## Live Test Overlay");
                writer.WriteLine();
                writer.WriteLine("Set `DEAD_SIGNAL_GPU_UI_TEST=1` before launching the client and choose `Experimental GPU` to draw a GPU HUD/menu prototype overlay above the existing GDI game frame. Click targets remain owned by the GDI menu path.");
            }

            Console.WriteLine("GPU UI pass probe complete.");
            Console.WriteLine("Folder: " + outputDir);
            Console.WriteLine("Report: " + reportPath);
            for (int i = 0; i < validations.Count; i++)
            {
                Console.WriteLine(Path.GetFileName(validations[i].FileName) + " readable=" + validations[i].Readable.ToString(CultureInfo.InvariantCulture));
            }
        }

        private static string SafeName(string value)
        {
            foreach (char c in Path.GetInvalidFileNameChars()) value = value.Replace(c, '_');
            return value.Replace(' ', '_');
        }
    }

    internal sealed class GpuUiPassControl : Control
    {
        private const int AtlasSize = 2048;
        private IntPtr deviceContext = IntPtr.Zero;
        private IntPtr renderContext = IntPtr.Zero;
        private bool initialized;
        private bool initializationFailed;
        private int textureId;
        private bool textureReady;
        private string atlasKey = "";
        private Bitmap atlasBitmap;
        private Dictionary<string, Rectangle> textRects = new Dictionary<string, Rectangle>(StringComparer.OrdinalIgnoreCase);
        private GpuUiPrototypeScene currentScene = GpuUiPrototypeScene.Hud;
        private DeadSignalFrameScene liveScene;

        public GpuUiPassControl()
        {
            SetStyle(ControlStyles.Opaque | ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint, true);
            BackColor = Color.Black;
            TabStop = false;
        }

        public static GpuUiPassControl CreateOverlayControl()
        {
            GpuUiPassControl control = new GpuUiPassControl();
            control.Enabled = false;
            return control;
        }

        public bool RenderOverlay(DeadSignalFrameScene scene, bool linear)
        {
            liveScene = scene;
            currentScene = GpuUiPrototypeScene.LiveOverlay;
            if (IsDisposed || !IsHandleCreated || Width <= 0 || Height <= 0) return false;
            if (!EnsureOpenGl()) return false;
            if (!wglMakeCurrent(deviceContext, renderContext)) return false;
            RenderScene(currentScene, linear);
            bool swapped = SwapBuffers(deviceContext);
            wglMakeCurrent(IntPtr.Zero, IntPtr.Zero);
            return swapped;
        }

        public GpuUiValidation CaptureFrame(string path, GpuUiPrototypeScene scene, bool linear)
        {
            currentScene = scene;
            liveScene = null;
            if (!IsHandleCreated) CreateControl();
            if (!EnsureOpenGl()) throw new InvalidOperationException("OpenGL context could not be created for GPU UI pass.");
            if (!wglMakeCurrent(deviceContext, renderContext)) throw new InvalidOperationException("OpenGL context could not be made current.");
            RenderScene(scene, linear);
            Bitmap bitmap = ReadPixels();
            bool swapped = SwapBuffers(deviceContext);
            wglMakeCurrent(IntPtr.Zero, IntPtr.Zero);
            if (!swapped) throw new InvalidOperationException("OpenGL UI pass could not swap buffers.");
            bitmap.Save(path, ImageFormat.Png);
            int visible = CountVisibleUiPixels(bitmap);
            bool readable = visible > Math.Max(Width * Height / 30, 8000);
            GpuUiValidation validation = new GpuUiValidation(path, scene.ToString(), linear ? "linear" : "nearest", bitmap.Width, bitmap.Height, visible, readable);
            bitmap.Dispose();
            return validation;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            RenderOverlay(liveScene, false);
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
            if (atlasBitmap != null)
            {
                atlasBitmap.Dispose();
                atlasBitmap = null;
            }
            base.Dispose(disposing);
        }

        private void RenderScene(GpuUiPrototypeScene scene, bool linear)
        {
            EnsureTextAtlas(scene, linear);
            glViewport(0, 0, Math.Max(1, Width), Math.Max(1, Height));
            glDisable(GL_DEPTH_TEST);
            glMatrixMode(GL_PROJECTION);
            glLoadIdentity();
            glOrtho(0.0, Width, Height, 0.0, -1.0, 1.0);
            glMatrixMode(GL_MODELVIEW);
            glLoadIdentity();
            glClearColor(0.015f, 0.014f, 0.012f, scene == GpuUiPrototypeScene.LiveOverlay ? 0.0f : 1.0f);
            glClear(GL_COLOR_BUFFER_BIT);
            DrawBackdrop(scene);
            glEnable(GL_BLEND);
            glBlendFunc(GL_SRC_ALPHA, GL_ONE_MINUS_SRC_ALPHA);
            glEnable(GL_TEXTURE_2D);
            glBindTexture(GL_TEXTURE_2D, textureId);
            glColor4f(1f, 1f, 1f, 1f);
            if (scene == GpuUiPrototypeScene.Hud) DrawHudScene();
            else if (scene == GpuUiPrototypeScene.ProfilePause) DrawProfilePauseScene();
            else if (scene == GpuUiPrototypeScene.ClassLeaderboardCards) DrawClassLeaderboardCardScene();
            else if (scene == GpuUiPrototypeScene.MiningFarm) DrawMiningFarmScene();
            else DrawLiveOverlayScene();
            glDisable(GL_TEXTURE_2D);
            glDisable(GL_BLEND);
        }

        private void DrawBackdrop(GpuUiPrototypeScene scene)
        {
            if (scene == GpuUiPrototypeScene.LiveOverlay) return;
            glDisable(GL_TEXTURE_2D);
            for (int y = 0; y < Height; y += 36)
            {
                for (int x = 0; x < Width; x += 36)
                {
                    bool alt = ((x / 36) + (y / 36)) % 2 == 0;
                    Color c = alt ? Color.FromArgb(22, 24, 25) : Color.FromArgb(14, 15, 16);
                    DrawSolidRect(x, y, Math.Min(36, Width - x), Math.Min(36, Height - y), c);
                }
            }
            DrawSolidRect(0, 0, Width, 12, Color.FromArgb(208, 170, 72));
            DrawSolidRect(0, Height - 12, Width, 12, Color.FromArgb(208, 170, 72));
            glEnable(GL_TEXTURE_2D);
        }

        private void DrawHudScene()
        {
            DrawText("LVL 18", Width / 2 - 250, 22, 1.0f);
            DrawPanel(Width / 2 - 186, 18, 372, 24, Color.FromArgb(160, 18, 18, 18), Color.FromArgb(210, 224, 190, 92));
            DrawSolidRect(Width / 2 - 181, 23, 255, 14, Color.FromArgb(180, 115, 222, 255));
            DrawText("67% XP", Width / 2 + 198, 21, 0.86f);
            int bottom = Height - 84;
            string[] labels = new[] { "Score", "Health", "Armor", "Ammo", "Points", "Throw", "Weapon" };
            string[] values = new[] { "4270", "85", "40", "30 / 120", "1350", "Grenade", "AK-47 +3" };
            int cellW = Width / labels.Length;
            for (int i = 0; i < labels.Length; i++)
            {
                DrawPanel(i * cellW, bottom, cellW - 2, 84, Color.FromArgb(210, 16, 15, 12), Color.FromArgb(88, 182, 162, 95));
                DrawText(labels[i], i * cellW + 18, bottom + 18, 0.86f);
                DrawText(values[i], i * cellW + 18, bottom + 46, 1.12f);
            }
            DrawPromptBox(Width / 2 - 156, Height / 2 + 150, "E", "Open Door");
            DrawPromptBox(Width / 2 + 20, Height / 2 + 150, "X", "Reload");
        }

        private void DrawProfilePauseScene()
        {
            int w = Math.Min(880, Width - 140);
            int x = (Width - w) / 2;
            int y = 66;
            DrawPanel(x, y, w, Height - 132, Color.FromArgb(232, 16, 14, 11), Color.FromArgb(180, 184, 141, 64));
            DrawText("PILOT", x + w / 2 - 74, y + 26, 1.55f);
            DrawText("Ready up, choose a survivor, and start a run.", x + w / 2 - 182, y + 72, 0.82f);
            string[] stats = new[] { "Level\n18", "XP\n42.3K", "Best Score\n17026", "Best Wave\n8", "Career Kills\n612" };
            int statW = (w - 64) / stats.Length;
            for (int i = 0; i < stats.Length; i++)
            {
                DrawPanel(x + 32 + i * statW, y + 110, statW - 10, 54, Color.FromArgb(168, 32, 29, 22), Color.FromArgb(120, 205, 184, 105));
                DrawText(stats[i], x + 44 + i * statW, y + 120, 0.62f);
            }
            string[] chars = new[] { "Bunker Guard", "Field Medic", "Scavenger" };
            for (int i = 0; i < 3; i++)
            {
                DrawPanel(x + 32 + i * ((w - 64) / 3), y + 184, (w - 80) / 3, 94, Color.FromArgb(154, 24, 24, 22), i == 1 ? Color.FromArgb(255, 241, 198, 81) : Color.FromArgb(100, 164, 142, 88));
                DrawText(chars[i], x + 76 + i * ((w - 64) / 3), y + 246, 0.72f);
            }
            DrawPanel(x + 32, y + 298, w - 64, 104, Color.FromArgb(160, 20, 18, 15), Color.FromArgb(80, 180, 160, 88));
            DrawText("KEYBOARD / CONTROLLER", x + 48, y + 316, 0.8f);
            DrawPromptBox(x + 48, y + 352, "A", "Select");
            DrawPromptBox(x + 208, y + 352, "B", "Back");
            DrawPromptBox(x + 368, y + 352, "LT/RT", "Tabs");
            DrawPromptBox(x + 548, y + 352, "Mouse", "Click");
            DrawButton(x + 52, y + Height - 222, 160, 42, "> Start Game", true);
            DrawButton(x + 232, y + Height - 222, 160, 42, "Maps", false);
            DrawButton(x + 412, y + Height - 222, 190, 42, "Mining Farm", false);
            DrawButton(x + 622, y + Height - 222, 150, 42, "Exit", false);
        }

        private void DrawClassLeaderboardCardScene()
        {
            int margin = 42;
            DrawText("DEATHMATCH CLASS / LEADERBOARD / CARDS", margin, 34, 1.08f);
            int third = (Width - margin * 2 - 30) / 3;
            DrawPanel(margin, 82, third, Height - 140, Color.FromArgb(220, 18, 17, 15), Color.FromArgb(140, 202, 172, 84));
            DrawPanel(margin + third + 15, 82, third, Height - 140, Color.FromArgb(220, 18, 17, 15), Color.FromArgb(140, 202, 172, 84));
            DrawPanel(margin + (third + 15) * 2, 82, third, Height - 140, Color.FromArgb(220, 18, 17, 15), Color.FromArgb(140, 202, 172, 84));
            DrawText("Saved Class", margin + 24, 108, 0.92f);
            DrawButton(margin + 24, 150, third - 48, 50, "Primary: Thompson", true);
            DrawButton(margin + 24, 216, third - 48, 50, "Sidearm: M1911", false);
            DrawButton(margin + 24, 282, third - 48, 50, "Card: Pink Pistol", false);
            DrawText("Match Board", margin + third + 39, 108, 0.92f);
            string[] rows = new[] { "1. Joey  18K  27", "2. PILOT  16K  25", "3. Finch  9K  14", "4. Adler  7K  9" };
            for (int i = 0; i < rows.Length; i++) DrawText(rows[i], margin + third + 42, 154 + i * 42, 0.72f);
            DrawText("Trading Cards", margin + (third + 15) * 2 + 24, 108, 0.92f);
            DrawCard(margin + (third + 15) * 2 + 42, 154, "Pink Pistol", "Owned: 1/5, 3/5", Color.FromArgb(235, 226, 52, 142));
            DrawCard(margin + (third + 15) * 2 + 172, 176, "Red Pistol", "Owned: 60/1000, 75/1000, 81/1000", Color.FromArgb(235, 210, 44, 44));
        }

        private void DrawMiningFarmScene()
        {
            int margin = 48;
            DrawText("MINING FARM", margin, 42, 1.32f);
            DrawPanel(margin, 92, Width - margin * 2, 86, Color.FromArgb(220, 14, 18, 22), Color.FromArgb(130, 93, 216, 242));
            DrawText("Next block in 06:42", margin + 24, 116, 1.0f);
            DrawSolidRect(margin + 250, 127, Width - margin * 2 - 300, 18, Color.FromArgb(115, 46, 61, 66));
            DrawSolidRect(margin + 250, 127, (Width - margin * 2 - 300) * 2 / 3, 18, Color.FromArgb(200, 113, 231, 255));
            DrawPanel(margin, 206, (Width - margin * 2 - 28) / 2, 420, Color.FromArgb(220, 18, 17, 15), Color.FromArgb(110, 205, 174, 84));
            DrawPanel(Width / 2 + 14, 206, (Width - margin * 2 - 28) / 2, 420, Color.FromArgb(220, 18, 17, 15), Color.FromArgb(110, 205, 174, 84));
            DrawText("Miners", margin + 24, 230, 0.95f);
            string[] miners = new[] { "Hand Crank Miner  Power 1.0", "Neon Hash Rig  Power 4.5", "Vacuum Tube Array  Power 9.0" };
            for (int i = 0; i < miners.Length; i++) DrawButton(margin + 24, 276 + i * 62, (Width - margin * 2 - 28) / 2 - 48, 44, miners[i], i == 1);
            DrawText("Public Ledger", Width / 2 + 40, 230, 0.95f);
            string[] ledger = new[] { "Block 1248: 6.25 GOLD mined", "Fees: 0.018 GOLD", "Pink Pistol 3/5 purchased", "Miner #842 sold for 40 GOLD" };
            for (int i = 0; i < ledger.Length; i++) DrawText(ledger[i], Width / 2 + 42, 280 + i * 46, 0.72f);
            DrawPromptBox(Width - 380, Height - 76, "A", "Buy Miners");
            DrawPromptBox(Width - 210, Height - 76, "Y", "Cards");
        }

        private void DrawLiveOverlayScene()
        {
            DrawPanel(16, 16, Math.Min(520, Width - 32), 106, Color.FromArgb(180, 16, 15, 12), Color.FromArgb(160, 230, 190, 88));
            string mode = liveScene != null ? liveScene.GameMode : "test";
            string map = liveScene != null ? liveScene.MapId : "map";
            DrawText("GPU UI TEST OVERLAY", 34, 32, 0.82f);
            DrawText("Mode " + mode + "  Map " + map, 34, 58, 0.66f);
            if (liveScene != null && liveScene.Hud != null)
            {
                DrawText("Wave " + liveScene.Hud.Wave.ToString(CultureInfo.InvariantCulture) + "  Health " + liveScene.Hud.Health.ToString("0", CultureInfo.InvariantCulture) + "  Ammo/Points shown by GDI below", 34, 82, 0.62f);
            }
            else
            {
                DrawText("Existing GDI menus remain clickable underneath.", 34, 82, 0.62f);
            }
        }

        private void DrawPromptBox(int x, int y, string key, string label)
        {
            DrawPanel(x, y, 148, 36, Color.FromArgb(190, 18, 18, 16), Color.FromArgb(145, 210, 184, 92));
            DrawPanel(x + 8, y + 8, 34, 20, Color.FromArgb(210, 58, 49, 36), Color.FromArgb(180, 245, 230, 180));
            DrawText(key, x + 14, y + 11, 0.48f);
            DrawText(label, x + 52, y + 9, 0.58f);
        }

        private void DrawButton(int x, int y, int w, int h, string label, bool selected)
        {
            DrawPanel(x, y, w, h, selected ? Color.FromArgb(230, 186, 48, 42) : Color.FromArgb(198, 42, 39, 34), selected ? Color.FromArgb(255, 255, 221, 112) : Color.FromArgb(135, 196, 170, 92));
            DrawText(label, x + 14, y + h / 2 - 10, 0.66f);
        }

        private void DrawCard(int x, int y, string title, string owned, Color color)
        {
            DrawPanel(x, y, 116, 158, Color.FromArgb(236, 18, 15, 19), color);
            DrawSolidRect(x + 14, y + 34, 88, 76, color);
            DrawText(title, x + 13, y + 12, 0.50f);
            DrawText(owned, x + 12, y + 120, 0.42f);
        }

        private void DrawPanel(int x, int y, int w, int h, Color fill, Color border)
        {
            DrawSolidRect(x, y, w, h, fill);
            DrawSolidRect(x, y, w, 2, border);
            DrawSolidRect(x, y + h - 2, w, 2, border);
            DrawSolidRect(x, y, 2, h, border);
            DrawSolidRect(x + w - 2, y, 2, h, border);
        }

        private void DrawText(string key, int x, int y, float scale)
        {
            Rectangle rect;
            if (!textRects.TryGetValue(key, out rect)) return;
            float w = rect.Width * scale;
            float h = rect.Height * scale;
            float u0 = rect.X / (float)AtlasSize;
            float v0 = rect.Y / (float)AtlasSize;
            float u1 = (rect.X + rect.Width) / (float)AtlasSize;
            float v1 = (rect.Y + rect.Height) / (float)AtlasSize;
            glBegin(GL_QUADS);
            glTexCoord2f(u0, v0); glVertex2f(x, y);
            glTexCoord2f(u1, v0); glVertex2f(x + w, y);
            glTexCoord2f(u1, v1); glVertex2f(x + w, y + h);
            glTexCoord2f(u0, v1); glVertex2f(x, y + h);
            glEnd();
        }

        private static void DrawSolidRect(float x, float y, float w, float h, Color color)
        {
            glDisable(GL_TEXTURE_2D);
            glColor4f(color.R / 255f, color.G / 255f, color.B / 255f, color.A / 255f);
            glBegin(GL_QUADS);
            glVertex2f(x, y);
            glVertex2f(x + w, y);
            glVertex2f(x + w, y + h);
            glVertex2f(x, y + h);
            glEnd();
            glColor4f(1f, 1f, 1f, 1f);
            glEnable(GL_TEXTURE_2D);
        }

        private void EnsureTextAtlas(GpuUiPrototypeScene scene, bool linear)
        {
            string key = scene.ToString() + "|" + (liveScene != null ? liveScene.MapId + liveScene.GameMode + (liveScene.Hud != null ? liveScene.Hud.Wave.ToString(CultureInfo.InvariantCulture) + liveScene.Hud.Health.ToString(CultureInfo.InvariantCulture) : "") : "");
            if (textureReady && string.Equals(atlasKey, key, StringComparison.Ordinal)) 
            {
                glBindTexture(GL_TEXTURE_2D, textureId);
                SetTextureSampling(linear);
                return;
            }
            atlasKey = key;
            if (atlasBitmap != null) atlasBitmap.Dispose();
            atlasBitmap = BuildTextAtlas(scene, liveScene, out textRects);
            if (textureId == 0)
            {
                int[] ids = new int[1];
                glGenTextures(1, ids);
                textureId = ids[0];
            }
            glBindTexture(GL_TEXTURE_2D, textureId);
            SetTextureSampling(linear);
            byte[] pixels = BitmapToRgba(atlasBitmap);
            GCHandle handle = GCHandle.Alloc(pixels, GCHandleType.Pinned);
            try
            {
                glTexImage2D(GL_TEXTURE_2D, 0, GL_RGBA, atlasBitmap.Width, atlasBitmap.Height, 0, GL_RGBA, GL_UNSIGNED_BYTE, handle.AddrOfPinnedObject());
            }
            finally
            {
                handle.Free();
            }
            textureReady = true;
        }

        private static Bitmap BuildTextAtlas(GpuUiPrototypeScene scene, DeadSignalFrameScene live, out Dictionary<string, Rectangle> rects)
        {
            List<string> labels = LabelsFor(scene, live);
            rects = new Dictionary<string, Rectangle>(StringComparer.OrdinalIgnoreCase);
            Bitmap atlas = new Bitmap(AtlasSize, AtlasSize, PixelFormat.Format32bppPArgb);
            using (Graphics g = Graphics.FromImage(atlas))
            using (Font font = new Font(FontFamily.GenericSansSerif, 28f, FontStyle.Bold, GraphicsUnit.Pixel))
            using (SolidBrush brush = new SolidBrush(Color.FromArgb(245, 255, 239, 196)))
            {
                g.Clear(Color.Transparent);
                g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.SingleBitPerPixelGridFit;
                int x = 4;
                int y = 4;
                int rowH = 0;
                for (int i = 0; i < labels.Count; i++)
                {
                    string label = labels[i];
                    SizeF size = g.MeasureString(label, font, 760);
                    int w = Math.Max(12, Math.Min(820, (int)Math.Ceiling(size.Width) + 8));
                    int h = Math.Max(18, (int)Math.Ceiling(size.Height) + 8);
                    if (x + w > AtlasSize - 4)
                    {
                        x = 4;
                        y += rowH + 4;
                        rowH = 0;
                    }
                    if (y + h > AtlasSize - 4) break;
                    Rectangle rect = new Rectangle(x, y, w, h);
                    rects[label] = rect;
                    g.DrawString(label, font, brush, new RectangleF(x + 2, y + 2, w - 4, h - 4));
                    x += w + 4;
                    if (h > rowH) rowH = h;
                }
            }
            return atlas;
        }

        private static List<string> LabelsFor(GpuUiPrototypeScene scene, DeadSignalFrameScene live)
        {
            List<string> labels = new List<string>();
            string[] common = new[] { "A", "B", "X", "Y", "LT/RT", "Mouse", "E", "> Start Game", "Maps", "Mining Farm", "Exit" };
            labels.AddRange(common);
            if (scene == GpuUiPrototypeScene.Hud)
            {
                labels.AddRange(new[] { "LVL 18", "67% XP", "Score", "Health", "Armor", "Ammo", "Points", "Throw", "Weapon", "4270", "85", "40", "30 / 120", "1350", "Grenade", "AK-47 +3", "Open Door", "Reload" });
            }
            else if (scene == GpuUiPrototypeScene.ProfilePause)
            {
                labels.AddRange(new[] { "PILOT", "Ready up, choose a survivor, and start a run.", "Level\n18", "XP\n42.3K", "Best Score\n17026", "Best Wave\n8", "Career Kills\n612", "Bunker Guard", "Field Medic", "Scavenger", "KEYBOARD / CONTROLLER", "Select", "Back", "Tabs", "Click" });
            }
            else if (scene == GpuUiPrototypeScene.ClassLeaderboardCards)
            {
                labels.AddRange(new[] { "DEATHMATCH CLASS / LEADERBOARD / CARDS", "Saved Class", "Primary: Thompson", "Sidearm: M1911", "Card: Pink Pistol", "Match Board", "1. Joey  18K  27", "2. PILOT  16K  25", "3. Finch  9K  14", "4. Adler  7K  9", "Trading Cards", "Pink Pistol", "Owned: 1/5, 3/5", "Red Pistol", "Owned: 60/1000, 75/1000, 81/1000" });
            }
            else if (scene == GpuUiPrototypeScene.MiningFarm)
            {
                labels.AddRange(new[] { "MINING FARM", "Next block in 06:42", "Miners", "Hand Crank Miner  Power 1.0", "Neon Hash Rig  Power 4.5", "Vacuum Tube Array  Power 9.0", "Public Ledger", "Block 1248: 6.25 GOLD mined", "Fees: 0.018 GOLD", "Pink Pistol 3/5 purchased", "Miner #842 sold for 40 GOLD", "Buy Miners", "Cards" });
            }
            else
            {
                labels.Add("GPU UI TEST OVERLAY");
                string mode = live != null ? live.GameMode : "test";
                string map = live != null ? live.MapId : "map";
                labels.Add("Mode " + mode + "  Map " + map);
                if (live != null && live.Hud != null) labels.Add("Wave " + live.Hud.Wave.ToString(CultureInfo.InvariantCulture) + "  Health " + live.Hud.Health.ToString("0", CultureInfo.InvariantCulture) + "  Ammo/Points shown by GDI below");
                labels.Add("Existing GDI menus remain clickable underneath.");
            }
            return labels;
        }

        private static int CountVisibleUiPixels(Bitmap bitmap)
        {
            int count = 0;
            for (int y = 0; y < bitmap.Height; y += 2)
            {
                for (int x = 0; x < bitmap.Width; x += 2)
                {
                    Color c = bitmap.GetPixel(x, y);
                    if (c.R > 95 || c.G > 95 || c.B > 95) count += 4;
                }
            }
            return count;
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

    internal sealed class GpuUiValidation
    {
        public readonly string FileName;
        public readonly string Scene;
        public readonly string Sampling;
        public readonly int Width;
        public readonly int Height;
        public readonly int VisiblePixels;
        public readonly bool Readable;

        public GpuUiValidation(string fileName, string scene, string sampling, int width, int height, int visiblePixels, bool readable)
        {
            FileName = fileName ?? "";
            Scene = scene ?? "";
            Sampling = sampling ?? "";
            Width = width;
            Height = height;
            VisiblePixels = visiblePixels;
            Readable = readable;
        }
    }
}
