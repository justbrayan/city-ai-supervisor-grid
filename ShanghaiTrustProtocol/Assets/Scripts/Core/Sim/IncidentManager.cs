// Phase 4 — incidents and recovery, ported from V6 incidents.js (flows, stages, evidence, corroboration, company steps,
// outcomes) and realmap.js (recovery personnel who walk the pedestrian network to the robot, realReplacement).
//   Detection: a robot with a cause (drive-motor fault, navigation fault, lost connection) that has stood still ≥ 12 s is
//   STRANDED (legitimate stops never count: they have no cause). Physical interference (knocked over) starts SUSPECTED and
//   is confirmed by evidence (own IMU / tilt / odometry, then nearby connected robots corroborating, +0.22 each after 1–3 s)
//   at confidence ≥ 0.7 or after 10 s.
//   Protocol ON: the Grid records it, marks the segment blocked (other robots route around it), notifies the company and
//   alerts the operator. OFF: no Grid record; the company notices late (hotline, +20 s).
//   Company: acknowledges (3 s), diagnoses (5 s): a navigation fault on a connected robot is reset remotely; hardware,
//   overturned or offline robots need people → a recovery technician is dispatched (by the company, or by the City operator
//   in operator mode, with a 90 s company fallback).
//   Recovery: the technician appears 60–220 m away, walks the pedestrian network (never through buildings or carriageways),
//   approaches the last few metres on foot, works 12 s (progress shown), then reports the outcome:
//     (A) restored → the robot replans and continues its delivery;
//     (B) robot OK but the food is not → order compromised, replacement order from the same restaurant, robot returns empty;
//     (C) not safe to run → collected for maintenance (leaves the street); a replacement order is dispatched.
//   The segment is reopened (RESOLVED) and the operator can verify the resolution on reported evidence.
// Robots never vanish without an incident: the only removal is outcome C (counted in Removed).
// The Grid only ever records robot data; the technician is a person and is never reported to the Grid.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using STP.Core.Grid;
using STP.Core.Nav;

namespace STP.Core.Sim
{
    public enum IncStage { Suspected, Confirmed, Company, Inspector, RecoveryRequested, Recovery, Resolved, Verified }

    public sealed class IncidentEntry { public double T; public string Stage; public string Text; }

    public sealed class Incident
    {
        public int Id; public string Kind;                 // stranded · stuck · offline · interference · abnormal · assist (operator request)
        public string Title, Cause;
        public Robot Robot; public int RobotId; public string RobotLabel, Company, CoName;
        public Vector2 Pos; public string Seg;             // where it happened (robot's last reported position) and the street segment
        public double T, StageT; public IncStage Stage;
        public bool Grid; public double GridT = -1; public bool Blocked;
        public double Conf; public readonly List<string> Evidence = new List<string>();
        internal readonly List<(double due, Robot by)> Pending = new List<(double, Robot)>();
        public double Notified = -1, Acked = -1, Diagnosed = -1; public string Result;
        public bool NeedPeople; public double NeedT = -1, CrewRetry = -1;
        public bool CrewAuthorized;   // [UNITY CHANGE] the player asked for assistance in the Protocol Grid: a technician may be sent
        public Pedestrian Crew, Departing; public string CrewStatus; public double WorkStart = -1, ArriveT = -1; public float Progress;
        // technician status, in order: Dispatched → Traveling to incident → Arrived → Repairing (Progress 0–1) → Repair completed
        public string Outcome; public bool MechOK = true, FoodOK = true; public string Replacement;
        public bool Flagged, Alert, AlertAck, Escalated; public string ClearBy; public double ResolvedT = -1, ManualT = -1;
        public readonly List<IncidentEntry> Log = new List<IncidentEntry>();
        public bool Open => Stage != IncStage.Resolved && Stage != IncStage.Verified;
        public string StageLabel => IncidentManager.StageName(Stage);
    }

    public sealed class IncidentManager
    {
        // [V6 INC_CFG]
        float CrewSpeed => (float)sim.Cfg.TechnicianSpeed;   // SimConfig.TechnicianSpeed (2 × an average person)
        public const double StrandAfter = 12, CompanyAck = 3, Diagnose = 5, OffHotline = 20, CrewWorkS = 12, CrewSetup = 2, CorrMin = 1, CorrMax = 3,
            ConfirmAt = 0.7, ConfirmBy = 10, FoodOKP = 0.5, DamageP = 0.2, CrewFallback = 90, AbnormalAfter = 25, SenseR = 25;
        // [V6 REAL_CREW.city] technicians start 60–220 m away and walk at 1.6 m/s [ASSUMPTION]
        public const float CrewMin = 20, CrewMax = 90, ReuseMax = 160, CrewReach = 2.5f, CrewApproach = 8;   // [V6] work starts within r + 2.5 m
        /// <summary>[UNITY CHANGE 2026-12-03] Per-simulation timings (default: the constants above). The 30 s Protocol Test
        /// "Robot knockdown" shortens them so every stage fits on screen; free roam and the headless suite keep the defaults.</summary>
        public double AckS = CompanyAck, DiagS = Diagnose, WorkS = CrewWorkS, SetupS = CrewSetup, DamageChance = DamageP, FoodOKChance = FoodOKP, ConfirmByS = ConfirmBy;
        public float SpawnMin = CrewMin, SpawnMax = CrewMax;

        readonly Simulation sim;
        public readonly List<Incident> All = new List<Incident>();
        // [UNITY CHANGE] Technicians are dispatched ONLY on the player's request (Protocol Grid → robot → Request assistance).
        // Detection, incidents, operator notification and the recommendation stay automatic; no background process sends anyone.
        public bool AutoDispatch = false;   // kept for the old headless scenarios only; never set by the game
        public int Removed, Restored, Replacements, CrewsSent;
        int nextId = 1; double tick;

        public IncidentManager(Simulation sim) { this.sim = sim; }

        public Incident OpenFor(Robot r) => All.LastOrDefault(i => i.Robot == r && i.Open);
        public Incident ById(int id) => All.FirstOrDefault(i => i.Id == id);
        public IEnumerable<Incident> Active => All.Where(i => i.Stage != IncStage.Verified);
        public static string CoName(string co) => co == "M" ? "Meituan" : co == "E" ? "Ele.me" : co ?? "?";

        public static string StageName(IncStage s)
        {
            switch (s)
            {
                case IncStage.Suspected: return "Suspected";
                case IncStage.Confirmed: return "Confirmed";
                case IncStage.Company: return "Company notified";
                case IncStage.Inspector: return "Operator alerted";
                case IncStage.RecoveryRequested: return "Recovery requested";
                case IncStage.Recovery: return "Recovery in progress";
                case IncStage.Resolved: return "Resolved (awaiting verification)";
                default: return "Verified";
            }
        }

        // ---------------- events (Sandbox / tests) ----------------
        /// <summary>V6 motorFault: the drive motor fails; the robot stops where it is (detected as stranded after 12 s).</summary>
        public bool MotorFault(Robot r)
        {
            if (r == null || r.Gone || !r.HasRoute || r.Fault != null) return false;
            r.Fault = "motor"; r.Flash = null; sim.Event("FAULT", r.Label + ": drive motor fault"); return true;
        }

        /// <summary>V6 knockOver: physical interference tips the robot over (push ≈ 31°, kick ≈ 82°). Opens a SUSPECTED
        /// interference incident at once (the robot's own IMU reports it); nearby robots corroborate.</summary>
        public Incident KnockOver(Robot r, bool kick = true)
        {
            if (r == null || r.Gone || !r.HasRoute || r.Tipped || OpenFor(r) != null) return null;
            r.Tipped = true; r.Fault = "tipped"; r.TipAngle = kick ? 82 : 31; r.OpCtl = false; r.TipT = sim.Time;   // TipT: the renderer shows the fall
            var inc = New(r, "interference", r.Label + " knocked over", "external force (suspected)");
            inc.Stage = IncStage.Suspected; inc.Conf = 0.35;
            inc.Evidence.Add(r.Label + " IMU: sudden lateral acceleration"); inc.Evidence.Add(r.Label + " tilt sensor: " + r.TipAngle.ToString("0") + "°");
            inc.Evidence.Add(r.Label + " odometry: wheels turn, no motion"); inc.Evidence.Add(r.Label + " drive: commanded forward, no movement");
            Log(inc, "suspected", r.Label + "'s own sensors report a sudden tilt (" + r.TipAngle.ToString("0") + "°). Cause unknown: no person is identified.");
            if (sim.Grid.On)
            {
                inc.Grid = true; inc.GridT = sim.Time;
                sim.Grid.Emit("OBSERVE", "Suspected physical interference with " + r.Label + " (tilt " + r.TipAngle.ToString("0") + "°). No person identified.", r.Id, inc.CoName, "suspected", "alert");
                foreach (var q in sim.Robots)   // nearby connected robots are asked to look (they report what their sensors see after 1–3 s)
                    if (q != r && !q.Gone && q.Connected && !q.Tipped && q.Wait <= 0 && Vector2.Distance(q.Pos, r.Pos) < SenseR)
                        inc.Pending.Add((sim.Time + CorrMin + sim.Rng.NextDouble() * (CorrMax - CorrMin), q));
            }
            else { inc.Notified = sim.Time + OffHotline; Log(inc, null, "No shared system: " + inc.CoName + " notices only through its own hotline / app (≈" + OffHotline + " s)."); }
            sim.Event("INCIDENT", "#" + inc.Id + " " + inc.Title);
            return inc;
        }

        // ---------------- per-tick ----------------
        public void Tick(double dt)
        {
            tick -= dt;
            if (tick <= 0)
            {
                tick = 0.5;
                foreach (var r in sim.Robots)
                {   // stranded: a cause, and still for 12 s (legitimate waiting has no cause, so it never counts)
                    if (r.Gone || !r.HasRoute || r.Wait > 0 || r.OpCtl || r.Tipped) continue;
                    string cause = !r.Connected ? "offline" : r.Fault == "motor" ? "motor" : r.FaultUntil > sim.Time ? "stuck" : null;
                    if (cause == null || r.StillT < StrandAfter || OpenFor(r) != null) continue;
                    OpenStranded(r, cause);
                }
                if (sim.Grid.On) Abnormal();
            }
            foreach (var inc in All.ToList())
            {
                if (!inc.Open) continue;
                var r = inc.Robot;
                if (r.Gone && inc.Outcome == null) { Resolve(inc, "left the street", "The robot left the street before recovery."); continue; }
                if (inc.Stage == IncStage.Suspected) Corroborate(inc);
                Company(inc);
                if (inc.CrewRetry >= 0 && sim.Time >= inc.CrewRetry && inc.Crew == null) { inc.CrewRetry = -1; SendCrew(inc); }
                if (inc.Crew != null) CrewWork(inc);
                if (inc.Kind == "abnormal" && inc.Open) AbnormalStep(inc);
            }
        }

        Incident New(Robot r, string kind, string title, string cause)
        {
            var inc = new Incident { Id = nextId++, Kind = kind, Title = title, Cause = cause, Robot = r, RobotId = r.Id, RobotLabel = r.Label, Company = r.Company, CoName = CoName(r.Company),
                Pos = r.Pos, Seg = r.HasRoute && r.Edge.Kind == EdgeKind.Along ? r.Edge.Seg : null, T = sim.Time, StageT = sim.Time };
            All.Add(inc); if (All.Count > 200) All.RemoveAll(i => i.Stage == IncStage.Verified && sim.Time - i.StageT > 300);
            return inc;
        }

        void OpenStranded(Robot r, string cause)
        {
            string kind = cause == "offline" ? "offline" : cause == "stuck" ? "stuck" : "stranded";
            string why = cause == "offline" ? "lost connection" : cause == "stuck" ? "navigation fault: stopped although its path is clear" : "drive motor fault";
            var inc = New(r, kind, r.Label + (cause == "offline" ? " offline" : " stranded"), why);
            Log(inc, "confirmed", r.Label + " has not moved for " + Math.Round(r.StillT) + " s (" + why + ").");
            if (sim.Grid.On)
            {
                inc.Grid = true; inc.GridT = sim.Time; inc.Stage = IncStage.Confirmed;
                sim.Grid.Emit("OBSERVE", cause == "offline"
                    ? r.Label + " stopped reporting " + Math.Round(r.StillT) + " s ago. Last known position kept; its condition is unknown."
                    : r.Label + " stranded: " + why + " (robot report, " + Math.Round(r.StillT) + " s without moving).", r.Id, inc.CoName, "stranded", "alert");
                BlockAndNotify(inc);
            }
            else { inc.Stage = IncStage.Confirmed; inc.Notified = sim.Time + OffHotline; Log(inc, null, "No shared system: " + inc.CoName + " notices only through its own monitoring (≈" + OffHotline + " s); no city record."); }
            sim.Event("INCIDENT", "#" + inc.Id + " " + inc.Title);
        }

        /// <summary>V6 blockAndNotify: segment marked blocked (robots route around it), company notified, operator alerted.</summary>
        void BlockAndNotify(Incident inc)
        {
            var g = sim.Grid; var r = inc.Robot;
            if (inc.Seg != null && g.Seg(inc.Seg) != null)
            {
                g.MarkBlocked(inc.Seg, r.Label + " stranded"); g.Seg(inc.Seg).Src = r.Id; inc.Blocked = true;
                int warned = sim.Robots.Count(q => q != r && q.GridRoute != null && q.GridRoute.Any(s => s.E == inc.Seg));
                g.Emit("DECIDE", g.ELabel(inc.Seg) + " marked blocked by " + r.Label + "; " + warned + " robot" + (warned == 1 ? "" : "s") + " with a route through it will be rerouted.", r.Id, inc.CoName, "segment blocked", "decide");
            }
            inc.Notified = sim.Time; inc.Stage = IncStage.Company; inc.StageT = sim.Time;
            g.Emit("NOTIFY", inc.CoName + " notified: " + inc.Title + " (" + inc.Cause + ").", r.Id, inc.CoName, "company notified", "alert");
            inc.Alert = true; Log(inc, "company", inc.CoName + " notified through the Grid; City operator alerted.");
        }

        void Corroborate(Incident inc)
        {
            var r = inc.Robot;
            for (int i = inc.Pending.Count - 1; i >= 0; i--)
            {
                var (due, q) = inc.Pending[i]; if (sim.Time < due) continue; inc.Pending.RemoveAt(i);
                if (q.Gone || !q.Connected || Vector2.Distance(q.Pos, r.Pos) > SenseR) continue;
                inc.Conf += 0.22; inc.Evidence.Add(q.Label + " camera / lidar: robot on its side at " + Vector2.Distance(q.Pos, r.Pos).ToString("0") + " m");
                Log(inc, null, q.Label + " corroborates: a robot lying on its side (confidence " + (inc.Conf * 100).ToString("0") + " %).");
            }
            if (inc.Grid && (inc.Conf >= ConfirmAt || sim.Time - inc.T >= ConfirmByS))
            {
                inc.Stage = IncStage.Confirmed; inc.StageT = sim.Time;
                Log(inc, "confirmed", "Interference confirmed (" + (inc.Conf * 100).ToString("0") + " % confidence, " + inc.Evidence.Count + " pieces of evidence). No person identified.");
                BlockAndNotify(inc);
            }
            else if (!inc.Grid && inc.Notified >= 0 && sim.Time >= inc.Notified) { inc.Stage = IncStage.Confirmed; inc.StageT = sim.Time; }
        }

        /// <summary>V6 companyStep: acknowledge, diagnose, then a remote reset or people.</summary>
        void Company(Incident inc)
        {
            var r = inc.Robot;
            if (inc.Notified < 0 || sim.Time < inc.Notified || inc.Kind == "abnormal") return;
            if (inc.Acked < 0)
            {
                if (sim.Time < inc.Notified + AckS) return;
                inc.Acked = sim.Time; Log(inc, "company", inc.CoName + " acknowledged" + (inc.Grid ? " through the Grid." : " (own hotline)."));
                if (inc.Grid) sim.Grid.Emit("ACK", inc.CoName + " acknowledged incident #" + inc.Id + " (" + r.Label + ").", r.Id, inc.CoName, "acknowledged", "resolved");
                return;
            }
            if (inc.Diagnosed >= 0 || sim.Time < inc.Acked + DiagS) return;
            inc.Diagnosed = sim.Time;
            if (inc.Kind == "assist" && r.Connected && r.Fault == null && !r.Tipped && !(r.FaultUntil > sim.Time))
            {   // the company's own check of its robot (its private telemetry, not the Grid's) finds nothing wrong
                inc.Result = "no fault found";
                Resolve(inc, "none", inc.CoName + " checked " + r.Label + ": operating normally (" + (r.Status ?? "").ToLowerInvariant() + "). No assistance needed."); return;
            }
            if (inc.Kind == "assist" && r.Connected && r.Fault == null && !r.Tipped)
            {   // a navigation fault found on request: reset remotely
                inc.Result = "remote reset"; r.FaultUntil = 0; Log(inc, "recovery", inc.CoName + "'s remote operator reset " + r.Label + "'s navigation.");
                Restore(inc, "A", "remote reset by " + inc.CoName); return;
            }
            if (inc.Kind == "assist" && inc.Seg != null && !inc.Blocked && sim.Grid.Seg(inc.Seg) != null)
            {   // the robot cannot move on its own: the Grid routes others around it, as for a stranded robot
                sim.Grid.MarkBlocked(inc.Seg, r.Label + " awaiting recovery"); sim.Grid.Seg(inc.Seg).Src = r.Id; inc.Blocked = true;
            }
            if (inc.Kind == "stuck" && r.Connected && r.Fault == null)
            {   // a navigation fault on a connected robot: reset remotely
                inc.Result = "remote reset"; r.FaultUntil = 0; Log(inc, "recovery", inc.CoName + "'s remote operator reset " + r.Label + "'s navigation.");
                Restore(inc, "A", "remote reset by " + inc.CoName); return;
            }
            inc.Result = "needs people"; inc.NeedPeople = true; inc.NeedT = sim.Time; inc.Stage = IncStage.RecoveryRequested; inc.StageT = sim.Time;
            string why = !r.Connected ? "there is no control link" : r.Tipped ? "it is overturned" : "the drive motor has failed";
            Log(inc, "recovery_req", inc.CoName + " diagnosed: cannot be fixed remotely (" + why + ").");
            if (inc.Grid) sim.Grid.Emit("ESCALATE", inc.CoName + " cannot recover " + r.Label + " remotely (" + why + "). " + (inc.CrewAuthorized ? "Technician dispatched on the operator's request." : "Recovery recommended: select the robot in the Protocol Grid and request assistance."), r.Id, inc.CoName, "needs people", "alert");
            if ((AutoDispatch || inc.CrewAuthorized) && inc.Crew == null) SendCrew(inc);
        }

        /// <summary>Operator "Request assistance": a request to the robot's company through the Grid (an incident record). The
        /// company acknowledges and diagnoses on its usual timeline; only its answer (no fault / remote reset / people needed →
        /// technician) changes anything. A robot with an open incident gets its existing incident pushed forward instead.</summary>
        public Incident RequestAssistance(Robot r, string why)
        {
            var inc = New(r, "assist", r.Label + ": assistance requested", why);
            inc.Grid = true; inc.GridT = sim.Time; inc.Stage = IncStage.Company; inc.StageT = sim.Time; inc.Notified = sim.Time; inc.Pos = sim.Grid.Robots.ContainsKey(r.Id) ? sim.Grid.Robots[r.Id].LastPos : r.Pos;
            inc.CrewAuthorized = true;   // the player's request: a technician goes if the company finds people are needed
            Log(inc, "company", "City operator requested assistance (" + why + "); " + inc.CoName + " notified through the Grid.");
            sim.Grid.Emit("NOTIFY", "Operator requested assistance for " + r.Label + ": " + inc.CoName + " notified.", r.Id, inc.CoName, "assistance requested", "alert");
            sim.Event("INCIDENT", "#" + inc.Id + " " + inc.Title);
            return inc;
        }

        // ---------------- recovery personnel ----------------
        /// <summary>V6 sendCrew / realSpawnCrew. [UNITY CHANGE] A free technician nearby (one walking away after another job) is
        /// sent first; otherwise one appears on a sidewalk 20–90 m away (a valid walkway spot: never in a building, on a robot or on
        /// someone) and walks there on the pedestrian network, so the arrival is quick but never a teleport.</summary>
        public bool SendCrew(Incident inc)
        {
            var r = inc.Robot; if (r.Gone || inc.Crew != null || !inc.Open) return false;
            var target = sim.PedNet.Nearest(r.Pos); if (target.Edge < 0) return false;
            foreach (var q in sim.Peds.Where(q => q.Technician && q.Leaving && !q.Gone && !q.Rejoin && Vector2.Distance(q.Pos, r.Pos) < ReuseMax).OrderBy(q => Vector2.Distance(q.Pos, r.Pos)).ToList())
            {   // reuse: the nearest available technician, from where it stands
                var from = q.HasRoute ? new WalkNetwork.Spot { Edge = q.Route[q.Leg].Edge, At = q.S } : sim.PedNet.Nearest(q.Pos);
                var rr = sim.PedNet.Plan(from, target); if (rr == null || rr.Count == 0) continue;
                foreach (var o in All) if (o.Departing == q) o.Departing = null;
                var at = q.Pos; q.Leaving = false; q.Tries = 0; q.HoldUntil = 0; q.SetRoute(rr); q.KeepSpot(at); RejoinFrom(q, at);
                return Assign(inc, q, rr, "an available technician " + Vector2.Distance(at, r.Pos).ToString("0") + " m away");
            }
            var cand = sim.PedNet.Edges.Where(e => e.Kind == EdgeKind.Along && e.Length > 4)
                .SelectMany(e => Enumerable.Range(0, (int)(e.Length / 10) + 1).Select(k => new WalkNetwork.Spot { Edge = e.Id, At = Math.Min(e.Length - 2, 2 + k * 10f) }))   // [UNITY CHANGE] every 10 m, not only mid-edge (long edges near the map edge left no spot in range)
                .Select(s => (s, d: Vector2.Distance(sim.PedNet.PointAt(s), r.Pos))).Where(x => x.d > SpawnMin && x.d < SpawnMax)
                .Where(x => { var pp = sim.PedNet.PointAt(x.s); return !sim.InBuilding(pp) && !sim.Robots.Any(o => Vector2.Distance(o.Pos, pp) < o.Radius + 1.5f); })
                .OrderBy(x => x.d).Select(x => x.s).Take(12).ToList();   // fairly close: among the nearest valid spots
            for (int k = 0; k < 10 && cand.Count > 0; k++)
            {
                var a = cand[sim.Rng.Next(cand.Count)]; var route = sim.PedNet.Plan(a, target);
                if (route == null || route.Count == 0) { cand.Remove(a); continue; }
                var p = sim.People.SpawnTechnician(a, route); if (p == null) { cand.Remove(a); continue; }
                return Assign(inc, p, route, null);
            }
            inc.CrewRetry = sim.Time + 5; Log(inc, null, "No walking route for a technician yet; retrying."); return false;
        }

        bool Assign(Incident inc, Pedestrian p, List<RouteLeg> route, string reused)
        {
            var r = inc.Robot;
            {
                p.CrewFor = r; p.IncId = inc.Id; inc.Crew = p; r.Crew = p; inc.NeedPeople = false; CrewsSent++;
                inc.Stage = IncStage.Recovery; inc.StageT = sim.Time; inc.CrewStatus = "Dispatched";
                float dist = route.Sum(l => l.Length);
                Log(inc, "recovery", "Recovery technician dispatched" + (reused != null ? " (" + reused + ")" : "") + " (" + dist.ToString("0") + " m walk on the sidewalks, ≈" + Math.Round(dist / CrewSpeed / 60.0, 1) + " min).");
                if (inc.Grid) sim.Grid.Emit("DISPATCH", "Recovery personnel dispatched to " + r.Label + ". Physical conditions stay unknown until a robot or the crew reports.", r.Id, inc.CoName, "recovery dispatched", "alert");
                sim.Event("RECOVERY", "Technician dispatched to " + r.Label + " (" + dist.ToString("0") + " m away)");
                return true;
            }
        }

        /// <summary>Called by PedestrianController for technicians. True when it handled the step (standing / approaching).</summary>
        public bool CrewStep(Pedestrian p, double dt)
        {
            if (p.Rejoin)
            {   // back onto the walking route from where it stood (no hop)
                var d = p.RejoinTo - p.Pos; float L = d.Length(); float step = CrewSpeed * (float)dt;
                if (L <= step) { p.Pos = p.RejoinTo; p.Rejoin = false; return true; }
                var np = p.Pos + d / L * step;
                if (sim.InBuilding(np)) { p.Rejoin = false; p.Place(); return true; }   // (never: it came the same way)
                // [UNITY CHANGE] people never block a technician (no person-to-person collision); robots still do
                if (sim.Robots.Any(o => !PedestrianController.IsParked(o) && Vector2.Distance(o.Pos, np) < o.Radius + p.Radius && Vector2.Distance(o.Pos, np) < Vector2.Distance(o.Pos, p.Pos)))
                { p.Status = "WAITING"; p.StillT += dt; return true; }
                p.Pos = np; p.Dir = d / L; p.Status = "WALKING"; p.StillT = 0; return true;
            }
            if (p.Leaving) { if (!p.HasRoute) p.Gone = true; return !p.HasRoute; }
            var r = p.CrewFor; var inc = ById(p.IncId);
            if (r == null || r.Gone || inc == null || !inc.Open) { Leave(p); return true; }
            if (inc.CrewStatus == "Dispatched" && p.HasRoute) inc.CrewStatus = "Traveling to incident";
            if (p.AtRobot) { var d0 = r.Pos - p.Pos; if (d0.LengthSquared() > 1e-4f) p.Dir = Vector2.Normalize(d0); p.Status = "REPAIRING " + r.Label; p.StillT += dt; return true; }
            if (Reach(p)) { Arrive(p, inc); return true; }
            if (p.HoldUntil > sim.Time) { p.Status = "FINDING A WAY TO THE ROBOT"; p.StillT += dt; return true; }
            if (!p.Approach && p.StillT > 1 && Vector2.Distance(p.Pos, r.Pos) <= CrewApproach) p.Approach = true;   // held up right next to the robot (it fills the walkway): the last metres on foot
            if (p.Approach)
            {   // the last few metres on foot, straight to the robot: never into a building, never into anyone
                var d = r.Pos - p.Pos; float L = d.Length(); var u = d / Math.Max(1e-3f, L);
                float step = Math.Min(CrewSpeed * (float)dt, L - r.Radius - CrewReach * 0.8f); if (step <= 0) { Arrive(p, inc); return true; }
                var np = p.Pos + u * step;
                if (sim.InBuilding(np) || (sim.Traffic != null && sim.Traffic.Into(p.Pos, np, p.Radius) != null)) { p.Approach = false; Cannot(p, inc, "no walkable way to the robot (building or traffic)"); return true; }
                // [UNITY CHANGE] only robots block the last metres to the robot, not people
                if (sim.Robots.Any(o => o != r && !PedestrianController.IsParked(o) && Vector2.Distance(o.Pos, np) < o.Radius + p.Radius))
                { if (L < r.Radius + p.Radius + CrewReach + 1.5f) { Arrive(p, inc); return true; }   // close enough to work on it
                  p.Status = "WAITING"; p.StillT += dt; return true; }
                p.Pos = np; p.Dir = u; p.StillT = 0; p.Status = "APPROACHING THE ROBOT"; return true;
            }
            if (!p.HasRoute) { Replan(p, inc); return true; }
            if (p.WaitT > 15)
            {   // held up for a long time (no room past someone / a robot): another walking route to the robot, avoiding this walkway
                p.WaitT = 0; p.Tries++; var avoid = new HashSet<int> { p.Route[p.Leg].Edge }; var here = new WalkNetwork.Spot { Edge = p.Route[p.Leg].Edge, At = p.S };
                var last = p.Route[p.Route.Count - 1]; var alt = sim.PedNet.Plan(here, new WalkNetwork.Spot { Edge = last.Edge, At = last.To }, avoid);
                if (alt != null && alt.Count > 0) { var at = p.Pos; p.SetRoute(alt); p.KeepSpot(at); RejoinFrom(p, at); Log(inc, null, "Technician held up on the way; taking another route."); return true; }
            }
            return false;   // normal walking along the route
        }

        /// <summary>Called by PedestrianController when a technician reaches the end of its walking route.</summary>
        public void CrewRouteEnd(Pedestrian p)
        {
            p.Route = null; var r = p.CrewFor; var inc = ById(p.IncId);
            if (p.Leaving) { p.Gone = true; return; }
            if (r == null || inc == null) { Leave(p); return; }
            if (Reach(p)) { Arrive(p, inc); return; }
            if (Vector2.Distance(p.Pos, r.Pos) <= CrewApproach) { p.Approach = true; return; }
            Cannot(p, inc, "the end of the walking route is " + Vector2.Distance(p.Pos, r.Pos).ToString("0") + " m from the robot");
        }

        bool Reach(Pedestrian p) => p.CrewFor != null && Vector2.Distance(p.Pos, p.CrewFor.Pos) < p.CrewFor.Radius + p.Radius + CrewReach;

        void Arrive(Pedestrian p, Incident inc)
        {
            p.AtRobot = true; p.Approach = false; p.Route = null; inc.CrewStatus = "Arrived"; inc.ArriveT = sim.Time;
            var toR = p.CrewFor.Pos - p.Pos; if (toR.LengthSquared() > 1e-4f) p.Dir = Vector2.Normalize(toR);   // faces the robot
            Log(inc, "recovery", "Technician arrived at " + inc.RobotLabel + " (" + Math.Round(sim.Time - inc.StageT) + " s after dispatch).");
            sim.Event("RECOVERY", "Technician arrived at " + inc.RobotLabel);
        }

        void Cannot(Pedestrian p, Incident inc, string why)
        {
            p.Tries++; p.HoldUntil = sim.Time + 5;
            Log(inc, null, "Technician cannot reach " + inc.RobotLabel + " yet: " + why + ". Trying another way.");
            if (p.Tries >= 3) inc.CrewStatus = "Cannot reach the robot (retrying)";
        }

        void Replan(Pedestrian p, Incident inc)
        {   // walk to another pedestrian spot near the robot (each retry tries a farther one)
            var r = p.CrewFor; var from = sim.PedNet.Nearest(p.Pos);
            var spots = sim.PedNet.Edges.Where(e => e.Kind != EdgeKind.Crossing).Select(e => { float dd; Polyline.Project(e.Pts, r.Pos, out dd); return (e, dd); })
                .OrderBy(x => x.dd).Skip(p.Tries % 4).Take(1).ToList();
            foreach (var (e, _) in spots)
            {
                float dd; float at = Polyline.Project(e.Pts, r.Pos, out dd);
                var route = sim.PedNet.Plan(from, new WalkNetwork.Spot { Edge = e.Id, At = at });
                if (route != null && route.Count > 0) { var here = p.Pos; p.SetRoute(route); p.KeepSpot(here); RejoinFrom(p, here); return; }
            }
            p.HoldUntil = sim.Time + 5; p.Tries++;
        }

        static void RejoinFrom(Pedestrian p, Vector2 at)
        {
            p.Place(); var to = p.Pos; p.Pos = at;
            if (Vector2.Distance(at, to) > 0.25f) { p.Rejoin = true; p.RejoinTo = to; }
        }

        void Leave(Pedestrian p)
        {   // [UNITY CHANGE] walk away on the sidewalks to an exit (the walkway spot 60–220 m away nearest the map edge), obeying
            // signals and giving way like everyone else; removed only on arrival there (or, with no walking route at all, at once)
            if (p.CrewFor != null && p.CrewFor.Crew == p) p.CrewFor.Crew = null;
            p.CrewFor = null; p.AtRobot = false; p.Approach = false; p.Leaving = true;
            var from = sim.PedNet.Nearest(p.Pos);
            if (exitBox == null)
            {
                float x0 = float.MaxValue, y0 = float.MaxValue, x1 = float.MinValue, y1 = float.MinValue;
                foreach (var e in sim.PedNet.Edges) foreach (var q in e.Pts) { x0 = Math.Min(x0, q.X); y0 = Math.Min(y0, q.Y); x1 = Math.Max(x1, q.X); y1 = Math.Max(y1, q.Y); }
                exitBox = new[] { x0, y0, x1, y1 };
            }
            float Edge(Vector2 q) => Math.Min(Math.Min(q.X - exitBox[0], exitBox[2] - q.X), Math.Min(q.Y - exitBox[1], exitBox[3] - q.Y));
            var cand = sim.PedNet.Edges.Where(e => e.Kind == EdgeKind.Along && e.Length > 4)
                .SelectMany(e => Enumerable.Range(0, (int)(e.Length / 10) + 1).Select(k => new WalkNetwork.Spot { Edge = e.Id, At = Math.Min(e.Length - 2, 2 + k * 10f) }))   // [UNITY CHANGE] every 10 m, not only mid-edge (long edges near the map edge left no spot in range)
                .Select(s => (s, q: sim.PedNet.PointAt(s))).Where(x => { float dl = Vector2.Distance(x.q, p.Pos); return dl >= 60 && dl <= 220; })
                .OrderBy(x => Edge(x.q)).Take(8).ToList();
            foreach (var (s, _) in cand)
            {
                var route = sim.PedNet.Plan(from, s); if (route != null && route.Count > 0) { var at = p.Pos; p.SetRoute(route); p.KeepSpot(at); RejoinFrom(p, at); return; }
            }
            p.Gone = true;
        }
        float[] exitBox;

        void CrewWork(Incident inc)
        {
            var p = inc.Crew; var r = inc.Robot;
            if (p.Gone) { inc.Crew = null; if (inc.Open) inc.CrewRetry = sim.Time + 5; return; }
            if (!p.AtRobot) return;
            if (inc.WorkStart < 0 && inc.ArriveT >= 0 && sim.Time - inc.ArriveT < SetupS) return;   // [UNITY CHANGE] a visible moment at the robot before work starts
            if (inc.WorkStart < 0) { inc.WorkStart = sim.Time; inc.CrewStatus = "Repairing"; Log(inc, "recovery", "Technician started work on " + r.Label + "."); }
            inc.Progress = (float)Math.Min(1, (sim.Time - inc.WorkStart) / WorkS); r.Repair = inc.Progress;
            if (inc.Progress < 1) return;
            r.Repair = -1; inc.CrewStatus = "Repair completed";
            // outcome (V6 recoverOutcome)
            bool hasFood = r.Order != null && r.Life == RobotLife.Delivering;
            if (inc.Kind == "interference") { inc.MechOK = sim.Rng.NextDouble() >= DamageChance; inc.FoodOK = !hasFood || sim.Rng.NextDouble() >= FoodOKChance; }
            else if (inc.Kind == "stranded") { inc.MechOK = false; }   // a failed drive motor is not repaired on the street
            else if (inc.Kind == "assist") { if (r.Fault == "motor") inc.MechOK = true; else if (r.Tipped) { inc.MechOK = sim.Rng.NextDouble() >= DamageChance; inc.FoodOK = !hasFood || sim.Rng.NextDouble() >= FoodOKChance; } }   // what the technician actually finds
            if (!inc.MechOK) Remove(inc);
            else if (!inc.FoodOK) { Log(inc, null, "The robot is fine but the food is not (" + inc.Cause + ")."); Restore(inc, "B", "robot restored, order compromised"); }
            else Restore(inc, "A", r.Tipped ? "robot set upright and checked" : !r.Connected ? "robot reconnected and checked" : r.Fault == "motor" ? "drive module replaced and tested" : "robot repaired");
        }

        /// <summary>Outcome A (restored, continues) or B (restored, returns empty; replacement order).</summary>
        void Restore(Incident inc, string outcome, string what)
        {
            var r = inc.Robot;
            if (r.Tipped) { r.UprightT = sim.Time; r.UprightFrom = r.TipAngle; }   // [UNITY CHANGE 2026-12-03] set upright: shown as a 1.2 s righting, the robot holds still meanwhile
            r.Fault = null; r.Tipped = false; r.TipAngle = 0; r.Connected = true; r.FaultUntil = 0; r.Repair = -1; r.StillT = 0; r.BlockT = 0; r.HeadOnT = 0;
            if (r.Crew != null && r.Crew.CrewFor == r) { inc.Departing = r.Crew; Leave(r.Crew); }
            r.Crew = null; inc.Crew = null;
            sim.Grid.Restore(r.Id);
            if (outcome == "B")
            {
                inc.Replacement = sim.Delivery.Replace(r.Order, r.Label + " was disrupted (" + inc.Cause + ")");
                if (inc.Replacement != null) Replacements++;
                sim.Delivery.ReturnEmpty(r, "food compromised");
            }
            else Resume(r);
            Restored++;
            Resolve(inc, outcome, (outcome == "A" ? "(A) " + what + "; it continues on an updated route." : "(B) " + what + "; replacement " + (inc.Replacement ?? "not possible yet") + "; the robot returns empty."));
        }

        /// <summary>[UNITY CHANGE] After a repair the robot moves again: a fresh route to wherever its job takes it next (the
        /// pickup, the customer, or a restaurant), planned from where it stands with what the Grid now knows.</summary>
        void Resume(Robot r)
        {
            r.Wait = 0; r.Dwell = 0;
            WalkNetwork.Spot? to = null;
            if (r.Life == RobotLife.Assigned && r.Order != null) to = r.Order.From.Pickup;
            else if (r.Life == RobotLife.Delivering && r.Order != null) to = r.Order.Drop;
            else if (r.Life == RobotLife.Returning && r.ReturnTo != null) to = r.ReturnTo.Pickup;
            else if (r.HasRoute && r.Target.Edge >= 0) to = r.Target;
            if (to != null) { if (!sim.Delivery.Go(r, to.Value)) sim.Delivery.Arrived(r); }
            else if (!PedestrianController.IsParked(r)) sim.Delivery.ReturnEmpty(r, "back to base after repair");
            r.Status = r.HasRoute ? "RESUMING ROUTE" : r.Status;
        }

        /// <summary>Outcome C: not safe to run → collected for maintenance (leaves the street); the order is replaced.</summary>
        void Remove(Incident inc)
        {
            var r = inc.Robot;
            if (r.Order != null && r.Order.State != OrderState.Delivered)
            {
                if (r.Life == RobotLife.Delivering) { inc.Replacement = sim.Delivery.Replace(r.Order, r.Label + " collected for maintenance"); if (inc.Replacement != null) Replacements++; }
                else sim.Delivery.Reassign(r.Order);   // food not picked up yet: another robot takes the same order
            }
            if (r.Crew != null && r.Crew.CrewFor == r) { inc.Departing = r.Crew; Leave(r.Crew); }
            r.Crew = null; inc.Crew = null; r.Order = null; r.Life = RobotLife.Maintenance; r.Route = null; r.Gone = true; r.Repair = -1; Removed++;
            sim.Event("MAINTENANCE", r.Label + " collected for maintenance (" + inc.Cause + ")");
            Resolve(inc, "C", "(C) " + r.Label + " is not safe to run (" + inc.Cause + "): collected for maintenance." + (inc.Replacement != null ? " Replacement " + inc.Replacement + "." : ""));
        }

        void Resolve(Incident inc, string outcome, string text)
        {
            inc.Outcome = outcome; inc.Stage = IncStage.Resolved; inc.StageT = sim.Time; inc.ResolvedT = sim.Time; inc.NeedPeople = false;
            Log(inc, "resolved", text);
            var g = sim.Grid; g.ClearFor(inc.RobotId);
            if (inc.Blocked && inc.Seg != null) { g.ClearBlocked(inc.Seg); inc.Blocked = false; }
            if (inc.Seg != null) foreach (var q in sim.Robots) foreach (var e in sim.RobotNet.Edges) if (e.Seg == inc.Seg) q.KnownBlocked.Remove(e.Id);   // its own avoidance of the stopped robot ends too
            if (inc.Grid) g.Emit("RESOLVED", inc.Title + ": " + text + (inc.Seg != null ? " Segment reopened; operator, please verify." : ""), inc.RobotId, inc.CoName, "resolved", "resolved");
            sim.Event("RESOLVED", "#" + inc.Id + " " + text);
        }

        // ---------------- abnormal inactivity (Phase 5, V6 opTick) ----------------
        static readonly string[] Legit = { "RED SIGNAL", "PEDESTRIAN", "PEOPLE", "PERSON", "ROBOT AHEAD", "ROBOT HEAD-ON", "OBSTACLE", "LANE", "CROWD", "CAR", "CURB", "SLOT", "GIVING WAY", "YIELD", "AVAILABLE", "COLLECTING", "HANDING", "WAITING TO START", "MANUAL", "REPAIR", "STEPPING", "PASSING", "BACKING" };
        /// <summary>V6 legitWhy: the robot's own reported reason for standing still, or null.</summary>
        public static string LegitWhy(Robot r)
        {
            if (r.Hold != null) return "following an active Grid instruction";
            var s = r.Status ?? ""; foreach (var k in Legit) if (s.Contains(k)) return s.ToLowerInvariant();
            return null;
        }

        /// <summary>V6 opAbnormal: why the Grid flags this robot (never legitimate waiting), or null.</summary>
        public string AbnormalWhy(Robot r)
        {
            if (r == null || r.Gone || !r.Connected || r.OpCtl || r.Crew != null || !r.HasRoute || r.Wait > 0 || r.Tipped || r.Fault != null) return null;
            if (r.FaultUntil > sim.Time) return "navigation fault: stopped although its path is clear";
            if (r.HeadOnT > 8) return "repeated stop–advance–freeze cycle (" + Math.Round(r.HeadOnT) + " s)";
            if (r.StillT > AbnormalAfter && LegitWhy(r) == null) return "idle " + Math.Round(r.StillT) + " s with no valid reason reported";
            return null;
        }

        void Abnormal()
        {
            foreach (var r in sim.Robots)
            {
                var why = AbnormalWhy(r); if (why == null || r.FaultUntil > sim.Time || OpenFor(r) != null) continue;   // navigation faults open a stranded incident
                var inc = New(r, "abnormal", r.Label + ": abnormal inactivity", why); inc.Grid = true; inc.GridT = sim.Time; inc.Stage = IncStage.Inspector; inc.Alert = true;
                Log(inc, "confirmed", "Grid compared " + r.Label + "'s reports (stopped " + Math.Round(r.StillT) + " s, no red light, no Grid hold, nothing in its path reported). Classified as abnormal inactivity.");
                sim.Grid.Emit("OBSERVE", "Abnormal inactivity: " + r.Label + " (" + why + "). Operator alerted; manual control available while it stays connected.", r.Id, inc.CoName, "abnormal", "alert");
                sim.Event("INCIDENT", "#" + inc.Id + " " + inc.Title);
            }
        }

        void AbnormalStep(Incident inc)
        {
            var r = inc.Robot;
            if (!r.OpCtl && r.StillT <= 0 && sim.Time - inc.T > 2) { Resolve(inc, "A", "(A) " + r.Label + " is moving again."); return; }
            if (!r.OpCtl && inc.ManualT < 0 && sim.Time - inc.T > CrewFallback)
            {   // nobody drove it: the company retries remotely and backs it out
                Log(inc, "recovery", inc.CoName + " retried remotely after " + CrewFallback + " s without operator action: backing the robot out.");
                if (RobotController.TurnBack(sim, r, "REMOTE RESET BY " + inc.CoName.ToUpperInvariant())) { r.StillT = 0; Resolve(inc, "A", "(A) backed out remotely by " + inc.CoName + "."); }
                else inc.ManualT = sim.Time;   // could not: leave it to the operator
            }
        }

        // ---------------- log ----------------
        public void Log(Incident inc, string stage, string text)
        {
            inc.Log.Add(new IncidentEntry { T = sim.Time, Stage = stage, Text = text });
            if (stage == "recovery" && inc.Stage < IncStage.Recovery && inc.Crew != null) inc.Stage = IncStage.Recovery;
        }

        internal void Resolved(Incident inc, string outcome, string text) => Resolve(inc, outcome, text);
    }
}
