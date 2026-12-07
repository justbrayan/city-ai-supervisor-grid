// Unity entry point: loads the map files from StreamingAssets/Map, creates the shared Simulation, steps it at a fixed
// 0.05 s (speed 1× / 2× / 4×, pause) and lets the renderers draw it. Rendering never changes simulation state.
// Free Roam opens in FIRST-PERSON: the player is a ghost walker (STP.Core.Sim.PlayerWalker) the simulation never sees.
// Keys (ignored while a text field has focus): [H] controls guide, [B] Sandbox, [C] Console, [O] first-person / overhead,
// [Tab] Free Roam / Protocol Grid, [P] protocol, [Space] pause, [1/2/4] speed, [M] minimap, [V] map check, [Esc] free the mouse.
using System.IO;
using STP.Core;
using STP.Core.Map;
using STP.Core.Sim;
using UnityEngine;

namespace STP.Unity
{
    public enum ViewMode { FreeRoam, ProtocolGrid }   // Free Roam = the whole physical city; Protocol Grid = only what robots reported

    public sealed class SimulationRunner : MonoBehaviour
    {
        public int Seed = 7;
        [Tooltip("On: the complete imported West Nanjing Rd map (default, all modes). Off: the small first-slice test fixture.")]
        public bool FullMap = true;
        public int Robots = 3;
        public int People = 60;
        [Tooltip("Full map: V6 continuous orders from every restaurant (fleet up to 24, 14 on the street). Off: one test restaurant.")]
        public bool ContinuousOrders = true;
        [Tooltip("City Grid protocol ON (shared coordination) or OFF (each robot alone). [P] toggles it while running.")]
        public bool ProtocolOn = true;
        public float SpeedMultiplier = 1;
        public bool Paused;
        public ViewMode View = ViewMode.FreeRoam;
        [Tooltip("V6 evDefaults: random Sandbox events (crowds, vans, faults…) every 20–35 s in Free Roam. Sandbox → Events.")]
        public bool RandomEvents = true;
        public bool FirstPerson = true;
        [Range(0.25f, 2f)] public float WalkSpeed = 1;         // × SimConfig.PlayerWalkSpeed (4.2 m/s; Shift 14 m/s)
        [Range(0.2f, 8f)] public float MouseSensitivity = 2;
        public Simulation Sim { get; private set; }
        /// <summary>Protocol Tests (Sandbox): the scene this runner plays live instead of Free Roam (null = Free Roam).</summary>
        [HideInInspector] public string SceneId; [HideInInspector] public bool SceneOn = true;
        /// <summary>The view a Protocol Test starts in (chosen in Sandbox → Protocol Tests); switching later never restarts it.</summary>
        [HideInInspector] public ViewMode SceneView = ViewMode.FreeRoam;
        public ProtocolScene Scene { get; private set; }
        public PlayerWalker Player { get; private set; }
        public CameraController Cam { get; private set; }
        public STP.Core.Map.MapValidationReport Validation { get; private set; }
        double acc;
        /// <summary>[UNITY CHANGE] During a Protocol Tests demonstration the viewer is locked at the scene's observation point:
        /// WASD / overhead pan and the Sandbox / Console are off; mouse look (and the Grid view, Tab) stay on.</summary>
        public bool Locked => Scene != null;
        /// <summary>The demonstration's fixed elevated observation point (null outside a demonstration).</summary>
        public ProtocolScene.Observation Obs { get; private set; }
        /// <summary>Completed demonstrations this session (kept across replays and returns to Free Roam), newest last.</summary>
        public static readonly System.Collections.Generic.List<SceneResult> DemoRecords = new System.Collections.Generic.List<SceneResult>();
        bool recorded;

        public static MapSources LoadSources()
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            // [UNITY CHANGE 2026-12-06] Browser build only: StreamingAssets is a URL there, not a folder, so File.ReadAllText cannot
            // reach it. Editor/BuildWebGL.cs copies the same map files into Resources/MapData for the WebGL build; the data and
            // everything downstream are unchanged. Desktop players and the Editor keep reading StreamingAssets below.
            string R(string n) { var a = Resources.Load<TextAsset>("MapData/" + n); return a != null ? a.text : null; }
            return new MapSources
            {
                StreetNetwork = R("street-network"), PedestrianNetwork = R("pedestrian-network"), Buildings = R("buildings"),
                Businesses = R("businesses"), Metadata = R("map-metadata"), LandUse = R("landuse")
            };
#else
            string dir = Path.Combine(Application.streamingAssetsPath, "Map");
            return new MapSources
            {
                StreetNetwork = File.ReadAllText(Path.Combine(dir, "street-network.json")),
                PedestrianNetwork = File.ReadAllText(Path.Combine(dir, "pedestrian-network.json")),
                Buildings = File.ReadAllText(Path.Combine(dir, "buildings.json")),
                Businesses = File.ReadAllText(Path.Combine(dir, "businesses.json")),
                Metadata = File.ReadAllText(Path.Combine(dir, "map-metadata.json")),
                LandUse = File.Exists(Path.Combine(dir, "landuse.json")) ? File.ReadAllText(Path.Combine(dir, "landuse.json")) : null   // land-use areas (placeholder blocks)
            };
#endif
        }

#if UNITY_WEBGL && !UNITY_EDITOR
        static bool webSensSet;   // browser build: the lower default is applied once per page load
#endif
        void Awake()
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            // [UNITY CHANGE 2026-12-07] Browsers report larger mouse movements than the desktop player, so the browser build
            // starts at a lower default (desktop 2). Still adjustable in Sandbox › Settings; a Restart keeps the viewer's value.
            if (!webSensSet) { webSensSet = true; MouseSensitivity = 0.8f; }
#endif
            var cfg = new SimConfig { Seed = Seed, ContinuousOrders = FullMap && ContinuousOrders, RandomEvents = FullMap && RandomEvents };
            if (!string.IsNullOrEmpty(SceneId))   // [2026-12-05] a scene object serialises an unset id as ""
            {   // a Protocol Tests scene: the same map pipeline and simulation as Free Roam, scripted by Core/Sim/ProtocolScenes.cs
                var full = STP.Core.Map.MapLoader.Load(LoadSources(), cfg.Dims);
                // [UNITY CHANGE] a menu demonstration starts from the fixed demo world (ProtocolDemos: same seed, only the scene's own
                // robots / van / people, no cars, no random events), protocol ON
                if (ProtocolDemos.IsDemo(SceneId)) { Sim = ProtocolDemos.NewSim(full); SceneOn = true; }
                else Sim = ProtocolScene.NewSim(full, Seed);
                ProtocolOn = SceneOn; Scene = new ProtocolScene(SceneId, SceneOn, Sim, ProtocolDemos.IsDemo(SceneId));   // demonstration mode: ends when shown, ≤ 30 s
            }
            else
            {
                Sim = FullMap ? Simulation.CreateFullMap(LoadSources(), cfg, new FirstSliceSpec { Robots = Robots, People = People })
                              : Simulation.CreateFirstSlice(LoadSources(), cfg, new FirstSliceSpec { Robots = 1, People = 12 });
                Sim.SetProtocol(ProtocolOn);
            }
            Validation = STP.Core.Map.MapValidation.Run(Sim);
            if (Validation.Ok) Debug.Log("[STP] Map validation\n" + Validation); else Debug.LogWarning("[STP] Map validation\n" + Validation);
            var map = gameObject.AddComponent<MapRenderer>(); map.Build(Sim);
            Player = new PlayerWalker(Sim);   // ghost: not in Sim.Peds / Sim.Robots, nothing in the simulation reacts to it
            if (Scene != null)
            {   // Protocol Tests: the viewer stands near the scene, facing it, in first-person Free Roam (the scene itself is unchanged)
                bool placed = Player.ViewPoint(Scene.Focus); View = SceneView;
                Obs = Scene.Observe(Player);   // [UNITY CHANGE] the elevated spectator camera (no figure is drawn there)
                if (Obs != null) { Player.Pos = Obs.Eye; Player.Yaw = Obs.Yaw; } FirstPerson = true; Hud.SandboxOpen = false; Hud.ConsoleOpen = false;   // the ghost always stands near the scene; the Grid view is centred on it below
                Debug.Log("[STP] Protocol Tests: scene '" + SceneId + "' (protocol " + (SceneOn ? "ON" : "OFF") + ") at " + Scene.Focus + (placed ? "; viewer placed " + System.Numerics.Vector2.Distance(Player.Pos, Scene.Focus).ToString("0") + " m away, facing it" : "; no safe viewing spot found, viewer not moved"));
            }
            var sun = new GameObject("Sun", typeof(Light)).GetComponent<Light>(); sun.transform.SetParent(transform, false);
            sun.type = LightType.Directional; sun.intensity = 1.05f; sun.shadows = LightShadows.None; sun.color = new Color(1f, 0.97f, 0.9f);
            sun.transform.rotation = Quaternion.LookRotation(new Vector3(-0.35f, -0.55f, 0.75f), new Vector3(0, 0, -1));   // from above (−Z), north-north-east
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat; RenderSettings.ambientLight = new Color(0.55f, 0.57f, 0.6f);
            Debug.Log("[STP] 3D buildings: " + Sim.Map.Buildings.Count + " (" + map.Mapped + " with OSM height / levels, " + map.Estimated + " estimated [ASSUMPTION]) + " + Sim.Map.Placeholders.Count + " placeholder blocks in land-use areas without OSM outlines [ASSUMPTION]");
            gameObject.AddComponent<EntityRenderer>().Runner = this;
            gameObject.AddComponent<Hud>().Runner = this;
            gameObject.AddComponent<GridView>().Runner = this;
            var cam = Camera.main != null ? Camera.main : new GameObject("Main Camera", typeof(Camera)).GetComponent<Camera>();
            cam.tag = "MainCamera";
            var cc = cam.GetComponent<CameraController>(); if (cc == null) cc = cam.gameObject.AddComponent<CameraController>();
            cc.Runner = this; cc.Player = Player; cc.FirstPerson = FirstPerson; cc.Fit(Sim); Cam = cc;
            if (Scene != null) { cc.Pitch = Obs != null ? Obs.Pitch : -0.12f; cc.CenterOn(Scene.Focus); }   // look slightly down at the street; the Grid view (now or later) centred on the scene
            var mm = gameObject.AddComponent<MiniMap>(); mm.Runner = this; mm.Main = cam; mm.Bounds = cc.MapRect;
            Debug.Log("[STP] " + (Sim.IsFullMap ? "Full map" : "First slice") + " loaded: " + Sim.Map.Segments.Count + " street segments, " + Sim.Map.Buildings.Count + " buildings, " +
                      Sim.Restaurants.All.Count + " restaurants, robot walk network " + Sim.RobotNet.Edges.Count + " edges, people " + Sim.Peds.Count);
        }

        void Update()
        {
            if (!Hud.Typing)   // shortcuts never fire while typing in a text field
            {
                if (Input.GetKeyDown(KeyCode.H)) Hud.GuideOpen = !Hud.GuideOpen;
                if (Input.GetKeyDown(KeyCode.Escape) && Hud.GuideOpen) Hud.GuideOpen = false;
                if (Input.GetKeyDown(KeyCode.B) && !Locked) { Hud.SandboxOpen = !Hud.SandboxOpen; if (Hud.SandboxOpen) Hud.ConsoleOpen = false; }
                if (Input.GetKeyDown(KeyCode.C) && Locked && View == ViewMode.ProtocolGrid) Hud.ConsoleOpen = !Hud.ConsoleOpen;   // demonstration: Console with the Grid only
                else if (Input.GetKeyDown(KeyCode.C) && !Locked) { Hud.ConsoleOpen = !Hud.ConsoleOpen; if (Hud.ConsoleOpen) Hud.SandboxOpen = false; }
                if (Input.GetKeyDown(KeyCode.O) && !Locked) ToggleFirstPerson();
                if (Input.GetKeyDown(KeyCode.Space)) Paused = !Paused;
                if (Input.GetKeyDown(KeyCode.Alpha1)) SpeedMultiplier = 1;
                if (Input.GetKeyDown(KeyCode.Alpha2)) SpeedMultiplier = 2;
                if (Input.GetKeyDown(KeyCode.Alpha4)) SpeedMultiplier = 4;
                if (Input.GetKeyDown(KeyCode.P) && Sim != null && Scene == null) SetProtocol(!ProtocolOn);   // a scene runs ON or OFF as chosen
                if (Input.GetKeyDown(KeyCode.Tab)) { if (Scene != null) SceneViewTo(View == ViewMode.FreeRoam ? ViewMode.ProtocolGrid : ViewMode.FreeRoam); else ToggleView(); }
            }
            if (Sim != null && Sim.Operator.Controlled != null)
            {   // City operator remote driving (Console → Operator Actions): W / S along the walkway, A / D across it (Grid view)
                bool drive = View == ViewMode.ProtocolGrid && !Hud.Typing && !Hud.GuideOpen;
                float f = drive ? (Input.GetKey(KeyCode.W) || Input.GetKey(KeyCode.UpArrow) ? 1 : 0) - (Input.GetKey(KeyCode.S) || Input.GetKey(KeyCode.DownArrow) ? 1 : 0) : 0;
                float s = drive ? (Input.GetKey(KeyCode.A) || Input.GetKey(KeyCode.LeftArrow) ? 1 : 0) - (Input.GetKey(KeyCode.D) || Input.GetKey(KeyCode.RightArrow) ? 1 : 0) : 0;
                Sim.Operator.Drive(f, s);
            }
            if (Paused || Sim == null) return;
            acc += Mathf.Min(Time.deltaTime, 0.1f) * SpeedMultiplier;
            if (Scene != null && Scene.Done) { acc = 0; Completed(); return; }   // scene finished: the world holds still on its last frame (nothing moves), result in the demo panel
            while (acc >= Sim.Cfg.Step) { if (Scene != null) { Scene.Step(); if (Scene.Done) { acc = 0; break; } } else Sim.Tick(); acc -= Sim.Cfg.Step; }
        }

        /// <summary>A demonstration has just ended: keep its record and free the mouse for Replay / Back to list.</summary>
        void Completed()
        {
            if (recorded) return; recorded = true;
            DemoRecords.Add(Scene.Result);
            if (Cam != null) Cam.CursorFree = true;
        }

        /// <summary>Leave the demonstration: Free Roam again (movement restored), optionally with the Protocol Tests list open.</summary>
        public void EndDemo(bool backToList)
        {   // [UNITY CHANGE] cancel → clear this demo's UI state → fresh Free Roam. Safe to call twice (a double click, Esc + button).
            if (leaving) return; leaving = true;
            if (Scene != null) Scene.Cancel();   // no scripted step, queued order or Grid listener of the scene runs after this
            Paused = false; Hud.DemoOpen = false; Hud.ConsoleOpen = false; Hud.SandboxOpen = false; Hud.Selected = 0;
            Hud.ReturnToTests = backToList;
            Restart(Seed, null, true, ViewMode.FreeRoam);
        }
        bool leaving;

        /// <summary>Console "Show" / inspect: the Protocol Grid view, centred on a reported position.</summary>
        public void FocusOn(System.Numerics.Vector2 p) { View = ViewMode.ProtocolGrid; if (Cam != null) Cam.CenterOn(p); }

        public void SetProtocol(bool on) { ProtocolOn = on; if (Sim != null) Sim.SetProtocol(on); }
        public void ToggleView() => View = View == ViewMode.FreeRoam ? ViewMode.ProtocolGrid : ViewMode.FreeRoam;
        public void ToggleFirstPerson() { FirstPerson = !FirstPerson; if (Cam != null) Cam.FirstPerson = FirstPerson; if (View != ViewMode.FreeRoam && FirstPerson) View = ViewMode.FreeRoam; }

        /// <summary>Sandbox → Reset: a fresh simulation (same or new seed) with the current settings; the old one and everything
        /// it drew (all children of this object) are destroyed.</summary>
        public void ResetSimulation(int seed) => Restart(seed, SceneId, SceneOn);

        /// <summary>Protocol Tests: play scene `id` live with the protocol ON or OFF (null = back to Free Roam).</summary>
        public void StartScene(string id, bool on) => Restart(Seed, id, on, View);
        public void StartScene(string id, bool on, ViewMode view) => Restart(Seed, id, on, view);

        /// <summary>Protocol Tests: show the running scene in Free Roam (the ghost near it) or in the Protocol Grid (centred on it).
        /// Only the view changes: the scene keeps running exactly as it was.</summary>
        public void SceneViewTo(ViewMode v)
        {
            if (Scene == null || View == v) { View = v; return; }
            View = v; if (v == ViewMode.ProtocolGrid && Cam != null && !gridSeen) Cam.CenterOn(Scene.Focus);
            Hud.ConsoleOpen = v == ViewMode.ProtocolGrid;   // [UNITY CHANGE] the Console opens with the Protocol Grid and closes with the street view (the scene runs on)
            if (v == ViewMode.FreeRoam && Cam != null && !Cam.FirstPerson) Cam.FirstPerson = FirstPerson = true;
            gridSeen |= v == ViewMode.ProtocolGrid;
        }
        bool gridSeen;

        void Restart(int seed, string scene, bool sceneOn, ViewMode? view = null)
        {
            var go = new GameObject("Simulation"); go.SetActive(false);
            var r = go.AddComponent<SimulationRunner>();
            r.Seed = seed; r.FullMap = FullMap; r.Robots = Robots; r.People = People; r.ContinuousOrders = ContinuousOrders; r.ProtocolOn = ProtocolOn;
            r.SpeedMultiplier = SpeedMultiplier; r.Paused = false; r.View = scene == null && view != null ? view.Value : View; r.RandomEvents = RandomEvents; r.FirstPerson = FirstPerson;
            r.WalkSpeed = WalkSpeed; r.MouseSensitivity = MouseSensitivity; r.SceneId = scene; r.SceneOn = sceneOn; r.SceneView = view ?? SceneView;
            if (scene == null && !string.IsNullOrEmpty(SceneId)) { r.ProtocolOn = true; r.FirstPerson = true; }   // leaving a test: Free Roam starts with the protocol ON again
            Hud.Selected = 0; Hud.DemoOpen = scene != null;
            gameObject.SetActive(false);   // [UNITY CHANGE] the old runner, its HUD, Grid view and renderers stop drawing this very frame (Destroy waits for the frame's end)
            go.SetActive(true);   // Awake runs now, with the copied settings
            Destroy(gameObject);
            r.StartCoroutine(FreeOldAssets());
        }

        /// <summary>[2026-12-06 audit fix] The old runner's map / building / tree meshes and materials are runtime assets that
        /// destroying its GameObjects does not free (≈ 30 MB per Reset or Protocol Test start / exit). Once it is gone, unload them.</summary>
        static System.Collections.IEnumerator FreeOldAssets()
        {
            yield return null; yield return null;   // Destroy completes at the end of the frame
            yield return Resources.UnloadUnusedAssets();
        }

        /// <summary>Simulation metres (X east, Y north) → Unity world (XY plane, 1 unit = 1 m).</summary>
        public static Vector3 W(System.Numerics.Vector2 p, float z = 0) => new Vector3(p.X, p.Y, z);
    }

    /// <summary>Pressing Play in an empty scene still runs the simulation (full map).</summary>
    static class Bootstrap
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Ensure() { if (Object.FindAnyObjectByType<SimulationRunner>() == null) new GameObject("Simulation").AddComponent<SimulationRunner>(); }
    }
}
