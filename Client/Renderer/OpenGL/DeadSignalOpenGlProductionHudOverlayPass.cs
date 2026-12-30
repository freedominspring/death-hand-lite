using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Windows.Forms;

namespace DeadSignalNative
{
    internal sealed class DeadSignalOpenGlProductionHudValidation
    {
        public readonly string Label;
        public readonly bool FullscreenSmoke;
        public readonly DeadSignalOpenGlHudOverlaySceneKind Kind;
        public readonly DeadSignalOpenGlHudOverlayValidation Validation;

        public DeadSignalOpenGlProductionHudValidation(string label, DeadSignalOpenGlHudOverlaySceneKind kind, bool fullscreenSmoke, DeadSignalOpenGlHudOverlayValidation validation)
        {
            Label = label ?? "";
            Kind = kind;
            FullscreenSmoke = fullscreenSmoke;
            Validation = validation ?? new DeadSignalOpenGlHudOverlayValidation();
        }
    }

    internal sealed class DeadSignalOpenGlProductionHudCoverage
    {
        public int Captures;
        public int PassedCaptures;
        public int FullscreenCaptures;
        public int SplitCaptures;
        public int GameplayCaptures;
        public int TotalVisiblePixels;
        public int TotalTextQuads;
        public int TotalQuads;
        public int TotalVertices;
        public int TotalBufferUploads;
        public double MaxGpuMs;
        public bool HasCrosshair;
        public bool HasHitMarker;
        public bool HasKillMarker;
        public bool HasDamageIndicator;
        public bool HasLowHealthPrompt;
        public bool HasHealPrompt;
        public bool HasReloadPrompt;
        public bool HasXpBar;
        public bool HasMiniMap;
        public bool HasFullMap;
        public bool HasScoreboard;
        public bool HasWaveBanner;
        public bool HasDeathmatchTimer;
        public bool HasPauseProfileMenu;
        public bool HasSplitHudOwnership;

        public bool Passed
        {
            get
            {
                return Captures >= 6 &&
                    PassedCaptures == Captures &&
                    GameplayCaptures >= 2 &&
                    SplitCaptures >= 1 &&
                    FullscreenCaptures >= 1 &&
                    TotalVisiblePixels >= Captures * 8500 &&
                    TotalTextQuads >= 55 &&
                    TotalQuads >= 275 &&
                    TotalVertices == TotalQuads * 6 &&
                    TotalBufferUploads == Captures &&
                    HasCrosshair &&
                    HasHitMarker &&
                    HasKillMarker &&
                    HasDamageIndicator &&
                    HasLowHealthPrompt &&
                    HasHealPrompt &&
                    HasReloadPrompt &&
                    HasXpBar &&
                    HasMiniMap &&
                    HasFullMap &&
                    HasScoreboard &&
                    HasWaveBanner &&
                    HasDeathmatchTimer &&
                    HasPauseProfileMenu &&
                    HasSplitHudOwnership;
            }
        }
    }

    internal static class DeadSignalOpenGlProductionHudOverlayProbe
    {
        public static void Run(string buildName)
        {
            string cleanBuild = string.IsNullOrWhiteSpace(buildName) ? "Client" : buildName.Trim();
            string root = AppDomain.CurrentDomain.BaseDirectory;
            string stamp = DateTime.UtcNow.ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture);
            string outputDir = Path.Combine(root, "diagnostics", "ogl_prod_hud", "hud_" + SafeName(cleanBuild) + "_" + stamp);
            Directory.CreateDirectory(outputDir);

            List<DeadSignalOpenGlProductionHudValidation> validations = new List<DeadSignalOpenGlProductionHudValidation>();
            DeadSignalOpenGlStatus finalStatus = new DeadSignalOpenGlStatus();
            Exception failure = null;

            using (Form form = BuildForm(cleanBuild + " Production OpenGL HUD And Feedback", 1280, 720))
            using (DeadSignalOpenGlHudOverlayProbeControl control = new DeadSignalOpenGlHudOverlayProbeControl())
            {
                control.Dock = DockStyle.Fill;
                control.VSync = true;
                form.Controls.Add(control);
                form.Shown += delegate
                {
                    try
                    {
                        DeadSignalOpenGlHudOverlayFrame warmup = control.CaptureFrame(DeadSignalOpenGlHudOverlaySceneKind.GameplayFeedback);
                        if (warmup != null && warmup.Frame != null) warmup.Frame.Dispose();

                        validations.Add(Capture(outputDir, control, DeadSignalOpenGlHudOverlaySceneKind.GameplayFeedback, false, "01_gameplay_feedback_hit_kill_reload"));
                        validations.Add(Capture(outputDir, control, DeadSignalOpenGlHudOverlaySceneKind.ColditzHealWave, false, "02_colditz_heal_wave_magicka"));
                        validations.Add(Capture(outputDir, control, DeadSignalOpenGlHudOverlaySceneKind.MapScoreboard, false, "03_full_map_scoreboard_timer"));
                        validations.Add(Capture(outputDir, control, DeadSignalOpenGlHudOverlaySceneKind.PauseProfileMenu, false, "04_pause_profile_menu_prompts"));
                        validations.Add(Capture(outputDir, control, DeadSignalOpenGlHudOverlaySceneKind.SplitScreenOwnership, false, "05_splitscreen_player_owned_feedback"));

                        form.ClientSize = new Size(1600, 900);
                        Application.DoEvents();
                        validations.Add(Capture(outputDir, control, DeadSignalOpenGlHudOverlaySceneKind.GameplayFeedback, true, "06_fullscreen_readability_smoke"));
                        finalStatus = control.Status;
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

            DeadSignalOpenGlProductionHudCoverage coverage = BuildCoverage(validations);
            string reportPath = Path.Combine(outputDir, "production_hud_overlay_report.md");
            bool passed = failure == null && finalStatus.FunctionLoaderReady && coverage.Passed;
            WriteReport(reportPath, cleanBuild, validations, coverage, finalStatus, passed, failure);

            if (!passed)
            {
                if (failure != null) throw new InvalidOperationException("Production OpenGL HUD overlay probe failed. Report: " + reportPath, failure);
                throw new InvalidOperationException("Production OpenGL HUD overlay validation failed. Report: " + reportPath);
            }

            Console.WriteLine("Production OpenGL HUD overlay probe passed.");
            Console.WriteLine("Report: " + reportPath);
            Console.WriteLine("Captures: " + validations.Count.ToString(CultureInfo.InvariantCulture));
        }

        private static DeadSignalOpenGlProductionHudValidation Capture(string outputDir, DeadSignalOpenGlHudOverlayProbeControl control, DeadSignalOpenGlHudOverlaySceneKind kind, bool fullscreenSmoke, string label)
        {
            DeadSignalOpenGlHudOverlayFrame frame = control.CaptureFrame(kind);
            string capturePath = Path.Combine(outputDir, label + "_gl.png");
            frame.Frame.Save(capturePath, ImageFormat.Png);
            DeadSignalOpenGlHudOverlayValidation validation = BuildValidation(frame, capturePath);
            frame.Frame.Dispose();
            return new DeadSignalOpenGlProductionHudValidation(label, kind, fullscreenSmoke, validation);
        }

        private static DeadSignalOpenGlProductionHudCoverage BuildCoverage(List<DeadSignalOpenGlProductionHudValidation> validations)
        {
            DeadSignalOpenGlProductionHudCoverage coverage = new DeadSignalOpenGlProductionHudCoverage();
            coverage.Captures = validations == null ? 0 : validations.Count;
            if (validations == null) return coverage;
            for (int i = 0; i < validations.Count; i++)
            {
                DeadSignalOpenGlProductionHudValidation item = validations[i];
                if (item == null || item.Validation == null) continue;
                DeadSignalOpenGlHudOverlayValidation v = item.Validation;
                if (v.Passed) coverage.PassedCaptures++;
                if (item.FullscreenSmoke) coverage.FullscreenCaptures++;
                if (item.Kind == DeadSignalOpenGlHudOverlaySceneKind.GameplayFeedback || item.Kind == DeadSignalOpenGlHudOverlaySceneKind.ColditzHealWave) coverage.GameplayCaptures++;
                if (item.Kind == DeadSignalOpenGlHudOverlaySceneKind.SplitScreenOwnership) coverage.SplitCaptures++;
                coverage.TotalVisiblePixels += v.VisiblePixels;
                coverage.TotalTextQuads += v.TextQuads;
                coverage.TotalQuads += v.QuadCount;
                coverage.TotalVertices += v.VertexCount;
                coverage.TotalBufferUploads += v.BufferUploads;
                if (v.GpuMs > coverage.MaxGpuMs) coverage.MaxGpuMs = v.GpuMs;
                coverage.HasCrosshair = coverage.HasCrosshair || v.HasCrosshair;
                coverage.HasHitMarker = coverage.HasHitMarker || v.HasHitMarker;
                coverage.HasKillMarker = coverage.HasKillMarker || v.HasKillMarker;
                coverage.HasDamageIndicator = coverage.HasDamageIndicator || v.HasDamageIndicator;
                coverage.HasLowHealthPrompt = coverage.HasLowHealthPrompt || v.HasLowHealthPrompt;
                coverage.HasHealPrompt = coverage.HasHealPrompt || v.HasHealPrompt;
                coverage.HasReloadPrompt = coverage.HasReloadPrompt || v.HasReloadPrompt;
                coverage.HasXpBar = coverage.HasXpBar || v.HasXpBar;
                coverage.HasMiniMap = coverage.HasMiniMap || v.HasMiniMap;
                coverage.HasFullMap = coverage.HasFullMap || v.HasFullMap;
                coverage.HasScoreboard = coverage.HasScoreboard || v.HasScoreboard;
                coverage.HasWaveBanner = coverage.HasWaveBanner || v.HasWaveBanner;
                coverage.HasDeathmatchTimer = coverage.HasDeathmatchTimer || v.HasDeathmatchTimer;
                coverage.HasPauseProfileMenu = coverage.HasPauseProfileMenu || v.HasPauseProfileMenu;
                coverage.HasSplitHudOwnership = coverage.HasSplitHudOwnership || v.HasSplitHudOwnership;
            }
            return coverage;
        }

        private static DeadSignalOpenGlHudOverlayValidation BuildValidation(DeadSignalOpenGlHudOverlayFrame frame, string path)
        {
            DeadSignalOpenGlHudOverlayScene scene = frame.Scene;
            DeadSignalOpenGlHudOverlayValidation v = new DeadSignalOpenGlHudOverlayValidation();
            v.CapturePath = path ?? "";
            v.Scene = frame.Kind.ToString();
            v.Width = frame.Frame.Width;
            v.Height = frame.Frame.Height;
            v.VisiblePixels = CountVisibleUiPixels(frame.Frame);
            v.TextQuads = scene.TextQuads;
            v.QuadCount = frame.QuadCount;
            v.VertexCount = frame.VertexCount;
            v.BufferUploads = frame.BufferUploads;
            v.GpuMs = frame.GpuMs;
            v.RequiredTextOk = scene.RequiredTextOk;
            v.HasCrosshair = scene.HasCrosshair;
            v.HasHitMarker = scene.HasHitMarker;
            v.HasKillMarker = scene.HasKillMarker;
            v.HasDamageIndicator = scene.HasDamageIndicator;
            v.HasLowHealthPrompt = scene.HasLowHealthPrompt;
            v.HasHealPrompt = scene.HasHealPrompt;
            v.HasReloadPrompt = scene.HasReloadPrompt;
            v.HasXpBar = scene.HasXpBar;
            v.HasMiniMap = scene.HasMiniMap;
            v.HasFullMap = scene.HasFullMap;
            v.HasScoreboard = scene.HasScoreboard;
            v.HasWaveBanner = scene.HasWaveBanner;
            v.HasDeathmatchTimer = scene.HasDeathmatchTimer;
            v.HasPauseProfileMenu = scene.HasPauseProfileMenu;
            v.HasSplitHudOwnership = scene.HasSplitHudOwnership;

            bool common = v.RequiredTextOk &&
                v.VisiblePixels > Math.Max(8500, v.Width * v.Height / 45) &&
                v.TextQuads >= 8 &&
                v.QuadCount >= scene.MinQuads &&
                v.VertexCount == v.QuadCount * 6 &&
                v.BufferUploads == 1;

            bool sceneOk = true;
            if (frame.Kind == DeadSignalOpenGlHudOverlaySceneKind.GameplayFeedback) sceneOk = v.HasCrosshair && v.HasHitMarker && v.HasKillMarker && v.HasDamageIndicator && v.HasLowHealthPrompt && v.HasReloadPrompt && v.HasXpBar && v.HasMiniMap && v.HasWaveBanner;
            else if (frame.Kind == DeadSignalOpenGlHudOverlaySceneKind.ColditzHealWave) sceneOk = v.HasCrosshair && v.HasDamageIndicator && v.HasLowHealthPrompt && v.HasHealPrompt && v.HasXpBar && v.HasMiniMap && v.HasWaveBanner;
            else if (frame.Kind == DeadSignalOpenGlHudOverlaySceneKind.MapScoreboard) sceneOk = v.HasFullMap && v.HasScoreboard && v.HasDeathmatchTimer;
            else if (frame.Kind == DeadSignalOpenGlHudOverlaySceneKind.PauseProfileMenu) sceneOk = v.HasPauseProfileMenu;
            else if (frame.Kind == DeadSignalOpenGlHudOverlaySceneKind.SplitScreenOwnership) sceneOk = v.HasSplitHudOwnership && v.HasHitMarker && v.HasKillMarker && v.HasReloadPrompt && v.HasHealPrompt && v.HasMiniMap;
            v.Passed = common && sceneOk;
            return v;
        }

        private static int CountVisibleUiPixels(Bitmap bitmap)
        {
            int count = 0;
            for (int y = 0; y < bitmap.Height; y += 2)
            {
                for (int x = 0; x < bitmap.Width; x += 2)
                {
                    Color c = bitmap.GetPixel(x, y);
                    if (c.R > 92 || c.G > 92 || c.B > 92) count += 4;
                }
            }
            return count;
        }

        private static Form BuildForm(string title, int width, int height)
        {
            Form form = new Form();
            form.Text = title;
            form.StartPosition = FormStartPosition.CenterScreen;
            form.ClientSize = new Size(width, height);
            form.BackColor = Color.Black;
            form.FormBorderStyle = FormBorderStyle.FixedSingle;
            form.MaximizeBox = false;
            form.MinimizeBox = false;
            return form;
        }

        private static void WriteReport(string reportPath, string buildName, List<DeadSignalOpenGlProductionHudValidation> validations, DeadSignalOpenGlProductionHudCoverage coverage, DeadSignalOpenGlStatus status, bool passed, Exception failure)
        {
            using (StreamWriter writer = new StreamWriter(reportPath, false))
            {
                writer.WriteLine("# Dead Signal Production OpenGL HUD And Feedback Probe");
                writer.WriteLine();
                writer.WriteLine("Build: `" + buildName + "`");
                writer.WriteLine("Date UTC: `" + DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture) + "`");
                writer.WriteLine("Result: `" + (passed ? "passed" : "failed") + "`");
                writer.WriteLine();
                writer.WriteLine("This Prompt 10 probe promotes gameplay HUD and feedback overlays toward the playable OpenGL renderer. It validates health, armor, ammo, points, XP, magicka/heal feedback, wave banners, hit markers, kill markers, damage indicators, minimap, full map, scoreboard, deathmatch timer, reload prompts, controller/keyboard button prompts, pause/profile menu readability, split-screen ownership, and a fullscreen readability smoke capture.");
                writer.WriteLine();
                writer.WriteLine("## Captures");
                writer.WriteLine();
                writer.WriteLine("| Capture | Scene | Fullscreen | UI pixels | Text | Quads | Vertices | Uploads | Required flags | GPU ms | Result |");
                writer.WriteLine("|---|---|---|---:|---:|---:|---:|---:|---|---:|---|");
                for (int i = 0; i < validations.Count; i++)
                {
                    DeadSignalOpenGlProductionHudValidation item = validations[i];
                    DeadSignalOpenGlHudOverlayValidation v = item.Validation;
                    writer.WriteLine("| `" + Path.GetFileName(v.CapturePath) + "` | `" +
                        item.Kind.ToString() + "` | " +
                        (item.FullscreenSmoke ? "yes" : "no") + " | " +
                        v.VisiblePixels.ToString(CultureInfo.InvariantCulture) + " | " +
                        v.TextQuads.ToString(CultureInfo.InvariantCulture) + " | " +
                        v.QuadCount.ToString(CultureInfo.InvariantCulture) + " | " +
                        v.VertexCount.ToString(CultureInfo.InvariantCulture) + " | " +
                        v.BufferUploads.ToString(CultureInfo.InvariantCulture) + " | " +
                        RequiredFlagSummary(v) + " | " +
                        v.GpuMs.ToString("0.00", CultureInfo.InvariantCulture) + " | " +
                        (v.Passed ? "pass" : "fail") + " |");
                }
                writer.WriteLine();
                writer.WriteLine("## Coverage");
                writer.WriteLine();
                writer.WriteLine("- Captures passed: `" + coverage.PassedCaptures.ToString(CultureInfo.InvariantCulture) + "/" + coverage.Captures.ToString(CultureInfo.InvariantCulture) + "`");
                writer.WriteLine("- Gameplay captures: `" + coverage.GameplayCaptures.ToString(CultureInfo.InvariantCulture) + "`");
                writer.WriteLine("- Split-screen captures: `" + coverage.SplitCaptures.ToString(CultureInfo.InvariantCulture) + "`");
                writer.WriteLine("- Fullscreen readability captures: `" + coverage.FullscreenCaptures.ToString(CultureInfo.InvariantCulture) + "`");
                writer.WriteLine("- Total UI pixels: `" + coverage.TotalVisiblePixels.ToString(CultureInfo.InvariantCulture) + "`");
                writer.WriteLine("- Total text quads: `" + coverage.TotalTextQuads.ToString(CultureInfo.InvariantCulture) + "`");
                writer.WriteLine("- Total quads/vertices/uploads: `" + coverage.TotalQuads.ToString(CultureInfo.InvariantCulture) + "/" + coverage.TotalVertices.ToString(CultureInfo.InvariantCulture) + "/" + coverage.TotalBufferUploads.ToString(CultureInfo.InvariantCulture) + "`");
                writer.WriteLine("- Max GPU ms: `" + coverage.MaxGpuMs.ToString("0.00", CultureInfo.InvariantCulture) + "`");
                writer.WriteLine("- Required coverage flags: `" + CoverageFlags(coverage) + "`");
                writer.WriteLine("- Function loader ready: `" + status.FunctionLoaderReady.ToString(CultureInfo.InvariantCulture) + "`");
                if (failure != null)
                {
                    writer.WriteLine();
                    writer.WriteLine("## Failure");
                    writer.WriteLine();
                    writer.WriteLine("```");
                    writer.WriteLine(failure.ToString());
                    writer.WriteLine("```");
                }
                writer.WriteLine();
                writer.WriteLine("## Result");
                writer.WriteLine();
                writer.WriteLine(passed ? "Prompt 10 HUD overlay production gate passed." : "Prompt 10 HUD overlay production gate failed.");
            }
        }

        private static string CoverageFlags(DeadSignalOpenGlProductionHudCoverage c)
        {
            List<string> names = new List<string>();
            if (c.HasCrosshair) names.Add("crosshair");
            if (c.HasHitMarker) names.Add("hit");
            if (c.HasKillMarker) names.Add("kill");
            if (c.HasDamageIndicator) names.Add("damage");
            if (c.HasLowHealthPrompt) names.Add("low-health");
            if (c.HasHealPrompt) names.Add("heal");
            if (c.HasReloadPrompt) names.Add("reload");
            if (c.HasXpBar) names.Add("xp");
            if (c.HasMiniMap) names.Add("minimap");
            if (c.HasFullMap) names.Add("full-map");
            if (c.HasScoreboard) names.Add("scoreboard");
            if (c.HasWaveBanner) names.Add("wave");
            if (c.HasDeathmatchTimer) names.Add("timer");
            if (c.HasPauseProfileMenu) names.Add("menu");
            if (c.HasSplitHudOwnership) names.Add("split");
            return names.Count == 0 ? "none" : string.Join(", ", names.ToArray());
        }

        private static string RequiredFlagSummary(DeadSignalOpenGlHudOverlayValidation v)
        {
            List<string> names = new List<string>();
            if (v.HasCrosshair) names.Add("crosshair");
            if (v.HasHitMarker) names.Add("hit");
            if (v.HasKillMarker) names.Add("kill");
            if (v.HasDamageIndicator) names.Add("damage");
            if (v.HasLowHealthPrompt) names.Add("low-health");
            if (v.HasHealPrompt) names.Add("heal");
            if (v.HasReloadPrompt) names.Add("reload");
            if (v.HasXpBar) names.Add("xp");
            if (v.HasMiniMap) names.Add("minimap");
            if (v.HasFullMap) names.Add("full-map");
            if (v.HasScoreboard) names.Add("scoreboard");
            if (v.HasWaveBanner) names.Add("wave");
            if (v.HasDeathmatchTimer) names.Add("timer");
            if (v.HasPauseProfileMenu) names.Add("menu");
            if (v.HasSplitHudOwnership) names.Add("split");
            return names.Count == 0 ? "none" : string.Join(", ", names.ToArray());
        }

        private static string SafeName(string value)
        {
            foreach (char c in Path.GetInvalidFileNameChars()) value = value.Replace(c, '_');
            return value.Replace(' ', '_');
        }
    }
}
