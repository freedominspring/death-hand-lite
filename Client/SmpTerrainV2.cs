using System;
using System.Collections.Generic;

namespace DeadSignalNative
{
    // Keep byte-for-byte generation agreement with Server/exploration_smp_terrain_v2.js.
    internal static class SmpTerrainV2
    {
        private sealed class Column { internal int Surface; internal readonly Dictionary<int,int> Features=new Dictionary<int,int>(); }
        [ThreadStatic] private static Dictionary<long,Column> threadColumns;
        [ThreadStatic] private static Queue<long> threadOrder;
        private static Dictionary<long,Column> columns { get {return threadColumns ?? (threadColumns=new Dictionary<long,Column>());} }
        private static Queue<long> order { get {return threadOrder ?? (threadOrder=new Queue<long>());} }
        private static long Noise(int x,int z,int salt) {
            unchecked {
                int h=17;h=h*31+x;h=h*31+z;h=h*31+salt;
                h^=h<<13;h^=(int)((uint)h>>17);h^=h<<5;return Math.Abs((long)h);
            }
        }
        private static int Div(int n,int d) {return (int)Math.Floor(n/(double)d);}
        internal static string Biome(int x,int z) {return ExplorationSmpWorld.LegacyBiomeForChunk(Div(x,6),Div(z,6));}
        private static int Interpolated(int x,int z,int scale,int amplitude,int salt) {
            int gx=Div(x,scale),gz=Div(z,scale),dx=x-gx*scale,dz=z-gz*scale;
            long a=Noise(gx,gz,salt)%amplitude,b=Noise(gx+1,gz,salt)%amplitude;
            long c=Noise(gx,gz+1,salt)%amplitude,d=Noise(gx+1,gz+1,salt)%amplitude;
            return (int)(((a*(scale-dx)+b*dx)*(scale-dz)+(c*(scale-dx)+d*dx)*dz)/(scale*scale));
        }
        internal static int Height(int x,int z) {return 22+Interpolated(x,z,64,17,171)+Interpolated(x,z,16,5,231);}
        private static Column GetColumn(int x,int z) {
            long key=((long)x<<32)^(uint)z;Column c;
            if(columns.TryGetValue(key,out c)) return c;
            c=new Column {Surface=Height(x,z)};int gx=Div(x,8),gz=Div(z,8);
            for(int az=gz-1;az<=gz+1;az++) for(int ax=gx-1;ax<=gx+1;ax++) {
                long h=Noise(ax,az,333);int tx=ax*8+1+(int)(h%6),tz=az*8+1+(int)(Noise(ax,az,334)%6);
                string type=Biome(Div(tx,16),Div(tz,16));
                int chance=type=="peaceful_forest"?55:type=="river_valley"?25:type=="snowy_highlands"?35:0;
                if(h%100>=chance||(Math.Abs(tx)<10&&Math.Abs(tz)<10)) continue;
                int dx=Math.Abs(x-tx),dz=Math.Abs(z-tz);if(dx>2||dz>2) continue;
                int ground=Height(tx,tz),trunk=4+(int)(h%3);
                if(dx==0&&dz==0) for(int y=ground+1;y<=ground+trunk;y++) c.Features[y]=10;
                for(int level=trunk-1;level<=trunk+2;level++) {
                    int radius=level==trunk+2?1:2;
                    if(dx*dx+dz*dz<=radius*radius+1&&!c.Features.ContainsKey(ground+level)) c.Features[ground+level]=14;
                }
            }
            if(columns.Count>=8192) columns.Remove(order.Dequeue());
            columns.Add(key,c);order.Enqueue(key);return c;
        }
        internal static int Block(int x,int y,int z,string type) {
            if(y<0) return ExplorationSmpWorld.LegacyBaseBlockForWorld(x,y,z,"deep_dungeon");
            var c=GetColumn(x,z);int surface=c.Surface;
            if(y>surface) {int value;return c.Features.TryGetValue(y,out value)?value:0;}
            if(y==surface) return type=="futurist_zone"?7:type=="oppressed_germany"?5:type=="zombie_apocalypse"||type=="industrial_ruins"?4:1;
            if(y>surface-4) return type=="peaceful_forest"?6:2;
            if(type=="futurist_zone"&&Noise(x,z,y)%97==0) return 8;
            if(Noise(x,z,y+1703)%83==0) return 11;
            if(Noise(x,z,y+1801)%61==0) return 12;
            return 3;
        }
    }
}
