using System;

namespace DeadSignalNative
{
    internal sealed class SmpMiningCharge
    {
        private int x, y, z, block;
        private double elapsed;
        internal double Progress { get; private set; }
        internal void Reset() { elapsed = 0; Progress = 0; block = 0; }
        internal void SetDuration(double seconds) { Progress = Math.Min(1, elapsed / Math.Max(0.1, seconds)); }
        internal bool Advance(bool held, int tx, int ty, int tz, int id, double seconds, double dt)
        {
            if (!held || id == 0 || id == 9) { Reset(); return false; }
            if (tx != x || ty != y || tz != z || id != block) { Reset(); x = tx; y = ty; z = tz; block = id; }
            elapsed += Math.Max(0, Math.Min(2.0, dt));
            SetDuration(seconds);
            return Progress >= 1;
        }
        internal static double Duration(int block, string tool = "")
        {
            // Advisory progress only; the server ticket supplies the actual duration.
            if ((block == 1 || block == 2 || block == 6) && tool == "tool_metal_shovel") return .18;
            if ((block == 10 || block == 13 || block == 31 || block == 34) && tool == "tool_axe") return .30;
            bool ore = block == 7 || block == 8 || block == 11 || block == 12;
            bool hard = ore || block == 3 || block == 4 || block == 5 || block == 33 ||
                block == 35 || block == 36 || block == 37 || block == 38;
            if (hard && tool == "tool_iron_pick") return ore ? .65 : block >= 20 ? .30 : .35;
            if (hard && tool == "tool_stone_pick") return ore ? .95 : block >= 20 ? .45 : .55;
            if (block == 1 || block == 2 || block == 6) return .50;
            if (block == 10 || block == 13) return .85;
            if (ore) return 1.50;
            return block >= 20 ? .65 : 1.10;
        }
        internal static void SelfTest()
        {
            var m = new SmpMiningCharge();
            for (int i = 0; i < 5; i++) if (m.Advance(true, 1, 2, 3, 2, .5, .05)) throw new Exception("Instant mining");
            m.Advance(true, 2, 2, 3, 2, .5, .05);
            if (m.Progress > .11) throw new Exception("Mining carried across targets");
            m.Advance(false, 2, 2, 3, 2, .5, .05);
            if (m.Progress != 0) throw new Exception("Released mining retained progress");
            bool done = false;
            for (int i = 0; i < 12; i++) done |= m.Advance(true, 2, 2, 3, 2, .5, .05);
            if (!done || m.Advance(true, 2, 2, 3, 9, .1, 1)) throw new Exception("Mining completion/bedrock");
            m.Reset();
            if (m.Advance(true, 0, 0, 0, 2, .5, .25) || !m.Advance(true, 0, 0, 0, 2, .5, .25)) throw new Exception("Slow-frame mining duration drift");
            foreach (int block in new[] { 1, 2, 6 })
                if (Duration(block, "tool_metal_shovel") != .18 || Duration(block, "tool_axe") != .5 ||
                    Duration(block, "tool_iron_pick") != .5 || Duration(block, "tool_stone_pick") != .5) throw new Exception("Soil affinity");
            foreach (int block in new[] { 10, 13 })
                if (Duration(block, "tool_axe") != .3 || Duration(block, "tool_metal_shovel") != .85 ||
                    Duration(block, "tool_iron_pick") != .85 || Duration(block, "tool_stone_pick") != .85) throw new Exception("Wood affinity");
            foreach (int block in new[] { 3, 4, 5 })
                if (Duration(block, "tool_iron_pick") != .35 || Duration(block, "tool_stone_pick") != .55 || Duration(block) != 1.1) throw new Exception("Hard block affinity");
            foreach (int block in new[] { 7, 8, 11, 12 })
                if (Duration(block, "tool_iron_pick") != .65 || Duration(block, "tool_stone_pick") != .95 || Duration(block) != 1.5) throw new Exception("Ore affinity");
            foreach (int block in new[] { 33, 35, 36, 37, 38 })
                if (Duration(block, "tool_iron_pick") != .3 || Duration(block, "tool_stone_pick") != .45 || Duration(block) != .65) throw new Exception("Hard utility affinity");
            foreach (int block in new[] { 31, 34 })
                if (Duration(block, "tool_axe") != .3 || Duration(block, "tool_iron_pick") != .65) throw new Exception("Wood utility affinity");
            if (Duration(20, "tool_iron_pick") != .65 || Duration(20, "tool_stone_pick") != .65) throw new Exception("Non-hard utility received pick bonus");
            m.Reset();
            m.Advance(true, 1, 2, 3, 3, 1.1, .2);
            m.SetDuration(.35);
            if (Math.Abs(m.Progress - .2 / .35) > .000001 ||
                !m.Advance(true, 1, 2, 3, 3, .35, .151)) throw new Exception("Begin reply restarted mining");
            m.SetDuration(.7);
            if (m.Progress >= 1 || !m.Advance(true, 1, 2, 3, 3, .7, .35)) throw new Exception("Server duration override ignored");
            foreach (int w in new[] { 640, 960, 1920 })
            foreach (int horizon in new[] { 80, 270, 450 }) {
                double projection = w / (2 * Math.Tan(.6));
                double pitch = SmpVoxelRaster.AimPitch(w, 540, horizon, 1.2);
                if (Math.Abs(horizon - Math.Tan(pitch) * projection - 270) > .00001) throw new Exception("Crosshair ray drift");
            }
            Console.WriteLine("SMP mining: material/tool predictions, authoritative duration without double wait, hold/reset/bedrock and slow frames PASS");
        }
    }
}
