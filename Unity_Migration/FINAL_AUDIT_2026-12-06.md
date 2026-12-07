# Final project audit — Unity (2026-12-06)

Machine: Mac16,12 (Apple M4), macOS, Unity 6000.6.11f1. Build: macOS standalone, `Builds/ShanghaiTrustProtocol.app` (72 MB).

**Method.** Four layers, and every result below names the layer it comes from:
- **H** — the headless suite (`Headless/Runner`). It runs the real Core simulation on the real map: 249 checks, 33 sections, plus NUnit 9/9.
- **P** — `AuditProbe`, which runs inside the **standalone player**. It drives the real runner and renderers, records frame times, memory and object counts, plays every Protocol Test twice, and exits early from each one.
- **M** — manual clicks and keys in the standalone player.
- **V** — renders I inspected visually (player screenshots; Editor check renders from the character-restore round).

Probe output is kept in the scratchpad only. The numbers are copied below.

## A. Overall status

**Ready with minor limitations.** The project builds, launches and runs as a standalone app. Every Protocol Test reaches its goal in the real player, within 30 s, and gives the same result when replayed. The full incident → request → technician → repair → resume cycle works, both in a demo and by hand in Sandbox play.

Two real bugs were found and fixed:
1. A memory leak on every restart.
2. A stuck tooltip.

The remaining limitations are presentation polish and 2,000-person frame hitches in first-person. None of them blocks a demonstration.

## B. Test results

### Project health and build

| Item | Result | Evidence |
|---|---|---|
| Scripts compile (Unity 6, player build) | PASS | Build: 0 errors, 0 warnings (the obsolete `FindObjectOfType` call was replaced) |
| Scene in build settings | PASS (fixed) | The build list on disk was **empty**. It now contains `Assets/Scenes/FirstSlice.unity`. |
| Missing scripts / references in the scene | PASS | Both scene script GUIDs resolve (SimulationRunner, CameraController). Everything else is built in code at runtime. |
| Runtime assets (Resources: robot FBX, shader, UI) in player | PASS (P, M) | Rendered correctly in the player; no pink materials. |
| Errors / exceptions during play | PASS (P, M) | 0 errors or exceptions over the whole probe run and 2 manual sessions (player logs). |
| Duplicate managers | PASS (P) | Exactly 1 SimulationRunner after every reset and every demo start or exit. |
| Coroutines / async / event listeners | PASS | The UI is IMGUI, with no event subscriptions. The only coroutines are the new probe and the asset-unload coroutine. |
| Memory across Reset / Protocol Test start / exit | **FAIL → FIXED** (P) | Before the fix: about +30 MB, +49 meshes and +36 materials per restart. After 25 restarts that reached 1,702 MB and 2,872 meshes. After the fix: 189 MB, 336 meshes and 171 materials, constant across 4 resets and 21 demo starts/exits. |
| Standalone build launches and loads the full map | PASS (P, M) | "Full map loaded: 201 segments, 376 buildings, 111 restaurants". Map validation OK. |
| UI, cameras, input, map in the player | PASS (M) | Free Roam, overhead, Protocol Grid, Sandbox, Console, guide, legend and minimap all work. |
| Windows build | NOT TESTED | No Windows machine available. |

### Map and environment (H unless noted)

| Item | Result |
|---|---|
| Full area loaded; square footprint at true scale; everything inside the square | PASS (201 segments / 376 buildings / 211 businesses / 183 nodes) |
| Same bounds for Free Roam and Grid; whole map visible at max zoom-out; no stretching | PASS (H for the shared rect; M: the Grid square showed the whole city) |
| Roads fit two cars side by side | PASS (74 drivable segments; 7 capped by mapped buildings) |
| Sidewalks fit two people side by side | PASS (270/273; the 3 narrow ones are listed with reasons) |
| Crosswalks: no duplicates, both ends joined, straight across, robots use the same zebras | PASS (119 zebras, 19 duplicates removed) |
| Windows Garage junction (re-tested) | PASS (59 pedestrian crossings, 24 robot crossings, 152 cars; longest stop 9 s over 3 seeds × 15 min) |
| Streetlights on kerbs, at every zebra approach, regular spacing | PASS (1406/1406 samples lit) |
| Bike lanes continuous | PASS (30 lanes; ends: 8 at the map edge, 4 where the mapped lane stops) |
| Trees / greenery off roads, walkways and zebras | PASS |
| Perimeter walls | PASS (V/M: none seen) |

### Entities (H; P/M where noted)

| Entity | Result | Key numbers |
|---|---|---|
| Pedestrians | PASS | Valid, spread-out spawns. ≥ 99 % kept moving at 2,000 (P). Nobody inside buildings. People leave at the map edge and are replaced (104/104). Longest stall 18 s. No person-to-person blocking. Walking speeds vary per person. |
| Delivery robots | PASS | No overlaps with people. Keep right on 95 % of wide-walkway samples. Deliveries complete. People pass robots wherever the walkway has room. |
| Cars | PASS | 0 off the carriageway, 0 red-light runs, longest stop 37 s. |
| Bicycles | PASS | 1.8 × 0.65 m vs cars 4.4 × 1.8 m. 1.12× car speed. 0 red-light runs, 0 contacts. 99.9 % in the lane where one exists. None stranded. |
| Recovery technicians | PASS | Median 3.10 m/s vs pedestrians 1.55 m/s. Reach the robot, repair it, leave. Dispatched only when the player asks (H, M). |

### Sandbox (H + M)

| Item | Result |
|---|---|
| People 1–2,000, additive, limit message | PASS (H: exactly 2,000, Room 0. M: the counter showed 80 / 2000.) |
| Robots 1–5 per action; 40 robots / 40 orders | PASS (M: added 5, 14 → 19 robots, new IDs listed. H: 40/40/40.) |
| Events on by default; each starts by hand; End all | PASS (M: every toggle on. H: every event type starts.) |
| Restart Simulation (confirmation, back to 0:00, nothing stale) | PASS (M: 0:00, 3 robots, 0 orders. P: 1 runner, no growth.) |
| Displayed counts match the real ones | PASS (M: the Sandbox counts matched the Grid console robot count, 19.) |

### Performance (P, standalone player, 1600×900 window, vSync off, two runs)

| People | First-person avg fps (p95 ms) | Overhead | Protocol Grid | People still moving |
|---|---|---|---|---|
| 60 | 1044 (1.5) | 2448 | 1864 | 100 % |
| 250 | 718 (2.5) | 1683 | 1806 | 99–100 % |
| 750 | 520 (3.2) | 964 | 1581 | 99–100 % |
| 1,000 | 392 / 160 (8.9 / 21) | 717 / 282 | 1486 / 441 | ≥ 98 % |
| 2,000 | 243 / **57** (16 / **45**) | 360 / 140 | 1025 / 326 | ≥ 99 % |

- Where a cell shows two figures (1,000 and 2,000 people), they come from the two runs.
- The simulation kept real time at every level: 6.0 s simulated in 6 s real.
- Memory stayed at 182–196 MB.
- Spawning 1,000 people took 157–239 ms.
- Headless simulation cost at 2,000 people: 4.5 ms per 50 ms step.
- **2,000 people in first-person: PARTIAL.** The average stays well above 50 fps, but the second run had 9 frames over 50 ms (worst 176 ms). The first run had none.
- People more than 160 m from the first-person camera are not drawn, but they are still simulated and still move. This is a render distance, not a freeze.
- An M4 is fast. Expect lower numbers on the presentation laptop.

### Protocol Grid and operator actions (M in the player)

| Item | Result |
|---|---|
| Square, dark theme, whole city at max zoom-out | PASS |
| Robot icons and heading arrows; selected robot highlighted | PASS |
| Legend opens and closes as a slide-out panel | PASS |
| Update status → "E-02 reported just now: to pickup." | PASS |
| Review route → "the current route is still the best the Grid knows." | PASS |
| Hold → "Hold sent…", robot pulls over · Resume → "Go-ahead sent." | PASS |
| Request assistance → confirmation → incident #1, "Request sent to Ele.me… Waiting for acknowledgement" | PASS |
| Escalate → "Escalated to Ele.me." · History list | PASS |
| Disconnected robot: last known position, "no signal, last report 59 s ago", "condition unknown" | PASS |
| Console Show → Grid centred on the incident | PASS |
| No technician without a request | PASS (H: 8 recommendations left waiting. M: "Recovery recommended: Show → Request assistance".) |
| Tooltips | **FAIL → FIXED**: the "What the symbols on the Grid mean" tooltip stuck to the mouse over every panel, including covering the robot-panel buttons. After the fix it shows only while hovering the Legend button (M). |
| Robot panel buttons stay put while you click | **PARTIAL → FIXED**: the Position, Status, Route and Instruction rows now reserve a fixed height, so the buttons stay put while the live text changes (M: identical layout 4 s apart). |

### Protocol Tests (P in the player: 2 runs + 1 early exit each; H: 3 runs each)

| Test | Result | End (sim s) |
|---|---|---|
| Narrow lane conflict | PASS — goal met, identical on replay | 16.0 |
| Head-on in a lane | PASS | 10.2 |
| Obstacle reported and shared | PASS | 9.8 |
| Instruction not followed | PASS | 8.3 |
| Robots among people (people keep walking) | PASS | 20.0 |
| Human report | PASS | 7.8 |
| Robot knockdown and human recovery | PASS: knocked over at 4.1 s, request scripted, technician arrived at 15.0 s, upright at 21.0 s, moving again, technician leaving | 24.9 |

- **Early exit, all 7 tests:** PASS. Each time: scene cleared, panel closed, controls unlocked, 1 runner, Console and Sandbox closed, no demo people left, and the next test started straight away.
- **Viewer locked during a demo:** PASS.
- **Exit button:** **PARTIAL → FIXED** (M). Before, the mouse was captured for looking around, so you had to press Esc first. During a demonstration the mouse now stays free, as it does with the other panels: click Exit or Replay directly, and hold the right mouse button to look around. In testing, the very first synthetic click after the window regained focus sometimes did not register. That is a test-harness effect; a real mouse was not tried.
- **Console only with the Protocol Grid:** PASS (H, code).
- **Removed from the menu (kept in the code and headless suite):** fair, crowd, lost. They don't reach their goals within 30 s.
- **Knockdown camera:** **PARTIAL → FIXED**. The camera now stands 9 m up, a few metres behind the knock point, and looks straight at it. The fall, the person and the walking technician are clearly visible (M). H: the robots stay in view in 95 of 101 samples (the test needs ≥ 90 %).

### Characters and visuals (V)

| Item | Result |
|---|---|
| Original block-figure humans restored, random accessories fitted, variety | PASS (character-restore round renders; seen again in the player) |
| Walking cycle driven by distance moved (no foot sliding), varied speeds | PASS (code + renders). The toe of the back foot can dip ≤ 5 cm into the ground at full stride (cosmetic). |
| Technicians distinct (orange vest, hard hat) | PASS |
| Robots smaller than humans; model sized from the simulation radius | PASS (the model length is scaled to 2 × radius; there are no physics colliders, because collisions are custom and use that radius) |
| Bicycles unchanged; Meituan yellow / Ele.me blue robots | PASS |
| No ground navigation markers in Free Roam | PASS (M) |

### UI / UX (M)

| Item | Result |
|---|---|
| Consistent style, panels open and close, shortcuts (Tab, B, C, H, Esc) | PASS |
| Overlaps | **FIXED** for the notification: it now starts to the right of the Legend button and the open legend, and moves to the bottom of the map when the robot panel leaves no room (M: legend, robot panel and notification all separate). Still PARTIAL: robot labels can overlap when robots are close together. |
| Other resolutions / fullscreen | NOT TESTED. Only a 1600×900 window was tried. |

## C. Remaining issues

Follow-up round (same day): items 2–6 of the first list are fixed and re-checked in the rebuilt player. Headless: 249/249.

| # | Issue | Severity | Blocks demo? | Recommendation |
|---|---|---|---|---|
| 1 | 2,000 people in first-person: occasional 50–175 ms hitches (one of two runs) | Minor | No | Present with ≤ 1,000 people, or use the overhead / Grid view at 2,000. |
| 2 | Robot labels can overlap when robots are close together | Cosmetic | No | — |
| 3 | Windows build and other resolutions untested | — | Unknown | Build on the presentation machine and try it once. |

## D. Changes made

**Files (follow-up round)**
- `Core/Sim/ProtocolScenes.cs`: knockdown observation point (`Hot` / `HotEnd`; camera 9 m up, aimed at the knock).
- `Unity/GridView.cs`: fixed-height rows in the robot panel; `LegendRight`; `FindAnyObjectByType`.
- `Unity/Hud.cs`: incident notification placed clear of the legend and the robot panel; demo hint text.
- `Unity/CameraController.cs`: the mouse stays free during a demonstration (right-drag to look).

**Files**
- `Assets/Scripts/Unity/SimulationRunner.cs`: after Reset or a Protocol Test start/exit, unload the old runner's orphaned meshes and materials (`FreeOldAssets`). This is the leak fix.
- `Assets/Scripts/Unity/Ui.cs`: tooltips come only from the control under the mouse in the current repaint (`Hover`, `DrawTooltip`), instead of the sticky `GUI.tooltip`. This is the tooltip fix.

**Settings**
- `ProjectSettings/EditorBuildSettings.asset`: `FirstSlice.unity` added to the build list. The list on disk had been empty.

**New audit tooling (inactive in normal play)**
- `Assets/Scripts/Editor/BuildPlayer.cs`: menu item STP → Build macOS Player. It writes a report to `Temp/STPBuild.txt` and builds to `../Builds/`.
- `Assets/Scripts/Unity/AuditProbe.cs`: runs only when the player is started with `-stpAudit <file>`.

**Output**
- `Builds/ShanghaiTrustProtocol.app`, the standalone build (73 MB, outside the Unity project).

## E. Recommendation

**Ready with minor limitations.** All core functions were run in the standalone build, and the clear bugs found (the restart leak, the stuck tooltip and the empty build list) are fixed and re-verified. The open items are presentation polish and very-high-population frame hitches. None of them stops a demonstration. Before presenting, run the build once on the presentation laptop at its screen resolution, with about 1,000 people.
