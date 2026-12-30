using System;
using System.Collections.Generic;

namespace DeadSignalNative
{
    // UI-thread memoization of immutable generator metadata, never edited voxel state.
    internal sealed class SmpBiomeCache
    {
        internal const int Capacity=512;
        private readonly Dictionary<SmpChunkKey,string> values=new Dictionary<SmpChunkKey,string>();
        private readonly Queue<SmpChunkKey> order=new Queue<SmpChunkKey>();
        private int generator=-1;
        internal int Computations,Hits;
        internal string Get(int x,int y,int z)
        {
            if(generator!=ExplorationSmpWorld.GeneratorVersion) {
                values.Clear();order.Clear();generator=ExplorationSmpWorld.GeneratorVersion;
            }
            var key=new SmpChunkKey(x,y,z);
            string value;
            if(values.TryGetValue(key,out value)) {Hits++;return value;}
            value=ExplorationSmpWorld.BiomeForChunkLayer(x,y,z);
            if(values.Count==Capacity)values.Remove(order.Dequeue());
            values.Add(key,value);order.Enqueue(key);Computations++;
            return value;
        }
        internal static void SelfTest()
        {
            int original=ExplorationSmpWorld.GeneratorVersion;
            try {
                var cache=new SmpBiomeCache();
                foreach(int version in new[]{1,2,3,1}) {
                    ExplorationSmpWorld.SelectGenerator(version);
                    foreach(int x in new[]{-1874999,-2,0,1874999})foreach(int y in new[]{-128,-1,0,20}) {
                        string expected=ExplorationSmpWorld.BiomeForChunkLayer(x,y,0);
                        if(cache.Get(x,y,0)!=expected||cache.Get(x,y,0)!=expected)throw new Exception("SMP cached biome changed generator metadata");
                    }
                }
                for(int x=0;x<700;x++)cache.Get(x,0,0);
                if(cache.values.Count>Capacity||cache.order.Count>Capacity)throw new Exception("SMP biome cache grew without bounds");
                int before=cache.Computations;
                for(int i=0;i<10000;i++)cache.Get(699,0,0);
                if(cache.Computations!=before)throw new Exception("SMP repeated face queries regenerated biome noise");
                Console.WriteLine("SMP biome memoization: exact v1/v2/v3/border/underground metadata, generator switch, bounded eviction and 10000 zero-regeneration queries PASS");
            } finally {ExplorationSmpWorld.SelectGenerator(original);}
        }
    }
    internal sealed partial class GameForm
    {
        private SmpBiomeCache smpBiomeCache;
        private string SmpBiomeForChunkLayer(int x,int y,int z)
        {
            if(smpBiomeCache==null)smpBiomeCache=new SmpBiomeCache();
            return smpBiomeCache.Get(x,y,z);
        }
    }
}
