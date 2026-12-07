// PROTOCOL GRID view (Tab): ONLY what the City Grid knows — robots at their last REPORTED position and heading, the status
// of each street segment from robot reports, active instructions / routes, blocked segments. No people, no cars, no ground
// truth. Styled after the web Protocol Grid (V6 gridview.js): muted map, segment status lines (green clear, amber busy, red
// congested, dark blocked; purple edge = narrow 1-robot lane), robots as company-colour discs with a state ring (white
// normal, teal yielding / instructed, red not complying, grey dashed = no signal, purple = under operator control), a dark
// heading arrow that turns with the robot, its registered route line, and a legend.
// [UNITY CHANGE] Dark map interface (2026-12-02, after Apple Maps' dark mode): the Grid draws its own dark base map from the
// same map pipeline (ground, land use, roads, sidewalks, crossings, buildings, robot restaurants), flat symbols with no glow,
// light labels; recovery technicians on their way to / working at / leaving a robot are shown from the company's incident
// record (a role, never an identity: no people are shown or tracked); a robot with an open incident gets a soft halo (red:
// waiting for help, cyan: recovery in progress); the legend is a slide-out panel behind a "Legend" button (closed by default).
// Layout: the view is a SQUARE (pillarboxed between the panels, dark margins), so map proportions never stretch with the
// window. Sharp at every zoom: every symbol is vector geometry (meshes), not a texture, and robot icons and labels keep a
// constant on-screen size (never smaller than the robot's true size) so they stay legible zoomed out and never blur zoomed in.
using System.Collections.Generic;
using System.Linq;
using STP.Core.Grid;
using STP.Core.Nav;
using STP.Core.Sim;
using UnityEngine;
using V2 = System.Numerics.Vector2;

namespace STP.Unity
{
    public sealed class GridView : MonoBehaviour
    {
        public SimulationRunner Runner;
        public Rect Square { get; private set; }
        /// <summary>The mouse is over the Grid legend or robot panel (the camera ignores wheel / drag there).</summary>
        public static bool OverPanel;   // the Grid view's screen rectangle (pixels, GUI coordinates: y down)

        // dark map palette: status and symbol colours brightened for a dark background
        static readonly Color Free = Hex(0x30d158), Busy = Hex(0xffd60a), Congested = Hex(0xff453a), Blocked = Hex(0x9a9ea6),
            Teal = Hex(0x2ec4b6), Red = Hex(0xff453a), Grey = Hex(0x8e8e93), Purple = Hex(0xbf5af2), Arrow = Hex(0x1c1d21), Margin = Hex(0x0f1013),
            LabelC = Hex(0xe6e8eb), Select = Hex(0x3d8bff), Tech = Hex(0x64d2ff),
            DGround = Hex(0x191b1f), DPark = Hex(0x1a241f), DLand = Hex(0x1d1f24), DRoad = Hex(0x33363d), DBld = Hex(0x23262c), DBldEdge = Hex(0x30343b),
            DWalk = Hex(0x2a2d33), DShared = Hex(0x2f2d2a), DCross = Hex(0x2a2d33), DStripe = Hex(0x494d56), DShop = Hex(0xe8912d);
        static Color Hex(int v) => new Color(((v >> 16) & 255) / 255f, ((v >> 8) & 255) / 255f, (v & 255) / 255f);

        Camera backdrop; GameObject root, wash;
        sealed class TechIcon { public Transform T; public TextMesh Label; public LineRenderer Route; }
        readonly Dictionary<Pedestrian, TechIcon> techs = new Dictionary<Pedestrian, TechIcon>();
        Mesh techMesh, haloRed, haloTech;
        readonly List<(TextMesh t, Color light)> mapLabels = new List<(TextMesh, Color)>(); bool labelsDark;
        float legendT; bool legendOpen; Rect legendBtn;
        /// <summary>[2026-12-06 audit] Right edge (GUI x) of the Legend button and, while open, the legend panel: popups start right of it.</summary>
        public float LegendRight => Mathf.Max(legendBtn.xMax, legendT > 0.001f ? legendRect.xMax : 0);
        readonly Dictionary<string, MeshRenderer> segs = new Dictionary<string, MeshRenderer>();
        readonly Dictionary<SegStatus, Material> segMat = new Dictionary<SegStatus, Material>();
        Material unitMat;
        sealed class Icon { public Transform T; public MeshFilter Disc, Ring, Arrow, Sel, Halo; public TextMesh Label; public LineRenderer Route; public object RouteRef; public int Ri = -1; }
        readonly Dictionary<int, Icon> icons = new Dictionary<int, Icon>();
        readonly Dictionary<string, TextMesh> segTags = new Dictionary<string, TextMesh>();
        Mesh discM, discE, discGrey, ringWhite, ringTeal, ringRed, ringGrey, ringPurple, arrowMesh, selMesh;
        GUIStyle btn, btnPrimary;
        float lastR = 1; Rect panelRect, legendRect; bool showHistory; Vector2 histScroll; int confirmFor = -1;   // robot awaiting the "Request assistance" confirmation

        bool Active => Runner != null && Runner.Sim != null && Runner.View == ViewMode.ProtocolGrid;

        void Build()
        {
            var sim = Runner.Sim;
            root = new GameObject("Protocol Grid view"); root.transform.SetParent(transform, false);
            // dark base map over the Free Roam map (same geometry from the map pipeline, dark palette)
            wash = new GameObject("dark map"); wash.transform.SetParent(root.transform, false);
            DarkMap(sim, wash.transform);
            // segment status lines along the robot walkways of each Grid edge (one mesh per segment, recoloured by status)
            foreach (var s in new[] { SegStatus.Free, SegStatus.Busy, SegStatus.Congested, SegStatus.Blocked })
            { var c = s == SegStatus.Free ? Free : s == SegStatus.Busy ? Busy : s == SegStatus.Congested ? Congested : Blocked; c.a = s == SegStatus.Free ? 0.5f : 0.92f; segMat[s] = MapRenderer.NewMat(c); }
            unitMat = MapRenderer.NewMat(new Color(Purple.r, Purple.g, Purple.b, 0.85f));
            var bySeg = sim.RobotNet.Edges.Where(e => e.Kind == EdgeKind.Along).GroupBy(e => e.Seg);
            foreach (var g in bySeg)
            {
                if (sim.Grid.G == null || !sim.Grid.G.Edges.ContainsKey(g.Key)) continue;
                bool unit = sim.Grid.G.Edges[g.Key].Unit != null;
                var mb = new MeshBuilder(); var ub = new MeshBuilder();
                foreach (var e in g) { float w = Mathf.Clamp(e.Width * 0.55f, 1.0f, 2.4f); mb.Ribbon(e.Pts, w, Color.white, 0); if (unit) ub.Ribbon(e.Pts, w + 0.9f, Color.white, 0); }
                var go = Layer(mb.ToMesh(), "seg " + g.Key, -0.03f, -450); segs[g.Key] = go.GetComponent<MeshRenderer>();
                if (unit) { var u = Layer(ub.ToMesh(), "unit " + g.Key, -0.025f, -460); u.GetComponent<MeshRenderer>().sharedMaterial = unitMat; }
            }
            // robot icon meshes (unit radius; scaled per frame to a constant screen size)
            discM = Disc(EntityRenderer.Meituan); discE = Disc(EntityRenderer.Eleme); discGrey = Disc(Hex(0x5b5f66));
            ringWhite = RingM(LabelC, false); ringTeal = RingM(Teal, false); ringRed = RingM(Red, false); ringGrey = RingM(Grey, true); ringPurple = RingM(Purple, false);
            var ab = new MeshBuilder(); ab.Tri(new V2(1.95f, 0), new V2(1.22f, 0.5f), new V2(1.22f, -0.5f), LabelC, 0); ab.Tri(new V2(1.0f, 0), new V2(0.25f, 0.34f), new V2(0.25f, -0.34f), Arrow, -0.001f); arrowMesh = ab.ToMesh();
            var sb = new MeshBuilder(); for (int i = 0; i < 24; i += 2) { float a0 = i * Mathf.PI / 12, a1 = (i + 1) * Mathf.PI / 12; sb.Bar(new V2(Mathf.Cos(a0), Mathf.Sin(a0)) * 2.1f, new V2(Mathf.Cos(a1), Mathf.Sin(a1)) * 2.1f, 0.16f, Select, 0); } selMesh = sb.ToMesh();
            // incident halos (unit radius, behind the disc) and the technician marker: a diamond, so it never reads as a robot
            var hr = new MeshBuilder(); hr.Ring(new V2(0, 0), 2.45f, 0.55f, new Color(Red.r, Red.g, Red.b, 0.55f), 0, 48); haloRed = hr.ToMesh();
            var ht = new MeshBuilder(); ht.Ring(new V2(0, 0), 2.45f, 0.55f, new Color(Tech.r, Tech.g, Tech.b, 0.6f), 0, 48); haloTech = ht.ToMesh();
            var tb = new MeshBuilder();
            tb.Polygon(new[] { new V2(1.3f, 0), new V2(0, 1.3f), new V2(-1.3f, 0), new V2(0, -1.3f) }, Arrow, 0);
            tb.Polygon(new[] { new V2(1.05f, 0), new V2(0, 1.05f), new V2(-1.05f, 0), new V2(0, -1.05f) }, Tech, -0.001f);
            tb.Disc(new V2(0, 0), 0.32f, Arrow, -0.002f, 16); techMesh = tb.ToMesh();
            // map names: recoloured for the dark map while the Grid is shown
            var mr = FindAnyObjectByType<MapRenderer>();
            if (mr != null) foreach (var t in mr.GetComponentsInChildren<TextMesh>(true)) if (t.name.StartsWith("street ") || t.name.StartsWith("building ") || t.name.StartsWith("business ")) mapLabels.Add((t, t.color));
            // the dark margins around the square
            backdrop = new GameObject("Grid backdrop", typeof(Camera)).GetComponent<Camera>(); backdrop.transform.SetParent(transform, false);
            backdrop.clearFlags = CameraClearFlags.SolidColor; backdrop.backgroundColor = Margin; backdrop.cullingMask = 0; backdrop.depth = -50; backdrop.enabled = false;
        }

        /// <summary>The Grid's dark base map, drawn from the map pipeline's own geometry (sortingOrder above the Free Roam map
        /// layers, below the Grid's status lines and symbols): ground, land use, roads, pedestrian areas, crossings, buildings and
        /// robot restaurants. Pedestrian areas (sidewalks, shared streets, crossings) are a shade lighter than the ground.</summary>
        void DarkMap(Simulation sim, Transform parent)
        {
            var map = sim.Map;
            var g = new MeshBuilder(); g.Square(new V2(0, 0), 8000, DGround, 0); Layer(g.ToMesh(), "dark ground", -0.02f, -560, parent);
            var lu = new MeshBuilder(); foreach (var a in map.LandUse) lu.Polygon(a.Polygon, a.Kind == "park" || a.Kind == "pitch" || a.Kind == "recreation_ground" ? DPark : DLand, 0);
            Layer(lu.ToMesh(), "dark land use", -0.02f, -555, parent);
            var rd = new MeshBuilder(); foreach (var seg in map.Segments.Values) if (seg.IsRoad && !seg.Shared) rd.Ribbon(seg.CarLine, (float)seg.CarriagewayW, DRoad, 0);
            Layer(rd.ToMesh(), "dark roads", -0.02f, -550, parent);
            var wk = new MeshBuilder(); var cr = new MeshBuilder();
            foreach (var e in sim.PedNet.Edges)
            {
                if (e.Twin >= 0 && e.Twin < e.Id) continue;
                STP.Core.Map.MapSegment sg; map.Segments.TryGetValue(e.Seg ?? "", out sg);
                if (e.Kind == EdgeKind.Along) wk.Ribbon(e.Pts, e.Width, sg != null && sg.Shared ? DShared : DWalk, 0);
                else if (e.Kind == EdgeKind.Corner) wk.Ribbon(e.Pts, Mathf.Max(1f, e.Width), DWalk, 0);
                else { var a = e.Pts[0]; var b = e.Pts[e.Pts.Count - 1]; cr.Bar(a, b, WalkNetwork.CrossingWidth, DCross, 0); cr.Dashed(new List<V2> { a, b }, WalkNetwork.CrossingWidth * 0.8f, 0.5f, 0.5f, DStripe, -0.001f); }
            }
            Layer(wk.ToMesh(), "dark walkways", -0.02f, -545, parent); Layer(cr.ToMesh(), "dark crossings", -0.02f, -540, parent);
            var bl = new MeshBuilder(); foreach (var b in map.Buildings) { bl.Polygon(b.Footprint, DBld, 0); bl.Outline(b.Footprint, 0.3f, DBldEdge, -0.001f); }
            foreach (var b in map.Placeholders) { bl.Polygon(b.Footprint, DBld, 0); bl.Outline(b.Footprint, 0.2f, DBldEdge, -0.001f); }
            Layer(bl.ToMesh(), "dark buildings", -0.02f, -535, parent);
            var sh = new MeshBuilder(); foreach (var r in sim.Restaurants.All) { sh.Square(r.Business.P, 2.6f, DGround, 0); sh.Square(r.Business.P, 2.0f, DShop, -0.001f); }
            Layer(sh.ToMesh(), "dark restaurants", -0.02f, -530, parent);
        }

        static Mesh Disc(Color c) { var b = new MeshBuilder(); b.Disc(new V2(0, 0), 1, c, 0, 48); return b.ToMesh(); }
        static Mesh RingM(Color c, bool dashed)
        {
            var b = new MeshBuilder();
            if (!dashed) b.Ring(new V2(0, 0), 1.14f, 0.28f, c, -0.001f, 48);
            else for (int i = 0; i < 16; i += 2) { float a0 = i * Mathf.PI / 8, a1 = (i + 1) * Mathf.PI / 8; b.Bar(new V2(Mathf.Cos(a0), Mathf.Sin(a0)) * 1.14f, new V2(Mathf.Cos(a1), Mathf.Sin(a1)) * 1.14f, 0.28f, c, -0.001f); }
            return b.ToMesh();
        }

        GameObject Layer(Mesh m, string name, float z, int order, Transform parent = null)
        {
            var go = new GameObject(name); go.transform.SetParent(parent ?? root.transform, false); go.transform.localPosition = new Vector3(0, 0, z);
            go.AddComponent<MeshFilter>().sharedMesh = m; var mr = go.AddComponent<MeshRenderer>(); mr.sharedMaterial = MapRenderer.Mat; mr.sortingOrder = order;
            return go;
        }

        MeshFilter Part(Transform parent, Mesh m, float z, int order) { var go = Layer(m, m.name, z, order, parent); return go.GetComponent<MeshFilter>(); }

        Icon NewIcon(RobotView v)
        {
            var t = new GameObject("grid robot " + v.Label).transform; t.SetParent(root.transform, false);
            var ic = new Icon { T = t };
            ic.Route = new GameObject("route").AddComponent<LineRenderer>(); ic.Route.transform.SetParent(root.transform, false);
            ic.Route.material = MapRenderer.NewMat(Color.white); ic.Route.numCapVertices = 4; ic.Route.numCornerVertices = 2; ic.Route.sortingOrder = 90; ic.Route.useWorldSpace = true;
            var col = v.Company == "M" ? EntityRenderer.Meituan : EntityRenderer.Eleme; col.a = 0.55f; ic.Route.startColor = ic.Route.endColor = col;
            ic.Halo = Part(t, haloRed, -0.059f, 119);
            ic.Disc = Part(t, discM, -0.06f, 120); ic.Ring = Part(t, ringWhite, -0.061f, 121); ic.Arrow = Part(t, arrowMesh, -0.062f, 122); ic.Sel = Part(t, selMesh, -0.063f, 123);
            ic.Label = Labels.Make(root.transform, "grid tag " + v.Label, v.Label, Vector2.zero, 1f, LabelC, 0, -0.07f, 130);
            ic.Label.anchor = TextAnchor.LowerCenter; ic.Label.fontStyle = FontStyle.Bold;
            return ic;
        }

        /// <summary>Click a robot icon to select it (opens its panel); click empty map to close the panel.</summary>
        void Update()
        {
            if (!Active || root == null || Hud.GuideOpen || Hud.Typing || !Input.GetMouseButtonDown(0)) return;
            var gm = new Vector2(Input.mousePosition.x, Screen.height - Input.mousePosition.y);
            if (Hud.MouseOverUi || OverPanel || panelRect.Contains(gm) || legendRect.Contains(gm) || legendBtn.Contains(gm) || !Square.Contains(gm)) return;
            var cam = Camera.main; if (cam == null) return;
            var w = cam.ScreenToWorldPoint(Input.mousePosition); int best = 0; float bd = lastR * 1.6f;
            foreach (var v in GridKnowledge.Robots(Runner.Sim.Grid, Runner.Sim.Time))
            {
                Icon ic; if (!icons.TryGetValue(v.Id, out ic) || !ic.T.gameObject.activeSelf) continue;   // only what is drawn can be picked
                float d = Vector2.Distance(new Vector2(w.x, w.y), new Vector2(v.Pos.X, v.Pos.Y)); if (d < bd) { bd = d; best = v.Id; }
            }
            if (best != Hud.Selected) { showHistory = false; Runner.Sim.Operator.Message = null; }
            Hud.Selected = best;
        }

        void LateUpdate()
        {
            var cam = Camera.main; if (cam == null || Runner == null || Runner.Sim == null) return;
            bool on = Active;
            if (root == null) { if (!on) { if (cam.rect != new Rect(0, 0, 1, 1)) cam.rect = new Rect(0, 0, 1, 1); return; } Build(); }   // [UNITY CHANGE] a new runner after a demo left in the Grid view: full viewport again
            if (root.activeSelf != on) root.SetActive(on);
            backdrop.enabled = on;
            if (labelsDark != on) { labelsDark = on; foreach (var (t, c) in mapLabels) if (t != null) t.color = on ? DarkLabel(t.name, c) : c; }
            if (!on) { if (cam.rect != new Rect(0, 0, 1, 1)) cam.rect = new Rect(0, 0, 1, 1); Square = new Rect(0, 0, Screen.width, Screen.height); return; }
            // square viewport between the panels (below the top bar)
            // panel widths follow the HUD (Ui scale): Sandbox 380, Console 430 (+ 12 margin) design pixels
            float x0 = Hud.SandboxOpen ? Mathf.Min(Ui.Pf(392), Screen.width * 0.45f) : Hud.DemoOpen ? Mathf.Min(Hud.DemoW + Ui.Pf(20), Screen.width * 0.4f) : 0, x1 = Screen.width - (Hud.ConsoleOpen ? Mathf.Min(Ui.Pf(442), Screen.width * 0.5f) : 0);
            float top = Ui.Pf(56), h = Screen.height - top - Ui.Pf(8), side = Mathf.Max(120, Mathf.Min(x1 - x0 - 16, h));
            float sx = (x0 + x1) / 2 - side / 2, sy = top + (h - side) / 2;
            Square = new Rect(sx, sy, side, side);
            var nr = new Rect(sx / Screen.width, 1 - (sy + side) / Screen.height, side / Screen.width, side / Screen.height);
            if (cam.rect != nr) cam.rect = nr;

            var sim = Runner.Sim; var G = sim.Grid;
            float wpp = Ui.S * 2 * cam.orthographicSize / Mathf.Max(1, cam.pixelHeight);   // metres per design pixel (screen pixel × UI scale: icons keep their size relative to the HUD)
            // segment status (Protocol OFF: the Grid receives nothing — no status lines)
            foreach (var kv in segs)
            {
                bool show = G.On; if (kv.Value.enabled != show) kv.Value.enabled = show; if (!show) continue;
                var m = segMat[G.Status(kv.Key)]; if (kv.Value.sharedMaterial != m) kv.Value.sharedMaterial = m;
            }
            var used = new HashSet<string>();
            if (G.On) foreach (var kv in G.AllSegs)
                {
                    if (kv.Value.Blocked == null || !sim.Map.Segments.ContainsKey(kv.Key)) continue;
                    var sg = sim.Map.Segments[kv.Key]; var mid = sg.Points[sg.Points.Count / 2];
                    SegTag(kv.Key, "✕ BLOCKED: " + kv.Value.Blocked, mid, LabelC, wpp); used.Add(kv.Key);
                }
            foreach (var kv in segTags) kv.Value.gameObject.SetActive(used.Contains(kv.Key));

            // robots: Grid-reported position and heading only
            var views = GridKnowledge.Robots(G, sim.Time); var seen = new HashSet<int>();
            float R = Mathf.Max(0.9f, 11 * wpp); lastR = R;   // constant ≈ 11 px radius on screen, never smaller than ~the robot itself
            bool tags = cam.orthographicSize < 160;
            foreach (var v in views)
            {
                if (!G.On && v.Age > GridKnowledge.Outdated) continue;   // OFF: only stale knowledge remains, then nothing
                seen.Add(v.Id); Icon ic; if (!icons.TryGetValue(v.Id, out ic)) icons[v.Id] = ic = NewIcon(v);
                bool lost = v.Link != Link.Connected; var gr = G.Robot(v.Id);
                bool manual = sim.Operator.Controlled != null && sim.Operator.Controlled.Id == v.Id;   // a command this operator gave (not robot state)
                bool yielding = gr != null && gr.Ins != null && gr.Ins.Cmd != GridCmd.Go, defying = gr != null && !gr.Compliant;
                ic.T.position = new Vector3(v.Pos.X, v.Pos.Y, 0); ic.T.localScale = Vector3.one * R;
                if (v.Dir.LengthSquared() > 1e-6f) ic.T.rotation = Quaternion.Euler(0, 0, Mathf.Atan2(v.Dir.Y, v.Dir.X) * Mathf.Rad2Deg);
                ic.Disc.sharedMesh = lost ? discGrey : v.Company == "M" ? discM : discE;
                ic.Ring.sharedMesh = lost ? ringGrey : manual ? ringPurple : defying ? ringRed : yielding ? ringTeal : ringWhite;
                ic.Arrow.gameObject.SetActive(!lost);   // heading unknown without a signal
                ic.Sel.gameObject.SetActive(Hud.Selected == v.Id);
                // an open incident on this robot (incident record): red halo while it waits for help, cyan while a technician works on it
                var oi = sim.Incidents.All.LastOrDefault(i => i.RobotId == v.Id && i.Grid && i.Open);
                ic.Halo.gameObject.SetActive(oi != null);
                if (oi != null) ic.Halo.sharedMesh = oi.Crew != null ? haloTech : haloRed;
                // label: name + what the Grid knows
                string st = lost ? "NO SIGNAL " + v.Age.ToString("0") + " s (last known)" : defying ? "NOT COMPLYING" : manual ? "OPERATOR CONTROL" : yielding ? gr.Ins.Cmd.ToString().ToUpper() : Short(v.Status);
                bool showTag = tags || Hud.Selected == v.Id || lost;
                ic.Label.gameObject.SetActive(showTag);
                if (showTag)
                {
                    string txt = v.Label + (st.Length > 0 ? " · " + st : ""); if (ic.Label.text != txt) ic.Label.text = txt;
                    ic.Label.color = lost ? Grey : defying ? Red : LabelC;
                    ic.Label.transform.position = new Vector3(v.Pos.X, v.Pos.Y + R * 2.1f, -0.07f); ic.Label.transform.localScale = Vector3.one * (wpp * 8f);
                }
                // registered route (Grid data): the street segments still ahead, along their centre lines
                bool route = G.On && !lost && gr != null && gr.Route != null && gr.Ri < gr.Route.Count;
                ic.Route.enabled = route;
                if (route)
                {
                    if (!ReferenceEquals(ic.RouteRef, gr.Route) || ic.Ri != gr.Ri)
                    {
                        ic.RouteRef = gr.Route; ic.Ri = gr.Ri; var pts = new List<Vector3> { new Vector3(v.Pos.X, v.Pos.Y, -0.05f) };
                        for (int i = gr.Ri; i < gr.Route.Count; i++)
                        {
                            STP.Core.Map.MapSegment ms; if (!sim.Map.Segments.TryGetValue(gr.Route[i].E, out ms)) continue;
                            var p = ms.A == gr.Route[i].From ? ms.Points : Polyline.Reverse(ms.Points);
                            for (int k = i == gr.Ri ? p.Count / 2 : 0; k < p.Count; k++) pts.Add(new Vector3(p[k].X, p[k].Y, -0.05f));
                        }
                        ic.Route.positionCount = pts.Count; ic.Route.SetPositions(pts.ToArray());
                    }
                    else ic.Route.SetPosition(0, new Vector3(v.Pos.X, v.Pos.Y, -0.05f));
                    ic.Route.widthMultiplier = Mathf.Max(0.6f, 4 * wpp);
                }
                if (!ic.T.gameObject.activeSelf) ic.T.gameObject.SetActive(true);
            }
            foreach (var kv in icons) if (!seen.Contains(kv.Key)) { kv.Value.T.gameObject.SetActive(false); kv.Value.Label.gameObject.SetActive(false); kv.Value.Route.enabled = false; }
            Technicians(sim, R, wpp);
        }

        /// <summary>[UNITY CHANGE] Recovery technicians from the companies' incident records (dispatched, travelling, at the robot,
        /// or walking away after the job): a role marker, its live reported position, its walking route and its status. Nobody
        /// else on foot is ever shown.</summary>
        void Technicians(Simulation sim, float R, float wpp)
        {
            var live = new HashSet<Pedestrian>();
            if (sim.Grid.On)
                foreach (var inc in sim.Incidents.All)
                {
                    if (!inc.Grid) continue;
                    var p = inc.Crew ?? inc.Departing; if (p == null || p.Gone || live.Contains(p)) continue;
                    if (inc.Crew == null && !p.Leaving) continue;   // reassigned to another incident: drawn from that record
                    live.Add(p);
                    TechIcon t; if (!techs.TryGetValue(p, out t)) techs[p] = t = NewTech(p);
                    t.T.gameObject.SetActive(true); t.T.position = new Vector3(p.Pos.X, p.Pos.Y, 0); t.T.localScale = Vector3.one * (R * 0.8f);
                    string st = inc.Crew == p ? (inc.CrewStatus == "Traveling to incident" ? "traveling" : inc.CrewStatus == "Repairing" ? "repairing " + Mathf.RoundToInt(inc.Progress * 100) + "%" : (inc.CrewStatus ?? "dispatched").ToLowerInvariant()) : "completed · leaving";
                    string txt = "Technician · " + st + (inc.Crew == p ? " · " + inc.RobotLabel : "");
                    if (t.Label.text != txt) t.Label.text = txt;
                    t.Label.gameObject.SetActive(true); t.Label.transform.position = new Vector3(p.Pos.X, p.Pos.Y - R * 1.4f, -0.07f); t.Label.transform.localScale = Vector3.one * (wpp * 7.5f);
                    // walking route still ahead (pedestrian network), or the last metres to the robot
                    var pts = new List<Vector3> { new Vector3(p.Pos.X, p.Pos.Y, -0.05f) };
                    if (p.HasRoute)
                        for (int i = p.Leg; i < p.Route.Count; i++)
                        {
                            var lg = p.Route[i]; var ep = p.Net.Edges[lg.Edge].Pts; float a = i == p.Leg ? p.S : lg.From, b = lg.To;
                            var seg = Polyline.Sub(ep, Mathf.Min(a, b), Mathf.Max(a, b)); if (a > b) seg = Polyline.Reverse(seg);
                            foreach (var q in seg) pts.Add(new Vector3(q.X, q.Y, -0.05f));
                        }
                    else if (inc.Crew == p && !p.AtRobot && inc.Robot != null) pts.Add(new Vector3(inc.Robot.Pos.X, inc.Robot.Pos.Y, -0.05f));
                    t.Route.enabled = pts.Count > 1;
                    if (pts.Count > 1) { t.Route.positionCount = pts.Count; t.Route.SetPositions(pts.ToArray()); t.Route.widthMultiplier = Mathf.Max(0.45f, 3 * wpp); var c = Tech; c.a = inc.Crew == p ? 0.85f : 0.4f; t.Route.startColor = t.Route.endColor = c; }
                }
            foreach (var kv in techs) if (!live.Contains(kv.Key)) { kv.Value.T.gameObject.SetActive(false); kv.Value.Label.gameObject.SetActive(false); kv.Value.Route.enabled = false; }
            foreach (var gone in techs.Keys.Where(k => k.Gone).ToList()) { var t = techs[gone]; Destroy(t.T.gameObject); Destroy(t.Label.gameObject); Destroy(t.Route.gameObject); techs.Remove(gone); }
        }

        TechIcon NewTech(Pedestrian p)
        {
            var t = new TechIcon { T = new GameObject("grid technician").transform }; t.T.SetParent(root.transform, false);
            Part(t.T, techMesh, -0.064f, 126);
            t.Route = new GameObject("technician route").AddComponent<LineRenderer>(); t.Route.transform.SetParent(root.transform, false);
            t.Route.material = MapRenderer.NewMat(Color.white); t.Route.numCapVertices = 4; t.Route.numCornerVertices = 2; t.Route.sortingOrder = 91; t.Route.useWorldSpace = true;
            t.Label = Labels.Make(root.transform, "grid technician tag", "Technician", Vector2.zero, 1f, Tech, 0, -0.07f, 131); t.Label.anchor = TextAnchor.UpperCenter;
            return t;
        }

        /// <summary>Map names on the dark map: street names soft white, building names light grey, business names in a lighter tint of their colour.</summary>
        static Color DarkLabel(string name, Color c)
        {
            if (name.StartsWith("street ")) return c.r > 0.9f ? new Color(0.78f, 0.8f, 0.84f) : new Color(0.72f, 0.68f, 0.6f);
            if (name.StartsWith("building ")) return new Color(0.55f, 0.57f, 0.61f);
            return Color.Lerp(c, Color.white, 0.45f);
        }

        static string Short(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            if (s.StartsWith("AVAILABLE")) return "PARKED"; if (s.Contains("UNDER REPAIR")) return s; if (s.Contains("OVERTURNED")) return "OVERTURNED";
            if (s.Contains("FAULT")) return "FAULT"; if (s.StartsWith("WAITING") || s.StartsWith("YIELD")) return "WAITING";
            return s.Length > 22 ? s.Substring(0, 22) + "…" : s;
        }

        void SegTag(string key, string text, V2 p, Color col, float wpp)
        {
            TextMesh tm; if (!segTags.TryGetValue(key, out tm)) { tm = Labels.Make(root.transform, "seg tag " + key, text, Vector2.zero, 1f, col, 0, -0.07f, 125); tm.anchor = TextAnchor.LowerCenter; tm.fontStyle = FontStyle.Bold; segTags[key] = tm; }
            if (tm.text != text) tm.text = text; tm.transform.position = new Vector3(p.X, p.Y + 6 * wpp, -0.07f); tm.transform.localScale = Vector3.one * (wpp * 8f);
        }

        void OnGUI()
        {
            if (!Active || Hud.GuideOpen) { OverPanel = false; return; }
            Ui.Ensure(); Ui.Skin(); Ui.Theme(true);
            if (btn == null || btn.fontSize != Ui.Px(11) || btn.normal.background != Ui.Btn.normal.background)
            {
                btn = new GUIStyle(Ui.Btn) { fontSize = Ui.Px(11), fixedHeight = Ui.Px(28), padding = new RectOffset(Ui.Px(6), Ui.Px(6), 0, 0) };
                btnPrimary = new GUIStyle(Ui.BtnPrimary) { fixedHeight = Ui.Px(32) };
            }
            var sim = Runner.Sim; float P(float x) => Ui.Pf(x);
            // legend control on the square's left edge; the panel slides out from that edge (closed by default)
            legendBtn = new Rect(Square.x + P(10), Square.y + P(10), P(96), P(30));
            if (Ui.ButtonAt(legendBtn, Ui.I.Map, "Legend", legendOpen ? Ui.BtnOn : Ui.Btn, legendOpen ? "Hide the map legend" : "What the symbols on the Grid mean")) legendOpen = !legendOpen;
            legendT = Mathf.MoveTowards(legendT, legendOpen ? 1 : 0, Time.unscaledDeltaTime * 6f);
            legendRect = Rect.zero;
            if (legendT > 0.001f) Legend(sim, Mathf.SmoothStep(0, 1, legendT));
            if (!sim.Grid.On)
            {   // Protocol OFF: say so on the map (the Grid receives nothing)
                var oc = new GUIContent("<b>Protocol OFF</b> · the Grid receives nothing; robots fade out as their last reports go stale");
                var os = new GUIStyle(Ui.Small) { wordWrap = false }; var sz = os.CalcSize(oc);
                var orr = new Rect(Square.x + P(10), Square.yMax - sz.y - P(26), Mathf.Min(sz.x + P(24), Square.width - P(20)), sz.y + P(14));
                GUI.Box(orr, GUIContent.none, Ui.Card); GUI.Label(new Rect(orr.x + P(12), orr.y + P(7), orr.width - P(20), sz.y), oc, os);
            }
            RobotPanel();
            Ui.DrawTooltip();
            var m = Event.current.mousePosition; OverPanel = panelRect.Contains(m) || legendRect.Contains(m) || legendBtn.Contains(m);
            Ui.Theme(false);
        }

        Vector2 legendScroll;
        /// <summary>The slide-out legend: every symbol the Grid draws, with a drawn sample and a short label.</summary>
        void Legend(Simulation sim, float e)
        {
            float P(float x) => Ui.Pf(x);
            float w = Mathf.Min(P(268), Square.width - P(20)), top = legendBtn.yMax + P(8), h = Mathf.Min(P(560), Square.yMax - top - P(10));
            GUI.BeginGroup(new Rect(Square.x, top, Square.width, h + P(8)));   // clipped to the map: it slides in from the square's edge
            var r = new Rect(P(10) - (w + P(20)) * (1 - e), 0, w, h);
            legendRect = new Rect(Square.x + r.x, top + r.y, r.width, r.height);
            var oldC = GUI.color; GUI.color = new Color(1, 1, 1, e);
            GUI.Box(r, GUIContent.none, Ui.Panel);
            GUILayout.BeginArea(new Rect(r.x + P(14), r.y + P(10), r.width - P(22), r.height - P(16)));
            GUILayout.BeginHorizontal(); GUILayout.Label("Map legend", Ui.H2); GUILayout.FlexibleSpace();
            if (GUILayout.Button(new GUIContent(Ui.I.Close, "Close"), new GUIStyle(Ui.BtnGhost) { font = Ui.Icons, fontSize = Ui.Px(15), padding = new RectOffset(0, 0, 0, 0) }, GUILayout.Width(P(26)), GUILayout.Height(P(24)))) legendOpen = false;
            GUILayout.EndHorizontal();
            legendScroll = GUILayout.BeginScrollView(legendScroll, GUIStyle.none, GUI.skin.verticalScrollbar);
            Ui.Label("Robots (last report)");
            Key(Sym.Disc, EntityRenderer.Meituan, "Meituan robot · arrow = heading");
            Key(Sym.Disc, EntityRenderer.Eleme, "Ele.me robot");
            Key(Sym.Ring, LabelC, "normal");
            Key(Sym.Ring, Teal, "following a Grid instruction");
            Key(Sym.Ring, Red, "not complying");
            Key(Sym.Ring, Purple, "under operator control");
            Key(Sym.Ring, Grey, "no signal · last known position");
            Key(Sym.Ring, Select, "selected robot");
            Ui.Label("Recovery");
            Key(Sym.Diamond, Tech, "technician (company-reported role)");
            Key(Sym.Line, Tech, "technician's walking route");
            Key(Sym.Halo, Red, "incident · waiting for help");
            Key(Sym.Halo, Tech, "recovery in progress");
            Ui.Label("Routes and streets");
            Key(Sym.Line, new Color(EntityRenderer.Meituan.r, EntityRenderer.Meituan.g, EntityRenderer.Meituan.b, 0.7f), "robot's registered route");
            Key(Sym.Bar, new Color(Free.r, Free.g, Free.b, 0.6f), "robot walkway · clear");
            Key(Sym.Bar, Busy, "busy");
            Key(Sym.Bar, Congested, "congested");
            Key(Sym.Bar, Blocked, "blocked (✕ tag: reported blockage)");
            Key(Sym.Bar, Purple, "one-robot lane (time slots)");
            Ui.Label("Pedestrian activity and places");
            Key(Sym.Bar, Busy, "busy / congested also mean people: robots report anonymous counts only");
            Key(Sym.Square, DWalk, "sidewalk · pedestrian area");
            Key(Sym.Stripes, DStripe, "pedestrian crossing");
            Key(Sym.Square, DShop, "robot restaurant (base)");
            GUILayout.Space(P(4));
            GUILayout.Label("People and cars are never shown or tracked on the Grid.", Ui.Faint);
            GUILayout.EndScrollView();
            GUILayout.EndArea();
            GUI.color = oldC;
            GUI.EndGroup();
        }

        enum Sym { Disc, Ring, Diamond, Halo, Line, Bar, Square, Stripes }
        /// <summary>One legend row: a drawn symbol sample and its label.</summary>
        static void Key(Sym s, Color c, string label)
        {
            float P(float x) => Ui.Pf(x);
            GUILayout.BeginHorizontal();
            var r = GUILayoutUtility.GetRect(P(22), P(18), GUILayout.Width(P(22)));
            if (Event.current.type == EventType.Repaint)
            {
                var ctr = r.center; float d = P(12);
                var box = new Rect(ctr.x - d / 2, ctr.y - d / 2, d, d);
                switch (s)
                {
                    case Sym.Disc: Ui.Fill(box, c, Ui.Px(6)); Ui.Fill(new Rect(box.x + P(3), ctr.y - P(1.5f), P(6), P(3)), Arrow, 1); break;
                    case Sym.Ring: Ui.Fill(box, c, Ui.Px(6)); Ui.Fill(new Rect(box.x + P(3), box.y + P(3), d - P(6), d - P(6)), Ui.PanelC, Ui.Px(3)); break;
                    case Sym.Halo: var hb = new Rect(ctr.x - P(8), ctr.y - P(8), P(16), P(16)); Ui.Fill(hb, new Color(c.r, c.g, c.b, 0.6f), Ui.Px(8)); Ui.Fill(new Rect(hb.x + P(3), hb.y + P(3), P(10), P(10)), Ui.PanelC, Ui.Px(5)); Ui.Fill(new Rect(ctr.x - P(3), ctr.y - P(3), P(6), P(6)), LabelC, Ui.Px(3)); break;
                    case Sym.Diamond:
                        var m0 = GUI.matrix; GUIUtility.RotateAroundPivot(45, ctr);
                        Ui.Fill(new Rect(ctr.x - P(5), ctr.y - P(5), P(10), P(10)), c, 2); Ui.Fill(new Rect(ctr.x - P(1.5f), ctr.y - P(1.5f), P(3), P(3)), Arrow, 1);
                        GUI.matrix = m0; break;
                    case Sym.Line: Ui.Fill(new Rect(r.x + P(1), ctr.y - P(1.5f), r.width - P(4), P(3)), c, 1); break;
                    case Sym.Bar: Ui.Fill(new Rect(r.x + P(1), ctr.y - P(3), r.width - P(4), P(6)), c, 2); break;
                    case Sym.Square: Ui.Fill(new Rect(box.x, box.y, d, d), c, 2); break;
                    case Sym.Stripes: Ui.Fill(new Rect(r.x + P(1), box.y, r.width - P(4), d), DCross, 2); for (int i = 0; i < 4; i++) Ui.Fill(new Rect(r.x + P(3) + i * P(4.5f), box.y + P(1), P(2.2f), d - P(2)), c, 1); break;
                }
            }
            GUILayout.Label(label, Ui.Muted);
            GUILayout.EndHorizontal();
        }

        static string Heading(System.Numerics.Vector2 d)
        {
            if (d.LengthSquared() < 1e-6f) return "unknown";
            float a = Mathf.Atan2(d.Y, d.X) * Mathf.Rad2Deg; string[] n = { "east", "north-east", "north", "north-west", "west", "south-west", "south", "south-east" };
            return n[((Mathf.RoundToInt(a / 45f) % 8) + 8) % 8];
        }
        static string Ago(double s) => s < 60 ? s.ToString(s < 10 ? "0.0" : "0") + " s" : (s / 60).ToString("0.0") + " min";

        /// <summary>Selected robot: what the Grid knows about it (reported data only, with its age) and the commands the operator
        /// may send. Fixed in the square's top-right corner; the map never moves for it.</summary>
        void RobotPanel()
        {
            panelRect = Rect.zero;
            var sim = Runner.Sim; var G = sim.Grid; int id = Hud.Selected; if (id == 0) return;
            var v = GridKnowledge.Robots(G, sim.Time).FirstOrDefault(x => x.Id == id); if (v == null) { Hud.Selected = 0; return; }
            var gr = G.Robot(id); var OP = sim.Operator; float P(float x) => Ui.Pf(x);
            var inc = sim.Incidents.All.LastOrDefault(i => i.RobotId == id && i.Grid && i.Open);
            float w = Mathf.Min(P(330), Square.width * 0.55f), h = Mathf.Min(Square.height - P(20), P(showHistory ? 560 : 430));
            var r = new Rect(Square.xMax - w - P(10), Square.y + P(10), w, h); panelRect = r;
            float a = Ui.FadeIn("robot" + id, true); var oldC = GUI.color; GUI.color = new Color(1, 1, 1, a);
            GUI.Box(r, GUIContent.none, Ui.Panel);
            GUILayout.BeginArea(new Rect(r.x + P(14), r.y + P(12), r.width - P(28), r.height - P(20)));
            if (Ui.Header(Ui.I.Robot, v.Label, STP.Core.Sim.IncidentManager.CoName(v.Company))) { Hud.Selected = 0; GUILayout.EndArea(); GUI.color = oldC; return; }
            // what the Grid knows, and how fresh it is
            bool live = v.Link == Link.Connected;
            if (live) Ui.Status(Ui.Ok, "<b>Confirmed</b> · live report " + Ago(v.Age) + " ago");
            else if (v.Age < GridKnowledge.Outdated) Ui.Status(Ui.Busy, "<b>Outdated</b> · no signal, last report " + Ago(v.Age) + " ago");
            else Ui.Status(Ui.Alert, "<b>Unknown</b> · no signal for " + Ago(v.Age) + "; last known data only");
            GUILayout.Space(P(4));
            string street = gr != null && gr.Edge != null ? G.ELabel(gr.Edge) : null;
            Row(live ? "Position" : "Last known", v.Pos.X.ToString("0") + ", " + v.Pos.Y.ToString("0") + " m" + (street != null ? " · " + street : ""), 2);
            Row("Heading", live ? Heading(v.Dir) : "unknown (last " + Heading(v.Dir) + ")");
            Row("Status", (v.Status ?? "").ToLowerInvariant(), 2);
            if (gr != null && gr.Route != null && gr.Ri < gr.Route.Count)
            {
                var ahead = gr.Route.Skip(gr.Ri).Select(q => G.ELabel(q.E)).Distinct().ToList();
                Row("Route", ahead.Count + " street" + (ahead.Count == 1 ? "" : "s") + " left" + (gr.DestLabel != null ? " to " + gr.DestLabel : "") + "\n<color=" + Ui.MutedHex + ">" + string.Join(" → ", ahead.Take(4)) + (ahead.Count > 4 ? " → …" : "") + "</color>", 5);
            }
            else Row("Route", "none registered" + (live ? " (parked or between orders)" : ""), 5);
            var ins = gr?.Ins;
            Row("Instruction", (ins == null ? "none" : (ins.Cmd == STP.Core.Grid.GridCmd.Go ? "go-ahead" : ins.Cmd == STP.Core.Grid.GridCmd.Hold ? "hold" : "reroute") + " · " + ins.Why + " · " + (ins.Acked ? (ins.Followed == true ? "followed" : "confirmed") : "awaiting confirmation"))
                + (gr != null && !gr.Compliant ? "\n<color=" + Ui.AlertHex + ">Not complying with Grid instructions</color>" : ""), 3);
            if (inc != null)
            {
                GUILayout.BeginVertical(Ui.AlertCard);
                GUILayout.Label("<color=" + Ui.AlertHex + ">Incident #" + inc.Id + "</color> · " + inc.Title + " · " + inc.StageLabel + (inc.CrewStatus != null ? " · technician " + inc.CrewStatus.ToLowerInvariant() : "")
                    + (inc.Crew != null && !inc.Crew.AtRobot && inc.Robot != null ? " (" + System.Numerics.Vector2.Distance(inc.Crew.Pos, inc.Robot.Pos).ToString("0") + " m away)" : ""), Ui.Small);
                if (inc.Progress > 0 && inc.Progress < 1) Ui.Progress(inc.Progress, Ui.Accent);
                GUILayout.EndVertical();
            }
            GUILayout.Space(P(6));
            // actions (each one is a real Grid / company command; refusals say why)
            // [UNITY CHANGE] the only way a technician is dispatched: a confirmed player request (no duplicates)
            bool crewOn = inc != null && inc.Crew != null, asked = inc != null && inc.CrewAuthorized && !crewOn;
            if (crewOn || asked) { GUI.enabled = false; Ui.Button(Ui.I.Assist, crewOn ? "Technician " + (inc.CrewStatus ?? "dispatched").ToLowerInvariant() : "Assistance requested", btnPrimary); GUI.enabled = true; confirmFor = -1; }
            else if (confirmFor == id)
            {
                GUILayout.BeginVertical(Ui.Surface);
                GUILayout.Label("Request assistance for " + v.Label + "? Its company is notified; if it cannot be fixed remotely a recovery technician walks to it.", Ui.Small);
                GUILayout.BeginHorizontal();
                if (Ui.Button(Ui.I.Assist, "Confirm request", btnPrimary)) { OP.RequestAssistance(id); confirmFor = -1; }
                if (Ui.Button(Ui.I.Close, "Cancel", btn)) confirmFor = -1;
                GUILayout.EndHorizontal(); GUILayout.EndVertical();
            }
            else if (Ui.Button(Ui.I.Assist, "Request assistance", btnPrimary)) confirmFor = id;
            GUILayout.BeginHorizontal();
            if (Ui.Button(Ui.I.Refresh, "Update status", btn)) OP.RequestStatus(id);
            if (Ui.Button(Ui.I.Route, "Review route", btn)) OP.ReviewRoute(id);
            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();
            bool held = ins != null && ins.Cmd == STP.Core.Grid.GridCmd.Hold && ins.HoldLabel == STP.Core.Grid.CityGridCoordinator.OperatorHoldLabel;
            if (Ui.Button(held ? Ui.I.Play : Ui.I.Hold, held ? "Resume" : "Hold", btn)) { if (held) OP.Resume(id); else OP.Hold(id); }
            if (inc != null && Ui.Button(Ui.I.Escalate, "Escalate", btn)) OP.Notify(inc);
            if (Ui.Button(Ui.I.History, "History", showHistory ? new GUIStyle(Ui.BtnOn) { fontSize = btn.fontSize, fixedHeight = btn.fixedHeight, padding = btn.padding } : btn)) showHistory = !showHistory;
            GUILayout.EndHorizontal();
            // the latest answer: an incident on this robot closed in the last minute replaces the (now stale) request message
            var closed = inc == null ? sim.Incidents.All.LastOrDefault(i => i.RobotId == id && i.Grid && !i.Open && i.Log.Count > 0 && sim.Time - i.Log[i.Log.Count - 1].T < 60) : null;
            if (closed != null) { GUILayout.BeginVertical(Ui.Surface); Ui.Status(Ui.Ok, "<b>Incident #" + closed.Id + " closed</b> · " + closed.Log[closed.Log.Count - 1].Text, Ui.Small); GUILayout.EndVertical(); }
            if (!string.IsNullOrEmpty(OP.Message) && (closed == null || !OP.Message.Contains("incident #" + closed.Id + ")"))) { GUILayout.BeginVertical(Ui.Surface); GUILayout.Label(OP.Message, Ui.Small); GUILayout.EndVertical(); }
            if (showHistory)
            {
                histScroll = GUILayout.BeginScrollView(histScroll, GUIStyle.none, GUI.skin.verticalScrollbar);
                foreach (var i in sim.Incidents.All.Where(i => i.RobotId == id && i.Grid).Reverse())
                    GUILayout.Label("#" + i.Id + " " + i.Title + " · " + i.StageLabel + (i.Outcome != null ? " · outcome " + i.Outcome : ""), Ui.Small);
                foreach (var e in G.Log.Where(e => e.RobotId == id).Reverse().Take(8))
                    GUILayout.Label(e.T.ToString("0") + " s [" + e.Tag + "] " + e.Text, Ui.Faint);
                GUILayout.EndScrollView();
            }
            GUILayout.EndArea();
            GUI.color = oldC;
        }

        /// <summary>Label / value row in the robot panel.</summary>
        /// <summary>[2026-12-06 audit] minLines reserves room for the longest usual value, so the buttons below do not jump up and
        /// down while the live text (route, instruction, status) changes under the cursor.</summary>
        static void Row(string label, string value, int minLines = 1)
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label(label, Ui.Muted, GUILayout.Width(Ui.Pf(78)));
            GUILayout.Label(value, Ui.Small, GUILayout.MinHeight(minLines * Ui.Small.lineHeight + 2));
            GUILayout.EndHorizontal();
        }
    }
}
