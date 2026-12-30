using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;

namespace DeadSignalNative
{
    internal struct SmpChunkKey : IEquatable<SmpChunkKey>
    {
        internal int X,Y,Z;
        internal SmpChunkKey(int x,int y,int z) {X=x;Y=y;Z=z;}
        public bool Equals(SmpChunkKey b) {return X==b.X&&Y==b.Y&&Z==b.Z;}
        public override bool Equals(object b) {return b is SmpChunkKey&&Equals((SmpChunkKey)b);}
        public override int GetHashCode() {unchecked{return X*73856093 ^ Y*19349663 ^ Z*83492791;}}
        internal static int Div(int n) {return (int)Math.Floor(n/16.0);}
        internal static SmpChunkKey At(int x,int y,int z) {return new SmpChunkKey(Div(x),Div(y),Div(z));}
    }

    // Only immutable copies cross the worker boundary. Neither GL nor GameForm is
    // accessed there, and obsolete results cannot replace a newer world/edit.
    internal sealed class SmpChunkMeshes : IDisposable
    {
        internal const int ViewRadius=38, Capacity=256;
        internal sealed class Entry
        {
            internal SmpChunkKey Key;
            internal long Revision;
            internal bool Ready,Pending,Dirty=true;
            internal int[] Blocks;
            internal List<SmpTerrainMesh.Face> Faces=new List<SmpTerrainMesh.Face>();
        }
        internal sealed class Job
        {
            internal Entry Entry;
            internal long Revision,Epoch;
            internal int Generator;
            internal readonly Dictionary<SmpChunkKey,int[]> Blocks=new Dictionary<SmpChunkKey,int[]>();
            internal List<SmpTerrainMesh.Face> Faces;
            internal Exception Error;
        }
        private readonly Dictionary<SmpChunkKey,Entry> entries=new Dictionary<SmpChunkKey,Entry>();
        internal readonly List<Entry> Active=new List<Entry>();
        private readonly Queue<Job> queued=new Queue<Job>(),completed=new Queue<Job>();
        private readonly object gate=new object();
        private readonly AutoResetEvent wake=new AutoResetEvent(false);
        private Thread worker;
        private readonly Action<Job> beforeBuild;
        private bool stopped;
        private int outstanding,oldX=int.MinValue,oldY,oldZ;
        private long epoch=1,revision;
        internal int BuildCount,DiscardedResults;
        internal SmpChunkMeshes(Action<Job> beforeBuild=null) {this.beforeBuild=beforeBuild;}
        internal string Error="";
        internal int Count {get{return entries.Count;}}
        internal bool Ready {get {foreach(var e in Active)if(!e.Ready||e.Dirty)return false;return Active.Count>0;}}
        internal static readonly int[,] Neighbors={{0,0,0},{1,0,0},{-1,0,0},{0,1,0},{0,-1,0},{0,0,1},{0,0,-1}};

        internal void Clear()
        {
            epoch++;entries.Clear();Active.Clear();oldX=int.MinValue;Error="";
            lock(gate) {outstanding-=queued.Count;queued.Clear();}
        }
        internal void Invalidate(int x,int y,int z)
        {
            for(int i=0;i<7;i++) {
                Entry e;var key=new SmpChunkKey(x+Neighbors[i,0],y+Neighbors[i,1],z+Neighbors[i,2]);
                if(entries.TryGetValue(key,out e)) {e.Revision=++revision;e.Dirty=true;}
            }
        }
        internal bool Matches(ExplorationSmpChunk chunk)
        {
            Entry e;
            if(!entries.TryGetValue(new SmpChunkKey(chunk.X,chunk.Y,chunk.Z),out e)||!e.Ready||e.Dirty||e.Blocks==null||e.Blocks.Length!=chunk.Blocks.Length)return false;
            for(int i=0;i<e.Blocks.Length;i++)if(e.Blocks[i]!=chunk.Blocks[i])return false;
            return true;
        }
        private void Layout(int x,int y,int z)
        {
            if(x==oldX&&y==oldY&&z==oldZ)return;
            oldX=x;oldY=y;oldZ=z;
            int minX=Math.Max(-1874999,SmpChunkKey.Div(x-ViewRadius)),maxX=Math.Min(1874999,SmpChunkKey.Div(x+ViewRadius));
            int minY=Math.Max(-128,SmpChunkKey.Div(y-ViewRadius)),maxY=Math.Min(20,SmpChunkKey.Div(y+ViewRadius));
            int minZ=Math.Max(-1874999,SmpChunkKey.Div(z-ViewRadius)),maxZ=Math.Min(1874999,SmpChunkKey.Div(z+ViewRadius));
            var remove=new List<SmpChunkKey>();
            foreach(var p in entries)if(p.Key.X<minX||p.Key.X>maxX||p.Key.Y<minY||p.Key.Y>maxY||p.Key.Z<minZ||p.Key.Z>maxZ)remove.Add(p.Key);
            foreach(var key in remove)entries.Remove(key);
            Active.Clear();
            for(int cy=minY;cy<=maxY;cy++)for(int cz=minZ;cz<=maxZ;cz++)for(int cx=minX;cx<=maxX;cx++) {
                var key=new SmpChunkKey(cx,cy,cz);Entry e;
                if(!entries.TryGetValue(key,out e))entries.Add(key,e=new Entry{Key=key,Revision=++revision});
                Active.Add(e);
            }
            if(entries.Count>Capacity)throw new InvalidOperationException("SMP mesh cache exceeded its view bounds.");
            Active.Sort((a,b)=>Distance(a.Key,x,y,z).CompareTo(Distance(b.Key,x,y,z)));
        }
        private static long Distance(SmpChunkKey k,int x,int y,int z)
        {
            long dx=k.X*16L+8-x,dy=k.Y*16L+8-y,dz=k.Z*16L+8-z;return dx*dx+dy*dy+dz*dz;
        }
        internal void Update(int x,int y,int z,int generator,Func<int,int,int,ExplorationSmpChunk> cached)
        {
            if(stopped)return;
            Layout(x,y,z);
            lock(gate) while(completed.Count>0) {
                var job=completed.Dequeue();outstanding--;job.Entry.Pending=false;
                Entry current;
                if(job.Epoch!=epoch||job.Revision!=job.Entry.Revision||!entries.TryGetValue(job.Entry.Key,out current)||!ReferenceEquals(current,job.Entry)) {DiscardedResults++;continue;}
                if(job.Error!=null) {Error=job.Error.Message;continue;}
                job.Entry.Faces=job.Faces;job.Entry.Blocks=job.Blocks[job.Entry.Key];job.Entry.Ready=true;job.Entry.Dirty=false;BuildCount++;
            }
            if(worker==null) {worker=new Thread(Work);worker.IsBackground=true;worker.Name="SMP voxel mesher";worker.Start();}
            foreach(var e in Active) {
                lock(gate)if(outstanding>=4)break;
                if(!e.Dirty||e.Pending)continue;
                var job=new Job{Entry=e,Revision=e.Revision,Epoch=epoch,Generator=generator};
                for(int i=0;i<7;i++) {
                    var key=new SmpChunkKey(e.Key.X+Neighbors[i,0],e.Key.Y+Neighbors[i,1],e.Key.Z+Neighbors[i,2]);
                    var chunk=cached(key.X,key.Y,key.Z);
                    if(chunk!=null&&chunk.Blocks.Length==4096)job.Blocks[key]=(int[])chunk.Blocks.Clone();
                }
                e.Pending=true;
                lock(gate){queued.Enqueue(job);outstanding++;}
                wake.Set();
            }
        }
        internal void Drain(int x,int y,int z,int generator,Func<int,int,int,ExplorationSmpChunk> cached)
        {
            var time=Stopwatch.StartNew();
            do {Update(x,y,z,generator,cached);if(Error.Length>0)throw new Exception(Error);if(Ready)return;Thread.Sleep(1);}
            while(time.Elapsed.TotalSeconds<30);
            throw new Exception("SMP voxel worker did not complete the view.");
        }
        private void Work()
        {
            while(true) {
                Job job=null;
                lock(gate){if(stopped)return;if(queued.Count>0)job=queued.Dequeue();}
                if(job==null){wake.WaitOne();continue;}
                try {if(beforeBuild!=null)beforeBuild(job);job.Faces=Build(job);}catch(Exception e){job.Error=e;}
                lock(gate)completed.Enqueue(job);
            }
        }
        internal static int[] Generate(SmpChunkKey key,int generator)
        {
            var blocks=new int[4096];
            string biome=key.Y<0?"deep_dungeon":generator==3?SmpTerrainV3.Biome(key.X,key.Z):generator==2?SmpTerrainV2.Biome(key.X,key.Z):ExplorationSmpWorld.LegacyBiomeForChunk(key.X,key.Z);
            for(int y=0;y<16;y++)for(int z=0;z<16;z++)for(int x=0;x<16;x++) {
                int wx=key.X*16+x,wy=key.Y*16+y,wz=key.Z*16+z;
                blocks[(y*16+z)*16+x]=generator==3?SmpTerrainV3.Block(wx,wy,wz,biome):generator==2?SmpTerrainV2.Block(wx,wy,wz,biome):ExplorationSmpWorld.LegacyBaseBlockForWorld(wx,wy,wz,biome);
            }
            return blocks;
        }
        internal static List<SmpTerrainMesh.Face> Build(Job job)
        {
            var result=new List<SmpTerrainMesh.Face>();
            var key=job.Entry.Key;int[] center;
            if(!job.Blocks.TryGetValue(key,out center))job.Blocks[key]=center=Generate(key,job.Generator);
            bool empty=true;foreach(int b in center)if(b!=0){empty=false;break;}if(empty)return result;
            int[][] neighbor=new int[7][];neighbor[0]=center;
            for(int i=1;i<7;i++) {
                var k=new SmpChunkKey(key.X+Neighbors[i,0],key.Y+Neighbors[i,1],key.Z+Neighbors[i,2]);
                if(!job.Blocks.TryGetValue(k,out neighbor[i]))neighbor[i]=Generate(k,job.Generator);
            }
            for(int y=0;y<16;y++)for(int z=0;z<16;z++)for(int x=0;x<16;x++) {
                int id=center[(y*16+z)*16+x];if(id==0)continue;
                for(int side=1;side<7;side++) {
                    int nx=x+Neighbors[side,0],ny=y+Neighbors[side,1],nz=z+Neighbors[side,2];
                    int[] data=nx<0||nx>15||ny<0||ny>15||nz<0||nz>15?neighbor[side]:center;
                    if(data[(((ny+16)%16)*16+(nz+16)%16)*16+(nx+16)%16]!=0)continue;
                    int axis=side<=2?0:side<=4?1:2,sign=side%2==1?1:-1;
                    result.Add(Face(key.X*16+x,key.Y*16+y,key.Z*16+z,id,axis,sign));
                }
            }
            return result;
        }
        private static SmpTerrainMesh.Face Face(int x,int y,int z,int id,int axis,int sign)
        {
            return new SmpTerrainMesh.Face{X=x,Y=y,Z=z,Block=id,Axis=axis,Sign=sign};
        }
        internal static void WriteVertices(SmpTerrainMesh.Face face,double[] v)
        {
            int x=face.X,y=face.Y,z=face.Z,axis=face.Axis,sign=face.Sign;
            double h=(axis==0?x:axis==1?y:z)+(sign>0?1:0);
            if(axis==1) {v[0]=x;v[1]=h;v[2]=z;v[3]=x+1;v[4]=h;v[5]=z;v[6]=x+1;v[7]=h;v[8]=z+1;v[9]=x;v[10]=h;v[11]=z+1;}
            else if(axis==0) {v[0]=h;v[1]=y+1;v[2]=z;v[3]=h;v[4]=y+1;v[5]=z+1;v[6]=h;v[7]=y;v[8]=z+1;v[9]=h;v[10]=y;v[11]=z;}
            else {v[0]=x;v[1]=y+1;v[2]=h;v[3]=x+1;v[4]=y+1;v[5]=h;v[6]=x+1;v[7]=y;v[8]=h;v[9]=x;v[10]=y;v[11]=h;}
        }
        public void Dispose()
        {
            lock(gate){if(stopped)return;stopped=true;queued.Clear();}
            wake.Set();if(worker!=null)worker.Join();wake.Dispose();
            entries.Clear();Active.Clear();lock(gate)completed.Clear();
        }
    }
}
