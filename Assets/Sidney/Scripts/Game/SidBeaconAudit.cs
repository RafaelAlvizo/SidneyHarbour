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
            var player = SidPlayer.I;
            SidWorld.I.clockRunning = false; SidSave.State.minutes = 13 * 60;

            // ---- the shops: Beacon Avenue only
            var stores = SidStore.All.Where(s => s && s.kind != SidStore.Kind.Home && s.kind != SidStore.Kind.Residence).OrderBy(s => s.id).ToList();      // (homes are no shops: ST-6)
            foreach (var s in stores) Info("store " + s.id + " (" + s.label + ", " + s.kind + ") door " + s.DoorPosition.ToString("F1") + " on " + (OnBeacon(s.DoorPosition) ? (s.DoorPosition.x > -18f ? "Beacon Wharf" : "Beacon Ave") : SidMapMarkers.NearestStreet(s.DoorPosition, 30f) ?? "?"));
            var off = stores.Where(s => !OnBeacon(s.DoorPosition)).Select(s => s.label).ToList();
            Check(stores.Count > 0 && off.Count == 0, "every store (" + stores.Count + ": shops, counters, apartment lobbies) opens onto Beacon Avenue or Beacon Wharf" + (off.Count > 0 ? "; off it: " + string.Join(", ", off) : ""));
            foreach (var id in new[] { "books", "cafe", "library", "supplies", "bank", "market", "flowers", "stitchery", "dept", "arcade", "restaurant", "realestate", "dealership", "fishmarket" })
                Check(SidStore.Get(id), "the store '" + id + "' is still in the town" + (SidStore.Get(id) ? " (" + SidStore.Get(id).label + ")" : ""));
            Check(stores.Count(s => s.kind == SidStore.Kind.Apartment) == 4, "the four Beacon Avenue apartment blocks keep their lobbies (" + string.Join(", ", stores.Where(s => s.kind == SidStore.Kind.Apartment).Select(s => s.label)) + ")");
            var shopKinds = new HashSet<SidKind> { SidKind.Shop, SidKind.Market, SidKind.Florist, SidKind.Cafe, SidKind.Arcade, SidKind.Restaurant, SidKind.CoffeeShop, SidKind.Library, SidKind.Bank, SidKind.Stitchery, SidKind.DepartmentStore };
            var prompts = SidInteractable.All.Where(i => i && i.transform.position.y > -5f && (shopKinds.Contains(i.kind) || (i.kind == SidKind.Door && (i.verb == "Go inside" || i.verb == "Enter the lobby")))).ToList();
            var offPrompts = prompts.Where(i => !OnBeacon(i.transform.position)).Select(i => i.label + " " + i.transform.position.ToString("F1")).ToList();
            Check(offPrompts.Count == 0, "every shop prompt and shop door in the street (" + prompts.Count + ") is on Beacon Avenue or Beacon Wharf" + (offPrompts.Count > 0 ? "; off it: " + string.Join("; ", offPrompts) : ""));
            var town = GameObject.Find("Sidney (town)")?.transform;
            var storefronts = town ? town.GetComponentsInChildren<Transform>(false).Where(t => t.parent && (t.parent.name == "Storybook buildings" || t.parent.name == "Cozy buildings")
                && (t.name.StartsWith("cozy_shop") || t.name.StartsWith("cozy_apartment"))).ToList() : new List<Transform>();
            var offFronts = storefronts.Where(t => !OnBeacon(t.position + t.forward * 3f)).Select(t => t.name + " " + t.position.ToString("F0")).ToList();
            Check(storefronts.Count > 0 && offFronts.Count == 0, "every storefront building (" + storefronts.Count + ") stands on Beacon Avenue" + (offFronts.Count > 0 ? "; off it: " + string.Join("; ", offFronts.Take(10)) : ""));
            // the map: markers and activities at the stores' doors, and a walking route to each
            var acts = SidMapMarkers.Activities();
            var offActs = acts.Where(a => stores.Any(s => Vector3.Distance(s.DoorPosition, a.pos) < 0.5f) && !OnBeacon(a.pos)).Select(a => a.label).ToList();
            Check(offActs.Count == 0, "the map's shop activities sit at Beacon Avenue doors (" + string.Join(", ", acts.Where(a => stores.Any(s => Vector3.Distance(s.DoorPosition, a.pos) < 0.5f)).Select(a => a.label)) + ")");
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
            var homes = FindObjectsByType<SidNeighbourHome>(FindObjectsInactive.Exclude).OrderBy(h => h.street).ThenBy(h => h.lotCenter.x).ThenBy(h => h.lotCenter.y).ToList();
            Check(homes.Count == 64, "64 neighbour homes stand on the old storefront lots (" + homes.Count + ": " + string.Join(", ", homes.GroupBy(h => h.street).Select(g => g.Key + " " + g.Count())) + ")");
            var withPrompt = homes.Where(h => SidInteractable.All.Any(i => i && i.transform.position.y > -5f && i.kind != SidKind.Npc && !i.GetComponentInParent<SidNetPlayer>() && !i.GetComponentInParent<SidPlayer>() && h.Contains(i.transform.position, -0.3f))).Select(h => h.name + " " + h.transform.position.ToString("F0")).ToList();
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
