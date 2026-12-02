using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>"Call car" (phone, Actions): the player's own car drives itself, along the town's streets, to a free parking bay at the
    /// kerb near where the player stands.  Only the caller's own car can be called (it is the one SidVehicle.Player); one call at a
    /// time (the same car is moved, nothing is ever spawned); it stops for people and other cars; it parks in a bay that leaves every
    /// traffic lane free and clear of other cars and people.  Online, the car's pose is published like any parked car's, so friends see
    /// it glide in (SidNetCars / SidVehicle.Follow).  If no street or bay is reachable the player is told so.</summary>
    [DefaultExecutionOrder(-30)]          // after SidNetCars (-40), before the car reads its controls
    public sealed class SidCarCall : MonoBehaviour
    {
        static SidCarCall I;
        const float Cruise = 10f, ReachBay = 45f, Merge = 12f, Pull = 12f, NodeMargin = 7f;
        const float StuckAfter = 20f, TripLimit = 600f;

        // path being followed
        readonly List<Vector3> path = new List<Vector3>();
        readonly List<float> along = new List<float>();
        SidVehicle car;
        bool active;
        int seg; float total, stuckFor, bestRemaining, trip, saveAt, replanAt, waitedFor;
        Vector3 bayPos; float bayYaw;
        bool finishing; float finishT; Quaternion finishFrom;
        int hops; Vector3 lastPos;

        /// <summary>The call is in progress: the car is driving itself.</summary>
        public static bool Active => I && I.active;
        /// <summary>What happened last (tests read it): "none", "started", "arrived", "unreachable", "busy", "blocked", "cancelled" ...</summary>
        public static string Outcome = "none";
        /// <summary>Where the car is heading (valid while Active).</summary>
        public static Vector3 Destination => I ? I.bayPos : Vector3.zero;
        public static float PathLength => I ? I.total : 0;
        /// <summary>Last planning / driving note, for tests and the log.</summary>
        public static string Debug = "";

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (I) return;
            var go = new GameObject("Sidney car call"); DontDestroyOnLoad(go);
            I = go.AddComponent<SidCarCall>();
        }
        void OnDestroy() { if (I == this) I = null; }

        static void Say(string text, Color c, float seconds = 4f) { SidHUD.I?.Toast(text, c, seconds); }
        static Vector3 Flat(Vector3 v) { v.y = 0; return v; }

        // ------------------------------------------------------------ the request
        /// <summary>The Actions button: send our own car to the spot where we stand.</summary>
        public static void Call()
        {
            if (!I) Boot();
            I.Request();
        }

        void Request()
        {
            var pl = SidPlayer.I; var vehicle = SidVehicle.Player;
            if (!pl || !SidGame.I || !SidGame.I.Started) return;
            if (!SidVehicle.Available || !vehicle) { Outcome = "no car"; Say("You don't have a car yet. Choose a home first and your car will be waiting for you.", SidUI.Coral); return; }
            if (active) { Outcome = "busy"; Say("Your car is already on its way. Hang on a moment!", SidUI.Gold); return; }
            if (pl.InVehicle || pl.Aboard || pl.RidingIn) { Outcome = "busy"; Say("Get out of the vehicle first, then call your car.", SidUI.Coral); return; }
            if (pl.InInterior) { Outcome = "indoors"; Say("Step outside first. Your car can't come in here.", SidUI.Coral); return; }
            if (SidVehicle.Driving || SidVehicle.Riding || vehicle.Following || SidNetCars.Occupied(vehicle) || SidVehiclePlacement.Waiting(vehicle.transform))
            { Outcome = "busy"; Say("Your car is in use right now.", SidUI.Coral); return; }
            if (Vector3.Distance(Flat(pl.transform.position), Flat(vehicle.transform.position)) < 8f)
            { Outcome = "here"; Say("Your car is already right here!", SidUI.Sea); return; }
            if (!Plan(vehicle, pl.transform.position, out var reason))
            {
                Outcome = "unreachable"; Say(reason, SidUI.Coral, 5f); return;
            }
            car = vehicle; active = true; finishing = false;
            car.SetAutopilot(true);
            stuckFor = trip = waitedFor = 0; bestRemaining = total; replanAt = Time.time + 2f; hops = 0; lastPos = Flat(car.transform.position);
            Outcome = "started";
            int seconds = Mathf.Max(5, Mathf.RoundToInt(total / 8f / 5f) * 5);
            Say("Your car is on its way: about " + seconds + " seconds. Wait for it near the kerb.", SidUI.Gold, 5f);
            SidAudio.Play("phone", 0.35f, true);
        }

        // ------------------------------------------------------------ planning
        struct Bay { public Vector3 pos; public float yaw; public string u, v; public float s; }

        /// <summary>Choose a parking bay near <paramref name="player"/> and a street route to it from the car; fills the path.</summary>
        bool Plan(SidVehicle vehicle, Vector3 player, out string reason)
        {
            reason = "Your car can't reach you here: there's no road or free parking space close enough. Walk to a street and call it again.";
            var net = SidTraffic.I;
            if (!net || !net.BuildGraph() || !SidCozyData.Load()) return false;
            // the nearest street first; if the car can't get there (no route), the next nearest one, and so on
            var skip = new HashSet<(string, string)>(); string why = null;
            for (int attempt = 0; attempt < 10; attempt++)
            {
                if (!FindBay(vehicle, player, skip, out var found)) break;
                if (PlanTo(vehicle, found, out why)) return true;
                skip.Add((found.u, found.v)); skip.Add((found.v, found.u));
            }
            if (why != null) reason = why;
            return false;
        }

        bool PlanTo(SidVehicle vehicle, Bay bay, out string reason)
        {
            reason = "";
            var net = SidTraffic.I;
            var nodes = SidCozyData.Nodes;
            string fail = "Your car can't find a way through the streets to reach you.";
            // where the car stands now: its street, the way it faces
            if (!NearestEdge(vehicle.transform.position, out var ca, out var cb, out float ct, out float cdist) || cdist > 120f) { reason = "Your car can't get onto a street from where it is parked."; return false; }
            var fwd = Flat(vehicle.transform.forward).normalized;
            if (Vector3.Dot(fwd, nodes[cb] - nodes[ca]) < 0) { (ca, cb) = (cb, ca); ct = 1 - ct; }
            float clen = Vector3.Distance(nodes[ca], nodes[cb]);
            float blen = Vector3.Distance(nodes[bay.u], nodes[bay.v]);
            // the edges to drive, in order
            var edges = new List<(string u, string v)> { (ca, cb) };
            bool sameStreet = ca == bay.u && cb == bay.v && ct * clen + Merge + 3f < bay.s - Pull;
            if (!sameStreet)
            {
                var route = net.RouteTo(cb, bay.u, bay.v, ca);
                if (route == null) { reason = fail; return false; }
                var seq = new List<string> { cb }; seq.AddRange(route);
                // RouteTo may start by repeating the start node when the car already is on the stop's street
                for (int i = 1; i < seq.Count; i++) if (seq[i] != seq[i - 1]) edges.Add((seq[i - 1], seq[i]));
            }
            // the last edge must be the stop's own
            if (edges[edges.Count - 1] != (bay.u, bay.v)) { if (!sameStreet) { reason = fail; return false; } }
            if (sameStreet) edges[0] = (bay.u, bay.v);

            var pts = new List<Vector3> { Flat(vehicle.transform.position) };
            var curPt = pts[0]; var curDir = fwd;
            for (int i = 0; i < edges.Count; i++)
            {
                var (u, v) = edges[i];
                float len = Vector3.Distance(nodes[u], nodes[v]);
                var dir = Flat(nodes[v] - nodes[u]).normalized;
                bool first = i == 0, last = i == edges.Count - 1;
                Vector3 Lane(float d) => Flat(net.LanePosition(u, v, Mathf.Clamp01(d / len)));
                if (first && !sameStreet)
                {
                    float d0 = ct * len;
                    if (d0 + Merge + 4f <= len - NodeMargin)
                    {
                        var entry = Lane(d0 + Merge);
                        Connect(pts, curPt, curDir, entry, dir); curPt = entry; curDir = dir;
                        var exit = Lane(len - NodeMargin); Connect(pts, curPt, curDir, exit, dir); curPt = exit;
                    }
                    // else: the car is already at the junction: go straight into the next edge from where it stands
                    continue;
                }
                if (first && sameStreet)
                {
                    float d0 = ct * len;
                    var entry = Lane(d0 + Merge);
                    Connect(pts, curPt, curDir, entry, dir); curPt = entry; curDir = dir;
                }
                else
                {
                    var entry = Lane(NodeMargin);
                    Connect(pts, curPt, curDir, entry, dir); curPt = entry; curDir = dir;
                }
                if (last)
                {
                    float pull = Mathf.Min(Pull, bay.s - 8f);
                    var exit = Lane(Mathf.Max(bay.s - pull, NodeMargin + 1f));
                    if (Vector3.Dot(exit - curPt, dir) > 0.5f) { Connect(pts, curPt, curDir, exit, dir); curPt = exit; curDir = dir; }
                    Connect(pts, curPt, curDir, Flat(bay.pos), Quaternion.Euler(0, bay.yaw, 0) * Vector3.forward);
                }
                else
                {
                    var exit = Lane(len - NodeMargin); Connect(pts, curPt, curDir, exit, dir); curPt = exit; curDir = dir;
                }
            }
            path.Clear(); path.AddRange(pts);
            along.Clear(); along.Add(0);
            for (int i = 1; i < path.Count; i++) along.Add(along[i - 1] + Vector3.Distance(path[i - 1], path[i]));
            total = along[along.Count - 1]; seg = 0;
            bayPos = bay.pos; bayYaw = bay.yaw;
            return total > 1f && total < 8000f;
        }

        /// <summary>A smooth curve from a point and heading to another point and heading (cubic Bezier, flat).</summary>
        static void Connect(List<Vector3> pts, Vector3 from, Vector3 fromDir, Vector3 to, Vector3 toDir)
        {
            float d = Vector3.Distance(from, to);
            if (d < 0.5f) return;
            float k = Mathf.Clamp(d / 3f, 2f, 9f);
            var p1 = from + fromDir.normalized * k; var p2 = to - toDir.normalized * k;
            int n = Mathf.Max(3, Mathf.CeilToInt(d / 2.5f));
            for (int i = 1; i <= n; i++)
            {
                float t = i / (float)n, m = 1 - t;
                pts.Add(m * m * m * from + 3 * m * m * t * p1 + 3 * m * t * t * p2 + t * t * t * to);
            }
        }

        /// <summary>Closest street segment to p (unclamped fraction along it), as a directed edge a -> b.</summary>
        static bool NearestEdge(Vector3 p, out string a, out string b, out float t, out float dist)
        {
            a = b = null; t = 0; dist = float.MaxValue; p.y = 0;
            foreach (var (x, y) in SidCozyData.Edges)
            {
                var pa = SidCozyData.Nodes[x]; var pb = SidCozyData.Nodes[y]; var d = pb - pa; float len = d.magnitude;
                if (len < 1) continue;
                float u = Mathf.Clamp01(Vector3.Dot(p - pa, d) / (len * len));
                float dd = Vector3.Distance(p, pa + d * u);
                if (dd < dist) { dist = dd; a = x; b = y; t = u; }
            }
            return a != null;
        }

        /// <summary>A bay at the right-hand kerb of a street near the player where the car fits on asphalt, clear of the traffic lanes, other
        /// cars and people (the same admission rules every parked car follows).</summary>
        bool FindBay(SidVehicle vehicle, Vector3 player, HashSet<(string, string)> skip, out Bay best)
        {
            best = default;
            var shape = SidVehiclePlacement.Measure(vehicle.transform);
            var nodes = SidCozyData.Nodes; var net = SidTraffic.I;
            // the nearest street always wins: look close first, then wider and wider, and in the end accept a stop in the lane itself
            float[] radii = { ReachBay, 90f, 160f, 300f, 700f, 5000f };
            // at each distance: the normal parking rules first, then (as a last resort) a stop in the lane itself, before looking any farther:
            // the street nearest the player always wins
            for (int stage = 0; stage < radii.Length * 2; stage++)
            {
                float reach = radii[stage / 2]; bool lastResort = stage % 2 == 1;
                var candidates = new List<Bay>();
                foreach (var (x, y) in SidCozyData.Edges)
                    foreach (var (u, v) in new[] { (x, y), (y, x) })
                    {
                        if (skip.Contains((u, v))) continue;
                        var pa = nodes[u]; var pb = nodes[v]; var delta = Flat(pb - pa); float len = delta.magnitude;
                        float margin = len >= 40 ? 18f : 10f;
                        if (len < 24) continue;
                        var dir = delta / len; var right = Vector3.Cross(Vector3.up, dir);
                        float closest = Mathf.Clamp(Vector3.Dot(Flat(player) - pa, dir), margin, len - margin);
                        if (Vector3.Distance(Flat(player), pa + dir * closest) > reach + 12) continue;
                        float hw = SidTraffic.HalfWidth(u, v); float yaw = Quaternion.LookRotation(dir).eulerAngles.y;
                        var insets = lastResort ? new[] { 1.15f, 1.6f, hw * 0.5f } : new[] { 1.15f, 1.6f };
                        for (float s = margin; s <= len - margin; s += 3f)
                            foreach (float inset in insets)
                            {
                                var at = pa + dir * s + right * (hw - inset);
                                float d = Vector3.Distance(Flat(at), Flat(player));
                                if (d <= reach) candidates.Add(new Bay { pos = at, yaw = yaw, u = u, v = v, s = s });
                            }
                    }
                candidates.Sort((p, q) => Vector3.Distance(Flat(p.pos), Flat(player)).CompareTo(Vector3.Distance(Flat(q.pos), Flat(player))));
                int tried = 0; int poseOk = 0;
                foreach (var c in candidates)
                {
                    if (tried++ >= 220) break;
                    if (!SidVehiclePlacement.TryPose(vehicle.transform, shape, c.pos, c.yaw, out var pos, out var rot, true)) continue;
                    poseOk++;
                    if (lastResort || (SidVehiclePlacement.ParkingClear(vehicle.transform, shape, pos, rot) && PullInClear(vehicle, shape, net, c, pos)))
                    { best = c; best.pos = pos; Debug = "bay found (stage " + stage + ") after " + tried + " of " + candidates.Count; return true; }
                }
                Debug = "no bay: stage " + stage + ", " + candidates.Count + " candidates, " + tried + " tried, " + poseOk + " on asphalt and clear";
            }
            return false;
        }

        /// <summary>The car swings from its lane into the bay: every pose along that curve must be free (a neighbouring parked car
        /// beside the entrance would otherwise be clipped).</summary>
        static bool PullInClear(SidVehicle vehicle, Bounds shape, SidTraffic net, Bay c, Vector3 pos)
        {
            var nodes = SidCozyData.Nodes; float len = Vector3.Distance(nodes[c.u], nodes[c.v]);
            float pull = Mathf.Min(Pull, c.s - 8f);
            var dir = Flat(nodes[c.v] - nodes[c.u]).normalized;
            var from = Flat(net.LanePosition(c.u, c.v, Mathf.Max(c.s - pull, NodeMargin + 1f) / len)); var to = Flat(pos);
            float d = Vector3.Distance(from, to); float k = Mathf.Clamp(d / 3f, 2f, 9f);
            var p1 = from + dir * k; var p2 = to - dir * k;
            for (int i = 1; i < 6; i++)
            {
                float t = i / 6f, m = 1 - t;
                var at = m * m * m * from + 3 * m * m * t * p1 + 3 * m * t * t * p2 + t * t * t * to;
                var ahead = 3 * m * m * (p1 - from) + 6 * m * t * (p2 - p1) + 3 * t * t * (to - p2);
                float yaw = Quaternion.LookRotation(Flat(ahead).sqrMagnitude > 0.01f ? Flat(ahead) : dir).eulerAngles.y;
                if (!SidVehiclePlacement.TryPose(vehicle.transform, shape, at, yaw, out _, out _, true)) return false;
            }
            return true;
        }

        // ------------------------------------------------------------ driving
        void Update()
        {
            if (!active) return;
            if (!car || !SidVehicle.Available || SidVehicle.Driving == car || SidVehicle.Riding == car || car.Following || SidNetCars.Occupied(car))
            { Stop("cancelled", car && SidNetCars.Occupied(car) ? "Your car stopped: someone got in." : null); return; }
            float dt = Time.deltaTime;
            if (dt <= 0) return;
            trip += dt;
            if (finishing) { Finish(dt); return; }
            if (trip > TripLimit) { Stop("blocked", "Your car took too long and gave up. Call it again when you're ready."); return; }

            var pos = Flat(car.transform.position); float speed = car.Speed;
            // where on the path (never looking back more than a little)
            int lo = Mathf.Max(0, seg - 1), hi = Mathf.Min(path.Count - 2, seg + 14); float bestD = float.MaxValue; int bestI = seg; float bestU = 0;
            for (int i = lo; i <= hi; i++)
            {
                var a = path[i]; var b = path[i + 1]; var ab = b - a; float l2 = ab.sqrMagnitude;
                float u = l2 > 0.0001f ? Mathf.Clamp01(Vector3.Dot(pos - a, ab) / l2) : 0;
                float d = Vector3.Distance(pos, a + ab * u);
                if (d < bestD - 0.01f) { bestD = d; bestI = i; bestU = u; }
            }
            seg = bestI;
            float s0 = along[seg] + (along[seg + 1] - along[seg]) * bestU, remaining = Mathf.Max(0, total - s0);

            // somebody stands where the car is going to stop: pick another bay
            if (Time.time >= replanAt)
            {
                replanAt = Time.time + 1.5f;
                var pl = SidPlayer.I;
                if (pl && remaining > 25f && Vector3.Distance(Flat(pl.transform.position), Flat(bayPos)) > 40f && !pl.InInterior)
                {
                    var oldPath = new List<Vector3>(path); var oldAlong = new List<float>(along); var oldTotal = total; var oldBay = bayPos; var oldYaw = bayYaw;
                    if (Plan(car, pl.transform.position, out _)) { seg = 0; bestRemaining = total; stuckFor = 0; Say("Your car is following you to your new spot.", SidUI.Gold, 3f); return; }
                    path.Clear(); path.AddRange(oldPath); along.Clear(); along.AddRange(oldAlong); total = oldTotal; bayPos = oldBay; bayYaw = oldYaw;
                }
            }

            // pure pursuit towards a point a little way ahead
            float ld = Mathf.Clamp(2.5f + speed * 0.35f, 3.5f, 6f);
            var target = PointAt(s0 + ld);
            var local = car.transform.InverseTransformPoint(new Vector3(target.x, car.transform.position.y, target.z));
            float alpha = Mathf.Atan2(local.x, Mathf.Max(0.01f, local.z)); if (local.z < 0) alpha = Mathf.Sign(local.x == 0 ? 1 : local.x) * Mathf.PI / 2;
            float steerDeg = Mathf.Atan2(2f * car.WheelBaseLength * Mathf.Sin(alpha), Mathf.Max(2f, local.magnitude)) * Mathf.Rad2Deg;
            float steerIn = steerDeg / Mathf.Max(5f, car.SteerLimit);

            // speed: slower round bends, gently into the stop, still for anything in the way
            float v = Mathf.Lerp(Cruise, 3.5f, Mathf.InverseLerp(12f, 50f, Mathf.Abs(alpha * Mathf.Rad2Deg)));
            float bend = Vector3.Angle(PointAt(s0 + 4f) - PointAt(s0 + 1f), PointAt(s0 + 18f) - PointAt(s0 + 12f));
            v = Mathf.Min(v, bend > 70f ? 3.2f : bend > 35f ? 4.5f : bend > 15f ? 7f : Cruise);
            if (remaining < 40f) v = Mathf.Min(v, Mathf.Sqrt(2f * 3.5f * Mathf.Max(0, remaining - 0.4f)) + 0.8f);
            // only what stands between the car and its stop matters: a parked car beyond the bay is none of its business
            float lookAhead = Mathf.Max(3.2f, speed * 1.2f + 2.4f);
            if (remaining < lookAhead + 1.5f) lookAhead = Mathf.Max(0.4f, remaining - 1.0f);
            bool blocked = car.ObstacleAhead(lookAhead);
            bool solid = blocked && car.ObstacleStatic;
            if (blocked) { v = 0; waitedFor += dt; } else waitedFor = 0;
            float throttle = Mathf.Clamp((v - speed) * 0.9f, -1f, 1f);
            bool hold = v <= 0.01f && speed < 1.5f;

            // boxed in at the kerb by something solid (parked cars nose to tail, a lamp post) right after setting off: the car
            // eases out onto the street lane of its route (the one place it may be set down), then drives on normally
            // (the same for someone or something that has stood in the lane for a long time: a pedestrian who won't budge)
            if (blocked && speed < 0.4f && hops < 4 && remaining > 8f && ((solid && waitedFor > 1.2f && seg < 8) || waitedFor > 8f))
            {
                hops++;
                if (HopOut(s0)) { waitedFor = 0; stuckFor = 0; lastPos = Flat(car.transform.position); return; }
            }
            car.AutoControl(throttle, steerIn, hold);
            Debug = "seg " + seg + "/" + (path.Count - 2) + " rem " + remaining.ToString("F1") + " off " + bestD.ToString("F1") + " v " + speed.ToString("F1") + "->" + v.ToString("F1") + " steer " + steerIn.ToString("F2") + " alpha " + (alpha * Mathf.Rad2Deg).ToString("F0") + (blocked ? " BLOCKED by " + car.ObstacleName : "") + " pos " + pos.ToString("F1");

            // progress, for the stuck test
            if (remaining < bestRemaining - 0.5f) { bestRemaining = remaining; stuckFor = 0; } else stuckFor += dt;
            if (stuckFor > StuckAfter)
            {
                Stop("blocked", "Your car got blocked on the way and stopped near " + SidMapMarkers.WhereIs(car.transform.position) + ". Walk over to it, or call it again.");
                return;
            }
            // arrived
            if (remaining < 0.9f || (seg >= path.Count - 2 && bestU > 0.97f && remaining < 2f) || (remaining < 3f && stuckFor > 2f && speed < 0.2f))
            {
                if (speed < 1.2f || remaining < 0.4f) { finishing = true; finishT = 0; finishFrom = car.transform.rotation; car.AutoControl(0, 0, true); }
            }
            if (Time.time >= saveAt) { saveAt = Time.time + 1f; Remember(); }
        }

        /// <summary>Set the car down on the lane of its route, a few metres on, where it fits (TryPose: on asphalt, clear of cars,
        /// people and solids), facing along the route.</summary>
        bool HopOut(float s0)
        {
            var shape = SidVehiclePlacement.Measure(car.transform);
            for (float s = s0 + 5f; s <= Mathf.Min(total - 2f, s0 + 45f); s += 2.5f)
            {
                var at = PointAt(s); var ahead = PointAt(s + 2f) - at;
                if (ahead.sqrMagnitude < 0.01f) continue;
                float yaw = Quaternion.LookRotation(Flat(ahead)).eulerAngles.y;
                if (!SidVehiclePlacement.TryPose(car.transform, shape, at, yaw, out var pos, out var rot, true)) continue;
                car.HoldStill();
                car.transform.SetPositionAndRotation(pos, rot); Physics.SyncTransforms();
                seg = Mathf.Max(0, seg); Debug = "eased out of its parking space at " + pos.ToString("F1");
                return true;
            }
            return false;
        }

        Vector3 PointAt(float s)
        {
            if (s >= total) return path[path.Count - 1];
            int i = seg; while (i < path.Count - 2 && along[i + 1] < s) i++;
            float l = along[i + 1] - along[i];
            return Vector3.Lerp(path[i], path[i + 1], l > 0.001f ? Mathf.Clamp01((s - along[i]) / l) : 0);
        }

        /// <summary>Settle into the bay: straighten up in the bay's direction, then hand the car back.</summary>
        void Finish(float dt)
        {
            car.AutoControl(0, 0, true);
            finishT += dt;
            var want = Quaternion.Euler(0, bayYaw, 0);
            var e = car.transform.eulerAngles;
            car.transform.rotation = Quaternion.Euler(e.x, Mathf.MoveTowardsAngle(e.y, bayYaw, 40f * dt), e.z);
            if (finishT < 0.6f && car.Speed > 0.05f) return;
            Arrived();
        }

        void Arrived()
        {
            car.AutoControl(0, 0, true); car.HoldStill();
            car.SetAutopilot(false);
            Remember(true);
            active = false; car = null; Outcome = "arrived";
            Say(SidPov.Text("Your car has arrived! Click on its door to get in.", "Your car has arrived! Walk up to it and press E to get in."), SidUI.Sea, 5f);
            SidAudio.PlayAt("car_horn", Destination, 0.5f);
        }

        void Remember(bool force = false)
        {
            var s = SidSave.State; if (s == null || !car) return;
            s.carPos = car.transform.position; s.carYaw = car.transform.eulerAngles.y; s.hasCar = true;
        }

        void Stop(string outcome, string why)
        {
            var c = car; active = false; car = null; finishing = false;
            if (c) { c.AutoControl(0, 0, true); c.HoldStill(); c.SetAutopilot(false); if (SidSave.State != null) { SidSave.State.carPos = c.transform.position; SidSave.State.carYaw = c.transform.eulerAngles.y; } }
            Outcome = outcome;
            if (why != null) Say(why, SidUI.Coral, 5f);
        }

        /// <summary>The adventure ended or a new one began: drop the call.</summary>
        public static void Cancel() { if (I && I.active) I.Stop("cancelled", null); }
    }
}
