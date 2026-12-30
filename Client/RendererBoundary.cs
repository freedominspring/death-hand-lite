using System;
using System.Drawing;
using System.Collections.Generic;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace DeadSignalNative
{
    internal sealed class DeadSignalRenderPresentContext
    {
        public readonly Bitmap Frame;
        public readonly Rectangle Destination;
        public readonly bool FastGameplayScale;
        public readonly Control Host;
        public readonly bool MenuVisible;
        public readonly DeadSignalFrameScene Scene;
        public readonly double RenderScale;
        public readonly string TextureFiltering;
        public readonly bool DiagnosticOverlay;
        public readonly bool VSync;
        public readonly SmpDirectFrame Smp;
        public readonly ShooterDirectFrame Shooter;
        internal Bitmap WindowFrame;
        internal Bitmap WindowOverlay;
        internal int WindowOverlayRevision;

        public DeadSignalRenderPresentContext(Bitmap frame, Rectangle destination, bool fastGameplayScale)
            : this(frame, destination, fastGameplayScale, null, false, null)
        {
        }

        public DeadSignalRenderPresentContext(Bitmap frame, Rectangle destination, bool fastGameplayScale, Control host, bool menuVisible)
            : this(frame, destination, fastGameplayScale, host, menuVisible, null)
        {
        }

        public DeadSignalRenderPresentContext(Bitmap frame, Rectangle destination, bool fastGameplayScale, Control host, bool menuVisible, DeadSignalFrameScene scene)
            : this(frame, destination, fastGameplayScale, host, menuVisible, scene, 1.0, DeadSignalRendererSettings.FilterNearest, false)
        {
        }

        public DeadSignalRenderPresentContext(Bitmap frame, Rectangle destination, bool fastGameplayScale, Control host, bool menuVisible, DeadSignalFrameScene scene, double renderScale, string textureFiltering, bool diagnosticOverlay)
            : this(frame, destination, fastGameplayScale, host, menuVisible, scene, renderScale, textureFiltering, diagnosticOverlay, false)
        {
        }

        public DeadSignalRenderPresentContext(Bitmap frame, Rectangle destination, bool fastGameplayScale, Control host, bool menuVisible, DeadSignalFrameScene scene, double renderScale, string textureFiltering, bool diagnosticOverlay, bool vSync, SmpDirectFrame smp=null, ShooterDirectFrame shooter=null)
        {
            Frame = frame;
            Destination = destination;
            FastGameplayScale = fastGameplayScale;
            Host = host;
            MenuVisible = menuVisible;
            Scene = scene;
            RenderScale = DeadSignalRendererSettings.NormalizeRenderScaleValue(renderScale);
            TextureFiltering = DeadSignalRendererSettings.NormalizeTextureFiltering(textureFiltering);
            DiagnosticOverlay = diagnosticOverlay;
            VSync = vSync;
            Smp = smp;
            Shooter = shooter;
        }
    }

    internal interface IDeadSignalRenderer : IDisposable
    {
        string Id { get; }
        string Label { get; }
        void Present(Graphics target, DeadSignalRenderPresentContext context);
    }

    internal sealed class GdiDeadSignalRenderer : IDeadSignalRenderer
    {
        private Bitmap scaledFrame;
        private int scaledFrameWidth;
        private int scaledFrameHeight;

        public string Id { get { return DeadSignalRendererSettings.Gdi; } }
        public string Label { get { return "GDI"; } }

        public void Present(Graphics target, DeadSignalRenderPresentContext context)
        {
            if (target == null || context == null || context.Frame == null) return;
            if(context.Smp!=null) context.Smp.EnsureCpuFrame();
            if(context.Shooter!=null) context.Shooter.EnsureCpuFrame();
            double renderScale = DeadSignalRendererSettings.NormalizeRenderScaleValue(context.RenderScale);
            bool scaledPresentation = renderScale < 0.995 && context.Destination.Width > 16 && context.Destination.Height > 16;
            bool nativePresented = false;
            if (NativeFramePresenter.Enabled && !scaledPresentation && DeadSignalRendererSettings.NormalizeTextureFiltering(context.TextureFiltering) == DeadSignalRendererSettings.FilterNearest)
            {
                nativePresented = NativeFramePresenter.Present(target, context.Frame, context.Destination, !context.FastGameplayScale);
            }
            if (nativePresented) return;

            target.CompositingQuality = context.FastGameplayScale ? CompositingQuality.HighSpeed : CompositingQuality.HighQuality;
            target.SmoothingMode = context.FastGameplayScale ? SmoothingMode.None : SmoothingMode.AntiAlias;
            target.InterpolationMode = InterpolationModeFor(context);
            target.PixelOffsetMode = PixelOffsetMode.Half;
            if (scaledPresentation)
            {
                int scaledWidth = Math.Max(1, (int)Math.Round(context.Frame.Width * renderScale));
                int scaledHeight = Math.Max(1, (int)Math.Round(context.Frame.Height * renderScale));
                EnsureScaledFrame(scaledWidth, scaledHeight);
                using (Graphics g = Graphics.FromImage(scaledFrame))
                {
                    g.CompositingQuality = CompositingQuality.HighSpeed;
                    g.SmoothingMode = SmoothingMode.None;
                    g.InterpolationMode = InterpolationMode.NearestNeighbor;
                    g.PixelOffsetMode = PixelOffsetMode.Half;
                    g.DrawImage(context.Frame, new Rectangle(0, 0, scaledFrame.Width, scaledFrame.Height));
                }
                target.DrawImage(scaledFrame, context.Destination);
            }
            else
            {
                target.DrawImage(context.Frame, context.Destination);
            }
        }

        public void Dispose()
        {
            if (scaledFrame != null)
            {
                scaledFrame.Dispose();
                scaledFrame = null;
            }
        }

        private void EnsureScaledFrame(int width, int height)
        {
            if (scaledFrame != null && scaledFrameWidth == width && scaledFrameHeight == height) return;
            if (scaledFrame != null) scaledFrame.Dispose();
            scaledFrameWidth = width;
            scaledFrameHeight = height;
            scaledFrame = new Bitmap(scaledFrameWidth, scaledFrameHeight, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
        }

        private static InterpolationMode InterpolationModeFor(DeadSignalRenderPresentContext context)
        {
            string filtering = DeadSignalRendererSettings.NormalizeTextureFiltering(context != null ? context.TextureFiltering : "");
            if (filtering == DeadSignalRendererSettings.FilterLinear) return InterpolationMode.HighQualityBilinear;
            if (context != null && context.FastGameplayScale) return InterpolationMode.NearestNeighbor;
            if (context != null && context.Destination.Width == context.Frame.Width && context.Destination.Height == context.Frame.Height) return InterpolationMode.NearestNeighbor;
            return InterpolationMode.NearestNeighbor;
        }
    }

    internal sealed class ExperimentalGpuDeadSignalRenderer : IDeadSignalRenderer
    {
        private readonly GdiDeadSignalRenderer fallback = new GdiDeadSignalRenderer();
        private DeadSignalOpenGlClearControl clearControl;
        private GpuSpritePassControl spriteOverlayControl;
        private GpuUiPassControl uiOverlayControl;
        private GpuWallPassControl wallOverlayControl;
        private GpuFloorCeilingPassControl floorOverlayControl;
        private GpuBillboardPassControl billboardOverlayControl;
        private GpuWeaponPassControl weaponOverlayControl;
        private GpuColditzCastlePassControl castleOverlayControl;
        private GpuWorldPropPassControl propOverlayControl;
        private GpuPostEffectsPassControl postFxOverlayControl;
        private GpuSplitScreenViewportPassControl splitOverlayControl;
        private GpuMultiplayerParityPassControl multiplayerOverlayControl;
        private DeadSignalOpenGlFrameCompositionProbeControl openGlCompositionLiveControl;
        private DeadSignalOpenGlProductionPresentControl productionPresentControl;
        private readonly Color fallbackClear = Color.FromArgb(9, 28, 36);
        private bool compatibilityNoticeReported;
        private bool liveCandidateFallbackReported;
        private bool productionPresentFallbackReported;
        private Bitmap currentWindowOverlay;
        private int currentWindowOverlayRevision = -1;

        public string Id { get { return DeadSignalRendererSettings.ExperimentalGpu; } }
        public string Label { get { return "Experimental GPU"; } }
        internal DeadSignalOpenGlProductionPresentStatus LastLiveStatus { get; private set; }
        internal bool LiveSurfaceVisible { get { return productionPresentControl != null && productionPresentControl.Visible; } }

        // Called synchronously when a new gameplay frame is ready. The opaque GL
        // child covers its parent, so parent WM_PAINT is not a reliable frame pump.
        internal bool TryPresentLive(DeadSignalRenderPresentContext context)
        {
            if (context == null) return false;
            if (OpenGlProductionPresentEnabled())
            {
                HideClearControl();
                HideSpriteOverlayControl();
                HideUiOverlayControl();
                HideWallOverlayControl();
                HideFloorOverlayControl();
                HideBillboardOverlayControl();
                HideWeaponOverlayControl();
                HideCastleOverlayControl();
                HidePropOverlayControl();
                HidePostFxOverlayControl();
                HideSplitOverlayControl();
                HideMultiplayerOverlayControl();
                HideOpenGlCompositionLiveControl();
                if (OpenGlProductionPresentForceFallbackEnabled() || (context.MenuVisible && context.WindowFrame == null) ||
                    context.Host == null || context.Destination.Width <= 0 || context.Destination.Height <= 0 || context.Frame == null)
                {
                    HideProductionPresentControl();
                    if (OpenGlProductionPresentForceFallbackEnabled() && !productionPresentFallbackReported)
                    {
                        productionPresentFallbackReported = true;
                        DeadSignalRendererSettings.ReportNotice("Production OpenGL present forced to fallback; GDI remains active.");
                    }
                    return false;
                }
                string compatibilityReason;
                if (!DeadSignalOpenGlRuntimeCompatibility.AllowsProductionPresent(context.Host, out compatibilityReason))
                {
                    HideProductionPresentControl();
                    if (!productionPresentFallbackReported)
                    {
                        productionPresentFallbackReported = true;
                        DeadSignalRendererSettings.ReportFallbackDiagnostic("compatibility_probe", compatibilityReason, null);
                        DeadSignalRendererSettings.ReportNotice("OpenGL present compatibility check failed; GDI fallback remains active. " + compatibilityReason);
                    }
                    return false;
                }
                if (!EnsureProductionPresentControl(context.Host))
                {
                    HideProductionPresentControl();
                    if (!productionPresentFallbackReported)
                    {
                        productionPresentFallbackReported = true;
                        DeadSignalRendererSettings.ReportFallbackDiagnostic("control_init", "Production OpenGL present control could not initialize.", null);
                        DeadSignalRendererSettings.ReportNotice("Production OpenGL present could not initialize; GDI fallback remains active.");
                    }
                    return false;
                }
                Rectangle surfaceBounds = context.WindowOverlay != null || context.WindowFrame != null ? context.Host.ClientRectangle : context.Destination;
                if (productionPresentControl.Bounds != surfaceBounds) productionPresentControl.Bounds = surfaceBounds;
                productionPresentControl.GameplayViewport = surfaceBounds == context.Host.ClientRectangle ? context.Destination : Rectangle.Empty;
                if (!ReferenceEquals(currentWindowOverlay, context.WindowOverlay) || currentWindowOverlayRevision != context.WindowOverlayRevision) {
                    productionPresentControl.SetWindowOverlay(context.WindowOverlay);
                    currentWindowOverlay = context.WindowOverlay;
                    currentWindowOverlayRevision = context.WindowOverlayRevision;
                }
                if (!productionPresentControl.Visible) productionPresentControl.Show();
                productionPresentControl.BringToFront();
                DeadSignalOpenGlProductionPresentStatus status = context.MenuVisible && context.WindowFrame != null
                    ? productionPresentControl.PresentWindowFrame(context.WindowFrame, context.VSync, DeadSignalRendererSettings.FilterNearest)
                    : context.Shooter!=null && context.Shooter.Ready
                    ? productionPresentControl.PresentShooterFrame(context.Shooter,context.VSync,context.TextureFiltering)
                    : context.Smp!=null && context.Smp.Ready
                    ? productionPresentControl.PresentSmpFrame(context.Smp,context.VSync,context.TextureFiltering)
                    : productionPresentControl.PresentFrame(context.Frame, context.VSync, context.TextureFiltering);
                LastLiveStatus = status;
                if (!status.FrameShellOk)
                {
                    HideProductionPresentControl();
                    string failure = string.IsNullOrWhiteSpace(status.Error) ? "OpenGL frame verification failed." : status.Error;
                    DeadSignalOpenGlRuntimeCompatibility.MarkRuntimeFailure(failure);
                    if (!productionPresentFallbackReported)
                    {
                        productionPresentFallbackReported = true;
                        DeadSignalRendererSettings.ReportFallbackDiagnostic("frame_present", failure, status);
                        DeadSignalRendererSettings.ReportNotice("Production OpenGL present failed; GDI fallback remains active. " + failure);
                    }
                    return false;
                }
                else
                {
                    productionPresentFallbackReported = false;
                }
                return true;
            }
            return false;
        }

        internal void SuspendLivePresentation()
        {
            HideProductionPresentControl();
        }

        public void Present(Graphics target, DeadSignalRenderPresentContext context)
        {
            if (target == null || context == null) return;
            if (OpenGlProductionPresentEnabled())
            {
                if (!TryPresentLive(context)) fallback.Present(target, context);
                return;
            }
            HideProductionPresentControl();
            if (OpenGlCompositionLiveEnabled())
            {
                HideClearControl();
                HideSpriteOverlayControl();
                HideUiOverlayControl();
                HideWallOverlayControl();
                HideFloorOverlayControl();
                HideBillboardOverlayControl();
                HideWeaponOverlayControl();
                HideCastleOverlayControl();
                HidePropOverlayControl();
                HidePostFxOverlayControl();
                HideSplitOverlayControl();
                HideMultiplayerOverlayControl();
                fallback.Present(target, context);
                if (context.MenuVisible || (context.Scene != null && context.Scene.Menu != null && context.Scene.Menu.Visible))
                {
                    HideOpenGlCompositionLiveControl();
                    return;
                }
                if (OpenGlCompositionLiveForceFailEnabled())
                {
                    HideOpenGlCompositionLiveControl();
                    if (!liveCandidateFallbackReported)
                    {
                        liveCandidateFallbackReported = true;
                        DeadSignalRendererSettings.ReportNotice("OpenGL live candidate forced to fail; GDI fallback remains active.");
                    }
                    return;
                }
                if (context.Host == null || context.Destination.Width <= 0 || context.Destination.Height <= 0)
                {
                    HideOpenGlCompositionLiveControl();
                    return;
                }
                if (!EnsureOpenGlCompositionLiveControl(context.Host))
                {
                    HideOpenGlCompositionLiveControl();
                    if (!liveCandidateFallbackReported)
                    {
                        liveCandidateFallbackReported = true;
                        DeadSignalRendererSettings.ReportNotice("OpenGL live candidate could not initialize; GDI fallback remains active.");
                    }
                    return;
                }
                Rectangle overlay = OpenGlCompositionLiveBounds(context.Destination);
                if (openGlCompositionLiveControl.Bounds != overlay) openGlCompositionLiveControl.Bounds = overlay;
                if (!openGlCompositionLiveControl.Visible) openGlCompositionLiveControl.Show();
                openGlCompositionLiveControl.BringToFront();
                DeadSignalOpenGlFrameCompositionLiveStatus status;
                if (!openGlCompositionLiveControl.RenderLiveCandidate(context.Scene, context.MenuVisible, out status))
                {
                    HideOpenGlCompositionLiveControl();
                    if (!liveCandidateFallbackReported)
                    {
                        liveCandidateFallbackReported = true;
                        DeadSignalRendererSettings.ReportNotice("OpenGL live candidate failed; GDI fallback remains active. " + status.Error);
                    }
                }
                else
                {
                    liveCandidateFallbackReported = false;
                }
                return;
            }
            if (GpuUiTestOverlayEnabled())
            {
                HideClearControl();
                HideSpriteOverlayControl();
                HideWallOverlayControl();
                HideFloorOverlayControl();
                HideBillboardOverlayControl();
                HideWeaponOverlayControl();
                HideCastleOverlayControl();
                HidePropOverlayControl();
                fallback.Present(target, context);
                if (context.Host == null || context.Destination.Width <= 0 || context.Destination.Height <= 0)
                {
                    HideUiOverlayControl();
                    return;
                }
                if (!EnsureUiOverlayControl(context.Host))
                {
                    HideUiOverlayControl();
                    return;
                }
                Rectangle overlay = UiOverlayBounds(context.Destination);
                if (uiOverlayControl.Bounds != overlay) uiOverlayControl.Bounds = overlay;
                if (!uiOverlayControl.Visible) uiOverlayControl.Show();
                uiOverlayControl.BringToFront();
                if (!uiOverlayControl.RenderOverlay(context.Scene, GpuUiTestLinearSampling()))
                {
                    HideUiOverlayControl();
                }
                return;
            }
            if (GpuFloorTestOverlayEnabled())
            {
                HideClearControl();
                HideSpriteOverlayControl();
                HideUiOverlayControl();
                HideWallOverlayControl();
                HideBillboardOverlayControl();
                HideWeaponOverlayControl();
                HideCastleOverlayControl();
                HidePropOverlayControl();
                fallback.Present(target, context);
                if (context.MenuVisible || context.Host == null || context.Destination.Width <= 0 || context.Destination.Height <= 0)
                {
                    HideFloorOverlayControl();
                    return;
                }
                if (!EnsureFloorOverlayControl(context.Host))
                {
                    HideFloorOverlayControl();
                    return;
                }
                Rectangle overlay = FloorOverlayBounds(context.Destination);
                if (floorOverlayControl.Bounds != overlay) floorOverlayControl.Bounds = overlay;
                if (!floorOverlayControl.Visible) floorOverlayControl.Show();
                floorOverlayControl.BringToFront();
                if (!floorOverlayControl.RenderOverlay(context.Scene))
                {
                    HideFloorOverlayControl();
                }
                return;
            }
            if (GpuWallTestOverlayEnabled())
            {
                HideClearControl();
                HideSpriteOverlayControl();
                HideUiOverlayControl();
                HideFloorOverlayControl();
                HideBillboardOverlayControl();
                HideWeaponOverlayControl();
                HideCastleOverlayControl();
                HidePropOverlayControl();
                fallback.Present(target, context);
                if (context.MenuVisible || context.Host == null || context.Destination.Width <= 0 || context.Destination.Height <= 0)
                {
                    HideWallOverlayControl();
                    return;
                }
                if (!EnsureWallOverlayControl(context.Host))
                {
                    HideWallOverlayControl();
                    return;
                }
                Rectangle overlay = WallOverlayBounds(context.Destination);
                if (wallOverlayControl.Bounds != overlay) wallOverlayControl.Bounds = overlay;
                if (!wallOverlayControl.Visible) wallOverlayControl.Show();
                wallOverlayControl.BringToFront();
                if (!wallOverlayControl.RenderOverlay(context.Scene))
                {
                    HideWallOverlayControl();
                }
                return;
            }
            if (GpuSpriteTestOverlayEnabled())
            {
                HideClearControl();
                HideUiOverlayControl();
                HideWallOverlayControl();
                HideFloorOverlayControl();
                HideBillboardOverlayControl();
                HideWeaponOverlayControl();
                HideCastleOverlayControl();
                HidePropOverlayControl();
                fallback.Present(target, context);
                if (context.MenuVisible || context.Host == null || context.Destination.Width <= 0 || context.Destination.Height <= 0)
                {
                    HideSpriteOverlayControl();
                    return;
                }
                if (!EnsureSpriteOverlayControl(context.Host))
                {
                    HideSpriteOverlayControl();
                    return;
                }
                Rectangle overlay = SpriteOverlayBounds(context.Destination);
                if (spriteOverlayControl.Bounds != overlay) spriteOverlayControl.Bounds = overlay;
                if (!spriteOverlayControl.Visible) spriteOverlayControl.Show();
                spriteOverlayControl.BringToFront();
                if (!spriteOverlayControl.RenderOverlay(GpuSpriteTestLinearSampling()))
                {
                    HideSpriteOverlayControl();
                }
                return;
            }
            if (GpuBillboardTestOverlayEnabled())
            {
                HideClearControl();
                HideSpriteOverlayControl();
                HideUiOverlayControl();
                HideWallOverlayControl();
                HideFloorOverlayControl();
                HideWeaponOverlayControl();
                HideCastleOverlayControl();
                HidePropOverlayControl();
                fallback.Present(target, context);
                if (context.MenuVisible || context.Host == null || context.Destination.Width <= 0 || context.Destination.Height <= 0)
                {
                    HideBillboardOverlayControl();
                    return;
                }
                if (!EnsureBillboardOverlayControl(context.Host))
                {
                    HideBillboardOverlayControl();
                    return;
                }
                Rectangle overlay = BillboardOverlayBounds(context.Destination);
                if (billboardOverlayControl.Bounds != overlay) billboardOverlayControl.Bounds = overlay;
                if (!billboardOverlayControl.Visible) billboardOverlayControl.Show();
                billboardOverlayControl.BringToFront();
                if (!billboardOverlayControl.RenderOverlay(context.Scene))
                {
                    HideBillboardOverlayControl();
                }
                return;
            }
            if (GpuWeaponTestOverlayEnabled())
            {
                HideClearControl();
                HideSpriteOverlayControl();
                HideUiOverlayControl();
                HideWallOverlayControl();
                HideFloorOverlayControl();
                HideBillboardOverlayControl();
                HideCastleOverlayControl();
                HidePropOverlayControl();
                fallback.Present(target, context);
                if (context.MenuVisible || context.Host == null || context.Destination.Width <= 0 || context.Destination.Height <= 0)
                {
                    HideWeaponOverlayControl();
                    HideCastleOverlayControl();
                    HidePropOverlayControl();
                    return;
                }
                if (!EnsureWeaponOverlayControl(context.Host))
                {
                    HideWeaponOverlayControl();
                    HideCastleOverlayControl();
                    HidePropOverlayControl();
                    return;
                }
                Rectangle overlay = WeaponOverlayBounds(context.Destination);
                if (weaponOverlayControl.Bounds != overlay) weaponOverlayControl.Bounds = overlay;
                if (!weaponOverlayControl.Visible) weaponOverlayControl.Show();
                weaponOverlayControl.BringToFront();
                if (!weaponOverlayControl.RenderOverlay(context.Scene))
                {
                    HideWeaponOverlayControl();
                    HideCastleOverlayControl();
                    HidePropOverlayControl();
                }
                return;
            }
            if (GpuCastleTestOverlayEnabled())
            {
                HideClearControl();
                HideSpriteOverlayControl();
                HideUiOverlayControl();
                HideWallOverlayControl();
                HideFloorOverlayControl();
                HideBillboardOverlayControl();
                HideWeaponOverlayControl();
                HidePropOverlayControl();
                fallback.Present(target, context);
                if (context.MenuVisible || context.Host == null || context.Destination.Width <= 0 || context.Destination.Height <= 0)
                {
                    HideCastleOverlayControl();
                    HidePropOverlayControl();
                    return;
                }
                if (!EnsureCastleOverlayControl(context.Host))
                {
                    HideCastleOverlayControl();
                    HidePropOverlayControl();
                    return;
                }
                Rectangle overlay = CastleOverlayBounds(context.Destination);
                if (castleOverlayControl.Bounds != overlay) castleOverlayControl.Bounds = overlay;
                if (!castleOverlayControl.Visible) castleOverlayControl.Show();
                castleOverlayControl.BringToFront();
                if (!castleOverlayControl.RenderOverlay(context.Scene))
                {
                    HideCastleOverlayControl();
                    HidePropOverlayControl();
                }
                return;
            }
            if (GpuPropTestOverlayEnabled())
            {
                HideClearControl();
                HideSpriteOverlayControl();
                HideUiOverlayControl();
                HideWallOverlayControl();
                HideFloorOverlayControl();
                HideBillboardOverlayControl();
                HideWeaponOverlayControl();
                HideCastleOverlayControl();
                fallback.Present(target, context);
                if (context.MenuVisible || context.Host == null || context.Destination.Width <= 0 || context.Destination.Height <= 0)
                {
                    HidePropOverlayControl();
                    return;
                }
                if (!EnsurePropOverlayControl(context.Host))
                {
                    HidePropOverlayControl();
                    return;
                }
                Rectangle overlay = PropOverlayBounds(context.Destination);
                if (propOverlayControl.Bounds != overlay) propOverlayControl.Bounds = overlay;
                if (!propOverlayControl.Visible) propOverlayControl.Show();
                propOverlayControl.BringToFront();
                if (!propOverlayControl.RenderOverlay(context.Scene))
                {
                    HidePropOverlayControl();
                }
                return;
            }
            if (GpuPostFxTestOverlayEnabled())
            {
                HideClearControl();
                HideSpriteOverlayControl();
                HideUiOverlayControl();
                HideWallOverlayControl();
                HideFloorOverlayControl();
                HideBillboardOverlayControl();
                HideWeaponOverlayControl();
                HideCastleOverlayControl();
                HidePropOverlayControl();
                fallback.Present(target, context);
                if (context.MenuVisible || context.Host == null || context.Destination.Width <= 0 || context.Destination.Height <= 0)
                {
                    HidePostFxOverlayControl();
                    return;
                }
                if (!EnsurePostFxOverlayControl(context.Host))
                {
                    HidePostFxOverlayControl();
                    return;
                }
                Rectangle overlay = PostFxOverlayBounds(context.Destination);
                if (postFxOverlayControl.Bounds != overlay) postFxOverlayControl.Bounds = overlay;
                if (!postFxOverlayControl.Visible) postFxOverlayControl.Show();
                postFxOverlayControl.BringToFront();
                if (!postFxOverlayControl.RenderOverlay(context.Scene))
                {
                    HidePostFxOverlayControl();
                }
                return;
            }
            if (GpuSplitTestOverlayEnabled())
            {
                HideClearControl();
                HideSpriteOverlayControl();
                HideUiOverlayControl();
                HideWallOverlayControl();
                HideFloorOverlayControl();
                HideBillboardOverlayControl();
                HideWeaponOverlayControl();
                HideCastleOverlayControl();
                HidePropOverlayControl();
                HidePostFxOverlayControl();
                fallback.Present(target, context);
                if (context.MenuVisible || context.Host == null || context.Destination.Width <= 0 || context.Destination.Height <= 0)
                {
                    HideSplitOverlayControl();
                    return;
                }
                if (!EnsureSplitOverlayControl(context.Host))
                {
                    HideSplitOverlayControl();
                    return;
                }
                Rectangle overlay = SplitOverlayBounds(context.Destination);
                if (splitOverlayControl.Bounds != overlay) splitOverlayControl.Bounds = overlay;
                if (!splitOverlayControl.Visible) splitOverlayControl.Show();
                splitOverlayControl.BringToFront();
                if (!splitOverlayControl.RenderOverlay(context.Scene))
                {
                    HideSplitOverlayControl();
                }
                return;
            }
            if (GpuMultiplayerTestOverlayEnabled())
            {
                HideClearControl();
                HideSpriteOverlayControl();
                HideUiOverlayControl();
                HideWallOverlayControl();
                HideFloorOverlayControl();
                HideBillboardOverlayControl();
                HideWeaponOverlayControl();
                HideCastleOverlayControl();
                HidePropOverlayControl();
                HidePostFxOverlayControl();
                HideSplitOverlayControl();
                fallback.Present(target, context);
                if (context.MenuVisible || context.Host == null || context.Destination.Width <= 0 || context.Destination.Height <= 0)
                {
                    HideMultiplayerOverlayControl();
                    return;
                }
                if (!EnsureMultiplayerOverlayControl(context.Host))
                {
                    HideMultiplayerOverlayControl();
                    return;
                }
                Rectangle overlay = MultiplayerOverlayBounds(context.Destination);
                if (multiplayerOverlayControl.Bounds != overlay) multiplayerOverlayControl.Bounds = overlay;
                if (!multiplayerOverlayControl.Visible) multiplayerOverlayControl.Show();
                multiplayerOverlayControl.BringToFront();
                if (!multiplayerOverlayControl.RenderOverlay(context.Scene))
                {
                    HideMultiplayerOverlayControl();
                }
                return;
            }
            if (context.MenuVisible || context.Host == null || context.Destination.Width <= 0 || context.Destination.Height <= 0)
            {
                HideClearControl();
                HideSpriteOverlayControl();
                HideUiOverlayControl();
                HideWallOverlayControl();
                HideFloorOverlayControl();
                HideBillboardOverlayControl();
                HideWeaponOverlayControl();
                HideCastleOverlayControl();
                HidePropOverlayControl();
                HidePostFxOverlayControl();
                HideSplitOverlayControl();
                HideMultiplayerOverlayControl();
                HideOpenGlCompositionLiveControl();
                fallback.Present(target, context);
                return;
            }

            if (!context.DiagnosticOverlay)
            {
                HideClearControl();
                HideSpriteOverlayControl();
                HideUiOverlayControl();
                HideWallOverlayControl();
                HideFloorOverlayControl();
                HideBillboardOverlayControl();
                HideWeaponOverlayControl();
                HideCastleOverlayControl();
                HidePropOverlayControl();
                HidePostFxOverlayControl();
                HideSplitOverlayControl();
                HideMultiplayerOverlayControl();
                HideOpenGlCompositionLiveControl();
                fallback.Present(target, context);
                if (!compatibilityNoticeReported)
                {
                    compatibilityNoticeReported = true;
                    DeadSignalRendererSettings.ReportNotice("Auto GPU compatibility presentation is active; production OpenGL present is unavailable or disabled.");
                }
                return;
            }

            HideSpriteOverlayControl();
            HideUiOverlayControl();
            HideWallOverlayControl();
            HideFloorOverlayControl();
            HideBillboardOverlayControl();
            HideWeaponOverlayControl();
            HideCastleOverlayControl();
            HidePropOverlayControl();
            HidePostFxOverlayControl();
            HideSplitOverlayControl();
            HideMultiplayerOverlayControl();
            HideOpenGlCompositionLiveControl();
            if (!EnsureClearControl(context.Host))
            {
                fallback.Present(target, context);
                DeadSignalRendererSettings.ReportNotice("GPU initialization failed; GDI fallback is active.");
                return;
            }

            clearControl.VSync = context.VSync;
            if (clearControl.Bounds != context.Destination) clearControl.Bounds = context.Destination;
            if (!clearControl.Visible) clearControl.Show();
            clearControl.BringToFront();
            if (!clearControl.RenderClear())
            {
                HideClearControl();
                fallback.Present(target, context);
                DeadSignalRendererSettings.ReportNotice("GPU clear failed; GDI fallback is active.");
            }
        }

        public void Dispose()
        {
            if (clearControl != null)
            {
                clearControl.Dispose();
                clearControl = null;
            }
            if (spriteOverlayControl != null)
            {
                spriteOverlayControl.Dispose();
                spriteOverlayControl = null;
            }
            if (uiOverlayControl != null)
            {
                uiOverlayControl.Dispose();
                uiOverlayControl = null;
            }
            if (wallOverlayControl != null)
            {
                wallOverlayControl.Dispose();
                wallOverlayControl = null;
            }
            if (floorOverlayControl != null)
            {
                floorOverlayControl.Dispose();
                floorOverlayControl = null;
            }
            if (billboardOverlayControl != null)
            {
                billboardOverlayControl.Dispose();
                billboardOverlayControl = null;
            }
            if (weaponOverlayControl != null)
            {
                weaponOverlayControl.Dispose();
                weaponOverlayControl = null;
            }
            if (castleOverlayControl != null)
            {
                castleOverlayControl.Dispose();
                castleOverlayControl = null;
            }
            if (propOverlayControl != null)
            {
                propOverlayControl.Dispose();
                propOverlayControl = null;
            }
            if (postFxOverlayControl != null)
            {
                postFxOverlayControl.Dispose();
                postFxOverlayControl = null;
            }
            if (splitOverlayControl != null)
            {
                splitOverlayControl.Dispose();
                splitOverlayControl = null;
            }
            if (multiplayerOverlayControl != null)
            {
                multiplayerOverlayControl.Dispose();
                multiplayerOverlayControl = null;
            }
            if (openGlCompositionLiveControl != null)
            {
                openGlCompositionLiveControl.Dispose();
                openGlCompositionLiveControl = null;
            }
            if (productionPresentControl != null)
            {
                productionPresentControl.Dispose();
                productionPresentControl = null;
            }
            fallback.Dispose();
        }

        private bool EnsureProductionPresentControl(Control host)
        {
            if (host == null || host.IsDisposed) return false;
            if (productionPresentControl == null || productionPresentControl.IsDisposed || productionPresentControl.Parent != host)
            {
                if (productionPresentControl != null) productionPresentControl.Dispose();
                productionPresentControl = new DeadSignalOpenGlProductionPresentControl();
                currentWindowOverlay = null;
                currentWindowOverlayRevision = -1;
                productionPresentControl.Bounds = Rectangle.Empty;
                host.Controls.Add(productionPresentControl);
            }
            // CreateControl defers hidden children; presentation needs an actual window handle.
            IntPtr handle = productionPresentControl.Handle;
            return handle != IntPtr.Zero;
        }

        private void HideProductionPresentControl()
        {
            if (productionPresentControl != null && !productionPresentControl.IsDisposed) productionPresentControl.Hide();
        }

        private bool EnsureClearControl(Control host)
        {
            if (host == null || host.IsDisposed) return false;
            if (clearControl != null && !clearControl.IsDisposed && clearControl.Parent == host) return true;
            if (clearControl != null) clearControl.Dispose();
            clearControl = new DeadSignalOpenGlClearControl();
            clearControl.Bounds = Rectangle.Empty;
            host.Controls.Add(clearControl);
            clearControl.CreateControl();
            return clearControl.IsHandleCreated;
        }

        private void HideClearControl()
        {
            if (clearControl != null && !clearControl.IsDisposed) clearControl.Hide();
        }

        private bool EnsureSpriteOverlayControl(Control host)
        {
            if (host == null || host.IsDisposed) return false;
            if (spriteOverlayControl != null && !spriteOverlayControl.IsDisposed && spriteOverlayControl.Parent == host) return true;
            if (spriteOverlayControl != null) spriteOverlayControl.Dispose();
            spriteOverlayControl = GpuSpritePassControl.CreateOverlayControl();
            spriteOverlayControl.Bounds = Rectangle.Empty;
            host.Controls.Add(spriteOverlayControl);
            spriteOverlayControl.CreateControl();
            return spriteOverlayControl.IsHandleCreated;
        }

        private void HideSpriteOverlayControl()
        {
            if (spriteOverlayControl != null && !spriteOverlayControl.IsDisposed) spriteOverlayControl.Hide();
        }

        private bool EnsureUiOverlayControl(Control host)
        {
            if (host == null || host.IsDisposed) return false;
            if (uiOverlayControl != null && !uiOverlayControl.IsDisposed && uiOverlayControl.Parent == host) return true;
            if (uiOverlayControl != null) uiOverlayControl.Dispose();
            uiOverlayControl = GpuUiPassControl.CreateOverlayControl();
            uiOverlayControl.Bounds = Rectangle.Empty;
            host.Controls.Add(uiOverlayControl);
            uiOverlayControl.CreateControl();
            return uiOverlayControl.IsHandleCreated;
        }

        private void HideUiOverlayControl()
        {
            if (uiOverlayControl != null && !uiOverlayControl.IsDisposed) uiOverlayControl.Hide();
        }

        private bool EnsureWallOverlayControl(Control host)
        {
            if (host == null || host.IsDisposed) return false;
            if (wallOverlayControl != null && !wallOverlayControl.IsDisposed && wallOverlayControl.Parent == host) return true;
            if (wallOverlayControl != null) wallOverlayControl.Dispose();
            wallOverlayControl = GpuWallPassControl.CreateOverlayControl();
            wallOverlayControl.Bounds = Rectangle.Empty;
            host.Controls.Add(wallOverlayControl);
            wallOverlayControl.CreateControl();
            return wallOverlayControl.IsHandleCreated;
        }

        private void HideWallOverlayControl()
        {
            if (wallOverlayControl != null && !wallOverlayControl.IsDisposed) wallOverlayControl.Hide();
        }

        private bool EnsureFloorOverlayControl(Control host)
        {
            if (host == null || host.IsDisposed) return false;
            if (floorOverlayControl != null && !floorOverlayControl.IsDisposed && floorOverlayControl.Parent == host) return true;
            if (floorOverlayControl != null) floorOverlayControl.Dispose();
            floorOverlayControl = GpuFloorCeilingPassControl.CreateOverlayControl();
            floorOverlayControl.Bounds = Rectangle.Empty;
            host.Controls.Add(floorOverlayControl);
            floorOverlayControl.CreateControl();
            return floorOverlayControl.IsHandleCreated;
        }

        private void HideFloorOverlayControl()
        {
            if (floorOverlayControl != null && !floorOverlayControl.IsDisposed) floorOverlayControl.Hide();
        }

        private bool EnsureBillboardOverlayControl(Control host)
        {
            if (host == null || host.IsDisposed) return false;
            if (billboardOverlayControl != null && !billboardOverlayControl.IsDisposed && billboardOverlayControl.Parent == host) return true;
            if (billboardOverlayControl != null) billboardOverlayControl.Dispose();
            billboardOverlayControl = GpuBillboardPassControl.CreateOverlayControl();
            billboardOverlayControl.Bounds = Rectangle.Empty;
            host.Controls.Add(billboardOverlayControl);
            billboardOverlayControl.CreateControl();
            return billboardOverlayControl.IsHandleCreated;
        }

        private void HideBillboardOverlayControl()
        {
            if (billboardOverlayControl != null && !billboardOverlayControl.IsDisposed) billboardOverlayControl.Hide();
        }

        private bool EnsureWeaponOverlayControl(Control host)
        {
            if (host == null || host.IsDisposed) return false;
            if (weaponOverlayControl != null && !weaponOverlayControl.IsDisposed && weaponOverlayControl.Parent == host) return true;
            if (weaponOverlayControl != null) weaponOverlayControl.Dispose();
            weaponOverlayControl = GpuWeaponPassControl.CreateOverlayControl();
            weaponOverlayControl.Bounds = Rectangle.Empty;
            host.Controls.Add(weaponOverlayControl);
            weaponOverlayControl.CreateControl();
            return weaponOverlayControl.IsHandleCreated;
        }

        private void HideWeaponOverlayControl()
        {
            if (weaponOverlayControl != null && !weaponOverlayControl.IsDisposed) weaponOverlayControl.Hide();
        }

        private bool EnsureCastleOverlayControl(Control host)
        {
            if (host == null || host.IsDisposed) return false;
            if (castleOverlayControl != null && !castleOverlayControl.IsDisposed && castleOverlayControl.Parent == host) return true;
            if (castleOverlayControl != null) castleOverlayControl.Dispose();
            castleOverlayControl = GpuColditzCastlePassControl.CreateOverlayControl();
            castleOverlayControl.Bounds = Rectangle.Empty;
            host.Controls.Add(castleOverlayControl);
            castleOverlayControl.CreateControl();
            return castleOverlayControl.IsHandleCreated;
        }

        private void HideCastleOverlayControl()
        {
            if (castleOverlayControl != null && !castleOverlayControl.IsDisposed) castleOverlayControl.Hide();
        }

        private bool EnsurePropOverlayControl(Control host)
        {
            if (host == null || host.IsDisposed) return false;
            if (propOverlayControl != null && !propOverlayControl.IsDisposed && propOverlayControl.Parent == host) return true;
            if (propOverlayControl != null) propOverlayControl.Dispose();
            propOverlayControl = GpuWorldPropPassControl.CreateOverlayControl();
            propOverlayControl.Bounds = Rectangle.Empty;
            host.Controls.Add(propOverlayControl);
            propOverlayControl.CreateControl();
            return propOverlayControl.IsHandleCreated;
        }

        private void HidePropOverlayControl()
        {
            if (propOverlayControl != null && !propOverlayControl.IsDisposed) propOverlayControl.Hide();
        }

        private bool EnsurePostFxOverlayControl(Control host)
        {
            if (host == null || host.IsDisposed) return false;
            if (postFxOverlayControl != null && !postFxOverlayControl.IsDisposed && postFxOverlayControl.Parent == host) return true;
            if (postFxOverlayControl != null) postFxOverlayControl.Dispose();
            postFxOverlayControl = GpuPostEffectsPassControl.CreateOverlayControl();
            postFxOverlayControl.Bounds = Rectangle.Empty;
            host.Controls.Add(postFxOverlayControl);
            postFxOverlayControl.CreateControl();
            return postFxOverlayControl.IsHandleCreated;
        }

        private void HidePostFxOverlayControl()
        {
            if (postFxOverlayControl != null && !postFxOverlayControl.IsDisposed) postFxOverlayControl.Hide();
        }

        private bool EnsureSplitOverlayControl(Control host)
        {
            if (host == null || host.IsDisposed) return false;
            if (splitOverlayControl != null && !splitOverlayControl.IsDisposed && splitOverlayControl.Parent == host) return true;
            if (splitOverlayControl != null) splitOverlayControl.Dispose();
            splitOverlayControl = GpuSplitScreenViewportPassControl.CreateOverlayControl();
            splitOverlayControl.Bounds = Rectangle.Empty;
            host.Controls.Add(splitOverlayControl);
            splitOverlayControl.CreateControl();
            return splitOverlayControl.IsHandleCreated;
        }

        private void HideSplitOverlayControl()
        {
            if (splitOverlayControl != null && !splitOverlayControl.IsDisposed) splitOverlayControl.Hide();
        }

        private bool EnsureMultiplayerOverlayControl(Control host)
        {
            if (host == null || host.IsDisposed) return false;
            if (multiplayerOverlayControl != null && !multiplayerOverlayControl.IsDisposed && multiplayerOverlayControl.Parent == host) return true;
            if (multiplayerOverlayControl != null) multiplayerOverlayControl.Dispose();
            multiplayerOverlayControl = GpuMultiplayerParityPassControl.CreateOverlayControl();
            multiplayerOverlayControl.Bounds = Rectangle.Empty;
            host.Controls.Add(multiplayerOverlayControl);
            multiplayerOverlayControl.CreateControl();
            return multiplayerOverlayControl.IsHandleCreated;
        }

        private void HideMultiplayerOverlayControl()
        {
            if (multiplayerOverlayControl != null && !multiplayerOverlayControl.IsDisposed) multiplayerOverlayControl.Hide();
        }

        private bool EnsureOpenGlCompositionLiveControl(Control host)
        {
            if (host == null || host.IsDisposed) return false;
            if (openGlCompositionLiveControl != null && !openGlCompositionLiveControl.IsDisposed && openGlCompositionLiveControl.Parent == host) return true;
            if (openGlCompositionLiveControl != null) openGlCompositionLiveControl.Dispose();
            openGlCompositionLiveControl = DeadSignalOpenGlFrameCompositionProbeControl.CreateOverlayControl();
            openGlCompositionLiveControl.Bounds = Rectangle.Empty;
            host.Controls.Add(openGlCompositionLiveControl);
            openGlCompositionLiveControl.CreateControl();
            return openGlCompositionLiveControl.IsHandleCreated;
        }

        private void HideOpenGlCompositionLiveControl()
        {
            if (openGlCompositionLiveControl != null && !openGlCompositionLiveControl.IsDisposed) openGlCompositionLiveControl.Hide();
        }

        private static Rectangle SpriteOverlayBounds(Rectangle destination)
        {
            int w = Math.Max(220, Math.Min(420, destination.Width / 3));
            int h = Math.Max(124, Math.Min(236, destination.Height / 4));
            return new Rectangle(destination.Right - w - 18, destination.Top + 18, w, h);
        }

        private static Rectangle UiOverlayBounds(Rectangle destination)
        {
            int w = Math.Max(360, Math.Min(560, destination.Width / 2));
            int h = Math.Max(124, Math.Min(160, destination.Height / 5));
            return new Rectangle(destination.Left + 18, destination.Top + 18, w, h);
        }

        private static Rectangle WallOverlayBounds(Rectangle destination)
        {
            int w = Math.Max(280, Math.Min(520, destination.Width / 3));
            int h = Math.Max(158, Math.Min(292, destination.Height / 3));
            return new Rectangle(destination.Left + 18, destination.Bottom - h - 18, w, h);
        }

        private static Rectangle FloorOverlayBounds(Rectangle destination)
        {
            int w = Math.Max(320, Math.Min(600, destination.Width / 2));
            int h = Math.Max(180, Math.Min(338, destination.Height / 2));
            return new Rectangle(destination.Right - w - 18, destination.Bottom - h - 18, w, h);
        }

        private static Rectangle BillboardOverlayBounds(Rectangle destination)
        {
            int w = Math.Max(340, Math.Min(640, destination.Width / 2));
            int h = Math.Max(192, Math.Min(360, destination.Height / 2));
            return new Rectangle(destination.Left + 18, destination.Bottom - h - 18, w, h);
        }

        private static Rectangle WeaponOverlayBounds(Rectangle destination)
        {
            int w = Math.Max(380, Math.Min(720, destination.Width / 2));
            int h = Math.Max(214, Math.Min(405, destination.Height / 2));
            return new Rectangle(destination.Right - w - 18, destination.Bottom - h - 18, w, h);
        }

        private static Rectangle CastleOverlayBounds(Rectangle destination)
        {
            int w = Math.Max(420, Math.Min(760, destination.Width / 2));
            int h = Math.Max(236, Math.Min(428, destination.Height / 2));
            return new Rectangle(destination.Left + 18, destination.Top + 18, w, h);
        }

        private static Rectangle PropOverlayBounds(Rectangle destination)
        {
            int w = Math.Max(440, Math.Min(780, destination.Width / 2));
            int h = Math.Max(248, Math.Min(438, destination.Height / 2));
            return new Rectangle(destination.Right - w - 18, destination.Top + 18, w, h);
        }

        private static Rectangle PostFxOverlayBounds(Rectangle destination)
        {
            int w = Math.Max(460, Math.Min(820, destination.Width / 2));
            int h = Math.Max(258, Math.Min(462, destination.Height / 2));
            return new Rectangle(destination.Left + 18, destination.Bottom - h - 18, w, h);
        }

        private static Rectangle SplitOverlayBounds(Rectangle destination)
        {
            int w = Math.Max(520, Math.Min(920, (destination.Width * 3) / 5));
            int h = Math.Max(292, Math.Min(518, destination.Height / 2));
            return new Rectangle(destination.Left + (destination.Width - w) / 2, destination.Top + 18, w, h);
        }

        private static Rectangle MultiplayerOverlayBounds(Rectangle destination)
        {
            int w = Math.Max(560, Math.Min(980, (destination.Width * 2) / 3));
            int h = Math.Max(315, Math.Min(552, (destination.Height * 3) / 5));
            return new Rectangle(destination.Left + (destination.Width - w) / 2, destination.Bottom - h - 18, w, h);
        }

        private static Rectangle OpenGlCompositionLiveBounds(Rectangle destination)
        {
            return destination;
        }

        private static bool OpenGlCompositionLiveEnabled()
        {
            string value = (Environment.GetEnvironmentVariable("DEAD_SIGNAL_OPENGL_COMPOSITION_LIVE") ?? "").Trim().ToLowerInvariant();
            return value == "1" || value == "true" || value == "yes" || value == "on";
        }

        private static bool OpenGlCompositionLiveForceFailEnabled()
        {
            string value = (Environment.GetEnvironmentVariable("DEAD_SIGNAL_OPENGL_COMPOSITION_LIVE_FORCE_FAIL") ?? "").Trim().ToLowerInvariant();
            return value == "1" || value == "true" || value == "yes" || value == "on";
        }

        private static bool OpenGlProductionPresentEnabled()
        {
            return DeadSignalOpenGlProductionPresentFlags.ProductionPresentEnabled();
        }

        private static bool OpenGlProductionPresentForceFallbackEnabled()
        {
            return DeadSignalOpenGlProductionPresentFlags.ForceFallbackEnabled();
        }

        private static bool GpuSpriteTestOverlayEnabled()
        {
            string value = (Environment.GetEnvironmentVariable("DEAD_SIGNAL_GPU_SPRITE_TEST") ?? "").Trim().ToLowerInvariant();
            return value == "1" || value == "true" || value == "yes" || value == "on";
        }

        private static bool GpuUiTestOverlayEnabled()
        {
            string value = (Environment.GetEnvironmentVariable("DEAD_SIGNAL_GPU_UI_TEST") ?? "").Trim().ToLowerInvariant();
            return value == "1" || value == "true" || value == "yes" || value == "on";
        }

        private static bool GpuWallTestOverlayEnabled()
        {
            string value = (Environment.GetEnvironmentVariable("DEAD_SIGNAL_GPU_WALL_TEST") ?? "").Trim().ToLowerInvariant();
            return value == "1" || value == "true" || value == "yes" || value == "on";
        }

        private static bool GpuFloorTestOverlayEnabled()
        {
            string value = (Environment.GetEnvironmentVariable("DEAD_SIGNAL_GPU_FLOOR_TEST") ?? "").Trim().ToLowerInvariant();
            return value == "1" || value == "true" || value == "yes" || value == "on";
        }

        private static bool GpuBillboardTestOverlayEnabled()
        {
            string value = (Environment.GetEnvironmentVariable("DEAD_SIGNAL_GPU_BILLBOARD_TEST") ?? "").Trim().ToLowerInvariant();
            return value == "1" || value == "true" || value == "yes" || value == "on";
        }

        private static bool GpuWeaponTestOverlayEnabled()
        {
            string value = (Environment.GetEnvironmentVariable("DEAD_SIGNAL_GPU_WEAPON_TEST") ?? "").Trim().ToLowerInvariant();
            return value == "1" || value == "true" || value == "yes" || value == "on";
        }

        private static bool GpuCastleTestOverlayEnabled()
        {
            string value = (Environment.GetEnvironmentVariable("DEAD_SIGNAL_GPU_CASTLE_TEST") ?? "").Trim().ToLowerInvariant();
            return value == "1" || value == "true" || value == "yes" || value == "on";
        }

        private static bool GpuPropTestOverlayEnabled()
        {
            string value = (Environment.GetEnvironmentVariable("DEAD_SIGNAL_GPU_PROP_TEST") ?? "").Trim().ToLowerInvariant();
            return value == "1" || value == "true" || value == "yes" || value == "on";
        }

        private static bool GpuPostFxTestOverlayEnabled()
        {
            string value = (Environment.GetEnvironmentVariable("DEAD_SIGNAL_GPU_POSTFX_TEST") ?? "").Trim().ToLowerInvariant();
            return value == "1" || value == "true" || value == "yes" || value == "on";
        }

        private static bool GpuSplitTestOverlayEnabled()
        {
            string value = (Environment.GetEnvironmentVariable("DEAD_SIGNAL_GPU_SPLIT_TEST") ?? "").Trim().ToLowerInvariant();
            return value == "1" || value == "true" || value == "yes" || value == "on";
        }

        private static bool GpuMultiplayerTestOverlayEnabled()
        {
            string value = (Environment.GetEnvironmentVariable("DEAD_SIGNAL_GPU_MULTIPLAYER_TEST") ?? "").Trim().ToLowerInvariant();
            return value == "1" || value == "true" || value == "yes" || value == "on";
        }

        private static bool GpuSpriteTestLinearSampling()
        {
            string value = (Environment.GetEnvironmentVariable("DEAD_SIGNAL_GPU_SPRITE_SAMPLING") ?? "").Trim().ToLowerInvariant();
            return value == "linear" || value == "smooth";
        }

        private static bool GpuUiTestLinearSampling()
        {
            string value = (Environment.GetEnvironmentVariable("DEAD_SIGNAL_GPU_UI_SAMPLING") ?? "").Trim().ToLowerInvariant();
            return value == "linear" || value == "smooth";
        }

        private void DrawFallbackClear(Graphics target, Rectangle rect)
        {
            using (SolidBrush brush = new SolidBrush(fallbackClear))
            {
                target.FillRectangle(brush, rect);
            }
        }
    }

    internal sealed class ExperimentalGpuClearControl : Control
    {
        private IntPtr deviceContext = IntPtr.Zero;
        private IntPtr renderContext = IntPtr.Zero;
        private bool initialized;
        private bool initializationFailed;

        public ExperimentalGpuClearControl()
        {
            SetStyle(ControlStyles.Opaque | ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint, true);
            BackColor = Color.Black;
        }

        public bool RenderClear()
        {
            if (IsDisposed || !IsHandleCreated || Width <= 0 || Height <= 0) return false;
            if (!EnsureOpenGl()) return false;
            if (!wglMakeCurrent(deviceContext, renderContext)) return false;
            glViewport(0, 0, Math.Max(1, Width), Math.Max(1, Height));
            glClearColor(0.02f, 0.10f, 0.14f, 1.0f);
            glClear(GL_COLOR_BUFFER_BIT);
            bool swapped = SwapBuffers(deviceContext);
            wglMakeCurrent(IntPtr.Zero, IntPtr.Zero);
            return swapped;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            RenderClear();
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
        }

        protected override void OnHandleDestroyed(EventArgs e)
        {
            ReleaseOpenGl();
            base.OnHandleDestroyed(e);
        }

        protected override void Dispose(bool disposing)
        {
            ReleaseOpenGl();
            base.Dispose(disposing);
        }

        private bool EnsureOpenGl()
        {
            if (initialized) return true;
            if (initializationFailed) return false;

            deviceContext = GetDC(Handle);
            if (deviceContext == IntPtr.Zero) return FailOpenGl();

            PIXELFORMATDESCRIPTOR pfd = PIXELFORMATDESCRIPTOR.Create();
            int pixelFormat = ChoosePixelFormat(deviceContext, ref pfd);
            if (pixelFormat == 0) return FailOpenGl();
            if (!SetPixelFormat(deviceContext, pixelFormat, ref pfd)) return FailOpenGl();

            renderContext = wglCreateContext(deviceContext);
            if (renderContext == IntPtr.Zero) return FailOpenGl();

            initialized = true;
            return true;
        }

        private bool FailOpenGl()
        {
            initializationFailed = true;
            ReleaseOpenGl();
            return false;
        }

        private void ReleaseOpenGl()
        {
            if (renderContext != IntPtr.Zero)
            {
                wglMakeCurrent(IntPtr.Zero, IntPtr.Zero);
                wglDeleteContext(renderContext);
                renderContext = IntPtr.Zero;
            }
            if (deviceContext != IntPtr.Zero)
            {
                ReleaseDC(Handle, deviceContext);
                deviceContext = IntPtr.Zero;
            }
            initialized = false;
        }

        private const int PFD_TYPE_RGBA = 0;
        private const int PFD_MAIN_PLANE = 0;
        private const uint PFD_DRAW_TO_WINDOW = 0x00000004;
        private const uint PFD_SUPPORT_OPENGL = 0x00000020;
        private const uint PFD_DOUBLEBUFFER = 0x00000001;
        private const uint GL_COLOR_BUFFER_BIT = 0x00004000;

        [StructLayout(LayoutKind.Sequential)]
        private struct PIXELFORMATDESCRIPTOR
        {
            public ushort nSize;
            public ushort nVersion;
            public uint dwFlags;
            public byte iPixelType;
            public byte cColorBits;
            public byte cRedBits;
            public byte cRedShift;
            public byte cGreenBits;
            public byte cGreenShift;
            public byte cBlueBits;
            public byte cBlueShift;
            public byte cAlphaBits;
            public byte cAlphaShift;
            public byte cAccumBits;
            public byte cAccumRedBits;
            public byte cAccumGreenBits;
            public byte cAccumBlueBits;
            public byte cAccumAlphaBits;
            public byte cDepthBits;
            public byte cStencilBits;
            public byte cAuxBuffers;
            public sbyte iLayerType;
            public byte bReserved;
            public uint dwLayerMask;
            public uint dwVisibleMask;
            public uint dwDamageMask;

            public static PIXELFORMATDESCRIPTOR Create()
            {
                PIXELFORMATDESCRIPTOR pfd = new PIXELFORMATDESCRIPTOR();
                pfd.nSize = (ushort)Marshal.SizeOf(typeof(PIXELFORMATDESCRIPTOR));
                pfd.nVersion = 1;
                pfd.dwFlags = PFD_DRAW_TO_WINDOW | PFD_SUPPORT_OPENGL | PFD_DOUBLEBUFFER;
                pfd.iPixelType = PFD_TYPE_RGBA;
                pfd.cColorBits = 32;
                pfd.cDepthBits = 0;
                pfd.cStencilBits = 0;
                pfd.iLayerType = PFD_MAIN_PLANE;
                return pfd;
            }
        }

        [DllImport("user32.dll")]
        private static extern IntPtr GetDC(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern int ReleaseDC(IntPtr hWnd, IntPtr hDc);

        [DllImport("gdi32.dll", SetLastError = true)]
        private static extern int ChoosePixelFormat(IntPtr hdc, ref PIXELFORMATDESCRIPTOR ppfd);

        [DllImport("gdi32.dll", SetLastError = true)]
        private static extern bool SetPixelFormat(IntPtr hdc, int iPixelFormat, ref PIXELFORMATDESCRIPTOR ppfd);

        [DllImport("gdi32.dll")]
        private static extern bool SwapBuffers(IntPtr hdc);

        [DllImport("opengl32.dll")]
        private static extern IntPtr wglCreateContext(IntPtr hdc);

        [DllImport("opengl32.dll")]
        private static extern bool wglMakeCurrent(IntPtr hdc, IntPtr hglrc);

        [DllImport("opengl32.dll")]
        private static extern bool wglDeleteContext(IntPtr hglrc);

        [DllImport("opengl32.dll")]
        private static extern void glViewport(int x, int y, int width, int height);

        [DllImport("opengl32.dll")]
        private static extern void glClearColor(float red, float green, float blue, float alpha);

        [DllImport("opengl32.dll")]
        private static extern void glClear(uint mask);
    }

    internal sealed class DeadSignalRendererFallbackDiagnostic
    {
        public string Phase = "";
        public string Reason = "";
        public string Renderer = "";
        public string CreatedAtUtc = "";
        public string GlError = "";
        public int ControlWidth;
        public int ControlHeight;
        public int FrameWidth;
        public int FrameHeight;
        public int DestinationWidth;
        public int DestinationHeight;
        public int TextureUploads;
        public int SwapCount;
        public bool VSyncRequested;
        public bool VSyncApplied;
        public string TextureFiltering = "";
        public string CenterPixel = "";
        public string SourceCenterPixel = "";
        public bool CenterPixelMatchesSource;
        public bool FrameContentVerified;
        public int VerificationSamples;
        public int VerificationPassedSamples;
        public int VerificationRequiredSamples;
        public int VerificationTolerance;
        public int VerificationMaxChannelDelta;
        public string VerificationSummary = "";
        public string GlVendor = "";
        public string GlRenderer = "";
        public string GlVersion = "";
    }

    internal static class DeadSignalRendererSettings
    {
        public const string Gdi = "gdi";
        public const string AutoGpu = "auto_gpu";
        public const string ExperimentalGpu = "experimental_gpu";
        public const string FilterNearest = "nearest";
        public const string FilterLinear = "linear";
        public const string SplitQualityQuality = "quality";
        public const string SplitQualityBalanced = "balanced";
        public const string SplitQualityPerformance = "performance";
        public const string FpsUnlimited = "unlimited";
        public const string Fps30 = "30";
        public const string Fps60 = "60";
        public const string Fps90 = "90";
        public const string Fps120 = "120";
        public const string Fps144 = "144";
        public const string DefaultRenderer = AutoGpu;
        private static string pendingNotice = "";
        private static readonly object fallbackDiagnosticLock = new object();
        private static readonly Queue<DeadSignalRendererFallbackDiagnostic> pendingFallbackDiagnostics = new Queue<DeadSignalRendererFallbackDiagnostic>();

        public static string Normalize(string value)
        {
            string key = (value ?? "").Trim().ToLowerInvariant().Replace("-", "_").Replace(" ", "_");
            if (string.IsNullOrEmpty(key) || key == "auto" || key == "auto_gpu" || key == "default") return AutoGpu;
            if (key == "gpu" || key == "experimental" || key == "experimental_gpu") return ExperimentalGpu;
            if (key == "gdi" || key == "compatibility" || key == "fallback") return Gdi;
            return Gdi;
        }

        public static string EffectiveRenderer(string value)
        {
            return Normalize(value) == Gdi ? Gdi : ExperimentalGpu;
        }

        public static string Next(string value)
        {
            string key = Normalize(value);
            if (key == AutoGpu) return Gdi;
            if (key == Gdi) return ExperimentalGpu;
            return AutoGpu;
        }

        public static string Label(string value)
        {
            string key = Normalize(value);
            if (key == AutoGpu) return "Auto GPU";
            return key == ExperimentalGpu ? "Experimental GPU" : "GDI";
        }

        public static IDeadSignalRenderer Create(string value)
        {
            return EffectiveRenderer(value) == ExperimentalGpu
                ? (IDeadSignalRenderer)new ExperimentalGpuDeadSignalRenderer()
                : new GdiDeadSignalRenderer();
        }

        public static double NormalizeRenderScaleValue(double value)
        {
            if (double.IsNaN(value) || double.IsInfinity(value)) return 1.0;
            if (value < 0.50) return 0.50;
            if (value > 1.00) return 1.00;
            return value;
        }

        public static string NormalizeRenderScale(string value)
        {
            string key = (value ?? "").Trim().ToLowerInvariant().Replace("%", "");
            if (key == "50" || key == "0.5") return "50";
            if (key == "67" || key == "66" || key == "0.67" || key == "0.66") return "67";
            if (key == "75" || key == "0.75") return "75";
            if (key == "90" || key == "0.9" || key == "0.90") return "90";
            return "100";
        }

        public static string NextRenderScale(string value)
        {
            string key = NormalizeRenderScale(value);
            if (key == "100") return "90";
            if (key == "90") return "75";
            if (key == "75") return "67";
            if (key == "67") return "50";
            return "100";
        }

        public static double RenderScaleValue(string value)
        {
            string key = NormalizeRenderScale(value);
            if (key == "50") return 0.50;
            if (key == "67") return 0.67;
            if (key == "75") return 0.75;
            if (key == "90") return 0.90;
            return 1.0;
        }

        public static string RenderScaleLabel(string value)
        {
            return NormalizeRenderScale(value) + "%";
        }

        public static string NormalizeTextureFiltering(string value)
        {
            string key = (value ?? "").Trim().ToLowerInvariant();
            return key == FilterLinear || key == "bilinear" || key == "smooth" ? FilterLinear : FilterNearest;
        }

        public static string NextTextureFiltering(string value)
        {
            return NormalizeTextureFiltering(value) == FilterNearest ? FilterLinear : FilterNearest;
        }

        public static string TextureFilteringLabel(string value)
        {
            return NormalizeTextureFiltering(value) == FilterLinear ? "Linear" : "Nearest";
        }

        public static string NormalizeSplitScreenQuality(string value)
        {
            string key = (value ?? "").Trim().ToLowerInvariant();
            if (key == SplitQualityQuality || key == "high" || key == "best") return SplitQualityQuality;
            if (key == SplitQualityPerformance || key == "fast" || key == "max_fps" || key == "strong") return SplitQualityPerformance;
            return SplitQualityBalanced;
        }

        public static string NextSplitScreenQuality(string value)
        {
            string key = NormalizeSplitScreenQuality(value);
            if (key == SplitQualityBalanced) return SplitQualityQuality;
            if (key == SplitQualityQuality) return SplitQualityPerformance;
            return SplitQualityBalanced;
        }

        public static string SplitScreenQualityLabel(string value)
        {
            string key = NormalizeSplitScreenQuality(value);
            if (key == SplitQualityQuality) return "Quality";
            if (key == SplitQualityPerformance) return "Performance";
            return "Balanced";
        }

        public static string NormalizeFpsCap(string value)
        {
            string key = (value ?? "").Trim().ToLowerInvariant();
            if (key == FpsUnlimited || key == "off" || key == "0") return FpsUnlimited;
            if (key == Fps30 || key == Fps90 || key == Fps120 || key == Fps144) return key;
            return Fps60;
        }

        public static string NextFpsCap(string value)
        {
            string key = NormalizeFpsCap(value);
            if (key == Fps60) return Fps90;
            if (key == Fps90) return Fps120;
            if (key == Fps120) return Fps144;
            if (key == Fps144) return Fps30;
            if (key == Fps30) return FpsUnlimited;
            return Fps60;
        }

        public static string FpsCapLabel(string value)
        {
            string key = NormalizeFpsCap(value);
            return key == FpsUnlimited ? "Unlimited" : key + " FPS";
        }

        public static int FpsCapValue(string value)
        {
            string key = NormalizeFpsCap(value);
            if (key == FpsUnlimited) return 0;
            int fps;
            return int.TryParse(key, out fps) ? Math.Max(1, fps) : 60;
        }

        public static void ReportNotice(string message)
        {
            if (!string.IsNullOrWhiteSpace(message)) pendingNotice = message.Trim();
        }

        public static void ReportFallbackDiagnostic(string phase, string reason, DeadSignalOpenGlProductionPresentStatus status)
        {
            DeadSignalRendererFallbackDiagnostic item = new DeadSignalRendererFallbackDiagnostic();
            item.Phase = string.IsNullOrWhiteSpace(phase) ? "unknown" : phase.Trim();
            item.Reason = string.IsNullOrWhiteSpace(reason) ? "Unknown renderer fallback." : reason.Trim();
            item.Renderer = ExperimentalGpu;
            item.CreatedAtUtc = DateTime.UtcNow.ToString("O", System.Globalization.CultureInfo.InvariantCulture);
            if (status != null)
            {
                item.ControlWidth = status.ControlWidth;
                item.ControlHeight = status.ControlHeight;
                item.FrameWidth = status.FrameWidth;
                item.FrameHeight = status.FrameHeight;
                item.DestinationWidth = status.DestinationWidth;
                item.DestinationHeight = status.DestinationHeight;
                item.TextureUploads = status.TextureUploads;
                item.SwapCount = status.SwapCount;
                item.VSyncRequested = status.VSyncRequested;
                item.VSyncApplied = status.VSyncApplied;
                item.TextureFiltering = status.TextureFiltering ?? "";
                item.CenterPixel = ColorText(status.CenterPixel);
                item.SourceCenterPixel = ColorText(status.SourceCenterPixel);
                item.CenterPixelMatchesSource = status.CenterPixelMatchesSource;
                item.FrameContentVerified = status.FrameContentVerified;
                item.VerificationSamples = status.VerificationSamples;
                item.VerificationPassedSamples = status.VerificationPassedSamples;
                item.VerificationRequiredSamples = status.VerificationRequiredSamples;
                item.VerificationTolerance = status.VerificationTolerance;
                item.VerificationMaxChannelDelta = status.VerificationMaxChannelDelta;
                item.VerificationSummary = status.VerificationSummary ?? "";
                item.GlVendor = status.GlVendor ?? "";
                item.GlRenderer = status.GlRenderer ?? "";
                item.GlVersion = status.GlVersion ?? "";
                item.GlError = status.Error ?? "";
            }
            lock (fallbackDiagnosticLock)
            {
                pendingFallbackDiagnostics.Enqueue(item);
                while (pendingFallbackDiagnostics.Count > 12) pendingFallbackDiagnostics.Dequeue();
            }
        }

        public static List<DeadSignalRendererFallbackDiagnostic> ConsumeFallbackDiagnostics()
        {
            List<DeadSignalRendererFallbackDiagnostic> items = new List<DeadSignalRendererFallbackDiagnostic>();
            lock (fallbackDiagnosticLock)
            {
                while (pendingFallbackDiagnostics.Count > 0) items.Add(pendingFallbackDiagnostics.Dequeue());
            }
            return items;
        }

        public static string ConsumeNotice()
        {
            string notice = pendingNotice;
            pendingNotice = "";
            return notice;
        }

        private static string ColorText(Color color)
        {
            if (color.IsEmpty) return "";
            return color.A.ToString(System.Globalization.CultureInfo.InvariantCulture) + "," +
                color.R.ToString(System.Globalization.CultureInfo.InvariantCulture) + "," +
                color.G.ToString(System.Globalization.CultureInfo.InvariantCulture) + "," +
                color.B.ToString(System.Globalization.CultureInfo.InvariantCulture);
        }
    }
}
