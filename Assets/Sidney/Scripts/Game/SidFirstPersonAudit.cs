using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>Opt-in first-person camera check (-sidneyFirstPersonAudit [dir]) in the real player: for Alex and the
    /// shortest, tallest and a typical wearable body it measures the head (head bone, crown and face from the skinned
    /// mesh) against where the first-person eye sits, then walks, runs and turns on Beacon Avenue in first person
    /// (eye height and bob, the eye staying inside the body's capsule, the body facing the view), presses into a
    /// storefront (no clipping), stands in the coffee shop (under the ceiling), sits on the ground, swaps between
    /// first and third person (body hidden / shown again, the follow camera back behind the player) and checks that
    /// Reduce motion keeps the same eye height.  checks.txt, metrics.txt and the PNGs (rendered without the HUD) go to
    /// the folder given (default LocalToolData/FirstPersonAudit next to the build).</summary>
    public sealed class SidFirstPersonAudit : MonoBehaviour
    {
        readonly List<string> results = new List<string>(), metrics = new List<string>();
        string folder;
        int failures, errors;
        static readonly CultureInfo Ci = CultureInfo.InvariantCulture;
        static string F(float v) => v.ToString("0.000", Ci);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (Environment.GetCommandLineArgs().Contains("-sidneyFirstPersonAudit") && !FindAnyObjectByType<SidFirstPersonAudit>())
                new GameObject("First-person audit").AddComponent<SidFirstPersonAudit>();
        }

        void Awake()
        {
            var args = Environment.GetCommandLineArgs();
            int i = Array.IndexOf(args, "-sidneyFirstPersonAudit");
            folder = i >= 0 && i + 1 < args.Length && !args[i + 1].StartsWith("-") ? args[i + 1]
                : Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "..", "LocalToolData", "FirstPersonAudit"));
            Directory.CreateDirectory(folder);
            Application.logMessageReceived += (message, stack, type) => { if (type == LogType.Error || type == LogType.Exception) { errors++; results.Add("ERROR " + message); } };
            StartCoroutine(Run());
        }

        void Check(bool ok, string name) { results.Add((ok ? "PASS " : "FAIL ") + name); if (!ok) failures++; Flush(); }
        void Metric(string line) { metrics.Add(line); Flush(); }
        void Flush() { File.WriteAllLines(Path.Combine(folder, "checks.txt"), results); File.WriteAllLines(Path.Combine(folder, "metrics.txt"), metrics); }

        static SidPlayer Pl => SidPlayer.I;
        static SidCamera Cam => SidCamera.I;
        static readonly Vector3 Street = new Vector3(-150, 0.2f, 9.5f);

        IEnumerator Run()
        {
            yield return new WaitForSecondsRealtime(5);
            SidGame.I.NewGame("First person check", new SidLook());
            yield return new WaitForSecondsRealtime(7);
            var world = SidWorld.I; world.clockRunning = false; world.SetWeatherChoice(1);
            SidSave.State.minutes = 13 * 60;
            SidSave.Settings.reduceMotion = false;
            Cam.SetFirstPerson(false); Cam.mode = SidCamera.CamMode.Follow; Cam.target = Pl.transform;

            // ---- the bodies: where the eye sits on each head
            foreach (var id in new[] { SidLooks.DefaultModel, "finn", "evelyn", "maggie" })
            {
                if (!Pl.TestWear(id)) { Check(false, "wear " + id + " (" + Pl.LastModelError + ")"); continue; }
                yield return Body(id);
            }
            Pl.TestWear(SidLooks.DefaultModel);
            yield return new WaitForSecondsRealtime(1);

            // ---- walking, running and turning in first person along Beacon Avenue
            yield return Moving();
            // ---- Reduce motion: no bob, same height
            yield return ReduceMotion();
            // ---- face to face with a neighbour, and nose to a storefront
            yield return Neighbour();
            yield return Wall();
            // ---- inside: the coffee shop
            yield return Indoors();
            // ---- sitting on the ground
            yield return GroundSit();
            // ---- swimming in the bay off the cove
            yield return Swim();
            // ---- switching views
            yield return Switching();

            Check(errors == 0, "no errors or exceptions in the player log during the tour (" + errors + ")");
            results.Add("DONE failures " + failures);
            Flush();
            yield return new WaitForSecondsRealtime(0.5f);
            Application.Quit();
        }

        IEnumerator Place(Vector3 p, float yaw)
        {
            if (Pl.IsSeated) Pl.Stand();
            Pl.Teleport(p, yaw); Cam.yaw = yaw; Cam.pitch = 0; Cam.Snap();
            yield return new WaitForSecondsRealtime(1.2f);
        }

        /// <summary>Head bone, crown and face front of the worn body (skinned mesh baked in the current pose), and the
        /// first-person eye, all as heights above the feet.</summary>
        IEnumerator Body(string id)
        {
            Cam.SetFirstPerson(false);
            yield return Place(Street, 90);
            var b = Pl.body; var root = Pl.transform.position; var fwd = Pl.transform.forward;
            var head = b.animator.GetBoneTransform(HumanBodyBones.Head);
            var neck = b.animator.GetBoneTransform(HumanBodyBones.Neck);
            var lEye = b.animator.GetBoneTransform(HumanBodyBones.LeftEye);
            float headY = head.position.y - root.y;
            float top = float.MinValue, faceFwd = float.MinValue; var verts = new List<Vector3>();
            foreach (var smr in b.GetComponentsInChildren<SkinnedMeshRenderer>())
            {
                if (!smr.enabled || !smr.sharedMesh) continue;
                var m = new Mesh(); smr.BakeMesh(m, true);
                foreach (var v in m.vertices) verts.Add(smr.transform.TransformPoint(v));
                Destroy(m);
            }
            foreach (var w in verts) top = Mathf.Max(top, w.y - root.y);
            var headVerts = verts.Where(w => w.y - root.y > headY).ToList();
            foreach (var w in headVerts) faceFwd = Mathf.Max(faceFwd, Vector3.Dot(w - root, fwd));
            // the face front: head vertices within 2 cm of the most forward point (nose / cheeks)
            var face = headVerts.Where(w => Vector3.Dot(w - root, fwd) > faceFwd - 0.02f).ToList();
            float faceY = face.Count > 0 ? face.Average(w => w.y - root.y) : float.NaN;
            Cam.SetFirstPerson(true);
            yield return new WaitForSecondsRealtime(1.2f);
            float eyeY = Cam.transform.position.y - Pl.transform.position.y;
            float eyeFwd = Vector3.Dot(Cam.transform.position - Pl.transform.position, fwd);
            Metric(id + ": crown " + F(top) + ", head bone " + F(headY) + (neck ? ", neck " + F(neck.position.y - root.y) : "") + (lEye ? ", eye bone " + F(lEye.position.y - root.y) : ", no eye bones")
                + ", face front " + F(faceY) + " (" + face.Count + " verts, " + F(faceFwd) + " ahead), head size " + F(top - headY)
                + "  ->  first-person eye " + F(eyeY) + " (" + Mathf.RoundToInt(eyeY / top * 100) + "% of height), " + F(eyeFwd) + " ahead of the feet");
            Check(eyeY > top * 0.86f && eyeY < top * 0.97f, id + ": first-person eye at a natural height for the body (" + F(eyeY) + " of " + F(top) + ")");
            Check(Mathf.Abs(eyeFwd) < 0.28f, id + ": the eye stays inside the 0.3 m capsule (" + F(eyeFwd) + " ahead)");
            yield return Capture("body-" + id + "-fp", 0.2f);
            // the eye seen from the side (third person, close in), marked with a small sphere
            var eyeWorld = Cam.transform.position;
            Cam.SetFirstPerson(false);
            var marker = GameObject.CreatePrimitive(PrimitiveType.Sphere); Destroy(marker.GetComponent<Collider>());
            marker.transform.localScale = Vector3.one * 0.06f; marker.transform.position = eyeWorld;
            marker.GetComponent<Renderer>().material.color = Color.red;
            var side = Pl.transform.right;
            Cam.Shot(eyeWorld + side * 1.6f + fwd * 0.4f - Vector3.up * 0.25f, root + Vector3.up * (top * 0.6f), 40);
            Cam.transform.position = eyeWorld + side * 1.6f + fwd * 0.4f - Vector3.up * 0.25f; Cam.transform.LookAt(root + Vector3.up * (top * 0.6f));
            yield return Capture("body-" + id + "-side", 0.6f);
            Check(b.GetComponentsInChildren<Renderer>().Any(r => r.enabled && r.shadowCastingMode == UnityEngine.Rendering.ShadowCastingMode.On), id + ": a scripted shot right after first person shows the body");
            Destroy(marker);
            Cam.mode = SidCamera.CamMode.Follow; Cam.target = Pl.transform;
        }

        struct Track { public float min, max, sum; public int n; public float maxOff, maxYaw; }
        Track track;
        void ResetTrack() => track = new Track { min = float.MaxValue, max = float.MinValue };
        void Sample()
        {
            var t = Pl.transform; float y = Cam.transform.position.y - t.position.y;
            track.min = Mathf.Min(track.min, y); track.max = Mathf.Max(track.max, y); track.sum += y; track.n++;
            var off = Cam.transform.position - t.position; off.y = 0;
            track.maxOff = Mathf.Max(track.maxOff, off.magnitude);
            track.maxYaw = Mathf.Max(track.maxYaw, Mathf.Abs(Mathf.DeltaAngle(t.eulerAngles.y, Cam.yaw)));
        }
        string Summ() => "eye " + F(track.min) + "-" + F(track.max) + " (mean " + F(track.sum / Mathf.Max(1, track.n)) + ", bob " + F(track.max - track.min) + "), off-centre max " + F(track.maxOff) + ", body vs view yaw max " + track.maxYaw.ToString("0.0", Ci) + " deg";

        IEnumerator Phase(string name, Vector3 input, bool run, float seconds, float turn = 0)
        {
            SidPlayer.TestInput = input; SidPlayer.TestRun = run; ResetTrack();
            var start = Pl.transform.position;
            float t0 = Time.realtimeSinceStartup;
            while (Time.realtimeSinceStartup - t0 < seconds)
            {
                Cam.yaw += turn * Time.deltaTime;
                yield return null;
                if (Time.realtimeSinceStartup - t0 > 0.6f) Sample();     // past the start-up
            }
            SidPlayer.TestInput = Vector3.zero; SidPlayer.TestRun = false;
            var moved = Pl.transform.position - start; moved.y = 0;
            Metric("first person " + name + ": " + Summ() + ", moved " + moved.magnitude.ToString("0.0", Ci) + " m");
        }

        IEnumerator Moving()
        {
            yield return Place(Street, 90);
            Cam.SetFirstPerson(true);
            yield return new WaitForSecondsRealtime(1);
            Check(Cam.FirstPersonActive, "first person is active on the street");
            yield return Phase("standing", Vector3.zero, false, 2);
            float stand = track.sum / track.n; var standT = track;
            yield return Capture("street-fp-standing");
            yield return Phase("walking", Vector3.forward, false, 3);
            float walk = track.sum / track.n; var walkT = track;
            yield return Capture("street-fp-walking", 0);
            yield return Place(Street, 90);
            yield return Phase("running", Vector3.forward, true, 3);
            float run = track.sum / track.n; var runT = track;
            yield return Capture("street-fp-running", 0);
            yield return Place(Street, 90);
            yield return Phase("walking and turning", Vector3.forward, false, 3, 60);
            var turnT = track;
            Check(Mathf.Abs(walk - stand) < 0.08f && Mathf.Abs(run - stand) < 0.12f, "walking and running keep the eye at standing height (stand " + F(stand) + ", walk " + F(walk) + ", run " + F(run) + ")");
            Check(walkT.max - walkT.min < 0.12f && runT.max - runT.min < 0.16f, "head bob stays gentle (walk " + F(walkT.max - walkT.min) + ", run " + F(runT.max - runT.min) + ")");
            Check(new[] { standT, walkT, runT, turnT }.All(t => t.maxOff < 0.28f), "the eye stays inside the capsule while moving");
            Check(new[] { standT, walkT, runT, turnT }.All(t => t.maxYaw < 2f), "the body faces where the camera looks while walking, running and turning");
        }

        IEnumerator ReduceMotion()
        {
            yield return Place(Street, 90);
            Cam.SetFirstPerson(true);
            yield return Phase("standing (motion on)", Vector3.zero, false, 1.5f);
            float on = track.sum / track.n;
            SidSave.Settings.reduceMotion = true;
            yield return Phase("standing (reduce motion)", Vector3.zero, false, 1.5f);
            float off = track.sum / track.n;
            yield return Phase("walking (reduce motion)", Vector3.forward, false, 2.5f);
            var walkT = track;
            SidSave.Settings.reduceMotion = false;
            Check(Mathf.Abs(on - off) < 0.03f, "Reduce motion keeps the same eye height (" + F(on) + " / " + F(off) + ")");
            Check(walkT.max - walkT.min < 0.02f, "Reduce motion: no head bob while walking (" + F(walkT.max - walkT.min) + ")");
        }

        IEnumerator Neighbour()
        {
            var nora = SidNPC.All.FirstOrDefault(n => n && n.person != null && n.person.id == "nora") ?? SidNPC.All.FirstOrDefault(n => n);
            if (!nora) { Check(false, "a neighbour to look at"); yield break; }
            var at = nora.transform.position + nora.transform.forward * 1.8f;
            yield return Place(at, nora.transform.eulerAngles.y + 180);
            Cam.SetFirstPerson(true);
            yield return new WaitForSecondsRealtime(1.5f);
            float eye = Cam.transform.position.y - Pl.transform.position.y;
            var r = nora.GetComponentsInChildren<Renderer>().Where(x => x.enabled).Select(x => x.bounds).ToList();
            float npcTop = r.Count > 0 ? r.Max(x => x.max.y) - nora.transform.position.y : float.NaN;
            Metric("neighbour " + nora.name + ": height " + F(npcTop) + ", our eye " + F(eye));
            yield return Capture("fp-neighbour", 0.3f);
            Cam.SetFirstPerson(false);
            yield return Capture("tp-neighbour", 1.2f);
        }

        IEnumerator Wall()
        {
            // walk north from Beacon Avenue's sidewalk until a storefront stops us
            yield return Place(Street, 0);
            Cam.SetFirstPerson(true);
            int mask = ~(1 << 4) & ~(1 << 2);
            bool clipped = false; float closest = 9;
            SidPlayer.TestInput = Vector3.forward;
            float t0 = Time.realtimeSinceStartup;
            while (Time.realtimeSinceStartup - t0 < 6)
            {
                Cam.yaw = 0;
                yield return null;
                var p = Cam.transform.position;
                foreach (var c in Physics.OverlapSphere(p, Cam.cam.nearClipPlane * 1.2f, mask, QueryTriggerInteraction.Ignore))
                    if (!c.transform.IsChildOf(Pl.transform)) clipped = true;
                if (Physics.Raycast(p, Cam.transform.forward, out var hit, 9, mask, QueryTriggerInteraction.Ignore)) closest = Mathf.Min(closest, hit.distance);
            }
            SidPlayer.TestInput = Vector3.zero;
            Metric("into a storefront: closest surface ahead of the eye " + F(closest) + " m, near plane " + F(Cam.cam.nearClipPlane));
            Check(!clipped && closest > Cam.cam.nearClipPlane, "pressing into a wall never puts the eye inside it (closest " + F(closest) + ")");
            yield return Capture("fp-wall", 0.2f);
            Cam.pitch = 30; yield return Capture("fp-wall-down", 0.3f); Cam.pitch = -30; yield return Capture("fp-wall-up", 0.3f); Cam.pitch = 0;
        }

        IEnumerator Indoors()
        {
            var store = SidStore.Get(SidCoffeeShop.StoreId);
            if (!store || !store.room) { Metric("indoors: no coffee shop room"); yield break; }
            var room = store.room.transform;
            Cam.SetFirstPerson(false);
            SidGame.I.PlaceAt(new SidSpawn { pos = room.TransformPoint(new Vector3(0, 0.05f, 3.3f)), yaw = room.eulerAngles.y + 180, room = store.room, interior = true });
            yield return new WaitForSecondsRealtime(1.5f);
            Cam.yaw = room.eulerAngles.y + 180; Cam.pitch = 0;
            Cam.SetFirstPerson(true);
            yield return new WaitForSecondsRealtime(1.2f);
            Check(Cam.FirstPersonActive, "first person works indoors");
            var p = Cam.transform.position;
            bool roof = Physics.Raycast(p, Vector3.up, out var up, 6, ~(1 << 4) & ~(1 << 2), QueryTriggerInteraction.Ignore);
            Metric("indoors (coffee shop): eye " + F(p.y - Pl.transform.position.y) + ", ceiling " + (roof ? F(up.distance) + " m above the eye" : "none found"));
            Check(!roof || up.distance > 0.4f, "indoors the eye sits well under the ceiling");
            yield return Capture("fp-indoors", 0.3f);
            SidPlayer.TestInput = Vector3.forward; yield return new WaitForSecondsRealtime(1.5f); SidPlayer.TestInput = Vector3.zero;
            yield return Capture("fp-indoors-walked", 0.3f);
            Cam.SetFirstPerson(false);
            SidGame.I.PlaceAt(new SidSpawn { pos = Street, yaw = 90 });
            yield return new WaitForSecondsRealtime(1.5f);
        }

        IEnumerator GroundSit()
        {
            yield return Place(Street + new Vector3(0, 0, 0), 90);
            Cam.SetFirstPerson(true);
            yield return new WaitForSecondsRealtime(1);
            float stand = Cam.transform.position.y - Pl.transform.position.y;
            float floorY = Pl.transform.position.y;
            bool sat = Pl.SitOnGround();
            yield return new WaitForSecondsRealtime(2.5f);
            float sit = Cam.transform.position.y - floorY;
            Metric("sitting on the ground: eye " + F(sit) + " (standing " + F(stand) + "), sat " + sat);
            if (sat) Check(sit < stand - 0.25f && sit > 0.6f, "sitting lowers the eye to a seated height (" + F(sit) + ")");
            yield return Capture("fp-sitting", 0.2f);
            Pl.Stand();
            yield return new WaitForSecondsRealtime(1.5f);
            float back = Cam.transform.position.y - Pl.transform.position.y;
            Check(Mathf.Abs(back - stand) < 0.05f, "standing up brings the eye back (" + F(back) + ")");
            // a bench or chair: the nearest outdoor seat to Beacon Avenue
            var seat = FindObjectsByType<SidInteractable>(FindObjectsSortMode.None).Where(i => i && i.seat && i.isActiveAndEnabled && i.transform.position.y > -5)
                .OrderBy(i => (i.seat.position - Street).sqrMagnitude).FirstOrDefault();
            if (!seat) { Metric("no seat found to sit on"); yield break; }
            yield return Place(seat.seat.position + seat.seat.forward * 1.0f + Vector3.up * 0.1f, seat.seat.eulerAngles.y);
            float floor = Pl.transform.position.y;
            Pl.SitOn(seat);
            yield return new WaitForSecondsRealtime(2.5f);
            Cam.yaw = seat.seat.eulerAngles.y; Cam.pitch = 0;
            yield return new WaitForSecondsRealtime(0.5f);
            float bench = Cam.transform.position.y - seat.seat.position.y;
            Metric("sitting on " + seat.name + " (" + seat.label + ", seat top " + F(seat.seatTop) + "): eye " + F(bench) + " above the seat point, player root " + F(Pl.transform.position.y - seat.seat.position.y) + ", standing floor " + F(floor - seat.seat.position.y) + ", head bone " + F(Pl.body.animator.GetBoneTransform(HumanBodyBones.Head).position.y - seat.seat.position.y));
            Check(Pl.IsSeated && bench < stand - 0.1f && bench > seat.seatTop + 0.4f, "sitting on a seat puts the eye at a seated height (" + F(bench) + ")");
            yield return Capture("fp-bench", 0.1f);
            Pl.Stand();
            yield return new WaitForSecondsRealtime(1.5f);
        }

        IEnumerator Swim()
        {
            Cam.SetFirstPerson(false);
            yield return Place(new Vector3(34, 0.5f, -42), 250);
            yield return new WaitForSecondsRealtime(1.5f);
            Cam.SetFirstPerson(true);
            yield return Phase("swimming", Vector3.forward, false, 2.5f);
            float sea = SidWorld.I.seaY;
            Metric("swimming " + Pl.Swimming + ": eye above the sea " + F(track.min + Pl.transform.position.y - sea) + "-" + F(track.max + Pl.transform.position.y - sea));
            if (Pl.Swimming) Check(Cam.transform.position.y > sea + 0.25f && Cam.transform.position.y < sea + 1.0f, "swimming the eye rides just above the waves (" + F(Cam.transform.position.y - sea) + ")");
            yield return Capture("fp-swimming", 0.1f);
            Cam.SetFirstPerson(false);
            SidGame.I.PlaceAt(new SidSpawn { pos = Street, yaw = 90 });
            yield return new WaitForSecondsRealtime(1.5f);
        }

        IEnumerator Switching()
        {
            yield return Place(Street, 90);
            Cam.SetFirstPerson(false); Cam.distance = 4.2f;
            yield return new WaitForSecondsRealtime(1.2f);
            yield return Capture("switch-tp-before", 0);
            bool ok = true; string why = "";
            for (int k = 0; k < 3; k++)
            {
                Cam.SetFirstPerson(true);
                yield return new WaitForSecondsRealtime(0.8f);
                bool hidden = Pl.body.GetComponentsInChildren<Renderer>().All(r => r.shadowCastingMode == UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly || r.shadowCastingMode == UnityEngine.Rendering.ShadowCastingMode.Off);
                float eye = Cam.transform.position.y - Pl.transform.position.y;
                if (!Cam.FirstPersonActive || !hidden) { ok = false; why += " fp" + k + (hidden ? "" : " body visible"); }
                if (k == 0) { yield return Capture("switch-fp", 0); Metric("switch: first person eye " + F(eye)); }
                Cam.SetFirstPerson(false);
                yield return new WaitForSecondsRealtime(1.2f);
                bool shown = Pl.body.GetComponentsInChildren<Renderer>().Any(r => r.shadowCastingMode == UnityEngine.Rendering.ShadowCastingMode.On);
                float behind = Vector3.Distance(Cam.transform.position, Pl.transform.position + Vector3.up * 1.4f);
                if (Cam.FirstPersonActive || !shown || behind < 1.5f) { ok = false; why += " tp" + k + (shown ? "" : " body hidden") + " dist " + F(behind); }
            }
            yield return Capture("switch-tp-after", 0);
            Check(ok, "first / third person switch back and forth cleanly (body hidden in first person, shown and followed in third)" + why);
            Cam.SetFirstPerson(false);
        }

        static void HidePlotHighlights()
        {
            foreach (var r in FindObjectsByType<Renderer>(FindObjectsSortMode.None))
                if (r.enabled && r.sharedMaterial && r.sharedMaterial.shader && r.sharedMaterial.shader.name == "Sidney/PlotHighlight") r.enabled = false;
        }

        IEnumerator Capture(string name, float delay = 0.5f)
        {
            if (delay > 0) yield return new WaitForSecondsRealtime(delay);
            HidePlotHighlights();
            yield return new WaitForEndOfFrame();
            var cam = Cam.cam; var previous = cam.targetTexture; var active = RenderTexture.active;
            var rt = RenderTexture.GetTemporary(Screen.width, Screen.height, 24, RenderTextureFormat.ARGB32);
            cam.targetTexture = rt; cam.Render(); RenderTexture.active = rt;
            var t = new Texture2D(Screen.width, Screen.height, TextureFormat.RGB24, false); t.ReadPixels(new Rect(0, 0, t.width, t.height), 0, 0); t.Apply();
            File.WriteAllBytes(Path.Combine(folder, name + ".png"), t.EncodeToPNG());
            Destroy(t);
            cam.targetTexture = previous; RenderTexture.active = active; RenderTexture.ReleaseTemporary(rt);
        }
    }
}
