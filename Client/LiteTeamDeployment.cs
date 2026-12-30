using System;
using System.Collections.Generic;
using System.Drawing;

namespace DeadSignalNative
{
    internal static class LiteTeamDeployment
    {
        private const int TeamSize = 6;
        private static readonly int[,] Offsets = { {0,0}, {1,0}, {-1,0}, {0,1}, {0,-1},
            {1,1}, {-1,1}, {1,-1}, {-1,-1}, {2,0}, {-2,0}, {0,2}, {0,-2},
            {2,1}, {-2,1}, {2,-1}, {-2,-1}, {1,2}, {-1,2}, {1,-2}, {-1,-2} };

        internal static PointF[][] Build(IList<PointF> starts, int width, int height,
            Func<PointF, bool> standing, Func<PointF, PointF, bool> visible)
        {
            var choices = new List<PointF[]>();
            foreach (PointF origin in starts)
            {
                if (!standing(origin)) continue;
                var slots = new List<PointF>(TeamSize);
                for (int i = 0; i < Offsets.GetLength(0) && slots.Count < TeamSize; i++)
                {
                    var at = new PointF(origin.X + .92f * Offsets[i, 0], origin.Y + .92f * Offsets[i, 1]);
                    bool clear = standing(at);
                    for (int step = 1; clear && step < 5; step++)
                        clear = standing(new PointF(origin.X + (at.X - origin.X) * step / 5f, origin.Y + (at.Y - origin.Y) * step / 5f));
                    if (clear) slots.Add(at);
                }
                if (slots.Count == TeamSize) choices.Add(slots.ToArray());
            }
            PointF[][] best = null;
            double bestScore = double.PositiveInfinity;
            foreach (PointF[] left in choices)
                foreach (PointF[] right in choices)
                {
                    PointF a = left[0], b = right[0];
                    if (a.X >= b.X || DistanceSq(a, b) < 12 * 12) continue;
                    double score = DistanceSq(a, new PointF(width * .20f, height * .5f)) +
                        DistanceSq(b, new PointF(width * .80f, height * .5f));
                    if (score >= bestScore) continue;
                    // Prefer starts with cover between the teams before considering proximity to the ideal sides.
                    bool exposed = false;
                    foreach (PointF l in left) {
                        foreach (PointF r in right) if (visible(l,r)) { exposed=true; break; }
                        if (exposed) break;
                    }
                    if (exposed) score += width * width + height * height;
                    if (score < bestScore) { bestScore = score; best = new[] { left, right }; }
                }
            return best;
        }

        private static double DistanceSq(PointF a, PointF b)
        {
            double x = a.X - b.X, y = a.Y - b.Y;
            return x * x + y * y;
        }

        internal static void SelfTest()
        {
            foreach (string map in LiteArenaPack.MapIds())
            {
                NativeContent content = NativeContent.Load(map);
                Func<PointF, bool> standing = p => !DeathmatchArena.GroundBlocked(content, p.X, p.Y, .23);
                Func<PointF, PointF, bool> visible = (a,b) => {
                    int steps = (int)Math.Ceiling(Math.Sqrt(DistanceSq(a, b)) * 5);
                    for (int n = 1; n < steps; n++)
                        if (!standing(new PointF(a.X + (b.X - a.X) * n / steps, a.Y + (b.Y - a.Y) * n / steps))) return false;
                    return true;
                };
                PointF[][] zones = Build(DeathmatchArena.BuildSpawns(content, .23), content.MapW, content.MapH, standing, visible);
                if (zones == null || DistanceSq(zones[0][0], zones[1][0]) < 144)
                    throw new InvalidOperationException(map + ": no separated team zones");
                foreach (PointF[] slots in zones)
                    for (int i = 0; i < slots.Length; i++)
                    {
                        if (!standing(slots[i]) || DistanceSq(slots[0], slots[i]) > 4.3)
                            throw new InvalidOperationException(map + ": unsafe squad slot");
                        for (int j = 0; j < i; j++)
                            if (DistanceSq(slots[i], slots[j]) < .64) throw new InvalidOperationException(map + ": overlapping squad slots");
                    }
                Console.WriteLine("Team deployment " + map + ": six clear slots per side.");
            }
        }
    }
}
