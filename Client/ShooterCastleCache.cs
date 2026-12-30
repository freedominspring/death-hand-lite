using System;
using System.Drawing;
using System.Drawing.Imaging;

namespace DeadSignalNative
{
    internal sealed partial class GameForm
    {
        private readonly ShooterCastleFrame[] shooterCastleFrames=new ShooterCastleFrame[3];
        private int shooterCastleBuilds;
        private int shooterCastleSurfaceAllocations;
        private sealed class ShooterCastleFrame:IDisposable
        {
            internal Bitmap Surface;
            internal ShooterCanvas.Capture Capture;
            internal ShooterGpuFrame Commands;
            internal NativeAssets Assets;
            internal RoomDef Room;
            internal long Revision;
            internal int Horizon,Night;
            internal double X,Y,Angle,Fov;
            public void Dispose(){if(Capture!=null)Capture.Dispose();if(Surface!=null)Surface.Dispose();Capture=null;Surface=null;Commands=null;}
        }
        private void ClearShooterCastleFrames()
        {
            for(int i=0;i<shooterCastleFrames.Length;i++){if(shooterCastleFrames[i]!=null)shooterCastleFrames[i].Dispose();shooterCastleFrames[i]=null;}
        }
        private void DrawShooterCastle(ShooterCanvas canvas,RoomDef room,int horizon)
        {
            int index=splitScreenActive?Math.Max(1,Math.Min(2,splitScreenRenderPlayerIndex)):0;
            ShooterCastleFrame cache=shooterCastleFrames[index];
            double fov=CurrentFov();int night=(int)Math.Round(OutdoorNightPower()*12);
            if(cache==null || !ReferenceEquals(cache.Assets,assets) || cache.Revision!=assets.Revision ||
                cache.Room!=room || cache.Surface.Width!=RenderWidth || cache.Surface.Height!=RenderHeight ||
                cache.X!=renderCameraX || cache.Y!=renderCameraY || cache.Angle!=playerAngle ||
                cache.Fov!=fov || cache.Horizon!=horizon || cache.Night!=night)
            {
                shooterCastleBuilds++;
                if(cache==null || cache.Surface.Width!=RenderWidth || cache.Surface.Height!=RenderHeight) {
                    if(cache!=null)cache.Dispose();
                    cache=new ShooterCastleFrame{Surface=new Bitmap(RenderWidth,RenderHeight,PixelFormat.Format32bppPArgb),
                        Capture=new ShooterCanvas.Capture()};
                    shooterCastleFrames[index]=cache;cache.Capture.Register(cache.Surface);
                    shooterCastleSurfaceAllocations++;
                } else cache.Capture.Reset();
                cache.Assets=assets;cache.Room=room;cache.X=renderCameraX;cache.Y=renderCameraY;
                cache.Angle=playerAngle;cache.Fov=fov;cache.Horizon=horizon;cache.Night=night;
                using(var clear=System.Drawing.Graphics.FromImage(cache.Surface))clear.Clear(Color.Transparent);
                ShooterCanvas.Capture previous=ShooterCanvas.Active;
                try{
                    ShooterCanvas.Active=cache.Capture;
                    using(var draw=ShooterCanvas.FromImage(cache.Surface)){
                        draw.InterpolationMode=System.Drawing.Drawing2D.InterpolationMode.NearestNeighbor;
                        DrawColditzCastleGeometryLayer(draw,room,horizon);
                    }
                    cache.Commands=cache.Capture.Frames[cache.Surface];cache.Revision=assets.Revision;
                }finally{ShooterCanvas.Active=previous;}
            }
            canvas.DrawRetainedFrame(cache.Commands);
        }
    }
}
