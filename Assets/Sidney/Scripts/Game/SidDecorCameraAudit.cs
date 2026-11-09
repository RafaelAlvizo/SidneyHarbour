using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>Opt-in decoration-mode camera check (-sidneyDecorCameraAudit [dir], with an isolated -sidneySaveDir) in
    /// the real player.  In the walk-in cottage, a plot house and House 1 (shown room by room), it starts decorating in
    /// every room and measures what the player sees: the camera's roll and pitch, how square-on it looks into the room
    /// (the most level floor edge on screen), how much of the room's floor shows in the part of the screen the tray,
    /// header and controls card leave free, and how much of that space the room fills.  Then it turns the view (Q / E),
    /// toggles the top view (Tab), zooms (wheel limits), drags and lets go near a side, follows the glide frame by frame
    /// (smooth, no jumps), and leaves decorating from third and first person (orbit, view, lens, body, cursor back).
    /// Hooks the old camera did not have are found by reflection, so the same audit measures the build before the fix.
    /// checks.txt, metrics.txt and the screenshots (with the decorating UI) go to the folder given.</summary>
    public sealed class SidDecorCameraAudit : MonoBehaviour
    {
        const string House1Lot = "R_-27000_-9537";
        readonly List<string> results = new List<string>(), metrics = new List<string>();
        string folder; int failures, errors, shot; bool finished;
        static readonly CultureInfo Ci = CultureInfo.InvariantCulture;
        static string F(float v, string f = "0.00") => v.ToString(f, Ci);
        static SidGame Game => SidGame.I;
        static SidCamera Cam => SidCamera.I;
        static SidPlayer Pl => SidPlayer.I;
        static bool Playing => Game && Game.Started && Game.Mode == SidGame.GameMode.Play;
        bool newCamera;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (SidSave.Arg("-sidneyDecorCameraAudit") != null && SidSave.Arg("-sidneySaveDir") != null && !FindAnyObjectByType<SidDecorCameraAudit>())
                new GameObject("Decor camera audit").AddComponent<SidDecorCameraAudit>();
        }
        void Awake()
        {
            folder = Path.GetFullPath(SidSave.Arg("-sidneyDecorCameraAudit"));
            Directory.CreateDirectory(folder);
            Application.logMessageReceived += Log;
            StartCoroutine(Run());
            StartCoroutine(Watchdog());
        }
        void OnDestroy() { Application.logMessageReceived -= Log; }
        void Log(string message, string stack, LogType type) { if (type == LogType.Error || type == LogType.Exception) { errors++; results.Add("ERROR " + message); Flush(); } }
        void Check(bool ok, string name) { results.Add((ok ? "PASS " : "FAIL ") + name); if (!ok) failures++; Flush(); }
        void Metric(string line) { metrics.Add(line); Flush(); }
        void Flush() { File.WriteAllLines(Path.Combine(folder, "checks.txt"), results); File.WriteAllLines(Path.Combine(folder, "metrics.txt"), metrics); }
        IEnumerator Until(Func<bool> p, float seconds = 30) { float end = Time.realtimeSinceStartup + seconds; while (!p() && Time.realtimeSinceStartup < end) yield return null; }
        IEnumerator Watchdog() { yield return new WaitForSecondsRealtime(540); if (!finished) { Check(false, "the tour completes within nine minutes"); Finish(); } }
        void Finish()
        {
            finished = true;
            Check(errors == 0, "no errors or exceptions in the player log (" + errors + ")");
            results.Add("RESULT " + (failures == 0 ? "PASS" : "FAIL") + " failures=" + failures);
            Flush();
            Application.Quit(failures == 0 ? 0 : 1);
        }

        // ------------------------------------------------------------ hooks (by name: the old build has fewer)
        static bool Hook(string name, params object[] args)
        {
            var m = typeof(SidDecor).GetMethod(name, BindingFlags.Public | BindingFlags.Instance);
            if (m == null || !SidDecor.I) return false;
            m.Invoke(SidDecor.I, args); return true;
        }
        static float Prop(string name, float fallback = float.NaN)
        {
            var p = typeof(SidDecor).GetProperty(name, BindingFlags.Public | BindingFlags.Instance);
            return p != null && SidDecor.I ? Convert.ToSingle(p.GetValue(SidDecor.I), Ci) : fallback;
        }

        // ------------------------------------------------------------ what the player sees
        /// <summary>The part of the screen the decorating UI leaves for the room (viewport), from the UI's own layout:
        /// above the tray (top 300 px of 1080), below the header (156 px from the top), and the controls card in the top
        /// right (460 x 420 px) — measured here independently of the camera code under test.</summary>
        static Rect FreeView(out Rect card)
        {
            float sf = SidUI.Root ? SidUI.Root.scaleFactor : Screen.height / 1080f;
            float h = Screen.height, w = Screen.width;
            card = Rect.MinMaxRect(1 - 460 * sf / w, 1 - 420 * sf / h, 1, 1);
            return Rect.MinMaxRect(0, 300 * sf / h, 1, 1 - 156 * sf / h);
        }

        struct View { public float roll, pitch, square, shown, fill, centreX, centreY, dist; public string room; }

        /// <summary>Measure the decorate view of a room (frame-local rect) as it is on screen now.</summary>
        View Measure(SidHomeContext ctx, Rect room, string label)
        {
            var c = Cam.cam; var t = c.transform;
            var v = new View { room = label };
            v.roll = Mathf.Abs(Mathf.DeltaAngle(t.eulerAngles.z, 0));
            v.pitch = Mathf.Asin(Mathf.Clamp(-t.forward.y, -1, 1)) * Mathf.Rad2Deg;
            float rel = Mathf.DeltaAngle(ctx.frame.eulerAngles.y, t.eulerAngles.y);
            float offAxis = Mathf.Abs(Mathf.DeltaAngle(rel, Mathf.Round(rel / 90) * 90));
            // the most level floor edge on screen: 0° looking square-on at a wall, ~30° looking in across a corner
            var corners = new[] { new Vector2(room.xMin, room.yMin), new Vector2(room.xMax, room.yMin), new Vector2(room.xMax, room.yMax), new Vector2(room.xMin, room.yMax) };
            var sp = corners.Select(p => c.WorldToScreenPoint(ctx.ToWorld(new Vector3(p.x, 0, p.y)))).ToArray();
            float level = 90;
            for (int i = 0; i < 4; i++)
            {
                var a = sp[i]; var b = sp[(i + 1) % 4];
                if (a.z <= 0 || b.z <= 0) continue;
                var d = new Vector2(b.x - a.x, b.y - a.y); if (d.magnitude < 4) continue;
                float ang = Mathf.Abs(Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg); ang = Mathf.Min(ang, 180 - ang);
                level = Mathf.Min(level, ang);
            }
            v.square = level;
            // the room's floor on a 0.25 m grid: how much of it lies in the free part of the screen
            var free = FreeView(out var card);
            int n = 0, seen = 0; float x0 = 1, x1 = 0, y0 = 1, y1 = 0; Vector2 sum = Vector2.zero;
            for (float x = room.xMin + 0.1f; x <= room.xMax - 0.1f + 1e-3f; x += Mathf.Max(0.05f, (room.width - 0.2f) / 16))
                for (float z = room.yMin + 0.1f; z <= room.yMax - 0.1f + 1e-3f; z += Mathf.Max(0.05f, (room.height - 0.2f) / 16))
                {
                    n++;
                    var vp = c.WorldToViewportPoint(ctx.ToWorld(new Vector3(x, 0.02f, z)));
                    var p2 = new Vector2(vp.x, vp.y);
                    if (vp.z > 0 && free.Contains(p2) && !card.Contains(p2)) seen++;
                    if (vp.z > 0) { x0 = Mathf.Min(x0, vp.x); x1 = Mathf.Max(x1, vp.x); y0 = Mathf.Min(y0, vp.y); y1 = Mathf.Max(y1, vp.y); sum += p2; }
                }
            v.shown = n > 0 ? (float)seen / n : 0;
            // how much of the free space the floor spans (its screen box over the free box, the larger of the two ways)
            x0 = Mathf.Clamp01(x0); x1 = Mathf.Clamp01(x1); y0 = Mathf.Clamp(y0, free.yMin, free.yMax); y1 = Mathf.Clamp(y1, free.yMin, free.yMax);
            v.fill = Mathf.Max((x1 - x0) / free.width, (y1 - y0) / free.height);
            var mid = n > 0 ? sum / n : Vector2.zero;
            v.centreX = mid.x; v.centreY = (mid.y - free.yMin) / free.height;
            v.dist = Vector3.Distance(t.position, ctx.ToWorld(new Vector3(room.center.x, 0, room.center.y)));
            Metric(label + ": roll " + F(v.roll, "0.0") + "°, pitch " + F(v.pitch, "0.0") + "°, off-axis yaw " + F(offAxis, "0.0") + "°, most level floor edge " + F(v.square, "0.0")
                + "°, floor in the free view " + F(v.shown * 100, "0") + "%, fills " + F(v.fill * 100, "0") + "% of it, floor centre at x " + F(v.centreX) + " / y " + F(v.centreY)
                + " of the free view, camera " + F(v.dist, "0.0") + " m from the room centre, fov " + F(c.fieldOfView, "0.0") + ", room " + F(room.width, "0.0") + " x " + F(room.height, "0.0") + " m"
                + (newCamera ? ", fit " + F(Prop("FitDist")) + " zoom " + F(Prop("ViewZoom")) : ""));
            return v;
        }

        /// <summary>The acceptance bar for a resting decorate view.</summary>
        void Good(View v, string what, float pitchLo = 40, float pitchHi = 60)
        {
            Check(v.roll < 0.5f, v.room + " " + what + ": no roll (" + F(v.roll, "0.0") + "°)");
            Check(v.pitch >= pitchLo && v.pitch <= pitchHi, v.room + " " + what + ": pitch " + F(v.pitch, "0.0") + "° in " + pitchLo + "–" + pitchHi + "°");
            Check(v.square < 2f, v.room + " " + what + ": looks square-on into the room (most level floor edge " + F(v.square, "0.0") + "° off horizontal)");
            Check(v.shown > 0.995f, v.room + " " + what + ": the whole floor is in view above the tray (" + F(v.shown * 100, "0") + "%)");
            Check(v.fill > 0.6f, v.room + " " + what + ": the room fills the free view, not a little box (" + F(v.fill * 100, "0") + "%)");
            Check(Mathf.Abs(v.centreX - 0.5f) < 0.12f && Mathf.Abs(v.centreY - 0.5f) < 0.2f, v.room + " " + what + ": the room sits in the middle of the free view (" + F(v.centreX) + ", " + F(v.centreY) + ")");
        }

        IEnumerator Capture(string name, float delay = 0.3f)
        {
            yield return new WaitForSecondsRealtime(delay);
            yield return new WaitForEndOfFrame();
            var c = Cam.cam; var canvas = SidUI.Root;
            var mode = canvas.renderMode; var canvasCamera = canvas.worldCamera; var distance = canvas.planeDistance;
            var previous = c.targetTexture; var active = RenderTexture.active;
            var rt = RenderTexture.GetTemporary(Screen.width, Screen.height, 24, RenderTextureFormat.ARGB32);
            canvas.renderMode = RenderMode.ScreenSpaceCamera; canvas.worldCamera = c; canvas.planeDistance = 1;
            c.targetTexture = rt; Canvas.ForceUpdateCanvases(); c.Render(); RenderTexture.active = rt;
            var t = new Texture2D(Screen.width, Screen.height, TextureFormat.RGB24, false); t.ReadPixels(new Rect(0, 0, t.width, t.height), 0, 0); t.Apply();
            c.targetTexture = previous; RenderTexture.active = active; canvas.renderMode = mode; canvas.worldCamera = canvasCamera; canvas.planeDistance = distance; RenderTexture.ReleaseTemporary(rt);
            File.WriteAllBytes(Path.Combine(folder, (++shot).ToString("00") + "-" + name + ".png"), t.EncodeToPNG()); Destroy(t);
        }

        // ------------------------------------------------------------ the tour
        IEnumerator Fresh(string name)
        {
            if (Game.Started) { Game.QuitToMenu(); yield return new WaitForSecondsRealtime(1); }
            Game.NewGame(name, new SidLook { modelId = SidLooks.DefaultModel });
            yield return Until(() => Playing);
            SidWorld.I.clockRunning = false; SidSave.State.minutes = 13 * 60; SidWorld.I.SetWeatherChoice(1);
            Cam.SetFirstPerson(false);
            yield return new WaitForSecondsRealtime(1.5f);
        }

        IEnumerator Run()
        {
            yield return new WaitForSecondsRealtime(5);
            newCamera = typeof(SidDecor).GetMethod("TestTurn") != null;
            Metric("camera code: " + (newCamera ? "fitted square-on view (after the fix)" : "corner view (before the fix)") + ", screen " + Screen.width + "x" + Screen.height);
            yield return Fresh("Decor camera check");
            Check(Playing, "a fresh adventure starts");
            if (!Playing) { Finish(); yield break; }

            // ---- the walk-in cottage: one floor, its rooms open to each other
            var w = SidWorld.I;
            if (w.HasCottage)
            {
                Pl.Teleport(w.homeInside, w.homeYaw); yield return new WaitForSecondsRealtime(1.2f);
                var cottage = SidHome.HomeHere();
                Check(cottage != null && cottage.id == "cottage", "standing in the cottage");
                if (cottage != null) yield return Rooms(cottage, "cottage", false);
            }
            else Metric("this town has no walk-in cottage: the plot houses (cottage plan) and House 1 (room by room) are the layouts");

            // ---- a plot house (the lot's default type, one floor)
            var hs = SidHousing.I;
            string lot = hs ? hs.PlotIds.FirstOrDefault(id => id != House1Lot && hs.IsFree(id) && hs.TestClaim(id, "")) : null;
            Check(lot != null, "a plot house is built (" + (lot ?? "none") + ")");
            if (lot != null)
            {
                yield return Until(() => hs.Mine != null && !hs.Building, 8);
                Check(hs.TestEnter(), "into the plot house");
                yield return Until(() => Playing && hs.InsideHouse, 8); yield return new WaitForSecondsRealtime(2);
                if (hs.InsideHouse) yield return Rooms(hs.HouseContext, "plot-house", true);
            }

            // ---- House 1: shown room by room
            yield return Fresh("Decor camera House 1");
            hs = SidHousing.I;
            Check(hs.TestClaim(House1Lot, "house1"), "House 1 is built on Bevan Avenue · 270");
            yield return Until(() => hs.Mine != null && !hs.Building, 8);
            Check(hs.TestEnter(), "into House 1");
            yield return Until(() => Playing && hs.InsideHouse, 8); yield return new WaitForSecondsRealtime(2);
            if (hs.InsideHouse) yield return Rooms(hs.HouseContext, "house1", false);

            Finish();
        }

        /// <summary>Decorate in every room of a home; the first room gets the full set of camera moves.</summary>
        IEnumerator Rooms(SidHomeContext ctx, string tag, bool firstPersonToo)
        {
            var L = ctx.layout;
            var view = SidRoomView.Of(ctx);
            for (int i = 0; i < L.rooms.Count; i++)
            {
                var r = L.rooms[i];
                string label = tag + " " + (view && i < L.roomNames.Count ? L.roomNames[i] : "room " + (i + 1)).ToLowerInvariant();
                // stand in the room, looking in from an odd angle (the decorate view must square itself up)
                var want = ctx.ToWorld(new Vector3(r.center.x, 0.05f, r.center.y));
                var nav = Pl.Navigation;
                if (nav.FindStanding(want, ctx.frame.position.y, want, null, out var feet, 0, f => { var l = ctx.ToLocal(f); return r.Contains(new Vector2(l.x, l.z)); })) Pl.Teleport(feet, ctx.frame.eulerAngles.y + 20, SidRoom.Current);
                else Pl.Teleport(want, ctx.frame.eulerAngles.y + 20, SidRoom.Current);
                Cam.yaw = ctx.frame.eulerAngles.y + 20 + 37 * i; Cam.pitch = 20; Cam.Snap();
                yield return new WaitForSecondsRealtime(1.5f);
                if (view && view.Current != i) { Check(false, label + ": standing in it (" + view.CurrentName + " shown)"); continue; }
                yield return Decorate(ctx, r, label, i == 0, firstPersonToo && i == 0);
            }
        }

        IEnumerator Decorate(SidHomeContext ctx, Rect room, string label, bool full, bool firstPersonToo)
        {
            float yaw0 = Cam.yaw, pitch0 = Cam.pitch, dist0 = Cam.distance; bool fp0 = Cam.firstPerson;
            Check(SidDecor.TestBegin(), label + ": decorating starts");
            if (!SidDecor.Active) yield break;
            // the glide in: smooth (no frame jumps more than a fifth of the way) and settled within a second
            yield return Glide(label + " entering");
            var v = Measure(ctx, room, label + " (on entering)");
            Good(v, "on entering");
            yield return Capture(Slug(label) + "-enter");
            if (full && newCamera)
            {
                // Q / E: a quarter turn, square-on and fitted again
                Hook("TestTurn", 1); yield return Glide(label + " turning");
                Good(Measure(ctx, room, label + " (E: next side)"), "after E");
                yield return Capture(Slug(label) + "-turned");
                Hook("TestTurn", -1); yield return new WaitForSecondsRealtime(1.2f);
                // the tray's turn buttons: clicked for real, four times round, naming each wall
                var ui = GameObject.Find("Decorate UI");
                var buttons = ui ? ui.GetComponentsInChildren<UnityEngine.UI.Button>(true) : new UnityEngine.UI.Button[0];
                var right = buttons.FirstOrDefault(b => b.name == "Button Turn  ·  E"); var left = buttons.FirstOrDefault(b => b.name == "Button Q  ·  Turn");
                var facing = typeof(SidDecor).GetProperty("Facing");
                Check(right && left && right.isActiveAndEnabled && left.isActiveAndEnabled && facing != null, label + ": the tray shows the turn buttons");
                if (right && left && facing != null)
                {
                    var seen = new List<string> { (string)facing.GetValue(SidDecor.I) };
                    var labelText = right.transform.parent.GetComponentsInChildren<UnityEngine.UI.Text>().FirstOrDefault(t => t.text == seen[0]);
                    Check(labelText, label + ": between them it says which wall you face ('" + seen[0] + "')");
                    for (int n = 0; n < 4; n++)
                    {
                        right.onClick.Invoke(); yield return new WaitForSecondsRealtime(n == 0 ? 1.2f : 0.3f);
                        seen.Add((string)facing.GetValue(SidDecor.I));
                        if (n == 0)
                        {
                            Good(Measure(ctx, room, label + " (turn button: " + seen[1] + ")"), "after the turn button");
                            yield return Capture(Slug(label) + "-turn-button");
                        }
                    }
                    Check(seen.Take(4).Distinct().Count() == 4 && seen[4] == seen[0] && seen.All(s => s.EndsWith(" wall")) && (!labelText || labelText.text == seen[4]),
                        label + ": the turn button faces each wall in turn and comes back round (" + string.Join(" → ", seen) + ")");
                    left.onClick.Invoke(); yield return new WaitForSecondsRealtime(0.3f);
                    Check((string)facing.GetValue(SidDecor.I) == seen[3], label + ": the other button turns back (" + facing.GetValue(SidDecor.I) + ")");
                    right.onClick.Invoke(); yield return new WaitForSecondsRealtime(1.2f);
                }
                // Tab: from above, and back
                Hook("TestTopView"); yield return new WaitForSecondsRealtime(1.2f);
                Good(Measure(ctx, room, label + " (Tab: from above)"), "from above", 75, 85);
                yield return Capture(Slug(label) + "-above");
                Hook("TestTopView"); yield return new WaitForSecondsRealtime(1.2f);
                Check(Mathf.Abs(Prop("ViewPitch") - 50) < 0.1f, label + ": Tab again brings the usual height back (" + F(Prop("ViewPitch"), "0.0") + "°)");
                // the wheel: in and out, within limits, the zoom kept across a turn
                float fit = Prop("FitDist");
                Hook("TestZoom", 3f); yield return new WaitForSecondsRealtime(1.0f);
                float zin = Prop("ViewDist");
                Check(zin < fit * 0.8f && zin > fit * 0.6f, label + ": three wheel notches in come about 27% closer (" + F(zin) + " of " + F(fit) + ")");
                Measure(ctx, room, label + " (zoomed in 3 notches)");
                yield return Capture(Slug(label) + "-zoomed-in");
                Hook("TestZoom", 40f); Check(Mathf.Abs(Prop("ViewZoom") - 0.45f) < 0.01f, label + ": zooming in stops at 45% of the fitted distance");
                Hook("TestZoom", -40f); Check(Mathf.Abs(Prop("ViewZoom") - 1.7f) < 0.01f, label + ": zooming out stops at 170%");
                yield return new WaitForSecondsRealtime(1.2f);
                var outV = Measure(ctx, room, label + " (zoomed all the way out)");
                Check(outV.shown > 0.995f, label + ": zoomed out the whole room still shows (" + F(outV.shown * 100, "0") + "%)");
                Hook("TestZoom", Mathf.Log(1 / 1.7f) / Mathf.Log(0.9f));
                Check(Mathf.Abs(Prop("ViewZoom") - 1) < 0.02f, label + ": and back to the fitted view (" + F(Prop("ViewZoom")) + ")");
                // a right-drag let go near a side settles square-on; a big one stays where you put it
                Hook("TestDrag", 8f, -6f); yield return new WaitForSecondsRealtime(1.2f);
                var dv = Measure(ctx, room, label + " (dragged 8° and let go)");
                Check(dv.square < 2f, label + ": let go 8° off a side, the view settles square-on (" + F(dv.square, "0.0") + "°)");
                Hook("TestDrag", 30f, 0f); yield return new WaitForSecondsRealtime(1.2f);
                var free = Measure(ctx, room, label + " (dragged 30°)");
                Check(free.square > 10f && free.roll < 0.5f, label + ": a 30° drag is kept (free orbit, no roll: " + F(free.square, "0.0") + "°, roll " + F(free.roll, "0.0") + "°)");
                Hook("TestTurn", 1); yield return new WaitForSecondsRealtime(1.2f);
                Check(Measure(ctx, room, label + " (E after the drag)").square < 2f, label + ": E after a free drag is square-on again");
                // panning stays near the room
                Hook("TestPan", new Vector2(40, 40)); yield return new WaitForSecondsRealtime(1.2f);
                var focus = ctx.ToLocal(Cam.DecorFocus);
                Check(focus.x > room.xMin - 6 && focus.x < room.xMax + 6 && focus.z > room.yMin - 6 && focus.z < room.yMax + 6, label + ": panning far stops near the home (" + F(focus.x, "0.0") + ", " + F(focus.z, "0.0") + ")");
            }
            else if (full) Metric(label + ": the old camera has no turn / zoom hooks; only the entry view was measured");
            // leaving: the play camera exactly as it was
            SidDecor.TestEnd();
            yield return null;
            Check(Playing && !SidDecor.Active && Cam.mode == SidCamera.CamMode.Follow && Cursor.lockState == CursorLockMode.Locked, label + ": leaving gives the play camera, mode and locked cursor back");
            Check(Mathf.Abs(Mathf.DeltaAngle(Cam.yaw, yaw0)) < 0.5f && Mathf.Abs(Cam.pitch - pitch0) < 0.5f && Mathf.Abs(Cam.distance - dist0) < 0.01f && Cam.firstPerson == fp0,
                label + ": the orbit is restored (yaw " + F(yaw0, "0.0") + " → " + F(Cam.yaw, "0.0") + ", pitch " + F(pitch0, "0.0") + " → " + F(Cam.pitch, "0.0") + ", distance " + F(dist0) + " → " + F(Cam.distance) + ")");
            float rest = fp0 ? 70 : 52;
            Check(Mathf.Abs(Cam.cam.fieldOfView - rest) < 1f, label + ": the play lens is back at once (" + F(Cam.cam.fieldOfView, "0.0") + "°, rests at " + rest + "°)");
            yield return new WaitForSecondsRealtime(1.2f);
            bool bodyShown = Pl.body && Pl.body.GetComponentsInChildren<Renderer>().Any(r => r.enabled && r.shadowCastingMode != UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly);
            Check(bodyShown, label + ": the player's body is shown again");
            float near = Vector3.Distance(Cam.transform.position, Pl.transform.position);
            Check(near < 12f && Mathf.Abs(Mathf.DeltaAngle(Cam.transform.eulerAngles.z, 0)) < 0.5f, label + ": the camera is back with the player (" + F(near, "0.0") + " m), level");
            if (full) yield return Capture(Slug(label) + "-after-leaving");

            if (firstPersonToo)
            {
                Cam.SetFirstPerson(true); yield return new WaitForSecondsRealtime(1.0f);
                float fy = Cam.yaw, fpitch = Cam.pitch;
                Check(SidDecor.TestBegin(), label + ": decorating starts from first person");
                yield return Glide(label + " entering from first person");
                Good(Measure(ctx, room, label + " (from first person)"), "from first person");
                SidDecor.TestEnd(); yield return null;
                Check(Cam.firstPerson && Cam.FirstPersonActive && Mathf.Abs(Mathf.DeltaAngle(Cam.yaw, fy)) < 0.5f && Mathf.Abs(Cam.pitch - fpitch) < 0.5f && Mathf.Abs(Cam.cam.fieldOfView - 70) < 1f,
                    label + ": leaving puts you back in first person, looking the same way (" + F(Cam.cam.fieldOfView, "0.0") + "° lens)");
                yield return new WaitForSecondsRealtime(1.0f);
                bool hidden = Pl.body && Pl.body.GetComponentsInChildren<Renderer>().Where(r => r.enabled).All(r => r.shadowCastingMode == UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly || r.shadowCastingMode == UnityEngine.Rendering.ShadowCastingMode.Off);
                Check(hidden, label + ": first person hides the body again (only its shadow)");
                Cam.SetFirstPerson(false); yield return new WaitForSecondsRealtime(0.8f);
            }
        }

        /// <summary>Follow the camera frame by frame until it settles: no frame moves it further than a ~12/s ease would
        /// in that frame (a hitch counted as 1/20 s, like the one decorating opens on), and it settles
        /// within 1.2 s.</summary>
        IEnumerator Glide(string label)
        {
            var t = Cam.transform;
            var pos = new List<Vector3>(); var rot = new List<Quaternion>(); var times = new List<float>();
            float start = Time.realtimeSinceStartup;
            while (Time.realtimeSinceStartup - start < 1.6f || pos.Count < 40) { pos.Add(t.position); rot.Add(t.rotation); times.Add(Time.realtimeSinceStartup - start); yield return null; }
            var end = pos[pos.Count - 1]; var endR = rot[rot.Count - 1];
            float total = 0, totalA = 0, worst = 0, settled = 0, eased = 0; int jumps = 0;
            for (int i = 1; i < pos.Count; i++)
            {
                float d = Vector3.Distance(pos[i], pos[i - 1]), a = Quaternion.Angle(rot[i], rot[i - 1]);
                total += d; totalA += a;
                // the most an ease could move it this frame: a share of what was left
                float ease = 1 - Mathf.Exp(-12 * Mathf.Min(times[i] - times[i - 1], 1 / 20f) * 1.6f) + 0.05f;
                float allowD = Vector3.Distance(pos[i - 1], end) * ease + 0.03f, allowA = Quaternion.Angle(rot[i - 1], endR) * ease + 0.3f;
                float over = Mathf.Max(d / allowD, a / allowA); worst = Mathf.Max(worst, over);
                if (over > 1) jumps++;
                // settle time counts a hitch (the frame decorating opens on builds its screen) as one ordinary frame
                eased += Mathf.Min(times[i] - times[i - 1], 1 / 20f);
                if (Vector3.Distance(pos[i], end) > 0.03f || Quaternion.Angle(rot[i], endR) > 0.3f) settled = eased;
            }
            Metric(label + ": glide " + F(total) + " m and " + F(totalA, "0.0") + "° over " + pos.Count + " frames, worst frame " + F(worst) + "x an eased step, settled after " + F(settled) + " s");
            Check(jumps == 0 && settled < 1.2f, label + ": the camera glides smoothly and settles (" + jumps + " jumpy frames, worst " + F(worst) + "x an eased step; settled at " + F(settled) + " s)");
        }

        static string Slug(string s) => new string(s.Select(ch => char.IsLetterOrDigit(ch) ? ch : '-').ToArray()).Replace("--", "-");
    }
}
