using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>Opt-in, isolated-save live traffic soak. Records contacts and actual progress,
    /// including controlled solid-obstacle stopping and recovery. Never alters a player save.</summary>
    public sealed class SidTrafficAudit : MonoBehaviour
    {
        string folder; int failures, errors, overlaps, invalidRoutes, offRoad, staleReservations, scenerySamples, sceneryContacts;
        readonly Collider[] scenery = new Collider[64];
        float maxWait; readonly List<string> lines = new List<string>();
        readonly HashSet<string> visited = new HashSet<string>();
        readonly HashSet<string> problems = new HashSet<string>();
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (Environment.GetCommandLineArgs().Contains("-sidneyTrafficAudit")) new GameObject("Traffic acceptance audit").AddComponent<SidTrafficAudit>();
        }
        void Awake()
        {
            if (string.IsNullOrEmpty(SidSave.Arg("-sidneySaveDir")))
            { Debug.LogError("Traffic audit requires -sidneySaveDir; refusing to touch a normal save."); Application.Quit(2); return; }
            folder = Path.Combine(SidSave.ReportsDir, "TownOverhaul", "traffic"); Directory.CreateDirectory(folder);
            Application.logMessageReceived += LogError; StartCoroutine(Run());
        }
        void OnDestroy() { Application.logMessageReceived -= LogError; }
        void LogError(string message, string trace, LogType type)
        { if (type == LogType.Error || type == LogType.Exception) { errors++; lines.Add("ERROR " + message + " " + trace); Flush(); } }
        void Flush() { File.WriteAllLines(Path.Combine(folder, "checks.txt"), lines); }
        void Check(bool pass, string label) { lines.Add((pass ? "PASS " : "FAIL ") + label); if (!pass) failures++; Flush(); }
        void Problem(string label) { if (problems.Add(label)) { lines.Add("DETAIL " + label); Flush(); } }
        IEnumerator Run()
        {
            yield return new WaitForSecondsRealtime(4);
            SidGame.I.NewGame("Traffic verification", new SidLook { modelId = SidLooks.DefaultModel });
            float deadline = Time.realtimeSinceStartup + 40;
            while ((!SidGame.I.Started || SidGame.I.Mode != SidGame.GameMode.Play) && Time.realtimeSinceStartup < deadline) yield return null;
            Check(SidGame.I.Started, "fresh isolated adventure starts");
            var housing = SidHousing.I;
            var plot = housing && housing.Ready ? housing.plots.FirstOrDefault(p => p != null && housing.IsFree(p.id) && housing.TypesFor(p).Count > 0) : null;
            bool claimed = plot != null && housing.TestClaim(plot.id, "");
            Check(claimed, "traffic fixture claims a valid home before testing populated streets");
            if (!claimed) { Finish(); yield break; }
            deadline = Time.realtimeSinceStartup + 10;
            while ((!SidSave.State.neighborhoodPopulated || housing.StandingHouseCount != housing.plots.Count) && Time.realtimeSinceStartup < deadline)
                yield return null;
            Check(SidSave.State.neighborhoodPopulated && housing.ResidentCount == housing.plots.Count - 1 && housing.StandingHouseCount == housing.plots.Count,
                "inhabited traffic fixture has one house per plot and every other lot occupied (" + housing.StandingHouseCount + " houses, " + housing.ResidentCount + " residents)");
            yield return new WaitForSeconds(.5f);
            Physics.SyncTransforms();
            var net = SidTraffic.I;
            Check(net && net.BuildGraph() && net.Cars.Count > 0, "road graph and ambient cars available");
            if (!net || net.Cars.Count == 0) { Finish(); yield break; }
            SidWorld.I.clockRunning = false; SidSave.State.minutes = 780;
            SidPlayer.I.Teleport(new Vector3(-20, .2f, 45), 90);
            Check(net.Cars.Count <= SidTraffic.AmbientLimit, "ambient population respects capacity cap (" + net.Cars.Count + ")");
            // Create a temporary probe on a known clear long straight. Live cars may
            // already be at their junctions after startup, so a time-dependent filter
            // over the ambient fleet is not a reliable obstruction fixture.
            SidTrafficCar candidate = null;
            foreach (var edge in SidCozyData.Edges)
            {
                foreach (var directed in new[] { (edge.a, edge.b), (edge.b, edge.a) })
                {
                    string a = directed.Item1, b = directed.Item2;
                    if (Vector3.Distance(SidCozyData.Nodes[a], SidCozyData.Nodes[b]) < 65) continue;
                    var at = net.LanePosition(a, b, .3f);
                    var dir = (SidCozyData.Nodes[b] - SidCozyData.Nodes[a]).normalized;
                    if (!net.SpawnClear(at, dir) || !net.SpawnClear(at + dir * 12, dir)) continue;
                    candidate = net.Spawn(net.carPrefabs[0], a, b, .3f, 904);
                    if (candidate) break;
                }
                if (candidate) break;
            }
            if (candidate)
            {
                // Use the just-created straight-lane position. Projecting a turning
                // ambient car onto its next edge can produce a different, clear bay.
                var duplicate = net.Spawn(net.carPrefabs[0], candidate.From, candidate.To, candidate.EdgeT(), 144);
                Check(!duplicate, "occupied lane spawn rejected");
                if (duplicate) { net.Forget(duplicate); Destroy(duplicate.gameObject); }
                var start = candidate.transform.position;
                var heading = (SidCozyData.Nodes[candidate.To] - SidCozyData.Nodes[candidate.From]).normalized;
                var obstacle = GameObject.CreatePrimitive(PrimitiveType.Cube); obstacle.name = "Audit temporary solid barrier";
                obstacle.transform.position = start + heading * 12 + Vector3.up;
                obstacle.transform.rotation = Quaternion.LookRotation(heading); obstacle.transform.localScale = new Vector3(2.3f, 2, .5f);
                Physics.SyncTransforms();
                yield return new WaitForSeconds(6);
                float advance = Vector3.Dot(candidate.transform.position - start, heading);
                Check(candidate.Speed < .2f && advance < 10.3f, "car stops before a solid barrier (advance " + advance.ToString("F2") + "m)");
                var stopped = candidate.transform.position; Destroy(obstacle); yield return null; Physics.SyncTransforms();
                yield return new WaitForSeconds(8);
                Check(Vector3.Distance(candidate.transform.position, stopped) > 3, "car resumes safely after temporary barrier removal");
                net.Forget(candidate); Destroy(candidate.gameObject); yield return null;
            }
            else Check(false, "safe long straight exists for controlled obstruction probe");

            float seconds = 600;
            if (float.TryParse(SidSave.Arg("-sidneyTrafficSeconds"), out var requested)) seconds = Mathf.Clamp(requested, 60, 3600);
            // Acceleration keeps the same frame integration; hard travel caps protect long frames.
            Time.timeScale = 3; float end = Time.time + seconds, nextReport = Time.time;
            var original = net.Cars.Where(c => c).ToArray();
            var distance = original.ToDictionary(c => c, c => c.DistanceTravelled);
            while (Time.time < end)
            {
                Inspect(net);
                if (Time.time >= nextReport)
                {
                    nextReport += 30;
                    lines.Add("SAMPLE remaining=" + (end - Time.time).ToString("F0") + " cars=" + net.Cars.Count + " moving=" + net.Cars.Count(c => c && c.Speed > .3f) + " worstWait=" + maxWait.ToString("F1") + " visitedDirectedEdges=" + visited.Count + " recoveries=" + net.Recoveries);
                    Flush();
                }
                yield return new WaitForSeconds(.25f);
            }
            Time.timeScale = 1;
            Check(overlaps == 0, "no vehicle footprint overlaps (" + overlaps + " samples)");
            Check(scenerySamples > 0 && sceneryContacts == 0, "no static scenery penetrations (" + scenerySamples + " sampled car bodies, " + sceneryContacts + " contacts)");
            Check(invalidRoutes == 0, "every car stays on a connected directed route");
            Check(offRoad == 0, "all sampled vehicles remain within paved road corridors/roundabout");
            Check(staleReservations == 0, "junction owners remain live and match their held junction");
            Check(net.Recoveries == 0, "normal soak needs no fallback despawns (" + net.Recoveries + ")");
            Check(maxWait < 90, "no permanent stationary queue (maximum " + maxWait.ToString("F1") + "s)");
            foreach (var car in original)
                Check(car && car.DistanceTravelled - distance[car] > seconds * .35f, "car makes sustained progress: " + (car ? car.name + " " + (car.DistanceTravelled - distance[car]).ToString("F0") + "m, " + car.JunctionsPassed + " junctions" : "despawned"));
            lines.Add("INFO simulated " + seconds + "s; visited " + visited.Count + " of " + (SidCozyData.Edges.Count * 2) + " directed edges");
            yield return VerifyTaxi(net);
            Finish();
        }
        IEnumerator VerifyTaxi(SidTraffic net)
        {
            Check(SidTaxi.I && SidTaxi.I.taxiPrefab, "live taxi service is available");
            if (!SidTaxi.I || !SidTaxi.I.taxiPrefab) yield break;
            SidTaxi.Cancel();
            SidPlayer.I.Teleport(new Vector3(-130, .2f, -9), 90);
            yield return new WaitForSeconds(.5f);
            var destination = SidCozyData.Get("marina");
            bool routed = destination != null && net.Kerb(destination.stand, out _, out _, out _, out _);
            Check(routed, "marina has a connected taxi kerb");
            if (!routed) yield break;
            net.Kerb(destination.stand, out var a, out var b, out var t, out _);
            var expected = net.LanePosition(a, b, t);
            int priorOverlaps = overlaps, priorContacts = sceneryContacts, priorOffRoad = offRoad;
            int priorRecoveries = net.Recoveries;
            Time.timeScale = 3;
            SidTaxi.Request("marina");
            yield return null;
            var cab = SidTaxi.Car ? SidTaxi.Car.GetComponent<SidTrafficCar>() : null;
            Check(cab && SidTaxi.Coming, "request dispatches a real taxi for Beacon pickup");
            if (!cab) { Time.timeScale = 1; yield break; }
            float startDistance = cab.DistanceTravelled;
            float deadline = Time.time + 180, wallDeadline = Time.realtimeSinceStartup + 120;
            while (SidTaxi.Coming && cab && SidTaxi.Car == cab.transform && Time.time < deadline && Time.realtimeSinceStartup < wallDeadline)
            { Inspect(net); yield return new WaitForSeconds(.25f); }
            bool arrived = cab && SidTaxi.Waiting && SidTaxi.Car == cab.transform;
            Check(arrived, "same taxi reaches pickup without rescue or teleport");
            if (!arrived)
            {
                if (cab) Problem("taxi pickup timeout " + cab.Describe());
                SidTaxi.Cancel(); Time.timeScale = 1; yield break;
            }
            Check(cab.DistanceTravelled - startDistance > 10 && SidTaxi.DoorNear(SidPlayer.I.transform.position),
                "taxi drives to an accessible pickup door");
            float rideDistance = cab.DistanceTravelled; int rideJunctions = cab.JunctionsPassed;
            SidTaxi.TestHurry = true;
            SidTaxi.Board();
            yield return null;
            Check(SidTaxi.Riding && SidPlayer.I.RidingIn == cab.transform, "player boards the arriving taxi");
            deadline = Time.time + 240; wallDeadline = Time.realtimeSinceStartup + 160;
            while (SidTaxi.Riding && cab && SidTaxi.Car == cab.transform && Time.time < deadline && Time.realtimeSinceStartup < wallDeadline)
            { Inspect(net); yield return new WaitForSeconds(.25f); }
            bool dropped = cab && SidTaxi.Car == cab.transform && !SidTaxi.Riding && !SidPlayer.I.RidingIn && cab.Parked;
            Check(dropped && Vector3.Distance(SidPlayer.I.transform.position, expected) < 5.5f,
                "same taxi drops the player beside marina kerb without fallback");
            Check(cab && cab.DistanceTravelled - rideDistance > 75 && cab.JunctionsPassed > rideJunctions,
                "taxi ride covers real streets and junctions (" + (cab ? (cab.DistanceTravelled - rideDistance).ToString("F0") : "0") + "m)");
            if (!dropped && cab) Problem("taxi dropoff timeout " + cab.Describe());
            Check(overlaps == priorOverlaps && sceneryContacts == priorContacts && offRoad == priorOffRoad && net.Recoveries == priorRecoveries,
                "pickup and ride retain collision-free road travel without traffic recovery");
            SidTaxi.TestHurry = false; SidTaxi.Cancel(); Time.timeScale = 1;
        }
        void Inspect(SidTraffic net)
        {
            Physics.SyncTransforms();
            var cars = net.Cars;
            for (int i = 0; i < cars.Count; i++)
            {
                var car = cars[i]; if (!car) continue;
                maxWait = Mathf.Max(maxWait, car.NoProgressFor);
                visited.Add(car.From + " -> " + car.To);
                if (car.NoProgressFor > 35) Problem("stalled " + car.Describe() + " blocked by " + car.BlockedBy);
                if (!net.ValidEdge(car.From, car.To)) invalidRoutes++;
                if (!OnRoad(car.transform.position)) { offRoad++; Problem("off road " + car.transform.position.ToString("F1")); }
                InspectScenery(car);
                for (int j = i + 1; j < cars.Count; j++)
                    if (cars[j] && Touching(car, cars[j])) { overlaps++; Problem("overlap " + car.From + " -> " + car.To + " and " + cars[j].From + " -> " + cars[j].To); }
            }
            foreach (var pair in net.Reserved)
                if (!pair.Value || !pair.Value.isActiveAndEnabled || (pair.Value is SidTrafficCar npc ? npc.HeldJunction : SidCarCall.HeldJunction) != pair.Key) staleReservations++;
        }
        void InspectScenery(SidTrafficCar car)
        {
            var body = car.GetComponent<BoxCollider>();
            if (!body || !body.enabled) { Problem("missing live vehicle body collider"); sceneryContacts++; return; }
            scenerySamples++;
            int count = Physics.OverlapBoxNonAlloc(body.bounds.center, body.bounds.extents + Vector3.one * .03f,
                scenery, Quaternion.identity, SidTraffic.WorldMask, QueryTriggerInteraction.Ignore);
            if (count == scenery.Length) { Problem("static penetration query overflow; increase audit buffer"); sceneryContacts++; }
            for (int i = 0; i < count; i++)
            {
                var other = scenery[i];
                if (!other || other == body || other.transform.IsChildOf(car.transform) ||
                    other.GetComponentInParent<SidPlayer>() || other.GetComponentInParent<SidNPC>() ||
                    other.GetComponentInParent<SidWalker>() || other.GetComponentInParent<SidVehicle>() ||
                    other.GetComponentInParent<SidTrafficCar>()) continue;
                if (!Physics.ComputePenetration(body, body.transform.position, body.transform.rotation,
                    other, other.transform.position, other.transform.rotation, out var away, out var depth)) continue;
                // Supporting road/terrain surfaces push upward. Walls, fences, parked
                // scenery vehicles and overhead solids must never penetrate the body.
                if (depth < .025f || away.y > .7f && body.bounds.min.y + depth < .26f) continue;
                sceneryContacts++;
                Problem("solid penetration " + other.name + " depth=" + depth.ToString("F3") + "m car=" +
                    car.From + " -> " + car.To + " at " + car.transform.position.ToString("F2") +
                    " separation=" + away.ToString("F3") + " bodyMinY=" + body.bounds.min.y.ToString("F3") + " colliderBounds=" + other.bounds);
            }
        }
        static bool Touching(SidTrafficCar a, SidTrafficCar b)
        {
            var d = b.transform.position - a.transform.position;
            if (d.sqrMagnitude > 36) return false;
            foreach (var axis in new[] { a.transform.forward, a.transform.right, b.transform.forward, b.transform.right })
                if (Mathf.Abs(Vector3.Dot(d, axis)) >= a.ProjectedRadius(axis) + b.ProjectedRadius(axis) - .12f) return false;
            return true;
        }
        static bool OnRoad(Vector3 p)
        {
            if (p.y < -.1f || p.y > .35f) return false;
            p.y = 0; float ring = Vector3.Distance(p, SidCozyData.Roundabout);
            if (ring <= 4.6f) return false;
            if (ring > 4.6f && ring < 10.6f) return true;
            foreach (var (a, b) in SidCozyData.Edges)
            {
                var pa = SidCozyData.Nodes[a]; var d = SidCozyData.Nodes[b] - pa;
                float t = Mathf.Clamp01(Vector3.Dot(p - pa, d) / d.sqrMagnitude);
                if (Vector3.Distance(p, pa + d * t) < SidTraffic.HalfWidth(a, b)) return true;
            }
            return false;
        }
        void Finish()
        {
            Check(errors == 0, "no runtime errors (" + errors + ")");
            lines.Add("RESULT " + (failures == 0 ? "PASS" : "FAIL") + " failures=" + failures); Flush();
            Time.timeScale = 1; Application.Quit(failures == 0 ? 0 : 1);
        }
    }
}
