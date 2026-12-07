// The street-level graph the City Grid reasons on (V6 realmap.js REAL.G): nodes = OSM nodes, edges = street segments a robot
// may use (those with a robot walkway in RobotNet). Robots drive on the sidewalk-level RobotNet; the Grid only needs which
// street segment they are on and which comes next (RobotRoutes converts between the two).
// Units (V6 Conflict Prediction): real narrow passages — OSM narrow lanes / alleys / footways ≥ 12 m — fit one robot direction
// at a time.
using System;
using System.Collections.Generic;
using System.Numerics;
using STP.Core.Map;
using STP.Core.Nav;

namespace STP.Core.Grid
{
    public sealed class GridEdge { public string Id, Name, Unit; public long A, B; public float Len; public bool Narrow; }

    public sealed class GridUnit { public string Id, Label, Seg; public long A, B; public float Len; }

    /// <summary>One step of a street-level route: segment E travelled from node From to node To.</summary>
    public struct GridStep
    {
        public string E; public long From, To;
        public GridStep(string e, long from, long to) { E = e; From = from; To = to; }
        public GridStep Reversed => new GridStep(E, To, From);
    }

    public sealed class GridPath { public List<GridStep> Steps = new List<GridStep>(); public double Cost; }

    public sealed class GridGraph
    {
        public readonly Dictionary<long, Vector2> Nodes = new Dictionary<long, Vector2>();
        public readonly Dictionary<string, GridEdge> Edges = new Dictionary<string, GridEdge>();
        public readonly Dictionary<long, List<string>> Adj = new Dictionary<long, List<string>>();
        public readonly SortedDictionary<string, GridUnit> Units = new SortedDictionary<string, GridUnit>(StringComparer.Ordinal);
        public const float UnitMinLength = 12;   // [V6] narrow passages of at least 12 m are coordinated

        public static GridGraph FromRobotNet(CityMap map, WalkNetwork net)
        {
            var g = new GridGraph();
            foreach (var we in net.Edges)
            {
                if (we.Kind != EdgeKind.Along || g.Edges.ContainsKey(we.Seg)) continue;
                var s = map.Segments[we.Seg];
                var e = new GridEdge { Id = s.Id, A = s.A, B = s.B, Len = (float)s.Length, Narrow = s.Narrow, Name = !string.IsNullOrEmpty(s.NameEn) ? s.NameEn : !string.IsNullOrEmpty(s.Name) ? s.Name : s.Highway };
                g.Edges[e.Id] = e;
                foreach (var n in new[] { s.A, s.B }) { if (!g.Adj.ContainsKey(n)) g.Adj[n] = new List<string>(); g.Adj[n].Add(e.Id); g.Nodes[n] = map.Nodes[n].P; }
                if (s.Narrow && s.Length >= UnitMinLength)
                {
                    var u = new GridUnit { Id = "U" + s.Id, Seg = s.Id, A = s.A, B = s.B, Len = (float)s.Length, Label = "the narrow " + e.Name + " (" + Math.Round(s.Length) + " m, one robot at a time)" };
                    e.Unit = u.Id; g.Units[u.Id] = u;
                }
            }
            foreach (var l in g.Adj.Values) l.Sort(StringComparer.Ordinal);
            return g;
        }

        public long Other(GridEdge e, long n) => e.A == n ? e.B : e.A;

        /// <summary>Cheapest route a → b; cost(edge, from, to) = +inf to forbid an edge. Null if unreachable.</summary>
        public GridPath Path(long a, long b, Func<GridEdge, long, long, double> cost)
        {
            if (!Adj.ContainsKey(a) || !Adj.ContainsKey(b)) return null;
            if (a == b) return new GridPath();
            var dist = new Dictionary<long, double> { { a, 0 } }; var prev = new Dictionary<long, GridStep>();
            var pq = new SortedSet<(double d, long n)> { (0, a) };
            while (pq.Count > 0)
            {
                var cur = pq.Min; pq.Remove(cur);
                if (cur.n == b) break;
                foreach (var id in Adj[cur.n])
                {
                    var e = Edges[id]; long to = Other(e, cur.n); double c = cost(e, cur.n, to);
                    if (double.IsInfinity(c) || double.IsNaN(c)) continue;
                    double nd = cur.d + c, od;
                    if (dist.TryGetValue(to, out od)) { if (od <= nd) continue; pq.Remove((od, to)); }
                    dist[to] = nd; prev[to] = new GridStep(id, cur.n, to); pq.Add((nd, to));
                }
            }
            if (!dist.ContainsKey(b)) return null;
            var p = new GridPath { Cost = dist[b] };
            for (long x = b; x != a; x = prev[x].From) p.Steps.Add(prev[x]);
            p.Steps.Reverse();
            return p;
        }

        /// <summary>Nearest node with at least one edge, within maxD metres (or null).</summary>
        public long? Nearest(Vector2 q, float maxD)
        {
            long? best = null; float bd = maxD;
            foreach (var kv in Nodes) { float d = Vector2.Distance(kv.Value, q); if (d < bd) { bd = d; best = kv.Key; } }
            return best;
        }
    }
}
