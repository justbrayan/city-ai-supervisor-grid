// Car traffic, ported from the V6 reference (prototype/v6/realmap.js realSpawnCar / realCarStep / realTurnOK).
//   • Cars drive only on the directed car network (one-ways kept), never on shared lanes / alleys (V6 carExcluded:
//     service, living_street — pedestrian-priority), and only inside the car part of the carriageway (bike lanes excluded).
//   • They enter where a car road leaves the imported area and leave the simulation when they drive out of it; at a dead end
//     (or when every turn is forbidden) they leave rather than teleport. OSM turn restrictions are obeyed at every junction.
//   • Car-following: only cars ahead in MY lane going MY way slow me; bumper gap kept. Speeds per road class [V6].
//   • Stop line before the junction zebra: stop on red / amber (mapped signals), and for anyone (person or robot) on the zebra
//     across my arm. People first: a car also brakes for any person or robot in its path.
//   • Added in the port (2026-12-02): don't block the box (enter a junction only with room beyond the next zebra), never stop
//     on a zebra, and a car that can no longer stop at a light that just turned red clears the junction.
// The Grid never sees cars (they are not robots); Free Roam draws them.
// [UNITY CHANGE 2026-12-05] Bicycles are vehicles of the same system (Car.Bike): same stepping, car-following, signals, stop lines,
// zebras, people-first braking, junction rules and collision bodies, with their own size (SimConfig.BikeLength × BikeWidth), a
// speed a little above the road's car speed (BikeSpeedFactor, capped at BikeMaxSpeed, slower near junctions and people) and
// their own access: the bike graph (Simulation.BikeGraph — no bicycle=no streets, contraflow only where a lane allows it).
// They ride IN the bike lane where the street has one in their direction, else at the right edge of the carriageway, easing
// across (no jumps). Each bike plans a route to an exit of the map preferring bike lanes (Dijkstra on directed street pieces,
// OSM turn restrictions kept) and re-plans around a street it has been held on for 20 s.
using System;
using System.Collections.Generic;
using System.Numerics;
using STP.Core.Map;
using STP.Core.Nav;

namespace STP.Core.Sim
{
    public sealed class Car
    {
        public int Id; public MapSegment Seg; public bool Fwd;   // travelling a→b when Fwd
        public float S, V;                                        // distance (of the car centre) from the travel start of Seg; speed m/s
        public float Shift;                                       // sideways move inside the carriageway to pass someone at the road edge (+ = car's left)
        public Vector2 Pos, Dir = new Vector2(1, 0);
        public int Colour;                                        // index into the V6 palette
        public string Wait;                                       // why it is slowing / stopped (null = driving freely)
        public float BackT, Backed;                               // tie-breaker: time stopped for someone waiting for this car; metres backed up
        public bool Gone;
        public MapSegment Next; public bool NextFwd;              // the turn already chosen for the junction ahead (null = none yet / leaves)
        public Car Lead;                                          // [UNITY CHANGE] the car it queued behind last step (null = none)
        public Car YieldCar; public MapSegment YieldSeg; public double YieldT;   // [UNITY CHANGE] backing up to let this car (still on YieldSeg) through
        public long EndNode => Fwd ? Seg.B : Seg.A;
        // [UNITY CHANGE 2026-12-05] body size per vehicle (cars 4.4 × 1.8 m; bicycles SimConfig.BikeLength × BikeWidth)
        public float Len = TrafficController.Length, Wid = TrafficController.Width;
        public bool Bike;
        public float Lat;                                         // bikes: lateral position in the travel frame (+ = left), eased lane ↔ carriageway
        public List<(MapSegment seg, bool fwd)> Route; public int RouteAt; public long Dest;   // bikes: planned route to an exit node
        public float HeldT, MaxHeld; public int Replans; public double Born;
    }

    public sealed class TrafficController
    {
        public const float Length = 4.4f, Width = 1.8f;           // [V6] car body (m)
        readonly Simulation sim;
        public readonly List<Car> Cars = new List<Car>();
        readonly List<MapSegment> carSegs = new List<MapSegment>(), entries = new List<MapSegment>();
        double spawnT; int seq, entryRot;
        public int Entered, Left, TurnsRefused, TurnedAway;   // TurnedAway: cars that withdrew off the map at their entry (tie-breaker)
        // [UNITY CHANGE 2026-12-05] bicycles
        readonly List<MapSegment> bikeSegs = new List<MapSegment>(); readonly List<(MapSegment s, bool fwd)> bikeEntries = new List<(MapSegment, bool)>();
        readonly List<long> bikeExits = new List<long>(); readonly Random bikeRng; double bikeSpawnT;
        public int BikesEntered, BikesLeft, BikesRouted, BikeReplans, BikesLost;   // BikesLost: had to leave mid-map (no permitted way on) — should stay 0
        public int CarCount, BikeCount;

        public TrafficController(Simulation sim)
        {
            this.sim = sim;
            var seen = new HashSet<string>();
            foreach (var kv in sim.Map.CarEdges)
            {
                var s = sim.Map.Segments[kv.Key]; if (!Drivable(s) || !seen.Add(s.Id)) continue;
                carSegs.Add(s);
                if ((Outside(s.A) && s.CarFwd) || (Outside(s.B) && s.CarBwd)) entries.Add(s);
            }
            carSegs.Sort((x, y) => string.CompareOrdinal(x.Id, y.Id)); entries.Sort((x, y) => string.CompareOrdinal(x.Id, y.Id));   // deterministic
            bikeRng = new Random(sim.Cfg.Seed * 7919 + 17);   // own random stream: adding bicycles leaves the cars' and people's draws unchanged
            if (sim.BikeGraph != null)
            {
                var bs = new HashSet<string>(); var ex = new HashSet<long>();
                foreach (var kv in sim.BikeGraph.Out)
                    foreach (var o in kv.Value)
                    {
                        if (bs.Add(o.seg.Id)) bikeSegs.Add(o.seg);
                        if (Outside(kv.Key)) bikeEntries.Add((o.seg, o.seg.A == kv.Key));
                        if (Outside(o.to)) ex.Add(o.to);
                    }
                bikeSegs.Sort((x, y) => string.CompareOrdinal(x.Id, y.Id)); bikeEntries.Sort((x, y) => string.CompareOrdinal(x.s.Id + x.fwd, y.s.Id + y.fwd));
                bikeExits.AddRange(ex); bikeExits.Sort();
            }
        }

        public static bool Drivable(MapSegment s) => s.IsRoad && !s.Shared;
        bool Outside(long n) { var nd = sim.Map.Nodes[n]; return !nd.InBounds || nd.Segments.Count == 1; }
        public int EntryCount => entries.Count;

        public void Populate(int n) { for (int i = 0; i < n * 4 && Count(false) < n; i++) Spawn(false); }
        int Count(bool bike) { int k = 0; foreach (var c in Cars) if (c.Bike == bike) k++; return k; }

        // ---------------- bicycles ([UNITY CHANGE 2026-12-05]) ----------------
        public void PopulateBikes(int n) { for (int i = 0; i < n * 6 && Count(true) < n; i++) SpawnBike(false); }

        /// <summary>Sandbox: add n bicycles now at valid places on the bike network (strictly additive, new ids), each with a planned
        /// route; the target count rises so they are kept. Returns how many were added and, if fewer, why.</summary>
        public (int added, string why) AddBikes(int n)
        {
            int added = 0; string why = null;
            for (int i = 0; i < n; i++)
            {
                if (Count(true) >= sim.Cfg.BikeLimit) { why = "bicycle limit reached (" + sim.Cfg.BikeLimit + "; existing bicycles are kept)"; break; }
                Car b = null; for (int t = 0; t < 40 && b == null; t++) b = SpawnBike(false);
                if (b == null) { why = "no free spot on the bike network right now (try again in a moment)"; break; }
                added++;
            }
            sim.Cfg.Bikes = Math.Min(sim.Cfg.BikeLimit, Math.Max(sim.Cfg.Bikes, Count(true)));
            return (added, why);
        }

        public static bool BikeLaneDir(MapSegment s, bool fwd, out float travelOffset)
        {   // a lane bikes may ride in this direction (travel-frame offset; the right-hand one if there are two)
            travelOffset = 0; bool found = false; float best = float.MaxValue;
            foreach (var l in s.BikeLanes)
            {
                if (l.Dir != 0 && l.Dir != (fwd ? 1 : -1)) continue;
                float o = fwd ? l.Offset : -l.Offset; if (o < best) { best = o; travelOffset = o; found = true; }
            }
            return found;
        }
        /// <summary>Where a bike rides across the street (travel frame, + = left): its lane, else the right edge of the carriageway.</summary>
        float BikeTarget(Car c, MapSegment s, bool fwd)
        {
            float o; if (BikeLaneDir(s, fwd, out o)) return o;
            float lo, hi; s.CarBand(out lo, out hi); float tlo = fwd ? lo : -hi;
            return tlo + c.Wid / 2 + 0.45f;
        }
        readonly Dictionary<(string, bool, int), float> bikeEntry = new Dictionary<(string, bool, int), float>();
        /// <summary>[UNITY CHANGE 2026-12-05] Distance along a bike's street (travel frame) where its line first runs into the
        /// carriageway of another street at the junction ahead (at skewed junctions a kerb-side lane reaches the cross street well
        /// before the car stop line). L when it never does.</summary>
        public float BikeEntry(Car c)
        {
            var key = (c.Seg.Id, c.Fwd, (int)Math.Round(c.Lat * 2)); float e;
            if (bikeEntry.TryGetValue(key, out e)) return e;
            float L = Polyline.Length(c.Seg.Points); e = L; long node = c.EndNode;
            var others = sim.Map.Nodes[node].Segments.FindAll(o => o != c.Seg && o.IsRoad);
            for (float a = L; a >= Math.Max(0, L - 40); a -= 0.5f)
            {
                Vector2 sd; var q = Polyline.At(c.Seg.Points, c.Fwd ? a : L - a, out sd); var dir = c.Fwd ? sd : -sd; q += Polyline.Left(dir) * c.Lat;
                bool hit = others.Exists(o => o.CarLateral(q) < o.CarriagewayW / 2 + c.Wid / 2 + 0.3f);
                if (hit) e = a; else if (e < L) break;
            }
            bikeEntry[key] = e; return e;
        }
        public static bool InBikeLane(Car c) => c.Bike && c.Seg.BikeLanes.Exists(l => (l.Dir == 0 || l.Dir == (c.Fwd ? 1 : -1)) && Math.Abs((c.Fwd ? l.Offset : -l.Offset) - c.Lat) < l.Width / 2);

        Car SpawnBike(bool atEntry)
        {
            var cfg = sim.Cfg; MapSegment s; bool fwd; float at;
            if (atEntry) { if (bikeEntries.Count == 0) return null; var e = bikeEntries[bikeRng.Next(bikeEntries.Count)]; s = e.s; fwd = e.fwd; at = 0; }
            else
            {
                if (bikeSegs.Count == 0) return null; s = bikeSegs[bikeRng.Next(bikeSegs.Count)];
                bool f = Allowed(s, true), b = Allowed(s, false); if (!f && !b) return null; fwd = f && (!b || bikeRng.NextDouble() < 0.5);
                at = (float)(bikeRng.NextDouble() * Math.Max(0, Polyline.Length(s.Points) - 3));
            }
            var c = new Car { Id = ++seq, Seg = s, Fwd = fwd, S = at, Colour = bikeRng.Next(6), Bike = true, Len = cfg.BikeLength, Wid = cfg.BikeWidth, Born = sim.Time };
            if (!atEntry && (at - c.Len / 2 < ExitZone(s, fwd) || at + c.Len / 2 > StopAt(c))) return null;
            c.Lat = BikeTarget(c, s, fwd); Place(c);
            foreach (var o in Cars) if (BodyDist(o, c.Pos) < c.Len + 1.5f) return null;
            foreach (var o in Cars) { var d = c.Pos - o.Pos; float f = Vector2.Dot(d, o.Dir); if (f > -2 && f < 6 + 3 * o.V && Math.Abs(Vector2.Dot(d, Polyline.Left(o.Dir))) < (c.Wid + o.Wid) / 2 + 0.6f) return null; }
            foreach (var p in sim.Peds) if (BodyDist(c, p.Pos) < 3) return null;
            foreach (var r in sim.Robots) if (BodyDist(c, r.Pos) < 3) return null;
            if (!PlanBike(c, 0, null)) return null;
            Cars.Add(c); if (atEntry) BikesEntered++; return c;
        }

        bool Allowed(MapSegment s, bool fwd)
        {
            if (sim.BikeGraph == null) return false; List<(MapSegment seg, long to)> outs;
            return sim.BikeGraph.Out.TryGetValue(fwd ? s.A : s.B, out outs) && outs.Exists(o => o.seg == s && o.to == (fwd ? s.B : s.A));
        }

        /// <summary>Plans c's route from its current piece to an exit of the map (dest 0: a random exit at least 150 m away), preferring
        /// pieces with a bike lane in the riding direction (cost × 0.6) and avoiding `avoid` if given. False if none.</summary>
        bool PlanBike(Car c, long dest, MapSegment avoid)
        {
            if (sim.BikeGraph == null || bikeExits.Count == 0) return false;
            var start = (c.Seg, c.Fwd); var here = sim.Map.Nodes[c.EndNode].P;
            if (dest == 0)
            {
                for (int t = 0; t < 12 && dest == 0; t++) { var x = bikeExits[bikeRng.Next(bikeExits.Count)]; if (Vector2.Distance(sim.Map.Nodes[x].P, here) > 150) dest = x; }
                if (dest == 0) dest = bikeExits[bikeRng.Next(bikeExits.Count)];
            }
            var dist = new Dictionary<(MapSegment, bool), float>(); var prev = new Dictionary<(MapSegment, bool), (MapSegment, bool)>();
            var open = new SortedSet<(float d, int k, MapSegment s, bool f)>(Comparer<(float d, int k, MapSegment s, bool f)>.Create((a, b) => a.d != b.d ? a.d.CompareTo(b.d) : a.k.CompareTo(b.k)));
            int key = 0; dist[start] = 0; open.Add((0, key++, start.Seg, start.Fwd)); (MapSegment, bool) goal = (null, false);
            while (open.Count > 0)
            {
                var cur = open.Min; open.Remove(cur); var st = (cur.s, cur.f);
                if (cur.d > dist[st] + 1e-3f) continue;
                long end = cur.f ? cur.s.B : cur.s.A;
                if (end == dest) { goal = st; break; }
                if (Outside(end)) continue;   // left the map elsewhere
                List<(MapSegment seg, long to)> outs; if (!sim.BikeGraph.Out.TryGetValue(end, out outs)) continue;
                foreach (var o in outs)
                {
                    if (o.seg == cur.s || o.seg == avoid) continue;
                    if (sim.CarGraph.Forbidden(cur.s.OsmWay, end, o.seg.OsmWay)) continue;
                    bool f = o.seg.A == end; float lo; float w = Polyline.Length(o.seg.Points) * (BikeLaneDir(o.seg, f, out lo) ? 0.6f : 1f) + 4f;
                    var ns = (o.seg, f); float nd = cur.d + w;
                    float od; if (dist.TryGetValue(ns, out od) && od <= nd) continue;
                    dist[ns] = nd; prev[ns] = st; open.Add((nd, key++, o.seg, f));
                }
            }
            if (goal.Item1 == null) return false;
            var route = new List<(MapSegment seg, bool fwd)>(); var x2 = goal;
            while (true) { route.Add(x2); if (x2.Item1 == start.Seg && x2.Item2 == start.Fwd) break; x2 = prev[x2]; }
            route.Reverse(); c.Route = route; c.RouteAt = 0; c.Dest = dest; BikesRouted++; return true;
        }

        void ChooseNextBike(Car c)
        {
            c.Next = null; long node = c.EndNode; if (Outside(node)) return;
            if (c.Route != null && c.RouteAt + 1 < c.Route.Count && c.Route[c.RouteAt].seg == c.Seg)
            {
                var nx = c.Route[c.RouteAt + 1];
                if (Allowed(nx.seg, nx.fwd) && (nx.fwd ? nx.seg.A : nx.seg.B) == node && !sim.CarGraph.Forbidden(c.Seg.OsmWay, node, nx.seg.OsmWay)) { c.Next = nx.seg; c.NextFwd = nx.fwd; return; }
            }
            if (PlanBike(c, c.Dest, null) && c.Route.Count > 1) { BikeReplans++; c.Next = c.Route[1].seg; c.NextFwd = c.Route[1].fwd; return; }   // off route: plan again
            if (PlanBike(c, 0, null) && c.Route.Count > 1) { BikeReplans++; c.Next = c.Route[1].seg; c.NextFwd = c.Route[1].fwd; }
        }

        Car Spawn(bool atEntry)
        {
            if (carSegs.Count == 0 || (atEntry && entries.Count == 0)) return null;
            MapSegment s; bool fwd; float at;
            if (atEntry) { entryRot = (entryRot + 1 + sim.Rng.Next(3)) % entries.Count; s = entries[entryRot]; fwd = Outside(s.A) && s.CarFwd; at = 0; }   // entries take turns
            else { s = carSegs[sim.Rng.Next(carSegs.Count)]; fwd = s.CarFwd && (!s.CarBwd || sim.Rng.NextDouble() < 0.5); at = (float)(sim.Rng.NextDouble() * Math.Max(0, Polyline.Length(s.Points) - 5)); }
            var c = new Car { Id = ++seq, Seg = s, Fwd = fwd, S = at, Colour = sim.Rng.Next(6) };
            if (!atEntry && (at - c.Len / 2 < ExitZone(s, fwd) || at + c.Len / 2 > StopAt(c))) return null;   // not on a zebra / in a junction
            Place(c);
            foreach (var o in Cars) if (Vector2.Distance(o.Pos, c.Pos) < 9) return null;   // never on top of another car
            foreach (var o in Cars) { var d = c.Pos - o.Pos; float f = Vector2.Dot(d, o.Dir); if (f > -3 && f < 6 + 3 * o.V && Math.Abs(Vector2.Dot(d, Polyline.Left(o.Dir))) < (c.Wid + o.Wid) / 2 + 1) return null; }   // [UNITY CHANGE] nor in the path of a car about to arrive there
            if (SingleLane(s)) foreach (var o in Cars) if (o.Seg == s && o.Fwd != fwd || o.Next == s && o.NextFwd != fwd) return null;   // a single shared lane: one direction at a time (also not while an oncoming car is turning into it)
            float keep = atEntry ? 6 : 3;   // [UNITY CHANGE 2026-12-03] a car entering at the map edge keeps 6 m clear of people and robots (it cannot back up there)
            foreach (var p in sim.Peds) if (BodyDist(c, p.Pos) < keep) return null;
            foreach (var r in sim.Robots) if (BodyDist(c, r.Pos) < keep) return null;
            Cars.Add(c); if (atEntry) Entered++; return c;
        }

        /// <summary>Lateral position of a car lane (m, + = left of a→b): keep right inside the car part of the carriageway.</summary>
        public static float LaneOffset(MapSegment s, bool fwd)
        {
            float lo, hi; s.CarBand(out lo, out hi);
            if (s.CarFwd && s.CarBwd && !SingleLane(s)) { float mid = (lo + hi) / 2; return fwd ? (lo + mid) / 2 : (mid + hi) / 2; }
            return (lo + hi) / 2;
        }

        /// <summary>[UNITY CHANGE] A two-way street whose buildings leave no room for two cars side by side (WidthNotes): one
        /// shared lane down the middle, used by one direction at a time (cars wait at the end until oncoming cars have left it).</summary>
        public static bool SingleLane(MapSegment s)
        {
            if (!(s.CarFwd && s.CarBwd)) return false;
            float lo, hi; s.CarBand(out lo, out hi); return (hi - lo) / 2 < Width + 0.2f;
        }

        void Place(Car c)
        {
            float L = Polyline.Length(c.Seg.Points), d = c.Fwd ? c.S : L - c.S; Vector2 dir;
            var p = Polyline.At(c.Seg.Points, Math.Max(0, Math.Min(L, d)), out dir);
            // [UNITY CHANGE] heading along the chord from the rear to the front of the body, not the polyline piece under its
            // centre: at a bend the body turned all at once and its rear swung sideways (into a narrow walkway beside the road)
            Vector2 d0; var pr = Polyline.At(c.Seg.Points, Math.Max(0, Math.Min(L, d - c.Len / 2)), out d0); var pf = Polyline.At(c.Seg.Points, Math.Max(0, Math.Min(L, d + c.Len / 2)), out d0);
            var chord = pf - pr; if (chord.LengthSquared() > 1f && Vector2.Dot(chord, dir) > 0) dir = Vector2.Normalize(chord);
            c.Dir = c.Fwd ? dir : -dir;
            c.Pos = c.Bike ? p + Polyline.Left(c.Dir) * (c.Lat + c.Shift) : p + Polyline.Left(dir) * LaneOffset(c.Seg, c.Fwd) + Polyline.Left(c.Dir) * c.Shift;
        }

        /// <summary>Where the car's front stops before the junction at the end of its segment (distance from travel start).</summary>
        public float StopAt(Car c) => StopAt(c.Seg, c.Fwd, Polyline.Length(c.Seg.Points));
        float StopAt(MapSegment s, bool fwd, float L)
        {
            var sb = sim.PedNet.Setback[s.Id]; float back = fwd ? sb[1] : sb[0];
            float g = back > 0 ? back + WalkNetwork.CrossingWidth / 2 + 0.6f : 2f;   // stop line (drawn by MapRenderer) or 2 m (V6)
            return L - g;
        }

        /// <summary>The zebra zone at the travel start of a segment: [0, ExitZone] (0 = none).</summary>
        float ExitZone(MapSegment s, bool fwd) { var sb = sim.PedNet.Setback[s.Id]; float b = fwd ? sb[0] : sb[1]; return b > 0 ? b + WalkNetwork.CrossingWidth / 2 + 0.6f : 0; }

        /// <summary>A link too short to hold a car between its two zebras (twin signal nodes of one junction): a car stopped at
        /// its far stop line would sit on the zebra behind it, so it counts as part of the junction — enter it only when the far
        /// light lets you through, and never stop in it for a red.</summary>
        public bool InBox(Car c) => InBox(c.Seg, c.Fwd);
        bool InBox(MapSegment s, bool fwd) { float L = Polyline.Length(s.Points), ez = ExitZone(s, fwd); return ez > 0 && StopAt(s, fwd, L) - Length < ez + 0.2f; }

        /// <summary>Is q (an agent of radius r) in the path just ahead of a moving car, or against a car's body?</summary>
        public bool InPath(Vector2 q, float r)
        {
            foreach (var c in Cars)
            {
                if (BodyDist(c, q) < r + 0.3f) return true;
                var d = q - c.Pos; float f = Vector2.Dot(d, c.Dir), s = Math.Abs(Vector2.Dot(d, Polyline.Left(c.Dir)));
                if (c.V > 0.3f && f > 0 && f < c.Len / 2 + c.V * 2 + 2 && s < c.Wid / 2 + r + 0.3f) return true;
            }
            return false;
        }

        bool ZebraOccupied(Car c) => ZebraOccupied(c.EndNode, c.Seg.Id);
        bool ZebraOccupied(long n, string seg)
        {
            foreach (var a in AgentsNear(sim.Map.Nodes[n].P, 40)) if (a.HasRoute)
                {
                    // [UNITY CHANGE 2026-12-03] a robot lying on the zebra (overturned / broken down / being repaired) is not someone
                    // crossing: it is a fixed obstacle, which the in-path check stops for only if it lies in my lane (before, the car
                    // waited "for pedestrians on the zebra" for as long as the robot lay there — 1,128 s in the long session)
                    if (a is Robot ro && (ro.Tipped || ro.Fault != null || ro.Repair >= 0)) continue;
                    var e = a.Edge; if (e.Kind == EdgeKind.Crossing && e.Node == n && e.Seg == seg && a.Crossing) return true;   // a zebra lies within its setback (+ width) of the node
                }
            return false;
        }

        /// <summary>Any zebra (signalised ones too: turning cars cross them on green): false while a MOVING car heading across it
        /// is too close to stop before it (comfortable braking distance + reaction + 3 m). A car that has already stopped is no
        /// threat — it waits for whoever steps on. Cars yield to anyone already on the zebra.</summary>
        public bool SafeToStep(WalkEdge zebra)
        {
            Vector2 a = zebra.Pts[0], b = zebra.Pts[zebra.Pts.Count - 1], mid = (a + b) / 2; float half = Vector2.Distance(a, b) / 2;
            foreach (var c in Cars)
            {
                var ab = b - a; float t = Math.Max(0, Math.Min(1, Vector2.Dot(c.Pos - a, ab) / Math.Max(1e-6f, ab.LengthSquared())));
                // a car body on the zebra — unless it has stopped there to give way to people ([UNITY CHANGE 2026-12-03]: it waits for
                // them and they waited for it, 373 s; now they step on and walk round its nose, which the car keeps waiting for)
                if (BodyDist(c, a + ab * t) < WalkNetwork.CrossingWidth / 2 + 0.3f && !(c.V < 0.05f && c.Wait != null && c.Wait.StartsWith("giving way"))) return false;
                if (c.V < 0.5f) continue;
                if (c.Next != null && c.Next.Id == zebra.Seg && c.EndNode == zebra.Node)
                { float toLine = StopAt(c) - (c.S + c.Len / 2); if (toLine < c.V * c.V / (2 * 6f) + c.V * 0.5f + 3) return false; continue; }
                var d = mid - c.Pos; float f = Vector2.Dot(d, c.Dir) - c.Len / 2, lat = Math.Abs(Vector2.Dot(d, Polyline.Left(c.Dir)));
                if (lat < half + 1 && f > -WalkNetwork.CrossingWidth && f < c.V * c.V / (2 * 6f) + c.V * 0.5f + 3) return false;
            }
            return true;
        }

        /// <summary>Nearest point of a car's body (a Length × Width rectangle, as drawn) to q.</summary>
        public static Vector2 Nearest(Car c, Vector2 q)
        {
            var d = q - c.Pos; var n = Polyline.Left(c.Dir);
            float f = Math.Max(-c.Len / 2, Math.Min(c.Len / 2, Vector2.Dot(d, c.Dir))), s = Math.Max(-c.Wid / 2, Math.Min(c.Wid / 2, Vector2.Dot(d, n)));
            return c.Pos + c.Dir * f + n * s;
        }
        public static float BodyDist(Car c, Vector2 q) => Vector2.Distance(q, Nearest(c, q));

        /// <summary>A car whose body the step from → to would enter (getting closer), or null.</summary>
        public Car Into(Vector2 from, Vector2 to, float r)
        {
            Near(to, r + Length / 2 + Width + 0.5f, carBuf);
            foreach (var c in carBuf) { float d = BodyDist(c, to); if (d < r && d < BodyDist(c, from)) return c; }
            return null;
        }

        // [UNITY CHANGE] spatial grids: cars by 6 m cell (built at the start of each tick, before anyone moves), people from the
        // simulation's grid. Cars move after people and robots within a tick, so the car cells are exact while they step.
        readonly SpatialGrid<Car> grid = new SpatialGrid<Car>(6f, c => c.Pos);
        readonly List<Car> carBuf = new List<Car>();
        readonly List<Pedestrian> pedBuf = new List<Pedestrian>();
        readonly List<Agent> agentBuf = new List<Agent>();
        bool gridBuilt;
        public void BuildGrid() { grid.Build(Cars); gridBuilt = true; }
        /// <summary>Cars whose centre may lie within r of p (superset; callers test exact distances).</summary>
        public void Near(Vector2 p, float r, List<Car> into)
        {
            if (!gridBuilt) { into.Clear(); into.AddRange(Cars); return; }
            grid.Query(p, r + 0.5f, into);
        }
        /// <summary>People and robots whose centre may lie within r of p (superset).</summary>
        List<Agent> AgentsNear(Vector2 p, float r)
        {
            agentBuf.Clear(); sim.PedGrid.Query(p, r + 0.5f, pedBuf);
            foreach (var q in pedBuf) agentBuf.Add(q); foreach (var q in sim.Robots) agentBuf.Add(q);
            return agentBuf;
        }

        /// <summary>Nothing within 1 m behind the car's body (cars, people, robots).</summary>
        /// <summary>[UNITY CHANGE] In a two-car standoff c gives way to o: a car already on the street both are entering never
        /// does; otherwise the one further from the end of its street (ties: the higher id).</summary>
        static bool YieldsTo(Car c, Car o)
        {
            if (c.Seg == o.Next) return false; if (o.Seg == c.Next) return true;
            float cr = Polyline.Length(c.Seg.Points) - c.S, orr = Polyline.Length(o.Seg.Points) - o.S;
            return cr > orr + 0.01f || Math.Abs(cr - orr) <= 0.01f && c.Id > o.Id;
        }

        public bool CanBack(Car c) => c.Backed < 5 && c.S > 0.5f && ClearBehind(c);
        bool ClearBehind(Car c)
        {
            foreach (var o in Cars) { if (o == c) continue; var d = o.Pos - c.Pos; float f = Vector2.Dot(d, c.Dir); if (f < 0 && f > -((c.Len + o.Len) / 2 + 1.2f) && Math.Abs(Vector2.Dot(d, Polyline.Left(c.Dir))) < (c.Wid + o.Wid) / 2) return false; }
            foreach (var a in AgentsNear(c.Pos, c.Len + 3)) { var d = a.Pos - c.Pos; float f = Vector2.Dot(d, c.Dir); if (f < -c.Len / 2 + 0.2f && f > -(c.Len / 2 + a.Radius + 1f) && Math.Abs(Vector2.Dot(d, Polyline.Left(c.Dir))) < c.Wid / 2 + a.Radius + 0.3f) return false; }
            return true;
        }


        void ChooseNext(Car c)
        {
            if (c.Bike) { ChooseNextBike(c); return; }
            c.Next = null; long node = c.EndNode; if (Outside(node)) return;
            var opts = new List<(MapSegment s, long to)>(); List<(MapSegment seg, long to)> outs;
            if (sim.CarGraph.Out.TryGetValue(node, out outs))
                foreach (var o in outs)
                {
                    if (o.seg == c.Seg || !Drivable(o.seg)) continue;
                    if (sim.CarGraph.Forbidden(c.Seg.OsmWay, node, o.seg.OsmWay)) { TurnsRefused++; continue; }
                    opts.Add(o);
                }
            if (opts.Count == 0) return;
            var pick = opts[sim.Rng.Next(opts.Count)]; c.Next = pick.s; c.NextFwd = pick.s.A == node;
        }

        /// <summary>[UNITY CHANGE] Another car is crossing the junction at my end node (front past its stop line, or rear not yet
        /// clear of the node on its way out), or reaches it before me: wait at the line so paths never cross inside the box.</summary>
        Car JunctionBusy(Car c)
        {
            float myRem = Polyline.Length(c.Seg.Points) - c.S;
            var b = BusyAt(c, c.EndNode, myRem, c.Next, c.NextFwd); if (b != null) return b;
            if (c.Next != null) { float ln = Polyline.Length(c.Next.Points); if (ln < ShortLink) b = BusyAt(c, c.NextFwd ? c.Next.B : c.Next.A, myRem + ln, null, false); }   // a short link inside one junction: look one node further
            return b;
        }
        const float ShortLink = 15;   // [ASSUMPTION] m: OSM pieces this short belong to one junction box

        /// <summary>Distance from o's centre to node n along its route (its own end node, or the end of a short next link).</summary>
        static float RemTo(Car o, long n)
        {
            float r = Polyline.Length(o.Seg.Points) - o.S; if (o.EndNode == n) return r;
            if (o.Next != null && (o.NextFwd ? o.Next.B : o.Next.A) == n) { float ln = Polyline.Length(o.Next.Points); if (ln < ShortLink) return r + ln; }
            return float.PositiveInfinity;
        }

        Car BusyAt(Car c, long n, float myRem, MapSegment myNext, bool myNextFwd)
        {
            foreach (var o in Cars)
            {
                if (o == c || (o.Seg == c.Seg && o.Fwd == c.Fwd) || (c.Next != null && o.Seg == c.Next && o.Fwd == c.NextFwd)) continue;   // ahead in my lane: car-following handles it
                if (myNext != null && o.Next == myNext && o.NextFwd == myNextFwd && o.EndNode == n)
                {   // merging into the same street from another arm: car-following cannot see it until both are in the street, so the one
                    // that gets there later gives way ([UNITY CHANGE 2026-12-03]: two cars merging through a 3 m link overlapped)
                    float mRem = RemTo(o, n);
                    if (o.V > 0.5f && mRem < 10 + 2 * o.V && mRem / Math.Max(o.V, 2f) < myRem / Math.Max(c.V, 2f) - 0.01f) return o;
                    continue;
                }
                if (o.EndNode == n && o.S + o.Len / 2 > StopAt(o) + 0.1f && o.V > 0.1f) return o;   // inside the box
                float oRem = RemTo(o, n);
                if (o.V > 0.5f && oRem < 12 + 3 * o.V && o.Wait == null && oRem / Math.Max(o.V, 2f) < myRem / Math.Max(c.V, 2f) - 0.01f) return o;   // gets there first
                if ((o.Fwd ? o.Seg.A : o.Seg.B) == n && o.S - o.Len / 2 < 1.5f && o.V > 0.1f) return o;   // just leaving: rear still in the box
            }
            return null;
        }

        /// <summary>Don't block the box: room for my whole car beyond the exit zebra of the street I am turning into?</summary>
        bool RoomAfter(Car c)
        {
            if (c.Next == null) return true;
            float need = ExitZone(c.Next, c.NextFwd) + c.Len + 1;
            foreach (var o in Cars) if (o != c && o.Seg == c.Next && o.Fwd == c.NextFwd && o.S - o.Len / 2 < need) return false;
            foreach (var o in Cars) if (o != c && o.Next == c.Next && o.NextFwd == c.NextFwd && o.Seg != c.Next && o.S + o.Len / 2 > StopAt(o) + 0.1f) return false;   // another car already in the junction heading there
            if (SingleLane(c.Next))
            {   // one lane for both directions: wait while an oncoming car is on it or about to enter it first
                float myRem = Polyline.Length(c.Seg.Points) - c.S;
                foreach (var o in Cars)
                {
                    if (o == c) continue;
                    if (o.Seg == c.Next && o.Fwd != c.NextFwd) return false;
                    if (o.Next == c.Next && o.NextFwd != c.NextFwd && o.Seg != c.Next)
                    { float oRem = Polyline.Length(o.Seg.Points) - o.S; if (o.S + Length / 2 > StopAt(o) + 0.1f || oRem < 10 && (oRem < myRem - 0.01f || Math.Abs(oRem - myRem) <= 0.01f && o.Id < c.Id)) return false; }
                }
            }
            return true;
        }

        public void Tick(double dtd)
        {
            float dt = (float)dtd; var cfg = sim.Cfg;
            foreach (var c in Cars) Step(c, dt);
            Cars.RemoveAll(c => c.Gone);
            spawnT += dtd;
            CarCount = Count(false); BikeCount = Count(true);
            if (CarCount < cfg.Cars && spawnT > cfg.CarEvery) { spawnT = 0; Spawn(true); }   // new cars arrive at the edges
            bikeSpawnT += dtd;
            if (BikeCount < Math.Min(cfg.Bikes, cfg.BikeLimit) && bikeSpawnT > cfg.BikeEvery) { bikeSpawnT = 0; SpawnBike(true); }   // [UNITY CHANGE 2026-12-05] bicycles too
        }

        public static float MaxSpeed(MapSegment s) { switch (s.Highway) { case "secondary": return 9; case "tertiary": return 7; case "unclassified": return 6; case "residential": return 5; default: return 3; } }   // [V6] m/s

        void Step(Car c, float dt)
        {
            float gap = float.PositiveInfinity; c.Wait = null; Car lead = null, busy = null; bool oncoming = false, nearPeople = false;
            float L = Polyline.Length(c.Seg.Points);
            if (c.Bike)
            {   // [UNITY CHANGE 2026-12-05] ease into / out of the lane, always inside this street's carriageway (a turn into a narrower street pulls it in at once)
                c.Lat = Motion.Toward(c.Lat, BikeTarget(c, c.Seg, c.Fwd), 1.1f * dt);
                float hw = (float)c.Seg.CarriagewayW / 2 - c.Wid / 2 - 0.1f, off = (float)c.Seg.CarOffset * (c.Fwd ? 1 : -1);
                c.Lat = Math.Max(off - hw, Math.Min(off + hw, c.Lat));
            }
            // car-following: cars ahead in my lane going my way
            foreach (var o in Cars)
            {
                if (o == c) continue; var d = o.Pos - c.Pos; float f = Vector2.Dot(d, c.Dir);
                if (f > 0 && f < 25 && Math.Abs(Vector2.Dot(d, Polyline.Left(c.Dir))) < (c.Bike || o.Bike ? (c.Wid + o.Wid) / 2 + 0.25f : 1.2f) && Vector2.Dot(o.Dir, c.Dir) > 0.5f && f - (c.Len + o.Len) / 2 - 0.3f < gap) { gap = f - (c.Len + o.Len) / 2 - 0.3f; lead = o; }
                else if (f > 0 && f < 25 && Vector2.Dot(o.Dir, c.Dir) < -0.5f && Math.Abs(Vector2.Dot(d, Polyline.Left(c.Dir)) - c.Shift) < (c.Wid + o.Wid) / 2 + 0.2f) { oncoming = true; if (f - (c.Len + o.Len) / 2 - 1f < gap && Math.Abs(c.Shift) <= Math.Abs(o.Shift)) { gap = f - (c.Len + o.Len) / 2 - 1f; lead = o; } }   // [UNITY CHANGE] an oncoming car that moved over into my lane: the one still in its own lane waits
            }
            if (c.Next != null && L - c.S < Math.Max(20, c.V * c.V / 8 + 10))
            {   // [UNITY CHANGE] merging into the street ahead: measure along the path across the joint (a car that has just
                // entered it, or one from another street about to enter it first) — wider streets put the lanes further apart, so
                // the straight-line look-ahead above can miss a car joining from the side until the bodies already touch
                float myRem = L - c.S;
                foreach (var o in Cars)
                {
                    if (o == c) continue; float g = float.PositiveInfinity;
                    if (o.Seg == c.Next && o.Fwd == c.NextFwd && o.S < c.Len + o.Len + 2) g = myRem + o.S - (c.Len + o.Len) / 2 - 0.3f;
                    else if (o.Seg != c.Seg && o.Next == c.Next && o.NextFwd == c.NextFwd && (o.Wait == null || !o.Wait.StartsWith("red")))
                    {   // it reaches the joint first (sooner in time; ties by id): let it in
                        float oRem = Polyline.Length(o.Seg.Points) - o.S, oT = oRem / Math.Max(o.V, 2f), myT = myRem / Math.Max(c.V, 2f);
                        if (oRem < 12 && (oT < myT - 0.01f || Math.Abs(oT - myT) <= 0.01f && o.Id < c.Id)) g = myRem - c.Len / 2 - 2f;
                    }
                    if (g < gap) { gap = g; lead = o; }
                }
            }
            {   // [UNITY CHANGE] last line of defence: never drive the front of my car into another car's body, whatever lane or
                // street it is on (roads that meet at the map edge, odd junction geometry). Oncoming cars are handled above.
                float look = c.V * c.V / (2 * 12f) + c.V * 0.3f + 2f; float L0 = L;
                foreach (var o in Cars)
                {
                    if (o == c || Vector2.DistanceSquared(o.Pos, c.Pos) > (look + (c.Len + o.Len)) * (look + (c.Len + o.Len)) || Vector2.Dot(o.Dir, c.Dir) < -0.5f && !o.Bike && !c.Bike) continue;   // a bicycle in my path counts from any angle (lanes at skewed junctions)
                    for (float k = 0; k <= look && k < gap; k += 0.5f)
                    {
                        float fs = c.S + c.Len / 2 + k; Vector2 sd;
                        float along = c.Fwd ? fs : L0 - fs; var q = Polyline.At(c.Seg.Points, Math.Max(0, Math.Min(L0, along)), out sd);
                        var dir = c.Fwd ? sd : -sd; float over = fs - L0;
                        if (over > 0 && c.Next != null)
                        {   // [UNITY CHANGE] past the segment end: along the street I turn into (straight on made a car turning across
                            // the junction "see" a car merging from the other side into the same street, and each waited for the other)
                            float Ln = Polyline.Length(c.Next.Points), an = c.NextFwd ? Math.Min(Ln, over) : Math.Max(0, Ln - over); Vector2 nd;
                            q = Polyline.At(c.Next.Points, an, out nd); dir = c.NextFwd ? nd : -nd;
                            q += c.Bike ? Polyline.Left(dir) * BikeTarget(c, c.Next, c.NextFwd) : Polyline.Left(nd) * LaneOffset(c.Next, c.NextFwd);
                        }
                        else { if (over > 0) q += dir * over;   // no next street (map edge): straight on
                            q += c.Bike ? Polyline.Left(dir) * (c.Lat + c.Shift) : Polyline.Left(sd) * LaneOffset(c.Seg, c.Fwd) + Polyline.Left(dir) * c.Shift; }
                        var lw = Polyline.Left(dir) * (c.Wid / 2);
                        if (BodyDist(o, q) < 0.15f || BodyDist(o, q + lw) < 0.1f || BodyDist(o, q - lw) < 0.1f)
                        { if (BodyDist(c, o.Pos) > 0.05f && k - 0.3f < gap) { gap = k - 0.3f; lead = o; } break; }
                    }
                }
            }
            if (c.Bike && c.Next != null)
            {   // [UNITY CHANGE 2026-12-05] the point where my line enters the cross street: hold short of it while a car is in that
                // part of the junction or will be within ~3 s (bikes give way to cars across their line; people are handled below)
                float entry = BikeEntry(c), toEntry = entry - (c.S + c.Len / 2);
                if (toEntry > -0.3f && toEntry < 18)
                {
                    Vector2 sd; var P = Polyline.At(c.Seg.Points, c.Fwd ? Math.Min(L, entry + 1.5f) : L - Math.Min(L, entry + 1.5f), out sd); P += Polyline.Left(c.Fwd ? sd : -sd) * c.Lat;
                    foreach (var o in Cars)
                    {
                        if (o.Bike || Vector2.DistanceSquared(o.Pos, P) > 40 * 40) continue;
                        bool conflict = BodyDist(o, P) < 2.5f;
                        for (float t = 0.5f; !conflict && o.V > 0.5f && t <= 3f; t += 0.5f) conflict = BodyDist(o, P - o.Dir * o.V * t) < 2.5f;
                        if (conflict && toEntry - 0.3f < gap) { gap = Math.Max(0, toEntry - 0.3f); lead = o; }
                    }
                }
            }
            if (c.Bike && L - c.S < 18)
            {   // [UNITY CHANGE 2026-12-05] a bicycle near a junction gives way to a car crossing or turning across its line in the next
                // ~1.5 s (bike lanes at the kerb cross the path of cars turning into side streets at skewed junctions)
                foreach (var o in Cars)
                {
                    if (o.Bike || Vector2.DistanceSquared(o.Pos, c.Pos) > 30 * 30 || Vector2.Dot(o.Dir, c.Dir) > 0.97f && Math.Abs(Vector2.Dot(o.Pos - c.Pos, Polyline.Left(c.Dir))) > 1.5f) continue;
                    for (float t = 0; t <= 1.5f; t += 0.25f)
                    {
                        if (t > 0 && o.V < 0.5f) break;
                        var shiftO = o.Dir * o.V * t; bool hitP = false;
                        for (float k = 0; k <= 7; k += 0.5f)
                        {
                            var q = c.Pos + c.Dir * (c.Len / 2 + k);
                            if (BodyDist(o, q - shiftO) < c.Wid / 2 + 0.4f) { float g2 = k - 0.6f; if (g2 < gap && BodyDist(c, o.Pos) > 0.05f) { gap = g2; lead = o; } hitP = true; break; }
                        }
                        if (hitP) break;
                    }
                }
            }
            c.Lead = gap < 1 ? lead : null;
            if (gap < 1) c.Wait = "queue behind car " + lead.Id + " (" + lead.Seg.Id + ", " + (lead.Wait ?? "moving") + ")";
            float front = c.S + c.Len / 2, stop = StopAt(c), toLine = stop - front;
            // never come to a stop on the zebra before the junction: if the queue would leave my body on it, stop at the line
            if (!float.IsPositiveInfinity(gap) && toLine >= -0.05f && front + Math.Max(0, gap) > stop && front + Math.Max(0, gap) - c.Len < L && toLine < gap) { gap = toLine; c.Wait = "keeping the zebra clear behind car " + lead.Id + " (" + lead.Seg.Id + ", " + (lead.Wait ?? "moving") + ")"; }
            // people first: anyone in my path — on my own street, or on a zebra / in the road beyond its end (not people on the far kerb)
            float ahead = Math.Min(20, L - c.S + 1);
            // room to move sideways inside the car part of the carriageway (car frame: + = my left)
            float blo, bhi; c.Seg.CarBand(out blo, out bhi); if (!c.Fwd) { float t = blo; blo = -bhi; bhi = -t; }
            float centre = (c.Fwd ? 1 : -1) * LaneOffset(c.Seg, c.Fwd), minShift = blo + c.Wid / 2 + 0.1f - centre, maxShift = bhi - c.Wid / 2 - 0.1f - centre;
            if (c.Bike)
            {   // a bicycle keeps its line (lane / kerb side) and only edges over inside the carriageway to pass someone at the road edge
                float off = (float)c.Seg.CarOffset * (c.Fwd ? 1 : -1), hw = (float)c.Seg.CarriagewayW / 2 - c.Wid / 2 - 0.1f;
                minShift = Math.Min(0, off - hw - c.Lat); maxShift = Math.Max(0, off + hw - c.Lat);
            }
            float wantShift = 0; bool creep = false; Agent giveTo = null;
            foreach (var a in AgentsNear(c.Pos, 30))   // reach ≤ ~25 m ahead, a few metres to the side
            {
                var d = a.Pos - c.Pos; float f = Vector2.Dot(d, c.Dir), lat = Vector2.Dot(d, Polyline.Left(c.Dir)) + c.Shift;   // lat relative to my lane centre
                bool inRoad = a.HasRoute && a.Edge.Kind == EdgeKind.Crossing;   // on a zebra, or waiting at its start (which can lie in the road where buildings squeeze the sidewalk)
                float latLimit = c.Wid / 2 + a.Radius + (inRoad && a.Crossing ? 2.5f : 0.4f);   // someone walking across will reach my lane: keep a wider watch
                float reach = inRoad ? 20 : ahead;
                if (Math.Abs(lat - c.Shift) < c.Wid / 2 + a.Radius + 0.2f) reach = Math.Max(reach, c.Len / 2 + c.V * c.V / (2 * 12f) + c.V * 0.3f + 2.5f);   // right in front of me, even past the segment end
                if (!(f > -c.Len / 2 && f < reach)) continue;
                if (c.Bike && f > 0 && f < 12 && Math.Abs(lat) < 3f) nearPeople = true;   // people close beside the line ahead: ride slowly past
                if (!inRoad && Math.Abs(lat) < latLimit + 1.5f)
                {   // someone walking at the road edge: pass with 0.4 m clearance if the carriageway leaves room
                    float need = lat >= 0 ? lat - latLimit : lat + latLimit;
                    if (need >= minShift && need <= maxShift)
                    {
                        if (Math.Abs(lat) < latLimit && Math.Abs(need) > Math.Abs(wantShift)) wantShift = need;
                        if (Math.Abs(lat - c.Shift) >= latLimit) continue;   // already clear at my current shift; otherwise hold back until moved over
                    }
                }
                // someone standing beside me waiting for ME (at the road edge, or on a zebra my body blocks): creep past at walking pace if my body clears them
                // by 0.1 m — otherwise we would wait for each other for ever
                if (a.StillT > 3 && c.V < 1.01f && Math.Abs(lat - c.Shift) >= c.Wid / 2 + a.Radius + 0.1f) { creep = true; continue; }
                if (Math.Abs(lat - c.Shift) < latLimit)
                { float g2 = f - c.Len / 2 - a.Radius - 1.0f; if (g2 < gap) { gap = g2; giveTo = a; c.Wait = "giving way to " + (a is Robot ? "a robot" : "a pedestrian"); } }
            }
            {   // move over only if that does not slide the body towards someone already within reach of it (a stopped car must never side-swipe a waiting person)
                if (oncoming && Math.Abs(wantShift) > Math.Abs(c.Shift) - 1e-3f) wantShift = 0;   // [UNITY CHANGE] oncoming car: back into my own lane
                float ns = Motion.Toward(c.Shift, Math.Max(minShift, Math.Min(maxShift, wantShift)), 1.2f * dt);
                if (ns != c.Shift)
                {
                    var moved = new Car { Pos = c.Pos + Polyline.Left(c.Dir) * (ns - c.Shift), Dir = c.Dir, Len = c.Len, Wid = c.Wid }; bool ok = true;
                    foreach (var a in AgentsNear(moved.Pos, c.Len / 2 + c.Wid + 1)) { float d1 = BodyDist(moved, a.Pos); if (d1 < a.Radius + 0.3f && d1 < BodyDist(c, a.Pos)) { ok = false; break; } }
                    if (ok && Math.Abs(ns) > Math.Abs(c.Shift))   // [UNITY CHANGE] never slide over towards another car (oncoming lane included)
                        foreach (var o in Cars) { if (o == c) continue; var d = o.Pos - moved.Pos; float f = Vector2.Dot(d, c.Dir), l = Vector2.Dot(d, Polyline.Left(c.Dir)); if (Math.Abs(f) < (c.Len + o.Len) / 2 + 0.5f + (Vector2.Dot(o.Dir, c.Dir) < 0 ? o.V * 1.5f : 0) && Math.Abs(l) < (c.Wid + o.Wid) / 2 + 0.3f && Math.Abs(l) < Math.Abs(Vector2.Dot(o.Pos - c.Pos, Polyline.Left(c.Dir)))) { ok = false; break; } }
                    if (ok) c.Shift = ns;
                }
            }
            if (Math.Abs(c.Shift - wantShift) > 0.05f && Math.Abs(wantShift) > 0) c.V = Math.Min(c.V, 1.5f);   // ease past while moving over
            // stop line before the junction zebra: signal / someone on the zebra across my arm / no room beyond the junction
            if (toLine > -0.3f && toLine < 30)
            {
                if (c.Next == null && !Outside(c.EndNode)) ChooseNext(c);
                // amber: stop if it can stop comfortably; red: stop unless it can no longer stop at all (a car that just turned into the
                // 10 m link between two signal nodes of one junction is already committed and clears it)
                var light = sim.Signals.CarLight(c.EndNode, c.Seg.Id, sim.Time);
                bool canStop = toLine >= c.V * c.V / (2 * 12f) - 0.05f;
                bool red = (light == SignalLight.Red && canStop) || (light == SignalLight.Amber && toLine > c.V * c.V / (2 * 6f));
                if (InBox(c)) red = false;   // part of the junction: committed (the entry check below kept it out on red)
                bool farRed = false;
                if (c.Next != null && InBox(c.Next, c.NextFwd)) { var nend = c.NextFwd ? c.Next.B : c.Next.A; farRed = sim.Signals.CarLight(nend, c.Next.Id, sim.Time) != SignalLight.Green; }
                if (red && toLine < gap) { gap = toLine; c.Wait = "red light"; }
                else if (canStop && farRed && toLine < gap) { gap = toLine; c.Wait = "red light on the far side of the junction"; }
                else if (ZebraOccupied(c) && toLine < gap) { gap = toLine; c.Wait = "pedestrians on the zebra"; }
                else if (canStop && c.Next != null && ZebraOccupied(c.EndNode, c.Next.Id) && toLine < gap) { gap = toLine; c.Wait = "pedestrians on the zebra I turn across"; }
                else if (canStop && !RoomAfter(c) && toLine < gap) { gap = toLine; c.Wait = "junction ahead blocked"; }
                else if (canStop && toLine < 12 && toLine < gap && (busy = JunctionBusy(c)) != null) { gap = toLine; c.Wait = "junction occupied by car " + busy.Id + " (" + (busy.Wait ?? "moving") + ")"; }
            }
            if (c.YieldCar != null)
            {   // [UNITY CHANGE] committed to letting a car through (two-car standoff below): stay back until it has left its street
                var o = c.YieldCar;
                if (o.Gone || o.Seg != c.YieldSeg || sim.Time - c.YieldT > 30) c.YieldCar = null;
                else
                {
                    c.V = 0; c.Wait = "backing up to let car " + o.Id + " through";
                    if (o.V < 0.2f && CanBack(c)) { float b = 0.6f * dt; c.S -= b; c.Backed += b; }
                    Place(c); return;
                }
            }
            // [UNITY CHANGE 2026-12-02] tie-breaker: stopped for someone who is in turn waiting for THIS car (its nose ended up on their
            // zebra path, e.g. after creeping past them) — back up slowly, at most 3 m, if nothing is behind, so they can go on
            if (giveTo != null && c.V < 0.05f && gap < 0.5f && giveTo.Status != null && giveTo.Status.StartsWith("WAITING: CAR") && BodyDist(c, giveTo.Pos) < giveTo.Radius + 1.2f)
            {
                c.BackT += dt;
                if (c.BackT > 2 && c.Backed < 3 && c.S > 0.5f && ClearBehind(c))
                { float b = 0.6f * dt; c.S -= b; c.Backed += b; c.Wait = "backing up for " + (giveTo is Robot ? "a robot" : "a pedestrian") + " waiting for it"; Place(c); return; }
                // [UNITY CHANGE 2026-12-03] a car that has just entered at the map edge cannot back up on the map (it would sit there,
                // and the robot / person waiting for it with it, for ever — 1,145 s in the long session): it turns away off the map
                if (c.BackT > 4 && c.S < c.Len && Outside(c.Fwd ? c.Seg.A : c.Seg.B)) { c.Gone = true; Left++; TurnedAway++; return; }
            }
            // [UNITY CHANGE] two cars each queueing behind the other (both inside one junction, paths crossing): the one further
            // from its street end (or the other, if that one is boxed in) backs up slowly, at most 5 m, if nothing is behind it; the other one then drives through
            else if (lead != null && lead.Lead == c && c.Lead == lead && c.V < 0.05f && lead.V < 0.2f && (YieldsTo(c, lead) ? CanBack(c) || !CanBack(lead) : !CanBack(lead) && CanBack(c)))
            {   // (when the one that should give way is boxed in from behind, the other backs up instead)
                c.BackT += dt;
                if (c.BackT > 2 && CanBack(c))
                { c.YieldCar = lead; c.YieldSeg = lead.Seg; c.YieldT = sim.Time; float b = 0.6f * dt; c.S -= b; c.Backed += b; c.Wait = "backing up to let car " + lead.Id + " through"; Place(c); return; }
            }
            else { c.BackT = 0; if (c.V > 0.5f) c.Backed = 0; }
            float vmax = MaxSpeed(c.Seg);
            if (c.Bike)
            {   // [UNITY CHANGE 2026-12-05] a little faster than cars on the open street; slower towards junctions and beside people
                vmax = Math.Min((float)sim.Cfg.BikeMaxSpeed, vmax * (float)sim.Cfg.BikeSpeedFactor);
                if (toLine < 14) vmax = Math.Min(vmax, 3.5f + Math.Max(0, toLine) * 0.45f);
                if (nearPeople) vmax = Math.Min(vmax, 3.5f);
            }
            float want = gap < 0.5f ? 0 : Math.Min(vmax, Math.Max(0, gap - 0.5f) * 1.1f);
            if (creep) want = Math.Min(want, 1f);
            float up = c.Bike ? 2.2f : 3f, brake = c.Bike ? 8f : 12f;   // bicycles: gentler start, firm braking
            c.V += Math.Max(-brake * dt, Math.Min(up * dt, want - c.V)); if (c.V < 0) c.V = 0;   // [V6] smooth approach (3 m/s² up, 12 m/s² braking)
            if (c.Bike)
            {   // held on the same street (not by a red light) for 20 s: plan around the street it is waiting to enter
                bool held = c.V < 0.1f && c.Wait != null && !c.Wait.StartsWith("red");
                c.HeldT = held ? c.HeldT + dt : 0; if (c.HeldT > c.MaxHeld) c.MaxHeld = c.HeldT;
                if (c.HeldT > 20 && c.Next != null && toLine > 0.5f && PlanBike(c, c.Dest, c.Next) && c.Route.Count > 1) { BikeReplans++; c.Replans++; c.Next = null; c.HeldT = 0; }
            }
            c.S += c.V * dt;
            if (c.S >= L)
            {
                long node = c.EndNode;
                if (Outside(node)) { c.Gone = true; if (c.Bike) BikesLeft++; else Left++; return; }   // drove out of the mapped area
                if (c.Next == null) ChooseNext(c);
                if (c.Next == null) { c.Gone = true; if (c.Bike) BikesLost++; else Left++; return; }   // dead end / every turn forbidden: leaves rather than teleporting
                c.S -= L; c.Seg = c.Next; c.Fwd = c.NextFwd; c.Next = null;
                if (c.Bike && c.Route != null && c.RouteAt + 1 < c.Route.Count && c.Route[c.RouteAt + 1].seg == c.Seg && c.Route[c.RouteAt + 1].fwd == c.Fwd) c.RouteAt++;
            }
            Place(c);
        }
    }
}
