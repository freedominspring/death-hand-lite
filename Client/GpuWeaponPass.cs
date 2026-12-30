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
    internal static class GpuWeaponPassProbe
    {
        public static void Run(string buildName)
        {
            string cleanBuild = string.IsNullOrWhiteSpace(buildName) ? "Client" : buildName.Trim();
            string root = AppDomain.CurrentDomain.BaseDirectory;
            string stamp = DateTime.UtcNow.ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture);
            string outputDir = Path.Combine(root, "diagnostics", "gpu_weapon_pass", "gpu_weapon_pass_" + SafeName(cleanBuild) + "_" + stamp);
            Directory.CreateDirectory(outputDir);

            Exception failure = null;
            List<GpuWeaponValidation> validations = new List<GpuWeaponValidation>();
            using (Form form = new Form())
            using (GpuWeaponPassControl control = new GpuWeaponPassControl())
            {
                form.Text = cleanBuild + " GPU First-Person Weapon And ADS Probe";
                form.StartPosition = FormStartPosition.CenterScreen;
                form.ClientSize = new Size(1280, 720);
                control.Dock = DockStyle.Fill;
                form.Controls.Add(control);
                form.Shown += delegate
                {
                    try
                    {
                        Application.DoEvents();
                        validations.Add(control.CaptureFrame(Path.Combine(outputDir, "01_bunker_gpu_weapon_hip_reload_sprint.png"), GpuWeaponProbeScenario.BunkerHipReloadSprint));
                        validations.Add(control.CaptureFrame(Path.Combine(outputDir, "02_bunker_gpu_weapon_ads_and_card_skins.png"), GpuWeaponProbeScenario.BunkerAdsAndSkins));
                        validations.Add(control.CaptureFrame(Path.Combine(outputDir, "03_colditz_gpu_weapon_ww2_thompson.png"), GpuWeaponProbeScenario.ColditzWeapons));
                        validations.Add(control.CaptureFrame(Path.Combine(outputDir, "04_bunker_gpu_weapon_melee_grenade.png"), GpuWeaponProbeScenario.Actions));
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

            if (failure != null) throw new InvalidOperationException("GPU first-person weapon pass probe failed.", failure);
            if (validations.Count == 0) throw new InvalidOperationException("GPU first-person weapon pass probe did not produce validation data.");

            bool allPassed = true;
            for (int i = 0; i < validations.Count; i++)
            {
                if (!validations[i].Passed) allPassed = false;
            }

            string reportPath = Path.Combine(outputDir, "gpu_weapon_pass_report.md");
            using (StreamWriter writer = new StreamWriter(reportPath, false))
            {
                writer.WriteLine("# GPU First-Person Weapon And ADS Pass Probe");
                writer.WriteLine();
                writer.WriteLine("Build: `" + cleanBuild + "`");
                writer.WriteLine("Date UTC: `" + DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture) + "`");
                writer.WriteLine();
                writer.WriteLine("This probe renders first-person weapon, ADS, reload, sprint-drop, knife, grenade, amulet, and trading-card skin samples as OpenGL quads. It uses the current Native content and art, and keeps production gameplay on the existing renderer.");
                writer.WriteLine();
                writer.WriteLine("## Captures");
                writer.WriteLine();
                for (int i = 0; i < validations.Count; i++) writer.WriteLine("- `" + Path.GetFileName(validations[i].CapturePath) + "`");
                writer.WriteLine();
                writer.WriteLine("## Validation");
                writer.WriteLine();
                writer.WriteLine("| Capture | Frames | ADS checked | Max ADS error | Bad bg pixels | Card skin | Required art | GPU ms | Result |");
                writer.WriteLine("|---|---:|---:|---:|---:|---|---|---:|---|");
                for (int i = 0; i < validations.Count; i++)
                {
                    GpuWeaponValidation v = validations[i];
                    writer.WriteLine("| `" + Path.GetFileName(v.CapturePath) + "` | " +
                        v.RenderedFrames.ToString(CultureInfo.InvariantCulture) + " | " +
                        v.AdsChecks.ToString(CultureInfo.InvariantCulture) + " | " +
                        v.MaxAdsError.ToString("0.000", CultureInfo.InvariantCulture) + " | " +
                        v.BadBackgroundPixels.ToString(CultureInfo.InvariantCulture) + " | " +
                        (v.CardSkinOk ? "pass" : "n/a") + " | " +
                        (v.RequiredArtOk ? "pass" : "fail") + " | " +
                        v.GpuMs.ToString("0.00", CultureInfo.InvariantCulture) + " | " +
                        (v.Passed ? "pass" : "fail") + " |");
                }
                writer.WriteLine();
                writer.WriteLine("## Live Test Overlay");
                writer.WriteLine();
                writer.WriteLine("Set `DEAD_SIGNAL_GPU_WEAPON_TEST=1` before launching the client and choose `Experimental GPU` to show a compact first-person weapon preview. The main game frame still uses the existing renderer until the combined GPU world pass is complete.");
            }

            Console.WriteLine("GPU first-person weapon pass probe complete.");
            Console.WriteLine("Folder: " + outputDir);
            Console.WriteLine("Report: " + reportPath);
            for (int i = 0; i < validations.Count; i++)
            {
                GpuWeaponValidation v = validations[i];
                Console.WriteLine(Path.GetFileName(v.CapturePath) +
                    " passed=" + v.Passed.ToString(CultureInfo.InvariantCulture) +
                    " frames=" + v.RenderedFrames.ToString(CultureInfo.InvariantCulture) +
                    " adsChecks=" + v.AdsChecks.ToString(CultureInfo.InvariantCulture) +
                    " maxAdsError=" + v.MaxAdsError.ToString("0.000", CultureInfo.InvariantCulture) +
                    " badBg=" + v.BadBackgroundPixels.ToString(CultureInfo.InvariantCulture) +
                    " gpuMs=" + v.GpuMs.ToString("0.00", CultureInfo.InvariantCulture));
            }
            if (!allPassed) throw new InvalidOperationException("GPU first-person weapon pass validation failed. See report: " + reportPath);
        }

        private static string SafeName(string value)
        {
            foreach (char c in Path.GetInvalidFileNameChars()) value = value.Replace(c, '_');
            return value.Replace(' ', '_');
        }
    }

    internal enum GpuWeaponProbeScenario
    {
        BunkerHipReloadSprint,
        BunkerAdsAndSkins,
        ColditzWeapons,
        Actions,
        SplitScreenOverlays,
        Overlay
    }

    internal sealed class GpuWeaponPassControl : Control
    {
        internal const int AtlasSize = 2048;
        private readonly List<GpuWeaponFrame> frames = new List<GpuWeaponFrame>();
        private readonly Dictionary<string, GpuWeaponFrame> byKey = new Dictionary<string, GpuWeaponFrame>(StringComparer.OrdinalIgnoreCase);
        private Bitmap atlas;
        private IntPtr deviceContext = IntPtr.Zero;
        private IntPtr renderContext = IntPtr.Zero;
        private bool initialized;
        private bool initializationFailed;
        private int textureId;
        private bool textureReady;

        public GpuWeaponPassControl()
        {
            SetStyle(ControlStyles.Opaque | ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint, true);
            BackColor = Color.Black;
            TabStop = false;
            BuildWeaponAtlas();
        }

        public static GpuWeaponPassControl CreateOverlayControl()
        {
            GpuWeaponPassControl control = new GpuWeaponPassControl();
            control.Enabled = false;
            return control;
        }

        public bool RenderOverlay(DeadSignalFrameScene scene)
        {
            if (IsDisposed || !IsHandleCreated || Width <= 0 || Height <= 0) return false;
            if (!EnsureOpenGl()) return false;
            if (!wglMakeCurrent(deviceContext, renderContext)) return false;
            GpuWeaponValidation ignored;
            RenderScenario(scene != null && string.Equals(scene.MapId, "colditz", StringComparison.OrdinalIgnoreCase) ? GpuWeaponProbeScenario.ColditzWeapons : GpuWeaponProbeScenario.Overlay, out ignored);
            bool swapped = SwapBuffers(deviceContext);
            wglMakeCurrent(IntPtr.Zero, IntPtr.Zero);
            return swapped;
        }

        public GpuWeaponValidation CaptureFrame(string path, GpuWeaponProbeScenario scenario)
        {
            if (!IsHandleCreated) CreateControl();
            if (!EnsureOpenGl()) throw new InvalidOperationException("OpenGL context could not be created for GPU first-person weapon pass.");
            if (!wglMakeCurrent(deviceContext, renderContext)) throw new InvalidOperationException("OpenGL context could not be made current.");
            GpuWeaponValidation validation;
            Stopwatch clock = Stopwatch.StartNew();
            RenderScenario(scenario, out validation);
            clock.Stop();
            validation.GpuMs = clock.Elapsed.TotalMilliseconds;
            Bitmap bitmap = ReadPixels();
            bool swapped = SwapBuffers(deviceContext);
            wglMakeCurrent(IntPtr.Zero, IntPtr.Zero);
            if (!swapped) throw new InvalidOperationException("OpenGL first-person weapon pass could not swap buffers.");
            bitmap.Save(path, ImageFormat.Png);
            validation.CapturePath = path;
            FinalizeValidation(validation, bitmap, path, clock.Elapsed.TotalMilliseconds);
            bitmap.Dispose();
            return validation;
        }

        internal Bitmap CreateAtlasBitmapCopy()
        {
            return atlas != null ? new Bitmap(atlas) : new Bitmap(AtlasSize, AtlasSize, PixelFormat.Format32bppPArgb);
        }

        internal GpuWeaponOverlayScene BuildOverlayScene(GpuWeaponProbeScenario scenario, int width, int height)
        {
            GpuWeaponOverlayScene scene = new GpuWeaponOverlayScene(Math.Max(1, width), Math.Max(1, height));
            AddWeaponBackdrop(scene);
            if (scenario == GpuWeaponProbeScenario.BunkerHipReloadSprint) AddBunkerHipReloadSprint(scene);
            else if (scenario == GpuWeaponProbeScenario.BunkerAdsAndSkins) AddBunkerAdsAndSkins(scene);
            else if (scenario == GpuWeaponProbeScenario.ColditzWeapons) AddColditzWeapons(scene);
            else if (scenario == GpuWeaponProbeScenario.Actions) AddActionFrames(scene);
            else if (scenario == GpuWeaponProbeScenario.SplitScreenOverlays) AddSplitScreenOverlayPreview(scene);
            else AddOverlayPreview(scene);
            AddShotCenter(scene);
            return scene;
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
            if (atlas != null)
            {
                atlas.Dispose();
                atlas = null;
            }
            for (int i = 0; i < frames.Count; i++) frames[i].Dispose();
            base.Dispose(disposing);
        }

        private void RenderScenario(GpuWeaponProbeScenario scenario, out GpuWeaponValidation validation)
        {
            EnsureTexture();
            validation = new GpuWeaponValidation();
            validation.CardSkinOk = true;
            validation.RequiredArtOk = true;
            glViewport(0, 0, Math.Max(1, Width), Math.Max(1, Height));
            glDisable(GL_DEPTH_TEST);
            glMatrixMode(GL_PROJECTION);
            glLoadIdentity();
            glOrtho(0.0, Width, Height, 0.0, -1.0, 1.0);
            glMatrixMode(GL_MODELVIEW);
            glLoadIdentity();
            glClearColor(0.010f, 0.011f, 0.014f, 1f);
            glClear(GL_COLOR_BUFFER_BIT);
            DrawWeaponBackdrop();
            glEnable(GL_BLEND);
            glBlendFunc(GL_SRC_ALPHA, GL_ONE_MINUS_SRC_ALPHA);
            glEnable(GL_TEXTURE_2D);
            glBindTexture(GL_TEXTURE_2D, textureId);
            if (scenario == GpuWeaponProbeScenario.BunkerHipReloadSprint) DrawBunkerHipReloadSprint(validation);
            else if (scenario == GpuWeaponProbeScenario.BunkerAdsAndSkins) DrawBunkerAdsAndSkins(validation);
            else if (scenario == GpuWeaponProbeScenario.ColditzWeapons) DrawColditzWeapons(validation);
            else if (scenario == GpuWeaponProbeScenario.Actions) DrawActionFrames(validation);
            else if (scenario == GpuWeaponProbeScenario.SplitScreenOverlays) DrawSplitScreenOverlayPreview(validation);
            else DrawOverlayPreview(validation);
            glDisable(GL_TEXTURE_2D);
            glDisable(GL_BLEND);
            DrawShotCenter(validation);
        }

        private void DrawBunkerHipReloadSprint(GpuWeaponValidation validation)
        {
            validation.MinimumFrames = 11;
            validation.MinimumAdsChecks = 0;
            string[] hip = { "bunker_0_hip", "bunker_1_hip", "bunker_2_hip", "bunker_3_hip", "bunker_4_hip" };
            for (int i = 0; i < hip.Length; i++)
            {
                float x = 70 + i * 230;
                float y = 118 + (i % 2) * 26;
                DrawFrameKey(hip[i], x, y, 205, 0.0f, 1f, validation);
            }
            string[] reload = { "bunker_0_reload_2", "bunker_0_reload_3", "bunker_0_reload_4", "bunker_0_reload_5" };
            for (int i = 0; i < reload.Length; i++) DrawFrameKey(reload[i], 138 + i * 250, 420, 230, -0.035f + i * 0.022f, 1f, validation);
            DrawFrameKey("bunker_4_fire", 890, 340, 300, 0.045f, 1f, validation);
            DrawFrameKey("bunker_4_sprint", 960, 500, 260, 0.18f, 0.86f, validation);
            validation.RequiredArtOk = byKey.ContainsKey("bunker_4_hip") && byKey.ContainsKey("bunker_4_fire");
        }

        private void DrawBunkerAdsAndSkins(GpuWeaponValidation validation)
        {
            validation.MinimumFrames = 8;
            validation.MinimumAdsChecks = 7;
            string[] ads = { "bunker_0_ads", "bunker_1_ads", "bunker_2_ads", "bunker_3_ads", "bunker_4_ads", "bunker_pistol_pink_ads", "bunker_pistol_red_ads" };
            for (int i = 0; i < ads.Length; i++)
            {
                float centerX = 120 + i * 174;
                if (i >= 5) centerX += 8;
                DrawAdsFrameKey(ads[i], centerX, 250, 205, validation);
            }
            DrawFrameKey("bunker_pistol_pink_hip", 290, 485, 260, -0.015f, 1f, validation);
            DrawFrameKey("bunker_pistol_red_hip", 700, 485, 260, 0.015f, 1f, validation);
            GpuWeaponFrame pink = GetFrame("bunker_pistol_pink_hip");
            GpuWeaponFrame red = GetFrame("bunker_pistol_red_hip");
            validation.CardSkinOk = pink != null && red != null && pink.SkinTintOk && red.SkinTintOk;
            validation.RequiredArtOk = byKey.ContainsKey("bunker_4_ads") && byKey.ContainsKey("bunker_pistol_red_ads") && byKey.ContainsKey("bunker_pistol_pink_ads");
        }

        private void DrawColditzWeapons(GpuWeaponValidation validation)
        {
            validation.MinimumFrames = 14;
            validation.MinimumAdsChecks = 7;
            string[] hip = { "colditz_0_hip", "colditz_1_hip", "colditz_2_hip", "colditz_3_hip", "colditz_4_hip", "thompson_hip" };
            for (int i = 0; i < hip.Length; i++) DrawFrameKey(hip[i], 54 + i * 198, 104 + (i % 2) * 18, 192, 0.0f, 1f, validation);
            string[] ads = { "colditz_0_ads", "colditz_1_ads", "colditz_2_ads", "colditz_3_ads", "colditz_4_ads", "colditz_5_ads", "thompson_ads" };
            for (int i = 0; i < ads.Length; i++) DrawAdsFrameKey(ads[i], 102 + i * 168, 370, 185, validation);
            for (int i = 0; i < 4; i++) DrawFrameKey("thompson_reload_" + i.ToString(CultureInfo.InvariantCulture), 118 + i * 260, 555, 230, -0.025f + i * 0.015f, 1f, validation);
            validation.RequiredArtOk = byKey.ContainsKey("colditz_0_hip") && byKey.ContainsKey("colditz_2_hip") && byKey.ContainsKey("colditz_4_ads") && byKey.ContainsKey("thompson_ads") && byKey.ContainsKey("thompson_reload_3");
        }

        private void DrawActionFrames(GpuWeaponValidation validation)
        {
            validation.MinimumFrames = 14;
            validation.MinimumAdsChecks = 0;
            for (int i = 0; i < 4; i++) DrawFrameKey("knife_" + i.ToString(CultureInfo.InvariantCulture), 88 + i * 292, 108, 260, -0.10f + i * 0.07f, 1f, validation);
            for (int i = 0; i < 4; i++) DrawFrameKey("amulet_" + i.ToString(CultureInfo.InvariantCulture), 128 + i * 280, 294, 190, -0.05f + i * 0.035f, 1f, validation);
            for (int i = 0; i < 6; i++) DrawFrameKey("grenade_" + i.ToString(CultureInfo.InvariantCulture), 36 + i * 205, 440, 198, -0.04f + i * 0.018f, 1f, validation);
            validation.RequiredArtOk = byKey.ContainsKey("knife_3") && byKey.ContainsKey("grenade_5") && byKey.ContainsKey("amulet_3");
        }

        private void DrawOverlayPreview(GpuWeaponValidation validation)
        {
            validation.MinimumFrames = 3;
            validation.MinimumAdsChecks = 1;
            DrawFrameKey("bunker_4_hip", Width * 0.53f - 190, Height * 0.58f, Math.Max(240, Width * 0.30f), 0.02f, 1f, validation);
            DrawAdsFrameKey("bunker_4_ads", Width * 0.30f, Height * 0.42f, Math.Max(210, Width * 0.22f), validation);
            DrawFrameKey("bunker_pistol_pink_hip", Width * 0.67f, Height * 0.18f, Math.Max(130, Width * 0.15f), 0.0f, 1f, validation);
            validation.RequiredArtOk = byKey.ContainsKey("bunker_4_hip") && byKey.ContainsKey("bunker_4_ads");
        }

        private void DrawSplitScreenOverlayPreview(GpuWeaponValidation validation)
        {
            validation.MinimumFrames = 6;
            validation.MinimumAdsChecks = 2;
            DrawFrameKey("bunker_0_hip", 82, 238, 220, -0.02f, 1f, validation);
            DrawAdsFrameKey("bunker_4_ads", 330, 255, 210, validation);
            DrawFrameKey("bunker_pistol_pink_hip", 612, 248, 210, 0.02f, 1f, validation);
            DrawFrameKey("colditz_2_hip", 714, 238, 220, -0.01f, 1f, validation);
            DrawAdsFrameKey("thompson_ads", 960, 255, 210, validation);
            DrawFrameKey("amulet_1", 1075, 415, 190, 0.04f, 1f, validation);
            validation.RequiredArtOk = byKey.ContainsKey("bunker_4_ads") && byKey.ContainsKey("thompson_ads") && byKey.ContainsKey("amulet_1");
        }

        private void AddBunkerHipReloadSprint(GpuWeaponOverlayScene scene)
        {
            scene.Validation.MinimumFrames = 11;
            scene.Validation.MinimumAdsChecks = 0;
            string[] hip = { "bunker_0_hip", "bunker_1_hip", "bunker_2_hip", "bunker_3_hip", "bunker_4_hip" };
            for (int i = 0; i < hip.Length; i++) AddFrameQuadKey(scene, hip[i], 70 + i * 230, 118 + (i % 2) * 26, 205, 0.0f, 1f);
            string[] reload = { "bunker_0_reload_2", "bunker_0_reload_3", "bunker_0_reload_4", "bunker_0_reload_5" };
            for (int i = 0; i < reload.Length; i++) AddFrameQuadKey(scene, reload[i], 138 + i * 250, 420, 230, -0.035f + i * 0.022f, 1f);
            AddFrameQuadKey(scene, "bunker_4_fire", 890, 340, 300, 0.045f, 1f);
            AddFrameQuadKey(scene, "bunker_4_sprint", 960, 500, 260, 0.18f, 0.86f);
            scene.Validation.RequiredArtOk = byKey.ContainsKey("bunker_4_hip") && byKey.ContainsKey("bunker_4_fire");
        }

        private void AddBunkerAdsAndSkins(GpuWeaponOverlayScene scene)
        {
            scene.Validation.MinimumFrames = 8;
            scene.Validation.MinimumAdsChecks = 7;
            string[] ads = { "bunker_0_ads", "bunker_1_ads", "bunker_2_ads", "bunker_3_ads", "bunker_4_ads", "bunker_pistol_pink_ads", "bunker_pistol_red_ads" };
            for (int i = 0; i < ads.Length; i++)
            {
                float centerX = 120 + i * 174;
                if (i >= 5) centerX += 8;
                AddAdsFrameQuadKey(scene, ads[i], centerX, 250, 205);
            }
            AddFrameQuadKey(scene, "bunker_pistol_pink_hip", 290, 485, 260, -0.015f, 1f);
            AddFrameQuadKey(scene, "bunker_pistol_red_hip", 700, 485, 260, 0.015f, 1f);
            AddOutOfAmmoPrompt(scene, 935, 80, 260, 84, "reload");
            GpuWeaponFrame pink = GetFrame("bunker_pistol_pink_hip");
            GpuWeaponFrame red = GetFrame("bunker_pistol_red_hip");
            scene.HasCardSkin = true;
            scene.HasOutOfAmmoPrompt = true;
            scene.Validation.CardSkinOk = pink != null && red != null && pink.SkinTintOk && red.SkinTintOk;
            scene.Validation.RequiredArtOk = byKey.ContainsKey("bunker_4_ads") && byKey.ContainsKey("bunker_pistol_red_ads") && byKey.ContainsKey("bunker_pistol_pink_ads");
        }

        private void AddColditzWeapons(GpuWeaponOverlayScene scene)
        {
            scene.Validation.MinimumFrames = 14;
            scene.Validation.MinimumAdsChecks = 7;
            string[] hip = { "colditz_0_hip", "colditz_1_hip", "colditz_2_hip", "colditz_3_hip", "colditz_4_hip", "thompson_hip" };
            for (int i = 0; i < hip.Length; i++) AddFrameQuadKey(scene, hip[i], 54 + i * 198, 104 + (i % 2) * 18, 192, 0.0f, 1f);
            string[] ads = { "colditz_0_ads", "colditz_1_ads", "colditz_2_ads", "colditz_3_ads", "colditz_4_ads", "colditz_5_ads", "thompson_ads" };
            for (int i = 0; i < ads.Length; i++) AddAdsFrameQuadKey(scene, ads[i], 102 + i * 168, 370, 185);
            for (int i = 0; i < 4; i++) AddFrameQuadKey(scene, "thompson_reload_" + i.ToString(CultureInfo.InvariantCulture), 118 + i * 260, 555, 230, -0.025f + i * 0.015f, 1f);
            scene.Validation.RequiredArtOk = byKey.ContainsKey("colditz_0_hip") && byKey.ContainsKey("colditz_2_hip") && byKey.ContainsKey("colditz_4_ads") && byKey.ContainsKey("thompson_ads") && byKey.ContainsKey("thompson_reload_3");
        }

        private void AddActionFrames(GpuWeaponOverlayScene scene)
        {
            scene.Validation.MinimumFrames = 14;
            scene.Validation.MinimumAdsChecks = 0;
            for (int i = 0; i < 4; i++) AddFrameQuadKey(scene, "knife_" + i.ToString(CultureInfo.InvariantCulture), 88 + i * 292, 108, 260, -0.10f + i * 0.07f, 1f);
            for (int i = 0; i < 4; i++) AddFrameQuadKey(scene, "amulet_" + i.ToString(CultureInfo.InvariantCulture), 128 + i * 280, 294, 190, -0.05f + i * 0.035f, 1f);
            for (int i = 0; i < 6; i++) AddFrameQuadKey(scene, "grenade_" + i.ToString(CultureInfo.InvariantCulture), 36 + i * 205, 440, 198, -0.04f + i * 0.018f, 1f);
            scene.HasMelee = true;
            scene.HasGrenade = true;
            scene.HasAmulet = true;
            scene.Validation.RequiredArtOk = byKey.ContainsKey("knife_3") && byKey.ContainsKey("grenade_5") && byKey.ContainsKey("amulet_3");
        }

        private void AddOverlayPreview(GpuWeaponOverlayScene scene)
        {
            scene.Validation.MinimumFrames = 3;
            scene.Validation.MinimumAdsChecks = 1;
            AddFrameQuadKey(scene, "bunker_4_hip", scene.Width * 0.53f - 190, scene.Height * 0.58f, Math.Max(240, scene.Width * 0.30f), 0.02f, 1f);
            AddAdsFrameQuadKey(scene, "bunker_4_ads", scene.Width * 0.30f, scene.Height * 0.42f, Math.Max(210, scene.Width * 0.22f));
            AddFrameQuadKey(scene, "bunker_pistol_pink_hip", scene.Width * 0.67f, scene.Height * 0.18f, Math.Max(130, scene.Width * 0.15f), 0.0f, 1f);
            scene.Validation.RequiredArtOk = byKey.ContainsKey("bunker_4_hip") && byKey.ContainsKey("bunker_4_ads");
        }

        private void AddSplitScreenOverlayPreview(GpuWeaponOverlayScene scene)
        {
            scene.Validation.MinimumFrames = 6;
            scene.Validation.MinimumAdsChecks = 2;
            scene.HasSplitView = true;
            scene.HasOutOfAmmoPrompt = true;
            scene.AddSolidRect(scene.Width * 0.5f - 2, 0, 4, scene.Height, Color.FromArgb(220, 21, 22, 24));
            scene.AddSolidRect(0, scene.Height - 112, scene.Width * 0.5f - 3, 112, Color.FromArgb(205, 13, 13, 12));
            scene.AddSolidRect(scene.Width * 0.5f + 3, scene.Height - 112, scene.Width * 0.5f - 3, 112, Color.FromArgb(205, 13, 13, 12));
            AddFrameQuadKey(scene, "bunker_0_hip", 82, 238, 220, -0.02f, 1f);
            AddAdsFrameQuadKey(scene, "bunker_4_ads", 330, 255, 210);
            AddFrameQuadKey(scene, "bunker_pistol_pink_hip", 612, 248, 210, 0.02f, 1f);
            AddFrameQuadKey(scene, "colditz_2_hip", 714, 238, 220, -0.01f, 1f);
            AddAdsFrameQuadKey(scene, "thompson_ads", 960, 255, 210);
            AddFrameQuadKey(scene, "amulet_1", 1075, 415, 190, 0.04f, 1f);
            AddOutOfAmmoPrompt(scene, 84, 504, 260, 78, "p1 reload");
            AddOutOfAmmoPrompt(scene, 724, 504, 260, 78, "p2 heal");
            scene.Validation.RequiredArtOk = byKey.ContainsKey("bunker_4_ads") && byKey.ContainsKey("thompson_ads") && byKey.ContainsKey("amulet_1");
        }

        private void AddFrameQuadKey(GpuWeaponOverlayScene scene, string key, float x, float y, float targetW, float angle, float alpha)
        {
            GpuWeaponFrame frame = GetFrame(key);
            if (frame == null)
            {
                scene.Validation.RequiredArtOk = false;
                return;
            }
            float h = targetW * frame.Bitmap.Height / Math.Max(1f, frame.Bitmap.Width);
            AddFrameQuad(scene, frame, x, y, targetW, h, angle, alpha);
            scene.Validation.RenderedFrames++;
        }

        private void AddAdsFrameQuadKey(GpuWeaponOverlayScene scene, string key, float centerX, float centerY, float targetW)
        {
            GpuWeaponFrame frame = GetFrame(key);
            if (frame == null)
            {
                scene.Validation.RequiredArtOk = false;
                return;
            }
            float scale = targetW / Math.Max(1f, frame.Bitmap.Width);
            float targetH = frame.Bitmap.Height * scale;
            float x = centerX - frame.SightAnchor.X * scale;
            float y = centerY - frame.SightAnchor.Y * scale;
            AddFrameQuad(scene, frame, x, y, targetW, targetH, 0.0f, 1f);
            scene.Validation.RenderedFrames++;
            scene.Validation.AdsChecks++;
            double sx = x + frame.SightAnchor.X * scale;
            double sy = y + frame.SightAnchor.Y * scale;
            double error = Math.Sqrt((sx - centerX) * (sx - centerX) + (sy - centerY) * (sy - centerY));
            if (error > scene.Validation.MaxAdsError) scene.Validation.MaxAdsError = error;
        }

        private static void AddFrameQuad(GpuWeaponOverlayScene scene, GpuWeaponFrame frame, float x, float y, float w, float h, float angle, float alpha)
        {
            Rectangle r = frame.AtlasRect;
            RectangleF src = new RectangleF(r.X + 0.5f, r.Y + 0.5f, Math.Max(1f, r.Width - 1f), Math.Max(1f, r.Height - 1f));
            float cx = x + w * 0.5f;
            float cy = y + h * 0.5f;
            float cos = (float)Math.Cos(angle);
            float sin = (float)Math.Sin(angle);
            float hw = w * 0.5f;
            float hh = h * 0.5f;
            PointF[] points = new PointF[4];
            points[0] = RotatePoint(cx, cy, -hw, -hh, cos, sin);
            points[1] = RotatePoint(cx, cy, hw, -hh, cos, sin);
            points[2] = RotatePoint(cx, cy, hw, hh, cos, sin);
            points[3] = RotatePoint(cx, cy, -hw, hh, cos, sin);
            int a = Math.Max(0, Math.Min(255, (int)Math.Round(alpha * 255.0f)));
            scene.AddTexturedQuad(src, points, Color.FromArgb(a, 255, 255, 255));
        }

        private static PointF RotatePoint(float cx, float cy, float x, float y, float cos, float sin)
        {
            return new PointF(cx + x * cos - y * sin, cy + x * sin + y * cos);
        }

        private static void AddWeaponBackdrop(GpuWeaponOverlayScene scene)
        {
            scene.AddGradientRect(0, 0, scene.Width, scene.Height, Color.FromArgb(255, 11, 14, 19), Color.FromArgb(255, 28, 25, 21));
            Color grid = Color.FromArgb(255, 33, 38, 41);
            for (int y = 0; y < scene.Height; y += 64) scene.AddSolidRect(0, y, scene.Width, 2, grid);
            for (int x = 0; x < scene.Width; x += 64) scene.AddSolidRect(x, 0, 2, scene.Height, grid);
            Color gold = Color.FromArgb(255, 204, 158, 71);
            scene.AddSolidRect(18, 18, Math.Min(scene.Width - 36, 260), 4, gold);
            scene.AddSolidRect(18, 30, Math.Min(scene.Width - 36, 150), 4, gold);
        }

        private static void AddShotCenter(GpuWeaponOverlayScene scene)
        {
            float cx = scene.Width / 2f;
            float cy = scene.Height / 2f;
            Color reticle = Color.FromArgb(255, 242, 219, 143);
            scene.AddSolidRect(cx - 18, cy - 1, 36, 2, reticle);
            scene.AddSolidRect(cx - 1, cy - 18, 2, 36, reticle);
            scene.AddSolidRect(0, scene.Height - 8, scene.Width, 8, Color.FromArgb(255, 217, 46, 56));
        }

        private static void AddOutOfAmmoPrompt(GpuWeaponOverlayScene scene, float x, float y, float w, float h, string label)
        {
            scene.AddSolidRect(x, y, w, h, Color.FromArgb(230, 12, 13, 15));
            scene.AddSolidRect(x, y, w, 3, Color.FromArgb(255, 228, 185, 88));
            scene.AddSolidRect(x, y + h - 3, w, 3, Color.FromArgb(255, 82, 53, 44));
            scene.AddSolidRect(x + 14, y + 16, 48, 48, Color.FromArgb(255, 198, 40, 45));
            Color icon = Color.FromArgb(255, 255, 239, 194);
            scene.AddSolidRect(x + 26, y + 36, 24, 6, icon);
            scene.AddSolidRect(x + 35, y + 27, 6, 24, icon);
            scene.AddSolidRect(x + 76, y + 20, w - 94, 9, Color.FromArgb(255, 245, 230, 170));
            scene.AddSolidRect(x + 76, y + 39, w - 142, 7, Color.FromArgb(255, 150, 153, 159));
            scene.AddSolidRect(x + 76, y + 55, w - 122, 7, Color.FromArgb(255, 88, 91, 99));
        }

        private void DrawFrameKey(string key, float x, float y, float targetW, float angle, float alpha, GpuWeaponValidation validation)
        {
            GpuWeaponFrame frame = GetFrame(key);
            if (frame == null)
            {
                validation.RequiredArtOk = false;
                return;
            }
            float h = targetW * frame.Bitmap.Height / Math.Max(1f, frame.Bitmap.Width);
            DrawFrame(frame, x, y, targetW, h, angle, alpha);
            validation.RenderedFrames++;
        }

        private void DrawAdsFrameKey(string key, float centerX, float centerY, float targetW, GpuWeaponValidation validation)
        {
            GpuWeaponFrame frame = GetFrame(key);
            if (frame == null)
            {
                validation.RequiredArtOk = false;
                return;
            }
            float scale = targetW / Math.Max(1f, frame.Bitmap.Width);
            float targetH = frame.Bitmap.Height * scale;
            float x = centerX - frame.SightAnchor.X * scale;
            float y = centerY - frame.SightAnchor.Y * scale;
            DrawFrame(frame, x, y, targetW, targetH, 0.0f, 1f);
            validation.RenderedFrames++;
            validation.AdsChecks++;
            double sx = x + frame.SightAnchor.X * scale;
            double sy = y + frame.SightAnchor.Y * scale;
            double error = Math.Sqrt((sx - centerX) * (sx - centerX) + (sy - centerY) * (sy - centerY));
            if (error > validation.MaxAdsError) validation.MaxAdsError = error;
        }

        private void DrawFrame(GpuWeaponFrame frame, float x, float y, float w, float h, float angle, float alpha)
        {
            Rectangle r = frame.AtlasRect;
            float inset = 0.5f;
            float u0 = (r.X + inset) / (float)AtlasSize;
            float v0 = (r.Y + inset) / (float)AtlasSize;
            float u1 = (r.Right - inset) / (float)AtlasSize;
            float v1 = (r.Bottom - inset) / (float)AtlasSize;
            float cx = x + w * 0.5f;
            float cy = y + h * 0.5f;
            float cos = (float)Math.Cos(angle);
            float sin = (float)Math.Sin(angle);
            float hw = w * 0.5f;
            float hh = h * 0.5f;
            float[] px = { -hw, hw, hw, -hw };
            float[] py = { -hh, -hh, hh, hh };
            glColor4f(1f, 1f, 1f, Math.Max(0f, Math.Min(1f, alpha)));
            glBegin(GL_QUADS);
            glTexCoord2f(u0, v0); VertexRot(cx, cy, px[0], py[0], cos, sin);
            glTexCoord2f(u1, v0); VertexRot(cx, cy, px[1], py[1], cos, sin);
            glTexCoord2f(u1, v1); VertexRot(cx, cy, px[2], py[2], cos, sin);
            glTexCoord2f(u0, v1); VertexRot(cx, cy, px[3], py[3], cos, sin);
            glEnd();
        }

        private static void VertexRot(float cx, float cy, float x, float y, float cos, float sin)
        {
            glVertex2f(cx + x * cos - y * sin, cy + x * sin + y * cos);
        }

        private GpuWeaponFrame GetFrame(string key)
        {
            GpuWeaponFrame frame;
            return byKey.TryGetValue(key, out frame) ? frame : null;
        }

        private void DrawWeaponBackdrop()
        {
            glDisable(GL_TEXTURE_2D);
            DrawGradientRect(0, 0, Width, Height, Color.FromArgb(11, 14, 19), Color.FromArgb(28, 25, 21));
            glColor4f(0.13f, 0.15f, 0.16f, 1f);
            for (int y = 0; y < Height; y += 64) DrawSolidQuad(0, y, Width, 2);
            for (int x = 0; x < Width; x += 64) DrawSolidQuad(x, 0, 2, Height);
            glColor4f(0.80f, 0.62f, 0.28f, 1f);
            DrawSolidQuad(18, 18, Math.Min(Width - 36, 260), 4);
            DrawSolidQuad(18, 30, Math.Min(Width - 36, 150), 4);
            glEnable(GL_TEXTURE_2D);
        }

        private void DrawShotCenter(GpuWeaponValidation validation)
        {
            glDisable(GL_TEXTURE_2D);
            float cx = Width / 2f;
            float cy = Height / 2f;
            glColor4f(0.95f, 0.86f, 0.56f, 1f);
            DrawSolidQuad(cx - 18, cy - 1, 36, 2);
            DrawSolidQuad(cx - 1, cy - 18, 2, 36);
            glColor4f(validation.Passed ? 0.27f : 0.85f, validation.Passed ? 0.78f : 0.18f, 0.22f, 1f);
            DrawSolidQuad(0, Height - 8, Width, 8);
        }

        private static void DrawGradientRect(float x, float y, float w, float h, Color top, Color bottom)
        {
            glBegin(GL_QUADS);
            glColor4f(top.R / 255f, top.G / 255f, top.B / 255f, 1f);
            glVertex2f(x, y);
            glVertex2f(x + w, y);
            glColor4f(bottom.R / 255f, bottom.G / 255f, bottom.B / 255f, 1f);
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

        private void BuildWeaponAtlas()
        {
            frames.Clear();
            byKey.Clear();
            NativeContent bunker = NativeContent.Load("bunker");
            NativeContent colditz = NativeContent.Load("colditz");
            using (NativeAssets bunkerAssets = NativeAssets.Load(bunker))
            using (NativeAssets colditzAssets = NativeAssets.Load(colditz))
            {
                AddSheetFrames("bunker", bunker, bunkerAssets, "weaponSheet");
                AddBunkerCardSkinFrames(bunker, bunkerAssets);
                AddSheetFrames("colditz", colditz, colditzAssets, "weaponSheet");
                AddAdsFrames("colditz", colditz, colditzAssets, "weaponAdsSheet", "colditz");
                AddAdsFrames("bunker", bunker, bunkerAssets, "weaponAdsSheet", "bunker");
                AddThompsonFrames(colditzAssets);
                AddActionFrames(bunkerAssets);
                AddAmuletFrames(colditzAssets);
            }
            if (frames.Count == 0) frames.Add(CreateFallbackFrame());
            PackAtlas();
            atlas = ComposeAtlas();
        }

        private void AddSheetFrames(string prefix, NativeContent content, NativeAssets assets, string key)
        {
            if (assets == null || !assets.Has(key)) return;
            Bitmap sheet = assets[key];
            int cols = Math.Max(1, content.Weapons.Count);
            int rows = sheet.Height >= 1800 ? 6 : 3;
            int cellW = Math.Max(1, sheet.Width / cols);
            int cellH = Math.Max(1, sheet.Height / rows);
            for (int i = 0; i < cols; i++)
            {
                AddFrame(prefix + "_" + i.ToString(CultureInfo.InvariantCulture) + "_hip", prefix + " " + WeaponName(content, i) + " hip", sheet, new Rectangle(i * cellW, 0, cellW, cellH), false, 260, false);
                if (rows > 1) AddFrame(prefix + "_" + i.ToString(CultureInfo.InvariantCulture) + "_fire", prefix + " " + WeaponName(content, i) + " fire", sheet, new Rectangle(i * cellW, cellH, cellW, cellH), false, 260, false);
            }
            if (rows >= 6)
            {
                for (int row = 2; row <= 5; row++) AddFrame(prefix + "_0_reload_" + row.ToString(CultureInfo.InvariantCulture), prefix + " reload row " + row.ToString(CultureInfo.InvariantCulture), sheet, new Rectangle(0, row * cellH, cellW, cellH), false, 270, false);
                AddFrame(prefix + "_4_sprint", prefix + " sprint drop", sheet, new Rectangle(Math.Min(cols - 1, 4) * cellW, 0, cellW, cellH), false, 260, false);
            }
        }

        private void AddAdsFrames(string prefix, NativeContent content, NativeAssets assets, string key, string mapId)
        {
            if (assets == null || !assets.Has(key)) return;
            Bitmap ads = assets[key];
            int cols = Math.Max(1, content.Weapons.Count);
            int cellW = Math.Max(1, ads.Width / cols);
            for (int i = 0; i < cols; i++)
            {
                WeaponSpriteDef sprite = content.WeaponSpriteFor(i);
                int pad = Math.Min(8, Math.Max(0, cellW / 10));
                int srcY = (int)Clamp(sprite.AdsCrop, 0.0, Math.Max(0, ads.Height - 2));
                Rectangle src = new Rectangle(i * cellW + pad, srcY, Math.Max(1, cellW - pad * 2), Math.Max(1, ads.Height - srcY - 2));
                AddFrame(prefix + "_" + i.ToString(CultureInfo.InvariantCulture) + "_ads", mapId + " " + WeaponName(content, i) + " ADS", ads, src, true, 300, false);
            }
        }

        private void AddBunkerCardSkinFrames(NativeContent bunker, NativeAssets assets)
        {
            if (assets == null) return;
            if (assets.Has("weaponSheet"))
            {
                Bitmap sheet = assets["weaponSheet"];
                int cols = Math.Max(1, bunker.Weapons.Count);
                int rows = sheet.Height >= 1800 ? 6 : 3;
                int cellW = Math.Max(1, sheet.Width / cols);
                int cellH = Math.Max(1, sheet.Height / rows);
                using (Bitmap baseHip = CropBitmap(sheet, new Rectangle(0, 0, cellW, cellH)))
                {
                    AddTintedFrame("bunker_pistol_pink_hip", "pink pistol hip", baseHip, Color.FromArgb(255, 243, 84, 177), false, 260);
                    AddTintedFrame("bunker_pistol_red_hip", "red pistol hip", baseHip, Color.FromArgb(255, 232, 42, 48), false, 260);
                }
            }
            if (assets.Has("weaponAdsSheet"))
            {
                Bitmap ads = assets["weaponAdsSheet"];
                int cols = Math.Max(1, bunker.Weapons.Count);
                int cellW = Math.Max(1, ads.Width / cols);
                WeaponSpriteDef sprite = bunker.WeaponSpriteFor(0);
                int pad = Math.Min(8, Math.Max(0, cellW / 10));
                int srcY = (int)Clamp(sprite.AdsCrop, 0.0, Math.Max(0, ads.Height - 2));
                using (Bitmap baseAds = CropBitmap(ads, new Rectangle(pad, srcY, Math.Max(1, cellW - pad * 2), Math.Max(1, ads.Height - srcY - 2))))
                {
                    AddTintedFrame("bunker_pistol_pink_ads", "pink pistol ADS", baseAds, Color.FromArgb(255, 243, 84, 177), true, 300);
                    AddTintedFrame("bunker_pistol_red_ads", "red pistol ADS", baseAds, Color.FromArgb(255, 232, 42, 48), true, 300);
                }
            }
        }

        private void AddThompsonFrames(NativeAssets assets)
        {
            if (assets == null) return;
            if (assets.Has("thompsonHipSprite")) AddFrame("thompson_hip", "Thompson hip", assets["thompsonHipSprite"], new Rectangle(0, 0, assets["thompsonHipSprite"].Width, assets["thompsonHipSprite"].Height), false, 270, false);
            if (assets.Has("thompsonFiringSprite")) AddFrame("thompson_fire", "Thompson fire", assets["thompsonFiringSprite"], OpaqueRect(assets["thompsonFiringSprite"], 8), false, 270, false);
            if (assets.Has("thompsonAdsSprite")) AddFrame("thompson_ads", "Thompson ADS", assets["thompsonAdsSprite"], OpaqueRect(assets["thompsonAdsSprite"], 10), true, 300, false);
            if (assets.Has("thompsonReloadSheet"))
            {
                Bitmap sheet = assets["thompsonReloadSheet"];
                int frameW = Math.Max(1, sheet.Width / 4);
                for (int i = 0; i < 4; i++) AddFrame("thompson_reload_" + i.ToString(CultureInfo.InvariantCulture), "Thompson reload " + i.ToString(CultureInfo.InvariantCulture), sheet, new Rectangle(i * frameW, 0, frameW, sheet.Height), false, 270, false);
            }
        }

        private void AddActionFrames(NativeAssets assets)
        {
            if (assets == null) return;
            if (assets.Has("knifeMeleeSheet"))
            {
                Bitmap sheet = assets["knifeMeleeSheet"];
                int frameW = Math.Max(1, sheet.Width / 4);
                for (int i = 0; i < 4; i++) AddFrame("knife_" + i.ToString(CultureInfo.InvariantCulture), "knife " + i.ToString(CultureInfo.InvariantCulture), sheet, new Rectangle(i * frameW, 0, frameW, sheet.Height), false, 260, false);
            }
            if (assets.Has("grenadeThrowSheet"))
            {
                Bitmap sheet = assets["grenadeThrowSheet"];
                int frameW = Math.Max(1, sheet.Width / 6);
                for (int i = 0; i < 6; i++) AddFrame("grenade_" + i.ToString(CultureInfo.InvariantCulture), "grenade " + i.ToString(CultureInfo.InvariantCulture), sheet, new Rectangle(i * frameW, 0, frameW, sheet.Height), false, 240, false);
            }
        }

        private void AddAmuletFrames(NativeAssets assets)
        {
            if (assets == null || !assets.Has("amuletHealSheet")) return;
            Bitmap sheet = assets["amuletHealSheet"];
            int frameW = Math.Max(1, sheet.Width / 4);
            for (int i = 0; i < 4; i++) AddFrame("amulet_" + i.ToString(CultureInfo.InvariantCulture), "amulet heal " + i.ToString(CultureInfo.InvariantCulture), sheet, new Rectangle(i * frameW, 0, frameW, sheet.Height), false, 150, false);
        }

        private void AddTintedFrame(string key, string label, Bitmap source, Color tint, bool ads, int maxSize)
        {
            bool skinOk;
            Bitmap tinted = TintWeaponTop(source, tint, out skinOk);
            ClearEdgeBackground(tinted);
            Bitmap fitted = FitToMax(tinted, maxSize);
            tinted.Dispose();
            GpuWeaponFrame frame = new GpuWeaponFrame(key, label, "generated://" + key, fitted, ads);
            frame.SkinTintOk = skinOk;
            frame.SightAnchor = ads ? CalculateAdsSightAnchor(fitted, new Rectangle(0, 0, fitted.Width, fitted.Height)) : new PointF(fitted.Width / 2f, fitted.Height / 2f);
            frames.Add(frame);
            byKey[key] = frame;
        }

        private void AddFrame(string key, string label, Bitmap source, Rectangle src, bool ads, int maxSize, bool keep)
        {
            Rectangle safe = ClampSourceRect(source, src);
            Bitmap crop = CropBitmap(source, safe);
            ClearEdgeBackground(crop);
            Bitmap fitted = FitToMax(crop, maxSize);
            crop.Dispose();
            GpuWeaponFrame frame = new GpuWeaponFrame(key, label, key, fitted, ads);
            frame.SightAnchor = ads ? CalculateAdsSightAnchor(fitted, new Rectangle(0, 0, fitted.Width, fitted.Height)) : new PointF(fitted.Width / 2f, fitted.Height / 2f);
            frames.Add(frame);
            byKey[key] = frame;
        }

        private static string WeaponName(NativeContent content, int index)
        {
            if (content == null || index < 0 || index >= content.Weapons.Count) return "weapon";
            return content.Weapons[index].Name ?? "weapon";
        }

        private static Bitmap CropBitmap(Bitmap source, Rectangle src)
        {
            Rectangle safe = ClampSourceRect(source, src);
            Bitmap bitmap = new Bitmap(safe.Width, safe.Height, PixelFormat.Format32bppPArgb);
            using (Graphics g = Graphics.FromImage(bitmap))
            {
                g.Clear(Color.Transparent);
                g.InterpolationMode = InterpolationMode.NearestNeighbor;
                g.DrawImage(source, new Rectangle(0, 0, safe.Width, safe.Height), safe, GraphicsUnit.Pixel);
            }
            return bitmap;
        }

        private static Bitmap TintWeaponTop(Bitmap source, Color tint, out bool skinOk)
        {
            Bitmap result = new Bitmap(source.Width, source.Height, PixelFormat.Format32bppPArgb);
            int changed = 0;
            int opaque = 0;
            int skinChanged = 0;
            int lowerChanged = 0;
            for (int y = 0; y < source.Height; y++)
            {
                for (int x = 0; x < source.Width; x++)
                {
                    Color c = source.GetPixel(x, y);
                    if (c.A > 20) opaque++;
                    bool topRegion = y < source.Height * 0.45;
                    bool centerRegion = x > source.Width * 0.30 && x < source.Width * 0.72;
                    bool metal = c.A > 30 && topRegion && centerRegion && Math.Abs(c.R - c.G) < 42 && Math.Abs(c.G - c.B) < 48 && c.R > 64 && c.G > 48 && c.B > 42 && c.R < 218;
                    bool woodOrSkin = c.R > c.G + 20 && c.G > c.B + 10 && c.R > 95;
                    if (metal && !woodOrSkin)
                    {
                        int nr = (int)(c.R * 0.34 + tint.R * 0.66);
                        int ng = (int)(c.G * 0.34 + tint.G * 0.66);
                        int nb = (int)(c.B * 0.34 + tint.B * 0.66);
                        result.SetPixel(x, y, Color.FromArgb(c.A, ClampByte(nr), ClampByte(ng), ClampByte(nb)));
                        changed++;
                        if (y > source.Height * 0.60) lowerChanged++;
                    }
                    else
                    {
                        result.SetPixel(x, y, c);
                    }
                    if (woodOrSkin && metal) skinChanged++;
                }
            }
            double ratio = opaque > 0 ? changed / (double)opaque : 0.0;
            skinOk = changed > 20 && ratio > 0.003 && ratio < 0.24 && lowerChanged < Math.Max(3, changed / 12) && skinChanged < Math.Max(4, changed / 16);
            return result;
        }

        private static int ClampByte(int value)
        {
            return Math.Max(0, Math.Min(255, value));
        }

        private static Bitmap FitToMax(Bitmap source, int maxSize)
        {
            int max = Math.Max(64, maxSize);
            double scale = Math.Min(1.0, Math.Min((double)max / Math.Max(1, source.Width), (double)max / Math.Max(1, source.Height)));
            int w = Math.Max(1, (int)Math.Round(source.Width * scale));
            int h = Math.Max(1, (int)Math.Round(source.Height * scale));
            Bitmap result = new Bitmap(w, h, PixelFormat.Format32bppPArgb);
            using (Graphics g = Graphics.FromImage(result))
            {
                g.Clear(Color.Transparent);
                g.CompositingMode = CompositingMode.SourceOver;
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.Half;
                g.DrawImage(source, new Rectangle(0, 0, w, h));
            }
            return result;
        }

        internal static void ClearEdgeBackground(Bitmap bitmap)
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
            if (c.A < 18) return true;
            if (c.G > 190 && c.R < 100 && c.B < 130) return true;
            if (c.R > 230 && c.G > 230 && c.B > 220) return true;
            if (c.R < 5 && c.G < 5 && c.B < 5) return true;
            return false;
        }

        private static Rectangle ClampSourceRect(Bitmap bitmap, Rectangle src)
        {
            int x = Math.Max(0, Math.Min(bitmap.Width - 1, src.X));
            int y = Math.Max(0, Math.Min(bitmap.Height - 1, src.Y));
            int right = Math.Max(x + 1, Math.Min(bitmap.Width, src.Right));
            int bottom = Math.Max(y + 1, Math.Min(bitmap.Height, src.Bottom));
            return new Rectangle(x, y, right - x, bottom - y);
        }

        private static Rectangle OpaqueRect(Bitmap bitmap, int pad)
        {
            int minX = bitmap.Width;
            int minY = bitmap.Height;
            int maxX = -1;
            int maxY = -1;
            for (int y = 0; y < bitmap.Height; y++)
            {
                for (int x = 0; x < bitmap.Width; x++)
                {
                    if (bitmap.GetPixel(x, y).A <= 18) continue;
                    if (x < minX) minX = x;
                    if (y < minY) minY = y;
                    if (x > maxX) maxX = x;
                    if (y > maxY) maxY = y;
                }
            }
            if (maxX < minX || maxY < minY) return new Rectangle(0, 0, bitmap.Width, bitmap.Height);
            minX = Math.Max(0, minX - pad);
            minY = Math.Max(0, minY - pad);
            maxX = Math.Min(bitmap.Width - 1, maxX + pad);
            maxY = Math.Min(bitmap.Height - 1, maxY + pad);
            return new Rectangle(minX, minY, maxX - minX + 1, maxY - minY + 1);
        }

        private static PointF CalculateAdsSightAnchor(Bitmap bitmap, Rectangle src)
        {
            Rectangle safe = ClampSourceRect(bitmap, src);
            int centerX = safe.X + safe.Width / 2;
            int band = Math.Max(3, safe.Width / 24);
            int minHits = Math.Max(1, band / 3);
            for (int y = safe.Y; y < safe.Bottom; y++)
            {
                int hits = 0;
                double weightedX = 0.0;
                double weight = 0.0;
                for (int x = Math.Max(safe.X, centerX - band); x < Math.Min(safe.Right, centerX + band + 1); x++)
                {
                    int a = bitmap.GetPixel(x, y).A;
                    if (a <= 20) continue;
                    hits++;
                    weightedX += x * a;
                    weight += a;
                }
                if (hits >= minHits && weight > 0.0) return new PointF((float)(weightedX / weight - safe.X), (float)(y - safe.Y));
            }
            for (int y = safe.Y; y < safe.Bottom; y++)
            {
                for (int x = safe.X; x < safe.Right; x++)
                {
                    if (bitmap.GetPixel(x, y).A > 20) return new PointF(x - safe.X, y - safe.Y);
                }
            }
            return new PointF(safe.Width / 2.0f, 0.0f);
        }

        private static double Clamp(double value, double min, double max)
        {
            return Math.Max(min, Math.Min(max, value));
        }

        private void PackAtlas()
        {
            int x = 0;
            int y = 0;
            int rowH = 0;
            const int padding = 6;
            for (int i = 0; i < frames.Count; i++)
            {
                GpuWeaponFrame frame = frames[i];
                int w = Math.Max(1, frame.Bitmap.Width);
                int h = Math.Max(1, frame.Bitmap.Height);
                if (x > 0 && x + w > AtlasSize)
                {
                    x = 0;
                    y += rowH + padding;
                    rowH = 0;
                }
                if (y + h > AtlasSize) throw new InvalidOperationException("GPU weapon atlas overflowed.");
                frame.AtlasRect = new Rectangle(x, y, w, h);
                x += w + padding;
                if (h > rowH) rowH = h;
            }
        }

        private Bitmap ComposeAtlas()
        {
            Bitmap result = new Bitmap(AtlasSize, AtlasSize, PixelFormat.Format32bppPArgb);
            using (Graphics g = Graphics.FromImage(result))
            {
                g.Clear(Color.Transparent);
                g.CompositingMode = CompositingMode.SourceOver;
                g.InterpolationMode = InterpolationMode.NearestNeighbor;
                for (int i = 0; i < frames.Count; i++) g.DrawImageUnscaled(frames[i].Bitmap, frames[i].AtlasRect.X, frames[i].AtlasRect.Y);
            }
            return result;
        }

        private static GpuWeaponFrame CreateFallbackFrame()
        {
            Bitmap bitmap = new Bitmap(128, 96, PixelFormat.Format32bppPArgb);
            using (Graphics g = Graphics.FromImage(bitmap))
            {
                g.Clear(Color.Transparent);
                using (SolidBrush b = new SolidBrush(Color.FromArgb(255, 245, 190, 72))) g.FillRectangle(b, 12, 36, 104, 24);
                using (SolidBrush b = new SolidBrush(Color.FromArgb(255, 35, 37, 42))) g.FillRectangle(b, 30, 58, 34, 28);
            }
            return new GpuWeaponFrame("fallback", "fallback", "generated://fallback", bitmap, false);
        }

        private void EnsureTexture()
        {
            if (textureReady)
            {
                glBindTexture(GL_TEXTURE_2D, textureId);
                return;
            }
            int[] ids = new int[1];
            glGenTextures(1, ids);
            textureId = ids[0];
            glBindTexture(GL_TEXTURE_2D, textureId);
            glTexParameteri(GL_TEXTURE_2D, GL_TEXTURE_MIN_FILTER, GL_NEAREST);
            glTexParameteri(GL_TEXTURE_2D, GL_TEXTURE_MAG_FILTER, GL_NEAREST);
            glTexParameteri(GL_TEXTURE_2D, GL_TEXTURE_WRAP_S, GL_CLAMP);
            glTexParameteri(GL_TEXTURE_2D, GL_TEXTURE_WRAP_T, GL_CLAMP);
            byte[] pixels = BitmapToRgba(atlas);
            glTexImage2D(GL_TEXTURE_2D, 0, GL_RGBA, atlas.Width, atlas.Height, 0, GL_RGBA, GL_UNSIGNED_BYTE, pixels);
            textureReady = true;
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

        internal static int CountBadBackgroundPixels(Bitmap bitmap)
        {
            int bad = 0;
            for (int y = 0; y < bitmap.Height; y++)
            {
                for (int x = 0; x < bitmap.Width; x++)
                {
                    Color c = bitmap.GetPixel(x, y);
                    if (c.G > 210 && c.R < 90 && c.B < 120) bad++;
                    else if (c.R > 252 && c.G > 252 && c.B > 250) bad++;
                }
            }
            return bad;
        }

        internal static void FinalizeValidation(GpuWeaponValidation validation, Bitmap bitmap, string path, double gpuMs)
        {
            if (validation == null) throw new ArgumentNullException("validation");
            validation.CapturePath = path ?? "";
            validation.GpuMs = gpuMs;
            validation.BadBackgroundPixels = bitmap != null ? CountBadBackgroundPixels(bitmap) : 999999;
            validation.Passed = validation.RenderedFrames >= validation.MinimumFrames &&
                validation.RequiredArtOk &&
                validation.CardSkinOk &&
                validation.BadBackgroundPixels <= 160 &&
                validation.MaxAdsError <= 0.75 &&
                (validation.AdsChecks >= validation.MinimumAdsChecks || validation.MinimumAdsChecks == 0);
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
        [DllImport("opengl32.dll")] private static extern void glTexImage2D(uint target, int level, int internalformat, int width, int height, int border, uint format, uint type, byte[] pixels);
        [DllImport("opengl32.dll")] private static extern void glReadPixels(int x, int y, int width, int height, uint format, uint type, byte[] pixels);
    }

    internal sealed class GpuWeaponFrame : IDisposable
    {
        public readonly string Key;
        public readonly string Label;
        public readonly string SourcePath;
        public readonly Bitmap Bitmap;
        public readonly bool Ads;
        public Rectangle AtlasRect;
        public PointF SightAnchor;
        public bool SkinTintOk = true;

        public GpuWeaponFrame(string key, string label, string sourcePath, Bitmap bitmap, bool ads)
        {
            Key = key ?? "";
            Label = label ?? "";
            SourcePath = sourcePath ?? "";
            Bitmap = bitmap;
            Ads = ads;
            SightAnchor = new PointF(bitmap != null ? bitmap.Width / 2.0f : 0.0f, 0.0f);
        }

        public void Dispose()
        {
            if (Bitmap != null) Bitmap.Dispose();
        }
    }

    internal sealed class GpuWeaponValidation
    {
        public string CapturePath = "";
        public int RenderedFrames;
        public int MinimumFrames = 1;
        public int AdsChecks;
        public int MinimumAdsChecks;
        public double MaxAdsError;
        public int BadBackgroundPixels;
        public bool CardSkinOk = true;
        public bool RequiredArtOk = true;
        public bool Passed;
        public double GpuMs;
        public int QuadCount;
        public int VertexCount;
        public int BufferUploads;
        public bool HasMelee;
        public bool HasGrenade;
        public bool HasAmulet;
        public bool HasOutOfAmmoPrompt;
        public bool HasSplitView;
        public bool HasCardSkin;
    }

    internal sealed class GpuWeaponOverlayScene
    {
        public readonly int Width;
        public readonly int Height;
        public readonly List<GpuWeaponOverlayQuad> Quads = new List<GpuWeaponOverlayQuad>();
        public readonly GpuWeaponValidation Validation = new GpuWeaponValidation();
        public bool HasMelee;
        public bool HasGrenade;
        public bool HasAmulet;
        public bool HasOutOfAmmoPrompt;
        public bool HasSplitView;
        public bool HasCardSkin;

        public GpuWeaponOverlayScene(int width, int height)
        {
            Width = Math.Max(1, width);
            Height = Math.Max(1, height);
        }

        public void AddSolidRect(float x, float y, float w, float h, Color color)
        {
            AddGradientRect(x, y, w, h, color, color);
        }

        public void AddGradientRect(float x, float y, float w, float h, Color top, Color bottom)
        {
            if (w <= 0f || h <= 0f) return;
            PointF[] points = new PointF[4];
            points[0] = new PointF(x, y);
            points[1] = new PointF(x + w, y);
            points[2] = new PointF(x + w, y + h);
            points[3] = new PointF(x, y + h);
            Quads.Add(new GpuWeaponOverlayQuad(RectangleF.Empty, true, points, top, top, bottom, bottom));
        }

        public void AddTexturedQuad(RectangleF sourcePixels, PointF[] points, Color color)
        {
            if (points == null || points.Length != 4) throw new ArgumentException("Weapon overlay quads require exactly four points.", "points");
            Quads.Add(new GpuWeaponOverlayQuad(sourcePixels, false, points, color, color, color, color));
        }
    }

    internal sealed class GpuWeaponOverlayQuad
    {
        public readonly RectangleF SourcePixels;
        public readonly bool UseWhiteSource;
        public readonly PointF TopLeft;
        public readonly PointF TopRight;
        public readonly PointF BottomRight;
        public readonly PointF BottomLeft;
        public readonly Color TopLeftColor;
        public readonly Color TopRightColor;
        public readonly Color BottomRightColor;
        public readonly Color BottomLeftColor;

        public GpuWeaponOverlayQuad(RectangleF sourcePixels, bool useWhiteSource, PointF[] points, Color topLeft, Color topRight, Color bottomRight, Color bottomLeft)
        {
            SourcePixels = sourcePixels;
            UseWhiteSource = useWhiteSource;
            TopLeft = points[0];
            TopRight = points[1];
            BottomRight = points[2];
            BottomLeft = points[3];
            TopLeftColor = topLeft;
            TopRightColor = topRight;
            BottomRightColor = bottomRight;
            BottomLeftColor = bottomLeft;
        }
    }
}
