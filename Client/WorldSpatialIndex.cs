using System;
using System.Collections.Generic;

namespace DeadSignalNative
{
    internal sealed class WorldSpatialIndex<T>
    {
        private readonly double cellSize;
        private readonly Dictionary<long, List<T>> cells;

        public WorldSpatialIndex(double cellSize)
        {
            this.cellSize = Math.Max(0.5, cellSize);
            cells = new Dictionary<long, List<T>>();
        }

        public void Clear()
        {
            cells.Clear();
        }

        public void Add(T item, double x, double y)
        {
            int cx = Cell(x);
            int cy = Cell(y);
            long key = Key(cx, cy);
            List<T> list;
            if (!cells.TryGetValue(key, out list))
            {
                list = new List<T>(4);
                cells[key] = list;
            }
            list.Add(item);
        }

        public List<T> Query(double x, double y, double radius, List<T> results)
        {
            results.Clear();
            int minX = Cell(x - radius);
            int maxX = Cell(x + radius);
            int minY = Cell(y - radius);
            int maxY = Cell(y + radius);
            for (int cy = minY; cy <= maxY; cy++)
            {
                for (int cx = minX; cx <= maxX; cx++)
                {
                    List<T> list;
                    if (!cells.TryGetValue(Key(cx, cy), out list)) continue;
                    results.AddRange(list);
                }
            }
            return results;
        }

        private int Cell(double value)
        {
            return (int)Math.Floor(value / cellSize);
        }

        private static long Key(int x, int y)
        {
            unchecked
            {
                return ((long)x << 32) ^ (uint)y;
            }
        }
    }
}
