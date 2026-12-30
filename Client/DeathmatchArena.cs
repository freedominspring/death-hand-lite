using System;
using System.Collections.Generic;
using System.Drawing;

namespace DeadSignalNative
{
    // Built once per match with every arena gate open; never changes survival content.
    internal static class DeathmatchArena
    {
        internal static List<PointF> BuildSpawns(NativeContent content, double radius, bool freeForAll = false)
        {
            int w = content.MapW, h = content.MapH;
            bool[] clear = new bool[w * h];
            int origin = -1;
            double nearest = double.MaxValue;
            for (int y = 1; y < h - 1; y++)
            for (int x = 1; x < w - 1; x++)
            {
                int cell = y * w + x;
                clear[cell] = !GroundBlocked(content, x + 0.5, y + 0.5, radius);
                if (!clear[cell]) continue;
                double dx = x + 0.5 - content.PlayerStartX, dy = y + 0.5 - content.PlayerStartY;
                double distance = dx * dx + dy * dy;
                if (distance < nearest) { nearest = distance; origin = cell; }
            }
            if (origin < 0) throw new InvalidOperationException("Deathmatch arena has no safe floor.");

            bool[] reached = new bool[clear.Length];
            Queue<int> queue = new Queue<int>();
            reached[origin] = true;
            queue.Enqueue(origin);
            int[] dxs = { -1, 1, 0, 0 }, dys = { 0, 0, -1, 1 };
            while (queue.Count > 0)
            {
                int cell = queue.Dequeue(), x = cell % w, y = cell / w;
                for (int dir = 0; dir < 4; dir++)
                {
                    int nx = x + dxs[dir], ny = y + dys[dir];
                    if (nx < 1 || ny < 1 || nx >= w - 1 || ny >= h - 1) continue;
                    int next = ny * w + nx;
                    if (!clear[next] || reached[next]) continue;
                    if (GroundBlocked(content, x + 0.5 + dxs[dir] * 0.5, y + 0.5 + dys[dir] * 0.5, radius)) continue;
                    reached[next] = true;
                    queue.Enqueue(next);
                }
            }

            List<PointF> result = new List<PointF>();
            foreach (SpawnDef spawn in content.Spawns)
            {
                int x = (int)Math.Floor(spawn.X), y = (int)Math.Floor(spawn.Y);
                if (content.IsInside(x, y) && reached[y * w + x] && !GroundBlocked(content, spawn.X, spawn.Y, radius))
                    result.Add(new PointF((float)spawn.X, (float)spawn.Y));
            }
            if (content.HasAuthoredDeathmatchSpawns)
            {
                if (result.Count < 12) throw new InvalidOperationException(content.MapId + " is missing safe authored spawns.");
                // Keep the original twelve for team zones and objective selection. The FFA
                // pool is also exported for Android, so both use these exact floor cells.
                if (freeForAll)
                {
                    for (int y = 2; y < h - 2; y += 3)
                    for (int x = 2; x < w - 2; x += 3)
                    {
                        int k = y * w + x;
                        if (!reached[k]) continue;
                        int exits = 0;
                        foreach (int neighbor in new[] { k - 1, k + 1, k - w, k + w })
                            if (reached[neighbor]) exits++;
                        if (exits < 3 || GroundBlocked(content, x + .5, y + .5, .34)) continue;
                        var at = new PointF(x + .5f, y + .5f);
                        if (!result.Contains(at)) result.Add(at);
                    }
                }
                return result;
            }
            // A stable grid supplies dispersed starts beyond survival's doorway markers.
            for (int y = 1; y < h - 1; y++)
            for (int x = 1; x < w - 1; x++)
                if (reached[y * w + x] && x % 3 == 1 && y % 3 == 1)
                    result.Add(new PointF(x + 0.5f, y + 0.5f));
            if (result.Count == 0) result.Add(new PointF(origin % w + 0.5f, origin / w + 0.5f));
            return result;
        }

        internal static bool GroundBlocked(NativeContent content, double x, double y, double radius)
        {
            for (int yy = (int)Math.Floor(y - radius); yy <= (int)Math.Floor(y + radius); yy++)
            for (int xx = (int)Math.Floor(x - radius); xx <= (int)Math.Floor(x + radius); xx++)
                if (!content.IsInside(xx, yy) || content.BaseMap[xx, yy] > 0) return true;
            foreach (PropDef prop in content.Props)
            {
                PropVisualDef visual;
                if (!content.PropVisuals.TryGetValue(prop.Key, out visual) || visual.SolidRadius <= 0.0) continue;
                double dx = x - prop.X, dy = y - prop.Y, limit = radius + visual.SolidRadius * prop.Scale;
                if (dx * dx + dy * dy < limit * limit) return true;
            }
            return false;
        }

        internal static int SpawnRotation(int seed, int wave, int kills, int count)
        {
            return count <= 0 ? 0 : (int)(Math.Abs((long)seed * 17L + (long)wave * 3L + kills) % count);
        }

        internal static void SelfTest(NativeContent content, double radius)
        {
            List<PointF> candidates = BuildSpawns(content, radius);
            List<PointF> occupied = new List<PointF>();
            foreach (PointF point in candidates)
            {
                if (GroundBlocked(content, point.X, point.Y, radius))
                    throw new InvalidOperationException("Deathmatch spawn intersects map geometry.");
                bool separated = true;
                foreach (PointF other in occupied)
                {
                    double dx = point.X - other.X, dy = point.Y - other.Y;
                    if (dx * dx + dy * dy < 2.15 * 2.15) separated = false;
                }
                if (separated) occupied.Add(point);
            }
            if (occupied.Count < 12) throw new InvalidOperationException("Deathmatch arena cannot safely separate twelve starts.");
            foreach (int seed in new[] { int.MinValue, int.MaxValue, 0, -1, 7 })
            {
                int index = SpawnRotation(seed, 0, 12, candidates.Count);
                if (index < 0 || index >= candidates.Count) throw new InvalidOperationException("Spawn seed overflow.");
            }
            Console.WriteLine("Deathmatch " + content.MapId + ": " + candidates.Count + " connected spawn candidates; " + occupied.Count + " separated positions.");

            NativeContent isolated = new NativeContent();
            isolated.MapW = isolated.MapH = 10;
            isolated.BaseMap = new int[10, 10];
            isolated.PlayerStartX = isolated.PlayerStartY = 2.5;
            for (int i = 0; i < 10; i++) isolated.BaseMap[5, i] = 1;
            foreach (PointF point in BuildSpawns(isolated, radius))
                if (point.X >= 5.0) throw new InvalidOperationException("Spawn escaped into a disconnected region.");
        }
    }
}
