// World-space text labels (street, building, business names; robot tags; signal countdowns), as in the V6 Free Roam view.
// Text is sized in METRES like everything else, so it scales with the map when zooming; each label is only shown inside a
// zoom range (V6 rule: zoomed out = major street names only; zoomed in = buildings, businesses, robot tags).
// Labels sit on layer 30, which the minimap camera does not draw.
using System.Collections.Generic;
using UnityEngine;

namespace STP.Unity
{
    public static class Labels
    {
        public const int Layer = 30, MiniOnlyLayer = 31;
        static Font font;
        public static Font Font => font != null ? font : font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

        /// <summary>A label of the given cap height (m) at p, rotated by angleDeg, centred.</summary>
        public static TextMesh Make(Transform parent, string name, string text, Vector2 p, float height, Color col, float angleDeg = 0, float z = -0.5f, int order = 50)
        {
            var go = new GameObject(name); go.layer = Layer; go.transform.SetParent(parent, false);
            go.transform.position = new Vector3(p.x, p.y, z); go.transform.rotation = Quaternion.Euler(0, 0, angleDeg);
            var tm = go.AddComponent<TextMesh>(); tm.font = Font; tm.fontSize = 48; tm.characterSize = height * 10f * 1.45f / 48f;   // TextMesh: line height ≈ fontSize × characterSize / 10 world units tm.anchor = TextAnchor.MiddleCenter; tm.alignment = TextAlignment.Center;
            tm.text = text; tm.color = col;
            var mr = go.GetComponent<MeshRenderer>(); mr.sharedMaterial = Font.material; mr.sortingOrder = order;
            return tm;
        }
    }

    /// <summary>Shows each registered object only while the main camera's half-height (m) is inside its range.</summary>
    public sealed class ZoomLod : MonoBehaviour
    {
        readonly List<(GameObject go, float min, float max)> items = new List<(GameObject, float, float)>();
        Camera cam; float last = -1;
        /// <summary>First-person (perspective): only labels painted on the street (street names) — flat building / business names would lie on the ground.</summary>
        public const float FirstPersonSize = 200;
        public void Add(GameObject go, float maxSize, float minSize = 0) { items.Add((go, minSize, maxSize)); last = -1; }
        void LateUpdate()
        {
            if (cam == null) cam = Camera.main; if (cam == null) return;
            float s = cam.orthographic ? cam.orthographicSize : FirstPersonSize; if (Mathf.Abs(s - last) < 0.01f) return; last = s;
            foreach (var it in items) { bool on = s <= it.max && s >= it.min; if (it.go.activeSelf != on) it.go.SetActive(on); }
        }
    }

    /// <summary>Overview of the whole map in the corner (V6 Live-Map mini-map): its own camera, no labels, and a frame showing
    /// what the main view covers. [M] toggles it; hidden in the Protocol Grid view.</summary>
    public sealed class MiniMap : MonoBehaviour
    {
        public SimulationRunner Runner; public Camera Main; public Rect Bounds;
        Camera mini; Transform frame, you; public bool Show = true;
        // [UNITY CHANGE 2026-12-05] incident markers: every open incident the Grid knows about gets a pulsing magenta marker at its
        // location (the robot's position while it is on the map, else where it was reported). Locate(id) zooms the minimap onto
        // one and rings it; Unlocate() returns to the whole map. Markers go when the incident is resolved (it stays in the
        // Console history). Display only: nothing here dispatches anyone — recovery is still requested in the Protocol Grid.
        public static readonly Color IncidentColour = new Color(0.93f, 0.13f, 0.62f);
        readonly Dictionary<int, (Transform dot, Transform pulse)> markers = new Dictionary<int, (Transform, Transform)>();
        readonly List<int> gone = new List<int>();
        public readonly List<STP.Core.Sim.Incident> OpenIncidents = new List<STP.Core.Sim.Incident>();
        public int FocusId { get; private set; }
        public string FocusNote;   // why the highlight ended on its own (incident resolved), shown once by the Hud
        Transform focusRing; Mesh dotMesh, pulseMesh, ringMesh;
        /// <summary>The minimap's area in GUI coordinates (top-left origin), for the Hud's incident strip; empty while hidden.</summary>
        public Rect GuiRect { get; private set; }
        float zoom = 1; Vector2 centre; bool centred;

        public void Locate(int incidentId) { FocusId = incidentId; FocusNote = null; Show = true; }
        public void Unlocate() { FocusId = 0; }

        public static System.Numerics.Vector2 Where(STP.Core.Sim.Incident i) => i.Robot != null && !i.Robot.Gone ? i.Robot.Pos : i.Pos;

        Transform MakeMarker(string name, Mesh m, int order)
        {
            var go = new GameObject(name); go.layer = Labels.MiniOnlyLayer; if (Runner != null) go.transform.SetParent(Runner.transform, false);
            go.AddComponent<MeshFilter>().sharedMesh = m; var r = go.AddComponent<MeshRenderer>(); r.sharedMaterial = MapRenderer.Mat; r.sortingOrder = order;
            return go.transform;
        }

        void Markers(float mpm, bool on)
        {
            var sim = Runner != null ? Runner.Sim : null;
            OpenIncidents.Clear();
            if (sim != null && sim.Incidents != null) foreach (var i in sim.Incidents.All) if (i.Grid && i.Open) OpenIncidents.Add(i);
            if (dotMesh == null)
            {
                var a = new MeshBuilder(); a.Disc(new System.Numerics.Vector2(0, 0), 0.62f, Color.white, 0); a.Disc(new System.Numerics.Vector2(0, 0), 0.48f, IncidentColour, -0.01f); a.Disc(new System.Numerics.Vector2(0, 0), 0.16f, Color.white, -0.02f); dotMesh = a.ToMesh();
                var b = new MeshBuilder(); b.Ring(new System.Numerics.Vector2(0, 0), 1f, 0.16f, IncidentColour, 0, 28); pulseMesh = b.ToMesh();
                var c = new MeshBuilder(); c.Ring(new System.Numerics.Vector2(0, 0), 1f, 0.12f, new Color(0.1f, 0.1f, 0.12f), 0, 32); c.Ring(new System.Numerics.Vector2(0, 0), 0.88f, 0.08f, Color.white, -0.01f, 32); ringMesh = c.ToMesh();
            }
            gone.Clear(); foreach (var k in markers.Keys) gone.Add(k);
            float t = Time.unscaledTime;
            foreach (var i in OpenIncidents)
            {
                gone.Remove(i.Id);
                if (!markers.TryGetValue(i.Id, out var mk)) { mk = (MakeMarker("Incident marker " + i.Id, dotMesh, 210), MakeMarker("Incident pulse " + i.Id, pulseMesh, 209)); markers[i.Id] = mk; }
                var p = Where(i); bool f = i.Id == FocusId;
                float px = (f ? 9f : 6.5f) * mpm, ph = Mathf.Repeat(t * 0.8f + i.Id * 0.37f, 1f);
                mk.dot.position = new Vector3(p.X, p.Y, -3.3f); mk.dot.localScale = Vector3.one * px * (1 + 0.12f * Mathf.Sin(t * 6f));
                mk.pulse.position = new Vector3(p.X, p.Y, -3.25f); mk.pulse.localScale = Vector3.one * px * (1.1f + 1.6f * ph);   // expanding ring: "pulsing"
                if (mk.dot.gameObject.activeSelf != on) { mk.dot.gameObject.SetActive(on); }
                bool pv = on && ph < 0.8f; if (mk.pulse.gameObject.activeSelf != pv) mk.pulse.gameObject.SetActive(pv);
            }
            foreach (var k in gone) { var mk = markers[k]; Destroy(mk.dot.gameObject); Destroy(mk.pulse.gameObject); markers.Remove(k); }
            if (FocusId != 0 && !OpenIncidents.Exists(i => i.Id == FocusId))
            {   // resolved (or no longer open) while highlighted: the highlight ends by itself; the incident stays in the history
                var inc = sim?.Incidents?.ById(FocusId); FocusNote = "Incident #" + FocusId + (inc != null ? " resolved (" + inc.StageLabel.ToLowerInvariant() + ")" : " closed") + " — kept in the Console history.";
                FocusId = 0;
            }
            if (focusRing == null) focusRing = MakeMarker("Incident located ring", ringMesh, 212);
            bool fr = on && FocusId != 0; if (focusRing.gameObject.activeSelf != fr) focusRing.gameObject.SetActive(fr);
            if (fr)
            {
                var p = Where(OpenIncidents.Find(i => i.Id == FocusId));
                focusRing.position = new Vector3(p.X, p.Y, -3.35f); focusRing.localScale = Vector3.one * mpm * (16f + 2f * Mathf.Sin(t * 4f));
            }
        }

        void Start()
        {
            var go = new GameObject("MiniMap Camera"); if (Runner != null) go.transform.SetParent(Runner.transform, false); mini = go.AddComponent<Camera>(); mini.orthographic = true; mini.depth = (Main != null ? Main.depth : 0) + 1;
            mini.clearFlags = CameraClearFlags.SolidColor; mini.backgroundColor = new Color(0.86f, 0.83f, 0.77f);
            mini.cullingMask = ~(1 << Labels.Layer) & ~(1 << Buildings3D.Layer); mini.nearClipPlane = 0.1f; mini.farClipPlane = 200;
            var c = Bounds.center; go.transform.position = new Vector3(c.x, c.y, -50);
            mini.orthographicSize = Mathf.Max(Bounds.height, Bounds.width) / 2 * 1.02f;
            if (Main != null) Main.cullingMask &= ~(1 << Labels.MiniOnlyLayer);
            var f = new GameObject("MiniMap Frame"); f.layer = Labels.MiniOnlyLayer; frame = f.transform; if (Runner != null) frame.SetParent(Runner.transform, false);
            var mb = new MeshBuilder(); var col = new Color(0.07f, 0.09f, 0.15f);
            mb.Ribbon(new List<System.Numerics.Vector2> { new System.Numerics.Vector2(-0.5f, -0.5f), new System.Numerics.Vector2(0.5f, -0.5f), new System.Numerics.Vector2(0.5f, 0.5f), new System.Numerics.Vector2(-0.5f, 0.5f), new System.Numerics.Vector2(-0.5f, -0.5f) }, 0.03f, col, 0);
            f.AddComponent<MeshFilter>().sharedMesh = mb.ToMesh(); var fr = f.AddComponent<MeshRenderer>(); fr.sharedMaterial = MapRenderer.Mat; fr.sortingOrder = 200;
            // "you": the first-person player's position and heading
            var y = new GameObject("MiniMap You"); y.layer = Labels.MiniOnlyLayer; you = y.transform; if (Runner != null) you.SetParent(Runner.transform, false);
            var ab = new MeshBuilder(); ab.Disc(new System.Numerics.Vector2(0, 0), 0.5f, new Color(0.86f, 0.15f, 0.15f), 0); ab.Arrow(new System.Numerics.Vector2(0.55f, 0), new System.Numerics.Vector2(1, 0), 0.9f, new Color(0.86f, 0.15f, 0.15f), 0);
            y.AddComponent<MeshFilter>().sharedMesh = ab.ToMesh(); var yr = y.AddComponent<MeshRenderer>(); yr.sharedMaterial = MapRenderer.Mat; yr.sortingOrder = 201;
        }

        void LateUpdate()
        {
            if (mini == null || Main == null) return;
            if (!Hud.Typing && Input.GetKeyDown(KeyCode.M)) Show = !Show;
            bool on = Show && (Runner == null || Runner.View == ViewMode.FreeRoam);
            mini.enabled = on; frame.gameObject.SetActive(on);
            var pl = Runner != null ? Runner.Player : null; you.gameObject.SetActive(on && pl != null);
            float side = Mathf.Min(Screen.width, Screen.height) * 0.26f;
            if (!on) { GuiRect = Rect.zero; Markers(1, false); return; }
            mini.pixelRect = new Rect(Screen.width - side - 12, 12, side, side);
            GuiRect = new Rect(Screen.width - side - 12, Screen.height - 12 - side, side, side);
            // located incident: zoom onto it (≈ 240 m across, kept inside the map), else the whole map; eased, not snapped
            float full = Mathf.Max(Bounds.height, Bounds.width) / 2 * 1.02f, tz = 1; var tc = Bounds.center;
            if (FocusId != 0 && Runner != null && Runner.Sim != null)
            {
                var inc = Runner.Sim.Incidents.ById(FocusId);
                if (inc != null) { var p = Where(inc); tz = Mathf.Min(1, 120f / full); tc = new Vector2(Mathf.Clamp(p.X, Bounds.xMin + full * tz, Bounds.xMax - full * tz), Mathf.Clamp(p.Y, Bounds.yMin + full * tz, Bounds.yMax - full * tz)); }
            }
            if (!centred) { centre = Bounds.center; centred = true; }
            float k = 1 - Mathf.Exp(-Time.unscaledDeltaTime * 6f); zoom = Mathf.Lerp(zoom, tz, k); centre = Vector2.Lerp(centre, tc, k);
            mini.orthographicSize = full * zoom; mini.transform.position = new Vector3(centre.x, centre.y, -50);
            float mpm = mini.orthographicSize * 2 / side;   // metres per minimap pixel
            Markers(mpm, true);
            if (pl != null) { you.position = new Vector3(pl.Pos.X, pl.Pos.Y, -3.1f); you.rotation = Quaternion.Euler(0, 0, pl.Yaw * Mathf.Rad2Deg); you.localScale = Vector3.one * 9 * mpm; }
            if (!Main.orthographic) { frame.gameObject.SetActive(false); return; }   // first-person: the arrow is the view
            float h = Main.orthographicSize * 2, w = h * Main.aspect;
            frame.position = new Vector3(Main.transform.position.x, Main.transform.position.y, -3); frame.rotation = Quaternion.identity;
            frame.localScale = new Vector3(w, h, 1);   // unit-square outline scaled to the main view
        }
    }
}
