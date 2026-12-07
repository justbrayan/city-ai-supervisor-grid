// Validation of the loaded map (2026-12-02): geographic bounds, how much of the imported data the active map holds, and
// whether any section or navigation connection is missing or disconnected beyond what the source data itself shows.
// The converter's metadata (map-metadata.json "counts" / "networks") is the reference: the OSM extract really has a few
// separate pieces (e.g. a footpath that only connects outside the bounding box), so those are EXPECTED, not errors.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Text;
using STP.Core.Nav;
using STP.Core.Sim;

namespace STP.Core.Map
{
    public sealed class MapValidationReport
    {
        public readonly List<string> Lines = new List<string>();
        public readonly List<string> Problems = new List<string>();
        public bool Ok => Problems.Count == 0;
        public int Segments, Roads, SharedWays, Buildings, Businesses, Restaurants, Nodes, SignalNodes;
        public int Sidewalks, Corners, Crossings, PedPlaces, PedEdges, RobotPlaces, RobotEdges;
        public int CarComponents, FootComponents, RobotComponents, PedNetComponents, RobotNetComponents;
        public float PedLargestShare, RobotLargestShare;
        public int BikeLanes, BikeMapped, BikeInferred, BikeLinks, BikeJunctionLinks, BikeEndsEdge, BikeEndsMapped, BikeWalkOverlaps, BikeOutsideCarriageway, BikeOnProhibited;
        public float BikeKmMapped, BikeKmInferred;
        public readonly List<string> BikeStreets = new List<string>();   // "Name: mapped 2 sides … / inferred …"
        public override string ToString() { var sb = new StringBuilder(); foreach (var l in Lines) sb.AppendLine(l); foreach (var p in Problems) sb.AppendLine("PROBLEM: " + p); sb.Append(Ok ? "Map validation: OK" : "Map validation: " + Problems.Count + " problem(s)"); return sb.ToString(); }
    }

    public static class MapValidation
    {
        public static MapValidationReport Run(Simulation sim)
        {
            var R = new MapValidationReport(); var map = sim.Map; var full = sim.Full; var me = map.Meta;
            // bounds
            Vector2 lo = new Vector2(float.MaxValue), hi = new Vector2(float.MinValue);
            foreach (var s in map.Segments.Values) foreach (var p in s.Points) { lo = Vector2.Min(lo, p); hi = Vector2.Max(hi, p); }
            foreach (var b in map.Buildings) foreach (var p in b.Footprint) { lo = Vector2.Min(lo, p); hi = Vector2.Max(hi, p); }
            R.Lines.Add(string.Format("Bounds (source): lat {0:0.00000}…{1:0.00000}, lon {2:0.00000}…{3:0.00000} · {4:0} × {5:0} m", me.MinLat, me.MaxLat, me.MinLon, me.MaxLon, me.WidthM, me.HeightM));
            double laLo, onLo, laHi, onHi; Projection.ToLatLon(me, lo, out laLo, out onLo); Projection.ToLatLon(me, hi, out laHi, out onHi);
            R.Lines.Add(string.Format("Loaded geometry extent: x {0:0}…{1:0} m, y {2:0}…{3:0} m ({4:0} × {5:0} m; lat {6:0.00000}…{7:0.00000}, lon {8:0.00000}…{9:0.00000}). Streets that leave the square end at its edge (MapSquare).", lo.X, hi.X, lo.Y, hi.Y, hi.X - lo.X, hi.Y - lo.Y, laLo, laHi, onLo, onHi));
            // counts
            R.Segments = map.Segments.Count; R.Roads = map.Segments.Values.Count(s => s.IsRoad); R.SharedWays = map.Segments.Values.Count(s => s.Shared);
            R.Buildings = map.Buildings.Count; R.Businesses = map.Businesses.Count; R.Restaurants = sim.Restaurants.All.Count; R.Nodes = map.Nodes.Count; R.SignalNodes = map.Nodes.Values.Count(n => n.Signal);
            R.Sidewalks = sim.PedNet.Edges.Count(e => e.Kind == EdgeKind.Along && (e.Twin < 0 || e.Twin > e.Id)); R.Corners = sim.PedNet.Edges.Count(e => e.Kind == EdgeKind.Corner && (e.Twin < 0 || e.Twin > e.Id)); R.Crossings = sim.PedNet.Edges.Count(e => e.Kind == EdgeKind.Crossing && (e.Twin < 0 || e.Twin > e.Id));
            R.PedPlaces = sim.PedNet.Places.Count; R.PedEdges = sim.PedNet.Edges.Count; R.RobotPlaces = sim.RobotNet.Places.Count; R.RobotEdges = sim.RobotNet.Edges.Count;
            R.Lines.Add(string.Format("Streets: {0} segments ({1} with car traffic, {2} shared lanes / footpaths) · {3} graph nodes ({4} signal) · {5} buildings · {6} businesses ({7} robot restaurants)", R.Segments, R.Roads, R.SharedWays, R.Nodes, R.SignalNodes, R.Buildings, R.Businesses, R.Restaurants));
            R.Lines.Add(string.Format("Pedestrian network: {0} walkway pieces, {1} corners, {2} crossings → {3} places / {4} directed edges · Robot network: {5} places / {6} edges", R.Sidewalks, R.Corners, R.Crossings, R.PedPlaces, R.PedEdges, R.RobotPlaces, R.RobotEdges));
            // completeness against the source data
            // [UNITY CHANGE] the square crop (MapSquare) removes what lies outside and adds the pieces / edge nodes of cut streets
            var sq = full.Square; int sD = sq?.SegmentsDropped ?? 0, sA = sq?.SegmentsAdded ?? 0, nD = sq?.NodesDropped ?? 0, nA = sq?.NodesAdded ?? 0, bD = sq?.BuildingsDropped ?? 0, zD = sq?.BusinessesDropped ?? 0;
            if (sq != null) R.Lines.Add(string.Format("Square map {0:0.0} × {0:0.0} m: {1} streets cut at the edge, {2} outside dropped; {3} buildings, {4} businesses outside dropped", sq.Size, sq.SegmentsCut, sD, bD, zD));
            Check(R, "street segments", R.Segments, Src(me, "street_segments", full.Segments.Count + sD - sA) - sD + sA);
            Check(R, "buildings", R.Buildings, Src(me, "buildings", full.Buildings.Count + bD) - bD);
            Check(R, "businesses", R.Businesses, Src(me, "businesses", full.Businesses.Count + zD) - zD);
            Check(R, "graph nodes", R.Nodes, Src(me, "graph_nodes", full.Nodes.Count + nD - nA) - nD + nA);
            int missingFoot = full.FootEdges.Count(id => !map.FootEdges.Contains(id)), unbuilt = map.FootEdges.Count(id => !sim.PedNet.Edges.Any(e => e.Seg == id));
            if (missingFoot > 0) R.Problems.Add(missingFoot + " foot-network segments of the source are missing from the loaded map");
            R.Lines.Add("Foot segments without any walkway in the pedestrian network: " + unbuilt + (unbuilt > 0 ? " (every side narrower than " + sim.Cfg.MinPersonWalkway + " m between buildings)" : ""));
            // connectivity
            R.CarComponents = sim.CarGraph.Components(); R.FootComponents = sim.FootGraph.Components(); R.RobotComponents = sim.RobotGraph.Components();
            float share; R.PedNetComponents = WalkComponents(sim.PedNet, out share); R.PedLargestShare = share; R.RobotNetComponents = WalkComponents(sim.RobotNet, out share); R.RobotLargestShare = share;
            R.Lines.Add(string.Format("Connectivity: car graph {0} part(s), foot graph {1}, robot graph {2} (source data: car {3}, foot {4}, robot {5}) · pedestrian walk network {6} part(s), largest {7:0.0}% of places · robot walk network {8}, largest {9:0.0}%",
                R.CarComponents, R.FootComponents, R.RobotComponents, Comp(me, "car"), Comp(me, "foot"), Comp(me, "robot"), R.PedNetComponents, R.PedLargestShare * 100, R.RobotNetComponents, R.RobotLargestShare * 100));
            if (Comp(me, "foot") > 0 && R.FootComponents > Comp(me, "foot")) R.Problems.Add("foot graph has " + R.FootComponents + " parts, the source data has " + Comp(me, "foot") + ": connections lost in import");
            if (Comp(me, "car") > 0 && R.CarComponents > Comp(me, "car")) R.Problems.Add("car graph has " + R.CarComponents + " parts, the source data has " + Comp(me, "car"));
            if (R.PedLargestShare < 0.9f) R.Problems.Add(string.Format("pedestrian walk network: largest connected part holds only {0:0}% of places", R.PedLargestShare * 100));
            if (R.Restaurants == 0) R.Problems.Add("no restaurant can dispatch robots");
            Bikes(R, sim);
            return R;
        }

        /// <summary>Bicycle lanes: where they are, mapped vs inferred, links across junctions, and that no walkway of either network
        /// overlaps a bike lane (people / robots may only cross lanes on zebras).</summary>
        static void Bikes(MapValidationReport R, Simulation sim)
        {
            var B = sim.Map.Bikes;
            R.BikeLanes = B.Lanes.Count; R.BikeMapped = B.Lanes.Count(l => l.Source == Provenance.Mapped); R.BikeInferred = R.BikeLanes - R.BikeMapped;
            R.BikeKmMapped = B.Lanes.Where(l => l.Source == Provenance.Mapped).Sum(l => Polyline.Length(l.Pts)) / 1000f; R.BikeKmInferred = B.Lanes.Where(l => l.Source != Provenance.Mapped).Sum(l => Polyline.Length(l.Pts)) / 1000f;
            R.BikeLinks = B.Links.Count; R.BikeJunctionLinks = B.Links.Count(k => k.Junction); R.BikeEndsEdge = B.EndsAtMapEdge; R.BikeEndsMapped = B.EndsAsMapped;
            R.BikeOutsideCarriageway = B.Lanes.Count(l => Math.Abs(l.Offset - l.Seg.CarOffset) + l.Width / 2 > l.Seg.CarriagewayW / 2 + 0.01);
            R.BikeOnProhibited = B.Lanes.Count(l => BikeNetwork.Prohibited(l.Seg) || l.Seg.Shared);
            foreach (var g in B.Lanes.GroupBy(l => !string.IsNullOrEmpty(l.Seg.NameEn) ? l.Seg.NameEn : l.Seg.Name ?? l.Seg.Id).OrderByDescending(g => g.Sum(l => Polyline.Length(l.Pts))))
            {
                float m = g.Where(l => l.Source == Provenance.Mapped).Sum(l => Polyline.Length(l.Pts)), a = g.Where(l => l.Source != Provenance.Mapped).Sum(l => Polyline.Length(l.Pts));
                var kinds = string.Join(", ", g.Select(l => l.Kind.ToString().ToLower()).Distinct());
                R.BikeStreets.Add(string.Format("{0} ({1}, {2}): {3:0} m mapped{4}", g.Key, g.First().Seg.Highway, kinds, m, a > 0 ? string.Format(" + {0:0} m inferred", a) : ""));
            }
            // separation: sample each walkway band (centre and both edges) and test against every lane band
            foreach (var net in new[] { sim.PedNet, sim.RobotNet })
                foreach (var e in net.Edges)
                {
                    if (e.Kind == EdgeKind.Crossing || (e.Twin >= 0 && e.Twin < e.Id)) continue;
                    float L = Polyline.Length(e.Pts); bool hit = false; BikeLane hl = null; Vector2 hq = default;
                    for (float d = 0.5f; d < L - 0.5f && !hit; d += 1f)
                    {
                        Vector2 dir; var c = Polyline.At(e.Pts, d, out dir); var n = Polyline.Left(dir) * Math.Max(0, e.Width / 2 - 0.05f);
                        foreach (var q in new[] { c, c + n, c - n })
                            foreach (var l in B.Lanes) { float dist; Polyline.Project(l.Pts, q, out dist); if (dist < l.Width / 2 - 0.05f) { hit = true; hl = l; hq = q; break; } }
                    }
                    if (hit) { R.BikeWalkOverlaps++; if (R.BikeWalkOverlaps <= 14) R.Lines.Add("  overlap: " + (net == sim.PedNet ? "pedestrian " : "robot ") + e.Kind + " " + e.Seg + " w=" + e.Width.ToString("0.0") + " node " + e.Node + " x lane of " + hl.Seg.Id + " " + hl.Seg.NameEn + " side " + hl.Side + " " + hl.From.ToString("0.0") + "-" + hl.To.ToString("0.0") + " of " + Polyline.Length(hl.Seg.Points).ToString("0.0") + " at " + hq.X.ToString("0.0") + "," + hq.Y.ToString("0.0")); }
                }
            R.Lines.Add(string.Format("Bike lanes: {0} lanes on {1} streets ({2} mapped = {3:0.00} km from OSM tags, {4} inferred = {5:0.00} km) · {6} links ({7} across junctions) · ends without continuation: {8} at the map edge, {9} where OSM's lane stops (each given a merge transition) · walkways overlapping a bike lane: {10}",
                R.BikeLanes, R.BikeStreets.Count, R.BikeMapped, R.BikeKmMapped, R.BikeInferred, R.BikeKmInferred, R.BikeLinks, R.BikeJunctionLinks, R.BikeEndsEdge, R.BikeEndsMapped, R.BikeWalkOverlaps));
            R.Lines.Add("  junction turns linked: " + B.TurnLinks + " · lane ends with a merge transition: " + B.Transitions.Count + " · unresolved lane ends: " + B.Unresolved);   // [UNITY CHANGE 2026-12-05]
            foreach (var t in B.Transitions) R.Lines.Add("  transition: " + t.Lane.Seg.Id + " " + t.Lane.Seg.NameEn + " side " + t.Lane.Side + " at node " + t.Node + " — " + t.Reason);
            if (B.Unresolved > 0) R.Problems.Add(B.Unresolved + " bike-lane end(s) inside the map with no link or transition");
            foreach (var l in R.BikeStreets) R.Lines.Add("  · " + l);
            foreach (var nt in B.Notes) R.Lines.Add("  note: " + nt);
            if (R.BikeWalkOverlaps > 0) R.Problems.Add(R.BikeWalkOverlaps + " walkway edge(s) overlap a bike lane");
            if (R.BikeOutsideCarriageway > 0) R.Problems.Add(R.BikeOutsideCarriageway + " bike lane(s) extend beyond the carriageway");
            if (R.BikeOnProhibited > 0) R.Problems.Add(R.BikeOnProhibited + " bike lane(s) on a street where OSM says bicycle=no or on a shared way");
        }

        static int Src(MapMeta me, string k, int fallback) { int v; return me.SourceCounts.TryGetValue(k, out v) ? v : fallback; }
        static int Comp(MapMeta me, string k) { int v; return me.SourceComponents.TryGetValue(k, out v) ? v : 0; }
        static void Check(MapValidationReport R, string what, int got, int want) { if (got != want) R.Problems.Add("loaded " + got + " " + what + ", the source has " + want); }

        /// <summary>Connected parts of a walk network (edges treated as undirected) and the share of places in the largest.</summary>
        public static int WalkComponents(WalkNetwork net, out float largestShare)
        {
            var adj = new List<int>[net.Places.Count]; for (int i = 0; i < adj.Length; i++) adj[i] = new List<int>();
            foreach (var e in net.Edges) { adj[e.From].Add(e.To); adj[e.To].Add(e.From); }
            var seen = new bool[adj.Length]; int parts = 0, best = 0;
            for (int i = 0; i < adj.Length; i++)
            {
                if (seen[i] || adj[i].Count == 0) continue; parts++; int n = 0; var st = new Stack<int>(); st.Push(i); seen[i] = true;
                while (st.Count > 0) { var k = st.Pop(); n++; foreach (var m in adj[k]) if (!seen[m]) { seen[m] = true; st.Push(m); } }
                if (n > best) best = n;
            }
            int used = adj.Count(l => l.Count > 0); largestShare = used > 0 ? (float)best / used : 0; return parts;
        }
    }
}
