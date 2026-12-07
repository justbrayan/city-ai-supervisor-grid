// Editor helper: builds and saves the first-slice scene (menu STP → Create First Slice Scene, or batch mode:
//   Unity -batchmode -quit -projectPath ShanghaiTrustProtocol -executeMethod STP.EditorTools.SceneBuilder.CreateFirstSliceScene)
using STP.Unity;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace STP.EditorTools
{
    public static class SceneBuilder
    {
        public const string ScenePath = "Assets/Scenes/FirstSlice.unity";

        [MenuItem("STP/Create First Slice Scene")]
        public static void CreateFirstSliceScene()
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var cam = new GameObject("Main Camera", typeof(Camera), typeof(CameraController)); cam.tag = "MainCamera";
            var c = cam.GetComponent<Camera>(); c.orthographic = false; c.fieldOfView = 70; c.transform.position = new Vector3(0, 0, -50);   // CameraController: first-person in Free Roam, overhead on [O] / Protocol Grid
            new GameObject("Simulation", typeof(SimulationRunner));
            EditorSceneManager.SaveScene(scene, ScenePath);
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };
            Debug.Log("[STP] Saved " + ScenePath);
        }
    }
}
