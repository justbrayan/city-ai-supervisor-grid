# Unity migration readiness

Date 2026-11-30 · branch `v6-shanghai-migration` (uncommitted) · backup `backups/v6-pre-migration-2026-11-30.tar.gz` · fictional reference `archive/v6-fictional-reference/`.

## Final assessment: **READY WITH LIMITATIONS**

Core systems run on West Nanjing Rd as the single active environment, every protocol that was live in the fictional district is transferred and tested there, and the full regression suite passes. Specific documented issues remain (below); none blocks starting Unity work, but two process items should be done first.

## What was done in this project
1. Audit of all V6 modules, features, protocols and data (`UNITY_SYSTEM_ARCHITECTURE.md`, `UNITY_FEATURE_PARITY.md`, `UNITY_MAP_DATA_SPEC.md`, `UNITY_ASSET_INVENTORY.md`).
2. Transfer matrix (`FICTIONAL_TO_SHANGHAI_PROTOCOL_TRANSFER.md`). Gaps found and closed: real Protocol Grid had no operator incident panel; no real scene for human reporting; real conflict scene never exercised waits / time slots; anti-hoarding and uncertainty levels untested on the real map; Sandbox lacked click-to-place and random-event controls; **a compliance bug** flagged robots that had followed a reroute.
3. Parity tests on Shanghai (`SHANGHAI_PROTOCOL_PARITY_TESTS.md`): 17 scenarios pass.
4. Fictional district removed from the active UI and archived; regression on the Shanghai-only app: **ALL CHECKS PASSED** (`UNITY_TEST_BASELINE.md`).

## A. Protocol transfer
- All fictional-district protocols identified: yes — 15 live protocols + 3 not live (corner capacity, rule-breach fines: legacy / scripted only; city weights: planned).
- Underlying rules transferred: yes — one coordinator (`coord.js` `createCoordinator`) for both maps; map-specific inputs only.
- Fully working on Shanghai (tested): route registration, conflict prediction + yielding, anti-hoarding, fairness, head-on recovery, shared observations + rerouting, compliance, lost contact, people-first, privacy, crowd-aware management (incl. dispatch hold → resume), stranded response, physical interference, operator oversight, human reporting.
- Incomplete: corner capacity, rule-breach fines (never live in v6), city priority weights (planned).

## B. Map readiness
- Street network connected: largest components 94.7 % (car), 96 % (foot / robot); 94.3 % of depot pairs routable.
- Buildings (439) and restaurants (112 food of 217 businesses; 132 candidate depots) ready, with OSM ids.
- Navigation permissions and dimensions consistent: D8, D14, D16 pass. Sidewalk widths, crossings, signals and ramps are **assumptions** (OSM gaps), documented.
- Supports all live protocols: yes (scenes at real places).

## C. Simulation readiness
- Robots and pedestrians: functioning (D14–D16).
- Continuous delivery lifecycle: working, robots return to a different restaurant and are reused (D11, D16).
- Traffic lights and crossings: working (D10, D15, D16).
- Incidents and recovery: working (D11, D14, D17).
- Stability: 20- and 40-minute sessions without errors (D11, C12).

## D. Unity readiness
- Data architecture reusable: yes — engine-neutral JSON from `tools/osm/build_map.py`, lat/lon + local metres, OSM ids kept.
- Simulation separated from rendering: mostly. `coord.js`, `graph.js`, `incidents.js`, `network.js`, GK in `operator.js` are pure; `realmap.js` mixes simulation and `realDraw` in one file (split during the port). The suite already runs headless.
- Assets organised: there are no art files; all visuals are procedural (`UNITY_ASSET_INVENTORY.md`).
- C# architecture specified: `UNITY_SYSTEM_ARCHITECTURE.md` §3, roadmap with acceptance tests per phase (`UNITY_MIGRATION_ROADMAP.md`).

## Before migration (do first)
1. **Commit** the v6 work on `v6-shanghai-migration` (nothing under `prototype/v6/`, `data/`, `tools/`, `tests/run6.js`, `Unity_Migration/`, `archive/` is committed).
2. Team play-test of the Shanghai-only web build on a real screen (headless tests do not check visuals); rebuild `dist/` for sharing.
3. Team decisions: Unity version / 2D vs 2.5D; whether to build corner capacity, fines and city weights.

## Risks
- Porting `coord.js` with subtle changes would silently change protocol outcomes → port 1:1 and keep the D-series as acceptance tests.
- Dormant fictional code in `prototype/v6/` could be ported by mistake → list in the transfer matrix; port from the D-series paths only.
- Real-map ETA speed mismatch (I-4) and soft fairness weight (I-5) change decisions slightly; fix with tests.
- Assumed geography (sidewalk widths, signals, ramps) could be mistaken for mapped data → keep the `[ASSUMPTION]` labels in the Unity config.
