using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Windows.Forms;

namespace DeadSignalNative
{
    internal enum DeadSignalOpenGlMultiplayerEconomySceneKind
    {
        RemotePlayersDeathmatch,
        SplitScreenScoreboardOwnership,
        LobbyQuickplayChatFriends,
        MiningFarmEconomy,
        TradingCardShopInventory,
        PlayerMarketplaceLedger,
        TransferDialog
    }

    internal sealed class DeadSignalOpenGlMultiplayerEconomyScene
    {
        public readonly int Width;
        public readonly int Height;
        public readonly List<DeadSignalOpenGlWallQuad> Quads = new List<DeadSignalOpenGlWallQuad>();
        public bool RequiredTextOk = true;
        public int TextQuads;
        public int ClippedTextQuads;
        public int RejectedClipQuads;
        public int MinQuads = 28;
        public bool CacheHit;
        public bool HasRemotePlayerLabels;
        public bool HasDeathmatchScoreboardOwnership;
        public bool HasDroppedWeaponPrompts;
        public bool HasLobbyChatFriends;
        public bool HasQuickplayStatus;
        public bool HasMiningPanels;
        public bool HasTradingCardShop;
        public bool HasTradingCardInventory;
        public bool HasCardSerials;
        public bool HasPlayerMarketplace;
        public bool HasPublicLedger;
        public bool HasTransferDialog;
        public bool HasSplitOwnership;
        public bool HasClippedText;

        public DeadSignalOpenGlMultiplayerEconomyScene(int width, int height)
        {
            Width = Math.Max(1, width);
            Height = Math.Max(1, height);
        }
    }

    internal sealed class DeadSignalOpenGlMultiplayerEconomyFrame
    {
        public readonly DeadSignalOpenGlMultiplayerEconomySceneKind Kind;
        public readonly DeadSignalOpenGlMultiplayerEconomyScene Scene;
        public readonly Bitmap Frame;
        public readonly int TextureId;
        public readonly int ProgramId;
        public readonly int VertexBufferId;
        public readonly int QuadCount;
        public readonly int VertexCount;
        public readonly int BufferUploads;
        public readonly double GpuMs;

        public DeadSignalOpenGlMultiplayerEconomyFrame(DeadSignalOpenGlMultiplayerEconomySceneKind kind, DeadSignalOpenGlMultiplayerEconomyScene scene, Bitmap frame, int textureId, int programId, int vertexBufferId, int quadCount, int vertexCount, int bufferUploads, double gpuMs)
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
        }
    }

    internal sealed class DeadSignalOpenGlMultiplayerEconomyValidation
    {
        public string Label = "";
        public string Scene = "";
        public string CapturePath = "";
        public int Width;
        public int Height;
        public int VisiblePixels;
        public int TextQuads;
        public int ClippedTextQuads;
        public int RejectedClipQuads;
        public int QuadCount;
        public int VertexCount;
        public int BufferUploads;
        public double GpuMs;
        public bool CacheHit;
        public bool RequiredTextOk;
        public bool Passed;
        public bool HasRemotePlayerLabels;
        public bool HasDeathmatchScoreboardOwnership;
        public bool HasDroppedWeaponPrompts;
        public bool HasLobbyChatFriends;
        public bool HasQuickplayStatus;
        public bool HasMiningPanels;
        public bool HasTradingCardShop;
        public bool HasTradingCardInventory;
        public bool HasCardSerials;
        public bool HasPlayerMarketplace;
        public bool HasPublicLedger;
        public bool HasTransferDialog;
        public bool HasSplitOwnership;
        public bool HasClippedText;
    }

    internal sealed class DeadSignalOpenGlProductionMultiplayerEconomyCoverage
    {
        public int Captures;
        public int PassedCaptures;
        public int CacheHitCaptures;
        public int SplitCaptures;
        public int TotalVisiblePixels;
        public int TotalTextQuads;
        public int TotalClippedTextQuads;
        public int TotalRejectedClipQuads;
        public int TotalQuads;
        public int TotalVertices;
        public int TotalBufferUploads;
        public double MaxGpuMs;
        public bool HasRemotePlayerLabels;
        public bool HasDeathmatchScoreboardOwnership;
        public bool HasDroppedWeaponPrompts;
        public bool HasLobbyChatFriends;
        public bool HasQuickplayStatus;
        public bool HasMiningPanels;
        public bool HasTradingCardShop;
        public bool HasTradingCardInventory;
        public bool HasCardSerials;
        public bool HasPlayerMarketplace;
        public bool HasPublicLedger;
        public bool HasTransferDialog;
        public bool HasSplitOwnership;
        public bool HasClippedText;

        public bool Passed
        {
            get
            {
                return Captures >= 7 &&
                    PassedCaptures == Captures &&
                    CacheHitCaptures >= 1 &&
                    SplitCaptures >= 1 &&
                    TotalVisiblePixels >= Captures * 8500 &&
                    TotalTextQuads >= 42 &&
                    TotalClippedTextQuads >= 2 &&
                    TotalRejectedClipQuads == 0 &&
                    TotalQuads >= 220 &&
                    TotalVertices == TotalQuads * 6 &&
                    TotalBufferUploads == Captures &&
                    HasRemotePlayerLabels &&
                    HasDeathmatchScoreboardOwnership &&
                    HasDroppedWeaponPrompts &&
                    HasLobbyChatFriends &&
                    HasQuickplayStatus &&
                    HasMiningPanels &&
                    HasTradingCardShop &&
                    HasTradingCardInventory &&
                    HasCardSerials &&
                    HasPlayerMarketplace &&
                    HasPublicLedger &&
                    HasTransferDialog &&
                    HasSplitOwnership &&
                    HasClippedText;
            }
        }
    }

    internal sealed class DeadSignalOpenGlMultiplayerEconomyProbeControl : Control
    {
        private DeadSignalOpenGlContext context;
        private DeadSignalOpenGlWallBatchRenderer renderer;

        public bool VSync = true;
        public string Error = "";

        public DeadSignalOpenGlStatus Status
        {
            get { return context != null ? context.Status : new DeadSignalOpenGlStatus(); }
        }

        public DeadSignalOpenGlMultiplayerEconomyProbeControl()
        {
            SetStyle(ControlStyles.Opaque | ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint, true);
            BackColor = Color.Black;
            TabStop = false;
        }

        public DeadSignalOpenGlMultiplayerEconomyFrame CaptureFrame(DeadSignalOpenGlMultiplayerEconomySceneKind kind)
        {
            if (!IsHandleCreated) CreateControl();
            if (context == null) context = new DeadSignalOpenGlContext(this);

            DeadSignalOpenGlMultiplayerEconomyFrame frame = null;
            string renderError;
            bool ok = context.Render(Color.FromArgb(6, 7, 9), VSync, delegate(DeadSignalOpenGlFunctionLoader loader, int width, int height)
            {
                if (renderer == null) renderer = new DeadSignalOpenGlWallBatchRenderer(loader);
                List<DeadSignalOpenGlDynamicTextItem> items = BuildItems(kind, width, height);
                bool cacheHit;
                int dirtyUploads;
                string dirtyBuckets;
                DeadSignalOpenGlDynamicTextAtlas atlas = DeadSignalOpenGlDynamicTextAtlasCache.GetAtlas(items, out cacheHit, out dirtyUploads, out dirtyBuckets);
                using (DeadSignalOpenGlTexture texture = new DeadSignalOpenGlTexture(loader, atlas.Bitmap, "production-multiplayer-economy-atlas"))
                {
                    DeadSignalOpenGlMultiplayerEconomyScene scene = BuildScene(kind, width, height, atlas, items);
                    scene.CacheHit = cacheHit;
                    Stopwatch clock = Stopwatch.StartNew();
                    renderer.RenderBatch(texture, scene.Quads, width, height);
                    clock.Stop();
                    Bitmap bitmap = renderer.ReadFrame(width, height);
                    frame = new DeadSignalOpenGlMultiplayerEconomyFrame(kind, scene, bitmap, texture.Id, renderer.ProgramId, renderer.VertexBufferId, renderer.LastQuadCount, renderer.LastVertexCount, renderer.LastFrameBufferUploads, clock.Elapsed.TotalMilliseconds);
                }
            }, out renderError);
            Error = renderError;
            if (!ok) throw new InvalidOperationException("OpenGL multiplayer/economy overlay render failed: " + renderError);
            if (frame == null || frame.Frame == null) throw new InvalidOperationException("OpenGL multiplayer/economy pass did not produce a frame.");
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

        private static DeadSignalOpenGlMultiplayerEconomyScene BuildScene(DeadSignalOpenGlMultiplayerEconomySceneKind kind, int width, int height, DeadSignalOpenGlDynamicTextAtlas atlas, List<DeadSignalOpenGlDynamicTextItem> items)
        {
            DeadSignalOpenGlMultiplayerEconomyScene scene = new DeadSignalOpenGlMultiplayerEconomyScene(width, height);
            RectangleF white = atlas.WhiteSource;
            AddGradient(scene, white, 0, 0, width, height, Color.FromArgb(255, 8, 9, 11), Color.FromArgb(255, 16, 13, 11));
            if (kind == DeadSignalOpenGlMultiplayerEconomySceneKind.RemotePlayersDeathmatch) DrawRemotePlayersDeathmatch(scene, atlas, items);
            else if (kind == DeadSignalOpenGlMultiplayerEconomySceneKind.SplitScreenScoreboardOwnership) DrawSplitScoreboard(scene, atlas, items);
            else if (kind == DeadSignalOpenGlMultiplayerEconomySceneKind.LobbyQuickplayChatFriends) DrawLobbyQuickplay(scene, atlas, items);
            else if (kind == DeadSignalOpenGlMultiplayerEconomySceneKind.MiningFarmEconomy) DrawMiningFarmEconomy(scene, atlas, items);
            else if (kind == DeadSignalOpenGlMultiplayerEconomySceneKind.TradingCardShopInventory) DrawTradingCards(scene, atlas, items);
            else if (kind == DeadSignalOpenGlMultiplayerEconomySceneKind.PlayerMarketplaceLedger) DrawMarketplaceLedger(scene, atlas, items);
            else DrawTransferDialog(scene, atlas, items);
            return scene;
        }

        private static void DrawRemotePlayersDeathmatch(DeadSignalOpenGlMultiplayerEconomyScene scene, DeadSignalOpenGlDynamicTextAtlas atlas, List<DeadSignalOpenGlDynamicTextItem> items)
        {
            scene.MinQuads = 32;
            RectangleF white = atlas.WhiteSource;
            DrawGameplayBackdrop(scene, white, false);
            AddPanel(scene, white, 42, 42, 380, 136, Color.FromArgb(188, 13, 15, 17), Color.FromArgb(200, 218, 174, 72));
            DrawRemoteMarker(scene, white, scene.Width * 0.35f, scene.Height * 0.35f, Color.FromArgb(235, 94, 226, 255));
            DrawRemoteMarker(scene, white, scene.Width * 0.63f, scene.Height * 0.40f, Color.FromArgb(235, 255, 90, 76));
            DrawRemoteMarker(scene, white, scene.Width * 0.52f, scene.Height * 0.55f, Color.FromArgb(235, 218, 174, 72));
            AddPanel(scene, white, scene.Width - 360, scene.Height - 118, 300, 70, Color.FromArgb(202, 15, 15, 13), Color.FromArgb(210, 94, 226, 255));
            AddItems(scene, atlas, items);
            scene.HasRemotePlayerLabels = true;
            scene.HasDroppedWeaponPrompts = true;
        }

        private static void DrawSplitScoreboard(DeadSignalOpenGlMultiplayerEconomyScene scene, DeadSignalOpenGlDynamicTextAtlas atlas, List<DeadSignalOpenGlDynamicTextItem> items)
        {
            scene.MinQuads = 24;
            RectangleF white = atlas.WhiteSource;
            RectangleF left = new RectangleF(0, 0, scene.Width / 2f - 2, scene.Height);
            RectangleF right = new RectangleF(scene.Width / 2f + 2, 0, scene.Width / 2f - 2, scene.Height);
            DrawGameplayPanel(scene, white, left, Color.FromArgb(255, 14, 20, 24));
            DrawGameplayPanel(scene, white, right, Color.FromArgb(255, 21, 15, 14));
            AddSolid(scene, white, scene.Width / 2f - 2, 0, 4, scene.Height, Color.FromArgb(255, 218, 174, 72));
            AddPanel(scene, white, 82, 78, scene.Width - 164, 260, Color.FromArgb(220, 12, 12, 11), Color.FromArgb(210, 218, 174, 72));
            AddPanel(scene, white, 116, 384, left.Width - 166, 104, Color.FromArgb(174, 20, 42, 48), Color.FromArgb(180, 94, 226, 255));
            AddPanel(scene, white, right.X + 82, 384, right.Width - 166, 104, Color.FromArgb(174, 55, 20, 22), Color.FromArgb(180, 255, 90, 76));
            AddItems(scene, atlas, items);
            scene.HasDeathmatchScoreboardOwnership = true;
            scene.HasSplitOwnership = true;
        }

        private static void DrawLobbyQuickplay(DeadSignalOpenGlMultiplayerEconomyScene scene, DeadSignalOpenGlDynamicTextAtlas atlas, List<DeadSignalOpenGlDynamicTextItem> items)
        {
            scene.MinQuads = 30;
            RectangleF white = atlas.WhiteSource;
            AddPanel(scene, white, 54, 50, scene.Width - 108, scene.Height - 100, Color.FromArgb(228, 13, 14, 12), Color.FromArgb(210, 218, 174, 72));
            AddPanel(scene, white, 88, 126, 320, 426, Color.FromArgb(192, 18, 18, 15), Color.FromArgb(160, 218, 174, 72));
            AddPanel(scene, white, 438, 126, scene.Width - 526, 290, Color.FromArgb(192, 12, 16, 19), Color.FromArgb(160, 94, 226, 255));
            AddPanel(scene, white, 438, 444, scene.Width - 526, 108, Color.FromArgb(192, 18, 17, 15), Color.FromArgb(160, 218, 174, 72));
            AddSolid(scene, white, 478, 482, 320, 14, Color.FromArgb(100, 94, 226, 255));
            AddSolid(scene, white, 478, 482, 224, 14, Color.FromArgb(245, 94, 226, 255));
            AddItems(scene, atlas, items);
            scene.HasLobbyChatFriends = true;
            scene.HasQuickplayStatus = true;
        }

        private static void DrawMiningFarmEconomy(DeadSignalOpenGlMultiplayerEconomyScene scene, DeadSignalOpenGlDynamicTextAtlas atlas, List<DeadSignalOpenGlDynamicTextItem> items)
        {
            scene.MinQuads = 34;
            RectangleF white = atlas.WhiteSource;
            AddPanel(scene, white, 48, 42, scene.Width - 96, scene.Height - 84, Color.FromArgb(226, 13, 15, 13), Color.FromArgb(210, 94, 226, 255));
            AddPanel(scene, white, 84, 126, 350, 390, Color.FromArgb(194, 13, 20, 20), Color.FromArgb(170, 94, 226, 255));
            AddPanel(scene, white, 472, 126, scene.Width - 556, 184, Color.FromArgb(194, 18, 17, 14), Color.FromArgb(170, 218, 174, 72));
            AddPanel(scene, white, 472, 332, scene.Width - 556, 184, Color.FromArgb(194, 18, 17, 14), Color.FromArgb(170, 218, 174, 72));
            DrawMinerIcon(scene, white, 128, 334, Color.FromArgb(245, 94, 226, 255));
            DrawMinerIcon(scene, white, 236, 334, Color.FromArgb(245, 218, 174, 72));
            DrawMinerIcon(scene, white, 344, 334, Color.FromArgb(245, 255, 90, 76));
            AddItems(scene, atlas, items);
            scene.HasMiningPanels = true;
            scene.HasPublicLedger = true;
        }

        private static void DrawTradingCards(DeadSignalOpenGlMultiplayerEconomyScene scene, DeadSignalOpenGlDynamicTextAtlas atlas, List<DeadSignalOpenGlDynamicTextItem> items)
        {
            scene.MinQuads = 32;
            RectangleF white = atlas.WhiteSource;
            AddPanel(scene, white, 42, 42, scene.Width - 84, scene.Height - 84, Color.FromArgb(226, 14, 13, 12), Color.FromArgb(210, 218, 174, 72));
            DrawCard(scene, white, 88, 146, 230, 330, Color.FromArgb(238, 239, 75, 157));
            DrawCard(scene, white, 354, 146, 230, 330, Color.FromArgb(238, 219, 38, 45));
            AddPanel(scene, white, 626, 146, scene.Width - 714, 330, Color.FromArgb(190, 18, 17, 15), Color.FromArgb(150, 218, 174, 72));
            AddItems(scene, atlas, items);
            scene.HasTradingCardShop = true;
            scene.HasTradingCardInventory = true;
            scene.HasCardSerials = true;
            scene.HasClippedText = true;
        }

        private static void DrawMarketplaceLedger(DeadSignalOpenGlMultiplayerEconomyScene scene, DeadSignalOpenGlDynamicTextAtlas atlas, List<DeadSignalOpenGlDynamicTextItem> items)
        {
            scene.MinQuads = 32;
            RectangleF white = atlas.WhiteSource;
            AddPanel(scene, white, 54, 48, scene.Width - 108, scene.Height - 96, Color.FromArgb(228, 13, 13, 11), Color.FromArgb(210, 218, 174, 72));
            AddPanel(scene, white, 92, 126, scene.Width - 184, 210, Color.FromArgb(190, 18, 17, 15), Color.FromArgb(160, 218, 174, 72));
            AddPanel(scene, white, 92, 362, scene.Width - 184, 222, Color.FromArgb(190, 12, 16, 19), Color.FromArgb(160, 94, 226, 255));
            for (int i = 0; i < 5; i++) AddSolid(scene, white, 118, 170 + i * 34, scene.Width - 236, 2, Color.FromArgb(80, 255, 239, 196));
            for (int i = 0; i < 5; i++) AddSolid(scene, white, 118, 414 + i * 34, scene.Width - 236, 2, Color.FromArgb(80, 94, 226, 255));
            AddItems(scene, atlas, items);
            scene.HasPlayerMarketplace = true;
            scene.HasPublicLedger = true;
            scene.HasClippedText = true;
        }

        private static void DrawTransferDialog(DeadSignalOpenGlMultiplayerEconomyScene scene, DeadSignalOpenGlDynamicTextAtlas atlas, List<DeadSignalOpenGlDynamicTextItem> items)
        {
            scene.MinQuads = 30;
            RectangleF white = atlas.WhiteSource;
            AddPanel(scene, white, 176, 84, scene.Width - 352, scene.Height - 168, Color.FromArgb(236, 14, 13, 11), Color.FromArgb(225, 218, 174, 72));
            AddPanel(scene, white, 230, 190, scene.Width - 460, 70, Color.FromArgb(180, 26, 31, 35), Color.FromArgb(175, 94, 226, 255));
            AddPanel(scene, white, 230, 286, scene.Width - 460, 70, Color.FromArgb(180, 26, 31, 35), Color.FromArgb(175, 94, 226, 255));
            AddPanel(scene, white, 230, 402, 180, 54, Color.FromArgb(210, 80, 26, 26), Color.FromArgb(255, 255, 90, 76));
            AddPanel(scene, white, 436, 402, 180, 54, Color.FromArgb(180, 38, 35, 29), Color.FromArgb(225, 218, 174, 72));
            AddItems(scene, atlas, items);
            scene.HasTransferDialog = true;
        }

        private static List<DeadSignalOpenGlDynamicTextItem> BuildItems(DeadSignalOpenGlMultiplayerEconomySceneKind kind, int width, int height)
        {
            List<DeadSignalOpenGlDynamicTextItem> items = new List<DeadSignalOpenGlDynamicTextItem>();
            RectangleF full = new RectangleF(0, 0, width, height);
            if (kind == DeadSignalOpenGlMultiplayerEconomySceneKind.RemotePlayersDeathmatch)
            {
                Add(items, "dm", "dm_title", "DEATHMATCH LIVE", 72, 72, 0.70f, full, true);
                Add(items, "dm", "dm_score", "P1 8   Mason 7   Joey 5   Bot_Iris 3", 72, 116, 0.44f, full, true);
                Add(items, "dm", "dm_remote_1", "Mason Lv 22", width * 0.35f - 48, height * 0.35f - 38, 0.36f, full, true);
                Add(items, "dm", "dm_remote_2", "Joey Lv 15", width * 0.63f - 44, height * 0.40f - 38, 0.36f, full, true);
                Add(items, "dm", "dm_remote_3", "Iris Bot Lv 4", width * 0.52f - 52, height * 0.55f - 38, 0.36f, full, true);
                Add(items, "drops", "drop_prompt", "Hold E / X to pick up Thompson + ammo", width - 336, height - 96, 0.42f, new RectangleF(width - 336, height - 96, 260, 32), true);
            }
            else if (kind == DeadSignalOpenGlMultiplayerEconomySceneKind.SplitScreenScoreboardOwnership)
            {
                Add(items, "split", "split_title", "SPLIT-SCREEN MATCH SCOREBOARD", 118, 106, 0.66f, full, true);
                Add(items, "split", "split_rows", "P1 PILOT  12K  4D     P2 JOEY  8K  5D     BOT IRIS  6K  7D", 126, 168, 0.46f, new RectangleF(126, 168, width - 252, 34), true);
                Add(items, "split", "split_timer", "Match timer 07:12   Tab/select map   Hold select scoreboard", 126, 218, 0.42f, full, true);
                Add(items, "split", "p1_panel", "P1 owned hit markers and score popups", 138, 418, 0.38f, full, true);
                Add(items, "split", "p2_panel", "P2 owned respawn prompts and pickups", width / 2f + 104, 418, 0.38f, full, true);
            }
            else if (kind == DeadSignalOpenGlMultiplayerEconomySceneKind.LobbyQuickplayChatFriends)
            {
                Add(items, "lobby", "lobby_title", "LOBBY / QUICKPLAY / FRIENDS", 88, 82, 0.72f, full, true);
                Add(items, "lobby", "friends_title", "Friends", 116, 154, 0.54f, full, true);
                Add(items, "lobby", "friend_1", "Joey - Online - Bunker lobby", 116, 206, 0.42f, full, true);
                Add(items, "lobby", "friend_2", "Mason - In match - Deathmatch", 116, 250, 0.42f, full, true);
                Add(items, "lobby", "chat_title", "Chat logged notice", 466, 154, 0.52f, full, true);
                Add(items, "lobby", "chat_1", "Pilot: quickplay starts when matched", 466, 204, 0.42f, full, true);
                Add(items, "lobby", "chat_2", "system: host controls selected map", 466, 246, 0.42f, full, true);
                Add(items, "quickplay", "quick_status", "Quickplay: matched 1/2 - game starts in 30 seconds", 466, 468, 0.44f, new RectangleF(466, 468, width - 560, 34), true);
            }
            else if (kind == DeadSignalOpenGlMultiplayerEconomySceneKind.MiningFarmEconomy)
            {
                Add(items, "mine", "mine_title", "MINING FARM ECONOMY", 84, 76, 0.72f, full, true);
                Add(items, "mine", "mine_timer", "Next block in 09:58   Reward + marketplace fees distribute by power", 112, 154, 0.44f, new RectangleF(112, 154, 290, 54), true);
                Add(items, "mine", "mine_power", "Your miners: 3   Power: 128   Network: 1024   Est. share: 12.5%", 112, 224, 0.42f, full, true);
                Add(items, "mine", "miner_row_1", "Starter Miner UID M-1022   Power 8   Owned by Pilot", 510, 164, 0.40f, full, true);
                Add(items, "mine", "miner_row_2", "Deep Miner UID M-2209   Power 42   Listed: 75 GOLD", 510, 216, 0.40f, full, true);
                Add(items, "ledger", "mine_ledger", "Ledger: block 124 paid 0.000390 GOLD to Pilot; fees queued 1000 GOLD", 510, 374, 0.40f, new RectangleF(510, 374, width - 620, 32), true);
            }
            else if (kind == DeadSignalOpenGlMultiplayerEconomySceneKind.TradingCardShopInventory)
            {
                Add(items, "cards", "cards_title", "CARD SHOP AND INVENTORY", 86, 78, 0.72f, full, true);
                Add(items, "cards", "pink_title", "Pink Pistol", 112, 294, 0.50f, full, true);
                Add(items, "cards", "pink_serial", "Supply 5   Owned: 1/5, 3/5", 112, 334, 0.38f, new RectangleF(112, 334, 168, 28), true);
                Add(items, "cards", "red_title", "Red Pistol", 378, 294, 0.50f, full, true);
                Add(items, "cards", "red_serial", "Supply 1000   Owned: 60/1000, 75/1000, 81/1000, 155/1000", 378, 334, 0.38f, new RectangleF(378, 334, 170, 28), true);
                Add(items, "cards", "stack", "Stacked serial display: 60/1000, 75/1000, 81/1000, 155/1000, 480/1000, 812/1000", 654, 188, 0.40f, new RectangleF(654, 188, width - 748, 34), true);
                Add(items, "cards", "equip_rule", "Equip rule: one card per modified asset, bunker pistol skin conflict enforced", 654, 334, 0.40f, new RectangleF(654, 334, width - 748, 34), true);
            }
            else if (kind == DeadSignalOpenGlMultiplayerEconomySceneKind.PlayerMarketplaceLedger)
            {
                Add(items, "market", "market_title", "PLAYER MARKETPLACE", 92, 82, 0.70f, full, true);
                Add(items, "market", "market_1", "Pink Pistol #3/5   Seller Joey   Price 4200 GOLD   Buy now", 126, 156, 0.40f, full, true);
                Add(items, "market", "market_2", "Deep Miner M-2209   Seller Mason   Power 42   Price 75 GOLD", 126, 202, 0.40f, full, true);
                Add(items, "market", "market_3", "Red Pistol #75/1000   Seller Pilot   Price 250 GOLD", 126, 248, 0.40f, full, true);
                Add(items, "ledger", "ledger_title", "PUBLIC LEDGER", 126, 392, 0.52f, full, true);
                Add(items, "ledger", "ledger_1", "2026-06-30 block 124 mined 0.000390 GOLD to Pilot; card fee pool paid to miners", 126, 436, 0.38f, new RectangleF(126, 436, width - 252, 28), true);
                Add(items, "ledger", "ledger_2", "Trade TX-8842: Joey -> Mason Pink Pistol #3/5, fee queued for next block", 126, 482, 0.38f, new RectangleF(126, 482, width - 252, 28), true);
            }
            else
            {
                Add(items, "transfer", "transfer_title", "TRANSFER GOLD / CARD / MINER", 230, 126, 0.72f, full, true);
                Add(items, "transfer", "transfer_to", "Send to handle: Joey", 252, 210, 0.46f, full, true);
                Add(items, "transfer", "transfer_item", "Item: Red Pistol #75/1000 or 20.00000000 GOLD", 252, 306, 0.46f, new RectangleF(252, 306, width - 504, 34), true);
                Add(items, "transfer", "transfer_key", "Temporary transaction key generated only for this transfer", 252, 368, 0.42f, new RectangleF(252, 368, width - 504, 34), true);
                Add(items, "transfer", "transfer_confirm", "Confirm", 270, 418, 0.46f, full, true);
                Add(items, "transfer", "transfer_cancel", "Cancel", 476, 418, 0.46f, full, true);
            }
            return items;
        }

        private static void Add(List<DeadSignalOpenGlDynamicTextItem> items, string bucket, string id, string text, float x, float y, float scale, RectangleF clip, bool required)
        {
            items.Add(new DeadSignalOpenGlDynamicTextItem(id, bucket, text, new RectangleF(x, y, 1, 1), clip, scale, required));
        }

        private static void AddItems(DeadSignalOpenGlMultiplayerEconomyScene scene, DeadSignalOpenGlDynamicTextAtlas atlas, List<DeadSignalOpenGlDynamicTextItem> items)
        {
            for (int i = 0; i < items.Count; i++) AddTextItem(scene, atlas, items[i]);
        }

        private static void AddTextItem(DeadSignalOpenGlMultiplayerEconomyScene scene, DeadSignalOpenGlDynamicTextAtlas atlas, DeadSignalOpenGlDynamicTextItem item)
        {
            RectangleF src;
            if (!atlas.Rects.TryGetValue(item.Id, out src))
            {
                if (item.Required) scene.RequiredTextOk = false;
                return;
            }
            RectangleF dest = new RectangleF(item.Destination.X, item.Destination.Y, src.Width * item.Scale, src.Height * item.Scale);
            RectangleF clip = item.Clip;
            if (clip.Width <= 0f || clip.Height <= 0f) clip = new RectangleF(0, 0, scene.Width, scene.Height);
            RectangleF clipped = RectangleF.Intersect(dest, clip);
            if (clipped.Width <= 0f || clipped.Height <= 0f)
            {
                scene.RejectedClipQuads++;
                if (item.Required) scene.RequiredTextOk = false;
                return;
            }
            RectangleF drawSource = src;
            bool wasClipped = Math.Abs(clipped.X - dest.X) > 0.01f || Math.Abs(clipped.Y - dest.Y) > 0.01f || Math.Abs(clipped.Width - dest.Width) > 0.01f || Math.Abs(clipped.Height - dest.Height) > 0.01f;
            if (wasClipped)
            {
                float left = (clipped.Left - dest.Left) / Math.Max(1f, dest.Width);
                float top = (clipped.Top - dest.Top) / Math.Max(1f, dest.Height);
                float right = (dest.Right - clipped.Right) / Math.Max(1f, dest.Width);
                float bottom = (dest.Bottom - clipped.Bottom) / Math.Max(1f, dest.Height);
                drawSource = new RectangleF(src.Left + src.Width * left, src.Top + src.Height * top, src.Width * Math.Max(0.01f, 1f - left - right), src.Height * Math.Max(0.01f, 1f - top - bottom));
                scene.ClippedTextQuads++;
                scene.HasClippedText = true;
            }
            scene.Quads.Add(new DeadSignalOpenGlWallQuad(clipped, drawSource, Color.White));
            scene.TextQuads++;
        }

        private static void DrawGameplayBackdrop(DeadSignalOpenGlMultiplayerEconomyScene scene, RectangleF white, bool colditz)
        {
            AddGradient(scene, white, 0, 0, scene.Width, scene.Height * 0.45f, colditz ? Color.FromArgb(255, 24, 32, 50) : Color.FromArgb(255, 12, 14, 18), Color.FromArgb(255, 43, 44, 44));
            AddGradient(scene, white, 0, scene.Height * 0.45f, scene.Width, scene.Height * 0.55f, Color.FromArgb(255, 34, 33, 29), Color.FromArgb(255, 12, 11, 10));
            for (int x = 0; x < scene.Width; x += 96) AddSolid(scene, white, x, scene.Height * 0.45f, 2, scene.Height * 0.55f, Color.FromArgb(38, 218, 174, 72));
        }

        private static void DrawGameplayPanel(DeadSignalOpenGlMultiplayerEconomyScene scene, RectangleF white, RectangleF view, Color top)
        {
            AddGradient(scene, white, view.X, view.Y, view.Width, view.Height * 0.45f, top, Color.FromArgb(255, 45, 46, 46));
            AddGradient(scene, white, view.X, view.Y + view.Height * 0.45f, view.Width, view.Height * 0.55f, Color.FromArgb(255, 34, 33, 29), Color.FromArgb(255, 12, 11, 10));
        }

        private static void DrawRemoteMarker(DeadSignalOpenGlMultiplayerEconomyScene scene, RectangleF white, float x, float y, Color color)
        {
            AddSolid(scene, white, x - 18, y - 34, 36, 64, color);
            AddSolid(scene, white, x - 28, y + 28, 56, 12, Color.FromArgb(190, color.R, color.G, color.B));
            AddSolid(scene, white, x - 40, y - 54, 80, 22, Color.FromArgb(150, 13, 13, 12));
        }

        private static void DrawMinerIcon(DeadSignalOpenGlMultiplayerEconomyScene scene, RectangleF white, int x, int y, Color accent)
        {
            AddSolid(scene, white, x + 18, y, 42, 70, Color.FromArgb(215, 39, 43, 44));
            AddSolid(scene, white, x + 10, y + 20, 58, 16, accent);
            AddSolid(scene, white, x + 24, y + 80, 30, 18, Color.FromArgb(210, 218, 174, 72));
        }

        private static void DrawCard(DeadSignalOpenGlMultiplayerEconomyScene scene, RectangleF white, int x, int y, int w, int h, Color accent)
        {
            AddPanel(scene, white, x, y, w, h, Color.FromArgb(230, 22, 19, 22), accent);
            AddSolid(scene, white, x + 42, y + 46, w - 84, 26, accent);
            AddSolid(scene, white, x + 70, y + 78, w - 140, 22, Color.FromArgb(235, 246, 238, 216));
            AddSolid(scene, white, x + 34, y + 126, w - 68, 92, Color.FromArgb(120, accent.R, accent.G, accent.B));
        }

        private static void AddPanel(DeadSignalOpenGlMultiplayerEconomyScene scene, RectangleF white, float x, float y, float w, float h, Color fill, Color border)
        {
            AddSolid(scene, white, x, y, w, h, fill);
            AddSolid(scene, white, x, y, w, 2, border);
            AddSolid(scene, white, x, y + h - 2, w, 2, border);
            AddSolid(scene, white, x, y, 2, h, border);
            AddSolid(scene, white, x + w - 2, y, 2, h, border);
        }

        private static void AddSolid(DeadSignalOpenGlMultiplayerEconomyScene scene, RectangleF white, float x, float y, float w, float h, Color color)
        {
            AddGradient(scene, white, x, y, w, h, color, color);
        }

        private static void AddGradient(DeadSignalOpenGlMultiplayerEconomyScene scene, RectangleF white, float x, float y, float w, float h, Color top, Color bottom)
        {
            if (w <= 0f || h <= 0f) return;
            scene.Quads.Add(new DeadSignalOpenGlWallQuad(new RectangleF(x, y, w, h), white, top, top, bottom, bottom));
        }
    }

    internal static class DeadSignalOpenGlProductionMultiplayerEconomyProbe
    {
        public static void Run(string buildName)
        {
            string cleanBuild = string.IsNullOrWhiteSpace(buildName) ? "Client" : buildName.Trim();
            string root = AppDomain.CurrentDomain.BaseDirectory;
            string stamp = DateTime.UtcNow.ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture);
            string outputDir = Path.Combine(root, "diagnostics", "ogl_prod_multiplayer_economy", "multi_econ_" + SafeName(cleanBuild) + "_" + stamp);
            Directory.CreateDirectory(outputDir);

            List<DeadSignalOpenGlMultiplayerEconomyValidation> validations = new List<DeadSignalOpenGlMultiplayerEconomyValidation>();
            DeadSignalOpenGlStatus finalStatus = new DeadSignalOpenGlStatus();
            Exception failure = null;

            using (Form form = BuildForm(cleanBuild + " Production OpenGL Multiplayer Economy", 1280, 720))
            using (DeadSignalOpenGlMultiplayerEconomyProbeControl control = new DeadSignalOpenGlMultiplayerEconomyProbeControl())
            {
                control.Dock = DockStyle.Fill;
                control.VSync = true;
                form.Controls.Add(control);
                form.Shown += delegate
                {
                    try
                    {
                        DeadSignalOpenGlMultiplayerEconomyFrame warmup = control.CaptureFrame(DeadSignalOpenGlMultiplayerEconomySceneKind.RemotePlayersDeathmatch);
                        if (warmup != null && warmup.Frame != null) warmup.Frame.Dispose();

                        validations.Add(Capture(outputDir, control, DeadSignalOpenGlMultiplayerEconomySceneKind.RemotePlayersDeathmatch, false, "01_remote_players_deathmatch_drops"));
                        validations.Add(Capture(outputDir, control, DeadSignalOpenGlMultiplayerEconomySceneKind.SplitScreenScoreboardOwnership, true, "02_splitscreen_scoreboard_ownership"));
                        validations.Add(Capture(outputDir, control, DeadSignalOpenGlMultiplayerEconomySceneKind.LobbyQuickplayChatFriends, false, "03_lobby_quickplay_chat_friends"));
                        validations.Add(Capture(outputDir, control, DeadSignalOpenGlMultiplayerEconomySceneKind.MiningFarmEconomy, false, "04_mining_farm_panels_ledger"));
                        validations.Add(Capture(outputDir, control, DeadSignalOpenGlMultiplayerEconomySceneKind.TradingCardShopInventory, false, "05_trading_card_shop_inventory_serials"));
                        validations.Add(Capture(outputDir, control, DeadSignalOpenGlMultiplayerEconomySceneKind.PlayerMarketplaceLedger, false, "06_player_marketplace_public_ledger"));
                        validations.Add(Capture(outputDir, control, DeadSignalOpenGlMultiplayerEconomySceneKind.TransferDialog, false, "07_transfer_dialog"));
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

            DeadSignalOpenGlProductionMultiplayerEconomyCoverage coverage = BuildCoverage(validations);
            string reportPath = Path.Combine(outputDir, "production_multiplayer_economy_report.md");
            bool passed = failure == null && finalStatus.FunctionLoaderReady && coverage.Passed;
            WriteReport(reportPath, cleanBuild, validations, coverage, finalStatus, passed, failure);

            if (!passed)
            {
                if (failure != null) throw new InvalidOperationException("Production OpenGL multiplayer/economy probe failed. Report: " + reportPath, failure);
                throw new InvalidOperationException("Production OpenGL multiplayer/economy validation failed. Report: " + reportPath);
            }

            Console.WriteLine("Production OpenGL multiplayer/economy probe passed.");
            Console.WriteLine("Report: " + reportPath);
            Console.WriteLine("Captures: " + validations.Count.ToString(CultureInfo.InvariantCulture));
        }

        private static DeadSignalOpenGlMultiplayerEconomyValidation Capture(string outputDir, DeadSignalOpenGlMultiplayerEconomyProbeControl control, DeadSignalOpenGlMultiplayerEconomySceneKind kind, bool splitScreen, string label)
        {
            DeadSignalOpenGlMultiplayerEconomyFrame frame = control.CaptureFrame(kind);
            string capturePath = Path.Combine(outputDir, label + "_gl.png");
            frame.Frame.Save(capturePath, ImageFormat.Png);
            DeadSignalOpenGlMultiplayerEconomyValidation validation = BuildValidation(frame, capturePath, label);
            validation.HasSplitOwnership = validation.HasSplitOwnership || splitScreen;
            frame.Frame.Dispose();
            return validation;
        }

        private static DeadSignalOpenGlMultiplayerEconomyValidation BuildValidation(DeadSignalOpenGlMultiplayerEconomyFrame frame, string path, string label)
        {
            DeadSignalOpenGlMultiplayerEconomyValidation v = new DeadSignalOpenGlMultiplayerEconomyValidation();
            v.Label = label ?? "";
            v.Scene = frame.Kind.ToString();
            v.CapturePath = path ?? "";
            v.Width = frame.Frame.Width;
            v.Height = frame.Frame.Height;
            v.VisiblePixels = CountVisiblePixels(frame.Frame);
            v.TextQuads = frame.Scene.TextQuads;
            v.ClippedTextQuads = frame.Scene.ClippedTextQuads;
            v.RejectedClipQuads = frame.Scene.RejectedClipQuads;
            v.QuadCount = frame.QuadCount;
            v.VertexCount = frame.VertexCount;
            v.BufferUploads = frame.BufferUploads;
            v.GpuMs = frame.GpuMs;
            v.CacheHit = frame.Scene.CacheHit;
            v.RequiredTextOk = frame.Scene.RequiredTextOk;
            v.HasRemotePlayerLabels = frame.Scene.HasRemotePlayerLabels;
            v.HasDeathmatchScoreboardOwnership = frame.Scene.HasDeathmatchScoreboardOwnership;
            v.HasDroppedWeaponPrompts = frame.Scene.HasDroppedWeaponPrompts;
            v.HasLobbyChatFriends = frame.Scene.HasLobbyChatFriends;
            v.HasQuickplayStatus = frame.Scene.HasQuickplayStatus;
            v.HasMiningPanels = frame.Scene.HasMiningPanels;
            v.HasTradingCardShop = frame.Scene.HasTradingCardShop;
            v.HasTradingCardInventory = frame.Scene.HasTradingCardInventory;
            v.HasCardSerials = frame.Scene.HasCardSerials;
            v.HasPlayerMarketplace = frame.Scene.HasPlayerMarketplace;
            v.HasPublicLedger = frame.Scene.HasPublicLedger;
            v.HasTransferDialog = frame.Scene.HasTransferDialog;
            v.HasSplitOwnership = frame.Scene.HasSplitOwnership;
            v.HasClippedText = frame.Scene.HasClippedText;

            bool common = v.RequiredTextOk && v.VisiblePixels >= 7000 && v.TextQuads >= 4 && v.QuadCount >= frame.Scene.MinQuads && v.VertexCount == v.QuadCount * 6 && v.BufferUploads == 1 && v.RejectedClipQuads == 0;
            bool sceneOk = true;
            if (frame.Kind == DeadSignalOpenGlMultiplayerEconomySceneKind.RemotePlayersDeathmatch) sceneOk = v.HasRemotePlayerLabels && v.HasDroppedWeaponPrompts;
            else if (frame.Kind == DeadSignalOpenGlMultiplayerEconomySceneKind.SplitScreenScoreboardOwnership) sceneOk = v.HasDeathmatchScoreboardOwnership && v.HasSplitOwnership;
            else if (frame.Kind == DeadSignalOpenGlMultiplayerEconomySceneKind.LobbyQuickplayChatFriends) sceneOk = v.HasLobbyChatFriends && v.HasQuickplayStatus;
            else if (frame.Kind == DeadSignalOpenGlMultiplayerEconomySceneKind.MiningFarmEconomy) sceneOk = v.HasMiningPanels && v.HasPublicLedger;
            else if (frame.Kind == DeadSignalOpenGlMultiplayerEconomySceneKind.TradingCardShopInventory) sceneOk = v.HasTradingCardShop && v.HasTradingCardInventory && v.HasCardSerials && v.HasClippedText;
            else if (frame.Kind == DeadSignalOpenGlMultiplayerEconomySceneKind.PlayerMarketplaceLedger) sceneOk = v.HasPlayerMarketplace && v.HasPublicLedger && v.HasClippedText;
            else sceneOk = v.HasTransferDialog;
            v.Passed = common && sceneOk;
            return v;
        }

        private static DeadSignalOpenGlProductionMultiplayerEconomyCoverage BuildCoverage(List<DeadSignalOpenGlMultiplayerEconomyValidation> validations)
        {
            DeadSignalOpenGlProductionMultiplayerEconomyCoverage coverage = new DeadSignalOpenGlProductionMultiplayerEconomyCoverage();
            coverage.Captures = validations == null ? 0 : validations.Count;
            if (validations == null) return coverage;
            for (int i = 0; i < validations.Count; i++)
            {
                DeadSignalOpenGlMultiplayerEconomyValidation v = validations[i];
                if (v == null) continue;
                if (v.Passed) coverage.PassedCaptures++;
                if (v.CacheHit) coverage.CacheHitCaptures++;
                if (v.HasSplitOwnership) coverage.SplitCaptures++;
                coverage.TotalVisiblePixels += v.VisiblePixels;
                coverage.TotalTextQuads += v.TextQuads;
                coverage.TotalClippedTextQuads += v.ClippedTextQuads;
                coverage.TotalRejectedClipQuads += v.RejectedClipQuads;
                coverage.TotalQuads += v.QuadCount;
                coverage.TotalVertices += v.VertexCount;
                coverage.TotalBufferUploads += v.BufferUploads;
                if (v.GpuMs > coverage.MaxGpuMs) coverage.MaxGpuMs = v.GpuMs;
                coverage.HasRemotePlayerLabels = coverage.HasRemotePlayerLabels || v.HasRemotePlayerLabels;
                coverage.HasDeathmatchScoreboardOwnership = coverage.HasDeathmatchScoreboardOwnership || v.HasDeathmatchScoreboardOwnership;
                coverage.HasDroppedWeaponPrompts = coverage.HasDroppedWeaponPrompts || v.HasDroppedWeaponPrompts;
                coverage.HasLobbyChatFriends = coverage.HasLobbyChatFriends || v.HasLobbyChatFriends;
                coverage.HasQuickplayStatus = coverage.HasQuickplayStatus || v.HasQuickplayStatus;
                coverage.HasMiningPanels = coverage.HasMiningPanels || v.HasMiningPanels;
                coverage.HasTradingCardShop = coverage.HasTradingCardShop || v.HasTradingCardShop;
                coverage.HasTradingCardInventory = coverage.HasTradingCardInventory || v.HasTradingCardInventory;
                coverage.HasCardSerials = coverage.HasCardSerials || v.HasCardSerials;
                coverage.HasPlayerMarketplace = coverage.HasPlayerMarketplace || v.HasPlayerMarketplace;
                coverage.HasPublicLedger = coverage.HasPublicLedger || v.HasPublicLedger;
                coverage.HasTransferDialog = coverage.HasTransferDialog || v.HasTransferDialog;
                coverage.HasSplitOwnership = coverage.HasSplitOwnership || v.HasSplitOwnership;
                coverage.HasClippedText = coverage.HasClippedText || v.HasClippedText;
            }
            return coverage;
        }

        private static void WriteReport(string reportPath, string buildName, List<DeadSignalOpenGlMultiplayerEconomyValidation> validations, DeadSignalOpenGlProductionMultiplayerEconomyCoverage coverage, DeadSignalOpenGlStatus status, bool passed, Exception failure)
        {
            using (StreamWriter writer = new StreamWriter(reportPath, false))
            {
                writer.WriteLine("# Production OpenGL Multiplayer And Economy Overlay Probe");
                writer.WriteLine();
                writer.WriteLine("- Build: `" + buildName + "`");
                writer.WriteLine("- Version: `" + NativeServerClient.ProtocolVersion + "`");
                writer.WriteLine("- Result: `" + (passed ? "PASS" : "FAIL") + "`");
                writer.WriteLine("- Function loader ready: `" + status.FunctionLoaderReady + "`");
                writer.WriteLine("- Renderer: `" + status.Renderer + "`");
                writer.WriteLine("- Version string: `" + status.Version + "`");
                writer.WriteLine("- Captures: `" + coverage.Captures.ToString(CultureInfo.InvariantCulture) + "`");
                writer.WriteLine("- Passed captures: `" + coverage.PassedCaptures.ToString(CultureInfo.InvariantCulture) + "`");
                writer.WriteLine("- Cache-hit captures: `" + coverage.CacheHitCaptures.ToString(CultureInfo.InvariantCulture) + "`");
                writer.WriteLine("- Split-screen captures: `" + coverage.SplitCaptures.ToString(CultureInfo.InvariantCulture) + "`");
                writer.WriteLine("- Total visible pixels: `" + coverage.TotalVisiblePixels.ToString(CultureInfo.InvariantCulture) + "`");
                writer.WriteLine("- Total text/clipped text quads: `" + coverage.TotalTextQuads.ToString(CultureInfo.InvariantCulture) + " / " + coverage.TotalClippedTextQuads.ToString(CultureInfo.InvariantCulture) + "`");
                writer.WriteLine("- Total rejected clip quads: `" + coverage.TotalRejectedClipQuads.ToString(CultureInfo.InvariantCulture) + "`");
                writer.WriteLine("- Total quads/vertices/uploads: `" + coverage.TotalQuads.ToString(CultureInfo.InvariantCulture) + " / " + coverage.TotalVertices.ToString(CultureInfo.InvariantCulture) + " / " + coverage.TotalBufferUploads.ToString(CultureInfo.InvariantCulture) + "`");
                writer.WriteLine("- Max GPU ms: `" + coverage.MaxGpuMs.ToString("0.###", CultureInfo.InvariantCulture) + "`");
                writer.WriteLine("- Required coverage: `" + CoverageFlags(coverage) + "`");
                if (failure != null) writer.WriteLine("- Failure: `" + failure.GetType().Name + ": " + failure.Message.Replace("`", "'") + "`");
                writer.WriteLine();
                writer.WriteLine("| Capture | Scene | Pass | Cache | Text | Clipped | Pixels | Quads | GPU ms | Flags |");
                writer.WriteLine("|---|---|---:|---:|---:|---:|---:|---:|---:|---|");
                if (validations != null)
                {
                    for (int i = 0; i < validations.Count; i++)
                    {
                        DeadSignalOpenGlMultiplayerEconomyValidation v = validations[i];
                        writer.WriteLine("| `" + v.Label + "` | `" + v.Scene + "` | `" + v.Passed + "` | `" + v.CacheHit + "` | `" + v.TextQuads.ToString(CultureInfo.InvariantCulture) + "` | `" + v.ClippedTextQuads.ToString(CultureInfo.InvariantCulture) + "` | `" + v.VisiblePixels.ToString(CultureInfo.InvariantCulture) + "` | `" + v.QuadCount.ToString(CultureInfo.InvariantCulture) + "` | `" + v.GpuMs.ToString("0.###", CultureInfo.InvariantCulture) + "` | `" + ValidationFlags(v) + "` |");
                    }
                }
            }
        }

        private static string CoverageFlags(DeadSignalOpenGlProductionMultiplayerEconomyCoverage c)
        {
            List<string> names = new List<string>();
            if (c.HasRemotePlayerLabels) names.Add("remote-labels");
            if (c.HasDeathmatchScoreboardOwnership) names.Add("deathmatch-scoreboard");
            if (c.HasDroppedWeaponPrompts) names.Add("dropped-weapons");
            if (c.HasLobbyChatFriends) names.Add("lobby-chat-friends");
            if (c.HasQuickplayStatus) names.Add("quickplay");
            if (c.HasMiningPanels) names.Add("mining");
            if (c.HasTradingCardShop) names.Add("card-shop");
            if (c.HasTradingCardInventory) names.Add("card-inventory");
            if (c.HasCardSerials) names.Add("card-serials");
            if (c.HasPlayerMarketplace) names.Add("player-market");
            if (c.HasPublicLedger) names.Add("ledger");
            if (c.HasTransferDialog) names.Add("transfer");
            if (c.HasSplitOwnership) names.Add("split");
            if (c.HasClippedText) names.Add("clipping");
            return names.Count == 0 ? "none" : string.Join(", ", names.ToArray());
        }

        private static string ValidationFlags(DeadSignalOpenGlMultiplayerEconomyValidation v)
        {
            List<string> names = new List<string>();
            if (v.HasRemotePlayerLabels) names.Add("remote-labels");
            if (v.HasDeathmatchScoreboardOwnership) names.Add("deathmatch-scoreboard");
            if (v.HasDroppedWeaponPrompts) names.Add("dropped-weapons");
            if (v.HasLobbyChatFriends) names.Add("lobby-chat-friends");
            if (v.HasQuickplayStatus) names.Add("quickplay");
            if (v.HasMiningPanels) names.Add("mining");
            if (v.HasTradingCardShop) names.Add("card-shop");
            if (v.HasTradingCardInventory) names.Add("card-inventory");
            if (v.HasCardSerials) names.Add("card-serials");
            if (v.HasPlayerMarketplace) names.Add("player-market");
            if (v.HasPublicLedger) names.Add("ledger");
            if (v.HasTransferDialog) names.Add("transfer");
            if (v.HasSplitOwnership) names.Add("split");
            if (v.HasClippedText) names.Add("clipping");
            return names.Count == 0 ? "none" : string.Join(", ", names.ToArray());
        }

        private static int CountVisiblePixels(Bitmap bitmap)
        {
            int count = 0;
            for (int y = 0; y < bitmap.Height; y += 2)
            {
                for (int x = 0; x < bitmap.Width; x += 2)
                {
                    Color c = bitmap.GetPixel(x, y);
                    if (c.R > 75 || c.G > 75 || c.B > 75) count += 4;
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

        private static string SafeName(string value)
        {
            if (string.IsNullOrWhiteSpace(value)) return "client";
            char[] chars = value.ToCharArray();
            for (int i = 0; i < chars.Length; i++)
            {
                if (!char.IsLetterOrDigit(chars[i])) chars[i] = '_';
            }
            return new string(chars).Trim('_');
        }
    }
}
