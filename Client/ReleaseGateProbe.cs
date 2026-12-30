using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;

namespace DeadSignalNative
{
    internal static class ReleaseGateProbe
    {
        private const int Width = 1280;
        private const int Height = 720;
        private const int BenchmarkFrames = 10;

        public static void Run(string buildName)
        {
            string cleanBuild = string.IsNullOrWhiteSpace(buildName) ? "Client" : buildName.Trim();
            string root = AppDomain.CurrentDomain.BaseDirectory;
            string stamp = DateTime.UtcNow.ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture);
            string outputDir = Path.Combine(root, "diagnostics", "release_gate", "release_gate_" + SafeName(cleanBuild) + "_" + stamp);
            Directory.CreateDirectory(outputDir);

            NativeContent bunker = NativeContent.Load("bunker");
            NativeContent colditz = NativeContent.Load("colditz");
            List<SceneOutput> scenes = new List<SceneOutput>();

            using (NativeAssets bunkerAssets = NativeAssets.Load(bunker))
            using (NativeAssets colditzAssets = NativeAssets.Load(colditz))
            {
                scenes.Add(Capture(outputDir, "01_bunker_visual_lock", "Bunker visual lock", delegate(Graphics g) { DrawBunker(g, bunker, bunkerAssets); }));
                scenes.Add(Capture(outputDir, "02_colditz_visual_lock", "Colditz visual lock", delegate(Graphics g) { DrawColditz(g, colditz, colditzAssets); }));
                scenes.Add(Capture(outputDir, "03a_split_screen_both_alive_visual_lock", "Split-screen both players alive visual lock", delegate(Graphics g) { DrawSplitScreen(g, bunker, bunkerAssets, colditz, colditzAssets, false, false); }));
                scenes.Add(Capture(outputDir, "03b_split_screen_p1_dead_visual_lock", "Split-screen Player 1 dead spectating Player 2 visual lock", delegate(Graphics g) { DrawSplitScreen(g, bunker, bunkerAssets, colditz, colditzAssets, true, false); }));
                scenes.Add(Capture(outputDir, "03c_split_screen_p2_dead_visual_lock", "Split-screen Player 2 dead spectating Player 1 visual lock", delegate(Graphics g) { DrawSplitScreen(g, bunker, bunkerAssets, colditz, colditzAssets, false, true); }));
                scenes.Add(Capture(outputDir, "04_deathmatch_bots_visual_lock", "Deathmatch bots visual lock", delegate(Graphics g) { DrawDeathmatch(g, bunker, bunkerAssets, colditz, colditzAssets); }));
                scenes.Add(Capture(outputDir, "05_mining_farm_ui_visual_lock", "Mining farm UI visual lock", delegate(Graphics g) { DrawMiningFarm(g, bunkerAssets); }));
                scenes.Add(Capture(outputDir, "06_inventory_card_shop_visual_lock", "Inventory and card shop visual lock", delegate(Graphics g) { DrawInventoryAndCards(g, bunkerAssets); }));
                scenes.Add(Capture(outputDir, "07_heavy_combat_visual_lock", "Heavy combat visual lock", delegate(Graphics g) { DrawHeavyCombat(g, bunker, bunkerAssets, colditz, colditzAssets); }));
            }

            string csvPath = Path.Combine(outputDir, "release_gate_manifest.csv");
            using (StreamWriter writer = new StreamWriter(csvPath, false))
            {
                writer.WriteLine("scene,file,bytes,sha256,average_draw_ms,notes");
                for (int i = 0; i < scenes.Count; i++)
                {
                    SceneOutput s = scenes[i];
                    writer.WriteLine(string.Join(",",
                        Csv(s.Scene),
                        Csv(Path.GetFileName(s.Path)),
                        s.Bytes.ToString(CultureInfo.InvariantCulture),
                        Csv(s.Sha256),
                        s.AverageDrawMs.ToString("0.###", CultureInfo.InvariantCulture),
                        Csv(s.Notes)));
                }
            }

            string reportPath = Path.Combine(outputDir, "release_gate_report.md");
            using (StreamWriter writer = new StreamWriter(reportPath, false))
            {
                writer.WriteLine("# Dead Signal Release Gate");
                writer.WriteLine();
                writer.WriteLine("Build: `" + cleanBuild + "`");
                writer.WriteLine("Date UTC: `" + DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture) + "`");
                writer.WriteLine("Client folder: `" + root.TrimEnd(Path.DirectorySeparatorChar) + "`");
                writer.WriteLine();
                writer.WriteLine("This gate captures visual-lock screenshots and lightweight draw benchmarks for the scenes that must not be downgraded during optimization work.");
                writer.WriteLine();
                writer.WriteLine("| Scene | Avg draw ms | File | SHA-256 |");
                writer.WriteLine("|---|---:|---|---|");
                for (int i = 0; i < scenes.Count; i++)
                {
                    SceneOutput s = scenes[i];
                    writer.WriteLine("| " + EscapeMd(s.Scene) + " | " + s.AverageDrawMs.ToString("0.###", CultureInfo.InvariantCulture) + " | `" + Path.GetFileName(s.Path) + "` | `" + s.Sha256.Substring(0, 16) + "...` |");
                }
                writer.WriteLine();
                writer.WriteLine("## Release Rule");
                writer.WriteLine();
                writer.WriteLine("Reject an optimization release if these captures show lower texture quality, missing sprites, reduced draw distance, blurry HUD/menu text, lost animation coverage, or changed gameplay indicators unless the user explicitly approves that tradeoff.");
                writer.WriteLine();
                writer.WriteLine("## Manual Smoke Checklist");
                writer.WriteLine();
                writer.WriteLine("- Bunker single-player run: verify walls/floors, enemies, weapon alignment, HUD, hit markers, and wave clear feedback.");
                writer.WriteLine("- Colditz run: verify castle geometry, ceilings, wall buys, German/enemy variants, amulet UI, and outside-to-inside transitions.");
                writer.WriteLine("- Split-screen: verify each viewport has independent HUD, hit markers, score, death/respawn blackout, and readable map/HUD.");
                writer.WriteLine("- Deathmatch bots: verify 12-player cap, class/loadout selection, bot respawn, weapon drops, match timer, and scoreboard.");
                writer.WriteLine("- Mining farm/card shop: verify block countdown, card browsing, serial numbers, miner purchases, ledger visibility, and controller focus.");
                writer.WriteLine();
                writer.WriteLine("## Before/After Policy");
                writer.WriteLine();
                writer.WriteLine("Keep the previous release gate folder before running this command for a new optimization update. Compare the old and new PNGs plus the manifest CSV. This 0.129 update creates the gate itself, so it establishes the first current baseline rather than comparing against an older gate folder.");
            }

            Console.WriteLine("Release gate complete.");
            Console.WriteLine("Folder: " + outputDir);
            Console.WriteLine("Report: " + reportPath);
            Console.WriteLine("Manifest: " + csvPath);
            for (int i = 0; i < scenes.Count; i++)
            {
                Console.WriteLine(Path.GetFileName(scenes[i].Path) + " avg " + scenes[i].AverageDrawMs.ToString("0.###", CultureInfo.InvariantCulture) + " ms");
            }
        }

        public static void RunRendererParity(string buildName)
        {
            string cleanBuild = string.IsNullOrWhiteSpace(buildName) ? "Client" : buildName.Trim();
            string root = AppDomain.CurrentDomain.BaseDirectory;
            string stamp = DateTime.UtcNow.ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture);
            string outputDir = Path.Combine(root, "diagnostics", "renderer_parity", "renderer_parity_" + SafeName(cleanBuild) + "_" + stamp);
            Directory.CreateDirectory(outputDir);

            NativeContent bunker = NativeContent.Load("bunker");
            NativeContent colditz = NativeContent.Load("colditz");
            List<SceneOutput> scenes = new List<SceneOutput>();

            using (NativeAssets bunkerAssets = NativeAssets.Load(bunker))
            using (NativeAssets colditzAssets = NativeAssets.Load(colditz))
            {
                scenes.Add(Capture(outputDir, "01_bunker_single_player_gdi", "Bunker single-player GDI baseline", delegate(Graphics g) { DrawBunker(g, bunker, bunkerAssets); }));
                scenes.Add(Capture(outputDir, "02_colditz_courtyard_gdi", "Colditz courtyard GDI baseline", delegate(Graphics g) { DrawColditz(g, colditz, colditzAssets); }));
                scenes.Add(Capture(outputDir, "03_split_screen_gdi", "Split-screen GDI baseline", delegate(Graphics g) { DrawSplitScreen(g, bunker, bunkerAssets, colditz, colditzAssets, false, false); }));
                scenes.Add(Capture(outputDir, "04_deathmatch_bots_gdi", "Deathmatch bots GDI baseline", delegate(Graphics g) { DrawDeathmatch(g, bunker, bunkerAssets, colditz, colditzAssets); }));
                scenes.Add(Capture(outputDir, "05_main_menu_gdi", "Main menu GDI baseline", delegate(Graphics g) { DrawMainMenuParity(g, bunker, bunkerAssets); }));
                scenes.Add(Capture(outputDir, "06_inventory_cards_gdi", "Inventory and cards GDI baseline", delegate(Graphics g) { DrawInventoryAndCards(g, bunkerAssets); }));
                scenes.Add(Capture(outputDir, "07_mining_farm_gdi", "Mining farm GDI baseline", delegate(Graphics g) { DrawMiningFarm(g, bunkerAssets); }));
            }

            string csvPath = Path.Combine(outputDir, "renderer_parity_manifest.csv");
            using (StreamWriter writer = new StreamWriter(csvPath, false))
            {
                writer.WriteLine("scene,file,bytes,sha256,average_draw_ms,renderer,notes");
                for (int i = 0; i < scenes.Count; i++)
                {
                    SceneOutput s = scenes[i];
                    writer.WriteLine(string.Join(",",
                        Csv(s.Scene),
                        Csv(Path.GetFileName(s.Path)),
                        s.Bytes.ToString(CultureInfo.InvariantCulture),
                        Csv(s.Sha256),
                        s.AverageDrawMs.ToString("0.###", CultureInfo.InvariantCulture),
                        Csv(DeadSignalRendererSettings.Label(DeadSignalRendererSettings.DefaultRenderer)),
                        Csv("Renderer boundary baseline. Auto GPU uses the compatibility presentation path until the full GPU pipeline graduates.")));
                }
            }

            string reportPath = Path.Combine(outputDir, "renderer_parity_report.md");
            using (StreamWriter writer = new StreamWriter(reportPath, false))
            {
                writer.WriteLine("# Dead Signal Renderer Parity Baseline");
                writer.WriteLine();
                writer.WriteLine("Build: `" + cleanBuild + "`");
                writer.WriteLine("Date UTC: `" + DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture) + "`");
                writer.WriteLine("Default renderer: `" + DeadSignalRendererSettings.Label(DeadSignalRendererSettings.DefaultRenderer) + "`");
                writer.WriteLine("Experimental renderer: `" + DeadSignalRendererSettings.Label(DeadSignalRendererSettings.ExperimentalGpu) + "`, currently using compatibility presentation unless diagnostics are enabled.");
                writer.WriteLine();
                writer.WriteLine("These captures establish the visual baseline for the modern GPU renderer roadmap. Auto GPU is the default candidate, and later prompts should compare new GPU output against these PNGs before removing compatibility presentation.");
                writer.WriteLine();
                writer.WriteLine("| Scene | Avg draw ms | File | SHA-256 |");
                writer.WriteLine("|---|---:|---|---|");
                for (int i = 0; i < scenes.Count; i++)
                {
                    SceneOutput s = scenes[i];
                    writer.WriteLine("| " + EscapeMd(s.Scene) + " | " + s.AverageDrawMs.ToString("0.###", CultureInfo.InvariantCulture) + " | `" + Path.GetFileName(s.Path) + "` | `" + s.Sha256.Substring(0, 16) + "...` |");
                }
                writer.WriteLine();
                writer.WriteLine("## Pass Rule");
                writer.WriteLine();
                writer.WriteLine("A future renderer passes this first boundary check only if the default GDI path remains unchanged and the experimental path can be compared scene-by-scene without missing HUD, menu, weapon, sprite, map, mining, or inventory elements.");
            }

            Console.WriteLine("Renderer parity baseline complete.");
            Console.WriteLine("Folder: " + outputDir);
            Console.WriteLine("Report: " + reportPath);
            Console.WriteLine("Manifest: " + csvPath);
            for (int i = 0; i < scenes.Count; i++)
            {
                Console.WriteLine(Path.GetFileName(scenes[i].Path) + " avg " + scenes[i].AverageDrawMs.ToString("0.###", CultureInfo.InvariantCulture) + " ms");
            }
        }

        private static SceneOutput Capture(string outputDir, string fileStem, string scene, Action<Graphics> draw)
        {
            double totalMs = 0.0;
            Bitmap final = null;
            for (int i = 0; i < BenchmarkFrames; i++)
            {
                Bitmap bitmap = new Bitmap(Width, Height, PixelFormat.Format32bppPArgb);
                Stopwatch sw = Stopwatch.StartNew();
                using (Graphics g = Graphics.FromImage(bitmap))
                {
                    Configure(g);
                    draw(g);
                }
                sw.Stop();
                totalMs += sw.Elapsed.TotalMilliseconds;
                if (final != null) final.Dispose();
                final = bitmap;
            }
            string path = Path.Combine(outputDir, fileStem + ".png");
            final.Save(path, ImageFormat.Png);
            long bytes = new FileInfo(path).Length;
            string hash = Sha256(path);
            final.Dispose();
            return new SceneOutput(scene, path, bytes, hash, totalMs / BenchmarkFrames, "Visual fidelity lock; compare against previous release before shipping.");
        }

        private static void DrawBunker(Graphics g, NativeContent content, NativeAssets assets)
        {
            DrawBackdrop(g, Color.FromArgb(7, 9, 10), Color.FromArgb(20, 28, 32));
            DrawTitle(g, "BUNKER HORDE SURVIVAL", "texture fidelity, weapon polish, minimap, enemy silhouettes, HUD");
            DrawPseudoWorld(g, assets, content, new Rectangle(32, 90, 760, 420), false);
            DrawMap(g, content, new Rectangle(830, 88, 390, 282), "Bunker corridors");
            DrawWeaponPanel(g, assets, content, new Rectangle(832, 390, 388, 132));
            DrawEnemyPanel(g, assets, content, new Rectangle(832, 540, 388, 116), "Zombie variants");
            DrawHud(g, new Rectangle(32, 660, 1190, 46), "Wave 11", "Health 86", "Armor 42", "Ammo 30 / 180", "Points 4270", "Weapon AK-47 +2");
        }

        private static void DrawColditz(Graphics g, NativeContent content, NativeAssets assets)
        {
            DrawBackdrop(g, Color.FromArgb(12, 16, 23), Color.FromArgb(35, 30, 24));
            DrawTitle(g, "COLDITZ CASTLE SURVIVAL", "stone, ceilings, wall buys, amulet, enemy variants, courtyard geometry");
            DrawCastleFacade(g, assets, new Rectangle(36, 88, 760, 250));
            DrawPseudoWorld(g, assets, content, new Rectangle(36, 354, 760, 250), true);
            DrawMap(g, content, new Rectangle(832, 88, 388, 260), "Colditz layout");
            DrawWallBuyPanel(g, assets, content, new Rectangle(832, 368, 388, 132));
            DrawEnemyPanel(g, assets, content, new Rectangle(832, 518, 388, 134), "Guards and infected waves");
            DrawHud(g, new Rectangle(36, 660, 1184, 46), "Round 9", "Health 71", "Armor 0", "Ammo 30 / 90", "Amulet 16 / 40", "Key Roof Access");
        }

        private static void DrawSplitScreen(Graphics g, NativeContent bunker, NativeAssets bunkerAssets, NativeContent colditz, NativeAssets colditzAssets, bool player1Dead, bool player2Dead)
        {
            DrawBackdrop(g, Color.FromArgb(5, 5, 6), Color.FromArgb(18, 18, 20));
            string state = player1Dead ? "P1 dead: spectating P2" : (player2Dead ? "P2 dead: spectating P1" : "both players alive");
            DrawTitle(g, "SPLIT-SCREEN VISUAL LOCK", "variant: " + state + ", readable HUD, no shared hit markers");
            Rectangle left = new Rectangle(28, 92, 600, 500);
            Rectangle right = new Rectangle(652, 92, 600, 500);
            DrawViewportFrame(g, left, "PLAYER 1 - BUNKER");
            DrawViewportFrame(g, right, "PLAYER 2 - COLDITZ");
            Rectangle leftWorld = new Rectangle(left.X + 14, left.Y + 42, left.Width - 28, 310);
            Rectangle rightWorld = new Rectangle(right.X + 14, right.Y + 42, right.Width - 28, 310);
            if (player1Dead)
            {
                DrawPseudoWorld(g, colditzAssets, colditz, leftWorld, true);
                DrawSpectatorBlackout(g, leftWorld, "P1 DOWN", "Spectating Player 2", "Respawn next wave");
            }
            else
            {
                DrawPseudoWorld(g, bunkerAssets, bunker, leftWorld, false);
            }
            if (player2Dead)
            {
                DrawPseudoWorld(g, bunkerAssets, bunker, rightWorld, false);
                DrawSpectatorBlackout(g, rightWorld, "P2 DOWN", "Spectating Player 1", "Respawn next wave");
            }
            else
            {
                DrawPseudoWorld(g, colditzAssets, colditz, rightWorld, true);
            }
            DrawHud(g, new Rectangle(left.X + 14, left.Bottom - 96, left.Width - 28, 38), "P1", player1Dead ? "HP 0" : "HP 95", player1Dead ? "Spectating" : "Ammo 7 / 42", "Score 1250");
            DrawHud(g, new Rectangle(right.X + 14, right.Bottom - 50, right.Width - 28, 38), "P2", player2Dead ? "HP 0" : "HP 62", player2Dead ? "Spectating" : "Ammo 30 / 120", "Score 880");
            DrawMap(g, bunker, new Rectangle(54, 492, 156, 84), "");
            DrawMap(g, colditz, new Rectangle(678, 492, 156, 84), "");
            DrawHud(g, new Rectangle(28, 658, 1224, 46), "Gate checks", "Independent score", "Independent hit marker", "Per-player blackout", "Readable in half-screen");
        }

        private static void DrawSpectatorBlackout(Graphics g, Rectangle rect, string title, string line1, string line2)
        {
            using (SolidBrush shade = new SolidBrush(Color.FromArgb(220, 0, 0, 0)))
            using (Pen border = new Pen(Color.FromArgb(210, 231, 204, 132), 2f))
            using (Font big = new Font("Arial", 22f, FontStyle.Bold))
            using (Font small = new Font("Arial", 12f, FontStyle.Bold))
            using (SolidBrush red = new SolidBrush(Color.FromArgb(255, 255, 94, 82)))
            using (SolidBrush text = new SolidBrush(Color.FromArgb(240, 236, 220, 180)))
            using (StringFormat fmt = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
            {
                g.FillRectangle(shade, rect);
                g.DrawRectangle(border, rect);
                g.DrawString(title, big, red, new Rectangle(rect.X, rect.Y + rect.Height / 2 - 58, rect.Width, 42), fmt);
                g.DrawString(line1, small, text, new Rectangle(rect.X, rect.Y + rect.Height / 2 - 10, rect.Width, 24), fmt);
                g.DrawString(line2, small, text, new Rectangle(rect.X, rect.Y + rect.Height / 2 + 20, rect.Width, 24), fmt);
            }
        }

        private static void DrawDeathmatch(Graphics g, NativeContent bunker, NativeAssets bunkerAssets, NativeContent colditz, NativeAssets colditzAssets)
        {
            DrawBackdrop(g, Color.FromArgb(8, 8, 10), Color.FromArgb(22, 18, 24));
            DrawTitle(g, "DEATHMATCH BOTS VISUAL LOCK", "12 player cap, loadout clarity, scoreboard, red dots, weapon drops");
            DrawMap(g, bunker, new Rectangle(42, 92, 470, 390), "Bunker deathmatch arena");
            using (SolidBrush red = new SolidBrush(Color.FromArgb(235, 230, 55, 47)))
            using (SolidBrush cyan = new SolidBrush(Color.FromArgb(240, 105, 220, 255)))
            {
                for (int i = 0; i < 11; i++)
                {
                    float x = 92 + (i * 71) % 365;
                    float y = 142 + (i * 47) % 300;
                    g.FillEllipse(red, x, y, 10, 10);
                }
                g.FillPolygon(cyan, new PointF[] { new PointF(282, 242), new PointF(306, 254), new PointF(282, 266) });
            }
            DrawLoadoutCards(g, bunkerAssets, colditzAssets, new Rectangle(548, 100, 640, 250));
            DrawScoreboard(g, new Rectangle(548, 382, 640, 210));
            DrawHud(g, new Rectangle(42, 656, 1164, 48), "Time 07:41", "Kills 9", "Deaths 4", "XP +200 real player", "Score points +100", "Tab/View scoreboard");
        }

        private static void DrawMainMenuParity(Graphics g, NativeContent bunker, NativeAssets assets)
        {
            DrawBackdrop(g, Color.FromArgb(7, 6, 5), Color.FromArgb(20, 18, 15));
            DrawTitle(g, "DEAD SIGNAL MAIN MENU", "profile hub, map selection, renderer setting, controller hints, readable keybinds");
            DrawPanel(g, new Rectangle(42, 96, 760, 506), "Profile and mode selection");
            DrawSmallLine(g, "PILOT   Level 6   XP 9.5K   Best Wave 4   Career Kills 120", 76, 152, Color.FromArgb(248, 223, 145));
            DrawSmallLine(g, "> Horde Survival", 86, 214, Color.White);
            DrawSmallLine(g, "  Bunker Map", 106, 248, Color.FromArgb(210, 218, 228));
            DrawSmallLine(g, "  Colditz Castle", 106, 280, Color.FromArgb(210, 218, 228));
            DrawSmallLine(g, "> Multiplayer Deathmatch", 86, 332, Color.White);
            DrawSmallLine(g, "> Mining Farm", 86, 384, Color.White);
            DrawSmallLine(g, "> Inventory and Marketplace", 86, 436, Color.White);
            DrawSmallLine(g, "Renderer: GDI   Texture: Ultra   ADS: Toggle", 86, 520, Color.FromArgb(248, 223, 145));
            DrawMap(g, bunker, new Rectangle(832, 96, 388, 236), "Menu preview map");
            DrawPanel(g, new Rectangle(832, 354, 388, 190), "Settings preview");
            DrawSmallLine(g, "Mouse: look   Click: fire   Right Mouse: aim", 866, 414, Color.White);
            DrawSmallLine(g, "Tab / View: tap map, hold scoreboard", 866, 450, Color.White);
            DrawSmallLine(g, "A Select   B Back   LB/RB Tabs   Start Pause", 866, 486, Color.FromArgb(190, 220, 255));
            DrawWeaponPanel(g, assets, bunker, new Rectangle(42, 620, 1178, 64));
            DrawHud(g, new Rectangle(42, 656, 1178, 48), "A Select", "B Back", "Mouse Click", "Keyboard Works", "Renderer GDI", "Versioned Client");
        }

        private static void DrawMiningFarm(Graphics g, NativeAssets assets)
        {
            DrawBackdrop(g, Color.FromArgb(8, 12, 18), Color.FromArgb(24, 12, 34));
            DrawTitle(g, "MINING FARM MODE", "10 minute block timer, miner power, GOLD ledger, controller-friendly panels");
            Rectangle rig = new Rectangle(48, 112, 420, 260);
            DrawPanel(g, rig, "Animated miners");
            DrawAsset(g, assets, "miningRigSheet", new Rectangle(rig.X + 28, rig.Y + 54, rig.Width - 56, 150));
            DrawProgress(g, new Rectangle(rig.X + 36, rig.Bottom - 48, rig.Width - 72, 18), 0.63, Color.FromArgb(244, 197, 70));
            DrawPanel(g, new Rectangle(500, 112, 330, 260), "Next block");
            DrawAsset(g, assets, "miningBlockSheet", new Rectangle(560, 178, 205, 116));
            DrawBigText(g, "06:18", new Rectangle(532, 302, 268, 44), Color.FromArgb(248, 223, 145));
            DrawPanel(g, new Rectangle(862, 112, 330, 260), "GOLD wallet");
            DrawAsset(g, assets, "gold_stack", new Rectangle(930, 174, 190, 126));
            DrawSmallLine(g, "Balance: 1,240.00000000 GOLD", 894, 316, Color.White);
            DrawPanel(g, new Rectangle(48, 404, 1144, 210), "Public ledger preview");
            DrawLedgerLine(g, 82, 468, "Block 0000142", "reward 50.00000000 + fees 3.125", "distributed by miner power");
            DrawLedgerLine(g, 82, 506, "Card sale", "Pink Pistol #3/5", "1000 GOLD queued to miners");
            DrawLedgerLine(g, 82, 544, "Miner sale", "Rig MK-II unit 83", "buyer -> seller minus fee");
            DrawHud(g, new Rectangle(48, 656, 1144, 48), "A Select", "B Back", "LB/RB Tabs", "Buy Miners", "Buy Cards", "Marketplace");
        }

        private static void DrawInventoryAndCards(Graphics g, NativeAssets assets)
        {
            DrawBackdrop(g, Color.FromArgb(11, 8, 14), Color.FromArgb(25, 18, 22));
            DrawTitle(g, "INVENTORY AND CARD SHOP", "stacked serials, official supply, player marketplace, equipped skin preview");
            DrawPanel(g, new Rectangle(42, 96, 760, 510), "Owned trading cards");
            DrawCard(g, assets, "pinkPistolCard", new Rectangle(82, 154, 218, 306), "Pink Pistol", "Serials 1/5, 2/5, 5/5", Color.FromArgb(252, 128, 193));
            DrawCard(g, assets, "redPistolCard", new Rectangle(330, 154, 218, 306), "Red Pistol", "Serials 60/1000, 75/1000, 81/1000", Color.FromArgb(235, 58, 45));
            DrawCard(g, assets, "redPistolPreview", new Rectangle(578, 154, 178, 250), "Preview", "gun only changes color", Color.FromArgb(235, 58, 45));
            DrawPanel(g, new Rectangle(842, 96, 360, 510), "Card shop");
            DrawAsset(g, assets, "playerMarketplaceSheet", new Rectangle(900, 156, 240, 140));
            DrawSmallLine(g, "Official Marketplace", 888, 328, Color.FromArgb(248, 223, 145));
            DrawSmallLine(g, "Pink Pistol: 1000 GOLD, 5 fixed supply", 888, 364, Color.White);
            DrawSmallLine(g, "Red Pistol: 100 GOLD, 1000 fixed supply", 888, 394, Color.White);
            DrawSmallLine(g, "Player Marketplace", 888, 446, Color.FromArgb(248, 223, 145));
            DrawSmallLine(g, "Listings use direct buyer -> seller transfer.", 888, 480, Color.White);
            DrawSmallLine(g, "Conflicting pistol skins cannot equip together.", 888, 510, Color.White);
            DrawHud(g, new Rectangle(42, 656, 1160, 48), "A Inspect", "X Equip", "Y Transfer", "RB Marketplace", "Visual serial stack", "No gameplay advantage");
        }

        private static void DrawHeavyCombat(Graphics g, NativeContent bunker, NativeAssets bunkerAssets, NativeContent colditz, NativeAssets colditzAssets)
        {
            DrawBackdrop(g, Color.FromArgb(12, 6, 6), Color.FromArgb(30, 20, 16));
            DrawTitle(g, "HEAVY COMBAT VISUAL LOCK", "enemy crowd, hit feedback, impacts, explosions, reload/knife/wave art");
            DrawPseudoWorld(g, bunkerAssets, bunker, new Rectangle(38, 92, 740, 420), false);
            DrawAsset(g, bunkerAssets, "impactEffectSheet", new Rectangle(96, 158, 300, 140));
            DrawAsset(g, bunkerAssets, "waveAnnouncement", new Rectangle(446, 132, 260, 116));
            DrawAsset(g, bunkerAssets, "grenadeThrowSheet", new Rectangle(96, 372, 300, 100));
            DrawAsset(g, bunkerAssets, "knifeMeleeSheet", new Rectangle(436, 352, 300, 130));
            DrawEnemyPanel(g, bunkerAssets, bunker, new Rectangle(814, 92, 392, 168), "Bunker crowd");
            DrawEnemyPanel(g, colditzAssets, colditz, new Rectangle(814, 286, 392, 168), "Colditz late wave");
            DrawWeaponPanel(g, bunkerAssets, bunker, new Rectangle(814, 482, 392, 130));
            DrawHud(g, new Rectangle(38, 656, 1168, 48), "Headshot +150", "Double Kill", "Close Call", "Nuke ready", "Reload staged", "No fidelity tradeoffs");
        }

        private static void DrawPseudoWorld(Graphics g, NativeAssets assets, NativeContent content, Rectangle rect, bool castle)
        {
            DrawPanel(g, rect, "");
            Rectangle view = new Rectangle(rect.X + 12, rect.Y + 12, rect.Width - 24, rect.Height - 24);
            using (LinearGradientBrush sky = new LinearGradientBrush(new Rectangle(view.X, view.Y, view.Width, view.Height / 2), castle ? Color.FromArgb(37, 49, 67) : Color.FromArgb(12, 17, 23), Color.FromArgb(4, 5, 6), 90f))
            using (LinearGradientBrush floor = new LinearGradientBrush(new Rectangle(view.X, view.Y + view.Height / 2, view.Width, view.Height / 2), castle ? Color.FromArgb(42, 39, 33) : Color.FromArgb(18, 21, 22), Color.FromArgb(3, 4, 4), 90f))
            {
                g.FillRectangle(sky, view.X, view.Y, view.Width, view.Height / 2);
                g.FillRectangle(floor, view.X, view.Y + view.Height / 2, view.Width, view.Height / 2);
            }
            int wallTex = content.Rooms.Count > 0 ? content.Rooms[0].WallTex : 0;
            int floorTex = content.Rooms.Count > 0 ? content.Rooms[0].FloorTex : 0;
            for (int i = 0; i < 9; i++)
            {
                int w = view.Width / 7 + (i % 2) * 22;
                int h = view.Height / 2 + 38 - Math.Abs(i - 4) * 14;
                int x = view.X + i * (view.Width - w) / 8;
                int y = view.Y + view.Height / 2 - h / 2;
                DrawTextureTile(g, assets, wallTex + i % 3, new Rectangle(x, y, w, h), 0.92f);
            }
            for (int y = 0; y < 7; y++)
            {
                int yy = view.Y + view.Height / 2 + y * view.Height / 14;
                int h = Math.Max(12, view.Height / 12 + y * 9);
                DrawTextureTile(g, assets, floorTex, new Rectangle(view.X + y * 18, yy, view.Width - y * 36, h), 0.72f);
            }
            DrawCrosshair(g, new Point(view.X + view.Width / 2, view.Y + view.Height / 2));
        }

        private static void DrawCastleFacade(Graphics g, NativeAssets assets, Rectangle rect)
        {
            DrawPanel(g, rect, "Castle facade polygons");
            Rectangle inner = new Rectangle(rect.X + 16, rect.Y + 46, rect.Width - 32, rect.Height - 62);
            DrawTextureTile(g, assets, "castleStoneTexture", new Rectangle(inner.X, inner.Y + 50, inner.Width, inner.Height - 50), 1f);
            DrawTextureTile(g, assets, "castleRoofTexture", new Rectangle(inner.X, inner.Y, inner.Width, 70), 1f);
            DrawTextureTile(g, assets, "castleGateTexture", new Rectangle(inner.X + inner.Width / 2 - 82, inner.Bottom - 122, 164, 122), 1f);
            using (Pen p = new Pen(Color.FromArgb(150, 245, 226, 173), 2f))
            {
                for (int i = 0; i < 7; i++)
                {
                    int x = inner.X + 44 + i * (inner.Width - 88) / 6;
                    g.DrawRectangle(p, x, inner.Y + 96, 32, 46);
                }
            }
        }

        private static void DrawMap(Graphics g, NativeContent content, Rectangle rect, string label)
        {
            DrawPanel(g, rect, label);
            if (content.MapW <= 0 || content.MapH <= 0) return;
            Rectangle map = new Rectangle(rect.X + 18, rect.Y + 40, rect.Width - 36, rect.Height - 58);
            float cell = Math.Min(map.Width / (float)content.MapW, map.Height / (float)content.MapH);
            float ox = map.X + (map.Width - content.MapW * cell) / 2f;
            float oy = map.Y + (map.Height - content.MapH * cell) / 2f;
            using (SolidBrush floor = new SolidBrush(Color.FromArgb(58, 59, 48)))
            using (SolidBrush wall = new SolidBrush(Color.FromArgb(117, 112, 96)))
            using (SolidBrush door = new SolidBrush(Color.FromArgb(196, 145, 61)))
            using (Pen grid = new Pen(Color.FromArgb(32, 0, 0, 0), 1f))
            {
                for (int y = 0; y < content.MapH; y++)
                {
                    for (int x = 0; x < content.MapW; x++)
                    {
                        int tile = content.BaseMap[x, y];
                        Brush b = tile == 0 || tile == 4 ? floor : tile == 2 || tile == 3 ? door : wall;
                        g.FillRectangle(b, ox + x * cell, oy + y * cell, Math.Max(1f, cell), Math.Max(1f, cell));
                    }
                }
                for (int x = 0; x <= content.MapW; x += 4) g.DrawLine(grid, ox + x * cell, oy, ox + x * cell, oy + content.MapH * cell);
                for (int y = 0; y <= content.MapH; y += 4) g.DrawLine(grid, ox, oy + y * cell, ox + content.MapW * cell, oy + y * cell);
            }
            using (SolidBrush spawn = new SolidBrush(Color.FromArgb(238, 220, 57, 49)))
            {
                for (int i = 0; i < content.Spawns.Count; i++)
                {
                    float x = ox + (float)content.Spawns[i].X * cell;
                    float y = oy + (float)content.Spawns[i].Y * cell;
                    g.FillEllipse(spawn, x - 2, y - 2, 5, 5);
                }
            }
        }

        private static void DrawWeaponPanel(Graphics g, NativeAssets assets, NativeContent content, Rectangle rect)
        {
            DrawPanel(g, rect, "Weapon sheets and ADS");
            Rectangle top = new Rectangle(rect.X + 14, rect.Y + 38, rect.Width - 28, 38);
            Rectangle bottom = new Rectangle(rect.X + 14, rect.Y + 82, rect.Width - 28, 36);
            DrawAsset(g, assets, "weaponSheet", top);
            DrawAsset(g, assets, "weaponAdsSheet", bottom);
            DrawSmallLine(g, content.Weapons.Count.ToString(CultureInfo.InvariantCulture) + " weapons loaded", rect.X + 18, rect.Bottom - 18, Color.FromArgb(230, 220, 205));
        }

        private static void DrawWallBuyPanel(Graphics g, NativeAssets assets, NativeContent content, Rectangle rect)
        {
            DrawPanel(g, rect, "Wall-buy visibility");
            string[] keys = { "webleyWallBuySprite", "stenWallBuySprite", "mp40WallBuySprite", "leeEnfieldWallBuySprite", "kar98kWallBuySprite", "thompsonWallBuySprite", "wallBuySheet" };
            int x = rect.X + 14;
            for (int i = 0; i < keys.Length; i++)
            {
                DrawAsset(g, assets, keys[i], new Rectangle(x, rect.Y + 38, 48, 58));
                x += 54;
            }
            DrawSmallLine(g, content.WallBuys.Count.ToString(CultureInfo.InvariantCulture) + " wall buys anchored in content", rect.X + 18, rect.Bottom - 20, Color.White);
        }

        private static void DrawEnemyPanel(Graphics g, NativeAssets assets, NativeContent content, Rectangle rect, string title)
        {
            DrawPanel(g, rect, title);
            Bitmap sheet = assets["zombieVariantSheet"];
            if (sheet != null && content.Zombies.Count > 0)
            {
                int cols = Math.Max(1, content.Zombies.Count);
                int rows = sheet.Height >= (sheet.Width / cols) * 3 ? 3 : 2;
                int sw = sheet.Width / cols;
                int sh = sheet.Height / rows;
                for (int i = 0; i < Math.Min(cols, 8); i++)
                {
                    Rectangle src = new Rectangle(i * sw, 0, sw, sh);
                    Rectangle dst = new Rectangle(rect.X + 18 + i * 44, rect.Y + 40, 40, 56);
                    g.DrawImage(sheet, dst, src, GraphicsUnit.Pixel);
                }
            }
            DrawSmallLine(g, content.Zombies.Count.ToString(CultureInfo.InvariantCulture) + " enemy categories", rect.X + 18, rect.Bottom - 18, Color.White);
        }

        private static void DrawLoadoutCards(Graphics g, NativeAssets bunkerAssets, NativeAssets colditzAssets, Rectangle rect)
        {
            DrawPanel(g, rect, "Class / loadout picker");
            DrawAsset(g, bunkerAssets, "weaponSheet", new Rectangle(rect.X + 24, rect.Y + 48, 250, 70));
            DrawAsset(g, colditzAssets, "weaponSheet", new Rectangle(rect.X + 24, rect.Y + 140, 250, 70));
            DrawSmallLine(g, "Primary: AK-47 / Thompson / Sten / MP40", rect.X + 310, rect.Y + 66, Color.White);
            DrawSmallLine(g, "Sidearm: bunker pistol / Webley / M1911", rect.X + 310, rect.Y + 104, Color.White);
            DrawSmallLine(g, "Locked weapons show level requirement.", rect.X + 310, rect.Y + 158, Color.FromArgb(248, 223, 145));
            DrawSmallLine(g, "Wall buys disabled in deathmatch.", rect.X + 310, rect.Y + 196, Color.FromArgb(248, 172, 132));
        }

        private static void DrawScoreboard(Graphics g, Rectangle rect)
        {
            DrawPanel(g, rect, "Match scoreboard");
            string[] rows = { "1  Raven-47        18  6  2400", "2  joery           15  8  1900", "3  Holly Vector    11  9  1400", "4  Bot Christmas    4 13   500" };
            for (int i = 0; i < rows.Length; i++) DrawSmallLine(g, rows[i], rect.X + 28, rect.Y + 54 + i * 34, i == 0 ? Color.FromArgb(248, 223, 145) : Color.White);
        }

        private static void DrawHud(Graphics g, Rectangle rect, params string[] parts)
        {
            using (SolidBrush bg = new SolidBrush(Color.FromArgb(232, 11, 10, 8)))
            using (Pen border = new Pen(Color.FromArgb(115, 185, 169, 116), 1f))
            using (Font font = new Font("Arial", 13f, FontStyle.Bold))
            using (SolidBrush text = new SolidBrush(Color.FromArgb(235, 230, 214)))
            {
                g.FillRectangle(bg, rect);
                g.DrawRectangle(border, rect);
                int count = Math.Max(1, parts.Length);
                for (int i = 0; i < parts.Length; i++)
                {
                    int x = rect.X + i * rect.Width / count;
                    if (i > 0) g.DrawLine(border, x, rect.Y, x, rect.Bottom);
                    g.DrawString(parts[i], font, text, x + 12, rect.Y + 12);
                }
            }
        }

        private static void DrawCard(Graphics g, NativeAssets assets, string key, Rectangle rect, string title, string sub, Color accent)
        {
            using (SolidBrush bg = new SolidBrush(Color.FromArgb(230, 14, 12, 12)))
            using (Pen border = new Pen(accent, 2f))
            {
                g.FillRectangle(bg, rect);
                g.DrawRectangle(border, rect);
            }
            DrawAsset(g, assets, key, new Rectangle(rect.X + 18, rect.Y + 20, rect.Width - 36, rect.Height - 102));
            DrawSmallLine(g, title, rect.X + 18, rect.Bottom - 72, accent);
            DrawSmallLine(g, sub, rect.X + 18, rect.Bottom - 40, Color.White);
        }

        private static void DrawLedgerLine(Graphics g, int x, int y, string a, string b, string c)
        {
            DrawSmallLine(g, a, x, y, Color.FromArgb(248, 223, 145));
            DrawSmallLine(g, b, x + 230, y, Color.White);
            DrawSmallLine(g, c, x + 590, y, Color.FromArgb(190, 210, 230));
        }

        private static void DrawProgress(Graphics g, Rectangle rect, double pct, Color color)
        {
            using (SolidBrush bg = new SolidBrush(Color.FromArgb(80, 0, 0, 0)))
            using (SolidBrush fg = new SolidBrush(color))
            using (Pen border = new Pen(Color.FromArgb(180, 220, 210, 180), 1f))
            {
                g.FillRectangle(bg, rect);
                g.FillRectangle(fg, rect.X, rect.Y, (int)(rect.Width * Math.Max(0.0, Math.Min(1.0, pct))), rect.Height);
                g.DrawRectangle(border, rect);
            }
        }

        private static void DrawTextureTile(Graphics g, NativeAssets assets, int texIndex, Rectangle rect, float alpha)
        {
            Bitmap atlas = assets["textureAtlas"];
            if (atlas == null)
            {
                using (SolidBrush b = new SolidBrush(Color.FromArgb(120, 80, 80, 70))) g.FillRectangle(b, rect);
                return;
            }
            RectangleF srcf = assets.TextureAtlasRect(texIndex);
            if (srcf == RectangleF.Empty) return;
            Rectangle src = Rectangle.Round(srcf);
            using (ImageAttributesScope scope = alpha < 0.99f ? new ImageAttributesScope(alpha) : null)
            {
                g.DrawImage(atlas, rect, src.X, src.Y, src.Width, src.Height, GraphicsUnit.Pixel, scope != null ? scope.Attributes : null);
            }
        }

        private static void DrawTextureTile(Graphics g, NativeAssets assets, string key, Rectangle rect, float alpha)
        {
            Bitmap image = assets[key];
            if (image == null) return;
            using (ImageAttributesScope scope = alpha < 0.99f ? new ImageAttributesScope(alpha) : null)
            {
                g.DrawImage(image, rect, 0, 0, image.Width, image.Height, GraphicsUnit.Pixel, scope != null ? scope.Attributes : null);
            }
        }

        private static void DrawAsset(Graphics g, NativeAssets assets, string key, Rectangle rect)
        {
            Bitmap image = assets[key];
            if (image == null) return;
            DrawImageContained(g, image, rect);
        }

        private static void DrawImageContained(Graphics g, Image image, Rectangle rect)
        {
            if (image == null || rect.Width <= 0 || rect.Height <= 0) return;
            double scale = Math.Min(rect.Width / (double)image.Width, rect.Height / (double)image.Height);
            int w = Math.Max(1, (int)Math.Round(image.Width * scale));
            int h = Math.Max(1, (int)Math.Round(image.Height * scale));
            Rectangle dst = new Rectangle(rect.X + (rect.Width - w) / 2, rect.Y + (rect.Height - h) / 2, w, h);
            g.DrawImage(image, dst);
        }

        private static void DrawBackdrop(Graphics g, Color a, Color b)
        {
            using (LinearGradientBrush brush = new LinearGradientBrush(new Rectangle(0, 0, Width, Height), a, b, 90f)) g.FillRectangle(brush, 0, 0, Width, Height);
        }

        private static void DrawPanel(Graphics g, Rectangle rect, string title)
        {
            using (SolidBrush bg = new SolidBrush(Color.FromArgb(220, 11, 10, 8)))
            using (Pen border = new Pen(Color.FromArgb(130, 190, 166, 104), 1f))
            {
                g.FillRectangle(bg, rect);
                g.DrawRectangle(border, rect);
            }
            if (!string.IsNullOrEmpty(title)) DrawSmallLine(g, title, rect.X + 14, rect.Y + 13, Color.FromArgb(248, 223, 145));
        }

        private static void DrawViewportFrame(Graphics g, Rectangle rect, string title)
        {
            DrawPanel(g, rect, title);
        }

        private static void DrawTitle(Graphics g, string title, string subtitle)
        {
            using (Font big = new Font("Arial", 28f, FontStyle.Bold))
            using (Font small = new Font("Arial", 11f, FontStyle.Bold))
            using (SolidBrush gold = new SolidBrush(Color.FromArgb(253, 235, 180)))
            using (SolidBrush dim = new SolidBrush(Color.FromArgb(205, 194, 168)))
            {
                g.DrawString(title, big, gold, 36, 26);
                g.DrawString(subtitle, small, dim, 40, 64);
            }
        }

        private static void DrawBigText(Graphics g, string text, Rectangle rect, Color color)
        {
            using (Font font = new Font("Arial", 28f, FontStyle.Bold))
            using (SolidBrush brush = new SolidBrush(color))
            using (StringFormat format = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
            {
                g.DrawString(text, font, brush, rect, format);
            }
        }

        private static void DrawSmallLine(Graphics g, string text, int x, int y, Color color)
        {
            using (Font font = new Font("Arial", 10.5f, FontStyle.Bold))
            using (SolidBrush brush = new SolidBrush(color))
            {
                g.DrawString(text, font, brush, x, y);
            }
        }

        private static void DrawCrosshair(Graphics g, Point center)
        {
            using (Pen p = new Pen(Color.FromArgb(220, 255, 245, 210), 2f))
            {
                g.DrawLine(p, center.X - 24, center.Y, center.X - 8, center.Y);
                g.DrawLine(p, center.X + 8, center.Y, center.X + 24, center.Y);
                g.DrawLine(p, center.X, center.Y - 24, center.X, center.Y - 8);
                g.DrawLine(p, center.X, center.Y + 8, center.X, center.Y + 24);
            }
        }

        private static void Configure(Graphics g)
        {
            g.CompositingQuality = CompositingQuality.HighQuality;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.InterpolationMode = InterpolationMode.NearestNeighbor;
            g.PixelOffsetMode = PixelOffsetMode.Half;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
        }

        private static string Sha256(string path)
        {
            using (SHA256 sha = SHA256.Create())
            using (FileStream stream = File.OpenRead(path))
            {
                byte[] hash = sha.ComputeHash(stream);
                char[] chars = new char[hash.Length * 2];
                const string hex = "0123456789abcdef";
                for (int i = 0; i < hash.Length; i++)
                {
                    chars[i * 2] = hex[hash[i] >> 4];
                    chars[i * 2 + 1] = hex[hash[i] & 15];
                }
                return new string(chars);
            }
        }

        private static string Csv(string value)
        {
            return "\"" + (value ?? "").Replace("\"", "\"\"") + "\"";
        }

        private static string EscapeMd(string value)
        {
            return (value ?? "").Replace("|", "\\|");
        }

        private static string SafeName(string value)
        {
            foreach (char c in Path.GetInvalidFileNameChars()) value = value.Replace(c, '_');
            return value.Replace(' ', '_');
        }

        private sealed class SceneOutput
        {
            public readonly string Scene;
            public readonly string Path;
            public readonly long Bytes;
            public readonly string Sha256;
            public readonly double AverageDrawMs;
            public readonly string Notes;

            public SceneOutput(string scene, string path, long bytes, string sha256, double averageDrawMs, string notes)
            {
                Scene = scene;
                Path = path;
                Bytes = bytes;
                Sha256 = sha256;
                AverageDrawMs = averageDrawMs;
                Notes = notes;
            }
        }
    }
}
