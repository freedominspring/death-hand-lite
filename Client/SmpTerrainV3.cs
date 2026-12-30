using System;
using System.Collections.Generic;

namespace DeadSignalNative
{
    // Fresh-world integer rules. Keep exact parity with exploration_smp_terrain_v3.js.
    internal static class SmpTerrainV3
    {
        private const int Q = 4096;
        internal const int ColumnLimit = 8192, TreeLimit = 1024, BiomeLimit = 32768, SpawnRadius = 32, MaxSurface = 123;
        private sealed class Column
        {
            internal int Surface, Temperature, Moisture, Mountain, Top, Soil, Distance, Anomaly;
            internal Dictionary<int, int> Features;
            internal byte[] Ground;
        }
        private sealed class Tree { internal int X, Z, Ground, Trunk; }
        private sealed class Fifo<T>
        {
            internal readonly Dictionary<long, T> Values = new Dictionary<long, T>();
            private readonly Queue<long> order = new Queue<long>();
            private readonly int limit;
            internal Fifo(int limit) { this.limit = limit; }
            internal T Add(long key, T value)
            {
                if (Values.Count >= limit) Values.Remove(order.Dequeue());
                Values.Add(key, value); order.Enqueue(key); return value;
            }
        }
        [ThreadStatic] private static Fifo<Column> threadColumns;
        [ThreadStatic] private static Fifo<Tree> threadTrees;
        [ThreadStatic] private static Fifo<string> threadBiomes;
        [ThreadStatic] private static long columnBuilds, treeBuilds, biomeBuilds;
        private static Fifo<Column> Columns { get { return threadColumns ?? (threadColumns = new Fifo<Column>(ColumnLimit)); } }
        private static Fifo<Tree> Trees { get { return threadTrees ?? (threadTrees = new Fifo<Tree>(TreeLimit)); } }
        private static Fifo<string> Biomes { get { return threadBiomes ?? (threadBiomes = new Fifo<string>(BiomeLimit)); } }
        private static long Key(int x, int z) { return ((long)x << 32) ^ (uint)z; }
        private static int Div(int n, int d) { return (int)Math.Floor(n / (double)d); }
        private static uint Hash(int x, int z, int salt)
        {
            unchecked {
                uint h = (uint)x * 0x1f123bb5u ^ (uint)z * 0x5f356495u ^
                    (uint)salt * 0x6c8e9cf5u ^ 0x9e3779b9u;
                h = (h ^ (h >> 16)) * 0x7feb352du;
                h = (h ^ (h >> 15)) * 0x846ca68bu;
                return h ^ (h >> 16);
            }
        }
        private static int Mix(int a, int b, int t) { return (int)(((long)a * (Q - t) + (long)b * t) / Q); }
        private static int Smooth(int t) { return (int)((long)t * t * (3 * Q - 2 * t) / (Q * Q)); }
        private static int Ramp(int value, int low, int high)
        {
            if (value <= low) return 0;
            if (value >= high) return Q;
            return Smooth((value - low) * Q / (high - low));
        }
        private static int Noise(int x, int z, int scale, int salt)
        {
            int gx = Div(x, scale), gz = Div(z, scale);
            int dx = Smooth((x - gx * scale) * Q / scale), dz = Smooth((z - gz * scale) * Q / scale);
            return Mix(Mix((int)(Hash(gx, gz, salt) & 4095), (int)(Hash(gx + 1, gz, salt) & 4095), dx),
                Mix((int)(Hash(gx, gz + 1, salt) & 4095), (int)(Hash(gx + 1, gz + 1, salt) & 4095), dx), dz);
        }
        private static Column GetColumn(int x, int z)
        {
            long key = Key(x, z); Column c;
            if (Columns.Values.TryGetValue(key, out c)) return c;
            columnBuilds++;
            int distance = Math.Max(Math.Abs(x), Math.Abs(z)), climateBlend = Ramp(distance, 48, 192);
            int temperature = Mix(2130, Noise(x, z, 512, 101), climateBlend);
            int moisture = Mix(2780, Noise(x, z, 384, 103), climateBlend);
            int mountain = Ramp(Noise(x, z, 384, 401), 2300, 3500);
            int ridge = Q - Math.Abs(2 * Noise(x, z, 128, 403) - Q);
            int valley = Q - Math.Abs(2 * Noise(x, z, 256, 405) - Q), river = Ramp(valley, 3400, 4040);
            int natural = 22 * Q + Noise(x, z, 512, 411) * 18 + Noise(x, z, 128, 413) * 10 +
                Noise(x, z, 32, 415) * 3 + (int)((long)mountain * (18 * Q + ridge * 52) / Q);
            int elevation = natural - river * 8;
            int surface = Mix(32 * Q, elevation, Ramp(distance, 32, 128)) / Q;
            int anomaly = distance > 2048 ? Noise(x, z, 256, 123) : 0;
            int dry = Ramp(2300 - moisture, 300, 1300);
            int rock = Math.Max(mountain * 3 / 4, Math.Max(dry / 2, Ramp(1550 - temperature, 200, 1000) / 2));
            int patch = Noise(x, z, 12, 431), top = distance <= 32 ? 1 : patch < rock ? 3 : patch < dry ? 2 : 1;
            int soil = moisture > 2250 && dry < 1024 ? 6 : 2;
            return Columns.Add(key, new Column { Surface = surface, Temperature = temperature, Moisture = moisture,
                Mountain = mountain, Top = top, Soil = soil, Distance = distance, Anomaly = anomaly });
        }
        internal static int Height(int x, int z) { return GetColumn(x, z).Surface; }
        internal static string Biome(int cx, int cz)
        {
            long key = Key(cx, cz); string previous;
            if (Biomes.Values.TryGetValue(key, out previous)) return previous;
            biomeBuilds++;
            int x = cx * 16 + 8, z = cz * 16 + 8, distance = Math.Max(Math.Abs(x), Math.Abs(z));
            if (distance <= 96) return Biomes.Add(key, "peaceful_forest");
            // Metadata-only scans never construct or evict playable columns.
            int blend = Ramp(distance, 48, 192), temperature = Mix(2130, Noise(x, z, 512, 101), blend);
            if (distance > 2048 && Noise(x, z, 256, 123) > 3450)
                return Biomes.Add(key, temperature > 2300 ? "futurist_zone" : "alien_crashlands");
            if (temperature < 1250) return Biomes.Add(key, "snowy_highlands");
            if (temperature > 2450 && Mix(2780, Noise(x, z, 384, 103), blend) < 1700) return Biomes.Add(key, "desert_outpost");
            int river = Ramp(Q - Math.Abs(2 * Noise(x, z, 256, 405) - Q), 3400, 4040);
            if (river > 2600 && Ramp(Noise(x, z, 384, 401), 2300, 3500) < 1800) return Biomes.Add(key, "river_valley");
            int disturbance = Noise(x, z, 320, 121);
            return Biomes.Add(key, disturbance > 3050 ? "industrial_ruins" : disturbance > 2560 ? "zombie_apocalypse" :
                disturbance < 1050 ? "oppressed_germany" : "peaceful_forest");
        }
        internal static string BiomeLayer(int x, int y, int z) { return y < 0 ? "deep_dungeon" : Biome(x, z); }
        private static byte[] Geology(Column c, int x, int z)
        {
            if (c.Ground != null) return c.Ground;
            byte[] ground = new byte[c.Surface + 1];
            for (int y = 0; y < ground.Length; y++) ground[y] = 3;
            ground[c.Surface] = (byte)c.Top;
            for (int y = Math.Max(0, c.Surface - 3); y < c.Surface; y++) ground[y] = (byte)c.Soil;
            if (c.Distance > 64) {
                for (int tier = 0; tier < 2; tier++) {
                    int salt = 701 + tier * 40;
                    int channel = Math.Abs((Noise(x, z, 48, salt) * 3 + Noise(x, z, 24, salt + 1)) / 4 - Q / 2);
                    int width = 230 + Noise(x, z, 96, salt + 2) * 180 / Q;
                    if (channel >= width) continue;
                    int center = (tier == 0 ? 11 : 28) + Noise(x, z, 96, salt + 3) * (tier == 0 ? 14 : 26) / Q;
                    int radius = 2 + (width - channel) * 3 / width;
                    int roof = tier == 1 && c.Distance > 96 ? c.Surface : c.Surface - 4;
                    for (int y = Math.Max(4, center - radius); y <= Math.Min(roof, center + radius); y++) ground[y] = 0;
                }
            }
            // Reuse horizontal planes across each 8-block vertical band.
            int lower = Noise(x, z, 8, 901);
            for (int band = 0; band * 8 <= c.Surface - 4; band++) {
                int upper = Noise(x, z, 8, 901 + (band + 1) * 1013);
                for (int y = Math.Max(4, band * 8); y <= Math.Min(c.Surface - 4, band * 8 + 7); y++) {
                    if (ground[y] != 3) continue;
                    int vein = Mix(lower, upper, Smooth((y - band * 8) * 512));
                    if (c.Distance > 2048 && c.Anomaly > 3450 && y < 20 && vein > 3670) ground[y] = 8;
                    else if (y < 48 && vein < 650) ground[y] = 11;
                    else if (vein > 3250) ground[y] = 12;
                }
                lower = upper;
            }
            c.Ground = ground; return ground;
        }
        private static Tree GetTree(int ax, int az)
        {
            long key = Key(ax, az); Tree tree;
            if (Trees.Values.TryGetValue(key, out tree)) return tree;
            treeBuilds++;
            uint h = Hash(ax, az, 333);
            int x = ax * 12 + 3 + (int)(h % 6), z = az * 12 + 3 + (int)(Hash(ax, az, 334) % 6);
            Column c = GetColumn(x, z);
            double chance = Math.Max(0, Math.Min(72, (c.Moisture - 1000) / 30)) * (c.Temperature < 1100 ? 0.5 : 1.0);
            tree = null;
            if (h % 100 < chance && c.Distance > 35 && c.Mountain < 3000 &&
                Math.Abs(Height(x - 2, z) - c.Surface) <= 2 && Math.Abs(Height(x + 2, z) - c.Surface) <= 2 &&
                Math.Abs(Height(x, z - 2) - c.Surface) <= 2 && Math.Abs(Height(x, z + 2) - c.Surface) <= 2 &&
                Geology(c, x, z)[c.Surface] != 0) {
                tree = new Tree { X = x, Z = z, Ground = c.Surface, Trunk = 4 + (int)(Hash(ax, az, 335) % 3) };
            }
            return Trees.Add(key, tree);
        }
        private static Dictionary<int, int> Features(Column c, int x, int z)
        {
            if (c.Features != null) return c.Features;
            var values = new Dictionary<int, int>(); int gx = Div(x, 12), gz = Div(z, 12);
            if (c.Distance > 32)
                for (int az = gz - 1; az <= gz + 1; az++) for (int ax = gx - 1; ax <= gx + 1; ax++) {
                    Tree tree = GetTree(ax, az); if (tree == null) continue;
                    int dx = Math.Abs(x - tree.X), dz = Math.Abs(z - tree.Z);
                    if (dx > 2 || dz > 2) continue;
                    if (dx == 0 && dz == 0)
                        for (int y = tree.Ground + 1; y <= tree.Ground + tree.Trunk; y++) values[y] = 10;
                    for (int level = tree.Trunk - 1; level <= tree.Trunk + 2; level++) {
                        int radius = level == tree.Trunk + 2 ? 1 : 2, y = tree.Ground + level, previous;
                        if (dx * dx + dz * dz <= radius * radius + 1 &&
                            (!values.TryGetValue(y, out previous) || previous != 10)) values[y] = 14;
                    }
                }
            c.Features = values; return values;
        }
        internal static int Block(int x, int y, int z, string type)
        {
            if (y < 0) return ExplorationSmpWorld.LegacyBaseBlockForWorld(x, y, z, "deep_dungeon");
            Column c = GetColumn(x, z);
            if (y <= c.Surface) return Geology(c, x, z)[y];
            if (y > MaxSurface + 8) return 0;
            int value; return Features(c, x, z).TryGetValue(y, out value) ? value : 0;
        }
        // Visibility only: never changes generated cells. Unowned (placed)
        // leaf columns remain visible; any in-view owning trunk keeps its crown.
        internal static bool TreeAnchorInView(int x, int z, int minX, int maxX, int minZ, int maxZ)
        {
            int gx = Div(x, 12), gz = Div(z, 12), surface = Height(x, z);
            bool owned = false;
            for (int az = gz - 1; az <= gz + 1; az++) for (int ax = gx - 1; ax <= gx + 1; ax++) {
                Tree tree = GetTree(ax, az);
                if (tree == null) continue;
                int dx = Math.Abs(x - tree.X), dz = Math.Abs(z - tree.Z), distance = dx * dx + dz * dz;
                if (dx > 2 || dz > 2 || distance > 5 ||
                    tree.Ground + tree.Trunk + (distance <= 2 ? 2 : 1) <= surface) continue;
                owned = true;
                if (tree.X >= minX && tree.X <= maxX && tree.Z >= minZ && tree.Z <= maxZ) return true;
            }
            return !owned;
        }
        // Counts are per mesh thread; caches never share mutable column data.
        internal static long[] CacheStats() { return new long[] { Columns.Values.Count, Trees.Values.Count,
            columnBuilds, treeBuilds, Biomes.Values.Count, biomeBuilds }; }
    }
}

