// [UNITY CHANGE 2026-12-03] The supplied human character, animated, for pedestrians and recovery technicians in the first-person
// view and the demonstrations' elevated camera. Assets/Resources/Characters/: Person (skinned Mixamo character) + Idle / Walk /
// Run / Kick clips (imported as Humanoid by Editor/CharacterImport). Kick plays once when the simulation says a person struck a
// robot (Pedestrian.KickT: the "Robot knockdown" Protocol Test). That is the renderer's ground truth only: the Grid and the
// operator still never identify anyone; they classify the event from the robot's own impact / tilt evidence.
//
// One PlayableGraph per figure: an AnimationMixerPlayable blending Idle / Walk / Run by the figure's REAL on-screen speed
// (measured from its movement each frame, so pause, time scale and waits are all included), and each clip's playback rate
// set to speed ÷ the clip's own ground speed (scaled to the figure's height), so the feet do not slide. Root motion is not
// applied: the simulation alone moves people.
// Variety (LookFor): gender presentation, height (women 1.52–1.72 m, men 1.62–1.88 m), body shape (shoulders, hips, girth,
// deformed in the bind pose so every animation carries it), clothing, hair, caps, masks and bags; each person's look is fixed
// by their id. Technicians: hi-vis orange with a reflective band and a yellow hard hat, so they stay recognisable. EntityRenderer
// animates the nearest people (MaxAnimated within AnimDistance) and keeps the light interim figure for the rest. If the
// character files are missing everything falls back to the interim figures.
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace STP.Unity
{
    public static class AnimatedHumans
    {
        public const int MaxAnimated = 80;          // [ASSUMPTION] animated figures at once (nearest first)
        public const float AnimDistance = 55f;      // [ASSUMPTION] m: beyond it the interim figure is drawn (small on screen)
        public const float WalkFallback = 1.35f, RunFallback = 3.5f;   // m/s for a 1.75 m person, if a clip reports no ground speed

        static bool loaded; static GameObject person; static AnimationClip idle, walk, run, kick;
        public static bool Available { get { Load(); return person != null && walk != null && idle != null; } }

        static void Load()
        {
            if (loaded) return; loaded = true;
            person = Resources.Load<GameObject>("Characters/Person");
            idle = Clip("Idle"); walk = Clip("Walk"); run = Clip("Run") ?? walk; kick = Clip("Kick");
            if (person != null && (walk == null || idle == null)) Debug.LogWarning("[STP] Characters/Person found but its Idle / Walk clips are missing: interim figures are used.");
        }
        static AnimationClip Clip(string f)
        {
            foreach (var c in Resources.LoadAll<AnimationClip>("Characters/" + f)) if (!c.name.StartsWith("__preview__")) return c;
            return null;
        }

        // ---- [UNITY CHANGE 2026-12-03] human variety: each pedestrian gets a Look from their seed (stable for the whole session) ----
        // Gender presentation, height, body shape (shoulders, hips, girth — deformed in the bind pose, so the animation carries it),
        // urban-Shanghai clothing (trousers / jeans / shorts / skirt / dress, coats, short sleeves), hair (short, crop, bob, long,
        // ponytail, bun), caps, face masks, backpacks and shoulder bags. [ASSUMPTION] mixes and ranges; technicians keep one uniform.
        public enum HairStyle { Short, Crop, Bob, Long, Ponytail, Bun }
        public enum Lower { Trousers, Jeans, Shorts, Skirt, Dress }
        public enum Carry { None, Backpack, ShoulderBag }
        public struct Look
        {
            public bool Fem, Coat, ShortSleeves, Mask, Cap, Tights, Glasses, Beard; public float H, Shoulder, Hip, Girth;
            public Color Top, Legs, CoatCol, Skin, Hair, Shoes, Accent; public HairStyle HairStyle; public Lower Lower; public Carry Carry;
        }

        static readonly Color[] Tops = { C(0x1f2a44), C(0xf3f1ea), C(0xd9cbb0), C(0x111827), C(0x6b7280), C(0x55613f), C(0x9fb8d6), C(0xe8b7c0), C(0x7a2e3a), C(0xc19a6b), C(0x2f6f5e), C(0x4b7bb5), C(0xe5e7eb), C(0x8a6fa8) };
        static readonly Color[] Coats = { C(0xb08a5a), C(0x1a1a1a), C(0x27324a), C(0x6b6b6b), C(0x8f8a6a), C(0xe9e4d8), C(0x5a3e2b), C(0x2c4a3f) };
        static readonly Color[] Trousers = { C(0x111111), C(0x2b2f36), C(0x5f5a50), C(0xc8b89a), C(0x6b7280), C(0x3a3328) };
        static readonly Color[] Denims = { C(0x23324f), C(0x3b5578), C(0x6f8fb3), C(0x1d2430) };
        static readonly Color[] Skirts = { C(0x111111), C(0x27324a), C(0xc9b79c), C(0xb07f86), C(0x5e6b55), C(0xe9e4d8), C(0x7a2e3a) };
        static readonly Color[] ShoesC = { C(0x1c1c1e), C(0xeeeeec), C(0x5a3e2b), C(0x9ca3af) };
        static readonly Color[] Accents = { C(0xd9b44a), C(0x1f2937), C(0xb91c1c), C(0x2563eb), C(0xe5e7eb), C(0x6d4c41) };
        static readonly Color Vest = C(0xf97316), TechLegs = C(0x1e293b), Hat = C(0xfacc15), MaskC = C(0xdbe7f0);
        static readonly Color[] Skins = { C(0xf1c7a3), C(0xe8b893), C(0xe0ac85), C(0xd29f78), C(0xc68b64), C(0x9a6648) };
        static readonly Color[] Hairs = { C(0x0f0f0f), C(0x161210), C(0x2b1d14), C(0x4a3424), C(0x6e4a2e), C(0x8b5a3c), C(0x6b6b6b), C(0x9a9a96) };
        static readonly Color Band = C(0xd1d5db);

        static T Pick<T>(T[] a, int seed, int salt) => a[(int)(HumanFigures.Hash(seed, salt) * a.Length) % a.Length];
        static float H2(int seed, int salt) => (HumanFigures.Hash(seed, salt) + HumanFigures.Hash(seed, salt + 101)) * 0.5f;   // bell-shaped 0…1
        static bool P(int seed, int salt, float p) => HumanFigures.Hash(seed, salt) < p;

        /// <summary>The appearance of person `seed` (deterministic). Technicians: hi-vis vest, dark trousers, hard hat, 1.72–1.82 m.</summary>
        public static Look LookFor(HumanRole role, int seed)
        {
            var k = new Look();
            if (role != HumanRole.Pedestrian)
            {
                k.H = 1.72f + 0.10f * H2(seed, 30); k.Shoulder = 1.04f; k.Hip = 1f; k.Girth = 1.02f; k.Top = Vest; k.Legs = TechLegs; k.Skin = Pick(Skins, seed, 3);
                k.Hair = Pick(Hairs, seed, 4); k.Shoes = ShoesC[0]; k.HairStyle = HairStyle.Short; k.Lower = Lower.Trousers; return k;
            }
            k.Fem = P(seed, 10, 0.5f);
            k.H = k.Fem ? 1.52f + 0.20f * H2(seed, 11) : 1.62f + 0.26f * H2(seed, 11);
            k.Shoulder = k.Fem ? 0.90f + 0.09f * H2(seed, 12) : 1.00f + 0.12f * H2(seed, 12);
            k.Hip = k.Fem ? 1.02f + 0.10f * H2(seed, 13) : 0.94f + 0.08f * H2(seed, 13);
            k.Girth = 0.92f + 0.24f * Mathf.Pow(H2(seed, 14), 1.4f);   // 0.92–1.16: most slim to average, some broad
            k.Skin = Pick(Skins, seed, 3); float hh = HumanFigures.Hash(seed, 16);
            k.Hair = hh < 0.62f ? Hairs[(int)(hh / 0.62f * 3) % 3] : hh < 0.9f ? Pick(new[] { Hairs[3], Hairs[4], Hairs[5] }, seed, 17) : Pick(new[] { Hairs[6], Hairs[7] }, seed, 17);
            float hs = HumanFigures.Hash(seed, 18);
            k.HairStyle = k.Fem ? (hs < 0.30f ? HairStyle.Long : hs < 0.50f ? HairStyle.Ponytail : hs < 0.75f ? HairStyle.Bob : hs < 0.90f ? HairStyle.Bun : HairStyle.Short)
                                : (hs < 0.62f ? HairStyle.Short : hs < 0.95f ? HairStyle.Crop : HairStyle.Bob);
            float lo = HumanFigures.Hash(seed, 19);
            k.Lower = k.Fem ? (lo < 0.33f ? Lower.Trousers : lo < 0.62f ? Lower.Jeans : lo < 0.82f ? Lower.Skirt : lo < 0.95f ? Lower.Dress : Lower.Shorts)
                            : (lo < 0.45f ? Lower.Trousers : lo < 0.91f ? Lower.Jeans : Lower.Shorts);
            k.Top = Pick(Tops, seed, 1); k.CoatCol = Pick(Coats, seed, 20); k.Shoes = Pick(ShoesC, seed, 21); k.Accent = Pick(Accents, seed, 22);
            k.Legs = k.Lower == Lower.Jeans ? Pick(Denims, seed, 2) : k.Lower == Lower.Skirt ? Pick(Skirts, seed, 2) : k.Lower == Lower.Dress ? Pick(Skirts, seed, 23) : Pick(Trousers, seed, 2);
            if (k.Lower == Lower.Dress) k.Top = k.Legs;
            k.Coat = k.Lower != Lower.Shorts && P(seed, 24, 0.35f);
            k.ShortSleeves = !k.Coat && P(seed, 25, k.Lower == Lower.Shorts ? 0.8f : 0.12f);
            k.Tights = (k.Lower == Lower.Skirt || k.Lower == Lower.Dress) && P(seed, 26, 0.5f);
            k.Mask = P(seed, 27, 0.12f); k.Cap = k.HairStyle != HairStyle.Bun && P(seed, 28, k.Fem ? 0.08f : 0.16f);
            k.Glasses = P(seed, 31, 0.18f); k.Beard = !k.Fem && !k.Mask && P(seed, 32, 0.16f);   // [UNITY CHANGE 2026-12-05] facial variety
            float c = HumanFigures.Hash(seed, 29); k.Carry = c < 0.26f ? Carry.Backpack : c < (k.Fem ? 0.56f : 0.38f) ? Carry.ShoulderBag : Carry.None;
            return k;
        }

        // painted meshes are shared by identical looks and destroyed when the last figure using one goes (bounded memory)
        static readonly Dictionary<string, Mesh> painted = new Dictionary<string, Mesh>();
        static readonly Dictionary<string, int> refs = new Dictionary<string, int>();
        internal static void ReleaseMesh(string key)
        {
            if (key == null || !refs.ContainsKey(key)) return;
            if (--refs[key] > 0) return;
            refs.Remove(key); Mesh m; if (painted.TryGetValue(key, out m)) { painted.Remove(key); if (Application.isPlaying) Object.Destroy(m); else Object.DestroyImmediate(m); }
        }

        static float S(float x, float a, float b) => Mathf.SmoothStep(0, 1, Mathf.InverseLerp(a, b, x));

        /// <summary>A copy of the character mesh shaped and dressed for look k: body shape deformed in the bind pose (so skinning
        /// carries it into every pose) and the outfit painted into vertex colours by body region (Y up, face −Z). Light from above
        /// and in front is baked in, as for the buildings. [ASSUMPTION] region heights for a T-pose adult.</summary>
        static Mesh Painted(Mesh src, Look k, bool tech, out string key)
        {
            float q(float f) => Mathf.Round(f * 50) / 50f;
            key = src.name + "/" + ColorUtility.ToHtmlStringRGB(k.Top) + ColorUtility.ToHtmlStringRGB(k.Legs) + ColorUtility.ToHtmlStringRGB(k.CoatCol) + ColorUtility.ToHtmlStringRGB(k.Skin)
                + ColorUtility.ToHtmlStringRGB(k.Hair) + ColorUtility.ToHtmlStringRGB(k.Shoes) + tech + k.Coat + k.ShortSleeves + k.Mask + k.Tights + (int)k.Lower + (int)k.HairStyle
                + q(k.Shoulder) + "/" + q(k.Hip) + "/" + q(k.Girth);
            refs[key] = (refs.TryGetValue(key, out var n0) ? n0 : 0) + 1;
            Mesh m; if (painted.TryGetValue(key, out m)) return m;
            m = Object.Instantiate(src); m.name = src.name + " (look)";
            var v = m.vertices; var nrm = m.normals; var b = m.bounds; var col = new Color[v.Length];
            float H = Mathf.Max(1e-6f, b.size.y), cx = b.center.x, cz = b.center.z; var L = new Vector3(0.3f, 0.8f, 0.5f).normalized;
            float sh = q(k.Shoulder), hp = q(k.Hip), g = q(k.Girth);
            Color skinLeg = k.Tights ? new Color(0.13f, 0.12f, 0.12f) : k.Skin;
            for (int i = 0; i < v.Length; i++)
            {
                float t = (v[i].y - b.min.y) / H, dx = (v[i].x - cx) / H, ax = Mathf.Abs(dx), fz = (v[i].z - cz) / H;   // height 0 (soles) … 1 (crown); sideways / forward in heights
                // ---- colour (classified on the original shape) ----
                Color c; bool arm = t > 0.62f && ax > 0.16f;
                if (t > 0.935f) c = k.HairStyle == HairStyle.Crop && t < 0.955f && fz < 0.03f ? Color.Lerp(k.Hair, k.Skin, 0.45f) : k.Hair;
                else if (t > 0.865f)
                {
                    bool hairHere = fz > 0.012f || (t > 0.91f && ax > 0.045f);
                    if (k.HairStyle == HairStyle.Crop && hairHere && t < 0.9f) hairHere = false;
                    c = hairHere ? k.Hair : k.Skin;   // face in front (−Z in the mesh), hair behind and at the sides
                    if (!hairHere && k.Mask && t < 0.902f && ax < 0.045f) c = MaskC;
                }
                else if (t > 0.83f && ax < 0.055f) c = k.Coat && t < 0.845f ? k.CoatCol : k.Skin;                                    // neck (coat collar)
                else if (ax > 0.36f) c = k.Skin;                                                                                       // hands (T-pose: arms out)
                else if (arm) c = k.ShortSleeves && ax > 0.22f ? k.Skin : k.Coat ? k.CoatCol : k.Top;                                  // sleeves
                else if (t < 0.045f) c = k.Shoes;
                else if (t < 0.53f && ax < 0.16f)
                {
                    switch (k.Lower)
                    {
                        case Lower.Shorts: c = t > 0.34f ? k.Legs : k.Skin; break;
                        case Lower.Skirt: case Lower.Dress: c = t > 0.31f ? k.Legs : t < 0.06f ? k.Shoes : skinLeg; break;
                        default: c = k.Legs; break;
                    }
                    if (k.Coat && t > 0.36f) c = k.CoatCol;   // coat over hips and thighs
                }
                else c = k.Coat ? k.CoatCol : k.Top;
                if (tech && (c == k.Top) && t > 0.60f && t < 0.635f && ax < 0.17f) c = Band;
                float lit = nrm != null && nrm.Length == v.Length ? 0.62f + 0.38f * Mathf.Max(0, Vector3.Dot(nrm[i].normalized, L)) : 1f;
                c *= lit; c.a = 1; col[i] = c;
                // ---- shape: torso width (hips → shoulders), girth; arms move out with the shoulders ----
                float w = S(t, 0.40f, 0.47f) * (1 - S(t, 0.84f, 0.875f));
                float sx = Mathf.Lerp(hp, sh, S(t, 0.56f, 0.70f)) * g;
                float lim = Mathf.Min(ax, 0.13f) * H;   // offset grows with |x| inside the torso, constant beyond (arms shift, not stretch)
                v[i].x += Mathf.Sign(dx) * lim * (sx - 1) * w;
                float wz = w * (1 - S(ax, 0.13f, 0.18f)) + (1 - S(t, 0.40f, 0.47f)) * 0.6f * (t > 0.05f ? 1 : 0);
                v[i].z = cz + (v[i].z - cz) * (1 + (g - 1) * wz);
            }
            m.vertices = v; m.colors = col; m.RecalculateBounds(); painted[key] = m; return m;
        }

        static Color C(int v) => new Color(((v >> 16) & 255) / 255f, ((v >> 8) & 255) / 255f, (v & 255) / 255f);

        static Mesh frustum;
        /// <summary>A closed-sided unit frustum (top radius 0.62 at y 0, bottom radius 1 at y −1), both faces, for skirts.</summary>
        internal static Mesh Frustum()
        {
            if (frustum != null) return frustum;
            const int N = 18; var v = new List<Vector3>(); var tri = new List<int>();
            var nr = new List<Vector3>();
            for (int side = 0; side < 2; side++)   // outside, then inside (own vertices: normals pointing in, so both faces are lit)
                for (int i = 0; i <= N; i++)
                {
                    float a = i * Mathf.PI * 2 / N; var d = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)); var o = (d + new Vector3(0, 0.38f, 0)).normalized * (side == 0 ? 1 : -1);
                    v.Add(d * 0.62f); v.Add(d + Vector3.down); nr.Add(o); nr.Add(o);
                }
            int off = (N + 1) * 2;
            for (int i = 0; i < N; i++) { int a = i * 2; tri.AddRange(new[] { a, a + 2, a + 1, a + 1, a + 2, a + 3 }); a += off; tri.AddRange(new[] { a, a + 1, a + 2, a + 1, a + 3, a + 2 }); }
            frustum = new Mesh { name = "skirt" }; frustum.SetVertices(v); frustum.SetNormals(nr); frustum.SetTriangles(tri, 0); frustum.RecalculateBounds(); return frustum;
        }

        /// <summary>A part fixed to `bone` (follows the animation), placed in the bind pose by world position in the figure's frame
        /// (fr: +Y up, +Z facing) with a size in metres.</summary>
        static Transform Part(Transform bone, Transform fr, PrimitiveType? prim, Mesh mesh, Vector3 worldPos, Vector3 size, Color c, string name)
        {
            GameObject go;
            if (prim.HasValue) { go = GameObject.CreatePrimitive(prim.Value); var cl = go.GetComponent<Collider>(); if (Application.isPlaying) Object.Destroy(cl); else Object.DestroyImmediate(cl); }
            else { go = new GameObject(); go.AddComponent<MeshFilter>().sharedMesh = mesh; go.AddComponent<MeshRenderer>(); }
            go.name = name; var mr = go.GetComponent<MeshRenderer>(); mr.sharedMaterial = HumanFigures.Mat(c); mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            go.transform.SetPositionAndRotation(worldPos, fr.rotation);
            go.transform.SetParent(bone, true);
            go.transform.localScale = size / Mathf.Max(1e-6f, bone.lossyScale.x);
            return go.transform;
        }

        /// <summary>[UNITY CHANGE 2026-12-05] Body measurements of one figure in world space (bind pose, at build time).</summary>
        public sealed class Fit
        {
            public Vector3 HeadC, Crown, Eye, Chin, ChestBack, ShoulderTop, WaistC, HipC;
            public float HeadRx, HeadRz, HeadH, ChestRx, ChestRz, WaistRx, WaistRz, HipRx, HipRz, HipDrop;
        }
        /// <summary>Measures the deformed mesh of `smr` (mesh space: Y up, face −Z, T-pose; regions by height fraction as in Painted)
        /// and returns the extents in world space through the renderer's transform.</summary>
        public static Fit Measure(SkinnedMeshRenderer smr, Vector3 fw)
        {
            var m = smr.sharedMesh; var v = m.vertices; var b = m.bounds; float H = Mathf.Max(1e-6f, b.size.y), cx = b.center.x;
            Vector3 lo(float t0, float t1, float axMax, out float rx, out float zMin, out float zMax)
            {   // centre (x, mid-z, mid-y) and extents of the slice t0…t1 within |x−cx| < axMax·H (excludes the T-pose arms)
                float sx = 0, sy = 0; int n = 0; rx = 0; zMin = float.MaxValue; zMax = float.MinValue; float x0 = float.MaxValue, x1 = float.MinValue;
                for (int i = 0; i < v.Length; i++)
                {
                    float t = (v[i].y - b.min.y) / H; if (t < t0 || t > t1 || Mathf.Abs(v[i].x - cx) > axMax * H) continue;
                    sx += v[i].x; sy += v[i].y; n++; x0 = Mathf.Min(x0, v[i].x); x1 = Mathf.Max(x1, v[i].x); zMin = Mathf.Min(zMin, v[i].z); zMax = Mathf.Max(zMax, v[i].z);
                }
                if (n == 0) { zMin = zMax = b.center.z; return new Vector3(cx, b.min.y + (t0 + t1) / 2 * H, b.center.z); }
                rx = (x1 - x0) / 2; return new Vector3((x0 + x1) / 2, sy / n, (zMin + zMax) / 2);
            }
            var T = smr.transform; float W(float meshLen, Vector3 axis) => T.TransformVector(axis * meshLen).magnitude;
            // which mesh-Z extreme is the front: decided in world space by the figure's own facing (the import's axes vary)
            bool frontIsMax = Vector3.Dot(T.TransformDirection(Vector3.forward), fw) > 0;
            float Front(float zMin, float zMax) => frontIsMax ? zMax : zMin; float Back(float zMin, float zMax) => frontIsMax ? zMin : zMax;
            var F = new Fit(); float rx, z0, z1;
            var hc = lo(0.875f, 0.985f, 0.075f, out rx, out z0, out z1); F.HeadC = T.TransformPoint(hc); F.HeadRx = W(rx, Vector3.right); F.HeadRz = W((z1 - z0) / 2, Vector3.forward);
            F.HeadH = W(H * 0.125f, Vector3.up); F.Crown = T.TransformPoint(new Vector3(hc.x, b.max.y, hc.z));
            lo(0.905f, 0.925f, 0.03f, out rx, out z0, out z1); F.Eye = T.TransformPoint(new Vector3(hc.x, b.min.y + 0.915f * H, Front(z0, z1)));
            lo(0.868f, 0.884f, 0.03f, out rx, out z0, out z1); F.Chin = T.TransformPoint(new Vector3(hc.x, b.min.y + 0.876f * H, Front(z0, z1)));
            var cc = lo(0.66f, 0.76f, 0.13f, out rx, out z0, out z1); F.ChestRx = W(rx, Vector3.right); F.ChestRz = W((z1 - z0) / 2, Vector3.forward);
            F.ChestBack = T.TransformPoint(new Vector3(cc.x, b.min.y + 0.72f * H, Back(z0, z1)));
            F.ShoulderTop = T.TransformPoint(new Vector3(cc.x, b.min.y + 0.815f * H, cc.z));
            var wc = lo(0.555f, 0.585f, 0.15f, out rx, out z0, out z1); F.WaistRx = W(rx, Vector3.right); F.WaistRz = W((z1 - z0) / 2, Vector3.forward); F.WaistC = T.TransformPoint(new Vector3(wc.x, b.min.y + 0.575f * H, wc.z));
            var pc = lo(0.47f, 0.53f, 0.17f, out rx, out z0, out z1); F.HipRx = W(rx, Vector3.right); F.HipRz = W((z1 - z0) / 2, Vector3.forward); F.HipC = T.TransformPoint(new Vector3(pc.x, b.min.y + 0.5f * H, pc.z));
            F.HipDrop = W(0.075f * H, Vector3.up);
            return F;
        }

        /// <summary>An animated figure of height h (m) under `adapter` (Unity humanoid convention: +Y up, facing +Z). Null if the
        /// character is not available. h is the Look's height (HumanFigures.Height).</summary>
        public static GameObject Build(HumanRole role, int seed, float h, Transform adapter, Transform root)
        {
            if (!Available) return null;
            var go = Object.Instantiate(person, Vector3.zero, Quaternion.identity); go.name = "character";
            // the supplied file imports ≈ 0.05 units tall with its origin at the hips: scale by the full bind-pose height. Once the
            // Humanoid animation plays, the feet stand on the figure's origin (the ground), whatever the bind-pose offset.
            float bh = 0; foreach (var r in go.GetComponentsInChildren<Renderer>()) bh = Mathf.Max(bh, r.bounds.size.y);
            float scale = bh > 1e-4f ? h / bh : 1f;
            go.transform.SetParent(adapter, false); go.transform.localPosition = Vector3.zero; go.transform.localRotation = Quaternion.identity; go.transform.localScale = Vector3.one * scale;
            bool tech = role == HumanRole.RecoveryTechnician;
            var k = LookFor(role, seed); var keys = new List<string>();
            float ground = float.MaxValue;
            foreach (var smr in go.GetComponentsInChildren<SkinnedMeshRenderer>())
            {   // the character has no materials / textures: shape and clothing are baked into a copy of the mesh per look (shared),
                // with soft light baked in like the buildings and trees (same unlit material)
                var bb = smr.bounds; ground = Mathf.Min(ground, Vector3.Dot(bb.center, adapter.up) - Vector3.Dot(bb.extents, new Vector3(Mathf.Abs(adapter.up.x), Mathf.Abs(adapter.up.y), Mathf.Abs(adapter.up.z))));   // soles, along the figure's up
                if (smr.sharedMesh != null) { string key; smr.sharedMesh = Painted(smr.sharedMesh, k, tech, out key); keys.Add(key); }
                var mats = new Material[Mathf.Max(1, smr.sharedMesh != null ? smr.sharedMesh.subMeshCount : 1)];
                for (int i = 0; i < mats.Length; i++) mats[i] = Buildings3D.Mat;
                smr.sharedMaterials = mats; smr.updateWhenOffscreen = false;
                smr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
            var anim = go.GetComponent<Animator>() ?? go.AddComponent<Animator>();
            anim.applyRootMotion = false; anim.cullingMode = AnimatorCullingMode.CullUpdateTransforms; anim.runtimeAnimatorController = null;
            Transform B(HumanBodyBones hb) => anim.isHuman ? anim.GetBoneTransform(hb) : null;
            var head = B(HumanBodyBones.Head); var hips = B(HumanBodyBones.Hips); var chest = B(HumanBodyBones.Chest) ?? B(HumanBodyBones.Spine);
            var up = adapter.up; var fw = adapter.forward; var rt = adapter.right;
            // [UNITY CHANGE 2026-12-05] accessories fitted to THIS figure: head, chest, waist and hip extents measured from its own
            // deformed (height / shoulders / hips / girth) bind-pose mesh, so hair, caps, glasses, bags and skirts sit on the body
            // whatever its proportions, instead of at fixed offsets from a bone. Each part is parented to the bone it moves with.
            SkinnedMeshRenderer body = null; foreach (var smr in go.GetComponentsInChildren<SkinnedMeshRenderer>()) if (smr.sharedMesh != null && (body == null || smr.sharedMesh.vertexCount > body.sharedMesh.vertexCount)) body = smr;
            var F = body != null ? Measure(body, fw) : null;
            if (head != null && F != null)
            {
                float hw = F.HeadRx * 2, hd = F.HeadRz * 2;   // head width / depth (m)
                if (tech) Part(head, adapter, PrimitiveType.Sphere, null, F.Crown - up * (0.035f * hw / 0.17f), new Vector3(hw + 0.05f, 0.13f * hw / 0.17f, hd + 0.05f), Hat, "hard hat");
                else
                {
                    switch (k.HairStyle)
                    {   // volumes just outside the skull (hair painted on the mesh underneath), behind the face
                        case HairStyle.Bob: Part(head, adapter, PrimitiveType.Sphere, null, F.HeadC + up * (0.01f) - fw * (0.02f), new Vector3(hw + 0.03f, F.HeadH * 0.95f, hd + 0.02f), k.Hair * 0.9f, "hair"); break;
                        case HairStyle.Long:
                            Part(head, adapter, PrimitiveType.Sphere, null, F.HeadC + up * 0.01f - fw * 0.02f, new Vector3(hw + 0.03f, F.HeadH, hd + 0.025f), k.Hair * 0.9f, "hair");
                            Part(head, adapter, PrimitiveType.Cube, null, F.HeadC - up * (F.HeadH * 0.62f) - fw * (F.HeadRz + 0.01f), new Vector3(hw * 0.85f, F.HeadH * 1.25f, 0.045f), k.Hair * 0.85f, "long hair"); break;
                        case HairStyle.Ponytail: Part(head, adapter, PrimitiveType.Sphere, null, F.HeadC - up * (F.HeadH * 0.2f) - fw * (F.HeadRz + 0.03f), new Vector3(0.06f, F.HeadH * 0.75f, 0.06f), k.Hair * 0.85f, "ponytail"); break;
                        case HairStyle.Bun: Part(head, adapter, PrimitiveType.Sphere, null, F.Crown - fw * (F.HeadRz * 0.55f) - up * 0.01f, new Vector3(0.09f, 0.085f, 0.09f), k.Hair * 0.85f, "bun"); break;
                    }
                    if (k.Cap)
                    {   // crown of the cap on the skull's top, brim over the forehead
                        Part(head, adapter, PrimitiveType.Sphere, null, F.Crown - up * (F.HeadH * 0.2f), new Vector3(hw + 0.025f, F.HeadH * 0.55f, hd + 0.025f), k.Accent, "cap");
                        Part(head, adapter, PrimitiveType.Cube, null, F.Crown - up * (F.HeadH * 0.3f) + fw * (F.HeadRz + 0.035f), new Vector3(hw * 0.8f, 0.012f, 0.09f), k.Accent * 0.85f, "cap brim");
                    }
                    if (k.Glasses)
                    {   // frames across the eyes, just in front of the face; arms back to the ears
                        var gc = F.Eye + fw * 0.012f; var frame = new Color(0.08f, 0.08f, 0.09f);
                        Part(head, adapter, PrimitiveType.Cube, null, gc, new Vector3(hw * 0.86f, 0.035f, 0.012f), frame, "glasses");
                        foreach (int sd in new[] { -1, 1 }) Part(head, adapter, PrimitiveType.Cube, null, gc + rt * (sd * hw * 0.45f) - fw * (F.HeadRz * 0.55f), new Vector3(0.008f, 0.008f, F.HeadRz * 1.1f), frame, "glasses arm");
                    }
                    if (k.Beard) Part(head, adapter, PrimitiveType.Cube, null, F.Chin - fw * 0.01f, new Vector3(hw * 0.62f, F.HeadH * 0.28f, F.HeadRz * 0.6f), k.Hair * 0.75f, "beard");
                }
            }
            if (!tech && hips != null && F != null && (k.Lower == Lower.Skirt || k.Lower == Lower.Dress))
            {   // skirt from the measured waist; the flare is wide enough to clear the hips (≥ 1.5 cm) and ends above the knee
                float len = (k.Lower == Lower.Dress ? 0.27f : 0.24f) * h;
                float rx = Mathf.Max((F.WaistRx + 0.012f) / 0.62f, F.HipRx + 0.015f), rz = Mathf.Max((F.WaistRz + 0.012f) / 0.62f, F.HipRz + 0.015f);
                // the frustum's radius at the hips' depth below the waist must also clear them
                float k2 = Mathf.Clamp01(F.HipDrop / len); float atHip = 0.62f + 0.38f * k2;
                rx = Mathf.Max(rx, (F.HipRx + 0.015f) / atHip); rz = Mathf.Max(rz, (F.HipRz + 0.015f) / atHip);
                Part(hips, adapter, null, Frustum(), F.WaistC + up * 0.01f, new Vector3(rx, len, rz), k.Legs * 0.78f, "skirt");   // unit frustum (bottom radius 1): size = radius
            }
            if (!tech && chest != null && F != null && k.Carry == Carry.Backpack)
            {   // on the measured back, as wide as the shoulders allow, from just below the shoulder line
                float bw = Mathf.Min(0.30f, F.ChestRx * 1.6f), bph = Mathf.Min(0.40f, 0.22f * h), bt = 0.12f;
                var c0 = F.ChestBack - fw * (bt / 2 + 0.012f) - up * (bph * 0.5f - 0.06f);
                Part(chest, adapter, PrimitiveType.Cube, null, c0, new Vector3(bw, bph, bt), k.Accent, "backpack");
                foreach (int sd in new[] { -1, 1 }) Part(chest, adapter, PrimitiveType.Cube, null, F.ShoulderTop + rt * (sd * F.ChestRx * 0.55f) + fw * 0.0f, new Vector3(0.035f, 0.02f, F.ChestRz * 2 + 0.03f), k.Accent * 0.7f, "strap");
            }
            if (!tech && chest != null && F != null && k.Carry == Carry.ShoulderBag)
            {   // strap over the left shoulder, bag resting on the right hip, outside the hip's measured width
                var bag = F.HipC + rt * (F.HipRx + 0.045f) + up * 0.03f;
                Part(chest, adapter, PrimitiveType.Cube, null, bag, new Vector3(0.06f, 0.2f, 0.26f), k.Accent, "shoulder bag");
                var a = F.ShoulderTop - rt * (F.ChestRx * 0.6f); var b2 = bag + up * 0.1f; var mid = (a + b2) / 2;
                var st = Part(chest, adapter, PrimitiveType.Cube, null, mid + fw * (F.ChestRz + 0.01f), new Vector3(0.03f, (b2 - a).magnitude, 0.01f), k.Accent * 0.7f, "bag strap");
                st.rotation = Quaternion.LookRotation(fw, (a - b2).normalized); st.localScale = new Vector3(0.03f, (b2 - a).magnitude, 0.01f) / Mathf.Max(1e-6f, chest.lossyScale.x);
            }
            var m = root.gameObject.AddComponent<HumanMotion>(); m.Init(anim, idle, walk, run, kick, h); m.MeshKeys = keys;
            return go;
        }
    }

    /// <summary>Drives one figure's Idle / Walk / Run blend from its real movement (see AnimatedHumans).</summary>
    public sealed class HumanMotion : MonoBehaviour
    {
        PlayableGraph graph; AnimationMixerPlayable mix; AnimationClipPlayable pIdle, pWalk, pRun, pKick; float kickLen, kickLead;
        float walkRef, runRef, v; Vector3 last; bool has;
        /// <summary>Set by EntityRenderer: standing at a robot and working on it (stays in the idle stance, facing the robot).</summary>
        public bool Working;
        /// <summary>Set by EntityRenderer: seconds since this person's kick (negative or large: none).</summary>
        public double KickAge = -1;
        internal List<string> MeshKeys;

        public void Init(Animator anim, AnimationClip idle, AnimationClip walk, AnimationClip run, AnimationClip kick, float h)
        {
            graph = PlayableGraph.Create("STP human " + name); graph.SetTimeUpdateMode(DirectorUpdateMode.GameTime);
            var output = AnimationPlayableOutput.Create(graph, "anim", anim);
            mix = AnimationMixerPlayable.Create(graph, 4);
            pIdle = AnimationClipPlayable.Create(graph, idle); pWalk = AnimationClipPlayable.Create(graph, walk); pRun = AnimationClipPlayable.Create(graph, run);
            graph.Connect(pIdle, 0, mix, 0); graph.Connect(pWalk, 0, mix, 1); graph.Connect(pRun, 0, mix, 2);
            if (kick != null)
            {   // played by time (KickAge), not by the graph clock; contact ≈ 45 % into the clip lines up with the robot's fall (0.35 s)
                pKick = AnimationClipPlayable.Create(graph, kick); pKick.SetSpeed(0); graph.Connect(pKick, 0, mix, 3);
                kickLen = kick.length; kickLead = Mathf.Max(0, kickLen * 0.45f - 0.35f);
            }
            mix.SetInputWeight(0, 1); output.SetSourcePlayable(mix);
            // each clip's own ground speed for THIS figure: the Humanoid clip speed is in normalised human units (× humanScale), × the
            // figure's scale; outside a plausible range (an in-place clip) the walking / running fallback for its height is used
            float k = (anim.isHuman ? anim.humanScale : 1f) * anim.transform.lossyScale.y, hk = h / 1.75f;
            walkRef = walk.averageSpeed.magnitude * k; if (walkRef < 0.7f * hk || walkRef > 2.4f * hk) walkRef = AnimatedHumans.WalkFallback * hk;
            runRef = run.averageSpeed.magnitude * k; if (run == walk || runRef < 2f * hk || runRef > 6.5f * hk) runRef = run == walk ? walkRef : AnimatedHumans.RunFallback * hk;
            pIdle.SetTime(Random.value * idle.length); pWalk.SetTime(Random.value * walk.length); pRun.SetTime(Random.value * run.length);   // not all in step
            graph.Play();
        }

        void LateUpdate()
        {
            if (!graph.IsValid()) return;
            float dt = Mathf.Max(1e-4f, Time.deltaTime);
            var p = transform.position;   // simulation plane: X / Y (up = −Z)
            if (has) { float inst = new Vector2(p.x - last.x, p.y - last.y).magnitude / dt; if (inst > 12f) inst = v; v = Mathf.Lerp(v, inst, 1 - Mathf.Exp(-dt * 8f)); }
            last = p; has = true;
            Blend(Working ? 0 : v);
            ApplyKick();
        }

        void ApplyKick()
        {
            if (!pKick.IsValid()) return;
            float a = (float)KickAge + kickLead, kw = KickAge >= 0 && a < kickLen ? Mathf.Min(S01(a / 0.12f), S01((kickLen - a) / 0.2f)) : 0;
            if (kw > 0) { pKick.SetTime(a); for (int i = 0; i < 3; i++) mix.SetInputWeight(i, mix.GetInputWeight(i) * (1 - kw)); }
            mix.SetInputWeight(3, kw);
        }
        static float S01(float x) => Mathf.SmoothStep(0, 1, Mathf.Clamp01(x));

        void Blend(float sp)
        {
            float w = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(0.12f, 0.45f, sp)), r = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(2.1f, 2.7f, sp));
            mix.SetInputWeight(0, 1 - w); mix.SetInputWeight(1, w * (1 - r)); mix.SetInputWeight(2, w * r);
            pWalk.SetSpeed(Mathf.Clamp(sp / walkRef, 0.55f, 1.8f)); pRun.SetSpeed(Mathf.Clamp(sp / runRef, 0.6f, 1.6f));   // step rate = real speed: no sliding
        }

        /// <summary>Editor check (STP → Render Character Check): the pose at `speed` m/s, `time` s into the clips.</summary>
        public void EditorPose(float speed, double time)
        {
            if (!graph.IsValid()) return;
            Blend(speed); ApplyKick(); pIdle.SetTime(time); pWalk.SetTime(time); pRun.SetTime(time); graph.Evaluate(0); graph.Evaluate(0.0001f);
        }
        public float WalkRef => walkRef; public float RunRef => runRef;

        void OnDestroy() => Release();
        public void Release()
        {
            if (graph.IsValid()) graph.Destroy();
            if (MeshKeys != null) { foreach (var k in MeshKeys) AnimatedHumans.ReleaseMesh(k); MeshKeys = null; }   // shared look meshes: freed with their last figure
        }
    }
}
