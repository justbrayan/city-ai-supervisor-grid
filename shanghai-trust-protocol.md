# shanghai-trust-protocol.md — Project Handoff

**Project:** Shared Sidewalk Grid 共享人行道协调网格 (working name; the team also used "Shared Awe Coordination Protocol / Awe Supervisor Grid" — final name **undecided**)
**Course:** NYU Shanghai — *Design Thinking: Designing for Trust in Autonomous Futures* (Prof. Helena H. Rong)
**Team:** NYU Shanghai student team (four members; names omitted in the public copy)
**Handoff date:** 2026-11-19 · **Current build:** v5.1 (single-file HTML/JS canvas) · **Next planned build:** v6 (blueprint only — **do not build until the team says "start v6"**)

> Legend used throughout: **[CONFIRMED]** = stated by the team or implemented in code. **[ASSUMPTION]** = Claude's inference or a design choice Claude made that the team has not explicitly approved. **[UNDECIDED]** = open.

---

## 0. Quick start for the next agent

1. Unzip the bundle. The current source of truth is **`prototype/v5.1/index.html`** (one self-contained file, no dependencies, no build step). Open it in a browser.
2. Read §2 (what exists), §4.4 (do-not-change list), §5 (roadmap).
3. Headless test harness: `node tests/run51.js` (and `node tests/run5b.js`) — stubs the DOM and plays every level/scenario to completion. Point the path inside the script at your copy of the HTML.
4. Every reply to the team must end with a `[PROJECT MEMORY LOG]` block (team rule, §4.4). The canonical log is also kept as `PROJECT_MEMORY.md` in the claude.ai Project ("Design Thinking Project", path `claude/PROJECT_MEMORY.md`); a copy is in this bundle.

---

## 1. Project overview

### 1.1 Problem [CONFIRMED — from the team's proposal]
Near-future Shanghai: autonomous food-delivery robots from **competing companies** (Company A, Company B, …) share sidewalks and crosswalks. Each company routes its robots with proprietary AI and shares nothing (no planned routes, intentions, or yielding rules) with competitors.

**Trust Experience Glitch (TXG):**
- *Primary — Stop-Advance-Freeze Deadlock:* A Company A robot (lunch order) and a Company B robot meet head-on on a narrow sidewalk/crosswalk. Neither knows the other's intent; both stop, inch forward simultaneously, freeze, repeat — blocking the sidewalk.
- *Secondary / fleet (from Prof. Rong's feedback):* Multiple robots reroute simultaneously into a cluster (like the Chicago Coco robot cluster), or a robot loses connectivity and freezes on a curb cut, blocking a vulnerable pedestrian (wheelchair user, parent with stroller).
- *Why trust breaks:* Pedestrians experience all robots as one shared public nuisance. They cannot tell why a robot stopped, who moves first, what its camera records, or who is accountable.

**Proposed intervention:** A **city-mandated shared coordination protocol** — a municipal AI "City Grid" / Supervisor Grid. Fleets register routes before departure (Ex Ante); the Grid detects conflicts, assigns priority/yielding, enforces pedestrian right-of-way above all robot schedules, gives pedestrians transparency + recourse via a QR code on each robot (and onboard display), and escalates disconnected/non-compliant robots to human Public Security (Ex Post). Precedents to adapt: Open Mobility Foundation MDS, FAA UTM / EU U-space, Shenzhen SILAS, Meituan drone routing; plus Shanghai's community grid management (网格化管理) and 12345 citizen hotline.

### 1.2 Research questions [CONFIRMED — proposal §4]
1. How would a city-mandated AI coordination system help separate, independently operated delivery robots share public space while maintaining pedestrian safety and accountability?
2. How does making robots' movement decisions visible and understandable affect pedestrians' trust?
3. How would the interface help pedestrians understand, question, and report unexpected robot behavior?
4. Would the AI reroute robots based on human behavior? How would the grid track unpredictable humans? Via live robot footage? *(Answered in prototype as: no — robots only detect anonymous obstacle shapes locally; the Grid never tracks people.)*

### 1.3 Audience / users [CONFIRMED]
- **Playtesters** (strangers/classmates; 5+ external testers required) who must be able to run it unaided.
- **Prof. Helena Rong** (office hours, final presentation).
- **Final presentation audience** (Dec 9, 20 min: 12–14 min talk + 6–8 min Q&A).
- In-fiction roles: pedestrian (current), City Protocol Inspector (planned v6), city/fleet supervisor (view toggle).

### 1.4 Objectives & intended experience [CONFIRMED]
- A **playable comparative simulation**: the same kind of scene **without protocol → with protocol → with injected glitch**, where the before/after trust shift is *felt* interactively, not just described.
- At every turning point, show explicitly: **Who decides? Which rule applies? Timing (Ex Ante / Real-Time / Ex Post)? Constrained vs enabled actions? What if systems disagree/disconnect? What does the pedestrian see/contest?**
- Shanghai-specific sidewalk governance stakes (shared bikes, vendor stalls, 网格员, metro crosswalks, rush hours), not generic AI.

### 1.5 Grading rubric targets [CONFIRMED]
Prototype = 20% of grade: Problem Framing 3 · Protocol Logic 5 (actor map, principal–agent delegation, constrained vs enabled action spaces, enforcement, Ex Ante/Real-Time/Ex Post timing) · Sociotechnical Execution 5 (runnable by a stranger; visibly enacts who delegates what to whom) · Trust Experience Design 4 · Iteration & Testing 2 (5+ external testers + ≥1 documented revision) · Sociotechnical Specificity 1.
Final presentation 10%. Final documentation 15% (10–15 pages: 5-field project statement, system diagram, 2+ process diagrams, 5-person testing log + revision proof, 3+ remaining questions/new TXGs) + Reflection Essay #2.

### 1.6 Schedule [CONFIRMED]
| Date | Milestone |
|---|---|
| Nov 18 (Wk 11) | Mandatory office hours with Prof. Rong — **done** (reviewed v5; feedback in §5.3) |
| Nov 25 (Wk 12) | In-class peer playtesting |
| Dec 2 (Wk 13) | Dry-run final presentation + peer testing |
| Dec 9 (Wk 14) | Final presentation |
| Dec 14 (Wk 15) 11:59 PM | Final documentation + Reflection Essay #2 |

---

## 2. Existing prototype (v5.1 — current build)

### 2.1 Technical basics [CONFIRMED — from code]
- **One self-contained HTML file** (`prototype/v5.1/index.html`, ~108 KB, 747 lines). Plain JavaScript + HTML5 Canvas 2D + inline CSS. **No external libraries, fonts, images, or network calls.** All art is drawn procedurally on canvas (shapes + emoji glyphs: ♿ 👶 👮 🚶 ✋ 🔔 🚲 🚌 ☕ etc.).
- Canvas logical size **1280×720**, rendered at `devicePixelRatio` (max 2). CSS scales it to the viewport width, capped at `max-width: calc((100vh - 70px)*1.7778)`.
- **World is larger than the canvas** (1900–2400 px wide, ~1100–1570 px tall per level). A camera follows the player at zoom `ZB = 1.2` and briefly zooms to 1.45 on key events (`focus()`, 2.6 s hold). Scale ≈ **1 m : 30 px**; robots and people are drawn ~1.5× larger for legibility (stated in the page footer).
- **Simulation clock:** city time runs **20× real time** (`RATE = 20`; 1 real s = 20 city s). Wait timers/metrics (e.g. "PATH BLOCKED! 32 s", "ramp blocked 103 s") are in **real/simulation seconds**, not city seconds. Clock wraps at 24 h.
- Main loop: `requestAnimationFrame`; `update(dt)` (dt ≤ 0.05 s, run `speed` times per frame for 1×/2×) then `draw()`. Simulation pauses whenever `paused` or any modal (`modal = 'say' | 'qr' | 'dlg'`) is open.
- Published as claude.ai artifacts (see §6). Browser storage is **not** used; the test log lives in memory only.

### 2.2 Code architecture (v5.1) [CONFIRMED]
| Section | Key symbols | What it does |
|---|---|---|
| Level config | `LV[]` (6 objects) | Per level: `n, type, title, street, scn` (main scenario key), `live` (L6), `start`/`dl` (clock minutes), `WW` (world width), `sw` (top sidewalk px), `lanes`, `lw` (lane px), `bike` (bike-lane px), `buf` (protected-lane buffer), `swB` (bottom sidewalk), `plaza`, `vroad {x0,x1,mode:'T'|'X'}`, `cws` (main crosswalk x centers; first = focus ramp `rx`), `bay` (pull-over pocket center), `doors {R,A,B}` (restaurant, robot A destination, robot B destination x), `stops[]` (errand stops `{x, side:'top'|'bot', label, done}`), `obst[]` (rects: planter/stall/bikes/umbrella/shelter), `crowd`, `mix [slow,std,fast]`, `cyc`, `amb`, `diff [crowd,robots,width]`, `names[]`, `errand`, `watch`. |
| Geometry | `buildGeo(L)` → global `g` | Computes `y0` (top curb), `y1` (bottom curb), car-lane band, building blocks (`topB`, `botB`, split around side roads with 120 px side sidewalks), crosswalk rects (`cws`, main + side-road), robot lanes (`lane = y0-48`, `lane2 = y0-115` if sidewalk ≥ 220), ramp y, wheelchair wait point (in bike lane), spawn y, entry/exit points (`re`/`le`, "corner" entries down side-street sidewalks for T/X junctions). Helpers: `topAt, doorY, inBld, inObst, inVroad, inMain, inCar, inBike, crossAt, robotOK, playerOK, stopPos`. |
| Signals | `sigMain()`, `sigV()`, `walkSig(c)` | No side road: walk 13 s / don't walk 9 s (22 s cycle). With side road: main crossings walk 0–12 s, side-road crossing walk 12–24 s. Cars stop before crosswalks on walk or if occupied. |
| Clock | `cmin(), fmt(), rushInfo(), setTime()`, `tOff` | `rushInfo` → factor `f` + label: **PEAK LUNCH RUSH 🔥** 11:30–13:30 (f 2.2), **PEAK DINNER RUSH 🔥** 17:30–20:00 (f 2.5), **SCHOOL-OUT RUSH 🎒** 15:15–16:05 (f 2), **RUSH BUILDING** 11:00–11:30 & 17:00–17:30 (f 1.5), else **OFF-PEAK** (f 1). |
| Entities | `robots[], npcs[], peds[], cycl[], cars[], player` | Robot `{name, co, col, x, y, r:22, path[], speed, status:'ok'|'yield'|'hold'|'disc'|'manual'|'done', pill, ov (override pill), blk, due, amb?}`. NPC (scripted people: `wheel, stroller, elder, kid, worker`) with `delay`, `pair` (marshal↔robot). Ambient pedestrian `{kind:'ped', t:'wheel'|'stroller'|'elder'|'std'|'fast', v, dir, lane, det (bike-lane detour)}`. Cyclists in bike lanes. Cars per lane (horizontal) and per side-road lane (vertical, wrap at junction). |
| Collision | `blockerAt(e,nx,ny)`, `ALL[]` | Circle hitboxes; a move is blocked if it brings two bodies closer than `r1+r2` (moving apart always allowed). `pair` and `ghost` exempt. |
| Robot motion | `updRobot` | Follows waypoints; if blocked → after 0.4 s tries a perpendicular sidestep ("REROUTING AROUND PERSON/ROBOT"); else shows "YIELDING TO PEDESTRIAN" (Grid on) / "OBSTACLE: STOPPED" (Grid off) / "WAITING: ROBOT AHEAD". Anti-stall: blocking pedestrian told to detour after 2 s, to turn around after 4 s; robot stuck >4 s near map edge on an exit path teleports to exit; ambient robots stuck >6 s despawn. `failT` (COMMAND FAILED) and `yieldT` (YIELDING TO YOU) overrides. |
| Pedestrians | `PT, pickType, spawnPed, updPed` | Mixed speeds: wheelchair 20–26, stroller 26–32, elder 20–28, commuter 40–55, jogger 80–100 px/s. Overtake by sidestepping; if blocked >1.8 s detour into bike lane (not wheelchairs); bounce at block ends. Crowd target = `crowd × rush f / 1.4`. |
| Player | `updPlayer, checkPlayer, nearMiss` | WASD/arrows or click-to-walk at 165 px/s; collides with everything. Entering car lanes outside a crosswalk, or a crosswalk on red → horn sound + HONK label + push back to curb + safety warning (−5 accessibility). Bike lane entry → one-time warning (no penalty). Errand stop detection (55 px). "Walked past blocked ramp" detection (Scenario disc). |
| Messages | `say/showSay/hideSay/contSay`, `status`, `toast`, `log` | `say` = blocking banner queue, pauses sim, "Tap / Click to Continue → (Space)". `status` = persistent line below canvas. `toast` = 2.2 s hint (controls only). `log` → event feed. |
| Scenarios | `SC{}` with `beats[]` | Each beat: `title, bk (banner kind), bt (banner text), who, rule, when ('ante'|'real'|'post'|'none'), cant, can, fail, ped, enter(), tick(dt), done()`. Keys: `base, proto, disc, cluster, surge, pedrow` (details §2.4). Helpers `regBeats(), fromRight/toRight/fromLeft/toLeft, osc, dispatch`. |
| Incident engine | `startIncident, abortIncident, nextBeat, endIncident` | Runs one incident at a time (`I`). Metrics `I.m {ramp, wait, jam, extra, pen}`. Results stored in `results[key]` and `lvRes.inc`. |
| Levels | `loadLevel, startLevel, updObj, levelComplete, cmpTable, finalTable` | Briefing card → incident → errand → level-complete card (trust rating) → unlock next. |
| Panels | `renderInspector, renderSide, renderFeed, renderTop, renderLvSeg, renderInj, renderSbPill, renderCompare` | DOM panels below canvas + top bar. |
| QR phone | `openQR, closeQR, statusLine, renderQR, act` | Context-judged recourse (§2.6). |
| Controls | event handlers, `pickScenario` | Mode/level/replay/sandbox/time/view/speed/keyboard/click. |
| Test log | `testLog[]`, Save / Copy | In-memory per tab; copy to clipboard (fallback: dumps into notes box). |

### 2.3 Modes, levels and streets [CONFIRMED]
**Top bar:** brand · Mode toggle (🏁 Campaign / 🧪 Sandbox) · Level selector L1–L6 (🔒 when locked in Campaign) · ↻ Replay Scenario · Clock + rush pill + errand countdown · ⭐ Session trust average.

**Campaign:** levels unlock sequentially; each has a briefing card (errand, what to watch, difficulty meters for crowds / robot traffic / street width), an errand with deadline, a main incident, and a level-complete card with a trust rating. A level completes only when **errand done AND incident over**. Final summary after L6.

**Sandbox (v5.1):** any street; panel below the map with **① Scenario** single-select radio group (Deadlock, Tight-space arbitration, Ramp disconnect, Fleet cluster, Crowd surge, Pedestrian right of way) + ↻ Replay; **② Time of day** presets (10:00 AM Off-Peak · 12:15 PM Peak Lunch 🔥 · 6:30 PM (18:30) Peak Dinner 🔥), −1 hr / +1 hr, 24-h slider (15-min steps). Purple status pill above canvas: "🧪 SANDBOX ACTIVE: [Scenario] — [Street type] · L# · running/finished · 🕒 time · rush". Selecting a scenario resets the street and starts it fresh (no stacking). Time changes never reset the scenario. Changing street re-runs the selected scenario if compatible (Crowd surge needs 2 crosswalks → only L5/L6). No errand deadlines or level cards in Sandbox. In Sandbox, ambient robots exist on every street and spawn faster in rush (∝ f²).

| L | type | title / street | default scenario | time | geometry |
|---|---|---|---|---|---|
| 1 | Wide two-way avenue | Wide Two-Way Avenue — Yan'an Rd service avenue | `base` | 10:00 off-peak, dl 10:40 | 300 px (10 m) sidewalk, 4 lanes ×120, planters; errand: bun shop 包子铺 across |
| 2 | Narrow vendor pinch point | Old-Town Pinch Point — Changde Rd 常德路 | `proto` | 11:40, dl 12:15 | 130 px sidewalk with vendor stalls leaving ~2 m; pull-over pocket between stalls; 4 lanes; errand: wet market 菜场 |
| 3 | 6-lane boulevard + protected bike lane | Commercial Boulevard — Huashan Rd 华山路 | `disc` | 12:15, dl 12:50 | 260 px sidewalk, 6 lanes ×110, 30 px buffer; errand: metro entrance 地铁口 |
| 4 | T-junction market plaza | T-Junction Market Plaza — Wuding Rd × Xikang Rd | `cluster` | 12:40, dl 13:15 | side road from the top (x 420–700), plaza setback, umbrellas; errand: flower stall |
| 5 | Dual-crosswalk school corridor | School & Transit Corridor — Shaanxi North Rd | `surge` | 15:25, dl 16:00 | crosswalks at x 800 & 1400, bus shelter; 50% slow walkers; errand: school gate 校门 |
| 6 | 4-way mega-crossing | Nanjing West Rd Mega-Crossing — × Shimen Rd | `proto` then random live incidents (`disc, pedrow, proto, pedrow`) | 18:30 dinner peak, dl 19:10 | world 2400 wide, side road x 1560–1900 both sides, 3 crosswalks, 6 lanes; 2-stop errand: café ☕ → office across Shimen Rd |

### 2.4 Scenarios (incident scripts) [CONFIRMED]
All scripts are positioned relative to `g` (focus ramp `g.rx`, lane, bay, doors), so they run on any street.
- **`base` — Baseline, no protocol (Grid OFF):** A-17 (hot noodles) and B-04 (bubble tea) head to the same curb-ramp corner; both stop ("OBSTACLE: STOPPED"); **stop–advance–freeze + "dodging… same side"** oscillation; B-04 sits on the ramp. Wheelchair user arrives, waits in the bike lane ("PATH BLOCKED! n s"), gives up and rides along the bike lane ("FORCED INTO BIKE LANE"). "⏩ 75 seconds later" Company B remote operator backs B-04 into the pocket (adds 75 s to metrics; clock +75/RATE). Late delivery, **no record** ("Company A and Company B each blame the other"). QR = company app page; all buttons "Not available".
- **`proto` — Protocol: tight-space arbitration:** Turning point 1 *Ex Ante* registration + anti-hoarding (B-04 shows "40-MIN LOCK BLOCKED ✗"). TP2 Grid spots conflict (text differs on narrow sidewalks: one-direction time slots). TP3 arbitration: A-17 "PRIORITY SLOT 1", B-04 "YIELDING: IN POCKET". TP4 people-first keep-clear circle, wheelchair crosses with 0 s wait, A-17 "HOLDING FOR PEDESTRIAN". TP5 everyone moves on, B-04 "SLOT 2", receipt "No fault".
- **`disc` — Glitch: curb-ramp disconnect:** reg + conflict beats, then B-04 freezes on the ramp ("OFFLINE: FROZEN ON RAMP", blinking red ring + amber hazard lights), wheelchair stuck in bike lane with climbing timer + "Path blocked! 😠" bubble. **Only "Escalate to Public Security"** fixes it: a 👮 street marshal walks over, uses manual release, pushes B-04 into the pocket ("OUT OF SERVICE"), *then* the wheelchair crosses. **No auto-escalation on non-live levels** (nudges at 20/45/75 s). In L6 live mode only, Grid auto-escalates after 60 s and says so. Walking past without helping: −10 accessibility + message. Receipt: "Company B responsible".
- **`cluster` — Glitch: multi-robot fleet cluster:** 5 robots (A-21, A-33, C-05 from the left/side street; C-02 from the right; B-09 up the crosswalk) converge on the ramp corner → "JAMMED / STUCK BEHIND", red zone. Grid capacity rule: B-09 "WAITING ON FAR SIDE", C-02 "PULLING INTO POCKET", A-21 + A-33 then C-05 "PRIORITY GRANTED" east, then C-02 west and B-09 up the ramp. Receipt: rerouting apps flagged.
- **`surge` — Vulnerable crowd surge (needs 2 crosswalks):** school's out; 8 slow NPCs (wheelchairs, strollers, elders, kids) cross both crosswalks with staggered delays; two keep-clear zones; robots show "HOLDING: n PEOPLE CROSSING". B-31 (Company B) breaks the rule → "FORCED STOP: RULE BREACH" (fine + 1 h suspension); later "PENALTY: 2 KM/H". Crowd becomes `ghost` after crossing (exits at bus stop).
- **`pedrow` — Pedestrian right of way (L6 live pool / Sandbox):** older pedestrian crosses; B-12 holds outside keep-clear zone; continues.

Arbitration table shown in City/Fleet view (`renderSide`), **illustrative fixed numbers**: Pull-over space (A none +5 / B pocket 0), food slack (A hot 7 min +3 / B sealed 18 min +1), fairness ledger (49% +1 / 51% +1), early lock doesn't count → A score 9 (slot 1), B 2 (pocket). "People: always first, never scored."

### 2.5 Pedestrian/player feedback systems [CONFIRMED]
- **Mission briefing** on load (who you are, goal, controls, modes, 20× clock, trust rating purpose) with "Start Campaign · Level 1" / "Open Sandbox".
- **Objective chip** (top-left of canvas): level + current errand stop.
- **Off-screen pointers** at canvas edges: "⚠ incident" (red) and "🎯 next stop".
- **Status pills** above robots/NPCs (green on route/priority · teal yielding · amber waiting · red blocked/offline · purple manual/marshal · grey).
- **Zones:** amber "CONFLICT AHEAD", red "BLOCKED: NO ONE PASSES" / "JAMMED CORNER", red ramp box (offline robot), green pulsing "KEEP CLEAR: PEOPLE FIRST" circle(s), dashed teal "pull-over pocket".
- **Pulse rings + camera zoom** on turning points.
- **Tap-to-continue banners** for all explanatory text (sim paused; queue; Space/Enter).
- **Stats strip below canvas:** ♿ Accessibility /100 · ⚠ Safety warnings · Your choices ✅/❌. Accessibility: −1 every 2 s a wheelchair user waits, −5 per wrong QR choice, −5 per unsafe crossing, −10 for walking past a blocked ramp.
- **Status line** (wheelchair waiting 15/30/45/60/90 s milestones, incident-over messages).
- **Errand countdown** "⏱ Errand: n min left" → "LATE by n min" + one-time "You're late" banner (Campaign only).
- **Level-complete card:** errand time (on time / late), stats, **Without vs With protocol comparison table** (`cmpTable`; uses measured Scenario 1/2 results when available, else defaults: 101 s blocked; cluster baseline "~120 s (our estimate)"), receipt, trust question **"How much do you trust delivery robots to share this sidewalk safely after what just happened?"** with five large buttons `1 Not at all · 2 A little · 3 Somewhat · 4 Mostly · 5 Completely`, highlight + "You selected: X/5", **Submit & Continue** (disabled until chosen) / Skip, confirmation "✓ Your rating of X/5 was saved", unlock screen.
- **Views:** 👤 Pedestrian (full art) / 🛰 City-Fleet (people & bikes as dashed "shape only" boxes, robot sensor cones, route lines, fleet table with due times, arbitration table, full event log; overlay "what the Grid actually receives").

### 2.6 QR phone (Robot inspector) [CONFIRMED]
Opened by clicking a robot or pressing **E** within 150 px ("[E] scan QR" tag shown). **Pauses the sim; never auto-closes**; closes only via "✕ Close & Resume" or Esc.
Content (Grid on): header `sidewalk.sh.gov.cn · City Grid`, robot name + company dot, lines **🚦 Status** (plain-language, state-dependent, e.g. "Offline: lost grid connection 16 s ago. Safety brake on. Hazard lights flashing."), **⏱ Delivery deadline** (cargo, promised by, min left, "rush hour: tight"), **📷 Privacy** ("Camera sees obstacle shapes only. No faces recorded."), **✋ What you can do**. Three buttons: **🚦 Request Yield / Clear the Ramp · 🚨 Escalate to Public Security · 👍 It's fine: Do Nothing / False Alarm**. Reply box with verdict (✅ Right call / ❌ Wrong choice / ℹ️ Note / custom e.g. **"✗ Command Failed: Robot Offline, Cannot Move"**) and **🧾 Accountability receipt** ("Logged to City Grid • Incident #104 • Company B responsible").
Judging logic (`act`): offline → Escalate correct (dispatches marshal); Yield/Do-nothing wrong (+15 s penalty to wait/ramp metrics, −5 accessibility, red "COMMAND FAILED" pill on robot for 3 s, "Choose again"). Rule-breaker → Do nothing correct. Jammed → Do nothing correct, Escalate wrong. Already yielding/holding → Do nothing correct, Escalate wrong ("Unnecessary escalation"). Moving normally near you/ramp → Yield correct (robot stops 6 s "YIELDING TO YOU"); Escalate wrong. Correct choice locks buttons. Grid off: all buttons "Not available… hotline 9:00–18:00, average wait 12 min"; receipt "No record created. Nobody is responsible on paper."

### 2.7 Controls [CONFIRMED]
WASD / arrows walk · click ground to walk (marker) · click robot or **E** scan · **Space** continue banner / pause · **Enter** continue · **Esc** close QR · other keys → controls toast · ⏸/▶ button · 1×/2× · view toggle · mode/level/replay/sandbox buttons. Horn via WebAudio (try/catch).

### 2.8 Test logging [CONFIRMED]
"Your levels" table (per level: errand, outcome, ramp blocked, recourse, choices, safety, accessibility, trust). Tester ID + observer notes → **Save to test log** (in-memory) → **Copy log** (clipboard text). Lost when the tab closes.

### 2.9 Known bugs & limitations
**Reported by Prof. Rong at office hours on v5 [CONFIRMED]:**
1. **Pedestrian corner-trap deadlock** — spawned pedestrians stuck in corners; nearby robots loop "yielding to pedestrian" and freeze forever.
2. **Partial protocol enforcement** — in fleet scenarios only the first two (scripted) robots obey; newly spawned robots ignore the protocol and pile up. *(Code note [CONFIRMED]: ambient robots — `amb` on the bottom sidewalk — are not governed by any scenario logic; only scripted incident robots are.)*
3. **Unresponsive Sandbox controls** — some scenario buttons failed to trigger or locked up mid-run. *(v5.1's single-select reset may address part of this; **not verified by the team** — [UNDECIDED].)*

**Known limitations noted during development [CONFIRMED in code; flagged to team]:**
- Never verified visually in a real browser by Claude (all testing was headless Node with DOM stubs). Team must check layout/legibility on laptop + projector.
- Anti-stall rules are simulation compromises (pedestrian forced detour/turn-around, robot edge teleport, ambient despawn). Occasional brief body overlaps (≤1 pair per sample) at scripted moments (deadlock oscillation, marshal push).
- Results vary run to run because of emergent crowd behavior (L2 especially; one headless L2 run finished 1 h 20 min city-time late).
- 20× city clock vs real-second wait timers (mixed units).
- Cluster "without protocol" figure (~120 s) is an estimate, not simulated.
- Arbitration scores are fixed illustrative numbers, not computed.
- Streets share one scripting template (focus ramp, pocket, doors); robots route around side streets via corner entries rather than crossing them.
- Test log not persisted.
- Sandbox has no trust rating.

---

## 3. UX/UI requirements

### 3.1 Intended experience [CONFIRMED]
A stranger must understand within seconds: who they are, what to do, what just happened, why a robot stopped, who decided, and whether their action mattered. Every explanation waits for the reader. Wrong choices visibly fail. The baseline must make trust break "for the right reason" (T3 rated baseline 1/5 "because the wheelchair user had to use the bike path").

### 3.2 Flow [CONFIRMED]
Mission briefing → (Campaign) Level briefing → play: turning-point banners (tap to continue), incident, errand, optional QR interventions → level-complete card with comparison + trust rating → unlock screen → next level … → final summary. (Sandbox) pick street → pick one scenario → adjust time → observe/inspect → Replay.

### 3.3 Design language [CONFIRMED — current CSS/canvas]
- **Font:** system stack `-apple-system, BlinkMacSystemFont, "Segoe UI", Roboto, "PingFang SC", "Microsoft YaHei", sans-serif`; monospace clock `ui-monospace, Menlo`. Bilingual English + Chinese labels.
- **Palette:** page bg `#f3efe6`; ink `#1c2230` (also top bar, dark banners); muted `#6b7280`; Grid/teal `#0d9488`; lines `#e4ded2`; cards white, radius 12–18 px, soft shadows. Company A `#2563eb`, B `#ea7a12`, C `#16a34a`. Pills: green `#16a34a`, teal `#0d9488`, amber `#d97706`, red `#dc2626`, purple `#7c3aed`, grey `#475569`. Sandbox active/trust selection purple `#7c3aed` (border `#4c1d95`, ACTIVE tag `#fde047`). Clock text `#7ef0d4` on `#0b0f19`. Rush pill: off `#334155`, building `#b45309`, peak `#dc2626` pulsing.
- **Map:** sidewalk `#ebe2cf` with 40 px tile lines; road `#4b5563`; bike lanes `#577261`; buffer `#9ca3af`; curbs `#a8a29e`; crosswalk zebra `#f3f4f6`; curb ramps `#f5c542` with tactile dots; buildings pastel blocks with labels; doors brown.
- **Layout:** minimal sticky top bar; canvas first and as large as the viewport allows; controls/stats/sandbox panel directly below canvas; then cards grid (How to play + Legend, Turning-point inspector, City Grid console (City view only), Event feed, Your levels + test log); footer with precedents & fiction disclaimer.
- **Motion:** camera lerp follow (0.1) + event zoom; pulse rings; blinking offline ring + hazard lights; pulsing destination ring; pulsing keep-clear circle; peak rush pill pulse; HONK label 2.5 s.
- **Inspector card:** progress trace bar, timing chip (Before the trip · Ex Ante blue / In the moment · Real-Time amber / After the fact · Ex Post purple / No shared rules red), fields Who decides? · Which rule applies? · Not allowed ⛔ · Allowed ✅ · If systems disagree or disconnect · What you see / can do.

### 3.4 Copy rules [CONFIRMED]
Plain human language, zero jargon, no raw hash IDs (use "Incident #104"), correct spelling ("Storefronts", "ramp"). Anti-hoarding copy is fixed (see §4.4).

### 3.5 Still needs improvement [CONFIRMED from feedback]
Grid is invisible (needs visual layer) · player role too passive · emphasize proactive jam prevention · bugs in §2.9 · real-browser legibility check.

---

## 4. Project decisions

### 4.1 Decisions made [CONFIRMED]
- Single-file 2D web prototype; keep minimal & modular for a future **Unity** port (v6 constraint).
- Anti-hoarding: earliest registration must **not** win priority; claims valid only ≤3 min ahead and while en route; early locks blocked.
- Priority by yield cost (pull-over space, perishable urgency, fairness ledger); pedestrians/curb cuts are an absolute override, never scored.
- Pedestrian recourse must be actionable (structured buttons), with timestamped accountability receipts.
- Privacy: edge-only obstacle detection, no facial recognition / identity tracking shared with companies or city; Grid gets robot position/speed/status only.
- Offline robot → only a human (Public Security street marshal / 网格员) can clear it.
- Tap-to-continue for all explanatory text; QR modal pauses and never auto-closes.
- Wrong QR choices visibly fail (no free pass); correct escalation visibly brings a marshal *before* the wheelchair can pass.
- Multi-level progression on distinct street layouts with a rush-hour clock; Campaign + Sandbox.
- Collision physics + mixed pedestrian speeds.
- Sandbox: one scenario at a time; time-of-day control.
- Trust rating 1–5 asked after an incident resolves, with explicit labeled buttons and submit confirmation.

### 4.2 Discussed but not implemented
- **v6 roadmap (§5.2)** [CONFIRMED planned].
- Onboard robot display monitor showing route (proposal) — partially represented by status pills [ASSUMPTION that pills satisfy it].
- Voice prompts to the robot ("tap/speak a structured prompt" — Prof. Rong) — only tap implemented.
- Restaurant-owner view and company/city compliance views (proposal) — only one City/Fleet view exists.
- Robots rerouting based on human behavior / tracking via live footage (research Q4) — not implemented; v6 proactive congestion rerouting planned for robots only.

### 4.3 Ideas replaced / rejected, and why [CONFIRMED]
| Earlier approach | Replaced by | Why |
|---|---|---|
| Earliest-registration priority (original proposal) | Yield-cost + anti-hoarding window | Prof. Rong: companies would game it by pre-claiming sidewalks |
| v1 passive pedestrian map, tiny scene, jargon, hash IDs, auto-closing QR | v2 playable pedestrian, plain language, receipts, user-closed modal | Tester #1 |
| v2 auto-dismissing banners, no goal, broken rating widget, "Step" button | v3 tap-to-continue, mission briefing, objective, rebuilt rating; Step removed (every turning point pauses) | Tester #2 |
| v2 "Report Curb Ramp Blocked" + 8 s remote retry; v1 local-failsafe toggle | Three context-judged choices (Yield / Escalate / Do Nothing) | Team brief for v3 (right vs wrong choice) |
| Café as single dead-end goal; "reserve 40 minutes early" wording; auto-escalation that let wheelchair pass after wrong choice | v4 levels/progression, rewritten anti-hoarding copy, no auto-escalation on L3 | Tester #3 |
| v2 Live Street mode with Grid ON/OFF toggle | Levels (v4) → L6 live random incidents (v5) | Progression requirement (v4); note v6 reintroduces a Grid ON/OFF toggle as an overlay |
| v4 four levels sharing one geometry, uniform walkers, clipping | v5 six distinct streets, mixed speeds, collisions | Internal team playtest of v4 |
| v5 stackable sandbox injection buttons | v5.1 single-select radio group | Internal Sandbox review |

### 4.4 Must NOT change without asking the team [CONFIRMED unless marked]
- **Do not build v6 until the team says "start v6".** Do not modify v5/v5.1 behavior in the meantime.
- End every reply with a structured **`[PROJECT MEMORY LOG]`**: (1) prototype version & features, (2) protocol rules locked, (3) open questions / professor feedback addressed, (4) user-testing insights (target 5+ external), (5) next actions.
- External tester count is **3 of 5**; internal playtests/reviews are **not** counted as external tests.
- Pedestrian right-of-way always above robot scheduling; people never scored or queued.
- Anti-hoarding copy (exact): **"Anti-Hoarding Rule: Company B tried to lock this sidewalk 40 mins ahead of time. City Grid blocked it so no company can hog public space."**
- No auto-dismissing explanatory text; QR closes only by user (Close & Resume / Esc).
- Wrong QR choice on an offline robot must fail visibly ("✗ Command Failed: Robot Offline — Cannot Move", hazard lights, robot stays, prompt to Escalate); correct Escalate → animated marshal moves robot → then wheelchair crosses.
- Trust question wording, labeled 1–5 buttons, selection highlight, "You selected: X/5", Submit & Continue.
- Minimal top bar; instructions/legend/protocol explanations below the canvas; large canvas.
- Sandbox single-select scenarios + Replay + time presets (10:00 / 12:15 / 18:30) + ±1 hr / slider.
- Collision physics, varied pedestrian speeds, 6 distinct street layouts, Campaign + Sandbox.
- Privacy boundary (no faces; Grid sees only robots).
- Stay 2D web-based and modular (Unity port later).

---

## 5. Development roadmap

### 5.1 Completed (version history) [CONFIRMED]
| Ver | Date | Trigger | Main content |
|---|---|---|---|
| v1 | Nov 17 | Initial brief + Prof. Rong's 5 points | 3 scenarios A/B/C, inspector, pedestrian/supervisor views, QR phone, arbitration table, compare table, test log |
| v2 | Nov 17 | Tester #1 | Sandbox (4 scenarios incl. cluster) + Live Street, WASD/click/E, bigger scene, pills, banners, plain-language QR, receipts, user-closed modal, trust after incident |
| v3 | Nov 17 | Tester #2 | Mission briefing, objective + café, tap-to-continue, jaywalk honk, signal, wheelchair timer, accessibility score, 3-choice QR with penalties, rebuilt trust widget, HUD |
| v4 | Nov 18 | Tester #3 | 4 levels / streets, briefing & unlock cards, rush-hour clock 20×, errand countdown, no free pass on wrong choice, marshal, plain anti-hoarding copy, full-width camera, below-canvas instructions |
| v5 | Nov 18 | Internal team playtest of v4 | Collision physics, mixed speeds, 6 distinct streets, Campaign + Sandbox injections, off-screen pointers, crowd surge & rule-breaker |
| v5.1 | Nov 18 | Internal Sandbox review | Single-select scenario radio, ACTIVE styling + status pill, time presets/±1 hr/slider, sandbox rush scaling |
| — | Nov 18–19 | Office hours (Prof. Rong, on v5) | Feedback + bug log; v6 blueprint stored (not built) |

### 5.2 v6 blueprint — NOT BUILT [CONFIRMED as specified by team; verbatim intent]
**Constraint:** minimal, modular 2D web code (HTML/JS/React), decoupled for a future Unity C# port.
- **A. Layer 1 — Live Map ("Ground Reality", always active):** buildings, intersections, crosswalks, curb ramps, competing robots (Company A & B), pedestrians at varied speeds incl. wheelchair users and disruptive/angry pedestrians. **Manual spawning** (buttons or click buildings/intersections to deploy pedestrians; dispatch robots from restaurant/storefront buildings). **Incident probability slider 0–100%.** **Force triggers:** Angry Pedestrian Disruption (blocks or shoves a robot into the street) · Curb-Ramp Disconnect · Rush-Hour Fleet Surge (many robots dispatch simultaneously toward the same narrow corridor).
- **B. Layer 2 — Protocol Grid Overlay ("City AI View")**, prominent **[Protocol Grid Overlay: ON / OFF]** toggle in the top bar, switchable mid-simulation. ON: Grid sees **only registered robots** (IDs, planned route splines, priority tokens, congestion heatmaps on road segments); unregistered pedestrians dimmed/untracked (privacy proof); only local robot sensors detect pedestrians as obstacle cones; crowded/blocked segments amber/red; **dynamically reroutes incoming robots onto clearer streets before a jam forms**. OFF (baseline): no shared visibility/rerouting → isolated local sensors → stop-advance-freeze deadlocks and pileups.
- **C. Live AI Grid Decision Console:** real-time scrolling timestamped log, e.g. `12:04:10 — [ROUTE REG] Robot A2 registered path (North Café → East Office). Slot approved.` · `12:04:18 — [CONGESTION ALERT] Main St density > 75%. Dynamically rerouting Robot B1 via Side Lane.` · `12:04:25 — [DISRUPTION] Robot A1 immobilized near Crosswalk (Pedestrian Interference). Alerting Public Security & rerouting nearby fleet.`
- **D. Player role — City Protocol Inspector + Robot POV Inspect:** player character/cursor is a City Protocol Inspector auditing the neighborhood (auditing incidents, spawning tests, toggling views). Clicking a robot opens a **Robot Sensor & QR Inspector**: (1) local LIDAR obstacle cone, (2) active Grid instruction, (3) one-click recourse/escalation. **Before/After Trust Comparison Summary**: avg pedestrian wait, jams prevented, Trust Rating 1–5, Grid OFF vs ON.
- **E. Engine/bug fixes:** unstuck/re-pathing for pedestrian corner traps; **100% of spawned robots** obey the Grid when ON; verify all Sandbox/force-incident buttons respond reliably.

### 5.3 Office-hours feedback driving v6 [CONFIRMED]
1. Invisible protocol → need visual representation of the Grid and its decisions.
2. Weak player role → City Protocol Inspector + robot sensor/LIDAR POV during conflicts.
3. Proactive jam prevention via dynamic rerouting is the Grid's main purpose.

### 5.4 Remaining work & recommended order
**Team-defined priorities [CONFIRMED]:** v6 items A–E; 2 more external tests; Nov 25 playtest; Dec 2 dry run; Dec 9 presentation; Dec 14 documentation.
**Recommended implementation order [ASSUMPTION — Claude's recommendation, needs team approval]:**
1. Bug fixes first on a governed-robot core (E): make every robot (scripted + spawned) consult one Grid module; pedestrian unstuck logic; button reliability tests in the headless harness.
2. Grid module + Overlay ON/OFF (B) with congestion heatmap and proactive rerouting (needs a road/sidewalk segment graph — current code has no graph; robots use waypoint scripts).
3. Decision Console (C) fed by the Grid module's events.
4. Live Map spawning, probability slider, force triggers (A) — angry pedestrian is a new behavior.
5. Inspector role + Robot Sensor/LIDAR inspector + OFF-vs-ON comparison summary (D), reusing the existing QR recourse logic and trust widget.
6. Decide how existing Campaign levels/scenarios map into v6 (keep, merge, or replace) — **[UNDECIDED, ask team]**.
7. Real-browser + projector check; then external T4/T5.
**Non-code deadlines:** documentation needs system diagram, 2+ process diagrams, 5-person testing log + revision proof, 3+ remaining questions/new TXGs (content partially in §8 appendices).

---

## 6. Files and assets

### 6.1 In this bundle (`shanghai-trust-protocol-handoff.zip`)
| Path | Type | Notes |
|---|---|---|
| `shanghai-trust-protocol.md` | doc | this handoff |
| `PROJECT_MEMORY.md` | doc | copy of the claude.ai Project memory doc (as of 2026-11-19) |
| `prototype/v5.1/index.html` | **source (current)** | single file, no deps |
| `prototype/v5/index.html` | source | the version reviewed at office hours; = public link |
| `prototype/v4/index.html`, `v3/`, `v2/`, `v1/` | source | history / revision evidence |
| `tests/run51.js` | test | headless harness for v5.1 (Campaign L1–L6, sandbox switching, time controls). Edit the HTML path at the top. Run with Node ≥18. |
| `tests/run5.js`, `run5b.js`, `dbg.js`, `dbg2.js` | test | v5 harness (levels + overlap checks; 15 sandbox injections; debug dumps) |
| `tests/run.js`, `run2.js`, `run3.js`, `run4.js` | test | v1–v4 harnesses (path inside each points at old filenames; update before use) |
| `tests/patch3.py` | script | the v2→v3 patch script (history only) |
| `source-material/proposal.txt` | doc | the team's original proposal attachment |

### 6.2 External artifacts (claude.ai)
| What | Where | Status |
|---|---|---|
| v1→v5 prototype (one artifact, version history) | https://claude.ai/artifact/1LpEaH24FYYFNBBsyqFwzZ | **Made public by someone on the team; frozen at v5** (cannot be republished from Claude chat) |
| v5.1 prototype | https://claude.ai/artifact/9Gyvj7ps36Hs858Uwux1aG | private until shared |
| Project memory doc | claude.ai Project "Design Thinking Project" → `claude/PROJECT_MEMORY.md` | saved |
| This handoff | also saved to the same Project as `claude/shanghai-trust-protocol.md` | saved |

### 6.3 Assets & dependencies
- **No images, icons, fonts, or libraries** — everything is canvas shapes, CSS, and Unicode emoji. Emoji rendering varies by OS.
- Runtime: any modern browser. Tests: Node.js (no npm packages).
- No design reference files (Figma etc.) exist [CONFIRMED none shared].

### 6.4 Exists only in this conversation (now captured here)
- Tester #1–#3 think-aloud logs and the internal playtest/office-hours notes → §8.1.
- v1→v2, v2→v3, v3→v4, v4→v5, v5→v5.1 "Iteration & Testing Evidence" summaries → §8.2.
- Initial week-by-week roadmap + division of labor and the 4-question testing sheet → §8.3.
- Rubric, timeline, Prof. Rong's 5 original feedback points → §1.5–1.6, §8.4.
- Claude's personal account memory also holds short project notes (not exportable; superseded by this doc).

---

## 7. Unresolved questions [UNDECIDED]
1. **Final project/protocol name:** "Shared Sidewalk Grid" vs "Shared Awe Coordination Protocol / Awe Supervisor Grid".
2. **Which link testers and Prof. Rong use** (public v5 vs private v5.1); who made the original public.
3. Whether external **T4/T5** run on v5.1 or wait for v6.
4. How v6 relates to the existing 6-level Campaign (keep levels? Inspector role replaces pedestrian errands, or both?).
5. Whether v6's Overlay ON/OFF replaces the Campaign's scenario-based baseline.
6. Real priority-formula weights (current numbers illustrative); who sets them.
7. Who funds/staffs street marshals (网格员 / Public Security); real-world response times.
8. Handling of prank/false reports in the real protocol (sim penalizes wrong choices only).
9. "Angry pedestrian shoves robot into the street" — exact behavior, consequences, and recourse not specified.
10. Congestion thresholds (e.g. ">75% density") and segment definitions for rerouting — only the example log line exists.
11. Mixed time units (20× clock vs real-second timers) — keep or change?
12. Cluster baseline (~120 s) is an estimate — simulate or label.
13. Whether the Sandbox should collect trust ratings.
14. Unity port timing/scope (only "later" is stated).
15. Whether v5.1 fixed the "unresponsive Sandbox controls" bug — untested by the team.

---

## 8. Appendices (conversation-only content, preserved)

### 8.1 Testing log [CONFIRMED]
**External (3 of 5 done; 2 needed):**
- **T1 (v1, Nov 17):** *Expected* WASD/arrow walking and clear controls ("Is the only part of the game that's playable the rating part?"). *Confused by* tiny map with no callouts; raw hash under "Accountability grid record" ("It's numbers and letters"); dense QR text ("Yields blah, blah, blah"); camera-privacy jargon; typos "shop fonts", "ram"; QR popup trapped then auto-disappeared; pressed random keys (T). *Trust:* "I don't know" twice. *Controlled:* almost nothing. → v2.
- **T2 (v2, Nov 17):** WASD worked. *Expected* a goal/motive and consequences ("If you are able to move… you should have a motive"), visible rating feedback. *Confused by* no onboarding ("moving just to move"); text too fast; tried standing in the road ("Can I get hit by a car?") with no consequence; rating numbers unclear, no highlight, vanished. *Trust broke* at comparison summary ("I don't understand what it is I'm ranking"). → v3.
- **T3 (v3, Nov 18):** Brief, honk, baseline worked; baseline **1/5 "because the wheelchair user had to use the bike path."** *Expected* progression and visible failure of wrong choices. *Confused by* café dead end ("I'm just crossing the street back and forth"); "reserve the sidewalk 40 minutes early"; after wrong QR choice ("Request yield" on offline robot) the wheelchair still went up ("I don't understand what just happened"). *Asked* why the map didn't advance to new streets. → v4.

**Internal (not counted):**
- Team playtest of v4: robots clipping through people; uniform walking speeds; streets too narrow/repetitive; bigger canvas, instructions below. → v5.
- Sandbox review of v5: ambiguous/stackable options, no time control. → v5.1.
- Office hours with Prof. Rong on v5: §5.3 + bugs §2.9. → v6 blueprint.

### 8.2 Iteration evidence summaries (condensed from the paste-ready versions given to the team) [CONFIRMED]
- **v1→v2:** Sandbox + Live Street modes; playable pedestrian (WASD/arrows, click-to-walk, E/click scan); zoomed scene, 2× sprites, status pills, red/amber zones, keep-clear circle; banners + pulse + camera focus; plain-language QR (Status/Privacy/What you can do, 3 buttons), Accountability Receipt instead of hashes; QR pauses, Close & Resume/Esc; trust asked after incident with comparison + "Not sure"; typos fixed.
- **v2→v3:** mission briefing; pinned objective + café destination + Walk again; all explanatory text tap-to-continue (Space), queued; consequences: jaywalk/red-light honk + push back + safety warning, wheelchair wait timer + bubble + milestones, accessibility score, walked-past penalty, wrong QR choice ❌ + 15 s penalty; HUD (accessibility, safety, choices, session trust); rebuilt trust widget (question, 1–5 labeled, highlight, You selected, Submit & Continue, confirmation); Without vs With table; pedestrian signal 13/9 s.
- **v3→v4:** 4 progressive levels (Yuyuan Rd / Changde Rd / Huashan Rd / Nanjing West Rd) with briefing, unlock, final summary, 2-stop errand; rush-hour clock 20× with rush meter & spawn/crowd/cyclist scaling, errand countdown + late alert, robot deadlines on QR; wrong choice on offline robot fails visibly (no auto-escalation), marshal animation then wheelchair passes; plain anti-hoarding copy + "40-MIN LOCK BLOCKED ✗"; full-width canvas, camera 1.3×, minimal top bar, instructions below.
- **v4→v5:** collision hitboxes for all entities; mixed walking speeds; 6 distinct, wider streets (~1 m : 30 px); Campaign + Sandbox (scenario injection, Replay); off-screen pointers; crowd surge + rule-breaker; fleet cluster from three directions.
- **v5→v5.1:** single-select scenario radio group with clean reset; ✓ ACTIVE styling + status pill; time presets / ±1 hr / slider without resetting; physics, streets, Campaign unchanged.

### 8.3 Original team roadmap & testing sheet (from turn 1) [CONFIRMED as proposed by Claude, accepted implicitly; ASSUMPTION that it is still current]
- Wk 11 (Nov 17–18): all play scenarios; Member A demos; Member C records the professor's feedback; Member B lists priority-formula questions.
- Wk 12 (Nov 19–25): Member D + Member C test 5 external people; Member A revises; Member B drafts system diagram; all run the in-class playtest.
- Wk 13 (Nov 26–Dec 2): Member A v2 build + before/after screenshots; Member B 2+ process diagrams; Member D deck (12–14 min, live demo); Member C synthesizes testing; all dry run.
- Wk 14 (Dec 3–9): Member D final deck + backup recordings; Member C + Member B Q&A prep (ledger gaming, prank reports, marshal funding); present.
- Wk 15 (Dec 10–14): Member B project statement + diagrams; Member C testing log + revision proof; Member D doc layout; Member A protocol spec + 3+ remaining questions; everyone Reflection #2.
- **Testing sheet:** header (Tester ID, date, observer, external?). Q1 Before/after: "Why did the robots stop each time? Who was in charge?" Q2 Recourse: "Help the wheelchair user" — seconds to first scan, button chosen. Q3 Fairness: "Was it fair that B-04 had to yield? How might a company cheat?" Q4 Trust 1–5 per scenario + "What would make it a 5?"

### 8.4 Prof. Rong's original five points (pre-v1) [CONFIRMED]
1. End-to-end delivery scene (Order → Registration → Encounter/Glitch → Resolution/Recourse → Destination) with who decides / which rule / disagree-disconnect / what pedestrian sees or contests.
2. Prevent priority hoarding (pull-over space, perishable urgency, fairness quotas, unconditional yielding to curb cuts/pedestrians).
3. Actionable pedestrian recourse (structured prompts that change something; escalation with timestamped remedy).
4. Camera privacy & data boundaries (edge detection of obstacle boxes only; no facial recognition/identity tracking).
5. Playable comparative simulation (without protocol / with protocol / injected glitch).
