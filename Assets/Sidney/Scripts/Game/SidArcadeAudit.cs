using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace SidneyHarbor.Game
{
    /// <summary>Opt-in Harbor Arcade check (-sidneyArcadeAudit [dir]): the acceptance criteria in the real game.
    /// Part 1: the street front by day and night; the door in and out; walking the aisles; at every machine the E prompt,
    /// sitting, a full-screen machine screen with a visible Exit, Exit standing you up with the controls back, Esc doing
    /// the same, a busy machine refusing a second player.  Part 2: every machine opens the same selection menu with the
    /// whole collection; every game launches, plays itself a little (<see cref="ArcGame.AutoPlay"/>), comes back to the
    /// menu with "All games" or Esc while you stay seated; an unavailable game can't be launched; Exit inside a game
    /// stands you up.  -arcadeQuick skips the street and room tour.  Screenshots and checks.txt go to the folder given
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

        /// <summary>The arcade's former lot on First Street (its building's front-wall middle, facing and size until Nov 2026;
        /// SidneyArcadeRelocation.FormerPivot in the editor).  Since the Beacon Avenue consolidation (Nov 2026) a neighbour's
        /// home stands there (SidNeighbourHome): nothing of the arcade, and nothing but the home and its yard.</summary>
        static readonly Vector3 FormerPivot = new Vector3(-103.1f, 0f, -49.75f);
        const float FormerYaw = 90f, FormerW = 10.5f, FormerD = 10f;

        static bool IsGround(Collider c) => c.name.StartsWith("Ground") || c.name.StartsWith("Surface") || c.name.StartsWith("Land") || c.name.StartsWith("Terrain");

        /// <summary>Walk the player (its own controller and collision) towards a point; true when it gets there.</summary>
        static IEnumerator Walk(SidPlayer p, Vector3 to, float seconds, Action<bool> done, float speed = 2.3f)
        {
            float t = 0;
            while (t < seconds)
            {
                var d = Vector3.ProjectOnPlane(to - p.transform.position, Vector3.up);
                if (d.magnitude < 0.35f) { done(true); yield break; }
                p.transform.rotation = Quaternion.LookRotation(d.normalized);
                p.Navigation.Move(d.normalized, speed, -2f, Time.deltaTime, true);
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
            yield return SidBeaconAudit.Ready();
            var player = SidPlayer.I;
            SidWorld.I.clockRunning = false; SidSave.State.minutes = 14 * 60;
            var store = SidStore.Get("arcade");
            Check(store && store.outside && store.room, "Harbor Arcade store exists with a street door and a room");
            if (!store) { Finish(); yield break; }
            Check(SidStore.All.Count(s => s && s.id == "cafe") == 1, "the town's coffee shop (" + SidCoffeeShop.VenueName + ") is still there");
            Check(SidGame.Handlers.ContainsKey(SidKind.Arcade), "arcade interaction handler registered");

            // ---- where it is: Fourth Street (on Beacon Avenue until SH-087, on First Street before that), the map and the directions lead there
            var poi = SidWorld.I.Poi("shop", "arcade");
            var doorAt = store.DoorPosition;
            Check(SidStore.All.Count(s => s && s.id == "arcade") == 1, "exactly one Harbor Arcade in the town");
            Check(SidMapMarkers.NearestStreet(doorAt, 15f) == SidMapMarkers.ShopStreet("arcade") && SidMapMarkers.ShopStreet("arcade") == "Fourth St", "the arcade's door is on Fourth Street (" + (SidMapMarkers.NearestStreet(doorAt, 15f) ?? "no street") + ", door spot " + doorAt.ToString("F1") + ")");
            Check(poi != null && Vector3.ProjectOnPlane(poi.V3("door") - doorAt, Vector3.up).magnitude < 3f, "the door matches the arcade's lot in the town data (" + (poi != null ? poi.V3("door").ToString("F1") : "no POI") + ")");
            var activity = SidMapMarkers.Activities().Where(a => a.label.StartsWith("Harbour Arcade")).ToList();
            Check(activity.Count == 1 && Vector3.Distance(activity[0].pos, doorAt) < 0.01f, "the map's Harbor Arcade activity marker is at the new door (" + string.Join(", ", activity.Select(a => a.label + " " + a.pos.ToString("F1"))) + ")");
            Check(activity.Count == 1 && !activity[0].label.Contains("coming soon"), "the map label is current (" + (activity.Count > 0 ? activity[0].label : "none") + ")");
            // the old lot on First Street: nothing of the arcade (or anything else) stands there any more
            {
                var fr = Quaternion.Euler(0, FormerYaw, 0); var fc = FormerPivot + fr * new Vector3(0, 0, -FormerD / 2);
                float fy = SidCozyData.Ground(fc, 0.15f);
                var left = Physics.OverlapBox(new Vector3(fc.x, fy + 0.45f + 7f, fc.z), new Vector3(FormerW / 2 + 0.3f, 7f, FormerD / 2 + 0.3f), fr, ~0, QueryTriggerInteraction.Collide)
                    .Where(c => !IsGround(c) && !c.GetComponentInParent<Animator>() && !c.GetComponentInParent<SidPlayer>() && !c.GetComponentInParent<SidNPC>() && !c.GetComponentInParent<SidNetPlayer>())     // townsfolk walking across it are not on it
                    .Where(c => !c.GetComponentInParent<SidNeighbourHome>() && !c.GetComponentInParent<SidNeighbourYard>() && c.name != "Lawn").ToList();          // the home that stands there now
                var home = FindObjectsByType<SidNeighbourHome>(FindObjectsInactive.Exclude).FirstOrDefault(h => h.Contains(fc));
                Check(home, "the former arcade lot on First Street holds a neighbour's home" + (home ? " (" + home.design + ", facing " + home.street + ")" : ""));
                Check(left.Count == 0, "nothing else stands on the former arcade lot" + (left.Count > 0 ? ": " + string.Join(", ", left.Take(8).Select(c => c.name + " " + c.transform.position.ToString("F1"))) : ""));
                Check(!FindObjectsByType<SidInteractable>(FindObjectsInactive.Exclude).Any(i => i && (i.kind == SidKind.Arcade || i.kind == SidKind.Door) && i.transform.position.y > -5f
                    && Vector3.ProjectOnPlane(i.transform.position - fc, Vector3.up).magnitude < 12f), "no arcade prompt or door is left at the former lot");
                Check(SidStore.All.All(s => !s || Vector3.ProjectOnPlane(s.DoorPosition - FormerPivot, Vector3.up).magnitude > 12f), "no shop door is left at the former lot");
                if (!Environment.GetCommandLineArgs().Contains("-arcadeQuick"))
                {
                    var ff = fr * Vector3.forward;
                    CameraAt(FormerPivot + ff * 16f + Vector3.up * 4.5f, FormerPivot - ff * 5f + Vector3.up * 1.5f, 58); yield return Capture("00-former-lot-first-street-home", 1.2f);
                }
            }
            // directions: the phone map's route goes to the arcade's door, and you can walk it from the Beacon Avenue shops
            var from = SidCozyData.Get("beacon")?.stand ?? new Vector3(-101f, 0, -11f);
            from.y = SidCozyData.Ground(from, 0.2f) + 0.1f;
            player.Teleport(from, 270);
            yield return new WaitForSecondsRealtime(0.5f);
            SidRoute.Start(doorAt, store.label);
            var plan = SidRoute.Make(player.transform.position, doorAt, SidRoute.Mode.Walk);
            Check(SidRoute.Active && SidRoute.Destination.HasValue && Vector3.Distance(SidRoute.Destination.Value, doorAt) < 0.01f && SidRoute.Label == store.label, "directions to the Harbor Arcade lead to its door");
            Check(plan != null && plan.points.Count >= 2 && Vector3.ProjectOnPlane(plan.points[plan.points.Count - 1] - doorAt, Vector3.up).magnitude < 3f, "the walking route ends at the door (" + (plan != null ? plan.points.Count + " points, " + plan.Length.ToString("F0") + " m" : "none") + ")");
            if (plan != null)
            {
                bool walked = true;
                foreach (var pt in plan.points.Skip(1))
                {
                    bool leg = false;
                    yield return Walk(player, pt, Mathf.Max(8f, Vector3.Distance(player.transform.position, pt) / 4f + 6f), r => leg = r, 5f);
                    if (!leg) { walked = false; results.Add("INFO route leg to " + pt.ToString("F1") + " not reached, stopped at " + player.transform.position.ToString("F1")); break; }
                }
                Check(walked && Vector3.ProjectOnPlane(player.transform.position - doorAt, Vector3.up).magnitude < 2.5f, "walked the route from the Beacon Avenue shops to the arcade door (" + player.transform.position.ToString("F1") + ")");
                yield return new WaitForSecondsRealtime(0.3f);
                var t0 = player.Target;
                Check(t0 && t0.kind == SidKind.Door && t0.target && SidRoom.Of(t0.target) == store.room, "arriving on foot, the E prompt is the arcade's door (" + (t0 ? t0.Prompt : "none") + ")");
            }
            SidRoute.End();

            bool quick = Environment.GetCommandLineArgs().Contains("-arcadeQuick");
            // ---- the street front
            var outside = store.outside; var f = outside.forward; var right = Vector3.Cross(Vector3.up, f);
            var face = outside.position - f * 1.7f;
            player.Teleport(outside.position + f * 3f, outside.eulerAngles.y + 180);
            if (!quick)
            {
            CameraAt(face + f * 13f + Vector3.up * 2.4f, face + Vector3.up * 3.6f, 52); yield return Capture("01-front-day", 1.5f);
            CameraAt(face + f * 8f - right * 7f + Vector3.up * 1.8f, face + Vector3.up * 2.6f, 55); yield return Capture("02-front-angle-day");
            CameraAt(face + f * 3.2f + Vector3.up * 1.6f, face + Vector3.up * 1.6f - right * 1.2f, 60); yield return Capture("03-display-closeup");
            SidSave.State.minutes = 21.5f * 60;
            CameraAt(face + f * 13f + Vector3.up * 2.4f, face + Vector3.up * 3.6f, 52); yield return Capture("04-front-night", 2f);
            CameraAt(face + f * 8f + right * 7f + Vector3.up * 1.8f, face + Vector3.up * 2.6f, 55); yield return Capture("05-front-angle-night");
            }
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
            if (!quick)
            {
            CameraAt(L(0, 3.6f, 6.1f), L(0, 0.6f, -2.5f), 70); yield return Capture("11-room-from-door");
            CameraAt(L(-7.6f, 3.5f, 5.6f), L(1.5f, 0.6f, -2.5f), 66); yield return Capture("12-room-from-left-corner");
            CameraAt(L(7.6f, 3.5f, 5.6f), L(-1.5f, 0.6f, -2.5f), 66); yield return Capture("13-room-from-right-corner");
            CameraAt(L(1.4f, 2.2f, -3.4f), L(5.3f, 1.3f, -6.1f), 58); yield return Capture("14-prize-counter");
            CameraAt(L(-1.4f, 2.1f, -3.4f), L(-3.9f, 1.3f, -6.2f), 58); yield return Capture("15-claw-machines");
            CameraAt(L(0, 1.6f, 1.6f), L(-3.25f, 1.1f, -1.4f), 58); yield return Capture("16-island");
            CameraAt(L(-4.8f, 1.7f, 2.4f), L(-8.2f, 1.2f, -1.4f), 58); yield return Capture("17-wall-row");
            CameraAt(L(-6.2f, 2.0f, -3.9f), L(-5.9f, 1.0f, 2.0f), 62); yield return Capture("19-side-aisle");
            CameraAt(L(0, 3.1f, -5.6f), L(0, 0.8f, 5.0f), 72); yield return Capture("18-room-from-back");
            }

            // ---- walking the aisles (the player's own controller and collision)
            SidCamera.I.mode = SidCamera.CamMode.Follow;
            var arrive = room.TransformPoint(new Vector3(0, 0.05f, 3.1f));
            void Inside(Vector3 at, float yaw) => game.PlaceAt(new SidSpawn { pos = at, yaw = yaw, room = store.room, interior = true });
            Inside(arrive, room.eulerAngles.y + 180);
            yield return null;
            bool ok = false;
            if (!quick)
            foreach (var wp in new[] { new Vector3(0, 0, -4.4f), new Vector3(5.85f, 0, -4.2f), new Vector3(5.85f, 0, 1.6f), new Vector3(-5.85f, 0, 1.6f), new Vector3(-5.85f, 0, -4.2f), new Vector3(0, 0, -4.4f), new Vector3(0, 0, 3f) })
            {
                var to = room.TransformPoint(wp);
                yield return Walk(player, to, 12f, r => ok = r);
                Check(ok, "walk to " + wp.ToString("F1") + " (aisle is clear)");
            }

            // ---- every machine: prompt, sit, the shared selection menu, Exit
            var machines = SidInteractable.All.Where(i => i && i.kind == SidKind.Arcade && SidRoom.Of(i.transform) == store.room).ToList();
            Check(machines.Count == 20, "20 arcade machines with stools (" + machines.Count + ")");
            var catalog = SidArcadeMachine.Entries;
            Check(catalog.Count == 11 && catalog.All(e => e.available), "the collection holds the 11 StitchingGame minigames, all playable (" + catalog.Count + ")");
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
                Check(screen && game.Mode == SidGame.GameMode.Minigame && !screen.InGame && screen.CardCount == catalog.Count && PromptShows("HARBOUR ARCADE"),
                    "machine " + n + ": the full-screen selection menu is open with all " + catalog.Count + " games (" + (screen ? screen.CardCount : 0) + ")");
                Check(!PromptShows("Coming soon"), "machine " + n + ": the Part 1 'Coming soon' placeholder is gone");
                Check(Visible(screen ? screen.ExitButton : null), "machine " + n + ": the Exit button is on screen");
                if (n == 1)
                {
                    yield return Capture("20-menu");
                    var ui = FindObjectsByType<Image>(FindObjectsInactive.Exclude).FirstOrDefault(im => im.name == "Arcade machine screen");
                    if (ui) ui.gameObject.SetActive(false);
                    CameraAt(seat.position + back * 2.2f + Vector3.up * 1.7f - Vector3.Cross(Vector3.up, seat.forward) * 1.3f, seat.position + Vector3.up * 0.9f + seat.forward * 0.4f, 50);
                    yield return Capture("21-seated-at-machine");
                    if (ui) ui.gameObject.SetActive(true);
                    SidCamera.I.mode = SidCamera.CamMode.Follow;
                    yield return PlayEveryGame(screen, player, m);
                }
                else if (n == 2)
                {
                    // the same collection on another cabinet: launch one game here, then leave from inside it
                    Check(screen && screen.TestLaunch("thread-rush") && screen.InGame, "machine 2: launching a game works on a second cabinet too");
                    yield return new WaitForSecondsRealtime(0.4f);
                    Check(Visible(screen ? screen.ExitButton : null) && Visible(screen ? screen.BackButton : null), "machine 2: inside a game, All games and Exit are both on screen");
                    if (screen) screen.TestExit();
                    yield return null; yield return null; yield return new WaitForSecondsRealtime(0.2f);
                    Check(!player.IsSeated && !SidArcadeMachine.IsOpen && game.Mode == SidGame.GameMode.Play && game.CanUseGameplayInput && !player.frozen,
                        "machine 2: Exit inside a game closes the screen, stands up and gives the controls back");
                    var stood = player.transform.position;
                    yield return Walk(player, stood + Vector3.ProjectOnPlane(-seat.forward, Vector3.up).normalized * 0.8f, 3f, r => ok = r);
                    Check(ok, "machine 2: can walk away after leaving from inside a game");
                    continue;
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
            Check(exit && exit.label.Contains("Fourth Street"), "the way out says where it goes (" + (exit ? exit.label : "none") + ")");
            Check(!player.InInterior && !SidRoom.Current && Vector3.Distance(player.transform.position, store.outside.position) < 1.5f && SidMapMarkers.NearestStreet(player.transform.position, 15f) == "Fourth St",
                "leaving puts you back at the arcade's door on Fourth Street (" + player.transform.position.ToString("F1") + ", " + (SidMapMarkers.NearestStreet(player.transform.position, 15f) ?? "no street") + ")");
            if (!quick) { CameraAt(store.outside.position + store.outside.forward * 6f + Vector3.up * 2.4f, store.outside.position + Vector3.up * 1.2f, 55); yield return Capture("50-back-in-the-street", 0.8f); SidCamera.I.mode = SidCamera.CamMode.Follow; }
            Finish();
        }

        static bool Visible(Button b)
        {
            if (!b || !b.isActiveAndEnabled) return false;
            var rt = (RectTransform)b.transform; var corners = new Vector3[4]; rt.GetWorldCorners(corners);
            var canvas = b.GetComponentInParent<Canvas>(); var cam = canvas && canvas.renderMode != RenderMode.ScreenSpaceOverlay ? canvas.worldCamera : null;
            var a = RectTransformUtility.WorldToScreenPoint(cam, corners[0]); var c = RectTransformUtility.WorldToScreenPoint(cam, corners[2]);
            return a.x >= 0 && a.y >= 0 && c.x <= Screen.width && c.y <= Screen.height && (c - a).x > 60;
        }

        /// <summary>Part 2 on one cabinet: launch every game from the menu, let it play itself a little, use Esc and
        /// "All games" to come back, and check the player is still on the stool with the menu up each time.</summary>
        IEnumerator PlayEveryGame(SidArcadeMachine screen, SidPlayer player, SidInteractable m)
        {
            int k = 0;
            foreach (var e in SidArcadeMachine.Entries.ToList())
            {
                k++;
                int before = errors;
                bool launched = screen && screen.TestLaunch(e.id);
                yield return new WaitForSecondsRealtime(0.6f);
                Check(launched && screen.InGame && screen.Game != null && screen.Game.Entry == e, e.title + ": launches from the menu");
                Check(Visible(screen.BackButton) && Visible(screen.ExitButton), e.title + ": All games and Exit are on screen");
                yield return Capture(string.Format("3{0:00}-{1}-start", k, e.id), 0.4f);
                string note = "";
                try { note = screen.Game != null ? screen.Game.AutoPlay() : "no game"; } catch (Exception ex) { note = "threw " + ex.GetType().Name + ": " + ex.Message; Debug.LogException(ex); }
                yield return new WaitForSecondsRealtime(1.8f);
                Check(screen && screen.InGame && errors == before, e.title + ": plays without errors (" + note + ")");
                Check(!FindObjectsByType<RectTransform>(FindObjectsInactive.Exclude).Any(r => r.name == "Ghost"), e.title + ": no stray dragged pieces left on screen");
                if (e.id == "notions-cabinet") Check(note.Contains("showed the item, moved it, ghosts left 0"), "The Notions Cabinet: dragging an item onto a drawer moves it and leaves no ghost behind");
                if (e.id == "patchwork-assembly") Check(note.Contains("showed the piece, sewed it, ghosts left 0"), "Patchwork Assembly: dragging a piece from the basket onto the quilt sews it and leaves no ghost behind");
                if (screen && screen.Game != null) results.Add("INFO " + e.title + " completed=" + screen.Game.IsCompleted + " cleared=" + SidArcadeRecords.Completions(e.id));
                yield return Capture(string.Format("3{0:00}-{1}-played", k, e.id), 0.3f);
                // Esc first (a game may use it to pause or close a card), then the All games button
                SidWindows.Escape(); yield return null; yield return null;
                if (screen && screen.InGame) { screen.TestBack(); yield return null; }
                yield return new WaitForSecondsRealtime(0.3f);
                Check(screen && !screen.InGame && screen.CardCount == SidArcadeMachine.Entries.Count && player.IsSeated && player.SeatedOn == m && SidGame.I.Mode == SidGame.GameMode.Minigame,
                    e.title + ": back on the selection menu, still seated");
            }
            // a game that isn't ready can't be started, and says so
            var first = SidArcadeMachine.Entries[0];
            first.available = false;
            screen.ShowMenu(); yield return null;
            bool refused = !screen.TestLaunch(first.id);
            yield return new WaitForSecondsRealtime(0.3f);
            Check(refused && !screen.InGame && PromptShows("COMING SOON"), "an unavailable game is marked and can't be launched");
            yield return Capture("40-locked-game", 0.2f);
            first.available = true;
            screen.ShowMenu(); yield return null;
            // Esc inside a game with nothing open goes back to the list (not out of the machine)
            screen.TestLaunch("find-differences"); yield return new WaitForSecondsRealtime(0.4f);
            SidWindows.Escape(); yield return null; yield return null;
            Check(screen && SidArcadeMachine.IsOpen && !screen.InGame && player.IsSeated, "Esc in a game returns to the selection menu");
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
