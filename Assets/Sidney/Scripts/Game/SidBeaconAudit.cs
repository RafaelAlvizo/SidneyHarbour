using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.AI;

namespace SidneyHarbor.Game
{
    /// <summary>Opt-in Beacon Avenue consolidation check (-sidneyBeaconAudit [dir]): the shops stand on Beacon Avenue only, and
    /// the neighbour homes on the old storefront lots work as houses do in the real game.  Every store's street door, map
    /// marker and walking route is on Beacon Avenue (the Fish Market on Beacon Wharf); no storefront, shop prompt or store is
    /// left off it; every home stands on its lot with no prompt.  On a sample of homes (the arcade's former lot on First
    /// Street, the waterfront, both avenues and a block end) the player, with its own controller and collision, walks in from
    /// the pavement through the gate to the porch steps, is stopped by the house's wall and by the side hedge, and walks back
    /// out.  Screenshots and checks.txt go to the folder given (default LocalToolData/BeaconAudit next to the build).</summary>
    public sealed class SidBeaconAudit : MonoBehaviour
    {
        readonly List<string> results = new List<string>();
        string folder;
        int failures, errors;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (Environment.GetCommandLineArgs().Contains("-sidneyBeaconAudit") && !FindAnyObjectByType<SidBeaconAudit>())
                new GameObject("Beacon audit").AddComponent<SidBeaconAudit>();
        }

        void Awake()
        {
            var args = Environment.GetCommandLineArgs();
            int i = Array.IndexOf(args, "-sidneyBeaconAudit");
            folder = i >= 0 && i + 1 < args.Length && !args[i + 1].StartsWith("-") ? args[i + 1]
                : Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "..", "LocalToolData", "BeaconAudit"));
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

        IEnumerator Capture(string name, float delay = 0.6f)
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

        /// <summary>Wait until a new game has really begun: its loading picture gone, the player free to act and left where they are.</summary>
        internal static IEnumerator Ready()
        {
            float until = Time.realtimeSinceStartup + 60, still = 0; var at = Vector3.one * 9999;
            while (Time.realtimeSinceStartup < until && still < 2f)
            {
                var p = SidPlayer.I; bool free = p && SidGame.I && SidGame.I.CanUseGameplayInput && !SidTownLoading.Visible && (p.transform.position - at).magnitude < 0.05f;
                still = free ? still + Time.unscaledDeltaTime : 0; if (p) at = p.transform.position;
                yield return null;
            }
        }

        /// <summary>A thing with a prompt that belongs to a home's lot (a parked car, a pet or a person passing is not).</summary>
        internal static bool OfALot(SidInteractable i) => i && i.transform.position.y > -5f && i.kind != SidKind.Npc && i.kind != SidKind.Vehicle && i.kind != SidKind.Pet
            && !i.GetComponentInParent<SidNetPlayer>() && !i.GetComponentInParent<SidPlayer>();

        /// <summary>What stands in the way of a walk that got stuck (for the report).</summary>
        internal static string InTheWay(SidPlayer p, Vector3 to)
        {
            var from = p.transform.position; var d = Vector3.ProjectOnPlane(to - from, Vector3.up);
            var ahead = Physics.CapsuleCastAll(from + Vector3.up * 0.45f, from + Vector3.up * 1.1f, 0.28f, d.normalized, 0.6f, ~0, QueryTriggerInteraction.Ignore).OrderBy(h => h.distance).Select(h => h.collider);
            var low = Physics.OverlapSphere(from + Vector3.up * 0.3f + d.normalized * 0.4f, 0.3f, ~0, QueryTriggerInteraction.Ignore);
            var hits = ahead.Concat(low).Distinct().Where(c => !c.transform.IsChildOf(p.transform)).Take(6)
                .Select(c => (c.transform.parent ? c.transform.parent.name + "/" : "") + c.name + " " + c.bounds.center.ToString("F1") + " top " + c.bounds.max.y.ToString("F2"));
            return "stuck at " + from.ToString("F2") + ", " + d.magnitude.ToString("F2") + " m to go; in the way: " + string.Join(", ", hits);
        }

        static IEnumerator Walk(SidPlayer p, Vector3 to, float seconds, Action<bool> done, float speed = 2.3f)
        {
            float t = 0;
            while (t < seconds)
            {
                var d = Vector3.ProjectOnPlane(to - p.transform.position, Vector3.up);
                if (d.magnitude < 0.35f) { done(true); yield break; }
                p.transform.rotation = Quaternion.LookRotation(d.normalized);
                p.Navigation.Move(d.normalized, speed, -2f, Time.deltaTime, false);     // outdoors: the step a player really takes there
                t += Time.deltaTime;
                yield return null;
            }
            done(Vector3.ProjectOnPlane(to - p.transform.position, Vector3.up).magnitude < 0.35f);
        }

        /// <summary>Where a shop may stand (TOWN_RULES ST-6): Beacon Avenue or Beacon Wharf, or the street its place in the data names.</summary>
        public static bool InPlace(Vector3 p) => OnBeacon(p) || SidMapMarkers.AtOwnStreet(p);

        /// <summary>Beacon Avenue, or Beacon Wharf (the pier at its seaward end, past the roundabout: the Fish Market).</summary>
        /// (A corner shop's door can lie nearer a cross street's centre line, so this measures to Beacon Avenue itself: the
        /// street graph's edges whose nodes lie on z = 0; the shopfronts stand 12.5 m from its centre line.)
        public static bool OnBeacon(Vector3 p)
        {
            foreach (var (ea, eb) in SidCozyData.Edges)
            {
                var a = SidCozyData.Nodes[ea]; var b = SidCozyData.Nodes[eb];
                if (Mathf.Abs(a.z) > 0.5f || Mathf.Abs(b.z) > 0.5f) continue;
                var ab = b - a; ab.y = 0; var ap = p - a; ap.y = 0;
                float t = Mathf.Clamp01(Vector3.Dot(ap, ab) / Mathf.Max(1e-4f, ab.sqrMagnitude));
                if ((ap - ab * t).magnitude < 16f) return true;
            }
            return p.x > -18f && Mathf.Abs(p.z) < 30f;          // Beacon Wharf, past the roundabout
        }

        IEnumerator Run()
        {
            yield return new WaitForSecondsRealtime(5);
            SidGame.I.NewGame("Beacon check", new SidLook());
            yield return new WaitForSecondsRealtime(6);
            yield return Ready();
            var player = SidPlayer.I;
            SidWorld.I.clockRunning = false; SidSave.State.minutes = 13 * 60;

            // ---- the shops: Beacon Avenue, or the street their place in the data names (SH-087)
            var stores = SidStore.All.Where(s => s && s.kind != SidStore.Kind.Home && s.kind != SidStore.Kind.Residence).OrderBy(s => s.id).ToList();      // (homes are no shops: ST-6)
            foreach (var s in stores) Info("store " + s.id + " (" + s.label + ", " + s.kind + ") door " + s.DoorPosition.ToString("F1") + " on " + (OnBeacon(s.DoorPosition) ? (s.DoorPosition.x > -18f ? "Beacon Wharf" : "Beacon Ave") : SidMapMarkers.NearestStreet(s.DoorPosition, 30f) ?? "?"));
            var off = stores.Where(s => !InPlace(s.DoorPosition)).Select(s => s.label).ToList();
            Check(stores.Count > 0 && off.Count == 0, "every store (" + stores.Count + ": shops, counters, apartment lobbies) opens onto Beacon Avenue, Beacon Wharf or its own street" + (off.Count > 0 ? "; off it: " + string.Join(", ", off) : ""));
            foreach (var (id, street) in new[] { ("library", "Sidney Ave"), ("cafe", "Bevan Ave"), ("stitchery", "Third St"), ("arcade", "Fourth St") })
                Check(SidStore.Get(id) && SidMapMarkers.ShopStreet(id) == street && SidMapMarkers.AtOwnStreet(SidStore.Get(id).DoorPosition, id), "'" + id + "' has its door on " + street);
            var places = stores.Where(s => s.kind != SidStore.Kind.Apartment).ToList();
            int main = places.Count(s => OnBeacon(s.DoorPosition));
            Check(main >= 6 && places.Count - main == 4, "places near the main street: " + main + ", on other streets: " + (places.Count - main));
            float apart = float.MaxValue; foreach (var a in places.Where(s => !OnBeacon(s.DoorPosition))) foreach (var b in places) if (a != b) apart = Mathf.Min(apart, Vector3.Distance(a.DoorPosition, b.DoorPosition));
            Check(apart > 30f, "the places off Beacon Avenue stand on their own (the nearest other place is " + apart.ToString("F0") + " m away)");
            foreach (var id in new[] { "books", "cafe", "library", "supplies", "bank", "market", "flowers", "stitchery", "dept", "arcade", "restaurant", "realestate", "dealership", "fishmarket", "theater" })
                Check(SidStore.Get(id), "the store '" + id + "' is still in the town" + (SidStore.Get(id) ? " (" + SidStore.Get(id).label + ")" : ""));
            Check(stores.Count(s => s.kind == SidStore.Kind.Apartment) == 3, "the three Beacon Avenue apartment blocks keep their lobbies (" + string.Join(", ", stores.Where(s => s.kind == SidStore.Kind.Apartment).Select(s => s.label)) + ")");
            var shopKinds = new HashSet<SidKind> { SidKind.Shop, SidKind.Market, SidKind.Florist, SidKind.Cafe, SidKind.Arcade, SidKind.Restaurant, SidKind.CoffeeShop, SidKind.Library, SidKind.Bank, SidKind.Stitchery, SidKind.DepartmentStore, SidKind.Theater };
            var prompts = SidInteractable.All.Where(i => i && i.transform.position.y > -5f && (shopKinds.Contains(i.kind) || (i.kind == SidKind.Door && (i.verb == "Go inside" || i.verb == "Enter the lobby")))).ToList();
            var offPrompts = prompts.Where(i => !InPlace(i.transform.position)).Select(i => i.label + " " + i.transform.position.ToString("F1")).ToList();
            Check(offPrompts.Count == 0, "every shop prompt and shop door in the street (" + prompts.Count + ") is on Beacon Avenue, Beacon Wharf or its shop's street" + (offPrompts.Count > 0 ? "; off it: " + string.Join("; ", offPrompts) : ""));
            var town = GameObject.Find("Sidney (town)")?.transform;
            var storefronts = town ? town.GetComponentsInChildren<Transform>(false).Where(t => t.parent && (t.parent.name == "Storybook buildings" || t.parent.name == "Cozy buildings")
                && (t.name.StartsWith("cozy_shop") || t.name.StartsWith("cozy_apartment"))).ToList() : new List<Transform>();
            var offFronts = storefronts.Where(t => !OnBeacon(t.position + t.forward * 3f)).Select(t => t.name + " " + t.position.ToString("F0")).ToList();
            Check(storefronts.Count > 0 && offFronts.Count == 0, "every storefront building (" + storefronts.Count + ") stands on Beacon Avenue" + (offFronts.Count > 0 ? "; off it: " + string.Join("; ", offFronts.Take(10)) : ""));
            // the map: markers and activities at the stores' doors, and a walking route to each
            var acts = SidMapMarkers.Activities();
            var offActs = acts.Where(a => stores.Any(s => Vector3.Distance(s.DoorPosition, a.pos) < 0.5f) && !InPlace(a.pos)).Select(a => a.label).ToList();
            Check(offActs.Count == 0, "the map's shop activities sit at the shops' doors (" + string.Join(", ", acts.Where(a => stores.Any(s => Vector3.Distance(s.DoorPosition, a.pos) < 0.5f)).Select(a => a.label)) + ")");
            var from = SidCozyData.Get("beacon")?.stand ?? new Vector3(-101f, 0, -11f);
            var path = new NavMeshPath(); var noRoute = new List<string>();
            NavMesh.SamplePosition(from, out var fromHit, 4f, NavMesh.AllAreas);
            foreach (var s in stores.Where(s => s.kind != SidStore.Kind.Apartment))
            {
                bool ok = NavMesh.SamplePosition(s.DoorPosition, out var toHit, 4f, NavMesh.AllAreas) && NavMesh.CalculatePath(fromHit.position, toHit.position, NavMesh.AllAreas, path) && path.status == NavMeshPathStatus.PathComplete;
                if (!ok) noRoute.Add(s.label);
            }
            Check(noRoute.Count == 0, "a walking route leads from the Beacon Avenue taxi stand to every shop's door" + (noRoute.Count > 0 ? "; none to: " + string.Join(", ", noRoute) : ""));

            // ---- the homes
            var homes = FindObjectsByType<SidNeighbourHome>(FindObjectsInactive.Exclude).Where(SidCozyData.IsPlannedHome).OrderBy(h => h.street).ThenBy(h => h.lotCenter.x).ThenBy(h => h.lotCenter.y).ToList();
            Check(homes.Count == SidCozyData.HomeCount && homes.Count > 0, "a neighbour home stands on each of the " + SidCozyData.HomeCount + " planned lots (" + homes.Count + ": " + string.Join(", ", homes.GroupBy(h => h.street).Select(g => g.Key + " " + g.Count())) + ")");
            var withPrompt = homes.Where(h => SidInteractable.All.Any(i => OfALot(i) && h.Contains(i.transform.position, -0.3f))).Select(h => h.name + " " + h.transform.position.ToString("F0") + " " + string.Join("+", SidInteractable.All.Where(i => OfALot(i) && h.Contains(i.transform.position, -0.3f)).Select(i => i.kind + ":" + i.id + ":" + i.label + " under " + (i.transform.parent ? i.transform.parent.name : "-")))).ToList();
            Check(withPrompt.Count == 0, "no home has a shop prompt, door prompt or any other interaction on its lot" + (withPrompt.Count > 0 ? ": " + string.Join("; ", withPrompt.Take(6)) : ""));
            var former = new Vector3(-108.1f, 0f, -49.75f);
            var formerHome = homes.FirstOrDefault(h => h.Contains(former));
            Check(formerHome, "the Harbor Arcade's former lot on First Street holds a home" + (formerHome ? " (" + formerHome.design + ")" : ""));
            Check(!SidStore.All.Any(s => s && Vector3.ProjectOnPlane(s.DoorPosition - former, Vector3.up).magnitude < 12f), "no store door is left at the arcade's former lot");

            // walk a sample: the former arcade lot, a waterfront home, one on each avenue and a block end
            var sample = new List<SidNeighbourHome>();
            if (formerHome) sample.Add(formerHome);
            foreach (var street in new[] { "Waterfront Walkway", "Sidney Ave", "Bevan Ave", "Third St" })
            {
                var hs = homes.Where(h => h.street == street && !sample.Contains(h)).ToList();
                if (hs.Count > 0) sample.Add(hs[hs.Count / 2]);
            }
            int shotN = 0;
            foreach (var h in sample)
            {
                string tag = h.street + " " + h.transform.position.ToString("F0");
                var f = h.LotRotation * Vector3.forward; var r = h.LotRotation * Vector3.right;
                var start = h.gate + f * 1.3f; start.y = SidCozyData.Ground(start, h.gate.y) + 0.1f;
                player.Teleport(start, Quaternion.LookRotation(-f).eulerAngles.y);
                yield return new WaitForSecondsRealtime(0.6f);
                bool reached = false;
                yield return Walk(player, h.gate - f * 0.8f, 6f, x => reached = x);
                if (!reached) { results.Add("INFO " + InTheWay(player, h.gate - f * 0.8f)); CameraAt(h.gate + f * 6f + Vector3.up * 3f + r * 3f, h.gate + Vector3.up * 0.5f, 55); yield return Capture("90-stuck-" + h.street.Replace(' ', '-').ToLowerInvariant(), 0.5f); SidCamera.I.mode = SidCamera.CamMode.Follow; }
                Check(reached, tag + ": in from the pavement through the gate");
                bool steps = false;
                yield return Walk(player, h.steps + f * 0.3f, 10f, x => steps = x);
                Check(steps, tag + ": along the front path to the porch steps");
                // the house is solid: walking on at the front wall leaves you outside it
                var wall = h.transform.position - h.transform.forward * 2.5f;
                bool through = false;
                yield return Walk(player, wall, 4f, x => through = x);
                float behind = Vector3.Dot(player.transform.position - h.transform.position, h.transform.forward);
                Check(!through && behind > -0.4f, tag + ": the house's front wall stops you (" + behind.ToString("F2") + " m from it)");
                if (shotN < 3) { CameraAt(h.gate + f * 9f + Vector3.up * 3.2f + r * 3f, h.transform.position + Vector3.up * 2.5f, 55); yield return Capture((++shotN).ToString("00") + "-home-" + h.street.Replace(' ', '-').ToLowerInvariant(), 0.8f); }
                // the side hedge: from the lawn, walking across the lot line stops at the hedge
                var lawn = new Vector3(h.lotCenter.x, 0, h.lotCenter.y) + r * (h.lotSize.x / 2 - 0.9f) + f * (h.lotSize.y / 2 - 1.4f); lawn.y = SidCozyData.Ground(lawn, h.gate.y) + 0.2f;
                player.Teleport(lawn, Quaternion.LookRotation(r).eulerAngles.y);
                yield return new WaitForSecondsRealtime(0.5f);
                var across = lawn + r * 2.5f;
                bool crossed = false;
                yield return Walk(player, across, 3f, x => crossed = x);
                float side = Vector3.Dot(player.transform.position - new Vector3(h.lotCenter.x, 0, h.lotCenter.y), r);
                Check(!crossed && side < h.lotSize.x / 2 + 0.1f, tag + ": the side hedge stops you at the lot line (" + (side - h.lotSize.x / 2).ToString("F2") + " m)");
                // and back out the way you came
                player.Teleport(h.steps + f * 0.5f + Vector3.up * 0.1f, Quaternion.LookRotation(f).eulerAngles.y);
                yield return new WaitForSecondsRealtime(0.4f);
                bool outAgain = false;
                yield return Walk(player, h.gate + f * 1.2f, 10f, x => outAgain = x);
                Check(outAgain, tag + ": back out through the gate to the pavement");
            }
            // pictures: the old Sidney Avenue shop row from the street, the waterfront, Beacon Avenue's shops, and dusk
            CameraAt(new Vector3(-215, 6, 92), new Vector3(-200, 3, 66), 55); yield return Capture("10-sidney-ave-homes", 0.8f);
            CameraAt(new Vector3(-12, 3.5f, -60), new Vector3(-30, 2.5f, -110), 55); yield return Capture("11-waterfront-homes", 0.8f);
            CameraAt(new Vector3(-120, 5, 0), new Vector3(-150, 3, -14), 60); yield return Capture("12-beacon-ave-shops", 0.8f);
            foreach (var poi in SidWorld.I.Pois("shop").Where(p => p.Has("street")))
            {
                var f = Quaternion.Euler(0, poi.F("yaw") + 180, 0) * Vector3.forward; var at = poi.V3("front");
                CameraAt(at + f * 13f + Vector3.Cross(Vector3.up, f) * 9f + Vector3.up * 3f, at + Vector3.up * 3f, 60); yield return Capture("14-" + poi.S("id") + "-street", 0.8f);
            }
            foreach (var g in SidWorld.I.layout.L("parks").OfType<Dictionary<string, object>>().Where(p => p.S("id").StartsWith("beacon-garden")))
            {
                var c = SidneyJson.ToV2(g.L("center")); var size = SidneyJson.ToV2(g.L("size")); var area = new Rect(c - size / 2, size);
                var seat = SidInteractable.All.FirstOrDefault(i => i && i.kind == SidKind.Seat && i.seat && Mathf.Abs(i.seat.position.y) < 2 && area.Contains(new Vector2(i.seat.position.x, i.seat.position.z)));
                Check(seat, g.S("name") + " has a bench to sit on");
                // walk in from the avenue to its middle
                float way = Mathf.Sign(c.y); var gate = new Vector3(c.x, 0, way * 11f);
                var paths = g.L("lawns").OfType<Dictionary<string, object>>().Select(l => Rect.MinMaxRect(SidneyJson.ToV2(l.L("c")).x - SidneyJson.ToV2(l.L("s")).x / 2, 0, SidneyJson.ToV2(l.L("c")).x + SidneyJson.ToV2(l.L("s")).x / 2, 1)).ToList();
                float free = area.xMin; while (free < area.xMax && paths.Any(l => free > l.xMin - 1.2f && free < l.xMax + 1.2f)) free += 0.1f;
                gate.x = free; gate.y = SidCozyData.Ground(gate, 0.2f) + 0.1f; player.Teleport(gate, way > 0 ? 0 : 180); yield return new WaitForSecondsRealtime(0.5f);
                bool inside = false; yield return Walk(player, new Vector3(free, 0, c.y), 10f, x => inside = x);
                Check(inside, "you can walk into " + g.S("name") + " from Beacon Avenue");
                CameraAt(new Vector3(c.x, 4.5f, 0), new Vector3(c.x, 1, c.y), 62); yield return Capture("15-" + g.S("id"), 0.8f);
            }
            SidSave.State.minutes = 21 * 60; yield return new WaitForSecondsRealtime(1.5f);
            CameraAt(new Vector3(-215, 6, 92), new Vector3(-200, 3, 66), 55); yield return Capture("13-sidney-ave-homes-night", 1.2f);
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
