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
            // the new game may still be raising the town's houses (or already hand us one): wait for it to settle
            deadline = Time.realtimeSinceStartup + 25;
            while (housing && (!housing.Ready || housing.Building) && Time.realtimeSinceStartup < deadline) yield return null;
            var plot = housing && housing.Ready && housing.Mine == null ? housing.plots.FirstOrDefault(p => p != null && housing.IsFree(p.id) && housing.TypesFor(p).Count > 0) : null;
            bool claimed = housing && housing.Mine != null || plot != null && housing.TestClaim(plot.id, "");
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
                // Dec 2026: a driver stops short of a box in the road, then goes round it when the other lane is clear.
                bool touched = false, stoppedShort = false, passed = false;
                var barrier = obstacle.GetComponent<Collider>();
                var probeBody = candidate.GetComponent<BoxCollider>();
                for (float t = 0; t < 10; t += .1f)
                {
                    float along = Vector3.Dot(candidate.transform.position - start, heading);
                    if (candidate.Speed < .2f && along < 10.3f) stoppedShort = true;
                    if (along > 14f) passed = true;
                    Physics.SyncTransforms();
                    if (probeBody && Physics.ComputePenetration(probeBody, probeBody.transform.position, probeBody.transform.rotation,
                        barrier, obstacle.transform.position, obstacle.transform.rotation, out _, out var depth) && depth > .02f) touched = true;
                    yield return new WaitForSeconds(.1f);
                }
                float advance = Vector3.Dot(candidate.transform.position - start, heading);
                Check(!touched && (stoppedShort || passed), "car stops before a solid barrier, never touching it (advance " + advance.ToString("F2") + "m)");
                lines.Add("INFO barrier probe " + (passed ? "drove round the barrier" : "waited behind the barrier") + "; " + candidate.Describe());
                var stopped = candidate.transform.position; Destroy(obstacle); yield return null; Physics.SyncTransforms();
                yield return new WaitForSeconds(8);
                Check(passed || Vector3.Distance(candidate.transform.position, stopped) > 3, "car resumes safely after temporary barrier removal");
                net.Forget(candidate); Destroy(candidate.gameObject); yield return null;
            }
            else Check(false, "safe long straight exists for controlled obstruction probe");
            yield return PassStoppedCar(net);
            yield return PersonStepsOut(net);
            yield return PlayerOnCrossing(net);
            yield return PlayerInJunction(net);
            yield return CarLeftAtJunction(net);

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
                    lines.Add("SAMPLE remaining=" + (end - Time.time).ToString("F0") + " cars=" + net.Cars.Count + " moving=" + net.Cars.Count(c => c && c.Speed > .3f) + " worstWait=" + maxWait.ToString("F1") + " visitedDirectedEdges=" + visited.Count);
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
            // cars may be recycled out of sight (same car, new street), but the fleet never shrinks
            Check(original.All(c => c) && original.Count(c => net.Cars.Contains(c)) >= original.Length - 1, "the original fleet is still on the road");
            Check(maxWait < 45, "no long stationary queue (maximum " + maxWait.ToString("F1") + "s)");
            foreach (var car in original)
                Check(car && car.DistanceTravelled - distance[car] > seconds * .35f, "car makes sustained progress: " + (car ? car.name + " " + (car.DistanceTravelled - distance[car]).ToString("F0") + "m, " + car.JunctionsPassed + " junctions" : "despawned"));
            lines.Add("INFO simulated " + seconds + "s; visited " + visited.Count + " of " + (SidCozyData.Edges.Count * 2) + " directed edges");
            lines.Add("INFO overtakes=" + SidTrafficCar.Overtakes + " respawnsOutOfSight=" + SidTrafficCar.Respawns + " vanished=" + SidTrafficCar.Vanishes +
                " uTurns=" + SidTrafficCar.UTurns + " detours=" + SidTrafficCar.Detours + " mapEdgeReentries=" + SidTrafficCar.Portals + " visitsAbandoned=" + SidTrafficCar.VisitsAbandoned +
                " closeCalls=" + SidTrafficCar.CloseCalls + " peopleStartled=" + SidRoadPeople.Startled + " peopleMadeWay=" + SidRoadPeople.MadeWay);
            Check(SidTrafficCar.Vanishes == 0, "no car had to shrink away in plain sight (" + SidTrafficCar.Vanishes + ")");
            yield return VerifyTaxi(net);
            Finish();
        }
        /// <summary>A long straight with room for two probe cars a little way apart, heading a -> b.</summary>
        bool ProbeStraight(SidTraffic net, float tFront, float gapBehind, out string a, out string b, int skip = 0)
        {
            a = b = null;
            foreach (var edge in SidCozyData.Edges)
                foreach (var directed in new[] { (edge.a, edge.b), (edge.b, edge.a) })
                {
                    float len = Vector3.Distance(SidCozyData.Nodes[directed.Item1], SidCozyData.Nodes[directed.Item2]);
                    if (len < 70) continue;
                    var dir = (SidCozyData.Nodes[directed.Item2] - SidCozyData.Nodes[directed.Item1]).normalized;
                    if (!net.SpawnClear(net.LanePosition(directed.Item1, directed.Item2, tFront), dir) ||
                        !net.SpawnClear(net.LanePosition(directed.Item1, directed.Item2, tFront - gapBehind / len), dir)) continue;
                    // the overtaking probe needs its own lane free to the end (no queue to merge back into)
                    if (gapBehind > 0 && net.Cars.Any(c => c && c.From == directed.Item1 && c.To == directed.Item2)) continue;
                    if (gapBehind > 0 && !net.OncomingClear(directed.Item1, directed.Item2, tFront * len - gapBehind - 5, tFront * len + 35, null)) continue;
                    if (skip-- > 0) continue;
                    a = directed.Item1; b = directed.Item2; return true;
                }
            return false;
        }

        /// <summary>Dec 2026: a car stopped in its lane (a taxi waiting, someone being let out) is driven round, not queued
        /// behind for ever.</summary>
        IEnumerator PassStoppedCar(SidTraffic net)
        {
            Time.timeScale = 1;
            SidTrafficCar stopped = null, follower = null; string a = null, b = null;
            for (int attempt = 0; attempt < 8 && !follower; attempt++)
            {
                // (spawned a little short of the middle: the car pulls over a braking distance on, around mid-street)
                if (!ProbeStraight(net, .4f, 26, out a, out b, attempt)) { yield return new WaitForSeconds(1); continue; }
                float len = Vector3.Distance(SidCozyData.Nodes[a], SidCozyData.Nodes[b]);
                stopped = net.Spawn(net.carPrefabs[0], a, b, .4f, 31);
                follower = stopped ? net.Spawn(net.carPrefabs[0], a, b, .4f - 26 / len, 32) : null;
                if (stopped && !follower) { net.Forget(stopped); Destroy(stopped.gameObject); stopped = null; }
            }
            Check(follower, "clear straight for the overtaking probe");
            if (!follower) yield break;
            // The rest of the town holds still for this probe so it measures the pass itself, not the luck of finding a
            // gap in the oncoming traffic (waiting for that gap is a driver's job, checked by the soak below).
            var frozen = net.Cars.Where(c => c && c != stopped && c != follower && c.enabled).ToList();
            foreach (var c in frozen) c.enabled = false;
            bool parked = false, overlap = false, passed = false;
            stopped.PullOver(() => parked = true);
            var pa = SidCozyData.Nodes[a]; var dir = (SidCozyData.Nodes[b] - pa).normalized;
            for (float t = 0; t < 40 && !passed; t += .1f)
            {
                if (Touching(stopped, follower)) overlap = true;
                if (Mathf.Abs(t - 12) < .05f) lines.Add("INFO overtaking probe at 12 s: " + follower.Describe() + " | stopped " + stopped.Describe());
                if (follower.From == a && follower.To == b &&
                    Vector3.Dot(follower.transform.position - pa, dir) > Vector3.Dot(stopped.transform.position - pa, dir) + 4) passed = true;
                yield return new WaitForSeconds(.1f);
            }
            Check(parked, "a car pulls over and waits in its lane");
            foreach (var c in frozen) if (c) c.enabled = true;
            Check(passed && !overlap, "the car behind drives round the waiting car without touching it (" + follower.Describe() + ")");
            net.Forget(stopped); Destroy(stopped.gameObject); net.Forget(follower); Destroy(follower.gameObject);
            yield return null;
        }

        /// <summary>Dec 2026: someone steps into the road right in front of a car: the driver brakes hard (and toots), and
        /// nobody is knocked over; a townsperson hops back out of the way.</summary>
        IEnumerator PersonStepsOut(SidTraffic net)
        {
            Time.timeScale = 1;
            var pl = SidPlayer.I;
            SidTrafficCar car = null; string a = null, b = null;
            for (int attempt = 0; attempt < 8 && !car; attempt++)
            {
                if (!ProbeStraight(net, .2f, 0, out a, out b, attempt)) { yield return new WaitForSeconds(1); continue; }
                car = net.Spawn(net.carPrefabs[0], a, b, .2f, 77);
            }
            Check(car, "clear straight for the pedestrian probe");
            if (!car) yield break;
            var home = pl.transform.position;
            yield return new WaitForSeconds(2.5f);
            float approach = car.Speed;
            var dir = (SidCozyData.Nodes[b] - SidCozyData.Nodes[a]).normalized;
            // far enough to stop from this speed with a hard (not an emergency) brake: 10 m at town speeds
            float stepOut = Mathf.Max(10f, approach * approach / 14f + car.HalfLength + 2f);
            var spot = car.transform.position + dir * stepOut; spot.y = pl.transform.position.y;
            pl.Teleport(spot + Vector3.up * .1f, Quaternion.LookRotation(-dir).eulerAngles.y);
            float closest = 99; bool knocked = false, halted = false;
            for (float t = 0; t < 4 && !halted; t += .05f)
            {
                float ahead = Vector3.Dot(pl.transform.position - car.transform.position, dir) - car.HalfLength;
                if (ahead > -1) closest = Mathf.Min(closest, ahead);
                if (car.Speed < .3f && ahead > .2f) halted = true;     // (after that it may go round: the next check)
                if (pl.Knocked) knocked = true;
                yield return new WaitForSeconds(.05f);
            }
            Check(!knocked && closest > .2f && halted, "a car brakes for someone stepping out " + stepOut.ToString("F0") + " m ahead at " + approach.ToString("F1") +
                " m/s, stopping short (" + closest.ToString("F2") + "m left)");
            // standing in the road for good: after a toot and a moment's patience the driver goes round, never into them
            float roundAfter = -1;
            for (float t = 0; t < 16 && roundAfter < 0; t += .1f)
            {
                if (pl.Knocked) knocked = true;
                if (Vector3.Dot(car.transform.position - spot, dir) > car.HalfLength + 1) roundAfter = t;
                yield return new WaitForSeconds(.1f);
            }
            Check(!knocked, "nobody is knocked over by a waiting car (" + car.Describe() + ")");
            Check(roundAfter >= 0, "a car goes round someone who keeps standing in the road" +
                (roundAfter >= 0 ? " (after " + roundAfter.ToString("F1") + " s)" : " (" + car.Describe() + ")"));
            pl.Teleport(home, 90);
            yield return new WaitForSeconds(.3f);
            // a townsperson stepping out hops back with a yelp (when one can be put in the road here)
            var walker = SidWalker.All.FirstOrDefault(w => w && w.isActiveAndEnabled && w.Visible && !w.Knocked && w.agent && w.agent.enabled && w.agent.isOnNavMesh);
            if (!car.isActiveAndEnabled || !walker) { lines.Add("INFO no townsperson available for the step-out probe"); }
            else
            {
                int startled = SidRoadPeople.Startled;
                car.Release();
                yield return new WaitForSeconds(2.5f);
                var target = car.transform.position + car.transform.forward * Mathf.Max(8f, car.Speed * 1.3f);
                bool placed = walker.agent.Warp(target) && (walker.transform.position - target).sqrMagnitude < .6f * .6f;
                if (!placed) lines.Add("INFO the navmesh doesn't reach the lane here; townsperson step-out not staged");
                else
                {
                    bool hit = false, stopped = false;
                    for (float t = 0; t < 3; t += .05f)
                    {
                        if (walker.Knocked) hit = true;
                        if (car.Speed < .3f) stopped = true;          // (it may drive on once they've stepped aside)
                        yield return new WaitForSeconds(.05f);
                    }
                    Check(!hit, "a townsperson stepping out is not run over (startled " +
                        (SidRoadPeople.Startled - startled) + (hit ? ", knocked over" : "") + (stopped ? ", car stopped" : "") + ")");
                }
            }
            net.Forget(car); Destroy(car.gameObject);
            yield return null;
        }

        /// <summary>Dec 2026: the player stands on the crossing just past a car's stop line and stays there. Through the
        /// green the driver steers round them and on through the junction instead of waiting for ever.</summary>
        IEnumerator PlayerOnCrossing(SidTraffic net)
        {
            Time.timeScale = 1;
            var pl = SidPlayer.I; var home = pl.transform.position;
            SidTrafficCar car = null; string a = null, b = null;
            for (int attempt = 0; attempt < 12 && !car; attempt++)
            {
                if (!ProbeStraight(net, .45f, 1, out a, out b, attempt)) { yield return new WaitForSeconds(1); continue; }
                if (net.Adj[b].Count < 3) continue;
                car = net.Spawn(net.carPrefabs[0], a, b, .45f, 93);
            }
            Check(car, "clear straight up to a junction for the crossing probe");
            if (!car) yield break;
            // (the town keeps moving: a car frozen in the junction ahead would stay in the way for good)
            var pb = SidCozyData.Nodes[b]; var dir = (pb - SidCozyData.Nodes[a]).normalized; var right = Vector3.Cross(Vector3.up, dir);
            float start = SidTraffic.CrosswalkStart(SidTraffic.CrossHalf(b, -dir, net.Adj));
            var spot = pb - dir * (start + SidTraffic.CrosswalkWidth * .5f) + right * net.LaneFor(a, b);
            spot.y = pl.transform.position.y;
            pl.Teleport(spot + Vector3.up * .1f, Quaternion.LookRotation(-dir).eulerAngles.y);
            bool knocked = false; float roundAfter = -1;
            for (float t = 0; t < 60 && roundAfter < 0; t += .1f)
            {
                if (pl.Knocked) knocked = true;
                if (Vector3.Dot(car.transform.position - spot, dir) > car.HalfLength + 1 || car.OnStraight && car.From == b) roundAfter = t;
                if (Mathf.Abs(t - 25) < .05f) lines.Add("INFO crossing probe at 25 s: " + car.Describe());
                yield return new WaitForSeconds(.1f);
            }
            Check(!knocked && roundAfter >= 0, "a car steers round the player standing on the crossing ahead and on through the junction" +
                (roundAfter >= 0 ? " (after " + roundAfter.ToString("F1") + " s)" : " (" + car.Describe() + ")"));
            pl.Teleport(home, 90);
            net.Forget(car); Destroy(car.gameObject);
            yield return new WaitForSeconds(.3f);
        }

        /// <summary>Dec 2026: the player walks out in front of a car in the middle of a junction and stays there. The
        /// driver steers round them within the junction and carries on.</summary>
        IEnumerator PlayerInJunction(SidTraffic net)
        {
            Time.timeScale = 1;
            var pl = SidPlayer.I; var home = pl.transform.position;
            SidTrafficCar car = null; string a = null, b = null;
            for (int attempt = 0; attempt < 12 && !car; attempt++)
            {
                if (!ProbeStraight(net, .6f, 0, out a, out b, attempt)) { yield return new WaitForSeconds(1); continue; }
                // a real crossroads: every way out of it is a street (not a stub at the town's edge)
                if (net.Adj[b].Count < 3 || net.Adj[b].Any(n => net.Adj[n].Count < 2)) continue;
                car = net.Spawn(net.carPrefabs[0], a, b, .6f, 95);
            }
            Check(car, "clear straight up to a junction for the junction probe");
            if (!car) yield break;
            // (the town keeps moving here: going round someone in a junction includes waiting for a gap)
            bool inside = false;
            for (float t = 0; t < 40 && !inside; t += .1f)
            {
                inside = !car.OnStraight && car.HeldJunction != null &&
                    Vector3.Distance(car.transform.position, SidCozyData.Nodes[b]) < net.approach + 1;
                yield return new WaitForSeconds(.1f);
            }
            Check(inside, "the junction probe car enters the junction (" + car.Describe() + ")");
            if (inside)
            {
                // on its way ahead, far enough that it can stop (it's moving through the junction)
                var spot = car.PointAhead(car.HalfLength + 1.5f + car.Speed * car.Speed / 12f);
                spot.y = pl.transform.position.y;
                pl.Teleport(spot + Vector3.up * .1f, car.transform.eulerAngles.y + 180);
                bool knocked = false; float roundAfter = -1;
                for (float t = 0; t < 40 && roundAfter < 0; t += .1f)
                {
                    if (pl.Knocked) knocked = true;
                    if (car.OnStraight && Vector3.Distance(car.transform.position, spot) > car.HalfLength + 2) roundAfter = t;
                    if (Mathf.Abs(t - 15) < .05f)
                    {
                        lines.Add("INFO junction probe at 15 s: " + car.Describe());
                        foreach (var other in net.Cars)
                            if (other && other != car && Vector3.Distance(other.transform.position, spot) < 14)
                                lines.Add("INFO   near the player: " + other.name + " " + other.Describe());
                    }
                    yield return new WaitForSeconds(.1f);
                }
                Check(!knocked && roundAfter >= 0, "a car in a junction steers round the player standing in front of it" +
                    (roundAfter >= 0 ? " (after " + roundAfter.ToString("F1") + " s)" : " (" + car.Describe() + ")"));
            }
            pl.Teleport(home, 90);
            net.Forget(car); Destroy(car.gameObject);
            yield return new WaitForSeconds(.3f);
        }

        /// <summary>Dec 2026: the player leaves their car (and walks off) in the lane right at a junction, on the crossing.
        /// The traffic behind goes round it and on through the junction instead of queueing behind it for good.</summary>
        IEnumerator CarLeftAtJunction(SidTraffic net)
        {
            Time.timeScale = 1;
            var mine = SidVehicle.Player;
            if (!mine || SidVehicle.Driving == mine) { lines.Add("INFO no parked player car for the car-left-at-a-junction probe"); yield break; }
            var keepPos = mine.transform.position; var keepRot = mine.transform.rotation;
            SidTrafficCar car = null; string a = null, b = null;
            for (int attempt = 0; attempt < 12 && !car; attempt++)
            {
                if (!ProbeStraight(net, .4f, 1, out a, out b, attempt)) { yield return new WaitForSeconds(1); continue; }
                if (net.Adj[b].Count < 3 || net.Adj[b].Any(n => net.Adj[n].Count < 2)) continue;
                car = net.Spawn(net.carPrefabs[0], a, b, .4f, 97);
            }
            Check(car, "clear straight up to a junction for the car-left-at-a-junction probe");
            if (!car) yield break;
            var pb = SidCozyData.Nodes[b]; var dir = (pb - SidCozyData.Nodes[a]).normalized; var right = Vector3.Cross(Vector3.up, dir);
            float start = SidTraffic.CrosswalkStart(SidTraffic.CrossHalf(b, -dir, net.Adj));
            var spot = pb - dir * (start + SidTraffic.CrosswalkWidth * .5f) + right * net.LaneFor(a, b);
            spot.y = SidVehiclePlacement.Ground(spot, out float h) ? h : keepPos.y;
            mine.transform.SetPositionAndRotation(spot, Quaternion.LookRotation(dir));
            Physics.SyncTransforms();
            float roundAfter = -1;
            for (float t = 0; t < 60 && roundAfter < 0; t += .1f)
            {
                if (Vector3.Dot(car.transform.position - spot, dir) > car.HalfLength + 3 || car.OnStraight && car.From == b) roundAfter = t;
                if (Mathf.Abs(t - 30) < .05f) lines.Add("INFO car-left probe at 30 s: " + car.Describe());
                yield return new WaitForSeconds(.1f);
            }
            Check(roundAfter >= 0, "traffic goes round the player's car left in the lane at a junction" +
                (roundAfter >= 0 ? " (after " + roundAfter.ToString("F1") + " s)" : " (" + car.Describe() + ")"));
            mine.transform.SetPositionAndRotation(keepPos, keepRot);
            Physics.SyncTransforms();
            net.Forget(car); Destroy(car.gameObject);
            yield return new WaitForSeconds(.3f);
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
            var ambient = net.Cars.Where(c => c).ToArray();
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
            Check(overlaps == priorOverlaps && sceneryContacts == priorContacts && offRoad == priorOffRoad && ambient.All(c => c && net.Cars.Contains(c)),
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
                    " separation=" + away.ToString("F3") + " bodyMinY=" + body.bounds.min.y.ToString("F3") + " colliderBounds=" + other.bounds +
                    " yaw=" + car.transform.eulerAngles.y.ToString("F0") + " state: " + car.Describe());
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
