using System;
using System.Collections.Generic;
using System.Security.Cryptography;

namespace DeadSignalNative
{
    internal static class SmpTerrainV2Tests
    {
        internal static void Run(bool verifyGpu)
        {
            int previous=ExplorationSmpWorld.GeneratorVersion;
            try {
                ExplorationSmpWorld.SelectGenerator(2);
                int logs=0,leaves=0;
                using(var hash=SHA256.Create()) {
                    for(int i=-7;i<=7;i++) foreach(int y in new[]{-128,-30,-6,-1,0,1,2,20}) {
                        var chunk=ExplorationSmpWorld.GenerateChunk(i*17,y,i*11+3,null);
                        byte[] bytes=new byte[chunk.Blocks.Length];
                        for(int k=0;k<bytes.Length;k++) {bytes[k]=(byte)chunk.Blocks[k];if(bytes[k]==10)logs++;if(bytes[k]==14)leaves++;}
                        hash.TransformBlock(bytes,0,bytes.Length,bytes,0);
                    }
                    hash.TransformFinalBlock(new byte[0],0,0);
                    string actual=BitConverter.ToString(hash.Hash).Replace("-","").ToLowerInvariant();
                    if(actual!="7e2c8dbdc27de5c583cf09a90f045129e4b5e7dc6d19b417405d19abdc8a65f2")
                        throw new InvalidOperationException("v2 client/server golden mismatch: "+actual);
                }
                if(logs==0||leaves==0||!ExplorationSmpBlocks.IsValid(14)||SmpBlockFeedback.Material(14)!="soil")
                    throw new InvalidOperationException("Missing tree material integration.");
                SmpChunkMeshTests.Run();
                Console.WriteLine("SMP v2: 120 server-golden chunks and log/leaf integration PASS.");
                GameForm.RunSmpLivePathSelfTest(verifyGpu);
            } finally {ExplorationSmpWorld.SelectGenerator(previous);}
        }
    }
}
