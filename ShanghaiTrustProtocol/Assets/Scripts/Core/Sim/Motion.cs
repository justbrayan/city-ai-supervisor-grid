// Shared movement helpers: advance along a route, lateral geometry relative to an agent's walkway, signal checks.
using System;
using System.Collections.Generic;
using System.Numerics;
using STP.Core.Nav;

namespace STP.Core.Sim
{
    public static class Motion
    {
        /// <summary>Move forward along the route by ds metres. Returns true when the route is finished.</summary>
        public static bool Advance(Agent a, float ds)
        {
            while (a.HasRoute)
            {
                float left = a.LegEnd - a.S;
                if (ds < left) { a.S += ds; return false; }
                Vector2 d0; var end = Polyline.AtSmooth(a.Edge.Pts, a.LegEnd, out d0) + Polyline.Left(d0) * a.Lat;   // where it is at the end of this piece
                ds -= left; a.Leg++; a.Crossing = false;
                if (!a.HasRoute) { a.S = a.Route.Count > 0 ? a.Route[a.Route.Count - 1].To : 0; a.Leg = a.Route.Count - 1; a.Route = null; return true; }
                a.S = a.Route[a.Leg].From;
                if (a is Pedestrian) a.KeepSpot(end);   // people keep their spot across the walkway (the next piece's centre line can be offset)
                else a.Lat = Math.Max(-a.MaxLat, Math.Min(a.MaxLat, a.Lat));
            }
            return true;
        }

        /// <summary>Where the agent would be after moving ds forward and to lateral offset lat (does not change the agent).</summary>
        public static Vector2 Preview(Agent a, float ds, float lat)
        {
            int leg = a.Leg; float s = a.S;
            while (leg < a.Route.Count && s + ds > a.Route[leg].To) { ds -= a.Route[leg].To - s; leg++; if (leg < a.Route.Count) s = a.Route[leg].From; }
            if (leg >= a.Route.Count) { leg = a.Route.Count - 1; s = a.Route[leg].To; ds = 0; }
            var e = a.Net.Edges[a.Route[leg].Edge]; Vector2 d;
            float lim = Math.Max(0f, e.Width / 2 - a.Radius - 0.1f);
            if (leg != a.Leg && a is Pedestrian)
            {   // same rule as Advance: keep the spot across the walkway on the next piece
                Vector2 d0; var end = Polyline.AtSmooth(a.Edge.Pts, a.LegEnd, out d0) + Polyline.Left(d0) * lat; Vector2 d1; var c1 = Polyline.AtSmooth(e.Pts, a.Route[leg].From, out d1);
                float along = Vector2.Dot(end - c1, d1);   // as KeepSpot: the part of the spot along the next piece
                if (along > 0.05f && s + along < a.Route[leg].To) { s += along; c1 = Polyline.AtSmooth(e.Pts, s, out d1); }
                lat = Vector2.Dot(end - c1, Polyline.Left(d1));
            }
            lat = Math.Max(-lim, Math.Min(lim, lat));
            var p = Polyline.AtSmooth(e.Pts, s + ds, out d);
            return p + Polyline.Left(d) * lat;
        }

        /// <summary>Forward distance and signed sideways offset of point q relative to the agent (heading = walkway direction).</summary>
        public static void Relative(Agent a, Vector2 q, out float fwd, out float side)
        {
            var r = q - a.Pos; fwd = Vector2.Dot(r, a.Dir); side = Vector2.Dot(r, Polyline.Left(a.Dir));
        }

        /// <summary>Distance ahead along the remaining route to the first sampled point that touches an obstacle (or +inf within range).</summary>
        public static float ObstacleAhead(Agent a, IList<Obstacle> obs, float range, out Obstacle hit)
        {
            hit = null; if (obs.Count == 0 || !a.HasRoute) return float.PositiveInfinity;
            const float step = 0.5f; float travelled = 0;
            for (int leg = a.Leg; leg < a.Route.Count && travelled <= range; leg++)
            {
                var e = a.Net.Edges[a.Route[leg].Edge]; float s0 = leg == a.Leg ? a.S : a.Route[leg].From, s1 = a.Route[leg].To;
                for (float s = s0; s <= s1 && travelled <= range; s += step, travelled += step)
                {
                    Vector2 d; var p = Polyline.AtSmooth(e.Pts, s, out d);
                    foreach (var o in obs) if (Vector2.Distance(p, o.P) < o.Radius + a.Radius) { hit = o; return travelled; }
                }
            }
            return float.PositiveInfinity;
        }

        /// <summary>At the start of a signalised zebra: may this agent step onto it now? (Already crossing = keep going.)</summary>
        public static bool MayCross(Simulation sim, Agent a)
        {
            var e = a.Edge;
            if (e.Kind != EdgeKind.Crossing || a.Crossing) return true;
            if (e.Signalised)
            {
                double left = sim.Signals.WalkLeft(e.Node, e.Seg, sim.Time), need = e.Length / Math.Max(0.1f, a.Speed) + 1;
                // a zebra too long for one walk phase (e.g. the double junction at Shimen No.2 Rd × West Beijing Rd, 18.5 m): start it as the
                // walk signal comes on; cars give way to anyone still on it (2026-12-02 — before, such people waited for ever)
                bool tooLong = need > sim.Cfg.SignalGreen - 0.5;
                if (tooLong ? left < sim.Cfg.SignalGreen - 1 : left < Math.Max(need, sim.Cfg.MinWalkLeft)) return false;
            }
            else if (sim.Traffic != null && !sim.Traffic.SafeToStep(e)) return false;   // a car too close to stop: wait at the kerb
            a.Crossing = true; return true;
        }

        public static float Toward(float v, float target, float maxStep) => Math.Abs(target - v) <= maxStep ? target : v + Math.Sign(target - v) * maxStep;
    }
}
