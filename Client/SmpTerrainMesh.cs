using System;
using System.Collections.Generic;
using System.Drawing;

namespace DeadSignalNative
{
    internal sealed class SmpTerrainMesh
    {
        internal const int Radius = 8;
        internal sealed class Face
        {
            internal int X, Y, Z, Block, Axis, Sign;
            internal double[] Vertices;
        }
        private const int Side = Radius * 2 + 3;
        private const int Plane = Side * Side, Capacity = Side * Side * Side;
        private sealed class Cell
        {
            internal int X,Y,Z,Block,Mask;
            internal bool Valid;
            internal long Changed,Meshed;
            internal Face[] Surface;
        }
        internal readonly List<Face> Faces = new List<Face>(2048);
        private readonly Cell[] cells = new Cell[Capacity], active = new Cell[Capacity];
        private readonly int[] xs = new int[Side], ys = new int[Side], zs = new int[Side];
        private int cx,cy,cz;
        private bool hasCenter,dirty=true;
        private long revision;
        private readonly bool bypass=Environment.GetEnvironmentVariable("DEAD_SIGNAL_SMP_MESH_CACHE_DISABLE")=="1";
        internal int LastBlockReads,LastFaceRebuilds,AllocatedFaces;
        internal int CellCapacity {get {return Capacity;}}

        internal void Invalidate()
        {
            foreach(var cell in cells) if(cell!=null) cell.Valid=false;
            dirty=true;
        }

        internal void InvalidateBlock(int x,int y,int z)
        {
            Cell cell=cells[(Mod(y)*Side+Mod(z))*Side+Mod(x)];
            if(cell!=null && cell.X==x && cell.Y==y && cell.Z==z) {
                cell.Valid=false;dirty=true;
            }
        }

        internal void InvalidateChunk(int x,int y,int z,int size)
        {
            long ox=(long)x*size,oy=(long)y*size,oz=(long)z*size;
            foreach(var cell in cells)
                if(cell!=null && cell.X>=ox && cell.X<ox+size &&
                    cell.Y>=oy && cell.Y<oy+size && cell.Z>=oz && cell.Z<oz+size) {
                    cell.Valid=false;dirty=true;
                }
        }

        private static int Mod(int value) {int m=value%Side;return m<0?m+Side:m;}

        internal void Update(int x,int y,int z,Func<int,int,int,int> block)
        {
            LastBlockReads=0;LastFaceRebuilds=0;
            if(hasCenter && cx==x && cy==y && cz==z && !dirty) return;
            if(bypass) Invalidate();
            long current=++revision;
            int ox=x-Radius-1,oy=y-Radius-1,oz=z-Radius-1;
            for(int i=0;i<Side;i++) {xs[i]=Mod(ox+i);ys[i]=Mod(oy+i);zs[i]=Mod(oz+i);}

            // A fixed-size world-tagged ring retains overlap while new slabs enter.
            // Populate the halo before inspecting neighbors so seams see one snapshot.
            for(int iy=0;iy<Side;iy++)
            for(int iz=0;iz<Side;iz++)
            for(int ix=0;ix<Side;ix++)
            {
                int slot=(ys[iy]*Side+zs[iz])*Side+xs[ix];
                Cell cell=cells[slot];
                if(cell==null) cells[slot]=cell=new Cell();
                int wx=ox+ix,wy=oy+iy,wz=oz+iz;
                if(!cell.Valid || cell.X!=wx || cell.Y!=wy || cell.Z!=wz) {
                    int value=block(wx,wy,wz);
                    LastBlockReads++;
                    cell.X=wx;cell.Y=wy;cell.Z=wz;cell.Block=value;
                    cell.Changed=current;cell.Valid=true;
                }
                active[(iy*Side+iz)*Side+ix]=cell;
            }

            Faces.Clear();
            for(int iy=1;iy<Side-1;iy++)
            for(int iz=1;iz<Side-1;iz++)
            for(int ix=1;ix<Side-1;ix++)
            {
                int at=(iy*Side+iz)*Side+ix;
                Cell c=active[at];
                if(c.Meshed<c.Changed || c.Meshed<active[at+1].Changed || c.Meshed<active[at-1].Changed ||
                    c.Meshed<active[at+Side].Changed || c.Meshed<active[at-Side].Changed ||
                    c.Meshed<active[at+Plane].Changed || c.Meshed<active[at-Plane].Changed)
                {
                    c.Mask=0;
                    if(c.Block!=0) {
                        if(active[at+1].Block==0) Surface(c,0,0,1);
                        if(active[at-1].Block==0) Surface(c,1,0,-1);
                        if(active[at+Side].Block==0) Surface(c,2,2,1);
                        if(active[at-Side].Block==0) Surface(c,3,2,-1);
                        if(active[at+Plane].Block==0) Surface(c,4,1,1);
                        if(active[at-Plane].Block==0) Surface(c,5,1,-1);
                    }
                    c.Meshed=current;
                    LastFaceRebuilds++;
                }
                for(int side=0;side<6;side++)
                    if((c.Mask&(1<<side))!=0) Faces.Add(c.Surface[side]);
            }
            cx=x;cy=y;cz=z;hasCenter=true;dirty=false;
        }

        private void Surface(Cell cell,int side,int axis,int sign)
        {
            cell.Mask|=1<<side;
            if(cell.Surface==null) cell.Surface=new Face[6];
            Face face=cell.Surface[side];
            if(face==null) {
                cell.Surface[side]=face=new Face { Vertices=new double[12] };
                AllocatedFaces++;
            }
            face.X=cell.X;face.Y=cell.Y;face.Z=cell.Z;face.Block=cell.Block;
            face.Axis=axis;face.Sign=sign;
            double x=cell.X,y=cell.Y,z=cell.Z;
            double[] v=face.Vertices;
            if(axis==1) {
                double h=y+(sign>0?1:0);
                Set(v,x,h,z,x+1,h,z,x+1,h,z+1,x,h,z+1);
            } else if(axis==0) {
                double h=x+(sign>0?1:0);
                Set(v,h,y+1,z,h,y+1,z+1,h,y,z+1,h,y,z);
            } else {
                double h=z+(sign>0?1:0);
                Set(v,x,y+1,h,x+1,y+1,h,x+1,y,h,x,y,h);
            }
        }

        private static void Set(double[] v,double a,double b,double c,double d,double e,double f,
            double g,double h,double i,double j,double k,double l)
        {
            v[0]=a;v[1]=b;v[2]=c;v[3]=d;v[4]=e;v[5]=f;
            v[6]=g;v[7]=h;v[8]=i;v[9]=j;v[10]=k;v[11]=l;
        }

        internal static PointF[] Project(double[] v, double x, double eyeY, double z, double yaw, double projection, float center, int horizon, out double depth)
        {
            const double near = 0.18;
            double cos = Math.Cos(yaw), sin = Math.Sin(yaw);
            var camera = new List<double[]>(6);
            for (int i = 0; i < 12; i += 3)
            {
                double dx = v[i]-x, dz = v[i+2]-z;
                camera.Add(new double[] { -dx*sin+dz*cos, v[i+1]-eyeY, dx*cos+dz*sin });
            }
            var clipped = new List<double[]>(6);
            for (int i = 0; i < camera.Count; i++)
            {
                double[] a = camera[i], b = camera[(i+1)%camera.Count];
                if (a[2] >= near) clipped.Add(a);
                if ((a[2] >= near) != (b[2] >= near)) {
                    double t = (near-a[2])/(b[2]-a[2]);
                    clipped.Add(new double[] { a[0]+(b[0]-a[0])*t, a[1]+(b[1]-a[1])*t, near });
                }
            }
            depth = 0;
            if (clipped.Count < 3) return null;
            PointF[] points = new PointF[clipped.Count];
            for (int i = 0; i < points.Length; i++) {
                double[] a = clipped[i]; depth += a[2];
                points[i] = new PointF((float)(center+a[0]*projection/a[2]), (float)(horizon-a[1]*projection/a[2]));
            }
            depth /= points.Length;
            return points;
        }
        internal static void SelfTest()
        {
            var mesh = new SmpTerrainMesh();
            int calls = 0;
            Func<int,int,int,int> tunnel = delegate(int x,int y,int z) { calls++; return y<=0 || y>=4 || x==4 ? 3 : 0; };
            mesh.Update(0,2,0,tunnel);
            bool floor=false, ceiling=false, wall=false;
            foreach (Face face in mesh.Faces) {
                if (face.Axis==1 && face.Sign==1 && face.Y==0) floor=true;
                if (face.Axis==1 && face.Sign==-1 && face.Y==4) ceiling=true;
                if (face.Axis==0 && face.X==4) wall=true;
            }
            if (!floor || !ceiling || !wall) throw new Exception("SMP tunnel mesh missing floor/ceiling/wall");
            int before=calls; mesh.Update(0,2,0,tunnel);
            if (calls!=before) throw new Exception("SMP mesh rebuilt without changes");
            mesh.Invalidate(); mesh.Update(0,2,0,tunnel);
            if (calls==before) throw new Exception("SMP mesh ignored block edit");
            double depth;
            PointF[] projected=Project(new double[]{ -1,0,-1, 1,0,-1, 1,0,1, -1,0,1 },0,2,0,0,300,480,270,out depth);
            if (projected==null || projected.Length<3) throw new Exception("SMP near-plane floor vanished");
            foreach(PointF p in projected) if(float.IsNaN(p.X)||float.IsNaN(p.Y)||float.IsInfinity(p.X)||float.IsInfinity(p.Y)) throw new Exception("Invalid SMP projection");
            Console.WriteLine("SMP terrain: exposed floor/ceiling/wall mesh, cache invalidation and near-plane clipping PASS");
            SmpTerrainMeshTests.Run();
        }
    }
}
