using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.UI;

namespace SidneyHarbor.Game
{
    /// <summary>Opt-in Grace's House check (-sidneyGraceHouseAudit [dir], ticket 14J): the acceptance criteria in the real game.
    /// The house stands where the data puts it (the layout's estate POI) facing Needle Street; the storybook house and its
    /// buyable lot are gone from the site; the Pier Hotel and its land and the Port Sidney Marina are open water (every sample of the
    /// data's sea areas finds the sea, no moored boat is left, the new sea wall stands); the promenade beside them is still walkable;
    /// the marina's references now name the Harbour Promenade; the front door and the terrace doors lead in and out; a camera tour of
    /// every room; walking through the ground floor with the player's own controller and collision; the stairs up and down and a
    /// walk upstairs; seats; the points answer; a walking route from Beacon Avenue to the door; the map puts a visitor at the door;
    /// Grace comes home and is found in her studio.  -graceQuick skips the screenshots.  checks.txt and the screenshots go to the
    /// folder given (default LocalToolData/GraceHouseAudit next to the build).</summary>
    public sealed class SidGraceHouseAudit : MonoBehaviour
    {
        readonly List<string> results = new List<string>();
        string folder;
        int failures, errors;
        bool quick;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (Environment.GetCommandLineArgs().Contains("-sidneyGraceHouseAudit") && !FindAnyObjectByType<SidGraceHouseAudit>())
                new GameObject("Grace's House audit").AddComponent<SidGraceHouseAudit>();
        }

        void Awake()
        {
            var args = Environment.GetCommandLineArgs();
            int i = Array.IndexOf(args, "-sidneyGraceHouseAudit");
            folder = i >= 0 && i + 1 < args.Length && !args[i + 1].StartsWith("-") ? args[i + 1]
                : Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "..", "LocalToolData", "GraceHouseAudit"));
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
        void Info(string s) { results.Add("INFO " + s); File.WriteAllLines(Path.Combine(folder, "checks.txt"), results); }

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

        static bool PromptShows(string text) => FindObjectsByType<Text>(FindObjectsInactive.Exclude).Any(t => t && t.isActiveAndEnabled && t.text == text);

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

        static bool InsideConvex(List<Vector2> pc, Vector2 p)
        {
            for (int i = 0; i < pc.Count; i++) { var a = pc[i]; var b = pc[(i + 1) % pc.Count]; if ((b.x - a.x) * (p.y - a.y) - (b.y - a.y) * (p.x - a.x) < 0) return false; }
            return true;
        }

        IEnumerator Run()
        {
            yield return new WaitForSecondsRealtime(5);
            var game = SidGame.I;
            game.NewGame("Grace's House check", new SidLook());
            yield return new WaitForSecondsRealtime(6);
            var player = SidPlayer.I;
            quick = Environment.GetCommandLineArgs().Contains("-graceQuick");
            SidWorld.I.clockRunning = false; SidSave.State.minutes = 13 * 60;
            var layout = SidWorld.I.layout;

            // ---- the data and the house
            var poi = layout.L("pois").OfType<Dictionary<string, object>>().FirstOrDefault(p => p.S("kind") == "estate" && p.S("id") == SidGraceHouse.EstateId);
            Check(poi != null, "the layout's estate POI 'grace' (Grace's House)");
            if (poi == null) { Finish(); yield break; }
            var pivot = poi.V3("pos"); float yaw = poi.F("yaw");
            var store = SidStore.Get(SidGraceHouse.StoreId);
            var house = SidGraceHouse.I;
            Check(store && store.outside && store.room && store.label == "Grace's House" && store.kind == SidStore.Kind.Residence, "Grace's House is a home you may visit, with a door and rooms (" + (store ? store.kind.ToString() : "none") + ")");
            Check(house && SidGame.Handlers.ContainsKey(SidKind.Visit), "the house's look-at handler is registered");
            if (!store || !house) { Finish(); yield break; }
            var kit = house.building;
            Check(kit && kit.name == poi.S("kit") && Vector3.ProjectOnPlane(kit.position - pivot, Vector3.up).magnitude < 0.05f && Mathf.Abs(Mathf.DeltaAngle(kit.eulerAngles.y, yaw)) < 0.5f,
                "the house (" + (kit ? kit.name : "none") + ") stands on the data's pivot " + pivot.ToString("F2") + " facing yaw " + yaw + " (" + poi.S("street") + ")");
            var fwd = Quaternion.Euler(0, yaw, 0) * Vector3.forward; var right = Quaternion.Euler(0, yaw, 0) * Vector3.right;
            var street = SidMapMarkers.NearestStreet(pivot + fwd * 8f, 20f);
            Check(string.Equals(street, poi.S("street"), StringComparison.OrdinalIgnoreCase), "the house faces its street (" + (street ?? "no street") + ")");
            var neighbors = FindObjectsByType<SidNeighbourHome>(FindObjectsSortMode.None).Where(h => h.street == poi.S("street")).ToArray();
            Check(neighbors.Length >= 3 && neighbors.All(h => Vector3.Dot(h.transform.forward, fwd) > 0.99f &&
                Vector3.Dot(h.gate - h.steps, fwd) > 2f), "three neighboring homes have gates and front steps facing Needle Street");
            Check(Vector3.Dot(fwd, Vector3.left) > 0.99f && Vector3.Dot(house.terrace.position - kit.position, Vector3.right) > 10f,
                "the front walk faces inland and the rear terrace faces the ocean");
            float ground = kit ? kit.position.y : 0.15f;
            Check(kit && ground > 0.0f && ground < 0.35f, "the house stands on the ground (pivot y " + ground.ToString("F3") + ")");
            // the old storybook house and its buyable lot are gone from the site
            var all = FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            bool OnSite(Vector3 p) { var l = Quaternion.Euler(0, -yaw, 0) * (p - pivot); return l.x > -10.2f && l.x < 11.15f && l.z > -24.6f && l.z < 6.25f; }
            var leftovers = all.Where(t => t && t.name.StartsWith("cozy_") && t != kit && t.parent && t.parent.name.EndsWith("buildings") && OnSite(t.position)).Select(t => t.name).ToList();
            Check(leftovers.Count == 0, "no storybook or town house is left on the lot" + (leftovers.Count > 0 ? ": " + string.Join(", ", leftovers) : ""));
            var plots = SidHousing.I ? SidHousing.I.plots.Where(p => p != null && OnSite(new Vector3(p.center.x, 0, p.center.y))).Select(p => p.id).ToList() : new List<string>();
            Check(plots.Count == 0, "no buyable housing plot on the lot (the old one, R_-6065_14632, is gone)" + (plots.Count > 0 ? ": " + string.Join(", ", plots) : ""));
            var mailboxes = all.Where(t => t && t.name == "mailbox_post" && OnSite(t.position)).ToList();
            Check(mailboxes.Count == 1, "one mailbox on the lot, by the gate (" + mailboxes.Count + ")");

            // ---- open water where the marina and the Pier Hotel's land were
            var areas = new List<List<Vector2>>();
            foreach (var a in (layout.L("sea") ?? new List<object>()).OfType<Dictionary<string, object>>())
                foreach (var pc in (a.L("pieces") ?? new List<object>()).OfType<List<object>>())
                    areas.Add(pc.OfType<List<object>>().Select(q => new Vector2(Convert.ToSingle(q[0]), Convert.ToSingle(q[1]))).ToList());
            Check(areas.Count >= 3, "the data's sea areas: the marina and the hotel's platform (" + areas.Count + " pieces)");
            int samples = 0, land = 0; var landAt = new List<string>();
            foreach (var pc in areas)
            {
                float x0 = pc.Min(p => p.x), x1 = Mathf.Min(pc.Max(p => p.x), 132f), z0 = pc.Min(p => p.y), z1 = Mathf.Min(pc.Max(p => p.y), 250f);
                for (float x = x0 + 0.6f; x < x1; x += 2.5f)
                    for (float z = z0 + 0.6f; z < z1; z += 2.5f)
                    {
                        var p2 = new Vector2(x, z); if (!InsideConvex(pc, p2)) continue;
                        // (keep 1.5 m off the outline: the new sea wall leans out over the water there)
                        bool edge = false; for (int k = 0; k < pc.Count && !edge; k++) { var a = pc[k]; var b = pc[(k + 1) % pc.Count]; var e = b - a; float d = Mathf.Abs(e.x * (z - a.y) - e.y * (x - a.x)) / e.magnitude; edge = d < 1.8f; }
                        if (edge) continue;
                        samples++;
                        if (Physics.Raycast(new Vector3(x, 40, z), Vector3.down, out var hit, 80f, ~0, QueryTriggerInteraction.Ignore) && hit.point.y > -1.2f && !hit.collider.GetComponentInParent<SidBoat>() && !hit.collider.GetComponentInParent<SidPlayer>())
                        { land++; if (landAt.Count < 8) landAt.Add(hit.collider.name + " at " + hit.point.ToString("F1")); }
                    }
            }
            Check(samples > 500 && land == 0, "the marina and the hotel's platform are open water: " + samples + " samples, " + land + " on something solid above the sea" + (land > 0 ? " (" + string.Join("; ", landAt) + ")" : ""));
            var moored = FindObjectsByType<HarborFloat>(FindObjectsSortMode.None).Where(f => f && areas.Any(pc => InsideConvex(pc, new Vector2(f.transform.position.x, f.transform.position.z)))).ToList();
            Check(moored.Count == 0, "no moored boat is left where the marina was (" + moored.Count + ")");
            var wall = GameObject.Find("Sea areas/Sea wall");
            Check(wall && wall.GetComponent<MeshCollider>(), "the new sea wall stands along the cut shore");
            int prom = 0, promOk = 0;
            for (float z = 100; z <= 240; z += 10)
            {
                prom++;
                var g = Physics.RaycastAll(new Vector3(-24f, 20, z), Vector3.down, 40f, ~0, QueryTriggerInteraction.Ignore).Where(h => h.collider.name.StartsWith("Ground") || h.collider.name.StartsWith("Surface")).Select(h => h.point.y).DefaultIfEmpty(float.NaN).Max();
                if (g > 0.05f && g < 0.4f) promOk++;
            }
            Check(promOk == prom, "the harbour promenade is still walkable beside the open water (" + promOk + "/" + prom + ")");
            var marina = SidCozyData.Get("marina");
            Check(marina != null && marina.label == "Harbour Promenade", "the marina's taxi place is the Harbour Promenade now (" + (marina != null ? marina.label : "none") + ")");
            Check(!SidMapMarkers.Areas.Any(a => a.name == "PORT SIDNEY MARINA" || a.name == "PIER HOTEL"), "the map no longer names the Port Sidney Marina or the Pier Hotel");

            // ---- outside
            var outside = store.outside;
            var front = pivot + Vector3.up * ground;
            CameraAt(front + fwd * 22f + Vector3.up * 6f - right * 4f, front + Vector3.up * 3f - right * 4f - fwd * 4f, 55); yield return Capture("01-from-needle-street");
            CameraAt(front + fwd * 11f + right * 2f + Vector3.up * 1.7f, front + Vector3.up * 2.6f + right * 4f, 58); yield return Capture("02-front-porch");
            CameraAt(front + fwd * 12f - right * 21f + Vector3.up * 2.2f, front - right * 17f + Vector3.up * 2.8f - fwd * 5f, 56); yield return Capture("03-needle-street");
            CameraAt(front - fwd * 32f + right * 2f + Vector3.up * 5f, front - fwd * 10f + Vector3.up * 3f, 58); yield return Capture("04-back-garden-and-terrace");
            CameraAt(front - fwd * 20f - right * 20f + Vector3.up * 4f, front - fwd * 21.5f - right * 6.5f + Vector3.up * 1f, 58); yield return Capture("05-kitchen-garden");
            CameraAt(front + fwd * 30f + right * 55f + Vector3.up * 26f, front + right * 25f - fwd * 10f, 58); yield return Capture("06-with-the-open-water");
            CameraAt(new Vector3(-25, 80, 120), new Vector3(10, 0, 160), 60); yield return Capture("07-where-the-marina-was");
            CameraAt(new Vector3(-40, 35, 70), new Vector3(5, 0, 105), 60); yield return Capture("08-where-the-hotel-was");
            SidSave.State.minutes = 21.5f * 60;
            CameraAt(front + fwd * 18f + Vector3.up * 4f, front + Vector3.up * 3f, 56); yield return Capture("09-front-night", 2f);
            SidSave.State.minutes = 13 * 60;

            // ---- a walking route from Beacon Avenue to the door
            var from = SidCozyData.Get("beacon")?.stand ?? new Vector3(-101f, 0, -11f);
            var path = new NavMeshPath();
            bool route = NavMesh.SamplePosition(from, out var fh, 4f, NavMesh.AllAreas) && NavMesh.SamplePosition(outside.position, out var th, 4f, NavMesh.AllAreas)
                && NavMesh.CalculatePath(fh.position, th.position, NavMesh.AllAreas, path) && path.status == NavMeshPathStatus.PathComplete;
            Check(route, "a walking route leads from the Beacon Avenue taxi stand to Grace's front gate");

            // ---- in by the front door
            SidCamera.I.mode = SidCamera.CamMode.Follow;
            player.Teleport(outside.position, outside.eulerAngles.y + 180);
            yield return new WaitForSecondsRealtime(0.5f);
            var door = player.Target;
            Check(door && door.kind == SidKind.Door && door.target && SidRoom.Of(door.target) == store.room && PromptShows("Visit · Grace's House"), "E prompt at the front door: \"Visit · Grace's House\" (" + (door ? door.Prompt : "none") + ")");
            if (door) game.Interact(door);
            yield return new WaitForSecondsRealtime(1.8f);
            Check(player.InInterior && SidRoom.Current == store.room && house.PlayerInside, "the front door takes you inside");
            yield return Capture("10-arrive-follow-cam", 0.6f);
            Check(SidMapMarkers.PlaceOnMap(player.transform.position, true) == store.DoorPosition, "on the map a visitor inside is at Grace's front door");
            var room = store.room.transform;
            Vector3 G(float x, float y, float z) => room.TransformPoint(new Vector3(x, y, z));
            Vector3 U(float x, float y, float z) => room.TransformPoint(new Vector3(x + 40f, y, z));
            CameraAt(G(4.0f, 1.65f, -0.5f), G(4.0f, 1.5f, -8f), 68); yield return Capture("11-vestibule");
            CameraAt(G(5.4f, 2.0f, -5.0f), G(-3.0f, 1.3f, -8.0f), 70); yield return Capture("12-great-room-fireplace");
            CameraAt(G(-3.4f, 2.2f, -5.0f), G(3.0f, 1.2f, -12.4f), 70); yield return Capture("13-kitchen-and-dining");
            CameraAt(G(-5.0f, 2.3f, -0.6f), G(-8.0f, 1.0f, -9.5f), 72); yield return Capture("14-studio");
            CameraAt(G(-7.0f, 2.2f, -12.6f), G(-7.0f, 1.0f, -3.0f), 70); yield return Capture("15-studio-towards-the-street");
            CameraAt(G(6.6f, 1.9f, -4.9f), G(9.0f, 0.9f, -8.4f), 66); yield return Capture("16-den");
            CameraAt(G(6.6f, 1.9f, -3.9f), G(9.2f, 0.9f, -0.2f), 66); yield return Capture("17-office");
            CameraAt(G(-1.0f, 1.8f, -4.0f), G(-3.6f, 0.8f, -0.5f), 66); yield return Capture("18-small-bedroom");
            CameraAt(U(-4.5f, 2.1f, -6.9f), U(-8.8f, 0.9f, -11.5f), 70); yield return Capture("19-graces-bedroom");
            CameraAt(U(0.4f, 1.7f, -1.0f), U(-0.4f, 1.0f, -12.5f), 66); yield return Capture("20-upstairs-hall");
            CameraAt(U(1.2f, 1.8f, -0.6f), U(4.4f, 0.8f, -5.0f), 66); yield return Capture("21-west-bedroom");
            SidSave.State.minutes = 20.5f * 60;
            CameraAt(G(5.4f, 2.0f, -5.0f), G(-3.0f, 1.3f, -8.0f), 70); yield return Capture("22-great-room-evening", 1.0f);
            SidSave.State.minutes = 13 * 60;

            // ---- the windows are see-through: a camera in the house above, where you would stand, looks out through its walls
            SidCamera.I.mode = SidCamera.CamMode.Follow;
            game.PlaceAt(new SidSpawn { pos = G(0.5f, 0.05f, -8.6f), yaw = room.eulerAngles.y + 180, room = store.room, interior = true });
            yield return new WaitForSecondsRealtime(0.8f);
            var winCam = house.transform.Find("Grace's House window camera");
            var wc = winCam ? winCam.GetComponent<Camera>() : null;
            bool above = wc && wc.transform.position.y > ground && Vector3.ProjectOnPlane(wc.transform.position - kit.position, Vector3.up).magnitude < 30f;
            Check(Shader.GetGlobalFloat("_SidPortalOn") > 0.5f && wc && wc.targetTexture && above && (wc.cullingMask & (1 << SidGraceHouse.ExteriorLayer)) == 0,
                "the windows are see-through: the window camera looks out from the house above (" + (wc ? wc.transform.position.ToString("F1") : "none") + "), through its own walls");
            yield return Capture("12c-see-through-great-room", 0.6f);
            game.PlaceAt(new SidSpawn { pos = G(-1.6f, 0.05f, -2.4f), yaw = room.eulerAngles.y, room = store.room, interior = true });
            yield return Capture("18b-see-through-picture-window", 0.8f);

            // ---- the windows: each its own view of the town, blended by the clock; sunlight on the floor by day only
            var cards = house.views.Where(r => r).ToList();
            var mats = cards.Select(r => r.sharedMaterial).Where(m => m).ToList();
            Check(house.baked && mats.All(m => m.shader && m.shader.name == "Sidney/WindowView" && m.GetTexture("_DayTex") && m.GetTexture("_NightTex") && m.GetTexture("_MaskTex")),
                "every window shows its own view of the town (" + cards.Count + " windows, " + mats.Select(m => m.GetTexture("_DayTex")).Distinct().Count() + " different views; day, golden hour and night)");
            SidSave.State.minutes = 9 * 60; yield return new WaitForSecondsRealtime(0.6f);
            int morning = house.patches.Count(p => p && p.enabled);
            float dawnNight = Shader.GetGlobalFloat("_SidViewNight");
            CameraAt(G(4.0f, 1.65f, -0.5f), G(4.0f, 1.5f, -8f), 68); yield return Capture("11b-vestibule-morning");
            SidSave.State.minutes = 22 * 60; yield return new WaitForSecondsRealtime(0.6f);
            int nightPatches = house.patches.Count(p => p && p.enabled);
            float nightBlend = Shader.GetGlobalFloat("_SidViewNight");
            CameraAt(G(5.4f, 2.0f, -5.0f), G(-3.0f, 1.3f, -8.0f), 70); yield return Capture("12b-great-room-night", 1.0f);
            SidSave.State.minutes = 17.5f * 60; yield return new WaitForSecondsRealtime(0.6f);
            float duskBlend = Shader.GetGlobalFloat("_SidViewDusk");
            CameraAt(U(-4.5f, 2.1f, -6.9f), U(-6.8f, 1.2f, -13.2f), 66); yield return Capture("19b-graces-bedroom-golden-hour", 1.0f);
            SidSave.State.minutes = 13 * 60; yield return new WaitForSecondsRealtime(0.6f);
            Check(morning > 0 && nightPatches == 0 && nightBlend > 0.95f && dawnNight < 0.05f && duskBlend > 0.3f,
                "daylight follows the clock: " + morning + " sunlit patches at 9 am, " + nightPatches + " at 10 pm; the views show night at 10 pm (" + nightBlend.ToString("F2") + "), golden hour at 5:30 pm (" + duskBlend.ToString("F2") + ")");

            // ---- walking through the ground floor with the controller
            SidCamera.I.mode = SidCamera.CamMode.Follow;
            void Inside(Vector3 at, float y) => game.PlaceAt(new SidSpawn { pos = at, yaw = y, room = store.room, interior = true });
            Inside(G(4.0f, 0.05f, -1.4f), room.eulerAngles.y + 180);
            yield return null;
            bool ok = false;
            foreach (var wp in new[] { G(4.2f, 0, -3.6f), G(4.2f, 0, -5.4f), G(3.0f, 0, -9.2f), G(-2.6f, 0, -9.6f), G(-3.6f, 0, -11.0f), G(-5.4f, 0, -11.0f), G(-7.0f, 0, -12.3f),
                G(-5.2f, 0, -8.0f), G(-5.2f, 0, -3.0f), G(-5.2f, 0, -11.1f), G(-3.6f, 0, -11.0f), G(4.5f, 0, -9.3f), G(5.4f, 0, -9.3f), G(8.0f, 0, -9.2f), G(5.4f, 0, -9.3f), G(5.2f, 0, -6.6f), G(7.0f, 0, -6.6f), G(5.2f, 0, -6.6f), G(4.2f, 0, -3.6f), G(5.6f, 0, -2.5f), G(7.4f, 0, -2.5f), G(5.6f, 0, -2.5f), G(4.2f, 0, -3.6f),
                G(4.2f, 0, -5.2f), G(-1.2f, 0, -5.2f), G(-1.2f, 0, -2.5f), G(-1.2f, 0, -5.2f), G(0.5f, 0, -5.0f), G(0.5f, 0, -2.6f) })
            {
                yield return Walk(player, wp, 12f, r => ok = r);
                Check(ok, "walk to " + room.InverseTransformPoint(wp).ToString("F1") + " (clear path)");
            }
            // ---- the stairs up, a walk upstairs, and down
            var up = SidInteractable.All.FirstOrDefault(i => i && i.kind == SidKind.Door && i.verb == "Go upstairs" && SidRoom.Of(i.transform) == store.room);
            var downDoor = SidInteractable.All.FirstOrDefault(i => i && i.kind == SidKind.Door && i.verb == "Go downstairs" && SidRoom.Of(i.transform) == store.room);
            Check(up && downDoor, "E points at the foot and the head of the stairs");
            if (up)
            {
                Inside(up.transform.position - Vector3.up * 0.95f + room.TransformDirection(new Vector3(0.5f, 0, -0.35f)), room.eulerAngles.y + 300);
                yield return null; yield return null; yield return new WaitForSecondsRealtime(0.1f);
                Check(player.Target == up && PromptShows("Go upstairs · Stairs"), "E prompt at the foot of the stairs (" + (player.Target ? player.Target.Prompt : "none") + ")");
                game.Interact(up); yield return new WaitForSecondsRealtime(1.6f);
                Check(SidRoom.Current == store.room && Vector3.Distance(player.transform.position, up.target.position) < 1.2f, "E at the stairs takes you upstairs");
                yield return Capture("23-upstairs-arrive", 0.5f);
                // every bedroom, and into every bathroom through its door (nothing stands in a doorway)
                foreach (var wp in new[] { U(0.2f, 0, -11.9f), U(-3.0f, 0, -11.9f), U(-6.0f, 0, -11.0f), U(-5.0f, 0, -8.15f), U(-3.4f, 0, -8.15f), U(-5.0f, 0, -8.15f), U(-6.0f, 0, -11.0f), U(-3.0f, 0, -11.9f),
                    U(0.2f, 0, -11.9f), U(2.0f, 0, -11.9f), U(2.0f, 0, -10.5f), U(3.6f, 0, -9.0f), U(3.6f, 0, -7.95f), U(2.2f, 0, -7.95f), U(3.6f, 0, -7.95f), U(3.6f, 0, -9.0f), U(2.0f, 0, -10.5f),
                    U(2.0f, 0, -11.9f), U(0.2f, 0, -11.9f), U(0.2f, 0, -5.3f), U(-0.3f, 0, -4.7f), U(-0.3f, 0, -2.1f), U(-2.8f, 0, -2.1f), U(-6.5f, 0, -2.5f), U(-5.0f, 0, -5.15f), U(-3.4f, 0, -5.15f),
                    U(-5.0f, 0, -5.15f), U(-6.5f, 0, -2.5f), U(-2.8f, 0, -2.1f), U(-0.3f, 0, -2.1f), U(2.0f, 0, -2.1f), U(2.3f, 0, -3.4f), U(3.4f, 0, -3.6f), U(3.6f, 0, -5.15f), U(2.2f, 0, -5.15f),
                    U(3.6f, 0, -5.15f), U(3.4f, 0, -3.6f), U(2.3f, 0, -3.4f), U(2.0f, 0, -2.1f), U(-0.3f, 0, -2.1f), U(-0.3f, 0, -4.7f), U(0.2f, 0, -5.3f), U(0.2f, 0, -9.6f) })
                {
                    yield return Walk(player, wp, 12f, r => ok = r);
                    Check(ok, "upstairs: walk to " + (room.InverseTransformPoint(wp) - new Vector3(40, 0, 0)).ToString("F1") + " (clear path)");
                }
                if (downDoor)
                {
                    Inside(downDoor.transform.position - Vector3.up * 0.95f + room.TransformDirection(Vector3.right) * 1.1f, room.eulerAngles.y + 270);
                    yield return null; yield return null; yield return new WaitForSecondsRealtime(0.1f);
                    Check(player.Target == downDoor, "E prompt at the head of the stairs (" + (player.Target ? player.Target.Prompt : "none") + ")");
                    game.Interact(downDoor); yield return new WaitForSecondsRealtime(1.6f);
                    Check(SidRoom.Current == store.room && Vector3.Distance(player.transform.position, downDoor.target.position) < 1.2f, "E at the stair head takes you back down");
                }
            }

            // ---- seats: one of each kind
            var seats = SidInteractable.All.Where(i => i && i.kind == SidKind.Seat && SidRoom.Of(i.transform) == store.room).ToList();
            Info("seats: " + string.Join(", ", seats.GroupBy(s => s.label).Select(g => g.Key + " " + g.Count())));
            Check(seats.Count >= 20, "seats in the house (" + seats.Count + ")");
            bool shot = false;
            foreach (var s in seats.GroupBy(s => s.label).Select(g => g.First()))
            {
                var back = -s.seat.forward; var side = Vector3.Cross(Vector3.up, back);
                // stand where a player would, beside or in front of the seat, wherever there is room for the capsule
                var stand = new[] { s.seat.forward * 0.9f, back * 0.6f, side * 0.75f, -side * 0.75f, s.seat.forward * 1.3f }.Select(o => s.seat.position + o + Vector3.up * 0.05f)
                    .FirstOrDefault(c => !Physics.CheckCapsule(c + Vector3.up * 0.35f, c + Vector3.up * 1.4f, 0.3f, ~0, QueryTriggerInteraction.Ignore));
                if (stand == Vector3.zero) stand = s.seat.position + s.seat.forward * 0.9f;
                Inside(stand, Quaternion.LookRotation(Vector3.ProjectOnPlane(s.transform.position - stand, Vector3.up).normalized).eulerAngles.y);
                yield return null; yield return null; yield return new WaitForSecondsRealtime(0.05f);
                if (player.Target != s) { Check(false, s.label + ": E prompt shows (" + (player.Target ? player.Target.Prompt : "none") + ")"); continue; }
                game.Interact(player.Target); yield return null;
                bool seated = player.IsSeated && player.SeatedOn == s;
                Check(seated, s.label + ": sits the player down");
                if (seated && !shot) { shot = true; CameraAt(s.seat.position + back * 2.4f + Vector3.up * 1.8f, s.seat.position + Vector3.up * 0.8f, 55); yield return Capture("24-seated"); SidCamera.I.mode = SidCamera.CamMode.Follow; }
                player.Stand(); yield return null; yield return null;
                Check(!player.IsSeated, s.label + ": stands up again");
            }
            // ---- the points answer
            var points = SidInteractable.All.Where(i => i && i.kind == SidKind.Visit && SidRoom.Of(i.transform) == store.room).ToList();
            Check(points.Count >= 10, "things to look at in the house (" + points.Count + ": " + string.Join(", ", points.Select(p => p.id).Distinct()) + ")");
            int before = errors; foreach (var pt in points) SidGraceHouse.Use(pt);
            Check(errors == before, "every point answers with a note");

            // ---- out by the front door, in and out by the terrace doors
            var exit = SidInteractable.All.FirstOrDefault(i => i && i.kind == SidKind.Door && i.target == store.outside && SidRoom.Of(i.transform) == store.room);
            Check(exit, "the front door from inside");
            if (exit) { Inside(G(4.0f, 0.05f, -1.4f), room.eulerAngles.y); yield return null; yield return null; Check(player.Target == exit && PromptShows("Leave · Back out to " + poi.S("street")), "E prompt at the front door inside (" + (player.Target ? player.Target.Prompt : "none") + ")"); game.Interact(exit); yield return new WaitForSecondsRealtime(1.8f); }
            Check(!player.InInterior && !SidRoom.Current && Vector3.Distance(player.transform.position, store.outside.position) < 1.5f, "leaving puts you on the front walk to " + poi.S("street"));
            yield return Capture("25-back-outside", 0.4f);
            ok = false; yield return Walk(player, outside.position + fwd * 2.2f, 8f, r => ok = r);
            Check(ok, "walk from the front walk out through the gate");
            var terrace = house.terrace;
            player.Teleport(terrace.position, terrace.eulerAngles.y + 180); yield return new WaitForSecondsRealtime(0.5f);
            var tdoor = player.Target;
            Check(tdoor && tdoor.kind == SidKind.Door && SidRoom.Of(tdoor.target) == store.room, "E prompt at the terrace doors (" + (tdoor ? tdoor.Prompt : "none") + ")");
            if (tdoor) game.Interact(tdoor); yield return new WaitForSecondsRealtime(1.8f);
            Check(SidRoom.Current == store.room, "the terrace doors take you inside, into the dining nook");
            var texit = SidInteractable.All.FirstOrDefault(i => i && i.kind == SidKind.Door && i.target == terrace && SidRoom.Of(i.transform) == store.room);
            if (texit) { game.Interact(texit); yield return new WaitForSecondsRealtime(1.8f); }
            Check(texit && !SidRoom.Current && Vector3.Distance(player.transform.position, terrace.position) < 1.5f, "and back out onto the terrace");
            ok = false; yield return Walk(player, terrace.position - fwd * 3.5f, 8f, r => ok = r);
            Check(ok, "walk from the terrace down onto the lawn");

            // ---- Grace comes home and is in her studio
            var grace = SidNPC.All.FirstOrDefault(n => n && n.castId == SidGraceHouse.EstateId);
            Check(grace && grace.homeInside && Vector3.Distance(grace.homeDoor, store.outside.position) < 0.5f, "Grace's home door is her front walk, and she has a place inside");
            if (grace)
            {
                SidSave.State.minutes = 21 * 60; grace.Replan(); yield return new WaitForSecondsRealtime(0.5f);
                Check(grace.InsideHome && Vector3.Distance(grace.transform.position, grace.homeInside.position) < 0.3f && grace.GetComponentsInChildren<Renderer>().Any(r => r.enabled), "at 9 pm Grace is home, in her studio, and can be seen there");
                Inside(G(-7.1f, 0.05f, -6.0f), room.eulerAngles.y + 180); yield return new WaitForSecondsRealtime(0.5f);
                Check(SidGraceHouse.OwnerHome, "the house knows Grace is in");
                CameraAt(G(-5.2f, 1.8f, -7.0f), grace.transform.position + Vector3.up * 1.0f, 55); yield return Capture("26-grace-in-her-studio", 1f);
                SidSave.State.minutes = 9 * 60; grace.Replan(); yield return new WaitForSecondsRealtime(0.5f);
                Check(!grace.InsideHome && grace.transform.position.y > -5f, "in the morning she has gone out again");
                SidSave.State.minutes = 13 * 60;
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
