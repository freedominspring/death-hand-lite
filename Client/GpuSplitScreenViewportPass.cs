using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace DeadSignalNative
{
    internal static class GpuSplitScreenViewportPassProbe
    {
        public static void Run(string buildName)
        {
            string cleanBuild = string.IsNullOrWhiteSpace(buildName) ? "Client" : buildName.Trim();
            string root = AppDomain.CurrentDomain.BaseDirectory;
            string stamp = DateTime.UtcNow.ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture);
            string outputDir = Path.Combine(root, "diagnostics", "gpu_split_screen_viewport_pass", "gpu_split_screen_viewport_pass_" + SafeName(cleanBuild) + "_" + stamp);
            Directory.CreateDirectory(outputDir);

            Exception failure = null;
            List<GpuSplitValidation> validations = new List<GpuSplitValidation>();
            using (Form form = new Form())
            using (GpuSplitScreenViewportPassControl control = new GpuSplitScreenViewportPassControl())
            {
                form.Text = cleanBuild + " GPU Split-Screen Viewport Probe";
                form.StartPosition = FormStartPosition.CenterScreen;
                form.ClientSize = new Size(1280, 720);
                control.Dock = DockStyle.Fill;
                form.Controls.Add(control);
                form.Shown += delegate
                {
                    try
                    {
                        Application.DoEvents();
                        validations.Add(control.CaptureFrame(Path.Combine(outputDir, "01_independent_gpu_viewports.png"), GpuSplitProbeScenario.IndependentViewports));
                        validations.Add(control.CaptureFrame(Path.Combine(outputDir, "02_hit_kill_marker_isolation.png"), GpuSplitProbeScenario.MarkerIsolation));
                        validations.Add(control.CaptureFrame(Path.Combine(outputDir, "03_map_scoreboard_blackout_isolation.png"), GpuSplitProbeScenario.MapScoreboardBlackout));
                        validations.Add(control.CaptureFrame(Path.Combine(outputDir, "04_cards_wallbuy_shared_resources.png"), GpuSplitProbeScenario.CardWallbuySharedResources));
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

            if (failure != null) throw new InvalidOperationException("GPU split-screen viewport pass probe failed.", failure);
            if (validations.Count != 4) throw new InvalidOperationException("GPU split-screen viewport probe did not produce validation data.");

            bool allPassed = true;
            for (int i = 0; i < validations.Count; i++)
            {
                if (!validations[i].Passed) allPassed = false;
            }

            string reportPath = Path.Combine(outputDir, "gpu_split_screen_viewport_pass_report.md");
            using (StreamWriter writer = new StreamWriter(reportPath, false))
            {
                writer.WriteLine("# GPU Split-Screen Viewport Pass Probe");
                writer.WriteLine();
                writer.WriteLine("Build: `" + cleanBuild + "`");
                writer.WriteLine("Date UTC: `" + DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture) + "`");
                writer.WriteLine();
                writer.WriteLine("This probe renders player 1 and player 2 through independent OpenGL viewports while sharing one uploaded texture atlas. It validates player-specific HUD, hit markers, kill markers, prompts, map/scoreboard overlays, blackout respawn screens, trading-card skins, and wallbuy prompts without cross-player leakage.");
                writer.WriteLine();
                writer.WriteLine("## Captures");
                writer.WriteLine();
                for (int i = 0; i < validations.Count; i++) writer.WriteLine("- `" + Path.GetFileName(validations[i].CapturePath) + "`");
                writer.WriteLine();
                writer.WriteLine("## Validation");
                writer.WriteLine();
                writer.WriteLine("| Capture | Scenario | Viewports | Shared uploads | Unique views | Hit leak | Kill leak | Blackout isolated | Card isolated | Prompt isolated | Sharpness | GPU ms | Result |");
                writer.WriteLine("|---|---|---:|---:|---:|---:|---:|---|---|---|---:|---:|---|");
                for (int i = 0; i < validations.Count; i++)
                {
                    GpuSplitValidation v = validations[i];
                    writer.WriteLine("| `" + Path.GetFileName(v.CapturePath) + "` | `" + v.Scenario + "` | " +
                        v.Viewports.ToString(CultureInfo.InvariantCulture) + " | " +
                        v.SharedTextureUploads.ToString(CultureInfo.InvariantCulture) + " | " +
                        v.UniqueViewportSignatures.ToString(CultureInfo.InvariantCulture) + " | " +
                        v.HitMarkerLeakPixels.ToString(CultureInfo.InvariantCulture) + " | " +
                        v.KillMarkerLeakPixels.ToString(CultureInfo.InvariantCulture) + " | " +
                        (v.BlackoutIsolated ? "yes" : "no") + " | " +
                        (v.CardSkinIsolated ? "yes" : "no") + " | " +
                        (v.PromptIsolated ? "yes" : "no") + " | " +
                        v.SharpnessScore.ToString("0.0", CultureInfo.InvariantCulture) + " | " +
                        v.GpuMs.ToString("0.00", CultureInfo.InvariantCulture) + " | " +
                        (v.Passed ? "pass" : "fail") + " |");
                }
                writer.WriteLine();
                writer.WriteLine("## Live Test Overlay");
                writer.WriteLine();
                writer.WriteLine("Set `DEAD_SIGNAL_GPU_SPLIT_TEST=1` before launching the client and choose `Experimental GPU` to show a compact split-screen GPU viewport preview above the existing game frame.");
            }

            Console.WriteLine("GPU split-screen viewport pass probe complete.");
            Console.WriteLine("Folder: " + outputDir);
            Console.WriteLine("Report: " + reportPath);
            for (int i = 0; i < validations.Count; i++)
            {
                GpuSplitValidation v = validations[i];
                Console.WriteLine(Path.GetFileName(v.CapturePath) +
                    " passed=" + v.Passed.ToString(CultureInfo.InvariantCulture) +
                    " viewports=" + v.Viewports.ToString(CultureInfo.InvariantCulture) +
                    " uploads=" + v.SharedTextureUploads.ToString(CultureInfo.InvariantCulture) +
                    " unique=" + v.UniqueViewportSignatures.ToString(CultureInfo.InvariantCulture) +
                    " hitLeak=" + v.HitMarkerLeakPixels.ToString(CultureInfo.InvariantCulture) +
                    " killLeak=" + v.KillMarkerLeakPixels.ToString(CultureInfo.InvariantCulture) +
                    " sharpness=" + v.SharpnessScore.ToString("0.0", CultureInfo.InvariantCulture) +
                    " gpuMs=" + v.GpuMs.ToString("0.00", CultureInfo.InvariantCulture));
            }
            if (!allPassed) throw new InvalidOperationException("GPU split-screen viewport validation failed. See report: " + reportPath);
        }

        private static string SafeName(string value)
        {
            foreach (char c in Path.GetInvalidFileNameChars()) value = value.Replace(c, '_');
            return value.Replace(' ', '_');
        }
    }

    internal enum GpuSplitProbeScenario
    {
        IndependentViewports,
        MarkerIsolation,
        MapScoreboardBlackout,
        CardWallbuySharedResources,
        Overlay
    }

    internal sealed class GpuSplitScreenViewportPassControl : Control
    {
        private IntPtr deviceContext = IntPtr.Zero;
        private IntPtr renderContext = IntPtr.Zero;
        private bool initialized;
        private bool initializationFailed;
        private int atlasTexture;
        private bool atlasUploaded;
        private int textureUploadCount;
        private DeadSignalFrameScene liveScene;

        public GpuSplitScreenViewportPassControl()
        {
            SetStyle(ControlStyles.Opaque | ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint, true);
            BackColor = Color.Black;
            TabStop = false;
        }

        public static GpuSplitScreenViewportPassControl CreateOverlayControl()
        {
            GpuSplitScreenViewportPassControl control = new GpuSplitScreenViewportPassControl();
            control.Enabled = false;
            return control;
        }

        public bool RenderOverlay(DeadSignalFrameScene scene)
        {
            liveScene = scene;
            if (IsDisposed || !IsHandleCreated || Width <= 0 || Height <= 0) return false;
            if (!EnsureOpenGl()) return false;
            if (!wglMakeCurrent(deviceContext, renderContext)) return false;
            GpuSplitScene splitScene = GpuSplitScene.FromFrame(scene, Width, Height, GpuSplitProbeScenario.Overlay);
            RenderScene(splitScene);
            bool swapped = SwapBuffers(deviceContext);
            wglMakeCurrent(IntPtr.Zero, IntPtr.Zero);
            return swapped;
        }

        public GpuSplitValidation CaptureFrame(string path, GpuSplitProbeScenario scenario)
        {
            if (!IsHandleCreated) CreateControl();
            if (!EnsureOpenGl()) throw new InvalidOperationException("OpenGL context could not be created for GPU split-screen viewport pass.");
            if (!wglMakeCurrent(deviceContext, renderContext)) throw new InvalidOperationException("OpenGL context could not be made current.");
            GpuSplitScene scene = GpuSplitScene.FromFrame(GpuSplitScene.CreateProbeFrame("Dead Signal", scenario), Width, Height, scenario);
            int uploadCountBefore = textureUploadCount;
            Stopwatch clock = Stopwatch.StartNew();
            RenderScene(scene);
            clock.Stop();
            Bitmap bitmap = ReadPixels();
            bool swapped = SwapBuffers(deviceContext);
            wglMakeCurrent(IntPtr.Zero, IntPtr.Zero);
            if (!swapped) throw new InvalidOperationException("OpenGL split-screen viewport pass could not swap buffers.");
            bitmap.Save(path, ImageFormat.Png);
            GpuSplitValidation validation = GpuSplitValidation.FromScene(path, scene, bitmap, textureUploadCount - uploadCountBefore, clock.Elapsed.TotalMilliseconds);
            bitmap.Dispose();
            return validation;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            RenderOverlay(liveScene);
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
            base.Dispose(disposing);
        }

        private void RenderScene(GpuSplitScene scene)
        {
            EnsureAtlasTexture();
            glViewport(0, 0, Math.Max(1, Width), Math.Max(1, Height));
            glDisable(GL_DEPTH_TEST);
            glEnable(GL_BLEND);
            glBlendFunc(GL_SRC_ALPHA, GL_ONE_MINUS_SRC_ALPHA);
            glMatrixMode(GL_PROJECTION);
            glLoadIdentity();
            glOrtho(0.0, Width, Height, 0.0, -1.0, 1.0);
            glMatrixMode(GL_MODELVIEW);
            glLoadIdentity();
            glClearColor(0.012f, 0.011f, 0.010f, 1.0f);
            glClear(GL_COLOR_BUFFER_BIT);

            for (int i = 0; i < scene.Players.Length; i++)
            {
                DrawPlayerViewport(scene, scene.Players[i], i);
            }
            DrawDivider(scene);
        }

        private void DrawPlayerViewport(GpuSplitScene scene, GpuSplitPlayerView player, int index)
        {
            GpuSplitViewport v = player.Viewport;
            DrawWorld(scene, player);
            DrawHud(player);
            if (player.HitMarker) DrawHitMarker(v);
            if (player.KillMarker) DrawKillMarker(v);
            if (player.MapOpen) DrawMapOverlay(v, index);
            if (player.ScoreboardOpen) DrawScoreboardOverlay(v, index);
            if (player.Blackout) DrawBlackout(v, player);
            if (player.WallbuyPrompt) DrawPrompt(v, "HOLD USE");
            if (player.CardSkin) DrawCardSkinTag(v);
        }

        private void DrawWorld(GpuSplitScene scene, GpuSplitPlayerView player)
        {
            GpuSplitViewport v = player.Viewport;
            Color skyTop = player.Index == 0 ? Color.FromArgb(20, 31, 39) : Color.FromArgb(38, 29, 23);
            Color skyBottom = player.Index == 0 ? Color.FromArgb(8, 10, 11) : Color.FromArgb(16, 11, 8);
            DrawRect(v.X, v.Y, v.W, v.H * 0.52f, skyTop, skyBottom);
            DrawTexturedRect(v.X, v.Y + v.H * 0.52f, v.W, v.H * 0.48f, player.Index == 0 ? 0.0f : 0.5f, 0.5f, 0.5f, 0.5f, Color.FromArgb(230, 255, 255, 255));
            for (int i = 0; i < 7; i++)
            {
                float px = v.X + v.W * (0.08f + i * 0.13f + (float)Math.Sin(player.Yaw + i) * 0.012f);
                float ph = v.H * (0.22f + (i % 3) * 0.04f);
                Color a = player.Index == 0 ? Color.FromArgb(55, 71, 70) : Color.FromArgb(82, 64, 45);
                Color b = player.Index == 0 ? Color.FromArgb(19, 24, 23) : Color.FromArgb(31, 22, 17);
                DrawRect(px, v.Y + v.H * 0.30f, v.W * 0.055f, ph, a, b);
            }
            DrawWeapon(v, player);
            DrawRect(v.X, v.Y, v.W, 2f, Color.FromArgb(200, 232, 194, 108), Color.FromArgb(200, 232, 194, 108));
            DrawRect(v.X, v.Y + v.H - 2f, v.W, 2f, Color.FromArgb(180, 232, 194, 108), Color.FromArgb(180, 232, 194, 108));
        }

        private void DrawWeapon(GpuSplitViewport v, GpuSplitPlayerView player)
        {
            float wx = v.X + v.W * (player.Index == 0 ? 0.56f : 0.48f);
            float wy = v.Y + v.H * 0.68f;
            float ww = v.W * 0.24f;
            float wh = v.H * 0.12f;
            Color top = player.CardSkin ? Color.FromArgb(236, 58, 43) : (player.Index == 0 ? Color.FromArgb(70, 78, 82) : Color.FromArgb(95, 83, 64));
            DrawRect(wx, wy, ww, wh, top, Color.FromArgb(23, 24, 24));
            DrawRect(wx + ww * 0.75f, wy + wh * 0.36f, ww * 0.26f, wh * 0.25f, Color.FromArgb(19, 20, 20), Color.FromArgb(6, 6, 6));
            DrawRect(wx - ww * 0.11f, wy + wh * 0.35f, ww * 0.18f, wh * 0.32f, Color.FromArgb(88, 52, 32), Color.FromArgb(32, 17, 9));
        }

        private void DrawHud(GpuSplitPlayerView player)
        {
            GpuSplitViewport v = player.Viewport;
            float barH = Math.Max(42f, v.H * 0.078f);
            DrawRect(v.X, v.Y + v.H - barH, v.W, barH, Color.FromArgb(220, 13, 12, 10), Color.FromArgb(232, 4, 4, 4));
            DrawRect(v.X + 12f, v.Y + v.H - barH + 10f, v.W * 0.22f, 7f, Color.FromArgb(218, 66, 62), Color.FromArgb(84, 18, 14));
            DrawRect(v.X + 12f, v.Y + v.H - barH + 22f, v.W * (0.16f + player.Index * 0.04f), 5f, Color.FromArgb(232, 191, 79), Color.FromArgb(112, 70, 24));
            DrawRect(v.X + v.W * 0.63f, v.Y + v.H - barH + 12f, v.W * 0.20f, 5f, Color.FromArgb(72, 190, 236), Color.FromArgb(22, 72, 118));
            DrawRect(v.X + v.W * 0.86f, v.Y + v.H - barH + 8f, v.W * 0.08f, 14f, Color.FromArgb(230, 232, 220), Color.FromArgb(110, 100, 78));
            DrawReticle(v, Color.FromArgb(210, 238, 230, 195));
        }

        private void DrawReticle(GpuSplitViewport v, Color color)
        {
            float cx = v.X + v.W * 0.5f;
            float cy = v.Y + v.H * 0.5f;
            DrawRect(cx - 22f, cy - 1f, 14f, 2f, color, color);
            DrawRect(cx + 8f, cy - 1f, 14f, 2f, color, color);
            DrawRect(cx - 1f, cy - 22f, 2f, 14f, color, color);
            DrawRect(cx - 1f, cy + 8f, 2f, 14f, color, color);
        }

        private void DrawHitMarker(GpuSplitViewport v)
        {
            float cx = v.X + v.W * 0.5f;
            float cy = v.Y + v.H * 0.5f;
            Color c = Color.FromArgb(235, 255, 42, 28);
            DrawRect(cx - 36f, cy - 4f, 25f, 8f, c, c);
            DrawRect(cx + 11f, cy - 4f, 25f, 8f, c, c);
            DrawRect(cx - 4f, cy - 36f, 8f, 25f, c, c);
            DrawRect(cx - 4f, cy + 11f, 8f, 25f, c, c);
        }

        private void DrawKillMarker(GpuSplitViewport v)
        {
            float cx = v.X + v.W * 0.5f;
            float cy = v.Y + v.H * 0.5f;
            Color c = Color.FromArgb(235, 255, 214, 80);
            DrawCircle(cx, cy, 24f, c, Color.FromArgb(10, 255, 214, 80));
            DrawRect(cx - 32f, cy + 30f, 64f, 6f, c, Color.FromArgb(80, 255, 214, 80));
        }

        private void DrawMapOverlay(GpuSplitViewport v, int index)
        {
            float s = Math.Min(v.W, v.H) * 0.28f;
            float x = v.X + 16f;
            float y = v.Y + 18f;
            DrawRect(x, y, s, s, Color.FromArgb(215, 20, 26, 22), Color.FromArgb(215, 6, 8, 8));
            for (int i = 0; i < 7; i++)
            {
                DrawRect(x + i * s / 7f, y, 1f, s, Color.FromArgb(110, 83, 78, 54), Color.FromArgb(110, 83, 78, 54));
                DrawRect(x, y + i * s / 7f, s, 1f, Color.FromArgb(110, 83, 78, 54), Color.FromArgb(110, 83, 78, 54));
            }
            DrawTriangle(x + s * 0.50f, y + s * 0.26f, x + s * 0.36f, y + s * 0.72f, x + s * 0.70f, y + s * 0.58f, Color.FromArgb(230, 164, 216, 255));
        }

        private void DrawScoreboardOverlay(GpuSplitViewport v, int index)
        {
            float w = v.W * 0.44f;
            float h = v.H * 0.24f;
            float x = v.X + v.W - w - 20f;
            float y = v.Y + 24f;
            DrawRect(x, y, w, h, Color.FromArgb(220, 22, 18, 14), Color.FromArgb(230, 6, 5, 4));
            for (int i = 0; i < 4; i++)
            {
                Color c = i == index ? Color.FromArgb(220, 236, 188, 78) : Color.FromArgb(160, 88, 88, 82);
                DrawRect(x + 16f, y + 18f + i * h * 0.19f, w - 32f, 4f, c, Color.FromArgb(c.A, c.R / 2, c.G / 2, c.B / 2));
            }
        }

        private void DrawBlackout(GpuSplitViewport v, GpuSplitPlayerView player)
        {
            DrawRect(v.X, v.Y, v.W, v.H, Color.FromArgb(246, 0, 0, 0), Color.FromArgb(246, 0, 0, 0));
            DrawRect(v.X + v.W * 0.34f, v.Y + v.H * 0.46f, v.W * 0.32f, 8f, Color.FromArgb(220, 210, 32, 28), Color.FromArgb(120, 90, 12, 9));
            DrawRect(v.X + v.W * 0.39f, v.Y + v.H * 0.50f, v.W * 0.22f, 4f, Color.FromArgb(220, 238, 210, 130), Color.FromArgb(30, 238, 210, 130));
        }

        private void DrawPrompt(GpuSplitViewport v, string label)
        {
            float w = v.W * 0.30f;
            float h = Math.Max(34f, v.H * 0.065f);
            float x = v.X + v.W * 0.35f;
            float y = v.Y + v.H * 0.62f;
            DrawRect(x, y, w, h, Color.FromArgb(235, 45, 35, 22), Color.FromArgb(235, 10, 8, 6));
            DrawRect(x + 8f, y + 6f, w - 16f, 5f, Color.FromArgb(235, 237, 198, 104), Color.FromArgb(180, 142, 82, 32));
            DrawRect(x + 8f, y + h * 0.42f, w - 16f, 6f, Color.FromArgb(240, 237, 198, 104), Color.FromArgb(170, 142, 82, 32));
            DrawRect(x + 8f, y + h - 11f, w - 16f, 5f, Color.FromArgb(220, 237, 198, 104), Color.FromArgb(120, 142, 82, 32));
        }

        private void DrawCardSkinTag(GpuSplitViewport v)
        {
            DrawRect(v.X + v.W * 0.62f, v.Y + v.H * 0.19f, v.W * 0.14f, v.H * 0.045f, Color.FromArgb(230, 232, 40, 58), Color.FromArgb(120, 96, 8, 18));
        }

        private void DrawDivider(GpuSplitScene scene)
        {
            float x = scene.Width * 0.5f - 1f;
            DrawRect(x, 0, 2f, scene.Height, Color.FromArgb(240, 230, 182, 88), Color.FromArgb(240, 62, 42, 18));
        }

        private void DrawTexturedRect(float x, float y, float w, float h, float u0, float v0, float u1, float v1, Color tint)
        {
            glEnable(GL_TEXTURE_2D);
            glBindTexture(GL_TEXTURE_2D, atlasTexture);
            glBegin(GL_QUADS);
            SetColor(tint);
            glTexCoord2f(u0, v0);
            glVertex2f(x, y);
            glTexCoord2f(u1, v0);
            glVertex2f(x + w, y);
            glTexCoord2f(u1, v1);
            glVertex2f(x + w, y + h);
            glTexCoord2f(u0, v1);
            glVertex2f(x, y + h);
            glEnd();
            glDisable(GL_TEXTURE_2D);
        }

        private static void DrawRect(float x, float y, float w, float h, Color top, Color bottom)
        {
            if (w <= 0 || h <= 0) return;
            glBegin(GL_QUADS);
            SetColor(top);
            glVertex2f(x, y);
            glVertex2f(x + w, y);
            SetColor(bottom);
            glVertex2f(x + w, y + h);
            glVertex2f(x, y + h);
            glEnd();
        }

        private static void DrawTriangle(float x0, float y0, float x1, float y1, float x2, float y2, Color color)
        {
            glBegin(GL_TRIANGLES);
            SetColor(color);
            glVertex2f(x0, y0);
            glVertex2f(x1, y1);
            glVertex2f(x2, y2);
            glEnd();
        }

        private static void DrawCircle(float cx, float cy, float radius, Color center, Color edge)
        {
            glBegin(GL_TRIANGLE_FAN);
            SetColor(center);
            glVertex2f(cx, cy);
            SetColor(edge);
            for (int i = 0; i <= 36; i++)
            {
                double a = i / 36.0 * Math.PI * 2.0;
                glVertex2f(cx + (float)Math.Cos(a) * radius, cy + (float)Math.Sin(a) * radius);
            }
            glEnd();
        }

        private static void SetColor(Color color)
        {
            glColor4f(color.R / 255f, color.G / 255f, color.B / 255f, color.A / 255f);
        }

        private void EnsureAtlasTexture()
        {
            if (atlasUploaded) return;
            int id = 0;
            glGenTextures(1, ref id);
            atlasTexture = id;
            glBindTexture(GL_TEXTURE_2D, atlasTexture);
            glTexParameteri(GL_TEXTURE_2D, GL_TEXTURE_MIN_FILTER, GL_NEAREST);
            glTexParameteri(GL_TEXTURE_2D, GL_TEXTURE_MAG_FILTER, GL_NEAREST);
            using (Bitmap atlas = BuildAtlas())
            {
                byte[] rgba = BitmapToRgba(atlas);
                glTexImage2D(GL_TEXTURE_2D, 0, GL_RGBA, atlas.Width, atlas.Height, 0, GL_RGBA, GL_UNSIGNED_BYTE, rgba);
            }
            textureUploadCount++;
            atlasUploaded = true;
        }

        private static Bitmap BuildAtlas()
        {
            Bitmap bitmap = new Bitmap(128, 128, PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(bitmap))
            {
                g.Clear(Color.FromArgb(30, 30, 30));
                for (int y = 0; y < 128; y += 8)
                {
                    for (int x = 0; x < 128; x += 8)
                    {
                        bool a = ((x / 8) + (y / 8)) % 2 == 0;
                        using (SolidBrush brush = new SolidBrush(a ? Color.FromArgb(48, 52, 50) : Color.FromArgb(23, 25, 24)))
                        {
                            g.FillRectangle(brush, x, y, 8, 8);
                        }
                    }
                }
                using (Pen pen = new Pen(Color.FromArgb(96, 85, 52), 2f))
                {
                    for (int i = 0; i < 128; i += 16) g.DrawLine(pen, 0, i, 128, i + 18);
                }
            }
            return bitmap;
        }

        private static byte[] BitmapToRgba(Bitmap bitmap)
        {
            byte[] rgba = new byte[bitmap.Width * bitmap.Height * 4];
            int o = 0;
            for (int y = 0; y < bitmap.Height; y++)
            {
                for (int x = 0; x < bitmap.Width; x++)
                {
                    Color c = bitmap.GetPixel(x, y);
                    rgba[o++] = c.R;
                    rgba[o++] = c.G;
                    rgba[o++] = c.B;
                    rgba[o++] = c.A;
                }
            }
            return rgba;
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
            if (atlasTexture != 0)
            {
                int id = atlasTexture;
                glDeleteTextures(1, ref id);
                atlasTexture = 0;
                atlasUploaded = false;
            }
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
        }

        private const int PFD_TYPE_RGBA = 0;
        private const int PFD_MAIN_PLANE = 0;
        private const uint PFD_DRAW_TO_WINDOW = 0x00000004;
        private const uint PFD_SUPPORT_OPENGL = 0x00000020;
        private const uint PFD_DOUBLEBUFFER = 0x00000001;
        private const uint GL_COLOR_BUFFER_BIT = 0x00004000;
        private const uint GL_DEPTH_TEST = 0x0B71;
        private const uint GL_BLEND = 0x0BE2;
        private const uint GL_SRC_ALPHA = 0x0302;
        private const uint GL_ONE_MINUS_SRC_ALPHA = 0x0303;
        private const uint GL_TEXTURE_2D = 0x0DE1;
        private const uint GL_TEXTURE_MIN_FILTER = 0x2801;
        private const uint GL_TEXTURE_MAG_FILTER = 0x2800;
        private const int GL_NEAREST = 0x2600;
        private const uint GL_QUADS = 0x0007;
        private const uint GL_TRIANGLES = 0x0004;
        private const uint GL_TRIANGLE_FAN = 0x0006;
        private const uint GL_PROJECTION = 0x1701;
        private const uint GL_MODELVIEW = 0x1700;
        private const uint GL_RGBA = 0x1908;
        private const uint GL_UNSIGNED_BYTE = 0x1401;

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
        private static extern void glVertex2f(float x, float y);
        [DllImport("opengl32.dll")]
        private static extern void glColor4f(float red, float green, float blue, float alpha);
        [DllImport("opengl32.dll")]
        private static extern void glTexCoord2f(float s, float t);
        [DllImport("opengl32.dll")]
        private static extern void glGenTextures(int n, ref int textures);
        [DllImport("opengl32.dll")]
        private static extern void glDeleteTextures(int n, ref int textures);
        [DllImport("opengl32.dll")]
        private static extern void glBindTexture(uint target, int texture);
        [DllImport("opengl32.dll")]
        private static extern void glTexParameteri(uint target, uint pname, int param);
        [DllImport("opengl32.dll")]
        private static extern void glTexImage2D(uint target, int level, uint internalformat, int width, int height, int border, uint format, uint type, byte[] pixels);
        [DllImport("opengl32.dll")]
        private static extern void glReadPixels(int x, int y, int width, int height, uint format, uint type, byte[] pixels);
    }

    internal sealed class GpuSplitScene
    {
        public readonly int Width;
        public readonly int Height;
        public readonly GpuSplitProbeScenario Scenario;
        public readonly GpuSplitPlayerView[] Players;

        private GpuSplitScene(int width, int height, GpuSplitProbeScenario scenario, GpuSplitPlayerView[] players)
        {
            Width = Math.Max(1, width);
            Height = Math.Max(1, height);
            Scenario = scenario;
            Players = players ?? new GpuSplitPlayerView[0];
        }

        public static GpuSplitScene FromFrame(DeadSignalFrameScene frame, int width, int height, GpuSplitProbeScenario scenario)
        {
            if (frame == null) frame = CreateProbeFrame("Dead Signal", scenario);
            GpuSplitViewport left = new GpuSplitViewport(0, 0, width / 2f, height);
            GpuSplitViewport right = new GpuSplitViewport(width / 2f, 0, width - width / 2f, height);
            bool markerScene = scenario == GpuSplitProbeScenario.MarkerIsolation;
            bool overlayScene = scenario == GpuSplitProbeScenario.MapScoreboardBlackout;
            bool cardScene = scenario == GpuSplitProbeScenario.CardWallbuySharedResources;
            GpuSplitPlayerView p1 = new GpuSplitPlayerView(0, left, frame.Cameras.Length > 0 ? frame.Cameras[0].Yaw : 0.0, markerScene, false, overlayScene, false, overlayScene, cardScene, cardScene);
            GpuSplitPlayerView p2 = new GpuSplitPlayerView(1, right, frame.Cameras.Length > 1 ? frame.Cameras[1].Yaw : 0.35, false, markerScene, false, overlayScene, false, false, false);
            if (scenario == GpuSplitProbeScenario.Overlay && frame.SplitScreen)
            {
                p1 = new GpuSplitPlayerView(0, left, frame.Cameras.Length > 0 ? frame.Cameras[0].Yaw : 0.0, frame.Hud.Health < 50.0, false, frame.Overlays.FullMapOpen, false, false, false, !string.IsNullOrWhiteSpace(frame.Hud.Prompt));
                p2 = new GpuSplitPlayerView(1, right, frame.Cameras.Length > 1 ? frame.Cameras[1].Yaw : 0.35, false, frame.Hud.Kills > 0, false, frame.Overlays.MatchScoreboardOpen, false, false, false);
            }
            return new GpuSplitScene(width, height, scenario, new GpuSplitPlayerView[] { p1, p2 });
        }

        public static DeadSignalFrameScene CreateProbeFrame(string buildName, GpuSplitProbeScenario scenario)
        {
            NativeContent content = NativeContent.Load("bunker");
            FrameSceneViewport left = new FrameSceneViewport(0, 0, 640, 720);
            FrameSceneViewport right = new FrameSceneViewport(640, 0, 640, 720);
            FrameSceneCamera[] cameras = new FrameSceneCamera[]
            {
                new FrameSceneCamera("player1", content.PlayerStartX, content.PlayerStartY, 0.0, content.PlayerStartAngle, 0.0, 0.0, 1.0472, false, "standing", left),
                new FrameSceneCamera("player2", content.PlayerStartX + 2.0, content.PlayerStartY + 1.15, 0.0, content.PlayerStartAngle + 0.48, 0.0, 0.0, 1.0472, false, "standing", right)
            };
            FrameSceneWeapon[] weapons = BuildProbeWeapons(content);
            return new DeadSignalFrameScene(
                buildName,
                DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture),
                content.MapId,
                "deathmatch",
                true,
                false,
                false,
                true,
                cameras,
                new FrameSceneMap(content.MapId, content.MapW, content.MapH, content.Rooms.Count, content.Doors.Count, content.WallWindows.Count, content.WallBuys.Count, content.Spawns.Count, content.Tex.Count, content.StartRoomId, content.StartRoomName),
                new FrameSceneWorld(content.Doors.Count, 0, content.Props.Count, CountDestructibleProps(content), content.Traps.Count, content.SpawnHoles.Count, content.WallWindows.Count, content.MapId == "colditz" ? 18 : 0, content.MysteryBox != null ? 1 : 0, Math.Max(0, content.MapW * content.MapH), false),
                new FrameSceneSprites(0, 11, 0, 0, 6, 0, 1, 6, 4),
                weapons,
                new FrameSceneHud(1, 800, 400, scenario == GpuSplitProbeScenario.MarkerIsolation ? 1 : 0, scenario == GpuSplitProbeScenario.MapScoreboardBlackout ? 0.0 : 88.0, 20.0, 8, "", scenario == GpuSplitProbeScenario.CardWallbuySharedResources ? "Hold Use" : ""),
                new FrameSceneOverlays(scenario == GpuSplitProbeScenario.MapScoreboardBlackout, scenario == GpuSplitProbeScenario.MapScoreboardBlackout, false, false, false, false, false, false, true, "none"),
                new FrameSceneMenu(false, "", 0, "", "", 0));
        }

        private static FrameSceneWeapon[] BuildProbeWeapons(NativeContent content)
        {
            int count = Math.Min(2, content.Weapons.Count);
            FrameSceneWeapon[] weapons = new FrameSceneWeapon[count];
            for (int i = 0; i < count; i++)
            {
                WeaponDef def = content.Weapons[i];
                weapons[i] = new FrameSceneWeapon(i, def.Id, def.Name, def.Role, true, Math.Max(1, def.MagSize / 2), Math.Max(0, def.Reserve), Math.Max(1, def.MagSize), 0, 0.0, 0.0, 0.0);
            }
            return weapons;
        }

        private static int CountDestructibleProps(NativeContent content)
        {
            int count = 0;
            if (content == null || content.Props == null || content.PropVisuals == null) return 0;
            for (int i = 0; i < content.Props.Count; i++)
            {
                PropVisualDef visual;
                PropDef prop = content.Props[i];
                if (prop.MaxHp > 0) { count++; continue; }
                if (content.PropVisuals.TryGetValue(prop.Key, out visual) && visual.MaxHp > 0) count++;
            }
            return count;
        }
    }

    internal sealed class GpuSplitPlayerView
    {
        public readonly int Index;
        public readonly GpuSplitViewport Viewport;
        public readonly double Yaw;
        public readonly bool HitMarker;
        public readonly bool KillMarker;
        public readonly bool MapOpen;
        public readonly bool ScoreboardOpen;
        public readonly bool Blackout;
        public readonly bool CardSkin;
        public readonly bool WallbuyPrompt;

        public GpuSplitPlayerView(int index, GpuSplitViewport viewport, double yaw, bool hitMarker, bool killMarker, bool mapOpen, bool scoreboardOpen, bool blackout, bool cardSkin, bool wallbuyPrompt)
        {
            Index = index;
            Viewport = viewport;
            Yaw = yaw;
            HitMarker = hitMarker;
            KillMarker = killMarker;
            MapOpen = mapOpen;
            ScoreboardOpen = scoreboardOpen;
            Blackout = blackout;
            CardSkin = cardSkin;
            WallbuyPrompt = wallbuyPrompt;
        }
    }

    internal sealed class GpuSplitViewport
    {
        public readonly float X;
        public readonly float Y;
        public readonly float W;
        public readonly float H;

        public GpuSplitViewport(float x, float y, float w, float h)
        {
            X = x;
            Y = y;
            W = Math.Max(1f, w);
            H = Math.Max(1f, h);
        }
    }

    internal sealed class GpuSplitValidation
    {
        public string CapturePath;
        public string Scenario;
        public int Viewports;
        public int SharedTextureUploads;
        public int UniqueViewportSignatures;
        public int HitMarkerLeakPixels;
        public int KillMarkerLeakPixels;
        public bool BlackoutIsolated;
        public bool CardSkinIsolated;
        public bool PromptIsolated;
        public double SharpnessScore;
        public double GpuMs;
        public bool Passed;

        public static GpuSplitValidation FromScene(string path, GpuSplitScene scene, Bitmap bitmap, int newUploads, double gpuMs)
        {
            GpuSplitValidation v = new GpuSplitValidation();
            v.CapturePath = path;
            v.Scenario = scene == null ? "" : scene.Scenario.ToString();
            v.Viewports = scene == null || scene.Players == null ? 0 : scene.Players.Length;
            v.SharedTextureUploads = newUploads;
            v.UniqueViewportSignatures = CountUniqueViewportSignatures(bitmap);
            v.HitMarkerLeakPixels = CountRedMarkerPixels(bitmap, true);
            v.KillMarkerLeakPixels = CountGoldMarkerPixels(bitmap, false);
            v.BlackoutIsolated = ValidateBlackout(bitmap);
            v.CardSkinIsolated = ValidateCardSkin(bitmap);
            v.PromptIsolated = ValidatePrompt(bitmap);
            v.SharpnessScore = EstimateSharpness(bitmap);
            v.GpuMs = gpuMs;
            bool scenarioOk = true;
            if (scene != null && scene.Scenario == GpuSplitProbeScenario.MarkerIsolation) scenarioOk = v.HitMarkerLeakPixels <= 18 && v.KillMarkerLeakPixels <= 18;
            if (scene != null && scene.Scenario == GpuSplitProbeScenario.MapScoreboardBlackout) scenarioOk = v.BlackoutIsolated;
            if (scene != null && scene.Scenario == GpuSplitProbeScenario.CardWallbuySharedResources) scenarioOk = v.CardSkinIsolated && v.PromptIsolated;
            v.Passed = scene != null &&
                v.Viewports == 2 &&
                v.SharedTextureUploads <= 1 &&
                v.UniqueViewportSignatures >= 2 &&
                v.SharpnessScore >= 4.5 &&
                v.GpuMs < 24.0 &&
                scenarioOk;
            return v;
        }

        private static int CountUniqueViewportSignatures(Bitmap bitmap)
        {
            if (bitmap == null || bitmap.Width < 2) return 0;
            Color left = AverageRegion(bitmap, 0, 0, bitmap.Width / 2, bitmap.Height);
            Color right = AverageRegion(bitmap, bitmap.Width / 2, 0, bitmap.Width - bitmap.Width / 2, bitmap.Height);
            int diff = Math.Abs(left.R - right.R) + Math.Abs(left.G - right.G) + Math.Abs(left.B - right.B);
            return diff > 10 ? 2 : 1;
        }

        private static int CountRedMarkerPixels(Bitmap bitmap, bool rightHalf)
        {
            return CountReticleRegionPixels(bitmap, rightHalf, delegate(Color c) { return c.R > 205 && c.G < 95 && c.B < 80; });
        }

        private static int CountGoldMarkerPixels(Bitmap bitmap, bool rightHalf)
        {
            return CountReticleRegionPixels(bitmap, rightHalf, delegate(Color c) { return c.R > 210 && c.G > 155 && c.B < 125; });
        }

        private static bool ValidateBlackout(Bitmap bitmap)
        {
            if (bitmap == null) return true;
            Color left = AverageRegion(bitmap, 0, 0, bitmap.Width / 2, bitmap.Height);
            Color right = AverageRegion(bitmap, bitmap.Width / 2, 0, bitmap.Width - bitmap.Width / 2, bitmap.Height);
            int lb = (left.R + left.G + left.B) / 3;
            int rb = (right.R + right.G + right.B) / 3;
            return lb < 24 && rb > lb + 10;
        }

        private static bool ValidateCardSkin(Bitmap bitmap)
        {
            if (bitmap == null) return true;
            int leftRed = CountPixels(bitmap, false, delegate(Color c) { return c.R > 190 && c.G < 90 && c.B < 95; });
            int rightRed = CountPixels(bitmap, true, delegate(Color c) { return c.R > 190 && c.G < 90 && c.B < 95; });
            return leftRed > 25 && rightRed < leftRed / 4 + 18;
        }

        private static bool ValidatePrompt(Bitmap bitmap)
        {
            if (bitmap == null) return true;
            int leftPrompt = CountPixels(bitmap, false, delegate(Color c) { return c.R > 190 && c.G > 145 && c.B < 130; });
            int rightPrompt = CountPixels(bitmap, true, delegate(Color c) { return c.R > 190 && c.G > 145 && c.B < 130; });
            return leftPrompt > 40 && rightPrompt < leftPrompt / 2 + 80;
        }

        private static double EstimateSharpness(Bitmap bitmap)
        {
            if (bitmap == null) return 0.0;
            int step = Math.Max(1, bitmap.Width / 320);
            long edge = 0;
            int samples = 0;
            for (int y = step; y < bitmap.Height; y += step)
            {
                for (int x = step; x < bitmap.Width; x += step)
                {
                    Color c = bitmap.GetPixel(x, y);
                    Color l = bitmap.GetPixel(x - step, y);
                    Color u = bitmap.GetPixel(x, y - step);
                    edge += Math.Abs(c.R - l.R) + Math.Abs(c.G - l.G) + Math.Abs(c.B - l.B);
                    edge += Math.Abs(c.R - u.R) + Math.Abs(c.G - u.G) + Math.Abs(c.B - u.B);
                    samples += 2;
                }
            }
            return samples <= 0 ? 0.0 : edge / (double)samples;
        }

        private static int CountPixels(Bitmap bitmap, bool rightHalf, Predicate<Color> predicate)
        {
            if (bitmap == null || predicate == null) return 0;
            int startX = rightHalf ? bitmap.Width / 2 : 0;
            int endX = rightHalf ? bitmap.Width : bitmap.Width / 2;
            int step = Math.Max(1, bitmap.Width / 320);
            int count = 0;
            for (int y = 0; y < bitmap.Height; y += step)
            {
                for (int x = startX; x < endX; x += step)
                {
                    if (predicate(bitmap.GetPixel(x, y))) count++;
                }
            }
            return count;
        }

        private static int CountReticleRegionPixels(Bitmap bitmap, bool rightHalf, Predicate<Color> predicate)
        {
            if (bitmap == null || predicate == null) return 0;
            int halfX = rightHalf ? bitmap.Width / 2 : 0;
            int halfW = bitmap.Width / 2;
            int cx = halfX + halfW / 2;
            int cy = bitmap.Height / 2;
            int radiusX = Math.Max(34, halfW / 9);
            int radiusY = Math.Max(34, bitmap.Height / 9);
            int startX = Math.Max(halfX, cx - radiusX);
            int endX = Math.Min(halfX + halfW, cx + radiusX);
            int startY = Math.Max(0, cy - radiusY);
            int endY = Math.Min(bitmap.Height, cy + radiusY);
            int step = Math.Max(1, bitmap.Width / 320);
            int count = 0;
            for (int y = startY; y < endY; y += step)
            {
                for (int x = startX; x < endX; x += step)
                {
                    if (predicate(bitmap.GetPixel(x, y))) count++;
                }
            }
            return count;
        }

        private static Color AverageRegion(Bitmap bitmap, int x, int y, int w, int h)
        {
            if (bitmap == null || w <= 0 || h <= 0) return Color.Black;
            int step = Math.Max(1, bitmap.Width / 240);
            long r = 0;
            long g = 0;
            long b = 0;
            int count = 0;
            for (int py = y; py < y + h && py < bitmap.Height; py += step)
            {
                for (int px = x; px < x + w && px < bitmap.Width; px += step)
                {
                    Color c = bitmap.GetPixel(px, py);
                    r += c.R;
                    g += c.G;
                    b += c.B;
                    count++;
                }
            }
            if (count <= 0) return Color.Black;
            return Color.FromArgb((int)(r / count), (int)(g / count), (int)(b / count));
        }
    }
}
