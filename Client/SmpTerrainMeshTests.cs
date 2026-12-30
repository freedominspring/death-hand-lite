using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;

namespace DeadSignalNative
{
    internal static class SmpTerrainMeshTests
    {
        private static string Key(int x,int y,int z,int axis,int sign,int block)
        {
            return x+":"+y+":"+z+":"+axis+":"+sign+":"+block;
        }

        // Independent uncached six-neighbor oracle, with the original exact view bounds.
        internal static void Verify(SmpTerrainMesh mesh,int x,int y,int z,Func<int,int,int,int> block)
        {
            var expected=new HashSet<string>();
            for(int yy=y-8;yy<=y+8;yy++)
            for(int zz=z-8;zz<=z+8;zz++)
            for(int xx=x-8;xx<=x+8;xx++)
            {
                int id=block(xx,yy,zz);
                if(id==0) continue;
                for(int axis=0;axis<3;axis++)
                for(int sign=-1;sign<=1;sign+=2)
                    if(block(xx+(axis==0?sign:0),yy+(axis==1?sign:0),zz+(axis==2?sign:0))==0)
                        expected.Add(Key(xx,yy,zz,axis,sign,id));
            }
            foreach(var face in mesh.Faces)
            {
                if(!expected.Remove(Key(face.X,face.Y,face.Z,face.Axis,face.Sign,face.Block)))
                    throw new Exception("SMP cached mesh has duplicate/stale/extra face");
                double plane=(face.Axis==0?face.X:face.Axis==1?face.Y:face.Z)+(face.Sign>0?1:0);
                for(int v=0;v<12;v+=3) {
                    if(face.Vertices[v+face.Axis]!=plane || face.Vertices[v]<face.X || face.Vertices[v]>face.X+1 ||
                        face.Vertices[v+1]<face.Y || face.Vertices[v+1]>face.Y+1 ||
                        face.Vertices[v+2]<face.Z || face.Vertices[v+2]>face.Z+1)
                        throw new Exception("SMP ring reuse moved a vertex off its block");
                }
            }
            if(expected.Count!=0) throw new Exception("SMP cached mesh omitted "+expected.Count+" exposed faces");
        }

        internal static void Run()
        {
            var edits=new Dictionary<string,int>();
            Func<int,int,int,int> source=delegate(int x,int y,int z) {
                int id;
                if(edits.TryGetValue(x+":"+y+":"+z,out id)) return id;
                int height=(int)((uint)unchecked(x*7349+z*19391)>>28)-4;
                return y<=height?((x^y^z)&1)==0?3:10:0;
            };
            var mesh=new SmpTerrainMesh();
            int[,] centers={ {0,2,0},{1,2,0},{-1,3,1},{-2,2,-2},{8,4,8},{9,4,9},
                {16,5,16},{-16,2,-16},{-17,1,-17},{30,8,40},{29999000,4,-29999000},{0,2,0} };
            for(int n=0;n<centers.GetLength(0);n++) {
                int x=centers[n,0],y=centers[n,1],z=centers[n,2];
                mesh.Update(x,y,z,source);Verify(mesh,x,y,z,source);
            }
            mesh.Update(0,2,0,source);
            if(mesh.LastBlockReads!=0 || mesh.LastFaceRebuilds!=0) throw new Exception("Stationary SMP mesh refreshed without edits");
            mesh.Update(1,2,0,source);
            if(mesh.LastBlockReads!=361) throw new Exception("One-block movement did not read exactly one entering slab");
            Verify(mesh,1,2,0,source);

            // A changed halo block must reveal/hide the adjacent in-bounds face.
            foreach(int x in new[]{1,9,10}) {
                edits[x+":2:0"]=7;mesh.InvalidateBlock(x,2,0);mesh.Update(1,2,0,source);
                if(mesh.LastBlockReads!=1) throw new Exception("Single block edit invalidated unrelated cells");
                Verify(mesh,1,2,0,source);
                edits[x+":2:0"]=0;mesh.InvalidateBlock(x,2,0);mesh.Update(1,2,0,source);
                Verify(mesh,1,2,0,source);
            }
            edits["-1:2:-1"]=8;mesh.InvalidateChunk(-1,0,-1,16);mesh.Update(1,2,0,source);
            if(mesh.LastBlockReads<=1 || mesh.LastBlockReads>=mesh.CellCapacity) throw new Exception("Chunk invalidation was not local");
            Verify(mesh,1,2,0,source);
            mesh.InvalidateBlock(1000,0,1000);mesh.Update(1,2,0,source);
            if(mesh.LastBlockReads!=0) throw new Exception("Remote edit remeshed unrelated visible terrain");
            mesh.Invalidate();mesh.Update(1,2,0,source);
            if(mesh.LastBlockReads!=mesh.CellCapacity) throw new Exception("Full world reset retained old cells");
            Verify(mesh,1,2,0,source);

            // Moving through a world keeps storage bounded, including faces retained for reuse.
            for(int n=0;n<160;n++) mesh.Update(n*3,2,n/3,source);
            if(mesh.AllocatedFaces>mesh.CellCapacity*6) throw new Exception("SMP mesh cache grew beyond its fixed ring");
            Console.WriteLine("SMP incremental mesh: uncached-oracle faces/vertices, walking/vertical/diagonal/teleport/negative/world-border, halo edits, chunk invalidation and bounded storage PASS");
            Benchmark();
        }

        private static void Benchmark()
        {
            var cached=new SmpTerrainMesh();var full=new SmpTerrainMesh();
            Func<int,int,int,int> blocks=delegate(int x,int y,int z) {
                string biome=ExplorationSmpWorld.BiomeForChunkLayer((int)Math.Floor(x/16.0),(int)Math.Floor(y/16.0),(int)Math.Floor(z/16.0));
                return ExplorationSmpWorld.BaseBlockForWorld(x,y,z,biome);
            };
            cached.Update(0,30,0,blocks);full.Update(0,30,0,blocks);
            long cachedReads=0,fullReads=0;double a=0,b=0;
            for(int n=1;n<=100;n++) for(int pass=0;pass<2;pass++) {
                bool useCache=(n+pass)%2==0;
                var mesh=useCache?cached:full;
                if(!useCache) mesh.Invalidate();
                var timer=Stopwatch.StartNew();
                mesh.Update(n,30,0,blocks);
                double ms=timer.Elapsed.TotalMilliseconds;
                if(useCache) {a+=ms;cachedReads+=mesh.LastBlockReads;} else {b+=ms;fullReads+=mesh.LastBlockReads;}
            }
            if(cachedReads*10>=fullReads) throw new Exception("Walking cache failed to eliminate most unchanged block queries");
            Console.WriteLine("SMP moving mesh 100 block crossings: full="+b.ToString("F2",CultureInfo.InvariantCulture)+
                "ms / "+fullReads+" queries; incremental="+a.ToString("F2",CultureInfo.InvariantCulture)+"ms / "+cachedReads+
                " queries (mesh-only fixture, not full-game FPS).");
        }
    }

    internal sealed partial class GameForm
    {
        private void RunSmpMeshCacheLiveCheck()
        {
            double oldX=explorationSmpX,oldY=explorationSmpY,oldZ=explorationSmpZ;
            double oldYaw=explorationSmpYaw,oldPitch=explorationSmpPitch;
            IDeadSignalRenderer oldRenderer=renderer;
            var mesh=explorationSmpTerrainMesh;
            var weapon=SmpEquippedItem();
            bool wasReloading=weapon!=null && weapon.Weapon!=null && weapon.Weapon.Reloading;
            if(wasReloading) weapon.Weapon.Reloading=false;
            int x=(int)Math.Floor(oldX),y=(int)Math.Floor(oldY),z=(int)Math.Floor(oldZ);
            int cx=SmpFloorDiv(x,16),cy=SmpFloorDiv(y,16),cz=SmpFloorDiv(z,16);
            string key=SmpChunkCacheKey(cx,cy,cz);
            ExplorationSmpChunk previous=CachedExplorationSmpChunk(cx,cy,cz);
            try {
                // Use the actual incoming-chunk and confirmed-event handlers, not only mesh methods.
                if(previous==null) CacheExplorationSmpChunk(ExplorationSmpWorld.GenerateChunk(cx,cy,cz,null));
                var changed=ExplorationSmpWorld.GenerateChunk(cx,cy,cz,null);
                if(previous!=null) changed.Blocks=(int[])previous.Blocks.Clone();
                int at=ExplorationSmpWorld.Flatten(SmpPositiveMod(x,16),SmpPositiveMod(y,16),SmpPositiveMod(z,16));
                int before=changed.Blocks[at];
                changed.Blocks[at]=before==7?3:7;
                mesh.Update(x,y,z,SmpCollisionBlock);

                CacheExplorationSmpChunk(changed);mesh.Update(x,y,z,SmpCollisionBlock);

                if(mesh.LastBlockReads!=1 || SmpCollisionBlock(x,y,z)!=changed.Blocks[at])
                    throw new Exception("Live SMP chunk replacement did not refresh the cached mesh locally");
                smpBlockInbox.Clear();
                var response=new NativeServerResult {SmpProfileResponse=new Dictionary<string,object> {
                    {"blockEvent",new Dictionary<string,object> {
                        {"id","mesh-test:1"},{"sequence",1},{"x",x},{"y",y},{"z",z},
                        {"previousBlock",changed.Blocks[at]},{"blockId",before},{"ageMs",2001}
                    }}
                }};
                ApplySmpBlockFeedback(response);mesh.Update(x,y,z,SmpCollisionBlock);
                if(mesh.LastBlockReads!=1 || SmpCollisionBlock(x,y,z)!=before)
                    throw new Exception("Live confirmed block event left stale cached geometry");
                ApplySmpBlockFeedback(response);mesh.Update(x,y,z,SmpCollisionBlock);
                if(mesh.LastBlockReads!=0) throw new Exception("Replayed block event invalidated mesh again");
                CacheExplorationSmpChunk(changed);mesh.Update(x,y,z,SmpCollisionBlock);
                if(mesh.LastBlockReads!=0) throw new Exception("Unchanged chunk snapshot invalidated the mesh");
                int nx=cx*16-1,nz=z,ncx=cx-1;
                string neighborKey=SmpChunkCacheKey(ncx,cy,cz);
                ExplorationSmpChunk oldNeighbor=CachedExplorationSmpChunk(ncx,cy,cz);
                var temporary=ExplorationSmpWorld.GenerateChunk(ncx,cy,cz,null);
                int neighborAt=ExplorationSmpWorld.Flatten(15,SmpPositiveMod(y,16),SmpPositiveMod(nz,16));
                int predicted=temporary.Blocks[neighborAt];
                temporary.Blocks[neighborAt]=predicted==7?3:7;
                try {
                    CacheExplorationSmpChunk(temporary);mesh.Update(x,y,z,SmpCollisionBlock);
                    EvictExplorationSmpChunk(neighborKey);mesh.Update(x,y,z,SmpCollisionBlock);
                    if(mesh.LastBlockReads==0 || SmpCollisionBlock(nx,y,nz)!=predicted)
                        throw new Exception("Evicted chunk left stale terrain in the mesh ring");
                    SmpTerrainMeshTests.Verify(mesh,x,y,z,SmpCollisionBlock);
                } finally {if(oldNeighbor!=null) CacheExplorationSmpChunk(oldNeighbor);}
                Console.WriteLine("SMP production mesh: authoritative chunk replacement, confirmed edit, replay, unchanged snapshot and eviction invalidation PASS");

                using(var cpu=new GdiDeadSignalRenderer())
                using(var g=Graphics.FromImage(frame))
                {
                    renderer=cpu;
                    double cachedMs=0,fullMs=0;
                    long cachedReads=0,fullReads=0;
                    for(int n=0;n<16;n++) {
                        explorationSmpX=oldX+n;explorationSmpZ=oldZ;
                        explorationSmpYaw=0.8;explorationSmpPitch=-0.35;
                        UpdateExplorationSmpTarget();
                        smpChunkMeshes.Drain((int)Math.Floor(explorationSmpX),(int)Math.Floor(explorationSmpY),(int)Math.Floor(explorationSmpZ),ExplorationSmpWorld.GeneratorVersion,CachedExplorationSmpChunk);
                        var clock=Stopwatch.StartNew();
                        RenderSingleGameplayView(g,true);
                        double elapsed=clock.Elapsed.TotalMilliseconds;
                        SmpTerrainMeshTests.Verify(mesh,(int)Math.Floor(explorationSmpX),(int)Math.Floor(explorationSmpY),(int)Math.Floor(explorationSmpZ),SmpCollisionBlock);
                        if(n>=4) {cachedMs+=elapsed;cachedReads+=mesh.LastBlockReads;}
                        using(var expected=(Bitmap)frame.Clone()) {
                            mesh.Invalidate();clock.Restart();
                            RenderSingleGameplayView(g,true);
                            if(n>=4) {fullMs+=clock.Elapsed.TotalMilliseconds;fullReads+=mesh.LastBlockReads;}
                            int delta=CompareSmpFrames(expected,frame);
                            if(delta>frame.Width*frame.Height*0.002) {
                                expected.Save("outputs/diagnostics/smp_mesh_cached_failure.png",System.Drawing.Imaging.ImageFormat.Png);
                                frame.Save("outputs/diagnostics/smp_mesh_full_failure.png",System.Drawing.Imaging.ImageFormat.Png);
                                throw new Exception("Walking cached SMP frame differs from full remesh at "+n+": "+delta+" pixels");
                            }
                        }
                    }
                    if(cachedReads*10>=fullReads) throw new Exception("Production movement did not reuse cached blocks");
                    Console.WriteLine("SMP 16 walking production frames match full remesh; warm CPU render mean full="+
                        (fullMs/12).ToString("F2")+"ms / incremental="+(cachedMs/12).ToString("F2")+
                        "ms; queries="+fullReads+" / "+cachedReads+" (cached drawn first; not full-game FPS).");
                }
            }
            finally {
                if(previous!=null) CacheExplorationSmpChunk(previous);
                else explorationSmpChunkCache.Remove(key);
                explorationSmpX=oldX;explorationSmpY=oldY;explorationSmpZ=oldZ;
                explorationSmpYaw=oldYaw;explorationSmpPitch=oldPitch;renderer=oldRenderer;
                mesh.Invalidate();smpBlockInbox.Clear();smpChunkMeshes.Clear();
                if(wasReloading) weapon.Weapon.Reloading=true;
            }
        }
    }
}
