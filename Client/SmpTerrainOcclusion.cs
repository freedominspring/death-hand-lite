using System;
using System.Collections.Generic;
using System.Drawing;

namespace DeadSignalNative
{
    internal static class SmpTerrainOcclusion
    {
        // A tile is covered only when all four corners are inside an opaque face.
        // Max occluder depth must precede min candidate depth: no center-depth guess.
        internal static void Cull(List<SmpVoxelFaceProjection> faces, int width, int height)
        {
            const int tile = 16;
            int cols = (width + tile - 1) / tile, rows = (height + tile - 1) / tile;
            double[] depths = new double[cols * rows];
            for (int i = 0; i < depths.Length; i++) depths[i] = double.MaxValue;
            faces.Sort(delegate(SmpVoxelFaceProjection a, SmpVoxelFaceProjection b) { return a.MinDepth.CompareTo(b.MinDepth); });
            int keep = 0;
            for (int i = 0; i < faces.Count; i++)
            {
                SmpVoxelFaceProjection face = faces[i];
                PointF[] p = face.Points;
                float minX=p[0].X,maxX=p[0].X,minY=p[0].Y,maxY=p[0].Y;
                foreach (PointF v in p) { minX=Math.Min(minX,v.X);maxX=Math.Max(maxX,v.X);minY=Math.Min(minY,v.Y);maxY=Math.Max(maxY,v.Y); }
                int x0=Math.Max(0,(int)Math.Floor(minX/tile)),x1=Math.Min(cols-1,(int)Math.Floor(maxX/tile));
                int y0=Math.Max(0,(int)Math.Floor(minY/tile)),y1=Math.Min(rows-1,(int)Math.Floor(maxY/tile));
                bool visible=false;
                for(int y=y0;y<=y1&&!visible;y++) for(int x=x0;x<=x1;x++)
                    if(depths[y*cols+x]>=face.MinDepth-0.001) { visible=true;break; }
                if(!visible) continue;
                faces[keep++]=face;
                for(int y=y0;y<=y1;y++) for(int x=x0;x<=x1;x++)
                {
                    float left=x*tile,top=y*tile,right=Math.Min(width,(x+1)*tile),bottom=Math.Min(height,(y+1)*tile);
                    if(Inside(p,left,top)&&Inside(p,right,top)&&Inside(p,left,bottom)&&Inside(p,right,bottom))
                        depths[y*cols+x]=Math.Min(depths[y*cols+x],face.MaxDepth);
                }
            }
            if(keep<faces.Count) faces.RemoveRange(keep,faces.Count-keep);
        }
        private static bool Inside(PointF[] p,float x,float y)
        {
            double sign=0;
            for(int i=0;i<p.Length;i++) {
                PointF a=p[i],b=p[(i+1)%p.Length];
                double cross=(b.X-a.X)*(y-a.Y)-(b.Y-a.Y)*(x-a.X);
                if(Math.Abs(cross)<0.001) continue;
                if(sign!=0 && sign*cross<0) return false;
                sign=cross;
            }
            return true;
        }
        internal static void SelfTest()
        {
            PointF[] p={new PointF(0,0),new PointF(64,0),new PointF(64,64),new PointF(0,64)};
            var near=new SmpVoxelFaceProjection(p,2,Color.White,0,true,1,0,0,0,0){MinDepth=1,MaxDepth=3};
            var far=new SmpVoxelFaceProjection(p,8,Color.White,0,true,1,0,0,0,0){MinDepth=7,MaxDepth=9};
            var crossing=new SmpVoxelFaceProjection(p,4,Color.White,0,true,1,0,0,0,0){MinDepth=2,MaxDepth=6};
            var faces=new List<SmpVoxelFaceProjection>{far,crossing,near};
            Cull(faces,64,64);
            if(faces.Contains(far)||!faces.Contains(near)||!faces.Contains(crossing)) throw new Exception("Unsafe SMP terrain occlusion");
            Console.WriteLine("SMP conservative tile occlusion PASS");
        }
    }
}
