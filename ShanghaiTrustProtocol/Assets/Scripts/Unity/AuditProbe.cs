// [UNITY CHANGE 2026-12-06] Release-audit probe. Inactive unless the player is started with  -stpAudit <report file>
// (or STP → Run Audit Probe in the Editor). It drives the real runner and renderers and writes measurements, then quits:
//   • frame rate / worst frames / memory at 60, 250, 750, 1,000 and 2,000 people in first-person, overhead and Protocol Grid views,
//     and whether people and robots keep moving (nothing is hidden or frozen for the measurement);
//   • memory and object counts across repeated Reset Simulation;
//   • every Protocol Test played to its end, then started again and left early (panel, scene, lock and duplicate checks);
//   • every error / exception logged while it ran.
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using STP.Core.Sim;
using UnityEngine;
using UnityEngine.Profiling;

namespace STP.Unity
{
    public sealed class AuditProbe : MonoBehaviour
    {
        public static string ReportPath;
        readonly StringBuilder log = new StringBuilder();
        readonly List<string> errors = new List<string>(); int errCount;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            var a = System.Environment.GetCommandLineArgs();
            int i = System.Array.IndexOf(a, "-stpAudit");
            if (i >= 0 && i + 1 < a.Length) ReportPath = a[i + 1];
            if (string.IsNullOrEmpty(ReportPath)) return;
            var go = new GameObject("AuditProbe"); DontDestroyOnLoad(go); go.AddComponent<AuditProbe>();
        }

        static SimulationRunner R => FindAnyObjectByType<SimulationRunner>();
        void Say(string s) { log.AppendLine(s); Debug.Log("[STP audit] " + s); Flush(); }
        void Flush() { try { System.IO.File.WriteAllText(ReportPath, log + "\nerrors logged: " + errCount + "\n" + string.Join("\n", errors)); } catch { } }

        void OnEnable() => Application.logMessageReceived += OnLog;
        void OnDisable() => Application.logMessageReceived -= OnLog;
        void OnLog(string msg, string stack, LogType t)
        {
            if (t != LogType.Error && t != LogType.Exception && t != LogType.Assert) return;
            errCount++; if (errors.Count < 25) errors.Add(t + ": " + msg.Split('\n')[0] + " | " + (stack ?? "").Split('\n').FirstOrDefault());
        }

        IEnumerator Start()
        {
            Application.runInBackground = true; QualitySettings.vSyncCount = 0; Application.targetFrameRate = -1;
            Say("STP audit " + System.DateTime.Now.ToString("yyyy-MM-dd HH:mm") + "  " + SystemInfo.deviceModel + " / " + SystemInfo.graphicsDeviceName + " / " + Screen.width + "×" + Screen.height + (Application.isEditor ? " (Editor)" : " (player)") + "; vSync off");
            yield return Wait(4);
            var r = R; Say("runner: " + (r != null) + ", runners " + FindObjectsByType<SimulationRunner>().Length + ", map segments " + r.Sim.Map.Segments.Count + ", people " + r.Sim.Peds.Count + ", robots " + r.Sim.Robots.Count + ", cars " + (r.Sim.Traffic?.Cars.Count ?? 0));
            r.RandomEvents = true;

            Say("\n== performance (real time 1×; people never hidden from the simulation) ==");
            foreach (int n in new[] { 60, 250, 750, 1000, 2000 })
            {
                r = R; int add = n - r.Sim.People.Count; if (add > 0) { float t0 = Time.realtimeSinceStartup; r.Sim.People.Add(add); Say(n + " people: spawned " + add + " in " + ((Time.realtimeSinceStartup - t0) * 1000).ToString("0") + " ms"); }
                yield return Wait(3);
                foreach (var v in new[] { "first-person", "overhead", "Protocol Grid" })
                {
                    r = R;
                    if (v == "first-person") { r.View = ViewMode.FreeRoam; if (!r.FirstPerson) r.ToggleFirstPerson(); }
                    if (v == "overhead") { r.View = ViewMode.FreeRoam; if (r.FirstPerson) r.ToggleFirstPerson(); }
                    if (v == "Protocol Grid") r.View = ViewMode.ProtocolGrid;
                    yield return Wait(1.5f);
                    yield return Measure(n + " people, " + v, 6);
                }
            }
            r = R; r.View = ViewMode.FreeRoam; if (!r.FirstPerson) r.ToggleFirstPerson();

            Say("\n== Reset Simulation ×4 (leaks / duplicates) ==");
            for (int k = 0; k < 4; k++)
            {
                R.ResetSimulation(R.Seed); yield return Wait(3);
                System.GC.Collect();
                Say("after reset " + (k + 1) + ": runners " + FindObjectsByType<SimulationRunner>().Length + ", people " + R.Sim.Peds.Count + ", meshes " + Resources.FindObjectsOfTypeAll<Mesh>().Length + ", materials " + Resources.FindObjectsOfTypeAll<Material>().Length + ", game objects " + FindObjectsByType<Transform>().Length + ", allocated " + Mb(Profiler.GetTotalAllocatedMemoryLong()) + ", mono " + Mb(System.GC.GetTotalMemory(false)));
            }

            Say("\n== Protocol Tests (played in the real runner; demos are scripted incl. the operator's request) ==");
            foreach (var d in ProtocolDemos.All)
            {
                for (int rep = 0; rep < 2; rep++)
                {
                    R.StartScene(d.Id, true, ViewMode.FreeRoam); yield return null; yield return null;
                    r = R; float t0 = Time.realtimeSinceStartup;
                    bool locked = r.Locked, panel = Hud.DemoOpen;
                    while (R != null && R.Scene != null && !R.Scene.Done && Time.realtimeSinceStartup - t0 < 60) yield return null;
                    r = R; var res = r.Scene?.Result;
                    Say(d.Id + (rep == 0 ? " " : " replay ") + ": " + (res == null ? "NOT FINISHED in 60 s real time" : (res.Goal ? "GOAL MET" : "goal NOT met") + " at " + res.EndT.ToString("0.0") + " s sim — " + res.Ending) + "; locked " + locked + ", panel " + panel + ", sim t " + (r.Sim.Time).ToString("0.0") + ", people " + r.Sim.Peds.Count + ", robots " + r.Sim.Robots.Count);
                    if (d.Id == "knockdown" && res != null) Say("   knockdown: knocked " + res.KnockT.ToString("0.0") + " s, requested " + res.Requested + ", technician arrived " + res.TechArriveT.ToString("0.0") + " s, upright " + res.UprightT.ToString("0.0") + " s, moving again " + res.MovingAgain + ", technician leaving " + res.TechLeft);
                    r.EndDemo(rep == 1); yield return null; yield return null;
                }
                // early exit: start, leave after 5 s, check nothing of the demo is left, start the next one straight away
                R.StartScene(d.Id, true, ViewMode.FreeRoam); yield return Wait(5);
                R.EndDemo(false); yield return null; yield return null;
                r = R; var runners = FindObjectsByType<SimulationRunner>().Length;
                Say("   early exit " + d.Id + ": scene " + (r.Scene == null ? "cleared" : "STILL SET") + ", panel " + (Hud.DemoOpen ? "STILL OPEN" : "closed") + ", locked " + r.Locked + ", runners " + runners + ", console " + Hud.ConsoleOpen + ", sandbox " + Hud.SandboxOpen + ", sim t " + r.Sim.Time.ToString("0.0") + ", demo people left " + r.Sim.Peds.Count(p => p.Technician));
            }
            yield return Wait(2);
            Say("\nback in Free Roam: runners " + FindObjectsByType<SimulationRunner>().Length + ", sim t " + R.Sim.Time.ToString("0.0") + ", allocated " + Mb(Profiler.GetTotalAllocatedMemoryLong()) + ", meshes " + Resources.FindObjectsOfTypeAll<Mesh>().Length);
            Say("done");
            if (!Application.isEditor) Application.Quit();
#if UNITY_EDITOR
            else UnityEditor.EditorApplication.isPlaying = false;
#endif
        }

        static IEnumerator Wait(float s) { float t = Time.realtimeSinceStartup + s; while (Time.realtimeSinceStartup < t) yield return null; }
        static string Mb(long b) => (b / (1024.0 * 1024)).ToString("0") + " MB";

        IEnumerator Measure(string what, float secs)
        {
            var r = R; var ft = new List<float>();
            var p0 = r.Sim.Peds.ToDictionary(p => p, p => p.Pos); var b0 = r.Sim.Robots.Where(x => !x.Gone).ToDictionary(x => x, x => x.Pos); double s0 = r.Sim.Time;
            float end = Time.realtimeSinceStartup + secs;
            while (Time.realtimeSinceStartup < end) { yield return null; ft.Add(Time.unscaledDeltaTime * 1000); }
            r = R; ft.Sort(); float avg = ft.Average();
            int pm = r.Sim.Peds.Count(p => p0.ContainsKey(p) && System.Numerics.Vector2.Distance(p0[p], p.Pos) > 1.5f), pc = r.Sim.Peds.Count(p => p0.ContainsKey(p));
            int bm = r.Sim.Robots.Count(x => b0.ContainsKey(x) && !x.Gone && System.Numerics.Vector2.Distance(b0[x], x.Pos) > 1.5f);
            Say(string.Format("  {0,-30} {1,5:0} fps avg, frame ms median {2,5:0.0} p95 {3,5:0.0} max {4,6:0.0}; frames > 50 ms {5}; sim {6:0.0} s in {7:0} s real; people moved {8}/{9}, robots moved {10}/{11}; allocated {12}, mono {13}",
                what, 1000 / avg, ft[ft.Count / 2], ft[(int)(ft.Count * 0.95)], ft[ft.Count - 1], ft.Count(f => f > 50), r.Sim.Time - s0, secs, pm, pc, bm, b0.Count, Mb(Profiler.GetTotalAllocatedMemoryLong()), Mb(System.GC.GetTotalMemory(false))));
        }
    }
}
