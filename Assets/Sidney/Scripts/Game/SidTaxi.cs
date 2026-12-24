using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>Taxis that really drive: call one at a taxi stand and a yellow cab
    /// comes through town and pulls up at the kerb beside you (it follows along if you wander off
    /// while it's on its way).  Press E to hop in, or just walk away to send it off.  It then
    /// drives you through the streets to your stop and lets you out on the pavement.  Press E
    /// during the ride to hop out early (the driver pulls over first); hold Space to hurry it along.</summary>
    public class SidTaxi : MonoBehaviour
    {
        public static SidTaxi I;
        public GameObject taxiPrefab;
        enum St { None, Dispatching, Coming, Waiting, Riding, Stopping, Leaving }
        St state;
        SidTrafficCar car;
        SidCozyData.Place dest;
        SidInteractable door;
        float timer, nextTry, waitLeash;
        int attempts, redispatches, boardFrame;
        string pickA, pickB; float pickT;                     // the kerbside stop the cab is heading for
        Vector3 dropAt, lastCarPos;
        bool hurrying;
        readonly System.Random rng = new System.Random(System.Environment.TickCount);
        // cabs finished with: they drive on as ordinary traffic and are removed once out of sight
        readonly List<(SidTrafficCar cab, float since)> departing = new List<(SidTrafficCar, float)>();
        // streets ("from>to") a cab got stuck on: routes and new cabs keep off them for a while
        readonly Dictionary<string, float> jammedUntil = new Dictionary<string, float>();
        static readonly Collider[] overlap = new Collider[16];

        const float MaxKerb = 70;              // further than this from a street: no pickup, take the shortcut
        const int DispatchTries = 6;           // ~9 s of looking for a clear spot before giving up politely
        const float StuckAfter = 45;           // seconds without progress (longer than any red light)
        const float ComingLimit = 150;         // a cab this late is replaced by a closer one

        public static bool Busy => I && I.state != St.None && I.state != St.Leaving;
        public static Transform Car => I && I.car && I.state != St.None ? I.car.transform : null;
        public static bool Riding => I && (I.state == St.Riding || I.state == St.Stopping);
        /// <summary>Pulling over so the passenger can hop out early.</summary>
        public static bool Stopping => I && I.state == St.Stopping;
        public static bool Waiting => I && I.state == St.Waiting;
        public static bool TestHurry;                                                        // automated tour: hurry without a key press
        public static bool Coming => I && I.state == St.Coming && I.car;
        /// <summary>Looking for a free cab (a clear street to send one from).</summary>
        public static bool Dispatching => I && I.state == St.Dispatching;
        /// <summary>Cabs replaced or sent home because they couldn't get through (tests read this).</summary>
        public static int Rescues { get; private set; }
        /// <summary>The waiting taxi's door, if the player is anywhere close to the cab.</summary>
        public static SidInteractable DoorNear(Vector3 p)
        {
            if (!I || I.state != St.Waiting || !I.door || !I.car) return null;
            var town = I.car.GetComponent<SidTownCar>();
            if (town && Vector3.Distance(p, town.Door.transform.position) <= 2f
                && Vector3.Dot(p - I.car.transform.position, I.car.transform.right) < 0) return town.Door;
            return Vector3.Distance(Flat(p), Flat(I.car.transform.position)) < 7.5f ? I.door : null;
        }
        /// <summary>"north-east" etc: where the cab is, seen from p.</summary>
        public static string Compass(Vector3 from, Vector3 to) => SidMapMarkers.Heading(SidMapMarkers.Bearing(from, to));
        public static float Eta(Vector3 p) => I && I.car ? Vector3.Distance(Flat(p), Flat(I.car.transform.position)) / 6.5f + 2f : 0;
        public static string RideText => !Riding || I.dest == null ? null
            : I.state == St.Stopping ? "Pulling over to let you out…"
            : "Hop out early  ·  riding to " + I.dest.label + "  ·  hold Space to hurry";

        void Awake() { I = this; }

        // ------------------------------------------------------------ calling
        public static void Request(string placeId) => Request(SidCozyData.Get(placeId));
        /// <summary>A taxi to one of the town's taxi-stand stops.</summary>
        public static void Request(SidCozyData.Place p)
        {
            if (p == null) return;
            if (!I) { SidTravel.Teleport(p); return; }
            I.Call(p);
        }

        void Call(SidCozyData.Place p)
        {
            var pl = SidPlayer.I; var net = SidTraffic.I;
            if (p == null || !pl) return;
            if (Busy) { SidHUD.I?.Toast(Riding ? "You're already on your way." : "Your taxi is already coming — wait by the kerb.", SidUI.Coral, 3); return; }
            if (pl.Aboard) { SidHUD.I?.Toast("Moor your boat first, then call a taxi.", SidUI.Coral, 3); return; }
            if (pl.InVehicle) { SidHUD.I?.Toast("Park your car first, then call a taxi.", SidUI.Coral, 3); return; }
            if (pl.RidingIn) return;
            if (Vector3.Distance(Flat(pl.transform.position), Flat(p.stand)) < 14) { SidHUD.I?.Toast("You're already at " + p.label + "!", SidUI.Sea, 3); return; }
            Retire();                    // a cab still pulling away from the last trip just drives on
            dest = p;
            if (!taxiPrefab || !net || !net.BuildGraph() || !PickupKerb(pl.transform.position)) { SidTravel.Teleport(p); return; }
            state = St.Dispatching; timer = 0; attempts = 0; redispatches = 0;
            SidAudio.Play("phone", 0.4f, true);
            Dispatch();
        }

        /// <summary>The kerbside stop nearest p (on p's side of the street), if there's a street close enough.</summary>
        bool PickupKerb(Vector3 p)
        {
            var net = SidTraffic.I;
            if (!net || !net.Kerb(p, out var a, out var b, out var t, out var dist) || dist > MaxKerb) return false;
            pickA = a; pickB = b; pickT = t;
            return true;
        }

        void Dispatch()
        {
            attempts++;
            PickupKerb(SidPlayer.I.transform.position);             // follow the player while we look
            var cab = SpawnFor(pickA, pickB, pickT);
            if (cab && !Steer(cab, pickA, pickB, pickT, OnPickup))
            {
                Debug.LogWarning("Taxi dispatch: no street route from " + cab.From + " -> " + cab.To + " to " + pickA + " -> " + pickB);
                Despawn(cab); cab = null;
            }
            if (!cab)
            {
                if (attempts >= DispatchTries)
                {
                    state = St.None;
                    SidHUD.I?.Toast("Every taxi is busy just now. Please try calling again in a moment.", SidUI.Coral, 4);
                    return;
                }
                if (attempts == 1) SidHUD.I?.Toast("Finding you a taxi…", SidUI.Gold, 3);
                nextTry = timer + 1.5f;
                return;
            }
            car = cab; car.name = "Your taxi"; car.cruiseOverride = 11.5f;
            state = St.Coming; timer = 0; nextTry = 2;
            var pl = SidPlayer.I.transform.position;
            SidHUD.I?.Toast("Taxi called! It's coming from the " + Compass(pl, car.transform.position) + " — wait by the kerb.", SidUI.Gold, 5);
        }

        /// <summary>A fresh cab a block or two away on a lane heading towards the pickup, out of sight
        /// where possible; failing that, right behind the pickup on its own street.  Spawn() admits only
        /// clear, paved lane positions (no other car, person or solid in the way).</summary>
        SidTrafficCar SpawnFor(string a, string b, float t)
        {
            var net = SidTraffic.I; var pl = SidPlayer.I.transform.position; var cam = Camera.main;
            var jam = Jammed();
            var d = net.DistancesTo(a, b, out _, jam);
            // a stop on a dead-end street is only reached through b (and a U-turn at the end), as RouteTo does
            if (d.Count <= 1) d = net.DistancesTo(a, null, out _, jam);
            var spots = new List<(string u, string v, float f, float score)>();
            foreach (var (x, y) in SidCozyData.Edges)
                foreach (var (u, v) in new[] { (x, y), (y, x) })
                {
                    if (!d.TryGetValue(u, out var du) || !d.TryGetValue(v, out var dv) || dv >= du) continue;   // must lead towards the pickup
                    if (jam != null && jam.Contains(u + ">" + v)) continue;
                    float len = Vector3.Distance(SidCozyData.Nodes[u], SidCozyData.Nodes[v]);
                    foreach (var f in new[] { 0.3f, 0.5f, 0.7f })
                    {
                        var at = net.LanePosition(u, v, f);
                        float road = dv + (1 - f) * len;                 // street distance left to drive
                        if (road > 220 || Vector3.Distance(Flat(at), Flat(pl)) < 28) continue;
                        // a couple of blocks away is ideal: arrives in well under a minute
                        float score = Mathf.Abs(road - 90) + (Visible(cam, at) ? 150 : 0) + (float)rng.NextDouble() * 25;
                        spots.Add((u, v, f, score));
                    }
                }
            {
                // last resort: behind the pickup on its own street (an empty route stops ahead on this edge)
                float len = Vector3.Distance(SidCozyData.Nodes[a], SidCozyData.Nodes[b]);
                foreach (var back in new[] { 30f, 22f })
                    if (t - back / len > 16 / len) spots.Add((a, b, t - back / len, 1000 + back));
            }
            spots.Sort((p, q) => p.score.CompareTo(q.score));
            // best spot of each street first, so one awkward street can't use up every try
            var seen = new HashSet<string>();
            var order = new List<(string u, string v, float f, float score)>();
            foreach (var s in spots) if (seen.Add(s.u + ">" + s.v)) order.Add(s);
            foreach (var s in spots) if (!order.Contains(s)) order.Add(s);
            int tries = 0, busy = 0;
            foreach (var s in order)
            {
                if (tries++ >= 80) break;
                var cab = net.Spawn(taxiPrefab, s.u, s.v, s.f, rng.Next());
                if (cab) { SidTownCar.AttachCab(cab); return cab; }
                var at = net.LanePosition(s.u, s.v, s.f);
                if (!net.SpawnClear(at, (SidCozyData.Nodes[s.v] - SidCozyData.Nodes[s.u]).normalized)) busy++;
            }
            Debug.LogWarning("Taxi dispatch: no clear spot for a cab to " + a + " -> " + b + " t=" + t.ToString("F2") + " (" + spots.Count + " spots, "
                + Mathf.Min(tries, order.Count) + " tried, " + busy + " occupied or off the paving)");
            return null;
        }

        /// <summary>Point a cab at the kerbside stop t along a -> b.  False if no street route leads there.</summary>
        bool Steer(SidTrafficCar cab, string a, string b, float t, System.Action arrived)
        {
            var net = SidTraffic.I;
            // already on that street, with room to slow down before the stop: just pull in ahead
            float ahead = (cab.Speed * cab.Speed / 5.2f + 3) / cab.EdgeLength;
            var route = cab.From == a && cab.To == b && cab.OnStraight && t > cab.EdgeT() + ahead
                ? new List<string>() : net.RouteTo(cab.To, a, b, cab.From, Jammed());
            return route != null && cab.SetRoute(route, t, arrived);
        }

        List<string> Jammed()
        {
            List<string> live = null, old = null;
            foreach (var j in jammedUntil)
                if (j.Value > Time.time) (live ?? (live = new List<string>())).Add(j.Key);
                else (old ?? (old = new List<string>())).Add(j.Key);
            if (old != null) foreach (var k in old) jammedUntil.Remove(k);
            return live;
        }

        /// <summary>The player has moved on while the cab was coming: pick them up where they are now.</summary>
        void FollowPlayer()
        {
            var net = SidTraffic.I;
            if (!car.OnStraight || !net.Kerb(SidPlayer.I.transform.position, out var a, out var b, out var t, out var dist) || dist > MaxKerb) return;
            if (Vector3.Distance(net.LanePosition(a, b, t), net.LanePosition(pickA, pickB, pickT)) < 18) return;
            if (Steer(car, a, b, t, OnPickup)) { pickA = a; pickB = b; pickT = t; }
        }

        /// <summary>The cab is stuck or lost: send a fresh one instead (the old one drives off).</summary>
        void Redispatch()
        {
            nextTry = timer + 5;
            if (++redispatches > 3) { Leave("Sorry — the taxi couldn't get through the traffic. Please call again."); return; }
            Rescues++;
            jammedUntil[car.From + ">" + car.To] = Time.time + 120;
            PickupKerb(SidPlayer.I.transform.position);
            // the pickup's own lane is the blocked one: stop on the far side of the street instead
            if (jammedUntil.ContainsKey(pickA + ">" + pickB)) { (pickA, pickB) = (pickB, pickA); pickT = 1 - pickT; }
            var fresh = SpawnFor(pickA, pickB, pickT);
            if (!fresh) return;
            if (!Steer(fresh, pickA, pickB, pickT, OnPickup)) { Despawn(fresh); return; }
            Debug.Log("Taxi replaced after " + car.NoProgressFor.ToString("F0") + "s without progress: " + car.Describe() + ", blocker " + car.BlockedBy);
            var stuck = car; car = null; RetireCab(stuck);
            car = fresh; car.name = "Your taxi"; car.cruiseOverride = 11.5f;
            timer = 0; nextTry = 2;
        }

        void OnPickup()
        {
            if (state != St.Coming || !car) return;
            state = St.Waiting; timer = 0;
            var g = new GameObject("Taxi door"); g.transform.SetParent(car.transform, false); g.transform.localPosition = new Vector3(1.3f, 0.9f, 0f);
            door = g.AddComponent<SidInteractable>(); door.kind = SidKind.Taxi; door.id = "ride"; door.label = "Taxi to " + dest.label; door.verb = "Hop in"; door.radius = 7.5f;
            // the kerb may be a short walk away: only walking clearly away from it sends the cab off
            float d = SidPlayer.I ? Vector3.Distance(Flat(SidPlayer.I.transform.position), Flat(car.transform.position)) : 0;
            waitLeash = Mathf.Max(16, d + 12);
            SidAudio.PlayAt("car_horn", car.transform.position, 0.5f);
            SidHUD.I?.Toast(SidPov.Text("Your taxi is here! Walk up to it and click the prompt to hop in, or walk away to cancel.", "Your taxi is here! Press E to hop in, or walk away to cancel."), SidUI.Gold, 5);
        }

        // ------------------------------------------------------------ riding
        public static void Board() { if (I && I.state == St.Waiting) I.DoBoard(); }

        void DoBoard()
        {
            var pl = SidPlayer.I; var net = SidTraffic.I;
            if (!pl || !car || pl.InVehicle || pl.RidingIn) return;
            if (door) { Destroy(door.gameObject); door = null; }
            if (!net.Kerb(dest.stand, out var a, out var b, out var t, out _) || !Steer(car, a, b, t, OnDropoff))
            { var p = dest; Leave(null); SidTravel.Teleport(p); return; }
            dropAt = net.LanePosition(a, b, t);
            SidAudio.Play("car_door", 0.6f);
            pl.Ride(car.transform);
            car.Depart();
            car.cruiseOverride = 12.5f;
            state = St.Riding; timer = 0; boardFrame = Time.frameCount; lastCarPos = car.transform.position;
            if (SidCamera.I) { SidCamera.I.target = car.transform; SidCamera.I.distance = Mathf.Max(SidCamera.I.distance, 7.5f); SidCamera.I.yaw = car.transform.eulerAngles.y; SidCamera.I.pitch = 16; }
            SidHUD.I?.Toast("Off to " + dest.label + "! Press E any time to hop out early.", SidUI.Gold, 4);
        }

        /// <summary>Ask the driver to stop: hop out right away if the cab is standing still clear of the
        /// junctions, otherwise once it has pulled over at the kerb.  The trip ends there.</summary>
        public static void HopOut() { if (I && I.state == St.Riding && I.car) I.StopEarly(); }

        void StopEarly()
        {
            SetHurry(false);
            if (car.Parked || (car.Speed < 0.5f && car.OnStraight && ClearOfJunctions(car.transform.position))) { LetOut(false); return; }
            state = St.Stopping; timer = 0;
            car.PullOver(OnPulledOver);
            SidHUD.I?.Toast("Okay! Pulling over to let you out…", SidUI.Gold, 3);
        }

        void OnPulledOver()
        {
            if (state != St.Stopping || !car) return;
            // it stopped right by the destination after all: that's a normal arrival
            LetOut(Vector3.Distance(Flat(car.transform.position), Flat(dropAt)) < 12);
        }

        void OnDropoff()
        {
            if ((state != St.Riding && state != St.Stopping) || !car) return;
            LetOut(true);
        }

        /// <summary>The passenger steps out on the pavement side (or wherever is clear) and gets moving
        /// again; the cab waits a moment, then drives off.</summary>
        void LetOut(bool arrived)
        {
            SetHurry(false);
            var pl = SidPlayer.I; var tr = car.transform;
            var spot = ExitSpot();
            var look = arrived ? dest.look - spot : spot - tr.position; look.y = 0;
            float yaw = look.sqrMagnitude > 0.1f ? Quaternion.LookRotation(look).eulerAngles.y : tr.eulerAngles.y + 90;
            if (pl && pl.RidingIn) pl.LeaveRide(spot, yaw);
            if (SidCamera.I) { SidCamera.I.yaw = yaw; SidCamera.I.distance = Mathf.Min(SidCamera.I.distance, 4.5f); }
            SidAudio.Play("car_door", 0.6f);
            SidHUD.I?.Toast(arrived ? "Welcome to " + dest.label + "! Thanks for riding." : "You hopped out early — trip ended. Thanks for riding!", SidUI.Sea, 4);
            if (car.Parked) { state = St.Leaving; timer = 0; }       // pulls away in a moment
            else Retire();                                           // stopped in traffic: it just carries on
        }

        /// <summary>A clear, walkable spot beside the cab: the kerb side first, then along it, then the far side.</summary>
        Vector3 ExitSpot()
        {
            var tr = car.transform; var pl = SidPlayer.I;
            var cc = pl ? pl.GetComponent<CharacterController>() : null;
            float r = cc ? cc.radius : 0.35f, h = cc ? Mathf.Max(cc.height, 2 * r + 0.4f) : 1.7f;
            foreach (var side in new[] { 1.9f, 2.5f, 3.1f, -2.1f, -2.7f })
                foreach (var along in new[] { 0f, -1.4f, 1.4f, -2.8f, 2.8f })
                {
                    var p = tr.position + tr.right * side + tr.forward * along;
                    if (!Physics.Raycast(p + Vector3.up * 3, Vector3.down, out var hit, 6, SidTraffic.WorldMask, QueryTriggerInteraction.Ignore)
                        || hit.normal.y < 0.7f || Mathf.Abs(hit.point.y - tr.position.y) > 1f) continue;
                    p.y = hit.point.y + 0.05f;
                    if (!Blocked(p, r, h)) return p;
                }
            var spot = tr.position + tr.right * 1.9f;
            if (Physics.Raycast(spot + Vector3.up * 3, Vector3.down, out var ground, 8, SidTraffic.WorldMask, QueryTriggerInteraction.Ignore)) spot.y = ground.point.y + 0.05f;
            return spot;
        }

        bool Blocked(Vector3 p, float r, float h)
        {
            int n = Physics.OverlapCapsuleNonAlloc(p + Vector3.up * (r + 0.3f), p + Vector3.up * (h - r), r, overlap, ~(1 << 4), QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
            {
                var c = overlap[i];
                if (!c || (car && c.transform.IsChildOf(car.transform)) || c.GetComponentInParent<SidPlayer>()) continue;
                return true;
            }
            return false;
        }

        static bool ClearOfJunctions(Vector3 p)
        {
            foreach (var n in SidCozyData.Nodes.Values) if (Vector3.Distance(Flat(p), Flat(n)) < 12) return false;
            return true;
        }

        // ------------------------------------------------------------ ending
        void Leave(string why)
        {
            if (why != null) SidHUD.I?.Toast(why, SidUI.Coral, 3);
            Retire();
        }

        /// <summary>Let the current cab go: it rejoins ordinary traffic and is removed once out of sight.</summary>
        void Retire()
        {
            if (door) { Destroy(door.gameObject); door = null; }
            var cab = car; car = null; state = St.None;
            RetireCab(cab);
        }

        internal void ReleaseToDriver(SidTrafficCar cab)
        {
            departing.RemoveAll(item => item.cab == cab);
            if (cab != car) return;
            SetHurry(false);
            if (SidPlayer.I && SidPlayer.I.RidingIn == car.transform) SidPlayer.I.LeaveRide(ExitSpot(), car.transform.eulerAngles.y + 90);
            if (door) Destroy(door.gameObject);
            door = null; car = null; state = St.None;
        }

        void RetireCab(SidTrafficCar cab)
        {
            if (!cab) return;
            cab.Release(); cab.Depart(); cab.cruiseOverride = -1; cab.name = "Taxi (off duty)";
            departing.Add((cab, Time.time));
        }

        static void Despawn(SidTrafficCar cab)
        {
            if (!cab) return;
            var net = SidTraffic.I; if (net) net.Forget(cab);
            Destroy(cab.gameObject);
        }

        /// <summary>The ride was ended from outside (a teleport, the cab removed): get the player back on their feet.</summary>
        void Abandon()
        {
            SetHurry(false);
            var pl = SidPlayer.I;
            if (pl && pl.RidingIn) pl.LeaveRide(lastCarPos + Vector3.up * 0.1f, pl.transform.eulerAngles.y);
            if (SidCamera.I && pl && SidCamera.I.target != pl.transform) SidCamera.I.target = pl.transform;
            Retire();
        }

        /// <summary>Drop everything (quit to menu, a new day, a teleport).</summary>
        public static void Cancel() { if (I) I.Cleanup(); }
        void Cleanup()
        {
            SetHurry(false);
            var pl = SidPlayer.I;
            if (car && pl && pl.RidingIn == car.transform) pl.LeaveRide(ExitSpot(), car.transform.eulerAngles.y + 90);
            if (door) Destroy(door.gameObject);
            if (car) Despawn(car);
            foreach (var (cab, _) in departing) Despawn(cab);
            departing.Clear();
            car = null; door = null; state = St.None;
        }

        void SetHurry(bool on)
        {
            if (hurrying == on) return;
            hurrying = on; if (Time.timeScale > 0) Time.timeScale = on ? 3f : 1f;
        }

        static Vector3 Flat(Vector3 v) { v.y = 0; return v; }
        static bool Visible(Camera cam, Vector3 p)
        {
            if (!cam) return false;
            var v = cam.WorldToViewportPoint(p + Vector3.up);
            return v.z > 0 && v.z < 160 && v.x > -0.05f && v.x < 1.05f && v.y > -0.05f && v.y < 1.05f;
        }

        void Update()
        {
            TidyDeparted();
            if (state == St.None) return;
            var game = SidGame.I; var pl = SidPlayer.I;
            timer += Time.unscaledDeltaTime;
            if (state == St.Dispatching) { if (timer >= nextTry && pl) Dispatch(); return; }
            if (!car || !pl)
            {
                if (state == St.Riding || state == St.Stopping) Abandon();
                else { SetHurry(false); car = null; state = St.None; }
                return;
            }
            bool play = game && game.Mode == SidGame.GameMode.Play;
            switch (state)
            {
                case St.Coming:
                    if ((car.NoProgressFor > StuckAfter || timer > ComingLimit) && timer >= nextTry) Redispatch();
                    else if (timer >= nextTry) { nextTry = timer + 1.5f; FollowPlayer(); }
                    break;
                case St.Waiting:
                {
                    float d = Vector3.Distance(Flat(pl.transform.position), Flat(car.transform.position));
                    if (pl.InVehicle || (timer > 2f && d > waitLeash)) Leave("Taxi cancelled — it's heading off.");
                    else if (timer > 120f) Leave("The taxi couldn't wait any longer.");
                    break;
                }
                case St.Riding:
                case St.Stopping:
                {
                    if (pl.RidingIn != car.transform) { Abandon(); break; }
                    lastCarPos = car.transform.position;
                    if (state == St.Riding && play)
                    {
                        bool h = Input.GetKey(KeyCode.Space) || TestHurry; Time.timeScale = h ? 3f : 1f; hurrying = h;
                        if (timer > 0.5f && Time.frameCount > boardFrame + 2 && (Input.GetKeyDown(KeyCode.E) || Input.GetKeyDown(KeyCode.F) || SidPov.UsePulse)) { StopEarly(); break; }
                    }
                    if (state == St.Stopping)
                    {
                        // couldn't reach a kerb (blocked in): step out where it stands once it has stopped
                        if (timer > 25f || (car.NoProgressFor > 12 && car.Speed < 0.3f)) LetOut(false);
                    }
                    else if (car.NoProgressFor > StuckAfter) StartCoroutine(Rescue());
                    break;
                }
                case St.Leaving:
                    if (timer > 2.2f) Retire();
                    break;
            }
        }

        /// <summary>Cabs that have dropped off or been sent away disappear once out of sight (or, failing
        /// that, after a few minutes), so repeated calls never pile taxis up in town.</summary>
        void TidyDeparted()
        {
            if (departing.Count == 0) return;
            var cam = Camera.main; var pl = SidPlayer.I;
            for (int i = departing.Count - 1; i >= 0; i--)
            {
                var (cab, since) = departing[i];
                if (!cab) { departing.RemoveAt(i); continue; }
                float age = Time.time - since;
                float far = pl ? Vector3.Distance(pl.transform.position, cab.transform.position) : 999;
                bool hidden = !Visible(cam, cab.transform.position);
                if ((hidden && (far > 60 || age > 40)) || (age > 120 && far > 25) || age > 240)
                { Despawn(cab); departing.RemoveAt(i); }
            }
        }

        /// <summary>The cab got stuck mid-ride: quietly finish the trip with a fade (rare).</summary>
        IEnumerator Rescue()
        {
            var cab = car; var p = dest; var pl = SidPlayer.I;
            car = null; state = St.None; Rescues++;
            SetHurry(false);
            if (cab) Debug.Log("Taxi ride rescued after " + cab.NoProgressFor.ToString("F0") + "s without progress: " + cab.Describe() + ", blocker " + cab.BlockedBy);
            if (SidHUD.I) yield return SidHUD.I.Fade(1, 0.5f);
            if (pl.RidingIn) pl.LeaveRide(p.stand + Vector3.up * 0.1f, p.yaw);
            SidTravel.PlaceAtStand(p);
            if (cab) Despawn(cab);
            if (!SidHUD.I) yield break;
            yield return SidHUD.I.Fade(0, 0.6f);
            SidHUD.I.Toast("The streets were jammed, so your driver found a shortcut. Welcome to " + p.label + "!", SidUI.Sea, 4);
        }
    }
}
