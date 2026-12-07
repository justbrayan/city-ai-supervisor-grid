// [UNITY CHANGE 2026-12-06] Browser (WebGL) build for the public website. Same scene, same simulation; only delivery differs:
//   • the map JSON in StreamingAssets/Map is copied to Assets/Resources/MapData for the build (WebGL cannot read StreamingAssets
//     as files; SimulationRunner.LoadSources reads Resources there) and removed again afterwards, so the project stays as it was;
//   • gzip compression with the decompression fallback, because static hosts such as GitHub Pages cannot set the
//     Content-Encoding headers Unity's compressed files otherwise need (Unity Manual: "Deploy a Web application").
// Output: ../../Builds/WebGL (outside the Unity project, ignored by git). Report: Temp/STPBuildWebGL.txt.
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace STP.EditorTools
{
    public static class BuildWebGL
    {
        const string Scene = "Assets/Scenes/FirstSlice.unity";
        const string Tmp = "Assets/Resources/MapData";

        [MenuItem("STP/Build WebGL (browser)")]
        public static void Build()
        {
            var lines = new System.Collections.Generic.List<string>();
            string report = Path.Combine(Application.dataPath, "../Temp/STPBuildWebGL.txt");
            if (!BuildPipeline.IsBuildTargetSupported(BuildTargetGroup.WebGL, BuildTarget.WebGL))
            {
                File.WriteAllText(report, "result Failed: WebGL Build Support module is not installed");
                Debug.LogError("[STP] WebGL Build Support is not installed (Unity Hub → Installs → Add modules)."); return;
            }
            bool made = !AssetDatabase.IsValidFolder(Tmp);
            try
            {
                if (made) AssetDatabase.CreateFolder("Assets/Resources", "MapData");
                foreach (var f in Directory.GetFiles(Path.Combine(Application.dataPath, "StreamingAssets/Map"), "*.json"))
                    File.Copy(f, Path.Combine(Tmp, Path.GetFileName(f)), true);
                AssetDatabase.Refresh();

                PlayerSettings.WebGL.compressionFormat = WebGLCompressionFormat.Gzip;
                PlayerSettings.WebGL.decompressionFallback = true;
                PlayerSettings.WebGL.dataCaching = true;
                PlayerSettings.WebGL.nameFilesAsHashes = true;   // new file names per build, so browsers never keep an old build (2026-12-07)
                PlayerSettings.WebGL.exceptionSupport = WebGLExceptionSupport.ExplicitlyThrownExceptionsOnly;
                string prevTemplate = PlayerSettings.WebGL.template;
                PlayerSettings.WebGL.template = "PROJECT:STP";   // Assets/WebGLTemplates/STP: full-window page (2026-12-07)

                string outDir = Path.GetFullPath(Path.Combine(Application.dataPath, "../../Builds/WebGL"));
                var rep = BuildPipeline.BuildPlayer(new BuildPlayerOptions
                {
                    scenes = new[] { Scene }, locationPathName = outDir, target = BuildTarget.WebGL, options = BuildOptions.None,
                });
                PlayerSettings.WebGL.template = prevTemplate;
                var s = rep.summary;
                lines.Add($"result {s.result}  errors {s.totalErrors}  warnings {s.totalWarnings}  size {s.totalSize / (1024 * 1024)} MB  time {s.totalTime}");
                lines.Add("output " + outDir);
                foreach (var step in rep.steps)
                    foreach (var m in step.messages.Where(m => m.type != LogType.Log))
                        lines.Add($"{m.type}: {m.content.Split('\n')[0]}");
            }
            finally
            {
                if (made) AssetDatabase.DeleteAsset(Tmp);
                else foreach (var f in Directory.GetFiles(Path.Combine(Application.dataPath, "StreamingAssets/Map"), "*.json"))
                        AssetDatabase.DeleteAsset(Tmp + "/" + Path.GetFileName(f));
                AssetDatabase.Refresh();
                File.WriteAllLines(report, lines);
                Debug.Log("[STP] WebGL build: " + (lines.Count > 0 ? lines[0] : "no result"));
            }
        }
    }
}
