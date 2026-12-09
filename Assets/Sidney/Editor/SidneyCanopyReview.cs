using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace SidneyHarbor.EditorTools
{
    public static class SidneyCanopyReview
    {
        public static void Review()
        {
            var scene = EditorSceneManager.OpenScene("Assets/Sidney/Scenes/Sidney.unity");
            var pass = new SidneyTownCanopy();
            SidneyTownCanopy.Survey(scene);
            var surveyed = scene.GetRootGameObjects().Single(root => root.name == "SH-23 Avenue Planting")
                .GetComponentsInChildren<CapsuleCollider>().Select(c => c.transform.position).ToArray();
            scene = EditorSceneManager.OpenScene("Assets/Sidney/Scenes/Sidney.unity");
            pass.OnProcessScene(scene, null);
            var roots = scene.GetRootGameObjects();
            var planting = roots.Single(root => root.name == "SH-23 Avenue Planting");
            var infill = planting.GetComponentsInChildren<CapsuleCollider>();
            if (surveyed.Length != infill.Length || surveyed.Where((p, i) => (p - infill[i].transform.position).sqrMagnitude > .000001f).Any())
                throw new InvalidOperationException("Build-time planting differs from the surveyed scene.");
            var camera = Camera.main;
            string folder = Path.GetFullPath("LocalToolData/CanopyReview");
            Directory.CreateDirectory(folder);
            var rows = new List<string> { $"Survey and fresh build-scene replay agree on {infill.Length} new trees." };
            if (!infill.Any(c => c.name.StartsWith("street_")) || !infill.Any(c => c.name.StartsWith("grove_")))
                throw new InvalidOperationException("No new trees in one or more planting settings.");
            foreach (var trunk in infill)
            {
                var foliage = trunk.GetComponentInChildren<MeshRenderer>();
                if (!foliage || !foliage.sharedMaterials.Any(m => m && m.name == "M_LeafSprays" && m.mainTexture))
                    throw new InvalidOperationException("Missing textured canopy at " + trunk.transform.position);
                if (SidneySurface.ClassAt(trunk.transform.position) is SidneySurface.Road or SidneySurface.Kerb or SidneySurface.Round)
                    throw new InvalidOperationException("Planted trunk on paving at " + trunk.transform.position);
            }
            foreach (var group in roots.SelectMany(root => root.GetComponentsInChildren<MeshFilter>())
                .Where(f => f.sharedMesh && f.sharedMesh.name.StartsWith("tree_", StringComparison.Ordinal))
                .GroupBy(f => f.sharedMesh.name.Split('_')[1]).OrderBy(g => g.Key))
            {
                var heights = group.Select(f => f.GetComponent<Renderer>().bounds.size.y).OrderBy(h => h).ToArray();
                rows.Add($"{group.Key} trees={heights.Length} height (min/median/max)={heights[0]:F1}/{heights[heights.Length / 2]:F1}/{heights[heights.Length - 1]:F1} m");
            }
            rows.Add("New planting by setting:");
            rows.AddRange(infill.GroupBy(c => c.name).Select(g => g.Key + " " + g.Count()));
            File.WriteAllLines(Path.Combine(folder, "trees.txt"), rows);
            foreach (var view in new[] {
                ("avenue", new Vector3(-126, 2.2f, 160), new Vector3(-95, 5.1f, 159)),
                ("gardens", new Vector3(-138, 2.2f, -78), new Vector3(-112, 4.7f, -90)),
                ("frontage", new Vector3(-105, 3, 164), new Vector3(-112, 2, 175)),
                ("park", new Vector3(5, 2.5f, 86), new Vector3(19, 5, 55)),
                ("town", new Vector3(-200, 155, -277), new Vector3(-188, 0, 0)) })
                SidneyPipelineTest.Shot(camera, view.Item2, view.Item3, Path.Combine(folder, view.Item1 + ".png"), view.Item1 == "frontage" ? 62 : 65, 1280, 720);
            pass.OnProcessScene(scene, null);
            if (scene.GetRootGameObjects().Count(root => root.name == planting.name) != 1 ||
                planting.GetComponentsInChildren<CapsuleCollider>().Length != infill.Length)
                throw new InvalidOperationException("Repeated canopy processing changed the planting.");
        }
    }
}

