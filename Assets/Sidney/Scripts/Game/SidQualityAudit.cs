using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.AI;

namespace SidneyHarbor.Game
{
    /// <summary>Opt-in quality-pass verification in the real player (-sidneyQualityAudit; saves are isolated in
    /// Reports/Sidney/QualityPass/TestSave). Measures townsfolk foot sliding with the calibrated gait and with the
    /// old raw-speed gait in the same run, and captures animated close-ups of the neighbours' poses.
    /// Results: Reports/Sidney/QualityPass/runtime/quality-audit.txt and *.png.</summary>
    public sealed class SidQualityAudit : MonoBehaviour
    {
        string folder; readonly List<string> lines = new List<string>(); int errors;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot() { if (Environment.GetCommandLineArgs().Contains("-sidneyQualityAudit")) new GameObject("Quality audit").AddComponent<SidQualityAudit>(); }

        void Awake()
        {
            folder = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "..", "Reports", "Sidney", "QualityPass", "runtime"));
            Directory.CreateDirectory(folder);
            Application.logMessageReceived += (m, s, t) => { if (t == LogType.Error || t == LogType.Exception) { errors++; Log("ERROR " + m); } };
            StartCoroutine(Run());
        }
        void Log(string s) { lines.Add(s); File.WriteAllLines(Path.Combine(folder, "quality-audit.txt"), lines); }

        IEnumerator Run()
        {
            yield return new WaitForSecondsRealtime(4);
            SidGame.I.NewGame("Quality verification", new SidLook());
            yield return new WaitForSecondsRealtime(6);
            var world = SidWorld.I; world.clockRunning = false; SidSave.State.minutes = 11 * 60; world.SetWeatherChoice(1);
            var player = SidPlayer.I;
            // ---- 1. foot sliding along Beacon Avenue and the park, new gait then the old one on the same people
            player.Teleport(new Vector3(-60, 0.2f, -9.5f), 70); yield return new WaitForSecondsRealtime(8);
            yield return Gait("calibrated gait");
            var walkers = SidWalker.All.Where(w => w).ToList(); var npcs = SidNPC.All.Where(n => n).ToList();
            var savedW = walkers.Select(w => w.walkSpeed).ToList(); var savedN = npcs.Select(n => n.walkSpeed).ToList();
            foreach (var w in walkers) w.walkSpeed = 0;
            foreach (var n in npcs) n.walkSpeed = 0;
            yield return new WaitForSecondsRealtime(1);
            yield return Gait("old raw-speed gait (before)");
            for (int i = 0; i < walkers.Count; i++) walkers[i].walkSpeed = savedW[i];
            for (int i = 0; i < npcs.Count; i++) npcs[i].walkSpeed = savedN[i];
            Log("calibration: " + string.Join(", ", walkers.Select(w => w.walkSpeed).Concat(npcs.Select(n => n.walkSpeed)).Where(v => v > 0).Select(v => v.ToString("0.00")).Distinct().Take(30)) + " m/s");
            // ---- 2. the four Meshy neighbours, standing and walking, from the front and the side
            player.Teleport(new Vector3(4, .4f, 62), 0); yield return new WaitForSecondsRealtime(1.5f);      // out of the shots
            var meshy = SidNPC.All.Where(n => n && SidExpansionNeighbors.Ids.Contains(n.castId)).ToArray();
            for (int i = 0; i < meshy.Length; i++)
            {
                var n = meshy[i]; n.enabled = false; if (n.agent) n.agent.enabled = false;
                n.body.animator.cullingMode = AnimatorCullingMode.AlwaysAnimate; n.body.animator.speed = 1;
                n.body.Sit(false); n.body.Kneel(false); n.body.animator.SetFloat("Speed", 0); n.body.animator.Play("Locomotion", 0, 0);   // a frozen agent never eases Speed down itself
                n.transform.SetPositionAndRotation(Ground(new Vector3(-11 + i * 1.65f, .3f, 49)), Quaternion.identity);
            }
            yield return new WaitForSecondsRealtime(1.5f);
            Camera(new Vector3(-8.5f, 1.3f, 54.2f), new Vector3(-8.5f, .75f, 49), 40); yield return Capture("neighbours-idle-front");
            Camera(new Vector3(-4.0f, 1.1f, 50.5f), new Vector3(-9.0f, .75f, 49), 42); yield return Capture("neighbours-idle-side");
            for (int i = 0; i < meshy.Length; i++)
            {
                var n = meshy[i];
                Camera(n.transform.position + new Vector3(0.9f, 1.0f, 2.2f), n.transform.position + Vector3.up * 0.75f, 34); yield return Capture("closeup-" + n.castId);
            }
            // walking: the same four stroll off side by side
            // SidNPC is disabled here, so its SidNpcMotor is off: let the agent turn the body, at the visible pace the motor would use
            foreach (var n in meshy) { n.agent.enabled = true; n.agent.updateRotation = true; SidNavMesh.PlaceAgent(n.agent, n.transform.position); n.agent.speed = n.motor && n.motor.Cruise > 0.1f ? n.motor.Cruise : 1.25f; n.agent.SetDestination(n.transform.position + new Vector3(0, 0, -12)); }
            float t0 = Time.time;
            while (Time.time - t0 < 2.2f) { foreach (var n in meshy) SidStride.Drive(n.body, n.agent.velocity.magnitude, n.walkSpeed, n.jogSpeed); yield return null; }
            var mid = meshy.Aggregate(Vector3.zero, (s, n) => s + n.transform.position) / Mathf.Max(1, meshy.Length);
            Camera(mid + new Vector3(6.5f, 1.2f, 0), mid + Vector3.up * 0.7f, 40); yield return Capture("neighbours-walking-side", 0.05f);
            // ---- 3. townsfolk (chibi) standing close up: arms against their bodies
            var folk = SidWalker.All.Where(w => w && w.isActiveAndEnabled && w.Booted).OrderBy(w => (w.transform.position - player.transform.position).sqrMagnitude).Take(4).ToArray();
            for (int i = 0; i < folk.Length; i++)
            {
                var w = folk[i]; w.enabled = false; if (w.agent) w.agent.enabled = false;
                w.body.animator.cullingMode = AnimatorCullingMode.AlwaysAnimate; w.body.animator.speed = 1; w.body.Sit(false); w.body.animator.SetFloat("Speed", 0);
                w.body.animator.Play("Locomotion", 0, 0);
                w.transform.SetPositionAndRotation(Ground(new Vector3(-11 + i * 1.5f, .3f, 44)), Quaternion.identity);
            }
            yield return new WaitForSecondsRealtime(1.5f);
            Camera(new Vector3(-8.7f, 1.2f, 48.6f), new Vector3(-8.7f, .65f, 44), 40); yield return Capture("townsfolk-idle-front");
            // ---- 4. frame cost (run with -sidneyUncapped): four views, and the boats' new shadows on / off
            if (Environment.GetCommandLineArgs().Contains("-sidneyUncapped"))
            {
                foreach (var w in SidWalker.All.Where(w => w)) w.enabled = true;
                player.Teleport(new Vector3(-150, 0.2f, 9.5f), 90); yield return new WaitForSecondsRealtime(3);
                yield return Frames("Beacon Avenue, street level", new Vector3(-150, 2.2f, 9.5f), new Vector3(-110, 2, 9.5f));
                yield return Frames("town from above", new Vector3(-150, 70, -60), new Vector3(-120, 0, 20));
                yield return Frames("park and bandshell", new Vector3(0, 3, 44), new Vector3(-14, 2, 20));
                var harbour = (pos: new Vector3(-10, 14, -30), at: new Vector3(140, 0, -60));
                yield return Frames("harbour, boats casting shadows", harbour.pos, harbour.at);
                var boatRenderers = FindObjectsByType<Renderer>(FindObjectsInactive.Exclude).Where(r => r.name.StartsWith("harborboat")).ToList();
                foreach (var r in boatRenderers) r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                yield return Frames("harbour, boat shadows off (as before)", harbour.pos, harbour.at);
                foreach (var r in boatRenderers) r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
                yield return OrbitFrames();
            }
            Log("errors " + errors);
            Log("DONE");
            yield return new WaitForSecondsRealtime(0.5f);
            Application.Quit();
        }

        static Vector3 Ground(Vector3 p) => NavMesh.SamplePosition(p, out var hit, 2, NavMesh.AllAreas) ? hit.position : p;

        /// <summary>Planted-foot speed of every walking townsperson in view range over four seconds. A foot counts as
        /// planted within 2 cm of its lowest point; its horizontal speed then is pure skating.</summary>
        IEnumerator Gait(string label)
        {
            var player = SidPlayer.I.transform.position;
            var bodies = SidWalker.All.Where(w => w && w.isActiveAndEnabled && !w.jogger && w.agent && w.agent.enabled && (w.transform.position - player).sqrMagnitude < 90 * 90).Select(w => (w.body, (Component)w))
                .Concat(SidNPC.All.Where(n => n && n.isActiveAndEnabled && n.agent && n.agent.enabled && (n.transform.position - player).sqrMagnitude < 90 * 90).Select(n => (n.body, (Component)n)))
                .Where(b => b.body && b.body.animator && b.body.animator.isHuman).ToList();
            foreach (var b in bodies) b.body.animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            var track = bodies.Select(b => new List<(float t, Vector3 root, Vector3 l, Vector3 r)>()).ToList();
            float start = Time.time;
            while (Time.time - start < 4f)
            {
                for (int i = 0; i < bodies.Count; i++)
                {
                    var a = bodies[i].body.animator; var l = a.GetBoneTransform(HumanBodyBones.LeftFoot); var r = a.GetBoneTransform(HumanBodyBones.RightFoot);
                    if (l && r) track[i].Add((Time.time, bodies[i].Item2.transform.position, l.position, r.position));
                }
                yield return null;
            }
            var slides = new List<float>(); var speeds = new List<float>();
            for (int i = 0; i < bodies.Count; i++)
            {
                var s = track[i]; if (s.Count < 20) continue;
                float dist = 0; for (int k = 1; k < s.Count; k++) { var d = s[k].root - s[k - 1].root; d.y = 0; dist += d.magnitude; }
                float speed = dist / (s[s.Count - 1].t - s[0].t);
                if (speed < 0.6f || speed > 2.0f) continue;                 // walking only, not standing or jogging
                var per = new List<float>();
                foreach (var foot in new Func<int, Vector3>[] { k => s[k].l, k => s[k].r })
                {
                    float min = Enumerable.Range(0, s.Count).Min(k => foot(k).y);
                    for (int k = 1; k < s.Count; k++)
                    {
                        if (foot(k).y > min + 0.02f || foot(k - 1).y > min + 0.02f) continue;
                        var d = foot(k) - foot(k - 1); d.y = 0; float dt = s[k].t - s[k - 1].t; if (dt > 0) per.Add(d.magnitude / dt);
                    }
                }
                if (per.Count < 6) continue;
                per.Sort(); slides.Add(per[per.Count / 2]); speeds.Add(speed);
            }
            slides.Sort(); speeds.Sort();
            if (slides.Count == 0) { Log(label + ": no walking townsfolk measured"); yield break; }
            float med = slides[slides.Count / 2], sp = speeds[speeds.Count / 2];
            Log(label + ": " + slides.Count + " walkers, median walking speed " + sp.ToString("0.00") + " m/s, median planted-foot slide " + med.ToString("0.00") + " m/s (" + (med / Mathf.Max(sp, 0.01f) * 100).ToString("0") + "% of walking speed), worst " + slides[slides.Count - 1].ToString("0.00") + " m/s");
        }

        /// <summary>Average and 95th-percentile frame time over four seconds from a fixed camera.</summary>
        IEnumerator Frames(string label, Vector3 pos, Vector3 at)
        {
            Camera(pos, at, 55); yield return new WaitForSecondsRealtime(1.5f);
            var ms = new List<float>(); float t0 = Time.realtimeSinceStartup;
            while (Time.realtimeSinceStartup - t0 < 4f) { Camera(pos, at, 55); yield return null; ms.Add(Time.unscaledDeltaTime * 1000f); }
            ms.Sort();
            Log("frame time " + label + ": mean " + ms.Average().ToString("0.0") + " ms (" + (1000f / ms.Average()).ToString("0") + " fps), 95th percentile " + ms[(int)(ms.Count * 0.95f)].ToString("0.0") + " ms, " + ms.Count + " frames");
        }

        /// <summary>Measure the actual follow camera while it turns through a full circle.</summary>
        IEnumerator OrbitFrames()
        {
            var player = SidPlayer.I;
            player.Teleport(new Vector3(-150, 0.2f, 9.5f), 90);
            var camera = SidCamera.I;
            camera.target = player.transform; camera.mode = SidCamera.CamMode.Follow; camera.Snap();
            yield return new WaitForSecondsRealtime(1.5f);
            var ms = new List<float>(); float t0 = Time.realtimeSinceStartup;
            while (Time.realtimeSinceStartup - t0 < 4f)
            {
                camera.yaw += 90f * Time.unscaledDeltaTime;
                yield return null;
                ms.Add(Time.unscaledDeltaTime * 1000f);
            }
            ms.Sort();
            Log("frame time Beacon Avenue, camera orbit: mean " + ms.Average().ToString("0.0") + " ms, 95th percentile " + ms[(int)(ms.Count * 0.95f)].ToString("0.0") + " ms, " + ms.Count + " frames");
        }

        void Camera(Vector3 pos, Vector3 target, float fov) { SidCamera.I.Shot(pos, target, fov); SidCamera.I.transform.position = pos; SidCamera.I.transform.LookAt(target); SidCamera.I.cam.fieldOfView = fov; }

        IEnumerator Capture(string name, float delay = 0.5f)
        {
            yield return new WaitForSecondsRealtime(delay);
            // render the game camera explicitly (a hidden window skips its swap-chain render)
            var cam = SidCamera.I.cam; var previous = cam.targetTexture; var active = RenderTexture.active;
            var rt = RenderTexture.GetTemporary(Screen.width, Screen.height, 24, RenderTextureFormat.ARGB32);
            cam.targetTexture = rt; cam.Render(); RenderTexture.active = rt;
            var t = new Texture2D(Screen.width, Screen.height, TextureFormat.RGB24, false); t.ReadPixels(new Rect(0, 0, t.width, t.height), 0, 0); t.Apply();
            File.WriteAllBytes(Path.Combine(folder, name + ".png"), t.EncodeToPNG()); Destroy(t);
            cam.targetTexture = previous; RenderTexture.active = active; RenderTexture.ReleaseTemporary(rt);
            Log("captured " + name);
        }
    }
}
