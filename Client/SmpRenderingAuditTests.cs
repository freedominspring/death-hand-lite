using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;

namespace DeadSignalNative
{
    internal static class SmpRenderingAuditTests
    {
        internal static void Run()
        {
            ActorSightRegression();
            ActorProjectionRegression();
            var camera=new SmpCamera(.5,2.35,.5,0,0,200,320,180);
            var lowWall=Face(camera,new[]{3.5,0.0,-5,3.5,2,-5,3.5,2,5,3.5,0,5},0,3.5);
            var depth=new SmpDepthQueries();
            var faces=new List<SmpVoxelFaceProjection>{lowWall};
            var bounds=new RectangleF(130,40,60,115);
            depth.Begin(faces,camera,new float[320*180]);
            using(var region=depth.VisibleRegion(bounds,6)) {
                Check(region.IsVisible(160,80),"Low wall hid exposed head");
                Check(!region.IsVisible(160,140),"Low wall leaked covered body");
            }
            var wall=Face(camera,new[]{3.5,-5.0,-5,3.5,8,-5,3.5,8,5,3.5,-5,5},0,3.5);
            depth.Begin(new List<SmpVoxelFaceProjection>{wall},camera,new float[320*180]);
            using(var region=depth.VisibleRegion(bounds,6)) using(var bitmap=new Bitmap(320,180))
            using(var g=Graphics.FromImage(bitmap)) Check(region.IsEmpty(g),"Solid wall leaked sprite");
            depth.Begin(new List<SmpVoxelFaceProjection>(),camera,new float[320*180]);
            using(var region=depth.VisibleRegion(new RectangleF(-20,-20,80,80),6)) {
                Check(region.IsVisible(1,1),"Screen-edge artwork lost");
                Check(!region.IsVisible(-1,1),"Offscreen region admitted");
            }
            var support=Face(camera,new[]{6.0,0,-2,6,4,-2,6,4,2,6,0,2},0,6);
            var nearPost=Face(camera,new[]{3.5,0,.3,3.5,5,.3,3.5,5,.7,3.5,0,.7},0,3.5);
            depth.Begin(new List<SmpVoxelFaceProjection>{support,nearPost},camera,new float[320*180]);
            using(var region=depth.VisibleRegion(new RectangleF(0,0,320,180),support.Depth,support)) {
                Check(!region.IsVisible(160,90),"Foreground post leaked through surface decal");
                Check(region.IsVisible(200,90),"Surface bias hid exposed decal edge");
            }
            int samples=0;
            foreach(int width in new[]{320,640,960})
            foreach(double yaw in new[]{-.45,0,.45})
            foreach(double pitch in new[]{-SmpCamera.MaxPitch,-.7,0,.7,SmpCamera.MaxPitch}) {
                int height=width*9/16;
                camera=new SmpCamera(.5,2.35,.5,yaw,pitch,width*.625,width,height);
                faces=new List<SmpVoxelFaceProjection>();
                Add(faces,Face(camera,new[]{3.5,0.0,-5,3.5,2,-5,3.5,2,5,3.5,0,5},0,3.5));
                Add(faces,Face(camera,new[]{4.0,0,-.2,4,5,-.2,4,5,.2,4,0,.2},0,4));
                Add(faces,Face(camera,new[]{-5.0,0,-5,12,0,-5,12,0,5,-5,0,5},1,0));
                Add(faces,Face(camera,new[]{4.0,0,2,12,0,2,12,5,2,4,5,2},2,2));
                depth.Begin(faces,camera,new float[width*height]);
                using(var region=depth.VisibleRegion(new RectangleF(0,0,width,height),6)) {
                    for(int y=5;y<height-5;y+=11) for(int x=5;x<width-5;x+=13) {
                        float z=depth.At(x,y);
                        bool expected=z>=6-.0001f,actual=region.IsVisible(x+.5f,y+.5f);
                        if(expected!=actual) {
                            // GDI region edges snap at subpixel boundaries; interior samples must agree.
                            bool edge=actual!=region.IsVisible(x-.5f,y+.5f) || actual!=region.IsVisible(x+1.5f,y+.5f) ||
                                actual!=region.IsVisible(x+.5f,y-.5f) || actual!=region.IsVisible(x+.5f,y+1.5f);
                            Check(edge,"Depth clip differs from pixel-depth oracle");
                        }
                        samples++;
                    }
                }
                if(faces.Count>0) using(var region=depth.VisibleRegion(new RectangleF(0,0,width,height),faces[0].Depth,faces[0])) {
                    // A decal never extends outside its supporting face, including clipped edges.
                    using(var supportPath=new GraphicsPath()) {
                        supportPath.AddPolygon(faces[0].Points);
                        for(int y=7;y<height;y+=19) for(int x=7;x<width;x+=23)
                            if(region.IsVisible(x+.5f,y+.5f)) Check(supportPath.IsVisible(x+.5f,y+.5f),"Decal escaped support polygon");
                    }
                }
            }
            camera=new SmpCamera(.5,2.35,.5,0,0,200,320,180);
            var oversized=new List<SmpVoxelFaceProjection>();
            for(int i=0;i<SmpDepthQueries.MaxObjectClipWork+1;i++) oversized.Add(wall);
            depth.Begin(oversized,camera,new float[320*180]);
            using(var region=depth.VisibleRegion(bounds,6)) using(var bitmap=new Bitmap(320,180))
            using(var g=Graphics.FromImage(bitmap))
                Check(region.IsEmpty(g) && depth.ClipBudgetExceeded==1,"Depth clipping did not fail closed at work cap");
            depth.Begin(new List<SmpVoxelFaceProjection>(),camera,new float[320*180]);
            using(var region=depth.VisibleRegion(bounds,6))
                Check(depth.ClipBudgetExceeded==0 && region.IsVisible(160,80),"Clip budget/cache did not reset");
            var candidates=new List<SmpVoxelFaceProjection>();
            for(int x=40;x>=1;x--) candidates.Add(new SmpVoxelFaceProjection(null,x,Color.White,0,true,20,0,x,0,0));
            candidates.Sort((a,b)=>GameForm.CompareSmpDecorationPriority(a,b,camera,true,40,0,0));
            Check(candidates[0].WorldX==40 && candidates[1].WorldX==1 && candidates[17].WorldX==17,"Near/target decoration priority lost to far candidates");
            foreach(int width in new[]{640,960,1280,1920})
            foreach(bool boss in new[]{false,true})
            foreach(bool objectives in new[]{false,true}) {
                var layout=new SmpHudLayout(width,width*9/16,boss,objectives);
                var panels=new List<RectangleF>{layout.Header,layout.Progression,layout.Presence,layout.Message,layout.Loading,layout.Camp,
                    new Rectangle(width-184,18,164,164)};
                if(boss) panels.Add(layout.Boss);
                if(objectives) panels.Add(layout.Objectives);
                else Check(layout.Objectives.Height==0,"Empty objective tracker reserved a panel");
                if(!layout.Weather.IsEmpty) panels.Add(layout.Weather);
                for(int a=0;a<panels.Count;a++) for(int b=a+1;b<panels.Count;b++)
                    Check(!panels[a].IntersectsWith(panels[b]),"HUD reservations overlap at "+width+" boss="+boss+": "+a+"/"+b);
            }
            Console.WriteLine("SMP rendering audit PASS: full/partial walls, screen edges, "+samples+
                " depth samples over 45 views, surface bounds, work-cap reset, near/target selection and 32 HUD layouts");
        }

        private static void ActorSightRegression()
        {
            foreach(int sx in new[]{-1,1}) foreach(int sz in new[]{-1,1})
            foreach(bool swap in new[]{false,true}) foreach(bool reverse in new[]{false,true}) {
                double x=sx*(swap ? .53 : .5),z=sz*(swap ? .5 : .53);
                double tx=x+sx*6,tz=z+sz*6;
                int wallX=sx>0 ? (swap ? 4 : 3) : (swap ? -5 : -4);
                int wallZ=sz>0 ? (swap ? 3 : 4) : (swap ? -4 : -5);
                Func<int,int,int,int> corner=(bx,by,bz)=>bx==wallX && bz==wallZ ? 3 : 0;
                Check(!SmpActorPresentation.Visible(corner,reverse ? tx : x,2.35,reverse ? tz : z,
                    reverse ? x : tx,1,reverse ? z : tz),"Actor sight skipped a solid voxel corner");
            }
            Func<int,int,int,int> air=(x,y,z)=>0;
            Check(SmpActorPresentation.Visible(air,.5,2.35,.5,6.5,1,6.53),"Clear diagonal sight hidden");
            Check(SmpActorPresentation.Visible((x,y,z)=>x==3 && y<2 ? 3 : 0,.5,2.35,.5,6.5,1,.5),
                "Partial wall hid exposed actor head");
            Check(SmpActorPresentation.Visible((x,y,z)=>x==3 ? 3 : 0,3,2.35,.5,.5,1,.5),
                "Wall behind boundary-start ray hid actor");
            Check(!SmpActorPresentation.Visible((x,y,z)=>y==2 ? 3 : 0,.5,4.35,.5,.5,0,.5),
                "Vertical sight skipped solid floor");
            int reads=0;
            Check(!SmpActorPresentation.Visible((x,y,z)=>{reads++;return 0;},.5,2.35,.5,1000000.5,1,.5) &&
                reads<=3*SmpActorPresentation.MaxVisibilityCells,"Actor sight traversal exceeded its work cap");
            Check(!SmpActorPresentation.Visible(air,.5,2.35,.5,double.NaN,1,.5),"Invalid actor position admitted");
            Console.WriteLine("SMP actor sight PASS: 16 corner directions, partial cover, axis/boundary rays and bounded traversal");
        }

        private static void ActorProjectionRegression()
        {
            var camera=new SmpCamera(.5,2.35,.5,0,0,200,320,180);
            RectangleF bounds;double depth,min,max;PointF feet,head;double feetDepth,headDepth;
            Check(SmpActorPresentation.TryProject(camera,6.5,1,.5,1.8,out bounds,out depth,out min,out max),"Level actor projection lost");
            camera.Project(6.5,1,.5,out feet,out feetDepth);
            Check(Math.Abs(bounds.Bottom-feet.Y)<.001 && Math.Abs(bounds.Left+bounds.Width*.5-feet.X)<.001 &&
                Math.Abs(bounds.Height-SmpActorPresentation.Size(camera.Projection,feetDepth,1.8))<.001 &&
                Math.Abs(depth-feetDepth)<.00001,"Level sprite anchors/scale changed");
            camera=new SmpCamera(.5,2.35,.5,0,.7,200,320,180);
            bool feetVisible=camera.Project(1.1,1,.5,out feet,out feetDepth);
            bool headVisible=camera.Project(1.1,2.8,.5,out head,out headDepth);
            Check(!feetVisible && headVisible,"Feet-behind/head-visible fixture invalid");
            Check(SmpActorPresentation.TryProject(camera,1.1,1,.5,1.8,out bounds,out depth,out min,out max),"Visible pitched head rejected");
            Check(Math.Abs(bounds.Top-head.Y)<.001 && min>=SmpCamera.Near && max>=min && depth>=min && depth<=max &&
                bounds.Height<=camera.Height*SmpActorPresentation.MaxScreenHeightRatio,"Pitched proxy flipped, ballooned or lost depth range");
            var pixel=new Point(160,(int)Math.Ceiling(bounds.Top)+3);
            var foreground=Face(camera,new[]{.8,-10.0,-10,.8,10,-10,.8,10,10,.8,-10,10},0,.8);
            var background=Face(camera,new[]{2.5,-10.0,-10,2.5,10,-10,2.5,10,10,2.5,-10,10},0,2.5);
            Check(ProjectionPixel(camera,bounds,depth,new List<SmpVoxelFaceProjection>(),pixel).R>200,"Pitched head pixels blank or flipped");
            Check(ProjectionPixel(camera,bounds,depth,new List<SmpVoxelFaceProjection>{foreground},pixel).R<20,"Pitched head leaked through foreground wall");
            Check(ProjectionPixel(camera,bounds,depth,new List<SmpVoxelFaceProjection>{background},pixel).R>200,"Background wall hid pitched head");
            foreach(double crossing in new[]{0.0,SmpCamera.Near}) {
                double distance=(crossing+1.35*Math.Sin(.7))/Math.Cos(.7);
                RectangleF before,after;double d0,n0,f0,d1,n1,f1;
                bool beforeVisible=SmpActorPresentation.TryProject(camera,.5+distance-.00001,1,.5,1.8,out before,out d0,out n0,out f0);
                bool afterVisible=SmpActorPresentation.TryProject(camera,.5+distance+.00001,1,.5,1.8,out after,out d1,out n1,out f1);
                Check(beforeVisible && afterVisible,"Near-plane crossing lost head");
                Check(Math.Abs(before.Top-after.Top)<.1 && Math.Abs(before.Height-after.Height)<.1 && Math.Abs(d0-d1)<.001,
                    "Near-plane crossing made sprite jump");
            }
            int views=0;
            foreach(int width in new[]{320,640,960}) foreach(double yaw in new[]{0,1.4,3.1})
            foreach(double pitch in new[]{-SmpCamera.MaxPitch,-.7,0,.7,SmpCamera.MaxPitch})
            foreach(double distance in new[]{.25,.6,3,12}) {
                camera=new SmpCamera(123456,32.35,-987654,yaw,pitch,width*.625,width,width*9/16);
                Check(SmpActorPresentation.TryProject(camera,camera.X+camera.Forward.X*distance,
                    camera.Y+camera.Forward.Y*distance-.9,camera.Z+camera.Forward.Z*distance,1.8,out bounds,out depth,out min,out max),
                    "Centered upright proxy vanished at pitch/range "+pitch+"/"+distance);
                Check(!float.IsNaN(bounds.Top) && !float.IsInfinity(bounds.Top) &&
                    bounds.Height>0 && bounds.Height<=camera.Height*SmpActorPresentation.MaxScreenHeightRatio+.001 &&
                    bounds.IntersectsWith(new RectangleF(0,0,width,width*9/16)) && min>=SmpCamera.Near && min<=depth && depth<=max,
                    "Invalid or unbounded actor proxy");
                views++;
            }
            camera=new SmpCamera(.5,2.35,.5,0,0,200,320,180);
            foreach(double screenX in new[]{-20.0,340.0})
                Check(SmpActorPresentation.TryProject(camera,5.5,1,.5+(screenX-160)*5/200,1.8,out bounds,out depth,out min,out max),
                    "Partially visible screen-edge actor rejected");
            Check(!SmpActorPresentation.TryProject(camera,-2,1,.5,1.8,out bounds,out depth,out min,out max) &&
                bounds.IsEmpty && depth==0 && min==0 && max==0,"Behind-camera proxy admitted or stale outputs returned");
            Check(!SmpActorPresentation.TryProject(camera,1.1,1,1000,1.8,out bounds,out depth,out min,out max),"Offscreen proxy admitted");
            Check(!SmpActorPresentation.TryProject(camera,double.NaN,1,.5,1.8,out bounds,out depth,out min,out max) &&
                !SmpActorPresentation.TryProject(camera,1.1,1,.5,0,out bounds,out depth,out min,out max),"Invalid actor proxy admitted");
            Console.WriteLine("SMP actor projection PASS: level parity, head/foreground/background pixels, near-plane continuity, "+views+
                " bounded views including +/-85-degree pitch, screen edges and rejection reset");
        }
        private static Color ProjectionPixel(SmpCamera camera,RectangleF bounds,double depth,List<SmpVoxelFaceProjection> faces,Point pixel)
        {
            var query=new SmpDepthQueries();
            query.Begin(faces,camera,null);
            using(var sprite=new Bitmap(64,64)) using(var artwork=Graphics.FromImage(sprite))
            using(var frame=new Bitmap((int)camera.Width,(int)camera.Height)) using(var g=Graphics.FromImage(frame))
            using(var region=query.VisibleRegion(bounds,depth)) {
                artwork.FillRectangle(Brushes.Red,0,0,64,16);
                artwork.FillRectangle(Brushes.Lime,0,16,64,32);
                artwork.FillRectangle(Brushes.Blue,0,48,64,16);
                g.Clear(Color.Black);g.SetClip(region,CombineMode.Intersect);
                g.InterpolationMode=InterpolationMode.NearestNeighbor;
                g.DrawImage(sprite,bounds,new RectangleF(0,0,64,64),GraphicsUnit.Pixel);
                return frame.GetPixel(pixel.X,pixel.Y);
            }
        }

        internal static void Capture(string assetsRoot,string output)
        {
            Directory.CreateDirectory(output);
            var camera=new SmpCamera(.5,2.35,.5,0,0,200,320,180);
            var depth=new SmpDepthQueries();
            var low=Face(camera,new[]{3.5,0.0,-5,3.5,2,-5,3.5,2,5,3.5,0,5},0,3.5);
            var post=Face(camera,new[]{3.5,-3.0,.3,3.5,6,.3,3.5,6,.7,3.5,-3,.7},0,3.5);
            var full=Face(camera,new[]{3.5,-5.0,-5,3.5,8,-5,3.5,8,5,3.5,-5,5},0,3.5);
            using(var atlas=new Bitmap(Path.Combine(assetsRoot,"exploration_smp","smp_structure_sheet_0_292.png"))) {
                Rectangle source=new Rectangle(atlas.Width*3/4,atlas.Height*3/4,atlas.Width/4,atlas.Height/4);
                foreach(string scene in new[]{"clear","low_wall","post","full_wall"}) {
                    var faces=new List<SmpVoxelFaceProjection>();
                    if(scene=="low_wall") faces.Add(low);
                    if(scene=="post") faces.Add(post);
                    if(scene=="full_wall") faces.Add(full);
                    depth.Begin(faces,camera,new float[320*180]);
                    using(var bitmap=new Bitmap(320,180,PixelFormat.Format32bppArgb))
                    using(var g=Graphics.FromImage(bitmap)) {
                        g.Clear(Color.FromArgb(55,75,85));
                        foreach(var face in faces) g.FillPolygon(Brushes.DimGray,face.Points);
                        using(var region=depth.VisibleRegion(new RectangleF(0,0,320,180),6)) {
                            g.SetClip(region,CombineMode.Intersect);
                            g.FillEllipse(Brushes.Black,new RectangleF(112,141,96,12));
                            g.DrawImage(atlas,new Rectangle(95,35,130,115),source,GraphicsUnit.Pixel);
                        }
                        bitmap.Save(Path.Combine(output,"camp_"+scene+".png"),ImageFormat.Png);
                    }
                }
            }
        }

        private static void Add(List<SmpVoxelFaceProjection> faces,SmpVoxelFaceProjection face) {if(face!=null) faces.Add(face);}
        internal static SmpVoxelFaceProjection Face(SmpCamera camera,double[] v,int axis,double plane)
        {
            PointF[] points=null;double depth,min,max;
            if(new SmpFrustumProjector().Project(camera,new SmpVector(v[0],v[1],v[2]),new SmpVector(v[3],v[4],v[5]),
                new SmpVector(v[6],v[7],v[8]),new SmpVector(v[9],v[10],v[11]),ref points,out depth,out min,out max)==0) return null;
            return new SmpVoxelFaceProjection(points,depth,Color.Gray,0,axis==1,3,0,0,0,0) {
                Axis=axis,Plane=plane,MinDepth=min,MaxDepth=max,WorldVertices=v,Light=1
            };
        }
        private static void Check(bool condition,string message) {if(!condition) throw new Exception("SMP render audit: "+message);}
    }
}
