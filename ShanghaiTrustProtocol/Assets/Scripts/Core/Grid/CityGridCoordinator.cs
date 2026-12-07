// City AI Supervisor Grid — a 1:1 port of prototype/v6/coord.js (deterministic rules, no machine learning) onto the real
// street graph (GridGraph). Migration rule: keep coord.js semantics identical; refactor only once the parity tests are green.
//
// Inputs each tick: robot snapshots (position, street route, status — never people). On demand: robot sensor observations
// (anonymous crowd counts, obstacle / clear per segment) and operator reports. Outputs: per-robot instructions
// (go / hold / reroute) and a decision log.
// Locked rules (PROJECT_MEMORY.md): earliest registration never wins priority; slots only within the anti-hoarding claim
// window; whoever can give way most cheaply yields (wait vs detour), adjusted for perishable cargo and a cross-company
// fairness ledger; reroute only for a meaningful gain and not more often than the cooldown; people first is local and
// absolute (robots keep their own sensors and safe-stop; hold points are never on ramps or crossings).
//
// Also kept here (operator knowledge, V6 operator.js GK): heartbeats and per-segment reports, read by GridKnowledge.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using STP.Core.Sim;

namespace STP.Core.Grid
{
    /// <summary>[V6 coord.js DEF] — times in s, lengths in m (V6 speed 80 px/s at 30 px/m).</summary>
    public sealed class GridConfig
    {
        public double Speed = 80.0 / 30, CrossWait = 6, Horizon = 22, ClaimWindow = 9, ImproveAbs = 6, ImproveRel = 0.15, Cooldown = 12,
            Busy = 4, Congested = 7, CrowdTTL = 6, CrowdMaxWait = 60, ObstacleTTL = 90, LostAfter = 1.5, AutoEscalate = 30;
        public bool CrowdAware = true;
    }

    public enum GridCmd { Go, Hold, Reroute }
    public enum SegStatus { Free, Busy, Congested, Blocked }

    public sealed class GridInstruction
    {
        public int Seq; public GridCmd Cmd; public string Why; public double T; public bool Acked; public bool? Followed;
        public string Unit, HoldLabel, From, CrowdE; public int HoldDir; public List<GridStep> Route; public bool FromCurrent, StartedOutside, RerouteTried;
        public long? To0; public double? T0; public int FairFor;
    }

    /// <summary>What a robot shares with the Grid each tick (V6 realTick snaps).</summary>
    public sealed class GridSnap
    {
        public int Id; public string Name, Co, CoName; public Vector2 Pos;
        public List<GridStep> Route; public int Ri; public float Prog;
        public string InUnit; public bool Hot, Stopped, Blocking, HeadOn, AtHold, Conn = true;
        public bool OutOfService;   // [UNITY CHANGE 2026-12-03] the robot reports it cannot drive (overturned / fault / under repair)
        public long Dest; public string DestLabel;
    }

    /// <summary>The Grid's registry entry for a robot on the street.</summary>
    public sealed class GridRobot
    {
        public int Id; public string Name, Co, CoName;
        public GridInstruction Ins; public double LastReroute = -99, LastSeen, LostT, NoHoldT = -99, ViolT; public bool Detour, Compliant = true, Lost, Flagged, AutoEsc;
        public Vector2 Pos; public List<GridStep> Route; public int Ri; public float Prog; public string InUnit, Edge, BlockingSeg;
        public bool Hot, Stopped, HeadOn, AtHold, OutOfService; public long Dest; public string DestLabel;
        public string CrowdDone;   // [UNITY CHANGE] crowd segment it already waited the maximum for: not held before it again (V6 re-held at once)
        public string Label => CoName + " " + Name;
    }

    public sealed class SegState { public int Crowd; public double CrowdT = -99; public string Blocked; public double BlockedT; public int Src; }

    public sealed class GridConflict { public string Key, Unit, Mode; public int A, B, Yielder; public double T; public bool HeadOn, Done; }

    public sealed class RobotRecord
    {
        public int Id; public string Label, Company;
        public Vector2 LastPos, LastDir = new Vector2(1, 0); public double LastT; public string LastStatus;   // LastDir: reported heading (unit vector)
    }

    public sealed class SegmentReport { public int RobotId; public double T; public bool Blocked, Clear; public int Count = -1; }

    public sealed class SegmentCondition
    {
        public string Seg; public readonly List<SegmentReport> Reports = new List<SegmentReport>();
        public bool Blocked; public double LastT;
    }

    public sealed class GridEvent { public double T; public string Tag, Text, Co, Status, Kind; public int RobotId; }

    public sealed class CityGridCoordinator
    {
        public bool On = true;                       // Protocol ON/OFF: OFF = robots plan alone and report nothing
        public readonly GridConfig C = new GridConfig();
        public readonly GridGraph G;
        public double BeatEvery = 0.25;              // [V6 GK_CFG.beat]
        public Action<int, string> OnEscalate, OnViolation;

        // decision state (coord.js: R, seg, ledger, conflicts)
        public readonly Dictionary<int, GridRobot> Registry = new Dictionary<int, GridRobot>();
        readonly Dictionary<string, SegState> seg = new Dictionary<string, SegState>();
        public readonly Dictionary<string, int> Ledger = new Dictionary<string, int>();
        public readonly List<GridConflict> Conflicts = new List<GridConflict>();
        double t, acc; int seq;

        // operator knowledge (GridKnowledge) and the event log
        public readonly Dictionary<int, RobotRecord> Robots = new Dictionary<int, RobotRecord>();
        public readonly Dictionary<string, SegmentCondition> Segments = new Dictionary<string, SegmentCondition>();
        public readonly List<GridEvent> Log = new List<GridEvent>();
        public int EventCount;                       // total events ever emitted (Log keeps the last 300)
        readonly Dictionary<int, double> lastBeat = new Dictionary<int, double>();

        public CityGridCoordinator(GridGraph g = null)
        {
            G = g ?? new GridGraph();
            foreach (var id in G.Edges.Keys) seg[id] = new SegState();
        }

        public double Now => t;
        public SegState Seg(string id) { SegState s; return seg.TryGetValue(id, out s) ? s : null; }
        public IEnumerable<KeyValuePair<string, SegState>> AllSegs => seg;

        // ---------------- labels ----------------
        static string Lab(GridRobot r) => r.CoName + " " + r.Name;
        public string ELabel(string id)
        {
            GridEdge e; if (id == null || !G.Edges.TryGetValue(id, out e)) return id ?? "?";
            if (e.Unit != null) return G.Units[e.Unit].Label;
            return e.Name + " (" + Math.Round(e.Len) + " m)";
        }
        string RouteLabel(List<GridStep> steps)
        {
            bool nar = steps.Any(s => G.Edges[s.E].Narrow);
            return steps.Count + " street segments" + (nar ? ", via a narrow sidewalk" : "") + ", no road crossings";
        }

        // ---------------- segment status (shared map of observations) ----------------
        public SegStatus Status(string id)
        {
            SegState s; if (id == null || !seg.TryGetValue(id, out s)) return SegStatus.Free;
            if (s.Blocked != null) return SegStatus.Blocked;
            double f = G.Edges[id].Narrow ? .5 : 1;   // a narrow sidewalk congests with half as many people
            if (s.Crowd >= Math.Ceiling(C.Congested * f)) return SegStatus.Congested;
            if (s.Crowd >= Math.Ceiling(C.Busy * f)) return SegStatus.Busy;
            return SegStatus.Free;
        }

        double EdgeCost(GridEdge e, GridRobot r, long from, long to, bool aware)
        {
            double c = e.Len / C.Speed * (e.Narrow ? 1.3 : 1);   // narrow sidewalks are slower (single file, people)
            if (!aware) return c;
            var st = Status(e.Id);
            if (st == SegStatus.Blocked) return double.PositiveInfinity;
            if (st == SegStatus.Congested) c += 35; else if (st == SegStatus.Busy) c += 6;
            if (e.Unit != null && r != null)
            {   // expected wait if the passage is busy the other way
                int d = to == G.Units[e.Unit].B ? 1 : -1; var u = UnitUse(e.Unit);
                if (u.dirs.Count > 0 && !u.dirs.Contains(d)) c += 8;
            }
            return c;
        }
        GridPath PlanInternal(long from, long to, GridRobot r, bool aware, string avoidUnit = null) =>
            G.Path(from, to, (e, a, b) => avoidUnit != null && e.Unit == avoidUnit ? double.PositiveInfinity : EdgeCost(e, r, a, b, aware));
        double RemCost(GridRobot r, bool aware)
        {
            double c = 0;
            for (int i = Math.Max(0, r.Ri); i < r.Route.Count; i++)
            {
                var s = r.Route[i]; double ec = EdgeCost(G.Edges[s.E], r, s.From, s.To, aware);
                c += i == r.Ri ? ec * (1 - r.Prog) : ec;
            }
            return c;
        }

        // ---------------- passage (unit) bookkeeping ----------------
        int UnitIdx(List<GridStep> route, int ri, string uid) { if (route == null) return -1; for (int i = Math.Max(0, ri); i < route.Count; i++) if (G.Edges[route[i].E].Unit == uid) return i; return -1; }
        int UnitIdx(GridRobot r, string uid) => UnitIdx(r.Route, r.Ri, uid);
        int UnitDir(GridRobot r, int i) { var s = r.Route[i]; return s.To == G.Units[G.Edges[s.E].Unit].B ? 1 : -1; }
        double EtaTo(GridRobot r, int idx)
        {
            double tt = 0;
            for (int i = Math.Max(0, r.Ri); i < idx; i++) { double len = G.Edges[r.Route[i].E].Len / C.Speed; tt += i == r.Ri ? len * (1 - r.Prog) : len; }
            return tt;
        }
        double UnitLen(string uid) => G.Units[uid].Len / C.Speed;
        (List<GridRobot> inside, List<int> dirs) UnitUse(string uid)
        {
            var inside = new List<GridRobot>(); var dirs = new List<int>();
            foreach (var r in Registry.Values) if (r.InUnit == uid) { inside.Add(r); int i = UnitIdx(r, uid); if (i >= 0) { int d = UnitDir(r, i); if (!dirs.Contains(d)) dirs.Add(d); } }
            return (inside, dirs);
        }

        // ---------------- instructions ----------------
        sealed class InsData { public string Unit, HoldLabel, From; public int HoldDir; public List<GridStep> Route; public bool FromCurrent, Detour, Force; }

        void Instruct(GridRobot r, GridCmd cmd, InsData data, string why, bool quiet = false)
        {
            var prev = r.Ins;
            double? firstT = prev != null && prev.Cmd == cmd && cmd == GridCmd.Reroute && prev.Followed != true && prev.Acked ? (prev.T0 ?? prev.T) : (double?)null;   // a reroute re-sent before the robot followed the last one: compliance is judged from the first time
            if (cmd == GridCmd.Hold && r.NoHoldT > t && (data == null || !data.Force)) return;   // the robot reported its hold point unreachable: don't send it there again for a while
            r.Ins = new GridInstruction { Seq = ++seq, Cmd = cmd, Why = why, T = t, Unit = data?.Unit, HoldLabel = data?.HoldLabel, HoldDir = data?.HoldDir ?? 0, Route = data?.Route, From = data?.From, FromCurrent = data != null && data.FromCurrent,
                StartedOutside = !(data != null && data.Unit != null && r.InUnit == data.Unit) };
            if (cmd == GridCmd.Reroute)
            {
                r.LastReroute = t; r.Detour = data != null && data.Detour;
                if (data != null && data.FromCurrent && r.Route != null && r.Ri < r.Route.Count) r.Ins.To0 = r.Route[r.Ri].To;
                if (firstT != null) r.Ins.T0 = firstT;
            }
            if (!quiet) Emit("INSTRUCT", (cmd == GridCmd.Reroute ? "Rerouting instruction issued to " : cmd == GridCmd.Hold ? "Yield instruction issued to " : "Go-ahead issued to ") + Lab(r) + ".", r.Id, r.CoName, "sent, awaiting confirmation", "instruct");
        }

        // ---------------- registry ----------------
        void Sync(List<GridSnap> snaps)
        {
            var seen = new HashSet<int>();
            foreach (var s in snaps)
            {
                if (s.Route == null || s.Route.Count == 0) continue;
                seen.Add(s.Id);
                GridRobot r;
                if (!Registry.TryGetValue(s.Id, out r))
                {
                    r = new GridRobot { Id = s.Id, Name = s.Name, Co = s.Co, CoName = s.CoName, LastSeen = t };
                    Registry[s.Id] = r;
                    double c0 = 0; foreach (var q in s.Route) c0 += EdgeCost(G.Edges[q.E], null, q.From, q.To, false);
                    Emit("ROUTE REG", Lab(r) + " registered a delivery route to " + s.DestLabel + " (" + RouteLabel(s.Route) + ", about " + Math.Round(c0) + " s).", r.Id, r.CoName, "registered", "reg");
                }
                r.Pos = s.Pos; r.Route = s.Route; r.Ri = s.Ri; r.Prog = s.Prog; r.InUnit = s.InUnit; r.Hot = s.Hot; r.Stopped = s.Stopped; r.OutOfService = s.OutOfService;
                if (s.Blocking && r.BlockingSeg == null && s.Ri < s.Route.Count && !r.Lost)
                {   // a robot that stopped for good is an obstacle for everyone else
                    var be = s.Route[s.Ri].E; var ss = Seg(be);
                    if (ss != null && ss.Blocked == null)
                    {
                        ss.Blocked = "stopped robot"; ss.BlockedT = t; ss.Src = s.Id; r.BlockingSeg = be;
                        Emit("OBSERVE", Lab(r) + " has stopped on " + ELabel(be) + ". Segment marked blocked for other robots until it moves.", s.Id, r.CoName, "segment blocked", "observe");
                    }
                }
                else if (!s.Blocking && r.BlockingSeg != null) { var bs = Seg(r.BlockingSeg); if (bs != null && bs.Src == s.Id && bs.Blocked == "stopped robot") bs.Blocked = null; r.BlockingSeg = null; }
                r.Dest = s.Dest; r.DestLabel = s.DestLabel; r.HeadOn = s.HeadOn; r.AtHold = s.AtHold; r.Edge = s.Ri < s.Route.Count ? s.Route[s.Ri].E : null;
                if (s.Conn) { r.LastSeen = t; if (r.Lost) { r.Lost = false; Emit("RECONNECT", Lab(r) + " is sharing its status again.", r.Id, r.CoName, "reconnected", "resolved"); } }
            }
            foreach (var id in Registry.Keys.ToList()) if (!seen.Contains(id)) Registry.Remove(id);   // conflict records kept: a delivered robot counts as 'past the passage'
        }

        // ---------------- the decision loop ----------------
        void Decide()
        {
            // 1. decay shared observations
            foreach (var kv in seg)
            {
                var s = kv.Value;
                if (s.Crowd != 0 && t - s.CrowdT > C.CrowdTTL) s.Crowd = 0;
                if (s.Blocked != null && s.Blocked != "offline robot" && s.Blocked != "inspector report" && s.Blocked != "operator report" && t - s.BlockedT > C.ObstacleTTL) s.Blocked = null;
            }
            // 1b. crowd waits: release only on a FRESH report that the segment is no longer congested (unobserved ≠ clear), or after the max wait
            foreach (var r in Registry.Values.ToList())
            {
                var I = r.Ins; if (I == null || I.Cmd != GridCmd.Hold || I.CrowdE == null) continue;
                var s = Seg(I.CrowdE); bool fresh = s != null && s.CrowdT > I.T + 1 && t - s.CrowdT <= C.CrowdTTL;
                if (fresh && Status(I.CrowdE) != SegStatus.Congested) Instruct(r, GridCmd.Go, null, ELabel(I.CrowdE) + " has cleared (robots report " + s.Crowd + " people)");
                else if (t - I.T > C.CrowdMaxWait) { r.CrowdDone = I.CrowdE; Instruct(r, GridCmd.Go, null, "waited " + C.CrowdMaxWait + " s: proceed slowly, yielding to every person"); }
            }
            // 2. lost contact
            foreach (var r in Registry.Values.ToList())
            {
                if (!r.Lost && t - r.LastSeen > C.LostAfter)
                {
                    r.Lost = true; int aff = 0; var e = r.Edge;
                    if (e != null && seg.ContainsKey(e)) { seg[e].Blocked = "offline robot"; seg[e].BlockedT = t; seg[e].Src = r.Id; }
                    var nn = G.Nearest(r.Pos, 3);   // it also physically occupies the sidewalk segments around where it stopped
                    if (nn != null) foreach (var id in G.Adj[nn.Value]) { var ss = seg[id]; if (ss.Blocked == null) { ss.Blocked = "offline robot"; ss.BlockedT = t; ss.Src = r.Id; } }
                    foreach (var q in Registry.Values) if (q != r && q.Route != null && q.Route.Skip(q.Ri).Any(s => s.E == e)) aff++;
                    Emit("DISCONNECT", "Lost contact with " + Lab(r) + " (no status for " + C.LostAfter + " s). Last known position kept; " + ELabel(e) + " marked blocked. " + aff + " approaching robot(s) notified not to rely on old route data.", r.Id, r.CoName, aff + " robot(s) notified", "alert");
                    r.LostT = t;
                }
                if (r.Lost && !r.AutoEsc && t - r.LostT > C.AutoEscalate)
                {
                    r.AutoEsc = true;
                    Emit("ESCALATE", "No response from " + Lab(r) + " for " + C.AutoEscalate + " s. Grid requested " + r.CoName + "'s remote operator and a street marshal.", r.Id, r.CoName, "escalated automatically", "alert");
                    OnEscalate?.Invoke(r.Id, "auto");
                }
            }
            // 3. compliance + follow-through
            foreach (var r in Registry.Values.ToList())
            {
                var I = r.Ins; if (I == null || r.Lost) continue;
                if (I.Cmd == GridCmd.Hold)
                {
                    if (I.Unit != null && r.InUnit == I.Unit && !r.Flagged && I.Acked && I.StartedOutside && t - I.T > 1) Violation(r, "entered " + G.Units[I.Unit].Label + " while told to wait");   // only if it was outside when told, and confirmed
                    else if (r.AtHold && I.Followed == null) { I.Followed = true; Emit("FOLLOW", Lab(r) + " is waiting at the " + I.HoldLabel + " as instructed.", r.Id, r.CoName, "instruction followed", "follow"); }
                }
                else if (I.Cmd == GridCmd.Reroute && I.Acked)
                {
                    var cur = r.Route != null && r.Ri < r.Route.Count ? r.Route[r.Ri] : (GridStep?)null;
                    bool turned = I.FromCurrent && cur != null && cur.Value.E == I.From && I.To0 != null && cur.Value.To != I.To0;   // turned back on the same segment
                    bool onNew = I.Route.Any(s => s.E == r.Edge) || (I.FromCurrent && (r.Edge != I.From || turned));
                    if (onNew && I.Followed == null && t - I.T > 0.5) { I.Followed = true; Emit("FOLLOW", Lab(r) + " is following the updated route.", r.Id, r.CoName, "instruction followed", "follow"); }
                    else if (I.Followed != true && !onNew && t - (I.T0 ?? I.T) > 3 && !r.Flagged && r.Edge != null && I.Route.Count > 0 && r.Edge != I.From) Violation(r, "kept its old route after confirming the reroute");   // once seen following, finishing that route is not a violation
                    else if (I.Followed != true && I.FromCurrent && !onNew && t - (I.T0 ?? I.T) > 6 && !r.Flagged && cur != null && cur.Value.E == I.From && cur.Value.To == I.To0) Violation(r, "kept driving toward the blocked segment after confirming the reroute");
                }
            }
            // a hold for a unit that is no longer on the robot's route (it rerouted) is released
            foreach (var r in Registry.Values.ToList()) { var I = r.Ins; if (I != null && I.Cmd == GridCmd.Hold && I.Unit != null && r.Route != null && UnitIdx(r, I.Unit) < 0 && r.InUnit != I.Unit) Instruct(r, GridCmd.Go, null, "route no longer uses " + G.Units[I.Unit].Label, true); }
            // 4. passages: predict conflicts before robots meet, then grant / hold / reroute
            foreach (var uid in G.Units.Keys) CoordinateUnit(uid);
            // 5. congestion / blockage ahead: reroute early (and back again when clear)
            foreach (var r in Registry.Values.ToList()) if (!r.Lost && r.Compliant) RerouteCheck(r);
        }

        void Violation(GridRobot r, string what)
        {
            r.Flagged = true; r.Compliant = false; r.ViolT = t;
            Emit("VIOLATION", Lab(r) + " did not follow its Grid instruction: " + what + ".", r.Id, r.CoName, "NOT followed: nearby robots told to hold; inspector review needed", "alert");
            foreach (var q in Registry.Values.ToList())
            {   // protect everyone else: robots heading into the same passage hold
                if (q == r || q.Lost || !q.Compliant) continue;
                var uid = r.InUnit ?? r.Ins?.Unit; if (uid == null) continue;
                int i = UnitIdx(q, uid); if (i < 0 || q.InUnit == uid) continue;
                var h = HoldFor(q, uid, i);
                Instruct(q, GridCmd.Hold, new InsData { Unit = uid, HoldLabel = h.label, HoldDir = h.dir }, "non-compliant " + Lab(r) + " is in " + G.Units[uid].Label + "; waiting is safer than meeting it head-on");
            }
            OnViolation?.Invoke(r.Id, what);
        }

        /// <summary>Queue position at the lane entrance so held robots know their place.</summary>
        (string label, int dir) HoldFor(GridRobot r, string uid, int i)
        {
            int d = UnitDir(r, i), k = 0;
            foreach (var q in Registry.Values) if (q != r && q.Ins != null && q.Ins.Cmd == GridCmd.Hold && q.Ins.Unit == uid && q.Ins.HoldDir == d) k++;
            return ("pull-over spot at the lane entrance" + (k > 0 ? " (queue " + (k + 1) + ")" : ""), d);
        }

        sealed class Cand { public GridRobot R; public int I, D; public double Eta, TOut; public bool Inside; }

        void CoordinateUnit(string uid)
        {
            var use = UnitUse(uid); double uL = UnitLen(uid); var cands = new List<Cand>();
            foreach (var r in Registry.Values.ToList())
            {
                if (r.Lost || r.InUnit == uid) continue;
                int i = UnitIdx(r, uid); if (i < 0) continue;
                if (i == r.Ri && r.Prog > 0.5 && !(G.Edges[r.Route[r.Ri].E].Unit == uid && UnitIdx(r.Route, i + 1, uid) >= 0))
                {   // already on the passage's last segment, past halfway: it is LEAVING, not approaching
                    if (r.Ins != null && r.Ins.Cmd == GridCmd.Hold && r.Ins.Unit == uid) Instruct(r, GridCmd.Go, null, "already leaving " + G.Units[uid].Label, true);
                    continue;
                }
                double eta = EtaTo(r, i); if (eta > C.Horizon) continue;
                cands.Add(new Cand { R = r, I = i, D = UnitDir(r, i), Eta = eta, TOut = eta + uL + 1 });
            }
            cands.Sort((a, b) => a.Eta.CompareTo(b.Eta));
            var lanes = use.inside.Select(r => { int i = UnitIdx(r, uid); return new Cand { R = r, D = i >= 0 ? UnitDir(r, i) : 0, Eta = 0, TOut = uL * (1 - r.Prog) + 1, Inside = true }; }).ToList();
            foreach (var r in Registry.Values)
            {   // just leaving: still on the passage's last segment, or within ~3 m past its end. The exit is shared with the pocket, so it still counts as occupied.
                if (r.Lost || r.InUnit == uid || r.Route == null || r.Ri >= r.Route.Count) continue;
                var cur = r.Route[r.Ri]; GridStep? prev = r.Ri > 0 ? r.Route[r.Ri - 1] : (GridStep?)null; var e0 = G.Edges[cur.E];
                bool onLast = e0.Unit == uid && r.Prog > 0.5, past = prev != null && G.Edges[prev.Value.E].Unit == uid && e0.Unit == null && r.Prog * e0.Len < 3;
                if (!onLast && !past) continue;
                var sg = onLast ? cur : prev.Value;
                lanes.Add(new Cand { R = r, D = sg.To == G.Units[uid].B ? 1 : -1, Eta = 0, TOut = 1.5, Inside = true });
            }
            var considered = new List<Cand>(lanes);   // robots inside or committed to entering (predicted, not yet granted)
            // fairness: once a robot has waited 20 s, new arrivals from the other direction wait for it (no starvation)
            var starved = cands.Where(c => c.R.Ins != null && c.R.Ins.Cmd == GridCmd.Hold && c.R.Ins.Unit == uid && t - c.R.Ins.T > 20).ToList();
            foreach (var c in cands)
            {
                if (!starved.Any(s => s.D != c.D) || (c.R.Ins != null && c.R.Ins.Cmd == GridCmd.Hold) || c.Eta > C.ClaimWindow) continue;
                var s0 = starved.First(s => s.D != c.D); var h = HoldFor(c.R, uid, c.I);
                Instruct(c.R, GridCmd.Hold, new InsData { Unit = uid, HoldLabel = h.label, HoldDir = h.dir }, "fairness: " + Lab(s0.R) + " has waited " + Math.Round(t - s0.R.Ins.T) + " s for this passage");
                if (c.R.Ins != null) c.R.Ins.FairFor = s0.R.Id;   // keep this hold until that robot has had its turn
            }
            var movers = lanes.Concat(cands.Where(c => !(c.R.Ins != null && c.R.Ins.Cmd == GridCmd.Hold))).ToList();   // anyone waiting at the entrance is not oncoming traffic
            foreach (var c in cands)
            {
                var r = c.R; var I = r.Ins;
                var opp = considered.Where(g => g.D != c.D && g.TOut > c.Eta - 0.5).ToList();
                if (I != null && I.Cmd == GridCmd.Hold && I.Unit == uid)
                {
                    var still = movers.Where(g => g.D != c.D && g.TOut > c.Eta - 0.5).ToList();   // anyone still due through the passage the other way?
                    if (still.Count > 0 && t - I.T > 30 && !I.RerouteTried && !lanes.Any(l => !l.R.Stopped))
                    {   // waited too long and whoever is in the passage has stopped (e.g. a broken robot): try a detour instead
                        I.RerouteTried = true; long? from = r.Ri < r.Route.Count ? r.Route[r.Ri].To : (long?)null; var alt = from != null ? PlanInternal(from.Value, r.Dest, r, true, uid) : null;
                        if (alt != null)
                        {
                            Emit("DECIDE", Lab(r) + " has waited " + Math.Round(t - I.T) + " s for " + G.Units[uid].Label + ". AI rerouted it around instead (" + RouteLabel(alt.Steps) + ").", r.Id, r.CoName, "reroute chosen", "decide");
                            Instruct(r, GridCmd.Reroute, new InsData { Route = alt.Steps, From = r.Edge, Detour = true }, "waited too long for the passage"); continue;
                        }
                    }
                    if (I.FairFor != 0) { GridRobot fr; if (Registry.TryGetValue(I.FairFor, out fr) && !fr.Lost && fr.Ins != null && fr.Ins.Cmd == GridCmd.Hold && fr.Ins.Unit == uid) continue; I.FairFor = 0; }   // fairness hold: the starved robot goes first
                    if (still.Count == 0 && c.Eta <= C.ClaimWindow)
                    {   // slot frees up
                        Instruct(r, GridCmd.Go, null, "passage clear", true);
                        Emit("SLOT", G.Units[uid].Label + " is clear. " + Lab(r) + " cleared to go (time slot granted).", r.Id, r.CoName, "proceeding", "decide");
                        considered.Add(c);
                    }
                    continue;
                }
                if (opp.Count == 0) { considered.Add(c); continue; }
                // potential conflict, predicted before the robots meet
                var p = opp[0]; var pr = p.R; string key = Math.Min(r.Id, pr.Id) + "|" + Math.Max(r.Id, pr.Id) + uid;
                if (Conflicts.Any(k => k.Key == key && !k.Done)) continue;
                var ch = Choose(c, p, uid);
                Conflicts.Add(new GridConflict { Key = key, A = r.Id, B = pr.Id, Unit = uid, T = t, Yielder = ch.loser.R.Id, Mode = ch.mode });
                Emit("PREDICT", "Potential conflict: " + Lab(r) + " and " + Lab(pr) + " are approaching " + G.Units[uid].Label + " from opposite ends (ETA " + Math.Round(c.Eta) + " s / " + (p.Inside ? "already inside" : Math.Round(p.Eta) + " s") + "). It fits only one robot.", r.Id, r.CoName + " / " + pr.CoName, "predicted " + Math.Round(c.Eta) + " s ahead", "predict");
                var L = ch.loser; var W = ch.winner;
                Ledger[L.R.Co] = (Ledger.ContainsKey(L.R.Co) ? Ledger[L.R.Co] : 0) + 1;
                if (ch.mode == "reroute")
                {
                    Emit("DECIDE", "AI found an alternative route for " + Lab(L.R) + " (" + RouteLabel(ch.alt.Steps) + ", " + (ch.altExtra < 0 ? Math.Round(-ch.altExtra) + " s shorter" : "+" + Math.Round(ch.altExtra) + " s") + "). Cheaper than waiting " + Math.Round(ch.wait) + " s.", L.R.Id, L.R.CoName, "reroute chosen", "decide");
                    Instruct(L.R, GridCmd.Reroute, new InsData { Route = ch.alt.Steps, From = L.R.Edge, Detour = true }, ch.why);
                }
                else
                {
                    var h = HoldFor(L.R, uid, L.I);
                    Emit("DECIDE", Lab(W.R) + " gets the first slot; " + Lab(L.R) + " waits at the " + h.label + " (≈" + Math.Round(ch.wait) + " s, cheaper than a " + (double.IsInfinity(ch.altExtra) ? "no" : "+" + Math.Round(ch.altExtra) + " s") + " detour).", L.R.Id, L.R.CoName, "yield chosen", "decide");
                    Instruct(L.R, GridCmd.Hold, new InsData { Unit = uid, HoldLabel = h.label, HoldDir = h.dir }, ch.why);
                }
                if (L == c) continue;
                considered.RemoveAll(g => g.R == L.R); considered.Add(c);
            }
            // a conflict is "prevented" once both robots are past the passage without meeting head-on
            foreach (var k in Conflicts)
            {
                if (k.Done || k.Unit != uid) continue;
                GridRobot a, b; Registry.TryGetValue(k.A, out a); Registry.TryGetValue(k.B, out b);
                if ((a != null && a.HeadOn) || (b != null && b.HeadOn)) k.HeadOn = true;
                Func<GridRobot, bool> past = x => x == null || (UnitIdx(x, uid) < 0 && x.InUnit != uid);
                if (past(a) && past(b))
                {
                    k.Done = true;
                    if (k.HeadOn) Emit("RESOLVED", "Conflict resolved after a close encounter in " + G.Units[uid].Label + ".", k.A, null, "resolved (not prevented)", "resolved");
                    else Emit("PREVENTED", "Conflict prevented. " + (a != null ? Lab(a) : "robot") + " and " + (b != null ? Lab(b) : "robot") + " passed " + G.Units[uid].Label + " without meeting; both continue their deliveries.", k.A, null, "conflict prevented", "resolved");
                }
            }
        }

        /// <summary>Who gives way: cheapest to yield (wait vs detour), cargo slack, fairness ledger. Registration time is NOT used.</summary>
        (Cand loser, Cand winner, string mode, GridPath alt, double altExtra, double wait, string why) Choose(Cand c, Cand p, string uid)
        {
            Func<GridRobot, double> edgeRem = r => { if (r.Ri >= r.Route.Count) return 0; var s = r.Route[r.Ri]; return EdgeCost(G.Edges[s.E], r, s.From, s.To, true) * (1 - r.Prog); };
            Func<Cand, Cand, (Cand x, double wait, GridPath alt, double altExtra, double score)> opt = (x, y) =>
            {
                double wait = Math.Max(0, y.TOut - x.Eta) + 1.5, altExtra = double.PositiveInfinity; GridPath alt = null;
                if (!x.Inside && x.R.Ri < x.R.Route.Count)
                {
                    long from = x.R.Route[x.R.Ri].To; alt = PlanInternal(from, x.R.Dest, x.R, true, uid);
                    if (alt != null) altExtra = alt.Cost - (RemCost(x.R, true) - edgeRem(x.R));
                }
                double best = Math.Min(wait, altExtra), score = best + (x.R.Hot ? 3 : 0) + 2 * ((Ledger.ContainsKey(x.R.Co) ? Ledger[x.R.Co] : 0) - MinLedger());   // a company that already yielded more is less likely to yield again
                return (x, wait, alt, altExtra, score);
            };
            var oc = opt(c, p); bool hasOp = !p.Inside; var opv = hasOp ? opt(p, c) : oc;
            var lose = (!hasOp || oc.score <= opv.score) ? oc : opv; var win = lose.x == c ? p : c;
            string mode = lose.altExtra + C.ImproveAbs < lose.wait ? "reroute" : "hold";
            string why = p.Inside && lose.x == c ? Lab(p.R) + " is already in the passage and clears it first"
                : (mode == "reroute" ? "a detour costs less than waiting" : "waiting ≈" + Math.Round(lose.wait) + " s costs less than a detour") + (lose.x.R.Hot ? "" : "; its cargo can wait") + "; booking time not used";
            return (lose.x, win, mode, lose.alt, lose.altExtra, lose.wait, why);
        }
        int MinLedger() => Ledger.Count == 0 ? 0 : Ledger.Values.Min();

        /// <summary>Crowd-Aware Sidewalk Management: no safe detour and the very next segment is severely congested → wait at a
        /// safe spot before it (never push into a dense crowd); released when a fresh report says it cleared.</summary>
        bool CrowdWait(GridRobot r)
        {
            if (!C.CrowdAware || (r.Ins != null && r.Ins.Cmd == GridCmd.Hold)) return false;
            if (r.Ri + 1 >= r.Route.Count) return false; var nx = r.Route[r.Ri + 1];
            if (Status(nx.E) != SegStatus.Congested || r.Prog < 0.4 || nx.E == r.CrowdDone) return false;
            Instruct(r, GridCmd.Hold, new InsData { HoldLabel = "safe spot before the crowd" }, ELabel(nx.E) + " is too crowded for safe robot movement (" + seg[nx.E].Crowd + " people reported, count only) and there is no reasonable detour");
            if (r.Ins == null || r.Ins.Cmd != GridCmd.Hold) return false;   // hold suppressed (robot reported its waiting point unreachable)
            r.Ins.CrowdE = nx.E;
            Emit("DECIDE", Lab(r) + " told to WAIT before " + ELabel(nx.E) + ": severe pedestrian congestion, no safe detour. It resumes when robots report the sidewalk has cleared.", r.Id, r.CoName, "crowd wait", "decide");
            return true;
        }

        void RerouteCheck(GridRobot r)
        {
            if (r.Route == null || r.Ri >= r.Route.Count || (r.Ins != null && r.Ins.Cmd == GridCmd.Hold) || r.InUnit != null || r.OutOfService) return;   // a robot that cannot drive is not rerouted
            bool urgent = r.Route.Skip(r.Ri).Take(2).Any(q => Status(q.E) == SegStatus.Blocked);   // safety: a blocked path is never held back by the anti-flip-flop cooldown
            if (!urgent && t - r.LastReroute < C.Cooldown) return;
            var cur = r.Route[r.Ri];
            if (Status(cur.E) == SegStatus.Blocked && r.Prog < 0.9 && seg[cur.E].Src != r.Id && t - r.LastReroute > 2)
            {   // the segment the robot is about to use is blocked (e.g. a silent robot on it): re-plan from its start
                var alt0 = G.Path(cur.From, r.Dest, (e, a, b) => e.Id == cur.E ? double.PositiveInfinity : EdgeCost(e, r, a, b, true));
                if (alt0 != null)
                {
                    string why0 = ELabel(cur.E) + " is blocked (" + seg[cur.E].Blocked + "); robots must not rely on that path";
                    Emit("DECIDE", "Blocked ahead: AI re-planned " + Lab(r) + " before it enters " + ELabel(cur.E) + " (" + RouteLabel(alt0.Steps) + ").", r.Id, r.CoName, "reroute chosen", "decide");
                    Instruct(r, GridCmd.Reroute, new InsData { Route = alt0.Steps, From = r.Edge, Detour = true, FromCurrent = true }, why0);
                }
                return;
            }
            if (r.Ri >= r.Route.Count - 1) return;
            var ahead = r.Route.Skip(r.Ri + 1).ToList(); var bad = ahead.Where(s => { var st = Status(s.E); return st == SegStatus.Blocked || st == SegStatus.Congested; }).ToList();
            if (bad.Count == 0 && !r.Detour) return;
            long from = cur.To; var best = PlanInternal(from, r.Dest, r, true);
            if (best == null) { CrowdWait(r); return; }
            double curC = 0; foreach (var s in ahead) curC += EdgeCost(G.Edges[s.E], r, s.From, s.To, true);
            double gain = curC - best.Cost, need = Math.Max(C.ImproveAbs, C.ImproveRel * (double.IsInfinity(curC) ? best.Cost : curC));
            if (!(gain > need)) { CrowdWait(r); return; }
            bool same = best.Steps.Count == ahead.Count && best.Steps.Select(s => s.E).SequenceEqual(ahead.Select(s => s.E));
            if (same) { CrowdWait(r); return; }
            bool back = bad.Count == 0; var bs = back ? (GridStep?)null : bad[0]; var stb = bs != null ? Status(bs.Value.E) : SegStatus.Free; int src = bs != null ? seg[bs.Value.E].Src : 0;
            GridRobot srcR = null; if (src != 0) Registry.TryGetValue(src, out srcR);
            string why = back ? "the original path is clear again (saves " + Math.Round(gain) + " s)"
                : ELabel(bs.Value.E) + " is " + stb.ToString().ToLower() + (seg[bs.Value.E].Blocked != null ? " (" + seg[bs.Value.E].Blocked + ")" : " (" + seg[bs.Value.E].Crowd + " people reported)") + (srcR != null && srcR != r ? ", reported by " + Lab(srcR) + "'s sensors" : "");
            Emit("DECIDE", (back ? "Path clear again: " : "Congestion ahead: ") + "AI identified a better route for " + Lab(r) + " (" + RouteLabel(best.Steps) + (double.IsInfinity(gain) ? "" : ", saves " + Math.Round(gain) + " s") + ").", r.Id, r.CoName, "reroute chosen", "decide");
            Instruct(r, GridCmd.Reroute, new InsData { Route = best.Steps, From = r.Edge, Detour = !back }, why);
        }

        // ---------------- public API (coord.js return object) ----------------
        public void Tick(double dt, List<GridSnap> snaps)
        {
            if (!On) return;
            t += dt; Sync(snaps); acc += dt;
            if (acc >= 0.25 - 1e-9) { acc = 0; Decide(); SyncKnowledge(); }
        }

        public GridInstruction Instruction(int id) { GridRobot r; return Registry.TryGetValue(id, out r) ? r.Ins : null; }

        public void Ack(int id, int sq, bool accepted)
        {
            GridRobot r; if (!Registry.TryGetValue(id, out r) || r.Ins == null || r.Ins.Seq != sq || r.Ins.Acked) return;
            r.Ins.Acked = true; if (r.Ins.Cmd == GridCmd.Go) return;
            Emit("ACK", Lab(r) + (accepted ? " confirmed the " + (r.Ins.Cmd == GridCmd.Reroute ? "updated route." : "yield instruction.") : " acknowledged but its firmware reports \"override active\"."), r.Id, r.CoName, accepted ? "confirmed" : "acknowledged only", "ack");
        }

        /// <summary>Sensor observation from a robot: aggregate counts / obstacles only.</summary>
        public void Observe(int id, IEnumerable<(string e, int n)> crowd, IEnumerable<string> blocked, IEnumerable<string> clear)
        {
            GridRobot r; if (!On || !Registry.TryGetValue(id, out r) || r.Lost) return;
            if (crowd != null) foreach (var cw in crowd)
                {
                    var s = Seg(cw.e); if (s == null) continue; var before = Status(cw.e);
                    s.Crowd = cw.n; s.CrowdT = t; s.Src = id; Report(id, cw.e, new SegmentReport { RobotId = id, T = t, Count = cw.n });
                    var after = Status(cw.e);
                    if (after != before && (after == SegStatus.Congested || before == SegStatus.Congested))
                        Emit("OBSERVE", Lab(r) + "'s sensors report " + ELabel(cw.e) + (after == SegStatus.Congested ? " is congested (" + cw.n + " people nearby, count only). Shared with all fleets." : " is moving again."), id, r.CoName, "segment " + after.ToString().ToLower(), "observe");
                }
            if (blocked != null) foreach (var e in blocked)
                {
                    var s = Seg(e); if (s == null) continue; Report(id, e, new SegmentReport { RobotId = id, T = t, Blocked = true }); if (s.Blocked != null) continue;
                    s.Blocked = "obstacle"; s.BlockedT = t; s.Src = id;
                    Emit("OBSERVE", Lab(r) + "'s sensors detected an obstacle on " + ELabel(e) + ". Segment marked blocked and shared with all fleets.", id, r.CoName, "segment blocked", "observe");
                }
            if (clear != null) foreach (var e in clear)
                {
                    var s = Seg(e); if (s == null) continue; Report(id, e, new SegmentReport { RobotId = id, T = t, Clear = true }); if (s.Blocked != "obstacle") continue;
                    s.Blocked = null; s.BlockedT = t;
                    Emit("OBSERVE", Lab(r) + " passed " + ELabel(e) + ": no obstacle any more. Segment reopened.", id, r.CoName, "segment reopened", "observe");
                }
            SyncKnowledge();
        }

        // operator / inspector inputs
        public void MarkBlocked(string e, string by = null) { var s = Seg(e); if (s != null) { s.Blocked = by ?? "inspector report"; s.BlockedT = t; s.Src = 0; SyncKnowledge(); } }
        public void ClearBlocked(string e) { var s = Seg(e); if (s != null) { s.Blocked = null; SyncKnowledge(); } }
        public void ClearFor(int id) { foreach (var s in seg.Values) if (s.Src == id && s.Blocked != null) s.Blocked = null; }
        public bool Review(int id) { GridRobot r; if (!Registry.TryGetValue(id, out r)) return false; r.LastReroute = -99; r.Flagged = false; r.Compliant = true; r.Ins = null; RerouteCheck(r); return true; }
        /// <summary>The robot adopted a (possibly re-planned) version of a reroute: judge compliance against what it actually adopted.</summary>
        public void Adopt(int id, int sq, List<GridStep> steps) { GridRobot r; if (Registry.TryGetValue(id, out r) && r.Ins != null && r.Ins.Seq == sq && steps != null && steps.Count > 0) { r.Ins.Route = steps; r.Ins.From = r.Edge; r.Ins.T = t; } }
        /// <summary>The robot changed route by itself for safety / recovery: the previous instruction is superseded, not disobeyed.</summary>
        public void LocalReplan(int id) { GridRobot r; if (!Registry.TryGetValue(id, out r)) return; if (r.Ins != null && r.Ins.Cmd != GridCmd.Go && !r.Flagged) r.Ins = null; r.LastReroute = t; }
        public void HoldUnreachable(int id, string why)
        {
            GridRobot r; if (!Registry.TryGetValue(id, out r)) return; r.NoHoldT = t + 20; if (r.Ins != null && r.Ins.Cmd == GridCmd.Hold) r.Ins = null; r.LastReroute = t;
            Emit("OBSERVE", Lab(r) + " cannot reach its waiting point safely (" + (why ?? "obstacle in the way") + "). Grid drops the hold and lets it re-plan.", id, r.CoName, "hold unreachable", "observe");
        }
        /// <summary>City operator: hold position (pulled to the side) until resumed — sent like any Grid instruction (the robot
        /// acknowledges; a non-compliant robot may ignore it). False if the robot is not registered.</summary>
        public bool OperatorHold(int id)
        {
            GridRobot r; if (!On || !Registry.TryGetValue(id, out r)) return false;
            Instruct(r, GridCmd.Hold, new InsData { HoldLabel = OperatorHoldLabel, Force = true }, "City operator: hold position at the side of the walkway"); return true;
        }
        public const string OperatorHoldLabel = "operator hold position";
        /// <summary>City operator: release an operator hold (go-ahead). False if there is none.</summary>
        public bool OperatorResume(int id)
        {
            GridRobot r; if (!On || !Registry.TryGetValue(id, out r) || r.Ins == null || r.Ins.Cmd != GridCmd.Hold) return false;
            Instruct(r, GridCmd.Go, null, "City operator: resume"); return true;
        }
        public void Restore(int id) { GridRobot r; if (Registry.TryGetValue(id, out r)) { r.Compliant = true; r.Flagged = false; r.Ins = null; } }
        public void Forget(int id) { Registry.Remove(id); }
        public GridRobot Robot(int id) { GridRobot r; return Registry.TryGetValue(id, out r) ? r : null; }
        /// <summary>A company's own shortest-route planner (no shared data).</summary>
        public GridPath PlanCompany(long from, long to) => PlanInternal(from, to, null, false);
        /// <summary>Shared-data planner: avoids blocked segments, prefers free ones.</summary>
        public GridPath Plan(long from, long to, string avoidUnit = null) => PlanInternal(from, to, null, true, avoidUnit);

        // ---------------- operator knowledge (heartbeats, segment reports) ----------------
        public void Heartbeat(Robot r, double now, bool force = false)
        {
            if (!On || !r.Connected) return;
            double lb; if (!force && lastBeat.TryGetValue(r.Id, out lb) && now - lb < BeatEvery) return;
            lastBeat[r.Id] = now; var rec = Rec(r); rec.LastPos = r.Pos; rec.LastDir = r.Dir; rec.LastT = now; rec.LastStatus = r.Status;
        }
        /// <summary>A robot's own sensors report an obstacle on a street segment (shared observation).</summary>
        public void ObserveObstacle(Robot r, string segId, double now) { if (On && r.Connected) Observe(r.Id, null, new[] { segId }, null); }

        void Report(int id, string e, SegmentReport rep) { var c = Cond(e); c.Reports.Add(rep); if (c.Reports.Count > 12) c.Reports.RemoveAt(0); c.LastT = t; }
        void SyncKnowledge() { foreach (var c in Segments.Values) { var s = Seg(c.Seg); c.Blocked = s != null && s.Blocked != null; } }
        RobotRecord Rec(Robot r) { RobotRecord x; if (!Robots.TryGetValue(r.Id, out x)) Robots[r.Id] = x = new RobotRecord { Id = r.Id, Label = r.Label, Company = r.Company }; return x; }
        SegmentCondition Cond(string s) { SegmentCondition c; if (!Segments.TryGetValue(s, out c)) Segments[s] = c = new SegmentCondition { Seg = s }; return c; }

        public void Emit(string tag, string text, int robotId = 0, string co = null, string status = null, string kind = null)
        {
            Log.Add(new GridEvent { T = t, Tag = tag, Text = text, RobotId = robotId, Co = co, Status = status, Kind = kind }); EventCount++;
            if (Log.Count > 300) Log.RemoveAt(0);   // [V6] console capped at 300 lines
            Emitted?.Invoke(Log[Log.Count - 1]);
        }
        public event Action<GridEvent> Emitted;
        /// <summary>Old call kept for the first-slice tests: emits at the Grid clock.</summary>
        public void Emit(double at, string tag, string text, int robotId = 0) => Emit(tag, text, robotId);
    }
}
