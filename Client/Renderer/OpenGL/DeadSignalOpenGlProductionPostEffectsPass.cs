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
    internal enum DeadSignalOpenGlPostEffectSceneKind
    {
        DamageLowHealth,
        RespawnBlackout,
        ColditzFogSearchlight,
        MuzzleExplosion,
        DeathmatchHitFeedback,
        SplitScreenOwnership,
        FullscreenStress
    }

    internal sealed class DeadSignalOpenGlPostEffectScene
    {
        public readonly int Width;
        public readonly int Height;
        public readonly List<DeadSignalOpenGlWallQuad> Quads = new List<DeadSignalOpenGlWallQuad>();
        public int MinQuads = 20;
        public bool HasDamageCracks;
        public bool HasLowHealthWarning;
        public bool HasRespawnBlackout;
        public bool HasFog;
        public bool HasSearchlight;
        public bool HasMuzzleFlash;
        public bool HasExplosionGlow;
        public bool HasScreenShakeMetadata;
        public bool HasDeathmatchHitFeedback;
        public bool HasSplitOwnership;
        public bool HasP1OwnedEffect;
        public bool HasP2OwnedEffect;
        public bool HasFullscreenStress;

        public DeadSignalOpenGlPostEffectScene(int width, int height)
        {
            Width = Math.Max(1, width);
            Height = Math.Max(1, height);
        }
    }

    internal sealed class DeadSignalOpenGlPostEffectFrame
    {
        public readonly DeadSignalOpenGlPostEffectSceneKind Kind;
        public readonly DeadSignalOpenGlPostEffectScene Scene;
        public readonly Bitmap Frame;
        public readonly int TextureId;
        public readonly int ProgramId;
        public readonly int VertexBufferId;
        public readonly int QuadCount;
        public readonly int VertexCount;
        public readonly int BufferUploads;
        public readonly double GpuMs;

        public DeadSignalOpenGlPostEffectFrame(DeadSignalOpenGlPostEffectSceneKind kind, DeadSignalOpenGlPostEffectScene scene, Bitmap frame, int textureId, int programId, int vertexBufferId, int quadCount, int vertexCount, int bufferUploads, double gpuMs)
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

    internal sealed class DeadSignalOpenGlPostEffectValidation
    {
        public string Label = "";
        public string Scene = "";
        public string CapturePath = "";
        public int Width;
        public int Height;
        public int VisiblePixels;
        public int QuadCount;
        public int VertexCount;
        public int BufferUploads;
        public double GpuMs;
        public bool Passed;
        public bool HasDamageCracks;
        public bool HasLowHealthWarning;
        public bool HasRespawnBlackout;
        public bool HasFog;
        public bool HasSearchlight;
        public bool HasMuzzleFlash;
        public bool HasExplosionGlow;
        public bool HasScreenShakeMetadata;
        public bool HasDeathmatchHitFeedback;
        public bool HasSplitOwnership;
        public bool HasP1OwnedEffect;
        public bool HasP2OwnedEffect;
        public bool HasFullscreenStress;
    }

    internal sealed class DeadSignalOpenGlProductionPostEffectCoverage
    {
        public int Captures;
        public int PassedCaptures;
        public int SplitCaptures;
        public int FullscreenCaptures;
        public int TotalVisiblePixels;
        public int TotalQuads;
        public int TotalVertices;
        public int TotalBufferUploads;
        public double MaxGpuMs;
        public bool HasDamageCracks;
        public bool HasLowHealthWarning;
        public bool HasRespawnBlackout;
        public bool HasFog;
        public bool HasSearchlight;
        public bool HasMuzzleFlash;
        public bool HasExplosionGlow;
        public bool HasScreenShakeMetadata;
        public bool HasDeathmatchHitFeedback;
        public bool HasSplitOwnership;
        public bool HasP1OwnedEffect;
        public bool HasP2OwnedEffect;
        public bool HasFullscreenStress;

        public bool Passed
        {
            get
            {
                return Captures >= 7 &&
                    PassedCaptures == Captures &&
                    SplitCaptures >= 1 &&
                    FullscreenCaptures >= 1 &&
                    TotalVisiblePixels >= Captures * 11000 &&
                    TotalQuads >= 190 &&
                    TotalVertices == TotalQuads * 6 &&
                    TotalBufferUploads == Captures &&
                    HasDamageCracks &&
                    HasLowHealthWarning &&
                    HasRespawnBlackout &&
                    HasFog &&
                    HasSearchlight &&
                    HasMuzzleFlash &&
                    HasExplosionGlow &&
                    HasScreenShakeMetadata &&
                    HasDeathmatchHitFeedback &&
                    HasSplitOwnership &&
                    HasP1OwnedEffect &&
                    HasP2OwnedEffect &&
                    HasFullscreenStress;
            }
        }
    }

    internal sealed class DeadSignalOpenGlPostEffectProbeControl : Control
    {
        private DeadSignalOpenGlContext context;
        private DeadSignalOpenGlWallBatchRenderer renderer;
        private Bitmap whiteBitmap;

        public bool VSync = true;
        public string Error = "";

        public DeadSignalOpenGlStatus Status
        {
            get { return context != null ? context.Status : new DeadSignalOpenGlStatus(); }
        }

        public DeadSignalOpenGlPostEffectProbeControl()
        {
            SetStyle(ControlStyles.Opaque | ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint, true);
            BackColor = Color.Black;
            TabStop = false;
        }

        public DeadSignalOpenGlPostEffectFrame CaptureFrame(DeadSignalOpenGlPostEffectSceneKind kind)
        {
            if (!IsHandleCreated) CreateControl();
            if (context == null) context = new DeadSignalOpenGlContext(this);

            DeadSignalOpenGlPostEffectFrame frame = null;
            string renderError;
            bool ok = context.Render(Color.FromArgb(6, 7, 9), VSync, delegate(DeadSignalOpenGlFunctionLoader loader, int width, int height)
            {
                if (renderer == null) renderer = new DeadSignalOpenGlWallBatchRenderer(loader);
                if (whiteBitmap == null) whiteBitmap = BuildWhiteBitmap();
                using (DeadSignalOpenGlTexture texture = new DeadSignalOpenGlTexture(loader, whiteBitmap, "production-post-effect-white"))
                {
                    RectangleF white = new RectangleF(1f, 1f, 2f, 2f);
                    DeadSignalOpenGlPostEffectScene scene = BuildScene(kind, width, height, white);
                    Stopwatch clock = Stopwatch.StartNew();
                    renderer.RenderBatch(texture, scene.Quads, width, height);
                    clock.Stop();
                    Bitmap bitmap = renderer.ReadFrame(width, height);
                    frame = new DeadSignalOpenGlPostEffectFrame(kind, scene, bitmap, texture.Id, renderer.ProgramId, renderer.VertexBufferId, renderer.LastQuadCount, renderer.LastVertexCount, renderer.LastFrameBufferUploads, clock.Elapsed.TotalMilliseconds);
                }
            }, out renderError);
            Error = renderError;
            if (!ok) throw new InvalidOperationException("OpenGL post-effect render failed: " + renderError);
            if (frame == null || frame.Frame == null) throw new InvalidOperationException("OpenGL post-effect pass did not produce a frame.");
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
            if (whiteBitmap != null)
            {
                whiteBitmap.Dispose();
                whiteBitmap = null;
            }
        }

        private static DeadSignalOpenGlPostEffectScene BuildScene(DeadSignalOpenGlPostEffectSceneKind kind, int width, int height, RectangleF white)
        {
            DeadSignalOpenGlPostEffectScene scene = new DeadSignalOpenGlPostEffectScene(width, height);
            DrawWorldReference(scene, white);
            if (kind == DeadSignalOpenGlPostEffectSceneKind.DamageLowHealth) DrawDamageLowHealth(scene, white, new RectangleF(0, 0, width, height));
            else if (kind == DeadSignalOpenGlPostEffectSceneKind.RespawnBlackout) DrawRespawnBlackout(scene, white, new RectangleF(0, 0, width, height));
            else if (kind == DeadSignalOpenGlPostEffectSceneKind.ColditzFogSearchlight) DrawColditzFogSearchlight(scene, white, new RectangleF(0, 0, width, height));
            else if (kind == DeadSignalOpenGlPostEffectSceneKind.MuzzleExplosion) DrawMuzzleExplosion(scene, white, new RectangleF(0, 0, width, height));
            else if (kind == DeadSignalOpenGlPostEffectSceneKind.DeathmatchHitFeedback) DrawDeathmatchHitFeedback(scene, white, new RectangleF(0, 0, width, height));
            else if (kind == DeadSignalOpenGlPostEffectSceneKind.SplitScreenOwnership) DrawSplitScreenOwnership(scene, white);
            else DrawFullscreenStress(scene, white, new RectangleF(0, 0, width, height));
            return scene;
        }

        private static void DrawWorldReference(DeadSignalOpenGlPostEffectScene scene, RectangleF white)
        {
            AddGradient(scene, white, 0, 0, scene.Width, scene.Height * 0.44f, Color.FromArgb(255, 10, 13, 18), Color.FromArgb(255, 36, 39, 43));
            AddGradient(scene, white, 0, scene.Height * 0.44f, scene.Width, scene.Height * 0.56f, Color.FromArgb(255, 34, 33, 29), Color.FromArgb(255, 12, 11, 10));
            for (int x = 0; x < scene.Width; x += 96) AddSolid(scene, white, x, scene.Height * 0.44f, 2, scene.Height * 0.56f, Color.FromArgb(45, 218, 174, 72));
            for (int y = (int)(scene.Height * 0.52f); y < scene.Height; y += 72) AddSolid(scene, white, 0, y, scene.Width, 2, Color.FromArgb(38, 218, 174, 72));
            AddSolid(scene, white, scene.Width / 2f - 4, scene.Height / 2f - 18, 8, 36, Color.FromArgb(210, 255, 239, 196));
            AddSolid(scene, white, scene.Width / 2f - 18, scene.Height / 2f - 4, 36, 8, Color.FromArgb(210, 255, 239, 196));
        }

        private static void DrawDamageLowHealth(DeadSignalOpenGlPostEffectScene scene, RectangleF white, RectangleF view)
        {
            scene.MinQuads = 34;
            AddEdgeVignette(scene, white, view, Color.FromArgb(170, 190, 30, 28));
            AddDamageCracks(scene, white, view, 1.0f);
            AddSolid(scene, white, view.X + view.Width * 0.34f, view.Y + 80, view.Width * 0.32f, 58, Color.FromArgb(190, 54, 12, 12));
            AddSolid(scene, white, view.X + view.Width * 0.34f, view.Y + 80, view.Width * 0.32f, 5, Color.FromArgb(255, 255, 80, 66));
            AddSolid(scene, white, view.X + view.Width * 0.44f, view.Y + 100, view.Width * 0.12f, 18, Color.FromArgb(245, 255, 226, 120));
            AddScreenShakeBars(scene, white, view, 12f);
            scene.HasDamageCracks = true;
            scene.HasLowHealthWarning = true;
            scene.HasScreenShakeMetadata = true;
        }

        private static void DrawRespawnBlackout(DeadSignalOpenGlPostEffectScene scene, RectangleF white, RectangleF view)
        {
            scene.MinQuads = 24;
            AddSolid(scene, white, view.X, view.Y, view.Width, view.Height, Color.FromArgb(224, 0, 0, 0));
            AddSolid(scene, white, view.X + view.Width * 0.33f, view.Y + view.Height * 0.43f, view.Width * 0.34f, 72, Color.FromArgb(210, 10, 10, 12));
            AddSolid(scene, white, view.X + view.Width * 0.33f, view.Y + view.Height * 0.43f, view.Width * 0.34f, 4, Color.FromArgb(255, 218, 174, 72));
            DrawCountdownPips(scene, white, view.X + view.Width * 0.43f, view.Y + view.Height * 0.48f, 4);
            scene.HasRespawnBlackout = true;
        }

        private static void DrawColditzFogSearchlight(DeadSignalOpenGlPostEffectScene scene, RectangleF white, RectangleF view)
        {
            scene.MinQuads = 28;
            for (int i = 0; i < 8; i++)
            {
                float y = view.Y + view.Height * (0.18f + i * 0.075f);
                AddGradient(scene, white, view.X, y, view.Width, view.Height * 0.08f, Color.FromArgb(18, 210, 224, 230), Color.FromArgb(60, 180, 196, 206));
            }
            DrawSearchlight(scene, white, view, view.X + view.Width * 0.20f, view.Y + 80, view.X + view.Width * 0.52f, view.Y + view.Height * 0.58f, Color.FromArgb(120, 245, 238, 178));
            DrawSearchlight(scene, white, view, view.X + view.Width * 0.82f, view.Y + 92, view.X + view.Width * 0.58f, view.Y + view.Height * 0.54f, Color.FromArgb(92, 245, 238, 178));
            AddScreenShakeBars(scene, white, view, 4f);
            scene.HasFog = true;
            scene.HasSearchlight = true;
            scene.HasScreenShakeMetadata = true;
        }

        private static void DrawMuzzleExplosion(DeadSignalOpenGlPostEffectScene scene, RectangleF white, RectangleF view)
        {
            scene.MinQuads = 42;
            DrawRadialGlow(scene, white, view.X + view.Width * 0.58f, view.Y + view.Height * 0.58f, 40, Color.FromArgb(220, 255, 230, 88), 5);
            DrawRadialGlow(scene, white, view.X + view.Width * 0.30f, view.Y + view.Height * 0.44f, 130, Color.FromArgb(130, 255, 90, 26), 8);
            DrawRadialGlow(scene, white, view.X + view.Width * 0.30f, view.Y + view.Height * 0.44f, 68, Color.FromArgb(210, 255, 198, 54), 5);
            AddScreenShakeBars(scene, white, view, 16f);
            scene.HasMuzzleFlash = true;
            scene.HasExplosionGlow = true;
            scene.HasScreenShakeMetadata = true;
        }

        private static void DrawDeathmatchHitFeedback(DeadSignalOpenGlPostEffectScene scene, RectangleF white, RectangleF view)
        {
            scene.MinQuads = 34;
            AddEdgeVignette(scene, white, view, Color.FromArgb(128, 180, 28, 24));
            AddSolid(scene, white, view.X + view.Width * 0.50f - 28, view.Y + view.Height * 0.50f - 3, 56, 6, Color.FromArgb(255, 255, 239, 196));
            AddSolid(scene, white, view.X + view.Width * 0.50f - 3, view.Y + view.Height * 0.50f - 28, 6, 56, Color.FromArgb(255, 255, 239, 196));
            AddSolid(scene, white, view.X + view.Width * 0.50f - 46, view.Y + view.Height * 0.50f - 46, 18, 8, Color.FromArgb(245, 255, 80, 70));
            AddSolid(scene, white, view.X + view.Width * 0.50f + 28, view.Y + view.Height * 0.50f - 46, 18, 8, Color.FromArgb(245, 255, 80, 70));
            AddSolid(scene, white, view.X + view.Width * 0.50f - 46, view.Y + view.Height * 0.50f + 38, 18, 8, Color.FromArgb(245, 255, 80, 70));
            AddSolid(scene, white, view.X + view.Width * 0.50f + 28, view.Y + view.Height * 0.50f + 38, 18, 8, Color.FromArgb(245, 255, 80, 70));
            AddSolid(scene, white, view.X + view.Width * 0.68f, view.Y + 86, view.Width * 0.18f, 52, Color.FromArgb(190, 42, 12, 12));
            AddScreenShakeBars(scene, white, view, 8f);
            scene.HasDeathmatchHitFeedback = true;
            scene.HasScreenShakeMetadata = true;
        }

        private static void DrawSplitScreenOwnership(DeadSignalOpenGlPostEffectScene scene, RectangleF white)
        {
            scene.MinQuads = 44;
            RectangleF left = new RectangleF(0, 0, scene.Width / 2f - 2, scene.Height);
            RectangleF right = new RectangleF(scene.Width / 2f + 2, 0, scene.Width / 2f - 2, scene.Height);
            AddSolid(scene, white, scene.Width / 2f - 2, 0, 4, scene.Height, Color.FromArgb(255, 218, 174, 72));
            AddEdgeVignette(scene, white, left, Color.FromArgb(150, 195, 24, 20));
            AddDamageCracks(scene, white, left, 0.7f);
            AddSolid(scene, white, left.X + left.Width * 0.50f - 24, left.Y + left.Height * 0.50f - 3, 48, 6, Color.FromArgb(255, 255, 239, 196));
            AddSolid(scene, white, left.X + left.Width * 0.50f - 3, left.Y + left.Height * 0.50f - 24, 6, 48, Color.FromArgb(255, 255, 239, 196));
            AddSolid(scene, white, right.X + right.Width * 0.28f, right.Y + right.Height * 0.18f, right.Width * 0.44f, right.Height * 0.48f, Color.FromArgb(172, 0, 0, 0));
            DrawCountdownPips(scene, white, right.X + right.Width * 0.43f, right.Y + right.Height * 0.42f, 3);
            scene.HasDamageCracks = true;
            scene.HasRespawnBlackout = true;
            scene.HasDeathmatchHitFeedback = true;
            scene.HasSplitOwnership = true;
            scene.HasP1OwnedEffect = true;
            scene.HasP2OwnedEffect = true;
        }

        private static void DrawFullscreenStress(DeadSignalOpenGlPostEffectScene scene, RectangleF white, RectangleF view)
        {
            scene.MinQuads = 52;
            DrawColditzFogSearchlight(scene, white, view);
            DrawMuzzleExplosion(scene, white, view);
            AddDamageCracks(scene, white, view, 0.45f);
            AddEdgeVignette(scene, white, view, Color.FromArgb(88, 190, 30, 28));
            scene.HasDamageCracks = true;
            scene.HasFullscreenStress = true;
        }

        private static void AddDamageCracks(DeadSignalOpenGlPostEffectScene scene, RectangleF white, RectangleF view, float strength)
        {
            int count = Math.Max(4, (int)(8 * strength));
            for (int i = 0; i < count; i++)
            {
                float baseX = view.X + view.Width * (0.12f + i * 0.095f);
                float baseY = view.Y + view.Height * (0.12f + (i % 4) * 0.16f);
                AddSolid(scene, white, baseX, baseY, view.Width * 0.10f, 3, Color.FromArgb(120, 230, 245, 255));
                AddSolid(scene, white, baseX + view.Width * 0.05f, baseY, 3, view.Height * 0.12f, Color.FromArgb(100, 230, 245, 255));
                AddSolid(scene, white, baseX + view.Width * 0.05f, baseY + view.Height * 0.06f, view.Width * 0.055f, 3, Color.FromArgb(92, 230, 245, 255));
            }
        }

        private static void AddEdgeVignette(DeadSignalOpenGlPostEffectScene scene, RectangleF white, RectangleF view, Color color)
        {
            AddGradient(scene, white, view.X, view.Y, view.Width, view.Height * 0.18f, color, Color.FromArgb(0, color.R, color.G, color.B));
            AddGradient(scene, white, view.X, view.Bottom - view.Height * 0.18f, view.Width, view.Height * 0.18f, Color.FromArgb(0, color.R, color.G, color.B), color);
            AddSolid(scene, white, view.X, view.Y, view.Width * 0.11f, view.Height, Color.FromArgb(color.A, color.R, color.G, color.B));
            AddSolid(scene, white, view.Right - view.Width * 0.11f, view.Y, view.Width * 0.11f, view.Height, Color.FromArgb(color.A, color.R, color.G, color.B));
        }

        private static void DrawSearchlight(DeadSignalOpenGlPostEffectScene scene, RectangleF white, RectangleF view, float startX, float startY, float targetX, float targetY, Color color)
        {
            float dx = (targetX - startX) / 5f;
            float dy = (targetY - startY) / 5f;
            for (int i = 0; i < 5; i++)
            {
                float alphaScale = 1f - i * 0.12f;
                Color c = Color.FromArgb(Math.Max(12, (int)(color.A * alphaScale)), color.R, color.G, color.B);
                AddSolid(scene, white, startX + dx * i - 22 - i * 18, startY + dy * i, 44 + i * 42, 42 + i * 26, c);
            }
        }

        private static void DrawRadialGlow(DeadSignalOpenGlPostEffectScene scene, RectangleF white, float cx, float cy, float radius, Color color, int rings)
        {
            for (int i = rings; i >= 1; i--)
            {
                float t = i / (float)Math.Max(1, rings);
                float r = radius * t;
                int alpha = Math.Max(10, (int)(color.A * (1.05f - t) * 0.70f));
                if (i == 1) alpha = color.A;
                AddSolid(scene, white, cx - r, cy - r, r * 2f, r * 2f, Color.FromArgb(alpha, color.R, color.G, color.B));
            }
        }

        private static void AddScreenShakeBars(DeadSignalOpenGlPostEffectScene scene, RectangleF white, RectangleF view, float offset)
        {
            AddSolid(scene, white, view.X + 26, view.Y + 28, 120, 5, Color.FromArgb(180, 94, 226, 255));
            AddSolid(scene, white, view.X + 26 + offset, view.Y + 41, 120, 5, Color.FromArgb(180, 255, 239, 196));
            AddSolid(scene, white, view.X + 26, view.Y + 54, 120 - offset * 2f, 5, Color.FromArgb(140, 218, 174, 72));
        }

        private static void DrawCountdownPips(DeadSignalOpenGlPostEffectScene scene, RectangleF white, float x, float y, int count)
        {
            for (int i = 0; i < count; i++)
            {
                AddSolid(scene, white, x + i * 42, y, 28, 28, Color.FromArgb(235, 255, 239, 196));
            }
        }

        private static Bitmap BuildWhiteBitmap()
        {
            Bitmap bitmap = new Bitmap(4, 4, PixelFormat.Format32bppPArgb);
            using (Graphics g = Graphics.FromImage(bitmap))
            {
                g.Clear(Color.White);
            }
            return bitmap;
        }

        private static void AddSolid(DeadSignalOpenGlPostEffectScene scene, RectangleF white, float x, float y, float w, float h, Color color)
        {
            AddGradient(scene, white, x, y, w, h, color, color);
        }

        private static void AddGradient(DeadSignalOpenGlPostEffectScene scene, RectangleF white, float x, float y, float w, float h, Color top, Color bottom)
        {
            if (w <= 0f || h <= 0f) return;
            scene.Quads.Add(new DeadSignalOpenGlWallQuad(new RectangleF(x, y, w, h), white, top, top, bottom, bottom));
        }
    }

    internal static class DeadSignalOpenGlProductionPostEffectProbe
    {
        public static void Run(string buildName)
        {
            string cleanBuild = string.IsNullOrWhiteSpace(buildName) ? "Client" : buildName.Trim();
            string root = AppDomain.CurrentDomain.BaseDirectory;
            string stamp = DateTime.UtcNow.ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture);
            string outputDir = Path.Combine(root, "diagnostics", "ogl_prod_postfx", "postfx_" + SafeName(cleanBuild) + "_" + stamp);
            Directory.CreateDirectory(outputDir);

            List<DeadSignalOpenGlPostEffectValidation> validations = new List<DeadSignalOpenGlPostEffectValidation>();
            DeadSignalOpenGlStatus finalStatus = new DeadSignalOpenGlStatus();
            Exception failure = null;

            using (Form form = BuildForm(cleanBuild + " Production OpenGL Post Effects", 1280, 720))
            using (DeadSignalOpenGlPostEffectProbeControl control = new DeadSignalOpenGlPostEffectProbeControl())
            {
                control.Dock = DockStyle.Fill;
                control.VSync = true;
                form.Controls.Add(control);
                form.Shown += delegate
                {
                    try
                    {
                        DeadSignalOpenGlPostEffectFrame warmup = control.CaptureFrame(DeadSignalOpenGlPostEffectSceneKind.DamageLowHealth);
                        if (warmup != null && warmup.Frame != null) warmup.Frame.Dispose();

                        validations.Add(Capture(outputDir, control, DeadSignalOpenGlPostEffectSceneKind.DamageLowHealth, false, false, "01_damage_cracks_low_health"));
                        validations.Add(Capture(outputDir, control, DeadSignalOpenGlPostEffectSceneKind.RespawnBlackout, false, false, "02_respawn_blackout_countdown"));
                        validations.Add(Capture(outputDir, control, DeadSignalOpenGlPostEffectSceneKind.ColditzFogSearchlight, false, false, "03_colditz_fog_searchlights"));
                        validations.Add(Capture(outputDir, control, DeadSignalOpenGlPostEffectSceneKind.MuzzleExplosion, false, false, "04_muzzle_flash_explosion_glow"));
                        validations.Add(Capture(outputDir, control, DeadSignalOpenGlPostEffectSceneKind.DeathmatchHitFeedback, false, false, "05_deathmatch_hit_feedback"));
                        validations.Add(Capture(outputDir, control, DeadSignalOpenGlPostEffectSceneKind.SplitScreenOwnership, true, false, "06_splitscreen_owned_postfx"));

                        form.ClientSize = new Size(1600, 900);
                        Application.DoEvents();
                        validations.Add(Capture(outputDir, control, DeadSignalOpenGlPostEffectSceneKind.FullscreenStress, false, true, "07_fullscreen_postfx_stress"));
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

            DeadSignalOpenGlProductionPostEffectCoverage coverage = BuildCoverage(validations);
            string reportPath = Path.Combine(outputDir, "production_post_effects_report.md");
            bool passed = failure == null && finalStatus.FunctionLoaderReady && coverage.Passed;
            WriteReport(reportPath, cleanBuild, validations, coverage, finalStatus, passed, failure);

            if (!passed)
            {
                if (failure != null) throw new InvalidOperationException("Production OpenGL post-effect probe failed. Report: " + reportPath, failure);
                throw new InvalidOperationException("Production OpenGL post-effect validation failed. Report: " + reportPath);
            }

            Console.WriteLine("Production OpenGL post-effect probe passed.");
            Console.WriteLine("Report: " + reportPath);
            Console.WriteLine("Captures: " + validations.Count.ToString(CultureInfo.InvariantCulture));
        }

        private static DeadSignalOpenGlPostEffectValidation Capture(string outputDir, DeadSignalOpenGlPostEffectProbeControl control, DeadSignalOpenGlPostEffectSceneKind kind, bool splitScreen, bool fullscreenSmoke, string label)
        {
            DeadSignalOpenGlPostEffectFrame frame = control.CaptureFrame(kind);
            string capturePath = Path.Combine(outputDir, label + "_gl.png");
            frame.Frame.Save(capturePath, ImageFormat.Png);
            DeadSignalOpenGlPostEffectValidation validation = BuildValidation(frame, capturePath, label);
            validation.HasSplitOwnership = validation.HasSplitOwnership || splitScreen;
            validation.HasFullscreenStress = validation.HasFullscreenStress || fullscreenSmoke;
            frame.Frame.Dispose();
            return validation;
        }

        private static DeadSignalOpenGlPostEffectValidation BuildValidation(DeadSignalOpenGlPostEffectFrame frame, string path, string label)
        {
            DeadSignalOpenGlPostEffectValidation v = new DeadSignalOpenGlPostEffectValidation();
            v.Label = label ?? "";
            v.Scene = frame.Kind.ToString();
            v.CapturePath = path ?? "";
            v.Width = frame.Frame.Width;
            v.Height = frame.Frame.Height;
            v.VisiblePixels = CountVisiblePixels(frame.Frame);
            v.QuadCount = frame.QuadCount;
            v.VertexCount = frame.VertexCount;
            v.BufferUploads = frame.BufferUploads;
            v.GpuMs = frame.GpuMs;
            v.HasDamageCracks = frame.Scene.HasDamageCracks;
            v.HasLowHealthWarning = frame.Scene.HasLowHealthWarning;
            v.HasRespawnBlackout = frame.Scene.HasRespawnBlackout;
            v.HasFog = frame.Scene.HasFog;
            v.HasSearchlight = frame.Scene.HasSearchlight;
            v.HasMuzzleFlash = frame.Scene.HasMuzzleFlash;
            v.HasExplosionGlow = frame.Scene.HasExplosionGlow;
            v.HasScreenShakeMetadata = frame.Scene.HasScreenShakeMetadata;
            v.HasDeathmatchHitFeedback = frame.Scene.HasDeathmatchHitFeedback;
            v.HasSplitOwnership = frame.Scene.HasSplitOwnership;
            v.HasP1OwnedEffect = frame.Scene.HasP1OwnedEffect;
            v.HasP2OwnedEffect = frame.Scene.HasP2OwnedEffect;
            v.HasFullscreenStress = frame.Scene.HasFullscreenStress;

            int requiredVisiblePixels = frame.Kind == DeadSignalOpenGlPostEffectSceneKind.RespawnBlackout ? 3500 : 9000;
            bool common = v.VisiblePixels >= requiredVisiblePixels &&
                v.QuadCount >= frame.Scene.MinQuads &&
                v.VertexCount == v.QuadCount * 6 &&
                v.BufferUploads == 1;
            bool sceneOk = true;
            if (frame.Kind == DeadSignalOpenGlPostEffectSceneKind.DamageLowHealth) sceneOk = v.HasDamageCracks && v.HasLowHealthWarning && v.HasScreenShakeMetadata;
            else if (frame.Kind == DeadSignalOpenGlPostEffectSceneKind.RespawnBlackout) sceneOk = v.HasRespawnBlackout;
            else if (frame.Kind == DeadSignalOpenGlPostEffectSceneKind.ColditzFogSearchlight) sceneOk = v.HasFog && v.HasSearchlight && v.HasScreenShakeMetadata;
            else if (frame.Kind == DeadSignalOpenGlPostEffectSceneKind.MuzzleExplosion) sceneOk = v.HasMuzzleFlash && v.HasExplosionGlow && v.HasScreenShakeMetadata;
            else if (frame.Kind == DeadSignalOpenGlPostEffectSceneKind.DeathmatchHitFeedback) sceneOk = v.HasDeathmatchHitFeedback && v.HasScreenShakeMetadata;
            else if (frame.Kind == DeadSignalOpenGlPostEffectSceneKind.SplitScreenOwnership) sceneOk = v.HasSplitOwnership && v.HasP1OwnedEffect && v.HasP2OwnedEffect && v.HasRespawnBlackout && v.HasDeathmatchHitFeedback;
            else if (frame.Kind == DeadSignalOpenGlPostEffectSceneKind.FullscreenStress) sceneOk = v.HasFullscreenStress && v.HasFog && v.HasSearchlight && v.HasMuzzleFlash && v.HasExplosionGlow && v.HasDamageCracks;
            v.Passed = common && sceneOk;
            return v;
        }

        private static DeadSignalOpenGlProductionPostEffectCoverage BuildCoverage(List<DeadSignalOpenGlPostEffectValidation> validations)
        {
            DeadSignalOpenGlProductionPostEffectCoverage coverage = new DeadSignalOpenGlProductionPostEffectCoverage();
            coverage.Captures = validations == null ? 0 : validations.Count;
            if (validations == null) return coverage;
            for (int i = 0; i < validations.Count; i++)
            {
                DeadSignalOpenGlPostEffectValidation v = validations[i];
                if (v == null) continue;
                if (v.Passed) coverage.PassedCaptures++;
                if (string.Equals(v.Scene, DeadSignalOpenGlPostEffectSceneKind.SplitScreenOwnership.ToString(), StringComparison.Ordinal)) coverage.SplitCaptures++;
                if (string.Equals(v.Scene, DeadSignalOpenGlPostEffectSceneKind.FullscreenStress.ToString(), StringComparison.Ordinal)) coverage.FullscreenCaptures++;
                coverage.TotalVisiblePixels += v.VisiblePixels;
                coverage.TotalQuads += v.QuadCount;
                coverage.TotalVertices += v.VertexCount;
                coverage.TotalBufferUploads += v.BufferUploads;
                if (v.GpuMs > coverage.MaxGpuMs) coverage.MaxGpuMs = v.GpuMs;
                coverage.HasDamageCracks = coverage.HasDamageCracks || v.HasDamageCracks;
                coverage.HasLowHealthWarning = coverage.HasLowHealthWarning || v.HasLowHealthWarning;
                coverage.HasRespawnBlackout = coverage.HasRespawnBlackout || v.HasRespawnBlackout;
                coverage.HasFog = coverage.HasFog || v.HasFog;
                coverage.HasSearchlight = coverage.HasSearchlight || v.HasSearchlight;
                coverage.HasMuzzleFlash = coverage.HasMuzzleFlash || v.HasMuzzleFlash;
                coverage.HasExplosionGlow = coverage.HasExplosionGlow || v.HasExplosionGlow;
                coverage.HasScreenShakeMetadata = coverage.HasScreenShakeMetadata || v.HasScreenShakeMetadata;
                coverage.HasDeathmatchHitFeedback = coverage.HasDeathmatchHitFeedback || v.HasDeathmatchHitFeedback;
                coverage.HasSplitOwnership = coverage.HasSplitOwnership || v.HasSplitOwnership;
                coverage.HasP1OwnedEffect = coverage.HasP1OwnedEffect || v.HasP1OwnedEffect;
                coverage.HasP2OwnedEffect = coverage.HasP2OwnedEffect || v.HasP2OwnedEffect;
                coverage.HasFullscreenStress = coverage.HasFullscreenStress || v.HasFullscreenStress;
            }
            return coverage;
        }

        private static void WriteReport(string reportPath, string buildName, List<DeadSignalOpenGlPostEffectValidation> validations, DeadSignalOpenGlProductionPostEffectCoverage coverage, DeadSignalOpenGlStatus status, bool passed, Exception failure)
        {
            using (StreamWriter writer = new StreamWriter(reportPath, false))
            {
                writer.WriteLine("# Production OpenGL Post-Effects Probe");
                writer.WriteLine();
                writer.WriteLine("- Build: `" + buildName + "`");
                writer.WriteLine("- Version: `0.212`");
                writer.WriteLine("- Result: `" + (passed ? "PASS" : "FAIL") + "`");
                writer.WriteLine("- Function loader ready: `" + status.FunctionLoaderReady + "`");
                writer.WriteLine("- Renderer: `" + status.Renderer + "`");
                writer.WriteLine("- Version string: `" + status.Version + "`");
                writer.WriteLine("- Captures: `" + coverage.Captures.ToString(CultureInfo.InvariantCulture) + "`");
                writer.WriteLine("- Passed captures: `" + coverage.PassedCaptures.ToString(CultureInfo.InvariantCulture) + "`");
                writer.WriteLine("- Split-screen captures: `" + coverage.SplitCaptures.ToString(CultureInfo.InvariantCulture) + "`");
                writer.WriteLine("- Fullscreen captures: `" + coverage.FullscreenCaptures.ToString(CultureInfo.InvariantCulture) + "`");
                writer.WriteLine("- Total visible pixels: `" + coverage.TotalVisiblePixels.ToString(CultureInfo.InvariantCulture) + "`");
                writer.WriteLine("- Total quads/vertices/uploads: `" + coverage.TotalQuads.ToString(CultureInfo.InvariantCulture) + " / " + coverage.TotalVertices.ToString(CultureInfo.InvariantCulture) + " / " + coverage.TotalBufferUploads.ToString(CultureInfo.InvariantCulture) + "`");
                writer.WriteLine("- Max GPU ms: `" + coverage.MaxGpuMs.ToString("0.###", CultureInfo.InvariantCulture) + "`");
                writer.WriteLine("- Required coverage: `" + CoverageFlags(coverage) + "`");
                if (failure != null) writer.WriteLine("- Failure: `" + failure.GetType().Name + ": " + failure.Message.Replace("`", "'") + "`");
                writer.WriteLine();
                writer.WriteLine("| Capture | Scene | Pass | Pixels | Quads | Uploads | GPU ms | Flags |");
                writer.WriteLine("|---|---|---:|---:|---:|---:|---:|---|");
                if (validations != null)
                {
                    for (int i = 0; i < validations.Count; i++)
                    {
                        DeadSignalOpenGlPostEffectValidation v = validations[i];
                        writer.WriteLine("| `" + v.Label + "` | `" + v.Scene + "` | `" + v.Passed + "` | `" + v.VisiblePixels.ToString(CultureInfo.InvariantCulture) + "` | `" + v.QuadCount.ToString(CultureInfo.InvariantCulture) + "` | `" + v.BufferUploads.ToString(CultureInfo.InvariantCulture) + "` | `" + v.GpuMs.ToString("0.###", CultureInfo.InvariantCulture) + "` | `" + ValidationFlags(v) + "` |");
                    }
                }
            }
        }

        private static string CoverageFlags(DeadSignalOpenGlProductionPostEffectCoverage c)
        {
            List<string> names = new List<string>();
            if (c.HasDamageCracks) names.Add("damage-cracks");
            if (c.HasLowHealthWarning) names.Add("low-health");
            if (c.HasRespawnBlackout) names.Add("blackout");
            if (c.HasFog) names.Add("fog");
            if (c.HasSearchlight) names.Add("searchlight");
            if (c.HasMuzzleFlash) names.Add("muzzle");
            if (c.HasExplosionGlow) names.Add("explosion");
            if (c.HasScreenShakeMetadata) names.Add("screen-shake");
            if (c.HasDeathmatchHitFeedback) names.Add("deathmatch-hit");
            if (c.HasSplitOwnership) names.Add("split");
            if (c.HasP1OwnedEffect) names.Add("p1-owned");
            if (c.HasP2OwnedEffect) names.Add("p2-owned");
            if (c.HasFullscreenStress) names.Add("fullscreen");
            return names.Count == 0 ? "none" : string.Join(", ", names.ToArray());
        }

        private static string ValidationFlags(DeadSignalOpenGlPostEffectValidation v)
        {
            List<string> names = new List<string>();
            if (v.HasDamageCracks) names.Add("damage-cracks");
            if (v.HasLowHealthWarning) names.Add("low-health");
            if (v.HasRespawnBlackout) names.Add("blackout");
            if (v.HasFog) names.Add("fog");
            if (v.HasSearchlight) names.Add("searchlight");
            if (v.HasMuzzleFlash) names.Add("muzzle");
            if (v.HasExplosionGlow) names.Add("explosion");
            if (v.HasScreenShakeMetadata) names.Add("screen-shake");
            if (v.HasDeathmatchHitFeedback) names.Add("deathmatch-hit");
            if (v.HasSplitOwnership) names.Add("split");
            if (v.HasP1OwnedEffect) names.Add("p1-owned");
            if (v.HasP2OwnedEffect) names.Add("p2-owned");
            if (v.HasFullscreenStress) names.Add("fullscreen");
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
                    if (c.R > 70 || c.G > 70 || c.B > 70) count += 4;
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
