// [UNITY CHANGE 2026-12-03] The supplied delivery-robot model (Resources/Robots/DeliveryBot.fbx: body, lid, antenna, six wheels;
// Y up, front +X, 0.50 × 0.50 m, antenna tip 0.77 m) fitted to a simulation robot:
//   • scaled so its length matches the simulation body (2 × Radius), turned so model-up is the world's up (−Z), front along heading;
//   • materials replaced by name: "white" (shell) → company colour (Meituan yellow #d99a00 / Ele.me blue #1677ff), the lid a lighter
//     tint of it, the antenna tip ("orange") → company colour, "dark_gray" / "black" keep neutral chassis / tyre tones;
//   • a state lamp on the lid (the renderer colours it).
// Also the fall / righting pose: the robot rolls about its heading, pivoting on the lower side edge it falls onto (no model swap).
// Falls in 0.6 s, accelerating like a body under gravity; righting over RobotController.UprightS (1.2 s), smoothly.
// Returns null when the model is missing, so the renderer keeps its box figure.
using STP.Core.Sim;
using UnityEngine;

namespace STP.Unity
{
    public static class RobotModels
    {
        public const float FallS = 0.6f;
        const float ModelLength = 0.50f;   // metres along +X in the file
        static GameObject prefab; static bool tried;
        public static bool Available { get { if (!tried) { tried = true; prefab = Resources.Load<GameObject>("Robots/DeliveryBot"); } return prefab != null; } }

        /// <summary>Builds the robot under `parent`; `lamp` is the state lamp's renderer. Null if the model is unavailable.</summary>
        public static Transform Create(Robot r, Color company, Transform parent, out Renderer lamp)
        {
            lamp = null; if (!Available) return null;
            var root = new GameObject("robot " + r.Label).transform; root.SetParent(parent, false);
            var m = Object.Instantiate(prefab, root, false).transform; m.name = "DeliveryBot";
            float s = r.Radius * 2 / ModelLength;
            // file Y-up → world −Z up; file +X stays the heading; file +Z (".L") → left (+Y). The import's own root rotation / scale
            // (Blender axis and unit conversion) are kept underneath.
            m.localRotation = Quaternion.Euler(-90, 0, 0) * prefab.transform.localRotation;
            m.localPosition = Vector3.zero; m.localScale = prefab.transform.localScale * s;
            var lid = Color.Lerp(company, Color.white, 0.45f);
            foreach (var mr in m.GetComponentsInChildren<MeshRenderer>())
            {
                var src = mr.sharedMaterials; var dst = new Material[src.Length];
                for (int i = 0; i < src.Length; i++)
                {
                    string n = src[i] != null ? src[i].name.ToLowerInvariant() : "";
                    Color c = n.Contains("orange") ? company
                            : n.Contains("white") ? (mr.name == "lid" ? lid : company)
                            : n.Contains("black") ? new Color(0.07f, 0.07f, 0.08f)
                            : new Color(0.22f, 0.23f, 0.25f);   // dark_gray chassis, axles, hubs
                    dst[i] = HumanFigures.Mat(c);
                }
                mr.sharedMaterials = dst; mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            }
            // state lamp on the lid, towards the front (lid top ≈ 0.43 m in the file)
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube); if (Application.isPlaying) Object.Destroy(go.GetComponent<Collider>()); else Object.DestroyImmediate(go.GetComponent<Collider>());
            go.name = "lamp"; go.transform.SetParent(root, false);
            go.transform.localPosition = new Vector3(0.17f * s, 0, -0.44f * s); go.transform.localScale = new Vector3(0.07f, 0.07f, 0.03f) * s;
            lamp = go.GetComponent<MeshRenderer>(); lamp.sharedMaterial = HumanFigures.Mat(Color.white);
            return root;
        }

        /// <summary>Current roll (degrees) of robot r: the fall from TipT, the righting from UprightT, else the resting tilt.</summary>
        public static float Roll(Robot r, double now)
        {
            if (r.Tipped)
            {
                float k = Mathf.Clamp01((float)(now - r.TipT) / FallS);
                return r.TipAngle * k * k;   // accelerating fall
            }
            double u = now - r.UprightT;
            if (u >= 0 && u < RobotController.UprightS)
            {
                float k = Mathf.Clamp01((float)(u / RobotController.UprightS)); k = k * k * (3 - 2 * k);
                return r.UprightFrom * (1 - k);
            }
            return 0;
        }

        /// <summary>Rolls `t` (already placed upright at its position and heading) by `deg` about its heading, pivoting on its
        /// right-hand lower edge (half-width `halfW` m), so the robot falls onto that side instead of spinning about its centre.</summary>
        public static void ApplyRoll(Transform t, float deg, float halfW)
        {
            if (deg <= 0.01f) return;
            var pivot = new Vector3(0, -halfW, 0);   // local: right side, ground level
            var baseRot = t.rotation; var p0 = t.position;
            var rot = baseRot * Quaternion.Euler(-deg, 0, 0);   // left side rises: rolls onto the right side
            t.rotation = rot; t.position = p0 + baseRot * pivot - rot * pivot;
        }
    }
}
