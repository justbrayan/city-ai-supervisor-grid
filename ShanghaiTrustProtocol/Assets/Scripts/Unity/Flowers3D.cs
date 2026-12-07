// [UNITY CHANGE 2026-12-03] Flower beds for the first-person view: exactly the beds Core/Nav/Greenery.Ground placed (off every
// walkway, zebra, carriageway, entrance, pole and junction). Each bed is a low leafy mound with 5–13 flowers (a stem and a
// small faceted head, 0.25–0.5 m tall) in one of six palettes (red, yellow, pink, white, purple, mixed), positions and heights
// from a stable hash, so beds differ and nothing repeats. One mesh (one draw call), light baked into the vertex colours,
// the same unlit material and layer as the buildings and trees (layer 29: hidden in the overhead map, which draws a dot of
// colour per bed instead). Purely visual: nothing in the simulation walks into a bed, as none is on a walkway.
using System.Collections.Generic;
using STP.Core.Nav;
using UnityEngine;
using V2 = System.Numerics.Vector2;

namespace STP.Unity
{
    public static class Flowers3D
    {
        static readonly Color[][] Palettes =
        {
            new[] { C(0xd23c3c), C(0xe25555) }, new[] { C(0xf2c230), C(0xf5d76e) }, new[] { C(0xe889b5), C(0xd86a9d) },
            new[] { C(0xf4f1ea), C(0xe9e4d8) }, new[] { C(0x8e6cc4), C(0xa58ad6) }, new[] { C(0xd23c3c), C(0xf2c230), C(0xe889b5), C(0xf4f1ea) },
        };
        static readonly Color Leaf = C(0x4f7d43), Stem = C(0x5d8a45);
        static readonly Vector3 Light = new Vector3(0.45f, 0.7f, -0.55f).normalized;
        static Color C(int v) => new Color(((v >> 16) & 255) / 255f, ((v >> 8) & 255) / 255f, (v & 255) / 255f);

        /// <summary>The bed's main colour (overhead map dot).</summary>
        public static Color Dot(int palette) => Color.Lerp(Palettes[palette % Palettes.Length][0], new Color(0.5f, 0.68f, 0.42f), 0.35f);

        public static GameObject Build(List<FlowerBed> beds, Transform parent)
        {
            var v = new List<Vector3>(); var c = new List<Color>(); var t = new List<int>();
            foreach (var b in beds)
            {
                Mound(v, c, t, b.P, b.R, 0.14f + 0.06f * b.Seed);
                var pal = Palettes[b.Palette % Palettes.Length];
                for (int i = 0; i < b.Count; i++)
                {
                    float a = H(b.Seed, i, 1) * Mathf.PI * 2, r = Mathf.Sqrt(H(b.Seed, i, 2)) * b.R * 0.85f;
                    var p = b.P + new V2(Mathf.Cos(a), Mathf.Sin(a)) * r; float h = 0.25f + 0.25f * H(b.Seed, i, 3);
                    Stalk(v, c, t, p, h);
                    Head(v, c, t, new Vector3(p.X, p.Y, -h), 0.05f + 0.03f * H(b.Seed, i, 4), pal[(int)(H(b.Seed, i, 5) * pal.Length) % pal.Length]);
                }
            }
            var m = new Mesh { indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 }; m.SetVertices(v); m.SetColors(c); m.SetTriangles(t, 0); m.RecalculateBounds();
            var go = new GameObject("Flower beds 3D (" + beds.Count + ")"); go.layer = Buildings3D.Layer; go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = m; var mr = go.AddComponent<MeshRenderer>(); mr.sharedMaterial = Buildings3D.Mat;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; mr.receiveShadows = false;
            return go;
        }

        static float H(float seed, int i, int k) { unchecked { uint x = (uint)(seed * 100000) * 2654435761u ^ (uint)(i * 40503 + k * 9973); x ^= x >> 13; x *= 0x5bd1e995; x ^= x >> 15; return (x % 10000) / 10000f; } }
        static float Shade(Vector3 n) => 0.62f + 0.38f * Mathf.Max(0, Vector3.Dot(n, Light));

        /// <summary>A low leafy mound (flattened dome) of radius r and height h.</summary>
        static void Mound(List<Vector3> v, List<Color> c, List<int> t, V2 p, float r, float h)
        {
            const int Seg = 10; int b = v.Count;
            var top = new Vector3(0, 0, -1); v.Add(new Vector3(p.X, p.Y, -h)); c.Add(Leaf * Shade(top));
            for (int i = 0; i < Seg; i++)
            {
                float a = i * Mathf.PI * 2 / Seg; var n = new Vector3(Mathf.Cos(a), Mathf.Sin(a), -0.6f).normalized; var col = Leaf * Shade(n) * 0.95f; col.a = 1;
                v.Add(new Vector3(p.X + Mathf.Cos(a) * r, p.Y + Mathf.Sin(a) * r, -0.01f)); c.Add(col);
            }
            for (int i = 0; i < Seg; i++) { t.Add(b); t.Add(b + 1 + i); t.Add(b + 1 + (i + 1) % Seg); }
        }

        static void Stalk(List<Vector3> v, List<Color> c, List<int> t, V2 p, float h)
        {   // two crossed thin quads
            foreach (var d in new[] { new V2(0.012f, 0), new V2(0, 0.012f) })
            {
                int i = v.Count; var col = Stem; col.a = 1;
                v.Add(new Vector3(p.X - d.X, p.Y - d.Y, -0.05f)); v.Add(new Vector3(p.X + d.X, p.Y + d.Y, -0.05f)); v.Add(new Vector3(p.X + d.X, p.Y + d.Y, -h)); v.Add(new Vector3(p.X - d.X, p.Y - d.Y, -h));
                for (int k = 0; k < 4; k++) c.Add(col);
                t.Add(i); t.Add(i + 1); t.Add(i + 2); t.Add(i); t.Add(i + 2); t.Add(i + 3);
            }
        }

        static void Head(List<Vector3> v, List<Color> c, List<int> t, Vector3 at, float r, Color col)
        {   // an octahedron (6 vertices, 8 faces), flattened a little
            var dirs = new[] { new Vector3(1, 0, 0), new Vector3(-1, 0, 0), new Vector3(0, 1, 0), new Vector3(0, -1, 0), new Vector3(0, 0, -1), new Vector3(0, 0, 1) };
            int b = v.Count;
            foreach (var d in dirs) { v.Add(at + new Vector3(d.x * r, d.y * r, d.z * r * 0.6f)); var cc = col * Shade(d); cc.a = 1; c.Add(cc); }
            int[] f = { 0, 2, 4, 2, 1, 4, 1, 3, 4, 3, 0, 4, 2, 0, 5, 1, 2, 5, 3, 1, 5, 0, 3, 5 };
            foreach (int k in f) t.Add(b + k);
        }
    }
}
