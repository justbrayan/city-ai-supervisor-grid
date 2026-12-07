// Bicycle lanes (2026-12-02), part of the map model, not a drawing overlay.
//
// Source of truth: the OSM tags each street segment already carries (cycleway, cycleway:left/right/both, :oneway, bicycle,
// oneway:bicycle). Segments are oriented as the OSM way (a → b), so "left" / "right" are OSM's sides. Right-hand traffic.
//   Mapped   — the segment's own tags say there is a lane / track on that side.
//   Assumed  — INFERRED: an untagged piece of a street whose next piece (same name, straight on) has a mapped lane; the lane is
//              carried over so it does not stop for no reason. Never inferred where OSM says bicycle=no or cycleway…=no,
//              on shared lanes / footpaths, or on streets without any mapped lane nearby (small residential streets keep their layout).
// Geometry: a lane lies INSIDE the existing carriageway, against its edge (a track keeps a 0.4 m buffer). Nothing is widened:
// if the assumed carriageway is too narrow for cars plus lanes, the lanes are narrowed (min 1.0 m) and a note is recorded.
// Lanes stop before the junction zebras and are joined across the junction by BikeLinks (dashed "elephant's feet").
// Navigation: people and robots walk on sidewalk / shared-way bands outside the carriageway, so bike lanes are never part of
// their networks; they only cross them on zebras. MapValidation checks this.
using System;
using System.Collections.Generic;
using System.Numerics;
using STP.Core.Nav;

namespace STP.Core.Map
{
    public enum BikeLaneKind { Lane, Track }

    public sealed class BikeLane
    {
        public MapSegment Seg;
        public int Side;                 // +1 left of a→b, −1 right
        public BikeLaneKind Kind;
        public int Dir;                  // +1 bikes ride a→b, −1 b→a, 0 both ways
        public float Width;              // m [ASSUMPTION] 1.5 lane / 2.0 track (narrowed if the carriageway is too narrow)
        public float Offset;             // centre of the lane from the street centreline (signed, + = left)
        public float Buffer;             // m between lane and car traffic (tracks)
        public Provenance Source;        // Mapped (own tags) or Assumed (inferred continuation)
        public string Evidence;          // the tag(s), or which mapped lane it continues
        public List<Vector2> Pts = new List<Vector2>();   // lane centreline (a → b direction), between the junction stop points
        public float From, To;           // distances along the segment where the lane starts / ends
        public bool AtA = true, AtB = true;   // this piece reaches the junction stop point at A / B (false where it was cut short)
        public BikeLane Piece(float from, float to, bool atA, bool atB) => new BikeLane { Seg = Seg, Side = Side, Kind = Kind, Dir = Dir, Width = Width, Offset = Offset, Buffer = Buffer, Source = Source, Evidence = Evidence, From = from, To = to, AtA = atA, AtB = atB, Pts = Polyline.Offset(Polyline.Sub(Seg.Points, from, to), Offset) };
    }

    public sealed class BikeLink
    {
        public BikeLane A, B;            // joined lanes
        public long Node;
        public bool Junction;            // across a junction box (dashed); false = straight on at a plain bend (solid)
        public List<Vector2> Pts = new List<Vector2>();
        public float Width;
    }

    /// <summary>[UNITY CHANGE 2026-12-05] Where a lane genuinely ends inside the map (no lane goes on, not even by turning): bikes
    /// leave the lane and merge into the general carriageway (Exit), or come off the carriageway into the lane (Entry). Drawn as a
    /// dashed taper with a bicycle mark; TrafficController moves bikes across smoothly. Never a lane that just stops.</summary>
    public sealed class BikeTransition
    {
        public BikeLane Lane; public long Node; public bool AtB;   // the lane end (at its segment's B or A end)
        public bool Exit, Entry;          // bikes ride out of the lane here (Exit) / into it (Entry); both on a two-way lane
        public Vector2 P, Dir;            // lane end point; direction pointing AWAY from the lane (towards the junction)
        public string Reason;
    }

    public sealed class BikeNetwork
    {
        public readonly List<BikeLane> Lanes = new List<BikeLane>();
        public readonly List<BikeLink> Links = new List<BikeLink>();
        public readonly List<BikeTransition> Transitions = new List<BikeTransition>();
        public int TurnLinks;             // links that turn at a junction (added where no lane goes straight on)
        public int Unresolved;            // lane ends inside the map with neither a link nor a transition (must stay 0)
        public readonly List<string> Notes = new List<string>();
        public int EndsAtMapEdge, EndsAsMapped;   // lane ends without a continuation: at the edge of the imported map / where OSM's lane stops

        public const float LaneW = 1.5f, TrackW = 2.0f, TrackBuffer = 0.4f, MinW = 1.0f;   // [ASSUMPTION] widths (Shanghai painted lanes ≈1.5 m)
        public const float LaneGap = 0.6f;                                                 // lane ends this far before a zebra

        public static bool Prohibited(MapSegment s)
        {
            string v;
            if (s.Tags.TryGetValue("bicycle", out v) && v == "no") return true;
            return false;
        }
        public static bool HasCycleTags(MapSegment s) { foreach (var k in s.Tags.Keys) if (k.StartsWith("cycleway")) return true; return false; }
        /// <summary>OSM says something about a lane on this side (cycleway:side, cycleway:both, or a plain cycleway tag).</summary>
        static bool SideTagged(MapSegment s, int side) => s.Tags.ContainsKey("cycleway:" + (side > 0 ? "left" : "right")) || s.Tags.ContainsKey("cycleway:both") || s.Tags.ContainsKey("cycleway");

        /// <summary>Builds the lanes from the map's tags. setback(seg) gives where the sidewalks / zebras end at [A, B] (WalkNetwork.Setback).</summary>
        public static BikeNetwork Build(CityMap map, Func<MapSegment, float[]> setback, double minPersonWalkway = 0.8, IList<WalkNetwork> keepClear = null, double carSpace = 5.6)
        {
            var net = new BikeNetwork();
            foreach (var s in map.Segments.Values) s.BikeLanes.Clear();
            // 1. mapped lanes from each segment's own tags
            foreach (var s in map.Segments.Values)
            {
                if (s.Shared || !s.IsRoad || Prohibited(s)) continue;
                foreach (int side in new[] { +1, -1 }) { var l = FromTags(s, side); if (l != null) s.BikeLanes.Add(l); }
            }
            // 2. inferred continuations: untagged segments between / after mapped pieces of the SAME street, straight on
            for (int pass = 0; pass < 8; pass++)
            {
                bool changed = false;
                foreach (var s in map.Segments.Values)
                {
                    if (s.BikeLanes.Count > 0 || s.Shared || !s.IsRoad || Prohibited(s) || HasCycleTags(s) || string.IsNullOrEmpty(s.Name)) continue;
                    foreach (long n in new[] { s.A, s.B })
                    {
                        MapSegment best = null; float bd = -0.85f;
                        foreach (var o in map.Nodes[n].Segments)
                        {
                            if (o == s || o.Name != s.Name || o.BikeLanes.Count == 0 || o.Oneway != s.Oneway) continue;
                            float d = Vector2.Dot(WalkNetwork.OutDir(s, n), WalkNetwork.OutDir(o, n));
                            if (d < bd) { bd = d; best = o; }
                        }
                        if (best == null) continue;
                        bool same = (n == best.B && n == s.A) || (n == best.A && n == s.B);   // both oriented the same way through n
                        foreach (var l in best.BikeLanes)
                            s.BikeLanes.Add(new BikeLane { Seg = s, Side = same ? l.Side : -l.Side, Kind = l.Kind, Dir = same ? l.Dir : -l.Dir, Source = Provenance.Assumed,
                                Evidence = "continues the " + (l.Source == Provenance.Mapped ? "mapped" : "inferred") + " " + l.Kind.ToString().ToLower() + " of " + best.Id + " (same street, no cycling tags here)" });
                        changed = true; break;
                    }
                }
                if (!changed) break;
            }
            // 2b. [UNITY CHANGE 2026-12-05] per side: a lane on one side of a street piece carries on along the next piece of the SAME
            //     street straight ahead when that side there has no cycling tag of its own (OSM silent, not "no") and the carriageway
            //     keeps two car lanes beside it. Fixes lanes that stopped where OSM's tagging of one side stopped (e.g. an 18 m piece).
            for (int pass = 0; pass < 12; pass++)
            {
                bool changed = false;
                foreach (var s in map.Segments.Values)
                {
                    if (s.Shared || !s.IsRoad || Prohibited(s) || string.IsNullOrEmpty(s.Name)) continue;
                    foreach (long n in new[] { s.A, s.B })
                    {
                        MapSegment best = null; float bd = -0.85f;
                        foreach (var o in map.Nodes[n].Segments)
                        {
                            if (o == s || o.Name != s.Name || o.BikeLanes.Count == 0 || o.Oneway != s.Oneway) continue;
                            float d = Vector2.Dot(WalkNetwork.OutDir(s, n), WalkNetwork.OutDir(o, n));
                            if (d < bd) { bd = d; best = o; }
                        }
                        if (best == null) continue;
                        bool same = (n == best.B && n == s.A) || (n == best.A && n == s.B);
                        foreach (var l in best.BikeLanes)
                        {
                            int side = same ? l.Side : -l.Side;
                            if (s.BikeLanes.Exists(x => x.Side == side) || SideTagged(s, side)) continue;
                            if (s.CarriagewayW - (s.BikeLanes.Count + 1) * LaneW < carSpace) continue;   // no room: never squeeze cars below two lanes for an inferred lane
                            s.BikeLanes.Add(new BikeLane { Seg = s, Side = side, Kind = l.Kind, Dir = same ? l.Dir : -l.Dir, Source = Provenance.Assumed,
                                Evidence = "continues the " + (l.Source == Provenance.Mapped ? "mapped" : "inferred") + " " + (side > 0 ? "left" : "right") + " " + l.Kind.ToString().ToLower() + " of " + best.Id + " (same street, straight on; no cycling tag for this side here)" });
                            changed = true;
                        }
                    }
                }
                if (!changed) break;
            }
            // 3. geometry: inside the carriageway edge, between the junction stop points
            foreach (var s in map.Segments.Values)
            {
                if (s.BikeLanes.Count == 0) continue;
                foreach (var l in s.BikeLanes) { l.Width = l.Kind == BikeLaneKind.Track ? TrackW : LaneW; l.Buffer = l.Kind == BikeLaneKind.Track ? TrackBuffer : 0; }
                float cw = (float)s.CarriagewayW, need = (float)carSpace, used = 0;   // [UNITY CHANGE] car space: two car lanes on every road (SimDims.MinCarSpace)
                // where buildings leave < minPersonWalkway of sidewalk, people walk a band along the building line that reaches onto the
                // carriageway edge (MapSegment.PersonSide): the lane starts inside that band, so cars lose the space, never people.
                var edge = new Dictionary<int, float>();
                foreach (int sd in new[] { +1, -1 })
                {
                    float e = (float)s.Kerb(sd);   // [UNITY CHANGE] the carriageway may be shifted (CarOffset)
                    if (s.Foot) { double off, wd; s.PersonSide(sd, minPersonWalkway, out off, out wd); e = Math.Min(e, (float)(off - wd / 2) - 0.05f); }
                    edge[sd] = Math.Max(0, e);
                }
                cw = edge[+1] + edge[-1];
                foreach (var l in s.BikeLanes) used += l.Width + l.Buffer;
                if (cw - used < need)
                {
                    float cut = (need - (cw - used)) / s.BikeLanes.Count;
                    foreach (var l in s.BikeLanes) l.Width = Math.Max(MinW, l.Width - cut);
                    used = 0; foreach (var l in s.BikeLanes) used += l.Width + l.Buffer;
                    net.Notes.Add(string.Format("{0} {1}: carriageway {2:0.0} m (assumed width, less any people band) is narrow for cars + bike lanes; lanes narrowed to {3:0.0} m{4}", s.Id, Name(s), cw, s.BikeLanes[0].Width, cw - used < need ? string.Format(" (cars keep {0:0.0} m)", cw - used) : ""));
                }
                var sb = setback(s); float L = Polyline.Length(s.Points);
                float g0 = sb[0] > 0 ? sb[0] + WalkNetwork.CrossingWidth / 2 + LaneGap : 0, g1 = sb[1] > 0 ? sb[1] + WalkNetwork.CrossingWidth / 2 + LaneGap : 0;
                if (L - g0 - g1 < 2) { g0 = Math.Min(g0, L * 0.3f); g1 = Math.Min(g1, L * 0.3f); }
                var pieces = new List<BikeLane>();
                foreach (var l in s.BikeLanes)
                {
                    l.Offset = l.Side * (edge[l.Side] - l.Buffer - l.Width / 2);
                    l.From = g0; l.To = L - g1;
                    l.Pts = Polyline.Offset(Polyline.Sub(s.Points, l.From, l.To), l.Offset);
                    pieces.AddRange(keepClear != null ? Clear(net, l, keepClear) : new List<BikeLane> { l });
                }
                s.BikeLanes.Clear(); s.BikeLanes.AddRange(pieces); net.Lanes.AddRange(pieces);
            }
            // 4. links across junctions / bends: each lane end joins the straightest lane on the same side going on
            var linked = new HashSet<(BikeLane, long)>();
            foreach (var n in map.Nodes.Values)
            {
                var ends = new List<(BikeLane l, int ps, int dl, Vector2 inDir, Vector2 p)>();
                foreach (var s in n.Segments)
                    foreach (var l in s.BikeLanes)
                    {
                        bool atB = n.Id == s.B;
                        if (atB ? !l.AtB : !l.AtA) continue;   // this piece was cut short before the node
                        ends.Add((l, atB ? l.Side : -l.Side, atB ? l.Dir : -l.Dir, -WalkNetwork.OutDir(s, n.Id), atB ? l.Pts[l.Pts.Count - 1] : l.Pts[0]));
                    }
                foreach (var e in ends)
                {
                    if (linked.Contains((e.l, n.Id))) continue;
                    (BikeLane l, int ps, int dl, Vector2 inDir, Vector2 p) best = default; float bd = 0.6f; bool found = false;
                    foreach (var o in ends)
                    {
                        if (o.l.Seg == e.l.Seg || linked.Contains((o.l, n.Id))) continue;
                        // o leaves n: its side / direction as seen travelling OUT of n are the opposite of "into n"
                        int po = -o.ps, dout = -o.dl; var outDir = -o.inDir;
                        if (po != e.ps) continue;
                        if (e.dl != 0 && dout != 0 && e.dl != dout) continue;
                        float d = Vector2.Dot(e.inDir, outDir) + (o.l.Seg.Name == e.l.Seg.Name ? 0.1f : 0);
                        if (d > bd) { bd = d; best = o; found = true; }
                    }
                    if (!found) continue;
                    linked.Add((e.l, n.Id)); linked.Add((best.l, n.Id));
                    net.Links.Add(new BikeLink { A = e.l, B = best.l, Node = n.Id, Junction = n.Segments.Count >= 3 || Vector2.Distance(e.p, best.p) > 3, Pts = new List<Vector2> { e.p, best.p }, Width = Math.Min(e.l.Width, best.l.Width) });
                }
                // [UNITY CHANGE 2026-12-05] turning connections: an end with no lane straight on joins a lane on the same side that turns
                // off at this junction (left / right turn, never back the way it came), direction rules kept
                foreach (var e in ends)
                {
                    if (linked.Contains((e.l, n.Id)) || n.Segments.Count < 3) continue;
                    (BikeLane l, int ps, int dl, Vector2 inDir, Vector2 p) best = default; float bd = -0.5f; bool found = false;
                    foreach (var o in ends)
                    {
                        if (o.l.Seg == e.l.Seg || linked.Contains((o.l, n.Id))) continue;
                        int po = -o.ps, dout = -o.dl; var outDir = -o.inDir;
                        if (po != e.ps) continue;
                        if (e.dl != 0 && dout != 0 && e.dl != dout) continue;
                        float d = Vector2.Dot(e.inDir, outDir); if (d > bd) { bd = d; best = o; found = true; }
                    }
                    if (!found) continue;
                    linked.Add((e.l, n.Id)); linked.Add((best.l, n.Id)); net.TurnLinks++;
                    net.Links.Add(new BikeLink { A = e.l, B = best.l, Node = n.Id, Junction = true, Pts = new List<Vector2> { e.p, best.p }, Width = Math.Min(e.l.Width, best.l.Width) });
                }
                foreach (var e in ends) if (!linked.Contains((e.l, n.Id)))
                {
                    if (!n.InBounds || n.Segments.Count == 1) { net.EndsAtMapEdge++; continue; }   // continues off the imported map
                    net.EndsAsMapped++;
                    bool atB = n.Id == e.l.Seg.B; var pts = e.l.Pts; var dirOut = atB ? pts[pts.Count - 1] - pts[pts.Count - 2] : pts[0] - pts[1];
                    if (dirOut.LengthSquared() > 1e-6f) dirOut = Vector2.Normalize(dirOut);
                    int dIn = atB ? e.l.Dir : -e.l.Dir;   // +1: bikes ride towards this end (out of the lane), −1: away from it (into the lane)
                    net.Transitions.Add(new BikeTransition { Lane = e.l, Node = n.Id, AtB = atB, Exit = dIn >= 0, Entry = dIn <= 0, P = e.p, Dir = dirOut,
                        Reason = (e.l.Source == Provenance.Mapped ? "OSM's lane stops at this junction" : "the inferred lane stops") + "; no lane continues here: bikes " + (dIn > 0 ? "merge into the general carriageway" : dIn < 0 ? "join the lane from the carriageway" : "join / leave the carriageway") });
                }
            }
            // ends cut short mid-street (a walkway took the space): a transition too, so no lane just stops
            foreach (var l in net.Lanes)
                foreach (bool atB in new[] { false, true })
                {
                    if (atB ? l.AtB : l.AtA) continue;
                    var pts = l.Pts; var p = atB ? pts[pts.Count - 1] : pts[0]; var dirOut = atB ? pts[pts.Count - 1] - pts[pts.Count - 2] : pts[0] - pts[1];
                    if (dirOut.LengthSquared() > 1e-6f) dirOut = Vector2.Normalize(dirOut);
                    int dIn = atB ? l.Dir : -l.Dir;
                    net.Transitions.Add(new BikeTransition { Lane = l, Node = atB ? l.Seg.B : l.Seg.A, AtB = atB, Exit = dIn >= 0, Entry = dIn <= 0, P = p, Dir = dirOut, Reason = "lane interrupted where a walkway needs the space; bikes ride in the carriageway past it" });
                }
            // every lane end is accounted for: linked, at the map edge, or a transition
            foreach (var n in map.Nodes.Values)
                foreach (var sg in n.Segments)
                    foreach (var l in sg.BikeLanes)
                    {
                        bool atB = n.Id == sg.B; if (atB ? !l.AtB : !l.AtA) continue;
                        bool ok = !n.InBounds || n.Segments.Count == 1 || linked.Contains((l, n.Id)) || net.Transitions.Exists(t => t.Lane == l && t.AtB == atB);
                        if (!ok) net.Unresolved++;
                    }
            return net;
        }

        /// <summary>Walkways always win: the lane is cut wherever its band would overlap a walkway band (sidewalk, corner, shared way)
        /// of either walk network — e.g. a sidewalk of a crossing street that reaches into the junction, or the median sidewalk of a
        /// dual carriageway. Pieces shorter than 3 m are dropped. Zebras are not walkways along the lane (people cross there).</summary>
        static List<BikeLane> Clear(BikeNetwork net, BikeLane l, IList<WalkNetwork> nets)
        {
            var near = new List<WalkEdge>(); float lx0 = float.MaxValue, ly0 = float.MaxValue, lx1 = float.MinValue, ly1 = float.MinValue;
            foreach (var p in l.Pts) { lx0 = Math.Min(lx0, p.X); ly0 = Math.Min(ly0, p.Y); lx1 = Math.Max(lx1, p.X); ly1 = Math.Max(ly1, p.Y); }
            foreach (var w in nets) foreach (var e in w.Edges)
            {
                if (e.Kind == EdgeKind.Crossing || (e.Twin >= 0 && e.Twin < e.Id)) continue;
                float m = e.Width / 2 + l.Width; bool box = false;
                foreach (var p in e.Pts) if (p.X > lx0 - m - 30 && p.X < lx1 + m + 30 && p.Y > ly0 - m - 30 && p.Y < ly1 + m + 30) { box = true; break; }
                if (box) near.Add(e);
            }
            const float step = 0.5f; float len = l.To - l.From; int n = Math.Max(1, (int)(len / step));
            var free = new bool[n + 1]; string by = null;
            for (int i = 0; i <= n; i++)
            {
                float d = l.From + len * i / n; Vector2 dir; var c = Polyline.At(l.Seg.Points, d, out dir); var nn = Polyline.Left(dir); c += nn * l.Offset;
                bool hit = false;
                foreach (var q in new[] { c, c + nn * (l.Width / 2), c - nn * (l.Width / 2) })
                {
                    foreach (var e in near) { float dist; Polyline.Project(e.Pts, q, out dist); if (dist < e.Width / 2) { hit = true; by = by ?? e.Seg; break; } }
                    if (hit) break;
                }
                free[i] = !hit;
            }
            var res = new List<BikeLane>(); int a = -1; float cut = 0;
            for (int i = 0; i <= n + 1; i++)
            {
                bool f = i <= n && free[i];
                if (f && a < 0) a = i;
                if (!f && i <= n) cut += len / n;
                if (!f && a >= 0)
                {
                    float d0 = l.From + len * a / n, d1 = l.From + len * (i - 1) / n;
                    if (d1 - d0 >= 3) res.Add(a == 0 && i - 1 == n ? l : l.Piece(d0 + (a == 0 ? 0 : 0.3f), d1 - (i - 1 == n ? 0 : 0.3f), a == 0, i - 1 == n));
                    a = -1;
                }
            }
            if (cut > 0.01f) net.Notes.Add(string.Format("{0} {1} {2} side: lane cut over {3:0.0} m where it would overlap a walkway ({4}); walkways keep priority", l.Seg.Id, Name(l.Seg), l.Side > 0 ? "left" : "right", cut, by));
            return res;
        }

        static string Name(MapSegment s) => !string.IsNullOrEmpty(s.NameEn) ? s.NameEn : s.Name ?? "";

        /// <summary>The lane OSM maps on one side of a segment (null if none). side +1 = left of the way, −1 = right.</summary>
        public static BikeLane FromTags(MapSegment s, int side)
        {
            string sk = side > 0 ? "left" : "right", v = null, ev = null; bool contra = false;
            string t;
            if (s.Tags.TryGetValue("cycleway:" + sk, out t)) { v = t; ev = "cycleway:" + sk + "=" + t; }
            else if (s.Tags.TryGetValue("cycleway:both", out t)) { v = t; ev = "cycleway:both=" + t; }
            else if (s.Tags.TryGetValue("cycleway", out t))
            {
                bool oneway = s.CarFwd != s.CarBwd;
                if (t == "lane" || t == "track") { if (!oneway || side < 0) { v = t; ev = "cycleway=" + t; } }
                else if (t == "opposite_lane" || t == "opposite_track") { if (side > 0) { v = t.Substring(9); contra = true; ev = "cycleway=" + t; } }
            }
            if (v == null) return null;
            if (v.StartsWith("opposite_")) { v = v.Substring(9); contra = true; }
            if (v != "lane" && v != "track") return null;
            int trafficDir = s.CarFwd || !s.CarBwd ? +1 : -1;   // the way's motor-traffic direction (one-way −1 ways run b→a)
            int dir;
            if (s.Tags.TryGetValue("cycleway:" + sk + ":oneway", out t)) { dir = t == "-1" ? -1 : t == "no" ? 0 : +1; ev += ", cycleway:" + sk + ":oneway=" + t; }
            else if (contra) dir = -trafficDir;
            else if (s.CarFwd != s.CarBwd) dir = trafficDir;              // one-way street: with the traffic
            else dir = side < 0 ? +1 : -1;                                  // two-way street: each lane rides with the traffic beside it
            return new BikeLane { Seg = s, Side = side, Kind = v == "track" ? BikeLaneKind.Track : BikeLaneKind.Lane, Dir = dir, Source = Provenance.Mapped, Evidence = ev };
        }
    }
}
