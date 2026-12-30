using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;

namespace DeadSignalNative
{
    // Opaque, world-anchored block materials. One reusable upload, no per-face bitmaps.
    internal sealed class SmpVoxelRaster : IDisposable
    {
        private Bitmap image;
        private SmpGpuTerrain gpu;
        private readonly SmpDepthQueries sparseDepth=new SmpDepthQueries();
        internal bool VerifyGpuDepth;
        private bool useSparseDepth;
        internal bool GpuEnabled, LastDrawUsedGpu;
        private string gpuInitError="";
        internal string GpuError { get { return gpu==null ? gpuInitError : gpu.Error; } }
        internal string GpuDevice { get { return gpu==null ? "" : gpu.Device; } }
        internal int GpuFrames { get { return gpu==null ? 0 : gpu.Frames; } }
        internal string GpuTiming {get {return gpu==null ? "" : "submit="+gpu.DrawMilliseconds.ToString("F2")+" readback="+gpu.ReadbackMilliseconds.ToString("F2")+" ms";}}
        private readonly bool gpuDisabled=string.Equals(Environment.GetEnvironmentVariable("DEAD_SIGNAL_SMP_GPU_DISABLE"),"1",StringComparison.Ordinal);
        private int[] pixels;
        private float[] depths;
        private int[][] tiles;
        private readonly Dictionary<int, Bitmap> heldTiles = new Dictionary<int, Bitmap>();
        private readonly double[] intersections = new double[16];
        private readonly double[] debrisDepth = new double[192];
        private readonly int[] debrisOrder = new int[192];
        private int width, height;
        internal bool Enabled = true;
        internal bool Available { get { return tiles != null && Enabled; } }

        internal SmpVoxelRaster()
        {
            string path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "assets", "exploration_smp", "smp_terrain_atlas_0_373.png");
            if (!File.Exists(path)) return;
            using (Bitmap atlas = new Bitmap(path))
            {
                tiles = new int[16 * 9][];
                for (int tile = 0; tile < 16; tile++)
                using (Bitmap small = new Bitmap(64, 64, PixelFormat.Format32bppArgb))
                {
                    int w = atlas.Width / 4, h = atlas.Height / 4;
                    using (Graphics g = Graphics.FromImage(small))
                    {
                        g.InterpolationMode = InterpolationMode.HighQualityBilinear;
                        g.DrawImage(atlas, new Rectangle(0, 0, 64, 64), new Rectangle(tile % 4 * w + 2, tile / 4 * h + 2, w - 4, h - 4), GraphicsUnit.Pixel);
                    }
                    int[] source = new int[4096];
                    BitmapData bits = small.LockBits(new Rectangle(0, 0, 64, 64), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
                    try { Marshal.Copy(bits.Scan0, source, 0, source.Length); }
                    finally { small.UnlockBits(bits); }
                    for (int level = 0; level < 9; level++)
                    {
                        int[] data = new int[4096];
                        double light = 0.20 + level * 0.10;
                        for (int y = 0; y < 64; y++) for (int x = 0; x < 64; x++)
                        {
                            int c = source[y * 64 + x];
                            data[y * 64 + x] = unchecked((int)0xff000000) | ((int)(((c >> 16) & 255) * light) << 16) | ((int)(((c >> 8) & 255) * light) << 8) | (int)((c & 255) * light);
                        }
                        tiles[tile * 9 + level] = data;
                    }
                }
            }
        }

        internal static int Tile(int block, bool top)
        {
            switch (block)
            {
                case 1: return top ? 0 : 1;
                case 2: return 2;
                case 3: return 3;
                case 4: return 4;
                case 5: return 5;
                case 6: return 6;
                case 7: return 7;
                case 8: return 8;
                case 9: return 9;
                case 10: return top ? 11 : 10;
                case 11: return 12;
                case 12: return 13;
                case 13: return 14;
                case 14: return 15;
                default: return 14;
            }
        }

        internal void Draw(Graphics g, List<SmpVoxelFaceProjection> faces, int w, int h, double eyeX, double eyeY, double eyeZ,
            double yaw, double projection, int horizon, double daylight, int targetX, int targetY, int targetZ, bool target, double mining, SmpBlockParticle[] debris = null, double pitch = 0, SmpDirectFrame direct = null)
        {
            LastDrawUsedGpu=false;
            if (!Available) return;
            if (image == null || w != width || h != height)
            {
                if (image != null) image.Dispose();
                width = w; height = h;
                image = new Bitmap(w, h, PixelFormat.Format32bppPArgb);
                pixels = new int[w * h]; depths = new float[w * h];
            }
            SmpCamera camera=new SmpCamera(eyeX,eyeY,eyeZ,yaw,pitch,projection,w,h);
            LastDrawUsedGpu=false;
            if(direct!=null) {
                direct.Camera=camera;direct.Faces=faces;direct.Tiles=tiles;direct.Daylight=daylight;
                direct.TargetX=targetX;direct.TargetY=targetY;direct.TargetZ=targetZ;direct.Target=target;direct.Mining=mining;
                direct.Serial++;direct.Ready=true;
                // Clear only when fragments need a pixel layer; empty direct terrain has no CPU bitmap.
            }
            if(direct==null && GpuEnabled && !gpuDisabled && gpuInitError.Length==0)
            {
                try {
                    if(gpu==null) gpu=new SmpGpuTerrain();
                    LastDrawUsedGpu=gpu.TryDraw(faces,camera,tiles,daylight,targetX,targetY,targetZ,target,mining,pixels,depths,VerifyGpuDepth);
                }
                catch(Exception ex) {
                    gpuInitError=ex.Message;
                    DeadSignalRendererSettings.ReportFallbackDiagnostic("smp_terrain_init",gpuInitError,null);
                }
            }
            useSparseDepth=direct!=null || (LastDrawUsedGpu && !VerifyGpuDepth);
            if(useSparseDepth) sparseDepth.Begin(faces,camera,depths);
            if(direct==null && !LastDrawUsedGpu) DrawCpu(faces,camera,daylight,targetX,targetY,targetZ,target,mining);
            if(direct!=null) {
                bool live=false;
                if(debris!=null) for(int i=0;i<debris.Length;i++) if(debris[i].Life>0) {live=true;break;}
                if(!live) return;
                Array.Clear(pixels,0,pixels.Length);
            }
            if (debris != null) DrawDebris(debris, camera, daylight);
            BitmapData bits = image.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.WriteOnly, PixelFormat.Format32bppPArgb);
            try { Marshal.Copy(pixels, 0, bits.Scan0, pixels.Length); }
            finally { image.UnlockBits(bits); }
            g.DrawImageUnscaled(image, 0, 0);
        }

        private void DrawCpu(List<SmpVoxelFaceProjection> faces,SmpCamera camera,double daylight,
            int targetX,int targetY,int targetZ,bool target,double mining)
        {
            int w=width,h=height;
            double eyeX=camera.X,eyeY=camera.Y,eyeZ=camera.Z,projection=camera.Projection;
            Array.Clear(pixels, 0, pixels.Length);
            for (int i = 0; i < depths.Length; i++) depths[i] = float.MaxValue;
            double inv=1.0/projection, stepX=camera.Right.X*inv, stepZ=camera.Right.Z*inv;
            // Nearest first avoids shading hidden pixels while keeping near-plane clipping.
            for (int f = faces.Count - 1; f >= 0; f--)
            {
                SmpVoxelFaceProjection face = faces[f];
                PointF[] p = face.Points;
                double lo = h, hi = 0;
                for (int i = 0; i < p.Length; i++) { lo = Math.Min(lo, p[i].Y); hi = Math.Max(hi, p[i].Y); }
                int first = Math.Max(0, (int)Math.Ceiling(lo - 0.5)), last = Math.Min(h - 1, (int)Math.Floor(hi - 0.5));
                int shade = Math.Max(0, Math.Min(8, (int)Math.Round((face.Light * daylight - 0.20) * 10)));
                int[] tile = tiles[Tile(face.BlockId, face.Top) * 9 + shade];
                bool selected = target && face.WorldX == targetX && face.WorldY == targetY && face.WorldZ == targetZ;
                for (int y = first; y <= last; y++)
                {
                    double sy = y + 0.5;
                    int count = 0;
                    for (int i = 0; i < p.Length; i++)
                    {
                        PointF a = p[i], b = p[(i + 1) % p.Length];
                        if ((a.Y <= sy && b.Y > sy) || (b.Y <= sy && a.Y > sy))
                            intersections[count++] = a.X + (sy - a.Y) * (b.X - a.X) / (b.Y - a.Y);
                    }
                    if (count < 2) continue;
                    double left = intersections[0], right = left;
                    for (int i = 1; i < count; i++) { left = Math.Min(left, intersections[i]); right = Math.Max(right, intersections[i]); }
                    int start = Math.Max(0, (int)Math.Ceiling(left - 0.5)), end = Math.Min(w - 1, (int)Math.Floor(right - 0.5));
                    SmpVector rowRay=camera.Ray(start+0.5,sy);
                    double rayX=rowRay.X,rayY=rowRay.Y,rayZ=rowRay.Z;
                    for (int x = start; x <= end; x++, rayX+=stepX, rayZ+=stepZ)
                    {
                        double denominator = face.Axis == 0 ? rayX : face.Axis == 1 ? rayY : rayZ;
                        if (Math.Abs(denominator) < 0.000001) continue;
                        double eye = face.Axis == 0 ? eyeX : face.Axis == 1 ? eyeY : eyeZ;
                        double t = (face.Plane - eye) / denominator;
                        int at = y * w + x;
                        if (t < 0.179 || t >= depths[at]) continue;
                        double u = face.Axis == 0 ? eyeZ + rayZ * t : eyeX + rayX * t;
                        double v = face.Axis == 1 ? eyeZ + rayZ * t : -(eyeY + rayY * t);
                        u -= Math.Floor(u); v -= Math.Floor(v);
                        int color = tile[(int)(v * 64) * 64 + (int)(u * 64)];
                        if (selected)
                        {
                            if (u < 0.025 || u > 0.975 || v < 0.025 || v > 0.975) color = unchecked((int)0xfff6df9a);
                            else if (mining > 0 && (Math.Abs(u - v) < 0.012 || (mining > 0.35 && Math.Abs(u + v - 1) < 0.014) ||
                                (mining > 0.65 && Math.Abs(u - 0.5 - 0.12 * Math.Sin(v * 20)) < 0.015))) color = unchecked((int)0xff211d19);
                        }
                        pixels[at] = color;
                        depths[at] = (float)t;
                    }
                }
            }
        }

        private void DrawDebris(SmpBlockParticle[] debris, SmpCamera camera, double daylight)
        {
            int shade = Math.Max(0, Math.Min(8, (int)Math.Round((daylight * 0.9 - 0.2) * 10)));
            int count=0;
            for(int i=0; i<debris.Length && count<debrisOrder.Length; i++)
            {
                double depth=camera.Transform(debris[i].X,debris[i].Y,debris[i].Z).Z;
                if(debris[i].Life<=0 || depth<0.18 || depth>28) continue;
                debrisDepth[count]=-depth; debrisOrder[count++]=i;
            }
            Array.Sort(debrisDepth,debrisOrder,0,count);
            for(int i=0;i<count;i++)
            {
                SmpBlockParticle p=debris[debrisOrder[i]];
                double depth; PointF screen;
                if(!camera.Project(p.X,p.Y,p.Z,out screen,out depth)) continue;
                int sx=(int)Math.Round(screen.X), sy=(int)Math.Round(screen.Y);
                int size=Math.Max(1,Math.Min(20,(int)(camera.Projection*p.Size/depth*Math.Min(1,p.Life/0.16))));
                int left=sx-size/2, top=sy-size/2;
                int[] tile=tiles[Tile(p.Block,false)*9+shade];
                int u=(p.Patch%7)*8, v=(p.Patch/7)*8;
                for(int y=Math.Max(0,top);y<Math.Min(height,top+size);y++)
                for(int x=Math.Max(0,left);x<Math.Min(width,left+size);x++)
                {
                    int at=y*width+x;
                    if(depth>=DepthAt(x,y)) continue;
                    // Do not put decorative fragments into the terrain visibility buffer.
                    pixels[at]=tile[(v+(y-top)*8/size)*64+u+(x-left)*8/size];
                }
            }
        }

        internal bool Visible(PointF point, double depth)
        {
            int x = (int)point.X, y = (int)point.Y;
            return depths == null || x < 0 || y < 0 || x >= width || y >= height || depth <= DepthAt(x,y) + 0.35;
        }

        private float DepthAt(int x,int y) { return useSparseDepth ? sparseDepth.At(x,y) : depths[y*width+x]; }

        private Bitmap HeldTile(int block, bool top, int light)
        {
            int key = Tile(block, top) * 9 + light;
            Bitmap result;
            if (heldTiles.TryGetValue(key, out result)) return result;
            result = new Bitmap(64, 64, PixelFormat.Format32bppPArgb);
            BitmapData data = result.LockBits(new Rectangle(0, 0, 64, 64), ImageLockMode.WriteOnly, PixelFormat.Format32bppPArgb);
            try { Marshal.Copy(tiles[key], 0, data.Scan0, 4096); }
            finally { result.UnlockBits(data); }
            heldTiles[key] = result;
            return result;
        }

        internal void DrawHeldBlock(Graphics g, int block, int w, int h)
        {
            float x = w * 0.79f, y = h * 0.65f, s = Math.Min(90, h * 0.15f), down = s * 1.1f;
            PointF n = new PointF(x, y - s / 2), e = new PointF(x + s, y), south = new PointF(x, y + s / 2), west = new PointF(x - s, y);
            g.DrawImage(HeldTile(block, true, 8), new[] { n, e, west });
            g.DrawImage(HeldTile(block, false, 5), new[] { west, south, new PointF(west.X, west.Y + down) });
            g.DrawImage(HeldTile(block, false, 6), new[] { south, e, new PointF(south.X, south.Y + down) });
        }

        internal static double AimPitch(int width, int height, int horizon, double fov)
        {
            return Math.Atan((horizon - height * 0.5) / (width / (2 * Math.Tan(fov * 0.5))));
        }

        internal static void SelfTest()
        {
            using (SmpVoxelRaster raster = new SmpVoxelRaster())
            using (Bitmap image = new Bitmap(320,180))
            using (Graphics g = Graphics.FromImage(image))
            {
                if (!raster.Available) throw new Exception("Packaged SMP terrain atlas missing");
                var face = new SmpVoxelFaceProjection(new[]{new PointF(0,0),new PointF(320,0),new PointF(320,180),new PointF(0,180)},
                    2, Color.Gray, 0, false, 3, 0, 2, 0, 0) { Axis=0, Plane=2, Light=1 };
                var faces = new List<SmpVoxelFaceProjection>{face};
                raster.Draw(g,faces,320,180,0,0,0,0,200,90,1,0,0,0,false,0);
                int baseline = image.GetPixel(160,90).ToArgb();
                var particles = new[]{new SmpBlockParticle{X=3,Y=0,Z=0,Life=1,Size=0.1,Block=7}};
                raster.Draw(g,faces,320,180,0,0,0,0,200,90,1,0,0,0,false,0,particles);
                if(image.GetPixel(160,90).ToArgb()!=baseline) throw new Exception("Debris rendered through solid wall");
                particles[0].X=1;
                raster.Draw(g,faces,320,180,0,0,0,0,200,90,1,0,0,0,false,0,particles);
                if(image.GetPixel(160,90).ToArgb()==baseline) throw new Exception("Foreground debris invisible");
                if(!raster.Visible(new PointF(160,90),2)) throw new Exception("Debris corrupted world-object visibility");
                particles[0].Life=0;
                raster.Draw(g,faces,320,180,0,0,0,0,200,90,1,0,0,0,false,0,particles);
                if(image.GetPixel(160,90).ToArgb()!=baseline) throw new Exception("Expired debris remained visible");
            }
            PerspectiveCheck();
            Console.WriteLine("SMP textured debris: foreground pixels, terrain depth occlusion and expiry PASS");
        }

        internal static void GpuSelfTest()
        {
            SmpGpuMeshCache.SelfTest();
            RetainedMutationCheck();
            string output=Path.Combine(Directory.GetCurrentDirectory(),"outputs","diagnostics");
            Directory.CreateDirectory(output);
            using(var cpu=new SmpVoxelRaster())
            using(var accelerated=new SmpVoxelRaster { GpuEnabled=true, VerifyGpuDepth=true })
            {
                var projector=new SmpFrustumProjector();
                int cases=0,totalPixels=0,differentPixels=0;
                double cpuMs=0,gpuMs=0;
                foreach(int w in new[]{320,641,960})
                using(var a=new Bitmap(w,w*9/16))
                using(var b=new Bitmap(w,w*9/16))
                using(Graphics ga=Graphics.FromImage(a))
                using(Graphics gb=Graphics.FromImage(b))
                foreach(double pitch in new[]{-SmpCamera.MaxPitch,-0.7,0,0.7,SmpCamera.MaxPitch})
                foreach(double offset in new[]{0.0,29999000.0,-29999000.0})
                {
                    int h=a.Height;
                    double projection=w*0.625, yaw=0.23;
                    var c=new SmpCamera(offset+0.5,2.35,offset+0.5,yaw,pitch,projection,w,h);
                    var faces=new List<SmpVoxelFaceProjection>();
                    double[][] quads={
                        new double[]{-20,0,-20,20,0,-20,20,0,20,-20,0,20},
                        new double[]{-20,5,-20,20,5,-20,20,5,20,-20,5,20},
                        new double[]{4,0,-20,4,5,-20,4,5,20,4,0,20}};
                    for(int q=0;q<quads.Length;q++)
                    {
                        double[] v=quads[q];
                        for(int k=0;k<12;k+=3) {v[k]+=offset;v[k+2]+=offset;}
                        PointF[] p=null; double d,min,max;
                        if(projector.Project(c,new SmpVector(v[0],v[1],v[2]),new SmpVector(v[3],v[4],v[5]),
                            new SmpVector(v[6],v[7],v[8]),new SmpVector(v[9],v[10],v[11]),ref p,out d,out min,out max)==0) continue;
                        faces.Add(new SmpVoxelFaceProjection(p,d,Color.Gray,0,q<2,3+q,0,0,q,0)
                            {Axis=q<2?1:0,Plane=q==0?0:q==1?5:4+offset,Light=0.9,WorldVertices=v});
                    }
                    faces.Sort((x,y)=>y.Depth.CompareTo(x.Depth));
                    double mining=cases%3==0 ? 0 : cases%3==1 ? 0.5 : 0.9;
                    var debris=new[]{new SmpBlockParticle{X=offset+1.3,Y=2.35,Z=offset+0.68,Life=1,Size=0.08,Block=7},
                        new SmpBlockParticle{X=offset+6,Y=2.35,Z=offset+0.68,Life=1,Size=0.08,Block=7}};
                    var timer=System.Diagnostics.Stopwatch.StartNew();
                    ga.Clear(Color.Magenta);
                    cpu.Draw(ga,faces,w,h,c.X,c.Y,c.Z,yaw,projection,h/2,1,0,2,0,true,mining,debris,pitch);
                    double ct=timer.Elapsed.TotalMilliseconds;
                    timer.Restart();
                    gb.Clear(Color.Magenta);
                    accelerated.VerifyGpuDepth=cases%2==0;
                    accelerated.Draw(gb,faces,w,h,c.X,c.Y,c.Z,yaw,projection,h/2,1,0,2,0,true,mining,debris,pitch);
                    double gt=timer.Elapsed.TotalMilliseconds;
                    if(!accelerated.LastDrawUsedGpu) throw new Exception("GPU terrain test did not use GPU: "+accelerated.GpuError);
                    if(cases>1) {cpuMs+=ct;gpuMs+=gt;}
                    accelerated.sparseDepth.Begin(faces,c,accelerated.depths);
                    for(int y=3;y<h;y+=23) for(int x=3;x<w;x+=23) {
                        float expected=cpu.depths[y*w+x],actual=accelerated.sparseDepth.At(x,y);
                        if((expected==float.MaxValue)!=(actual==float.MaxValue) ||
                            (expected!=float.MaxValue && Math.Abs(expected-actual)>0.006))
                            throw new Exception("Sparse overlay depth differs from full raster");
                    }
                    int mismatch=0,covered=0;
                    for(int i=0;i<cpu.pixels.Length;i++)
                    {
                        float actualDepth=accelerated.DepthAt(i%w,i/w);
                        if(cpu.pixels[i]!=accelerated.pixels[i]) mismatch++;
                        if(cpu.depths[i]<float.MaxValue && actualDepth<float.MaxValue)
                        {
                            if(Math.Abs(cpu.depths[i]-actualDepth)>0.006)
                                throw new Exception("GPU terrain camera depth differs from CPU at "+pitch+" / "+offset);
                            covered++;
                        }
                    }
                    if(covered<w*h/4 || mismatch>w*h*0.01)
                    {
                        a.Save(Path.Combine(output,"smp_gpu_fail_cpu.png"),ImageFormat.Png);
                        b.Save(Path.Combine(output,"smp_gpu_fail_gpu.png"),ImageFormat.Png);
                        throw new Exception("GPU terrain image parity failed: "+mismatch+" / "+cpu.pixels.Length+" pitch "+pitch+" offset "+offset);
                    }
                    totalPixels+=cpu.pixels.Length;differentPixels+=mismatch; cases++;
                    if(w==960 && pitch==0 && offset==0) {
                        a.Save(Path.Combine(output,"smp_gpu_reference.png"),ImageFormat.Png);
                        b.Save(Path.Combine(output,"smp_gpu_accelerated.png"),ImageFormat.Png);
                    }
                }
                Console.WriteLine("SMP GPU terrain: "+cases+" views/resizes/large-coordinate/crack/debris checks PASS; differing texels "+
                    differentPixels+"/"+totalPixels+"; "+accelerated.GpuDevice);
                Console.WriteLine("SMP material pass including bitmap copy: CPU "+(cpuMs/(cases-2)).ToString("F2")+
                    " ms / GPU bridge "+(gpuMs/(cases-2)).ToString("F2")+" ms (synthetic workload, not gameplay FPS).");

                // Missing capability/error must return a complete CPU frame in the same call.
                string previous=Environment.GetEnvironmentVariable("DEAD_SIGNAL_SMP_GPU_FORCE_FAILURE");
                Environment.SetEnvironmentVariable("DEAD_SIGNAL_SMP_GPU_FORCE_FAILURE","1");
                try
                {
                    using(var fallback=new SmpVoxelRaster {GpuEnabled=true})
                    using(var a=new Bitmap(320,180))
                    using(var b=new Bitmap(320,180))
                    using(Graphics ga=Graphics.FromImage(a))
                    using(Graphics gb=Graphics.FromImage(b))
                    {
                        var face=new SmpVoxelFaceProjection(new[]{new PointF(0,0),new PointF(320,0),new PointF(320,180),new PointF(0,180)},
                            2,Color.Gray,0,false,3,0,2,0,0) {Axis=0,Plane=2,Light=1,WorldVertices=new double[]{2,-2,-2,2,2,-2,2,2,2,2,-2,2}};
                        var faces=new List<SmpVoxelFaceProjection>{face};
                        for(int repeat=0;repeat<2;repeat++) {
                            cpu.Draw(ga,faces,320,180,0,0,0,0,200,90,1,0,0,0,false,0);
                            fallback.Draw(gb,faces,320,180,0,0,0,0,200,90,1,0,0,0,false,0);
                            if(fallback.LastDrawUsedGpu || fallback.GpuError.Length==0) throw new Exception("GPU failure did not latch CPU fallback");
                            for(int i=0;i<cpu.pixels.Length;i++) if(cpu.pixels[i]!=fallback.pixels[i])
                                throw new Exception("GPU error left incomplete/stale terrain");
                        }
                    }
                }
                finally {Environment.SetEnvironmentVariable("DEAD_SIGNAL_SMP_GPU_FORCE_FAILURE",previous);}
                using(var empty=new Bitmap(320,180))
                using(var g=Graphics.FromImage(empty)) {
                    accelerated.VerifyGpuDepth=false;
                    accelerated.Draw(g,new List<SmpVoxelFaceProjection>(),320,180,0,0,0,0,200,90,1,0,0,0,false,0);
                    if(!accelerated.LastDrawUsedGpu) throw new Exception("GPU did not recover after empty/resize");
                    for(int i=0;i<accelerated.pixels.Length;i++) if(accelerated.pixels[i]!=0 || accelerated.DepthAt(i%320,i/320)!=float.MaxValue)
                        throw new Exception("Empty terrain retained previous frame/depth");
                }
                Console.WriteLine("SMP GPU same-frame error fallback, repeated frames, empty terrain and sparse-depth recovery PASS");
            }
        }

        private static void RetainedMutationCheck()
        {
            using(var material=new SmpVoxelRaster())
            using(var gpu=new SmpGpuTerrain()) {
                const int w=320,h=180;
                var a=new int[w*h];var b=new int[w*h];
                var da=new float[w*h];var db=new float[w*h];
                var camera=new SmpCamera(.5,2.35,.5,.23,-.7,200,w,h);
                var floor=new SmpVoxelFaceProjection(null,1,Color.Gray,0,true,3,0,0,0,0) {
                    Axis=1,Light=1,WorldVertices=new double[]{-10,0,-10,10,0,-10,10,0,10,-10,0,10}
                };
                var wall=new SmpVoxelFaceProjection(null,1,Color.Gray,0,false,5,0,4,0,0) {
                    Axis=0,Light=.9,WorldVertices=new double[]{4,0,-10,4,5,-10,4,5,10,4,0,10}
                };
                var faces=new List<SmpVoxelFaceProjection>{floor,wall};
                double light=1,mining=0;bool target=false;
                for(int step=0;step<12;step++) {
                    if(step==1) {target=true;mining=.4;}
                    if(step==2) mining=.9;
                    if(step==3) floor.BlockId=5;
                    if(step==4) faces.Remove(wall);
                    if(step==5) {faces.Add(wall);wall.WorldVertices[1]=1;}
                    if(step==6) {faces.Reverse();light=.55;target=false;}
                    if(step==7) {
                        foreach(var face in faces) for(int k=0;k<12;k+=3) {
                            face.WorldVertices[k]-=29999000;face.WorldVertices[k+2]-=29999000;
                        }
                        camera=new SmpCamera(.5-29999000,2.35,.5-29999000,.23,-.7,200,w,h);
                    }
                    if(step==8) for(int i=faces.Count;i<=SmpGpuMeshCache.Capacity;i++) faces.Add(floor);
                    if(step==9) {faces.Clear();faces.Add(wall);faces.Add(floor);}
                    if(step==10) faces.Clear();
                    if(step==11) faces.Add(floor);
                    gpu.RetainChunks=false;
                    if(!gpu.TryDraw(faces,camera,material.tiles,light,0,0,0,target,mining,a,da,true))
                        throw new Exception("Streaming terrain mutation check failed: "+gpu.Error);
                    gpu.RetainChunks=true;
                    if(!gpu.TryDraw(faces,camera,material.tiles,light,0,0,0,target,mining,b,db,true))
                        throw new Exception("Resident terrain mutation check failed: "+gpu.Error);
                    int changed=0;
                    for(int i=0;i<a.Length;i++) {
                        if(a[i]!=b[i]) changed++;
                        if((da[i]==float.MaxValue)!=(db[i]==float.MaxValue)||
                            (da[i]!=float.MaxValue&&Math.Abs(da[i]-db[i])>.006))
                            throw new Exception("Resident edit left stale depth at step "+step);
                    }
                    if(changed>w*h*.001) throw new Exception("Resident edit changed "+changed+" reference pixels at step "+step);
                    if(step==8&&gpu.ResidentFaceCount!=0) throw new Exception("Oversized draw did not use streaming fallback");
                }
                Console.WriteLine("SMP resident GPU: 12 live mining/material/geometry/order/light/rebase/oversize/empty recovery reference images and depths PASS");
            }
        }

        private static void PerspectiveCheck()
        {
            using(var raster=new SmpVoxelRaster())
            using(var output=new Bitmap(320,180))
            using(Graphics g=Graphics.FromImage(output))
            {
                var projector=new SmpFrustumProjector();
                int cases=0;
                foreach(double pitch in new[]{-SmpCamera.MaxPitch,-0.7,0,0.7,SmpCamera.MaxPitch})
                foreach(double yaw in new[]{-0.4,0,0.4})
                {
                    var c=new SmpCamera(0.5,2.35,0.5,yaw,pitch,200,320,180);
                    var faces=new List<SmpVoxelFaceProjection>();
                    double[][] quads={
                        new double[]{-20,0,-20,20,0,-20,20,0,20,-20,0,20},
                        new double[]{-20,5,-20,20,5,-20,20,5,20,-20,5,20},
                        new double[]{4,0,-20,4,5,-20,4,5,20,4,0,20}};
                    for(int q=0;q<quads.Length;q++)
                    {
                        double[] v=quads[q]; PointF[] p=null; double d,min,max;
                        if(projector.Project(c,new SmpVector(v[0],v[1],v[2]),new SmpVector(v[3],v[4],v[5]),new SmpVector(v[6],v[7],v[8]),new SmpVector(v[9],v[10],v[11]),ref p,out d,out min,out max)==0) continue;
                        faces.Add(new SmpVoxelFaceProjection(p,d,Color.Gray,0,q<2,3,0,0,0,0) { Axis=q<2?1:0,Plane=q==0?0:q==1?5:4,Light=1 });
                    }
                    faces.Sort((a,b)=>b.Depth.CompareTo(a.Depth));
                    g.Clear(Color.Magenta);
                    raster.Draw(g,faces,320,180,c.X,c.Y,c.Z,yaw,200,90,1,0,0,0,false,0,null,pitch);
                    int checkedPixels=0;
                    for(int y=9;y<180;y+=17) for(int x=7;x<320;x+=19)
                    {
                        SmpVector ray=c.Ray(x+0.5,y+0.5);
                        double nearest=double.MaxValue; int axis=-1;
                        for(int p=0;p<3;p++)
                        {
                            double denom=p<2?ray.Y:ray.X;
                            if(Math.Abs(denom)<0.000001) continue;
                            double t=((p==0?0:p==1?5:4)-(p<2?c.Y:c.X))/denom;
                            double wx=c.X+ray.X*t,wy=c.Y+ray.Y*t,wz=c.Z+ray.Z*t;
                            bool inside=p<2 ? wx>=-20 && wx<=20 && wz>=-20 && wz<=20 : wy>=0 && wy<=5 && wz>=-20 && wz<=20;
                            if(t>=SmpCamera.Near && t<nearest && inside) {nearest=t;axis=p<2?1:0;}
                        }
                        if(axis<0) continue;
                        double u=axis==0?c.Z+ray.Z*nearest:c.X+ray.X*nearest;
                        double v=axis==1?c.Z+ray.Z*nearest:-(c.Y+ray.Y*nearest);
                        u-=Math.Floor(u); v-=Math.Floor(v);
                        if(Math.Abs(u*64-Math.Round(u*64))<0.000001 || Math.Abs(v*64-Math.Round(v*64))<0.000001) continue;
                        int expected=raster.tiles[Tile(3,axis==1)*9+8][(int)(v*64)*64+(int)(u*64)];
                        if(output.GetPixel(x,y).ToArgb()!=expected) throw new Exception("Pitched material/depth drift at "+pitch+" / "+yaw+" / "+x+","+y);
                        checkedPixels++;
                    }
                    if(checkedPixels<30) throw new Exception("Insufficient pitched texture coverage");
                    cases++;
                }
                Console.WriteLine("SMP raster: "+cases+" pitched floor/ceiling/wall views match world-space texture and nearest-depth oracle PASS");
            }
        }

        public void Dispose()
        {
            if (gpu != null) { gpu.Dispose(); gpu = null; }
            if (image != null) { image.Dispose(); image = null; }
            foreach (Bitmap tile in heldTiles.Values) tile.Dispose();
            heldTiles.Clear();
        }
    }
}
