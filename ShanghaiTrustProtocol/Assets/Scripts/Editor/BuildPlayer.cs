// [UNITY CHANGE 2026-12-06] Release check: builds the macOS standalone player from the FirstSlice scene and writes a short report
// (result, size, errors / warnings) to Temp/STPBuild.txt. Also makes sure the scene is in the build list (it was empty on disk).
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace STP.EditorTools
{
    public static class BuildPlayer
    {
        const string Scene = "Assets/Scenes/FirstSlice.unity";

        [MenuItem("STP/Build macOS Player")]
        public static void BuildMac()
        {
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(Scene, true) };
            AssetDatabase.SaveAssets();
            string outDir = System.Environment.GetEnvironmentVariable("STP_BUILD_DIR");
            if (string.IsNullOrEmpty(outDir)) outDir = Path.GetFullPath(Path.Combine(Application.dataPath, "../../Builds"));
            var opts = new BuildPlayerOptions
            {
                scenes = new[] { Scene },
                locationPathName = Path.Combine(outDir, "ShanghaiTrustProtocol.app"),
                target = BuildTarget.StandaloneOSX,
                options = BuildOptions.None,
            };
            var rep = BuildPipeline.BuildPlayer(opts);
            var s = rep.summary;
            var lines = new System.Collections.Generic.List<string>
            {
                $"result {s.result}  errors {s.totalErrors}  warnings {s.totalWarnings}  size {s.totalSize / (1024 * 1024)} MB  time {s.totalTime}",
                "output " + s.outputPath,
            };
            foreach (var step in rep.steps)
                foreach (var m in step.messages.Where(m => m.type != LogType.Log))
                    lines.Add($"{m.type}: {m.content.Split('\n')[0]}");
            File.WriteAllLines(Path.Combine(Application.dataPath, "../Temp/STPBuild.txt"), lines);
            Debug.Log("[STP] Build: " + lines[0]);
        }
    }
}
