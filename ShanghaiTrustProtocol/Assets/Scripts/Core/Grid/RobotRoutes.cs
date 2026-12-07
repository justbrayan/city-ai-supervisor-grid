// Bridge between a robot's sidewalk-level route (RobotNet legs) and the street-level route the City Grid works with
// (V6: the robot route IS a list of street segments; in Unity the robot drives walkway edges, so the Grid sees the street
// segments those walkways belong to). Corners and zebras between two streets count as "approaching the next street".
using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using STP.Core.Nav;
using STP.Core.Sim;

namespace STP.Core.Grid
{
    public static class RobotRoutes
    {
        /// <summary>Street steps of a walk route, and for each leg the index of the street step it is on (or approaching).</summary>
        public static List<GridStep> Steps(WalkNetwork net, List<RouteLeg> route, out int[] legStep)
        {
            var steps = new List<GridStep>(); legStep = new int[route.Count];
            for (int i = 0; i < route.Count; i++)
            {
                var e = net.Edges[route[i].Edge]; legStep[i] = -1;
                if (e.Kind != EdgeKind.Along) continue;
                long from = net.Places[e.From].Node, to = net.Places[e.To].Node;
                if (steps.Count == 0 || steps[steps.Count - 1].E != e.Seg || steps[steps.Count - 1].From != from) steps.Add(new GridStep(e.Seg, from, to));
                legStep[i] = steps.Count - 1;
            }
            int next = steps.Count - 1;
            for (int i = route.Count - 1; i >= 0; i--) { if (legStep[i] >= 0) next = legStep[i]; else legStep[i] = Math.Max(0, next); }
            return steps;
        }

        /// <summary>Refresh the robot's cached street route if its walk route changed.</summary>
        public static void Refresh(Simulation sim, Robot r)
        {
            if (!r.HasRoute) { r.GridRoute = null; r.RouteRef = null; return; }
            if (ReferenceEquals(r.RouteRef, r.Route)) return;
            r.RouteRef = r.Route; int[] ls; r.GridRoute = Steps(sim.RobotNet, r.Route, out ls); r.LegStep = ls;
            if (r.GridRoute.Count > 0) r.DestNode = r.GridRoute[r.GridRoute.Count - 1].To;
        }

        /// <summary>Street step index and progress along it (0 while still on a corner / zebra before it).</summary>
        public static (int ri, float prog) Where(Simulation sim, Robot r)
        {
            int ri = r.LegStep[Math.Min(r.Leg, r.LegStep.Length - 1)]; var e = r.Edge;
            float prog = e.Kind == EdgeKind.Along ? Math.Max(0, Math.Min(1, r.S / Math.Max(0.1f, e.Length))) : 0;
            return (ri, prog);
        }

        public static GridSnap Snap(Simulation sim, Robot r)
        {
            Refresh(sim, r); if (r.GridRoute == null || r.GridRoute.Count == 0) return null;
            var w = Where(sim, r); var g = sim.Grid.G; var cur = r.GridRoute[w.ri];
            GridEdge ge; string inUnit = g.Edges.TryGetValue(cur.E, out ge) && ge.Unit != null && r.Edge.Kind == EdgeKind.Along && w.prog > 0 && w.prog < 1 ? ge.Unit : null;
            return new GridSnap
            {
                Id = r.Id, Name = r.Label, Co = r.Company, CoName = r.Company == "M" ? "Meituan" : "Ele.me", Pos = r.Pos, Route = r.GridRoute, Ri = w.ri, Prog = w.prog, InUnit = inUnit,
                Hot = r.Hot, Stopped = r.StillT > 2, Blocking = false, HeadOn = r.HeadOnT > 0.5 && inUnit != null, AtHold = r.AtHold, Conn = r.Connected, OutOfService = r.Tipped || r.Fault != null || r.Repair >= 0,
                Dest = r.DestNode, DestLabel = r.DestLabel ?? "its destination"
            };
        }

        /// <summary>Distance along the remaining walk route to the start of the first leg after the current one that matches (or +inf within maxLook).</summary>
        public static float DistToLeg(Robot r, Func<int, WalkEdge, bool> match, float maxLook, out int leg)
        {
            leg = -1; float d = r.LegEnd - r.S;
            for (int i = r.Leg + 1; i < r.Route.Count && d <= maxLook; i++)
            {
                var e = r.Net.Edges[r.Route[i].Edge];
                if (match(i, e)) { leg = i; return d; }
                d += r.Route[i].Length;
            }
            return float.PositiveInfinity;
        }

        /// <summary>Walk plan from the robot's current position to its target that keeps to the given street segments
        /// (corners and zebras between them are free). Null if impossible.</summary>
        public static List<RouteLeg> PlanVia(Simulation sim, Robot r, ICollection<string> allowed, Func<WalkEdge, float> extra = null)
        {
            var here = new WalkNetwork.Spot { Edge = r.Route[r.Leg].Edge, At = r.S };
            return sim.RobotNet.Plan(here, r.Target, r.KnownBlocked, 8f, e => e.Kind == EdgeKind.Along && !allowed.Contains(e.Seg) ? float.PositiveInfinity : extra != null ? extra(e) : 0);
        }

        /// <summary>Extra walk cost from the Grid's shared status (V6 realPlan aware): blocked never, congested / busy cost
        /// extra (seconds converted to metres at robot speed). Used only with the protocol ON.</summary>
        public static Func<WalkEdge, float> Aware(Simulation sim)
        {
            if (!sim.Grid.On) return null;
            float v = (float)sim.Cfg.RobotSpeed;
            return e =>
            {
                if (e.Kind != EdgeKind.Along) return 0;
                var st = sim.Grid.Status(e.Seg);
                return st == SegStatus.Blocked ? float.PositiveInfinity : st == SegStatus.Congested ? 35 * v : st == SegStatus.Busy ? 6 * v : 0;
            };
        }

        /// <summary>Plan with the Grid's shared status; if that leaves no route (a street reported blocked on one sidewalk
        /// may still be passable on the other), fall back to the robot's own knowledge only.</summary>
        public static List<RouteLeg> PlanAware(Simulation sim, WalkNetwork.Spot from, WalkNetwork.Spot to, ICollection<int> avoid)
        {
            var aw = Aware(sim);
            var p = sim.RobotNet.Plan(from, to, avoid, 8f, aw);
            return p != null || aw == null ? p : sim.RobotNet.Plan(from, to, avoid);
        }

        public static List<GridStep> StepsOf(Simulation sim, List<RouteLeg> legs) { int[] ls; return Steps(sim.RobotNet, legs, out ls); }
    }
}
