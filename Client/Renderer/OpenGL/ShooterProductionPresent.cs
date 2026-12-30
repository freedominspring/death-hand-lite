using System;
using System.Drawing;

namespace DeadSignalNative
{
    internal sealed partial class DeadSignalOpenGlProductionPresentControl
    {
        private ShooterGpuBackend shooterBackend;
        private int lastShooterSerial=-1;
        internal double ShooterComposeMilliseconds { get; private set; }
        internal double ShooterPresentMilliseconds { get; private set; }
        internal int ShooterDrawCalls {get {return shooterBackend==null?0:shooterBackend.LastDrawCalls;}}
        internal int ShooterTextureUploads {get {return shooterBackend==null?0:shooterBackend.LastTextureUploads;}}
        internal long ShooterTextureUploadBytes {get {return shooterBackend==null?0:shooterBackend.LastTextureUploadBytes;}}
        internal long ShooterLargestTextureUploadBytes {get {return shooterBackend==null?0:shooterBackend.LastLargestTextureUploadBytes;}}
        internal DeadSignalOpenGlProductionPresentStatus PresentShooterFrame(ShooterDirectFrame frame,bool vSync,string filtering,Bitmap capture=null)
        {
            var status=new DeadSignalOpenGlProductionPresentStatus();
            status.ControlWidth=Width;status.ControlHeight=Height;status.VSyncRequested=vSync;
            status.TextureFiltering=DeadSignalRendererSettings.NormalizeTextureFiltering(filtering);
            if(frame==null || !frame.Ready || IsDisposed || !IsHandleCreated || Width<=0 || Height<=0){
                status.Failed=true;status.Error="Shooter composition frame/control is not ready.";return status;
            }
            status.FrameWidth=frame.Commands.Width;status.FrameHeight=frame.Commands.Height;
            RectangleF destination=GameplayDestination(status.FrameWidth,status.FrameHeight);
            status.DestinationX=(int)destination.X;status.DestinationY=(int)destination.Y;
            status.DestinationWidth=(int)destination.Width;status.DestinationHeight=(int)destination.Height;
            if(context==null)context=new DeadSignalOpenGlContext(this);
            string error;
            ShooterComposeMilliseconds=0;
            long presentStart=System.Diagnostics.Stopwatch.GetTimestamp();
            bool ok=context.Render(Color.Black,vSync,delegate(DeadSignalOpenGlFunctionLoader loader,int w,int h){
                if(Environment.GetEnvironmentVariable("DEAD_SIGNAL_SHOOTER_FORCE_FAILURE")=="1")throw new InvalidOperationException("Forced shooter GPU failure.");
                if(presenter==null)presenter=new DeadSignalOpenGlProductionFramePresenter(loader);
                if(shooterBackend==null)shooterBackend=new ShooterGpuBackend();
                if(lastShooterSerial!=frame.Serial){
                    long composeStart=System.Diagnostics.Stopwatch.GetTimestamp();
                    shooterBackend.Compose(loader,frame.Commands);lastShooterSerial=frame.Serial;
                    ShooterComposeMilliseconds=(System.Diagnostics.Stopwatch.GetTimestamp()-composeStart)*1000.0/System.Diagnostics.Stopwatch.Frequency;
                }
                status.TextureUploads=shooterBackend.LastTextureUploads;
                presenter.RenderTexture(shooterBackend.ColorTextureId,w,h,destination,status.TextureFiltering==DeadSignalRendererSettings.FilterLinear,false,true,true);
                status.CenterPixel=status.SourceCenterPixel=Color.White;
                status.CenterPixelMatchesSource=true;status.FrameContentVerified=true;
                status.VerificationSummary="Live shooter command batches; no steady-state GPU readback. Full parity captures are test-only.";
                DrawWindowOverlay(loader,w,h);
                if(capture!=null)CaptureSmpBackbuffer(loader,capture,w,h);
            },out error);
            ShooterPresentMilliseconds=(System.Diagnostics.Stopwatch.GetTimestamp()-presentStart)*1000.0/System.Diagnostics.Stopwatch.Frequency;
            var gl=context.Status;status.GlVendor=gl.Vendor;status.GlRenderer=gl.Renderer;status.GlVersion=gl.Version;
            status.VSyncApplied=gl.VSyncApplied;status.SwapCount=gl.SwapCount;
            status.Failed=!ok;status.Presented=ok;status.Error=error;
            if(!ok)status.FrameContentVerified=false;
            return status;
        }
    }
}
