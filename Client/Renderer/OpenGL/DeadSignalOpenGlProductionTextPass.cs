using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Text;
using System.Windows.Forms;

namespace DeadSignalNative
{
    internal enum DeadSignalOpenGlDynamicTextSceneKind
    {
        ProfileLeaderboard,
        ProfileLeaderboardStable,
        MiningTimerStable,
        MiningTimerDirty,
        ChatLobby,
        CardSerials,
        ServerErrorTextEntry,
        ControllerPrompts,
        ClippedScrollList
    }

    internal sealed class DeadSignalOpenGlDynamicTextItem
    {
        public readonly string Id;
        public readonly string Bucket;
        public readonly string Text;
        public readonly RectangleF Destination;
        public readonly RectangleF Clip;
        public readonly float Scale;
        public readonly bool Required;

        public DeadSignalOpenGlDynamicTextItem(string id, string bucket, string text, RectangleF destination, RectangleF clip, float scale, bool required)
        {
            Id = id ?? "";
            Bucket = bucket ?? "general";
            Text = text ?? "";
            Destination = destination;
            Clip = clip;
            Scale = scale <= 0f ? 1f : scale;
            Required = required;
        }
    }

    internal sealed class DeadSignalOpenGlDynamicTextScene
    {
        public readonly int Width;
        public readonly int Height;
        public readonly List<DeadSignalOpenGlWallQuad> Quads = new List<DeadSignalOpenGlWallQuad>();
        public bool RequiredTextOk = true;
        public int TextQuads;
        public int ClippedTextQuads;
        public int RejectedClipQuads;
        public int MinQuads = 28;
        public string DirtyBuckets = "";
        public bool CacheHit;
        public int DirtyUploads;
        public bool HasProfileNames;
        public bool HasLeaderboardRows;
        public bool HasChatLog;
        public bool HasCardSerials;
        public bool HasMiningTimer;
        public bool HasServerError;
        public bool HasTextEntry;
        public bool HasControllerPrompts;
        public bool HasClippedText;

        public DeadSignalOpenGlDynamicTextScene(int width, int height)
        {
            Width = Math.Max(1, width);
            Height = Math.Max(1, height);
        }
    }

    internal sealed class DeadSignalOpenGlDynamicTextAtlas
    {
        public readonly Bitmap Bitmap;
        public readonly Dictionary<string, RectangleF> Rects;
        public readonly RectangleF WhiteSource;
        public readonly string Signature;

        public DeadSignalOpenGlDynamicTextAtlas(Bitmap bitmap, Dictionary<string, RectangleF> rects, RectangleF whiteSource, string signature)
        {
            Bitmap = bitmap;
            Rects = rects;
            WhiteSource = whiteSource;
            Signature = signature ?? "";
        }
    }

    internal sealed class DeadSignalOpenGlDynamicTextFrame
    {
        public readonly DeadSignalOpenGlDynamicTextSceneKind Kind;
        public readonly DeadSignalOpenGlDynamicTextScene Scene;
        public readonly Bitmap Frame;
        public readonly int TextureId;
        public readonly int ProgramId;
        public readonly int VertexBufferId;
        public readonly int QuadCount;
        public readonly int VertexCount;
        public readonly int BufferUploads;
        public readonly double GpuMs;

        public DeadSignalOpenGlDynamicTextFrame(DeadSignalOpenGlDynamicTextSceneKind kind, DeadSignalOpenGlDynamicTextScene scene, Bitmap frame, int textureId, int programId, int vertexBufferId, int quadCount, int vertexCount, int bufferUploads, double gpuMs)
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

    internal sealed class DeadSignalOpenGlDynamicTextValidation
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
        public int DirtyUploads;
        public string DirtyBuckets = "";
        public double GpuMs;
        public bool CacheHit;
        public bool RequiredTextOk;
        public bool Passed;
        public bool HasProfileNames;
        public bool HasLeaderboardRows;
        public bool HasChatLog;
        public bool HasCardSerials;
        public bool HasMiningTimer;
        public bool HasServerError;
        public bool HasTextEntry;
        public bool HasControllerPrompts;
        public bool HasClippedText;
    }

    internal sealed class DeadSignalOpenGlProductionTextCoverage
    {
        public int Captures;
        public int PassedCaptures;
        public int CacheHitCaptures;
        public int StableNoDirtyCaptures;
        public int TimerOnlyDirtyCaptures;
        public int TotalVisiblePixels;
        public int TotalTextQuads;
        public int TotalClippedTextQuads;
        public int TotalRejectedClipQuads;
        public int TotalQuads;
        public int TotalVertices;
        public int TotalBufferUploads;
        public int TotalDirtyUploads;
        public double MaxGpuMs;
        public bool HasProfileNames;
        public bool HasLeaderboardRows;
        public bool HasChatLog;
        public bool HasCardSerials;
        public bool HasMiningTimer;
        public bool HasServerError;
        public bool HasTextEntry;
        public bool HasControllerPrompts;
        public bool HasClippedText;

        public bool Passed
        {
            get
            {
                return Captures >= 9 &&
                    PassedCaptures == Captures &&
                    CacheHitCaptures >= 1 &&
                    StableNoDirtyCaptures >= 1 &&
                    TimerOnlyDirtyCaptures >= 1 &&
                    TotalVisiblePixels >= Captures * 7000 &&
                    TotalTextQuads >= 60 &&
                    TotalClippedTextQuads >= 2 &&
                    TotalRejectedClipQuads == 0 &&
                    TotalQuads >= 180 &&
                    TotalVertices == TotalQuads * 6 &&
                    TotalBufferUploads == Captures &&
                    TotalDirtyUploads >= 6 &&
                    HasProfileNames &&
                    HasLeaderboardRows &&
                    HasChatLog &&
                    HasCardSerials &&
                    HasMiningTimer &&
                    HasServerError &&
                    HasTextEntry &&
                    HasControllerPrompts &&
                    HasClippedText;
            }
        }
    }

    internal sealed class DeadSignalOpenGlDynamicTextProbeControl : Control
    {
        private DeadSignalOpenGlContext context;
        private DeadSignalOpenGlWallBatchRenderer renderer;

        public bool VSync = true;
        public string Error = "";

        public DeadSignalOpenGlStatus Status
        {
            get { return context != null ? context.Status : new DeadSignalOpenGlStatus(); }
        }

        public DeadSignalOpenGlDynamicTextProbeControl()
        {
            SetStyle(ControlStyles.Opaque | ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint, true);
            BackColor = Color.Black;
            TabStop = false;
        }

        public DeadSignalOpenGlDynamicTextFrame CaptureFrame(DeadSignalOpenGlDynamicTextSceneKind kind)
        {
            if (!IsHandleCreated) CreateControl();
            if (context == null) context = new DeadSignalOpenGlContext(this);

            DeadSignalOpenGlDynamicTextFrame frame = null;
            string renderError;
            bool ok = context.Render(Color.FromArgb(6, 7, 9), VSync, delegate(DeadSignalOpenGlFunctionLoader loader, int width, int height)
            {
                if (renderer == null) renderer = new DeadSignalOpenGlWallBatchRenderer(loader);
                List<DeadSignalOpenGlDynamicTextItem> items = BuildItems(kind, width, height);
                bool cacheHit;
                int dirtyUploads;
                string dirtyBuckets;
                DeadSignalOpenGlDynamicTextAtlas atlas = DeadSignalOpenGlDynamicTextAtlasCache.GetAtlas(items, out cacheHit, out dirtyUploads, out dirtyBuckets);
                using (DeadSignalOpenGlTexture texture = new DeadSignalOpenGlTexture(loader, atlas.Bitmap, "production-dynamic-text-atlas"))
                {
                    DeadSignalOpenGlDynamicTextScene scene = BuildScene(kind, width, height, atlas, items);
                    scene.CacheHit = cacheHit;
                    scene.DirtyUploads = dirtyUploads;
                    scene.DirtyBuckets = dirtyBuckets;
                    Stopwatch clock = Stopwatch.StartNew();
                    renderer.RenderBatch(texture, scene.Quads, width, height);
                    clock.Stop();
                    Bitmap bitmap = renderer.ReadFrame(width, height);
                    frame = new DeadSignalOpenGlDynamicTextFrame(kind, scene, bitmap, texture.Id, renderer.ProgramId, renderer.VertexBufferId, renderer.LastQuadCount, renderer.LastVertexCount, renderer.LastFrameBufferUploads, clock.Elapsed.TotalMilliseconds);
                }
            }, out renderError);
            Error = renderError;
            if (!ok) throw new InvalidOperationException("OpenGL dynamic text render failed: " + renderError);
            if (frame == null || frame.Frame == null) throw new InvalidOperationException("OpenGL dynamic text pass did not produce a frame.");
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

        private static DeadSignalOpenGlDynamicTextScene BuildScene(DeadSignalOpenGlDynamicTextSceneKind kind, int width, int height, DeadSignalOpenGlDynamicTextAtlas atlas, List<DeadSignalOpenGlDynamicTextItem> items)
        {
            DeadSignalOpenGlDynamicTextScene scene = new DeadSignalOpenGlDynamicTextScene(width, height);
            RectangleF white = atlas.WhiteSource;
            AddGradient(scene, white, 0, 0, width, height, Color.FromArgb(255, 8, 9, 11), Color.FromArgb(255, 17, 13, 11));
            AddSolid(scene, white, 0, 0, width, 6, Color.FromArgb(255, 218, 174, 72));
            AddSolid(scene, white, 0, height - 6, width, 6, Color.FromArgb(255, 218, 174, 72));

            if (kind == DeadSignalOpenGlDynamicTextSceneKind.ProfileLeaderboard || kind == DeadSignalOpenGlDynamicTextSceneKind.ProfileLeaderboardStable)
            {
                DrawProfileLeaderboard(scene, atlas, items);
            }
            else if (kind == DeadSignalOpenGlDynamicTextSceneKind.MiningTimerStable || kind == DeadSignalOpenGlDynamicTextSceneKind.MiningTimerDirty)
            {
                DrawMiningTimer(scene, atlas, items);
            }
            else if (kind == DeadSignalOpenGlDynamicTextSceneKind.ChatLobby)
            {
                DrawChatLobby(scene, atlas, items);
            }
            else if (kind == DeadSignalOpenGlDynamicTextSceneKind.CardSerials)
            {
                DrawCardSerials(scene, atlas, items);
            }
            else if (kind == DeadSignalOpenGlDynamicTextSceneKind.ServerErrorTextEntry)
            {
                DrawServerErrorTextEntry(scene, atlas, items);
            }
            else if (kind == DeadSignalOpenGlDynamicTextSceneKind.ControllerPrompts)
            {
                DrawControllerPrompts(scene, atlas, items);
            }
            else
            {
                DrawClippedScrollList(scene, atlas, items);
            }

            return scene;
        }

        private static void DrawProfileLeaderboard(DeadSignalOpenGlDynamicTextScene scene, DeadSignalOpenGlDynamicTextAtlas atlas, List<DeadSignalOpenGlDynamicTextItem> items)
        {
            scene.MinQuads = 16;
            AddPanel(scene, atlas.WhiteSource, 48, 42, scene.Width - 96, scene.Height - 84, Color.FromArgb(230, 15, 14, 12), Color.FromArgb(210, 216, 176, 86));
            AddItems(scene, atlas, items);
            scene.HasProfileNames = true;
            scene.HasLeaderboardRows = true;
        }

        private static void DrawMiningTimer(DeadSignalOpenGlDynamicTextScene scene, DeadSignalOpenGlDynamicTextAtlas atlas, List<DeadSignalOpenGlDynamicTextItem> items)
        {
            scene.MinQuads = 20;
            AddPanel(scene, atlas.WhiteSource, 60, 54, scene.Width - 120, 162, Color.FromArgb(222, 14, 18, 19), Color.FromArgb(210, 94, 226, 255));
            AddPanel(scene, atlas.WhiteSource, 60, 254, scene.Width - 120, 220, Color.FromArgb(198, 18, 17, 14), Color.FromArgb(175, 218, 174, 72));
            AddSolid(scene, atlas.WhiteSource, 100, 182, scene.Width - 200, 18, Color.FromArgb(120, 48, 60, 64));
            AddSolid(scene, atlas.WhiteSource, 100, 182, (scene.Width - 200) * 0.54f, 18, Color.FromArgb(245, 94, 226, 255));
            AddItems(scene, atlas, items);
            scene.HasMiningTimer = true;
        }

        private static void DrawChatLobby(DeadSignalOpenGlDynamicTextScene scene, DeadSignalOpenGlDynamicTextAtlas atlas, List<DeadSignalOpenGlDynamicTextItem> items)
        {
            scene.MinQuads = 16;
            AddPanel(scene, atlas.WhiteSource, 42, 42, scene.Width - 84, scene.Height - 84, Color.FromArgb(230, 12, 15, 17), Color.FromArgb(210, 94, 226, 255));
            AddSolid(scene, atlas.WhiteSource, 82, scene.Height - 128, scene.Width - 164, 48, Color.FromArgb(150, 26, 31, 35));
            AddItems(scene, atlas, items);
            scene.HasChatLog = true;
            scene.HasTextEntry = true;
        }

        private static void DrawCardSerials(DeadSignalOpenGlDynamicTextScene scene, DeadSignalOpenGlDynamicTextAtlas atlas, List<DeadSignalOpenGlDynamicTextItem> items)
        {
            scene.MinQuads = 30;
            AddPanel(scene, atlas.WhiteSource, 44, 42, scene.Width - 88, scene.Height - 84, Color.FromArgb(230, 15, 13, 12), Color.FromArgb(210, 216, 176, 86));
            AddPanel(scene, atlas.WhiteSource, 84, 126, 238, 330, Color.FromArgb(230, 42, 25, 35), Color.FromArgb(225, 239, 75, 157));
            AddPanel(scene, atlas.WhiteSource, 360, 126, 238, 330, Color.FromArgb(230, 40, 20, 20), Color.FromArgb(225, 219, 38, 45));
            AddPanel(scene, atlas.WhiteSource, 640, 126, scene.Width - 724, 330, Color.FromArgb(190, 22, 21, 18), Color.FromArgb(150, 216, 176, 86));
            AddItems(scene, atlas, items);
            scene.HasCardSerials = true;
            scene.HasClippedText = true;
        }

        private static void DrawServerErrorTextEntry(DeadSignalOpenGlDynamicTextScene scene, DeadSignalOpenGlDynamicTextAtlas atlas, List<DeadSignalOpenGlDynamicTextItem> items)
        {
            scene.MinQuads = 15;
            AddPanel(scene, atlas.WhiteSource, 160, 78, scene.Width - 320, scene.Height - 156, Color.FromArgb(238, 18, 14, 12), Color.FromArgb(230, 220, 76, 68));
            AddSolid(scene, atlas.WhiteSource, 160, 78, scene.Width - 320, 9, Color.FromArgb(255, 220, 76, 68));
            AddSolid(scene, atlas.WhiteSource, 230, 340, scene.Width - 460, 46, Color.FromArgb(150, 26, 31, 35));
            AddItems(scene, atlas, items);
            scene.HasServerError = true;
            scene.HasTextEntry = true;
        }

        private static void DrawControllerPrompts(DeadSignalOpenGlDynamicTextScene scene, DeadSignalOpenGlDynamicTextAtlas atlas, List<DeadSignalOpenGlDynamicTextItem> items)
        {
            scene.MinQuads = 32;
            AddPanel(scene, atlas.WhiteSource, 58, 54, scene.Width - 116, scene.Height - 108, Color.FromArgb(225, 13, 13, 11), Color.FromArgb(210, 216, 176, 86));
            for (int i = 0; i < 8; i++)
            {
                AddSolid(scene, atlas.WhiteSource, 108 + i * 138, 178, 92, 58, Color.FromArgb(130, 38, 34, 27));
                AddSolid(scene, atlas.WhiteSource, 108 + i * 138, 178, 92, 4, Color.FromArgb(210, 255, 239, 196));
            }
            AddItems(scene, atlas, items);
            scene.HasControllerPrompts = true;
            scene.HasClippedText = true;
        }

        private static void DrawClippedScrollList(DeadSignalOpenGlDynamicTextScene scene, DeadSignalOpenGlDynamicTextAtlas atlas, List<DeadSignalOpenGlDynamicTextItem> items)
        {
            scene.MinQuads = 16;
            AddPanel(scene, atlas.WhiteSource, 70, 48, scene.Width - 140, scene.Height - 96, Color.FromArgb(230, 14, 13, 11), Color.FromArgb(210, 216, 176, 86));
            AddSolid(scene, atlas.WhiteSource, 106, 146, scene.Width - 212, scene.Height - 244, Color.FromArgb(120, 18, 20, 22));
            AddItems(scene, atlas, items);
            scene.HasLeaderboardRows = true;
            scene.HasChatLog = true;
            scene.HasClippedText = true;
        }

        private static void AddItems(DeadSignalOpenGlDynamicTextScene scene, DeadSignalOpenGlDynamicTextAtlas atlas, List<DeadSignalOpenGlDynamicTextItem> items)
        {
            for (int i = 0; i < items.Count; i++)
            {
                AddTextItem(scene, atlas, items[i]);
            }
        }

        private static void AddTextItem(DeadSignalOpenGlDynamicTextScene scene, DeadSignalOpenGlDynamicTextAtlas atlas, DeadSignalOpenGlDynamicTextItem item)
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
            bool wasClipped = Math.Abs(clipped.X - dest.X) > 0.01f ||
                Math.Abs(clipped.Y - dest.Y) > 0.01f ||
                Math.Abs(clipped.Width - dest.Width) > 0.01f ||
                Math.Abs(clipped.Height - dest.Height) > 0.01f;
            if (wasClipped)
            {
                float left = (clipped.Left - dest.Left) / Math.Max(1f, dest.Width);
                float top = (clipped.Top - dest.Top) / Math.Max(1f, dest.Height);
                float right = (dest.Right - clipped.Right) / Math.Max(1f, dest.Width);
                float bottom = (dest.Bottom - clipped.Bottom) / Math.Max(1f, dest.Height);
                drawSource = new RectangleF(
                    src.Left + src.Width * left,
                    src.Top + src.Height * top,
                    src.Width * Math.Max(0.01f, 1f - left - right),
                    src.Height * Math.Max(0.01f, 1f - top - bottom));
                scene.ClippedTextQuads++;
                scene.HasClippedText = true;
            }

            scene.Quads.Add(new DeadSignalOpenGlWallQuad(clipped, drawSource, Color.White));
            scene.TextQuads++;
        }

        private static List<DeadSignalOpenGlDynamicTextItem> BuildItems(DeadSignalOpenGlDynamicTextSceneKind kind, int width, int height)
        {
            List<DeadSignalOpenGlDynamicTextItem> items = new List<DeadSignalOpenGlDynamicTextItem>();
            RectangleF full = new RectangleF(0, 0, width, height);
            if (kind == DeadSignalOpenGlDynamicTextSceneKind.ProfileLeaderboard || kind == DeadSignalOpenGlDynamicTextSceneKind.ProfileLeaderboardStable)
            {
                Add(items, "profile", "title", "PROFILE: PILOT", 92, 78, 0.88f, full, true);
                Add(items, "profile", "active", "Active handle: Pilot", 96, 124, 0.48f, full, true);
                Add(items, "profile", "stats", "Level 6   XP 9.5K   Best Wave 4   Career Kills 120", 96, 158, 0.48f, full, true);
                Add(items, "leaderboard", "score_header", "CUMULATIVE LEADERBOARD", 96, 232, 0.64f, full, true);
                Add(items, "leaderboard", "score_01", "1. Pilot Lv 6 - 4270 pts, wave 4, bunker", 112, 278, 0.46f, full, true);
                Add(items, "leaderboard", "score_02", "2. Joey Lv 15 - 17026 pts, wave 8, bunker", 112, 318, 0.46f, full, true);
                Add(items, "leaderboard", "score_03", "3. FieldMedic Lv 10 - 9200 pts, wave 6, Colditz", 112, 358, 0.46f, full, true);
                Add(items, "leaderboard", "run_history", "Click a handle to view runs, kills, shots, trades, and match logs.", 96, 438, 0.44f, new RectangleF(96, 438, width - 190, 34), true);
            }
            else if (kind == DeadSignalOpenGlDynamicTextSceneKind.MiningTimerStable || kind == DeadSignalOpenGlDynamicTextSceneKind.MiningTimerDirty)
            {
                string timer = kind == DeadSignalOpenGlDynamicTextSceneKind.MiningTimerDirty ? "Next block in 07:41" : "Next block in 07:42";
                Add(items, "timer", "timer_title", "MINING FARM BLOCK TIMER", 96, 82, 0.72f, full, true);
                Add(items, "timer", "timer_value", timer, 100, 126, 0.62f, full, true);
                Add(items, "timer", "timer_rule", "Block reward + queued game-store fees distribute by miner power.", 100, 278, 0.46f, full, true);
                Add(items, "timer", "timer_supply", "Supply cap: 21,000,000 GOLD   Ledger status: balanced", 100, 318, 0.46f, full, true);
                Add(items, "timer", "timer_power", "Your farm: 128 power   Network: 1024 power   Estimated share: 12.5%", 100, 358, 0.46f, full, true);
            }
            else if (kind == DeadSignalOpenGlDynamicTextSceneKind.ChatLobby)
            {
                Add(items, "chat", "chat_title", "LOBBY CHAT", 82, 76, 0.78f, full, true);
                Add(items, "chat", "chat_notice", "Visible notice: lobby, match, direct, trade, and moderation messages are logged.", 86, 122, 0.42f, new RectangleF(86, 122, width - 170, 32), true);
                Add(items, "chat", "chat_01", "Pilot: start bunker after this?", 104, 184, 0.44f, full, true);
                Add(items, "chat", "chat_02", "Joey: selecting Colditz loadout first", 104, 226, 0.44f, full, true);
                Add(items, "chat", "chat_03", "System: host controls map selection", 104, 268, 0.44f, full, true);
                Add(items, "chat", "chat_04", "TradeBot: Pink Pistol #3/5 listing updated", 104, 310, 0.44f, full, true);
                Add(items, "input", "chat_entry", "Enter message... |", 104, height - 116, 0.46f, new RectangleF(104, height - 116, width - 210, 34), true);
            }
            else if (kind == DeadSignalOpenGlDynamicTextSceneKind.CardSerials)
            {
                RectangleF serialClip = new RectangleF(658, 176, width - 744, 112);
                Add(items, "cards", "card_title", "TRADING CARD SHOP", 84, 78, 0.78f, full, true);
                Add(items, "cards", "card_pink", "Pink Pistol", 112, 292, 0.54f, full, true);
                Add(items, "cards", "card_pink_serial", "Owned serials: 1/5, 3/5", 112, 330, 0.42f, new RectangleF(112, 330, 184, 28), true);
                Add(items, "cards", "card_red", "Red Pistol", 388, 292, 0.54f, full, true);
                Add(items, "cards", "card_red_serial", "Owned serials: 60/1000, 75/1000, 81/1000, 155/1000, 480/1000", 388, 330, 0.42f, new RectangleF(388, 330, 176, 28), true);
                Add(items, "cards", "card_stack", "Stack browser: Red Pistol serials 60/1000, 75/1000, 81/1000, 155/1000, 480/1000, 812/1000", 658, 176, 0.42f, serialClip, true);
                Add(items, "cards", "card_conflict", "Cannot equip Pink and Red pistol at same time: both modify bunker pistol.", 658, 332, 0.42f, new RectangleF(658, 332, width - 744, 32), true);
            }
            else if (kind == DeadSignalOpenGlDynamicTextSceneKind.ServerErrorTextEntry)
            {
                Add(items, "server", "server_title", "SERVER UNAVAILABLE", 230, 126, 0.88f, full, true);
                Add(items, "server", "server_reason", "Client blocked: version mismatch or server cannot be reached.", 236, 188, 0.48f, full, true);
                Add(items, "server", "server_help", "Native online play requires the Native server. Local offline play may continue unranked.", 236, 232, 0.44f, new RectangleF(236, 232, width - 472, 32), true);
                Add(items, "input", "server_ip_entry", "Enter public IP or LAN address: 192.168.1.154:3000 |", 244, 350, 0.44f, new RectangleF(244, 350, width - 520, 30), true);
                Add(items, "server", "server_buttons", "A retry   B quit   X edit IP   Mouse click supported", 236, 438, 0.46f, full, true);
            }
            else if (kind == DeadSignalOpenGlDynamicTextSceneKind.ControllerPrompts)
            {
                Add(items, "prompts", "prompt_title", "CONTROL PROMPTS", 98, 88, 0.76f, full, true);
                Add(items, "prompts", "prompt_a", "A Select", 122, 194, 0.44f, new RectangleF(122, 194, 84, 28), true);
                Add(items, "prompts", "prompt_b", "B Back", 260, 194, 0.44f, new RectangleF(260, 194, 84, 28), true);
                Add(items, "prompts", "prompt_x", "X Reload", 398, 194, 0.44f, new RectangleF(398, 194, 84, 28), true);
                Add(items, "prompts", "prompt_yb", "Y+B Heal", 536, 194, 0.44f, new RectangleF(536, 194, 84, 28), true);
                Add(items, "prompts", "prompt_tab", "Tab Map", 674, 194, 0.44f, new RectangleF(674, 194, 84, 28), true);
                Add(items, "prompts", "prompt_hold", "Hold Select Scoreboard", 812, 194, 0.44f, new RectangleF(812, 194, 84, 28), true);
                Add(items, "prompts", "prompt_text", "Prompt row swaps controller and keyboard icons without changing action meaning.", 98, 314, 0.46f, new RectangleF(98, 314, width - 196, 34), true);
            }
            else
            {
                RectangleF listClip = new RectangleF(106, 146, width - 212, height - 244);
                Add(items, "scroll", "scroll_title", "MATCH HISTORY SCROLL VIEW", 98, 84, 0.76f, full, true);
                Add(items, "scroll", "scroll_01", "Run 1942 - bunker - wave 7 - 92 shots - 41 hits - 12 headshots - ledger accepted", 122, 164, 0.42f, listClip, true);
                Add(items, "scroll", "scroll_02", "Run 1943 - Colditz - wave 5 - healed 46 HP - Chapel Key - report opened", 122, 206, 0.42f, listClip, true);
                Add(items, "scroll", "scroll_03", "Run 1944 - deathmatch - first place - 18 kills - 4 deaths - class Thompson/Webley", 122, 248, 0.42f, listClip, true);
                Add(items, "scroll", "scroll_04", "A very long replay row that must be clipped cleanly before it can cover neighboring buttons, panels, or the footer controls below the scroll region.", 122, 290, 0.42f, listClip, true);
                Add(items, "scroll", "scroll_05", "Chat archive row: Joey said ready; direct messages and trade messages remain visible in history.", 122, 332, 0.42f, listClip, true);
                Add(items, "scroll", "scroll_footer", "Footer remains readable because list rows are clipped to the scroll rectangle.", 110, height - 134, 0.44f, full, true);
            }
            return items;
        }

        private static void Add(List<DeadSignalOpenGlDynamicTextItem> items, string bucket, string id, string text, float x, float y, float scale, RectangleF clip, bool required)
        {
            items.Add(new DeadSignalOpenGlDynamicTextItem(id, bucket, text, new RectangleF(x, y, 1, 1), clip, scale, required));
        }

        private static void AddPanel(DeadSignalOpenGlDynamicTextScene scene, RectangleF white, float x, float y, float w, float h, Color fill, Color border)
        {
            AddSolid(scene, white, x, y, w, h, fill);
            AddSolid(scene, white, x, y, w, 2, border);
            AddSolid(scene, white, x, y + h - 2, w, 2, border);
            AddSolid(scene, white, x, y, 2, h, border);
            AddSolid(scene, white, x + w - 2, y, 2, h, border);
        }

        private static void AddSolid(DeadSignalOpenGlDynamicTextScene scene, RectangleF white, float x, float y, float w, float h, Color color)
        {
            AddGradient(scene, white, x, y, w, h, color, color);
        }

        private static void AddGradient(DeadSignalOpenGlDynamicTextScene scene, RectangleF white, float x, float y, float w, float h, Color top, Color bottom)
        {
            if (w <= 0f || h <= 0f) return;
            scene.Quads.Add(new DeadSignalOpenGlWallQuad(new RectangleF(x, y, w, h), white, top, top, bottom, bottom));
        }
    }

    internal static class DeadSignalOpenGlDynamicTextAtlasCache
    {
        private const int AtlasSize = 2048;
        private static readonly object Sync = new object();
        private static readonly Dictionary<string, DeadSignalOpenGlDynamicTextAtlas> Atlases = new Dictionary<string, DeadSignalOpenGlDynamicTextAtlas>(StringComparer.Ordinal);
        private static readonly Dictionary<string, string> LastBucketSignatures = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        private static int hits;
        private static int misses;

        public static int CacheHits { get { lock (Sync) return hits; } }
        public static int CacheMisses { get { lock (Sync) return misses; } }

        public static DeadSignalOpenGlDynamicTextAtlas GetAtlas(List<DeadSignalOpenGlDynamicTextItem> items, out bool cacheHit, out int dirtyUploads, out string dirtyBuckets)
        {
            if (items == null) items = new List<DeadSignalOpenGlDynamicTextItem>();
            string signature = BuildSignature(items);
            lock (Sync)
            {
                Dictionary<string, string> bucketSignatures = BuildBucketSignatures(items);
                List<string> dirty = new List<string>();
                foreach (KeyValuePair<string, string> pair in bucketSignatures)
                {
                    string oldValue;
                    if (!LastBucketSignatures.TryGetValue(pair.Key, out oldValue) || !string.Equals(oldValue, pair.Value, StringComparison.Ordinal))
                    {
                        dirty.Add(pair.Key);
                        LastBucketSignatures[pair.Key] = pair.Value;
                    }
                }
                dirty.Sort(StringComparer.OrdinalIgnoreCase);
                dirtyUploads = dirty.Count;
                dirtyBuckets = string.Join(",", dirty.ToArray());

                DeadSignalOpenGlDynamicTextAtlas atlas;
                if (Atlases.TryGetValue(signature, out atlas))
                {
                    hits++;
                    cacheHit = true;
                    return atlas;
                }
                misses++;
                cacheHit = false;
                atlas = BuildAtlas(items, signature);
                Atlases[signature] = atlas;
                return atlas;
            }
        }

        private static Dictionary<string, string> BuildBucketSignatures(List<DeadSignalOpenGlDynamicTextItem> items)
        {
            Dictionary<string, StringBuilder> buckets = new Dictionary<string, StringBuilder>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < items.Count; i++)
            {
                DeadSignalOpenGlDynamicTextItem item = items[i];
                StringBuilder builder;
                if (!buckets.TryGetValue(item.Bucket, out builder))
                {
                    builder = new StringBuilder();
                    buckets[item.Bucket] = builder;
                }
                builder.Append(item.Id).Append('=').Append(item.Text).Append('|');
            }

            Dictionary<string, string> signatures = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (KeyValuePair<string, StringBuilder> pair in buckets)
            {
                signatures[pair.Key] = pair.Value.ToString();
            }
            return signatures;
        }

        private static string BuildSignature(List<DeadSignalOpenGlDynamicTextItem> items)
        {
            StringBuilder builder = new StringBuilder();
            for (int i = 0; i < items.Count; i++)
            {
                DeadSignalOpenGlDynamicTextItem item = items[i];
                builder.Append(item.Bucket).Append(':').Append(item.Id).Append('=').Append(item.Text).Append(';');
            }
            return builder.ToString();
        }

        private static DeadSignalOpenGlDynamicTextAtlas BuildAtlas(List<DeadSignalOpenGlDynamicTextItem> items, string signature)
        {
            Dictionary<string, RectangleF> rects = new Dictionary<string, RectangleF>(StringComparer.OrdinalIgnoreCase);
            Bitmap atlas = new Bitmap(AtlasSize, AtlasSize, PixelFormat.Format32bppPArgb);
            using (Graphics g = Graphics.FromImage(atlas))
            using (Font font = new Font(FontFamily.GenericSansSerif, 28f, FontStyle.Bold, GraphicsUnit.Pixel))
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
                for (int i = 0; i < items.Count; i++)
                {
                    DeadSignalOpenGlDynamicTextItem item = items[i];
                    if (rects.ContainsKey(item.Id)) continue;
                    SizeF size = g.MeasureString(item.Text, font, 1180);
                    int w = Math.Max(14, Math.Min(1300, (int)Math.Ceiling(size.Width) + 10));
                    int h = Math.Max(20, (int)Math.Ceiling(size.Height) + 8);
                    if (x + w > AtlasSize - 8)
                    {
                        x = 8;
                        y += rowH + 6;
                        rowH = 0;
                    }
                    if (y + h > AtlasSize - 8) break;
                    rects[item.Id] = new RectangleF(x + 0.5f, y + 0.5f, Math.Max(1, w - 1), Math.Max(1, h - 1));
                    g.DrawString(item.Text, font, brush, new RectangleF(x + 2, y + 2, w - 4, h - 4));
                    x += w + 6;
                    if (h > rowH) rowH = h;
                }
            }
            return new DeadSignalOpenGlDynamicTextAtlas(atlas, rects, new RectangleF(1f, 1f, 2f, 2f), signature);
        }
    }

    internal static class DeadSignalOpenGlProductionTextProbe
    {
        public static void Run(string buildName)
        {
            string cleanBuild = string.IsNullOrWhiteSpace(buildName) ? "Client" : buildName.Trim();
            string root = AppDomain.CurrentDomain.BaseDirectory;
            string stamp = DateTime.UtcNow.ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture);
            string outputDir = Path.Combine(root, "diagnostics", "ogl_prod_text", "text_" + SafeName(cleanBuild) + "_" + stamp);
            Directory.CreateDirectory(outputDir);

            List<DeadSignalOpenGlDynamicTextValidation> validations = new List<DeadSignalOpenGlDynamicTextValidation>();
            DeadSignalOpenGlStatus finalStatus = new DeadSignalOpenGlStatus();
            Exception failure = null;

            using (Form form = BuildForm(cleanBuild + " Production OpenGL Dynamic Text", 1280, 720))
            using (DeadSignalOpenGlDynamicTextProbeControl control = new DeadSignalOpenGlDynamicTextProbeControl())
            {
                control.Dock = DockStyle.Fill;
                control.VSync = true;
                form.Controls.Add(control);
                form.Shown += delegate
                {
                    try
                    {
                        DeadSignalOpenGlDynamicTextFrame warmup = control.CaptureFrame(DeadSignalOpenGlDynamicTextSceneKind.ProfileLeaderboard);
                        if (warmup != null && warmup.Frame != null) warmup.Frame.Dispose();

                        validations.Add(Capture(outputDir, control, DeadSignalOpenGlDynamicTextSceneKind.ProfileLeaderboard, "01_profile_leaderboard"));
                        validations.Add(Capture(outputDir, control, DeadSignalOpenGlDynamicTextSceneKind.ProfileLeaderboardStable, "02_profile_leaderboard_stable_cache"));
                        validations.Add(Capture(outputDir, control, DeadSignalOpenGlDynamicTextSceneKind.MiningTimerStable, "03_mining_timer_stable"));
                        validations.Add(Capture(outputDir, control, DeadSignalOpenGlDynamicTextSceneKind.MiningTimerDirty, "04_mining_timer_dirty_update"));
                        validations.Add(Capture(outputDir, control, DeadSignalOpenGlDynamicTextSceneKind.ChatLobby, "05_lobby_chat_text_entry"));
                        validations.Add(Capture(outputDir, control, DeadSignalOpenGlDynamicTextSceneKind.CardSerials, "06_card_serial_stack_clipping"));
                        validations.Add(Capture(outputDir, control, DeadSignalOpenGlDynamicTextSceneKind.ServerErrorTextEntry, "07_server_error_ip_text_entry"));
                        validations.Add(Capture(outputDir, control, DeadSignalOpenGlDynamicTextSceneKind.ControllerPrompts, "08_controller_keyboard_prompts"));
                        validations.Add(Capture(outputDir, control, DeadSignalOpenGlDynamicTextSceneKind.ClippedScrollList, "09_match_history_scroll_clipping"));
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

            DeadSignalOpenGlProductionTextCoverage coverage = BuildCoverage(validations);
            string reportPath = Path.Combine(outputDir, "production_dynamic_text_report.md");
            bool passed = failure == null && finalStatus.FunctionLoaderReady && coverage.Passed;
            WriteReport(reportPath, cleanBuild, validations, coverage, finalStatus, passed, failure);

            if (!passed)
            {
                if (failure != null) throw new InvalidOperationException("Production OpenGL dynamic text probe failed. Report: " + reportPath, failure);
                throw new InvalidOperationException("Production OpenGL dynamic text validation failed. Report: " + reportPath);
            }

            Console.WriteLine("Production OpenGL dynamic text probe passed.");
            Console.WriteLine("Report: " + reportPath);
            Console.WriteLine("Captures: " + validations.Count.ToString(CultureInfo.InvariantCulture));
        }

        private static DeadSignalOpenGlDynamicTextValidation Capture(string outputDir, DeadSignalOpenGlDynamicTextProbeControl control, DeadSignalOpenGlDynamicTextSceneKind kind, string label)
        {
            DeadSignalOpenGlDynamicTextFrame frame = control.CaptureFrame(kind);
            string capturePath = Path.Combine(outputDir, label + "_gl.png");
            frame.Frame.Save(capturePath, ImageFormat.Png);
            DeadSignalOpenGlDynamicTextValidation validation = BuildValidation(frame, capturePath, label);
            frame.Frame.Dispose();
            return validation;
        }

        private static DeadSignalOpenGlDynamicTextValidation BuildValidation(DeadSignalOpenGlDynamicTextFrame frame, string path, string label)
        {
            DeadSignalOpenGlDynamicTextValidation v = new DeadSignalOpenGlDynamicTextValidation();
            v.Label = label ?? "";
            v.Scene = frame.Kind.ToString();
            v.CapturePath = path ?? "";
            v.Width = frame.Frame.Width;
            v.Height = frame.Frame.Height;
            v.VisiblePixels = CountVisibleUiPixels(frame.Frame);
            v.TextQuads = frame.Scene.TextQuads;
            v.ClippedTextQuads = frame.Scene.ClippedTextQuads;
            v.RejectedClipQuads = frame.Scene.RejectedClipQuads;
            v.QuadCount = frame.QuadCount;
            v.VertexCount = frame.VertexCount;
            v.BufferUploads = frame.BufferUploads;
            v.DirtyUploads = frame.Scene.DirtyUploads;
            v.DirtyBuckets = frame.Scene.DirtyBuckets;
            v.GpuMs = frame.GpuMs;
            v.CacheHit = frame.Scene.CacheHit;
            v.RequiredTextOk = frame.Scene.RequiredTextOk;
            v.HasProfileNames = frame.Scene.HasProfileNames;
            v.HasLeaderboardRows = frame.Scene.HasLeaderboardRows;
            v.HasChatLog = frame.Scene.HasChatLog;
            v.HasCardSerials = frame.Scene.HasCardSerials;
            v.HasMiningTimer = frame.Scene.HasMiningTimer;
            v.HasServerError = frame.Scene.HasServerError;
            v.HasTextEntry = frame.Scene.HasTextEntry;
            v.HasControllerPrompts = frame.Scene.HasControllerPrompts;
            v.HasClippedText = frame.Scene.HasClippedText;
            v.Passed = v.RequiredTextOk &&
                v.VisiblePixels >= 5000 &&
                v.TextQuads >= 4 &&
                v.QuadCount >= frame.Scene.MinQuads &&
                v.VertexCount == v.QuadCount * 6 &&
                v.BufferUploads == 1 &&
                v.RejectedClipQuads == 0;
            return v;
        }

        private static DeadSignalOpenGlProductionTextCoverage BuildCoverage(List<DeadSignalOpenGlDynamicTextValidation> validations)
        {
            DeadSignalOpenGlProductionTextCoverage coverage = new DeadSignalOpenGlProductionTextCoverage();
            coverage.Captures = validations == null ? 0 : validations.Count;
            if (validations == null) return coverage;
            for (int i = 0; i < validations.Count; i++)
            {
                DeadSignalOpenGlDynamicTextValidation v = validations[i];
                if (v == null) continue;
                if (v.Passed) coverage.PassedCaptures++;
                if (v.CacheHit) coverage.CacheHitCaptures++;
                if (v.CacheHit && v.DirtyUploads == 0) coverage.StableNoDirtyCaptures++;
                if (string.Equals(v.DirtyBuckets, "timer", StringComparison.OrdinalIgnoreCase)) coverage.TimerOnlyDirtyCaptures++;
                coverage.TotalVisiblePixels += v.VisiblePixels;
                coverage.TotalTextQuads += v.TextQuads;
                coverage.TotalClippedTextQuads += v.ClippedTextQuads;
                coverage.TotalRejectedClipQuads += v.RejectedClipQuads;
                coverage.TotalQuads += v.QuadCount;
                coverage.TotalVertices += v.VertexCount;
                coverage.TotalBufferUploads += v.BufferUploads;
                coverage.TotalDirtyUploads += v.DirtyUploads;
                if (v.GpuMs > coverage.MaxGpuMs) coverage.MaxGpuMs = v.GpuMs;
                coverage.HasProfileNames = coverage.HasProfileNames || v.HasProfileNames;
                coverage.HasLeaderboardRows = coverage.HasLeaderboardRows || v.HasLeaderboardRows;
                coverage.HasChatLog = coverage.HasChatLog || v.HasChatLog;
                coverage.HasCardSerials = coverage.HasCardSerials || v.HasCardSerials;
                coverage.HasMiningTimer = coverage.HasMiningTimer || v.HasMiningTimer;
                coverage.HasServerError = coverage.HasServerError || v.HasServerError;
                coverage.HasTextEntry = coverage.HasTextEntry || v.HasTextEntry;
                coverage.HasControllerPrompts = coverage.HasControllerPrompts || v.HasControllerPrompts;
                coverage.HasClippedText = coverage.HasClippedText || v.HasClippedText;
            }
            return coverage;
        }

        private static void WriteReport(string reportPath, string buildName, List<DeadSignalOpenGlDynamicTextValidation> validations, DeadSignalOpenGlProductionTextCoverage coverage, DeadSignalOpenGlStatus status, bool passed, Exception failure)
        {
            using (StreamWriter writer = new StreamWriter(reportPath, false))
            {
                writer.WriteLine("# Production OpenGL Dynamic Text Probe");
                writer.WriteLine();
                writer.WriteLine("- Build: `" + buildName + "`");
                writer.WriteLine("- Version: `0.211`");
                writer.WriteLine("- Result: `" + (passed ? "PASS" : "FAIL") + "`");
                writer.WriteLine("- Function loader ready: `" + status.FunctionLoaderReady + "`");
                writer.WriteLine("- Renderer: `" + status.Renderer + "`");
                writer.WriteLine("- Version string: `" + status.Version + "`");
                writer.WriteLine("- Captures: `" + coverage.Captures.ToString(CultureInfo.InvariantCulture) + "`");
                writer.WriteLine("- Passed captures: `" + coverage.PassedCaptures.ToString(CultureInfo.InvariantCulture) + "`");
                writer.WriteLine("- Cache-hit captures: `" + coverage.CacheHitCaptures.ToString(CultureInfo.InvariantCulture) + "`");
                writer.WriteLine("- Stable no-dirty captures: `" + coverage.StableNoDirtyCaptures.ToString(CultureInfo.InvariantCulture) + "`");
                writer.WriteLine("- Timer-only dirty captures: `" + coverage.TimerOnlyDirtyCaptures.ToString(CultureInfo.InvariantCulture) + "`");
                writer.WriteLine("- Total visible pixels: `" + coverage.TotalVisiblePixels.ToString(CultureInfo.InvariantCulture) + "`");
                writer.WriteLine("- Total text quads: `" + coverage.TotalTextQuads.ToString(CultureInfo.InvariantCulture) + "`");
                writer.WriteLine("- Total clipped text quads: `" + coverage.TotalClippedTextQuads.ToString(CultureInfo.InvariantCulture) + "`");
                writer.WriteLine("- Total rejected clip quads: `" + coverage.TotalRejectedClipQuads.ToString(CultureInfo.InvariantCulture) + "`");
                writer.WriteLine("- Total quads/vertices/uploads: `" + coverage.TotalQuads.ToString(CultureInfo.InvariantCulture) + " / " + coverage.TotalVertices.ToString(CultureInfo.InvariantCulture) + " / " + coverage.TotalBufferUploads.ToString(CultureInfo.InvariantCulture) + "`");
                writer.WriteLine("- Total dirty uploads: `" + coverage.TotalDirtyUploads.ToString(CultureInfo.InvariantCulture) + "`");
                writer.WriteLine("- Max GPU ms: `" + coverage.MaxGpuMs.ToString("0.###", CultureInfo.InvariantCulture) + "`");
                writer.WriteLine("- Required coverage: `profiles, leaderboards, chat, card serials, mining timer, server errors, text entry, controller prompts, clipping, cache stability, dirty buckets`");
                if (failure != null) writer.WriteLine("- Failure: `" + failure.GetType().Name + ": " + failure.Message.Replace("`", "'") + "`");
                writer.WriteLine();
                writer.WriteLine("| Capture | Scene | Pass | Cache | Dirty Buckets | Dirty Uploads | Text | Clipped | Pixels | Quads | GPU ms |");
                writer.WriteLine("|---|---|---:|---:|---|---:|---:|---:|---:|---:|---:|");
                if (validations != null)
                {
                    for (int i = 0; i < validations.Count; i++)
                    {
                        DeadSignalOpenGlDynamicTextValidation v = validations[i];
                        writer.WriteLine("| `" + v.Label + "` | `" + v.Scene + "` | `" + v.Passed + "` | `" + v.CacheHit + "` | `" + v.DirtyBuckets + "` | `" + v.DirtyUploads.ToString(CultureInfo.InvariantCulture) + "` | `" + v.TextQuads.ToString(CultureInfo.InvariantCulture) + "` | `" + v.ClippedTextQuads.ToString(CultureInfo.InvariantCulture) + "` | `" + v.VisiblePixels.ToString(CultureInfo.InvariantCulture) + "` | `" + v.QuadCount.ToString(CultureInfo.InvariantCulture) + "` | `" + v.GpuMs.ToString("0.###", CultureInfo.InvariantCulture) + "` |");
                    }
                }
            }
        }

        private static int CountVisibleUiPixels(Bitmap bitmap)
        {
            int count = 0;
            for (int y = 0; y < bitmap.Height; y += 2)
            {
                for (int x = 0; x < bitmap.Width; x += 2)
                {
                    Color c = bitmap.GetPixel(x, y);
                    if (c.R > 80 || c.G > 80 || c.B > 80) count += 4;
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
