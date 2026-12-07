# Unity scene and code structure (Phase 1)

Project: `ShanghaiTrustProtocol/` (repo root, branch `unity-phase1`), Unity **6000.6.11f1** (the version Unity Hub is installing on this machine), 2D top-down, built-in render pipeline, no extra packages (only `com.unity.test-framework` + built-in modules imgui, jsonserialize, physics2d, ui, uielements).

## Folders
```
ShanghaiTrustProtocol/
  Assets/
    StreamingAssets/Map/        ← copies of data/osm/*.json (OSM-derived, ODbL); README says how to refresh
    Scripts/Core/   (STP.Core.asmdef, noEngineReferences = true: plain C#, testable headlessly)
      Json/Json.cs              minimal JSON reader
      Map/CityMap.cs            nodes, segments, buildings, businesses, turn restrictions, provenance (Mapped/Assumed/Derived)
      Map/MapLoader.cs          JSON → CityMap (V6 width rules)
      Map/BuildingClearance.cs  sidewalks clipped at mapped building footprints [Derived]
      Map/MapSlice.cs           first slice cut + projection helpers
      Nav/Polyline.cs           geometry helpers
      Nav/StreetGraphs.cs       car (directed, turn restrictions) / foot / robot street graphs
      Nav/WalkNetwork.cs        sidewalk-level network (walkways, corners, zebras) + route planner
      Sim/SimConfig.cs (Core/)  all parameters with [OSM]/[ASSUMPTION]/[V6] labels
      Sim/Simulation.cs         SimulationManager core: shared state, fixed step, seeded RNG
      Sim/Signals.cs            two-phase signals at mapped signal nodes
      Sim/Motion.cs             route following, obstacle look-ahead, crossing permission
      Sim/RobotController.cs    robot local navigation + safety
      Sim/PedestrianController.cs  pedestrian walking, passing, waiting, signals
      Sim/PeopleManager.cs      spawning + independent destinations (EntityManager role for people)
      Sim/DeliveryManager.cs    RestaurantManager + DeliveryManager (orders, lifecycle, return)
      Grid/CityGridCoordinator.cs  City Grid architecture (registration, heartbeats, observations, instructions, log, protocol modules)
      Grid/GridKnowledge.cs     operator knowledge = only robot reports
    Scripts/Unity/  (STP.Unity.asmdef)
      SimulationRunner.cs       MonoBehaviour: loads StreamingAssets, steps the Simulation, view mode; Bootstrap auto-creates it in an empty scene
      MapRenderer.cs            meshes from map data (roads, walkways, zebras, buildings, restaurants, signal heads)
      EntityRenderer.cs         robots / people / obstacles (Free Roam) or Grid knowledge only (Protocol Grid)
      CameraController.cs       orthographic 2D camera (fit, WASD, wheel, right-drag)
      Hud.cs                    IMGUI debug overlay
    Scripts/Editor/ (STP.Editor.asmdef)  SceneBuilder.cs → menu STP ▸ Create First Slice Scene
    Tests/EditMode/ (STP.Tests.EditMode.asmdef)  FirstSliceTests.cs
    Scenes/                     FirstSlice.unity is created by SceneBuilder (not hand-written YAML)
  Packages/manifest.json · ProjectSettings/ProjectVersion.txt · .gitignore (Library/, Temp/, Logs/, …)
```

## Runtime hierarchy (Play)
```
Main Camera (Camera, CameraController)        orthographic, z = −50, looks at +z
Simulation  (SimulationRunner, MapRenderer, EntityRenderer, Hud)
  Map/ Roads · Walkways · Zebras · Buildings · Restaurants · Signal <node> <arm> …
  <entity sprites, pooled>
```
World: 1 unit = 1 m, X = east, Y = north (map y is flipped once in `MapLoader`), z only for draw order.

## Dependencies (one direction only)
`STP.Unity` → `STP.Core`; `STP.Editor` → both; tests → `STP.Core`. Core never references UnityEngine (asmdef `noEngineReferences`, and test `Core_HasNoEngineReference`).

## Controls
Tab: Free Roam ↔ Protocol Grid view · Space: pause · 1 / 2 / 4: speed · WASD / arrows / right-drag: pan · wheel: zoom.

## Architecture decisions
- **Custom navigation, no Unity physics for movement.** Routes come from graphs built from OSM access rules; bodies move kinematically along walkways with sideways offsets (V6 model). Collisions (person ↔ robot, person ↔ person, agents ↔ obstacles) are custom distance checks that never let a step end inside another body. No Rigidbody, no NavMesh: they would lose the access rules and determinism. `physics2d` is kept for later picking colliders only.
- **Grid separate from robots.** Robots share a snapshot every tick (`RobotRoutes.Snap` → `Grid.Tick`), plus `Heartbeat / Observe / Ack / Adopt / LocalReplan`; they read their instruction with `Grid.Instruction(id)`. The coordinator is one 1:1 port of `coord.js` (no per-protocol modules).
- **Operator sees only Grid knowledge** (`GridKnowledge`), never `Simulation` entities. Free Roam draws the physical city.
- **One shared state** (`Simulation`) for all views; switching view never changes it.
