// Draws the imported map from the simulation data (no hand-drawn geometry), with the Free Roam detail of the V6 reference
// (prototype/v6/realmap.js realDraw): land, building footprints with outlines and names, sidewalks (exactly the walk network the
// agents use) with paving joints and kerbs, carriageways with centre / lane lines and stop lines, bicycle lanes (map data:
// BikeLanes.cs) with arrows, bicycle symbols and junction links, zebras with tactile paving and working pedestrian signals
// (+ countdown), car signal heads, every business as a category dot with its name, robot restaurants, and street names.
// Everything is in metres (zoom scales it all together); labels and fine detail appear by zoom level (ZoomLod).
using System.Collections.Generic;
using System.Linq;
using STP.Core.Map;
using STP.Core.Nav;
using STP.Core.Sim;
using UnityEngine;
using V2 = System.Numerics.Vector2;

namespace STP.Unity
{
    public sealed class MapRenderer : MonoBehaviour
    {
        public static Material Mat;
        public GameObject Buildings3DRoot, Poles3DRoot; public int Estimated, Mapped;
        /// <summary>[UNITY CHANGE] Business dots and robot-restaurant squares on the ground. Off: Free Roam shows no ground markers.</summary>
        public static bool ShowGroundMarkers = false;
        readonly List<(long node, string seg, Material m, bool walk)> lamps3D = new List<(long, string, Material, bool)>();
        readonly List<(long node, string seg, MeshRenderer r, Material m)> heads = new List<(long, string, MeshRenderer, Material)>();
        readonly List<(long node, string seg, Material lamp, TextMesh count)> walkHeads = new List<(long, string, Material, TextMesh)>();
        Simulation sim;

        // V6 Free Roam palette (realmap.js)
        public static readonly Color PhBld = C("#e2d9c8"), PhEdge = C("#c9bda8");
        static Color LandUseColour(string k) => k == "pitch" || k == "recreation_ground" || k == "park" ? C("#d9e4cf") : k == "construction" ? C("#e3ddd0") : k == "commercial" || k == "retail" ? C("#ebe1d6") : C("#e6dfd1");
        public static readonly Color Ground = C("#ece6da"), Bld = C("#d9cdb8"), BldEdge = C("#b9ab92"), Sidewalk = C("#cfc6b4"), SharedWay = C("#d8d0c2"),
            Road = C("#4b5563"), Kerb = C("#e7e2d6"), Joint = C("#bdb39f"), Centre = C("#facc15"), LaneLine = new Color(1, 1, 1, 0.85f),
            BikeMapped = C("#15935f"), BikeInferred = C("#5cb88a"), Tactile = C("#e8b923"), Food = C("#e8710a"), Shop = C("#1a73e8"), Service = C("#5f6368");
        static Color C(string hex) { Color c; ColorUtility.TryParseHtmlString(hex, out c); return c; }

        public static Material NewMat(Color c)
        {
            var m = new Material(Shader.Find("Sprites/Default")); m.color = c; return m;
        }

        public void Build(Simulation s)
        {
            sim = s; if (Mat == null) Mat = NewMat(Color.white);
            var root = new GameObject("Map").transform; root.SetParent(transform, false);
            var lod = gameObject.AddComponent<ZoomLod>();
            var map = s.Map; var setback = s.PedNet.Setback;
            var road = new MeshBuilder(); var bld = new MeshBuilder(); var bldEdge = new MeshBuilder(); var walk = new MeshBuilder(); var paving = new MeshBuilder(); var kerb = new MeshBuilder();
            var marks = new MeshBuilder(); var bike = new MeshBuilder(); var bikeMarks = new MeshBuilder(); var bikeLinks = new MeshBuilder(); var zebra = new MeshBuilder(); var tactile = new MeshBuilder();
            var biz = new MeshBuilder(); var shops = new MeshBuilder();

            // carriageways, kerbs, centre / lane lines
            foreach (var seg in map.Segments.Values)
            {
                if (!seg.IsRoad || seg.Shared) continue;
                road.Ribbon(seg.CarLine, (float)seg.CarriagewayW, Road, 0);   // [UNITY CHANGE] the carriageway may be shifted (CarOffset)
                float L = STP.Core.Nav.Polyline.Length(seg.Points); var sb = setback[seg.Id];
                var core = STP.Core.Nav.Polyline.Sub(seg.Points, sb[0], Mathf.Max(sb[0] + 0.1f, L - sb[1]));
                float hw = (float)seg.CarriagewayW / 2;
                foreach (int side in new[] { +1, -1 }) kerb.Ribbon(STP.Core.Nav.Polyline.Offset(core, (float)seg.CarOffset + side * (hw - 0.08f)), 0.16f, Kerb, 0);
                // car band = carriageway minus bike lanes
                float lo, hi; seg.CarBand(out lo, out hi);
                float g0 = sb[0] > 0 ? sb[0] + WalkNetwork.CrossingWidth / 2 + 0.6f : 0, g1 = sb[1] > 0 ? sb[1] + WalkNetwork.CrossingWidth / 2 + 0.6f : 0;
                if (L - g0 - g1 < 4) continue;
                var inner0 = STP.Core.Nav.Polyline.Sub(seg.Points, g0, L - g1);
                int lanes = 0; bool mapped = seg.Tags.ContainsKey("lanes") && int.TryParse(seg.Tags["lanes"], out lanes) && lanes > 0;
                if (!mapped) lanes = seg.CarFwd && seg.CarBwd ? 2 : 1;
                if (seg.CarFwd && seg.CarBwd)
                {
                    float mid = (lo + hi) / 2;
                    if (hi - lo > 6f) marks.Dashed(STP.Core.Nav.Polyline.Offset(inner0, mid), 0.22f, 3f, 3f, Centre, 0);   // V6: yellow dashed centre line on two-way roads wider than 6 m
                    else if (hi - lo > 4f) marks.Dashed(STP.Core.Nav.Polyline.Offset(inner0, mid), 0.15f, 2f, 4f, Centre, 0);
                    int per = Mathf.Max(1, lanes / 2);
                    for (int i = 1; i < per; i++) { float o = (hi - mid) * i / per; marks.Dashed(STP.Core.Nav.Polyline.Offset(inner0, mid + o), 0.15f, 2f, 4f, LaneLine, 0); marks.Dashed(STP.Core.Nav.Polyline.Offset(inner0, mid - o), 0.15f, 2f, 4f, LaneLine, 0); }
                }
                else for (int i = 1; i < lanes; i++) marks.Dashed(STP.Core.Nav.Polyline.Offset(inner0, lo + (hi - lo) * i / lanes), 0.15f, 2f, 4f, LaneLine, 0);   // mapped lanes=* on one-way roads
                // stop lines before the zebras (traffic entering the junction: right-hand half, whole width on one-way roads)
                foreach (int end in new[] { 0, 1 })
                {
                    if ((end == 0 ? sb[0] : sb[1]) <= 0) continue;
                    long node = end == 0 ? seg.A : seg.B; bool entering = end == 0 ? seg.CarBwd : seg.CarFwd;   // cars reach A travelling b→a
                    if (!entering || map.Nodes[node].Segments.Count < 3) continue;
                    float d = end == 0 ? g0 : L - g1; V2 dir; var c = STP.Core.Nav.Polyline.At(seg.Points, d, out dir); var n = STP.Core.Nav.Polyline.Left(dir);
                    float a = lo, b = hi;
                    if (seg.CarFwd && seg.CarBwd) { float mid = (lo + hi) / 2; if (end == 1) { a = lo; b = mid; } else { a = mid; b = hi; } }   // a→b traffic keeps right (−side)
                    marks.Bar(c + n * a, c + n * b, 0.45f, Color.white, 0);
                }
            }

            // bicycle lanes (map data)
            foreach (var bl in map.Bikes.Lanes)
            {
                bool m = bl.Source == Provenance.Mapped; var fill = m ? BikeMapped : BikeInferred;
                bike.Ribbon(bl.Pts, bl.Width, fill, 0);
                var carSide = STP.Core.Nav.Polyline.Offset(bl.Pts, -bl.Side * (bl.Width / 2 + 0.08f));   // boundary towards the cars
                if (m) bikeMarks.Ribbon(carSide, 0.16f, Color.white, 0); else bikeMarks.Dashed(carSide, 0.16f, 1.5f, 1.5f, Color.white, 0);
                if (bl.Buffer > 0) bikeMarks.Dashed(STP.Core.Nav.Polyline.Offset(bl.Pts, -bl.Side * (bl.Width / 2 + bl.Buffer / 2 + 0.08f)), bl.Buffer * 0.8f, 0.6f, 0.9f, new Color(1, 1, 1, 0.55f), 0);   // track: hatched buffer
                float L = STP.Core.Nav.Polyline.Length(bl.Pts);
                for (float d = 6f; d < L - 3f; d += 24f)
                {
                    V2 dir; var p = STP.Core.Nav.Polyline.At(bl.Pts, d, out dir); var fwd = bl.Dir >= 0 ? dir : -dir;
                    bikeMarks.Bicycle(p, fwd, Mathf.Min(1.0f, bl.Width * 0.55f), Color.white, 0);
                    if (bl.Dir != 0) bikeMarks.Arrow(p + fwd * 2.6f, fwd, bl.Width * 0.5f, Color.white, 0);
                    else { bikeMarks.Arrow(p + dir * 2.6f, dir, bl.Width * 0.45f, Color.white, 0); bikeMarks.Arrow(p - dir * 2.6f, -dir, bl.Width * 0.45f, Color.white, 0); }
                }
            }
            // [UNITY CHANGE 2026-12-05] where a lane genuinely ends (BikeTransition): a dashed line across the lane end and a
            // diagonal arrow — bikes leaving merge into the carriageway, bikes arriving come in off it — so no lane just stops
            foreach (var t in map.Bikes.Transitions)
            {
                var l = t.Lane; var dirAB = t.AtB ? t.Dir : -t.Dir; var toCars = STP.Core.Nav.Polyline.Left(dirAB) * (-l.Side);
                var n = STP.Core.Nav.Polyline.Left(t.Dir) * (l.Width / 2);
                bikeMarks.Dashed(new List<V2> { t.P + n, t.P - n }, 0.14f, 0.35f, 0.3f, Color.white, 0);
                if (t.Exit) { var d = V2.Normalize(t.Dir + toCars * 0.7f); bikeMarks.Arrow(t.P - t.Dir * 2.2f, d, l.Width * 0.5f, Color.white, 0); }
                if (t.Entry) { var d = V2.Normalize(-t.Dir - toCars * 0.7f); bikeMarks.Arrow(t.P - t.Dir * 1.2f - toCars * 0.2f, d, l.Width * 0.45f, Color.white, 0); }
                bikeMarks.Bicycle(t.P - t.Dir * 4.4f, t.Exit ? t.Dir : -t.Dir, Mathf.Min(1.0f, l.Width * 0.55f), Color.white, 0);
            }
            foreach (var k in map.Bikes.Links)
            {
                var col = k.A.Source == Provenance.Mapped && k.B.Source == Provenance.Mapped ? BikeMapped : BikeInferred;
                if (k.Junction) bikeLinks.Blocks(k.Pts[0], k.Pts[1], k.Width, 0.6f, 0.6f, col, 0);   // "elephant's feet" across the junction
                else bikeLinks.Bar(k.Pts[0], k.Pts[1], k.Width, col, 0);
            }

            // walkways (the walk network itself), paving joints, zebras with tactile paving
            var sigWalk = new List<(WalkEdge e, V2 p0, V2 p1)>();
            foreach (var e in s.PedNet.Edges)
            {
                if (e.Twin >= 0 && e.Twin < e.Id) continue;
                MapSegment sg; map.Segments.TryGetValue(e.Seg ?? "", out sg);
                if (e.Kind == EdgeKind.Along)
                {
                    walk.Ribbon(e.Pts, e.Width, sg != null && sg.Shared ? SharedWay : Sidewalk, 0);
                    if (sg != null && !sg.Shared && e.Width >= 1.2f) { float L = STP.Core.Nav.Polyline.Length(e.Pts); for (float d = 1f; d < L - 0.5f; d += 2f) { V2 dir; var p = STP.Core.Nav.Polyline.At(e.Pts, d, out dir); var n = STP.Core.Nav.Polyline.Left(dir) * (e.Width / 2 - 0.05f); paving.Bar(p - n, p + n, 0.06f, Joint, 0); } }
                }
                else if (e.Kind == EdgeKind.Corner) walk.Ribbon(e.Pts, Mathf.Max(1f, e.Width), Sidewalk, 0);
                else
                {
                    V2 a = e.Pts[0], b = e.Pts[e.Pts.Count - 1];
                    if (sg != null)
                    {   // zebra and tactile strips at the kerbs of the crossed carriageway
                        var mid = (a + b) / 2; var d = STP.Core.Nav.Polyline.Norm(b - a); float hw = (float)sg.CarriagewayW / 2;
                        float ta = V2.Dot(a - mid, d), tb = V2.Dot(b - mid, d);
                        float pd; float pt = STP.Core.Nav.Polyline.Project(sg.Points, mid, out pd); V2 sd; var pc = STP.Core.Nav.Polyline.At(sg.Points, pt, out sd);
                        float tc = V2.Dot(pc + STP.Core.Nav.Polyline.Left(sd) * (float)sg.CarOffset - mid, d);   // carriageway centre on the zebra line
                        var k0 = mid + d * Mathf.Max(ta, tc - hw - 0.4f); var k1 = mid + d * Mathf.Min(tb, tc + hw + 0.4f);
                        zebra.Zebra(a, b, WalkNetwork.CrossingWidth, 0);
                        foreach (var kp in new[] { (k0, -d), (k1, d) }) { var q = kp.Item1 + kp.Item2 * 0.45f; var n = STP.Core.Nav.Polyline.Left(d) * (WalkNetwork.CrossingWidth * 0.4f); tactile.Bar(q - n, q + n, 0.6f, Tactile, 0); }
                        if (e.Signalised)
                        {   // [UNITY CHANGE] walk-signal poles beside the zebra on the kerb, not on the walking line
                            var w0 = map.SignalPoles?.Find(q => q.End == 0 && q.Node == e.Node && q.Seg == e.Seg); var w1 = map.SignalPoles?.Find(q => q.End == 1 && q.Node == e.Node && q.Seg == e.Seg);
                            sigWalk.Add((e, w0 != null ? w0.P : k0 - d * 1.2f, w1 != null ? w1.P : k1 + d * 1.2f));
                        }
                    }
                    else zebra.Zebra(a, b, WalkNetwork.CrossingWidth, 0);
                }
            }

            // buildings with outlines
            foreach (var b in map.Buildings) { bld.Polygon(b.Footprint, Bld, 0); bldEdge.Outline(b.Footprint, 0.3f, BldEdge, 0); }
            // [ASSUMPTION] placeholder blocks (land-use fill, no OSM outline): paler fill, thin outline, so they read as approximate
            foreach (var b in map.Placeholders) { bld.Polygon(b.Footprint, PhBld, 0); bldEdge.Outline(b.Footprint, 0.2f, PhEdge, 0); }
            // land-use areas (OSM landuse / leisure; the V6 "ctx" fill), under everything
            var lu = new MeshBuilder();
            foreach (var a in map.LandUse) lu.Polygon(a.Polygon, LandUseColour(a.Kind), 0);
            // businesses: category dots (V6 colours) with a white rim; robot restaurants as squares.
            // [UNITY CHANGE] Free Roam shows no markers on the ground (dots, squares, destination highlights): off unless
            // ShowGroundMarkers is set. The businesses and restaurants themselves (and their name labels) are unchanged.
            var depots = new HashSet<Business>(s.Restaurants.All.Select(r => r.Business));
            if (ShowGroundMarkers)
            {
                foreach (var bz in map.Businesses)
                {
                    if (depots.Contains(bz)) continue;
                    var col = bz.Category == "food" ? Food : bz.Category == "shop" ? Shop : Service;
                    biz.Disc(bz.P, 1.25f, Color.white, 0); biz.Disc(bz.P, 0.95f, col, 0);
                }
                foreach (var r in s.Restaurants.All) { shops.Square(r.Business.P, 2.8f, Color.white, 0); shops.Square(r.Business.P, 2.2f, r == s.Delivery.OrderRestaurant ? new Color(0.85f, 0.25f, 0.2f) : new Color(0.95f, 0.55f, 0.2f), 0); }
            }

            // first-person: one big ground plane under everything (the map edge does not end in the void) and the 3D buildings
            var gp = new MeshBuilder(); gp.Square(MapCentre(map), 6000, Ground, 0); Add(root, "Ground plane", gp, 0.4f);
            Buildings3DRoot = Buildings3D.Build(s, root, out Estimated, out Mapped);
            // [UNITY CHANGE] trees (Core/Nav/Greenery): 3D in first-person, flat canopy discs in the overhead map (under the walkways)
            if (map.Trees != null && map.Trees.Count > 0)
            {
                Trees3D.Build(map.Trees, root);
                var tc = new MeshBuilder();
                foreach (var tr in map.Trees) { tc.Disc(tr.P, tr.Crown, new Color(0.42f, 0.6f, 0.36f), 0, 12); tc.Disc(tr.P, tr.Crown * 0.72f, new Color(0.5f, 0.68f, 0.42f), 0, 12); }
                Add(root, "Tree canopies", tc, 0.25f);
            }
            // [UNITY CHANGE 2026-12-03] grass patches: flat irregular shapes on the ground (above land use, below roads and walkways —
            // they never overlap them); flower beds: low 3D clusters in first-person (Flowers3D), dots of colour in the overhead map
            if (map.Grass != null && map.Grass.Count > 0)
            {
                var gr = new MeshBuilder(); var gTints = new[] { new Color(0.55f, 0.70f, 0.42f), new Color(0.50f, 0.66f, 0.38f), new Color(0.60f, 0.73f, 0.45f), new Color(0.47f, 0.63f, 0.40f) };
                foreach (var g in map.Grass) gr.Polygon(g.Poly, gTints[(int)(g.Tint * 997) % gTints.Length], 0);
                Add(root, "Grass patches", gr, 0.33f);
            }
            if (map.Flowers != null && map.Flowers.Count > 0)
            {
                Flowers3D.Build(map.Flowers, root);
                var fl = new MeshBuilder(); foreach (var f in map.Flowers) fl.Disc(f.P, f.R, Flowers3D.Dot(f.Palette), 0, 8);
                Add(root, "Flower beds", fl, 0.32f);
            }
            Poles3DRoot = new GameObject("Signal poles 3D"); Poles3DRoot.layer = Buildings3D.Layer; Poles3DRoot.transform.SetParent(root, false);

            // layers, far → near: drawn in this order (sortingOrder), the tiny z offsets only keep them on the ground
            Add(root, "Land use", lu, 0.35f); Add(root, "Roads", road, 0.30f); Add(root, "Buildings", bld, 0.28f); Add(root, "Building outlines", bldEdge, 0.27f);
            Add(root, "Walkways", walk, 0.20f); var pv = Add(root, "Paving joints", paving, 0.195f); lod.Add(pv, 30);
            Add(root, "Kerbs", kerb, 0.19f); Add(root, "Road markings", marks, 0.18f);
            Add(root, "Bike lanes", bike, 0.17f); Add(root, "Bike lane markings", bikeMarks, 0.16f); Add(root, "Bike lane links", bikeLinks, 0.15f);
            Add(root, "Zebras", zebra, 0.10f); Add(root, "Tactile paving", tactile, 0.09f);
            // [UNITY CHANGE] streetlights (Nav.StreetLights): pole on the kerb, arm and lamp over the road
            if (map.StreetLights != null && map.StreetLights.Count > 0)
            {
                var sl = new MeshBuilder(); var poleCol = new Color(0.22f, 0.24f, 0.27f); var lampCol = new Color(1f, 0.86f, 0.45f);
                foreach (var l in map.StreetLights)
                {
                    var head = l.P + l.Out * StreetLights.ArmLength;
                    sl.Bar(l.P, head, 0.12f, poleCol, 0); sl.Disc(l.P, 0.2f, poleCol, 0); sl.Disc(head, 0.28f, lampCol, 0);
                }
                var slGo = Add(root, "Streetlights", sl, 0.07f); lod.Add(slGo, 160);
                StreetLights3D(map.StreetLights);
            }
            if (ShowGroundMarkers) { Add(root, "Businesses", biz, 0.05f); Add(root, "Robot restaurants", shops, 0.04f); }

            // car signal heads: one per road arm at each mapped signal node, recoloured every frame
            foreach (var kv in s.Signals.Group)
                foreach (var arm in kv.Value.Keys)
                {
                    var seg = map.Segments[arm]; var n = map.Nodes[kv.Key]; var d = WalkNetwork.OutDir(seg, kv.Key);
                    // [UNITY CHANGE] on the kerb at the stop line, clear of walkways and zebras (Nav.StreetLights.BuildSignalPoles)
                    var sp = map.SignalPoles?.Find(q => q.End < 0 && q.Node == kv.Key && q.Seg == arm);
                    var p = sp != null ? sp.P : n.P + d * (float)(seg.CarriagewayW / 2 + 4) + STP.Core.Nav.Polyline.Left(d) * (float)(seg.CarriagewayW / 2 + 0.6);
                    var go = new GameObject("Signal " + kv.Key + " " + arm); go.transform.SetParent(root, false);
                    var mb = new MeshBuilder(); mb.Square(p, 1.4f, Color.white, -0.04f); go.AddComponent<MeshFilter>().sharedMesh = mb.ToMesh();
                    var mr = go.AddComponent<MeshRenderer>(); var m = NewMat(Color.green); mr.sharedMaterial = m;
                    heads.Add((kv.Key, arm, mr, m)); lod.Add(go, ZoomLod.FirstPersonSize - 1);   // [UNITY CHANGE] flat map symbol: overhead only (first-person shows the 3D signal pole, not a square on the ground)
                    Pole(p, 3.4f, false, kv.Key, arm);
                }
            // pedestrian signals at both kerbs of every signalised zebra (walk = green figure, else red hand) + countdown
            var labelRoot = new GameObject("Labels").transform; labelRoot.SetParent(root, false);
            foreach (var w in sigWalk)
            {
                var go = new GameObject("Walk signal " + w.e.Node + " " + w.e.Seg); go.transform.SetParent(root, false);
                var box = new MeshBuilder(); var lamp = new MeshBuilder();
                foreach (var p in new[] { w.p0, w.p1 }) { box.Square(p, 1.3f, new Color(0.07f, 0.09f, 0.15f), -0.038f); lamp.Disc(p, 0.45f, Color.white, -0.04f); }
                go.AddComponent<MeshFilter>().sharedMesh = box.ToMesh(); go.AddComponent<MeshRenderer>().sharedMaterial = Mat;
                var lg = new GameObject("lamp"); lg.transform.SetParent(go.transform, false); lg.AddComponent<MeshFilter>().sharedMesh = lamp.ToMesh();
                var lm = NewMat(Color.red); lg.AddComponent<MeshRenderer>().sharedMaterial = lm;
                var cp = w.p0 + STP.Core.Nav.Polyline.Norm(w.p0 - w.p1) * 1.4f; var t = Labels.Make(labelRoot, "countdown", "", new Vector2(cp.X, cp.Y), 1.1f, Color.white, 0, -0.045f, 60);
                lod.Add(t.gameObject, 45);
                walkHeads.Add((w.e.Node, w.e.Seg, lm, t)); lod.Add(go, ZoomLod.FirstPersonSize - 1);   // [UNITY CHANGE] overhead only, like the car signal squares
                foreach (var p in new[] { w.p0, w.p1 }) Pole(p, 2.6f, true, w.e.Node, w.e.Seg);
            }

            // names: streets (along the street, white on the carriageway like V6), buildings, businesses
            var done = new Dictionary<string, int>();
            foreach (var seg in map.Segments.Values.OrderByDescending(x => x.Length))
            {
                string nm = !string.IsNullOrEmpty(seg.NameEn) ? seg.NameEn : seg.Name; if (string.IsNullOrEmpty(nm) || seg.Length < 45) continue;
                bool major = seg.Highway == "secondary" || seg.Highway == "tertiary"; int cnt; done.TryGetValue(nm, out cnt); if (cnt >= 3) continue; done[nm] = cnt + 1;
                V2 dir; var mp = STP.Core.Nav.Polyline.At(seg.Points, STP.Core.Nav.Polyline.Length(seg.Points) / 2, out dir);
                float ang = Mathf.Atan2(dir.Y, dir.X) * Mathf.Rad2Deg; if (ang > 90) ang -= 180; if (ang < -90) ang += 180;
                float h = seg.Shared ? 1.6f : Mathf.Clamp((float)seg.CarriagewayW * 0.32f, 1.8f, 3.6f);
                string txt = nm + (!string.IsNullOrEmpty(seg.NameEn) && !string.IsNullOrEmpty(seg.Name) ? "  " + seg.Name : "");
                var t = Labels.Make(labelRoot, "street " + nm, txt, new Vector2(mp.X, mp.Y), h, seg.Shared ? new Color(0.36f, 0.32f, 0.26f) : Color.white, ang, -0.05f, 55);
                lod.Add(t.gameObject, cnt == 0 && major ? 1e9f : cnt == 0 ? 260 : 120);   // zoomed out: major streets, one label each
            }
            foreach (var b in map.Buildings)
            {
                string nm = !string.IsNullOrEmpty(b.NameEn) ? b.NameEn : b.Name; if (string.IsNullOrEmpty(nm)) continue;
                var t = Labels.Make(labelRoot, "building " + nm, nm, new Vector2(b.Centroid.X, b.Centroid.Y), 2.2f, new Color(0.36f, 0.29f, 0.2f), 0, -0.05f, 52);
                lod.Add(t.gameObject, 110);
            }
            foreach (var bz in map.Businesses)
            {
                string nm = bz.DisplayName; if (string.IsNullOrEmpty(nm)) continue; if (nm.Length > 22) nm = nm.Substring(0, 21) + "…";
                bool depot = depots.Contains(bz);
                var t = Labels.Make(labelRoot, "business " + nm, nm, new Vector2(bz.P.X, bz.P.Y - 2.2f), 1.25f, depot ? new Color(0.7f, 0.33f, 0.02f) : bz.Category == "food" ? new Color(0.71f, 0.33f, 0.04f) : bz.Category == "shop" ? new Color(0.11f, 0.31f, 0.85f) : new Color(0.24f, 0.25f, 0.27f), 0, -0.05f, 53);
                lod.Add(t.gameObject, depot ? 70 : 40);
            }
        }

        void Update()
        {
            if (sim == null) return;
            foreach (var h in heads)
            {
                var l = sim.Signals.CarLight(h.node, h.seg, sim.Time);
                h.m.color = l == SignalLight.Green ? new Color(0.1f, 0.75f, 0.3f) : l == SignalLight.Amber ? new Color(0.95f, 0.7f, 0.1f) : new Color(0.85f, 0.15f, 0.15f);
            }
            foreach (var lp in lamps3D)
            {
                Color col;
                if (lp.walk) col = sim.Signals.WalkLeft(lp.node, lp.seg, sim.Time) > 0 ? new Color(0.13f, 0.77f, 0.37f) : new Color(0.94f, 0.27f, 0.27f);
                else { var l = sim.Signals.CarLight(lp.node, lp.seg, sim.Time); col = l == SignalLight.Green ? new Color(0.1f, 0.75f, 0.3f) : l == SignalLight.Amber ? new Color(0.95f, 0.7f, 0.1f) : new Color(0.85f, 0.15f, 0.15f); }
                if (lp.m.color != col) { lp.m.color = col; lp.m.SetColor("_EmissionColor", col * 0.8f); }
            }
            foreach (var w in walkHeads)
            {
                double left = sim.Signals.WalkLeft(w.node, w.seg, sim.Time); bool go = left > 0;
                w.lamp.color = go ? new Color(0.13f, 0.77f, 0.37f) : new Color(0.94f, 0.27f, 0.27f);
                if (w.count.gameObject.activeInHierarchy) { int sec = Mathf.CeilToInt((float)(go ? left : sim.Signals.WalkWait(w.node, w.seg, sim.Time))); string txt = (go ? "WALK " : "WAIT ") + sec + "s"; if (w.count.text != txt) w.count.text = txt; w.count.color = go ? new Color(0.13f, 0.6f, 0.3f) : new Color(0.8f, 0.15f, 0.15f); }
            }
        }

        // Flat map layers: Sprites/Default is transparent (no depth write), so the draw order is fixed by sortingOrder (roads
        // first … restaurants last), which works for the overhead orthographic view and the first-person perspective view
        // alike; z is only a few centimetres (ground level for the first-person eye). All below entities (≥ 0) and labels.
        static GameObject Add(Transform root, string name, MeshBuilder b, float z)
        {
            var go = new GameObject(name); go.transform.SetParent(root, false); go.transform.localPosition = new Vector3(0, 0, z * 0.1f);
            go.AddComponent<MeshFilter>().sharedMesh = b.ToMesh(); var mr = go.AddComponent<MeshRenderer>(); mr.sharedMaterial = Mat;
            mr.sortingOrder = -1000 + Mathf.RoundToInt((0.41f - z) * 1000);
            return go;
        }

        /// <summary>First-person: a signal pole with a lit head (car signal) or a walk lamp (pedestrian signal), recoloured live.</summary>
        void Pole(V2 p, float h, bool walk, long node, string seg)
        {
            var pole = GameObject.CreatePrimitive(PrimitiveType.Cube); Destroy(pole.GetComponent<Collider>()); pole.layer = Buildings3D.Layer;
            pole.transform.SetParent(Poles3DRoot.transform, false); pole.transform.localPosition = new Vector3(p.X, p.Y, -h / 2); pole.transform.localScale = new Vector3(0.12f, 0.12f, h);
            pole.GetComponent<MeshRenderer>().sharedMaterial = HumanFigures.Mat(new Color(0.2f, 0.22f, 0.25f));
            var head = GameObject.CreatePrimitive(PrimitiveType.Cube); Destroy(head.GetComponent<Collider>()); head.layer = Buildings3D.Layer;
            head.transform.SetParent(Poles3DRoot.transform, false); head.transform.localPosition = new Vector3(p.X, p.Y, -h - (walk ? 0.2f : 0.45f));
            head.transform.localScale = walk ? new Vector3(0.38f, 0.38f, 0.42f) : new Vector3(0.36f, 0.36f, 0.95f);
            var m = new Material(Shader.Find("Standard")); m.EnableKeyword("_EMISSION"); m.color = Color.gray; head.GetComponent<MeshRenderer>().sharedMaterial = m;
            lamps3D.Add((node, seg, m, walk));
        }

        /// <summary>First-person streetlights: all poles and arms in one mesh, all lamp heads in another (two draw calls).</summary>
        void StreetLights3D(List<StreetLight> lights)
        {
            var pv = new List<Vector3>(); var pt = new List<int>(); var hv = new List<Vector3>(); var ht = new List<int>();
            float H = StreetLights.Height, A = StreetLights.ArmLength;
            foreach (var l in lights)
            {
                var rot = Quaternion.Euler(0, 0, Mathf.Atan2(l.Out.Y, l.Out.X) * Mathf.Rad2Deg);
                var foot = new Vector3(l.P.X, l.P.Y, 0); var o = new Vector3(l.Out.X, l.Out.Y, 0);
                Box3(pv, pt, foot + new Vector3(0, 0, -H / 2), new Vector3(0.16f, 0.16f, H), rot);   // pole (up is −Z)
                Box3(pv, pt, foot + o * (A / 2) + new Vector3(0, 0, -H + 0.05f), new Vector3(A, 0.08f, 0.08f), rot);   // arm over the road
                Box3(hv, ht, foot + o * A + new Vector3(0, 0, -H + 0.1f), new Vector3(0.55f, 0.26f, 0.12f), rot);   // lamp head
            }
            var go = new GameObject("Streetlights 3D"); go.layer = Buildings3D.Layer; go.transform.SetParent(Poles3DRoot.transform, false);
            go.AddComponent<MeshFilter>().sharedMesh = Mesh3(pv, pt); go.AddComponent<MeshRenderer>().sharedMaterial = HumanFigures.Mat(new Color(0.22f, 0.24f, 0.27f));
            var hg = new GameObject("Streetlight lamps 3D"); hg.layer = Buildings3D.Layer; hg.transform.SetParent(Poles3DRoot.transform, false);
            var hm = new Material(Shader.Find("Standard")); hm.color = new Color(1f, 0.9f, 0.6f); hm.EnableKeyword("_EMISSION"); hm.SetColor("_EmissionColor", new Color(1f, 0.82f, 0.45f) * 0.8f);
            hg.AddComponent<MeshFilter>().sharedMesh = Mesh3(hv, ht); hg.AddComponent<MeshRenderer>().sharedMaterial = hm;
        }

        static Mesh Mesh3(List<Vector3> v, List<int> t)
        {
            var m = new Mesh { indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 }; m.SetVertices(v); m.SetTriangles(t, 0); m.RecalculateNormals(); m.RecalculateBounds(); return m;
        }

        /// <summary>A box (centre, size, rotation) with its own vertices per face (flat shading).</summary>
        static void Box3(List<Vector3> v, List<int> t, Vector3 c, Vector3 size, Quaternion rot)
        {
            var h = size / 2;
            Vector3[] n = { Vector3.right, Vector3.left, Vector3.up, Vector3.down, Vector3.forward, Vector3.back };
            foreach (var f in n)
            {
                var u = f.x != 0 ? Vector3.up : Vector3.right; var w = Vector3.Cross(f, u);
                // both windings, each with its own vertices (normals stay per face): the map axes (Z down) may mirror Unity's
                // handedness, so whichever winding faces the viewer is drawn and the other is back-face culled
                for (int pass = 0; pass < 2; pass++)
                {
                    int b = v.Count;
                    foreach (var (a, e) in new[] { (-1, -1), (1, -1), (1, 1), (-1, 1) })
                        v.Add(c + rot * Vector3.Scale(f + u * a + w * e, h));
                    if (pass == 0) { t.Add(b); t.Add(b + 1); t.Add(b + 2); t.Add(b); t.Add(b + 2); t.Add(b + 3); }
                    else { t.Add(b); t.Add(b + 2); t.Add(b + 1); t.Add(b); t.Add(b + 3); t.Add(b + 2); }
                }
            }
        }

        static V2 MapCentre(CityMap m)
        {
            V2 lo = new V2(float.MaxValue), hi = new V2(float.MinValue);
            foreach (var s in m.Segments.Values) foreach (var q in s.Points) { lo = V2.Min(lo, q); hi = V2.Max(hi, q); }
            return (lo + hi) / 2;
        }
    }

    /// <summary>Small vertex-coloured mesh builder (ribbons, polygons via ear clipping, squares, discs, dashes, arrows, zebra stripes).</summary>
    public sealed class MeshBuilder
    {
        readonly List<Vector3> v = new List<Vector3>(); readonly List<int> t = new List<int>(); readonly List<Color> c = new List<Color>();

        public void Ribbon(IList<V2> pts, float width, Color col, float z)
        {
            if (pts == null || pts.Count < 2) return;
            var left = STP.Core.Nav.Polyline.Offset(pts, width / 2); var right = STP.Core.Nav.Polyline.Offset(pts, -width / 2);
            for (int i = 1; i < pts.Count; i++) Quad(left[i - 1], right[i - 1], right[i], left[i], col, z);
        }

        /// <summary>Dashed line along a polyline (dash / gap in metres).</summary>
        public void Dashed(IList<V2> pts, float width, float dash, float gap, Color col, float z)
        {
            if (pts == null || pts.Count < 2) return;
            float L = STP.Core.Nav.Polyline.Length(pts);
            for (float d = gap / 2; d < L; d += dash + gap) Ribbon(STP.Core.Nav.Polyline.Sub(pts, d, Mathf.Min(L, d + dash)), width, col, z);
        }

        /// <summary>Straight bar from a to b, width w.</summary>
        public void Bar(V2 a, V2 b, float w, Color col, float z)
        {
            var d = STP.Core.Nav.Polyline.Norm(b - a); var n = STP.Core.Nav.Polyline.Left(d) * (w / 2);
            Quad(a + n, a - n, b - n, b + n, col, z);
        }

        /// <summary>Square blocks of side `size` every `size + gap` from a to b, `width` across (bike crossing "elephant's feet").</summary>
        public void Blocks(V2 a, V2 b, float width, float size, float gap, Color col, float z)
        {
            var d = STP.Core.Nav.Polyline.Norm(b - a); float L = V2.Distance(a, b); var n = STP.Core.Nav.Polyline.Left(d);
            for (float s = 0; s + size <= L + 0.01f; s += size + gap)
                foreach (float side in new[] { -1f, 1f }) { var p = a + d * (s + size / 2) + n * side * (width / 2 - size / 2); Bar(p - d * size / 2, p + d * size / 2, size, col, z); }
        }

        public void Arrow(V2 p, V2 dir, float size, Color col, float z)
        {
            var d = STP.Core.Nav.Polyline.Norm(dir); var n = STP.Core.Nav.Polyline.Left(d);
            Bar(p - d * size * 1.2f, p, size * 0.28f, col, z);
            Tri(p + d * size * 0.7f, p + n * size * 0.55f, p - n * size * 0.55f, col, z);
        }

        /// <summary>Simple bicycle symbol: two wheels (rings) and a frame bar, along dir.</summary>
        public void Bicycle(V2 p, V2 dir, float size, Color col, float z)
        {
            var d = STP.Core.Nav.Polyline.Norm(dir);
            Ring(p - d * size * 0.55f, size * 0.38f, size * 0.09f, col, z); Ring(p + d * size * 0.55f, size * 0.38f, size * 0.09f, col, z);
            Bar(p - d * size * 0.55f, p + d * size * 0.55f, size * 0.1f, col, z);
        }

        public void Disc(V2 p, float r, Color col, float z, int seg = 18)
        {
            int b0 = v.Count; v.Add(new Vector3(p.X, p.Y, z)); c.Add(col);
            for (int i = 0; i < seg; i++) { float a = i * Mathf.PI * 2 / seg; v.Add(new Vector3(p.X + r * Mathf.Cos(a), p.Y + r * Mathf.Sin(a), z)); c.Add(col); }
            for (int i = 0; i < seg; i++) { t.Add(b0); t.Add(b0 + 1 + i); t.Add(b0 + 1 + (i + 1) % seg); }
        }

        public void Ring(V2 p, float r, float w, Color col, float z, int seg = 16)
        {
            for (int i = 0; i < seg; i++)
            {
                float a0 = i * Mathf.PI * 2 / seg, a1 = (i + 1) * Mathf.PI * 2 / seg;
                V2 o0 = new V2(Mathf.Cos(a0), Mathf.Sin(a0)), o1 = new V2(Mathf.Cos(a1), Mathf.Sin(a1));
                Quad(p + o0 * (r + w / 2), p + o0 * (r - w / 2), p + o1 * (r - w / 2), p + o1 * (r + w / 2), col, z);
            }
        }

        /// <summary>Closed outline of a polygon (inner-aligned so it never spills past the footprint).</summary>
        public void Outline(IList<V2> poly, float w, Color col, float z)
        {
            int n = poly.Count; if (n > 3 && V2.Distance(poly[0], poly[n - 1]) < 1e-3f) n--;
            for (int i = 0; i < n; i++) Bar(poly[i], poly[(i + 1) % n], w, col, z);
        }

        public void Zebra(V2 a, V2 b, float width, float z)
        {
            var d = STP.Core.Nav.Polyline.Norm(b - a); float L = V2.Distance(a, b); var n = STP.Core.Nav.Polyline.Left(d) * (width / 2);
            Quad(a + n, a - n, b - n, b + n, new Color(0.25f, 0.27f, 0.31f), z + 0.01f);
            for (float s = 0.3f; s + 0.5f < L; s += 1f) { V2 p0 = a + d * s, p1 = a + d * (s + 0.5f); Quad(p0 + n * 0.9f, p0 - n * 0.9f, p1 - n * 0.9f, p1 + n * 0.9f, Color.white, z); }
        }

        public void Square(V2 p, float size, Color col, float z)
        {
            var h = size / 2; Quad(p + new V2(-h, -h), p + new V2(h, -h), p + new V2(h, h), p + new V2(-h, h), col, z);
        }

        public void Polygon(IList<V2> poly, Color col, float z)
        {
            var pts = new List<V2>(poly); if (pts.Count > 3 && V2.Distance(pts[0], pts[pts.Count - 1]) < 1e-3f) pts.RemoveAt(pts.Count - 1);
            int b0 = v.Count; foreach (var p in pts) { v.Add(new Vector3(p.X, p.Y, z)); c.Add(col); }
            foreach (var tri in Triangulator.EarClip(pts)) { t.Add(b0 + tri.Item1); t.Add(b0 + tri.Item2); t.Add(b0 + tri.Item3); }
        }

        public void Tri(V2 a, V2 b, V2 cc, Color col, float z)
        {
            int i = v.Count; v.Add(new Vector3(a.X, a.Y, z)); v.Add(new Vector3(b.X, b.Y, z)); v.Add(new Vector3(cc.X, cc.Y, z));
            c.Add(col); c.Add(col); c.Add(col); t.Add(i); t.Add(i + 1); t.Add(i + 2);
        }

        void Quad(V2 a, V2 b, V2 cc, V2 d, Color col, float z)
        {
            int i = v.Count; v.Add(new Vector3(a.X, a.Y, z)); v.Add(new Vector3(b.X, b.Y, z)); v.Add(new Vector3(cc.X, cc.Y, z)); v.Add(new Vector3(d.X, d.Y, z));
            for (int k = 0; k < 4; k++) c.Add(col);
            t.Add(i); t.Add(i + 1); t.Add(i + 2); t.Add(i); t.Add(i + 2); t.Add(i + 3);   // double-sided material: winding does not matter
        }

        public int Vertices => v.Count;

        public Mesh ToMesh()
        {
            var m = new Mesh { indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            m.SetVertices(v); m.SetColors(c); m.SetTriangles(t, 0); m.RecalculateBounds(); return m;
        }
    }

    public static class Triangulator
    {
        public static List<(int, int, int)> EarClip(IList<V2> p)
        {
            var res = new List<(int, int, int)>(); int n = p.Count; if (n < 3) return res;
            var idx = new List<int>(); float area = 0; for (int i = 0, j = n - 1; i < n; j = i++) area += p[j].X * p[i].Y - p[i].X * p[j].Y;
            for (int i = 0; i < n; i++) idx.Add(area > 0 ? i : n - 1 - i);   // counter-clockwise
            int guard = 0;
            while (idx.Count > 3 && guard++ < 10000)
            {
                bool cut = false;
                for (int k = 0; k < idx.Count; k++)
                {
                    int a = idx[(k + idx.Count - 1) % idx.Count], b = idx[k], c = idx[(k + 1) % idx.Count];
                    if (Cross(p[b] - p[a], p[c] - p[b]) <= 0) continue;   // reflex
                    bool inside = false;
                    foreach (int o in idx) if (o != a && o != b && o != c && InTri(p[o], p[a], p[b], p[c])) { inside = true; break; }
                    if (inside) continue;
                    res.Add((a, b, c)); idx.RemoveAt(k); cut = true; break;
                }
                if (!cut) { for (int k = 1; k + 1 < idx.Count; k++) res.Add((idx[0], idx[k], idx[k + 1])); return res; }   // degenerate footprint: fan
            }
            if (idx.Count == 3) res.Add((idx[0], idx[1], idx[2]));
            return res;
        }
        static float Cross(V2 u, V2 w) => u.X * w.Y - u.Y * w.X;
        static bool InTri(V2 q, V2 a, V2 b, V2 c) => Cross(b - a, q - a) >= 0 && Cross(c - b, q - b) >= 0 && Cross(a - c, q - c) >= 0;
    }
}
