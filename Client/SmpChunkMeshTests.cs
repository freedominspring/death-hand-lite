using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Threading;

namespace DeadSignalNative
{
    internal static class SmpChunkMeshTests
    {
        private static string FaceKey(int x,int y,int z,int axis,int sign,int block)
        {return x+":"+y+":"+z+":"+axis+":"+sign+":"+block;}
        internal static void Run()
        {
            foreach(var key in new[]{new SmpChunkKey(0,0,0),new SmpChunkKey(-1,-1,-1),new SmpChunkKey(1874999,2,-1874999)}) {
                Func<int,int,int,int> source=(x,y,z)=>x%16==4&&y%16==9&&z%16==2?14:((x%7==0&&z%5==0)||(y%16==4)||(y%16==0))?3:0;
                var job=new SmpChunkMeshes.Job{Entry=new SmpChunkMeshes.Entry{Key=key},Generator=2};
                for(int i=0;i<7;i++) {
                    var n=new SmpChunkKey(key.X+SmpChunkMeshes.Neighbors[i,0],key.Y+SmpChunkMeshes.Neighbors[i,1],key.Z+SmpChunkMeshes.Neighbors[i,2]);
                    var data=new int[4096];
                    for(int y=0;y<16;y++)for(int z=0;z<16;z++)for(int x=0;x<16;x++)data[(y*16+z)*16+x]=source(n.X*16+x,n.Y*16+y,n.Z*16+z);
                    job.Blocks[n]=data;
                }
                var expected=new HashSet<string>();
                for(int y=key.Y*16;y<key.Y*16+16;y++)for(int z=key.Z*16;z<key.Z*16+16;z++)for(int x=key.X*16;x<key.X*16+16;x++) {
                    int id=source(x,y,z);if(id==0)continue;
                    for(int a=0;a<3;a++)for(int s=-1;s<=1;s+=2)
                        if(source(x+(a==0?s:0),y+(a==1?s:0),z+(a==2?s:0))==0)expected.Add(FaceKey(x,y,z,a,s,id));
                }
                var actual=new HashSet<string>();var vertices=new double[12];
                foreach(var f in SmpChunkMeshes.Build(job)) {
                    if(!actual.Add(FaceKey(f.X,f.Y,f.Z,f.Axis,f.Sign,f.Block)))throw new Exception("Duplicate seam face.");
                    SmpChunkMeshes.WriteVertices(f,vertices);
                    for(int i=0;i<12;i+=3) {
                        double axis=vertices[i+f.Axis],plane=(f.Axis==0?f.X:f.Axis==1?f.Y:f.Z)+(f.Sign>0?1:0);
                        if(axis!=plane)throw new Exception("Chunk vertex plane mismatch.");
                    }
                }
                if(!actual.SetEquals(expected))throw new Exception("Full voxel chunk differs from independent face oracle.");
            }
            int previous=ExplorationSmpWorld.GeneratorVersion;
            try {
                foreach(int version in new[]{1,2,3}) {
                    ExplorationSmpWorld.SelectGenerator(version);
                    foreach(var k in new[]{new SmpChunkKey(-3,-3,1),new SmpChunkKey(0,2,0),new SmpChunkKey(3,1,-2)}) {
                        int[] a=SmpChunkMeshes.Generate(k,version),b=ExplorationSmpWorld.GenerateChunk(k.X,k.Y,k.Z,null).Blocks;
                        for(int i=0;i<a.Length;i++)if(a[i]!=b[i])throw new Exception("Worker prediction differs from gameplay.");
                    }
                }
            }finally{ExplorationSmpWorld.SelectGenerator(previous);}
            using(var started=new ManualResetEvent(false))using(var release=new ManualResetEvent(false)) {
                bool first=true;var original=new int[4096];original[0]=7;SmpChunkKey captured=new SmpChunkKey();
                using(var mesh=new SmpChunkMeshes(job=>{if(first){first=false;captured=job.Entry.Key;started.Set();release.WaitOne();}})) {
                    Func<int,int,int,ExplorationSmpChunk> cached=(x,y,z)=>new ExplorationSmpChunk{X=x,Y=y,Z=z,Blocks=original};
                    try {
                        var time=Stopwatch.StartNew();mesh.Update(0,0,0,2,cached);
                        if(time.Elapsed.TotalMilliseconds>250)throw new Exception("Meshing blocked the caller.");
                        if(!started.WaitOne(2000))throw new Exception("Mesh worker failed to start.");
                        original[0]=8;release.Set();mesh.Drain(0,0,0,2,cached);
                        var entry=mesh.Active.Find(e=>e.Key.Equals(captured));
                        if(entry==null||entry.Faces.Count==0||entry.Faces[0].Block!=7)throw new Exception("Worker read mutable client state.");
                        mesh.Invalidate(captured.X,captured.Y,captured.Z);mesh.Drain(0,0,0,2,cached);
                        if(entry.Faces[0].Block!=8)throw new Exception("Confirmed edit left stale geometry.");
                        if(!mesh.Matches(cached(captured.X,captured.Y,captured.Z)))throw new Exception("Matching server prediction was not recognized.");
                        var mismatch=(int[])original.Clone();mismatch[1]=7;
                        if(mesh.Matches(new ExplorationSmpChunk{X=captured.X,Y=captured.Y,Z=captured.Z,Blocks=mismatch}))throw new Exception("Different server blocks skipped invalidation.");
                        int built=mesh.BuildCount;mesh.Update(0,0,0,2,cached);
                        if(mesh.BuildCount!=built)throw new Exception("Idle terrain rebuilt.");
                        for(int i=0;i<40;i++){mesh.Update(i*64,-i*16,-i*64,2,cached);if(mesh.Count>SmpChunkMeshes.Capacity)throw new Exception("Exploration grew cache.");}
                        mesh.Clear();mesh.Drain(-2,3,-2,1,cached);
                    }finally{release.Set();}
                }
            }
            using(var started=new ManualResetEvent(false))using(var release=new ManualResetEvent(false))
            {
                bool first=true;var air=new int[4096];
                using(var mesh=new SmpChunkMeshes(job=>{
                    if(first){first=false;started.Set();release.WaitOne();}
                }))
                {
                    Func<int,int,int,ExplorationSmpChunk> cached=(x,y,z)=>new ExplorationSmpChunk{X=x,Y=y,Z=z,Blocks=air};
                    try
                    {
                        mesh.Update(0,0,0,2,cached);
                        if(!started.WaitOne(2000))throw new Exception("Stale-result fixture worker failed to start.");
                        // Guarantee an old in-flight result before changing the epoch.
                        mesh.Clear();release.Set();mesh.Drain(-2,3,-2,1,cached);
                        if(mesh.DiscardedResults==0)throw new Exception("Obsolete world results were not rejected.");
                        foreach(var entry in mesh.Active)
                            if(!entry.Ready||entry.Dirty||entry.Faces.Count!=0)
                                throw new Exception("Old geometry escaped into the replacement world.");
                    }
                    finally{release.Set();}
                }
            }
            Console.WriteLine("SMP full chunk meshes: independent face/vertex oracle, seams, negative/border coordinates, v1/v2/v3 prediction, immutable worker snapshots, edits, idle reuse, bounded exploration and stale-world rejection PASS.");
        }
    }

    internal sealed partial class GameForm
    {
        private void RunSmpChunkCacheBoundsCheck()
        {
            var saved=new Dictionary<string,ExplorationSmpChunk>(explorationSmpChunkCache);
            var current=explorationSmpChunk;var expected=new List<string>();var air=new int[4096];
            int x=(int)Math.Floor(explorationSmpX),y=(int)Math.Floor(explorationSmpY),z=(int)Math.Floor(explorationSmpZ),r=SmpChunkMeshes.ViewRadius;
            try {
                explorationSmpChunkCache.Clear();
                for(int cy=SmpFloorDiv(y-r,16);cy<=SmpFloorDiv(y+r,16);cy++)
                for(int cz=SmpFloorDiv(z-r,16);cz<=SmpFloorDiv(z+r,16);cz++)
                for(int cx=SmpFloorDiv(x-r,16);cx<=SmpFloorDiv(x+r,16);cx++) {
                    CacheExplorationSmpChunk(new ExplorationSmpChunk{X=cx,Y=cy,Z=cz,Size=16,Blocks=air});
                    expected.Add(SmpChunkCacheKey(cx,cy,cz));
                }
                for(int i=0;i<400;i++)CacheExplorationSmpChunk(new ExplorationSmpChunk{X=100+i,Y=2,Z=100,Size=16,Blocks=air});
                foreach(string key in expected)if(!explorationSmpChunkCache.ContainsKey(key))throw new Exception("Visible corner chunk was evicted by old network responses.");
                if(explorationSmpChunkCache.Count>ExplorationSmpChunkCacheMax)throw new Exception("Authoritative cache grew without a bound.");
                Console.WriteLine("SMP live chunk cache: current view and diagonal corners survive 400 stale/distant arrivals within memory bound PASS.");
            }finally {
                explorationSmpChunkCache.Clear();foreach(var p in saved)explorationSmpChunkCache.Add(p.Key,p.Value);
                explorationSmpChunk=current;smpChunkMeshes.Clear();explorationSmpTerrainMesh.Invalidate();
            }
        }
        private void RunSmpDistantGeometryCheck(string output,string edition)
        {
            var saved=new Dictionary<string,ExplorationSmpChunk>(explorationSmpChunkCache);
            var current=explorationSmpChunk;
            double ox=explorationSmpX,oy=explorationSmpY,oz=explorationSmpZ,yaw=explorationSmpYaw,pitch=explorationSmpPitch;
            try {
                for(int cy=1;cy<=4;cy++)for(int cz=-1;cz<=0;cz++)for(int cx=0;cx<=1;cx++) {
                    var chunk=ExplorationSmpWorld.GenerateChunk(cx,cy,cz,null);
                    for(int y=0;y<16;y++)for(int z=0;z<16;z++)for(int x=0;x<16;x++) {
                        int wx=cx*16+x,wy=cy*16+y,wz=cz*16+z;
                        if(wx<0||wx>26||Math.Abs(wz)>3)continue;
                        int id=0;
                        if(wy==27||wy==33||(Math.Abs(wz)==3&&wy>=27&&wy<=33))id=5;
                        if(wx>=18&&wx<=22&&wy>=36&&wy<=60&&(wy==60||Math.Abs(wz)==3))id=7;
                        chunk.Blocks[(y*16+z)*16+x]=id;
                    }
                    CacheExplorationSmpChunk(chunk);
                }
                explorationSmpX=2;explorationSmpY=40;explorationSmpZ=0;explorationSmpYaw=0;explorationSmpPitch=.8;
                using(var g=Graphics.FromImage(frame))DrawExplorationSmpWorld(g);
                bool high=false;
                foreach(var f in explorationSmpVoxelFaceBuffer)if(f.WorldX>=18&&f.WorldY==60&&f.Axis==1&&!f.Top)high=true;
                if(!high)throw new Exception("Distant high roof underside missing from production renderer.");
                frame.Save(Path.Combine(output,"smp_distant_roof_"+edition+".png"),ImageFormat.Png);
                explorationSmpY=30;explorationSmpPitch=.08;
                using(var g=Graphics.FromImage(frame))DrawExplorationSmpWorld(g);
                bool ceiling=false,floor=false;
                foreach(var f in explorationSmpVoxelFaceBuffer)if(f.WorldX>12&&f.Axis==1) {
                    if(f.WorldY==33&&!f.Top)ceiling=true;if(f.WorldY==27&&f.Top)floor=true;
                }
                if(!ceiling||!floor)throw new Exception("Distant tunnel floor/ceiling missing.");
                frame.Save(Path.Combine(output,"smp_distant_tunnel_"+edition+".png"),ImageFormat.Png);
                Console.WriteLine("SMP actual renderer: distant high roof underside and tunnel floor/ceiling PASS.");
                smpSceneCamera=new SmpCamera(0,2,0,0,0,400,960,540);
                var dense=new List<SmpVoxelFaceProjection>();
                for(int i=0;i<17000;i++)AddExplorationSmpVoxelFace(dense,new Rectangle(0,0,960,540),270,400,
                    10,3,-1,10,3,1,10,1,1,10,1,-1,3,0,10,1,0,Color.White,1,false);
                if(dense.Count!=17000)throw new Exception("Dense geometry silently dropped faces.");
                Console.WriteLine("SMP projection keeps all 17,000 visible fixture faces, without the old 16,000-face cutoff PASS.");
            }finally {
                explorationSmpChunkCache.Clear();foreach(var p in saved)explorationSmpChunkCache.Add(p.Key,p.Value);
                explorationSmpChunk=current;smpChunkMeshes.Clear();explorationSmpTerrainMesh.Invalidate();
                explorationSmpX=ox;explorationSmpY=oy;explorationSmpZ=oz;explorationSmpYaw=yaw;explorationSmpPitch=pitch;
            }
        }
    }
}
