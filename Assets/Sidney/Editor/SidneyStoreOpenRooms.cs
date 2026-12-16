using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using SidneyHarbor.Game;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace SidneyHarbor.EditorTools
{
    /// <summary>Make the same open shell as the showroom, before Unity batches the room meshes.
    /// Run after rebuilding the town interiors. The original rooms still supply shadows and collision.</summary>
    public static class SidneyStoreOpenRooms
    {
        [MenuItem("Sidney Harbor/Stores/Build open rooms")]
        public static void Build()
        {
            const string scene = "Assets/Sidney/Scenes/Sidney.unity";
            if (EditorSceneManager.GetActiveScene().path != scene) EditorSceneManager.OpenScene(scene);
            if (!AssetDatabase.IsValidFolder("Assets/Sidney/Resources/StoreRooms"))
                AssetDatabase.CreateFolder("Assets/Sidney/Resources", "StoreRooms");
            foreach (var store in UnityEngine.Object.FindObjectsByType<SidStore>(FindObjectsInactive.Include))
            {
                if (!store.room || store.id == SidSaanichMotorsView.StoreId || store.room.GetComponent<SidLocationView>()) continue;
                var room = store.room.transform;
                foreach (Transform child in room)
                {
                    if (!SidStoreRoomView.CutMesh(child.name) || !child.TryGetComponent<MeshFilter>(out var filter)) continue;
                    var source = filter.sharedMesh;
                    if (!source) throw new InvalidOperationException(store.label + " has no " + child.name);
                    bool residence = store.id == "grace_house";
                    // Grace's plan has a vaulted great room and several different ceiling heights.
                    float front = residence ? 0 : source.bounds.max.z - .1f;
                    float ceiling = residence ? 2.85f : source.bounds.max.y - (store.id == "bank" ? .42f : .3f);
                    var copy = Cut(source, front - .2f, ceiling);
                    string path = "Assets/Sidney/Resources/" + SidStoreRoomView.Resource(store.id, child.name) + ".asset";
                    copy.name = Path.GetFileNameWithoutExtension(path);
                    var old = AssetDatabase.LoadAssetAtPath<Mesh>(path);
                    if (old)
                    {
                        EditorUtility.CopySerialized(copy, old);
                        EditorUtility.SetDirty(old);
                        UnityEngine.Object.DestroyImmediate(copy);
                    }
                    else AssetDatabase.CreateAsset(copy, path);
                }
            }
            AssetDatabase.SaveAssets();
        }

        static Mesh Cut(Mesh source, float front, float ceiling)
        {
            var copy = UnityEngine.Object.Instantiate(source);
            var vertices = source.vertices;
            var kept = new List<int>();
            int removed = 0;
            for (int sub = 0; sub < source.subMeshCount; sub++)
            {
                var indices = source.GetTriangles(sub);
                kept.Clear();
                for (int i = 0; i < indices.Length; i += 3)
                {
                    var a = vertices[indices[i]];
                    var b = vertices[indices[i+1]];
                    var c = vertices[indices[i+2]];
                    bool overhead = a.y >= ceiling && b.y >= ceiling && c.y >= ceiling;
                    bool wall = a.z >= front && b.z >= front && c.z >= front &&
                        (a.y > .02f || b.y > .02f || c.y > .02f);
                    if (overhead || wall) { removed++; continue; }
                    kept.Add(indices[i]); kept.Add(indices[i+1]); kept.Add(indices[i+2]);
                }
                copy.SetTriangles(kept, sub, false);
            }
            if (removed == 0 || copy.triangles.Length == 0)
                throw new InvalidOperationException("Check the open room dimensions for " + source.name);
            copy.RecalculateBounds();
            Debug.Log("Open room " + source.name + " removed " + removed + " triangles, bounds " + source.bounds);
            return copy;
        }
    }
}
