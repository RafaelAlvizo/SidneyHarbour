using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace SidneyHarbor.Game
{
    /// <summary>Opt-in Star Theater check (-sidneyTheaterAudit &lt;dir&gt; -sidneyTheaterFile &lt;dir&gt;\programme.json
    /// -theaterFilms &lt;http address of a folder of test films&gt;) in the real game: the building on its lot and its neighbour,
    /// the door in, the fixed view with its pins, the gate, every seat, the close picture, the board and the snack bar; and the
    /// show: a film streamed from the web at the moment the clock says, sound, house lights and music, coming in late, a clock
    /// that is moved, the pause between films, a square film, a film that can't be opened, the programme switched off, the film
    /// that comes with the build, and nothing left running outside.  checks.txt and pictures go to the folder.</summary>
    public sealed class SidTheaterAudit : MonoBehaviour
    {
        readonly List<string> results = new List<string>();
        string folder, films, file;
        int failures, errors;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (Arg("-sidneyTheaterAudit") != null && !FindAnyObjectByType<SidTheaterAudit>()) new GameObject("Theater audit").AddComponent<SidTheaterAudit>();
        }
        static string Arg(string name) { var a = Environment.GetCommandLineArgs(); int i = Array.IndexOf(a, name); return i >= 0 && i + 1 < a.Length ? a[i + 1] : null; }

        void Awake()
        {
            folder = Arg("-sidneyTheaterAudit"); films = Arg("-theaterFilms") ?? "http://127.0.0.1:8791"; file = Arg("-sidneyTheaterFile");
            Directory.CreateDirectory(folder);
            Application.logMessageReceived += (message, stack, type) => { if (type == LogType.Error || type == LogType.Exception) { errors++; results.Add("ERROR " + message); } };
            StartCoroutine(Run());
        }
        void Check(bool ok, string name) { results.Add((ok ? "PASS " : "FAIL ") + name); if (!ok) failures++; Save(); }
        void Note(string text) { results.Add("NOTE " + text); Save(); }
        void Save() => File.WriteAllLines(Path.Combine(folder, "checks.txt"), results);
        void Finish()
        {
            Check(errors == 0, "no errors in the log (" + errors + ")");
            results.Add(failures == 0 ? "ALL PASS" : failures + " FAILED"); Save();
            Application.Quit(failures == 0 ? 0 : 1);
        }

        bool met;
        IEnumerator Until(Func<bool> what, float seconds)
        {
            float t = Time.realtimeSinceStartup; met = false;
            while (!(met = what()) && Time.realtimeSinceStartup - t < seconds) yield return null;
        }
        static WaitForSecondsRealtime Wait(float s) => new WaitForSecondsRealtime(s);

        Texture2D shot;
        IEnumerator Capture(string name, float delay = 0.3f)
        {
            yield return Wait(delay);
            yield return new WaitForEndOfFrame();
            if (shot) Destroy(shot);
            shot = ScreenCapture.CaptureScreenshotAsTexture();
            File.WriteAllBytes(Path.Combine(folder, name + ".png"), shot.EncodeToPNG());
        }

        static double Now => SidTheater.Clock;
        void Programme(double startedAt, double gap, bool enabled, params (string id, string title, string url, double seconds)[] list)
        {
            string N(double v) => v.ToString("0.###", CultureInfo.InvariantCulture);
            var vids = list.Select((v, i) => "\"" + v.id + "\":{\"title\":\"" + v.title + "\",\"url\":\"" + v.url + "\",\"seconds\":" + N(v.seconds) + ",\"order\":" + i + ",\"active\":true}");
            File.WriteAllText(file, "{\"enabled\":" + (enabled ? "true" : "false") + ",\"startedAt\":" + N(startedAt) + ",\"loop\":true,\"gap\":" + N(gap) + ",\"videos\":{" + string.Join(",", vids) + "}}");
        }
        IEnumerator Take()
        {
            int v = SidTheaterProgramme.Version;
            yield return Until(() => !SidTheaterProgramme.Busy, 5);
            SidTheaterProgramme.Request(true);
            yield return Until(() => SidTheaterProgramme.Version > v, 5);
            Check(met, "the programme was read again (" + SidTheaterProgramme.Films.Count + " films, " + SidTheaterProgramme.From + (SidTheaterProgramme.Problem == "" ? "" : ", " + SidTheaterProgramme.Problem) + ")");
        }
        double Off()
        {
            var s = SidTheaterProgramme.At(Now);
            return s.film == null ? 999 : SidTheater.I.FilmTime - s.at;
        }

        static void CameraAt(Vector3 pos, Vector3 look, float fov)
        {
            SidCamera.I.Shot(pos, look, fov);
            SidCamera.I.transform.position = pos; SidCamera.I.transform.LookAt(look); SidCamera.I.cam.fieldOfView = fov;
        }

        IEnumerator Run()
        {
            Programme(Now, 8, false);
            yield return Wait(5);
            SidGame.I.NewGame("Theater check", new SidLook());
            yield return Wait(6);
            var p = SidPlayer.I; var store = SidStore.Get(SidTheater.StoreId);
            SidWorld.I.clockRunning = false; SidSave.State.minutes = 14 * 60;
            Check(store && store.outside && store.room && store.label == SidTheater.VenueName && SidTheater.I, "The Star Theater is in the town with a street door and a hall");
            if (!store || !SidTheater.I) { Finish(); yield break; }
            var th = SidTheater.I;

            // ---------------------------------------------------- the street
            var all = FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            var kit = all.FirstOrDefault(t => t.name == "cozy_theater_0");
            Check(kit && Mathf.Abs(kit.position.x + 32.4f) < 0.1f && Mathf.Abs(kit.position.z - 15f) < 0.1f, "the building stands at the roundabout, north side (" + (kit ? kit.position.ToString("F1") : "missing") + ")");
            if (!kit) { Finish(); yield break; }
            Check(!all.Any(t => t && t.name.StartsWith("cozy_") && t != kit && t.parent && t.parent.name.IndexOf("building", StringComparison.OrdinalIgnoreCase) >= 0 && t.position.x > -43.5f && t.position.x < -21 && t.position.z > 9 && t.position.z < 35), "no other building is left on its lot");
            var realty = SidStore.Get("realestate");
            Check(realty && realty.outside && realty.room, "Harbour Homes Realty next door keeps its door and room");
            p.Teleport(store.outside.position, store.outside.eulerAngles.y + 180);
            yield return Wait(1.5f);
            Check(Mathf.Abs(p.transform.position.y - store.outside.position.y) < 0.4f && !p.Swimming, "you stand on the pavement before the steps");
            var b = kit.position; var f = kit.forward;
            CameraAt(b + f * 24 + Vector3.up * 6, b + Vector3.up * 5.2f, 48); yield return Capture("01-street-day", 1.2f);
            SidSave.State.minutes = 21.5f * 60; yield return Wait(2.5f);
            CameraAt(b + f * 24 + Vector3.up * 6, b + Vector3.up * 5.2f, 48); yield return Capture("02-street-night", 0.5f);
            SidSave.State.minutes = 14 * 60;
            SidCamera.I.mode = SidCamera.CamMode.Follow; yield return Wait(1.2f);
            yield return Capture("03-street-player");

            // up the steps on foot to the door
            var door = SidInteractable.All.FirstOrDefault(i => i && i.kind == SidKind.Door && i.interior && i.target && SidRoom.Of(i.target) == store.room);
            Check(door, "the street door");
            p.Click.GoUse(door);
            yield return Until(() => SidRoom.Current == store.room && p.InInterior, 14);
            Check(met, "clicking the door walks up the steps and goes in");
            if (!met) { SidGame.I.Interact(door); yield return Until(() => SidRoom.Current == store.room, 6); }
            yield return Wait(1);

            // ---------------------------------------------------- the hall
            var view = store.room.GetComponent<SidLocationView>();
            Check(view && SidLocationView.Active == view && view.exit, "the hall has its fixed view and a way out");
            yield return Until(() => th.State == SidTheater.Show.Idle, 4);
            Check(met && th.Dark == 0 && SidWeather.RoomDim == 1, "nothing on: the idle picture, house lights up");
            yield return Wait(3);
            var pins = SidLocationHud.I.Pins.pins;
            Note("pins: " + string.Join(", ", pins.Select(x => x.data.label + (x.visible ? "" : " (hidden)"))));
            Check(pins.Count == 4 && pins.All(x => x.visible) && pins.Count(x => x.data.label == "Take a Seat") == 2, "four pins: a seat pin on each side, the snack bar, the board");
            yield return Capture("04-hall-idle");
            var buttons = SidLocationHud.I.Actions;
            Check(buttons.Count == 2 && buttons.Count(x => x.button.gameObject.activeSelf) == 1 && SidLocationHud.I.ExitButton, "one corner button beside Exit (Watch the Screen)");

            // through the gate to the seats, on foot
            var seats = store.room.GetComponentsInChildren<SidInteractable>().Where(i => i.kind == SidKind.Theater && i.id == "seat").ToList();
            Check(seats.Count == 40, "forty seats (" + seats.Count + ")");
            var room = store.room.transform; float swing = 0; var shut = th.gates[0].localRotation;
            var far = seats.OrderBy(s => room.InverseTransformPoint(s.seat.position).z).ThenBy(s => Mathf.Abs(Mathf.Abs(room.InverseTransformPoint(s.seat.position).x) - 3.9f)).First();     // the middle of the front row
            p.Click.GoUse(far);
            yield return Until(() => { swing = Mathf.Max(swing, Quaternion.Angle(shut, th.gates[0].localRotation)); return p.IsSeated; }, 16);
            Check(met && p.SeatedOn == far, "clicking the middle seat of the front row walks there and sits down");
            Check(swing > 60, "the gate swung open on the way (" + swing.ToString("F0") + " degrees)");
            if (!p.IsSeated) p.SitOn(far);
            yield return Until(() => view.Closeness >= 1, 4);
            Check(met && SidLocationView.CloseUp, "sitting down brings the screen close");
            yield return Wait(0.3f);
            var cam = SidCamera.I.cam; var sb = th.screen.bounds;
            Vector3 lo = cam.WorldToViewportPoint(new Vector3(sb.min.x, sb.min.y, sb.center.z)), hi = cam.WorldToViewportPoint(new Vector3(sb.max.x, sb.max.y, sb.center.z));
            float w = Mathf.Abs(hi.x - lo.x), h = Mathf.Abs(hi.y - lo.y);
            Check(w > 0.75f && h > 0.75f && Mathf.Min(lo.x, hi.x) > 0 && Mathf.Max(lo.x, hi.x) < 1 && lo.y > 0 && hi.y < 1, "the whole screen is in the picture and fills most of it (" + (w * 100).ToString("F0") + "% x " + (h * 100).ToString("F0") + "%)");
            Check(!pins.Any(x => x.rt && x.rt.gameObject.activeInHierarchy), "the pins are put away in front of the screen");
            yield return Capture("05-screen-idle");

            // ---------------------------------------------------- a film from the web, already 12 s in
            string pattern = films + "/pattern.mp4";
            Programme(Now - 12000, 8, true, ("pattern", "Test Pattern", pattern, 40));
            yield return Take();
            float began = Time.realtimeSinceStartup;
            yield return Until(() => th.State == SidTheater.Show.Film, 15);
            Check(met, "a film from the web comes on (" + (Time.realtimeSinceStartup - began).ToString("F1") + " s after it was put on; " + th.State + " " + th.Fault + ")");
            yield return Until(() => Math.Abs(Off()) < 0.6 && th.FilmTime > 5, 8);
            Check(met, "coming in late shows the moment everyone else sees (" + th.FilmTime.ToString("F2") + " s, " + Off().ToString("F2") + " s off, " + th.Seeks + " seeks)");
            yield return Wait(2.6f);
            long f0 = th.Frame; yield return Wait(1); long f1 = th.Frame;
            Check(f1 - f0 > 18 && f1 - f0 < 45, "it runs at its own speed (" + (f1 - f0) + " frames in a second)");
            Check(th.Dark >= 0.99f && SidWeather.RoomDim < 0.4f, "the house lights went down");
            Check(th.Volume > 0.05f && SidAudio.I.ShowDuck > 0.95f, "its sound is up and the game's music gives way (" + th.Volume.ToString("F2") + ")");
            yield return Capture("06-film-close");
            var mid = shot.GetPixels(shot.width / 4, shot.height / 4, shot.width / 2, shot.height / 2);
            float spread = mid.Max(c => c.r) - mid.Min(c => c.r);
            Check(spread > 0.6f && mid.Count(c => c.g > 0.5f && c.r < 0.35f) > 500, "the film's own colours are on the screen (" + spread.ToString("F2") + ")");
            // nothing lies over the film while the mouse rests; the controls come back at once
            yield return Until(() => SidTheater.Watching, SidTheater.QuietAfter + 2); yield return Wait(0.8f);
            var pill = SidHUD.I.GetComponentsInChildren<Transform>(true).First(t => t.name == "Prompt");
            Check(SidTheater.Watching && !SidLocationHud.I.Dock.gameObject.activeSelf && !pill.gameObject.activeInHierarchy, "the mouse at rest: the buttons and the pill step aside for the film");
            yield return Capture("06-film-quiet", 0.1f);
            th.Stir(); yield return null; yield return null;
            Check(!SidTheater.Watching && SidLocationHud.I.Dock.gameObject.activeSelf && pill.gameObject.activeInHierarchy, "a move of the mouse brings them back at once");
            // the corner button: the whole hall, and back
            var hall = buttons.First(x => x.action.id == "theater_hall"); var watch = buttons.First(x => x.action.id == "theater_screen");
            Check(hall.button.gameObject.activeSelf && !watch.button.gameObject.activeSelf, "the corner button says See the Hall");
            hall.button.onClick.Invoke();
            yield return Until(() => view.Closeness <= 0, 4);
            Check(met && p.IsSeated, "See the Hall shows the hall while you stay seated");
            yield return Capture("07-hall-film", 0.8f);
            watch.button.onClick.Invoke(); yield return Until(() => view.Closeness >= 1, 4);
            Check(met, "Watch the Screen goes back");

            // the clock moved 7 s: everyone follows
            Programme(Now - 5000, 8, true, ("pattern", "Test Pattern", pattern, 40));
            yield return Take();
            yield return Until(() => Math.Abs(Off()) < 0.6 && th.State == SidTheater.Show.Film, 10);
            Check(met, "when the show time moves, the film moves with it (" + Off().ToString("F2") + " s off)");
            float worst = 0; for (int i = 0; i < 8; i++) { yield return Wait(0.5f); worst = Mathf.Max(worst, (float)Math.Abs(Off())); }
            Check(worst < 0.7f, "and stays in step (worst " + worst.ToString("F2") + " s over 4 s)");

            // ---------------------------------------------------- the end of a film, the pause, the next one (4:3, silent)
            Programme(Now - 35000, 5, true, ("pattern", "Test Pattern", pattern, 40), ("square", "A Square One", films + "/square_silent.mp4", 14));
            yield return Take();
            yield return Until(() => SidTheaterProgramme.At(Now).film == null && th.State != SidTheater.Show.Film, 12);
            yield return Wait(1.6f);
            Check(met && th.OnScreen == null && th.Dark < 0.6f, "between films: the idle picture, the lights coming up");
            yield return Capture("08-between", 0.1f);
            yield return Until(() => th.State == SidTheater.Show.Film && th.OnScreen != null && th.OnScreen.id == "square", 12);
            Check(met && Math.Abs(Off()) < 0.9, "the next film starts on time (" + Off().ToString("F2") + " s off)");
            yield return Capture("09-square-film", 2.5f);

            // ---------------------------------------------------- a film that can't be opened, then a good one
            Programme(Now - 2000, 8, true, ("lost", "A Lost Film", films + "/nowhere.mp4", 60));
            yield return Take();
            yield return Until(() => th.State == SidTheater.Show.Error, 25);
            Check(met && th.OnScreen == null, "a film that can't be opened leaves the idle picture up (" + th.Fault + ")");
            Programme(Now - 3000, 8, true, ("welcome", "Welcome to the Star Theater", "bundled:welcome.mp4", 30));
            yield return Take();
            yield return Until(() => th.State == SidTheater.Show.Film, 10);
            yield return Until(() => th.State == SidTheater.Show.Film && Math.Abs(Off()) < 0.6, 6);
            Check(met, "the film that comes with the build plays, straight after (" + Off().ToString("F2") + " s off)");
            yield return Capture("10-welcome", 2.5f);

            // the address rules
            int before = SidTheaterProgramme.Films.Count;
            Check(!SidTheaterProgramme.Allowed("http://example.com/a.mp4", false) && !SidTheaterProgramme.Allowed("file:///c:/a.mp4", false) && !SidTheaterProgramme.Allowed("http://127.0.0.1/a.mp4", false)
                && !SidTheaterProgramme.Allowed("bundled:../a.mp4", false) && SidTheaterProgramme.Allowed("https://example.com/a.mp4", false) && SidTheaterProgramme.Allowed("bundled:welcome.mp4", false), "only https addresses and the build's own files are opened");

            // ---------------------------------------------------- standing up, the seats, the board, the snack bar
            p.Stand(); yield return Until(() => view.Closeness <= 0, 4);
            Check(met && !p.IsSeated && Mathf.Abs(p.transform.position.y - room.position.y) < 0.3f, "standing up shows the hall again, on the floor");
            Programme(Now, 8, false); yield return Take();
            yield return Until(() => th.Dark <= 0 && th.State == SidTheater.Show.Idle, 6);
            Check(met && SidWeather.RoomDim > 0.99f && SidAudio.I.ShowDuck < 0.01f, "switched off: the idle picture, lights up, music back");
            int bad = 0; var badNames = "";
            foreach (var s in seats)
            {
                SidTheater.Use(s); yield return null;
                var l = room.InverseTransformPoint(p.transform.position); var sl = room.InverseTransformPoint(s.seat.position);
                bool ok = p.SeatedOn == s && Vector2.Distance(new Vector2(l.x, l.z), new Vector2(sl.x, sl.z)) < 0.4f && Vector3.Dot(p.transform.forward, -room.forward) > 0.99f;
                p.Stand(); yield return null;
                if (!ok || p.IsSeated) { bad++; badNames += " " + sl.ToString("F1"); }
            }
            Check(bad == 0, "all forty seats can be sat on, facing the screen, and left again" + badNames);
            yield return Wait(0.5f);          // (on foot from the last seat: a teleport would leave the room)
            foreach (var id in new[] { "snacks", "board" })
            {
                var it = store.room.GetComponentsInChildren<SidInteractable>().First(i => i.kind == SidKind.Theater && i.id == id);
                p.Click.GoUse(it); yield return Until(() => id == "board" ? SidWindows.HasOpen : !p.Click.Active, 16);
                Check(met && Vector3.ProjectOnPlane(p.transform.position - it.transform.position, Vector3.up).magnitude < 2f, (id == "board" ? "the board opens the programme" : "the snack bar is walked up to and answers"));
                yield return Capture("11-" + id, 0.6f);
                if (SidWindows.HasOpen) SidWindows.CloseTop();
                yield return Wait(0.5f);
            }

            // ---------------------------------------------------- out, with a film running
            Programme(Now - 4000, 8, true, ("pattern", "Test Pattern", pattern, 40)); yield return Take();
            yield return Until(() => th.State == SidTheater.Show.Film, 10);
            Check(SidLocationView.Leave(), "Exit");
            yield return Until(() => !SidRoom.Current && !p.InInterior, 8);
            Check(met && Vector3.Distance(p.transform.position, store.outside.position) < 2, "back out on Beacon Avenue");
            yield return Wait(0.5f);
            Check(th.State == SidTheater.Show.Dark && !th.GetComponent<UnityEngine.Video.VideoPlayer>() && SidWeather.RoomDim == 1 && SidAudio.I.ShowDuck == 0 && th.Volume == 0, "outside nothing runs on: no film, no dimming, the music back");
            yield return Capture("12-outside", 1f);
            Finish();
        }
    }
}
