using System;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using SidneyHarbor.Game;

namespace SidneyHarbor.EditorTools
{
    /// <summary>Town Planner editor helpers.  dev.cmd runs dev mode in the game build; Launch is kept for running the
    /// planner in editor Play mode from a command line (-executeMethod ...Launch with -sidneyTownPlanner and
    /// -sidneySaveDir; -sidneyQuitAfterTest exits after the self test).  The scene is never saved by it.</summary>
    [InitializeOnLoad]
    public static class SidneyTownPlannerLaunch
    {
        const string Scene = "Assets/Sidney/Scenes/Sidney.unity";
        static bool QuitAfterTest => Environment.GetCommandLineArgs().Contains("-sidneyQuitAfterTest");

        static SidneyTownPlannerLaunch()
        {
            if (QuitAfterTest) EditorApplication.update += WatchTest;
        }

        public static void Launch()
        {
            if (!SidPlanner.Requested) { Debug.LogWarning("TOWN_PLANNER launch without -sidneyTownPlanner: use dev.cmd"); return; }
            // after the editor has finished importing / compiling
            EditorApplication.delayCall += () =>
            {
                if (EditorApplication.isPlayingOrWillChangePlaymode) return;
                if (EditorApplication.isCompiling) { Launch(); return; }
                EditorSceneManager.OpenScene(Scene, OpenSceneMode.Single);
                Debug.Log("TOWN_PLANNER entering Play mode on " + Scene);
                EditorApplication.EnterPlaymode();
            };
        }

        static double testDeadline;
        static void WatchTest()
        {
            if (testDeadline == 0) testDeadline = EditorApplication.timeSinceStartup + 1500;
            if (SidPlannerSelfTest.Finished)
            {
                int code = SidPlannerSelfTest.ExitCode;
                EditorApplication.update -= WatchTest;
                Debug.Log("TOWN_PLANNER self test finished with exit code " + code);
                EditorApplication.delayCall += () => EditorApplication.Exit(code);
            }
            else if (EditorApplication.timeSinceStartup > testDeadline)
            {
                EditorApplication.update -= WatchTest;
                Debug.LogError("TOWN_PLANNER self test timed out");
                EditorApplication.Exit(3);
            }
        }

        [MenuItem("Sidney Harbor/Town Planner/How to launch")]
        static void HowTo()
        {
            EditorUtility.DisplayDialog("Town Planner",
                "Dev mode runs inside the game build, not the editor:\n\n" +
                "  run  dev.cmd  in the project folder\n\n" +
                "It rebuilds Builds/Windows once (hidden Unity) when the build is older than dev mode.\n" +
                "dev.cmd new   starts with the lots vacant (new life)\n" +
                "dev.cmd test  runs the automated check and quits\n\n" +
                "Proposals and exports: Reports/Sidney/TownPlanner. Guide: Docs/TOWN_PLANNER.md", "OK");
        }

        [MenuItem("Sidney Harbor/Town Planner/Open proposals folder")]
        static void OpenFolder()
        {
            var dir = System.IO.Path.GetFullPath("Reports/Sidney/TownPlanner");
            System.IO.Directory.CreateDirectory(dir);
            EditorUtility.RevealInFinder(dir);
        }
    }
}
