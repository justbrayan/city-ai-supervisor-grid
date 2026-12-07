// Spawns pedestrians at valid places on the foot network and gives each an independent destination (a sidewalk spot in
// front of a real building or at the edge of the slice). People never spawn on top of anyone.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using STP.Core.Map;
using STP.Core.Nav;

namespace STP.Core.Sim
{
    public sealed class PeopleManager
    {
        readonly Simulation sim;
        readonly List<WalkNetwork.Spot> spots = new List<WalkNetwork.Spot>();   // building fronts on the foot network
        int nextId = 1;

        public PeopleManager(Simulation sim)
        {
            this.sim = sim;
            foreach (var b in sim.Map.Buildings)
            {
                var s = sim.PedNet.Nearest(b.Centroid);
                if (s.Edge >= 0 && Vector2.Distance(sim.PedNet.PointAt(s), b.Centroid) < 60) spots.Add(s);
            }
            foreach (var e in sim.PedNet.Edges) if (e.Kind == EdgeKind.Along) spots.Add(new WalkNetwork.Spot { Edge = e.Id, At = e.Length * 0.5f });
            // [UNITY CHANGE] where new people appear: spread over the whole map. Candidate spots every 3 m along every walkway
            // (never inside a building, never on a carriageway), grouped into CellSize cells; a spawn picks a random cell first and
            // then a random spot in it (jittered along the walkway), so people are not bunched in front of busy buildings and not
            // laid out on a grid.
            var byCell = new Dictionary<long, List<WalkNetwork.Spot>>();
            foreach (var e in sim.PedNet.Edges)
            {
                if (e.Kind != EdgeKind.Along || (e.Twin >= 0 && e.Twin < e.Id)) continue;
                MapSegment g; sim.Map.Segments.TryGetValue(e.Seg, out g);
                for (float t = 1.5f; t < e.Length - 1f; t += 3f)
                {
                    var sp = new WalkNetwork.Spot { Edge = e.Id, At = t }; var q = sim.PedNet.PointAt(sp);
                    if (g != null && g.IsRoad && !g.Shared && g.CarLateral(q) < g.CarriagewayW / 2 + 0.3) continue;   // a walkway inside the carriageway (no sidewalk there)
                    if (sim.InBuilding(q)) continue;
                    long k = ((long)(int)Math.Floor(q.X / CellSize) << 32) ^ (uint)(int)Math.Floor(q.Y / CellSize);
                    List<WalkNetwork.Spot> l; if (!byCell.TryGetValue(k, out l)) byCell[k] = l = new List<WalkNetwork.Spot>(); l.Add(sp);
                }
            }
            cells.AddRange(byCell.Values);
            // [UNITY CHANGE] exits: walkway ends at the edge of the playable square (people walk off the map there and others walk in)
            var sq = sim.Map.Square;
            if (sq != null)
                foreach (var e in sim.PedNet.Edges)
                {
                    if (e.Kind != EdgeKind.Along || e.Length < 3) continue;
                    foreach (float at in new[] { 0.5f, e.Length - 0.5f })
                    {
                        var sp = new WalkNetwork.Spot { Edge = e.Id, At = at }; var q = sim.PedNet.PointAt(sp);
                        float edge = Math.Min(Math.Min(q.X - sq.Min.X, sq.Max.X - q.X), Math.Min(q.Y - sq.Min.Y, sq.Max.Y - q.Y));
                        if (edge < ExitBand && !sim.InBuilding(q)) exits.Add(sp);
                    }
                }
        }
        /// <summary>[UNITY CHANGE] Walkway ends within this distance (m) of the playable square's edge are exits.</summary>
        public const float ExitBand = 4f;
        /// <summary>[UNITY CHANGE] Share of new trips that leave the map through an exit.</summary>
        public const double ExitShare = 0.12;
        /// <summary>[UNITY CHANGE] No real progress (4 m) for this long without a valid reason (signal, crowd) = stuck.</summary>
        public const double StuckAfter = 20; public const float StuckMove = 4;
        readonly List<WalkNetwork.Spot> exits = new List<WalkNetwork.Spot>();
        public int Exits => exits.Count;
        public int Exited, Entered, StuckFixes, StuckRemoved; int owed;
        /// <summary>[UNITY CHANGE] Side of the spawn cells (m): one random cell per new person spreads people over the map.</summary>
        public const float CellSize = 40f;
        /// <summary>[UNITY CHANGE] Nobody appears closer than this to another person (centre to centre, m).</summary>
        public const float SpawnGap = 1.2f;
        readonly List<List<WalkNetwork.Spot>> cells = new List<List<WalkNetwork.Spot>>();
        // people placed since the neighbour grid was last rebuilt (Simulation.PedGridBuilds), so a burst of spawns keeps its spacing
        readonly Dictionary<long, List<Vector2>> fresh = new Dictionary<long, List<Vector2>>(); int freshStamp = -1;
        readonly List<Pedestrian> nearBuf = new List<Pedestrian>(); readonly List<Car> carBuf = new List<Car>();
        static long FreshKey(int x, int y) => ((long)x << 32) ^ (uint)y;

        /// <summary>No person, robot or car within the spawn gap of p.</summary>
        bool Free(Vector2 p)
        {
            if (freshStamp != sim.PedGridBuilds) { fresh.Clear(); freshStamp = sim.PedGridBuilds; }
            int cx = (int)Math.Floor(p.X / 2), cy = (int)Math.Floor(p.Y / 2);
            for (int x = cx - 1; x <= cx + 1; x++) for (int y = cy - 1; y <= cy + 1; y++) { List<Vector2> l; if (fresh.TryGetValue(FreshKey(x, y), out l)) foreach (var o in l) if (Vector2.Distance(o, p) < SpawnGap) return false; }
            sim.PedGrid.Query(p, SpawnGap + 2f, nearBuf);
            foreach (var q in nearBuf) if (!q.Gone && Vector2.Distance(q.Pos, p) < SpawnGap) return false;
            foreach (var r in sim.Robots) if (Vector2.Distance(r.Pos, p) < r.Radius + 0.8f) return false;
            if (sim.Traffic != null) { sim.Traffic.Near(p, 6f, carBuf); foreach (var c in carBuf) if (TrafficController.BodyDist(c, p) < 1f) return false; }
            return true;
        }
        void Placed(Vector2 p)
        {
            if (freshStamp != sim.PedGridBuilds) { fresh.Clear(); freshStamp = sim.PedGridBuilds; }
            long k = FreshKey((int)Math.Floor(p.X / 2), (int)Math.Floor(p.Y / 2)); List<Vector2> l;
            if (!fresh.TryGetValue(k, out l)) fresh[k] = l = new List<Vector2>(); l.Add(p);
        }

        /// <summary>[UNITY CHANGE] Pedestrians on the map now (recovery technicians are staff, not counted against the limit).</summary>
        public int Count { get { int t = 0; foreach (var p in sim.Peds) if (p.Technician) t++; return sim.Peds.Count - t; } }
        /// <summary>How many more people may be added before SimConfig.PeopleLimit.</summary>
        public int Room => Math.Max(0, sim.Cfg.PeopleLimit - Count);

        public Pedestrian Spawn()
        {
            if (Room == 0) return null;
            if (cells.Count == 0) return null;
            for (int tries = 0; tries < 60; tries++)
            {
                var cell = cells[sim.Rng.Next(cells.Count)]; var a = cell[sim.Rng.Next(cell.Count)];
                a.At = Math.Max(0.5f, Math.Min(sim.PedNet.Edges[a.Edge].Length - 0.5f, a.At + (float)(sim.Rng.NextDouble() * 3 - 1.5)));   // anywhere along the walkway, not on a 3 m grid
                var p0 = sim.PedNet.PointAt(a);
                if (!Free(p0)) continue;
                var p = new Pedestrian
                {
                    Id = nextId, Label = "P" + nextId, Net = sim.PedNet, Radius = (float)sim.Cfg.PersonRadius,
                    Speed = (float)(sim.Cfg.PersonSpeedMin + sim.Rng.NextDouble() * (sim.Cfg.PersonSpeedMax - sim.Cfg.PersonSpeedMin)),
                    Pref = (float)(sim.Rng.NextDouble() * 2 - 1), Born = sim.Time
                };
                nextId++;
                p.SetRoute(new List<RouteLeg> { new RouteLeg(a.Edge, a.At, a.At) }); p.Place(); p.Route = null;
                p.Pos = p0;
                NewTrip(p, a);
                if (!p.HasRoute) continue;
                sim.Peds.Add(p); Placed(p0); return p;
            }
            return null;
        }

        /// <summary>V6 realSpawnPed(e, s, stay): a person placed on a given sidewalk spot (event crowds), standing for about
        /// `stay` seconds (±20 %) and then walking away. Null if someone is already standing there.</summary>
        public Pedestrian SpawnAt(WalkNetwork.Spot a, double stay, float pref)
        {
            if (Room == 0) return null;
            var p0 = sim.PedNet.PointAt(a);
            var p = new Pedestrian
            {
                Id = nextId++, Net = sim.PedNet, Radius = (float)sim.Cfg.PersonRadius, Born = sim.Time,
                Speed = (float)(sim.Cfg.PersonSpeedMin + sim.Rng.NextDouble() * (sim.Cfg.PersonSpeedMax - sim.Cfg.PersonSpeedMin)), Pref = pref,
                StayUntil = stay > 0 ? sim.Time + stay * (0.8 + sim.Rng.NextDouble() * 0.4) : -1
            };
            p.Label = "P" + p.Id;
            p.SetRoute(new List<RouteLeg> { new RouteLeg(a.Edge, a.At, a.At) }); p.Lat = Math.Max(-p.MaxLat, Math.Min(p.MaxLat, pref * p.MaxLat)); p.LatTarget = p.Lat; p.Place();
            var lat = p.Lat; var pos = p.Pos;
            foreach (var q in sim.Peds) if (Vector2.Distance(q.Pos, pos) < 0.65f) return null;
            NewTrip(p, a); if (!p.HasRoute) return null;
            p.Lat = lat; p.LatTarget = lat; p.Place();
            sim.Peds.Add(p); Placed(p.Pos); return p;
        }

        /// <summary>Phase 4: a recovery technician at spot a with a walking route to a robot (IncidentManager.SendCrew).</summary>
        public Pedestrian SpawnTechnician(WalkNetwork.Spot a, List<RouteLeg> route)
        {
            var p0 = sim.PedNet.PointAt(a);
            foreach (var q in sim.Peds) if (Vector2.Distance(q.Pos, p0) < 0.65f) return null;
            var p = new Pedestrian { Id = nextId++, Net = sim.PedNet, Radius = (float)sim.Cfg.PersonRadius, Born = sim.Time, Speed = (float)sim.Cfg.TechnicianSpeed, Pref = 0.3f, Technician = true };
            p.Label = "Technician " + p.Id;
            p.SetRoute(route); p.Place(); sim.Peds.Add(p); Placed(p.Pos); return p;
        }

        /// <summary>[UNITY CHANGE] Sandbox "Add people" (strictly additive): up to n new people at free walkway spots, each with
        /// its own trip. Returns how many were placed (fewer only when no free spot was found).</summary>
        public int Add(int n)
        {
            n = Math.Min(n, Room); int made = 0; for (int i = 0; i < n * 3 && made < n; i++) if (Spawn() != null) made++;
            if (made > 0) sim.Event("SANDBOX", made + " people added");
            return made;
        }

        /// <summary>A new independent destination from wherever the person is now.</summary>
        public void NewTrip(Pedestrian p) { NewTrip(p, sim.PedNet.Nearest(p.Pos)); }

        /// <summary>[UNITY CHANGE] Protocol Tests: a person who walks a fixed route back and forth between spots a and b on one
        /// walkway (starting at `at`, heading to b first when toB), at a fixed speed and side: moving, natural, and the same on
        /// every replay. All walking rules (robots, crossings, passing) apply as for anyone else.</summary>
        public Pedestrian SpawnPatrol(WalkNetwork.Spot at, WalkNetwork.Spot a, WalkNetwork.Spot b, bool toB, float pref, float speed)
        {
            if (Room == 0) return null;
            var p = new Pedestrian { Id = nextId++, Net = sim.PedNet, Radius = (float)sim.Cfg.PersonRadius, Born = sim.Time, Speed = speed, Pref = pref, Patrol = new[] { a, b }, Trips = toB ? 1 : 0 };
            p.Label = "P" + p.Id;
            p.SetRoute(new List<RouteLeg> { new RouteLeg(at.Edge, at.At, at.At) }); p.Lat = Math.Max(-p.MaxLat, Math.Min(p.MaxLat, pref * p.MaxLat)); p.LatTarget = p.Lat; p.Place();
            foreach (var q in sim.Peds) if (Vector2.Distance(q.Pos, p.Pos) < 0.65f) return null;
            var lat = p.Lat; NewTrip(p, at); if (!p.HasRoute) return null;
            p.Lat = lat; p.LatTarget = lat; p.Place();
            sim.Peds.Add(p); Placed(p.Pos); return p;
        }

        /// <summary>[UNITY CHANGE] Arrived at a map-edge exit: walked off the map (a valid end of life). The person is removed
        /// at the end of this tick and someone else walks in at an exit, so the population stays the same.</summary>
        public void Exit(Pedestrian p) { p.Gone = true; p.Route = null; Exited++; if (!p.Extra) owed++; }

        /// <summary>[UNITY CHANGE] An event person whose event ended: stops standing / strolling and walks to the nearest exit.</summary>
        public void SendOff(Pedestrian p)
        {
            if (p.Gone || !sim.Peds.Contains(p)) return;
            p.Extra = true; p.StayUntil = -1; p.SpeedFactor = 1;
            if (!ToExit(p)) { p.Gone = true; p.Route = null; }   // no walking route out (rare): removed with the event as before
        }

        /// <summary>Called once per tick after the departed are removed: one new person walks in at an exit for each who left.</summary>
        public void Replenish()
        {
            for (int k = 0; k < 4 && owed > 0; k++)   // a few per tick at most; the rest next tick
            {
                if (Room == 0) { owed = 0; return; }
                if (exits.Count == 0) { if (Spawn() != null) { owed--; Entered++; } continue; }   // an uncropped map has no edge exits
                var a = exits[sim.Rng.Next(exits.Count)]; var q = sim.PedNet.PointAt(a);
                if (!Free(q)) continue;
                var p = new Pedestrian
                {
                    Id = nextId, Label = "P" + nextId, Net = sim.PedNet, Radius = (float)sim.Cfg.PersonRadius,
                    Speed = (float)(sim.Cfg.PersonSpeedMin + sim.Rng.NextDouble() * (sim.Cfg.PersonSpeedMax - sim.Cfg.PersonSpeedMin)),
                    Pref = (float)(sim.Rng.NextDouble() * 2 - 1), Born = sim.Time
                };
                nextId++;
                p.SetRoute(new List<RouteLeg> { new RouteLeg(a.Edge, a.At, a.At) }); p.Place(); p.Route = null; p.Pos = q;
                NewTrip(p, a, false); if (!p.HasRoute) continue;
                sim.Peds.Add(p); Placed(q); owed--; Entered++;
            }
        }

        /// <summary>[UNITY CHANGE] Stuck detection (cheap: one distance per tick). Real progress = 4 m from where the person was
        /// when the clock last started; valid waits (red signal, standing crowd) restart the clock before this is called. After
        /// StuckAfter s without progress: 1st a detour round the walkway ahead, 2nd a new destination, 3rd the nearest exit; a
        /// 4th time the person is quietly taken off the map (and replaced at an exit). Never a direction flip every tick.</summary>
        public bool Stuck(Pedestrian p)
        {
            if (p.Patrol != null) return false;   // demonstration walkers turn round on purpose
            // progress = StuckMove metres from where the person last made progress (walking to and fro round a corner, or detouring
            // in a small loop back to the same blocked spot, is not progress)
            if (p.ProgT < 0 || Vector2.Distance(p.Pos, p.ProgAt) >= StuckMove) { p.ProgAt = p.Pos; p.ProgT = sim.Time; return false; }
            if (sim.Time - p.ProgT < StuckAfter) return false;
            if (sim.Time - p.FixT > 3 * StuckAfter) p.Unstick = 0;   // a new episode (the last fix worked for a while)
            p.ProgT = sim.Time; p.FixT = sim.Time; p.Unstick++; p.WaitT = 0; StuckFixes++;
            switch (p.Unstick)
            {
                case 1: { var before = p.Route; Detour(p); if (p.Route != before) return true; goto case 2; }
                case 2: { var at = p.Pos; NewTrip(p, p.HasRoute ? new WalkNetwork.Spot { Edge = p.Route[p.Leg].Edge, At = p.S } : sim.PedNet.Nearest(p.Pos)); if (p.HasRoute) p.KeepSpot(at); return true; }   // from where it stands (no jump)
                case 3: if (ToExit(p)) return true; goto default;
                default: p.Gone = true; p.Route = null; StuckRemoved++; if (!p.Extra) owed++; sim.Event("PEOPLE", p.Label + " could not get past for " + (StuckAfter * 3).ToString("0") + " s: removed"); return true;
            }
        }

        bool ToExit(Pedestrian p)
        {
            var from = p.HasRoute ? new WalkNetwork.Spot { Edge = p.Route[p.Leg].Edge, At = p.S } : sim.PedNet.Nearest(p.Pos);
            foreach (var b in exits.OrderBy(x => Vector2.Distance(sim.PedNet.PointAt(x), p.Pos)).Take(4))
            {
                var r = sim.PedNet.Plan(from, b); if (r == null || r.Count == 0) continue;
                var at = p.Pos; p.SetRoute(r); p.KeepSpot(at); p.Exiting = true; return true;
            }
            return false;
        }

        void NewTrip(Pedestrian p, WalkNetwork.Spot from) => NewTrip(p, from, true);

        void NewTrip(Pedestrian p, WalkNetwork.Spot from, bool mayExit)
        {
            if (p.Patrol != null)
            {   // the other end of the fixed route (Trips counts arrivals: even → a, odd → b)
                for (int k = 0; k < 2; k++)
                {
                    var b = p.Patrol[p.Trips % 2]; var r = sim.PedNet.Plan(from, b);
                    if (r != null && r.Count > 0 && Vector2.Distance(sim.PedNet.PointAt(b), p.Pos) > 1) { var at0 = p.Pos; p.SetRoute(r); p.LatTarget = Math.Max(-p.MaxLat, Math.Min(p.MaxLat, p.Pref * p.MaxLat)); p.KeepSpot(at0); return; }
                    p.Trips++;
                }
                return;
            }
            p.Exiting = false;
            bool exit = mayExit && exits.Count > 0 && !p.Technician && sim.Rng.NextDouble() < ExitShare;   // [UNITY CHANGE] some trips leave the map
            for (int tries = 0; tries < 10; tries++)
            {
                var b = exit && tries < 5 ? exits[sim.Rng.Next(exits.Count)] : spots[sim.Rng.Next(spots.Count)];
                if (Vector2.Distance(sim.PedNet.PointAt(b), p.Pos) < 30) continue;
                var r = sim.PedNet.Plan(from, b);
                if (r == null || r.Count == 0) continue;
                var at = p.Pos; p.SetRoute(r); p.LatTarget = Math.Max(-p.MaxLat, Math.Min(p.MaxLat, p.Pref * p.MaxLat)); p.Exiting = exit && tries < 5;
                Vector2 d; var c = Polyline.At(p.Edge.Pts, p.S, out d);   // keep the spot the person is standing on (no sideways jump); drift to the preferred side while walking
                p.Lat = Math.Max(-p.MaxLat, Math.Min(p.MaxLat, Vector2.Dot(at - c, Polyline.Left(d)))); return;
            }
        }

        /// <summary>Waited too long: another route to the same destination that avoids the walkway ahead, if one exists.</summary>
        public void Detour(Pedestrian p)
        {
            if (!p.HasRoute) return;
            var last = p.Route[p.Route.Count - 1];
            var avoid = new HashSet<int> { p.Route[p.Leg].Edge };
            var r = sim.PedNet.Plan(new WalkNetwork.Spot { Edge = p.Route[p.Leg].Edge, At = p.S }, new WalkNetwork.Spot { Edge = last.Edge, At = last.To }, avoid);
            if (r != null && r.Count > 0) { var at = p.Pos; p.SetRoute(r); p.KeepSpot(at); sim.Event("PEOPLE", p.Label + " takes another way round"); }   // same spot (a twin walkway flips the side)
        }
    }
}
