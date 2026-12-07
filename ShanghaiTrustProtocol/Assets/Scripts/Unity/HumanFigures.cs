// Human figures for the first-person view (pedestrians, recovery technicians, Grid operator).
// SWAP POINT for the team's character designs: put prefabs in Assets/Resources/Humans/ (see the README there) and they are
// used automatically; until then an INTERIM figure built from primitives is used. [ASSUMPTION] The spec asks for the
// attached human designs; none were attached to the request (2026-12-02), so the interim figure is a placeholder.
// Role differences are kept in the interim figure: pedestrians = varied everyday clothes and heights; recovery technicians
// = hi-vis orange vest with reflective band, yellow hard hat, tool bag; Grid operator = navy uniform jacket with badge.
using System.Collections.Generic;
using UnityEngine;

namespace STP.Unity
{
    public enum HumanRole { Pedestrian, RecoveryTechnician, GridOperator }

    public static class HumanFigures
    {
        static readonly Dictionary<HumanRole, GameObject[]> prefabs = new Dictionary<HumanRole, GameObject[]>();
        static readonly Dictionary<Color, Material> mats = new Dictionary<Color, Material>();

        static readonly Color[] Shirts = { C(0x3b5b92), C(0xd9d4c7), C(0x8a3b3b), C(0x2f6f5e), C(0x1f2937), C(0xc28a2c), C(0x6b4f8a), C(0xe5e7eb), C(0x9ca3af), C(0x4b7bb5) };
        static readonly Color[] Trousers = { C(0x1f2937), C(0x374151), C(0x3f3a33), C(0x2b3a55), C(0x6b6256) };
        public static readonly Color[] Skin = { C(0xf1c7a3), C(0xe0ac85), C(0xc68b64), C(0x9a6648) };
        static readonly Color[] Hair = { C(0x111111), C(0x2b1d14), C(0x4a3424), C(0x777777) };
        static Color C(int v) => new Color(((v >> 16) & 255) / 255f, ((v >> 8) & 255) / 255f, (v & 255) / 255f);

        public static Material Mat(Color c)
        {
            Material m; if (mats.TryGetValue(c, out m)) return m;
            m = new Material(Shader.Find("Standard")); m.color = c; m.SetFloat("_Glossiness", 0.15f); m.enableInstancing = true; mats[c] = m; return m;   // instancing: identical body parts draw in batches
        }

        /// <summary>Height (m) for person `seed` of a role.</summary>
        public static float Height(HumanRole role, int seed) => role == HumanRole.GridOperator ? 1.72f : AnimatedHumans.LookFor(role, seed).H;   // [UNITY CHANGE 2026-12-03] from the person's look (women 1.52–1.72 m, men 1.62–1.88 m; technicians 1.72–1.82 m)

        /// <summary>A figure standing at the parent's origin. The parent uses the simulation axes (X = heading, Z = down);
        /// the figure itself is built / loaded in Unity's humanoid convention (+Y up, facing +Z) under an adapter.</summary>
        public static GameObject Create(HumanRole role, int seed, Transform parent)
        {
            var root = new GameObject(role + " " + seed); root.transform.SetParent(parent, false);
            var adapter = new GameObject("figure (Y-up)").transform; adapter.SetParent(root.transform, false);
            adapter.localRotation = Quaternion.LookRotation(new Vector3(1, 0, 0), new Vector3(0, 0, -1));   // humanoid +Z → heading, +Y → up (−Z)
            float h = Height(role, seed);
            var designs = Designs(role);
            if (designs.Length > 0)
            {
                var go = Object.Instantiate(designs[seed % designs.Length]);
                float bh = 0; foreach (var r in go.GetComponentsInChildren<Renderer>()) bh = Mathf.Max(bh, r.bounds.max.y);
                if (bh > 0.1f) go.transform.localScale *= h / bh;   // uniform: the design's proportions are kept
                go.transform.SetParent(adapter, false);
            }
            else Interim(role, seed, h, adapter);
            return root;
        }

        /// <summary>[UNITY CHANGE] The supplied animated character (AnimatedHumans) for a pedestrian / technician, with the same root
        /// and adapter as Create. Null when the character files are not in the project (then Create is used).</summary>
        public static GameObject CreateAnimated(HumanRole role, int seed, Transform parent)
        {
            if (role == HumanRole.GridOperator || !AnimatedHumans.Available) return null;
            var root = new GameObject(role + " " + seed + " (animated)"); root.transform.SetParent(parent, false);
            var adapter = new GameObject("figure (Y-up)").transform; adapter.SetParent(root.transform, false);
            adapter.localRotation = Quaternion.LookRotation(new Vector3(1, 0, 0), new Vector3(0, 0, -1));
            if (AnimatedHumans.Build(role, seed, Height(role, seed), adapter, root.transform) == null) { Object.Destroy(root); return null; }
            return root;
        }

        static GameObject[] Designs(HumanRole role)
        {
            GameObject[] a; if (prefabs.TryGetValue(role, out a)) return a;
            var l = new List<GameObject>();
            foreach (var g in Resources.LoadAll<GameObject>("Humans")) if (g.name.StartsWith(role.ToString())) l.Add(g);
            l.Sort((x, y) => string.CompareOrdinal(x.name, y.name));
            return prefabs[role] = l.ToArray();
        }

        /// <summary>The original block figure (primitives: box legs, torso and arms, sphere head), restored 2026-12-06 as THE
        /// pedestrian / technician design, with the person's random look (AnimatedHumans.LookFor: colours, build, hair style, cap,
        /// glasses, mask, beard, coat, sleeves, shorts / skirt / dress, tights, shoes, backpack / shoulder bag) built on its own
        /// dimensions. Legs hang from hip pivots and arms from shoulder pivots, so BlockWalker can swing them; every part is a
        /// child of the body part it moves with. Proportions as before: legs 0.47 h, torso 0.30 h, head 0.13 h.</summary>
        static void Interim(HumanRole role, int seed, float h, Transform t)
        {
            Color shirt = Shirts[(int)(Hash(seed, 1) * Shirts.Length) % Shirts.Length], legs = Trousers[(int)(Hash(seed, 2) * Trousers.Length) % Trousers.Length];
            Color skin = Skin[(int)(Hash(seed, 3) * Skin.Length) % Skin.Length], hair = Hair[(int)(Hash(seed, 4) * Hair.Length) % Hair.Length];
            var look = AnimatedHumans.LookFor(role, seed); bool ped = role == HumanRole.Pedestrian;
            if (ped) { shirt = look.Coat ? look.CoatCol : look.Top; legs = look.Legs; skin = look.Skin; hair = look.Hair; }
            if (role == HumanRole.RecoveryTechnician) { shirt = C(0xf97316); legs = C(0x1e293b); }
            if (role == HumanRole.GridOperator) { shirt = C(0x1e3a5f); legs = C(0x1f2937); }
            float leg = 0.47f * h, torso = 0.30f * h, head = 0.13f * h, sh = 0.24f * h * 0.95f * (ped ? look.Shoulder * look.Girth : 1f);
            float hy = leg + torso + 0.06f + head / 2, faceZ = head * 0.425f;   // head centre; front of the face (+Z faces forward)
            var rig = new GameObject("rig").transform; rig.SetParent(t, false);   // everything: BlockWalker lowers it as the legs swing
            var w = t.parent.gameObject.AddComponent<BlockWalker>(); w.Rig = rig; w.LegLen = leg;
            bool skirt = ped && (look.Lower == AnimatedHumans.Lower.Skirt || look.Lower == AnimatedHumans.Lower.Dress);
            w.MaxSwing = skirt ? 0.30f : 0.42f;   // a skirt: shorter steps (legs stay inside it)
            Color skinLeg = look.Tights ? new Color(0.13f, 0.12f, 0.12f) : skin, shoes = ped ? look.Shoes : C(0x1c1c1e);
            // legs: pivots at the hips; upper / lower colours by what is worn; shoes
            for (int sd = -1; sd <= 1; sd += 2)
            {
                var hip = Pivot(rig, new Vector3(sd * 0.085f, leg, 0), sd < 0 ? "hip L" : "hip R");
                float up = ped && look.Lower == AnimatedHumans.Lower.Shorts ? 0.38f : skirt ? 0.5f : 1f;   // share of the leg in the trousers' colour from the top
                Part(hip, PrimitiveType.Cube, new Vector3(0, -leg * up / 2, 0), new Vector3(0.13f, leg * up, 0.15f), legs);
                if (up < 1) Part(hip, PrimitiveType.Cube, new Vector3(0, -leg * (up + 1) / 2, 0), new Vector3(0.11f, leg * (1 - up), 0.12f), skinLeg);
                Part(hip, PrimitiveType.Cube, new Vector3(0, -leg + 0.03f, 0.03f), new Vector3(0.135f, 0.06f, 0.2f), shoes);
                if (sd < 0) w.LegL = hip; else w.LegR = hip;
            }
            Part(rig, PrimitiveType.Cube, new Vector3(0, leg + torso / 2, 0), new Vector3(sh, torso, 0.22f), shirt);
            if (ped && look.Coat) Part(rig, PrimitiveType.Cube, new Vector3(0, leg - 0.05f, 0), new Vector3(sh * 0.92f, 0.12f, 0.235f), shirt);   // coat hem over the hips
            // arms: pivots at the shoulders; short sleeves show the forearm
            for (int sd = -1; sd <= 1; sd += 2)
            {
                var shp = Pivot(rig, new Vector3(sd * (sh / 2 + 0.05f), leg + torso * 1.04f, 0), sd < 0 ? "shoulder L" : "shoulder R");
                float al = torso * 1.05f, sl = ped && look.ShortSleeves ? 0.4f : 1f;
                Part(shp, PrimitiveType.Cube, new Vector3(0, -al * sl / 2, 0), new Vector3(0.085f, al * sl, 0.1f), shirt);
                if (sl < 1) Part(shp, PrimitiveType.Cube, new Vector3(0, -al * (1 + sl) / 2, 0), new Vector3(0.07f, al * (1 - sl), 0.08f), skin);
                if (sd < 0) w.ArmL = shp; else w.ArmR = shp;
            }
            Part(rig, PrimitiveType.Cube, new Vector3(0, leg + torso + 0.03f, 0), new Vector3(0.09f, 0.06f, 0.09f), skin);   // neck
            Part(rig, PrimitiveType.Sphere, new Vector3(0, hy, 0), new Vector3(head * 0.8f, head, head * 0.85f), skin);
            if (role == HumanRole.RecoveryTechnician)
            {
                Part(rig, PrimitiveType.Cube, new Vector3(0, leg + torso * 0.45f, 0), new Vector3(sh + 0.01f, 0.05f, 0.225f), C(0xd1d5db));   // reflective band
                Part(rig, PrimitiveType.Sphere, new Vector3(0, hy + head * 0.28f, 0), new Vector3(head * 0.95f, head * 0.55f, head * 1.0f), C(0xfacc15));   // hard hat
                Part(rig, PrimitiveType.Cube, new Vector3(sh / 2 + 0.16f, leg * 0.92f, 0.02f), new Vector3(0.08f, 0.2f, 0.28f), C(0x374151));   // tool bag (outside the arm)
                return;
            }
            if (role == HumanRole.GridOperator)
            {
                Part(rig, PrimitiveType.Sphere, new Vector3(0, hy + head * 0.18f, -0.01f), new Vector3(head * 0.85f, head * 0.7f, head * 0.9f), hair);
                Part(rig, PrimitiveType.Cube, new Vector3(-0.08f, leg + torso * 0.75f, 0.115f), new Vector3(0.07f, 0.05f, 0.01f), C(0xfacc15));   // badge
                return;
            }
            // ---- hair (on the head sphere: 0.8 × 1 × 0.85 of `head`) ----
            var hs = look.HairStyle; Color hc = hair;
            if (!look.Cap)
                switch (hs)
                {
                    case AnimatedHumans.HairStyle.Crop: Part(rig, PrimitiveType.Sphere, new Vector3(0, hy + head * 0.22f, -0.012f), new Vector3(head * 0.83f, head * 0.6f, head * 0.86f), hc); break;
                    default: Part(rig, PrimitiveType.Sphere, new Vector3(0, hy + head * 0.18f, -0.01f), new Vector3(head * 0.85f, head * 0.7f, head * 0.9f), hc); break;   // the original hair cap
                }
            switch (hs)
            {   // longer styles: behind / around the head, never over the face
                case AnimatedHumans.HairStyle.Bob: Part(rig, PrimitiveType.Sphere, new Vector3(0, hy - head * 0.05f, -head * 0.1f), new Vector3(head * 0.9f, head * 0.85f, head * 0.72f), hc); break;
                case AnimatedHumans.HairStyle.Long: Part(rig, PrimitiveType.Cube, new Vector3(0, hy - head * 0.55f, -head * 0.36f), new Vector3(head * 0.72f, head * 1.25f, head * 0.2f), hc); break;
                case AnimatedHumans.HairStyle.Ponytail: Part(rig, PrimitiveType.Sphere, new Vector3(0, hy - head * 0.25f, -head * 0.5f), new Vector3(head * 0.28f, head * 0.75f, head * 0.28f), hc); break;
                case AnimatedHumans.HairStyle.Bun: Part(rig, PrimitiveType.Sphere, new Vector3(0, hy + head * 0.42f, -head * 0.2f), new Vector3(head * 0.42f, head * 0.38f, head * 0.42f), hc); break;
            }
            if (look.Cap)
            {
                Part(rig, PrimitiveType.Sphere, new Vector3(0, hy + head * 0.22f, -0.005f), new Vector3(head * 0.86f, head * 0.62f, head * 0.9f), look.Accent);
                Part(rig, PrimitiveType.Cube, new Vector3(0, hy + head * 0.2f, faceZ + head * 0.18f), new Vector3(head * 0.66f, 0.012f, head * 0.42f), look.Accent * 0.85f);   // brim
            }
            // ---- face ----
            var dark = new Color(0.08f, 0.08f, 0.09f);
            if (look.Glasses) Part(rig, PrimitiveType.Cube, new Vector3(0, hy + head * 0.06f, faceZ * 0.93f), new Vector3(head * 0.72f, head * 0.13f, 0.02f), dark);
            if (look.Mask) Part(rig, PrimitiveType.Cube, new Vector3(0, hy - head * 0.2f, faceZ * 0.82f), new Vector3(head * 0.6f, head * 0.3f, head * 0.22f), C(0xdbe7f0));
            if (look.Beard) Part(rig, PrimitiveType.Cube, new Vector3(0, hy - head * 0.3f, faceZ * 0.7f), new Vector3(head * 0.56f, head * 0.3f, head * 0.3f), hair * 0.8f);
            // ---- lower clothing ----
            if (skirt)
            {   // flared from the top of the legs; wide enough for the (shorter) leg swing
                float len = (look.Lower == AnimatedHumans.Lower.Dress ? 0.55f : 0.48f) * leg, rx = Mathf.Max((sh / 2 + 0.012f) / 0.62f, 0.25f), rz = Mathf.Max((0.11f + 0.012f) / 0.62f, len * Mathf.Sin(0.30f) + 0.1f);
                var go = new GameObject("skirt"); go.transform.SetParent(rig, false); go.transform.localPosition = new Vector3(0, leg + 0.02f, 0); go.transform.localScale = new Vector3(rx, len, rz);
                go.AddComponent<MeshFilter>().sharedMesh = AnimatedHumans.Frustum(); var mr = go.AddComponent<MeshRenderer>(); mr.sharedMaterial = Mat(look.Legs); mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
            // ---- bags ----
            if (look.Carry == AnimatedHumans.Carry.Backpack)
            {   // on the back of the torso (0.22 m deep), straps over the shoulders
                float bw = Mathf.Min(0.27f, sh * 0.8f);
                Part(rig, PrimitiveType.Cube, new Vector3(0, leg + torso * 0.58f, -0.11f - 0.055f), new Vector3(bw, torso * 0.62f, 0.11f), look.Accent);
                for (int sd = -1; sd <= 1; sd += 2)
                {
                    Part(rig, PrimitiveType.Cube, new Vector3(sd * bw * 0.32f, leg + torso + 0.005f, 0), new Vector3(0.04f, 0.012f, 0.23f), look.Accent * 0.75f);   // over the shoulder
                    Part(rig, PrimitiveType.Cube, new Vector3(sd * bw * 0.32f, leg + torso * 0.78f, 0.111f), new Vector3(0.04f, torso * 0.44f, 0.01f), look.Accent * 0.75f);   // down the front
                }
            }
            else if (look.Carry == AnimatedHumans.Carry.ShoulderBag)
            {   // strap from the left shoulder across the chest to a bag hanging at the right hip, outside the arm
                var top = new Vector3(-sh * 0.3f, leg + torso, 0.112f); var bag = new Vector3(sh / 2 + 0.135f, leg - 0.02f, 0.02f); var low = new Vector3(sh / 2 - 0.02f, leg + 0.04f, 0.112f);
                Strap(rig, top, low, 0.035f, look.Accent * 0.75f); Strap(rig, low, bag + new Vector3(0, 0.12f, 0), 0.03f, look.Accent * 0.75f);
                Part(rig, PrimitiveType.Cube, bag, new Vector3(0.06f, 0.2f, 0.26f), look.Accent);
            }
        }

        static Transform Pivot(Transform parent, Vector3 at, string name) { var p = new GameObject(name).transform; p.SetParent(parent, false); p.localPosition = at; return p; }
        static void Strap(Transform parent, Vector3 a, Vector3 b, float wdt, Color c)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube); var cl = go.GetComponent<Collider>(); if (Application.isPlaying) Object.Destroy(cl); else Object.DestroyImmediate(cl);
            go.transform.SetParent(parent, false); go.transform.localPosition = (a + b) / 2; go.transform.localRotation = Quaternion.FromToRotation(Vector3.up, (b - a).normalized);
            go.transform.localScale = new Vector3(wdt, (b - a).magnitude, 0.01f);
            var mr = go.GetComponent<MeshRenderer>(); mr.sharedMaterial = Mat(c); mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        static Transform Part(Transform parent, PrimitiveType type, Vector3 pos, Vector3 scale, Color col)
        {
            var go = GameObject.CreatePrimitive(type); var c = go.GetComponent<Collider>(); if (c != null) { if (Application.isPlaying) Object.Destroy(c); else Object.DestroyImmediate(c); }   // ghost world: no physics
            go.transform.SetParent(parent, false); go.transform.localPosition = pos; go.transform.localScale = scale;
            var mr = go.GetComponent<MeshRenderer>(); mr.sharedMaterial = Mat(col); mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; return go.transform;
        }

        internal static float Hash(int seed, int salt) { unchecked { uint x = (uint)(seed * 73856093) ^ (uint)(salt * 19349663); x ^= x >> 13; x *= 0x5bd1e995; x ^= x >> 15; return (x % 10000) / 10000f; } }
    }

    /// <summary>[UNITY CHANGE 2026-12-06] Walk cycle of the block figure, driven by how far the person actually moved: one step per
    /// 2 · leg · sin(swing) metres, so the planted foot does not slide; the swing grows with speed (people keep their own walking
    /// speeds). Arms swing opposite the legs; the body drops by what the swung legs lose in height (feet stay on the ground).
    /// Also the kick (right leg forward) and the technician at work (arms forward). Called by EntityRenderer for drawn people only.</summary>
    public sealed class BlockWalker : MonoBehaviour
    {
        public Transform Rig, LegL, LegR, ArmL, ArmR; public float LegLen = 0.8f, MaxSwing = 0.42f;
        float phase, amp, v; Vector3 last; bool has;
        public float Phase => phase; public float Amplitude => amp;

        public void Drive(float dt, double kickAge, bool working)
        {
            var p = transform.position; float d = has ? new Vector2(p.x - last.x, p.y - last.y).magnitude : 0; last = p; has = true;
            if (d > 2f) d = 0;   // placed somewhere new (first frame, re-shown): no step
            if (dt > 1e-5f) v = Mathf.Lerp(v, d / dt, 1 - Mathf.Exp(-dt * 8f));
            float target = v > 0.15f ? Mathf.Min(MaxSwing, 0.14f + 0.17f * v) : 0f;
            amp = Mathf.MoveTowards(amp, target, dt * 1.5f);
            float stride = 2 * LegLen * Mathf.Sin(Mathf.Max(amp, 0.05f));
            phase += Mathf.PI * d / stride;   // half a cycle per step
            if (phase > 1000f) phase -= 2 * Mathf.PI * 150;
            if (amp < 0.01f) phase = Mathf.MoveTowards(phase, Mathf.Round(phase / Mathf.PI) * Mathf.PI, dt * 4f);   // come to rest with the legs together
            Pose(phase, amp, kickAge, working);
        }

        /// <summary>Sets the pose directly (also used by the editor checks).</summary>
        public void Pose(float ph, float a, double kickAge, bool working)
        {
            float s = Mathf.Sin(ph) * a * Mathf.Rad2Deg;
            float l = s, r = -s, armL = -0.7f * s, armR = 0.7f * s;
            if (kickAge >= 0 && kickAge < 0.9) { float k = Mathf.Sin(Mathf.PI * (float)(kickAge / 0.9)); r = -70f * k; l = 8f * k; armL = 25f * k; armR = -20f * k; }   // right leg kicks forward
            if (working) { armL = armR = -55f; l = r = 0; }
            if (LegL) LegL.localRotation = Quaternion.Euler(l, 0, 0); if (LegR) LegR.localRotation = Quaternion.Euler(r, 0, 0);   // −angle swings forward (+Z)
            if (ArmL) ArmL.localRotation = Quaternion.Euler(armL, 0, 0); if (ArmR) ArmR.localRotation = Quaternion.Euler(armR, 0, 0);
            float lowest = Mathf.Min(Mathf.Abs(l), Mathf.Abs(r)) * Mathf.Deg2Rad;   // the more upright leg carries the body
            if (Rig) Rig.localPosition = new Vector3(0, -LegLen * (1 - Mathf.Cos(lowest)), 0);
        }
    }
}
