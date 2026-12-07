// Draws entities each frame from the shared simulation state. Free Roam: robots, people, obstacles and cars at their true positions.
// Protocol Grid: ONLY what the City Grid knows (robots at their last reported position, reported street conditions) — no people.
// First-person (Free Roam, perspective camera): the same entities as 3D models at true size — robots (company colour, state
// lamp, flag), people (HumanFigures: the team's designs when present, else the interim figure), cars and the delivery van;
// tags face the camera and show within 30 m. Overhead: the flat V6 symbols, plus a red "you" dot for the player.
using System.Collections.Generic;
using STP.Core.Grid;
using STP.Core.Sim;
using UnityEngine;

namespace STP.Unity
{
    public sealed class EntityRenderer : MonoBehaviour
    {
        public SimulationRunner Runner;
        static Sprite dot, box;
        readonly Dictionary<int, SpriteRenderer> cars = new Dictionary<int, SpriteRenderer>();
        readonly HashSet<int> carUsed = new HashSet<int>();
        // V6 car colours (realmap.js): red, blue, amber, green, light grey, near-black
        static readonly Color[] CarColours = { Hex(0xef4444), Hex(0x3b82f6), Hex(0xf59e0b), Hex(0x10b981), Hex(0xe5e7eb), Hex(0x111827) };
        static Color Hex(int v) => new Color(((v >> 16) & 255) / 255f, ((v >> 8) & 255) / 255f, (v & 255) / 255f);

        static Sprite Box()
        {
            if (box != null) return box;
            var tex = new Texture2D(4, 4, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point };
            for (int y = 0; y < 4; y++) for (int x = 0; x < 4; x++) tex.SetPixel(x, y, Color.white);
            tex.Apply();
            return box = Sprite.Create(tex, new Rect(0, 0, 4, 4), new Vector2(.5f, .5f), 4);   // 1 m square, scaled to the car body
        }

        /// <summary>V6: each car a filled 4.4 × 1.8 m rectangle along its heading, under people and robots. Free Roam only.</summary>
        void DrawCars(Simulation sim)
        {
            carUsed.Clear();
            if (sim.Traffic != null)
                foreach (var c in sim.Traffic.Cars)
                {
                    SpriteRenderer sr;
                    if (!cars.TryGetValue(c.Id, out sr))
                    {
                        var go = new GameObject((c.Bike ? "bike " : "car ") + c.Id); go.transform.SetParent(transform, false); sr = go.AddComponent<SpriteRenderer>(); sr.sprite = Box();
                        sr.color = c.Bike ? BikeTop : CarColours[c.Colour % CarColours.Length]; sr.sortingOrder = c.Bike ? 7 : 6; go.transform.localScale = new Vector3(c.Len, c.Wid, 1); cars[c.Id] = sr;
                        if (c.Bike)
                        {   // [UNITY CHANGE 2026-12-05] bicycle seen from above: a slim teal body (not a robot colour) with the rider as a dark dot
                            var rd = new GameObject("rider"); rd.transform.SetParent(go.transform, false); var rs = rd.AddComponent<SpriteRenderer>(); rs.sprite = Box();
                            rs.color = new Color(0.12f, 0.14f, 0.18f); rs.sortingOrder = 8; rd.transform.localScale = new Vector3(0.45f / c.Len, 0.5f / c.Wid, 1); rd.transform.localPosition = new Vector3(-0.08f, 0, 0);
                        }
                    }
                    carUsed.Add(c.Id);
                    sr.transform.position = SimulationRunner.W(c.Pos, -0.8f);
                    sr.transform.rotation = Quaternion.Euler(0, 0, Mathf.Atan2(c.Dir.Y, c.Dir.X) * Mathf.Rad2Deg);
                    if (!sr.enabled) sr.enabled = true;
                }
            List<int> gone = null;
            foreach (var kv in cars) if (!carUsed.Contains(kv.Key)) (gone ?? (gone = new List<int>())).Add(kv.Key);
            if (gone != null) foreach (var id in gone) { Destroy(cars[id].gameObject); cars.Remove(id); }   // drove off the map
        }

        void HideCars() { foreach (var kv in cars) if (kv.Value.enabled) kv.Value.enabled = false; }
        readonly Dictionary<object, SpriteRenderer> pool = new Dictionary<object, SpriteRenderer>();
        readonly HashSet<object> used = new HashSet<object>();
        readonly Dictionary<object, TextMesh> tags = new Dictionary<object, TextMesh>();
        readonly HashSet<object> tagUsed = new HashSet<object>();
        public const float TagZoom = 45;   // robot / status tags shown when the view is at most ~90 m tall (V6: labels when zoomed in)

        /// <summary>Text tag above an entity, in metres (scales with zoom like the entity itself).</summary>
        void Tag(object key, string text, Vector3 pos, Color col, Camera fpCam = null)
        {
            TextMesh tm;
            if (!tags.TryGetValue(key, out tm)) { tm = Labels.Make(transform, "tag " + key, text, Vector2.zero, 0.9f, col, 0, -3f, 80); tags[key] = tm; }
            tagUsed.Add(key); if (tm.text != text) tm.text = text; tm.color = col;
            if (fpCam != null) { tm.transform.position = pos; tm.transform.rotation = fpCam.transform.rotation; tm.transform.localScale = Vector3.one * 0.3f; }   // billboard
            else { tm.transform.position = new Vector3(pos.x, pos.y, -3f); tm.transform.rotation = Quaternion.identity; tm.transform.localScale = Vector3.one; }
        }

        // ---------------- first-person 3D models ----------------
        readonly Dictionary<object, Transform> models = new Dictionary<object, Transform>();
        readonly Dictionary<object, Renderer> lamps = new Dictionary<object, Renderer>();
        readonly HashSet<object> modelUsed = new HashSet<object>();
        Transform modelRoot;

        Transform Model(object key, System.Func<Transform, Transform> make)
        {
            Transform t;
            if (!models.TryGetValue(key, out t)) { if (modelRoot == null) { modelRoot = new GameObject("3D entities").transform; modelRoot.SetParent(transform, false); } t = make(modelRoot); models[key] = t; }
            modelUsed.Add(key); if (!t.gameObject.activeSelf) t.gameObject.SetActive(true);
            return t;
        }

        static Transform Box(Transform parent, Vector3 centre, Vector3 size, Color c)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube); Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false); go.transform.localPosition = centre; go.transform.localScale = size;
            go.GetComponent<MeshRenderer>().sharedMaterial = HumanFigures.Mat(c); return go.transform;
        }

        static void Place(Transform t, System.Numerics.Vector2 p, System.Numerics.Vector2 dir)
        {
            t.position = new Vector3(p.X, p.Y, 0);
            if (dir.LengthSquared() > 1e-6f) t.rotation = Quaternion.Euler(0, 0, Mathf.Atan2(dir.Y, dir.X) * Mathf.Rad2Deg);
        }

        /// <summary>Robot: dark chassis, company-colour body, state lamp on top (white moving, teal waiting / yielding, red fault or
        /// no link) and a tall flag (as sidewalk delivery robots carry), true size from the simulation radius.</summary>
        Transform RobotModel(Robot r, Transform parent)
        {
            float d = r.Radius * 2; var col = r.Company == "M" ? Meituan : Eleme;
            Renderer fl; var fbx = RobotModels.Create(r, col, parent, out fl);   // [UNITY CHANGE 2026-12-03] the supplied delivery-robot model
            if (fbx != null) { lamps[r] = fl; return fbx; }
            var root = new GameObject("robot " + r.Label).transform; root.SetParent(parent, false);
            // true size: body ≈ 0.8 × 0.6 m, lid at 0.6 m; the flag on its pole reaches ≈ 1.5 m (below a person's head)
            Box(root, new Vector3(0, 0, -0.08f), new Vector3(d * 1.05f, d * 0.8f, 0.12f), new Color(0.15f, 0.16f, 0.18f));
            Box(root, new Vector3(0, 0, -0.36f), new Vector3(d, d * 0.76f, 0.44f), col);
            Box(root, new Vector3(-d * 0.05f, 0, -0.6f), new Vector3(d * 0.86f, d * 0.68f, 0.04f), Color.Lerp(col, Color.white, 0.35f));
            Box(root, new Vector3(-d * 0.42f, d * 0.3f, -1.05f), new Vector3(0.02f, 0.02f, 0.9f), new Color(0.3f, 0.3f, 0.32f));
            Box(root, new Vector3(-d * 0.42f - 0.1f, d * 0.3f, -1.42f), new Vector3(0.18f, 0.01f, 0.12f), col);
            var lamp = Box(root, new Vector3(d * 0.3f, 0, -0.64f), new Vector3(0.09f, 0.09f, 0.06f), Color.white);
            lamps[r] = lamp.GetComponent<Renderer>();
            return root;
        }

        static Transform CarModel(int id, Color col, Transform parent)
        {
            var root = new GameObject("car " + id).transform; root.SetParent(parent, false);
            float L = TrafficController.Length, W = TrafficController.Width;
            Box(root, new Vector3(0, 0, -0.62f), new Vector3(L, W, 0.8f), col);
            Box(root, new Vector3(-L * 0.06f, 0, -1.22f), new Vector3(L * 0.5f, W * 0.88f, 0.48f), new Color(0.2f, 0.26f, 0.32f));   // glass cabin
            foreach (var x in new[] { -L * 0.32f, L * 0.32f }) foreach (var y in new[] { -W * 0.45f, W * 0.45f }) Box(root, new Vector3(x, y, -0.32f), new Vector3(0.62f, 0.2f, 0.62f), new Color(0.08f, 0.08f, 0.09f));
            return root;
        }

        static readonly Color BikeTop = Hex(0x0d9488);   // overhead bicycle colour (teal: not Meituan yellow / Ele.me blue / a car colour)
        static readonly Color[] BikeFrames = { Hex(0x0d9488), Hex(0xdc2626), Hex(0x1f2937), Hex(0xf3f4f6), Hex(0xea580c), Hex(0x65a30d), Hex(0x7c3aed) };
        static readonly Color[] RiderTops = { Hex(0x374151), Hex(0x1e3a8a), Hex(0x9a3412), Hex(0xe5e7eb), Hex(0x166534), Hex(0x111827), Hex(0xbe185d) };
        sealed class BikeRig { public Transform Crank, LegL, LegR; public float Phase; }
        readonly Dictionary<int, BikeRig> bikeRigs = new Dictionary<int, BikeRig>();

        static Transform Cyl(Transform parent, Vector3 centre, float diameter, float thick, Color c)
        {   // a wheel: Unity's cylinder axis is local Y, which is the bicycle's sideways axis here
            var go = GameObject.CreatePrimitive(PrimitiveType.Cylinder); Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false); go.transform.localPosition = centre; go.transform.localScale = new Vector3(diameter, thick / 2, diameter);
            go.GetComponent<MeshRenderer>().sharedMaterial = HumanFigures.Mat(c); return go.transform;
        }

        /// <summary>[UNITY CHANGE 2026-12-05] A bicycle with its rider, in the same simple primitive style as the cars and robots:
        /// two wheels, frame, bars, saddle, rider leaning forward; the legs turn the crank (animated by speed). Heading +X, up −Z.
        /// About 1.8 m long (the simulation body), wheels 0.68 m.</summary>
        Transform BikeModel(Car c, Transform parent)
        {
            var root = new GameObject("bike " + c.Id).transform; root.SetParent(parent, false);
            var frame = BikeFrames[c.Colour % BikeFrames.Length]; var tyre = new Color(0.07f, 0.07f, 0.08f); var metal = new Color(0.55f, 0.56f, 0.58f);
            var rng = new System.Random(c.Id * 31 + 7); var top = RiderTops[rng.Next(RiderTops.Length)];
            var skin = HumanFigures.Skin[rng.Next(HumanFigures.Skin.Length)]; var trousers = new[] { Hex(0x1f2937), Hex(0x374151), Hex(0x1e3a8a), Hex(0x57534e) }[rng.Next(4)];
            const float wr = 0.34f, wb = 0.52f;   // wheel radius, half wheelbase
            foreach (var x in new[] { -wb, wb }) { Cyl(root, new Vector3(x, 0, -wr), wr * 2, 0.05f, tyre); Cyl(root, new Vector3(x, 0, -wr), wr * 1.1f, 0.06f, metal); }
            // frame: down tube, top tube, seat tube, chain stays, fork
            Tube(root, new Vector3(-0.05f, 0, -0.36f), new Vector3(0.38f, 0, -0.78f), 0.045f, frame);
            Tube(root, new Vector3(-0.12f, 0, -0.84f), new Vector3(0.38f, 0, -0.82f), 0.04f, frame);
            Tube(root, new Vector3(-0.05f, 0, -0.36f), new Vector3(-0.15f, 0, -0.86f), 0.045f, frame);
            Tube(root, new Vector3(-0.05f, 0, -0.36f), new Vector3(-wb, 0, -wr), 0.035f, frame);
            Tube(root, new Vector3(-0.15f, 0, -0.86f), new Vector3(-wb, 0, -wr), 0.03f, frame);
            Tube(root, new Vector3(0.38f, 0, -0.82f), new Vector3(wb, 0, -wr), 0.04f, frame);
            Tube(root, new Vector3(0.38f, 0, -0.82f), new Vector3(0.34f, 0, -1.02f), 0.035f, metal);   // stem
            Box(root, new Vector3(0.34f, 0, -1.03f), new Vector3(0.05f, 0.52f, 0.04f), tyre);                 // handlebar
            Box(root, new Vector3(-0.17f, 0, -0.9f), new Vector3(0.24f, 0.12f, 0.05f), tyre);                 // saddle
            Box(root, new Vector3(wb - 0.02f, 0, -0.7f), new Vector3(0.22f, 0.32f, 0.16f), new Color(0.25f, 0.25f, 0.27f));   // front basket
            // rider: hips on the saddle, torso leaning to the bars, arms, head (a cap for some)
            Tube(root, new Vector3(-0.15f, 0, -0.98f), new Vector3(0.12f, 0, -1.48f), 0.34f, top);              // torso
            foreach (var y in new[] { -0.17f, 0.17f }) Tube(root, new Vector3(0.08f, y, -1.42f), new Vector3(0.32f, y * 1.3f, -1.05f), 0.09f, top);   // arms
            var head = GameObject.CreatePrimitive(PrimitiveType.Sphere); Destroy(head.GetComponent<Collider>()); head.transform.SetParent(root, false);
            head.transform.localPosition = new Vector3(0.19f, 0, -1.66f); head.transform.localScale = Vector3.one * 0.22f; head.GetComponent<MeshRenderer>().sharedMaterial = HumanFigures.Mat(skin);
            if (rng.NextDouble() < 0.5) Box(root, new Vector3(0.19f, 0, -1.76f), new Vector3(0.26f, 0.23f, 0.08f), rng.NextDouble() < 0.5 ? new Color(0.95f, 0.95f, 0.95f) : frame);   // helmet / cap
            else Box(root, new Vector3(0.16f, 0, -1.74f), new Vector3(0.2f, 0.22f, 0.07f), new Color(0.1f, 0.08f, 0.07f));   // hair
            // crank at the bottom bracket; each leg is a pivot at the hip with a thigh + shin reaching the pedal
            var crank = new GameObject("crank").transform; crank.SetParent(root, false); crank.localPosition = new Vector3(-0.05f, 0, -0.36f);
            Box(crank, new Vector3(0, 0, 0), new Vector3(0.34f, 0.02f, 0.03f), metal);
            var rig = new BikeRig { Crank = crank };
            foreach (var side in new[] { -1, 1 })
            {
                var leg = new GameObject(side < 0 ? "leg R" : "leg L").transform; leg.SetParent(root, false); leg.localPosition = new Vector3(-0.15f, side * 0.1f, -0.98f);
                Box(leg, new Vector3(0, 0, 0.3f), new Vector3(0.13f, 0.12f, 0.6f), trousers);   // hangs down (+Z is down) towards the pedal
                Box(leg, new Vector3(0.05f, 0, 0.62f), new Vector3(0.2f, 0.09f, 0.06f), tyre);   // shoe
                if (side < 0) rig.LegR = leg; else rig.LegL = leg;
            }
            bikeRigs[c.Id] = rig;
            return root;
        }

        static void Tube(Transform parent, Vector3 a, Vector3 b, float thick, Color c)
        {
            var t = Box(parent, (a + b) / 2, new Vector3((b - a).magnitude, thick, thick), c);
            t.localRotation = Quaternion.FromToRotation(Vector3.right, (b - a).normalized);
        }

        void PedalBike(Car c, float dt)
        {   // crank turns with the wheels (0.34 m wheels, ~2.2 gear): the legs swing forward and back about the hip
            BikeRig r; if (!bikeRigs.TryGetValue(c.Id, out r)) return;
            if (r.Crank == null) { bikeRigs.Remove(c.Id); return; }   // model destroyed (bike left the map)
            r.Phase += c.V * dt / 0.34f / 2.2f;
            r.Crank.localRotation = Quaternion.Euler(0, r.Phase * Mathf.Rad2Deg, 0);
            float sw = Mathf.Min(1, c.V / 1.5f) * 28f;
            r.LegL.localRotation = Quaternion.Euler(0, 20 + Mathf.Sin(r.Phase) * sw, 0);
            r.LegR.localRotation = Quaternion.Euler(0, 20 - Mathf.Sin(r.Phase) * sw, 0);
        }

        static Transform VanModel(Obstacle o, Transform parent)
        {
            var root = new GameObject("van " + o.Id).transform; root.SetParent(parent, false);
            float L = Mathf.Max(4.8f, o.Radius * 2);
            Box(root, new Vector3(0, 0, -1.2f), new Vector3(L, 2.0f, 2.0f), new Color(0.95f, 0.95f, 0.93f));
            Box(root, new Vector3(0, 0, -1.0f), new Vector3(L + 0.02f, 2.02f, 0.25f), new Color(0.98f, 0.45f, 0.09f));
            Box(root, new Vector3(L * 0.5f + 0.4f, 0.4f, -0.3f), new Vector3(0.6f, 0.5f, 0.6f), new Color(0.72f, 0.56f, 0.36f));   // boxes being unloaded
            Box(root, new Vector3(L * 0.5f + 0.5f, -0.3f, -0.25f), new Vector3(0.5f, 0.5f, 0.5f), new Color(0.66f, 0.5f, 0.3f));
            return root;
        }

        void Draw3D(Simulation sim, Camera cam)
        {
            modelUsed.Clear();
            var eye = new System.Numerics.Vector2(cam.transform.position.x, cam.transform.position.y);
            // [UNITY CHANGE 2026-12-06] every person is the original block figure again (HumanFigures.Interim) with its random look,
            // animated by BlockWalker; the supplied FBX character is no longer used for people.
            float pdt = Time.deltaTime * (Runner != null && !Runner.Paused ? Runner.SpeedMultiplier : 0f);
            foreach (var p in sim.Peds)
            {
                // [UNITY CHANGE] performance with up to 750 people: figures beyond the draw distance are not placed (hidden, and
                // only created when first near the viewer); technicians always shown
                if (!p.Technician && System.Numerics.Vector2.DistanceSquared(p.Pos, eye) > PeopleDrawDistance * PeopleDrawDistance) continue;
                var role = p.Technician ? HumanRole.RecoveryTechnician : HumanRole.Pedestrian;
                bool working = p.Technician && p.AtRobot && p.CrewFor != null && p.CrewFor.Repair >= 0;
                var face = working ? p.CrewFor.Pos - p.Pos : p.Dir;   // at work: facing the robot
                bool fresh = !models.ContainsKey(p);
                var hm = Model(p, t => HumanFigures.Create(role, p.Id, t).transform);
                var was = hm.rotation; Place(hm, p.Pos, face);
                if (!fresh) hm.rotation = Quaternion.Slerp(was, hm.rotation, 1 - Mathf.Exp(-Time.deltaTime * 12f));   // smooth turns (≈ 0.25 s)
                var bw = hm.GetComponent<BlockWalker>(); if (bw != null) bw.Drive(pdt, sim.Time - p.KickT, working);
                if (p.Technician && System.Numerics.Vector2.Distance(p.Pos, eye) < 40) Tag(p, "RECOVERY TECHNICIAN\n" + TechState(p), new Vector3(p.Pos.X, p.Pos.Y, -2.15f), new Color(0.8f, 0.35f, 0.03f), cam);
            }
            foreach (var r in sim.Robots)
            {
                var pos = r.Pos; if (PedestrianController.IsParked(r)) pos += Polyline2(r) * 1.6f;
                var mt = Model(r, t => RobotModel(r, t)); Place(mt, pos, r.Dir);
                // knocked over / set upright: a visible roll about its heading, pivoting on the edge it falls onto (no model swap)
                RobotModels.ApplyRoll(mt, RobotModels.Roll(r, sim.Time), r.Radius * 0.78f);
                bool wait = r.Status.Contains("WAIT") || r.Status.Contains("YIELD");
                var lc = Faulty(r) ? new Color(0.86f, 0.15f, 0.15f) : r.OpCtl ? new Color(0.6f, 0.3f, 0.9f) : wait ? new Color(0.05f, 0.58f, 0.53f) : Color.white;
                Renderer lr; if (lamps.TryGetValue(r, out lr) && lr.sharedMaterial.color != lc) lr.sharedMaterial = HumanFigures.Mat(lc);
                if (System.Numerics.Vector2.Distance(pos, eye) < 30)
                {
                    string st = PedestrianController.IsParked(r) ? "PARKED" : string.IsNullOrEmpty(r.Status) ? r.Life.ToString().ToUpper() : r.Status;
                    Tag(r.Id, r.Label + " · " + st, new Vector3(pos.X, pos.Y, -1.65f), wait ? new Color(0.03f, 0.45f, 0.42f) : new Color(0.12f, 0.13f, 0.16f), cam);
                }
            }
            if (sim.Traffic != null) foreach (var c in sim.Traffic.Cars)
                {
                    if (c.Bike) { Place(Model("bike/" + c.Id, t => BikeModel(c, t)), c.Pos, c.Dir); PedalBike(c, Time.deltaTime * (Runner != null && !Runner.Paused ? Runner.SpeedMultiplier : 0f)); continue; }
                    var col = CarColours[c.Colour % CarColours.Length]; Place(Model("car/" + c.Id, t => CarModel(c.Id, col, t)), c.Pos, c.Dir);
                }
            foreach (var o in sim.Obstacles)
            {
                var e = o.Edge >= 0 && o.Edge < sim.RobotNet.Edges.Count ? sim.RobotNet.Edges[o.Edge] : null;
                var dir = e != null ? e.Pts[e.Pts.Count - 1] - e.Pts[0] : new System.Numerics.Vector2(1, 0);
                Place(Model(o, t => VanModel(o, t)), o.P, dir);
                if (System.Numerics.Vector2.Distance(o.P, eye) < 40) Tag(o, string.IsNullOrEmpty(o.Label) ? "OBSTACLE" : o.Label.ToUpper(), new Vector3(o.P.X, o.P.Y, -2.8f), new Color(0.75f, 0.25f, 0.02f), cam);
            }
            EndModels();
        }

        readonly HashSet<object> aliveSet = new HashSet<object>();
        const float PeopleDrawDistance = 160;   // [ASSUMPTION] m: first-person figures further away are hidden

        void EndModels()
        {
            List<object> gone = null;
            foreach (var kv in models) if (!modelUsed.Contains(kv.Key)) (gone ?? (gone = new List<object>())).Add(kv.Key);
            if (gone == null) return;
            // [UNITY CHANGE] one set per frame instead of a List.Contains per hidden model (750 people: was O(n²) every frame)
            aliveSet.Clear(); foreach (var p in Runner.Sim.Peds) aliveSet.Add(p); foreach (var r in Runner.Sim.Robots) aliveSet.Add(r); foreach (var o in Runner.Sim.Obstacles) aliveSet.Add(o);
            foreach (var k in gone)
            {
                // still in the simulation (e.g. back to overhead): keep and hide; removed from it: destroy
                bool alive = aliveSet.Contains(k);
                if (alive) { if (models[k].gameObject.activeSelf) models[k].gameObject.SetActive(false); }
                else { Destroy(models[k].gameObject); models.Remove(k); lamps.Remove(k); }
            }
        }

        public static readonly Color Meituan = new Color(0.85f, 0.60f, 0f), Eleme = new Color(0.09f, 0.47f, 1f);   // V6 company colours #d99a00 / #1677ff

        static Sprite Dot()
        {
            if (dot != null) return dot;
            const int S = 64; var tex = new Texture2D(S, S, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear };
            for (int y = 0; y < S; y++) for (int x = 0; x < S; x++) { float d = Vector2.Distance(new Vector2(x + .5f, y + .5f), new Vector2(S / 2f, S / 2f)); tex.SetPixel(x, y, new Color(1, 1, 1, Mathf.Clamp01(S / 2f - d))); }
            tex.Apply();
            return dot = Sprite.Create(tex, new Rect(0, 0, S, S), new Vector2(.5f, .5f), S);   // 1 world unit (1 m) across
        }

        // World scale (2026-12-02): every entity is drawn at its simulation size in metres, the same units as the roads and
        // sidewalks, so camera zoom scales everything together. (The earlier minimum on-screen size was removed: it made
        // robots and people look out of proportion to the streets when zoomed out.)

        SpriteRenderer Get(object key, Color c, float diameter, float z)
        {
            SpriteRenderer sr;
            if (!pool.TryGetValue(key, out sr)) { var go = new GameObject(key.ToString()); go.transform.SetParent(transform, false); sr = go.AddComponent<SpriteRenderer>(); sr.sprite = Dot(); pool[key] = sr; }
            used.Add(key); sr.color = c; sr.transform.localScale = Vector3.one * diameter; sr.sortingOrder = (int)(-z * 10);
            var p = sr.transform.position; sr.transform.position = new Vector3(p.x, p.y, z);
            return sr;
        }

        void LateUpdate()
        {
            var sim = Runner != null ? Runner.Sim : null; if (sim == null) return;
            used.Clear(); tagUsed.Clear();
            var cam = Camera.main; bool fp = cam != null && !cam.orthographic && Runner.View == ViewMode.FreeRoam;
            bool showTags = cam != null && cam.orthographic && cam.orthographicSize <= TagZoom;
            if (fp) { HideCars(); Draw3D(sim, cam); }   // first-person: 3D models (sprites hidden below: none marked used)
            else
            {
                modelUsed.Clear(); EndModels();
            }
            if (fp) { }
            else if (Runner.View == ViewMode.FreeRoam)
            {
                if (Runner.Player != null) Get("you", new Color(0.86f, 0.15f, 0.15f), 0.9f, -2.5f).transform.position = SimulationRunner.W(Runner.Player.Pos, -2.5f);
                DrawCars(sim);
                foreach (var p in sim.Peds)
                {
                    Get(p, p.Technician ? new Color(.98f, .45f, .09f) : p.Status.StartsWith("WAITING") ? new Color(.45f, .2f, .6f) : new Color(.16f, .18f, .24f), p.Radius * 2, -1).transform.position = SimulationRunner.W(p.Pos, -1);
                    if (p.Technician && showTags) Tag(p, "TECHNICIAN · " + TechState(p), SimulationRunner.W(p.Pos + new System.Numerics.Vector2(0, 0.9f)), new Color(0.8f, 0.35f, 0.03f));
                }
                foreach (var r in sim.Robots)
                {
                    var pos = r.Pos; if (PedestrianController.IsParked(r)) pos += Polyline2(r) * 1.6f;   // parked in the restaurant bay, beside the walkway
                    float d = r.Radius * 2;
                    Get(r, r.Company == "M" ? Meituan : Eleme, d, -2).transform.position = SimulationRunner.W(pos, -2);
                    // ring = state (V6): red fault / no link, teal waiting or yielding, white moving
                    bool wait = r.Status.Contains("WAIT") || r.Status.Contains("YIELD");
                    var ring = Faulty(r) ? new Color(0.86f, 0.15f, 0.15f) : r.OpCtl ? new Color(0.6f, 0.3f, 0.9f) : wait ? new Color(0.05f, 0.58f, 0.53f) : Color.white;
                    Get(r.Id + "/ring", ring, d * 1.3f, -1.9f).transform.position = SimulationRunner.W(pos, -1.9f);
                    if (showTags)
                    {
                        string st = PedestrianController.IsParked(r) ? "PARKED" : string.IsNullOrEmpty(r.Status) ? r.Life.ToString().ToUpper() : r.Status;
                        Tag(r.Id, r.Label + " · " + st, SimulationRunner.W(pos + new System.Numerics.Vector2(0, d * 0.95f + 0.6f)), wait ? new Color(0.03f, 0.45f, 0.42f) : new Color(0.12f, 0.13f, 0.16f));
                    }
                }
                foreach (var o in sim.Obstacles)
                {
                    Get(o, new Color(.98f, .45f, .09f), o.Radius * 2, -1.5f).transform.position = SimulationRunner.W(o.P, -1.5f);
                    if (showTags) Tag(o, string.IsNullOrEmpty(o.Label) ? "OBSTACLE" : o.Label.ToUpper(), SimulationRunner.W(o.P + new System.Numerics.Vector2(0, o.Radius + 0.7f)), new Color(0.75f, 0.25f, 0.02f));
                }
            }
            else
            {
                HideCars();   // the Grid knows robots only — no cars, no people. Robots, segments and blocks: GridView.cs
            }
            foreach (var kv in pool) kv.Value.enabled = used.Contains(kv.Key);
            foreach (var kv in tags) { bool on = tagUsed.Contains(kv.Key); if (kv.Value.gameObject.activeSelf != on) kv.Value.gameObject.SetActive(on); }
        }

        /// <summary>What the technician is doing, with a 10-step progress bar while repairing (read from the robot's Repair 0–1).</summary>
        static string TechState(Pedestrian p)
        {
            if (p.Leaving) return "REPAIR COMPLETED";
            if (!p.AtRobot) return "TRAVELING TO INCIDENT";
            float k = p.CrewFor != null ? p.CrewFor.Repair : -1;
            if (k < 0) return "ARRIVED";
            int n = Mathf.Clamp(Mathf.RoundToInt(k * 10), 0, 10);
            return "REPAIRING " + new string('■', n) + new string('□', 10 - n) + " " + Mathf.RoundToInt(k * 100) + " %";
        }

        static bool Faulty(Robot r) => !r.Connected || r.Tipped || r.Fault != null || r.Repair >= 0 || r.Status.Contains("FAULT");

        static System.Numerics.Vector2 Polyline2(Robot r) => STP.Core.Nav.Polyline.Left(r.Dir);
    }
}
