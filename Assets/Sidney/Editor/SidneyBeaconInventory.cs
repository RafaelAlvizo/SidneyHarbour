using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using SidneyHarbor.Game;

namespace SidneyHarbor.EditorTools
{
    /// <summary>Read-only dump of the saved scene for the Beacon Avenue consolidation (Reports/Sidney/BeaconConsolidation):
    /// every kit building, store, shop-like interactable and the props near the downtown blocks.  Changes nothing.
    /// Run: -executeMethod SidneyHarbor.EditorTools.SidneyBeaconInventory.Dump [-inventoryTag before|after]</summary>
    public static class SidneyBeaconInventory
    {
        public static void Dump()
        {
            var args = Environment.GetCommandLineArgs();
            int ti = Array.IndexOf(args, "-inventoryTag");
            string tag = ti >= 0 && ti + 1 < args.Length ? args[ti + 1] : "before";
            var lines = new List<string>();
            bool ok = false;
            try
            {
                EditorSceneManager.OpenScene("Assets/Sidney/Scenes/Sidney.unity", OpenSceneMode.Single);
                var all = UnityEngine.Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None);
                string Path(Transform t) { var s = t.name; for (var p = t.parent; p; p = p.parent) s = p.name + "/" + s; return s; }
                foreach (var t in all.Where(t => t.parent && (t.parent.name == "Storybook buildings" || t.parent.name == "Cozy buildings")).OrderBy(t => t.parent.name).ThenBy(t => t.position.z).ThenBy(t => t.position.x))
                    lines.Add("KIT " + t.parent.name + " | " + t.name + " | " + t.position.ToString("F2") + " | yaw " + t.eulerAngles.y.ToString("F0") + " | scale " + t.localScale.ToString("F2") + " | active " + t.gameObject.activeInHierarchy
                        + (t.GetComponent<SidDecorativeFacade>() ? " | decorative" : ""));
                foreach (var s in UnityEngine.Object.FindObjectsByType<SidStore>(FindObjectsInactive.Include, FindObjectsSortMode.None).OrderBy(s => s.id))
                    lines.Add("STORE " + s.id + " | " + s.label + " | " + s.kind + " | door " + s.DoorPosition.ToString("F1") + " | " + Path(s.transform));
                foreach (var i in UnityEngine.Object.FindObjectsByType<SidInteractable>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                {
                    if (!i || i.transform.position.y < -5f) continue;
                    if (i.kind == SidKind.Door || i.kind == SidKind.Shop || i.kind == SidKind.Landmark || i.kind == SidKind.Market || i.kind == SidKind.Cafe || i.kind == SidKind.Florist)
                        lines.Add("INTER " + i.kind + " | " + i.id + " | " + i.label + " | " + i.verb + " | " + i.transform.position.ToString("F1") + " | " + Path(i.transform));
                }
                foreach (var t in all.Where(t => t.parent && t.parent.parent == null && t.name.StartsWith("Apartments")))
                    lines.Add("APT " + Path(t) + " " + t.position.ToString("F1"));
                // hedge models by parent, and the neighbour homes' yards
                foreach (var g in all.Where(t => t.name.StartsWith("hedge")).GroupBy(t => t.parent ? t.parent.name.Split('(')[0].Trim() : "-").OrderBy(g => g.Key))
                    lines.Add("HEDGES under " + g.Key + ": " + g.Count() + " (active " + g.Count(t => t.gameObject.activeInHierarchy) + ")");
                foreach (var y in UnityEngine.Object.FindObjectsByType<SidNeighbourYard>(FindObjectsInactive.Include, FindObjectsSortMode.None).OrderBy(y => y.name))
                    lines.Add("YARD " + y.name + ": " + string.Join(", ", y.transform.Cast<Transform>().GroupBy(t => t.name).Select(g => g.Key + " " + g.Count())));
                // big roots, to know where things live
                foreach (var t in all.Where(t => t.parent == null)) lines.Add("ROOT " + t.name + " children " + t.childCount);
                ok = true;
            }
            catch (Exception e) { lines.Add("EXCEPTION " + e); Debug.LogException(e); }
            Directory.CreateDirectory("Reports/Sidney/BeaconConsolidation");
            File.WriteAllLines("Reports/Sidney/BeaconConsolidation/inventory-" + tag + ".txt", lines);
            if (Application.isBatchMode) EditorApplication.Exit(ok ? 0 : 1);
        }
    }
}
