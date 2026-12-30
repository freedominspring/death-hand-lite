using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Windows.Forms;

namespace DeadSignalNative
{
    internal enum DeadSignalOpenGlMenuInputSceneKind
    {
        MainMenuNavigation,
        ProfileSettingsControls,
        TradingCardInventory,
        MiningFarmMarketplace,
        LobbyChatFriends,
        ServerErrorDialog
    }

    internal sealed class DeadSignalOpenGlMenuInputScene
    {
        public readonly int Width;
        public readonly int Height;
        public readonly List<DeadSignalOpenGlWallQuad> Quads = new List<DeadSignalOpenGlWallQuad>();
        public bool RequiredTextOk = true;
        public int TextQuads;
        public int MinQuads = 36;
        public bool HasTextAtlasCache;
        public bool HasControllerFocus;
        public bool HasMouseFocus;
        public bool HasHitTargets;
        public bool HasNavigationPrompts;
        public bool HasProfileSelection;
        public bool HasSettingsPanel;
        public bool HasTextEntry;
        public bool HasTradingCards;
        public bool HasCardStack;
        public bool HasMiningFarm;
        public bool HasMarketplace;
        public bool HasChatInput;
        public bool HasLobbyFriends;
        public bool HasServerDialog;

        public DeadSignalOpenGlMenuInputScene(int width, int height)
        {
            Width = Math.Max(1, width);
            Height = Math.Max(1, height);
        }
    }

    internal sealed class DeadSignalOpenGlMenuInputProbeControl : Control
    {
        private DeadSignalOpenGlContext context;
        private DeadSignalOpenGlWallBatchRenderer renderer;

        public bool VSync = true;
        public string Error = "";

        public DeadSignalOpenGlStatus Status
        {
            get { return context != null ? context.Status : new DeadSignalOpenGlStatus(); }
        }

        public DeadSignalOpenGlMenuInputProbeControl()
        {
            SetStyle(ControlStyles.Opaque | ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint, true);
            BackColor = Color.Black;
            TabStop = false;
        }

        public DeadSignalOpenGlMenuInputFrame CaptureFrame(DeadSignalOpenGlMenuInputSceneKind kind)
        {
            if (!IsHandleCreated) CreateControl();
            if (context == null) context = new DeadSignalOpenGlContext(this);
            DeadSignalOpenGlMenuInputFrame frame = null;
            string renderError;
            bool ok = context.Render(Color.FromArgb(7, 8, 10), VSync, delegate(DeadSignalOpenGlFunctionLoader loader, int width, int height)
            {
                if (renderer == null) renderer = new DeadSignalOpenGlWallBatchRenderer(loader);
                bool cacheHit;
                DeadSignalOpenGlMenuTextAtlas atlas = DeadSignalOpenGlMenuTextAtlasCache.GetGlobalAtlas(out cacheHit);
                using (DeadSignalOpenGlTexture texture = new DeadSignalOpenGlTexture(loader, atlas.Bitmap, "menu-input-text-atlas"))
                {
                    DeadSignalOpenGlMenuInputScene scene = BuildScene(kind, width, height, atlas.Rects, atlas.WhiteSource);
                    scene.HasTextAtlasCache = DeadSignalOpenGlMenuTextAtlasCache.CacheEntries > 0;
                    Stopwatch clock = Stopwatch.StartNew();
                    renderer.RenderBatch(texture, scene.Quads, width, height);
                    clock.Stop();
                    Bitmap bitmap = renderer.ReadFrame(width, height);
                    frame = new DeadSignalOpenGlMenuInputFrame(kind, scene, bitmap, texture.Id, renderer.ProgramId, renderer.VertexBufferId, renderer.LastQuadCount, renderer.LastVertexCount, renderer.LastFrameBufferUploads, clock.Elapsed.TotalMilliseconds, cacheHit, DeadSignalOpenGlMenuTextAtlasCache.CacheHits, DeadSignalOpenGlMenuTextAtlasCache.CacheMisses);
                }
            }, out renderError);
            Error = renderError;
            if (!ok) throw new InvalidOperationException("OpenGL menu/input render failed: " + renderError);
            if (frame == null || frame.Frame == null) throw new InvalidOperationException("OpenGL menu/input pass did not produce a frame.");
            return frame;
        }

        protected override void OnHandleDestroyed(EventArgs e)
        {
            ReleaseContext();
            base.OnHandleDestroyed(e);
        }

        protected override void Dispose(bool disposing)
        {
            ReleaseContext();
            base.Dispose(disposing);
        }

        private void ReleaseContext()
        {
            if (renderer != null)
            {
                renderer.Dispose();
                renderer = null;
            }
            if (context != null)
            {
                context.Dispose();
                context = null;
            }
        }

        private static DeadSignalOpenGlMenuInputScene BuildScene(DeadSignalOpenGlMenuInputSceneKind kind, int width, int height, Dictionary<string, RectangleF> textRects, RectangleF white)
        {
            DeadSignalOpenGlMenuInputScene scene = new DeadSignalOpenGlMenuInputScene(width, height);
            DrawBackdrop(scene, white);
            if (kind == DeadSignalOpenGlMenuInputSceneKind.MainMenuNavigation) DrawMainMenuNavigation(scene, textRects, white);
            else if (kind == DeadSignalOpenGlMenuInputSceneKind.ProfileSettingsControls) DrawProfileSettingsControls(scene, textRects, white);
            else if (kind == DeadSignalOpenGlMenuInputSceneKind.TradingCardInventory) DrawTradingCardInventory(scene, textRects, white);
            else if (kind == DeadSignalOpenGlMenuInputSceneKind.MiningFarmMarketplace) DrawMiningFarmMarketplace(scene, textRects, white);
            else if (kind == DeadSignalOpenGlMenuInputSceneKind.LobbyChatFriends) DrawLobbyChatFriends(scene, textRects, white);
            else DrawServerErrorDialog(scene, textRects, white);
            return scene;
        }

        private static void DrawBackdrop(DeadSignalOpenGlMenuInputScene scene, RectangleF white)
        {
            AddGradient(scene, white, 0, 0, scene.Width, scene.Height, Color.FromArgb(255, 9, 11, 14), Color.FromArgb(255, 17, 14, 12));
            AddSolid(scene, white, 0, 0, scene.Width, 8, Color.FromArgb(255, 218, 174, 72));
            AddSolid(scene, white, 0, scene.Height - 8, scene.Width, 8, Color.FromArgb(255, 218, 174, 72));
            for (int x = 0; x < scene.Width; x += 96) AddSolid(scene, white, x, 0, 1, scene.Height, Color.FromArgb(26, 210, 180, 95));
            for (int y = 0; y < scene.Height; y += 96) AddSolid(scene, white, 0, y, scene.Width, 1, Color.FromArgb(24, 210, 180, 95));
        }

        private static void DrawMainMenuNavigation(DeadSignalOpenGlMenuInputScene scene, Dictionary<string, RectangleF> text, RectangleF white)
        {
            scene.MinQuads = 88;
            int panelW = Math.Min(1000, scene.Width - 120);
            int x = (scene.Width - panelW) / 2;
            AddPanel(scene, white, x, 54, panelW, scene.Height - 108, Color.FromArgb(236, 14, 13, 11), Color.FromArgb(220, 215, 169, 72));
            AddText(scene, text, "DEAD SIGNAL", x + 50, 84, 1.18f);
            AddText(scene, text, "Choose mode, profile, map, or mining farm", x + 54, 132, 0.58f);
            DrawPromptRow(scene, text, white, x + panelW - 470, 86, true);

            int buttonX = x + 52;
            string[] items = { "Play Horde Survival", "Multiplayer Deathmatch", "Mining Farm", "Trading Cards", "Settings", "Exit Game" };
            for (int i = 0; i < items.Length; i++)
            {
                bool selected = i == 1;
                DrawMenuButton(scene, text, white, buttonX, 186 + i * 62, 390, 48, items[i], selected, selected ? "Controller focus" : "");
                if (selected) scene.HasControllerFocus = true;
            }

            AddPanel(scene, white, x + 488, 184, panelW - 540, 294, Color.FromArgb(190, 21, 20, 17), Color.FromArgb(120, 180, 158, 89));
            AddText(scene, text, "MOUSE HIT TARGETS", x + 516, 208, 0.64f);
            AddText(scene, text, "Hover boxes stay stable while the menu scrolls.", x + 516, 244, 0.48f);
            AddText(scene, text, "Click target preview", x + 516, 286, 0.52f);
            DrawHitTarget(scene, text, white, x + 516, 326, 190, 46, "Start");
            DrawHitTarget(scene, text, white, x + 724, 326, 190, 46, "Maps");
            DrawHitTarget(scene, text, white, x + 516, 390, 190, 46, "Lobby");
            DrawHitTarget(scene, text, white, x + 724, 390, 190, 46, "Cards");
            DrawMouseCursor(scene, white, x + 780, 338);
            scene.HasMouseFocus = true;
            scene.HasHitTargets = true;

            AddPanel(scene, white, x + 488, 506, panelW - 540, 96, Color.FromArgb(175, 23, 22, 18), Color.FromArgb(120, 180, 158, 89));
            AddText(scene, text, "NAVIGATION PROMPTS", x + 516, 526, 0.62f);
            AddText(scene, text, "A select   B back   LT/RT tabs   Tab map/list   Enter chat", x + 516, 560, 0.48f);
            scene.HasNavigationPrompts = true;
        }

        private static void DrawProfileSettingsControls(DeadSignalOpenGlMenuInputScene scene, Dictionary<string, RectangleF> text, RectangleF white)
        {
            scene.MinQuads = 118;
            int panelW = Math.Min(1080, scene.Width - 120);
            int x = (scene.Width - panelW) / 2;
            AddPanel(scene, white, x, 46, panelW, scene.Height - 92, Color.FromArgb(236, 14, 13, 11), Color.FromArgb(220, 215, 169, 72));
            AddText(scene, text, "PROFILE & SETTINGS", x + 44, 78, 0.92f);
            AddText(scene, text, "Choose profile, edit controls, and type server IP/handle", x + 48, 118, 0.50f);
            DrawPromptRow(scene, text, white, x + panelW - 470, 76, true);

            AddPanel(scene, white, x + 42, 164, 300, 224, Color.FromArgb(176, 28, 26, 22), Color.FromArgb(125, 180, 158, 89));
            AddText(scene, text, "PROFILE SELECT", x + 64, 188, 0.58f);
            DrawMenuButton(scene, text, white, x + 64, 232, 238, 42, "PILOT Lv 6", true, "Controller focus");
            DrawMenuButton(scene, text, white, x + 64, 282, 238, 42, "Joey Lv 15", false, "");
            DrawMenuButton(scene, text, white, x + 64, 332, 238, 42, "Create Profile", false, "");
            scene.HasControllerFocus = true;
            scene.HasProfileSelection = true;

            AddPanel(scene, white, x + 374, 164, panelW - 416, 224, Color.FromArgb(176, 28, 30, 32), Color.FromArgb(125, 94, 226, 255));
            AddText(scene, text, "CONTROL SETTINGS", x + 402, 188, 0.58f);
            DrawSettingsRow(scene, text, white, x + 402, 234, "Sensitivity", 0.62f);
            DrawSettingsRow(scene, text, white, x + 402, 278, "Mouse Accel", 0.34f);
            AddText(scene, text, "Aim Mode Toggle", x + 402, 326, 0.45f);
            AddText(scene, text, "Texture Resolution Ultra", x + 662, 326, 0.45f);
            scene.HasSettingsPanel = true;

            AddPanel(scene, white, x + 42, 420, 506, 154, Color.FromArgb(170, 22, 22, 20), Color.FromArgb(110, 180, 158, 89));
            AddText(scene, text, "EDIT KEYBINDS", x + 64, 442, 0.56f);
            AddText(scene, text, "Move W/A/S/D", x + 66, 482, 0.44f);
            AddText(scene, text, "Reload R", x + 294, 482, 0.44f);
            AddText(scene, text, "Heal Y+B", x + 66, 526, 0.44f);
            AddText(scene, text, "Use E / X", x + 294, 526, 0.44f);

            AddPanel(scene, white, x + 584, 420, panelW - 626, 154, Color.FromArgb(170, 28, 32, 36), Color.FromArgb(180, 94, 226, 255));
            AddText(scene, text, "TEXT ENTRY", x + 606, 442, 0.56f);
            AddText(scene, text, "Server IP or handle", x + 608, 484, 0.44f);
            DrawHitTarget(scene, text, white, x + 608, 518, 240, 42, "192.168.1.154");
            DrawHitTarget(scene, text, white, x + 870, 518, 96, 42, "Save");
            DrawMouseCursor(scene, white, x + 932, 532);
            scene.HasTextEntry = true;
            scene.HasMouseFocus = true;
            scene.HasHitTargets = true;
        }

        private static void DrawTradingCardInventory(DeadSignalOpenGlMenuInputScene scene, Dictionary<string, RectangleF> text, RectangleF white)
        {
            scene.MinQuads = 96;
            AddText(scene, text, "TRADING CARD DISPLAY", 52, 42, 0.92f);
            AddText(scene, text, "Stacks show owned serials while keeping duplicate cards clean.", 54, 84, 0.52f);
            DrawPromptRow(scene, text, white, scene.Width - 520, 48, true);

            DrawCard(scene, text, white, 74, 132, 220, 308, "Pink Pistol", "Legendary", "Owned: 1/5, 3/5", Color.FromArgb(235, 239, 75, 157), Color.FromArgb(255, 37, 29, 36), true);
            DrawCard(scene, text, white, 326, 132, 220, 308, "Red Pistol", "Rare", "Owned: 60/1000, 75/1000, 81/1000", Color.FromArgb(236, 219, 38, 45), Color.FromArgb(255, 30, 28, 27), false);
            DrawCard(scene, text, white, 578, 132, 220, 308, "Empty Slot", "Future Release", "Scheduled card drop", Color.FromArgb(180, 70, 77, 88), Color.FromArgb(255, 25, 25, 27), false);

            AddPanel(scene, white, 842, 132, scene.Width - 900, 308, Color.FromArgb(204, 18, 17, 15), Color.FromArgb(160, 218, 176, 86));
            AddText(scene, text, "CARD PREVIEW", 870, 160, 0.66f);
            AddText(scene, text, "Equip cosmetic skin only", 870, 202, 0.5f);
            AddText(scene, text, "Conflict: bunker pistol asset", 870, 236, 0.5f);
            DrawHitTarget(scene, text, white, 870, 304, 190, 44, "Equip");
            DrawHitTarget(scene, text, white, 870, 364, 190, 44, "Send");

            AddPanel(scene, white, 72, 478, scene.Width - 144, 112, Color.FromArgb(190, 18, 18, 15), Color.FromArgb(120, 180, 158, 89));
            AddText(scene, text, "PLAYER MARKETPLACE", 102, 500, 0.66f);
            AddText(scene, text, "Pink Pistol #3/5 listed for 4200 GOLD   Red Pistol #75/1000 listed for 250 GOLD", 102, 540, 0.5f);
            scene.HasTradingCards = true;
            scene.HasCardStack = true;
            scene.HasMarketplace = true;
            scene.HasHitTargets = true;
            scene.HasNavigationPrompts = true;
        }

        private static void DrawMiningFarmMarketplace(DeadSignalOpenGlMenuInputScene scene, Dictionary<string, RectangleF> text, RectangleF white)
        {
            scene.MinQuads = 90;
            AddText(scene, text, "MINING FARM", 52, 42, 0.98f);
            AddText(scene, text, "Next block in 07:42  -  fees and game-store card sales pay miners", 54, 86, 0.5f);
            DrawPromptRow(scene, text, white, scene.Width - 520, 48, true);

            AddPanel(scene, white, 60, 128, 360, 420, Color.FromArgb(204, 16, 20, 18), Color.FromArgb(160, 94, 226, 255));
            AddText(scene, text, "FARM POWER", 92, 154, 0.68f);
            AddText(scene, text, "Your power: 128", 92, 198, 0.54f);
            AddText(scene, text, "Network power: 1024", 92, 230, 0.54f);
            AddSolid(scene, white, 92, 278, 286, 18, Color.FromArgb(120, 46, 58, 62));
            AddSolid(scene, white, 92, 278, 94, 18, Color.FromArgb(230, 94, 226, 255));
            DrawMinerIcon(scene, white, 104, 334, Color.FromArgb(255, 94, 226, 255));
            DrawMinerIcon(scene, white, 200, 334, Color.FromArgb(255, 218, 176, 86));
            DrawMinerIcon(scene, white, 296, 334, Color.FromArgb(255, 190, 82, 220));

            AddPanel(scene, white, 456, 128, scene.Width - 516, 420, Color.FromArgb(204, 18, 17, 15), Color.FromArgb(160, 218, 176, 86));
            AddText(scene, text, "BUY MINERS", 486, 154, 0.68f);
            DrawMarketRow(scene, text, white, 486, 202, "Starter Miner", "Cost 500 Score", "Power 8");
            DrawMarketRow(scene, text, white, 486, 270, "Deep Miner", "Cost 2400 Score", "Power 42");
            DrawMarketRow(scene, text, white, 486, 338, "Player Listing", "Price 78 GOLD", "Power 20");
            DrawHitTarget(scene, text, white, 486, 442, 190, 44, "Buy Miner");
            DrawHitTarget(scene, text, white, 696, 442, 190, 44, "View Ledger");
            scene.HasMiningFarm = true;
            scene.HasMarketplace = true;
            scene.HasHitTargets = true;
            scene.HasNavigationPrompts = true;
        }

        private static void DrawLobbyChatFriends(DeadSignalOpenGlMenuInputScene scene, Dictionary<string, RectangleF> text, RectangleF white)
        {
            scene.MinQuads = 92;
            AddText(scene, text, "LOBBY / FRIENDS / CHAT", 52, 42, 0.9f);
            DrawPromptRow(scene, text, white, scene.Width - 520, 48, true);

            AddPanel(scene, white, 54, 112, 330, 438, Color.FromArgb(204, 16, 17, 15), Color.FromArgb(160, 218, 176, 86));
            AddText(scene, text, "FRIENDS", 82, 140, 0.68f);
            DrawFriendRow(scene, text, white, 82, 190, "Joey", "Online - Bunker");
            DrawFriendRow(scene, text, white, 82, 254, "Mason", "In lobby");
            DrawFriendRow(scene, text, white, 82, 318, "Winters", "Offline");
            DrawHitTarget(scene, text, white, 82, 462, 210, 44, "Invite");

            AddPanel(scene, white, 420, 112, scene.Width - 474, 438, Color.FromArgb(204, 14, 16, 18), Color.FromArgb(160, 94, 226, 255));
            AddText(scene, text, "CHAT LOGGED NOTICE", 450, 140, 0.62f);
            AddText(scene, text, "Lobby chat is logged on this server.", 450, 178, 0.5f);
            DrawChatLine(scene, text, white, 450, 226, "PILOT: ready for bunker?");
            DrawChatLine(scene, text, white, 450, 274, "Joey: switching to Colditz");
            DrawChatLine(scene, text, white, 450, 322, "System: host controls map");
            AddPanel(scene, white, 450, 458, scene.Width - 540, 48, Color.FromArgb(230, 10, 12, 14), Color.FromArgb(180, 94, 226, 255));
            AddText(scene, text, "Enter message...", 470, 470, 0.5f);
            AddText(scene, text, "Enter chat   Esc close   A send   B cancel", 450, 522, 0.46f);
            scene.HasLobbyFriends = true;
            scene.HasChatInput = true;
            scene.HasHitTargets = true;
            scene.HasNavigationPrompts = true;
        }

        private static void DrawServerErrorDialog(DeadSignalOpenGlMenuInputScene scene, Dictionary<string, RectangleF> text, RectangleF white)
        {
            scene.MinQuads = 54;
            int w = Math.Min(760, scene.Width - 160);
            int h = 360;
            int x = (scene.Width - w) / 2;
            int y = (scene.Height - h) / 2;
            AddPanel(scene, white, x, y, w, h, Color.FromArgb(242, 17, 15, 13), Color.FromArgb(230, 220, 76, 68));
            AddSolid(scene, white, x, y, w, 8, Color.FromArgb(255, 220, 76, 68));
            AddText(scene, text, "SERVER UNAVAILABLE", x + 44, y + 48, 0.96f);
            AddText(scene, text, "The Native client cannot launch until it reaches the server.", x + 46, y + 104, 0.52f);
            AddText(scene, text, "Check IP address, port forwarding, server code, and version.", x + 46, y + 142, 0.52f);
            DrawHitTarget(scene, text, white, x + 46, y + 222, 190, 46, "Retry");
            DrawHitTarget(scene, text, white, x + 260, y + 222, 190, 46, "Server IP");
            DrawHitTarget(scene, text, white, x + 474, y + 222, 190, 46, "Quit");
            AddText(scene, text, "A select   B quit   Mouse click", x + 46, y + 300, 0.48f);
            scene.HasServerDialog = true;
            scene.HasHitTargets = true;
            scene.HasNavigationPrompts = true;
            scene.HasControllerFocus = true;
            scene.HasMouseFocus = true;
        }

        private static void DrawPromptRow(DeadSignalOpenGlMenuInputScene scene, Dictionary<string, RectangleF> text, RectangleF white, int x, int y, bool controller)
        {
            DrawPrompt(scene, text, white, x, y, controller ? "A" : "Click", "Select");
            DrawPrompt(scene, text, white, x + 132, y, "B", "Back");
            DrawPrompt(scene, text, white, x + 264, y, "LT/RT", "Tabs");
            scene.HasNavigationPrompts = true;
        }

        private static void DrawPrompt(DeadSignalOpenGlMenuInputScene scene, Dictionary<string, RectangleF> text, RectangleF white, int x, int y, string key, string label)
        {
            AddPanel(scene, white, x, y, 118, 34, Color.FromArgb(198, 18, 18, 16), Color.FromArgb(145, 210, 184, 92));
            AddPanel(scene, white, x + 8, y + 7, 40, 20, Color.FromArgb(225, 59, 50, 37), Color.FromArgb(180, 245, 230, 180));
            AddText(scene, text, key, x + 14, y + 9, 0.38f);
            AddText(scene, text, label, x + 56, y + 9, 0.42f);
        }

        private static void DrawMenuButton(DeadSignalOpenGlMenuInputScene scene, Dictionary<string, RectangleF> text, RectangleF white, int x, int y, int w, int h, string label, bool selected, string focusText)
        {
            AddPanel(scene, white, x, y, w, h, selected ? Color.FromArgb(235, 190, 50, 43) : Color.FromArgb(205, 40, 37, 31), selected ? Color.FromArgb(255, 255, 230, 128) : Color.FromArgb(125, 180, 158, 89));
            if (selected)
            {
                AddSolid(scene, white, x - 10, y + 5, 6, h - 10, Color.FromArgb(255, 255, 230, 128));
                AddSolid(scene, white, x + w + 4, y + 5, 6, h - 10, Color.FromArgb(255, 255, 230, 128));
            }
            AddText(scene, text, label, x + 18, y + 13, 0.54f);
            if (!string.IsNullOrEmpty(focusText)) AddText(scene, text, focusText, x + w - 150, y + 14, 0.4f);
        }

        private static void DrawHitTarget(DeadSignalOpenGlMenuInputScene scene, Dictionary<string, RectangleF> text, RectangleF white, int x, int y, int w, int h, string label)
        {
            AddPanel(scene, white, x, y, w, h, Color.FromArgb(166, 28, 32, 36), Color.FromArgb(215, 94, 226, 255));
            AddSolid(scene, white, x + 5, y + 5, w - 10, 2, Color.FromArgb(110, 255, 255, 255));
            AddText(scene, text, label, x + 16, y + h / 2 - 10, 0.48f);
        }

        private static void DrawCard(DeadSignalOpenGlMenuInputScene scene, Dictionary<string, RectangleF> text, RectangleF white, int x, int y, int w, int h, string title, string rarity, string serials, Color accent, Color dark, bool selected)
        {
            AddPanel(scene, white, x, y, w, h, dark, selected ? Color.FromArgb(255, 255, 236, 125) : Color.FromArgb(175, 190, 160, 88));
            AddSolid(scene, white, x + 16, y + 16, w - 32, 112, Color.FromArgb(255, accent.R, accent.G, accent.B));
            AddSolid(scene, white, x + 40, y + 50, w - 80, 24, Color.FromArgb(220, 20, 20, 24));
            AddSolid(scene, white, x + 72, y + 76, w - 124, 18, Color.FromArgb(225, 240, 240, 232));
            AddText(scene, text, title, x + 20, y + 150, 0.58f);
            AddText(scene, text, rarity, x + 20, y + 188, 0.48f);
            AddText(scene, text, serials, x + 20, y + 228, 0.42f);
        }

        private static void DrawMinerIcon(DeadSignalOpenGlMenuInputScene scene, RectangleF white, int x, int y, Color accent)
        {
            AddPanel(scene, white, x, y, 58, 72, Color.FromArgb(218, 20, 23, 22), accent);
            AddSolid(scene, white, x + 14, y + 18, 30, 20, Color.FromArgb(220, 190, 190, 185));
            AddSolid(scene, white, x + 24, y + 40, 10, 22, accent);
            AddSolid(scene, white, x + 10, y + 62, 38, 5, Color.FromArgb(180, 210, 180, 95));
        }

        private static void DrawMarketRow(DeadSignalOpenGlMenuInputScene scene, Dictionary<string, RectangleF> text, RectangleF white, int x, int y, string name, string cost, string power)
        {
            AddPanel(scene, white, x, y, 430, 50, Color.FromArgb(175, 31, 30, 26), Color.FromArgb(105, 180, 158, 89));
            AddText(scene, text, name, x + 16, y + 10, 0.48f);
            AddText(scene, text, cost, x + 176, y + 10, 0.42f);
            AddText(scene, text, power, x + 314, y + 10, 0.42f);
        }

        private static void DrawFriendRow(DeadSignalOpenGlMenuInputScene scene, Dictionary<string, RectangleF> text, RectangleF white, int x, int y, string name, string status)
        {
            AddPanel(scene, white, x, y, 250, 46, Color.FromArgb(170, 31, 30, 26), Color.FromArgb(100, 180, 158, 89));
            AddText(scene, text, name, x + 14, y + 8, 0.5f);
            AddText(scene, text, status, x + 98, y + 9, 0.4f);
        }

        private static void DrawChatLine(DeadSignalOpenGlMenuInputScene scene, Dictionary<string, RectangleF> text, RectangleF white, int x, int y, string line)
        {
            AddPanel(scene, white, x, y, 520, 36, Color.FromArgb(142, 28, 30, 32), Color.FromArgb(70, 94, 226, 255));
            AddText(scene, text, line, x + 14, y + 8, 0.42f);
        }

        private static void DrawSettingsRow(DeadSignalOpenGlMenuInputScene scene, Dictionary<string, RectangleF> text, RectangleF white, int x, int y, string label, float fill)
        {
            float amount = Math.Max(0.0f, Math.Min(1.0f, fill));
            AddText(scene, text, label, x, y, 0.45f);
            AddSolid(scene, white, x + 170, y + 13, 300, 5, Color.FromArgb(150, 255, 239, 196));
            AddSolid(scene, white, x + 170, y + 13, 300 * amount, 5, Color.FromArgb(245, 218, 174, 72));
            AddSolid(scene, white, x + 166 + 300 * amount, y + 7, 12, 17, Color.FromArgb(255, 255, 239, 196));
        }

        private static void DrawMouseCursor(DeadSignalOpenGlMenuInputScene scene, RectangleF white, int x, int y)
        {
            AddSolid(scene, white, x, y, 6, 34, Color.FromArgb(255, 246, 246, 238));
            AddSolid(scene, white, x, y, 24, 6, Color.FromArgb(255, 246, 246, 238));
            AddSolid(scene, white, x + 6, y + 24, 22, 6, Color.FromArgb(255, 246, 246, 238));
        }

        private static void AddPanel(DeadSignalOpenGlMenuInputScene scene, RectangleF white, float x, float y, float w, float h, Color fill, Color border)
        {
            AddSolid(scene, white, x, y, w, h, fill);
            AddSolid(scene, white, x, y, w, 2, border);
            AddSolid(scene, white, x, y + h - 2, w, 2, border);
            AddSolid(scene, white, x, y, 2, h, border);
            AddSolid(scene, white, x + w - 2, y, 2, h, border);
        }

        private static void AddSolid(DeadSignalOpenGlMenuInputScene scene, RectangleF white, float x, float y, float w, float h, Color color)
        {
            AddGradient(scene, white, x, y, w, h, color, color);
        }

        private static void AddGradient(DeadSignalOpenGlMenuInputScene scene, RectangleF white, float x, float y, float w, float h, Color top, Color bottom)
        {
            if (w <= 0f || h <= 0f) return;
            scene.Quads.Add(new DeadSignalOpenGlWallQuad(new RectangleF(x, y, w, h), white, top, top, bottom, bottom));
        }

        private static void AddText(DeadSignalOpenGlMenuInputScene scene, Dictionary<string, RectangleF> text, string label, float x, float y, float scale)
        {
            RectangleF src;
            if (!text.TryGetValue(label, out src))
            {
                scene.RequiredTextOk = false;
                return;
            }
            RectangleF dest = new RectangleF(x, y, src.Width * scale, src.Height * scale);
            scene.Quads.Add(new DeadSignalOpenGlWallQuad(dest, src, Color.White));
            scene.TextQuads++;
        }
    }

    internal sealed class DeadSignalOpenGlMenuTextAtlas
    {
        public readonly Bitmap Bitmap;
        public readonly Dictionary<string, RectangleF> Rects;
        public readonly RectangleF WhiteSource;

        public DeadSignalOpenGlMenuTextAtlas(Bitmap bitmap, Dictionary<string, RectangleF> rects, RectangleF whiteSource)
        {
            Bitmap = bitmap;
            Rects = rects;
            WhiteSource = whiteSource;
        }
    }

    internal static class DeadSignalOpenGlMenuTextAtlasCache
    {
        private const int AtlasSize = 2048;
        private static readonly object Sync = new object();
        private static DeadSignalOpenGlMenuTextAtlas globalAtlas;
        private static int hits;
        private static int misses;

        public static int CacheEntries { get { lock (Sync) return globalAtlas == null ? 0 : 1; } }
        public static int CacheHits { get { lock (Sync) return hits; } }
        public static int CacheMisses { get { lock (Sync) return misses; } }

        public static DeadSignalOpenGlMenuTextAtlas GetGlobalAtlas(out bool cacheHit)
        {
            lock (Sync)
            {
                if (globalAtlas != null)
                {
                    hits++;
                    cacheHit = true;
                    return globalAtlas;
                }
                misses++;
                cacheHit = false;
                globalAtlas = BuildAtlas();
                return globalAtlas;
            }
        }

        private static DeadSignalOpenGlMenuTextAtlas BuildAtlas()
        {
            Dictionary<string, RectangleF> rects = new Dictionary<string, RectangleF>(StringComparer.OrdinalIgnoreCase);
            Bitmap atlas = new Bitmap(AtlasSize, AtlasSize, PixelFormat.Format32bppPArgb);
            using (Graphics g = Graphics.FromImage(atlas))
            using (Font font = new Font(FontFamily.GenericSansSerif, 27f, FontStyle.Bold, GraphicsUnit.Pixel))
            using (SolidBrush brush = new SolidBrush(Color.FromArgb(248, 255, 239, 196)))
            using (SolidBrush white = new SolidBrush(Color.White))
            {
                g.CompositingMode = CompositingMode.SourceCopy;
                g.Clear(Color.Transparent);
                g.FillRectangle(white, 0, 0, 4, 4);
                g.CompositingMode = CompositingMode.SourceOver;
                g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.SingleBitPerPixelGridFit;
                int x = 8;
                int y = 8;
                int rowH = 0;
                List<string> labels = Labels();
                for (int i = 0; i < labels.Count; i++)
                {
                    string label = labels[i];
                    SizeF size = g.MeasureString(label, font, 980);
                    int w = Math.Max(12, Math.Min(1120, (int)Math.Ceiling(size.Width) + 8));
                    int h = Math.Max(18, (int)Math.Ceiling(size.Height) + 8);
                    if (x + w > AtlasSize - 8)
                    {
                        x = 8;
                        y += rowH + 5;
                        rowH = 0;
                    }
                    if (y + h > AtlasSize - 8) break;
                    rects[label] = new RectangleF(x + 0.5f, y + 0.5f, Math.Max(1, w - 1), Math.Max(1, h - 1));
                    g.DrawString(label, font, brush, new RectangleF(x + 2, y + 2, w - 4, h - 4));
                    x += w + 5;
                    if (h > rowH) rowH = h;
                }
            }
            return new DeadSignalOpenGlMenuTextAtlas(atlas, rects, new RectangleF(1f, 1f, 2f, 2f));
        }

        private static List<string> Labels()
        {
            List<string> labels = new List<string>();
            labels.AddRange(new string[]
            {
                "DEAD SIGNAL", "Choose mode, profile, map, or mining farm", "A", "B", "LT/RT", "Click", "Select", "Back", "Tabs",
                "Play Horde Survival", "Multiplayer Deathmatch", "Mining Farm", "Trading Cards", "Settings", "Exit Game", "Controller focus",
                "MOUSE HIT TARGETS", "Hover boxes stay stable while the menu scrolls.", "Click target preview", "Start", "Maps", "Lobby", "Cards", "NAVIGATION PROMPTS", "A select   B back   LT/RT tabs   Tab map/list   Enter chat",
                "PROFILE & SETTINGS", "Choose profile, edit controls, and type server IP/handle", "PROFILE SELECT", "PILOT Lv 6", "Joey Lv 15", "Create Profile", "CONTROL SETTINGS", "Sensitivity", "Mouse Accel", "Aim Mode Toggle", "Texture Resolution Ultra", "EDIT KEYBINDS", "Move W/A/S/D", "Reload R", "Heal Y+B", "Use E / X", "TEXT ENTRY", "Server IP or handle", "192.168.1.154", "Save",
                "TRADING CARD DISPLAY", "Stacks show owned serials while keeping duplicate cards clean.", "Pink Pistol", "Legendary", "Owned: 1/5, 3/5", "Red Pistol", "Rare", "Owned: 60/1000, 75/1000, 81/1000", "Empty Slot", "Future Release", "Scheduled card drop", "CARD PREVIEW", "Equip cosmetic skin only", "Conflict: bunker pistol asset", "Equip", "Send", "PLAYER MARKETPLACE", "Pink Pistol #3/5 listed for 4200 GOLD   Red Pistol #75/1000 listed for 250 GOLD",
                "MINING FARM", "Next block in 07:42  -  fees and game-store card sales pay miners", "FARM POWER", "Your power: 128", "Network power: 1024", "BUY MINERS", "Starter Miner", "Cost 500 Score", "Power 8", "Deep Miner", "Cost 2400 Score", "Power 42", "Player Listing", "Price 78 GOLD", "Power 20", "Buy Miner", "View Ledger",
                "LOBBY / FRIENDS / CHAT", "FRIENDS", "Joey", "Online - Bunker", "Mason", "In lobby", "Winters", "Offline", "Invite", "CHAT LOGGED NOTICE", "Lobby chat is logged on this server.", "PILOT: ready for bunker?", "Joey: switching to Colditz", "System: host controls map", "Enter message...", "Enter chat   Esc close   A send   B cancel",
                "SERVER UNAVAILABLE", "The Native client cannot launch until it reaches the server.", "Check IP address, port forwarding, server code, and version.", "Retry", "Server IP", "Quit", "A select   B quit   Mouse click"
            });
            return labels;
        }
    }

    internal sealed class DeadSignalOpenGlMenuInputFrame
    {
        public readonly DeadSignalOpenGlMenuInputSceneKind Kind;
        public readonly DeadSignalOpenGlMenuInputScene Scene;
        public readonly Bitmap Frame;
        public readonly int TextureId;
        public readonly int ProgramId;
        public readonly int VertexBufferId;
        public readonly int QuadCount;
        public readonly int VertexCount;
        public readonly int BufferUploads;
        public readonly double GpuMs;
        public readonly bool TextAtlasCacheHit;
        public readonly int TextAtlasCacheHits;
        public readonly int TextAtlasCacheMisses;

        public DeadSignalOpenGlMenuInputFrame(DeadSignalOpenGlMenuInputSceneKind kind, DeadSignalOpenGlMenuInputScene scene, Bitmap frame, int textureId, int programId, int vertexBufferId, int quadCount, int vertexCount, int bufferUploads, double gpuMs, bool textAtlasCacheHit, int textAtlasCacheHits, int textAtlasCacheMisses)
        {
            Kind = kind;
            Scene = scene;
            Frame = frame;
            TextureId = textureId;
            ProgramId = programId;
            VertexBufferId = vertexBufferId;
            QuadCount = quadCount;
            VertexCount = vertexCount;
            BufferUploads = bufferUploads;
            GpuMs = gpuMs;
            TextAtlasCacheHit = textAtlasCacheHit;
            TextAtlasCacheHits = textAtlasCacheHits;
            TextAtlasCacheMisses = textAtlasCacheMisses;
        }
    }

    internal sealed class DeadSignalOpenGlMenuInputValidation
    {
        public string CapturePath = "";
        public string Scene = "";
        public int Width;
        public int Height;
        public int VisiblePixels;
        public int TextQuads;
        public int QuadCount;
        public int VertexCount;
        public int BufferUploads;
        public double GpuMs;
        public bool RequiredTextOk;
        public bool TextAtlasCacheHit;
        public int TextAtlasCacheHits;
        public int TextAtlasCacheMisses;
        public bool Passed;
        public bool HasTextAtlasCache;
        public bool HasControllerFocus;
        public bool HasMouseFocus;
        public bool HasHitTargets;
        public bool HasNavigationPrompts;
        public bool HasProfileSelection;
        public bool HasSettingsPanel;
        public bool HasTextEntry;
        public bool HasTradingCards;
        public bool HasCardStack;
        public bool HasMiningFarm;
        public bool HasMarketplace;
        public bool HasChatInput;
        public bool HasLobbyFriends;
        public bool HasServerDialog;
    }

    internal static class DeadSignalOpenGlMenuInputPassProbe
    {
        public static void Run(string buildName)
        {
            string cleanBuild = string.IsNullOrWhiteSpace(buildName) ? "Client" : buildName.Trim();
            string root = AppDomain.CurrentDomain.BaseDirectory;
            string stamp = DateTime.UtcNow.ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture);
            string outputDir = Path.Combine(root, "diagnostics", "opengl_menu_input", SafeName(cleanBuild) + "_" + stamp);
            Directory.CreateDirectory(outputDir);

            Exception failure = null;
            List<DeadSignalOpenGlMenuInputValidation> validations = new List<DeadSignalOpenGlMenuInputValidation>();
            using (Form form = new Form())
            using (DeadSignalOpenGlMenuInputProbeControl control = new DeadSignalOpenGlMenuInputProbeControl())
            {
                form.Text = cleanBuild + " OpenGL Menu/Input Probe";
                form.StartPosition = FormStartPosition.CenterScreen;
                form.ClientSize = new Size(1280, 720);
                form.BackColor = Color.Black;
                form.FormBorderStyle = FormBorderStyle.FixedSingle;
                form.MaximizeBox = false;
                form.MinimizeBox = false;
                control.Dock = DockStyle.Fill;
                form.Controls.Add(control);
                form.Shown += delegate
                {
                    try
                    {
                        Application.DoEvents();
                        validations.Add(Capture(control, DeadSignalOpenGlMenuInputSceneKind.MainMenuNavigation, Path.Combine(outputDir, "01_opengl_menu_navigation_focus.png")));
                        validations.Add(Capture(control, DeadSignalOpenGlMenuInputSceneKind.ProfileSettingsControls, Path.Combine(outputDir, "02_opengl_profile_settings_text_entry.png")));
                        validations.Add(Capture(control, DeadSignalOpenGlMenuInputSceneKind.TradingCardInventory, Path.Combine(outputDir, "03_opengl_card_inventory_stack_browser.png")));
                        validations.Add(Capture(control, DeadSignalOpenGlMenuInputSceneKind.MiningFarmMarketplace, Path.Combine(outputDir, "04_opengl_mining_farm_marketplace.png")));
                        validations.Add(Capture(control, DeadSignalOpenGlMenuInputSceneKind.LobbyChatFriends, Path.Combine(outputDir, "05_opengl_lobby_chat_friends.png")));
                        validations.Add(Capture(control, DeadSignalOpenGlMenuInputSceneKind.ServerErrorDialog, Path.Combine(outputDir, "06_opengl_server_error_dialog.png")));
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

            if (failure != null) throw new InvalidOperationException("OpenGL menu/input pass probe failed.", failure);
            if (validations.Count == 0) throw new InvalidOperationException("OpenGL menu/input pass probe did not produce validation data.");
            bool allPassed = true;
            for (int i = 0; i < validations.Count; i++)
            {
                if (!validations[i].Passed) allPassed = false;
            }

            string reportPath = Path.Combine(outputDir, "opengl_menu_input_report.md");
            using (StreamWriter writer = new StreamWriter(reportPath, false))
            {
                writer.WriteLine("# OpenGL Menu And Input-Facing UI Pass Probe");
                writer.WriteLine();
                writer.WriteLine("Build: `" + cleanBuild + "`");
                writer.WriteLine("Date UTC: `" + DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture) + "`");
                writer.WriteLine();
                writer.WriteLine("This Prompt 11 diagnostic probe renders menu and input-facing UI through the OpenGL shader/VBO batch path. It covers reusable text-atlas caching, controller focus, mouse hit targets, profile selection, settings/keybind panels, text entry, trading-card stack browsing, mining farm marketplace panels, lobby friends, chat input, server-error dialogs, and menu navigation prompts.");
                writer.WriteLine();
                writer.WriteLine("## Validation");
                writer.WriteLine();
                writer.WriteLine("| Capture | Scene | UI pixels | Text | Quads | Vertices | Uploads | Cache | Required Flags | GPU ms | Result |");
                writer.WriteLine("|---|---|---:|---:|---:|---:|---:|---|---|---:|---|");
                for (int i = 0; i < validations.Count; i++)
                {
                    DeadSignalOpenGlMenuInputValidation v = validations[i];
                    string cache = (v.TextAtlasCacheHit ? "hit" : "miss") + " h=" + v.TextAtlasCacheHits.ToString(CultureInfo.InvariantCulture) + " m=" + v.TextAtlasCacheMisses.ToString(CultureInfo.InvariantCulture);
                    writer.WriteLine("| `" + Path.GetFileName(v.CapturePath) + "` | `" + v.Scene + "` | " +
                        v.VisiblePixels.ToString(CultureInfo.InvariantCulture) + " | " +
                        v.TextQuads.ToString(CultureInfo.InvariantCulture) + " | " +
                        v.QuadCount.ToString(CultureInfo.InvariantCulture) + " | " +
                        v.VertexCount.ToString(CultureInfo.InvariantCulture) + " | " +
                        v.BufferUploads.ToString(CultureInfo.InvariantCulture) + " | " +
                        cache + " | " +
                        RequiredFlagSummary(v) + " | " +
                        v.GpuMs.ToString("0.00", CultureInfo.InvariantCulture) + " | " +
                        (v.Passed ? "pass" : "fail") + " |");
                }
            }

            Console.WriteLine("OpenGL menu/input pass probe complete.");
            Console.WriteLine("Folder: " + outputDir);
            Console.WriteLine("Report: " + reportPath);
            for (int i = 0; i < validations.Count; i++)
            {
                DeadSignalOpenGlMenuInputValidation v = validations[i];
                Console.WriteLine(Path.GetFileName(v.CapturePath) +
                    " passed=" + v.Passed.ToString(CultureInfo.InvariantCulture) +
                    " text=" + v.TextQuads.ToString(CultureInfo.InvariantCulture) +
                    " quads=" + v.QuadCount.ToString(CultureInfo.InvariantCulture) +
                    " cacheHit=" + v.TextAtlasCacheHit.ToString(CultureInfo.InvariantCulture) +
                    " gpuMs=" + v.GpuMs.ToString("0.00", CultureInfo.InvariantCulture));
            }
            if (!allPassed) throw new InvalidOperationException("OpenGL menu/input pass validation failed. See report: " + reportPath);
        }

        private static DeadSignalOpenGlMenuInputValidation Capture(DeadSignalOpenGlMenuInputProbeControl control, DeadSignalOpenGlMenuInputSceneKind kind, string path)
        {
            DeadSignalOpenGlMenuInputFrame frame = control.CaptureFrame(kind);
            frame.Frame.Save(path, ImageFormat.Png);
            DeadSignalOpenGlMenuInputValidation validation = BuildValidation(frame, path);
            frame.Frame.Dispose();
            return validation;
        }

        private static DeadSignalOpenGlMenuInputValidation BuildValidation(DeadSignalOpenGlMenuInputFrame frame, string path)
        {
            DeadSignalOpenGlMenuInputScene scene = frame.Scene;
            DeadSignalOpenGlMenuInputValidation v = new DeadSignalOpenGlMenuInputValidation();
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
            v.TextAtlasCacheHit = frame.TextAtlasCacheHit;
            v.TextAtlasCacheHits = frame.TextAtlasCacheHits;
            v.TextAtlasCacheMisses = frame.TextAtlasCacheMisses;
            v.HasTextAtlasCache = scene.HasTextAtlasCache;
            v.HasControllerFocus = scene.HasControllerFocus;
            v.HasMouseFocus = scene.HasMouseFocus;
            v.HasHitTargets = scene.HasHitTargets;
            v.HasNavigationPrompts = scene.HasNavigationPrompts;
            v.HasProfileSelection = scene.HasProfileSelection;
            v.HasSettingsPanel = scene.HasSettingsPanel;
            v.HasTextEntry = scene.HasTextEntry;
            v.HasTradingCards = scene.HasTradingCards;
            v.HasCardStack = scene.HasCardStack;
            v.HasMiningFarm = scene.HasMiningFarm;
            v.HasMarketplace = scene.HasMarketplace;
            v.HasChatInput = scene.HasChatInput;
            v.HasLobbyFriends = scene.HasLobbyFriends;
            v.HasServerDialog = scene.HasServerDialog;

            int minTextQuads = frame.Kind == DeadSignalOpenGlMenuInputSceneKind.ServerErrorDialog ? 7 : 9;
            bool common = v.RequiredTextOk &&
                v.HasTextAtlasCache &&
                v.VisiblePixels > Math.Max(9000, v.Width * v.Height / 50) &&
                v.TextQuads >= minTextQuads &&
                v.QuadCount >= scene.MinQuads &&
                v.VertexCount == v.QuadCount * 6 &&
                v.BufferUploads == 1;
            bool sceneOk = true;
            if (frame.Kind == DeadSignalOpenGlMenuInputSceneKind.MainMenuNavigation) sceneOk = v.HasControllerFocus && v.HasMouseFocus && v.HasHitTargets && v.HasNavigationPrompts;
            else if (frame.Kind == DeadSignalOpenGlMenuInputSceneKind.ProfileSettingsControls) sceneOk = v.HasControllerFocus && v.HasMouseFocus && v.HasHitTargets && v.HasNavigationPrompts && v.HasProfileSelection && v.HasSettingsPanel && v.HasTextEntry;
            else if (frame.Kind == DeadSignalOpenGlMenuInputSceneKind.TradingCardInventory) sceneOk = v.HasTradingCards && v.HasCardStack && v.HasMarketplace && v.HasHitTargets && v.HasNavigationPrompts;
            else if (frame.Kind == DeadSignalOpenGlMenuInputSceneKind.MiningFarmMarketplace) sceneOk = v.HasMiningFarm && v.HasMarketplace && v.HasHitTargets && v.HasNavigationPrompts;
            else if (frame.Kind == DeadSignalOpenGlMenuInputSceneKind.LobbyChatFriends) sceneOk = v.HasLobbyFriends && v.HasChatInput && v.HasHitTargets && v.HasNavigationPrompts;
            else if (frame.Kind == DeadSignalOpenGlMenuInputSceneKind.ServerErrorDialog) sceneOk = v.HasServerDialog && v.HasHitTargets && v.HasNavigationPrompts && v.HasControllerFocus && v.HasMouseFocus;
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
                    if (c.R > 90 || c.G > 90 || c.B > 90) count += 4;
                }
            }
            return count;
        }

        private static string RequiredFlagSummary(DeadSignalOpenGlMenuInputValidation v)
        {
            List<string> names = new List<string>();
            if (v.HasTextAtlasCache) names.Add("text-cache");
            if (v.HasControllerFocus) names.Add("controller-focus");
            if (v.HasMouseFocus) names.Add("mouse-focus");
            if (v.HasHitTargets) names.Add("hit-targets");
            if (v.HasNavigationPrompts) names.Add("navigation");
            if (v.HasProfileSelection) names.Add("profiles");
            if (v.HasSettingsPanel) names.Add("settings");
            if (v.HasTextEntry) names.Add("text-entry");
            if (v.HasTradingCards) names.Add("cards");
            if (v.HasCardStack) names.Add("card-stack");
            if (v.HasMiningFarm) names.Add("mining");
            if (v.HasMarketplace) names.Add("market");
            if (v.HasChatInput) names.Add("chat");
            if (v.HasLobbyFriends) names.Add("friends");
            if (v.HasServerDialog) names.Add("server-dialog");
            return names.Count == 0 ? "none" : string.Join(", ", names.ToArray());
        }

        private static string SafeName(string value)
        {
            foreach (char c in Path.GetInvalidFileNameChars()) value = value.Replace(c, '_');
            return value.Replace(' ', '_');
        }
    }
}
