using System;
using System.Drawing;

namespace DeadSignalNative
{
    internal sealed class ShooterDirectFrame : IDisposable
    {
        internal ShooterCanvas.Capture Capture;
        internal ShooterGpuFrame Commands;
        internal Action CpuReference;
        internal int Serial;
        internal bool Ready, CpuReady;
        internal void EnsureCpuFrame()
        {
            if(CpuReady || CpuReference==null)return;
            CpuReference();CpuReady=true;
        }
        public void Dispose(){if(Capture!=null)Capture.Dispose();Capture=null;Commands=null;Ready=false;}
    }

    internal sealed partial class GameForm
    {
        private ShooterDirectFrame shooterDirectFrame;
        private bool shooterCpuReference;
        private bool shooterFullResolutionReference;
        private int shooterSerial;

        private bool BeginShooterCapture()
        {
            if(shooterDirectFrame!=null){shooterDirectFrame.Dispose();shooterDirectFrame=null;}
            F05FinishAssetDraw();
            if(shooterCpuReference || IsExplorationSmp() || IsMenuVisible() || renderer==null ||
                !DeadSignalOpenGlRuntimeCompatibility.CanRecordGameplay ||
                (liteRustHosted ? liteHostShooter==null || liteHostShooter.Disabled :
                    renderer.Id!=DeadSignalRendererSettings.ExperimentalGpu) ||
                Environment.GetEnvironmentVariable("DEAD_SIGNAL_SHOOTER_CPU_REFERENCE")=="1")return false;
            var capture=new ShooterCanvas.Capture();capture.Serial=++shooterSerial;
            capture.Register(frame);
            if(splitScreenActive)capture.Register(splitViewFrame);
            ShooterCanvas.Active=capture;
            shooterDirectFrame=new ShooterDirectFrame{Capture=capture,Serial=shooterSerial};
            return true;
        }

        private void EndShooterCapture()
        {
            ShooterCanvas.Active=null;
            if(shooterDirectFrame==null || shooterDirectFrame.Capture==null)return;
            shooterDirectFrame.Commands=shooterDirectFrame.Capture.Frames[frame];
            shooterDirectFrame.Ready=true;
            shooterDirectFrame.CpuReference=delegate
            {
                shooterCpuReference=true;
                try {
                    if(splitScreenActive)RenderSplitScreenGameplayFrame();
                    else using(var g=ShooterCanvas.FromImage(frame))RenderSingleGameplayView(g,true);
                } finally {shooterCpuReference=false;}
            };
        }
        private void ClearShooterCapture()
        {
            ShooterCanvas.Active=null;
            if(shooterDirectFrame!=null)shooterDirectFrame.Dispose();
            shooterDirectFrame=null;
            ClearShooterCastleFrames();
        }
    }
}
