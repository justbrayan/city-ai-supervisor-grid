// [UNITY CHANGE 2026-12-03] Import settings for the supplied delivery-robot model (Assets/Resources/Robots/DeliveryBot.fbx,
// Blender export: body, lid, antenna, six wheels on three axles; materials orange / white / black / dark_gray, no textures).
// A static prop: no animation, no rig, no cameras / lights. Materials are kept by NAME only (STP.Unity.RobotModels replaces
// them at run time: "orange" becomes the company colour — Meituan yellow / Ele.me blue — the rest keep their neutral tones).
// STP → Verify Robot Model logs its size, parts and material names (used to fit it to the simulation's 0.76 m robot).
using UnityEditor;
using UnityEngine;

namespace STP.EditorTools
{
    public sealed class RobotImport : AssetPostprocessor
    {
        public const string Path = "Assets/Resources/Robots/DeliveryBot.fbx";
        public override uint GetVersion() => 1;

        void OnPreprocessModel()
        {
            if (!assetPath.Replace('\\', '/').StartsWith("Assets/Resources/Robots/")) return;
            var mi = (ModelImporter)assetImporter;
            mi.animationType = ModelImporterAnimationType.None; mi.importAnimation = false;
            mi.importCameras = false; mi.importLights = false; mi.importBlendShapes = false; mi.importVisibility = false;
            mi.materialImportMode = ModelImporterMaterialImportMode.ImportViaMaterialDescription;   // names only; replaced at run time
            mi.useFileScale = true; mi.globalScale = 1f; mi.isReadable = false;
        }

        [MenuItem("STP/Verify Robot Model")]
        public static void Verify()
        {
            var go = AssetDatabase.LoadAssetAtPath<GameObject>(Path);
            if (go == null) { Debug.Log("[STP] Robot model: " + Path + " MISSING"); return; }
            var inst = (GameObject)Object.Instantiate(go); var sb = new System.Text.StringBuilder("[STP] Robot model:");
            var b = new Bounds(); bool first = true; int tris = 0;
            foreach (var r in inst.GetComponentsInChildren<Renderer>()) { if (first) { b = r.bounds; first = false; } else b.Encapsulate(r.bounds); }
            sb.Append(" bounds centre " + b.center.ToString("F3") + " size " + b.size.ToString("F3") + ";");
            foreach (var t in inst.GetComponentsInChildren<Transform>())
            {
                var mf = t.GetComponent<MeshFilter>(); var mr = t.GetComponent<MeshRenderer>(); if (mf == null || mr == null) continue;
                tris += mf.sharedMesh != null ? mf.sharedMesh.triangles.Length / 3 : 0;
                sb.Append(" [" + t.name + " at " + mr.bounds.center.ToString("F3") + " size " + mr.bounds.size.ToString("F3") + " mats " + string.Join("/", System.Array.ConvertAll(mr.sharedMaterials, m => m != null ? m.name : "-")) + "]");
            }
            sb.Append(" triangles " + tris);
            Object.DestroyImmediate(inst); Debug.Log(sb.ToString());
        }
    }
}
