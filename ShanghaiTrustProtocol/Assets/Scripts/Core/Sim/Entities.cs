// Entity data (plain data; behaviour lives in the controllers). Positions in metres, X east / Y north.
using System.Collections.Generic;
using System.Numerics;
using STP.Core.Grid;
using STP.Core.Map;
using STP.Core.Nav;

namespace STP.Core.Sim
{
    public abstract class Agent
    {
        public int Id; public string Label;
        public float Radius, Speed;
        public WalkNetwork Net;
        public List<RouteLeg> Route; public int Leg; public float S;   // S: distance along the current leg's edge
        public float Lat, LatTarget;                                    // sideways offset from the walkway line (+ = left)
        public Vector2 Pos, Dir = new Vector2(1, 0);
        public string Status = "";
        public double WaitT, BlockT, StillT;
        public bool Crossing;                                           // already on a zebra (keeps going when the light changes)

        public bool HasRoute => Route != null && Leg < Route.Count;
        public WalkEdge Edge => Net.Edges[Route[Leg].Edge];
        public float LegEnd => Route[Leg].To;
        public float MaxLat => System.Math.Max(0f, Edge.Width / 2 - Radius - 0.1f);

        public void SetRoute(List<RouteLeg> r) { Route = r; Leg = 0; S = r != null && r.Count > 0 ? r[0].From : 0; Crossing = false; }

        /// <summary>Set the sideways offset so the agent stays where it is (point `at`) on its current walkway (clamped to its
        /// width): no visible hop when a new route or the next walkway piece starts from a slightly different centre line.</summary>
        public void KeepSpot(Vector2 at)
        {
            if (!HasRoute) return; Vector2 d; var c = Polyline.AtSmooth(Edge.Pts, S, out d);
            // [UNITY CHANGE 2026-12-05] also the part of the offset that lies ALONG the new piece: walking the inside of a tight
            // corner far to one side, the spot is already some way along the next piece (only the sideways part was kept: a 1.5 m jump back)
            float along = Vector2.Dot(at - c, d);
            if (along > 0.05f && S + along < LegEnd) { S += along; c = Polyline.AtSmooth(Edge.Pts, S, out d); }
            Lat = System.Math.Max(-MaxLat, System.Math.Min(MaxLat, Vector2.Dot(at - c, Polyline.Left(d))));
        }

        public void Place()
        {
            if (!HasRoute) return;
            Vector2 d; var p = Polyline.AtSmooth(Edge.Pts, S, out d);
            Dir = d; Pos = p + Polyline.Left(d) * Lat;
        }
    }

    public enum RobotLife { Available, Assigned, Delivering, Returning, Waiting, Maintenance }

    public sealed class Robot : Agent
    {
        public string Company;                 // "M" Meituan / "E" Ele.me
        public float HomeLat;                  // [UNITY CHANGE] its own line on the walkway last step (RobotController.Home: keep right)
        public RobotLife Life = RobotLife.Available;
        public Restaurant DockedAt, Origin, ReturnTo;   // where it is parked / restaurant of the current order / where it is returning
        public WalkNetwork.Spot Target;        // current destination on the robot network
        public Order Order;
        public double Dwell;                   // seconds left at a pickup / drop-off
        public bool Connected = true;
        public readonly HashSet<int> KnownBlocked = new HashSet<int>();   // walk edges its own sensors found blocked
        public int Deliveries;
        // City Grid link (V6 realRobotStep): the street route the Grid sees, the instruction it is following
        public List<GridStep> GridRoute; public object RouteRef; public int[] LegStep; public long DestNode; public string DestLabel;
        public GridInstruction Hold; public int InsSeq; public bool AtHold;
        public bool Rogue;                     // firmware confirms Grid instructions but ignores them (Compliance Monitoring tests)
        public bool Hot;                       // perishable cargo (V6: half the orders)
        public double HeadOnT, BackT = -99, SenseT, Wait;   // head-on stand-off time; last backed out; next sensor sweep; scripted start delay
        public float BaseSpeed;
        public double FaultUntil;              // Sandbox "robot gets stuck": navigation fault until this time
        public string WaitClear; public int WaitLeg;   // backed out of a lane with no way round: wait at the end of leg WaitLeg until no other robot is in it
        public bool Test, Gone;                // Protocol Tests robot: leaves the street on arrival
        public string Flash; public double FlashUntil;   // short status message (e.g. REROUTING: GRID INSTRUCTION)
        // Phase 4 / 5 (V6 incidents.js, operator.js): hardware state, recovery and manual control
        public string Fault;                   // null, "motor" (drive motor failed: cannot move) or "tipped" (knocked over)
        public bool Tipped;                    // overturned (physical interference): cannot move until a crew rights it
        public float TipAngle;                 // degrees, for the renderer (push ≈ 31°, kick ≈ 82°)
        public double TipT = -1e9, UprightT = -1e9; public float UprightFrom;   // [UNITY CHANGE 2026-12-03] when it fell / was set upright (the renderer animates both)
        public Pedestrian Crew;                // recovery technician assigned to it
        public float Repair = -1;              // repair progress 0..1 while the technician works on it (−1: none)
        public bool OpCtl;                     // driven by the City operator (manual control, local safety stays on)
        public float OpFwd, OpSide;            // manual-control input (−1..1: along the walkway / across it)
        public float OpMoved;                  // metres moved under manual control
    }

    public sealed class Pedestrian : Agent
    {
        public float Pref;                     // preferred sideways position (people spread across the sidewalk)
        public double PassUntil;               // [UNITY CHANGE] keeps the side chosen to pass a robot / person until then (no zig-zag)
        public int Trips;
        public WalkNetwork.Spot[] Patrol;      // [UNITY CHANGE] demonstrations: walks back and forth between these two spots (fixed route), never a random trip
        public double StayUntil = -1;          // standing still (a crowd at a busy food street) until this time
        public float SpeedFactor = 1;          // < 1: strolling slowly (crowd)
        public double Born;                    // spawn time (contacts are counted only after 1 s, like V6)
        // [UNITY CHANGE] lifecycle: walking off the playable map (a valid end, not a stuck state) and stuck detection
        public bool Extra;                     // added by an event (crowd): walks off when it ends and is not replaced
        public bool Exiting;                   // heading for an exit at the map edge; removed on arrival
        public Robot Confront;   // [UNITY CHANGE 2026-12-03] Protocol Test 'knockdown' only: walks straight up to this robot instead of round it
        public double KickT = -1e9;   // [UNITY CHANGE 2026-12-03] start of a kick / push (Protocol Test 'knockdown'; the renderer plays it)
        public Vector2 ProgAt; public double ProgT = -1, FixT = -1e9; public int Unstick;   // where / when real progress was last made; last fix; recoveries tried
        // recovery technician (Phase 4): walks the pedestrian network to a robot, works beside it, then walks away
        public bool Technician;
        public Robot CrewFor; public int IncId;
        public bool AtRobot, Approach, Leaving, Gone;
        public double HoldUntil; public int Tries;
        public bool Rejoin; public Vector2 RejoinTo;   // walking (straight, a few metres) back onto its route after working beside a robot
    }

    public sealed class Restaurant
    {
        public Business Business;
        public WalkNetwork.Spot Pickup;        // robot pickup point (projected from the converter's robot_access point)
        public int Capacity = 3;               // [V6] bays per restaurant
        public string Name => Business.DisplayName;
    }

    public enum OrderState { Waiting, Assigned, PickedUp, Delivered, Cancelled }

    public sealed class Order
    {
        public int Id; public Restaurant From; public Building To; public WalkNetwork.Spot Drop;
        public OrderState State; public double Created, Done;
        public Robot Robot;
        public string Company;                 // null: any company (first slice); "M" / "E": continuous dispatch
        public bool Hot;
        public int Replaces;                   // replacement order for this order id (Phase 4 outcome B / C)
    }

    /// <summary>A physical obstacle on a walkway (e.g. a delivery van across the sidewalk).</summary>
    public sealed class Obstacle { public int Id; public Vector2 P; public float Radius; public int Edge; public string Label; }
}
