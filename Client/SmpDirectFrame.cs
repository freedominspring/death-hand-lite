using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;

namespace DeadSignalNative
{
    // UI-thread-owned frame packet. The pooled face list and overlay remain valid
    // until the next generated frame, just like the existing CPU frame bitmap.
    internal sealed class SmpDirectFrame : IDisposable
    {
        internal Bitmap Background, Overlay;
        internal List<SmpVoxelFaceProjection> Faces;
        internal SmpCamera Camera;
        internal int[][] Tiles;
        internal double Daylight, Mining;
        internal int TargetX,TargetY,TargetZ,Serial;
        internal bool Target,Ready;
        internal Action CpuFallback;
        internal Func<Bitmap> CpuReference;
        private bool resolving;
        internal void Resize(int w,int h)
        {
            if(Background!=null && Background.Height==h) return;
            if(Background!=null) Background.Dispose();
            // The sky/haze is constant across X: one column reproduces it without a full-frame upload.
            Background=new Bitmap(1,h,PixelFormat.Format32bppPArgb);
        }
        internal void EnsureCpuFrame()
        {
            if(!Ready || resolving) return;
            resolving=true;
            try {
                if(CpuFallback==null) throw new InvalidOperationException("SMP direct frame has no CPU fallback.");
                CpuFallback();
                Ready=false;
            }
            finally {resolving=false;}
        }
        public void Dispose()
        {
            Ready=false;
            if(Background!=null) {Background.Dispose();Background=null;}
            Overlay=null;Faces=null;Tiles=null;CpuFallback=null;CpuReference=null;
        }
    }

    internal sealed partial class GameForm
    {
        private SmpDirectFrame smpDirectFrame;
        private bool smpDirectCapture,smpDirectSuppress;
        private readonly bool smpDirectDisabled=Environment.GetEnvironmentVariable("DEAD_SIGNAL_SMP_DIRECT_DISABLE")=="1" ||
            Environment.GetEnvironmentVariable("DEAD_SIGNAL_SMP_GPU_DISABLE")=="1";

        private bool CanCaptureSmpDirectFrame()
        {
            if(smpDirectDisabled || smpDirectSuppress || !IsExplorationSmp() || splitScreenActive ||
                IsMenuVisible() || !IsHandleCreated || renderer==null || renderer.Id!=DeadSignalRendererSettings.ExperimentalGpu ||
                !DeadSignalOpenGlProductionPresentFlags.ProductionPresentEnabled() ||
                DeadSignalOpenGlProductionPresentFlags.ForceFallbackEnabled()) return false;
            if(smpVoxelRaster==null) smpVoxelRaster=new SmpVoxelRaster();
            if(!smpVoxelRaster.Available) return false;
            string ignored;
            return DeadSignalOpenGlRuntimeCompatibility.AllowsProductionPresent(this,out ignored);
        }

        private void BeginSmpDirectCapture()
        {
            if(smpDirectFrame==null) {
                smpDirectFrame=new SmpDirectFrame();
                smpDirectFrame.CpuReference=delegate {
                    var reference=new Bitmap(RenderWidth,RenderHeight,PixelFormat.Format32bppPArgb);
                    bool old=smpDirectSuppress,oldCapture=smpDirectCapture;
                    smpDirectSuppress=true;smpDirectCapture=false;
                    try {using(var g=Graphics.FromImage(reference)) RenderSingleGameplayView(g,true);return reference;}
                    catch {reference.Dispose();throw;}
                    finally {smpDirectSuppress=old;smpDirectCapture=oldCapture;}
                };
                smpDirectFrame.CpuFallback=delegate {
                    bool old=smpDirectSuppress,oldCapture=smpDirectCapture;
                    smpDirectSuppress=true;smpDirectCapture=false;
                    try { using(var g=Graphics.FromImage(frame)) RenderSingleGameplayView(g,true); }
                    finally {smpDirectSuppress=old;smpDirectCapture=oldCapture;}
                };
            }
            smpDirectFrame.Resize(RenderWidth,RenderHeight);
            smpDirectFrame.Overlay=frame;
        }

        private void DrawSmpFrameBackground(Graphics g,Rectangle view,int horizon)
        {
            if(smpDirectCapture) {
                BeginSmpDirectCapture();
                using(var background=Graphics.FromImage(smpDirectFrame.Background))
                    DrawExplorationSmpSky(background,view,horizon);
                g.Clear(Color.Transparent);
            } else DrawExplorationSmpSky(g,view,horizon);
        }
    }
}
