using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering;

namespace SidneyHarbor.Game
{
    /// <summary>Opt-in (-sidneyCameraSightAudit &lt;dir&gt; -sidneySaveDir &lt;dir&gt;) check of the follow camera's view of
    /// the player out in the town (SH-059): leaving buildings, standing and walking beside houses and under trees, and
    /// driving.  It does not trust the camera's own judgement: every figure is measured from pictures the camera
    /// really draws — the share of the player's (or the car's) pixels that are on screen with nothing in front — and
    /// every place is measured twice, with the camera of before (SidCameraSight off) and the camera of now.
    /// It also checks that the view meets you from the front at a door, that getting into and out of the car never
    /// cuts, and that nothing in the town was hidden, faded or cut away to get the view.
    /// Writes checks.txt and before / after pictures to the folder.</summary>
    public sealed class SidCameraSightAudit : MonoBehaviour
    {
        const string Flag = "-sidneyCameraSightAudit";
        const int W = 480, H = 270, Alone = 31;
        const int Mask = ~(1 << 4) & ~(1 << 2) & ~(1 << 8);
        static readonly CultureInfo Ci = CultureInfo.InvariantCulture;
        static string F(float v) => v.ToString("0.00", Ci);
        static string Pct(float v) => v < 0 ? "off screen" : Mathf.RoundToInt(v * 100) + "%";

        readonly List<string> lines = new List<string>();
        string folder; int failures, errors; bool finished; float started;
        Texture2D shotA, shotB, shotC;

        static SidGame Game => SidGame.I;
        static SidPlayer Pl => SidPlayer.I;
        static SidCamera Cam => SidCamera.I;
        static bool Playing => Game && Game.Started && Game.Mode == SidGame.GameMode.Play;
        float Elapsed => Time.realtimeSinceStartup - started;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (SidSave.Arg(Flag) != null && SidSave.Arg("-sidneySaveDir") != null && !FindAnyObjectByType<SidCameraSightAudit>())
                new GameObject("Camera sight checks").AddComponent<SidCameraSightAudit>();
        }
        void Awake()
        {
            folder = Path.GetFullPath(SidSave.Arg(Flag)); Directory.CreateDirectory(folder);
            started = Time.realtimeSinceStartup;
            Application.logMessageReceived += Log;
            StartCoroutine(Guarded()); StartCoroutine(Watchdog());
        }
        void OnDestroy() { Application.logMessageReceived -= Log; SidCameraSight.Enabled = true; }
        void Log(string m, string s, LogType t)
        {
            if (t != LogType.Error && t != LogType.Exception) return;
            errors++; Write("ERROR " + m + " " + (s ?? "").Split('\n').FirstOrDefault());
        }
        void Write(string line) { lines.Add(line); try { File.WriteAllLines(Path.Combine(folder, "checks.txt"), lines); } catch { } }
        void Check(bool ok, string label) { if (!ok) failures++; Write((ok ? "PASS " : "FAIL ") + label); }
        void Info(string label) => Write("INFO " + label);
        IEnumerator Watchdog() { yield return new WaitForSecondsRealtime(1500); if (!finished) { Check(false, "finished within twenty-five minutes"); Finish(); } }
        void Finish()
        {
            if (finished) return; finished = true;
            SidCameraSight.Enabled = true;
            Write("RESULT " + (failures == 0 && errors == 0 ? "PASS" : "FAIL") + " failures=" + failures + " errors=" + errors);
            Application.Quit(failures == 0 && errors == 0 ? 0 : 1);
#if UNITY_EDITOR
            UnityEditor.EditorApplication.Exit(failures == 0 && errors == 0 ? 0 : 1);
#endif
        }
        /// <summary>A step that throws (in any nested step) must not leave the run hanging in Play Mode.</summary>
        IEnumerator Guarded()
        {
            var stack = new Stack<IEnumerator>(); stack.Push(Run());
            while (stack.Count > 0)
            {
                object step = null; bool more;
                try { more = stack.Peek().MoveNext(); if (more) step = stack.Peek().Current; }
                catch (Exception e) { errors++; Write("ERROR the checks stopped: " + e.GetType().Name + " " + e.Message + " " + (e.StackTrace ?? "").Split('\n').FirstOrDefault()); break; }
                if (!more) { stack.Pop(); continue; }
                if (step is IEnumerator nested) { stack.Push(nested); continue; }
                yield return step;
            }
            Finish();
        }
        IEnumerator Until(Func<bool> p, float seconds) { float end = Time.realtimeSinceStartup + seconds; while (!p() && Time.realtimeSinceStartup < end) yield return null; }
        /// <summary>Game time for the camera to settle (and never fewer than a dozen frames, however slow the machine).</summary>
        IEnumerator Settle(float seconds = 2.4f)
        {
            float end = Time.time + seconds; int frames = 0;
            float give = Time.realtimeSinceStartup + seconds * 6 + 5;
            while ((Time.time < end || frames < 12) && Time.realtimeSinceStartup < give) { frames++; yield return null; }
        }
        static Vector3 Flat(Vector3 v) { v.y = 0; return v; }
        static bool Ground(Vector3 p, out Vector3 at)
        {
            at = p;
            if (!Physics.Raycast(p + Vector3.up * 6, Vector3.down, out var hit, 14, Mask, QueryTriggerInteraction.Ignore) || hit.normal.y < 0.7f) return false;
            at = hit.point + Vector3.up * 0.05f;
            return !Physics.CheckCapsule(at + Vector3.up * 0.4f, at + Vector3.up * 1.4f, 0.3f, Mask, QueryTriggerInteraction.Ignore);
        }

        // ------------------------------------------------------------------ what the camera really shows
        static Renderer[] Parts(Component root) => root.GetComponentsInChildren<Renderer>().Where(r => r is MeshRenderer || r is SkinnedMeshRenderer).ToArray();
        Renderer[] Subject() => SidVehicle.Inside ? Parts(SidVehicle.Inside) : Parts(Pl);

        Color32[] Read(RenderTexture rt, ref Texture2D into)
        {
            if (!into) into = new Texture2D(W, H, TextureFormat.RGB24, false);
            var keep = RenderTexture.active; RenderTexture.active = rt;
            into.ReadPixels(new Rect(0, 0, W, H), 0, 0); into.Apply();
            RenderTexture.active = keep;
            return into.GetPixels32();
        }

        /// <summary>The share of these renderers' pixels the camera shows with nothing in front of them, from three
        /// pictures of this very frame: the view as it is, the view without them, and them alone.  -1: not on screen.</summary>
        float Seen(Renderer[] parts, string picture = null)
        {
            var cam = Cam.cam;
            var live = parts.Where(r => r && r.gameObject.activeInHierarchy).ToArray();
            if (live.Length == 0) return -1;
            var rt = RenderTexture.GetTemporary(W, H, 24, RenderTextureFormat.ARGB32);
            var keepTarget = cam.targetTexture; int mask = cam.cullingMask; var flags = cam.clearFlags; var back = cam.backgroundColor;
            var shadows = live.Select(r => r.shadowCastingMode).ToArray();
            var layers = live.Select(r => r.gameObject.layer).ToArray();
            var off = live.Select(r => r.forceRenderingOff).ToArray();
            var on = live.Select(r => r.enabled).ToArray();
            // (what could hide them is near them: the far town and the shadow pass are left out, or one measurement
            // takes twelve seconds here and the graphics device gives up half way through the run)
            float far = cam.farClipPlane; var shade = QualitySettings.shadows;
            Color32[] a, b, c;
            try
            {
                cam.targetTexture = rt;
                cam.farClipPlane = picture != null ? 140f : 45f; QualitySettings.shadows = ShadowQuality.Disable;
                // (their shadow is not them: it is left out of both views; a body the camera has hidden stays hidden)
                for (int i = 0; i < live.Length; i++) if (shadows[i] != ShadowCastingMode.ShadowsOnly) live[i].shadowCastingMode = ShadowCastingMode.Off;
                cam.Render(); a = Read(rt, ref shotA);
                if (picture != null) File.WriteAllBytes(Path.Combine(folder, picture + ".png"), shotA.EncodeToPNG());
                for (int i = 0; i < live.Length; i++) live[i].forceRenderingOff = true;
                cam.Render(); b = Read(rt, ref shotB);
                for (int i = 0; i < live.Length; i++)
                {
                    live[i].forceRenderingOff = false; live[i].enabled = true;
                    live[i].shadowCastingMode = ShadowCastingMode.Off; live[i].gameObject.layer = Alone;
                }
                cam.cullingMask = 1 << Alone; cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(1, 0, 1, 1);
                cam.Render(); c = Read(rt, ref shotC);
            }
            finally
            {
                for (int i = 0; i < live.Length; i++)
                {
                    if (!live[i]) continue;
                    live[i].forceRenderingOff = off[i]; live[i].enabled = on[i];
                    live[i].shadowCastingMode = shadows[i]; live[i].gameObject.layer = layers[i];
                }
                cam.cullingMask = mask; cam.clearFlags = flags; cam.backgroundColor = back; cam.targetTexture = keepTarget;
                cam.farClipPlane = far; QualitySettings.shadows = shade;
                RenderTexture.ReleaseTemporary(rt);
            }
            int all = 0, shown = 0;
            for (int i = 0; i < c.Length; i++)
            {
                var k = c[i];
                if (k.g < 70 && k.r > 170 && k.b > 170) continue;        // the key colour: not them
                all++;
                var p = a[i]; var q = b[i];
                if (Mathf.Abs(p.r - q.r) > 10 || Mathf.Abs(p.g - q.g) > 10 || Mathf.Abs(p.b - q.b) > 10) shown++;
            }
            return all < 10 ? -1 : shown / (float)all;
        }

        // ------------------------------------------------------------------ before and after, place by place
        sealed class Place { public string name; public float before = -2, after = -2, frontBefore = float.NaN, frontAfter = float.NaN; public bool inside; }
        readonly List<Place> places = new List<Place>();
        Place At(string name) { var p = places.Find(x => x.name == name); if (p == null) places.Add(p = new Place { name = name }); return p; }

        /// <summary>How far round from straight in front of the player the camera stands (0 = face on, 180 = from behind).</summary>
        static float FrontAngle()
        {
            var to = Flat(Cam.transform.position - Pl.transform.position);
            return to.sqrMagnitude < 0.01f ? 0 : Vector3.Angle(Flat(Pl.transform.forward), to);
        }

        IEnumerator Measure(string name, bool after, bool picture = false, float settle = 2.4f)
        {
            yield return Settle(settle);
            var p = At(name);
            float seen = Seen(Subject(), picture ? Slug(name) + (after ? "-after" : "-before") : null);
            if (after) { p.after = seen; p.frontAfter = FrontAngle(); p.inside = SidCameraSight.Inside(Cam.transform.position); }
            else { p.before = seen; p.frontBefore = FrontAngle(); }
            Info((after ? "now    " : "before ") + name + ": " + Pct(seen) + " shows; camera " + F(FrontAngle()) + " degrees round from face on, looking down " + F(Cam.transform.eulerAngles.x)
                + ", " + F(Vector3.Distance(Cam.transform.position, Cam.target.position)) + " m away, lifted " + F(Cam.OverheadLift) + ", at " + Cam.target.position.ToString("F0"));
            if (seen < 0.6f) Info("       in the way: " + InTheWay());
        }
        /// <summary>What is drawn along the line from the lens to the player (by its bounds): what to look at when a view is spoilt.</summary>
        static string InTheWay()
        {
            var from = Cam.transform.position; var to = Cam.target.position + Vector3.up * 0.9f;
            var ray = new Ray(from, (to - from).normalized); float length = Vector3.Distance(from, to);
            var found = new List<string>();
            foreach (var r in FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None))
            {
                if (!r.enabled || r.transform.IsChildOf(Cam.target) || r.bounds.size.y < 0.8f || r.bounds.size.x > 60 || r.bounds.size.z > 60) continue;
                if (!r.bounds.IntersectRay(ray, out float d) || d > length) continue;
                string path = r.name; var t = r.transform.parent;
                for (int k = 0; k < 2 && t; k++, t = t.parent) path = t.name + "/" + path;
                found.Add(path + " " + r.bounds.size.ToString("F1") + " at " + F(d) + " m" + (r.bounds.Contains(to) ? " (the player inside its bounds)" : ""));
                if (found.Count >= 7) break;
            }
            return found.Count == 0 ? "nothing with bounds on the line" : string.Join("; ", found);
        }
        static string Slug(string s) => new string(s.ToLowerInvariant().Select(ch => char.IsLetterOrDigit(ch) ? ch : '-').ToArray());

        IEnumerator Run()
        {
            yield return new WaitForSecondsRealtime(5);
            Game.NewGame("Camera check", new SidLook { modelId = SidLooks.DefaultModel });
            yield return Until(() => Playing, 150);
            Check(Playing, "a fresh adventure starts");
            if (!Playing) yield break;
            var world = SidWorld.I; world.clockRunning = false; world.SetWeatherChoice(1);
            SidSave.State.minutes = 13 * 60;
            yield return new WaitForSecondsRealtime(3);
            Check(SidPov.Click && Cam.mode == SidCamera.CamMode.Follow, "point and click play, the Follow view");
            yield return Until(() => SidCameraSight.Scans >= 3, 40);
            try { File.WriteAllLines(Path.Combine(folder, "sight.txt"), SidCameraSight.Describe(100000)); } catch { }
            Info(SidCameraSight.Describe(0)[0]);
            Check(SidCameraSight.Boxes > 20 && SidCameraSight.Crowns > 20 && SidCameraSight.Trunks > 20, "the camera knows the town's roofs, crowns and trunks (" + SidCameraSight.Boxes + " building parts, " + SidCameraSight.Crowns + " crowns, " + SidCameraSight.Trunks + " trunks)");

            int drawn = FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None).Count(r => r.enabled && r.shadowCastingMode != ShadowCastingMode.ShadowsOnly);
            float t0 = Time.realtimeSinceStartup;
            float first = Seen(Subject(), "start");
            Info("one measurement (three pictures) takes " + F(Time.realtimeSinceStartup - t0) + " s here; at the start the player shows " + Pct(first));

            var housing = SidHousing.I; var mine = housing ? housing.Mine : null;
            var stores = SidStore.All.Where(s => s && s.room && s.outside).OrderBy(s => (s.outside.position - Pl.transform.position).sqrMagnitude).Take(6).ToList();
            var houses = Houses(mine != null ? mine.outside.position : Pl.transform.position, 3);
            var trees = Trees(mine != null ? mine.outside.position : Pl.transform.position, 6);
            Info("places: " + (mine != null ? "a home, " : "no home, ") + stores.Count + " shops, " + houses.Count + " house sides, " + trees.Count + " trees");

            // (-sidneyCameraSightPart car | walk: only the driving half, or only click-to-move, for a quick second look)
            string part = SidSave.Arg("-sidneyCameraSightPart");
            bool carOnly = part == "car", walkOnly = part == "walk";
            // ---- click to move: the view turns to look where the walk is going
            if (!carOnly) yield return ClickTurns(mine);
            if (walkOnly) { Check(errors == 0, "no errors or exceptions in the log (" + errors + ")"); yield break; }
            for (int pass = 0; pass < 2 && !carOnly; pass++)
            {
                bool after = pass == 1;
                SidCameraSight.Enabled = after;
                Info(after ? "---- the camera now" : "---- the camera before (SidCameraSight off)");

                // ---- out of a door: your home, then the shops
                if (mine != null && mine.ctx != null)
                {
                    Game.PlaceAt(mine.ctx.entrance);
                    yield return new WaitForSecondsRealtime(0.8f);
                    Game.PlaceAt(mine.ctx.outside);
                    yield return Measure("leaving home", after, true);
                }
                foreach (var s in stores)
                {
                    if (Elapsed > 1100) break;
                    var door = SidInteractable.All.FirstOrDefault(i => i && i.kind == SidKind.Door && i.target && SidRoom.Of(i.target) == s.room && !SidRoom.Of(i.transform));
                    if (!door) continue;
                    Game.PlaceAt(new SidSpawn { pos = door.target.position, yaw = door.target.eulerAngles.y, room = s.room, interior = true });
                    yield return new WaitForSecondsRealtime(0.8f);
                    Game.PlaceAt(new SidSpawn { pos = s.outside.position, yaw = s.outside.eulerAngles.y });
                    yield return Measure("leaving " + s.id, after, true);
                }

                // ---- beside a house, the camera on the house's side of you (where it used to follow you out)
                for (int i = 0; i < houses.Count && Elapsed < 1150; i++)
                {
                    Game.PlaceAt(new SidSpawn { pos = houses[i].at, yaw = houses[i].yaw });
                    yield return Measure("beside house " + (i + 1), after, true, 3.2f);
                }

                // ---- under a tree, the crown between the lens and you
                for (int i = 0; i < trees.Count && Elapsed < 1200; i++)
                {
                    Game.PlaceAt(new SidSpawn { pos = trees[i].at, yaw = trees[i].yaw });
                    yield return Measure("under tree " + (i + 1), after, true, 3.2f);
                }

                // ---- walking along the street outside home
                if (mine != null && Elapsed < 1250) yield return Walk(mine, after);

            }
            // ---- the car: getting in, parked at home, driving, getting out (last: a drive ends across town)
            for (int pass = 0; pass < 2 && Elapsed < 1300; pass++)
            {
                SidCameraSight.Enabled = pass == 1;
                yield return Drive(pass == 1);
            }
            SidCameraSight.Enabled = true;

            // ---- the figures
            float sumBefore = 0, sumAfter = 0; int both = 0;
            foreach (var p in places)
            {
                if (p.after < -1) continue;
                string was = p.before < -1 ? "not measured" : Pct(p.before);
                bool door = p.name.StartsWith("leaving ");
                Check(p.after >= 0.6f, p.name + ": in plain view (" + Pct(p.after) + " of the " + (p.name.StartsWith("car") ? "car" : "player") + " shows; before " + was + ")");
                if (door) Check(p.frontAfter <= 95f, p.name + ": seen from the front (the camera stands " + F(p.frontAfter) + " degrees round from face on; before " + F(p.frontBefore) + ")");
                // (a crown is known as a rounded shape, not leaf by leaf: what counts is the lens in it AND the view spoilt)
                Check(!(p.inside && p.after < 0.85f), p.name + ": the lens is not in among leaves or under a roof" + (p.inside ? " (inside a crown's outline, the view clear)" : ""));
                if (p.before >= -1) { sumBefore += Mathf.Max(0, p.before); sumAfter += Mathf.Max(0, p.after); both++; }
            }
            if (both > 0) Info("on average " + Pct(sumAfter / both) + " of the player or car shows now, " + Pct(sumBefore / both) + " before, over " + both + " places");

            // ---- the town is as it was: nothing hidden, faded or cut away for the view
            yield return null;
            int drawnNow = FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None).Count(r => r.enabled && r.shadowCastingMode != ShadowCastingMode.ShadowsOnly);
            Info("town renderers drawn: " + drawn + " at the start, " + drawnNow + " now");
            Check(Shader.GetGlobalVector("_SidneyPovFocus").w < 0.01f, "no leaves are opened up round the player (the foliage cut-out is off)");
            Check(SidFoliageFade.Hidden.Count == 0, "no plant is hidden for the camera");
            Check(errors == 0, "no errors or exceptions in the log (" + errors + ")");
        }

        // ------------------------------------------------------------------ places
        struct Spot { public Vector3 at; public float yaw; }

        /// <summary>Spots a few steps out from each side of the nearest lived-in houses, facing away from the house:
        /// the camera, behind you, starts on the house's side.</summary>
        List<Spot> Houses(Vector3 near, int count)
        {
            var list = new List<Spot>();
            var fronts = FindObjectsByType<BoxCollider>(FindObjectsSortMode.None)
                .Where(b => b.enabled && b.transform.Find("Residential frontage") && b.size.y > 3f)
                .OrderBy(b => (b.bounds.center - near).sqrMagnitude).Take(count);
            foreach (var box in fronts)
            {
                var centre = box.transform.TransformPoint(box.center);
                var half = Vector3.Scale(box.size, box.transform.lossyScale) * 0.5f;
                for (int side = 0; side < 4; side++)
                {
                    var dir = box.transform.rotation * (side == 0 ? Vector3.forward : side == 1 ? Vector3.right : side == 2 ? Vector3.back : Vector3.left);
                    float reach = (side % 2 == 0 ? Mathf.Abs(half.z) : Mathf.Abs(half.x)) + 3.2f;
                    if (!Ground(centre + dir * reach, out var at)) continue;
                    list.Add(new Spot { at = at, yaw = Quaternion.LookRotation(Flat(dir)).eulerAngles.y });
                }
            }
            return list;
        }

        /// <summary>Spots under the edge of the nearest tall crowns, facing away from the trunk.</summary>
        List<Spot> Trees(Vector3 near, int count)
        {
            var list = new List<Spot>();
            var crowns = FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None)
                .Where(r => r.enabled && r.bounds.size.y > 3.2f && r.bounds.size.y < 14f && Mathf.Max(r.bounds.size.x, r.bounds.size.z) < 12f && (r.bounds.center - near).sqrMagnitude < 150 * 150 && SidFoliage.IsPlantRenderer(r))
                .OrderBy(r => (r.bounds.center - near).sqrMagnitude).ToList();
            foreach (var r in crowns)
            {
                if (list.Count >= count) break;
                var b = r.bounds;
                for (int k = 0; k < 4; k++)
                {
                    var dir = Quaternion.Euler(0, 45 + 90 * k, 0) * Vector3.forward;
                    var p = new Vector3(b.center.x, b.min.y, b.center.z) + dir * Mathf.Max(1.1f, Mathf.Min(b.extents.x, b.extents.z) * 0.55f);
                    if (!Ground(p, out var at) || Mathf.Abs(at.y - b.min.y) > 1.2f) continue;
                    list.Add(new Spot { at = at, yaw = Quaternion.LookRotation(dir).eulerAngles.y });
                    break;
                }
            }
            return list;
        }

        // ------------------------------------------------------------------ click to move turns the view
        static float Heading(Vector3 from, Vector3 to) { var d = Flat(to - from); return Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg; }
        static float Off(float heading) => Mathf.Abs(Mathf.DeltaAngle(Cam.transform.eulerAngles.y, heading));

        /// <summary>One click: where the view looks from the frame of the click until it has settled, sampled every frame.</summary>
        IEnumerator Click(string name, Vector3 goal, float seconds, System.Action<float, float, float, float, bool> done)
        {
            float yaw0 = Cam.transform.eulerAngles.y, dist0 = Cam.Reach;
            float want = Heading(Pl.transform.position, goal);
            Pl.Click.GoTo(goal);
            float started = -1, fastest = 0, zoomed = 0, t = 0, last = yaw0, made = 0; bool goalSeen = false;
            float end = Time.time + seconds; int frames = 0;
            while ((Time.time < end || frames < 8) && frames < 900)
            {
                frames++; made = Time.deltaTime; yield return null;
                float now = Cam.transform.eulerAngles.y; t += made;
                if (started < 0 && Mathf.Abs(Mathf.DeltaAngle(yaw0, now)) > 1f) started = t;
                if (made > 0) fastest = Mathf.Max(fastest, Mathf.Abs(Mathf.DeltaAngle(last, now)) / made);
                last = now;
                zoomed = Mathf.Max(zoomed, Mathf.Abs(Cam.Reach - dist0));
                var vp = Cam.cam.WorldToViewportPoint(goal + Vector3.up * 0.1f);
                if (t > 1.2f && vp.z > 0 && vp.x > 0.03f && vp.x < 0.97f && vp.y > 0.03f && vp.y < 0.97f) goalSeen = true;
            }
            Info(name + ": the destination is " + F(Mathf.Abs(Mathf.DeltaAngle(yaw0, want))) + " degrees round from where the view looked; the view began to turn " + (started < 0 ? "never" : F(started) + " s after the click")
                + ", turned at most " + F(fastest) + " degrees a second, and ended " + F(Off(Heading(Pl.transform.position, goal))) + " degrees off the way to the destination; camera distance changed by at most " + F(zoomed) + " m");
            done(started, fastest, zoomed, Off(Heading(Pl.transform.position, goal)), goalSeen);
        }

        IEnumerator ClickTurns(SidHousing.House mine)
        {
            SidCameraSight.Enabled = true;
            var home = mine != null ? new SidSpawn { pos = mine.outside.position, yaw = mine.outside.eulerAngles.y } : Game.TownStart();
            Game.PlaceAt(home);
            yield return Settle(2f);
            var at = Pl.transform.position; var fwd = Flat(Pl.transform.forward).normalized; var right = Vector3.Cross(Vector3.up, fwd);
            // along the street to the right of where the view looks, then back the other way, then a third way
            Vector3 Spot(Vector3 p) => Ground(p, out var g) ? g : p;
            var first = Spot(at + fwd * 3.5f + right * 16f); var second = Spot(at + fwd * 3.5f - right * 14f);
            float began = 0, fastest = 0, zoom = 0, off = 0; bool seen = false;
            yield return Click("a click to the right", first, 2.6f, (b, f, z, o, s) => { began = b; fastest = f; zoom = z; off = o; seen = s; });
            Check(began >= 0 && began < 0.35f, "click to move: the view starts turning with the click (" + (began < 0 ? "it never turned" : F(began) + " s after it") + ")");
            Check(off < 30f, "click to move: the view comes round to the way the walk is going (" + F(off) + " degrees off after 2.6 s)");
            Check(fastest < 200f, "click to move: it turns smoothly, no snap (" + F(fastest) + " degrees a second at most)");
            Check(zoom < 2.5f && Mathf.Abs(Cam.Reach - SidPov.Follow.distance * Mathf.Clamp(SidSave.Settings.viewZoom <= 0 ? 1 : SidSave.Settings.viewZoom, SidPov.MinZoom, SidPov.MaxZoom)) < 0.6f,
                "click to move: the camera keeps its distance (" + F(Cam.Reach) + " m once round; it came in by " + F(zoom) + " m at most on the way, past a tree)");
            Check(seen, "click to move: the destination is in the picture as the player walks to it");
            Check(Cam.FollowingWalk && Pl.Click.Active, "click to move: the walk goes on, the view with it");
            float shown = Seen(Subject(), "click-turn-first");
            Check(shown >= 0.6f, "click to move: the player is in plain view on the way (" + Pct(shown) + ")");
            // a new click the other way, in the middle of the walk
            yield return Click("a new click the other way", second, 3.4f, (b, f, z, o, s) => { began = b; fastest = f; zoom = z; off = o; seen = s; });
            Check(began >= 0 && began < 0.35f, "a new destination: the view starts turning at once (" + (began < 0 ? "it never turned" : F(began) + " s") + ")");
            Check(off < 30f, "a new destination: the view comes round to the new way (" + F(off) + " degrees off after 3.4 s)");
            Check(fastest < 200f, "a new destination: smoothly (" + F(fastest) + " degrees a second at most)");
            Check(zoom < 2.5f && Mathf.Abs(Cam.Reach - SidPov.Follow.distance * Mathf.Clamp(SidSave.Settings.viewZoom <= 0 ? 1 : SidSave.Settings.viewZoom, SidPov.MinZoom, SidPov.MaxZoom)) < 0.6f,
                "a new destination: the camera keeps its distance (" + F(Cam.Reach) + " m once round; it came in by " + F(zoom) + " m at most on the way)");
            Check(seen, "a new destination: it is in the picture");
            shown = Seen(Subject(), "click-turn-second");
            Check(shown >= 0.6f, "a new destination: the player is in plain view (" + Pct(shown) + ")");
            // the way ahead: more of the picture is in front of the player than behind
            var ahead = Cam.cam.WorldToViewportPoint(Pl.transform.position + Flat(Pl.transform.forward).normalized * 12f);
            var feet = Cam.cam.WorldToViewportPoint(Pl.transform.position);
            Info("walking: the player's feet are " + F(feet.y) + " up the picture, a spot 12 m ahead " + F(ahead.y) + " up it");
            Check(ahead.z > 0 && ahead.y > feet.y && ahead.y < 0.98f && feet.y < 0.5f, "walking: the way ahead fills the picture above the player (12 m ahead is on screen)");
            // the player's own turning still has the last word for a moment
            float before = Cam.transform.eulerAngles.y; Cam.Turn(70);
            yield return Settle(0.9f);
            Check(Mathf.Abs(Mathf.DeltaAngle(before + 70, Cam.transform.eulerAngles.y)) < 25f, "walking: turning the view yourself still works (it went " + F(Mathf.DeltaAngle(before, Cam.transform.eulerAngles.y)) + " of 70 degrees)");
            Pl.Click.Stop();
            yield return Settle(1.0f);
            // a step or two is not worth turning the town for; and standing still the view stays put
            float still = Cam.transform.eulerAngles.y;
            Pl.Click.GoTo(Spot(Pl.transform.position - Flat(Cam.transform.forward).normalized * 0.9f));
            yield return Settle(1.4f);
            Check(Mathf.Abs(Mathf.DeltaAngle(still, Cam.transform.eulerAngles.y)) < 12f, "a step back: the view does not swing round for it (" + F(Mathf.Abs(Mathf.DeltaAngle(still, Cam.transform.eulerAngles.y))) + " degrees)");
            Pl.Click.Stop();
            yield return Settle(0.6f);
            still = Cam.transform.eulerAngles.y;
            yield return Settle(1.5f);
            Check(Mathf.Abs(Mathf.DeltaAngle(still, Cam.transform.eulerAngles.y)) < 2f && !Cam.FollowingWalk, "standing still: the view keeps its heading");
        }

        // ------------------------------------------------------------------ walking
        IEnumerator Walk(SidHousing.House mine, bool after)
        {
            Game.PlaceAt(new SidSpawn { pos = mine.outside.position, yaw = mine.outside.eulerAngles.y });
            yield return Settle(1.5f);
            var along = mine.plot != null ? mine.plot.Right : Pl.transform.right;
            Vector3 goal = Pl.transform.position + along * 26f + Flat(Pl.transform.forward) * 3f;
            if (Ground(goal, out var g)) goal = g;
            Pl.Click.GoTo(goal);
            yield return null; yield return null;
            Info("walk (" + (after ? "now" : "before") + "): heading for a spot " + F(Vector3.Distance(Pl.transform.position, goal)) + " m away; walking " + Pl.Click.Active + ", controls "
                + Game.CanUseGameplayInput + ", pins " + SidLocationPins.Open + ", frozen " + Pl.frozen + ", mode " + Game.Mode + ", seated " + Pl.IsSeated);
            float least = 2, sum = 0, swing = 0; int n = 0, inside = 0, plain = 0; float lastYaw = Cam.transform.eulerAngles.y; string looks = "";
            var from = Pl.transform.position;
            for (int i = 0; i < 9 && Elapsed < 1350; i++)
            {
                float end = Time.time + 1.1f; int frames = 0;
                while (Time.time < end || frames < 4)
                {
                    frames++; float made = Time.deltaTime; yield return null;
                    // (the camera moves after this coroutine's turn: the step seen now was made with last frame's time)
                    if (made > 0) swing = Mathf.Max(swing, Mathf.Abs(Mathf.DeltaAngle(lastYaw, Cam.transform.eulerAngles.y)) / made);
                    lastYaw = Cam.transform.eulerAngles.y;
                    if (frames > 400) break;
                }
                float seen = Seen(Subject(), "walking-" + (i + 1) + (after ? "-after" : "-before"));
                if (seen < 0) seen = 0;
                looks += " " + Pct(seen); if (seen >= 0.5f) plain++;
                least = Mathf.Min(least, seen); sum += seen; n++;
                if (SidCameraSight.Inside(Cam.transform.position)) inside++;
            }
            Pl.Click.Stop();
            float went = Vector3.Distance(from, Pl.transform.position);
            string figures = "walked " + F(went) + " m: the player shows " + Pct(n > 0 ? sum / n : 0) + " on average, " + Pct(least) + " at worst (" + looks.Trim() + "); the view turned at most " + F(swing) + " degrees a second";
            if (!after) { Info("walking along the street, before: " + figures); yield break; }
            Info("walking along the street, now: " + figures);
            Check(went > 6f, "walking along the street: the player walks on (" + F(went) + " m)");
            // (a trunk or a lamp post passing between is a moment, as in any town: nearly every look must be clear)
            Check(n > 0 && plain >= n - 1 && sum / n >= 0.85f, "walking along the street: the player stays in plain view (" + plain + " of " + n + " looks, " + Pct(sum / n) + " on average)");
            Check(inside <= 1, "walking along the street: the lens keeps out of roofs and crowns (" + inside + " of " + n + " looks inside an outline)");
            Check(swing < 200f, "walking along the street: the view never whips round (" + F(swing) + " degrees a second at most)");
        }

        // ------------------------------------------------------------------ driving
        /// <summary>The largest move and turn the camera makes in one frame over the next moments, beyond what gliding at
        /// 14 m and 220 degrees a second covers in that frame (a cut is its whole distance at once: metres, a right angle).</summary>
        IEnumerator Steps(float seconds, Action<float, float> done)
        {
            float move = 0, turn = 0; var p = Cam.transform.position; var r = Cam.transform.rotation;
            float end = Time.time + seconds; int frames = 0;
            while ((Time.time < end || frames < 6) && frames < 600)
            {
                frames++; float made = Time.deltaTime; yield return null;
                // (beyond what a glide covers in a frame of that length: a slow machine's frames are long, and the step
                // seen now was made with last frame's time)
                move = Mathf.Max(move, Vector3.Distance(p, Cam.transform.position) - 14f * made); turn = Mathf.Max(turn, Quaternion.Angle(r, Cam.transform.rotation) - 220f * made);
                p = Cam.transform.position; r = Cam.transform.rotation;
            }
            done(move, turn);
        }

        IEnumerator Drive(bool after)
        {
            var car = SidVehicle.Player; string when = after ? "now" : "before";
            yield return Until(() => SidVehicle.Available, 20);
            if (!car || !SidVehicle.Available) { Info("no car to drive (" + when + ")"); yield break; }
            if (SidVehicle.Driving) { SidCarCall.Manual(car); car.Exit(); yield return Settle(1f); }
            car.ParkAtHome();
            yield return new WaitForSecondsRealtime(1.2f);
            Game.PlaceAt(new SidSpawn { pos = car.BoardingSpot, yaw = car.transform.eulerAngles.y + 90 });
            yield return Settle(1.6f);
            // (a frame's worth of walking is not a cut: the figure is the camera's largest single step)
            float move = 0, turn = 0;
            car.Enter();
            yield return Steps(1.2f, (m, t) => { move = m; turn = t; });
            if (SidVehicle.Driving != car) { Info("the car could not be entered (" + when + ")"); yield break; }
            Info("getting into the car, " + when + ": the camera jumps at most " + F(move) + " m and " + F(turn) + " degrees in a frame (beyond a glide)");
            if (after) Check(move < 1f && turn < 20f, "getting into the car: the view glides to it, no cut (a jump of " + F(move) + " m, " + F(turn) + " degrees at most)");
            yield return Measure("car parked at home", after, true, 3f);

            Vector3 dest = SidCozyData.Roundabout;
            bool going = SidCarCall.DriveTo(car, dest);
            if (!going) { var s = SidStore.All.Where(x => x && x.outside).OrderByDescending(x => (x.outside.position - car.transform.position).sqrMagnitude).FirstOrDefault(); if (s) going = SidCarCall.DriveTo(car, s.DoorPosition); }
            if (!going) Info("no route to drive (" + when + "): " + SidCarCall.Debug);
            else
            {
                float least = 2, sum = 0, swing = 0, far = 0; int n = 0, clear = 0, inside = 0, road = 0; var from = car.transform.position;
                // (the lights by the house may be red: the looks begin once the car is under way)
                for (float give = Time.time + 45f; Time.time < give && SidVehicle.Driving == car && Vector3.Distance(from, car.transform.position) < 5f;) yield return null;
                var lastRot = Cam.transform.rotation; string looks = "";
                for (int i = 0; i < 12 && Elapsed < 1420 && SidVehicle.Driving == car; i++)
                {
                    float end = Time.time + 1.2f; int frames = 0;
                    while ((Time.time < end || frames < 4) && frames < 400)
                    {
                        frames++; float made = Time.deltaTime; yield return null;
                        if (made > 0) swing = Mathf.Max(swing, Quaternion.Angle(lastRot, Cam.transform.rotation) / made);
                        lastRot = Cam.transform.rotation;
                    }
                    if (!SidCarCall.DrivingRoute(car) && car.Speed < 0.3f && i > 3) break;
                    float seen = Seen(Parts(car), i == 3 || i == 8 ? "driving-" + (i == 3 ? "a-" : "b-") + (after ? "after" : "before") : null);
                    if (seen < 0) seen = 0;
                    least = Mathf.Min(least, seen); sum += seen; n++; if (seen >= 0.5f) clear++;
                    looks += " " + Pct(seen) + (seen < 0.5f ? " [the camera thinks its view " + (Cam.ViewClear ? "clear" : "blocked") + ", looking down " + F(Cam.transform.eulerAngles.x) + " from "
                        + F(Vector3.Distance(Cam.transform.position, car.transform.position)) + " m, lens " + (SidCameraSight.Inside(Cam.transform.position, car.transform) ? "inside" : "outside") + " an outline; " + InTheWay() + "]" : "");
                    if (SidCameraSight.Inside(Cam.transform.position, car.transform)) inside++;
                    // the road ahead: a spot on it ten metres in front of the car is in the picture
                    var vp = Cam.cam.WorldToViewportPoint(car.transform.position + car.transform.forward * 10f);
                    if (vp.z > 0 && vp.x > 0.02f && vp.x < 0.98f && vp.y > 0.02f && vp.y < 0.98f) road++;
                    far = Mathf.Max(far, Vector3.Distance(from, car.transform.position));
                }
                string figures = "drove " + F(far) + " m, " + n + " looks: the car shows " + Pct(n > 0 ? sum / n : 0) + " on average, " + Pct(least) + " at worst, in plain view in " + clear + " of " + n
                    + "; the road ahead is in the picture in " + road + " of " + n + "; the view turned at most " + F(swing) + " degrees a second (" + looks.Trim() + ")";
                Info("driving, " + when + ": " + figures);
                if (far < 15f) Info("driving, " + when + ": the car hardly moved: route " + SidCarCall.Outcome + ", " + SidCarCall.Debug);
                if (after)
                {
                    Check(far > 15f, "driving: the car drives on (" + F(far) + " m)");
                    Check(n > 0 && clear >= Mathf.CeilToInt(n * 0.9f), "driving: the car is in plain view (" + clear + " of " + n + " looks, " + Pct(least) + " at worst)");
                    Check(n > 0 && road >= Mathf.CeilToInt(n * 0.9f), "driving: the road ahead is in the picture (" + road + " of " + n + " looks)");
                    Check(inside == 0, "driving: the lens never goes into a roof or a crown (" + inside + " looks)");
                }
            }
            SidCarCall.Manual(car);
            yield return Settle(1.5f);
            if (SidVehicle.Driving == car)
            {
                car.Exit();
                yield return Steps(1.2f, (m, t) => { move = m; turn = t; });
                Info("getting out of the car, " + when + ": the camera jumps at most " + F(move) + " m and " + F(turn) + " degrees in a frame (beyond a glide)");
                if (after) Check(move < 1f && turn < 20f, "getting out of the car: the view glides back to you, no cut (a jump of " + F(move) + " m, " + F(turn) + " degrees at most)");
                yield return Measure("out of the car", after, true);
            }
        }
    }
}
