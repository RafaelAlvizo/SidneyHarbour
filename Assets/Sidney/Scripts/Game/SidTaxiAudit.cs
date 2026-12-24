using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>Opt-in (-sidneyTaxiAudit, needs -sidneySaveDir) end-to-end taxi check in live traffic:
    /// calling, spawning, arrival, boarding, full trips, hopping out early, calling again straight
    /// away, walking off, following the player, a blocked cab, teleporting mid-ride and the
    /// no-street fallback.  Writes Reports/Sidney/TaxiAudit/checks.txt.  Never alters a player save.</summary>
    public sealed class SidTaxiAudit : MonoBehaviour
    {
        string folder; int failures, errors, overlaps, offRoad, samples;
        readonly List<string> lines = new List<string>();
        readonly HashSet<string> problems = new HashSet<string>();
        static readonly Collider[] hits = new Collider[16];

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (Environment.GetCommandLineArgs().Contains("-sidneyTaxiAudit")) new GameObject("Taxi acceptance audit").AddComponent<SidTaxiAudit>();
        }
        void Awake()
        {
            if (string.IsNullOrEmpty(SidSave.Arg("-sidneySaveDir")))
            { Debug.LogError("Taxi audit requires -sidneySaveDir; refusing to touch a normal save."); Application.Quit(2); return; }
            folder = Path.Combine(SidSave.ReportsDir, "TaxiAudit"); Directory.CreateDirectory(folder);
            Application.logMessageReceived += LogError; StartCoroutine(Run());
        }
        void OnDestroy() { Application.logMessageReceived -= LogError; }
        void LogError(string message, string trace, LogType type)
        { if (type == LogType.Error || type == LogType.Exception) { errors++; lines.Add("ERROR " + message + " " + trace); Flush(); } }
        void Flush() { File.WriteAllLines(Path.Combine(folder, "checks.txt"), lines); }
        void Check(bool pass, string label) { lines.Add((pass ? "PASS " : "FAIL ") + label); if (!pass) failures++; Flush(); }
        void Info(string label) { lines.Add("INFO " + label); Flush(); }
        void Problem(string label) { if (problems.Add(label)) { lines.Add("DETAIL " + label); Flush(); } }

        static SidTraffic Net => SidTraffic.I;
        static SidPlayer Player => SidPlayer.I;
        static SidTrafficCar Cab => SidTaxi.Car ? SidTaxi.Car.GetComponent<SidTrafficCar>() : null;
        static int OnCall => Net.Cars.Count(c => c && c.name == "Your taxi");

        IEnumerator Run()
        {
            yield return new WaitForSecondsRealtime(4);
            SidGame.I.NewGame("Taxi verification", new SidLook { modelId = SidLooks.DefaultModel });
            float deadline = Time.realtimeSinceStartup + 40;
            while ((!SidGame.I.Started || SidGame.I.Mode != SidGame.GameMode.Play) && Time.realtimeSinceStartup < deadline) yield return null;
            Check(SidGame.I.Started, "fresh isolated adventure starts");
            var housing = SidHousing.I;
            var plot = housing && housing.Ready ? housing.plots.FirstOrDefault(p => p != null && housing.IsFree(p.id) && housing.TypesFor(p).Count > 0) : null;
            if (plot != null && housing.TestClaim(plot.id, ""))
            {
                deadline = Time.realtimeSinceStartup + 10;
                while (!SidSave.State.neighborhoodPopulated && Time.realtimeSinceStartup < deadline) yield return null;
            }
            Info("populated streets " + SidSave.State.neighborhoodPopulated);
            yield return new WaitForSeconds(.5f);
            Check(Net && Net.BuildGraph() && SidTaxi.I && SidTaxi.I.taxiPrefab, "road graph and taxi service available");
            if (!Net || !SidTaxi.I || !SidTaxi.I.taxiPrefab) { Finish(); yield break; }
            SidWorld.I.clockRunning = false; SidSave.State.minutes = 780;

            yield return FullTrip();
            yield return EarlyExitAndRecall();
            yield return WalkAway();
            yield return FollowAndRide();
            yield return Blocked();
            yield return TeleportMidRide();
            yield return NoStreet();
            yield return Repeated();

            Time.timeScale = 1;
            Check(overlaps == 0, "taxi never overlaps another vehicle (" + samples + " samples)");
            Check(offRoad == 0, "taxi stays on paved road");
            Finish();
        }

        // ------------------------------------------------------------ scenarios
        IEnumerator FullTrip()
        {
            SidTaxi.Cancel();
            Player.Teleport(new Vector3(-130, .2f, -9), 90);
            yield return new WaitForSeconds(.5f);
            Time.timeScale = 3;
            SidTaxi.Request("marina");
            yield return Until(() => SidTaxi.Coming || !SidTaxi.Busy, 15);
            var cab = Cab;
            Check(cab && SidTaxi.Coming, "request dispatches one real taxi");
            if (!cab) yield break;
            float away = Vector3.Distance(cab.transform.position, Player.transform.position);
            Check(OnRoad(cab.transform.position) && !Net.Cars.Any(c => c && c != cab && Touching(c, cab)) && away > 20 && away < 260,
                "taxi spawns on a clear road a short drive away (" + away.ToString("F0") + "m)");
            SidTaxi.Request("park"); SidTaxi.Request("marina"); yield return null;
            Check(Cab == cab && OnCall == 1, "repeat requests while it is coming add no second taxi");
            yield return Until(() => !SidTaxi.Coming, 120);
            Check(SidTaxi.Waiting && Cab == cab && SidTaxi.DoorNear(Player.transform.position), "same taxi arrives at an accessible kerb beside the player");
            if (!SidTaxi.Waiting) { Problem("pickup " + (Cab ? Cab.Describe() : "no cab")); yield break; }
            yield return Ride("marina", true);
        }

        IEnumerator EarlyExitAndRecall()
        {
            Time.timeScale = 3;
            SidTaxi.Request("park");
            yield return Pickup("park (early exit)");
            if (!SidTaxi.Waiting) yield break;
            var cab = Cab;
            SidTaxi.Board(); yield return null;
            yield return Until(() => cab.Speed > 4 && cab.EdgeT() > .1f, 20);
            yield return new WaitForSeconds(1.5f);
            Check(SidTaxi.Riding && cab.Speed > 1, "taxi is under way before hopping out (" + cab.Speed.ToString("F1") + " m/s)");
            SidTaxi.HopOut(); yield return null;
            Check(SidTaxi.Stopping || !SidTaxi.Riding, "hop-out request accepted mid-ride");
            yield return Until(() => !SidTaxi.Riding, 40);
            Check(!SidTaxi.Riding && Time.timeScale == 1, "taxi stops and the trip ends early");
            var at = cab ? cab.transform.position : Vector3.zero;
            Check(cab && cab.Speed < .5f && SidCozyData.Nodes.Values.All(n => Flat(n - at).magnitude > 11), "cab stops at the kerb clear of junctions");
            OnFeet("after hopping out early");
            Check(Flat(Player.transform.position - SidCozyData.Get("park").stand).magnitude > 25, "early exit is short of the destination");
            // calling again at once must not be undone by the old cab pulling away
            Time.timeScale = 3;
            SidTaxi.Request("plaza"); yield return null;
            yield return Until(() => SidTaxi.Coming || !SidTaxi.Busy, 15);
            Check(SidTaxi.Coming && Cab && Cab != cab && OnCall == 1, "a new taxi can be called straight after hopping out");
            yield return Until(() => !SidTaxi.Coming, 120);
            Check(SidTaxi.Waiting, "the new taxi arrives (not sent off with the old one)");
            if (!SidTaxi.Waiting) Problem("recall " + (Cab ? Cab.Describe() : "no cab"));
        }

        IEnumerator WalkAway()
        {
            if (!SidTaxi.Waiting) { SidTaxi.Cancel(); yield break; }
            var cab = Cab;
            var far = SidCozyData.Places.OrderBy(p => Mathf.Abs(Flat(p.stand - cab.transform.position).magnitude - 90)).First();
            SidTravel.PlaceAtStand(far);
            yield return new WaitForSecondsRealtime(3);                 // the cab's grace period is in real time
            Check(!SidTaxi.Busy && SidTaxi.Car == null, "walking away cancels the waiting taxi");
            OnFeet("after cancelling");
            yield return new WaitForSecondsRealtime(1);
            Check(OnCall == 0, "cancelled taxi is off duty");
        }

        IEnumerator FollowAndRide()
        {
            Time.timeScale = 3;
            var start = SidCozyData.Get("library") ?? SidCozyData.Places[0];
            SidTravel.PlaceAtStand(start); yield return new WaitForSeconds(.5f);
            var target = SidCozyData.Places.FirstOrDefault(p => p.id != start.id && p.id != "home" && Flat(p.stand - start.stand).magnitude is var d && d > 45 && d < 160
                && Net.Kerb(p.stand, out _, out _, out _, out var k) && k < 30);
            Time.timeScale = 3;
            SidTaxi.Request("home");
            yield return Until(() => SidTaxi.Coming || !SidTaxi.Busy, 15);
            if (target != null && SidTaxi.Coming)
            {
                SidTravel.PlaceAtStand(target);
                Info("player moved to " + target.id + " while the taxi was coming");
            }
            yield return Until(() => !SidTaxi.Coming, 150);
            Check(SidTaxi.Waiting && SidTaxi.DoorNear(Player.transform.position), "taxi follows the player to their new spot" + (target == null ? " (player stayed put)" : ""));
            if (!SidTaxi.Waiting) { Problem("follow " + (Cab ? Cab.Describe() : "no cab")); SidTaxi.Cancel(); yield break; }
            yield return Ride("home", false);
        }

        IEnumerator Blocked()
        {
            Time.timeScale = 3;
            int prior = SidTaxi.Rescues, priorPasses = SidTrafficCar.Overtakes + SidTrafficCar.Detours;
            SidTaxi.Request("plaza");
            yield return Until(() => SidTaxi.Coming || !SidTaxi.Busy, 15);
            var cab = Cab;
            if (!cab) { Check(false, "taxi dispatched for the blocked-street check"); yield break; }
            Net.Kerb(Player.transform.position, out var pa, out var pb, out _, out _);
            // block the cab's own street somewhere on the way (not the pickup street itself)
            yield return Until(() => !cab || !SidTaxi.Coming || (cab.OnStraight && cab.Speed > 2 && cab.EdgeT() < .6f && !(cab.From == pa && cab.To == pb)), 40);
            GameObject barrier = null;
            if (cab && SidTaxi.Coming)
            {
                barrier = GameObject.CreatePrimitive(PrimitiveType.Cube); barrier.name = "Audit temporary road block";
                barrier.transform.position = cab.transform.position + cab.transform.forward * 9 + Vector3.up;
                barrier.transform.rotation = cab.transform.rotation; barrier.transform.localScale = new Vector3(2.6f, 2, .5f);
                Physics.SyncTransforms();
            }
            yield return Until(() => !SidTaxi.Coming, 200);
            if (barrier) Destroy(barrier);
            // Dec 2026: a cab now drives round a block in its lane when the other lane is free (as any driver would);
            // a cab that cannot get by is still replaced. Either way the player is picked up.
            int replaced = SidTaxi.Rescues - prior, passes = SidTrafficCar.Overtakes + SidTrafficCar.Detours - priorPasses;
            Check(barrier != null && (replaced > 0 || passes > 0) && SidTaxi.Waiting,
                "a taxi blocked on its way drives round the block or is replaced, and still picks the player up (" + passes + " passes, " + replaced + " replaced)");
            if (!SidTaxi.Waiting) Problem("blocked " + (Cab ? Cab.Describe() : "no cab"));
            SidTaxi.Cancel(); yield return null;
            Check(!SidTaxi.Busy && OnCall == 0, "cancel clears every taxi");
        }

        IEnumerator TeleportMidRide()
        {
            Time.timeScale = 3;
            SidTravel.PlaceAtStand(SidCozyData.Get("plaza")); yield return new WaitForSeconds(.5f);
            SidTaxi.Request("park");
            yield return Pickup("park (teleport)");
            if (!SidTaxi.Waiting) yield break;
            SidTaxi.Board(); yield return new WaitForSeconds(2);
            Player.Teleport(SidCozyData.Get("home").stand + Vector3.up * .2f, 0);
            yield return new WaitForSeconds(.5f);
            Check(!SidTaxi.Busy && !Player.RidingIn, "a teleport mid-ride ends the trip cleanly");
            Time.timeScale = 1;
            OnFeet("after a teleport mid-ride");
        }

        IEnumerator NoStreet()
        {
            SidTaxi.Cancel();
            var off = SidCozyData.Places.FirstOrDefault(p => !Net.Kerb(p.stand, out _, out _, out _, out var k) || k > 70);
            if (off == null) { Info("every stop is within 70 m of a street: no-street fallback not exercised"); yield break; }
            SidTravel.PlaceAtStand(off); yield return new WaitForSeconds(1);
            var to = SidCozyData.Places.First(p => p.id != off.id);
            SidTaxi.Request(to);
            yield return new WaitForSecondsRealtime(3);
            Check(!SidTaxi.Busy && Flat(Player.transform.position - to.stand).magnitude < 8, "no street nearby: the trip still happens by the shortcut (" + off.id + ")");
        }

        IEnumerator Repeated()
        {
            Time.timeScale = 3;
            SidTravel.PlaceAtStand(SidCozyData.Get("plaza")); yield return new WaitForSeconds(.5f);
            int ok = 0;
            for (int i = 0; i < 4; i++)
            {
                SidTaxi.Request(i % 2 == 0 ? "marina" : "park");
                yield return Until(() => SidTaxi.Coming || !SidTaxi.Busy, 15);
                var cab = Cab;
                SidTaxi.Request("library"); yield return null;           // a second call is refused
                if (cab && SidTaxi.Coming && Cab == cab && OnCall == 1) ok++;
                SidTaxi.Cancel(); yield return null;
                if (SidTaxi.Busy || OnCall != 0) Problem("cycle " + i + " left busy=" + SidTaxi.Busy + " onCall=" + OnCall);
            }
            Check(ok == 4 && !SidTaxi.Busy && OnCall == 0, "call/cancel cycles work every time without duplicates (" + ok + "/4)");
            int offDuty = Net.Cars.Count(c => c && c.name.StartsWith("Taxi", StringComparison.Ordinal));
            Check(offDuty <= 3, "finished taxis don't pile up in town (" + offDuty + " off duty)");
            Time.timeScale = 1;
        }

        // ------------------------------------------------------------ steps
        IEnumerator Pickup(string what)
        {
            yield return Until(() => SidTaxi.Coming || !SidTaxi.Busy, 15);
            yield return Until(() => !SidTaxi.Coming, 150);
            // the legal kerb can be a few steps from where the player stands: walk over to the cab
            if (SidTaxi.Waiting && !SidTaxi.DoorNear(Player.transform.position))
            {
                var c = SidTaxi.Car;
                Info("walked " + Flat(c.position - Player.transform.position).magnitude.ToString("F1") + "m to the cab for " + what);
                Player.Teleport(c.position + c.right * 2.4f + Vector3.up * .2f, c.eulerAngles.y);
                yield return null;
            }
            Check(SidTaxi.Waiting && SidTaxi.DoorNear(Player.transform.position), "taxi arrives for " + what + " and waits for the player");
            if (!SidTaxi.Waiting) { Problem("pickup " + what + " " + (Cab ? Cab.Describe() : "no cab")); SidTaxi.Cancel(); }
        }

        IEnumerator Ride(string to, bool expectStreets)
        {
            var cab = Cab;
            Net.Kerb(SidCozyData.Get(to).stand, out var a, out var b, out var t, out _);
            var expected = Net.LanePosition(a, b, t);
            float dist = cab.DistanceTravelled; int junctions = cab.JunctionsPassed;
            SidTaxi.TestHurry = true;
            SidTaxi.Board(); yield return null;
            Check(SidTaxi.Riding && Player.RidingIn == cab.transform, "player boards the taxi to " + to);
            yield return Until(() => !SidTaxi.Riding, 160);
            SidTaxi.TestHurry = false;
            bool dropped = !SidTaxi.Riding && cab && SidTaxi.Car == cab.transform && cab.Parked;
            Check(dropped && Flat(Player.transform.position - expected).magnitude < 5.5f, "same taxi drops the player at the " + to + " kerb");
            if (!dropped && cab) Problem("dropoff " + to + " " + cab.Describe());
            if (expectStreets) Check(cab && cab.DistanceTravelled - dist > 75 && cab.JunctionsPassed > junctions, "ride covers real streets and junctions");
            OnFeet("after arriving at " + to);
            yield return new WaitForSeconds(3);
            Check(!SidTaxi.Busy && SidTaxi.Car == null && OnCall == 0, "after the drop-off the cab drives off and the service is free");
            Time.timeScale = 3;
        }

        IEnumerator Until(Func<bool> done, float realSeconds)
        {
            float end = Time.realtimeSinceStartup + realSeconds;
            while (!done() && Time.realtimeSinceStartup < end) { Inspect(); yield return new WaitForSeconds(.25f); }
        }

        /// <summary>Back on foot: controller on, camera on the player, standing on ground, inside nothing, able to walk.</summary>
        void OnFeet(string when)
        {
            var pl = Player; var cc = pl.GetComponent<CharacterController>();
            var p = pl.transform.position;
            bool ground = Physics.Raycast(p + Vector3.up, Vector3.down, 2.5f, SidTraffic.WorldMask, QueryTriggerInteraction.Ignore);
            float r = cc ? cc.radius : .35f, h = cc ? cc.height : 1.7f;
            int n = Physics.OverlapCapsuleNonAlloc(p + Vector3.up * (r + .2f), p + Vector3.up * (h - r), r * .9f, hits, ~(1 << 4), QueryTriggerInteraction.Ignore);
            var inside = Enumerable.Range(0, n).Select(i => hits[i]).Where(c => c && !c.GetComponentInParent<SidPlayer>()).Select(c => c.name).ToList();
            bool moves = false;
            if (cc && cc.enabled)
                foreach (var dir in new[] { pl.transform.forward, -pl.transform.forward, pl.transform.right, -pl.transform.right })
                {
                    var before = pl.transform.position; cc.Move(dir * .4f);
                    if (Flat(pl.transform.position - before).magnitude > .1f) { moves = true; break; }
                }
            Check(!pl.RidingIn && cc && cc.enabled && ground && inside.Count == 0 && moves && (!SidCamera.I || SidCamera.I.target == pl.transform),
                "player is back on their feet and can walk " + when + (inside.Count > 0 ? " (inside " + string.Join(",", inside) + ")" : ""));
        }

        void Inspect()
        {
            var cab = Cab; if (!cab) return;
            samples++;
            if (!OnRoad(cab.transform.position)) { offRoad++; Problem("taxi off road " + cab.transform.position.ToString("F1")); }
            foreach (var c in Net.Cars)
                if (c && c != cab && Touching(c, cab)) { overlaps++; Problem("taxi overlap with " + c.name + " " + c.From + " -> " + c.To); }
        }

        static Vector3 Flat(Vector3 v) { v.y = 0; return v; }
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
            if (ring < 10.6f) return true;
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
