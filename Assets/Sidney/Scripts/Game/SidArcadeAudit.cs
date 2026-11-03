using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace SidneyHarbor.Game
{
    /// <summary>Opt-in Harbor Arcade check (-sidneyArcadeAudit [dir]): the Part 1 acceptance criteria in the real game.
    /// The street front by day and night; the door in and out; walking the aisles; and at every machine the E prompt,
    /// sitting, the full-screen "Coming soon" with its Exit button, Exit standing you up with the controls back, Esc
    /// doing the same, a busy machine refusing a second player.  Screenshots and checks.txt go to the folder given
    /// (default LocalToolData/ArcadeAudit next to the build).</summary>
    public sealed class SidArcadeAudit : MonoBehaviour
    {
        readonly List<string> results = new List<string>();
        string folder;
        int failures, errors;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (Environment.GetCommandLineArgs().Contains("-sidneyArcadeAudit") && !FindAnyObjectByType<SidArcadeAudit>())
                new GameObject("Arcade audit").AddComponent<SidArcadeAudit>();
        }

        void Awake()
        {
            var args = Environment.GetCommandLineArgs();
            int i = Array.IndexOf(args, "-sidneyArcadeAudit");
            folder = i >= 0 && i + 1 < args.Length && !args[i + 1].StartsWith("-") ? args[i + 1]
                : Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "..", "LocalToolData", "ArcadeAudit"));
            Directory.CreateDirectory(folder);
            Application.logMessageReceived += (message, stack, type) => { if (type == LogType.Error || type == LogType.Exception) { errors++; results.Add("ERROR " + message); } };
            StartCoroutine(Run());
        }

        void Check(bool ok, string name)
        {
            results.Add((ok ? "PASS " : "FAIL ") + name);
            if (!ok) failures++;
            File.WriteAllLines(Path.Combine(folder, "checks.txt"), results);
        }

        IEnumerator Capture(string name, float delay = 0.5f)
        {
            yield return new WaitForSecondsRealtime(delay);
            yield return new WaitForEndOfFrame();
            var shot = ScreenCapture.CaptureScreenshotAsTexture();
            File.WriteAllBytes(Path.Combine(folder, name + ".png"), shot.EncodeToPNG());
            Destroy(shot);
            yield return null;
        }

        static void CameraAt(Vector3 pos, Vector3 look, float fov)
        {
            SidCamera.I.Shot(pos, look, fov);
            SidCamera.I.transform.position = pos; SidCamera.I.transform.LookAt(look); SidCamera.I.cam.fieldOfView = fov;
        }

        static bool PromptShows(string text) =>
            FindObjectsByType<Text>(FindObjectsInactive.Exclude).Any(t => t && t.isActiveAndEnabled && t.text == text);

        /// <summary>Walk the player (its own controller and collision) towards a point; true when it gets there.</summary>
        static IEnumerator Walk(SidPlayer p, Vector3 to, float seconds, Action<bool> done)
        {
            float t = 0;
            while (t < seconds)
            {
                var d = Vector3.ProjectOnPlane(to - p.transform.position, Vector3.up);
                if (d.magnitude < 0.35f) { done(true); yield break; }
                p.transform.rotation = Quaternion.LookRotation(d.normalized);
                p.Navigation.Move(d.normalized, 2.3f, -2f, Time.deltaTime, true);
                t += Time.deltaTime;
                yield return null;
            }
            done(Vector3.ProjectOnPlane(to - p.transform.position, Vector3.up).magnitude < 0.35f);
        }

        IEnumerator Run()
        {
            yield return new WaitForSecondsRealtime(5);
            var game = SidGame.I;
            game.NewGame("Arcade check", new SidLook());
            yield return new WaitForSecondsRealtime(6);
            var player = SidPlayer.I;
            SidWorld.I.clockRunning = false; SidSave.State.minutes = 14 * 60;
            var store = SidStore.Get("arcade");
            Check(store && store.outside && store.room, "Harbor Arcade store exists with a street door and a room");
            if (!store) { Finish(); yield break; }
            Check(SidStore.All.Count(s => s && s.id == "cafe") == 1, "Beacon Bakery (the town's coffee shop) is still there");
            Check(SidMapMarkers.Activities().Any(a => a.label.StartsWith("Harbor Arcade")), "map lists Harbor Arcade under activities");
            Check(SidGame.Handlers.ContainsKey(SidKind.Arcade), "arcade interaction handler registered");

            // ---- the street front
            var outside = store.outside; var f = outside.forward; var right = Vector3.Cross(Vector3.up, f);
            var face = outside.position - f * 1.7f;
            player.Teleport(outside.position + f * 3f, outside.eulerAngles.y + 180);
            CameraAt(face + f * 13f + Vector3.up * 2.4f, face + Vector3.up * 3.6f, 52); yield return Capture("01-front-day", 1.5f);
            CameraAt(face + f * 8f - right * 7f + Vector3.up * 1.8f, face + Vector3.up * 2.6f, 55); yield return Capture("02-front-angle-day");
            CameraAt(face + f * 3.2f + Vector3.up * 1.6f, face + Vector3.up * 1.6f - right * 1.2f, 60); yield return Capture("03-display-closeup");
            SidSave.State.minutes = 21.5f * 60;
            CameraAt(face + f * 13f + Vector3.up * 2.4f, face + Vector3.up * 3.6f, 52); yield return Capture("04-front-night", 2f);
            CameraAt(face + f * 8f + right * 7f + Vector3.up * 1.8f, face + Vector3.up * 2.6f, 55); yield return Capture("05-front-angle-night");
            SidSave.State.minutes = 14 * 60;

            // ---- going in: E prompt at the door, then through it
            SidCamera.I.mode = SidCamera.CamMode.Follow;
            player.Teleport(outside.position, outside.eulerAngles.y + 180);
            yield return new WaitForSecondsRealtime(0.4f);
            var door = player.Target;
            Check(door && door.kind == SidKind.Door && door.target && SidRoom.Of(door.target) == store.room, "E prompt at the street door leads into the arcade (" + (door ? door.Prompt : "none") + ")");
            if (door) game.Interact(door);
            yield return new WaitForSecondsRealtime(1.6f);
            Check(player.InInterior && SidRoom.Current == store.room, "entering puts you inside the arcade room");
            yield return Capture("10-arrive-follow-cam", 0.8f);

            var room = store.room.transform;
            Vector3 L(float x, float y, float z) => room.TransformPoint(new Vector3(x, y, z));
            CameraAt(L(0, 3.6f, 6.1f), L(0, 0.6f, -2.5f), 70); yield return Capture("11-room-from-door");
            CameraAt(L(-7.6f, 3.5f, 5.6f), L(1.5f, 0.6f, -2.5f), 66); yield return Capture("12-room-from-left-corner");
            CameraAt(L(7.6f, 3.5f, 5.6f), L(-1.5f, 0.6f, -2.5f), 66); yield return Capture("13-room-from-right-corner");
            CameraAt(L(1.4f, 2.2f, -3.4f), L(5.3f, 1.3f, -6.1f), 58); yield return Capture("14-prize-counter");
            CameraAt(L(-1.4f, 2.1f, -3.4f), L(-3.9f, 1.3f, -6.2f), 58); yield return Capture("15-claw-machines");
            CameraAt(L(0, 1.6f, 1.6f), L(-3.25f, 1.1f, -1.4f), 58); yield return Capture("16-island");
            CameraAt(L(-4.8f, 1.7f, 2.4f), L(-8.2f, 1.2f, -1.4f), 58); yield return Capture("17-wall-row");
            CameraAt(L(-6.2f, 2.0f, -3.9f), L(-5.9f, 1.0f, 2.0f), 62); yield return Capture("19-side-aisle");
            CameraAt(L(0, 3.1f, -5.6f), L(0, 0.8f, 5.0f), 72); yield return Capture("18-room-from-back");

            // ---- walking the aisles (the player's own controller and collision)
            SidCamera.I.mode = SidCamera.CamMode.Follow;
            var arrive = room.TransformPoint(new Vector3(0, 0.05f, 3.1f));
            void Inside(Vector3 at, float yaw) => game.PlaceAt(new SidSpawn { pos = at, yaw = yaw, room = store.room, interior = true });
            Inside(arrive, room.eulerAngles.y + 180);
            yield return null;
            bool ok = false;
            foreach (var wp in new[] { new Vector3(0, 0, -4.4f), new Vector3(5.85f, 0, -4.2f), new Vector3(5.85f, 0, 1.6f), new Vector3(-5.85f, 0, 1.6f), new Vector3(-5.85f, 0, -4.2f), new Vector3(0, 0, -4.4f), new Vector3(0, 0, 3f) })
            {
                var to = room.TransformPoint(wp);
                yield return Walk(player, to, 12f, r => ok = r);
                Check(ok, "walk to " + wp.ToString("F1") + " (aisle is clear)");
            }

            // ---- every machine: prompt, sit, Coming soon, Exit
            var machines = SidInteractable.All.Where(i => i && i.kind == SidKind.Arcade && SidRoom.Of(i.transform) == store.room).ToList();
            Check(machines.Count == 20, "20 arcade machines with stools (" + machines.Count + ")");
            int n = 0;
            foreach (var m in machines)
            {
                n++;
                var seat = m.seat; var back = -seat.forward;
                Inside(seat.position + back * 0.7f + Vector3.up * 0.05f, Quaternion.LookRotation(seat.forward).eulerAngles.y);
                yield return null; yield return null; yield return new WaitForSecondsRealtime(0.1f);
                bool target = player.Target == m;
                Check(target && PromptShows("Play · Arcade machine"), "machine " + n + ": E prompt shows near the stool (" + (player.Target ? player.Target.Prompt : "none") + ")");
                if (!target) continue;
                game.Interact(player.Target);                 // what E does
                yield return null; yield return new WaitForSecondsRealtime(0.3f);
                var screen = SidArcadeMachine.Current;
                bool seated = player.IsSeated && player.SeatedOn == m;
                Check(seated, "machine " + n + ": sits the player on the stool, facing the cabinet");
                Check(screen && game.Mode == SidGame.GameMode.Minigame && PromptShows("Coming soon"), "machine " + n + ": full-screen black 'Coming soon' is open");
                var exitBtn = screen ? screen.ExitButton : null;
                bool exitVisible = false;
                if (exitBtn)
                {
                    var rt = (RectTransform)exitBtn.transform; var corners = new Vector3[4]; rt.GetWorldCorners(corners);
                    var canvas = exitBtn.GetComponentInParent<Canvas>(); var cam = canvas && canvas.renderMode != RenderMode.ScreenSpaceOverlay ? canvas.worldCamera : null;
                    var a = RectTransformUtility.WorldToScreenPoint(cam, corners[0]); var b = RectTransformUtility.WorldToScreenPoint(cam, corners[2]);
                    exitVisible = exitBtn.isActiveAndEnabled && a.x >= 0 && a.y >= 0 && b.x <= Screen.width && b.y <= Screen.height && (b - a).x > 150;
                }
                Check(exitVisible, "machine " + n + ": the Exit button is on screen");
                if (n == 1)
                {
                    yield return Capture("20-coming-soon");
                    var cover = screen ? screen.transform : null;
                    var ui = FindObjectsByType<Image>(FindObjectsInactive.Exclude).FirstOrDefault(im => im.name == "Arcade machine screen");
                    if (ui) ui.gameObject.SetActive(false);
                    CameraAt(seat.position + back * 2.2f + Vector3.up * 1.7f - Vector3.Cross(Vector3.up, seat.forward) * 1.3f, seat.position + Vector3.up * 0.9f + seat.forward * 0.4f, 50);
                    yield return Capture("21-seated-at-machine");
                    if (ui) ui.gameObject.SetActive(true);
                    SidCamera.I.mode = SidCamera.CamMode.Follow;
                }
                // Exit (Esc on one machine, the button on the others)
                if (n == 3) SidWindows.Escape(); else if (screen) screen.TestExit();
                yield return null; yield return null; yield return new WaitForSecondsRealtime(0.2f);
                Check(!player.IsSeated && !SidArcadeMachine.IsOpen && game.Mode == SidGame.GameMode.Play && game.CanUseGameplayInput && !player.frozen,
                    "machine " + n + ": " + (n == 3 ? "Esc" : "Exit") + " closes the screen, stands up and gives the controls back");
                var stoodAt = player.transform.position;
                var away = Vector3.ProjectOnPlane(-seat.forward, Vector3.up).normalized;
                yield return Walk(player, stoodAt + away * 0.8f, 3f, r => ok = r);
                Check(ok && player.GetComponent<CharacterController>().enabled, "machine " + n + ": can walk away after standing up");
            }

            // ---- a machine somebody is already using
            if (machines.Count > 1)
            {
                var busy = machines[1]; busy.occupied = true;
                SidArcade.Use(busy);
                yield return null;
                Check(!player.IsSeated && !SidArcadeMachine.IsOpen, "a machine that is already taken doesn't seat you");
                busy.occupied = false;
            }

            // ---- out again
            var exit = SidInteractable.All.FirstOrDefault(i => i && i.kind == SidKind.Door && i.target == store.outside && SidRoom.Of(i.transform) == store.room);
            Check(exit, "the room has a door back to the street");
            if (exit) { game.Interact(exit); yield return new WaitForSecondsRealtime(1.6f); }
            Check(!player.InInterior && !SidRoom.Current && Vector3.Distance(player.transform.position, store.outside.position) < 1.5f, "leaving puts you back on First Street");
            Finish();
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
