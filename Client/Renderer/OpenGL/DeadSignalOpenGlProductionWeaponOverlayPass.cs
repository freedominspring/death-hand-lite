using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Windows.Forms;

namespace DeadSignalNative
{
    internal sealed class DeadSignalOpenGlProductionWeaponValidation
    {
        public readonly string Label;
        public readonly string MapId;
        public readonly bool SplitScreen;
        public readonly GpuWeaponProbeScenario Scenario;
        public readonly GpuWeaponValidation Validation;

        public DeadSignalOpenGlProductionWeaponValidation(string label, string mapId, bool splitScreen, GpuWeaponProbeScenario scenario, GpuWeaponValidation validation)
        {
            Label = label ?? "";
            MapId = mapId ?? "";
            SplitScreen = splitScreen;
            Scenario = scenario;
            Validation = validation ?? new GpuWeaponValidation();
        }
    }

    internal sealed class DeadSignalOpenGlProductionWeaponCoverage
    {
        public int Captures;
        public int PassedCaptures;
        public int MapsCovered;
        public int SplitCaptures;
        public int TotalFrames;
        public int AdsChecks;
        public int TotalBadBackgroundPixels;
        public int CardSkinCaptures;
        public int OutOfAmmoPromptCaptures;
        public int ActionCaptures;
        public int TotalQuads;
        public int TotalVertices;
        public int TotalBufferUploads;
        public double MaxAdsError;
        public bool RequiredArtOk = true;
        public bool CardSkinOk = true;
        public bool HasMelee;
        public bool HasGrenade;
        public bool HasAmulet;

        public bool Passed
        {
            get
            {
                return Captures >= 5 &&
                    PassedCaptures == Captures &&
                    MapsCovered >= 2 &&
                    SplitCaptures >= 1 &&
                    TotalFrames >= 53 &&
                    AdsChecks >= 16 &&
                    TotalBadBackgroundPixels <= Captures * 160 &&
                    CardSkinCaptures >= 1 &&
                    OutOfAmmoPromptCaptures >= 2 &&
                    ActionCaptures >= 1 &&
                    TotalQuads >= TotalFrames + 40 &&
                    TotalVertices == TotalQuads * 6 &&
                    TotalBufferUploads == Captures &&
                    MaxAdsError <= 0.75 &&
                    RequiredArtOk &&
                    CardSkinOk &&
                    HasMelee &&
                    HasGrenade &&
                    HasAmulet;
            }
        }
    }

    internal static class DeadSignalOpenGlProductionWeaponOverlayProbe
    {
        public static void Run(string buildName)
        {
            string cleanBuild = string.IsNullOrWhiteSpace(buildName) ? "Client" : buildName.Trim();
            string root = AppDomain.CurrentDomain.BaseDirectory;
            string stamp = DateTime.UtcNow.ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture);
            string outputDir = Path.Combine(root, "diagnostics", "ogl_prod_weapons", "weapons_" + SafeName(cleanBuild) + "_" + stamp);
            Directory.CreateDirectory(outputDir);

            List<DeadSignalOpenGlProductionWeaponValidation> validations = new List<DeadSignalOpenGlProductionWeaponValidation>();
            DeadSignalOpenGlStatus finalStatus = new DeadSignalOpenGlStatus();
            Exception failure = null;

            using (Form form = BuildForm(cleanBuild + " Production OpenGL First-Person Weapons", 1280, 720))
            using (DeadSignalOpenGlWeaponOverlayProbeControl control = new DeadSignalOpenGlWeaponOverlayProbeControl())
            {
                control.Dock = DockStyle.Fill;
                control.VSync = true;
                form.Controls.Add(control);
                form.Shown += delegate
                {
                    try
                    {
                        DeadSignalOpenGlWeaponOverlayFrame warmup = control.CaptureFrame(GpuWeaponProbeScenario.BunkerAdsAndSkins);
                        if (warmup != null && warmup.Frame != null) warmup.Frame.Dispose();

                        validations.Add(Capture(outputDir, control, GpuWeaponProbeScenario.BunkerHipReloadSprint, "bunker", false, "01_bunker_hip_fire_reload_sprint"));
                        validations.Add(Capture(outputDir, control, GpuWeaponProbeScenario.BunkerAdsAndSkins, "bunker", false, "02_bunker_ads_card_skins_reload_prompt"));
                        validations.Add(Capture(outputDir, control, GpuWeaponProbeScenario.ColditzWeapons, "colditz", false, "03_colditz_ww2_weapons_thompson_ads"));
                        validations.Add(Capture(outputDir, control, GpuWeaponProbeScenario.Actions, "shared", false, "04_held_items_knife_grenade_amulet"));
                        validations.Add(Capture(outputDir, control, GpuWeaponProbeScenario.SplitScreenOverlays, "mixed", true, "05_splitscreen_player_specific_weapons"));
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

            DeadSignalOpenGlProductionWeaponCoverage coverage = BuildCoverage(validations);
            string reportPath = Path.Combine(outputDir, "production_weapon_overlay_report.md");
            bool passed = failure == null && finalStatus.FunctionLoaderReady && coverage.Passed;
            WriteReport(reportPath, cleanBuild, validations, coverage, finalStatus, passed, failure);

            if (!passed)
            {
                if (failure != null) throw new InvalidOperationException("Production OpenGL weapon overlay probe failed. Report: " + reportPath, failure);
                throw new InvalidOperationException("Production OpenGL weapon overlay validation failed. Report: " + reportPath);
            }

            Console.WriteLine("Production OpenGL weapon overlay probe passed.");
            Console.WriteLine("Report: " + reportPath);
            Console.WriteLine("Captures: " + validations.Count.ToString(CultureInfo.InvariantCulture));
        }

        private static DeadSignalOpenGlProductionWeaponValidation Capture(string outputDir, DeadSignalOpenGlWeaponOverlayProbeControl control, GpuWeaponProbeScenario scenario, string mapId, bool split, string label)
        {
            DateTime start = DateTime.UtcNow;
            DeadSignalOpenGlWeaponOverlayFrame frame = control.CaptureFrame(scenario);
            double ms = Math.Max(0.0, (DateTime.UtcNow - start).TotalMilliseconds);
            string capturePath = Path.Combine(outputDir, label + "_gl.png");
            frame.Frame.Save(capturePath, ImageFormat.Png);
            GpuWeaponValidation validation = frame.Scene.Validation;
            GpuWeaponPassControl.FinalizeValidation(validation, frame.Frame, capturePath, ms);
            validation.QuadCount = frame.QuadCount;
            validation.VertexCount = frame.VertexCount;
            validation.BufferUploads = frame.BufferUploads;
            validation.HasMelee = frame.Scene.HasMelee;
            validation.HasGrenade = frame.Scene.HasGrenade;
            validation.HasAmulet = frame.Scene.HasAmulet;
            validation.HasOutOfAmmoPrompt = frame.Scene.HasOutOfAmmoPrompt;
            validation.HasSplitView = frame.Scene.HasSplitView;
            validation.HasCardSkin = frame.Scene.HasCardSkin;
            validation.Passed = validation.Passed &&
                validation.QuadCount >= validation.RenderedFrames + 8 &&
                validation.VertexCount == validation.QuadCount * 6 &&
                validation.BufferUploads == 1;
            if (scenario == GpuWeaponProbeScenario.Actions) validation.Passed = validation.Passed && validation.HasMelee && validation.HasGrenade && validation.HasAmulet;
            if (scenario == GpuWeaponProbeScenario.BunkerAdsAndSkins) validation.Passed = validation.Passed && validation.HasCardSkin && validation.HasOutOfAmmoPrompt;
            if (scenario == GpuWeaponProbeScenario.SplitScreenOverlays) validation.Passed = validation.Passed && validation.HasSplitView && validation.HasOutOfAmmoPrompt;
            frame.Frame.Dispose();
            return new DeadSignalOpenGlProductionWeaponValidation(label, mapId, split, scenario, validation);
        }

        private static DeadSignalOpenGlProductionWeaponCoverage BuildCoverage(List<DeadSignalOpenGlProductionWeaponValidation> validations)
        {
            DeadSignalOpenGlProductionWeaponCoverage coverage = new DeadSignalOpenGlProductionWeaponCoverage();
            bool bunker = false;
            bool colditz = false;
            coverage.Captures = validations == null ? 0 : validations.Count;
            if (validations == null) return coverage;
            for (int i = 0; i < validations.Count; i++)
            {
                DeadSignalOpenGlProductionWeaponValidation item = validations[i];
                if (item == null || item.Validation == null) continue;
                GpuWeaponValidation v = item.Validation;
                if (v.Passed) coverage.PassedCaptures++;
                if (item.SplitScreen) coverage.SplitCaptures++;
                if (string.Equals(item.MapId, "bunker", StringComparison.OrdinalIgnoreCase)) bunker = true;
                if (string.Equals(item.MapId, "colditz", StringComparison.OrdinalIgnoreCase)) colditz = true;
                coverage.TotalFrames += v.RenderedFrames;
                coverage.AdsChecks += v.AdsChecks;
                coverage.TotalBadBackgroundPixels += v.BadBackgroundPixels;
                coverage.TotalQuads += v.QuadCount;
                coverage.TotalVertices += v.VertexCount;
                coverage.TotalBufferUploads += v.BufferUploads;
                if (v.MaxAdsError > coverage.MaxAdsError) coverage.MaxAdsError = v.MaxAdsError;
                if (v.HasCardSkin) coverage.CardSkinCaptures++;
                if (v.HasOutOfAmmoPrompt) coverage.OutOfAmmoPromptCaptures++;
                if (v.HasMelee || v.HasGrenade || v.HasAmulet) coverage.ActionCaptures++;
                if (!v.RequiredArtOk) coverage.RequiredArtOk = false;
                if (!v.CardSkinOk) coverage.CardSkinOk = false;
                coverage.HasMelee = coverage.HasMelee || v.HasMelee;
                coverage.HasGrenade = coverage.HasGrenade || v.HasGrenade;
                coverage.HasAmulet = coverage.HasAmulet || v.HasAmulet;
            }
            coverage.MapsCovered = (bunker ? 1 : 0) + (colditz ? 1 : 0);
            return coverage;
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

        private static void WriteReport(string reportPath, string buildName, List<DeadSignalOpenGlProductionWeaponValidation> validations, DeadSignalOpenGlProductionWeaponCoverage coverage, DeadSignalOpenGlStatus status, bool passed, Exception failure)
        {
            using (StreamWriter writer = new StreamWriter(reportPath, false))
            {
                writer.WriteLine("# Dead Signal Production OpenGL First-Person Weapon Probe");
                writer.WriteLine();
                writer.WriteLine("Build: `" + buildName + "`");
                writer.WriteLine("Date UTC: `" + DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture) + "`");
                writer.WriteLine("Result: `" + (passed ? "passed" : "failed") + "`");
                writer.WriteLine();
                writer.WriteLine("This Prompt 9 probe promotes first-person weapons and held items toward the playable OpenGL renderer. It renders Bunker and Colditz weapon atlas art through the shader/VBO overlay path, then validates hip-fire, ADS shot-center alignment, recoil/sprint/reload poses, Thompson staging, melee, grenade, amulet healing, split-screen ownership, card-skin masks, and no chroma/white background leaks.");
                writer.WriteLine();
                writer.WriteLine("## Captures");
                writer.WriteLine();
                writer.WriteLine("| Capture | Map | Split | Scenario | Frames | ADS | Max ADS error | Quads | Vertices | Uploads | Card skin | Prompt | Melee | Grenade | Amulet | Required art | Bad bg | GL ms | Result |");
                writer.WriteLine("|---|---|---|---|---:|---:|---:|---:|---:|---:|---|---|---|---|---|---|---:|---:|---|");
                for (int i = 0; i < validations.Count; i++)
                {
                    DeadSignalOpenGlProductionWeaponValidation item = validations[i];
                    GpuWeaponValidation v = item.Validation;
                    writer.WriteLine("| `" + Path.GetFileName(v.CapturePath) + "` | `" + item.MapId + "` | " +
                        (item.SplitScreen ? "yes" : "no") + " | `" +
                        item.Scenario.ToString() + "` | " +
                        v.RenderedFrames.ToString(CultureInfo.InvariantCulture) + " | " +
                        v.AdsChecks.ToString(CultureInfo.InvariantCulture) + " | " +
                        v.MaxAdsError.ToString("0.000", CultureInfo.InvariantCulture) + " | " +
                        v.QuadCount.ToString(CultureInfo.InvariantCulture) + " | " +
                        v.VertexCount.ToString(CultureInfo.InvariantCulture) + " | " +
                        v.BufferUploads.ToString(CultureInfo.InvariantCulture) + " | " +
                        (v.HasCardSkin ? (v.CardSkinOk ? "pass" : "fail") : "n/a") + " | " +
                        (v.HasOutOfAmmoPrompt ? "yes" : "no") + " | " +
                        (v.HasMelee ? "yes" : "no") + " | " +
                        (v.HasGrenade ? "yes" : "no") + " | " +
                        (v.HasAmulet ? "yes" : "no") + " | " +
                        (v.RequiredArtOk ? "pass" : "fail") + " | " +
                        v.BadBackgroundPixels.ToString(CultureInfo.InvariantCulture) + " | " +
                        v.GpuMs.ToString("0.00", CultureInfo.InvariantCulture) + " | " +
                        (v.Passed ? "pass" : "fail") + " |");
                }
                writer.WriteLine();
                writer.WriteLine("## Coverage");
                writer.WriteLine();
                writer.WriteLine("- Captures passed: `" + coverage.PassedCaptures.ToString(CultureInfo.InvariantCulture) + "/" + coverage.Captures.ToString(CultureInfo.InvariantCulture) + "`");
                writer.WriteLine("- Maps covered: `" + coverage.MapsCovered.ToString(CultureInfo.InvariantCulture) + "`");
                writer.WriteLine("- Split-screen captures: `" + coverage.SplitCaptures.ToString(CultureInfo.InvariantCulture) + "`");
                writer.WriteLine("- Rendered first-person frames: `" + coverage.TotalFrames.ToString(CultureInfo.InvariantCulture) + "`");
                writer.WriteLine("- ADS shot-center checks: `" + coverage.AdsChecks.ToString(CultureInfo.InvariantCulture) + "`");
                writer.WriteLine("- Maximum ADS error: `" + coverage.MaxAdsError.ToString("0.000", CultureInfo.InvariantCulture) + "`");
                writer.WriteLine("- Total bad background pixels: `" + coverage.TotalBadBackgroundPixels.ToString(CultureInfo.InvariantCulture) + "`");
                writer.WriteLine("- Card-skin captures: `" + coverage.CardSkinCaptures.ToString(CultureInfo.InvariantCulture) + "`");
                writer.WriteLine("- Out-of-ammo prompt captures: `" + coverage.OutOfAmmoPromptCaptures.ToString(CultureInfo.InvariantCulture) + "`");
                writer.WriteLine("- Action captures: `" + coverage.ActionCaptures.ToString(CultureInfo.InvariantCulture) + "`");
                writer.WriteLine("- Quads/vertices/uploads: `" + coverage.TotalQuads.ToString(CultureInfo.InvariantCulture) + "/" + coverage.TotalVertices.ToString(CultureInfo.InvariantCulture) + "/" + coverage.TotalBufferUploads.ToString(CultureInfo.InvariantCulture) + "`");
                writer.WriteLine("- Melee/grenade/amulet: `" + (coverage.HasMelee ? "yes" : "no") + "/" + (coverage.HasGrenade ? "yes" : "no") + "/" + (coverage.HasAmulet ? "yes" : "no") + "`");
                writer.WriteLine("- Coverage result: `" + (coverage.Passed ? "pass" : "fail") + "`");
                writer.WriteLine();
                writer.WriteLine("## OpenGL");
                writer.WriteLine();
                writer.WriteLine("- Renderer: `" + status.Renderer + "`");
                writer.WriteLine("- Version: `" + status.Version + "`");
                writer.WriteLine("- Function loader ready: `" + (status.FunctionLoaderReady ? "yes" : "no") + "`");
                writer.WriteLine("- Optional functions loaded: `" + status.OptionalFunctionsLoaded.ToString(CultureInfo.InvariantCulture) + "`");
                writer.WriteLine("- Optional functions missing: `" + status.OptionalFunctionsMissing.ToString(CultureInfo.InvariantCulture) + "`");
                if (!string.IsNullOrWhiteSpace(status.LastGlError)) writer.WriteLine("- Last GL error check: `" + status.LastGlError.Replace("`", "'") + "`");
                if (!string.IsNullOrWhiteSpace(status.Error)) writer.WriteLine("- Last OpenGL error: `" + status.Error.Replace("`", "'") + "`");
                if (failure != null)
                {
                    writer.WriteLine();
                    writer.WriteLine("## Failure");
                    writer.WriteLine();
                    writer.WriteLine("```");
                    writer.WriteLine(failure.ToString());
                    writer.WriteLine("```");
                }
            }
        }

        private static string SafeName(string value)
        {
            foreach (char c in Path.GetInvalidFileNameChars()) value = value.Replace(c, '_');
            return value.Replace(' ', '_');
        }
    }
}
