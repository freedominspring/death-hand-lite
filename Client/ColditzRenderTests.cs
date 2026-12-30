using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;

namespace DeadSignalNative
{
    internal sealed partial class GameForm
    {
        internal static void RunColditzRenderSelfTest()
        {
            string previous=Profile.TestDataDirectory;
            Profile.TestDataDirectory=Path.Combine(Path.GetTempPath(),"dead-signal-castle-"+Guid.NewGuid().ToString("N"));
            try {
                using(var form=new GameForm(true,new Profile{Username="CastleTest",ProfileId="castle-test"})) {
                    form.selectedMapIndex=1;form.LoadContentForCurrentMap();form.ResetRun();
                    form.running=true;form.paused=false;form.gameOver=false;
                    form.CheckColditzProjection();
                    var shell=form.CastleWorldFaces();
                    RequireShooter(shell.Count>0 && shell.Count<821,"Unexpected castle geometry budget.");
                    foreach(var face in shell) {
                        var v=face.Vertices;
                        for(int n=0;n<4;n++){
                            int a=n*3,b=((n+1)%4)*3;
                            for(int k=0;k<=8;k++) {
                                double t=k/8.0;
                                RequireShooter(form.CastleSolid((int)Math.Floor(v[a]+(v[b]-v[a])*t),
                                    (int)Math.Floor(v[a+1]+(v[b+1]-v[a+1])*t)),"Castle art crosses an open cell or door.");
                            }
                        }
                    }
                    Console.WriteLine("Colditz shell: "+shell.Count+" solid-footprint faces.");
                    form.CheckColditzTemplates();
                    form.CheckColditzThreshold();
                    form.CheckColditzCaptureReuse();
                    form.ClearShooterCapture();
                }
            } finally { Profile.TestDataDirectory=previous;ShooterCanvas.Active=null; }
            Console.WriteLine("Colditz renderer PASS: reference projection, clipping, continuous doorway exposure, tile ceilings, buffer reuse and split isolation.");
        }

        private void CheckColditzThreshold()
        {
            for(int y=1;y<content.MapH-1;y++)for(int x=1;x<content.MapW-1;x++)
            {
                if(content.BaseMap[x,y]!=0)continue;
                foreach(Point d in new[]{new Point(1,0),new Point(0,1)})
                {
                    int xx=x+d.X,yy=y+d.Y;
                    if(content.BaseMap[xx,yy]!=0)continue;
                    int a=RenderCellIndex(x,y),b=RenderCellIndex(xx,yy);
                    if(exteriorCellCache[a]==exteriorCellCache[b])continue;
                    RequireShooter((ceilingTextureCache[a]<0)==exteriorCellCache[a] &&
                        (ceilingTextureCache[b]<0)==exteriorCellCache[b],"Outdoor/indoor tile ceiling disagrees.");
                    double lhs=ExteriorExposure(x+0.5+d.X*0.49,y+0.5+d.Y*0.49);
                    double rhs=ExteriorExposure(x+0.5+d.X*0.51,y+0.5+d.Y*0.51);
                    RequireShooter(Math.Abs(lhs-rhs)<=0.021 && lhs>0.45 && rhs<0.55,"Doorway light jumps at a tile boundary.");
                    renderCameraX=exteriorCellCache[a]?xx+0.5:x+0.5;
                    renderCameraY=exteriorCellCache[a]?yy+0.5:y+0.5;
                    RequireShooter(NearColditzOutdoorOpening(RenderRoomAt(renderCameraX,renderCameraY)),"Exterior scenery disappears through a nearby doorway.");
                    return;
                }
            }
            throw new InvalidOperationException("No open Colditz indoor/outdoor threshold found.");
        }

        private void CheckColditzProjection()
        {
            var random=new Random(391);
            for(int i=0;i<3000;i++) {
                playerAngle=random.NextDouble()*Math.PI*2;
                renderCameraX=random.NextDouble()*90;renderCameraY=random.NextDouble()*60;
                pitch=random.NextDouble()*80-40;adsAmount=i%3==0?1:0;
                double x=renderCameraX+random.NextDouble()*40-20,y=renderCameraY+random.NextDouble()*40-20;
                double w=.2+random.NextDouble()*6,h=.1+random.NextDouble()*7;
                PointF[] a,b;double da,db;bool ca,cb;
                bool aa=TryProjectCastleFace(x,y,0,x+w,y,0,x+w,y,h,x,y,h,out a,out da,out ca);
                bool bb=TryProjectCastleFaceReference(x,y,0,x+w,y,0,x+w,y,h,x,y,h,out b,out db,out cb);
                RequireShooter(aa==bb,"Castle clip visibility changed.");
                if(!aa)continue;
                RequireShooter(ca==cb && da==db && a.Length==b.Length,"Castle depth/texture flag changed.");
                for(int n=0;n<a.Length;n++)RequireShooter(a[n]==b[n],"Castle projected point changed.");
            }
        }

        private void CheckColditzTemplates()
        {
            var expected=new List<CastleFaceProjection>();var actual=new List<CastleFaceProjection>();
            for(int i=0;i<72;i++) {
                paused=i%2==0;playerAngle=i*.19;renderCameraX=35+(i%4)*8;renderCameraY=28+(i%3)*6;
                pitch=i%5*11-22;adsAmount=i%3==0?1:0;double night=(i%7)/6.0;
                expected.Clear();actual.Clear();
                BuildColditzCastleFaceList(expected,night);ProjectCastleWorldFaces(actual,night);
                RequireShooter(expected.Count==actual.Count,"Castle world template lost a face.");
                for(int f=0;f<expected.Count;f++) {
                    var a=expected[f];var b=actual[f];
                    RequireShooter(a.Depth==b.Depth && a.Color==b.Color && a.Shade==b.Shade && a.Detail==b.Detail &&
                        a.Alpha==b.Alpha && a.TextureU==b.TextureU && a.TextureV==b.TextureV &&
                        a.WorldWidth==b.WorldWidth && a.WorldHeight==b.WorldHeight && a.Textured==b.Textured &&
                        a.Points.Length==b.Points.Length,"Castle template changed material or geometry.");
                    for(int p=0;p<a.Points.Length;p++)RequireShooter(a.Points[p]==b.Points[p],"Castle template changed a corner.");
                }
            }
            RequireShooter(castleWorldTemplateBuilds==2,"Castle templates rebuilt for camera or light changes.");
            paused=false;adsAmount=0;pitch=0;
        }

        private void CheckColditzCaptureReuse()
        {
            RoomDef room=null;foreach(var item in content.Rooms)if(item.Exterior){room=item;break;}
            RequireShooter(room!=null,"No courtyard fixture.");
            renderCameraX=room.X+room.W*.5;renderCameraY=room.Y+room.H*.5;
            playerX=renderCameraX;playerY=renderCameraY;playerAngle=.35;
            ClearShooterCastleFrames();int allocations=shooterCastleSurfaceAllocations;
            using(var target=new Bitmap(RenderWidth,RenderHeight,PixelFormat.Format32bppPArgb))
            using(var capture=new ShooterCanvas.Capture()) {
                capture.Register(target);
                for(int i=0;i<40;i++) {
                    capture.Reset();ShooterCanvas.Active=capture;
                    // Exercise the two independently retained viewports without sharing camera state.
                    splitScreenActive=true;splitScreenRenderPlayerIndex=1+i%2;
                    playerAngle=.35+i*.007;renderCameraX+=.003;
                    var old=shooterCastleFrames[splitScreenRenderPlayerIndex];
                    using(var canvas=ShooterCanvas.FromImage(target))DrawShooterCastle(canvas,room,ViewCenterY());
                    var now=shooterCastleFrames[splitScreenRenderPlayerIndex];
                    if(old!=null)RequireShooter(ReferenceEquals(old.Surface,now.Surface) &&
                        ReferenceEquals(old.Capture,now.Capture),"Moving castle allocated another full-screen surface.");
                    RequireShooter(now.Commands.Commands.Count>0,"Castle command buffer became empty.");
                    RequireShooter(now.X==renderCameraX && now.Angle==playerAngle,"Castle projection became stale.");
                    // Fresh drawing must record exactly the same ordered geometry and materials.
                    using(var fresh=new Bitmap(RenderWidth,RenderHeight,PixelFormat.Format32bppPArgb))
                    using(var reference=new ShooterCanvas.Capture()) {
                        reference.Register(fresh);ShooterCanvas.Active=reference;
                        using(var canvas=ShooterCanvas.FromImage(fresh)) {
                            canvas.InterpolationMode=System.Drawing.Drawing2D.InterpolationMode.NearestNeighbor;
                            DrawColditzCastleGeometryLayer(canvas,room,ViewCenterY());
                        }
                        var expected=reference.Frames[fresh].Commands;var actual=now.Commands.Commands;
                        RequireShooter(expected.Count==actual.Count,"Retained castle command count differs from fresh.");
                        for(int n=0;n<expected.Count;n++) {
                            var a=expected[n];var b=actual[n];
                            RequireShooter(a.BlendMode==b.BlendMode && a.Points.Length==b.Points.Length &&
                                a.SourceBounds==b.SourceBounds && a.Scissor==b.Scissor,"Retained castle state differs.");
                            for(int p=0;p<a.Points.Length;p++)RequireShooter(a.Points[p]==b.Points[p],"Retained castle lost movement.");
                        }
                    }
                    ShooterCanvas.Active=capture;
                }
                RequireShooter(shooterCastleSurfaceAllocations-allocations==2,"Split castle surface count grew with frames.");
                RequireShooter(!ReferenceEquals(shooterCastleFrames[1].Surface,shooterCastleFrames[2].Surface),"Split views share castle surface.");
                var first=shooterCastleFrames[1];splitScreenRenderPlayerIndex=1;
                int builds=shooterCastleBuilds;first.Revision--;
                using(var canvas=ShooterCanvas.FromImage(target))DrawShooterCastle(canvas,room,ViewCenterY());
                RequireShooter(shooterCastleBuilds==builds+1,"Texture revision did not invalidate castle.");
            }
            ShooterCanvas.Active=null;splitScreenActive=false;ClearShooterCastleFrames();
        }
    }
}
