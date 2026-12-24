using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace SidneyHarbor.Game
{
    /// <summary>Opt-in Sidney Harbour Bank check (-sidneyBankAudit [dir]): the acceptance criteria in the real game.
    /// The Bank stands where Woods &amp; Co. and the house beside it were, on the north side of Beacon Avenue; the old shop and
    /// house are gone; the neighbouring shops are still there and work; the sign is in view from across the street; the door
    /// in; a camera tour of the room; walking the aisles with the player's own controller and collision; every seat (the E
    /// prompt, sitting, standing up and walking away, the taken one refusing); the tellers, customer service desk and
    /// consultation table answering with a note only; the ATMs opening the ATM screen (balance, the daily bonus over a
    /// five-day run on pinned dates, recent expenses, transfers closed without an account) and Done closing it; the zones; the windows by day and by evening; the townsperson still seated
    /// after going out and back in; the door out.  -bankQuick skips the screenshots.  checks.txt and the screenshots go to the
    /// folder given (default LocalToolData/BankAudit next to the build).</summary>
    public sealed class SidBankAudit : MonoBehaviour
    {
        readonly List<string> results = new List<string>();
        string folder;
        int failures, errors;
        bool quick;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (Environment.GetCommandLineArgs().Contains("-sidneyBankAudit") && !FindAnyObjectByType<SidBankAudit>())
                new GameObject("Bank audit").AddComponent<SidBankAudit>();
        }

        void Awake()
        {
            var args = Environment.GetCommandLineArgs();
            int i = Array.IndexOf(args, "-sidneyBankAudit");
            folder = i >= 0 && i + 1 < args.Length && !args[i + 1].StartsWith("-") ? args[i + 1]
                : Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "..", "LocalToolData", "BankAudit"));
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
            game.NewGame("Bank check", new SidLook());
            yield return new WaitForSecondsRealtime(6);
            var player = SidPlayer.I;
            quick = Environment.GetCommandLineArgs().Contains("-bankQuick");
            SidWorld.I.clockRunning = false; SidSave.State.minutes = 14 * 60;
            var store = SidStore.Get(SidBank.StoreId);
            Check(store && store.outside && store.room && store.label == SidBank.VenueName, SidBank.VenueName + " store exists with a street door and a room");
            if (!store) { Finish(); yield break; }
            Check(SidStore.All.Count(s => s && s.id == SidBank.StoreId) == 1, "exactly one bank store");
            Check(store.kind == SidStore.Kind.Shop, "it is a shop on the map (the phone map lists shops)");
            Check(SidBank.I && SidGame.Handlers.ContainsKey(SidKind.Bank), "bank interaction handler registered");
            Check(!SidStore.All.Any(s => s && s.id == "furniture"), "Woods & Co. (the old furniture shop) is gone");
            Check(store.outside.position.z > 8f && store.outside.position.z < 14f && store.outside.position.x < -103f && store.outside.position.x > -121f, "it stands on the north side of Beacon Avenue where Woods & Co. was (" + store.outside.position.ToString("F1") + ")");
            var all = FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            var kit = all.FirstOrDefault(t => t.name == "cozy_bank_0");
            Check(kit && Vector3.ProjectOnPlane(kit.position - store.outside.position, Vector3.up).magnitude < 2.5f, "the bank building (cozy_bank_0) is behind the door");
            var lot = kit ? kit.position : store.outside.position;
            Check(!all.Any(t => t && t.gameObject.activeInHierarchy && t.name.StartsWith("cozy_shop") && t.parent && t.parent.name.IndexOf("building", StringComparison.OrdinalIgnoreCase) >= 0
                && Mathf.Abs(t.position.x - lot.x) < 9f && Mathf.Abs(t.position.z - lot.z) < 4f), "the old shop and house buildings are gone from the two lots");
            var kitCol = kit ? kit.GetComponents<BoxCollider>() : new BoxCollider[0];
            Check(kitCol.Length >= 1, "the building has its collision (" + kitCol.Length + " boxes)");
            foreach (var id in new[] { "supplies", "cafe", "library", "arcade", "restaurant", "books", "market" })
                Check(SidStore.Get(id) && SidStore.Get(id).outside && SidStore.Get(id).room, "neighbouring store \"" + id + "\" still has its door and room");
            var nt0 = SidStore.Get("supplies");
            Check(nt0 && nt0.outside && Mathf.Abs(nt0.outside.position.z - store.outside.position.z) < 3f && nt0.outside.position.x < store.outside.position.x,
                "Needle & Thread is still next to it on the west (" + (nt0 ? Vector3.Distance(nt0.outside.position, store.outside.position).ToString("F1") + " m between the doors" : "missing") + ")");

            // ---- the street front
            var outside = store.outside; var f = outside.forward; var right = Vector3.Cross(Vector3.up, f);
            var face = outside.position - f * 1.8f;
            player.Teleport(outside.position + f * 3f, outside.eulerAngles.y + 180);
            var sign = kit.GetComponentsInChildren<Renderer>(true).FirstOrDefault(r => r.name == "Bank sign board");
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
            Check(sign && signSeen, "the Sidney Harbour Bank sign is in view from across Beacon Avenue");
            Check(kit && kit.GetComponentsInChildren<TextMesh>(true).Select(t => t.text).OrderBy(t => t).SequenceEqual(new[] { "BANK", "SIDNEY HARBOUR" }), "the sign reads \"SIDNEY HARBOUR\" / \"BANK\"");
            Check(store.GetComponentsInChildren<Transform>(true).Count(t => t.name == "Planter") == 2 && store.GetComponentsInChildren<Transform>(true).Any(t => t.name == "Bench"), "two hydrangea planters and the bench stand out front");
            yield return Capture("01-front-day", 0.8f);
            CameraAt(face + f * 8f - right * 7f + Vector3.up * 1.8f, face + Vector3.up * 2.8f, 55); yield return Capture("02-front-angle");
            CameraAt(face + f * 8f + right * 7f + Vector3.up * 1.8f, face + Vector3.up * 2.8f, 55); yield return Capture("03-front-angle-other");
            CameraAt(face + f * 3.8f + Vector3.up * 1.5f, face + Vector3.up * 1.4f, 62); yield return Capture("04-entrance-closeup");
            CameraAt(face + f * 14f + Vector3.up * 5f - right * 12f, face - right * 8f + Vector3.up * 3f, 55); yield return Capture("05-with-needle-and-thread");
            SidSave.State.minutes = 21.5f * 60;
            CameraAt(face + f * 14f + Vector3.up * 2.2f, face + Vector3.up * 4.0f, 52); yield return Capture("06-front-night", 2f);
            CameraAt(face + f * 5.5f + Vector3.up * 1.6f, face + Vector3.up * 2.4f, 58); yield return Capture("07-front-night-close", 0.8f);
            SidSave.State.minutes = 14 * 60;

            // ---- going in
            SidCamera.I.mode = SidCamera.CamMode.Follow;
            player.Teleport(outside.position, outside.eulerAngles.y + 180);
            yield return new WaitForSecondsRealtime(0.4f);
            var door = player.Target;
            Check(door && door.kind == SidKind.Door && door.target && SidRoom.Of(door.target) == store.room && PromptShows("Go inside · " + SidBank.VenueName), "E prompt at the street door leads into the bank (" + (door ? door.Prompt : "none") + ")");
            if (door) game.Interact(door);
            yield return new WaitForSecondsRealtime(1.6f);
            Check(player.InInterior && SidRoom.Current == store.room && SidBank.I.PlayerInside, "entering puts you inside the bank");
            yield return Capture("10-arrive-follow-cam", 0.6f);

            var room = store.room.transform;
            Vector3 L(float x, float y, float z) => room.TransformPoint(new Vector3(x, y, z));
            Vector3 PL(float u, float y, float db) => L(-u, y, -5.3f + db);          // plan (u right, db from the back wall) to world
            CameraAt(L(0, 1.8f, 4.8f), L(0, 1.4f, -3f), 72); yield return Capture("11-room-from-door");
            CameraAt(L(6.5f, 2.6f, 4.5f), L(-2.5f, 0.8f, -2.5f), 70); yield return Capture("12-room-from-one-corner");
            CameraAt(L(-6.5f, 2.6f, 4.5f), L(2.5f, 0.8f, -2.5f), 70); yield return Capture("13-room-from-other-corner");
            CameraAt(L(-1.6f, 1.6f, 0.9f), L(-1.6f, 1.5f, -5f), 64); yield return Capture("14-teller-counter");
            CameraAt(L(0.9f, 1.8f, 1.0f), L(5.2f, 0.9f, 2.3f), 62); yield return Capture("15-customer-service");
            CameraAt(L(0.2f, 1.7f, 2.4f), L(-6.6f, 1.2f, 3.2f), 62); yield return Capture("16-atms");
            CameraAt(L(0, 2.2f, 5.0f), L(-0.25f, 0.5f, 2.0f), 62); yield return Capture("17-waiting-area");
            CameraAt(L(3.0f, 1.7f, -0.6f), L(4.5f, 1.5f, -3.0f), 62); yield return Capture("18-consultation-door");
            CameraAt(L(0, 1.7f, -1.0f), L(0, 1.8f, 5.3f), 70); yield return Capture("19-towards-the-door");

            // ---- walking the aisles with the player's own controller and collision
            SidCamera.I.mode = SidCamera.CamMode.Follow;
            void Inside(Vector3 at, float yaw) => game.PlaceAt(new SidSpawn { pos = at, yaw = yaw, room = store.room, interior = true });
            Inside(PL(0, 0.05f, 9.3f), room.eulerAngles.y + 180);
            yield return null;
            bool ok = false;
            foreach (var wp in new[] { PL(-3.0f, 0, 9.3f), PL(-3.0f, 0, 5.2f), PL(-3.8f, 0, 3.4f), PL(-3.0f, 0, 5.2f), PL(0.4f, 0, 4.3f), PL(4.2f, 0, 4.3f), PL(5.5f, 0, 5.6f), PL(5.0f, 0, 7.8f), PL(5.0f, 0, 9.4f), PL(0, 0, 9.3f) })
            {
                yield return Walk(player, wp, 14f, r => ok = r);
                Check(ok, "walk to " + room.InverseTransformPoint(wp).ToString("F1") + " (clear path)");
            }

            // ---- every seat: E prompt, sitting, standing up, walking away; the taken one refuses
            var seats = SidInteractable.All.Where(i => i && i.kind == SidKind.Bank && i.id == "seat" && SidRoom.Of(i.transform) == store.room).ToList();
            var extras = room.GetComponentsInChildren<SidExtra>(true);
            Check(seats.Count == 10 && seats.Count(s => s.label == "Armchair") == 6 && seats.Count(s => s.label == "Chair") == 4, "10 seats: 4 waiting armchairs, 2 armchairs by the ATMs, 4 consultation chairs (" + string.Join(", ", seats.GroupBy(s => s.label).Select(g => g.Key + " " + g.Count())) + ")");
            Check(seats.Count(s => s.occupied) == extras.Count(e => e.seat) && extras.Length == 1, "the waiting townsperson's seat is taken (" + seats.Count(s => s.occupied) + ")");
            int n = 0; bool shot = false;
            foreach (var s in seats)
            {
                n++;
                if (s.occupied)
                {
                    SidBank.Use(s); yield return null;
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

            // ---- the tellers, the ATMs, the service desk and the consultation table answer with a note only
            var points = SidInteractable.All.Where(i => i && i.kind == SidKind.Bank && i.id != "seat" && SidRoom.Of(i.transform) == store.room).ToList();
            Check(points.Count(p => p.id == "teller") == 3 && points.Count(p => p.id == "atm") == 2 && points.Count(p => p.id == "service") == 1 && points.Count(p => p.id == "consult") == 1,
                "3 teller stations, 2 ATMs, the customer service desk and the consultation table (" + string.Join(", ", points.Select(p => p.id + ":" + p.label)) + ")");
            foreach (var pt in points)
            {
                var at = StandNear(pt.transform.position, room.position.y);
                Inside(at, Quaternion.LookRotation(Vector3.ProjectOnPlane(pt.transform.position - at, Vector3.up) + Vector3.forward * 0.001f).eulerAngles.y);
                yield return null; yield return null; yield return new WaitForSecondsRealtime(0.05f);
                bool tgt = player.Target == pt;
                if (!tgt) results.Add("INFO " + pt.label + ": the prompt picked " + (player.Target ? player.Target.Prompt : "nothing") + " from " + at.ToString("F1"));
                Check(tgt && PromptShows(pt.verb + " · " + pt.label), pt.id + " \"" + pt.label + "\": E prompt (" + (player.Target ? player.Target.Prompt : "none") + ")");
                int before = errors; SidBank.Use(pt); yield return null;
                if (pt.id != "atm") { Check(errors == before && !player.IsSeated && !SidWindows.HasOpen, pt.id + " \"" + pt.label + "\": answers with a note, no banking gameplay"); continue; }
                // the ATMs open the full-screen ATM (balance, daily bonus, recent expenses, transfers)
                var atm = SidAtm.Current;
                Check(errors == before && atm && SidWindows.HasOpen && game.Mode == SidGame.GameMode.Window && !player.IsSeated, "atm \"" + pt.label + "\": E opens the full-screen ATM");
                if (!atm) continue;
                if (!atmChecked) { atmChecked = true; yield return AtmChecks(atm); }
                atm.DoneButton.onClick.Invoke(); yield return null;
                Check(!SidAtm.IsOpen && !SidWindows.HasOpen && game.Mode == SidGame.GameMode.Play, "atm \"" + pt.label + "\": Done closes the ATM and gives the controls back");
            }

            // ---- zones for the gameplay to come; the windows
            var zones = SidBank.I.Zones.ToList();
            Check(new[] { SidBankZone.Kind.Teller, SidBankZone.Kind.Atm, SidBankZone.Kind.Service, SidBankZone.Kind.Waiting, SidBankZone.Kind.Consultation, SidBankZone.Kind.Entrance }.All(k => zones.Any(z => z.kind == k)),
                "teller, ATM, service, waiting, consultation and entrance zones are set up (" + zones.Count + ")");
            Check(zones.Where(z => z.kind == SidBankZone.Kind.Teller).Sum(z => z.points.Length) == 3 && zones.Where(z => z.kind == SidBankZone.Kind.Atm).Sum(z => z.points.Length) == 2
                && zones.Where(z => z.kind == SidBankZone.Kind.Waiting).Sum(z => z.points.Length) == 4 && zones.Where(z => z.kind == SidBankZone.Kind.Service).Sum(z => z.points.Length) == 1
                && zones.Where(z => z.kind == SidBankZone.Kind.Consultation).Sum(z => z.points.Length) == 5, "the zones hold their points (tellers 3, ATMs 2, waiting 4, service 1, consultation 5)");
            Check(zones.Any(z => z.kind == SidBankZone.Kind.Entrance && z.Contains(L(0, 0.5f, 4.6f))), "the entrance zone covers the door");
            Check(SidBank.I.streetViews.Length == 2 && SidBank.I.streetViews.All(v => v && v.sharedMaterial == SidBank.I.streetDay), "the two front windows show Beacon Avenue by day");

            // ---- out and back in (in the evening): the townsperson keeps the seat, the windows show the lamps lit
            var exit = SidInteractable.All.FirstOrDefault(i => i && i.kind == SidKind.Door && i.target == store.outside && SidRoom.Of(i.transform) == store.room);
            Check(exit, "the room has a door back to the street");
            if (exit) { Inside(exit.transform.position - room.TransformDirection(Vector3.forward) * 1.2f - Vector3.up * 0.95f, room.eulerAngles.y); yield return null; game.Interact(exit); yield return new WaitForSecondsRealtime(1.6f); }
            Check(!player.InInterior && !SidRoom.Current && Vector3.Distance(player.transform.position, store.outside.position) < 1.5f, "leaving puts you back on Beacon Avenue");
            SidSave.State.minutes = 20 * 60;
            player.Teleport(outside.position, outside.eulerAngles.y + 180);
            yield return new WaitForSecondsRealtime(0.4f);
            var streetDoor = SidInteractable.All.FirstOrDefault(i => i && i.kind == SidKind.Door && i.target && SidRoom.Of(i.target) == store.room && !SidRoom.Of(i.transform));
            if (streetDoor) game.Interact(streetDoor);
            yield return new WaitForSecondsRealtime(1.8f);
            Check(SidRoom.Current == store.room, "back inside");
            Check(extras.Where(e => e.seat).All(e => e.body && e.body.Sitting), "after going out and back in, the townsperson is still seated");
            yield return new WaitForSecondsRealtime(2.2f);
            Check(SidBank.I.streetViews.All(v => v && v.sharedMaterial == SidBank.I.streetDusk), "in the evening the windows show the lamps lit");
            CameraAt(L(0, 1.8f, 4.8f), L(0, 1.4f, -3f), 72); yield return Capture("30-room-evening");
            SidCamera.I.mode = SidCamera.CamMode.Follow;
            if (exit) { game.Interact(exit); yield return new WaitForSecondsRealtime(1.6f); }
            SidSave.State.minutes = 14 * 60;

            // ---- Needle & Thread (next door) still works: in through its door and back out
            var nt = SidStore.Get("supplies");
            if (nt)
            {
                SidCamera.I.mode = SidCamera.CamMode.Follow;
                player.Teleport(nt.outside.position, nt.outside.eulerAngles.y + 180);
                yield return new WaitForSecondsRealtime(0.4f);
                var ndoor = SidInteractable.All.FirstOrDefault(i => i && i.kind == SidKind.Door && i.target && SidRoom.Of(i.target) == nt.room && !SidRoom.Of(i.transform));
                Check(ndoor, "Needle & Thread's street door is there");
                if (ndoor) game.Interact(ndoor);
                yield return new WaitForSecondsRealtime(1.8f);
                Check(SidRoom.Current == nt.room, "Needle & Thread: the door still leads inside");
                var nexit = SidInteractable.All.FirstOrDefault(i => i && i.kind == SidKind.Door && i.target == nt.outside && SidRoom.Of(i.transform) == nt.room);
                if (nexit) { game.PlaceAt(new SidSpawn { pos = nexit.transform.position - nt.room.transform.TransformDirection(Vector3.forward) * 1.2f - Vector3.up * 0.95f, yaw = nt.room.transform.eulerAngles.y, room = nt.room, interior = true }); yield return null; game.Interact(nexit); yield return new WaitForSecondsRealtime(1.6f); }
                Check(!player.InInterior && !SidRoom.Current, "Needle & Thread: the door back out works");
            }
            Finish();
        }

        bool atmChecked;

        /// <summary>The ATM screen: the balance, the daily bank bonus (a five-day run, on pinned dates), recent expenses and
        /// the transfer column (closed without an account, as in every automated run).</summary>
        IEnumerator AtmChecks(SidAtm atm)
        {
            var s = SidSave.State; var inv = System.Globalization.CultureInfo.InvariantCulture;
            // the bonus rules on their own
            var b = SidBankAccount.BonusFor(0, 0, 100);
            Check(b.ready && b.day == 1 && b.coins == SidBankAccount.DailyCoins && !b.broken, "bonus: never collected -> day 1, " + SidBankAccount.DailyCoins + " coins");
            b = SidBankAccount.BonusFor(99, 3, 100);
            Check(b.ready && b.day == 4 && b.coins == SidBankAccount.DailyCoins && b.filled == 3, "bonus: the day after day 3 -> day 4, " + SidBankAccount.DailyCoins + " coins");
            b = SidBankAccount.BonusFor(99, 4, 100);
            Check(b.ready && b.day == 5 && b.coins == SidBankAccount.RunCoins, "bonus: the fifth day in a row pays " + SidBankAccount.RunCoins);
            b = SidBankAccount.BonusFor(100, 0, 100);
            Check(!b.ready && b.filled == 5 && b.coins == 0, "bonus: after day 5 is collected nothing more today (run complete)");
            b = SidBankAccount.BonusFor(97, 3, 100);
            Check(b.ready && b.day == 1 && b.broken && b.coins == SidBankAccount.DailyCoins, "bonus: a missed day starts the run again at day 1");
            b = SidBankAccount.BonusFor(100, 2, 100);
            Check(!b.ready && b.filled == 2, "bonus: collected today -> waits for tomorrow");

            // the screen
            s.coins = Math.Max(s.coins, 200);
            s.expenses.Clear(); s.bankLastDay = 0; s.bankStreak = 0;
            s.Spend(18, "Cream calico", "Needle & Thread"); s.Spend(120, "Reading chair", "Woods & Co."); s.Spend(5, "Cup of coffee", "Morning Tide");
            SidBankAccount.TestToday = 20000;
            atm.RefreshAll(); yield return null;
            Check(atm.BalanceShown == s.coins.ToString("N0", inv), "the ATM shows the balance (" + atm.BalanceShown + ")");
            Check(atm.ExpenseRows == 3 && s.expenses[0].what == "Cup of coffee", "recent expenses: one row per purchase, newest first (" + atm.ExpenseRows + ")");
            Check(!atm.TransferFormShown, "transfers stay closed without an account (automated run)");
            yield return Capture("40-atm", 0.3f);

            // five days in a row: DailyCoins four times, then RunCoins, then a new run
            int dc = SidBankAccount.DailyCoins, rc = SidBankAccount.RunCoins;
            int[] pays = { dc, dc, dc, dc, rc, dc };
            bool runOk = true;
            for (int d = 0; d < pays.Length; d++)
            {
                SidBankAccount.TestToday = 20000 + d; atm.RefreshAll();
                int coins = s.coins;
                atm.CollectButton.onClick.Invoke(); yield return null;
                bool once = s.coins == coins + pays[d] && !atm.CollectButton.interactable;
                atm.CollectButton.onClick.Invoke(); yield return null;      // a second press the same day pays nothing
                once &= s.coins == coins + pays[d] && atm.BalanceShown == s.coins.ToString("N0", inv);
                if (!once) { runOk = false; results.Add("INFO day " + (d + 1) + ": " + coins + " -> " + s.coins + " (expected +" + pays[d] + "), streak " + s.bankStreak); }
                if (d == 4) Check(s.bankStreak == 0, "after the fifth day the run resets");
                if (d == 1) yield return Capture("41-atm-collected", 0.2f);
            }
            Check(runOk, "Collect pays " + dc + " four days, " + rc + " on the fifth, then " + dc + " for a new run, once a day, and the balance follows");
            SidBankAccount.TestToday = 20000 + pays.Length + 1; atm.RefreshAll();          // a day skipped
            Check(SidBankAccount.TodaysBonus.ready && SidBankAccount.TodaysBonus.day == 1, "skipping a day starts again at day 1");

            // at most eight purchases are kept; a refund takes its purchase back out
            for (int i = 0; i < 10; i++) s.Spend(1 + i, "Audit item " + i, "Audit shop");
            atm.RefreshAll(); yield return null;
            Check(s.expenses.Count == SidBankAccount.ExpenseLimit && s.expenses[0].what == "Audit item 9" && atm.ExpenseRows == SidBankAccount.ExpenseLimit, "only the last 8 purchases are kept and shown");
            s.Refund(10, "Audit item 9");
            Check(s.expenses.Count == SidBankAccount.ExpenseLimit - 1 && s.expenses[0].what == "Audit item 8", "a refunded purchase leaves the list");
            SidBankAccount.TestToday = 0;
            atm.RefreshAll();

            // the transfer form (opened for the test: an automated run has no account, so nothing can be sent)
            SidBankAccount.TestOpen = true;
            atm.TestResults(new List<SidFriends.Person> { new SidFriends.Person { uid = "audit-a", name = "Mia Harbour" }, new SidFriends.Person { uid = "audit-b", name = "Finn" } });
            yield return null;
            Check(atm.TransferFormShown && atm.SendLabel == "Choose who to send to", "transfer form: find a player first (" + atm.SendLabel + ")");
            yield return Capture("42-atm-transfer-find", 0.3f);
            atm.TestChoose(new SidFriends.Person { uid = "audit-a", name = "Mia Harbour" }, "50");
            yield return null;
            Check(atm.SendLabel == "Send 50 coins to Mia Harbour", "transfer form: a player and an amount make the Send button (" + atm.SendLabel + ")");
            yield return Capture("43-atm-transfer-send", 0.3f);
            atm.TestChoose(new SidFriends.Person { uid = "audit-a", name = "Mia Harbour" }, (s.coins + 1).ToString(inv));
            Check(atm.SendLabel == "You have " + s.coins.ToString("N0", inv) + " coins", "transfer form: more than the purse holds can't be sent (" + atm.SendLabel + ")");
            atm.TestChoose(null, "");
            SidBankAccount.TestOpen = false;
            atm.RefreshAll();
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
