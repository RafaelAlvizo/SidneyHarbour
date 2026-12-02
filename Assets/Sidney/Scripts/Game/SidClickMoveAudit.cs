using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.EventSystems;

namespace SidneyHarbor.Game
{
    /// <summary>Opt-in (-sidneyClickMoveAudit &lt;dir&gt; -sidneySaveDir &lt;dir&gt;) check of the pov update in the real player,
    /// played the way a player would with point and click (the pointer and its clicks are simulated through
    /// SidClickMove.TestPointer): the cursor is free, there are exactly two camera views, Follow and Town Overview (a
    /// picture of both in four places round the town), Town Overview pans, turns and zooms over the town while the
    /// character stands perfectly still (keys and clicks included), keeps above the roofs and within the town, and glides
    /// back to the Follow view on the character without a jump; a click walks to the spot and stops there, a wall in the
    /// way is walked round, a click on a bench walks up and sits, a click on the ground stands up again, the camera
    /// looks over the shop fronts instead of losing the player behind them, a shop interior keeps the camera under its
    /// ceiling (and Town Overview waits until you're outside), and Settings ▸ Controls offers only the two views.  Writes
    /// checks.txt (PASS / FAIL / INFO lines) and the PNGs, and quits with 0 when everything passed.  Run by
    /// Tools/test_click_move.ps1.</summary>
    public sealed class SidClickMoveAudit : MonoBehaviour
    {
        readonly List<string> lines = new List<string>();
        string folder; int failures, errors, shot; bool finished;
        static readonly CultureInfo Ci = CultureInfo.InvariantCulture;
        static string F(float v) => v.ToString("0.00", Ci);
        static readonly Vector3 Street = new Vector3(-150, 0.2f, 9.5f);       // Beacon Avenue's pavement, shop fronts to the north
        const int Mask = ~(1 << 4) & ~(1 << 2) & ~(1 << 8);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (SidSave.Arg("-sidneyClickMoveAudit") != null && SidSave.Arg("-sidneySaveDir") != null)
                new GameObject("Click-move checks").AddComponent<SidClickMoveAudit>();
        }
        void Awake()
        {
            folder = Path.GetFullPath(SidSave.Arg("-sidneyClickMoveAudit")); Directory.CreateDirectory(folder);
            Application.logMessageReceived += Log;
            StartCoroutine(Run()); StartCoroutine(Watchdog());
        }
        void OnDestroy() { Application.logMessageReceived -= Log; SidPlayer.TestInput = Vector3.zero; }
        void Log(string m, string s, LogType t) { if (t == LogType.Error || t == LogType.Exception) { errors++; Write("ERROR " + m + " " + s.Split('\n')[0]); } }
        void Write(string line) { lines.Add(line); File.WriteAllLines(Path.Combine(folder, "checks.txt"), lines); }
        void Check(bool ok, string label) { if (!ok) failures++; Write((ok ? "PASS " : "FAIL ") + label); }
        void Info(string label) => Write("INFO " + label);
        IEnumerator Watchdog() { yield return new WaitForSecondsRealtime(380); if (!finished) { Check(false, "completes within six minutes"); Finish(); } }
        void Finish()
        {
            if (finished) return; finished = true;
            Write("RESULT " + (failures == 0 && errors == 0 ? "PASS" : "FAIL") + " failures=" + failures + " errors=" + errors);
            Application.Quit(failures == 0 && errors == 0 ? 0 : 1);
        }

        static SidPlayer Pl => SidPlayer.I;
        static SidCamera Cam => SidCamera.I;
        static Vector3 Flat(Vector3 v) { v.y = 0; return v; }
        IEnumerator Until(System.Func<bool> p, float s) { float end = Time.realtimeSinceStartup + s; while (!p() && Time.realtimeSinceStartup < end) yield return null; }
        IEnumerator Shot(string name, float settle = 0.4f)
        {
            yield return new WaitForSecondsRealtime(settle);
            ScreenCapture.CaptureScreenshot(Path.Combine(folder, (++shot).ToString("00") + "-" + name + ".png"));
            yield return new WaitForEndOfFrame();
            yield return new WaitForSecondsRealtime(0.3f);
        }
        IEnumerator Place(Vector3 p, float yaw)
        {
            if (Pl.IsSeated) Pl.Stand();
            SidGame.I.PlaceAt(new SidSpawn { pos = p, yaw = yaw });
            yield return new WaitForSecondsRealtime(1.4f);
        }
        /// <summary>The ground under a spot (as walking finds it).</summary>
        static Vector3 Ground(Vector3 p) => Physics.Raycast(p + Vector3.up * 3, Vector3.down, out var hit, 12, Mask, QueryTriggerInteraction.Ignore) ? hit.point : p;
        /// <summary>Point at a spot in the world and click there, as the mouse would.</summary>
        IEnumerator ClickAt(Vector3 world)
        {
            Pl.Click.TestPointer = Cam.cam.WorldToScreenPoint(world);
            yield return null;                                   // (a frame of hovering, as a real pointer has)
            Pl.Click.TestPress = true;
            yield return null; yield return null;
            Pl.Click.TestPointer = null;
        }
        /// <summary>Is the player in plain view of the camera?  (Posts and passers-by don't count, as for the camera itself.)</summary>
        static bool Seen(out string blocker)
        {
            blocker = null;
            var from = Cam.transform.position; var to = Pl.transform.position + Vector3.up * 1.0f;
            foreach (var h in Physics.RaycastAll(from, (to - from).normalized, Vector3.Distance(from, to), Mask, QueryTriggerInteraction.Ignore))
            {
                if (h.collider.transform.IsChildOf(Pl.transform) || h.collider is CharacterController || h.collider is CapsuleCollider) continue;
                var s = h.collider.bounds.size;
                if (s.x < 2.6f && s.z < 2.6f) continue;
                blocker = h.collider.name; return false;
            }
            return true;
        }

        IEnumerator Run()
        {
            yield return new WaitForSecondsRealtime(5);
            SidGame.I.NewGame("Pov check", new SidLook());
            yield return new WaitForSecondsRealtime(7);
            var world = SidWorld.I; world.clockRunning = false; world.SetWeatherChoice(1);
            SidSave.State.minutes = 13 * 60;
            yield return Until(() => SidGame.I.Mode == SidGame.GameMode.Play, 20);

            // ---- the controls
            Check(SidPov.Click, "point and click is the way the game is played");
            Check(Cursor.lockState == CursorLockMode.None && Cursor.visible, "the cursor is free while playing");
            Check(Cam.mode == SidCamera.CamMode.Follow && !Cam.FirstPersonActive, "the camera follows from outside (no first person)");

            // ---- exactly two camera views
            Check(SidPov.ViewNames.Length == 2 && SidPov.ViewNames[0] == "Follow" && SidPov.ViewNames[1] == "Town Overview"
                && System.Enum.GetValues(typeof(SidPov.ViewMode)).Length == 2, "there are exactly two camera views: " + string.Join(", ", SidPov.ViewNames));
            Check(SidPov.Current == SidPov.ViewMode.Follow, "the game starts in the Follow view");

            // ---- both views, in four places round the town: pictures to look at
            yield return Views("beacon-avenue", Street, 90);
            var home = SidGame.I.TownStart();
            yield return Views("bevan-avenue", home.pos, home.yaw);
            yield return Views("roundabout", Ground(new Vector3(-52, 0.2f, -6)), 200);
            yield return Views("harbour-promenade", Ground(new Vector3(-26, 0.2f, 150)), 30);

            // ---- Town Overview in depth: pan, turn, zoom; the character never moves; back down without a jump
            yield return Overview();

            // ---- a click walks there and stops on the spot
            yield return Place(Street, 90);
            yield return Walk("a click on the pavement ahead", Ground(Street + new Vector3(9, 0, 0)), 14, false);

            // ---- something in the way is walked round
            yield return Place(Street, 90);
            // (the Follow view looks along the street from just behind you, so a spot right behind a 2 m wall is out of
            // sight; a player turns the view to see it and click on it: turned side-on, the spot is in view)
            Cam.TurnTo(0);
            yield return new WaitForSecondsRealtime(1.2f);
            var wall = GameObject.CreatePrimitive(PrimitiveType.Cube); wall.name = "Audit wall";
            wall.transform.position = Ground(Street + new Vector3(4.5f, 0, 0)) + Vector3.up * 1.0f; wall.transform.localScale = new Vector3(0.4f, 2f, 5f);
            Physics.SyncTransforms();
            yield return Walk("a click beyond a wall across the pavement", Ground(Street + new Vector3(9, 0, 0)), 25, true);
            yield return Shot("round-the-wall", 0.1f);
            Destroy(wall);
            yield return null;

            // ---- a click on a thing walks up to it and uses it; a click on the ground stands up again
            yield return Bench();

            // ---- walking along the shop fronts: the camera looks over them
            yield return Fronts();

            // ---- a shop, its ceiling on
            yield return Shop();

            // ---- nothing invisible lies between the pointer and the town
            var es = EventSystem.current; var over = new List<RaycastResult>(); string blocking = null;
            if (es)
                foreach (var p in new[] { new Vector2(0.5f, 0.5f), new Vector2(0.3f, 0.45f), new Vector2(0.7f, 0.45f), new Vector2(0.5f, 0.3f), new Vector2(0.4f, 0.7f) })
                {
                    over.Clear();
                    es.RaycastAll(new PointerEventData(es) { position = new Vector2(p.x * Screen.width, p.y * Screen.height) }, over);
                    if (over.Count > 0) blocking = over[0].gameObject.name;
                }
            Check(blocking == null, "no interface panel covers the middle of the screen while playing" + (blocking != null ? " (" + blocking + ")" : ""));

            // ---- Settings ▸ Controls: the two camera views, nothing else
            yield return Place(Street, 90);
            yield return Settings();

            Check(errors == 0, "no errors or exceptions in the player log (" + errors + ")");
            Finish();
        }

        /// <summary>The pause menu's Settings, its Controls page as a player sees it: every control inside the panel, the
        /// Camera view row with exactly Follow and Town Overview (no movement switch, no first person, none of the old views),
        /// and Town Overview picked there opening as soon as the menu closes.</summary>
        IEnumerator Settings()
        {
            UnityEngine.UI.Button Find(string label) => SidUI.RootRT.GetComponentsInChildren<UnityEngine.UI.Button>().FirstOrDefault(b => b.name == "Button " + label);
            bool Fits(out int controls)
            {
                controls = 0;
                var panel = SidUI.RootRT.GetComponentsInChildren<RectTransform>().FirstOrDefault(r => r.name == "Selected category");
                if (!panel) return false;
                var corners = new Vector3[4]; var box = panel.rect; box.xMin -= 1; box.yMin -= 1; box.xMax += 1; box.yMax += 1;
                foreach (var c in panel.GetComponentsInChildren<UnityEngine.UI.Selectable>())
                {
                    controls++;
                    ((RectTransform)c.transform).GetWorldCorners(corners);
                    foreach (var p in corners) if (!box.Contains(panel.InverseTransformPoint(p))) return false;
                }
                return true;
            }
            SidMenu.ShowPause();
            yield return null; yield return null;
            var open = Find("Settings");
            Check(open, "the pause menu has Settings");
            if (!open) { SidMenu.HidePause(); yield break; }
            open.onClick.Invoke();
            yield return null; yield return null;
            var tab = Find("Controls");
            Check(tab, "Settings has a Controls page");
            bool picked = false;
            if (tab)
            {
                tab.onClick.Invoke();
                yield return new WaitForSecondsRealtime(0.4f);
                Check(Find("Follow") && Find("Town Overview"), "Controls: the Camera view row offers Follow and Town Overview");
                var gone = new[] { "Point and click", "Keyboard (classic)", "Overhead", "Bird's eye", "Low angle", "Storybook" }.Where(n => Find(n)).ToList();
                bool firstPerson = SidUI.RootRT.GetComponentsInChildren<UnityEngine.UI.Text>().Any(t => t.text.Contains("First-person"));
                Check(gone.Count == 0 && !firstPerson, "Controls: no movement switch, no first person and none of the old views are offered"
                    + (gone.Count > 0 ? " (" + string.Join(", ", gone) + ")" : "") + (firstPerson ? " (first person)" : ""));
                Check(Fits(out int n), "Controls: every control is inside the panel (" + n + " controls)");
                Check(Find("Follow") && SidTownOverview.Active == false && !SidTownOverview.Pending, "Controls: Follow is the view in use");
                yield return Shot("settings-controls", 0.2f);
                var town = Find("Town Overview");
                if (town) { town.onClick.Invoke(); picked = true; }
                yield return null;
                Check(SidTownOverview.Pending, "picking Town Overview in Settings readies it for when the menu closes");
            }
            SidMenu.Back();
            yield return null;
            SidMenu.HidePause();
            yield return new WaitForSecondsRealtime(1.0f);
            if (picked)
            {
                Check(SidTownOverview.Active && SidGame.I.Mode == SidGame.GameMode.Overview, "and Town Overview opens as the game comes back");
                yield return Shot("settings-town-overview", 1.2f);
                SidPov.SetView(SidPov.ViewMode.Follow, false);
                yield return Until(() => !SidTownOverview.Active, 4);
                yield return new WaitForSecondsRealtime(0.5f);
            }
            Check(SidGame.I.Mode == SidGame.GameMode.Play && Cursor.lockState == CursorLockMode.None, "back in play, the cursor still free");
        }

        /// <summary>Both camera views in one place: Follow looks down on the player from behind; Town Overview rises high
        /// over the town with the player in the middle of the picture, standing still; Follow comes back down to it.</summary>
        IEnumerator Views(string place, Vector3 at, float yaw)
        {
            yield return Place(at, yaw);
            var v = SidPov.Follow;
            yield return new WaitForSecondsRealtime(2.6f);
            if (Pl.InInterior || Pl.Indoors || Pl.Swimming) Info(place + ": the spot is " + (Pl.Swimming ? "in the water" : "indoors") + " (" + Pl.transform.position.ToString("F1") + ")");
            float pitch = Cam.transform.eulerAngles.x, dist = Vector3.Distance(Cam.transform.position, Pl.transform.position + Vector3.up * 1.4f);
            var vp = Cam.cam.WorldToViewportPoint(Pl.transform.position + Vector3.up * 0.8f);
            bool seen = Seen(out string blocker);
            Info(place + " · Follow: looks down " + F(pitch) + " degrees from " + F(dist) + " m (view " + F(v.pitch) + " degrees, " + F(v.distance) + " m; lifted " + F(Cam.OverheadLift) + "), "
                + F(Cam.transform.position.y - Pl.transform.position.y) + " m above the player");
            Check(Mathf.Abs(pitch - (v.pitch + Cam.OverheadLift)) < 3f, place + " · Follow: the camera looks down at its view's angle");
            Check(vp.z > 0 && vp.x > 0.25f && vp.x < 0.75f && vp.y > 0.2f && vp.y < 0.8f, place + " · Follow: the player is in the middle of the picture");
            Check(seen, place + " · Follow: the player is in plain view" + (seen ? "" : " (behind " + blocker + ")"));
            yield return Shot("view-" + place + "-1-follow", 0.1f);

            var stood = Pl.transform.position;
            bool opened = SidPov.SetView(SidPov.ViewMode.TownOverview, false);
            Check(opened && SidGame.I.Mode == SidGame.GameMode.Overview && Cam.mode == SidCamera.CamMode.Overview, place + " · Town Overview opens");
            if (!opened) yield break;
            yield return new WaitForSecondsRealtime(3.2f);
            float above = Cam.transform.position.y - Pl.transform.position.y;
            vp = Cam.cam.WorldToViewportPoint(Pl.transform.position + Vector3.up * 0.8f);
            Info(place + " · Town Overview: " + F(above) + " m above the player, looking down " + F(Cam.transform.eulerAngles.x) + " degrees from " + F(SidTownOverview.Distance) + " m");
            Check(above > 30f && Cam.transform.eulerAngles.x > 35f, place + " · Town Overview: the camera is high above the town, looking down on it");
            Check(vp.z > 0 && vp.x > 0.3f && vp.x < 0.7f && vp.y > 0.25f && vp.y < 0.75f, place + " · Town Overview: it opens over the player's character");
            Check(Vector3.Distance(Pl.transform.position, stood) < 0.01f, place + " · Town Overview: the character stands still");
            yield return Shot("view-" + place + "-2-town-overview", 0.1f);

            SidPov.SetView(SidPov.ViewMode.Follow, false);
            yield return Until(() => !SidTownOverview.Active, 4);
            yield return new WaitForSecondsRealtime(1.0f);
            float back = Vector3.Distance(Cam.transform.position, Pl.transform.position + Vector3.up * 1.4f);
            Check(SidGame.I.Mode == SidGame.GameMode.Play && Cam.mode == SidCamera.CamMode.Follow && back < 12f,
                place + " · back to Follow: the camera is on the character again (" + F(back) + " m away)");
            Check(Vector3.Distance(Pl.transform.position, stood) < 0.01f, place + " · and the character is where it was left");
        }

        /// <summary>The top of whatever stands under a spot (roofs, trees, the ground), as the overview camera measures it.</summary>
        static float Surface(Vector3 p) => Physics.Raycast(new Vector3(p.x, 400, p.z), Vector3.down, out var hit, 800, Mask, QueryTriggerInteraction.Ignore) ? hit.point.y : -1.7f;

        /// <summary>Town Overview in depth, on Beacon Avenue: it opens from the HUD's View button and stops a walk under way
        /// on the spot; the movement keys and clicks then do nothing to the character; it pans, turns and zooms; it keeps
        /// above the roofs and inside the town; Space brings it back over the character; Esc glides it back down to the
        /// Follow view with no jump at the hand-over, and the keys walk again.</summary>
        IEnumerator Overview()
        {
            yield return Place(Street, 90);
            yield return new WaitForSecondsRealtime(1.0f);
            yield return ClickAt(Ground(Street + new Vector3(12, 0, 0)) + Vector3.up * 0.02f);
            yield return new WaitForSecondsRealtime(0.6f);
            Check(Pl.Click.Active, "overview: a walk is under way before it opens");
            var viewButton = Object.FindObjectsByType<UnityEngine.UI.Button>(FindObjectsSortMode.None).FirstOrDefault(b => b.name == "Button View" && b.gameObject.activeInHierarchy);
            Check(viewButton && viewButton.GetComponentInChildren<UnityEngine.UI.Text>().text == "View: Follow", "the HUD's View button reads \"View: Follow\"");
            if (viewButton) viewButton.onClick.Invoke(); else SidPov.SetView(SidPov.ViewMode.TownOverview, false);
            var at = Pl.transform.position; var cam0 = Cam.transform.position;
            yield return null;
            Check(SidTownOverview.Active && SidGame.I.Mode == SidGame.GameMode.Overview && Cam.mode == SidCamera.CamMode.Overview, "the HUD's View button opens Town Overview");
            Check(!Pl.Click.Active, "opening it stops the walk under way");
            // the rise: smooth, a little more each frame
            float maxStep = 0; var last = Cam.transform.position;
            for (float t = 0; t < 2.5f; t += Time.unscaledDeltaTime) { yield return null; maxStep = Mathf.Max(maxStep, Vector3.Distance(Cam.transform.position, last)); last = Cam.transform.position; }
            Check(maxStep < 8f, "the camera rises smoothly from where it was (largest step " + F(maxStep) + " m in a frame)");
            Check(viewButton && viewButton.GetComponentInChildren<UnityEngine.UI.Text>().text == "View: Town Overview", "the View button now reads \"View: Town Overview\"");
            Check(Vector3.Distance(Pl.transform.position, at) < 0.15f, "the character stopped on the spot (" + F(Vector3.Distance(Pl.transform.position, at)) + " m)");
            at = Pl.transform.position;
            yield return Shot("overview-opened", 0.1f);

            // the character stays put: the movement keys held down and clicks on the ground do nothing
            SidPlayer.TestInput = Vector3.forward;
            for (int i = 0; i < 3; i++)
            {
                Pl.Click.TestPointer = new Vector2(Screen.width * (0.4f + 0.1f * i), Screen.height * 0.45f);
                yield return null; Pl.Click.TestPress = true; yield return null; yield return null;
                yield return new WaitForSecondsRealtime(0.4f);
            }
            Pl.Click.TestPointer = null;
            SidPlayer.TestInput = Vector3.zero;
            Check(Vector3.Distance(Pl.transform.position, at) < 0.01f && !Pl.Click.Active, "keys held down and clicks on the town don't move the character (" + F(Vector3.Distance(Pl.transform.position, at)) + " m)");

            // pan: 60 m ahead
            var f0 = SidTownOverview.Focus;
            for (float t = 0; t < 2f; t += Time.unscaledDeltaTime) { SidTownOverview.TestPan = new Vector2(0, 30f * Time.unscaledDeltaTime); yield return null; }
            SidTownOverview.TestPan = Vector2.zero;
            yield return new WaitForSecondsRealtime(0.8f);
            float panned = Flat(SidTownOverview.Focus - f0).magnitude;
            Check(panned > 40f, "panning moves the view across the town (" + F(panned) + " m)");
            yield return Shot("overview-panned", 0.1f);
            // turn: a quarter of the way round
            float y0 = SidTownOverview.Yaw;
            for (float t = 0; t < 2f; t += Time.unscaledDeltaTime) { SidTownOverview.TestTurn = 45f * Time.unscaledDeltaTime; yield return null; }
            SidTownOverview.TestTurn = 0;
            yield return new WaitForSecondsRealtime(1.0f);
            float turned = Mathf.DeltaAngle(y0, SidTownOverview.Yaw);
            Check(Mathf.Abs(turned - 90f) < 10f, "turning rotates the view (" + F(turned) + " degrees of 90)");
            // tilt: steeper
            float p0 = SidTownOverview.Pitch;
            for (float t = 0; t < 1f; t += Time.unscaledDeltaTime) { SidTownOverview.TestTilt = 20f * Time.unscaledDeltaTime; yield return null; }
            SidTownOverview.TestTilt = 0;
            yield return new WaitForSecondsRealtime(1.2f);
            Check(SidTownOverview.Pitch > p0 + 10f, "tilting looks more steeply down (" + F(p0) + " to " + F(SidTownOverview.Pitch) + " degrees)");
            // zoom in, then all the way out
            float d0 = SidTownOverview.Distance;
            for (float t = 0; t < 1.5f; t += Time.unscaledDeltaTime) { SidTownOverview.TestZoom = 0.8f * Time.unscaledDeltaTime; yield return null; }
            SidTownOverview.TestZoom = 0;
            yield return new WaitForSecondsRealtime(1.2f);
            Check(SidTownOverview.Distance < d0 * 0.6f, "zooming in comes closer (" + F(d0) + " to " + F(SidTownOverview.Distance) + " m)");
            float clear = Cam.transform.position.y - Surface(Cam.transform.position);
            Check(clear >= SidTownOverview.Clearance - 0.25f, "zoomed in, the camera keeps above whatever is under it (" + F(clear) + " m clear)");
            yield return Shot("overview-zoomed-in", 0.1f);
            for (float t = 0; t < 2f; t += Time.unscaledDeltaTime) { SidTownOverview.TestZoom = -3f * Time.unscaledDeltaTime; yield return null; }
            SidTownOverview.TestZoom = 0;
            yield return new WaitForSecondsRealtime(2.0f);
            Check(SidTownOverview.Distance > 150f && SidTownOverview.Distance <= SidTownOverview.MaxDistance + 0.5f, "zooming out shows the whole town, up to its limit (" + F(SidTownOverview.Distance) + " m)");
            yield return Shot("overview-whole-town", 0.1f);
            // the view stays over the town
            for (float t = 0; t < 1f; t += Time.unscaledDeltaTime) { SidTownOverview.TestPan = new Vector2(0, 1500f * Time.unscaledDeltaTime); yield return null; }
            SidTownOverview.TestPan = Vector2.zero;
            yield return new WaitForSecondsRealtime(0.8f);
            var w = SidMapMarkers.World; var fz = SidTownOverview.Focus;
            Check(fz.x >= w.xMin - 41 && fz.x <= w.xMax + 41 && fz.z >= w.yMin - 41 && fz.z <= w.yMax + 41, "the view can't wander off past the edge of the town (" + fz.ToString("F0") + ")");
            Check(Vector3.Distance(Pl.transform.position, at) < 0.01f, "through all of it the character never moved (" + F(Vector3.Distance(Pl.transform.position, at)) + " m)");
            // Space: back over the character
            SidTownOverview.Recentre();
            for (float t = 0; t < 1.5f; t += Time.unscaledDeltaTime) { SidTownOverview.TestZoom = 1.5f * Time.unscaledDeltaTime; yield return null; }
            SidTownOverview.TestZoom = 0;
            yield return new WaitForSecondsRealtime(1.5f);
            Check(Flat(SidTownOverview.Focus - at).magnitude < 3f, "Space brings the view back over the character (" + F(Flat(SidTownOverview.Focus - at).magnitude) + " m off)");

            // Esc: back down to the Follow view, smoothly and without a jump where the Follow view takes over
            SidWindows.Escape();
            yield return null;
            Check(SidTownOverview.Returning, "Esc starts the glide back down to the character");
            maxStep = 0; last = Cam.transform.position; float landed = -1, afterLanding = 0; var prev = Vector3.zero; float t1 = Time.realtimeSinceStartup;
            while (Time.realtimeSinceStartup - t1 < 4f)
            {
                yield return null;
                var stepV = Cam.transform.position - last; float step = stepV.magnitude; last = Cam.transform.position;
                if (SidTownOverview.Active) maxStep = Mathf.Max(maxStep, step);
                else
                {
                    if (landed < 0) landed = Time.realtimeSinceStartup - t1;
                    afterLanding = Mathf.Max(afterLanding, (stepV - prev).magnitude);      // a jump shows as a sudden change of step
                    if (Time.realtimeSinceStartup - t1 > landed + 1.0f) break;
                }
                prev = stepV;
            }
            Check(landed > 0 && landed < 2.5f, "it lands back in the Follow view (" + F(landed) + " s)");
            Check(afterLanding < 0.6f, "no jump where the Follow view takes over (largest change " + F(afterLanding) + " m)");
            Info("the glide down: largest step " + F(maxStep) + " m in a frame");
            float back = Vector3.Distance(Cam.transform.position, Pl.transform.position + Vector3.up * 1.4f);
            var vp = Cam.cam.WorldToViewportPoint(Pl.transform.position + Vector3.up * 0.8f);
            Check(SidGame.I.Mode == SidGame.GameMode.Play && Cam.mode == SidCamera.CamMode.Follow && back < 12f && vp.z > 0 && vp.x > 0.25f && vp.x < 0.75f && vp.y > 0.15f && vp.y < 0.85f,
                "back in Follow the camera is on the character again (" + F(back) + " m away)");
            Check(viewButton && viewButton.GetComponentInChildren<UnityEngine.UI.Text>().text == "View: Follow", "and the View button reads \"View: Follow\" again");
            Check(Vector3.Distance(Pl.transform.position, at) < 0.01f, "the character is exactly where it was left");
            yield return Shot("overview-back-to-follow", 0.6f);
            // the controls are back
            SidPlayer.TestInput = Vector3.forward;
            yield return new WaitForSecondsRealtime(1.2f);
            SidPlayer.TestInput = Vector3.zero;
            Check(Flat(Pl.transform.position - at).magnitude > 1f, "the keys walk again in the Follow view (" + F(Flat(Pl.transform.position - at).magnitude) + " m)");
            yield return new WaitForSecondsRealtime(0.6f);
        }

        /// <summary>Click on a spot and watch the walk: it has to arrive, stop there, and get there without jerks.</summary>
        IEnumerator Walk(string label, Vector3 target, float seconds, bool detour)
        {
            yield return ClickAt(target + Vector3.up * 0.02f);
            var goal = Pl.Click.Goal; bool began = Pl.Click.Active; int stops = Pl.Click.Path.Count;
            Check(began && Flat(goal - target).magnitude < 0.8f, label + ": the click lands on that spot (" + F(Flat(goal - target).magnitude) + " m off)");
            if (detour) Check(stops >= 2, label + ": the way goes round it (" + stops + " stops)");
            float t0 = Time.realtimeSinceStartup, top = 0, sharpest = 0, travelled = 0; var last = Pl.transform.position; Vector3 heading = Vector3.zero;
            while (Pl.Click.Active && Time.realtimeSinceStartup - t0 < seconds)
            {
                yield return null;
                var step = Flat(Pl.transform.position - last); last = Pl.transform.position;
                float dt = Mathf.Max(Time.deltaTime, 1e-4f), speed = step.magnitude / dt;
                travelled += step.magnitude; top = Mathf.Max(top, speed);
                if (speed > 1f) { if (heading != Vector3.zero) sharpest = Mathf.Max(sharpest, Vector3.Angle(heading, step) / dt); heading = step; }
            }
            float took = Time.realtimeSinceStartup - t0;
            yield return new WaitForSecondsRealtime(0.6f);
            float off = Flat(Pl.transform.position - target).magnitude;
            Info(label + ": " + F(travelled) + " m in " + F(took) + " s, top speed " + F(top) + " m/s, sharpest turn " + F(sharpest) + " degrees a second, stopped " + F(off) + " m from the spot");
            Check(!Pl.Click.Active && off < 0.5f, label + ": the walk arrives and stops on the spot");
            Check(sharpest < 1200f, label + ": no sudden swerves on the way");
        }

        IEnumerator Bench()
        {
            var at = Pl.transform.position;
            var seat = SidInteractable.All.Where(s => s && s.kind == SidKind.Seat && s.seat && s.isActiveAndEnabled && !s.occupied && s.Available && Mathf.Abs(s.transform.position.y - at.y) < 3)
                .OrderBy(s => (s.transform.position - at).sqrMagnitude).FirstOrDefault();
            if (!seat) { Info("no free bench in town: the sitting checks are skipped"); yield break; }
            // stand a few steps from it, the view turned so that it is in the picture
            var stand = Ground(seat.seat.position + seat.seat.forward * 4f);
            yield return Place(stand, Mathf.Atan2(-seat.seat.forward.x, -seat.seat.forward.z) * Mathf.Rad2Deg);
            Pl.Click.TestPointer = Cam.cam.WorldToScreenPoint(seat.transform.position + Vector3.up * 0.4f);
            yield return null; yield return null;
            var hover = Pl.Click.Hover;
            Check(hover && hover.kind == SidKind.Seat, "pointing at a bench names it (" + (hover ? hover.Prompt : "nothing") + ")");
            yield return Shot("pointing-at-a-bench", 0.2f);
            Pl.Click.TestPress = true;
            yield return null; yield return null;
            Pl.Click.TestPointer = null;
            Check(Pl.Click.Using || Pl.IsSeated, "a click on it sets off towards it");
            yield return Until(() => Pl.IsSeated, 20);
            Check(Pl.IsSeated, "the walk ends sitting on the bench");
            yield return Shot("seated", 0.8f);
            // a click on the ground: up, and off
            var spot = Ground(stand);
            yield return ClickAt(spot + Vector3.up * 0.02f);
            yield return Until(() => !Pl.IsSeated, 3);
            Check(!Pl.IsSeated, "a click on the ground stands up");
            yield return Until(() => !Pl.Click.Active, 12);
            Check(Flat(Pl.transform.position - spot).magnitude < 0.6f, "and walks to where the click was (" + F(Flat(Pl.transform.position - spot).magnitude) + " m off)");
        }

        IEnumerator Fronts()
        {
            // close under the shop fronts north of the pavement, the view turned to each side of the street in turn
            yield return Place(Street, 90);
            var near = Street;
            for (float z = 0; z < 6; z += 0.25f)
                if (Physics.CheckCapsule(Street + new Vector3(0, 0.5f, z + 0.6f), Street + new Vector3(0, 1.5f, z + 0.6f), 0.3f, Mask, QueryTriggerInteraction.Ignore)) break;
                else near = Street + new Vector3(0, 0, z);
            yield return Place(Ground(near), 0);
            float most = 0; float mostYaw = 0;
            foreach (float yaw in new[] { 0f, 90f, 180f, 270f })
            {
                Cam.TurnTo(yaw);
                yield return new WaitForSecondsRealtime(2.2f);
                bool seen = Seen(out string blocker);
                Info("shop fronts, looking " + F(yaw) + ": lifted " + F(Cam.OverheadLift) + " degrees, camera " + F(Vector3.Distance(Cam.transform.position, Pl.transform.position)) + " m away");
                Check(seen, "under the shop fronts, looking " + F(yaw) + ": the player stays in plain view" + (seen ? "" : " (behind " + blocker + ")"));
                if (Mathf.Abs(Cam.OverheadLift) >= most) { most = Mathf.Abs(Cam.OverheadLift); mostYaw = yaw; }
            }
            Cam.TurnTo(mostYaw);
            yield return new WaitForSecondsRealtime(2.2f);
            yield return Shot("over-the-shop-fronts", 0.1f);
        }

        IEnumerator Shop()
        {
            var store = SidStore.Get(SidCoffeeShop.StoreId);
            if (!store || !store.room) { Info("no coffee shop room: the indoor checks are skipped"); yield break; }
            var room = store.room.transform;
            SidGame.I.PlaceAt(new SidSpawn { pos = room.TransformPoint(new Vector3(0, 0.05f, 3.3f)), yaw = room.eulerAngles.y + 180, room = store.room, interior = true });
            yield return new WaitForSecondsRealtime(2.5f);
            var p = Cam.transform.position;
            bool ceiling = Physics.Raycast(p, Vector3.up, out var up, 8, Mask, QueryTriggerInteraction.Ignore);
            Info("coffee shop: camera " + F(p.y - Pl.transform.position.y) + " m above the floor, " + F(Vector3.Distance(p, Pl.transform.position + Vector3.up * 1.4f)) + " m from the player, looking down " + F(Cam.transform.eulerAngles.x) + " degrees");
            Check(ceiling && up.distance > 0.1f, "in a shop the camera stays inside, under the ceiling");
            bool opened = SidPov.SetView(SidPov.ViewMode.TownOverview, false);
            yield return null;
            Check(!opened && !SidTownOverview.Active && SidGame.I.Mode == SidGame.GameMode.Play, "in a shop Town Overview waits until you're outside");
            var vp = Cam.cam.WorldToViewportPoint(Pl.transform.position + Vector3.up * 0.8f);
            Check(vp.z > 0 && vp.x > 0.15f && vp.x < 0.85f && vp.y > 0.1f && vp.y < 0.9f, "and the player is in the picture");
            yield return Shot("coffee-shop", 0.1f);
            // a few steps across the shop floor
            var target = Ground(Pl.transform.position + Pl.transform.forward * 2.5f);
            yield return ClickAt(target + Vector3.up * 0.02f);
            bool began = Pl.Click.Active; var goal = Pl.Click.Goal;
            yield return Until(() => !Pl.Click.Active, 10);
            yield return new WaitForSecondsRealtime(0.5f);
            Check(began && Flat(Pl.transform.position - goal).magnitude < 0.6f, "a click on the shop floor walks there (" + F(Flat(Pl.transform.position - goal).magnitude) + " m off)");
            // further in, with room behind: the camera settles a few steps back
            yield return new WaitForSecondsRealtime(1.5f);
            float away = Vector3.Distance(Cam.transform.position, Pl.transform.position + Vector3.up * 1.4f);
            Info("coffee shop, a few steps in: camera " + F(away) + " m from the player, looking down " + F(Cam.transform.eulerAngles.x) + " degrees");
            Check(away > 2.2f, "indoors the camera keeps its distance (it does not crowd in on the player's head)");
            yield return Shot("coffee-shop-inside", 0.1f);
            yield return Place(Street, 90);
        }
    }
}
