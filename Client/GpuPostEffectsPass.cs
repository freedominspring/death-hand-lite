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
    internal static class GpuPostEffectsPassProbe
    {
        public static void Run(string buildName)
        {
            string cleanBuild = string.IsNullOrWhiteSpace(buildName) ? "Client" : buildName.Trim();
            string root = AppDomain.CurrentDomain.BaseDirectory;
            string stamp = DateTime.UtcNow.ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture);
            string outputDir = Path.Combine(root, "diagnostics", "gpu_post_effects_pass", "gpu_post_effects_pass_" + SafeName(cleanBuild) + "_" + stamp);
            Directory.CreateDirectory(outputDir);

            Exception failure = null;
            List<GpuPostFxValidation> validations = new List<GpuPostFxValidation>();
            using (Form form = new Form())
            using (GpuPostEffectsPassControl control = new GpuPostEffectsPassControl())
            {
                form.Text = cleanBuild + " GPU Lighting/Fog/Post Effects Probe";
                form.StartPosition = FormStartPosition.CenterScreen;
                form.ClientSize = new Size(1280, 720);
                control.Dock = DockStyle.Fill;
                form.Controls.Add(control);
                form.Shown += delegate
                {
                    try
                    {
                        Application.DoEvents();
                        validations.Add(control.CaptureFrame(Path.Combine(outputDir, "01_bunker_darkness_flicker.png"), GpuPostFxProbeScenario.BunkerAtmosphere));
                        validations.Add(control.CaptureFrame(Path.Combine(outputDir, "02_colditz_moonlight_fog_searchlights.png"), GpuPostFxProbeScenario.ColditzMoonlightFog));
                        validations.Add(control.CaptureFrame(Path.Combine(outputDir, "03_damage_hit_recoil_explosion_waveclear.png"), GpuPostFxProbeScenario.DamageCombatFeedback));
                        validations.Add(control.CaptureFrame(Path.Combine(outputDir, "04_split_screen_postfx_budget.png"), GpuPostFxProbeScenario.SplitScreenBudget));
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

            if (failure != null) throw new InvalidOperationException("GPU post-effects pass probe failed.", failure);
            if (validations.Count != 4) throw new InvalidOperationException("GPU post-effects probe did not produce validation data.");

            bool allPassed = true;
            for (int i = 0; i < validations.Count; i++)
            {
                if (!validations[i].Passed) allPassed = false;
            }

            string reportPath = Path.Combine(outputDir, "gpu_post_effects_pass_report.md");
            using (StreamWriter writer = new StreamWriter(reportPath, false))
            {
                writer.WriteLine("# GPU Lighting, Fog, And Post Effects Probe");
                writer.WriteLine();
                writer.WriteLine("Build: `" + cleanBuild + "`");
                writer.WriteLine("Date UTC: `" + DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture) + "`");
                writer.WriteLine();
                writer.WriteLine("This probe renders bunker darkness/flicker, Colditz moonlight, searchlights, fog, damage cracks, hit flash, recoil shake, explosion glow, and wave-clear flourish as cheap OpenGL overlays in the experimental GPU path. It is an isolated validation pass; production gameplay still uses the current renderer unless the live test overlay is enabled.");
                writer.WriteLine();
                writer.WriteLine("## Captures");
                writer.WriteLine();
                for (int i = 0; i < validations.Count; i++) writer.WriteLine("- `" + Path.GetFileName(validations[i].CapturePath) + "`");
                writer.WriteLine();
                writer.WriteLine("## Validation");
                writer.WriteLine();
                writer.WriteLine("| Capture | Scenario | Viewports | Darkness | Fog bands | Searchlights | Cracks | Hit flash | Explosion | Wave clear | Effect pixels | Avg brightness | GPU ms | Result |");
                writer.WriteLine("|---|---|---:|---:|---:|---:|---:|---|---|---|---:|---:|---:|---|");
                for (int i = 0; i < validations.Count; i++)
                {
                    GpuPostFxValidation v = validations[i];
                    writer.WriteLine("| `" + Path.GetFileName(v.CapturePath) + "` | `" + v.Scenario + "` | " +
                        v.Viewports.ToString(CultureInfo.InvariantCulture) + " | " +
                        v.Darkness.ToString("0.00", CultureInfo.InvariantCulture) + " | " +
                        v.FogBands.ToString(CultureInfo.InvariantCulture) + " | " +
                        v.Searchlights.ToString(CultureInfo.InvariantCulture) + " | " +
                        v.Cracks.ToString(CultureInfo.InvariantCulture) + " | " +
                        (v.HitFlash ? "yes" : "no") + " | " +
                        (v.ExplosionGlow ? "yes" : "no") + " | " +
                        (v.WaveClear ? "yes" : "no") + " | " +
                        v.EffectPixels.ToString(CultureInfo.InvariantCulture) + " | " +
                        v.AverageBrightness.ToString("0.0", CultureInfo.InvariantCulture) + " | " +
                        v.GpuMs.ToString("0.00", CultureInfo.InvariantCulture) + " | " +
                        (v.Passed ? "pass" : "fail") + " |");
                }
                writer.WriteLine();
                writer.WriteLine("## Live Test Overlay");
                writer.WriteLine();
                writer.WriteLine("Set `DEAD_SIGNAL_GPU_POSTFX_TEST=1` before launching the client and choose `Experimental GPU` to show a compact post-effects preview above the existing game frame.");
            }

            Console.WriteLine("GPU post-effects pass probe complete.");
            Console.WriteLine("Folder: " + outputDir);
            Console.WriteLine("Report: " + reportPath);
            for (int i = 0; i < validations.Count; i++)
            {
                GpuPostFxValidation v = validations[i];
                Console.WriteLine(Path.GetFileName(v.CapturePath) +
                    " passed=" + v.Passed.ToString(CultureInfo.InvariantCulture) +
                    " viewports=" + v.Viewports.ToString(CultureInfo.InvariantCulture) +
                    " darkness=" + v.Darkness.ToString("0.00", CultureInfo.InvariantCulture) +
                    " fog=" + v.FogBands.ToString(CultureInfo.InvariantCulture) +
                    " searchlights=" + v.Searchlights.ToString(CultureInfo.InvariantCulture) +
                    " cracks=" + v.Cracks.ToString(CultureInfo.InvariantCulture) +
                    " pixels=" + v.EffectPixels.ToString(CultureInfo.InvariantCulture) +
                    " brightness=" + v.AverageBrightness.ToString("0.0", CultureInfo.InvariantCulture) +
                    " gpuMs=" + v.GpuMs.ToString("0.00", CultureInfo.InvariantCulture));
            }
            if (!allPassed) throw new InvalidOperationException("GPU post-effects validation failed. See report: " + reportPath);
        }

        private static string SafeName(string value)
        {
            foreach (char c in Path.GetInvalidFileNameChars()) value = value.Replace(c, '_');
            return value.Replace(' ', '_');
        }
    }

    internal enum GpuPostFxProbeScenario
    {
        BunkerAtmosphere,
        ColditzMoonlightFog,
        DamageCombatFeedback,
        SplitScreenBudget,
        Overlay
    }

    internal sealed class GpuPostEffectsPassControl : Control
    {
        private IntPtr deviceContext = IntPtr.Zero;
        private IntPtr renderContext = IntPtr.Zero;
        private bool initialized;
        private bool initializationFailed;
        private DeadSignalFrameScene liveScene;

        public GpuPostEffectsPassControl()
        {
            SetStyle(ControlStyles.Opaque | ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint, true);
            BackColor = Color.Black;
            TabStop = false;
        }

        public static GpuPostEffectsPassControl CreateOverlayControl()
        {
            GpuPostEffectsPassControl control = new GpuPostEffectsPassControl();
            control.Enabled = false;
            return control;
        }

        public bool RenderOverlay(DeadSignalFrameScene scene)
        {
            liveScene = scene;
            if (IsDisposed || !IsHandleCreated || Width <= 0 || Height <= 0) return false;
            if (!EnsureOpenGl()) return false;
            if (!wglMakeCurrent(deviceContext, renderContext)) return false;
            GpuPostFxScene fxScene = GpuPostFxScene.FromFrame(scene, Width, Height, GpuPostFxProbeScenario.Overlay);
            RenderScene(fxScene);
            bool swapped = SwapBuffers(deviceContext);
            wglMakeCurrent(IntPtr.Zero, IntPtr.Zero);
            return swapped;
        }

        public GpuPostFxValidation CaptureFrame(string path, GpuPostFxProbeScenario scenario)
        {
            if (!IsHandleCreated) CreateControl();
            if (!EnsureOpenGl()) throw new InvalidOperationException("OpenGL context could not be created for GPU post-effects pass.");
            if (!wglMakeCurrent(deviceContext, renderContext)) throw new InvalidOperationException("OpenGL context could not be made current.");
            DeadSignalFrameScene frame = GpuPostFxScene.CreateProbeFrame("Dead Signal", scenario);
            GpuPostFxScene scene = GpuPostFxScene.FromFrame(frame, Width, Height, scenario);
            Stopwatch clock = Stopwatch.StartNew();
            RenderScene(scene);
            clock.Stop();
            Bitmap bitmap = ReadPixels();
            bool swapped = SwapBuffers(deviceContext);
            wglMakeCurrent(IntPtr.Zero, IntPtr.Zero);
            if (!swapped) throw new InvalidOperationException("OpenGL post-effects pass could not swap buffers.");
            bitmap.Save(path, ImageFormat.Png);
            GpuPostFxValidation validation = GpuPostFxValidation.FromScene(path, scene, bitmap, clock.Elapsed.TotalMilliseconds);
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

        private void RenderScene(GpuPostFxScene scene)
        {
            glViewport(0, 0, Math.Max(1, Width), Math.Max(1, Height));
            glDisable(GL_DEPTH_TEST);
            glEnable(GL_BLEND);
            glBlendFunc(GL_SRC_ALPHA, GL_ONE_MINUS_SRC_ALPHA);
            glMatrixMode(GL_PROJECTION);
            glLoadIdentity();
            glOrtho(0.0, Width, Height, 0.0, -1.0, 1.0);
            glMatrixMode(GL_MODELVIEW);
            glLoadIdentity();
            glClearColor(0.012f, 0.014f, 0.018f, 1.0f);
            glClear(GL_COLOR_BUFFER_BIT);

            for (int i = 0; i < scene.Viewports.Length; i++)
            {
                DrawViewport(scene, scene.Viewports[i], i);
            }

            if (scene.SplitScreen && scene.Viewports.Length > 1)
            {
                float x = scene.Width * 0.5f - 1f;
                DrawRect(x, 0, 2f, scene.Height, Color.FromArgb(220, 18, 17, 15), Color.FromArgb(220, 42, 35, 22));
            }
        }

        private void DrawViewport(GpuPostFxScene scene, GpuPostFxViewport viewport, int index)
        {
            float x = viewport.X;
            float y = viewport.Y;
            float w = viewport.W;
            float h = viewport.H;
            DrawBaseFrame(scene, viewport);
            if (scene.BunkerDarkness > 0.01) DrawBunkerDarkness(viewport, scene.BunkerDarkness, scene.FlickerPhase + index * 0.17);
            if (scene.Moonlight > 0.01) DrawMoonlight(viewport, scene.Moonlight);
            if (scene.FogBands > 0) DrawFog(viewport, scene.FogBands, scene.MapId == "colditz");
            if (scene.Searchlights > 0) DrawSearchlights(viewport, scene.Searchlights);
            if (scene.ExplosionGlow) DrawExplosionGlow(x + w * 0.68f, y + h * 0.58f, Math.Min(w, h) * 0.28f);
            if (scene.HitFlash) DrawHitFlash(viewport);
            if (scene.DamageCracks > 0) DrawDamageCracks(viewport, scene.DamageCracks);
            if (scene.RecoilShake > 0.01) DrawRecoilShakeReticle(viewport, scene.RecoilShake);
            if (scene.WaveClear) DrawWaveClear(viewport);
            DrawVignette(viewport, scene.MapId == "colditz" ? 0.24f : 0.34f);
        }

        private void DrawBaseFrame(GpuPostFxScene scene, GpuPostFxViewport v)
        {
            bool colditz = scene.MapId == "colditz";
            Color top = colditz ? Color.FromArgb(27, 39, 63) : Color.FromArgb(8, 13, 15);
            Color mid = colditz ? Color.FromArgb(42, 45, 48) : Color.FromArgb(18, 21, 20);
            Color floor = colditz ? Color.FromArgb(31, 28, 25) : Color.FromArgb(12, 13, 13);
            DrawRect(v.X, v.Y, v.W, v.H * 0.52f, top, mid);
            DrawRect(v.X, v.Y + v.H * 0.52f, v.W, v.H * 0.48f, mid, floor);
            for (int i = 0; i < 9; i++)
            {
                float sx = v.X + v.W * (0.07f + i * 0.105f);
                Color c = colditz ? Color.FromArgb(71, 69, 63) : Color.FromArgb(28, 36, 38);
                DrawRect(sx, v.Y + v.H * 0.28f, v.W * 0.055f, v.H * 0.31f, c, Color.FromArgb(12, 13, 12));
            }
            if (colditz)
            {
                DrawCircle(v.X + v.W * 0.82f, v.Y + v.H * 0.17f, Math.Min(v.W, v.H) * 0.045f, Color.FromArgb(212, 219, 236), Color.FromArgb(70, 104, 150, 205));
            }
            else
            {
                DrawRect(v.X + v.W * 0.18f, v.Y + v.H * 0.18f, v.W * 0.64f, v.H * 0.035f, Color.FromArgb(92, 72, 38), Color.FromArgb(13, 9, 5));
            }
        }

        private void DrawBunkerDarkness(GpuPostFxViewport v, double amount, double flickerPhase)
        {
            int alpha = (int)(Math.Max(0.0, Math.Min(0.9, amount)) * 115.0);
            DrawRect(v.X, v.Y, v.W, v.H, Color.FromArgb(alpha, 0, 0, 0), Color.FromArgb(Math.Min(170, alpha + 44), 0, 0, 0));
            DrawRect(v.X + v.W * 0.18f, v.Y + v.H * 0.18f, v.W * 0.64f, v.H * 0.035f, Color.FromArgb((int)(94 + 45 * flickerPhase), 255, 184, 76), Color.FromArgb(10, 255, 190, 90));
            for (int i = 0; i < 3; i++)
            {
                float px = v.X + v.W * (0.16f + i * 0.28f);
                DrawRect(px, v.Y + v.H * 0.26f, v.W * 0.035f, v.H * 0.55f, Color.FromArgb(74, 0, 0, 0), Color.FromArgb(180, 0, 0, 0));
            }
        }

        private void DrawMoonlight(GpuPostFxViewport v, double amount)
        {
            int alpha = (int)(Math.Max(0.0, Math.Min(0.85, amount)) * 255.0);
            DrawRect(v.X, v.Y, v.W, v.H, Color.FromArgb(alpha, 80, 112, 170), Color.FromArgb(Math.Max(32, alpha / 3), 8, 21, 45));
            DrawTriangle(v.X + v.W * 0.80f, v.Y + v.H * 0.14f, v.X + v.W * 0.24f, v.Y + v.H * 0.92f, v.X + v.W * 0.62f, v.Y + v.H * 0.92f, Color.FromArgb(58, 166, 202, 255));
        }

        private void DrawFog(GpuPostFxViewport v, int bands, bool blue)
        {
            for (int i = 0; i < bands; i++)
            {
                float fy = v.Y + v.H * (0.47f + i * 0.11f);
                float fh = v.H * (0.075f + i * 0.015f);
                int alpha = 42 + i * 18;
                Color a = blue ? Color.FromArgb(alpha, 128, 150, 175) : Color.FromArgb(alpha, 118, 122, 118);
                Color b = blue ? Color.FromArgb(alpha / 2, 58, 76, 96) : Color.FromArgb(alpha / 2, 45, 49, 48);
                DrawRect(v.X, fy, v.W, fh, a, b);
            }
        }

        private void DrawSearchlights(GpuPostFxViewport v, int count)
        {
            if (count >= 1) DrawTriangle(v.X + v.W * 0.08f, v.Y + v.H * 0.08f, v.X + v.W * 0.38f, v.Y + v.H * 0.98f, v.X + v.W * 0.56f, v.Y + v.H * 0.98f, Color.FromArgb(72, 235, 228, 176));
            if (count >= 2) DrawTriangle(v.X + v.W * 0.93f, v.Y + v.H * 0.10f, v.X + v.W * 0.42f, v.Y + v.H * 0.98f, v.X + v.W * 0.62f, v.Y + v.H * 0.98f, Color.FromArgb(68, 236, 229, 180));
            if (count >= 3) DrawTriangle(v.X + v.W * 0.50f, v.Y + v.H * 0.06f, v.X + v.W * 0.20f, v.Y + v.H * 0.98f, v.X + v.W * 0.38f, v.Y + v.H * 0.98f, Color.FromArgb(42, 236, 229, 180));
        }

        private void DrawHitFlash(GpuPostFxViewport v)
        {
            DrawRect(v.X, v.Y, v.W, v.H, Color.FromArgb(74, 255, 42, 28), Color.FromArgb(18, 255, 225, 160));
            float t = Math.Min(v.W, v.H) * 0.06f;
            DrawRect(v.X, v.Y, v.W, t, Color.FromArgb(128, 255, 30, 20), Color.FromArgb(0, 255, 30, 20));
            DrawRect(v.X, v.Y + v.H - t, v.W, t, Color.FromArgb(0, 255, 30, 20), Color.FromArgb(128, 255, 30, 20));
        }

        private void DrawDamageCracks(GpuPostFxViewport v, int cracks)
        {
            glLineWidth(2.0f);
            for (int i = 0; i < cracks; i++)
            {
                float startX = v.X + v.W * ((i % 2 == 0) ? 0.04f : 0.96f);
                float startY = v.Y + v.H * (0.12f + (i % 5) * 0.16f);
                float midX = v.X + v.W * (0.22f + (i % 4) * 0.17f);
                float midY = startY + v.H * (0.06f + (i % 3) * 0.035f);
                float endX = midX + v.W * (((i % 2) == 0) ? 0.08f : -0.08f);
                float endY = midY + v.H * 0.075f;
                DrawLine(startX, startY, midX, midY, Color.FromArgb(160, 218, 232, 238));
                DrawLine(midX, midY, endX, endY, Color.FromArgb(112, 168, 196, 210));
            }
            glLineWidth(1.0f);
        }

        private void DrawRecoilShakeReticle(GpuPostFxViewport v, double amount)
        {
            float cx = v.X + v.W * 0.5f + (float)(amount * v.W * 0.018);
            float cy = v.Y + v.H * 0.5f - (float)(amount * v.H * 0.034);
            Color c = Color.FromArgb(210, 250, 235, 190);
            DrawLine(cx - 20, cy, cx - 7, cy, c);
            DrawLine(cx + 7, cy, cx + 20, cy, c);
            DrawLine(cx, cy - 20, cx, cy - 7, c);
            DrawLine(cx, cy + 7, cx, cy + 20, c);
            DrawCircle(cx, cy, 5f, Color.FromArgb(110, 250, 220, 170), Color.FromArgb(0, 250, 220, 170));
        }

        private void DrawExplosionGlow(float cx, float cy, float radius)
        {
            DrawCircle(cx, cy, radius, Color.FromArgb(156, 255, 116, 30), Color.FromArgb(0, 255, 60, 8));
            DrawCircle(cx, cy, radius * 0.46f, Color.FromArgb(212, 255, 220, 108), Color.FromArgb(20, 255, 122, 12));
        }

        private void DrawWaveClear(GpuPostFxViewport v)
        {
            float cx = v.X + v.W * 0.5f;
            float cy = v.Y + v.H * 0.22f;
            DrawCircle(cx, cy, Math.Min(v.W, v.H) * 0.18f, Color.FromArgb(96, 252, 202, 88), Color.FromArgb(0, 252, 202, 88));
            DrawRect(cx - v.W * 0.22f, cy - 5f, v.W * 0.44f, 10f, Color.FromArgb(205, 252, 218, 126), Color.FromArgb(75, 185, 106, 30));
            DrawRect(cx - v.W * 0.16f, cy + 18f, v.W * 0.32f, 4f, Color.FromArgb(145, 255, 240, 180), Color.FromArgb(0, 255, 240, 180));
        }

        private void DrawVignette(GpuPostFxViewport v, float amount)
        {
            int alpha = (int)(Math.Max(0.0f, Math.Min(0.85f, amount)) * 255f);
            float side = v.W * 0.18f;
            float top = v.H * 0.18f;
            DrawRect(v.X, v.Y, side, v.H, Color.FromArgb(alpha, 0, 0, 0), Color.FromArgb(alpha / 2, 0, 0, 0));
            DrawRect(v.X + v.W - side, v.Y, side, v.H, Color.FromArgb(alpha / 2, 0, 0, 0), Color.FromArgb(alpha, 0, 0, 0));
            DrawRect(v.X, v.Y, v.W, top, Color.FromArgb(alpha, 0, 0, 0), Color.FromArgb(0, 0, 0, 0));
            DrawRect(v.X, v.Y + v.H - top, v.W, top, Color.FromArgb(0, 0, 0, 0), Color.FromArgb(alpha, 0, 0, 0));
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

        private static void DrawLine(float x0, float y0, float x1, float y1, Color color)
        {
            glBegin(GL_LINES);
            SetColor(color);
            glVertex2f(x0, y0);
            glVertex2f(x1, y1);
            glEnd();
        }

        private static void DrawCircle(float cx, float cy, float radius, Color center, Color edge)
        {
            if (radius <= 0) return;
            glBegin(GL_TRIANGLE_FAN);
            SetColor(center);
            glVertex2f(cx, cy);
            SetColor(edge);
            for (int i = 0; i <= 40; i++)
            {
                double a = i / 40.0 * Math.PI * 2.0;
                glVertex2f(cx + (float)Math.Cos(a) * radius, cy + (float)Math.Sin(a) * radius);
            }
            glEnd();
        }

        private static void SetColor(Color color)
        {
            glColor4f(color.R / 255f, color.G / 255f, color.B / 255f, color.A / 255f);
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
        private const uint GL_QUADS = 0x0007;
        private const uint GL_TRIANGLES = 0x0004;
        private const uint GL_TRIANGLE_FAN = 0x0006;
        private const uint GL_LINES = 0x0001;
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
        private static extern void glLineWidth(float width);
        [DllImport("opengl32.dll")]
        private static extern void glReadPixels(int x, int y, int width, int height, uint format, uint type, byte[] pixels);
    }

    internal sealed class GpuPostFxScene
    {
        public readonly string MapId;
        public readonly int Width;
        public readonly int Height;
        public readonly bool SplitScreen;
        public readonly GpuPostFxProbeScenario Scenario;
        public readonly GpuPostFxViewport[] Viewports;
        public readonly double BunkerDarkness;
        public readonly double FlickerPhase;
        public readonly double Moonlight;
        public readonly int FogBands;
        public readonly int Searchlights;
        public readonly int DamageCracks;
        public readonly bool HitFlash;
        public readonly double RecoilShake;
        public readonly bool ExplosionGlow;
        public readonly bool WaveClear;

        private GpuPostFxScene(string mapId, int width, int height, bool splitScreen, GpuPostFxProbeScenario scenario, GpuPostFxViewport[] viewports, double bunkerDarkness, double flickerPhase, double moonlight, int fogBands, int searchlights, int damageCracks, bool hitFlash, double recoilShake, bool explosionGlow, bool waveClear)
        {
            MapId = mapId ?? "";
            Width = Math.Max(1, width);
            Height = Math.Max(1, height);
            SplitScreen = splitScreen;
            Scenario = scenario;
            Viewports = viewports ?? new GpuPostFxViewport[0];
            BunkerDarkness = bunkerDarkness;
            FlickerPhase = flickerPhase;
            Moonlight = moonlight;
            FogBands = fogBands;
            Searchlights = searchlights;
            DamageCracks = damageCracks;
            HitFlash = hitFlash;
            RecoilShake = recoilShake;
            ExplosionGlow = explosionGlow;
            WaveClear = waveClear;
        }

        public static GpuPostFxScene FromFrame(DeadSignalFrameScene frame, int width, int height, GpuPostFxProbeScenario scenario)
        {
            if (frame == null) frame = CreateProbeFrame("Dead Signal", scenario);
            string map = string.IsNullOrWhiteSpace(frame.MapId) ? "bunker" : frame.MapId;
            bool colditz = string.Equals(map, "colditz", StringComparison.OrdinalIgnoreCase);
            bool split = frame.SplitScreen || scenario == GpuPostFxProbeScenario.SplitScreenBudget;
            double health = frame.Hud == null ? 100.0 : frame.Hud.Health;
            double recoil = MaxRecoil(frame);
            bool waveClear = frame.Hud != null && !string.IsNullOrWhiteSpace(frame.Hud.Message) && frame.Hud.Message.ToLowerInvariant().Contains("clear");
            bool hitFlash = health <= 34.0 || scenario == GpuPostFxProbeScenario.DamageCombatFeedback;
            bool explosion = scenario == GpuPostFxProbeScenario.DamageCombatFeedback ||
                (scenario == GpuPostFxProbeScenario.Overlay && frame.Sprites != null && frame.Sprites.Effects >= 4);
            int cracks = health <= 25.0 ? 12 : (health <= 55.0 ? 5 : 0);
            if (scenario == GpuPostFxProbeScenario.DamageCombatFeedback) cracks = 14;
            double darkness = colditz ? 0.0 : 0.54;
            if (scenario == GpuPostFxProbeScenario.BunkerAtmosphere) darkness = 0.57;
            double moon = colditz ? 0.42 : 0.0;
            int fog = colditz ? 5 : 2;
            int lights = colditz ? 2 : 0;
            if (scenario == GpuPostFxProbeScenario.ColditzMoonlightFog) { moon = 0.48; fog = 6; lights = 3; }
            if (scenario == GpuPostFxProbeScenario.SplitScreenBudget) { darkness = 0.46; moon = 0.0; fog = 2; lights = 0; hitFlash = true; cracks = 4; explosion = false; }
            double flicker = 0.5 + 0.5 * Math.Sin(DateTime.UtcNow.Millisecond / 1000.0 * Math.PI * 2.0);
            GpuPostFxViewport[] viewports = BuildViewports(split, width, height);
            return new GpuPostFxScene(map, width, height, split, scenario, viewports, darkness, flicker, moon, fog, lights, cracks, hitFlash, recoil, explosion, waveClear || scenario == GpuPostFxProbeScenario.DamageCombatFeedback);
        }

        public static DeadSignalFrameScene CreateProbeFrame(string buildName, GpuPostFxProbeScenario scenario)
        {
            NativeContent content = NativeContent.Load(scenario == GpuPostFxProbeScenario.ColditzMoonlightFog ? "colditz" : "bunker");
            if (scenario == GpuPostFxProbeScenario.DamageCombatFeedback) content = NativeContent.Load("bunker");
            if (scenario == GpuPostFxProbeScenario.SplitScreenBudget) content = NativeContent.Load("bunker");
            bool split = scenario == GpuPostFxProbeScenario.SplitScreenBudget;
            FrameSceneViewport full = new FrameSceneViewport(0, 0, 1280, 720);
            FrameSceneViewport left = new FrameSceneViewport(0, 0, 640, 720);
            FrameSceneViewport right = new FrameSceneViewport(640, 0, 640, 720);
            FrameSceneCamera[] cameras = split
                ? new FrameSceneCamera[]
                {
                    new FrameSceneCamera("player1", content.PlayerStartX, content.PlayerStartY, 0.0, content.PlayerStartAngle, 0.0, 0.0, 1.0472, false, "standing", left),
                    new FrameSceneCamera("player2", content.PlayerStartX + 1.5, content.PlayerStartY + 1.0, 0.0, content.PlayerStartAngle + 0.35, 0.0, 0.0, 1.0472, false, "standing", right)
                }
                : new FrameSceneCamera[] { new FrameSceneCamera("player1", content.PlayerStartX, content.PlayerStartY, 0.0, content.PlayerStartAngle, 0.0, 0.0, 1.0472, false, "standing", full) };
            double hp = scenario == GpuPostFxProbeScenario.DamageCombatFeedback ? 18.0 : 82.0;
            string message = scenario == GpuPostFxProbeScenario.DamageCombatFeedback ? "Wave clear" : content.WaveLabel + " 3";
            return new DeadSignalFrameScene(
                buildName,
                DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture),
                content.MapId,
                "horde",
                true,
                false,
                false,
                split,
                cameras,
                new FrameSceneMap(content.MapId, content.MapW, content.MapH, content.Rooms.Count, content.Doors.Count, content.WallWindows.Count, content.WallBuys.Count, content.Spawns.Count, content.Tex.Count, content.StartRoomId, content.StartRoomName),
                new FrameSceneWorld(content.Doors.Count, 0, content.Props.Count, CountDestructibleProps(content), content.Traps.Count, content.SpawnHoles.Count, content.WallWindows.Count, content.MapId == "colditz" ? 18 : 0, content.MysteryBox != null ? 1 : 0, Math.Max(0, content.MapW * content.MapH), false),
                new FrameSceneSprites(content.MapId == "colditz" ? 0 : 18, 0, split ? 3 : 0, 0, 6, 4, 2, 8, 5),
                BuildWeapons(content, scenario == GpuPostFxProbeScenario.DamageCombatFeedback ? 0.82 : 0.12),
                new FrameSceneHud(3, 2800, 1200, 18, hp, 18.0, 8, message, ""),
                new FrameSceneOverlays(false, false, false, false, false, false, false, false, true, "none"),
                new FrameSceneMenu(false, "", 0, "", "", 0));
        }

        private static GpuPostFxViewport[] BuildViewports(bool split, int width, int height)
        {
            if (!split) return new GpuPostFxViewport[] { new GpuPostFxViewport(0, 0, width, height) };
            int half = Math.Max(1, width / 2);
            return new GpuPostFxViewport[] { new GpuPostFxViewport(0, 0, half, height), new GpuPostFxViewport(half, 0, width - half, height) };
        }

        private static FrameSceneWeapon[] BuildWeapons(NativeContent content, double recoil)
        {
            int count = Math.Min(2, content.Weapons.Count);
            if (count <= 0) return new FrameSceneWeapon[0];
            FrameSceneWeapon[] weapons = new FrameSceneWeapon[count];
            for (int i = 0; i < count; i++)
            {
                WeaponDef def = content.Weapons[i];
                weapons[i] = new FrameSceneWeapon(i, def.Id, def.Name, def.Role, true, Math.Max(1, def.MagSize / 2), Math.Max(0, def.Reserve), Math.Max(1, def.MagSize), 0, 0.0, 0.0, i == 0 ? recoil : 0.0);
            }
            return weapons;
        }

        private static double MaxRecoil(DeadSignalFrameScene frame)
        {
            double max = 0.0;
            if (frame == null || frame.Weapons == null) return max;
            for (int i = 0; i < frame.Weapons.Length; i++)
            {
                if (frame.Weapons[i] != null && frame.Weapons[i].Recoil > max) max = frame.Weapons[i].Recoil;
            }
            return max;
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

    internal sealed class GpuPostFxViewport
    {
        public readonly float X;
        public readonly float Y;
        public readonly float W;
        public readonly float H;

        public GpuPostFxViewport(float x, float y, float w, float h)
        {
            X = x;
            Y = y;
            W = Math.Max(1f, w);
            H = Math.Max(1f, h);
        }
    }

    internal sealed class GpuPostFxValidation
    {
        public string CapturePath;
        public string Scenario;
        public int Viewports;
        public double Darkness;
        public int FogBands;
        public int Searchlights;
        public int Cracks;
        public bool HitFlash;
        public bool ExplosionGlow;
        public bool WaveClear;
        public int EffectPixels;
        public double AverageBrightness;
        public double GpuMs;
        public bool Passed;

        public static GpuPostFxValidation FromScene(string path, GpuPostFxScene scene, Bitmap bitmap, double gpuMs)
        {
            int pixels;
            double brightness;
            AnalyzeBitmap(bitmap, out pixels, out brightness);
            GpuPostFxValidation validation = new GpuPostFxValidation();
            validation.CapturePath = path;
            validation.Scenario = scene == null ? "" : scene.Scenario.ToString();
            validation.Viewports = scene == null || scene.Viewports == null ? 0 : scene.Viewports.Length;
            validation.Darkness = scene == null ? 0.0 : scene.BunkerDarkness;
            validation.FogBands = scene == null ? 0 : scene.FogBands;
            validation.Searchlights = scene == null ? 0 : scene.Searchlights;
            validation.Cracks = scene == null ? 0 : scene.DamageCracks;
            validation.HitFlash = scene != null && scene.HitFlash;
            validation.ExplosionGlow = scene != null && scene.ExplosionGlow;
            validation.WaveClear = scene != null && scene.WaveClear;
            validation.EffectPixels = pixels;
            validation.AverageBrightness = brightness;
            validation.GpuMs = gpuMs;
            bool scenarioOk = true;
            if (scene != null && scene.Scenario == GpuPostFxProbeScenario.BunkerAtmosphere) scenarioOk = scene.BunkerDarkness >= 0.55 && scene.FogBands >= 1 && brightness >= 8.0 && brightness < 82.0;
            if (scene != null && scene.Scenario == GpuPostFxProbeScenario.ColditzMoonlightFog) scenarioOk = scene.Moonlight >= 0.35 && scene.FogBands >= 5 && scene.Searchlights >= 2 && brightness > 38.0;
            if (scene != null && scene.Scenario == GpuPostFxProbeScenario.DamageCombatFeedback) scenarioOk = scene.DamageCracks >= 10 && scene.HitFlash && scene.ExplosionGlow && scene.WaveClear;
            if (scene != null && scene.Scenario == GpuPostFxProbeScenario.SplitScreenBudget) scenarioOk = validation.Viewports == 2 && scene.HitFlash && scene.DamageCracks >= 4;
            validation.Passed = scene != null &&
                validation.Viewports >= 1 &&
                validation.EffectPixels > 4600 &&
                validation.AverageBrightness > 8.0 &&
                validation.GpuMs < 20.0 &&
                scenarioOk;
            return validation;
        }

        private static void AnalyzeBitmap(Bitmap bitmap, out int effectPixels, out double averageBrightness)
        {
            effectPixels = 0;
            averageBrightness = 0.0;
            if (bitmap == null) return;
            int step = Math.Max(1, bitmap.Width / 320);
            long brightness = 0;
            int samples = 0;
            for (int y = 0; y < bitmap.Height; y += step)
            {
                for (int x = 0; x < bitmap.Width; x += step)
                {
                    Color c = bitmap.GetPixel(x, y);
                    int b = (c.R + c.G + c.B) / 3;
                    brightness += b;
                    samples++;
                    bool warm = c.R > c.G + 30 && c.R > c.B + 35;
                    bool cool = c.B > c.R + 18 && c.G > c.R + 4;
                    bool fog = Math.Abs(c.R - c.G) < 34 && Math.Abs(c.G - c.B) < 44 && b > 62;
                    bool darkEdge = b < 22;
                    if (warm || cool || fog || darkEdge) effectPixels++;
                }
            }
            averageBrightness = samples <= 0 ? 0.0 : brightness / (double)samples;
        }
    }
}
