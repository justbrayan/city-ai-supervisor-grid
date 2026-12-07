# Real-map migration: West Nanjing Road (feature parity)

> 2026-11-30: migration complete. West Nanjing Rd is the only active map; the fictional district is archived (`archive/v6-fictional-reference/`). Current status and the Unity handoff live in `Unity_Migration/` (start with `UNITY_MIGRATION_READINESS.md`). The checklist below is kept as history.

Goal: run the whole v6 prototype on the real OpenStreetMap geography of West Nanjing Road, Jing'an District, with nothing lost.
This file is the checklist. It is updated after every increment. Status: ✅ works on the real map · 🟡 partly · ⬜ not yet (still fictional map only).

## Architecture (Unity-ready layers)

| Layer | Where | Notes |
|---|---|---|
| Geographic source | `data/osm/source/map.osm` | Never edited. |
| Import + coordinate conversion | `tools/osm/build_map.py` | Offline. Local tangent plane, metres, x east / y south. Lat/lon kept on every node. |
| Map data (engine-neutral) | `data/osm/*.json`, `shanghai-map.geojson` | Street, foot, robot and car graphs, buildings, businesses, gaps, assumptions. Importable into Unity as JSON. |
| Simulation bundle | `prototype/v6/realmap-data.js` | Generated copy of the same data for the browser (no XML parsing at runtime). |
| Simulation on the real map | `prototype/v6/realmap.js` | Entities, physical rules, signals, deliveries. Distances are metres × `REAL.PX` (30 px/m, same visual scale as the fictional city). |
| City Grid | `prototype/v6/coord.js` | **Unchanged**, pure logic. It receives the real robot graph (nodes / edges / units) instead of the fictional one. |
| Rendering + UI | `realDraw` (realmap.js), `liveui.js`, `index.html` | Separate from the rules. |

## Physical rules on the real map (current increment)

- **Sizes:** robot 0.7 m body and 2.2 m/s; people 0.3 m and 1.0–1.6 m/s; cars 4.4 × 1.8 m.
- **Widths:**
  - Sidewalk width: OSM has none, so it is an assumption by street class (3.5 m secondary … 2 m residential).
  - Carriageway width: lanes × 3.2 m, or by class.
  - Shared lanes (弄, service, living_street) have no separate sidewalk.
- **Networks:**
  - Robots use only the robot graph, on the right-hand assumed sidewalk, or the centre of shared lanes.
  - People use only the foot graph.
  - Cars use only the directed car graph (one-ways kept). A test checks every step.
- **Narrow passages:** 70 real narrow lanes (≥ 12 m) are coordination units, one robot direction at a time. Two robots cannot pass head-on in a narrow lane.
- **Traffic signals:** at the 12 mapped signal nodes there are two phases (east–west / north–south, 14 s green each).
  - Cars stop at the stop line.
  - Robots and people do not step onto the crossing on red.
- **People:**
  - They arrive continuously at 153 entry points (building entrances, metro and bus stops, streets leaving the area) and walk a real route to a destination, then leave.
  - Five activity levels: Low 60 · Normal 120 · Busy 180 · Lunch 240 · Evening 200. Each is scaled by time of day.
  - They step around robots and standing people when the sidewalk is ≥ 2.4 m wide. Otherwise they wait, and squeeze past after 6 s.
- **Robots and people:** robots never push through people. Robots pass people walking the same way on full sidewalks. After 20 s blocked by a standing crowd, a robot turns back.

## Feature parity checklist

| Feature | Real map | How it transfers / what is missing |
|---|---|---|
| Map geometry, streets, buildings, businesses | ✅ | From OSM. Sidewalk geometry is an assumption (not mapped). |
| Zoom, pan, fit, follow, ⌖ Me | ✅ | Same camera. Fit uses the real bounds. |
| Player / ghost (WASD, passes through everything) | ✅ | Same speed. Free anywhere inside the mapped area. |
| Live Map + Protocol Grid views, same state | ✅ | The Grid view shows only segments robots reported (20 s freshness) and never people. |
| Robot movement on the connected network | ✅ | No straight-line shortcuts: every step follows graph edges. |
| Robot ↔ robot / person / obstacle collision rules | ✅ | Follow, yield, stop before obstacles, head-on in lanes. |
| Traffic lights and crossing rules | 🟡 | Phases at mapped signal nodes for cars, robots and people. Not yet: turning movements, crossings at unsignalled junctions, curb-ramp keep-clear. |
| Cars on valid roads | ✅ | Directed car graph, car-following, stop lines. Not yet: lane changes, turn restrictions (exported, not applied). |
| Continuous pedestrian spawning + density levels | ✅ | Sandbox: activity level, +20 people near you. |
| Continuous deliveries from restaurants across the map | ✅ | Rotation over all 132 candidate depots; ≥ 25 s between dispatches from one place. |
| Robot lifecycle (assigned → collect → deliver → return to nearest → available → reuse) | ✅ | Bays hold 3. Robots waiting nearby are reused before new ones. |
| Route registration (Grid) | ✅ | Coordinator unchanged. |
| Shared observations + dynamic rerouting | ✅ | Obstacle and crowd reports, reroutes on real streets. |
| Conflict prediction + yielding | ✅ | On the 70 real narrow lanes; the robot waits beside the lane entrance. |
| Head-on recovery / untangling | ✅ | ON: the Grid backs one robot out after 4 s. OFF: a 15 s stand-off, then one company's robot gives up. |
| Crowd-Aware Sidewalk Management | ✅ | Slow-down, crowd waits, dispatch holds. |
| Fairness between companies | 🟡 | Coordinator ledger active on lanes. Not separately measured on the real map. |
| Anti-hoarding time slots | 🟡 | Coordinator claim window active. Not measured. |
| Privacy | ✅ | The Grid never receives people, only counts. |
| Compliance monitoring | ✅ | Rogue robots confirm Grid instructions but ignore them (event "Robot ignores Grid instructions"). The coordinator compares behaviour with the instruction. Measured in the real Compliance scene (flagged, then the company takes over). |
| Lost-contact handling + escalation | ✅ | Real robots send heartbeats. A disconnected robot stays at its last reported position (condition unknown) and becomes a stranded incident; the operator dispatches a crew. |
| Incident workflows (stranded, interference, food outcome, replacement) | ✅ | Increment 2 adapter: real robots expose the fleet-robot fields, and the shared state points at the real world. Real segments are blocked and reopened. Replacement orders use a new robot from the same restaurant. |
| Operator view, popup, manual control, recovery personnel | ✅ | The Protocol Grid view shows robots where they last reported, plus incidents and crews. The popup and dashboard are the same as on the fictional map. Manual control drives only on robot ground (sidewalk band, shared lanes, junction crossings), with safety stops. |
| Company notifications | ✅ | Same company acknowledgement / diagnosis / escalation flow. |
| Inspector reporting and accountability | n/a | The Inspector role was replaced by the operator (2026-11-25). Its accountability trail is the incident log, which works on the real map. |
| Sandbox: deploy robots / people, events | 🟡 | All random and triggered event types work on real places: crowd, congestion, van, robots converging on a lane, demand spike, disconnect, stuck, rogue, motor, interference. Dispatch from the restaurant nearest you; +20 people. Not yet: click-to-place. |
| Protocol Testing scenarios | ✅ | 🗺 Map choice in Protocol Testing; scenes in `realtests.js` at real places (a 弄 lane, a sidewalk corridor with a detour, the busiest food street), same runner / measurements, results per map, 150 s, fixed start clock (identical Without / With runs). All 10 runnable protocols pass with the protocol ON and fail OFF (test D12), except People-First, which passes in both modes on the real map: robots' own sensors keep everyone untouched; the Grid adds crowd waits. Inspector Reporting has no real scene (role retired). |
| AI decision console | ✅ | Same console; messages name the real streets. |
| Long-session stability | ✅ | Test D11: 20 minutes of every event type on the real map, fleet ≤ 24, no errors. Old incidents are trimmed. |

## Protocols that need map-specific adjustments

- **Conflict Prediction / Head-On:** the units come from real narrow lanes instead of the scripted stall passage. The "pocket" is a spot beside the lane entrance, because real lanes have no mapped recesses.
- **Shared observations:** sensor range is 25 m. Obstacles are reported per real OSM segment.
- **Traffic / People-First:** crossings are assumed at junctions, because OSM maps only 7 crossings and 12 signals.
- **Protocol Testing:** every scenario needs a real location and schedule.

## Next increments (in order)

1. ✅ Done (increment 2, 2026-11-29): adapter for incidents, Grid knowledge, operator tools, recovery, company notifications, lost contact.
2. ✅ Protocol Testing on real places (increments 3–4, 2026-11-30): all 10 runnable protocols.
3. Sandbox parity: click-to-place robots and people, and every event type.
4. Turning signals, curb-ramp keep-clear, applying turn restrictions.
5. ✅ The real map is the default (2026-11-30). Still open: click-to-place in Sandbox, turn restrictions, curb-ramp keep-clear, the mini-map on the real map, and a team play-test on a real screen.
