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
                // Optional: -sidneyInspectList <file> (default Reports/Sidney/inspect.txt),
                // -sidneyInspectOut <folder under Reports/Sidney> (default inspect), -sidneyInspectPose
                // (samples the idle clip on every animated character so bodies are not in bind pose).
                var args = Environment.GetCommandLineArgs();
                string Arg(string key, string fallback) { int i = Array.IndexOf(args, key); return i >= 0 && i + 1 < args.Length ? args[i + 1] : fallback; }
                string list = Arg("-sidneyInspectList", "Reports/Sidney/inspect.txt"), outDir = Arg("-sidneyInspectOut", "inspect").Trim('/');
                EditorSceneManager.OpenScene("Assets/Sidney/Scenes/Sidney.unity", OpenSceneMode.Single);
                var cam = Camera.main ? Camera.main : UnityEngine.Object.FindAnyObjectByType<Camera>();
                SidneyLook.Setup(cam);
                cam.nearClipPlane = 0.2f;       // the in-game value (SidneyGameBuilder)
                Directory.CreateDirectory("Reports/Sidney/" + outDir);
                // -sidneyInspectPose [clip] [time]: every humanoid takes that pose (default Idle_Loop at 0.4 s)
                int poseAt = Array.IndexOf(args, "-sidneyInspectPose");
                string poseClip = poseAt >= 0 && poseAt + 1 < args.Length && !args[poseAt + 1].StartsWith("-") ? args[poseAt + 1] : "Idle_Loop";
                float poseTime = poseAt >= 0 && poseAt + 2 < args.Length && float.TryParse(args[poseAt + 2], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var pt) ? pt : .4f;
                void Pose()
                {
                    if (poseAt < 0 || !SidneyCharacters.Clips().TryGetValue(poseClip, out var clip)) return;
                    if (!AnimationMode.InAnimationMode()) AnimationMode.StartAnimationMode();
                    AnimationMode.BeginSampling();
                    int posed = 0;
                    foreach (var a in UnityEngine.Object.FindObjectsByType<Animator>(FindObjectsSortMode.None))
                        if (a.avatar && a.avatar.isHuman) { AnimationMode.SampleAnimationClip(a.gameObject, clip, poseTime); posed++; }
                    AnimationMode.EndSampling();
                    log.Add("posed " + posed + " humanoids with " + poseClip + " at " + poseTime);
                }
                Pose();
                foreach (var raw in File.ReadAllLines(list))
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
                        File.WriteAllLines("Reports/Sidney/" + outDir + "/" + f[1] + ".txt", rows);
                        log.Add("dump " + f[1] + " " + rows.Count);
                        continue;
                    }
                    if (f[0] == "row")
                    {
                        // row name1,name2,... x z spacing: stand those characters side by side on the ground, facing +z
                        var names = f[1].Split(',');
                        for (int i = 0; i < names.Length; i++)
                        {
                            var who = UnityEngine.Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None).FirstOrDefault(t => t.name == names[i] && t.GetComponent<Animator>());
                            if (!who) { log.Add("no character " + names[i]); continue; }
                            var p = new Vector3(F(2) + i * F(4), 50, F(3));
                            p.y = Physics.Raycast(p, Vector3.down, out var hit, 100, ~0, QueryTriggerInteraction.Ignore) ? hit.point.y : 0.2f;
                            who.SetPositionAndRotation(p, Quaternion.identity);
                        }
                        Pose();
                        continue;
                    }
                    if (f[0] == "obj")
                    {
                        // obj name hour parent/child  ox oy oz  lx ly lz [fov]: camera placed in the object's own frame
                        var parts = f[3].Split('/');
                        // '_' stands for a space in names, but names that really contain '_' match as written too
                        bool Named(Transform t, string want) => t.name == want || t.name == want.Replace('_', ' ');
                        var tr = UnityEngine.Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                            .FirstOrDefault(t => Named(t, parts[parts.Length - 1]) && (parts.Length < 2 || (t.parent && Named(t.parent, parts[0]))));
                        if (!tr) { log.Add("no object " + f[3]); continue; }
                        var cp = tr.TransformPoint(new Vector3(F(4), F(5), F(6))); var lp = tr.TransformPoint(new Vector3(F(7), F(8), F(9)));
                        SidneyLook.SetTime(F(2), cp);
                        SidneyPipelineTest.Shot(cam, cp, lp, outDir + "/" + f[1] + ".png", f.Length > 10 ? F(10) : 60, 1280, 720);
                        log.Add("shot " + f[1] + " at " + tr.position);
                        continue;
                    }
                    var pos = new Vector3(F(2), F(3), F(4)); var look = new Vector3(F(5), F(6), F(7));
                    SidneyLook.SetTime(F(1), pos);
                    SidneyPipelineTest.Shot(cam, pos, look, outDir + "/" + f[0] + ".png", f.Length > 8 ? F(8) : 60, 1280, 720);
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
