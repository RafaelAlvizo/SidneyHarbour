using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using SidneyHarbor.Game;
using Object = UnityEngine.Object;

namespace SidneyHarbor.EditorTools
{
    /// <summary>Apply focused passes to the saved scene, never regenerate the established town.</summary>
    public static class SidneyTownOverhaul
    {
        const string Scene = "Assets/Sidney/Scenes/Sidney.unity";
        const string Reports = "Reports/Sidney/TownOverhaul";
        internal static string[] BeaconBuildings() => new[] { "Storybook buildings", "Cozy buildings" }
            .Select(GameObject.Find).Where(g => g)
            .SelectMany(g => g.transform.Cast<Transform>())
            .Where(t => Mathf.Abs(t.position.z) < 55)
            .Select(t => t.parent.name + "/" + t.name + " " + t.position.ToString("F4") + " " +
                t.rotation.ToString("F4") + " " + t.localScale.ToString("F4"))
            .OrderBy(s => s, StringComparer.Ordinal).ToArray();

        public static void Inspect()
        {
            EditorSceneManager.OpenScene(Scene);
            Directory.CreateDirectory(Reports);
            SidneyTownEnvironment.Inspect();
            string path = Reports + "/beacon-buildings-before.txt";
            if (!File.Exists(path)) File.WriteAllLines(path, BeaconBuildings());
        }

        public static void Environment()
        {
            var scene = EditorSceneManager.OpenScene(Scene);
            SidneyTownEnvironment.Apply();
            var before = File.ReadAllLines(Reports + "/beacon-buildings-before.txt");
            var after = BeaconBuildings();
            File.WriteAllLines(Reports + "/beacon-buildings-after.txt", after);
            if (!before.SequenceEqual(after)) throw new InvalidOperationException("Beacon building transforms changed; scene has not been saved.");
            EditorSceneManager.MarkSceneDirty(scene); EditorSceneManager.SaveScene(scene); AssetDatabase.SaveAssets();
            File.WriteAllText(Reports + "/beacon-preservation.txt", "PASS " + after.Length + " Beacon building transforms unchanged.\n");
        }

        public static void Navigation()
        {
            var scene = EditorSceneManager.OpenScene(Scene);
            SidneyHousing.RemoveDuplicateResidentialFences();
            var nav = Object.FindAnyObjectByType<SidNavMesh>();
            if (!nav) throw new InvalidOperationException("Saved scene is missing its navigation loader.");
            var hidden = SidneyHousing.PrepareNavBake();
            try { nav.data = SidneyGameBuilder.BakeNavMesh(); }
            finally { SidneyHousing.RestoreNavBake(hidden); }
            EditorUtility.SetDirty(nav); EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene); AssetDatabase.SaveAssets();
        }

        [MenuItem("Sidney Harbor/Town Overhaul/Repair screenshot geometry")]
        public static void GeometryBugs()
        {
            SidneyGeometryFix.Apply();
        }
    }
}
