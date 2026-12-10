using System.Collections.Generic;
using System.Linq;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>The host assigns seats in personal and public vehicles. Each driver publishes the pose
    /// of the car they are driving, while their personal car keeps its own identity.</summary>
    public partial class SidNetPlayer
    {
        public struct CarState : INetworkSerializeByMemcpy { public Vector3 pos; public Quaternion rot; public byte has, lights; }
        public struct DriveState : INetworkSerializeByMemcpy { public Vector3 pos; public Quaternion rot; public float speed, steer; public ulong car; public byte on, lights; }
        public struct SeatState : INetworkSerializeByMemcpy { public ulong car; public int seat; public bool Taken => seat >= 0; }
        public const int NoSeat = -1;
        /// <summary>The host's reply to a seat request (or its note that a seat changed).</summary>
        public enum Answer : byte { Driver, Passenger, NotAllowed, DriverTaken, Full, NoCar, TooFar, Already, Revoked }

        readonly NetworkVariable<FixedString64Bytes> playerKey = new NetworkVariable<FixedString64Bytes>(default, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);
        readonly NetworkVariable<CarState> car = new NetworkVariable<CarState>(default, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);
        readonly NetworkVariable<DriveState> drive = new NetworkVariable<DriveState>(default, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);
        readonly NetworkVariable<SeatState> seat = new NetworkVariable<SeatState>(new SeatState { seat = NoSeat }, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

        /// <summary>The player's id (SidSettings.PlayerId): used by the friends list.</summary>
        public string Key => playerKey.Value.ToString();
        public CarState Car => car.Value;
        public bool HasCar => car.Value.has != 0;
        public DriveState Drive => drive.Value;
        public SeatState SeatInfo => seat.Value;
        public bool InSeat => seat.Value.Taken;

        public static SidNetPlayer ById(ulong client) => All.FirstOrDefault(p => p && p.IsSpawned && p.OwnerClientId == client);

        // ------------------------------------------------------------ owner: publish our car
        DriveState lastDrive;

        void PublishCar(bool active)
        {
            var s = SidSave.State;
            var mine = SidVehicle.Player;
            bool has = active && s != null && SidVehicle.Available;
            var c = car.Value;
            var next = new CarState { has = (byte)(has ? 1 : 0) };
            if (has) { next.pos = mine.transform.position; next.rot = mine.transform.rotation; next.lights = mine.LightBits; }     // lit while Call car drives it
            if (next.has != c.has || next.lights != c.lights || (next.pos - c.pos).sqrMagnitude > 0.0004f || Quaternion.Angle(next.rot, c.rot) > 0.5f) car.Value = next;
            // The occupied vehicle may be a public car.
            var d = SidVehicle.Driving;
            DriveState dn = default;
            if (d && active)
            {
                dn = new DriveState { on = 1, car = SidNetCars.OwnerOf(d), pos = d.transform.position, rot = d.transform.rotation, speed = Q(d.Speed), steer = Mathf.Round(d.Steer), lights = d.LightBits };
                lastDrive = dn;
            }
            // just got out: hold the car where we left it until the host has freed the driver's seat
            else if (lastDrive.on != 0 && seat.Value.seat == 0 && seat.Value.car == lastDrive.car) { dn = lastDrive; dn.speed = 0; dn.lights = 0; }
            else lastDrive = default;
            var dc = drive.Value;
            if (dn.on != dc.on || dn.car != dc.car || dn.speed != dc.speed || dn.steer != dc.steer || dn.lights != dc.lights
                || (dn.pos - dc.pos).sqrMagnitude > 1e-4f || Quaternion.Angle(dn.rot, dc.rot) > 0.2f) drive.Value = dn;
        }

        public static bool MayDrive(SidNetPlayer owner, SidNetPlayer who) => owner && who && owner == who;

        // ------------------------------------------------------------ seats (the host decides)
        /// <summary>Ask the host for a seat in <paramref name="carOwner"/>'s car: the driver's seat when we want it and
        /// may have it, otherwise the first free passenger seat.</summary>
        public void RequestSeat(ulong carOwner, bool wantDrive) { if (IsOwner) RequestSeatRpc(carOwner, wantDrive); }
        /// <summary>Tell the host we got out.</summary>
        public void LeaveSeat(SidVehicle parked = null, bool townVisit = false)
        {
            if (!IsOwner) return;
            bool final = parked && parked.Town && InSeat && seat.Value.seat == 0 && seat.Value.car == parked.Town.Id;
            LeaveSeatRpc(final, townVisit, final ? parked.transform.position : default, final ? parked.transform.eulerAngles.y : 0);
        }

        [Rpc(SendTo.Server)]
        void RequestSeatRpc(ulong carOwner, bool wantDrive, RpcParams rpc = default)
        {
            if (rpc.Receive.SenderClientId != OwnerClientId) return;
            AssignSeat(carOwner, wantDrive);
        }

        // Hailed rides run on the passenger's machine. Publish the cab to the town when its
        // summoner takes the wheel, under an ID that can only belong to that client's taxi.
        internal void TakeHailedCab(ulong id, Vector3 position, float yaw)
        {
            if (IsOwner) TakeHailedCabRpc(id, position, yaw);
        }
        [Rpc(SendTo.Server)]
        void TakeHailedCabRpc(ulong id, Vector3 position, float yaw, RpcParams rpc = default)
        {
            if (rpc.Receive.SenderClientId != OwnerClientId || InSeat || !OnFoot
                || id != SidTownCar.TaxiId(OwnerClientId, (ushort)id) || !FiniteMotion(position)
                || float.IsNaN(yaw) || float.IsInfinity(yaw) || (AcceptedPosition - position).sqrMagnitude > 36
                || !SidVehiclePlacement.Ground(position, out float ground) || Mathf.Abs(position.y - ground) > 1) return;
            if (!SidTownCar.Find(id))
            {
                var cab = Instantiate(SidTownCar.Prefab(-3), position, Quaternion.Euler(0, yaw, 0), SidTraffic.I.transform);
                SidTownCar.Attach(cab, id, -3);
            }
            AssignSeat(id, true);
        }

        void AssignSeat(ulong carOwner, bool wantDrive)
        {
            var owner = ById(carOwner);
            var town = SidTownCar.Find(carOwner);
            var v = town ? town.Vehicle : SidNetCars.VehicleOf(carOwner);
            if (!town && (!owner || !owner.HasCar || !v)) { SeatAnswerRpc(Answer.NoCar, NoSeat, carOwner); return; }
            if (InSeat) { SeatAnswerRpc(Answer.Already, seat.Value.seat, seat.Value.car); return; }
            // Allow for motion between the latest player and traffic updates.
            if ((transform.position - (town ? town.transform : v.transform).position).sqrMagnitude > 9f * 9f) { SeatAnswerRpc(Answer.TooFar, NoSeat, carOwner); return; }
            var taken = Taken(carOwner);
            if (town && (!town.Ready || (!wantDrive && !v))) { SeatAnswerRpc(Answer.NoCar, NoSeat, carOwner); return; }
            if (town && !v) v = town.TakeWheel();
            bool may = town || MayDrive(owner, this);
            int at = NoSeat;
            if (wantDrive && may && !taken.Contains(0)) at = 0;
            else for (int i = 1; i < v.SeatCount; i++) if (!taken.Contains(i)) { at = i; break; }
            if (at == NoSeat) { SeatAnswerRpc(Answer.Full, NoSeat, carOwner); return; }
            seat.Value = new SeatState { car = carOwner, seat = at };
            var answer = at == 0 ? Answer.Driver : !wantDrive ? Answer.Passenger : !may ? Answer.NotAllowed : Answer.DriverTaken;
            SidOnline.Log("seat " + at + " in client " + carOwner + "'s car for client " + OwnerClientId + " (" + answer + ")");
            SeatAnswerRpc(answer, at, carOwner);
        }

        [Rpc(SendTo.Server)]
        void LeaveSeatRpc(bool parked, bool townVisit, Vector3 position, float yaw, RpcParams rpc = default)
        {
            if (rpc.Receive.SenderClientId != OwnerClientId || !InSeat) return;
            var town = SidTownCar.Find(seat.Value.car);
            if (parked && seat.Value.seat == 0 && town && town.Vehicle && !float.IsNaN(yaw) && !float.IsInfinity(yaw)
                && FiniteMotion(position) && ((town.transform.position - position).sqrMagnitude <= 54 * 54 ||
                    townVisit && SidStore.All.Any(store => store && store.outside && (store.outside.position - position).sqrMagnitude <= 45 * 45) &&
                    SidVehiclePlacement.ParkingClear(town.transform, town.Vehicle.Footprint, position, Quaternion.Euler(0, yaw, 0)) &&
                    (SidVehiclePlacement.OnRoad(town.transform, town.Vehicle.Footprint, position, Quaternion.Euler(0, yaw, 0)) ||
                     SidVehiclePlacement.InDriveway(town.transform, town.Vehicle.Footprint, position, Quaternion.Euler(0, yaw, 0)))))
            {
                var v = town.Vehicle;
                v.StopFollowing(); v.HoldStill(); v.transform.SetPositionAndRotation(position, Quaternion.Euler(0, yaw, 0));
            }
            SidOnline.Log("client " + OwnerClientId + " left seat " + seat.Value.seat + " in client " + seat.Value.car + "'s car");
            seat.Value = new SeatState { seat = NoSeat };
        }

        [Rpc(SendTo.Owner)]
        void SeatAnswerRpc(Answer answer, int at, ulong carOwner) => SidNetCars.Answered(answer, at, carOwner);

        static List<int> Taken(ulong carOwner) =>
            All.Where(p => p && p.IsSpawned && p.InSeat && p.seat.Value.car == carOwner).Select(p => p.seat.Value.seat).ToList();

        // ------------------------------------------------------------ cars bumping friends on foot (the host decides)
        /// <summary>Out and about where a car can run into them (not in a car or a building): cars stop for them.</summary>
        public bool OutAndAbout => MotionReady && Current.Has(Active) && !Current.Has(Hidden | Interior) && !InSeat;
        /// <summary>...and on their feet, so a car can knock them over (not sitting down).</summary>
        public bool OnFoot => OutAndAbout && !Current.Has(Seated | GroundSit);
        float tumbledAt = -10, shovedAt = -10;          // host: when a car last knocked this player over / shoved them

        /// <summary>Driver: our car ran into client <paramref name="victim"/> (SidNetCars.Bump).</summary>
        internal void BumpPlayer(ulong victim, Vector3 push, bool tumble) { if (IsOwner) BumpRpc(victim, push, tumble); }

        /// <summary>Only the driver of a car may bump someone, near where the host last put them (a loose check, like
        /// the seat's), and a knock-over at most every few seconds.  Everyone hears it; the friend's own game moves them.</summary>
        [Rpc(SendTo.Server)]
        void BumpRpc(ulong victim, Vector3 push, bool tumble, RpcParams rpc = default)
        {
            if (rpc.Receive.SenderClientId != OwnerClientId || !FiniteMotion(push)) return;
            var who = ById(victim); var d = drive.Value;
            if (!who || who == this || !InSeat || seat.Value.seat != 0 || d.on == 0 || d.car != seat.Value.car || !who.OnFoot) return;
            var gap = who.AcceptedPosition - d.pos; gap.y = 0;
            if (gap.sqrMagnitude > 7f * 7f) return;
            float now = Time.unscaledTime;
            if (tumble && now - who.tumbledAt < 2.5f) tumble = false;
            if (!tumble && now - who.shovedAt < 0.2f) return;
            if (tumble) who.tumbledAt = now;
            who.shovedAt = now;
            push.y = 0; push = Vector3.ClampMagnitude(push, 1.5f);
            if (tumble) SidOnline.Log("client " + OwnerClientId + " bumped client " + victim + " with client " + d.car + "'s car");
            who.KnockedRpc(push, tumble, d.car, OwnerClientId);
        }

        internal bool TrafficImpact(Vector3 push, bool tumble)
        {
            if (!IsServer || !OnFoot) return false;
            float now = Time.unscaledTime;
            if (now - shovedAt < .2f || now - tumbledAt < 2.5f) return false;
            shovedAt = now;
            if (tumble) tumbledAt = now;
            KnockedRpc(push, tumble, ulong.MaxValue, NetworkManager.ServerClientId);
            return tumble;
        }

        [Rpc(SendTo.Everyone)]
        void KnockedRpc(Vector3 push, bool tumble, ulong carOwner, ulong driver)
        {
            // the driver's own car already went bonk
            if (tumble && !(NetworkManager && NetworkManager.LocalClientId == driver))
            {
                var v = SidNetCars.VehicleOf(carOwner);
                if (v) v.Squash(0.6f);
                SidAudio.PlayAt("bonk", IsOwner && SidPlayer.I ? SidPlayer.I.transform.position : transform.position, 0.8f);
            }
            if (IsOwner && SidPlayer.I) SidPlayer.I.Knock(push, tumble);
        }

        /// <summary>Host, a few times a second: keep the seats honest.  Seats in cars that went away are freed, a seat
        /// held twice goes to the earlier player, and any non-owner in a personal driver’s seat moves to a passenger
        /// seat (or out, when the car is full).</summary>
        internal static void ServerTidySeats()
        {
            foreach (var p in All.ToArray())
            {
                if (!p || !p.IsSpawned || !p.IsServer || !p.InSeat) continue;
                var s = p.seat.Value;
                var owner = ById(s.car);
                var v = SidNetCars.VehicleOf(s.car);
                if ((!SidTownCar.Find(s.car) && (!owner || !owner.HasCar)) || !v || s.seat >= v.SeatCount
                    || All.Any(o => o && o != p && o.IsSpawned && o.InSeat && o.seat.Value.car == s.car && o.seat.Value.seat == s.seat && o.OwnerClientId < p.OwnerClientId))
                {
                    p.seat.Value = new SeatState { seat = NoSeat };
                    continue;
                }
                if (s.seat == 0 && !SidTownCar.Find(s.car) && !MayDrive(owner, p))
                {
                    var taken = Taken(s.car); int free = NoSeat;
                    for (int i = 1; i < v.SeatCount; i++) if (!taken.Contains(i)) { free = i; break; }
                    p.seat.Value = free == NoSeat ? new SeatState { seat = NoSeat } : new SeatState { car = s.car, seat = free };
                    SidOnline.Log("client " + p.OwnerClientId + " may no longer drive client " + s.car + "'s car: seat " + free);
                    p.SeatAnswerRpc(Answer.Revoked, free, s.car);
                }
            }
        }
    }
}
