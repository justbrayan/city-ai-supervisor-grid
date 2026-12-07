// [UNITY CHANGE] Uniform spatial hash for neighbour queries (people, cars). Rebuilt once or twice per tick (cheap: one insert per
// item, cell lists are reused), so the per-agent loops "anyone near me?" look at a few cells instead of every agent on the map.
// Pure logic, no Unity types. Positions are read live by the caller, so a query radius only needs a small margin for how far
// an item can move within one tick after the grid was built.
using System;
using System.Collections.Generic;
using System.Numerics;

namespace STP.Core.Sim
{
    public sealed class SpatialGrid<T> where T : class
    {
        readonly float cell;
        readonly Func<T, Vector2> pos;
        readonly Dictionary<long, List<T>> cells = new Dictionary<long, List<T>>();
        readonly Stack<List<T>> spare = new Stack<List<T>>();

        public SpatialGrid(float cellSize, Func<T, Vector2> position) { cell = cellSize; pos = position; }

        static long Key(int x, int y) => ((long)x << 32) ^ (uint)y;
        int C(float v) => (int)Math.Floor(v / cell);

        public void Build(IEnumerable<T> items)
        {
            foreach (var l in cells.Values) { l.Clear(); spare.Push(l); }
            cells.Clear();
            foreach (var it in items)
            {
                var p = pos(it); long k = Key(C(p.X), C(p.Y)); List<T> l;
                if (!cells.TryGetValue(k, out l)) { l = spare.Count > 0 ? spare.Pop() : new List<T>(); cells[k] = l; }
                l.Add(it);
            }
        }

        /// <summary>Everything in the cells overlapping the circle (p, r) — a superset: callers still test the exact distance.</summary>
        public void Query(Vector2 p, float r, List<T> into)
        {
            into.Clear();
            int x0 = C(p.X - r), x1 = C(p.X + r), y0 = C(p.Y - r), y1 = C(p.Y + r);
            for (int x = x0; x <= x1; x++)
                for (int y = y0; y <= y1; y++) { List<T> l; if (cells.TryGetValue(Key(x, y), out l)) into.AddRange(l); }
        }
    }
}
