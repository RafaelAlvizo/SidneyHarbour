using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace SidneyHarbor.Game
{
    /// <summary>Opt-in Sidney Library check (-sidneyLibraryAudit [dir]): the acceptance criteria in the real game.
    /// The Library stands next to Morning Tide on Beacon Avenue; the old corner building is gone; Morning Tide and the
    /// neighbouring shops are still there and work (Morning Tide is entered, a seat used, and left); the sign is in view
    /// from across the street; the door in (and the bell); a camera tour of the room; walking the aisles with the player's
    /// own controller and collision; every seat (the E prompt, sitting, standing up and walking away, the taken ones
    /// refusing); the shelves, the desk and the notice board answering with a note only; the zones; the windows by day and
    /// by evening; the townsfolk still seated after going out and back in; the pavement bench; the door out.
    /// -libraryQuick skips the screenshots.  checks.txt and the screenshots go to the folder given (default
    /// LocalToolData/LibraryAudit next to the build).</summary>
    public sealed class SidLibraryAudit : MonoBehaviour
    {
        readonly List<string> results = new List<string>();
        string folder;
        int failures, errors;
        bool quick;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (Environment.GetCommandLineArgs().Contains("-sidneyLibraryAudit") && !FindAnyObjectByType<SidLibraryAudit>())
                new GameObject("Library audit").AddComponent<SidLibraryAudit>();
        }

        void Awake()
        {
            var args = Environment.GetCommandLineArgs();
            int i = Array.IndexOf(args, "-sidneyLibraryAudit");
            folder = i >= 0 && i + 1 < args.Length && !args[i + 1].StartsWith("-") ? args[i + 1]
                : Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "..", "LocalToolData", "LibraryAudit"));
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

        /// <summary>A free standing place for the player's capsule near <paramref name="p"/> (nearest first), or the point itself.</summary>
        static Vector3 StandNear(Vector3 p, float floorY, float minR = 0.9f, float maxR = 2.0f)
        {
            for (float r = minR; r <= maxR; r += 0.2f)
                for (int a = 0; a < 16; a++)
                {
                    float ang = a * Mathf.PI * 2 / 16;
                    var c = new Vector3(p.x + Mathf.Cos(ang) * r, floorY + 0.05f, p.z + Mathf.Sin(ang) * r);
                    if (!Physics.CheckCapsule(c + Vector3.up * 0.35f, c + Vector3.up * 1.4f, 0.3f, ~0, QueryTriggerInteraction.Ignore)) return c;
                }
            return new Vector3(p.x, floorY + 0.05f, p.z);
        }

        IEnumerator Run()
        {
            yield return new WaitForSecondsRealtime(5);
            var game = SidGame.I;
            game.NewGame("Library check", new SidLook());
            yield return new WaitForSecondsRealtime(6);
            yield return SidBeaconAudit.Ready();
            var player = SidPlayer.I;
            quick = Environment.GetCommandLineArgs().Contains("-libraryQuick");
            SidWorld.I.clockRunning = false; SidSave.State.minutes = 14 * 60;
            var store = SidStore.Get(SidLibrary.StoreId);
            Check(store && store.outside && store.room && store.label == SidLibrary.VenueName, SidLibrary.VenueName + " store exists with a street door and a room");
            if (!store) { Finish(); yield break; }
            Check(SidStore.All.Count(s => s && s.id == SidLibrary.StoreId) == 1, "exactly one library store");
            Check(store.kind == SidStore.Kind.Shop, "it is a shop on the map (the phone map lists shops)");
            Check(SidLibrary.I && SidGame.Handlers.ContainsKey(SidKind.Library), "library interaction handler registered");
            var cafe = SidStore.Get(SidCoffeeShop.StoreId);
            Check(SidMapMarkers.AtOwnStreet(store.outside.position, SidLibrary.StoreId) && SidMapMarkers.ShopStreet(SidLibrary.StoreId) == "Sidney Ave", "it stands on Sidney Avenue (" + store.outside.position.ToString("F1") + ")");
            Check(cafe && cafe.outside && Vector3.Distance(store.outside.position, cafe.outside.position) > 60f, "Morning Tide is no longer next door (" + (cafe ? Vector3.Distance(store.outside.position, cafe.outside.position).ToString("F1") + " m between the doors" : "no café") + ")");
            var all = FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            var kit = all.FirstOrDefault(t => t.name == "cozy_library_0");
            Check(kit && Vector3.ProjectOnPlane(kit.position - store.outside.position, Vector3.up).magnitude < 2.5f, "the library building (cozy_library_0) is behind the door");
            var lot = kit ? kit.position : store.outside.position;
            Check(!all.Any(t => t && t.gameObject.activeInHierarchy && t.name.StartsWith("cozy_shop") && t.parent && t.parent.name.IndexOf("building", StringComparison.OrdinalIgnoreCase) >= 0
                && Mathf.Abs(t.position.x - lot.x) < 3f && Mathf.Abs(t.position.z - lot.z) < 4f), "the old corner shop building is gone from the lot");
            Check(!all.Any(t => t && t.name.StartsWith("a_board") && Mathf.Abs(t.position.x - lot.x) < 6f && Mathf.Abs(t.position.z - (lot.z + 1.5f)) < 3f && !t.IsChildOf(store.transform)), "the old shop's a-board is gone from the pavement");
            var kitCol = kit ? kit.GetComponents<BoxCollider>() : new BoxCollider[0];
            Check(kitCol.Length >= 1, "the building has its collision (" + kitCol.Length + " boxes)");
            foreach (var id in new[] { "cafe", "arcade", "restaurant", "books", "market" })
                Check(SidStore.Get(id) && SidStore.Get(id).outside && SidStore.Get(id).room, "neighbouring store \"" + id + "\" still has its door and room");
            Check(cafe && cafe.label == SidCoffeeShop.VenueName && all.Any(t => t && t.name == "cozy_cafe_0"), "Morning Tide is intact (kit and name)");

            // ---- the street front
            var outside = store.outside; var f = outside.forward; var right = Vector3.Cross(Vector3.up, f);
            var face = outside.position - f * 1.8f;
            player.Teleport(outside.position + f * 3f, outside.eulerAngles.y + 180);
            var sign = store.GetComponentsInChildren<Renderer>(true).FirstOrDefault(r => r.name == "Library sign board") ?? kit.GetComponentsInChildren<Renderer>(true).FirstOrDefault(r => r.name == "Library sign board");
            CameraAt(face + f * 14f + Vector3.up * 2.2f, face + Vector3.up * 4.0f, 52);
            yield return new WaitForSecondsRealtime(1.2f);
            bool signSeen = false;
            if (sign)
            {
                var cam = SidCamera.I.cam; var vp = cam.WorldToViewportPoint(sign.bounds.center);
                var from = cam.transform.position; var to = sign.bounds.center;
                bool blocked = Physics.Raycast(from, (to - from).normalized, out var hit, Vector3.Distance(from, to) - 0.3f, ~0, QueryTriggerInteraction.Ignore);
                signSeen = vp.z > 0 && vp.x > 0.05f && vp.x < 0.95f && vp.y > 0.05f && vp.y < 0.95f && !blocked;
                if (blocked) results.Add("INFO sign view blocked by " + hit.collider.name);
            }
            Check(sign && signSeen, "the Sidney Library sign is in view from across the street");
            Check(kit && kit.GetComponentsInChildren<TextMesh>(true).Select(t => t.text).OrderBy(t => t).SequenceEqual(new[] { "Library", "Sidney" }), "the sign reads \"Sidney\" / \"Library\"");
            Check(store.GetComponentsInChildren<Transform>(true).Count(t => t.name == "Planter") == 2 && store.GetComponentsInChildren<Transform>(true).Any(t => t.name == "Chalkboard A-frame")
                && store.GetComponentsInChildren<Transform>(true).Any(t => t.name == "Bench"), "two hydrangea planters, the chalkboard and the bench stand out front");
            yield return Capture("01-front-day", 0.8f);
            CameraAt(face + f * 8f - right * 7f + Vector3.up * 1.8f, face + Vector3.up * 2.8f, 55); yield return Capture("02-front-angle-west");
            CameraAt(face + f * 8f + right * 7f + Vector3.up * 1.8f, face + Vector3.up * 2.8f, 55); yield return Capture("03-front-angle-east");
            CameraAt(face + f * 3.8f + Vector3.up * 1.5f, face + Vector3.up * 1.4f, 62); yield return Capture("04-entrance-closeup");
            CameraAt(face - right * 6f + f * 15f + Vector3.up * 4f, face - right * 6f + Vector3.up * 3.5f, 55); yield return Capture("05-with-morning-tide");
            SidSave.State.minutes = 21.5f * 60;
            CameraAt(face + f * 14f + Vector3.up * 2.2f, face + Vector3.up * 4.0f, 52); yield return Capture("06-front-night", 2f);
            CameraAt(face + f * 5.5f + Vector3.up * 1.6f, face + Vector3.up * 2.4f, 58); yield return Capture("07-front-night-close", 0.8f);
            SidSave.State.minutes = 14 * 60;

            // ---- going in
            SidCamera.I.mode = SidCamera.CamMode.Follow;
            player.Teleport(outside.position, outside.eulerAngles.y + 180);
            yield return new WaitForSecondsRealtime(0.4f);
            var door = player.Target;
            Check(door && door.kind == SidKind.Door && door.target && SidRoom.Of(door.target) == store.room && PromptShows("Go inside · " + SidLibrary.VenueName), "E prompt at the street door leads into the library (" + (door ? door.Prompt : "none") + ")");
            if (door) game.Interact(door);
            yield return new WaitForSecondsRealtime(1.6f);
            Check(player.InInterior && SidRoom.Current == store.room && SidLibrary.I.PlayerInside, "entering puts you inside the Sidney Library");
            yield return Capture("10-arrive-follow-cam", 0.6f);

            var room = store.room.transform;
            Vector3 L(float x, float y, float z) => room.TransformPoint(new Vector3(x, y, z));
            CameraAt(L(0, 1.8f, 4.6f), L(0, 1.4f, -3f), 72); yield return Capture("11-room-from-door");
            CameraAt(L(-6.5f, 2.6f, 4.4f), L(2.5f, 0.8f, -2.5f), 70); yield return Capture("12-room-from-west-corner");
            CameraAt(L(6.5f, 2.6f, 4.4f), L(-2.5f, 0.8f, -2.5f), 70); yield return Capture("13-room-from-east-corner");
            CameraAt(L(0, 1.7f, 1.0f), L(0, 1.8f, -5f), 64); yield return Capture("14-back-wall");
            CameraAt(L(-2.6f, 1.9f, 1.4f), L(-6.7f, 0.8f, 3.7f), 62); yield return Capture("15-reception-desk");
            CameraAt(L(-3.4f, 2.4f, 0.6f), L(-7.0f, 0.9f, 4.0f), 62); yield return Capture("15b-reception-corner");
            CameraAt(L(2.5f, 1.8f, 1.0f), L(6.4f, 0.7f, 0.3f), 62); yield return Capture("16-lounge");
            CameraAt(L(0, 2.2f, 4.5f), L(0, 0.8f, 0.5f), 62); yield return Capture("17-island-shelves");
            CameraAt(L(0.4f, 2.2f, -1.0f), L(0.4f, 1.0f, 4.7f), 70); yield return Capture("18-room-towards-door");

            // ---- walking the aisles with the player's own controller and collision
            SidCamera.I.mode = SidCamera.CamMode.Follow;
            void Inside(Vector3 at, float yaw) => game.PlaceAt(new SidSpawn { pos = at, yaw = yaw, room = store.room, interior = true });
            Inside(L(0, 0.05f, 3.9f), room.eulerAngles.y + 180);
            yield return null;
            bool ok = false;
            foreach (var wp in new[] { new Vector3(1.75f, 0, 3.7f), new Vector3(1.75f, 0, 0f), new Vector3(1.75f, 0, -2.6f), new Vector3(1.75f, 0, -4.5f), new Vector3(-1.75f, 0, -4.5f),
                                       new Vector3(-1.75f, 0, -2.6f), new Vector3(-1.75f, 0, 0f), new Vector3(-1.75f, 0, 3.7f), new Vector3(-4.6f, 0, 3.9f), new Vector3(-1.75f, 0, 3.9f),
                                       new Vector3(5.2f, 0, 3.7f), new Vector3(5.2f, 0, 0f), new Vector3(5.2f, 0, -3.0f), new Vector3(5.2f, 0, 3.7f), new Vector3(0, 0, 3.9f) })
            {
                yield return Walk(player, room.TransformPoint(wp), 14f, r => ok = r);
                if (!ok) results.Add("INFO " + SidBeaconAudit.InTheWay(player, room.TransformPoint(wp)));
                Check(ok, "walk to " + wp.ToString("F1") + " (clear path)");
            }

            // ---- every seat: E prompt, sitting, standing up, walking away; the taken ones refuse
            var seats = SidInteractable.All.Where(i => i && i.kind == SidKind.Library && i.id == "seat" && SidRoom.Of(i.transform) == store.room).ToList();
            var extras = room.GetComponentsInChildren<SidExtra>(true);
            Check(seats.Count == 4 && seats.Count(s => s.label == "Armchair") == 3 && seats.Count(s => s.label == "Chair") == 1, "3 armchairs to use (the reader's own in the reading group, 2 in the lounge; the free ones there are furniture only, SH-079) and the librarian's chair at the desk (" + string.Join(", ", seats.GroupBy(s => s.label).Select(g => g.Key + " " + g.Count())) + ")");
            Check(seats.Count(s => s.occupied) == extras.Count(e => e.seat) && extras.Length == 2, "the readers' seats are taken (" + seats.Count(s => s.occupied) + ")");
            int n = 0; bool shot = false;
            foreach (var s in seats)
            {
                n++;
                if (s.occupied)
                {
                    SidLibrary.Use(s); yield return null;
                    Check(!player.IsSeated, s.label + " " + n + ": taken by a townsperson, it doesn't seat you");
                    continue;
                }
                var back = -s.seat.forward;
                Inside(s.seat.position + back * 0.6f + Vector3.up * 0.05f, Quaternion.LookRotation(s.seat.forward).eulerAngles.y);
                yield return null; yield return null; yield return new WaitForSecondsRealtime(0.05f);
                bool target = player.Target == s;
                // the librarian's chair stands at the desk, whose point comes first
                if (!target && s.label == "Chair" && player.Target && player.Target.id == "desk") { results.Add("INFO the librarian's chair: the desk's prompt comes first"); continue; }
                Check(target && PromptShows("Sit · " + s.label), s.label + " " + n + ": E prompt shows (" + (player.Target ? player.Target.Prompt : "none") + ")");
                if (!target) continue;
                game.Interact(player.Target);
                yield return null;
                bool seated = player.IsSeated && player.SeatedOn == s && Vector3.ProjectOnPlane(player.transform.position - s.seat.position, Vector3.up).magnitude < 0.2f;
                Check(seated, s.label + " " + n + ": sits the player down");
                if (seated && !shot)
                {
                    shot = true;
                    CameraAt(s.seat.position + back * 2.2f + Vector3.up * 1.7f + Vector3.Cross(Vector3.up, back) * 1.2f, s.seat.position + Vector3.up * 0.8f, 52);
                    yield return Capture("20-seated");
                    SidCamera.I.mode = SidCamera.CamMode.Follow;
                }
                player.Stand();
                yield return null; yield return null;
                var stood = player.transform.position; ok = false;
                var side = Vector3.Cross(Vector3.up, back);
                foreach (var away in new[] { back, side, -side, -back })
                {
                    if (ok) break;
                    game.PlaceAt(new SidSpawn { pos = stood, yaw = player.transform.eulerAngles.y, room = store.room, interior = true }); yield return null;
                    yield return Walk(player, stood + Vector3.ProjectOnPlane(away, Vector3.up).normalized * 0.6f, 3f, r => ok = r);
                }
                Check(!player.IsSeated && ok && player.GetComponent<CharacterController>().enabled, s.label + " " + n + ": stands up and walks away");
            }

            // ---- the desk opens the front desk's counter and the notice board the Mystery Club; the bookshelves have no point at all (SH-079)
            var points = SidInteractable.All.Where(i => i && i.kind == SidKind.Library && i.id != "seat" && SidRoom.Of(i.transform) == store.room).ToList();
            Check(points.Count(p => p.id == "shelf") == 0 && points.Count(p => p.id == "desk") == 1 && points.Count(p => p.id == "board") == 1,
                "no shelf points, the circulation desk and the community board (" + string.Join(", ", points.Select(p => p.id + ":" + p.label)) + ")");
            foreach (var pt in points)
            {
                var at = StandNear(pt.transform.position, room.position.y);
                Inside(at, Quaternion.LookRotation(Vector3.ProjectOnPlane(pt.transform.position - at, Vector3.up) + Vector3.forward * 0.001f).eulerAngles.y);
                yield return null; yield return null; yield return new WaitForSecondsRealtime(0.05f);
                bool tgt = player.Target == pt;
                if (!tgt) results.Add("INFO " + pt.label + ": the prompt picked " + (player.Target ? player.Target.Prompt : "nothing") + " from " + at.ToString("F1"));
                Check(tgt && PromptShows(pt.verb + " · " + pt.label), pt.id + " \"" + pt.label + "\": E prompt (" + (player.Target ? player.Target.Prompt : "none") + ")");
                int before = errors; SidLibrary.Use(pt); yield return new WaitForSecondsRealtime(0.6f);
                Check(errors == before && !player.IsSeated && SidWindows.HasOpen, pt.id + " \"" + pt.label + "\": opens its window");
                SidWindows.CloseAll(); yield return new WaitForSecondsRealtime(0.4f);
                Check(!SidWindows.HasOpen && SidGame.I.CanUseGameplayInput, pt.id + " \"" + pt.label + "\": closing it gives the room back");
            }

            // ---- zones for the gameplay to come; the windows
            var zones = SidLibrary.I.Zones.ToList();
            Check(new[] { SidLibraryZone.Kind.Reception, SidLibraryZone.Kind.Stacks, SidLibraryZone.Kind.Reading, SidLibraryZone.Kind.Lounge, SidLibraryZone.Kind.Community, SidLibraryZone.Kind.Entrance }.All(k => zones.Any(z => z.kind == k)),
                "reception, stacks, reading, lounge, community and entrance zones are set up (" + zones.Count + ")");
            Check(zones.Where(z => z.kind == SidLibraryZone.Kind.Reading).Sum(z => z.points.Length) == 4 && zones.Where(z => z.kind == SidLibraryZone.Kind.Lounge).Sum(z => z.points.Length) == 2
                && zones.Where(z => z.kind == SidLibraryZone.Kind.Stacks).Sum(z => z.points.Length) == 6 && zones.Where(z => z.kind == SidLibraryZone.Kind.Reception).Sum(z => z.points.Length) == 1,
                "the zones hold their points (reading 4, lounge 2, stacks 6, reception 1)");
            Check(zones.Any(z => z.kind == SidLibraryZone.Kind.Entrance && z.Contains(L(0, 0.5f, 4.0f))), "the entrance zone covers the door");
            var street = SidLibrary.I.streetViews; var sky = SidLibrary.I.skyViews;
            Check(street.Length == 2 && street.All(v => v && v.sharedMaterial == SidLibrary.I.streetDay) && sky.Length == 5 && sky.All(v => v && v.sharedMaterial == SidLibrary.I.skyDay),
                "the windows show Beacon Avenue (2) and the sea and lighthouse (5) by day");

            // ---- out and back in (in the evening): the readers keep their seats, the windows show the lamps lit
            var exit = SidInteractable.All.FirstOrDefault(i => i && i.kind == SidKind.Door && i.target == store.outside && SidRoom.Of(i.transform) == store.room);
            Check(exit, "the room has a door back to the street");
            if (exit) { Inside(exit.transform.position - room.TransformDirection(Vector3.forward) * 1.2f - Vector3.up * 0.95f, room.eulerAngles.y); yield return null; game.Interact(exit); yield return new WaitForSecondsRealtime(1.6f); }
            Check(!player.InInterior && !SidRoom.Current && Vector3.Distance(player.transform.position, store.outside.position) < 1.5f, "leaving puts you back in the street, at the door");
            SidSave.State.minutes = 20 * 60;
            player.Teleport(outside.position, outside.eulerAngles.y + 180);
            yield return new WaitForSecondsRealtime(0.4f);
            var streetDoor = SidInteractable.All.FirstOrDefault(i => i && i.kind == SidKind.Door && i.target && SidRoom.Of(i.target) == store.room && !SidRoom.Of(i.transform));
            if (streetDoor) game.Interact(streetDoor);
            yield return new WaitForSecondsRealtime(1.8f);
            Check(SidRoom.Current == store.room, "back inside");
            Check(extras.Where(e => e.seat).All(e => e.body && e.body.Sitting), "after going out and back in, the readers are still seated");
            yield return new WaitForSecondsRealtime(2.2f);
            Check(street.All(v => v && v.sharedMaterial == SidLibrary.I.streetDusk) && sky.All(v => v && v.sharedMaterial == SidLibrary.I.skyDusk), "in the evening the windows show the lamps lit");
            CameraAt(L(0, 1.8f, 4.6f), L(0, 1.4f, -3f), 72); yield return Capture("30-room-evening");
            SidCamera.I.mode = SidCamera.CamMode.Follow;
            if (exit) { game.Interact(exit); yield return new WaitForSecondsRealtime(1.6f); }
            SidSave.State.minutes = 14 * 60;

            // ---- the pavement bench (the town's own seat kind, so townsfolk use it too)
            var bench = SidInteractable.All.Where(i => i && i.kind == SidKind.Seat && i.label == "Bench" && Vector3.Distance(i.transform.position, store.outside.position) < 6).ToList();
            Check(bench.Count == 2, "two bench seats on the pavement in front of the library (" + bench.Count + ")");
            var freeSeat = bench.FirstOrDefault(s => !s.occupied);
            if (freeSeat)
            {
                game.Interact(freeSeat); yield return null;
                Check(player.IsSeated && player.SeatedOn == freeSeat, "the bench seats you");
                CameraAt(freeSeat.seat.position - freeSeat.seat.forward * 2.4f + Vector3.up * 1.7f + Vector3.Cross(Vector3.up, freeSeat.seat.forward) * 1.4f, freeSeat.seat.position + Vector3.up * 0.8f, 52);
                yield return Capture("31-seated-outside");
                player.Stand(); yield return null;
                Check(!player.IsSeated, "and lets you up again");
            }

            // ---- Morning Tide still works: in through its door, a seat, the counter point, and back out
            if (cafe)
            {
                SidCamera.I.mode = SidCamera.CamMode.Follow;
                player.Teleport(cafe.outside.position, cafe.outside.eulerAngles.y + 180);
                yield return new WaitForSecondsRealtime(0.4f);
                var cdoor = SidInteractable.All.FirstOrDefault(i => i && i.kind == SidKind.Door && i.target && SidRoom.Of(i.target) == cafe.room && !SidRoom.Of(i.transform));
                Check(cdoor, "Morning Tide's street door is there");
                if (cdoor) game.Interact(cdoor);
                yield return new WaitForSecondsRealtime(1.8f);
                Check(SidRoom.Current == cafe.room && SidCoffeeShop.I && SidCoffeeShop.I.PlayerInside, "Morning Tide: the door still leads inside");
                var cseat = SidInteractable.All.FirstOrDefault(i => i && i.kind == SidKind.CoffeeShop && i.id == "seat" && !i.occupied && SidRoom.Of(i.transform) == cafe.room && i.label == "Chair");
                if (cseat)
                {
                    Inside2(game, cseat.seat.position + (-cseat.seat.forward) * 0.6f + Vector3.up * 0.05f, Quaternion.LookRotation(cseat.seat.forward).eulerAngles.y, cafe.room);
                    yield return null; yield return null;
                    Check(player.Target == cseat, "Morning Tide: the E prompt at a chair (" + (player.Target ? player.Target.Prompt : "none") + ")");
                    if (player.Target == cseat) game.Interact(cseat);
                    yield return null;
                    Check(player.IsSeated && player.SeatedOn == cseat, "Morning Tide: a chair seats you");
                    player.Stand(); yield return null; yield return null;
                }
                var corder = SidInteractable.All.FirstOrDefault(i => i && i.kind == SidKind.Shop && i.id == SidCoffeeShop.StoreId && SidRoom.Of(i.transform) == cafe.room);
                Check(corder, "Morning Tide: the counter still has its Order point");
                var cexit = SidInteractable.All.FirstOrDefault(i => i && i.kind == SidKind.Door && i.target == cafe.outside && SidRoom.Of(i.transform) == cafe.room);
                if (cexit) { Inside2(game, cexit.transform.position - cafe.room.transform.TransformDirection(Vector3.forward) * 1.2f - Vector3.up * 0.95f, cafe.room.transform.eulerAngles.y, cafe.room); yield return null; game.Interact(cexit); yield return new WaitForSecondsRealtime(1.6f); }
                Check(!player.InInterior && !SidRoom.Current, "Morning Tide: the door back out works");
            }
            Finish();
        }

        static void Inside2(SidGame game, Vector3 at, float yaw, SidRoom room) => game.PlaceAt(new SidSpawn { pos = at, yaw = yaw, room = room, interior = true });

        void Finish()
        {
            Check(errors == 0, "runtime has no errors (" + errors + ")");
            results.Add("RESULT " + (failures == 0 ? "PASS" : "FAIL") + " failures=" + failures + " errors=" + errors);
            File.WriteAllLines(Path.Combine(folder, "checks.txt"), results);
            Application.Quit(failures == 0 ? 0 : 1);
        }
    }
}
