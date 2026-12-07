// HUD (IMGUI), clean design system (Ui.cs, approved 2026-12-02):
//  · Free Roam: one status pill (mode · protocol · clock · speed) and icon buttons — Sandbox (B), Console (C), Protocol Grid
//    view (Tab), first-person / overhead (O), Controls (H) — plus a hint that fades after 5 s. Nothing else over the view.
//  · Controls & Shortcuts guide [H]: every Free Roam control; while it is open, movement and mouse-look are off.
//  · Sandbox [B] (left): the experimenter's controls over the physical world, in tabs — Robots, People, Events, Protocol Tests, Settings.
//  · Console [C] (right): the City Grid operator's view — ONLY what the Grid and connected robots report (GridKnowledge,
//    registry, conflicts, Grid log), in tabs — Incidents, Robots, Grid, Recovery, Log, Operator. No people, no cars, no
//    identities, no ground truth.
// Only one of Sandbox / Console is open at a time. Shortcuts are ignored while a text field has focus (Typing). Controls are
// drawn in place every frame (IMGUI) — nothing is rebuilt on a timer.
using System.Collections.Generic;
using System.Linq;
using STP.Core;
using STP.Core.Grid;
using STP.Core.Sim;
using UnityEngine;

namespace STP.Unity
{
    public sealed class Hud : MonoBehaviour
    {
        public SimulationRunner Runner;
        public static bool GuideOpen, SandboxOpen, ConsoleOpen;
        public static bool Typing;          // a text field has keyboard focus: shortcuts and movement are ignored
        public static bool MouseOverUi;     // the mouse is over a HUD panel (no camera drag / zoom / click-to-look)
        public static bool PanelOpen => SandboxOpen || ConsoleOpen;
        /// <summary>[UNITY CHANGE] A Protocol Tests demonstration is running: its info panel sits on the right (the Grid view's
        /// square moves left of it); Sandbox and Console are closed and cannot be opened until the viewer leaves the demo.</summary>
        public static bool DemoOpen;
        /// <summary>Set when leaving a demonstration with "Back to list": the new Free Roam opens Sandbox → Protocol Tests.</summary>
        public static bool ReturnToTests;

        void Start()
        {
            if (ReturnToTests) { ReturnToTests = false; SandboxOpen = true; ConsoleOpen = false; sbTab = 3; }
        }
        static readonly Dictionary<string, bool> open = new Dictionary<string, bool>();

        Vector2 guideScroll, sbScroll, coScroll;
        int sbTab, coTab;
        string lastAction = "";
        bool showValidation;
        Rect feedRect;
        float hintFrom = -1; ViewMode hintView; bool hintFp;
        readonly List<Rect> uiRects = new List<Rect>();
        GUIStyle btnSm, btnSmOn, btnSmPrimary;

        static float P(float v) => Ui.Pf(v);
        static int TopY => Ui.Px(12);
        static int PanelTop => Ui.Px(60);

        void OnGUI()
        {
            var sim = Runner != null ? Runner.Sim : null; if (sim == null) return;
            Ui.Ensure(); Ui.Skin();
            if (btnSm == null || btnSm.fontSize != Ui.Px(11))
            {
                btnSm = new GUIStyle(Ui.Btn) { fontSize = Ui.Px(11), fixedHeight = Ui.Px(26), padding = new RectOffset(Ui.Px(7), Ui.Px(7), 0, 0) };
                btnSmOn = new GUIStyle(Ui.BtnOn) { fontSize = Ui.Px(11), fixedHeight = Ui.Px(26), padding = btnSm.padding };
                btnSmPrimary = new GUIStyle(Ui.BtnPrimary) { fontSize = Ui.Px(11), fixedHeight = Ui.Px(26), padding = btnSm.padding };
            }
            if (Event.current.type == EventType.Layout) uiRects.Clear();
            // text fields: Enter / Esc leave the field; while one has focus, no shortcut fires (SimulationRunner, camera, minimap)
            if (GUIUtility.keyboardControl != 0 && Event.current.type == EventType.KeyDown && (Event.current.keyCode == KeyCode.Return || Event.current.keyCode == KeyCode.Escape)) { GUIUtility.keyboardControl = 0; Event.current.Use(); }
            Typing = GUIUtility.keyboardControl != 0;
            if (!Typing && Event.current.type == EventType.KeyDown && Event.current.keyCode == KeyCode.V) showValidation = !showValidation;

            DemoOpen = Runner.Scene != null;
            if (DemoOpen) { SandboxOpen = false; if (Runner.View != ViewMode.ProtocolGrid) ConsoleOpen = false; }   // no Sandbox (spawning, events) in a demonstration; the Console only with the Protocol Grid
            TopBar(sim);
            feedRect = Rect.zero;
            if (!DemoOpen && !SandboxOpen && !GuideOpen && Runner.View == ViewMode.FreeRoam) Feed(sim);
            Hint();
            if (!DemoOpen) { IncidentPopup(sim); IncidentStrip(); }
            if (DemoOpen && !GuideOpen) DemoPanel(Runner.Scene);
            if (SandboxOpen) Fade("sandbox", () => Sandbox(sim)); else Ui.FadeIn("sandbox", false);
            if (ConsoleOpen) Fade("console", () => Console(sim)); else Ui.FadeIn("console", false);
            if (GuideOpen) Fade("guide", Guide); else Ui.FadeIn("guide", false);
            var cc = Runner.Cam;
            if (cc != null && cc.InFirstPerson && !GuideOpen && cc.Looking)
            {   // crosshair: a small white dot with a dark ring, readable on sky and on asphalt
                float d = P(6), c = P(8); var m = new Vector2(Screen.width / 2f, Screen.height / 2f);
                Ui.Fill(new Rect(m.x - c / 2, m.y - c / 2, c, c), new Color(0.12f, 0.16f, 0.22f, 0.55f), Ui.Px(4));
                Ui.Fill(new Rect(m.x - d / 2, m.y - d / 2, d, d), Color.white, Ui.Px(3));
            }
            var attr = new GUIStyle(Ui.Faint) { wordWrap = false };
            GUI.Label(new Rect(P(12), Screen.height - P(22), P(520), P(20)), sim.Map.Meta.Attribution + " · ODbL", attr);
            Ui.DrawTooltip();
            var mp = Event.current.mousePosition; MouseOverUi = uiRects.Any(r => r.Contains(mp));
        }

        void Fade(string key, System.Action draw)
        {
            float a = Ui.FadeIn(key, true); var old = GUI.color; GUI.color = new Color(old.r, old.g, old.b, old.a * a);
            draw(); GUI.color = old;
        }

        Rect Area(Rect r) { uiRects.Add(r); return r; }

        // ---------------- Free Roam: status pill + icon buttons ----------------
        /// <summary>Protocol Test in progress / finished (details: Sandbox → Protocol Tests).</summary>
        string SceneTag()
        {
            var sc = Runner.Scene; if (sc == null) return "";
            return "   <color=" + Ui.FaintC.ToHex() + ">|</color>   <color=" + Ui.AccentHex + ">Demonstration: " + (ProtocolDemos.Get(sc.Id)?.Name ?? sc.Id) + " · " + (sc.Done ? "ended at " + sc.Result.EndT.ToString("0") + " s" : sc.Elapsed.ToString("0") + " s") + "</color>"
                 + (sc.Done ? (sc.Result.Goal ? "  <color=" + Ui.OkHex + ">complete</color>" : "  <color=" + Ui.AlertHex + ">incomplete</color>") : "");
        }

        static string Clock(double t) { int s = Mathf.Max(0, (int)t); return (s / 60) + ":" + (s % 60).ToString("00"); }

        void TopBar(Simulation sim)
        {
            var cc = Runner.Cam; bool fp = cc != null && cc.InFirstPerson; bool grid = Runner.View == ViewMode.ProtocolGrid;
            string sep = "   <color=" + Ui.FaintC.ToHex() + ">|</color>   ";
            string mode = grid ? "Protocol Grid" : fp ? "Free roam" : "Free roam · map";
            string prot = sim.Grid.On ? "Protocol <color=" + Ui.OkHex + ">on</color>" : "Protocol <color=" + Ui.AlertHex + ">off</color>";
            string spd = Runner.Paused ? "<color=" + Ui.BusyHex + ">paused</color>" : Runner.SpeedMultiplier + "×";
            string you = fp && Runner.Player != null && Runner.Player.Status != "WALKING" && Runner.Player.Status != "STANDING" ? sep + "<color=" + Ui.BusyHex + ">" + Runner.Player.Status.ToLowerInvariant() + "</color>" : "";
            string txt = mode + sep + prot + sep + Clock(sim.Time) + "  " + spd + you + SceneTag();

            float btnW = P(34), gap = P(6), nBtn = Runner.Locked ? (grid ? 3 : 2) : 5, x = Runner.Locked ? P(12) + DemoW + P(8) : P(12), y = TopY;
            var c = new GUIContent(txt); float iconW = P(22);
            float pillW = Mathf.Min(Ui.Pill.CalcSize(c).x + iconW, Screen.width - P(24) - nBtn * (btnW + gap) - gap);
            var pill = Area(new Rect(x, y, pillW, btnW));
            GUI.Box(pill, GUIContent.none, Ui.Pill);
            Ui.Icon.normal.textColor = grid ? Ui.Accent : Ui.TextC;
            GUI.Label(new Rect(pill.x + P(10), pill.y, P(18), pill.height), grid ? Ui.I.Grid : fp ? Ui.I.Walk : Ui.I.Map, Ui.Icon);
            // text placed by its measured height (IMGUI's middle alignment sits high with Inter's tall ascender at large sizes)
            var ps = new GUIStyle(Ui.Pill) { padding = new RectOffset(0, Ui.Px(12), 0, 0), clipping = TextClipping.Clip, alignment = TextAnchor.UpperLeft }; ps.normal.background = null;
            float th = ps.CalcHeight(c, 10000);
            GUI.Label(new Rect(pill.x + P(10) + iconW, pill.y + (pill.height - th) / 2, pill.width - P(10) - iconW, th), c, ps);

            float bx = pill.xMax + gap;
            Rect B() { var r = new Rect(bx, y, btnW, btnW); bx += btnW + gap; uiRects.Add(r); return r; }
            if (!Runner.Locked)
            {
                if (Ui.IconButton(B(), Ui.I.Sandbox, SandboxOpen, "Sandbox (B)")) { SandboxOpen = !SandboxOpen; if (SandboxOpen) ConsoleOpen = false; }
                if (Ui.IconButton(B(), Ui.I.Console, ConsoleOpen, "City Grid Console (C)")) { ConsoleOpen = !ConsoleOpen; if (ConsoleOpen) SandboxOpen = false; }
            }
            else if (grid && Ui.IconButton(B(), Ui.I.Console, ConsoleOpen, ConsoleOpen ? "Hide the Console (C)" : "Show the Console (C)")) ConsoleOpen = !ConsoleOpen;   // demonstration: Console only with the Grid
            if (Ui.IconButton(B(), Ui.I.Grid, grid, grid ? (Runner.Locked ? "Back to the street view (Tab)" : "Back to Free Roam (Tab)") : "Protocol Grid view (Tab)")) { if (Runner.Locked) Runner.SceneViewTo(grid ? ViewMode.FreeRoam : ViewMode.ProtocolGrid); else Runner.ToggleView(); }
            if (!Runner.Locked && Ui.IconButton(B(), Runner.FirstPerson ? Ui.I.Map : Ui.I.FirstPerson, false, Runner.FirstPerson ? "Overhead map (O)" : "First-person (O)")) Runner.ToggleFirstPerson();
            if (Ui.IconButton(B(), Ui.I.Keyboard, GuideOpen, "Controls & shortcuts (H)")) GuideOpen = !GuideOpen;
        }

        /// <summary>Short controls hint at the bottom centre; shown for 5 s after start or a view change, then fades out.</summary>
        void Hint()
        {
            var cc = Runner.Cam; bool fp = cc != null && cc.InFirstPerson;
            if (hintFrom < 0 || hintView != Runner.View || hintFp != fp) { hintFrom = Time.unscaledTime; hintView = Runner.View; hintFp = fp; }
            string text = Runner.Locked ? (Runner.View == ViewMode.ProtocolGrid ? "Demonstration · the Grid's view of the scene   ·   Wheel zoom   ·   Tab street view" : "Demonstration · you watch from a fixed spot   ·   Right-drag look   ·   Tab Grid view")
                        : Runner.View == ViewMode.ProtocolGrid ? "Click a robot for details   ·   Wheel zoom   ·   Right-drag pan   ·   Tab Free Roam"
                        : fp ? "WASD move   ·   Shift run   ·   Mouse look   ·   Tab Grid   ·   H controls" : "WASD pan   ·   Wheel zoom   ·   O first-person   ·   Tab Grid";
            float a = 1 - Mathf.Clamp01((Time.unscaledTime - hintFrom - 5f) / 0.8f);
            bool mouseFree = fp && cc != null && !cc.Looking && !PanelOpen && !GuideOpen && !Runner.Locked;
            if (mouseFree) { text = "Mouse free   ·   click the view to look around again"; a = 1; }
            if (a <= 0 || GuideOpen) return;
            var c = new GUIContent(text); var st = new GUIStyle(Ui.Pill) { alignment = TextAnchor.MiddleCenter, padding = new RectOffset(Ui.Px(14), Ui.Px(14), 0, 0) };
            float w = Mathf.Min(st.CalcSize(c).x, Screen.width - P(24));
            var r = new Rect((Screen.width - w) / 2, Screen.height - P(64), w, P(32));
            if (feedRect.width > 0 && r.x < feedRect.xMax + P(8)) r.y = feedRect.y - P(40);   // above the event feed when they would touch
            if (Runner.View == ViewMode.ProtocolGrid)
            {   // Grid view: centred at the top of the map square, clear of the legend and the panels
                var gv = Runner.GetComponent<GridView>();
                if (gv != null && gv.Square.width > 0) { w = Mathf.Min(w, gv.Square.width - P(20)); r = new Rect(gv.Square.center.x - w / 2, gv.Square.y + P(10), w, P(32)); }
                if (Selected != 0) return;   // the robot panel sits there
            }
            var old = GUI.color; GUI.color = new Color(1, 1, 1, a); GUI.Box(r, c, st); GUI.color = old;
        }

        void Feed(Simulation sim)
        {
            var recent = sim.Events.Skip(System.Math.Max(0, sim.Events.Count - 3)).ToList(); if (recent.Count == 0) return;
            float maxW = ConsoleOpen ? Screen.width - Mathf.Min(P(420), Screen.width - P(24)) - P(36) : Screen.width - P(24); if (maxW < P(200)) return;
            float lh = P(17), w = Mathf.Min(P(560), maxW);
            var r = new Rect(P(12), Screen.height - P(32) - lh * recent.Count - P(12), w, lh * recent.Count + P(12)); feedRect = r;
            var old = GUI.color; GUI.color = new Color(1, 1, 1, 0.92f * old.a); GUI.Box(r, GUIContent.none, Ui.Card); GUI.color = old;
            var st = new GUIStyle(Ui.Muted) { wordWrap = false, clipping = TextClipping.Clip };
            for (int i = 0; i < recent.Count; i++) GUI.Label(new Rect(r.x + P(10), r.y + P(6) + lh * i, r.width - P(20), lh), recent[i].Trim(), st);
        }

        // ---------------- incident popup (user-closed) ----------------
        int seenInc;
        /// <summary>A new incident the Grid knows about (operator view: Grid incidents only) pops up under the top bar until the
        /// user closes it or opens it; never closes on a timer. Several new ones: the newest, with how many more are waiting.</summary>
        void IncidentPopup(Simulation sim)
        {
            if (GuideOpen) return;
            var fresh = sim.Incidents.All.Where(i => i.Grid && i.Open && i.Id > seenInc).ToList(); if (fresh.Count == 0) return;
            var i0 = fresh[fresh.Count - 1];
            float w = Mathf.Min(P(440), Screen.width - P(24)); var pr = new Rect((Screen.width - w) / 2, PanelTop, w, P(96));
            var gv = Runner.View == ViewMode.ProtocolGrid ? Runner.GetComponent<GridView>() : null;
            if (gv != null && gv.Square.width > 0)
            {   // Grid view: top-left of the map square, clear of the robot panel (top-right)
                float right = Selected != 0 ? Mathf.Min(P(330), gv.Square.width * 0.55f) + P(30) : P(20);
                pr.width = Mathf.Max(P(220), Mathf.Min(w, gv.Square.width - right)); pr.x = gv.Square.x + P(10); pr.y = gv.Square.y + P(10);
                float lx = gv.LegendRight + P(10);   // [2026-12-06 audit] never over the Legend button or the open legend panel
                if (lx > pr.x)
                {
                    float room = gv.Square.xMax - right - lx;
                    if (room >= P(220)) { pr.x = lx; pr.width = Mathf.Min(pr.width, room); }
                    else { pr.x = lx; pr.width = Mathf.Min(w, gv.Square.xMax - P(10) - lx); pr.y = gv.Square.yMax - pr.height - P(10); }   // no room beside the robot panel: bottom of the map
                }
            }
            var r = Area(pr);
            float a = Ui.FadeIn("popup" + i0.Id, true); var old = GUI.color; GUI.color = new Color(1, 1, 1, a);
            GUI.Box(r, GUIContent.none, Ui.Panel);
            GUILayout.BeginArea(new Rect(r.x + P(14), r.y + P(10), r.width - P(28), r.height - P(16)));
            GUILayout.BeginHorizontal();
            var ir = GUILayoutUtility.GetRect(P(20), P(22), GUILayout.Width(P(20))); Ui.Icon.normal.textColor = Ui.Alert; GUI.Label(ir, Ui.I.Alert, Ui.Icon);
            GUILayout.Label("New incident #" + i0.Id + ": " + i0.Title + (fresh.Count > 1 ? "  <color=" + Ui.MutedHex + ">+" + (fresh.Count - 1) + " more</color>" : ""), Ui.H2);
            GUILayout.EndHorizontal();
            GUILayout.Label(KindName(i0.Kind) + " · " + i0.StageLabel, Ui.Muted);
            GUILayout.BeginHorizontal();
            if (Ui.Button(Ui.I.Eye, "Show", btnSmPrimary, GUILayout.Width(P(90))))
            {   // [UNITY CHANGE 2026-12-05] Free Roam: locate it on the minimap (zoom + ring), stay in Free Roam. Protocol Grid: centre the
                // Grid on it as before. Either way the popup closes; the marker stays until the incident is resolved.
                seenInc = i0.Id; Selected = i0.RobotId; var mm = Runner.GetComponent<MiniMap>();
                if (Runner.View == ViewMode.FreeRoam && mm != null) mm.Locate(i0.Id);
                else { ConsoleOpen = true; SandboxOpen = false; coTab = 0; Runner.FocusOn(i0.Pos); if (mm != null) mm.Locate(i0.Id); }
            }
            if (Ui.Button(Ui.I.Console, "Open Console", btnSm, GUILayout.Width(P(120)))) { seenInc = i0.Id; ConsoleOpen = true; SandboxOpen = false; coTab = 0; }
            GUILayout.FlexibleSpace();
            if (GUILayout.Button("Dismiss", btnSm, GUILayout.Width(P(80)))) seenInc = i0.Id;
            GUILayout.EndHorizontal();
            GUILayout.EndArea();
            GUI.color = old;
        }

        // ---------------- incident strip under the minimap ([UNITY CHANGE 2026-12-05]) ----------------
        /// <summary>Under the Free Roam minimap while any incident is open: how many, a Show button (locates the next one on the
        /// minimap) and, while one is located, which one with a Dismiss highlight button. Dismissing only clears the highlight —
        /// the incident, its marker and its Console entry stay. Works with the popup closed.</summary>
        void IncidentStrip()
        {
            var mm = Runner.GetComponent<MiniMap>(); if (mm == null || mm.GuiRect.width <= 0) return;
            if (mm.OpenIncidents.Count == 0 && mm.FocusNote == null) return;
            var mr = mm.GuiRect; float h = mm.FocusId != 0 || mm.FocusNote != null ? P(58) : P(32);
            var r = new Rect(mr.x, mr.yMax + P(6), mr.width, h);
            GUI.Box(r, GUIContent.none, Ui.Panel);
            GUILayout.BeginArea(new Rect(r.x + P(8), r.y + P(5), r.width - P(16), r.height - P(8)));
            GUILayout.BeginHorizontal();
            var dot = GUILayoutUtility.GetRect(P(12), P(20), GUILayout.Width(P(12)));
            Ui.Fill(new Rect(dot.x, dot.center.y - P(5), P(10), P(10)), MiniMap.IncidentColour, Ui.Px(5));
            int n = mm.OpenIncidents.Count;
            GUILayout.Label(n == 0 ? "No open incidents" : n + (n == 1 ? " open incident" : " open incidents"), Ui.Small);
            GUILayout.FlexibleSpace();
            if (n > 0 && GUILayout.Button(mm.FocusId != 0 && n > 1 ? "Next" : "Show", btnSm, GUILayout.Width(P(56))))
            {   // the next open incident after the one located (newest first when none is)
                var list = mm.OpenIncidents; int at = list.FindIndex(i => i.Id == mm.FocusId);
                var pick = at < 0 ? list[list.Count - 1] : list[(at + 1) % list.Count]; mm.Locate(pick.Id); seenInc = Mathf.Max(seenInc, pick.Id); Selected = pick.RobotId;
            }
            GUILayout.EndHorizontal();
            if (mm.FocusId != 0)
            {
                var inc = mm.OpenIncidents.Find(i => i.Id == mm.FocusId);
                GUILayout.BeginHorizontal();
                GUILayout.Label("Located: #" + mm.FocusId + (inc != null ? " " + inc.Title : ""), Ui.Faint);
                GUILayout.FlexibleSpace();
                if (GUILayout.Button("Dismiss highlight", btnSm, GUILayout.Width(P(120)))) mm.Unlocate();
                GUILayout.EndHorizontal();
            }
            else if (mm.FocusNote != null)
            {
                GUILayout.BeginHorizontal(); GUILayout.Label(mm.FocusNote, Ui.Faint); GUILayout.FlexibleSpace();
                if (GUILayout.Button("OK", btnSm, GUILayout.Width(P(40)))) mm.FocusNote = null; GUILayout.EndHorizontal();
            }
            GUILayout.EndArea();
        }

        // ---------------- controls guide ----------------
        static readonly string[,] Keys =
        {
            { "W / S", "walk forward / back" }, { "A / D", "step left / right (diagonals: two keys)" }, { "Mouse", "look around" }, { "← → / ↑ ↓", "turn / look up and down without the mouse" }, { "Shift", "run (14 m/s; walking is 4.2 m/s)" },
            { "Esc", "free the mouse (click the view to look again)" }, { "Right mouse (hold)", "look around while a panel is open" },
            { "O", "first-person ⇄ overhead map (overhead: WASD / right-drag pan, wheel zoom)" }, { "Tab", "Free Roam ⇄ Protocol Grid view" },
            { "B", "Sandbox: robots, people, events, tests, settings" }, { "C", "Console: what the City Grid knows; incidents, recovery and operator actions" }, { "H", "this guide" },
            { "Click a robot", "in the Protocol Grid view: its Grid report and operator actions" },
            { "W / S, A / D (operator)", "while you drive a robot from the Console (Protocol Grid view): along / across its walkway; its safety stops stay on" },
            { "P", "Grid protocol ON / OFF" }, { "Space", "pause" }, { "1 / 2 / 4", "simulation speed" }, { "M", "minimap" }, { "V", "map check details (Sandbox → Settings)" },
        };

        void Guide()
        {
            float w = Mathf.Min(P(600), Screen.width - P(40)), h = Mathf.Min(P(560), Screen.height - P(100));
            var r = Area(new Rect((Screen.width - w) / 2, (Screen.height - h) / 2 + P(16), w, h));
            GUI.Box(r, GUIContent.none, Ui.Panel);
            GUILayout.BeginArea(new Rect(r.x + P(16), r.y + P(12), r.width - P(32), r.height - P(24)));
            if (Ui.Header(Ui.I.Keyboard, "Controls & shortcuts")) GuideOpen = false;
            GUILayout.Label("You walk the city as an invisible inspector: sidewalks and crossings only, no going through buildings, and you never get in the way of robots or people. Movement and mouse-look are paused while this guide is open.", Ui.Muted);
            GUILayout.Space(P(6));
            guideScroll = GUILayout.BeginScrollView(guideScroll, GUIStyle.none, GUI.skin.verticalScrollbar);
            var key = new GUIStyle(Ui.Small) { font = Ui.Semi };
            for (int i = 0; i < Keys.GetLength(0); i++)
            {
                GUILayout.BeginHorizontal(GUILayout.MinHeight(P(24)));
                GUILayout.Label(Keys[i, 0], key, GUILayout.Width(P(160))); GUILayout.Label(Keys[i, 1], Ui.Small);
                GUILayout.EndHorizontal();
            }
            GUILayout.EndScrollView();
            GUILayout.Label("Red signal: you stop at the kerb until the walk light turns green. Shortcuts are ignored while you type in a text field. Press H or Esc to close.", Ui.Muted);
            GUILayout.EndArea();
        }

        bool Section(string name, string hint = null) => Ui.Fold(open, name, hint);

        // ---------------- Sandbox ----------------
        void Sandbox(Simulation sim)
        {
            var r = Area(new Rect(P(12), PanelTop, Mathf.Min(P(380), Screen.width - P(24)), Screen.height - PanelTop - P(36)));
            GUI.Box(r, GUIContent.none, Ui.Panel);
            GUILayout.BeginArea(new Rect(r.x + P(14), r.y + P(12), r.width - P(28), r.height - P(20)));
            if (Ui.Header(Ui.I.Sandbox, "Sandbox", "Change the physical city. The Grid only learns about it through its robots.")) SandboxOpen = false;
            GUILayout.Space(P(4));
            sbTab = Ui.Tabs(sbTab, "Robots", "People", "Events", "Protocol Tests", "Settings");
            GUILayout.Space(P(6));
            sbScroll = GUILayout.BeginScrollView(sbScroll, GUIStyle.none, GUI.skin.verticalScrollbar);
            var cfg = sim.Cfg; var D = sim.Delivery; var E = sim.Sandbox;
            switch (sbTab)
            {
                case 0:
                    // [UNITY CHANGE 2026-12-05] capacity: active orders / 40 and robots / fleet cap (≤ 40)
                    GUILayout.Label("Active orders " + D.Active + " / " + SimConfig.MaxActiveOrders + " · robots " + sim.Robots.Count + " / " + D.FleetCap + " · " + D.OnStreet + " on the street · " + D.Delivered + " delivered", Ui.Body);
                    FleetBar(sim);
                    GUILayout.BeginHorizontal();
                    if (Ui.Button(Ui.I.Store, "Dispatch an order now", Ui.BtnPrimary)) { var o = D.DispatchNow(); lastAction = o != null ? "Order #" + o.Id + " → " + DeliveryManager.Name(o.To) + " (" + o.Robot?.Label + ")" : "No order added: " + D.LastWhy + "."; }
                    foreach (int k in new[] { 5, 10 })
                        if (GUILayout.Button("+" + k, Ui.Btn, GUILayout.Width(P(44)))) { var (made, why) = D.DispatchMany(k); lastAction = made + " of " + k + " orders dispatched" + (why != null ? ". Stopped: " + why + "." : "."); }
                    GUILayout.EndHorizontal();
                    if (D.Active >= SimConfig.MaxActiveOrders) GUILayout.Label("Order capacity reached (" + SimConfig.MaxActiveOrders + " in progress). New orders can be added as deliveries complete; nothing is removed.", Ui.Faint);
                    // add robots: choose company and how many (1–5); nothing happens until "Add" is pressed
                    Ui.Label("Add robots");
                    GUILayout.BeginHorizontal(); Ui.Inline("Company", P(70));
                    string[] cos = { "Meituan", "Ele.me", "Both" }; for (int i = 0; i < 3; i++) if (GUILayout.Button(cos[i], addCo == i ? Ui.BtnOn : Ui.Btn)) addCo = i;
                    GUILayout.EndHorizontal();
                    GUILayout.BeginHorizontal(); Ui.Inline("How many", P(70));
                    for (int i = 1; i <= 5; i++) if (GUILayout.Button(i.ToString(), addN == i ? Ui.BtnOn : Ui.Btn, GUILayout.Width(P(36)))) addN = i;
                    GUILayout.EndHorizontal();
                    addStart = Ui.Toggle(addStart, "Start each one on a delivery from its restaurant");
                    if (Ui.Button(Ui.I.Plus, "Add " + addN + " " + (addCo == 0 ? "Meituan " : addCo == 1 ? "Ele.me " : "") + "robot" + (addN == 1 ? "" : "s"), Ui.BtnPrimary)) AddRobots(sim);
                    GUILayout.Label("Robots are added at restaurant bays with new IDs; nothing on the street is removed or reset. Fleet " + sim.Robots.Count + " / " + D.FleetCap + " (maximum " + SimConfig.MaxRobots + ").", Ui.Faint);
                    if (sim.IsFullMap) cfg.ContinuousOrders = Ui.Toggle(cfg.ContinuousOrders, "Continuous orders from every restaurant");
                    if (lastAction != "") GUILayout.Label(lastAction, Ui.Muted);
                    if (Section("Advanced"))
                    {
                        GUILayout.Label("Robots out at once: " + cfg.RobotsOnStreet, Ui.Muted); cfg.RobotsOnStreet = Mathf.RoundToInt(GUILayout.HorizontalSlider(cfg.RobotsOnStreet, 1, SimConfig.MaxRobots));
                        GUILayout.Label("Fleet limit: " + cfg.RobotLimit, Ui.Muted); cfg.RobotLimit = Mathf.RoundToInt(GUILayout.HorizontalSlider(cfg.RobotLimit, 1, SimConfig.MaxRobots));
                        Ui.Label("On the street");
                        foreach (var rb in sim.Robots.Where(x => !PedestrianController.IsParked(x)).Take(12)) Ui.Status(rb.Company == "M" ? EntityRenderer.Meituan : EntityRenderer.Eleme, rb.Label + " · " + (OutOfService(rb) ? "out of service · " : rb.Life + " · ") + rb.Status.ToLowerInvariant(), Ui.Muted);
                    }
                    break;
                case 1:
                    {
                        int limit = sim.Cfg.PeopleLimit, now = sim.People.Count, room = sim.People.Room;
                        GUILayout.Label(now + " / " + limit + " people · " + sim.Peds.Count(p => p.Status.StartsWith("WAITING")) + " waiting at crossings", Ui.Body);
                        // add people: choose how many with the slider (or − / +), up to what still fits under the limit; nothing happens until "Add" is pressed
                        Ui.Label("Add people");
                        int most = Mathf.Max(1, room);
                        addPeople = Mathf.Clamp(addPeople, 1, most);
                        GUILayout.BeginHorizontal();
                        if (GUILayout.Button(Ui.I.Minus, new GUIStyle(Ui.Btn) { font = Ui.Icons, fontSize = Ui.Px(15), padding = new RectOffset(0, 0, 0, 0) }, GUILayout.Width(P(30)))) addPeople = Mathf.Max(1, addPeople - (addPeople > 100 ? 10 : 1));
                        GUILayout.Label(addPeople + (addPeople == 1 ? " person" : " people"), new GUIStyle(Ui.H2) { alignment = TextAnchor.MiddleCenter, fixedHeight = P(30) }, GUILayout.Width(P(96)));
                        if (GUILayout.Button(Ui.I.Plus, new GUIStyle(Ui.Btn) { font = Ui.Icons, fontSize = Ui.Px(15), padding = new RectOffset(0, 0, 0, 0) }, GUILayout.Width(P(30)))) addPeople = Mathf.Min(most, addPeople + (addPeople >= 100 ? 10 : 1));
                        GUILayout.EndHorizontal();
                        addPeople = Mathf.RoundToInt(GUILayout.HorizontalSlider(addPeople, 1, most));
                        if (room == 0) GUILayout.Label("Limit reached: " + limit + " people are on the map, so no more can be added (0 more).", Ui.Muted);
                        else if (Ui.Button(Ui.I.Plus, "Add " + addPeople + (addPeople == 1 ? " person" : " people"), Ui.BtnPrimary))
                        {
                            if (addPeople > sim.People.Room) lastAction = "Not added: the limit is " + limit + " people; only " + sim.People.Room + " more can be added.";
                            else
                            {
                                int n = sim.People.Add(addPeople);
                                lastAction = n == addPeople ? "Added " + n + " people at free sidewalk spots (" + sim.People.Count + " / " + limit + " now; " + sim.People.Room + " more can be added)."
                                                            : "Added " + n + " of " + addPeople + " people: no more free sidewalk spots right now (" + sim.People.Count + " / " + limit + " now).";
                            }
                        }
                    }
                    GUILayout.Label("People are added at free sidewalk spots, each with their own trip; nobody is removed.", Ui.Faint);
                    if (lastAction != "") GUILayout.Label(lastAction, Ui.Muted);
                    GUILayout.Label("Crowds and queues: Events tab.", Ui.Muted);
                    if (sim.Traffic != null)
                    {   // [UNITY CHANGE 2026-12-05] bicycles: vehicles on the street (bike lanes where mapped), added at valid places with a route
                        var T = sim.Traffic;
                        Ui.Label("Bicycles");
                        GUILayout.Label(T.BikeCount + " / " + cfg.BikeLimit + " bicycles on the street · " + T.BikesLeft + " finished their trip", Ui.Body);
                        GUILayout.BeginHorizontal(); Ui.Inline("Add", P(40));
                        foreach (int k in new[] { 1, 2, 5, 10 })
                            if (GUILayout.Button(k.ToString(), Ui.Btn, GUILayout.Width(P(40))))
                            {
                                int before = T.BikeCount; var (added, why) = T.AddBikes(k);
                                lastAction = "Added " + added + " of " + k + " bicycles (" + (before + added) + " / " + cfg.BikeLimit + ")" + (why != null ? ". Stopped: " + why + "." : ".");
                            }
                        GUILayout.EndHorizontal();
                        bool bk = cfg.Bikes > 0; bool nb = Ui.Toggle(bk, "Bicycle traffic (off: no new bicycles enter)"); if (nb != bk) cfg.Bikes = nb ? Mathf.Max(T.BikeCount, 14) : 0;
                        GUILayout.Label("Bicycles ride in the bike lane where the street has one in their direction, otherwise at the right edge of the road; never on sidewalks or where OSM says bicycle=no. They give way to people, robots and cars.", Ui.Faint);
                    }
                    break;
                case 2:
                    E.Random = Ui.Toggle(E.Random, "Random events (one every 20–35 s)");
                    if (E.Active.Count > 0)
                    {
                        Ui.Label("Active");
                        foreach (var a in E.Active) Ui.Status(Ui.Busy, a.Text + "  <color=" + Ui.MutedHex + ">" + System.Math.Max(0, a.End - sim.Time).ToString("0") + " s left</color>");
                        if (Ui.Button(Ui.I.Close, "End all events", Ui.Btn)) E.EndAll();
                    }
                    Ui.Label("Start an event");
                    bool details = open.ContainsKey("Event details") && open["Event details"];
                    foreach (var t in E.Types)
                    {
                        GUILayout.BeginHorizontal();
                        GUI.enabled = t.Available;
                        t.Enabled = Ui.Toggle(t.Enabled && t.Available, t.Label, GUILayout.ExpandWidth(true));
                        if (Ui.Button(Ui.I.Play, "Start", btnSm, GUILayout.Width(P(70)))) { var s = E.Trigger(t.Id); lastAction = s ?? (t.Label + ": nothing suitable right now"); }
                        GUI.enabled = true;
                        GUILayout.EndHorizontal();
                        if (!t.Available || details) GUILayout.Label(t.Desc, Ui.Faint);
                    }
                    if (lastAction != "") GUILayout.Label(lastAction, Ui.Muted);
                    if (Section("Event details")) { foreach (var a in E.Done.AsEnumerable().Reverse().Take(6)) GUILayout.Label("✓ " + a.Text, Ui.Faint); }
                    break;
                case 3: Tests(); break;
                default: Settings(sim); break;
            }
            GUILayout.EndScrollView();
            GUILayout.EndArea();
        }

        // ---------------- Protocol Tests: predefined demonstrations ----------------
        // [UNITY CHANGE] list → explanation → Run Demonstration → watch (info panel) → result → Replay / Back to list.
        // The menu offers only ProtocolDemos.All; no ON/OFF, spawning or event controls (the headless suite still compares ON/OFF).
        string pick;

        void Tests()
        {
            var d = pick != null ? ProtocolDemos.Get(pick) : null;
            if (d == null)
            {
                GUILayout.Label("Each demonstration sets up one situation on the real map with fixed robots, people and destinations, and runs the real City Grid until its outcome is reached. You watch from a fixed spot near the scene.", Ui.Muted);
                var st = new GUIStyle(Ui.Btn) { alignment = TextAnchor.MiddleLeft };
                foreach (var x in ProtocolDemos.All)
                {
                    var last = SimulationRunner.DemoRecords.LastOrDefault(r => r.Id == x.Id);
                    string mark = last == null ? "" : last.Goal ? "   ✓" : "   ✗";
                    tipRect = GUILayoutUtility.GetRect(new GUIContent(x.Name), st);
                    if (Ui.ButtonAt(tipRect, Ui.I.ChevronRight, x.Name + mark, st, x.Purpose)) pick = x.Id;
                }
                if (Section("Not in this list", ProtocolDemos.Removed.Length + " tests"))
                    foreach (var rm in ProtocolDemos.Removed) GUILayout.Label("<b>" + rm.Id + "</b>: " + rm.Why + ". Still available in " + rm.Sandbox + ".", Ui.Faint);
                return;
            }
            GUILayout.BeginVertical(Ui.Surface);
            GUILayout.Label(d.Name, Ui.H2);
            Ui.Label("Purpose"); GUILayout.Label(d.Purpose, Ui.Small);
            Ui.Label("Set-up"); GUILayout.Label(d.Setup, Ui.Small);
            Ui.Label("Expected outcome"); GUILayout.Label(d.Expected, Ui.Small);
            var rec = SimulationRunner.DemoRecords.Where(r => r.Id == d.Id).ToList();
            if (rec.Count > 0) GUILayout.Label("Run " + rec.Count + "× this session · last: " + (rec[rec.Count - 1].Goal ? "outcome reached" : "outcome not reached") + " in " + rec[rec.Count - 1].EndT.ToString("0") + " s", Ui.Faint);
            GUILayout.EndVertical();
            GUILayout.BeginHorizontal();
            if (Ui.Button(Ui.I.Play, "Run Demonstration", Ui.BtnPrimary)) { var id = pick; pick = null; Runner.StartScene(id, true, ViewMode.FreeRoam); }
            if (Ui.Button(null, "Back", Ui.Btn)) pick = null;
            GUILayout.EndHorizontal();
        }
        Rect tipRect;

        /// <summary>[UNITY CHANGE] The compact demonstration panel (top left, ~300 px wide, as tall as its content): name and Exit,
        /// status, one-line purpose / what to watch / expected outcome, the current stage (live, from the real Grid events), and
        /// a fold with the full explanation and the stage timeline. At the end: result, Replay, Back to list.</summary>
        void DemoPanel(ProtocolScene sc)
        {
            var d = ProtocolDemos.Get(sc.Id);
            float w = Mathf.Min(DemoW, Screen.width - P(24)), pad = P(10);
            var r = Area(new Rect(P(12), PanelTop, w, Mathf.Min(demoH + 2 * pad, Screen.height - PanelTop - P(36))));
            GUI.Box(r, GUIContent.none, Ui.Panel);
            GUILayout.BeginArea(new Rect(r.x + pad, r.y + pad, r.width - 2 * pad, Screen.height - PanelTop - P(36) - 2 * pad));
            GUILayout.BeginVertical();
            GUILayout.BeginHorizontal();
            var ir = GUILayoutUtility.GetRect(P(18), P(22), GUILayout.Width(P(18))); Ui.Icon.normal.textColor = Ui.Accent; GUI.Label(ir, Ui.I.Flask, Ui.Icon);
            GUILayout.Label("<b>" + (d != null ? d.Name : sc.Id) + "</b>", Ui.Body);
            GUILayout.FlexibleSpace();
            if (Ui.Button(Ui.I.Close, "Exit", btnSm, GUILayout.Width(P(64)))) Runner.EndDemo(true);   // always visible: running, finished or failed
            GUILayout.EndHorizontal();
            string status = sc.State == SceneState.Completed ? (sc.Result.Goal ? "<color=" + Ui.OkHex + ">✓ Complete</color>" : "<color=" + Ui.AlertHex + ">✗ Incomplete (time limit)</color>") + " · " + Clock(sc.Result.EndT)
                          : "<color=" + Ui.AccentHex + ">● Running</color> · " + Clock(sc.Elapsed) + " / " + Clock(sc.Cap) + (Runner.Paused ? " · paused" : "");
            GUILayout.Label(status, Ui.Small);
            GUILayout.Label(d != null ? d.Short : ProtocolScene.Describe(sc.Id), Ui.Small);
            if (d != null) GUILayout.Label("<b>Watch</b>  " + d.Watch, Ui.Faint);
            var cur = sc.Current;
            if (cur != null)
            {
                GUILayout.BeginVertical(Ui.Surface);
                GUILayout.Label("<b>" + cur.Head + "</b>  <color=" + Ui.MutedHex + ">" + Clock(cur.T) + "</color>", Ui.Small);
                GUILayout.Label(cur.Text, Ui.Faint);
                GUILayout.EndVertical();
            }
            if (d != null) GUILayout.Label("<b>Expected</b>  " + d.Outcome, Ui.Faint);
            if (Section("Details & timeline", sc.Stages.Count + " steps"))
            {
                if (d != null) { GUILayout.Label(d.Purpose, Ui.Faint); GUILayout.Label("Set-up: " + d.Setup, Ui.Faint); GUILayout.Label("Expected: " + d.Expected, Ui.Faint); }
                foreach (var stg in sc.Stages.AsEnumerable().Reverse().Skip(1).Take(10)) GUILayout.Label(Clock(stg.T) + "  " + stg.Head + " — " + stg.Text, Ui.Faint);
            }
            if (sc.State == SceneState.Completed)
            {
                GUILayout.Label(ProtocolScene.Brief(sc.Result), Ui.Small);
                GUILayout.BeginHorizontal();
                if (Ui.Button(Ui.I.Refresh, "Replay", btnSmPrimary)) Runner.StartScene(sc.Id, true, ViewMode.FreeRoam);
                if (Ui.Button(null, "Back to list", btnSm)) Runner.EndDemo(true);
                GUILayout.EndHorizontal();
            }
            GUILayout.EndVertical();
            if (Event.current.type == EventType.Repaint) demoH = GUILayoutUtility.GetLastRect().height;   // the box fits the content next frame
            GUILayout.EndArea();
        }
        float demoH = 220;
        public static float DemoW => Ui.Pf(300);

        void Settings(Simulation sim)
        {
            var cfg = sim.Cfg;
            Ui.Label("Simulation");
            GUILayout.BeginHorizontal();
            if (Ui.Button(Ui.I.Signal, "Protocol " + (sim.Grid.On ? "ON" : "OFF") + " (P)", sim.Grid.On ? Ui.BtnOn : Ui.Btn)) Runner.SetProtocol(!Runner.ProtocolOn);
            if (Ui.Button(Runner.Paused ? Ui.I.Play : Ui.I.Pause, Runner.Paused ? "Resume" : "Pause", Ui.Btn)) Runner.Paused = !Runner.Paused;
            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal(); Ui.Inline("Speed", P(60));
            foreach (var s in new[] { 1f, 2f, 4f }) if (GUILayout.Button(s + "×", Runner.SpeedMultiplier == s ? Ui.BtnOn : Ui.Btn)) Runner.SpeedMultiplier = s;
            GUILayout.EndHorizontal();
            bool cars = cfg.Cars > 0; bool nc = Ui.Toggle(cars, "Car traffic (off: no new cars enter)"); if (nc != cars) cfg.Cars = nc ? 60 : 0;
            Ui.Label("Viewer");
            GUILayout.Label("Walk speed: " + ((Runner.Player != null ? Runner.Player.Speed : 4.2f) * Runner.WalkSpeed).ToString("0.0") + " m/s · Shift " + ((float)(sim.Cfg.PlayerRunSpeed) * Runner.WalkSpeed).ToString("0") + " m/s", Ui.Muted); Runner.WalkSpeed = GUILayout.HorizontalSlider(Runner.WalkSpeed, 0.25f, 2f);
            GUILayout.Label("Mouse sensitivity: " + Runner.MouseSensitivity.ToString("0.0"), Ui.Muted); Runner.MouseSensitivity = GUILayout.HorizontalSlider(Runner.MouseSensitivity, 0.2f, 8f);
            var mm = Runner.GetComponent<MiniMap>(); if (mm != null) mm.Show = Ui.Toggle(mm.Show, "Minimap (M)");
            if (Section("Advanced"))
            {
                if (Runner.Cam != null) { GUILayout.Label("Field of view: " + Runner.Cam.FieldOfView.ToString("0") + "°", Ui.Muted); Runner.Cam.FieldOfView = Mathf.Round(GUILayout.HorizontalSlider(Runner.Cam.FieldOfView, 50, 100)); }
                var mr = Runner.GetComponent<MapRenderer>();
                if (mr != null) GUILayout.Label("3D buildings: " + sim.Map.Buildings.Count + " — " + mr.Mapped + " with OSM height / levels, " + mr.Estimated + " estimated from footprint + type [ASSUMPTION]", Ui.Muted);
                var V = Runner.Validation;
                if (V != null)
                {
                    GUILayout.Label("Map check: " + (V.Ok ? "OK" : V.Problems.Count + " problem(s)") + " · " + V.Segments + " streets · " + V.PedEdges + " walkway edges · bike lanes " + V.BikeKmMapped.ToString("0.0") + " km mapped / " + V.BikeKmInferred.ToString("0.0") + " km inferred", Ui.Muted);
                    showValidation = Ui.Toggle(showValidation, "Show full map check (V)");
                    if (showValidation) GUILayout.Label(V.ToString(), Ui.Faint);
                }
            }
            Ui.Label("Restart");
            if (!confirmRestart)
            {
                if (Ui.Button(Ui.I.Refresh, Runner.Scene != null ? "Restart Protocol Test" : "Restart Simulation", Ui.Btn)) confirmRestart = true;
            }
            else
            {   // a second click confirms, so a stray click never wipes a running session
                GUILayout.BeginVertical(Ui.Surface);
                GUILayout.Label("Restart from the beginning? People, robots, cars, incidents, recovery, Grid instructions and events all go back to the starting state.", Ui.Small);
                GUILayout.BeginHorizontal();
                if (Ui.Button(Ui.I.Refresh, "Restart", Ui.BtnPrimary)) { confirmRestart = false; Selected = 0; Runner.ResetSimulation(Runner.Seed); }
                if (Ui.Button(null, "Cancel", Ui.Btn)) confirmRestart = false;
                GUILayout.EndHorizontal();
                GUILayout.EndVertical();
            }
            GUILayout.Label("Starts the current mode again from its initial state; your settings are kept.", Ui.Faint);
        }

        bool confirmRestart;
        int addCo = 2, addN = 1, addPeople = 10; bool addStart = true;
        void AddRobots(Simulation sim)
        {
            var (added, why) = sim.Delivery.AddRobots(addCo == 0 ? "M" : addCo == 1 ? "E" : null, addN, addStart);
            int moving = added.Count(r => r.HasRoute || r.Life != RobotLife.Available);
            lastAction = (added.Count > 0 ? "Added " + string.Join(", ", added.Select(r => r.Label)) + (addStart ? " (" + moving + " on a delivery" + (moving < added.Count ? ", " + (added.Count - moving) + " parked: no clear route right now" : "") + ")" : " (parked, available)") : "No robot added")
                + (why != null ? (added.Count < addN ? ". Only " + added.Count + " of " + addN + ": " + why + "." : "") : ".");
        }

        // ---------------- Console (Grid knowledge only) ----------------
        static readonly HashSet<string> IncidentTags = new HashSet<string> { "DISCONNECT", "RECONNECT", "VIOLATION", "ESCALATE", "REPORT", "RESOLVED", "PREVENTED", "OPERATOR" };

        void Console(Simulation sim)
        {
            var G = sim.Grid; double now = sim.Time;
            float w = Mathf.Min(P(430), Screen.width - P(24));
            var r = Area(new Rect(Screen.width - w - P(12), PanelTop, w, Screen.height - PanelTop - P(36)));
            GUI.Box(r, GUIContent.none, Ui.Panel);
            GUILayout.BeginArea(new Rect(r.x + P(14), r.y + P(12), r.width - P(28), r.height - P(20)));
            if (Ui.Header(Ui.I.Console, "City Grid Console", "Only what the Grid and its connected robots report: robot data and anonymous counts. No people, cameras or identities.")) ConsoleOpen = false;
            if (!G.On) { GUILayout.BeginVertical(Ui.AlertCard); Ui.Status(Ui.Alert, "<b>Protocol OFF</b> — robots plan alone and report nothing; the Grid's picture is going stale.", Ui.Small); GUILayout.EndVertical(); }
            var robots = GridKnowledge.Robots(G, now); var segs = GridKnowledge.Segments(G, now);
            var IM = sim.Incidents; var OP = sim.Operator;
            var act = IM.All.Where(i => i.Grid && i.Stage != IncStage.Verified).OrderBy(i => i.Stage == IncStage.Resolved ? 1 : 0).ThenByDescending(i => i.T).ToList();
            var other = Incidents(sim, robots, segs).Where(x => !act.Any(i => x.StartsWith(i.RobotLabel + " "))).ToList();
            var rec = act.Where(i => i.CrewStatus != null || i.NeedPeople).ToList();
            int openInc = act.Count(i => i.Open) + other.Count;
            GUILayout.Label("Robots <b>" + robots.Count + "</b>   ·   Incidents <b>" + (openInc > 0 ? "<color=" + Ui.AlertHex + ">" + openInc + "</color>" : "0") + "</b>   ·   Recovery <b>" + rec.Count(i => i.Open) + "</b>", Ui.Small);
            GUILayout.Space(P(2));
            coTab = Ui.Tabs(coTab, "Incidents", "Robots", "Grid", "Recovery", "Log", "Operator");
            GUILayout.Space(P(6));
            coScroll = GUILayout.BeginScrollView(coScroll, GUIStyle.none, GUI.skin.verticalScrollbar);
            switch (coTab)
            {
                case 0:   // only incidents the Grid recorded (Protocol OFF incidents are company-internal: the city never hears of them)
                    if (act.Count + other.Count == 0) GUILayout.Label("No incidents reported.", Ui.Muted);
                    foreach (var i in act.Take(8)) IncidentCard(sim, i, robots);
                    if (other.Count > 0) { Ui.Label("Other reports"); foreach (var x in other.Take(6)) Ui.Status(Ui.Busy, x, Ui.Muted); }
                    if (!string.IsNullOrEmpty(OP.Message)) { GUILayout.BeginVertical(Ui.Surface); GUILayout.Label("<color=" + Ui.AccentHex + ">Operator:</color> " + OP.Message, Ui.Small); GUILayout.EndVertical(); }
                    break;
                case 1:
                    GUILayout.Label(robots.Count(x => x.Link == Link.Connected) + " connected · " + robots.Count(x => x.Link != Link.Connected) + " no contact · " + G.Registry.Count + " registered on the street", Ui.Muted);
                    foreach (var v in robots.OrderBy(x => x.Link).ThenBy(x => x.Label).Take(24))
                    {
                        GridRobot gr = G.Robot(v.Id); string ins = gr != null && gr.Ins != null ? "  <color=" + Ui.AccentHex + ">" + gr.Ins.Cmd.ToString().ToUpper() + "</color>" : "";
                        GUILayout.BeginHorizontal();
                        Ui.Status(v.Link == Link.Connected ? Ui.Ok : Ui.Alert, "<b>" + v.Label + "</b> · " + (v.Status ?? "").ToLowerInvariant() + ins + "  <color=" + Ui.MutedHex + ">" + v.Age.ToString("0.0") + " s</color>");
                        if (GUILayout.Button(Selected == v.Id ? "Selected" : "Select", Selected == v.Id ? btnSmOn : btnSm, GUILayout.Width(P(70)))) { Selected = Selected == v.Id ? 0 : v.Id; if (Selected != 0) Runner.FocusOn(v.Pos); }
                        GUILayout.EndHorizontal();
                    }
                    break;
                case 2:
                    {
                        var conf = G.Conflicts.Where(c => !c.Done).ToList(); var ins2 = G.Registry.Values.Where(x => x.Ins != null).ToList();
                        GUILayout.Label("Protocol " + (G.On ? "ON" : "OFF") + " · " + conf.Count + " conflicts being resolved · " + ins2.Count + " active instructions · " + segs.Count + " streets reported", Ui.Muted);
                        if (conf.Count > 0) Ui.Label("Conflicts");
                        foreach (var c in conf.Take(8)) GUILayout.Label("⇄ " + Street(sim, c.Unit) + " · " + c.Mode + " · " + Lbl(G, c.A) + " vs " + Lbl(G, c.B) + (c.Yielder != 0 ? " · " + Lbl(G, c.Yielder) + " yields" : "") + (c.HeadOn ? " · head-on" : ""), Ui.Small);
                        if (ins2.Count > 0) Ui.Label("Instructions");
                        foreach (var x in ins2.Take(10)) GUILayout.Label("→ " + x.Label + ": " + x.Ins.Cmd.ToString().ToUpper() + (string.IsNullOrEmpty(x.Ins.Why) ? "" : " — " + x.Ins.Why) + (x.Ins.Acked ? "" : " <color=" + Ui.BusyHex + ">(not acknowledged)</color>"), Ui.Small);
                        var recent = segs.Where(s => !s.Blocked && s.Freshness == "recent").Take(6).ToList();
                        if (recent.Count > 0) Ui.Label("Street reports");
                        foreach (var s in recent) GUILayout.Label(Street(sim, s.Seg) + ": reported " + s.Freshness + " (" + s.Reporters + " robots, " + s.Confidence + ")", Ui.Faint);
                    }
                    break;
                case 3:
                    GUILayout.Label("Recovery technicians walk the sidewalks to robots that cannot be fixed remotely. " + IM.CrewsSent + " dispatched · " + IM.Restored + " restored · " + IM.Removed + " collected for maintenance · " + IM.Replacements + " replacement orders.", Ui.Muted);
                    GUILayout.Label("Technicians go only when you ask: select the robot in the Protocol Grid and click Request assistance.", Ui.Faint);
                    if (rec.Count == 0) GUILayout.Label("No recovery in progress.", Ui.Muted);
                    foreach (var i in rec.Take(8))
                    {
                        GUILayout.BeginVertical(Ui.Card);
                        GUILayout.BeginHorizontal();
                        var ir = GUILayoutUtility.GetRect(P(18), P(20), GUILayout.Width(P(18))); Ui.Icon.normal.textColor = i.Open ? Ui.Busy : Ui.Ok; GUI.Label(ir, Ui.I.Tool, Ui.Icon);
                        GUILayout.Label("<b>" + i.RobotLabel + "</b> · technician " + (i.CrewStatus ?? "waiting for dispatch (" + (sim.Time - i.NeedT).ToString("0") + " s)").ToLowerInvariant(), Ui.Small);
                        GUILayout.EndHorizontal();
                        if (i.Progress > 0 && i.Progress < 1) Ui.Progress(i.Progress, Ui.Accent);
                        GUILayout.EndVertical();
                    }
                    break;
                case 4:
                    foreach (var i in IM.All.Where(i => i.Grid && !i.Open).Reverse().Take(10))
                    {
                        GUILayout.BeginHorizontal();
                        GUILayout.Label("#" + i.Id + " " + i.Title + (i.Outcome != null ? " · outcome " + i.Outcome : "") + " · " + i.StageLabel, Ui.Small);
                        if (i.Stage == IncStage.Resolved && Ui.Button(Ui.I.Check, "Verify", btnSm, GUILayout.Width(P(78)))) OP.Verify(i);
                        GUILayout.EndHorizontal();
                    }
                    Ui.Label("Incident log");
                    foreach (var e in G.Log.Where(e => IncidentTags.Contains(e.Tag)).Reverse().Take(12)) GUILayout.Label(e.T.ToString("0") + " s  [" + e.Tag + "]  " + e.Text, Ui.Faint);
                    if (Section("Full Grid log")) foreach (var e in G.Log.AsEnumerable().Reverse().Take(30)) GUILayout.Label(e.T.ToString("0") + " s  [" + e.Tag + "]  " + e.Text, Ui.Faint);
                    break;
                default: OperatorTab(sim, robots, segs); break;
            }
            GUILayout.EndScrollView();
            GUILayout.EndArea();
        }

        void OperatorTab(Simulation sim, List<RobotView> robots, List<SegmentView> segs)
        {
            var G = sim.Grid; var IM = sim.Incidents; var OP = sim.Operator;
            GUILayout.Label("Inspect a robot (Grid reports only). In the Protocol Grid view you can also click it on the map.", Ui.Muted);
            GUILayout.BeginHorizontal(); int k = 0;
            foreach (var v in robots.OrderBy(x => x.Label))
            {
                if (GUILayout.Button(v.Label, Selected == v.Id ? btnSmOn : btnSm, GUILayout.Width(P(60)))) { Selected = Selected == v.Id ? 0 : v.Id; if (Selected != 0) Runner.FocusOn(v.Pos); }
                if (++k % 6 == 0) { GUILayout.EndHorizontal(); GUILayout.BeginHorizontal(); }
            }
            GUILayout.EndHorizontal();
            var sv = robots.FirstOrDefault(x => x.Id == Selected);
            if (sv != null)
            {
                GUILayout.BeginVertical(Ui.Card);
                Ui.Status(sv.Link == Link.Connected ? Ui.Ok : Ui.Alert, "<b>" + sv.Label + "</b> · " + (sv.Link == Link.Connected ? "connected" : "no contact") + " · " + (sv.Status ?? "").ToLowerInvariant() + " · report " + sv.Age.ToString("0.0") + " s old");
                var can = OP.CanManual(sv.Id);
                GUILayout.BeginHorizontal();
                if (OP.Controlled != null && OP.Controlled.Id == sv.Id) { if (Ui.Button(Ui.I.Robot, "Return to autonomous", btnSmOn)) OP.Return(sv.Id); }
                else { GUI.enabled = can.Ok; if (Ui.Button(Ui.I.Compass, "Manual control", btnSm)) OP.Take(sv.Id); GUI.enabled = true; }
                if (Ui.Button(Ui.I.Eye, "Observe", btnSm)) OP.RequestObservations(sv.Pos, IM.All.LastOrDefault(i => i.RobotId == sv.Id && i.Open));
                GUILayout.EndHorizontal();
                if (OP.Controlled == null || OP.Controlled.Id != sv.Id) GUILayout.Label((can.Ok ? "Manual control available: " : "Manual control not available: ") + can.Why, Ui.Faint);
                else GUILayout.Label("Driving " + sv.Label + " in the Protocol Grid view: W / S along the walkway, A / D across it. People, signals and obstacles still stop it.", Ui.Muted);
                GUILayout.EndVertical();
            }
            var flagged = G.Registry.Values.Where(x => x.Flagged || !x.Compliant || x.AutoEsc).ToList();
            var reporters = segs.Where(s => s.Blocked).Select(s => G.Seg(s.Seg)).Where(s => s != null && s.Src != 0).Select(s => s.Src).Distinct().ToList();
            if (flagged.Count > 0) Ui.Label("Needs attention");
            foreach (var x in flagged.Take(8))
            {
                GUILayout.BeginHorizontal(); GUILayout.Label(x.Label + (x.Flagged ? " · flagged" : "") + (!x.Compliant ? " · not following" : ""), Ui.Small, GUILayout.Width(P(170)));
                if (GUILayout.Button("Restore", btnSm)) { G.Restore(x.Id); G.Emit("OPERATOR", "Operator restored " + x.Label + " to normal Grid control", x.Id); }
                if (GUILayout.Button("Re-check route", btnSm)) { G.Review(x.Id); G.Emit("OPERATOR", "Operator asked for a new route check for " + x.Label, x.Id); }
                GUILayout.EndHorizontal();
            }
            if (reporters.Count > 0) Ui.Label("Blocked-street reports");
            foreach (int id in reporters.Take(6))
            {
                GUILayout.BeginHorizontal(); GUILayout.Label("From " + Lbl(G, id), Ui.Small, GUILayout.Width(P(200)));
                if (GUILayout.Button("Clear reports", btnSm)) { G.ClearFor(id); G.Emit("OPERATOR", "Operator cleared the blocked-street reports from " + Lbl(G, id), id); }
                GUILayout.EndHorizontal();
            }
            if (!string.IsNullOrEmpty(OP.Message)) { GUILayout.BeginVertical(Ui.Surface); GUILayout.Label("<color=" + Ui.AccentHex + ">Operator:</color> " + OP.Message, Ui.Small); GUILayout.EndVertical(); }
        }

        /// <summary>The robot the operator is inspecting (Grid robot id; 0 = none). The Protocol Grid view highlights it.</summary>
        public static int Selected;

        /// <summary>One incident as the operator sees it (V6 opIncCard): what was reported, stage, evidence, company / crew status, actions.</summary>
        void IncidentCard(Simulation sim, Incident i, List<RobotView> robots)
        {
            var OP = sim.Operator; var v = robots.FirstOrDefault(x => x.Id == i.RobotId);
            Color col = i.Stage == IncStage.Resolved ? Ui.Ok : i.Stage == IncStage.Suspected ? Ui.Busy : Ui.Alert;
            GUILayout.BeginVertical(i.Open && i.Stage != IncStage.Suspected ? Ui.AlertCard : Ui.Card);
            GUILayout.BeginHorizontal();
            var ir = GUILayoutUtility.GetRect(P(18), P(20), GUILayout.Width(P(18))); Ui.Icon.normal.textColor = col; GUI.Label(ir, i.Stage == IncStage.Resolved ? Ui.I.Check : Ui.I.Alert, Ui.Icon);
            GUILayout.Label("#" + i.Id + " " + i.Title + (i.Flagged ? "  <color=" + Ui.BusyHex + ">flagged</color>" : ""), Ui.H2);
            GUILayout.EndHorizontal();
            GUILayout.Label(KindName(i.Kind) + " · " + i.StageLabel + " · " + (sim.Time - i.T).ToString("0") + " s ago · cause: " + i.Cause, Ui.Muted);
            if (i.Kind == "interference") GUILayout.Label("Confidence " + Mathf.RoundToInt((float)i.Conf * 100) + " % · " + i.Evidence.Count + " reports: " + string.Join("; ", i.Evidence.Skip(System.Math.Max(0, i.Evidence.Count - 3))) + ". No person identified.", Ui.Muted);
            string co = i.Notified < 0 || i.Notified > sim.Time ? "not notified" : i.Acked < 0 ? "notified, no acknowledgement yet" : i.Diagnosed < 0 ? "acknowledged, diagnosing" : "diagnosed: " + i.Result;
            GUILayout.Label(i.CoName + ": " + co + (i.CrewStatus != null ? " · technician: " + i.CrewStatus.ToLowerInvariant() : "") + (v != null ? " · last report " + v.Age.ToString("0") + " s ago" : ""), Ui.Small);
            if (i.Progress > 0 && i.Progress < 1) Ui.Progress(i.Progress, Ui.Accent);
            if (i.Outcome != null) GUILayout.Label("Outcome " + i.Outcome + ": " + i.Log.LastOrDefault(l => l.Stage == "resolved")?.Text, Ui.Muted);
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Show", btnSm)) { Selected = i.RobotId; Runner.FocusOn(v != null ? v.Pos : i.Pos); }
            if (GUILayout.Button("Observe", btnSm)) OP.RequestObservations(v != null ? v.Pos : i.Pos, i);
            if (i.Open && i.Crew == null && i.NeedPeople) GUILayout.Label("Recovery recommended: Show → Request assistance", Ui.Faint);
            if (i.Open && GUILayout.Button(i.Notified >= 0 && i.Notified <= sim.Time ? "Escalate" : "Notify", btnSm)) OP.Notify(i);
            if (GUILayout.Button(i.Flagged ? "Unflag" : "Flag", btnSm)) OP.Flag(i);
            if (i.Stage == IncStage.Resolved && GUILayout.Button("Verify", btnSmPrimary)) OP.Verify(i);
            GUILayout.EndHorizontal();
            GUILayout.EndVertical();
        }

        static string KindName(string k) => k == "stranded" ? "Stranded robot" : k == "stuck" ? "Navigation fault" : k == "offline" ? "Lost connection" : k == "interference" ? "Physical interference" : k == "abnormal" ? "Abnormal inactivity" : k == "assist" ? "Assistance requested" : k;

        static List<string> Incidents(Simulation sim, List<RobotView> robots, List<SegmentView> segs)
        {
            var G = sim.Grid; var l = new List<string>();
            foreach (var v in robots.Where(x => x.Link != Link.Connected)) l.Add(v.Label + " lost contact " + v.Age.ToString("0") + " s ago (last known position)");
            foreach (var v in robots.Where(x => x.Link == Link.Connected && x.Status != null && (x.Status.Contains("FAULT") || x.Status.Contains("STUCK")))) l.Add(v.Label + " reports: " + v.Status);
            foreach (var x in G.Registry.Values.Where(x => x.Flagged || !x.Compliant)) l.Add(x.Label + " is not following its Grid instruction");
            foreach (var x in G.Registry.Values.Where(x => x.AutoEsc)) l.Add(x.Label + " escalated");
            foreach (var s in segs.Where(s => s.Blocked)) l.Add(Street(sim, s.Seg) + " reported blocked (" + s.Freshness + ", " + s.Confidence + ")");
            return l;
        }

        static string Lbl(CityGridCoordinator G, int id) { var r = G.Robot(id); if (r != null) return r.Label; RobotRecord rec; return G.Robots.TryGetValue(id, out rec) ? rec.Label : "robot " + id; }
        static string Street(Simulation sim, string seg)
        {
            STP.Core.Map.MapSegment s; if (seg == null) return "a street";
            if (!sim.Map.Segments.TryGetValue(seg, out s)) { var k = seg.Split('|', ':', '/')[0]; if (!sim.Map.Segments.TryGetValue(k, out s)) return seg; }
            return !string.IsNullOrEmpty(s.NameEn) ? s.NameEn : !string.IsNullOrEmpty(s.Name) ? s.Name : "a " + s.Highway;
        }

        static bool OutOfService(Robot r) => r.Tipped || r.Fault != null || r.Repair >= 0;

        /// <summary>[UNITY CHANGE 2026-12-03] Fleet comparison: Meituan (yellow) and Ele.me (blue) side by side — a two-colour bar in
        /// proportion to each fleet, and each company's count with how many are out of service. Immediate-mode (drawn each frame,
        /// no controls rebuilt); sizes from Ui.P so it scales with the resolution like the rest of the panel.</summary>
        static void FleetBar(Simulation sim)
        {
            int m = 0, e = 0, mo = 0, eo = 0;
            foreach (var r in sim.Robots) { bool o = OutOfService(r); if (r.Company == "M") { m++; if (o) mo++; } else { e++; if (o) eo++; } }
            var rect = GUILayoutUtility.GetRect(P(100), P(8), GUILayout.ExpandWidth(true));
            if (m + e > 0)
            {
                float wm = rect.width * m / (m + e), gap = m > 0 && e > 0 ? P(2) : 0;
                if (m > 0) Ui.Fill(new Rect(rect.x, rect.y, Mathf.Max(P(4), wm - gap / 2), rect.height), EntityRenderer.Meituan, Ui.Px(3));
                if (e > 0) Ui.Fill(new Rect(rect.x + wm + gap / 2, rect.y, Mathf.Max(P(4), rect.width - wm - gap / 2), rect.height), EntityRenderer.Eleme, Ui.Px(3));
            }
            GUILayout.BeginHorizontal();
            Ui.Status(EntityRenderer.Meituan, "Meituan " + m + (mo > 0 ? " (" + mo + " out of service)" : ""), Ui.Muted);
            GUILayout.FlexibleSpace();
            Ui.Status(EntityRenderer.Eleme, "Ele.me " + e + (eo > 0 ? " (" + eo + " out of service)" : ""), Ui.Muted);
            GUILayout.EndHorizontal();
        }
    }

    static class ColorHex
    {
        public static string ToHex(this Color c) => "#" + ColorUtility.ToHtmlStringRGB(c);
    }
}
