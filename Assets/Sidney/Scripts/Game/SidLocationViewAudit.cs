using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace SidneyHarbor.Game
{
    /// <summary>Opt-in check of the static POV in locations (SH-034), in the real game with point and click
    /// (-sidneyLocationViewAudit [dir] -sidneyClickMove): the ticket's acceptance criteria for the Harbor Arcade, and no
    /// change in every other place you can go into.
    /// * Arcade: entering switches to the fixed view; the camera stays put whatever you do (walk, the turn API, Town
    ///   Overview); the whole room is in the picture, clear of the bar; the front wall and ceiling are away and the frame
    ///   is on; no turn arrows, View button or minimap; the bar with its name, Play a game and Exit; a machine under the
    ///   pointer is named by a bubble and clicking it walks you there and opens it; a taken machine can't be clicked
    ///   (and nothing next to it is picked instead); Play a game seats you at the nearest free machine; the entrance
    ///   planks lead out; Exit returns you to Beacon Avenue in the Follow view with the town camera as it was.
    /// * Every other place behind a door: the usual Follow camera and HUD, unchanged.
    /// Screenshots and checks.txt go to the folder given (default LocalToolData/LocationView next to the build).</summary>
    public sealed class SidLocationViewAudit : MonoBehaviour
    {
        readonly List<string> results = new List<string>();
        string folder;
        int failures, errors;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (Environment.GetCommandLineArgs().Contains("-sidneyLocationViewAudit") && !FindAnyObjectByType<SidLocationViewAudit>())
                new GameObject("Location view audit").AddComponent<SidLocationViewAudit>();
        }

        void Awake()
        {
            var args = Environment.GetCommandLineArgs();
            int i = Array.IndexOf(args, "-sidneyLocationViewAudit");
            folder = i >= 0 && i + 1 < args.Length && !args[i + 1].StartsWith("-") ? args[i + 1]
                : Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "..", "LocalToolData", "LocationView"));
            Directory.CreateDirectory(folder);
            Application.logMessageReceived += (message, stack, type) => { if (type == LogType.Error || type == LogType.Exception) { errors++; results.Add("ERROR " + message); } };
            StartCoroutine(Guarded());
        }

        IEnumerator Guarded()
        {
            var run = Run();
            while (true)
            {
                object cur;
                try { if (!run.MoveNext()) break; cur = run.Current; }
                catch (Exception e) { Check(false, "the audit ran to the end (" + e.GetType().Name + ": " + e.Message + ")"); break; }
                yield return cur;
            }
            Finish();
        }

        void Check(bool ok, string name)
        {
            results.Add((ok ? "PASS " : "FAIL ") + name);
            if (!ok) failures++;
            File.WriteAllLines(Path.Combine(folder, "checks.txt"), results);
        }
        void Info(string line) { results.Add("INFO " + line); File.WriteAllLines(Path.Combine(folder, "checks.txt"), results); }

        IEnumerator Capture(string name, float delay = 0.5f)
        {
            yield return new WaitForSecondsRealtime(delay);
            yield return new WaitForEndOfFrame();
            var shot = ScreenCapture.CaptureScreenshotAsTexture();
            File.WriteAllBytes(Path.Combine(folder, name + ".png"), shot.EncodeToPNG());
            Destroy(shot);
            yield return null;
        }

        static bool Visible(Button b)
        {
            if (!b || !b.isActiveAndEnabled) return false;
            var rt = (RectTransform)b.transform; var corners = new Vector3[4]; rt.GetWorldCorners(corners);
            var a = RectTransformUtility.WorldToScreenPoint(null, corners[0]); var c = RectTransformUtility.WorldToScreenPoint(null, corners[2]);
            return a.x >= 0 && a.y >= 0 && c.x <= Screen.width && c.y <= Screen.height && (c - a).x > 60;
        }

        static GameObject HudPart(string name)
        {
            var hud = SidHUD.I ? SidHUD.I.transform : null;
            if (!hud) return null;
            foreach (Transform t in hud) if (t.name == name) return t.gameObject;
            return null;
        }
        static bool HudShows(string name) { var g = HudPart(name); return g && g.activeInHierarchy; }

        /// <summary>Point at a world spot (the screen point the camera sees it at), optionally clicking there.</summary>
        static void PointAt(SidPlayer p, Vector3 world, bool press)
        {
            var sp = SidCamera.I.cam.WorldToScreenPoint(world);
            p.Click.TestPointer = new Vector2(sp.x, sp.y);
            p.Click.TestPress = press;
        }
        static Vector3 ColliderTop(GameObject g)
        {
            var b = g.GetComponent<Collider>().bounds;
            return new Vector3(b.center.x, b.max.y - 0.25f, b.center.z);
        }

        IEnumerator WaitFor(Func<bool> done, float seconds)
        {
            float until = Time.realtimeSinceStartup + seconds;
            while (!done() && Time.realtimeSinceStartup < until) yield return null;
        }

        IEnumerator Run()
        {
            yield return new WaitForSecondsRealtime(5);
            var game = SidGame.I;
            game.NewGame("View check", new SidLook());
            yield return new WaitForSecondsRealtime(7);
            var player = SidPlayer.I; var cam = SidCamera.I;
            SidWorld.I.clockRunning = false; SidSave.State.minutes = 14 * 60;
            Check(SidPov.Click, "point and click play (-sidneyClickMove)");
            // (the arrival glide hands over to Follow; wait for it)
            yield return WaitFor(() => game.Mode == SidGame.GameMode.Play && !SidTownOverview.Active, 15);

            var store = SidStore.Get("arcade");
            var room = store ? store.room : null;
            var view = room ? room.GetComponent<SidLocationView>() : null;
            Check(view, "the Harbor Arcade's room has a fixed view (SidLocationView)");
            if (!view) yield break;
            Check(view.exit && view.exit.kind == SidKind.Door && view.exit.target == store.outside, "its way out is the door back to Beacon Avenue");
            Check(view.cutaway.Length == 2 && view.cutaway.All(r => r) && view.frame.Length == 1 && view.frame[0], "it knows its door wall, ceiling and diorama frame (" + view.cutaway.Length + ", " + view.frame.Length + ")");
            Check(view.actions.Contains(SidArcade.PlayAction) && SidLocationView.Find(SidArcade.PlayAction) != null, "its bar offers Play a game, and the arcade's code handles it");
            var machines = room.GetComponentsInChildren<SidInteractable>(true).Where(i => i && i.kind == SidKind.Arcade).ToList();      // (the room is off until you go in)
            int proxies = room.GetComponentsInChildren<SidClickProxy>(true).Count(p => p.use && p.use.kind == SidKind.Arcade);
            Check(machines.Count == 20 && proxies == 40, "every cabinet and stool is clickable itself (" + machines.Count + " machines, " + proxies + " clickable objects)");
            Check(!SidLocationView.On, "out on the street there is no fixed view");
            var clearBefore = cam.cam.clearFlags; var bgBefore = cam.cam.backgroundColor;

            // ---------------------------------------------------------------- in through the street door
            player.Teleport(store.outside.position, store.outside.eulerAngles.y + 180);
            yield return new WaitForSecondsRealtime(0.5f);
            var door = player.Target;
            Check(door && door.kind == SidKind.Door && SidRoom.Of(door.target) == room, "at the arcade's street door, the prompt is its door (" + (door ? door.Prompt : "none") + ")");
            if (door) game.Interact(door);
            yield return WaitFor(() => game.Mode == SidGame.GameMode.Play && player.InInterior, 6);
            yield return new WaitForSecondsRealtime(0.6f);
            Check(player.InInterior && SidRoom.Current == room, "entering puts you inside the arcade");
            Check(SidLocationView.Active == view && cam.mode == SidCamera.CamMode.Follow, "entering switches to the arcade's fixed view");
            var pose = (cam.transform.position, cam.transform.rotation);
            var fwd = cam.transform.forward;
            float down = Mathf.Asin(-fwd.y) * Mathf.Rad2Deg;
            float facing = Mathf.Abs(Mathf.DeltaAngle(Quaternion.LookRotation(Vector3.ProjectOnPlane(fwd, Vector3.up)).eulerAngles.y, room.transform.eulerAngles.y + 180));
            Check(Mathf.Abs(down - view.pitch) < 0.5f && facing < 0.5f, "the camera looks into the room from the door side, " + down.ToString("F1") + " degrees down (off the room's axis by " + facing.ToString("F2") + ")");
            Check(!view.Contains(cam.transform.position, 0) && cam.transform.position.y > room.transform.position.y + view.height, "the camera stands outside the room, above its walls (" + cam.transform.position.ToString("F1") + ")");
            Check(view.cutaway.All(r => r.shadowCastingMode == UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly) && view.frame.All(r => r.enabled),
                "the door wall and ceiling are taken away (shadows only) and the diorama frame is on");
            Check(cam.cam.clearFlags == CameraClearFlags.SolidColor, "behind the room: the view's dark backdrop");
            // the whole room in the picture, clear of the bar, and filling it
            var corners = view.FrameCorners().Select(p => cam.cam.WorldToViewportPoint(p)).ToList();
            float x0 = corners.Min(p => p.x), x1 = corners.Max(p => p.x), y0 = corners.Min(p => p.y), y1 = corners.Max(p => p.y);
            var safe = SidLocationView.Safe;
            Check(corners.All(p => p.z > 0) && x0 >= safe.xMin - 0.005f && x1 <= safe.xMax + 0.005f && y0 >= safe.yMin - 0.005f && y1 <= safe.yMax + 0.005f,
                "every corner of the room and its frame is in the picture, above the bar (x " + x0.ToString("F3") + ".." + x1.ToString("F3") + ", y " + y0.ToString("F3") + ".." + y1.ToString("F3") + ")");
            Check((x1 - x0) / safe.width > 0.96f || (y1 - y0) / safe.height > 0.96f, "the room fills the picture (" + ((x1 - x0) / safe.width).ToString("P0") + " of its width, " + ((y1 - y0) / safe.height).ToString("P0") + " of its height)");
            var pv = cam.cam.WorldToViewportPoint(player.transform.position + Vector3.up);
            Check(pv.z > 0 && pv.x > 0.05f && pv.x < 0.95f && pv.y > 0.12f && pv.y < 0.95f, "you are in the picture, standing inside the door (" + pv.ToString("F2") + ")");
            // the interface
            var hud = SidLocationHud.I;
            Check(hud && hud.Dock && hud.Dock.gameObject.activeInHierarchy, "the location bar is on screen");
            Check(hud && Visible(hud.ExitButton), "its Exit button is on screen");
            var play = hud ? hud.Actions.FirstOrDefault(a => a.action.id == SidArcade.PlayAction).button : null;
            Check(Visible(play), "its Play a game button is on screen");
            var names = hud && hud.Dock ? hud.Dock.GetComponentsInChildren<Text>().Select(t => t.text).ToList() : new List<string>();
            Check(names.Contains("Harbor Arcade") && names.Contains("Click any machine to play"), "the bar names the place and what to do (" + string.Join(" | ", names) + ")");
            Check(!HudShows("View controls"), "no turn arrows or View button (the view can't be turned or swapped)");
            Check(!HudShows("Minimap"), "the minimap is put away (the room fills the screen)");
            Check(HudShows("Clock") && HudShows("Coins"), "the clock and coins stay");
            if (hud && hud.Dock)
            {
                var c = new Vector3[4]; hud.Dock.GetWorldCorners(c);
                Check(c[2].y / Screen.height <= safe.yMin + 0.002f, "the bar stays under the room (its top at " + (c[2].y / Screen.height).ToString("F3") + " of the screen height)");
            }
            yield return Capture("01-arcade-fixed-view", 0.8f);

            // ---------------------------------------------------------------- the camera stays put
            cam.Turn(90); cam.TurnHeld(30);
            bool overview = SidTownOverview.Enter();
            yield return new WaitForSecondsRealtime(1.2f);
            Check(!overview && !SidTownOverview.Active, "Town Overview can't be opened from inside");
            Check(Vector3.Distance(cam.transform.position, pose.Item1) < 0.001f && Quaternion.Angle(cam.transform.rotation, pose.Item2) < 0.01f, "turning the view (the HUD's turn API) leaves the camera where it is");
            // walk with a click on the floor: you move, the camera does not
            var spot = room.transform.TransformPoint(new Vector3(0, 0, 0.3f));
            var from = player.transform.position;
            PointAt(player, spot, true);
            yield return WaitFor(() => Vector3.ProjectOnPlane(player.transform.position - spot, Vector3.up).magnitude < 0.4f, 8);
            Check(Vector3.ProjectOnPlane(player.transform.position - spot, Vector3.up).magnitude < 0.4f, "a click on the floor walks you there (from " + from.ToString("F1") + " to " + player.transform.position.ToString("F1") + ")");
            Check(Vector3.Distance(cam.transform.position, pose.Item1) < 0.001f && Quaternion.Angle(cam.transform.rotation, pose.Item2) < 0.01f, "walking about, the camera stays where it is");
            Check(SidLocationView.Active == view, "the view stays on while you walk");
            yield return Capture("02-walked-in", 0.2f);

            // ---------------------------------------------------------------- a machine under the pointer, then a click on it
            var m = machines.OrderBy(x => Vector3.Distance(x.transform.position, room.transform.TransformPoint(new Vector3(3.25f, 0, -1.5f)))).First();
            var cab = room.GetComponentsInChildren<SidClickProxy>(true).First(p => p.use == m && p.anchor).gameObject;
            PointAt(player, ColliderTop(cab), false);
            yield return null; yield return null; yield return new WaitForSecondsRealtime(0.4f);
            Check(player.Click.Hover == m, "pointing at a cabinet picks its machine (" + (player.Click.Hover ? player.Click.Hover.name : "nothing") + ", wanted " + m.name + ")");
            Check(hud && hud.BubbleShown && hud.BubbleText == "Play" && hud.BubbleFor == m, "a bubble over it says Play (" + (hud ? hud.BubbleText : "") + ")");
            yield return Capture("03-hover-machine", 0.1f);
            PointAt(player, ColliderTop(cab), true);
            yield return WaitFor(() => SidArcadeMachine.IsOpen, 12);
            Check(SidArcadeMachine.IsOpen && player.SeatedOn == m, "clicking the cabinet walks you to it, sits you down and opens its screen");
            Check(hud && !hud.Dock.gameObject.activeInHierarchy, "the bar steps aside while the machine's screen is up");
            yield return Capture("04-machine-open", 0.4f);
            if (SidArcadeMachine.Current) SidArcadeMachine.Current.TestExit();
            player.Click.TestPointer = null;
            yield return new WaitForSecondsRealtime(0.5f);
            Check(!player.IsSeated && game.Mode == SidGame.GameMode.Play && SidLocationView.Active == view, "Exit on the machine stands you up, back in the fixed view");
            Check(Vector3.Distance(cam.transform.position, pose.Item1) < 0.001f, "the camera is exactly where it was");
            Check(hud && hud.Dock.gameObject.activeInHierarchy, "the bar is back");

            // ---------------------------------------------------------------- a machine somebody is on
            var taken = machines.First(x => x != m && Vector3.Distance(x.transform.position, m.transform.position) > 1.5f);
            taken.occupied = true;
            var takenCab = room.GetComponentsInChildren<SidClickProxy>(true).First(p => p.use == taken && p.anchor).gameObject;
            PointAt(player, ColliderTop(takenCab), false);
            yield return null; yield return null; yield return new WaitForSecondsRealtime(0.2f);
            Check(player.Click.Hover == null, "a machine somebody is playing can't be picked, and nothing next to it is picked instead (" + (player.Click.Hover ? player.Click.Hover.name : "nothing") + ")");
            taken.occupied = false;
            player.Click.TestPointer = null;

            // ---------------------------------------------------------------- Play a game
            var nearest = SidArcade.NearestFree(room, player.transform.position);
            if (play) play.onClick.Invoke();
            yield return WaitFor(() => SidArcadeMachine.IsOpen, 12);
            Check(SidArcadeMachine.IsOpen && player.SeatedOn == nearest, "Play a game takes you to the nearest free machine and opens it (" + (player.SeatedOn ? player.SeatedOn.name : "none") + ", nearest " + (nearest ? nearest.name : "none") + ")");
            if (SidArcadeMachine.Current) SidArcadeMachine.Current.TestExit();
            yield return new WaitForSecondsRealtime(0.5f);

            // ---------------------------------------------------------------- the entrance planks lead out
            var entrance = view.transform.TransformPoint(view.entranceCentre);
            PointAt(player, entrance, false);
            yield return null; yield return null; yield return new WaitForSecondsRealtime(0.3f);
            Check(player.Click.Hover == view.exit && hud.BubbleShown && hud.BubbleText == "Leave", "pointing at the entrance planks offers the way out (" + (hud ? hud.BubbleText : "") + ")");
            yield return Capture("05-hover-entrance", 0.1f);
            // the floor just inside the door is floor, not the door
            PointAt(player, room.transform.TransformPoint(new Vector3(0, 0, view.halfDepth - 1.4f)), false);
            yield return null; yield return null;
            Check(player.Click.Hover == null, "the floor just inside the door is walkable floor, not the door (" + (player.Click.Hover ? player.Click.Hover.Prompt : "nothing") + ")");
            player.Click.TestPointer = null;

            // ---------------------------------------------------------------- Exit
            var exitButton = hud ? hud.ExitButton : null;
            if (exitButton) exitButton.onClick.Invoke();
            yield return WaitFor(() => game.Mode == SidGame.GameMode.Play && !player.InInterior, 6);
            yield return new WaitForSecondsRealtime(0.8f);
            Check(!player.InInterior && !SidRoom.Current && Vector3.Distance(player.transform.position, store.outside.position) < 1.5f, "Exit takes you out to the arcade's door on Beacon Avenue (" + player.transform.position.ToString("F1") + ")");
            Check(!SidLocationView.On && cam.mode == SidCamera.CamMode.Follow && Vector3.Distance(cam.transform.position, player.transform.position) < 16f, "back outside, the Follow camera is with you again (" + Vector3.Distance(cam.transform.position, player.transform.position).ToString("F1") + " m)");
            Check(cam.cam.clearFlags == clearBefore && cam.cam.backgroundColor == bgBefore, "the town camera's sky is back as it was");
            Check(view.cutaway.All(r => r.shadowCastingMode == UnityEngine.Rendering.ShadowCastingMode.On) && view.frame.All(r => !r.enabled), "the room is put back as built (walls and ceiling drawn, frame off)");
            Check(HudShows("View controls") && HudShows("Minimap") && !(hud && hud.Dock && hud.Dock.gameObject.activeInHierarchy), "the turn arrows, View button and minimap are back; the location bar is gone");
            yield return Capture("06-back-on-beacon-avenue", 0.6f);

            // in again, and out over the entrance planks
            player.Teleport(store.outside.position, store.outside.eulerAngles.y + 180);
            yield return new WaitForSecondsRealtime(0.4f);
            if (player.Target) game.Interact(player.Target);
            yield return WaitFor(() => game.Mode == SidGame.GameMode.Play && player.InInterior, 6);
            yield return new WaitForSecondsRealtime(0.5f);
            Check(SidLocationView.Active == view && Vector3.Distance(cam.transform.position, pose.Item1) < 0.01f, "going in again gives the same fixed view");
            PointAt(player, entrance, true);
            yield return WaitFor(() => game.Mode == SidGame.GameMode.Play && !player.InInterior, 10);
            player.Click.TestPointer = null;
            yield return new WaitForSecondsRealtime(0.8f);
            Check(!player.InInterior && !SidLocationView.On, "clicking the entrance planks walks you out to the street");

            // ---------------------------------------------------------------- every other place behind a door: unchanged
            var others = SidStore.All.Where(s => s && s.room && s.outside && s.id != "arcade").GroupBy(s => s.room).Select(g => g.First()).OrderBy(s => s.label, StringComparer.Ordinal).ToList();
            Info(others.Count + " other places behind doors: " + string.Join(", ", others.Select(s => s.label)));
            int k = 0;
            foreach (var s in others)
            {
                k++;
                var inDoor = SidInteractable.All.FirstOrDefault(i => i && i.kind == SidKind.Door && i.target && SidRoom.Of(i.target) == s.room && !SidRoom.Of(i.transform));
                if (!inDoor) { Info(s.label + ": no street door found (skipped)"); continue; }
                if (s.room.GetComponent<SidLocationView>()) { Info(s.label + ": has a fixed view of its own"); continue; }
                game.Interact(inDoor);
                yield return WaitFor(() => game.Mode == SidGame.GameMode.Play && SidRoom.Current == s.room, 6);
                yield return new WaitForSecondsRealtime(0.8f);
                bool inside = SidRoom.Current == s.room;
                var camPos = cam.transform.position;
                bool follows = Vector3.Distance(camPos, player.transform.position) < 14f && cam.mode == SidCamera.CamMode.Follow;
                Check(inside && !SidLocationView.On && follows && HudShows("View controls") && !(hud && hud.Dock && hud.Dock.gameObject.activeInHierarchy),
                    s.label + ": the usual Follow camera and HUD inside (camera " + Vector3.Distance(camPos, player.transform.position).ToString("F1") + " m from you)");
                if (k <= 8) yield return Capture(string.Format("2{0:00}-{1}", k, new string(s.label.Where(char.IsLetterOrDigit).ToArray())), 0.2f);
                var outDoor = SidInteractable.All.FirstOrDefault(i => i && i.kind == SidKind.Door && i.target == s.outside && SidRoom.Of(i.transform) == s.room);
                if (outDoor) game.Interact(outDoor);
                else { var home = (SidGame.HomeSpawn != null ? SidGame.HomeSpawn() : null) ?? game.TownStart(); game.PlaceAt(home); }
                yield return WaitFor(() => game.Mode == SidGame.GameMode.Play && !player.InInterior, 6);
                yield return new WaitForSecondsRealtime(0.3f);
            }
        }

        void Finish()
        {
            Check(errors == 0, "runtime has no errors (" + errors + ")");
            results.Add("RESULT " + (failures == 0 ? "PASS" : "FAIL") + " failures=" + failures + " errors=" + errors);
            File.WriteAllLines(Path.Combine(folder, "checks.txt"), results);
            Application.Quit(failures == 0 ? 0 : 1);
        }
    }
}
