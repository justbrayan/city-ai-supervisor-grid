// Sidewalk-level network for pedestrians and robots, derived from the street geometry (no hand drawing):
//   • Along   — one walkway per side of a street (offset from the centreline by carriageway/2 + sidewalk/2), or the
//               centre of a shared way. Sidewalks stop short of junctions (setback) so crossings sit outside the junction box.
//   • Corner  — around a street corner, between the sidewalks of two neighbouring streets (no road crossed).
//   • Crossing— across one arm of a junction (a zebra). At a mapped traffic-signal node it follows that arm's signal.
// Robots: only robot-allowed streets, and on a two-sided street only the sidewalk on their right (V6 keep-right rule).
using System;
using System.Linq;
using System.Collections.Generic;
using System.Numerics;
using STP.Core.Map;

namespace STP.Core.Nav
{
    public enum EdgeKind { Along, Corner, Crossing }

    public sealed class WalkPlace { public int Id; public string Seg; public long Node; public int Side; public Vector2 P; }

    public sealed class WalkEdge
    {
        public int Id, From, To;
        public EdgeKind Kind;
        public List<Vector2> Pts;
        public float Length;
        public string Seg;          // street segment (Along: the street walked along; Crossing: the arm crossed)
        public long Node;           // junction node (Corner / Crossing)
        public bool Signalised;     // crossing at a mapped traffic-signal node, of a road with car traffic
        public float Width;         // usable width (m) for passing
        public int Twin = -1;       // reverse edge (undirected pairs)
        public float Cost = 1;      // route-cost factor (robots: 3 on the left-hand sidewalk, so they keep right unless turning back)
    }

    public sealed class WalkNetwork
    {
        public readonly Mode Mode;
        public readonly List<WalkPlace> Places = new List<WalkPlace>();
        public readonly List<WalkEdge> Edges = new List<WalkEdge>();
        public readonly List<List<int>> Out = new List<List<int>>();
        public readonly Dictionary<string, float[]> Setback = new Dictionary<string, float[]>();   // seg → [at A, at B]
        readonly Dictionary<(string, long, int), int> placeOf = new Dictionary<(string, long, int), int>();
        public const float CrossingWidth = 3f;   // [ASSUMPTION] zebra width
        /// <summary>[UNITY CHANGE] Zebras left out because another zebra already serves the same crossing (node, crossed segment).</summary>
        public HashSet<(long node, string seg)> Suppressed = new HashSet<(long, string)>();

        public WalkNetwork(Mode mode) { Mode = mode; }

        public static WalkNetwork Build(Mode mode, CityMap map, SimConfig cfg, Func<MapSegment, bool> allowed)
        {
            var w = new WalkNetwork(mode);
            // setbacks: at a junction (3+ streets) each walkway ends outside the other streets' sidewalks
            foreach (var s in map.Segments.Values)
            {
                var sb = new float[2];
                for (int e = 0; e < 2; e++)
                {
                    var n = map.Nodes[e == 0 ? s.A : s.B];
                    if (n.Segments.Count < 3) continue;
                    double m = 0; foreach (var o in n.Segments) if (o != s) m = Math.Max(m, o.SidewalkOffset + o.WalkwayW / 2);
                    float cap = (float)(s.Length * cfg.MaxSetbackShare);
                    sb[e] = AcuteSetback(s, n, (float)Math.Min(m, cap), cap);
                }
                w.Setback[s.Id] = sb;
            }
            // Along edges
            foreach (var s in map.Segments.Values)
            {
                if (!allowed(s)) continue;
                var sb = w.Setback[s.Id]; float L = Polyline.Length(s.Points);
                var core = Polyline.Sub(s.Points, sb[0], Math.Max(sb[0] + 0.1f, L - sb[1]));
                float width = (float)s.WalkwayW;
                if (s.Shared)
                {
                    if (Math.Abs(s.SharedOffset) > 0.01) core = Polyline.Offset(core, (float)s.SharedOffset);   // band kept between the mapped buildings
                    int pa = w.Place(s, s.A, 0, core[0]), pb = w.Place(s, s.B, 0, core[core.Count - 1]);
                    w.AddPair(pa, pb, EdgeKind.Along, core, s.Id, 0, false, width, true, true);
                }
                else
                {
                    foreach (int side in new[] { +1, -1 })
                    {
                        double off, wd;
                        if (mode == Mode.Robot) { wd = s.SideW(side); off = s.SideOffset(side); if (wd < cfg.Dims.MinRobotWalkway) continue; }   // too narrow beside the buildings for a robot
                        else s.PersonSide(side, cfg.MinPersonWalkway, out off, out wd);
                        width = (float)wd;
                        var line = Polyline.Offset(core, side * (float)off);
                        int pa = w.Place(s, s.A, side, line[0]), pb = w.Place(s, s.B, side, line[line.Count - 1]);
                        // [UNITY CHANGE] no sidewalk along this kerb (BuildingClearance.Fit level 7: the road meets the buildings). Its corner
                        // ends stay, so the zebras and corners at each end still connect, but nobody walks along it.
                        if (side == s.NoWalkSide) continue;
                        // keep right: travelling a→b the right-hand sidewalk is side −1; travelling b→a it is side +1.
                        // The other direction stays possible at 3× cost (a robot turning back keeps to its sidewalk, as in V6).
                        w.AddPair(pa, pb, EdgeKind.Along, line, s.Id, 0, false, width, true, true);
                        if (mode == Mode.Robot) { var ab = w.Edges[w.Edges.Count - 2]; var ba = w.Edges[w.Edges.Count - 1]; if (side == -1) ba.Cost = 3; else ab.Cost = 3; }
                    }
                }
            }
            // Junction edges: corners between neighbouring streets, crossings across each arm
            w.Suppressed = DuplicateCrossings(map, cfg, w.Setback);
            foreach (var n in map.Nodes.Values)
            {
                var arms = new List<(MapSegment s, float ang)>();
                foreach (var s in n.Segments) if (allowed(s)) { var d = OutDir(s, n.Id); arms.Add((s, (float)Math.Atan2(d.Y, d.X))); }
                if (arms.Count == 0) continue;
                arms.Sort((x, y) => x.ang.CompareTo(y.ang));   // counter-clockwise order
                for (int k = 0; k < arms.Count; k++)
                {
                    var s = arms[k].s;
                    int L = w.SidePlace(s, n.Id, true), R = w.SidePlace(s, n.Id, false);
                    if (arms.Count > 1)
                    {
                        var nx = arms[(k + 1) % arms.Count].s;
                        int R2 = w.SidePlace(nx, n.Id, false);
                        if (L >= 0 && R2 >= 0 && L != R2 && !(arms.Count == 2 && k == 1 && Same(w, L, R2)))
                        {
                            var cp = CornerPath(map, w.Places[L].P, OutDir(s, n.Id), w.Places[R2].P, OutDir(nx, n.Id), n.P);
                            if (cp != null) w.AddPair(L, R2, EdgeKind.Corner, cp, s.Id + "|" + nx.Id, n.Id, false, CornerWidth(map, cp, (float)Math.Min(s.WalkwayW, nx.WalkwayW)), true, true);
                        }
                    }
                    if (!s.Shared && L >= 0 && R >= 0 && (n.Segments.Count != 2 || (n.Crossing && s.IsRoad && k == 0)) && !w.Suppressed.Contains((n.Id, s.Id)))   // zebra across this arm at junctions and street ends, and mid-block where OSM maps a crossing [Mapped]
                    {
                        bool sig = n.Signal && s.IsRoad;
                        w.AddPair(L, R, EdgeKind.Crossing, new List<Vector2> { w.Places[L].P, w.Places[R].P }, s.Id, n.Id, sig, CrossingWidth, true, true);
                    }
                }
            }
            return w;
        }

        /// <summary>[UNITY CHANGE] Duplicate zebras. OSM splits one junction into several nodes (twin signal nodes of a dual
        /// carriageway, short links, a footpath joining next to a junction), and a zebra was added across every arm at every node,
        /// so one crossing could get two or three parallel zebras a few metres apart. Two candidate zebras are the same crossing
        /// when they are parallel (within 20°), less than SimDims.CrossingDuplicateGap apart along the road, overlap across it, and
        /// no other car road lies between them (zebras on different arms of a real junction always have the side street between
        /// them, so they stay). One is kept per crossing: one that robots can reach too (both sidewalks wide enough) first, then signalised, then a mapped crossing node, then the busier node, then
        /// the lower node id. Computed from the map alone, so the pedestrian and robot networks keep the same zebras.</summary>
        public static HashSet<(long, string)> DuplicateCrossings(CityMap map, SimConfig cfg, Dictionary<string, float[]> setback)
        {
            var cand = new List<(MapNode n, MapSegment s, Vector2 m, Vector2 u, float h, int pri)>();
            foreach (var n in map.Nodes.Values)
            {
                var arms = n.Segments.OrderBy(sg => { var d = OutDir(sg, n.Id); return Math.Atan2(d.Y, d.X); }).ToList();
                for (int k = 0; k < arms.Count; k++)
                {
                    var s = arms[k];
                    if (s.Shared || !(n.Segments.Count != 2 || (n.Crossing && s.IsRoad && k == 0))) continue;
                    float L = Polyline.Length(s.Points), t = s.A == n.Id ? setback[s.Id][0] : L - setback[s.Id][1]; Vector2 dir;
                    var m = Polyline.At(s.Points, Math.Max(0, Math.Min(L, t)), out dir);
                    bool robotOk = s.SideW(+1) >= cfg.Dims.MinRobotWalkway && s.SideW(-1) >= cfg.Dims.MinRobotWalkway;   // both kerbs reachable by robots too
                    int pri = (robotOk ? 8 : 0) + (n.Signal && s.IsRoad ? 4 : 0) + (n.Crossing ? 2 : 0);
                    cand.Add((n, s, m, Polyline.Left(dir), (float)(s.CarriagewayW / 2 + Math.Abs(s.CarOffset) + s.SidewalkW), pri * 100 + Math.Min(99, n.Segments.Count)));
                }
            }
            cand.Sort((x, y) => x.pri != y.pri ? y.pri.CompareTo(x.pri) : x.n.Id != y.n.Id ? x.n.Id.CompareTo(y.n.Id) : string.CompareOrdinal(x.s.Id, y.s.Id));
            var roads = map.Segments.Values.Where(o => o.IsRoad && !o.Shared).ToList();
            var kept = new List<int>(); var off = new HashSet<(long, string)>();
            for (int i = 0; i < cand.Count; i++)
            {
                var c = cand[i]; bool dup = false;
                foreach (int j in kept)
                {
                    var o = cand[j]; if (Math.Abs(Vector2.Dot(c.u, o.u)) < 0.94f) continue;
                    var d = o.m - c.m; float along = Math.Abs(Vector2.Dot(d, Polyline.Left(c.u))), across = Math.Abs(Vector2.Dot(d, c.u));
                    if (along >= cfg.Dims.CrossingDuplicateGap || across >= Math.Max(c.h, o.h)) continue;
                    if (RoadBetween(roads, c.m, o.m, c.s, o.s)) continue;   // a side street between them: two arms of one junction
                    dup = true; break;
                }
                if (dup) off.Add((c.n.Id, c.s.Id)); else kept.Add(i);
            }
            return off;
        }

        /// <summary>Some car road other than the crossed one(s) lies on the line between two zebra centres (ends excluded).</summary>
        static bool RoadBetween(List<MapSegment> roads, Vector2 a, Vector2 b, MapSegment sa, MapSegment sb)
        {
            float len = Vector2.Distance(a, b); if (len < CrossingWidth) return false;
            for (float t = CrossingWidth / 2; t <= len - CrossingWidth / 2; t += 0.5f)
            {
                var p = a + (b - a) * (t / len);
                foreach (var o in roads)
                {
                    if (o == sa || o == sb || o.OsmWay == sa.OsmWay || o.OsmWay == sb.OsmWay) continue;
                    if (o.CarLateral(p) < o.CarriagewayW / 2) return true;
                }
            }
            return false;
        }

        /// <summary>[UNITY CHANGE 2026-12-02] The setback above measures the other streets straight across, which only holds near
        /// right angles. Where a street meets another at a sharp angle (West Nanjing Rd / Wujiang Rd, 36°), the zebra ends and the
        /// corner walk landed inside the other street's carriageway, so cars, robots and people stopped for each other there.
        /// Move the zebra back along this street until both kerbs and both sidewalk centres are clear of every other road's
        /// carriageway (+0.3 m). Junctions where it was already clear keep their setback unchanged.</summary>
        static float AcuteSetback(MapSegment s, MapNode n, float t, float cap)
        {
            float L = Polyline.Length(s.Points); bool atA = s.A == n.Id;
            var others = n.Segments.Where(o => o != s && o.IsRoad && !o.Shared).ToList(); if (others.Count == 0 || s.Shared) return t;
            var offs = new[] { (float)s.Kerb(+1) + 0.3f, -(float)s.Kerb(-1) - 0.3f, (float)s.SideOffset(+1), -(float)s.SideOffset(-1) };   // signed: kerbs and sidewalk centres on both sides
            for (; t < cap; t += 0.5f)
            {
                Vector2 d; var c = Polyline.At(s.Points, atA ? t : L - t, out d); var nn = Polyline.Left(d);
                bool clear = true;
                foreach (var o in others)
                {
                    float half = (float)o.CarriagewayW / 2 + 0.3f;
                    foreach (var q in offs)
                        if (o.CarLateral(c + nn * q) < half) { clear = false; break; }
                    if (!clear) break;
                }
                if (clear) return t;
            }
            return Math.Min(t, cap);
        }

        /// <summary>Corner between two sidewalk ends: straight when that stays clear of the mapped buildings, otherwise via the
        /// point where the two sidewalk lines meet (the street corner), so the walk goes round a building corner, not through it.</summary>
        static List<Vector2> CornerPath(CityMap map, Vector2 a, Vector2 da, Vector2 b, Vector2 db, Vector2 node)
        {
            var straight = new List<Vector2> { a, b };
            if (!HitsBuilding(map, a, b)) return straight;
            float den = da.X * db.Y - da.Y * db.X;
            if (Math.Abs(den) > 1e-4f)
            {
                var w0 = b - a; float t = (w0.X * db.Y - w0.Y * db.X) / den; var x = a + da * t;
                if (Vector2.Distance(x, node) < 25 && !HitsBuilding(map, a, x) && !HitsBuilding(map, x, b)) return new List<Vector2> { a, x, b };
            }
            foreach (var via in new[] { node, (a + b) / 2 * 0.5f + node * 0.5f })   // last resort: closer to the junction (the carriageway corner)
                if (!HitsBuilding(map, a, via) && !HitsBuilding(map, via, b)) return new List<Vector2> { a, via, b };
            return null;   // every way round goes through a mapped building: this corner is not walkable (2026-12-02; was: straight through it)
        }

        /// <summary>Usable corner width: the nominal width, narrowed so a walker beside the corner line stays 0.2 m off any building.</summary>
        static float CornerWidth(CityMap map, List<Vector2> pts, float nominal)
        {
            float d = float.PositiveInfinity;
            for (int k = 1; k < pts.Count; k++)
            {
                float L = Vector2.Distance(pts[k - 1], pts[k]); int n = Math.Max(1, (int)(L / 0.5f));
                for (int i = 0; i <= n; i++) d = Math.Min(d, BuildingDist(map, Vector2.Lerp(pts[k - 1], pts[k], (float)i / n), nominal));
            }
            return Math.Min(nominal, Math.Max(0, 2 * (d - 0.2f)));
        }

        static float BuildingDist(CityMap map, Vector2 p, float within)
        {
            float best = float.PositiveInfinity;
            foreach (var bd in map.Buildings)
            {
                var F = bd.Footprint; if (F.Count < 3) continue;
                Vector2 lo = F[0], hi = F[0]; foreach (var q in F) { lo = Vector2.Min(lo, q); hi = Vector2.Max(hi, q); }
                if (p.X < lo.X - within || p.X > hi.X + within || p.Y < lo.Y - within || p.Y > hi.Y + within) continue;
                if (Polyline.PointInPolygon(p, F)) return 0;
                for (int i = 0, j = F.Count - 1; i < F.Count; j = i++)
                {
                    Vector2 a = F[j], e = F[i] - F[j]; float l2 = e.LengthSquared(); float t = l2 > 0 ? Math.Max(0, Math.Min(1, Vector2.Dot(p - a, e) / l2)) : 0;
                    best = Math.Min(best, Vector2.Distance(p, a + e * t));
                }
            }
            return best;
        }

        public static bool HitsBuilding(CityMap map, Vector2 a, Vector2 b)
        {
            float L = Vector2.Distance(a, b); int n = Math.Max(1, (int)(L / 0.5f));
            Vector2 lo = Vector2.Min(a, b), hi = Vector2.Max(a, b);
            foreach (var bd in map.Buildings)
            {
                if (bd.Footprint.Count < 3) continue;
                Vector2 blo = bd.Footprint[0], bhi = bd.Footprint[0]; foreach (var p in bd.Footprint) { blo = Vector2.Min(blo, p); bhi = Vector2.Max(bhi, p); }
                if (bhi.X < lo.X || blo.X > hi.X || bhi.Y < lo.Y || blo.Y > hi.Y) continue;
                for (int i = 1; i < n; i++) if (Polyline.PointInPolygon(Vector2.Lerp(a, b, (float)i / n), bd.Footprint)) return true;
            }
            return false;
        }

        static bool Same(WalkNetwork w, int a, int b) { foreach (var e in w.Out[a]) if (w.Edges[e].To == b) return true; return false; }

        /// <summary>Direction leaving node n along segment s.</summary>
        public static Vector2 OutDir(MapSegment s, long n)
        {
            var p = s.Points;
            return s.A == n ? Polyline.Norm(p[1] - p[0]) : Polyline.Norm(p[p.Count - 2] - p[p.Count - 1]);
        }

        /// <summary>The walkway end at node n on the left / right of the direction leaving n (shared ways: their only walkway).</summary>
        int SidePlace(MapSegment s, long n, bool left)
        {
            int side = s.Shared ? 0 : (s.A == n ? (left ? +1 : -1) : (left ? -1 : +1));
            int id; return placeOf.TryGetValue((s.Id, n, side), out id) ? id : -1;
        }

        int Place(MapSegment s, long node, int side, Vector2 p)
        {
            int id; var key = (s.Id, node, side);
            if (placeOf.TryGetValue(key, out id)) return id;
            id = Places.Count; Places.Add(new WalkPlace { Id = id, Seg = s.Id, Node = node, Side = side, P = p }); Out.Add(new List<int>()); placeOf[key] = id;
            return id;
        }

        void AddPair(int a, int b, EdgeKind kind, List<Vector2> pts, string seg, long node, bool sig, float width, bool fwd, bool bwd)
        {
            int e1 = -1, e2 = -1; float L = Polyline.Length(pts);
            if (fwd) { e1 = Edges.Count; Edges.Add(new WalkEdge { Id = e1, From = a, To = b, Kind = kind, Pts = pts, Length = L, Seg = seg, Node = node, Signalised = sig, Width = width }); Out[a].Add(e1); }
            if (bwd) { e2 = Edges.Count; Edges.Add(new WalkEdge { Id = e2, From = b, To = a, Kind = kind, Pts = Polyline.Reverse(pts), Length = L, Seg = seg, Node = node, Signalised = sig, Width = width }); Out[b].Add(e2); }
            if (e1 >= 0 && e2 >= 0) { Edges[e1].Twin = e2; Edges[e2].Twin = e1; }
        }

        // ---------------- route planning ----------------

        /// <summary>A position on the network: an edge and a distance along it.</summary>
        public struct Spot { public int Edge; public float At; }

        /// <summary>Nearest Along position to a point (e.g. a restaurant's access point or a building).</summary>
        public Spot Nearest(Vector2 q, Func<WalkEdge, bool> filter = null)
        {
            var best = new Spot { Edge = -1 }; float bd = float.MaxValue;
            foreach (var e in Edges)
            {
                if (e.Kind != EdgeKind.Along || (filter != null && !filter(e))) continue;
                float d; float at = Polyline.Project(e.Pts, q, out d);
                if (d < bd) { bd = d; best = new Spot { Edge = e.Id, At = at }; }
            }
            return best;
        }

        public Vector2 PointAt(Spot s) { Vector2 d; return Polyline.At(Edges[s.Edge].Pts, s.At, out d); }

        /// <summary>Route from one spot to another as legs (edge, from, to distances). Crossings cost extra so walkers do not cross needlessly.</summary>
        float[] pDist; int[] pPrev; readonly SortedSet<(float, int)> pQueue = new SortedSet<(float, int)>();
        /// <summary>Route plans computed so far (performance reporting).</summary>
        public long Plans;

        public List<RouteLeg> Plan(Spot a, Spot b, ICollection<int> avoidEdges = null, float crossingPenalty = 8f, Func<WalkEdge, float> extra = null)
        {
            var ea = Edges[a.Edge]; var eb = Edges[b.Edge];
            if (a.Edge == b.Edge && b.At >= a.At) return new List<RouteLeg> { new RouteLeg(a.Edge, a.At, b.At) };
            if (a.Edge == b.Edge && ea.Twin >= 0) return new List<RouteLeg> { new RouteLeg(ea.Twin, ea.Length - a.At, ea.Length - b.At) };   // walk back along the same walkway
            Plans++;
            int n = Places.Count;
            if (pDist == null || pDist.Length != n) { pDist = new float[n]; pPrev = new int[n]; }   // [UNITY CHANGE] buffers reused between plans
            var dist = pDist; var prevEdge = pPrev; var pq = pQueue; pq.Clear();
            for (int i = 0; i < n; i++) { dist[i] = float.MaxValue; prevEdge[i] = -1; }
            Action<int, float, int> relax = (p, d, via) => { if (d < dist[p]) { if (dist[p] < float.MaxValue) pq.Remove((dist[p], p)); dist[p] = d; prevEdge[p] = via; pq.Add((d, p)); } };
            if (avoidEdges == null || !avoidEdges.Contains(a.Edge)) relax(ea.To, (ea.Length - a.At) * ea.Cost, -2);   // continue forward on the start edge
            if (ea.Twin >= 0) relax(ea.From, a.At * Edges[ea.Twin].Cost, -3);   // or turn round on it (always allowed: turning back never passes what is ahead)
            bool doneFrom = false, doneTo = false;
            while (pq.Count > 0)
            {
                var cur = pq.Min; pq.Remove(cur); int p = cur.Item2;
                // [UNITY CHANGE] exact early exit: both ends of the target walkway are settled, so the costs used below are final
                if (p == eb.From) doneFrom = true; if (p == eb.To) doneTo = true;
                if (doneFrom && (doneTo || eb.Twin < 0)) break;
                foreach (int ei in Out[p])
                {
                    var e = Edges[ei]; if (avoidEdges != null && (avoidEdges.Contains(ei) || (e.Twin >= 0 && avoidEdges.Contains(e.Twin)))) continue;
                    float x = extra != null ? extra(e) : 0; if (float.IsPositiveInfinity(x)) continue;   // extra: added cost in metres (+inf = not allowed), e.g. Grid status
                    relax(e.To, cur.Item1 + e.Length * e.Cost + (e.Kind == EdgeKind.Crossing ? crossingPenalty : 0) + x, ei);
                }
            }
            // finish: enter the target edge at its start, or its twin's start (then walk back)
            float c1 = dist[eb.From] < float.MaxValue ? dist[eb.From] + b.At * eb.Cost : float.MaxValue;
            float c2 = (eb.Twin >= 0 && dist[eb.To] < float.MaxValue) ? dist[eb.To] + (eb.Length - b.At) * Edges[eb.Twin].Cost : float.MaxValue;
            if (c1 == float.MaxValue && c2 == float.MaxValue) return null;
            var legs = new List<RouteLeg>();
            int endPlace = c1 <= c2 ? eb.From : eb.To;
            if (c1 <= c2) legs.Add(new RouteLeg(b.Edge, 0, b.At)); else legs.Add(new RouteLeg(eb.Twin, 0, eb.Length - b.At));
            for (int p = endPlace; ;)
            {
                int pe = prevEdge[p];
                if (pe == -2) { legs.Add(new RouteLeg(a.Edge, a.At, ea.Length)); break; }
                if (pe == -3) { legs.Add(new RouteLeg(ea.Twin, ea.Length - a.At, ea.Length)); break; }
                if (pe < 0) return null;
                legs.Add(new RouteLeg(pe, 0, Edges[pe].Length)); p = Edges[pe].From;
            }
            legs.Reverse();
            legs.RemoveAll(l => l.To - l.From < 1e-3f && legs.Count > 1);
            return legs;
        }
    }

    public struct RouteLeg
    {
        public int Edge; public float From, To;
        public RouteLeg(int e, float f, float t) { Edge = e; From = f; To = t; }
        public float Length => To - From;
    }
}
