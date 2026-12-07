// Simulation parameters, ported from the V6 reference (prototype/v6). Every value is labelled:
// [OSM] mapped · [ASSUMPTION] simulation assumption (OSM has no data) · [V6] behaviour constant from the reference.
using System.Collections.Generic;

namespace STP.Core
{
    public sealed class SimDims
    {
        // [ASSUMPTION] carriageway width when lanes=* is missing (V6 realmap.js CW)
        public Dictionary<string, double> CarriagewayByClass = new Dictionary<string, double> { { "secondary", 14 }, { "tertiary", 9 }, { "unclassified", 7 }, { "residential", 6 } };
        public double CarriagewayDefault = 5;
        // [UNITY CHANGE 2026-12-02, team request] every drivable road is at least two cars wide: two 2.8 m car lanes (a 1.8 m car
        // + clearance each), plus room for the bicycle lanes its street has. Widened only as far as the mapped buildings allow
        // (sidewalks first, see BuildingClearance.Fit); one-way streets stay one-way.
        public double CarLaneW = 2.8;
        public double MinCarSpace => 2 * CarLaneW;
        // [UNITY CHANGE] narrowest carriageway kept where buildings leave no room for two lanes AND the sidewalks (one shared lane,
        // one direction at a time on two-way streets: TrafficController.SingleLane)
        public double SingleLaneW => CarLaneW + 0.4;
        public double PassingCarSpace = 4.6;   // [UNITY CHANGE] narrowest two-way carriageway where two cars (1.8 m) still pass each other slowly, also on bends (Traffic.SingleLane below 4.0 m)
        // [UNITY CHANGE, team request] walkway capacity from the real body sizes and the clearances the movement rules keep:
        // everyone stays EdgeClear inside the walkway edge (Agent.MaxLat); people pass each other 0.6 m apart (centre to centre,
        // PedestrianController); a robot passes a waiting robot 2 × 0.38 + 0.05 m apart and steps aside for a person
        // 0.38 + RobotPersonSpace 0.32 + 0.3 + 0.15 m apart (RobotController).
        //   two people side by side:              0.1 + 0.3 + 0.6 + 0.3 + 0.1 (+ 0.15 spare)      = 1.55 m (minimum)
        //   one person + two robots side by side: 0.1 + 0.38 + 0.81 + 1.15 + 0.3 + 0.1             = 2.84 m (target)
        public double EdgeClear = 0.1, PersonWidth = 0.6, PersonGap = 0.15, RobotRobotSep = 0.81, RobotPersonSep = 1.15;
        public double TwoPeopleWalkway => 2 * EdgeClear + 2 * PersonWidth + PersonGap;
        public double MixedWalkway => 2 * EdgeClear + RobotWidth / 2 + RobotRobotSep + RobotPersonSep + PersonWidth / 2;
        // [UNITY CHANGE 2026-12-02] two zebras across the same road closer than this, with no other road joining between them,
        // are one crossing: only the better one is kept (WalkNetwork.DuplicateCrossings)
        public double CrossingDuplicateGap = 12;
        // [ASSUMPTION] sidewalk width when the converter has no estimate
        public double SidewalkDefault = 3;
        // [ASSUMPTION] shared ways without a separate sidewalk (V6 REAL_DIMS.shared)
        public Dictionary<string, double> SharedWidth = new Dictionary<string, double> { { "alley", 2.5 }, { "living_street", 3.5 }, { "service", 4 }, { "pedestrian", 4 }, { "footway", 1.5 }, { "path", 1.5 }, { "steps", 1.5 } };
        public double SharedDefault = 3;
        // [ASSUMPTION] robot access: a robot needs its width plus clearance on both sides. [UNITY CHANGE] V6 REAL_DIMS.robotW was
        // 1.4 m (a robot drawn about twice the size of a person); real sidewalk delivery robots are about 0.75 × 0.6 m, so the
        // footprint now matches the body (2 × SimConfig.RobotRadius) and a walkway needs 0.76 + 2 × 0.2 = 1.16 m.
        public double RobotWidth = 0.76, RobotClearance = 0.2;
        public double MinRobotWalkway => RobotWidth + 2 * RobotClearance;
    }

    public sealed class SimConfig
    {
        public SimDims Dims = new SimDims();
        public double Step = 0.05;                 // [V6] fixed simulation step (s); tests step at 20 Hz
        public int Seed = 7;
        // ---- Movement speeds: the one place to tune them (Free Roam viewer, people, robots, recovery technicians) ----
        // [UNITY CHANGE 2026-12-02, team request "the simulation feels slow"] robots 2.2 → 2.8 m/s (≈ 10 km/h, the upper end of
        // what sidewalk delivery robots are allowed), people 1.0–1.6 → 1.2–1.9 m/s (brisk city walking, still varied per person).
        // Free Roam viewer: 3 × the original 1.4 m/s walk (4.2 m/s), Shift = 10 × (14 m/s). Safety rules are unchanged.
        public double PlayerBaseSpeed = 1.4, PlayerWalkFactor = 3, PlayerRunFactor = 10;
        public double PlayerWalkSpeed => PlayerBaseSpeed * PlayerWalkFactor;
        public double PlayerRunSpeed => PlayerBaseSpeed * PlayerRunFactor;
        // Robots [ASSUMPTION] (V6 2.2 m/s; see above). [UNITY CHANGE] body radius 0.38 m (V6 0.7): a real sidewalk delivery robot is about
        // 0.75 m long, 0.6 m wide, 0.6 m tall (flag excluded), clearly smaller than a person (0.3 m radius, 1.55–1.85 m tall).
        // The same radius drives the collider (Motion / avoidance), the navigation footprint (Dims.RobotWidth) and the 3D model.
        public double RobotRadius = 0.38, RobotSpeed = 2.8;
        // [UNITY CHANGE] social clearance kept from people on top of the body radius (0.38 + 0.32 = V6's 0.7): the smaller body
        // changes the collider and the model, not how much room the robot gives people (people first)
        public double RobotPersonSpace = 0.32;
        public double RobotLookAhead = 1.1;        // [V6] person "in its path" when this close in front (+ radii)
        public double RobotSensorRange = 25;       // [V6] obstacles are seen 25 m ahead
        public double RobotStepAsideAfter = 1.2;   // [V6] s blocked by a person before stepping aside
        public double RobotYieldGiveUp = 20;   // [UNITY CHANGE] s yielding to people who keep moving round the robot before it takes another route
        public double RobotObstacleStop = 1.5;     // m before an obstacle
        public double RobotReplanAfter = 3;        // [V6] s at an obstacle before planning around it
        // People [ASSUMPTION]
        public double PersonRadius = 0.3, PersonSpeedMin = 1.2, PersonSpeedMax = 1.9;   // see "Movement speeds" above
        // [UNITY CHANGE 2026-12-02, team request] recovery technicians walk (hurry) at TechnicianSpeedFactor × the average person's
        // speed (2 × 1.55 = 3.1 m/s): the real walking speed on the pedestrian network, with every crossing and give-way rule unchanged
        public int PeopleLimit = 2000;   // [UNITY CHANGE] most pedestrians at once (Sandbox, event crowds); recovery technicians are not counted
        public double TechnicianSpeedFactor = 2.0;
        public double TechnicianSpeed => TechnicianSpeedFactor * (PersonSpeedMin + PersonSpeedMax) / 2;
        public double PersonLookAhead = 2.5;       // [V6] look 2.5 m ahead for a robot / standing person
        public double PersonDetourAfter = 10;      // [V6] s waiting before taking another route
        public double MinPersonWalkway = 0.8;      // [ASSUMPTION] narrowest walkway a person uses
        // Signals [ASSUMPTION] two phases, never both green (V6 RSIG)
        public double SignalCycle = 32, SignalGreen = 14, SignalAmber = 2;
        public double MinWalkLeft = 3;             // do not start a crossing with less walk time left (s)
        // Junction setback: sidewalks end this far from the node so crossings sit outside the junction box
        public double MaxSetbackShare = 0.33;      // at most a third of a segment
        // Car traffic [V6 REAL_DIMS]: target cars on the full map, seconds between arrivals at the map edge, cars placed at start
        public int Cars = 60; public double CarEvery = 0.7; public int InitialCars = 36;
        // [UNITY CHANGE 2026-12-05] Bicycles: real traffic participants on the car carriageway / bike lanes (TrafficController, Car.Bike).
        // Target on the full map, seconds between arrivals at the map edge, cap for Sandbox additions. Speed: BikeSpeedFactor × the
        // road's car speed (slightly faster than cars), never above BikeMaxSpeed; body BikeLength × BikeWidth [ASSUMPTION] (an
        // e-bike / city bike with rider: 1.8 × 0.65 m; a car is 4.4 × 1.8 m).
        public int Bikes = 14; public double BikeEvery = 2.5; public int BikeLimit = 60;
        public double BikeSpeedFactor = 1.12, BikeMaxSpeed = 9.5;
        public float BikeLength = 1.8f, BikeWidth = 0.65f;
        // Deliveries [V6]
        public double OrderEvery = 60;             // s between orders at the test restaurant
        public double PickupDwell = 3, DropoffDwell = 3;   // s at restaurant / building
        // Continuous orders [V6 realDispatch]: every 4–7 s while fewer than RobotsOnStreet robots are out, from a shuffled
        // rotation of restaurants (≥ 25 s between two dispatches from one), to a building 120–700 m away; fleet cap RobotLimit
        public bool ContinuousOrders = false;
        public bool RandomEvents = false;          // Sandbox random events (V6 evDefaults: on in Free Roam / Sandbox; off in tests)     // false: the first-slice rule (one restaurant, OrderEvery)
        // [UNITY CHANGE 2026-12-05] capacity: up to MaxActiveOrders orders in progress (waiting / assigned / picked up) and a fleet of up
        // to MaxRobots robots; RobotLimit / RobotsOnStreet are the adjustable settings inside those caps.
        public const int MaxActiveOrders = 40, MaxRobots = 40;
        public int RobotsOnStreet = 14, RobotLimit = 40;
        public double DispatchMin = 4, DispatchMax = 7, RestaurantGap = 25, DestMin = 120, DestMax = 700, NearRobotMax = 1000;
        // Curb ramps [V6 REAL_CURB]: the kerb end of a zebra; robots wait 1–3 m behind it, never on it
        public double RampZone = 1.5;              // [ASSUMPTION] ramp length (OSM has no kerb_ramp geometry here)
        public double RampPeople = 4;              // [V6] people within this many metres of the ramp keep it busy
    }
}
