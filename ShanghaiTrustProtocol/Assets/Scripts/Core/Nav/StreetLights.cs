// [UNITY CHANGE] Street furniture placed by rule (no random scatter): streetlights on the kerb line of every drivable road,
// one at the approach of every zebra across a road, and the positions of the traffic-signal and walk-signal poles.
// Pure logic (no Unity types): MapRenderer draws exactly these positions and the headless runner checks them.
//
// Rules
//  • A pole stands ON the kerb line (the edge of the carriageway, lateral = CarOffset ± CarriagewayW / 2): cars keep ≥ 0.1 m inside the
//    carriageway and people / robots keep ≥ 0.1 m inside their walkway, so a pole of radius PoleR (< 0.1 m) touches neither.
//  • Crossing lights first: for each zebra across a road, on the kerb just beyond the zebra (away from the junction), the
//    nearest valid spot from CrossingGap metres out. Never on the zebra itself.
//  • Then spacing lights every Spacing metres along each drivable road: both kerbs, staggered, on major roads (carriageway
//    ≥ MajorWidth); one kerb (the one with the wider sidewalk) on smaller streets. A spot that is invalid moves up to ±Slide m.
//  • Valid = outside every building, outside every carriageway (except on its own kerb), outside every walkway's walking
//    band (pedestrian and robot networks: corners included), clear of every zebra by ZebraClear, ≥ MinGap from any other
//    light and ≥ 1.5 m from a signal pole.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using STP.Core.Map;

namespace STP.Core.Nav
{
    public sealed class StreetLight
    {
        public Vector2 P;          // pole foot, on the kerb line
        public Vector2 Out;        // unit vector from the pole towards the carriageway (the arm and lamp hang over the road)
        public string Seg;         // road the light belongs to
        public int Side;           // +1 left / −1 right of the segment's a→b direction
        public bool Crossing;      // placed for a zebra (node / seg of that zebra)
        public long Node;
    }

    public sealed class SignalPole
    {
        public Vector2 P; public long Node; public string Seg;
        public string Kerb;        // road whose kerb line the pole stands on (Seg, unless that whole kerb is taken)
        public int End;            // −1 car signal head; 0 / 1 walk signal at that end of the zebra
    }

    public static class StreetLights
    {

        public const float Spacing = 30, MinGap = 10, PoleR = 0.08f, Height = 6.5f, ArmLength = 1.2f;   // [ASSUMPTION] metres
        public const float CrossingGap = 1.0f, ZebraClear = 0.5f, Slide = 4f, MajorWidth = 9f, CrossingReach = 15f;

        /// <summary>Where the car signal head pole of `arm` at signal node `node` stands: on the right-hand kerb of traffic
        /// arriving at the junction, at the stop line (zebra setback + half a zebra + 0.6 m, as TrafficController.StopAt).</summary>
        public static Vector2 CarSignalPole(CityMap map, WalkNetwork ped, long node, string arm)
        {
            var s = map.Segments[arm]; float L = Polyline.Length(s.Points); bool atA = s.A == node;
            float sb = ped.Setback[s.Id][atA ? 0 : 1], g = sb > 0 ? sb + WalkNetwork.CrossingWidth / 2 + 0.6f : 2f;
            Vector2 d; var c = Polyline.At(s.Points, Math.Max(0, Math.Min(L, atA ? g : L - g)), out d);
            var outDir = atA ? d : -d;   // away from the node
            int sd = atA ? +1 : -1;   // incoming traffic drives −outDir: its right is Left(outDir) = sd × Left(d)
            return c + Polyline.Left(d) * (float)(s.CarOffset + sd * s.CarriagewayW / 2);
        }

        /// <summary>Where the walk-signal pole at end `end` (0 / 1) of a signalised zebra stands: on the kerb line beside the zebra,
        /// on the side away from the junction, clear of the zebra (not on the walking line as before).</summary>
        public static Vector2 WalkSignalPole(CityMap map, WalkEdge e, int end)
        {
            var s = map.Segments[e.Seg]; var a = e.Pts[0]; var b = e.Pts[e.Pts.Count - 1];
            var mid = (a + b) / 2; var d = Polyline.Norm(b - a);
            var along = Polyline.Left(d); var np = map.Nodes[e.Node].P; if (Vector2.Dot(mid - np, along) < 0) along = -along;
            return Snap(s, end == 0 ? a : b) + along * (WalkNetwork.CrossingWidth / 2 + ZebraClear + 0.3f);   // the kerb on that end's side
        }

        /// <summary>Every signal pole: car heads per signalised road arm, walk signals at both kerbs of every signalised zebra.
        /// Each starts at its rule position (CarSignalPole / WalkSignalPole) and slides along the kerb, away from the junction,
        /// until it is clear of walkways, zebras, other roads and buildings (up to Slide + 4 m).</summary>
        public static List<SignalPole> BuildSignalPoles(CityMap map, WalkNetwork ped, WalkNetwork robot, IDictionary<long, Dictionary<string, int>> groups)
        {
            var V = new Validator(map, ped, robot, null); var l = new List<SignalPole>(); var none = new List<StreetLight>();
            foreach (var kv in groups.OrderBy(k => k.Key))
                foreach (var arm in kv.Value.Keys.OrderBy(k => k, StringComparer.Ordinal))
                {
                    var s = map.Segments[arm]; var p0 = CarSignalPole(map, ped, kv.Key, arm); var outDir = WalkNetwork.OutDir(s, kv.Key);
                    string kerb; var p = SlideToValid(V, s, p0, outDir, none, out kerb); l.Add(new SignalPole { P = p, Node = kv.Key, Seg = arm, Kerb = kerb, End = -1 });
                }
            foreach (var e in ped.Edges.Where(x => x.Kind == EdgeKind.Crossing && x.Signalised && (x.Twin < 0 || x.Twin > x.Id) && map.Segments.ContainsKey(x.Seg)).OrderBy(x => x.Node).ThenBy(x => x.Seg, StringComparer.Ordinal))
            {
                var s = map.Segments[e.Seg]; var mid = (e.Pts[0] + e.Pts[e.Pts.Count - 1]) / 2; var np = map.Nodes[e.Node].P;
                var d = Polyline.Norm(e.Pts[e.Pts.Count - 1] - e.Pts[0]); var along = Polyline.Left(d); if (Vector2.Dot(mid - np, along) < 0) along = -along;
                for (int end = 0; end < 2; end++) { string kerb; var p = SlideToValid(V, s, WalkSignalPole(map, e, end), along, none, out kerb); l.Add(new SignalPole { P = p, Node = e.Node, Seg = e.Seg, Kerb = kerb, End = end }); }
            }
            return l;
        }

        static Vector2 SlideToValid(Validator V, MapSegment own, Vector2 p0, Vector2 away, List<StreetLight> none, out string kerb)
        {
            kerb = own.Id;
            for (float k = 0; k <= Slide + 4; k += 0.5f) { var p = Snap(own, p0 + away * k); if (V.Ok(p, own, none, true)) return p; }   // along its kerb, away from the junction
            for (float k = 0.5f; k <= Slide; k += 0.5f) { var p = Snap(own, p0 - away * k); if (V.Ok(p, own, none, true)) return p; }   // or towards it (never onto a zebra: Ok)
            float dist, t0 = Polyline.Project(own.Points, p0, out dist); Vector2 d; var c0 = Polyline.At(own.Points, t0, out d);
            var mirror = c0 - (p0 - c0);
            for (float k = 0; k <= Slide + 4; k += 0.5f) { var p = Snap(own, mirror + away * k); if (V.Ok(p, own, none, true)) return p; }   // the far kerb
            Vector2 best = p0; float bd = 20;   // last resort (links inside a large junction): the nearest valid kerb spot of any road within 20 m (a mast-arm signal)
            foreach (var o in V.Roads)
            {
                float od, ot = Polyline.Project(o.Points, p0, out od), Lo = Polyline.Length(o.Points); if (od > bd + o.CarriagewayW + Math.Abs(o.CarOffset)) continue;
                for (float k = -bd; k <= bd; k += 0.5f) foreach (int sd in new[] { +1, -1 })
                {
                    float t = ot + k; if (t < 0 || t > Lo) continue; var cand = Candidate(o, t, sd).P; float dm = Vector2.Distance(cand, p0);
                    if (dm < bd && V.Ok(cand, o, none, true)) { best = cand; bd = dm; kerb = o.Id; }
                }
            }
            return best;
        }

        /// <summary>The point on the kerb line of `s` nearest to q (same side).</summary>
        static Vector2 Snap(MapSegment s, Vector2 q)
        {
            float dist; float t = Polyline.Project(s.Points, q, out dist); Vector2 d; var c = Polyline.At(s.Points, t, out d);
            var left = Polyline.Left(d); float side = Vector2.Dot(q - c, left) - (float)s.CarOffset >= 0 ? 1 : -1;
            return c + left * (float)(s.CarOffset + side * s.CarriagewayW / 2);
        }

        public static List<StreetLight> Build(CityMap map, WalkNetwork ped, WalkNetwork robot, IEnumerable<Vector2> signalPoles)
        {
            var V = new Validator(map, ped, robot, signalPoles); map.LightNotes.Clear();
            var lights = new List<StreetLight>();
            // 1. one light at the approach of every zebra across a road
            foreach (var e in ped.Edges.Where(x => x.Kind == EdgeKind.Crossing && (x.Twin < 0 || x.Twin > x.Id)).OrderBy(x => x.Node).ThenBy(x => x.Seg, StringComparer.Ordinal))
            {
                var s = map.Segments[e.Seg]; if (!s.IsRoad) continue;
                float L = Polyline.Length(s.Points); bool atA = s.A == e.Node; float sb = ped.Setback[s.Id][atA ? 0 : 1];
                var sides = new[] { +1, -1 }.OrderByDescending(sd => s.SideW(sd)).ToArray();
                StreetLight got = null;
                for (float k = 0; k <= Slide * 2 && got == null; k += 0.5f)
                    foreach (int sd in sides)
                    {
                        float t = sb + WalkNetwork.CrossingWidth / 2 + CrossingGap + k; if (t > L - 0.5f) break;
                        var c = Candidate(s, atA ? t : L - t, sd); c.Crossing = true; c.Node = e.Node;
                        if (V.Ok(c.P, s, lights, true)) { got = c; break; }
                    }
                if (got == null)
                {   // nothing valid beyond the zebra: the kerb on the junction side of it (still not on the zebra)
                    for (float k = 0; k <= Slide && got == null; k += 0.5f)
                        foreach (int sd in sides)
                        {
                            float t = sb - WalkNetwork.CrossingWidth / 2 - CrossingGap - k; if (t < 0.5f) break;
                            var c = Candidate(s, atA ? t : L - t, sd); c.Crossing = true; c.Node = e.Node;
                            if (V.Ok(c.P, s, lights, true)) { got = c; break; }
                        }
                }
                if (got == null)
                {   // a short link inside a large junction (its kerbs lie in the other carriageways): the nearest valid kerb spot
                    // of any road within CrossingReach of the zebra
                    var m = (e.Pts[0] + e.Pts[e.Pts.Count - 1]) / 2; float best = CrossingReach;
                    foreach (var o in V.Roads)
                    {
                        float dist, t0 = Polyline.Project(o.Points, m, out dist), Lo = Polyline.Length(o.Points); if (dist > CrossingReach + o.CarriagewayW + Math.Abs(o.CarOffset)) continue;
                        for (float k = -CrossingReach; k <= CrossingReach; k += 0.5f)
                            foreach (int sd in new[] { +1, -1 })
                            {
                                float t = t0 + k; if (t < 0 || t > Lo) continue;
                                var c = Candidate(o, t, sd); float dm = Vector2.Distance(c.P, m); if (dm >= best) continue;
                                if (V.Ok(c.P, o, lights, true)) { c.Crossing = true; c.Node = e.Node; got = c; best = dm; }
                            }
                    }
                }
                if (got != null) lights.Add(got);
                else { var c = Candidate(s, atA ? Math.Min(L, sb + WalkNetwork.CrossingWidth / 2 + CrossingGap) : Math.Max(0, L - sb - WalkNetwork.CrossingWidth / 2 - CrossingGap), sides[0]); V.Ok(c.P, s, lights, true); map.LightNotes.Add(e.Node + "/" + e.Seg + " (no spot of its own; covered only if another zebra's light is within reach) L " + L.ToString("0.0") + " setback " + sb.ToString("0.0") + " side widths " + s.SideW(1).ToString("0.0") + "/" + s.SideW(-1).ToString("0.0") + ": " + V.Why); }
            }
            // 2. regular spacing along every drivable road
            foreach (var s in map.Segments.Values.Where(x => x.IsRoad && !x.Shared).OrderBy(x => x.Id, StringComparer.Ordinal))
            {
                float L = Polyline.Length(s.Points), sb0 = ped.Setback[s.Id][0], sb1 = ped.Setback[s.Id][1];
                float g0 = sb0 > 0 ? sb0 + WalkNetwork.CrossingWidth + 1 : 1, g1 = sb1 > 0 ? sb1 + WalkNetwork.CrossingWidth + 1 : 1;
                if (L - g0 - g1 < 2) continue;
                bool major = s.CarriagewayW >= MajorWidth;
                var sides = major ? new[] { +1, -1 } : new[] { s.SideW(+1) >= s.SideW(-1) ? +1 : -1 };
                foreach (int sd in sides)
                {
                    float phase = major && sd < 0 ? Spacing : Spacing / 2;   // staggered on the two kerbs
                    for (float t = g0 + Math.Min(phase, (L - g0 - g1) / 2); t <= L - g1; t += Spacing)
                    {
                        StreetLight got = null;
                        for (float k = 0; k <= Slide && got == null; k += 0.5f)
                            foreach (float tt in k == 0 ? new[] { t } : new[] { t + k, t - k })
                            {
                                if (tt < g0 || tt > L - g1) continue;
                                var c = Candidate(s, tt, sd);
                                if (V.Ok(c.P, s, lights, false)) { got = c; break; }
                            }
                        if (got != null) lights.Add(got);
                    }
                }
            }
            return lights;
        }

        static StreetLight Candidate(MapSegment s, float t, int side)
        {
            Vector2 d; var c = Polyline.At(s.Points, t, out d); var left = Polyline.Left(d);
            return new StreetLight { P = c + left * (float)(s.CarOffset + side * s.CarriagewayW / 2), Out = -left * side, Seg = s.Id, Side = side };
        }

        /// <summary>The placement rules above, also used by the headless checks.</summary>
        public sealed class Validator
        {
            readonly CityMap map; readonly List<(WalkEdge e, Vector2 lo, Vector2 hi)> walks = new List<(WalkEdge, Vector2, Vector2)>();
            readonly List<WalkEdge> zebras = new List<WalkEdge>(); readonly List<Vector2> poles;
            readonly List<MapSegment> roads; public List<MapSegment> Roads => roads;
            public string Why;

            public Validator(CityMap map, WalkNetwork ped, WalkNetwork robot, IEnumerable<Vector2> signalPoles)
            {
                this.map = map; poles = signalPoles?.ToList() ?? new List<Vector2>();
                roads = map.Segments.Values.Where(x => x.IsRoad && !x.Shared).ToList();
                foreach (var net in new[] { ped, robot })
                    foreach (var e in net.Edges)
                    {
                        if (e.Twin >= 0 && e.Twin < e.Id) continue;
                        if (e.Kind == EdgeKind.Crossing) { zebras.Add(e); continue; }
                        var lo = new Vector2(e.Pts.Min(q => q.X), e.Pts.Min(q => q.Y)) - new Vector2(e.Width); var hi = new Vector2(e.Pts.Max(q => q.X), e.Pts.Max(q => q.Y)) + new Vector2(e.Width);
                        walks.Add((e, lo, hi));
                    }
            }

            public bool Ok(Vector2 p, MapSegment own, IList<StreetLight> others, bool crossing)
            {
                Why = null;
                foreach (var b in map.Buildings) if (b.Contains(p)) { Why = "building"; return false; }
                if (map.Placeholders != null) foreach (var b in map.Placeholders) if (b.Contains(p)) { Why = "building"; return false; }
                foreach (var o in roads)
                {
                    float need = (float)o.CarriagewayW / 2 + (o == own ? -0.05f : PoleR + 0.1f);
                    if (o.CarLateral(p) < need) { Why = "road " + o.Id; return false; }
                }
                foreach (var w in walks)
                {
                    if (p.X < w.lo.X || p.Y < w.lo.Y || p.X > w.hi.X || p.Y > w.hi.Y) continue;
                    float dist; Polyline.Project(w.e.Pts, p, out dist);
                    if (dist - PoleR < w.e.Width / 2 - 0.1f) { Why = "walkway " + w.e.Kind + " " + w.e.Seg; return false; }   // inside the band people / robots walk in
                }
                foreach (var z in zebras)
                {
                    float dist; Polyline.Project(z.Pts, p, out dist);
                    if (dist < WalkNetwork.CrossingWidth / 2 + ZebraClear) { Why = "zebra"; return false; }
                }
                foreach (var q in poles) if (Vector2.Distance(q, p) < 1.5f) { Why = "signal pole"; return false; }
                float gap = crossing ? 3f : MinGap;   // a crossing light may stand nearer another light than the regular spacing
                foreach (var l in others) if (Vector2.Distance(l.P, p) < gap) { Why = "near light"; return false; }
                return true;
            }
        }
    }
}
