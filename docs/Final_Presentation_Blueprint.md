# Final Presentation Blueprint — City AI Supervisor Grid

*Slide-by-slide plan and team handoff for the final presentation (Dec 9, 2026). Prepared Dec 6, 2026.*
*This plan is for building the deck. It is not the deck. Claims are labelled **[CONFIRMED]** (checked against the code, tests or project docs), **[ASSUMPTION]** or **[TEAM TO CONFIRM]**.*

---

## 0. Executive summary

**Format.** 20 minutes in total: **12 minutes of presentation**, then 8 minutes of feedback. The deck has **9 timed slides plus 1 backup slide**.

**Story in one breath.** Autonomous delivery robots are entering shared public spaces, but when multiple systems operate independently, people are left dealing with the confusion. Our City AI Supervisor Grid proposes a way to coordinate those systems while making their behavior more understandable to the people sharing the street.

**How the professor's five moves map to the time**

| Move | Where | Time |
|---|---|---|
| 1. Set the scene and the Trust Experience Glitch | Slides 1–2 | 1:15 |
| 2. Analysis: stakeholders, information flows, trust dynamics | Slides 3–4 | 1:30 |
| 3. Protocol demonstration | Slide 5 bridge + 5:00 video + 2:00 live Unity | 7:15 |
| 4. Trust experience change (plus how the protocol evolved) | Slides 7–8 | 1:15 |
| 5. Open questions, future work, reflection | Slide 9 | 0:45 |
| | **Total** | **12:00** |

**The three things the audience should remember**
1. When competing robot fleets each optimise for themselves, the people on the street absorb the cost. The standoff is the glitch.
2. A neutral Grid that sees only robots coordinates them with route registration, time slots, holds, shared observations and human recovery. It never identifies people.
3. The protocol is only half the answer. The other half is making robot intent *legible* on the street. We show where our prototype does this and where it is still only a stand-in.

**Honesty guardrails for every presenter**
- The prototype is a **simulation on a real street layout** (West Nanjing Rd, from OpenStreetMap). It is **not deployed** anywhere.
- Meituan and Ele.me appear only as **illustrative operators**. They are not partners and have not endorsed the project.
- We do not claim the Grid "creates trust". We claim it gives people **better grounds to calibrate trust**: clearer intent, a clear chain of accountability, and a human recovery path.
- The 7 Protocol Tests run with the protocol **ON**. The ON/OFF contrast exists in Free Roam (key **P**). The tests are not ON-versus-OFF experiments, and we have no statistics from them to quote.

---

## 1. Storyline

| Beat | What the audience feels | Line to land |
|---|---|---|
| **Hook** | "I've been there." | *"What would you do if two autonomous delivery robots blocked the sidewalk in front of you? How would you know which one is going to move?"* |
| **Glitch** | The stop–advance–freeze standoff: two fleets, two sets of rules, and you are stuck in between. | "Each robot is behaving 'correctly' for its own company. Nobody is behaving correctly for the street." |
| **Analysis** | Who is involved, who knows what, who answers for what. | "The trust gap isn't between you and *a* robot. It's between you and a system with no owner." |
| **Protocol** | A neutral referee that sees only robots. | "One robot waits, the other passes, and you can see why." |
| **Trust change** | From guessing to reading intent. | "We can't make you trust robots. We can make it easier to know when you should." |
| **Reflection** | Honest limits and open governance questions. | "Who should run the Grid, and who watches it?" |

---

## 2. Exact 12-minute schedule

| Clock | Slide | Section | Duration | Presenter role (§11) |
|---|---|---|---|---|
| 0:00–0:40 | 1 | Hook + title | 0:40 | Narrative |
| 0:40–1:15 | 2 | Trust Experience Glitch | 0:35 | Narrative |
| 1:15–2:15 | 3 | Stakeholder map and information flows | 1:00 | Analysis |
| 2:15–2:45 | 4 | Trust dynamics and course concepts | 0:30 | Analysis |
| 2:45–3:00 | 5 | Bridge: "How the Grid works" (starts the video) | 0:15 | Demo (user) |
| 3:00–8:00 | — | **Prerecorded video** (§4) | 5:00 | Demo (user), recorded narration |
| 8:00–10:00 | 6 | **Live Unity walkthrough** (§5) | 2:00 | Demo (user) |
| 10:00–10:50 | 7 | Trust experience change: robot intent | 0:50 | Trust & Reflection |
| 10:50–11:15 | 8 | How the protocol evolved | 0:25 | Trust & Reflection |
| 11:15–12:00 | 9 | Open questions + closing line | 0:45 | Trust & Reflection → Narrative closes |
| (feedback) | 10 | Backup / appendix slide | — | any |

**Buffer rule.** If the team is behind by 8:00, cut the live demo to 1:30 (skip step 4 of §5). If behind by 10:00, cut Slide 8 to a single sentence. **Never cut the open questions.** The professor's feedback time depends on them.

---

## 3. Slide-by-slide blueprint

### Slide 1 — "Who moves first?" (Hook + title)
- **Purpose:** Grab attention with a familiar street moment and name the project.
- **Main message:** Shared sidewalks are about to hold many robots from competing companies, and nobody tells pedestrians what those robots will do.
- **Content:** A full-bleed image of two robots (yellow, blue) facing each other in a narrow lane, with a person behind them. The hook question is overlaid. In the corner: project title, course and team.
- **Layout:** Full-bleed image, question in large type across the lower third, title block small at top-left.
- **Visual assets:** A Unity Free Roam screenshot at pedestrian eye height of the *Narrow lane conflict* opening ("Two robots approach the narrow lane from opposite ends"). *Communicates:* this could be your street, and you are at eye level with the problem. **[TO CREATE]**
- **Speaker notes:** "Picture this: you're walking down West Nanjing Road with a coffee. Two delivery robots, one yellow and one blue, roll into the narrow stretch ahead from opposite ends. Both stop. Both inch forward. Both stop again. *[pause]* What would you do? And how would you know which one is going to move?" *(Let the question hang for 2 seconds. Do not take answers.)*
- **Timing:** 0:40
- **Transition:** "That freeze is what we call our Trust Experience Glitch."

### Slide 2 — The Trust Experience Glitch
- **Purpose:** Define the glitch precisely and set the future scenario.
- **Main message:** The glitch is the **stop–advance–freeze standoff**. Each fleet follows its own private rules, so the street gets no shared rule, and the pedestrian is left guessing and working around them.
- **Content:**
  - A three-frame strip: **Stop → Advance → Freeze**.
  - Scenario line: "Near future, Shanghai: several delivery companies run sidewalk robots on the same streets." [ASSUMPTION: framed as a near-future scenario, not a current one]
  - Three consequences: people step into the road; robots block access; nobody is clearly responsible.
- **Layout:** Three equal panels across the top, consequences as three icons below.
- **Visual assets:** Three stills from Free Roam with the protocol **OFF** (press P) at a narrow lane, or simple illustrated frames if OFF footage does not show a clean standoff. *Communicates:* the deadlock repeats; it is not a one-off. **[TO CREATE; verify that the OFF footage actually shows the behaviour, otherwise illustrate it and label it "illustration"]**
- **Speaker notes:** "Each robot is programmed by its own company to be cautious. Two cautious robots with no shared rule produce a dance: stop, advance, freeze. The robots aren't broken. The *system* is missing. And the cost lands on the people sharing the sidewalk."
- **Timing:** 0:35
- **Transition:** "So who is actually involved here, and who knows what?"

### Slide 3 — Stakeholders and information flows
- **Purpose:** Analysis move: relationships, ownership, information and accountability.
- **Main message:** Today, every arrow ends at a company's private server. The Grid adds one neutral hub that sees **robot data only** and connects the fleets to each other and to human responders.
- **Content:** The stakeholder map (spec in §6), built up in two clicks: (1) without the Grid, (2) with the Grid.
- **Layout:** A city-map zoom (§6.3) that ends on the network diagram, which fills the slide. The legend for arrow types sits at the bottom.
- **Visual assets:**
  - A Protocol Grid screenshot (dark square map) as the faint background of the diagram. *Communicates:* the hub is a real view in our prototype, not just a concept. **[TO CREATE]**
  - The vector stakeholder diagram. *Communicates:* who talks to whom. **[TO CREATE]**
- **Speaker notes:**
  - "Pedestrians share the street but have no channel to anyone. Each operator talks only to its own robots."
  - "The Grid sits in the middle. It receives route registrations and status from every robot, shares observations across companies, issues instructions, and calls a human, the operator or a technician, when a robot can't recover by itself."
  - "Crucially, it sees robots and anonymous counts, never who people are."
- **Timing:** 1:00
- **Transition:** "That changes *where* trust sits, which is our next point."

### Slide 4 — Trust dynamics and course concepts
- **Purpose:** Connect the analysis to course concepts without overloading the slide.
- **Main message:** Pedestrians delegate safety to systems they can't see. The Grid makes that delegation **accountable** and **legible**, but it also concentrates power, which raises governance questions.
- **Content:** A five-row table: concept → where it shows in our system (use the short versions from §7). Highlight the **limit** column in a contrasting colour.
- **Layout:** A table on the left two-thirds; one pull-quote on the right: "Trust should be calibrated, not maximised."
- **Visual assets:** None beyond the table. Keep it text-light: one line per cell.
- **Speaker notes:** Pick **two** concepts to say out loud: delegation/accountability and trust calibration. The table covers the rest. "Don't read the table."
- **Timing:** 0:30
- **Transition:** "Let's see it working."

### Slide 5 — Bridge: How the Grid works (video starts)
- **Purpose:** Give the audience a 15-second mental model before the video starts.
- **Main message:** **Register → Predict → Assign slot / hold → Share → Recover with humans.**
- **Content:** A five-step horizontal flow using the protocol's own terms: ROUTE REG, conflict prediction, SLOT / hold at lane entrance, OBSERVE / REPORT, incident → request → technician.
- **Layout:** One horizontal flow, five chips; the video is embedded or launched from this slide.
- **Visual assets:** Icons for each chip. **[TO CREATE]**
- **Speaker notes:** "Every robot registers its route. The Grid predicts where two will collide, gives one a time slot and holds the other at the lane entrance. Robots share what they see across companies, and when a robot is in trouble, a human comes. Here's the recording."
- **Timing:** 0:15
- **Transition:** Play the video (§4).

### Slide 6 — Live in Unity (holding slide during the walkthrough)
- **Purpose:** Prove that the recording is real and interactive, and show the operator's (Grid) perspective.
- **Main message:** The same protocol runs live, and you can move between the street and the Grid.
- **Content:** Slide title "Live: Narrow lane conflict" and the three things to watch (shown before switching to Unity): *one robot waits · the Grid shows why · both arrive*.
- **Layout:** Minimal, because it is only on screen for about 5 seconds before switching apps.
- **Visual assets:** None. The app is the visual.
- **Speaker notes:** See §5.
- **Timing:** 2:00 (including the switch)
- **Transition:** Switch back to the deck. "So what changes for the person on the sidewalk?"

### Slide 7 — Trust experience change: robot intent communication (central visual)
- **Purpose:** Answer move 4: how the experience changes for people on the street.
- **Main message:** Before: you guess. After: the robot **shows its intent**, and the Grid's decision is visible as behaviour (one waits, one goes).
- **Content:** A before/after split:
  - **Before (protocol OFF):** two robots, no shared rule, the pedestrian guesses.
  - **After (protocol ON):** a labelled close-up of one robot showing:
    - the **status label** above the robot (its ID and a WAITING… / YIELDING… status) [CONFIRMED: world-space label in Unity]
    - the **state lamp** on the lid: white = moving, teal = waiting/yielding, red = fault or no link, purple = under operator control [CONFIRMED in `EntityRenderer.cs`]
    - the label "OVERTURNED: CANNOT MOVE" / "UNDER REPAIR 46 %" for incidents [CONFIRMED]
    - the **recovery technician** tag on the human who comes to help [CONFIRMED]
  - A footnote: "In the prototype these labels are overlays standing in for an onboard display/light. A real robot would need a physical equivalent." [CONFIRMED limitation]
- **Layout:** Left 40% "Before", right 60% "After" close-up with callout lines to the lamp and label.
- **Visual assets:**
  - A Free Roam close-up screenshot of a yielding robot with its teal lamp and label. *Communicates:* intent is readable at a glance. **[TO CREATE]**
  - A close-up of an overturned robot with its red lamp and a technician. *Communicates:* there is a human path when things go wrong. **[TO CREATE]**
- **Speaker notes:** "We want to be careful here. We don't claim the Grid makes you trust robots. What changes is that you have something to *read*: a waiting robot shows teal and says it's yielding, so you know which one will move. And if one falls over, you can see that a human technician has been called. That gives people better grounds for deciding when to trust, and when not to."
- **Timing:** 0:50
- **Transition:** "We didn't start here. Testing pushed us here."

### Slide 8 — How the protocol evolved (evidence-based)
- **Purpose:** Show that the design responded to feedback, without overclaiming.
- **Main message:** Every major change traces back to a piece of feedback.
- **Content:** A horizontal timeline with the 6–7 nodes from §8, each written as "feedback → change".
- **Layout:** A single horizontal timeline, with small version chips above and feedback quotes in grey below.
- **Visual assets:** Optional thumbnails of v1 (web, 2D) next to Unity (3D) at the two ends. Screenshots of the old web builds can be taken from `prototype/v1`…`v6` without editing them. **[TO CREATE]**
- **Speaker notes:** "Our first rule was 'first to register wins'. Feedback showed that invites hoarding, so we added an anti-hoarding window. Testers couldn't *see* the protocol, so we built the Grid view and an operator role. And the professor asked that the narrow-sidewalk case show one robot yield while the other passes: that is exactly the test you just watched."
- **Timing:** 0:25
- **Transition:** "Which leaves the questions we can't answer yet."

### Slide 9 — Open questions, future work, reflection + close
- **Purpose:** Move 5, and set up useful feedback.
- **Main message:** The hard problems are governance problems, not algorithm problems.
- **Content:** 4 questions (from §10), one line of future work, and the closing story sentence.
- **Layout:** Four question cards in a 2×2 grid, with the closing sentence in a full-width band at the bottom.
- **Visual assets:** None. Text-only, so the questions stand out.
- **Speaker notes:** Read only the bolded question of each card. Close with the final story sentence (§0), then: "We'd love your feedback, especially on who should run the Grid."
- **Timing:** 0:45
- **Transition:** Open the floor for feedback.

### Slide 10 — Backup / appendix (not timed)
- **Purpose:** Answers ready for the feedback period.
- **Content:**
  - The list of 7 Protocol Tests with what each shows (§4.3 table).
  - The privacy rule: robots detect anonymous obstacle shapes, and the Grid sees robot data and anonymous counts only.
  - Testing: 3 of 5 planned external testers (T1–T3), with internal playtests not counted.
  - Known prototype limits (§10).
- **Layout:** A dense, small-type reference slide that is never presented.

---

## 4. Five-minute video: structure and shot list

### 4.1 Principle: narration and footage together
Following the professor's suggestion of *an edited recording of the team telling the story*:
- **Narration carries the story; footage proves it.** Write and record the voice-over first, then cut the footage to it.
- **One idea per segment.** Each segment opens with a 2-second lower-third title and ends on its takeaway caption.
- **Street first, then Grid.** For each protocol behaviour, show what a pedestrian sees (Free Roam), then press **Tab** to show why it happened (Protocol Grid view). That pairing is the core of the whole presentation.
- **Do not speed up footage without saying so.** If a clip is sped up, add a "2×" badge.
- **Recording tool:** a screen recorder of the team's choice. [TEAM TO CONFIRM: recorder, editor, who voices]
- **Captions:** burn them in, because the room's audio may be poor.

### 4.2 Shot list (5:00 total)

| # | Time | Segment | What to record in Unity | On-screen annotation / caption | Narration (draft) | Takeaway |
|---|---|---|---|---|---|---|
| V1 | 0:00–0:30 | The street today | Free Roam, first person, protocol **OFF** (press **P**). Find two robots meeting in a narrow stretch. If no clean standoff happens, use a title card over overhead footage instead. | "Protocol OFF: each company's own rules" | "This is West Nanjing Road, rebuilt from real map data. With no shared rule, robots from different companies just react to each other." | Without coordination, people absorb the confusion. |
| V2 | 0:30–1:10 | Meet the Grid | Press **Tab** to the Protocol Grid: the dark map, the legend, click a robot to open its panel (Position, Status, Route, Instruction). Pan slowly. | Callouts: "every robot registers its route", "robots only, no people identified" | "The City AI Supervisor Grid is a neutral layer. Every robot, whatever its company, registers its route here. The Grid sees robots and anonymous counts, never who people are." | One neutral view across all fleets. |
| V3 | 1:10–2:00 | Narrow lane conflict | Sandbox › Protocol Tests › **Narrow lane conflict** (about 16 s). Record it twice: once in the street view, once in the Grid view (Tab), and cut between them. | "Grid predicts conflict → one robot holds at the entrance → other gets a SLOT" | "Two robots approach a lane that fits one. The Grid predicts the conflict, gives one a time slot and holds the other at the entrance. One waits, one passes, and nobody is stuck in the middle." | The glitch, resolved. |
| V4 | 2:00–2:40 | Shared eyes | **Obstacle reported and shared** (about 10 s); optionally **Human report** (about 8 s). | "One robot's report reroutes every company's robots" / "A resident's report, filed through the operator" | "A van blocks the sidewalk. The first robot to see it reports it, and the Grid reroutes the others, including the other company's robots. People's reports count too." | Cooperation across competitors. |
| V5 | 2:40–3:15 | People first | **Robots among people** (about 20 s; trim to the best 25–30 s of footage). First-person view at eye height. | "People are never queued or scored" | "Through all of this, people come first. Robots slow, keep to their side, wait, and pass with clearance." | Coordination serves pedestrians, not just fleets. |
| V6 | 3:15–4:25 | When things go wrong | **Robot knockdown and human recovery** (about 25 s): the kick, the fall, the red lamp, "OVERTURNED", then Tab to the Grid, the incident popup and Console › Incidents. The script shows the operator's *Request assistance*; the technician walks in, "UNDER REPAIR … %", and the robot stands up and moves on. | "Detected by the robot → confirmed by the Grid → human dispatched only on request" | "A robot is knocked over. Its sensors report the tilt, nearby robots corroborate, and the Grid confirms an overturned robot. It doesn't identify the person. A technician is sent only when the operator asks, repairs it, and leaves. The incident stays on record." | There is always a human recovery path. |
| V7 | 4:25–5:00 | Accountability + close | **Instruction not followed** (about 8 s): the Ele.me robot ignores its reroute and is flagged as a violation. Then Console › Log/History scrolling. End card. | "The Grid checks robots. It doesn't trust them blindly." End card: project name + final story sentence. | "And the Grid doesn't blindly trust robots either. When one ignores an instruction, it is flagged for review. Every decision is logged." | Accountability is built in. |

### 4.3 Protocol Tests reference (all 7 reach their goal in the macOS build) [CONFIRMED in the 2026-12-06 audit]

| Menu name | id | Shows | Sim length |
|---|---|---|---|
| Narrow lane conflict | conflict | One waits, one passes | 16.0 s |
| Head-on in a lane | headon | Robots already inside are untangled | 10.2 s |
| Obstacle reported and shared | observe | Cross-company rerouting | 9.8 s |
| Instruction not followed | comply | Violation flagged | 8.3 s |
| Robots among people | people | Zero contacts with people | 20.0 s |
| Human report | report | Resident report reroutes robots | 7.8 s |
| Robot knockdown and human recovery | knockdown | Incident → request → technician → repair | 24.9 s |

*"Head-on in a lane" is not in the 5:00 cut. Keep it as backup footage.*

### 4.4 Recording checklist
- [ ] Use the built app (`Builds/ShanghaiTrustProtocol.app`), not the Editor, so there are no Editor overlays.
- [ ] Record full screen at the projector's aspect ratio (likely 16:9). [TEAM TO CONFIRM]
- [ ] Close other apps and turn on Do Not Disturb.
- [ ] Record each test 2–3 times and keep the cleanest take.
- [ ] Keep people at moderate density for first-person shots. Frame hitches were seen at 2,000 people [CONFIRMED limitation].
- [ ] Watch for overlapping robot labels when robots bunch up [CONFIRMED limitation]. Pick angles where the labels are readable.

---

## 5. Two-minute live demo plan (user presents)

**Before the session:** have the app open in Free Roam, protocol ON, at moderate density, already focused, with the deck in another full-screen space. Do **not** cold-launch the app on stage.

| Time | Action | What to say / point at |
|---|---|---|
| 0:00–0:15 | Switch to the app; Free Roam first person on the street. | "This is live. You're a pedestrian on West Nanjing Road; yellow is Meituan, blue is Ele.me, used purely as examples." |
| 0:15–0:45 | Open Sandbox › **Protocol Tests** › **Narrow lane conflict**. Watch from the fixed spot. | Point at the lamps: "That one just went **teal**. It's waiting. The label says why." |
| 0:45–1:20 | Press **Tab** → Protocol Grid (the Console opens with the Grid in the demo). Click the waiting robot to open its panel. | "This is the operator's view. Here's the instruction: *hold at the lane entrance*, and the other robot holds the time slot. Same moment, two perspectives." |
| 1:20–1:45 | Tab back to the street as the waiting robot proceeds. | **Link the two views:** "What the Grid decided up there is exactly what you just saw down here: one waits, one goes." |
| 1:45–2:00 | Exit the demo (Exit button). Switch back to the deck. | "And that's the change we care about, which brings us to the person on the sidewalk." |

**What NOT to do live:** don't increase people to 2,000, don't run the knockdown test (it is the longest, at about 25 s, and is already in the video), and don't toggle the protocol OFF mid-test (P is disabled while a test runs).

**Backup plan, in order:**
1. **The app freezes or won't focus:** play a pre-cut 2-minute clip of this exact walkthrough, embedded on Slide 6 as a hidden backup. **[TO CREATE]**
2. **The video fails too:** use three screenshots on the backup slide: street with teal lamp → Grid panel showing the instruction → street with both robots through.
3. **Laptop failure:** a second laptop with the build and deck copied, or the deck and video on a USB stick / cloud. [TEAM TO CONFIRM: second machine; the macOS build only runs on a Mac, and the Windows build is untested]

---

## 6. Stakeholder map recommendations

### 6.1 Nodes

| Stakeholder | Owns | Talks to the Grid? | Shares | Decides | Accountable for | Trust gap |
|---|---|---|---|---|---|---|
| **Pedestrians / residents** | nothing in the system | Indirectly, by filing a report through the operator (in the prototype the report is filed via the operator) [CONFIRMED: `report` test] | Reports of problems | Where to walk, whether to step around | Their own conduct | Can't see robot intent or who is responsible |
| **Delivery companies** (illustrative: Meituan, Ele.me) | Their robots, firmware, routing | Yes: route registration, status | Routes, robot status, observations | Fleet strategy; whether firmware obeys | Their robots' behaviour; diagnosing faults | Competitors don't share data with each other by default |
| **Delivery robots** | — | Yes | Position, status, obstacle observations (anonymous shapes only) | Local movement within Grid instructions | — (they are agents, not accountable parties) | Their intent is opaque to people |
| **City AI Supervisor Grid** (neutral; operated by the city [ASSUMPTION: the proposal frames it as city-mandated]) | The coordination rules | — | Instructions, slots, holds, reroutes, shared observations | Who goes first; reroutes; flags violations | Fair, logged decisions | Concentrated power: who audits it? |
| **Grid operator / Inspector** (the player role) | — | Uses it | Requests for assistance, holds, escalations | When to call for human help | Responding to incidents | Workload; human error |
| **Recovery technician / human responders** (网格员 / Public Security for offline robots) | — | Dispatched by request | Repair status | How to fix on site | Physical recovery | Who funds and staffs them [UNDECIDED, handoff §7.7] |

### 6.2 Arrows (diagram conventions)
- **Solid arrow:** data flow (robot → Grid: route registration, status; Grid → robot: instruction).
- **Dashed arrow:** human request or report (pedestrian → operator → Grid; operator → technician).
- **Double-headed grey arrow:** company ↔ its own robots (private).
- **Red dotted line:** accountability ("answers to"): companies → Grid for violations; Grid → city/public [ASSUMPTION; governance undecided].
- **Crossed-out arrow:** what does *not* flow: no personal identity from people to the Grid. Show this explicitly; it is a key design rule.

### 6.3 City-map zoom narrative (Slide 3 build)
1. **City:** an outline of Shanghai with a pin on West Nanjing Rd. "A dense shopping street."
2. **Street:** the Unity overhead view of the same area, with yellow and blue robots moving. "Many fleets, one sidewalk."
3. **Lane:** zoom into one narrow lane, where two robots face each other. "Here is where it breaks."
4. **Network:** fade the map to 20% opacity and draw the stakeholder diagram on top. The Grid appears in the centre last.

[TEAM TO CONFIRM: the zoom can be done with PowerPoint Morph or as a short video clip.]

---

## 7. Course concepts (only where they genuinely apply)

| Concept | What it means here | Where it appears in our system | How the Grid addresses it | Limits |
|---|---|---|---|---|
| **Delegation** | Pedestrians and cities hand street-level decisions to autonomous robots. | Robots move on their own; the Grid assigns slots and holds. | It moves "who goes first" from private firmware to a shared, inspectable rule. | People never chose to delegate; they simply share the street. |
| **Accountability** | Someone must answer when a robot misbehaves or fails. | `comply` test: violation flagged; incidents stay in history; company notified and acknowledges. | Logged decisions; the operator, company and technician each have a defined step. | Who sanctions a violating company is undecided. |
| **Transparency / trust calibration** | People should trust robots as much as they deserve, no more and no less. | State lamp, status labels, technician tag; Grid view for operators. | It makes intent and state visible so people can calibrate. | The prototype's labels are overlays; a real robot needs physical displays, and people may ignore them. |
| **Shared commons / governance** | The sidewalk is a public commons that competing firms use. | Time slots with an anti-hoarding claim window; people-first rule. | It prevents one fleet from monopolising narrow lanes by registering early. | Priority weights are illustrative; who sets them is undecided (handoff §7.6). |
| **Human oversight** | Humans stay in the loop for decisions automation can't handle. | Request-only technician dispatch; operator Hold/Resume/Escalate; offline robots cleared by humans. | Automation detects; a human decides to dispatch. | It depends on staffed responders; real response times are unknown. |

---

## 8. Protocol evolution timeline (evidence only)

All dates are 2026. Sources: `shanghai-trust-protocol.md`, `PROJECT_MEMORY.md`, `Unity_Migration/UNITY_IMPLEMENTATION_PROGRESS.md`.

| # | When | Feedback / trigger | Change |
|---|---|---|---|
| 1 | Proposal | — | Rule: the earliest registration wins priority. |
| 2 | After Prof. Rong's feedback on the proposal | Early registration invites hoarding. | Yield-cost priority plus **anti-hoarding** (claims at most about 3 min ahead). |
| 3 | Nov 17: v1 → v2 → v3 | External testers T1, T2 (e.g. unclear controls, no goal). | Walkable controls, onboarding; v3 adds the Yield / Escalate / Do Nothing choice. |
| 4 | v4 → v5.1 | Tester T3; internal playtest; Sandbox review. | Levels, wrong choices fail visibly, a marshal clears the robot; collisions; 6 streets. |
| 5 | Nov 18–19 office hours | The protocol was invisible; the player role was weak; the Grid should prevent jams proactively. | v6: Inspector role, **Protocol Grid view**, Protocol ON/OFF, deterministic rules (no LLM), real West Nanjing Rd map. |
| 6 | Nov 21 walkthrough | Make the narrow-sidewalk case show one robot yielding while the other passes; make ON vs OFF obvious; the prototype must explain itself. | Scenario scripts; self-explaining panels. |
| 7 | Nov 30 → Dec 6: Unity | Need for a convincing, explorable city. | 3D Free Roam + Grid; headless-verified core; request-only technician dispatch; knockdown test; Protocol Tests of 30 s or less; final audit. |

*Testing disclosure:* 3 of 5 planned external testers completed (T1–T3). Internal playtests are not counted as external testing. [CONFIRMED]

---

## 9. Trust experience change: framing guidance

- **Central visual:** robot intent communication (Slide 7).
- **Wording to use:** "makes intent legible", "gives people grounds to calibrate trust", "a visible human recovery path".
- **Wording to avoid:** "builds trust", "people trust the robots", "safe", "proven". We have no user-feedback data on trust after the change.
- **Be upfront about what is a stand-in:**
  - Unity shows intent with world-space labels and a lid lamp.
  - The proposal's onboard route display and the QR code that pedestrians could scan existed only in the web prototypes (v1–v5). The Unity build has no pedestrian-facing reporting interface; reports are filed through the operator. [CONFIRMED]

---

## 10. Open questions and reflection (Slide 9 candidates; choose 4)

1. **Who runs the Grid, and who audits it?** A city agency, a consortium of operators, or a third party? [UNDECIDED]
2. **Who sets the priority weights,** and how are they made public? (They are illustrative today.) [handoff §7.6]
3. **Who funds and staffs human recovery** (网格员 / Public Security), and how fast can they respond? [§7.7]
4. **How should the system handle false or prank reports** from the public? [§7.8]
5. **Would people actually read** robot lamps and labels on a busy street? This needs real user testing.
6. **Privacy at scale:** can "robots only, anonymous counts" survive pressure to add cameras or identities?

**Future work (one line):** physical intent displays, more external testers (2 remaining), governance design, and testing at real pedestrian densities.

**Reflection prompt for the closing speaker:** What surprised the team most? [TEAM TO CONFIRM: a genuine team reflection; do not script one.]

**Known prototype limits (backup slide):** frame hitches in first person at 2,000 people; robot labels can overlap when robots are close; Windows build and other resolutions untested; the protocol name is not final. [CONFIRMED in the 2026-12-06 audit]

---

## 11. Asset checklist

| Asset | Status | Notes |
|---|---|---|
| Unity macOS build | ✅ Exists | `Builds/ShanghaiTrustProtocol.app`; audited Dec 6 |
| 7 Protocol Tests | ✅ Exist | All reach their goal (§4.3) |
| Editor renders (variety, characters, views) | ✅ Exist (temporary) | `ShanghaiTrustProtocol/Temp/STPVarietyCheck.png`, `STPCharacterCheck.png`, `STPView1-4.png`. Temp/ can be wiped by Unity, so copy them out if wanted. |
| Web prototypes v1–v6 | ✅ Exist | `prototype/`, for timeline thumbnails (screenshot them only; never edit) |
| Proposal, testing log, history | ✅ Exist | `source-material/proposal.txt`, `shanghai-trust-protocol.md` §8.1 |
| Hook image (Slide 1) | ⬜ To create | Free Roam, narrow lane, eye level |
| Glitch strip (Slide 2) | ⬜ To create | OFF footage or an illustration (label it as such) |
| Stakeholder diagram + city zoom (Slide 3) | ⬜ To create | Spec in §6 |
| Five-step icon flow (Slide 5) | ⬜ To create | |
| Intent close-ups (Slide 7) | ⬜ To create | Teal yielding robot; red overturned robot + technician |
| Timeline graphic (Slide 8) | ⬜ To create | §8 |
| Voice-over script | ⬜ To write | Draft lines in §4.2 |
| 5-minute video | ⬜ To record + edit | §4 |
| Backup 2-minute demo clip + 3 screenshots | ⬜ To create | §5 |
| Professor's guideline document / discussion notes | ❓ Not in the project folder | [TEAM TO CONFIRM against this plan] |

---

## 12. Slide ownership by content area (no names assigned)

| Role | Slides / items | Notes |
|---|---|---|
| **Narrative lead** | 1, 2, closing line on 9 | Opens and closes the talk |
| **Analysis lead** | 3, 4; stakeholder diagram | |
| **Demo lead** (the user) | 5, video, 6 (live), backup clip | Already confirmed by the user |
| **Trust & Reflection lead** | 7, 8, 9 | |
| **Design / visual-system lead** | Template, all diagrams, final polish | Can be combined with another role |

[TEAM TO CONFIRM: number of team members and who takes each role. An earlier tentative team roadmap is in `shanghai-trust-protocol.md` §8.3 and may be out of date.]

---

## 13. Visual style guide

**Principle:** the deck should look like the app, so the switch to the live demo feels seamless.

- **Typography:** one sans-serif family (for example Inter, or the system sans). Titles 36–40 pt bold; body 20–24 pt; captions 14–16 pt. For Chinese terms (网格员), use a CJK sans such as Noto Sans SC or PingFang SC.
- **Palette** (from the app; hex values are approximations of the code's colours):

| Role | Colour | Hex |
|---|---|---|
| Meituan (illustrative) | yellow | `#D99A00` [CONFIRMED in code] |
| Ele.me (illustrative) | blue | `#1677FF` [CONFIRMED in code] |
| Waiting / yielding (lamp) | teal | `#0F948A` |
| Fault / no link (lamp) | red | `#DB2626` |
| Operator control (lamp) | purple | `#994CE6` |
| Technician | orange | `#FA7317` |
| Moving (lamp) | white | `#FFFFFF` |

- **Backgrounds:**
  - **Dark** (sample the Protocol Grid background from a screenshot) for Grid, analysis and demo slides.
  - **Light/white** for the street, story and trust slides, matching Free Roam's daylight.
  - The switch from light to dark signals "street view" versus "system view".
- **Diagram conventions:** as in §6.2. Rounded-rectangle nodes; the Grid node is always in the centre and is the only filled dark node; company colours are used only for company nodes and robots.
- **Image treatment:**
  - Use full-bleed screenshots with no drop shadows.
  - Callouts are 2 px lines with a white halo and a short label.
  - Crop out the OS menu bar.
  - Mark every non-app image as "illustration".
- **Layouts:** max 3 bullet points per slide; one idea per slide; no slide numbers on the hook slide.
- **Colour use:** never rely on colour alone. Pair the lamp colours with their words ("teal = waiting") for colour-blind viewers.

---

## 14. Final handoff checklist

**Content**
- [ ] The team confirms the five-move order and the 12:00 schedule (§2).
- [ ] The team confirms the **final protocol name**: "City AI Supervisor Grid" is used here, and handoff §7.1 lists alternatives. [TEAM TO CONFIRM]
- [ ] Check this plan against the professor's guideline document and discussion notes (not in the project folder).
- [ ] Decide whether to show protocol-OFF footage, or an illustration labelled as such.
- [ ] Pick the 4 open questions for Slide 9.
- [ ] Choose the role owners (§12).

**Production**
- [ ] Voice-over script finalised → recorded → video edited to 5:00 ± 5 s, with captions.
- [ ] All [TO CREATE] assets in §11 made.
- [ ] Deck built to the style guide (§13); speaker notes pasted in from §3.
- [ ] Backup clip and screenshots embedded (§5).

**Rehearsal**
- [ ] A full timed run-through hits 12:00; the live demo is practised at least 3× on the presentation laptop.
- [ ] Display mirroring/extension tested; the app and deck are in separate full-screen spaces.
- [ ] Audio for the video tested on the room's system. [TEAM TO CONFIRM: room setup]

**Honesty pass (do this last)**
- [ ] No claim of deployment, partnership, measured trust gains or statistics.
- [ ] Meituan/Ele.me are labelled "illustrative".
- [ ] Overlays are described as stand-ins for physical displays.
- [ ] Tester count stated as 3 of 5 external.
