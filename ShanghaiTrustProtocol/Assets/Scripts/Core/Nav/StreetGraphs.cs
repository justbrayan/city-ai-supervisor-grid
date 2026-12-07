// Street-level navigation graphs from the exported access rules (same geography, different access):
//   Car    — directed edges from car_graph (one-ways kept), turn restrictions checked during search.
//   Foot   — foot_graph edges, undirected.
//   Robot  — robot_graph edges whose walkway is wide enough for a robot (V6 rule), undirected.
// These answer "is the network connected / which streets may this mode use"; movement uses WalkNetwork (sidewalk level).
using System;
using System.Collections.Generic;
using STP.Core.Map;

namespace STP.Core.Nav
{
    public enum Mode { Car, Pedestrian, Robot, Bike }

    public sealed class StreetGraph
    {
        public readonly Mode Mode;
        public readonly Dictionary<long, List<(MapSegment seg, long to)>> Out = new Dictionary<long, List<(MapSegment, long)>>();
        readonly CityMap map;
        public StreetGraph(Mode mode, CityMap map) { Mode = mode; this.map = map; }

        public void AddEdge(MapSegment s, long from, long to)
        {
            List<(MapSegment, long)> l; if (!Out.TryGetValue(from, out l)) Out[from] = l = new List<(MapSegment, long)>();
            l.Add((s, to));
        }
        public int EdgeCount { get { int n = 0; foreach (var l in Out.Values) n += l.Count; return n; } }
        public bool Allows(string segId) { foreach (var l in Out.Values) foreach (var e in l) if (e.seg.Id == segId) return true; return false; }

        /// <summary>Shortest path (metres) as a list of (segment, from, to). Cars obey turn restrictions.</summary>
        public List<(MapSegment seg, long from, long to)> Path(long a, long b)
        {
            // state = (node, segment used to arrive) so turn restrictions can be checked
            var dist = new Dictionary<(long, string), double>(); var prev = new Dictionary<(long, string), ((long, string) st, MapSegment seg)>();
            var pq = new SortedSet<(double d, long n, string via)>();
            var s0 = (a, ""); dist[s0] = 0; pq.Add((0, a, ""));
            (long, string) goal = (0, null);
            while (pq.Count > 0)
            {
                var cur = pq.Min; pq.Remove(cur);
                var st = (cur.n, cur.via);
                if (cur.d > dist[st]) continue;
                if (cur.n == b) { goal = st; break; }
                List<(MapSegment, long)> l; if (!Out.TryGetValue(cur.n, out l)) continue;
                foreach (var (seg, to) in l)
                {
                    if (Mode == Mode.Car && cur.via != "" && Forbidden(map.Segments[cur.via].OsmWay, cur.n, seg.OsmWay)) continue;
                    var ns = (to, seg.Id); double nd = cur.d + seg.Length;
                    double od; if (dist.TryGetValue(ns, out od) && od <= nd) continue;
                    if (dist.ContainsKey(ns)) pq.Remove((od, to, seg.Id));
                    dist[ns] = nd; prev[ns] = (st, seg); pq.Add((nd, to, seg.Id));
                }
            }
            if (goal.Item2 == null) return null;
            var path = new List<(MapSegment, long, long)>();
            for (var x = goal; prev.ContainsKey(x); x = prev[x].st) path.Add((prev[x].seg, prev[x].st.Item1, x.Item1));
            path.Reverse();
            return path;
        }

        public bool Forbidden(long fromWay, long via, long toWay)
        {
            foreach (var t in map.TurnRestrictions)
            {
                if (t.ViaNode != via || t.FromWay != fromWay) continue;
                if (t.Kind.StartsWith("no_") && t.ToWay == toWay) return true;
                if (t.Kind.StartsWith("only_") && t.ToWay != toWay) return true;
            }
            return false;
        }

        /// <summary>Number of weakly connected components (ignoring direction).</summary>
        public int Components()
        {
            var und = new Dictionary<long, List<long>>();
            Action<long, long> add = (x, y) => { List<long> l; if (!und.TryGetValue(x, out l)) und[x] = l = new List<long>(); l.Add(y); };
            foreach (var kv in Out) foreach (var e in kv.Value) { add(kv.Key, e.to); add(e.to, kv.Key); }
            var seen = new HashSet<long>(); int c = 0;
            foreach (var n in und.Keys)
            {
                if (!seen.Add(n)) continue; c++;
                var st = new Stack<long>(); st.Push(n);
                while (st.Count > 0) foreach (var m in und[st.Pop()]) if (seen.Add(m)) st.Push(m);
            }
            return c;
        }
    }

    public static class StreetGraphs
    {
        public static StreetGraph Build(Mode mode, CityMap map, SimDims dims)
        {
            var g = new StreetGraph(mode, map);
            if (mode == Mode.Car)
                foreach (var kv in map.CarEdges) { var s = map.Segments[kv.Key]; if (kv.Value) g.AddEdge(s, s.A, s.B); else g.AddEdge(s, s.B, s.A); }
            else if (mode == Mode.Bike)
                // [UNITY CHANGE 2026-12-05] bicycles: carriageway streets only (they ride in the road or its bike lanes, never on
                // sidewalks or shared footways), never where OSM says bicycle=no; each direction as OSM allows bikes (bike_fwd /
                // bike_bwd from the converter, which reads oneway:bicycle), plus any direction a mapped / inferred lane runs.
                // Build after the bike lanes (Simulation does).
                foreach (var s in map.Segments.Values)
                {
                    if (!s.IsRoad || s.Shared || BikeNetwork.Prohibited(s)) continue;
                    bool f = s.BikeFwd || s.BikeLanes.Exists(l => l.Dir >= 0), b = s.BikeBwd || s.BikeLanes.Exists(l => l.Dir <= 0);
                    if (f) g.AddEdge(s, s.A, s.B); if (b) g.AddEdge(s, s.B, s.A);
                }
            else
                foreach (var s in map.Segments.Values)
                {
                    bool ok = mode == Mode.Pedestrian ? map.FootEdges.Contains(s.Id) : RobotAllowed(map, s, dims);
                    if (ok) { g.AddEdge(s, s.A, s.B); g.AddEdge(s, s.B, s.A); }
                }
            return g;
        }

        /// <summary>V6 rule: robots only on the exported robot graph, and only where the walkway fits a robot plus clearance.</summary>
        public static bool RobotAllowed(CityMap map, MapSegment s, SimDims dims) => map.RobotEdges.Contains(s.Id) && s.WalkwayW >= dims.MinRobotWalkway;
    }
}
