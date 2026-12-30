using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
namespace DeadSignalNative
{
    internal static class SmpActorPresentation
    {
        internal const int MaxVisibilityCells = 512;
        internal const double MaxScreenHeightRatio = 2;
        [ThreadStatic] private static SmpFrustumProjector actorProjector;
        [ThreadStatic] private static PointF[] actorPoints;
        internal static float Size(double projection, double distance, double height)
        { return (float)(height * projection / Math.Max(0.18, distance)); }
        internal static RectangleF Bounds(float screenX,float feetY,float height)
        {
            float halfWidth=Math.Max(140f,height*1.1f);
            return RectangleF.FromLTRB(screenX-halfWidth,feetY-Math.Max(310f,height*1.1f+50f),
                screenX+halfWidth,feetY+Math.Max(50f,height*.3f));
        }
        // Bounds is the full square sprite envelope: use its Height, Bottom and
        // center X, not Size(depth). Depth/min/max describe the clipped upright
        // world proxy. Artwork remains screen-aligned, not pitch-foreshortened.
        internal static bool TryProject(SmpCamera camera,double x,double feet,double z,double worldHeight,
            out RectangleF bounds,out double depth,out double minDepth,out double maxDepth)
        {
            bounds=RectangleF.Empty;depth=minDepth=maxDepth=0;
            if(!Finite(x)||!Finite(feet)||!Finite(z)||!Finite(worldHeight)||worldHeight<=0 || worldHeight>64 ||
                !Finite(camera.Projection)||camera.Projection<=0 || camera.Width<=0 || camera.Height<=0) return false;
            SmpVector bottom=camera.Transform(x,feet,z),top=camera.Transform(x,feet+worldHeight,z);
            if(!Finite(bottom.X)||!Finite(bottom.Y)||!Finite(bottom.Z)||
                !Finite(top.X)||!Finite(top.Y)||!Finite(top.Z)||Math.Max(bottom.Z,top.Z)<SmpCamera.Near) return false;
            if(actorProjector==null) actorProjector=new SmpFrustumProjector();
            double half=worldHeight*.5,rx=camera.Right.X*half,rz=camera.Right.Z*half;
            double average,near,far;
            if(actorProjector.Project(camera,new SmpVector(x-rx,feet,z-rz),new SmpVector(x+rx,feet,z+rz),
                new SmpVector(x+rx,feet+worldHeight,z+rz),new SmpVector(x-rx,feet+worldHeight,z-rz),
                ref actorPoints,out average,out near,out far)==0) return false;
            double area=0;
            for(int i=0;i<actorPoints.Length;i++) {
                PointF a=actorPoints[i],b=actorPoints[(i+1)%actorPoints.Length];
                area+=(double)a.X*b.Y-(double)b.X*a.Y;
            }
            if(!Finite(area)||Math.Abs(area)<.001 || !Finite(near)||!Finite(far)) return false;
            bool headFirst=top.Z>bottom.Z;
            SmpVector anchor=headFirst ? top : bottom;
            double fullSize=worldHeight*camera.Projection/anchor.Z;
            double size=Math.Min(camera.Height*MaxScreenHeightRatio,fullSize);
            double screenX=camera.Width*.5+anchor.X*camera.Projection/anchor.Z;
            double anchorY=camera.Height*.5-anchor.Y*camera.Projection/anchor.Z;
            // Cap around an on-screen pivot, preserving a visible head/foot anchor.
            double pivot=Math.Max(0,Math.Min(camera.Height,anchorY));
            double fraction=(pivot-anchorY)/fullSize+(headFirst ? 0 : 1);
            var sprite=new RectangleF((float)(screenX-size*.5),(float)(pivot-fraction*size),(float)size,(float)size);
            if(bottom.Z>=SmpCamera.Near) {
                // Ground ordinary views at the real foot projection. Blend only
                // in oversized near-plane views, keeping the visible head stable.
                double footSize=worldHeight*camera.Projection/bottom.Z;
                double weight=Math.Max(0,Math.Min(1,2-footSize/camera.Height));
                double footY=camera.Height*.5-bottom.Y*camera.Projection/bottom.Z;
                double footX=camera.Width*.5+bottom.X*camera.Projection/bottom.Z;
                sprite.Offset((float)((footX-screenX)*weight),(float)((footY-sprite.Bottom)*weight));
            }
            if(!Finite(sprite.Left)||!Finite(sprite.Top)||!Finite(sprite.Right)||!Finite(sprite.Bottom) ||
                sprite.Width<=0 || !sprite.IntersectsWith(new RectangleF(0,0,(float)camera.Width,(float)camera.Height))) return false;
            bounds=sprite;minDepth=Math.Max(SmpCamera.Near,near);maxDepth=Math.Max(minDepth,far);depth=maxDepth;
            return true;
        }
        private static bool Finite(double value) {return !double.IsNaN(value) && !double.IsInfinity(value);}
        internal static int ActionFrame(int variant, bool attack)
        { variant = Math.Max(0, Math.Min(7, variant)); return (variant / 4) * 8 + (attack ? 4 : 0) + variant % 4; }
        internal static bool Visible(Func<int,int,int,int> block, double x, double y, double z, double tx, double feet, double tz)
        {
            for(int sample=0;sample<3;sample++)
            {
                double h=sample==0 ? 0.3 : sample==1 ? 0.95 : 1.65;
                if(ClearRay(block,x,y,z,tx,feet+h,tz)) return true;
            }
            return false;
        }
        private static bool ClearRay(Func<int,int,int,int> block,double x,double y,double z,double tx,double ty,double tz)
        {
            double dx=tx-x,dy=ty-y,dz=tz-z;
            if(double.IsNaN(dx)||double.IsNaN(dy)||double.IsNaN(dz)||
                double.IsInfinity(dx)||double.IsInfinity(dy)||double.IsInfinity(dz)) return false;
            int cx=(int)Math.Floor(x),cy=(int)Math.Floor(y),cz=(int)Math.Floor(z);
            int sx=Math.Sign(dx),sy=Math.Sign(dy),sz=Math.Sign(dz);
            double stepX=sx==0 ? double.PositiveInfinity : 1/Math.Abs(dx);
            double stepY=sy==0 ? double.PositiveInfinity : 1/Math.Abs(dy);
            double stepZ=sz==0 ? double.PositiveInfinity : 1/Math.Abs(dz);
            double nextX=sx==0 ? double.PositiveInfinity : ((sx>0 ? cx+1.0 : cx)-x)/dx;
            double nextY=sy==0 ? double.PositiveInfinity : ((sy>0 ? cy+1.0 : cy)-y)/dy;
            double nextZ=sz==0 ? double.PositiveInfinity : ((sz>0 ? cz+1.0 : cz)-z)/dz;
            double entered=0;
            // Visit every crossed cell: fixed-distance samples miss thin corner crossings.
            for(int visited=0;visited<MaxVisibilityCells;visited++)
            {
                double next=Math.Min(1,Math.Min(nextX,Math.Min(nextY,nextZ)));
                if(next>entered && block(cx,cy,cz)!=0) return false;
                if(next>=1) return true;
                if(nextX<=next) {cx+=sx;nextX+=stepX;}
                if(nextY<=next) {cy+=sy;nextY+=stepY;}
                if(nextZ<=next) {cz+=sz;nextZ+=stepZ;}
                entered=next;
            }
            return false;
        }
        internal static void SelfTest()
        {
            SmpRenderingAuditTests.Run();
            if(Math.Abs(Size(500,5,2)/Size(500,10,2)-2)>0.001)throw new Exception("SMP actor perspective scaling failed.");
            for(int v=0;v<8;v++)if(ActionFrame(v,true)-ActionFrame(v,false)!=4)throw new Exception("SMP actor animation frame layout failed.");
            Func<int,int,int,int> wall=delegate(int x,int y,int z){return x==3?3:0;};
            if(Visible(wall,0.5,2.35,0.5,6.5,1,0.5))throw new Exception("SMP actor visible through solid wall.");
            if(!Visible(delegate(int x,int y,int z){return 0;},0.5,2.35,0.5,6.5,1,0.5))throw new Exception("SMP unobstructed actor hidden.");
            Console.WriteLine("SMP actor scale, line-of-sight and animation layout PASS");
        }
    }

    internal sealed partial class GameForm
    {
        private SmpHudLayout SmpRenderHudLayout()
        {
            bool boss=false;
            if(explorationSmpEntities!=null) foreach(var entity in explorationSmpEntities)
                if(entity!=null && entity.IsBoss) {boss=true;break;}
            return new SmpHudLayout(RenderWidth,RenderHeight,boss,explorationSmpObjectives!=null && explorationSmpObjectives.TotalCount>0);
        }
        private readonly SmpDepthQueries smpWorldDepth=new SmpDepthQueries();
        private readonly List<SmpVoxelFaceProjection> smpDecorationFaces=new List<SmpVoxelFaceProjection>();
        private readonly List<SmpDecorationDraw> smpDecorationDraws=new List<SmpDecorationDraw>();
        private readonly HashSet<Tuple<string,int,int,int>> smpDecorationIdentities=new HashSet<Tuple<string,int,int,int>>();
        private sealed class SmpDecorationDraw
        {
            internal Region Clip;
            internal double Depth;
            internal Action Draw;
        }

        private bool QueueSmpDecoration(Graphics g,string category,SmpVoxelFaceProjection face,RectangleF bounds,bool utility,Action draw)
        {
            var key=Tuple.Create(category,face.WorldX,face.WorldY,face.WorldZ);
            if(smpDecorationIdentities.Contains(key)) return false;
            double depth=utility ? smpSceneCamera.Transform(face.WorldX+.5,face.WorldY+1,face.WorldZ+.5).Z : face.Depth;
            Region clip=smpWorldDepth.VisibleRegion(bounds,depth,utility?null:face);
            if(clip.IsEmpty(g)) {clip.Dispose();return false;}
            smpDecorationIdentities.Add(key);
            smpDecorationDraws.Add(new SmpDecorationDraw{Clip=clip,Depth=depth,Draw=draw});
            return true;
        }

        private void DrawSmpSelectedDecorations(Graphics g)
        {
            smpDecorationDraws.Sort((a,b)=>b.Depth.CompareTo(a.Depth));
            try {
                foreach(var detail in smpDecorationDraws) {
                    GraphicsState state=g.Save();
                    try {g.SetClip(detail.Clip,CombineMode.Intersect);detail.Draw();}
                    finally {g.Restore(state);}
                }
            } finally {
                ClearSmpSelectedDecorations();
            }
        }
        private void ClearSmpSelectedDecorations()
        {
            foreach(var detail in smpDecorationDraws) detail.Clip.Dispose();
            smpDecorationDraws.Clear();smpDecorationIdentities.Clear();
        }

        private int CompareSmpDecorationPriority(SmpVoxelFaceProjection a,SmpVoxelFaceProjection b)
        {
            return CompareSmpDecorationPriority(a,b,smpSceneCamera,explorationSmpHasTarget,explorationSmpTargetWorldX,explorationSmpTargetWorldY,explorationSmpTargetWorldZ);
        }
        internal static int CompareSmpDecorationPriority(SmpVoxelFaceProjection a,SmpVoxelFaceProjection b,SmpCamera camera,bool target,int tx,int ty,int tz)
        {
            bool ta=target && a.WorldX==tx && a.WorldY==ty && a.WorldZ==tz;
            bool tb=target && b.WorldX==tx && b.WorldY==ty && b.WorldZ==tz;
            if(ta!=tb) return ta?-1:1;
            double ax=a.WorldX+.5-camera.X,ay=a.WorldY+.5-camera.Y,az=a.WorldZ+.5-camera.Z;
            double bx=b.WorldX+.5-camera.X,by=b.WorldY+.5-camera.Y,bz=b.WorldZ+.5-camera.Z;
            int order=(ax*ax+ay*ay+az*az).CompareTo(bx*bx+by*by+bz*bz);
            if(order==0) order=a.WorldX.CompareTo(b.WorldX);
            if(order==0) order=a.WorldY.CompareTo(b.WorldY);
            if(order==0) order=a.WorldZ.CompareTo(b.WorldZ);
            if(order==0) order=a.Axis.CompareTo(b.Axis);
            return order;
        }
    }

    internal sealed class SmpHudLayout
    {
        internal readonly Rectangle Header,Progression,Presence,Objectives,Camp,Boss,Message,Loading;
        internal readonly RectangleF Weather;
        internal SmpHudLayout(int width,int height,bool boss,bool objectives)
        {
            int offset=boss?70:0;
            int rightWidth=Math.Min(360,Math.Max(270,width/4));
            int leftWidth=Math.Min(336,Math.Max(160,width-rightWidth-42));
            Header=new Rectangle(14,14+offset,leftWidth,42);
            Progression=new Rectangle(14,64+offset,leftWidth,34);
            Presence=new Rectangle(14,106+offset,leftWidth,34);
            int objectiveHeight=objectives?(height<660?34:126):0;
            Objectives=new Rectangle(width-rightWidth-20,190,rightWidth,objectiveHeight);
            int campWidth=Math.Min(330,Math.Max(270,width/5));
            Camp=new Rectangle(width-campWidth-20,190+(objectives?objectiveHeight+8:0),campWidth,height<660?34:88);
            Boss=new Rectangle(14,14,Math.Max(160,Math.Min(580,width-212)),62);
            Message=new Rectangle(14,148+offset,Math.Max(160,Math.Min(440,width-rightWidth-54)),24);
            Loading=new Rectangle(14,178+offset,leftWidth,18);
            float weatherWidth=Math.Min(286f,Math.Max(220f,width*.28f));
            Weather=width<860?RectangleF.Empty:new RectangleF(width-200f-weatherWidth,14+offset,weatherWidth,72);
        }
    }
}
