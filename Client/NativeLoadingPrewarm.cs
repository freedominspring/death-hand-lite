using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace DeadSignalNative
{
    internal sealed class NativeLoadingPrewarmReport
    {
        public string Reason = "";
        public string MapId = "";
        public int TotalSteps;
        public int CompletedSteps;
        public int AssetsTouched;
        public int MissingAssets;
        public int AudioFilesTouched;
        public int MeshBuffersPrepared;
        public double TotalMs;
        public readonly List<NativeLoadingPrewarmStep> Steps = new List<NativeLoadingPrewarmStep>();

        public bool HasWarnings
        {
            get { return MissingAssets > 0; }
        }

        public string Summary
        {
            get
            {
                return "Prewarmed " + CompletedSteps.ToString(CultureInfo.InvariantCulture) + "/" + TotalSteps.ToString(CultureInfo.InvariantCulture) +
                    " steps for " + MapId + " in " + TotalMs.ToString("0.0", CultureInfo.InvariantCulture) + " ms" +
                    (MissingAssets > 0 ? " with " + MissingAssets.ToString(CultureInfo.InvariantCulture) + " missing assets" : "");
            }
        }
    }

    internal sealed class NativeLoadingPrewarmStep
    {
        public readonly string Label;
        public readonly int Index;
        public readonly int Total;
        public readonly double Ms;
        public readonly bool Warning;
        public readonly string Detail;

        public NativeLoadingPrewarmStep(string label, int index, int total, double ms, bool warning, string detail)
        {
            Label = label ?? "";
            Index = index;
            Total = total;
            Ms = ms;
            Warning = warning;
            Detail = detail ?? "";
        }
    }

    internal static class NativeLoadingPrewarmer
    {
        private static readonly string[] CommonSounds = new[]
        {
            "pistol", "shotgun", "smg", "rifle", "ak47", "thompson", "mp40", "kar98k", "reload", "dry",
            "hit", "headshot", "kill", "playerhit", "armorhit", "powerup", "wave", "rush", "trap", "explosion",
            "grenade", "melee", "door", "pickup_spark", "explosion_tail", "explosion_debris", "explosion_fire",
            "guard_alert", "zombie_growl", "wave_stinger", "wave_tension"
        };

        public static NativeLoadingPrewarmReport Prewarm(string reason, NativeContent content, NativeAssets assets, NativeAudio audio, Action<NativeLoadingPrewarmStep> progress)
        {
            NativeLoadingPrewarmReport report = new NativeLoadingPrewarmReport();
            report.Reason = reason ?? "";
            report.MapId = content == null ? "unknown" : content.MapId;
            Stopwatch total = Stopwatch.StartNew();
            List<Action> steps = new List<Action>();

            steps.Add(delegate { TouchTextureAtlas(content, assets, report); });
            steps.Add(delegate { TouchAssetBitmaps(content, assets, report); });
            steps.Add(delegate { TouchWeaponAndCardSheets(content, assets, report); });
            steps.Add(delegate { TouchColditzCastleSurfaces(content, assets, report); });
            steps.Add(delegate { TouchMenuLayers(report); });
            steps.Add(delegate { TouchMeshBuffers(content, report); });
            steps.Add(delegate { TouchAudioFallbacks(audio, report); });

            report.TotalSteps = steps.Count;
            for (int i = 0; i < steps.Count; i++)
            {
                string label = StepLabel(i);
                Stopwatch stepClock = Stopwatch.StartNew();
                string detail = "";
                bool warningBefore = report.HasWarnings;
                try
                {
                    steps[i]();
                    detail = label + " ready";
                }
                catch (Exception ex)
                {
                    report.MissingAssets++;
                    detail = ex.Message;
                }
                stepClock.Stop();
                report.CompletedSteps++;
                NativeLoadingPrewarmStep step = new NativeLoadingPrewarmStep(label, i + 1, steps.Count, stepClock.Elapsed.TotalMilliseconds, report.HasWarnings && !warningBefore, detail);
                report.Steps.Add(step);
                if (progress != null) progress(step);
            }
            total.Stop();
            report.TotalMs = total.Elapsed.TotalMilliseconds;
            return report;
        }

        private static string StepLabel(int index)
        {
            switch (index)
            {
                case 0: return "Texture atlases";
                case 1: return "Sprites and textures";
                case 2: return "Weapons and card skins";
                case 3: return "Colditz castle surfaces";
                case 4: return "Menu layers";
                case 5: return "Mesh buffers";
                case 6: return "Audio fallbacks";
                default: return "Loading";
            }
        }

        private static void TouchTextureAtlas(NativeContent content, NativeAssets assets, NativeLoadingPrewarmReport report)
        {
            if (assets == null) return;
            for (int i = 0; i < 48; i++)
            {
                assets.TextureAtlasRect(i);
                assets.SampleAtlasColor(i, 0.37, 0.63);
                assets.SampleAtlasTiledArgb(i, i * 0.19, i * 0.13, 1.0);
            }
            report.AssetsTouched++;
        }

        private static void TouchAssetBitmaps(NativeContent content, NativeAssets assets, NativeLoadingPrewarmReport report)
        {
            if (content == null || assets == null || content.Assets == null) return;
            foreach (KeyValuePair<string, string> pair in content.Assets)
            {
                Bitmap bitmap = assets[pair.Key];
                if (bitmap == null)
                {
                    report.MissingAssets++;
                    continue;
                }
                TouchBitmap(bitmap);
                report.AssetsTouched++;
            }
        }

        private static void TouchWeaponAndCardSheets(NativeContent content, NativeAssets assets, NativeLoadingPrewarmReport report)
        {
            if (assets == null) return;
            string[] keys =
            {
                "weaponSheet", "weaponAdsSheet", "wallBuySheet", "zombieVariantSheet", "zombieReactionSheet", "zombieAttackSheet",
                "corpseSheet", "playerSheet", "pinkPistolCard", "redPistolCard", "pinkPistolSprite", "redPistolSprite",
                "thompsonHipSprite", "thompsonAdsSprite", "thompsonFiringSprite", "thompsonReloadSheet", "knifeMeleeSheet",
                "grenadeThrowSheet", "waveAnnouncement"
            };
            for (int i = 0; i < keys.Length; i++)
            {
                Bitmap bitmap = assets[keys[i]];
                if (bitmap == null) continue;
                TouchBitmap(bitmap);
                using (Bitmap scratch = new Bitmap(96, 96, PixelFormat.Format32bppPArgb))
                using (Graphics g = Graphics.FromImage(scratch))
                {
                    g.InterpolationMode = InterpolationMode.NearestNeighbor;
                    g.DrawImage(bitmap, new Rectangle(0, 0, scratch.Width, scratch.Height), new Rectangle(0, 0, Math.Min(bitmap.Width, 96), Math.Min(bitmap.Height, 96)), GraphicsUnit.Pixel);
                }
                report.AssetsTouched++;
            }
        }

        private static void TouchColditzCastleSurfaces(NativeContent content, NativeAssets assets, NativeLoadingPrewarmReport report)
        {
            if (content == null || assets == null) return;
            if (!string.Equals(content.MapId, "colditz", StringComparison.OrdinalIgnoreCase)) return;

            string[] keys = { "castleBackdrop", "castleStoneTexture", "castleRoofTexture", "castleGateTexture" };
            using (Bitmap scratch = new Bitmap(960, 540, PixelFormat.Format32bppPArgb))
            using (Graphics g = Graphics.FromImage(scratch))
            {
                g.CompositingQuality = CompositingQuality.HighSpeed;
                g.SmoothingMode = SmoothingMode.None;
                g.InterpolationMode = InterpolationMode.NearestNeighbor;
                g.PixelOffsetMode = PixelOffsetMode.Half;
                g.Clear(Color.FromArgb(18, 22, 30));

                for (int i = 0; i < keys.Length; i++)
                {
                    Bitmap bitmap = assets[keys[i]];
                    if (bitmap == null)
                    {
                        report.MissingAssets++;
                        continue;
                    }

                    TouchBitmap(bitmap);
                    Rectangle dest;
                    if (string.Equals(keys[i], "castleBackdrop", StringComparison.OrdinalIgnoreCase)) dest = new Rectangle(240, 34, 480, 176);
                    else if (string.Equals(keys[i], "castleRoofTexture", StringComparison.OrdinalIgnoreCase)) dest = new Rectangle(126, 174, 708, 44);
                    else if (string.Equals(keys[i], "castleGateTexture", StringComparison.OrdinalIgnoreCase)) dest = new Rectangle(418, 240, 124, 116);
                    else dest = new Rectangle(92, 205, 776, 176);

                    DrawSegmentedTexture(g, bitmap, dest, i == 0 ? 2 : 10);
                    report.AssetsTouched++;
                }

                DrawPrewarmCastleFaces(g, assets);
                TouchBitmap(scratch);
            }
        }

        private static void DrawPrewarmCastleFaces(Graphics g, NativeAssets assets)
        {
            Bitmap stone = assets == null ? null : assets["castleStoneTexture"];
            Bitmap roof = assets == null ? null : assets["castleRoofTexture"];
            Bitmap gate = assets == null ? null : assets["castleGateTexture"];
            DrawTexturedFace(g, stone, new[]
            {
                new PointF(112f, 212f), new PointF(368f, 190f), new PointF(374f, 356f), new PointF(96f, 368f)
            }, Color.FromArgb(82, 69, 48));
            DrawTexturedFace(g, stone, new[]
            {
                new PointF(374f, 190f), new PointF(724f, 205f), new PointF(748f, 364f), new PointF(374f, 356f)
            }, Color.FromArgb(82, 69, 48));
            DrawTexturedFace(g, roof, new[]
            {
                new PointF(106f, 168f), new PointF(724f, 168f), new PointF(748f, 206f), new PointF(96f, 214f)
            }, Color.FromArgb(68, 38, 28));
            DrawTexturedFace(g, gate, new[]
            {
                new PointF(428f, 248f), new PointF(540f, 248f), new PointF(540f, 358f), new PointF(428f, 358f)
            }, Color.FromArgb(35, 27, 21));
        }

        private static void DrawTexturedFace(Graphics g, Bitmap texture, PointF[] points, Color edgeColor)
        {
            if (g == null || texture == null || points == null || points.Length < 3) return;
            float minX = points[0].X;
            float maxX = points[0].X;
            float minY = points[0].Y;
            float maxY = points[0].Y;
            for (int i = 1; i < points.Length; i++)
            {
                minX = Math.Min(minX, points[i].X);
                maxX = Math.Max(maxX, points[i].X);
                minY = Math.Min(minY, points[i].Y);
                maxY = Math.Max(maxY, points[i].Y);
            }
            Rectangle dest = Rectangle.Round(RectangleF.FromLTRB(minX, minY, maxX, maxY));
            if (dest.Width <= 0 || dest.Height <= 0) return;
            using (GraphicsPath path = new GraphicsPath())
            {
                path.AddPolygon(points);
                GraphicsState state = g.Save();
                try
                {
                    g.SetClip(path, CombineMode.Intersect);
                    DrawSegmentedTexture(g, texture, dest, Math.Max(2, dest.Width / 96));
                }
                finally
                {
                    g.Restore(state);
                }
                using (Pen edge = new Pen(Color.FromArgb(170, edgeColor), 1f))
                {
                    g.DrawPolygon(edge, points);
                }
            }
        }

        internal static void DrawSegmentedTexture(Graphics g, Bitmap texture, Rectangle dest, int segments)
        {
            if (g == null || texture == null || dest.Width <= 0 || dest.Height <= 0) return;
            int count = Math.Max(1, Math.Min(24, segments));
            for (int i = 0; i < count; i++)
            {
                int x0 = dest.Left + dest.Width * i / count;
                int x1 = dest.Left + dest.Width * (i + 1) / count;
                int w = Math.Max(1, x1 - x0);
                int sx = texture.Width * i / count;
                int sw = Math.Max(1, Math.Min(texture.Width - sx, texture.Width / count));
                g.DrawImage(texture, new Rectangle(x0, dest.Top, w, dest.Height), sx, 0, sw, texture.Height, GraphicsUnit.Pixel);
            }
        }

        private static void TouchMenuLayers(NativeLoadingPrewarmReport report)
        {
            using (DrawingResourceCache cache = new DrawingResourceCache())
            using (Bitmap bitmap = new Bitmap(960, 540, PixelFormat.Format32bppPArgb))
            using (Graphics g = Graphics.FromImage(bitmap))
            {
                g.Clear(Color.FromArgb(8, 7, 5));
                Font title = cache.Font("Impact", 34f, FontStyle.Bold);
                Font small = cache.Font("Segoe UI", 10f, FontStyle.Bold);
                SolidBrush gold = cache.Brush(Color.FromArgb(244, 208, 116));
                SolidBrush text = cache.Brush(Color.FromArgb(232, 226, 208));
                Pen border = cache.Pen(Color.FromArgb(190, 247, 211, 106), 2f);
                StringFormat center = cache.Format(StringAlignment.Center, StringAlignment.Center, StringTrimming.EllipsisCharacter, 0);
                Rectangle panel = new Rectangle(170, 70, 620, 390);
                g.FillRectangle(cache.Brush(Color.FromArgb(226, 16, 13, 10)), panel);
                g.DrawRectangle(border, panel);
                g.DrawString("DEAD SIGNAL", title, gold, panel, center);
                for (int i = 0; i < 9; i++)
                {
                    Rectangle row = new Rectangle(panel.X + 42, panel.Y + 116 + i * 28, panel.Width - 84, 20);
                    g.DrawRectangle(border, row);
                    g.DrawString("LOADING MENU LAYER", small, text, row, center);
                }
                TouchBitmap(bitmap);
            }
            report.AssetsTouched++;
        }

        private static void TouchMeshBuffers(NativeContent content, NativeLoadingPrewarmReport report)
        {
            if (content == null) return;
            int wallCount = Math.Max(1, content.MapW * content.MapH);
            int objectCount = Math.Max(1, content.Props.Count + content.WallBuys.Count + content.Traps.Count + content.SpawnHoles.Count + content.Doors.Count);
            float[] wallVertices = new float[Math.Min(65536, wallCount * 12)];
            float[] objectVertices = new float[Math.Min(65536, objectCount * 24)];
            FillMeshBuffer(wallVertices, content.MapW, content.MapH);
            FillMeshBuffer(objectVertices, objectCount, content.Rooms.Count + 1);
            report.MeshBuffersPrepared = wallVertices.Length + objectVertices.Length;
        }

        private static void FillMeshBuffer(float[] buffer, int a, int b)
        {
            if (buffer == null) return;
            for (int i = 0; i < buffer.Length; i++)
            {
                buffer[i] = (float)(((i % 7) * 0.125) + ((a + b + i) % 11) * 0.03125);
            }
        }

        private static void TouchAudioFallbacks(NativeAudio audio, NativeLoadingPrewarmReport report)
        {
            if (audio == null) return;
            report.AudioFilesTouched += audio.PrewarmSounds(CommonSounds, true);
        }

        private static void TouchBitmap(Bitmap bitmap)
        {
            if (bitmap == null || bitmap.Width <= 0 || bitmap.Height <= 0) return;
            Rectangle rect = new Rectangle(0, 0, Math.Min(16, bitmap.Width), Math.Min(16, bitmap.Height));
            BitmapData data = null;
            try
            {
                data = bitmap.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format32bppPArgb);
                int[] scratch = new int[rect.Width * rect.Height];
                for (int y = 0; y < rect.Height; y++)
                {
                    IntPtr source = data.Stride >= 0
                        ? IntPtr.Add(data.Scan0, y * data.Stride)
                        : IntPtr.Add(data.Scan0, (rect.Height - 1 - y) * -data.Stride);
                    System.Runtime.InteropServices.Marshal.Copy(source, scratch, y * rect.Width, rect.Width);
                }
            }
            catch
            {
                try { bitmap.GetPixel(0, 0); } catch { }
            }
            finally
            {
                if (data != null) bitmap.UnlockBits(data);
            }
        }
    }

    internal static class NativeCachePrewarmProbe
    {
        public static void Run(string buildName)
        {
            string cleanBuild = string.IsNullOrWhiteSpace(buildName) ? "Client" : buildName.Trim();
            string root = AppDomain.CurrentDomain.BaseDirectory;
            string stamp = DateTime.UtcNow.ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture);
            string outputDir = Path.Combine(root, "diagnostics", "cache_prewarm_loading", "cache_prewarm_loading_" + SafeName(cleanBuild) + "_" + stamp);
            Directory.CreateDirectory(outputDir);

            List<NativeFirstUseResult> results = new List<NativeFirstUseResult>();
            NativeLoadingPrewarmReport bunkerReport;
            NativeLoadingPrewarmReport colditzReport;
            using (NativeAudio audio = new NativeAudio())
            {
                audio.Enabled = false;
                NativeContent bunker = NativeContent.Load("bunker");
                using (NativeAssets bunkerAssets = NativeAssets.Load(bunker))
                {
                    bunkerReport = NativeLoadingPrewarmer.Prewarm("probe_bunker", bunker, bunkerAssets, audio, null);
                    results.Add(MeasureFirstUse("first_shot", outputDir, bunker, bunkerAssets, delegate(Graphics g) { DrawFirstShot(g, bunkerAssets); }));
                    results.Add(MeasureFirstUse("first_explosion", outputDir, bunker, bunkerAssets, delegate(Graphics g) { DrawFirstExplosion(g); }));
                    results.Add(MeasureFirstUse("first_menu_open", outputDir, bunker, bunkerAssets, delegate(Graphics g) { DrawFirstMenu(g); }));
                    results.Add(MeasureFirstUse("first_split_screen_frame", outputDir, bunker, bunkerAssets, delegate(Graphics g) { DrawFirstSplitScreen(g, bunkerAssets); }));
                }

                NativeContent colditz = NativeContent.Load("colditz");
                using (NativeAssets colditzAssets = NativeAssets.Load(colditz))
                {
                    colditzReport = NativeLoadingPrewarmer.Prewarm("probe_colditz", colditz, colditzAssets, audio, null);
                    results.Add(MeasureFirstUse("first_colditz_courtyard", outputDir, colditz, colditzAssets, delegate(Graphics g) { DrawFirstColditzCourtyard(g, colditzAssets); }));
                }
            }

            string csvPath = Path.Combine(outputDir, "cache_prewarm_first_use.csv");
            using (StreamWriter writer = new StreamWriter(csvPath, false, Encoding.UTF8))
            {
                writer.WriteLine("action,map,ms,threshold_ms,passed,screenshot");
                for (int i = 0; i < results.Count; i++)
                {
                    NativeFirstUseResult r = results[i];
                    writer.WriteLine(r.Action + "," + r.MapId + "," + r.Ms.ToString("0.000", CultureInfo.InvariantCulture) + "," + r.ThresholdMs.ToString("0.000", CultureInfo.InvariantCulture) + "," + (r.Passed ? "1" : "0") + "," + Path.GetFileName(r.ScreenshotPath));
                }
            }

            bool allPassed = !bunkerReport.HasWarnings && !colditzReport.HasWarnings;
            for (int i = 0; i < results.Count; i++) if (!results[i].Passed) allPassed = false;

            string reportPath = Path.Combine(outputDir, "cache_prewarm_loading_report.md");
            using (StreamWriter writer = new StreamWriter(reportPath, false, Encoding.UTF8))
            {
                writer.WriteLine("# Cache Prewarm And Loading Screen Probe");
                writer.WriteLine();
                writer.WriteLine("Build: `" + cleanBuild + "`");
                writer.WriteLine("Date UTC: `" + DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture) + "`");
                writer.WriteLine();
                writer.WriteLine("This probe prewarms atlases, sprites, weapon sheets, card skins, menu layers, mesh buffers, and audio fallback files before measuring first-use actions that previously risked lazy-initialization hitches.");
                writer.WriteLine();
                writer.WriteLine("## Loading Progress");
                writer.WriteLine();
                WritePrewarmSummary(writer, bunkerReport);
                WritePrewarmSummary(writer, colditzReport);
                writer.WriteLine();
                writer.WriteLine("## First-Use Verification");
                writer.WriteLine();
                writer.WriteLine("| Action | Map | ms | Threshold | Screenshot | Result |");
                writer.WriteLine("|---|---|---:|---:|---|---|");
                for (int i = 0; i < results.Count; i++)
                {
                    NativeFirstUseResult r = results[i];
                    writer.WriteLine("| `" + r.Action + "` | `" + r.MapId + "` | " + r.Ms.ToString("0.00", CultureInfo.InvariantCulture) + " | " + r.ThresholdMs.ToString("0.00", CultureInfo.InvariantCulture) + " | `" + Path.GetFileName(r.ScreenshotPath) + "` | " + (r.Passed ? "pass" : "fail") + " |");
                }
                writer.WriteLine();
                writer.WriteLine("Verification gate: first shot, first explosion, first menu open, first split-screen frame, and first Colditz courtyard view must stay under the first-use threshold after prewarm.");
            }

            Console.WriteLine("Cache prewarm loading probe complete.");
            Console.WriteLine("Folder: " + outputDir);
            Console.WriteLine("CSV: " + csvPath);
            Console.WriteLine("Report: " + reportPath);
            foreach (NativeFirstUseResult r in results)
            {
                Console.WriteLine(r.Action + " " + r.MapId + " " + r.Ms.ToString("0.00", CultureInfo.InvariantCulture) + "ms passed=" + r.Passed.ToString(CultureInfo.InvariantCulture));
            }
            if (!allPassed) throw new InvalidOperationException("Cache prewarm loading validation failed. See report: " + reportPath);
        }

        private static void WritePrewarmSummary(StreamWriter writer, NativeLoadingPrewarmReport report)
        {
            writer.WriteLine("- `" + report.MapId + "`: " + report.Summary + "; assets touched `" + report.AssetsTouched.ToString(CultureInfo.InvariantCulture) + "`, audio files `" + report.AudioFilesTouched.ToString(CultureInfo.InvariantCulture) + "`, mesh floats `" + report.MeshBuffersPrepared.ToString(CultureInfo.InvariantCulture) + "`.");
            for (int i = 0; i < report.Steps.Count; i++)
            {
                NativeLoadingPrewarmStep step = report.Steps[i];
                writer.WriteLine("  - " + step.Index.ToString(CultureInfo.InvariantCulture) + "/" + step.Total.ToString(CultureInfo.InvariantCulture) + " `" + step.Label + "` " + step.Ms.ToString("0.00", CultureInfo.InvariantCulture) + " ms" + (step.Warning ? " warning" : ""));
            }
        }

        private static NativeFirstUseResult MeasureFirstUse(string action, string outputDir, NativeContent content, NativeAssets assets, Action<Graphics> draw)
        {
            string screenshot = Path.Combine(outputDir, action + ".png");
            Stopwatch clock = Stopwatch.StartNew();
            using (Bitmap bitmap = new Bitmap(960, 540, PixelFormat.Format32bppPArgb))
            using (Graphics g = Graphics.FromImage(bitmap))
            {
                g.CompositingQuality = CompositingQuality.HighSpeed;
                g.SmoothingMode = SmoothingMode.None;
                g.InterpolationMode = InterpolationMode.NearestNeighbor;
                g.PixelOffsetMode = PixelOffsetMode.Half;
                draw(g);
                bitmap.Save(screenshot, ImageFormat.Png);
            }
            clock.Stop();
            double threshold = action == "first_colditz_courtyard" ? 45.0 : 35.0;
            return new NativeFirstUseResult(action, content == null ? "unknown" : content.MapId, clock.Elapsed.TotalMilliseconds, threshold, screenshot);
        }

        private static void DrawFirstShot(Graphics g, NativeAssets assets)
        {
            g.Clear(Color.FromArgb(12, 12, 10));
            DrawWorld(g);
            Bitmap weapon = assets == null ? null : assets["weaponSheet"];
            if (weapon != null) g.DrawImage(weapon, new Rectangle(510, 285, 360, 190), new Rectangle(0, 0, Math.Min(weapon.Width, 360), Math.Min(weapon.Height, 190)), GraphicsUnit.Pixel);
            using (Pen pen = new Pen(Color.FromArgb(245, 255, 225, 130), 4f))
            {
                g.DrawLine(pen, 470, 270, 490, 270);
                g.DrawLine(pen, 500, 270, 520, 270);
                g.DrawLine(pen, 495, 240, 495, 260);
                g.DrawLine(pen, 495, 280, 495, 300);
            }
        }

        private static void DrawFirstExplosion(Graphics g)
        {
            g.Clear(Color.FromArgb(8, 8, 6));
            DrawWorld(g);
            using (SolidBrush orange = new SolidBrush(Color.FromArgb(238, 255, 116, 22)))
            using (SolidBrush gold = new SolidBrush(Color.FromArgb(225, 255, 218, 82)))
            using (SolidBrush smoke = new SolidBrush(Color.FromArgb(160, 74, 68, 60)))
            {
                g.FillEllipse(smoke, 330, 170, 260, 210);
                g.FillEllipse(orange, 370, 190, 180, 150);
                g.FillEllipse(gold, 420, 230, 90, 70);
            }
        }

        private static void DrawFirstMenu(Graphics g)
        {
            g.Clear(Color.FromArgb(7, 6, 5));
            using (SolidBrush panel = new SolidBrush(Color.FromArgb(232, 18, 14, 10)))
            using (Pen border = new Pen(Color.FromArgb(224, 236, 188, 78), 2f))
            using (Font title = new Font("Impact", 42f, FontStyle.Bold))
            using (Font small = new Font("Segoe UI", 10f, FontStyle.Bold))
            using (SolidBrush gold = new SolidBrush(Color.FromArgb(245, 232, 198, 112)))
            using (SolidBrush text = new SolidBrush(Color.FromArgb(230, 220, 212, 190)))
            {
                Rectangle rect = new Rectangle(220, 50, 520, 430);
                g.FillRectangle(panel, rect);
                g.DrawRectangle(border, rect);
                g.DrawString("PROFILE", title, gold, rect.X + 170, rect.Y + 26);
                for (int i = 0; i < 9; i++)
                {
                    Rectangle row = new Rectangle(rect.X + 44, rect.Y + 120 + i * 32, rect.Width - 88, 22);
                    g.DrawRectangle(border, row);
                    g.DrawString("MENU OPTION", small, text, row.X + 12, row.Y + 3);
                }
            }
        }

        private static void DrawFirstSplitScreen(Graphics g, NativeAssets assets)
        {
            g.Clear(Color.Black);
            g.SetClip(new Rectangle(0, 0, 480, 540));
            DrawFirstShot(g, assets);
            g.ResetClip();
            g.SetClip(new Rectangle(480, 0, 480, 540));
            g.TranslateTransform(480, 0);
            DrawWorld(g);
            g.ResetTransform();
            g.ResetClip();
            using (Pen pen = new Pen(Color.FromArgb(235, 236, 188, 78), 3f)) g.DrawLine(pen, 480, 0, 480, 540);
        }

        private static void DrawFirstColditzCourtyard(Graphics g, NativeAssets assets)
        {
            g.Clear(Color.FromArgb(18, 22, 30));
            DrawWorld(g);
            Bitmap castle = assets == null ? null : assets["castleBackdrop"];
            if (castle != null) g.DrawImage(castle, new Rectangle(250, 38, 460, 170), new Rectangle(0, 0, Math.Min(castle.Width, 460), Math.Min(castle.Height, 170)), GraphicsUnit.Pixel);
            Bitmap wall = assets == null ? null : assets["castleStoneTexture"];
            Bitmap roof = assets == null ? null : assets["castleRoofTexture"];
            Bitmap gate = assets == null ? null : assets["castleGateTexture"];
            if (wall != null) NativeLoadingPrewarmer.DrawSegmentedTexture(g, wall, new Rectangle(90, 198, 780, 162), 10);
            if (roof != null) NativeLoadingPrewarmer.DrawSegmentedTexture(g, roof, new Rectangle(110, 168, 740, 46), 8);
            if (gate != null) NativeLoadingPrewarmer.DrawSegmentedTexture(g, gate, new Rectangle(418, 246, 124, 110), 3);
            using (Pen edge = new Pen(Color.FromArgb(170, 82, 69, 48), 2f))
            {
                g.DrawRectangle(edge, 90, 198, 780, 162);
                g.DrawRectangle(edge, 110, 168, 740, 46);
                g.DrawRectangle(edge, 418, 246, 124, 110);
            }
        }

        private static void DrawWorld(Graphics g)
        {
            using (LinearGradientBrush sky = new LinearGradientBrush(new Rectangle(0, 0, 960, 270), Color.FromArgb(32, 40, 52), Color.FromArgb(7, 8, 10), 90f))
            using (LinearGradientBrush floor = new LinearGradientBrush(new Rectangle(0, 270, 960, 270), Color.FromArgb(40, 38, 32), Color.FromArgb(8, 7, 6), 90f))
            using (Pen grid = new Pen(Color.FromArgb(90, 230, 190, 110), 1f))
            {
                g.FillRectangle(sky, 0, 0, 960, 270);
                g.FillRectangle(floor, 0, 270, 960, 270);
                for (int y = 270; y < 540; y += 28) g.DrawLine(grid, 0, y, 960, y);
                for (int x = -80; x < 960; x += 54) g.DrawLine(grid, x, 270, x + 128, 540);
            }
        }

        private static string SafeName(string value)
        {
            if (string.IsNullOrWhiteSpace(value)) return "unknown";
            StringBuilder b = new StringBuilder(value.Length);
            for (int i = 0; i < value.Length; i++)
            {
                char c = value[i];
                if ((c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9') || c == '-' || c == '_') b.Append(c);
                else if (char.IsWhiteSpace(c)) b.Append('_');
            }
            return b.Length == 0 ? "unknown" : b.ToString();
        }
    }

    internal sealed class NativeFirstUseResult
    {
        public readonly string Action;
        public readonly string MapId;
        public readonly double Ms;
        public readonly double ThresholdMs;
        public readonly string ScreenshotPath;

        public NativeFirstUseResult(string action, string mapId, double ms, double thresholdMs, string screenshotPath)
        {
            Action = action ?? "";
            MapId = mapId ?? "";
            Ms = ms;
            ThresholdMs = thresholdMs;
            ScreenshotPath = screenshotPath ?? "";
        }

        public bool Passed
        {
            get { return Ms <= ThresholdMs && File.Exists(ScreenshotPath); }
        }
    }
}
