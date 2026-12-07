// One delivery robot's own navigation and local safety (works with or without the City Grid), ported from V6 realRobotStep:
// sensors (obstacles, anonymous people counts), Grid instructions (ON), lane holds, curb-ramp keep-clear, walk signals,
// obstacles, people first (step aside / back off / turn back), head-on stand-offs, never into a person or a car.
// Route planning is WalkNetwork.Plan; the Grid is CityGridCoordinator; RobotRoutes bridges the two.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using STP.Core.Grid;
using STP.Core.Nav;

namespace STP.Core.Sim
{
    public static class RobotController
    {
        public const double UprightS = 1.2;   // seconds the technician takes to set an overturned robot upright (shown)
        public static void Step(Simulation sim, Robot r, double dt)
        {
            var cfg = sim.Cfg; bool P = sim.Grid.On;
            if (r.Wait > 0) { r.Wait -= dt; r.Status = "WAITING TO START"; return; }   // scripted start delay (tests / scenes)
            sim.Grid.Heartbeat(r, sim.Time);
            if (r.Dwell > 0) { r.Dwell -= dt; r.StillT += dt; if (r.Dwell <= 0) sim.Delivery.DwellDone(r); return; }
            if (!r.HasRoute) { r.StillT += dt; r.Status = r.Life == RobotLife.Available ? "AVAILABLE AT " + (r.DockedAt != null ? r.DockedAt.Name : "?") : "WAITING"; return; }
            if (r.OpCtl) { sim.Operator.Step(r, dt); return; }   // City operator remote driving (Phase 5)
            if (r.Repair >= 0) { Hold(r, dt, "UNDER REPAIR " + Math.Round(r.Repair * 100) + " %"); return; }
            if (r.Tipped) { Hold(r, dt, "OVERTURNED: CANNOT MOVE"); return; }
            if (sim.Time - r.UprightT < UprightS) { Hold(r, dt, "SET UPRIGHT: SELF-CHECK"); return; }   // [UNITY CHANGE 2026-12-03] being set upright: still until it stands
            if (r.Fault == "motor") { Hold(r, dt, "STOPPED: DRIVE MOTOR FAULT"); return; }
            if (!r.Connected) { Hold(r, dt, "OFFLINE: NOT SHARING STATUS"); return; }
            if (r.FaultUntil > sim.Time) { Hold(r, dt, "STOPPED: NAVIGATION FAULT"); return; }
            RobotRoutes.Refresh(sim, r);

            // 0. sensors (1 Hz): anonymous people counts per street segment; slower among people (protocol ON)
            r.SenseT -= dt;
            if (r.SenseT <= 0)
            {
                r.SenseT = 1;
                int near = 0; var crowd = new Dictionary<string, int>();
                foreach (var p in sim.Peds)
                {
                    float d = Vector2.Distance(p.Pos, r.Pos); if (d < 4) near++;
                    if (d < cfg.RobotSensorRange && p.HasRoute && p.Edge.Kind == EdgeKind.Along) { int n; crowd.TryGetValue(p.Edge.Seg, out n); crowd[p.Edge.Seg] = n + 1; }
                }
                r.Speed = r.BaseSpeed * (P && sim.Grid.C.CrowdAware ? (near >= 6 ? .45f : near >= 3 ? .7f : 1f) : 1f);   // [V6]
                if (P && r.GridRoute != null && r.GridRoute.Count > 0)
                {   // report the segment it is on, and the next one only once its start is in sensor range (unseen ≠ empty)
                    var w = RobotRoutes.Where(sim, r); var cw = new List<(string, int)>(); var cur = r.GridRoute[w.ri];
                    int c0; crowd.TryGetValue(cur.E, out c0); cw.Add((cur.E, c0));
                    if (w.ri + 1 < r.GridRoute.Count && (1 - w.prog) * r.Edge.Length < cfg.RobotSensorRange) { var nx = r.GridRoute[w.ri + 1].E; int c1; crowd.TryGetValue(nx, out c1); cw.Add((nx, c1)); }
                    sim.Grid.Observe(r.Id, cw, null, null);
                }
            }

            // 1. Grid instructions (ON)
            if (P)
            {
                var ins = sim.Grid.Instruction(r.Id);
                if (ins != null && ins.Seq != r.InsSeq)
                {
                    r.InsSeq = ins.Seq; sim.Grid.Ack(r.Id, ins.Seq, !r.Rogue);
                    if (!r.Rogue)   // a rogue robot's firmware confirms but ignores the Grid (Compliance Monitoring)
                    {
                        if (ins.Cmd == GridCmd.Reroute) FollowReroute(sim, r, ins);
                        else if (ins.Cmd == GridCmd.Hold) r.Hold = ins; else r.Hold = null;
                    }
                }
            }
            else r.Hold = null;
            if (!r.HasRoute) return;

            // 2. Grid hold: wait beside the lane entrance until the slot is granted (never inside the lane), or before a crowd
            r.AtHold = false;
            if (r.Hold != null)
            {
                if (r.Hold.Unit != null)
                {
                    var u = sim.Grid.G.Units[r.Hold.Unit];
                    if (r.Edge.Kind == EdgeKind.Along && r.Edge.Seg == u.Seg) r.Hold = null;   // already in it: carry on through
                    else
                    {
                        int leg; float d = RobotRoutes.DistToLeg(r, (i, e) => e.Kind == EdgeKind.Along && e.Seg == u.Seg, 40, out leg);
                        if (leg < 0) { if (!r.GridRoute.Any(s => s.E == u.Seg)) r.Hold = null; }
                        else if (d < 2) { r.AtHold = true; PullOver(r, dt, sim); Hold(r, dt, "YIELDING: WAITING FOR THE LANE (GRID)"); return; }
                    }
                }
                else if (r.Hold.HoldLabel == CityGridCoordinator.OperatorHoldLabel) { r.AtHold = true; PullOver(r, dt, sim); Hold(r, dt, "HOLDING: CITY OPERATOR INSTRUCTION"); return; }
                else { r.AtHold = true; Hold(r, dt, "WAITING: CROWD AHEAD (GRID)"); return; }
            }

            // 2b. backed out of a lane with no way round: wait beside its entrance until it is empty, then go again
            if (r.WaitClear != null)
            {
                string ws = r.WaitClear;
                if (r.Leg > r.WaitLeg) r.WaitClear = null;
                else if (r.Leg == r.WaitLeg && r.LegEnd - r.S < 0.3f)
                {
                    if (sim.Robots.Any(o => o != r && o.HasRoute && o.Wait <= 0 && o.Edge.Kind == EdgeKind.Along && o.Edge.Seg == ws)) { PullOver(r, dt, sim); Hold(r, dt, "WAITING: LANE CLEARING"); return; }
                    r.WaitClear = null;
                }
            }

            // 3. curb ramp ahead (the kerb end of a zebra): wait 1–3 m BEHIND the ramp, never on it — on red, while people
            //    use or approach it, or while another robot is on it (V6 REAL_CURB; works ON and OFF)
            if (r.Edge.Kind != EdgeKind.Crossing)
            {
                int leg; float d = RobotRoutes.DistToLeg(r, (i, e) => e.Kind == EdgeKind.Crossing, (float)cfg.RampZone + 3.5f, out leg);
                float z = (float)cfg.RampZone;
                if (leg >= 0 && d <= z + 3 && d >= z + 1)
                {
                    var ze = r.Net.Edges[r.Route[leg].Edge]; var ramp = ze.Pts[0];
                    if (ze.Signalised && !WalkOK(sim, r, ze)) { Hold(r, dt, "WAITING: RED SIGNAL (RAMP KEPT CLEAR)"); return; }
                    bool busy = sim.Peds.Any(p => !(p.WaitT > 1) && p.StillT < 1 && Vector2.Distance(p.Pos, ramp) < cfg.RampPeople)
                             || sim.Robots.Any(o => o != r && o.HasRoute && Vector2.Distance(o.Pos, ramp) < 3);
                    if (busy) { Hold(r, dt, "WAITING: KEEPING THE CURB RAMP CLEAR"); sim.Stats.RampWaitT += dt; return; }
                }
            }
            // signalised zebra: the kerb is the last stop (a robot caught past the ramp as the light changes)
            if (!Motion.MayCross(sim, r)) { Hold(r, dt, "WAITING: RED SIGNAL"); return; }

            // 4. obstacle on the route ahead (own sensors, 25 m): report it (ON), stop before it, then plan around it
            Obstacle ob; float dOb = Motion.ObstacleAhead(r, sim.Obstacles, (float)cfg.RobotSensorRange, out ob);
            if (ob != null && !r.KnownBlocked.Contains(ob.Edge)) sim.Grid.ObserveObstacle(r, sim.RobotNet.Edges[ob.Edge].Seg, sim.Time);
            if (ob != null && dOb <= cfg.RobotObstacleStop)
            {
                Hold(r, dt, "STOPPED: OBSTACLE AHEAD"); r.BlockT += dt;
                if (r.BlockT > cfg.RobotReplanAfter && !r.Rogue)
                {
                    r.KnownBlocked.Add(ob.Edge); var tw = sim.RobotNet.Edges[ob.Edge].Twin; if (tw >= 0) r.KnownBlocked.Add(tw);
                    if (sim.Delivery.Replan(r)) { r.BlockT = 0; sim.Stats.OwnReplans++; sim.Event("ROBOT", r.Label + " plans around " + ob.Label + " (own sensors)"); if (P) sim.Grid.LocalReplan(r.Id); }
                }
                return;
            }

            // 5. people and robots right in front; a robot coming the other way (head-on)
            Agent blocker = null; Robot headOn = null; float bf = float.MaxValue, bSide = 0;
            foreach (var p in sim.Peds)
            {
                float f, s; Motion.Relative(r, p.Pos, out f, out s);
                float sp = r.Radius + (float)cfg.RobotPersonSpace;   // body + social clearance: a small robot still keeps its distance from people
                if (f > 0 && f < cfg.RobotLookAhead + sp + p.Radius && Math.Abs(s) < sp + p.Radius + 0.15f && f < bf) { bf = f; blocker = p; bSide = s; }
            }
            foreach (var o in sim.Robots)
            {
                if (o == r || PedestrianController.IsParked(o) || o.Wait > 0) continue;
                float f, s; Motion.Relative(r, o.Pos, out f, out s); bool same = Vector2.Dot(o.Dir, r.Dir) > 0;
                if (same && f > 0 && f < 1.3f + r.Radius + o.Radius && Math.Abs(s) < r.Radius + o.Radius && f < bf) { bf = f; blocker = o; bSide = s; headOn = null; }
                else if (!same && f > 0 && f < 1.8f + r.Radius && Math.Abs(s) < r.Radius + o.Radius && f < bf)
                {   // a robot coming the other way: two robots cannot pass on a walkway too narrow for both (V6: narrow lanes);
                    // elsewhere both keep to their right and pass
                    if (TooNarrow(sim, r, o)) { bf = f; blocker = o; bSide = s; headOn = o; }
                    else if (Math.Abs(r.LatTarget + r.MaxLat) > 0.01f) { r.LatTarget = -r.MaxLat; r.Flash = "PASSING A ROBOT (KEEPING RIGHT)"; r.FlashUntil = sim.Time + 2; }
                }
            }
            if (blocker == null && !r.Rogue)
            {   // people first: a dense crowd around and ahead (≥ 4 people within 2.5 m, 2+ in front) is never pushed through, even
                // where a small robot would fit between people — the nearest person ahead counts as blocking (stop, step aside, give way)
                int around = 0, ahead = 0; Pedestrian first = null; float ff = float.MaxValue, fs = 0;
                foreach (var p in sim.Peds)
                {
                    if (Vector2.DistanceSquared(p.Pos, r.Pos) > 2.5f * 2.5f) continue; around++;
                    float f, s; Motion.Relative(r, p.Pos, out f, out s); if (f > 0.2f) { ahead++; if (f < ff) { ff = f; first = p; fs = s; } }
                }
                if (around >= 4 && ahead >= 2) { blocker = first; bf = ff; bSide = fs; }
            }
            if (headOn != null && blocker == headOn)
            {
                r.HeadOnT += dt; GridEdge ge; bool narrow = r.Edge.Kind == EdgeKind.Along && sim.Grid.G.Edges.TryGetValue(r.Edge.Seg, out ge) && ge.Unit != null;
                if (narrow) sim.Stats.HeadOnT += dt / 2;
                Hold(r, dt, "STOPPED: ROBOT HEAD-ON" + (narrow ? " IN NARROW LANE" : ""));
                bool iBack = Disabled(sim, headOn) || !(r.BackT > sim.Time - 20) && (headOn.BackT > sim.Time - 20 || r.Id > headOn.Id);   // a stopped / broken robot cannot back out   // whoever backed out recently is not chosen again (no ping-pong)
                if (r.HeadOnT > (P ? 4 : 15) && iBack)
                {   // ON: the Grid backs one out at once; OFF: a long stand-off until one company's robot gives up
                    if (P) foreach (var q in sim.Robots)
                        {   // the queue behind it backs out too, so it has room
                            if (q == r || q == headOn || !q.HasRoute || q.Wait > 0) continue; float f, s; Motion.Relative(r, q.Pos, out f, out s);
                            if (f < 0 && f > -8 && Math.Abs(s) < 1.5f && Vector2.Dot(q.Dir, r.Dir) > 0 && TurnBack(sim, q, "BACKING OUT: GRID INSTRUCTION (QUEUE)")) { q.HeadOnT = 0; q.BlockT = 0; q.BackT = sim.Time; }
                        }
                    if (TurnBack(sim, r, P ? "BACKING OUT: GRID INSTRUCTION" : "BACKING OUT AFTER A LONG STAND-OFF"))
                    {
                        r.HeadOnT = 0; r.BackT = sim.Time; sim.Stats.Untangled++;
                        if (P) sim.Grid.Emit("DECIDE", "Head-on: Grid backed " + r.Label + " out so " + headOn.Label + " can pass.", r.Id, r.Company == "M" ? "Meituan" : "Ele.me", "backing out", "decide");
                    }
                }
                return;
            }
            r.HeadOnT = Math.Max(0, r.HeadOnT - dt);
            float speed = r.Speed;
            if (blocker != null)
            {
                r.BlockT += dt;
                if (blocker is Pedestrian && r.BlockT > cfg.RobotStepAsideAfter && Math.Abs(r.LatTarget - Home(sim, r)) < 0.01f)   // sidewalks, corners and zebras alike
                {   // people first: move to the side away from the person, if the sidewalk leaves enough room
                    float need = r.Radius + (float)cfg.RobotPersonSpace + blocker.Radius + 0.15f, pl = r.Lat + bSide;
                    foreach (float cand in new[] { -Math.Sign(bSide == 0 ? 1 : bSide) * r.MaxLat, Math.Sign(bSide == 0 ? 1 : bSide) * r.MaxLat })
                        if (Math.Abs(cand - pl) >= need || Math.Abs(cand) + (r.Edge.Width / 2 - blocker.Radius - 0.1f) >= need) { r.LatTarget = cand; break; }   // room now, or once the person also moves to the other edge
                }
                var bo = blocker as Robot;
                if (bo != null && Disabled(sim, bo) && r.BlockT > cfg.RobotReplanAfter + 2 && Math.Abs(r.LatTarget - r.Lat) < 0.05f && !r.Rogue)
                {   // a broken-down robot ahead and no room to pass: treat it like an obstacle and plan around it
                    r.KnownBlocked.Add(r.Route[r.Leg].Edge); if (r.Edge.Twin >= 0) r.KnownBlocked.Add(r.Edge.Twin);
                    if (TurnBack(sim, r, "TURNING BACK: STOPPED ROBOT AHEAD")) { r.BlockT = 0; sim.Stats.OwnReplans++; return; }
                }
                if (bo != null && r.WaitClear != null) PullOver(r, dt, sim);   // queueing to re-enter a lane: keep to the side too
                else if (bo != null && (bo.StillT > 1 || bo.WaitClear != null) && r.BlockT > 1 && Math.Abs(r.LatTarget - r.Lat) < 0.05f)
                {   // a robot waiting at the side (pulled over / queueing): overtake it on the other side if the walkway is wide enough
                    foreach (float cand in new[] { r.MaxLat, -r.MaxLat })
                        if (Math.Abs(cand - bo.Lat) >= r.Radius + bo.Radius + 0.05f && Math.Abs(cand - r.Lat) > 0.05f) { r.LatTarget = cand; break; }
                }
                var bp = blocker as Pedestrian;
                if (bp != null && (bp.StayUntil > sim.Time && r.BlockT > 20 || bp.WaitT > 3 && r.BlockT > 5) && !r.Rogue)
                {   // a standing crowd, or a person who is waiting for this robot to get out of the way: the robot gives way (V6)
                    if (TurnBack(sim, r, "TURNING BACK: CROWD BLOCKS THE SIDEWALK")) { r.BlockT = 0; if (!P) sim.Stats.OwnReplans++; return; }
                }
                if (bp != null && r.BlockT > cfg.RobotYieldGiveUp && !r.Rogue)
                {   // [UNITY CHANGE] people keep milling round the robot (none stands still long enough for the rules above):
                    // after a long yield the robot gives way anyway and takes another route
                    if (TurnBack(sim, r, "TURNING BACK: MAKING ROOM FOR A PEDESTRIAN")) { r.BlockT = 0; r.StillT = 0; if (!P) sim.Stats.OwnReplans++; return; }
                }
                if (bp != null && r.BlockT > 6 && blocker.StillT > 3 && r.S > r.Route[r.Leg].From + 0.05f)
                {   // people first: the person is waiting for the robot → back off along the walkway to make room
                    float back = Math.Min(0.5f * r.Speed * (float)dt, r.S - r.Route[r.Leg].From);
                    float sB = r.S; var pB = r.Pos; r.S -= back; r.Place();
                    if (!Clear(sim, r, pB)) { r.S = sB; r.Place(); Hold(r, dt, "YIELDING TO PEDESTRIAN"); return; }   // never backs into someone behind it
                    r.Status = "BACKING OFF: MAKING ROOM"; return;
                }
                if (Math.Abs(r.Lat - r.LatTarget) < 0.05f) { Hold(r, dt, bp != null ? "YIELDING TO PEDESTRIAN" : "WAITING: ROBOT AHEAD"); return; }
                speed = 0;   // stepping aside on the spot
                r.Status = bp != null ? "STEPPING ASIDE FOR A PEDESTRIAN" : "PASSING A WAITING ROBOT";
            }
            else
            {
                r.BlockT = 0;
                // [UNITY CHANGE] lane discipline: on its own line it follows it (Home); after passing / stepping aside it returns after 2 s
                float home = Home(sim, r);
                if (Math.Abs(r.LatTarget - r.HomeLat) < 0.05f) { r.LatTarget = home; r.WaitT = 0; }
                else if (r.StillT <= 0) { r.WaitT += dt; if (r.WaitT > 2) { r.LatTarget = home; r.WaitT = 0; } }
                r.HomeLat = home;
                r.Status = r.Flash != null && sim.Time < r.FlashUntil ? r.Flash : r.Life == RobotLife.Delivering ? "DELIVERING" : r.Life == RobotLife.Returning ? "RETURNING" : r.Life == RobotLife.Assigned ? "TO PICKUP" : "MOVING";
            }

            // 6. move (never into a person or a car), capped at the kerb of a zebra that is not yet allowed
            float ds = speed * (float)dt;
            if (r.Leg + 1 < r.Route.Count && sim.RobotNet.Edges[r.Route[r.Leg + 1].Edge].Kind == EdgeKind.Crossing) ds = Math.Min(ds, r.LegEnd - r.S);
            float latT = r.LatTarget;
            if (r.Leg + 1 < r.Route.Count && !(r.Edge.Kind == EdgeKind.Along && sim.RobotNet.Edges[r.Route[r.Leg + 1].Edge].Kind == EdgeKind.Along) && r.LegEnd - r.S < 2f)
            {   // [UNITY CHANGE] onto a corner / zebra only from the centre line (their ends meet the walkway there): no sideways jump
                latT = 0; if (Math.Abs(r.Lat) > 0.15f) ds = Math.Min(ds, Math.Max(0, r.LegEnd - r.S - 0.05f));
            }
            float lat = Motion.Toward(r.Lat, latT, 1.0f * (float)dt);
            var np = Motion.Preview(r, ds, lat);
            foreach (var p in sim.Peds)
                if (Vector2.Distance(np, p.Pos) < r.Radius + p.Radius && Vector2.Distance(np, p.Pos) < Vector2.Distance(r.Pos, p.Pos))
                {   // people first: a person beside / across its path. If they are waiting for the robot too (mutual wait), the robot
                    // gives way after 8 s: it turns back and takes another route (timed by its own standing time, because the
                    // look-ahead blocker can flicker on and off while both wait)
                    if (p.StillT > 3 && r.StillT > 8 && !r.Rogue && TurnBack(sim, r, "TURNING BACK: MAKING ROOM FOR A PEDESTRIAN")) { r.BlockT = 0; r.StillT = 0; return; }
                    Hold(r, dt, "YIELDING TO PEDESTRIAN"); return;
                }
            if (sim.Traffic != null && sim.Traffic.Into(r.Pos, np, r.Radius) != null) { Hold(r, dt, "WAITING: CAR"); return; }   // never into a car
            bool moved = ds > 1e-4f || Math.Abs(lat - r.Lat) > 1e-4f;
            int leg0 = r.Leg; float s0 = r.S, lat0 = r.Lat; bool cr0 = r.Crossing; var p0 = r.Pos;
            r.Lat = lat;
            bool done = Motion.Advance(r, ds);
            if (done) r.Pos = np;
            if (!done)
            {
                r.Place();
                foreach (var p in sim.Peds)   // the real new spot (a walkway joint can shift it from the preview): never into a person
                    if (Vector2.Distance(r.Pos, p.Pos) < r.Radius + p.Radius && Vector2.Distance(r.Pos, p.Pos) < Vector2.Distance(p0, p.Pos))
                    { r.Leg = leg0; r.S = s0; r.Lat = lat0; r.Crossing = cr0; r.Place(); Hold(r, dt, "YIELDING TO PEDESTRIAN"); return; }
            }
            r.StillT = moved ? 0 : r.StillT + dt;
            if (done) sim.Delivery.Arrived(r);
        }

        const float BackOutRoom = 10;   // [ASSUMPTION] m onto the street a robot backs out to (room for a queue of two to wait pulled over past the corner)

        static void Hold(Robot r, double dt, string why) { r.Status = why; r.StillT += dt; }

        /// <summary>[UNITY CHANGE] Robot lane discipline: everywhere on the map a moving robot keeps to the right-hand part of its
        /// walkway (in its direction of travel), RobotEdgeGap from the edge, so people can tell where robots will be and pass
        /// on the left. Where the walkway leaves less than RobotPassRoom beside the robot for a person, it keeps to the middle.
        /// Robots still move off this line to pass, give way or pull over, and come back to it afterwards.</summary>
        public static float Home(Robot r) => Home(null, r);
        public static float Home(Simulation sim, Robot r)
        {
            if (!r.HasRoute || r.Edge.Kind != EdgeKind.Along) return 0;   // corners and zebras: the centre line (they join the walkways there)
            GridEdge ge; if (sim != null && sim.Grid.G != null && sim.Grid.G.Edges.TryGetValue(r.Edge.Seg, out ge) && ge.Unit != null) return 0;   // a one-robot lane (Grid unit): single file down the middle
            float keep = Math.Max(0, r.MaxLat - RobotEdgeGap);
            float free = r.Edge.Width / 2 + keep - r.Radius;   // free width on the robot's left once it keeps right
            if (free < RobotPassRoom) return 0;
            // approaching a corner / zebra (or just off one): ease to the centre line over the last / first JoinTaper metres
            var leg = r.Route[r.Leg]; float k = 1;
            if (r.Leg + 1 < r.Route.Count && r.Net.Edges[r.Route[r.Leg + 1].Edge].Kind != EdgeKind.Along) k = Math.Min(k, (leg.To - r.S) / JoinTaper);
            if (r.Leg > 0 && r.Net.Edges[r.Route[r.Leg - 1].Edge].Kind != EdgeKind.Along) k = Math.Min(k, (r.S - leg.From) / JoinTaper);
            return -keep * Math.Max(0, Math.Min(1, k));
        }
        public const float RobotEdgeGap = 0.25f, RobotPassRoom = 0.9f, JoinTaper = 5f;   // [ASSUMPTION] m from the walkway edge; m a passing person needs beside a robot; m to ease to / from the centre line at a corner or zebra

        /// <summary>A robot that cannot move by itself (fault, overturned, offline, under repair).</summary>
        public static bool Disabled(Simulation sim, Robot o) => o.Tipped || o.Fault != null || !o.Connected || o.FaultUntil > sim.Time || o.Repair >= 0;

        /// <summary>Waiting robots pull over to their right-hand edge of the walkway so others can pass (V6 pull-over spot).</summary>
        static void PullOver(Robot r, double dt, Simulation sim = null)
        {
            r.LatTarget = -r.MaxLat; float l0 = r.Lat; var p0 = r.Pos; r.Lat = Motion.Toward(r.Lat, r.LatTarget, 1.0f * (float)dt); r.Place();
            if (sim != null && !Clear(sim, r, p0)) { r.Lat = l0; r.Place(); }   // never sideways into a person
        }

        /// <summary>The robot's new position (already placed) moves no closer to anyone it would touch (from old position p0).</summary>
        static bool Clear(Simulation sim, Robot r, Vector2 p0)
        {
            foreach (var p in sim.Peds) { float d = Vector2.Distance(r.Pos, p.Pos); if (d < r.Radius + p.Radius && d < Vector2.Distance(p0, p.Pos)) return false; }
            return true;
        }

        /// <summary>Two robots meeting here cannot pass: both on the same walkway (or its twin) and it is a Grid unit (narrow lane)
        /// or too narrow for two robot bodies side by side.</summary>
        static bool TooNarrow(Simulation sim, Robot r, Robot o)
        {
            if (!o.HasRoute || r.Edge.Kind != EdgeKind.Along || o.Edge.Kind != EdgeKind.Along || o.Edge.Seg != r.Edge.Seg) return false;
            if (o.Route[o.Leg].Edge != r.Route[r.Leg].Edge && o.Route[o.Leg].Edge != r.Edge.Twin) return false;   // other sidewalk of the street
            GridEdge ge; bool unit = sim.Grid.G != null && sim.Grid.G.Edges.TryGetValue(r.Edge.Seg, out ge) && ge.Unit != null;
            return unit || 2 * r.MaxLat < r.Radius + o.Radius;
        }

        static bool WalkOK(Simulation sim, Robot r, WalkEdge zebra)
        {
            double left = sim.Signals.WalkLeft(zebra.Node, zebra.Seg, sim.Time), need = zebra.Length / Math.Max(0.1f, r.Speed) + 1;
            return left >= Math.Max(need, sim.Cfg.MinWalkLeft);
        }

        /// <summary>V6 realReplanFromHere: turn back on the current walkway (or go on) avoiding it, to the same target.</summary>
        public static bool TurnBack(Simulation sim, Robot r, string why)
        {
            if (!r.HasRoute) return false;
            var e = r.Edge; var avoid = new HashSet<int>(r.KnownBlocked) { r.Route[r.Leg].Edge }; if (e.Twin >= 0) avoid.Add(e.Twin);
            var here = new WalkNetwork.Spot { Edge = r.Route[r.Leg].Edge, At = r.S };
            // still at the very start of this leg (e.g. at the kerb of a zebra): plan from the end of the previous leg — a plan
            // cannot start on the edge it must avoid (this left a robot and a person waiting for each other for minutes)
            bool atStart = r.Leg > 0 && r.S - r.Route[r.Leg].From < 0.3f; var oldPos = r.Pos;
            if (atStart) here = new WalkNetwork.Spot { Edge = r.Route[r.Leg - 1].Edge, At = r.Route[r.Leg - 1].To };
            var plan = RobotRoutes.PlanAware(sim, here, r.Target, avoid);
            if (atStart && (plan == null || plan.Count == 0)) { here = new WalkNetwork.Spot { Edge = r.Route[r.Leg].Edge, At = r.S }; atStart = false; plan = RobotRoutes.PlanAware(sim, here, r.Target, avoid); }
            bool viaSame = false;
            int waitLeg = -1;
            if ((plan == null || plan.Count == 0) && e.Kind == EdgeKind.Along && e.Twin >= 0)
            {   // no way round: reverse out of the lane and a few metres onto the street it came from (where robots can pass),
                // wait there until the lane is empty, then turn round and go through again
                var net = sim.RobotNet; var legs = new List<RouteLeg> { new RouteLeg(e.Twin, e.Length - r.S, e.Length) };
                int place = net.Edges[e.Twin].To; float got = 0;
                for (int guard = 0; guard < 4 && got < BackOutRoom; guard++)
                {
                    int pick = -1;
                    foreach (var oi in net.Out[place]) { var o = net.Edges[oi]; if (o.Kind == EdgeKind.Crossing || (o.Kind == EdgeKind.Along && o.Seg == e.Seg)) continue; if (pick < 0 || (net.Edges[pick].Kind != EdgeKind.Along && o.Kind == EdgeKind.Along)) pick = oi; }
                    if (pick < 0) break;
                    var oe = net.Edges[pick]; float take = oe.Kind == EdgeKind.Along ? Math.Min(oe.Length, BackOutRoom - got) : oe.Length;
                    legs.Add(new RouteLeg(pick, 0, take)); got += oe.Kind == EdgeKind.Along ? take : 0;
                    if (take < oe.Length) break; place = oe.To;
                }
                var last = legs[legs.Count - 1];
                var rest = RobotRoutes.PlanAware(sim, new WalkNetwork.Spot { Edge = last.Edge, At = last.To }, r.Target, r.KnownBlocked);
                if (rest != null && rest.Count > 0) { waitLeg = legs.Count - 1; plan = legs; plan.AddRange(rest); viaSame = true; }
            }
            if (plan == null || plan.Count == 0) return false;
            if (viaSame) { r.WaitClear = e.Seg; r.WaitLeg = waitLeg; } else r.WaitClear = null;
            float lat = r.Lat; r.SetRoute(plan); r.Lat = plan[0].Edge == here.Edge ? lat : -lat; r.LatTarget = r.HomeLat = Home(sim, r);
            if (atStart) r.KeepSpot(oldPos); r.Place();   // same spot, now on the previous walkway's end
            r.Flash = why; r.FlashUntil = sim.Time + 3;
            if (sim.Grid.On && !r.Rogue) sim.Grid.LocalReplan(r.Id);
            return true;
        }

        /// <summary>Follow a Grid reroute (V6 realRobotStep 'reroute').</summary>
        static void FollowReroute(Simulation sim, Robot r, GridInstruction ins)
        {
            var g = sim.Grid; var curSeg = r.Edge.Kind == EdgeKind.Along ? r.Edge.Seg : null;
            bool curBlocked = curSeg != null && g.Status(curSeg) == SegStatus.Blocked;
            if (ins.FromCurrent || curBlocked)
            {   // turn back / re-plan from here around what is blocked
                var here = new WalkNetwork.Spot { Edge = r.Route[r.Leg].Edge, At = r.S };
                var plan = RobotRoutes.PlanAware(sim, here, r.Target, r.KnownBlocked);
                if (plan != null && plan.Count > 0)
                {
                    float lat = r.Lat; r.SetRoute(plan); r.Lat = plan[0].Edge == here.Edge ? lat : -lat; r.Place(); sim.Stats.Reroutes++; r.Flash = "REROUTING: GRID INSTRUCTION"; r.FlashUntil = sim.Time + 3;
                    g.LocalReplan(r.Id);
                }
                return;
            }
            // keep to the instructed streets (plus the ones already driven, and the one its destination is on)
            var allowed = new HashSet<string>(ins.Route.Select(s => s.E));
            foreach (var s in r.GridRoute.Take(RobotRoutes.Where(sim, r).ri + 1)) allowed.Add(s.E);
            allowed.Add(sim.RobotNet.Edges[r.Target.Edge].Seg);
            var p2 = RobotRoutes.PlanVia(sim, r, allowed, RobotRoutes.Aware(sim));
            if (p2 == null || p2.Count == 0)
            {   // the instructed streets have no walkable connection at sidewalk level: plan its own way round with the shared status
                var here = new WalkNetwork.Spot { Edge = r.Route[r.Leg].Edge, At = r.S };
                var own = RobotRoutes.PlanAware(sim, here, r.Target, r.KnownBlocked);
                if (own != null && own.Count > 0) { float l1 = r.Lat; r.SetRoute(own); r.Lat = own[0].Edge == here.Edge ? l1 : -l1; r.Place(); sim.Stats.Reroutes++; }
                g.LocalReplan(r.Id);   // superseded by its own safe plan, not disobeyed
                return;
            }
            float l0 = r.Lat; int e0 = r.Route[r.Leg].Edge; r.SetRoute(p2); r.Lat = p2[0].Edge == e0 ? l0 : -l0; r.Place(); RobotRoutes.Refresh(sim, r);   // same spot: on the twin walkway the side flips
            var w = RobotRoutes.Where(sim, r); var tail = r.GridRoute.Skip(w.ri + 1).ToList();
            g.Adopt(r.Id, ins.Seq, tail.Count > 0 ? tail : r.GridRoute.Skip(w.ri).ToList());
            sim.Stats.Reroutes++; r.Flash = "REROUTING: GRID INSTRUCTION"; r.FlashUntil = sim.Time + 3;
        }
    }
}
