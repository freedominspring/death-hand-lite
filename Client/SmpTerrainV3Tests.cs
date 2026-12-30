using System;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Threading;

namespace DeadSignalNative
{
    // Independent of generator selection/CLI wiring; parent can call Run().
    internal static class SmpTerrainV3Tests
    {
        private const string Expected = "f15e940da1143c457171c1b0524e423c3a57e7e6f9e841c675c76a5a6588b43c";
        private static void Check(bool valid, string message)
        {
            if (!valid) throw new InvalidOperationException("SMP v3: " + message);
        }
        private static void AddChunk(HashAlgorithm hash, int x, int y, int z)
        {
            string type = SmpTerrainV3.BiomeLayer(x, y, z);
            int surface = SmpTerrainV3.Height(x * 16 + 8, z * 16 + 8);
            byte[] metadata = Encoding.UTF8.GetBytes(string.Format(CultureInfo.InvariantCulture,
                "{0},{1},{2},{3},{4}\n", x, y, z, type, surface));
            hash.TransformBlock(metadata, 0, metadata.Length, metadata, 0);
            byte[] blocks = new byte[4096];
            for (int ly = 0; ly < 16; ly++) for (int lz = 0; lz < 16; lz++) for (int lx = 0; lx < 16; lx++) {
                int block = SmpTerrainV3.Block(x * 16 + lx, y * 16 + ly, z * 16 + lz, type);
                Check(block >= 0 && block <= 14, "unsupported generated material");
                blocks[(ly * 16 + lz) * 16 + lx] = (byte)block;
            }
            hash.TransformBlock(blocks, 0, blocks.Length, blocks, 0);
        }
        private static string Golden()
        {
            using (var hash = SHA256.Create()) {
                for (int i = -7; i <= 7; i++) foreach (int y in new[] { -128, -30, -6, -1, 0, 1, 2, 20 })
                    AddChunk(hash, i * 17, y, i * 11 + 3);
                foreach (int x in new[] { -1874999, -1874998, -1024, -33, -1, 0, 1, 33, 1024, 1874998, 1874999 })
                    foreach (int y in new[] { -128, -1, 0, 1, 2, 3, 5, 8, 20 }) AddChunk(hash, x, y, -x);
                hash.TransformFinalBlock(new byte[0], 0, 0);
                return BitConverter.ToString(hash.Hash).Replace("-", "").ToLowerInvariant();
            }
        }
        internal static void Run()
        {
            string golden = Golden();
            Check(golden == Expected, "219-chunk JS/C# block/biome/height golden mismatch: " + golden);
            for (int z = -32; z <= 32; z++) for (int x = -32; x <= 32; x++) {
                Check(SmpTerrainV3.Height(x, z) == 32, "starter plateau");
                for (int y = 0; y <= 32; y++) Check(SmpTerrainV3.Block(x, y, z, "") != 0, "starter support");
                for (int y = 33; y <= 44; y++) Check(SmpTerrainV3.Block(x, y, z, "") == 0, "starter clearance");
            }
            for (double z = -31.5; z <= 31.5; z += 1.5) for (double x = -31.5; x <= 31.5; x += 1.5)
                for (int bx = (int)Math.Floor(x - 0.7 + 1e-7); bx <= Math.Floor(x + 0.7 - 1e-7); bx++)
                    for (int bz = (int)Math.Floor(z - 0.7 + 1e-7); bz <= Math.Floor(z + 0.7 - 1e-7); bz++) {
                        Check(SmpTerrainV3.Block(bx, 32, bz, "") != 0, "full-footprint support");
                        Check(SmpTerrainV3.Block(bx, 33, bz, "") == 0 && SmpTerrainV3.Block(bx, 34, bz, "") == 0, "body clearance");
                    }
            foreach (int origin in new[] { -29999984, -1024, -64, 0, 64, 1024, 29999920 })
                for (int z = origin; z < origin + 64; z++) for (int x = origin; x < origin + 64; x++) {
                    int h = SmpTerrainV3.Height(x, z);
                    Check(Math.Abs(h - SmpTerrainV3.Height(x + 1, z)) <= 3 &&
                        Math.Abs(h - SmpTerrainV3.Height(x, z + 1)) <= 3, "jagged/seamed slope");
                    int actual = SmpTerrainV3.Block(x, h, z, "peaceful_forest");
                    Check(actual == SmpTerrainV3.Block(x, h, z, "futurist_zone"), "chunk-biome material seam");
                }
            for (int i = 0; i < 9000; i++) {
                int x = i * 19 - 90000, z = i * 7;
                SmpTerrainV3.Height(x, z);
                if (i % 4 == 0) SmpTerrainV3.Block(x, SmpTerrainV3.Height(x, z) + 1, z, "");
            }
            long[] bounded = SmpTerrainV3.CacheStats();
            Check(bounded[0] == SmpTerrainV3.ColumnLimit && bounded[1] == SmpTerrainV3.TreeLimit, "cache limits");
            Check(Golden() == Expected, "eviction changed terrain");
            long[] terrainBefore = SmpTerrainV3.CacheStats();
            for (int i = 0; i < 100000; i++) SmpTerrainV3.Biome(i % 1000 - 500, i / 1000 * 13 - 650);
            long[] terrainAfter = SmpTerrainV3.CacheStats();
            for (int i = 0; i < 4; i++) Check(terrainBefore[i] == terrainAfter[i], "metadata scan evicted playable geology");
            Check(terrainAfter[4] == SmpTerrainV3.BiomeLimit, "biome cache bound");
            Check(SmpTerrainV3.TreeAnchorInView(0, 0, 0, 0, 0, 0), "unowned placed leaves hidden");
            bool testedAnchor = false;
            for (int z = 40; z <= 96 && !testedAnchor; z++) for (int x = 40; x <= 96 && !testedAnchor; x++) {
                if (SmpTerrainV3.Block(x, SmpTerrainV3.Height(x, z) + 1, z, "") != 10) continue;
                Check(SmpTerrainV3.TreeAnchorInView(x + 2, z, x, x, z, z), "in-view trunk crown hidden");
                Check(!SmpTerrainV3.TreeAnchorInView(x + 2, z, x + 2, x + 2, z, z), "clipped unanchored crown shown");
                testedAnchor = true;
            }
            Check(testedAnchor, "missing anchor visibility fixture");
            for (int y = 0; y <= 50; y++) SmpTerrainV3.Block(91, y, 87, "");
            long[] before = SmpTerrainV3.CacheStats();
            for (int i = 0; i < 100; i++) for (int y = 0; y <= 50; y++) SmpTerrainV3.Block(91, y, 87, "");
            long[] after = SmpTerrainV3.CacheStats();
            for (int i = 0; i < before.Length; i++) Check(before[i] == after[i], "per-block cache rebuild");
            Exception workerError = null;
            var worker = new Thread(delegate() {
                try {
                    Check(SmpTerrainV3.CacheStats()[0] == 0, "mesh-thread cache isolation");
                    Check(Golden() == Expected, "mesh-thread generation parity");
                } catch (Exception error) { workerError = error; }
            });
            worker.Start(); worker.Join();
            if (workerError != null) throw workerError;
            Console.WriteLine("219 server-golden chunks incl negative/border metadata, full-footprint spawn, slopes/material seams, bounded warm caches and mesh-thread parity PASS.");
        }
    }
}

