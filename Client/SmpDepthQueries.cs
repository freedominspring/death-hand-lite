using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace DeadSignalNative
{
    // Sparse exact pixel-depth queries for CPU overlays on GPU terrain. Screen tiles
    // index projected faces; no whole-frame depth readback or terrain rasterization.
    internal sealed class SmpDepthQueries
    {
        private const int TileSize=32, MaxReferences=262144;
        private List<int>[] buckets;
        private readonly List<int> wideFaces=new List<int>();
        private int columns,width,height,stamp;
        private int[] pixelStamps;
        private float[] depths;
        private SmpCamera camera;
        private List<SmpVoxelFaceProjection> faces;
        private bool allFaces;
        private int[] faceStamps;
        private RectangleF[] faceBounds;
        private InversePlane[] facePlanes;
        private struct InversePlane
        {
            internal double X,Y,C;
            internal double At(PointF p) {return X*p.X+Y*p.Y+C;}
        }
        private int clipStamp, clipWork;
        internal int ClipBudgetExceeded { get; private set; }
        internal const int MaxClipWork = 262144, MaxObjectClipWork = 32768;

        internal void Begin(List<SmpVoxelFaceProjection> source,SmpCamera view,float[] cache)
        {
            camera=view;faces=source;depths=cache;
            clipWork=0;ClipBudgetExceeded=0;
            if(faceStamps==null || faceStamps.Length<source.Count) {
                faceStamps=new int[source.Count];faceBounds=new RectangleF[source.Count];facePlanes=new InversePlane[source.Count];
            }
            int w=(int)view.Width,h=(int)view.Height,cols=(w+TileSize-1)/TileSize,rows=(h+TileSize-1)/TileSize;
            if(w!=width || h!=height) {
                width=w;height=h;columns=cols;
                buckets=new List<int>[cols*rows];
                pixelStamps=new int[w*h];stamp=0;
            }
            if(stamp==int.MaxValue) {Array.Clear(pixelStamps,0,pixelStamps.Length);stamp=0;}
            stamp++;
            foreach(var bucket in buckets) if(bucket!=null) bucket.Clear();
            wideFaces.Clear();allFaces=false;
            int references=0;
            for(int f=0;f<faces.Count;f++)
            {
                PointF[] p=faces[f].Points;
                float left=p[0].X,right=left,top=p[0].Y,bottom=top;
                for(int i=1;i<p.Length;i++) {left=Math.Min(left,p[i].X);right=Math.Max(right,p[i].X);top=Math.Min(top,p[i].Y);bottom=Math.Max(bottom,p[i].Y);}
                faceBounds[f]=RectangleF.FromLTRB(left,top,right,bottom);
                facePlanes[f]=Plane(faces[f],0);
                if(allFaces)continue;
                int x0=Math.Max(0,(int)Math.Floor(left/TileSize)),x1=Math.Min(cols-1,(int)Math.Floor(right/TileSize));
                int y0=Math.Max(0,(int)Math.Floor(top/TileSize)),y1=Math.Min(rows-1,(int)Math.Floor(bottom/TileSize));
                int count=(x1-x0+1)*(y1-y0+1);
                if(count>64) {wideFaces.Add(f);continue;}
                references+=Math.Max(0,count);
                if(references>MaxReferences) {allFaces=true;continue;}
                for(int y=y0;y<=y1;y++) for(int x=x0;x<=x1;x++) {
                    int index=y*cols+x;
                    if(buckets[index]==null) buckets[index]=new List<int>();
                    buckets[index].Add(f);
                }
            }
        }

        internal float At(int x,int y)
        {
            if(x<0 || y<0 || x>=width || y>=height) return float.MaxValue;
            int at=y*width+x;
            if(pixelStamps[at]==stamp) return depths[at];
            double nearest=double.MaxValue;
            SmpVector ray=camera.Ray(x+0.5,y+0.5);
            if(allFaces) {
                for(int i=0;i<faces.Count;i++) Test(faces[i],x+0.5,y+0.5,ray,ref nearest);
            } else {
                var candidates=buckets[(y/TileSize)*columns+x/TileSize];
                if(candidates!=null) for(int i=0;i<candidates.Count;i++) Test(faces[candidates[i]],x+0.5,y+0.5,ray,ref nearest);
                for(int i=0;i<wideFaces.Count;i++) Test(faces[wideFaces[i]],x+0.5,y+0.5,ray,ref nearest);
            }
            depths[at]=nearest==double.MaxValue ? float.MaxValue : (float)nearest;
            pixelStamps[at]=stamp;
            return depths[at];
        }

        private void Test(SmpVoxelFaceProjection face,double x,double y,SmpVector ray,ref double nearest)
        {
            double denom=face.Axis==0?ray.X:face.Axis==1?ray.Y:ray.Z;
            if(Math.Abs(denom)<0.000001) return;
            double eye=face.Axis==0?camera.X:face.Axis==1?camera.Y:camera.Z;
            double d=(face.Plane-eye)/denom;
            if(d<0.179 || d>=nearest) return;
            double sign=0;
            PointF[] p=face.Points;
            for(int i=0;i<p.Length;i++) {
                PointF a=p[i],b=p[(i+1)%p.Length];
                double cross=(b.X-a.X)*(y-a.Y)-(b.Y-a.Y)*(x-a.X);
                if(Math.Abs(cross)<0.000001) continue;
                if(sign*cross<0) return;
                sign=cross;
            }
            nearest=d;
        }

        // Inverse camera depth is affine in screen space for a plane. Clip each
        // occluder at the exact depth crossing, then let GDI clip the original
        // alpha-bearing artwork. No readback, per-object bitmap or pixel walk.
        internal Region VisibleRegion(RectangleF bounds,double depth,SmpVoxelFaceProjection surface=null)
        {
            bounds=RectangleF.Intersect(bounds,new RectangleF(0,0,width,height));
            var result=new Region(bounds);
            if(bounds.Width<=0 || bounds.Height<=0 || depth<SmpCamera.Near) {result.MakeEmpty();return result;}
            if(clipStamp==int.MaxValue) {Array.Clear(faceStamps,0,faceStamps.Length);clipStamp=0;}
            clipStamp++;
            int work=0;
            InversePlane targetPlane=surface==null?new InversePlane{C=1.0/depth}:Plane(surface,.008);
            using(var covered=new GraphicsPath(FillMode.Winding)) {
                bool complete=true;
                if(allFaces) {
                    for(int i=0;i<faces.Count && complete;i++)
                        complete=AppendOccluder(i,bounds,depth,surface,targetPlane,covered,ref work);
                } else {
                    int x0=(int)bounds.Left/TileSize,x1=Math.Min(columns-1,(int)bounds.Right/TileSize);
                    int y0=(int)bounds.Top/TileSize,y1=Math.Min((height-1)/TileSize,(int)bounds.Bottom/TileSize);
                    for(int y=y0;y<=y1 && complete;y++) for(int x=x0;x<=x1 && complete;x++) {
                        var bucket=buckets[y*columns+x];
                        if(bucket!=null) for(int j=0;j<bucket.Count && complete;j++)
                            complete=AppendOccluder(bucket[j],bounds,depth,surface,targetPlane,covered,ref work);
                    }
                    for(int j=0;j<wideFaces.Count && complete;j++)
                        complete=AppendOccluder(wideFaces[j],bounds,depth,surface,targetPlane,covered,ref work);
                }
                if(!complete) {result.MakeEmpty();ClipBudgetExceeded++;}
                else if(covered.PointCount>0) result.Exclude(covered);
            }
            if(surface!=null) using(var facePath=new GraphicsPath()) {
                facePath.AddPolygon(surface.Points);
                result.Intersect(facePath);
            }
            return result;
        }

        private bool AppendOccluder(int index,RectangleF bounds,double depth,SmpVoxelFaceProjection surface,
            InversePlane targetPlane,GraphicsPath covered,ref int work)
        {
            if(++work>MaxObjectClipWork || ++clipWork>MaxClipWork) return false;
            if(faceStamps[index]==clipStamp) return true;
            faceStamps[index]=clipStamp;
            var face=faces[index];
            if(ReferenceEquals(face,surface)) return true;
            // A face wholly behind the object's furthest point cannot cover it.
            if(face.MinDepth>=(surface==null?depth:surface.MaxDepth))return true;
            RectangleF box=faceBounds[index];
            if(box.Right<bounds.Left || box.Left>bounds.Right || box.Bottom<bounds.Top || box.Top>bounds.Bottom) return true;
            PointF[] p=face.Points;
            var clipped=new List<PointF>(p.Length+1);
            PointF a=p[p.Length-1];
            InversePlane terrain=facePlanes[index];
            double da=terrain.At(a)-targetPlane.At(a)-.0000001;
            foreach(PointF b in p) {
                double db=terrain.At(b)-targetPlane.At(b)-.0000001;
                if((da>0)!=(db>0)) {
                    double t=da/(da-db);
                    clipped.Add(new PointF((float)(a.X+(b.X-a.X)*t),(float)(a.Y+(b.Y-a.Y)*t)));
                }
                if(db>0) clipped.Add(b);
                a=b;da=db;
            }
            if(clipped.Count>=3) {
                double area=0;
                for(int i=0;i<clipped.Count;i++) {
                    var a0=clipped[i];var b0=clipped[(i+1)%clipped.Count];
                    area+=a0.X*b0.Y-b0.X*a0.Y;
                }
                if(area<0) clipped.Reverse();
                if(Math.Abs(area)>0.0001) covered.AddPolygon(clipped.ToArray());
            }
            return true;
        }

        private InversePlane Plane(SmpVoxelFaceProjection face,double offset)
        {
            double eye=face.Axis==0?camera.X:face.Axis==1?camera.Y:camera.Z;
            double delta=face.Plane-eye;
            delta-=Math.Sign(delta)*offset;
            if(Math.Abs(delta)<0.000001) return new InversePlane();
            double forward=face.Axis==0?camera.Forward.X:face.Axis==1?camera.Forward.Y:camera.Forward.Z;
            double right=face.Axis==0?camera.Right.X:face.Axis==1?camera.Right.Y:camera.Right.Z;
            double up=face.Axis==0?camera.Up.X:face.Axis==1?camera.Up.Y:camera.Up.Z;
            return new InversePlane{X=right/(camera.Projection*delta),Y=-up/(camera.Projection*delta),
                C=(forward-right*camera.Width*.5/camera.Projection+up*camera.Height*.5/camera.Projection)/delta};
        }
    }
}
