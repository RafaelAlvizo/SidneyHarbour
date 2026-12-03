using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace SidneyHarbor.EditorTools
{
    /// <summary>Grace's House (ticket 14J): lists the renderers whose bounds centre lies in a box of the saved scene
    /// (-graceInspect x0 x1 z0 z1).  Changes nothing; writes Reports/Sidney/GraceHouse/inspect.txt.</summary>
    public static class SidneyGraceHouseInspect
    {
        public static void Run()
        {
            var a = Environment.GetCommandLineArgs(); int i = Array.IndexOf(a, "-graceInspect");
            float x0 = float.Parse(a[i + 1]), x1 = float.Parse(a[i + 2]), z0 = float.Parse(a[i + 3]), z1 = float.Parse(a[i + 4]);
            EditorSceneManager.OpenScene("Assets/Sidney/Scenes/Sidney.unity", OpenSceneMode.Single);
            string Path(Transform t) { var s = t.name; for (var p = t.parent; p; p = p.parent) s = p.name + "/" + s; return s; }
            var lines = UnityEngine.Object.FindObjectsByType<Renderer>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                .Where(r => r.bounds.center.x > x0 && r.bounds.center.x < x1 && r.bounds.center.z > z0 && r.bounds.center.z < z1 && r.bounds.size.magnitude < 60)
                .Select(r => Path(r.transform) + "  c " + r.bounds.center.ToString("F1") + " s " + r.bounds.size.ToString("F1") + (r.gameObject.activeInHierarchy ? "" : " (inactive)")).OrderBy(s => s).ToList();
            // and what a ray straight down meets along the box's middle line (z0..z1 at x of the box's centre ... and across)
            Physics.SyncTransforms();
            for (float x = x0; x <= x1; x += 1f)
                for (float z = z0; z <= z1; z += 1f)
                    foreach (var h in Physics.RaycastAll(new Vector3(x, 30, z), Vector3.down, 40f).Where(h => h.point.y > 0.6f).OrderByDescending(h => h.point.y).Take(1))
                    {
                        string mat = "";
                        var mc = h.collider as MeshCollider; var mr = h.collider.GetComponent<MeshRenderer>();
                        if (mc && mc.sharedMesh && mr && h.triangleIndex >= 0)
                        {
                            var m = mc.sharedMesh; int t = h.triangleIndex * 3, acc = 0;
                            for (int sIdx = 0; sIdx < m.subMeshCount; sIdx++) { int n = (int)m.GetIndexCount(sIdx); if (t < acc + n) { mat = sIdx < mr.sharedMaterials.Length && mr.sharedMaterials[sIdx] ? mr.sharedMaterials[sIdx].name : "?"; break; } acc += n; }
                        }
                        lines.Add("ray (" + x + ", " + z + "): " + Path(h.collider.transform) + " / " + mat + " at y " + h.point.y.ToString("F2"));
                    }
            File.WriteAllLines("Reports/Sidney/GraceHouse/inspect.txt", lines);
            EditorApplication.Exit(0);
        }
    }
}
