// [UNITY CHANGE] Trees for the first-person view (and the demonstrations' elevated camera): exactly the trees Core/Nav/Greenery
// placed (off every road, walkway and zebra). Simple clean low-poly shapes in one mesh (one draw call): a six-sided trunk and a
// crown — a broad ellipsoid for plane trees, a rounder one for smaller trees, a low dome for shrubs — with a stable per-tree
// green tint and the light baked into the vertex colours like Buildings3D (same unlit material, layer 29: hidden in the
// overhead map, the Protocol Grid and the minimap, which draw flat canopy discs instead). No Unity colliders: nothing in the
// simulation uses Unity physics; the walker's collider for a trunk is Core (PlayerWalker.InBuilding, trunk radius).
using System.Collections.Generic;
using STP.Core.Nav;
using Tree = STP.Core.Nav.Tree;
using UnityEngine;
using V2 = System.Numerics.Vector2;

namespace STP.Unity
{
    public static class Trees3D
    {
        static readonly Color Bark = new Color(0.36f, 0.29f, 0.22f);
        static readonly Color[] Greens = { C(0x5f8a4a), C(0x6b9450), C(0x4f7d43), C(0x77a05a), C(0x587f3f) };
        static readonly Vector3 Light = new Vector3(0.45f, 0.7f, -0.55f).normalized;   // from the north-north-east and above (world up = −Z)
        static Color C(int v) => new Color(((v >> 16) & 255) / 255f, ((v >> 8) & 255) / 255f, (v & 255) / 255f);

        public static GameObject Build(List<Tree> trees, Transform parent)
        {
            var v = new List<Vector3>(); var c = new List<Color>(); var t = new List<int>();
            foreach (var tr in trees)
            {
                var g = Greens[(int)(tr.Tint * 997) % Greens.Length]; g = Color.Lerp(g, tr.Kind == 2 ? C(0x6f8f4c) : g, 0.4f);
                if (tr.Kind != 2) Trunk(v, c, t, tr.P, tr.Trunk, tr.CrownBase + 0.4f);
                float rv = (tr.Height - tr.CrownBase) / 2;   // vertical radius of the crown
                float rh = tr.Kind == 0 ? tr.Crown : tr.Kind == 1 ? tr.Crown * 0.95f : tr.Crown;
                Crown(v, c, t, tr.P, tr.CrownBase + rv, rh, rv, g, tr.Kind == 2 ? 6 : 8, tr.Kind == 2 ? 3 : 5);
            }
            var m = new Mesh { indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 }; m.SetVertices(v); m.SetColors(c); m.SetTriangles(t, 0); m.RecalculateBounds();
            var go = new GameObject("Trees 3D (" + trees.Count + ")"); go.layer = Buildings3D.Layer; go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = m; var mr = go.AddComponent<MeshRenderer>(); mr.sharedMaterial = Buildings3D.Mat;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; mr.receiveShadows = false;
            return go;
        }

        static float Shade(Vector3 n) => 0.62f + 0.38f * Mathf.Max(0, Vector3.Dot(n, Light));

        static void Trunk(List<Vector3> v, List<Color> c, List<int> t, V2 p, float r, float h)
        {
            const int N = 6; int b = v.Count;
            for (int i = 0; i < N; i++)
            {
                float a = i * Mathf.PI * 2 / N; var n = new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0); var col = Bark * Shade(n); col.a = 1;
                v.Add(new Vector3(p.X + n.x * r, p.Y + n.y * r, 0)); c.Add(col);
                v.Add(new Vector3(p.X + n.x * r * 0.7f, p.Y + n.y * r * 0.7f, -h)); c.Add(col);
            }
            for (int i = 0; i < N; i++) { int i0 = b + 2 * i, i1 = b + 2 * ((i + 1) % N); t.Add(i0); t.Add(i1); t.Add(i1 + 1); t.Add(i0); t.Add(i1 + 1); t.Add(i0 + 1); }
        }

        /// <summary>An ellipsoid crown centred at height zc (m above ground), horizontal radius rh, vertical radius rv.</summary>
        static void Crown(List<Vector3> v, List<Color> c, List<int> t, V2 p, float zc, float rh, float rv, Color g, int seg, int rings)
        {
            int b = v.Count;
            for (int k = 0; k <= rings; k++)
            {
                float phi = Mathf.PI * k / rings;   // 0 = top, π = bottom
                float sz = Mathf.Cos(phi), sr = Mathf.Sin(phi);
                for (int i = 0; i < seg; i++)
                {
                    float a = i * Mathf.PI * 2 / seg + (k % 2) * Mathf.PI / seg;   // staggered rings: less regular, more leafy
                    var n = new Vector3(Mathf.Cos(a) * sr, Mathf.Sin(a) * sr, -sz).normalized;
                    var col = g * (Shade(n) * (0.85f + 0.15f * (1 - phi / Mathf.PI))); col.a = 1;
                    v.Add(new Vector3(p.X + n.x * rh, p.Y + n.y * rh, -(zc + sz * rv))); c.Add(col);
                }
            }
            for (int k = 0; k < rings; k++)
                for (int i = 0; i < seg; i++)
                {
                    int a0 = b + k * seg + i, a1 = b + k * seg + (i + 1) % seg, b0 = b + (k + 1) * seg + i, b1 = b + (k + 1) * seg + (i + 1) % seg;
                    t.Add(a0); t.Add(b0); t.Add(a1); t.Add(a1); t.Add(b0); t.Add(b1);
                }
        }
    }
}
