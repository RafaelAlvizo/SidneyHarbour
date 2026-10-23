using System.IO;
using System.Linq;
using System.Collections.Generic;
using UnityEngine;
using UnityEditor;
using UnityEditor.SceneManagement;
using SidneyHarbor.Game;

namespace SidneyHarbor.EditorTools
{
    public static class SidneyNavigationCheck
    {
        public static void RepairAndCheck()
        {
            EditorSceneManager.OpenScene("Assets/Sidney/Scenes/Sidney.unity");
            var layout = SidneyTownBuilder.LoadLayout();
            var lines = new List<string>();
            lines.AddRange(SidneyNavigationCollision.ClearPaths(GameObject.Find("Sidney (town)").transform, layout));
            lines.AddRange(SidneyNavigationCollision.ClearPaths(GameObject.Find("Sidney (town)").transform, layout));
            var edges = Object.FindObjectsByType<BoxCollider>(FindObjectsSortMode.None).Where(c => c.name == "Town edge").ToArray();
            foreach (var edge in edges)
            {
                var p = edge.transform.position; p.y = -20; edge.transform.position = p;
                var size = edge.size; size.y = 80; edge.size = size;
            }
            EditorSceneManager.MarkSceneDirty(UnityEngine.SceneManagement.SceneManager.GetActiveScene());
            EditorSceneManager.SaveOpenScenes();
            Physics.SyncTransforms();
            var cc = Object.FindFirstObjectByType<SidPlayer>().GetComponent<CharacterController>();
            var navigation = new SidPlayerNavigation(cc);
            var area = new SidNavigationArea(layout.L("bounds"), Object.FindObjectsByType<MeshFilter>(FindObjectsSortMode.None));
            int checks = 0, failures = 0;
            void Check(bool ok, string message) { checks++; if (!ok) failures++; lines.Add((ok ? "PASS " : "FAIL ") + message); }
            Check(edges.Length == 4 && edges.All(e => e.bounds.min.y < -20 && e.bounds.max.y >= 20), "four town boundaries extend beneath the sea floor");
            foreach (var edge in edges)
            {
                var p = edge.bounds.center; p.y = -1.78f;
                var inward = edge.bounds.size.x > edge.bounds.size.z ? Vector3.forward : Vector3.right;
                cc.enabled = false; cc.transform.position = p - inward * 2; cc.enabled = true;
                cc.Move(inward * 4);
                Check(Vector3.Dot(cc.transform.position - p, inward) < 0, "swimmer capsule cannot cross " + p);
            }
            Check(area.WaterAt(new Vector3(100, -1.7f, 0)), "harbour water belongs to swimming footprint");
            Check(!area.WaterAt(new Vector3(-200, -1.7f, 0)), "city streets are outside swimming footprint");
            foreach (var p in new[] { new Vector3(-403, -2, 0), new Vector3(171, -2, 0), new Vector3(100, -2, -276), new Vector3(100, -2, 256) })
                Check(!area.WaterAt(p) && !area.Contains(p), "no swimming outside shared boundary " + p);
            // Report clearance at the existing authored paths without moving scenery.
            var paths = layout["paths"] as Dictionary<string, object>;
            foreach (var path in paths)
            {
                int clear = 0, blocked = 0;
                foreach (var raw in (List<object>)path.Value)
                {
                    var p = SidneyJson.ToV3(raw as List<object>);
                    if (navigation.Floor(p, p.y, out var feet)) { clear++; continue; }
                    blocked++;
                    var hits = Physics.OverlapCapsule(p + Vector3.up * .4f, p + Vector3.up * 1.4f, .28f, ~((1 << 4) | (1 << 8)), QueryTriggerInteraction.Ignore);
                    if (path.Key == "promenade_park") Check(!hits.Any(c => c.name == "boulder"), "promenade clear of shoreline rocks at " + p.ToString("F2"));
                    if (path.Key == "park_inner") Check(!hits.Any(c => c.name == "flowerbed_long"), "park path clear of flowerbed at " + p.ToString("F2"));
                    lines.Add("PATH " + path.Key + " " + p.ToString("F2") + " blockers=" + string.Join(";", hits.Where(c => c != cc).Select(c => c.name + "@" + c.bounds.center.ToString("F2") + "/" + c.bounds.size.ToString("F2"))));
                }
                lines.Add("PATH TOTAL " + path.Key + " clear=" + clear + " review=" + blocked);
                if (path.Key == "promenade_park") Check(blocked == 0, "all promenade samples have standing clearance");
            }
            lines.Add("RESULT checks=" + checks + " failures=" + failures);
            Directory.CreateDirectory("Reports/Sidney/Navigation");
            File.WriteAllLines("Reports/Sidney/Navigation/editor-checks.txt", lines);
            if (failures != 0) throw new System.Exception("Navigation checks failed: " + failures);
        }
        public static void Inspect()
        {
            EditorSceneManager.OpenScene("Assets/Sidney/Scenes/Sidney.unity");
            Physics.SyncTransforms();
            var lines = new List<string>();
            string Path(Transform t) => t.parent ? Path(t.parent) + "/" + t.name : t.name;
            foreach (var c in Object.FindObjectsByType<Collider>(FindObjectsSortMode.None))
                if (!c.GetComponentInParent<SidCharacter>()) lines.Add("C " + Path(c.transform) + " " + c.GetType().Name + " " + c.bounds.center.ToString("F2") + " size=" + c.bounds.size.ToString("F2") + " layer=" + c.gameObject.layer);
            foreach (var r in Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None))
                if (r.sharedMaterials.Any(m => m && m.shader && m.shader.name.Contains("Water")))
                    lines.Add("W " + Path(r.transform) + " " + r.bounds.center.ToString("F2") + " size=" + r.bounds.size.ToString("F2") + " readable=" + r.GetComponent<MeshFilter>().sharedMesh.isReadable);
            Directory.CreateDirectory("Reports/Sidney/Navigation");
            File.WriteAllLines("Reports/Sidney/Navigation/inventory.txt", lines);
        }
    }
}
