// Headless first-slice checks (mirror of Assets/Tests/EditMode/FirstSliceTests.cs, without NUnit / Unity).
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using STP.Core;
using STP.Core.Grid;
using STP.Core.Map;
using STP.Core.Nav;
using STP.Core.Sim;

static class Program
{
    static int fails;
    static void Check(string name, bool ok, string detail = "") { Console.WriteLine((ok ? "  PASS " : "  FAIL ") + name + (detail != "" ? "  — " + detail : "")); if (!ok) fails++; }

    static MapSources Src(string dir) => new MapSources
    {
        StreetNetwork = File.ReadAllText(Path.Combine(dir, "street-network.json")), PedestrianNetwork = File.ReadAllText(Path.Combine(dir, "pedestrian-network.json")),
        Buildings = File.ReadAllText(Path.Combine(dir, "buildings.json")), Businesses = File.ReadAllText(Path.Combine(dir, "businesses.json")),
        Metadata = File.ReadAllText(Path.Combine(dir, "map-metadata.json")),
        LandUse = File.Exists(Path.Combine(dir, "landuse.json")) ? File.ReadAllText(Path.Combine(dir, "landuse.json")) : null
    };

    static int Main(string[] args)
    {
        string dir = args.Length > 0 ? args[0] : Path.Combine(AppContext.BaseDirectory, "../../../../../Assets/StreamingAssets/Map");
        var src = Src(dir);
        Func<int, int, Simulation> NewSim = (seed, people) => Simulation.CreateFirstSlice(src, new SimConfig { Seed = seed }, new FirstSliceSpec { People = people });

        if (Environment.GetEnvironmentVariable("STP_WIDTHS") != null) { WidthProbe(src); return 0; }
        if (Environment.GetEnvironmentVariable("STP_EDGES") != null)
        {   // debugging: walk-network edges near a point
            var ea = Environment.GetEnvironmentVariable("STP_EDGES").Split(','); var eq = new Vector2(float.Parse(ea[0]), float.Parse(ea[1]));
            var es = Simulation.CreateFullMap(src, new SimConfig { Seed = 7 });
            foreach (var e in es.PedNet.Edges) { float d; Polyline.Project(e.Pts, eq, out d); if (d < 25 && (e.Twin < 0 || e.Twin > e.Id)) { var g = es.Map.Segments.ContainsKey(e.Seg) ? es.Map.Segments[e.Seg] : null; Console.WriteLine(e.Kind + " " + e.Seg + " w " + e.Width.ToString("0.0") + " d " + d.ToString("0.0") + " L " + e.Length.ToString("0") + " from " + e.Pts[0] + " to " + e.Pts[e.Pts.Count - 1] + (g != null ? " lvl " + g.FitLevel + " nowalk " + g.NoWalkSide + " cw " + g.CarriagewayW.ToString("0.0") + " clear " + g.ClearLeft.ToString("0.0") + "/" + g.ClearRight.ToString("0.0") : "")); } }
            return 0;
        }
        if (Environment.GetEnvironmentVariable("STP_PROBE") != null) { Probe(src, Environment.GetEnvironmentVariable("STP_PROBE")); return 0; }
        Console.WriteLine("1-2 map import");
        var cfg = new SimConfig(); var m0 = MapLoader.Load(src, cfg.Dims, false);
        Check("counts 199/221/439/217/5 (source, before the square crop)", m0.Nodes.Count == 199 && m0.Segments.Count == 221 && m0.Buildings.Count == 439 && m0.Businesses.Count == 217 && m0.TurnRestrictions.Count == 5,
            m0.Nodes.Count + "/" + m0.Segments.Count + "/" + m0.Buildings.Count + "/" + m0.Businesses.Count + "/" + m0.TurnRestrictions.Count);
        var m = MapLoader.Load(src, cfg.Dims);
        {   // [UNITY CHANGE] square playable map (MapSquare)
            var q = m.Square; Console.WriteLine("    square: " + q.Size.ToString("0.0") + " m (source box " + m.Meta.WidthM + " × " + m.Meta.HeightM + " m), x " + q.Min.X.ToString("0.0") + "…" + q.Max.X.ToString("0.0") + ", y " + q.Min.Y.ToString("0.0") + "…" + q.Max.Y.ToString("0.0") + "; " + q.SegmentsCut + " streets cut, " + q.SegmentsDropped + " dropped, " + q.SegmentsAdded + " extra pieces; nodes −" + q.NodesDropped + " +" + q.NodesAdded + "; buildings −" + q.BuildingsDropped + ", businesses −" + q.BusinessesDropped + "; " + m.Segments.Count + " segments, " + m.Buildings.Count + " buildings, " + m.Businesses.Count + " businesses");
            Check("square: a perfect square, centred, the shorter side of the source box (true scale, nothing stretched)", Math.Abs((q.Max.X - q.Min.X) - (q.Max.Y - q.Min.Y)) < 1e-3 && q.Centre.Length() < 1e-3 && Math.Abs(q.Size - Math.Min(m.Meta.WidthM, m.Meta.HeightM)) < 0.01);
            float eps = 0.01f; var inside = new Func<System.Numerics.Vector2, bool>(p => p.X >= q.Min.X - eps && p.X <= q.Max.X + eps && p.Y >= q.Min.Y - eps && p.Y <= q.Max.Y + eps);
            Check("square: every street, business and building centre inside it; land use clipped to it", m.Segments.Values.All(g => g.Points.All(inside)) && m.Businesses.All(z => inside(z.P)) && m.Buildings.All(b => inside(b.Centroid)) && m.LandUse.All(a => a.Polygon.All(inside)));
            // streets inside the square keep their geometry and connections: every source segment wholly inside is unchanged
            int same = 0, whole = 0; foreach (var g0 in m0.Segments.Values) if (g0.Points.All(q.Contains)) { whole++; MapSegment g; if (m.Segments.TryGetValue(g0.Id, out g) && g.A == g0.A && g.B == g0.B && g.Points.Count == g0.Points.Count) same++; }
            Check("square: streets inside it unchanged (geometry, end nodes, ids)", same == whole, same + "/" + whole);
            Check("square: cut streets end at the edge on a map-edge node (cars enter / leave there)", m.Segments.Values.Where(g => g.A < 0 || g.B < 0).All(g => (g.A >= 0 || !m.Nodes[g.A].InBounds) && (g.B >= 0 || !m.Nodes[g.B].InBounds)) && m.Nodes.Values.Where(n => n.Id < 0).All(n => Math.Abs(n.P.X) >= q.Max.X - 0.01f || Math.Abs(n.P.Y) >= q.Max.Y - 0.01f));
        }
        float worst = m.Nodes.Values.Max(n => Vector2.Distance(Projection.ToLocal(m.Meta, n.Lat, n.Lon), n.P) - (m.Straightened.Moved.Contains(n.Id) ? Straighten.Tolerance : 0));
        Check("lat/lon re-projection < 0.5 m (nodes moved by Straighten: within its 1.5 m tolerance more)", worst < 0.5f, "worst " + worst.ToString("0.000") + " m");
        {   // [UNITY CHANGE 2026-12-03] slight bends straightened in the map data
            var sr = m0.Straightened; Console.WriteLine("    straighten: points " + sr.PointsBefore + " → " + sr.PointsAfter + ", " + sr.SegmentsChanged + " segments simplified, " + sr.NodesMoved + " through-nodes aligned, largest shift " + sr.MaxShift.ToString("0.00") + " m");
            Check("straighten: slight bends removed (≥ 10 % fewer shape points), no point moved more than 1.5 m", sr.PointsAfter <= sr.PointsBefore * 0.9 && sr.MaxShift <= Straighten.Tolerance + 1e-3f, sr.PointsBefore + " → " + sr.PointsAfter + ", max " + sr.MaxShift.ToString("0.00") + " m");
            int kept = 0, bends = 0; foreach (var g in m0.Segments.Values) for (int i = 1; i + 1 < g.Points.Count; i++) { bends++; var u = Vector2.Normalize(g.Points[i] - g.Points[i - 1]); var w = Vector2.Normalize(g.Points[i + 1] - g.Points[i]); if (Vector2.Dot(u, w) < 0.99985f) kept++; }
            Check("straighten: every shape point left is a real bend (turns ≥ 1°; ≥ 1.5 m off the straight line)", kept == bends, kept + "/" + bends);
            Check("straighten: junctions, crossings and signals never moved; every segment still ends on its nodes", m0.Nodes.Values.All(n => !sr.Moved.Contains(n.Id) || (n.Segments.Count == 2 && !n.Crossing && !n.Signal)) && m0.Segments.Values.All(g => g.Points[0] == m0.Nodes[g.A].P && g.Points[g.Points.Count - 1] == m0.Nodes[g.B].P));
        }
        double lenErr = m.Segments.Values.Max(s => Math.Abs(s.Length - Polyline.Length(s.Points)) / Math.Max(1, s.Length));
        Check("segment lengths match converter (proportions)", lenErr < 0.01, "worst relative error " + lenErr.ToString("0.0000"));
        Check("OSM ids + attribution kept", m.Segments["w488788633_92"].OsmWay == 488788633 && m.Meta.Attribution == "© OpenStreetMap contributors");
        {   // [UNITY CHANGE] sidewalk capacity and the road → sidewalk → buildings layout (BuildingClearance.Fit)
            var D = cfg.Dims; int sides = 0, twoOk = 0, mixOk = 0, gaps = 0, intoBld = 0, sharedN = 0, sharedOk = 0, unlisted = 0;
            foreach (var g in m.Segments.Values.Where(g => m.FootEdges.Contains(g.Id)))
            {
                if (g.Shared) { sharedN++; if (g.SharedW >= D.TwoPeopleWalkway - 1e-3) sharedOk++; else if (!m.SidewalkNotes.Any(n => n.StartsWith(g.Id + " "))) unlisted++; continue; }
                foreach (int sd in new[] { 1, -1 })
                {
                    if (sd == g.NoWalkSide) continue;
                    sides++; double w = g.SideW(sd);
                    if (w >= D.TwoPeopleWalkway - 1e-3) twoOk++; else if (!m.SidewalkNotes.Any(n => n.StartsWith(g.Id + " "))) unlisted++;
                    if (w >= D.MixedWalkway - 1e-3) mixOk++;
                    if (w > 0 && Math.Abs(g.SideOffset(sd) - g.SideW(sd) / 2 - g.Kerb(sd)) > 1e-3) gaps++;   // the sidewalk starts at the kerb
                    double clear = sd > 0 ? g.ClearLeft : g.ClearRight; if (w > 0 && g.Kerb(sd) + w > clear - 0.2 + 1e-3) intoBld++;   // and ends before the buildings
                }
            }
            Console.WriteLine("    sidewalks: " + twoOk + "/" + sides + " road sides fit two people side by side (" + mixOk + " also one person + two robots), shared ways " + sharedOk + "/" + sharedN + "; " + m.SidewalkNotes.Count + " narrower (buildings too close), " + m.WidthNotes.Count + " carriageways capped");
            foreach (var n in m.SidewalkNotes) Console.WriteLine("      narrow: " + n);
            Check("sidewalks: two people side by side (" + D.TwoPeopleWalkway.ToString("0.00") + " m) on ≥ 95% of walkways; every narrower one is listed with its reason", twoOk + sharedOk >= 0.95 * (sides + sharedN) && unlisted == 0, (twoOk + sharedOk) + "/" + (sides + sharedN) + ", unlisted " + unlisted);
            Check("sidewalks: one person + two robots (" + D.MixedWalkway.ToString("0.00") + " m) on ≥ 85% of road sides", mixOk >= 0.85 * sides, mixOk + "/" + sides);
            Check("layout: each sidewalk starts at the kerb (no gap) and ends before the buildings", gaps == 0 && intoBld == 0, gaps + " gaps, " + intoBld + " into buildings");
            Check("layout: carriageway shifts stay small (lanes line up at junctions)", m.Segments.Values.All(g => Math.Abs(g.CarOffset) <= BuildingClearance.MaxCarShift + 1e-6));
        }

        Console.WriteLine("3 slice + networks");
        var sim = NewSim(7, 12);
        var c = sim.Map.Nodes[109427633];
        Console.WriteLine("    slice: " + sim.Map.Segments.Count + " segments, " + sim.Map.Nodes.Count + " nodes, " + sim.Map.Buildings.Count + " buildings, " + sim.Restaurants.All.Count + " restaurants (" + string.Join(", ", sim.Restaurants.All.Select(r => r.Name)) + ")");
        Console.WriteLine("    walk networks: people " + sim.PedNet.Edges.Count + " edges, robots " + sim.RobotNet.Edges.Count + " edges; robot streets: " + string.Join(", ", sim.Map.Segments.Values.Where(s => StreetGraphs.RobotAllowed(sim.Map, s, cfg.Dims)).Select(s => s.Id)));
        foreach (var s in sim.Map.Segments.Values) Console.WriteLine("      " + s.Id + " " + (s.NameEn != "" ? s.NameEn : s.Highway) + (s.Shared ? " shared " + s.SharedW.ToString("0.0") : " sides L " + s.SideW(1).ToString("0.00") + " R " + s.SideW(-1).ToString("0.00")) + " clear " + s.ClearLeft.ToString("0.0") + "/" + s.ClearRight.ToString("0.0"));
        Check("mapped signal, 4 arms", c.Signal && c.Segments.Count == 4);
        Check("foot / robot networks connected", sim.FootGraph.Components() == 1 && sim.RobotGraph.Components() == 1, sim.FootGraph.Components() + " / " + sim.RobotGraph.Components());
        var back = sim.CarGraph.Path(602243501, 64849283);
        Check("one-way N. Maoming Rd never driven backwards", back == null || !back.Any(e => e.seg.Id == "w240666069_27"));
        Check("signalised zebra at the junction (people + robots)", sim.PedNet.Edges.Any(e => e.Kind == EdgeKind.Crossing && e.Signalised && e.Node == 109427633) && sim.RobotNet.Edges.Any(e => e.Kind == EdgeKind.Crossing && e.Signalised));
        Check("robot walkways ≥ 1.8 m", sim.RobotNet.Edges.Where(e => e.Kind == EdgeKind.Along).All(e => e.Width >= cfg.Dims.MinRobotWalkway - 1e-3));
        Check("pedestrian walk network fully reachable", Reachable(sim.PedNet) == sim.PedNet.Places.Count, Reachable(sim.PedNet) + "/" + sim.PedNet.Places.Count);
        foreach (var pl in sim.PedNet.Places) if (!Seen.Contains(pl.Id)) Console.WriteLine("      unreachable place " + pl.Id + " seg " + pl.Seg + " node " + pl.Node + " side " + pl.Side + " out " + sim.PedNet.Out[pl.Id].Count + " (node degree " + sim.Map.Nodes[pl.Node].Segments.Count + ")");

        Console.WriteLine("8 walkways vs buildings");
        int bad = 0; string firstBad = "";
        foreach (var net in new[] { sim.PedNet, sim.RobotNet })
            foreach (var e in net.Edges)
                for (float s = 0; s <= e.Length; s += 1f) { Vector2 d; var p = Polyline.At(e.Pts, s, out d); foreach (var b in sim.Map.Buildings) if (Polyline.PointInPolygon(p, b.Footprint)) { bad++; if (firstBad == "") firstBad = net.Mode + " " + e.Kind + " " + e.Seg + " in " + b.Id; } }
        Check("no walkway / corner / zebra point inside a building", bad == 0, bad + " samples " + firstBad);

        Console.WriteLine("4-7, 9-10 15-minute run");
        var r = sim.Robots[0];
        Check("robot home is a mapped restaurant (Sproutworks)", sim.Delivery.OrderRestaurant != null && sim.Delivery.OrderRestaurant.Business.NameEn == "Sproutworks", sim.Delivery.OrderRestaurant?.Name);
        Check("deliverable buildings > 3", sim.Delivery.Destinations.Count > 3, sim.Delivery.Destinations.Count.ToString());
        Check("12 people spawned", sim.Peds.Count == 12, sim.Peds.Count.ToString());
        int redStarts = 0, overlaps = 0, inBuilding = 0, passing = 0, waits = 0, robotSignal = 0; var lifes = new HashSet<RobotLife>();
        var was = new Dictionary<Agent, bool>(); var stuck = new Dictionary<Agent, double>(); double maxStill = 0; string maxStillWho = "";
        bool trace = Environment.GetEnvironmentVariable("STP_TRACE") == "1";
        sim.Run(900, s =>
        {
            if (trace && s.Ticks % 200 == 0)
            {
                Console.WriteLine($"   t={s.Time:0} {r.Label} {r.Life} '{r.Status}' pos=({r.Pos.X:0.0},{r.Pos.Y:0.0}) leg {r.Leg}/{r.Route?.Count} edge {(r.HasRoute ? r.Edge.Kind + " " + r.Edge.Seg + " w=" + r.Edge.Width.ToString("0.0") : "-")} S={r.S:0.0} lat={r.Lat:0.00}/{r.LatTarget:0.00} blockT={r.BlockT:0.0}");
                foreach (var p in s.Peds.Where(q => Vector2.Distance(q.Pos, r.Pos) < 4)) Console.WriteLine($"      {p.Label} '{p.Status}' d={Vector2.Distance(p.Pos, r.Pos):0.00} lat={p.Lat:0.00}/{p.LatTarget:0.00} max={(p.HasRoute ? p.MaxLat : 0):0.00} edge {(p.HasRoute ? p.Edge.Kind + " " + p.Edge.Seg : "-")} still={p.StillT:0}");
            }
            lifes.Add(r.Life);
            foreach (var a in s.Peds.Cast<Agent>().Concat(s.Robots))
            {
                bool now = a.HasRoute && a.Edge.Kind == EdgeKind.Crossing && a.Crossing; bool before; was.TryGetValue(a, out before);
                if (now && !before && a.Edge.Signalised) { if (s.Signals.WalkLeft(a.Edge.Node, a.Edge.Seg, s.Time) <= 0) redStarts++; if (a == r) robotSignal++; }
                was[a] = now;
                foreach (var b in s.Map.Buildings) if (Polyline.PointInPolygon(a.Pos, b.Footprint)) inBuilding++;
                if (a.HasRoute && a.StillT > maxStill) { maxStill = a.StillT; maxStillWho = a.Label + " " + a.Status; }
            }
            foreach (var p in s.Peds)
            {
                if (!PedestrianController.IsParked(r) && Vector2.Distance(p.Pos, r.Pos) < p.Radius + r.Radius - 0.05f) overlaps++;
                if (p.Status == "PASSING") passing++; if (p.Status.StartsWith("WAITING: NO ROOM") || p.Status == "WAITING: ROBOT") { waits++; if (Environment.GetEnvironmentVariable("STP_PWAIT") != null && s.Ticks % 10 == 0) { float f0, s0; Motion.Relative(p, r.Pos, out f0, out s0); Console.WriteLine($"      W {p.Label} '{p.Status}' w={p.Edge.Width:0.0} {p.Edge.Kind} lat={p.Lat:0.00} maxlat={p.MaxLat:0.00} rob f={f0:0.0} s={s0:0.00} rlat={r.Lat:0.00} rstat='{r.Status}' rdot={Vector2.Dot(p.Dir, r.Dir):0.0} same={(r.HasRoute && r.Edge.Seg == p.Edge.Seg)}"); } }
            }
        });
        foreach (var e in sim.Events.Where(e => !e.Contains("PEOPLE")).Take(40)) Console.WriteLine("      " + e);
        Check("≥ 2 deliveries in 15 min", sim.Delivery.Delivered >= 2, sim.Delivery.Delivered + " delivered, robot " + r.Deliveries);
        Check("full lifecycle Assigned→Delivering→Returning→Available", lifes.SetEquals(new[] { RobotLife.Available, RobotLife.Assigned, RobotLife.Delivering, RobotLife.Returning }) || (lifes.Contains(RobotLife.Assigned) && lifes.Contains(RobotLife.Delivering) && lifes.Contains(RobotLife.Returning) && lifes.Contains(RobotLife.Available)), string.Join(",", lifes));
        Check("robot never disappears", sim.Robots.Count == 1);
        Check("returned + available events", sim.Events.Any(e => e.Contains("RETURN")) && sim.Events.Any(e => e.Contains("AVAILABLE")));
        Check("nobody starts a signalised zebra without walk time", redStarts == 0, redStarts + " (robot used signalised zebras " + robotSignal + "×)");
        Check("no person inside the robot", overlaps == 0, overlaps.ToString());
        Check("nobody inside a building", inBuilding == 0, inBuilding.ToString());
        Check("people reacted to the robot (passed / waited)", passing + waits > 0, "passing " + passing + ", waiting " + waits + " samples");
        Check("people have independent destinations", sim.Peds.All(p => p.Trips > 0 || p.HasRoute), string.Join(" ", sim.Peds.Select(p => p.Trips)));
        Console.WriteLine("    longest still agent with a route: " + maxStill.ToString("0") + " s (" + maxStillWho + ")");

        Console.WriteLine("8 obstacle + Grid observation");
        var so = NewSim(7, 0); var ro = so.Robots[0]; so.Run(5);
        if (!ro.HasRoute) Check("robot under way after 5 s", false);
        else
        {
            int leg = Math.Min(ro.Route.Count - 1, ro.Leg + 2);
            while (so.RobotNet.Edges[ro.Route[leg].Edge].Kind != EdgeKind.Along && leg + 1 < ro.Route.Count) leg++;
            var van = so.AddObstacle(new WalkNetwork.Spot { Edge = ro.Route[leg].Edge, At = (ro.Route[leg].From + ro.Route[leg].To) / 2 });
            float minGap = float.MaxValue; so.Run(600, s => minGap = Math.Min(minGap, Vector2.Distance(ro.Pos, van.P) - van.Radius - ro.Radius));
            Check("never drove into the van", minGap > 0, "closest gap " + minGap.ToString("0.00") + " m");
            Check("own sensors marked the walkway blocked", ro.KnownBlocked.Count > 0);
            Check("Grid received the observation", so.Grid.Log.Any(e => e.Tag == "OBSERVE"));
            Check("still delivered by another route", so.Delivery.Delivered >= 1, so.Delivery.Delivered.ToString());
            if (so.Delivery.Delivered < 1) { Console.WriteLine("    DEBUG status " + ro.Status + " life " + ro.Life + " still " + ro.StillT.ToString("0") + " pos " + ro.Pos); foreach (var e in so.Grid.Log.Take(30)) Console.WriteLine("    DEBUG grid " + e.T.ToString("0.0") + " " + e.Tag + " " + e.Text); foreach (var e in so.Events.Take(30)) Console.WriteLine("    DEBUG ev " + e); }
        }

        Console.WriteLine("11 repeated runs");
        var a1 = NewSim(3, 12); var a2 = NewSim(3, 12); a1.Run(300); a2.Run(300);
        Check("deterministic (same seed → same state)", a1.Robots[0].Pos == a2.Robots[0].Pos && a1.Delivery.Delivered == a2.Delivery.Delivered);
        bool okRuns = true; string err = "";
        for (int seed = 10; seed < 13; seed++) { try { var x = NewSim(seed, 12); x.Run(600); if (x.Peds.Count != 12) okRuns = false; } catch (Exception ex) { okRuns = false; err = ex.ToString(); } }
        Check("3 seeds × 10 min without exceptions", okRuns, err);

        Console.WriteLine("13 full imported map (what Unity now loads by default)");
        var full = Simulation.CreateFullMap(src, new SimConfig { Seed = 7 });
        var V = MapValidation.Run(full);
        if (Environment.GetEnvironmentVariable("STP_BIKEDIAG") != null)
        {   // every bike-lane piece, where it starts / ends, and which ends are linked
            var lk = new HashSet<(BikeLane, long)>(); foreach (var k in full.Map.Bikes.Links) { lk.Add((k.A, k.Node)); lk.Add((k.B, k.Node)); }
            foreach (var l in full.Map.Bikes.Lanes)
            {
                float L = Polyline.Length(l.Seg.Points);
                Console.WriteLine("  lane " + l.Seg.Id + " " + l.Seg.NameEn + " " + l.Seg.Highway + " side " + l.Side + " dir " + l.Dir + " " + l.Source + " " + l.From.ToString("0.0") + "-" + l.To.ToString("0.0") + "/" + L.ToString("0.0")
                    + " A " + l.Seg.A + (l.AtA ? (lk.Contains((l, l.Seg.A)) ? " linked" : " OPEN(" + full.Map.Nodes[l.Seg.A].Segments.Count + "," + full.Map.Nodes[l.Seg.A].InBounds + ")") : " CUT")
                    + " B " + l.Seg.B + (l.AtB ? (lk.Contains((l, l.Seg.B)) ? " linked" : " OPEN(" + full.Map.Nodes[l.Seg.B].Segments.Count + "," + full.Map.Nodes[l.Seg.B].InBounds + ")") : " CUT") + " oneway " + l.Seg.Oneway + " cw " + l.Seg.CarriagewayW.ToString("0.0"));
            }
            foreach (var n in full.Map.Bikes.Notes) if (n.Contains("cut")) Console.WriteLine("  " + n);
            foreach (var ln in V.ToString().Split('\n')) if (ln.Contains("ike") || ln.Contains("transition") || ln.Contains("PROBLEM") || ln.Contains("validation")) Console.WriteLine("  " + ln);
            return 0;
        }
        foreach (var l in V.ToString().Split('\n')) Console.WriteLine("     " + l);
        var fq = full.Map.Square;
        Check("full map: every segment / building / business / node inside the square loaded", full.IsFullMap && V.Segments == 221 - fq.SegmentsDropped + fq.SegmentsAdded && V.Buildings == 439 - fq.BuildingsDropped && V.Businesses == 217 - fq.BusinessesDropped && V.Nodes == 199 - fq.NodesDropped + fq.NodesAdded, V.Segments + "/" + V.Buildings + "/" + V.Businesses + "/" + V.Nodes);
        Check("full map: no missing sections or unexpected disconnections", V.Ok, string.Join("; ", V.Problems));
        Check("full map: map geometry and navigation in the same coordinates", full.PedNet.Places.All(pl => { var n = full.Map.Nodes[pl.Node].P; return Vector2.Distance(pl.P, n) < 40; }), "every walk-network node lies within 40 m of its OSM junction");
        var segsVisited = new HashSet<string>(); int fOverlap = 0, fInB = 0; string fErr = ""; var fDiag = new List<string>();
        var bl = full.Map.Buildings.Select(b => (b, lo: new Vector2(b.Footprint.Min(q => q.X), b.Footprint.Min(q => q.Y)), hi: new Vector2(b.Footprint.Max(q => q.X), b.Footprint.Max(q => q.Y)))).ToList();
        int fInBike = 0; var lanes = full.Map.Bikes.Lanes;
        Func<Agent, bool> inBike = a => (!a.HasRoute || a.Net.Edges[a.Route[a.Leg].Edge].Kind != EdgeKind.Crossing) && lanes.Any(l => { float dd; Polyline.Project(l.Pts, a.Pos, out dd); return dd < l.Width / 2 - 0.05f; });
        Func<Vector2, bool> inBld = v => bl.Any(t => v.X >= t.lo.X && v.Y >= t.lo.Y && v.X <= t.hi.X && v.Y <= t.hi.Y && Polyline.PointInPolygon(v, t.b.Footprint));
        try { full.Run(600, s => { if (s.Ticks % 20 != 0) return;
            foreach (var pp in s.Peds) { if (pp.HasRoute) { var sg = s.PedNet.Edges[pp.Route[pp.Leg].Edge].Seg; if (sg != null && s.Map.FootEdges.Contains(sg)) segsVisited.Add(sg); } if (inBld(pp.Pos)) { fInB++; if (fDiag.Count < 8) fDiag.Add(Diag(s, pp, "person")); } foreach (var rr in s.Robots) if (!PedestrianController.IsParked(rr) && Vector2.Distance(pp.Pos, rr.Pos) < pp.Radius + rr.Radius - 0.05f) { fOverlap++;   /* parked robots stand in the restaurant bay, off the walkway (same rule as PedestrianController) */ if (fDiag.Count < 12) fDiag.Add("overlap " + Diag(s, pp, "person") + " vs " + Diag(s, rr, "robot")); } }
            foreach (var pp in s.Peds) if (inBike(pp)) { fInBike++; if (fDiag.Count < 12) fDiag.Add("bike lane " + Diag(s, pp, "person")); }
            foreach (var rr in s.Robots) if (!PedestrianController.IsParked(rr) && inBike(rr)) { fInBike++; if (fDiag.Count < 12) fDiag.Add("bike lane " + Diag(s, rr, "robot")); }
            foreach (var rr in s.Robots) if (inBld(rr.Pos)) { fInB++; if (fDiag.Count < 12) fDiag.Add(Diag(s, rr, "robot")); } }); } catch (Exception ex) { fErr = ex.ToString(); }
        int footSegs = full.Map.FootEdges.Count;
        Check("full map: 10 simulated minutes, no exceptions", fErr == "", fErr);
        Check("full map: people use the whole network", segsVisited.Count >= footSegs / 2, segsVisited.Count + " of " + footSegs + " foot segments walked in 10 min by " + full.Peds.Count + " people");
        Check("full map: robots deliver and stay", full.Delivery.Delivered >= 1 && full.Robots.Count == 3, full.Delivery.Delivered + " delivered, " + full.Robots.Count + " robots");
        Check("full map: nobody inside a building or a robot", fInB == 0 && fOverlap == 0, "in buildings " + fInB + ", person–robot overlaps " + fOverlap + (fDiag.Count > 0 ? " :: " + string.Join(" | ", fDiag) : ""));

        Check("full map: nobody walks or drives in a bike lane (only crosses on zebras)", fInBike == 0, fInBike + " samples");
        Console.WriteLine("14 bicycle lanes");
        var BL = full.Map.Bikes;
        var major = new HashSet<string> { "secondary", "tertiary", "primary" };
        Check("bike lanes exist on major streets from OSM tags", V.BikeMapped > 0 && BL.Lanes.Any(l => l.Source == Provenance.Mapped && major.Contains(l.Seg.Highway)), V.BikeMapped + " mapped lanes");
        Check("every mapped lane is backed by the segment's own cycleway tag; every inferred lane continues a lane of the same street", BL.Lanes.All(l => l.Source == Provenance.Mapped ? l.Seg.Tags.Keys.Any(k => k.StartsWith("cycleway")) : l.Evidence.StartsWith("continues")), "");
        Check("no lanes where OSM says bicycle=no / cycleway=no, on shared lanes or footpaths", V.BikeOnProhibited == 0 && BL.Lanes.All(l => !l.Seg.Tags.Any(t => t.Key.StartsWith("cycleway") && t.Value == "no" && (t.Key == "cycleway:both" || t.Key == "cycleway" || t.Key == "cycleway:" + (l.Side > 0 ? "left" : "right")))), "West Nanjing Rd / West Beijing Rd are bicycle=no in OSM");
        var smallNoData = full.Map.Segments.Values.Where(sg => (sg.Highway == "residential" || sg.Highway == "unclassified") && !sg.Tags.Keys.Any(k => k.StartsWith("cycleway")) && !full.Map.Segments.Values.Any(o => o.Name == sg.Name && !string.IsNullOrEmpty(sg.Name) && o.Tags.Keys.Any(k => k.StartsWith("cycleway") && o.Tags[k] != "no"))).ToList();
        Check("small streets without cycling data keep their layout (no lanes)", smallNoData.All(sg => sg.BikeLanes.Count == 0), smallNoData.Count + " residential / unclassified segments without any cycling tag on their street: " + smallNoData.Count(sg => sg.BikeLanes.Count > 0) + " with lanes");
        Check("lanes follow the street geometry and stay inside the carriageway", V.BikeOutsideCarriageway == 0 && BL.Lanes.All(l => { float L = Polyline.Length(l.Pts); return l.Pts.Count == l.Seg.Points.Count || l.Pts.Count >= 2; }), "outside: " + V.BikeOutsideCarriageway);
        Check("lanes connect across junctions (no unexplained gaps)", V.BikeJunctionLinks > 0 && BL.Links.All(k => Vector2.Distance(k.Pts[0], k.Pts[1]) < 40), V.BikeLinks + " links, " + V.BikeJunctionLinks + " across junctions; ends: " + V.BikeEndsEdge + " at map edge, " + V.BikeEndsMapped + " where the mapped lane stops");
        Check("no walkway of the pedestrian or robot network overlaps a bike lane", V.BikeWalkOverlaps == 0, V.BikeWalkOverlaps + " overlaps");
        var first = Simulation.CreateFirstSlice(src, new SimConfig { Seed = 7 });
        Check("first-slice fixture still builds (bike lanes optional there)", first.PedNet.Edges.Count > 0, first.Map.Bikes.Lanes.Count + " lanes in the slice");

        {   // [UNITY CHANGE] crossings: no duplicate / adjacent parallel zebras for the same crossing
            var xs = full.PedNet.Edges.Where(e => e.Kind == EdgeKind.Crossing).GroupBy(e => (e.Node, e.Seg)).Select(g => g.First()).ToList();
            var dups = new List<string>();
            for (int i = 0; i < xs.Count; i++) for (int j = i + 1; j < xs.Count; j++)
            {
                var x1 = xs[i]; var x2 = xs[j]; var u1 = Vector2.Normalize(x1.Pts[1] - x1.Pts[0]); var u2 = Vector2.Normalize(x2.Pts[1] - x2.Pts[0]);
                if (Math.Abs(Vector2.Dot(u1, u2)) < 0.94f) continue;
                var m1 = (x1.Pts[0] + x1.Pts[1]) / 2; var m2 = (x2.Pts[0] + x2.Pts[1]) / 2; var d = m2 - m1;
                float along = Math.Abs(Vector2.Dot(d, new Vector2(-u1.Y, u1.X))), lat = Math.Abs(Vector2.Dot(d, u1));
                if (along < full.Cfg.Dims.CrossingDuplicateGap && lat < Math.Max(x1.Length, x2.Length) / 2 && !CarRoadBetween(full.Map, m1, m2, x1.Seg, x2.Seg)) dups.Add(x1.Node + "/" + x1.Seg + " ~ " + x2.Node + "/" + x2.Seg + " " + along.ToString("0.0") + " m apart");
            }
            Console.WriteLine("     " + xs.Count + " zebras; parallel pairs closer than " + full.Cfg.Dims.CrossingDuplicateGap + " m: " + dups.Count);
            foreach (var dd in dups.Take(40)) Console.WriteLine("     dup " + dd);
            Check("crossings: no duplicate or adjacent parallel zebras for the same crossing", dups.Count == 0, dups.Count + " pairs");
            var X = full.PedNet; var keptP = new HashSet<(long, string)>(xs.Select(e => (e.Node, e.Seg)));
            var keptR = new HashSet<(long, string)>(full.RobotNet.Edges.Where(e => e.Kind == EdgeKind.Crossing).Select(e => (e.Node, e.Seg)));
            Func<(long node, string seg), bool> covered = q => { var np = full.Map.Nodes[q.node].P; var qd = WalkNetwork.OutDir(full.Map.Segments[q.seg], q.node); return xs.Any(e => { var u = Vector2.Normalize(e.Pts[1] - e.Pts[0]); return Math.Abs(Vector2.Dot(u, qd)) < 0.34f && Vector2.Distance((e.Pts[0] + e.Pts[1]) / 2, np) < full.Cfg.Dims.CrossingDuplicateGap + 15; }); };
            var uncovered = X.Suppressed.Where(q => !covered(q)).ToList();
            Check("crossings: every removed duplicate has a kept zebra across the same road nearby", uncovered.Count == 0, X.Suppressed.Count + " duplicates removed, " + xs.Count + " zebras kept; uncovered: " + string.Join(", ", uncovered.Select(q => q.node + "/" + q.seg)));
            Check("crossings: robots use the same zebras as people (none of the removed ones)", keptR.All(keptP.Contains) && full.RobotNet.Suppressed.SetEquals(X.Suppressed), keptR.Count + " robot zebras");
            Check("crossings: both ends of every zebra join the walkway network", xs.All(e => X.Edges.Count(o => o.Kind != EdgeKind.Crossing && (o.From == e.From || o.To == e.From)) > 0 && X.Edges.Count(o => o.Kind != EdgeKind.Crossing && (o.From == e.To || o.To == e.To)) > 0));
            Check("crossings: zebras run straight across the road they cross (within 15°)", xs.All(e => { var sg = full.Map.Segments[e.Seg]; Vector2 dd; float dist, t = Polyline.Project(sg.Points, (e.Pts[0] + e.Pts[1]) / 2, out dist); Polyline.At(sg.Points, t, out dd); return Math.Abs(Vector2.Dot(Vector2.Normalize(e.Pts[1] - e.Pts[0]), dd)) < 0.26f; }));
        }

        {   // [UNITY CHANGE] streetlights and signal poles (Nav.StreetLights)
            var Ls = full.Map.StreetLights; var poles = full.Map.SignalPoles; foreach (var u in full.Map.LightNotes) Console.WriteLine("     zebra " + u);
            var V2 = new StreetLights.Validator(full.Map, full.PedNet, full.RobotNet, null);
            var badL = new List<string>();
            for (int i = 0; i < Ls.Count; i++) { var others = Ls.Where((l, j) => j != i).ToList(); if (!V2.Ok(Ls[i].P, full.Map.Segments[Ls[i].Seg], others, Ls[i].Crossing)) badL.Add(Ls[i].Seg + " " + V2.Why); }
            float minPair = float.MaxValue; for (int i = 0; i < Ls.Count; i++) for (int j = i + 1; j < Ls.Count; j++) minPair = Math.Min(minPair, Vector2.Distance(Ls[i].P, Ls[j].P));
            var roadZebras = full.PedNet.Edges.Where(e => e.Kind == EdgeKind.Crossing && (e.Twin < 0 || e.Twin > e.Id) && full.Map.Segments[e.Seg].IsRoad).ToList();
            var dark = roadZebras.Where(e => !Ls.Any(l => Vector2.Distance(l.P, (e.Pts[0] + e.Pts[e.Pts.Count - 1]) / 2) <= StreetLights.CrossingReach)).ToList();
            int samples = 0, lit = 0; var unlit = new Dictionary<string, int>();
            foreach (var sg in full.Map.Segments.Values.Where(x => x.IsRoad && !x.Shared)) { float L = Polyline.Length(sg.Points); for (float t = 0; t <= L; t += 5) { Vector2 dd; var q = Polyline.At(sg.Points, t, out dd); samples++; if (Ls.Any(l => Vector2.Distance(l.P, q) < StreetLights.Spacing * 0.75f + (float)sg.CarriagewayW / 2)) lit++; else unlit[sg.Id] = unlit.TryGetValue(sg.Id, out var u) ? u + 1 : 1; } }
            var sameSide = new List<float>();
            foreach (var g in Ls.Where(l => !l.Crossing).GroupBy(l => (l.Seg, l.Side))) { var sg = full.Map.Segments[g.Key.Seg]; var ts = g.Select(l => { float dd; return Polyline.Project(sg.Points, l.P, out dd); }).OrderBy(t => t).ToList(); for (int i = 1; i < ts.Count; i++) sameSide.Add(ts[i] - ts[i - 1]); }
            sameSide.Sort();
            Console.WriteLine("     " + Ls.Count + " streetlights (" + Ls.Count(l => l.Crossing) + " at zebras), " + poles.Count + " signal poles; spacing on one kerb: median " + (sameSide.Count > 0 ? sameSide[sameSide.Count / 2].ToString("0.0") : "-") + " m, range " + (sameSide.Count > 0 ? sameSide[0].ToString("0.0") + "–" + sameSide[sameSide.Count - 1].ToString("0.0") : "-") + " m; road length lit " + (100.0 * lit / Math.Max(1, samples)).ToString("0") + " %");
            Check("streetlights: every light on a kerb, outside roads, buildings, walkways and zebras, no two overlapping", badL.Count == 0 && minPair >= 3, badL.Count + " invalid (" + string.Join("; ", badL.Take(5)) + "), closest pair " + minPair.ToString("0.0") + " m");
            Check("streetlights: on the kerb line of their road, facing it", Ls.All(l => { var sg = full.Map.Segments[l.Seg]; float dd = sg.CarLateral(l.P); return Math.Abs(dd - sg.CarriagewayW / 2) < 0.1f; }));
            Check("streetlights: every zebra across a road has a light at its approach (≤ " + StreetLights.CrossingReach + " m, not on the zebra)", dark.Count == 0, roadZebras.Count + " road zebras; without a light: " + string.Join(", ", dark.Take(8).Select(e => e.Node + "/" + e.Seg + " nearest " + Ls.Min(l => Vector2.Distance(l.P, (e.Pts[0] + e.Pts[e.Pts.Count - 1]) / 2)).ToString("0.0") + " m (" + Ls.Count(l => l.Crossing && l.Node == e.Node && l.Seg == e.Seg) + " own)")));
            Check("streetlights: regular spacing (same kerb ≥ " + StreetLights.MinGap + " m apart; ≥ 90 % of road length within reach of a light)", (sameSide.Count == 0 || sameSide[0] >= StreetLights.MinGap - 0.01f) && lit >= 0.9 * samples, lit + "/" + samples + " samples lit; least lit roads: " + string.Join(", ", unlit.OrderByDescending(k => k.Value).Take(6).Select(k => k.Key + " " + k.Value)));
            var badPole = new List<string>(); foreach (var q in poles) if (!V2.Ok(q.P, full.Map.Segments[q.Kerb], new List<StreetLight>(), true)) badPole.Add((q.End < 0 ? "car " : "walk ") + q.Node + "/" + q.Seg + " " + V2.Why);
            Check("signal poles: on the kerb, outside walkways, zebras, roads and buildings", badPole.Count == 0, badPole.Count + " of " + poles.Count + ": " + string.Join("; ", badPole.Take(6)));
        }

        Console.WriteLine("15 car traffic (V6 port)");
        {
            var T = Simulation.CreateFullMap(src, new SimConfig { Seed = 7 });
            var tr = T.Traffic; int maxCars = 0, offRoad = 0, cInBike = 0, wrongWay = 0, onShared = 0, hitAgent = 0, redRun = 0, zebraRun = 0, gaveWay = 0, cInBld = 0; double cMaxStill = 0; var still = new Dictionary<int, double>(); var segsDriven = new HashSet<string>(); string cErr = ""; var cDiag = new List<string>();
            var bl2 = T.Map.Buildings.Select(b => (b, lo: new Vector2(b.Footprint.Min(q => q.X), b.Footprint.Min(q => q.Y)), hi: new Vector2(b.Footprint.Max(q => q.X), b.Footprint.Max(q => q.Y)))).ToList();
            var prevS = new Dictionary<int, (string seg, float s, float stop, bool red)>(); string stuckWhy = ""; int carOverlap = 0; string carOvDiag = "";
            var sw = System.Diagnostics.Stopwatch.StartNew();
            try { T.Run(600, x => {
                maxCars = Math.Max(maxCars, tr.CarCount);
                var ctr = Environment.GetEnvironmentVariable("STP_CARTRACE"); if (ctr != null) { var ids = ctr.Split(',').Select(int.Parse).ToList(); double t1 = double.Parse(Environment.GetEnvironmentVariable("STP_CARTRACE_T") ?? "1e9"); if (x.Time < t1) foreach (var c in tr.Cars.Where(c => ids.Contains(c.Id))) Console.WriteLine(string.Format("CT t{0:0.00} car {1} {2}{3} s{4:0.0}/{5:0.0} v{6:0.0} end {7} next {8} stop {9:0.0} lead {11} canBack {12} backed {13:0.0} V {14:0.0000} backT {15:0.00} wait {10}", x.Time, c.Id, c.Seg.Id, c.Fwd ? "+" : "-", c.S, Polyline.Length(c.Seg.Points), c.V, c.EndNode, c.Next?.Id, tr.StopAt(c), c.Wait, c.Lead?.Id, tr.CanBack(c), c.Backed, c.V, c.BackT)); }
                if (x.Ticks % 5 == 0) for (int i = 0; i < tr.Cars.Count; i++) for (int j = i + 1; j < tr.Cars.Count; j++) { var c1 = tr.Cars[i]; var c2 = tr.Cars[j]; if (CarsOverlap(c1, c2, 0.1f)) { carOverlap++; if (carOvDiag.Length < 600) carOvDiag += string.Format(" | t{0:0} {1} {2}{3} s{4:0.0}/{5:0.0} v{6:0.0} shift{7:0.0} ({8:0.0},{9:0.0}) wait {10} vs {11} {12}{13} s{14:0.0}/{15:0.0} v{16:0.0} shift{17:0.0} ({18:0.0},{19:0.0}) wait {20}", x.Time, c1.Id, c1.Seg.Id, c1.Fwd ? "+" : "-", c1.S, Polyline.Length(c1.Seg.Points), c1.V, c1.Shift, c1.Pos.X, c1.Pos.Y, c1.Wait, c2.Id, c2.Seg.Id, c2.Fwd ? "+" : "-", c2.S, Polyline.Length(c2.Seg.Points), c2.V, c2.Shift, c2.Pos.X, c2.Pos.Y, c2.Wait); } }
                foreach (var c in tr.Cars.Where(c => !c.Bike))   // bicycles: section 30
                {
                    segsDriven.Add(c.Seg.Id);
                    if (!TrafficController.Drivable(c.Seg)) onShared++;
                    if (!(c.Fwd ? c.Seg.CarFwd : c.Seg.CarBwd)) wrongWay++;
                    if (c.Seg.CarLateral(c.Pos) > c.Seg.CarriagewayW / 2) offRoad++;
                    if (c.Seg.BikeLanes.Any(l => { float dd; Polyline.Project(l.Pts, c.Pos, out dd); return dd < l.Width / 2 - 0.05f; })) cInBike++;
                    if (x.Ticks % 20 == 0 && bl2.Any(t => c.Pos.X >= t.lo.X && c.Pos.Y >= t.lo.Y && c.Pos.X <= t.hi.X && c.Pos.Y <= t.hi.Y && Polyline.PointInPolygon(c.Pos, t.b.Footprint))) cInBld++;
                    foreach (var a in x.Peds.Cast<Agent>().Concat(x.Robots)) { if (TrafficController.BodyDist(c, a.Pos) < a.Radius - 0.05f) { hitAgent++; if (cDiag.Count < 6) cDiag.Add(string.Format("car {0} on {1} v={2:0.0} s={7:0.0} shift={8:0.00} pos=({9:0.0},{10:0.0}) dir=({11:0.00},{12:0.00}) vs {3} at ({4:0.0},{5:0.0}) {6} crossing={13} still={14:0.0} {15}", c.Id, c.Seg.Id, c.V, a.Label, a.Pos.X, a.Pos.Y, a.HasRoute ? a.Edge.Kind + " " + a.Edge.Seg + " lat " + a.Lat.ToString("0.00") + " fromCentre " + ((Func<float>)(() => { float dd; Polyline.Project(c.Seg.Points, a.Pos, out dd); return dd; }))().ToString("0.00") + " carFromCentre " + ((Func<float>)(() => { float dd; Polyline.Project(c.Seg.Points, c.Pos, out dd); return dd; }))().ToString("0.00") + " segPts " + c.Seg.Points.Count : "", c.S, c.Shift, c.Pos.X, c.Pos.Y, c.Dir.X, c.Dir.Y, a.Crossing, a.StillT, a.Status)); } }
                    if (c.Wait != null && c.Wait.StartsWith("giving way")) gaveWay++;
                    // red-light / zebra violations: the front crossed the stop line during this tick while it had to stop
                    float stop = tr.StopAt(c), front = c.S + TrafficController.Length / 2; var light = x.Signals.CarLight(c.EndNode, c.Seg.Id, x.Time);
                    (string seg, float s, float stop, bool red) pv;
                    if (prevS.TryGetValue(c.Id, out pv) && pv.seg == c.Seg.Id && pv.red && !tr.InBox(c) && pv.s + TrafficController.Length / 2 < pv.stop - 0.05f && pv.stop - (pv.s + TrafficController.Length / 2) >= c.V * c.V / (2 * 12f) + 0.2f && front >= pv.stop + 0.05f) { redRun++; if (cDiag.Count < 12) cDiag.Add(string.Format("RED car {0} {1} node {2} v={3:0.0} prevFront {4:0.0} stop {5:0.0} L {6:0.0} wait {7}", c.Id, c.Seg.Id, c.EndNode, c.V, pv.s + 2.2f, pv.stop, Polyline.Length(c.Seg.Points), c.Wait)); }
                    prevS[c.Id] = (c.Seg.Id, c.S, stop, light == SignalLight.Red);
                    double st; still.TryGetValue(c.Id, out st); st = c.V < 0.05f ? st + x.Cfg.Step : 0; still[c.Id] = st; if (st > cMaxStill) { cMaxStill = st; stuckWhy = string.Format("car {0} {1} ({2}) s {3:0.0}/{4:0.0} wait {5} at ({6:0.0},{7:0.0})", c.Id, c.Seg.Id, c.Seg.NameEn, c.S, Polyline.Length(c.Seg.Points), c.Wait, c.Pos.X, c.Pos.Y) + (c.Next != null ? " on zebra: " + string.Join(", ", x.Peds.Cast<Agent>().Concat(x.Robots).Where(q => q.HasRoute && q.Edge.Kind == EdgeKind.Crossing && q.Edge.Node == c.EndNode && q.Edge.Seg == c.Next.Id && q.Crossing).Select(q => q.Label + " " + q.Status + " still " + q.StillT.ToString("0") + " pos " + q.Pos.X.ToString("0.0") + "," + q.Pos.Y.ToString("0.0") + " S " + q.S.ToString("0.0") + " leg " + q.Leg + "/" + q.Route.Count)) : "") + " nearest: " + string.Join(", ", x.Peds.Cast<Agent>().Concat(x.Robots).OrderBy(q => Vector2.Distance(q.Pos, c.Pos)).Take(2).Select(q => q.Label + " " + q.Status + " d=" + Vector2.Distance(q.Pos, c.Pos).ToString("0.0") + " " + (q.HasRoute ? q.Edge.Kind + " " + q.Edge.Seg + " w=" + q.Edge.Width.ToString("0.0") + " lat " + q.Lat.ToString("0.0") + " len " + q.Edge.Length.ToString("0.0") + " node " + q.Edge.Node + " sig " + q.Edge.Signalised + " pos " + q.Pos.X.ToString("0.0") + "," + q.Pos.Y.ToString("0.0") + " pts " + string.Join(";", q.Edge.Pts.Select(z => z.X.ToString("0.0") + "," + z.Y.ToString("0.0"))) + " speed " + q.Speed.ToString("0.0") : "no route"))) + " cw " + c.Seg.CarriagewayW + " lane " + TrafficController.LaneOffset(c.Seg, c.Fwd); }
                }
            }); } catch (Exception ex) { cErr = ex.ToString(); }
            double ms = sw.Elapsed.TotalMilliseconds / (600 / T.Cfg.Step);
            int carSegs = T.Map.Segments.Values.Count(sg => TrafficController.Drivable(sg));
            Check("cars: 10 simulated minutes with traffic, no exceptions", cErr == "", cErr);
            Check("cars: fleet near the V6 target, new cars enter at the map edge and others leave", maxCars >= 40 && maxCars <= T.Cfg.Cars && tr.Entered > 50 && tr.Left > 50, "max " + maxCars + " cars (target " + T.Cfg.Cars + "), entered " + tr.Entered + ", left " + tr.Left + ", " + tr.EntryCount + " entry roads");
            Check("cars: only on car roads, the right way, never on shared lanes / alleys", wrongWay == 0 && onShared == 0, "wrong way " + wrongWay + ", on shared ways " + onShared + "; drove " + segsDriven.Count + " of " + carSegs + " car segments");
            Check("cars: inside the carriageway, never in a bike lane or a building", offRoad == 0 && cInBike == 0 && cInBld == 0, "off carriageway " + offRoad + ", in bike lanes " + cInBike + ", in buildings " + cInBld);
            {   // [UNITY CHANGE] two-car roads: every drivable road's car band (carriageway minus bike lanes) fits two cars side by side,
                // unless mapped buildings leave no room (listed in WidthNotes); oncoming cars use separate lanes
                var drv = T.Map.Segments.Values.Where(sg => TrafficController.Drivable(sg)).ToList(); var narrow = new List<string>();
                foreach (var sg in drv) { float lo, hi; sg.CarBand(out lo, out hi); if (hi - lo < T.Cfg.Dims.MinCarSpace - 0.01f && !T.Map.WidthNotes.Any(n => n.StartsWith(sg.Id + " "))) narrow.Add(sg.Id + " " + (hi - lo).ToString("0.0")); }
                int capped = drv.Count(sg => T.Map.WidthNotes.Any(n => n.StartsWith(sg.Id + " ")));
                foreach (var n in T.Map.WidthNotes) { var sg = T.Map.Segments[n.Split(' ')[0]]; Console.WriteLine("     capped: " + n + (sg.CarFwd && sg.CarBwd ? " [two-way]" : " [one-way]") + " " + sg.Highway + " sidewalks " + sg.SideW(1).ToString("0.0") + "/" + sg.SideW(-1).ToString("0.0")); }
                Check("roads: every drivable road fits two cars side by side (or is capped by mapped buildings)", narrow.Count == 0 && capped * 10 <= drv.Count, drv.Count + " drivable segments, " + capped + " capped by buildings; too narrow: " + string.Join(", ", narrow.Take(6)));
                var two = drv.Where(sg => sg.CarFwd && sg.CarBwd).ToList();
                Check("roads: oncoming lanes do not overlap (two-way roads)", two.All(sg => Math.Abs(TrafficController.LaneOffset(sg, true) - TrafficController.LaneOffset(sg, false)) >= TrafficController.Width + 0.2f || T.Map.WidthNotes.Any(n => n.StartsWith(sg.Id + " "))), two.Count + " two-way segments; narrowest lane spacing " + two.Min(sg => Math.Abs(TrafficController.LaneOffset(sg, true) - TrafficController.LaneOffset(sg, false))).ToString("0.0") + " m");
                Check("cars: never overlap each other", carOverlap == 0, carOverlap + " samples " + carOvDiag);
            }
            var applicable = T.Map.TurnRestrictions.Where(t => T.Map.Segments.Values.Any(q => q.OsmWay == t.FromWay && TrafficController.Drivable(q)) && T.Map.Segments.Values.Any(q => q.OsmWay == t.ToWay && TrafficController.Drivable(q)) && t.ViaNode != 0).ToList();
            Check("cars: OSM turn restrictions enforced (rule checked on every mapped restriction; refused during the run where one applies)", T.Map.TurnRestrictions.Where(t => t.ViaNode != 0).All(t => t.Kind.StartsWith("only_") ? T.CarGraph.Forbidden(t.FromWay, t.ViaNode, -1) && !T.CarGraph.Forbidden(t.FromWay, t.ViaNode, t.ToWay) : T.CarGraph.Forbidden(t.FromWay, t.ViaNode, t.ToWay)) && (applicable.Count == 0 || tr.TurnsRefused > 0), T.Map.TurnRestrictions.Count + " mapped, " + applicable.Count + " between two car roads (the others start on West Nanjing Rd, which OSM gives no car access here, or lack a via node); " + tr.TurnsRefused + " turns refused");
            Check("cars: no red light run, everyone on a zebra protected", redRun == 0, "red-light runs " + redRun + " :: " + string.Join(" | ", cDiag.Where(q => q.StartsWith("RED"))));
            Check("cars: never drive into a person or robot (they give way)", hitAgent == 0 && gaveWay > 0, "overlaps " + hitAgent + ", give-way samples " + gaveWay + (cDiag.Count > 0 ? " :: " + string.Join(" | ", cDiag) : ""));
            Check("cars: traffic flows (no car stopped for good: longest stop < 180 s, a few signal cycles in a queue)", cMaxStill < 180, "longest stop " + cMaxStill.ToString("0") + " s " + stuckWhy);
            Check("cars: people and robots still work with traffic", T.Delivery.Delivered >= 1 && T.Peds.Count == 60, T.Delivery.Delivered + " delivered, " + T.Peds.Count + " people");
            Check("cars: performance", ms < 5, ms.ToString("0.00") + " ms per simulation step (60 people, 3 robots, " + maxCars + " cars)");
            var fs = Simulation.CreateFirstSlice(src, new SimConfig { Seed = 7 });
            Check("cars: first-slice fixture unchanged (no traffic)", fs.Traffic.Cars.Count == 0);
        }

        Console.WriteLine("16 City Grid port + continuous orders (Phase 2/3)");
        var fullMap = MapLoader.Load(src, new SimConfig().Dims);
        if (Environment.GetEnvironmentVariable("STP_LONG_ONLY") != null) { Phase45(fullMap); return 0; }
        if (Environment.GetEnvironmentVariable("STP_NEW_ONLY") != null) { Bicycles(fullMap); Capacity(fullMap); Console.WriteLine(fails == 0 ? "ALL PASS" : fails + " FAIL"); return fails == 0 ? 0 : 1; }
        if (Environment.GetEnvironmentVariable("STP_DEMOS_ONLY") != null)
        {   // quick diagnostics: each demonstration's stages with times, then stop
            foreach (var d in ProtocolDemos.All)
            {
                var ds = ProtocolDemos.Create(fullMap, d.Id); var rr = ds.Run();
                Console.WriteLine("== " + d.Id + " ended " + rr.EndT.ToString("0.0") + " s goal " + rr.Goal + " timedOut " + rr.TimedOut + " :: " + rr.Ending);
                foreach (var x in ds.Stages) Console.WriteLine("   " + x.T.ToString("0.0").PadLeft(6) + " " + x.Head + " — " + (x.Text.Length > 140 ? x.Text.Substring(0, 140) : x.Text));
            }
            return 0;
        }
        {
            var g0 = ProtocolScene.NewSim(fullMap, 7);
            Console.WriteLine("    grid: " + g0.Grid.G.Edges.Count + " robot streets, " + g0.Grid.G.Units.Count + " narrow lanes (units): " + string.Join("; ", g0.Grid.G.Units.Values.Select(u => u.Label)));
            Check("Grid street graph built from the robot network", g0.Grid.G.Edges.Count > 20 && g0.Grid.G.Units.Count > 0);
            // continuous V6 dispatch, protocol ON, 10 minutes
            var cc = new SimConfig { Seed = 11, ContinuousOrders = true };
            var D = Simulation.Create(fullMap, fullMap, cc, new FirstSliceSpec { Robots = 0, People = 60, Cars = 0 });
            int maxOut = 0, maxFleet = 0, both = 0, overl = 0; var oDiag = new List<string>(); var sw = System.Diagnostics.Stopwatch.StartNew();
            D.Run(600, q =>
            {
                maxOut = Math.Max(maxOut, q.Delivery.OnStreet); maxFleet = Math.Max(maxFleet, q.Robots.Count);
                if (q.Robots.Any(r => r.Company == "M" && r.HasRoute) && q.Robots.Any(r => r.Company == "E" && r.HasRoute)) both++;
                foreach (var r in q.Robots) if (r.HasRoute) foreach (var p in q.Peds) if (Vector2.Distance(r.Pos, p.Pos) < r.Radius + p.Radius - 0.05f && q.Time - p.Born > 1) { overl++; if (oDiag.Count < 4) oDiag.Add(Diag(q, r, "robot") + " vs " + Diag(q, p, "person") + " d=" + Vector2.Distance(r.Pos, p.Pos).ToString("0.00")); }
            });
            double dms = sw.Elapsed.TotalMilliseconds / (600 / cc.Step);
            Console.WriteLine("    continuous: dispatched " + D.Stats.Dispatched + ", delivered " + D.Stats.Delivered + ", fleet " + maxFleet + ", max on street " + maxOut + ", held " + D.Stats.Held + ", grid events " + D.Grid.EventCount
                + ", ramp waits " + D.Stats.RampWaitT.ToString("0") + " s, head-on " + D.Stats.HeadOnT.ToString("0") + " s, untangled " + D.Stats.Untangled + ", reroutes " + D.Stats.Reroutes + ", " + dms.ToString("0.00") + " ms/step");
            Check("continuous orders from many restaurants", D.Delivery.Orders.Select(o => o.From).Distinct().Count() >= 3, D.Delivery.Orders.Select(o => o.From.Name).Distinct().Count() + " restaurants");
            Check("deliveries keep coming (≥ 5 in 10 min)", D.Stats.Delivered >= 5, D.Stats.Delivered.ToString());
            Check("fleet ≤ 24 robots, ≤ 14 out at once (+1 in transit)", maxFleet <= cc.RobotLimit && maxOut <= cc.RobotsOnStreet + 1, maxFleet + " / " + maxOut);
            Check("both companies on the street", both > 0);
            Check("robots and people never overlap (continuous)", overl == 0, overl + (oDiag.Count > 0 ? " :: " + string.Join(" | ", oDiag) : ""));
            // D17: Crowd-Aware dispatch hold → resume (a congested first street holds the order; it goes once the report expires)
            var H = ProtocolScene.NewSim(fullMap, 7); var hs = new ProtocolScene("observe", true, H); var hc = hs.Corridor(null);
            var hst = H.Grid.Seg(hc.Ua); hst.Crowd = 20; hst.CrowdT = H.Grid.Now;
            var a0 = H.RobotNet.Nearest(H.Map.Nodes[hc.A].P, e => e.Kind == EdgeKind.Along && e.Seg == hc.Ua); var b0 = H.RobotNet.Nearest(H.Map.Nodes[hc.B].P, e => e.Kind == EdgeKind.Along && e.Seg == hc.Ub);
            bool sentAtOnce = hs.Order(a0, b0, "M", "a held test order");
            double resumedAt = -1; for (int i = 0; i < 600 && resumedAt < 0; i++) { if (i % 40 == 0 && hs.Order(a0, b0, "M", "a held test order", true, 0, true)) resumedAt = H.Time; H.Tick(); }
            Check("D17 crowd dispatch hold → resume", !sentAtOnce && H.Stats.Held == 1 && H.Stats.Resumed == 1 && H.Grid.Log.Any(e => e.Status == "dispatch held") && H.Grid.Log.Any(e => e.Status == "dispatch resumed"),
                "held " + H.Stats.Held + ", resumed " + H.Stats.Resumed + " after " + resumedAt.ToString("0.0") + " s");
        }

        Console.WriteLine("17 Protocol Tests scenes, real map (D10 / D12 / D17)");
        {
            var R = new Dictionary<string, SceneResult>();
            foreach (var id in ProtocolScene.Ids)
                foreach (var on in new[] { false, true })
                {
                    var sw = System.Diagnostics.Stopwatch.StartNew();
                    var sc = new ProtocolScene(id, on, ProtocolScene.NewSim(fullMap, 7)); var sTrace = Environment.GetEnvironmentVariable("STP_SCENE_TRACE") == id + (on ? "+" : "-");
                    var res = sc.Run(q => { if (sTrace && q.Sim.Ticks % 10 == 0 && q.Sim.Time < 200) Console.WriteLine("        t " + q.Sim.Time.ToString("0.0") + " " + string.Join(" | ", q.Sim.Robots.Where(r => r.HasRoute).Select(r => r.Label + " " + r.Pos.X.ToString("0.0") + "," + r.Pos.Y.ToString("0.0") + " d" + r.Dir.X.ToString("0.0") + "," + r.Dir.Y.ToString("0.0") + " lat" + r.Lat.ToString("0.0") + "/" + r.LatTarget.ToString("0.0") + " ml" + r.MaxLat.ToString("0.0") + " b" + r.BlockT.ToString("0") + (r.WaitClear != null ? " WC" + r.WaitLeg : "") + " L" + r.Leg + " " + r.Edge.Kind + " " + r.Edge.Seg + " " + r.Status + (r.Wait > 0 ? " W" : "") + (Environment.GetEnvironmentVariable("STP_SCENE_NEAR") != null ? " near[" + string.Join("; ", q.Sim.Peds.Where(p => System.Numerics.Vector2.Distance(p.Pos, r.Pos) < 3.5f).Select(p => p.Label + " " + p.Pos.X.ToString("0.0") + "," + p.Pos.Y.ToString("0.0") + " " + p.Status + " still" + p.StillT.ToString("0") + " w" + p.WaitT.ToString("0") + " " + (p.HasRoute ? p.Edge.Kind + " " + p.Edge.Seg + " lat" + p.Lat.ToString("0.0") + "/" + p.MaxLat.ToString("0.0") : "-"))) + "]" : "")))); });
                    R[id + (on ? "+" : "-")] = res;
                    Console.WriteLine("    " + res + "  goal " + (res.Goal ? "met" : "not met") + "  ended " + res.EndT.ToString("0") + " s: " + res.Ending + "  (" + sw.Elapsed.TotalSeconds.ToString("0.0") + " s)");
                    foreach (var l in res.Left) Console.WriteLine("        left: " + l);
                    if (Environment.GetEnvironmentVariable("STP_SCENE_LOG") == id + (on ? "+" : "-")) { foreach (var e in sc.Sim.Grid.Log) Console.WriteLine("        grid " + e.T.ToString("0.0") + " " + e.Tag + " " + e.Text); foreach (var e in sc.Sim.Events) Console.WriteLine("        ev " + e); }
                }
            Func<string, SceneResult> ON = k => R[k + "+"], OFF = k => R[k + "-"];
            foreach (var id in ProtocolScene.Ids) Check("D12 " + id + ": goal met with the protocol ON", ON(id).Goal, ON(id).ToString());
            Check("Protocol Tests end as soon as the demonstration is complete (every ON run before the " + ProtocolScene.Duration + " s cap)", ProtocolScene.Ids.All(i => !ON(i).TimedOut && ON(i).Ending != null), string.Join(", ", ProtocolScene.Ids.Select(i => i + " " + ON(i).EndT.ToString("0") + " s")));
            Check("D10 lane head-on time ON < OFF", ON("conflict").HeadOn < OFF("conflict").HeadOn, ON("conflict").HeadOn + " vs " + OFF("conflict").HeadOn + " s");
            Check("D10 Grid predicts the lane conflict (ON only)", ON("conflict").Predicted >= 1 && OFF("conflict").Predicted == 0, ON("conflict").Predicted + " / " + OFF("conflict").Predicted);
            Check("D10 all lane robots arrive (ON)", ON("conflict").Delivered >= 4, ON("conflict").Delivered.ToString());
            Check("D17 anti-hoarding: SLOT only within claim window × speed + 1 m", ProtocolScene.Ids.All(i => ON(i).BadSlots == 0) && ProtocolScene.Ids.Sum(i => ON(i).Slots) > 0,
                "slots " + ProtocolScene.Ids.Sum(i => ON(i).Slots) + ", too early " + ProtocolScene.Ids.Sum(i => ON(i).BadSlots));
            Check("D17 no false compliance flags (conflict / fair ON)", ON("conflict").Violations == 0 && ON("fair").Violations == 0);
            Check("D17 uncertainty words for a lost robot", ON("lost").Uncertainty.Any(u => u.Contains("last known position") && u.Contains("unknown")), string.Join(" | ", ON("lost").Uncertainty.Take(3)));
            Check("protocol OFF: the Grid says nothing", ProtocolScene.Ids.All(i => OFF(i).Predicted + OFF(i).Observed + OFF(i).Slots + OFF(i).Violations == 0));
        }

        Console.WriteLine("18 first-person Free Roam walker, 3D building heights, Sandbox events");
        {
            var W = Simulation.Create(fullMap, fullMap, new SimConfig { Seed = 5, ContinuousOrders = true }, new FirstSliceSpec { Robots = 0, People = 60, Cars = 40 });
            var twin = Simulation.Create(fullMap, fullMap, new SimConfig { Seed = 5, ContinuousOrders = true }, new FirstSliceSpec { Robots = 0, People = 60, Cars = 40 });
            var pl = new PlayerWalker(W); var rng = new Random(3);
            bool startOk = pl.Allowed(pl.Pos, out _);
            int offGround = 0, wInBld = 0, redSteps = 0, blockedBld = 0; float walked = 0; double fin = 0, turn = 0;
            var visited = new HashSet<long>();
            for (int i = 0; i < 12000; i++)   // 10 simulated minutes of random walking: forward, strafe, diagonals, turns
            {
                if (i % 40 == 0) { fin = rng.NextDouble(); turn = (rng.NextDouble() - 0.5) * 1.2; }
                pl.Turn((float)(turn * W.Cfg.Step));
                float f = fin < 0.55 ? 1 : fin < 0.7 ? -1 : 0.7f, rt = fin < 0.55 ? 0 : fin < 0.85 ? 0.7f : -1;
                var before = pl.Pos; int onCr = pl.OnCrossing;
                walked += pl.Move(f, rt, W.Cfg.Step, 2f);
                bool sw; int cr; if (!pl.OnGround(pl.Pos, out sw, out cr)) offGround++;
                if (pl.InBuilding(pl.Pos)) wInBld++;
                if (!sw && cr >= 0 && cr != onCr) { var z = W.PedNet.Edges[cr]; if (z.Signalised && !(W.Signals.WalkLeft(z.Node, z.Seg, W.Time) > 0)) redSteps++; }
                if (pl.Status == "BUILDING") blockedBld++;
                visited.Add(((long)Math.Floor(pl.Pos.X / 10) << 32) ^ (uint)Math.Floor(pl.Pos.Y / 10));
                W.Tick(); twin.Tick();
            }
            Console.WriteLine("    walker: walked " + walked.ToString("0") + " m over " + visited.Count + " map cells; stopped by a wall " + blockedBld + "×; final status " + pl.Status + " at " + pl.Pos);
            Check("walker starts on a sidewalk", startOk);
            Check("walker: always on pedestrian ground (sidewalk / corner / zebra)", offGround == 0, offGround.ToString());
            Check("walker: never inside a building", wInBld == 0, wInBld.ToString());
            Check("walker: never steps onto a red signalised zebra", redSteps == 0, redSteps.ToString());
            Check("walker: moves (WASD + diagonals reach new places)", walked > 300 && visited.Count > 20, walked.ToString("0") + " m");
            Check("walker is a ghost: simulation identical with and without it", W.Robots.Count == twin.Robots.Count && W.Peds.Count == twin.Peds.Count
                && W.Robots.Zip(twin.Robots, (x, y) => x.Pos == y.Pos).All(b => b) && W.Peds.Zip(twin.Peds, (x, y) => x.Pos == y.Pos).All(b => b) && W.Stats.Delivered == twin.Stats.Delivered);
            // a wall stops it: walk straight at the nearest building from the sidewalk in front of it
            var pb = new PlayerWalker(W); Building tb = null; float tbd = float.MaxValue;
            foreach (var b in W.Map.Buildings) { float d = Vector2.Distance(b.Centroid, pb.Pos); if (d < tbd) { tbd = d; tb = b; } }
            var pp = tb.Footprint.OrderBy(q => Vector2.Distance(q, pb.Pos)).First(); var wDir = Vector2.Normalize(tb.Centroid - pb.Pos);
            pb.Yaw = (float)Math.Atan2(wDir.Y, wDir.X); for (int i = 0; i < 2000; i++) pb.Move(1, 0, 0.05, 2f);
            Check("walker: a building wall stops it", !pb.InBuilding(pb.Pos) && !Polyline.PointInPolygon(pb.Pos, tb.Footprint), pb.Status);
            // building heights
            int mapped = 0; double hmin = 1e9, hmax = 0; var hs = new List<double>();
            foreach (var b in W.Map.Buildings) { HeightSource hsrc; int st; double h = BuildingHeights.Height(b, out hsrc, out st); if (hsrc == HeightSource.MappedLevels) mapped++; hmin = Math.Min(hmin, h); hmax = Math.Max(hmax, h); hs.Add(h); }
            hs.Sort(); Console.WriteLine("    building heights: " + mapped + " from OSM levels, " + (hs.Count - mapped) + " estimated; min " + hmin.ToString("0") + " m, median " + hs[hs.Count / 2].ToString("0") + " m, max " + hmax.ToString("0") + " m");
            Check("building heights: every building 6–110 m, varied", hmin >= 6 && hmax <= 110 && hs.Distinct().Count() > 10);
            Check("building heights: OSM height / levels used where mapped (tower 103 m, 2 and 3 storeys)", mapped == 3 && W.Map.Buildings.Where(b => b.Levels == 28).All(b => { HeightSource q; int st; return Math.Abs(BuildingHeights.Height(b, out q, out st) - 103) < 0.01; }));
            // Sandbox events
            var E = Simulation.Create(fullMap, fullMap, new SimConfig { Seed = 9, ContinuousOrders = true }, new FirstSliceSpec { Robots = 0, People = 40, Cars = 0 });
            E.Run(60);
            var started = new List<string>();
            foreach (var t in E.Sandbox.Types.Where(t => t.Available)) { var txt = E.Sandbox.Trigger(t.Id); if (txt != null) started.Add(t.Id); }
            int people0 = E.Peds.Count, obst0 = E.Obstacles.Count;
            E.Run(70);
            Check("Sandbox: every available event type starts by hand", started.Count == E.Sandbox.Types.Count(t => t.Available), string.Join(", ", started));
            Check("Sandbox: events end and undo themselves (event people walk off the map, van, rogue); failed robots are in an incident", E.Sandbox.Active.Count == 0 && E.Peds.Where(p => p.Extra).All(p => p.Exiting && p.StayUntil < E.Time) && E.Obstacles.Count < Math.Max(1, obst0) && E.Robots.All(r => (r.Connected && !r.Rogue && r.Fault == null) || E.Incidents.OpenFor(r) != null || E.Incidents.All.Any(i => i.Robot == r && i.Open)),
                "active " + E.Sandbox.Active.Count + ", people " + people0 + "→" + E.Peds.Count + ", vans " + obst0 + "→" + E.Obstacles.Count);
            E.Sandbox.Random = true; int before2 = E.Sandbox.Done.Count; E.Run(300);
            Check("Sandbox: random events run (one at a time, every 20–35 s)", E.Sandbox.Done.Count - before2 >= 5 && E.Sandbox.Active.Count(a => a.Random) <= 1, (E.Sandbox.Done.Count - before2) + " random events in 5 min");
            Check("Sandbox: manual dispatch", E.Delivery.DispatchNow() != null || E.Stats.Held > 0);
            Phase45(fullMap);
        }

        Console.WriteLine("12 engine independence");
        var refs = typeof(Simulation).Assembly.GetReferencedAssemblies().Select(n => n.Name).ToList();
        Check("core references no UnityEngine", !refs.Any(n => n.StartsWith("UnityEngine")), string.Join(", ", refs));

        Console.WriteLine(fails == 0 ? "ALL CHECKS PASSED" : fails + " check(s) FAILED");
        return fails == 0 ? 0 : 1;
    }

    // ---------------- 19–21: Phase 4 incidents + recovery, Phase 5 operator, movement in a long session ----------------
    static Simulation P4Sim(CityMap m, int seed, bool on = true)
    {
        var s = Simulation.Create(m, m, new SimConfig { Seed = seed, ContinuousOrders = true }, new FirstSliceSpec { Robots = 0, People = 40, Cars = 0 });
        if (!on) s.SetProtocol(false); s.Run(90); return s;
    }
    static Robot Pick(Simulation s, Func<Robot, bool> ok) => s.Robots.Where(r => r.HasRoute && !r.Gone && r.Wait <= 0 && r.Connected && r.Fault == null && !r.Test && ok(r)).OrderBy(r => r.Id).FirstOrDefault();
    /// <summary>Run until the incident is resolved (max seconds); records every technician position inside a building.</summary>
    /// <summary>Diagnostics for one junction: STP_PROBE="x,y[,r[,minutes]]".</summary>
    static void Probe(MapSources src, string arg)
    {
        var a = arg.Split(','); var q = new Vector2(float.Parse(a[0]), float.Parse(a[1])); float R = a.Length > 2 ? float.Parse(a[2]) : 60; double mins = a.Length > 3 ? double.Parse(a[3]) : 20;
        var s = Simulation.CreateFullMap(src, new SimConfig { Seed = int.Parse(Environment.GetEnvironmentVariable("STP_SEED") ?? "7"), ContinuousOrders = true });
        foreach (var n in s.Map.Nodes.Values.Where(n => Vector2.Distance(n.P, q) < R).OrderBy(n => Vector2.Distance(n.P, q)))
        {
            Console.WriteLine("node " + n.Id + " (" + n.P.X.ToString("0.0") + "," + n.P.Y.ToString("0.0") + ") signal " + n.Signal + " crossing " + n.Crossing);
            foreach (var g in n.Segments) Console.WriteLine("   seg " + g.Id + " " + g.Highway + " '" + g.Name + "' " + g.NameEn + " A " + g.A + " B " + g.B + " len " + g.Length.ToString("0.0") + " cw " + g.CarriagewayW.ToString("0.0") + " sw " + g.SidewalkW.ToString("0.0") + " shared " + g.Shared + " road " + g.IsRoad + " oneway " + g.Oneway + " pts " + string.Join(";", g.Points.Select(p => p.X.ToString("0.0") + "," + p.Y.ToString("0.0"))));
        }
        foreach (var net in new[] { s.PedNet, s.RobotNet })
            foreach (var e in net.Edges.Where(e => e.Kind != EdgeKind.Along && e.Pts.Any(p => Vector2.Distance(p, q) < R)))
                Console.WriteLine(net.Mode + " " + e.Id + " " + e.Kind + " node " + e.Node + " seg " + e.Seg + " sig " + e.Signalised + " w " + e.Width.ToString("0.0") + " " + e.From + "→" + e.To + " pts " + string.Join(";", e.Pts.Select(p => p.X.ToString("0.0") + "," + p.Y.ToString("0.0"))));
        foreach (var g in s.Map.Segments.Values) { var sb = s.PedNet.Setback[g.Id]; for (int e = 0; e < 2; e++) { var n = s.Map.Nodes[e == 0 ? g.A : g.B]; if (n.Segments.Count < 3) continue; double m = 0; foreach (var o in n.Segments) if (o != g) m = Math.Max(m, o.SidewalkOffset + o.WalkwayW / 2); if (sb[e] > Math.Min(m, g.Length * s.Cfg.MaxSetbackShare) + 0.01) Console.WriteLine("ACUTE " + g.Id + " " + g.NameEn + " at node " + n.Id + ": setback " + m.ToString("0.0") + " → " + sb[e].ToString("0.0")); } }
        var still = new Dictionary<string, (double t, string why, Vector2 p)>(); var carStill = new Dictionary<int, double>();
        s.Run(mins * 60, x =>
        {
            if (x.Ticks % 20 != 0) return;
            foreach (var r in x.Robots.Where(r => Vector2.Distance(r.Pos, q) < R && r.StillT > 20)) { var k = "robot " + r.Label + "#" + r.Id; if (!still.ContainsKey(k) || still[k].t < r.StillT) still[k] = (r.StillT, r.Status + " edge " + (r.HasRoute ? r.Edge.Kind + " " + r.Edge.Id : "-"), r.Pos); }
            foreach (var p in x.Peds.Where(p => Vector2.Distance(p.Pos, q) < R && p.StillT > 20)) { var k = "ped " + p.Id; if (!still.ContainsKey(k) || still[k].t < p.StillT) still[k] = (p.StillT, p.Status + " edge " + (p.HasRoute ? p.Edge.Kind + " " + p.Edge.Id : "-"), p.Pos); }
            if (x.Traffic != null) foreach (var c in x.Traffic.Cars.Where(c => Vector2.Distance(c.Pos, q) < R))
                { double t; carStill.TryGetValue(c.Id, out t); t = c.V < 0.05f ? t + 20 * x.Cfg.Step : 0; carStill[c.Id] = t; var k = "car " + c.Id; if (t > 20 && (!still.ContainsKey(k) || still[k].t < t)) still[k] = (t, (c.Wait ?? "-") + " seg " + c.Seg.Id + " fwd " + c.Fwd + " S " + c.S.ToString("0.0") + " backT " + c.BackT.ToString("0.0") + " backed " + c.Backed.ToString("0.0"), c.Pos); }
        });
        foreach (var kv in still.OrderByDescending(k => k.Value.t)) Console.WriteLine("STILL " + kv.Key + " " + kv.Value.t.ToString("0") + " s at " + kv.Value.p.X.ToString("0.0") + "," + kv.Value.p.Y.ToString("0.0") + " " + kv.Value.why);
    }

    /// <summary>Two car bodies (L × W rectangles) overlap by more than tol (separating-axis test).</summary>
    static bool CarsOverlap(Car a, Car b, float tol)
    {
        Func<Car, Vector2[]> corners = c => { var f = c.Dir * c.Len / 2; var l = Polyline.Left(c.Dir) * c.Wid / 2; return new[] { c.Pos + f + l, c.Pos + f - l, c.Pos - f - l, c.Pos - f + l }; };
        var ca = corners(a); var cb = corners(b);
        foreach (var ax in new[] { a.Dir, Polyline.Left(a.Dir), b.Dir, Polyline.Left(b.Dir) })
        {
            float a0 = ca.Min(p => Vector2.Dot(p, ax)), a1 = ca.Max(p => Vector2.Dot(p, ax)), b0 = cb.Min(p => Vector2.Dot(p, ax)), b1 = cb.Max(p => Vector2.Dot(p, ax));
            if (Math.Min(a1, b1) - Math.Max(a0, b0) <= tol) return false;
        }
        return true;
    }
    static bool CarRoadBetween(CityMap map, Vector2 a, Vector2 b, string s1, string s2)
    {
        var A = map.Segments[s1]; var B = map.Segments[s2]; float len = Vector2.Distance(a, b);
        for (float t = 1.5f; t <= len - 1.5f; t += 0.5f) { var p = a + (b - a) * (t / len); foreach (var o in map.Segments.Values) { if (!o.IsRoad || o.Shared || o == A || o == B || o.OsmWay == A.OsmWay || o.OsmWay == B.OsmWay) continue; if (o.CarLateral(p) < o.CarriagewayW / 2) return true; } }
        return false;
    }
    static void WidthProbe(MapSources src)
    {
        var cfg = new SimConfig(); var map = MapLoader.Load(src, cfg.Dims);
        double two = 1.55, mixed = 2.72; var rows = new List<string>(); int[] road = new int[4], shared = new int[4];
        var segIds = Environment.GetEnvironmentVariable("STP_SEGS");
        if (segIds != null) foreach (var id in segIds.Split(',')) { var g = map.Segments[id]; Console.WriteLine(id + " cw " + g.CarriagewayW.ToString("0.00") + " off " + g.CarOffset.ToString("0.00") + " level " + g.FitLevel + " fwd " + g.CarFwd + " bwd " + g.CarBwd + " A " + g.A + " B " + g.B + " clear " + g.ClearLeft.ToString("0.0") + "/" + g.ClearRight.ToString("0.0")); }
        int[] lv = new int[9]; int offN = 0; foreach (var g in map.Segments.Values) if (g.IsRoad && !g.Shared) { lv[g.FitLevel]++; if (Math.Abs(g.CarOffset) > 0.01) offN++; }
        Console.WriteLine("fit levels " + string.Join(" ", lv) + "; shifted carriageways " + offN);
        Func<double, int> bin = w => w <= 0.01 ? 0 : w < two ? 1 : w < mixed ? 2 : 3;
        foreach (var s in map.Segments.Values)
        {
            bool foot = map.FootEdges.Contains(s.Id);
            if (!foot) continue;
            if (s.Shared) { shared[bin(s.SharedW)]++; if (s.SharedW < two) rows.Add("shared " + s.Id + " " + s.Highway + " W " + s.SharedW.ToString("0.0") + " clear " + s.ClearLeft.ToString("0.0") + "/" + s.ClearRight.ToString("0.0") + " L " + s.Length.ToString("0")); }
            else foreach (int sd in new[] { 1, -1 }) { var w = s.SideW(sd); road[bin(w)]++; if (w < two) rows.Add("road " + s.Id + " " + s.Highway + " side " + sd + " W " + w.ToString("0.0") + " cw " + s.CarriagewayW.ToString("0.0") + " clear " + (sd > 0 ? s.ClearLeft : s.ClearRight).ToString("0.0") + " other " + (sd > 0 ? s.ClearRight : s.ClearLeft).ToString("0.0") + " L " + s.Length.ToString("0")); }
        }
        Console.WriteLine("road sides: none " + road[0] + ", <1.55 " + road[1] + ", <2.72 " + road[2] + ", ok " + road[3]);
        Console.WriteLine("shared: none " + shared[0] + ", <1.55 " + shared[1] + ", <2.72 " + shared[2] + ", ok " + shared[3]);
        foreach (var r in rows) Console.WriteLine(r);
        var bxs = BuildingClearance.Boxes(map);
        foreach (var s in map.Segments.Values.Where(x => map.FootEdges.Contains(x.Id) && (x.Shared ? x.SharedW < mixed : Math.Min(x.SideW(1), x.SideW(-1)) < mixed)))
        {
            var pr = BuildingClearance.Profile(s, bxs); if (pr.Count == 0) continue;
            Func<IEnumerable<float>, string> pc = v => { var l = v.OrderBy(z => z).ToList(); return l[0].ToString("0.0") + "/" + l[l.Count / 10].ToString("0.0") + "/" + l[l.Count / 4].ToString("0.0") + "/" + l[l.Count / 2].ToString("0.0"); };
            Console.WriteLine("profile " + s.Id + " " + s.Highway + " cw " + s.CarriagewayW.ToString("0.0") + " sw " + s.SidewalkW.ToString("0.0") + " L " + pc(pr.Select(q => q.left)) + "  R " + pc(pr.Select(q => q.right)) + " (min/p10/p25/med)");
        }
        var lo = new Vector2(float.MaxValue); var hi = new Vector2(float.MinValue);
        foreach (var s in map.Segments.Values) foreach (var q in s.Points) { lo = Vector2.Min(lo, q); hi = Vector2.Max(hi, q); }
        Console.WriteLine("segment bounds " + lo + " – " + hi);
        lo = new Vector2(float.MaxValue); hi = new Vector2(float.MinValue);
        foreach (var b in map.Buildings) foreach (var q in b.Footprint) { lo = Vector2.Min(lo, q); hi = Vector2.Max(hi, q); }
        Console.WriteLine("building bounds " + lo + " – " + hi + "; meta bounds " + map.Meta?.GetType().Name);
    }
    static readonly List<float> TechSpeeds = new List<float>();
    static (int inBld, double t) RunIncident(Simulation s, Incident inc, double max)
    {
        int inB = 0; double t0 = s.Time;
        var last = new Dictionary<Pedestrian, Vector2>();
        while (inc.Open && s.Time - t0 < max)
        {
            s.Tick();
            foreach (var p in s.Peds) if (p.Technician)
            {
                if (s.InBuilding(p.Pos)) inB++;
                Vector2 q; if (last.TryGetValue(p, out q)) { float v = Vector2.Distance(q, p.Pos) / (float)s.Cfg.Step; if (v > 0.05f && p.Status != null && p.Status.StartsWith("WALKING")) TechSpeeds.Add(v); }
                last[p] = p.Pos;
            }
        }
        return (inB, s.Time - t0);
    }

    static void Phase45(CityMap fullMap)
    {
        if (Environment.GetEnvironmentVariable("STP_LONG_ONLY") != null) goto LongOnly;   // quick diagnostics: only the long session
        Console.WriteLine("22 placeholder buildings (land-use blocks)");
        {
            var S = Simulation.Create(fullMap, fullMap, new SimConfig { Seed = 3 }, new FirstSliceSpec { Robots = 0, People = 0, Cars = 0 });
            var ph = fullMap.Placeholders; var hs = ph.Select(b => b.HeightM ?? 0).ToList();
            Console.WriteLine("    " + fullMap.LandUse.Count + " land-use areas → " + ph.Count + " placeholder blocks (" + fullMap.PlaceholdersPruned + " dropped for touching a walkway); heights " + (hs.Count > 0 ? hs.Min().ToString("0") + "–" + hs.Max().ToString("0") + " m" : "-") + "; by kind " + string.Join(", ", ph.GroupBy(b => b.Kind).Select(g => g.Key.Replace("placeholder:", "") + " " + g.Count())));
            Check("placeholders: land-use blocks generated, varied sizes and heights", ph.Count >= 20 && hs.Distinct().Count() >= 5 && ph.Select(b => (int)Vector2.Distance(b.Footprint[0], b.Footprint[1])).Distinct().Count() >= 5, ph.Count + " blocks");
            int hitWalk = 0, hitRoad = 0, hitBld = 0; string hd = "";
            foreach (var net in new[] { S.PedNet, S.RobotNet }) foreach (var e in net.Edges) for (float s = 0; s <= e.Length; s += 0.5f) { Vector2 d; var p = Polyline.At(e.Pts, s, out d); foreach (var b in ph) if (b.Contains(p) || b.Contains(p + Polyline.Left(d) * e.Width / 2) || b.Contains(p - Polyline.Left(d) * e.Width / 2)) { hitWalk++; if (hd == "") hd = b.Id + " on " + e.Kind + " " + e.Seg; } }
            foreach (var sg in fullMap.Segments.Values) for (float s = 0; s <= (float)sg.Length; s += 1f) { Vector2 d; var p = Polyline.At(sg.Points, s, out d); foreach (var b in ph) if (b.Contains(p)) hitRoad++; }
            foreach (var b in ph) foreach (var o in fullMap.Buildings) if (o.Footprint.Any(b.Contains) || b.Footprint.Any(o.Contains)) hitBld++;
            Check("placeholders: never on a walkway, corner or crossing (people or robots)", hitWalk == 0, hitWalk + " " + hd);
            Check("placeholders: never on a street centre line, never overlapping a mapped building", hitRoad == 0 && hitBld == 0, hitRoad + " / " + hitBld);
            Check("placeholders: not destinations, not in OSM building counts", S.Delivery.Destinations.All(b => !b.Placeholder) && fullMap.Buildings.All(b => !b.Placeholder) && fullMap.Buildings.Count == 439 - fullMap.Square.BuildingsDropped);
            var pw = new PlayerWalker(S); var tb = ph.OrderBy(b => Vector2.Distance(b.Centroid, pw.Pos)).FirstOrDefault();
            if (tb != null) { var dir = Vector2.Normalize(tb.Centroid - pw.Pos); pw.Yaw = (float)Math.Atan2(dir.Y, dir.X); for (int i = 0; i < 3000; i++) pw.Move(1, 0, 0.05, 2f); }
            Check("placeholders: solid for the first-person walker (collision)", tb == null || !tb.Contains(pw.Pos), pw.Status);
        }

        Console.WriteLine("19 Phase 4: incidents and recovery");
        // (a) drive-motor breakdown, Protocol ON → stranded → Grid blocks + notifies → company → technician walks → outcome C + replacement
        var A = P4Sim(fullMap, 11); var ra = Pick(A, r => r.Life == RobotLife.Delivering) ?? Pick(A, r => true);
        Check("motor: a robot on the street to break", ra != null); if (ra == null) return;
        int ord = A.Delivery.Orders.Count, emits0 = A.Grid.EventCount; A.Incidents.MotorFault(ra);
        A.Run(14); var ia = A.Incidents.OpenFor(ra);
        Check("motor: stranded incident after 12 s still (Grid record, segment blocked, company notified)", ia != null && ia.Kind == "stranded" && ia.Grid && ia.Notified >= 0 && (ia.Seg == null || ia.Blocked), ia == null ? "none" : ia.Kind + " stage " + ia.StageLabel + " seg " + ia.Seg);
        if (ia == null) return;
        string seg = ia.Seg; bool blockedNow = seg != null && A.Grid.Status(seg) == SegStatus.Blocked;
        A.Run(15);   // [UNITY CHANGE] diagnosed "needs people": recommended, but nobody is sent until the player asks
        Check("motor: no automatic dispatch — after diagnosis the Grid recommends recovery and waits for the player's request", ia.NeedPeople && ia.Crew == null && A.Incidents.CrewsSent == 0 && A.Grid.Log.Any(e => e.Tag == "ESCALATE" && e.RobotId == ra.Id && e.Text.Contains("request assistance")), "need " + ia.NeedPeople + " crews " + A.Incidents.CrewsSent);
        var req = A.Operator.RequestAssistance(ra.Id); var req2 = A.Operator.RequestAssistance(ra.Id);
        Check("motor: the player's Request assistance dispatches one technician; a second request is refused as a duplicate", req.Ok && ia.Crew != null && A.Incidents.CrewsSent == 1 && req2.Why.Contains("Already"), req.Why + " / " + req2.Why);
        var (inB, took) = RunIncident(A, ia, 600);
        Check("motor: company acks (3 s), diagnoses (5 s), sends a technician who walks there", ia.Acked - ia.Notified >= 2.9 && ia.Diagnosed - ia.Acked >= 4.9 && A.Incidents.CrewsSent >= 1 && ia.Log.Any(l => l.Text.Contains("Technician arrived")), string.Join(" | ", ia.Log.Select(l => l.T.ToString("0") + " " + l.Text)).Substring(0, Math.Min(400, string.Join(" | ", ia.Log.Select(l => l.Text)).Length)));
        Check("motor: technician never inside a building", inB == 0, inB + " samples");
        {   // [UNITY CHANGE] technicians walk at TechnicianSpeedFactor × the average pedestrian speed (real navigation speed)
            var ts = TechSpeeds.OrderBy(v => v).ToList(); float med = ts.Count > 0 ? ts[ts.Count / 2] : 0; double ped = (A.Cfg.PersonSpeedMin + A.Cfg.PersonSpeedMax) / 2;
            Check("technician: walks at ≥ 2× the normal pedestrian speed", ts.Count > 20 && med >= 2 * ped * 0.95, "median " + med.ToString("0.00") + " m/s over " + ts.Count + " samples, pedestrians " + ped.ToString("0.00") + " m/s average");
        }
        Check("motor: outcome C (collected for maintenance), robot left the street, replacement order dispatched", ia.Outcome == "C" && !A.Robots.Contains(ra) && A.Incidents.Removed == 1 && (ia.Replacement != null || ra.Life != RobotLife.Delivering), "outcome " + ia.Outcome + " repl " + ia.Replacement + " took " + took.ToString("0") + " s");
        Check("motor: segment was blocked and is reopened", (seg == null || blockedNow) && (seg == null || A.Grid.Status(seg) != SegStatus.Blocked));
        Check("motor: Grid events (OBSERVE, DECIDE, NOTIFY, ACK, ESCALATE, DISPATCH, RESOLVED)", new[] { "OBSERVE", "NOTIFY", "ACK", "DISPATCH", "RESOLVED" }.All(tg => A.Grid.Log.Any(e => e.Tag == tg && e.RobotId == ra.Id)), string.Join(",", A.Grid.Log.Where(e => e.RobotId == ra.Id).Select(e => e.Tag).Distinct()));
        A.Run(400); Check("motor: technician walks away and leaves the street", !A.Peds.Any(p => p.Technician), string.Join("; ", A.Peds.Where(p => p.Technician).Select(p => Diag(A, p, "tech") + " leaving " + p.Leaving)));

        // (b) physical interference: suspected → corroborated → confirmed → crew → A / B / C
        var B = P4Sim(fullMap, 12); var rb = Pick(B, r => B.Robots.Count(q => q != r && q.Connected && Vector2.Distance(q.Pos, r.Pos) < 25) > 0) ?? Pick(B, r => true);
        var ib = B.Incidents.KnockOver(rb, true);
        Check("interference: suspected at once, own evidence (IMU, tilt, odometry, drive)", ib != null && ib.Stage == IncStage.Suspected && ib.Evidence.Count == 4 && B.Grid.Log.Any(e => e.Tag == "OBSERVE" && e.Text.Contains("No person identified")));
        if (ib == null) return;
        B.Run(11); B.Operator.RequestAssistance(rb.Id);   // the player's request
        Check("interference: confirmed by corroboration (≥ 0.7) or after 10 s; segment blocked", ib.Stage >= IncStage.Confirmed && (ib.Seg == null || ib.Blocked || !ib.Open), "conf " + ib.Conf.ToString("0.00") + " evidence " + ib.Evidence.Count + " stage " + ib.StageLabel);
        var (inB2, _) = RunIncident(B, ib, 600);
        Check("interference: resolved with outcome A/B/C after the technician's 12 s repair", !ib.Open && "ABC".Contains(ib.Outcome ?? "x") && ib.WorkStart > 0 && ib.ResolvedT - ib.WorkStart >= 11.9, "outcome " + ib.Outcome);
        if (ib.Outcome == "A" || ib.Outcome == "B") { double t0 = B.Time; float d0 = 0; var p0 = rb.Pos; B.Run(30); d0 = Vector2.Distance(p0, rb.Pos); Check("interference: restored robot moves on (A continues / B returns empty)", !rb.Tipped && rb.Connected && (d0 > 3 || !rb.HasRoute) && (ib.Outcome == "A" || rb.Life == RobotLife.Returning || rb.Life == RobotLife.Available), "moved " + d0.ToString("0.0") + " m, life " + rb.Life); }
        Check("interference: technician never inside a building", inB2 == 0);

        // (c) lost connection → crew reconnects (A)
        var C = P4Sim(fullMap, 13); var rc = Pick(C, r => true); rc.Connected = false; C.Run(13);
        var ic = C.Incidents.OpenFor(rc);
        Check("offline: incident with last known position (condition unknown)", ic != null && ic.Kind == "offline" && C.Grid.Log.Any(e => e.RobotId == rc.Id && e.Text.Contains("condition is unknown")));
        if (ic != null) { C.Operator.RequestAssistance(rc.Id); RunIncident(C, ic, 600); Check("offline: technician reconnects it (A), robot back on the Grid", ic.Outcome == "A" && rc.Connected && !rc.Gone, "outcome " + ic.Outcome); }

        // (d) navigation fault on a connected robot → remote reset by the company (no people)
        var D = P4Sim(fullMap, 14); var rd = Pick(D, r => true); rd.FaultUntil = D.Time + 1e6; D.Run(13);
        var id = D.Incidents.OpenFor(rd);
        if (id != null) RunIncident(D, id, 60);
        Check("stuck: remote reset after ack + diagnosis, no technician", id != null && id.Kind == "stuck" && id.Outcome == "A" && id.Result == "remote reset" && D.Incidents.CrewsSent == 0 && rd.FaultUntil <= D.Time, id == null ? "none" : id.Outcome + " " + id.Result);

        // (e) Protocol OFF: no Grid record; the company notices late (+20 s)
        var F = P4Sim(fullMap, 15, false); var rf = Pick(F, r => true); int ev0 = F.Grid.EventCount; F.Incidents.MotorFault(rf); F.Run(14);
        var iff = F.Incidents.OpenFor(rf);
        Check("Protocol OFF: no Grid record, no blocked segment, company notices ≈20 s late", iff != null && !iff.Grid && !iff.Blocked && iff.Notified - iff.T >= 19.9 && !F.Grid.Log.Skip(Math.Max(0, F.Grid.Log.Count - (F.Grid.EventCount - ev0))).Any(e => e.RobotId == rf.Id));
        if (iff != null) { F.Run(200); Check("Protocol OFF: no technician is sent automatically (no Grid channel for the player's request)", iff.Crew == null && F.Incidents.CrewsSent == 0 && !F.Operator.RequestAssistance(rf.Id).Ok, iff.StageLabel); }

        Console.WriteLine("20 Phase 5: operator actions");
        var O = P4Sim(fullMap, 16); var ro = Pick(O, r => true); var normal = Pick(O, r => r != ro);
        Check("operator: manual control refused for a robot operating normally", normal == null || !O.Operator.CanManual(normal.Id).Ok, normal == null ? "" : O.Operator.CanManual(normal.Id).Why);
        ro.FaultUntil = O.Time + 1e6; O.Run(3);
        var can = O.Operator.CanManual(ro.Id);
        Check("operator: manual control allowed for a flagged (stuck) robot", can.Ok, can.Why);
        var take = O.Operator.Take(ro.Id); var start = ro.Pos; int peopleHit = 0;
        for (int i = 0; i < 100; i++) { O.Operator.Drive(1, 0); O.Tick(); foreach (var p in O.Peds) if (Vector2.Distance(p.Pos, ro.Pos) < p.Radius + ro.Radius - 0.05f) peopleHit++; }
        Check("operator: drives it along its walkway (local safety on, nobody touched)", take.Ok && ro.OpCtl && ro.OpMoved >= 1 && peopleHit == 0 && !O.InBuilding(ro.Pos), "moved " + ro.OpMoved.ToString("0.0") + " m, status " + ro.Status);
        var back = O.Operator.Return(ro.Id); O.Run(10);
        Check("operator: return to autonomous clears the fault; robot moves on", back.Ok && !ro.OpCtl && ro.FaultUntil <= O.Time && Vector2.Distance(start, ro.Pos) > 3, back.Why);
        Check("operator: OPERATOR events logged", O.Grid.Log.Count(e => e.Tag == "OPERATOR") >= 2);
        var rt = Pick(O, r => true); var it = O.Incidents.KnockOver(rt, false);
        Check("operator: manual control refused for an overturned robot", !O.Operator.CanManual(rt.Id).Ok && O.Operator.CanManual(rt.Id).Why.Contains("Overturned"));
        var obs = O.Operator.RequestObservations(rt.Pos, it);
        Check("operator: request observations (nearby robots report; anonymous counts only)", obs.Why.Length > 0 && it.Log.Any(l => l.Text.Contains("fresh observations")));
        Check("operator: verify refused before resolution", !O.Operator.Verify(it).Ok);
        O.Run(12);
        var disp = O.Operator.Dispatch(rt.Id, it);
        Check("operator: dispatch recovery personnel", disp.Ok && rt.Crew != null, disp.Why);
        if (!(disp.Ok && rt.Crew != null)) { var tg = O.PedNet.Nearest(rt.Pos); var ce = O.PedNet.Edges.Where(e => e.Kind == EdgeKind.Along && e.Length > 4).Select(e => new WalkNetwork.Spot { Edge = e.Id, At = e.Length / 2 }).Where(x => { float dd = Vector2.Distance(O.PedNet.PointAt(x), rt.Pos); return dd > IncidentManager.CrewMin && dd < IncidentManager.CrewMax; }).ToList();
            Console.WriteLine("      robot at " + rt.Pos + " target edge " + tg.Edge + " seg " + (tg.Edge >= 0 ? O.PedNet.Edges[tg.Edge].Seg : "-") + " cand " + ce.Count + " inBuilding " + ce.Count(x => O.InBuilding(O.PedNet.PointAt(x))) + " planOk " + ce.Count(x => { var rr = O.PedNet.Plan(x, tg); return rr != null && rr.Count > 0; })); }
        Check("operator: notify / escalate, flag", O.Operator.Notify(it).Ok && O.Operator.Flag(it).Ok && it.Flagged);
        RunIncident(O, it, 600);
        var ver = O.Operator.Verify(it);
        Check("operator: verify after resolution, on reported evidence", ver.Ok && it.Stage == IncStage.Verified, ver.Why);
        // operator-mode fallback: nobody dispatches → the company sends its own crew after 90 s
        var Q = P4Sim(fullMap, 17); var rq = Pick(Q, r => true); Q.Incidents.MotorFault(rq); Q.Run(14 + 8 + 5);
        var iq = Q.Incidents.OpenFor(rq); Q.Run(120); bool waiting = iq != null && iq.NeedPeople && rq.Crew == null && Q.Incidents.CrewsSent == 0;
        var qa = Q.Operator.RequestAssistance(rq.Id);
        Check("dispatch: no technician without the player's request (2 min after 'needs people'), one on request", waiting && qa.Ok && rq.Crew != null && Q.Incidents.CrewsSent == 1, qa.Why);

        RobotPanel(fullMap); SandboxSpawn(fullMap); Bicycles(fullMap); Capacity(fullMap);
        ScenePlacement(fullMap);
        Demonstrations(fullMap);
        Trees(fullMap);
        WindowsGarageJunction(fullMap);

        LongOnly:
        Console.WriteLine("21 long session: every event, movement, robots never vanish");
        var L = Simulation.Create(fullMap, fullMap, new SimConfig { Seed = 21, ContinuousOrders = true, RandomEvents = true }, new FirstSliceSpec { Robots = 0, People = 60, Cars = 30 });
        var seen = new Dictionary<int, Robot>(); var last = new Dictionary<Agent, Vector2>(); int vanished = 0, jumpsR = 0, jumpsP = 0, inBR = 0, inBP = 0; float maxJ = 0; string vDiag = "", jDiag = "";
        var hdg = new Dictionary<int, Vector2>(); double lastHd = 0; int turns = 0;
        // [UNITY CHANGE] people lifecycle: stuck time (no 2 m progress, excluding valid waits) and where people leave the map
        var progAt = new Dictionary<int, (Vector2 P, double T)>(); double worstStuck = 0; string stuckDiag = ""; var lastPed = new Dictionary<int, Pedestrian>(); var waitWhy = new Dictionary<string, int>(); int robPass = 0, robWaitRoom = 0, robWaitNarrow = 0; string waitDiag = ""; var carStill = new Dictionary<int, double>(); double carWorst = 0; string carDiag = ""; int offEdge = 0, leftAtEdge = 0, pop0 = L.Peds.Count(p => !p.Technician && !p.Extra), popMin = int.MaxValue, popMax = 0; string offDiag = "";
        int big = 0, bigP = 0; var prevSt = new Dictionary<Agent, string>(); var jumpWhy = new Dictionary<string, int>(); double pedDist = 0, robDist = 0; var types = new HashSet<string>(); string err = null;
        try
        {
            L.Run(1200, s =>
            {
                foreach (var r in s.Robots) seen[r.Id] = r;
                foreach (var kv in seen.ToList()) if (!s.Robots.Contains(kv.Value))
                    {
                        var r = kv.Value; seen.Remove(kv.Key);
                        if (!(r.Test || s.Incidents.All.Any(i => i.Robot == r && i.Outcome == "C"))) { vanished++; vDiag = r.Label + " " + r.Status; }
                    }
                foreach (var a in s.Peds.Cast<Agent>().Concat(s.Robots))
                {
                    Vector2 p0; if (last.TryGetValue(a, out p0))
                    {
                        float j = Vector2.Distance(p0, a.Pos); bool rob = a is Robot;
                        if (rob) robDist += j; else pedDist += j;
                        float lim = (rob ? (float)s.Cfg.RobotSpeed * 1.6f : Math.Max(2.2f, (float)s.Cfg.PersonSpeedMax * 1.4f)) * 0.05f + 0.15f;   // speed × step + lateral move (from the config)
                        bool flip = rob && ((Robot)a).HasRoute && j < ((Robot)a).Edge.Width + 0.2f && j > lim;   // twin-walkway replan keeps the spot (lat sign flips) — still never more than the walkway width
                        if (j > lim && !flip) { if (j > 1.5f) { if (rob) big++; else bigP++; } if (rob) jumpsR++; else jumpsP++; string st; prevSt.TryGetValue(a, out st); st = (st ?? "?") + " → " + a.Status + (a.HasRoute ? " leg " + a.Leg + " " + a.Edge.Kind + " lat " + a.Lat.ToString("0.0") : ""); jumpWhy[st ?? "?"] = (jumpWhy.ContainsKey(st ?? "?") ? jumpWhy[st ?? "?"] : 0) + 1; if (j > maxJ) { maxJ = j; jDiag = Diag(s, a, rob ? "robot" : "person") + " jump " + j.ToString("0.00") + " prev " + st; } }
                    }
                    last[a] = a.Pos; prevSt[a] = a.Status + (a.HasRoute ? " leg " + a.Leg + "/" + a.Route.Count + " " + a.Edge.Kind : "");
                    if (s.InBuilding(a.Pos) && !(a is Robot && PedestrianController.IsParked((Robot)a))) { if (a is Robot) inBR++; else inBP++; }
                }
                foreach (var p in s.Peds)
                {
                    if (p.Technician || p.StayUntil > s.Time || p.Status == "WAITING: RED SIGNAL") { progAt[p.Id] = (p.Pos, s.Time); continue; }
                    (Vector2 P, double T) g; if (!progAt.TryGetValue(p.Id, out g) || Vector2.Distance(g.P, p.Pos) >= 2) { progAt[p.Id] = (p.Pos, s.Time); continue; }
                    if (s.Time - g.T > worstStuck) { worstStuck = s.Time - g.T; stuckDiag = Diag(s, p, "person") + " " + p.Status + " unstick " + p.Unstick + " progT " + p.ProgT.ToString("0") + " exiting " + p.Exiting; }
                }
                if (s.Traffic != null) foreach (var c in s.Traffic.Cars)   // [2026-12-03] cars never stopped for good
                    {
                        double st; carStill.TryGetValue(c.Id, out st); st = c.V < 0.05f ? st + s.Cfg.Step : 0; carStill[c.Id] = st;
                        if (st > carWorst) { carWorst = st; carDiag = "car " + c.Id + " " + c.Seg.Id + " (" + c.Seg.NameEn + ") s " + c.S.ToString("0.0") + "/" + Polyline.Length(c.Seg.Points).ToString("0.0") + " wait '" + c.Wait + "' at (" + c.Pos.X.ToString("0.0") + "," + c.Pos.Y.ToString("0.0") + ") next " + (c.Next != null ? c.Next.Id : "-") + " lead " + (c.Lead != null ? c.Lead.Id + " '" + c.Lead.Wait + "'" : "-") + " backT " + c.BackT.ToString("0") + " nearest " + string.Join(", ", s.Peds.Cast<Agent>().Concat(s.Robots).OrderBy(q => Vector2.Distance(q.Pos, c.Pos)).Take(2).Select(q => q.Label + " " + q.Status + " d=" + Vector2.Distance(q.Pos, c.Pos).ToString("0.0") + " still " + q.StillT.ToString("0"))); }
                    }
                if (s.Ticks % 5 == 0) foreach (var p in s.Peds)   // [2026-12-03] people at a robot: passing vs waiting where there was room
                    {
                        if (p.Technician || !p.HasRoute || p.Edge.Kind != EdgeKind.Along) continue;
                        bool w = p.Status == "WAITING: ROBOT" || p.Status.StartsWith("WAITING: NO ROOM"), pa = p.Status == "PASSING";
                        if (!w && !pa) continue;
                        Robot rb = null; float bd = 3.5f; foreach (var q in s.Robots) { float d = Vector2.Distance(q.Pos, p.Pos); if (d < bd && !PedestrianController.IsParked(q)) { bd = d; rb = q; } }
                        if (rb == null) continue;
                        if (pa) { robPass++; continue; }
                        float f0, s0; Motion.Relative(p, rb.Pos, out f0, out s0); float other = p.Lat + s0, clr = rb.Radius + p.Radius + 0.15f;
                        bool room = Math.Max(Math.Abs(p.MaxLat - other), Math.Abs(-p.MaxLat - other)) >= clr + 0.05f;
                        if (room && Environment.GetEnvironmentVariable("STP_PWAIT") != null) { var key = p.Status + " | robot " + (rb.Tipped ? "TIPPED" : rb.Status) + " | w " + p.Edge.Width.ToString("0.0") + " | f " + (f0 < 1 ? "<1" : f0 < 2 ? "1-2" : "2+"); waitWhy[key] = (waitWhy.ContainsKey(key) ? waitWhy[key] : 0) + 1; }
                        if (room) { robWaitRoom++; if (robWaitRoom % 40 == 1) waitDiag = Diag(s, p, "person") + " " + p.Status + " w " + p.Edge.Width.ToString("0.0") + " other " + other.ToString("0.00") + " robot " + rb.Status + " f " + f0.ToString("0.0"); } else robWaitNarrow++;
                    }
                var tr = Environment.GetEnvironmentVariable("STP_PTRACE"); if (tr != null && (s.Ticks % 20 == 0 || Math.Abs(s.Time - double.Parse(Environment.GetEnvironmentVariable("STP_PTRACE_T") ?? "-99")) < 0.4)) foreach (var p in s.Peds.Where(q => q.Label == tr)) Console.WriteLine("      " + s.Time.ToString("0") + " " + Diag(s, p, "p") + " leg " + p.Leg + "/" + (p.HasRoute ? p.Route.Count : 0) + " S " + p.S.ToString("0.0") + " legEnd " + (p.HasRoute ? p.LegEnd.ToString("0.0") : "-") + " progT " + p.ProgT.ToString("0") + " un " + p.Unstick + " waitT " + p.WaitT.ToString("0.0") + " stillT " + p.StillT.ToString("0.0") + " latT " + p.LatTarget.ToString("0.00") + " dir " + p.Dir.X.ToString("0.00") + "," + p.Dir.Y.ToString("0.00") + " | " + string.Join(" ; ", s.Robots.Where(q => Vector2.Distance(q.Pos, p.Pos) < 3).Select(q => q.Label + " '" + q.Status + "' d " + Vector2.Distance(q.Pos, p.Pos).ToString("0.00") + " lat " + q.Lat.ToString("0.00") + "→" + q.LatTarget.ToString("0.00") + " max " + (q.HasRoute ? q.MaxLat.ToString("0.00") : "-") + " dir " + q.Dir.X.ToString("0.00") + "," + q.Dir.Y.ToString("0.00") + " edge " + (q.HasRoute ? q.Edge.Seg + " " + q.Edge.Kind + " S " + q.S.ToString("0.0") + " leg " + q.Leg + "/" + q.Route.Count : "-") + " blockT " + q.BlockT.ToString("0") + " others: " + string.Join(",", s.Peds.Where(o => o != p && Vector2.Distance(o.Pos, q.Pos) < 3).Select(o => o.Label + " " + o.Status + " d " + Vector2.Distance(o.Pos, q.Pos).ToString("0.0"))))));
                var nowIds = new HashSet<int>(s.Peds.Select(p => p.Id));
                foreach (var kv in lastPed.ToList()) if (!nowIds.Contains(kv.Key))
                    {
                        var q = kv.Value; lastPed.Remove(kv.Key); if (q.Technician) continue;
                        var sq = s.Map.Square; float ed = Math.Min(Math.Min(q.Pos.X - sq.Min.X, sq.Max.X - q.Pos.X), Math.Min(q.Pos.Y - sq.Min.Y, sq.Max.Y - q.Pos.Y));
                        if (ed < PeopleManager.ExitBand + 1) leftAtEdge++; else { offEdge++; offDiag = q.Label + " left " + ed.ToString("0") + " m from the edge, " + q.Status; }
                    }
                foreach (var p in s.Peds) lastPed[p.Id] = p;
                int popNow = s.Peds.Count(p => !p.Technician && !p.Extra); popMin = Math.Min(popMin, popNow); popMax = Math.Max(popMax, popNow);
                foreach (var ev in s.Sandbox.Active) types.Add(ev.Type);
                if (s.Time - lastHd >= 5) { lastHd = s.Time; foreach (var v in GridKnowledge.Robots(s.Grid, s.Time)) { Vector2 d0; if (hdg.TryGetValue(v.Id, out d0) && Vector2.Dot(d0, v.Dir) < 0.7f) turns++; hdg[v.Id] = v.Dir; } }
            });
        }
        catch (Exception ex) { err = ex.ToString(); }
        foreach (var ev in L.Sandbox.Done) types.Add(ev.Type);
        Console.WriteLine("    20 min: " + L.Stats.Delivered + " delivered, " + L.Incidents.All.Count + " incidents (" + string.Join(", ", L.Incidents.All.GroupBy(i => i.Kind).Select(g => g.Key + " " + g.Count())) + "), outcomes " + string.Join(" ", L.Incidents.All.Where(i => i.Outcome != null).GroupBy(i => i.Outcome).Select(g => g.Key + "×" + g.Count())) + ", crews " + L.Incidents.CrewsSent + ", replacements " + L.Incidents.Replacements + ", event types " + string.Join(",", types));
        Console.WriteLine("    movement: people walked " + (pedDist / 1000).ToString("0.0") + " km, robots drove " + (robDist / 1000).ToString("0.0") + " km");
        Check("long session: no exception", err == null, err ?? "");
        Check("long session: robots never vanish (only outcome C or test robots leave)", vanished == 0, vDiag);
        Console.WriteLine("    position steps above walking pace (people / robots): " + jumpsP + " / " + jumpsR + " (> 1.5 m: " + bigP + " / " + big + "; worst " + maxJ.ToString("0.00") + " m)");
        Check("long session: no teleport jumps (robots: none above driving pace;  people: none above 1.5 m in one step)", jumpsR == 0 && bigP == 0, jumpsR + " robot / " + bigP + " person > 1.5 m; worst " + jDiag + " | by previous status: " + string.Join("; ", jumpWhy.OrderByDescending(k => k.Value).Take(6).Select(k => k.Key + " ×" + k.Value)));
        Check("long session: nobody inside a building", inBR == 0 && inBP == 0, inBR + " / " + inBP);
        Check("long session: random events include breakdowns / interference / converge", types.Count >= 6, string.Join(",", types));
        Console.WriteLine("    people lifecycle: " + L.People.Exits + " exits at the map edge, " + L.People.Exited + " walked off, " + L.People.Entered + " walked in, " + L.People.StuckFixes + " stuck recoveries, " + L.People.StuckRemoved + " removed after 3 failed recoveries; population " + pop0 + " → " + popMin + "–" + popMax + "; longest without progress " + worstStuck.ToString("0") + " s");
        Check("people: nobody stays stuck (no 2 m progress) for more than 85 s outside a valid wait (3 recoveries of 20 s each, then removed at 80 s)", worstStuck <= 4 * PeopleManager.StuckAfter + 5, worstStuck.ToString("0") + " s: " + stuckDiag);
        Check("long session: no car stopped for good (longest stop < 180 s, a few signal cycles in a queue)", carWorst < 180, "longest " + carWorst.ToString("0") + " s: " + carDiag);
        foreach (var kv in waitWhy.OrderByDescending(k => k.Value).Take(15)) Console.WriteLine("      wait-with-room " + kv.Value + " × " + kv.Key);
        Console.WriteLine("    people at robots (samples every 0.25 s): passing " + robPass + ", waiting with room to pass " + robWaitRoom + ", waiting on walkways too narrow to pass " + robWaitNarrow);
        Check("people walk round robots where the walkway has room (≥ 70 % of samples at a robot with room are passes; the rest are short corner standoffs)", robPass >= 0.7 * (robPass + robWaitRoom), robPass + " passing / " + robWaitRoom + " waiting with room; e.g. " + waitDiag);
        Check("people: walk off the map at the edge exits and are replaced there (population kept, references removed)", L.People.Exits > 0 && L.People.Exited > 0 && leftAtEdge >= L.People.Exited && L.Peds.All(p => !p.Gone) && popMin >= pop0 - 4 && popMax <= pop0, leftAtEdge + " left at the edge, " + L.People.Exited + " exited");
        Check("people: nobody disappears away from the map edge (except after 3 failed stuck recoveries)", offEdge <= L.People.StuckRemoved, offEdge + " / " + L.People.StuckRemoved + " " + offDiag);
        Check("long session: no technician dispatched without a player request (" + L.Incidents.All.Count(i => i.NeedPeople) + " recovery recommendations waiting)", L.Incidents.CrewsSent == 0);
        Check("long session: incidents older than 10 min are resolved or await the player's request", L.Incidents.All.All(i => !i.Open || L.Time - i.T < 600 || (i.Crew == null && !i.CrewAuthorized)), string.Join("; ", L.Incidents.All.Where(i => i.Open && L.Time - i.T >= 600).Select(i => i.Title + " " + i.StageLabel + " " + i.CrewStatus + (i.Crew != null ? " crew " + Diag(L, i.Crew, "tech") + " d=" + Vector2.Distance(i.Crew.Pos, i.Robot.Pos).ToString("0.0") + " tries " + i.Crew.Tries + " robot " + Diag(L, i.Robot, "robot") + " nearest " + string.Join(" ; ", L.Robots.Where(q => Vector2.Distance(q.Pos, i.Crew.Pos) < 4).Select(q => Diag(L, q, "near") + " stillT " + q.StillT.ToString("0"))) : "") + " log: " + string.Join(" / ", i.Log.Skip(Math.Max(0, i.Log.Count - 4)).Select(l => l.T.ToString("0") + " " + l.Text)))));
        // Protocol Grid heading: what the Grid shows is what the robot reported (fresh report → same heading), and turns show up
        int hdBad = 0, hdN = 0; foreach (var r in L.Robots.Where(q => q.Connected && L.Grid.On)) { L.Grid.Heartbeat(r, L.Time, true); var v = GridKnowledge.Robots(L.Grid, L.Time).FirstOrDefault(q => q.Id == r.Id); if (v == null) continue; hdN++; if (Vector2.Distance(v.Dir, r.Dir) > 1e-3f || Vector2.Distance(v.Pos, r.Pos) > 1e-3f) hdBad++; }
        Check("Protocol Grid: reported position and heading match each connected robot; turns are reported", hdN > 0 && hdBad == 0 && turns > 0, hdN + " robots, " + hdBad + " mismatched, " + turns + " turns (> 45°) seen in 5 s samples");
        Check("long session: people and robots keep moving", pedDist > 60 * 1200 * 0.4 && robDist > 1000 && L.Stats.Delivered >= 10, L.Stats.Delivered + " delivered");
    }

    /// <summary>West Nanjing Rd × Wujiang Rd × Qinghai Rd (node 4475361259, beside Windows Garage): Wujiang Rd joins at 36°; the
    /// zebras used to end inside the other road and cars, robots and people deadlocked there (team screenshot 2026-12-02).</summary>
    static void WindowsGarageJunction(CityMap fullMap)
    {
        Console.WriteLine("25 West Nanjing Rd × Wujiang Rd junction (Windows Garage)");
        const long N = 4475361259; var S0 = Simulation.Create(fullMap, fullMap, new SimConfig { Seed = 7 }, new FirstSliceSpec { Robots = 0, People = 0, Cars = 0 });
        var node = fullMap.Nodes[N]; var roads = node.Segments.Where(o => o.IsRoad && !o.Shared).ToList();
        int inRoad = 0, unlinked = 0; string ir = "";
        foreach (var net in new[] { S0.PedNet, S0.RobotNet })
            foreach (var e in net.Edges.Where(e => e.Node == N && e.Kind == EdgeKind.Crossing))
            {
                foreach (var end in new[] { e.Pts[0], e.Pts[e.Pts.Count - 1] })
                    foreach (var o in roads) if (o.Id != e.Seg) { float d = o.CarLateral(end); if (d < o.CarriagewayW / 2) { inRoad++; ir = net.Mode + " zebra " + e.Seg + " end in " + o.Id; } }
                foreach (int pl in new[] { e.From, e.To }) if (!net.Out[pl].Any(x => net.Edges[x].Kind == EdgeKind.Along)) unlinked++;
            }
        Check("junction geometry: every zebra end is on a sidewalk (outside the other roads) and joins a walkway", inRoad == 0 && unlinked == 0, inRoad + " ends in a road " + ir + ", " + unlinked + " unlinked");
        int pedX = 0, robX = 0, carsThrough = 0; var dirs = new HashSet<string>(); double worst = 0; string who = "";
        foreach (int seed in new[] { 7, 11, 23 })
        {
            var s = Simulation.Create(fullMap, fullMap, new SimConfig { Seed = seed, ContinuousOrders = true }, new FirstSliceSpec { Robots = 3, People = 60, Cars = 30 });
            var onX = new Dictionary<Agent, int>(); var carSeg = new Dictionary<int, string>(); var carStill = new Dictionary<int, double>();
            s.Run(15 * 60, x =>
            {
                foreach (var a in x.Peds.Cast<Agent>().Concat(x.Robots))
                {
                    int cur = a.HasRoute && a.Edge.Kind == EdgeKind.Crossing && a.Edge.Node == N ? a.Edge.Id : -1; int was; onX.TryGetValue(a, out was);
                    if (was > 0 && cur != was) { var e = (a is Robot ? x.RobotNet : x.PedNet).Edges[was]; if (a is Robot) robX++; else { pedX++; dirs.Add(e.Seg + ":" + e.From + ">" + e.To); } }
                    onX[a] = cur > 0 ? cur : 0;
                    if (Vector2.Distance(a.Pos, node.P) < 40 && a.StillT > worst) { worst = a.StillT; who = (a is Robot ? "robot " : "ped ") + a.Status + " seed " + seed; }
                }
                foreach (var c in x.Traffic.Cars)
                {
                    string sg; if (carSeg.TryGetValue(c.Id, out sg) && sg != c.Seg.Id && (c.Seg.A == N || c.Seg.B == N) && fullMap.Segments[sg] is var p0 && (p0.A == N || p0.B == N)) carsThrough++;
                    carSeg[c.Id] = c.Seg.Id;
                    double t; carStill.TryGetValue(c.Id, out t); t = c.V < 0.05f && Vector2.Distance(c.Pos, node.P) < 40 ? t + x.Cfg.Step : 0; carStill[c.Id] = t;
                    if (t > worst) { worst = t; who = "car " + c.Wait + " seed " + seed; }
                }
            });
        }
        Check("people cross its zebras in both directions", pedX > 10 && dirs.Count >= 4, pedX + " crossings, " + dirs.Count + " zebra directions");
        Check("robots cross it (yielding to people as before)", robX > 0, robX + " robot crossings");
        Check("cars turn through it", carsThrough > 10, carsThrough + " cars through the junction");
        Check("nobody stuck there: no car, robot or person stopped > 120 s within 40 m (3 seeds × 15 min)", worst < 120, "longest " + worst.ToString("0") + " s: " + who);
    }

    static void ScenePlacement(CityMap fullMap)
    {
        Console.WriteLine("24 Protocol Tests: the Free Roam viewer is placed at each scene (scene unchanged)");
        int ok = 0; var bad = new List<string>();
        foreach (var id in ProtocolScene.Ids)
        {
            var sim = ProtocolScene.NewSim(fullMap, 7); var sc = new ProtocolScene(id, true, sim);
            var w = new PlayerWalker(sim); bool placed = w.ViewPoint(sc.Focus); string why;
            float d = Vector2.Distance(w.Pos, sc.Focus); bool safe = placed && w.Allowed(w.Pos, out why) && !sim.InBuilding(w.Pos);
            for (int i = 0; i < 20 * 20; i++) sc.Step();   // 20 s of the scene
            var near = sim.Robots.Where(r => r.Test || r.Id >= 5000).Select(r => Vector2.Distance(r.Pos, sc.Focus)).DefaultIfEmpty(9999).Min();
            float face = Vector2.Dot(Vector2.Normalize(sc.Focus - w.Pos), new Vector2((float)Math.Cos(w.Yaw), (float)Math.Sin(w.Yaw)));
            if (safe && d >= 8 && d <= 20 && face > 0.99f && near < 120) ok++; else bad.Add(id + " placed " + placed + " d " + d.ToString("0") + " face " + face.ToString("0.00") + " nearest scene robot " + near.ToString("0") + " m");
        }
        Check("every scene: viewer 8–20 m from the scene on pedestrian ground, facing it; the scene's robots are there", ok == ProtocolScene.Ids.Length, ok + " / " + ProtocolScene.Ids.Length + (bad.Count > 0 ? " :: " + string.Join("; ", bad) : ""));
        // the viewer is a ghost: placing it does not change the scene's result
        var a = ProtocolScene.NewSim(fullMap, 7); var ra = new ProtocolScene("conflict", true, a).Run();
        var b = ProtocolScene.NewSim(fullMap, 7); var sb = new ProtocolScene("conflict", true, b); new PlayerWalker(b).ViewPoint(sb.Focus); var rb = sb.Run();
        Check("placing the viewer leaves the scene's result unchanged (same seed → same result)", ra.ToString() == rb.ToString(), ra + " | " + rb);
    }

    static void Demonstrations(CityMap fullMap)
    {
        Console.WriteLine("30 Protocol Tests demonstrations: fixed start, real Grid stages, repeatable (3 runs each)");
        var heads = new Dictionary<string, string[]>
        {
            { "conflict", new[] { "Conflict detected", "Lane clear: robot proceeds" } }, { "headon", new string[0] },
            { "observe", new[] { "Robot report", "Robot rerouted" } }, { "comply", new[] { "Violation detected" } },
            { "people", new[] { "Robot gives way" } }, { "report", new[] { "Human report" } },
            { "knockdown", new[] { "Contact", "Robot knocked over", "Company notified", "Operator requests assistance", "Technician dispatched", "Technician arrived", "Repairing", "Robot upright", "Robot moving again", "Technician leaving" } },
        };
        bool same = true, goals = true, clean = true, staged = true, view = true, ended = true, camOk = true, pedsOk = true; var camInfo = new List<string>(); string pedInfo = ""; double maxEnd = 0; var info = new List<string>(); var bad = new List<string>();
        foreach (var d in ProtocolDemos.All)
        {
            string first = null, firstStages = null; int runs = 0;
            for (int k = 0; k < 3; k++)
            {
                var sim = ProtocolDemos.NewSim(fullMap);
                int peds0 = sim.Peds.Count, cars0 = sim.Traffic != null ? sim.Traffic.Cars.Count : 0;
                var sc = new ProtocolScene(d.Id, true, sim, true);
                var w = new PlayerWalker(sim); var obs = sc.Observe(w);
                if (obs == null || obs.Height < 8 || w.InBuilding(obs.Eye) || !w.Sight(obs.Eye, obs.Look)) { view = false; bad.Add(d.Id + " observation " + (obs == null ? "none" : "h " + obs.Height + " sight " + w.Sight(obs.Eye, obs.Look))); }
                int maxPeds = 0, maxCars = 0, onSeg = 0, seen = 0, pedSamples = 0, pedMoving = 0; var walked = new Dictionary<int, float>(); var lastP = new Dictionary<int, Vector2>();
                var res = sc.Run(x =>
                {
                    maxPeds = Math.Max(maxPeds, x.Sim.Peds.Count); if (x.Sim.Traffic != null) maxCars = Math.Max(maxCars, x.Sim.Traffic.Cars.Count);
                    if (x.Sim.Ticks % 10 != 0 || obs == null) return;
                    foreach (var r in x.Sim.Robots)
                    {   // the elevated camera sees every robot on the scene's street: inside the view (±48° across, 35° up / down) and not behind a building
                        float segD; Polyline.Project(x.Sim.Map.Segments[x.MainSeg].Points, r.Pos, out segD);
                        if (!r.Test || r.Gone || !r.HasRoute || segD > 15 || Vector2.Distance(r.Pos, obs.Eye) < 8) continue;   // (right under the camera: seen by looking down)   // the scene area: its street and 15 m around it (entrances, turn-offs)
                        onSeg++; var rel = r.Pos - obs.Eye; float yawOff = Math.Abs((float)Math.IEEERemainder(Math.Atan2(rel.Y, rel.X) - obs.Yaw, 2 * Math.PI));
                        float down = -(float)Math.Atan2(obs.Height, Math.Max(0.5f, rel.Length()));
                        if (yawOff < 0.84f && Math.Abs(down - obs.Pitch) < 0.61f && w.Sight(obs.Eye, r.Pos)) seen++;
                        else if (k == 0 && Environment.GetEnvironmentVariable("STP_CAMDBG") == d.Id) Console.WriteLine("       miss " + r.Label + " yawOff " + (yawOff * 57.3f).ToString("0") + " down " + (down * 57.3f).ToString("0") + " pitch " + (obs.Pitch * 57.3f).ToString("0") + " sight " + w.Sight(obs.Eye, r.Pos) + " d " + rel.Length().ToString("0") + " segD " + segD.ToString("0") + " t " + x.Elapsed.ToString("0"));
                    }
                    foreach (var p in x.Sim.Peds)
                    {
                        pedSamples++; if (p.StillT < 2) pedMoving++;
                        Vector2 lp; if (lastP.TryGetValue(p.Id, out lp)) { float wd; walked.TryGetValue(p.Id, out wd); walked[p.Id] = wd + Vector2.Distance(lp, p.Pos); }
                        lastP[p.Id] = p.Pos;
                    }
                });
                if (onSeg > 0 && seen < 0.9 * onSeg) { camOk = false; bad.Add(d.Id + " camera sees " + seen + "/" + onSeg); }
                if (k == 0) camInfo.Add(d.Id + " " + seen + "/" + onSeg + (obs != null ? " (h " + obs.Height.ToString("0") + " m, " + (obs.Pitch * 180 / Math.PI).ToString("0") + "°)" : ""));
                if (d.Id == "people")
                {
                    float frac = pedSamples > 0 ? (float)pedMoving / pedSamples : 0, least = walked.Values.DefaultIfEmpty(0).Min();
                    if (frac < 0.7f || least < 15 || walked.Count < ProtocolScene.DemoWalkers) { pedsOk = false; bad.Add("people moving " + frac.ToString("0.00") + " least walked " + least.ToString("0") + " m, " + walked.Count + " people"); }
                    if (k == 0) pedInfo = walked.Count + " people moving in " + (frac * 100).ToString("0") + " % of samples; each walked ≥ " + least.ToString("0") + " m";
                }
                int expectPeds = d.Id == "people" ? ProtocolScene.DemoWalkers : d.Id == "knockdown" ? 2 : 0;   // knockdown: the pedestrian + the technician maxEnd = Math.Max(maxEnd, res.EndT);
                if (peds0 != 0 || cars0 != 0 || maxPeds > expectPeds || maxCars > 0 || sim.Sandbox.Done.Count + sim.Sandbox.Active.Count > 0) { clean = false; bad.Add(d.Id + " peds " + peds0 + "/" + maxPeds + " cars " + maxCars + " events " + (sim.Sandbox.Done.Count + sim.Sandbox.Active.Count)); }
                if (!res.Goal) { goals = false; bad.Add(d.Id + " run " + k + " goal not met: " + res); }
                if (res.TimedOut) { ended = false; bad.Add(d.Id + " timed out"); }
                var hs = sc.Stages.Select(x => x.Head).ToList();
                if (!heads[d.Id].All(hs.Contains) || hs.Count < 3 || !hs.Last().StartsWith("Demonstration")) { staged = false; bad.Add(d.Id + " stages " + string.Join(" > ", hs)); }
                string key = res + " end " + res.EndT.ToString("0.00"), st = string.Join("|", sc.Stages.Select(x => x.T.ToString("0.00") + x.Head + x.Text));
                if (k == 0) { first = key; firstStages = st; info.Add(d.Id + " " + res.EndT.ToString("0") + " s, " + sc.Stages.Count + " stages: " + string.Join(" > ", hs.Distinct())); }
                else if (key != first || st != firstStages) { same = false; bad.Add(d.Id + " run " + k + " differs"); }
                runs++;
            }
        }
        foreach (var l in info) Console.WriteLine("     " + l);
        if (Environment.GetEnvironmentVariable("STP_DEMO") != null) { var ds = ProtocolDemos.Create(fullMap, Environment.GetEnvironmentVariable("STP_DEMO")); ds.Run(); foreach (var ev in ds.Sim.Events.Where(z => z.Contains("walker"))) Console.WriteLine("       " + ev); foreach (var x in ds.Stages) Console.WriteLine("       " + x.T.ToString("0.0") + " " + x.Head + " — " + x.Text); }
        string B() => bad.Count > 0 ? " :: " + string.Join("; ", bad.Take(6)) : "";
        Check("demonstrations start clean: only the scene's own robots / people, no cars, no random events, no background people", clean, ProtocolDemos.All.Length + " demos" + B());
        Check("every demonstration reaches its expected outcome (3 / 3 runs each)", goals, B());
        Check("every demonstration ends on its own completion criteria, not the time cap", ended, B());
        Check("repeatable: the 3 runs of each demonstration are identical (result, end time and every stage)", same, B());
        Check("the info panel's stages come from real Grid events and include the scene's key steps", staged, B());
        Check("elevated observation point: ≥ 8 m above the scene's street, never inside / behind a building", view, B());
        Check("the fixed elevated camera shows the robots in the scene area (street + 15 m; ≥ 90 % of samples in view)", camOk, string.Join("; ", camInfo) + B());
        Check("every Protocol Test ends within its 30 s hard limit (longest " + maxEnd.ToString("0.0") + " s)", maxEnd <= ProtocolDemos.MaxSeconds && ended, B());
        {   // forced time-out: a 3 s limit on the conflict demo (its conflict is only prevented at 14 s) must report NOT demonstrated
            ProtocolDemos.SetSeconds("conflict", 3); var tc = ProtocolDemos.Create(fullMap, "conflict"); var tr = tc.Run(); ProtocolDemos.SetSeconds("conflict", ProtocolDemos.MaxSeconds);
            ProtocolDemos.SetSeconds("people", 999); double capped = ProtocolDemos.Seconds("people"); ProtocolDemos.SetSeconds("people", ProtocolDemos.MaxSeconds);
            Check("a test that has not shown its behaviour at the time limit stops, is marked incomplete with the reason, never successful; limits above 30 s are clamped", tr.TimedOut && !tr.Goal && tr.EndT <= 3.2 && (tr.Ending ?? "").Contains("not demonstrated") && capped == ProtocolDemos.MaxSeconds,
                "end " + tr.EndT.ToString("0.0") + " s, goal " + tr.Goal + ", \"" + tr.Ending + "\", 999 s → " + capped + " s");
        }
        Check("robots among people: the " + ProtocolScene.DemoWalkers + " people keep walking (fixed routes) during the demonstration", pedsOk, pedInfo + B());
        {   // [2026-12-03] Robot knockdown and human recovery: the real chain, in order, with a visible fall, a walking technician and no identification
            var ks = ProtocolDemos.NewSim(fullMap); var kd = new ProtocolScene("knockdown", true, ks, true);
            Robot kr = null; Vector2 tipPos = default; float movedWhileDown = 0, techJump = 0; bool techInBld = false; Pedestrian tech = null; var tl = new Dictionary<int, Vector2>();
            var kres = kd.Run(x =>
            {
                kr = kr ?? x.Sim.Robots.FirstOrDefault(r => r.Label == "M-01");
                if (kr != null && kr.Tipped) { if (tipPos == default) tipPos = kr.Pos; movedWhileDown = Math.Max(movedWhileDown, Vector2.Distance(tipPos, kr.Pos)); }
                foreach (var p in x.Sim.Peds.Where(q => q.Technician)) { tech = p; Vector2 l0; if (tl.TryGetValue(p.Id, out l0)) techJump = Math.Max(techJump, Vector2.Distance(l0, p.Pos)); tl[p.Id] = p.Pos; if (x.Sim.InBuilding(p.Pos)) techInBld = true; }
            });
            var order = new[] { "Contact", "Robot knocked over", "Company notified", "Operator requests assistance", "Technician dispatched", "Technician arrived", "Repairing", "Robot upright", "Robot moving again" };
            var firstAt = order.Select(h => kd.Stages.FirstOrDefault(z => z.Head == h)?.T ?? -1).ToList();
            bool inOrder = firstAt.All(v => v >= 0) && firstAt.Zip(firstAt.Skip(1), (a, b) => a <= b).All(z => z);
            var inc = ks.Incidents.All.FirstOrDefault(i => i.RobotLabel == "M-01");
            bool noId = ks.Grid.Log.All(e => e.Text == null || !System.Text.RegularExpressions.Regex.IsMatch(e.Text, @"\bP\d+\b"));
            Check("knockdown test: kicked over → robot report → Grid confirms and marks the area → scripted operator requests assistance → technician dispatched, arrives, repairs → robot upright and moving, within 30 s",
                kres.Goal && !kres.TimedOut && kres.EndT <= ProtocolDemos.MaxSeconds && inOrder, "end " + kres.EndT.ToString("0.0") + " s; " + string.Join(", ", order.Zip(firstAt, (h, v) => h + " " + v.ToString("0.0"))));
            Check("knockdown test: the robot fell over visibly (tilt " + (kr?.TipAngle ?? 0) + "°, fall time recorded), stayed out of service until the repair ended, and other robots were kept away",
                kr != null && kr.TipT > 0 && kr.UprightT > kr.TipT && movedWhileDown < 0.01f && ks.Grid.Log.Any(e => e.Tag == "DECIDE" && e.Text.Contains("marked blocked")) && ks.Grid.Log.Count(e => e.Tag == "DECIDE" && e.Text.Contains("re-planned") && e.RobotId == kr.Id) == 0,
                "moved while down " + movedWhileDown.ToString("0.00") + " m");
            Check("knockdown test: the technician appeared on a sidewalk, walked (no jump > 0.5 m per step), never in a building, and walks away on the pedestrian network",
                tech != null && techJump < 0.5f && !techInBld && tech.Leaving && tech.HasRoute, "max step " + techJump.ToString("0.00") + " m");
            Check("knockdown test: incident cleared but kept in the history; the Grid never names the person (cause: external force, no person identified)",
                inc != null && !inc.Open && inc.Outcome == "A" && ks.Incidents.All.Contains(inc) && noId && ks.Grid.Log.Any(e => e.Text != null && e.Text.Contains("No person identified")));
        }
        // early exit: Cancel stops every scripted step and Grid listener; Step does nothing afterwards; safe twice; a new demo starts clean
        {
            var cs = ProtocolDemos.NewSim(fullMap); var c1 = new ProtocolScene("observe", true, cs, true);
            for (int i = 0; i < 20 * 5; i++) c1.Step();
            int robots0 = cs.Robots.Count; double t1 = cs.Time; c1.Cancel(); c1.Cancel();
            for (int i = 0; i < 50; i++) c1.Step();
            int st0 = c1.Stages.Count; cs.Grid.Emit("PREDICT", "after cancel", 0, null, "x", "x");
            var c2 = ProtocolDemos.Create(fullMap, "conflict"); var r2 = c2.Run();
            bool okCancel = c1.State == SceneState.Cancelled && cs.Time == t1 && c1.Stages.Count == st0 && !c1.Done && r2.Goal && c2.State == SceneState.Completed;
            Check("early exit: Cancel stops the scene (no further steps, scripted actions or Grid listener), is safe twice, and the next demo runs normally", okCancel,
                "state " + c1.State + ", time frozen " + (cs.Time == t1) + ", stages " + st0 + "→" + c1.Stages.Count + ", robots " + robots0 + ", next demo " + c2.State + " goal " + r2.Goal);
        }
        // tests removed from the menu still work in Free Roam: their Sandbox events start and the Grid reacts
        var F = Simulation.Create(fullMap, fullMap, new SimConfig { Seed = 30, ContinuousOrders = true }, new FirstSliceSpec { Robots = 0, People = 300, Cars = 0 }); F.Run(60);
        var started = new List<string>();
        foreach (var ev in new[] { "converge", "crowd", "disconnect" }) { var t = F.Sandbox.Trigger(ev); if (t != null) started.Add(ev); F.Run(20); }
        Check("removed demos (fair, crowd, lost) stay available in Sandbox → Events and the Grid (converge, crowd, disconnect start)", started.Count == 3, string.Join(", ", started));
        Check("removed demos are not in the Protocol Tests menu; the menu lists only retained demos", ProtocolDemos.Removed.All(r => !ProtocolDemos.IsDemo(r.Id)) && ProtocolDemos.All.All(x => ProtocolScene.Ids.Contains(x.Id) || x.Id == "knockdown"), string.Join(", ", ProtocolDemos.All.Select(x => x.Id)));
    }

    static void Trees(CityMap fullMap)
    {
        Console.WriteLine("31 Trees and greenery: spread over the city, never on roads, walkways, zebras or junctions");
        var sim = Simulation.Create(fullMap, fullMap, new SimConfig { Seed = 31 }, new FirstSliceSpec { Robots = 0, People = 0, Cars = 0 });
        var T = sim.Map.Trees; var w = new PlayerWalker(sim); var map = sim.Map;
        var sq = map.Square; Vector2 lo = sq != null ? sq.Min : new Vector2(-600), hi = sq != null ? sq.Max : new Vector2(600);
        int cellsX = (int)Math.Ceiling((hi.X - lo.X) / 100), cellsY = (int)Math.Ceiling((hi.Y - lo.Y) / 100);
        var used = new HashSet<int>(T.Select(t => (int)((t.P.X - lo.X) / 100) * 1000 + (int)((t.P.Y - lo.Y) / 100)));
        Console.WriteLine("     " + T.Count + " trees (plane " + T.Count(t => t.Kind == 0) + ", round " + T.Count(t => t.Kind == 1) + ", shrubs " + T.Count(t => t.Kind == 2) + "), heights " + T.Min(t => t.Height).ToString("0.0") + "–" + T.Max(t => t.Height).ToString("0.0") + " m, in " + used.Count + " of " + cellsX * cellsY + " 100 m cells");
        Check("trees spread across the city (≥ 300 trees, in ≥ 40 % of 100 m cells, 3 kinds, varied heights)", T.Count >= 300 && used.Count >= 0.4 * cellsX * cellsY && T.Select(t => t.Kind).Distinct().Count() == 3 && T.Max(t => t.Height) - T.Min(t => t.Height) > 5, T.Count + " trees, " + used.Count + " cells");
        int onGround = 0, inRoad = 0, inBld = 0, nearZebra = 0, nearJunction = 0, nearPole = 0; var why = new List<string>();
        var deg = new Dictionary<long, int>(); foreach (var sg in map.Segments.Values.Where(x => x.IsRoad)) foreach (var id in new[] { sg.A, sg.B }) { int c; deg.TryGetValue(id, out c); deg[id] = c + 1; }
        var junctions = deg.Where(kv => kv.Value >= 2 && map.Nodes.ContainsKey(kv.Key)).Select(kv => map.Nodes[kv.Key].P).ToList();
        var walkEdges = sim.PedNet.Edges.Concat(sim.RobotNet.Edges).ToList();
        foreach (var t in T)
        {
            bool sw; int cr; string y;
            if (w.OnGround(t.P, out sw, out cr) || w.Allowed(t.P, out y)) { onGround++; if (why.Count < 3) why.Add("ground " + t.P); }
            foreach (var e in walkEdges)
            {
                if (Vector2.Distance(e.Pts[0], t.P) > 200 + e.Length) continue;
                float d; Polyline.Project(e.Pts, t.P, out d);
                if (e.Kind == EdgeKind.Crossing ? d < WalkNetwork.CrossingWidth / 2 + 1 : d < e.Width / 2 + t.Trunk) { if (e.Kind == EdgeKind.Crossing) nearZebra++; else onGround++; if (why.Count < 3) why.Add(e.Kind + " " + t.P); }
            }
            foreach (var sg in map.Segments.Values) if (sg.IsRoad && sg.CarLateral(t.P) < sg.CarriagewayW / 2 + t.Trunk) { inRoad++; if (why.Count < 3) why.Add("road " + sg.Id); break; }
            if (sim.InBuilding(t.P)) inBld++;
            if (junctions.Any(j => Vector2.Distance(j, t.P) < 9.9f)) nearJunction++;
            if ((map.StreetLights ?? new List<StreetLight>()).Any(l => Vector2.Distance(l.P, t.P) < 1.5f)) nearPole++;
        }
        Check("no tree on a sidewalk / robot walkway / zebra, in a carriageway or in a building; none on pedestrian ground (inaccessible areas stay inaccessible)",
            onGround + inRoad + inBld + nearZebra == 0, "walkway / ground " + onGround + ", road " + inRoad + ", building " + inBld + ", zebra " + nearZebra + (why.Count > 0 ? " :: " + string.Join("; ", why) : ""));
        Check("no tree within 10 m of a road junction (sight lines) or 1.5 m of a street light", nearJunction + nearPole == 0, "junction " + nearJunction + ", light " + nearPole);
        Check("tree trunks are solid for the first-person walker (collider = trunk radius)", T.All(t => w.InBuilding(t.P)), "every trunk blocks");
        var a = Greenery.Build(map, sim.PedNet, sim.RobotNet);
        Check("greenery is deterministic (same map → same trees)", a.Count == T.Count && a.Zip(T, (x, z) => x.P == z.P && x.Height == z.Height).All(b => b), a.Count + " / " + T.Count);
        // [UNITY CHANGE 2026-12-03] grass patches and flower beds
        var G = map.Grass; var F = map.Flowers;
        var gUsed = new HashSet<int>(G.Select(g => (int)((g.C.X - lo.X) / 100) * 1000 + (int)((g.C.Y - lo.Y) / 100)));
        Console.WriteLine("     " + G.Count + " grass patches (radius " + G.Min(g => g.R).ToString("0.0") + "–" + G.Max(g => g.R).ToString("0.0") + " m), " + F.Count + " flower beds (" + F.Sum(f => f.Count) + " flowers, " + F.Select(f => f.Palette).Distinct().Count() + " palettes)");
        Check("grass and flowers spread across the city, varied (≥ 200 patches in ≥ 35 % of 100 m cells, ≥ 60 flower beds in ≥ 5 palettes, varied sizes)",
            G.Count >= 200 && gUsed.Count >= 0.35 * cellsX * cellsY && F.Count >= 60 && F.Select(f => f.Palette).Distinct().Count() >= 5 && G.Max(g => g.R) - G.Min(g => g.R) > 1 && F.Select(f => f.Count).Distinct().Count() >= 5, gUsed.Count + " cells");
        int gBad = 0, gZebra = 0, gRoad = 0, gBld = 0, gNear = 0; var gWhy = new List<string>();
        var biz = map.Businesses.Select(z => z.P).ToList(); var poles = (map.StreetLights ?? new List<StreetLight>()).Select(l => l.P).Concat((map.SignalPoles ?? new List<SignalPole>()).Select(q => q.P)).ToList();
        foreach (var (pts, r, tag) in G.Select(g => (g.Poly.Concat(new[] { g.C }).ToList(), 0f, "grass")).Concat(F.Select(f => (new List<Vector2> { f.P }, f.R, "flowers"))))
            foreach (var q in pts)
            {
                bool sw; int cr; string y;
                if (w.OnGround(q, out sw, out cr) || w.Allowed(q, out y)) { gBad++; if (gWhy.Count < 3) gWhy.Add(tag + " on walkable ground " + q); }
                foreach (var e in walkEdges)
                {
                    if (Vector2.Distance(e.Pts[0], q) > 200 + e.Length) continue;
                    float d; Polyline.Project(e.Pts, q, out d);
                    if (e.Kind == EdgeKind.Crossing ? d < WalkNetwork.CrossingWidth / 2 + 1 + r : d < e.Width / 2 + 0.3f + r) { if (e.Kind == EdgeKind.Crossing) gZebra++; else gBad++; if (gWhy.Count < 3) gWhy.Add(tag + " " + e.Kind + " " + q); }
                }
                foreach (var sg in map.Segments.Values) if (sg.IsRoad && sg.CarLateral(q) < sg.CarriagewayW / 2 + r) { gRoad++; break; }
                if (sim.InBuilding(q)) gBld++;
                if (junctions.Any(j => Vector2.Distance(j, q) < 3.9f + r) || biz.Any(z => Vector2.Distance(z, q) < 2.9f + r) || poles.Any(z => Vector2.Distance(z, q) < 0.7f + r)) gNear++;
            }
        Check("no grass or flowers on a sidewalk / robot walkway / zebra, in a carriageway or a building (robot routes and pedestrian paths untouched)", gBad + gZebra + gRoad + gBld == 0,
            "walkway " + gBad + ", zebra " + gZebra + ", road " + gRoad + ", building " + gBld + (gWhy.Count > 0 ? " :: " + string.Join("; ", gWhy) : ""));
        Check("grass and flowers keep junctions (4 m), entrances (3 m) and street lights / signal poles (0.8 m) clear", gNear == 0, gNear + " too close");
        List<GrassPatch> g2; List<FlowerBed> f2; Greenery.Ground(map, sim.PedNet, sim.RobotNet, map.Trees, out g2, out f2);
        Check("grass and flowers are deterministic", g2.Count == G.Count && f2.Count == F.Count && g2.Zip(G, (x, z) => x.C == z.C).All(b => b), g2.Count + " / " + G.Count);
    }

    static void SandboxSpawn(CityMap fullMap)
    {
        Console.WriteLine("26 Sandbox spawning: additive people (1–100) and robots (1–5)");
        var A = P4Sim(fullMap, 26); A.Run(5);
        var ids0 = A.Robots.Select(r => r.Id).ToList(); var peds0 = A.Peds.ToList();
        var (added, why) = A.Delivery.AddRobots(null, 5, true);
        bool unique = A.Robots.Select(r => r.Id).Distinct().Count() == A.Robots.Count && A.Robots.Select(r => r.Label).Distinct().Count() == A.Robots.Count;
        bool kept = ids0.All(i => A.Robots.Any(r => r.Id == i)) && peds0.All(A.Peds.Contains);
        bool valid = added.All(r => r.Connected && (r.Life == RobotLife.Assigned && (r.HasRoute || r.Dwell > 0) || PedestrianController.IsParked(r)) && A.Restaurants.All.Any(x => r.DockedAt == x || r.Origin == x));
        A.Run(20); bool moving = added.Count(r => r.HasRoute) >= 1 && added.All(r => !A.InBuilding(r.Pos));
        Check("add 5 robots: 5 new unique robots at restaurants with an order and a route; nothing removed", added.Count == 5 && unique && kept && valid && moving, "unique " + unique + " kept " + kept + " valid " + valid + " moving " + moving + "; " + added.Count + " added (" + string.Join(", ", added.Select(r => r.Label + " " + r.Life)) + ") why " + why);
        A.Cfg.RobotLimit = A.Robots.Count + 2; var (a2, w2) = A.Delivery.AddRobots("M", 5, false);
        Check("fleet limit: only what fits is added, and the reason is reported", a2.Count == 2 && w2 != null && w2.Contains("fleet limit"), a2.Count + " / " + w2);
        int n0 = A.Peds.Count; var before = A.Peds.ToList(); int made = A.People.Add(100);
        Check("add 100 people: added at free sidewalk spots, nobody removed", made >= 95 && A.Peds.Count == n0 + made && before.All(A.Peds.Contains) && A.Peds.All(p => !A.InBuilding(p.Pos)), made + " made, " + A.Peds.Count + " now");
        int m1 = A.People.Add(1); Check("add 1 person", m1 == 1);

        Console.WriteLine("27 2,000 people: limit, spread-out spawning and performance");
        {
            var B = Simulation.Create(fullMap, fullMap, new SimConfig { Seed = 27 }, new FirstSliceSpec { Robots = 3, People = 60, Cars = 60 });
            int start = B.People.Count, got = 0; var sw0 = System.Diagnostics.Stopwatch.StartNew();
            for (int i = 0; i < 20 && B.People.Room > 0; i++) got += B.People.Add(500);
            double spawnMs = sw0.Elapsed.TotalMilliseconds;
            Check("people limit: Sandbox fills up to exactly " + B.Cfg.PeopleLimit + ", additively", B.People.Count == B.Cfg.PeopleLimit && got == B.Cfg.PeopleLimit - start, start + " + " + got + " = " + B.People.Count + " (spawning took " + spawnMs.ToString("0") + " ms)");
            Check("people limit: nothing more is added at the limit (Room 0)", B.People.Add(10) == 0 && B.People.Room == 0 && B.People.Count == B.Cfg.PeopleLimit);
            Check("2,000 people: unique ids, all on the walk network with a trip, none in a building", B.Peds.Select(p => p.Id).Distinct().Count() == B.Peds.Count && B.Peds.All(p => p.HasRoute && !B.InBuilding(p.Pos)));
            {   // [UNITY CHANGE] spawn spread: apart from each other, off the carriageways, over the whole map (not bunched, not on a grid)
                float minGap = float.MaxValue; var buf = new List<Pedestrian>(); var g2 = new SpatialGrid<Pedestrian>(4f, p => p.Pos); g2.Build(B.Peds);
                foreach (var p in B.Peds) { g2.Query(p.Pos, 2f, buf); foreach (var q in buf) if (q != p) minGap = Math.Min(minGap, Vector2.Distance(p.Pos, q.Pos)); }
                int onRoad = B.Peds.Count(p => { MapSegment g; return p.HasRoute && p.Edge.Kind == EdgeKind.Along && B.Map.Segments.TryGetValue(p.Edge.Seg, out g) && g.IsRoad && !g.Shared && g.CarLateral(p.Pos) < g.CarriagewayW / 2; });
                var cellsOf = B.Peds.GroupBy(p => ((int)Math.Floor(p.Pos.X / 100), (int)Math.Floor(p.Pos.Y / 100))).Select(gr => gr.Count()).ToList();
                var walkCells = B.PedNet.Edges.Where(e => e.Kind == EdgeKind.Along).SelectMany(e => Enumerable.Range(0, (int)(e.Length / 5) + 1).Select(k => B.PedNet.PointAt(new WalkNetwork.Spot { Edge = e.Id, At = Math.Min(e.Length, k * 5f) }))).Select(q => ((int)Math.Floor(q.X / 100), (int)Math.Floor(q.Y / 100))).Distinct().Count();
                var xs = B.Peds.Select(p => p.Pos.X).OrderBy(v => v).ToList(); var ys = B.Peds.Select(p => p.Pos.Y).OrderBy(v => v).ToList();
                int onGrid = B.Peds.Count(p => { var e = p.Edge; float r = (p.S - 1.5f) / 3f; return Math.Abs(r - (float)Math.Round(r)) < 0.01f; });
                Console.WriteLine("     spread: closest pair " + minGap.ToString("0.00") + " m, " + cellsOf.Count + "/" + walkCells + " walkable 100 m squares used, busiest square " + cellsOf.Max() + " people (mean " + cellsOf.Average().ToString("0.0") + "), x 10–90 % " + xs[xs.Count / 10].ToString("0") + "…" + xs[xs.Count * 9 / 10].ToString("0") + ", y " + ys[ys.Count / 10].ToString("0") + "…" + ys[ys.Count * 9 / 10].ToString("0") + "; on a carriageway " + onRoad + "; on the 3 m candidate grid " + onGrid);
                Check("spawning: nobody closer than " + PeopleManager.SpawnGap + " m to another person, nobody on a carriageway", minGap >= PeopleManager.SpawnGap - 0.01f && onRoad == 0, minGap.ToString("0.00") + " m, on road " + onRoad);
                Check("spawning: spread over the whole map (≥ 90 % of walkable 100 m squares used, busiest ≤ 4× the mean), not on a regular grid", cellsOf.Count >= 0.9 * walkCells && cellsOf.Max() <= 4 * cellsOf.Average() && onGrid < 0.05 * B.Peds.Count, cellsOf.Count + "/" + walkCells + ", busiest " + cellsOf.Max() + " vs mean " + cellsOf.Average().ToString("0.0") + ", on grid " + onGrid);
            }
            long plans0 = B.PedNet.Plans; var pos0 = B.Peds.ToDictionary(p => p, p => p.Pos); var sw = System.Diagnostics.Stopwatch.StartNew(); int inB = 0, overl = 0; double worst = 0; string err = "";
            try { B.Run(60, x => { if (x.Ticks % 40 == 0) { foreach (var p in x.Peds) { if (x.InBuilding(p.Pos)) inB++; foreach (var r in x.Robots) if (!PedestrianController.IsParked(r) && Vector2.Distance(p.Pos, r.Pos) < p.Radius + r.Radius - 0.05f) overl++; } } }); } catch (Exception ex) { err = ex.ToString(); }
            double ms = sw.Elapsed.TotalMilliseconds / (60 / B.Cfg.Step);
            int moved = B.Peds.Count(p => pos0.ContainsKey(p) && Vector2.Distance(pos0[p], p.Pos) > 5);
            Console.WriteLine("     " + ms.ToString("0.00") + " ms per simulation step with " + B.Peds.Count + " people, " + B.Robots.Count + " robots, " + (B.Traffic?.Cars.Count ?? 0) + " cars (step " + (B.Cfg.Step * 1000).ToString("0") + " ms of simulated time); " + ((B.PedNet.Plans - plans0) / 60.0).ToString("0.0") + " route plans per simulated second");
            Check("2,000 people: one simulated minute, no exceptions, nobody in a building or inside a robot", err == "" && inB == 0 && overl == 0, err + " in buildings " + inB + ", inside robots " + overl);
            Check("2,000 people: they keep walking (≥ 80 % moved > 5 m in a minute)", moved >= 0.8 * B.Peds.Count, moved + " / " + B.Peds.Count);
            Check("2,000 people: real time with room to spare (< 25 ms per step on this machine)", ms < 25, ms.ToString("0.00") + " ms per step");
        }

        Console.WriteLine("28 Restart Simulation: same seed, fresh state, settings kept");
        {   // SimulationRunner.Restart builds a new Simulation from the same (cached) map with the same seed and copied settings
            Func<Simulation> make = () => Simulation.Create(fullMap, fullMap, new SimConfig { Seed = 28, ContinuousOrders = true, PeopleLimit = 500 }, new FirstSliceSpec { Robots = 3, People = 40, Cars = 40 });
            var R = make(); R.People.Add(50); R.Delivery.AddRobots(null, 2, true); R.Run(120);
            var brk = R.Robots.FirstOrDefault(r => r.HasRoute && !r.Gone); if (brk != null) R.Incidents.MotorFault(brk); R.Run(20);
            var lights0 = fullMap.StreetLights;
            var F = make(); var G = make();   // "restart" and an independent fresh start
            Func<Simulation, string> state = x => x.Time + "|" + x.Peds.Count + "|" + x.Robots.Count + "|" + (x.Traffic?.Cars.Count ?? 0) + "|" + x.Incidents.All.Count(q => q.Open) + "|" + x.Events.Count + "|" + x.Grid.EventCount + "|" + x.Delivery.Delivered + "|" + string.Join(",", x.Peds.Select(p => p.Id + ":" + p.Pos.X.ToString("0.00")));
            Check("restart: everything back to the initial state (people, robots, cars, incidents, Grid, events), identical to a fresh start", state(F) == state(G) && F.Time == 0 && F.Incidents.All.Count(q => q.Open) == 0 && R.Incidents.All.Count(q => q.Open) > 0, state(F).Substring(0, Math.Min(80, state(F).Length)));
            Check("restart: settings kept, no duplicate street furniture", F.Cfg.PeopleLimit == 500 && F.Cfg.Seed == 28 && ReferenceEquals(fullMap.StreetLights, lights0));
            F.Run(30); G.Run(30); Check("restart: deterministic (same seed → same run)", state(F) == state(G));
        }

        Console.WriteLine("29 People and robots: no person-to-person blocking, robots keep right, people pass robots");
        {   // [UNITY CHANGE]
            var M = Simulation.Create(fullMap, fullMap, new SimConfig { Seed = 29, ContinuousOrders = true }, new FirstSliceSpec { Robots = 3, People = 60, Cars = 40 });
            M.People.Add(700); M.Delivery.AddRobots(null, 5, true);
            var stuck = new Dictionary<Pedestrian, double>(); double worstStuck = 0; string worstWhy = "";
            int onLine = 0, laneSamples = 0, contacts = 0, passes = 0; var ahead = new Dictionary<(Pedestrian, Robot), bool>();
            M.Run(240, x =>
            {
                if (x.Ticks % 4 != 0) return; double dt4 = 4 * x.Cfg.Step;
                foreach (var p in x.Peds)
                {   // still while free to go: not standing in a crowd, not at a red signal
                    bool held = p.StillT > 0 && p.StayUntil <= x.Time && !p.Status.StartsWith("WAITING: RED") && !(p.Technician && (p.AtRobot || p.Status.StartsWith("REPAIRING")));
                    double v; stuck.TryGetValue(p, out v); v = held ? v + dt4 : 0; stuck[p] = v; if (v > worstStuck) { worstStuck = v; worstWhy = p.Label + " " + p.Status; }
                }
                foreach (var r in x.Robots)
                {
                    if (!r.HasRoute || r.Edge.Kind != EdgeKind.Along || r.StillT > 0 || r.Status == null || !(r.Status.StartsWith("DELIVERING") || r.Status.StartsWith("TO PICKUP") || r.Status.StartsWith("RETURNING"))) continue;
                    var lg = r.Route[r.Leg]; if (r.S - lg.From < 8 || lg.To - r.S < 8) continue;   // well away from corners / zebras
                    float h = RobotController.Home(x, r); if (h >= 0) continue;   // walkway too narrow (or a one-robot lane): the middle
                    laneSamples++; if (Math.Abs(r.Lat - h) < 0.15f) onLine++;
                    foreach (var p in x.Peds)
                    {
                        float d = Vector2.Distance(p.Pos, r.Pos); if (d < p.Radius + r.Radius - 0.05f) contacts++;
                        if (d > 4) { ahead.Remove((p, r)); continue; }
                        float f, sd; Motion.Relative(r, p.Pos, out f, out sd); bool a2 = f > 0; bool was;
                        if (ahead.TryGetValue((p, r), out was) && was && !a2 && Math.Abs(sd) < 2.5f) passes++;   // went past the robot within 2.5 m beside it
                        ahead[(p, r)] = a2;
                    }
                }
            });
            Console.WriteLine("     " + M.Peds.Count + " people, " + M.Robots.Count + " robots: robots on their right-hand line " + onLine + "/" + laneSamples + " samples; people passed a moving robot " + passes + "×; longest still (free to go) " + worstStuck.ToString("0.0") + " s (" + worstWhy + ")");
            Check("robots keep a consistent side (right-hand line) on wide walkways while moving freely (≥ 90 % of samples)", laneSamples > 200 && onLine >= 0.9 * laneSamples, onLine + "/" + laneSamples);
            Check("people pass moving robots beside them, without contact", passes >= 20 && contacts == 0, passes + " passes, " + contacts + " contacts");
            Check("nobody permanently stuck (people and technicians: never still > 60 s when free to go)", worstStuck < 60, worstStuck.ToString("0.0") + " s " + worstWhy);
            // a technician walks through a standing crowd on its route (people never block people); a robot still blocks it
            var T = Simulation.Create(fullMap, fullMap, new SimConfig { Seed = 30 }, new FirstSliceSpec { Robots = 0, People = 0, Cars = 0 });
            var we = T.PedNet.Edges.Where(e => e.Kind == EdgeKind.Along && e.Length > 40 && e.Width >= 2.5f).OrderBy(e => e.Id).First();
            for (int i = 0; i < 12; i++) T.People.SpawnAt(new WalkNetwork.Spot { Edge = we.Id, At = 15 + (i / 3) * 1.2f }, 600, (i % 3 - 1) * 0.9f);
            var tech = T.People.SpawnTechnician(new WalkNetwork.Spot { Edge = we.Id, At = 2 }, new List<RouteLeg> { new RouteLeg(we.Id, 2, we.Length - 2) });
            tech.Leaving = true;   // walking a plain route (no incident): CrewStep leaves it to the normal walking rules
            double tt = T.Time; while (tech.HasRoute && !tech.Gone && T.Time - tt < 60) T.Tick();
            Check("a technician walks through a standing crowd (no person-to-person blocking)", tech != null && T.Time - tt < 60, (T.Time - tt).ToString("0") + " s for " + (we.Length - 4).ToString("0") + " m");
        }
    }

    static void RobotPanel(CityMap fullMap)
    {
        Console.WriteLine("23 Protocol Grid robot panel: request assistance, status, hold / resume, route review");
        {
            var A = P4Sim(fullMap, 23); var ok = Pick(A, r => r.StillT <= 0 && A.Grid.Robots.ContainsKey(r.Id));
            var res = A.Operator.RequestAssistance(ok.Id); var ia = A.Incidents.OpenFor(ok);
            bool pending = res.Ok && ia != null && ia.Kind == "assist" && ia.Stage == IncStage.Company && ia.Acked < 0;
            A.Run(IncidentManager.CompanyAck + IncidentManager.Diagnose + 1);
            Check("assistance (healthy robot): sent to the company, answered 'no fault', nothing changed by the request itself", pending && ia.Stage == IncStage.Resolved && ia.Outcome == "none" && ok.Crew == null && ok.Fault == null, res.Why + " → " + ia?.Outcome + " " + ia?.Log.LastOrDefault()?.Text);
            var bad = Pick(A, r => r != ok && r.StillT <= 0); bad.Fault = "motor";
            var rb = A.Operator.RequestAssistance(bad.Id); var ib = A.Incidents.OpenFor(bad);
            bool notYet = bad.Crew == null && bad.Fault == "motor";
            A.Run(IncidentManager.CompanyAck + IncidentManager.Diagnose + 1);
            bool crewSent = ib != null && ib.Crew != null && ib.Crew.Technician && bad.Fault == "motor" && Vector2.Distance(ib.Crew.Pos, bad.Pos) > 5;   // walking, not teleported, robot still broken
            float spawnD = ib?.Crew != null ? Vector2.Distance(ib.Crew.Pos, bad.Pos) : -1; bool spawnOk = ib?.Crew != null && !A.InBuilding(ib.Crew.Pos) && spawnD < IncidentManager.CrewMax + 5;
            // follow the technician step by step: statuses in order, no jumps (walks, never teleports), robot out of service while it works
            var seen = new List<string> { "Dispatched" }; float maxJump = 0; bool robotMoved = false; int inB = 0; double t0b = A.Time; var tech = ib?.Crew; var lastP = tech != null ? tech.Pos : default; var robP = bad.Pos;
            while (ib != null && ib.Open && A.Time - t0b < 400)
            {
                A.Tick(); foreach (var p in A.Peds) if (p.Technician && A.InBuilding(p.Pos)) inB++;
                if (ib.CrewStatus != null && (seen.Count == 0 || seen[seen.Count - 1] != ib.CrewStatus)) seen.Add(ib.CrewStatus);
                if (tech != null && !tech.Gone) { maxJump = Math.Max(maxJump, Vector2.Distance(tech.Pos, lastP)); lastP = tech.Pos; }
                if (ib.Open && Vector2.Distance(bad.Pos, robP) > 0.05f) robotMoved = true;
            }
            double tt = A.Time - t0b; string seq = string.Join(" → ", seen);
            Check("technician: statuses Dispatched → Traveling to incident → Arrived → Repairing → Repair completed, walking (no jump > 1 m per 0.05 s step), robot held until done",
                seq == "Dispatched → Traveling to incident → Arrived → Repairing → Repair completed" && maxJump < 1f && !robotMoved && ib.Log.Any(l => l.Text.StartsWith("Recovery technician dispatched")), seq + " | max step " + maxJump.ToString("0.00") + " m, robot moved " + robotMoved);
            Check("assistance (motor fault): company diagnoses, a technician walks there from a nearby sidewalk, the robot stays out of service until the repair ends", rb.Ok && notYet && crewSent && spawnOk && !ib.Open && ib.Outcome == "A" && inB == 0, rb.Why + " | crew sent " + crewSent + " from " + spawnD.ToString("0") + " m, outcome " + ib?.Outcome + " after " + tt.ToString("0") + " s");
            // after the repair: fault cleared, the robot drives on; the technician walks away to an exit and is removed only there
            var rp0 = bad.Pos; var dep = ib.Departing; bool depWalk = dep != null && dep.Leaving && !dep.Gone && dep.HasRoute; var dp0 = dep != null ? dep.Pos : default; float dMax = 0; double tl = A.Time; bool goneOnRoute = false;
            while (dep != null && !dep.Gone && A.Time - tl < 400) { var lp = dep.Pos; A.Tick(); if (!dep.Gone) dMax = Math.Max(dMax, Vector2.Distance(lp, dep.Pos)); else goneOnRoute = !dep.HasRoute; }
            A.Run(Math.Max(0, 20 - (A.Time - tl)));
            Check("after the repair: fault cleared, the robot moves again on a fresh route", bad.Fault == null && !bad.Gone && Vector2.Distance(bad.Pos, rp0) > 3, "fault " + bad.Fault + ", moved " + Vector2.Distance(bad.Pos, rp0).ToString("0.0") + " m, status " + bad.Status);
            Check("technician walks away (no jump) to an exit and is removed only on arrival", depWalk && dep.Gone && goneOnRoute && dMax < 1f && Vector2.Distance(dp0, dep.Pos) > 40 && !A.Peds.Contains(dep), "walking " + depWalk + ", walked " + (dep != null ? Vector2.Distance(dp0, dep.Pos).ToString("0") : "-") + " m in " + (A.Time - tl).ToString("0") + " s, max step " + dMax.ToString("0.00"));
            // a second request nearby reuses that kind of free technician instead of spawning another
            var c2 = Pick(A, r => r != bad && r.StillT <= 0 && !r.Gone); c2.Fault = "motor"; A.Operator.RequestAssistance(c2.Id); var ic = A.Incidents.OpenFor(c2);
            var free = A.Peds.Count(p => p.Technician);
            A.Run(IncidentManager.CompanyAck + IncidentManager.Diagnose + 1);
            Check("second assistance: a technician is on its way (reused if one was free within " + IncidentManager.ReuseMax + " m, else spawned nearby)", ic != null && ic.Crew != null && !A.InBuilding(ic.Crew.Pos), "free before " + free + ", log: " + ic?.Log.LastOrDefault(l => l.Text.StartsWith("Recovery"))?.Text);
            var h = Pick(A, r => r.StillT <= 0 && r.Life == RobotLife.Delivering) ?? Pick(A, r => r.StillT <= 0);
            var hr = A.Operator.Hold(h.Id); A.Run(5); bool held = h.StillT > 2 && h.Status.Contains("OPERATOR");
            var rr = A.Operator.Resume(h.Id); A.Run(6); bool moving = h.StillT < 1;
            Check("hold / resume: the robot confirms, pulls aside and waits; moves again on resume", hr.Ok && held && rr.Ok && moving, hr.Why + " / " + h.Status + " / " + rr.Why);
            var rv = A.Operator.ReviewRoute(h.Id); var st = A.Operator.RequestStatus(h.Id);
            Check("route review and status request reach a connected robot", rv.Ok && st.Ok, rv.Why + " / " + st.Why);
            var d = Pick(A, r => r != h && r.StillT <= 0); d.Connected = false; A.Run(5);
            var ds = A.Operator.RequestStatus(d.Id); var dh = A.Operator.Hold(d.Id); var da = A.Operator.RequestAssistance(d.Id);
            Check("disconnected robot: no status reply, no instructions; assistance goes to the company with its last known position", !ds.Ok && !dh.Ok && da.Ok && da.Why.Contains("not reachable"), ds.Why + " / " + dh.Why + " / " + da.Why);
            var O = P4Sim(fullMap, 24, false); var ro = Pick(O, r => true);
            Check("Protocol OFF: no Grid channel for assistance or instructions", ro == null || (!O.Operator.RequestAssistance(ro.Id).Ok && !O.Operator.Hold(ro.Id).Ok));
        }
    }

    // [UNITY CHANGE 2026-12-05] bicycles as vehicles on the street network
    static void Bicycles(CityMap fullMap)
    {
        Console.WriteLine("32 bicycles: vehicles on the carriageway / bike lanes, smaller and a little faster than cars");
        var B = Simulation.Create(fullMap, fullMap, new SimConfig { Seed = 7 }, new FirstSliceSpec { Robots = 3, People = 60 }); var tr = B.Traffic;
        var bl = B.Map.Buildings.Select(b => (b, lo: new Vector2(b.Footprint.Min(q => q.X), b.Footprint.Min(q => q.Y)), hi: new Vector2(b.Footprint.Max(q => q.X), b.Footprint.Max(q => q.Y)))).ToList();
        int maxBikes = 0, prohibited = 0, offRoad = 0, inBld = 0, hit = 0, overlap = 0, redRun = 0, laneOn = 0, laneSamples = 0, fasterThanCar = 0, wrongDir = 0; float vTop = 0; double maxHeld = 0; var ids = new HashSet<int>(); string diag = "", ovd = "", heldWhy = ""; string err = "";
        var prev = new Dictionary<int, (string seg, float s, float stop, bool red)>();
        var sw = System.Diagnostics.Stopwatch.StartNew();
        try { B.Run(600, x => {
            maxBikes = Math.Max(maxBikes, tr.BikeCount);
            var btr = Environment.GetEnvironmentVariable("STP_BIKETRACE"); if (btr != null) { var tids = btr.Split(',').Select(int.Parse).ToList(); double t1 = double.Parse(Environment.GetEnvironmentVariable("STP_BIKETRACE_T") ?? "1e9"); if (x.Time < t1 && x.Time > t1 - 8) foreach (var c in tr.Cars.Where(c => tids.Contains(c.Id))) Console.WriteLine(string.Format("BT t{0:0.00} {1} {2} {3}{4} s{5:0.0}/{6:0.0} v{7:0.0} lat{8:0.0} sh{17:0.00} pos ({9:0.0},{10:0.0}) dir ({11:0.00},{12:0.00}) end {13} next {14}{15} wait {16}", x.Time, c.Bike ? "bike" : "car", c.Id, c.Seg.Id, c.Fwd ? "+" : "-", c.S, Polyline.Length(c.Seg.Points), c.V, c.Lat, c.Pos.X, c.Pos.Y, c.Dir.X, c.Dir.Y, c.EndNode, c.Next?.Id, c.NextFwd ? "+" : "-", c.Wait == null ? null : c.Wait.Substring(0, Math.Min(30, c.Wait.Length)), c.Shift)); }
            var bikes = tr.Cars.Where(c => c.Bike).ToList();
            if (x.Ticks % 5 == 0) foreach (var c in bikes) foreach (var o in tr.Cars) if (o != c && (o.Bike ? o.Id > c.Id : true) && CarsOverlap(c, o, 0.1f)) { overlap++; if (ovd.Length < 900) ovd += string.Format(" | t{0:0} bike {1} {2}{3} s{4:0.0} lat{5:0.0} v{6:0.0} wait {7} vs {8} {9} {10}{11} s{12:0.0} v{13:0.0} wait {14}", x.Time, c.Id, c.Seg.Id, c.Fwd ? "+" : "-", c.S, c.Lat, c.V, c.Wait, o.Bike ? "bike" : "car", o.Id, o.Seg.Id, o.Fwd ? "+" : "-", o.S, o.V, o.Wait); }
            foreach (var c in bikes)
            {
                ids.Add(c.Id);
                if (BikeNetwork.Prohibited(c.Seg) || c.Seg.Shared || !c.Seg.IsRoad) prohibited++;
                { List<(MapSegment seg, long to)> es; if (!B.BikeGraph.Out.TryGetValue(c.Fwd ? c.Seg.A : c.Seg.B, out es) || !es.Any(e => e.seg == c.Seg && e.to == (c.Fwd ? c.Seg.B : c.Seg.A))) wrongDir++; }
                if (new[] { c.Seg }.Concat(x.Map.Nodes[c.Seg.A].Segments).Concat(x.Map.Nodes[c.Seg.B].Segments).Where(sg => sg.IsRoad).All(sg => sg.CarLateral(c.Pos) > sg.CarriagewayW / 2 + 0.05f)) {   // in the carriageway of its street or, at a junction, of a street meeting there
                    offRoad++; if (diag.Length < 400) diag += " | off bike " + c.Id + " " + c.Seg.Id + " lat " + c.Seg.CarLateral(c.Pos).ToString("0.0") + "/" + (c.Seg.CarriagewayW / 2).ToString("0.0"); }
                if (x.Ticks % 20 == 0 && bl.Any(t => c.Pos.X >= t.lo.X && c.Pos.Y >= t.lo.Y && c.Pos.X <= t.hi.X && c.Pos.Y <= t.hi.Y && Polyline.PointInPolygon(c.Pos, t.b.Footprint))) inBld++;
                foreach (var a in x.Peds.Cast<Agent>().Concat(x.Robots)) if (TrafficController.BodyDist(c, a.Pos) < a.Radius - 0.05f) { hit++; if (diag.Length < 400) diag += " | bike " + c.Id + " touches " + a.Label; }
                float L = Polyline.Length(c.Seg.Points), dummy;
                if (TrafficController.BikeLaneDir(c.Seg, c.Fwd, out dummy) && c.S > 15 && c.S < L - 15) { laneSamples++; if (TrafficController.InBikeLane(c)) laneOn++; }
                vTop = Math.Max(vTop, c.V); if (c.V > TrafficController.MaxSpeed(c.Seg) + 0.2f) fasterThanCar++;
                float stop = tr.StopAt(c), front = c.S + c.Len / 2; var light = x.Signals.CarLight(c.EndNode, c.Seg.Id, x.Time);
                (string seg, float s, float stop, bool red) pv;
                if (prev.TryGetValue(c.Id, out pv) && pv.seg == c.Seg.Id && pv.red && !tr.InBox(c) && pv.s + c.Len / 2 < pv.stop - 0.05f && pv.stop - (pv.s + c.Len / 2) >= c.V * c.V / (2 * 8f) + 0.2f && front >= pv.stop + 0.05f) { redRun++; if (diag.Length < 400) diag += " | RED bike " + c.Id + " " + c.Seg.Id; }
                prev[c.Id] = (c.Seg.Id, c.S, stop, light == SignalLight.Red);
                if (c.HeldT > maxHeld) { maxHeld = c.HeldT; heldWhy = string.Format("t{8:0} bike {0} {1} ({2}) s{3:0.0}/{4:0.0} lat {9:0.0} wait {5} next {6} replans {7}; nearest: ", c.Id, c.Seg.Id, c.Seg.NameEn, c.S, L, c.Wait, c.Next?.Id, c.Replans, x.Time, c.Lat) + string.Join(", ", x.Peds.Cast<Agent>().Concat(x.Robots).OrderBy(q => Vector2.Distance(q.Pos, c.Pos)).Take(3).Select(q => q.Label + " " + q.Status + " still " + q.StillT.ToString("0") + " d " + Vector2.Distance(q.Pos, c.Pos).ToString("0.0") + " f " + Vector2.Dot(q.Pos - c.Pos, c.Dir).ToString("0.0") + " lat " + Vector2.Dot(q.Pos - c.Pos, Polyline.Left(c.Dir)).ToString("0.0") + (q.HasRoute ? " " + q.Edge.Kind + " " + q.Edge.Seg + " w " + q.Edge.Width.ToString("0.0") : ""))) + "; cars: " + string.Join(", ", tr.Cars.Where(o => o != c).OrderBy(o => Vector2.Distance(o.Pos, c.Pos)).Take(2).Select(o => (o.Bike ? "bike " : "car ") + o.Id + " " + o.Seg.Id + (o.Fwd ? "+" : "-") + " d " + Vector2.Distance(o.Pos, c.Pos).ToString("0.0") + " f " + Vector2.Dot(o.Pos - c.Pos, c.Dir).ToString("0.0") + " lat " + Vector2.Dot(o.Pos - c.Pos, Polyline.Left(c.Dir)).ToString("0.0") + " v " + o.V.ToString("0.0") + " wait " + o.Wait)); }
            }
        }); } catch (Exception ex) { err = ex.ToString(); }
        double ms = sw.Elapsed.TotalMilliseconds / (600 / B.Cfg.Step);
        var one = tr.Cars.FirstOrDefault(c => c.Bike);
        Console.WriteLine("     bike graph: " + B.BikeGraph.EdgeCount + " directed edges; entered " + tr.BikesEntered + ", left " + tr.BikesLeft + ", lost " + tr.BikesLost + ", re-planned " + tr.BikeReplans + "; top speed " + vTop.ToString("0.0") + " m/s; " + ms.ToString("0.00") + " ms/step");
        Check("bicycles: 10 simulated minutes with bikes and cars, no exceptions", err == "", err);
        Check("bicycles: present, smaller than cars (length and width)", maxBikes >= 8 && one != null && one.Len < TrafficController.Length && one.Wid < TrafficController.Width, "max " + maxBikes + " bikes; " + (one != null ? one.Len + " × " + one.Wid + " m vs car " + TrafficController.Length + " × " + TrafficController.Width : ""));
        Check("bicycles: slightly faster than cars on the open street (speed factor " + B.Cfg.BikeSpeedFactor + ")", fasterThanCar > 50 && vTop <= B.Cfg.BikeMaxSpeed + 0.01f, fasterThanCar + " samples above the car limit of their street; top " + vTop.ToString("0.0") + " m/s");
        Check("bicycles: only on streets open to bikes, the allowed direction, never on bicycle=no streets, shared ways or footpaths", prohibited == 0 && wrongDir == 0, "prohibited " + prohibited + ", not allowed this way " + wrongDir);
        Check("bicycles: inside the carriageway (never on sidewalks) and never in buildings", offRoad == 0 && inBld == 0, "off carriageway " + offRoad + ", in buildings " + inBld + diag);
        Check("bicycles: ride in the bike lane where the street has one in their direction (≥ 85 % of mid-block samples)", laneSamples > 200 && laneOn >= 0.85 * laneSamples, laneOn + "/" + laneSamples);
        Check("bicycles: obey red lights, never touch people / robots, never overlap cars or other bikes", redRun == 0 && hit == 0 && overlap == 0, "red " + redRun + ", touches " + hit + ", overlaps " + overlap + ovd);
        Check("bicycles: complete their routes (leave at the map edge), none stranded, none held > 60 s", tr.BikesLeft >= 10 && tr.BikesLost == 0 && maxHeld < 60 && tr.BikesRouted > 0, "left " + tr.BikesLeft + ", lost " + tr.BikesLost + ", longest hold " + maxHeld.ToString("0") + " s " + heldWhy);
        Check("bicycles: performance with cars, bikes and people", ms < 6, ms.ToString("0.00") + " ms per step");
        // Sandbox: additive, unique ids, accurate count, limit message
        int n0 = tr.BikeCount, cars0 = tr.CarCount; var before = new HashSet<int>(tr.Cars.Select(c => c.Id));
        var add = tr.AddBikes(5); B.Tick();
        var newIds = tr.Cars.Where(c => c.Bike && !before.Contains(c.Id)).Select(c => c.Id).ToList();
        Check("Sandbox: add 5 bicycles — additive, new unique ids, each on a planned route, count accurate", add.added == 5 && tr.BikeCount >= n0 + 5 - 1 && newIds.Count >= 5 && tr.Cars.Select(c => c.Id).Distinct().Count() == tr.Cars.Count && tr.Cars.Where(c => newIds.Contains(c.Id)).All(c => c.Route != null && c.Route.Count > 0) && B.Cfg.Bikes >= n0 + 5, n0 + " → " + tr.BikeCount + " bikes (" + add.why + "), cars " + cars0 + " → " + tr.CarCount);
        var lim = tr.AddBikes(1000);
        Check("Sandbox: bicycle limit gives a clear message, keeps the existing bikes", tr.BikeCount <= B.Cfg.BikeLimit && lim.why != null && tr.BikeCount >= n0 + 5 - 1, lim.added + " added, " + tr.BikeCount + " bikes; " + lim.why);
        var fs = Simulation.Create(fullMap, fullMap, new SimConfig { Seed = 7 }, new FirstSliceSpec { Robots = 3, People = 20, Cars = 0 });
        Check("bicycles: none in scenes without traffic (Cars = 0: Protocol scenes / demonstrations)", fs.Traffic.Cars.Count == 0 && fs.Cfg.Bikes == 0);
    }

    // [UNITY CHANGE 2026-12-05] 40 active orders, 40 robots
    static void Capacity(CityMap fullMap)
    {
        Console.WriteLine("33 capacity: 40 active orders, 40 robots");
        var cfg = new SimConfig { Seed = 33, ContinuousOrders = true, RobotLimit = 40, RobotsOnStreet = 40 };
        var C = Simulation.Create(fullMap, fullMap, cfg, new FirstSliceSpec { Robots = 0, People = 40, Cars = 0 });
        var D = C.Delivery; string err = "";
        var r1 = D.DispatchMany(25); C.Run(2); var r2 = D.DispatchMany(25); C.Run(2);
        int act = D.Active, robots = C.Robots.Count;
        var busy = C.Robots.Where(r => r.Order != null).ToList();
        bool oneEach = busy.Select(r => r.Order).Distinct().Count() == busy.Count && D.Orders.Where(o => o.State != OrderState.Delivered && o.State != OrderState.Cancelled).All(o => C.Robots.Count(r => r.Order == o) <= 1);
        bool uniq = C.Robots.Select(r => r.Id).Distinct().Count() == C.Robots.Count && D.Orders.Select(o => o.Id).Distinct().Count() == D.Orders.Count;
        bool routes = busy.All(r => r.HasRoute || r.StillT >= 0);
        Console.WriteLine("     dispatched " + r1.made + " + " + r2.made + " (" + r2.why + "); active " + act + ", robots " + robots + ", busy " + busy.Count);
        Check("40 active orders at once, each with its own robot (one order per robot), unique ids", act == 40 && robots == 40 && busy.Count == 40 && oneEach && uniq, act + " active, " + robots + " robots, " + busy.Count + " busy");
        Check("every busy robot has a route", routes);
        int ordersBefore = D.Orders.Count; var r3 = D.DispatchNow();
        Check("the 41st order is refused with a clear message; nothing replaced or deleted", r3 == null && D.LastWhy != null && D.LastWhy.Contains("40") && D.Orders.Count == ordersBefore && D.Active == 40, D.LastWhy);
        var r4 = D.AddRobots("Meituan", 3, true);
        Check("the 41st robot is refused with a clear message; fleet kept", r4.added.Count == 0 && r4.why != null && r4.why.Contains("40") && C.Robots.Count == 40, r4.why);
        try { C.Run(900); } catch (Exception ex) { err = ex.ToString(); }
        Check("40 orders run without exceptions; deliveries complete and robots become available again", err == "" && D.Delivered >= 20 && C.Robots.Count == 40 && C.Robots.Count(r => r.Order == null) > 0, err + D.Delivered + " delivered in 15 min, " + C.Robots.Count(r => r.Order == null) + " robots free, active " + D.Active);
        C.Cfg.RobotsOnStreet = 0; C.Run(150);   // automatic dispatch paused: robots finish, return and park as available
        int parked = C.Robots.Count(r => PedestrianController.IsParked(r) && r.Order == null);
        var r5 = D.DispatchMany(5);
        Check("new orders accepted again once robots are free (no reset at the limit); parked robots are reused, fleet stays 40", r5.made == 5 && D.Orders.Count > ordersBefore && C.Robots.Count == 40, parked + " parked and available; " + r5.made + " new (" + r5.why + ")");
    }

    static string Diag(Simulation s, Agent a, string what)
    {
        string e = "";
        if (a.HasRoute) { var we = a.Net.Edges[a.Route[a.Leg].Edge]; e = we.Kind + " " + we.Seg + " w=" + we.Width.ToString("0.0") + " node " + we.Node + (we.Kind == EdgeKind.Corner ? " pts " + string.Join(";", we.Pts.Select(q => q.X.ToString("0.0") + "," + q.Y.ToString("0.0"))) + " hits " + WalkNetwork.HitsBuilding(s.Map, we.Pts[0], we.Pts[we.Pts.Count - 1]) + " lat " + a.Lat.ToString("0.00") : ""); }
        return string.Format("{0} {1} t={2:0} at ({3:0.0},{4:0.0}) {5} status={6}", what, a.Label, s.Time, a.Pos.X, a.Pos.Y, e, a.Status);
    }
    public static HashSet<int> Seen;
    static int Reachable(WalkNetwork net)
    {
        if (net.Places.Count == 0) return 0;
        var seen = new HashSet<int> { 0 }; var st = new Stack<int>(); st.Push(0);
        var und = new Dictionary<int, List<int>>();
        foreach (var e in net.Edges) { if (!und.ContainsKey(e.From)) und[e.From] = new List<int>(); if (!und.ContainsKey(e.To)) und[e.To] = new List<int>(); und[e.From].Add(e.To); und[e.To].Add(e.From); }
        while (st.Count > 0) { var p = st.Pop(); if (und.ContainsKey(p)) foreach (var q in und[p]) if (seen.Add(q)) st.Push(q); }
        Seen = seen; return seen.Count;
    }
}
