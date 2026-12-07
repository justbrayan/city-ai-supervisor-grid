# Unity feature parity checklist

Every V6 feature the Unity build must recreate, with where it lives today and its status on West Nanjing Rd (the only active map). Status: ✅ implemented and tested · 🟡 partial · ⬜ planned / not built · ⛔ retired (not to port).

## A. City environment
| Feature | V6 implementation | Status |
|---|---|---|
| Real West Nanjing Rd geography (streets, buildings, businesses) | `data/osm/*.json` → `realmap-data.js` → `realInit` | ✅ D8, D14 |
| Fictional district | `city.js`, archived `archive/v6-fictional-reference/` | ⛔ removed from the active app |
| Roads, sidewalks (assumed widths), shared lanes, intersections | `REAL.segs`, `REAL_DIMS` | ✅ |
| Zebra crossings at junction arms (78), signals at 20 junctions | `REAL.xings`, `RSIG`, `REAL_SIG` | ✅ D15 |
| Curb ramps with keep-clear | `REAL_CURB`, `realOnRamp` | ✅ D14 |
| Turn restrictions, one-ways | `REAL.turns`, `realTurnOK`, car graph | ✅ D14 |
| Access: cars / people / robots on their own networks | car graph, `REAL.FG`, `REAL.G` | ✅ D8, D14, D16 |
| Bike lanes | OSM tags only | ⬜ not simulated |

## B. Entities and physics
| Feature | V6 implementation | Status |
|---|---|---|
| Robot movement on the robot graph, side of sidewalk, step-aside, obstacle stop, ramp waits, head-on | `realRobotStep`, `realPlace` | ✅ D14–D16 |
| Pedestrians: entry points, routes, activity levels, passing, waiting, detours, signals | `realSpawnWalker`, `realPedStep`, `RPED` | ✅ D15 |
| Cars: entries / exits, following, stop lines, zebra yield, traffic setting | `realSpawnCar`, `realCarStep`, `REAL_DIMS.cars` | ✅ D16 |
| Player (Free Roam ghost), speed setting | `player`, `SBX.pspeed` | ✅ D14 |
| Recovery personnel (walk foot graph, reroute, arrive, work, leave) | `realSpawnCrew`, `realCrewReroute/Arrive/Leave` | ✅ D11, D16 |
| Collision rules (no person inside a robot, no robot into a person, cars only on carriageways) | `realPedStep` wrapper, robot blocker logic | ✅ D15, D16 |
| Pedestrian types (wheelchair, elderly, stroller) | fictional scripted only | 🟡 one type on the real map |

## C. Delivery system
| Feature | V6 implementation | Status |
|---|---|---|
| Continuous orders from 132 candidate restaurants (rotation) | `realDepotNext`, `realDispatch` | ✅ D8, D11 |
| Company assignment (Meituan / Ele.me) | `realDispatch` | ✅ |
| Collect → deliver → return to a different eligible restaurant → available → reuse | `realArrive`, `gkDock`, `LIFE_TXT` | ✅ D16 |
| Statuses: Assigned, Delivering, Returning, Available, Waiting, Under maintenance | `network.js` `lifeLabel` | ✅ |
| Dispatch hold when every route is congested / blocked, resume | `realOrder` queue | ✅ D17 |
| Replacement order after damaged food | `realReplacement` | ✅ D11 |

## D. City AI Supervisor Grid
See `UNITY_PROTOCOL_SPEC.md`. Protocols 1–15 ✅ (tested on Shanghai); corner capacity 🟡, rule-breach fines 🟡, city priority weights ⬜.

## E. UI and modes
| Feature | V6 implementation | Status |
|---|---|---|
| Tabs: 🚶 Free Roam · 🧪 Protocol Testing (+ 📘 Protocol Guide drawer) | `index.html` `modeSeg` | ✅ C13 |
| Free Roam views: 🗺 Live Map / 🛰 Protocol Grid (same simulation) | `switchView`, `realDraw(grid)` | ✅ |
| Operator in the Protocol Grid: incident panel, history, "what the Grid knows", popup, manual control, recovery dispatch, notify, verify, flag, request observations | `operator.js` | ✅ D11, D17 |
| Sandbox Settings (expandable under the map): deliveries, traffic, activity level, spawn people, dispatch robots (company), click-to-place, interference, van / crowd events, random events with per-event toggle + trigger | `liveui.js` real panel, `evRowsHTML`, `realPlaceAt` | ✅ D13, D17 |
| Protocol Testing: choose protocol, Without / With, run, compare measured results, decision history | `protest.js`, `realtests.js` | ✅ D12 |
| Robot inspection popup | `realPopupInfo`, `opPopupBody` | ✅ |
| Incident alerts, AI decision console | `gridview.js`, `renderAlerts` | ✅ |
| Zoom / pan / fit / follow / ⌖ Me, mini-map (Live Map) | camera in `index.html`, `realMiniMap` | ✅ D14 |
| Welcome dialog, per-mode intros, Protocol Guide | `index.html`, `INTRO`, `guide.js` | ✅ (texts use real places) |
| Inspector mode, tutorial, missions A–D | `inspmode.js`, `inspector.js` | ⛔ retired 2026-11-25 |
| OSM attribution in the footer | `index.html` | ✅ D9 |
