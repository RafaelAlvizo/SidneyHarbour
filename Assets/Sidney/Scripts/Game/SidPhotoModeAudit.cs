using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEngine;
using UnityEngine.UI;

namespace SidneyHarbor.Game
{
    /// <summary>Opt-in photo mode check (-sidneyPhotoAudit [dir]) in the real player.  It opens photo mode the ways a
    /// player can (K's path, the pause menu, the phone's Actions), checks that the HUD steps aside, that the player stands
    /// still while the photo camera moves, looks, zooms, tilts, collides and stays within range, that a photo is the game
    /// view without any interface (compared with a screen grab of the same frame), that photos are saved as separate PNGs
    /// named SidneyHarbour_yyyy-MM-dd_NNN.png without ever replacing a file (even three taken in one frame), that each
    /// saved file opens again at full size, that the card and a notification give the exact folder, that a folder that
    /// can't be written gives a clear error (and falls back on the backup folder when allowed), that a window opening over
    /// photo mode closes it cleanly, that driving blocks it, and that leaving puts the camera, the view (first or third
    /// person), the HUD, the cursor and the controls back exactly as they were.  checks.txt, metrics.txt, screen grabs of
    /// the interface (*.png) and the photos (Photos/, Backup/) go to the folder given (default LocalToolData/PhotoAudit).</summary>
    public sealed class SidPhotoModeAudit : MonoBehaviour
    {
        readonly List<string> results = new List<string>(), metrics = new List<string>();
        readonly List<SidPhotoMode.Result> photos = new List<SidPhotoMode.Result>();
        string folder, photoDir, backupDir;
        int failures, errors;
        static readonly CultureInfo Ci = CultureInfo.InvariantCulture;
        static readonly int Mask = ~(1 << 4) & ~(1 << 2) & ~(1 << 8);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (Environment.GetCommandLineArgs().Contains("-sidneyPhotoAudit") && !FindAnyObjectByType<SidPhotoModeAudit>())
                new GameObject("Photo mode audit").AddComponent<SidPhotoModeAudit>();
        }

        void Awake()
        {
            var args = Environment.GetCommandLineArgs();
            int i = Array.IndexOf(args, "-sidneyPhotoAudit");
            folder = i >= 0 && i + 1 < args.Length && !args[i + 1].StartsWith("-") ? args[i + 1]
                : Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "..", "LocalToolData", "PhotoAudit"));
            folder = Path.GetFullPath(folder);
            photoDir = Path.Combine(folder, "Photos"); backupDir = Path.Combine(folder, "Backup");
            Directory.CreateDirectory(folder);
            foreach (var d in new[] { photoDir, backupDir }) if (Directory.Exists(d)) Directory.Delete(d, true);
            SidPhotoMode.FolderOverride = photoDir; SidPhotoMode.BackupOverride = backupDir;
            SidPhotoMode.Finished += r => photos.Add(r);
            Application.logMessageReceived += (message, stack, type) => { if (type == LogType.Error || type == LogType.Exception) { errors++; results.Add("ERROR " + message); } };
            StartCoroutine(Run());
        }

        void Check(bool ok, string name) { results.Add((ok ? "PASS " : "FAIL ") + name); if (!ok) failures++; Flush(); }
        void Metric(string line) { metrics.Add(line); Flush(); }
        void Flush() { File.WriteAllLines(Path.Combine(folder, "checks.txt"), results); File.WriteAllLines(Path.Combine(folder, "metrics.txt"), metrics); }
        static string F(float v, string f = "0.000") => v.ToString(f, Ci);
        static IEnumerator Frames(int n) { for (int k = 0; k < n; k++) yield return null; }
        static Transform Ui => SidUI.RootRT ? SidUI.RootRT.Find("Photo mode") : null;
        static Button FindButton(string name) => SidUI.RootRT.GetComponentsInChildren<Button>(false).FirstOrDefault(b => b.name == name);
        static string UiText(string name) { var t = Ui ? Ui.GetComponentsInChildren<Text>(true).FirstOrDefault(x => x.name == name) : null; return t ? t.text : null; }
        static bool HudShown => SidHUD.I && SidHUD.I.transform.Find("Clock") && SidHUD.I.transform.Find("Clock").gameObject.activeSelf;
        static bool ToastSays(string part) => SidHUD.I && SidHUD.I.GetComponentsInChildren<Text>(false).Any(t => t.text.Contains(part));
        static string Stem => SidPhotoMode.FilePrefix + DateTime.Now.ToString("yyyy-MM-dd", Ci) + "_";

        IEnumerator Run()
        {
            yield return new WaitForSecondsRealtime(5);
            SidGame.I.NewGame("Photo check", new SidLook());
            yield return new WaitForSecondsRealtime(7);
            var g = SidGame.I; var cam = SidCamera.I; var pl = SidPlayer.I;
            if (SidWindows.HasOpen) SidWindows.CloseAll();
            float until = Time.unscaledTime + 10;
            while (g.Mode != SidGame.GameMode.Play && Time.unscaledTime < until) yield return null;
            Check(g.Mode == SidGame.GameMode.Play, "the game is in play");
            SidWorld.I.clockRunning = false; SidSave.State.minutes = 16.5f * 60;
            cam.yaw = pl.transform.eulerAngles.y + 150; cam.pitch = 10; cam.distance = 4.2f; cam.Snap();
            yield return new WaitForSecondsRealtime(1.5f);

            // photos already taken today must survive: three files that look like ours
            Directory.CreateDirectory(photoDir);
            var sentinels = new Dictionary<string, byte[]>();
            for (int k = 1; k <= 3; k++)
            {
                var p = Path.Combine(photoDir, Stem + k.ToString("000", Ci) + ".png"); var bytes = System.Text.Encoding.ASCII.GetBytes("an earlier photo " + k);
                File.WriteAllBytes(p, bytes); sentinels[p] = bytes;
            }
            Metric("photo folder " + SidPhotoMode.Folder + " (default for players: " + (SidPhotoMode.PicturesFolder ?? "none") + ", backup " + SidPhotoMode.BackupFolder + ")");
            Check(string.Equals(SidPhotoMode.Folder, photoDir, StringComparison.OrdinalIgnoreCase), "photos go to the folder chosen for the test");
            Check(SidPhotoMode.PicturesFolder != null && SidPhotoMode.PicturesFolder.EndsWith("Sidney Harbour"), "players' photos go to Pictures\\Sidney Harbour (" + SidPhotoMode.PicturesFolder + ")");

            // ---- the play view before
            Vector3 camPos0 = cam.transform.position; Quaternion camRot0 = cam.transform.rotation; float fov0 = cam.cam.fieldOfView;
            float yaw0 = cam.yaw, pitch0 = cam.pitch, dist0 = cam.distance; bool fp0 = cam.firstPerson;
            Check(Cursor.lockState == CursorLockMode.Locked && HudShown, "in play: cursor locked, HUD shown");
            yield return Grab("1-play-before");

            // ---- in (K's path)
            Check(SidPhotoMode.Enter(), "K opens photo mode");
            yield return Frames(3);
            Check(g.Mode == SidGame.GameMode.Photo && cam.mode == SidCamera.CamMode.Photo && SidPhotoMode.Active, "photo mode: its own game mode and camera");
            Check(!HudShown, "the HUD steps aside");
            Check(Cursor.lockState == CursorLockMode.None && Cursor.visible, "the cursor is free for the photo buttons");
            Check(Ui && FindButton("Button Take photo") && FindButton("Button Leave photo mode") && FindButton("Button Photos folder"), "the photo bar: Take photo, Leave, Photos folder");
            var help = Ui ? Ui.Find("Photo help") : null;
            Check(help && help.GetComponentsInChildren<Text>().Any(t => t.text.Contains("Strike a pose")) && help.GetComponentsInChildren<Text>().Any(t => t.text.Contains("Take the photo")), "the help card lists the photo controls (from the controls table)");
            Check(Vector3.Distance(cam.transform.position, camPos0) < 0.05f && Quaternion.Angle(cam.transform.rotation, camRot0) < 0.5f, "the photo camera starts from the play view");
            yield return Grab("2-photo-mode");

            // ---- the camera moves, the player doesn't
            var feet = pl.transform.position; var c0 = cam.transform.position;
            SidPlayer.TestInput = Vector3.forward;        // (would walk us forward if play input were live)
            SidPhotoMode.TestMove = new Vector3(0, 0, -1); SidPhotoMode.TestSpeed = 3;
            yield return new WaitForSecondsRealtime(0.7f);
            SidPhotoMode.TestMove = new Vector3(0, 1, 0);
            yield return new WaitForSecondsRealtime(0.4f);
            SidPhotoMode.TestMove = Vector3.zero; SidPlayer.TestInput = Vector3.zero;
            yield return null;
            float moved = Vector3.Distance(cam.transform.position, c0), stood = Vector3.Distance(pl.transform.position, feet);
            Metric("camera moved " + F(moved, "0.00") + " m (rose " + F(cam.transform.position.y - c0.y, "0.00") + " m), player moved " + F(stood, "0.000") + " m");
            Check(moved > 1.2f && cam.transform.position.y > c0.y + 0.4f, "W A S D / Q E move the photo camera");
            Check(stood < 0.05f, "the player stands still in photo mode");
            float yawA = cam.transform.eulerAngles.y;
            SidPhotoMode.TestLook = new Vector2(25, -6); yield return null; SidPhotoMode.TestLook = Vector2.zero; yield return null;
            Check(Mathf.Abs(Mathf.DeltaAngle(yawA, cam.transform.eulerAngles.y) - 25) < 0.5f, "dragging the mouse turns the camera");
            float lensA = cam.cam.fieldOfView;
            SidPhotoMode.TestZoom = 2; yield return Frames(8); SidPhotoMode.TestZoom = 0; yield return null;
            Check(cam.cam.fieldOfView < lensA - 10 && cam.cam.fieldOfView >= SidPhotoMode.MinFov, "the wheel zooms in (lens " + F(lensA, "0") + "° -> " + F(cam.cam.fieldOfView, "0") + "°)");
            SidPhotoMode.TestZoom = -5; yield return Frames(30); SidPhotoMode.TestZoom = 0; yield return null;
            Check(Mathf.Abs(cam.cam.fieldOfView - SidPhotoMode.MaxFov) < 0.01f, "and out, no wider than " + SidPhotoMode.MaxFov + "°");
            SidPhotoMode.TestTilt = 2; yield return Frames(6); SidPhotoMode.TestTilt = 0; yield return null;
            float roll = Mathf.DeltaAngle(0, cam.transform.eulerAngles.z);
            Check(Mathf.Abs(roll - SidPhotoMode.Tilt) < 0.5f && roll > 8, "Z / X tilt the camera (" + F(roll, "0.0") + "°)");
            SidPhotoMode.TestTilt = 20; yield return Frames(5); SidPhotoMode.TestTilt = 0; yield return null;
            Check(Mathf.Abs(SidPhotoMode.Tilt - SidPhotoMode.MaxTilt) < 0.01f, "tilt stops at " + SidPhotoMode.MaxTilt + "°");
            SidPhotoMode.I.ResetView(); yield return Frames(2);
            Check(Vector3.Distance(cam.transform.position, camPos0) < 0.05f && Mathf.Abs(Mathf.DeltaAngle(0, cam.transform.eulerAngles.z)) < 0.1f, "R puts the camera back where it started");

            // ---- range and collisions: fly hard in every direction
            float worstRange = 0; bool clipped = false;
            foreach (var dir in new[] { Vector3.forward, Vector3.right, Vector3.back, Vector3.left, Vector3.up, Vector3.down })
            {
                SidPhotoMode.I.ResetView(); yield return null;
                SidPhotoMode.TestMove = dir; SidPhotoMode.TestSpeed = 40;
                for (float t = 0; t < 1.6f; t += Time.unscaledDeltaTime)
                {
                    yield return null;
                    var p = cam.transform.position;
                    worstRange = Mathf.Max(worstRange, Vector3.Distance(p, pl.transform.position + Vector3.up * 1.2f));
                    if (Physics.CheckSphere(p, 0.12f, Mask, QueryTriggerInteraction.Ignore)) clipped = true;
                }
                SidPhotoMode.TestMove = Vector3.zero; SidPhotoMode.TestSpeed = 0;
            }
            Metric("furthest the photo camera got from the player: " + F(worstRange, "0.00") + " m (limit " + SidPhotoMode.MaxRange + ")");
            Check(worstRange <= SidPhotoMode.MaxRange + 0.05f, "the photo camera stays within " + SidPhotoMode.MaxRange + " m of the player");
            Check(!clipped, "the photo camera never ends up inside walls, roofs or the ground");
            SidPhotoMode.I.ResetView(); yield return Frames(2);

            // ---- a pose
            pl.PlayEmote(3); yield return new WaitForSecondsRealtime(0.6f);
            Check(pl.body && pl.body.Dancing, "1 – 8 strike a pose in photo mode (dance)");

            // ---- clean pictures: the photo against a screen grab of the very same frame
            SidPhotoMode.I.SetGrid(true); yield return Frames(2);
            Check(Ui && Ui.Find("Thirds grid") && Ui.Find("Thirds grid").gameObject.activeSelf, "G shows the thirds grid");
            yield return Grab("3-photo-mode-grid");
            yield return new WaitForEndOfFrame();
            var screen = ScreenCapture.CaptureScreenshotAsTexture();
            var photo = SidPhotoMode.RenderPhoto();
            if (screen && photo && screen.width == photo.width && screen.height == photo.height)
            {
                float mid = Diff(screen, photo, new Rect(0.40f, 0.42f, 0.2f, 0.12f)), mid2 = Diff(screen, photo, new Rect(0.70f, 0.45f, 0.08f, 0.12f));
                float barD = Diff(screen, photo, new Rect(0.32f, 0.04f, 0.36f, 0.06f)), helpD = Diff(screen, photo, new Rect(0.03f, 0.75f, 0.18f, 0.18f));
                Metric("photo vs screen (same frame), mean difference: open picture " + F(mid) + " / " + F(mid2) + ", photo bar " + F(barD) + ", help card " + F(helpD));
                Check(mid < 0.03f && mid2 < 0.03f, "the photo is the game view (it matches the screen where no panel covers it)");
                Check(barD > 0.06f && helpD > 0.06f, "and leaves out the panels drawn over it (photo bar, help card)");
                File.WriteAllBytes(Path.Combine(folder, "4-same-frame-screen.png"), screen.EncodeToPNG());
                File.WriteAllBytes(Path.Combine(folder, "4-same-frame-photo.png"), photo.EncodeToPNG());
            }
            else Check(false, "screen grab and photo of the same frame (" + (screen ? screen.width + "x" + screen.height : "none") + " / " + (photo ? photo.width + "x" + photo.height : "none") + ")");
            if (screen) Destroy(screen); if (photo) Destroy(photo);
            SidPhotoMode.I.SetGrid(false);
            pl.PlayEmote(3);

            // ---- three photos, one after another
            for (int k = 0; k < 3; k++)
            {
                SidPhotoMode.TestLook = new Vector2(-12, 0); yield return null; SidPhotoMode.TestLook = Vector2.zero;
                int before = photos.Count;
                SidPhotoMode.Snap();
                yield return WaitPhotos(before + 1);
                yield return new WaitForSecondsRealtime(0.4f);
            }
            var first = photos.Take(3).ToList();
            Check(first.Count == 3 && first.All(r => r.ok), "three photos saved (" + string.Join(", ", first.Select(r => r.ok ? r.FileName : "FAILED " + r.message)) + ")");
            CheckFiles(first, 4, "one after another");
            yield return Grab("5-photo-saved-card");
            var last = first.LastOrDefault();
            if (last != null && last.ok)
            {
                Check(UiText("Result title") == "Photo saved" && UiText("Result file") == last.FileName && (UiText("Result folder") ?? "").Contains(photoDir),
                    "the card confirms it: \"" + UiText("Result title") + "\", " + UiText("Result file") + ", " + (UiText("Result folder") ?? "").Replace("\n", " "));
                yield return WaitToast(() => ToastSays(last.FileName) && ToastSays(SidPhotoMode.ShortFolder(photoDir)), 10);
                Check(sawToast, "a notification gives the file name and the folder (" + SidPhotoMode.ShortFolder(photoDir) + ")");
                Check(string.Equals(last.folder, photoDir, StringComparison.OrdinalIgnoreCase), "the folder shown is the one the file is in");
            }
            foreach (var s in sentinels) Check(File.Exists(s.Key) && File.ReadAllBytes(s.Key).SequenceEqual(s.Value), "the earlier " + Path.GetFileName(s.Key) + " is untouched");

            // ---- three in the same frame: still three files
            {
                int before = photos.Count;
                SidPhotoMode.Snap(); SidPhotoMode.Snap(); SidPhotoMode.Snap();
                yield return WaitPhotos(before + 3);
                var burst = photos.Skip(before).ToList();
                Check(burst.Count == 3 && burst.All(r => r.ok), "three photos taken in one frame are all saved (" + string.Join(", ", burst.Select(r => r.FileName)) + ")");
                CheckFiles(burst, 7, "taken in one frame");
            }
            yield return new WaitForSecondsRealtime(0.5f);

            // ---- a folder that can't be used
            var blocker = Path.Combine(folder, "not-a-folder.txt"); File.WriteAllText(blocker, "a file where the photo folder should be");
            var bad = Path.Combine(blocker, "Photos");
            SidPhotoMode.FolderOverride = bad; SidPhotoMode.AllowBackup = false;
            {
                int before = photos.Count;
                SidPhotoMode.Snap();
                yield return WaitPhotos(before + 1);
                var r = photos.Skip(before).FirstOrDefault();
                Check(r != null && !r.ok && !string.IsNullOrEmpty(r.message) && r.message.Contains(bad) && r.message.Contains("is a file, not a folder"), "a folder that can't be written gives an error naming it: " + (r != null ? r.message : "none"));
                yield return new WaitForSecondsRealtime(0.3f);
                Check(UiText("Result title") == "Couldn't save the photo" && (UiText("Result file") ?? "").Contains(bad), "the card says the photo wasn't saved, and why");
                yield return WaitToast(() => ToastSays("Couldn't save the photo"), 10);
                Check(sawToast, "and so does a notification");
                Check(!Directory.Exists(backupDir) || Directory.GetFiles(backupDir).Length == 0, "nothing was written anywhere else");
                yield return Grab("6-photo-error-card");
            }
            SidPhotoMode.FolderOverride = folder + Path.DirectorySeparatorChar + "bad|name<>";      // (Path.Combine itself refuses it)
            {
                int before = photos.Count;
                SidPhotoMode.Snap();
                yield return WaitPhotos(before + 1);
                var r = photos.Skip(before).FirstOrDefault();
                Check(r != null && !r.ok, "a folder name Windows can't use gives an error too: " + (r != null ? r.message : "none"));
            }
            SidPhotoMode.FolderOverride = bad; SidPhotoMode.AllowBackup = true;
            {
                int before = photos.Count;
                SidPhotoMode.Snap();
                yield return WaitPhotos(before + 1);
                var r = photos.Skip(before).FirstOrDefault();
                Check(r != null && r.ok && string.Equals(r.folder, backupDir, StringComparison.OrdinalIgnoreCase) && r.backupReason != null && File.Exists(r.path),
                    "with the backup allowed, the photo goes to the backup folder and says why (" + (r != null ? r.path + " · " + r.backupReason : "none") + ")");
                yield return new WaitForSecondsRealtime(0.3f);
                Check((UiText("Result title") ?? "").Contains("backup"), "the card says it went to the backup folder");
                yield return Grab("7-photo-backup-card");
            }
            SidPhotoMode.FolderOverride = photoDir;

            // ---- the panels hide (H) and come back
            SidPhotoMode.I.SetPanelsHidden(true); yield return Frames(2);
            Check(Ui && !Ui.Find("Photo help").gameObject.activeSelf && !Ui.Find("Photo bar").gameObject.activeSelf && Ui.Find("Show panels chip").gameObject.activeSelf, "H hides the photo panels, leaving a reminder to bring them back");
            yield return Grab("8-panels-hidden");
            SidPhotoMode.I.SetPanelsHidden(false); yield return Frames(2);

            // ---- out (Esc): everything as it was
            SidPhotoMode.TestMove = new Vector3(1, 0, 1); SidPhotoMode.TestSpeed = 3; yield return new WaitForSecondsRealtime(0.5f); SidPhotoMode.TestMove = Vector3.zero;
            SidWindows.Escape();
            yield return Frames(3);
            Check(!SidPhotoMode.Active && g.Mode == SidGame.GameMode.Play && cam.mode == SidCamera.CamMode.Follow, "Esc leaves photo mode, back to play");
            Check(!Ui, "the photo panels are gone");
            Check(HudShown && Cursor.lockState == CursorLockMode.Locked, "the HUD is back and the cursor locked for play");
            float back = Vector3.Distance(cam.transform.position, camPos0), turn = Quaternion.Angle(cam.transform.rotation, camRot0);
            Metric("after leaving: camera " + F(back, "0.000") + " m and " + F(turn, "0.00") + "° from where it was, lens " + F(cam.cam.fieldOfView, "0.0") + "° (was " + F(fov0, "0.0") + "°)");
            Check(back < 0.15f && turn < 1.5f && Mathf.Abs(cam.cam.fieldOfView - fov0) < 1f, "the play camera is back where it was");
            Check(cam.yaw == yaw0 && cam.pitch == pitch0 && cam.distance == dist0 && cam.firstPerson == fp0, "the orbit (turn, height, zoom, view) is unchanged");
            int savedHere = photos.Count(r => r.ok);
            yield return WaitToast(() => ToastSays(savedHere + " photos saved in " + photoDir + " and " + backupDir), 12);
            Check(sawToast, "leaving says how many photos were saved and in which folders");
            yield return Grab("9-play-after");
            feet = pl.transform.position; SidPlayer.TestInput = Vector3.forward;
            yield return new WaitForSecondsRealtime(0.8f);
            SidPlayer.TestInput = Vector3.zero;
            Check(Vector3.Distance(pl.transform.position, feet) > 0.5f, "walking works again (" + F(Vector3.Distance(pl.transform.position, feet), "0.00") + " m)");
            yield return new WaitForSecondsRealtime(0.8f);

            // ---- first person: the photo steps out of your head, and you are back in it after
            cam.SetFirstPerson(true); yield return new WaitForSecondsRealtime(1.2f);
            var eye = cam.transform.position;
            Check(SidPhotoMode.Enter(), "photo mode opens from first person");
            yield return Frames(3);
            bool bodyShown = pl.body && pl.body.GetComponentsInChildren<Renderer>().Any(r => r.enabled && r.shadowCastingMode != UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly);
            Check(Vector3.Distance(cam.transform.position, eye) > 0.8f && bodyShown, "the photo camera steps back out of your head and shows you (" + F(Vector3.Distance(cam.transform.position, eye), "0.00") + " m)");
            yield return Grab("10-from-first-person");
            SidPhotoMode.Toggle();           // K
            yield return new WaitForSecondsRealtime(0.5f);
            bool bodyHidden = pl.body && pl.body.GetComponentsInChildren<Renderer>().Where(r => r.enabled).All(r => r.shadowCastingMode == UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly || r.shadowCastingMode == UnityEngine.Rendering.ShadowCastingMode.Off);
            Check(!SidPhotoMode.Active && cam.firstPerson && cam.FirstPersonActive && bodyHidden && Vector3.Distance(cam.transform.position, eye) < 0.2f, "K leaves photo mode, back in first person");
            cam.SetFirstPerson(false); yield return new WaitForSecondsRealtime(1f);

            // ---- the other ways in: the pause menu and the phone, and the controls list
            SidMenu.ShowPause(); yield return Frames(2);
            var pauseButton = FindButton("Button Photo mode · K");
            Check(pauseButton, "the pause menu has Photo mode");
            if (pauseButton) { pauseButton.onClick.Invoke(); yield return Frames(3); }
            Check(SidPhotoMode.Active && g.Mode == SidGame.GameMode.Photo && !SidMenu.PauseOpen && Time.timeScale == 1, "and it opens photo mode (pause menu closed, time running)");
            SidPhotoMode.Exit(); yield return Frames(3);
            SidPhone.Open("actions"); yield return Frames(3);
            var phoneButton = FindButton("Button Photo mode  ·  K");
            Check(phoneButton, "the phone's Actions has Photo mode");
            if (phoneButton) { phoneButton.onClick.Invoke(); yield return Frames(3); }
            Check(SidPhotoMode.Active && !SidPhone.IsOpen, "and it opens photo mode");
            // a window opening over photo mode (an invitation, a message) closes it quietly
            SidWindows.Controls(); yield return Frames(3);
            Check(!SidPhotoMode.Active && cam.mode == SidCamera.CamMode.Follow && !Ui, "a window opening over photo mode closes it and gives the camera back");
            var controls = SidUI.RootRT.GetComponentsInChildren<Image>(false).FirstOrDefault(x => x.name == SidControls.Photo);
            Check(controls, "Esc → Controls lists the photo mode keys");
            yield return Grab("11-controls");
            SidWindows.CloseAll(); yield return Frames(3);
            Check(g.Mode == SidGame.GameMode.Play && HudShown, "closing it returns to play");

            // ---- not while driving
            var housing = SidHousing.I;
            var plot = housing ? housing.NearestFreePlot(pl.transform.position) : null;
            if (plot != null && housing.TestClaim(plot.id, ""))
            {
                until = Time.unscaledTime + 20;
                while (!(SidVehicle.Available && !SidVehiclePlacement.Waiting(SidVehicle.Player.transform)) && Time.unscaledTime < until) yield return null;
                var car = SidVehicle.Player;
                if (SidVehicle.Available)
                {
                    car.Enter(); yield return new WaitForSecondsRealtime(1);
                    car.TestDrive(1, 0, 3); yield return new WaitForSecondsRealtime(2);
                    Check(Mathf.Abs(car.Speed) > 1.5f && !SidPhotoMode.Enter() && !SidPhotoMode.Active, "photo mode waits while the car is moving (" + F(car.Speed, "0.0") + " m/s)");
                    car.TestDrive(-1, 0, 1.5f);
                    until = Time.unscaledTime + 6; while (Mathf.Abs(car.Speed) > 0.2f && Time.unscaledTime < until) yield return null;
                    car.TestDrive(0, 0, 0); yield return new WaitForSecondsRealtime(0.5f);
                    Check(SidPhotoMode.Enter(), "and opens once it has stopped");
                    yield return Frames(3);
                    int before = photos.Count; SidPhotoMode.Snap(); yield return WaitPhotos(before + 1);
                    Check(photos.Count > before && photos.Last().ok, "a photo from the driver's seat saves too");
                    SidPhotoMode.Exit(); yield return Frames(3);
                    Check(SidVehicle.Driving == car && g.Mode == SidGame.GameMode.Play, "still at the wheel after photo mode");
                    car.Exit(); yield return null;
                }
                else Metric("no car came to the new home: driving checks skipped");
            }
            else Metric("no free lot to claim: driving checks skipped");

            // ---- every saved photo opens again
            var all = Directory.GetFiles(photoDir, "*.png").Concat(Directory.Exists(backupDir) ? Directory.GetFiles(backupDir, "*.png") : new string[0]).Where(p => !sentinels.ContainsKey(p)).ToList();
            int opened = 0;
            foreach (var p in all) { var t = new Texture2D(2, 2); if (t.LoadImage(File.ReadAllBytes(p)) && t.width == Screen.width && t.height == Screen.height) opened++; Destroy(t); }
            Metric("photos on disk: " + all.Count + " (" + string.Join(", ", all.Select(Path.GetFileName)) + ")");
            Check(all.Count == photos.Count(r => r.ok) && opened == all.Count, "every saved photo is a PNG that opens at " + Screen.width + "x" + Screen.height + " (" + opened + " of " + all.Count + ")");
            Done();
        }

        bool sawToast;
        /// <summary>Notifications queue when three are already up: give one a moment to come on screen.</summary>
        IEnumerator WaitToast(Func<bool> seen, float seconds)
        {
            float until = Time.unscaledTime + seconds;
            while (!(sawToast = seen()) && Time.unscaledTime < until) yield return null;
        }

        IEnumerator WaitPhotos(int count)
        {
            float until = Time.unscaledTime + 15;
            while (photos.Count < count && Time.unscaledTime < until) yield return null;
        }

        /// <summary>Saved, named SidneyHarbour_yyyy-MM-dd_NNN.png from <paramref name="firstNumber"/> on, all different,
        /// and each a full-size PNG of the town (not a blank frame).</summary>
        void CheckFiles(List<SidPhotoMode.Result> set, int firstNumber, string how)
        {
            var name = new Regex(@"^SidneyHarbour_\d{4}-\d{2}-\d{2}_(\d{3,})\.png$");
            var numbers = set.Where(r => r.ok).Select(r => name.Match(r.FileName)).Select(m => m.Success ? int.Parse(m.Groups[1].Value, Ci) : -1).ToList();
            Check(numbers.Count == set.Count && numbers.All(n => n > 0) && set.All(r => r.FileName.StartsWith(Stem)), "file names follow SidneyHarbour_" + DateTime.Now.ToString("yyyy-MM-dd", Ci) + "_NNN.png (" + how + ")");
            Check(numbers.OrderBy(n => n).SequenceEqual(Enumerable.Range(firstNumber, set.Count)), "numbered on from the day's highest: " + string.Join(", ", numbers.OrderBy(n => n)) + " (" + how + ")");
            Check(set.Select(r => r.path).Distinct(StringComparer.OrdinalIgnoreCase).Count() == set.Count, "each photo is its own file (" + how + ")");
            foreach (var r in set.Where(r => r.ok))
            {
                var bytes = File.Exists(r.path) ? File.ReadAllBytes(r.path) : new byte[0];
                var t = new Texture2D(2, 2);
                bool loads = bytes.Length > 8 && t.LoadImage(bytes);
                float mean = 0, spread = 0;
                if (loads) Stats(t, out mean, out spread);
                Metric(r.FileName + ": " + t.width + "x" + t.height + ", " + bytes.Length + " bytes, brightness " + F(mean) + " ± " + F(spread));
                Check(loads && t.width == Screen.width && t.height == Screen.height && bytes.Length == r.bytes, r.FileName + " opens as a " + Screen.width + "x" + Screen.height + " PNG");
                Check(mean > 0.08f && spread > 0.04f, r.FileName + " shows the town (not a blank frame)");
                Destroy(t);
            }
        }

        static void Stats(Texture2D t, out float mean, out float spread)
        {
            double s = 0, s2 = 0; int n = 0;
            for (int y = 0; y < t.height; y += 7)
                for (int x = 0; x < t.width; x += 7) { var c = t.GetPixel(x, y); double l = 0.299 * c.r + 0.587 * c.g + 0.114 * c.b; s += l; s2 += l * l; n++; }
            mean = (float)(s / n); spread = (float)Math.Sqrt(Math.Max(0, s2 / n - mean * mean));
        }

        /// <summary>Mean colour difference of two same-size pictures over a region (fractions of the frame, from the bottom left).</summary>
        static float Diff(Texture2D a, Texture2D b, Rect r)
        {
            double s = 0; int n = 0;
            int x0 = (int)(r.xMin * a.width), x1 = (int)(r.xMax * a.width), y0 = (int)(r.yMin * a.height), y1 = (int)(r.yMax * a.height);
            for (int y = y0; y < y1; y += 3)
                for (int x = x0; x < x1; x += 3)
                {
                    var p = a.GetPixel(x, y); var q = b.GetPixel(x, y);
                    s += (Mathf.Abs(p.r - q.r) + Mathf.Abs(p.g - q.g) + Mathf.Abs(p.b - q.b)) / 3f; n++;
                }
            return n > 0 ? (float)(s / n) : 0;
        }

        /// <summary>The screen as the player sees it, interface and all (the audit window is visible).</summary>
        IEnumerator Grab(string name)
        {
            yield return new WaitForEndOfFrame();
            var t = ScreenCapture.CaptureScreenshotAsTexture();
            File.WriteAllBytes(Path.Combine(folder, name + ".png"), t.EncodeToPNG());
            Destroy(t);
        }

        void Done()
        {
            Check(errors == 0, "no errors or exceptions in the player log (" + errors + ")");
            results.Add("DONE failures " + failures);
            Flush();
            StartCoroutine(Quit());
        }
        IEnumerator Quit() { yield return new WaitForSecondsRealtime(0.5f); Application.Quit(); }
    }
}
