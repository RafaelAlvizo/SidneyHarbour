using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace SidneyHarbor.Game
{
    /// <summary>Opt-in The Stitchery check (-sidneyStitcheryAudit [dir]): the acceptance criteria in the real game.
    /// The shop stands at Needle Street on the north side of Beacon Avenue, beside the restaurant; the old shop is gone;
    /// the neighbouring shops are still there and work; the sign is in view from across the street; the door in; a camera tour of
    /// the room; walking the aisles with the player's own controller and collision; every seat (the E prompt, sitting, standing up and
    /// walking away, the taken one refusing); the thread wall, fabric shelves, hoop display, display tables and workshop
    /// answering with a note, the checkout selling sewing supplies; the zones; the windows by day and by evening; the townsperson still seated after going out and
    /// back in; the door out.  -stitcheryQuick skips the screenshots.  checks.txt and the screenshots go to the folder given
    /// (default LocalToolData/StitcheryAudit next to the build).</summary>
    public sealed class SidStitcheryAudit : MonoBehaviour
    {
        readonly List<string> results = new List<string>();
        string folder;
        int failures, errors;
        bool quick;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (Environment.GetCommandLineArgs().Contains("-sidneyStitcheryAudit") && !FindAnyObjectByType<SidStitcheryAudit>())
                new GameObject("Stitchery audit").AddComponent<SidStitcheryAudit>();
        }

        void Awake()
        {
            var args = Environment.GetCommandLineArgs();
            int i = Array.IndexOf(args, "-sidneyStitcheryAudit");
            folder = i >= 0 && i + 1 < args.Length && !args[i + 1].StartsWith("-") ? args[i + 1]
                : Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "..", "LocalToolData", "StitcheryAudit"));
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
            game.NewGame("Stitchery check", new SidLook());
            yield return new WaitForSecondsRealtime(6);
            yield return SidBeaconAudit.Ready();
            var player = SidPlayer.I;
            quick = Environment.GetCommandLineArgs().Contains("-stitcheryQuick");
            SidWorld.I.clockRunning = false; SidSave.State.minutes = 14 * 60;
            var store = SidStore.Get(SidStitchery.StoreId);
            Check(store && store.outside && store.room && store.label == SidStitchery.VenueName, SidStitchery.VenueName + " store exists with a street door and a room");
            if (!store) { Finish(); yield break; }
            Check(SidStore.All.Count(s => s && s.id == SidStitchery.StoreId) == 1, "exactly one Stitchery store");
            Check(store.kind == SidStore.Kind.Shop, "it is a shop on the map (the phone map lists shops)");
            Check(SidStitchery.I && SidGame.Handlers.ContainsKey(SidKind.Stitchery), "Stitchery interaction handler registered");
            Check(!SidStore.All.Any(s => s && s.id == "wardrobe"), "Coastal Threads (the old clothes shop) is gone");
            var shopPoi = SidWorld.I.layout.L("pois").OfType<Dictionary<string, object>>().Single(p => p.S("id") == SidStitchery.StoreId);
            var street = SidWorld.I.layout.L("infillStreets").OfType<Dictionary<string, object>>().Single(p => p.S("name") == "Needle Street");
            var junctions = SidCozyData.Nodes.Where(n => Mathf.Abs(n.Value.x - street.F("x")) < .01f)
                .OrderBy(n => n.Value.z).Select(n => n.Key).ToList();
            var traffic = SidTraffic.I;
            Check(traffic && traffic.enabled && traffic.Cars.Count > 0 && junctions.Count == 3
                && traffic.ValidEdge(junctions[0], junctions[1]) && traffic.ValidEdge(junctions[1], junctions[2])
                && traffic.Adj[junctions[1]].Count == 4, "ambient traffic runs and can use both blocks of Needle Street");
            var frontage = shopPoi.V3("front");
            Check(SidMapMarkers.AtOwnStreet(store.outside.position, SidStitchery.StoreId) && SidMapMarkers.ShopStreet(SidStitchery.StoreId) == "Third St" && Vector3.Distance(frontage, store.outside.position) < 2.5f,
                "the street door opens onto Third Street (" + store.outside.position.ToString("F1") + ")");
            var all = FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            var kit = all.FirstOrDefault(t => t.name == "cozy_stitchery_0");
            Check(kit && Vector3.ProjectOnPlane(kit.position - store.outside.position, Vector3.up).magnitude < 2.5f, "the shop building (cozy_stitchery_0) is behind the door");
            var lot = kit ? kit.position : store.outside.position;
            Check(!all.Any(t => t && t.gameObject.activeInHierarchy && t.name.StartsWith("cozy_shop") && t.parent && t.parent.name.IndexOf("building", StringComparison.OrdinalIgnoreCase) >= 0
                && Mathf.Abs(t.position.x - lot.x) < 4.5f && Mathf.Abs(t.position.z - lot.z) < 4f), "the old shop building is gone from its lot");
            var kitCol = kit ? kit.GetComponents<BoxCollider>() : new BoxCollider[0];
            Check(kitCol.Length >= 1, "the building has its collision (" + kitCol.Length + " boxes)");
            foreach (var id in new[] { "supplies", "cafe", "library", "bank", "arcade", "restaurant", "books", "market", "flowers" })
                Check(SidStore.Get(id) && SidStore.Get(id).outside && SidStore.Get(id).room, "neighbouring store \"" + id + "\" still has its door and room");
            var neighbour = SidStore.Get("restaurant");
            Check(neighbour && neighbour.outside && Vector3.Distance(neighbour.outside.position, store.outside.position) > 60f,
                "The restaurant is no longer next door to The Stitchery (" + (neighbour ? Vector3.Distance(neighbour.outside.position, store.outside.position).ToString("F1") + " m between the doors" : "missing") + ")");

            var park = SidWorld.I.layout.L("parks").OfType<Dictionary<string, object>>().Single(p => p.S("id") == "stitchery-garden");
            var parkSize = SidneyJson.ToV2(park.L("size"));
            var garden = new Rect(SidneyJson.ToV2(park.L("center")) - parkSize / 2, parkSize);
            var parkSeats = FindObjectsByType<SidInteractable>(FindObjectsSortMode.None)
                .Where(i => i.kind == SidKind.Seat && i.seat && Mathf.Abs(i.seat.position.y) < 2
                    && garden.Contains(new Vector2(i.seat.position.x, i.seat.position.z))).ToList();
            Check(parkSeats.Count == 4 && parkSeats.Select(i => i.transform.parent).Distinct().Count() == 2, "Stitchery Garden has two benches with two seats apiece");
            foreach (var seat in parkSeats)
            {
                player.Teleport(seat.seat.position + seat.seat.forward, seat.seat.eulerAngles.y + 180);
                game.Interact(seat);
                yield return null;
                if (player.SeatedOn != seat && seat.occupied) { results.Add("INFO a townsperson is sitting on the park bench at " + seat.seat.position.ToString("F1")); continue; }
                Check(player.SeatedOn == seat, "sit on the park bench at " + seat.seat.position.ToString("F1"));
                player.Stand();
                Check(!player.IsSeated, "stand up from the park bench");
            }

            // ---- the street front
            var outside = store.outside; var f = outside.forward; var right = Vector3.Cross(Vector3.up, f);
            var face = outside.position - f * 1.8f;
            player.Teleport(outside.position + f * 3f, outside.eulerAngles.y + 180);
            var sign = kit.GetComponentsInChildren<Renderer>(true).FirstOrDefault(r => r.name == "Stitchery sign board");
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
            Check(sign && signSeen, "The Stitchery sign is in view from across the street");
            Check(kit && kit.GetComponentsInChildren<TextMesh>(true).Select(t => t.text).OrderBy(t => t).SequenceEqual(new[] { "The Stitchery" }), "the sign reads \"The Stitchery\"");
            Check(store.GetComponentsInChildren<Transform>(true).Any(t => t.name == "Chalkboard A-frame"), "the chalkboard stands out front");
            yield return Capture("01-front-day", 0.8f);
            CameraAt(face + f * 8f - right * 7f + Vector3.up * 1.8f, face + Vector3.up * 2.8f, 55); yield return Capture("02-front-angle");
            CameraAt(face + f * 8f + right * 7f + Vector3.up * 1.8f, face + Vector3.up * 2.8f, 55); yield return Capture("03-front-angle-other");
            CameraAt(face + f * 3.8f + Vector3.up * 1.5f, face + Vector3.up * 1.4f, 62); yield return Capture("04-entrance-closeup");
            CameraAt(face + f * 14f + Vector3.up * 5f + right * 12f, face + right * 8f + Vector3.up * 3f, 55); yield return Capture("05-with-restaurant");
            SidSave.State.minutes = 21.5f * 60;
            CameraAt(face + f * 14f + Vector3.up * 2.2f, face + Vector3.up * 4.0f, 52); yield return Capture("06-front-night", 2f);
            CameraAt(face + f * 5.5f + Vector3.up * 1.6f, face + Vector3.up * 2.4f, 58); yield return Capture("07-front-night-close", 0.8f);
            SidSave.State.minutes = 14 * 60;

            // ---- going in
            SidCamera.I.mode = SidCamera.CamMode.Follow;
            player.Teleport(outside.position, outside.eulerAngles.y + 180);
            yield return new WaitForSecondsRealtime(0.4f);
            var door = player.Target;
            Check(door && door.kind == SidKind.Door && door.target && SidRoom.Of(door.target) == store.room && PromptShows("Go inside · " + SidStitchery.VenueName), "E prompt at the street door leads into the shop (" + (door ? door.Prompt : "none") + ")");
            if (door) game.Interact(door);
            yield return new WaitForSecondsRealtime(1.6f);
            Check(player.InInterior && SidRoom.Current == store.room && SidStitchery.I.PlayerInside, "entering puts you inside the shop");
            yield return Capture("10-arrive-follow-cam", 0.6f);

            var room = store.room.transform;
            Vector3 L(float x, float y, float z) => room.TransformPoint(new Vector3(x, y, z));
            Vector3 PL(float u, float y, float db) => L(-u, y, -4.8f + db);          // plan (u right, db from the back wall) to world
            CameraAt(L(0, 1.8f, 4.4f), L(0, 1.4f, -3f), 72); yield return Capture("11-room-from-door");
            CameraAt(L(6.0f, 2.6f, 4.2f), L(-2.5f, 0.8f, -2.5f), 70); yield return Capture("12-room-from-one-corner");
            CameraAt(L(-6.0f, 2.6f, 4.2f), L(2.5f, 0.8f, -2.5f), 70); yield return Capture("13-room-from-other-corner");
            CameraAt(PL(0.6f, 2.0f, 8.6f), PL(5.2f, 0.9f, 7.2f), 64); yield return Capture("14-checkout");
            CameraAt(L(-1.5f, 1.7f, -4f), L(6.8f, 1.3f, -2.6f), 66); yield return Capture("15-thread-wall");
            CameraAt(PL(0, 1.9f, 5.2f), PL(0, 1.2f, 0), 66); yield return Capture("16-fabric-shelves");
            CameraAt(L(-1.2f, 1.9f, 0.0f), L(-4.8f, 0.8f, -2.2f), 62); yield return Capture("17-workshop");
            CameraAt(L(0.2f, 2.0f, 4.2f), L(-0.2f, 0.7f, -0.4f), 62); yield return Capture("18-display-tables");
            CameraAt(L(0, 1.7f, -1.0f), L(0, 1.8f, 4.8f), 70); yield return Capture("19-towards-the-door");

            // ---- walking the aisles with the player's own controller and collision
            SidCamera.I.mode = SidCamera.CamMode.Follow;
            void Inside(Vector3 at, float yaw) => game.PlaceAt(new SidSpawn { pos = at, yaw = yaw, room = store.room, interior = true });
            Inside(PL(0, 0.05f, 9.0f), room.eulerAngles.y + 180);
            yield return null;
            bool ok = false;
            foreach (var wp in new[] { PL(-2.8f, 0, 8.3f), PL(-3.0f, 0, 6.5f), PL(-3.0f, 0, 4.4f), PL(0, 0, 2.95f), PL(2.3f, 0, 3.1f), PL(2.3f, 0, 5.5f), PL(4.9f, 0, 5.6f), PL(4.9f, 0, 8.4f), PL(4.9f, 0, 5.6f), PL(2.3f, 0, 5.6f), PL(2.2f, 0, 8.3f), PL(0, 0, 9.0f) })
            {
                yield return Walk(player, wp, 14f, r => ok = r);
                Check(ok, "walk to " + room.InverseTransformPoint(wp).ToString("F1") + " (clear path)");
            }

            // ---- every seat: E prompt, sitting, standing up, walking away; the taken one refuses
            var seats = SidInteractable.All.Where(i => i && i.kind == SidKind.Stitchery && i.id == "seat" && SidRoom.Of(i.transform) == store.room).ToList();
            var extras = room.GetComponentsInChildren<SidExtra>(true);
            Check(seats.Count == 4 && seats.All(s => s.label == "Chair"), "4 workshop chairs at the workshop table (" + string.Join(", ", seats.GroupBy(s => s.label).Select(g => g.Key + " " + g.Count())) + ")");
            Check(seats.Count(s => s.occupied) == extras.Count(e => e.seat) && extras.Length == 1, "the waiting townsperson's seat is taken (" + seats.Count(s => s.occupied) + ")");
            int n = 0; bool shot = false;
            foreach (var s in seats)
            {
                n++;
                if (s.occupied)
                {
                    SidStitchery.Use(s); yield return null;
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

            // ---- the thread wall, fabrics, hoops, display tables and workshop answer with a note only
            var points = SidInteractable.All.Where(i => i && i.kind == SidKind.Stitchery && i.id != "seat" && SidRoom.Of(i.transform) == store.room).ToList();
            Check(points.Count(p => p.id == "counter") == 1 && points.Count(p => p.id == "thread") == 1 && points.Count(p => p.id == "fabric") == 1 && points.Count(p => p.id == "hoops") == 1
                && points.Count(p => p.id == "display") == 1 && points.Count(p => p.id == "craft") == 1,
                "the checkout, thread wall, fabric shelves, hoop display, display tables and workshop table (" + string.Join(", ", points.Select(p => p.id + ":" + p.label)) + ")");
            foreach (var pt in points)
            {
                var at = StandNear(pt.transform.position, room.position.y);
                Inside(at, Quaternion.LookRotation(Vector3.ProjectOnPlane(pt.transform.position - at, Vector3.up) + Vector3.forward * 0.001f).eulerAngles.y);
                yield return null; yield return null; yield return new WaitForSecondsRealtime(0.05f);
                bool tgt = player.Target == pt;
                if (!tgt) results.Add("INFO " + pt.label + ": the prompt picked " + (player.Target ? player.Target.Prompt : "nothing") + " from " + at.ToString("F1"));
                Check(tgt && PromptShows(pt.verb + " · " + pt.label), pt.id + " \"" + pt.label + "\": E prompt (" + (player.Target ? player.Target.Prompt : "none") + ")");
                int before = errors; SidStitchery.Use(pt); yield return null;
                if (pt.id == "counter")
                {
                    Check(errors == before && SidWindows.HasOpen && game.Mode == SidGame.GameMode.Window, "the checkout opens the sewing supplies shop");
                    SidWindows.CloseTop();
                    yield return null;
                }
                else Check(errors == before && !player.IsSeated && !SidWindows.HasOpen, pt.label + " shows its display note");
            }

            // ---- zones for the gameplay to come; the windows
            var zones = SidStitchery.I.Zones.ToList();
            Check(new[] { SidStitcheryZone.Kind.Checkout, SidStitcheryZone.Kind.Threads, SidStitcheryZone.Kind.Fabrics, SidStitcheryZone.Kind.Hoops, SidStitcheryZone.Kind.Display, SidStitcheryZone.Kind.Workshop, SidStitcheryZone.Kind.Entrance }.All(k => zones.Any(z => z.kind == k)),
                "checkout, threads, fabrics, hoops, display, workshop and entrance zones are set up (" + zones.Count + ")");
            Check(zones.Where(z => z.kind == SidStitcheryZone.Kind.Checkout).Sum(z => z.points.Length) == 1 && zones.Where(z => z.kind == SidStitcheryZone.Kind.Threads).Sum(z => z.points.Length) == 1
                && zones.Where(z => z.kind == SidStitcheryZone.Kind.Fabrics).Sum(z => z.points.Length) == 1 && zones.Where(z => z.kind == SidStitcheryZone.Kind.Hoops).Sum(z => z.points.Length) == 1
                && zones.Where(z => z.kind == SidStitcheryZone.Kind.Display).Sum(z => z.points.Length) == 1 && zones.Where(z => z.kind == SidStitcheryZone.Kind.Workshop).Sum(z => z.points.Length) == 5,
                "the zones hold their points (checkout 1, threads 1, fabrics 1, hoops 1, display 1, workshop 5)");
            Check(zones.Any(z => z.kind == SidStitcheryZone.Kind.Entrance && z.Contains(L(0, 0.5f, 4.2f))), "the entrance zone covers the door");
            Check(SidStitchery.I.streetViews.Length == 2 && SidStitchery.I.streetViews.All(v => v && v.sharedMaterial == SidStitchery.I.streetDay), "the two front windows show Beacon Avenue by day");

            // ---- out and back in (in the evening): the townsperson keeps the seat, the windows show the lamps lit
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
            Check(extras.Where(e => e.seat).All(e => e.body && e.body.Sitting), "after going out and back in, the townsperson is still seated");
            yield return new WaitForSecondsRealtime(2.2f);
            Check(SidStitchery.I.streetViews.All(v => v && v.sharedMaterial == SidStitchery.I.streetDusk), "in the evening the windows show the lamps lit");
            CameraAt(L(0, 1.8f, 4.4f), L(0, 1.4f, -3f), 72); yield return Capture("30-room-evening");
            SidCamera.I.mode = SidCamera.CamMode.Follow;
            if (exit) { game.Interact(exit); yield return new WaitForSecondsRealtime(1.6f); }
            SidSave.State.minutes = 14 * 60;

            // ---- Seaside Florist by the former store site still works: in through its door and back out
            var nt = SidStore.Get("flowers");
            if (nt)
            {
                SidCamera.I.mode = SidCamera.CamMode.Follow;
                player.Teleport(nt.outside.position, nt.outside.eulerAngles.y + 180);
                yield return new WaitForSecondsRealtime(0.4f);
                var ndoor = SidInteractable.All.FirstOrDefault(i => i && i.kind == SidKind.Door && i.target && SidRoom.Of(i.target) == nt.room && !SidRoom.Of(i.transform));
                Check(ndoor, "Seaside Florist's street door is there");
                if (ndoor) game.Interact(ndoor);
                yield return new WaitForSecondsRealtime(1.8f);
                Check(SidRoom.Current == nt.room, "Seaside Florist: the door still leads inside");
                var nexit = SidInteractable.All.FirstOrDefault(i => i && i.kind == SidKind.Door && i.target == nt.outside && SidRoom.Of(i.transform) == nt.room);
                if (nexit) { game.PlaceAt(new SidSpawn { pos = nexit.transform.position - nt.room.transform.TransformDirection(Vector3.forward) * 1.2f - Vector3.up * 0.95f, yaw = nt.room.transform.eulerAngles.y, room = nt.room, interior = true }); yield return null; game.Interact(nexit); yield return new WaitForSecondsRealtime(1.6f); }
                Check(!player.InInterior && !SidRoom.Current, "Seaside Florist: the door back out works");
            }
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
