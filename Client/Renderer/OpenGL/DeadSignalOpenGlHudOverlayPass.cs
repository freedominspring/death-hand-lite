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
    internal enum DeadSignalOpenGlHudOverlaySceneKind
    {
        GameplayFeedback,
        ColditzHealWave,
        MapScoreboard,
        PauseProfileMenu,
        SplitScreenOwnership
    }

    internal sealed class DeadSignalOpenGlHudOverlayScene
    {
        public readonly int Width;
        public readonly int Height;
        public readonly List<DeadSignalOpenGlWallQuad> Quads = new List<DeadSignalOpenGlWallQuad>();
        public bool RequiredTextOk = true;
        public int TextQuads;
        public int MinQuads = 32;
        public bool HasCrosshair;
        public bool HasHitMarker;
        public bool HasKillMarker;
        public bool HasDamageIndicator;
        public bool HasLowHealthPrompt;
        public bool HasHealPrompt;
        public bool HasReloadPrompt;
        public bool HasXpBar;
        public bool HasMiniMap;
        public bool HasFullMap;
        public bool HasScoreboard;
        public bool HasWaveBanner;
        public bool HasDeathmatchTimer;
        public bool HasPauseProfileMenu;
        public bool HasSplitHudOwnership;

        public DeadSignalOpenGlHudOverlayScene(int width, int height)
        {
            Width = Math.Max(1, width);
            Height = Math.Max(1, height);
        }
    }

    internal sealed class DeadSignalOpenGlHudOverlayProbeControl : Control
    {
        private const int AtlasSize = 2048;
        private DeadSignalOpenGlContext context;
        private DeadSignalOpenGlWallBatchRenderer renderer;

        public bool VSync = true;
        public string Error = "";

        public DeadSignalOpenGlStatus Status
        {
            get { return context != null ? context.Status : new DeadSignalOpenGlStatus(); }
        }

        public DeadSignalOpenGlHudOverlayProbeControl()
        {
            SetStyle(ControlStyles.Opaque | ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint, true);
            BackColor = Color.Black;
            TabStop = false;
        }

        public DeadSignalOpenGlHudOverlayFrame CaptureFrame(DeadSignalOpenGlHudOverlaySceneKind kind)
        {
            if (!IsHandleCreated) CreateControl();
            if (context == null) context = new DeadSignalOpenGlContext(this);
            DeadSignalOpenGlHudOverlayFrame frame = null;
            string renderError;
            bool ok = context.Render(Color.FromArgb(8, 9, 11), VSync, delegate(DeadSignalOpenGlFunctionLoader loader, int width, int height)
            {
                if (renderer == null) renderer = new DeadSignalOpenGlWallBatchRenderer(loader);
                Dictionary<string, RectangleF> textRects;
                RectangleF whiteSource;
                using (Bitmap atlas = BuildTextAtlas(kind, out textRects, out whiteSource))
                using (DeadSignalOpenGlTexture texture = new DeadSignalOpenGlTexture(loader, atlas, "hud-overlay-atlas:" + kind.ToString()))
                {
                    DeadSignalOpenGlHudOverlayScene scene = BuildScene(kind, width, height, textRects, whiteSource);
                    Stopwatch clock = Stopwatch.StartNew();
                    renderer.RenderBatch(texture, scene.Quads, width, height);
                    clock.Stop();
                    Bitmap bitmap = renderer.ReadFrame(width, height);
                    frame = new DeadSignalOpenGlHudOverlayFrame(kind, scene, bitmap, texture.Id, renderer.ProgramId, renderer.VertexBufferId, renderer.LastQuadCount, renderer.LastVertexCount, renderer.LastFrameBufferUploads, clock.Elapsed.TotalMilliseconds);
                }
            }, out renderError);
            Error = renderError;
            if (!ok) throw new InvalidOperationException("OpenGL HUD overlay render failed: " + renderError);
            if (frame == null || frame.Frame == null) throw new InvalidOperationException("OpenGL HUD overlay pass did not produce a frame.");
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

        private static DeadSignalOpenGlHudOverlayScene BuildScene(DeadSignalOpenGlHudOverlaySceneKind kind, int width, int height, Dictionary<string, RectangleF> textRects, RectangleF whiteSource)
        {
            DeadSignalOpenGlHudOverlayScene scene = new DeadSignalOpenGlHudOverlayScene(width, height);
            DrawBackdrop(scene, whiteSource);
            if (kind == DeadSignalOpenGlHudOverlaySceneKind.GameplayFeedback) DrawGameplayFeedback(scene, textRects, whiteSource);
            else if (kind == DeadSignalOpenGlHudOverlaySceneKind.ColditzHealWave) DrawColditzHealWave(scene, textRects, whiteSource);
            else if (kind == DeadSignalOpenGlHudOverlaySceneKind.MapScoreboard) DrawMapScoreboard(scene, textRects, whiteSource);
            else if (kind == DeadSignalOpenGlHudOverlaySceneKind.PauseProfileMenu) DrawPauseProfileMenu(scene, textRects, whiteSource);
            else DrawSplitScreenOwnership(scene, textRects, whiteSource);
            return scene;
        }

        private static void DrawBackdrop(DeadSignalOpenGlHudOverlayScene scene, RectangleF white)
        {
            AddGradient(scene, white, 0, 0, scene.Width, scene.Height, Color.FromArgb(255, 9, 10, 12), Color.FromArgb(255, 22, 19, 17));
            AddSolid(scene, white, 0, 0, scene.Width, 7, Color.FromArgb(255, 211, 170, 73));
            AddSolid(scene, white, 0, scene.Height - 7, scene.Width, 7, Color.FromArgb(255, 211, 170, 73));
            for (int x = 0; x < scene.Width; x += 80) AddSolid(scene, white, x, 0, 1, scene.Height, Color.FromArgb(42, 120, 118, 105));
            for (int y = 0; y < scene.Height; y += 80) AddSolid(scene, white, 0, y, scene.Width, 1, Color.FromArgb(36, 120, 118, 105));
        }

        private static void DrawGameplayFeedback(DeadSignalOpenGlHudOverlayScene scene, Dictionary<string, RectangleF> text, RectangleF white)
        {
            scene.MinQuads = 62;
            DrawXpBar(scene, text, white, "LVL 18", "67% XP", scene.Width / 2 - 310, 20, 620, 26, 0.67f);
            DrawMiniMap(scene, text, white, 28, 42, 144, 144, false);
            DrawCrosshair(scene, white, scene.Width / 2, scene.Height / 2);
            DrawHitMarker(scene, white, scene.Width / 2, scene.Height / 2, true);
            DrawDamageEdges(scene, white);
            AddText(scene, text, "KILL +100", scene.Width / 2 + 42, scene.Height / 2 - 74, 0.62f);
            AddText(scene, text, "HEADSHOT CHAIN", scene.Width / 2 + 42, scene.Height / 2 - 46, 0.55f);
            scene.HasKillMarker = true;
            DrawLowHealthPrompt(scene, text, white, scene.Width / 2 - 238, scene.Height - 198);
            DrawReloadPrompt(scene, text, white, scene.Width / 2 + 38, scene.Height - 198);
            DrawWaveBanner(scene, text, white, "WAVE 7 CLEARED", "Next wave in 00:18", scene.Width / 2 - 210, 92);
            DrawBottomHud(scene, text, white, "Score", "4270", "Health", "19", "Armor", "40", "Ammo", "0 / 120", "Points", "1350", "Weapon", "AK-47 +3");
        }

        private static void DrawColditzHealWave(DeadSignalOpenGlHudOverlayScene scene, Dictionary<string, RectangleF> text, RectangleF white)
        {
            scene.MinQuads = 58;
            DrawXpBar(scene, text, white, "LVL 18", "68% XP", scene.Width / 2 - 310, 20, 620, 26, 0.68f);
            DrawMiniMap(scene, text, white, 28, 42, 144, 144, false);
            DrawCrosshair(scene, white, scene.Width / 2, scene.Height / 2);
            DrawDamageEdges(scene, white);
            DrawLowHealthPrompt(scene, text, white, scene.Width / 2 - 276, scene.Height - 214);
            DrawHealPrompt(scene, text, white, scene.Width / 2 + 8, scene.Height - 214);
            DrawWaveBanner(scene, text, white, "WAVE 12", "Hold the terrace", scene.Width / 2 - 190, 96);
            DrawBottomHud(scene, text, white, "Score", "5100", "Health", "20", "Armor", "0", "Ammo", "5 / 35", "Points", "920", "Amulet", "16 / 20");
            AddPanel(scene, white, scene.Width - 312, 74, 260, 74, Color.FromArgb(218, 14, 18, 22), Color.FromArgb(220, 100, 222, 255));
            AddText(scene, text, "AMULET READY", scene.Width - 288, 90, 0.62f);
            AddSolid(scene, white, scene.Width - 288, 122, 204, 12, Color.FromArgb(120, 51, 77, 88));
            AddSolid(scene, white, scene.Width - 288, 122, 166, 12, Color.FromArgb(220, 90, 222, 255));
        }

        private static void DrawMapScoreboard(DeadSignalOpenGlHudOverlayScene scene, Dictionary<string, RectangleF> text, RectangleF white)
        {
            scene.MinQuads = 72;
            AddText(scene, text, "FULL MAP / PLAYER LIST", 42, 32, 0.86f);
            AddPanel(scene, white, 42, 78, scene.Width / 2 - 70, scene.Height - 132, Color.FromArgb(226, 14, 15, 14), Color.FromArgb(190, 218, 177, 82));
            DrawMiniMap(scene, text, white, 78, 118, scene.Width / 2 - 142, scene.Height - 210, true);
            AddPanel(scene, white, scene.Width / 2 + 24, 78, scene.Width / 2 - 70, scene.Height - 132, Color.FromArgb(226, 14, 15, 14), Color.FromArgb(190, 218, 177, 82));
            AddText(scene, text, "Deathmatch  09:34", scene.Width / 2 + 50, 106, 0.78f);
            AddText(scene, text, "TAB tap: map   TAB hold: player list", scene.Width / 2 + 50, 138, 0.54f);
            string[] rows = { "1  PILOT        12 K   4 D", "2  Joey         10 K   6 D", "3  Winters       8 K   7 D", "4  Adler         6 K   8 D", "5  Finch         3 K  11 D" };
            for (int i = 0; i < rows.Length; i++)
            {
                AddPanel(scene, white, scene.Width / 2 + 50, 188 + i * 56, scene.Width / 2 - 122, 42, i == 0 ? Color.FromArgb(220, 79, 45, 38) : Color.FromArgb(168, 35, 33, 30), Color.FromArgb(120, 184, 154, 86));
                AddText(scene, text, rows[i], scene.Width / 2 + 68, 198 + i * 56, 0.62f);
            }
            scene.HasFullMap = true;
            scene.HasScoreboard = true;
            scene.HasDeathmatchTimer = true;
        }

        private static void DrawPauseProfileMenu(DeadSignalOpenGlHudOverlayScene scene, Dictionary<string, RectangleF> text, RectangleF white)
        {
            scene.MinQuads = 80;
            int w = Math.Min(880, scene.Width - 150);
            int x = (scene.Width - w) / 2;
            int y = 58;
            AddPanel(scene, white, x, y, w, scene.Height - 116, Color.FromArgb(238, 15, 13, 11), Color.FromArgb(220, 189, 145, 65));
            AddText(scene, text, "PILOT", x + w / 2 - 80, y + 28, 1.28f);
            AddText(scene, text, "Paused - profile, settings, maps, and controls", x + w / 2 - 214, y + 78, 0.58f);
            string[] stats = { "Level 18", "XP 42.3K", "Best Wave 8", "Career Kills 612", "Gold 12.48" };
            int statW = (w - 70) / stats.Length;
            for (int i = 0; i < stats.Length; i++)
            {
                AddPanel(scene, white, x + 34 + i * statW, y + 118, statW - 10, 54, Color.FromArgb(172, 31, 29, 24), Color.FromArgb(120, 205, 184, 105));
                AddText(scene, text, stats[i], x + 48 + i * statW, y + 134, 0.5f);
            }
            AddPanel(scene, white, x + 34, y + 194, w - 68, 170, Color.FromArgb(160, 20, 18, 15), Color.FromArgb(80, 180, 160, 88));
            AddText(scene, text, "KEYBOARD / CONTROLLER", x + 52, y + 214, 0.66f);
            DrawPrompt(scene, text, white, x + 56, y + 258, "A", "Select");
            DrawPrompt(scene, text, white, x + 226, y + 258, "B", "Back");
            DrawPrompt(scene, text, white, x + 396, y + 258, "LT/RT", "Tabs");
            DrawPrompt(scene, text, white, x + 586, y + 258, "Mouse", "Click");
            DrawButton(scene, text, white, x + 70, y + scene.Height - 226, 164, 44, "Resume", true);
            DrawButton(scene, text, white, x + 254, y + scene.Height - 226, 164, 44, "Profile", false);
            DrawButton(scene, text, white, x + 438, y + scene.Height - 226, 164, 44, "Settings", false);
            DrawButton(scene, text, white, x + 622, y + scene.Height - 226, 164, 44, "Main Menu", false);
            scene.HasPauseProfileMenu = true;
        }

        private static void DrawSplitScreenOwnership(DeadSignalOpenGlHudOverlayScene scene, Dictionary<string, RectangleF> text, RectangleF white)
        {
            scene.MinQuads = 90;
            AddSolid(scene, white, scene.Width / 2 - 2, 0, 4, scene.Height, Color.FromArgb(235, 20, 20, 20));
            AddText(scene, text, "P1", 26, 28, 0.86f);
            AddText(scene, text, "P2", scene.Width / 2 + 26, 28, 0.86f);
            DrawMiniMap(scene, text, white, 24, 62, 118, 118, false);
            DrawMiniMap(scene, text, white, scene.Width / 2 + 24, 62, 118, 118, false);
            DrawCrosshair(scene, white, scene.Width / 4, scene.Height / 2);
            DrawCrosshair(scene, white, scene.Width * 3 / 4, scene.Height / 2);
            DrawHitMarker(scene, white, scene.Width / 4, scene.Height / 2, false);
            AddText(scene, text, "P1 HIT +25", scene.Width / 4 + 34, scene.Height / 2 - 58, 0.54f);
            AddText(scene, text, "P2 KILL +100", scene.Width * 3 / 4 + 34, scene.Height / 2 - 58, 0.54f);
            DrawDamageEdges(scene, white, new RectangleF(scene.Width / 2, 0, scene.Width / 2, scene.Height));
            DrawPrompt(scene, text, white, 180, scene.Height - 172, "X", "Reload");
            DrawPrompt(scene, text, white, scene.Width / 2 + 180, scene.Height - 172, "Y+B", "Heal");
            DrawSplitBottomHud(scene, text, white, 0, scene.Width / 2 - 2, "P1 Score", "420", "Ammo", "12 / 72", "Health", "84");
            DrawSplitBottomHud(scene, text, white, scene.Width / 2 + 2, scene.Width / 2 - 2, "P2 Score", "760", "Ammo", "6 / 30", "Health", "31");
            scene.HasKillMarker = true;
            scene.HasReloadPrompt = true;
            scene.HasHealPrompt = true;
            scene.HasSplitHudOwnership = true;
        }

        private static void DrawXpBar(DeadSignalOpenGlHudOverlayScene scene, Dictionary<string, RectangleF> text, RectangleF white, string level, string xp, int x, int y, int w, int h, float fill)
        {
            AddText(scene, text, level, x - 86, y + 1, 0.62f);
            AddPanel(scene, white, x, y, w, h, Color.FromArgb(180, 20, 20, 20), Color.FromArgb(190, 216, 182, 84));
            AddSolid(scene, white, x + 5, y + 5, Math.Max(1, (w - 10) * fill), h - 10, Color.FromArgb(220, 118, 221, 255));
            AddText(scene, text, xp, x + w + 18, y + 1, 0.58f);
            scene.HasXpBar = true;
        }

        private static void DrawMiniMap(DeadSignalOpenGlHudOverlayScene scene, Dictionary<string, RectangleF> text, RectangleF white, int x, int y, int w, int h, bool full)
        {
            AddPanel(scene, white, x, y, w, h, Color.FromArgb(210, 18, 23, 20), Color.FromArgb(180, 201, 178, 91));
            int cols = full ? 12 : 8;
            int rows = full ? 9 : 8;
            float cellW = (w - 18) / (float)cols;
            float cellH = (h - 18) / (float)rows;
            for (int ix = 0; ix < cols; ix++)
            {
                for (int iy = 0; iy < rows; iy++)
                {
                    bool corridor = ix == cols / 2 || iy == rows / 2 || (ix > 2 && ix < cols - 2 && iy == 2);
                    Color c = corridor ? Color.FromArgb(150, 74, 74, 65) : Color.FromArgb(130, 31, 36, 31);
                    AddSolid(scene, white, x + 9 + ix * cellW, y + 9 + iy * cellH, Math.Max(1, cellW - 2), Math.Max(1, cellH - 2), c);
                }
            }
            AddSolid(scene, white, x + w / 2 - 14, y + h / 2 - 2, 28, 4, Color.FromArgb(235, 236, 236, 226));
            AddSolid(scene, white, x + w / 2 + 8, y + h / 2 - 8, 4, 16, Color.FromArgb(235, 236, 236, 226));
            AddSolid(scene, white, x + w - 34, y + 18, 8, 8, Color.FromArgb(240, 246, 68, 54));
            AddSolid(scene, white, x + 24, y + h - 34, 8, 8, Color.FromArgb(240, 90, 225, 255));
            scene.HasMiniMap = true;
            if (full) scene.HasFullMap = true;
        }

        private static void DrawCrosshair(DeadSignalOpenGlHudOverlayScene scene, RectangleF white, float cx, float cy)
        {
            Color c = Color.FromArgb(225, 242, 232, 190);
            AddSolid(scene, white, cx - 22, cy - 1, 15, 2, c);
            AddSolid(scene, white, cx + 7, cy - 1, 15, 2, c);
            AddSolid(scene, white, cx - 1, cy - 22, 2, 15, c);
            AddSolid(scene, white, cx - 1, cy + 7, 2, 15, c);
            scene.HasCrosshair = true;
        }

        private static void DrawHitMarker(DeadSignalOpenGlHudOverlayScene scene, RectangleF white, float cx, float cy, bool kill)
        {
            Color c = kill ? Color.FromArgb(255, 255, 236, 128) : Color.FromArgb(245, 255, 255, 255);
            AddSolid(scene, white, cx - 34, cy - 34, 24, 4, c);
            AddSolid(scene, white, cx + 10, cy - 34, 24, 4, c);
            AddSolid(scene, white, cx - 34, cy + 30, 24, 4, c);
            AddSolid(scene, white, cx + 10, cy + 30, 24, 4, c);
            scene.HasHitMarker = true;
            if (kill) scene.HasKillMarker = true;
        }

        private static void DrawDamageEdges(DeadSignalOpenGlHudOverlayScene scene, RectangleF white)
        {
            DrawDamageEdges(scene, white, new RectangleF(0, 0, scene.Width, scene.Height));
        }

        private static void DrawDamageEdges(DeadSignalOpenGlHudOverlayScene scene, RectangleF white, RectangleF area)
        {
            Color red = Color.FromArgb(118, 210, 38, 35);
            AddSolid(scene, white, area.X, area.Y, area.Width, 28, red);
            AddSolid(scene, white, area.X, area.Bottom - 28, area.Width, 28, red);
            AddSolid(scene, white, area.X, area.Y, 26, area.Height, red);
            AddSolid(scene, white, area.Right - 26, area.Y, 26, area.Height, red);
            scene.HasDamageIndicator = true;
        }

        private static void DrawLowHealthPrompt(DeadSignalOpenGlHudOverlayScene scene, Dictionary<string, RectangleF> text, RectangleF white, int x, int y)
        {
            AddPanel(scene, white, x, y, 250, 62, Color.FromArgb(228, 35, 13, 13), Color.FromArgb(220, 255, 210, 120));
            AddText(scene, text, "LOW HEALTH", x + 18, y + 10, 0.62f);
            AddText(scene, text, "Press T or Y+B to heal", x + 18, y + 34, 0.48f);
            scene.HasLowHealthPrompt = true;
        }

        private static void DrawHealPrompt(DeadSignalOpenGlHudOverlayScene scene, Dictionary<string, RectangleF> text, RectangleF white, int x, int y)
        {
            AddPanel(scene, white, x, y, 250, 62, Color.FromArgb(224, 10, 37, 48), Color.FromArgb(220, 98, 226, 255));
            AddText(scene, text, "AMULET HEAL", x + 18, y + 10, 0.62f);
            AddText(scene, text, "Hold T or Y+B", x + 18, y + 34, 0.48f);
            scene.HasHealPrompt = true;
        }

        private static void DrawReloadPrompt(DeadSignalOpenGlHudOverlayScene scene, Dictionary<string, RectangleF> text, RectangleF white, int x, int y)
        {
            AddPanel(scene, white, x, y, 250, 62, Color.FromArgb(224, 28, 24, 18), Color.FromArgb(220, 255, 210, 120));
            AddText(scene, text, "OUT OF AMMO", x + 18, y + 10, 0.62f);
            AddText(scene, text, "Press R or X to reload", x + 18, y + 34, 0.48f);
            scene.HasReloadPrompt = true;
        }

        private static void DrawWaveBanner(DeadSignalOpenGlHudOverlayScene scene, Dictionary<string, RectangleF> text, RectangleF white, string title, string sub, int x, int y)
        {
            AddPanel(scene, white, x, y, 420, 82, Color.FromArgb(220, 15, 13, 12), Color.FromArgb(225, 230, 184, 83));
            AddText(scene, text, title, x + 30, y + 14, 0.88f);
            AddText(scene, text, sub, x + 32, y + 50, 0.54f);
            scene.HasWaveBanner = true;
        }

        private static void DrawBottomHud(DeadSignalOpenGlHudOverlayScene scene, Dictionary<string, RectangleF> text, RectangleF white, params string[] labelsAndValues)
        {
            int pairs = labelsAndValues.Length / 2;
            int bottom = scene.Height - 82;
            int cellW = scene.Width / Math.Max(1, pairs);
            for (int i = 0; i < pairs; i++)
            {
                AddPanel(scene, white, i * cellW, bottom, cellW - 2, 82, Color.FromArgb(220, 16, 15, 12), Color.FromArgb(86, 182, 162, 95));
                AddText(scene, text, labelsAndValues[i * 2], i * cellW + 18, bottom + 16, 0.58f);
                AddText(scene, text, labelsAndValues[i * 2 + 1], i * cellW + 18, bottom + 44, 0.82f);
            }
        }

        private static void DrawSplitBottomHud(DeadSignalOpenGlHudOverlayScene scene, Dictionary<string, RectangleF> text, RectangleF white, int x, int w, params string[] labelsAndValues)
        {
            int pairs = labelsAndValues.Length / 2;
            int bottom = scene.Height - 82;
            int cellW = w / Math.Max(1, pairs);
            for (int i = 0; i < pairs; i++)
            {
                AddPanel(scene, white, x + i * cellW, bottom, cellW - 2, 82, Color.FromArgb(220, 16, 15, 12), Color.FromArgb(86, 182, 162, 95));
                AddText(scene, text, labelsAndValues[i * 2], x + i * cellW + 14, bottom + 16, 0.48f);
                AddText(scene, text, labelsAndValues[i * 2 + 1], x + i * cellW + 14, bottom + 44, 0.68f);
            }
        }

        private static void DrawPrompt(DeadSignalOpenGlHudOverlayScene scene, Dictionary<string, RectangleF> text, RectangleF white, int x, int y, string key, string label)
        {
            AddPanel(scene, white, x, y, 148, 36, Color.FromArgb(200, 18, 18, 16), Color.FromArgb(145, 210, 184, 92));
            AddPanel(scene, white, x + 8, y + 8, 42, 20, Color.FromArgb(220, 58, 49, 36), Color.FromArgb(180, 245, 230, 180));
            AddText(scene, text, key, x + 14, y + 10, 0.42f);
            AddText(scene, text, label, x + 60, y + 9, 0.46f);
        }

        private static void DrawButton(DeadSignalOpenGlHudOverlayScene scene, Dictionary<string, RectangleF> text, RectangleF white, int x, int y, int w, int h, string label, bool selected)
        {
            AddPanel(scene, white, x, y, w, h, selected ? Color.FromArgb(232, 186, 48, 42) : Color.FromArgb(198, 42, 39, 34), selected ? Color.FromArgb(255, 255, 221, 112) : Color.FromArgb(135, 196, 170, 92));
            AddText(scene, text, label, x + 16, y + h / 2 - 10, 0.54f);
        }

        private static void AddPanel(DeadSignalOpenGlHudOverlayScene scene, RectangleF white, float x, float y, float w, float h, Color fill, Color border)
        {
            AddSolid(scene, white, x, y, w, h, fill);
            AddSolid(scene, white, x, y, w, 2, border);
            AddSolid(scene, white, x, y + h - 2, w, 2, border);
            AddSolid(scene, white, x, y, 2, h, border);
            AddSolid(scene, white, x + w - 2, y, 2, h, border);
        }

        private static void AddSolid(DeadSignalOpenGlHudOverlayScene scene, RectangleF white, float x, float y, float w, float h, Color color)
        {
            AddGradient(scene, white, x, y, w, h, color, color);
        }

        private static void AddGradient(DeadSignalOpenGlHudOverlayScene scene, RectangleF white, float x, float y, float w, float h, Color top, Color bottom)
        {
            if (w <= 0f || h <= 0f) return;
            scene.Quads.Add(new DeadSignalOpenGlWallQuad(new RectangleF(x, y, w, h), white, top, top, bottom, bottom));
        }

        private static void AddText(DeadSignalOpenGlHudOverlayScene scene, Dictionary<string, RectangleF> text, string label, float x, float y, float scale)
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

        private static Bitmap BuildTextAtlas(DeadSignalOpenGlHudOverlaySceneKind kind, out Dictionary<string, RectangleF> rects, out RectangleF whiteSource)
        {
            List<string> labels = LabelsFor(kind);
            rects = new Dictionary<string, RectangleF>(StringComparer.OrdinalIgnoreCase);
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
                for (int i = 0; i < labels.Count; i++)
                {
                    string label = labels[i];
                    SizeF size = g.MeasureString(label, font, 920);
                    int w = Math.Max(12, Math.Min(980, (int)Math.Ceiling(size.Width) + 8));
                    int h = Math.Max(18, (int)Math.Ceiling(size.Height) + 8);
                    if (x + w > AtlasSize - 8)
                    {
                        x = 8;
                        y += rowH + 5;
                        rowH = 0;
                    }
                    if (y + h > AtlasSize - 8) break;
                    Rectangle rect = new Rectangle(x, y, w, h);
                    rects[label] = new RectangleF(rect.X + 0.5f, rect.Y + 0.5f, Math.Max(1, rect.Width - 1), Math.Max(1, rect.Height - 1));
                    g.DrawString(label, font, brush, new RectangleF(x + 2, y + 2, w - 4, h - 4));
                    x += w + 5;
                    if (h > rowH) rowH = h;
                }
            }
            whiteSource = new RectangleF(1f, 1f, 2f, 2f);
            return atlas;
        }

        private static List<string> LabelsFor(DeadSignalOpenGlHudOverlaySceneKind kind)
        {
            List<string> labels = new List<string>();
            labels.AddRange(new string[]
            {
                "LVL 18", "67% XP", "68% XP", "Score", "4270", "5100", "Health", "19", "20", "Armor", "40", "0", "Ammo", "0 / 120", "5 / 35", "Points", "1350", "920", "Weapon", "AK-47 +3", "Amulet", "16 / 20",
                "KILL +100", "HEADSHOT CHAIN", "LOW HEALTH", "Press T or Y+B to heal", "OUT OF AMMO", "Press R or X to reload", "AMULET HEAL", "Hold T or Y+B", "AMULET READY",
                "WAVE 7 CLEARED", "Next wave in 00:18", "WAVE 12", "Hold the terrace", "FULL MAP / PLAYER LIST", "Deathmatch  09:34", "TAB tap: map   TAB hold: player list",
                "1  PILOT        12 K   4 D", "2  Joey         10 K   6 D", "3  Winters       8 K   7 D", "4  Adler         6 K   8 D", "5  Finch         3 K  11 D",
                "PILOT", "Paused - profile, settings, maps, and controls", "Level 18", "XP 42.3K", "Best Wave 8", "Career Kills 612", "Gold 12.48", "KEYBOARD / CONTROLLER", "A", "B", "X", "Y+B", "LT/RT", "Mouse", "Select", "Back", "Tabs", "Click", "Resume", "Profile", "Settings", "Main Menu",
                "P1", "P2", "P1 HIT +25", "P2 KILL +100", "Reload", "Heal", "P1 Score", "420", "12 / 72", "84", "P2 Score", "760", "6 / 30", "31"
            });
            return labels;
        }
    }

    internal sealed class DeadSignalOpenGlHudOverlayFrame
    {
        public readonly DeadSignalOpenGlHudOverlaySceneKind Kind;
        public readonly DeadSignalOpenGlHudOverlayScene Scene;
        public readonly Bitmap Frame;
        public readonly int TextureId;
        public readonly int ProgramId;
        public readonly int VertexBufferId;
        public readonly int QuadCount;
        public readonly int VertexCount;
        public readonly int BufferUploads;
        public readonly double GpuMs;

        public DeadSignalOpenGlHudOverlayFrame(DeadSignalOpenGlHudOverlaySceneKind kind, DeadSignalOpenGlHudOverlayScene scene, Bitmap frame, int textureId, int programId, int vertexBufferId, int quadCount, int vertexCount, int bufferUploads, double gpuMs)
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

    internal sealed class DeadSignalOpenGlHudOverlayValidation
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
        public bool Passed;
        public bool HasCrosshair;
        public bool HasHitMarker;
        public bool HasKillMarker;
        public bool HasDamageIndicator;
        public bool HasLowHealthPrompt;
        public bool HasHealPrompt;
        public bool HasReloadPrompt;
        public bool HasXpBar;
        public bool HasMiniMap;
        public bool HasFullMap;
        public bool HasScoreboard;
        public bool HasWaveBanner;
        public bool HasDeathmatchTimer;
        public bool HasPauseProfileMenu;
        public bool HasSplitHudOwnership;
    }

    internal static class DeadSignalOpenGlHudOverlayPassProbe
    {
        public static void Run(string buildName)
        {
            string cleanBuild = string.IsNullOrWhiteSpace(buildName) ? "Client" : buildName.Trim();
            string root = AppDomain.CurrentDomain.BaseDirectory;
            string stamp = DateTime.UtcNow.ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture);
            string outputDir = Path.Combine(root, "diagnostics", "opengl_hud_overlay", SafeName(cleanBuild) + "_" + stamp);
            Directory.CreateDirectory(outputDir);

            Exception failure = null;
            List<DeadSignalOpenGlHudOverlayValidation> validations = new List<DeadSignalOpenGlHudOverlayValidation>();
            using (Form form = new Form())
            using (DeadSignalOpenGlHudOverlayProbeControl control = new DeadSignalOpenGlHudOverlayProbeControl())
            {
                form.Text = cleanBuild + " OpenGL HUD/Menu Overlay Probe";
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
                        validations.Add(Capture(control, DeadSignalOpenGlHudOverlaySceneKind.GameplayFeedback, Path.Combine(outputDir, "01_opengl_hud_gameplay_feedback.png")));
                        validations.Add(Capture(control, DeadSignalOpenGlHudOverlaySceneKind.ColditzHealWave, Path.Combine(outputDir, "02_opengl_hud_colditz_heal_wave.png")));
                        validations.Add(Capture(control, DeadSignalOpenGlHudOverlaySceneKind.MapScoreboard, Path.Combine(outputDir, "03_opengl_hud_map_scoreboard_timer.png")));
                        validations.Add(Capture(control, DeadSignalOpenGlHudOverlaySceneKind.PauseProfileMenu, Path.Combine(outputDir, "04_opengl_hud_pause_profile_menu.png")));
                        validations.Add(Capture(control, DeadSignalOpenGlHudOverlaySceneKind.SplitScreenOwnership, Path.Combine(outputDir, "05_opengl_hud_splitscreen_ownership.png")));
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

            if (failure != null) throw new InvalidOperationException("OpenGL HUD overlay pass probe failed.", failure);
            if (validations.Count == 0) throw new InvalidOperationException("OpenGL HUD overlay pass probe did not produce validation data.");
            bool allPassed = true;
            for (int i = 0; i < validations.Count; i++)
            {
                if (!validations[i].Passed) allPassed = false;
            }

            string reportPath = Path.Combine(outputDir, "opengl_hud_overlay_report.md");
            using (StreamWriter writer = new StreamWriter(reportPath, false))
            {
                writer.WriteLine("# OpenGL HUD And 2D Overlay Pass Probe");
                writer.WriteLine();
                writer.WriteLine("Build: `" + cleanBuild + "`");
                writer.WriteLine("Date UTC: `" + DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture) + "`");
                writer.WriteLine();
                writer.WriteLine("This Prompt 10 diagnostic probe renders HUD and 2D gameplay overlays through the OpenGL shader/VBO batch path. It covers crosshairs, hit markers, kill markers, damage indicators, low-health and heal prompts, ammo/reload prompts, XP bars, minimap/full-map overlays, scoreboard/player-list overlays, wave banners/countdowns, deathmatch timers, pause/profile/menu overlays, and split-screen HUD ownership.");
                writer.WriteLine();
                writer.WriteLine("## Validation");
                writer.WriteLine();
                writer.WriteLine("| Capture | Scene | UI pixels | Text | Quads | Vertices | Uploads | Required Flags | GPU ms | Result |");
                writer.WriteLine("|---|---|---:|---:|---:|---:|---:|---|---:|---|");
                for (int i = 0; i < validations.Count; i++)
                {
                    DeadSignalOpenGlHudOverlayValidation v = validations[i];
                    writer.WriteLine("| `" + Path.GetFileName(v.CapturePath) + "` | `" + v.Scene + "` | " +
                        v.VisiblePixels.ToString(CultureInfo.InvariantCulture) + " | " +
                        v.TextQuads.ToString(CultureInfo.InvariantCulture) + " | " +
                        v.QuadCount.ToString(CultureInfo.InvariantCulture) + " | " +
                        v.VertexCount.ToString(CultureInfo.InvariantCulture) + " | " +
                        v.BufferUploads.ToString(CultureInfo.InvariantCulture) + " | " +
                        RequiredFlagSummary(v) + " | " +
                        v.GpuMs.ToString("0.00", CultureInfo.InvariantCulture) + " | " +
                        (v.Passed ? "pass" : "fail") + " |");
                }
            }

            Console.WriteLine("OpenGL HUD overlay pass probe complete.");
            Console.WriteLine("Folder: " + outputDir);
            Console.WriteLine("Report: " + reportPath);
            for (int i = 0; i < validations.Count; i++)
            {
                DeadSignalOpenGlHudOverlayValidation v = validations[i];
                Console.WriteLine(Path.GetFileName(v.CapturePath) +
                    " passed=" + v.Passed.ToString(CultureInfo.InvariantCulture) +
                    " text=" + v.TextQuads.ToString(CultureInfo.InvariantCulture) +
                    " quads=" + v.QuadCount.ToString(CultureInfo.InvariantCulture) +
                    " gpuMs=" + v.GpuMs.ToString("0.00", CultureInfo.InvariantCulture));
            }
            if (!allPassed) throw new InvalidOperationException("OpenGL HUD overlay pass validation failed. See report: " + reportPath);
        }

        private static DeadSignalOpenGlHudOverlayValidation Capture(DeadSignalOpenGlHudOverlayProbeControl control, DeadSignalOpenGlHudOverlaySceneKind kind, string path)
        {
            DeadSignalOpenGlHudOverlayFrame frame = control.CaptureFrame(kind);
            frame.Frame.Save(path, ImageFormat.Png);
            DeadSignalOpenGlHudOverlayValidation validation = BuildValidation(frame, path);
            frame.Frame.Dispose();
            return validation;
        }

        private static DeadSignalOpenGlHudOverlayValidation BuildValidation(DeadSignalOpenGlHudOverlayFrame frame, string path)
        {
            DeadSignalOpenGlHudOverlayScene scene = frame.Scene;
            DeadSignalOpenGlHudOverlayValidation v = new DeadSignalOpenGlHudOverlayValidation();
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
            v.HasCrosshair = scene.HasCrosshair;
            v.HasHitMarker = scene.HasHitMarker;
            v.HasKillMarker = scene.HasKillMarker;
            v.HasDamageIndicator = scene.HasDamageIndicator;
            v.HasLowHealthPrompt = scene.HasLowHealthPrompt;
            v.HasHealPrompt = scene.HasHealPrompt;
            v.HasReloadPrompt = scene.HasReloadPrompt;
            v.HasXpBar = scene.HasXpBar;
            v.HasMiniMap = scene.HasMiniMap;
            v.HasFullMap = scene.HasFullMap;
            v.HasScoreboard = scene.HasScoreboard;
            v.HasWaveBanner = scene.HasWaveBanner;
            v.HasDeathmatchTimer = scene.HasDeathmatchTimer;
            v.HasPauseProfileMenu = scene.HasPauseProfileMenu;
            v.HasSplitHudOwnership = scene.HasSplitHudOwnership;
            bool common = v.RequiredTextOk &&
                v.VisiblePixels > Math.Max(8500, v.Width * v.Height / 45) &&
                v.TextQuads >= 8 &&
                v.QuadCount >= scene.MinQuads &&
                v.VertexCount == v.QuadCount * 6 &&
                v.BufferUploads == 1;
            bool sceneOk = true;
            if (frame.Kind == DeadSignalOpenGlHudOverlaySceneKind.GameplayFeedback) sceneOk = v.HasCrosshair && v.HasHitMarker && v.HasKillMarker && v.HasDamageIndicator && v.HasLowHealthPrompt && v.HasReloadPrompt && v.HasXpBar && v.HasMiniMap && v.HasWaveBanner;
            else if (frame.Kind == DeadSignalOpenGlHudOverlaySceneKind.ColditzHealWave) sceneOk = v.HasCrosshair && v.HasDamageIndicator && v.HasLowHealthPrompt && v.HasHealPrompt && v.HasXpBar && v.HasMiniMap && v.HasWaveBanner;
            else if (frame.Kind == DeadSignalOpenGlHudOverlaySceneKind.MapScoreboard) sceneOk = v.HasFullMap && v.HasScoreboard && v.HasDeathmatchTimer;
            else if (frame.Kind == DeadSignalOpenGlHudOverlaySceneKind.PauseProfileMenu) sceneOk = v.HasPauseProfileMenu;
            else if (frame.Kind == DeadSignalOpenGlHudOverlaySceneKind.SplitScreenOwnership) sceneOk = v.HasSplitHudOwnership && v.HasHitMarker && v.HasKillMarker && v.HasReloadPrompt && v.HasHealPrompt && v.HasMiniMap;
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
                    if (c.R > 92 || c.G > 92 || c.B > 92) count += 4;
                }
            }
            return count;
        }

        private static string RequiredFlagSummary(DeadSignalOpenGlHudOverlayValidation v)
        {
            List<string> names = new List<string>();
            if (v.HasCrosshair) names.Add("crosshair");
            if (v.HasHitMarker) names.Add("hit");
            if (v.HasKillMarker) names.Add("kill");
            if (v.HasDamageIndicator) names.Add("damage");
            if (v.HasLowHealthPrompt) names.Add("low-health");
            if (v.HasHealPrompt) names.Add("heal");
            if (v.HasReloadPrompt) names.Add("reload");
            if (v.HasXpBar) names.Add("xp");
            if (v.HasMiniMap) names.Add("minimap");
            if (v.HasFullMap) names.Add("full-map");
            if (v.HasScoreboard) names.Add("scoreboard");
            if (v.HasWaveBanner) names.Add("wave");
            if (v.HasDeathmatchTimer) names.Add("timer");
            if (v.HasPauseProfileMenu) names.Add("menu");
            if (v.HasSplitHudOwnership) names.Add("split");
            return names.Count == 0 ? "none" : string.Join(", ", names.ToArray());
        }

        private static string SafeName(string value)
        {
            foreach (char c in Path.GetInvalidFileNameChars()) value = value.Replace(c, '_');
            return value.Replace(' ', '_');
        }
    }
}
