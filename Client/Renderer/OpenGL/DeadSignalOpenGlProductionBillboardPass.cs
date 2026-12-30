using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Windows.Forms;

namespace DeadSignalNative
{
    internal sealed class DeadSignalOpenGlProductionBillboardCoverage
    {
        public int Captures;
        public int PassedCaptures;
        public int SplitCaptures;
        public int MapsCovered;
        public int VisibleSprites;
        public int OccludedSprites;
        public int VisibleEnemies;
        public int VisibleWallBuys;
        public int VisibleCardSkins;
        public int UnsafeSourceFrames;
        public int CardSkinLeakPixels;

        public bool Passed
        {
            get
            {
                return Captures >= 4 &&
                    PassedCaptures == Captures &&
                    SplitCaptures >= 2 &&
                    MapsCovered >= 2 &&
                    VisibleSprites >= 36 &&
                    OccludedSprites >= 4 &&
                    VisibleEnemies >= 12 &&
                    VisibleWallBuys >= 6 &&
                    VisibleCardSkins >= 6 &&
                    UnsafeSourceFrames == 0 &&
                    CardSkinLeakPixels == 0;
            }
        }
    }

    internal static class DeadSignalOpenGlProductionBillboardProbe
    {
        public static void Run(string buildName)
        {
            string cleanBuild = string.IsNullOrWhiteSpace(buildName) ? "Client" : buildName.Trim();
            string root = AppDomain.CurrentDomain.BaseDirectory;
            string stamp = DateTime.UtcNow.ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture);
            string outputDir = Path.Combine(root, "diagnostics", "ogl_prod_billboards", "billboards_" + SafeName(cleanBuild) + "_" + stamp);
            Directory.CreateDirectory(outputDir);

            NativeContent bunker = NativeContent.Load("bunker");
            NativeContent colditz = NativeContent.Load("colditz");
            List<DeadSignalOpenGlBillboardValidation> validations = new List<DeadSignalOpenGlBillboardValidation>();
            DeadSignalOpenGlStatus finalStatus = new DeadSignalOpenGlStatus();
            Exception failure = null;

            using (Form form = BuildForm(cleanBuild + " Production OpenGL Billboards", 960, 540))
            using (DeadSignalOpenGlBillboardPassControl control = new DeadSignalOpenGlBillboardPassControl())
            {
                control.Dock = DockStyle.Fill;
                control.VSync = true;
                form.Controls.Add(control);
                form.Shown += delegate
                {
                    try
                    {
                        using (Bitmap atlas = control.SaveAtlasCopy())
                        {
                            if (atlas != null) atlas.Save(Path.Combine(outputDir, "production_billboard_atlas.png"), ImageFormat.Png);
                        }
                        DeadSignalOpenGlBillboardFrame warmup = control.CaptureFrame(bunker, false, false);
                        if (warmup != null) warmup.Dispose();
                        validations.Add(Capture(outputDir, control, bunker, false, false, "bunker_billboards"));
                        validations.Add(Capture(outputDir, control, colditz, true, false, "colditz_billboards"));
                        form.ClientSize = new Size(1280, 720);
                        Application.DoEvents();
                        validations.Add(Capture(outputDir, control, bunker, false, true, "bunker_split_billboards"));
                        validations.Add(Capture(outputDir, control, colditz, true, true, "colditz_split_billboards"));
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

            DeadSignalOpenGlProductionBillboardCoverage coverage = BuildCoverage(validations);
            string reportPath = Path.Combine(outputDir, "production_billboard_report.md");
            bool passed = failure == null && finalStatus.FunctionLoaderReady && coverage.Passed;
            WriteReport(reportPath, cleanBuild, validations, coverage, finalStatus, passed, failure);

            if (!passed)
            {
                if (failure != null) throw new InvalidOperationException("Production OpenGL billboard probe failed. Report: " + reportPath, failure);
                throw new InvalidOperationException("Production OpenGL billboard validation failed. Report: " + reportPath);
            }

            Console.WriteLine("Production OpenGL billboard probe passed.");
            Console.WriteLine("Report: " + reportPath);
            Console.WriteLine("Captures: " + validations.Count.ToString(CultureInfo.InvariantCulture));
        }

        private static DeadSignalOpenGlBillboardValidation Capture(string outputDir, DeadSignalOpenGlBillboardPassControl control, NativeContent content, bool colditz, bool split, string label)
        {
            DateTime start = DateTime.UtcNow;
            DeadSignalOpenGlBillboardFrame frame = control.CaptureFrame(content, colditz, split);
            double ms = Math.Max(0.0, (DateTime.UtcNow - start).TotalMilliseconds);
            string capturePath = Path.Combine(outputDir, label + "_gl.png");
            frame.Frame.Save(capturePath, ImageFormat.Png);
            DeadSignalOpenGlBillboardValidation validation = DeadSignalOpenGlBillboardValidation.FromFrame(capturePath, frame, ms);
            frame.Dispose();
            return validation;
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

        private static DeadSignalOpenGlProductionBillboardCoverage BuildCoverage(List<DeadSignalOpenGlBillboardValidation> validations)
        {
            DeadSignalOpenGlProductionBillboardCoverage coverage = new DeadSignalOpenGlProductionBillboardCoverage();
            bool bunker = false;
            bool colditz = false;
            coverage.Captures = validations == null ? 0 : validations.Count;
            if (validations == null) return coverage;
            for (int i = 0; i < validations.Count; i++)
            {
                DeadSignalOpenGlBillboardValidation v = validations[i];
                if (v == null) continue;
                if (v.Passed) coverage.PassedCaptures++;
                if (v.Split) coverage.SplitCaptures++;
                if (string.Equals(v.MapId, "bunker", StringComparison.OrdinalIgnoreCase)) bunker = true;
                if (string.Equals(v.MapId, "colditz", StringComparison.OrdinalIgnoreCase)) colditz = true;
                coverage.VisibleSprites += v.SpriteQuads;
                coverage.OccludedSprites += v.OccludedSprites;
                coverage.VisibleEnemies += v.VisibleEnemies;
                coverage.VisibleWallBuys += v.VisibleWallBuys;
                coverage.VisibleCardSkins += v.VisibleCardSkins;
                coverage.UnsafeSourceFrames += v.UnsafeSourceFrames;
                coverage.CardSkinLeakPixels += v.CardSkinLeakPixels;
            }
            coverage.MapsCovered = (bunker ? 1 : 0) + (colditz ? 1 : 0);
            return coverage;
        }

        private static void WriteReport(string reportPath, string buildName, List<DeadSignalOpenGlBillboardValidation> validations, DeadSignalOpenGlProductionBillboardCoverage coverage, DeadSignalOpenGlStatus status, bool passed, Exception failure)
        {
            using (StreamWriter writer = new StreamWriter(reportPath, false))
            {
                writer.WriteLine("# Dead Signal Production OpenGL Billboard Probe");
                writer.WriteLine();
                writer.WriteLine("Build: `" + buildName + "`");
                writer.WriteLine("Date UTC: `" + DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture) + "`");
                writer.WriteLine("Result: `" + (passed ? "passed" : "failed") + "`");
                writer.WriteLine();
                writer.WriteLine("This Prompt 8 probe promotes sprites and billboards toward the playable OpenGL renderer. It renders enemies, players, corpses, pickups, dropped weapons, wall buys, and hit markers through the custom shader/VBO batch path, then validates distance scaling, wall occlusion, exact third-person sprite slicing, generated gun-only card skins, and split-screen hit-marker ownership.");
                writer.WriteLine();
                writer.WriteLine("## Captures");
                writer.WriteLine();
                writer.WriteLine("| Capture | Map | Split | Sprites | Walls | Occluded | Wall buys | Enemies | Card skins | Crop safety | Skin mask | Distance scale | Sort | Split markers | Chroma | White box | GL ms | Uploads | Result |");
                writer.WriteLine("|---|---|---|---:|---:|---:|---:|---:|---:|---|---|---|---|---|---:|---:|---:|---:|---|");
                for (int i = 0; i < validations.Count; i++)
                {
                    DeadSignalOpenGlBillboardValidation v = validations[i];
                    writer.WriteLine("| `" + Path.GetFileName(v.CapturePath) + "` | `" + v.MapId + "` | " +
                        (v.Split ? "yes" : "no") + " | " +
                        v.SpriteQuads.ToString(CultureInfo.InvariantCulture) + " | " +
                        v.WallQuads.ToString(CultureInfo.InvariantCulture) + " | " +
                        v.OccludedSprites.ToString(CultureInfo.InvariantCulture) + " | " +
                        v.VisibleWallBuys.ToString(CultureInfo.InvariantCulture) + " | " +
                        v.VisibleEnemies.ToString(CultureInfo.InvariantCulture) + " | " +
                        v.VisibleCardSkins.ToString(CultureInfo.InvariantCulture) + " | " +
                        (v.CropSafetyOk ? "pass" : "fail " + v.UnsafeSourceFrames.ToString(CultureInfo.InvariantCulture) + "/" + v.SourceFrameCount.ToString(CultureInfo.InvariantCulture)) + " | " +
                        (v.CardSkinMaskOk ? "pass" : "fail changed=" + v.CardSkinChangedPixels.ToString(CultureInfo.InvariantCulture) + " leaks=" + v.CardSkinLeakPixels.ToString(CultureInfo.InvariantCulture)) + " | " +
                        (v.DistanceScaleOk ? "pass" : "fail") + " | " +
                        (v.SortOrderOk ? "pass" : "fail") + " | " +
                        (v.SplitMarkerOwnershipOk ? "pass" : "n/a") + " | " +
                        v.ChromaPixels.ToString(CultureInfo.InvariantCulture) + " | " +
                        v.WhiteBoxPixels.ToString(CultureInfo.InvariantCulture) + " | " +
                        v.GlMs.ToString("0.00", CultureInfo.InvariantCulture) + " | " +
                        v.BufferUploads.ToString(CultureInfo.InvariantCulture) + " | " +
                        (v.Passed ? "pass" : "fail") + " |");
                }
                writer.WriteLine();
                writer.WriteLine("## Coverage");
                writer.WriteLine();
                writer.WriteLine("- Captures passed: `" + coverage.PassedCaptures.ToString(CultureInfo.InvariantCulture) + "/" + coverage.Captures.ToString(CultureInfo.InvariantCulture) + "`");
                writer.WriteLine("- Maps covered: `" + coverage.MapsCovered.ToString(CultureInfo.InvariantCulture) + "`");
                writer.WriteLine("- Split-screen captures: `" + coverage.SplitCaptures.ToString(CultureInfo.InvariantCulture) + "`");
                writer.WriteLine("- Visible sprite quads: `" + coverage.VisibleSprites.ToString(CultureInfo.InvariantCulture) + "`");
                writer.WriteLine("- Occluded sprites: `" + coverage.OccludedSprites.ToString(CultureInfo.InvariantCulture) + "`");
                writer.WriteLine("- Visible enemies: `" + coverage.VisibleEnemies.ToString(CultureInfo.InvariantCulture) + "`");
                writer.WriteLine("- Visible wall buys: `" + coverage.VisibleWallBuys.ToString(CultureInfo.InvariantCulture) + "`");
                writer.WriteLine("- Visible card skins: `" + coverage.VisibleCardSkins.ToString(CultureInfo.InvariantCulture) + "`");
                writer.WriteLine("- Unsafe source frames: `" + coverage.UnsafeSourceFrames.ToString(CultureInfo.InvariantCulture) + "`");
                writer.WriteLine("- Card skin leak pixels: `" + coverage.CardSkinLeakPixels.ToString(CultureInfo.InvariantCulture) + "`");
                writer.WriteLine("- Coverage result: `" + (coverage.Passed ? "pass" : "fail") + "`");
                writer.WriteLine();
                writer.WriteLine("## OpenGL");
                writer.WriteLine();
                writer.WriteLine("- Renderer: `" + status.Renderer + "`");
                writer.WriteLine("- Version: `" + status.Version + "`");
                writer.WriteLine("- Function loader ready: `" + (status.FunctionLoaderReady ? "yes" : "no") + "`");
                writer.WriteLine("- Optional functions loaded: `" + status.OptionalFunctionsLoaded.ToString(CultureInfo.InvariantCulture) + "`");
                writer.WriteLine("- Optional functions missing: `" + status.OptionalFunctionsMissing.ToString(CultureInfo.InvariantCulture) + "`");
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
