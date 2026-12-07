# Test baseline (behaviour the Unity build must preserve)

## How to run
`/System/Library/Frameworks/JavaScriptCore.framework/Versions/Current/Helpers/jsc tests/run6.js -- prototype/v6` (or `node tests/run6.js`). About 5 minutes. The harness concatenates the `<script>` modules, stubs the DOM and steps `update(0.05)` at a fixed 20 Hz; it also draws frames (`T.draw()`) to catch rendering exceptions. Headless tests do not check visuals.

## Result on 2026-11-30 (Shanghai-only application)
**ALL CHECKS PASSED** — 100 named checks plus the 4 inspector-mission checks. Log: `Unity_Migration/test-run-2026-11-30.txt`.

| Series | Count | What it covers | Map |
|---|---|---|---|
| Missions A–D (`check`) | 4 | Retired inspector assignments still complete (engine reference) | Fictional engine (dormant) |
| AC1–AC15 | 15 | Navigation, spawning, traffic rules of the original city | Fictional engine |
| R1–R30 | 31 | Whole-map deliveries ON/OFF, car rules, guide cards, Free Roam defaults, long Sandbox runs, crash regressions (audit bugs E1, E2) | Fictional engine |
| A1–A14.1 | 15 | Protocol Testing runner: identical starts, measured verdicts | Fictional engine |
| B1–B8 | 8 | Incident workflows | Fictional engine |
| C1–C15 | 15 | Operator limited information, uncertainty words, manual control, recovery stages, food outcome, lifecycle, 40-min session | Fictional engine |
| **D1–D17** | 17 | **West Nanjing Rd**: networks, signals, people, cars, lanes, incidents, operator, all Protocol Testing scenes, long session, single environment, parity, transfer checks | **Shanghai** |

The A/B/C/R/AC series exercise the shared engine through the dormant fictional world. Their Shanghai equivalents are D8–D17 (see `SHANGHAI_PROTOCOL_PARITY_TESTS.md`). Port the D series first.

## Key measured behaviour to preserve (Shanghai)

| Test | Expected behaviour | Measured |
|---|---|---|
| D8 | Robots / people / cars only on their own networks; van never driven into; Grid reroutes ON only | 0 violations; reroutes 1 ON vs 0 OFF; longest stop ON 18 s |
| D10 | Real narrow lanes are Grid units; signals respected | 58 units; head-on 2 s ON vs 15 s OFF; 0 late crossings |
| D11 | 20-min session, every event type; interference → crew → replacement; manual control; disconnected = last known | 45 deliveries, fleet ≤ 20, no error |
| D12 | Every Protocol Testing scene, OFF vs ON | conflict 173→0 s head-on; head-on 30→4 s; fairness waiting 1060→5 s; reroutes 5; lost detected 2 s; stranded 12 s; corroborated 1; violations 1; contacts 0/0 |
| D14 | Access rules, curb ramps, turn restrictions, crews walk | 0 violations; crew 126 m on footpaths |
| D15 | People pass robots, red crossings, spawning additive, no robot cap, traffic | 0 reversals, 0 overlaps, 0 red entries; 152 people kept |
| D16 | Cars stop only for a reason; robots never on carriageways; return to a different restaurant; one coordinator; parity | 0 / ~35 600 random stops; 0 off-path; all four parity checks true on both maps |
| D17 | Operator panel, uncertainty states, dispatch hold → resume, click-to-place, anti-hoarding, 0 false compliance flags, human reporting | all true |

## Performance
- No frame-rate instrumentation exists in V6. Headless: the full suite (which includes 15-, 20- and 40-minute simulated sessions) runs in ≈ 5 min on a Mac under JavaScriptCore.
- Typical live load: 120–250 people, 30–90 cars, up to ~24 automatic robots (no cap on manual deployment; 54 tested). Long sessions: 20 min (D11) and 40 min (C12) without errors or unbounded growth (incidents trimmed, Grid log capped at 300 lines).

## Known issues and limitations

### 1. Must fix before Unity migration
- None blocking in the simulation. Process items: **commit the v6 work** (still uncommitted on branch `v6-shanghai-migration`) and play-test the Shanghai-only web build on a real screen.

### 2. Can be addressed during Unity development
- **I-1** Fictional engine modules are still loaded (dormant) in `prototype/v6/`; do not port them (list in `FICTIONAL_TO_SHANGHAI_PROTOCOL_TRANSFER.md`).
- **I-2** A robot that turned back keeps to that physical sidewalk (now on its left) until its route ends.
- **I-3** At acute junctions the assumed sidewalk of a side street overlaps the main carriageway for ~14 m.
- **I-4** Coordinator ETA uses `DEF.speed = 80` px/s while real robots move at 66 px/s (2.2 m/s): ETAs and the 9 s claim window are ~20 % optimistic on the real map. Set the speed from robot config in Unity.
- **I-5** Fairness ledger is a soft weight (2 s per earlier yield); consider a stronger rule or a measured split test.
- **I-6** One pedestrian type on the real map (no wheelchair / elderly / stroller variants; these existed only in fictional scripted scenes).
- **I-7** Via-way turn restrictions approximated at a shared node; no amber-phase clearing logic for robots on ramps.
- **I-8** No dedicated "several robots at one intersection" scene.

### 3. Known limitations that do not prevent migration
- OSM data gaps (sidewalks, widths, crossings, signals, ramps, bike lanes are assumptions — `UNITY_MAP_DATA_SPEC.md` §6).
- Corner capacity, rule-breach fines, city priority weights: partial / planned, never live in v6.
- Protocol Testing places are chosen by code from the data (`ptCorridor`, `realLanePair`, `ptFood`); a new OSM export may move them.

## Issues found and fixed during this migration (documented separately)
See "Changes made for the transfer" (T1–T7, P6) in `FICTIONAL_TO_SHANGHAI_PROTOCOL_TRANSFER.md`. The fix with behavioural effect on protocols is T5 (false compliance flags on the real map; 4 false VIOLATION events in one fairness run before the fix, 0 after).
