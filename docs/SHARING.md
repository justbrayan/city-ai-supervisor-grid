# Sharing kit — Shanghai Trust Protocol (playable prototype)

*Prepared 2026-12-06. The repository stays **private** and nothing is public until the team approves it. This page holds
everything needed to share the prototype later.*

## Name and one-line description

**Shanghai Trust Protocol — City AI Supervisor Grid**

> A Unity simulation of competing delivery-robot fleets sharing the sidewalks of West Nanjing Road, Shanghai, coordinated by
> a neutral City AI Supervisor Grid that makes robot behaviour predictable, accountable and readable, without identifying people.

## Short description (for an email or a course page)

Autonomous delivery robots are entering shared public spaces, but when multiple systems operate independently, people are left
dealing with the confusion. Our City AI Supervisor Grid proposes a way to coordinate those systems while making their behavior
more understandable to the people sharing the street. In this prototype you can:
- walk the street in first person;
- switch to the Grid's view of every robot;
- run seven short Protocol Tests (narrow-lane conflict, shared obstacle reports, people-first behaviour, robot knockdown and
  human recovery, and more);
- experiment freely in the Sandbox.

It is a course simulation, not a deployed system. Meituan and Ele.me appear only as illustrative operators.

## Overview images

- `Unity_Migration/ui-redesign/protocol-grid-console.jpg`: the Protocol Grid view with the City Grid Console (1456 × 819).
- `Unity_Migration/ui-redesign/free-roam-sandbox.jpg`: Free Roam with the Sandbox panel (1456 × 819).

*These were captured on 2026-12-02. Later changes were small (they restored the original block-style pedestrian figure and moved
some popups), so the screenshots still represent the app. Take fresh ones before a public release.*

## Important features

See the "Main features" section of the root `README.md`. Every item listed there is implemented and was checked in the macOS
player (final audit: `Unity_Migration/FINAL_AUDIT_2026-12-06.md`).

## How people get the prototype

**Recommended: macOS desktop build, distributed as a zip on a private GitHub Release** (see the decision record below).

1. Download `ShanghaiTrustProtocol-macOS-arm64.zip` from the repository's Releases page. This requires access to the private
   repository; for people outside it, the team must choose a host (for example a course drive). [TEAM TO DECIDE]
2. Unzip it, then **right-click `ShanghaiTrustProtocol.app` → Open → Open**. The app is not notarised, so macOS asks once. If
   macOS says the app "is damaged", run `xattr -dr com.apple.quarantine ShanghaiTrustProtocol.app` in Terminal and open it again.
3. Press **H** in the app for the full controls. Quick start:
   - **WASD** walk, **mouse** look;
   - **Tab** Grid view;
   - **B** Sandbox → *Protocol Tests* for the scripted demonstrations;
   - **C** Console.

Requirements: a Mac with **Apple silicon (M1 or later)**. The build is arm64 only; Intel Macs and Windows are not supported by
this build.

## Decision record: desktop vs WebGL

| | macOS desktop build | WebGL (browser) |
|---|---|---|
| Works today | **Yes.** Built from the final source and tested in the player (see below) | **No.** Not buildable as-is |
| Install needed | Unzip, then right-click → Open once | None (browser link) |
| Reach | Apple-silicon Macs only | Any modern desktop browser |
| Performance | Good; hitches only at 2,000 people in first person | Untested; would be lower (single-threaded WebAssembly, browser memory limits) |
| Hosting | Zip file (GitHub Release or a drive) | Static web host (e.g. GitHub Pages, which needs approval) |

**Why WebGL was not built** (checked, not assumed):
1. The Unity **WebGL Build Support module is not installed**. Only Mac Build Support is present under
   `/Applications/Unity/Hub/Editor/6000.6.11f1/PlaybackEngines`. Installing it needs several GB, and this machine has under 5 GB free.
2. The simulation reads its map with synchronous `File.ReadAllText(Application.streamingAssetsPath/...)`
   (`Assets/Scripts/Unity/SimulationRunner.cs`). In WebGL, StreamingAssets is a URL, not a file path, so the map would not load
   **without a code change** (an async `UnityWebRequest` loader). That change was out of scope: the simulation was not to be modified.

**If the team wants a browser version later:**
- install the WebGL module;
- replace the map loading with `UnityWebRequest`; this is the only known code change needed;
- build, and test performance at moderate crowd sizes;
- then host it after approval.

**Recommendation:**
- Use the **macOS build** for the professor and classmates now.
- Use a **screen recording** (the presentation video) for anyone without an Apple-silicon Mac.
- For broad access later, consider WebGL after the loader change above.

## Release verification (2026-12-06)

- **Build:** `ShanghaiTrustProtocol-macOS-arm64.zip` (27 MB), built from the final source (no source file is newer than the build).
  It is attached to the private GitHub Release `v1.0-final`. SHA-256
  `b459b1f7098a113ba4178199b8fa4d62e81bbcd4fd0f945d00bc572161dd71b2`, which matches GitHub's digest.
- **Automated test in the player** (built-in audit probe, M4 Mac, 1600×900): all 7 Protocol Tests met their goals, each run
  twice; leaving a test early cleaned up every time; 4× Reset Simulation with flat memory (336 meshes); 0 errors logged.
  First person: 1,000 people averaged 368 fps with no frame over 50 ms; 2,000 people averaged 153 fps with occasional hitches.
- **Clean clone from GitHub:** Unity 6000.6.11f1 opened it, resolved the packages, compiled with no errors, and passed 9 of 9 EditMode
  tests. The clone's `Assets/`, `ProjectSettings/` and `Packages/` are byte-identical to the working project.
- **Manual play-through on another person's Mac** (Gatekeeper prompt, controls): not done yet. [TEAM TO DO]

## Attribution and third-party credits

| Item | Licence / terms | Status |
|---|---|---|
| Map data | © OpenStreetMap contributors, ODbL 1.0 (shown in the app) | OK |
| Inter font | SIL Open Font License 1.1 (licence file included) | OK |
| Tabler Icons | MIT (licence file included) | OK |
| Character models and animations (`Assets/Resources/Characters/*.fbx`) | Mixamo (Adobe), under Mixamo's terms. These allow use in projects but not redistributing the raw files as standalone assets. | **Check before making the source repository public** (the built app is fine) |
| Delivery-robot model (`Assets/Resources/Robots/DeliveryBot.fbx`) | Supplied to the team; source unknown | **Confirm the source and licence before any public release** |

## Known limitations

- The macOS build is arm64 only and not notarised; Windows, Intel Macs and other resolutions are untested.
- Frame hitches in first person at the maximum crowd (2,000 people); robot labels can overlap when robots bunch together.
- Robot intent is shown with on-screen labels and a lamp on the robot; there is no pedestrian-facing reporting interface.
- Priority weights and timings are illustrative.
- External user testing: 3 of 5 planned testers, on the earlier browser prototypes.

## Not done (needs the team's approval)

- Making the repository public, publishing a public download, or enabling GitHub Pages.
- Choosing a host for people without access to the repository.
