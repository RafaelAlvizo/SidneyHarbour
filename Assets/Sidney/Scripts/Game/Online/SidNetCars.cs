using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>Shared cars online (the state is SidNetPlayer's, SidNetPlayerCar.cs).  On every machine: a copy of each
    /// friend's car stands in this town; every car goes where its driver puts it (the driver's machine drives it, the
    /// others follow, lights included: SidVehicle.LightBits travels with the pose); our own seat is taken and given up as the host decides; the door prompts say whether we may
    /// drive; the car we drive bumps friends on foot through the host.  On the host it also tidies the seats.  Nothing here runs outside an online session.</summary>
    [DefaultExecutionOrder(-40)]          // before the cars (order 0) read where to go
    public class SidNetCars : MonoBehaviour
    {
        static SidNetCars I;
        static readonly Dictionary<ulong, SidVehicle> copies = new Dictionary<ulong, SidVehicle>();
        static bool asking, leaving, wasOnline; static float askedAt, leftAt, tidyTimer;
        static string ownLabel;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (I) return;
            var go = new GameObject("Sidney net cars"); DontDestroyOnLoad(go);
            I = go.AddComponent<SidNetCars>();
        }
        void OnDestroy() { if (I == this) I = null; }

        // ------------------------------------------------------------ queries
        static bool Online => SidOnline.InSession && SidNetPlayer.Local && SidGame.I && SidGame.I.Started;

        /// <summary>The Netcode client whose car this is (a friend's copy, or ours).</summary>
        public static ulong OwnerOf(SidVehicle v) => v && v.Town ? v.Town.Id : v && v.Remote ? v.NetOwner : SidOnline.Net ? SidOnline.Net.LocalClientId : 0;

        /// <summary>Client <paramref name="owner"/>'s car as this town shows it (null when they have none here).</summary>
        public static SidVehicle VehicleOf(ulong owner)
        {
            var town = SidTownCar.Find(owner);
            if (town) return town.Vehicle;
            var net = SidOnline.Net;
            if (net && owner == net.LocalClientId) return SidVehicle.Available ? SidVehicle.Player : null;
            return copies.TryGetValue(owner, out var v) && v ? v : null;
        }

        /// <summary>Friends' cars standing in this town (traffic keeps clear of them like of our own).</summary>
        public static readonly List<SidVehicle> Copies = new List<SidVehicle>();

        /// <summary>Someone online has a seat in this car.</summary>
        public static bool Occupied(SidVehicle v)
        {
            if (!v || !SidOnline.InSession) return false;
            ulong owner = OwnerOf(v);
            return SidNetPlayer.All.Any(p => p && p.IsSpawned && p.InSeat && p.SeatInfo.car == owner);
        }

        public static SidNetPlayer DriverOf(ulong owner) =>
            SidNetPlayer.All.FirstOrDefault(p => p && p.IsSpawned && p.InSeat && p.SeatInfo.car == owner && p.SeatInfo.seat == 0);

        /// <summary>Where a player's avatar sits, if the host gave them a seat in a car this town shows.</summary>
        public static Transform SeatFor(SidNetPlayer p)
        {
            if (!p || !p.InSeat) return null;
            var v = VehicleOf(p.SeatInfo.car);
            return v && v.gameObject.activeInHierarchy ? v.Seat(p.SeatInfo.seat) : null;
        }

        // ------------------------------------------------------------ our own seat
        /// <summary>E at a car door online: ask the host for the driver's seat (or a passenger seat).</summary>
        public static void Request(SidVehicle v, bool drive)
        {
            var me = SidNetPlayer.Local;
            if (!me || !v || asking || leaving || Time.frameCount <= SidVehicle.ExitFrame + 2) return;
            if (v.Remote && !v.gameObject.activeInHierarchy) return;
            asking = true; askedAt = Time.unscaledTime;
            me.RequestSeat(OwnerOf(v), drive);
        }

        /// <summary>We got out (or were moved out) of <paramref name="v"/>: give the seat back.</summary>
        public static void Left(SidVehicle v, bool townVisit = false)
        {
            var me = SidNetPlayer.Local;
            if (!SidOnline.InSession || !me || !me.InSeat) return;
            me.LeaveSeat(v, townVisit); leaving = true; leftAt = Time.unscaledTime;
        }

        /// <summary>The host's reply (SidNetPlayer.SeatAnswerRpc): the seat itself arrives in our seat variable.</summary>
        internal static void Answered(SidNetPlayer.Answer answer, int at, ulong carOwner)
        {
            if (answer != SidNetPlayer.Answer.Revoked) asking = false;
            var owner = SidNetPlayer.ById(carOwner);
            bool ours = SidOnline.Net && carOwner == SidOnline.Net.LocalClientId;
            string whose = (carOwner & SidTownCar.TownBit) != 0 ? "the town" : ours ? "your" : (owner ? owner.PlayerName : "Your friend") + "'s";
            var driver = DriverOf(carOwner);
            switch (answer)
            {
                case SidNetPlayer.Answer.NotAllowed: Toast((owner ? owner.PlayerName : "The owner") + " owns this car. You’re riding along as a passenger.", SidUI.Sea); break;
                case SidNetPlayer.Answer.DriverTaken: Toast((driver ? driver.PlayerName : "Someone") + " is driving " + whose + " car: you're riding along.", SidUI.Sea); break;
                case SidNetPlayer.Answer.NoDriver: Toast("Wait for a driver before joining this car.", SidUI.Sea); break;
                case SidNetPlayer.Answer.Full: Toast("Every seat in " + whose + " car is taken.", SidUI.Coral); break;
                case SidNetPlayer.Answer.NoCar: Toast("That car isn't here any more.", SidUI.Coral); break;
                case SidNetPlayer.Answer.TooFar: Toast("Walk up to the car to get in.", SidUI.Coral); break;
                case SidNetPlayer.Answer.Revoked:
                    Toast(at >= 0 ? "You’re in the passenger seat." : "You’ve stepped out of the car.", SidUI.Coral, 5);
                    break;
            }
        }
        static void Toast(string text, Color c, float seconds = 4) => SidHUD.I?.Toast(text, c, seconds);

        // ------------------------------------------------------------ bumping friends on foot
        static readonly Dictionary<ulong, float> tumbledAt = new Dictionary<ulong, float>(), shovedAt = new Dictionary<ulong, float>(), touchedAt = new Dictionary<ulong, float>();
        /// <summary>Faster than this a car knocks a friend over; slower it shoves them along (as SidVehicle does with the townsfolk).</summary>
        public const float TumbleSpeed = 1.2f;

        /// <summary>The car we drive ran into <paramref name="who"/> on foot: ask the host to knock them over (or, slowly,
        /// shove them along); their own game moves them.  True for a proper bump (the caller squashes the car and bonks).</summary>
        public static bool Bump(SidNetPlayer who, SidVehicle car, Vector3 push, float speed)
        {
            var me = SidNetPlayer.Local;
            if (!me || !who || !car || SidVehicle.Driving != car || !who.OnFoot) return false;
            ulong id = who.OwnerClientId; float now = Time.unscaledTime;
            // still pushing them (touching a moment ago): the car picks up speed in the gap each shove opens, which is
            // no new hit
            bool pushing = touchedAt.TryGetValue(id, out var touched) && now - touched < 2f;
            touchedAt[id] = now;
            bool tumble = speed > TumbleSpeed && !pushing && !who.Current.Has(SidNetPlayer.Tumbled) && (!tumbledAt.TryGetValue(id, out var t) || now - t > 3.2f);
            if (tumble) tumbledAt[id] = now;
            else if (shovedAt.TryGetValue(id, out var s) && now - s < 0.35f) return false;
            shovedAt[id] = now;
            me.BumpPlayer(id, push, tumble);
            return tumble;
        }

        // ------------------------------------------------------------ every frame
        void Update()
        {
            if (!Online) { if (wasOnline) GoOffline(); return; }
            wasOnline = true;
            SyncCopies();
            if (SidOnline.IsHost && (tidyTimer -= Time.unscaledDeltaTime) <= 0) { tidyTimer = 0.25f; SidNetPlayer.ServerTidySeats(); }
            var net = SidOnline.Net;
            FollowDriver(net.LocalClientId, SidVehicle.Player, true);
            foreach (var pair in copies) FollowDriver(pair.Key, pair.Value, false);
            SidTownCar.FollowDrivers();
            SyncMySeat();
            Doors(net.LocalClientId, SidVehicle.Player, ownLabel ?? (ownLabel = SidVehicle.Player && SidVehicle.Player.door ? SidVehicle.Player.door.label : "Your car"));
            foreach (var pair in copies) { var o = SidNetPlayer.ById(pair.Key); Doors(pair.Key, pair.Value, (o ? o.PlayerName : "Friend") + "'s car"); }
        }

        /// <summary>A copy of every friend's car (made from our own: everyone drives the same road-trip car), and
        /// copies of cars that went away removed.</summary>
        static void SyncCopies()
        {
            var source = SidVehicle.Player;
            foreach (var p in SidNetPlayer.All)
            {
                if (!p || !p.IsSpawned || p.IsOwner || !p.HasCar) continue;
                if (copies.TryGetValue(p.OwnerClientId, out var v) && v) continue;
                if (!source) continue;
                copies[p.OwnerClientId] = v = Copy(source, p);
                Copies.RemoveAll(c => !c); Copies.Add(v);
                SidOnline.Log("car copy for client " + p.OwnerClientId + " (" + p.PlayerName + ")");
            }
            foreach (var id in copies.Keys.ToList())
            {
                var p = SidNetPlayer.ById(id);
                if (!(p && p.HasCar && copies[id])) Drop(id);
            }
        }

        static SidVehicle Copy(SidVehicle source, SidNetPlayer owner)
        {
            var holder = new GameObject("Car staging"); holder.SetActive(false);
            var go = Instantiate(source.gameObject, holder.transform, false);
            // nobody rides in the copy yet: avatars seated in the original must not come along
            foreach (Transform t in go.transform)
                if (t.name.StartsWith("Seat ")) for (int i = t.childCount - 1; i >= 0; i--) DestroyImmediate(t.GetChild(i).gameObject);
            var v = go.GetComponent<SidVehicle>();
            v.MakeRemote(owner.OwnerClientId);
            if (v.door) v.door.enabled = true;
            go.name = owner.PlayerName + "'s car";
            go.transform.SetParent(source.transform.parent, false);
            go.transform.SetPositionAndRotation(owner.Car.pos, owner.Car.rot);
            go.SetActive(true);
            Destroy(holder);
            return v;
        }

        static void Drop(ulong id)
        {
            copies.TryGetValue(id, out var v); copies.Remove(id);
            Copies.RemoveAll(c => !c || c == v);
            if (!v) return;
            if (SidVehicle.Inside == v) v.Eject();                         // the car went away from under us
            foreach (var p in SidNetPlayer.All) if (p && p.Avatar && p.Avatar.transform.IsChildOf(v.transform)) p.LeaveCarSeat();
            SidOnline.Log("car copy for client " + id + " removed");
            Destroy(v.gameObject);
        }

        /// <summary>The session ended: friends' cars go, our own car is ours alone again.</summary>
        static void GoOffline()
        {
            wasOnline = false; asking = leaving = false;
            tumbledAt.Clear(); shovedAt.Clear(); touchedAt.Clear();
            var inside = SidVehicle.Inside;
            if (inside && (inside.Remote || SidVehicle.Riding == inside)) inside.Eject();     // still driving our own car: carry on
            foreach (var id in copies.Keys.ToList()) Drop(id);
            var own = SidVehicle.Player;
            if (own)
            {
                own.StopFollowing();
                if (own.door && ownLabel != null) { own.door.verb = "Drive"; own.door.label = ownLabel; }
            }
        }

        /// <summary>A car goes where its driver puts it.  Driven here: our machine simulates it.  Driven elsewhere:
        /// follow the driver's pose.  Parked: our own car stays put, a friend's stands where their machine says.</summary>
        static void FollowDriver(ulong owner, SidVehicle v, bool own)
        {
            if (!v) return;
            if (SidVehicle.Driving == v) { v.StopFollowing(); return; }
            var driver = DriverOf(owner);
            var d = driver ? driver.Drive : default;
            if (driver && !driver.IsOwner && d.on != 0 && d.car == owner)
            {
                v.Follow(true, d.pos, d.rot, d.speed, d.steer, true, d.lights);
                if (own && SidSave.State != null) { SidSave.State.carPos = v.transform.position; SidSave.State.carYaw = v.transform.eulerAngles.y; }
                return;
            }
            if (own) { v.StopFollowing(); return; }
            var p = SidNetPlayer.ById(owner);
            if (p) { var c = p.Car; v.Follow(true, c.pos, c.rot, 0, 0, false, c.lights); }
        }

        /// <summary>Act on our seat variable: board when the host gives us a seat, switch to a passenger seat when the
        /// owner stops letting us drive, step out when the host takes the seat away.</summary>
        static void SyncMySeat()
        {
            var me = SidNetPlayer.Local; var pl = SidPlayer.I;
            if (!pl) return;
            var s = me.SeatInfo;
            if (asking && Time.unscaledTime - askedAt > 5) asking = false;           // no answer: let them try again
            if (leaving)
            {
                if (s.Taken && Time.unscaledTime - leftAt < 5) return;                // the host hasn't freed our old seat yet
                leaving = false;
                if (s.Taken) { me.LeaveSeat(); leaving = true; leftAt = Time.unscaledTime; return; }
            }
            var inside = SidVehicle.Inside;
            if (s.Taken)
            {
                var v = VehicleOf(s.car);
                if (!v) return;                                                       // the host frees seats in cars that went away
                if (inside == v)
                {
                    if (s.seat != 0 && SidVehicle.Driving == v) v.MoveToPassengerSeat(s.seat);
                    return;
                }
                asking = false;
                if (!inside && !pl.RidingIn && !pl.InInterior)
                {
                    if (s.seat == 0) v.Enter(); else v.Board(s.seat);
                    SidOnline.Log((s.seat == 0 ? "driving" : "riding in seat " + s.seat + " of") + " client " + s.car + "'s car");
                }
                if (SidVehicle.Inside != v) { me.LeaveSeat(); leaving = true; leftAt = Time.unscaledTime; }   // couldn't get in after all
                return;
            }
            if (!inside || asking) return;
            // in a car without a seat: our own car, driven since before the session began, claims the driver's seat;
            // anything else means the host took our seat away
            if ((inside == SidVehicle.Player || inside.Town) && SidVehicle.Driving == inside) Request(inside, true);
            else inside.Eject();
        }

        /// <summary>Door prompts: "Drive" when the driver's seat is free and we may drive, otherwise "Ride along".</summary>
        static void Doors(ulong owner, SidVehicle v, string label)
        {
            if (!v || !v.door) return;
            var me = SidNetPlayer.Local;
            var driver = DriverOf(owner);
            int seated = SidNetPlayer.All.Count(p => p && p.IsSpawned && p.InSeat && p.SeatInfo.car == owner);
            bool full = seated >= v.SeatCount;
            string shown = driver && driver != me ? label + " · " + driver.PlayerName + " is driving" : label;
            v.door.verb = full ? "No free seat" : driver ? "Ride along" : "Drive";
            v.door.label = shown;
            if (v.PassengerDoor) { v.PassengerDoor.verb = full ? "No free seat" : "Ride along"; v.PassengerDoor.label = shown; }
        }
    }
}
