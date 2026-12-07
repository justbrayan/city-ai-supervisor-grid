# V6 system architecture and recommended Unity (C#) architecture

Reference implementation: `prototype/v6/` (plain `<script>` modules sharing one global scope, one `<canvas>`, no external libraries, no build step, no network, no storage except optional `localStorage` flags for "don't show again" intros).
Labels: **[CODE]** what the code does today · **[REC]** recommendation for Unity.

## 1. Existing V6 modules (load order from `index.html`)

| File | Lines | Role | Kind |
|---|---|---|---|
| `grid.js` | 169 | Legacy City Grid core (corner capacity, claim window minutes, keep-clear) used only by the old v5 engine path `GRID.tick`; also provides `GRID.emit/events` (the decision log every module writes to) | Pure logic + event log |
| `graph.js` | 159 | Street graph builder for the fictional city (`buildGraph`), `graphPath` (Dijkstra / A*-style shortest path), `graphNearestXY` | Pure logic (graphPath is map-neutral) |
| `coord.js` | 427 | **City AI Supervisor Grid** `createCoordinator()`: route registration, conflict prediction on 1-robot units, yield / reroute choice, fairness ledger, anti-hoarding claim window, shared observations + rerouting, segment states (blocked / congested), lost contact, compliance, crowd waits, escalation. No DOM, no map names | **Pure logic — port first** |
| `city.js` | 329 | Fictional district geometry, fictional pedestrians (`updPedCity`) | Fictional only (archived) |
| `traffic.js` | 91 | Fictional cars | Fictional only |
| `fleet.js` | 518 | Fictional fleet robots (`fleetStep`), world loader `loadLive`, coordinator client (`fleetPre/fleetPost`, robot snapshots) | Fictional robot physics + shared client glue |
| `events.js` | 102 | Random / forced events (`EVT`, `EV`, `fireEvent`, `openIncident`) | Shared logic |
| `inspector.js` | 376 | Robot inspection panel / popup, sensor view, retired inspector missions (`MISSIONS`) | UI (+ retired) |
| `incidents.js` | 316 | Stranded-robot and physical-interference workflows (`strandCause`, `legitStop`, `blockAndNotify`, `companyStep`, `sendCrew`, `knockOver`, `interferenceStep`, `incEvidence`), food outcome + replacement | **Shared protocol logic** |
| `inspmode.js` | 278 | Retired inspector tutorial / shift HUD, fictional mini-map | Retired (unreachable) |
| `protest.js` | 245 | Protocol Testing runner: OFF/ON from identical conditions, measurements (`PT_METRICS`), goals (`PT_GOAL`), results | Shared runner + UI |
| `network.js` | 147 | Continuous delivery network: orders, robot lifecycle labels (`LIFE_TXT`, `lifeLabel`), dispatch holds (`routeHold`, `orderTry`) | Shared logic |
| `realmap-data.js` | (generated) | Bundle of the OSM-derived map (`REAL.D`): segments, nodes, buildings, businesses, depots, entry points, turn restrictions | Data |
| `realmap.js` | ~760 | **West Nanjing Rd world**: graphs, robots (`realRobotStep`), pedestrians (`realPedStep`), cars (`realCarStep`), signals (`RSIG`, `realSigStop`), curb ramps (`REAL_CURB`), deliveries (`realDispatch`, `realArrive`), crews (`realSpawnCrew`), events (`REAL_EVT`), Sandbox helpers (`realPlaceAt`, `realSpawnMany`), drawing (`realDraw`, `realMiniMap`) | Simulation + rendering (to split) |
| `realtests.js` | ~80 | Protocol Testing scenes at real places (`RSCENE`, `RTEXT`, `PT_GOAL_REAL`, `ptCorridor`, `ptFood`) | Scenario data |
| `operator.js` | 436 | Operator = Grid Knowledge (`GK`, `gkBeat`, `gkSense`, `gkSeg`, `gkLink`) + operator actions (`opTake`, `opDrive`, `opDispatch`, `opNotify`, `opVerify`, `opFlag`, `opRequestObs`) + operator panel | Shared logic + UI |
| `gridview.js` | 165 | Protocol Grid drawing, Live Map overlays, AI decision console | Rendering / UI |
| `liveui.js` | ~300 | Modes, Sandbox panel (`renderLivePanel`, `evRowsHTML`), clicks, intros | UI |
| `guide.js` | 150 | Protocol Guide drawer (each card lists the functions that implement it; checked by tests) | UI content |
| `index.html` | ~975 | Engine core: main loop (`loop` → `update(dt)` → `draw()`), camera, input, shared helpers (`blockerAt`, `isHuman`, `pedIntoRobot`), plus legacy v5 scenario engine (`SC`, campaign / sandbox) that is unreachable in v6 | Engine + UI + legacy |

### Loop and timers [CODE]
- `requestAnimationFrame(loop)`; `dt = min(0.05 s, frame time)`; `update(dt)` runs `speed` times per frame (1× / 2×). In real mode `update` → `realTick(dt)` (robots, people, cars, signals, crews, deliveries, events, coordinator tick, operator knowledge).
- UI text refresh every 0.3 s (`renderTop/renderSide/liveTickUI`); interactive controls are never rebuilt on a timer (bug #2 rule).
- Headless: `tests/run6.js` stubs the DOM and calls `T.update(0.05)` directly (20 Hz fixed step). **The simulation is deterministic given the seed and a fixed step** — keep this in Unity (fixed timestep, own RNG).

### Dependency map

```
                 realmap-data.js (OSM bundle)        tools/osm/build_map.py → data/osm/*.json
                          │
                          ▼
   ┌──────────── realmap.js (world: graphs, entities, physics, signals, deliveries, crews) ────────────┐
   │      │ snapshots (robots only)          ▲ instructions (hold / go / reroute / turn back)        │
   │      ▼                                  │                                                        │
   │   coord.js  createCoordinator()  ── GRID.emit log (grid.js) ──► gridview.js console              │
   │      │ segment status, violations, escalations                                                  │
   │      ▼                                                                                          │
   │   incidents.js (stranded / interference)  ◄── events.js / REAL_EVT (random & forced events)    │
   │   network.js (orders, lifecycle, dispatch holds)                                                │
   │   operator.js  GK (what robots reported) ──► operator panel / popup (operator actions)          │
   └──────────────► protest.js + realtests.js (Protocol Testing: same world, scripted schedule) ─────┘
   UI: liveui.js, inspector.js (popups), guide.js, index.html (loop, camera, input)
```

Pure, renderer-independent logic: `coord.js`, `graph.js` (`graphPath`), `grid.js` (log), most of `incidents.js`, `network.js`, the GK part of `operator.js`, the step functions in `realmap.js`.
Rendering / UI only: `gridview.js`, `liveui.js`, `guide.js`, `realDraw`/`realMiniMap` in `realmap.js`, panel HTML in `operator.js`/`protest.js`, `index.html` draw/camera.

## 2. Data structures [CODE]

- **Robot (real)** — `REAL_ROBOT()`/`realDispatch`: `id, label ("M-03"), co ('M'|'E'), coName, col, depot, depotName, storeCode, life ('assigned'|'delivering'|'returning'|'available'|'waiting'|'maintenance'), route [{e, from, to}], ri, s (m·PX along segment), side, lat, x, y, hx, hy, base/speed (2.2 m/s), stillT, blockT, headOnT, hold, conn, fault ('stuck'|'motor'|'tipped'), rogue, known{}, ov [status text, colour], order, dest, destName, cargo`.
- **Person** — `{kind:'ped', route, ri, e, fwd, s, side, jit/jt (lateral), v (1.0–1.6 m/s), r (0.3 m), stay, waitT, detourT, crewFor?, atRobot?, leaving?}`.
- **Car** — `{e, fwd, s, x, y, hx, hy, v, col, waitWhy}`, 4.4 × 1.8 m.
- **Coordinator robot snapshot** (only input the Grid gets): id, company, position, route, edge, progress, speed, status flags (`stopped`, `blocking`, `headOn`, `atHold`, `conn`), destination — never people.
- **Instruction** — `ins = {cmd: 'hold'|'go'|'reroute', unit, hold{x,y}, holdLabel, route, from, t, t0, to0, acked, followed, fairFor}`.
- **Segment state (Grid)** — `seg[e] = {blocked, blockedT, src, crowd, congested…}`; operator view `GK.seg[e] = {t, reps:[{id,t,blocked,clear,n}]}` → `gkSeg()` = recent / outdated / unknown, one robot / confirmed by N / conflicting.
- **Incident** — `LW.incidents[]`: `{id, kind, robot, stage, flow, grid, company{ack,…}, crewSt, crewLeft, outcome, replacement, log[]}`.

## 3. Recommended Unity architecture [REC]

Principle: **simulation core is plain C# (no MonoBehaviour), driven by a fixed-step `SimulationManager`; Unity scenes only render and collect input.** This mirrors V6 (headless tests already prove the core runs without a renderer) and lets the C# core keep a headless test suite.

| Component | Responsibility | Ported from |
|---|---|---|
| `SimulationManager` (MonoBehaviour) | Fixed timestep (0.05 s), speed multiplier, pause, seeded `System.Random`, owns `SimState` | `index.html` `loop/update`, `realTick` |
| `SimState` (plain C#) | All entities and world state; single source of truth for every mode | `REAL.*`, `LW` |
| `CityMapManager` | Loads map JSON (no scene dependency); builds `StreetNetwork` | `realInit`, `realmap-data.js`, `data/osm/*.json` |
| `StreetNetwork` | Segments, nodes, car / foot / robot graphs, units, crossings, ramps, turn restrictions, `Path()` | `REAL.segs`, `REAL.G`, `REAL.FG`, `graphPath`, `realTurnOK` |
| `SignalController` | Two-phase signals per junction (`RSIG`), `IsStop(seg, node)` | `realSigGroup/realGreen/realSigStop` |
| `RobotAgent` (plain C#) + `RobotView` (MonoBehaviour) | Robot physics and local safety (follow, yield, step aside, obstacle stop, curb-ramp wait, head-on), executing Grid instructions | `realRobotStep`, `realPlace`, `realReplanFromHere` |
| `PedestrianAgent` + `PedestrianView` | Walk foot graph, pass/wait, never into robots, signals | `realPedStep/realPedStep0`, `realSpawnWalker` |
| `VehicleAgent` + `VehicleView` | Car following, stop lines, zebra yield, exits / entries | `realCarStep`, `realSpawnCar` |
| `CityGridCoordinator` | Port of `createCoordinator` 1:1 (same rules, same constants in a config asset) | `coord.js` |
| `GridKnowledge` | What the operator can know (telemetry, sensor reports, freshness, confidence) | `operator.js` `GK*` |
| `IncidentManager` | Stranded / interference / lost-contact incidents, company steps, escalation | `incidents.js`, `events.js` `openIncident` |
| `RecoveryManager` | Crew spawn, walk, reroute, arrive, work, leave | `realSpawnCrew`, `realCrewReroute/Arrive/Leave` |
| `DeliveryManager` + `RestaurantRegistry` | Orders, dispatch rotation, lifecycle, return to a different restaurant, dispatch holds | `network.js`, `realDispatch/realArrive/realOrder/realDepotNext`, `gkDock` |
| `EventManager` | Random / forced events, rates, caps | `events.js`, `REAL_EVT` |
| `OperatorController` | Operator actions (inspect, request observations, manual control, dispatch, notify, verify, flag) — reads `GridKnowledge` only | `operator.js` `op*` |
| `ProtocolTestRunner` | Scenes (`RSCENE`), identical OFF/ON starts, metrics, goals | `protest.js`, `realtests.js` |
| `SandboxController` | Spawn / dispatch / click-to-place / traffic / activity / events | `liveui.js` real panel, `realPlaceAt` |
| `UIManager` (+ views) | Free Roam (Live Map), Protocol Grid (operator), Sandbox drawer, Protocol Testing tab, console, popups, guide | `liveui.js`, `gridview.js`, `inspector.js`, `guide.js` |

### Communication [REC]
- Robots → Grid: once per tick `RobotAgent.Snapshot()` (robots only) → `CityGridCoordinator.Tick(snapshots)`; sensor reports `Observe(robotId, {crowd counts, blocked, clear})` at 1 Hz.
- Grid → robots: `Instruction` objects in a per-robot inbox (`hold`, `go`, `reroute`, `turn back`); robots `Ack()`; the coordinator checks compliance from later snapshots. Rogue robots ack but ignore (scenario flag).
- Grid → log: `GridEvent {tag, text, robotId, meta}` stream → console UI, incident manager, tests.
- Operator: `OperatorController` reads only `GridKnowledge` (never `SimState` entities). Free Roam views read `SimState` directly.
- All modes share one `SimState`; switching Live Map ↔ Protocol Grid only switches the view (as in V6). Protocol Testing reloads `SimState` from the scene seed.
- Map data is loaded by `CityMapManager` from JSON at startup, before any scene object exists; views are generated from that data.

### What should and should not use Unity physics [REC]
- **Custom (keep V6 logic):** routing (graph paths), lane/sidewalk placement along segments, right-of-way, signals, yielding, head-on logic, pedestrian passing, curb-ramp waits, Grid coordination. These are rule-based and must stay deterministic and testable.
- **Unity physics optional:** trigger colliders for click picking / selection and camera raycasts; visual-only effects (robot tipping animation). No Rigidbody is needed for robots, people or cars; their motion is kinematic along the network.
- **Renderer-independent:** everything in the table above except `*View` and `UIManager`.
- **Do not use NavMesh for robots/people/cars:** access rules (robots only on the robot graph, cars on the directed car graph with turn restrictions, people on the foot graph) are graph-based; NavMesh would lose them.
