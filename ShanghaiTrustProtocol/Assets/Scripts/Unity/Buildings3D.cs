// 3D buildings for the first-person view: every OSM building footprint extruded to its height (BuildingHeights: OSM
// height / building:levels where mapped, otherwise estimated from footprint and type [ASSUMPTION]). Walls use the real
// footprint, so a building never covers a road, sidewalk or zebra (the walk network was already clipped at the footprints;
// headless check: the first-person walker never enters one). Face shading is baked into the vertex colours (unlit opaque
// shader, no lights needed). Layer 29: hidden in the overhead map, Protocol Grid and minimap.
// Placeholder blocks (Core/Map/PlaceholderBuildings, [ASSUMPTION]) are extruded the same way with a muted facade, so the
// mapped buildings and the approximate land-use massing can be told apart; both are solid for the walker.
//
// [UNITY CHANGE 2026-12-03] Exterior detail, by building type (footprints, heights and collision unchanged; every detail is
// flush with the wall — at most 5 cm proud of it — so nothing reaches into a sidewalk or road):
//  • Low-rise (≤ 3 storeys): Shanghai lane-house (shikumen-like) look for most — grey brick with red-brick string courses,
//    individual dark-framed windows, a stone door surround with a black door on street-facing walls; others warm plaster.
//    Dark tiled roof behind a low parapet.
//  • Mid-rise (4–8): tiled / rendered facades, framed windows with a mullion, storey ledges, glazed shop fronts at street
//    level, entrance doors; parapet, roof plant boxes and a water tank.
//  • Towers (≥ 9): two-storey stone podium with shop glazing and entrances, glass curtain wall with spandrel bands and
//    vertical mullions, a darker crown; parapet and roof plant.
//  Detail goes where people see it: walls facing a walkway (within 18 m) get windows, entrances and shop fronts; walls that
//  face nothing (back walls, background blocks) keep the simple window bands, and placeholder blocks stay plain.
//  [ASSUMPTION] styles are assigned by height class and a stable per-building hash; OSM has no facade data here.
using System.Collections.Generic;
using System.Linq;
using STP.Core.Map;
using STP.Core.Nav;
using STP.Core.Sim;
using UnityEngine;
using V2 = System.Numerics.Vector2;

namespace STP.Unity
{
    public static class Buildings3D
    {
        public const int Layer = 29;
        static Material mat;
        public static Material Mat => mat != null ? mat : mat = new Material(Shader.Find("STP/VertexColorOpaque") ?? Shader.Find("Unlit/Color"));

        // facades: warm render / stone / brick for low-rise, light concrete for mid-rise, cool glass-and-concrete for towers
        static readonly Color[] Low = { C(0xd9cdb8), C(0xcbb89b), C(0xb98f74), C(0xd6c6ad), C(0xa87f68), C(0xe0d6c3) };
        static readonly Color[] Brick = { C(0x7d7a75), C(0x86817a), C(0x6f6c68), C(0x8c8580) };   // Shanghai grey brick
        static readonly Color[] Mid = { C(0xd4d0c8), C(0xc9c2b4), C(0xbdb7ab), C(0xe2ddd2), C(0xc4b8a4), C(0xe6e2da) };
        static readonly Color[] Tall = { C(0xa9b7c4), C(0xb8c2cb), C(0x9eacb8), C(0xc9cfd4), C(0x8fa1b1) };
        static readonly Color[] CurtainGlass = { C(0x5d7489), C(0x6f8aa0), C(0x4f6478), C(0x7891a3) };
        static readonly Color Glass = C(0x3a4656), RedBrick = C(0xa0503c), WoodFrame = C(0x4a3a2e), Stone = C(0xcfc6b5), Door = C(0x2a2522),
            AluFrame = C(0xb8bcc0), Mullion = C(0xc9d1d8), TileRoof = C(0x5b5d60), ConcreteRoof = C(0xb3b0aa), Plant = C(0x9a9da0), Tank = C(0x8d9196);
        static readonly V2 Sun = V2.Normalize(new V2(0.55f, 0.83f));   // light from the north-north-east (sim axes)
        static Color C(int v) => new Color(((v >> 16) & 255) / 255f, ((v >> 8) & 255) / 255f, (v & 255) / 255f);

        const float Parapet = 0.9f, StreetReach = 18f;

        public static GameObject Build(Simulation sim, Transform parent, out int estimated, out int mapped)
        {
            estimated = 0; mapped = 0;
            var v = new List<Vector3>(); var c = new List<Color>(); var t = new List<int>();
            foreach (var b in sim.Map.Buildings.Concat(sim.Map.Placeholders))
            {
                HeightSource src; int storeys; float h = (float)BuildingHeights.Height(b, out src, out storeys);
                if (b.Placeholder) { h = (float)(b.HeightM ?? 9); storeys = b.Levels ?? 3; }   // [ASSUMPTION] placeholder block: its generated height
                else if (src == HeightSource.MappedLevels) mapped++; else estimated++;
                var pts = new List<V2>(b.Footprint); if (pts.Count > 3 && V2.Distance(pts[0], pts[pts.Count - 1]) < 1e-3f) pts.RemoveAt(pts.Count - 1);
                if (pts.Count < 3) continue;
                float j = Jit(b.Id);
                int style = b.Placeholder ? 0 : storeys >= 9 ? 3 : storeys >= 4 ? 2 : 1;
                bool laneHouse = style == 1 && j < 0.65f;
                var face = style == 3 ? Tall[(int)(j * 997) % Tall.Length] : style == 2 ? Mid[(int)(j * 997) % Mid.Length] : laneHouse ? Brick[(int)(j * 997) % Brick.Length] : Low[(int)(j * 997) % Low.Length];
                if (b.Placeholder) face = Color.Lerp(face, new Color(0.86f, 0.85f, 0.82f), 0.45f);   // muted: approximate massing, not a mapped building
                float area = 0; for (int i = 0, k = pts.Count - 1; i < pts.Count; k = i++) area += pts[k].X * pts[i].Y - pts[i].X * pts[k].Y;
                float sgn = area > 0 ? 1 : -1; area = Mathf.Abs(area) / 2;
                float top = b.Placeholder ? h : h + Parapet;   // walls rise above the roof: a parapet (seen from both sides, Cull Off)
                var glassTall = CurtainGlass[(int)(j * 541) % CurtainGlass.Length];
                for (int i = 0; i < pts.Count; i++)
                {
                    V2 a = pts[i], e = pts[(i + 1) % pts.Count]; var d = e - a; float L = d.Length(); if (L < 0.05f) continue;
                    var u = d / L; var n = new V2(u.Y, -u.X) * sgn;   // outward
                    float shade = 0.68f + 0.32f * Mathf.Max(0, V2.Dot(n, Sun)) + 0.06f * Mathf.Max(0, -V2.Dot(n, Sun));
                    Quad(v, c, t, a, e, 0, top, Mul(face, shade));
                    if (L < 2.5f) continue;
                    bool street = style > 0 && L >= 3.5f && FacesWalk(sim, a + d * 0.5f, n);
                    if (!street || style == 0) { Bands(v, c, t, a, e, u, n, L, h, storeys, face, shade); continue; }   // background wall / placeholder: simple bands
                    if (style == 1) LowRise(v, c, t, a, u, n, L, h, storeys, face, shade, laneHouse, j);
                    else if (style == 2) MidRise(v, c, t, a, u, n, L, h, storeys, face, shade, j);
                    else Tower(v, c, t, a, u, n, L, h, storeys, face, glassTall, shade, j);
                }
                // roof (at h, below the parapet)
                int b0 = v.Count; var roof = b.Placeholder ? Mul(face, 0.86f) : style == 1 ? Mul(laneHouse ? TileRoof : Color.Lerp(face, TileRoof, 0.5f), 0.95f) : ConcreteRoof * 0.92f; roof.a = 1;
                foreach (var p in pts) { v.Add(new Vector3(p.X, p.Y, -h)); c.Add(roof); }
                foreach (var tri in Triangulator.EarClip(pts)) { t.Add(b0 + tri.Item1); t.Add(b0 + tri.Item2); t.Add(b0 + tri.Item3); }
                if (style >= 2 && area > 120) RoofPlant(v, c, t, b, pts, h, style, j);
            }
            var m = new Mesh { indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 }; m.SetVertices(v); m.SetColors(c); m.SetTriangles(t, 0); m.RecalculateBounds();
            var go = new GameObject("Buildings 3D (" + sim.Map.Buildings.Count + " mapped + " + sim.Map.Placeholders.Count + " placeholder blocks)"); go.layer = Layer; go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = m; var mr = go.AddComponent<MeshRenderer>(); mr.sharedMaterial = Mat;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; mr.receiveShadows = false;
            return go;
        }

        /// <summary>The wall at `mid` (outward normal n) looks onto a walkway within StreetReach m.</summary>
        static bool FacesWalk(Simulation sim, V2 mid, V2 n)
        {
            var q = mid + n * 2f; var s = sim.PedNet.Nearest(q); if (s.Edge < 0) return false;
            var w = sim.PedNet.PointAt(s); var to = w - mid; float dist = to.Length();
            return dist < StreetReach && (dist < 1e-3f || V2.Dot(to / dist, n) > 0.3f);
        }

        // ---------------- facade elements (all flush: 0.02–0.05 m proud of the wall) ----------------
        static V2 At(V2 a, V2 u, V2 n, float s, float off) => a + u * s + n * off;

        /// <summary>A flush panel on the wall from s0 to s1 along it, z0 to z1 up.</summary>
        static void Panel(List<Vector3> v, List<Color> c, List<int> t, V2 a, V2 u, V2 n, float s0, float s1, float z0, float z1, float off, Color col)
            => Quad(v, c, t, At(a, u, n, s0, off), At(a, u, n, s1, off), z0, z1, col);

        /// <summary>A window: frame, then glass inset inside it; an optional central mullion.</summary>
        static void Window(List<Vector3> v, List<Color> c, List<int> t, V2 a, V2 u, V2 n, float s, float w, float z0, float z1, Color frame, Color glass, bool mullion)
        {
            Panel(v, c, t, a, u, n, s - w / 2 - 0.08f, s + w / 2 + 0.08f, z0 - 0.08f, z1 + 0.08f, 0.02f, frame);
            Panel(v, c, t, a, u, n, s - w / 2, s + w / 2, z0, z1, 0.035f, glass);
            if (mullion) Panel(v, c, t, a, u, n, s - 0.03f, s + 0.03f, z0, z1, 0.045f, frame);
        }

        static void Bands(List<Vector3> v, List<Color> c, List<int> t, V2 a, V2 e, V2 u, V2 n, float L, float h, int storeys, Color face, float shade)
        {   // the original simple treatment: a ground-floor band and one window band per storey
            var off = n * 0.04f; V2 a2 = a + off + u * 0.5f, e2 = e + off - u * 0.5f; var g = Mul(Color.Lerp(face, Glass, 0.6f), shade);
            Quad(v, c, t, a2, e2, 0.45f, Mathf.Min(2.9f, h - 0.5f), g);
            for (int s = 1; s < storeys; s++) { float z0 = s * (float)BuildingHeights.Storey + 0.9f, z1 = z0 + 1.4f; if (z1 < h - 0.4f) Quad(v, c, t, a2, e2, z0, z1, g); }
        }

        static void LowRise(List<Vector3> v, List<Color> c, List<int> t, V2 a, V2 u, V2 n, float L, float h, int storeys, Color face, float shade, bool lane, float j)
        {
            float S = (float)BuildingHeights.Storey; var frame = Mul(lane ? WoodFrame : Color.Lerp(face, WoodFrame, 0.5f), shade); var glass = Mul(Glass, shade);
            if (lane) for (int s = 1; s <= storeys; s++) { float z = Mathf.Min(s * S, h) - 0.22f; Panel(v, c, t, a, u, n, 0, L, z, z + 0.22f, 0.025f, Mul(RedBrick, shade)); }   // red-brick string courses
            // doors: one per 9 m of wall (terraced lane houses), stone surround + black door; windows between them
            int doors = Mathf.Max(1, Mathf.FloorToInt(L / 9f)); var doorAt = new List<float>();
            for (int k = 0; k < doors; k++) doorAt.Add(L * (k + 0.5f) / doors);
            foreach (float s in doorAt)
            {
                Panel(v, c, t, a, u, n, s - 1.15f, s + 1.15f, 0, Mathf.Min(3.1f, h - 0.4f), 0.03f, Mul(lane ? Stone : Color.Lerp(face, Stone, 0.6f), shade));
                Panel(v, c, t, a, u, n, s - 0.8f, s + 0.8f, 0, Mathf.Min(2.6f, h - 0.6f), 0.045f, Mul(lane ? Door : Color.Lerp(Door, WoodFrame, 0.6f), shade));
            }
            float sp = 2.6f;
            for (int st = 0; st < storeys; st++)
            {
                float z0 = st * S + (st == 0 ? 1.0f : 0.8f), z1 = z0 + 1.45f; if (z1 > h - 0.3f) break;
                for (float s = 1.4f; s < L - 1.2f; s += sp)
                {
                    if (st == 0 && doorAt.Any(dp => Mathf.Abs(dp - s) < 2.0f)) continue;
                    Window(v, c, t, a, u, n, s, 0.95f, z0, z1, frame, glass, true);
                }
            }
        }

        static void MidRise(List<Vector3> v, List<Color> c, List<int> t, V2 a, V2 u, V2 n, float L, float h, int storeys, Color face, float shade, float j)
        {
            float S = (float)BuildingHeights.Storey; var frame = Mul(AluFrame, shade); var glass = Mul(Color.Lerp(Glass, C(0x55657a), 0.6f), shade);
            var ledge = Mul(face * 0.86f, shade);
            // ground floor: glazed shop fronts with mullions every 2.5 m, an entrance in the middle
            float g1 = Mathf.Min(3.4f, h - 0.6f), mid = L / 2;
            Panel(v, c, t, a, u, n, 0.4f, L - 0.4f, 0.3f, g1, 0.03f, Mul(Glass, shade));
            for (float s = 0.4f; s <= L - 0.4f + 1e-3f; s += 2.5f) Panel(v, c, t, a, u, n, s - 0.05f, s + 0.05f, 0.3f, g1, 0.04f, frame);
            Panel(v, c, t, a, u, n, mid - 1.2f, mid + 1.2f, 0, Mathf.Min(3.0f, g1), 0.045f, Mul(C(0x2b3440), shade));   // entrance doors
            Panel(v, c, t, a, u, n, 0, L, g1, g1 + 0.35f, 0.025f, ledge);   // fascia
            float sp = 3.0f - 0.4f * (j % 0.5f);
            for (int st = 1; st < storeys; st++)
            {
                float z0 = st * S + 0.85f, z1 = z0 + 1.5f; if (z1 > h - 0.4f) break;
                Panel(v, c, t, a, u, n, 0, L, st * S - 0.12f, st * S + 0.08f, 0.02f, ledge);   // storey ledge
                for (float s = 1.5f; s < L - 1.3f; s += sp) Window(v, c, t, a, u, n, s, 1.4f, z0, z1, frame, glass, true);
            }
        }

        static void Tower(List<Vector3> v, List<Color> c, List<int> t, V2 a, V2 u, V2 n, float L, float h, int storeys, Color face, Color cg, float shade, float j)
        {
            float S = (float)BuildingHeights.Storey, pod = Mathf.Min(2 * S, h * 0.3f);
            var stone = Mul(Color.Lerp(Stone, face, 0.3f), shade);
            // podium: stone, shop glazing, entrances
            Panel(v, c, t, a, u, n, 0, L, 0, pod, 0.02f, stone);
            Panel(v, c, t, a, u, n, 0.6f, L - 0.6f, 0.3f, pod - 0.9f, 0.035f, Mul(Glass, shade));
            for (float s = 0.6f; s <= L - 0.6f + 1e-3f; s += 3f) Panel(v, c, t, a, u, n, s - 0.08f, s + 0.08f, 0.3f, pod - 0.9f, 0.045f, stone);
            int ent = Mathf.Max(1, Mathf.FloorToInt(L / 30f)); for (int k = 0; k < ent; k++) { float s = L * (k + 0.5f) / ent; Panel(v, c, t, a, u, n, s - 1.6f, s + 1.6f, 0, Mathf.Min(3.2f, pod - 0.6f), 0.05f, Mul(C(0x2b3440), shade)); }
            // curtain wall: glass with spandrel bands per storey and vertical mullions every 1.5 m; a darker crown at the top
            float crown = Mathf.Min(3f, h * 0.06f), g0 = pod + 0.2f, g1 = h - crown;
            if (g1 > g0)
            {
                Panel(v, c, t, a, u, n, 0.3f, L - 0.3f, g0, g1, 0.03f, Mul(cg, shade));
                var spandrel = Mul(Color.Lerp(face, cg, 0.25f), shade);
                for (float z = Mathf.Ceil(g0 / S) * S; z < g1; z += S) Panel(v, c, t, a, u, n, 0.3f, L - 0.3f, z - 0.35f, z + 0.25f, 0.04f, spandrel);
                var mul = Mul(Mullion, shade); int nm = Mathf.FloorToInt((L - 0.6f) / 1.5f);
                for (int k = 0; k <= nm; k++) { float s = 0.3f + k * (L - 0.6f) / Mathf.Max(1, nm); Panel(v, c, t, a, u, n, s - 0.04f, s + 0.04f, g0, g1, 0.045f, mul); }
            }
            Panel(v, c, t, a, u, n, 0, L, g1, h + Parapet, 0.02f, Mul(face * 0.78f, shade));   // crown band
        }

        /// <summary>Roof plant on mid-rise and tower roofs: a plant box (and a water tank on mid-rise), each wholly inside the
        /// footprint and 1.5 m clear of its edge, so nothing shows past the walls.</summary>
        static void RoofPlant(List<Vector3> v, List<Color> c, List<int> t, Building b, List<V2> pts, float h, int style, float j)
        {
            var cen = V2.Zero; foreach (var p in pts) cen += p; cen /= pts.Count;
            var items = style == 3 ? new[] { (new V2(0, 0), 5f, 3.5f, 2.8f, Plant), (new V2(4f, -3f), 2.4f, 2.4f, 3.6f, Plant * 0.9f) }
                                   : new[] { (new V2(-1.5f, 0.5f), 3.2f, 2.2f, 1.8f, Plant), (new V2(2.5f, -1f), 1.8f, 1.8f, 2.2f, Tank) };
            float ang = j * Mathf.PI; var ax = new V2(Mathf.Cos(ang), Mathf.Sin(ang)); var ay = new V2(-ax.Y, ax.X);
            foreach (var (off, w, dd, hh, col) in items)
            {
                var p = cen + ax * off.X + ay * off.Y; float r = Mathf.Sqrt(w * w + dd * dd) / 2;
                if (!Polyline.PointInPolygon(p, pts) || DistToRing(p, pts) < r + 1.5f) continue;
                Box(v, c, t, p, ax, ay, w, dd, h, h + hh, col);
            }
        }

        static void Box(List<Vector3> v, List<Color> c, List<int> t, V2 p, V2 ax, V2 ay, float w, float d, float z0, float z1, Color col)
        {
            var q = new[] { p - ax * w / 2 - ay * d / 2, p + ax * w / 2 - ay * d / 2, p + ax * w / 2 + ay * d / 2, p - ax * w / 2 + ay * d / 2 };
            for (int i = 0; i < 4; i++)
            {
                V2 a = q[i], e = q[(i + 1) % 4]; var dd = V2.Normalize(e - a); var n = new V2(dd.Y, -dd.X);
                float shade = 0.68f + 0.32f * Mathf.Max(0, V2.Dot(n, Sun)) + 0.06f * Mathf.Max(0, -V2.Dot(n, Sun));
                Quad(v, c, t, a, e, z0, z1, Mul(col, shade));
            }
            int b0 = v.Count; var topc = Mul(col, 0.92f); foreach (var a in q) { v.Add(new Vector3(a.X, a.Y, -z1)); c.Add(topc); }
            t.Add(b0); t.Add(b0 + 1); t.Add(b0 + 2); t.Add(b0); t.Add(b0 + 2); t.Add(b0 + 3);
        }

        static float DistToRing(V2 p, List<V2> f)
        {
            float best = float.MaxValue;
            for (int i = 0, k = f.Count - 1; i < f.Count; k = i++)
            {
                var a = f[k]; var ab = f[i] - a; float tt = ab.LengthSquared() > 1e-9f ? Mathf.Clamp01(V2.Dot(p - a, ab) / ab.LengthSquared()) : 0;
                best = Mathf.Min(best, V2.Distance(p, a + ab * tt));
            }
            return best;
        }

        /// <summary>A vertical quad from height z0 to z1 (m above the ground; world up is −Z).</summary>
        static void Quad(List<Vector3> v, List<Color> c, List<int> t, V2 a, V2 b, float z0, float z1, Color col)
        {
            int i = v.Count;
            v.Add(new Vector3(a.X, a.Y, -z0)); v.Add(new Vector3(b.X, b.Y, -z0)); v.Add(new Vector3(b.X, b.Y, -z1)); v.Add(new Vector3(a.X, a.Y, -z1));
            for (int k = 0; k < 4; k++) c.Add(col);
            t.Add(i); t.Add(i + 1); t.Add(i + 2); t.Add(i); t.Add(i + 2); t.Add(i + 3);
        }

        static Color Mul(Color a, float k) => new Color(a.r * k, a.g * k, a.b * k, 1);
        static float Jit(string id) { unchecked { uint h = 2166136261; foreach (char ch in id ?? "") { h ^= ch; h *= 16777619; } return (h % 1000) / 1000f; } }
    }
}
