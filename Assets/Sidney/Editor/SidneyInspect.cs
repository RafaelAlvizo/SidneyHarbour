using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using UnityEngine;
using UnityEditor;
using UnityEditor.SceneManagement;

namespace SidneyHarbor.EditorTools
{
    /// <summary>Renders inspection shots of the built scene without building the player.
    /// Reports/Sidney/inspect.txt holds one shot per line: name hour camX camY camZ lookX lookY lookZ [fov]
    /// (lines starting with # are skipped).  Images go to Reports/Sidney/inspect/.</summary>
    public static class SidneyInspect
    {
        [MenuItem("Sidney Harbor/Render inspection shots")]
        public static void Run()
        {
            var log = new List<string>();
            try
            {
                EditorSceneManager.OpenScene("Assets/Sidney/Scenes/Sidney.unity", OpenSceneMode.Single);
                var cam = Camera.main ? Camera.main : UnityEngine.Object.FindAnyObjectByType<Camera>();
                SidneyLook.Setup(cam);
                cam.nearClipPlane = 0.15f;
                Directory.CreateDirectory("Reports/Sidney/inspect");
                foreach (var raw in File.ReadAllLines("Reports/Sidney/inspect.txt"))
                {
                    var line = raw.Trim(); if (line.Length == 0 || line.StartsWith("#")) continue;
                    var f = line.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
                    float F(int i) => float.Parse(f[i], System.Globalization.CultureInfo.InvariantCulture);
                    if (f[0] == "dump")
                    {
                        // dump name x y z radius: every renderer / collider whose bounds come within radius of the point
                        var at = new Vector3(F(2), F(3), F(4)); float rad = F(5); var rows = new List<string>();
                        string Path(Transform t) { var s = t.name; while (t.parent) { t = t.parent; s = t.name + "/" + s; } return s; }
                        foreach (var r in UnityEngine.Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None))
                            if (r.bounds.SqrDistance(at) < rad * rad) rows.Add("R " + Path(r.transform) + " b=" + r.bounds.center.ToString("F2") + " s=" + r.bounds.size.ToString("F2") + " mats=" + string.Join(",", r.sharedMaterials.Select(m => m ? m.name : "-")));
                        foreach (var c in UnityEngine.Object.FindObjectsByType<Collider>(FindObjectsSortMode.None))
                            if (c.bounds.SqrDistance(at) < rad * rad) rows.Add("C " + c.GetType().Name + " " + Path(c.transform) + " b=" + c.bounds.center.ToString("F2") + " s=" + c.bounds.size.ToString("F2") + " layer=" + c.gameObject.layer + (c.isTrigger ? " trigger" : ""));
                        File.WriteAllLines("Reports/Sidney/inspect/" + f[1] + ".txt", rows);
                        log.Add("dump " + f[1] + " " + rows.Count);
                        continue;
                    }
                    if (f[0] == "obj")
                    {
                        // obj name hour parent/child  ox oy oz  lx ly lz [fov]: camera placed in the object's own frame
                        var parts = f[3].Split('/');
                        var tr = UnityEngine.Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                            .FirstOrDefault(t => t.name == parts[parts.Length - 1].Replace('_', ' ') && (parts.Length < 2 || (t.parent && t.parent.name == parts[0].Replace('_', ' '))));
                        if (!tr) { log.Add("no object " + f[3]); continue; }
                        var cp = tr.TransformPoint(new Vector3(F(4), F(5), F(6))); var lp = tr.TransformPoint(new Vector3(F(7), F(8), F(9)));
                        SidneyLook.SetTime(F(2), cp);
                        SidneyPipelineTest.Shot(cam, cp, lp, "inspect/" + f[1] + ".png", f.Length > 10 ? F(10) : 60, 1280, 720);
                        log.Add("shot " + f[1] + " at " + tr.position);
                        continue;
                    }
                    var pos = new Vector3(F(2), F(3), F(4)); var look = new Vector3(F(5), F(6), F(7));
                    SidneyLook.SetTime(F(1), pos);
                    SidneyPipelineTest.Shot(cam, pos, look, "inspect/" + f[0] + ".png", f.Length > 8 ? F(8) : 60, 1280, 720);
                    log.Add("shot " + f[0]);
                }
                log.Add("OK");
            }
            catch (Exception e) { log.Add("EXCEPTION " + e); Debug.LogException(e); }
            File.WriteAllLines("Reports/Sidney/inspect-log.txt", log);
            if (Application.isBatchMode) EditorApplication.Exit(0);
        }
    }
}
