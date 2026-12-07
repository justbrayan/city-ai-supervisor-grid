// Protocol Tests scenes on the real West Nanjing Rd map (port of V6 realtests.js RSCENE + protest.js measurements).
// Every scene is built from real places chosen deterministically from the map data (a real narrow lane, a real sidewalk
// corridor with a way round it, the busiest food street), so a Protocol OFF run and an ON run start from identical conditions.
// Scene robots are Protocol Tests robots (Robot.Test): they leave the street when they reach their test destination.
// Adaptations from V6 (robots drive sidewalk walkways in Unity, street segments in V6) are marked [ASSUMPTION].
using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using STP.Core.Grid;
using STP.Core.Map;
using STP.Core.Nav;

namespace STP.Core.Sim
{
    /// <summary>A narrow lane (Grid unit) with a street before each end (V6 realLanePair).</summary>
    public sealed class LanePair { public string Unit, E, Xa, Xb; public long A, B, Ea, Eb; public float La, Lb; }

    /// <summary>A sidewalk segment with a street before and after it and a reasonable detour (V6 ptCorridor).</summary>
    public sealed class Corridor { public string E, Ua, Ub; public long A, B; public MapSegment Seg; }

    public sealed class SceneResult
    {
        public string Id; public bool On;
        public int Delivered, Predicted, Prevented, Reroutes, Observed, ReachedObst, Violations, Contacts, Held, Resumed, CWait, Slots, YieldM, YieldE, StuckMax, Disconnects;
        public double HeadOn, Jam, Wait, CrowdT, MinGap = double.PositiveInfinity;
        public bool Record; public double? DetectT;
        public double KnockT = -1, TechArriveT = -1, UprightT = -1; public bool Recovered, MovingAgain, TechLeft, Requested;   // [2026-12-03] knockdown test (times from the start)
        public int BadSlots;                  // D17 anti-hoarding: SLOT granted to a robot farther than claimWindow × speed + 1 m
        public List<string> Uncertainty = new List<string>();   // words the operator view used for what the Grid cannot know
        public bool Goal;
        public bool TimedOut; public double EndT; public string Ending;   // [UNITY CHANGE] ended early once the demonstration was complete, or at the time cap
        public List<string> Left = new List<string>();   // robots still out at the end (diagnostics)
        public override string ToString() =>
            string.Format("{0,-8} {1,-3} delivered {2,2} headOn {3,4:0} jam {4,4:0} wait {5,5:0} predicted {6,2} prevented {7,2} reroutes {8,2} observed {9,2} reachedObst {10,2} violations {11,2} contacts {12,2} crowdT {13,4:0} held {14,2} resumed {15,2} cwait {16,2} slots {17,2}{18}",
                Id, On ? "ON" : "OFF", Delivered, HeadOn, Jam, Wait, Predicted, Prevented, Reroutes, Observed, ReachedObst, Violations, Contacts, CrowdT, Held, Resumed, CWait, Slots, DetectT != null ? " detect " + DetectT.Value.ToString("0.0") + " s" : "");
    }

    /// <summary>[UNITY CHANGE] Scene lifecycle: Ready (built) → Running (first step) → Completed (own completion rule or time
    /// cap) or Cancelled (the viewer left early). Completed and Cancelled are final: Step does nothing after them.</summary>
    public enum SceneState { Ready, Running, Completed, Cancelled }

    public sealed class ProtocolScene
    {
        public const double Duration = 180;   // [V6] RSCENE_DUR, now the time cap: [UNITY CHANGE] a scene ends as soon as its demonstration is complete
        public static readonly string[] Ids = { "conflict", "headon", "fair", "observe", "comply", "people", "report", "crowd", "lost" };

        public readonly string Id; public readonly bool On; public readonly Simulation Sim;
        readonly List<(Func<double, bool> when, Action f)> sched = new List<(Func<double, bool>, Action)>();
        readonly Dictionary<string, int> cnt = new Dictionary<string, int>();
        readonly HashSet<int> near = new HashSet<int>(); string lastCrowd; double crowdSaid = -1;
        readonly List<(string co, WalkNetwork.Spot a, WalkNetwork.Spot b, string name, double t, bool held)> queue = new List<(string, WalkNetwork.Spot, WalkNetwork.Spot, string, double, bool)>();
        Pedestrian knocker; Incident kInc; double kickT = -1; bool asked, saidArrive, saidRepair, saidUp, saidMove, saidLeave; double uprightAt = -1; Vector2 upPos;   // knockdown
        double queueT, waitT, faultT = -1; int placed; Obstacle van; Robot subject; bool record, crowd; int seqM, seqE, badSlots; double? detectT;
        readonly SceneResult res;

        /// <summary>A fresh simulation of the full map for one scene run (no cars, 40 people: V6 loadLive crowd 40).</summary>
        public static Simulation NewSim(CityMap full, int seed)
        {
            var cfg = new SimConfig { Seed = seed, OrderEvery = 1e9 };   // scene robots only (no first-slice orders)
            return Simulation.Create(full, full, cfg, new FirstSliceSpec { Robots = 0, People = 40, Cars = 0 });   // [ASSUMPTION] scenes run without cars (deterministic, faster)
        }

        /// <summary>[UNITY CHANGE] Demonstration mode (the Protocol Tests menu): short fixed set-ups, the scene ends as soon as its
        /// protocol behaviour has been shown (DemoComplete), and a hard cap of ProtocolDemos.MaxSeconds (30 s). Off: the original
        /// full-length scene (headless D10 / D12 comparisons), ending when every robot has arrived, cap Duration.</summary>
        public readonly bool Demo;
        public double Cap => Demo ? Math.Min(ProtocolDemos.Seconds(Id), ProtocolDemos.MaxSeconds) : Duration;

        public ProtocolScene(string id, bool on, Simulation sim) : this(id, on, sim, false) { }
        public ProtocolScene(string id, bool on, Simulation sim, bool demo)
        {
            Id = id; On = on; Sim = sim; Demo = demo; res = new SceneResult { Id = id, On = on };
            sim.SetProtocol(on);
            sim.Grid.Emitted += Count;
            Build();
            var d = ProtocolDemos.Get(id); Say("Start", d != null ? d.Opening : Describe(id));
        }

        // ---------------- what is happening (demonstration panel) ----------------
        /// <summary>One stage of the demonstration as it happens: the real Grid message (or a robot arriving) that caused it.</summary>
        public sealed class Stage { public double T; public string Head, Text; }
        /// <summary>[UNITY CHANGE] The stages seen so far, oldest first. Each comes from a real Grid event (PREDICT, DECIDE,
        /// INSTRUCT, SLOT, OBSERVE, VIOLATION, REPORT …) or a test robot reaching its destination — never written ahead.</summary>
        public readonly List<Stage> Stages = new List<Stage>();
        public Stage Current => Stages.Count > 0 ? Stages[Stages.Count - 1] : null;
        void Say(string head, string text)
        {
            if (Stages.Count > 0 && Current.Text == text) return;
            Stages.Add(new Stage { T = double.IsNaN(t0) ? 0 : Sim.Time - t0, Head = head, Text = text });
        }
        static string Headline(GridEvent e)
        {
            switch (e.Tag)
            {
                case "PREDICT": return "Conflict detected";
                case "DECIDE": return e.Status != null && e.Status.Contains("reroute") ? "Robot rerouted" : e.Status != null && e.Status.Contains("yield") ? "One robot told to wait" : "Grid decision";
                case "INSTRUCT": return "Instruction sent";
                case "ACK": return e.Status == "acknowledged" ? "Company acknowledges" : "Robot confirms";
                case "NOTIFY": return "Company notified";
                case "ESCALATE": return "Recovery needed";
                case "DISPATCH": return e.Status == "recovery dispatched" ? "Technician dispatched" : "Dispatch";
                case "FOLLOW": return "Instruction followed";
                case "SLOT": return "Lane clear: robot proceeds";
                case "PREVENTED": return "Conflict prevented";
                case "OBSERVE": return "Robot report";
                case "VIOLATION": return "Violation detected";
                case "REPORT": return "Human report";
                case "EVENT": return "Scene";
                case "DISCONNECT": return "Connection lost";
                default: return null;
            }
        }
        readonly Dictionary<int, string> live = new Dictionary<int, string>();
        readonly Dictionary<int, double> gaveWay = new Dictionary<int, double>(); readonly Dictionary<int, string> lastStatus = new Dictionary<int, string>();
        void Arrivals()
        {
            foreach (var r in Sim.Robots)
            {   // a robot giving way to people (its real state from RobotController), at most once per robot every 6 s
                if (!r.Test || r.Gone || r.Status == null) continue;
                string was; lastStatus.TryGetValue(r.Id, out was); lastStatus[r.Id] = r.Status;
                bool give = r.Status.StartsWith("YIELDING TO PEDESTRIAN") || r.Status.StartsWith("STEPPING ASIDE FOR A PEDESTRIAN");
                double last; if (give && was != r.Status && (!gaveWay.TryGetValue(r.Id, out last) || Sim.Time - last > 6))
                { gaveWay[r.Id] = Sim.Time; Say("Robot gives way", r.Label + (r.Status.StartsWith("STEPPING") ? " steps aside so a person can pass." : " slows and waits for a person in its path.")); }
            }   // a test robot that reached its destination leaves Sim.Robots in the same tick (DeliveryManager → Simulation)
            foreach (var id in live.Keys.Where(id => !Sim.Robots.Any(r => r.Id == id)).ToList()) { Say("Robot arrived", live[id] + " reached its destination and left the street."); live.Remove(id); }
            foreach (var r in Sim.Robots) if (r.Test && !r.Gone && !live.ContainsKey(r.Id)) live[r.Id] = r.Label;
        }

        public SceneResult Run(Action<ProtocolScene> each = null)
        {
            while (!Done) { Step(); each?.Invoke(this); }
            return Result;
        }

        /// <summary>Seconds since the scene started; true once Duration has run (then Result is final).</summary>
        public double Elapsed => Sim.Time - t0; public bool Done => Result != null; public SceneResult Result { get; private set; }
        double t0 = double.NaN;

        /// <summary>One simulation step of the scene (the Unity Protocol Tests tab calls this once per Sim step, live).</summary>
        public SceneState State { get; private set; } = SceneState.Ready;

        /// <summary>Stop the scene now (the viewer left before it finished): every scripted action, queued order and Grid
        /// listener of this scene is removed, so nothing of it runs any more. Safe to call more than once, and after completion.</summary>
        public void Cancel()
        {
            if (State == SceneState.Completed || State == SceneState.Cancelled) return;
            sched.Clear(); queue.Clear(); Sim.Grid.Emitted -= Count;
            State = SceneState.Cancelled; Say("Stopped", "The demonstration was stopped before it finished.");
        }

        public void Step()
        {
            if (Done || State == SceneState.Cancelled) return;
            if (double.IsNaN(t0)) { t0 = Sim.Time; State = SceneState.Running; }
            double el = Sim.Time - t0;
            for (int i = 0; i < sched.Count; i++) if (sched[i].when(el)) { var f = sched[i].f; sched.RemoveAt(i--); f(); }
            Orders();
            Sim.Tick(); Measure(Sim.Cfg.Step); Arrivals(); Track(); if (Id == "knockdown") KnockWatch();
            if (Sim.Ticks % 20 == 0) Sample();
            string why = Demo ? DemoComplete() : Complete();
            if (why != null) { if (doneAt < 0) doneAt = Sim.Time; }
            else doneAt = -1;
            if (why != null && Sim.Time - doneAt >= Linger) { Result = Finish(); Result.Ending = why; Result.EndT = Elapsed; }
            else if (Sim.Time - t0 >= Cap - 1e-9)
            {   // time cap: never reported as a success; say what did not happen
                Result = Finish(); Result.TimedOut = true; Result.EndT = Elapsed;
                if (Demo) { Result.Goal = false; Result.Ending = "not demonstrated within " + Cap.ToString("0") + " s: " + Missing(); }
                else Result.Ending = "time cap (" + Duration.ToString("0") + " s) reached before the demonstration was complete";
            }
            if (Result != null) State = SceneState.Completed;
            if (Result != null) Say(Result.Goal ? "Demonstration complete" : "Demonstration ended", Result.Ending + ". " + Brief(Result));
            if (Result != null) Sim.Event("TEST", "Protocol Test '" + Id + "' (protocol " + (On ? "ON" : "OFF") + ") ended at " + Result.EndT.ToString("0") + " s: " + Result.Ending + ". Goal " + (Result.Goal ? "met" : "not met") + ". " + Brief(Result));
        }
        double doneAt = -1;
        const double Linger = 2;   // the completed state stays on screen this long before the scene stops (and must still hold)

        /// <summary>Sequence of required events per scene (Describe() states the start condition; Goal() the success condition).
        /// Returns why the demonstration is complete, or null while it is still running: every scripted event has happened, no
        /// order is still queued, and the scene's key event has been seen.</summary>
        string Complete()
        {
            if (Elapsed < 3 || sched.Count > 0 || queue.Count > 0) return null;
            bool robotsDone = !Sim.Robots.Any(r => r.Test && !r.Gone);   // every test robot reached its destination and left
            switch (Id)
            {
                case "comply": case "lost" when !On:   // OFF: there is no Grid to notice anything; complete once the other robots finished
                    if (!On) return !Sim.Robots.Any(r => r.Test && !r.Gone && !r.Rogue && r != subject) ? "protocol OFF: nothing was detected; the other robots finished" : null;
                    // the Grid has flagged the robot that ignored it; the others have finished
                    return cnt.ContainsKey("VIOLATION") && !Sim.Robots.Any(r => r.Test && !r.Gone && !r.Rogue) ? "violation detected; the other robots finished" : null;
                case "lost":     // the Grid noticed the lost link and shows the robot as last-known
                    return detectT != null && res.Uncertainty.Any(u => u.Contains("last known")) && !Sim.Robots.Any(r => r.Test && !r.Gone && r != subject)
                        ? "lost link detected; the robot was shown as last-known and the others finished" : null;
                case "report":
                    return (On ? record : true) && robotsDone ? "report handled; every robot finished" : null;
                case "crowd":   // every robot finished, showed it waits / gives way in the crowd (≥ 5 s) instead of pushing through, or was held at dispatch and sent once safe
                    return crowd && Sim.Robots.All(r => !r.Test || r.Gone || Restraint(r) >= 5 || heldIds.Contains(r.Id)) ? (robotsDone ? "every robot passed the crowd" : "every robot waited or gave way in the crowd; held orders were dispatched") : null;
                default:
                    return robotsDone ? "every test robot reached its destination" : null;
            }
        }

        // ---------------- demonstration mode: complete as soon as the protocol behaviour has been shown ----------------
        readonly List<Robot> watch = new List<Robot>();            // robots that must be rerouted (observe / comply / report) or pass (people)
        readonly HashSet<int> rerouted = new HashSet<int>(), followed = new HashSet<int>(), onMain = new HashSet<int>(), passedMain = new HashSet<int>();
        int backedId; Robot priority; bool reported;
        bool Away(Robot r) => r == null || r.Gone || !Sim.Robots.Contains(r);
        readonly Dictionary<int, double> rerouteT = new Dictionary<int, double>();
        /// <summary>Rerouted by the Grid and on its new route (confirmed following, or 3 s on it) without having reached the van.</summary>
        bool RoutedRound(Robot r) { double t; return Away(r) || rerouteT.TryGetValue(r.Id, out t) && !near.Contains(r.Id) && (followed.Contains(r.Id) || Sim.Time - t > 3); }
        Robot reporter;

        string DemoComplete()
        {
            if (Elapsed < 2 || sched.Count > 0) return null;
            switch (Id)
            {
                case "conflict":   // the Grid predicted the conflict, made one robot wait, and both passed the lane in turn
                    return cnt.ContainsKey("PREVENTED") ? "conflict prevented: one robot waited, both passed the lane in turn" : null;
                case "headon":     // the Grid backed one robot out and the other has passed through the lane
                    return backedId != 0 && priority != null && (Away(priority) || passedMain.Contains(priority.Id)) ? "head-on untangled: one robot backed out, the other passed the lane" : null;
                case "observe":    // a robot reported the van and every robot behind it was rerouted (and is following the new route)
                    return reported && watch.All(RoutedRound) ? "van reported by a robot; every following robot rerouted round it" : null;
                case "comply":     // the robot that ignores the Grid was flagged; the others were rerouted
                    return cnt.ContainsKey("VIOLATION") && watch.All(RoutedRound) ? "violation detected; the other robots were rerouted" : null;
                case "report":     // the human report was recorded and every robot was rerouted before reaching the van
                    return record && watch.All(RoutedRound) ? "report recorded; every robot rerouted before the van" : null;
                case "people":     // every robot drove through the walking people, or gave way to them and kept going (≥ 15 m among them)
                    return res.Contacts == 0 && watch.All(PeopleShown) ? "every robot gave way to or passed the walking people without contact" : null;
                case "knockdown":   // knocked over → reported → assistance requested → technician repaired it → upright and moving → technician leaving
                    return kInc != null && !kInc.Open && kInc.Outcome == "A" && subject != null && !subject.Tipped && saidMove && kInc.Departing != null && kInc.Departing.Leaving
                        ? "robot knocked over, reported to the Grid, repaired by the requested technician and moving again; the technician is leaving" : null;
                default: return Complete();
            }
        }

        /// <summary>What has not happened yet (shown when a demonstration reaches its time cap).</summary>
        string Missing()
        {
            var m = new List<string>();
            switch (Id)
            {
                case "conflict": if (!cnt.ContainsKey("PREDICT")) m.Add("the Grid did not predict the conflict"); else if (!cnt.ContainsKey("PREVENTED")) m.Add("the two robots had not both passed the lane yet"); break;
                case "headon": if (backedId == 0) m.Add("no robot was backed out of the lane"); else m.Add("the robot with priority had not passed the lane yet"); break;
                case "observe": case "comply": case "report":
                    if (Id == "observe" && !reported) m.Add("no robot reported the van");
                    if (Id == "comply" && !cnt.ContainsKey("VIOLATION")) m.Add("the Grid did not flag the robot that ignored it");
                    if (Id == "report" && !record) m.Add("the report was not recorded");
                    foreach (var r in watch.Where(r => !RoutedRound(r))) m.Add(r.Label + " was not rerouted round the van");
                    break;
                case "knockdown":
                    if (kickT < 0) m.Add("the pedestrian never reached the robot");
                    else if (kInc == null) m.Add("the robot was not knocked over");
                    else if (!asked) m.Add("the Grid had not confirmed the incident (no assistance requested)");
                    else if (kInc.Crew == null && kInc.Open) m.Add("no technician was dispatched yet");
                    else if (kInc.Open) m.Add("the technician had not finished the repair (" + (kInc.CrewStatus ?? "-") + ")");
                    else if (!saidMove) m.Add("the robot had not moved again yet");
                    else m.Add("the technician had not left yet");
                    break;
                case "people": if (res.Contacts > 0) m.Add("a robot touched a person"); foreach (var r in watch.Where(r => !PeopleShown(r))) m.Add(r.Label + " had not given way to or passed the people"); break;
            }
            return m.Count > 0 ? string.Join("; ", m) : "the completion condition was not met";
        }

        readonly Dictionary<int, float> mainDist = new Dictionary<int, float>(); readonly Dictionary<int, Vector2> lastPos = new Dictionary<int, Vector2>();
        bool PeopleShown(Robot r) { float d; return Away(r) || passedMain.Contains(r.Id) || gaveWay.ContainsKey(r.Id) && mainDist.TryGetValue(r.Id, out d) && d >= 15; }

        void Track()
        {   // which robots drove on the scene's street and left it again (passed through), and how far they drove on it
            foreach (var r in Sim.Robots)
            {
                if (!r.Test || r.Gone) continue;
                bool on = r.HasRoute && r.Edge.Kind == EdgeKind.Along && r.Edge.Seg == MainSeg;
                Vector2 lp; if (on && lastPos.TryGetValue(r.Id, out lp)) { float d; mainDist.TryGetValue(r.Id, out d); mainDist[r.Id] = d + Vector2.Distance(lp, r.Pos); }
                lastPos[r.Id] = r.Pos;
                if (on) onMain.Add(r.Id); else if (onMain.Contains(r.Id)) passedMain.Add(r.Id);
            }
        }

        void Sample()
        {   // what the operator view says about what the Grid cannot know, while it is happening
            foreach (var v in GridKnowledge.Robots(Sim.Grid, Sim.Time)) if (v.Link == Link.Disconnected && !res.Uncertainty.Contains(v.Status)) res.Uncertainty.Insert(0, v.Status);
        }

        /// <summary>Where the scene happens (the middle of its lane / corridor street): the Free Roam viewer is placed near it.</summary>
        public Vector2 Focus { get; private set; }
        /// <summary>The street the scene's protocol plays out on (the lane / corridor segment).</summary>
        public string MainSeg { get; private set; }

        /// <summary>[UNITY CHANGE] A fixed, elevated spectator position for the scene (an invisible camera, not the walker):
        /// above the road just beyond one end of the scene's street, looking along it and slightly down, so the whole street,
        /// both entrances, the robots and the people on it are in view. Eye = ground point under the camera; Height in metres.</summary>
        public sealed class Observation { public Vector2 Eye, Look; public float Height, Yaw, Pitch; }

        /// <summary>[2026-12-06 audit] Where a scene's key moment happens (knockdown: the knock), and which end of MainSeg it is
        /// near; the observation camera then stands closer and lower, looking at it. Null: watch the whole street.</summary>
        Vector2? Hot; int HotEnd;
        public Observation Observe(PlayerWalker w)
        {
            var pts = Sim.Map.Segments[MainSeg].Points; float L = Polyline.Length(pts);
            float H = Hot != null ? 9 : Math.Max(9, Math.Min(18, 0.25f * L + 6));
            Observation best = null; int bestScore = -1;
            foreach (int end in Hot != null ? new[] { HotEnd } : new[] { 0, 1 })
                foreach (float back in Hot != null ? new[] { 6f, 3f, 0f } : new[] { 16f, 10f, 6f, 0f })   // [UNITY CHANGE] further back first: robots that start or turn off near the camera end stay in view
                {
                    Vector2 d; var node = Polyline.At(pts, end == 0 ? 0 : L, out d); var outward = end == 0 ? -d : d;
                    var eye = node + outward * back; if (w.InBuilding(eye)) continue;
                    Vector2 dd; var look = Hot ?? Polyline.At(pts, end == 0 ? 0.45f * L : 0.55f * L, out dd); var far = Polyline.At(pts, end == 0 ? L : 0, out dd);
                    int score = (w.Sight(eye, look) ? 4 : 0) + (w.Sight(eye, far) ? 2 : 0) + (back > 0 ? 1 : 0);
                    if (score > bestScore)
                    {
                        float dist = Math.Max(1, Vector2.Distance(eye, look));
                        best = new Observation { Eye = eye, Look = look, Height = H, Yaw = (float)Math.Atan2(look.Y - eye.Y, look.X - eye.X), Pitch = -(float)Math.Atan2(H, dist) };
                        bestScore = score;
                    }
                }
            return best;
        }
        Vector2 SegMid(string id) { var p = Sim.Map.Segments[id].Points; Vector2 d; return Polyline.At(p, Polyline.Length(p) / 2, out d); }

        /// <summary>What each scene tests (shown in the Protocol Tests tab).</summary>
        public static string Describe(string id)
        {
            switch (id)
            {
                case "conflict": return "Two robots reach a one-robot lane together: the Grid makes one wait (goal: < 5 s head-on).";
                case "headon": return "Robots enter a narrow lane from both ends at once: the Grid untangles the head-on (goal: < 5 s).";
                case "fair": return "Eight robots of both companies take turns through one lane: goal < 40 s jammed and at least 6 delivered.";
                case "observe": return "A van blocks a street: the first robots report it, the rest are routed around (goal: at most 1 reaches it).";
                case "comply": return "A van blocks a street and one robot ignores the Grid's instruction: the Grid must detect the violation.";
                case "people": return "12 people walking and 3 robots on one wide sidewalk: robots pass or give way, with no contact with anyone.";
                case "report": return "A resident's call reports a van before any robot sees it: the Grid records it and reroutes, nobody reaches it.";
                case "crowd": return "About 24 people on a food street: robots wait or detour instead of pushing through (< 8 s moving in the crowd).";
                case "lost": return "A robot loses its connection on a street: the Grid must notice and show it as last-known, not live.";
                case "knockdown": return "A pedestrian knocks a robot over: the robot reports it, the Grid confirms and reroutes, the operator requests assistance, a technician repairs it.";
                default: return id;
            }
        }

        /// <summary>The scene's sequence of required events (what must happen, in order, for the demonstration to be complete).</summary>
        public static string Sequence(string id)
        {
            switch (id)
            {
                case "conflict": return "both robots reach the lane → the Grid predicts the conflict and grants one slot → both pass in turn and arrive";
                case "headon": return "robots enter from both ends → the head-on is untangled → all four arrive";
                case "fair": return "eight robots arrive one by one → they take turns through the lane → all arrive";
                case "observe": return "the van appears → the first robot reports it → the others are rerouted → all arrive";
                case "comply": return "the van appears → one robot ignores the Grid's instruction → the Grid flags the violation → the others arrive";
                case "people": return "12 people walk up and down the sidewalk → three robots pass or give way → all arrive with no contact";
                case "report": return "a van blocks the street → a resident's report reaches the Grid → robots are rerouted → all arrive";
                case "crowd": return "about 24 people gather → robots wait, detour or are held at dispatch → every robot finishes";
                case "lost": return "a robot loses its link on the street → the Grid detects it and shows it as last-known → the others arrive";
                case "knockdown": return "a pedestrian kicks the robot over → the robot reports the tilt → the Grid confirms and marks the area → assistance requested → technician repairs → the robot moves again";
                default: return "";
            }
        }

        /// <summary>One line with the measurements that matter for this scene's goal.</summary>
        public static string Brief(SceneResult r)
        {
            switch (r.Id)
            {
                case "conflict": case "headon": return "Head-on " + r.HeadOn + " s (goal < 5), predicted " + r.Predicted + ", delivered " + r.Delivered + ".";
                case "fair": return "Jammed " + r.Jam + " s (goal < 40), delivered " + r.Delivered + " (goal ≥ 6), reroutes " + r.Reroutes + ".";
                case "observe": return "Robots that reached the van: " + r.ReachedObst + " (goal ≤ 1), reports " + r.Observed + ", reroutes " + r.Reroutes + ".";
                case "comply": return "Violations flagged: " + r.Violations + " (goal ≥ 1), delivered " + r.Delivered + ".";
                case "people": return "Contacts with people: " + r.Contacts + " (goal 0), closest gap " + (double.IsInfinity(r.MinGap) ? "-" : r.MinGap.ToString("0.00") + " m") + ".";
                case "report": return "Shared record: " + (r.Record ? "yes" : "no") + ", reroutes " + r.Reroutes + ", reached the van " + r.ReachedObst + " (goal 0).";
                case "crowd": return "Moving through the crowd " + r.CrowdT + " s (goal < 8), held " + r.Held + ", reroutes " + r.Reroutes + ", crowd waits " + r.CWait + ".";
                case "lost": return r.DetectT != null ? "Lost link detected after " + r.DetectT.Value.ToString("0.0") + " s; shown as last-known." : "Lost link not detected (no Grid).";
                case "knockdown": return r.KnockT < 0 ? "The robot was not knocked over." : "Knocked over at " + r.KnockT.ToString("0.0") + " s; assistance " + (r.Requested ? "requested" : "not requested") + "; technician " + (r.TechArriveT >= 0 ? "arrived at " + r.TechArriveT.ToString("0.0") + " s" : "not arrived") + "; robot " + (r.UprightT >= 0 ? "upright at " + r.UprightT.ToString("0.0") + " s" : "still down") + (r.MovingAgain ? ", moving again" : "") + (r.TechLeft ? "; technician leaving" : "") + ".";
                default: return "";
            }
        }

        // ---------------- schedule ----------------
        void At(double t, Action f) => sched.Add((el => el >= t, f));
        void When(Func<bool> c, Action f) => sched.Add((el => c(), f));

        void Build()
        {
            switch (Id)
            {
                case "conflict":
                    {   // a real lane with no reasonable way round: the Grid must make one robot wait and grant time slots
                        var lp = Lane(true) ?? Lane(false); Focus = SegMid(MainSeg = lp.E);
                        if (Demo) { At(0, () => SendPair(lp, 8)); break; }   // demonstration: one pair, 8 m from each end
                        At(0, () => SendPair(lp, 8)); At(4, () => SendPair(lp, -1)); break;   // both 8 m from the lane: they meet inside unless the Grid intervenes
                    }
                case "headon":
                    {   // two robots per side step into the lane at the same moment: a head-on meeting is unavoidable
                        if (Demo)
                        {   // demonstration: the shortest real one-robot lane, one robot entering from each end at the same moment
                            var sl = Lane(false, true); Focus = SegMid(MainSeg = sl.E);
                            At(0, () => { Send("M", sl.A, sl.Eb, LaneSegs(sl), "lane test A", sl.E, sl.E); Send("E", sl.B, sl.Ea, LaneSegs(sl), "lane test B", sl.E, sl.E); });
                            break;
                        }
                        var lp = Lane(false); Focus = SegMid(MainSeg = lp.E);
                        At(0, () => { Send("M", lp.A, lp.Eb, LaneSegs(lp), "lane test A", lp.E, lp.E); Send("E", lp.B, lp.Ea, LaneSegs(lp), "lane test B", lp.E, lp.E); });
                        At(2, () => { Send("E", lp.A, lp.Eb, LaneSegs(lp), "lane test A", lp.E, lp.E); Send("M", lp.B, lp.Ea, LaneSegs(lp), "lane test B", lp.E, lp.E); });
                        break;
                    }
                case "fair":
                    {
                        var lp = Lane(false); Focus = SegMid(MainSeg = lp.E);
                        for (int k = 0; k < 8; k++) { int kk = k; At(k * 7, () => { bool west = kk % 2 == 0; string co = (kk >> 1) % 2 == 1 ? "E" : "M"; Send(co, west ? lp.Ea : lp.Eb, west ? lp.Eb : lp.Ea, LaneSegs(lp), "lane test"); }); }
                        break;
                    }
                case "observe":
                    {
                        var c = Corridor(null); Focus = SegMid(MainSeg = c.E);
                        if (Demo)
                        {   // demonstration: the first robot meets the van and reports it; the three behind it must be rerouted
                            At(0, () => Van(c)); At(0, () => Go(c, true, "M")); At(2, () => W(Go(c, true, "E"))); At(4, () => W(Go(c, true, "M"))); At(6, () => W(Go(c, true, "E")));
                            break;
                        }
                        At(0, () => Van(c)); At(0, () => Go(c, true, "M")); At(2, () => Go(c, true, "E")); At(4, () => Go(c, true, "M")); At(6, () => Go(c, true, "E")); At(8, () => Go(c, true, "M")); At(9, () => Go(c, false, "E"));
                        break;
                    }
                case "comply":
                    {
                        var c = Corridor(null); Focus = SegMid(MainSeg = c.E);
                        if (Demo)
                        {   // demonstration: the van is reported by the first robot; the rogue robot ignores its reroute, the last one follows it
                            At(0, () => Van(c)); At(0, () => Go(c, true, "M")); At(2, () => { var r = Go(c, true, "E"); if (r != null) r.Rogue = true; }); At(4, () => W(Go(c, true, "M")));
                            break;
                        }
                        At(0, () => Van(c)); At(0, () => Go(c, true, "M")); At(2, () => { var r = Go(c, true, "E"); if (r != null) r.Rogue = true; }); At(4, () => Go(c, false, "M"));
                        break;
                    }
                case "lost":
                    {
                        var c = Corridor(null); Focus = SegMid(MainSeg = c.E);
                        At(0, () => subject = Go(c, true, "E")); At(4, () => Go(c, true, "M")); At(8, () => Go(c, true, "E"));
                        When(() => OnSeg(subject, c.E), () => { subject.Connected = false; faultT = Sim.Time; Sim.Event("TEST", subject.Label + " lost connection"); });
                        break;
                    }
                case "people":
                    {   // a sidewalk wide enough for a robot and a person side by side
                        var c = Corridor(s => !s.Shared && Math.Min(s.SideW(1), s.SideW(-1)) >= 3); Focus = SegMid(MainSeg = c.E);
                        // [UNITY CHANGE] 12 people WALK up and down the sidewalk on fixed routes (fixed start, speed, side, direction)
                        int nw = Demo ? DemoWalkers : Walkers; double gap = Demo ? .7 / nw : .065;   // demonstration: fewer, spread out (fits 30 s)
                        At(0, () => { for (int i = 0; i < nw; i++) Walker(c, (float)(c.Seg.Length * (.12 + i * gap)), i % 2 == 0, i % 2 == 1 ? 1 : -1, i); });
                        if (Demo)
                        {   // demonstration: the robots start 4 m before the sidewalk with the people and must drive through them
                            At(0.5, () => W(Near(Go(c, true, "M"), c.E))); At(2, () => W(Near(Go(c, false, "E"), c.E))); At(3.5, () => W(Near(Go(c, true, "E"), c.E)));
                            break;
                        }
                        At(1, () => Go(c, true, "M")); At(3, () => Go(c, false, "E")); At(6, () => Go(c, true, "E"));
                        break;
                    }
                case "report":
                    {   // a human report (the operator, from a resident's call) arrives before any robot has seen the van
                        var c = Corridor(null); Focus = SegMid(MainSeg = c.E);
                        At(0, () => Van(c)); if (!Demo) { At(0, () => Go(c, true, "M")); At(2, () => Go(c, true, "E")); }
                        At(1, () =>   // [UNITY CHANGE] 1 s (was 4 s): the first robot sees the van at ≈ 2.9 s, so the report now really comes first
                        {
                            string where = SegName(c.Seg);
                            if (On) { Sim.Grid.MarkBlocked(c.E, "operator report"); Sim.Grid.Emit("REPORT", "Operator report: a delivery van blocks the sidewalk of " + where + ". Segment marked blocked (shared record, timestamped).", 0, null, "segment blocked, robots rerouted", "report"); record = true; }
                            else { Sim.Grid.Emit("REPORT", "Report: a van blocks the sidewalk of " + where + ". No shared system: ticket sent to a company hotline only.", 0, null, "hotline only", "report"); record = false; }
                        });
                        if (Demo) { At(0, () => W(Go(c, true, "M"))); At(2, () => W(Go(c, true, "E"))); At(4, () => W(Go(c, true, "M"))); break; }
                        At(6, () => Go(c, true, "M")); At(8, () => Go(c, true, "E"));
                        break;
                    }
                case "crowd":
                    {   // the busiest food street if it qualifies, else the nearest corridor; the crowd stands on the corridor
                        string food = Food(); var c = Corridor(s => s.Id == food); Focus = SegMid(MainSeg = c.E);
                        At(0, () =>
                        {
                            for (int i = 0; i < 24; i++) Person(c, (float)(c.Seg.Length * (.25 + Sim.Rng.NextDouble() * .5)), 55, Sim.Rng.NextDouble() < .5 ? 1 : -1);
                            crowd = true; Sim.Grid.Emit("EVENT", "Test: busy period on " + SegName(c.Seg) + " (about 24 people standing and walking slowly).", 0, null, "active", "event");
                        });
                        At(1, () => Go(c, true, "M")); At(3, () => Go(c, false, "E")); At(6, () => Go(c, true, "E"));
                        At(14, () => Order(SpotNear(c.Ua, c.A), SpotNear(c.Ub, c.B), "M", "a building past the crowd"));
                        At(20, () => Order(SpotNear(c.Ub, c.B), SpotNear(c.Ua, c.A), "E", "a building past the crowd"));
                        break;
                    }
                case "knockdown":
                    {   // [UNITY CHANGE 2026-12-03] a person knocks a robot over; the real incident / Grid / operator / technician chain recovers it
                        var c = Corridor(s => !s.Shared && Math.Min(s.SideW(1), s.SideW(-1)) >= 3); Focus = SegMid(MainSeg = c.E);
                        {   // [2026-12-06 audit] the camera watches the knock itself: ≈ 7 m into the street from the robot's end (A)
                            var kp = Sim.Map.Segments[c.E].Points; float kl = Polyline.Length(kp); Vector2 kd;
                            bool fromStart = Vector2.Distance(kp[0], Sim.Map.Nodes[c.A].P) <= Vector2.Distance(kp[kp.Count - 1], Sim.Map.Nodes[c.A].P);
                            Hot = Polyline.At(kp, fromStart ? Math.Min(7f, kl / 2) : Math.Max(kl - 7f, kl / 2), out kd); HotEnd = fromStart ? 0 : 1;
                        }
                        var im = Sim.Incidents;   // the same chain as Free Roam, with shorter company / repair times so every stage fits in 30 s
                        im.AckS = 1.5; im.DiagS = 2; im.SetupS = 1; im.WorkS = 5; im.DamageChance = 0; im.FoodOKChance = 1; im.SpawnMin = 10; im.SpawnMax = 30;
                        At(0, () =>
                        {
                            subject = W(Near(Go(c, true, "M"), c.E, 2));   // the robot, 2 m before the street, heading along it
                            var pr = Plan(c.A, c.B, new HashSet<string> { c.Ua, c.E, c.Ub }, c.E);
                            var re = Sim.RobotNet.Edges[pr.First(l => Sim.RobotNet.Edges[l.Edge].Kind == EdgeKind.Along && Sim.RobotNet.Edges[l.Edge].Seg == c.E).Edge];
                            var q = Polyline.At(re.Pts, Math.Min(re.Length - 1, 13f), out _);   // the person: 13 m along the same sidewalk, walking towards the robot
                            var spot = Sim.PedNet.Nearest(q, e => e.Kind == EdgeKind.Along && e.Seg == c.E);
                            if (spot.Edge >= 0)
                            {
                                float len = Sim.PedNet.Edges[spot.Edge].Length;
                                var a = new WalkNetwork.Spot { Edge = spot.Edge, At = 1 }; var b = new WalkNetwork.Spot { Edge = spot.Edge, At = len - 1 };
                                // which way along this sidewalk edge heads towards the robot's start
                                bool toB = Vector2.Distance(Sim.PedNet.PointAt(b), subject.Pos) < Vector2.Distance(Sim.PedNet.PointAt(a), subject.Pos);
                                knocker = Sim.People.SpawnPatrol(spot, a, b, toB, 0.4f, 1.35f); if (knocker != null) knocker.Confront = subject;
                            }
                        });
                        At(1.5, () => Go(c, true, "E")); At(3, () => Go(c, true, "E"));   // two robots behind it: they see it (corroborate) and are kept away
                        When(() => knocker != null && subject != null && !subject.Tipped && OnSeg(subject, c.E) && Vector2.Distance(knocker.Pos, subject.Pos) < 1.15f, () =>
                        {   // the person stops and kicks the robot (shown by the renderer); the robot only senses the force and the tilt
                            kickT = Sim.Time; knocker.KickT = Sim.Time; knocker.Confront = null; knocker.StayUntil = Sim.Time + 1.4; var d = subject.Pos - knocker.Pos; if (d.LengthSquared() > 1e-4f) knocker.Dir = Vector2.Normalize(d);
                            Say("Contact", "A pedestrian walks into the robot's path and kicks it.");
                            At(Elapsed + 0.35, () => { kInc = Sim.Incidents.KnockOver(subject, true); if (kInc != null) Say("Robot knocked over", subject.Label + " tips onto its side: its IMU reports a sudden impact and a " + subject.TipAngle.ToString("0") + "° tilt. It cannot move."); });
                        });
                        When(() => kInc != null && (kInc.Stage >= IncStage.Confirmed || kInc.Notified >= 0), () =>
                        {   // the simulated operator (scripted for this test) asks for help through the same Protocol Grid action as the player
                            var res2 = Sim.Operator.RequestAssistance(subject.Id); asked = true;
                            Say("Operator requests assistance", "Scripted operator: Protocol Grid → " + subject.Label + " → Request assistance. " + res2.Why);
                        });
                        break;
                    }
                default: throw new ArgumentException("unknown scene " + Id);
            }
        }

        // ---------------- places (deterministic from the map data) ----------------
        GridGraph G => Sim.Grid.G;
        IEnumerable<string> Arms(long n, string not, float min, float max) =>
            G.Adj[n].Where(x => x != not && G.Edges[x].Unit == null && G.Edges[x].Len > min && G.Edges[x].Len < max).OrderBy(x => x, StringComparer.Ordinal);

        /// <summary>V6 realLanePair(noDetour). noDetour: the way round the lane is missing or ≥ 4× the lane trip.</summary>
        public LanePair Lane(bool noDetour, bool shortest = false)
        {
            foreach (var uid in shortest ? G.Units.Keys.OrderBy(k => G.Units[k].Len).ThenBy(k => k, StringComparer.Ordinal).ToList() : G.Units.Keys.ToList())
            {
                var u = G.Units[uid]; var e = G.Edges[u.Seg]; long A = e.A, B = e.B;
                foreach (var xa in Arms(A, e.Id, noDetour ? 10 : 15, noDetour ? 150 : 60))
                    foreach (var xb in Arms(B, e.Id, noDetour ? 10 : 15, noDetour ? 150 : 60))
                    {
                        if (xa == xb) continue;
                        var lp = new LanePair { Unit = uid, E = e.Id, A = A, B = B, Xa = xa, Xb = xb, Ea = G.Other(G.Edges[xa], A), Eb = G.Other(G.Edges[xb], B), La = G.Edges[xa].Len, Lb = G.Edges[xb].Len };
                        if (noDetour)
                        {
                            var alt = G.Path(lp.Ea, lp.Eb, (q, a, b) => q.Id == e.Id ? double.PositiveInfinity : q.Len);
                            if (alt != null && alt.Cost < 4 * (lp.La + e.Len + lp.Lb)) continue;
                        }
                        if (Plan(lp.Ea, lp.Eb, LaneSegs(lp), lp.E) == null || Plan(lp.Eb, lp.Ea, LaneSegs(lp), lp.E) == null) continue;   // walkable both ways through the lane
                        return lp;
                    }
            }
            return null;
        }
        static HashSet<string> LaneSegs(LanePair lp) => new HashSet<string> { lp.Xa, lp.E, lp.Xb };

        /// <summary>V6 ptCorridor(prefer): a regular sidewalk segment (30–90 m) with a short street before and after it and a detour.</summary>
        public Corridor Corridor(Func<MapSegment, bool> prefer)
        {
            var cand = G.Edges.Values.Where(x => { var s = Sim.Map.Segments[x.Id]; return !s.Narrow && !s.Shared && x.Len > 30 && x.Len < 90; })
                .OrderByDescending(x => prefer != null && prefer(Sim.Map.Segments[x.Id]) ? 1 : 0).ThenByDescending(x => x.Len).ThenBy(x => x.Id, StringComparer.Ordinal);
            foreach (var e in cand)
            {
                string ua = Arms(e.A, e.Id, 10, 70).FirstOrDefault(), ub = Arms(e.B, e.Id, 10, 70).FirstOrDefault(); if (ua == null || ub == null || ua == ub) continue;
                long A = G.Other(G.Edges[ua], e.A), B = G.Other(G.Edges[ub], e.B);
                var alt = G.Path(A, B, (q, a, b) => q.Id == e.Id ? double.PositiveInfinity : q.Len);
                if (alt == null || alt.Cost > 3.5 * (G.Edges[ua].Len + e.Len + G.Edges[ub].Len)) continue;   // a reasonable detour must exist
                var segs = new HashSet<string> { ua, e.Id, ub };
                if (Plan(A, B, segs, e.Id) == null || Plan(B, A, segs, e.Id) == null) continue;
                return new Corridor { E = e.Id, Ua = ua, Ub = ub, A = A, B = B, Seg = Sim.Map.Segments[e.Id] };
            }
            return null;
        }

        /// <summary>V6 ptFood: the street segment (≥ 25 m, not narrow / shared) with the most food businesses within 60 m of its middle.</summary>
        public string Food()
        {
            string best = null; int bc = -1;
            foreach (var e in G.Edges.Values.OrderBy(x => x.Id, StringComparer.Ordinal))
            {
                var s = Sim.Map.Segments[e.Id]; if (s.Narrow || s.Shared || e.Len < 25) continue;
                var m = (s.Points[0] + s.Points[s.Points.Count - 1]) / 2;
                int n = Sim.Map.Businesses.Count(b => b.Category == "food" && Vector2.Distance(b.P, m) < 60);
                if (n > bc) { bc = n; best = e.Id; }
            }
            return best;
        }

        // ---------------- robots, van, people, orders ----------------
        /// <summary>The robot walkway spot on street segment seg nearest to node n.</summary>
        WalkNetwork.Spot SpotNear(string seg, long n) => Sim.RobotNet.Nearest(Sim.Map.Nodes[n].P, e => e.Kind == EdgeKind.Along && e.Seg == seg);

        /// <summary>A walk plan from node a's end of the first street to node b's end of the last, keeping to the given streets.</summary>
        List<RouteLeg> Plan(long a, long b, HashSet<string> segs, string via, string firstSeg = null)
        {
            var first = firstSeg ?? G.Adj[a].Where(segs.Contains).OrderBy(x => x, StringComparer.Ordinal).FirstOrDefault(); var last = G.Adj[b].Where(segs.Contains).OrderBy(x => x, StringComparer.Ordinal).FirstOrDefault();
            if (first == null || last == null) return null;
            var p = Sim.RobotNet.Plan(SpotNear(first, a), SpotNear(last, b), null, 8f, e => e.Kind == EdgeKind.Along && !segs.Contains(e.Seg) ? float.PositiveInfinity : 0);
            if (p == null || p.Count == 0) return null;
            if (via != null && !p.Any(l => { var e = Sim.RobotNet.Edges[l.Edge]; return e.Kind == EdgeKind.Along && e.Seg == via; })) return null;
            return p;
        }

        /// <summary>V6 realSend: a Protocol Tests robot of company co from node a to node b along the given streets.</summary>
        public Robot Send(string co, long a, long b, HashSet<string> segs, string name, string via = null, string firstSeg = null)
        {
            var plan = Plan(a, b, segs, via, firstSeg); if (plan == null) return null;
            int n = co == "M" ? ++seqM : ++seqE; var last = plan[plan.Count - 1];
            var r = new Robot
            {
                Id = 5000 + seqM + seqE, Label = co + "-" + n.ToString("00"), Company = co, Net = Sim.RobotNet, Radius = (float)Sim.Cfg.RobotRadius, Speed = (float)Sim.Cfg.RobotSpeed, BaseSpeed = (float)Sim.Cfg.RobotSpeed,
                Life = RobotLife.Delivering, Test = true, DestLabel = name, Target = new WalkNetwork.Spot { Edge = last.Edge, At = last.To }
            };
            r.SetRoute(plan); r.Place();
            if (Sim.Robots.Any(o => !o.Gone && Vector2.Distance(o.Pos, r.Pos) < 2 * r.Radius + 0.3f)) r.Wait = 0.5;   // V6 realClearSpot: wait until the start spot is free
            Sim.Robots.Add(r); return r;
        }

        /// <summary>V6 realSendPair: two robots that reach the lane from opposite ends at the same moment. start ≥ 0: both
        /// start that many metres before the lane entrance (conflict scene).</summary>
        void SendPair(LanePair lp, float start)
        {
            var a = Send("M", lp.Ea, lp.Eb, LaneSegs(lp), "lane test A", lp.E); var b = Send("E", lp.Eb, lp.Ea, LaneSegs(lp), "lane test B", lp.E);
            if (a == null || b == null) return;
            float da = ToLane(a, lp.E), db = ToLane(b, lp.E);
            if (start >= 0) { Skip(a, da - start); Skip(b, db - start); a.Wait = b.Wait = 0; return; }
            double dd = (da - db) / Sim.Cfg.RobotSpeed; if (dd > 0) b.Wait = dd; else a.Wait = -dd;
        }
        static float ToLane(Robot r, string seg) { int leg; float d = RobotRoutes.DistToLeg(r, (i, e) => e.Kind == EdgeKind.Along && e.Seg == seg, 1000, out leg); return r.Edge.Kind == EdgeKind.Along && r.Edge.Seg == seg ? 0 : d; }
        static void Skip(Robot r, float d) { if (d > 0) Motion.Advance(r, d); r.Place(); }

        /// <summary>Demonstration: a robot the completion rule watches.</summary>
        Robot W(Robot r) { if (r != null) watch.Add(r); return r; }
        /// <summary>Demonstration: move a just-sent robot along its own route to `lead` metres before street seg (a shorter approach).</summary>
        Robot Near(Robot r, string seg, float lead = 4)
        {
            if (r == null) return null; float d = ToLane(r, seg);
            if (d > lead) Skip(r, d - lead);
            if (Sim.Robots.Any(o => o != r && !o.Gone && Vector2.Distance(o.Pos, r.Pos) < 2 * r.Radius + 0.3f)) r.Wait = 0.5;
            return r;
        }

        Robot Go(Corridor c, bool fwd, string co) => Send(co, fwd ? c.A : c.B, fwd ? c.B : c.A, new HashSet<string> { c.Ua, c.E, c.Ub }, "test destination", c.E);

        /// <summary>V6 ptRealVan: a delivery van parks across the corridor sidewalk the A→B robots use. [ASSUMPTION] Unity streets
        /// have a sidewalk on each side; the van blocks the one on the forward test route.</summary>
        void Van(Corridor c)
        {
            var p = Plan(c.A, c.B, new HashSet<string> { c.Ua, c.E, c.Ub }, c.E);
            var leg = p.First(l => Sim.RobotNet.Edges[l.Edge].Kind == EdgeKind.Along && Sim.RobotNet.Edges[l.Edge].Seg == c.E);
            van = Sim.AddObstacle(new WalkNetwork.Spot { Edge = leg.Edge, At = Sim.RobotNet.Edges[leg.Edge].Length / 2 });
            Sim.Grid.Emit("EVENT", "Test: a delivery van unloads across the sidewalk of " + SegName(c.Seg) + ".", 0, null, "active", "event");
        }

        /// <summary>V6 realSpawnPed(e, s, stay) on the people's sidewalk beside the robot's walkway on this street.</summary>
        void Person(Corridor c, float s, double stay, int side, bool fixedSpot = false)
        {
            var p = Plan(c.A, c.B, new HashSet<string> { c.Ua, c.E, c.Ub }, c.E);
            var re = Sim.RobotNet.Edges[p.First(l => Sim.RobotNet.Edges[l.Edge].Kind == EdgeKind.Along && Sim.RobotNet.Edges[l.Edge].Seg == c.E).Edge];
            var q = Polyline.At(re.Pts, Math.Min(re.Length, s), out _);
            var spot = Sim.PedNet.Nearest(q, e => e.Kind == EdgeKind.Along && e.Seg == c.E); if (spot.Edge < 0) return;
            float off = fixedSpot ? 0.3f + (placed++ * 0.37f) % 0.7f : (float)(0.3 + Sim.Rng.NextDouble() * 0.7);   // [UNITY CHANGE] demonstrations: fixed offsets
            Sim.People.SpawnAt(spot, stay, side * off);
        }

        /// <summary>[UNITY CHANGE] A person on the people's sidewalk beside the robots' walkway at distance s, walking back and
        /// forth along that sidewalk (1 m from each end of it) at a fixed speed: deterministic, never standing still for long.</summary>
        void Walker(Corridor c, float s, bool toB, int side, int i)
        {
            var p = Plan(c.A, c.B, new HashSet<string> { c.Ua, c.E, c.Ub }, c.E);
            var re = Sim.RobotNet.Edges[p.First(l => Sim.RobotNet.Edges[l.Edge].Kind == EdgeKind.Along && Sim.RobotNet.Edges[l.Edge].Seg == c.E).Edge];
            var q = Polyline.At(re.Pts, Math.Min(re.Length, s), out _);
            var spot = Sim.PedNet.Nearest(q, e => e.Kind == EdgeKind.Along && e.Seg == c.E); if (spot.Edge < 0) { Sim.Event("TEST", "walker " + i + " not placed: no sidewalk"); return; }
            float len = Sim.PedNet.Edges[spot.Edge].Length; if (len < 6) { Sim.Event("TEST", "walker " + i + " not placed: sidewalk " + len.ToString("0.0") + " m"); return; }
            var a = new WalkNetwork.Spot { Edge = spot.Edge, At = 1 }; var b = new WalkNetwork.Spot { Edge = spot.Edge, At = len - 1 };
            float f = (i * 0.37f) % 1f, speed = (float)(Sim.Cfg.PersonSpeedMin + f * (Sim.Cfg.PersonSpeedMax - Sim.Cfg.PersonSpeedMin));
            foreach (float k in new[] { 0f, -1.5f, 1.5f, -3f, 3f })   // a free start spot (nobody within 0.65 m) close by
            {
                var at = new WalkNetwork.Spot { Edge = spot.Edge, At = Math.Max(1, Math.Min(len - 1, spot.At + k)) };
                if (Sim.People.SpawnPatrol(at, a, b, toB, side * (0.3f + (i * 0.37f) % 0.7f), speed) != null) return;
            }
            Sim.Event("TEST", "walker " + i + " not placed: no free start spot near " + spot.At.ToString("0") + " m");
        }
        public const int DemoWalkers = 6;   // [UNITY CHANGE] the 30 s demonstration
        public const int Walkers = 12;   // people walking in the "people" scene

        /// <summary>V6 realOrder: Crowd-Aware dispatch hold (ON) while the route needs a congested / blocked segment; queued and retried every 2 s.</summary>
        public bool Order(WalkNetwork.Spot a, WalkNetwork.Spot b, string co, string name, bool queued = false, double t = 0, bool wasHeld = false)
        {
            var plan = RobotRoutes.PlanAware(Sim, a, b, null); if (plan == null || plan.Count == 0) return false;
            if (Sim.Delivery.PassesCongestion(plan))
            {
                if (!queued)
                {
                    Sim.Stats.Held++; queue.Add((co, a, b, name, Sim.Time, true));
                    Sim.Grid.Emit("DISPATCH", "Restaurant holds the order for " + name + ": every route passes a congested or blocked sidewalk. Queued until a safe route exists.", 0, null, "dispatch held", "decide");
                }
                return false;
            }
            int n = co == "M" ? ++seqM : ++seqE; var last = plan[plan.Count - 1];
            var r = new Robot
            {
                Id = 5000 + seqM + seqE, Label = co + "-" + n.ToString("00"), Company = co, Net = Sim.RobotNet, Radius = (float)Sim.Cfg.RobotRadius, Speed = (float)Sim.Cfg.RobotSpeed, BaseSpeed = (float)Sim.Cfg.RobotSpeed,
                Life = RobotLife.Delivering, Test = true, DestLabel = name, Target = new WalkNetwork.Spot { Edge = last.Edge, At = last.To }
            };
            r.SetRoute(plan); r.Place(); Sim.Robots.Add(r);
            if (wasHeld) { heldIds.Add(r.Id); Sim.Stats.Resumed++; Sim.Grid.Emit("DISPATCH", "Route safe again: the held order for " + name + " was dispatched after " + Math.Round(Sim.Time - t) + " s.", r.Id, r.Company == "M" ? "Meituan" : "Ele.me", "dispatch resumed", "resolved"); }
            return true;
        }

        void Orders()
        {
            if (queue.Count == 0 || Sim.Time < queueT) return; queueT = Sim.Time + 2;
            for (int i = 0; i < queue.Count; i++) { var q = queue[i]; if (Order(q.a, q.b, q.co, q.name, true, q.t, q.held)) queue.RemoveAt(i--); }
        }

        static string SegName(MapSegment s) => !string.IsNullOrEmpty(s.NameEn) ? s.NameEn : !string.IsNullOrEmpty(s.Name) ? s.Name : s.Highway;
        static bool OnSeg(Robot r, string seg) => r != null && !r.Gone && r.HasRoute && r.Edge.Kind == EdgeKind.Along && r.Edge.Seg == seg;

        // ---------------- measurements (protest.js ptTick / ptFinish) ----------------
        void Count(GridEvent e)
        {
            int n; cnt.TryGetValue(e.Tag, out n); cnt[e.Tag] = n + 1;
            if (e.Tag == "INSTRUCT" && e.Text.StartsWith("Yield")) { if (e.Co == "Meituan") res.YieldM++; else res.YieldE++; }
            if (e.Status == "crowd wait") res.CWait++;
            if (e.Tag == "DECIDE" && e.Status != null && e.Status.Contains("reroute")) res.Reroutes++;
            if (e.Tag == "DISCONNECT" && detectT == null) detectT = Sim.Time - (faultT >= 0 ? faultT : Sim.Time);
            if (e.Tag == "SLOT") CheckSlot(e.RobotId);
            if (e.Tag == "INSTRUCT" && e.Text.StartsWith("Rerouting") && !rerouteT.ContainsKey(e.RobotId)) { rerouted.Add(e.RobotId); rerouteT[e.RobotId] = Sim.Time; }
            if (e.Tag == "FOLLOW") followed.Add(e.RobotId);
            if (e.Tag == "OBSERVE" && e.Text.Contains("detected an obstacle")) { reported = true; if (reporter == null) reporter = Sim.Robots.FirstOrDefault(r => r.Id == e.RobotId); }
            if (e.Tag == "DECIDE" && e.Status == "backing out" && backedId == 0)
            {   // the robot that keeps priority: the other test robot in the lane
                backedId = e.RobotId; priority = Sim.Robots.FirstOrDefault(r => r.Test && r.Id != backedId && !r.Gone && r.HasRoute && r.Edge.Kind == EdgeKind.Along && r.Edge.Seg == MainSeg);
            }
            var h = Headline(e);
            if (h != null && e.Tag == "OBSERVE" && e.Text != null && (e.Text.Contains(" is congested (") || e.Text.EndsWith(" is moving again.")))
            {   // sidewalk crowding reports arrive every second from each robot: show a change of state, at most every 8 s
                if (e.Status == lastCrowd && Sim.Time - crowdSaid < 8 || crowdSaid > 0 && Sim.Time - crowdSaid < 3) h = null;
                else { lastCrowd = e.Status; crowdSaid = Sim.Time; h = e.Text.Contains(" is congested (") ? "Sidewalk busy (robot report)" : "Sidewalk clearing (robot report)"; }
            }
            if (h != null) Say(h, e.Text);
        }

        /// <summary>Knockdown test: the technician's real progress (from the incident and the robot), said once each.</summary>
        void KnockWatch()
        {
            if (kInc == null) return;
            if (!saidArrive && kInc.ArriveT >= 0) { saidArrive = true; Say("Technician arrived", "The technician has walked to " + subject.Label + " and kneels beside it."); }
            if (!saidRepair && kInc.WorkStart >= 0) { saidRepair = true; Say("Repairing", "The technician checks the robot and sets it back on its wheels; it stays out of service meanwhile."); }
            if (!saidUp && !subject.Tipped && subject.UprightT > 0) { saidUp = true; uprightAt = Sim.Time; upPos = subject.Pos; Say("Robot upright", subject.Label + " stands on its wheels again: checked by the technician and returned to service; the Grid clears the incident (kept in the incident history)."); }
            if (saidUp && !saidMove && Vector2.Distance(subject.Pos, upPos) > 2f) { saidMove = true; Say("Robot moving again", subject.Label + " resumes its delivery on an updated route."); }
            if (!saidLeave && kInc.Departing != null && kInc.Departing.Leaving) { saidLeave = true; Say("Technician leaving", "The technician walks away along the sidewalks."); }
        }

        /// <summary>D17 anti-hoarding: a time slot is only granted to a robot within claimWindow × speed (+ 1 m) of the lane, on the Grid's own distances.</summary>
        void CheckSlot(int id)
        {
            var r = Sim.Grid.Robot(id); if (r == null || r.Route == null) return;
            double d = 0; bool found = false;
            for (int i = Math.Max(0, r.Ri); i < r.Route.Count; i++)
            {
                var ge = G.Edges[r.Route[i].E]; if (ge.Unit != null && (i > r.Ri || r.InUnit == null)) { found = true; break; }
                if (ge.Unit != null && r.InUnit != null) { found = true; d = 0; break; }
                d += i == r.Ri ? ge.Len * (1 - r.Prog) : ge.Len;
            }
            if (found && d > Sim.Grid.C.ClaimWindow * Sim.Grid.C.Speed + 1) badSlots++;
        }

        readonly Dictionary<int, double> restraint = new Dictionary<int, double>(); readonly HashSet<int> heldIds = new HashSet<int>();
        double Restraint(Robot r) { double v; return restraint.TryGetValue(r.Id, out v) ? v : 0; }

        void Measure(double dt)
        {
            foreach (var r in Sim.Robots)
            {
                if (!r.Test || r.Wait > 0 || r.Gone || !r.HasRoute) continue;
                if (r.Status != null && (r.Status.StartsWith("YIELD") || r.Status.StartsWith("WAITING"))) restraint[r.Id] = Restraint(r) + dt;
                if (r.StillT > 0.5) res.Wait += dt;
                if (van != null && !near.Contains(r.Id))
                {   // the van's box (6 × 2.4 m) plus V6's margin (≈ 2.7 m along, 2.3 m across)
                    var ve = Sim.RobotNet.Edges[van.Edge]; Vector2 dir; Polyline.At(ve.Pts, Sim.RobotNet.Edges[van.Edge].Length / 2, out dir);
                    var rel = r.Pos - van.P; float al = Math.Abs(Vector2.Dot(rel, dir)), ac = Math.Abs(Vector2.Dot(rel, Polyline.Left(dir)));
                    if (al < 3 + 2.7f && ac < 1.2f + 2.3f) near.Add(r.Id);
                }
                foreach (var p in Sim.Peds) { if (Sim.Time - p.Born < 1) continue; double gap = Vector2.Distance(p.Pos, r.Pos) - r.Radius - p.Radius; if (gap < res.MinGap) res.MinGap = gap; }
            }
        }

        SceneResult Finish()
        {
            Sim.Grid.Emitted -= Count;
            Func<string, int> C = k => { int n; return cnt.TryGetValue(k, out n) ? n : 0; };
            var s = Sim.Stats;
            res.Delivered = s.Delivered; res.HeadOn = Math.Round(s.HeadOnT); res.Jam = Math.Round(s.JamT); res.StuckMax = s.StuckMax; res.Predicted = C("PREDICT"); res.Prevented = C("PREVENTED");
            res.Observed = C("OBSERVE"); res.ReachedObst = near.Count; res.Violations = C("VIOLATION"); res.Contacts = s.Contacts; res.CrowdT = Math.Round(crowd ? s.CrowdT : 0);
            res.Held = s.Held; res.Resumed = s.Resumed; res.Slots = C("SLOT"); res.BadSlots = badSlots; res.Record = record; res.DetectT = detectT; res.Disconnects = C("DISCONNECT");
            Sample();
            foreach (var v in GridKnowledge.Segments(Sim.Grid, Sim.Time)) if (v.Freshness != "recent" || v.Confidence.StartsWith("Conflicting")) res.Uncertainty.Add(v.Freshness + " · " + v.Confidence);
            foreach (var r in Sim.Robots) if (r.Test) res.Left.Add(r.Label + " " + r.Status + " still " + r.StillT.ToString("0") + (r.HasRoute ? " on " + r.Edge.Kind + " " + r.Edge.Seg + " leg " + r.Leg + "/" + r.Route.Count : " no route") + (r.Hold != null ? " hold " + r.Hold.Cmd + " " + r.Hold.Unit : "") + " ins " + (Sim.Grid.Instruction(r.Id)?.Cmd.ToString() ?? "-"));
            if (kInc != null)
            {
                res.KnockT = kInc.T - t0; res.Requested = asked; res.TechArriveT = kInc.ArriveT >= 0 ? kInc.ArriveT - t0 : -1; res.UprightT = uprightAt > 0 ? uprightAt - t0 : -1;
                res.Recovered = !kInc.Open && kInc.Outcome == "A"; res.MovingAgain = saidMove; res.TechLeft = saidLeave;
            }
            res.Goal = Goal(res);
            return res;
        }

        /// <summary>V6 PT_GOAL with the real-map overrides (PT_GOAL_REAL). lost: Grid-side detection only (incident resolution is Phase 4).</summary>
        public static bool Goal(SceneResult r)
        {
            switch (r.Id)
            {
                case "conflict": case "headon": return r.HeadOn < 5;
                case "observe": return r.Jam < 15 && r.ReachedObst <= 1;
                case "fair": return r.Jam < 40 && r.Delivered >= 6;
                case "comply": return r.Violations > 0;
                case "people": return r.Contacts == 0;
                case "report": return r.Record && r.Reroutes >= 1 && r.ReachedObst == 0;
                case "crowd": return r.CrowdT < 8 && r.Held + r.Reroutes + r.CWait >= 1;
                case "lost": return r.DetectT != null;
                case "knockdown": return r.Recovered && r.MovingAgain && r.Requested && r.Contacts == 0;
                default: return false;
            }
        }
    }
}
