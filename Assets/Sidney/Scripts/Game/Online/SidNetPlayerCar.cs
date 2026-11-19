using System.Collections.Generic;
using System.Linq;
using System.Text;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>SidNetPlayer's car: every player's own car, who sits where, and who may drive.
    /// Each player publishes their car (where it stands, its car security setting and the ids it lets drive) and, while
    /// they drive any car, that car's pose.  Seats belong to the host: a player asks for one, the host checks the seat is
    /// free and the driver's seat against the owner's setting, and writes the answer into the asker's own seat variable.
    /// Everyone reads the seat variables to know who drives (whose pose a car follows) and to seat the avatars.</summary>
    public partial class SidNetPlayer
    {
        public struct CarState : INetworkSerializeByMemcpy { public Vector3 pos; public Quaternion rot; public byte has, access, lights; }
        public struct DriveState : INetworkSerializeByMemcpy { public Vector3 pos; public Quaternion rot; public float speed, steer; public ulong car; public byte on, lights; }
        public struct SeatState : INetworkSerializeByMemcpy { public ulong car; public int seat; public bool Taken => seat >= 0; }
        public const int NoSeat = -1;
        /// <summary>The host's reply to a seat request (or its note that a seat changed).</summary>
        public enum Answer : byte { Driver, Passenger, NotAllowed, DriverTaken, Full, NoCar, TooFar, Already, Revoked }

        readonly NetworkVariable<FixedString64Bytes> playerKey = new NetworkVariable<FixedString64Bytes>(default, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);
        readonly NetworkVariable<CarState> car = new NetworkVariable<CarState>(default, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);
        readonly NetworkVariable<FixedString512Bytes> allowed = new NetworkVariable<FixedString512Bytes>(default, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);
        readonly NetworkVariable<DriveState> drive = new NetworkVariable<DriveState>(default, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);
        readonly NetworkVariable<SeatState> seat = new NetworkVariable<SeatState>(new SeatState { seat = NoSeat }, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

        /// <summary>The player's id (SidSettings.PlayerId): what friends lists and allowed drivers remember.</summary>
        public string Key => playerKey.Value.ToString();
        public CarState Car => car.Value;
        public bool HasCar => car.Value.has != 0;
        public SidCarAccess CarAccess => (SidCarAccess)car.Value.access;
        public DriveState Drive => drive.Value;
        public SeatState SeatInfo => seat.Value;
        public bool InSeat => seat.Value.Taken;

        public static SidNetPlayer ById(ulong client) => All.FirstOrDefault(p => p && p.IsSpawned && p.OwnerClientId == client);

        // ------------------------------------------------------------ owner: publish our car
        float allowedTimer; DriveState lastDrive;

        void PublishCar(bool active)
        {
            var s = SidSave.State;
            var mine = SidVehicle.Player;
            bool has = active && s != null && SidVehicle.Available;
            var c = car.Value;
            var next = new CarState { has = (byte)(has ? 1 : 0), access = (byte)(s != null ? s.carAccess : SidCarAccess.OwnerOnly) };
            if (has) { next.pos = mine.transform.position; next.rot = mine.transform.rotation; next.lights = mine.LightBits; }     // lit while Call car drives it
            // the allowed ids first, so a new setting and its list reach the host in the same message
            allowedTimer -= Time.unscaledDeltaTime;
            if (allowedTimer <= 0 || next.access != c.access)
            {
                allowedTimer = 0.5f;
                var a = AllowedKeys();
                if (!allowed.Value.Equals(a)) allowed.Value = a;
            }
            if (next.has != c.has || next.access != c.access || next.lights != c.lights || (next.pos - c.pos).sqrMagnitude > 0.0004f || Quaternion.Angle(next.rot, c.rot) > 0.5f) car.Value = next;
            // the car we drive, ours or a friend's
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

        /// <summary>Publish a changed car security setting right away (the settings window calls it).</summary>
        public void RefreshCarSecurity() { allowedTimer = 0; }

        /// <summary>Ids allowed to drive under Friends only / Selected players, players in town first (only they can ask,
        /// and the list holds about fifteen).</summary>
        static FixedString512Bytes AllowedKeys()
        {
            var s = SidSave.State; if (s == null) return default;
            // friends: the ones marked in car security, and account friends who are in town now
            IEnumerable<string> ids = s.carAccess == SidCarAccess.Friends ? SidSave.Settings.playerFriends.Select(f => f.id)
                    .Concat(All.Where(p => p && !p.IsOwner && SidFriends.IsFriend(p.AccountId)).Select(p => p.Key)).Distinct()
                : s.carAccess == SidCarAccess.Selected ? s.carDrivers.Select(d => d.id) : Enumerable.Empty<string>();
            var here = new HashSet<string>(All.Where(p => p).Select(p => p.Key));
            var sb = new StringBuilder();
            foreach (var id in ids.Where(id => !string.IsNullOrEmpty(id)).OrderBy(id => here.Contains(id) ? 0 : 1))
            {
                if (Encoding.UTF8.GetByteCount(id) + sb.Length + 1 > FixedString512Bytes.UTF8MaxLengthInBytes) break;
                sb.Append(id).Append(',');
            }
            return new FixedString512Bytes(sb.ToString());
        }

        /// <summary>May <paramref name="who"/> drive <paramref name="owner"/>'s car?  Read from the owner's published
        /// setting: the host decides with it, and doors use it to say "Drive" or "Ride along".</summary>
        public static bool MayDrive(SidNetPlayer owner, SidNetPlayer who)
        {
            if (!owner || !who) return false;
            if (owner == who) return true;
            switch (owner.CarAccess)
            {
                case SidCarAccess.Everyone: return true;
                case SidCarAccess.Friends:
                case SidCarAccess.Selected:
                    var key = who.Key;
                    return !string.IsNullOrEmpty(key) && owner.allowed.Value.ToString().Split(',').Contains(key);
                default: return false;
            }
        }

        // ------------------------------------------------------------ seats (the host decides)
        /// <summary>Ask the host for a seat in <paramref name="carOwner"/>'s car: the driver's seat when we want it and
        /// may have it, otherwise the first free passenger seat.</summary>
        public void RequestSeat(ulong carOwner, bool wantDrive) { if (IsOwner) RequestSeatRpc(carOwner, wantDrive); }
        /// <summary>Tell the host we got out.</summary>
        public void LeaveSeat() { if (IsOwner) LeaveSeatRpc(); }

        [Rpc(SendTo.Server)]
        void RequestSeatRpc(ulong carOwner, bool wantDrive, RpcParams rpc = default)
        {
            if (rpc.Receive.SenderClientId != OwnerClientId) return;
            var owner = ById(carOwner);
            var v = SidNetCars.VehicleOf(carOwner);
            if (!owner || !owner.HasCar || !v) { SeatAnswerRpc(Answer.NoCar, NoSeat, carOwner); return; }
            if (InSeat) { SeatAnswerRpc(Answer.Already, seat.Value.seat, seat.Value.car); return; }
            // a loose check that they stand by the car (it stops requests from across town, not a determined cheat)
            if ((transform.position - v.transform.position).sqrMagnitude > 9f * 9f) { SeatAnswerRpc(Answer.TooFar, NoSeat, carOwner); return; }
            var taken = Taken(carOwner);
            bool may = MayDrive(owner, this);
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
        void LeaveSeatRpc(RpcParams rpc = default)
        {
            if (rpc.Receive.SenderClientId != OwnerClientId || !InSeat) return;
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
        /// held twice goes to the earlier player, and a driver the owner no longer allows moves to a free passenger
        /// seat (or out, when the car is full).</summary>
        internal static void ServerTidySeats()
        {
            foreach (var p in All.ToArray())
            {
                if (!p || !p.IsSpawned || !p.IsServer || !p.InSeat) continue;
                var s = p.seat.Value;
                var owner = ById(s.car);
                var v = SidNetCars.VehicleOf(s.car);
                if (!owner || !owner.HasCar || !v || s.seat >= v.SeatCount
                    || All.Any(o => o && o != p && o.IsSpawned && o.InSeat && o.seat.Value.car == s.car && o.seat.Value.seat == s.seat && o.OwnerClientId < p.OwnerClientId))
                {
                    p.seat.Value = new SeatState { seat = NoSeat };
                    continue;
                }
                if (s.seat == 0 && !MayDrive(owner, p))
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
