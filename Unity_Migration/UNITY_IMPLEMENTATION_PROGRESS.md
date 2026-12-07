# Unity implementation progress

Reference: V6 web prototype `prototype/v6/` (unchanged). Unity project: `ShanghaiTrustProtocol/` on branch `unity-phase1` (nothing committed yet).

## Phase 1 — foundation + first Shanghai slice (2026-11-30)

**Status: core verified headlessly; Unity layer not yet compiled.** The core compiles as .NET Standard 2.1 / C# 9 and passes all checks on the real map (7/7 EditMode tests under NUnit, 31/31 runner checks) — `ShanghaiTrustProtocol/Headless/run.sh`. The Unity Editor (6000.6.11f1) is still downloading, so rendering / scene / HUD are not compiled or played yet. See `UNITY_FIRST_SLICE_TESTS.md`.

| Component (architecture doc name) | Phase 1 implementation | Status |
|---|---|---|
| SimulationManager | `Core/Sim/Simulation.cs` (state, fixed 0.05 s step, seeded RNG) + `Unity/SimulationRunner.cs` | written |
| CityMapManager | `Core/Map/MapLoader.cs`, `CityMap.cs`, `MapSlice.cs`, `BuildingClearance.cs` | written |
| StreetNetworkManager | `Core/Nav/StreetGraphs.cs` (car / foot / robot), `WalkNetwork.cs` (sidewalk level + planner) | written |
| EntityManager | `PeopleManager.cs` (people), robot creation in `Simulation.Create` | written (minimal) |
| RobotController | `Core/Sim/RobotController.cs` | written |
| PedestrianController | `Core/Sim/PedestrianController.cs` | written |
| VehicleController | `Core/Sim/Traffic.cs` (2026-12-02) | written, tested |
| DeliveryManager / RestaurantManager | `Core/Sim/DeliveryManager.cs` | written |
| CityGridCoordinator | `Core/Grid/CityGridCoordinator.cs` (1:1 port of `coord.js`), `GridGraph.cs`, `RobotRoutes.cs` (2026-12-02) | written, tested (D10 / D12 / D17 equivalents) |
| OperatorController | `Core/Grid/GridKnowledge.cs` (data side only) | architecture only |
| ProtocolManager / IncidentManager / RecoveryManager / UIManager | — | later phases |
| Rendering | `MapRenderer`, `EntityRenderer`, `CameraController`, `Hud` | written |

Decisions:
- 2D top-down, built-in render pipeline, procedural meshes (no art assets exist in V6).
- Core in its own assembly with no engine references; tests run headlessly on the real map.
- Navigation and collisions are custom (V6 model); no Rigidbody / NavMesh.
- **Sidewalks are clipped at mapped building footprints** (new; V6 did not do this). Consequence and reasoning in `UNITY_MAP_IMPORT_NOTES.md`. Team review recommended.

Created files: `ShanghaiTrustProtocol/` (incl. `Headless/` — .NET projects + `run.sh` for checks without Unity; ignored by Unity) (Packages/manifest.json, ProjectSettings/ProjectVersion.txt, .gitignore, Assets/StreamingAssets/Map/* (5 JSON copies + README), 18 C# files in Scripts/Core, 5 in Scripts/Unity, 1 in Scripts/Editor, 1 test file, 4 asmdefs), and the four Phase 1 documents in `Unity_Migration/`. No V6 file was modified.

## 2026-12-02
- Full imported map is the default in Unity (`SimulationRunner.FullMap`), with `MapValidation` (Core/Map/MapValidation.cs). Shared alleys clipped at buildings; corners bent round buildings. True world-scale zoom. Details and numbers: `UNITY_FIRST_SLICE_TESTS.md`.
- Car traffic ported from V6 (`Core/Sim/Traffic.cs`, drawn by `EntityRenderer`, Free Roam only); headless section 15 passes, seen in Play mode. Details: PROJECT_MEMORY.md 2026-12-02.
- Sandbox, events, inspector walker and recovery technicians still exist only in the web V6; that round's changes went there (see PROJECT_MEMORY.md 2026-12-02).

## 2026-12-02 — Phase 2 (rest) + Phase 3 (City Grid)

Status: **headless checks pass (runner sections 16–17, all earlier sections unchanged, NUnit 9/9); Unity layer compiles. Not yet played in the Unity Editor after this change.** Nothing committed.

Phase 2 (simulation core):
- Continuous orders = V6 `realDispatch` (`DeliveryManager.Continuous`, on when `SimConfig.ContinuousOrders`; `SimulationRunner.ContinuousOrders` defaults on for the full map): every 4–7 s while < 14 robots are out, a shuffled rotation of all restaurants (≥ 25 s between two dispatches from one), destination building 120–700 m away (straight line [ASSUMPTION]; V6 uses node distance), company balance M/E, a robot of that company parked there → else the nearest within 1000 m → else a new one up to 24. Protocol ON: an order whose route passes a congested / blocked street is held (`DISPATCH … dispatch held`).
- Curb ramps with keep-clear (V6 REAL_CURB, ON and OFF): a robot waits 1–3 m behind the kerb end of a zebra on red, while people use or approach it (4 m), or while another robot is on it. Ramp length 1.5 m is an [ASSUMPTION] (OSM has no ramp geometry here).
- Both companies, fleet up to 24, dispatch hold: above. Pedestrian types: not needed (V6 real map has one type). Player ghost: view feature, **not done** (Phase 6).
- D14–D16 equivalents: the existing runner sections (networks, no overlaps, red lights, cars, robots never on carriageways) all still pass; section 16 adds continuous dispatch (22 restaurants, 12 deliveries / 10 min, fleet 14, 0 person overlaps).

Phase 3 (City Grid):
- `CityGridCoordinator` is a 1:1 port of `coord.js` (registry via per-tick snapshots, decision loop every 0.25 s, conflict prediction for narrow lanes ≥ 12 m, time slots within the claim window, holds at the lane entrance, reroutes with threshold / hysteresis / cooldown, crowd waits, compliance + violations, lost contact + auto-escalation, acks, `Adopt`, `LocalReplan`). The Grid reasons on street segments (`GridGraph`, built from the robot walk network: 199 streets, 55 narrow lanes); robots drive sidewalk walkways, and `RobotRoutes` converts between the two.
- Robots act on instructions (`RobotController`): ack, hold beside the lane entrance (pulled over), follow reroutes (keep to the instructed streets, then `Adopt` what they actually drive), crowd-aware speed and anonymous people counts per street at 1 Hz, head-on stand-off (ON: Grid backs one out after 4 s with its queue; OFF: after 15 s).
- Protocol Testing scenes on the real map (`Core/Sim/ProtocolScenes.cs`, port of `realtests.js` RSCENE + `protest.js` measurements): conflict, headon, fair, observe, comply, people, report, crowd, lost. Results (seed 7, 180 s, ON / OFF): conflict head-on 0 / 30 s, 4 / 4 arrived; headon 4 / 30 s; fair jam 2 / 66 s, head-on 4 / 57 s, 8 / 8 arrived; observe robots reaching the van 0 / 5; report 0 / 4; comply 1 violation flagged (rogue robot) ON; people 0 contacts both; crowd crowdT 2 / 1 s, 2 orders held ON; lost: Grid detects the loss after 1.7 s. Every ON goal met.
- D17: SLOT only within claimWindow × speed + 1 m (0 too early); 0 false compliance flags in conflict / fair ON; a lost robot reads "last known position, condition unknown"; dispatch hold → resume (forced test: held, then dispatched 8 s later once the crowd report expired).

Unity adaptations and changes (beyond V6) — team review recommended:
- [UNITY CHANGE] Head-on stand-offs only where two robots cannot pass (a Grid narrow lane, or a walkway narrower than two robot bodies). Elsewhere robots coming the other way keep right and pass; V6 had one robot lane per street.
- [UNITY CHANGE] A robot backed out of a lane with no way round reverses 10 m onto the street it came from, pulls over, and re-enters once the lane is empty (V6 left it stuck). Robots overtake a pulled-over, waiting robot when the walkway is wide enough.
- [UNITY CHANGE] `coord.js` crowd wait: after the 60 s maximum wait, the robot is not held again before the same crowded street (V6 re-issued the hold 0.25 s later, so the robot never moved).
- Planning with the Grid's status falls back to the robot's own knowledge if the shared status leaves no route (a street blocked on one sidewalk is passable on the other).
- No robot–person contact moves: backing off and pulling over are now collision-checked too.
- Known: crowd scenes produce many OBSERVE lines (two robots report different partial counts for the same street every second) — same sensor rule as V6; a held crowd-scene order is still held at 180 s; in people / crowd scenes ON delivers fewer than OFF (the Grid's waits; V6 counts these as "not a failure").

## 2026-12-02 — First-person Free Roam, 3D buildings, Sandbox / Console (user-directed 3D)
- Core: `PlayerWalker` (ghost first-person walker, collision with walkway edges, buildings and red zebras), `BuildingHeights`, `SandboxEvents`, `DeliveryManager.DispatchNow`, `Robot.FaultUntil`, `SimConfig.RandomEvents`; MapLoader reads text `levels` and OSM `height`.
- Unity: `CameraController` (first-person / overhead), `Buildings3D` + `STPVertexColor.shader`, `HumanFigures` (prefab swap point `Assets/Resources/Humans/`), `EntityRenderer` 3D models in first-person, `Hud` (top bar, Sandbox, Console, Controls guide), `Labels` (ZoomLod / minimap for perspective), `MapRenderer` (order-stable flat layers, ground plane, signal poles), `SimulationRunner` (player, light, keys, reset), `Editor/HumanPreview.cs`.
- Tests: headless section 18 (walker 10 min random walk: always on pedestrian ground, never in a building, never onto a red zebra, simulation identical with / without the walker; wall stop; heights 7–103 m; every Sandbox event starts and undoes; random events; manual dispatch) — ALL CHECKS PASSED, NUnit 9/9. Play mode: first-person view, W / arrows, wall stop, H guide (movement blocked), B / C panels, Tab Grid view (robots only), O overhead, ~110 FPS / 3.5k draw calls.
- Not verified by automation: mouse-look (synthetic mouse moves give no delta under a locked cursor; the same yaw / pitch code is driven by the arrow keys).

## 2026-12-02 — Phases 4, 5, 6 (complete simulation, visual quality)
Phase 4 — incidents and recovery [CONFIRMED headless]
- `Core/Sim/IncidentManager.cs` (port of V6 incidents / INC_CFG): stranded (offline, motor fault, stuck ≥ 12 s), physical interference (Suspected → corroborated by nearby robots ≥ 0.7 → Confirmed; "No person identified"), abnormal inactivity (25 s, legitimate reasons excluded). Grid blocks the segment, notifies the company (ACK 3 s, diagnose 5 s); stuck → remote reset; otherwise a recovery technician (`PeopleManager.SpawnTechnician`, 60–220 m away, 1.6 m/s on the pedestrian network) reaches the robot, works 12 s, leaves. Outcomes: A restored, B food compromised (replacement order, robot returns empty), C collected for maintenance (robot removed, order replaced / reassigned). Crew fallback after 90 s in operator mode.
- Sandbox events: + motor fault, interference (knock-over), converge (two test robots on a Grid lane). Disconnects stay until recovery (no timer).
Phase 5 — operator actions [CONFIRMED headless]
- `Core/Sim/OperatorActions.cs` + Console: Show (Grid view centred), Request observations (forced heartbeats + observe), Dispatch recovery, Notify / Escalate, Verify (only after resolution; refused with another faulty robot within 4 m), Flag. Remote manual control (1.2 m/s, safety stops for people, robots, obstacles, cars, red signals) allowed only for an abnormal stop with a live link and fresh telemetry.
Phase 6 — views and UI
- Protocol Grid (`Unity/GridView.cs`), V6 gridview.js style: square viewport between the panels (dark margins), muted map, segment status lines (clear / busy / congested / blocked, purple edge = 1-robot lane), robot disc in company colour, ring (white / teal instructed / red not complying / purple operator control / grey dashed no signal), heading arrow from the REPORTED heading (`RobotRecord.LastDir` → `RobotView.Dir`), registered route line, "✕ BLOCKED" tags, selection ring, legend with the privacy line. Vector meshes; icons and labels keep a constant screen size (never smaller than the robot). No people, no cars. The old Grid sprite dots in `EntityRenderer` are removed.
- Sandbox → Protocol Testing: runs any of the 9 scenes live in Unity (`ProtocolScene.Step`, same code as the headless runner), protocol ON or OFF, shows time, description, result and goal; Run again / Compare / Back to Free Roam.
- Incident popup under the top bar for each new Grid incident (Show / Open Console / Close; user-closed, never on a timer).
Placeholder buildings [ASSUMPTION]
- `Core/Map/PlaceholderBuildings.cs`: OSM land-use layer (`tools/osm/build_map.py` → `landuse.json`, 35 areas) filled with rectangular blocks by type (estate slabs 8–24 storeys, lilong rows 2–3, commercial 5–15, retail 2–3), aligned to each area, clear of street corridors + 1.5 m, buildings 1 m, businesses 3 m, then pruned against both walk networks (0.8 m). 89 blocks, 7–77 m. Drawn on the map and extruded in 3D (muted facade); colliders for the walker and technicians; never destinations; not counted as OSM data.
Robot scale [UNITY CHANGE]
- `SimConfig.RobotRadius` 0.38 m (V6 0.7): body ≈ 0.8 × 0.6 m, lid 0.6 m, flag 1.5 m (people 1.55–1.85 m, radius 0.3). Same radius for collider, avoidance and model. `Dims.RobotWidth` 0.76 m (V6 1.4) → walkways ≥ 1.16 m are robot-accessible (robot network 532 → 576 places). `SimConfig.RobotPersonSpace` 0.32 m keeps V6's distance from people; a dense crowd (≥ 4 people within 2.5 m, 2+ ahead) always counts as blocking.
Fixes: pedestrian wait clock was reset every tick while held by a robot body (give-way and detour rules never fired → a robot and a person waited 290 s at a zebra kerb, blocking a car); `TurnBack` at the very start of a leg plans from the previous leg; robot–person stand-off at walkway joints (robot turns back after 8 s); pedestrian sideways hops (`KeepSpot`, `Polyline.AtSmooth`).
Tests
- Headless: ALL CHECKS PASSED (136 checks) + NUnit 9/9. New: 19 Phase 4 (motor → C, interference, offline → A, stuck → remote reset, Protocol OFF), 20 operator, 21 a 20-min random-events session (no robot vanishes, robots never jump, people never > 1.5 m in one step, nobody in a building, ≥ 6 event types, incidents resolved within 10 min; e.g. 23 delivered, 13 incidents, 12 crews, people 91 km, robots 26 km), 22 placeholders, Protocol Grid heading = robot heading (16 robots, 0 mismatched, 360 turns).
- Unity compile clean; Play mode checked by hand: Grid view at three zooms, square layout beside the Sandbox / Console, crowd scene live (goal met), incident popup → Show focuses the robot.
Not done / known
- Not visually checked in first person: the new robot model size next to a person (checked in code and tests only).
- People still take steps up to ~1.05 m where walkway pieces of the network don't meet exactly (limit 1.5 m) — map-network geometry.
- No team play-test; interim human figures (designs not attached); Chinese map labels need a CJK font on machines without one.

## 2026-12-02 — UI/UX + quality-of-life (Parts 2–5)
- Part 1 (visual redesign): approved and applied the same day (next section).
- Grid full-map square fit + zoom/pan clamp (`Unity/CameraController.cs`); clickable robots + panel (`Unity/GridView.cs`); actions in `Core/Sim/OperatorActions.cs` (Request assistance → `IncidentManager.RequestAssistance`, kind `assist`; status; review route; hold/resume via `CityGridCoordinator`; escalate; history).
- Scenario viewpoint (`PlayerWalker.ViewPoint`, `ProtocolScenes.Focus`, `SimulationRunner`).
- Speeds centralised in `Core/SimConfig.cs` [UNITY CHANGE]; safety fixes in `RobotController`, `PedestrianController`, `Traffic` (car side-shift).
- Technician statuses + repair progress (`IncidentManager`, `Unity/EntityRenderer.cs`).
- Tests: headless ALL CHECKS PASSED, NUnit 9/9, Unity compile OK. Not checked in Play mode.

## 2026-12-02 — UI redesign (Part 1, approved)
- `Unity/Ui.cs` shared design system; `Unity/Hud.cs` and `Unity/GridView.cs` rebuilt on it (status pill + icon buttons, tabbed Sandbox / Console, restyled Grid legend + robot panel). Assets: `Assets/Resources/UI/` (Inter OFL, Tabler Icons MIT).
- Play-mode check at docked size, 1366×768, 1920×1080, 3840×2160; screenshots in `ui-redesign/`. Not visually checked: a technician repairing in first person (status / progress covered by headless checks).

## 2026-12-02 — Protocol Grid dark theme, visible recovery, Windows Garage junction, spawning, Protocol Tests
- Windows Garage junction (node 4475361259, West Nanjing Rd × Wujiang Rd at ~36°): zebra ends and corner walkways lay inside the other road's carriageway → deadlocks. `Core/Nav/WalkNetwork.cs` `AcuteSetback` moves a zebra back until both its ends clear every other carriageway (only 2 arms here + 0.5 m at node 64849276 change). `Core/Sim/Traffic.cs`: a car stopped with its nose on a zebra where someone waits for it backs up ≤ 3 m when the space behind is clear. Headless 25: people cross both ways (8 directions), robots cross, cars turn through, nobody stopped > 120 s (seeds 7 / 11 / 23 × 15 min). [UNITY CHANGE]
- Protocol Grid dark map (`Unity/GridView.cs`, `Unity/Ui.cs` dark theme set): own dark base map from the map pipeline, flat symbols, light labels; slide-out legend behind a "Legend" button (closed by default); technician markers (diamond, company-reported role) with route + status; incident halos (red waiting, cyan recovery). [UNITY CHANGE]
- Recovery (`Core/Sim/IncidentManager.cs`): free technician within 160 m reused, else spawned on a valid sidewalk 20–90 m away; operator-requested motor fault is repaired on the street (outcome A); `Resume` replans the robot's job route; technician walks to an exit (walkway spot near the map edge, 60–220 m) and is removed only there. [UNITY CHANGE]
- Sandbox: Robots tab company + 1–5 + "Add" (`DeliveryManager.AddRobots`: free restaurant bays, unique ids, optional order at once, limits reported); People tab 1–100 slider + "Add" (`PeopleManager.Add`); the "−10 people" button is gone (strictly additive).
- Protocol Tests (renamed from Tests / Protocol Testing): `ProtocolScene.Complete()` ends each scene once its sequence is done (2 s linger, 180 s cap), `Sequence()` / `Brief()` texts, result + log kept; start in Free Roam or Protocol Grid, switch views live (`SimulationRunner.SceneViewTo`) without restarting.
- Tests: headless ALL CHECKS PASSED + NUnit 9/9 (new: 23 recovery checks, 25 junction, 26 spawning, Protocol Tests end early — ON runs end at 42–159 s). Unity compile OK.

## 2026-12-02 — Road width, crosswalks, 750 people, streetlights, Restart Simulation
- Technicians: `SimConfig.TechnicianSpeedFactor` = 2 → `TechnicianSpeed` (3.1 m/s) used for spawning and crew movement. [UNITY CHANGE]
- Roads: `Core/Map/BuildingClearance.cs` `Widen` → every drivable carriageway ≥ 5.6 m car space + bike lanes (sidewalks ≥ 1.2 m before buildings; 7 segments capped, listed in `CityMap.WidthNotes`). `Core/Sim/Traffic.cs`: `SingleLane` (capped two-way pieces, one direction at a time), merge rule, `JunctionBusy`, oncoming rule, safe sideways shift, front-path check, safe entry spawns. `RobotController`: give way after `RobotYieldGiveUp`. [UNITY CHANGE]
- Crosswalks: `WalkNetwork.DuplicateCrossings` / `Suppressed` (160 → 137 zebras; same for people and robots). [UNITY CHANGE]
- People: `PeopleLimit` 750, `PeopleManager.Count / Room`, Sandbox People tab "n / 750" + blocking message; `Core/Sim/SpatialGrid.cs`; `WalkNetwork.Plan` early exit; `EntityRenderer` draw distance + set-based liveness; instanced figure materials. 1.7 ms/step at 750 people + 60 cars. [UNITY CHANGE]
- Streetlights + signal poles: `Core/Nav/StreetLights.cs` (rules in its header), cached on the map; `Unity/MapRenderer.cs` overhead markers + combined 3D meshes; signal poles on the kerb. [UNITY CHANGE]
- Settings: one "Restart Simulation" button with confirmation (Restart With Seed removed). [UNITY CHANGE]
- Tests: headless ALL CHECKS PASSED + NUnit 9/9 (new sections 27 people capacity, 28 restart; checks in 13/15/19). Unity compile OK; Play mode not checked.

## 2026-12-03 — Sidewalk capacity, 2,000 people, Free Roam cleanup, square map
- Sidewalks: `Core/SimConfig.cs` (`TwoPeopleWalkway` 1.55 m, `MixedWalkway` 2.84 m, `PassingCarSpace`), `Core/Map/BuildingClearance.cs` `Fit` (road → sidewalk → buildings, carriageway shift ≤ 1 m), `Core/Map/CityMap.cs` (`CarOffset`, `Kerb`, `SideW`, `CarLine`, `CarLateral`, `NoWalkSide`, `SidewalkNotes`); shifted kerbs adopted in `WalkNetwork`, `StreetLights`, `BikeLanes`, `PlaceholderBuildings`, `MapValidation`, `Unity/MapRenderer.cs`, `Unity/GridView.cs`. 144/146 road sides + 126/127 shared ways fit two people side by side. [UNITY CHANGE]
- Cars: `Core/Sim/Traffic.cs` chord heading, single-lane spawn rule, turn-following look-ahead, two-car standoff back-up (`Lead`, `YieldCar`). [UNITY CHANGE]
- People: `PeopleLimit` 2000; `Core/Sim/PeopleManager.cs` cell-based spread spawning (`CellSize` 40 m, `SpawnGap` 1.2 m); `Simulation.PedGridBuilds`; `IncidentManager.SendCrew` samples spots every 10 m. [UNITY CHANGE]
- Free Roam: `Unity/MapRenderer.cs` `ShowGroundMarkers` = false (business dots, restaurant squares); flat signal symbols overhead only. [UNITY CHANGE]
- Square map: `Core/Map/MapSquare.cs` (crop in `MapLoader.Load`, `square` flag for the source-count tests), `Unity/CameraController.cs` uses `CityMap.Square`; `PlayerWalker` starts on the street sidewalk nearest the square's centre. [UNITY CHANGE]
- Tests: headless ALL CHECKS PASSED, NUnit 9/9, Unity compile OK. Not checked in Play mode.

## 2026-12-03 — Collisions, lane discipline, Protocol Tests demonstrations [UNITY CHANGE]
- Movement: `PedestrianController` (no person-to-person blocking, passing hysteresis `PassUntil`, corner easing, robot wait counts towards detour), `IncidentManager` (technicians blocked only by robots), `RobotController.Home` (keep right, taper near joins, centre in Grid unit lanes), `Entities` (`PassUntil`, `HomeLat`).
- Demonstrations: `Core/Sim/ProtocolDemos.cs` (menu list, texts, removed list, fixed demo world), `ProtocolScenes.cs` (live `Stages` from real Grid events and arrivals, fixed person offsets for demos, report at 1 s), `PlayerWalker.Sight` (viewpoint line of sight), `SimulationRunner` (`Locked`, `EndDemo`, `DemoRecords`), `CameraController` (no WASD / pan when locked), `Hud` (list → explanation → Run → info panel → Replay / Back), `GridView` (square left of the demo panel).
- Checks: headless 29 and 30, ALL CHECKS PASSED; NUnit 9/9; Unity compile check 0 errors. Play mode not run here.

## 2026-12-03 (2) — Protocol Tests UI, exit cleanup, elevated camera, walking people, trees [UNITY CHANGE]
- `ProtocolScenes.cs`: `SceneState`, `Cancel()`, `Observe()` (elevated camera), `MainSeg`, people scene walkers (`Walker`, 12), give-way and rate-limited crowd stages. `ProtocolDemos.cs`: one-line `Short` / `Watch` / `Outcome`.
- `PeopleManager.SpawnPatrol` + `Pedestrian.Patrol` (fixed back-and-forth routes). `Nav/Greenery.cs` + `CityMap.Trees` + `Simulation` (build once per map) + `PlayerWalker` (trunk colliders).
- Unity: `Hud` (compact panel, Console with the Grid only), `SimulationRunner` (`EndDemo` idempotent, `Obs`, old runner deactivated on restart), `CameraController` (elevated camera, look limits), `GridView` (square right of the demo panel; viewport reset), `Trees3D.cs` (new), `MapRenderer` (trees + canopy discs).
- Checks: headless 30 and 31, ALL CHECKS PASSED; NUnit 9/9; Unity compile 0 errors. Play mode not run here.

## 2026-12-03 (3) — Request-only dispatch, pedestrian exits, 30 s tests, characters, buildings, greenery [UNITY CHANGE]
- Core: `IncidentManager` (`AutoDispatch` off, `CrewAuthorized`, no 90 s fallback), `OperatorActions.RequestAssistance` (duplicates refused), `PeopleManager` (exits, `Exit`, `SendOff`, `Replenish`, position-anchor `Stuck`), `PedestrianController` (stuck check after valid waits, WAITING: CAR), `Entities` (`Extra`, `Exiting`, progress anchor), `SandboxEvents` (event people walk off), `ProtocolDemos` / `ProtocolScenes` (30 s cap, demo completion, `Missing()` reason), `Nav/Greenery.Ground` + `CityMap.Grass` / `Flowers`.
- Unity: `GridView` (confirm card), `Hud` (time limit status, dispatch guidance), `AnimatedHumans.cs` + `HumanMotion` (new), `HumanFigures.CreateAnimated`, `EntityRenderer` (animated LOD), `Buildings3D` (rewritten styles), `Flowers3D.cs` (new), `MapRenderer` (grass / flower beds). Editor: `CharacterImport.cs` (new), `HumanPreview` (STP → Render Character Check / Street Views).
- Assets: `Assets/Resources/Characters/{Person,Walk,Run,Idle,Kick}.fbx` (from the supplied files).
- Checks: headless ALL CHECKS PASSED, NUnit 9/9, Unity compile 0 errors; rendered Play-mode images of characters and streets inspected. Interactive Play-mode walkthrough not done.

## 2026-12-03 (4) — Straightening, knockdown test, deadlock fixes, robot model, human variety [UNITY CHANGE]
- Core: `Map/Straighten.cs` (new), `MapLoader`, `CityMap.Straightened`; `Traffic` (`TurnedAway`, entry clearance, zebra / merge / `SafeToStep`); `PedestrianController` (`RobotEarly`, own-frame side choice, lateral-first passing, `Confront`); `IncidentManager` (instance timings for demos, `TipT`, `UprightT`); `RobotController.UprightS`; `Grid` `OutOfService`; `ProtocolScenes` / `ProtocolDemos` (`knockdown`).
- Unity: `RobotModels.cs` (new), `EntityRenderer` (FBX robot, roll animation, smooth person turning, kick age), `AnimatedHumans` (`LookFor`, shape + outfit meshes, hair / cap / skirt / bag parts, Kick), `HumanFigures` (heights and interim colours from the look), `Hud` (fleet bar). Editor: `RobotImport.cs` (new), `HumanPreview` (Render Variety Check).
- Assets: `Assets/Resources/Robots/DeliveryBot.fbx` (from the supplied delivery_bot.fbx).
- Headless: straighten checks, knockdown checks (stage order ≤ 30 s, visible fall, no movement while down, area marked, no re-plans, technician walked and left, history kept, no person labels), car stop < 180 s, pedestrian passing ≥ 70 %. `STP_LONG_ONLY`, `STP_PWAIT` diagnostics.
- Checks: headless ALL CHECKS PASSED, NUnit 9/9, Unity compile 0 errors; robot model / crowd from rendered images. Interactive Play-mode walkthrough not done.

## 2026-12-05 — Incident minimap, 40 / 40 capacity, bike-lane continuity, bicycles, fitted accessories [UNITY CHANGE]
- Core: `SimConfig` (bike settings, `MaxActiveOrders`, `MaxRobots`), `DeliveryManager` (capacity, `DispatchMany`, `LastWhy`), `Map/BikeLanes.cs` (continuation, `BikeTransition`, turn links), `MapValidation`, `Nav/StreetGraphs` (`Mode.Bike`), `Sim/Simulation` (`BikeGraph`, `FirstSliceSpec.Bikes`), `Sim/Traffic` (bicycles: routes, lane line, junction give-way, Sandbox `AddBikes`; car–bike following), `Sim/PedestrianController`, `Sim/Entities` (`KeepSpot` keeps the along part), `Sim/Motion`.
- Unity: `Labels.cs` (minimap incident markers, Locate / Unlocate), `Hud` (incident strip, capacity counts and buttons, Sandbox bicycles), `EntityRenderer` (bike sprite + 3D bicycle with pedalling rider), `MapRenderer` (lane-end transitions), `AnimatedHumans` (`Measure`, fitted parts, glasses, beards), `HumanFigures` (`Skin` public), `SimulationRunner` (empty `SceneId`), `Editor/HumanPreview` (street view 4: a bicycle).
- Headless: sections 32 (bicycles: size, speed, allowed streets, carriageway, lane share, red lights, no contact / overlap, routes complete, Sandbox add / limit) and 33 (40 orders, 40 robots, refusals with messages, reuse after deliveries); `STP_BIKEDIAG`, `STP_BIKETRACE`, `STP_NEW_ONLY` diagnostics.
- Checks: headless ALL CHECKS PASSED, NUnit 9/9, Unity compile 0 errors; crowd and bicycle views rendered and inspected. Minimap markers not seen live (background Play mode does not advance time).


## Original human design restored (2026-12-06)
- People (pedestrians, technicians, Grid operator) use the original low-poly block figure again (HumanFigures.Interim: leg 0.47h, torso 0.30h, head 0.13h, boxy limbs, sphere head); the realistic FBX characters (Resources/Characters) are kept on disk but no longer used for people.
- Kept from the variety work: per-person LookFor (height, build, skin/hair/clothes colours, hairstyle, trousers/jeans/shorts/skirt/dress, coat, sleeves, tights, mask, cap, glasses, beard, backpack/shoulder bag), now fitted to the block figure's dimensions (straps, bag on hip, skirt from the waist).
- New BlockWalker drives the walk from distance actually moved (stride from leg length and swing → no foot sliding; swing grows with speed; hip drops with leg angle so the stance foot stays down), plus kick and working poses. Bicycles, robots, navigation and Core simulation unchanged.
- Files: Assets/Scripts/Unity/HumanFigures.cs, EntityRenderer.cs (people only), AnimatedHumans.cs (Frustum internal), Editor/HumanPreview.cs. [CONFIRMED] Unity compiles; Character/Variety check renders inspected. [ASSUMPTION] Toe of the trailing foot can dip ≤5 cm below ground at full swing.


## Final release audit (2026-12-06)
- Full report: Unity_Migration/FINAL_AUDIT_2026-12-06.md. Verdict: ready with minor limitations.
- [CONFIRMED] macOS standalone build (Builds/ShanghaiTrustProtocol.app, 72 MB) launches and runs. Headless 249/249 and NUnit 9/9 pass. In the player, all 7 Protocol Tests met their goal (2 runs each, ≤ 24.9 s), and early exit left no state behind. Operator actions and the request → technician → repair cycle were tested by hand. 0 errors logged.
- Fixed: (1) memory leak of about 30 MB per Reset or Protocol Test start / exit (SimulationRunner.FreeOldAssets); (2) a stuck IMGUI tooltip that followed the mouse over every panel (Ui.Hover / DrawTooltip); (3) the scene build list was empty on disk.
- Added audit tools: STP → Build macOS Player (Editor/BuildPlayer.cs) and AuditProbe (player argument `-stpAudit <file>`; inactive otherwise).
- Performance on an M4, 1600×900 window: 2,000 people in first-person averaged 57–243 fps, with hitches up to 176 ms in one run; overhead and Grid views are faster. Open items: knockdown camera too far away, robot-panel buttons move as live text changes, incident notification overlaps the legend, Esc needed before Exit in a demo, Windows build untested.
- Follow-up (same day): fixed the knockdown camera (9 m, aimed at the knock), robot-panel buttons moving as text changed (fixed row heights), the incident notification overlapping the legend or robot panel, Exit needing Esc during a demo (the mouse now stays free; right-drag to look), and the obsolete `FindObjectOfType` warning. Headless 249/249; build 0 warnings; checked by hand in the player. Left: 2,000-people first-person hitches, label overlap, Windows build untested.

## Publishing prep (2026-12-06)
- No simulation change. Added the root `README.md`, `docs/SHARING.md` and `.gitattributes`; fixed the Unity `.gitignore` (root-level `/*.csproj` and `/*.sln` only, so `Headless/*.csproj` are tracked); `Builds/` is excluded from git, and players are distributed as a GitHub Release zip.
- WebGL: not buildable as-is (WebGL module not installed; `SimulationRunner` reads StreamingAssets with `File.ReadAllText`, which would need an async loader). The macOS arm64 player is the distribution format.

## Next
1. Swap in the team's human designs (prefabs in `Assets/Resources/Humans/`) and check them with STP → Preview Human Figures.
2. Team play-test of Phases 4–6 (Console flow, Protocol Grid, Protocol Testing tab) and a first-person look at robot vs person size.
