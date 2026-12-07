// Pedestrians, ported from V6 realPedStep: walk the foot network to their own destinations, look 2.5 m ahead for a robot or a
// standing person, pass on the side that has room (never reversing on the spot), wait when there is no room, take another route
// after 10 s, cross only on the walk signal, and never step into a robot.
// [UNITY CHANGE] People never physically block each other (pedestrians and recovery technicians alike): another person is
// only steered round when there happens to be room (soft avoidance), never waited for. Robots, cars and obstacles still block.
using System;
using System.Linq;
using System.Numerics;
using STP.Core.Nav;

namespace STP.Core.Sim
{
    public static class PedestrianController
    {
        sealed class Body : Agent { }   // a static obstacle seen as something to walk around

        static readonly System.Collections.Generic.List<Pedestrian> near = new System.Collections.Generic.List<Pedestrian>();   // reused each call (single-threaded)
        static readonly System.Collections.Generic.List<Car> cars = new System.Collections.Generic.List<Car>();

        public const float RobotEarly = 1.5f, PassLatRate = 1.6f;   // [2026-12-03] extra look-ahead for robots (m); sideways speed while passing one (m/s)

        public static bool IsParked(Robot o) => o.Life == RobotLife.Available && !o.HasRoute && o.DockedAt != null;   // in the restaurant's bay, off the walkway

        public static void Step(Simulation sim, Pedestrian p, double dt)
        {
            var cfg = sim.Cfg;
            if (p.Technician && sim.Incidents.CrewStep(p, dt)) return;   // recovery technician: standing at / approaching the robot
            if (!p.HasRoute) { sim.People.NewTrip(p); if (!p.HasRoute) return; }
            if (p.StayUntil > sim.Time) { p.Status = "STANDING"; p.StillT += dt; p.ProgT = sim.Time; return; }   // part of a standing crowd (event)
            if (!Motion.MayCross(sim, p))
            {   // a red signal is a valid wait (never "stuck"); at an unsignalised zebra the person waits for a CAR — which lets a car
                // stopped across the zebra for this person back up (Traffic tie-breaker) instead of both waiting for each other
                bool sig = p.Edge.Signalised; p.Status = sig ? "WAITING: RED SIGNAL" : "WAITING: CAR"; p.StillT += dt; if (sig) p.ProgT = sim.Time; return;
            }
            if (!p.Technician && sim.People.Stuck(p)) return;   // [UNITY CHANGE] no real progress for StuckAfter s: a local fix (detour / new trip / exit)

            // [UNITY CHANGE] only people and cars near me are looked at (spatial grids, rebuilt every tick): the radius covers the
            // look-ahead, both sidestep targets (up to the walkway width away) and one tick of everyone's movement
            float nearR = Math.Max((float)cfg.PersonLookAhead + 1f, 2 * p.MaxLat + 2f) + 0.5f;
            sim.PedGrid.Query(p.Pos, nearR, near);
            if (sim.Traffic != null) sim.Traffic.Near(p.Pos, (float)cfg.PersonLookAhead + TrafficController.Length / 2 + TrafficController.Width + 0.5f, cars);

            // something in my path within 2.5 m: a robot (any state) or a person standing still
            Agent block = null; float bf = float.MaxValue, bSide = 0;
            if (p.Confront != null)
            {   // scripted (knockdown test): line up with that robot and walk up to it; the body check below still stops at contact
                if (p.Confront.Gone) p.Confront = null;
                else { float cf, cs; Motion.Relative(p, p.Confront.Pos, out cf, out cs); if (cf > 0) { p.LatTarget = Math.Max(-p.MaxLat, Math.Min(p.MaxLat, p.Lat + cs)); p.PassUntil = 0; } }
            }
            foreach (var r in sim.Robots)
            {
                if (IsParked(r) || r == p.Confront) continue;
                float f, s; Motion.Relative(p, r.Pos, out f, out s);
                // [UNITY CHANGE 2026-12-03] robots are seen 1.5 m earlier than people (4 m): the sidestep starts in time to walk round
                // instead of stopping behind the robot
                if (f > 0 && f < cfg.PersonLookAhead + RobotEarly + r.Radius && Math.Abs(s) < r.Radius + p.Radius + 0.15f && f < bf) { bf = f; block = r; bSide = s; }
            }
            foreach (var q in near)
            {
                if (q == p || q.StillT < 1.5) continue;   // a standing person ahead: steer round if there is room (soft avoidance only)
                float f, s; Motion.Relative(p, q.Pos, out f, out s);
                if (f > 0 && f < cfg.PersonLookAhead && Math.Abs(s) < 0.6f && f < bf) { bf = f; block = q; bSide = s; }
            }
            if (sim.Traffic != null)
                foreach (var c in cars)   // a car where people walk in the road edge (narrow streets): walk round it or wait
                {
                    var cp = TrafficController.Nearest(c, p.Pos); float f, s; Motion.Relative(p, cp, out f, out s);
                    if (f > 0 && f < cfg.PersonLookAhead + TrafficController.Width / 2 && Math.Abs(s) < p.Radius + 0.15f && f < bf) { bf = f; block = new Body { Radius = 0.05f, Pos = cp }; bSide = s; }
                }
            foreach (var o in sim.Obstacles)   // a van across the sidewalk: walk around it if there is room
            {
                float f, s; Motion.Relative(p, o.P, out f, out s);
                if (f > 0 && f < cfg.PersonLookAhead + o.Radius && Math.Abs(s) < o.Radius + p.Radius + 0.1f && f < bf) { bf = f; block = new Body { Radius = o.Radius, Pos = o.P }; bSide = s; }
            }
            float speed = p.Speed * p.SpeedFactor; bool passingRobot = false;
            if (block != null)
            {
                float clr = block is Pedestrian ? 0.6f : block.Radius + p.Radius + 0.15f, other = p.Lat + bSide, best = float.NaN, bestSep = -1;
                // [UNITY CHANGE 2026-12-03] where a robot is stepping aside to: pass on the side it is leaving, not the one it moves to
                float later = other; if (block is Robot br && br.HasRoute) later = other + (br.LatTarget - br.Lat) * Math.Sign(Vector2.Dot(Polyline.Left(br.Dir), Polyline.Left(p.Dir)));
                foreach (float cand in new[] { p.MaxLat, -p.MaxLat })
                {
                    float sep = Math.Min(Math.Abs(cand - other), Math.Abs(cand - later)); if (Math.Abs(cand - other) < clr) continue;
                    // [UNITY CHANGE 2026-12-03] judged straight ahead in my own frame: a preview along the route turned the corner when
                    // the robot stood at the walkway end (a curb ramp) and wrongly put the robot in the way of both sides
                    var at = p.Pos + p.Dir * Math.Min(bf, 1.0f) + Polyline.Left(p.Dir) * (cand - p.Lat); bool free = true;
                    // [UNITY CHANGE] other people never make a side unusable (no person-to-person blocking)
                    if (sim.Traffic != null && sim.Traffic.InPath(at, p.Radius)) free = false;   // never step out in front of a car
                    foreach (var r in sim.Robots) if (!IsParked(r) && Vector2.Distance(r.Pos, at) < r.Radius + p.Radius + 0.1f) { free = false; break; }   // nor into a robot beside the gap
                    if (free && sep > bestSep) { bestSep = sep; best = cand; }
                }
                if (!float.IsNaN(best))
                {   // [UNITY CHANGE] keep the chosen side for a moment (no switching back and forth while passing)
                    if (sim.Time < p.PassUntil && Math.Abs(p.LatTarget - best) > 0.01f && Math.Abs(p.LatTarget - other) >= clr) best = p.LatTarget;
                    p.LatTarget = best; p.PassUntil = sim.Time + 1.5; if (p.StillT <= 0) p.WaitT = 0;   // still held by a robot body: the wait clock runs on (detour after 10 s)
                    speed *= block is Pedestrian ? 0.9f : 0.75f; p.Status = "PASSING"; passingRobot = block is Robot;
                }
                else if (block is Pedestrian) { p.Status = "WALKING"; }   // [UNITY CHANGE] no room round a person: walk on (people do not block each other)
                else
                {   // no room to pass: wait (never turn round on the spot); after 10 s take another route if there is one
                    p.WaitT += dt; p.StillT += dt; p.Status = "WAITING: NO ROOM TO PASS";
                    if (p.WaitT > cfg.PersonDetourAfter) { p.WaitT = 0; sim.People.Detour(p); }
                    return;
                }
            }
            else { if (p.StillT <= 0 && sim.Time >= p.PassUntil && p.Confront == null) { p.WaitT = 0; p.LatTarget = p.Pref; } p.Status = "WALKING"; }   // the wait clock runs on while still held (by a robot body below): it drives the give-way rules

            float ds = speed * (float)dt;
            if (p.Leg + 1 < p.Route.Count && p.Net.Edges[p.Route[p.Leg + 1].Edge].Kind == EdgeKind.Crossing) ds = Math.Min(ds, p.LegEnd - p.S);
            float latT = Math.Max(-p.MaxLat, Math.Min(p.MaxLat, p.LatTarget));
            if (p.Leg + 1 < p.Route.Count && !(p.Edge.Kind == EdgeKind.Along && p.Net.Edges[p.Route[p.Leg + 1].Edge].Kind == EdgeKind.Along) && p.LegEnd - p.S < 1.5f)
            {   // [UNITY CHANGE] towards the centre line just before a corner / zebra (no sideways jump onto it); while passing a robot,
                // at least inside the next piece's width ([2026-12-05] a pass carried across a corner into a narrower piece snapped 1.5 m)
                float nl = passingRobot ? Math.Max(0.4f, p.Net.Edges[p.Route[p.Leg + 1].Edge].Width / 2 - p.Radius - 0.1f) : 0.4f;
                latT = Math.Max(-nl, Math.Min(nl, latT));
            }
            float lat = Motion.Toward(p.Lat, latT, (passingRobot ? PassLatRate : 1.0f) * (float)dt);
            var np = Motion.Preview(p, ds, lat);
            foreach (var r in sim.Robots)   // never into a robot's body
                if (!IsParked(r) && Vector2.Distance(np, r.Pos) < r.Radius + p.Radius && Vector2.Distance(np, r.Pos) < Vector2.Distance(p.Pos, r.Pos))
                {   // [UNITY CHANGE 2026-12-03] too close to go on: keep stepping sideways (on the spot) while that moves away from
                    // the robot and stays clear of it — the person walks round instead of freezing behind it
                    // (only towards the side already chosen, so it can never swing back and forth; the wait clocks keep running, so a
                    // robot that this person is held up by still sees someone waiting for it and gives way)
                    if (Math.Abs(lat - p.Lat) > 1e-4f)
                    {
                        var side = Motion.Preview(p, 0, lat); bool ok = sim.Traffic == null || sim.Traffic.Into(p.Pos, side, p.Radius) == null;
                        foreach (var q in sim.Robots) if (ok && !IsParked(q) && Vector2.Distance(side, q.Pos) < q.Radius + p.Radius && Vector2.Distance(side, q.Pos) <= Vector2.Distance(p.Pos, q.Pos)) ok = false;
                        if (ok) { p.Lat = lat; p.Place(); p.Status = "PASSING"; p.StillT += dt; p.WaitT += dt; return; }
                    }
                    // a robot beside me (not ahead) that has moved in close: walk on straight, without stepping towards it
                    if (ds > 1e-4f && Math.Abs(lat - p.Lat) > 1e-4f)
                    {
                        var fw = Motion.Preview(p, ds, p.Lat); bool ok = sim.Traffic == null || sim.Traffic.Into(p.Pos, fw, p.Radius) == null;
                        foreach (var q in sim.Robots) if (ok && !IsParked(q) && Vector2.Distance(fw, q.Pos) < q.Radius + p.Radius && Vector2.Distance(fw, q.Pos) < Vector2.Distance(p.Pos, q.Pos)) ok = false;
                        if (ok) { lat = p.Lat; np = fw; goto Walk; }
                    }
                    // waiting counts as waiting (the robot gives way to people who wait for it; after 10 s take another way round)
                    p.StillT += dt; p.WaitT += dt; p.Status = "WAITING: ROBOT";
                    if (p.WaitT > cfg.PersonDetourAfter) { p.WaitT = 0; sim.People.Detour(p); }
                    return;
                }
            Walk:
            foreach (var o in sim.Obstacles) if (Vector2.Distance(np, o.P) < o.Radius + p.Radius && Vector2.Distance(np, o.P) < Vector2.Distance(p.Pos, o.P)) { p.StillT += dt; return; }
            var car = sim.Traffic != null ? sim.Traffic.Into(p.Pos, np, p.Radius) : null;
            if (car != null)
            {   // never into a car. A car that stopped for this person with its nose at the zebra would wait for ever while the
                // person waits for it: after 2 s the person steps sideways along the zebra, away from the car, and walks round it
                p.StillT += dt; p.Status = "WAITING: CAR";
                if (p.StillT > 2)
                {
                    float f, sd; Motion.Relative(p, car.Pos, out f, out sd);
                    float l2 = Motion.Toward(p.Lat, sd > 0 ? -p.MaxLat : p.MaxLat, 1.0f * (float)dt); var q = Motion.Preview(p, 0, l2);
                    if (Math.Abs(l2 - p.Lat) > 1e-4f && sim.Traffic.Into(p.Pos, q, p.Radius) == null && !sim.Robots.Any(r => !IsParked(r) && Vector2.Distance(q, r.Pos) < r.Radius + p.Radius))
                    { p.Lat = l2; p.LatTarget = l2; p.Place(); p.Status = "STEPPING AROUND A CAR"; }
                }
                return;
            }
            // [UNITY CHANGE] no person-to-person collision check: people never stop one another
            bool moved = ds > 1e-4f || Math.Abs(lat - p.Lat) > 1e-4f;
            int leg0 = p.Leg; float s0 = p.S, lat0 = p.Lat; bool cr0 = p.Crossing; var p0 = p.Pos;
            p.Lat = lat;
            bool done = Motion.Advance(p, ds);
            if (!done)
            {
                p.Place();
                foreach (var r in sim.Robots)   // the real new spot (a walkway joint can shift it from the preview): never into a robot
                    if (!IsParked(r) && Vector2.Distance(p.Pos, r.Pos) < r.Radius + p.Radius && Vector2.Distance(p.Pos, r.Pos) < Vector2.Distance(p0, r.Pos))
                    { p.Leg = leg0; p.S = s0; p.Lat = lat0; p.Crossing = cr0; p.Place(); p.StillT += dt; p.WaitT += dt; p.Status = "WAITING: ROBOT"; return; }
            }
            if (done) { p.Pos = np; p.Trips++; if (p.Technician) sim.Incidents.CrewRouteEnd(p); else if (p.Exiting) sim.People.Exit(p); else sim.People.NewTrip(p); }
            p.StillT = moved ? 0 : p.StillT + dt;
        }
    }
}
