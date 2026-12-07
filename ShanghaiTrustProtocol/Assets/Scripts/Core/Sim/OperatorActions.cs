// Phase 5 — City operator actions (V6 operator.js): inspect, request fresh observations, manual control (take / drive /
// return, local safety always on), dispatch recovery personnel, notify / escalate the company, verify a resolution, flag
// conflicting reports. The operator UI only READS GridKnowledge (robot reports) and incident records; these methods are the
// commands it sends. Every check that decides whether an action is allowed uses what the Grid knows (link state and age of
// the last report), never hidden simulation state the operator could not know — except the robot's own physical response.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using STP.Core.Grid;
using STP.Core.Nav;

namespace STP.Core.Sim
{
    public struct OpResult { public bool Ok; public string Why; public OpResult(bool ok, string why) { Ok = ok; Why = why; } }

    public sealed class OperatorActions
    {
        readonly Simulation sim;
        public Robot Controlled { get; private set; }
        public string Message;                 // last action result, shown in the Console
        public double ManualSpeed = 1.2;       // [ASSUMPTION] m/s under remote driving (slower than autonomous)
        public OperatorActions(Simulation sim) { this.sim = sim; }

        Robot R(int id) => sim.Robots.FirstOrDefault(r => r.Id == id && !r.Gone);
        RobotView View(int id) => GridKnowledge.Robots(sim.Grid, sim.Time).FirstOrDefault(v => v.Id == id);

        /// <summary>V6 opCanManual.</summary>
        public OpResult CanManual(int id)
        {
            var r = R(id); var v = View(id);
            if (r == null) return new OpResult(false, "Robot is not on the street.");
            if (r.OpCtl) return new OpResult(false, "Already under your manual control.");
            if (!sim.Grid.On) return new OpResult(false, "Protocol OFF: there is no shared control link.");
            if (v == null || v.Link != Link.Connected || !r.Connected) return new OpResult(false, "Disconnected: there is no control link. Dispatch recovery personnel.");
            if (r.Tipped) return new OpResult(false, "Overturned: it cannot move. Dispatch recovery personnel.");
            if (r.Fault == "motor") return new OpResult(false, "Drive motor fault: physically unable to move. Dispatch recovery personnel.");
            if (r.Crew != null) return new OpResult(false, "People are handling this robot on site.");
            if (!r.HasRoute) return new OpResult(false, "Parked at a restaurant: nothing to drive.");
            if (v.Age > 1.5) return new OpResult(false, "Telemetry is outdated. Request a fresh observation first.");
            var ab = sim.Incidents.AbnormalWhy(r); if (ab != null) return new OpResult(true, "Grid flagged: " + ab + ".");
            var lw = IncidentManager.LegitWhy(r);
            return new OpResult(false, "Operating normally" + (lw != null ? " (" + lw + ")" : "") + ": manual control is only for robots the Grid flags as stuck.");
        }

        /// <summary>V6 opTake.</summary>
        public OpResult Take(int id)
        {
            var c = CanManual(id); if (!c.Ok) return Say(c);
            var r = R(id); if (Controlled != null && Controlled != r) Return(Controlled.Id);
            Controlled = r; r.OpCtl = true; r.OpMoved = 0; r.OpFwd = r.OpSide = 0; r.Hold = null;
            sim.Grid.LocalReplan(r.Id);
            var inc = sim.Incidents.OpenFor(r); if (inc != null) { inc.ManualT = sim.Time; sim.Incidents.Log(inc, "recovery", "Operator took manual control of " + r.Label + "."); }
            sim.Grid.Emit("OPERATOR", "City operator took manual control of " + r.Label + ". Collision avoidance, pedestrian safety and signals stay active.", r.Id, IncidentManager.CoName(r.Company), "manual control", "alert");
            return Say(new OpResult(true, "You are driving " + r.Label + " (W/S along the walkway, A/D across it). Safety stops stay on. Return it to autonomous when it is clear."));
        }

        /// <summary>V6 opReturn: back to autonomous; a navigation fault clears once it was moved ≥ 1 m.</summary>
        public OpResult Return(int id)
        {
            var r = R(id); if (r == null || !r.OpCtl) return Say(new OpResult(false, "Not under manual control."));
            Release(r);
            bool fixedIt = r.FaultUntil > sim.Time && r.OpMoved >= 1; if (fixedIt) r.FaultUntil = 0;
            r.StillT = 0; r.HeadOnT = 0; r.BlockT = 0;
            if (r.HasRoute) sim.Delivery.Go(r, r.Target);
            sim.Grid.Restore(r.Id);
            var inc = sim.Incidents.OpenFor(r);
            if (inc != null)
            {
                sim.Incidents.Log(inc, null, "Operator returned " + r.Label + " to autonomous mode after moving it " + r.OpMoved.ToString("0.0") + " m." + (r.FaultUntil > sim.Time ? " Navigation fault persists." : ""));
                if (r.FaultUntil <= sim.Time && (inc.Kind == "abnormal" || inc.Kind == "stuck")) sim.Incidents.Resolved(inc, "A", "(A) operator moved " + r.Label + " clear; it resumes autonomously.");
            }
            sim.Grid.Emit("OPERATOR", r.Label + " returned to autonomous mode" + (r.FaultUntil > sim.Time ? " (fault persists)" : "") + "; it resumes on an updated route.", r.Id, IncidentManager.CoName(r.Company), "autonomous", "resolved");
            return Say(new OpResult(true, r.FaultUntil > sim.Time ? "Back in autonomous mode, but the navigation fault persists (move it at least 1 m first)." : "Back in autonomous mode on an updated route."));
        }

        void Release(Robot r) { r.OpCtl = false; r.OpFwd = r.OpSide = 0; if (Controlled == r) Controlled = null; }

        /// <summary>Manual drive input for the controlled robot (−1..1 along / across the walkway), set by the UI each frame.</summary>
        public void Drive(float fwd, float side) { if (Controlled != null) { Controlled.OpFwd = Math.Max(-1, Math.Min(1, fwd)); Controlled.OpSide = Math.Max(-1, Math.Min(1, side)); } }

        /// <summary>One step of remote driving (called by RobotController): stays on the robot network (along the robot's walkway
        /// and route, across the walkway width), local safety always on: people, obstacles, cars, red signals.</summary>
        public void Step(Robot r, double dt)
        {
            if (!r.Connected || r.Tipped || r.Fault != null || r.Crew != null || !sim.Grid.On) { Release(r); Message = "Control link lost or the robot can no longer move. Manual control ended; it holds still."; return; }
            r.Status = "MANUAL CONTROL: CITY OPERATOR";
            float f = r.OpFwd, s = r.OpSide; if (f == 0 && s == 0) { r.StillT += dt; return; }
            float ds = f * (float)(ManualSpeed * dt);
            if (ds > 0 && r.Leg + 1 < r.Route.Count && sim.RobotNet.Edges[r.Route[r.Leg + 1].Edge].Kind == EdgeKind.Crossing && r.LegEnd - r.S < 0.05f && !Motion.MayCross(sim, r))
            { r.Status = "MANUAL: RED SIGNAL, HOLDING"; return; }
            if (ds < 0) ds = -Math.Min(-ds, r.S - r.Route[r.Leg].From);   // backwards only along the walkway it is on
            float lat = Motion.Toward(r.Lat, Math.Max(-r.MaxLat, Math.Min(r.MaxLat, r.Lat + s)), 0.8f * (float)dt);
            Vector2 np;
            if (ds >= 0) np = Motion.Preview(r, ds, lat);
            else { Vector2 d; var p = Polyline.AtSmooth(r.Edge.Pts, r.S + ds, out d); np = p + Polyline.Left(d) * lat; }
            var move = np - r.Pos;
            foreach (var p in sim.Peds)
            {
                var to = p.Pos - r.Pos; float dd = to.Length();
                if (dd < r.Radius + p.Radius + 0.8f && Vector2.Dot(to, move) > 0) { r.Status = "MANUAL: PERSON AHEAD, HOLDING"; return; }
            }
            foreach (var o in sim.Robots) if (o != r && !o.Gone && !PedestrianController.IsParked(o) && Vector2.Distance(np, o.Pos) < r.Radius + o.Radius && Vector2.Distance(np, o.Pos) < Vector2.Distance(r.Pos, o.Pos)) { r.Status = "MANUAL: SOMETHING IN THE WAY"; return; }
            foreach (var o in sim.Obstacles) if (Vector2.Distance(np, o.P) < o.Radius + r.Radius && Vector2.Distance(np, o.P) < Vector2.Distance(r.Pos, o.P)) { r.Status = "MANUAL: OBSTACLE, HOLDING"; return; }
            if (sim.Traffic != null && sim.Traffic.Into(r.Pos, np, r.Radius) != null) { r.Status = "MANUAL: CAR, HOLDING"; return; }
            r.OpMoved += Math.Abs(ds) + Math.Abs(lat - r.Lat); r.Lat = lat;
            if (ds < 0) { r.S += ds; r.Place(); }
            else if (Motion.Advance(r, ds)) { r.Pos = np; Release(r); sim.Delivery.Arrived(r); Message = r.Label + " reached its destination under manual control."; return; }
            else r.Place();
            r.StillT = 0;
        }

        /// <summary>V6 opRequestObs: robots near a spot report what their own sensors see there now (people as anonymous counts).</summary>
        public OpResult RequestObservations(Vector2 at, Incident inc = null)
        {
            var near = sim.Robots.Where(q => !q.Gone && q.Connected && !q.Tipped && q.Wait <= 0 && Vector2.Distance(q.Pos, at) < IncidentManager.SenseR).ToList();
            foreach (var q in near)
            {
                sim.Grid.Heartbeat(q, sim.Time, true);   // a fresh report now
                if (!q.HasRoute || q.Edge.Kind != EdgeKind.Along) continue;
                int n = sim.Peds.Count(p => Vector2.Distance(p.Pos, q.Pos) < 6);
                bool blocked = sim.Obstacles.Any(o => o.Edge == q.Route[q.Leg].Edge || sim.RobotNet.Edges[o.Edge].Seg == q.Edge.Seg)
                            || sim.Robots.Any(o => o != q && !o.Gone && (o.Tipped || o.Fault != null) && Vector2.Distance(o.Pos, q.Pos) < 10);
                sim.Grid.Observe(q.Id, new[] { (q.Edge.Seg, n) }, blocked ? new[] { q.Edge.Seg } : null, blocked ? null : new[] { q.Edge.Seg });
                if (inc != null && q.Id != inc.RobotId)
                {
                    inc.Evidence.Add(q.Label + " requested scan: " + (blocked ? "blocked / robot down nearby" : "area clear") + ", " + n + " people nearby");
                    if (!blocked && !inc.Open) inc.ClearBy = q.Label + " reported the area clear";
                }
            }
            var all = sim.Robots.Where(q => !q.Gone && q.Connected).OrderBy(q => Vector2.Distance(q.Pos, at)).FirstOrDefault();
            string txt = near.Count > 0 ? near.Count + " robot(s) in sensor range reported: " + string.Join(", ", near.Select(q => q.Label)) + "."
                : "No registered robot is within sensor range" + (all != null ? " (nearest " + Vector2.Distance(all.Pos, at).ToString("0") + " m away)" : "") + ". The area stays unknown.";
            if (inc != null) sim.Incidents.Log(inc, null, "Operator requested fresh observations: " + txt);
            sim.Grid.Emit("OPERATOR", "Operator requested fresh observations: " + txt, 0, null, near.Count > 0 ? near.Count + " report(s)" : "no robot in range", "observe");
            return Say(new OpResult(near.Count > 0, txt));
        }

        /// <summary>V6 opDispatch: recovery personnel to a robot (opens an incident if there is none yet).</summary>
        public OpResult Dispatch(int id, Incident inc = null)
        {
            var r = R(id); if (r == null) return Say(new OpResult(false, "The robot is no longer on the street."));
            if (r.Crew != null) return Say(new OpResult(false, "Recovery personnel are already assigned."));
            if (r.OpCtl) return Say(new OpResult(false, "Return it to autonomous mode first."));
            inc = inc ?? sim.Incidents.OpenFor(r);
            if (inc == null) return Say(new OpResult(false, "No open incident for " + r.Label + ": nothing reported that needs people."));
            if (!inc.Grid) { inc.Grid = true; inc.GridT = sim.Time; }
            if (inc.Notified < 0) { inc.Notified = inc.Acked = inc.Diagnosed = sim.Time; inc.Result = "operator dispatch"; }
            inc.CrewAuthorized = true; sim.Incidents.Log(inc, "recovery_req", "Operator dispatched recovery personnel to " + r.Label + ".");
            return Say(sim.Incidents.SendCrew(inc) ? new OpResult(true, "Recovery personnel dispatched. Track them on the map.") : new OpResult(false, "No walking route for a technician yet; retrying in 5 s."));
        }

        /// <summary>V6 opNotify: notify the company, or escalate to its duty manager if it already knows.</summary>
        public OpResult Notify(Incident inc)
        {
            if (inc == null) return Say(new OpResult(false, "No incident."));
            if (inc.Notified < 0 || inc.Notified > sim.Time)
            {
                inc.Notified = sim.Time; sim.Incidents.Log(inc, "company", inc.CoName + " notified by the operator.");
                sim.Grid.Emit("NOTIFY", "Operator notified " + inc.CoName + " about " + inc.RobotLabel + ".", inc.RobotId, inc.CoName, "company notified", "alert");
                return Say(new OpResult(true, inc.CoName + " notified."));
            }
            inc.Escalated = true; sim.Incidents.Log(inc, null, "Operator escalated to " + inc.CoName + "'s duty manager" + (inc.Acked >= 0 ? "." : " (no acknowledgement yet)."));
            sim.Grid.Emit("ESCALATE", "Operator escalated incident #" + inc.Id + " (" + inc.RobotLabel + ") to " + inc.CoName + "'s duty manager.", inc.RobotId, inc.CoName, "escalated", "alert");
            return Say(new OpResult(true, "Escalated to " + inc.CoName + "."));
        }

        /// <summary>V6 opVerify: only on reported evidence (the robot back in service and reporting, a crew report, or a fresh
        /// observation); refused while another faulty robot is reported within 4 m.</summary>
        public OpResult Verify(Incident inc)
        {
            if (inc == null) return Say(new OpResult(false, "No incident."));
            if (inc.Stage != IncStage.Resolved) return Say(new OpResult(false, inc.Stage == IncStage.Verified ? "Already verified." : "Not resolved yet: nothing reported as fixed."));
            if (sim.Robots.Any(o => !o.Gone && o.Id != inc.RobotId && (o.Tipped || o.Fault != null) && Vector2.Distance(o.Pos, inc.Pos) < 4))
                return Say(new OpResult(false, "Not enough evidence: another robot reports a fault within 4 m. Request observations."));
            var r = inc.Robot;
            string by = inc.ClearBy ?? (inc.Outcome == "A" && !r.Gone && r.Connected ? inc.RobotLabel + " (back in service, reporting)" : "recovery crew report");
            inc.Stage = IncStage.Verified; inc.StageT = sim.Time; sim.Incidents.Log(inc, "verified", "Operator verified the resolution based on: " + by + ".");
            sim.Grid.Emit("RESOLVED", "Operator verified incident #" + inc.Id + " (" + inc.RobotLabel + ") on: " + by + ".", inc.RobotId, inc.CoName, "verified", "resolved");
            return Say(new OpResult(true, "Verified on reported evidence (" + by + ")."));
        }

        /// <summary>V6 opFlag: mark the reports conflicting / suspicious for review (toggle).</summary>
        public OpResult Flag(Incident inc)
        {
            if (inc == null) return Say(new OpResult(false, "No incident."));
            inc.Flagged = !inc.Flagged; sim.Incidents.Log(inc, null, inc.Flagged ? "Operator flagged the reports as conflicting / suspicious for review." : "Operator cleared the flag.");
            return Say(new OpResult(true, inc.Flagged ? "Flagged for review." : "Flag cleared."));
        }

        // ---------------- per-robot commands (Protocol Grid robot panel) ----------------
        /// <summary>Request assistance for a robot through the Grid → its company. Nothing is "fixed" by the request itself: the
        /// company acknowledges and diagnoses, and only its answer (no fault / remote reset / technician) changes the robot.
        /// A robot that already has an incident gets that incident pushed forward (notify, dispatch, or a status reply).</summary>
        public OpResult RequestAssistance(int id)
        {
            if (!sim.Grid.On) return Say(new OpResult(false, "Protocol OFF: there is no Grid channel to the company."));
            var v = View(id); if (v == null) return Say(new OpResult(false, "This robot is not registered with the Grid."));
            var r = R(id); if (r == null) return Say(new OpResult(false, "The robot is no longer on the street."));
            var inc = sim.Incidents.OpenFor(r);
            if (inc != null)
            {
                if (inc.Crew != null) return Say(new OpResult(true, "Already in progress (incident #" + inc.Id + "): technician " + (inc.CrewStatus ?? "dispatched").ToLowerInvariant() + "."));
                if (inc.NeedPeople) return Dispatch(id, inc);
                if (inc.CrewAuthorized) return Say(new OpResult(true, "Already requested (incident #" + inc.Id + "): a technician is sent as soon as " + inc.CoName + " confirms people are needed."));
                inc.CrewAuthorized = true;   // [UNITY CHANGE] the player's request authorises a technician for this incident
                if (inc.Notified < 0 || inc.Notified > sim.Time) Notify(inc);
                sim.Incidents.Log(inc, "recovery_req", "Operator requested assistance for " + r.Label + ".");
                return Say(new OpResult(true, "Assistance requested (incident #" + inc.Id + "): a technician is sent as soon as " + inc.CoName + " confirms people are needed."));
            }
            bool linked = v.Link == Link.Connected;
            inc = sim.Incidents.RequestAssistance(r, linked ? "operator request" : "operator request; robot not reachable, last report " + v.Age.ToString("0") + " s ago");
            return Say(new OpResult(true, "Request sent to " + inc.CoName + " (incident #" + inc.Id + "). Waiting for acknowledgement." + (linked ? "" : " The robot itself is not reachable: the company works from its last known position.")));
        }

        /// <summary>Ask the robot for a fresh report now (only reaches a connected robot).</summary>
        public OpResult RequestStatus(int id)
        {
            if (!sim.Grid.On) return Say(new OpResult(false, "Protocol OFF: no reports reach the Grid."));
            var v = View(id); if (v == null) return Say(new OpResult(false, "This robot is not registered with the Grid."));
            var r = R(id);
            if (r == null || !r.Connected) return Say(new OpResult(false, "No reply: the last report is " + v.Age.ToString("0") + " s old. Position and condition stay last-known."));
            sim.Grid.Heartbeat(r, sim.Time, true);
            return Say(new OpResult(true, r.Label + " reported just now: " + (r.Status ?? "").ToLowerInvariant() + "."));
        }

        /// <summary>Ask the Grid to re-check this robot's route against everything it knows (blocked / congested streets).</summary>
        public OpResult ReviewRoute(int id)
        {
            var c = CanCommand(id); if (!c.Ok) return Say(c);
            sim.Grid.Review(id);
            var ins = sim.Grid.Instruction(id);
            return Say(new OpResult(true, ins != null && ins.Cmd == GridCmd.Reroute ? "Route reviewed: a better route was sent (" + ins.Why + ")." : "Route reviewed: the current route is still the best the Grid knows."));
        }

        public OpResult Hold(int id)
        {
            var c = CanCommand(id); if (!c.Ok) return Say(c);
            sim.Grid.OperatorHold(id);
            return Say(new OpResult(true, "Hold sent. The robot pulls to the side once it confirms."));
        }

        public OpResult Resume(int id)
        {
            var c = CanCommand(id); if (!c.Ok) return Say(c);
            return Say(sim.Grid.OperatorResume(id) ? new OpResult(true, "Go-ahead sent.") : new OpResult(false, "No hold to release."));
        }

        /// <summary>Instructions only reach a registered, connected robot that is not under manual control.</summary>
        OpResult CanCommand(int id)
        {
            if (!sim.Grid.On) return new OpResult(false, "Protocol OFF: there is no Grid channel.");
            var v = View(id); if (v == null) return new OpResult(false, "This robot is not registered with the Grid.");
            if (v.Link != Link.Connected) return new OpResult(false, "Not reachable: the last report is " + v.Age.ToString("0") + " s old. Request assistance instead.");
            var r = R(id); if (r != null && r.OpCtl) return new OpResult(false, "Under your manual control: return it to autonomous first.");
            if (r != null && !r.HasRoute) return new OpResult(false, "Parked at a restaurant: no route to change.");
            return new OpResult(true, "");
        }

        OpResult Say(OpResult r) { Message = r.Why; return r; }
    }
}
