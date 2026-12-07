// SimulationManager core: one shared simulation state for every view / mode, advanced with a fixed step and a seeded RNG
// (deterministic, like the V6 headless tests). No engine dependency — Unity only renders it (STP.Unity.SimulationRunner).
using System;
using System.Collections.Generic;
using System.Numerics;
using STP.Core.Grid;
using STP.Core.Map;
using STP.Core.Nav;

namespace STP.Core.Sim
{
    public sealed class FirstSliceSpec
    {
        public SliceSpec Slice = new SliceSpec();
        public long OrderRestaurantOsm = 4428938792;   // "Sproutworks" (OSM node 4428938792, amenity=restaurant, Taixing Rd)
        public int Robots = 1;
        public int People = 12;
        public int? Cars;          // null = SimConfig.Cars on the full map, none on the first-slice fixture
        public int? Bikes;         // [UNITY CHANGE 2026-12-05] null = SimConfig.Bikes on the full map (none if Cars = 0), none on the fixture
    }

    /// <summary>Run statistics (V6 REAL.stats + LW.stats + the Protocol Tests measurements that are not Grid events).</summary>
    public sealed class SimStats
    {
        public double HeadOnT, RampWaitT, CrowdT, JamT; public int StuckMax;
        public int Untangled, Reroutes, OwnReplans, Held, Resumed, Dispatched, Delivered, Contacts, Violations;
        public readonly HashSet<long> ContactPairs = new HashSet<long>();
    }

    public sealed class Simulation
    {
        public SimConfig Cfg;
        public CityMap Full, Map;                     // full imported map; the active slice
        public StreetGraph CarGraph, FootGraph, RobotGraph, BikeGraph;
        public WalkNetwork PedNet, RobotNet;
        public SignalSystem Signals;
        public RestaurantManager Restaurants;
        public DeliveryManager Delivery;
        public PeopleManager People;
        public TrafficController Traffic;
        /// <summary>[UNITY CHANGE] People by 4 m cell, rebuilt each tick (SpatialGrid): nearby-person queries for people and cars.</summary>
        public readonly SpatialGrid<Pedestrian> PedGrid = new SpatialGrid<Pedestrian>(4f, p => p.Pos);
        public int PedGridBuilds;   // [UNITY CHANGE] bumped on every PedGrid rebuild (PeopleManager keeps its own list of people placed since)
        public CityGridCoordinator Grid = new CityGridCoordinator();   // replaced in Create by one on this map's street graph
        public SimStats Stats = new SimStats();
        public SandboxEvents Sandbox;
        public IncidentManager Incidents;        // Phase 4: incidents, recovery crews, outcomes
        public OperatorActions Operator;         // Phase 5: City operator commands
        public readonly List<Robot> Robots = new List<Robot>();
        public readonly List<Pedestrian> Peds = new List<Pedestrian>();
        public readonly List<Obstacle> Obstacles = new List<Obstacle>();
        public readonly List<string> Events = new List<string>();
        public Random Rng;
        public double Time;
        public long Ticks;

        public static Simulation CreateFirstSlice(MapSources src, SimConfig cfg = null, FirstSliceSpec spec = null)
        {
            cfg = cfg ?? new SimConfig(); spec = spec ?? new FirstSliceSpec();
            var full = MapLoader.Load(src, cfg.Dims);
            return Create(full, MapSlice.Cut(full, spec.Slice), cfg, spec);
        }

        /// <summary>The complete imported map (every segment, building and business in map-metadata bounds), used by every
        /// simulation mode. The first slice (CreateFirstSlice) remains only as a small test fixture.</summary>
        public static Simulation CreateFullMap(MapSources src, SimConfig cfg = null, FirstSliceSpec spec = null)
        {
            cfg = cfg ?? new SimConfig(); spec = spec ?? new FirstSliceSpec { Robots = 3, People = 60 };
            var full = MapLoader.Load(src, cfg.Dims);
            return Create(full, full, cfg, spec);
        }

        public bool IsFullMap => ReferenceEquals(Map, Full);

        public static Simulation Create(CityMap full, CityMap map, SimConfig cfg, FirstSliceSpec spec)
        {
            var sim = new Simulation { Cfg = cfg, Full = full, Map = map, Rng = new Random(cfg.Seed) };
            sim.CarGraph = StreetGraphs.Build(Mode.Car, map, cfg.Dims);
            sim.FootGraph = StreetGraphs.Build(Mode.Pedestrian, map, cfg.Dims);
            sim.RobotGraph = StreetGraphs.Build(Mode.Robot, map, cfg.Dims);
            sim.PedNet = WalkNetwork.Build(Mode.Pedestrian, map, cfg, s => map.FootEdges.Contains(s.Id));
            sim.RobotNet = WalkNetwork.Build(Mode.Robot, map, cfg, s => StreetGraphs.RobotAllowed(map, s, cfg.Dims));
            map.Bikes = BikeNetwork.Build(map, s => sim.PedNet.Setback[s.Id], cfg.MinPersonWalkway, new[] { sim.PedNet, sim.RobotNet }, cfg.Dims.MinCarSpace);
            sim.BikeGraph = StreetGraphs.Build(Mode.Bike, map, cfg.Dims);   // [UNITY CHANGE 2026-12-05] after the lanes (contraflow lanes open a direction)   // bike lanes: part of the map, outside both walk networks
            if (!map.PlaceholdersBuilt && map.LandUse.Count > 0)
            {   // [ASSUMPTION] rectangular blocks in mapped land-use areas OSM has no building outlines for (once per map)
                map.Placeholders = PlaceholderBuildings.Generate(map, cfg.Dims);
                map.PlaceholdersPruned = PlaceholderBuildings.Prune(map.Placeholders, new[] { sim.PedNet, sim.RobotNet });
                map.PlaceholdersBuilt = true;
            }
            sim.Signals = new SignalSystem(map, cfg);
            if (map.StreetLights == null)
            {   // [UNITY CHANGE] street furniture by rule, once per map: signal poles first (they keep their places), then the lights
                map.SignalPoles = StreetLights.BuildSignalPoles(map, sim.PedNet, sim.RobotNet, sim.Signals.Group);
                map.StreetLights = StreetLights.Build(map, sim.PedNet, sim.RobotNet, map.SignalPoles.ConvertAll(q => q.P));
            }
            if (map.Trees == null) map.Trees = Greenery.Build(map, sim.PedNet, sim.RobotNet);   // [UNITY CHANGE] trees where nobody walks or drives
            if (map.Grass == null) { List<GrassPatch> g; List<FlowerBed> f; Greenery.Ground(map, sim.PedNet, sim.RobotNet, map.Trees, out g, out f); map.Grass = g; map.Flowers = f; }   // [UNITY CHANGE] grass and flowers, same rules
            sim.Grid = new CityGridCoordinator(GridGraph.FromRobotNet(map, sim.RobotNet));
            sim.Grid.OnViolation = (id, what) => sim.Stats.Violations++;
            sim.Restaurants = new RestaurantManager(sim);
            sim.Delivery = new DeliveryManager(sim, spec.OrderRestaurantOsm);
            sim.People = new PeopleManager(sim);
            sim.Sandbox = new SandboxEvents(sim) { Random = cfg.RandomEvents };
            sim.Incidents = new IncidentManager(sim);
            sim.Operator = new OperatorActions(sim);
            var home0 = sim.Delivery.OrderRestaurant;
            var homes = new List<Restaurant>(); if (home0 != null) homes.Add(home0);   // extra robots park at other restaurants reachable from the order restaurant (never on top of each other)
            foreach (var x in sim.Restaurants.All) if (homes.Count < spec.Robots && x != home0 && home0 != null && sim.RobotNet.Plan(x.Pickup, home0.Pickup) != null && homes.TrueForAll(h => Vector2.Distance(sim.RobotNet.PointAt(h.Pickup), sim.RobotNet.PointAt(x.Pickup)) > 5)) homes.Add(x);
            for (int i = 0; i < spec.Robots && home0 != null; i++)
            {
                var home = homes[i % homes.Count];
                var r = new Robot { Id = 1000 + i, Label = (i % 2 == 0 ? "M-" : "E-") + (i + 1).ToString("00"), Company = i % 2 == 0 ? "M" : "E", Net = sim.RobotNet,
                    Radius = (float)cfg.RobotRadius, Speed = (float)cfg.RobotSpeed, BaseSpeed = (float)cfg.RobotSpeed, DockedAt = home, Life = RobotLife.Available };
                r.Pos = sim.RobotNet.PointAt(home.Pickup);
                sim.Robots.Add(r);
            }
            for (int i = 0; i < spec.People; i++) sim.People.Spawn();
            sim.Traffic = new TrafficController(sim);
            int cars = spec.Cars ?? (ReferenceEquals(map, full) ? cfg.Cars : 0);
            if (cars <= 0) cfg.Cars = 0; else { cfg.Cars = cars; sim.Traffic.Populate(Math.Min(cars, cfg.InitialCars)); }
            // [UNITY CHANGE 2026-12-05] bicycles: the full map by default (SimConfig.Bikes); none where a scene / test runs without cars
            int bikes = spec.Bikes ?? (ReferenceEquals(map, full) && spec.Cars != 0 ? cfg.Bikes : 0);
            cfg.Bikes = Math.Max(0, bikes); if (cfg.Bikes > 0) sim.Traffic.PopulateBikes(cfg.Bikes / 2);
            return sim;
        }

        public void Tick()
        {
            double dt = Cfg.Step; Time += dt; Ticks++;
            Delivery.Tick();
            Sandbox.Tick();
            if (Grid.On)
            {   // what every connected robot on the street shares with the Grid this tick (robot data only)
                var snaps = new List<GridSnap>();
                foreach (var r in Robots) if (r.HasRoute && r.Wait <= 0 && !r.Gone) { var s = RobotRoutes.Snap(this, r); if (s != null) snaps.Add(s); }
                Grid.Tick(dt, snaps);
            }
            PedGrid.Build(Peds); PedGridBuilds++; Traffic?.BuildGrid();   // [UNITY CHANGE] neighbour lookups for this tick
            foreach (var r in Robots) RobotController.Step(this, r, dt);
            foreach (var p in Peds) PedestrianController.Step(this, p, dt);
            Incidents.Tick(dt);
            Peds.RemoveAll(p => p.Gone);   // recovery technicians who walked away, people who left the map
            People.Replenish();            // [UNITY CHANGE] someone walks in at the map edge for each person who walked off it
            PedGrid.Build(Peds); PedGridBuilds++;   // people moved: fresh cells for the cars
            Traffic.Tick(dt);
            Measure(dt);
            for (int i = Robots.Count - 1; i >= 0; i--) if (Robots[i].Gone) { Grid.Forget(Robots[i].Id); Grid.Robots.Remove(Robots[i].Id); Robots.RemoveAt(i); }   // left the street: not "lost"
        }

        void Measure(double dt)
        {
            int stuck = 0;
            foreach (var r in Robots)
            {
                if (!r.HasRoute || r.Wait > 0) continue;
                if (r.StillT > 15 || r.HeadOnT > 3) stuck++;
                int near = 0;
                foreach (var p in Peds)
                {
                    float d = Vector2.Distance(p.Pos, r.Pos); if (d < 2.5f) near++;
                    if (Time - p.Born >= 1 && d < r.Radius + p.Radius && Stats.ContactPairs.Add(((long)r.Id << 32) | (uint)p.Id)) Stats.Contacts++;
                }
                if (near >= 4 && r.StillT <= 0) Stats.CrowdT += dt;   // [V6] robot time moving inside a dense crowd
            }
            Stats.StuckMax = Math.Max(Stats.StuckMax, stuck); if (stuck > 0) Stats.JamT += dt;
        }

        /// <summary>Protocol ON/OFF (V6 setProtocol): OFF = robots plan alone and share nothing; instructions are dropped.</summary>
        public void SetProtocol(bool on)
        {
            Grid.On = on;
            if (!on) foreach (var r in Robots) { r.Hold = null; r.AtHold = false; }
            Event("SYSTEM", "Protocol " + (on ? "ON" : "OFF"));
        }

        public void Run(double seconds, Action<Simulation> each = null) { long n = (long)Math.Round(seconds / Cfg.Step); for (long i = 0; i < n; i++) { Tick(); if (each != null) each(this); } }

        public void Event(string tag, string text) { Events.Add(string.Format("{0,7:0.0}s {1} {2}", Time, tag, text)); if (Events.Count > 500) Events.RemoveAt(0); }

        /// <summary>Inside a building footprint (mapped buildings and the placeholder blocks).</summary>
        public bool InBuilding(Vector2 p)
        {
            foreach (var b in Map.Buildings) if (b.Contains(p)) return true;
            if (Map.Placeholders != null) foreach (var b in Map.Placeholders) if (b.Contains(p)) return true;
            return false;
        }

        /// <summary>Sandbox / tests: a delivery van (≈6 × 2.4 m) parked across a sidewalk spot.</summary>
        public Obstacle AddObstacle(WalkNetwork.Spot at, string label = "a delivery van")
        {
            var o = new Obstacle { Id = Obstacles.Count + 1, P = RobotNet.PointAt(at), Radius = 1.6f, Edge = at.Edge, Label = label };
            Obstacles.Add(o); return o;
        }
    }
}
