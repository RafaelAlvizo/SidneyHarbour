using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>Taxis that really drive: call one (taxi stand or the phone map) and a yellow cab
    /// comes through town and pulls up at the kerb beside you.  Press E to hop in, or just walk
    /// away to send it off.  It then drives you through the streets to your stop and lets you
    /// out on the pavement.  Hold Space during the ride to hurry it along.</summary>
    public class SidTaxi : MonoBehaviour
    {
        public static SidTaxi I;
        public GameObject taxiPrefab;
        enum St { None, Coming, Waiting, Riding, Leaving }
        St state;
        SidTrafficCar car;
        SidCozyData.Place dest;
        SidInteractable door;
        float timer, moveCheckT; Vector3 moveCheckPos;
        bool hurrying;

        public static bool Busy => I && I.state != St.None && I.state != St.Leaving;
        public static Transform Car => I && I.car && I.state != St.None ? I.car.transform : null;
        public static bool Riding => I && I.state == St.Riding;
        public static bool Waiting => I && I.state == St.Waiting;
        public static bool TestHurry;
        public static bool Coming => I && I.state == St.Coming && I.car;
        /// <summary>The waiting taxi's door, if the player is anywhere close to the cab.</summary>
        public static SidInteractable DoorNear(Vector3 p)
        {
            if (!I || I.state != St.Waiting || !I.door || !I.car) return null;
            return Vector3.Distance(Flat(p), Flat(I.car.transform.position)) < 7.5f ? I.door : null;
        }
        /// <summary>"north-east" etc: where the cab is, seen from p.</summary>
        public static string Compass(Vector3 from, Vector3 to)
        {
            var d = to - from; float a = Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg; if (a < 0) a += 360;
            return new[] { "north", "north-east", "east", "south-east", "south", "south-west", "west", "north-west" }[Mathf.RoundToInt(a / 45f) % 8];
        }
        public static float Eta(Vector3 p) => I && I.car ? Vector3.Distance(Flat(p), Flat(I.car.transform.position)) / 6.5f + 2f : 0;                // automated tour: hurry without a key press
        public static string RideText => Riding && I.dest != null ? "Riding to " + I.dest.label + "  ·  hold Space to hurry" : null;

        void Awake() { I = this; }

        // ------------------------------------------------------------ calling
        public static void Request(string placeId)
        {
            if (!I) { SidTravel.Teleport(placeId); return; }
            I.Call(placeId);
        }

        void Call(string placeId)
        {
            var p = SidCozyData.Get(placeId); var pl = SidPlayer.I; var net = SidTraffic.I;
            if (p == null || !pl) return;
            if (Busy) { SidHUD.I?.Toast(state == St.Riding ? "You're already on your way." : "Your taxi is already coming — wait by the kerb.", SidUI.Coral, 3); return; }
            if (Vector3.Distance(Flat(pl.transform.position), Flat(p.stand)) < 14) { SidHUD.I?.Toast("You're already at " + p.label + "!", SidUI.Sea, 3); return; }
            if (pl.InVehicle) { SidHUD.I?.Toast("Park your car first, then call a taxi.", SidUI.Coral, 3); return; }
            Cleanup();
            dest = p;
            if (!taxiPrefab || !net || !net.BuildGraph() || !net.Kerb(pl.transform.position, out var a, out var b, out var t, out var dist) || dist > 70)
            { SidTravel.Teleport(placeId); return; }
            // start somewhere a few streets away that leads naturally towards the pickup
            var d = net.DistancesTo(a, b, out var towards);
            var rng = new System.Random(System.Environment.TickCount);
            var cands = new List<(string x, string y)>();
            foreach (var (x, y) in SidCozyData.Edges)
                foreach (var (u, v) in new[] { (x, y), (y, x) })
                {
                    if (!d.ContainsKey(u) || !d.ContainsKey(v) || d[v] >= d[u]) continue;
                    if (d[v] < 45 || d[v] > 140) continue;          // a couple of blocks away: arrives in well under a minute
                    if (Vector3.Distance(Flat(pl.transform.position), SidCozyData.Nodes[u]) < 40) continue;
                    cands.Add((u, v));
                }
            if (cands.Count == 0)
                foreach (var (x, y) in SidCozyData.Edges)
                    foreach (var (u, v) in new[] { (x, y), (y, x) })
                        if (d.ContainsKey(u) && d.ContainsKey(v) && d[v] < d[u] && u != a && v != a) cands.Add((u, v));
            if (cands.Count == 0) { SidTravel.Teleport(placeId); return; }
            string sa = null, sb = null;
            int first = rng.Next(cands.Count);
            for (int attempt = 0; attempt < cands.Count; attempt++)
            {
                (sa, sb) = cands[(first + attempt) % cands.Count];
                car = net.Spawn(taxiPrefab, sa, sb, 0.35f, rng.Next());
                if (car) break;
            }
            if (!car) { SidHUD.I?.Toast("The nearby streets are busy. Please try calling again in a moment.", SidUI.Coral, 4); return; }
            car.name = "Your taxi";
            car.cruiseOverride = 9.5f;
            var route = net.RouteTo(sb, a, b);
            if (route == null) { Cleanup(); SidHUD.I?.Toast("No clear taxi route is available just now.", SidUI.Coral, 4); return; }
            car.SetRoute(route, t, OnPickup);
            state = St.Coming; timer = 0; Watch();
            SidAudio.Play("phone", 0.4f, true);
            SidHUD.I?.Toast("Taxi called! It's coming from the " + Compass(pl.transform.position, car.transform.position) + " — wait by the kerb.", SidUI.Gold, 5);
        }

        void OnPickup()
        {
            state = St.Waiting; timer = 0;
            var g = new GameObject("Taxi door"); g.transform.SetParent(car.transform, false); g.transform.localPosition = new Vector3(1.3f, 0.9f, 0f);
            door = g.AddComponent<SidInteractable>(); door.kind = SidKind.Taxi; door.id = "ride"; door.label = "Taxi to " + dest.label; door.verb = "Hop in"; door.radius = 7.5f;
            SidAudio.PlayAt("car_horn", car.transform.position, 0.5f);
            SidHUD.I?.Toast("Your taxi is here! Press E to hop in, or walk away to cancel.", SidUI.Gold, 5);
        }

        // ------------------------------------------------------------ riding
        public static void Board() { if (I && I.state == St.Waiting) I.DoBoard(); }

        void DoBoard()
        {
            var pl = SidPlayer.I; var net = SidTraffic.I;
            if (!pl || !car) return;
            if (door) { Destroy(door.gameObject); door = null; }
            if (!net.Kerb(dest.stand, out var a, out var b, out var t, out _)) { Cleanup(); SidTravel.Teleport(dest.id); return; }
            List<string> route;
            if (car.From == a && car.To == b && t > car.EdgeT() + 0.05f) route = new List<string>();
            else route = net.RouteTo(car.To, a, b);
            if (route == null) { Cleanup(); SidTravel.Teleport(dest.id); return; }
            SidAudio.Play("car_door", 0.6f);
            pl.Ride(car.transform);
            car.SetRoute(route, t, OnDropoff);
            car.Depart();
            car.cruiseOverride = 10.5f;
            state = St.Riding; timer = 0; Watch();
            if (SidCamera.I) { SidCamera.I.target = car.transform; SidCamera.I.distance = Mathf.Max(SidCamera.I.distance, 7.5f); SidCamera.I.yaw = car.transform.eulerAngles.y; SidCamera.I.pitch = 16; }
            if (SidAudio.I) SidAudio.I.forcedTrack = "music_drive";
        }

        void OnDropoff()
        {
            SetHurry(false);
            var pl = SidPlayer.I;
            var tr = car.transform;
            var spot = tr.position + tr.right * 1.9f;
            if (Physics.Raycast(spot + Vector3.up * 3, Vector3.down, out var hit, 8, ~((1 << 2) | (1 << 4)), QueryTriggerInteraction.Ignore)) spot.y = hit.point.y + 0.05f;
            var look = dest.look - spot; look.y = 0;
            float yaw = look.sqrMagnitude > 0.1f ? Quaternion.LookRotation(look).eulerAngles.y : tr.eulerAngles.y + 90;
            pl.LeaveRide(spot, yaw);
            if (SidCamera.I) { SidCamera.I.yaw = yaw; SidCamera.I.distance = Mathf.Min(SidCamera.I.distance, 4.5f); }
            if (SidAudio.I) SidAudio.I.forcedTrack = null;
            SidAudio.Play("car_door", 0.6f);
            SidHUD.I?.Toast("Welcome to " + dest.label + "! Thanks for riding.", SidUI.Sea, 4);
            state = St.Leaving; timer = 0;
            StartCoroutine(PullAway(2.2f));
        }

        IEnumerator PullAway(float after)
        {
            yield return new WaitForSeconds(after);
            if (car) { car.Release(); car.Depart(); car.cruiseOverride = -1; }
        }

        void Leave(string why)
        {
            if (door) { Destroy(door.gameObject); door = null; }
            if (why != null) SidHUD.I?.Toast(why, SidUI.Coral, 3);
            state = St.Leaving; timer = 0;
            if (car) { car.Release(); car.Depart(); car.cruiseOverride = -1; }
        }

        /// <summary>Drop everything (quit to menu, a new day, a teleport).</summary>
        public static void Cancel() { if (I) I.Cleanup(); }
        void Cleanup()
        {
            SetHurry(false);
            if (state == St.Riding && SidPlayer.I && SidPlayer.I.RidingIn) SidPlayer.I.LeaveRide(car ? car.transform.position + car.transform.right * 1.9f : SidPlayer.I.transform.position, 0);
            if (door) Destroy(door.gameObject);
            if (car) Destroy(car.gameObject);
            car = null; door = null; state = St.None;
            if (SidAudio.I && SidAudio.I.forcedTrack == "music_drive") SidAudio.I.forcedTrack = null;
        }

        void SetHurry(bool on)
        {
            if (hurrying == on) return;
            hurrying = on; if (Time.timeScale > 0) Time.timeScale = on ? 3f : 1f;
        }

        void Watch() { moveCheckT = 0; moveCheckPos = car ? car.transform.position : Vector3.zero; }
        static Vector3 Flat(Vector3 v) { v.y = 0; return v; }

        void Update()
        {
            if (state == St.None) return;
            if (!car) { SetHurry(false); state = St.None; return; }
            var game = SidGame.I; var pl = SidPlayer.I;
            timer += Time.unscaledDeltaTime;
            bool play = game && game.Mode == SidGame.GameMode.Play;
            switch (state)
            {
                case St.Coming:
                case St.Riding:
                {
                    if (state == St.Riding && play) { bool h = Input.GetKey(KeyCode.Space) || TestHurry; Time.timeScale = h ? 3f : 1f; hurrying = h; }
                    // a cab that hasn't got anywhere for a while (blocked, lost): skip ahead
                    moveCheckT += Time.deltaTime;
                    if (moveCheckT > 90f)
                    {
                        bool stuck = Vector3.Distance(car.transform.position, moveCheckPos) < 4f;
                        Watch();
                        if (stuck) StartCoroutine(Rescue());
                    }
                    break;
                }
                case St.Waiting:
                {
                    float d = Vector3.Distance(Flat(pl.transform.position), Flat(car.transform.position));
                    if (timer > 2f && d > 14f) Leave("Taxi cancelled — it's heading off.");
                    else if (timer > 80f) Leave("The taxi couldn't wait any longer.");
                    break;
                }
                case St.Leaving:
                {
                    float d = Vector3.Distance(pl.transform.position, car.transform.position);
                    if (timer > 45f || (timer > 4f && d > 80f)) { Destroy(car.gameObject); car = null; state = St.None; }
                    break;
                }
            }
        }

        /// <summary>The cab got stuck: quietly finish the trip with a fade (rare).</summary>
        IEnumerator Rescue()
        {
            var st = state; var pl = SidPlayer.I;
            if (st == St.Coming)
            {
                // pop a fresh cab just behind the pickup spot instead
                var net = SidTraffic.I;
                if (net.Kerb(pl.transform.position, out var a, out var b, out var t, out _))
                {
                    float len = Vector3.Distance(SidCozyData.Nodes[a], SidCozyData.Nodes[b]);
                    var replacement = net.Spawn(taxiPrefab, a, b, Mathf.Max(0.02f, t - 22f / len), Random.Range(0, 99999));
                    if (!replacement) { Watch(); yield break; }
                    Destroy(car.gameObject); car = replacement;
                    car.name = "Your taxi"; car.cruiseOverride = 9.5f;
                    car.SetRoute(new List<string>(), t, OnPickup);
                    Watch();
                }
                yield break;
            }
            SetHurry(false);
            state = St.None;
            yield return SidHUD.I.Fade(1, 0.5f);
            var p = dest;
            pl.LeaveRide(p.stand + Vector3.up * 0.1f, p.yaw);
            SidTravel.PlaceAtStand(p);
            if (car) Destroy(car.gameObject); car = null;
            if (SidAudio.I) SidAudio.I.forcedTrack = null;
            yield return SidHUD.I.Fade(0, 0.6f);
            SidHUD.I.Toast("Welcome to " + p.label + "!", SidUI.Sea, 3);
        }
    }
}
