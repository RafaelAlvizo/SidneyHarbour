using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace SidneyHarbor.Game
{
    /// <summary>Opt-in Restaurant &amp; Bar check (-sidneyRestaurantAudit [dir]): the acceptance criteria in the real game.
    /// The venue replaced Golden Lantern Kitchen on Beacon Avenue (the coffee shop stays); the sign faces the street and is in
    /// view; street front by day and night; the door in; a camera tour of the room; walking every aisle, up the stage steps
    /// and back (the player's own controller and collision); every chair and stool: the E prompt, sitting, standing up
    /// and walking away, the taken ones refusing; the dance floor (dance and stop); the instruments; ordering at the bar;
    /// the zones; the lights running; the venue music; the townsfolk still seated and dancing after going out and back
    /// in; the door out.  -restaurantQuick skips the screenshots.  checks.txt and the screenshots go to the folder given
    /// (default LocalToolData/RestaurantAudit next to the build).</summary>
    public sealed class SidRestaurantAudit : MonoBehaviour
    {
        readonly List<string> results = new List<string>();
        string folder;
        int failures, errors;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (Environment.GetCommandLineArgs().Contains("-sidneyRestaurantAudit") && !FindAnyObjectByType<SidRestaurantAudit>())
                new GameObject("Restaurant audit").AddComponent<SidRestaurantAudit>();
        }

        void Awake()
        {
            var args = Environment.GetCommandLineArgs();
            int i = Array.IndexOf(args, "-sidneyRestaurantAudit");
            folder = i >= 0 && i + 1 < args.Length && !args[i + 1].StartsWith("-") ? args[i + 1]
                : Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "..", "LocalToolData", "RestaurantAudit"));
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

        bool quick;
        IEnumerator Capture(string name, float delay = 0.5f)
        {
            if (quick) yield break;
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
            game.NewGame("Restaurant check", new SidLook());
            yield return new WaitForSecondsRealtime(6);
            var player = SidPlayer.I;
            quick = Environment.GetCommandLineArgs().Contains("-restaurantQuick");
            SidWorld.I.clockRunning = false; SidSave.State.minutes = 14 * 60;
            var store = SidStore.Get(SidRestaurant.StoreId);
            Check(store && store.outside && store.room && store.label == SidRestaurant.VenueName, SidRestaurant.VenueName + " store exists with a street door and a room");
            if (!store) { Finish(); yield break; }
            Check(!SidStore.All.Any(s => s && (s.label == "Golden Lantern Kitchen" || s.id == "chinese")) && !FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None).Any(t => t.name == "a_board" && Vector3.Distance(t.position, store.outside.position) < 6f), "Golden Lantern Kitchen is gone (the venue replaced it), and no generic shop board stands in front");
            Check(SidStore.All.Count(s => s && s.id == "cafe") == 1, "the coffee shop (" + SidCoffeeShop.VenueName + ") is still there");
            Check(Mathf.Abs(store.outside.position.z) < 20 && store.outside.position.x < -60 && store.outside.position.x > -100, "it stands on Beacon Avenue (" + store.outside.position.ToString("F1") + ")");
            var kit = FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None).FirstOrDefault(t => t.name == "cozy_restaurant_0");
            Check(kit && Vector3.ProjectOnPlane(kit.position - store.outside.position, Vector3.up).magnitude < 2.5f, "the venue building (cozy_restaurant_0) is behind the door");
            Check(SidMapMarkers.Activities().Any(a => a.label.StartsWith(SidRestaurant.VenueName)), "map lists " + SidRestaurant.VenueName + " under activities");
            Check(SidGame.Handlers.ContainsKey(SidKind.Restaurant) && SidRestaurant.I, "restaurant interaction handler registered");

            // ---- the street front
            var outside = store.outside; var f = outside.forward; var right = Vector3.Cross(Vector3.up, f);
            var face = outside.position - f * 1.7f;
            player.Teleport(outside.position + f * 3f, outside.eulerAngles.y + 180);
            var sign = store.GetComponentsInChildren<Renderer>(true).FirstOrDefault(r => r.name == "Sign face");
            CameraAt(face + f * 13f + Vector3.up * 2.4f, face + Vector3.up * 4.2f, 52);
            yield return new WaitForSecondsRealtime(1.2f);
            bool signSeen = false;
            if (sign)
            {
                var cam = SidCamera.I.cam; var vp = cam.WorldToViewportPoint(sign.bounds.center);
                var from = cam.transform.position; var to = sign.bounds.center;
                bool blocked = Physics.Raycast(from, (to - from).normalized, out var hit, Vector3.Distance(from, to) - 0.3f, ~0, QueryTriggerInteraction.Ignore);
                signSeen = vp.z > 0 && vp.x > 0.05f && vp.x < 0.95f && vp.y > 0.05f && vp.y < 0.95f && !blocked && Vector3.Dot(sign.transform.forward, (from - to).normalized) < -0.5f;
                if (blocked) results.Add("INFO sign view blocked by " + hit.collider.name);
            }
            Check(sign && signSeen, "the Restaurant & Bar sign faces the street and is in view from across Beacon Avenue");
            Check(store.GetComponentsInChildren<Transform>(true).Any(t => t.name == "Dancing couple sign"), "the dancing-couple A-frame stands by the door");
            yield return Capture("01-front-day", 0.8f);
            CameraAt(face + f * 8f - right * 7f + Vector3.up * 1.8f, face + Vector3.up * 2.8f, 55); yield return Capture("02-front-angle-day");
            CameraAt(face + f * 3.6f + Vector3.up * 1.5f, face + Vector3.up * 1.3f, 62); yield return Capture("03-entrance-closeup");
            CameraAt(face + f * 2.6f - right * 2.6f + Vector3.up * 1.6f, face - right * 2.5f + Vector3.up * 1.5f, 55); yield return Capture("04-display-window");
            SidSave.State.minutes = 21.5f * 60;
            CameraAt(face + f * 13f + Vector3.up * 2.4f, face + Vector3.up * 4.2f, 52); yield return Capture("05-front-night", 2f);
            CameraAt(face + f * 8f + right * 7f + Vector3.up * 1.8f, face + Vector3.up * 2.8f, 55); yield return Capture("06-front-angle-night");
            SidSave.State.minutes = 14 * 60;

            // ---- going in: E prompt at the door, then through it
            SidCamera.I.mode = SidCamera.CamMode.Follow;
            player.Teleport(outside.position, outside.eulerAngles.y + 180);
            yield return new WaitForSecondsRealtime(0.4f);
            var door = player.Target;
            Check(door && door.kind == SidKind.Door && door.target && SidRoom.Of(door.target) == store.room && PromptShows("Go inside · " + SidRestaurant.VenueName), "E prompt at the street door leads into the venue (" + (door ? door.Prompt : "none") + ")");
            if (door) game.Interact(door);
            yield return new WaitForSecondsRealtime(1.6f);
            Check(player.InInterior && SidRoom.Current == store.room, "entering puts you inside the Restaurant & Bar");
            yield return new WaitForSecondsRealtime(0.5f);
            Check(SidAudio.I && SidAudio.I.forcedTrack == SidRestaurant.VenueTrack, "the venue's music plays inside (" + (SidAudio.I ? SidAudio.I.forcedTrack : "no audio") + ")");
            yield return Capture("10-arrive-follow-cam", 0.6f);

            var room = store.room.transform;
            Vector3 L(float x, float y, float z) => room.TransformPoint(new Vector3(x, y, z));
            CameraAt(L(0, 3.5f, 6.2f), L(0, 0.8f, -2.5f), 72); yield return Capture("11-room-from-door");
            CameraAt(L(8.2f, 3.2f, 5.9f), L(-2f, 0.8f, -2.5f), 66); yield return Capture("12-room-from-left-corner");
            CameraAt(L(-8.2f, 3.2f, 5.9f), L(2f, 0.8f, -2.5f), 66); yield return Capture("13-room-from-right-corner");
            CameraAt(L(2.2f, 1.8f, -0.6f), L(5.0f, 1.2f, -5.6f), 60); yield return Capture("14-bar");
            CameraAt(L(-1.6f, 1.9f, 1.8f), L(-5.2f, 1.1f, -5.4f), 58); yield return Capture("15-stage");
            CameraAt(L(1.2f, 2.6f, 2.6f), L(-2.6f, 0.2f, -1.0f), 60); yield return Capture("16-dance-floor");
            CameraAt(L(2.2f, 1.6f, 5.2f), L(5.5f, 0.7f, 1.8f), 60); yield return Capture("17-dining");
            CameraAt(L(-5.6f, 1.5f, 5.4f), L(-7.6f, 0.8f, 0.5f), 60); yield return Capture("18-dining-right");
            CameraAt(L(-3.0f, 2.6f, -5.9f), L(1.5f, 0.8f, 4.5f), 72); yield return Capture("19-room-from-stage");
            CameraAt(L(5.5f, 1.5f, 3.6f), L(6.6f, 0.5f, 1.0f), 50); yield return Capture("20-table-closeup");

            // ---- walking: aisles, the bar, the dance floor, up onto the stage and back, the right side, the door
            SidCamera.I.mode = SidCamera.CamMode.Follow;
            void Inside(Vector3 at, float yaw) => game.PlaceAt(new SidSpawn { pos = at, yaw = yaw, room = store.room, interior = true });
            Inside(L(0, 0.05f, 5.0f), room.eulerAngles.y + 180);
            yield return null;
            bool ok = false;
            foreach (var wp in new[] { new Vector3(0, 0, 2.0f), new Vector3(1.65f, 0, 0.6f), new Vector3(1.65f, 0, -1.7f), new Vector3(6.4f, 0, -1.7f), new Vector3(1.65f, 0, -1.7f),
                                       new Vector3(-2.55f, 0, -0.85f), new Vector3(0.4f, 0, -5.4f), new Vector3(-2.1f, 0, -5.7f), new Vector3(0.4f, 0, -5.4f), new Vector3(0.6f, 0, -2.2f),
                                       new Vector3(-6.0f, 0, -2.5f), new Vector3(-6.0f, 0, 3.0f), new Vector3(-5.3f, 0, 5.6f), new Vector3(2.4f, 0, 5.6f), new Vector3(2.4f, 0, 1.95f), new Vector3(0, 0, 5.0f) })
            {
                yield return Walk(player, room.TransformPoint(wp), 12f, r => ok = r);
                Check(ok, "walk to " + wp.ToString("F1") + " (clear path)");
                if (wp.x == -2.1f && wp.z == -5.7f)
                    Check(player.transform.position.y > room.position.y + 0.25f, "up the stage steps and onto the stage (" + (player.transform.position.y - room.position.y).ToString("F2") + " m)");
            }

            // ---- every seat: E prompt, sitting, standing, walking away; the taken ones refuse
            var seats = SidInteractable.All.Where(i => i && i.kind == SidKind.Restaurant && i.id == "seat" && SidRoom.Of(i.transform) == store.room).ToList();
            int chairs = seats.Count(s => s.label == "Dining chair"), stools = seats.Count(s => s.label == "Bar stool");
            var extras = room.GetComponentsInChildren<SidExtra>(true);
            int taken = seats.Count(s => s.occupied);
            Check(chairs == 28 && stools == 6, "28 dining chairs and 6 bar stools with seats (" + chairs + ", " + stools + ")");
            Check(taken == extras.Count(e => e.seat), "the townsfolk's seats are taken (" + taken + ")");
            int n = 0, sat = 0;
            foreach (var s in seats)
            {
                n++;
                if (s.occupied)
                {
                    SidRestaurant.Use(s); yield return null;
                    Check(!player.IsSeated, s.label + " " + n + ": taken by a townsperson, it doesn't seat you");
                    continue;
                }
                var back = -s.seat.forward;
                Inside(s.seat.position + back * 0.6f + Vector3.up * 0.05f, Quaternion.LookRotation(s.seat.forward).eulerAngles.y);
                yield return null; yield return null; yield return new WaitForSecondsRealtime(0.05f);
                bool target = player.Target == s;
                Check(target && PromptShows("Sit · " + s.label), s.label + " " + n + ": E prompt shows (" + (player.Target ? player.Target.Prompt : "none") + ")");
                if (!target) continue;
                game.Interact(player.Target);
                yield return null;
                bool seated = player.IsSeated && player.SeatedOn == s && Vector3.ProjectOnPlane(player.transform.position - s.seat.position, Vector3.up).magnitude < 0.2f;
                Check(seated, s.label + " " + n + ": sits the player down");
                if (seated) sat++;
                if (sat == 1) { CameraAt(s.seat.position + back * 2.2f + Vector3.up * 1.7f + Vector3.Cross(Vector3.up, back) * 1.2f, s.seat.position + Vector3.up * 0.8f, 52); yield return Capture("21-seated-chair"); SidCamera.I.mode = SidCamera.CamMode.Follow; }
                if (s.label == "Bar stool" && stools-- == 6) { CameraAt(s.seat.position + back * 2.4f + Vector3.up * 1.8f + Vector3.Cross(Vector3.up, back) * 1.0f, s.seat.position + Vector3.up * 1.0f, 52); yield return Capture("22-seated-stool"); SidCamera.I.mode = SidCamera.CamMode.Follow; }
                player.Stand();
                yield return null; yield return null;
                var stood = player.transform.position;
                yield return Walk(player, stood + Vector3.ProjectOnPlane(back, Vector3.up).normalized * 0.6f, 3f, r => ok = r);
                Check(!player.IsSeated && ok && player.GetComponent<CharacterController>().enabled, s.label + " " + n + ": stands up and walks away");
            }

            // ---- the dance floor
            var dance = SidInteractable.All.Where(i => i && i.kind == SidKind.Restaurant && i.id == "dance" && SidRoom.Of(i.transform) == store.room).ToList();
            Check(dance.Count == 4, "the dance floor has its E points (" + dance.Count + ")");
            if (dance.Count > 0)
            {
                var d0 = dance[0];
                Inside(new Vector3(d0.transform.position.x, room.position.y + 0.05f, d0.transform.position.z), room.eulerAngles.y + 180);
                yield return null; yield return null; yield return new WaitForSecondsRealtime(0.05f);
                Check(player.Target && player.Target.id == "dance" && PromptShows("Dance · Dance floor"), "E prompt on the dance floor (" + (player.Target ? player.Target.Prompt : "none") + ")");
                if (player.Target) game.Interact(player.Target);
                yield return new WaitForSecondsRealtime(0.3f);
                Check(player.body.Dancing, "E on the dance floor starts dancing");
                yield return null; yield return null;
                Check(PromptShows("Stop · dancing"), "the prompt turns into Stop while you dance");
                CameraAt(player.transform.position + room.TransformDirection(new Vector3(2.2f, 1.6f, 2.8f)), player.transform.position + Vector3.up * 0.9f, 55);
                yield return Capture("23-dancing", 1.0f);
                SidCamera.I.mode = SidCamera.CamMode.Follow;
                if (player.Target) game.Interact(player.Target);
                yield return new WaitForSecondsRealtime(0.3f);
                Check(!player.body.Dancing, "E again stops dancing");
            }
            var dancers = extras.Where(e => e.dance).ToList();
            Check(dancers.Count == 3 && dancers.All(e => e.body && e.body.Dancing), "three townsfolk dance on the floor");

            // ---- the stage (music is not approved gameplay yet: it says so), ordering at the bar
            var music = SidInteractable.All.Where(i => i && i.kind == SidKind.Restaurant && i.id == "music" && SidRoom.Of(i.transform) == store.room).ToList();
            Check(music.Count == 2 && music.Any(m => m.label == "Drum kit") && music.Any(m => m.label == "Acoustic guitar"), "the drum kit and the guitar are interaction points");
            foreach (var m in music) { int before = errors; SidRestaurant.Use(m); yield return null; Check(errors == before && !player.IsSeated, m.label + ": says live music is coming soon"); }
            var order = SidInteractable.All.FirstOrDefault(i => i && i.kind == SidKind.Shop && i.id == SidRestaurant.StoreId && SidRoom.Of(i.transform) == store.room);
            Check(order, "the bar has an Order counter");
            if (order)
            {
                var at = order.transform.position + room.TransformDirection(new Vector3(-0.6f, 0, 0.7f)); at.y = room.position.y + 0.05f;
                Inside(at, Quaternion.LookRotation(Vector3.ProjectOnPlane(order.transform.position - at, Vector3.up)).eulerAngles.y);
                yield return null; yield return null; yield return new WaitForSecondsRealtime(0.05f);
                Check(player.Target == order && PromptShows("Order · " + SidRestaurant.VenueName), "E prompt at the bar: Order (" + (player.Target ? player.Target.Prompt : "none") + ")");
                if (player.Target == order) game.Interact(order);
                yield return new WaitForSecondsRealtime(0.5f);
                Check(SidWindows.HasOpen && PromptShows(SidRestaurant.VenueName) && SidCatalog.Shop(SidRestaurant.StoreId).Count() == 6, "ordering opens the menu (6 dishes and drinks)");
                yield return Capture("24-menu", 0.3f);
                SidWindows.Escape(); yield return null; yield return null;
                Check(!SidWindows.HasOpen, "Esc closes the menu");
            }

            // ---- zones for the gameplay to come; the place feels switched on
            var zones = SidRestaurant.I.Zones.ToList();
            Check(zones.Count(z => z.kind == SidRestaurantZone.Kind.Dining) == 3 && zones.Any(z => z.kind == SidRestaurantZone.Kind.Bar) && zones.Any(z => z.kind == SidRestaurantZone.Kind.DanceFloor)
                && zones.Any(z => z.kind == SidRestaurantZone.Kind.Stage) && zones.Any(z => z.kind == SidRestaurantZone.Kind.Entrance), "dining, bar, dance floor, stage and entrance zones are set up (" + zones.Count + ")");
            Check(zones.Where(z => z.kind == SidRestaurantZone.Kind.Dining).Sum(z => z.points.Length) == 28, "the dining zones hold the 28 chairs");
            var dz = zones.FirstOrDefault(z => z.kind == SidRestaurantZone.Kind.DanceFloor);
            Check(dz && dance.All(d => dz.Contains(d.transform.position - Vector3.up * 1.0f)), "the dance points are on the dance floor zone");
            var fx = room.GetComponent<SidRestaurantLights>();
            Check(fx && fx.isActiveAndEnabled && fx.discoBall && fx.cans.Length == 6 && fx.beat.Length >= 5, "the lights are running (mirror ball, six stage cans, the floor and sparkles)");
            if (fx && fx.discoBall)
            {
                var r0 = fx.discoBall.rotation; yield return new WaitForSecondsRealtime(0.6f);
                Check(Quaternion.Angle(r0, fx.discoBall.rotation) > 2f, "the mirror ball turns");
            }

            // ---- out and back in: the townsfolk keep their seats and their dance
            var exit = SidInteractable.All.FirstOrDefault(i => i && i.kind == SidKind.Door && i.target == store.outside && SidRoom.Of(i.transform) == store.room);
            Check(exit, "the room has a door back to the street");
            if (exit) { Inside(exit.transform.position - room.TransformDirection(Vector3.forward) * 1.2f - Vector3.up * 0.95f, room.eulerAngles.y); yield return null; game.Interact(exit); yield return new WaitForSecondsRealtime(1.6f); }
            Check(!player.InInterior && !SidRoom.Current && Vector3.Distance(player.transform.position, store.outside.position) < 1.5f, "leaving puts you back on Beacon Avenue");
            yield return new WaitForSecondsRealtime(0.6f);
            Check(SidAudio.I && SidAudio.I.forcedTrack == null, "the venue's music stops outside");
            player.Teleport(outside.position, outside.eulerAngles.y + 180);
            yield return new WaitForSecondsRealtime(0.4f);
            if (player.Target && player.Target.kind == SidKind.Door) game.Interact(player.Target);
            yield return new WaitForSecondsRealtime(1.8f);
            Check(SidRoom.Current == store.room, "back inside");
            Check(extras.Where(e => e.seat).All(e => e.body && e.body.Sitting) && dancers.All(e => e.body && e.body.Dancing), "after going out and back in, the townsfolk are still seated and dancing");
            if (exit) { game.Interact(exit); yield return new WaitForSecondsRealtime(1.6f); }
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
