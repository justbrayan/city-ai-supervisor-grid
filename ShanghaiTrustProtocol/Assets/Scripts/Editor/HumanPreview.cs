// Editor helper: STP → Preview Human Figures. Places every human role side by side in the open scene (Unity Y-up, facing
// the default Scene camera) so the team can check the figures — the interim placeholders, or their own designs once the
// prefabs are in Assets/Resources/Humans/ (HumanFigures picks them up). Delete the "Human figure preview" object after.
using System.Linq;
using STP.Unity;
using UnityEditor;
using UnityEngine;

namespace STP.EditorTools
{
    public static class HumanPreview
    {
        [MenuItem("STP/Preview Human Figures")]
        public static void Preview()
        {
            var old = GameObject.Find("Human figure preview"); if (old != null) Object.DestroyImmediate(old);
            var root = new GameObject("Human figure preview");
            var cast = new (HumanRole role, int seed)[] { (HumanRole.Pedestrian, 1), (HumanRole.Pedestrian, 2), (HumanRole.Pedestrian, 3), (HumanRole.Pedestrian, 4),
                (HumanRole.Pedestrian, 5), (HumanRole.RecoveryTechnician, 1), (HumanRole.GridOperator, 1) };
            for (int i = 0; i < cast.Length; i++)
            {
                var f = HumanFigures.Create(cast[i].role, cast[i].seed, root.transform);
                f.transform.localPosition = new Vector3(i * 0.9f, 0, 0);
                f.transform.GetChild(0).localRotation = Quaternion.Euler(0, 180, 0);   // Y-up, facing the Scene camera (−Z)
            }
            Selection.activeGameObject = root;
            var sv = SceneView.lastActiveSceneView;
            if (sv != null) { sv.orthographic = false; sv.LookAt(new Vector3(2.7f, 1.0f, 0), Quaternion.Euler(8, 0, 0), 4.2f); }
            Debug.Log("[STP] Human figure preview: " + cast.Length + " figures (pedestrians ×5, recovery technician, Grid operator)");
        }
    }
}

namespace STP.EditorTools
{
    /// <summary>[UNITY CHANGE 2026-12-03] STP → Render Character Check: renders the animated character (two pedestrians walking,
    /// one standing, a technician running and one working) to Temp/STPCharacterCheck.png, so the import, scale, outfits and
    /// poses can be checked without entering Play mode.</summary>
    public static class CharacterCheck
    {
        [UnityEditor.MenuItem("STP/Render Character Check")]
        public static void Render()
        {
            var root = new UnityEngine.GameObject("character check");
            var cast = new (STP.Unity.HumanRole role, int seed, float speed, double t)[] {
                (STP.Unity.HumanRole.Pedestrian, 1, 1.4f, 0.30), (STP.Unity.HumanRole.Pedestrian, 2, 1.4f, 0.85), (STP.Unity.HumanRole.Pedestrian, 3, 0f, 1.0),
                (STP.Unity.HumanRole.RecoveryTechnician, 4, 3.1f, 0.2), (STP.Unity.HumanRole.RecoveryTechnician, 5, 0f, 2.0), (STP.Unity.HumanRole.Pedestrian, 6, 1.9f, 0.55) };
            var sb = new System.Text.StringBuilder("[STP] Character check:");
            for (int i = 0; i < cast.Length; i++)
            {
                var f = STP.Unity.HumanFigures.Create(cast[i].role, cast[i].seed, root.transform);   // [2026-12-06] the restored block figure
                f.transform.position = new UnityEngine.Vector3(i * 1.1f, 0, 0); f.transform.rotation = UnityEngine.Quaternion.Euler(0, 0, i % 3 == 2 ? 0 : -90);   // facing the camera (−Y), every third side-on (+X)
                var m = f.GetComponent<STP.Unity.BlockWalker>(); float amp = cast[i].speed > 0.15f ? UnityEngine.Mathf.Min(m.MaxSwing, 0.14f + 0.17f * cast[i].speed) : 0; m.Pose((float)cast[i].t * 5f, amp, -1, cast[i].speed == 0 && cast[i].role == STP.Unity.HumanRole.RecoveryTechnician);
                float top = float.MinValue, bot = float.MaxValue; foreach (var r in f.GetComponentsInChildren<UnityEngine.Renderer>()) { top = UnityEngine.Mathf.Max(top, -r.bounds.min.z); bot = UnityEngine.Mathf.Min(bot, -r.bounds.max.z); }
                sb.Append(" " + cast[i].role + " " + cast[i].seed + ": height " + STP.Unity.HumanFigures.Height(cast[i].role, cast[i].seed).ToString("0.00") + " m, drawn " + bot.ToString("0.00") + "…" + top.ToString("0.00") + " m, swing " + (amp * UnityEngine.Mathf.Rad2Deg).ToString("0") + "°;");
            }
            var camGo = new UnityEngine.GameObject("check camera"); var cam = camGo.AddComponent<UnityEngine.Camera>();
            cam.clearFlags = UnityEngine.CameraClearFlags.SolidColor; cam.backgroundColor = new UnityEngine.Color(0.86f, 0.88f, 0.9f); cam.fieldOfView = 30;
            camGo.transform.position = new UnityEngine.Vector3(2.75f, -9.5f, -1.4f);
            camGo.transform.rotation = UnityEngine.Quaternion.LookRotation(new UnityEngine.Vector3(2.75f, 0, -0.9f) - camGo.transform.position, new UnityEngine.Vector3(0, 0, -1));
            var rt = new UnityEngine.RenderTexture(1400, 640, 24); cam.targetTexture = rt; cam.Render();
            UnityEngine.RenderTexture.active = rt; var tex = new UnityEngine.Texture2D(1400, 640, UnityEngine.TextureFormat.RGB24, false); tex.ReadPixels(new UnityEngine.Rect(0, 0, 1400, 640), 0, 0); tex.Apply();
            UnityEngine.RenderTexture.active = null; cam.targetTexture = null;
            System.IO.File.WriteAllBytes("Temp/STPCharacterCheck.png", tex.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(tex); rt.Release(); UnityEngine.Object.DestroyImmediate(rt); UnityEngine.Object.DestroyImmediate(camGo); UnityEngine.Object.DestroyImmediate(root);
            UnityEngine.Debug.Log(sb + " → Temp/STPCharacterCheck.png");
        }
    }
}

namespace STP.EditorTools
{
    /// <summary>[UNITY CHANGE 2026-12-03] STP → Render Street Views (Play mode): three eye-level views of the running map — a
    /// tower street, a low-rise lane-house street and a green spot — to Temp/STPView1..3.png, for checking facades, grass and
    /// flowers without driving the walker there.</summary>
    public static class StreetViews
    {
        [UnityEditor.MenuItem("STP/Render Street Views")]
        public static void Render()
        {
            var run = UnityEngine.Object.FindAnyObjectByType<STP.Unity.SimulationRunner>();
            if (!UnityEngine.Application.isPlaying || run == null || run.Sim == null) { UnityEngine.Debug.LogWarning("[STP] Street views: enter Play mode first."); return; }
            var sim = run.Sim; var map = sim.Map; var sb = new System.Text.StringBuilder("[STP] Street views:");
            System.Func<System.Numerics.Vector2, int, float, bool> near = (p, cls, r) => map.Buildings.Any(b => { STP.Core.Map.HeightSource s; int st; STP.Core.Map.BuildingHeights.Height(b, out s, out st); return (cls == 3 ? st >= 9 : st <= 3) && System.Numerics.Vector2.Distance(b.Centroid, p) < r; });
            var edges = sim.PedNet.Edges.Where(e => e.Kind == STP.Core.Nav.EdgeKind.Along && e.Length > 25).ToList();
            var picks = new System.Collections.Generic.List<(STP.Core.Nav.WalkEdge e, string what)>();
            var tower = edges.FirstOrDefault(e => near(STP.Core.Nav.Polyline.At(e.Pts, e.Length / 2, out _), 3, 30)); if (tower != null) picks.Add((tower, "towers"));
            var low = edges.FirstOrDefault(e => near(STP.Core.Nav.Polyline.At(e.Pts, e.Length / 2, out _), 1, 14) && e != tower); if (low != null) picks.Add((low, "low-rise"));
            var green = edges.OrderByDescending(e => { var m = STP.Core.Nav.Polyline.At(e.Pts, e.Length / 2, out _); return map.Flowers.Count(f => System.Numerics.Vector2.Distance(f.P, m) < 20) + map.Grass.Count(g => System.Numerics.Vector2.Distance(g.C, m) < 20) / 3; }).First(); picks.Add((green, "greenery"));
            var camGo = new UnityEngine.GameObject("view camera"); var cam = camGo.AddComponent<UnityEngine.Camera>(); cam.fieldOfView = 62; cam.nearClipPlane = 0.1f; cam.farClipPlane = 2000;
            cam.clearFlags = UnityEngine.CameraClearFlags.SolidColor; cam.backgroundColor = new UnityEngine.Color(0.78f, 0.85f, 0.92f); cam.cullingMask = ~0;
            for (int i = 0; i < picks.Count; i++)
            {
                var e = picks[i].e; System.Numerics.Vector2 d; var p = STP.Core.Nav.Polyline.At(e.Pts, e.Length * 0.3f, out d);
                var side = new System.Numerics.Vector2(-d.Y, d.X); var look = p + d * 10 + side * (i == 2 ? 0 : 4);
                if (i < 2) { var q = p + side * 6; if (!map.Buildings.Any(b => b.Contains(q) || System.Numerics.Vector2.Distance(b.Centroid, q) < 20)) look = p + d * 10 - side * 4; }
                camGo.transform.position = new UnityEngine.Vector3(p.X, p.Y, -1.7f);
                camGo.transform.rotation = UnityEngine.Quaternion.LookRotation(new UnityEngine.Vector3(look.X, look.Y, i == 0 ? -6f : -1.4f) - camGo.transform.position, new UnityEngine.Vector3(0, 0, -1));
                var rt = new UnityEngine.RenderTexture(1280, 720, 24); cam.targetTexture = rt; cam.Render();
                UnityEngine.RenderTexture.active = rt; var tex = new UnityEngine.Texture2D(1280, 720, UnityEngine.TextureFormat.RGB24, false); tex.ReadPixels(new UnityEngine.Rect(0, 0, 1280, 720), 0, 0); tex.Apply();
                UnityEngine.RenderTexture.active = null; cam.targetTexture = null;
                System.IO.File.WriteAllBytes("Temp/STPView" + (i + 1) + ".png", tex.EncodeToPNG()); UnityEngine.Object.Destroy(tex); rt.Release(); UnityEngine.Object.Destroy(rt);
                sb.Append(" " + (i + 1) + " " + picks[i].what + " at " + p.X.ToString("0") + "," + p.Y.ToString("0") + ";");
            }
            // [UNITY CHANGE 2026-12-05] view 4: the nearest moving bicycle, from behind and to its left (rider, wheels, heading)
            var bike = sim.Traffic != null ? sim.Traffic.Cars.Where(c => c.Bike).OrderByDescending(c => c.V).FirstOrDefault() : null;
            sb.Append(" [t " + sim.Time.ToString("0") + " s, " + (sim.Traffic != null ? sim.Traffic.CarCount + " cars, " + sim.Traffic.BikeCount + " bikes, cfg.Bikes " + sim.Cfg.Bikes : "no traffic") + "]");
            if (bike != null)
            {
                var d = bike.Dir; var left = new System.Numerics.Vector2(-d.Y, d.X); var p = bike.Pos - d * 3.2f + left * 2.2f;
                camGo.transform.position = new UnityEngine.Vector3(p.X, p.Y, -1.9f);
                camGo.transform.rotation = UnityEngine.Quaternion.LookRotation(new UnityEngine.Vector3(bike.Pos.X, bike.Pos.Y, -0.8f) - camGo.transform.position, new UnityEngine.Vector3(0, 0, -1));
                var rt = new UnityEngine.RenderTexture(1280, 720, 24); cam.targetTexture = rt; cam.Render();
                UnityEngine.RenderTexture.active = rt; var tex = new UnityEngine.Texture2D(1280, 720, UnityEngine.TextureFormat.RGB24, false); tex.ReadPixels(new UnityEngine.Rect(0, 0, 1280, 720), 0, 0); tex.Apply();
                UnityEngine.RenderTexture.active = null; cam.targetTexture = null;
                System.IO.File.WriteAllBytes("Temp/STPView4.png", tex.EncodeToPNG()); UnityEngine.Object.Destroy(tex); rt.Release(); UnityEngine.Object.Destroy(rt);
                sb.Append(" 4 bicycle " + bike.Id + " on " + bike.Seg.Id + (STP.Core.Sim.TrafficController.InBikeLane(bike) ? " (in its lane)" : "") + ";");
            }
            UnityEngine.Object.Destroy(camGo); UnityEngine.Debug.Log(sb.ToString());
        }
    }
}

namespace STP.EditorTools
{
    /// <summary>[UNITY CHANGE 2026-12-03] STP → Render Variety Check: 14 pedestrians (consecutive ids, as neighbours on a street),
    /// a technician, a person mid-kick beside a robot falling over, and an upright Meituan and Ele.me robot (the supplied
    /// delivery-robot model) → Temp/STPVarietyCheck.png. Logs each person's look.</summary>
    public static class VarietyCheck
    {
        [UnityEditor.MenuItem("STP/Render Variety Check")]
        public static void Render()
        {
            var root = new GameObject("variety check"); var sb = new System.Text.StringBuilder("[STP] Variety check:");
            for (int i = 0; i < 16; i++)
            {
                var role = i == 14 ? HumanRole.RecoveryTechnician : HumanRole.Pedestrian; int seed = 101 + i;
                var f = HumanFigures.Create(role, seed, root.transform);   // [2026-12-06] the restored block figure
                f.transform.position = new Vector3(i * 0.62f, i % 2 == 0 ? 0 : 0.9f, 0); f.transform.rotation = Quaternion.Euler(0, 0, i == 15 ? 0 : -90);
                var m = f.GetComponent<BlockWalker>(); m.Pose(0.6f + i * 0.9f, i % 3 == 0 ? 0 : Mathf.Min(m.MaxSwing, 0.14f + 0.17f * 1.35f), i == 15 ? 0.35 : -1, false);
                var k = AnimatedHumans.LookFor(role, seed);
                sb.Append(" [" + seed + (k.Fem ? " F " : " M ") + k.H.ToString("0.00") + " m sh " + k.Shoulder.ToString("0.00") + " hip " + k.Hip.ToString("0.00") + " girth " + k.Girth.ToString("0.00") + " " + k.HairStyle + " " + k.Lower + (k.Coat ? " coat" : "") + (k.ShortSleeves ? " short-sleeves" : "") + (k.Mask ? " mask" : "") + (k.Cap ? " cap" : "") + (k.Glasses ? " glasses" : "") + (k.Beard ? " beard" : "") + " " + k.Carry + "]");
            }
            int n = 0; STP.Core.Sim.Robot Rb(string co, float x, float y, float roll)
            {
                var r = new STP.Core.Sim.Robot { Id = 9000 + n, Label = co + "-0" + (++n), Company = co, Radius = 0.4f };
                Renderer lamp; var t = RobotModels.Create(r, co == "M" ? EntityRenderer.Meituan : EntityRenderer.Eleme, root.transform, out lamp);
                if (t == null) { Debug.LogWarning("[STP] Variety check: robot model missing"); return r; }
                t.position = new Vector3(x, y, 0); t.rotation = Quaternion.Euler(0, 0, roll < 0 ? 90 : 0); RobotModels.ApplyRoll(t, Mathf.Abs(roll), r.Radius * 0.78f);
                float top = float.MinValue; foreach (var rr in t.GetComponentsInChildren<Renderer>()) top = Mathf.Max(top, -rr.bounds.min.z);
                sb.Append(" [robot " + r.Label + " top " + top.ToString("0.00") + " m]"); return r;
            }
            Rb("E", 15 * 0.62f + 0.85f, 0.9f, -40);   // falling (40° of 82°) away from the kicker
            Rb("M", -1.1f, 0.2f, 0); Rb("E", -2.2f, 0.2f, 0); Rb("E", 11.3f, 0.4f, 82);
            var camGo = new GameObject("check camera"); var cam = camGo.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(0.86f, 0.88f, 0.9f); cam.fieldOfView = 28;
            var c = new Vector3(4.6f, 0.4f, -0.8f); camGo.transform.position = new Vector3(4.6f, -10.5f, -2.2f);
            camGo.transform.rotation = Quaternion.LookRotation(c - camGo.transform.position, new Vector3(0, 0, -1));
            var lightGo = new GameObject("check light"); var li = lightGo.AddComponent<Light>(); li.type = LightType.Directional; li.intensity = 1.1f; lightGo.transform.rotation = Quaternion.LookRotation(new Vector3(0.3f, 0.6f, 0.75f), new Vector3(0, 0, -1));
            var rt = new RenderTexture(1800, 640, 24); cam.targetTexture = rt; cam.Render();
            RenderTexture.active = rt; var tex = new Texture2D(1800, 640, TextureFormat.RGB24, false); tex.ReadPixels(new Rect(0, 0, 1800, 640), 0, 0); tex.Apply();
            RenderTexture.active = null; cam.targetTexture = null;
            System.IO.File.WriteAllBytes("Temp/STPVarietyCheck.png", tex.EncodeToPNG());
            Object.DestroyImmediate(tex); rt.Release(); Object.DestroyImmediate(rt); Object.DestroyImmediate(camGo); Object.DestroyImmediate(lightGo);
            Object.DestroyImmediate(root);
            Debug.Log(sb + " → Temp/STPVarietyCheck.png");
        }
    }
}
