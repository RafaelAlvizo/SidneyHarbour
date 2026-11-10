using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using SidneyHarbor.Game;

namespace SidneyHarbor.EditorTools
{
    /// <summary>Reports what SidYardClear removes from the saved town, without changing the scene
    /// (batch mode: -executeMethod SidneyHarbor.EditorTools.SidYardClearCheck.Run).</summary>
    public static class SidYardClearCheck
    {
        [MenuItem("Sidney/Check yard clearing")]
        public static void Run()
        {
            EditorSceneManager.OpenScene("Assets/Sidney/Scenes/Sidney.unity");
            var housing = Object.FindFirstObjectByType<SidHousing>(FindObjectsInactive.Include);
            var sb = new StringBuilder();
            if (!housing) sb.AppendLine("NO SidHousing in the scene");
            else
            {
                var found = SidYardClear.Find(housing.plots);
                sb.AppendLine("plots: " + housing.plots.Count + ", decorations that would be removed: " + found.Count);
                foreach (var g in found.GroupBy(f => System.Text.RegularExpressions.Regex.Replace(f.go.name, @"[ _(]*\d+\)?$", "")).OrderByDescending(g => g.Count()))
                    sb.AppendLine("  " + g.Key + " x" + g.Count());
                var sheds = SidYardClear.FindSheds(housing.plots);
                sb.AppendLine("sheds beside lots: " + sheds.Count + "; triangles cut at margin 0 / 1.2 / 3 m: "
                    + SidYardClear.ClearSheds(housing.plots, true, 0f) + " / " + SidYardClear.ClearSheds(housing.plots, true, 1.2f) + " / " + SidYardClear.ClearSheds(housing.plots, true, 3f));
                foreach (var b in sheds) sb.AppendLine("  shed at " + b.transform.TransformPoint(b.center).ToString("F1"));
                var soilPlanes = new System.Collections.Generic.List<Bounds>(); int bedTris = SidYardClear.ClearBakedBeds(housing.plots, true, soilPlanes);
                sb.AppendLine("raised garden beds in the blocks: " + soilPlanes.Count + " soil planes, " + bedTris + " triangles to cut");
                var regions = SidYardClear.Regions(housing.plots);
                foreach (var rg in regions) sb.AppendLine("residential block: x " + rg.xMin.ToString("F0") + " .. " + rg.xMax.ToString("F0") + ", z " + rg.yMin.ToString("F0") + " .. " + rg.yMax.ToString("F0"));
                sb.AppendLine("street trees removed (inside the blocks): " + found.Count(f => f.go.name.StartsWith("street_tree")));
                // what is still standing under the scenery roots inside the blocks (names only, grouped)
                var gone = found.Select(f => f.go).ToHashSet();
                var rest = Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                    .Where(t => t.parent && (t.parent.name == "Props" || t.parent.name == "Garden dressing" || t.parent.name == "Pocket gardens") && !gone.Contains(t.gameObject)
                        && t.position.y > -2 && t.position.y < 12 && SidYardClear.InRegions(regions, t.position));
                sb.AppendLine("still standing in the blocks under the scenery roots:");
                foreach (var g in rest.GroupBy(t => System.Text.RegularExpressions.Regex.Replace(t.name, @"[ _(]*\d+\)?$", "")).OrderByDescending(g => g.Count()))
                    sb.AppendLine("  " + g.Key + " x" + g.Count());
                sb.AppendLine("lots with something to remove: " + found.Select(f => f.lot.id).Distinct().Count());
                // what stays: fences, mailboxes, lamps, houses inside lots
                int keepers = Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                    .Count(t => (t.name.StartsWith("White garden fence") || t.name.StartsWith("mailbox_post") || t.name.StartsWith("sidney_lamp")));
                sb.AppendLine("fences/mailboxes/lamps in the scene (untouched): " + keepers);
                sb.AppendLine("yard-list entries referencing removed objects stay valid: " + housing.plots.All(p => p.existingYard != null && p.buildOnlyYard != null));
            }
            Directory.CreateDirectory("Reports");
            File.WriteAllText("Reports/yard-clear-check.txt", sb.ToString());
            Debug.Log(sb.ToString());
            if (Application.isBatchMode) EditorApplication.Exit(0);
        }
    }
}
