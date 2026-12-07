# Shanghai Trust Protocol — City AI Supervisor Grid

**A Unity simulation of competing delivery-robot fleets sharing the sidewalks of West Nanjing Road, Shanghai, coordinated by a
neutral City AI Supervisor Grid.**

▶ **Play in your browser:** https://justbrayan.github.io/city-ai-supervisor-grid/ (no download; about 10 MB; desktop browser with keyboard and mouse) <!--WEBSTATUS-->
· **macOS app (Apple silicon):** [Releases](https://github.com/justbrayan/city-ai-supervisor-grid/releases)

![The Protocol Grid view: every robot's registered route and the City Grid Console](website/images/grid.jpg)

A course prototype by a student team at NYU Shanghai. It is a **simulation, not a deployed system**. Meituan (yellow) and Ele.me
(blue) appear only as illustrative operators; neither company is involved in or endorses the project.

## The problem

Delivery robots are entering shared public spaces, and each company runs its own fleet with its own private rules. When two
robots from different companies meet in a narrow lane, they stop, inch forward and freeze. Neither robot is broken; nothing
coordinates them. The people sharing the sidewalk are left to guess which one will move, and nobody is clearly responsible
when something goes wrong.

## The City AI Supervisor Grid

A neutral coordinating layer that every fleet connects to. **It sees robot data and anonymous counts only, never people's
identities.**

- **Route registration:** every robot registers its route before it uses the sidewalk.
- **Conflict prediction and time slots:** the Grid predicts where two robots would meet in a lane that fits only one. It gives one a
  time slot and holds the other at the lane entrance. A claim window (no slots too far ahead) stops fleets hoarding lanes.
- **Untangling and rerouting:** it backs out robots that are already head-on, and reroutes around blocked or congested sidewalks.
- **Shared observations:** an obstacle reported by one robot, or by a resident through the operator, reroutes every fleet,
  competitors included.
- **Compliance:** it checks that robots follow their instructions and flags the ones that don't. Every decision is logged.
- **People first:** robots slow, keep to their side, wait and pass with clearance. People are never queued or scored.
- **Incidents and human recovery:**
  - Faults and knock-overs are reported, and the company is notified and diagnoses.
  - A **recovery technician** is dispatched only when the operator requests one.
  - Robots that lose contact are shown at their last known position.

Robot intent is visible on the street: a lamp on each robot (white moving, teal waiting / yielding, red fault, purple under
operator control) and a short status label above it.

## Features

- **Shanghai street map:** about 0.9 × 1 km around West Nanjing Road, from OpenStreetMap: streets, sidewalks, crossings, signals,
  bike lanes and 3D building footprints.
- **Delivery robots:** two illustrative fleets doing pickups and drop-offs (up to 40 robots and 40 orders).
- **People and vehicles:** up to 2,000 pedestrians, car traffic with signals, and bicycles.
- **Free Roam:** walk the city in first person, or switch to an overhead map.
- **Protocol Grid and Console:** the Grid's view of every robot, plus an operator console.
- **Sandbox:** spawn robots and people, trigger 10 event types, and change settings.
- **Protocol Tests:** 7 scripted demonstrations of 30 seconds or less.

### Modes

| Mode | Open with | What it is |
|---|---|---|
| **Free Roam** | (start) | Walk the sidewalks as an invisible observer; `O` switches to an overhead map. |
| **Protocol Grid** | `Tab` | What the Grid knows: registered routes, lane status, robots at their last report. Click a robot for its report and operator actions (request assistance, update status, review route, hold / resume, escalate, history). |
| **Console** | `C` | The City Grid Console: Incidents, Robots, Grid, Recovery, Log and Operator tabs. |
| **Sandbox** | `B` | Change the physical city: robots, people, events, settings and restart. |
| **Protocol Tests** | `B` → Protocol Tests | Narrow-lane conflict · head-on in a lane · obstacle reported and shared · instruction not followed · robots among people · human report · robot knockdown and human recovery. |

![Free Roam with the Sandbox panel](website/images/sandbox.jpg)

## Controls

| Key | Action |
|---|---|
| `W` `A` `S` `D` / arrow keys | Walk (first person) · pan (overhead map) |
| Mouse | Look around · hold the **right button** to look while a panel is open |
| `Shift` | Run |
| `O` | First person ⇄ overhead map (scroll to zoom, right-drag to pan) |
| `Tab` | Free Roam ⇄ Protocol Grid view |
| `B` · `C` | Sandbox · Console |
| `P` | Grid protocol on / off (not during a Protocol Test) |
| `Space` · `1` `2` `4` | Pause · simulation speed |
| `M` · `H` · `Esc` | Minimap · controls guide · free the mouse |

## Technology

| | |
|---|---|
| Engine | **Unity 6000.6.11f1** (Unity 6), built-in render pipeline, IMGUI interface |
| Language | C#. The simulation core (`Assets/Scripts/Core`) is engine-independent |
| Packages | `com.unity.test-framework` (1.4.5 requested; Unity 6000.6 resolves 1.8.0) and built-in modules (see `Packages/manifest.json`) |
| Platforms | macOS standalone and WebGL (browser) |
| Tests | Unity EditMode tests; a headless .NET runner for the core (`ShanghaiTrustProtocol/Headless`) |
| Map pipeline | OpenStreetMap → JSON with `tools/osm/build_map.py` (Python standard library) |

## Open and run the project

1. Clone the repository:
   ```bash
   git clone https://github.com/justbrayan/city-ai-supervisor-grid.git
   ```
2. Install **Unity 6000.6.11f1** with Unity Hub. To build players, also add the **Mac Build Support** and/or **WebGL Build Support** modules.
3. In Unity Hub, choose **Add → Add project from disk** and select the **`ShanghaiTrustProtocol/`** folder (not the repository root).
   The first open resolves packages and rebuilds `Library/`, which takes a few minutes.
4. Open **`Assets/Scenes/FirstSlice.unity`** (the only scene) and press **Play**. The map loads from `Assets/StreamingAssets/Map`.

**Builds:** use the menu **STP → Build macOS Player** or **STP → Build WebGL (browser)**. Output goes to `Builds/` next to
the project.

**Tests:**
- In Unity: *Window → General → Test Runner → EditMode*.
- Without Unity: run
  ```bash
  dotnet run --project ShanghaiTrustProtocol/Headless/Runner -- ShanghaiTrustProtocol/Assets/StreamingAssets/Map
  ```
  This needs a .NET SDK.

## Project structure

```
ShanghaiTrustProtocol/          the Unity project (open this folder)
  Assets/Scenes/                FirstSlice.unity
  Assets/Scripts/Core/          engine-independent simulation: Map, Nav, Sim (robots, people, traffic, incidents,
                                Protocol Tests), Grid (the City AI Supervisor Grid)
  Assets/Scripts/Unity/         rendering, cameras, HUD, Protocol Grid view, Console, Sandbox
  Assets/Scripts/Editor/        editor tools (STP menu: builds, previews, importers)
  Assets/Resources/             robot model, shader, UI fonts and licences
  Assets/StreamingAssets/Map/   map data used at runtime
  Assets/Tests/EditMode/        Unity tests
  Headless/                     .NET runner and tests for the core
website/                        the project's landing page (deployed on GitHub Pages)
Unity_Migration/, docs/         design, migration and audit documents; presentation blueprint; sharing kit
data/osm/, tools/osm/, map.osm  OpenStreetMap source data and converter
prototype/, archive/, tests/    the earlier browser prototypes (v1–v6) and their tests
PROJECT_MEMORY.md, shanghai-trust-protocol.md   design history, decisions and open questions
```

## Known limitations

- Tested on macOS (Apple silicon): the desktop app, and the browser version in a Chromium-based browser (December 2026).
  Windows, Intel Macs, Firefox and Safari are untested. Phones are not supported.
- The browser version is slower than the desktop app with large crowds. The desktop app has occasional frame hitches at
  2,000 people.
- Robot labels can overlap when robots bunch together.
- Robot intent is shown with on-screen labels and a lamp. There is no pedestrian-facing reporting app; resident reports are filed
  through the operator.
- Priority weights and timings are illustrative, not calibrated to real-world data.

## Credits and licences

- Map data © [OpenStreetMap contributors](https://www.openstreetmap.org/copyright), available under the ODbL 1.0.
- [Inter](https://rsms.me/inter/) font (SIL Open Font License 1.1) and [Tabler Icons](https://tabler.io/icons) (MIT). The licence
  files are in `ShanghaiTrustProtocol/Assets/Resources/UI/`.
- Delivery-robot model supplied to the project team.
- Optional animated character files (Mixamo) are **not included** in this repository. The simulation uses its own block-style
  figures and does not need them.

**No licence is granted yet.** You may view and run this project, but all rights are reserved by the authors until a licence is
added.
