# First slice: acceptance test report

Date 2026-11-30. **The C# core was compiled and tested headlessly** with the .NET SDK (11.0.100, installed with Homebrew): the core sources are built as **.NET Standard 2.1 / C# 9** (what Unity 6 uses), and the **real EditMode test file** `Assets/Tests/EditMode/FirstSliceTests.cs` ran under NUnit with a one-line stand-in for `UnityEngine.Application.streamingAssetsPath`: **7 / 7 passed**. A second runner (`Headless/Runner`, 31 checks) prints the measured values: **ALL CHECKS PASSED** (log: `Unity_Migration/first-slice-headless-2026-11-30.txt`).
**Not yet verified:** the Unity layer (`Scripts/Unity`, `Scripts/Editor`) has not been compiled, and the scene has not been played — the Unity Editor 6000.6.11f1 is still downloading (~2.4 of 5.0 GB).

Legend: ✅ verified headlessly · ⏳ needs the Unity Editor.

| # | Requirement | Status | Measured (headless, seed 7, 12 people, 15 simulated minutes) |
|---|---|---|---|
| 1 | Unity project opens and runs | ⏳ | Project files for 6000.6.11f1; core compiles as .NET Standard 2.1 / C# 9 |
| 2 | Real map imports with correct proportions | ✅ | 199 nodes, 221 segments, 439 buildings, 217 businesses, 5 turn restrictions; lat/lon re-projection worst 0.007 m; segment lengths within 0.14 % of the converter |
| 3 | Street and intersection connections correct | ✅ | Slice 8 segments / 8 nodes / 35 buildings; mapped signal node with 4 arms; foot and robot street graphs 1 component each; pedestrian walk network 30 / 30 places reachable; one-way N. Maoming Rd never driven backwards; signalised zebra at the junction |
| 4 | One robot spawns from a mapped restaurant | ✅ | M-01 at Sproutworks (OSM 4428938792) |
| 5 | Robot navigates a real connected route | ✅ | 2 deliveries; routes along real streets incl. Wujiang Rd, N. Maoming Rd, West Nanjing Rd; robot walkways all ≥ 1.8 m |
| 6 | Pedestrians move independently on the pedestrian network | ✅ | 12 people, each with own destinations (completed trips per person 0–10) |
| 7 | Pedestrians naturally avoid the robot | ✅ | 0 person–robot overlaps; people passed (4 707 samples) or waited (16 827 samples); robot steps aside on sidewalks, corners and zebras |
| 8 | Buildings and obstacles block movement | ✅ | 0 walkway / corner / zebra sample points and 0 agent positions inside buildings; van test: robot stopped 1.41 m from the van, marked the walkway blocked, planned around it, reported OBSERVE to the Grid, still delivered |
| 9 | Traffic lights and pedestrian crossings work | ✅ (logic) ⏳ (visual) | 0 starts onto a signalised zebra without walk time; the robot crossed on the signal 2× |
| 10 | Robot completes a delivery and returns to a restaurant | ✅ | Assigned → Delivering → Returning → Available; returned to "TAIRYO Tepanaki 6etg 818" (a different restaurant); robot never removed |
| 11 | Stable during repeated runs | ✅ | Same seed → identical state; seeds 10–12 × 10 min without exceptions |
| 12 | Map data and navigation independent of rendering | ✅ | Core assembly references only `netstandard` (no UnityEngine); asmdef `noEngineReferences` |

## Fixes made while testing (behaviour, all in the core)
1. **Person ↔ person deadlock**: people now squeeze past another person after 3 s stuck (V6 rule), never past a robot (`PedestrianController`).
2. **Robot ↔ person deadlock**: a robot blocked > 6 s by a person who is waiting for it backs off along its walkway ("BACKING OFF: MAKING ROOM", V6 wording) (`RobotController`).
3. **Robot stepping aside on zebras / corners**, counting the room the person has on the other side (a 3 m zebra fits a 1.4 m robot and a person passing).
4. **Narrow building-lined streets**: where buildings leave < 0.8 m of sidewalk on a street people may use, people walk in a 0.8 m band along the building line, partly on the carriageway edge [ASSUMPTION, narrow-lane behaviour]; robots never use such a side (`MapSegment.PersonSide`). Without this, the West Nanjing Rd west arm was cut off for pedestrians.
5. Longest wait of any agent with a route fell from 860 s to 46 s (robot yielding to a person).

## How to run once Unity is installed (manual steps)
1. Unity Hub → Add project from disk → `ShanghaiTrustProtocol/` (open with 6000.6.11f1). First import generates `Library/` and the missing ProjectSettings.
2. If Unity asks about the input system: keep the **Input Manager (old)** or "Both" (the debug camera / HUD use `UnityEngine.Input`).
3. Menu **STP ▸ Create First Slice Scene**, then Play (pressing Play in any empty scene also works: `Bootstrap` creates the simulation).
4. Window ▸ General ▸ Test Runner ▸ EditMode ▸ Run All. Or from a terminal:
   `/Applications/Unity/Hub/Editor/6000.6.11f1/Unity.app/Contents/MacOS/Unity -batchmode -projectPath ShanghaiTrustProtocol -runTests -testPlatform EditMode -testResults Unity_Migration/first-slice-results.xml`
5. Record the results in this file (replace ⏳ with ✅ / ❌ and the measured numbers).

## Re-run the headless checks
```bash
sh ShanghaiTrustProtocol/Headless/run.sh
```
(The repository path contains a colon, which MSBuild and the .NET runtime cannot handle, so the script builds through a colon-free symlink in /tmp.)

## First open in Unity (2026-12-02)
- Project opened in 6000.6.11f1 from `~/Downloads/ShanghaiTrustProtocol/shanghai-trust-protocol-handoff/ShanghaiTrustProtocol` (folder moved; no colon in the path any more). Core, tests and test runner assemblies compiled in Unity.
- Compile error: `MapRenderer.cs(78)` CS0819 (two `var` declarators on one line) → split into two statements. Warning CS0618: `FindFirstObjectByType` deprecated in 6000.6 → `FindAnyObjectByType` (`SimulationRunner.cs`).
- Re-checked outside Unity: `Scripts/Unity` + `Scripts/Editor` compiled with the .NET SDK against Unity 6000.6.11f1's own UnityEngine module DLLs and the Unity-built `STP.Core.dll`: 0 errors (2 unused-field warnings). The same check reproduces the original CS0819, so it covers this class of error.
- Still to do in the Editor: Play the scene, run the EditMode tests, visual checks.

## Full imported map (2026-12-02) — what Unity now loads by default
Root cause of the "partial map": Phase 1 deliberately built only the first slice (`MapSlice.Cut`, 130 m around West Nanjing Rd × Taixing Rd). `SimulationRunner.FullMap` (default **on**) now uses `Simulation.CreateFullMap`: the whole imported map for every mode. `MapValidation` prints a report to the Console at Play and a summary line in the HUD (**V** shows the details).

Headless results (`Headless/run.sh`, section 13; also EditMode test `FullMap_LoadsEverything_AndValidates`):
- Bounds (source): lat 31.22627…31.23502, lon 121.45227…121.46169 · 897 × 974 m. Loaded geometry 1187 × 1351 m (streets that leave the box keep their mapped continuation).
- 221 street segments (198 with cars, 135 shared lanes / footpaths), 199 nodes (9 signals), 439 buildings, 217 businesses (103 robot restaurants) — all of the source.
- Pedestrian network: 307 walkway pieces, 352 corners, 156 crossings (614 places / 1630 edges); robot network 532 places / 1340 edges.
- Connectivity: car 6 / foot 5 / robot 4 parts vs source 6 / 5 / 5 (no connection lost); pedestrian walk network 5 parts, largest 98.7 % of places. The extra parts are in the source data (pieces that only connect outside the bounding box).
- 10 simulated minutes, 60 people + 3 robots: no exceptions, people walked 152 of 221 foot segments, deliveries completed, 0 positions inside buildings, 0 person–moving-robot overlaps (parked robots stand in the restaurant bay).
- Found and fixed on the full map: mapped shared alleys kept their full assumed width next to buildings (people walked inside footprints) → clipped at buildings (`BuildingClearance.FitShared`); corner connections cut building corners → bent round / narrowed (`WalkNetwork.CornerPath`, `CornerWidth`).

## Zoom and scale (2026-12-02)
Everything (roads, sidewalks, buildings, robots, people) is drawn in metres; zoom changes only the orthographic camera size, so all scale together. The earlier minimum on-screen size for robots/people was removed (it broke proportions when zoomed out). Wheel zoom keeps the point under the mouse; range 4 m to the whole map ×1.3. Unity scripts compile against the Unity 6000.6.11f1 DLLs with 0 errors; **not yet seen in Play mode**.

## Free Roam detail and bicycle lanes (2026-12-02)
See PROJECT_MEMORY.md (2026-12-02). Validation now reports bike lanes: 40 lanes on 4 streets, 3.26 km mapped from OSM tags + 0.82 km inferred continuations, 29 links (28 across junctions), 0 walkway overlaps, 0 lanes outside the carriageway, 0 samples of a person/robot inside a lane in 10 min. Verified in Play mode (Unity 6000.6.11f1): map, lanes, zebras, pedestrian signals with countdown, labels, minimap; no Console errors.

## Car traffic (2026-12-02)
Headless runner section 15 (10 simulated minutes, full map, 60 cars): all 11 checks pass — fleet near target with entries/exits, car roads only and right way, inside the carriageway (never in a bike lane or building), turn-restriction rule, 0 red-light runs, 0 overlaps with people/robots, no car stopped for good (longest 26 s), people and robots still deliver, 1.7 ms/step, first slice has no traffic. Seen in Unity Play mode: cars drive and turn in Free Roam and are not drawn in the Protocol Grid view.

## Remaining risks
- Play mode and rendering of the full map not yet seen in the Editor (performance with 60 people, visuals).
- Visual checks (signal colours, map drawing, Tab view switch) need the Editor.
