// [UNITY CHANGE] Protocol Tests as predefined demonstrations (2026-12-03). Scenario CONFIGURATION only: which scenes are
// offered in the Protocol Tests menu, how they are explained, and the fixed starting conditions. The scenes themselves are
// built and run by ProtocolScene (Core/Sim/ProtocolScenes.cs) on the real simulation and the real City Grid — nothing here
// moves a robot or emits a Grid message.
// Fixed start: same map, same seed, no background people, no cars, no random events, no orders; the scene places its own
// robots, van and people at fixed spots chosen deterministically from the map data, so every run of a demo is identical.
using System;
using System.Collections.Generic;
using System.Linq;
using STP.Core.Map;

namespace STP.Core.Sim
{
    public sealed class DemoInfo
    {
        public string Id, Name, Purpose, Setup, Expected, Opening;
        public string Short, Watch, Outcome;   // [UNITY CHANGE] one-line versions for the compact demonstration panel
    }

    public static class ProtocolDemos
    {
        public const int Seed = 7;   // every demonstration starts from this seed (repeatable)
        /// <summary>[UNITY CHANGE] Hard maximum length of every demonstration (s). Each one ends earlier, as soon as its protocol
        /// behaviour has been shown; at the cap it stops and is reported as not demonstrated, with what was missing.</summary>
        public const double MaxSeconds = 30;
        /// <summary>Per-demonstration time limit (configurable here; never more than MaxSeconds).</summary>
        static readonly Dictionary<string, double> limits = new Dictionary<string, double>();
        public static double Seconds(string id) { double v; return limits.TryGetValue(id, out v) ? Math.Min(v, MaxSeconds) : MaxSeconds; }
        public static void SetSeconds(string id, double s) => limits[id] = Math.Min(s, MaxSeconds);

        /// <summary>A demonstration of scene `id` on a fresh demo world (demonstration mode: short, ends when shown, ≤ 30 s).</summary>
        public static ProtocolScene Create(CityMap full, string id) => new ProtocolScene(id, true, NewSim(full), true);

        /// <summary>The demonstrations offered in the Protocol Tests menu (audited 2026-12-03), in menu order.</summary>
        public static readonly DemoInfo[] All =
        {
            new DemoInfo { Id = "conflict", Short = "One-robot lane: the Grid stops two robots meeting head-on.", Watch = "Two robots approach from opposite ends; one waits at the entrance while the other passes.", Outcome = "No head-on; the waiting robot goes once the lane is clear; both arrive.",
                Name = "Narrow lane conflict",
                Purpose = "Show how the Grid prevents two robots from meeting head-on in a lane that fits only one robot.",
                Setup = "One real one-robot lane. Two robots (Meituan and Ele.me), each 8 m from opposite ends, heading through it at the same moment. No other robots, people or cars.",
                Expected = "The Grid predicts the conflict, tells one robot to wait, grants the other a time slot, then lets the waiting robot through. No head-on meeting; both arrive.",
                Opening = "Two robots approach the narrow lane from opposite ends." },
            new DemoInfo { Id = "headon", Short = "Robots inside a narrow lane from both ends: the Grid untangles them.", Watch = "Four robots enter from both ends; one side backs out or holds so the other can pass.", Outcome = "Head-on under 5 s; all four arrive.",
                Name = "Head-on in a lane",
                Purpose = "Show how the Grid untangles robots that have already entered a narrow lane from both ends.",
                Setup = "One real one-robot lane. Two robots enter from each end, 2 s apart (four in all). No people or cars.",
                Expected = "The Grid sees the head-on, backs one side out or holds it, and the lane clears in turn. Head-on time under 5 s; all four arrive.",
                Opening = "Robots enter the narrow lane from both ends." },
            new DemoInfo { Id = "observe", Short = "One robot's obstacle report protects every fleet.", Watch = "The first robot reaches the van and reports it; later robots turn onto another route before it.", Outcome = "At most one robot reaches the van; all arrive.",
                Name = "Obstacle reported and shared",
                Purpose = "Show how one robot's report of an obstacle protects every other robot, whatever its company.",
                Setup = "A delivery van parks across a real sidewalk. Six robots of both companies are sent along that street, 2 s apart; one comes from the other end.",
                Expected = "The first robot to see the van reports it; the Grid marks the sidewalk blocked and reroutes the rest. At most one robot reaches the van; all arrive.",
                Opening = "A delivery van unloads across the sidewalk; robots head towards it." },
            new DemoInfo { Id = "comply", Short = "The Grid notices a robot that ignores its instruction.", Watch = "Robots are rerouted round the van; the Ele.me robot keeps heading for it.", Outcome = "That robot is flagged as a violation; the others arrive.",
                Name = "Instruction not followed",
                Purpose = "Show that the Grid notices when a robot ignores its instruction, instead of trusting it blindly.",
                Setup = "A van blocks a real sidewalk. Three robots are sent along the street; the Ele.me robot's firmware ignores Grid instructions.",
                Expected = "Once the van is reported, the Grid reroutes the robots. The robot that ignores its instruction is flagged as a violation (nearby robots told to hold, inspector review); the others arrive.",
                Opening = "A van blocks the sidewalk; three robots head towards it, one with firmware that ignores the Grid." },
            new DemoInfo { Id = "people", Short = "People first: robots slow, give way and pass walking people without contact.", Watch = "12 people walk up and down the sidewalk; three robots keep right, slow, wait or pass them.", Outcome = "Zero contacts; people keep walking; all robots arrive.",
                Name = "Robots among people",
                Purpose = "Show that people come first: robots pass or give way on a busy sidewalk and never touch anyone.",
                Setup = "A real sidewalk at least 3 m wide. 12 people walk up and down it on fixed routes (fixed start spots, speeds and turn-round points); three robots drive through from both ends.",
                Expected = "Robots keep to their side, slow, wait or pass with clearance. Zero contacts with people; all robots arrive.",
                Opening = "12 people walk up and down the sidewalk; three robots approach." },
            new DemoInfo { Id = "report", Short = "A resident's report reaches the Grid before any robot sees the van.", Watch = "At 1 s the report marks the sidewalk blocked; robots turn onto another route before the van.", Outcome = "No robot reaches the van; all arrive.",
                Name = "Human report",
                Purpose = "Show that a resident's report (via the operator) reaches the Grid before any robot sees the problem.",
                Setup = "A van blocks a real sidewalk. Two robots set off; at 1 s, before either reaches the van, the operator files a resident's report; two more robots set off after it.",
                Expected = "The report is recorded (shared, timestamped), the sidewalk is marked blocked and robots are rerouted. No robot reaches the van.",
                Opening = "A van blocks the sidewalk; robots set off before anyone has reported it." },
            new DemoInfo { Id = "knockdown", Short = "A pedestrian knocks a robot over; the Grid and a technician recover it.", Watch = "A person kicks the robot onto its side; it reports, the Grid confirms, the operator requests help, a technician sets it upright.", Outcome = "Robot repaired and moving again; technician walks away; no person identified.",
                Name = "Robot knockdown and human recovery",
                Purpose = "Show how a physically overturned robot is detected, reported and recovered through the Grid and a human technician.",
                Setup = "A real sidewalk at least 3 m wide. One Meituan robot drives along it; a pedestrian walks towards it on fixed timing; two Ele.me robots follow behind. No cars.",
                Expected = "The robot's own sensors report the impact and tilt; nearby robots corroborate; the Grid confirms an overturned robot (cause: external force, no person identified), marks the sidewalk and keeps other robots away; the scripted operator requests assistance; a technician walks there, repairs the robot and leaves; the robot stands up and moves on.",
                Opening = "A robot drives along the sidewalk; a pedestrian walks towards it." },
        };

        /// <summary>Scenes removed from the Protocol Tests menu (they still run in the headless suite, and their protocols stay
        /// in Free Roam / Sandbox → Events and in the Grid).</summary>
        public static readonly (string Id, string Why, string Sandbox)[] Removed =
        {
            ("fair", "eight robots arrive over ~60 s from streets out of view; it shows the same Grid behaviour (time slots in a one-robot lane) as 'Narrow lane conflict' without a clear single outcome to watch", "Sandbox → Events → Converge (robots meet in a narrow lane)"),
            ("crowd", "the outcome varies by design (the Grid may hold the order at the restaurant, out of view, or reroute or make the robot wait), and the crowd is placed at random spots", "Sandbox → Events → Crowd / Congest"),
            ("lost", "a lost connection is invisible on the street (the robot keeps driving normally); only the operator Console changes, so there is nothing to watch from the scene", "Sandbox → Events → Disconnect"),
        };

        public static DemoInfo Get(string id) => All.FirstOrDefault(d => d.Id == id);
        public static bool IsDemo(string id) => Get(id) != null;

        /// <summary>The fixed starting world of every demonstration: the full map, no background people, no cars, no random
        /// events, no orders. Only what the scene places is there.</summary>
        public static Simulation NewSim(CityMap full)
        {
            var cfg = new SimConfig { Seed = Seed, OrderEvery = 1e9, RandomEvents = false, ContinuousOrders = false };
            return Simulation.Create(full, full, cfg, new FirstSliceSpec { Robots = 0, People = 0, Cars = 0 });
        }
    }
}
