// Sandbox events (port of V6 events.js): random mode picks one weighted event every 20–35 s while no random event is
// running (V6 EV.next); each type can be switched off, and each can also be triggered by hand from the Sandbox.
// Street events (people, vans, rogue firmware) undo themselves when they end. Robot failures (offline, breakdown, knocked
// over, navigation fault) are NOT undone by a timer: they open incidents and are recovered by the company / recovery crews
// (Phase 4, IncidentManager). Converging robots are two Grid-unaware test robots sent through a narrow lane from both ends.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using STP.Core.Nav;

namespace STP.Core.Sim
{
    public sealed class SandboxEventType
    {
        public string Id, Label, Desc; public int Weight; public bool Enabled = true, Available = true;
    }

    public sealed class ActiveEvent { public string Type, Text; public double Start, End; public bool Random; public Action Undo; }

    public sealed class SandboxEvents
    {
        readonly Simulation sim;
        public bool Random;                                     // V6 evDefaults: on in every Free Roam / Sandbox session
        public readonly List<SandboxEventType> Types = new List<SandboxEventType>
        {
            new SandboxEventType { Id = "crowd", Label = "Pedestrian surge", Desc = "A crowd leaves the metro and fills a sidewalk for ~35 s.", Weight = 30 },
            new SandboxEventType { Id = "congest", Label = "Sidewalk congestion", Desc = "A queue forms at a stall and stands still for ~40 s.", Weight = 25 },
            new SandboxEventType { Id = "obstacle", Label = "Temporary obstacle", Desc = "A delivery van unloads boxes across a sidewalk for ~45 s.", Weight = 25 },
            new SandboxEventType { Id = "demand", Label = "Demand spike", Desc = "A lunch rush sends several robots to one building.", Weight = 20 },
            new SandboxEventType { Id = "disconnect", Label = "Robot loses connection", Desc = "A robot drops off the network and safe-stops where it is; a recovery technician walks there and reconnects it.", Weight = 15 },
            new SandboxEventType { Id = "stuck", Label = "Robot gets stuck", Desc = "A robot's navigation faults: it stops although its path is clear (remote reset, or the operator drives it clear).", Weight = 10 },
            new SandboxEventType { Id = "rogue", Label = "Robot ignores Grid instructions", Desc = "One robot's firmware confirms instructions but doesn't follow them (~60 s).", Weight = 10 },
            new SandboxEventType { Id = "converge", Label = "Robots converge on a narrow lane", Desc = "Two robots of different companies enter a narrow lane from both ends at once.", Weight = 30 },
            new SandboxEventType { Id = "motor", Label = "Robot breaks down (stranded)", Desc = "A robot's drive motor fails mid-route: stranded incident, recovery crew, replacement order.", Weight = 15 },
            new SandboxEventType { Id = "interference", Label = "Robot knocked over (interference)", Desc = "Someone tips a robot over: suspected → corroborated by nearby robots → recovery crew.", Weight = 15 },
        };
        public readonly List<ActiveEvent> Active = new List<ActiveEvent>();
        public readonly List<ActiveEvent> Done = new List<ActiveEvent>();
        double next = 20;

        public SandboxEvents(Simulation sim) { this.sim = sim; }

        public void Tick()
        {
            for (int i = Active.Count - 1; i >= 0; i--)
            {
                var a = Active[i]; if (sim.Time < a.End) continue;
                a.Undo?.Invoke(); Active.RemoveAt(i); Done.Add(a); if (Done.Count > 50) Done.RemoveAt(0);
                sim.Event("EVENT", a.Text + " — ended");
            }
            if (!Random) return;
            next -= sim.Cfg.Step;
            if (next > 0 || Active.Any(a => a.Random)) return;
            next = 20 + sim.Rng.NextDouble() * 15;
            var pool = Types.Where(t => t.Enabled && t.Available && t.Weight > 0).ToList(); if (pool.Count == 0) return;
            int sum = pool.Sum(t => t.Weight), pick = sim.Rng.Next(sum);
            foreach (var t in pool) { if (pick < t.Weight) { Trigger(t.Id, true); break; } pick -= t.Weight; }
        }

        /// <summary>Start an event now (Sandbox button or random mode). Returns its description, or null if it could not start.</summary>
        public string Trigger(string id, bool random = false)
        {
            ActiveEvent a = null;
            switch (id)
            {
                case "crowd": a = People(20, 10, 0.6f, 35, "Pedestrian surge on "); break;
                case "congest": a = People(10, 40, 1f, 40, "Queue standing still on "); break;
                case "obstacle":
                    {
                        var e = RandomWalkway(sim.RobotNet, 8); if (e == null) return null;
                        var o = sim.AddObstacle(new WalkNetwork.Spot { Edge = e.Id, At = e.Length / 2 });
                        a = new ActiveEvent { Type = id, Text = "Delivery van across the sidewalk of " + Street(e.Seg), End = sim.Time + 45, Undo = () => sim.Obstacles.Remove(o) };
                        break;
                    }
                case "demand":
                    {
                        var b = sim.Delivery.Destinations.Count > 0 ? sim.Delivery.Destinations[sim.Rng.Next(sim.Delivery.Destinations.Count)] : null; if (b == null) return null;
                        int n = 0; for (int i = 0; i < 3; i++) if (sim.Delivery.DispatchNow(b) != null) n++;
                        if (n == 0) return null;
                        a = new ActiveEvent { Type = id, Text = "Lunch rush: " + n + " orders to " + DeliveryManager.Name(b), End = sim.Time + 1 };
                        break;
                    }
                case "disconnect":
                    {
                        var r = RandomRobot(x => x.Connected); if (r == null) return null;
                        r.Connected = false;
                        a = new ActiveEvent { Type = id, Text = r.Label + " lost connection", End = sim.Time + 1 };   // recovered by a crew (IncidentManager), not by a timer
                        break;
                    }
                case "stuck":
                    {
                        var r = RandomRobot(x => x.Connected && x.FaultUntil <= sim.Time); if (r == null) return null;
                        r.FaultUntil = sim.Time + 40;
                        a = new ActiveEvent { Type = id, Text = r.Label + "'s navigation faulted", End = sim.Time + 40 };
                        break;
                    }
                case "motor":
                    {
                        var r = RandomRobot(x => x.Connected && x.Fault == null && x.Life == RobotLife.Delivering) ?? RandomRobot(x => x.Connected && x.Fault == null); if (r == null || !sim.Incidents.MotorFault(r)) return null;
                        a = new ActiveEvent { Type = id, Text = r.Label + "'s drive motor failed", End = sim.Time + 1 };
                        break;
                    }
                case "interference":
                    {
                        var r = RandomRobot(x => x.Connected && !x.Tipped && x.Fault == null && sim.Incidents.OpenFor(x) == null); if (r == null || sim.Incidents.KnockOver(r, sim.Rng.NextDouble() < 0.6) == null) return null;
                        a = new ActiveEvent { Type = id, Text = r.Label + " was knocked over (physical interference)", End = sim.Time + 1 };
                        break;
                    }
                case "converge":
                    {
                        var pair = Converge(); if (pair == null) return null;
                        a = new ActiveEvent { Type = id, Text = pair, End = sim.Time + 60 };
                        break;
                    }
                case "rogue":
                    {
                        var r = RandomRobot(x => x.Connected && !x.Rogue); if (r == null) return null;
                        r.Rogue = true;
                        a = new ActiveEvent { Type = id, Text = r.Label + " ignores Grid instructions", End = sim.Time + 60, Undo = () => { r.Rogue = false; sim.Grid.Restore(r.Id); } };
                        break;
                    }
                default: return null;
            }
            if (a == null) return null;
            a.Type = id; a.Start = sim.Time; a.Random = random; Active.Add(a);
            sim.Event("EVENT", a.Text + (random ? " (random event)" : " (Sandbox)"));
            return a.Text;
        }

        public void EndAll() { foreach (var a in Active.ToList()) { a.End = sim.Time; } Tick(); }

        ActiveEvent People(int n, double stay, float speed, double dur, string what)
        {
            var e = RandomWalkway(sim.PedNet, 15); if (e == null) return null;
            var added = new List<Pedestrian>();
            for (int i = 0; i < n * 2 && added.Count < n; i++)
            {
                var p = sim.People.SpawnAt(new WalkNetwork.Spot { Edge = e.Id, At = (float)(e.Length * (0.2 + sim.Rng.NextDouble() * 0.6)) }, stay, (float)(sim.Rng.NextDouble() * 2 - 1));
                if (p != null) { p.SpeedFactor = speed; p.Extra = true; added.Add(p); }
            }
            if (added.Count == 0) return null;
            return new ActiveEvent { Type = what, Text = what + Street(e.Seg) + " (" + added.Count + " people)", End = sim.Time + dur, Undo = () => { foreach (var p in added) sim.People.SendOff(p); } };   // [UNITY CHANGE] the crowd disperses: each walks off the map (no vanishing)
        }

        /// <summary>V6 converge: a narrow lane (Grid unit) and two test robots, one per company, reaching it from both ends at once.</summary>
        string Converge()
        {
            var G = sim.Grid.G; if (G == null || G.Units.Count == 0) return null;
            var units = G.Units.Values.ToList();
            for (int k = 0; k < 12; k++)
            {
                var u = units[sim.Rng.Next(units.Count)]; var lane = G.Edges[u.Seg];
                var near = new HashSet<string>(G.Adj[lane.A].Concat(G.Adj[lane.B]));
                var sa = Start(lane.A, lane.Id); var sb = Start(lane.B, lane.Id); if (sa == null || sb == null) continue;
                Func<WalkEdge, float> keep = e => e.Kind == EdgeKind.Along && !near.Contains(e.Seg) ? float.PositiveInfinity : 0;
                var pa = sim.RobotNet.Plan(sa.Value, sb.Value, null, 8f, keep); var pb = sim.RobotNet.Plan(sb.Value, sa.Value, null, 8f, keep);
                Func<List<RouteLeg>, bool> via = p => p != null && p.Count > 0 && p.Any(l => sim.RobotNet.Edges[l.Edge].Kind == EdgeKind.Along && sim.RobotNet.Edges[l.Edge].Seg == lane.Id);
                if (!via(pa) || !via(pb)) continue;
                var ra = TestRobot("M", pa, "lane " + sim.Grid.ELabel(lane.Id)); var rb = TestRobot("E", pb, "lane " + sim.Grid.ELabel(lane.Id));
                return ra.Label + " and " + rb.Label + " converge on the narrow lane " + sim.Grid.ELabel(lane.Id);
            }
            return null;
        }

        WalkNetwork.Spot? Start(long node, string lane)
        {   // 12 m out on another street at that end of the lane
            foreach (var s in sim.Grid.G.Adj[node].Where(x => x != lane).OrderBy(x => x, StringComparer.Ordinal))
            {
                var e = sim.RobotNet.Edges.FirstOrDefault(w => w.Kind == EdgeKind.Along && w.Seg == s && w.Length > 14); if (e == null) continue;
                var p0 = sim.Map.Nodes[node].P; bool fromStart = Vector2.Distance(e.Pts[0], p0) < Vector2.Distance(e.Pts[e.Pts.Count - 1], p0);
                return new WalkNetwork.Spot { Edge = e.Id, At = fromStart ? 12 : e.Length - 12 };
            }
            return null;
        }

        Robot TestRobot(string co, List<RouteLeg> plan, string dest)
        {
            var (id, label) = sim.Delivery.NewIdentity(co); var last = plan[plan.Count - 1];
            var r = new Robot { Id = id, Label = label, Company = co, Net = sim.RobotNet, Radius = (float)sim.Cfg.RobotRadius, Speed = (float)sim.Cfg.RobotSpeed, BaseSpeed = (float)sim.Cfg.RobotSpeed,
                Life = RobotLife.Delivering, Test = true, DestLabel = dest, Target = new WalkNetwork.Spot { Edge = last.Edge, At = last.To } };
            r.SetRoute(plan); r.Place();
            if (sim.Robots.Any(o => !o.Gone && Vector2.Distance(o.Pos, r.Pos) < 2 * r.Radius + 0.3f)) r.Wait = 0.5;
            sim.Robots.Add(r); return r;
        }

        WalkEdge RandomWalkway(WalkNetwork net, float minLen)
        {
            var c = net.Edges.Where(e => e.Kind == EdgeKind.Along && e.Length >= minLen).ToList();
            return c.Count == 0 ? null : c[sim.Rng.Next(c.Count)];
        }

        Robot RandomRobot(Func<Robot, bool> ok)
        {
            var c = sim.Robots.Where(r => r.HasRoute && !r.Gone && r.Wait <= 0 && ok(r)).ToList();
            return c.Count == 0 ? null : c[sim.Rng.Next(c.Count)];
        }

        string Street(string seg)
        {
            Map.MapSegment s; if (seg == null || !sim.Map.Segments.TryGetValue(seg, out s)) return "a sidewalk";
            return !string.IsNullOrEmpty(s.NameEn) ? s.NameEn : !string.IsNullOrEmpty(s.Name) ? s.Name : "a " + s.Highway;
        }
    }
}
