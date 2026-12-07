// Delivery lifecycle (V6 network.js + realArrive): order at a restaurant → an available robot is assigned → it goes to the
// pickup point → collects (dwell) → delivers to a real building → drops off (dwell) → returns by a valid route to an eligible
// restaurant (a different one with a free bay if possible, else its own) → parks there, stays visible, and is reused.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using STP.Core.Grid;
using STP.Core.Map;
using STP.Core.Nav;

namespace STP.Core.Sim
{
    public sealed class RestaurantManager
    {
        public readonly List<Restaurant> All = new List<Restaurant>();
        /// <summary>Eligible restaurants: food businesses the converter marks as robot depot candidates, whose robot access street is in the map and open to robots.</summary>
        public RestaurantManager(Simulation sim)
        {
            foreach (var z in sim.Map.Businesses)
            {
                if (z.Category != "food" || !z.DepotCandidate || string.IsNullOrEmpty(z.AccessSegment)) continue;
                MapSegment seg; if (!sim.Map.Segments.TryGetValue(z.AccessSegment, out seg) || !StreetGraphs.RobotAllowed(sim.Map, seg, sim.Cfg.Dims)) continue;
                var spot = sim.RobotNet.Nearest(z.AccessPoint, e => e.Seg == seg.Id);
                if (spot.Edge < 0) continue;
                All.Add(new Restaurant { Business = z, Pickup = spot });
            }
        }
        public Restaurant ByOsm(long osmId) => All.FirstOrDefault(r => r.Business.OsmId == osmId);
        public int Parked(Simulation sim, Restaurant r) => sim.Robots.Count(o => o.DockedAt == r && o.Life == RobotLife.Available);
    }

    public sealed class DeliveryManager
    {
        readonly Simulation sim;
        public readonly List<Order> Orders = new List<Order>();
        public readonly List<Building> Destinations = new List<Building>();
        readonly Dictionary<Building, WalkNetwork.Spot> drop = new Dictionary<Building, WalkNetwork.Spot>();
        public Restaurant OrderRestaurant;      // the first slice: one restaurant generates orders
        double nextOrder;
        int nextOrderId = 1;
        public int Delivered;
        /// <summary>[UNITY CHANGE 2026-12-05] Orders in progress (waiting for a robot, assigned, picked up).</summary>
        public int Active { get { int n = 0; foreach (var o in Orders) if (o.State != OrderState.Delivered && o.State != OrderState.Cancelled) n++; return n; } }
        /// <summary>The fleet cap actually applied: the setting, never above SimConfig.MaxRobots.</summary>
        public int FleetCap => Math.Min(sim.Cfg.RobotLimit, SimConfig.MaxRobots);
        /// <summary>Why the last DispatchNow / AddRobots added nothing or less than asked (null = fine).</summary>
        public string LastWhy;
        public int RefusedAtCapacity;

        public DeliveryManager(Simulation sim, long orderRestaurantOsm)
        {
            this.sim = sim;
            OrderRestaurant = sim.Restaurants.ByOsm(orderRestaurantOsm) ?? sim.Restaurants.All.FirstOrDefault();
            if (OrderRestaurant == null) return;
            foreach (var b in sim.Map.Buildings)   // real buildings with a robot-reachable sidewalk in front (within 40 m)
            {
                if (Polyline.PointInPolygon(OrderRestaurant.Business.P, b.Footprint)) continue;
                var s = sim.RobotNet.Nearest(b.Centroid);
                if (s.Edge < 0 || Vector2.Distance(sim.RobotNet.PointAt(s), b.Centroid) > 40) continue;
                if (sim.RobotNet.Plan(OrderRestaurant.Pickup, s) == null) continue;
                drop[b] = s; Destinations.Add(b);
            }
            nextOrder = 2;
        }

        public void Tick()
        {
            if (sim.Cfg.ContinuousOrders) { Continuous(); foreach (var o in Orders) if (o.State == OrderState.Waiting) Assign(o); return; }
            if (OrderRestaurant != null && Destinations.Count > 0 && sim.Time >= nextOrder && Active < SimConfig.MaxActiveOrders)
            {
                nextOrder = sim.Time + sim.Cfg.OrderEvery;
                var b = Destinations[sim.Rng.Next(Destinations.Count)];
                var o = new Order { Id = nextOrderId++, From = OrderRestaurant, To = b, Drop = drop[b], Created = sim.Time };
                Orders.Add(o); sim.Event("ORDER", "Order #" + o.Id + " at " + o.From.Name + " for " + Name(b));
            }
            foreach (var o in Orders) if (o.State == OrderState.Waiting) Assign(o);
        }

        // ---------------- continuous orders (V6 realDispatch) ----------------
        double nextDispatch = 2;
        readonly List<Restaurant> rot = new List<Restaurant>();
        readonly Dictionary<Restaurant, double> lastAt = new Dictionary<Restaurant, double>();

        /// <summary>Robots out on the street (V6 REAL.robots: everything not parked in a bay).</summary>
        public int OnStreet => sim.Robots.Count(r => !PedestrianController.IsParked(r));

        Restaurant DepotNext()
        {   // a shuffled rotation over every restaurant, ≥ RestaurantGap s between two dispatches from one place
            for (int t = 0; t < sim.Restaurants.All.Count; t++)
            {
                if (rot.Count == 0) { rot.AddRange(sim.Restaurants.All); for (int i = rot.Count - 1; i > 0; i--) { int j = sim.Rng.Next(i + 1); var x = rot[i]; rot[i] = rot[j]; rot[j] = x; } }
                var d = rot[0]; rot.RemoveAt(0); double la;
                if (!lastAt.TryGetValue(d, out la) || sim.Time - la >= sim.Cfg.RestaurantGap) return d;
            }
            return null;
        }

        /// <summary>True if a walk route uses a street segment the Grid reports congested or blocked (Crowd-Aware dispatch hold).</summary>
        public bool PassesCongestion(List<RouteLeg> route) =>
            sim.Grid.On && route.Any(l => { var e = sim.RobotNet.Edges[l.Edge]; if (e.Kind != EdgeKind.Along) return false; var st = sim.Grid.Status(e.Seg); return st == SegStatus.Congested || st == SegStatus.Blocked; });

        void Continuous()
        {
            var cfg = sim.Cfg;
            if (sim.Time < nextDispatch || Destinations.Count == 0 || sim.Restaurants.All.Count == 0) return;
            nextDispatch = sim.Time + cfg.DispatchMin + sim.Rng.NextDouble() * (cfg.DispatchMax - cfg.DispatchMin);
            if (OnStreet >= Math.Min(cfg.RobotsOnStreet, SimConfig.MaxRobots) || Active >= SimConfig.MaxActiveOrders) return;
            Dispatch(false, null);
        }

        /// <summary>Sandbox "Dispatch a robot now" / demand events: one order now (no fleet-target or timing gate, still the fleet
        /// limit, the restaurant rotation and the dispatch hold). to: a given building (demand spike), else random 120–700 m.</summary>
        public Order DispatchNow(Building to = null)
        {
            LastWhy = null;
            if (Destinations.Count == 0 || sim.Restaurants.All.Count == 0) { LastWhy = "no restaurant or destination on this map"; return null; }
            if (Active >= SimConfig.MaxActiveOrders) { RefusedAtCapacity++; LastWhy = "capacity reached: " + SimConfig.MaxActiveOrders + " orders already in progress (existing orders are kept; new ones can be added as they complete)"; return null; }
            var o = Dispatch(true, to);
            if (o == null && LastWhy == null) LastWhy = sim.Robots.Count >= FleetCap && !sim.Robots.Exists(r => PedestrianController.IsParked(r) && r.Connected)
                ? "no free robot: the fleet is at its limit (" + FleetCap + " robots) and every robot is busy" : "no robot, restaurant or route available right now (try again in a few seconds)";
            return o;
        }

        /// <summary>[UNITY CHANGE 2026-12-05] Sandbox: up to n orders at once (each needs a free robot; existing orders are never removed).</summary>
        public (int made, string why) DispatchMany(int n)
        {
            int made = 0; string why = null;
            for (int i = 0; i < n; i++) { var o = DispatchNow(); if (o == null) { why = LastWhy; break; } made++; }
            LastWhy = why; return (made, why);
        }

        Order Dispatch(bool manual, Building forced)
        {
            var cfg = sim.Cfg; int act = OnStreet;
            Restaurant d = null;
            if (forced != null) { float bd2 = float.MaxValue; foreach (var x in sim.Restaurants.All) { float dd2 = Vector2.Distance(sim.RobotNet.PointAt(x.Pickup), forced.Centroid); if (dd2 > cfg.DestMin / 2 && dd2 < bd2 && (!lastAt.ContainsKey(x) || sim.Time - lastAt[x] >= 5)) { bd2 = dd2; d = x; } } }
            else d = DepotNext();
            if (d == null) return null;
            var dp = sim.RobotNet.PointAt(d.Pickup); Building b = forced;
            for (int k = 0; k < 10 && b == null; k++) { var c = Destinations[sim.Rng.Next(Destinations.Count)]; float dd = Vector2.Distance(c.Centroid, dp); if (dd > cfg.DestMin && dd < cfg.DestMax) b = c; }
            if (b == null || !drop.ContainsKey(b)) return null;
            var plan = sim.RobotNet.Plan(d.Pickup, drop[b], null, 8f, RobotRoutes.Aware(sim)); if (plan == null || plan.Count == 0) return null;
            if (PassesCongestion(plan))
            {
                sim.Stats.Held++;
                sim.Grid.Emit("DISPATCH", d.Name + " holds a delivery: every route passes a congested or blocked sidewalk. Retrying shortly.", 0, null, "dispatch held", "decide");
                return null;
            }
            lastAt[d] = sim.Time;
            int nM = sim.Robots.Count(r => r.Company == "M" && !PedestrianController.IsParked(r));
            string co = nM * 2 < act ? "M" : nM * 2 > act ? "E" : sim.Rng.NextDouble() < .5 ? "M" : "E";   // keep both companies on the street
            Robot rb = sim.Robots.FirstOrDefault(r => PedestrianController.IsParked(r) && r.DockedAt == d && r.Company == co && r.Connected);
            if (rb == null)
                rb = sim.Robots.Where(r => PedestrianController.IsParked(r) && r.Company == co && r.Connected && Vector2.Distance(r.Pos, dp) < cfg.NearRobotMax)
                    .OrderBy(r => Vector2.Distance(r.Pos, dp)).ThenBy(r => r.Id).FirstOrDefault();
            if (rb == null && sim.Robots.Count < FleetCap) rb = NewRobot(co, d);
            if (rb == null) return null;
            var o = new Order { Id = nextOrderId++, From = d, To = b, Drop = drop[b], Created = sim.Time, Company = co, Hot = sim.Rng.NextDouble() < .5 };
            if (manual) sim.Event("SANDBOX", "Manual dispatch from " + d.Name);
            Orders.Add(o); sim.Stats.Dispatched++; sim.Event("ORDER", "Order #" + o.Id + " at " + d.Name + " for " + Name(b));
            if (Orders.Count > 400) Orders.RemoveAll(x => x.State == OrderState.Delivered && sim.Time - x.Done > 120);
            Assign(o, rb);
            return o;
        }

        /// <summary>[UNITY CHANGE] Sandbox "Add robots" (strictly additive: nothing is removed or reset). Each new robot gets a
        /// fresh unique id and label, parks in a free bay of a robot restaurant (spread over the restaurants, nearest the map
        /// centre first) and, with start, takes an order from there at once (a valid delivery state and a planned route).
        /// co: "M", "E", or null to alternate. Returns the robots added and, if fewer than n, why.</summary>
        public (List<Robot> added, string why) AddRobots(string co, int n, bool start)
        {
            var added = new List<Robot>(); string why = null;
            if (sim.Restaurants.All.Count == 0) return (added, "there is no robot restaurant on this map");
            var ctr = sim.Restaurants.All.Aggregate(Vector2.Zero, (a, x) => a + sim.RobotNet.PointAt(x.Pickup)) / sim.Restaurants.All.Count;
            var order = sim.Restaurants.All.OrderBy(x => Vector2.Distance(sim.RobotNet.PointAt(x.Pickup), ctr)).ThenBy(x => x.Name, StringComparer.Ordinal).ToList();
            int k = 0;
            for (int i = 0; i < n; i++)
            {
                if (sim.Robots.Count >= FleetCap) { why = FleetCap >= SimConfig.MaxRobots ? "capacity reached: the fleet is at its maximum of " + SimConfig.MaxRobots + " robots (existing robots are kept)" : "fleet limit reached (" + FleetCap + " robots; raise it under Robots → Advanced, up to " + SimConfig.MaxRobots + ")"; break; }
                Restaurant d = null;
                for (int j = 0; j < order.Count && d == null; j++) { var x = order[(k + j) % order.Count]; if (sim.Restaurants.Parked(sim, x) < x.Capacity) { d = x; k = (k + j + 1) % order.Count; } }
                if (d == null) { why = "every restaurant bay is full (" + order.Count + " restaurants × " + order[0].Capacity + " bays)"; break; }
                string c = co ?? (i % 2 == 0 ? "M" : "E");
                var r = NewRobot(c, d); r.Status = "AVAILABLE AT " + d.Name; added.Add(r);
                sim.Event("SANDBOX", r.Label + " added at " + d.Name);
                if (start) OrderFor(r, d);
            }
            return (added, why);
        }

        /// <summary>An order from restaurant d for this parked robot (random destination 120–700 m away, like Dispatch). Null
        /// (the robot stays parked and available) when no destination or route fits, or every route is congested.</summary>
        Order OrderFor(Robot rb, Restaurant d)
        {
            var cfg = sim.Cfg; var dp = sim.RobotNet.PointAt(d.Pickup); Building b = null;
            for (int k = 0; k < 20 && b == null; k++) { var c = Destinations[sim.Rng.Next(Destinations.Count)]; float dd = Vector2.Distance(c.Centroid, dp); if (dd > cfg.DestMin && dd < cfg.DestMax && drop.ContainsKey(c)) b = c; }
            if (b == null) return null;
            var plan = sim.RobotNet.Plan(d.Pickup, drop[b], null, 8f, RobotRoutes.Aware(sim)); if (plan == null || plan.Count == 0 || PassesCongestion(plan)) return null;
            var o = new Order { Id = nextOrderId++, From = d, To = b, Drop = drop[b], Created = sim.Time, Company = rb.Company, Hot = sim.Rng.NextDouble() < .5 };
            Orders.Add(o); sim.Stats.Dispatched++; sim.Event("ORDER", "Order #" + o.Id + " at " + d.Name + " for " + Name(b) + " (new robot " + rb.Label + ")");
            Assign(o, rb);
            return o;
        }

        readonly Dictionary<string, int> numbers = new Dictionary<string, int>(); int nextId;
        /// <summary>A fresh robot id and label of company co: never reuses a number or id after a robot left the map (the Grid
        /// keys its records by id; labels must stay unique).</summary>
        public (int id, string label) NewIdentity(string co)
        {
            int n; numbers.TryGetValue(co, out n); n = Math.Max(n, sim.Robots.Count(r => r.Company == co)) + 1; numbers[co] = n;
            int id = Math.Max(nextId, sim.Robots.Count == 0 ? 1000 : sim.Robots.Max(r => r.Id) + 1); nextId = id + 1;
            return (id, co + "-" + n.ToString("00"));
        }

        /// <summary>A new robot of company co, parked at restaurant d (fleet grows up to RobotLimit).</summary>
        public Robot NewRobot(string co, Restaurant d)
        {
            var (id, label) = NewIdentity(co);
            var r = new Robot { Id = id, Label = label, Company = co, Net = sim.RobotNet, Radius = (float)sim.Cfg.RobotRadius, Speed = (float)sim.Cfg.RobotSpeed,
                BaseSpeed = (float)sim.Cfg.RobotSpeed, DockedAt = d, Life = RobotLife.Available };
            r.Pos = sim.RobotNet.PointAt(d.Pickup); sim.Robots.Add(r);
            return r;
        }

        void Assign(Order o, Robot best = null)
        {
            float bd = float.MaxValue;
            if (best != null && (best.Order != null || best.Life != RobotLife.Available)) best = null;   // [UNITY CHANGE 2026-12-05] one order per robot, always
            if (best == null) foreach (var r in sim.Robots) if (r.Life == RobotLife.Available && r.Connected && (o.Company == null || r.Company == o.Company)) { float d = Vector2.Distance(r.Pos, sim.RobotNet.PointAt(o.From.Pickup)); if (d < bd) { bd = d; best = r; } }
            if (best == null) return;
            o.State = OrderState.Assigned; o.Robot = best; best.Order = o; best.Origin = o.From; best.DockedAt = null;
            best.Life = RobotLife.Assigned; best.Hot = o.Hot; best.DestLabel = Name(o.To); sim.Event("ASSIGN", best.Label + " assigned to order #" + o.Id);
            if (!Go(best, o.From.Pickup)) { best.Dwell = sim.Cfg.PickupDwell; best.Status = "COLLECTING ORDER"; }   // already at the pickup point
        }

        /// <summary>Plan from where the robot is to a spot (avoiding what its own sensors found blocked). False if already there.</summary>
        public bool Go(Robot r, WalkNetwork.Spot to)
        {
            var from = Here(r);
            if (from.Edge == to.Edge && Math.Abs(from.At - to.At) < 0.5f) { r.Route = null; return false; }
            var route = RobotRoutes.PlanAware(sim, from, to, r.KnownBlocked);   // ON: uses the Grid's shared status
            r.Target = to;
            if (route == null) { r.Route = null; r.Status = "WAITING: NO ROUTE"; sim.Event("ROBOT", r.Label + " has no route"); return true; }
            r.SetRoute(route); r.Place();
            return true;
        }

        public bool Replan(Robot r) { return r.HasRoute && Go(r, r.Target) && r.HasRoute; }

        WalkNetwork.Spot Here(Robot r) => r.HasRoute ? new WalkNetwork.Spot { Edge = r.Route[r.Leg].Edge, At = r.S } : sim.RobotNet.Nearest(r.Pos);

        public void Arrived(Robot r)
        {
            if (r.Test) { r.Route = null; r.Gone = true; sim.Stats.Delivered++; sim.Event("DELIVERED", r.Label + " reached " + (r.DestLabel ?? "its test destination")); return; }   // scene robots leave the street
            switch (r.Life)
            {
                case RobotLife.Assigned: r.Dwell = sim.Cfg.PickupDwell; r.Status = "COLLECTING ORDER"; break;
                case RobotLife.Delivering: r.Dwell = sim.Cfg.DropoffDwell; r.Status = "HANDING OVER"; break;
                case RobotLife.Returning: Dock(r, r.ReturnTo); break;
            }
        }

        public void DwellDone(Robot r)
        {
            if (r.Life == RobotLife.Assigned)
            {
                r.Order.State = OrderState.PickedUp; r.Life = RobotLife.Delivering;
                sim.Event("PICKUP", r.Label + " collected order #" + r.Order.Id + " at " + r.Order.From.Name);
                Go(r, r.Order.Drop);
            }
            else if (r.Life == RobotLife.Delivering)
            {
                var o = r.Order; o.State = OrderState.Delivered; o.Done = sim.Time; Delivered++; r.Deliveries++; sim.Stats.Delivered++;
                sim.Event("DELIVERED", r.Label + " delivered order #" + o.Id + " to " + Name(o.To));
                r.Order = null; r.Life = RobotLife.Returning;
                r.ReturnTo = PickReturn(r);
                sim.Event("RETURN", r.Label + " returns to " + r.ReturnTo.Name);
                if (!Go(r, r.ReturnTo.Pickup)) Dock(r, r.ReturnTo);
            }
        }

        /// <summary>V6 rule: a different eligible restaurant with a free bay and a route, nearest first; else the robot's own.</summary>
        Restaurant PickReturn(Robot r)
        {
            var here = Here(r); Restaurant best = null; float bd = float.MaxValue;
            foreach (var x in sim.Restaurants.All)
            {
                if (x == r.Origin || sim.Restaurants.Parked(sim, x) >= x.Capacity) continue;
                var route = sim.RobotNet.Plan(here, x.Pickup, r.KnownBlocked); if (route == null) continue;
                float L = route.Sum(l => l.Length); if (L < bd) { bd = L; best = x; }
            }
            return best ?? r.Origin;
        }

        void Dock(Robot r, Restaurant x)
        {
            r.Life = RobotLife.Available; r.DockedAt = x; r.Route = null; r.Status = "AVAILABLE AT " + x.Name;
            sim.Event("AVAILABLE", r.Label + " is available at " + x.Name);
        }

        // ---------------- Phase 4 outcomes (V6 realReplacement / realReturn) ----------------
        /// <summary>The delivery failed with the food on board: the order is cancelled, company and restaurant are told, and a
        /// replacement order is dispatched from the same restaurant with another robot (new route). Returns its description.</summary>
        public string Replace(Order o, string why)
        {
            if (o == null || o.State == OrderState.Delivered || o.State == OrderState.Cancelled) return null;
            o.State = OrderState.Cancelled; o.Done = sim.Time; if (o.Robot != null && o.Robot.Order == o) o.Robot.Order = null;
            sim.Grid.Emit("NOTIFY", "Order #" + o.Id + " to " + Name(o.To) + " cancelled: " + why + ". " + IncidentManager.CoName(o.Company) + " and " + o.From.Name + " notified.", o.Robot != null ? o.Robot.Id : 0, IncidentManager.CoName(o.Company), "order compromised", "alert");
            var n = new Order { Id = nextOrderId++, From = o.From, To = o.To, Drop = o.Drop, Created = sim.Time, Company = o.Company, Hot = o.Hot, Replaces = o.Id };
            Orders.Add(n); sim.Event("ORDER", "Replacement order #" + n.Id + " (for #" + o.Id + ") at " + n.From.Name + " for " + Name(n.To));
            var rb = sim.Robots.FirstOrDefault(r => PedestrianController.IsParked(r) && r.DockedAt == o.From && r.Connected && (o.Company == null || r.Company == o.Company));
            if (rb == null && o.Company != null && sim.Robots.Count < FleetCap) rb = NewRobot(o.Company, o.From);
            if (rb != null) Assign(n, rb);   // else: assigned by Tick to the nearest available robot
            return "order #" + n.Id + (n.Robot != null ? " with " + n.Robot.Label : " (waiting for a free robot)");
        }

        /// <summary>The robot lost its order before pickup: the order waits for another robot.</summary>
        public void Reassign(Order o)
        {
            if (o == null || o.State == OrderState.Delivered || o.State == OrderState.Cancelled) return;
            if (o.Robot != null && o.Robot.Order == o) o.Robot.Order = null;
            o.Robot = null; o.State = OrderState.Waiting; sim.Event("ORDER", "Order #" + o.Id + " waits for another robot");
        }

        /// <summary>V6 realReturn: an empty robot (food disposed) returns to the nearest eligible restaurant.</summary>
        public void ReturnEmpty(Robot r, string why)
        {
            r.Order = null; r.Life = RobotLife.Returning; r.Hot = false; r.ReturnTo = PickReturn(r) ?? r.Origin;
            if (r.ReturnTo == null) { r.Route = null; return; }
            r.Flash = "RETURNING EMPTY (" + why.ToUpperInvariant() + ")"; r.FlashUntil = sim.Time + 4;
            sim.Event("RETURN", r.Label + " returns empty to " + r.ReturnTo.Name);
            if (!Go(r, r.ReturnTo.Pickup)) Dock(r, r.ReturnTo);
        }

        public static string Name(Building b) => !string.IsNullOrEmpty(b.NameEn) ? b.NameEn : !string.IsNullOrEmpty(b.Name) ? b.Name : "building " + b.Id;
    }
}
