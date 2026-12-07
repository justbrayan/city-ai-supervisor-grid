// First-milestone acceptance tests (Unity Test Runner → EditMode, or batch: -runTests -testPlatform EditMode).
// They run the engine-neutral core headlessly on the real map files in StreamingAssets/Map.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using NUnit.Framework;
using STP.Core;
using STP.Core.Map;
using STP.Core.Nav;
using STP.Core.Sim;

namespace STP.Tests
{
    public class FirstSliceTests
    {
        static MapSources src;
        static MapSources Src()
        {
            if (src != null) return src;
            string dir = Path.Combine(UnityEngine.Application.streamingAssetsPath, "Map");
            return src = new MapSources
            {
                StreetNetwork = File.ReadAllText(Path.Combine(dir, "street-network.json")), PedestrianNetwork = File.ReadAllText(Path.Combine(dir, "pedestrian-network.json")),
                Buildings = File.ReadAllText(Path.Combine(dir, "buildings.json")), Businesses = File.ReadAllText(Path.Combine(dir, "businesses.json")),
                Metadata = File.ReadAllText(Path.Combine(dir, "map-metadata.json")),
                LandUse = File.Exists(Path.Combine(dir, "landuse.json")) ? File.ReadAllText(Path.Combine(dir, "landuse.json")) : null
            };
        }
        static Simulation NewSim(int seed = 7, int people = 12) => Simulation.CreateFirstSlice(Src(), new SimConfig { Seed = seed }, new FirstSliceSpec { People = people });

        // 2. the real map imports with correct proportions
        [Test] public void MapImport_CountsIdsAndProjection()
        {
            var cfg = new SimConfig(); var m = MapLoader.Load(Src(), cfg.Dims, false);   // the source as exported (before the square crop)
            Assert.AreEqual(199, m.Nodes.Count, "nodes (map-metadata.json)");
            Assert.AreEqual(221, m.Segments.Count, "street segments");
            Assert.AreEqual(439, m.Buildings.Count, "buildings");
            Assert.AreEqual(217, m.Businesses.Count, "businesses");
            Assert.AreEqual(5, m.TurnRestrictions.Count, "turn restrictions");
            Assert.AreEqual("© OpenStreetMap contributors", m.Meta.Attribution);
            foreach (var n in m.Nodes.Values)   // lat/lon re-projected with the documented formula lands on the stored metres
                // [UNITY CHANGE 2026-12-03] through-nodes straightened onto their street line (Straighten) may sit up to 1.5 m off
                Assert.Less(Vector2.Distance(Projection.ToLocal(m.Meta, n.Lat, n.Lon), n.P), m.Straightened != null && m.Straightened.Moved.Contains(n.Id) ? 0.5f + Straighten.Tolerance : 0.5f, "node " + n.Id);
            foreach (var s in m.Segments.Values)   // geometry length matches the converter's length (proportions preserved)
                Assert.AreEqual(s.Length, Polyline.Length(s.Points), Math.Max(0.5, s.Length * 0.01), s.Id);
            Assert.IsTrue(m.Segments.ContainsKey("w488788633_92") && m.Segments["w488788633_92"].OsmWay == 488788633, "OSM ids kept");
            // [UNITY CHANGE] the square playable map: the shorter side of the source box, same centre, true scale
            var sq = MapLoader.Load(Src(), cfg.Dims); var q = sq.Square;
            Assert.AreEqual(q.Max.X - q.Min.X, q.Max.Y - q.Min.Y, 1e-3, "square");
            Assert.AreEqual(Math.Min(sq.Meta.WidthM, sq.Meta.HeightM), q.Size, 0.01, "side = shorter source side");
            foreach (var s in sq.Segments.Values) foreach (var p in s.Points) Assert.IsTrue(p.X >= q.Min.X - 0.01f && p.X <= q.Max.X + 0.01f && p.Y >= q.Min.Y - 0.01f && p.Y <= q.Max.Y + 0.01f, s.Id + " inside the square");
        }

        // 3. street and intersection connections are correct; separate networks per mode
        [Test] public void Slice_ConnectedJunctionNetworks()
        {
            var sim = NewSim();
            var c = sim.Map.Nodes[109427633];
            Assert.IsTrue(c.Signal, "West Nanjing Rd × Taixing Rd is a mapped traffic signal");
            Assert.AreEqual(4, c.Segments.Count, "four arms at the junction");
            Assert.AreEqual(1, sim.FootGraph.Components(), "foot network connected");
            Assert.AreEqual(1, sim.RobotGraph.Components(), "robot network connected");
            Assert.IsTrue(sim.CarGraph.Path(64849283, 602243501) == null || sim.CarGraph.Path(64849283, 602243501).All(e => !(e.seg.Id == "w240666069_27" && e.from == 602243501)), "one-way N. Maoming Rd never driven backwards");
            Assert.IsNull(sim.CarGraph.Path(602243501, 64849283)?.FirstOrDefault(e => e.seg.Id == "w240666069_27").seg, "no car path against the one-way");
            Assert.IsTrue(sim.PedNet.Edges.Any(e => e.Kind == EdgeKind.Crossing && e.Signalised && e.Node == 109427633), "signalised zebra at the junction");
            Assert.IsTrue(sim.RobotNet.Edges.Any(e => e.Kind == EdgeKind.Crossing && e.Signalised), "robots can use the signalised zebra");
            // robots never on streets too narrow for them (V6 rule) and never on the carriageway
            foreach (var e in sim.RobotNet.Edges.Where(x => x.Kind == EdgeKind.Along)) Assert.GreaterOrEqual(e.Width, sim.Cfg.Dims.MinRobotWalkway - 1e-3, e.Seg);
        }

        // 8. walkways never run through mapped buildings
        [Test] public void Walkways_AvoidBuildings()
        {
            var sim = NewSim();
            foreach (var net in new[] { sim.PedNet, sim.RobotNet })
                foreach (var e in net.Edges.Where(x => x.Kind == EdgeKind.Along))
                    for (float s = 0; s <= e.Length; s += 1f)
                    {
                        Vector2 d; var p = Polyline.At(e.Pts, s, out d);
                        foreach (var b in sim.Map.Buildings) Assert.IsFalse(Polyline.PointInPolygon(p, b.Footprint), net.Mode + " walkway on " + e.Seg + " inside building " + b.Id);
                    }
        }

        // 4, 5, 6, 7, 9, 10, 11: robot spawns at a restaurant, delivers along real routes, returns; people walk and avoid it; signals obeyed
        [Test] public void Run_DeliveryLifecycle_PeopleSignalsAndSafety()
        {
            var sim = NewSim();
            var r = sim.Robots[0];
            Assert.AreEqual("Sproutworks", sim.Delivery.OrderRestaurant.Business.NameEn, "robot home: a mapped restaurant");
            Assert.Greater(sim.Delivery.Destinations.Count, 3, "real buildings reachable for delivery");
            Assert.AreEqual(12, sim.Peds.Count, "people spawned at valid places");
            int redStarts = 0, overlapsRobot = 0, inBuilding = 0, passing = 0, waits = 0; var lifes = new HashSet<RobotLife>(); bool crossedSignal = false;
            var wasCrossing = new Dictionary<Agent, bool>();
            sim.Run(900, s =>
            {
                lifes.Add(r.Life);
                foreach (var a in s.Peds.Cast<Agent>().Concat(s.Robots))
                {
                    bool now = a.HasRoute && a.Edge.Kind == EdgeKind.Crossing && a.Crossing; bool before; wasCrossing.TryGetValue(a, out before);
                    if (now && !before && a.Edge.Signalised) { if (s.Signals.WalkLeft(a.Edge.Node, a.Edge.Seg, s.Time) <= 0) redStarts++; if (a == r) crossedSignal = true; }
                    wasCrossing[a] = now;
                    foreach (var b in s.Map.Buildings) if (Polyline.PointInPolygon(a.Pos, b.Footprint)) inBuilding++;
                }
                foreach (var p in s.Peds)
                {
                    if (!PedestrianController.IsParked(r) && Vector2.Distance(p.Pos, r.Pos) < p.Radius + r.Radius - 0.05f) overlapsRobot++;
                    if (p.Status == "PASSING") passing++; if (p.Status.StartsWith("WAITING: NO ROOM") || p.Status == "WAITING: ROBOT") waits++;
                }
            });
            TestContext.WriteLine(string.Join("\n", sim.Events));
            Assert.GreaterOrEqual(sim.Delivery.Delivered, 2, "deliveries completed in 15 min");
            Assert.IsTrue(lifes.Contains(RobotLife.Assigned) && lifes.Contains(RobotLife.Delivering) && lifes.Contains(RobotLife.Returning) && lifes.Contains(RobotLife.Available), "full lifecycle");
            Assert.AreEqual(1, sim.Robots.Count, "the robot never disappears");
            Assert.IsTrue(sim.Events.Any(e => e.Contains("RETURN")) && sim.Events.Any(e => e.Contains("AVAILABLE")), "returned to a restaurant and became available");
            Assert.AreEqual(0, redStarts, "nobody steps onto a signalised zebra without walk time");
            Assert.AreEqual(0, overlapsRobot, "no person ever inside the robot");
            Assert.AreEqual(0, inBuilding, "nobody inside a building");
            Assert.Greater(passing + waits, 0, "people reacted to the robot (passed or waited)");
            Assert.IsTrue(sim.Peds.All(p => p.Trips > 0 || p.HasRoute), "people have independent destinations");
            TestContext.WriteLine("robot used the signalised zebra: " + crossedSignal + ", people passing samples " + passing + ", waiting samples " + waits);
        }

        // robot obstacle detection + Grid shared observation
        [Test] public void Robot_StopsAtObstacle_PlansAround_ReportsToGrid()
        {
            var sim = NewSim(people: 0); var r = sim.Robots[0];
            sim.Run(5);   // order 1 assigned, robot under way
            Assert.IsTrue(r.HasRoute, "robot has a route");
            int leg = Math.Min(r.Route.Count - 1, r.Leg + 2); var spot = new WalkNetwork.Spot { Edge = r.Route[leg].Edge, At = (r.Route[leg].From + r.Route[leg].To) / 2 };
            while (sim.RobotNet.Edges[spot.Edge].Kind != EdgeKind.Along && leg + 1 < r.Route.Count) { leg++; spot = new WalkNetwork.Spot { Edge = r.Route[leg].Edge, At = (r.Route[leg].From + r.Route[leg].To) / 2 }; }
            var van = sim.AddObstacle(spot);
            float minGap = float.MaxValue;
            sim.Run(600, s => minGap = Math.Min(minGap, Vector2.Distance(r.Pos, van.P) - van.Radius - r.Radius));
            Assert.Greater(minGap, 0, "never drove into the van");
            Assert.Greater(r.KnownBlocked.Count, 0, "own sensors marked the blocked walkway");
            Assert.IsTrue(sim.Grid.Log.Any(e => e.Tag == "OBSERVE"), "shared observation sent to the Grid");
            Assert.GreaterOrEqual(sim.Delivery.Delivered, 1, "still delivered by another route");
        }

        // 11. stability + determinism over repeated runs
        [Test] public void RepeatedRuns_AreStableAndDeterministic()
        {
            var a = NewSim(3); var b = NewSim(3);
            a.Run(300); b.Run(300);
            Assert.AreEqual(a.Robots[0].Pos, b.Robots[0].Pos, "same seed → same robot position");
            Assert.AreEqual(a.Delivery.Delivered, b.Delivery.Delivered);
            for (int seed = 10; seed < 13; seed++) { var s = NewSim(seed); Assert.DoesNotThrow(() => s.Run(600)); Assert.AreEqual(12, s.Peds.Count); }
        }

        // 12. map data and navigation logic are independent of the renderer
        [Test] public void FullMap_LoadsEverything_AndValidates()
        {
            var sim = Simulation.CreateFullMap(Src(), new SimConfig { Seed = 7 });
            var v = MapValidation.Run(sim);
            TestContext.WriteLine(v.ToString());
            Assert.IsTrue(sim.IsFullMap);
            var q = sim.Map.Square;   // everything inside the square map (MapSquare) is loaded
            Assert.AreEqual(221 - q.SegmentsDropped + q.SegmentsAdded, v.Segments); Assert.AreEqual(439 - q.BuildingsDropped, v.Buildings); Assert.AreEqual(217 - q.BusinessesDropped, v.Businesses); Assert.AreEqual(199 - q.NodesDropped + q.NodesAdded, v.Nodes);
            Assert.IsTrue(v.Ok, string.Join("; ", v.Problems));
            Assert.GreaterOrEqual(v.PedLargestShare, 0.9f);
            sim.Run(120);
            Assert.AreEqual(3, sim.Robots.Count);
        }

        [Test] public void BikeLanes_FromOsm_InsideCarriageway_ClearOfWalkways()
        {
            var sim = Simulation.CreateFullMap(Src(), new SimConfig { Seed = 7 });
            var v = MapValidation.Run(sim); var B = sim.Map.Bikes;
            Assert.Greater(v.BikeMapped, 0);
            Assert.IsTrue(B.Lanes.TrueForAll(l => l.Source == STP.Core.Map.Provenance.Mapped ? l.Seg.Tags.Keys.Any(k => k.StartsWith("cycleway")) : l.Evidence.StartsWith("continues")));
            Assert.IsFalse(B.Lanes.Exists(l => l.Seg.NameEn == "West Nanjing Road" || l.Seg.NameEn == "West Beijing Road"), "OSM: bicycle=no");
            Assert.AreEqual(0, v.BikeOutsideCarriageway); Assert.AreEqual(0, v.BikeWalkOverlaps); Assert.Greater(v.BikeJunctionLinks, 0);
        }

        [Test] public void Core_HasNoEngineReference()
        {
            var refs = typeof(Simulation).Assembly.GetReferencedAssemblies().Select(n => n.Name).ToList();
            Assert.IsFalse(refs.Any(n => n.StartsWith("UnityEngine") || n.StartsWith("UnityEditor")), string.Join(", ", refs));
        }
    }
}
