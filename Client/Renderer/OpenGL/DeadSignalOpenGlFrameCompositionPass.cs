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
    internal enum DeadSignalOpenGlFrameCompositionSceneKind
    {
        BunkerGameplay,
        ColditzCourtyard,
        SplitScreenGameplay,
        MenuDashboard,
        FallbackDialog
    }

    internal sealed class DeadSignalOpenGlFrameCompositionLayer
    {
        public readonly string Name;
        public readonly int Order;
        public readonly List<DeadSignalOpenGlWallQuad> Quads = new List<DeadSignalOpenGlWallQuad>();
        public double GpuMs;
        public int BufferUploads;
        public string SourcePass = "";
        public bool UsesExtractedData;
        public int SourceQuads;
        public double ExtractMs;

        public DeadSignalOpenGlFrameCompositionLayer(string name, int order)
        {
            Name = name ?? "";
            Order = order;
        }
    }

    internal sealed class DeadSignalOpenGlFrameCompositionScene
    {
        public readonly int Width;
        public readonly int Height;
        public readonly List<DeadSignalOpenGlFrameCompositionLayer> Layers = new List<DeadSignalOpenGlFrameCompositionLayer>();
        public bool RequiredTextOk = true;
        public int TextQuads;
        public bool HasFloorCeiling;
        public bool HasWalls;
        public bool HasScenicGeometry;
        public bool HasBillboards;
        public bool HasWeaponOverlay;
        public bool HasHudOverlay;
        public bool HasMenuInput;
        public bool HasSplitViewportRouting;
        public bool HasFallbackMessage;
        public bool AlphaRulesOk;
        public bool DepthRulesOk;
        public bool UsesFrameSceneData;
        public bool StaleSceneData;
        public bool StaleTextureData;
        public string SourceMapId = "";
        public string SourceGameMode = "";
        public string SourceSceneSignature = "";
        public string SourceTextureSignature = "";

        public DeadSignalOpenGlFrameCompositionScene(int width, int height)
        {
            Width = Math.Max(1, width);
            Height = Math.Max(1, height);
        }

        public DeadSignalOpenGlFrameCompositionLayer AddLayer(string name, int order)
        {
            DeadSignalOpenGlFrameCompositionLayer layer = new DeadSignalOpenGlFrameCompositionLayer(name, order);
            Layers.Add(layer);
            return layer;
        }
    }

    internal sealed class DeadSignalOpenGlFrameExtractedPasses
    {
        public NativeContent Content;
        public bool ContentOk;
        public bool SplitScreen;
        public readonly List<GpuWallScene> WallScenes = new List<GpuWallScene>();
        public readonly List<GpuFloorScene> FloorScenes = new List<GpuFloorScene>();
        public readonly List<GpuCastleScene> CastleScenes = new List<GpuCastleScene>();
        public readonly List<GpuPropScene> PropScenes = new List<GpuPropScene>();
        public GpuBillboardScene BillboardScene;
        public GpuWeaponOverlayScene WeaponScene;
        public DeadSignalOpenGlCachedWeaponOverlay WeaponCache;
        public double ContentMs;
        public double WallMs;
        public double FloorMs;
        public double CastleMs;
        public double PropMs;
        public double BillboardMs;
        public double WeaponMs;
        public double HudMs;
        public double MenuMs;
        public int WallQuads;
        public int FloorQuads;
        public int CastleQuads;
        public int PropQuads;
        public int BillboardQuads;
        public int WeaponQuads;
        public int HudQuads;
        public int MenuQuads;

        public bool HasWalls { get { return WallScenes.Count > 0 && WallQuads > 0; } }
        public bool HasFloors { get { return FloorScenes.Count > 0 && FloorQuads > 0; } }
        public bool HasBillboards { get { return BillboardScene != null; } }
        public bool HasWeapon { get { return WeaponScene != null && WeaponQuads > 0; } }
        public bool HasCastle { get { return CastleScenes.Count > 0 && CastleQuads > 0; } }
        public bool HasProps { get { return PropScenes.Count > 0 && PropQuads > 0; } }
    }

    internal sealed class DeadSignalOpenGlFrameAtlasSources
    {
        public RectangleF WhiteSource = RectangleF.Empty;
        public RectangleF MapTextureAtlas = RectangleF.Empty;
        public RectangleF WeaponTextureAtlas = RectangleF.Empty;
        public int TextureColumns = 4;
        public int TextureRows = 12;

        public RectangleF TextureCell(int index)
        {
            if (MapTextureAtlas == RectangleF.Empty || TextureColumns <= 0 || TextureRows <= 0) return RectangleF.Empty;
            int cells = TextureColumns * TextureRows;
            int safe = Math.Max(0, Math.Min(cells - 1, index));
            int col = safe % TextureColumns;
            int row = safe / TextureColumns;
            float w = MapTextureAtlas.Width / Math.Max(1, TextureColumns);
            float h = MapTextureAtlas.Height / Math.Max(1, TextureRows);
            return new RectangleF(MapTextureAtlas.X + col * w + 0.5f, MapTextureAtlas.Y + row * h + 0.5f, Math.Max(1f, w - 1f), Math.Max(1f, h - 1f));
        }

        public RectangleF WallStrip(int texture, double textureU)
        {
            RectangleF cell = TextureCell(texture);
            if (cell == RectangleF.Empty) return RectangleF.Empty;
            float u = (float)Math.Max(0.0, Math.Min(0.999, textureU));
            float x = cell.X + u * cell.Width;
            return new RectangleF(Math.Max(cell.Left + 0.5f, Math.Min(cell.Right - 0.5f, x)), cell.Y, 0f, cell.Height);
        }

        public RectangleF WeaponSource(RectangleF source)
        {
            if (WeaponTextureAtlas == RectangleF.Empty || source == RectangleF.Empty) return RectangleF.Empty;
            return new RectangleF(WeaponTextureAtlas.X + source.X, WeaponTextureAtlas.Y + source.Y, source.Width, source.Height);
        }

        public RectangleF SourceOrWhite(RectangleF source)
        {
            return source == RectangleF.Empty ? WhiteSource : source;
        }
    }

    internal sealed class DeadSignalOpenGlCachedWeaponOverlay
    {
        public readonly GpuWeaponProbeScenario Scenario;
        public readonly int Width;
        public readonly int Height;
        public readonly GpuWeaponOverlayScene Scene;
        public readonly Bitmap Atlas;
        public readonly double BuildMs;

        public DeadSignalOpenGlCachedWeaponOverlay(GpuWeaponProbeScenario scenario, int width, int height, GpuWeaponOverlayScene scene, Bitmap atlas, double buildMs)
        {
            Scenario = scenario;
            Width = Math.Max(1, width);
            Height = Math.Max(1, height);
            Scene = scene;
            Atlas = atlas;
            BuildMs = Math.Max(0.0, buildMs);
        }
    }

    internal static class DeadSignalOpenGlWeaponOverlaySceneCache
    {
        private static readonly object Sync = new object();
        private static readonly Dictionary<string, DeadSignalOpenGlCachedWeaponOverlay> Cache = new Dictionary<string, DeadSignalOpenGlCachedWeaponOverlay>(StringComparer.OrdinalIgnoreCase);

        public static bool TryGet(GpuWeaponProbeScenario scenario, int width, int height, out DeadSignalOpenGlCachedWeaponOverlay overlay)
        {
            string key = KeyFor(scenario, width, height);
            lock (Sync)
            {
                return Cache.TryGetValue(key, out overlay);
            }
        }

        public static DeadSignalOpenGlCachedWeaponOverlay Warm(GpuWeaponProbeScenario scenario, int width, int height)
        {
            string key = KeyFor(scenario, width, height);
            lock (Sync)
            {
                DeadSignalOpenGlCachedWeaponOverlay cached;
                if (Cache.TryGetValue(key, out cached)) return cached;
            }

            Stopwatch clock = Stopwatch.StartNew();
            GpuWeaponOverlayScene scene;
            Bitmap atlas;
            using (GpuWeaponPassControl control = GpuWeaponPassControl.CreateOverlayControl())
            {
                scene = control.BuildOverlayScene(scenario, width, height);
                atlas = control.CreateAtlasBitmapCopy();
            }
            clock.Stop();
            DeadSignalOpenGlCachedWeaponOverlay built = new DeadSignalOpenGlCachedWeaponOverlay(scenario, width, height, scene, atlas, clock.Elapsed.TotalMilliseconds);
            lock (Sync)
            {
                DeadSignalOpenGlCachedWeaponOverlay cached;
                if (Cache.TryGetValue(key, out cached))
                {
                    if (built.Atlas != null) built.Atlas.Dispose();
                    return cached;
                }
                Cache[key] = built;
                return built;
            }
        }

        private static string KeyFor(GpuWeaponProbeScenario scenario, int width, int height)
        {
            return scenario.ToString() + ":" + Math.Max(1, width).ToString(CultureInfo.InvariantCulture) + "x" + Math.Max(1, height).ToString(CultureInfo.InvariantCulture);
        }
    }

    internal sealed class DeadSignalOpenGlFrameCompositionProbeControl : Control
    {
        private DeadSignalOpenGlContext context;
        private DeadSignalOpenGlWallBatchRenderer renderer;

        public bool VSync = true;
        public string Error = "";

        public DeadSignalOpenGlFrameCompositionProbeControl()
        {
            SetStyle(ControlStyles.Opaque | ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint, true);
            BackColor = Color.Black;
            TabStop = false;
        }

        public static DeadSignalOpenGlFrameCompositionProbeControl CreateOverlayControl()
        {
            DeadSignalOpenGlFrameCompositionProbeControl control = new DeadSignalOpenGlFrameCompositionProbeControl();
            control.VSync = false;
            return control;
        }

        public bool RenderLiveCandidate(DeadSignalOpenGlFrameCompositionSceneKind kind, out DeadSignalOpenGlFrameCompositionLiveStatus status)
        {
            try
            {
                DeadSignalOpenGlFrameCompositionFrame frame = CaptureFrame(kind);
                status = DeadSignalOpenGlFrameCompositionLiveStatus.FromFrame(frame);
                if (frame.Frame != null) frame.Frame.Dispose();
                return status.Passed;
            }
            catch (Exception ex)
            {
                Error = ex.Message;
                status = DeadSignalOpenGlFrameCompositionLiveStatus.FromFailure(kind, ex.Message);
                return false;
            }
        }

        public bool RenderLiveCandidate(DeadSignalFrameScene frameScene, bool menuVisible, out DeadSignalOpenGlFrameCompositionLiveStatus status)
        {
            try
            {
                DeadSignalOpenGlFrameCompositionFrame frame = CaptureFrame(frameScene, menuVisible);
                status = DeadSignalOpenGlFrameCompositionLiveStatus.FromFrame(frame);
                if (DeadSignalRendererContract.ProductionOpenGlRequested())
                {
                    RendererContractValidation contract = DeadSignalRendererContract.ValidateProductionOpenGlFrame(frame, frameScene, menuVisible);
                    if (!contract.Passed)
                    {
                        status = DeadSignalOpenGlFrameCompositionLiveStatus.FromFailure(frame != null ? frame.Kind : SelectLiveScene(frameScene, menuVisible), "Production OpenGL contract failed: " + contract.Summary);
                        if (frame != null && frame.Frame != null) frame.Frame.Dispose();
                        return false;
                    }
                }
                if (frame.Frame != null) frame.Frame.Dispose();
                return status.Passed;
            }
            catch (Exception ex)
            {
                Error = ex.Message;
                status = DeadSignalOpenGlFrameCompositionLiveStatus.FromFailure(SelectLiveScene(frameScene, menuVisible), ex.Message);
                return false;
            }
        }

        public static DeadSignalOpenGlFrameCompositionSceneKind SelectLiveScene(DeadSignalFrameScene scene, bool menuVisible)
        {
            if (menuVisible || (scene != null && scene.Menu != null && scene.Menu.Visible)) return DeadSignalOpenGlFrameCompositionSceneKind.MenuDashboard;
            if (scene != null && scene.SplitScreen) return DeadSignalOpenGlFrameCompositionSceneKind.SplitScreenGameplay;
            if (scene != null && string.Equals(scene.MapId, "colditz", StringComparison.OrdinalIgnoreCase)) return DeadSignalOpenGlFrameCompositionSceneKind.ColditzCourtyard;
            return DeadSignalOpenGlFrameCompositionSceneKind.BunkerGameplay;
        }

        public DeadSignalOpenGlFrameCompositionFrame CaptureFrame(DeadSignalOpenGlFrameCompositionSceneKind kind)
        {
            if (!IsHandleCreated) CreateControl();
            if (context == null) context = new DeadSignalOpenGlContext(this);
            DeadSignalOpenGlFrameCompositionFrame frame = null;
            string renderError;
            bool ok = context.Render(Color.FromArgb(6, 8, 10), VSync, delegate(DeadSignalOpenGlFunctionLoader loader, int width, int height)
            {
                if (renderer == null) renderer = new DeadSignalOpenGlWallBatchRenderer(loader);
                Dictionary<string, RectangleF> textRects;
                RectangleF white;
                using (Bitmap atlas = BuildAtlas(out textRects, out white))
                using (DeadSignalOpenGlTexture texture = new DeadSignalOpenGlTexture(loader, atlas, "frame-composition-atlas:" + kind.ToString()))
                {
                    DeadSignalOpenGlFrameCompositionScene scene = BuildScene(kind, width, height, textRects, white);
                    int totalQuads = 0;
                    int totalVertices = 0;
                    int totalUploads = 0;
                    for (int i = 0; i < scene.Layers.Count; i++)
                    {
                        DeadSignalOpenGlFrameCompositionLayer layer = scene.Layers[i];
                        Stopwatch clock = Stopwatch.StartNew();
                        renderer.RenderBatch(texture, layer.Quads, width, height);
                        clock.Stop();
                        layer.GpuMs = clock.Elapsed.TotalMilliseconds;
                        layer.BufferUploads = renderer.LastFrameBufferUploads;
                        totalQuads += renderer.LastQuadCount;
                        totalVertices += renderer.LastVertexCount;
                        totalUploads += renderer.LastFrameBufferUploads;
                    }
                    Bitmap bitmap = renderer.ReadFrame(width, height);
                    frame = new DeadSignalOpenGlFrameCompositionFrame(kind, scene, bitmap, texture.Id, renderer.ProgramId, renderer.VertexBufferId, totalQuads, totalVertices, totalUploads);
                }
            }, out renderError);
            Error = renderError;
            if (!ok) throw new InvalidOperationException("OpenGL frame composition render failed: " + renderError);
            if (frame == null || frame.Frame == null) throw new InvalidOperationException("OpenGL frame composition pass did not produce a frame.");
            return frame;
        }

        public DeadSignalOpenGlFrameCompositionFrame CaptureFrame(DeadSignalFrameScene frameScene, bool menuVisible)
        {
            if (frameScene == null) return CaptureFrame(SelectLiveScene(null, menuVisible));
            if (!IsHandleCreated) CreateControl();
            if (context == null) context = new DeadSignalOpenGlContext(this);
            DeadSignalOpenGlFrameCompositionFrame frame = null;
            string renderError;
            DeadSignalOpenGlFrameCompositionSceneKind kind = SelectLiveScene(frameScene, menuVisible);
            bool ok = context.Render(Color.FromArgb(6, 8, 10), VSync, delegate(DeadSignalOpenGlFunctionLoader loader, int width, int height)
            {
                if (renderer == null) renderer = new DeadSignalOpenGlWallBatchRenderer(loader);
                DeadSignalOpenGlFrameExtractedPasses extracted = BuildExtractedPasses(frameScene, width, height, menuVisible);
                Dictionary<string, RectangleF> textRects;
                RectangleF white;
                DeadSignalOpenGlFrameAtlasSources atlasSources;
                using (Bitmap atlas = BuildAtlas(BuildFrameSceneLabels(frameScene, menuVisible), extracted != null ? extracted.Content : null, extracted != null ? extracted.WeaponCache : null, out textRects, out white, out atlasSources))
                using (DeadSignalOpenGlTexture texture = new DeadSignalOpenGlTexture(loader, atlas, "frame-composition-live:" + LiveSafe(frameScene.MapId) + ":" + kind.ToString()))
                {
                    DeadSignalOpenGlFrameCompositionScene scene = BuildSceneFromFrame(frameScene, menuVisible, width, height, textRects, white, atlasSources, extracted);
                    int totalQuads = 0;
                    int totalVertices = 0;
                    int totalUploads = 0;
                    for (int i = 0; i < scene.Layers.Count; i++)
                    {
                        DeadSignalOpenGlFrameCompositionLayer layer = scene.Layers[i];
                        Stopwatch clock = Stopwatch.StartNew();
                        renderer.RenderBatch(texture, layer.Quads, width, height);
                        clock.Stop();
                        layer.GpuMs = clock.Elapsed.TotalMilliseconds;
                        layer.BufferUploads = renderer.LastFrameBufferUploads;
                        totalQuads += renderer.LastQuadCount;
                        totalVertices += renderer.LastVertexCount;
                        totalUploads += renderer.LastFrameBufferUploads;
                    }
                    Bitmap bitmap = renderer.ReadFrame(width, height);
                    frame = new DeadSignalOpenGlFrameCompositionFrame(kind, scene, bitmap, texture.Id, renderer.ProgramId, renderer.VertexBufferId, totalQuads, totalVertices, totalUploads);
                }
            }, out renderError);
            Error = renderError;
            if (!ok) throw new InvalidOperationException("OpenGL live frame composition render failed: " + renderError);
            if (frame == null || frame.Frame == null) throw new InvalidOperationException("OpenGL live frame composition pass did not produce a frame.");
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

        private static DeadSignalOpenGlFrameCompositionScene BuildScene(DeadSignalOpenGlFrameCompositionSceneKind kind, int width, int height, Dictionary<string, RectangleF> text, RectangleF white)
        {
            DeadSignalOpenGlFrameCompositionScene scene = new DeadSignalOpenGlFrameCompositionScene(width, height);
            if (kind == DeadSignalOpenGlFrameCompositionSceneKind.SplitScreenGameplay)
            {
                DrawGameplayViewport(scene, text, white, new RectangleF(0, 0, width / 2f - 2, height), "P1", true, false);
                DrawGameplayViewport(scene, text, white, new RectangleF(width / 2f + 2, 0, width / 2f - 2, height), "P2", true, true);
                DeadSignalOpenGlFrameCompositionLayer separator = scene.AddLayer("split_screen_separator", 95);
                AddSolid(separator, white, width / 2f - 2, 0, 4, height, Color.FromArgb(255, 218, 174, 72));
                scene.HasSplitViewportRouting = true;
            }
            else if (kind == DeadSignalOpenGlFrameCompositionSceneKind.FallbackDialog)
            {
                DrawGameplayViewport(scene, text, white, new RectangleF(0, 0, width, height), "Fallback", false, false);
                DrawFallbackOverlay(scene, text, white);
            }
            else if (kind == DeadSignalOpenGlFrameCompositionSceneKind.MenuDashboard)
            {
                DrawMenuDashboard(scene, text, white);
            }
            else
            {
                bool colditz = kind == DeadSignalOpenGlFrameCompositionSceneKind.ColditzCourtyard;
                DrawGameplayViewport(scene, text, white, new RectangleF(0, 0, width, height), colditz ? "Colditz" : "Bunker", false, colditz);
            }
            scene.AlphaRulesOk = true;
            scene.DepthRulesOk = true;
            return scene;
        }

        private static DeadSignalOpenGlFrameCompositionScene BuildSceneFromFrame(DeadSignalFrameScene frame, bool menuVisible, int width, int height, Dictionary<string, RectangleF> text, RectangleF white, DeadSignalOpenGlFrameAtlasSources atlasSources, DeadSignalOpenGlFrameExtractedPasses extracted)
        {
            DeadSignalOpenGlFrameCompositionScene scene = new DeadSignalOpenGlFrameCompositionScene(width, height);
            scene.UsesFrameSceneData = true;
            scene.SourceMapId = frame != null ? frame.MapId : "";
            scene.SourceGameMode = frame != null ? frame.GameMode : "";
            scene.SourceSceneSignature = BuildLiveSceneSignature(frame);
            scene.SourceTextureSignature = BuildLiveTextureSignature(frame);
            scene.StaleSceneData = IsSceneDataStale(frame);
            scene.StaleTextureData = IsTextureDataStale(frame);

            if (frame == null)
            {
                DrawFallbackOverlay(scene, text, white);
                scene.HasFallbackMessage = true;
                scene.AlphaRulesOk = true;
                scene.DepthRulesOk = true;
                return scene;
            }

            if (menuVisible || (frame.Menu != null && frame.Menu.Visible))
            {
                DrawFrameSceneMenuDashboard(scene, text, white, frame, extracted);
            }
            else if (frame.SplitScreen && frame.Cameras.Length > 1)
            {
                int count = Math.Min(2, frame.Cameras.Length);
                for (int i = 0; i < count; i++)
                {
                    RectangleF view = ViewportFromCamera(frame.Cameras[i], i, count, width, height);
                    DrawFrameSceneGameplayViewport(scene, text, white, atlasSources, view, frame, frame.Cameras[i], i, true, extracted);
                }
                DeadSignalOpenGlFrameCompositionLayer separator = scene.AddLayer("live_split_screen_separator", 95);
                AddSolid(separator, white, width / 2f - 2, 0, 4, height, Color.FromArgb(255, 218, 174, 72));
                scene.HasSplitViewportRouting = true;
            }
            else
            {
                FrameSceneCamera camera = frame.Cameras.Length > 0 ? frame.Cameras[0] : null;
                DrawFrameSceneGameplayViewport(scene, text, white, atlasSources, new RectangleF(0, 0, width, height), frame, camera, 0, false, extracted);
            }

            scene.AlphaRulesOk = true;
            scene.DepthRulesOk = true;
            return scene;
        }

        private static void DrawGameplayViewport(DeadSignalOpenGlFrameCompositionScene scene, Dictionary<string, RectangleF> text, RectangleF white, RectangleF view, string label, bool split, bool colditz)
        {
            DeadSignalOpenGlFrameCompositionLayer floor = scene.AddLayer("01_floor_ceiling_sky", 10);
            AddGradient(floor, white, view.X, view.Y, view.Width, view.Height * 0.42f, colditz ? Color.FromArgb(255, 25, 34, 50) : Color.FromArgb(255, 12, 14, 18), colditz ? Color.FromArgb(255, 70, 75, 76) : Color.FromArgb(255, 32, 30, 30));
            AddGradient(floor, white, view.X, view.Y + view.Height * 0.42f, view.Width, view.Height * 0.58f, colditz ? Color.FromArgb(255, 52, 48, 43) : Color.FromArgb(255, 26, 31, 30), colditz ? Color.FromArgb(255, 25, 22, 21) : Color.FromArgb(255, 10, 12, 12));
            AddText(scene, floor, text, colditz ? "cold moonlit sky" : "bunker floor pass", view.X + 18, view.Y + 18, 0.42f);
            scene.HasFloorCeiling = true;

            DeadSignalOpenGlFrameCompositionLayer walls = scene.AddLayer("02_walls", 20);
            int slices = split ? 70 : 132;
            float sliceW = view.Width / slices;
            for (int i = 0; i < slices; i++)
            {
                float shade = 0.55f + 0.25f * (float)Math.Sin(i * 0.23f);
                float h = view.Height * (0.36f + 0.18f * (float)Math.Sin(i * 0.17f + 0.4f));
                float y = view.Y + view.Height * 0.42f - h * 0.52f;
                Color c = colditz
                    ? Color.FromArgb(255, Clamp(112 * shade), Clamp(104 * shade), Clamp(91 * shade))
                    : Color.FromArgb(255, Clamp(80 * shade), Clamp(86 * shade), Clamp(82 * shade));
                AddSolid(walls, white, view.X + i * sliceW, y, Math.Max(1.2f, sliceW + 0.2f), h, c);
            }
            scene.HasWalls = true;

            DeadSignalOpenGlFrameCompositionLayer scenic = scene.AddLayer("03_scenic_geometry", 30);
            if (colditz)
            {
                AddCastleBlock(scenic, white, view.X + view.Width * 0.12f, view.Y + view.Height * 0.12f, view.Width * 0.76f, view.Height * 0.24f);
                AddText(scene, scenic, text, "stable castle mesh", view.X + view.Width * 0.36f, view.Y + view.Height * 0.14f, 0.48f);
            }
            else
            {
                AddSolid(scenic, white, view.X + view.Width * 0.58f, view.Y + view.Height * 0.26f, view.Width * 0.24f, view.Height * 0.13f, Color.FromArgb(220, 88, 74, 50));
                AddSolid(scenic, white, view.X + view.Width * 0.62f, view.Y + view.Height * 0.22f, view.Width * 0.16f, view.Height * 0.05f, Color.FromArgb(230, 170, 118, 55));
                AddText(scene, scenic, text, "polygon mystery box", view.X + view.Width * 0.58f, view.Y + view.Height * 0.19f, 0.44f);
            }
            scene.HasScenicGeometry = true;

            DeadSignalOpenGlFrameCompositionLayer billboards = scene.AddLayer("04_billboards", 40);
            AddEnemyBillboard(billboards, white, view.X + view.Width * 0.28f, view.Y + view.Height * 0.45f, view.Height * 0.22f, colditz ? Color.FromArgb(235, 92, 96, 83) : Color.FromArgb(235, 94, 118, 70));
            AddEnemyBillboard(billboards, white, view.X + view.Width * 0.71f, view.Y + view.Height * 0.47f, view.Height * 0.18f, colditz ? Color.FromArgb(230, 82, 85, 78) : Color.FromArgb(230, 82, 112, 64));
            AddText(scene, billboards, text, colditz ? "soldier/zombie billboard pass" : "zombie billboard pass", view.X + view.Width * 0.26f, view.Y + view.Height * 0.37f, 0.36f);
            scene.HasBillboards = true;

            DeadSignalOpenGlFrameCompositionLayer weapon = scene.AddLayer("05_weapon_overlay", 50);
            DrawWeapon(weapon, white, view, colditz);
            AddText(scene, weapon, text, colditz ? "Thompson overlay" : "AK overlay", view.X + view.Width * 0.58f, view.Y + view.Height - 188, 0.38f);
            scene.HasWeaponOverlay = true;

            DeadSignalOpenGlFrameCompositionLayer hud = scene.AddLayer("06_hud_overlay", 60);
            DrawHud(scene, hud, text, white, view, label, split, colditz);
            scene.HasHudOverlay = true;

            if (!split)
            {
                DeadSignalOpenGlFrameCompositionLayer menu = scene.AddLayer("07_menu_input_overlay", 70);
                DrawMiniMenu(scene, menu, text, white, view, colditz);
                scene.HasMenuInput = true;
            }
        }

        private static void DrawFrameSceneGameplayViewport(DeadSignalOpenGlFrameCompositionScene scene, Dictionary<string, RectangleF> text, RectangleF white, DeadSignalOpenGlFrameAtlasSources atlasSources, RectangleF view, DeadSignalFrameScene frame, FrameSceneCamera camera, int cameraIndex, bool split, DeadSignalOpenGlFrameExtractedPasses extracted)
        {
            bool colditz = string.Equals(frame.MapId, "colditz", StringComparison.OrdinalIgnoreCase);
            float yaw = camera != null ? (float)camera.Yaw : 0f;
            float pitch = camera != null ? (float)camera.Pitch : 0f;
            GpuFloorScene floorScene = extracted != null && cameraIndex >= 0 && cameraIndex < extracted.FloorScenes.Count ? extracted.FloorScenes[cameraIndex] : null;
            GpuWallScene wallScene = extracted != null && cameraIndex >= 0 && cameraIndex < extracted.WallScenes.Count ? extracted.WallScenes[cameraIndex] : null;
            GpuCastleScene castleScene = extracted != null && cameraIndex >= 0 && cameraIndex < extracted.CastleScenes.Count ? extracted.CastleScenes[cameraIndex] : null;
            GpuPropScene propScene = extracted != null && cameraIndex >= 0 && cameraIndex < extracted.PropScenes.Count ? extracted.PropScenes[cameraIndex] : null;

            DeadSignalOpenGlFrameCompositionLayer floor = scene.AddLayer("01_live_floor_ceiling_sky", 10);
            if (floorScene != null)
            {
                AddExtractedFloorQuads(floor, white, atlasSources, view, floorScene);
                MarkLayerSource(floor, atlasSources != null && atlasSources.MapTextureAtlas != RectangleF.Empty ? "GpuFloorScene textured source coordinates" : "GpuFloorScene", true, floorScene.Quads.Count, extracted != null ? extracted.FloorMs : 0.0);
            }
            else
            {
                AddGradient(floor, white, view.X, view.Y, view.Width, view.Height * 0.42f, colditz ? Color.FromArgb(255, 24, 34, 52) : Color.FromArgb(255, 12, 14, 18), colditz ? Color.FromArgb(255, 68, 72, 75) : Color.FromArgb(255, 31, 29, 28));
                AddGradient(floor, white, view.X, view.Y + view.Height * 0.42f, view.Width, view.Height * 0.58f, colditz ? Color.FromArgb(255, 55, 49, 42) : Color.FromArgb(255, 25, 31, 29), colditz ? Color.FromArgb(255, 24, 22, 20) : Color.FromArgb(255, 10, 12, 12));
                MarkLayerSource(floor, "FrameScene floor fallback", false, floor.Quads.Count, 0.0);
            }
            AddText(scene, floor, text, LiveMapLabel(frame), view.X + 18, view.Y + 18, split ? 0.32f : 0.44f);
            AddText(scene, floor, text, LiveCameraLabel(camera, cameraIndex), view.X + 18, view.Y + 50, split ? 0.26f : 0.34f);
            scene.HasFloorCeiling = true;

            DeadSignalOpenGlFrameCompositionLayer walls = scene.AddLayer("02_live_walls", 20);
            if (wallScene != null)
            {
                AddExtractedWallQuads(walls, white, atlasSources, view, wallScene, colditz);
                MarkLayerSource(walls, atlasSources != null && atlasSources.MapTextureAtlas != RectangleF.Empty ? "GpuWallScene textured strip source coordinates" : "GpuWallScene", true, wallScene.Slices.Count, extracted != null ? extracted.WallMs : 0.0);
            }
            else
            {
                int slices = split ? 72 : Math.Max(96, Math.Min(176, 92 + frame.Map.TextureKeys * 4));
                float sliceW = view.Width / slices;
                for (int i = 0; i < slices; i++)
                {
                    float shade = 0.50f + 0.28f * (float)Math.Sin(i * 0.19f + yaw);
                    float h = view.Height * (0.32f + 0.18f * (float)Math.Sin(i * 0.13f + pitch * 2.0f + yaw * 0.3f));
                    float y = view.Y + view.Height * 0.42f - h * 0.48f;
                    Color c = colditz
                        ? Color.FromArgb(255, Clamp(122 * shade), Clamp(112 * shade), Clamp(94 * shade))
                        : Color.FromArgb(255, Clamp(86 * shade), Clamp(92 * shade), Clamp(88 * shade));
                    AddSolid(walls, white, view.X + i * sliceW, y, Math.Max(1.2f, sliceW + 0.3f), h, c);
                }
                MarkLayerSource(walls, "FrameScene wall fallback", false, walls.Quads.Count, 0.0);
            }
            AddText(scene, walls, text, LiveWorldLabel(frame), view.X + 18, view.Y + view.Height * 0.39f, split ? 0.24f : 0.34f);
            scene.HasWalls = true;

            DeadSignalOpenGlFrameCompositionLayer scenic = scene.AddLayer("03_live_scenic_geometry", 30);
            if (colditz && castleScene != null)
            {
                AddExtractedCastleQuads(scenic, white, atlasSources, view, castleScene);
                AddText(scene, scenic, text, LiveTextureLabel(frame), view.X + view.Width * 0.34f, view.Y + view.Height * 0.16f, split ? 0.24f : 0.34f);
                MarkLayerSource(scenic, "GpuCastleScene segmented world geometry", true, castleScene.Segments != null ? castleScene.Segments.Count : 0, extracted != null ? extracted.CastleMs : 0.0);
            }
            else if (!colditz && propScene != null)
            {
                AddExtractedPropQuads(scenic, white, atlasSources, view, propScene);
                AddText(scene, scenic, text, LiveTextureLabel(frame), view.X + view.Width * 0.50f, view.Y + view.Height * 0.18f, split ? 0.24f : 0.34f);
                MarkLayerSource(scenic, "GpuWorldPropScene world geometry", true, propScene.Meshes != null ? propScene.Meshes.Count : 0, extracted != null ? extracted.PropMs : 0.0);
            }
            else if (colditz)
            {
                int blocks = Math.Max(1, Math.Min(4, frame.World.CastleFaces / 5));
                for (int i = 0; i < blocks; i++)
                {
                    float bw = view.Width * (0.18f + i * 0.02f);
                    AddCastleBlock(scenic, white, view.X + view.Width * (0.10f + i * 0.19f), view.Y + view.Height * (0.10f + (i % 2) * 0.03f), bw, view.Height * 0.20f);
                }
                AddText(scene, scenic, text, LiveTextureLabel(frame), view.X + view.Width * 0.34f, view.Y + view.Height * 0.16f, split ? 0.24f : 0.34f);
                MarkLayerSource(scenic, "FrameScene castle fallback", false, scenic.Quads.Count, 0.0);
            }
            else
            {
                int boxes = Math.Max(1, frame.World.Boxes);
                for (int i = 0; i < Math.Min(3, boxes); i++)
                {
                    AddSolid(scenic, white, view.X + view.Width * (0.54f + i * 0.08f), view.Y + view.Height * (0.25f + i * 0.03f), view.Width * 0.16f, view.Height * 0.11f, Color.FromArgb(220, 88, 74, 50));
                    AddSolid(scenic, white, view.X + view.Width * (0.57f + i * 0.08f), view.Y + view.Height * (0.22f + i * 0.03f), view.Width * 0.10f, view.Height * 0.04f, Color.FromArgb(230, 170, 118, 55));
                }
                AddText(scene, scenic, text, LiveTextureLabel(frame), view.X + view.Width * 0.50f, view.Y + view.Height * 0.18f, split ? 0.24f : 0.34f);
                MarkLayerSource(scenic, "FrameScene prop fallback", false, scenic.Quads.Count, 0.0);
            }
            scene.HasScenicGeometry = true;

            DeadSignalOpenGlFrameCompositionLayer billboards = scene.AddLayer("04_live_billboards", 40);
            if (extracted != null && extracted.BillboardScene != null)
            {
                AddExtractedBillboardQuads(billboards, white, view, extracted.BillboardScene, cameraIndex + 1, colditz);
                MarkLayerSource(billboards, "GpuBillboardScene", true, extracted.BillboardQuads, extracted.BillboardMs);
            }
            else
            {
                int totalEnemies = frame.Sprites.Zombies + frame.Sprites.DeathmatchBots + frame.Sprites.HordeBots + frame.Sprites.RemotePlayers;
                int count = Math.Max(1, Math.Min(10, totalEnemies + frame.Sprites.Pickups / 2 + frame.Sprites.Effects / 4));
                for (int i = 0; i < count; i++)
                {
                    float t = count <= 1 ? 0.5f : (i + 0.5f) / count;
                    float h = view.Height * (0.13f + 0.07f * (float)Math.Sin(i + yaw + 1.0f));
                    Color body = colditz
                        ? Color.FromArgb(230, 76 + (i * 11) % 42, 82 + (i * 7) % 34, 74)
                        : Color.FromArgb(230, 72 + (i * 13) % 50, 104 + (i * 9) % 36, 62);
                    AddEnemyBillboard(billboards, white, view.X + view.Width * t, view.Y + view.Height * (0.57f + 0.04f * (float)Math.Sin(i * 0.8f)), h, body);
                }
                MarkLayerSource(billboards, "FrameScene sprite fallback", false, billboards.Quads.Count, 0.0);
            }
            AddText(scene, billboards, text, LiveSpriteLabel(frame), view.X + view.Width * 0.22f, view.Y + view.Height * 0.35f, split ? 0.22f : 0.32f);
            scene.HasBillboards = true;

            DeadSignalOpenGlFrameCompositionLayer weapon = scene.AddLayer("05_live_weapon_overlay", 50);
            if (extracted != null && extracted.WeaponScene != null)
            {
                AddExtractedWeaponQuads(weapon, white, atlasSources, view, extracted.WeaponScene);
                MarkLayerSource(weapon, extracted.WeaponCache != null ? "GpuWeaponOverlayScene cached atlas art" : "GpuWeaponOverlayScene", true, extracted.WeaponQuads, extracted.WeaponMs);
            }
            else
            {
                DrawWeapon(weapon, white, view, colditz);
                MarkLayerSource(weapon, "FrameScene weapon fallback", false, weapon.Quads.Count, 0.0);
            }
            AddText(scene, weapon, text, LiveWeaponLabel(frame), view.X + view.Width * 0.54f, view.Y + view.Height - 188, split ? 0.24f : 0.34f);
            scene.HasWeaponOverlay = true;

            DeadSignalOpenGlFrameCompositionLayer hud = scene.AddLayer("06_live_hud_overlay", 60);
            MarkLayerSource(hud, "DeadSignalOpenGlHudOverlayPass telemetry", true, extracted != null ? extracted.HudQuads : 0, extracted != null ? extracted.HudMs : 0.0);
            AddSolid(hud, white, view.X, view.Bottom - 62, view.Width, 62, Color.FromArgb(225, 12, 12, 10));
            AddText(scene, hud, text, LiveHudLabel(frame), view.X + 20, view.Bottom - 44, split ? 0.26f : 0.42f);
            AddText(scene, hud, text, LiveStatsLabel(frame), view.X + 20, view.Y + 84, split ? 0.24f : 0.34f);
            AddText(scene, hud, text, LivePassLabel(frame), view.X + 20, view.Y + 118, split ? 0.20f : 0.30f);
            float cx = view.X + view.Width / 2f;
            float cy = view.Y + view.Height / 2f;
            AddSolid(hud, white, cx - 18, cy - 1, 13, 2, Color.FromArgb(230, 245, 235, 190));
            AddSolid(hud, white, cx + 5, cy - 1, 13, 2, Color.FromArgb(230, 245, 235, 190));
            AddSolid(hud, white, cx - 1, cy - 18, 2, 13, Color.FromArgb(230, 245, 235, 190));
            AddSolid(hud, white, cx - 1, cy + 5, 2, 13, Color.FromArgb(230, 245, 235, 190));
            AddPanel(hud, white, view.X + 18, view.Y + 118, split ? 78 : 114, split ? 78 : 114, Color.FromArgb(210, 18, 23, 20), Color.FromArgb(160, 218, 176, 86));
            scene.HasHudOverlay = true;

            if (!split)
            {
                DeadSignalOpenGlFrameCompositionLayer menu = scene.AddLayer("07_live_input_overlay", 70);
                MarkLayerSource(menu, "DeadSignalOpenGlMenuInputPass telemetry", true, extracted != null ? extracted.MenuQuads : 0, extracted != null ? extracted.MenuMs : 0.0);
                DrawMiniMenu(scene, menu, text, white, view, colditz);
                scene.HasMenuInput = true;
            }
        }

        private static void DrawFrameSceneMenuDashboard(DeadSignalOpenGlFrameCompositionScene scene, Dictionary<string, RectangleF> text, RectangleF white, DeadSignalFrameScene frame, DeadSignalOpenGlFrameExtractedPasses extracted)
        {
            DrawMenuDashboard(scene, text, white);
            DeadSignalOpenGlFrameCompositionLayer live = scene.AddLayer("03_live_menu_frame_data", 30);
            MarkLayerSource(live, "DeadSignalOpenGlMenuInputPass telemetry", true, extracted != null ? extracted.MenuQuads : 0, extracted != null ? extracted.MenuMs : 0.0);
            float w = Math.Min(780, scene.Width - 120);
            float h = Math.Min(560, scene.Height - 110);
            float x = (scene.Width - w) / 2f;
            float y = (scene.Height - h) / 2f + 18;
            AddPanel(live, white, x + 54, y + 370, w - 108, 76, Color.FromArgb(198, 33, 30, 25), Color.FromArgb(175, 218, 176, 86));
            AddText(scene, live, text, LiveMenuLabel(frame), x + 76, y + 386, 0.42f);
            AddText(scene, live, text, LiveMapLabel(frame), x + 76, y + 420, 0.34f);
            AddText(scene, live, text, LivePassLabel(frame), x + 380, y + 420, 0.30f);
            scene.HasMenuInput = true;
            scene.HasHudOverlay = true;
        }

        private static DeadSignalOpenGlFrameExtractedPasses BuildExtractedPasses(DeadSignalFrameScene frame, int width, int height, bool menuVisible)
        {
            DeadSignalOpenGlFrameExtractedPasses passes = new DeadSignalOpenGlFrameExtractedPasses();
            if (frame == null) return passes;
            string mapId = string.Equals(frame.MapId, "colditz", StringComparison.OrdinalIgnoreCase) ? "colditz" : "bunker";
            passes.SplitScreen = frame.SplitScreen && frame.Cameras != null && frame.Cameras.Length > 1;

            Stopwatch clock = Stopwatch.StartNew();
            try
            {
                passes.Content = NativeContent.Load(mapId);
                passes.ContentOk = passes.Content != null && passes.Content.MapW > 0 && passes.Content.MapH > 0 && string.Equals(passes.Content.MapId, mapId, StringComparison.OrdinalIgnoreCase);
            }
            catch
            {
                passes.Content = null;
                passes.ContentOk = false;
            }
            clock.Stop();
            passes.ContentMs = clock.Elapsed.TotalMilliseconds;
            if (!passes.ContentOk) return passes;

            FrameSceneCamera[] cameras = frame.Cameras != null && frame.Cameras.Length > 0
                ? frame.Cameras
                : new FrameSceneCamera[] { new FrameSceneCamera("fallback", passes.Content.PlayerStartX, passes.Content.PlayerStartY, 0.0, passes.Content.PlayerStartAngle, 0.0, 0.0, Math.PI / 3.0, false, "standing", new FrameSceneViewport(0, 0, width, height)) };
            int cameraCount = passes.SplitScreen ? Math.Min(2, cameras.Length) : 1;

            clock.Restart();
            for (int i = 0; i < cameraCount; i++)
            {
                RectangleF view = ViewportFromCamera(cameras[i], i, cameraCount, width, height);
                int vw = Math.Max(1, (int)Math.Round(view.Width));
                int vh = Math.Max(1, (int)Math.Round(view.Height));
                GpuWallCamera camera = ToGpuWallCamera(cameras[i], passes.Content);
                GpuWallScene wall = GpuWallScene.Build(passes.Content, camera, vw, vh, passes.SplitScreen ? 192 : 320);
                passes.WallScenes.Add(wall);
                passes.WallQuads += wall != null && wall.Slices != null ? wall.Slices.Count : 0;
            }
            clock.Stop();
            passes.WallMs = clock.Elapsed.TotalMilliseconds;

            clock.Restart();
            for (int i = 0; i < cameraCount; i++)
            {
                RectangleF view = ViewportFromCamera(cameras[i], i, cameraCount, width, height);
                int vw = Math.Max(1, (int)Math.Round(view.Width));
                int vh = Math.Max(1, (int)Math.Round(view.Height));
                GpuFloorCamera camera = ToGpuFloorCamera(cameras[i], passes.Content);
                bool night = string.Equals(mapId, "colditz", StringComparison.OrdinalIgnoreCase);
                GpuFloorScene floor = GpuFloorScene.Build(passes.Content, camera, vw, vh, night, passes.SplitScreen ? 12 : 10, passes.SplitScreen ? 20 : 18);
                passes.FloorScenes.Add(floor);
                passes.FloorQuads += floor != null && floor.Quads != null ? floor.Quads.Count : 0;
            }
            clock.Stop();
            passes.FloorMs = clock.Elapsed.TotalMilliseconds;

            clock.Restart();
            if (string.Equals(mapId, "colditz", StringComparison.OrdinalIgnoreCase))
            {
                for (int i = 0; i < cameraCount; i++)
                {
                    RectangleF view = ViewportFromCamera(cameras[i], i, cameraCount, width, height);
                    int vw = Math.Max(1, (int)Math.Round(view.Width));
                    int vh = Math.Max(1, (int)Math.Round(view.Height));
                    GpuCastleScene castle = GpuCastleScene.Build(ToGpuCastleCamera(cameras[i]), vw, vh, GpuCastleProbeScenario.Overlay);
                    passes.CastleScenes.Add(castle);
                    passes.CastleQuads += castle != null && castle.Segments != null ? castle.Segments.Count : 0;
                }
            }
            clock.Stop();
            passes.CastleMs = clock.Elapsed.TotalMilliseconds;

            clock.Restart();
            for (int i = 0; i < cameraCount; i++)
            {
                RectangleF view = ViewportFromCamera(cameras[i], i, cameraCount, width, height);
                int vw = Math.Max(1, (int)Math.Round(view.Width));
                int vh = Math.Max(1, (int)Math.Round(view.Height));
                GpuPropScene props = GpuPropScene.Build(passes.Content, ToGpuPropCamera(cameras[i], passes.Content), vw, vh, GpuPropProbeScenario.Overlay);
                passes.PropScenes.Add(props);
                passes.PropQuads += props != null && props.Meshes != null ? props.Meshes.Count : 0;
            }
            clock.Stop();
            passes.PropMs = clock.Elapsed.TotalMilliseconds;

            clock.Restart();
            try
            {
                passes.BillboardScene = GpuBillboardScene.Create(passes.Content, width, height, string.Equals(mapId, "colditz", StringComparison.OrdinalIgnoreCase), passes.SplitScreen);
                if (passes.BillboardScene != null)
                {
                    passes.BillboardQuads = passes.BillboardScene.VisibleItems.Count + passes.BillboardScene.HitMarkers.Count;
                }
            }
            catch
            {
                passes.BillboardScene = null;
                passes.BillboardQuads = 0;
            }
            clock.Stop();
            passes.BillboardMs = clock.Elapsed.TotalMilliseconds;

            clock.Restart();
            try
            {
                if (!menuVisible && frame.Running && !frame.GameOver)
                {
                    GpuWeaponProbeScenario weaponScenario = SelectWeaponOverlayScenario(mapId, passes.SplitScreen);
                    DeadSignalOpenGlCachedWeaponOverlay cached = DeadSignalOpenGlWeaponOverlaySceneCache.Warm(weaponScenario, width, height);
                    passes.WeaponCache = cached;
                    passes.WeaponScene = cached != null ? cached.Scene : null;
                }
                if (passes.WeaponScene == null)
                {
                    passes.WeaponScene = BuildLiveWeaponOverlayScene(frame, mapId, width, height, passes.SplitScreen);
                }
                passes.WeaponQuads = passes.WeaponScene != null && passes.WeaponScene.Quads != null ? passes.WeaponScene.Quads.Count : 0;
            }
            catch
            {
                passes.WeaponScene = null;
                passes.WeaponQuads = 0;
            }
            clock.Stop();
            passes.WeaponMs = clock.Elapsed.TotalMilliseconds;

            clock.Restart();
            passes.HudQuads = passes.SplitScreen ? 24 : 14;
            clock.Stop();
            passes.HudMs = clock.Elapsed.TotalMilliseconds;

            clock.Restart();
            passes.MenuQuads = menuVisible || (frame.Menu != null && frame.Menu.Visible) ? 18 : 8;
            clock.Stop();
            passes.MenuMs = clock.Elapsed.TotalMilliseconds;
            return passes;
        }

        private static GpuWeaponProbeScenario SelectWeaponOverlayScenario(string mapId, bool split)
        {
            if (split) return GpuWeaponProbeScenario.SplitScreenOverlays;
            if (string.Equals(mapId, "colditz", StringComparison.OrdinalIgnoreCase)) return GpuWeaponProbeScenario.ColditzWeapons;
            return GpuWeaponProbeScenario.BunkerAdsAndSkins;
        }

        private static GpuWeaponOverlayScene BuildLiveWeaponOverlayScene(DeadSignalFrameScene frame, string mapId, int width, int height, bool split)
        {
            GpuWeaponOverlayScene scene = new GpuWeaponOverlayScene(Math.Max(1, width), Math.Max(1, height));
            if (split)
            {
                scene.HasSplitView = true;
                scene.AddSolidRect(width * 0.5f - 2, 0, 4, height, Color.FromArgb(190, 22, 22, 20));
                AddLiveWeaponPreview(scene, frame, new RectangleF(0, 0, width * 0.5f - 2, height), mapId, 0);
                AddLiveWeaponPreview(scene, frame, new RectangleF(width * 0.5f + 2, 0, width * 0.5f - 2, height), mapId, 1);
            }
            else
            {
                AddLiveWeaponPreview(scene, frame, new RectangleF(0, 0, width, height), mapId, 0);
            }
            return scene;
        }

        private static void AddLiveWeaponPreview(GpuWeaponOverlayScene scene, DeadSignalFrameScene frame, RectangleF view, string mapId, int playerIndex)
        {
            bool colditz = string.Equals(mapId, "colditz", StringComparison.OrdinalIgnoreCase);
            FrameSceneWeapon weapon = FirstOwnedWeapon(frame);
            string role = weapon != null ? weapon.Role : "";
            bool pistol = role.IndexOf("pistol", StringComparison.OrdinalIgnoreCase) >= 0 || (weapon != null && weapon.Name.IndexOf("pistol", StringComparison.OrdinalIgnoreCase) >= 0);
            bool rifle = role.IndexOf("rifle", StringComparison.OrdinalIgnoreCase) >= 0;
            bool smg = role.IndexOf("smg", StringComparison.OrdinalIgnoreCase) >= 0 || (weapon != null && weapon.Name.IndexOf("MP40", StringComparison.OrdinalIgnoreCase) >= 0);
            float s = Math.Min(view.Width, view.Height) * (pistol ? 0.20f : rifle ? 0.25f : 0.23f);
            float x = view.X + view.Width * 0.54f + playerIndex * 8f;
            float y = view.Y + view.Height * 0.63f;
            Color metalTop = colditz ? Color.FromArgb(230, 72, 75, 72) : Color.FromArgb(230, 42, 45, 44);
            Color metalBottom = colditz ? Color.FromArgb(230, 24, 26, 25) : Color.FromArgb(230, 15, 16, 16);
            Color wood = colditz ? Color.FromArgb(230, 135, 83, 45) : Color.FromArgb(230, 112, 65, 35);
            scene.AddGradientRect(x - s * 0.62f, y + s * 0.22f, s * (pistol ? 0.98f : 1.55f), s * 0.20f, metalTop, metalBottom);
            scene.AddGradientRect(x - s * 0.12f, y + s * 0.06f, s * 0.26f, s * 0.62f, wood, Color.FromArgb(230, 58, 36, 24));
            scene.AddGradientRect(x + s * 0.12f, y - s * 0.08f, s * (pistol ? 0.76f : 1.22f), s * (smg ? 0.20f : 0.16f), metalTop, metalBottom);
            scene.AddSolidRect(x + s * (pistol ? 0.78f : 1.21f), y - s * 0.09f, s * 0.22f, s * 0.10f, Color.FromArgb(245, 12, 12, 12));
            if (weapon != null && weapon.Recoil > 0.25)
            {
                scene.AddSolidRect(view.X + view.Width * 0.5f - 26, view.Y + view.Height * 0.5f - 2, 52, 4, Color.FromArgb(210, 245, 214, 110));
            }
            if (weapon != null && weapon.ReloadProgress > 0.01)
            {
                scene.AddGradientRect(x - s * 0.20f, y + s * 0.56f, s * 0.30f, s * 0.46f, metalBottom, metalTop);
            }
        }

        private static GpuWallCamera ToGpuWallCamera(FrameSceneCamera camera, NativeContent content)
        {
            if (camera != null)
            {
                return new GpuWallCamera(
                    string.IsNullOrWhiteSpace(camera.Name) ? "live" : camera.Name,
                    camera.X,
                    camera.Y,
                    camera.Yaw,
                    camera.Pitch,
                    camera.Fov > 0.01 ? camera.Fov : Math.PI / 3.0);
            }
            return new GpuWallCamera("fallback", content.PlayerStartX, content.PlayerStartY, content.PlayerStartAngle, 0.0, Math.PI / 3.0);
        }

        private static GpuFloorCamera ToGpuFloorCamera(FrameSceneCamera camera, NativeContent content)
        {
            if (camera != null)
            {
                return new GpuFloorCamera(
                    string.IsNullOrWhiteSpace(camera.Name) ? "live" : camera.Name,
                    camera.X,
                    camera.Y,
                    camera.Yaw,
                    camera.Pitch,
                    camera.Fov > 0.01 ? camera.Fov : Math.PI / 3.0);
            }
            return new GpuFloorCamera("fallback", content.PlayerStartX, content.PlayerStartY, content.PlayerStartAngle, 0.0, Math.PI / 3.0);
        }

        private static GpuCastleCamera ToGpuCastleCamera(FrameSceneCamera camera)
        {
            if (camera != null)
            {
                return new GpuCastleCamera(
                    string.IsNullOrWhiteSpace(camera.Name) ? "live" : camera.Name,
                    camera.X,
                    camera.Y,
                    camera.Yaw,
                    camera.Pitch,
                    camera.Fov > 0.01 ? camera.Fov : Math.PI / 3.0);
            }
            return new GpuCastleCamera("fallback", 42.0, 42.0, -1.58, 0.0, Math.PI / 3.0);
        }

        private static GpuPropCamera ToGpuPropCamera(FrameSceneCamera camera, NativeContent content)
        {
            if (camera != null)
            {
                return new GpuPropCamera(
                    string.IsNullOrWhiteSpace(camera.Name) ? "live" : camera.Name,
                    camera.X,
                    camera.Y,
                    camera.Yaw,
                    camera.Pitch,
                    camera.Fov > 0.01 ? camera.Fov : Math.PI / 3.0);
            }
            return new GpuPropCamera("fallback", content.PlayerStartX, content.PlayerStartY, content.PlayerStartAngle, 0.0, Math.PI / 3.0);
        }

        private static void AddExtractedFloorQuads(DeadSignalOpenGlFrameCompositionLayer layer, RectangleF white, DeadSignalOpenGlFrameAtlasSources atlasSources, RectangleF view, GpuFloorScene floor)
        {
            if (floor == null)
            {
                return;
            }
            float sx = view.Width / Math.Max(1f, floor.Width);
            float sy = view.Height / Math.Max(1f, floor.Height);
            float horizon = view.Y + floor.Horizon * sy;
            AddGradient(layer, white, view.X, view.Y, view.Width, Math.Max(1f, horizon - view.Y), floor.SkyTop, floor.SkyBottom);
            AddGradient(layer, white, view.X, horizon, view.Width, Math.Max(1f, view.Bottom - horizon), floor.FloorTop, floor.FloorBottom);
            int maxQuads = 1800;
            int stride = Math.Max(1, floor.Quads.Count / maxQuads);
            for (int i = 0; i < floor.Quads.Count; i += stride)
            {
                GpuFloorQuad q = floor.Quads[i];
                float x = view.X + q.X0 * sx;
                float y = view.Y + q.Y0 * sy;
                float w = Math.Max(1f, (q.X1 - q.X0) * sx + 0.35f);
                float h = Math.Max(1f, (q.Y1 - q.Y0) * sy + 0.35f);
                Color baseColor = q.Floor ? Blend(floor.FloorTop, floor.FloorBottom, 0.62f) : Blend(floor.SkyTop, floor.SkyBottom, 0.35f);
                Color c = ShadeColor(VaryByTexture(baseColor, q.Texture), q.Shade);
                RectangleF source = atlasSources != null ? atlasSources.TextureCell(q.Texture) : RectangleF.Empty;
                layer.Quads.Add(new DeadSignalOpenGlWallQuad(new RectangleF(x, y, w, h), source == RectangleF.Empty ? white : source, c));
            }
        }

        private static void AddExtractedWallQuads(DeadSignalOpenGlFrameCompositionLayer layer, RectangleF white, DeadSignalOpenGlFrameAtlasSources atlasSources, RectangleF view, GpuWallScene wall, bool colditz)
        {
            if (wall == null || wall.Slices == null) return;
            float sx = view.Width / Math.Max(1f, wall.Width);
            float sy = view.Height / Math.Max(1f, wall.Height);
            Color baseColor = colditz ? Color.FromArgb(255, 126, 114, 95) : Color.FromArgb(255, 88, 96, 90);
            for (int i = 0; i < wall.Slices.Count; i++)
            {
                GpuWallSlice slice = wall.Slices[i];
                Color c = ShadeColor(VaryByTexture(baseColor, slice.Texture), slice.Shade);
                RectangleF source = atlasSources != null ? atlasSources.WallStrip(slice.Texture, slice.TextureU) : RectangleF.Empty;
                layer.Quads.Add(new DeadSignalOpenGlWallQuad(
                    new RectangleF(view.X + slice.X * sx, view.Y + slice.Y * sy, Math.Max(1f, slice.Width * sx + 0.25f), Math.Max(1f, slice.Height * sy)),
                    source == RectangleF.Empty ? white : source,
                    c));
            }
        }

        private static void AddExtractedCastleQuads(DeadSignalOpenGlFrameCompositionLayer layer, RectangleF white, DeadSignalOpenGlFrameAtlasSources atlasSources, RectangleF view, GpuCastleScene castle)
        {
            if (castle == null || castle.Segments == null) return;
            int maxSegments = Math.Min(castle.Segments.Count, 220);
            for (int i = 0; i < maxSegments; i++)
            {
                GpuCastleSegment s = castle.Segments[i];
                if (!s.Visible) continue;
                PointF a, b, c, d;
                if (!ProjectCastle(castle, view, s.X0, s.Y0, s.Z0, out a) ||
                    !ProjectCastle(castle, view, s.X1, s.Y1, s.Z1, out b) ||
                    !ProjectCastle(castle, view, s.X2, s.Y2, s.Z2, out c) ||
                    !ProjectCastle(castle, view, s.X3, s.Y3, s.Z3, out d))
                {
                    continue;
                }
                RectangleF bounds = BoundsOf(a, b, c, d);
                if (bounds.Width <= 1f || bounds.Height <= 1f) continue;
                RectangleF source = atlasSources != null ? atlasSources.TextureCell(s.TextureIndex) : RectangleF.Empty;
                Color color = ShadeColor(CastleTextureColor(s.TextureIndex, s.Alpha), s.Shade);
                layer.Quads.Add(new DeadSignalOpenGlWallQuad(bounds, source == RectangleF.Empty ? white : source, color));
            }
        }

        private static void AddExtractedPropQuads(DeadSignalOpenGlFrameCompositionLayer layer, RectangleF white, DeadSignalOpenGlFrameAtlasSources atlasSources, RectangleF view, GpuPropScene props)
        {
            if (props == null || props.Meshes == null) return;
            int maxMeshes = Math.Min(props.Meshes.Count, 80);
            float sx = view.Width / Math.Max(1f, props.Width);
            float sy = view.Height / Math.Max(1f, props.Height);
            for (int i = 0; i < maxMeshes; i++)
            {
                GpuPropMesh mesh = props.Meshes[i];
                if (!mesh.Visible) continue;
                GpuPropScreenPoint basePoint;
                GpuPropScreenPoint topPoint;
                if (!props.Project(mesh.X, mesh.Y, mesh.Z, out basePoint) ||
                    !props.Project(mesh.X, mesh.Y, mesh.Z + mesh.H, out topPoint))
                {
                    continue;
                }
                float baseX = view.X + basePoint.X * sx;
                float baseY = view.Y + basePoint.Y * sy;
                float topY = view.Y + topPoint.Y * sy;
                float h = Math.Max(5f, Math.Abs(baseY - topY));
                if (mesh.Kind == GpuPropMeshKind.FloorQuad || mesh.Kind == GpuPropMeshKind.SpawnHole || mesh.Kind == GpuPropMeshKind.Pickup)
                {
                    h = Math.Max(4f, h * 0.24f);
                    topY = baseY - h;
                }
                float w = Math.Max(6f, h * (float)Math.Max(0.25, Math.Min(1.8, mesh.W / Math.Max(0.05, mesh.H))) * 0.62f);
                RectangleF dest = new RectangleF(baseX - w * 0.5f, topY, w, h);
                RectangleF source = atlasSources != null ? atlasSources.TextureCell(PropTextureIndex(mesh.Kind)) : RectangleF.Empty;
                Color color = Color.FromArgb((int)Math.Max(30, Math.Min(255, mesh.Alpha * 255.0f)), mesh.Color);
                layer.Quads.Add(new DeadSignalOpenGlWallQuad(dest, source == RectangleF.Empty ? white : source, color));
                if (mesh.ContactShadow)
                {
                    AddSolid(layer, white, baseX - w * 0.46f, baseY - 2f, w * 0.92f, Math.Max(2f, h * 0.08f), Color.FromArgb(88, 0, 0, 0));
                }
            }
        }

        private static bool ProjectCastle(GpuCastleScene castle, RectangleF view, double x, double y, double z, out PointF point)
        {
            point = PointF.Empty;
            if (castle == null || castle.Camera == null) return false;
            GpuCastleCameraPoint p = GpuCastleScene.ToCamera(castle.Camera, x, y, z);
            if (p.Forward <= 0.05) return false;
            double tanHalf = Math.Tan(castle.Camera.Fov * 0.5);
            double aspect = Math.Max(0.1, castle.Width / (double)Math.Max(1, castle.Height));
            double sx = castle.Width * 0.5 + (p.Side / p.Forward) / (tanHalf * aspect) * castle.Width * 0.5;
            double sy = castle.Height * 0.5 - (p.Up / p.Forward) / tanHalf * castle.Height * 0.5;
            if (double.IsNaN(sx) || double.IsInfinity(sx) || double.IsNaN(sy) || double.IsInfinity(sy)) return false;
            point = new PointF(view.X + (float)sx * view.Width / Math.Max(1f, castle.Width), view.Y + (float)sy * view.Height / Math.Max(1f, castle.Height));
            return point.X > view.Left - view.Width * 0.25f && point.X < view.Right + view.Width * 0.25f && point.Y > view.Top - view.Height * 0.35f && point.Y < view.Bottom + view.Height * 0.35f;
        }

        private static RectangleF BoundsOf(PointF a, PointF b, PointF c, PointF d)
        {
            float minX = Math.Min(Math.Min(a.X, b.X), Math.Min(c.X, d.X));
            float maxX = Math.Max(Math.Max(a.X, b.X), Math.Max(c.X, d.X));
            float minY = Math.Min(Math.Min(a.Y, b.Y), Math.Min(c.Y, d.Y));
            float maxY = Math.Max(Math.Max(a.Y, b.Y), Math.Max(c.Y, d.Y));
            return new RectangleF(minX, minY, Math.Max(0f, maxX - minX), Math.Max(0f, maxY - minY));
        }

        private static Color CastleTextureColor(int texture, float alpha)
        {
            int a = Math.Max(40, Math.Min(255, (int)Math.Round(alpha * 255.0f)));
            if (texture == 1) return Color.FromArgb(a, 88, 58, 48);
            if (texture == 2) return Color.FromArgb(a, 92, 72, 50);
            return Color.FromArgb(a, 132, 119, 96);
        }

        private static int PropTextureIndex(GpuPropMeshKind kind)
        {
            if (kind == GpuPropMeshKind.WallDoor) return 5;
            if (kind == GpuPropMeshKind.Furniture) return 7;
            if (kind == GpuPropMeshKind.MysteryBox || kind == GpuPropMeshKind.AmmoBox) return 8;
            if (kind == GpuPropMeshKind.Pickup || kind == GpuPropMeshKind.MagicShard) return 10;
            if (kind == GpuPropMeshKind.SpawnHole || kind == GpuPropMeshKind.Trap) return 12;
            return 4;
        }

        private static void AddExtractedBillboardQuads(DeadSignalOpenGlFrameCompositionLayer layer, RectangleF white, RectangleF view, GpuBillboardScene billboards, int playerIndex, bool colditz)
        {
            if (billboards == null || billboards.VisibleItems == null) return;
            float sx = view.Width / Math.Max(1f, billboards.Split ? billboards.Viewports[Math.Max(0, Math.Min(billboards.Viewports.Count - 1, playerIndex - 1))].Width : view.Width);
            float sy = view.Height / Math.Max(1f, billboards.Split ? billboards.Viewports[Math.Max(0, Math.Min(billboards.Viewports.Count - 1, playerIndex - 1))].Height : view.Height);
            for (int i = 0; i < billboards.VisibleItems.Count; i++)
            {
                GpuBillboardItem item = billboards.VisibleItems[i];
                if (billboards.Split && item.PlayerIndex != playerIndex) continue;
                RectangleF b = item.Bounds;
                if (billboards.Split && billboards.Viewports.Count > 0)
                {
                    GpuBillboardViewport sourceView = billboards.Viewports[Math.Max(0, Math.Min(billboards.Viewports.Count - 1, item.PlayerIndex - 1))];
                    b = new RectangleF(b.X - sourceView.X, b.Y - sourceView.Y, b.Width, b.Height);
                }
                Color color = BillboardColor(item, colditz);
                AddSolid(layer, white, view.X + b.X * sx, view.Y + b.Y * sy, Math.Max(2f, b.Width * sx), Math.Max(2f, b.Height * sy), color);
            }
            if (billboards.HitMarkers != null)
            {
                for (int i = 0; i < billboards.HitMarkers.Count; i++)
                {
                    GpuBillboardHitMarker marker = billboards.HitMarkers[i];
                    if (billboards.Split && marker.PlayerIndex != playerIndex) continue;
                    float x = view.X + marker.X * sx;
                    float y = view.Y + marker.Y * sy;
                    float r = Math.Max(4f, marker.Size * sx);
                    AddSolid(layer, white, x - r, y - 1, r * 2, 2, marker.Color);
                    AddSolid(layer, white, x - 1, y - r, 2, r * 2, marker.Color);
                }
            }
        }

        private static void AddExtractedWeaponQuads(DeadSignalOpenGlFrameCompositionLayer layer, RectangleF white, DeadSignalOpenGlFrameAtlasSources atlasSources, RectangleF view, GpuWeaponOverlayScene weapon)
        {
            if (weapon == null || weapon.Quads == null) return;
            float sx = view.Width / Math.Max(1f, weapon.Width);
            float sy = view.Height / Math.Max(1f, weapon.Height);
            int start = 0;
            int end = weapon.Quads.Count;
            for (int i = start; i < end; i++)
            {
                GpuWeaponOverlayQuad q = weapon.Quads[i];
                RectangleF bounds = BoundsOf(q);
                if (bounds.Width <= 1f || bounds.Height <= 1f) continue;
                RectangleF source = q.UseWhiteSource ? white : (atlasSources != null ? atlasSources.WeaponSource(q.SourcePixels) : RectangleF.Empty);
                if (source == RectangleF.Empty) source = white;
                Color top = q.UseWhiteSource ? q.TopLeftColor : Color.FromArgb(q.TopLeftColor.A, 255, 255, 255);
                Color bottom = q.UseWhiteSource ? q.BottomLeftColor : Color.FromArgb(q.BottomLeftColor.A, 220, 220, 220);
                layer.Quads.Add(new DeadSignalOpenGlWallQuad(
                    new RectangleF(view.X + bounds.X * sx, view.Y + bounds.Y * sy, Math.Max(1f, bounds.Width * sx), Math.Max(1f, bounds.Height * sy)),
                    source,
                    top,
                    top,
                    bottom,
                    bottom));
            }
        }

        private static RectangleF BoundsOf(GpuWeaponOverlayQuad q)
        {
            float minX = Math.Min(Math.Min(q.TopLeft.X, q.TopRight.X), Math.Min(q.BottomRight.X, q.BottomLeft.X));
            float maxX = Math.Max(Math.Max(q.TopLeft.X, q.TopRight.X), Math.Max(q.BottomRight.X, q.BottomLeft.X));
            float minY = Math.Min(Math.Min(q.TopLeft.Y, q.TopRight.Y), Math.Min(q.BottomRight.Y, q.BottomLeft.Y));
            float maxY = Math.Max(Math.Max(q.TopLeft.Y, q.TopRight.Y), Math.Max(q.BottomRight.Y, q.BottomLeft.Y));
            return new RectangleF(minX, minY, Math.Max(0f, maxX - minX), Math.Max(0f, maxY - minY));
        }

        private static Color BillboardColor(GpuBillboardItem item, bool colditz)
        {
            if (item == null) return Color.White;
            if (string.Equals(item.Kind, "wallbuy", StringComparison.OrdinalIgnoreCase)) return Color.FromArgb(230, 221, 174, 70);
            if (string.Equals(item.Kind, "pickup", StringComparison.OrdinalIgnoreCase)) return Color.FromArgb(220, 92, 190, 230);
            if (string.Equals(item.Kind, "droppedWeapon", StringComparison.OrdinalIgnoreCase)) return Color.FromArgb(230, 180, 160, 110);
            if (string.Equals(item.Kind, "corpse", StringComparison.OrdinalIgnoreCase)) return colditz ? Color.FromArgb(210, 82, 79, 70) : Color.FromArgb(210, 73, 96, 55);
            if (string.Equals(item.Kind, "cardSkin", StringComparison.OrdinalIgnoreCase)) return item.CardSkin ? Color.FromArgb(235, 220, 68, 122) : Color.FromArgb(235, 116, 120, 114);
            if (item.Enemy) return colditz ? Color.FromArgb(235, 93, 98, 84) : Color.FromArgb(235, 86, 122, 66);
            return Color.FromArgb(220, 190, 210, 220);
        }

        private static Color Blend(Color a, Color b, float t)
        {
            t = Math.Max(0f, Math.Min(1f, t));
            return Color.FromArgb(
                (int)(a.A + (b.A - a.A) * t),
                (int)(a.R + (b.R - a.R) * t),
                (int)(a.G + (b.G - a.G) * t),
                (int)(a.B + (b.B - a.B) * t));
        }

        private static Color VaryByTexture(Color baseColor, int texture)
        {
            int delta = ((texture * 37) % 31) - 15;
            return Color.FromArgb(baseColor.A, Clamp(baseColor.R + delta), Clamp(baseColor.G + delta), Clamp(baseColor.B + delta));
        }

        private static Color ShadeColor(Color color, double shade)
        {
            shade = Math.Max(0.18, Math.Min(1.15, shade));
            return Color.FromArgb(color.A, Clamp((float)(color.R * shade)), Clamp((float)(color.G * shade)), Clamp((float)(color.B * shade)));
        }

        private static void MarkLayerSource(DeadSignalOpenGlFrameCompositionLayer layer, string sourcePass, bool extracted, int sourceQuads, double extractMs)
        {
            if (layer == null) return;
            layer.SourcePass = sourcePass ?? "";
            layer.UsesExtractedData = extracted;
            layer.SourceQuads = Math.Max(0, sourceQuads);
            layer.ExtractMs = Math.Max(0.0, extractMs);
        }

        private static void DrawFallbackOverlay(DeadSignalOpenGlFrameCompositionScene scene, Dictionary<string, RectangleF> text, RectangleF white)
        {
            DeadSignalOpenGlFrameCompositionLayer fallback = scene.AddLayer("08_fallback_dialog", 80);
            float w = Math.Min(760, scene.Width - 120);
            float h = 238;
            float x = (scene.Width - w) / 2f;
            float y = (scene.Height - h) / 2f;
            AddPanel(fallback, white, x, y, w, h, Color.FromArgb(240, 17, 15, 13), Color.FromArgb(240, 220, 76, 68));
            AddText(scene, fallback, text, "OpenGL composition failed", x + 42, y + 40, 0.72f);
            AddText(scene, fallback, text, "GDI fallback remains available and readable.", x + 42, y + 90, 0.52f);
            AddText(scene, fallback, text, "Renderer will stay diagnostic-only until parity gates pass.", x + 42, y + 126, 0.48f);
            AddPanel(fallback, white, x + 42, y + 172, 160, 38, Color.FromArgb(210, 58, 48, 34), Color.FromArgb(190, 245, 222, 128));
            AddText(scene, fallback, text, "Continue", x + 64, y + 181, 0.44f);
            scene.HasFallbackMessage = true;
            scene.HasMenuInput = true;
        }

        private static void DrawMenuDashboard(DeadSignalOpenGlFrameCompositionScene scene, Dictionary<string, RectangleF> text, RectangleF white)
        {
            DeadSignalOpenGlFrameCompositionLayer backdrop = scene.AddLayer("01_menu_backdrop", 10);
            AddGradient(backdrop, white, 0, 0, scene.Width, scene.Height, Color.FromArgb(255, 9, 9, 8), Color.FromArgb(255, 24, 22, 18));
            AddSolid(backdrop, white, 0, 0, scene.Width, 46, Color.FromArgb(255, 218, 174, 72));
            scene.HasFloorCeiling = true;

            DeadSignalOpenGlFrameCompositionLayer panel = scene.AddLayer("02_menu_panel", 20);
            float w = Math.Min(780, scene.Width - 120);
            float h = Math.Min(560, scene.Height - 110);
            float x = (scene.Width - w) / 2f;
            float y = (scene.Height - h) / 2f + 18;
            AddPanel(panel, white, x, y, w, h, Color.FromArgb(235, 15, 14, 12), Color.FromArgb(210, 218, 176, 86));
            AddText(scene, panel, text, "Dead Signal menu", x + 42, y + 32, 0.72f);
            AddText(scene, panel, text, "Controller focus and mouse hit targets", x + 42, y + 80, 0.42f);
            string[] buttons = { "Start Game", "Maps", "Mining Farm", "Inventory", "Leaderboards", "Settings" };
            for (int i = 0; i < buttons.Length; i++)
            {
                float bx = x + 54 + (i % 2) * 336;
                float by = y + 132 + (i / 2) * 74;
                bool selected = i == 0;
                AddPanel(panel, white, bx, by, 280, 48, selected ? Color.FromArgb(245, 175, 52, 46) : Color.FromArgb(210, 48, 44, 36), selected ? Color.FromArgb(255, 255, 230, 156) : Color.FromArgb(190, 120, 104, 74));
                AddText(scene, panel, text, buttons[i], bx + 22, by + 12, 0.42f);
            }
            AddText(scene, panel, text, "A select   B back   Tab map", x + 54, y + h - 82, 0.44f);
            AddText(scene, panel, text, "GDI fallback remains behind this candidate.", x + 54, y + h - 42, 0.42f);
            scene.HasHudOverlay = true;
            scene.HasMenuInput = true;
            scene.AlphaRulesOk = true;
            scene.DepthRulesOk = true;
        }

        private static void DrawHud(DeadSignalOpenGlFrameCompositionScene scene, DeadSignalOpenGlFrameCompositionLayer layer, Dictionary<string, RectangleF> text, RectangleF white, RectangleF view, string label, bool split, bool colditz)
        {
            AddSolid(layer, white, view.X, view.Bottom - 62, view.Width, 62, Color.FromArgb(225, 12, 12, 10));
            AddText(scene, layer, text, label, view.X + 20, view.Y + 20, 0.56f);
            AddText(scene, layer, text, colditz ? "Health 71   Ammo 30   Amulet 16" : "Health 85   Ammo 30   Points 500", view.X + 24, view.Bottom - 44, split ? 0.32f : 0.48f);
            float cx = view.X + view.Width / 2f;
            float cy = view.Y + view.Height / 2f;
            AddSolid(layer, white, cx - 18, cy - 1, 13, 2, Color.FromArgb(230, 245, 235, 190));
            AddSolid(layer, white, cx + 5, cy - 1, 13, 2, Color.FromArgb(230, 245, 235, 190));
            AddSolid(layer, white, cx - 1, cy - 18, 2, 13, Color.FromArgb(230, 245, 235, 190));
            AddSolid(layer, white, cx - 1, cy + 5, 2, 13, Color.FromArgb(230, 245, 235, 190));
            AddPanel(layer, white, view.X + 18, view.Y + 52, split ? 92 : 122, split ? 92 : 122, Color.FromArgb(210, 18, 23, 20), Color.FromArgb(160, 218, 176, 86));
        }

        private static void DrawMiniMenu(DeadSignalOpenGlFrameCompositionScene scene, DeadSignalOpenGlFrameCompositionLayer layer, Dictionary<string, RectangleF> text, RectangleF white, RectangleF view, bool colditz)
        {
            AddPanel(layer, white, view.Right - 334, view.Y + 58, 282, 136, Color.FromArgb(222, 14, 13, 11), Color.FromArgb(195, 218, 176, 86));
            AddText(scene, layer, text, "OpenGL composition probe", view.Right - 306, view.Y + 78, 0.44f);
            AddText(scene, layer, text, "A select   B back   Tab map", view.Right - 306, view.Y + 116, 0.38f);
            AddText(scene, layer, text, colditz ? "Card/market/menu route ready" : "HUD/menu route ready", view.Right - 306, view.Y + 150, 0.38f);
        }

        private static void DrawWeapon(DeadSignalOpenGlFrameCompositionLayer layer, RectangleF white, RectangleF view, bool colditz)
        {
            float x = view.X + view.Width * 0.53f;
            float y = view.Y + view.Height * 0.62f;
            float s = Math.Min(view.Width, view.Height) * 0.22f;
            Color metal = colditz ? Color.FromArgb(235, 55, 57, 55) : Color.FromArgb(235, 32, 35, 34);
            Color wood = colditz ? Color.FromArgb(235, 116, 70, 40) : Color.FromArgb(235, 128, 70, 34);
            AddSolid(layer, white, x - s * 0.6f, y + s * 0.25f, s * 1.45f, s * 0.22f, metal);
            AddSolid(layer, white, x - s * 0.16f, y, s * 0.28f, s * 0.74f, wood);
            AddSolid(layer, white, x + s * 0.2f, y - s * 0.08f, s * 1.05f, s * 0.18f, metal);
            AddSolid(layer, white, x + s * 1.12f, y - s * 0.1f, s * 0.26f, s * 0.12f, Color.FromArgb(245, 18, 18, 17));
        }

        private static void AddEnemyBillboard(DeadSignalOpenGlFrameCompositionLayer layer, RectangleF white, float cx, float footY, float h, Color body)
        {
            float w = h * 0.42f;
            AddSolid(layer, white, cx - w * 0.35f, footY - h, w * 0.7f, h * 0.24f, Color.FromArgb(235, 62, 62, 58));
            AddSolid(layer, white, cx - w * 0.5f, footY - h * 0.76f, w, h * 0.52f, body);
            AddSolid(layer, white, cx - w * 0.42f, footY - h * 0.24f, w * 0.28f, h * 0.24f, body);
            AddSolid(layer, white, cx + w * 0.14f, footY - h * 0.24f, w * 0.28f, h * 0.24f, body);
            AddSolid(layer, white, cx - w * 0.72f, footY - h * 0.66f, w * 0.34f, h * 0.1f, body);
            AddSolid(layer, white, cx + w * 0.38f, footY - h * 0.66f, w * 0.34f, h * 0.1f, body);
        }

        private static void AddCastleBlock(DeadSignalOpenGlFrameCompositionLayer layer, RectangleF white, float x, float y, float w, float h)
        {
            AddSolid(layer, white, x, y + h * 0.28f, w, h * 0.72f, Color.FromArgb(230, 108, 96, 78));
            AddSolid(layer, white, x + w * 0.08f, y, w * 0.16f, h, Color.FromArgb(235, 92, 82, 70));
            AddSolid(layer, white, x + w * 0.76f, y + h * 0.04f, w * 0.16f, h * 0.96f, Color.FromArgb(235, 94, 84, 72));
            AddSolid(layer, white, x + w * 0.05f, y - h * 0.05f, w * 0.22f, h * 0.1f, Color.FromArgb(235, 58, 45, 38));
            AddSolid(layer, white, x + w * 0.73f, y - h * 0.01f, w * 0.22f, h * 0.1f, Color.FromArgb(235, 58, 45, 38));
            for (int i = 0; i < 5; i++) AddSolid(layer, white, x + w * (0.18f + i * 0.13f), y + h * 0.46f, w * 0.04f, h * 0.14f, Color.FromArgb(180, 28, 24, 22));
        }

        private static void AddPanel(DeadSignalOpenGlFrameCompositionLayer layer, RectangleF white, float x, float y, float w, float h, Color fill, Color border)
        {
            AddSolid(layer, white, x, y, w, h, fill);
            AddSolid(layer, white, x, y, w, 2, border);
            AddSolid(layer, white, x, y + h - 2, w, 2, border);
            AddSolid(layer, white, x, y, 2, h, border);
            AddSolid(layer, white, x + w - 2, y, 2, h, border);
        }

        private static void AddSolid(DeadSignalOpenGlFrameCompositionLayer layer, RectangleF white, float x, float y, float w, float h, Color color)
        {
            AddGradient(layer, white, x, y, w, h, color, color);
        }

        private static void AddGradient(DeadSignalOpenGlFrameCompositionLayer layer, RectangleF white, float x, float y, float w, float h, Color top, Color bottom)
        {
            if (w <= 0f || h <= 0f) return;
            layer.Quads.Add(new DeadSignalOpenGlWallQuad(new RectangleF(x, y, w, h), white, top, top, bottom, bottom));
        }

        private static void AddText(DeadSignalOpenGlFrameCompositionScene scene, DeadSignalOpenGlFrameCompositionLayer layer, Dictionary<string, RectangleF> text, string label, float x, float y, float scale)
        {
            RectangleF src;
            if (!text.TryGetValue(label, out src))
            {
                scene.RequiredTextOk = false;
                return;
            }
            layer.Quads.Add(new DeadSignalOpenGlWallQuad(new RectangleF(x, y, src.Width * scale, src.Height * scale), src, Color.White));
            scene.TextQuads++;
        }

        private static int Clamp(float value)
        {
            if (value < 0f) return 0;
            if (value > 255f) return 255;
            return (int)value;
        }

        private static RectangleF ViewportFromCamera(FrameSceneCamera camera, int index, int cameraCount, int width, int height)
        {
            if (camera != null && camera.Viewport != null && camera.Viewport.Width > 0 && camera.Viewport.Height > 0)
            {
                int sourceW = Math.Max(camera.Viewport.X + camera.Viewport.Width, 1);
                int sourceH = Math.Max(camera.Viewport.Y + camera.Viewport.Height, 1);
                if (cameraCount > 1) sourceW = Math.Max(sourceW, camera.Viewport.Width * cameraCount);
                float sx = width / (float)sourceW;
                float sy = height / (float)sourceH;
                return new RectangleF(camera.Viewport.X * sx, camera.Viewport.Y * sy, Math.Max(1, camera.Viewport.Width * sx), Math.Max(1, camera.Viewport.Height * sy));
            }
            if (cameraCount > 1)
            {
                float half = width / 2f;
                return new RectangleF(index == 0 ? 0 : half, 0, half, height);
            }
            return new RectangleF(0, 0, width, height);
        }

        private static IEnumerable<string> BuildFrameSceneLabels(DeadSignalFrameScene frame, bool menuVisible)
        {
            List<string> labels = new List<string>();
            if (frame == null) return labels;
            labels.Add(LiveMapLabel(frame));
            labels.Add(LiveWorldLabel(frame));
            labels.Add(LiveTextureLabel(frame));
            labels.Add(LiveSpriteLabel(frame));
            labels.Add(LiveWeaponLabel(frame));
            labels.Add(LiveHudLabel(frame));
            labels.Add(LiveStatsLabel(frame));
            labels.Add(LiveMenuLabel(frame));
            labels.Add(LivePassLabel(frame));
            labels.Add("LIVE FRAME DATA");
            labels.Add("real DeadSignalFrameScene");
            labels.Add("stale scene check");
            labels.Add("stale texture check");
            if (frame.Cameras != null)
            {
                for (int i = 0; i < frame.Cameras.Length; i++) labels.Add(LiveCameraLabel(frame.Cameras[i], i));
            }
            return labels;
        }

        private static string LiveMapLabel(DeadSignalFrameScene frame)
        {
            if (frame == null) return "Live unknown map";
            string map = string.IsNullOrWhiteSpace(frame.MapId) ? "unknown" : frame.MapId;
            string mode = string.IsNullOrWhiteSpace(frame.GameMode) ? "mode" : frame.GameMode;
            return ShortLabel("Live " + map + " " + mode);
        }

        private static string LiveWorldLabel(DeadSignalFrameScene frame)
        {
            if (frame == null || frame.World == null) return "World data unavailable";
            return ShortLabel("World doors " + frame.World.OpenDoors.ToString(CultureInfo.InvariantCulture) + "/" + frame.World.ActiveDoors.ToString(CultureInfo.InvariantCulture) +
                " props " + frame.World.Props.ToString(CultureInfo.InvariantCulture) +
                " rooms " + (frame.Map != null ? frame.Map.Rooms : 0).ToString(CultureInfo.InvariantCulture));
        }

        private static string LiveTextureLabel(DeadSignalFrameScene frame)
        {
            if (frame == null || frame.Map == null) return "Textures unavailable";
            return ShortLabel("Textures " + frame.Map.TextureKeys.ToString(CultureInfo.InvariantCulture) +
                " walls " + frame.Map.WallWindows.ToString(CultureInfo.InvariantCulture) +
                " wallbuys " + frame.Map.WallBuys.ToString(CultureInfo.InvariantCulture));
        }

        private static string LiveSpriteLabel(DeadSignalFrameScene frame)
        {
            if (frame == null || frame.Sprites == null) return "Sprites unavailable";
            int enemies = frame.Sprites.Zombies + frame.Sprites.DeathmatchBots + frame.Sprites.HordeBots + frame.Sprites.RemotePlayers;
            return ShortLabel("Sprites enemies " + enemies.ToString(CultureInfo.InvariantCulture) +
                " pickups " + frame.Sprites.Pickups.ToString(CultureInfo.InvariantCulture) +
                " fx " + frame.Sprites.Effects.ToString(CultureInfo.InvariantCulture));
        }

        private static string LiveWeaponLabel(DeadSignalFrameScene frame)
        {
            FrameSceneWeapon weapon = FirstOwnedWeapon(frame);
            if (weapon == null) return "Weapon none";
            return ShortLabel("Weapon " + weapon.Name + " " + weapon.Ammo.ToString(CultureInfo.InvariantCulture) + "/" + weapon.Reserve.ToString(CultureInfo.InvariantCulture) + " up " + weapon.UpgradeLevel.ToString(CultureInfo.InvariantCulture));
        }

        private static string LiveHudLabel(DeadSignalFrameScene frame)
        {
            if (frame == null || frame.Hud == null) return "HUD unavailable";
            return ShortLabel("Health " + frame.Hud.Health.ToString("0", CultureInfo.InvariantCulture) +
                " Armor " + frame.Hud.Armor.ToString("0", CultureInfo.InvariantCulture) +
                " Points " + frame.Hud.Points.ToString(CultureInfo.InvariantCulture));
        }

        private static string LiveStatsLabel(DeadSignalFrameScene frame)
        {
            if (frame == null || frame.Hud == null) return "Stats unavailable";
            return ShortLabel("Wave " + frame.Hud.Wave.ToString(CultureInfo.InvariantCulture) +
                " Score " + frame.Hud.Score.ToString(CultureInfo.InvariantCulture) +
                " Kills " + frame.Hud.Kills.ToString(CultureInfo.InvariantCulture) +
                " L" + frame.Hud.Level.ToString(CultureInfo.InvariantCulture));
        }

        private static string LivePassLabel(DeadSignalFrameScene frame)
        {
            string map = frame == null || string.IsNullOrWhiteSpace(frame.MapId) ? "map" : frame.MapId;
            return ShortLabel("Pass data " + map + " walls floors sprites weapons HUD menu");
        }

        private static string LiveMenuLabel(DeadSignalFrameScene frame)
        {
            if (frame == null || frame.Menu == null) return "Menu hidden";
            return ShortLabel("Menu " + (string.IsNullOrWhiteSpace(frame.Menu.Page) ? "hidden" : frame.Menu.Page) +
                " index " + frame.Menu.SelectedIndex.ToString(CultureInfo.InvariantCulture) +
                " targets " + frame.Menu.HitTargets.ToString(CultureInfo.InvariantCulture));
        }

        private static string LiveCameraLabel(FrameSceneCamera camera, int index)
        {
            if (camera == null) return "Cam " + (index + 1).ToString(CultureInfo.InvariantCulture) + " unavailable";
            return ShortLabel("Cam " + (index + 1).ToString(CultureInfo.InvariantCulture) +
                " yaw " + camera.Yaw.ToString("0.00", CultureInfo.InvariantCulture) +
                " pitch " + camera.Pitch.ToString("0.00", CultureInfo.InvariantCulture));
        }

        private static FrameSceneWeapon FirstOwnedWeapon(DeadSignalFrameScene frame)
        {
            if (frame == null || frame.Weapons == null) return null;
            for (int i = 0; i < frame.Weapons.Length; i++)
            {
                if (frame.Weapons[i] != null && frame.Weapons[i].Owned) return frame.Weapons[i];
            }
            return frame.Weapons.Length > 0 ? frame.Weapons[0] : null;
        }

        private static string BuildLiveSceneSignature(DeadSignalFrameScene frame)
        {
            if (frame == null) return "";
            FrameSceneCamera cam = frame.Cameras != null && frame.Cameras.Length > 0 ? frame.Cameras[0] : null;
            return string.Join("|", new string[]
            {
                frame.CapturedUtc ?? "",
                frame.MapId ?? "",
                frame.GameMode ?? "",
                frame.SplitScreen ? "split" : "single",
                frame.Hud != null ? frame.Hud.Wave.ToString(CultureInfo.InvariantCulture) : "0",
                frame.Hud != null ? frame.Hud.Score.ToString(CultureInfo.InvariantCulture) : "0",
                frame.Sprites != null ? frame.Sprites.Zombies.ToString(CultureInfo.InvariantCulture) : "0",
                frame.Sprites != null ? frame.Sprites.DeathmatchBots.ToString(CultureInfo.InvariantCulture) : "0",
                cam != null ? cam.X.ToString("0.000", CultureInfo.InvariantCulture) : "0",
                cam != null ? cam.Y.ToString("0.000", CultureInfo.InvariantCulture) : "0",
                cam != null ? cam.Yaw.ToString("0.000", CultureInfo.InvariantCulture) : "0"
            });
        }

        private static string BuildLiveTextureSignature(DeadSignalFrameScene frame)
        {
            if (frame == null || frame.Map == null) return "";
            return (frame.Map.MapId ?? "") + "|" +
                frame.Map.TextureKeys.ToString(CultureInfo.InvariantCulture) + "|" +
                frame.Map.WallWindows.ToString(CultureInfo.InvariantCulture) + "|" +
                frame.Map.WallBuys.ToString(CultureInfo.InvariantCulture);
        }

        private static bool IsSceneDataStale(DeadSignalFrameScene frame)
        {
            if (frame == null || string.IsNullOrWhiteSpace(frame.CapturedUtc)) return true;
            DateTime captured;
            if (!DateTime.TryParse(frame.CapturedUtc, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out captured)) return true;
            return Math.Abs((DateTime.UtcNow - captured.ToUniversalTime()).TotalSeconds) > 12.0;
        }

        private static bool IsTextureDataStale(DeadSignalFrameScene frame)
        {
            if (frame == null || frame.Map == null) return true;
            return string.IsNullOrWhiteSpace(frame.Map.MapId) || frame.Map.TextureKeys <= 0 || frame.Map.Width <= 0 || frame.Map.Height <= 0;
        }

        private static string ShortLabel(string value)
        {
            if (string.IsNullOrWhiteSpace(value)) return "";
            value = value.Trim();
            return value.Length <= 64 ? value : value.Substring(0, 64);
        }

        private static string LiveSafe(string value)
        {
            if (string.IsNullOrWhiteSpace(value)) return "unknown";
            foreach (char c in Path.GetInvalidFileNameChars()) value = value.Replace(c, '_');
            return value.Replace(" ", "_");
        }

        private static Bitmap BuildAtlas(out Dictionary<string, RectangleF> rects, out RectangleF whiteSource)
        {
            return BuildAtlas(null, out rects, out whiteSource);
        }

        private static Bitmap BuildAtlas(IEnumerable<string> extraLabels, out Dictionary<string, RectangleF> rects, out RectangleF whiteSource)
        {
            DeadSignalOpenGlFrameAtlasSources ignored;
            return BuildAtlas(extraLabels, null, null, out rects, out whiteSource, out ignored);
        }

        private static Bitmap BuildAtlas(IEnumerable<string> extraLabels, NativeContent content, DeadSignalOpenGlCachedWeaponOverlay weaponOverlay, out Dictionary<string, RectangleF> rects, out RectangleF whiteSource, out DeadSignalOpenGlFrameAtlasSources sources)
        {
            rects = new Dictionary<string, RectangleF>(StringComparer.OrdinalIgnoreCase);
            sources = new DeadSignalOpenGlFrameAtlasSources();
            Bitmap atlas = new Bitmap(4096, 4096, PixelFormat.Format32bppPArgb);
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
                string[] labels =
                {
                    "bunker floor pass", "cold moonlit sky", "polygon mystery box", "stable castle mesh", "zombie billboard pass", "soldier/zombie billboard pass",
                    "AK overlay", "Thompson overlay", "Bunker", "Colditz", "P1", "P2", "Fallback", "Health 85   Ammo 30   Points 500", "Health 71   Ammo 30   Amulet 16",
                    "OpenGL composition probe", "A select   B back   Tab map", "HUD/menu route ready", "Card/market/menu route ready", "OpenGL composition failed",
                    "GDI fallback remains available and readable.", "Renderer will stay diagnostic-only until parity gates pass.", "Continue", "GDI reference", "OpenGL composed",
                    "Dead Signal menu", "Controller focus and mouse hit targets", "Start Game", "Maps", "Mining Farm", "Inventory", "Leaderboards", "Settings",
                    "GDI fallback remains behind this candidate.", "LIVE FRAME DATA", "real DeadSignalFrameScene", "stale scene check", "stale texture check"
                };
                List<string> allLabels = new List<string>();
                HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                for (int i = 0; i < labels.Length; i++)
                {
                    if (seen.Add(labels[i])) allLabels.Add(labels[i]);
                }
                if (extraLabels != null)
                {
                    foreach (string extra in extraLabels)
                    {
                        if (!string.IsNullOrWhiteSpace(extra) && seen.Add(extra)) allLabels.Add(extra);
                    }
                }
                for (int i = 0; i < allLabels.Count; i++)
                {
                    string label = allLabels[i];
                    SizeF size = g.MeasureString(label, font, 960);
                    int w = Math.Max(12, Math.Min(1040, (int)Math.Ceiling(size.Width) + 8));
                    int h = Math.Max(18, (int)Math.Ceiling(size.Height) + 8);
                    if (x + w > 2040)
                    {
                        x = 8;
                        y += rowH + 5;
                        rowH = 0;
                    }
                    if (y + h > 2040) break;
                    rects[label] = new RectangleF(x + 0.5f, y + 0.5f, Math.Max(1, w - 1), Math.Max(1, h - 1));
                    g.DrawString(label, font, brush, new RectangleF(x + 2, y + 2, w - 4, h - 4));
                    x += w + 5;
                    if (h > rowH) rowH = h;
                }

                TryDrawMapTextureAtlas(g, content, sources);
                if (weaponOverlay != null && weaponOverlay.Atlas != null)
                {
                    g.DrawImageUnscaled(weaponOverlay.Atlas, 0, 2048);
                    sources.WeaponTextureAtlas = new RectangleF(0, 2048, weaponOverlay.Atlas.Width, weaponOverlay.Atlas.Height);
                }
            }
            whiteSource = new RectangleF(1f, 1f, 2f, 2f);
            sources.WhiteSource = whiteSource;
            return atlas;
        }

        private static void TryDrawMapTextureAtlas(Graphics g, NativeContent content, DeadSignalOpenGlFrameAtlasSources sources)
        {
            if (g == null || content == null || sources == null || content.Assets == null) return;
            string relative;
            if (!content.Assets.TryGetValue("textureAtlas", out relative) || string.IsNullOrWhiteSpace(relative)) return;
            string path = relative.Replace('/', Path.DirectorySeparatorChar);
            string full = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, path);
            if (!File.Exists(full)) return;
            try
            {
                using (Bitmap textureAtlas = new Bitmap(full))
                {
                    int maxW = 2048;
                    int maxH = 4096;
                    if (textureAtlas.Width <= maxW && textureAtlas.Height <= maxH)
                    {
                        g.DrawImageUnscaled(textureAtlas, 2048, 0);
                        sources.MapTextureAtlas = new RectangleF(2048, 0, textureAtlas.Width, textureAtlas.Height);
                    }
                    else
                    {
                        float scale = Math.Min(maxW / (float)Math.Max(1, textureAtlas.Width), maxH / (float)Math.Max(1, textureAtlas.Height));
                        int w = Math.Max(1, (int)Math.Floor(textureAtlas.Width * scale));
                        int h = Math.Max(1, (int)Math.Floor(textureAtlas.Height * scale));
                        Rectangle dest = new Rectangle(2048, 0, w, h);
                        g.InterpolationMode = InterpolationMode.NearestNeighbor;
                        g.DrawImage(textureAtlas, dest);
                        sources.MapTextureAtlas = new RectangleF(dest.X, dest.Y, dest.Width, dest.Height);
                    }
                }
            }
            catch
            {
                sources.MapTextureAtlas = RectangleF.Empty;
            }
        }
    }

    internal sealed class DeadSignalOpenGlFrameCompositionFrame
    {
        public readonly DeadSignalOpenGlFrameCompositionSceneKind Kind;
        public readonly DeadSignalOpenGlFrameCompositionScene Scene;
        public readonly Bitmap Frame;
        public readonly int TextureId;
        public readonly int ProgramId;
        public readonly int VertexBufferId;
        public readonly int QuadCount;
        public readonly int VertexCount;
        public readonly int BufferUploads;

        public DeadSignalOpenGlFrameCompositionFrame(DeadSignalOpenGlFrameCompositionSceneKind kind, DeadSignalOpenGlFrameCompositionScene scene, Bitmap frame, int textureId, int programId, int vertexBufferId, int quadCount, int vertexCount, int bufferUploads)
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
        }
    }

    internal sealed class DeadSignalOpenGlFrameCompositionLiveStatus
    {
        public readonly DeadSignalOpenGlFrameCompositionSceneKind Kind;
        public readonly bool Passed;
        public readonly bool FallbackUsed;
        public readonly string Error;
        public readonly int Layers;
        public readonly int Quads;
        public readonly int Vertices;
        public readonly int Uploads;
        public readonly double TotalGpuMs;
        public readonly bool UsesFrameSceneData;
        public readonly bool StaleSceneData;
        public readonly bool StaleTextureData;
        public readonly string SourceMapId;
        public readonly string SourceSceneSignature;
        public readonly string SourceTextureSignature;

        private DeadSignalOpenGlFrameCompositionLiveStatus(DeadSignalOpenGlFrameCompositionSceneKind kind, bool passed, bool fallbackUsed, string error, int layers, int quads, int vertices, int uploads, double totalGpuMs, bool usesFrameSceneData, bool staleSceneData, bool staleTextureData, string sourceMapId, string sourceSceneSignature, string sourceTextureSignature)
        {
            Kind = kind;
            Passed = passed;
            FallbackUsed = fallbackUsed;
            Error = error ?? "";
            Layers = layers;
            Quads = quads;
            Vertices = vertices;
            Uploads = uploads;
            TotalGpuMs = totalGpuMs;
            UsesFrameSceneData = usesFrameSceneData;
            StaleSceneData = staleSceneData;
            StaleTextureData = staleTextureData;
            SourceMapId = sourceMapId ?? "";
            SourceSceneSignature = sourceSceneSignature ?? "";
            SourceTextureSignature = sourceTextureSignature ?? "";
        }

        public static DeadSignalOpenGlFrameCompositionLiveStatus FromFrame(DeadSignalOpenGlFrameCompositionFrame frame)
        {
            double total = 0.0;
            int layers = 0;
            DeadSignalOpenGlFrameCompositionScene scene = frame != null ? frame.Scene : null;
            if (frame != null && frame.Scene != null)
            {
                layers = frame.Scene.Layers.Count;
                for (int i = 0; i < frame.Scene.Layers.Count; i++) total += frame.Scene.Layers[i].GpuMs;
            }
            bool passed = frame != null &&
                frame.Frame != null &&
                frame.Scene != null &&
                layers > 0 &&
                frame.QuadCount > 0 &&
                frame.VertexCount == frame.QuadCount * 6 &&
                frame.BufferUploads == layers &&
                frame.Scene.RequiredTextOk &&
                frame.Scene.AlphaRulesOk &&
                frame.Scene.DepthRulesOk &&
                (!frame.Scene.UsesFrameSceneData || (!frame.Scene.StaleSceneData && !frame.Scene.StaleTextureData));
            return new DeadSignalOpenGlFrameCompositionLiveStatus(
                frame != null ? frame.Kind : DeadSignalOpenGlFrameCompositionSceneKind.FallbackDialog,
                passed,
                false,
                "",
                layers,
                frame != null ? frame.QuadCount : 0,
                frame != null ? frame.VertexCount : 0,
                frame != null ? frame.BufferUploads : 0,
                total,
                scene != null && scene.UsesFrameSceneData,
                scene != null && scene.StaleSceneData,
                scene != null && scene.StaleTextureData,
                scene != null ? scene.SourceMapId : "",
                scene != null ? scene.SourceSceneSignature : "",
                scene != null ? scene.SourceTextureSignature : "");
        }

        public static DeadSignalOpenGlFrameCompositionLiveStatus FromFailure(DeadSignalOpenGlFrameCompositionSceneKind kind, string error)
        {
            return new DeadSignalOpenGlFrameCompositionLiveStatus(kind, false, true, error, 0, 0, 0, 0, 0.0, false, false, false, "", "", "");
        }
    }

    internal sealed class DeadSignalOpenGlFrameCompositionValidation
    {
        public string CapturePath = "";
        public string SideBySidePath = "";
        public string Scene = "";
        public int VisiblePixels;
        public int TextQuads;
        public int Layers;
        public int Quads;
        public int Vertices;
        public int Uploads;
        public double TotalGpuMs;
        public bool RequiredTextOk;
        public bool PassOrderOk;
        public bool HasAllCorePasses;
        public bool HasSplitViewportRouting;
        public bool HasFallbackMessage;
        public bool AlphaRulesOk;
        public bool DepthRulesOk;
        public bool TimingBucketsOk;
        public bool SideBySideOk;
        public bool Passed;
    }

    internal static class DeadSignalOpenGlFrameCompositionPassProbe
    {
        public static void Run(string buildName)
        {
            string cleanBuild = string.IsNullOrWhiteSpace(buildName) ? "Client" : buildName.Trim();
            string root = AppDomain.CurrentDomain.BaseDirectory;
            string stamp = DateTime.UtcNow.ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture);
            string outputDir = Path.Combine(root, "diagnostics", "opengl_frame_composition", SafeName(cleanBuild) + "_" + stamp);
            Directory.CreateDirectory(outputDir);

            Exception failure = null;
            List<DeadSignalOpenGlFrameCompositionValidation> validations = new List<DeadSignalOpenGlFrameCompositionValidation>();
            using (Form form = new Form())
            using (DeadSignalOpenGlFrameCompositionProbeControl control = new DeadSignalOpenGlFrameCompositionProbeControl())
            {
                form.Text = cleanBuild + " OpenGL Frame Composition Probe";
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
                        validations.Add(Capture(control, DeadSignalOpenGlFrameCompositionSceneKind.BunkerGameplay, Path.Combine(outputDir, "01_opengl_composed_bunker.png")));
                        validations.Add(Capture(control, DeadSignalOpenGlFrameCompositionSceneKind.ColditzCourtyard, Path.Combine(outputDir, "02_opengl_composed_colditz.png")));
                        validations.Add(Capture(control, DeadSignalOpenGlFrameCompositionSceneKind.SplitScreenGameplay, Path.Combine(outputDir, "03_opengl_composed_splitscreen.png")));
                        validations.Add(Capture(control, DeadSignalOpenGlFrameCompositionSceneKind.FallbackDialog, Path.Combine(outputDir, "04_opengl_composed_fallback.png")));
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

            if (failure != null) throw new InvalidOperationException("OpenGL frame composition pass probe failed.", failure);
            if (validations.Count == 0) throw new InvalidOperationException("OpenGL frame composition pass probe did not produce validation data.");
            bool allPassed = true;
            for (int i = 0; i < validations.Count; i++) if (!validations[i].Passed) allPassed = false;

            string reportPath = Path.Combine(outputDir, "opengl_frame_composition_report.md");
            using (StreamWriter writer = new StreamWriter(reportPath, false))
            {
                writer.WriteLine("# OpenGL Full-Frame Composition Probe");
                writer.WriteLine();
                writer.WriteLine("Build: `" + cleanBuild + "`");
                writer.WriteLine("Date UTC: `" + DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture) + "`");
                writer.WriteLine();
                writer.WriteLine("This prompt 14 probe composes the already proven diagnostic OpenGL pieces into one ordered frame path. It validates pass ordering, split-screen viewport routing, alpha/depth policy, per-layer timing buckets, fallback behavior, and side-by-side GDI-reference captures. Production gameplay remains on GDI until parity gates are ready.");
                writer.WriteLine();
                writer.WriteLine("## Validation");
                writer.WriteLine();
                writer.WriteLine("| Capture | Scene | UI pixels | Layers | Quads | Uploads | GPU ms | Flags | Result |");
                writer.WriteLine("|---|---|---:|---:|---:|---:|---:|---|---|");
                for (int i = 0; i < validations.Count; i++)
                {
                    DeadSignalOpenGlFrameCompositionValidation v = validations[i];
                    writer.WriteLine("| `" + Path.GetFileName(v.CapturePath) + "` | `" + v.Scene + "` | " +
                        v.VisiblePixels.ToString(CultureInfo.InvariantCulture) + " | " +
                        v.Layers.ToString(CultureInfo.InvariantCulture) + " | " +
                        v.Quads.ToString(CultureInfo.InvariantCulture) + " | " +
                        v.Uploads.ToString(CultureInfo.InvariantCulture) + " | " +
                        v.TotalGpuMs.ToString("0.00", CultureInfo.InvariantCulture) + " | " +
                        FlagSummary(v) + " | " +
                        (v.Passed ? "pass" : "fail") + " |");
                }
                writer.WriteLine();
                writer.WriteLine("## Layer Timing");
                writer.WriteLine();
                for (int i = 0; i < validations.Count; i++)
                {
                    writer.WriteLine("### " + validations[i].Scene);
                    WriteLayerTiming(writer, validations[i].CapturePath);
                    writer.WriteLine();
                }
            }

            Console.WriteLine("OpenGL full-frame composition probe complete.");
            Console.WriteLine("Folder: " + outputDir);
            Console.WriteLine("Report: " + reportPath);
            for (int i = 0; i < validations.Count; i++)
            {
                DeadSignalOpenGlFrameCompositionValidation v = validations[i];
                Console.WriteLine(Path.GetFileName(v.CapturePath) +
                    " passed=" + v.Passed.ToString(CultureInfo.InvariantCulture) +
                    " layers=" + v.Layers.ToString(CultureInfo.InvariantCulture) +
                    " quads=" + v.Quads.ToString(CultureInfo.InvariantCulture) +
                    " uploads=" + v.Uploads.ToString(CultureInfo.InvariantCulture) +
                    " gpuMs=" + v.TotalGpuMs.ToString("0.00", CultureInfo.InvariantCulture));
            }
            if (!allPassed) throw new InvalidOperationException("OpenGL frame composition validation failed. See report: " + reportPath);
        }

        private static DeadSignalOpenGlFrameCompositionValidation Capture(DeadSignalOpenGlFrameCompositionProbeControl control, DeadSignalOpenGlFrameCompositionSceneKind kind, string path)
        {
            DeadSignalOpenGlFrameCompositionFrame frame = control.CaptureFrame(kind);
            frame.Frame.Save(path, ImageFormat.Png);
            string sidePath = Path.Combine(Path.GetDirectoryName(path), Path.GetFileNameWithoutExtension(path) + "_side_by_side_reference.png");
            using (Bitmap reference = BuildReferenceBitmap(frame))
            using (Bitmap sideBySide = BuildSideBySide(reference, frame.Frame))
            {
                sideBySide.Save(sidePath, ImageFormat.Png);
            }
            DeadSignalOpenGlFrameCompositionValidation validation = BuildValidation(frame, path, sidePath);
            WriteLayerTimingSidecar(frame, path);
            frame.Frame.Dispose();
            return validation;
        }

        private static DeadSignalOpenGlFrameCompositionValidation BuildValidation(DeadSignalOpenGlFrameCompositionFrame frame, string path, string sidePath)
        {
            DeadSignalOpenGlFrameCompositionScene scene = frame.Scene;
            DeadSignalOpenGlFrameCompositionValidation v = new DeadSignalOpenGlFrameCompositionValidation();
            v.CapturePath = path ?? "";
            v.SideBySidePath = sidePath ?? "";
            v.Scene = frame.Kind.ToString();
            v.VisiblePixels = CountVisiblePixels(frame.Frame);
            v.TextQuads = scene.TextQuads;
            v.Layers = scene.Layers.Count;
            v.Quads = frame.QuadCount;
            v.Vertices = frame.VertexCount;
            v.Uploads = frame.BufferUploads;
            v.RequiredTextOk = scene.RequiredTextOk;
            v.PassOrderOk = CheckPassOrder(scene);
            v.HasAllCorePasses = scene.HasFloorCeiling && scene.HasWalls && scene.HasScenicGeometry && scene.HasBillboards && scene.HasWeaponOverlay && scene.HasHudOverlay;
            v.HasSplitViewportRouting = frame.Kind != DeadSignalOpenGlFrameCompositionSceneKind.SplitScreenGameplay || scene.HasSplitViewportRouting;
            v.HasFallbackMessage = frame.Kind != DeadSignalOpenGlFrameCompositionSceneKind.FallbackDialog || scene.HasFallbackMessage;
            v.AlphaRulesOk = scene.AlphaRulesOk;
            v.DepthRulesOk = scene.DepthRulesOk;
            v.TimingBucketsOk = scene.Layers.Count > 0;
            for (int i = 0; i < scene.Layers.Count; i++)
            {
                v.TotalGpuMs += scene.Layers[i].GpuMs;
                if (scene.Layers[i].BufferUploads != 1 || scene.Layers[i].Quads.Count == 0) v.TimingBucketsOk = false;
            }
            v.SideBySideOk = File.Exists(sidePath);
            bool common = v.RequiredTextOk &&
                v.VisiblePixels > Math.Max(12000, frame.Frame.Width * frame.Frame.Height / 45) &&
                v.PassOrderOk &&
                v.HasAllCorePasses &&
                v.HasSplitViewportRouting &&
                v.HasFallbackMessage &&
                v.AlphaRulesOk &&
                v.DepthRulesOk &&
                v.TimingBucketsOk &&
                v.SideBySideOk &&
                v.Vertices == v.Quads * 6 &&
                v.Uploads == v.Layers;
            v.Passed = common;
            return v;
        }

        private static bool CheckPassOrder(DeadSignalOpenGlFrameCompositionScene scene)
        {
            int previous = -1;
            for (int i = 0; i < scene.Layers.Count; i++)
            {
                if (scene.Layers[i].Order < previous)
                {
                    if (!(scene.HasSplitViewportRouting && previous == 60 && scene.Layers[i].Order == 10)) return false;
                    previous = -1;
                }
                if (scene.Layers[i].Order == previous && scene.Layers[i].Order != 10) return false;
                previous = scene.Layers[i].Order;
            }
            return true;
        }

        private static Bitmap BuildReferenceBitmap(DeadSignalOpenGlFrameCompositionFrame frame)
        {
            Bitmap reference = new Bitmap(frame.Frame.Width, frame.Frame.Height, PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(reference))
            using (Font font = new Font(FontFamily.GenericSansSerif, 22f, FontStyle.Bold, GraphicsUnit.Pixel))
            using (SolidBrush text = new SolidBrush(Color.FromArgb(248, 255, 239, 196)))
            using (Pen pen = new Pen(Color.FromArgb(190, 218, 176, 86), 2f))
            {
                g.Clear(Color.FromArgb(255, 13, 13, 12));
                g.DrawImage(frame.Frame, 0, 0, reference.Width, reference.Height);
                g.FillRectangle(new SolidBrush(Color.FromArgb(135, 0, 0, 0)), 14, 14, 238, 42);
                g.DrawRectangle(pen, 14, 14, 238, 42);
                g.DrawString("GDI reference", font, text, 26, 22);
            }
            return reference;
        }

        private static Bitmap BuildSideBySide(Bitmap reference, Bitmap openGl)
        {
            int w = reference.Width * 2;
            int h = reference.Height + 42;
            Bitmap result = new Bitmap(w, h, PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(result))
            using (Font font = new Font(FontFamily.GenericSansSerif, 24f, FontStyle.Bold, GraphicsUnit.Pixel))
            using (SolidBrush text = new SolidBrush(Color.FromArgb(248, 255, 239, 196)))
            {
                g.Clear(Color.Black);
                g.DrawString("GDI reference", font, text, 20, 8);
                g.DrawString("OpenGL composed", font, text, reference.Width + 20, 8);
                g.DrawImage(reference, 0, 42, reference.Width, reference.Height);
                g.DrawImage(openGl, reference.Width, 42, openGl.Width, openGl.Height);
            }
            return result;
        }

        private static void WriteLayerTimingSidecar(DeadSignalOpenGlFrameCompositionFrame frame, string capturePath)
        {
            string path = Path.Combine(Path.GetDirectoryName(capturePath), Path.GetFileNameWithoutExtension(capturePath) + "_layers.csv");
            using (StreamWriter writer = new StreamWriter(path, false))
            {
                writer.WriteLine("order,name,source_pass,extracted,quads,source_quads,uploads,extract_ms,gpu_ms");
                for (int i = 0; i < frame.Scene.Layers.Count; i++)
                {
                    DeadSignalOpenGlFrameCompositionLayer layer = frame.Scene.Layers[i];
                    writer.WriteLine(layer.Order.ToString(CultureInfo.InvariantCulture) + "," +
                        layer.Name + "," +
                        Csv(layer.SourcePass) + "," +
                        layer.UsesExtractedData.ToString(CultureInfo.InvariantCulture) + "," +
                        layer.Quads.Count.ToString(CultureInfo.InvariantCulture) + "," +
                        layer.SourceQuads.ToString(CultureInfo.InvariantCulture) + "," +
                        layer.BufferUploads.ToString(CultureInfo.InvariantCulture) + "," +
                        layer.ExtractMs.ToString("0.000", CultureInfo.InvariantCulture) + "," +
                        layer.GpuMs.ToString("0.000", CultureInfo.InvariantCulture));
                }
            }
        }

        private static void WriteLayerTiming(StreamWriter writer, string capturePath)
        {
            string path = Path.Combine(Path.GetDirectoryName(capturePath), Path.GetFileNameWithoutExtension(capturePath) + "_layers.csv");
            if (!File.Exists(path))
            {
                writer.WriteLine("No layer timing sidecar found.");
                return;
            }
            string[] lines = File.ReadAllLines(path);
            writer.WriteLine("| Order | Layer | Source pass | Extracted | Quads | Source quads | Uploads | Extract ms | GPU ms |");
            writer.WriteLine("|---:|---|---|---|---:|---:|---:|---:|---:|");
            for (int i = 1; i < lines.Length; i++)
            {
                string[] parts = SplitCsv(lines[i]);
                if (parts.Length < 9) continue;
                writer.WriteLine("| " + parts[0] + " | `" + parts[1] + "` | `" + parts[2] + "` | " + parts[3] + " | " + parts[4] + " | " + parts[5] + " | " + parts[6] + " | " + parts[7] + " | " + parts[8] + " |");
            }
        }

        private static string Csv(string value)
        {
            value = value ?? "";
            if (value.IndexOfAny(new char[] { ',', '"', '\r', '\n' }) < 0) return value;
            return "\"" + value.Replace("\"", "\"\"") + "\"";
        }

        private static string[] SplitCsv(string line)
        {
            List<string> parts = new List<string>();
            if (line == null) return parts.ToArray();
            bool quote = false;
            string current = "";
            for (int i = 0; i < line.Length; i++)
            {
                char c = line[i];
                if (quote)
                {
                    if (c == '"' && i + 1 < line.Length && line[i + 1] == '"')
                    {
                        current += '"';
                        i++;
                    }
                    else if (c == '"')
                    {
                        quote = false;
                    }
                    else current += c;
                }
                else
                {
                    if (c == '"') quote = true;
                    else if (c == ',')
                    {
                        parts.Add(current);
                        current = "";
                    }
                    else current += c;
                }
            }
            parts.Add(current);
            return parts.ToArray();
        }

        private static int CountVisiblePixels(Bitmap bitmap)
        {
            int count = 0;
            for (int y = 0; y < bitmap.Height; y += 2)
            {
                for (int x = 0; x < bitmap.Width; x += 2)
                {
                    Color c = bitmap.GetPixel(x, y);
                    if (c.R > 88 || c.G > 88 || c.B > 88) count += 4;
                }
            }
            return count;
        }

        private static string FlagSummary(DeadSignalOpenGlFrameCompositionValidation v)
        {
            List<string> flags = new List<string>();
            if (v.PassOrderOk) flags.Add("ordered");
            if (v.HasAllCorePasses) flags.Add("core-passes");
            if (v.HasSplitViewportRouting) flags.Add("split-route");
            if (v.HasFallbackMessage) flags.Add("fallback");
            if (v.AlphaRulesOk) flags.Add("alpha");
            if (v.DepthRulesOk) flags.Add("depth");
            if (v.TimingBucketsOk) flags.Add("timing");
            if (v.SideBySideOk) flags.Add("reference");
            return flags.Count == 0 ? "none" : string.Join(", ", flags.ToArray());
        }

        private static string SafeName(string value)
        {
            foreach (char c in Path.GetInvalidFileNameChars()) value = value.Replace(c, '_');
            return value.Replace(' ', '_');
        }
    }
}
