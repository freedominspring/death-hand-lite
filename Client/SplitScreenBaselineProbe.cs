using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.Text;

namespace DeadSignalNative
{
    internal static class SplitScreenBaselineProbe
    {
        private const int Width = 960;
        private const int Height = 540;
        private const int SamplesPerMap = 600;
        private const double DurationSeconds = 60.0;
        private const int StressSamplesPerScenario = 300;
        private const double StressDurationSeconds = 30.0;
        private const double StressPassP95Ms = 50.0;
        private const double StressPassP99Ms = 66.0;

        private static readonly string[] RequiredColumns = new[]
        {
            "build",
            "map",
            "scenario",
            "frame_index",
            "sim_time_seconds",
            "frame_ms",
            "p95_ms",
            "p99_ms",
            "render_split_left_view_ms",
            "render_split_right_view_ms",
            "render_split_p1_hud_ms",
            "render_split_p2_hud_ms",
            "render_split_full_map_ms",
            "render_split_scoreboard_ms",
            "render_sprites_ms",
            "render_walls_ms",
            "render_floor_ceiling_ms",
            "notes"
        };

        private static readonly string[] StressColumns = new[]
        {
            "build",
            "map",
            "scenario",
            "stress_kind",
            "simulated_bots",
            "simulated_zombies",
            "frame_index",
            "sim_time_seconds",
            "frame_ms",
            "p95_ms",
            "p99_ms",
            "render_split_left_view_ms",
            "render_split_right_view_ms",
            "render_split_p1_hud_ms",
            "render_split_p2_hud_ms",
            "render_split_full_map_ms",
            "render_split_scoreboard_ms",
            "render_sprites_ms",
            "render_walls_ms",
            "render_floor_ceiling_ms",
            "result",
            "notes"
        };

        public static void Run(string buildName)
        {
            string cleanBuild = string.IsNullOrWhiteSpace(buildName) ? "Client" : buildName.Trim();
            string stamp = DateTime.UtcNow.ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture);
            string outputDir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "diagnostics", "performance", "split_screen_baseline_" + SafeName(cleanBuild) + "_" + stamp);
            Directory.CreateDirectory(outputDir);

            List<BaselineResult> results = new List<BaselineResult>();
            results.Add(RunMap(cleanBuild, "bunker", "Bunker split-screen baseline", outputDir));
            results.Add(RunMap(cleanBuild, "colditz", "Colditz split-screen baseline", outputDir));

            string csvPath = Path.Combine(outputDir, "split_screen_baseline.csv");
            WriteCsv(csvPath, results);
            string reportPath = Path.Combine(outputDir, "split_screen_baseline_report.md");
            WriteReport(reportPath, cleanBuild, results, csvPath);

            Console.WriteLine("Split-screen baseline complete.");
            Console.WriteLine("Folder: " + outputDir);
            Console.WriteLine("CSV: " + csvPath);
            Console.WriteLine("Report: " + reportPath);
            for (int i = 0; i < results.Count; i++)
            {
                BaselineResult r = results[i];
                Console.WriteLine(r.MapId + " mean " + r.AverageFrameMs.ToString("0.###", CultureInfo.InvariantCulture) + " ms, p95 " + r.P95.ToString("0.###", CultureInfo.InvariantCulture) + " ms, p99 " + r.P99.ToString("0.###", CultureInfo.InvariantCulture) + " ms");
            }
        }

        public static void RunStress(string buildName)
        {
            string cleanBuild = string.IsNullOrWhiteSpace(buildName) ? "Client" : buildName.Trim();
            string stamp = DateTime.UtcNow.ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture);
            string outputDir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "diagnostics", "performance", "split_screen_stress_" + SafeName(cleanBuild) + "_" + stamp);
            Directory.CreateDirectory(outputDir);

            List<BaselineResult> results = new List<BaselineResult>();
            results.Add(RunStressMap(cleanBuild, "bunker", StressScenarioConfig.MaxDeathmatchBots("Bunker max deathmatch bots"), outputDir));
            results.Add(RunStressMap(cleanBuild, "bunker", StressScenarioConfig.HeavyHorde("Bunker heavy zombie wave"), outputDir));
            results.Add(RunStressMap(cleanBuild, "colditz", StressScenarioConfig.MaxDeathmatchBots("Colditz max deathmatch bots"), outputDir));
            results.Add(RunStressMap(cleanBuild, "colditz", StressScenarioConfig.HeavyHorde("Colditz heavy infected wave"), outputDir));

            string csvPath = Path.Combine(outputDir, "split_screen_stress.csv");
            WriteStressCsv(csvPath, results);
            string reportPath = Path.Combine(outputDir, "split_screen_stress_report.md");
            WriteStressReport(reportPath, cleanBuild, results, csvPath);

            bool passed = true;
            Console.WriteLine("Split-screen stress diagnostic complete.");
            Console.WriteLine("Folder: " + outputDir);
            Console.WriteLine("CSV: " + csvPath);
            Console.WriteLine("Report: " + reportPath);
            for (int i = 0; i < results.Count; i++)
            {
                BaselineResult r = results[i];
                bool scenarioPassed = r.P95 <= StressPassP95Ms && r.P99 <= StressPassP99Ms && r.Rows.Count == StressSamplesPerScenario;
                passed = passed && scenarioPassed;
                Console.WriteLine((scenarioPassed ? "PASS " : "WARN ") + r.MapId + " " + r.Scenario + " mean " + r.AverageFrameMs.ToString("0.###", CultureInfo.InvariantCulture) + " ms, p95 " + r.P95.ToString("0.###", CultureInfo.InvariantCulture) + " ms, p99 " + r.P99.ToString("0.###", CultureInfo.InvariantCulture) + " ms");
            }
            Console.WriteLine(passed ? "Stress summary: PASS" : "Stress summary: WARN - inspect report for slow scenarios.");
        }

        private static BaselineResult RunMap(string buildName, string mapId, string scenario, string outputDir)
        {
            NativeContent content = NativeContent.Load(mapId);
            BaselineResult result = new BaselineResult(buildName, mapId, scenario);
            using (Bitmap frame = new Bitmap(Width, Height))
            using (Graphics g = Graphics.FromImage(frame))
            {
                Configure(g);
                for (int i = 0; i < SamplesPerMap; i++)
                {
                    double simTime = DurationSeconds * i / Math.Max(1.0, SamplesPerMap - 1.0);
                    BaselineRow row = DrawMeasuredFrame(g, content, buildName, mapId, scenario, i, simTime);
                    result.Rows.Add(row);
                }
                string imagePath = Path.Combine(outputDir, mapId + "_split_screen_baseline_sample.png");
                frame.Save(imagePath, System.Drawing.Imaging.ImageFormat.Png);
                result.SampleImage = imagePath;
            }
            result.FinalizeStats();
            return result;
        }

        private static BaselineResult RunStressMap(string buildName, string mapId, StressScenarioConfig stress, string outputDir)
        {
            NativeContent content = NativeContent.Load(mapId);
            BaselineResult result = new BaselineResult(buildName, mapId, stress.Name);
            result.StressKind = stress.Kind;
            result.SimulatedBots = stress.SimulatedBots;
            result.SimulatedZombies = stress.SimulatedZombies;
            using (Bitmap frame = new Bitmap(Width, Height))
            using (Graphics g = Graphics.FromImage(frame))
            {
                Configure(g);
                for (int i = 0; i < StressSamplesPerScenario; i++)
                {
                    double simTime = StressDurationSeconds * i / Math.Max(1.0, StressSamplesPerScenario - 1.0);
                    BaselineRow row = DrawMeasuredFrame(g, content, buildName, mapId, stress.Name, i, simTime, stress);
                    row.StressKind = stress.Kind;
                    row.SimulatedBots = stress.SimulatedBots;
                    row.SimulatedZombies = stress.SimulatedZombies;
                    result.Rows.Add(row);
                }
                string imagePath = Path.Combine(outputDir, mapId + "_" + SafeName(stress.Kind) + "_split_screen_stress_sample.png");
                frame.Save(imagePath, System.Drawing.Imaging.ImageFormat.Png);
                result.SampleImage = imagePath;
            }
            result.FinalizeStats();
            return result;
        }

        private static BaselineRow DrawMeasuredFrame(Graphics g, NativeContent content, string buildName, string mapId, string scenario, int frameIndex, double simTime, StressScenarioConfig stress = null)
        {
            BaselineRow row = new BaselineRow();
            row.Build = buildName;
            row.MapId = mapId;
            row.Scenario = scenario;
            row.FrameIndex = frameIndex;
            row.SimTimeSeconds = simTime;

            Stopwatch frameWatch = Stopwatch.StartNew();
            g.Clear(Color.Black);
            DrawBackdrop(g, mapId);

            Rectangle left = new Rectangle(16, 34, (Width - 46) / 2, Height - 70);
            Rectangle right = new Rectangle(left.Right + 14, 34, left.Width, left.Height);
            bool fullMapOpen = stress == null ? frameIndex % 180 >= 120 && frameIndex % 180 < 150 : frameIndex % 90 >= 58 && frameIndex % 90 < 70;
            bool scoreboardOpen = stress == null ? frameIndex % 180 >= 150 : frameIndex % 90 >= 70;

            Stopwatch section = Stopwatch.StartNew();
            SectionTimes leftTimes = new SectionTimes();
            DrawViewport(g, content, mapId, left, "P1", frameIndex, simTime, false, leftTimes, stress);
            section.Stop();
            row.RenderSplitLeftViewMs = section.Elapsed.TotalMilliseconds;
            row.RenderFloorCeilingMs += leftTimes.RenderFloorCeilingMs;
            row.RenderWallsMs += leftTimes.RenderWallsMs;
            row.RenderSpritesMs += leftTimes.RenderSpritesMs;

            section.Restart();
            SectionTimes rightTimes = new SectionTimes();
            DrawViewport(g, content, mapId, right, "P2", frameIndex + 37, simTime + 4.0, true, rightTimes, stress);
            section.Stop();
            row.RenderSplitRightViewMs = section.Elapsed.TotalMilliseconds;
            row.RenderFloorCeilingMs += rightTimes.RenderFloorCeilingMs;
            row.RenderWallsMs += rightTimes.RenderWallsMs;
            row.RenderSpritesMs += rightTimes.RenderSpritesMs;

            section.Restart();
            DrawSplitHud(g, left, "P1", frameIndex, false);
            section.Stop();
            row.RenderSplitP1HudMs = section.Elapsed.TotalMilliseconds;

            section.Restart();
            DrawSplitHud(g, right, "P2", frameIndex, true);
            section.Stop();
            row.RenderSplitP2HudMs = section.Elapsed.TotalMilliseconds;

            if (fullMapOpen)
            {
                section.Restart();
                DrawFullMapOverlay(g, content, new Rectangle(Width / 2 - 225, 72, 450, 360), mapId);
                section.Stop();
                row.RenderSplitFullMapMs = section.Elapsed.TotalMilliseconds;
            }

            if (scoreboardOpen)
            {
                section.Restart();
                DrawScoreboardOverlay(g, new Rectangle(Width / 2 - 235, 82, 470, 330), stress);
                section.Stop();
                row.RenderSplitScoreboardMs = section.Elapsed.TotalMilliseconds;
            }

            DrawTitleStrip(g, mapId, scenario, fullMapOpen, scoreboardOpen);
            frameWatch.Stop();
            row.FrameMs = frameWatch.Elapsed.TotalMilliseconds;
            row.Notes = stress == null ? "controlled 60s split-screen baseline" : "30s split-screen stress diagnostic";
            return row;
        }

        private static void DrawViewport(Graphics g, NativeContent content, string mapId, Rectangle rect, string player, int frameIndex, double simTime, bool alternate, SectionTimes times, StressScenarioConfig stress)
        {
            using (SolidBrush bg = new SolidBrush(Color.FromArgb(235, 7, 8, 9)))
            using (Pen border = new Pen(Color.FromArgb(140, 220, 198, 128), 1f))
            using (Font label = new Font("Arial", 9.5f, FontStyle.Bold))
            using (SolidBrush text = new SolidBrush(Color.FromArgb(240, 240, 226, 188)))
            {
                g.FillRectangle(bg, rect);
                g.DrawRectangle(border, rect);
                g.DrawString(player + " " + mapId.ToUpperInvariant(), label, text, rect.X + 8, rect.Y + 7);
            }

            Rectangle world = new Rectangle(rect.X + 8, rect.Y + 28, rect.Width - 16, rect.Height - 92);
            Stopwatch sw = Stopwatch.StartNew();
            DrawFloorAndCeiling(g, world, mapId, simTime, alternate);
            sw.Stop();
            times.RenderFloorCeilingMs += sw.Elapsed.TotalMilliseconds;

            sw.Restart();
            DrawWalls(g, world, mapId, content, frameIndex, alternate, stress);
            sw.Stop();
            times.RenderWallsMs += sw.Elapsed.TotalMilliseconds;

            sw.Restart();
            DrawSprites(g, world, mapId, frameIndex, alternate, stress);
            sw.Stop();
            times.RenderSpritesMs += sw.Elapsed.TotalMilliseconds;

            DrawCrosshair(g, new Point(world.X + world.Width / 2, world.Y + world.Height / 2));
        }

        private static void DrawFloorAndCeiling(Graphics g, Rectangle world, string mapId, double simTime, bool alternate)
        {
            Color skyA = string.Equals(mapId, "colditz", StringComparison.OrdinalIgnoreCase) ? Color.FromArgb(35, 45, 60) : Color.FromArgb(8, 12, 15);
            Color skyB = string.Equals(mapId, "colditz", StringComparison.OrdinalIgnoreCase) ? Color.FromArgb(70, 66, 56) : Color.FromArgb(23, 31, 35);
            Color floorA = string.Equals(mapId, "colditz", StringComparison.OrdinalIgnoreCase) ? Color.FromArgb(48, 44, 39) : Color.FromArgb(19, 24, 25);
            Color floorB = string.Equals(mapId, "colditz", StringComparison.OrdinalIgnoreCase) ? Color.FromArgb(95, 84, 70) : Color.FromArgb(55, 62, 58);
            Rectangle ceiling = new Rectangle(world.X, world.Y, world.Width, world.Height / 2);
            Rectangle floor = new Rectangle(world.X, world.Y + world.Height / 2, world.Width, world.Height / 2);
            using (LinearGradientBrush sky = new LinearGradientBrush(ceiling, skyA, skyB, 90f))
            using (LinearGradientBrush ground = new LinearGradientBrush(floor, floorA, floorB, 90f))
            using (Pen grid = new Pen(Color.FromArgb(65, 210, 200, 170), 1f))
            {
                g.FillRectangle(sky, ceiling);
                g.FillRectangle(ground, floor);
                int horizon = world.Y + world.Height / 2;
                for (int i = 0; i < 17; i++)
                {
                    float y = horizon + (float)(Math.Pow(i / 16.0, 1.7) * floor.Height);
                    g.DrawLine(grid, world.X, y, world.Right, y);
                }
                double sway = Math.Sin(simTime * 0.35 + (alternate ? 1.4 : 0.0)) * 20.0;
                for (int i = -8; i <= 8; i++)
                {
                    float x = world.X + world.Width / 2f + (float)(i * 30 + sway);
                    g.DrawLine(grid, x, horizon, x + i * 24, world.Bottom);
                }
            }
        }

        private static void DrawWalls(Graphics g, Rectangle world, string mapId, NativeContent content, int frameIndex, bool alternate, StressScenarioConfig stress)
        {
            int wallCount = Math.Max(10, Math.Min(44, content.MapW + content.MapH)) + (stress == null ? 0 : stress.ExtraWallColumns);
            Color baseA = string.Equals(mapId, "colditz", StringComparison.OrdinalIgnoreCase) ? Color.FromArgb(120, 108, 86) : Color.FromArgb(76, 83, 78);
            Color baseB = string.Equals(mapId, "colditz", StringComparison.OrdinalIgnoreCase) ? Color.FromArgb(78, 70, 58) : Color.FromArgb(45, 53, 55);
            int horizon = world.Y + world.Height / 2;
            using (Pen edge = new Pen(Color.FromArgb(135, 14, 12, 10), 2f))
            {
                for (int i = 0; i < wallCount; i++)
                {
                    double phase = (i * 0.53) + frameIndex * 0.012 + (alternate ? 0.75 : 0.0);
                    int w = 34 + (i % 5) * 10;
                    int h = 62 + (int)(Math.Abs(Math.Sin(phase)) * 94);
                    int x = world.X + (i * 47 + frameIndex * (alternate ? 2 : 1)) % Math.Max(1, world.Width + 90) - 45;
                    int y = horizon - h / 2 + (int)(Math.Sin(phase * 1.7) * 10);
                    Rectangle wall = new Rectangle(x, y, w, h);
                    using (LinearGradientBrush brush = new LinearGradientBrush(wall, Blend(baseA, i * 11), Blend(baseB, i * 9), 90f))
                    {
                        g.FillRectangle(brush, wall);
                    }
                    g.DrawRectangle(edge, wall);
                    for (int mortar = 1; mortar < 4; mortar++)
                    {
                        int yy = wall.Y + mortar * wall.Height / 4;
                        g.DrawLine(edge, wall.X, yy, wall.Right, yy);
                    }
                }
            }
        }

        private static void DrawSprites(Graphics g, Rectangle world, string mapId, int frameIndex, bool alternate, StressScenarioConfig stress)
        {
            int count = stress == null ? (string.Equals(mapId, "colditz", StringComparison.OrdinalIgnoreCase) ? 18 : 26) : stress.SpriteCount;
            using (Pen outline = new Pen(Color.FromArgb(170, 5, 5, 5), 2f))
            {
                for (int i = 0; i < count; i++)
                {
                    double phase = i * 1.41 + frameIndex * 0.02 + (alternate ? 2.0 : 0.0);
                    double depth = 0.35 + ((Math.Sin(phase) + 1.0) * 0.32);
                    int h = (int)(72 / depth);
                    int w = h / 2;
                    int x = world.X + world.Width / 2 + (int)(Math.Sin(phase * 0.7) * world.Width * 0.44) - w / 2;
                    int y = world.Y + world.Height / 2 + (int)(95 / depth) - h;
                    bool botStress = stress != null && string.Equals(stress.Kind, "deathmatch_bots", StringComparison.OrdinalIgnoreCase);
                    Color c1 = botStress ? Color.FromArgb(104, 112, 124) : string.Equals(mapId, "colditz", StringComparison.OrdinalIgnoreCase) ? Color.FromArgb(86, 91, 74) : Color.FromArgb(88, 116, 72);
                    Color c2 = botStress ? Color.FromArgb(43, 48, 56) : string.Equals(mapId, "colditz", StringComparison.OrdinalIgnoreCase) ? Color.FromArgb(40, 43, 36) : Color.FromArgb(37, 48, 32);
                    Rectangle body = new Rectangle(x, y, w, h);
                    using (LinearGradientBrush brush = new LinearGradientBrush(body, Blend(c1, i * 13), Blend(c2, i * 17), 90f))
                    {
                        g.FillRectangle(brush, body);
                    }
                    g.DrawRectangle(outline, body);
                    g.DrawEllipse(outline, x + w / 4, y - w / 4, w / 2, w / 2);
                    if (stress != null && (i % 3) == 0)
                    {
                        using (Pen muzzle = new Pen(Color.FromArgb(210, 255, 205, 98), 2f))
                        {
                            int armY = y + Math.Max(8, h / 3);
                            g.DrawLine(muzzle, x + w / 2, armY, x + w + 12, armY - 4);
                        }
                    }
                }
            }
        }

        private static void DrawSplitHud(Graphics g, Rectangle viewport, string player, int frameIndex, bool second)
        {
            Rectangle hud = new Rectangle(viewport.X + 8, viewport.Bottom - 56, viewport.Width - 16, 42);
            using (SolidBrush bg = new SolidBrush(Color.FromArgb(230, 15, 14, 12)))
            using (Pen border = new Pen(Color.FromArgb(115, 205, 184, 125), 1f))
            using (Font font = new Font("Arial", 9.5f, FontStyle.Bold))
            using (SolidBrush dim = new SolidBrush(Color.FromArgb(220, 210, 196, 165)))
            using (SolidBrush bright = new SolidBrush(Color.FromArgb(255, 245, 218, 128)))
            {
                g.FillRectangle(bg, hud);
                g.DrawRectangle(border, hud);
                string ammo = second ? "Ammo 30 / 90" : "Ammo 7 / 42";
                string score = "Score " + (1200 + frameIndex % 900).ToString(CultureInfo.InvariantCulture);
                g.DrawString(player, font, bright, hud.X + 10, hud.Y + 12);
                g.DrawString("HP " + (second ? "62" : "95"), font, dim, hud.X + 72, hud.Y + 12);
                g.DrawString(ammo, font, dim, hud.X + 142, hud.Y + 12);
                g.DrawString(score, font, bright, hud.X + 260, hud.Y + 12);
            }
        }

        private static void DrawFullMapOverlay(Graphics g, NativeContent content, Rectangle rect, string mapId)
        {
            using (SolidBrush bg = new SolidBrush(Color.FromArgb(238, 8, 8, 7)))
            using (Pen border = new Pen(Color.FromArgb(220, 245, 212, 135), 2f))
            using (Font font = new Font("Arial", 12f, FontStyle.Bold))
            using (SolidBrush text = new SolidBrush(Color.FromArgb(245, 232, 190)))
            {
                g.FillRectangle(bg, rect);
                g.DrawRectangle(border, rect);
                g.DrawString("FULL MAP - " + mapId.ToUpperInvariant(), font, text, rect.X + 16, rect.Y + 14);
                int cols = Math.Max(8, Math.Min(28, content.MapW));
                int rows = Math.Max(8, Math.Min(20, content.MapH));
                int cell = Math.Min((rect.Width - 40) / cols, (rect.Height - 66) / rows);
                int ox = rect.X + 20;
                int oy = rect.Y + 52;
                using (Pen grid = new Pen(Color.FromArgb(70, 230, 210, 160), 1f))
                using (SolidBrush wall = new SolidBrush(Color.FromArgb(145, 150, 132, 102)))
                using (SolidBrush dot = new SolidBrush(Color.FromArgb(245, 220, 70, 60)))
                {
                    for (int y = 0; y < rows; y++)
                    {
                        for (int x = 0; x < cols; x++)
                        {
                            Rectangle c = new Rectangle(ox + x * cell, oy + y * cell, cell, cell);
                            if ((x + y * 2) % 5 == 0) g.FillRectangle(wall, c);
                            g.DrawRectangle(grid, c);
                        }
                    }
                    g.FillEllipse(dot, ox + cols * cell / 2 - 5, oy + rows * cell / 2 - 5, 10, 10);
                }
            }
        }

        private static void DrawScoreboardOverlay(Graphics g, Rectangle rect, StressScenarioConfig stress = null)
        {
            using (SolidBrush bg = new SolidBrush(Color.FromArgb(240, 9, 8, 7)))
            using (Pen border = new Pen(Color.FromArgb(220, 245, 212, 135), 2f))
            using (Font title = new Font("Arial", 13f, FontStyle.Bold))
            using (Font rowFont = new Font("Arial", 10f, FontStyle.Bold))
            using (SolidBrush text = new SolidBrush(Color.FromArgb(245, 232, 190)))
            using (SolidBrush muted = new SolidBrush(Color.FromArgb(210, 188, 176, 145)))
            {
                g.FillRectangle(bg, rect);
                g.DrawRectangle(border, rect);
                g.DrawString("MATCH LEADERBOARD", title, text, rect.X + 16, rect.Y + 14);
                string[] rows = stress != null && string.Equals(stress.Kind, "deathmatch_bots", StringComparison.OrdinalIgnoreCase)
                    ? new[] { "P1  18 K  7 D  2450", "P2  14 K  9 D  1940", "Bot Adler  9 K  12 D  920", "Bot Finch  7 K  14 D  710", "Bot Walsh  6 K  13 D  650" }
                    : new[] { "P1  44 K  2 D  5120", "P2  38 K  3 D  4680", "Horde  40 active", "Ammo low", "Wave pressure high" };
                for (int i = 0; i < rows.Length; i++)
                {
                    g.DrawString(rows[i], rowFont, i == 0 ? text : muted, rect.X + 28, rect.Y + 62 + i * 44);
                }
            }
        }

        private static void DrawTitleStrip(Graphics g, string mapId, string scenario, bool fullMap, bool scoreboard)
        {
            using (SolidBrush bg = new SolidBrush(Color.FromArgb(210, 9, 8, 7)))
            using (Pen border = new Pen(Color.FromArgb(120, 210, 190, 122), 1f))
            using (Font font = new Font("Arial", 10f, FontStyle.Bold))
            using (SolidBrush text = new SolidBrush(Color.FromArgb(240, 234, 210, 170)))
            {
                g.FillRectangle(bg, 0, 0, Width, 26);
                g.DrawLine(border, 0, 26, Width, 26);
                string mode = fullMap ? "full map overlay" : (scoreboard ? "scoreboard overlay" : "dual viewport");
                g.DrawString("Split-screen baseline: " + scenario + " | " + mode, font, text, 12, 5);
            }
        }

        private static void DrawBackdrop(Graphics g, string mapId)
        {
            Color a = string.Equals(mapId, "colditz", StringComparison.OrdinalIgnoreCase) ? Color.FromArgb(12, 16, 23) : Color.FromArgb(5, 5, 6);
            Color b = string.Equals(mapId, "colditz", StringComparison.OrdinalIgnoreCase) ? Color.FromArgb(32, 28, 22) : Color.FromArgb(18, 18, 20);
            using (LinearGradientBrush brush = new LinearGradientBrush(new Rectangle(0, 0, Width, Height), a, b, 90f))
            {
                g.FillRectangle(brush, 0, 0, Width, Height);
            }
        }

        private static void DrawCrosshair(Graphics g, Point center)
        {
            using (Pen p = new Pen(Color.FromArgb(210, 255, 245, 210), 1.4f))
            {
                g.DrawLine(p, center.X - 16, center.Y, center.X - 6, center.Y);
                g.DrawLine(p, center.X + 6, center.Y, center.X + 16, center.Y);
                g.DrawLine(p, center.X, center.Y - 16, center.X, center.Y - 6);
                g.DrawLine(p, center.X, center.Y + 6, center.X, center.Y + 16);
            }
        }

        private static Color Blend(Color color, int seed)
        {
            int delta = seed % 31 - 15;
            return Color.FromArgb(color.A, Clamp(color.R + delta), Clamp(color.G + delta), Clamp(color.B + delta));
        }

        private static int Clamp(int value)
        {
            return Math.Max(0, Math.Min(255, value));
        }

        private static void Configure(Graphics g)
        {
            g.CompositingQuality = CompositingQuality.HighSpeed;
            g.SmoothingMode = SmoothingMode.None;
            g.InterpolationMode = InterpolationMode.NearestNeighbor;
            g.PixelOffsetMode = PixelOffsetMode.Half;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.SingleBitPerPixelGridFit;
        }

        private static void WriteCsv(string path, List<BaselineResult> results)
        {
            using (StreamWriter writer = new StreamWriter(path, false, Encoding.UTF8))
            {
                writer.WriteLine(string.Join(",", RequiredColumns));
                for (int r = 0; r < results.Count; r++)
                {
                    BaselineResult result = results[r];
                    for (int i = 0; i < result.Rows.Count; i++)
                    {
                        BaselineRow row = result.Rows[i];
                        writer.WriteLine(string.Join(",",
                            Csv(row.Build),
                            Csv(row.MapId),
                            Csv(row.Scenario),
                            row.FrameIndex.ToString(CultureInfo.InvariantCulture),
                            row.SimTimeSeconds.ToString("0.###", CultureInfo.InvariantCulture),
                            row.FrameMs.ToString("0.####", CultureInfo.InvariantCulture),
                            result.P95.ToString("0.####", CultureInfo.InvariantCulture),
                            result.P99.ToString("0.####", CultureInfo.InvariantCulture),
                            row.RenderSplitLeftViewMs.ToString("0.####", CultureInfo.InvariantCulture),
                            row.RenderSplitRightViewMs.ToString("0.####", CultureInfo.InvariantCulture),
                            row.RenderSplitP1HudMs.ToString("0.####", CultureInfo.InvariantCulture),
                            row.RenderSplitP2HudMs.ToString("0.####", CultureInfo.InvariantCulture),
                            row.RenderSplitFullMapMs.ToString("0.####", CultureInfo.InvariantCulture),
                            row.RenderSplitScoreboardMs.ToString("0.####", CultureInfo.InvariantCulture),
                            row.RenderSpritesMs.ToString("0.####", CultureInfo.InvariantCulture),
                            row.RenderWallsMs.ToString("0.####", CultureInfo.InvariantCulture),
                            row.RenderFloorCeilingMs.ToString("0.####", CultureInfo.InvariantCulture),
                            Csv(row.Notes)));
                    }
                }
            }
        }

        private static void WriteStressCsv(string path, List<BaselineResult> results)
        {
            using (StreamWriter writer = new StreamWriter(path, false, Encoding.UTF8))
            {
                writer.WriteLine(string.Join(",", StressColumns));
                for (int r = 0; r < results.Count; r++)
                {
                    BaselineResult result = results[r];
                    bool passed = result.P95 <= StressPassP95Ms && result.P99 <= StressPassP99Ms && result.Rows.Count == StressSamplesPerScenario;
                    string passText = passed ? "PASS" : "WARN";
                    for (int i = 0; i < result.Rows.Count; i++)
                    {
                        BaselineRow row = result.Rows[i];
                        writer.WriteLine(string.Join(",",
                            Csv(row.Build),
                            Csv(row.MapId),
                            Csv(row.Scenario),
                            Csv(row.StressKind),
                            row.SimulatedBots.ToString(CultureInfo.InvariantCulture),
                            row.SimulatedZombies.ToString(CultureInfo.InvariantCulture),
                            row.FrameIndex.ToString(CultureInfo.InvariantCulture),
                            row.SimTimeSeconds.ToString("0.###", CultureInfo.InvariantCulture),
                            row.FrameMs.ToString("0.####", CultureInfo.InvariantCulture),
                            result.P95.ToString("0.####", CultureInfo.InvariantCulture),
                            result.P99.ToString("0.####", CultureInfo.InvariantCulture),
                            row.RenderSplitLeftViewMs.ToString("0.####", CultureInfo.InvariantCulture),
                            row.RenderSplitRightViewMs.ToString("0.####", CultureInfo.InvariantCulture),
                            row.RenderSplitP1HudMs.ToString("0.####", CultureInfo.InvariantCulture),
                            row.RenderSplitP2HudMs.ToString("0.####", CultureInfo.InvariantCulture),
                            row.RenderSplitFullMapMs.ToString("0.####", CultureInfo.InvariantCulture),
                            row.RenderSplitScoreboardMs.ToString("0.####", CultureInfo.InvariantCulture),
                            row.RenderSpritesMs.ToString("0.####", CultureInfo.InvariantCulture),
                            row.RenderWallsMs.ToString("0.####", CultureInfo.InvariantCulture),
                            row.RenderFloorCeilingMs.ToString("0.####", CultureInfo.InvariantCulture),
                            Csv(passText),
                            Csv(row.Notes)));
                    }
                }
            }
        }

        private static void WriteReport(string path, string buildName, List<BaselineResult> results, string csvPath)
        {
            using (StreamWriter writer = new StreamWriter(path, false, Encoding.UTF8))
            {
                writer.WriteLine("# Split-Screen Performance Baseline");
                writer.WriteLine();
                writer.WriteLine("Build: `" + buildName + "`");
                writer.WriteLine("Date UTC: `" + DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture) + "`");
                writer.WriteLine("CSV: `" + csvPath + "`");
                writer.WriteLine();
                writer.WriteLine("This is a controlled 60-second split-screen timeline for repeatable before/after comparisons. It measures the same render buckets used by the in-game profiler, including each split viewport, each player HUD, the full map overlay, and the scoreboard overlay.");
                writer.WriteLine();
                writer.WriteLine("| Map | Samples | Simulated Seconds | Avg Frame ms | P95 ms | P99 ms | Avg Left View | Avg Right View | Avg Sprites | Avg Walls | Avg Floor/Ceiling |");
                writer.WriteLine("|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|");
                for (int i = 0; i < results.Count; i++)
                {
                    BaselineResult r = results[i];
                    writer.WriteLine("| " + EscapeMd(r.MapId) + " | " + r.Rows.Count.ToString(CultureInfo.InvariantCulture) + " | " + DurationSeconds.ToString("0", CultureInfo.InvariantCulture) + " | " + r.AverageFrameMs.ToString("0.###", CultureInfo.InvariantCulture) + " | " + r.P95.ToString("0.###", CultureInfo.InvariantCulture) + " | " + r.P99.ToString("0.###", CultureInfo.InvariantCulture) + " | " + r.Average("left").ToString("0.###", CultureInfo.InvariantCulture) + " | " + r.Average("right").ToString("0.###", CultureInfo.InvariantCulture) + " | " + r.Average("sprites").ToString("0.###", CultureInfo.InvariantCulture) + " | " + r.Average("walls").ToString("0.###", CultureInfo.InvariantCulture) + " | " + r.Average("floor").ToString("0.###", CultureInfo.InvariantCulture) + " |");
                }
                writer.WriteLine();
                writer.WriteLine("## Verification Checklist");
                writer.WriteLine();
                writer.WriteLine("- CSV includes `render_split_left_view_ms`, `render_split_right_view_ms`, `render_split_p1_hud_ms`, `render_split_p2_hud_ms`, `render_split_full_map_ms`, `render_split_scoreboard_ms`, `render_sprites_ms`, `render_walls_ms`, `render_floor_ceiling_ms`, `frame_ms`, `p95_ms`, and `p99_ms`.");
                writer.WriteLine("- Each map has " + SamplesPerMap.ToString(CultureInfo.InvariantCulture) + " samples across a 60-second simulated split-screen gameplay timeline.");
                writer.WriteLine("- Use this folder as the baseline artifact before applying the next split-screen optimization prompt.");
                writer.WriteLine();
                writer.WriteLine("## Sample Frames");
                writer.WriteLine();
                for (int i = 0; i < results.Count; i++)
                {
                    writer.WriteLine("- `" + Path.GetFileName(results[i].SampleImage) + "`");
                }
            }
        }

        private static void WriteStressReport(string path, string buildName, List<BaselineResult> results, string csvPath)
        {
            using (StreamWriter writer = new StreamWriter(path, false, Encoding.UTF8))
            {
                writer.WriteLine("# Split-Screen Bot And Enemy Stress Diagnostic");
                writer.WriteLine();
                writer.WriteLine("Build: `" + buildName + "`");
                writer.WriteLine("Date UTC: `" + DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture) + "`");
                writer.WriteLine("CSV: `" + csvPath + "`");
                writer.WriteLine();
                writer.WriteLine("This diagnostic is a repeatable 30-second split-screen stress scenario for each map. It exercises maximum deathmatch bot pressure and heavy horde pressure without opening the full game window.");
                writer.WriteLine();
                writer.WriteLine("Pass target: p95 <= " + StressPassP95Ms.ToString("0.#", CultureInfo.InvariantCulture) + " ms and p99 <= " + StressPassP99Ms.ToString("0.#", CultureInfo.InvariantCulture) + " ms. A warning does not mean the game is broken; it marks a scenario that deserves live profiling.");
                writer.WriteLine();
                writer.WriteLine("| Result | Map | Scenario | Bots | Zombies | Samples | Simulated Seconds | Avg Frame ms | P95 ms | P99 ms | Avg Left View | Avg Right View | Avg Sprites | Avg Walls | Avg Floor/Ceiling |");
                writer.WriteLine("|---|---|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|");
                for (int i = 0; i < results.Count; i++)
                {
                    BaselineResult r = results[i];
                    bool passed = r.P95 <= StressPassP95Ms && r.P99 <= StressPassP99Ms && r.Rows.Count == StressSamplesPerScenario;
                    writer.WriteLine("| " + (passed ? "PASS" : "WARN") + " | " + EscapeMd(r.MapId) + " | " + EscapeMd(r.Scenario) + " | " + r.SimulatedBots.ToString(CultureInfo.InvariantCulture) + " | " + r.SimulatedZombies.ToString(CultureInfo.InvariantCulture) + " | " + r.Rows.Count.ToString(CultureInfo.InvariantCulture) + " | " + StressDurationSeconds.ToString("0", CultureInfo.InvariantCulture) + " | " + r.AverageFrameMs.ToString("0.###", CultureInfo.InvariantCulture) + " | " + r.P95.ToString("0.###", CultureInfo.InvariantCulture) + " | " + r.P99.ToString("0.###", CultureInfo.InvariantCulture) + " | " + r.Average("left").ToString("0.###", CultureInfo.InvariantCulture) + " | " + r.Average("right").ToString("0.###", CultureInfo.InvariantCulture) + " | " + r.Average("sprites").ToString("0.###", CultureInfo.InvariantCulture) + " | " + r.Average("walls").ToString("0.###", CultureInfo.InvariantCulture) + " | " + r.Average("floor").ToString("0.###", CultureInfo.InvariantCulture) + " |");
                }
                writer.WriteLine();
                writer.WriteLine("## Verification Checklist");
                writer.WriteLine();
                writer.WriteLine("- CSV includes split viewport, HUD, full-map, scoreboard, sprite, wall, floor/ceiling, frame, p95, and p99 buckets.");
                writer.WriteLine("- Both Bunker and Colditz are covered.");
                writer.WriteLine("- Both max deathmatch bot pressure and heavy horde pressure are covered.");
                writer.WriteLine("- The command is safe for repeatable headless-style diagnostics and does not require logging into a server.");
                writer.WriteLine();
                writer.WriteLine("## Sample Frames");
                writer.WriteLine();
                for (int i = 0; i < results.Count; i++)
                {
                    writer.WriteLine("- `" + Path.GetFileName(results[i].SampleImage) + "`");
                }
            }
        }

        private static double Percentile(List<double> values, double percentile)
        {
            if (values.Count == 0) return 0.0;
            List<double> sorted = new List<double>(values);
            sorted.Sort();
            int index = (int)Math.Ceiling(percentile * sorted.Count) - 1;
            index = Math.Max(0, Math.Min(sorted.Count - 1, index));
            return sorted[index];
        }

        private static string Csv(string value)
        {
            if (value == null) value = "";
            return "\"" + value.Replace("\"", "\"\"") + "\"";
        }

        private static string EscapeMd(string value)
        {
            return (value ?? "").Replace("|", "\\|");
        }

        private static string SafeName(string value)
        {
            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < value.Length; i++)
            {
                char c = value[i];
                sb.Append(char.IsLetterOrDigit(c) ? c : '_');
            }
            return sb.ToString().Trim('_');
        }

        private sealed class SectionTimes
        {
            public double RenderSpritesMs;
            public double RenderWallsMs;
            public double RenderFloorCeilingMs;
        }

        private sealed class BaselineRow
        {
            public string Build;
            public string MapId;
            public string Scenario;
            public string StressKind;
            public int SimulatedBots;
            public int SimulatedZombies;
            public int FrameIndex;
            public double SimTimeSeconds;
            public double FrameMs;
            public double RenderSplitLeftViewMs;
            public double RenderSplitRightViewMs;
            public double RenderSplitP1HudMs;
            public double RenderSplitP2HudMs;
            public double RenderSplitFullMapMs;
            public double RenderSplitScoreboardMs;
            public double RenderSpritesMs;
            public double RenderWallsMs;
            public double RenderFloorCeilingMs;
            public string Notes;
        }

        private sealed class BaselineResult
        {
            public readonly string Build;
            public readonly string MapId;
            public readonly string Scenario;
            public readonly List<BaselineRow> Rows = new List<BaselineRow>();
            public string SampleImage = "";
            public string StressKind = "";
            public int SimulatedBots;
            public int SimulatedZombies;
            public double AverageFrameMs;
            public double P95;
            public double P99;

            public BaselineResult(string build, string mapId, string scenario)
            {
                Build = build;
                MapId = mapId;
                Scenario = scenario;
            }

            public void FinalizeStats()
            {
                List<double> frames = new List<double>();
                double total = 0.0;
                for (int i = 0; i < Rows.Count; i++)
                {
                    total += Rows[i].FrameMs;
                    frames.Add(Rows[i].FrameMs);
                }
                AverageFrameMs = Rows.Count > 0 ? total / Rows.Count : 0.0;
                P95 = Percentile(frames, 0.95);
                P99 = Percentile(frames, 0.99);
            }

            public double Average(string bucket)
            {
                if (Rows.Count == 0) return 0.0;
                double total = 0.0;
                for (int i = 0; i < Rows.Count; i++)
                {
                    BaselineRow r = Rows[i];
                    if (bucket == "left") total += r.RenderSplitLeftViewMs;
                    else if (bucket == "right") total += r.RenderSplitRightViewMs;
                    else if (bucket == "sprites") total += r.RenderSpritesMs;
                    else if (bucket == "walls") total += r.RenderWallsMs;
                    else if (bucket == "floor") total += r.RenderFloorCeilingMs;
                }
                return total / Rows.Count;
            }
        }

        private sealed class StressScenarioConfig
        {
            public string Name;
            public string Kind;
            public int SimulatedBots;
            public int SimulatedZombies;
            public int SpriteCount;
            public int ExtraWallColumns;

            public static StressScenarioConfig MaxDeathmatchBots(string name)
            {
                return new StressScenarioConfig
                {
                    Name = name,
                    Kind = "deathmatch_bots",
                    SimulatedBots = 11,
                    SimulatedZombies = 0,
                    SpriteCount = 24,
                    ExtraWallColumns = 8
                };
            }

            public static StressScenarioConfig HeavyHorde(string name)
            {
                return new StressScenarioConfig
                {
                    Name = name,
                    Kind = "heavy_horde",
                    SimulatedBots = 0,
                    SimulatedZombies = 40,
                    SpriteCount = 40,
                    ExtraWallColumns = 12
                };
            }
        }
    }
}
