using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering.PostProcessing;

namespace SidneyHarbor.EditorTools
{
    /// <summary>Read-only inspection of indoor foliage cards for camera-motion investigations.</summary>
    public static class SidneyFoliageGeometryAudit
    {
        public static void CompareMasks()
        {
            SidneyStableFurnitureMeshes.Build();
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(.7f, .7f, .7f);
            Shader.SetGlobalFloat("_SidneyWind", 0); Shader.SetGlobalFloat("_SidneyNight", 0);
            var sun = new GameObject("Diagnostic light").AddComponent<Light>();
            sun.type = LightType.Directional; sun.intensity = 1.1f;
            sun.transform.rotation = Quaternion.Euler(45, -35, 0);
            var camera = new GameObject("Diagnostic camera").AddComponent<Camera>();
            camera.renderingPath = RenderingPath.DeferredShading;
            camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = new Color(.65f, .6f, .5f);
            camera.fieldOfView = 48; camera.nearClipPlane = .15f; camera.farClipPlane = 20;
            var post = camera.gameObject.AddComponent<PostProcessLayer>();
            post.Init(AssetDatabase.LoadAssetAtPath<PostProcessResources>("Packages/com.unity.postprocessing/PostProcessing/PostProcessResources.asset"));
            post.antialiasingMode = PostProcessLayer.Antialiasing.SubpixelMorphologicalAntialiasing;
            post.volumeLayer = 1; post.volumeTrigger = camera.transform;
            var rt = new RenderTexture(640, 640, 24, RenderTextureFormat.ARGB32);
            var image = new Texture2D(640, 640, TextureFormat.RGB24, false);
            var previous = RenderTexture.active; camera.targetTexture = rt;
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Sidney/Props/furn_plant_tall.fbx");
            var stable = AssetDatabase.LoadAssetAtPath<Mesh>("Assets/Sidney/Resources/StableFurniture/furn_plant_tall_stable.asset");
            var solid = AssetDatabase.LoadAssetAtPath<Material>(SidneyIndoorLeafMask.MaterialPath);
            string folder = Path.GetFullPath("LocalToolData/RenderFollowup/mask-orbit");
            Directory.CreateDirectory(folder);
            foreach (bool corrected in new[] { false, true })
            {
                var plant = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
                var filter = plant.GetComponentInChildren<MeshFilter>();
                var renderer = filter.GetComponent<MeshRenderer>();
                var mesh = UnityEngine.Object.Instantiate(stable);
                var materials = renderer.sharedMaterials;
                int leaves = Array.FindIndex(materials, m => m && m.name == "M_Leaves");
                if (!corrected)
                {
                    var uv = mesh.uv;
                    foreach (int index in mesh.GetTriangles(leaves).Distinct())
                        uv[index] = new Vector2(uv[index].x / 4 + .5f, uv[index].y / 4);
                    mesh.uv = uv;
                }
                else { materials[leaves] = solid; renderer.sharedMaterials = materials; }
                filter.sharedMesh = mesh;
                var block = new MaterialPropertyBlock(); block.SetFloat("_SidneyStaticFoliage", 1);
                renderer.SetPropertyBlock(block, leaves);
                post.ResetHistory();
                for (int frame = 0; frame < 120; frame++)
                {
                    float angle = (frame * .5f + 10) * Mathf.Deg2Rad;
                    camera.transform.position = new Vector3(Mathf.Sin(angle) * 2.4f, 1.35f, Mathf.Cos(angle) * 2.4f);
                    camera.transform.LookAt(Vector3.up * .88f);
                    camera.Render(); RenderTexture.active = rt;
                    image.ReadPixels(new Rect(0, 0, 640, 640), 0, 0); image.Apply();
                    File.WriteAllBytes(Path.Combine(folder, (corrected ? "solid" : "veins") + "-" + frame.ToString("000") + ".png"), image.EncodeToPNG());
                }
                UnityEngine.Object.DestroyImmediate(plant); UnityEngine.Object.DestroyImmediate(mesh);
            }
            camera.targetTexture = null; RenderTexture.active = previous;
            UnityEngine.Object.DestroyImmediate(image); UnityEngine.Object.DestroyImmediate(rt);
            UnityEngine.Object.DestroyImmediate(camera.gameObject); UnityEngine.Object.DestroyImmediate(sun.gameObject);
            Debug.Log("Fig mask comparison: 120 matched moving-camera frames per variant in " + folder);
        }

        public static void Run()
        {
            var log = new List<string>();
            foreach (string id in new[] { "furn_plant_tall", "furn_plant_small" })
            {
                var model = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Sidney/Props/" + id + ".fbx");
                var filter = model.GetComponentInChildren<MeshFilter>();
                var mesh = filter.sharedMesh;
                var materials = filter.GetComponent<MeshRenderer>().sharedMaterials;
                var v = mesh.vertices; var uv = mesh.uv;
                int sub = Array.FindIndex(materials, m => m && m.name == "M_Leaves");
                var triangles = mesh.GetTriangles(sub);
                var cards = new List<int[]>();
                for (int i = 0; i < triangles.Length; i += 6)
                    cards.Add(triangles.Skip(i).Take(6).Distinct().ToArray());
                log.Add(id + " cards=" + cards.Count);
                for (int i = 0; i < cards.Count; i++)
                {
                    var indices = cards[i];
                    var a = v[triangles[i * 6]]; var b = v[triangles[i * 6 + 1]]; var c = v[triangles[i * 6 + 2]];
                    var normal = Vector3.Cross(b - a, c - a).normalized;
                    var center = indices.Select(n => v[n]).Aggregate(Vector3.zero, (p, q) => p + q) / indices.Length;
                    log.Add(" card=" + i + " vertices=" + indices.Length + " center=" + center.ToString("F5") + " normal=" + normal.ToString("F5"));
                    foreach (int index in indices) log.Add("  " + index + " p=" + v[index].ToString("F5") + " uv=" + uv[index].ToString("F5"));
                    for (int j = 0; j < i; j++)
                    {
                        var aa = v[triangles[j * 6]]; var bb = v[triangles[j * 6 + 1]]; var cc = v[triangles[j * 6 + 2]];
                        var nn = Vector3.Cross(bb - aa, cc - aa).normalized;
                        float parallel = Mathf.Abs(Vector3.Dot(normal, nn));
                        float separation = Mathf.Abs(Vector3.Dot(normal, a - aa));
                        if (parallel > .995f) log.Add("  parallelTo=" + j + " normalDot=" + parallel.ToString("F6", CultureInfo.InvariantCulture) +
                            " planeDistance=" + separation.ToString("F6", CultureInfo.InvariantCulture));
                    }
                }
            }
            string path = Path.GetFullPath("LocalToolData/RenderFollowup/foliage-geometry.txt");
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllLines(path, log);
            Debug.Log("Foliage geometry audit: " + path);
        }
    }
}
