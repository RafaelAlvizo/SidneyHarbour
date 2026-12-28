using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace SidneyHarbor.Game
{
    /// <summary>Opt-in coffee shop check (-sidneyCafeAudit [dir]): the acceptance criteria in the real game.
    /// Morning Tide Coffee House stands where Beacon Bakery was on Beacon Avenue (same store id, so Rosa and the counter
    /// shift carry on); the sign faces the street and is in view; the street front by day and by night; the door in (and
    /// the bell); a camera tour of the room; walking every aisle (the player's own controller and collision); every seat
    /// inside and out: the E prompt, sitting, standing up and walking away, the taken ones refusing; the pastry case and
    /// the menu board; ordering at the counter; the zones; the street in the windows by day and by evening; the townsfolk
    /// still seated after going out and back in; the door out.  -cafeQuick skips the screenshots.  checks.txt and the
    /// screenshots go to the folder given (default LocalToolData/CafeAudit next to the build).</summary>
    public sealed class SidCafeAudit : MonoBehaviour
    {
        readonly List<string> results = new List<string>();
        string folder;
        int failures, errors;
        bool quick;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (Environment.GetCommandLineArgs().Contains("-sidneyCafeAudit") && !FindAnyObjectByType<SidCafeAudit>())
                new GameObject("Coffee shop audit").AddComponent<SidCafeAudit>();
        }

        void Awake()
        {
            var args = Environment.GetCommandLineArgs();
            int i = Array.IndexOf(args, "-sidneyCafeAudit");
            folder = i >= 0 && i + 1 < args.Length && !args[i + 1].StartsWith("-") ? args[i + 1]
                : Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "..", "LocalToolData", "CafeAudit"));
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

        IEnumerator Run()
        {
            yield return new WaitForSecondsRealtime(5);
            var game = SidGame.I;
            game.NewGame("Coffee shop check", new SidLook());
            yield return new WaitForSecondsRealtime(6);
            yield return SidBeaconAudit.Ready();
            var player = SidPlayer.I;
            quick = Environment.GetCommandLineArgs().Contains("-cafeQuick");
            SidWorld.I.clockRunning = false; SidSave.State.minutes = 14 * 60;
            var store = SidStore.Get(SidCoffeeShop.StoreId);
            Check(store && store.outside && store.room && store.label == SidCoffeeShop.VenueName, SidCoffeeShop.VenueName + " store exists with a street door and a room");
            if (!store) { Finish(); yield break; }
            Check(SidStore.All.Count(s => s && s.id == SidCoffeeShop.StoreId) == 1 && !SidStore.All.Any(s => s && s.label == "Beacon Bakery"), "Beacon Bakery is gone: the coffee shop took its place (one \"cafe\" store)");
            Check(SidMapMarkers.AtOwnStreet(store.outside.position, SidCoffeeShop.StoreId) && SidMapMarkers.ShopStreet(SidCoffeeShop.StoreId) == "Bevan Ave", "it stands on Bevan Avenue, by the pier (" + store.outside.position.ToString("F1") + ")");
            var kit = FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None).FirstOrDefault(t => t.name == "cozy_cafe_0");
            Check(kit && Vector3.ProjectOnPlane(kit.position - store.outside.position, Vector3.up).magnitude < 2.5f, "the coffee shop building (cozy_cafe_0) is behind the door");
            Check(store.keeperSpot && SidCast.ForShop(SidCoffeeShop.StoreId) != null, "Rosa still keeps the counter (keeper spot set)");
            Check(SidGame.Handlers.ContainsKey(SidKind.CoffeeShop) && SidCoffeeShop.I, "coffee shop interaction handler registered");
            Check(SidCatalog.Shop(SidCoffeeShop.StoreId).Count() == 4, "the counter's menu is the bakery's (coffee, London fog, scone, sourdough)");

            // ---- the street front
            var outside = store.outside; var f = outside.forward; var right = Vector3.Cross(Vector3.up, f);
            var face = outside.position - f * 1.8f;
            player.Teleport(outside.position + f * 3f, outside.eulerAngles.y + 180);
            var sign = store.GetComponentsInChildren<Renderer>(true).FirstOrDefault(r => r.name == "Sign face");
            CameraAt(face + f * 14f + Vector3.up * 2.2f, face + Vector3.up * 4.0f, 52);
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
            Check(sign && signSeen, "the Morning Tide sign faces the street and is in view from across the street");
            Check(store.GetComponentsInChildren<Transform>(true).Count(t => t.name == "Bistro table") == 2 && store.GetComponentsInChildren<Transform>(true).Any(t => t.name == "Chalkboard A-frame")
                && store.GetComponentsInChildren<Transform>(true).Count(t => t.name == "Planter") == 2, "two bistro sets, the chalkboard and the hydrangea planters stand out front");
            yield return Capture("01-front-day", 0.8f);
            CameraAt(face + f * 8f - right * 7f + Vector3.up * 1.8f, face + Vector3.up * 2.8f, 55); yield return Capture("02-front-angle-day");
            CameraAt(face + f * 8f + right * 7f + Vector3.up * 1.8f, face + Vector3.up * 2.8f, 55); yield return Capture("03-front-angle-day-2");
            CameraAt(face + f * 3.8f + Vector3.up * 1.5f, face + Vector3.up * 1.4f, 62); yield return Capture("04-entrance-closeup");
            CameraAt(face + f * 2.4f + right * 3.2f + Vector3.up * 1.5f, face + right * 3.6f + Vector3.up * 1.4f, 55); yield return Capture("05-display-window");
            CameraAt(face + f * 4.0f - right * 4.2f + Vector3.up * 1.4f, face + f * 1.5f + right * 3.4f + Vector3.up * 0.6f, 55); yield return Capture("06-bistro-set");
            SidSave.State.minutes = 21.5f * 60;
            CameraAt(face + f * 14f + Vector3.up * 2.2f, face + Vector3.up * 4.0f, 52); yield return Capture("07-front-night", 2f);
            CameraAt(face + f * 8f + right * 7f + Vector3.up * 1.8f, face + Vector3.up * 2.8f, 55); yield return Capture("08-front-angle-night");
            SidSave.State.minutes = 14 * 60;

            // ---- going in
            SidCamera.I.mode = SidCamera.CamMode.Follow;
            // the clock went back to the afternoon, so Rosa walks to work past this door: let anybody on the doorstep go by first
            float clear = Time.realtimeSinceStartup + 40;
            while (Time.realtimeSinceStartup < clear && SidNPC.All.Any(n => n && !n.atHome && !n.InsideStore && Vector3.Distance(n.transform.position, outside.position) < 12f)) yield return new WaitForSecondsRealtime(0.25f);
            var onStep = SidNPC.All.Where(n => n && !n.atHome && !n.InsideStore && Vector3.Distance(n.transform.position, outside.position) < 2.5f).Select(n => n.person.id).ToList();
            Check(onStep.Count == 0, "nobody stays standing on the doorstep" + (onStep.Count > 0 ? ": " + string.Join(", ", onStep) : ""));
            player.Teleport(outside.position, outside.eulerAngles.y + 180);
            yield return new WaitForSecondsRealtime(0.4f);
            var door = player.Target;
            Check(door && door.kind == SidKind.Door && door.target && SidRoom.Of(door.target) == store.room && PromptShows("Go inside · " + SidCoffeeShop.VenueName), "E prompt at the street door leads into the coffee shop (" + (door ? door.Prompt : "none") + ")");
            if (door) game.Interact(door);
            yield return new WaitForSecondsRealtime(1.6f);
            Check(player.InInterior && SidRoom.Current == store.room && SidCoffeeShop.I.PlayerInside, "entering puts you inside Morning Tide");
            yield return Capture("10-arrive-follow-cam", 0.6f);

            var room = store.room.transform;
            Vector3 L(float x, float y, float z) => room.TransformPoint(new Vector3(x, y, z));
            CameraAt(L(0, 2.6f, 4.5f), L(0, 0.9f, -3f), 70); yield return Capture("11-room-from-door");
            CameraAt(L(-5.3f, 2.4f, 4.3f), L(2.5f, 0.8f, -2.5f), 68); yield return Capture("12-room-from-right-corner");
            CameraAt(L(5.3f, 2.4f, 4.3f), L(-2.5f, 0.8f, -2.5f), 68); yield return Capture("13-room-from-left-corner");
            CameraAt(L(0.6f, 1.7f, -0.7f), L(0.6f, 1.3f, -4.6f), 62); yield return Capture("14-counter");
            CameraAt(L(-2.2f, 1.6f, -1.6f), L(-2.35f, 1.2f, -3.8f), 55); yield return Capture("15-pastry-case");
            CameraAt(L(1.6f, 1.6f, 1.8f), L(5.0f, 0.6f, -0.6f), 62); yield return Capture("16-lounge");
            CameraAt(L(-1.0f, 1.8f, 2.6f), L(-4.4f, 0.6f, -0.2f), 60); yield return Capture("17-tables");
            CameraAt(L(0.4f, 2.2f, -2.8f), L(0.4f, 1.0f, 4.5f), 70); yield return Capture("18-room-from-counter");
            CameraAt(L(1.2f, 1.25f, 1.05f), L(1.3f, 0.75f, 0.35f), 48); yield return Capture("19-table-closeup");

            // ---- walking every aisle (the player's own controller and collision)
            SidCamera.I.mode = SidCamera.CamMode.Follow;
            void Inside(Vector3 at, float yaw) => game.PlaceAt(new SidSpawn { pos = at, yaw = yaw, room = store.room, interior = true });
            Inside(L(0, 0.05f, 3.3f), room.eulerAngles.y + 180);
            yield return null;
            bool ok = false;
            foreach (var wp in new[] { new Vector3(0.1f, 0, 1.8f), new Vector3(0.1f, 0, -0.3f), new Vector3(0.1f, 0, -2.5f), new Vector3(-2.4f, 0, -2.6f), new Vector3(-2.6f, 0, -0.3f),
                                       new Vector3(-2.6f, 0, 2.4f), new Vector3(-0.2f, 0, 2.6f), new Vector3(2.5f, 0, 2.4f), new Vector3(2.6f, 0, -0.4f), new Vector3(2.6f, 0, -2.5f),
                                       new Vector3(1.2f, 0, -2.6f), new Vector3(0, 0, 3.3f) })
            {
                yield return Walk(player, room.TransformPoint(wp), 12f, r => ok = r);
                Check(ok, "walk to " + wp.ToString("F1") + " (clear path)");
            }

            // ---- every seat inside: E prompt, sitting, standing up, walking away; the taken ones refuse
            var seats = SidInteractable.All.Where(i => i && i.kind == SidKind.CoffeeShop && i.id == "seat" && SidRoom.Of(i.transform) == store.room).ToList();
            var extras = room.GetComponentsInChildren<SidExtra>(true);
            Check(seats.Count(s => s.label == "Chair") == 8 && seats.Count(s => s.label == "Armchair") == 6 && seats.Count(s => s.label == "Sofa") == 2,
                "8 bentwood chairs, 6 tub armchairs and 2 places on the sofa (" + string.Join(", ", seats.GroupBy(s => s.label).Select(g => g.Key + " " + g.Count())) + ")");
            Check(seats.Count(s => s.occupied) == extras.Count(e => e.seat), "the townsfolk's seats are taken (" + seats.Count(s => s.occupied) + ")");
            int n = 0; var shotLabels = new HashSet<string>();
            foreach (var s in seats)
            {
                n++;
                if (s.occupied)
                {
                    SidCoffeeShop.Use(s); yield return null;
                    Check(!player.IsSeated, s.label + " " + n + ": taken by a townsperson, it doesn't seat you");
                    continue;
                }
                var back = -s.seat.forward;
                // walk up to it as a player would: from behind, or from the front where its back is against a wall (the sofa)
                if (s.label == "Sofa") Inside(s.seat.position + s.seat.forward * 0.85f + Vector3.up * 0.05f, Quaternion.LookRotation(back).eulerAngles.y);
                else Inside(s.seat.position + back * 0.6f + Vector3.up * 0.05f, Quaternion.LookRotation(s.seat.forward).eulerAngles.y);
                yield return null; yield return null; yield return new WaitForSecondsRealtime(0.05f);
                bool target = player.Target == s;
                Check(target && PromptShows("Sit · " + s.label), s.label + " " + n + ": E prompt shows (" + (player.Target ? player.Target.Prompt : "none") + ")");
                if (!target) continue;
                game.Interact(player.Target);
                yield return null;
                bool seated = player.IsSeated && player.SeatedOn == s && Vector3.ProjectOnPlane(player.transform.position - s.seat.position, Vector3.up).magnitude < 0.2f;
                Check(seated, s.label + " " + n + ": sits the player down");
                if (seated && shotLabels.Add(s.label))
                {
                    CameraAt(s.seat.position + back * 2.2f + Vector3.up * 1.7f + Vector3.Cross(Vector3.up, back) * 1.2f, s.seat.position + Vector3.up * 0.8f, 52);
                    yield return Capture("2" + shotLabels.Count + "-seated-" + s.label.ToLowerInvariant());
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

            // ---- the pastry case and the menu board say what they are; ordering at the counter
            foreach (var id in new[] { "pastry", "menu" })
            {
                var pt = SidInteractable.All.FirstOrDefault(i => i && i.kind == SidKind.CoffeeShop && i.id == id && SidRoom.Of(i.transform) == store.room);
                Check(pt, id + " interaction point");
                if (!pt) continue;
                var at = pt.transform.position + room.TransformDirection(new Vector3(0, 0, 0.9f)); at.y = room.position.y + 0.05f;
                Inside(at, room.eulerAngles.y + 180);
                yield return null; yield return null; yield return new WaitForSecondsRealtime(0.05f);
                Check(player.Target == pt && PromptShows(pt.verb + " · " + pt.label), id + ": E prompt (" + (player.Target ? player.Target.Prompt : "none") + ")");
                int before = errors; SidCoffeeShop.Use(pt); yield return null;
                Check(errors == before && !player.IsSeated && !SidWindows.HasOpen, id + ": answers with a note, no new gameplay");
            }
            var order = SidInteractable.All.FirstOrDefault(i => i && i.kind == SidKind.Shop && i.id == SidCoffeeShop.StoreId && SidRoom.Of(i.transform) == store.room);
            Check(order, "the counter has an Order point");
            // the counter opens while Rosa is at work behind it (the bakery's rule): give her time to walk in
            float until = Time.realtimeSinceStartup + 300;      // she may be walking in from home on the far side of town
            SidNPC rosa = null;
            while (Time.realtimeSinceStartup < until)
            {
                rosa = SidNPC.All.FirstOrDefault(n => n && n.person.shop == SidCoffeeShop.StoreId);
                if (rosa && order && Vector3.Distance(rosa.transform.position, order.transform.position) < 12) break;
                yield return new WaitForSecondsRealtime(0.5f);
            }
            if (rosa)
            {
                var ag = rosa.GetComponent<UnityEngine.AI.NavMeshAgent>(); var sl = rosa.CurrentSlot();
                results.Add("INFO Rosa: slot " + sl.act + " " + sl.spot + " at " + rosa.transform.position.ToString("F1") + ", inside store " + rosa.InsideStore + ", home " + rosa.atHome
                    + ", agent " + (ag ? (ag.enabled + " onMesh " + ag.isOnNavMesh + " path " + ag.pathStatus + " remaining " + (ag.isOnNavMesh ? ag.remainingDistance.ToString("F1") : "-") + " vel " + ag.velocity.magnitude.ToString("F2") + " dest " + ag.destination.ToString("F1")) : "none"));
            }
            Check(rosa && order && Vector3.Distance(rosa.transform.position, order.transform.position) < 3, "Rosa comes in to work behind the counter (" + (rosa ? rosa.transform.position.ToString("F1") : "no Rosa") + ")");
            yield return Capture("29-rosa-at-work", 0.5f);
            if (order)
            {
                var at = order.transform.position + room.TransformDirection(new Vector3(0, 0, 0.8f)); at.y = room.position.y + 0.05f;
                Inside(at, room.eulerAngles.y + 180);
                yield return null; yield return null; yield return new WaitForSecondsRealtime(0.05f);
                Check(player.Target == order && PromptShows("Order · " + SidCoffeeShop.VenueName), "E prompt at the counter: Order (" + (player.Target ? player.Target.Prompt : "none") + ")");
                if (player.Target == order) game.Interact(order);
                yield return new WaitForSecondsRealtime(0.5f);
                Check(SidWindows.HasOpen && PromptShows(SidCoffeeShop.VenueName), "ordering opens the coffee shop's menu");
                yield return Capture("30-menu", 0.3f);
                if (SidWindows.HasOpen) SidWindows.Escape();
                yield return null; yield return null;
                Check(!SidWindows.HasOpen, "Esc closes the menu");
            }

            // ---- zones for the gameplay to come; the street in the windows
            var zones = SidCoffeeShop.I.Zones.ToList();
            Check(new[] { SidCoffeeShopZone.Kind.Counter, SidCoffeeShopZone.Kind.PastryCase, SidCoffeeShopZone.Kind.Tables, SidCoffeeShopZone.Kind.Lounge, SidCoffeeShopZone.Kind.Entrance, SidCoffeeShopZone.Kind.Patio }.All(k => zones.Any(z => z.kind == k)),
                "counter, pastry case, tables, lounge, entrance and pavement zones are set up (" + zones.Count + ")");
            Check(zones.Where(z => z.kind == SidCoffeeShopZone.Kind.Tables).Sum(z => z.points.Length) == 12 && zones.Where(z => z.kind == SidCoffeeShopZone.Kind.Lounge).Sum(z => z.points.Length) == 4
                && zones.Where(z => z.kind == SidCoffeeShopZone.Kind.Patio).Sum(z => z.points.Length) == 4, "the zones hold their seats (tables 12, lounge 4, pavement 4)");
            var views = SidCoffeeShop.I.windowViews;
            Check(views.Length == 2 && views.All(v => v && v.sharedMaterial == SidCoffeeShop.I.dayView), "the windows show Beacon Avenue by day");

            // ---- out and back in (in the evening): the townsfolk keep their seats, the windows show the lamps lit
            var exit = SidInteractable.All.FirstOrDefault(i => i && i.kind == SidKind.Door && i.target == store.outside && SidRoom.Of(i.transform) == store.room);
            Check(exit, "the room has a door back to the street");
            if (exit) { Inside(exit.transform.position - room.TransformDirection(Vector3.forward) * 1.2f - Vector3.up * 0.95f, room.eulerAngles.y); yield return null; game.Interact(exit); yield return new WaitForSecondsRealtime(1.6f); }
            Check(!player.InInterior && !SidRoom.Current && Vector3.Distance(player.transform.position, store.outside.position) < 1.5f, "leaving puts you back in the street, at the door");
            SidSave.State.minutes = 20 * 60;
            player.Teleport(outside.position, outside.eulerAngles.y + 180);
            yield return new WaitForSecondsRealtime(0.4f);
            // (Poppy, the café regular, likes to stand by this door: whoever the prompt picks, use the door)
            var streetDoor = SidInteractable.All.FirstOrDefault(i => i && i.kind == SidKind.Door && i.target && SidRoom.Of(i.target) == store.room && !SidRoom.Of(i.transform));
            if (streetDoor) game.Interact(streetDoor);
            yield return new WaitForSecondsRealtime(1.8f);
            Check(SidRoom.Current == store.room, "back inside");
            Check(extras.Where(e => e.seat).All(e => e.body && e.body.Sitting), "after going out and back in, the townsfolk are still seated");
            Check(views.All(v => v && v.sharedMaterial == SidCoffeeShop.I.duskView), "in the evening the windows show the lamps lit");
            CameraAt(L(0, 2.6f, 4.5f), L(0, 0.9f, -3f), 70); yield return Capture("31-room-evening");
            SidCamera.I.mode = SidCamera.CamMode.Follow;
            if (exit) { game.Interact(exit); yield return new WaitForSecondsRealtime(1.6f); }

            // ---- the pavement seats (the town's own seat kind, so townsfolk use them too)
            var outdoor = SidInteractable.All.Where(i => i && i.kind == SidKind.Seat && i.label == "Bistro chair" && Vector3.Distance(i.transform.position, store.outside.position) < 8).ToList();
            Check(outdoor.Count == 4, "four rattan bistro chairs on the pavement (" + outdoor.Count + ")");
            var free = outdoor.FirstOrDefault(s => !s.occupied);
            if (free)
            {
                game.Interact(free); yield return null;
                Check(player.IsSeated && player.SeatedOn == free, "a bistro chair seats you");
                SidSave.State.minutes = 14 * 60;
                CameraAt(free.seat.position - free.seat.forward * 2.4f + Vector3.up * 1.7f + Vector3.Cross(Vector3.up, free.seat.forward) * 1.4f, free.seat.position + Vector3.up * 0.8f, 52);
                yield return Capture("32-seated-outside");
                player.Stand(); yield return null;
                Check(!player.IsSeated, "and lets you up again");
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
