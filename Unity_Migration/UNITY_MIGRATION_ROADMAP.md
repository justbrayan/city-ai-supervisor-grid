# Unity migration roadmap

Reference implementation: `prototype/v6/` (West Nanjing Road only) + `tests/run6.js`. Each phase ends with acceptance tests ported from `run6.js`, so the Unity build is checked against the same behaviour, not re-designed.

| Phase | Deliverables | Depends on | Acceptance criteria |
|---|---|---|---|
| 0 · Decisions (team) | Unity version (LTS), 2D vs 2.5D top-down, render pipeline, C# test framework (Unity Test Framework, edit-mode), font with Chinese glyphs | — | Written decision in `PROJECT_MEMORY.md` |
| 1 · Map import | `CityMapManager`, `StreetNetwork` (structs, graphs, units, crossings, ramps, turn restrictions), editor import from `data/osm/*.json`; generated road / sidewalk / building meshes | 0 | Counts match `map-metadata.json` (199 nodes, 221 segments, 439 buildings, 217 businesses); graph components as listed; turn restriction enforced; projection round-trip < 0.1 m |
| 2 · Simulation core (headless) | `SimulationManager` fixed step 0.05 s + seeded RNG; `SimState`; robots, people, cars, signals ported from `realmap.js` | 1 | Edit-mode tests equivalent to D14, D15, D16 (networks, no overlaps, red lights, no random car stops, robots never on carriageways) |
| 3 · City Grid | `CityGridCoordinator` (1:1 port of `coord.js`), instructions / acks, `GridEvent` log | 2 | Equivalent of D10, D12 (all scenes: conflict, head-on, fairness, observe, compliance, lost, people, stranded, interference, crowd, reporting), D17 (anti-hoarding, 0 false flags) — same OFF/ON direction of results |
| 4 · Deliveries + incidents + recovery | `DeliveryManager`, `RestaurantRegistry`, `IncidentManager`, `RecoveryManager`, `EventManager` | 3 | Equivalent of D8, D11 (20 min session, every event type, no crash), C6–C9 lifecycle (robots never vanish, return to a different restaurant) |
| 5 · Operator | `GridKnowledge`, `OperatorController` (inspect, request observations, manual control, dispatch, notify, verify, flag) | 4 | Equivalent of C1–C5, D17 (operator sees robot reports only; uncertainty words; disconnected = last known, unknown condition) |
| 6 · Views + UI | Free Roam (Live Map), Protocol Grid (operator), Sandbox drawer (activity, traffic, spawn, dispatch, click-to-place, events), Protocol Testing tab, console, popups, guide | 5 | Team play-test checklist; every V6 control has a Unity equivalent (`UNITY_FEATURE_PARITY.md`) |
| 7 · Polish | Art, animation, audio, performance (target: 250 people + 60 cars + 30 robots at 60 fps) | 6 | Performance budget met; long session 40 min stable (C12 equivalent) |

Status (2026-12-02, headless checks; details `UNITY_IMPLEMENTATION_PROGRESS.md`): Phase 1 done; Phase 2 done except the player ghost (view feature, Phase 6); Phase 3 done for conflict, head-on, fairness, observe, compliance, lost (Grid-side detection), people, crowd, reporting + D10 / D17 — stranded and interference move to Phase 4 (they need incidents / recovery).

Rules during migration: keep `coord.js` semantics identical (port, then refactor only with tests green); never let the operator UI read `SimState` directly; keep the map pipeline (`build_map.py` → JSON) as the only source of geography.
