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
    internal sealed class DeadSignalOpenGlBillboardQuadStats
    {
        public int BackgroundQuads;
        public int WallQuads;
        public int SpriteQuads;
        public int MarkerQuads;
        public int MissingSprites;
        public bool SortOrderOk = true;
    }

    internal sealed class DeadSignalOpenGlBillboardFrame : IDisposable
    {
        public readonly Bitmap Frame;
        public readonly GpuBillboardScene Scene;
        public readonly DeadSignalOpenGlBillboardQuadStats Stats;
        public readonly int TextureId;
        public readonly int ProgramId;
        public readonly int VertexBufferId;
        public readonly int QuadCount;
        public readonly int VertexCount;
        public readonly int BufferUploads;
        public readonly int SourceFrameCount;
        public readonly int UnsafeSourceFrames;
        public readonly int CardSkinChangedPixels;
        public readonly int CardSkinLeakPixels;

        public bool CropSafetyOk { get { return SourceFrameCount > 0 && UnsafeSourceFrames == 0; } }
        public bool CardSkinMaskOk { get { return CardSkinChangedPixels >= 12 && CardSkinLeakPixels == 0; } }

        public DeadSignalOpenGlBillboardFrame(Bitmap frame, GpuBillboardScene scene, DeadSignalOpenGlBillboardQuadStats stats, int textureId, int programId, int vertexBufferId, int quadCount, int vertexCount, int bufferUploads, int sourceFrameCount, int unsafeSourceFrames, int cardSkinChangedPixels, int cardSkinLeakPixels)
        {
            Frame = frame;
            Scene = scene;
            Stats = stats;
            TextureId = textureId;
            ProgramId = programId;
            VertexBufferId = vertexBufferId;
            QuadCount = quadCount;
            VertexCount = vertexCount;
            BufferUploads = bufferUploads;
            SourceFrameCount = sourceFrameCount;
            UnsafeSourceFrames = unsafeSourceFrames;
            CardSkinChangedPixels = cardSkinChangedPixels;
            CardSkinLeakPixels = cardSkinLeakPixels;
        }

        public void Dispose()
        {
            if (Frame != null) Frame.Dispose();
        }
    }

    internal sealed class DeadSignalOpenGlBillboardPassControl : Control
    {
        private const int AtlasSize = 512;
        private List<GpuSpriteSource> spriteSources;
        private Dictionary<string, GpuSpriteSource> spriteByKey;
        private Bitmap uploadAtlas;
        private RectangleF whiteSource = RectangleF.Empty;
        private DeadSignalOpenGlContext context;
        private DeadSignalOpenGlTexture texture;
        private DeadSignalOpenGlWallBatchRenderer renderer;
        private int sourceFrameCount;
        private int unsafeSourceFrames;
        private int cardSkinChangedPixels;
        private int cardSkinLeakPixels;

        public bool VSync = true;
        public string Error = "";

        public DeadSignalOpenGlBillboardPassControl()
        {
            SetStyle(ControlStyles.Opaque | ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint, true);
            BackColor = Color.Black;
            TabStop = false;
            BuildSpriteAtlas();
        }

        public DeadSignalOpenGlStatus Status
        {
            get { return context != null ? context.Status : new DeadSignalOpenGlStatus(); }
        }

        public Bitmap SaveAtlasCopy()
        {
            return uploadAtlas == null ? null : new Bitmap(uploadAtlas);
        }

        public DeadSignalOpenGlBillboardFrame CaptureFrame(NativeContent content, bool colditz, bool split)
        {
            if (IsDisposed) throw new ObjectDisposedException(GetType().Name);
            if (!IsHandleCreated) CreateControl();
            if (context == null) context = new DeadSignalOpenGlContext(this);
            DeadSignalOpenGlBillboardFrame frame = null;
            string renderError;
            bool ok = context.Render(Color.FromArgb(3, 5, 9), VSync, delegate(DeadSignalOpenGlFunctionLoader loader, int width, int height)
            {
                if (texture == null)
                {
                    texture = new DeadSignalOpenGlTexture(loader, uploadAtlas, "billboardAtlas+white");
                }
                if (renderer == null)
                {
                    renderer = new DeadSignalOpenGlWallBatchRenderer(loader);
                }

                GpuBillboardScene scene = GpuBillboardScene.Create(content, width, height, colditz, split);
                DeadSignalOpenGlBillboardQuadStats stats;
                List<DeadSignalOpenGlWallQuad> quads = BuildQuads(scene, out stats);
                renderer.RenderBatch(texture, quads, width, height);
                Bitmap bitmap = renderer.ReadFrame(width, height);
                frame = new DeadSignalOpenGlBillboardFrame(bitmap, scene, stats, texture.Id, renderer.ProgramId, renderer.VertexBufferId, renderer.LastQuadCount, renderer.LastVertexCount, renderer.LastFrameBufferUploads, sourceFrameCount, unsafeSourceFrames, cardSkinChangedPixels, cardSkinLeakPixels);
            }, out renderError);
            Error = renderError;
            if (!ok) throw new InvalidOperationException("OpenGL billboard pass render failed: " + renderError);
            if (frame == null || frame.Frame == null) throw new InvalidOperationException("OpenGL billboard pass did not produce a frame.");
            return frame;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
        }

        protected override void Dispose(bool disposing)
        {
            ReleaseContext();
            if (disposing)
            {
                if (uploadAtlas != null)
                {
                    uploadAtlas.Dispose();
                    uploadAtlas = null;
                }
                if (spriteSources != null)
                {
                    for (int i = 0; i < spriteSources.Count; i++) spriteSources[i].Dispose();
                    spriteSources = null;
                }
            }
            base.Dispose(disposing);
        }

        private void ReleaseContext()
        {
            if (context != null && (renderer != null || texture != null))
            {
                string cleanupError;
                context.RunWithCurrent(delegate(DeadSignalOpenGlFunctionLoader loader)
                {
                    if (renderer != null)
                    {
                        renderer.Dispose();
                        renderer = null;
                    }
                    if (texture != null)
                    {
                        texture.Dispose();
                        texture = null;
                    }
                }, out cleanupError);
            }
            if (context != null)
            {
                context.Dispose();
                context = null;
            }
        }

        private List<DeadSignalOpenGlWallQuad> BuildQuads(GpuBillboardScene scene, out DeadSignalOpenGlBillboardQuadStats stats)
        {
            stats = new DeadSignalOpenGlBillboardQuadStats();
            List<DeadSignalOpenGlWallQuad> quads = new List<DeadSignalOpenGlWallQuad>(Math.Max(256, scene.VisibleItems.Count + 700));
            for (int i = 0; i < scene.WallScenes.Count && i < scene.Viewports.Count; i++)
            {
                GpuBillboardViewport viewport = scene.Viewports[i];
                GpuWallScene wallScene = scene.WallScenes[i];
                AddViewportBackground(quads, scene, viewport, wallScene, stats);
                AddWallDepthQuads(quads, scene, viewport, wallScene, stats);
            }

            List<GpuBillboardItem> items = new List<GpuBillboardItem>(scene.VisibleItems);
            items.Sort(delegate(GpuBillboardItem a, GpuBillboardItem b) { return b.Depth.CompareTo(a.Depth); });
            double previousDepth = double.MaxValue;
            for (int i = 0; i < items.Count; i++)
            {
                GpuBillboardItem item = items[i];
                if (item.Depth > previousDepth + 0.0001) stats.SortOrderOk = false;
                previousDepth = item.Depth;
                AddBillboardQuad(quads, item, stats);
            }
            AddHitMarkerQuads(quads, scene, stats);
            AddProbeOverlayQuads(quads, scene, stats);
            return quads;
        }

        private void AddViewportBackground(List<DeadSignalOpenGlWallQuad> quads, GpuBillboardScene scene, GpuBillboardViewport viewport, GpuWallScene wallScene, DeadSignalOpenGlBillboardQuadStats stats)
        {
            Color skyTop = scene.MapId == "colditz" ? Color.FromArgb(255, 28, 35, 52) : Color.FromArgb(255, 13, 18, 24);
            Color skyBottom = scene.MapId == "colditz" ? Color.FromArgb(255, 6, 8, 12) : Color.FromArgb(255, 3, 5, 8);
            Color floorTop = scene.MapId == "colditz" ? Color.FromArgb(255, 38, 34, 28) : Color.FromArgb(255, 18, 21, 20);
            Color floorBottom = scene.MapId == "colditz" ? Color.FromArgb(255, 4, 4, 4) : Color.FromArgb(255, 3, 3, 3);
            int horizon = Math.Max(viewport.Y + 1, Math.Min(viewport.Y + viewport.Height - 1, viewport.Y + wallScene.Horizon));
            quads.Add(new DeadSignalOpenGlWallQuad(new RectangleF(viewport.X, viewport.Y, viewport.Width, Math.Max(1, horizon - viewport.Y)), whiteSource, skyTop, skyTop, skyBottom, skyBottom));
            quads.Add(new DeadSignalOpenGlWallQuad(new RectangleF(viewport.X, horizon, viewport.Width, Math.Max(1, viewport.Y + viewport.Height - horizon)), whiteSource, floorTop, floorTop, floorBottom, floorBottom));
            stats.BackgroundQuads += 2;
        }

        private void AddWallDepthQuads(List<DeadSignalOpenGlWallQuad> quads, GpuBillboardScene scene, GpuBillboardViewport viewport, GpuWallScene wallScene, DeadSignalOpenGlBillboardQuadStats stats)
        {
            for (int i = 0; i < wallScene.Slices.Count; i++)
            {
                GpuWallSlice slice = wallScene.Slices[i];
                float shade = (float)Math.Max(0.18, Math.Min(1.0, slice.Shade));
                Color c = scene.MapId == "colditz"
                    ? Color.FromArgb(255, Clamp255((int)(128 * shade)), Clamp255((int)(117 * shade)), Clamp255((int)(96 * shade)))
                    : Color.FromArgb(255, Clamp255((int)(84 * shade)), Clamp255((int)(88 * shade)), Clamp255((int)(80 * shade)));
                quads.Add(new DeadSignalOpenGlWallQuad(new RectangleF(viewport.X + slice.X, viewport.Y + slice.Y, slice.Width, slice.Height), whiteSource, c));
                stats.WallQuads++;
            }
        }

        private void AddBillboardQuad(List<DeadSignalOpenGlWallQuad> quads, GpuBillboardItem item, DeadSignalOpenGlBillboardQuadStats stats)
        {
            GpuSpriteSource source;
            if (!spriteByKey.TryGetValue(item.SpriteKey, out source) || source == null || source.AtlasRect.Width <= 0 || source.AtlasRect.Height <= 0)
            {
                stats.MissingSprites++;
                return;
            }
            Rectangle r = source.AtlasRect;
            RectangleF src = new RectangleF(r.X + 0.5f, r.Y + 0.5f, Math.Max(1, r.Width - 1), Math.Max(1, r.Height - 1));
            int shade = Clamp255((int)Math.Round(255.0 * Math.Max(0.30, Math.Min(1.12, item.Shade))));
            int alpha = Clamp255((int)Math.Round(255.0 * Math.Max(0.0, Math.Min(1.0, item.Alpha))));
            Color color = Color.FromArgb(alpha, shade, shade, shade);
            quads.Add(new DeadSignalOpenGlWallQuad(item.Bounds, src, color));
            stats.SpriteQuads++;
        }

        private void AddHitMarkerQuads(List<DeadSignalOpenGlWallQuad> quads, GpuBillboardScene scene, DeadSignalOpenGlBillboardQuadStats stats)
        {
            for (int i = 0; i < scene.HitMarkers.Count; i++)
            {
                GpuBillboardHitMarker marker = scene.HitMarkers[i];
                float x = marker.X;
                float y = marker.Y;
                float s = marker.Size;
                Color c = Color.FromArgb(255, marker.Color.R, marker.Color.G, marker.Color.B);
                quads.Add(new DeadSignalOpenGlWallQuad(new RectangleF(x - s, y - 2f, s * 2f, 4f), whiteSource, c));
                quads.Add(new DeadSignalOpenGlWallQuad(new RectangleF(x - 2f, y - s, 4f, s * 2f), whiteSource, c));
                stats.MarkerQuads += 2;
            }
        }

        private void AddProbeOverlayQuads(List<DeadSignalOpenGlWallQuad> quads, GpuBillboardScene scene, DeadSignalOpenGlBillboardQuadStats stats)
        {
            Color gold = Color.FromArgb(255, 242, 196, 74);
            quads.Add(new DeadSignalOpenGlWallQuad(new RectangleF(16, 16, Math.Min(210, Width - 32), 5), whiteSource, gold));
            quads.Add(new DeadSignalOpenGlWallQuad(new RectangleF(16, 27, Math.Min(132, Width - 32), 5), whiteSource, gold));
            stats.MarkerQuads += 2;
            if (scene.Split)
            {
                quads.Add(new DeadSignalOpenGlWallQuad(new RectangleF(Width / 2 - 2, 0, 4, Height), whiteSource, Color.FromArgb(255, 235, 184, 78)));
                stats.MarkerQuads++;
            }
        }

        private void BuildSpriteAtlas()
        {
            spriteSources = new List<GpuSpriteSource>();
            spriteByKey = new Dictionary<string, GpuSpriteSource>(StringComparer.OrdinalIgnoreCase);
            sourceFrameCount = 0;
            unsafeSourceFrames = 0;
            cardSkinChangedPixels = 0;
            cardSkinLeakPixels = 0;
            AddSprite("zombie_front", "zombie_variant_sheet_v3_red_eye.png", 13, 4, 0, 0, 128);
            AddSprite("zombie_far", "zombie_variant_sheet_v3_red_eye.png", 13, 4, 1, 0, 128);
            AddSprite("zombie_corpse", "zombie_corpse_sheet.png", 3, 1, 0, 0, 128);
            AddSprite("soldier_front", "colditz_guard_variant_sheet_v2_ai.png", 8, 3, 0, 0, 128);
            AddSprite("soldier_attack", "colditz_guard_attack_sheet_v2_ai.png", 8, 3, 2, 0, 128);
            AddSprite("soldier_corpse", "colditz_guard_corpse_sheet.png", 3, 1, 1, 0, 128);
            AddSprite("player_base", "player_weapon_character_sheet_v8_ai_directional.png", 72, 3, 0, 1, 128);
            AddGeneratedPlayerSkinSprite("player_pink", "player_weapon_character_sheet_v8_ai_directional.png", 72, 3, 0, 1, 128, false);
            AddGeneratedPlayerSkinSprite("player_red", "player_weapon_character_sheet_v8_ai_directional.png", 72, 3, 0, 1, 128, true);
            AddSprite("pickup", "pickup_texture_sheet.png", 6, 2, 0, 0, 96);
            AddSprite("dropped_weapon", "third_person_weapon_sheet.png", 3, 1, 0, 0, 128);
            AddSprite("wallbuy", "wall_buy_sheet.png", 5, 1, 0, 0, 128);
            AddSprite("colditz_wallbuy", "colditz_wall_buy_sheet.png", 6, 1, 2, 0, 128);
            AddSprite("impact", "impact_effect_sheet.png", 5, 4, 1, 0, 96);
            if (spriteSources.Count == 0) spriteSources.Add(GpuSpriteSource.CreateGeneratedAlphaTest());
            GpuSpriteAtlasBuilder.BuildAtlas(spriteSources);
            using (Bitmap baseAtlas = GpuSpriteAtlasBuilder.ComposeAtlas(spriteSources, AtlasSize, AtlasSize))
            {
                uploadAtlas = new Bitmap(AtlasSize, AtlasSize + 4, PixelFormat.Format32bppArgb);
                using (Graphics g = Graphics.FromImage(uploadAtlas))
                {
                    g.CompositingMode = CompositingMode.SourceCopy;
                    g.Clear(Color.Transparent);
                    g.DrawImageUnscaled(baseAtlas, 0, 0);
                    using (Brush white = new SolidBrush(Color.White))
                    {
                        g.FillRectangle(white, 0, AtlasSize, 4, 4);
                    }
                }
            }
            whiteSource = new RectangleF(0f, AtlasSize, 4f, 4f);
        }

        private void AddSprite(string key, string file, int cols, int rows, int col, int row, int maxSize)
        {
            string path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "assets", file);
            if (!File.Exists(path)) return;
            try
            {
                using (Bitmap source = new Bitmap(path))
                {
                    sourceFrameCount++;
                    if (!ExactSheetFrameAvailable(source, cols, rows, col, row)) unsafeSourceFrames++;
                    int fw = Math.Max(1, source.Width / Math.Max(1, cols));
                    int fh = Math.Max(1, source.Height / Math.Max(1, rows));
                    Rectangle src = new Rectangle(Math.Max(0, Math.Min(source.Width - 1, col * fw)), Math.Max(0, Math.Min(source.Height - 1, row * fh)), Math.Min(fw, source.Width - col * fw), Math.Min(fh, source.Height - row * fh));
                    Bitmap frame = new Bitmap(src.Width, src.Height, PixelFormat.Format32bppPArgb);
                    using (Graphics g = Graphics.FromImage(frame))
                    {
                        g.Clear(Color.Transparent);
                        g.InterpolationMode = InterpolationMode.NearestNeighbor;
                        g.DrawImage(source, new Rectangle(0, 0, frame.Width, frame.Height), src, GraphicsUnit.Pixel);
                    }
                    ClearEdgeBackground(frame);
                    Bitmap fitted = FitToMax(frame, maxSize);
                    frame.Dispose();
                    GpuSpriteSource sprite = new GpuSpriteSource(key, "assets/" + file + "#" + col.ToString(CultureInfo.InvariantCulture) + "," + row.ToString(CultureInfo.InvariantCulture), fitted, false);
                    spriteSources.Add(sprite);
                    spriteByKey[key] = sprite;
                }
            }
            catch
            {
            }
        }

        private void AddGeneratedPlayerSkinSprite(string key, string file, int cols, int rows, int col, int row, int maxSize, bool redSkin)
        {
            string path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "assets", file);
            if (!File.Exists(path)) return;
            try
            {
                using (Bitmap source = new Bitmap(path))
                {
                    sourceFrameCount++;
                    if (!ExactSheetFrameAvailable(source, cols, rows, col, row)) unsafeSourceFrames++;
                    int fw = Math.Max(1, source.Width / Math.Max(1, cols));
                    int fh = Math.Max(1, source.Height / Math.Max(1, rows));
                    Rectangle src = new Rectangle(Math.Max(0, Math.Min(source.Width - 1, col * fw)), Math.Max(0, Math.Min(source.Height - 1, row * fh)), Math.Min(fw, source.Width - col * fw), Math.Min(fh, source.Height - row * fh));
                    Bitmap frame = new Bitmap(src.Width, src.Height, PixelFormat.Format32bppPArgb);
                    using (Graphics g = Graphics.FromImage(frame))
                    {
                        g.Clear(Color.Transparent);
                        g.InterpolationMode = InterpolationMode.NearestNeighbor;
                        g.DrawImage(source, new Rectangle(0, 0, frame.Width, frame.Height), src, GraphicsUnit.Pixel);
                    }
                    ClearEdgeBackground(frame);
                    ApplyGeneratedCardSkin(frame, redSkin);
                    Bitmap fitted = FitToMax(frame, maxSize);
                    frame.Dispose();
                    GpuSpriteSource sprite = new GpuSpriteSource(key, "generated://card_skin/" + (redSkin ? "red" : "pink") + "#" + file + "#" + col.ToString(CultureInfo.InvariantCulture) + "," + row.ToString(CultureInfo.InvariantCulture), fitted, false);
                    spriteSources.Add(sprite);
                    spriteByKey[key] = sprite;
                }
            }
            catch
            {
            }
        }

        private static bool ExactSheetFrameAvailable(Bitmap source, int cols, int rows, int col, int row)
        {
            if (source == null || source.Width <= 0 || source.Height <= 0) return false;
            if (cols <= 0 || rows <= 0 || col < 0 || row < 0 || col >= cols || row >= rows) return false;
            return source.Width % cols == 0 && source.Height % rows == 0;
        }

        private void ApplyGeneratedCardSkin(Bitmap frame, bool redSkin)
        {
            if (frame == null || frame.Width <= 0 || frame.Height <= 0) return;
            Bitmap before = new Bitmap(frame);
            Rectangle rect = new Rectangle(0, 0, frame.Width, frame.Height);
            for (int y = rect.Top; y < rect.Bottom; y++)
            {
                for (int x = rect.Left; x < rect.Right; x++)
                {
                    Color basePixel = frame.GetPixel(x, y);
                    bool insideMask = ThirdPersonPistolWeaponSkinMask(rect, x, y, false);
                    if (!insideMask) continue;
                    if (!PistolSkinRecolorCandidate(basePixel)) continue;
                    Color tinted = TintCardPixel(basePixel, redSkin, y, rect);
                    if (tinted.ToArgb() != basePixel.ToArgb())
                    {
                        frame.SetPixel(x, y, tinted);
                        cardSkinChangedPixels++;
                    }
                }
            }

            for (int y = rect.Top; y < rect.Bottom; y++)
            {
                for (int x = rect.Left; x < rect.Right; x++)
                {
                    bool insideMask = ThirdPersonPistolWeaponSkinMask(rect, x, y, false);
                    if (!insideMask && before.GetPixel(x, y).ToArgb() != frame.GetPixel(x, y).ToArgb()) cardSkinLeakPixels++;
                }
            }
            before.Dispose();
        }

        private static bool ThirdPersonPistolWeaponSkinMask(Rectangle frame, int x, int y, bool frontFacing)
        {
            if (frame.Width <= 0 || frame.Height <= 0) return false;
            double nx = (x - frame.Left + 0.5) / frame.Width;
            double ny = (y - frame.Top + 0.5) / frame.Height;
            bool sidePistol = nx >= 0.58 && nx <= 0.99 && ny >= 0.31 && ny <= 0.74;
            bool mirroredSidePistol = nx >= 0.01 && nx <= 0.42 && ny >= 0.31 && ny <= 0.74;
            bool centeredAimedPistol = nx >= 0.39 && nx <= 0.61 && ny >= 0.32 && ny <= 0.56;
            if (frontFacing) return mirroredSidePistol || centeredAimedPistol;
            return sidePistol;
        }

        private static bool PistolSkinRecolorCandidate(Color c)
        {
            if (c.A < 24) return false;
            bool likelySkin = c.R > 105 && c.G > 48 && c.G < 165 && c.B < 125 && c.R > c.G + 22;
            bool likelyMuzzleFlash = c.R > 220 && c.G > 160 && c.B < 90;
            bool likelyChroma = c.G > 190 && c.R < 100 && c.B < 130;
            return !likelySkin && !likelyMuzzleFlash && !likelyChroma;
        }

        private static Color TintCardPixel(Color c, bool redSkin, int y, Rectangle frame)
        {
            int lum = (c.R * 30 + c.G * 59 + c.B * 11) / 100;
            double splitY = frame.Top + Math.Max(1, frame.Height) * 0.48;
            double feather = Math.Max(5.0, Math.Max(1, frame.Height) * 0.08);
            double colorMix = Clamp((splitY + feather - y) / (feather * 2.0), 0.0, 1.0);
            if (lum < 42) colorMix = Math.Min(colorMix, 0.08);
            else if (lum < 96 && y > frame.Top + frame.Height * 0.30) colorMix *= 0.12;
            else if (lum < 96) colorMix *= 0.85;
            int tr = redSkin ? Clamp255((int)(c.R * 0.16 + 215 * 0.62 + lum * 0.20)) : Clamp255((int)(c.R * 0.18 + 255 * 0.58 + lum * 0.28));
            int tg = redSkin ? Clamp255((int)(c.G * 0.12 + 24 * 0.68 + lum * 0.10)) : Clamp255((int)(c.G * 0.14 + 54 * 0.64 + lum * 0.16));
            int tb = redSkin ? Clamp255((int)(c.B * 0.12 + 30 * 0.54 + lum * 0.08)) : Clamp255((int)(c.B * 0.18 + 184 * 0.54 + lum * 0.24));
            int shine = Math.Max(0, lum - 135);
            int br = Clamp255(10 + (int)(lum * 0.18) + shine / 6);
            int bg = Clamp255(10 + (int)(lum * 0.16) + shine / 6);
            int bb = Clamp255(13 + (int)(lum * 0.18) + shine / 5);
            int nr = Clamp255((int)(br * (1.0 - colorMix) + tr * colorMix));
            int ng = Clamp255((int)(bg * (1.0 - colorMix) + tg * colorMix));
            int nb = Clamp255((int)(bb * (1.0 - colorMix) + tb * colorMix));
            return Color.FromArgb(c.A, nr, ng, nb);
        }

        private static Bitmap FitToMax(Bitmap source, int maxSize)
        {
            int max = Math.Max(32, maxSize);
            double scale = Math.Min(1.0, Math.Min((double)max / Math.Max(1, source.Width), (double)max / Math.Max(1, source.Height)));
            int w = Math.Max(1, (int)Math.Round(source.Width * scale));
            int h = Math.Max(1, (int)Math.Round(source.Height * scale));
            Bitmap result = new Bitmap(w, h, PixelFormat.Format32bppPArgb);
            using (Graphics g = Graphics.FromImage(result))
            {
                g.Clear(Color.Transparent);
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.Half;
                g.DrawImage(source, new Rectangle(0, 0, w, h));
            }
            return result;
        }

        private static void ClearEdgeBackground(Bitmap bitmap)
        {
            int width = bitmap.Width;
            int height = bitmap.Height;
            bool[] visited = new bool[width * height];
            int[] queue = new int[width * height];
            int head = 0;
            int tail = 0;
            Action<int, int> enqueue = delegate(int x, int y)
            {
                if (x < 0 || y < 0 || x >= width || y >= height) return;
                int index = y * width + x;
                if (visited[index]) return;
                Color c = bitmap.GetPixel(x, y);
                if (!IsDisposableEdgeBackground(c)) return;
                visited[index] = true;
                queue[tail++] = index;
            };
            for (int x = 0; x < width; x++)
            {
                enqueue(x, 0);
                enqueue(x, height - 1);
            }
            for (int y = 1; y < height - 1; y++)
            {
                enqueue(0, y);
                enqueue(width - 1, y);
            }
            while (head < tail)
            {
                int index = queue[head++];
                int x = index % width;
                int y = index / width;
                bitmap.SetPixel(x, y, Color.Transparent);
                enqueue(x + 1, y);
                enqueue(x - 1, y);
                enqueue(x, y + 1);
                enqueue(x, y - 1);
            }
        }

        private static bool IsDisposableEdgeBackground(Color c)
        {
            if (c.A < 20) return true;
            if (c.G > 205 && c.R < 80 && c.B < 110) return true;
            if (c.R > 232 && c.G > 232 && c.B > 224) return true;
            if (c.R < 12 && c.G < 12 && c.B < 12) return true;
            return false;
        }

        private static int Clamp255(int value)
        {
            if (value < 0) return 0;
            if (value > 255) return 255;
            return value;
        }

        private static double Clamp(double value, double min, double max)
        {
            if (value < min) return min;
            if (value > max) return max;
            return value;
        }
    }

    internal sealed class DeadSignalOpenGlBillboardValidation
    {
        public readonly string CapturePath;
        public readonly string MapId;
        public readonly bool Split;
        public readonly int TotalQuads;
        public readonly int SpriteQuads;
        public readonly int WallQuads;
        public readonly int MarkerQuads;
        public readonly int OccludedSprites;
        public readonly int VisibleWallBuys;
        public readonly int VisibleEnemies;
        public readonly int VisibleCardSkins;
        public readonly int MissingSprites;
        public readonly bool DistanceScaleOk;
        public readonly bool SortOrderOk;
        public readonly bool SplitMarkerOwnershipOk;
        public readonly int ChromaPixels;
        public readonly int WhiteBoxPixels;
        public readonly int SourceFrameCount;
        public readonly int UnsafeSourceFrames;
        public readonly int CardSkinChangedPixels;
        public readonly int CardSkinLeakPixels;
        public readonly bool CropSafetyOk;
        public readonly bool CardSkinMaskOk;
        public readonly double GlMs;
        public readonly int VertexCount;
        public readonly int BufferUploads;
        public readonly bool Passed;

        private DeadSignalOpenGlBillboardValidation(string capturePath, string mapId, bool split, int totalQuads, int spriteQuads, int wallQuads, int markerQuads, int occludedSprites, int visibleWallBuys, int visibleEnemies, int visibleCardSkins, int missingSprites, bool distanceScaleOk, bool sortOrderOk, bool splitMarkerOwnershipOk, int chromaPixels, int whiteBoxPixels, int sourceFrameCount, int unsafeSourceFrames, int cardSkinChangedPixels, int cardSkinLeakPixels, bool cropSafetyOk, bool cardSkinMaskOk, double glMs, int vertexCount, int bufferUploads, bool passed)
        {
            CapturePath = capturePath ?? "";
            MapId = mapId ?? "";
            Split = split;
            TotalQuads = totalQuads;
            SpriteQuads = spriteQuads;
            WallQuads = wallQuads;
            MarkerQuads = markerQuads;
            OccludedSprites = occludedSprites;
            VisibleWallBuys = visibleWallBuys;
            VisibleEnemies = visibleEnemies;
            VisibleCardSkins = visibleCardSkins;
            MissingSprites = missingSprites;
            DistanceScaleOk = distanceScaleOk;
            SortOrderOk = sortOrderOk;
            SplitMarkerOwnershipOk = splitMarkerOwnershipOk;
            ChromaPixels = chromaPixels;
            WhiteBoxPixels = whiteBoxPixels;
            SourceFrameCount = sourceFrameCount;
            UnsafeSourceFrames = unsafeSourceFrames;
            CardSkinChangedPixels = cardSkinChangedPixels;
            CardSkinLeakPixels = cardSkinLeakPixels;
            CropSafetyOk = cropSafetyOk;
            CardSkinMaskOk = cardSkinMaskOk;
            GlMs = glMs;
            VertexCount = vertexCount;
            BufferUploads = bufferUploads;
            Passed = passed;
        }

        public static DeadSignalOpenGlBillboardValidation FromFrame(string path, DeadSignalOpenGlBillboardFrame frame, double glMs)
        {
            int chroma = CountChromaGreen(frame.Frame);
            int whiteBoxes = CountSuspiciousWhitePixels(frame.Frame);
            bool splitOk = !frame.Scene.Split || ValidateSplitMarkers(frame.Frame);
            bool batchOk = frame.BufferUploads == 1 && frame.VertexCount == frame.QuadCount * 6;
            bool coverageOk = frame.Stats.SpriteQuads >= (frame.Scene.Split ? 16 : 8) &&
                frame.Scene.OccludedItems.Count >= (frame.Scene.Split ? 2 : 1) &&
                frame.Scene.VisibleWallBuys >= (frame.Scene.Split ? 2 : 1) &&
                frame.Scene.VisibleEnemies >= (frame.Scene.Split ? 4 : 2) &&
                frame.Scene.VisibleCardSkins >= (frame.Scene.Split ? 2 : 1);
            bool passed = coverageOk &&
                frame.Scene.DistanceScaleOk &&
                frame.Stats.MissingSprites == 0 &&
                frame.Stats.SortOrderOk &&
                chroma < 80 &&
                whiteBoxes < 220 &&
                splitOk &&
                batchOk &&
                frame.CropSafetyOk &&
                frame.CardSkinMaskOk &&
                glMs < 1200.0;
            return new DeadSignalOpenGlBillboardValidation(path, frame.Scene.MapId, frame.Scene.Split, frame.QuadCount, frame.Stats.SpriteQuads, frame.Stats.WallQuads, frame.Stats.MarkerQuads, frame.Scene.OccludedItems.Count, frame.Scene.VisibleWallBuys, frame.Scene.VisibleEnemies, frame.Scene.VisibleCardSkins, frame.Stats.MissingSprites, frame.Scene.DistanceScaleOk, frame.Stats.SortOrderOk, splitOk, chroma, whiteBoxes, frame.SourceFrameCount, frame.UnsafeSourceFrames, frame.CardSkinChangedPixels, frame.CardSkinLeakPixels, frame.CropSafetyOk, frame.CardSkinMaskOk, glMs, frame.VertexCount, frame.BufferUploads, passed);
        }

        private static int CountChromaGreen(Bitmap bitmap)
        {
            int count = 0;
            int step = Math.Max(1, Math.Min(bitmap.Width, bitmap.Height) / 220);
            for (int y = 0; y < bitmap.Height; y += step)
            {
                for (int x = 0; x < bitmap.Width; x += step)
                {
                    Color c = bitmap.GetPixel(x, y);
                    if (c.G > 218 && c.R < 74 && c.B < 96) count++;
                }
            }
            return count;
        }

        private static int CountSuspiciousWhitePixels(Bitmap bitmap)
        {
            int count = 0;
            int step = Math.Max(1, Math.Min(bitmap.Width, bitmap.Height) / 220);
            for (int y = 0; y < bitmap.Height; y += step)
            {
                for (int x = 0; x < bitmap.Width; x += step)
                {
                    Color c = bitmap.GetPixel(x, y);
                    if (c.R > 244 && c.G > 244 && c.B > 234) count++;
                }
            }
            return count;
        }

        private static bool ValidateSplitMarkers(Bitmap bitmap)
        {
            int half = bitmap.Width / 2;
            Color left = bitmap.GetPixel(Math.Max(1, half / 2), 74);
            Color right = bitmap.GetPixel(Math.Min(bitmap.Width - 2, half + (bitmap.Width - half) / 2), 74);
            bool leftGold = left.R > 185 && left.G > 130 && left.B < 120;
            bool rightCyan = right.B > 180 && right.G > 150 && right.R < 150;
            return leftGold && rightCyan;
        }
    }

    internal static class DeadSignalOpenGlBillboardPassProbe
    {
        public static void Run(string buildName)
        {
            string cleanBuild = string.IsNullOrWhiteSpace(buildName) ? "Client" : buildName.Trim();
            string root = AppDomain.CurrentDomain.BaseDirectory;
            string stamp = DateTime.UtcNow.ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture);
            string outputDir = Path.Combine(root, "diagnostics", "ogl_billboards", SafeName(cleanBuild) + "_" + stamp);
            Directory.CreateDirectory(outputDir);

            NativeContent bunker = NativeContent.Load("bunker");
            NativeContent colditz = NativeContent.Load("colditz");
            List<DeadSignalOpenGlBillboardValidation> validations = new List<DeadSignalOpenGlBillboardValidation>();
            Exception failure = null;
            DeadSignalOpenGlStatus finalStatus = new DeadSignalOpenGlStatus();

            using (Form form = new Form())
            using (DeadSignalOpenGlBillboardPassControl control = new DeadSignalOpenGlBillboardPassControl())
            {
                form.Text = cleanBuild + " OpenGL Billboard Pass Probe";
                form.StartPosition = FormStartPosition.CenterScreen;
                form.ClientSize = new Size(960, 540);
                form.BackColor = Color.Black;
                form.FormBorderStyle = FormBorderStyle.FixedSingle;
                form.MaximizeBox = false;
                form.MinimizeBox = false;
                control.Dock = DockStyle.Fill;
                control.VSync = true;
                form.Controls.Add(control);

                form.Shown += delegate
                {
                    try
                    {
                        using (Bitmap atlas = control.SaveAtlasCopy())
                        {
                            if (atlas != null) atlas.Save(Path.Combine(outputDir, "atlas.png"), ImageFormat.Png);
                        }
                        DeadSignalOpenGlBillboardFrame warmup = control.CaptureFrame(bunker, false, false);
                        if (warmup != null) warmup.Dispose();
                        validations.Add(CaptureAndValidate(outputDir, control, bunker, false, false, "bunker"));
                        validations.Add(CaptureAndValidate(outputDir, control, colditz, true, false, "colditz"));
                        form.ClientSize = new Size(1280, 720);
                        Application.DoEvents();
                        validations.Add(CaptureAndValidate(outputDir, control, bunker, false, true, "split"));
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

            string reportPath = Path.Combine(outputDir, "report.md");
            bool passed = failure == null && validations.Count == 3 && finalStatus.FunctionLoaderReady;
            for (int i = 0; i < validations.Count; i++) passed = passed && validations[i].Passed;

            using (StreamWriter writer = new StreamWriter(reportPath, false))
            {
                writer.WriteLine("# OpenGL Gameplay Billboard Pass Probe");
                writer.WriteLine();
                writer.WriteLine("Build: `" + cleanBuild + "`");
                writer.WriteLine("Date UTC: `" + DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture) + "`");
                writer.WriteLine("Result: `" + (passed ? "passed" : "failed") + "`");
                writer.WriteLine();
                writer.WriteLine("This diagnostic pass submits gameplay billboards through the custom shader/VBO OpenGL batch path. It covers enemies, players, pickups, dropped weapons, corpses, wall buys, impact sprites, hit markers, exact third-person frame cropping, generated gun-only card skins, and split-screen marker ownership. Production gameplay remains on GDI until the later parity gates are ready.");
                writer.WriteLine();
                writer.WriteLine("## Validation");
                writer.WriteLine();
                writer.WriteLine("| Capture | Map | Split | Total quads | Sprite quads | Wall quads | Marker quads | Occluded | Wall buys | Enemies | Card skins | Missing sprites | Distance scale | Sort | Split markers | Crop safety | Skin mask | Chroma | White box | GL ms | Vertices | Uploads | Result |");
                writer.WriteLine("|---|---|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---|---|---|---|---|---:|---:|---:|---:|---:|---|");
                for (int i = 0; i < validations.Count; i++) WriteValidationRow(writer, validations[i]);
                writer.WriteLine();
                writer.WriteLine("## OpenGL");
                writer.WriteLine();
                writer.WriteLine("- Renderer: `" + finalStatus.Renderer + "`");
                writer.WriteLine("- Version: `" + finalStatus.Version + "`");
                writer.WriteLine("- Function loader ready: `" + (finalStatus.FunctionLoaderReady ? "yes" : "no") + "`");
                writer.WriteLine("- Optional functions loaded: `" + finalStatus.OptionalFunctionsLoaded.ToString(CultureInfo.InvariantCulture) + "`");
                writer.WriteLine("- Optional functions missing: `" + finalStatus.OptionalFunctionsMissing.ToString(CultureInfo.InvariantCulture) + "`");
                if (!string.IsNullOrWhiteSpace(finalStatus.LastGlError)) writer.WriteLine("- Last GL error check: `" + finalStatus.LastGlError.Replace("`", "'") + "`");
                if (!string.IsNullOrWhiteSpace(finalStatus.Error)) writer.WriteLine("- Last OpenGL error: `" + finalStatus.Error.Replace("`", "'") + "`");
                if (failure != null)
                {
                    writer.WriteLine();
                    writer.WriteLine("## Failure");
                    writer.WriteLine();
                    writer.WriteLine("```");
                    writer.WriteLine(failure.ToString());
                    writer.WriteLine("```");
                }
            }

            if (!passed)
            {
                if (failure != null) throw new InvalidOperationException("OpenGL billboard pass probe failed. Report: " + reportPath, failure);
                throw new InvalidOperationException("OpenGL billboard pass validation failed. Report: " + reportPath);
            }

            Console.WriteLine("OpenGL billboard pass probe passed.");
            Console.WriteLine("Report: " + reportPath);
            Console.WriteLine("Captures: " + validations.Count.ToString(CultureInfo.InvariantCulture));
        }

        private static DeadSignalOpenGlBillboardValidation CaptureAndValidate(string outputDir, DeadSignalOpenGlBillboardPassControl control, NativeContent content, bool colditz, bool split, string label)
        {
            Stopwatch clock = Stopwatch.StartNew();
            DeadSignalOpenGlBillboardFrame frame = control.CaptureFrame(content, colditz, split);
            clock.Stop();
            string capturePath = Path.Combine(outputDir, label + "_gl.png");
            frame.Frame.Save(capturePath, ImageFormat.Png);
            DeadSignalOpenGlBillboardValidation validation = DeadSignalOpenGlBillboardValidation.FromFrame(capturePath, frame, clock.Elapsed.TotalMilliseconds);
            frame.Dispose();
            return validation;
        }

        private static void WriteValidationRow(StreamWriter writer, DeadSignalOpenGlBillboardValidation v)
        {
            writer.WriteLine("| `" + Path.GetFileName(v.CapturePath) + "` | `" + v.MapId + "` | " +
                (v.Split ? "yes" : "no") + " | " +
                v.TotalQuads.ToString(CultureInfo.InvariantCulture) + " | " +
                v.SpriteQuads.ToString(CultureInfo.InvariantCulture) + " | " +
                v.WallQuads.ToString(CultureInfo.InvariantCulture) + " | " +
                v.MarkerQuads.ToString(CultureInfo.InvariantCulture) + " | " +
                v.OccludedSprites.ToString(CultureInfo.InvariantCulture) + " | " +
                v.VisibleWallBuys.ToString(CultureInfo.InvariantCulture) + " | " +
                v.VisibleEnemies.ToString(CultureInfo.InvariantCulture) + " | " +
                v.VisibleCardSkins.ToString(CultureInfo.InvariantCulture) + " | " +
                v.MissingSprites.ToString(CultureInfo.InvariantCulture) + " | " +
                (v.DistanceScaleOk ? "pass" : "fail") + " | " +
                (v.SortOrderOk ? "pass" : "fail") + " | " +
                (v.SplitMarkerOwnershipOk ? "pass" : "n/a") + " | " +
                (v.CropSafetyOk ? "pass" : "fail " + v.UnsafeSourceFrames.ToString(CultureInfo.InvariantCulture) + "/" + v.SourceFrameCount.ToString(CultureInfo.InvariantCulture)) + " | " +
                (v.CardSkinMaskOk ? "pass" : "fail changed=" + v.CardSkinChangedPixels.ToString(CultureInfo.InvariantCulture) + " leaks=" + v.CardSkinLeakPixels.ToString(CultureInfo.InvariantCulture)) + " | " +
                v.ChromaPixels.ToString(CultureInfo.InvariantCulture) + " | " +
                v.WhiteBoxPixels.ToString(CultureInfo.InvariantCulture) + " | " +
                v.GlMs.ToString("0.00", CultureInfo.InvariantCulture) + " | " +
                v.VertexCount.ToString(CultureInfo.InvariantCulture) + " | " +
                v.BufferUploads.ToString(CultureInfo.InvariantCulture) + " | " +
                (v.Passed ? "pass" : "fail") + " |");
        }

        private static string SafeName(string value)
        {
            foreach (char c in Path.GetInvalidFileNameChars()) value = value.Replace(c, '_');
            return value.Replace(' ', '_');
        }
    }
}
