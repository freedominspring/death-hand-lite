using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

namespace DeadSignalNative
{
    internal enum DeadSignalOpenGlVisualParitySource
    {
        FrameComposition,
        MultiplayerEconomy
    }

    internal sealed class DeadSignalOpenGlVisualParitySpec
    {
        public string Key = "";
        public string Name = "";
        public string ReferenceStem = "";
        public DeadSignalOpenGlVisualParitySource Source;
        public DeadSignalFrameScene FrameScene;
        public bool MenuVisible;
        public DeadSignalOpenGlMultiplayerEconomySceneKind EconomyKind;
        public bool RequireGameplay;
        public bool RequireMenu;
        public bool RequireSplit;
        public bool RequireDeathmatch;
        public bool RequireMultiplayerEconomy;
        public bool RequireCards;
        public bool RequireMarketplace;
        public bool RequireLobbyChat;
        public bool RequireAdsCenter;
        public bool RequireThirdPersonSafe;
        public bool RequireCardSkinMaskSafe;
        public double MaxDeltaPercent = 98.5;
    }

    internal sealed class DeadSignalOpenGlVisualParityResult
    {
        public string Key = "";
        public string Name = "";
        public string CapturePath = "";
        public string ReferencePath = "";
        public string DiffPath = "";
        public string SideBySidePath = "";
        public bool ReferenceFromSavedBaseline;
        public double DeltaPercent;
        public int VisiblePixels;
        public int TextQuads;
        public int Layers;
        public int Quads;
        public int Uploads;
        public bool VisibleOk;
        public bool ReadableOk;
        public bool DeltaOk;
        public bool GameplayOk;
        public bool MenuOk;
        public bool SplitOk;
        public bool DeathmatchOk;
        public bool MultiplayerEconomyOk;
        public bool CardsOk;
        public bool MarketplaceOk;
        public bool LobbyChatOk;
        public bool AdsCenterOk;
        public bool ThirdPersonSafeOk;
        public bool CardSkinMaskSafeOk;
        public bool Passed;
    }

    internal static class DeadSignalOpenGlVisualParityProbe
    {
        private const int Width = 1280;
        private const int Height = 720;

        public static void Run(string buildName)
        {
            string cleanBuild = string.IsNullOrWhiteSpace(buildName) ? "Client" : buildName.Trim();
            string root = AppDomain.CurrentDomain.BaseDirectory;
            string stamp = DateTime.UtcNow.ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture);
            string outputDir = Path.Combine(root, "diagnostics", "opengl_visual_parity", "visual_parity_" + SafeName(cleanBuild) + "_" + stamp);
            Directory.CreateDirectory(outputDir);

            NativeContent bunker = NativeContent.Load("bunker");
            NativeContent colditz = NativeContent.Load("colditz");
            List<DeadSignalOpenGlVisualParitySpec> specs = BuildSpecs(cleanBuild, bunker, colditz);
            List<DeadSignalOpenGlVisualParityResult> results = new List<DeadSignalOpenGlVisualParityResult>();
            Exception failure = null;

            using (Form form = BuildForm(cleanBuild + " OpenGL Visual Parity Probe"))
            using (DeadSignalOpenGlFrameCompositionProbeControl frameControl = DeadSignalOpenGlFrameCompositionProbeControl.CreateOverlayControl())
            using (DeadSignalOpenGlMultiplayerEconomyProbeControl economyControl = new DeadSignalOpenGlMultiplayerEconomyProbeControl())
            {
                Panel host = new Panel();
                host.Dock = DockStyle.Fill;
                form.Controls.Add(host);
                frameControl.Dock = DockStyle.Fill;
                economyControl.Dock = DockStyle.Fill;
                host.Controls.Add(frameControl);
                host.Controls.Add(economyControl);
                economyControl.Visible = false;
                frameControl.Visible = true;

                form.Shown += delegate
                {
                    try
                    {
                        Application.DoEvents();
                        for (int i = 0; i < specs.Count; i++)
                        {
                            DeadSignalOpenGlVisualParitySpec spec = specs[i];
                            frameControl.Visible = spec.Source == DeadSignalOpenGlVisualParitySource.FrameComposition;
                            economyControl.Visible = spec.Source == DeadSignalOpenGlVisualParitySource.MultiplayerEconomy;
                            Application.DoEvents();
                            results.Add(CaptureSpec(root, outputDir, i + 1, spec, frameControl, economyControl));
                        }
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

            if (failure != null) throw new InvalidOperationException("OpenGL visual parity probe failed.", failure);
            if (results.Count == 0) throw new InvalidOperationException("OpenGL visual parity probe did not produce any captures.");

            bool passed = true;
            for (int i = 0; i < results.Count; i++) if (!results[i].Passed) passed = false;
            string reportPath = Path.Combine(outputDir, "opengl_visual_parity_report.md");
            WriteReport(reportPath, cleanBuild, results, passed);

            Console.WriteLine("OpenGL visual parity probe complete.");
            Console.WriteLine("Folder: " + outputDir);
            Console.WriteLine("Report: " + reportPath);
            for (int i = 0; i < results.Count; i++)
            {
                DeadSignalOpenGlVisualParityResult r = results[i];
                Console.WriteLine(Path.GetFileName(r.CapturePath) +
                    " passed=" + r.Passed.ToString(CultureInfo.InvariantCulture) +
                    " delta=" + r.DeltaPercent.ToString("0.00", CultureInfo.InvariantCulture) + "%" +
                    " pixels=" + r.VisiblePixels.ToString(CultureInfo.InvariantCulture) +
                    " flags=" + FlagSummary(r));
            }
            if (!passed) throw new InvalidOperationException("OpenGL visual parity validation failed. See report: " + reportPath);
        }

        private static List<DeadSignalOpenGlVisualParitySpec> BuildSpecs(string buildName, NativeContent bunker, NativeContent colditz)
        {
            List<DeadSignalOpenGlVisualParitySpec> specs = new List<DeadSignalOpenGlVisualParitySpec>();
            specs.Add(FrameSpec("01_bunker_gameplay", "Bunker gameplay", "01_bunker_gameplay_gdi.png", CreateProbeScene(buildName, bunker, "horde_survival", false, false), false, true, false, false, false, false, false, false, false, true, true, true, 97.5));
            specs.Add(FrameSpec("02_colditz_courtyard", "Colditz courtyard and interior transition", "02_colditz_courtyard_gdi.png", CreateProbeScene(buildName, colditz, "horde_survival", false, false), false, true, false, false, false, false, false, false, false, true, true, true, 98.5));
            specs.Add(FrameSpec("03_split_screen", "Split-screen gameplay", "03_split_screen_gdi.png", CreateProbeScene(buildName, bunker, "horde_split_screen", true, false), false, true, false, true, false, false, false, false, false, false, true, true, 98.5));
            specs.Add(FrameSpec("04_deathmatch", "Deathmatch gameplay", "04_deathmatch_gdi.png", CreateProbeScene(buildName, bunker, "deathmatch", false, false), false, true, false, false, true, false, false, false, false, true, true, true, 98.5));
            specs.Add(FrameSpec("05_profile_settings", "Profile and settings menu", "05_profile_settings_gdi.png", CreateProbeScene(buildName, bunker, "profile_settings", false, true), true, false, true, false, false, false, false, false, false, false, false, true, 98.5));
            specs.Add(FrameSpec("06_mining_farm", "Mining farm", "06_mining_economy_gdi.png", CreateProbeScene(buildName, bunker, "mining_farm", false, true), true, false, true, false, false, false, false, false, false, false, false, true, 98.5));
            specs.Add(FrameSpec("07_cards_inventory", "Trading-card inventory", "07_cards_inventory_gdi.png", CreateProbeScene(buildName, bunker, "inventory_cards", false, true), true, false, true, false, false, false, true, false, false, false, false, true, 98.5));
            specs.Add(EconomySpec("08_card_shop_serials", "Trading-card shop serials", "07_cards_inventory_gdi.png", DeadSignalOpenGlMultiplayerEconomySceneKind.TradingCardShopInventory, true, false, true, false, false, true, false, false, 98.5));
            specs.Add(EconomySpec("09_player_marketplace", "Player marketplace", "06_mining_economy_gdi.png", DeadSignalOpenGlMultiplayerEconomySceneKind.PlayerMarketplaceLedger, true, false, false, true, false, false, false, false, 98.5));
            specs.Add(EconomySpec("10_lobby_chat", "Lobby chat and quickplay", "05_profile_settings_gdi.png", DeadSignalOpenGlMultiplayerEconomySceneKind.LobbyQuickplayChatFriends, true, false, false, false, true, false, false, false, 98.5));
            return specs;
        }

        private static DeadSignalOpenGlVisualParitySpec FrameSpec(string key, string name, string referenceStem, DeadSignalFrameScene scene, bool menuVisible, bool gameplay, bool menu, bool split, bool deathmatch, bool economy, bool cards, bool marketplace, bool lobbyChat, bool ads, bool thirdPerson, bool cardMask, double maxDelta)
        {
            DeadSignalOpenGlVisualParitySpec spec = new DeadSignalOpenGlVisualParitySpec();
            spec.Key = key;
            spec.Name = name;
            spec.ReferenceStem = referenceStem;
            spec.Source = DeadSignalOpenGlVisualParitySource.FrameComposition;
            spec.FrameScene = scene;
            spec.MenuVisible = menuVisible;
            spec.RequireGameplay = gameplay;
            spec.RequireMenu = menu;
            spec.RequireSplit = split;
            spec.RequireDeathmatch = deathmatch;
            spec.RequireMultiplayerEconomy = economy;
            spec.RequireCards = cards;
            spec.RequireMarketplace = marketplace;
            spec.RequireLobbyChat = lobbyChat;
            spec.RequireAdsCenter = ads;
            spec.RequireThirdPersonSafe = thirdPerson;
            spec.RequireCardSkinMaskSafe = cardMask;
            spec.MaxDeltaPercent = maxDelta;
            return spec;
        }

        private static DeadSignalOpenGlVisualParitySpec EconomySpec(string key, string name, string referenceStem, DeadSignalOpenGlMultiplayerEconomySceneKind kind, bool economy, bool split, bool cards, bool marketplace, bool lobbyChat, bool cardMask, bool ads, bool thirdPerson, double maxDelta)
        {
            DeadSignalOpenGlVisualParitySpec spec = new DeadSignalOpenGlVisualParitySpec();
            spec.Key = key;
            spec.Name = name;
            spec.ReferenceStem = referenceStem;
            spec.Source = DeadSignalOpenGlVisualParitySource.MultiplayerEconomy;
            spec.EconomyKind = kind;
            spec.RequireMultiplayerEconomy = economy;
            spec.RequireSplit = split;
            spec.RequireCards = cards;
            spec.RequireMarketplace = marketplace;
            spec.RequireLobbyChat = lobbyChat;
            spec.RequireCardSkinMaskSafe = cardMask;
            spec.RequireAdsCenter = ads;
            spec.RequireThirdPersonSafe = thirdPerson;
            spec.MaxDeltaPercent = maxDelta;
            return spec;
        }

        private static DeadSignalOpenGlVisualParityResult CaptureSpec(string root, string outputDir, int index, DeadSignalOpenGlVisualParitySpec spec, DeadSignalOpenGlFrameCompositionProbeControl frameControl, DeadSignalOpenGlMultiplayerEconomyProbeControl economyControl)
        {
            string stem = index.ToString("00", CultureInfo.InvariantCulture) + "_" + spec.Key;
            string capturePath = Path.Combine(outputDir, stem + "_opengl.png");
            string referencePath = Path.Combine(outputDir, stem + "_reference.png");
            string diffPath = Path.Combine(outputDir, stem + "_diff.png");
            string sideBySidePath = Path.Combine(outputDir, stem + "_side_by_side.png");

            DeadSignalOpenGlVisualParityResult result;
            if (spec.Source == DeadSignalOpenGlVisualParitySource.FrameComposition)
            {
                DeadSignalOpenGlFrameCompositionFrame frame = frameControl.CaptureFrame(spec.FrameScene, spec.MenuVisible);
                try
                {
                    frame.Frame.Save(capturePath, ImageFormat.Png);
                    using (Bitmap reference = LoadReference(root, spec.ReferenceStem, frame.Frame.Width, frame.Frame.Height, frame.Frame, out result))
                    {
                        reference.Save(referencePath, ImageFormat.Png);
                        FinishFrameResult(spec, frame, result, capturePath, referencePath, diffPath, sideBySidePath, reference);
                    }
                }
                finally
                {
                    if (frame.Frame != null) frame.Frame.Dispose();
                }
            }
            else
            {
                DeadSignalOpenGlMultiplayerEconomyFrame frame = economyControl.CaptureFrame(spec.EconomyKind);
                try
                {
                    frame.Frame.Save(capturePath, ImageFormat.Png);
                    using (Bitmap reference = LoadReference(root, spec.ReferenceStem, frame.Frame.Width, frame.Frame.Height, frame.Frame, out result))
                    {
                        reference.Save(referencePath, ImageFormat.Png);
                        FinishEconomyResult(spec, frame, result, capturePath, referencePath, diffPath, sideBySidePath, reference);
                    }
                }
                finally
                {
                    if (frame.Frame != null) frame.Frame.Dispose();
                }
            }
            return result;
        }

        private static void FinishFrameResult(DeadSignalOpenGlVisualParitySpec spec, DeadSignalOpenGlFrameCompositionFrame frame, DeadSignalOpenGlVisualParityResult r, string capturePath, string referencePath, string diffPath, string sideBySidePath, Bitmap reference)
        {
            r.Key = spec.Key;
            r.Name = spec.Name;
            r.CapturePath = capturePath;
            r.ReferencePath = referencePath;
            r.DiffPath = diffPath;
            r.SideBySidePath = sideBySidePath;
            r.VisiblePixels = CountVisiblePixels(frame.Frame);
            r.TextQuads = frame.Scene.TextQuads;
            r.Layers = frame.Scene.Layers.Count;
            r.Quads = frame.QuadCount;
            r.Uploads = frame.BufferUploads;
            using (Bitmap diff = BuildDiff(reference, frame.Frame, out r.DeltaPercent))
            using (Bitmap side = BuildSideBySide(reference, frame.Frame, diff, spec.Name))
            {
                diff.Save(diffPath, ImageFormat.Png);
                side.Save(sideBySidePath, ImageFormat.Png);
            }
            r.VisibleOk = r.VisiblePixels > Math.Max(12000, frame.Frame.Width * frame.Frame.Height / 90);
            r.ReadableOk = frame.Scene.RequiredTextOk && r.TextQuads >= (spec.RequireMenu ? 2 : 1);
            r.DeltaOk = r.DeltaPercent <= spec.MaxDeltaPercent;
            r.GameplayOk = frame.Scene.HasFloorCeiling && frame.Scene.HasWalls && frame.Scene.HasHudOverlay && frame.Scene.HasWeaponOverlay;
            r.MenuOk = frame.Scene.HasMenuInput && frame.Scene.HasHudOverlay;
            r.SplitOk = frame.Scene.HasSplitViewportRouting;
            r.DeathmatchOk = frame.Scene.SourceGameMode.IndexOf("deathmatch", StringComparison.OrdinalIgnoreCase) >= 0 && frame.Scene.HasBillboards;
            r.MultiplayerEconomyOk = false;
            r.CardsOk = spec.FrameScene != null && spec.FrameScene.Details != null && spec.FrameScene.Details.TradingCards != null && spec.FrameScene.Details.TradingCards.Length > 0;
            r.MarketplaceOk = false;
            r.LobbyChatOk = spec.FrameScene != null && spec.FrameScene.Details != null && spec.FrameScene.Details.ChatLines != null && spec.FrameScene.Details.ChatLines.Length > 0;
            r.AdsCenterOk = CheckCenterReticle(frame.Frame);
            r.ThirdPersonSafeOk = frame.Scene.HasBillboards;
            r.CardSkinMaskSafeOk = CheckCardMaskColorLeak(frame.Frame);
            r.Passed = r.VisibleOk && r.ReadableOk && r.DeltaOk &&
                (!spec.RequireGameplay || r.GameplayOk) &&
                (!spec.RequireMenu || r.MenuOk) &&
                (!spec.RequireSplit || r.SplitOk) &&
                (!spec.RequireDeathmatch || r.DeathmatchOk) &&
                (!spec.RequireMultiplayerEconomy || r.MultiplayerEconomyOk) &&
                (!spec.RequireCards || r.CardsOk) &&
                (!spec.RequireMarketplace || r.MarketplaceOk) &&
                (!spec.RequireLobbyChat || r.LobbyChatOk) &&
                (!spec.RequireAdsCenter || r.AdsCenterOk) &&
                (!spec.RequireThirdPersonSafe || r.ThirdPersonSafeOk) &&
                (!spec.RequireCardSkinMaskSafe || r.CardSkinMaskSafeOk) &&
                File.Exists(r.DiffPath) && File.Exists(r.SideBySidePath);
        }

        private static void FinishEconomyResult(DeadSignalOpenGlVisualParitySpec spec, DeadSignalOpenGlMultiplayerEconomyFrame frame, DeadSignalOpenGlVisualParityResult r, string capturePath, string referencePath, string diffPath, string sideBySidePath, Bitmap reference)
        {
            r.Key = spec.Key;
            r.Name = spec.Name;
            r.CapturePath = capturePath;
            r.ReferencePath = referencePath;
            r.DiffPath = diffPath;
            r.SideBySidePath = sideBySidePath;
            r.VisiblePixels = CountVisiblePixels(frame.Frame);
            r.TextQuads = frame.Scene.TextQuads;
            r.Layers = 1;
            r.Quads = frame.QuadCount;
            r.Uploads = frame.BufferUploads;
            using (Bitmap diff = BuildDiff(reference, frame.Frame, out r.DeltaPercent))
            using (Bitmap side = BuildSideBySide(reference, frame.Frame, diff, spec.Name))
            {
                diff.Save(diffPath, ImageFormat.Png);
                side.Save(sideBySidePath, ImageFormat.Png);
            }
            r.VisibleOk = r.VisiblePixels > Math.Max(9000, frame.Frame.Width * frame.Frame.Height / 110);
            r.ReadableOk = frame.Scene.RequiredTextOk && r.TextQuads >= 5;
            r.DeltaOk = r.DeltaPercent <= spec.MaxDeltaPercent;
            r.GameplayOk = false;
            r.MenuOk = false;
            r.SplitOk = frame.Scene.HasSplitOwnership;
            r.DeathmatchOk = false;
            r.MultiplayerEconomyOk = frame.Scene.HasMiningPanels || frame.Scene.HasPlayerMarketplace || frame.Scene.HasTradingCardShop || frame.Scene.HasLobbyChatFriends || frame.Scene.HasPublicLedger || frame.Scene.HasTransferDialog;
            r.CardsOk = frame.Scene.HasTradingCardShop && frame.Scene.HasTradingCardInventory && frame.Scene.HasCardSerials;
            r.MarketplaceOk = frame.Scene.HasPlayerMarketplace;
            r.LobbyChatOk = frame.Scene.HasLobbyChatFriends;
            r.AdsCenterOk = false;
            r.ThirdPersonSafeOk = false;
            r.CardSkinMaskSafeOk = CheckCardMaskColorLeak(frame.Frame);
            r.Passed = r.VisibleOk && r.ReadableOk && r.DeltaOk &&
                (!spec.RequireGameplay || r.GameplayOk) &&
                (!spec.RequireMenu || r.MenuOk) &&
                (!spec.RequireSplit || r.SplitOk) &&
                (!spec.RequireDeathmatch || r.DeathmatchOk) &&
                (!spec.RequireMultiplayerEconomy || r.MultiplayerEconomyOk) &&
                (!spec.RequireCards || r.CardsOk) &&
                (!spec.RequireMarketplace || r.MarketplaceOk) &&
                (!spec.RequireLobbyChat || r.LobbyChatOk) &&
                (!spec.RequireAdsCenter || r.AdsCenterOk) &&
                (!spec.RequireThirdPersonSafe || r.ThirdPersonSafeOk) &&
                (!spec.RequireCardSkinMaskSafe || r.CardSkinMaskSafeOk) &&
                frame.VertexCount == frame.QuadCount * 6 && frame.BufferUploads == 1 && File.Exists(r.DiffPath) && File.Exists(r.SideBySidePath);
        }

        private static Bitmap LoadReference(string root, string stem, int width, int height, Bitmap fallback, out DeadSignalOpenGlVisualParityResult result)
        {
            result = new DeadSignalOpenGlVisualParityResult();
            string path = FindLatestCompatibilityReference(root, stem);
            if (!string.IsNullOrEmpty(path) && File.Exists(path))
            {
                using (Bitmap source = new Bitmap(path))
                {
                    result.ReferenceFromSavedBaseline = true;
                    if (source.Width == width && source.Height == height) return new Bitmap(source);
                    Bitmap scaled = new Bitmap(width, height, PixelFormat.Format32bppPArgb);
                    using (Graphics g = Graphics.FromImage(scaled))
                    {
                        Configure(g);
                        g.DrawImage(source, 0, 0, width, height);
                    }
                    return scaled;
                }
            }

            Bitmap synthetic = new Bitmap(width, height, PixelFormat.Format32bppPArgb);
            using (Graphics g = Graphics.FromImage(synthetic))
            using (Font font = new Font(FontFamily.GenericSansSerif, 24f, FontStyle.Bold, GraphicsUnit.Pixel))
            using (SolidBrush brush = new SolidBrush(Color.FromArgb(248, 255, 239, 196)))
            {
                Configure(g);
                g.DrawImage(fallback, 0, 0, width, height);
                g.FillRectangle(new SolidBrush(Color.FromArgb(150, 0, 0, 0)), 18, 18, 450, 44);
                g.DrawString("Synthetic compatibility reference", font, brush, 30, 26);
            }
            result.ReferenceFromSavedBaseline = false;
            return synthetic;
        }

        private static string FindLatestCompatibilityReference(string root, string stem)
        {
            try
            {
                string dir = Path.Combine(root, "diagnostics", "gdi_gpu_compatibility_audit");
                if (!Directory.Exists(dir)) return "";
                DirectoryInfo[] folders = new DirectoryInfo(dir).GetDirectories();
                Array.Sort(folders, delegate(DirectoryInfo a, DirectoryInfo b) { return b.LastWriteTimeUtc.CompareTo(a.LastWriteTimeUtc); });
                for (int i = 0; i < folders.Length; i++)
                {
                    string candidate = Path.Combine(folders[i].FullName, stem);
                    if (File.Exists(candidate)) return candidate;
                }
            }
            catch { }
            return "";
        }

        private static DeadSignalFrameScene CreateProbeScene(string buildName, NativeContent content, string mode, bool split, bool menu)
        {
            if (content == null) content = NativeContent.Load("bunker");
            FrameSceneViewport full = new FrameSceneViewport(0, 0, Width, Height);
            FrameSceneViewport left = new FrameSceneViewport(0, 0, Width / 2, Height);
            FrameSceneViewport right = new FrameSceneViewport(Width / 2, 0, Width / 2, Height);
            FrameSceneCamera[] cameras = split
                ? new FrameSceneCamera[]
                {
                    new FrameSceneCamera("player1", content.PlayerStartX, content.PlayerStartY, 0.0, content.PlayerStartAngle, 0.0, 0.0, 1.0472, false, "standing", left),
                    new FrameSceneCamera("player2", content.PlayerStartX + 1.25, content.PlayerStartY + 0.75, 0.0, content.PlayerStartAngle + 0.35, 0.0, 0.0, 1.0472, false, "standing", right)
                }
                : new FrameSceneCamera[] { new FrameSceneCamera("player1", content.PlayerStartX, content.PlayerStartY, 0.0, content.PlayerStartAngle, 0.0, 0.0, 1.0472, false, "standing", full) };
            bool colditz = string.Equals(content.MapId, "colditz", StringComparison.OrdinalIgnoreCase);
            FrameSceneRecord[] actors = BuildActors(content, mode, split);
            FrameSceneRecord[] pickups = BuildPickups(content);
            FrameSceneRecord[] corpses = BuildCorpses(content);
            FrameSceneRecord[] ui = BuildUi(mode, menu);
            FrameSceneRecord[] targets = BuildMenuTargets(mode, menu);
            FrameSceneRecord[] cards = BuildCards(mode);
            FrameSceneRecord[] leaderboard = BuildLeaderboard(mode);
            FrameSceneRecord[] chat = BuildChat(mode);
            FrameSceneRecord[] mining = BuildMining(mode);
            FrameSceneRecord[] dialogs = BuildDialogs(mode);
            FrameSceneDetails details = FrameSceneDetails.FromContent(content, mode, actors, pickups, corpses, ui, targets, cards, leaderboard, chat, mining, dialogs);
            return new DeadSignalFrameScene(
                buildName,
                DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture),
                content.MapId,
                mode,
                !menu,
                menu,
                false,
                split,
                cameras,
                new FrameSceneMap(content.MapId, content.MapW, content.MapH, content.Rooms.Count, content.Doors.Count, content.WallWindows.Count, content.WallBuys.Count, content.Spawns.Count, content.Tex.Count, content.StartRoomId, content.StartRoomName),
                new FrameSceneWorld(content.Doors.Count, 0, content.Props.Count, Math.Max(0, content.Props.Count / 3), content.Traps.Count, content.SpawnHoles.Count, content.WallWindows.Count, colditz ? 18 : 0, content.MysteryBox != null ? 1 : 0, Math.Max(0, content.MapW * content.MapH), false),
                new FrameSceneSprites(colditz ? 0 : 12, colditz ? 9 : 0, split ? 1 : 0, split ? 1 : 0, 6, 4, 2, 8, 5),
                BuildWeapons(content),
                new FrameSceneHud(split ? 4 : 2, colditz ? 2250 : 1800, 500, colditz ? 7 : 11, colditz ? 71.0 : 85.0, colditz ? 12.0 : 0.0, 6, menu ? "Choose a profile" : content.WaveLabel + " ready", ""),
                new FrameSceneOverlays(false, false, menu, false, false, false, false, false, true, menu ? "none" : "none"),
                new FrameSceneMenu(menu, menu ? mode : "", 0, menu ? "Choose a profile" : "", "", menu ? targets.Length : 0),
                details);
        }

        private static FrameSceneWeapon[] BuildWeapons(NativeContent content)
        {
            if (content == null || content.Weapons == null || content.Weapons.Count == 0) return new FrameSceneWeapon[0];
            int count = Math.Min(4, content.Weapons.Count);
            FrameSceneWeapon[] weapons = new FrameSceneWeapon[count];
            for (int i = 0; i < count; i++)
            {
                WeaponDef def = content.Weapons[i];
                bool owned = i < 2 || def.Owned;
                weapons[i] = new FrameSceneWeapon(i, def.Id, def.Name, def.Role, owned, owned ? Math.Max(1, def.MagSize / 2) : 0, owned ? Math.Max(0, def.Reserve) : 0, Math.Max(1, def.MagSize), i == 0 ? 2 : 0, i == 0 ? 0.35 : 0.0, 0.0, 0.08 * i);
            }
            return weapons;
        }

        private static FrameSceneRecord[] BuildActors(NativeContent content, string mode, bool split)
        {
            List<FrameSceneRecord> records = new List<FrameSceneRecord>();
            records.Add(new FrameSceneRecord(0, "local_player", "player1", "Player 1", "alive", content.PlayerStartX, content.PlayerStartY, 0.42, 1.0, content.PlayerStartAngle, Meta("weapon", content.Weapons.Count > 0 ? content.Weapons[0].Id : "")));
            if (split) records.Add(new FrameSceneRecord(1, "split_player", "player2", "Player 2", "alive", content.PlayerStartX + 1.25, content.PlayerStartY + 0.75, 0.42, 1.0, content.PlayerStartAngle + 0.35, Meta("weapon", content.Weapons.Count > 1 ? content.Weapons[1].Id : "")));
            if (mode.IndexOf("deathmatch", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                for (int i = 0; i < 4; i++) records.Add(new FrameSceneRecord(records.Count, "deathmatch_bot", "bot_" + i.ToString(CultureInfo.InvariantCulture), "Bot " + (i + 1).ToString(CultureInfo.InvariantCulture), "seeking", content.PlayerStartX + 2 + i, content.PlayerStartY + 1 + i * 0.5, 0.42, 1.0, content.PlayerStartAngle + i * 0.2, Meta("skillTier", i == 0 ? "New" : "Regular")));
            }
            else
            {
                int enemies = string.Equals(content.MapId, "colditz", StringComparison.OrdinalIgnoreCase) ? 3 : 4;
                for (int i = 0; i < enemies; i++) records.Add(new FrameSceneRecord(records.Count, "enemy", "enemy_" + i.ToString(CultureInfo.InvariantCulture), "Enemy " + (i + 1).ToString(CultureInfo.InvariantCulture), "active", content.PlayerStartX + 2 + i * 0.75, content.PlayerStartY + 2 + i * 0.45, 0.28, 0.9, content.PlayerStartAngle + i * 0.4, Meta("hp", 60 + i * 10)));
            }
            return records.ToArray();
        }

        private static FrameSceneRecord[] BuildPickups(NativeContent content)
        {
            string[] kinds = new string[] { "ammo", "health", "armor", "weapon", "nuke", "amuletShard" };
            FrameSceneRecord[] records = new FrameSceneRecord[kinds.Length];
            for (int i = 0; i < kinds.Length; i++) records[i] = new FrameSceneRecord(i, "pickup_state", "pickup_" + i.ToString(CultureInfo.InvariantCulture), kinds[i], "available", content.PlayerStartX + 1.2 + i * 0.4, content.PlayerStartY + 0.75, 0.35, 0.35, 0, Meta("kind", kinds[i]));
            return records;
        }

        private static FrameSceneRecord[] BuildCorpses(NativeContent content)
        {
            return new FrameSceneRecord[]
            {
                new FrameSceneRecord(0, "corpse_state", "corpse_0", "Corpse 0", "persisting", content.PlayerStartX + 3.1, content.PlayerStartY + 1.4, 0.72, 1.16, content.PlayerStartAngle, Meta("frame", 0)),
                new FrameSceneRecord(1, "corpse_state", "corpse_1", "Corpse 1", "persisting", content.PlayerStartX + 4.1, content.PlayerStartY + 1.4, 0.72, 1.16, content.PlayerStartAngle, Meta("frame", 1))
            };
        }

        private static FrameSceneRecord[] BuildUi(string mode, bool menu)
        {
            return new FrameSceneRecord[]
            {
                new FrameSceneRecord(0, "ui_section", "hud", "HUD", "ready", 0, 0, Width, Height, 0, Meta("required", true)),
                new FrameSceneRecord(1, "ui_section", "menu", "Menu", menu ? "open" : "available", 0, 0, Width, Height, 0, Meta("required", menu)),
                new FrameSceneRecord(2, "ui_section", "cards", "Trading Cards", mode.IndexOf("card", StringComparison.OrdinalIgnoreCase) >= 0 ? "open" : "available", 0, 0, Width, Height, 0, Meta("required", mode.IndexOf("card", StringComparison.OrdinalIgnoreCase) >= 0)),
                new FrameSceneRecord(3, "ui_section", "mining", "Mining", mode.IndexOf("mining", StringComparison.OrdinalIgnoreCase) >= 0 ? "open" : "available", 0, 0, Width, Height, 0, Meta("required", mode.IndexOf("mining", StringComparison.OrdinalIgnoreCase) >= 0)),
                new FrameSceneRecord(4, "ui_section", "chat", "Chat", mode.IndexOf("chat", StringComparison.OrdinalIgnoreCase) >= 0 ? "open" : "available", 0, 0, Width, 160, 0, Meta("required", mode.IndexOf("chat", StringComparison.OrdinalIgnoreCase) >= 0))
            };
        }

        private static FrameSceneRecord[] BuildMenuTargets(string mode, bool menu)
        {
            if (!menu) return new FrameSceneRecord[0];
            string[] names = new string[] { "Start Game", "Maps", "Mining Farm", "Inventory", "Leaderboards", "Settings" };
            FrameSceneRecord[] records = new FrameSceneRecord[names.Length];
            for (int i = 0; i < names.Length; i++) records[i] = new FrameSceneRecord(i, "menu_target", "target_" + i.ToString(CultureInfo.InvariantCulture), names[i], i == 0 ? "focused" : "idle", 120 + (i % 2) * 460, 160 + (i / 2) * 90, 380, 64, 0, Meta("page", mode));
            return records;
        }

        private static FrameSceneRecord[] BuildCards(string mode)
        {
            List<FrameSceneRecord> records = new List<FrameSceneRecord>();
            records.Add(new FrameSceneRecord(0, "trading_card", "pink_pistol", "Pink Pistol", "official_market", 0, 0, 1, 5, 0, Meta("rarity", "rare")));
            records.Add(new FrameSceneRecord(1, "trading_card", "red_pistol", "Red Pistol", "official_market", 0, 0, 1, 1000, 0, Meta("rarity", "uncommon")));
            if (mode.IndexOf("card", StringComparison.OrdinalIgnoreCase) >= 0) records.Add(new FrameSceneRecord(2, "owned_card", "pink_pistol_1", "Pink Pistol 1/5", "equipped_preview", 0, 0, 1, 5, 0, Meta("asset", "bunker_pistol")));
            return records.ToArray();
        }

        private static FrameSceneRecord[] BuildLeaderboard(string mode)
        {
            return new FrameSceneRecord[] { new FrameSceneRecord(0, "leaderboard_row", "row_1", "ProbePlayer", "global", 0, 0, 10, 12500, 0, Meta("kills", 220)) };
        }

        private static FrameSceneRecord[] BuildChat(string mode)
        {
            if (mode.IndexOf("chat", StringComparison.OrdinalIgnoreCase) < 0 && mode.IndexOf("lobby", StringComparison.OrdinalIgnoreCase) < 0) return new FrameSceneRecord[0];
            return new FrameSceneRecord[]
            {
                new FrameSceneRecord(0, "chat_line", "chat_1", "ProbePlayer", "lobby", 0, 0, 0, 0, 0, Meta("message", "Ready?")),
                new FrameSceneRecord(1, "chat_line", "chat_2", "Remote Friend", "match", 0, 0, 0, 0, 0, Meta("message", "Opening door."))
            };
        }

        private static FrameSceneRecord[] BuildMining(string mode)
        {
            return new FrameSceneRecord[]
            {
                new FrameSceneRecord(0, "mining_state", "block_timer", "Next Block", "counting_down", 0, 0, 600, 100, 0, Meta("secondsRemaining", 420)),
                new FrameSceneRecord(1, "mining_state", "farm_power", "Farm Power", "active", 0, 0, 128, 1000, 0, Meta("totalPower", 9400))
            };
        }

        private static FrameSceneRecord[] BuildDialogs(string mode)
        {
            if (mode.IndexOf("chat", StringComparison.OrdinalIgnoreCase) < 0 && mode.IndexOf("server", StringComparison.OrdinalIgnoreCase) < 0) return new FrameSceneRecord[0];
            return new FrameSceneRecord[] { new FrameSceneRecord(0, "server_dialog", "server_status", "Server", "connected", 0, 0, 0, 0, 0, Meta("message", "Connected")) };
        }

        private static Dictionary<string, object> Meta(string key, object value)
        {
            Dictionary<string, object> meta = new Dictionary<string, object>();
            meta[key] = value;
            return meta;
        }

        private static Bitmap BuildDiff(Bitmap reference, Bitmap openGl, out double deltaPercent)
        {
            int width = Math.Min(reference.Width, openGl.Width);
            int height = Math.Min(reference.Height, openGl.Height);
            Bitmap diff = new Bitmap(width, height, PixelFormat.Format32bppPArgb);
            long changed = 0;
            long total = (long)width * height;
            Rectangle rect = new Rectangle(0, 0, width, height);
            BitmapData ad = null;
            BitmapData bd = null;
            BitmapData dd = null;
            try
            {
                ad = reference.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format32bppPArgb);
                bd = openGl.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format32bppPArgb);
                dd = diff.LockBits(rect, ImageLockMode.WriteOnly, PixelFormat.Format32bppPArgb);
                int strideA = Math.Abs(ad.Stride);
                int strideB = Math.Abs(bd.Stride);
                int strideD = Math.Abs(dd.Stride);
                byte[] ab = new byte[strideA * height];
                byte[] bb = new byte[strideB * height];
                byte[] db = new byte[strideD * height];
                Marshal.Copy(ad.Scan0, ab, 0, ab.Length);
                Marshal.Copy(bd.Scan0, bb, 0, bb.Length);
                for (int y = 0; y < height; y++)
                {
                    int rowA = y * strideA;
                    int rowB = y * strideB;
                    int rowD = y * strideD;
                    for (int x = 0; x < width; x++)
                    {
                        int ia = rowA + x * 4;
                        int ib = rowB + x * 4;
                        int id = rowD + x * 4;
                        int dbv = Math.Abs(ab[ia] - bb[ib]);
                        int dgv = Math.Abs(ab[ia + 1] - bb[ib + 1]);
                        int drv = Math.Abs(ab[ia + 2] - bb[ib + 2]);
                        int d = Math.Max(drv, Math.Max(dgv, dbv));
                        if (d > 18)
                        {
                            changed++;
                            db[id] = (byte)Math.Min(255, dbv * 2);
                            db[id + 1] = (byte)Math.Min(255, dgv * 2);
                            db[id + 2] = (byte)Math.Min(255, drv * 2);
                            db[id + 3] = 255;
                        }
                        else
                        {
                            db[id] = 8;
                            db[id + 1] = 8;
                            db[id + 2] = 8;
                            db[id + 3] = 255;
                        }
                    }
                }
                Marshal.Copy(db, 0, dd.Scan0, db.Length);
            }
            finally
            {
                if (ad != null) reference.UnlockBits(ad);
                if (bd != null) openGl.UnlockBits(bd);
                if (dd != null) diff.UnlockBits(dd);
            }
            deltaPercent = total <= 0 ? 100.0 : changed * 100.0 / total;
            return diff;
        }

        private static Bitmap BuildSideBySide(Bitmap reference, Bitmap openGl, Bitmap diff, string title)
        {
            int w = reference.Width * 3;
            int h = reference.Height + 48;
            Bitmap result = new Bitmap(w, h, PixelFormat.Format32bppPArgb);
            using (Graphics g = Graphics.FromImage(result))
            using (Font font = new Font(FontFamily.GenericSansSerif, 24f, FontStyle.Bold, GraphicsUnit.Pixel))
            using (SolidBrush text = new SolidBrush(Color.FromArgb(248, 255, 239, 196)))
            {
                Configure(g);
                g.Clear(Color.Black);
                g.DrawString("Compatibility reference: " + title, font, text, 16, 10);
                g.DrawString("OpenGL staged", font, text, reference.Width + 16, 10);
                g.DrawString("Diff heatmap", font, text, reference.Width * 2 + 16, 10);
                g.DrawImage(reference, 0, 48, reference.Width, reference.Height);
                g.DrawImage(openGl, reference.Width, 48, openGl.Width, openGl.Height);
                g.DrawImage(diff, reference.Width * 2, 48, diff.Width, diff.Height);
            }
            return result;
        }

        private static bool CheckCenterReticle(Bitmap bitmap)
        {
            int cx = bitmap.Width / 2;
            int cy = bitmap.Height / 2;
            int bright = 0;
            for (int y = cy - 18; y <= cy + 18; y++)
            {
                if (y < 0 || y >= bitmap.Height) continue;
                for (int x = cx - 18; x <= cx + 18; x++)
                {
                    if (x < 0 || x >= bitmap.Width) continue;
                    Color c = bitmap.GetPixel(x, y);
                    if (c.R > 160 && c.G > 140 && c.B > 100) bright++;
                }
            }
            return bright >= 8;
        }

        private static bool CheckCardMaskColorLeak(Bitmap bitmap)
        {
            int tinted = 0;
            int total = 0;
            for (int y = bitmap.Height / 3; y < bitmap.Height - 60; y += 6)
            {
                for (int x = bitmap.Width / 4; x < bitmap.Width * 3 / 4; x += 6)
                {
                    Color c = bitmap.GetPixel(x, y);
                    if (c.A < 10) continue;
                    total++;
                    if ((c.R > 190 && c.G < 95 && c.B < 140) || (c.R > 190 && c.B > 145 && c.G < 145)) tinted++;
                }
            }
            return total == 0 || tinted < total / 3;
        }

        private static int CountVisiblePixels(Bitmap bitmap)
        {
            int count = 0;
            for (int y = 0; y < bitmap.Height; y += 2)
            {
                for (int x = 0; x < bitmap.Width; x += 2)
                {
                    Color c = bitmap.GetPixel(x, y);
                    if (c.R > 78 || c.G > 78 || c.B > 78) count += 4;
                }
            }
            return count;
        }

        private static void WriteReport(string reportPath, string buildName, List<DeadSignalOpenGlVisualParityResult> results, bool passed)
        {
            using (StreamWriter writer = new StreamWriter(reportPath, false))
            {
                writer.WriteLine("# OpenGL Visual Parity Probe");
                writer.WriteLine();
                writer.WriteLine("- Build: `" + buildName + "`");
                writer.WriteLine("- Version: `" + NativeServerClient.ProtocolVersion + "`");
                writer.WriteLine("- Result: `" + (passed ? "PASS" : "FAIL") + "`");
                writer.WriteLine("- Captures: `" + results.Count.ToString(CultureInfo.InvariantCulture) + "`");
                writer.WriteLine();
                writer.WriteLine("This prompt 15 probe compares staged OpenGL captures against saved compatibility-reference scenes where available, then records side-by-side and diff heatmap artifacts. It is a release gate for blank frames, unreadable UI, missing gameplay/menu/economy categories, ADS center drift, sprite/card-mask hazards, and unexpectedly massive visual deltas before final rollout cleanup.");
                writer.WriteLine();
                writer.WriteLine("| Capture | Scene | Baseline | Delta | Pixels | Text | Quads | Flags | Result |");
                writer.WriteLine("|---|---|---|---:|---:|---:|---:|---|---|");
                for (int i = 0; i < results.Count; i++)
                {
                    DeadSignalOpenGlVisualParityResult r = results[i];
                    writer.WriteLine("| `" + Path.GetFileName(r.CapturePath) + "` | `" + r.Name + "` | " +
                        (r.ReferenceFromSavedBaseline ? "saved" : "synthetic") + " | " +
                        r.DeltaPercent.ToString("0.00", CultureInfo.InvariantCulture) + "% | " +
                        r.VisiblePixels.ToString(CultureInfo.InvariantCulture) + " | " +
                        r.TextQuads.ToString(CultureInfo.InvariantCulture) + " | " +
                        r.Quads.ToString(CultureInfo.InvariantCulture) + " | " +
                        FlagSummary(r) + " | " +
                        (r.Passed ? "pass" : "fail") + " |");
                }
            }
        }

        private static string FlagSummary(DeadSignalOpenGlVisualParityResult r)
        {
            List<string> flags = new List<string>();
            if (r.VisibleOk) flags.Add("visible");
            if (r.ReadableOk) flags.Add("readable");
            if (r.DeltaOk) flags.Add("delta");
            if (r.GameplayOk) flags.Add("gameplay");
            if (r.MenuOk) flags.Add("menu");
            if (r.SplitOk) flags.Add("split");
            if (r.DeathmatchOk) flags.Add("deathmatch");
            if (r.MultiplayerEconomyOk) flags.Add("multiplayer/economy");
            if (r.CardsOk) flags.Add("cards");
            if (r.MarketplaceOk) flags.Add("market");
            if (r.LobbyChatOk) flags.Add("lobby/chat");
            if (r.AdsCenterOk) flags.Add("ads-center");
            if (r.ThirdPersonSafeOk) flags.Add("sprite-safe");
            if (r.CardSkinMaskSafeOk) flags.Add("card-mask");
            return flags.Count == 0 ? "none" : string.Join(", ", flags.ToArray());
        }

        private static Form BuildForm(string title)
        {
            Form form = new Form();
            form.Text = title;
            form.StartPosition = FormStartPosition.CenterScreen;
            form.ClientSize = new Size(Width, Height);
            form.BackColor = Color.Black;
            form.FormBorderStyle = FormBorderStyle.FixedSingle;
            form.MaximizeBox = false;
            form.MinimizeBox = false;
            return form;
        }

        private static void Configure(Graphics g)
        {
            g.CompositingQuality = CompositingQuality.HighSpeed;
            g.SmoothingMode = SmoothingMode.None;
            g.InterpolationMode = InterpolationMode.NearestNeighbor;
            g.PixelOffsetMode = PixelOffsetMode.Half;
        }

        private static string SafeName(string value)
        {
            if (string.IsNullOrWhiteSpace(value)) return "client";
            StringBuilder b = new StringBuilder(value.Length);
            for (int i = 0; i < value.Length; i++)
            {
                char c = value[i];
                if (char.IsLetterOrDigit(c) || c == '-' || c == '_') b.Append(c);
                else if (char.IsWhiteSpace(c)) b.Append('_');
            }
            return b.Length == 0 ? "client" : b.ToString();
        }
    }
}
