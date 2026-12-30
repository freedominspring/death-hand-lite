using System;
using System.Collections.Generic;

namespace DeadSignalNative
{
    // A bounded resident vertex pool; only indices change when visible order changes.
    internal sealed class SmpGpuMeshCache
    {
        internal const int Capacity=16384,FloatsPerFace=42;
        private struct Key : IEquatable<Key>
        {
            internal float A,B,C,D,E,F,G,H,I,J,K,L;
            internal int Material;
            internal Key(double[] v,int ox,int oy,int oz,int tile,int shade,int axis,bool selected)
            {
                A=(float)(v[0]-ox);B=(float)(v[1]-oy);C=(float)(v[2]-oz);
                D=(float)(v[3]-ox);E=(float)(v[4]-oy);F=(float)(v[5]-oz);
                G=(float)(v[6]-ox);H=(float)(v[7]-oy);I=(float)(v[8]-oz);
                J=(float)(v[9]-ox);K=(float)(v[10]-oy);L=(float)(v[11]-oz);
                Material=tile|(shade<<5)|(axis<<9)|(selected?1<<12:0);
            }
            public bool Equals(Key o) {return Material==o.Material&&A==o.A&&B==o.B&&C==o.C&&D==o.D&&E==o.E&&F==o.F&&G==o.G&&H==o.H&&I==o.I&&J==o.J&&K==o.K&&L==o.L;}
            internal bool Matches(double[] v,int ox,int oy,int oz,int material)
            {
                return Material==material&&A==(float)(v[0]-ox)&&B==(float)(v[1]-oy)&&C==(float)(v[2]-oz)
                    &&D==(float)(v[3]-ox)&&E==(float)(v[4]-oy)&&F==(float)(v[5]-oz)
                    &&G==(float)(v[6]-ox)&&H==(float)(v[7]-oy)&&I==(float)(v[8]-oz)
                    &&J==(float)(v[9]-ox)&&K==(float)(v[10]-oy)&&L==(float)(v[11]-oz);
            }
            public override bool Equals(object o) {return o is Key&&Equals((Key)o);}
            public override int GetHashCode() {unchecked {
                // Rotate high float-coordinate bits down; integer grids otherwise collide heavily.
                uint h=(uint)Material;
                h=((h<<5)|(h>>27))^(uint)A.GetHashCode();h=((h<<5)|(h>>27))^(uint)B.GetHashCode();
                h=((h<<5)|(h>>27))^(uint)C.GetHashCode();h=((h<<5)|(h>>27))^(uint)G.GetHashCode();
                h=((h<<5)|(h>>27))^(uint)H.GetHashCode();h=((h<<5)|(h>>27))^(uint)I.GetHashCode();
                return (int)(h^(h>>16));
            }}
        }
        private sealed class Entry {internal Key Key;internal int Slot;internal long Seen;}
        private readonly Dictionary<Key,Entry> entries=new Dictionary<Key,Entry>();
        private readonly Entry[] slots=new Entry[Capacity];
        internal readonly float[] Vertices=new float[Capacity*FloatsPerFace];
        internal readonly List<int> DirtySlots=new List<int>();
        internal int[] Indices=new int[4096];
        internal int IndexCount,OriginX,OriginY,OriginZ;
        internal bool IndicesDirty;
        private int next;
        private long serial;
        private bool anchored;
        internal int Count {get {return entries.Count;}}

        internal bool Prepare(List<SmpVoxelFaceProjection> faces,SmpCamera camera,double daylight,int tx,int ty,int tz,bool target)
        {
            DirtySlots.Clear();IndicesDirty=false;
            // Hysteresis avoids repeatedly flushing while walking across an origin boundary.
            if(!anchored||Math.Abs(camera.X-OriginX)>512||Math.Abs(camera.Y-OriginY)>512||Math.Abs(camera.Z-OriginZ)>512) {
                Clear();OriginX=(int)Math.Floor(camera.X/256)*256;
                OriginY=(int)Math.Floor(camera.Y/256)*256;OriginZ=(int)Math.Floor(camera.Z/256)*256;anchored=true;
            }
            if(faces.Count>Capacity) {Clear();return false;}
            long frame=++serial;
            int needed=faces.Count*6,at=0;
            if(Indices.Length<needed) {Array.Resize(ref Indices,Math.Min(Capacity*6,Math.Max(needed,Indices.Length*2)));IndicesDirty=true;}
            if(IndexCount!=needed) IndicesDirty=true;
            // Preserve the streaming renderer's reverse depth-list order, including overlaps.
            for(int i=faces.Count-1;i>=0;i--) {
                var face=faces[i];var v=face.WorldVertices;
                if(v==null||v.Length!=12) {Clear();return false;}
                int tile=SmpVoxelRaster.Tile(face.BlockId,face.Top);
                int shade=Math.Max(0,Math.Min(8,(int)Math.Round((face.Light*daylight-0.20)*10)));
                bool selected=target&&face.WorldX==tx&&face.WorldY==ty&&face.WorldZ==tz;
                int material=tile|(shade<<5)|(face.Axis<<9)|(selected?1<<12:0);
                // The prior ordered slot is usually still this face, especially while idle.
                Entry entry=at<IndexCount?slots[Indices[at]/6]:null;
                if(entry==null||!entry.Key.Matches(v,OriginX,OriginY,OriginZ,material)) {
                    var key=new Key(v,OriginX,OriginY,OriginZ,tile,shade,face.Axis,selected);
                    if(!entries.TryGetValue(key,out entry)) {
                        int tries=0;
                        while(slots[next]!=null&&slots[next].Seen==frame&&tries++<Capacity) next=(next+1)%Capacity;
                        if(tries>=Capacity) {Clear();return false;}
                        entry=slots[next];
                        if(entry==null) slots[next]=entry=new Entry {Slot=next};
                        else entries.Remove(entry.Key);
                        entry.Key=key;entries.Add(key,entry);DirtySlots.Add(next);
                        int cursor=next*FloatsPerFace;
                        for(int n=0;n<6;n++) {
                            int k=(n<3?n:n==3?0:n==4?2:3)*3;
                            Vertices[cursor++]=(float)(v[k]-OriginX);Vertices[cursor++]=(float)(v[k+1]-OriginY);Vertices[cursor++]=(float)(v[k+2]-OriginZ);
                            Vertices[cursor++]=tile;Vertices[cursor++]=shade;Vertices[cursor++]=face.Axis;Vertices[cursor++]=selected?1:0;
                        }
                        next=(next+1)%Capacity;
                    }
                }
                entry.Seen=frame;
                int index=entry.Slot*6;
                if(at>=IndexCount||Indices[at]!=index) {
                    IndicesDirty=true;
                    for(int n=0;n<6;n++) Indices[at+n]=index+n;
                }
                at+=6;
            }
            IndexCount=needed;DirtySlots.Sort();return true;
        }

        internal void Clear()
        {
            entries.Clear();Array.Clear(slots,0,slots.Length);next=0;
            DirtySlots.Clear();IndexCount=0;IndicesDirty=true;anchored=false;
        }

        internal static void SelfTest()
        {
            var hashes=new HashSet<int>();int hashSamples=0;
            for(int x=-38;x<=38;x++) for(int z=-38;z<=38;z++) for(int y=26;y<=34;y+=4) {
                var key=new Key(new double[]{x,y,z,x+1,y,z,x+1,y,z+1,x,y,z+1},0,0,0,3,8,1,false);
                hashes.Add(key.GetHashCode()&int.MaxValue);hashSamples++;
            }
            if(hashes.Count<hashSamples*.9) throw new Exception("Integer terrain grid hash distribution regressed");
            var cache=new SmpGpuMeshCache();var faces=new List<SmpVoxelFaceProjection>();
            Func<int,SmpVoxelFaceProjection> make=delegate(int x) {
                return new SmpVoxelFaceProjection(null,1,System.Drawing.Color.Gray,0,true,3,0,x,0,0) {
                    Light=1,Axis=1,WorldVertices=new double[]{x,1,0,x+1,1,0,x+1,1,1,x,1,1}
                };
            };
            var camera=new SmpCamera(0,2,0,0,0,200,320,180);
            faces.Add(make(0));faces.Add(make(17));faces.Add(make(-17));
            if(!cache.Prepare(faces,camera,1,0,0,0,false)||cache.DirtySlots.Count!=3) throw new Exception("GPU resident initial build");
            cache.Prepare(faces,camera,1,0,0,0,false);
            if(cache.DirtySlots.Count!=0||cache.IndicesDirty) throw new Exception("Stationary GPU geometry changed");
            faces.Reverse();cache.Prepare(faces,camera,1,0,0,0,false);
            if(cache.DirtySlots.Count!=0||!cache.IndicesDirty) throw new Exception("Draw-order change repacked GPU geometry");
            camera=new SmpCamera(.2,2,.2,.5,.1,200,320,180);cache.Prepare(faces,camera,1,0,0,0,false);
            if(cache.DirtySlots.Count!=0) throw new Exception("Camera move repacked GPU geometry");
            cache.Prepare(faces,new SmpCamera(-.2,2,-.2,.5,.1,200,320,180),1,0,0,0,false);
            if(cache.DirtySlots.Count!=0) throw new Exception("Origin boundary jitter flushed resident geometry");
            cache.Prepare(faces,camera,1,0,0,0,true);
            if(cache.DirtySlots.Count!=1) throw new Exception("Selection repacked unrelated faces");
            faces[0].BlockId=5;cache.Prepare(faces,camera,1,0,0,0,true);
            if(cache.DirtySlots.Count!=1) throw new Exception("Material edit invalidation");
            faces[0].WorldVertices[1]+=1;cache.Prepare(faces,camera,1,0,0,0,true);
            if(cache.DirtySlots.Count!=1) throw new Exception("Geometry edit invalidation");
            cache.Prepare(faces,camera,.55,0,0,0,true);
            if(cache.DirtySlots.Count!=3) throw new Exception("Day/night invalidation");
            faces.RemoveAt(0);cache.Prepare(faces,camera,.55,0,0,0,true);
            if(cache.IndexCount!=12) throw new Exception("Removed GPU face survived");
            for(int i=0;i<Capacity+100;i++) {
                faces.Clear();faces.Add(make(i));cache.Prepare(faces,camera,1,0,0,0,false);
                if(cache.Count>Capacity) throw new Exception("GPU cache unbounded");
            }
            faces.Clear();
            for(int i=0;i<Capacity;i++) faces.Add(make(i));
            if(!cache.Prepare(faces,camera,1,0,0,0,false)||cache.IndexCount!=Capacity*6)
                throw new Exception("Full resident pool lost geometry");
            for(int i=0;i<Capacity;i++) for(int n=0;n<6;n++) {
                int index=cache.Indices[i*6+n];
                int corner=n<3?n:n==3?0:n==4?2:3;
                float expected=Capacity-1-i+(corner==1||corner==2?1:0);
                if(cache.Vertices[index*7]!=expected) throw new Exception("Resident eviction overwrote a live face");
            }
            faces.Add(make(Capacity));
            if(cache.Prepare(faces,camera,1,0,0,0,false)||cache.Count!=0)
                throw new Exception("Oversized geometry did not request full streaming fallback");
            camera=new SmpCamera(-29999000.2,2,-29999000.2,0,0,200,320,180);
            faces.Clear();faces.Add(make(-29999000));cache.Prepare(faces,camera,1,0,0,0,false);
            if(cache.Count!=1||cache.DirtySlots.Count!=1) throw new Exception("GPU world-origin rebase failed");
            faces.Clear();cache.Prepare(faces,camera,1,0,0,0,false);
            if(cache.IndexCount!=0) throw new Exception("Empty GPU terrain retained draw indices");
            Console.WriteLine("SMP resident GPU pool: stationary/moving camera, ordered indices, targeted edits, selection/day-night, full-capacity eviction/fallback and large-coordinate rebase PASS");
        }
    }
}
