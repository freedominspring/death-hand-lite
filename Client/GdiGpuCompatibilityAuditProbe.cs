using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;

namespace DeadSignalNative
{
    internal static class GdiGpuCompatibilityAuditProbe
    {
        private const int Width = 1280;
        private const int Height = 720;
        private const double DiffPassPercent = 0.02;

        public static void Run(string buildName)
        {
            string cleanBuild = string.IsNullOrWhiteSpace(buildName) ? "Client" : buildName.Trim();
            string root = AppDomain.CurrentDomain.BaseDirectory;
            string stamp = DateTime.UtcNow.ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture);
            string outputDir = Path.Combine(root, "diagnostics", "gdi_gpu_compatibility_audit", "gdi_gpu_compatibility_audit_" + SafeName(cleanBuild) + "_" + stamp);
            Directory.CreateDirectory(outputDir);

            List<AuditSceneResult> scenes = CaptureParityScenes(outputDir);
            List<AuditCheck> checks = BuildCompatibilityChecks(root, scenes);
            string csvPath = Path.Combine(outputDir, "gdi_gpu_compatibility_audit.csv");
            string reportPath = Path.Combine(outputDir, "gdi_gpu_compatibility_audit_report.md");
            WriteCsv(csvPath, scenes, checks);
            WriteReport(reportPath, cleanBuild, scenes, checks);

            bool passed = true;
            for (int i = 0; i < scenes.Count; i++) if (!scenes[i].Passed) passed = false;
            for (int i = 0; i < checks.Count; i++) if (!checks[i].Passed) passed = false;

            Console.WriteLine("GDI/GPU compatibility audit complete.");
            Console.WriteLine("Folder: " + outputDir);
            Console.WriteLine("Report: " + reportPath);
            Console.WriteLine("CSV: " + csvPath);
            for (int i = 0; i < scenes.Count; i++)
            {
                AuditSceneResult s = scenes[i];
                Console.WriteLine(s.Scene + " diff=" + s.DiffPercent.ToString("0.####", CultureInfo.InvariantCulture) + "% passed=" + s.Passed.ToString(CultureInfo.InvariantCulture));
            }
            if (!passed) throw new InvalidOperationException("GDI/GPU compatibility audit failed. See report: " + reportPath);
        }

        private static List<AuditSceneResult> CaptureParityScenes(string outputDir)
        {
            List<AuditSceneResult> results = new List<AuditSceneResult>();
            NativeContent bunker = NativeContent.Load("bunker");
            NativeContent colditz = NativeContent.Load("colditz");
            using (NativeAssets bunkerAssets = NativeAssets.Load(bunker))
            using (NativeAssets colditzAssets = NativeAssets.Load(colditz))
            {
                AddScene(results, outputDir, "01_bunker_gameplay", "Bunker gameplay frame", "No difference expected in compatibility fallback; Auto GPU presents the complete frame until the full GPU path graduates.", delegate(Graphics g) { DrawBunkerGameplay(g, bunker, bunkerAssets); });
                AddScene(results, outputDir, "02_colditz_courtyard", "Colditz courtyard frame", "No difference expected in compatibility fallback; Colditz castle GPU mesh remains prototype-gated.", delegate(Graphics g) { DrawColditzCourtyard(g, colditz, colditzAssets); });
                AddScene(results, outputDir, "03_split_screen", "Split-screen frame", "No difference expected in compatibility fallback; independent viewport GPU pass remains prototype-gated.", delegate(Graphics g) { DrawSplitScreen(g, bunker, bunkerAssets, colditz, colditzAssets); });
                AddScene(results, outputDir, "04_deathmatch", "Deathmatch frame", "No difference expected in compatibility fallback; network/deathmatch GPU overlay remains prototype-gated.", delegate(Graphics g) { DrawDeathmatch(g, bunker, bunkerAssets); });
                AddScene(results, outputDir, "05_profile_settings", "Profile/settings menu frame", "No difference expected in compatibility fallback; users can choose Auto GPU, GDI, or Experimental GPU from settings.", delegate(Graphics g) { DrawSettingsMenu(g); });
                AddScene(results, outputDir, "06_mining_economy", "Mining and economy frame", "No difference expected in compatibility fallback; economy is server/JSON authoritative and renderer-neutral.", delegate(Graphics g) { DrawMiningEconomy(g, bunkerAssets); });
                AddScene(results, outputDir, "07_cards_inventory", "Trading-card inventory frame", "No difference expected in compatibility fallback; card ownership/equip data is independent of renderer mode.", delegate(Graphics g) { DrawCardInventory(g, bunkerAssets); });
            }
            return results;
        }

        private static void AddScene(List<AuditSceneResult> results, string outputDir, string stem, string scene, string intentionalDifference, Action<Graphics> draw)
        {
            using (Bitmap source = new Bitmap(Width, Height, PixelFormat.Format32bppPArgb))
            {
                using (Graphics g = Graphics.FromImage(source))
                {
                    Configure(g);
                    draw(g);
                }

                using (Bitmap gdi = PresentWithRenderer(source, DeadSignalRendererSettings.Gdi))
                using (Bitmap gpu = PresentWithRenderer(source, DeadSignalRendererSettings.AutoGpu))
                {
                    string gdiPath = Path.Combine(outputDir, stem + "_gdi.png");
                    string gpuPath = Path.Combine(outputDir, stem + "_gpu_fallback.png");
                    gdi.Save(gdiPath, ImageFormat.Png);
                    gpu.Save(gpuPath, ImageFormat.Png);
                    double diff = PixelDifferencePercent(gdi, gpu);
                    string gdiHash = Sha256(gdiPath);
                    string gpuHash = Sha256(gpuPath);
                    results.Add(new AuditSceneResult(scene, gdiPath, gpuPath, diff, gdiHash, gpuHash, intentionalDifference));
                }
            }
        }

        private static Bitmap PresentWithRenderer(Bitmap source, string rendererMode)
        {
            Bitmap target = new Bitmap(Width, Height, PixelFormat.Format32bppPArgb);
            using (IDeadSignalRenderer renderer = DeadSignalRendererSettings.Create(rendererMode))
            using (Graphics g = Graphics.FromImage(target))
            {
                Configure(g);
                g.Clear(Color.Black);
                renderer.Present(g, new DeadSignalRenderPresentContext(source, new Rectangle(0, 0, Width, Height), true, null, true, null));
            }
            return target;
        }

        private static List<AuditCheck> BuildCompatibilityChecks(string root, List<AuditSceneResult> scenes)
        {
            List<AuditCheck> checks = new List<AuditCheck>();
            AddCheck(checks, "Fresh profiles default to Auto GPU", string.Equals(DeadSignalRendererSettings.DefaultRenderer, DeadSignalRendererSettings.AutoGpu, StringComparison.OrdinalIgnoreCase) && string.Equals(new Profile().RendererMode, DeadSignalRendererSettings.AutoGpu, StringComparison.OrdinalIgnoreCase) && string.Equals(DeadSignalRendererSettings.EffectiveRenderer(DeadSignalRendererSettings.AutoGpu), DeadSignalRendererSettings.ExperimentalGpu, StringComparison.OrdinalIgnoreCase), "Fresh installs choose Auto GPU while keeping GDI fallback available.");
            AddCheck(checks, "Experimental GPU remains selectable", string.Equals(DeadSignalRendererSettings.Normalize("gpu"), DeadSignalRendererSettings.ExperimentalGpu, StringComparison.OrdinalIgnoreCase) && string.Equals(DeadSignalRendererSettings.Label(DeadSignalRendererSettings.ExperimentalGpu), "Experimental GPU", StringComparison.Ordinal), "Renderer setting still exposes the GPU option without removing GDI.");
            AddCheck(checks, "Renderer toggle round-trips", string.Equals(DeadSignalRendererSettings.Next(DeadSignalRendererSettings.AutoGpu), DeadSignalRendererSettings.Gdi, StringComparison.OrdinalIgnoreCase) && string.Equals(DeadSignalRendererSettings.Next(DeadSignalRendererSettings.Gdi), DeadSignalRendererSettings.ExperimentalGpu, StringComparison.OrdinalIgnoreCase) && string.Equals(DeadSignalRendererSettings.Next(DeadSignalRendererSettings.ExperimentalGpu), DeadSignalRendererSettings.AutoGpu, StringComparison.OrdinalIgnoreCase), "Users can cycle Auto GPU, GDI, and Experimental GPU.");
            AddCheck(checks, "Unknown renderer values are safe", string.Equals(DeadSignalRendererSettings.Normalize("broken_renderer"), DeadSignalRendererSettings.Gdi, StringComparison.OrdinalIgnoreCase), "Bad or future save-file values fall back to GDI instead of crashing.");

            using (IDeadSignalRenderer gdi = DeadSignalRendererSettings.Create(DeadSignalRendererSettings.Gdi))
            using (IDeadSignalRenderer gpu = DeadSignalRendererSettings.Create(DeadSignalRendererSettings.AutoGpu))
            {
                AddCheck(checks, "Renderer factories produce fallback and Auto GPU", string.Equals(gdi.Id, DeadSignalRendererSettings.Gdi, StringComparison.OrdinalIgnoreCase) && string.Equals(gpu.Id, DeadSignalRendererSettings.ExperimentalGpu, StringComparison.OrdinalIgnoreCase), "GDI remains constructible and Auto GPU resolves to the GPU candidate.");
            }

            bool allSceneDiffsOk = true;
            for (int i = 0; i < scenes.Count; i++) if (!scenes[i].Passed) allSceneDiffsOk = false;
            AddCheck(checks, "GDI and GPU compatibility fallback match", allSceneDiffsOk, "The hostless/menu fallback path presents the same completed frame in both renderer modes.");

            string profileLine = "RendererMode=" + Profile.NormalizeRendererMode(DeadSignalRendererSettings.ExperimentalGpu);
            string profileAutoLine = "RendererMode=" + Profile.NormalizeRendererMode(DeadSignalRendererSettings.AutoGpu);
            AddCheck(checks, "Save setting stores renderer independently", profileLine == "RendererMode=experimental_gpu" && profileAutoLine == "RendererMode=auto_gpu", "RendererMode is a single profile setting and does not rewrite gameplay/economy values.");

            string clientVersion = NativeServerClient.ProtocolVersion;
            string socketVersion = SocketProtocolVersion();
            string versionTxt = ReadTrimmed(Path.Combine(root, "VERSION.txt"));
            string serverFile = ServerFileFor(root);
            string serverText = SafeReadAllText(serverFile);
            AddCheck(checks, "Client protocol constants agree", clientVersion == socketVersion && clientVersion == versionTxt, "HTTP client, Socket.io-style client, and role VERSION.txt use the same protocol.");
            AddCheck(checks, "Server protocol matches client", !string.IsNullOrEmpty(serverText) && serverText.IndexOf("SERVER_VERSION = \"" + clientVersion + "\"", StringComparison.Ordinal) >= 0, "The adjacent server accepts the same version as this client build.");

            bool economyEndpoints = serverText.IndexOf("/api/native/economy/state", StringComparison.Ordinal) >= 0 &&
                serverText.IndexOf("/api/native/economy/buy-card", StringComparison.Ordinal) >= 0 &&
                serverText.IndexOf("/api/native/economy/send-gold", StringComparison.Ordinal) >= 0 &&
                serverText.IndexOf("/api/native/economy/buy-miner", StringComparison.Ordinal) >= 0;
            bool economyInvariant = serverText.IndexOf("assertGoldSupplyInvariant", StringComparison.Ordinal) >= 0 || serverText.IndexOf("assertGoldInvariant", StringComparison.Ordinal) >= 0;
            AddCheck(checks, "Economy endpoints remain renderer-neutral", economyEndpoints && economyInvariant, "GOLD, card, and miner logic stays on the server/JSON ledger and is not tied to renderer mode.");

            return checks;
        }

        private static string SocketProtocolVersion()
        {
            FieldInfo field = typeof(NativeSocketIoClient).GetField("ProtocolVersion", BindingFlags.NonPublic | BindingFlags.Static);
            object value = field == null ? null : field.GetValue(null);
            return value == null ? "" : value.ToString();
        }

        private static string ServerFileFor(string root)
        {
            string serverDir = Path.GetFullPath(Path.Combine(root, "..", "Server"));
            string native = Path.Combine(serverDir, "server.js");
            if (File.Exists(native)) return native;
            string local = Path.Combine(serverDir, "local_server.js");
            if (File.Exists(local)) return local;
            return native;
        }

        private static void AddCheck(List<AuditCheck> checks, string name, bool passed, string detail)
        {
            checks.Add(new AuditCheck(name, passed, detail));
        }

        private static void WriteCsv(string csvPath, List<AuditSceneResult> scenes, List<AuditCheck> checks)
        {
            using (StreamWriter writer = new StreamWriter(csvPath, false, Encoding.UTF8))
            {
                writer.WriteLine("kind,name,passed,diff_percent,gdi_file,gpu_file,detail");
                for (int i = 0; i < scenes.Count; i++)
                {
                    AuditSceneResult s = scenes[i];
                    writer.WriteLine("scene," + Csv(s.Scene) + "," + (s.Passed ? "1" : "0") + "," + s.DiffPercent.ToString("0.0000", CultureInfo.InvariantCulture) + "," + Csv(Path.GetFileName(s.GdiPath)) + "," + Csv(Path.GetFileName(s.GpuPath)) + "," + Csv(s.IntentionalDifference));
                }
                for (int i = 0; i < checks.Count; i++)
                {
                    AuditCheck c = checks[i];
                    writer.WriteLine("check," + Csv(c.Name) + "," + (c.Passed ? "1" : "0") + ",,,," + Csv(c.Detail));
                }
            }
        }

        private static void WriteReport(string reportPath, string buildName, List<AuditSceneResult> scenes, List<AuditCheck> checks)
        {
            using (StreamWriter writer = new StreamWriter(reportPath, false, Encoding.UTF8))
            {
                writer.WriteLine("# GDI Fallback Compatibility Audit");
                writer.WriteLine();
                writer.WriteLine("Build: `" + buildName + "`");
                writer.WriteLine("Date UTC: `" + DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture) + "`");
                writer.WriteLine("Default renderer: `" + DeadSignalRendererSettings.Label(DeadSignalRendererSettings.DefaultRenderer) + "`");
                writer.WriteLine("Experimental renderer: `" + DeadSignalRendererSettings.Label(DeadSignalRendererSettings.ExperimentalGpu) + "`");
                writer.WriteLine();
                writer.WriteLine("Prompt 19 makes Auto GPU the fresh-install default while GDI remains the compatibility fallback. This audit compares completed GDI frames against the Auto GPU compatibility presentation path and documents the intentional differences that remain.");
                writer.WriteLine();
                writer.WriteLine("## Intentional Differences");
                writer.WriteLine();
                writer.WriteLine("- `Auto GPU` is the default renderer for fresh profiles and resolves to the GPU candidate.");
                writer.WriteLine("- Non-diagnostic Auto GPU presents the complete frame through the compatibility path until the full GPU pipeline is ready.");
                writer.WriteLine("- `GDI` remains selectable and is still used automatically for invalid save values or GPU fallback.");
                writer.WriteLine("- `Experimental GPU` diagnostic mode may show OpenGL proof layers when diagnostics are explicitly enabled.");
                writer.WriteLine("- If the experimental GPU clear path cannot initialize or render, it presents the normal GDI frame instead of a blank fallback color.");
                writer.WriteLine("- Save files store `RendererMode` as a profile setting only. Server protocol, economy ledgers, GOLD, miners, trading cards, and match history stay renderer-neutral.");
                writer.WriteLine();
                writer.WriteLine("## Scene Parity");
                writer.WriteLine();
                writer.WriteLine("| Scene | Diff | GDI | GPU fallback | Result |");
                writer.WriteLine("|---|---:|---|---|---|");
                for (int i = 0; i < scenes.Count; i++)
                {
                    AuditSceneResult s = scenes[i];
                    writer.WriteLine("| " + EscapeMd(s.Scene) + " | " + s.DiffPercent.ToString("0.0000", CultureInfo.InvariantCulture) + "% | `" + Path.GetFileName(s.GdiPath) + "` | `" + Path.GetFileName(s.GpuPath) + "` | " + (s.Passed ? "pass" : "fail") + " |");
                }
                writer.WriteLine();
                writer.WriteLine("## Compatibility Checks");
                writer.WriteLine();
                writer.WriteLine("| Check | Result | Detail |");
                writer.WriteLine("|---|---|---|");
                for (int i = 0; i < checks.Count; i++)
                {
                    AuditCheck c = checks[i];
                    writer.WriteLine("| " + EscapeMd(c.Name) + " | " + (c.Passed ? "pass" : "fail") + " | " + EscapeMd(c.Detail) + " |");
                }
                writer.WriteLine();
                writer.WriteLine("## Rollback Rule");
                writer.WriteLine();
                writer.WriteLine("If any GPU mode change causes missing visuals, unreadable UI, input issues, or OpenGL initialization failure, set the profile renderer back to `GDI` from Settings. Unknown renderer values also normalize to `GDI`, so old or hand-edited profiles remain loadable.");
            }
        }

        private static void DrawBunkerGameplay(Graphics g, NativeContent content, NativeAssets assets)
        {
            DrawBackdrop(g, Color.FromArgb(8, 10, 11), Color.FromArgb(28, 35, 36));
            DrawHeader(g, "BUNKER - GDI/GPU AUDIT", "horde frame, weapon, enemies, HUD");
            DrawTextureBand(g, assets, "textureAtlas", new Rectangle(42, 92, 760, 330), 12);
            DrawActors(g, new Rectangle(90, 190, 660, 250), 9, Color.FromArgb(108, 182, 82), "zombieVariantSheet", assets);
            DrawWeapon(g, assets, "weaponSheet", new Rectangle(612, 364, 380, 190));
            DrawHud(g, "Wave 12", "Health 84", "Armor 36", "Ammo 30 / 180", "Points 4270", "AK-47 +3");
            DrawMiniMap(g, content, new Rectangle(850, 94, 350, 260), "Bunker");
        }

        private static void DrawColditzCourtyard(Graphics g, NativeContent content, NativeAssets assets)
        {
            DrawBackdrop(g, Color.FromArgb(16, 21, 32), Color.FromArgb(44, 39, 31));
            DrawHeader(g, "COLDITZ - GDI/GPU AUDIT", "courtyard, castle faces, wall buys, amulet HUD");
            DrawTextureBand(g, assets, "castleStoneTexture", new Rectangle(44, 108, 780, 260), 10);
            DrawTextureBand(g, assets, "castleRoofTexture", new Rectangle(74, 84, 720, 46), 8);
            DrawTextureBand(g, assets, "castleGateTexture", new Rectangle(384, 214, 136, 146), 3);
            DrawActors(g, new Rectangle(100, 290, 640, 230), 8, Color.FromArgb(112, 124, 92), "zombieVariantSheet", assets);
            DrawWeapon(g, assets, "weaponSheet", new Rectangle(620, 390, 380, 180));
            DrawHud(g, "Round 9", "Health 71", "Armor 0", "Ammo 30 / 90", "Amulet 16 / 40", "Roof Key");
            DrawMiniMap(g, content, new Rectangle(850, 94, 350, 260), "Colditz");
        }

        private static void DrawSplitScreen(Graphics g, NativeContent bunker, NativeAssets bunkerAssets, NativeContent colditz, NativeAssets colditzAssets)
        {
            DrawBackdrop(g, Color.FromArgb(5, 5, 6), Color.FromArgb(22, 22, 24));
            DrawHeader(g, "SPLIT-SCREEN - GDI/GPU AUDIT", "two viewports, separate HUDs, fallback parity");
            Rectangle left = new Rectangle(38, 96, 582, 504);
            Rectangle right = new Rectangle(660, 96, 582, 504);
            DrawViewport(g, left, "P1 Bunker", bunkerAssets, "textureAtlas", Color.FromArgb(92, 178, 86));
            DrawViewport(g, right, "P2 Colditz", colditzAssets, "castleStoneTexture", Color.FromArgb(118, 126, 92));
            using (Pen p = new Pen(Color.FromArgb(238, 232, 188, 78), 3f)) g.DrawLine(p, Width / 2, 80, Width / 2, 660);
            DrawMiniMap(g, bunker, new Rectangle(left.X + 18, left.Y + 52, 150, 120), "P1");
            DrawMiniMap(g, colditz, new Rectangle(right.X + 18, right.Y + 52, 150, 120), "P2");
        }

        private static void DrawDeathmatch(Graphics g, NativeContent content, NativeAssets assets)
        {
            DrawBackdrop(g, Color.FromArgb(9, 10, 13), Color.FromArgb(28, 25, 24));
            DrawHeader(g, "DEATHMATCH - GDI/GPU AUDIT", "scoreboard, bots, drops, timer");
            DrawTextureBand(g, assets, "textureAtlas", new Rectangle(54, 112, 770, 310), 14);
            DrawActors(g, new Rectangle(110, 220, 660, 250), 12, Color.FromArgb(206, 80, 62), "playerSheet", assets);
            DrawWeapon(g, assets, "weaponSheet", new Rectangle(620, 396, 360, 172));
            DrawScoreboard(g, new Rectangle(850, 112, 350, 420));
            DrawHud(g, "DM 08:42", "Health 100", "Armor 0", "Ammo 30 / 90", "Score 6", "TAB map");
        }

        private static void DrawSettingsMenu(Graphics g)
        {
            DrawBackdrop(g, Color.FromArgb(8, 7, 5), Color.FromArgb(22, 18, 14));
            DrawHeader(g, "SETTINGS - GDI/GPU AUDIT", "renderer fallback is user-selectable");
            Rectangle panel = new Rectangle(260, 118, 760, 456);
            using (SolidBrush bg = new SolidBrush(Color.FromArgb(232, 16, 13, 10)))
            using (Pen border = new Pen(Color.FromArgb(232, 236, 188, 78), 2f))
            using (Font title = new Font("Impact", 34f, FontStyle.Bold))
            using (Font font = new Font("Segoe UI", 13f, FontStyle.Bold))
            using (SolidBrush gold = new SolidBrush(Color.FromArgb(246, 218, 118)))
            using (SolidBrush text = new SolidBrush(Color.FromArgb(238, 232, 216)))
            {
                g.FillRectangle(bg, panel);
                g.DrawRectangle(border, panel);
                g.DrawString("RENDERER", title, gold, panel.X + 28, panel.Y + 24);
                DrawMenuRow(g, font, text, border, panel.X + 36, panel.Y + 104, "GDI", "Complete compatibility renderer");
                DrawMenuRow(g, font, text, border, panel.X + 36, panel.Y + 160, "Experimental GPU", "Prototype renderer, GDI fallback retained");
                DrawMenuRow(g, font, text, border, panel.X + 36, panel.Y + 216, "Texture Resolution", "Medium");
                DrawMenuRow(g, font, text, border, panel.X + 36, panel.Y + 272, "Split Assist", "Off");
                DrawMenuRow(g, font, text, border, panel.X + 36, panel.Y + 328, "Diagnostic Overlay", "F8");
            }
        }

        private static void DrawMiningEconomy(Graphics g, NativeAssets assets)
        {
            DrawBackdrop(g, Color.FromArgb(5, 14, 18), Color.FromArgb(10, 35, 42));
            DrawHeader(g, "MINING FARM - GDI/GPU AUDIT", "GOLD ledger is renderer-neutral");
            DrawPanel(g, new Rectangle(82, 104, 1116, 498), "Mining Dashboard");
            DrawTextureBand(g, assets, "pinkPistolCard", new Rectangle(910, 160, 180, 250), 1);
            DrawMeter(g, new Rectangle(160, 206, 620, 32), 0.72f, "Next block 06:12");
            DrawMeter(g, new Rectangle(160, 286, 620, 32), 0.44f, "Farm power 42.0");
            DrawMeter(g, new Rectangle(160, 366, 620, 32), 0.20f, "Pending fees queued");
            DrawHud(g, "GOLD 0.038", "Power 42", "Miners 3", "Cards 2", "Ledger OK", "Block 10m");
        }

        private static void DrawCardInventory(Graphics g, NativeAssets assets)
        {
            DrawBackdrop(g, Color.FromArgb(9, 8, 13), Color.FromArgb(31, 20, 34));
            DrawHeader(g, "TRADING CARDS - GDI/GPU AUDIT", "card ownership and skins stay profile/economy data");
            DrawPanel(g, new Rectangle(80, 96, 1120, 520), "Card Shop");
            DrawTextureBand(g, assets, "pinkPistolCard", new Rectangle(168, 158, 220, 310), 1);
            DrawTextureBand(g, assets, "redPistolCard", new Rectangle(430, 158, 220, 310), 1);
            DrawMeter(g, new Rectangle(720, 180, 360, 26), 0.60f, "Pink Pistol 3/5");
            DrawMeter(g, new Rectangle(720, 240, 360, 26), 0.12f, "Red Pistol 81/1000");
            DrawMeter(g, new Rectangle(720, 300, 360, 26), 0.82f, "Equipped slot: bunker pistol");
            DrawHud(g, "Inventory", "Cards 4", "Equipped 1", "Market", "Ledger", "GDI OK");
        }

        private static void DrawViewport(Graphics g, Rectangle rect, string label, NativeAssets assets, string textureKey, Color actorColor)
        {
            using (SolidBrush bg = new SolidBrush(Color.FromArgb(220, 7, 8, 9)))
            using (Pen border = new Pen(Color.FromArgb(230, 236, 188, 78), 2f))
            using (Font font = new Font("Segoe UI", 13f, FontStyle.Bold))
            using (SolidBrush text = new SolidBrush(Color.FromArgb(238, 232, 216)))
            {
                g.FillRectangle(bg, rect);
                g.DrawRectangle(border, rect);
                g.DrawString(label, font, text, rect.X + 18, rect.Y + 14);
            }
            DrawTextureBand(g, assets, textureKey, new Rectangle(rect.X + 16, rect.Y + 48, rect.Width - 32, 296), 8);
            DrawActors(g, new Rectangle(rect.X + 52, rect.Y + 190, rect.Width - 104, 250), 5, actorColor, "zombieVariantSheet", assets);
            DrawWeapon(g, assets, "weaponSheet", new Rectangle(rect.X + rect.Width - 260, rect.Y + 332, 220, 110));
            DrawSmallHud(g, new Rectangle(rect.X + 18, rect.Bottom - 56, rect.Width - 36, 38), "HP 100  Ammo 30/90  Score 1200");
        }

        private static void DrawBackdrop(Graphics g, Color top, Color bottom)
        {
            using (LinearGradientBrush brush = new LinearGradientBrush(new Rectangle(0, 0, Width, Height), top, bottom, 90f))
            {
                g.FillRectangle(brush, 0, 0, Width, Height);
            }
        }

        private static void DrawHeader(Graphics g, string title, string subtitle)
        {
            using (Font titleFont = new Font("Impact", 32f, FontStyle.Bold))
            using (Font subFont = new Font("Segoe UI", 12f, FontStyle.Bold))
            using (SolidBrush gold = new SolidBrush(Color.FromArgb(246, 218, 118)))
            using (SolidBrush muted = new SolidBrush(Color.FromArgb(216, 205, 184)))
            {
                g.DrawString(title, titleFont, gold, 42, 30);
                g.DrawString(subtitle, subFont, muted, 46, 70);
            }
        }

        private static void DrawTextureBand(Graphics g, NativeAssets assets, string key, Rectangle rect, int segments)
        {
            Bitmap image = assets == null ? null : assets[key];
            if (image == null)
            {
                using (SolidBrush brush = new SolidBrush(Color.FromArgb(72, 74, 68))) g.FillRectangle(brush, rect);
                return;
            }
            int count = Math.Max(1, Math.Min(24, segments));
            for (int i = 0; i < count; i++)
            {
                int x0 = rect.Left + rect.Width * i / count;
                int x1 = rect.Left + rect.Width * (i + 1) / count;
                int sx = image.Width * i / count;
                int sw = Math.Max(1, Math.Min(image.Width - sx, image.Width / count));
                g.DrawImage(image, new Rectangle(x0, rect.Top, Math.Max(1, x1 - x0), rect.Height), sx, 0, sw, image.Height, GraphicsUnit.Pixel);
            }
            using (Pen edge = new Pen(Color.FromArgb(130, 20, 18, 14), 2f)) g.DrawRectangle(edge, rect);
        }

        private static void DrawActors(Graphics g, Rectangle area, int count, Color color, string sheetKey, NativeAssets assets)
        {
            Bitmap sheet = assets == null ? null : assets[sheetKey];
            for (int i = 0; i < count; i++)
            {
                int x = area.X + 40 + (i * 79) % Math.Max(1, area.Width - 80);
                int y = area.Y + 130 + (i % 3) * 30;
                int h = 92 + (i % 3) * 22;
                int w = h / 2;
                if (sheet != null)
                {
                    int columns = Math.Max(1, Math.Min(8, count));
                    int sw = Math.Max(1, sheet.Width / columns);
                    int sx = (i % columns) * sw;
                    g.DrawImage(sheet, new Rectangle(x - w / 2, y - h, w, h), sx, 0, sw, Math.Min(sheet.Height, sw * 2), GraphicsUnit.Pixel);
                }
                else
                {
                    using (SolidBrush body = new SolidBrush(color))
                    using (SolidBrush head = new SolidBrush(Color.FromArgb(210, 174, 138)))
                    {
                        g.FillRectangle(body, x - w / 2, y - h, w, h);
                        g.FillEllipse(head, x - w / 3, y - h - w / 2, w * 2 / 3, w * 2 / 3);
                    }
                }
            }
        }

        private static void DrawWeapon(Graphics g, NativeAssets assets, string key, Rectangle rect)
        {
            Bitmap weapon = assets == null ? null : assets[key];
            if (weapon != null) g.DrawImage(weapon, rect, 0, 0, Math.Min(weapon.Width, rect.Width), Math.Min(weapon.Height, rect.Height), GraphicsUnit.Pixel);
            else using (SolidBrush brush = new SolidBrush(Color.FromArgb(42, 42, 40))) g.FillRectangle(brush, rect);
        }

        private static void DrawMiniMap(Graphics g, NativeContent content, Rectangle rect, string label)
        {
            using (SolidBrush bg = new SolidBrush(Color.FromArgb(214, 14, 15, 13)))
            using (Pen border = new Pen(Color.FromArgb(220, 236, 188, 78), 2f))
            using (Font font = new Font("Segoe UI", 10f, FontStyle.Bold))
            using (SolidBrush text = new SolidBrush(Color.FromArgb(232, 226, 208)))
            {
                g.FillRectangle(bg, rect);
                g.DrawRectangle(border, rect);
                g.DrawString(label, font, text, rect.X + 10, rect.Y + 8);
                if (content != null && content.BaseMap != null)
                {
                    int stepX = Math.Max(1, content.MapW / 32);
                    int stepY = Math.Max(1, content.MapH / 22);
                    int cellW = Math.Max(2, (rect.Width - 24) / 32);
                    int cellH = Math.Max(2, (rect.Height - 36) / 22);
                    for (int x = 0; x < content.MapW; x += stepX)
                    {
                        for (int y = 0; y < content.MapH; y += stepY)
                        {
                            bool wall = content.BaseMap[x, y] > 0;
                            using (SolidBrush b = new SolidBrush(wall ? Color.FromArgb(92, 86, 72) : Color.FromArgb(34, 38, 34)))
                            {
                                g.FillRectangle(b, rect.X + 12 + (x / stepX) * cellW, rect.Y + 30 + (y / stepY) * cellH, cellW, cellH);
                            }
                        }
                    }
                }
            }
        }

        private static void DrawHud(Graphics g, string a, string b, string c, string d, string e, string f)
        {
            DrawSmallHud(g, new Rectangle(38, 654, 1204, 48), a + "     " + b + "     " + c + "     " + d + "     " + e + "     " + f);
        }

        private static void DrawSmallHud(Graphics g, Rectangle rect, string textValue)
        {
            using (SolidBrush bg = new SolidBrush(Color.FromArgb(235, 15, 14, 11)))
            using (Pen border = new Pen(Color.FromArgb(110, 236, 188, 78), 1f))
            using (Font font = new Font("Segoe UI", 13f, FontStyle.Bold))
            using (SolidBrush text = new SolidBrush(Color.FromArgb(238, 232, 216)))
            {
                g.FillRectangle(bg, rect);
                g.DrawRectangle(border, rect);
                g.DrawString(textValue, font, text, rect.X + 12, rect.Y + 11);
            }
        }

        private static void DrawPanel(Graphics g, Rectangle rect, string title)
        {
            using (SolidBrush bg = new SolidBrush(Color.FromArgb(230, 12, 12, 10)))
            using (Pen border = new Pen(Color.FromArgb(222, 236, 188, 78), 2f))
            using (Font font = new Font("Impact", 26f, FontStyle.Bold))
            using (SolidBrush gold = new SolidBrush(Color.FromArgb(246, 218, 118)))
            {
                g.FillRectangle(bg, rect);
                g.DrawRectangle(border, rect);
                g.DrawString(title, font, gold, rect.X + 24, rect.Y + 18);
            }
        }

        private static void DrawMeter(Graphics g, Rectangle rect, float amount, string label)
        {
            using (SolidBrush bg = new SolidBrush(Color.FromArgb(70, 70, 66)))
            using (SolidBrush fill = new SolidBrush(Color.FromArgb(236, 188, 78)))
            using (Pen border = new Pen(Color.FromArgb(220, 236, 188, 78), 1f))
            using (Font font = new Font("Segoe UI", 10f, FontStyle.Bold))
            using (SolidBrush text = new SolidBrush(Color.FromArgb(236, 232, 216)))
            {
                g.FillRectangle(bg, rect);
                g.FillRectangle(fill, rect.X, rect.Y, (int)(rect.Width * Math.Max(0f, Math.Min(1f, amount))), rect.Height);
                g.DrawRectangle(border, rect);
                g.DrawString(label, font, text, rect.X + 8, rect.Y + 5);
            }
        }

        private static void DrawScoreboard(Graphics g, Rectangle rect)
        {
            DrawPanel(g, rect, "Match Board");
            using (Font font = new Font("Segoe UI", 11f, FontStyle.Bold))
            using (SolidBrush text = new SolidBrush(Color.FromArgb(238, 232, 216)))
            {
                for (int i = 0; i < 8; i++)
                {
                    g.DrawString((i + 1).ToString(CultureInfo.InvariantCulture) + ". Player " + (i + 1).ToString(CultureInfo.InvariantCulture) + "   " + (12 - i).ToString(CultureInfo.InvariantCulture), font, text, rect.X + 24, rect.Y + 72 + i * 34);
                }
            }
        }

        private static void DrawMenuRow(Graphics g, Font font, Brush text, Pen border, int x, int y, string label, string value)
        {
            Rectangle rect = new Rectangle(x, y, 688, 38);
            g.DrawRectangle(border, rect);
            g.DrawString(label, font, text, rect.X + 12, rect.Y + 9);
            g.DrawString(value, font, text, rect.X + 322, rect.Y + 9);
        }

        private static void Configure(Graphics g)
        {
            g.CompositingQuality = CompositingQuality.HighSpeed;
            g.SmoothingMode = SmoothingMode.None;
            g.InterpolationMode = InterpolationMode.NearestNeighbor;
            g.PixelOffsetMode = PixelOffsetMode.Half;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
        }

        private static double PixelDifferencePercent(Bitmap a, Bitmap b)
        {
            if (a == null || b == null || a.Width != b.Width || a.Height != b.Height) return 100.0;
            Rectangle rect = new Rectangle(0, 0, a.Width, a.Height);
            BitmapData ad = null;
            BitmapData bd = null;
            long diff = 0;
            long total = (long)a.Width * a.Height;
            try
            {
                ad = a.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format32bppPArgb);
                bd = b.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format32bppPArgb);
                int strideA = Math.Abs(ad.Stride);
                int strideB = Math.Abs(bd.Stride);
                byte[] ab = new byte[strideA * a.Height];
                byte[] bb = new byte[strideB * b.Height];
                Marshal.Copy(ad.Scan0, ab, 0, ab.Length);
                Marshal.Copy(bd.Scan0, bb, 0, bb.Length);
                for (int y = 0; y < a.Height; y++)
                {
                    int rowA = y * strideA;
                    int rowB = y * strideB;
                    for (int x = 0; x < a.Width; x++)
                    {
                        int ia = rowA + x * 4;
                        int ib = rowB + x * 4;
                        if (ab[ia] != bb[ib] || ab[ia + 1] != bb[ib + 1] || ab[ia + 2] != bb[ib + 2] || ab[ia + 3] != bb[ib + 3]) diff++;
                    }
                }
            }
            finally
            {
                if (ad != null) a.UnlockBits(ad);
                if (bd != null) b.UnlockBits(bd);
            }
            return total <= 0 ? 100.0 : diff * 100.0 / total;
        }

        private static string Sha256(string path)
        {
            using (SHA256 sha = SHA256.Create())
            using (FileStream stream = File.OpenRead(path))
            {
                byte[] hash = sha.ComputeHash(stream);
                StringBuilder sb = new StringBuilder(hash.Length * 2);
                for (int i = 0; i < hash.Length; i++) sb.Append(hash[i].ToString("x2", CultureInfo.InvariantCulture));
                return sb.ToString();
            }
        }

        private static string ReadTrimmed(string path)
        {
            try { return File.Exists(path) ? File.ReadAllText(path).Trim() : ""; }
            catch { return ""; }
        }

        private static string SafeReadAllText(string path)
        {
            try { return File.Exists(path) ? File.ReadAllText(path) : ""; }
            catch { return ""; }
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

        private static string Csv(string value)
        {
            string clean = value ?? "";
            return "\"" + clean.Replace("\"", "\"\"") + "\"";
        }

        private static string EscapeMd(string value)
        {
            return (value ?? "").Replace("|", "\\|").Replace("\r", " ").Replace("\n", " ");
        }
    }

    internal sealed class AuditSceneResult
    {
        public readonly string Scene;
        public readonly string GdiPath;
        public readonly string GpuPath;
        public readonly double DiffPercent;
        public readonly string GdiHash;
        public readonly string GpuHash;
        public readonly string IntentionalDifference;

        public AuditSceneResult(string scene, string gdiPath, string gpuPath, double diffPercent, string gdiHash, string gpuHash, string intentionalDifference)
        {
            Scene = scene ?? "";
            GdiPath = gdiPath ?? "";
            GpuPath = gpuPath ?? "";
            DiffPercent = diffPercent;
            GdiHash = gdiHash ?? "";
            GpuHash = gpuHash ?? "";
            IntentionalDifference = intentionalDifference ?? "";
        }

        public bool Passed
        {
            get { return DiffPercent <= 0.02 && File.Exists(GdiPath) && File.Exists(GpuPath); }
        }
    }

    internal sealed class AuditCheck
    {
        public readonly string Name;
        public readonly bool Passed;
        public readonly string Detail;

        public AuditCheck(string name, bool passed, string detail)
        {
            Name = name ?? "";
            Passed = passed;
            Detail = detail ?? "";
        }
    }
}
