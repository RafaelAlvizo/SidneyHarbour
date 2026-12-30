using Bay = SidneyHarbor.Game.SidVehiclePlacement.Bay;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>"Call My Car" (phone): the player's own car is set down at once in the free parking space in front of where the
    /// player stands (FindSpot) — it does not drive there — with a "This is your car" tag over it (SidCarTag).  Only the caller's
    /// own car can be called (it is the one SidVehicle.Player; the same car is moved, nothing is ever spawned); it is put in a bay
    /// that leaves every traffic lane free and is clear of other cars and people.  Online, the car's pose is published like any
    /// parked car's, so friends see it at its new place (SidNetCars / SidVehicle.Follow).  If no bay is free nearby the player is
    /// told so.
    /// The same component still drives the car itself along the town's streets when the player, at the wheel, picks a
    /// destination or asks it to park (DriveTo): it stops for people and other cars and parks in a free bay.</summary>
    [DefaultExecutionOrder(-30)]          // after SidNetCars (-40), before the car reads its controls
    public sealed class SidCarCall : MonoBehaviour
    {
        static SidCarCall I;
        const float ReachBay = 45f, Merge = 12f, Pull = 12f, NodeMargin = 7f;
        const float StuckAfter = 20f, TripLimit = 600f, VisitRange = 24f;

        // path being followed
        readonly List<Vector3> path = new List<Vector3>();
        readonly List<float> along = new List<float>();
        SidVehicle car;
        bool active, occupied;
        struct Crossing { public string node, from, next; public Vector3 dir; public float stop, release, limit; }
        readonly List<Crossing> crossings = new List<Crossing>();
        // the U-turns on the path: x = where the turn begins, y = where the car is back in its lane (metres along the
        // path), z = the pace it is driven at
        readonly List<Vector3> sweeps = new List<Vector3>();
        int crossing;
        string held, queued;
        float halfLength, halfWidth, finalLimit;
        public static string HeldJunction => I ? I.held : null;
        public static bool DrivingRoute(SidVehicle vehicle) => I && I.active && I.occupied && I.car == vehicle;
        internal static float Progress => I && I.active ? I.progress : 0;
        internal static string DestinationName => I && I.active ? I.destinationName : null;
        /// <summary>The way being driven, point by point (the checks compare it with where the car went).</summary>
        internal static IReadOnlyList<Vector3> Route => I ? I.path : (IReadOnlyList<Vector3>)System.Array.Empty<Vector3>();

        void Release()
        {
            if (SidTraffic.I) { SidTraffic.I.ReleaseJunction(held, this); SidTraffic.I.ReleaseJunction(queued, this); SidTraffic.I.Passing.Remove(this); }
            held = queued = null;
            passS0 = -1;
        }

        // ------------------------------------------------------------ going round something stopped in the lane (Dec 2026)
        // A pass is a sideways offset of the route between passS0 and passS3 (route metres): easing out to passLat
        // (negative = towards the other lane) by passS1, holding it to passS2, easing back by passS3.
        float passS0 = -1, passS1, passS2, passS3, passLat, passTryAt, backDist = 2f, honkAt = -99, holdFor;
        internal static int Passes { get; private set; }

        float PassOffset(float s)
        {
            if (passS0 < 0 || s <= passS0 || s >= passS3) return 0;
            if (s < passS1) return passLat * Mathf.SmoothStep(0, 1, (s - passS0) / (passS1 - passS0));
            if (s < passS2) return passLat;
            return passLat * (1 - Mathf.SmoothStep(0, 1, (s - passS2) / (passS3 - passS2)));
        }

        /// <summary>Plan a pass of the stopped car / thing ahead through the other lane (the same rules as town traffic:
        /// the other lane free all the way, done well before the next junction and the parking bay).</summary>
        bool TryPass(float s0, Collider solid)
        {
            var net = SidTraffic.I;
            if (!net || !NearestEdge(car.transform.position, out var a, out var b, out _, out float dist) || dist > 4f) return false;
            var nodes = SidCozyData.Nodes;
            var dir = Flat(nodes[b] - nodes[a]).normalized;
            if (Vector3.Dot(Flat(car.transform.forward).normalized, dir) < 0) { (a, b) = (b, a); dir = -dir; }
            if (Vector3.Dot(Flat(car.transform.forward).normalized, dir) < .95f) return false;
            var pa = Flat(nodes[a]); var right = Vector3.Cross(Vector3.up, dir);
            float len = Vector3.Distance(nodes[a], nodes[b]);
            float sEdge = Vector3.Dot(Flat(car.transform.position) - pa, dir);
            // the route must run straight down this street for the whole pass
            if (Vector3.Dot(Flat(PointAt(s0 + 30f) - PointAt(s0)).normalized, dir) < .97f && total - s0 > 30f) return false;
            if (!net.PlanPass(car.transform, car.Footprint, halfWidth, halfLength, a, b, solid, out var plan)) return false;
            float sOut = plan.end + halfLength + 2.5f, sBack = sOut + 7f;
            float offset = s0 - sEdge;
            float limit = len - (SidTraffic.CrosswalkStart(SidTraffic.CrossHalf(b, dir, net.Adj)) + SidTraffic.CrosswalkWidth + halfLength + 4f);
            if (sBack > limit || sBack + offset > total - 10f) return false;
            if (crossing < crossings.Count && crossings[crossing].stop - (sBack + offset) < 3f) return false;
            float room = plan.start - halfLength - .3f - sEdge;
            if (room < 5f)
            {
                // too close to swing out: back up a car length first (a real car can't step sideways)
                if (room > -.5f && Time.time >= retryAt && !car.ObstacleBehind(2.5f))
                {
                    backing = true; backStart = car.transform.position; backDist = Mathf.Clamp(5.6f - room, 1f, 4f);
                    backUntil = Time.time + 1f + backDist * .9f; backSteer = 0;
                }
                return false;
            }
            if (!net.OncomingClear(a, b, sEdge - 4f, sBack + 8f, car.transform)) return false;
            float lane = net.LaneFor(a, b), rampIn = Mathf.Clamp(room, 5f, 10f);
            float Lat(float s)
            {
                if (s < sEdge + rampIn) return Mathf.Lerp(lane, plan.lateral, Mathf.SmoothStep(0, 1, (s - sEdge) / rampIn));
                if (s < sOut) return plan.lateral;
                if (s < sBack) return Mathf.Lerp(plan.lateral, lane, Mathf.SmoothStep(0, 1, (s - sOut) / (sBack - sOut)));
                return lane;
            }
            var prev = Flat(car.transform.position);
            for (float s = sEdge + 1.2f; s <= sBack; s += 1.2f)
            {
                var p = pa + dir * s + right * Lat(s);
                float yaw = Quaternion.LookRotation(p - prev).eulerAngles.y;
                p.y = car.transform.position.y;
                if (!SidVehiclePlacement.PassPose(car.transform, car.Footprint, p, Quaternion.Euler(0, yaw, 0))) return false;
                prev = Flat(p);
            }
            passS0 = s0; passS1 = s0 + rampIn; passS2 = sOut + offset; passS3 = sBack + offset; passLat = plan.lateral - lane;
            net.Passing[this] = (a, b);
            Passes++;
            Debug = "Passing a stopped " + (car.ObstacleName ?? "obstacle");
            return true;
        }

        void Toot()
        {
            if (Time.time - honkAt < 6f || !car) return;
            honkAt = Time.time;
            SidAudio.PlayAt("car_horn", car.transform.position, .35f);
        }

        bool exitOnArrival, localParking, namedStop;
        Vector3? walkAfterParking;
        public static bool DriveTo(SidVehicle vehicle, Vector3 destination, bool parkAndExit = false, Vector3? walkTo = null,
            string destinationName = null)
        {
            if (!vehicle || SidVehicle.Driving != vehicle) return false;
            if (!I) Boot();
            if (I.active) I.Stop("cancelled", null, false);
            I.walkAfterParking = walkTo;
            I.exitOnArrival = parkAndExit;
            I.namedStop = destinationName != null;
            // The guided trip to the bank also exits on arrival, but is a normal destination.
            I.localParking = destinationName == null && parkAndExit && !walkTo.HasValue && (vehicle.transform.position - destination).sqrMagnitude < 1f;
            I.requestedStop = destination;
            bool planned = I.Plan(vehicle, destination, out var reason);
            if (!planned && destinationName == null)
            { Debug = reason + " " + Debug; Say("There is no free curb space near that destination.", SidUI.Coral, 2); return false; }
            I.Begin(vehicle, true, destinationName ?? (I.localParking ? "Parking nearby" : "Street stop"));
            if (!planned)
            {
                Debug = reason;
                I.bayPos = destination; I.total = 0;
                I.Recover();
            }
            SidClickMarker.Show(I.localParking ? I.bayPos : destination, Vector3.up, false, true, true);
            return true;
        }

        public static void Manual(SidVehicle vehicle)
        {
            if (DrivingRoute(vehicle)) I.Stop("cancelled", null, false);
        }

        void Begin(SidVehicle vehicle, bool rider, string label = null)
        {
            tripId++;
            car = vehicle; active = true; occupied = rider; finishing = false;
            car.SetAutopilot(true);
            stuckFor = trip = waitedFor = 0; bestRemaining = total; replanAt = Time.time + 2f; hops = 0;
            backing = false; attempts = 0; retryAt = 0;
            destinationName = label;
            progress = routeStart = noProgress = 0;
            deadline = Mathf.Clamp(total / 3f + crossings.Count * 10f + 25f, 35f, TripLimit);
            Outcome = "started";
        }
        string destinationName;
        float progress, routeStart, noProgress, deadline;
        bool recovering;
        int tripId;
        int seg; float total, stuckFor, bestRemaining, trip, saveAt, replanAt, waitedFor, tourWait;
        Vector3 bayPos, requestedStop; float bayYaw;
        bool finishing; float finishT;
        int hops;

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
        /// <summary>Call My Car: our own car appears in front of where we stand.</summary>
        public static void Call()
        {
            if (!I) Boot();
            I.Request();
        }

        /// <summary>Why a call would be turned down right now, or null: the cheap checks of <see cref="Request"/> (not the route), so the
        /// phone's Call My Car can say so before the player presses Summon.</summary>
        public static string Problem()
        {
            var pl = SidPlayer.I; var vehicle = SidVehicle.Player;
            if (!pl || !SidGame.I || !SidGame.I.Started) return "Your car can't be called right now.";
            if (!SidVehicle.Available || !vehicle) return "Your car is not available yet.";
            if (Active) return "Your car is already on its way.";
            if (pl.InVehicle || pl.Aboard || pl.RidingIn) return "Get out of the vehicle first, then call your car.";
            if (pl.InInterior) return "Step outside first. Your car can't come in here.";
            if (SidVehicle.Driving || SidVehicle.Riding || vehicle.Following || SidNetCars.Occupied(vehicle) || SidVehiclePlacement.Waiting(vehicle.transform))
                return "Your car is in use right now.";
            if (Vector3.Distance(Flat(pl.transform.position), Flat(vehicle.transform.position)) < 8f) return "Your car is already right here!";
            return null;
        }

        void Request()
        {
            var pl = SidPlayer.I; var vehicle = SidVehicle.Player;
            if (!pl || !SidGame.I || !SidGame.I.Started) return;
            if (!SidVehicle.Available || !vehicle) { Outcome = "no car"; Say("Your car is not available yet.", SidUI.Coral); return; }
            if (active) { Outcome = "busy"; Say("Your car is already on its way. Hang on a moment!", SidUI.Gold); return; }
            if (pl.InVehicle || pl.Aboard || pl.RidingIn) { Outcome = "busy"; Say("Get out of the vehicle first, then call your car.", SidUI.Coral); return; }
            if (pl.InInterior) { Outcome = "indoors"; Say("Step outside first. Your car can't come in here.", SidUI.Coral); return; }
            if (SidVehicle.Driving || SidVehicle.Riding || vehicle.Following || SidNetCars.Occupied(vehicle) || SidVehiclePlacement.Waiting(vehicle.transform))
            { Outcome = "busy"; Say("Your car is in use right now.", SidUI.Coral); return; }
            if (Vector3.Distance(Flat(pl.transform.position), Flat(vehicle.transform.position)) < 8f)
            { Outcome = "here"; SidCarTag.Show(vehicle); Say("Your car is already right here!", SidUI.Sea); return; }
            // The car does not drive over: it is set down at once in the free kerbside space in front of the player.
            if (!FindSpot(vehicle, pl, out var spot, out var facing))
            {
                Outcome = "unreachable";
                Say("Your car can't reach you here: there's no road or free parking space close enough. Walk to a street and call it again.", SidUI.Coral, 5f);
                return;
            }
            vehicle.SetDown(spot, facing);
            bayPos = vehicle.transform.position; bayYaw = vehicle.transform.eulerAngles.y;
            Outcome = "arrived";
            SidTasks.Count(SidTasks.Summon);
            SidCarTag.Show(vehicle);
            float away = Vector3.Distance(Flat(pl.transform.position), Flat(bayPos));
            // the HUD's banner (SidPhoneScreen) says it; the toast stays for a game without the phone HUD, and for a
            // spot so hemmed in that the nearest free kerb is a walk away
            if (away > BesideYou) Say("Your car is waiting at the nearest free kerb, " + SidMapMarkers.WhereIs(bayPos) + ". Look for “" + SidCarTag.Words + "”.", SidUI.Sea, 6f);
            else if (SidPhoneScreen.I) SidPhoneScreen.CarArrived(Destination);
            else Say(SidPov.Text("Your car is here! Click on its door to get in.", "Your car is here! Walk up to it and press E to get in."), SidUI.Sea, 5f);
            SidAudio.PlayAt("car_horn", Destination, 0.5f);
        }

        // ------------------------------------------------------------ Call My Car: where the car is set down
        /// <summary>How far in front of the player the car is aimed for, and how near it must end up to be "beside you".</summary>
        const float FrontReach = 5f, BesideYou = 28f;

        /// <summary>Where Call My Car sets the car down: the free parking space nearest the spot a few steps in front of
        /// the player, the way they face — at the kerb of the street they stand on, or the nearest one.  A space is free
        /// when the whole car stands on the road there, out of every traffic lane, clear of other cars, of people (the
        /// player, townsfolk, friends online) and of anything solid, with room beside it to walk up and get in.  Spaces
        /// ahead of the player come before spaces behind them; the search widens only when nothing nearer is free.</summary>
        static bool FindSpot(SidVehicle vehicle, SidPlayer pl, out Vector3 position, out Quaternion rotation)
        {
            position = default; rotation = Quaternion.identity;
            if (!SidCozyData.Load()) return false;
            var shape = vehicle.Footprint;
            var at = pl.transform.position; var ahead = Flat(pl.transform.forward).normalized;
            var front = at + ahead * FrontReach;
            float Cost(Bay b) => Flat(b.pos - front).magnitude + (Vector3.Dot(Flat(b.pos - at), ahead) < 0 ? 14f : 0f);
            var tried = new HashSet<Vector3>();
            foreach (float reach in new[] { 16f, 30f, ReachBay, 88f, 155f })
            {
                var bays = SidVehiclePlacement.Bays(vehicle.transform, shape, at, reach, null, true);
                bays.Sort((a, b) => Cost(a).CompareTo(Cost(b)));
                foreach (var bay in bays)
                {
                    if (!tried.Add(bay.pos)) continue;          // (looked at in a nearer ring)
                    var along = Quaternion.Euler(0, bay.yaw, 0);
                    if (!SidVehiclePlacement.ParkingClear(vehicle.transform, shape, bay.pos, along)) continue;
                    if (!SidVehiclePlacement.TryPose(vehicle.transform, shape, bay.pos, bay.yaw, out var p, out var q, true)) continue;
                    if (!RoomToGetIn(vehicle, shape, p, q)) continue;
                    position = p; rotation = q;
                    Debug = "Set down " + Flat(p - at).magnitude.ToString("F1") + " m from the player, " + tried.Count + " spaces looked at.";
                    return true;
                }
            }
            Debug = "No free kerbside space within 155 m (" + tried.Count + " looked at).";
            return false;
        }

        /// <summary>Somebody can stand at one of the car's sides to open a door (a hedge or a wall is not hard against both).</summary>
        static bool RoomToGetIn(SidVehicle vehicle, Bounds shape, Vector3 position, Quaternion rotation)
        {
            var body = SidVehiclePlacement.Scaled(shape, vehicle.transform);
            const int solid = ~((1 << 2) | (1 << 4) | (1 << 8));
            for (int side = -1; side <= 1; side += 2)
            {
                var stand = position + rotation * new Vector3(body.center.x + side * (body.extents.x + 0.55f), 0, body.center.z);
                if (!SidVehiclePlacement.Ground(stand, out float ground)) continue;
                var feet = new Vector3(stand.x, ground, stand.z);
                if (!Physics.CheckCapsule(feet + Vector3.up * 0.5f, feet + Vector3.up * 1.4f, 0.3f, solid, QueryTriggerInteraction.Ignore)) return true;
            }
            return false;
        }

        // ------------------------------------------------------------ planning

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
                if (PlanTo(vehicle, found, out why)) { requestedStop = player; return true; }
                skip.Add((found.u, found.v));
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
            // the edges to drive, in order
            var edges = new List<(string u, string v)> { (ca, cb) };
            bool direct = DirectPullIn(vehicle, bay);
            // Pull out promptly from a curb, even when the next junction is close.
            // A long diagonal from the bay to the next street cuts across the corner.
            float merge = Mathf.Abs(vehicle.Speed) < 2f && cdist <= SidTraffic.HalfWidth(ca, cb) ? 8f : Merge;
            bool sameStreet = direct || (ca == bay.u && cb == bay.v && ct * clen + merge + 3f < bay.s - Pull);
            if (!sameStreet)
            {
                // (ahead: the car drives on along the streets that lead there; it turns round at the junction only where
                // the way round is a long detour, or there is none)
                var route = net.RouteTo(cb, bay.u, bay.v, ca, ahead: true);
                if (route == null) { reason = fail; return false; }
                var seq = new List<string> { cb }; seq.AddRange(route);
                // RouteTo may start by repeating the start node when the car already is on the stop's street
                for (int i = 1; i < seq.Count; i++) if (seq[i] != seq[i - 1]) edges.Add((seq[i - 1], seq[i]));
            }
            // the last edge must be the stop's own
            if (!sameStreet && edges[edges.Count - 1] != (bay.u, bay.v)) { reason = fail; return false; }
            if (sameStreet) edges[0] = (bay.u, bay.v);
            // At a junction, allow a short continuation to the next curb. Never
            // use an around-the-block route for the driver's Park command.
            bool parkHere = SidVehicle.Driving == vehicle && localParking;
            if (parkHere && !direct && (edges.Count != 2 || ca == bay.v ||
                (1 - ct) * clen + bay.s > 34f)) { reason = fail; return false; }

            var pts = new List<Vector3> { Flat(vehicle.transform.position) };
            var curPt = pts[0]; var curDir = fwd;
            // the U-turns of this route: where the sweep round begins and ends (points of the path) and its pace, by the
            // edge that comes back
            var turns = new Dictionary<int, (int from, int to, float pace)>();
            for (int i = 0; i < edges.Count; i++)
            {
                var (u, v) = edges[i];
                float len = Vector3.Distance(nodes[u], nodes[v]);
                var dir = Flat(nodes[v] - nodes[u]).normalized;
                bool first = i == 0, last = i == edges.Count - 1;
                Vector3 Lane(float d) => Flat(net.LanePosition(u, v, Mathf.Clamp01(d / len)));
                if (direct)
                {
                    Connect(pts, curPt, curDir, Flat(bay.pos), dir);
                    break;
                }
                // A U-turn at the end of this street (not the lap of the Beacon roundabout) is a wide sweep: the car
                // leaves its lane early for it, and a car standing at the kerb near the junction starts it from there.
                bool turnsBack = !last && edges[i + 1].v == u && !RoundaboutEnd(net, v);
                float leave = turnsBack ? Mathf.Min(SweepLead, len * .5f) : NodeMargin;
                if (first && !sameStreet)
                {
                    float d0 = ct * len;
                    if (d0 + merge <= len - leave)
                    {
                        var entry = Lane(d0 + merge);
                        Connect(pts, curPt, curDir, entry, dir); curPt = entry; curDir = dir;
                        var exit = Lane(len - leave); Connect(pts, curPt, curDir, exit, dir); curPt = exit;
                    }
                    // else: the car is already at the junction: go straight into the next edge from where it stands
                    continue;
                }
                if (first && sameStreet)
                {
                    float d0 = ct * len;
                    var entry = Lane(d0 + merge);
                    Connect(pts, curPt, curDir, entry, dir); curPt = entry; curDir = dir;
                }
                else
                {
                    bool back = i > 0 && edges[i - 1].u == v, lap = back && RoundaboutEnd(net, u);
                    var entry = Lane(back && !lap ? Mathf.Min(SweepBack, len * .4f) : NodeMargin);
                    if (lap)
                    {
                        var incoming = -dir;
                        SidTrafficCar.TurningLoop(net, u, incoming, Vector3.Cross(Vector3.up, incoming), net.LaneFor(v,u), p =>
                        {
                            p = Flat(p);
                            if ((p - curPt).sqrMagnitude > .05f) { curDir = (p - curPt).normalized; pts.Add(p); curPt = p; }
                        });
                    }
                    else if (back)
                    {
                        turns[i] = UTurn(vehicle, nodes[u], -dir, curDir, entry, dir, pts);
                        curPt = entry; curDir = dir;
                    }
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
                    var exit = Lane(len - leave);
                    if (!turnsBack || Vector3.Dot(exit - curPt, dir) > 0.5f) { Connect(pts, curPt, curDir, exit, dir); curPt = exit; curDir = dir; }
                }
            }
            float distance = 0;
            for (int i = 1; i < pts.Count; i++) distance += Vector3.Distance(pts[i-1], pts[i]);
            if (distance <= 1 || distance >= 8000 || (parkHere && distance > 34)) { reason = fail; return false; }
            Release(); crossing = 0; crossings.Clear();
            var footprint = vehicle.Footprint;
            halfLength = Mathf.Abs(vehicle.transform.lossyScale.z) * footprint.extents.z;
            halfWidth = Mathf.Abs(vehicle.transform.lossyScale.x) * footprint.extents.x;
            path.Clear(); path.AddRange(pts);
            along.Clear(); along.Add(0);
            for (int i = 1; i < path.Count; i++) along.Add(along[i - 1] + Vector3.Distance(path[i - 1], path[i]));
            total = along[along.Count - 1]; seg = 0;
            routeStart = progress;
            sweeps.Clear();
            foreach (var turn in turns.Values) sweeps.Add(new Vector3(along[turn.from], along[turn.to], turn.pace));
            int firstPoint = 0;
            for (int i = 0; i + 1 < edges.Count; i++)
            {
                var e = edges[i]; var next = edges[i + 1];
                var dir = (nodes[e.v] - nodes[e.u]).normalized;
                float stopBack = SidTraffic.CrosswalkStart(SidTraffic.CrossHalf(e.v, dir, net.Adj)) + SidTraffic.CrosswalkWidth + halfLength + .7f;
                var line = nodes[e.v] - dir * stopBack + Vector3.Cross(Vector3.up, dir) * net.LaneFor(e.u, e.v);
                float best = float.PositiveInfinity, at = 0; int closest = firstPoint;
                for (int j = firstPoint; j < path.Count - 1; j++)
                {
                    var d = path[j + 1] - path[j];
                    float f = Mathf.Clamp01(Vector3.Dot(line - path[j], d) / Mathf.Max(.001f, d.sqrMagnitude));
                    float error = (path[j] + d * f - line).sqrMagnitude;
                    if (error < best) { best = error; at = Mathf.Lerp(along[j], along[j + 1], f); closest = j; }
                    if (best < .3f && error > best + 4) break;
                }
                // (a U-turn holds its junction until the car is round and back in its lane)
                float release = turns.TryGetValue(i + 1, out var round) ? Mathf.Max(at + stopBack * 2 + 1, along[round.to]) : at + stopBack * 2 + 1;
                crossings.Add(new Crossing { node = e.v, from = e.u, next = next.v, dir = dir, limit = SidTraffic.SpeedLimit(e.u,e.v), stop = at, release = release });
                firstPoint = Mathf.Min(closest + 1, path.Count - 2);
            }
            finalLimit = SidTraffic.SpeedLimit(bay.u,bay.v);
            bayPos = bay.pos; bayYaw = bay.yaw;
            return true;
        }

        /// <summary>The street ends at the Beacon roundabout: turning back there is a lap of it (SidTrafficCar.TurningLoop).</summary>
        static bool RoundaboutEnd(SidTraffic net, string node) =>
            (SidCozyData.Nodes[node] - SidCozyData.Roundabout).sqrMagnitude < 20 * 20 && net.Adj[node].Count <= 1;

        // The sweeps a U-turn may take, widest first: the radius of the turn and the pace it is driven at (the car steers
        // tighter the slower it goes: about 3.7 m at 3 m/s, 3.5 m at 2 m/s), then where its centre sits across the
        // street (towards the left of the way in) and along it (past the middle of the junction).
        static readonly (float radius, float pace)[] SweepSizes = { (4.3f, 3f), (3.9f, 2.6f), (3.55f, 2.1f) };
        static readonly float[] SweepAcross = { .15f, .6f, -.3f, 1f }, SweepAlong = { 2f, .5f, -1f, -2.5f };
        const float SweepLead = 16f, SweepBack = 12f, SweepAngle = 12f;

        /// <summary>A U-turn the car can steer: out towards the kerb on its right, round to the left in one sweep through
        /// the junction, and back in to its lane on the way out (a little more than half a circle, so both ends of it lie
        /// across the street and clear the corners).  Town traffic turns round on rails, in a hairpin one lane wide
        /// (SidTrafficCar.TurningLoop); given that hairpin, a car with a turning circle of eight metres ran wide of it,
        /// over the far corner and along the pavement.  Of the sweeps above, the first whose every pose stands on the road
        /// with room to spare is taken (the tightest one, in the middle of the street, where there is room for none: a
        /// dead end as narrow as the street).  Adds the way round, as far as <paramref name="entry"/>, to the path; returns
        /// where the turn itself begins and ends, and its pace.</summary>
        static (int from, int to, float pace) UTurn(SidVehicle vehicle, Vector3 node, Vector3 inDir, Vector3 fromDir, Vector3 entry, Vector3 outDir, List<Vector3> pts)
        {
            node = Flat(node); inDir = Flat(inDir).normalized;
            var right = Vector3.Cross(Vector3.up, inDir);
            var from = pts[pts.Count - 1];
            float lean = SweepAngle * Mathf.Deg2Rad, height = vehicle.transform.position.y;
            var shape = SidVehiclePlacement.Scaled(vehicle.Footprint, vehicle.transform);
            var centre = new Vector3(shape.center.x, 0, shape.center.z);
            var way = new List<Vector3>();
            // The way round a sweep: in from where the car is, the turn, out to its lane.  Returns where the turn begins.
            int Sweep(float radius, float across, float along)
            {
                Vector3 On(float angle) => node + inDir * (along + radius * Mathf.Sin(angle)) + right * (radius * Mathf.Cos(angle) - across);
                way.Clear();
                var start = On(-lean);
                if (Vector3.Dot(start - from, inDir) < 3f) return -1;             // (no room left to lead in to this one)
                Connect(way, from, fromDir, start, inDir * Mathf.Cos(lean) + right * Mathf.Sin(lean));
                int turn = way.Count;
                const int steps = 18;
                for (int k = 1; k <= steps; k++) way.Add(On(-lean + (Mathf.PI + 2 * lean) * k / steps));
                Connect(way, way[way.Count - 1], -inDir * Mathf.Cos(lean) + right * Mathf.Sin(lean), entry, outDir);
                return turn;
            }
            // Every pose of the way stands on the road: the outline of the car, and from the turn on (where it steers
            // as hard as it can, and follows its way less closely) a third of a metre more all round.
            bool OnRoad(int turn)
            {
                for (int j = 0; j < way.Count; j++)
                {
                    if ((way[j] - from).sqrMagnitude < 2.5f * 2.5f) continue;     // (where the car stands now: a kerbside space)
                    var heading = way[Mathf.Min(j + 1, way.Count - 1)] - (j > 0 ? way[j - 1] : from);
                    if (heading.sqrMagnitude < .0001f) continue;
                    var facing = Quaternion.LookRotation(heading);
                    float spare = j >= turn - 1 ? .35f : .05f;
                    var half = new Vector2(shape.extents.x + spare, shape.extents.z + spare);
                    for (int k = 0; k < 8; k++)
                    {
                        // the four corners, then the middle of each side
                        var local = k < 4 ? new Vector3((k & 1) == 0 ? -half.x : half.x, 0, (k & 2) == 0 ? -half.y : half.y)
                            : new Vector3(k == 4 ? -half.x : k == 5 ? half.x : 0, 0, k == 6 ? -half.y : k == 7 ? half.y : 0);
                        var at = way[j] + facing * (centre + local); at.y = height;
                        if (!SidVehiclePlacement.RoadAt(at)) return false;
                    }
                }
                return true;
            }
            int begins = -1; float pace = 0;
            foreach (var size in SweepSizes)
            {
                foreach (float across in SweepAcross)
                {
                    foreach (float along in SweepAlong)
                    {
                        int turn = Sweep(size.radius, across, along);
                        if (turn >= 0 && OnRoad(turn)) { begins = turn; pace = size.pace; break; }
                    }
                    if (begins >= 0) break;
                }
                if (begins >= 0) break;
            }
            if (begins < 0)
            {
                var tight = SweepSizes[SweepSizes.Length - 1];
                pace = tight.pace;
                foreach (float along in SweepAlong) if ((begins = Sweep(tight.radius, 0, along)) >= 0) break;
                // (no room to lead in to any sweep: the car is at the junction already.  Round from where it stands.)
                if (begins < 0) { way.Clear(); Connect(way, from, fromDir, entry, outDir); begins = 1; }
            }
            int first = pts.Count;
            pts.AddRange(way);
            if (pts[pts.Count - 1] != entry) pts.Add(entry);
            return (Mathf.Max(0, first + begins - 1), pts.Count - 1, pace);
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

        // A short lane-to-curb move needs neither a merge nor a trip round the block.
        static bool DirectPullIn(SidVehicle vehicle, Bay bay)
        {
            var dir = Quaternion.Euler(0, bay.yaw, 0) * Vector3.forward;
            if (Vector3.Dot(vehicle.transform.forward, dir) < .9f) return false;
            var delta = Flat(bay.pos - vehicle.transform.position);
            float ahead = Vector3.Dot(delta, dir);
            float lateral = Vector3.Dot(delta, Vector3.Cross(Vector3.up, dir));
            float braking = vehicle.Speed * vehicle.Speed / 7f;
            return lateral >= -.6f && lateral <= 4f && ahead >= Mathf.Max(4f, lateral * 2.6f, braking)
                && ahead <= Merge + Pull + 3f && bay.s > ahead;
        }

        bool FindBay(SidVehicle vehicle, Vector3 player, HashSet<(string, string)> skip, out Bay best, bool assisted = false)
        {
            best = default;
            var shape = vehicle.Footprint;
            int considered = 0, aligned = 0, supported = 0;
            bool riding = SidVehicle.Driving == vehicle;
            bool parking = riding && localParking;
            foreach (float reach in riding ? new[] { parking ? 27f : VisitRange } : new[] { 22f, ReachBay, 88f, 155f })
            {
                var bays = SidVehiclePlacement.Bays(vehicle.transform, shape, player, reach, skip, riding);
                // Bays are ordered by walking distance. Park here must stay local.
                if (parking)
                {
                    var direct = bays.Where(b => DirectPullIn(vehicle, b)).ToList();
                    direct.AddRange(bays.Where(b => !DirectPullIn(vehicle, b) &&
                        Vector3.Dot(b.pos - vehicle.transform.position, vehicle.transform.forward) > 1));
                    bays = direct;
                }
                float maxWalk = float.PositiveInfinity;
                foreach (var bay in bays)
                {
                    if ((bay.pos - player).sqrMagnitude > maxWalk * maxWalk) break;
                    considered++;
                    var rotation = Quaternion.Euler(0, bay.yaw, 0);
                    if (!SidVehiclePlacement.ParkingClear(vehicle.transform, shape, bay.pos, rotation)) continue;
                    aligned++;
                    if (!SidVehiclePlacement.TryPose(vehicle.transform, shape, bay.pos, bay.yaw, out var pos, out _, true)) continue;
                    supported++;
                    if (!assisted && !PullInClear(vehicle, shape, SidTraffic.I, bay, pos)) continue;
                    // Leave enough room to steer out on the next trip. Keep the nearest
                    // legal bay if getting more room would add over five metres on foot.
                    if (riding && !parking && !SidVehiclePlacement.TryPose(vehicle.transform, shape,
                        pos + rotation * Vector3.forward * 4.5f, bay.yaw, out _, out _, true))
                    {
                        if (best.u == null)
                        {
                            best = bay; best.pos = pos;
                            maxWalk = Vector3.Distance(player, pos) + 5f;
                        }
                        continue;
                    }
                    best = bay; best.pos = pos; return true;
                }
                if (best.u != null) return true;
            }
            Debug = $"Curb search: {considered} poses, {aligned} outside traffic, {supported} supported and free.";
            return false;
        }

        /// <summary>The car swings from its lane into the bay: every pose along that curve must be free (a neighbouring parked car
        /// beside the entrance would otherwise be clipped).</summary>
        static bool PullInClear(SidVehicle vehicle, Bounds shape, SidTraffic net, Bay c, Vector3 pos)
        {
            var nodes = SidCozyData.Nodes; float len = Vector3.Distance(nodes[c.u], nodes[c.v]);
            float pull = Mathf.Min(Pull, c.s - 8f);
            var dir = Flat(nodes[c.v] - nodes[c.u]).normalized;
            bool direct = DirectPullIn(vehicle, c);
            var from = direct ? Flat(vehicle.transform.position) : Flat(net.LanePosition(c.u, c.v, Mathf.Max(c.s - pull, NodeMargin + 1f) / len));
            var to = Flat(pos);
            float d = Vector3.Distance(from, to); float k = Mathf.Clamp(d / 3f, 2f, 9f);
            var p1 = from + (direct ? Flat(vehicle.transform.forward).normalized : dir) * k; var p2 = to - dir * k;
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

        // Back away from a jam at walking speed, then reacquire the same route.
        bool backing;
        int attempts;
        float backUntil, retryAt, backSteer;
        Vector3 backStart;

        void BackUp()
        {
            if (Time.time >= backUntil || (car.transform.position - backStart).sqrMagnitude >= backDist * backDist ||
                car.ObstacleBehind(1.4f))
            {
                car.HoldStill(); car.AutoControl(0, 0, true);
                backing = false; waitedFor = 0; retryAt = Time.time + 4; backDist = 2f; passTryAt = 0;
                seg = Mathf.Max(0, seg - 3);
                return;
            }
            car.AutoControl(car.Speed > -1.4f ? -1 : 0, backSteer, false);
            Debug = "Reversing to clear obstruction";
        }

        // ------------------------------------------------------------ driving
        void Update()
        {
            if (!active) return;
            if (!car || (occupied ? SidVehicle.Driving != car : !SidVehicle.Available || SidVehicle.Driving == car || SidVehicle.Riding == car || car.Following || SidNetCars.Occupied(car)))
            { Stop("cancelled", car && SidNetCars.Occupied(car) ? "Your car stopped: someone got in." : null); return; }
            if (recovering) return;
            float dt = Time.deltaTime;
            if (dt <= 0) return;
            trip += dt;
            // A red light, a pedestrian, reversing or repeated bay changes can all
            // postpone the normal stuck test. Bound the whole occupied trip too.
            noProgress += dt;
            if (occupied && !localParking && (noProgress > StuckAfter || trip > deadline))
            { Recover(); return; }
            if (finishing) { Finish(dt); return; }
            if (backing) { BackUp(); return; }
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
            progress = Mathf.Max(progress, Mathf.Lerp(routeStart, .99f, s0 / total));
            bool advanced = remaining < bestRemaining - .5f;
            if (advanced) { bestRemaining = remaining; noProgress = 0; attempts = 0; }

            // somebody stands where the car is going to stop: pick another bay
            if (!occupied && Time.time >= replanAt)
            {
                replanAt = Time.time + 1.5f;
                var pl = SidPlayer.I;
                if (pl && remaining > 25f && Vector3.Distance(Flat(pl.transform.position), Flat(bayPos)) > 40f && !pl.InInterior)
                {
                    if (Plan(car, pl.transform.position, out _)) { seg = 0; bestRemaining = total; stuckFor = 0; Say("Your car is following you to your new spot.", SidUI.Gold, 3f); return; }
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
            float cruise = Mathf.Min(car.maxSpeed, crossing < crossings.Count ? crossings[crossing].limit : finalLimit);
            // (Dec 2026: corners at a town pace, ~18-20 km/h, not a crawl)
            float v = Mathf.Lerp(cruise, 4.6f, Mathf.InverseLerp(12f, 50f, Mathf.Abs(alpha * Mathf.Rad2Deg)));
            float bend = Vector3.Angle(PointAt(s0 + 4f) - PointAt(s0 + 1f), PointAt(s0 + 18f) - PointAt(s0 + 12f));
            v = Mathf.Min(v, bend > 70f ? 5f : bend > 35f ? 6.2f : bend > 15f ? 8.5f : cruise);
            // a U-turn is one slow sweep, as anyone drives it (the car steers tightest at a walking pace): easing down to
            // that pace over the last metres before the turn, and holding it until the car is round
            foreach (var sweep in sweeps)
            {
                if (s0 < sweep.x - 10f || s0 > sweep.y) continue;
                v = Mathf.Min(v, sweep.z + Mathf.Max(0, sweep.x - 3f - s0) * .4f);
                break;
            }
            if (remaining < 40f) v = Mathf.Min(v, Mathf.Sqrt(2f * 3.5f * Mathf.Max(0, remaining - 0.4f)) + 0.8f);
            // only what stands between the car and its stop matters: a parked car beyond the bay is none of its business
            float lookAhead = Mathf.Max(3.2f, speed * 1.2f + 2.4f);
            if (remaining < lookAhead + 1.5f) lookAhead = Mathf.Max(0.4f, remaining - 1.0f);
            bool passing = passS0 >= 0 && s0 < passS3;
            if (passS0 >= 0 && !passing) { passS0 = -1; if (SidTraffic.I) SidTraffic.I.Passing.Remove(this); }
            // while going round something, look where the car is heading (the car being passed is beside it, not ahead)
            var heading = Flat(target) - pos;
            // (Dec 2026) look along the route, not straight ahead: round a bend (the roundabout) the straight look reached the
            // pavement and stopped the car for people standing there, out of its way
            var chord = Flat(PointAt(s0 + lookAhead + 1f)) - pos;
            var lookDir = chord.sqrMagnitude > .25f ? chord.normalized : car.transform.forward;
            bool blocked = passing && heading.sqrMagnitude > .01f ? car.ObstacleToward(heading.normalized, lookAhead) : car.ObstacleToward(lookDir, lookAhead);
            bool solid = blocked && car.ObstacleStatic;
            // A straight cast through a bend sees parked cars beyond the lane. Approach at
            // walking pace if the nearer sweep is clear, checking the new heading every frame.
            if (blocked && (solid || Mathf.Abs(steerIn) > .2f && !car.ObstacleName.StartsWith("person ")) &&
                !car.ObstacleToward(lookDir, Mathf.Max(1.4f, speed * speed / 10f + .8f)))
            {
                v = Mathf.Min(v, 1.8f);
                blocked = solid = false;
            }
            // Summer's tour: a new player's ride never stands still for long.  The kerb seen straight ahead across a bend
            // is no reason to stop when the way the car is turning is clear, and a car that holds the way steps aside.
            bool tour = occupied && SidTutorial.Active, tourHeld = false;
            if (tour && solid)
            {
                var toward = Flat(target) - pos;
                if (toward.sqrMagnitude > .01f && !car.ObstacleToward(toward.normalized, Mathf.Max(1.4f, speed * speed / 10f + .8f)))
                {
                    v = Mathf.Min(v, 4f);
                    blocked = solid = false;
                }
            }
            if (tour && blocked && car.ObstacleCar)
            {
                tourHeld = true;
                if ((tourWait += dt) > .6f) { SidTourTraffic.StepAside(car.ObstacleCar); tourWait = 0; }
            }
            // (a passer-by standing in front of it steps back out of the way)
            else if (tour && blocked && car.ObstaclePerson)
            {
                tourHeld = true;
                if ((tourWait += dt) > 1f) { SidTourTraffic.MakeWay(car.ObstaclePerson, car.transform); tourWait = 0; }
            }
            // Not on the tour: someone standing in front gets a toot and steps aside; a stopped car, a waiting taxi or a
            // box in the lane is driven round when the other lane is clear (as town traffic does).
            holdFor = blocked && speed < .5f ? holdFor + dt : 0;
            if (!tour && blocked && speed < .5f && holdFor > 1.2f)
            {
                if (car.ObstaclePerson)
                {
                    Toot();
                    if (SidRoadPeople.Movable(car.ObstaclePerson)) SidRoadPeople.MakeWay(car.ObstaclePerson, car.transform);
                }
                else if (!passing && Time.time >= passTryAt && Mathf.Abs(steerIn) < .3f)
                {
                    passTryAt = Time.time + .8f;
                    var other = car.ObstacleCar;
                    bool standing = other ? other.Parked || !other.InQueue && other.NoProgressFor > 4f && other.Speed < .3f
                        : car.ObstacleStatic && holdFor > 2f;
                    if (standing && TryPass(s0, other ? null : car.ObstacleCollider)) { waitedFor = holdFor = 0; stuckFor = 0; }
                    else if (standing && holdFor > 2.5f && !other) Toot();
                }
            }
            if (blocked) { v = 0; waitedFor += dt; } else waitedFor = 0;
            if (passing) v = Mathf.Min(v, 6f);
            bool yielding = false; string waitReason = "";
            if (crossing < crossings.Count)
            {
                var junction = crossings[crossing]; float toLine = junction.stop - s0;
                if (held == junction.node)
                {
                    if (s0 >= junction.release) { Release(); crossing++; }
                }
                else if (toLine < 20)
                {
                    var net = SidTraffic.I;
                    // (Summer's tour: no red light holds the ride for more than two seconds)
                    if (SidTutorial.Active) SidSignal.Hurry(junction.node, junction.dir, 2f);
                    bool red = SidSignal.MustStop(junction.node, junction.dir, toLine, speed);
                    bool clear = !blocked && net.ExitClear(junction.node, junction.next, halfLength, halfWidth);
                    queued = junction.node;
                    // ask early enough to roll through a green instead of braking for the line first
                    float admit = Mathf.Max(7f, speed * speed / (2 * 3.8f) + 4f);
                    if (net.RequestJunction(junction.node, this, !red && clear && toLine < admit, junction.from, junction.next)) held = junction.node;
                    else
                    {
                        yielding = true;
                        waitReason = " " + junction.node + ">" + junction.next + (red ? " red" : !clear ? " exit" : " queue");
                        // (on the tour: the car in the way out, or crossing in front, steps aside after a moment)
                        if (tour && !red && !blocked)
                        {
                            tourHeld = true;
                            if ((tourWait += dt) > 1f)
                            {
                                tourWait = 0;
                                var other = !clear ? net.ExitBlocker(junction.node, junction.next, halfLength, halfWidth) : net.JunctionHolder(junction.node);
                                if (other) SidTourTraffic.StepAside(other);
                            }
                        }
                        v = Mathf.Min(v, Mathf.Sqrt(2 * 3.8f * Mathf.Max(0, toLine - .35f)));
                    }
                }
            }
            if (!tourHeld) tourWait = 0;
            float throttle = Mathf.Clamp((v - speed) * 0.9f, -1f, 1f);
            bool hold = v <= 0.01f && speed < 1.5f;

            bool person = blocked && car.ObstacleName != null && car.ObstacleName.StartsWith("person ");
            if (yielding || person) waitedFor = 0;
            if (occupied && remaining < 14 && waitedFor > 2 && Time.time >= replanAt)
            {
                replanAt = Time.time + 4;
                if (!SidVehiclePlacement.TryPose(car.transform, car.Footprint, bayPos, bayYaw, out _, out _) &&
                    Plan(car, requestedStop, out _))
                {
                    car.HoldStill(); car.AutoControl(0, 0, true);
                    stuckFor = waitedFor = 0; attempts = 0; bestRemaining = total;
                    return;
                }
            }
            if (!yielding && !person && Mathf.Abs(speed) < .3f && remaining > 1 &&
                (waitedFor > (solid ? 2f : 5f) || stuckFor > 4f) && attempts < 2 && Time.time >= retryAt)
            {
                retryAt = Time.time + 1;
                if (!car.ObstacleBehind(2.5f))
                {
                    attempts++; backing = true; backStart = car.transform.position;
                    backUntil = Time.time + 2.3f; backSteer = Mathf.Clamp(-steerIn, -.8f, .8f);
                    BackUp(); return;
                }
            }
            // Only an unattended summon may be repositioned after recovery fails.
            if (!occupied && !yielding && blocked && speed < .4f && hops < 4 && remaining > 8f && waitedFor > 8f)
            {
                hops++;
                if (HopOut(s0)) { waitedFor = 0; stuckFor = 0; return; }
            }
            car.AutoControl(throttle, steerIn, hold);
            Debug = "seg " + seg + "/" + (path.Count - 2) + " rem " + remaining.ToString("F1") + " off " + bestD.ToString("F1") + " v " + speed.ToString("F1") + "->" + v.ToString("F1") + " steer " + steerIn.ToString("F2") + " alpha " + (alpha * Mathf.Rad2Deg).ToString("F0") + (blocked ? " BLOCKED by " + car.ObstacleName : "") + waitReason + " pos " + pos.ToString("F1");

            // progress, for the stuck test
            if (advanced || yielding || person || (blocked && !solid && !occupied)) stuckFor = 0;
            else stuckFor += dt;
            if (stuckFor > StuckAfter)
            {
                if (occupied && !localParking) { Recover(); return; }
                Stop("blocked", occupied ? "The road is blocked. Take the wheel or choose a new destination." : "Your car got blocked on the way and stopped near " + SidMapMarkers.WhereIs(car.transform.position) + ". Walk over to it, or call it again.");
                return;
            }
            // arrived
            if (remaining < 0.9f || (seg >= path.Count - 2 && bestU > 0.97f && remaining < 2f) || (remaining < 3f && stuckFor > 2f && speed < 0.2f))
            {
                if ((pos - Flat(bayPos)).sqrMagnitude < 9 && (speed < 1.2f || remaining < 0.4f)) { finishing = true; finishT = 0; car.AutoControl(0, 0, true); }
            }
            if (Time.time >= saveAt) { saveAt = Time.time + 1f; Remember(); }
        }

        /// <summary>Set the car down on the lane of its route, a few metres on, where it fits (TryPose: on asphalt, clear of cars,
        /// people and solids), facing along the route.</summary>
        bool HopOut(float s0)
        {
            var shape = car.Footprint;
            float end = Mathf.Min(total - 2f, s0 + 45f);
            for (float s = s0 + 5f; s <= end; s += 2.5f)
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
            var p = Vector3.Lerp(path[i], path[i + 1], l > 0.001f ? Mathf.Clamp01((s - along[i]) / l) : 0);
            float shift = PassOffset(s);
            if (shift != 0 && l > 0.001f) p += Vector3.Cross(Vector3.up, Flat(path[i + 1] - path[i]).normalized) * shift;
            return p;
        }

        /// <summary>Settle into the bay: straighten up in the bay's direction, then hand the car back.</summary>
        void Finish(float dt)
        {
            car.AutoControl(0, 0, true);
            finishT += dt;
            var e = car.transform.eulerAngles;
            car.transform.rotation = Quaternion.Euler(e.x, Mathf.MoveTowardsAngle(e.y, bayYaw, 40f * dt), e.z);
            if (finishT < 0.6f && car.Speed > 0.05f) return;
            Arrived();
        }

        // If the lane is impassable, finish the trip under a short fade. A clear
        // pull-in curve is no longer needed, but the full parking checks still are.
        void Recover()
        {
            recovering = true;
            car.HoldStill(); car.AutoControl(0, 0, true);
            Say("Traffic is blocked. Finishing your trip.", SidUI.Sea, 2);
            StartCoroutine(FinishTrip(tripId));
        }

        System.Collections.IEnumerator FinishTrip(int id)
        {
            var hud = SidHUD.I;
            // The whole route may have been blocked at departure. Show the final
            // leg of assisted travel before fading out, even in that case.
            float start = progress;
            for (float t = 0; t < .65f; t += Time.deltaTime)
            {
                if (!recovering || tripId != id || !car || SidVehicle.Driving != car) yield break;
                progress = Mathf.Lerp(start, .99f, t / .65f);
                yield return null;
            }
            if (!recovering || tripId != id) yield break;
            progress = .99f;
            if (hud) yield return hud.Fade(1, .3f);
            if (recovering && tripId == id && car && SidVehicle.Driving == car)
            {
                if (FindBay(car, requestedStop, null, out var bay, assisted: true))
                {
                    bayPos = bay.pos; bayYaw = bay.yaw;
                    Debug = "Recovered at a clear curb near " + destinationName + " after " + Debug;
                    Parked(bayPos, Quaternion.Euler(0, bayYaw, 0));
                    SidCamera.I?.Snap();
                }
                else if (namedStop) DropOff();
                else Stop("blocked", "There is no safe parking space near that street.");
            }
            if (hud) yield return hud.Fade(0, .35f);
        }

        // A completely full block must not strand the rider. Use only an authored
        // destination here, never an arbitrary mouse hit. The usual placement
        // service parks the empty car, deferring it if every nearby bay is taken.
        void DropOff()
        {
            var vehicle = car;
            var front = walkAfterParking ?? requestedStop;
            var forward = vehicle.transform.forward;
            Stop("arrived", null);
            vehicle.ExitForVisit();
            var spot = SidHousing.SafeSpot(front, forward, front.y);
            spot = SidVehiclePlacement.KeepOutsideCars(SidVehiclePlacement.KeepOutsidePeople(spot));
            SidGame.I.PlaceAt(new SidSpawn { pos = spot, yaw = vehicle.transform.eulerAngles.y });
            SidVehiclePlacement.Place(vehicle.transform, requestedStop, vehicle.transform.eulerAngles.y);
            bayPos = vehicle.transform.position;
            if (vehicle == SidVehicle.Player && SidSave.State != null)
            {
                SidSave.State.carPos = bayPos;
                SidSave.State.carYaw = vehicle.transform.eulerAngles.y;
            }
            Debug = "Dropped off at " + destinationName;
            Say("Arrived at " + destinationName + ". Your car will park nearby.", SidUI.Sea, 3);
        }

        void Arrived()
        {
            car.AutoControl(0, 0, true); car.HoldStill();
            var shape = car.Footprint;
            if (!SidVehiclePlacement.TryPose(car.transform, shape, bayPos, bayYaw, out var parked, out var rotation)
                || !SidVehiclePlacement.ParkingClear(car.transform, shape, parked, rotation))
            {
                if (Plan(car, requestedStop, out _)) { finishing = false; stuckFor = waitedFor = 0; attempts = 0; bestRemaining = total; return; }
                if (occupied && !localParking) { Recover(); return; }
                Stop("blocked", "The parking space was taken. Choose another curb."); return;
            }
            Parked(parked, rotation);
        }

        void Parked(Vector3 parked, Quaternion rotation)
        {
            recovering = false;
            car.transform.SetPositionAndRotation(parked, rotation); Physics.SyncTransforms();
            car.SetAutopilot(false);
            Remember(true);
            var arrivedCar = car;
            Release(); active = false; car = null; Outcome = "arrived";
            if (occupied)
            {
                SidClickMarker.Hide(); occupied = false;
                if (exitOnArrival && SidVehicle.Driving == arrivedCar) arrivedCar.Exit();
                exitOnArrival = false;
                if (walkAfterParking.HasValue && SidPlayer.I && !SidPlayer.I.InVehicle)
                {
                    SidPlayer.I.Click.GoTo(walkAfterParking.Value);
                    Say("Parked nearby. Walking to " + destinationName + ".", SidUI.Sea, 3);
                }
                else if (!SidTutorial.Active) Say("Parked at the kerb.", SidUI.Sea, 2);      // (on the tour Summer says “Here we are!”)
                return;
            }
            // the HUD's banner (SidPhoneScreen) says it; the toast stays for a game without the phone HUD
            if (SidPhoneScreen.I) SidPhoneScreen.CarArrived(Destination);
            else Say(SidPov.Text("Your car has arrived! Click on its door to get in.", "Your car has arrived! Walk up to it and press E to get in."), SidUI.Sea, 5f);
            SidAudio.PlayAt("car_horn", Destination, 0.5f);
        }

        void Remember(bool force = false)
        {
            var s = SidSave.State; if (s == null || !car || car != SidVehicle.Player) return;
            s.carPos = car.transform.position; s.carYaw = car.transform.eulerAngles.y; s.hasCar = true;
        }

        void Stop(string outcome, string why, bool brake = true)
        {
            Release();
            var c = car; bool empty = !occupied;
            if (occupied) SidClickMarker.Hide();
            active = occupied = recovering = false; car = null; finishing = false;
            if (c)
            {
                c.AutoControl(0, 0, true); if (brake) c.HoldStill(); c.SetAutopilot(false);
                if (empty && !SidNetCars.Occupied(c) && SidVehicle.Driving != c && SidVehiclePlacement.RoadAt(c.transform.position))
                    SidVehiclePlacement.Place(c.transform, c.transform.position, c.transform.eulerAngles.y);
                if (c == SidVehicle.Player && SidSave.State != null)
                { SidSave.State.carPos = c.transform.position; SidSave.State.carYaw = c.transform.eulerAngles.y; }
            }
            Outcome = outcome;
            if (why != null && !SidTutorial.Active) Say(why, SidUI.Coral, 5f);      // (on the tour Summer deals with a blocked road herself)
        }

        /// <summary>The adventure ended or a new one began: drop the call.</summary>
        public static void Cancel() { if (I && I.active) I.Stop("cancelled", null); }
    }

    /// <summary>Summer's tour: a traffic car that holds up the new player's ride steps aside.  It shrinks away out of the
    /// traffic (no lane, no junction, no sound) and later comes back on a free lane, far from the player and the tour car
    /// and out of the camera's sight, as a fresh start.  A passer-by standing in front of the car steps back beside it.</summary>
    internal sealed class SidTourTraffic : MonoBehaviour
    {
        static SidTourTraffic I;
        sealed class Away { public SidTrafficCar car; public Vector3 scale; public float since; public bool gone; }
        sealed class Step { public Transform who; public UnityEngine.AI.NavMeshAgent agent; public Vector3 dir; public float left; }
        readonly List<Away> away = new List<Away>();
        readonly List<Step> steps = new List<Step>();
        readonly System.Random rng = new System.Random(64);
        /// <summary>Checks: cars that stepped aside since the game started.</summary>
        internal static int Stepped { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { I = null; Stepped = 0; }

        internal static void StepAside(SidTrafficCar c)
        {
            if (!c || !c.enabled || !c.gameObject.activeInHierarchy || !c.Ambient || !SidTraffic.I) return;
            if (!I) I = new GameObject("Tour traffic").AddComponent<SidTourTraffic>();
            if (I.away.Any(a => a.car == c)) return;
            c.YieldToDriver();
            SidVehiclePlacement.Forget(c.transform);
            I.away.Add(new Away { car = c, scale = c.transform.localScale, since = Time.time });
            Stepped++;
        }

        /// <summary>A passer-by (not a player) in front of the tour car steps back beside it, about a metre clear.</summary>
        internal static void MakeWay(Transform who, Transform car) => SidRoadPeople.MakeWay(who, car, force: true);

        void Update()
        {
            for (int i = steps.Count - 1; i >= 0; i--)
            {
                var st = steps[i];
                if (!st.who || st.left <= 0) { steps.RemoveAt(i); continue; }
                float d = Mathf.Min(st.left, 3.2f * Time.deltaTime); st.left -= d;
                if (st.agent && st.agent.enabled && st.agent.isOnNavMesh) st.agent.Move(st.dir * d);
                else st.who.position += st.dir * d;
            }
            var net = SidTraffic.I;
            for (int i = away.Count - 1; i >= 0; i--)
            {
                var a = away[i];
                if (!a.car) { away.RemoveAt(i); continue; }
                if (!a.gone)
                {
                    float k = Mathf.Clamp01((Time.time - a.since) / .35f);
                    a.car.transform.localScale = a.scale * (1 - Mathf.SmoothStep(0, 1, k));
                    if (k >= 1) { a.gone = true; a.car.gameObject.SetActive(false); }
                    continue;
                }
                if (Time.time - a.since < 6 || !net || !net.BuildGraph() || !FreeLane(net, out var from, out var to, out var t, out var at)) continue;
                a.car.transform.localScale = a.scale;
                a.car.gameObject.SetActive(true);
                a.car.Rejoin(from, to, t, at);
                away.RemoveAt(i);
            }
        }

        /// <summary>A free spot in a lane, as traffic is placed at the start: away from the player, the tour car and the camera.</summary>
        bool FreeLane(SidTraffic net, out string from, out string to, out float t, out Vector3 at)
        {
            from = to = null; t = 0; at = default;
            var edges = SidCozyData.Edges;
            if (edges == null || edges.Count == 0) return false;
            for (int tries = 0; tries < 8; tries++)
            {
                var (a, b) = edges[rng.Next(edges.Count)];
                if (rng.Next(2) == 0) (a, b) = (b, a);
                if (!net.ValidEdge(a, b) || Vector3.Distance(SidCozyData.Nodes[a], SidCozyData.Nodes[b]) < 40) continue;
                float f = .3f + (float)rng.NextDouble() * .4f;
                var p = net.LanePosition(a, b, f);
                var dir = (SidCozyData.Nodes[b] - SidCozyData.Nodes[a]).normalized;
                if (!Clear(p) || !net.SpawnClear(p, dir)) continue;
                from = a; to = b; t = f; at = p;
                return true;
            }
            return false;
        }

        static bool Clear(Vector3 at)
        {
            if (SidVehicle.Driving && (SidVehicle.Driving.transform.position - at).sqrMagnitude < 55 * 55) return false;
            if (SidPlayer.I && (SidPlayer.I.transform.position - at).sqrMagnitude < 45 * 45) return false;
            var cam = SidCamera.I ? SidCamera.I.cam : null;
            if (cam)
            {
                var v = cam.WorldToViewportPoint(at);
                if (v.z > 0 && v.x > -.15f && v.x < 1.15f && v.y > -.15f && v.y < 1.15f) return false;
            }
            return true;
        }
    }
}
