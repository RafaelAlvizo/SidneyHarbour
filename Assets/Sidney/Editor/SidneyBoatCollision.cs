using System.IO;
using System.Linq;
using System.Collections.Generic;
using UnityEngine;
using UnityEditor;
using UnityEditor.SceneManagement;
using SidneyHarbor.Game;

namespace SidneyHarbor.EditorTools
{
    public static class SidneyBoatCollision
    {
        public static void Configure(GameObject root)
        {
            if (!root.GetComponent<SidBoat>()) root.AddComponent<SidBoat>();
            foreach (var old in root.GetComponentsInChildren<MeshCollider>(true))
                if (!old.GetComponent<MeshFilter>() || !old.GetComponent<MeshRenderer>()) Object.DestroyImmediate(old);
            // Use the actual hull, deck, cabin and rigging, rather than a box
            // around the mast that would block empty water beside the boat.
            foreach (var mf in root.GetComponentsInChildren<MeshFilter>())
            {
                if (!mf.sharedMesh || !mf.GetComponent<MeshRenderer>()) continue;
                var collider = mf.GetComponent<MeshCollider>();
                if (!collider) collider = mf.gameObject.AddComponent<MeshCollider>();
                collider.sharedMesh = mf.sharedMesh; collider.convex = false;
                collider.enabled = true; collider.isTrigger = false;
                mf.gameObject.layer = 0;
                GameObjectUtility.SetStaticEditorFlags(mf.gameObject,
                    GameObjectUtility.GetStaticEditorFlags(mf.gameObject) & ~StaticEditorFlags.BatchingStatic);
            }
        }

        public static void InstallAndBuild()
        {
            EditorSceneManager.OpenScene("Assets/Sidney/Scenes/Sidney.unity");
            var roots = Object.FindObjectsByType<SidSailing>(FindObjectsSortMode.None).Select(b => b.gameObject)
                .Concat(Object.FindObjectsByType<HarborFloat>(FindObjectsSortMode.None).Select(b => b.gameObject)).Distinct().ToArray();
            var report = new List<string>();
            foreach (var root in roots)
            {
                Configure(root);
                var colliders = root.GetComponentsInChildren<MeshCollider>();
                if (colliders.Length == 0) throw new System.Exception("Boat has no collision: " + root.name);
                report.Add("PASS " + root.name + " at " + root.transform.position.ToString("F2") + ": " + colliders.Length
                    + " solid mesh surfaces, " + colliders.Sum(c => (long)c.sharedMesh.vertexCount) + " vertices");
            }
            report.Add("RESULT PASS boats=" + roots.Length);
            Directory.CreateDirectory("Reports/Sidney/BoatNavigation");
            File.WriteAllLines("Reports/Sidney/BoatNavigation/editor-checks.txt", report);
            EditorSceneManager.MarkSceneDirty(UnityEngine.SceneManagement.SceneManager.GetActiveScene());
            EditorSceneManager.SaveOpenScenes();
            SidneyGameBuilder.PlayerOnly();
        }
    }
}
