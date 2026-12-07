# Fictional district → West Nanjing Road (Shanghai): protocol transfer matrix

Audit date 2026-11-30, branch `v6-shanghai-migration`, backup `backups/v6-pre-migration-2026-11-30.tar.gz`.
Every row was traced to code. "Tested" means an automated check in `tests/run6.js` passed on the real map (test IDs given).
Labels: **[CODE]** source finding · **[TEST]** verified by a passing test · **[ASSUMPTION]** · **[GAP]** missing.

Statuses: Not transferred · Partially transferred · Transferred but not verified · Fully transferred and tested.

## How protocols are shared (one engine)

- One coordinator for both maps: `createCoordinator()` in `coord.js` (no map names). Fictional: `fleet.js` `loadLive()` builds it on `buildGraph()` (`graph.js`). Real: `realInit()` in `realmap.js` builds it on `REAL.G` (OSM robot graph, 58–70 narrow-lane units). [CODE][TEST D16 "shared"]
- Map-specific inputs only: graph nodes/edges/units, sidewalk geometry, scenes (`protest.js` `PT_TESTS[].sched` fictional vs `realtests.js` `RSCENE` real).
- The real world plugs into the shared incident / operator / delivery code through an adapter: in real mode `robots = REAL.robots`, `LW.coord = REAL.coord`, `LW.G = REAL.G`, `LW.incidents`, and real robots carry the fleet fields (`REAL_ROBOT()`). [CODE]
- Robot-local physics differ per map: fictional `fleetStep()` (`fleet.js`) / `updRobot()` (`index.html`); real `realRobotStep()` (`realmap.js`). They are the robots' own navigation, not protocol logic; the Grid instructions they obey (`hold`, `go`, `reroute`, `turn back`) are the same.

## Matrix

| # | Protocol | Purpose | Fictional original | Code (shared / fictional / real) | Depends on fictional geometry? | Change for Shanghai | Works on real map? | Test | Transfer status |
|---|---|---|---|---|---|---|---|---|---|
| 1 | Route registration | Every robot registers its route before moving | All fleet robots register on `LW.G` | `coord.js` `tick`, `plan`, `planCompany`; fict `fleet.js`; real `realCoord()` | No | Real robots send routes on `REAL.G` | Yes | D10, D12 | **Fully transferred and tested** |
| 2 | Conflict prediction + yielding | Predict two robots meeting in a 1-robot passage; one waits | Vendor-stall passage unit `P1`, pull-over pockets | `coord.js` `coordinateUnit`, `holdFor`; units from `graph.js` (fict) / `REAL.G.units` (70 real lanes ≥ 12 m) | Units yes (data), rule no | Units from real narrow lanes; pocket = spot beside the lane entrance (no mapped recesses) [ASSUMPTION] | Yes | D12 conflict head-on 173→0 s on a real lane with no detour (wait + time slot), D10, D16 | **Fully transferred and tested** (real scene moved to a no-detour lane so the wait/slot path runs; before, every real conflict was solved by a detour) |
| 3 | Head-on recovery / untangling | Back one robot out of a stand-off | Grid back-out to pocket (`fleet.js` stop-advance-freeze block) | fict `fleet.js` (~l.306), real `realRobotStep` head-on branch | No | Real: ON backs out after 4 s (whole queue), OFF 15 s stand-off | Yes | D12 head-on 30→4 s | **Fully transferred and tested** |
| 4 | Shared observations + dynamic rerouting | Robots report obstacles / crowds; Grid reroutes others | Van in passage, `ptVan` | `coord.js` `observe`, `rerouteCheck`; real sensing in `realRobotStep` (25 m) | No | Obstacles per OSM segment; side-aware (`realObstSide`) | Yes | D8, D12 reroutes 5, van reached 0 | **Fully transferred and tested** |
| 5 | Fairness between companies | Ledger so one company does not always yield | `fair` scene, ledger in `coord.js` | `coord.js` `ledger`, yield-cost in `coordinateUnit` | No | none (real lane scene `RSCENE.fair`) | Yes | D12 fairness waiting 342→5 s | **Fully transferred and tested** (guide marks fairness "partial": city weights not built) |
| 6 | Anti-hoarding time slots | No slot claims > claim window ahead | Claim window in coordinator | `coord.js` `claimWindow` (9 s ETA) | No | none | Rule active on real units | D17: 3 slots granted on the real no-detour lane, 0 beyond the window | **Fully transferred and tested** |
| 7 | Compliance monitoring | Detect robots that confirm but ignore instructions | `comply` scene, rogue robot | `coord.js` violation check (`ins.t0`, `ins.to0`), `onViolation` | No | none | Yes | D12 violations 1 (OFF 0); D17 0 false flags | **Fully transferred and tested** (bug fixed: robots that had followed a reroute were flagged later) |
| 8 | Lost contact + escalation | Last known position, block segment, escalate | `lost` scene | `operator.js` `gkBeat`/`gkLink`, `incidents.js`, `coord.js` `markBlocked` | No | Real heartbeats | Yes | D11, D12 detected 2 s, cleared 64 s | **Fully transferred and tested** |
| 9 | People-first safety | Robots never push people; crossings / ramps kept clear | Local yielding, crossing rule; keep-clear circles only in v5 scripted scenes | fict `fleetStep` crossing rule, `blockerAt`, `pedIntoRobot`; real `realRobotStep` blocker/step-aside, `REAL_CURB` ramp keep-clear | Keep-clear circles were scripted (v5 `SC` scenes in `index.html`) | Real: ramp keep-clear became a reusable rule at 58 ramps | Yes | D12 people 0/0 contacts; D14 no robot waits on a ramp; D15; D16 | **Fully transferred and tested** (v5 scripted circle demo not ported; the reusable ramp rule replaces it) |
| 10 | Privacy boundary | Grid never receives people, only counts | `gkSense` aggregates | `operator.js` `gkSense`; `REAL.coord.observe` crowd counts | No | none | Yes | C1 (fict), D16 | **Fully transferred and tested** |
| 11 | Crowd-aware sidewalk management | Slow, wait, reroute, hold dispatch near crowds | `crowd` scene (Wuding Rd) | `coord.js` crowd states, `network.js` `orderTry`/`routeHold`, real `realCrowd` | Scene only | Busiest real food street (`ptFood`) | Yes | D12 crowd waits 2; D17 order held → resumed | **Fully transferred and tested** |
| 12 | Stranded robot response | Detect unexpected stop, notify, protect, recover | `stranded` scene | `incidents.js` `strandCause`, `legitStop`, `blockAndNotify`, `companyStep`, `sendCrew` → real `realSpawnCrew` | No | Real crews walk the foot graph | Yes | D11, D12 detected 12 s | **Fully transferred and tested** |
| 13 | Physical interference response | Overturn detection, corroboration, recovery, replacement | `interfere` scene | `incidents.js` `knockOver`, `interferenceStep`, `incEvidence`; `REAL_EVT.interference` | No | none | Yes | D11, D12 corroborated 1 (OFF 0) | **Fully transferred and tested** |
| 14 | Operator oversight (limited information) | Operator sees only robot reports; acts through Grid | Protocol Grid operator panel + popup | `operator.js` (`GK`, `opTake`, `opDispatch`, `opVerify`, `opRequestObs`, `opFlag`, `opPanelHTML`) | No | [GAP] the real map's Protocol Grid did not render `opPanelHTML()` (incident cards); popup only | Yes | D11, D17 (panel present) | **Fully transferred and tested** (panel added to the real Protocol Grid) |
| 15 | Inspector reporting + accountability | A human report becomes a shared, timestamped record that blocks a segment | `PT_TESTS.report` (fictional scene, scripted report at 4 s) | `protest.js` `report` sched, `coord.js` `markBlocked` | Scene yes | [GAP] no `RSCENE.report`; Protocol Testing refused it on the real map | Yes | D17: record ON / hotline OFF, 4 vs 0 reroutes | **Fully transferred and tested** (`RSCENE.report`; the human report now comes through the operator, since the inspector role was retired) |
| 16 | Corner capacity (2 robots, one direction) | Avoid jams at corners | Only in `grid.js` (`cornerCap`), used by the legacy v5 engine path `GRID.tick` — not in the live city on either map | `grid.js` | — | — | No (also not live on fictional) | — | **Not transferred** (was never live in v6; documented, not built) |
| 17 | Rule-breach enforcement (forced stop, fine, suspension) | Penalty for entering keep-clear zones | Only in legacy v5 scripted scenes (`SC.surge`, `index.html`); unreachable from the v6 UI | `index.html` `SC` | Yes (scripted) | Needs a reusable rule (ramp zone breach → violation + penalty) | No | — | **Not transferred** (scripted-only, unreachable; documented as planned) |
| 18 | City priority weights | City-set weights for who yields | Planned only (`PT_TESTS.weights` status `plan`) | — | — | — | — | — | Not applicable (planned, never built) |

## Other behaviours and features found in the audit

| Item | Fictional | Real map | Status |
|---|---|---|---|
| Continuous restaurant deliveries + lifecycle | `network.js` (`LW.cycle`) | `realDepotNext`, `realDispatch`, `realArrive` (return to a different restaurant), `gkDock` | Fully transferred and tested (D8, D11, D16, C9 fict) |
| Random / forced events (10 types) | `events.js` `EVT` | `REAL_EVT` for place-based ones; others act on robots | Fully transferred and tested (D11: 20 min, every type) |
| Traffic signals + crossings | `city.js` junctions, `traffic.js` | `RSIG`, `REAL_SIG.allJunctions` (20 signalised junctions, 78 zebras) [ASSUMPTION: signals at every 3+ road junction] | Fully transferred and tested (D10, D15, D16) |
| Cars | `traffic.js` lanes | Directed OSM car graph, turn restrictions | Fully transferred and tested (D14, D16) |
| Pedestrians | `city.js` `updPedCity`, bike-lane detours | Foot graph, entry points, activity levels | Fully transferred and tested (D15). Bike-lane detours not transferred (OSM has no mapped bike lanes here) |
| Pedestrian types (wheelchair, elder, stroller, kid, worker) | `addNpc` kinds in scripted scenes | One adult type | **Partially transferred** (only scripted on fictional) |
| Recovery crews | Ghost line along the sidewalk | Walk the foot network, obey signals, reroute | Fully transferred and tested (D11, D14, D16) |
| Manual control | `opDrive` | `realOpDrive` (robot ground only) | Fully transferred and tested (D11) |
| Uncertainty levels (one robot / confirmed / conflicting / outdated / unknown) | `operator.js` `gkSeg` (C3) | Same functions, fed by `gkSense` from `realRobotStep` | Fully transferred and tested (D17) |
| Sandbox: deploy robots / people by clicking | `startPlacing`, `spotAt`, `deployPeople` | Count buttons + click-to-place (`realPlaceAt`) + the same random-event controls (`evRowsHTML`) | Fully transferred and tested (D13, D17) |
| Mini-map | `inspmode.js` HUD | `realMiniMap()` | Fully transferred (D14) |
| Inspector mode, tutorial, missions A–C | `inspmode.js`, `inspector.js` `MISSIONS` | none | Retired from the UI on 2026-11-25 (operator replaced the inspector); unreachable on both maps. Kept for reference only |
| v5 scripted scenarios (`SC`, campaign / sandbox modes in `index.html`) | unreachable legacy | none | Not transferred (legacy, unreachable) |
| Protocol Guide (`guide.js`) | examples cited fictional places | real-map wording; Protocol Testing shows `RTEXT` real-place descriptions | Done (D13 checks no fictional names in the active UI) |

## Changes made for the transfer (each documented separately)
| ID | Change | Files | Test |
|---|---|---|---|
| T1 | Operator incident panel (`opPanelHTML`) rendered in the real Protocol Grid | `liveui.js` | D13, D17 |
| T2 | Human reporting scene on real places (`RSCENE.report`, goal in `PT_GOAL_REAL`) | `realtests.js` | D17 |
| T3 | Sandbox click-to-place (`realPlaceAt`, 📍 row) and shared random-event controls (`evRowsHTML`) | `realmap.js`, `liveui.js` | D13, D17 |
| T4 | Conflict scene on a real lane with no reasonable detour (`realLanePair(true)`) so waits and time slots are exercised | `realmap.js`, `realtests.js` | D12, D17 |
| T5 | Compliance fix: no "kept its old route" flag once a robot was seen following the reroute | `coord.js` | D17 |
| T6 | Decision text: a detour that is shorter reads "N s shorter" instead of "+-N s" | `coord.js` | — |
| T7 | Real-place descriptions for every scene (`RTEXT`) | `realtests.js`, `protest.js` | D13 |
| P6 | Fictional district removed from the active UI: no map switch in Free Roam or Protocol Testing, guide / intro / event texts use real places; archived at `archive/v6-fictional-reference/` | `liveui.js`, `protest.js`, `guide.js`, `events.js` | D9, D13 |

## Fictional code that remains loaded (dormant)
The fictional engine is no longer reachable from the UI, but its modules are still loaded because the shared engine, the incident / operator code and the regression tests (A-, B-, C-, R-, AC-series) still use the same world object: `city.js`, `traffic.js`, `graph.js` `buildGraph`, `fleet.js` `fleetStep`, `inspmode.js`, `inspector.js` `MISSIONS`, the v5 `SC` scenes and the fictional branches in `index.html`. They are **not to be ported to Unity**. Deleting them from `prototype/v6/` requires moving those regression tests to the archive copy first (recommended follow-up).
