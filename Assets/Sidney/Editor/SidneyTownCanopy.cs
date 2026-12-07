using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace SidneyHarbor.EditorTools
{
    // Process the existing scene before SidneyBuildInstancing, including when building the player only.
    [BuildCallbackVersion(1)]
    public sealed class SidneyTownCanopy : IProcessSceneWithReport
    {
        const string ScenePath = "Assets/Sidney/Scenes/Sidney.unity";
        const string PropsPath = "Assets/Sidney/Props/";

        public int callbackOrder => -200;

        public void OnProcessScene(Scene scene, BuildReport report)
        {
            if (scene.path != ScenePath || (report != null && !BuildPipeline.isBuildingPlayer)) return;

            var models = new Dictionary<string, MeshFilter>();
            foreach (var tree in scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<Transform>(true)))
            {
                switch (tree.name)
                {
                    case "street_tree":
                    case "garden_tree":
                    case "park_tree":
                        DressTree(tree, models);
                        break;
                }
            }
        }

        static void DressTree(Transform tree, Dictionary<string, MeshFilter> models)
        {
            var meshes = tree.GetComponentsInChildren<MeshFilter>(true);
            if (meshes.Length != 1 || !meshes[0].sharedMesh ||
                !meshes[0].TryGetComponent<MeshRenderer>(out var renderer)) return;

            // Keep the baked trunk obstacle in place while changing the canopy above it.
            var colliders = tree.GetComponentsInChildren<Collider>(true);
            var trunk = tree.GetComponent<CapsuleCollider>();
            if (colliders.Length != (trunk ? 1 : 0) || (trunk && trunk.direction != 1)) return;

            Vector3 position = tree.position;
            var rng = new System.Random(Mathf.RoundToInt(position.x * 100) * 397 ^ Mathf.RoundToInt(position.z * 100));
            float height = Mathf.Lerp(1.18f, 1.36f, (float)rng.NextDouble());
            if (tree.name != "park_tree" && position.x < -30f && Mathf.Abs(position.z) > 16f)
            {
                // Give adjacent residential blocks a repeated oak or maple canopy with occasional accents.
                int block = Mathf.FloorToInt(position.x / 75f) + Mathf.FloorToInt(position.z / 75f);
                int choice = rng.Next(10);
                string species = choice < 6 ? (block % 2 == 0 ? "oak" : "maple")
                    : choice < 8 ? "cherry" : choice == 8 ? "arbutus" : "fir";
                int variants = species == "oak" || species == "arbutus" ? 2 : 3;
                string path = PropsPath + "tree_" + species + "_" + rng.Next(variants) + ".fbx";
                if (!models.TryGetValue(path, out var model))
                {
                    var asset = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                    model = asset ? asset.GetComponentInChildren<MeshFilter>() : null;
                    models.Add(path, model);
                }

                if (model && model.sharedMesh && model.TryGetComponent<MeshRenderer>(out var source) &&
                    model.sharedMesh.bounds.size.y > 0f)
                {
                    // Measure the gain against the original tree, including when the replacement is a fir.
                    height *= meshes[0].sharedMesh.bounds.size.y / model.sharedMesh.bounds.size.y;
                    meshes[0].sharedMesh = model.sharedMesh;
                    renderer.sharedMaterials = source.sharedMaterials;
                }
            }

            var scale = tree.localScale;
            scale.y *= height;
            tree.localScale = scale;
            if (trunk)
            {
                var center = trunk.center;
                center.y /= height;
                trunk.center = center;
                trunk.height /= height;
            }
            if (tree.TryGetComponent<LODGroup>(out var lod)) lod.RecalculateBounds();
        }
    }
}
