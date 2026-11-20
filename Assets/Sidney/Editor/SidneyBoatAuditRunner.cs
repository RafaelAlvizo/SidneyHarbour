using UnityEditor;
using UnityEditor.SceneManagement;

namespace SidneyHarbor.Editor
{
    /// <summary>Batch mode: open the town and enter play mode so runtime audits (-sidneyPlayerBoatAudit ...) run.</summary>
    public static class SidneyBoatAuditRunner
    {
        /// <summary>Batch mode: a Windows player of the town for the online test (Tools/test_online_on_d.ps1 -Scenario boats -Exe ...).</summary>
        public static void BuildPlayer()
        {
            var report = UnityEditor.BuildPipeline.BuildPlayer(new UnityEditor.BuildPlayerOptions
            {
                scenes = new[] { "Assets/Sidney/Scenes/Sidney.unity" },
                locationPathName = "LocalToolData/BoatsPlayer/SidneyHarbor.exe",
                target = UnityEditor.BuildTarget.StandaloneWindows64, options = UnityEditor.BuildOptions.None
            });
            EditorApplication.Exit(report.summary.result == UnityEditor.Build.Reporting.BuildResult.Succeeded ? 0 : 1);
        }

        public static void Run()
        {
            EditorSceneManager.OpenScene("Assets/Sidney/Scenes/Sidney.unity");
            EditorApplication.EnterPlaymode();
        }
    }
}
