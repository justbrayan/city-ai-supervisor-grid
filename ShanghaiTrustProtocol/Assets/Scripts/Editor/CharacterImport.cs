// [UNITY CHANGE 2026-12-03] Import settings for the supplied human character (Assets/Resources/Characters/):
//   Person.fbx  — the character (Mixamo "T-Pose" export: skinned mesh + skeleton, no textures / materials)
//   Walk.fbx, Run.fbx, Idle.fbx, Kick.fbx — animation-only exports on the same Mixamo skeleton ("mixamo.com" take)
// All five are imported as Humanoid (each builds its avatar from its own copy of the skeleton, so the clips retarget onto
// Person). Walk / Run / Idle loop; Kick plays once. Root rotation and height are baked into the pose; the forward (XZ) root
// motion is NOT baked, so with Animator.applyRootMotion off the figure walks in place and the simulation moves it — the
// clip's average speed is then used to match the step rate to the real walking speed (no sliding). Materials are not
// imported: STP.Unity.AnimatedHumans gives every figure its own clothing colours (hi-vis orange for technicians).
// Bump GetVersion() after changing anything here so Unity re-imports the files; STP → Reimport Characters does it by hand.
using System.IO;
using UnityEditor;

namespace STP.EditorTools
{
    public sealed class CharacterImport : AssetPostprocessor
    {
        public const string Dir = "Assets/Resources/Characters/";
        public override uint GetVersion() => 2;

        static bool Ours(string path) => path.Replace('\\', '/').StartsWith(Dir) && path.EndsWith(".fbx", System.StringComparison.OrdinalIgnoreCase);

        void OnPreprocessModel()
        {
            if (!Ours(assetPath)) return;
            var mi = (ModelImporter)assetImporter; string name = Path.GetFileNameWithoutExtension(assetPath);
            mi.animationType = ModelImporterAnimationType.Human;
            mi.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
            mi.importAnimation = name != "Person";
            mi.materialImportMode = ModelImporterMaterialImportMode.None;
            mi.importCameras = false; mi.importLights = false; mi.importBlendShapes = false; mi.importVisibility = false;
            mi.useFileScale = true; mi.globalScale = 1f;
        }

        void OnPreprocessAnimation()
        {
            if (!Ours(assetPath)) return;
            var mi = (ModelImporter)assetImporter; string name = Path.GetFileNameWithoutExtension(assetPath);
            if (name == "Person") return;
            bool loop = name != "Kick";
            var clips = mi.defaultClipAnimations;
            foreach (var c in clips)
            {
                c.name = name; c.loopTime = loop; c.loopPose = loop;
                c.lockRootRotation = true; c.keepOriginalOrientation = true;     // no drifting heading
                c.lockRootHeightY = true; c.keepOriginalPositionY = true;        // feet stay on the ground
                c.lockRootPositionXZ = false; c.keepOriginalPositionXZ = true;   // forward motion stays root motion (walk in place)
            }
            mi.clipAnimations = clips;
        }

        /// <summary>Logs what was imported: avatar validity, clip names / lengths / loop / ground speed, and the character height.</summary>
        [MenuItem("STP/Verify Characters")]
        public static void Verify()
        {
            var sb = new System.Text.StringBuilder("[STP] Characters:");
            var person = AssetDatabase.LoadAssetAtPath<UnityEngine.GameObject>(Dir + "Person.fbx");
            if (person == null) sb.Append(" Person.fbx MISSING");
            else
            {
                var an = person.GetComponent<UnityEngine.Animator>(); float bh = 0; int tris = 0, subs = 0;
                foreach (var r in person.GetComponentsInChildren<UnityEngine.SkinnedMeshRenderer>()) { bh = UnityEngine.Mathf.Max(bh, r.bounds.max.y); if (r.sharedMesh != null) { tris += r.sharedMesh.triangles.Length / 3; subs += r.sharedMesh.subMeshCount; } }
                var inst = (UnityEngine.GameObject)UnityEngine.Object.Instantiate(person); var ia = inst.GetComponent<UnityEngine.Animator>();
                foreach (var r in inst.GetComponentsInChildren<UnityEngine.SkinnedMeshRenderer>()) sb.Append(" [instance bounds " + r.bounds.size.ToString("F3") + ", mesh bounds " + (r.sharedMesh != null ? r.sharedMesh.bounds.size.ToString("F3") : "-") + ", lossyScale " + r.transform.lossyScale.ToString("F3") + "]");
                if (ia != null && ia.isHuman) { var hd = ia.GetBoneTransform(UnityEngine.HumanBodyBones.Head); var ft = ia.GetBoneTransform(UnityEngine.HumanBodyBones.LeftFoot); sb.Append(" head y " + hd.position.y.ToString("F3") + ", foot y " + ft.position.y.ToString("F3") + ", humanScale " + ia.humanScale.ToString("F3") + ", root scale " + inst.transform.localScale.ToString("F3") + ";"); }
                UnityEngine.Object.DestroyImmediate(inst);
                sb.Append(" Person avatar " + (an != null && an.avatar != null ? (an.avatar.isValid && an.avatar.isHuman ? "valid humanoid" : "INVALID") : "none") + ", height " + bh.ToString("0.00") + " m, " + tris + " triangles, " + subs + " sub-meshes;");
            }
            foreach (var f in new[] { "Idle", "Walk", "Run", "Kick" })
                foreach (var o in AssetDatabase.LoadAllAssetsAtPath(Dir + f + ".fbx"))
                    if (o is UnityEngine.AnimationClip c && !c.name.StartsWith("__preview__"))
                        sb.Append(" " + f + ": clip '" + c.name + "' " + c.length.ToString("0.00") + " s, loop " + c.isLooping + ", humanMotion " + c.humanMotion + ", ground speed " + c.averageSpeed.magnitude.ToString("0.00") + ";");
            UnityEngine.Debug.Log(sb.ToString());
        }

        [MenuItem("STP/Reimport Characters")]
        public static void Reimport()
        {
            foreach (var f in new[] { "Person", "Walk", "Run", "Idle", "Kick" })
                AssetDatabase.ImportAsset(Dir + f + ".fbx", ImportAssetOptions.ForceUpdate);
            UnityEngine.Debug.Log("[STP] Characters re-imported (Humanoid; Walk / Run / Idle looping, Kick once).");
        }
    }
}
