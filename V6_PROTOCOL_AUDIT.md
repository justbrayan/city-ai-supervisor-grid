# V6 Protocol Audit: every protocol and how it works with the City AI Supervisor Grid

**Scope:** `prototype/v6/` as of 2026-11-21 (after round 3: shared city, traffic, Deploy buttons, Protocol Guide). No code was changed for this audit.

> **Update (2026-11-21, after the audit):** bugs **E1** (crash) and **E2** (false compliance violations) are now **fixed**. See section E. Everything else describes the code as audited.

**Evidence labels used below:**
- **[VERIFIED]**: observed in a headless run of the real code (`tests/run6.js` plus dedicated audit probes, run with macOS JavaScriptCore). Numbers come from those runs.
- **[CODE]**: read from the source but not separately exercised.
- **[INFERRED]**: a likely cause or consequence, not confirmed by a run.

**Audit runs (all on the shared city, seeded):**
1. Whole map with the protocol ON and then OFF (seed 41). One robot is sent from each of the 33 stores, 15 simulated minutes.
2. A 15-minute Sandbox run with every random event enabled at 100 % (seed 5, protocol ON).
3. The protocol switched ON mid-run.
4. The full `tests/run6.js` suite:
   - assignments A–D;
   - AC1–AC15 (navigation, spawning, traffic rules);
   - R1–R12 (cars, street variety, deploy buttons, whole map, guide);
   - the six scripted demos.

---

## A. Protocol overview

The **City Grid** is the coordinator object `createCoordinator` (`coord.js`). In the live modes (Inspector, Sandbox) it runs only while **Protocol = ON**. "Protocol OFF" is the baseline: no City Grid at all.

| # | Protocol (V6 name / Guide card) | Purpose | Status (this audit) | Relationship with the City Grid |
|---|---|---|---|---|
| 0 | **Company navigation baseline (Protocol OFF)** | Each company's robot plans and drives alone | Fully implemented [VERIFIED] | None: the Grid receives nothing |
| 1 | **Route registration** ("before the trip") | Make every robot's plan known | Fully implemented [VERIFIED] | Robots → Grid: route, position, status every frame |
| 2 | **Anti-hoarding time slots** | Stop companies reserving sidewalks early | **Partially implemented** (Guide says Implemented) | No reservations exist in the live Grid. The 9 s window only gates releasing robots that are already waiting. The explicit "40-min lock rejected" check runs only in the scripted demos |
| 3 | **Conflict prediction + yield** (1-robot passage and narrow sidewalks) | Prevent head-on stop-advance-freeze | Fully implemented [VERIFIED] | The Grid decides; robots obey (hold, reroute, go) |
| 4 | **Fairness between companies** (ledger, 20 s anti-starvation, 30 s detour) | Share waiting fairly; nobody waits forever | Implemented. Ledger and 30 s detour observed; the 20 s fairness hold never observed | The Grid decides |
| 5 | **Shared observations + dynamic rerouting** | One robot's sighting reroutes others early | Fully implemented [VERIFIED] | Robots → Grid: anonymous crowd counts and obstacles. The Grid → robots: reroutes |
| 6 | **Head-on back-out and untangling** (Grid-assisted recovery) | Recover when robots still end up face to face | Implemented, with side effects [VERIFIED] | Robot-detected; back-out goes through the Grid, untangling is a robot-side re-plan the Grid only logs |
| 7 | **Compliance monitoring** | Catch robots that confirm an instruction but ignore it | Implemented, **with false positives** [VERIFIED] | The Grid monitors and protects others |
| 8 | **Lost-contact handling + escalation** | Handle offline robots safely | Fully implemented [VERIFIED] | The Grid detects silence, blocks the area, auto-escalates |
| 9 | **People first** (local safety, crossing rules) | Robots never push people or block ramps | **Partially implemented** | Robot-local; works with or without the Grid. The 3 m / 10 m keep-clear zone exists only in scripted demos |
| 10 | **Privacy boundary** | The city never tracks people | Fully implemented [CODE + VERIFIED in the view] | Shapes what is sent to the Grid |
| 11 | **Inspector recourse and accountability** | People can question, report and escalate robots | Fully implemented [VERIFIED in assignments A–D] | The inspector feeds the Grid (blocked segments, re-plans, escalations) |
| 12 | **Corner capacity** (max 2, one direction) | Stop clusters at corners | **Partial: dead code in live**; scripted demo only | Old core rule in `grid.js`, never called in V6 modes |
| 13 | **Rule-breach enforcement** (forced stop, fine, suspension) | Consequences for breaking rules | **Partial: scripted demo only** | None in the live Grid |
| 14 | **Angry-pedestrian disruption response** → built 2026-11-22 as *Physical interference response* (`incidents.js` knockOver / interferenceStep) | Robot sensors + nearby robots' corroboration | **Implemented (2026-11-22)**; also new: *Stranded robot response* (`incidents.js`) | Protocol Testing tests 9–10 |
| 15 | **City-set priority weights** | — | **Planned / not implemented** (weights are fixed constants) | — |

No protocol is **UI only**: every UI control (Protocol ON/OFF, Guide demos, inspector actions) reaches working code. There are, however, UI descriptions that overstate the code (see section E).

---

## B. Individual protocol explanations

### 0. Company navigation baseline (Protocol OFF)

- **Purpose:** the "before" picture. Robots from competing companies share sidewalks with no shared information.
- **How it works:**
  1. On deployment, the robot's company plans the shortest path over the street graph. It ignores congestion and other robots (`planCompany`, `fleet.js:126`; `coord.js` `plan(..., aware=false)`).
  2. While driving, the robot's own sensors stop it for people, robots and obstacles (`updRobot` in `index.html:349`).
  3. If its sensors see a temporary obstacle on its own route ahead, it re-plans for itself, typically late (`fleet.js:215–218`, pill "REROUTING (OWN SENSORS ONLY)").
  4. When two robots meet head-on, both run the same freeze → back up → advance cycle. After 22 s they show "STUCK: DEADLOCK, NO SHARED PLAN" (`fleet.js:276–300`).
  5. Escalation reaches only the company's hotline: the operator responds after 20 s (`operatorTakeover`, `fleet.js:346`).
- **Activation:** the Protocol button set to OFF, or assignment A.
- **Grid interaction:** none. `fleetPre` returns early when the protocol is OFF, so no snapshots or observations are sent (`fleet.js:411–413`). The console shows no predictions or decisions.
- **Expected outcome:** deadlocks and jams, intentionally.
- **Verified:**
  - Assignment A: 27 s of head-on stop-advance-freeze and about 32 s jammed; it clears only after an operator escalation.
  - Whole map OFF: 31/33 delivered. The remaining robots are deadlocked on the narrow Xikang Rd sidewalk ("STUCK: DEADLOCK, NO SHARED PLAN").
  - The OFF event tally contained only SYSTEM lines, so nothing reached the Grid.

### 1. Route registration

- **Purpose:** the Grid must know every plan before conflicts can be predicted.
- **How it works:**
  1. Every frame while the protocol is ON, `fleetPre` builds a snapshot of every active fleet robot (`fleet.js:411–420`).
  2. The first time the coordinator sees a robot, `sync` creates its record and logs `ROUTE REG` with destination, route summary and estimated time (`coord.js:109–131`).
  3. From then on, each snapshot refreshes its position and route.
- **Activation:** whenever the protocol is ON. Switching ON mid-run builds a new coordinator and registers every robot on the map (`setProtocol`, `fleet.js:54–58`).
  - Verified: 6 robots on the map, 6 registrations within one second of switching ON.
- **Robot behaviour:** unchanged by registration itself.
- **Grid interaction:**
  - Robots send the fields listed in section C every frame.
  - The Grid keeps a registry (`R`); it doesn't send anything back for registration.
- **Expected outcome:** the shared knowledge every other protocol needs.
- **Verified:** whole map ON logged 39 `ROUTE REG` events for 33 deployments plus the Sandbox's starting robots.

### 2. Anti-hoarding time slots

- **Purpose:** the original team rule. Nobody may lock a sidewalk early; claims are valid only up to 3 city minutes ahead and while en route.
- **What the code actually does:**
  1. **Scripted demos only:** the "Tight-space arbitration" and "Ramp disconnect" demos call `GRID.claim(B, 40, false)` (`index.html:470` → `grid.js:60–70`). That rejects a 40-minute lock with an `ANTI-HOARDING` console line. This is the only `GRID.claim(` call in V6 (verified count: 1).
  2. **Live coordinator:** there is no reservation system at all, so hoarding is impossible by construction. The 9 s window (`claimWindow`, `coord.js:22`, equal to 3 city minutes at 20×) is used in only two places:
     - a waiting robot is released only when it is within 9 s of the unit (`coord.js:229`);
     - fairness holds apply only to arrivals within 9 s (`coord.js:215`).
  3. Registration time is never used to decide priority. The decision text says so ("booking time not used", `coord.js` `choose`).
- **Activation:** protocol ON (live), or the two scripted demos.
- **Grid interaction:** Grid-side only.
- **Status:** **Partial.** The Guide card "Anti-hoarding time slots" marks it Implemented and says "A robot only gets a slot … within 9 s". That holds only for robots the Grid has already told to wait; robots that aren't in a conflict never request or receive a slot.

### 3. Conflict prediction + yield (the core protocol)

- **Purpose:** prevent the head-on stop-advance-freeze where only one robot fits.
- **Where it applies:**
  - the vendor-stall passage on Wuding Rd (unit `P1`);
  - every segment of a narrow sidewalk: Beijing W Rd and both sides of Xikang Rd. That is 23 units, built in `buildCityGraph` (`graph.js:123–135`).
- **How it works** (`coordinateUnit`, `coord.js:200–270`, run every 0.25 s from `decide`):
  1. For each unit, the Grid lists robots already inside it, and robots whose remaining route reaches it within the 22 s horizon, with their arrival time (ETA) and direction.
  2. If two robots would be in the unit at overlapping times from opposite directions, it logs `PREDICT`.
  3. `choose` (`coord.js:274–292`) picks who gives way, by the cost of waiting versus the cost of a detour:
     - +3 if the robot's cargo is hot food;
     - +2 per extra time its company has already yielded (ledger);
     - a robot already inside always keeps priority.
  4. The loser is either told to **hold** in a pull-over pocket (`holdFor`, `coord.js:192`: the stall pockets, a doorway recess on Beijing W Rd, or a corner), or told to **reroute** if the detour is at least 6 s cheaper than waiting.
  5. Instructions go out (`INSTRUCT`). Robots acknowledge (`ACK`, `coord.js:335`), and the Grid checks they arrived or switched route (`FOLLOW`).
  6. When the unit is clear the other way and the waiting robot is within 9 s, it gets `SLOT` / go.
  7. When both robots are past the unit without a head-on, it logs `PREVENTED`.
- **Robot behaviour:** `fleetStep` reads its instruction every frame (`fleet.js:221–229`), then:
  - `applyIns` (`fleet.js:301`) swaps routes, or stores the hold;
  - `goHold` (`fleet.js:318`) drives to the pocket, backing out along the lane first if it is inside the stall passage. It then re-anchors its route at the unit it waits for, and waits.
- **Grid interaction:** the Grid decides; robots only execute. Without the Grid, none of this happens (baseline 0).
- **Expected outcome:** no head-on freezes; waiting is short.
- **Verified:**
  - Assignment B: conflict predicted 9 s ahead, E-01 sent to the east pocket, M-01 passed. 0 s jammed, 0 s head-on, 1 conflict prevented (OFF, same seed: 27 s head-on).
  - Whole map ON: 8 predictions, 5 of them on narrow sidewalks; 5 pocket decisions, 3 conflict reroutes, 8 `PREVENTED`.

### 4. Fairness between companies

- **How it works:**
  1. **Ledger:** each time a company's robot is chosen to yield, its count goes up. In later choices, a company that has yielded more is less likely to be chosen again (`coord.js:281`, `minLedger` `:293`).
  2. **Anti-starvation:** once a robot has waited more than 20 s, new arrivals from the other direction (within 9 s) are told to hold for it (`coord.js:212–219`).
  3. **Give up waiting:** after 30 s of waiting, the Grid tries a detour around the unit (`coord.js:225–227`).
- **Grid interaction:** entirely Grid-side.
- **Verified:**
  - the 30 s detour fired (2 times in the whole-map run, once in the event run);
  - the ledger is applied in every yield choice [CODE].
  - The **20 s anti-starvation hold was never observed** in any run, so it is unverified.

### 5. Shared observations + dynamic rerouting

- **Purpose:** what one company's robot sees helps every company's robots.
- **How it works:**
  1. **Robot side:** once per second each connected robot senses within 8.7 m (`sense`, `fleet.js:173`; `obstaclesAhead`, `:182`). It reports to the Grid with `LW.coord.observe` (`fleet.js:214`):
     - the number of people near it on its segment (count only);
     - route segments ahead that a temporary obstacle blocks;
     - segments it has seen are clear again.
  2. **Grid side** (`observe`, `coord.js:342–362`) updates the shared segment map (`status`, `coord.js:46`):
     - crowd ≥4 = busy, ≥7 = congested; half those thresholds on narrow sidewalks;
     - obstacle = blocked;
     - also blocked: a robot stopped for more than 12 s (`coord.js:122`), an offline robot's footprint (`:140–154`), and inspector reports (`markBlocked`, `:363`);
     - crowd reports expire after 6 s, obstacles after 90 s.
  3. `rerouteCheck` (`coord.js:295–332`) reroutes a robot whose route ahead is congested or blocked, only if the new route is at least 6 s and at least 15 % better. It allows at most one reroute per 12 s, but a blocked next segment skips that cooldown. When the original path clears, it may route the robot back ("Path clear again").
- **Robot behaviour:** route swapped via `applyIns`; a reroute that starts on the current segment turns the robot back to the segment start.
- **Grid interaction:** robots supply the data; the Grid decides; robots execute.
- **Verified:**
  - whole map ON: 54 `OBSERVE` and 10 congestion/blocked reroutes;
  - Sandbox event run: 57 `OBSERVE` and 2 "back to the efficient route";
  - assignment D: a Meituan robot's obstacle report rerouted the others.

### 6. Head-on back-out and untangling (Grid-assisted recovery)

- **Purpose:** recover when robots still meet despite the Grid (late arrivals, rogue or offline robots, tangles at narrow corners).
- **How it works** (protocol ON only):
  - **Head-on in a unit** (`fleet.js:281–292`): the robot detects a head-on block in a 1-robot unit. The robot with the higher id (or whichever faces a rogue or offline robot) calls `LW.coord.holdRobot` (`coord.js:367`). The Grid issues a real hold to the pocket behind it and logs "Head-on meeting … back out".
  - **Untangling** (`fleet.js:265–275`): two robots block each other for more than 10 s anywhere. One steps about 2 m back or sideways for up to 3 s, then re-plans from the nearest reachable node (`replanFromHere`, `fleet.js:106`). The Grid only logs it.
- **Verified:** whole map ON: 2 head-on back-outs. Event run: 1 back-out, 4 untangles. Whole map ON delivered 33/33 (before untangling existed, a 4-robot knot at a Xinzha Rd shop door never cleared).
- **Side effect:** see section E2. Untangling and other robot-side re-plans aren't told to the Grid and can trigger false violations.

### 7. Compliance monitoring

- **How it works** (`coord.js:157–168`, `violation` `:177–190`): the Grid compares each robot with its last instruction. It flags a violation when a robot:
  - entered the unit it was told to wait for; or
  - three or more seconds after confirming a reroute, is on neither its old segment nor the new route.

  It then logs `VIOLATION`, marks the robot non-compliant, and tells robots heading into the same unit to hold.
- **What fixes it:** an inspector report, or an escalation, after which the company operator restores compliance (`runOps`, `fleet.js:355`).
- **Verified:** assignment D flags the rogue robot (set with `opts.rogue`, which confirms but ignores) and completes after escalation.
- **Problem:** in whole map ON, **5 violations were raised against robots that were not rogue**. Reasons logged: "kept its old route after confirming the reroute" (3), "entered … while told to wait" (2). See E2.

### 8. Lost-contact handling + escalation

- **How it works:**
  1. A robot whose snapshot says it isn't connected is marked lost after 1.5 s of silence (`coord.js:140–154`).
  2. The Grid marks its segment, and the sidewalk segments around it, as blocked, and logs how many approaching robots were warned (`DISCONNECT`).
  3. Those robots are rerouted through rule 5.
  4. After 30 s the Grid escalates automatically (`ESCALATE`, `coord.js:155`).
  5. The remote operator can't reach an offline robot, so a street marshal walks over, pushes it off the ramp and marks it out of service (`runOps`, `fleet.js:355–410`).
  6. The blocked segments are cleared (`clearFor`).
- **Robot behaviour:** the offline robot safe-stops and stops sending. Others reroute.
- **Grid interaction:** detection and notification by the Grid. The fix is a person (rule locked by the team).
- **Verified:** assignment C (E-01 offline on the crosswalk ramp, M-01 rerouted, marshal dispatched, ramp clear). Event run: 3 `DISCONNECT`, 3 `DISPATCH`, 3 `RESOLVED`.

### 9. People first (local safety and crossing rules)

- **How it works**, all robot-side and identical with the protocol ON or OFF:
  - A robot blocked by a person backs off after 2.5 s, retries, and after repeated tries shows "STUCK: PERSON NOT MOVING" (`index.html:365`).
  - At a crossing it waits behind the curb ramp, never on it. It crosses only when its own signal is green, and yields while someone stands in its path on the zebra (`fleet.js:232–251`). The single signal decision was verified in AC14 and AC15.
  - Robot bodies must stay on the sidewalk, or on a zebra and its landing (`robotOK` / `landingAt`, `index.html:322–323`).
- **Grid interaction:** none needed. The Grid never overrides a robot's safety stop and never puts people into priority choices.
- **Partial:** the team's locked rule "robots stay 3 m back from a ramp whenever a person is within 10 m" (the green keep-clear circle) exists only in the scripted demos. Those beats set `I.f.keep` / `keep2` (`index.html` SC beats) and draw `keepZone` (`:705`). The live robots have no such zone.

### 10. Privacy boundary

- **How it works:**
  - Observations to the Grid carry only per-segment counts (`fleet.js:214`; console wording "aggregate count, no identities", `coord.js:342+`).
  - The Protocol Grid view draws no people (`drawGridView` uses `drawCity(true)` plus robots only; `gridview.js`).
  - Pedestrian inspection says "Not tracked".
- **Note:** the snapshot to the Grid contains more robot data than the locked rule's "position/speed/status only": the full route, destination, and whether the cargo is hot food. It contains no data about people.

### 11. Inspector recourse and accountability

- **How it works:** the inspector panel actions (`inspAct`, `inspector.js:130–197`). They require being within about 6 m of the robot.

| Action | What it does (protocol ON) | Protocol OFF |
|---|---|---|
| Report | Logged as `REPORT` and judged true or false against the robot's actual state (`truth`, `:37`) | Goes to the company "hotline" only |
| Flag mismatch | Pushes the robot's own obstacle reading into the Grid (`observe`) | — |
| Report blocked | `markBlocked`: other robots are rerouted | — |
| Request route review | `coord.review` plus a re-plan | — |
| Escalate | `operatorTakeover`: operator in 4 s, or marshal if offline | Operator in 20 s |
| Verify | Closes incidents only if the robot is really fixed | — |

- The 60 s "robot not moving" check opens an inspection automatically (`fleet.js:440`, `openIncident` `events.js:92`).
- **Verified:** assignments A–D complete with these actions; wrong reports are rejected.

### 12. Corner capacity (max 2 robots, one direction)

- **Code:** `grid.js:20,74–150` (`cornerCap: 2`, first-come-first-served admission). It is driven by `GRID.tick(dt, gridSnap())`, which only runs when `!LW` (`index.html:641`), i.e. in the old classic modes.
- **Status:** classic modes were removed in round 3, so this code is **not reachable in V6** [VERIFIED: 0 corner zones in live].
- The "Fleet cluster" scripted demo still *shows* the capacity rule, but its robots are moved by the scene script (`SC.cluster` beats, `index.html:529`), not by this rule.

### 13. Rule-breach enforcement

- Exists only in the scripted "Crowd surge" scene: robot B-31 enters the keep-clear zone, gets "FORCED STOP: RULE BREACH", and is later penalised to 2 km/h (`index.html:556–565`).
- The live Grid flags violations (rule 7) but issues no fines, slow-downs or suspensions.

### 14–15. Planned

- **Angry-pedestrian response:** v6 blueprint item A. ~~No code.~~ Implemented 2026-11-22 as physical interference response (see PROJECT_MEMORY change log).
- **City-set priority weights:** the yield-cost weights (+3 hot food, +2 per ledger step, 6 s / 15 % thresholds) are fixed constants in `coord.js:22` and `choose`.

---

## C. City AI Supervisor Grid architecture

```
 Each robot (fleet.js)                            City Grid (coord.js, one per sandbox; only when Protocol ON)
 ─────────────────────                            ───────────────────────────────────────────────────────
 company planner (planCompany) ──route──►         registry R  (sync: ROUTE REG)
 own sensors (sense, 8.7 m) ──counts/obstacles──► shared segment map seg{} (observe → status)
 snapshot every frame (fleetPre) ───────────────► decide() every 0.25 s:
   id, company, x/y, route + index, progress,        1 decay observations      5 compliance check
   unit it is inside, hot cargo, stopped,             2 lost-contact check      6 units: predict → choose → hold/reroute/slot
   blocking, destination, head-on, at pocket,         3 escalation              7 congestion reroute (rerouteCheck)
   connected                                          4 stale-hold release
 fleetStep reads instruction ◄────────────────── instruction per robot {go | hold(pocket) | reroute(route)}
   ack (accepted unless rogue) ─────────────────► ACK → FOLLOW / VIOLATION
 local safety always first (people, signals,      decision log → GRID.emit → AI decision console (gridview.js)
   obstacles); OFF-style recovery                 inspector inputs: markBlocked, review, observe, escalate
```

**Robots → Grid:** the snapshot fields above, plus observations (crowd count per segment, blocked and cleared segments). No pedestrian identities or positions.

**Grid → robots:** only individual instructions:
- `go`;
- `hold` (with a pocket point and a reason);
- `reroute` (a new list of route segments; sometimes "turn back from the current segment").

The Grid doesn't broadcast other robots' plans to robots. "Sharing" happens through the Grid's decisions. Robot-side helpers do read the shared map directly when the protocol is ON: the crossing reroute (`fleet.js:244`) and re-planning from the nearest node (`:110`) skip segments marked blocked.

**Who decides what:**

| Decided by the individual robot (company system) | Decided centrally by the City Grid |
|---|---|
| Initial route, shortest by distance (`planCompany`), even with the protocol ON | Who goes first in a 1-robot unit; pocket assignment |
| Stopping for people, robots, obstacles; backing off; sidesteps | Congestion and blocked-segment reroutes |
| Crossing: own signal, yielding to people on the zebra | Releasing waiting robots (slots), fairness holds, 30 s detour |
| Own re-plan when its sensors see an obstacle (OFF), turning back when blocked (both modes) | Declaring a robot lost; blocking its area; auto-escalation |
| Untangling step + re-plan (ON); stop-advance-freeze (OFF) | Violation flags and protective holds |
| Whether to obey (a rogue robot acknowledges but ignores) | Head-on back-out hold (requested by the robot via `holdRobot`) |

**When the Grid is disabled** (`setProtocol(false)`, `fleet.js:54`):
- Every robot's current instruction is cleared, and robots continue on their current route with company navigation.
- The coordinator object is kept but no longer updated.

**When it is re-enabled:**
- A **new** coordinator is created, so the shared observations, the fairness ledger and open conflicts are lost.
- All robots re-register (verified).

**Conflicting information:**
- A robot that acknowledges and ignores → rule 7.
- A robot that stops sending → rule 8.
- A robot's own re-plan that differs from the Grid's instruction → the Grid can't tell this from disobedience (E2).
- An inspector report that contradicts the robot → judged against the actual state (`truth`).

---

## D. Protocol comparison and overlaps

- **Prevention vs recovery:**
  - Prevention: rules 3, 4, 5 work *before* robots meet.
  - Recovery: rules 6, 7, 8 and 11 act *after* something went wrong.
  - Rule 9 is always-on local safety underneath everything.
- **Overlap 3 ↔ 5:** both can reroute the same robot. Rule 3's conflict reroute sets a "detour" flag. Rule 5 may later route the robot back ("Path clear again") once the 12 s cooldown has passed. That is intended, but it means two different rules can move the same robot within a short time.
- **Overlap 3 ↔ 6:** a head-on back-out creates a Grid hold even when rule 3 never predicted a conflict. Holds from both sources are released by the same unit logic.
- **Overlap 6 ↔ 7 (conflict):** untangling and turn-back re-plans are made by the robot. Rule 7 then judges the robot against an older Grid instruction → false violations (E2).
- **Overlap 2 ↔ 4:** the 9 s window is used both as "anti-hoarding" and as the scope for fairness holds. In the live Grid they are the same mechanism.
- **Overlap 12 ↔ 3:** corner capacity (classic) and 1-robot units (live) are two versions of a capacity rule. Only the unit version runs in V6.
- **Overlap 9 ↔ 13:** the keep-clear zone and its enforcement exist together, but only in scripts.

---

## E. Missing functionality and bugs

| # | Finding | Evidence | Where |
|---|---|---|---|
| E1 | **FIXED.** Re-planning at the destination now keeps the route and walks to the door; the route index can't go negative; sensing skips missing segments. Regression test R14 re-runs the exact crashing run. **Was a crash:** after a robot re-plans at its own destination (empty route), its route index becomes −1. Sensing then reads `r.route[-1].e` → TypeError, and the frame loop stops. | [VERIFIED] Sandbox, all events at 100 %, seed 5, protocol ON: crash at 594 s in `fleetStep → obstaclesAhead`. Cause [INFERRED]: `replanFromHere` with an empty plan sets `r.route = []`, and `curEdgeIdx` returns `min(0, -1) = -1`. | `fleet.js:106–114` (`replanFromHere`), `:141` (`curEdgeIdx`), `:182–186` (`obstaclesAhead`) |
| E2 | **FIXED.** Robot-side re-plans call `reportLocalReplan` → `coord.localReplan`, which supersedes the old instruction. When a robot adopts a re-planned reroute it reports it (`coord.adopt`), and the Grid judges it against that route. A wait instruction counts as broken only if the robot was outside the unit when told, confirmed it, and entered after 1 s. Result: 0 false violations (was 5); assignment D still flags the rogue robot; regression test R13. **Was:** robot-side re-plans aren't reported to the Grid, so obedient robots get flagged and the Grid protects others against them. Those re-plans are: untangle, turn back from an obstacle, crossing blocked, re-plan from nearest node, resume after a pocket. | [VERIFIED] whole map ON: 5 `VIOLATION` on non-rogue robots | `fleet.js:106, 244–247, 255–262, 265–275`; `coord.js:157–168` |
| E3 | Guide card **"Anti-hoarding time slots"** says Implemented; the live Grid has no reservations. The 40-min-lock rejection exists only in two scripted demos. | [VERIFIED] one `GRID.claim(` call in all sources | `guide.js:12`; `index.html:470`; `grid.js:60` |
| E4 | **Corner capacity** code (`grid.js`) is unreachable in V6 since the classic modes were removed; the Guide card shows it as Partial with code `cornerCap`, which exists but never runs. | [VERIFIED] 0 corner zones in live | `index.html:641`; `grid.js:20,74–150`; `guide.js:60` |
| E5 | **Keep-clear zone (3 m / 10 m)**, a locked team rule, isn't enforced for live robots; it only exists in the scripted demos. | [CODE] | SC beats in `index.html`; `keepZone` `:705` |
| E6 | **Rule-breach penalties** (fine, suspension) aren't connected to the live Grid's violation detection. | [CODE] | `index.html:556–565` vs `coord.js:177` |
| E7 | **Initial routes ignore the shared map** even with the protocol ON (`deployRobot` always uses `planCompany`); the Grid corrects them only after registration. | [CODE] | `fleet.js:126` |
| E8 | **Switching the protocol OFF then ON** discards observations, ledger and open conflicts (a new coordinator). | [CODE + VERIFIED re-registration] | `fleet.js:54–58` |
| E9 | The **20 s anti-starvation hold** never triggered in any run; its behaviour is unverified. | [VERIFIED absence] | `coord.js:212–219` |
| E10 | **Snapshot exceeds the locked privacy wording** ("position/speed/status only"): route, destination and cargo type are sent. No people data is sent. | [CODE] | `fleet.js:415–418` |
| E11 | **Robot ids decide head-on back-out** (higher id backs out) when neither robot is rogue or offline. This ignores the yield-cost rules of protocol 3. | [CODE] | `fleet.js:281–283` |
| E12 | **Old Grid core events** (`grid.js` emit "registered its route. Slot approved.") only appear in scripted demos; live registration uses the coordinator's wording, so the console shows two styles. | [CODE] | `grid.js:65`; `coord.js:118` |
| E13 | **Protocol toggle locked during assignments** (by design). The Guide's "Show me on the map" demos are disabled outside the Sandbox. | [CODE] | `index.html:856`; `guide.js` `renderGuide` |
| E14 | **Scripted demos run alongside the live Grid** but their robots aren't fleet robots. They are invisible to the coordinator (not registered), so the Grid can't coordinate them; the demo clears live robots off its block to avoid clashes. | [VERIFIED] demos finish only after clearing the block | `liveui.js:115–124`; `fleetPre` filter `r.fleet` |

No UI control was found that is disconnected from working code.

---

## F. Source code reference index

| Area | File : lines / function |
|---|---|
| Grid on/off switch | `index.html:345` `gridOn`; `fleet.js:54` `setProtocol`; `index.html:856` Protocol button; `fleet.js:411` `fleetPre` (no snapshots when OFF) |
| Coordinator constants | `coord.js:22–23` `DEF` (horizon 22 s, claimWindow 9 s, improveAbs 6 s, improveRel 15 %, cooldown 12 s, busy 4, congested 7, lostAfter 1.5 s, autoEscalate 30 s) |
| Registration | `coord.js:109–131` `sync` |
| Segment map / costs | `coord.js:46` `status`, `:54` `edgeCost`, `:66` `plan` |
| Decision loop | `coord.js:133` `decide` (decay, lost contact `:140`, escalation `:155`, compliance `:157`, stale holds `:170`, units, reroutes) |
| Units / yield | `coord.js:192` `holdFor`, `:200` `coordinateUnit`, `:274` `choose`, `:293` `minLedger`; `graph.js:81` `buildCityGraph`, `:123` narrow units |
| Rerouting | `coord.js:295` `rerouteCheck`; `:342` `observe`; `:363` `markBlocked`; `:366` `review`; `:367` `holdRobot` |
| Instructions / ack | `coord.js:101` `instruct`, `:335` `ack`; `fleet.js:221–229` read, `:301` `applyIns`, `:318` `goHold` |
| Robot sensing | `fleet.js:173` `sense`, `:182` `obstaclesAhead`, `:208–219` reporting / own re-plan |
| Crossings | `fleet.js:232–251`; `index.html:319` `sigMain`, `:322` `landingAt`, `:323` `robotOK` |
| Recovery | `fleet.js:106` `replanFromHere`, `:265` untangle, `:276` stop-advance-freeze, `:346` `operatorTakeover`, `:355` `runOps`, `:440` 60 s inspection |
| People-first (local) | `index.html:349` `updRobot` (back-off `:365`, detour around parked robots `:363`) |
| Inspector | `inspector.js:18` `mismatch`, `:37` `truth`, `:130` `inspAct`, `:199` `MISSIONS`, `:255` `missionTick`; `events.js:92` `openIncident` |
| Events that stress protocols | `events.js` `disconnect` (:34), `stuck` (:40), `rogue` (:45), `converge` (:21), `obstacle` (:15) |
| Scripted v5 protocols | `index.html:470` anti-hoarding claim; `:477–575` `SC` scenes (`grid:` flags, keep-clear, cluster capacity, rule breach); `liveui.js:115` `runDemo` |
| Old Grid core | `grid.js:22` `createGrid`, `:60` `claim`, `:97` `tick`; called only at `index.html:641` when `!LW` |
| Protocol Guide | `guide.js:5–72` `GUIDE` cards and statuses |
| City and traffic (environment) | `city.js:35` `buildCity`; `traffic.js:40` `trafficTick` (signals `:12`, amber `:60`) |

---

## Appendix: measured protocol activity

**Whole map, protocol ON** (33 deployments, 15 min, seed 41; last 300 log lines):
- 39 ROUTE REG, 54 OBSERVE;
- 8 PREDICT (3 stall passage, 5 narrow sidewalk);
- 22 DECIDE: 5 pocket yields, 3 conflict reroutes, 10 congestion/blocked reroutes, 2 head-on back-outs, 2 "waited too long → detour";
- 24 INSTRUCT, 24 ACK, 18 FOLLOW, 5 SLOT, 8 PREVENTED;
- **5 VIOLATION (none from rogue robots)** (before the E2 fix; 0 after);
- 33/33 delivered (test suite run).

**Whole map, protocol OFF:** only SYSTEM lines; 31/33 delivered; deadlocks on narrow Xikang Rd.

**Sandbox, all events, protocol ON** (every event counted until the E1 crash at 594 s):
- 72 ROUTE REG, 57 OBSERVE;
- 13 PREDICT (3 narrow), 13 PREVENTED, 10 SLOT;
- 2 back-to-efficient, 1 head-on back-out, 4 untangles, 1 waited-too-long detour;
- 3 DISCONNECT, 6 ESCALATE, 3 DISPATCH, 3 RESOLVED;
- 2 VIOLATION;
- 42 delivered.
