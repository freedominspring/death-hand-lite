using System;
using System.Diagnostics;
using System.Drawing;

namespace DeadSignalNative
{
    internal struct SmpVector
    {
        internal double X, Y, Z;
        internal SmpVector(double x,double y,double z) { X=x; Y=y; Z=z; }
    }

    // Same orthonormal basis for projection, texture rays, actors and interaction.
    internal struct SmpCamera
    {
        internal const double Near = 0.18;
        internal const double MaxPitch = Math.PI * 85 / 180;
        internal double X,Y,Z, Projection, Width,Height;
        internal SmpVector Right, Up, Forward;
        internal SmpCamera(double x,double y,double z,double yaw,double pitch,double projection,int width,int height)
        {
            X=x; Y=y; Z=z; Projection=projection; Width=width; Height=height;
            double cy=Math.Cos(yaw),sy=Math.Sin(yaw),cp=Math.Cos(pitch),sp=Math.Sin(pitch);
            Right=new SmpVector(-sy,0,cy);
            Up=new SmpVector(-cy*sp,cp,-sy*sp);
            Forward=new SmpVector(cy*cp,sp,sy*cp);
        }
        internal static double LimitPitch(double pitch) { return Math.Max(-MaxPitch,Math.Min(MaxPitch,pitch)); }
        internal SmpVector Transform(double x,double y,double z)
        {
            double dx=x-X,dy=y-Y,dz=z-Z;
            return new SmpVector(dx*Right.X+dz*Right.Z,dx*Up.X+dy*Up.Y+dz*Up.Z,dx*Forward.X+dy*Forward.Y+dz*Forward.Z);
        }
        internal SmpVector Ray(double screenX,double screenY)
        {
            double right=(screenX-Width*0.5)/Projection,up=(Height*0.5-screenY)/Projection;
            return new SmpVector(Forward.X+Right.X*right+Up.X*up,Forward.Y+Up.Y*up,Forward.Z+Right.Z*right+Up.Z*up);
        }
        internal bool Project(double x,double y,double z,out PointF point,out double depth)
        {
            SmpVector v=Transform(x,y,z); depth=v.Z;
            point=depth<Near ? PointF.Empty : new PointF((float)(Width*0.5+v.X*Projection/depth),(float)(Height*0.5-v.Y*Projection/depth));
            return depth>=Near;
        }
    }

    // Bounded per-instance scratch storage; no Lists or per-vertex heap arrays.
    internal sealed class SmpFrustumProjector
    {
        private readonly SmpVector[] a=new SmpVector[16], b=new SmpVector[16];
        internal readonly PointF[] OriginalPoints=new PointF[4];
        internal bool Clipped, OriginalInFront;
        internal int Project(SmpCamera camera,SmpVector v0,SmpVector v1,SmpVector v2,SmpVector v3,
            ref PointF[] points,out double depth,out double minDepth,out double maxDepth)
        {
            a[0]=camera.Transform(v0.X,v0.Y,v0.Z); a[1]=camera.Transform(v1.X,v1.Y,v1.Z);
            a[2]=camera.Transform(v2.X,v2.Y,v2.Z); a[3]=camera.Transform(v3.X,v3.Y,v3.Z);
            Clipped=false; OriginalInFront=true;
            for(int i=0;i<4;i++) {
                OriginalInFront &= a[i].Z>=SmpCamera.Near;
                if(a[i].Z>=SmpCamera.Near) OriginalPoints[i]=new PointF((float)(camera.Width*0.5+a[i].X*camera.Projection/a[i].Z),(float)(camera.Height*0.5-a[i].Y*camera.Projection/a[i].Z));
            }
            SmpVector[] input=a,output=b; int count=4;
            double hx=camera.Width*0.5/camera.Projection,hy=camera.Height*0.5/camera.Projection;
            depth=0; minDepth=double.MaxValue; maxDepth=0;
            for(int plane=0;plane<5;plane++)
            {
                int n=0; SmpVector last=input[count-1]; double dl=Distance(last,plane,hx,hy);
                for(int i=0;i<count;i++)
                {
                    SmpVector next=input[i]; double dn=Distance(next,plane,hx,hy);
                    Clipped |= dn<0;
                    if((dl>=0)!=(dn>=0))
                    {
                        double t=dl/(dl-dn);
                        output[n++]=new SmpVector(last.X+(next.X-last.X)*t,last.Y+(next.Y-last.Y)*t,last.Z+(next.Z-last.Z)*t);
                    }
                    if(dn>=0) output[n++]=next;
                    last=next; dl=dn;
                }
                if(n<3) return 0;
                SmpVector[] swap=input; input=output; output=swap; count=n;
            }
            if(points==null || points.Length!=count) points=new PointF[count];
            for(int i=0;i<count;i++)
            {
                SmpVector v=input[i]; depth+=v.Z; minDepth=Math.Min(minDepth,v.Z); maxDepth=Math.Max(maxDepth,v.Z);
                points[i]=new PointF((float)(camera.Width*0.5+v.X*camera.Projection/v.Z),(float)(camera.Height*0.5-v.Y*camera.Projection/v.Z));
            }
            depth/=count; return count;
        }
        private static double Distance(SmpVector v,int plane,double hx,double hy)
        {
            switch(plane) { case 0:return v.Z-SmpCamera.Near; case 1:return v.X+v.Z*hx;
                case 2:return v.Z*hx-v.X; case 3:return v.Y+v.Z*hy; default:return v.Z*hy-v.Y; }
        }

        internal static void SelfTest()
        {
            var clip=new SmpFrustumProjector(); PointF[] points=null;
            foreach(int width in new[]{640,960,1920})
            foreach(double pitch in new[]{-SmpCamera.MaxPitch,-0.6,0,0.6,SmpCamera.MaxPitch})
            foreach(double yaw in new[]{0,1.4,3.1})
            {
                var c=new SmpCamera(123456,32,-987654,yaw,pitch,width/(2*Math.Tan(0.8)),width,width*9/16);
                foreach(PointF pixel in new[]{new PointF(width*0.5f,(float)c.Height*0.5f),new PointF(15,20),new PointF(width-15,(float)c.Height-20)})
                {
                    SmpVector ray=c.Ray(pixel.X,pixel.Y); PointF screen; double d;
                    if(!c.Project(c.X+ray.X*5,c.Y+ray.Y*5,c.Z+ray.Z*5,out screen,out d) ||
                        Math.Abs(screen.X-pixel.X)>0.005 || Math.Abs(screen.Y-pixel.Y)>0.005 || Math.Abs(d-5)>0.00001)
                        throw new Exception("SMP perspective projection/ray mismatch");
                }
                SmpVector front=c.Forward;
                PointF center; double centerDepth;
                c.Project(c.X+front.X*7,c.Y+front.Y*7,c.Z+front.Z*7,out center,out centerDepth);
                if(Math.Abs(center.X-width*0.5)>0.01 || Math.Abs(center.Y-c.Height*0.5)>0.01) throw new Exception("Aim center changed with pitch");
            }
            var camera=new SmpCamera(0,2,0,0,-0.5,400,960,540);
            double depth,min,max;
            int n=clip.Project(camera,new SmpVector(-1,0,-10),new SmpVector(20,0,-10),new SmpVector(20,0,10),new SmpVector(-1,0,10),ref points,out depth,out min,out max);
            if(n<3 || min<SmpCamera.Near-0.00001) throw new Exception("Clipped floor vanished");
            foreach(PointF p in points) if(p.X<-0.01 || p.X>960.01 || p.Y<-0.01 || p.Y>540.01) throw new Exception("Frustum clipping escaped viewport");
            PointF[] reusable=points;
            for(int i=0;i<10000;i++) clip.Project(camera,new SmpVector(-1,0,-10),new SmpVector(20,0,-10),new SmpVector(20,0,10),new SmpVector(-1,0,10),ref points,out depth,out min,out max);
            if(!object.ReferenceEquals(points,reusable)) throw new Exception("Projection did not reuse output storage");
            var edgeCamera=new SmpCamera(0,2,0,0,0,400,960,540);
            clip.Project(edgeCamera,new SmpVector(2,3,-5),new SmpVector(2,3,1),new SmpVector(2,1,1),new SmpVector(2,1,-5),ref points,out depth,out min,out max);
            if(!clip.Clipped || !clip.OriginalInFront || clip.OriginalPoints[0].X>=0) throw new Exception("Screen-edge decoration lost original anchor");
            // Level-camera parity against the old allocator-heavy projection, then paired work.
            double[] quad={5,3,-1,5,3,1,5,1,1,5,1,-1};
            var level=new SmpCamera(0,2,0,0,0,400,960,540);
            clip.Project(level,new SmpVector(5,3,-1),new SmpVector(5,3,1),new SmpVector(5,1,1),new SmpVector(5,1,-1),ref points,out depth,out min,out max);
            PointF[] old=SmpTerrainMesh.Project(quad,0,2,0,0,400,480,270,out depth);
            for(int i=0;i<4;i++) if(Math.Abs(old[i].X-points[i].X)>0.001 || Math.Abs(old[i].Y-points[i].Y)>0.001)
                throw new Exception("Level camera changed geometry");
            int gc=GC.CollectionCount(0);
            var watch=Stopwatch.StartNew();
            for(int i=0;i<30000;i++) SmpTerrainMesh.Project(quad,0,2,0,0,400,480,270,out depth);
            double oldMs=watch.Elapsed.TotalMilliseconds; int oldGc=GC.CollectionCount(0)-gc;
            watch.Restart(); gc=GC.CollectionCount(0);
            for(int i=0;i<30000;i++) clip.Project(level,new SmpVector(5,3,-1),new SmpVector(5,3,1),new SmpVector(5,1,1),new SmpVector(5,1,-1),ref points,out depth,out min,out max);
            Console.WriteLine("SMP projection 30k faces: old="+oldMs.ToString("F1")+"ms / "+oldGc+" Gen0, reusable="+watch.Elapsed.TotalMilliseconds.ToString("F1")+"ms / "+(GC.CollectionCount(0)-gc)+" Gen0 (microbenchmark)");
            Console.WriteLine("SMP perspective: inverse rays, +/-85-degree pitch, large coordinates, near/frustum clipping and buffer reuse PASS");
        }
    }

    internal sealed partial class GameForm
    {
        private readonly SmpFrustumProjector smpFaceProjector=new SmpFrustumProjector();
        private readonly System.Collections.Generic.List<SmpVoxelFaceProjection> smpFacePool=new System.Collections.Generic.List<SmpVoxelFaceProjection>();
        private SmpCamera smpSceneCamera;
        private void ApplySmpLook(double yawDelta,double pitchDelta)
        {
            explorationSmpYaw+=yawDelta;
            explorationSmpPitch=SmpCamera.LimitPitch(explorationSmpPitch+pitchDelta);
        }

        private SmpCamera CurrentSmpCamera()
        {
            return new SmpCamera(explorationSmpX,explorationSmpY+0.35,explorationSmpZ,explorationSmpYaw,ExplorationSmpPitchRadians(),
                RenderWidth/(2*Math.Tan(ExplorationSmpVoxelFovRadians*0.5)),RenderWidth,RenderHeight);
        }
    }
}
