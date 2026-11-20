using System.Collections.Generic;
using System.Linq;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>SidNetPlayer's jobs (Jobs update).  Each player publishes their shift (<see cref="JobDuty"/>: the job, the
    /// register a cashier works, the townsfolk waiting in their queue so everyone in the shop sees the same line) and, as a
    /// customer, what they want from another player (<see cref="JobAsk"/>: a ride to a stop, a checkout at a register, a
    /// delivered order).  The host matches rides and deliveries with a free worker (the nearest), tells both, and checks every
    /// finished task before anyone is paid: the passenger sits in the driver's car near the stop, the courier stands by the
    /// customer, the cashier works the register the shopper is queuing at.  Each customer request (client, serial) is paid
    /// once; the worker's game pays its own purse (SidJobs.Award, which also refuses a task it paid before) and the
    /// customer's game finishes the purchase, the ride or the order.</summary>
    public partial class SidNetPlayer
    {
        public struct JobDuty : INetworkSerializeByMemcpy
        {
            public byte job;            // SidJob
            public byte venue;          // cashier: SidJobCashier venue index
            public byte queue;          // cashier: townsfolk waiting in line
            public byte busy;           // taxi / delivery: on a task (no new customer for now)
            public uint seed;           // cashier: this shift's townsfolk (their looks)
            public uint front;          // cashier: the serial of the first one in line
        }
        public struct JobAsk : INetworkSerializeByMemcpy
        {
            public byte kind;           // JobKind
            public byte place;          // ride: SidCozyData place index; checkout: venue index; delivery: pickup index
            public byte count;          // checkout: items in the basket
            public uint serial;         // this request (new for every request)
            public int amount;          // checkout: the basket's total (shown to the cashier)
        }
        public enum JobKind : byte { None = 0, Ride = 1, Checkout = 2, Delivery = 3 }
        public const ulong NoWorker = ulong.MaxValue;

        readonly NetworkVariable<JobDuty> jobDuty = new NetworkVariable<JobDuty>(default, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);
        readonly NetworkVariable<JobAsk> jobAsk = new NetworkVariable<JobAsk>(default, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);
        readonly NetworkVariable<FixedString128Bytes> jobNote = new NetworkVariable<FixedString128Bytes>(default, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);

        public JobDuty Duty => jobDuty.Value;
        public SidJob DutyJob => (SidJob)jobDuty.Value.job;
        public JobAsk Ask => jobAsk.Value;
        /// <summary>The customer's note: the basket's items ("Coffee, Scone") or the ordered item.</summary>
        public string AskNote => jobNote.Value.ToString();
        public static JobKind KindOf(SidJob job) => job == SidJob.Taxi ? JobKind.Ride : job == SidJob.Delivery ? JobKind.Delivery : job == SidJob.Cashier ? JobKind.Checkout : JobKind.None;
        public static SidJob JobOf(JobKind kind) => kind == JobKind.Ride ? SidJob.Taxi : kind == JobKind.Delivery ? SidJob.Delivery : kind == JobKind.Checkout ? SidJob.Cashier : SidJob.None;

        // ------------------------------------------------------------ owner: publish the shift and the request
        void PublishJobs(bool active)
        {
            var d = active ? SidJobs.NetDuty() : default;
            var cd = jobDuty.Value;
            if (d.job != cd.job || d.venue != cd.venue || d.queue != cd.queue || d.busy != cd.busy || d.seed != cd.seed || d.front != cd.front) jobDuty.Value = d;
            var a = active ? SidJobCustomer.NetAsk() : default;
            var ca = jobAsk.Value;
            if (a.kind != ca.kind || a.place != ca.place || a.count != ca.count || a.serial != ca.serial || a.amount != ca.amount)
            {
                var note = Fixed128(active ? SidJobCustomer.NetNote() : "");
                if (!jobNote.Value.Equals(note)) jobNote.Value = note;     // the note first: it arrives with (or before) the request
                jobAsk.Value = a;
            }
        }

        // ------------------------------------------------------------ calls from the job modules (local player)
        /// <summary>Worker: this customer's task is finished; the host checks it and pays.</summary>
        public static void JobDone(JobKind kind, ulong customer, uint serial) { if (Local && Local.IsSpawned) Local.JobDoneRpc((byte)kind, customer, serial); }
        /// <summary>Worker: we can't take this customer after all (the shift ended); the host finds someone else.</summary>
        public static void JobRelease(JobKind kind, ulong customer, uint serial) { if (Local && Local.IsSpawned) Local.JobReleaseRpc((byte)kind, customer, serial); }
        /// <summary>The players working <paramref name="job"/> now (others only).</summary>
        public static IEnumerable<SidNetPlayer> Working(SidJob job) => All.Where(p => p && p.IsSpawned && !p.IsOwner && p.DutyJob == job && p.Current.Has(Active));

        // ------------------------------------------------------------ the host: matching, checking, paying
        struct Assignment { public ulong worker; public uint serial; public JobKind kind; }
        /// <summary>Host: which worker serves which customer's ride or delivery (keyed by the customer's client).</summary>
        static readonly Dictionary<ulong, Assignment> assignments = new Dictionary<ulong, Assignment>();
        /// <summary>Host: requests already paid (client, serial), so none is paid twice.</summary>
        static readonly HashSet<(ulong, uint)> jobsDone = new HashSet<(ulong, uint)>();
        static float jobTimer;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetJobStatics() { assignments.Clear(); jobsDone.Clear(); jobTimer = 0; }

        /// <summary>Host, from its own player's Publish: match waiting rides and deliveries with free workers twice a second.</summary>
        void ServerJobsTick()
        {
            if ((jobTimer -= Time.unscaledDeltaTime) > 0) return;
            jobTimer = 0.5f;
            // let go of assignments whose customer stopped asking or whose worker stopped working
            foreach (var pair in assignments.ToList())
            {
                var c = ById(pair.Key); var a = pair.Value; var w = ById(a.worker);
                bool asking = c && c.jobAsk.Value.kind == (byte)a.kind && c.jobAsk.Value.serial == a.serial;
                bool working = w && w.jobDuty.Value.job == (byte)JobOf(a.kind);
                if (asking && working) continue;
                assignments.Remove(pair.Key);
                if (w && !asking) w.JobCancelRpc((byte)a.kind, pair.Key, a.serial);
                if (c && asking) c.JobAssignedRpc((byte)a.kind, a.serial, NoWorker);
            }
            foreach (var c in All)
            {
                if (!c || !c.IsSpawned) continue;
                var ask = c.jobAsk.Value; var kind = (JobKind)ask.kind;
                if ((kind != JobKind.Ride && kind != JobKind.Delivery) || ask.serial == 0) continue;
                if (assignments.ContainsKey(c.OwnerClientId) || jobsDone.Contains((c.OwnerClientId, ask.serial))) continue;
                var job = JobOf(kind);
                SidNetPlayer best = null; float bestD = float.MaxValue;
                foreach (var w in All)
                {
                    if (!w || !w.IsSpawned || w == c || w.jobDuty.Value.job != (byte)job || w.jobDuty.Value.busy != 0) continue;
                    if (assignments.Values.Any(x => x.worker == w.OwnerClientId)) continue;
                    float d = (w.transform.position - c.transform.position).sqrMagnitude;
                    if (d < bestD) { bestD = d; best = w; }
                }
                if (!best) continue;
                assignments[c.OwnerClientId] = new Assignment { worker = best.OwnerClientId, serial = ask.serial, kind = kind };
                SidOnline.Log("job: " + kind + " " + ask.serial + " for client " + c.OwnerClientId + " goes to client " + best.OwnerClientId);
                best.JobAssignRpc((byte)kind, c.OwnerClientId, ask.serial, ask.place);
                c.JobAssignedRpc((byte)kind, ask.serial, best.OwnerClientId);
            }
        }

        /// <summary>Host: a player left.  Their customer is told to wait for someone else; their worker stops.</summary>
        void JobsDespawned()
        {
            if (!IsServer) return;
            ulong me = OwnerClientId;
            if (assignments.TryGetValue(me, out var mine))
            {
                assignments.Remove(me);
                var w = ById(mine.worker); if (w) w.JobCancelRpc((byte)mine.kind, me, mine.serial);
            }
            foreach (var pair in assignments.Where(p => p.Value.worker == me).ToList())
            {
                assignments.Remove(pair.Key);
                var c = ById(pair.Key); if (c) c.JobAssignedRpc((byte)pair.Value.kind, pair.Value.serial, NoWorker);
            }
        }

        [Rpc(SendTo.Server)]
        void JobReleaseRpc(byte kind, ulong customer, uint serial, RpcParams rpc = default)
        {
            if (rpc.Receive.SenderClientId != OwnerClientId) return;
            if (!assignments.TryGetValue(customer, out var a) || a.worker != OwnerClientId || a.serial != serial) return;
            assignments.Remove(customer);
            var c = ById(customer); if (c) c.JobAssignedRpc(kind, serial, NoWorker);
        }

        [Rpc(SendTo.Server)]
        void JobDoneRpc(byte kind, ulong customer, uint serial, RpcParams rpc = default)
        {
            if (rpc.Receive.SenderClientId != OwnerClientId) return;           // a player's own object is the only one that speaks for them
            var c = ById(customer); var k = (JobKind)kind;
            if (!c || c == this || serial == 0 || jobsDone.Contains((customer, serial))) return;
            var ask = c.jobAsk.Value;
            string why = ask.kind != kind || ask.serial != serial ? "they no longer ask for it" : CheckJob(k, c, ask);
            if (why != null)
            {
                SidOnline.Log("job: " + k + " " + serial + " for client " + customer + " by client " + OwnerClientId + " not accepted: " + why);
                JobRefusedRpc(kind, customer, serial);
                return;
            }
            jobsDone.Add((customer, serial));
            assignments.Remove(customer);
            SidOnline.Log("job: " + k + " " + serial + " for client " + customer + " done by client " + OwnerClientId);
            JobPaidRpc(kind, customer, serial);
            c.JobServedRpc(kind, serial, OwnerClientId);
        }

        /// <summary>Host: is the task really done?  Null when it is, else why not.  The checks are loose (lag), not anti-cheat.</summary>
        string CheckJob(JobKind kind, SidNetPlayer c, JobAsk ask)
        {
            switch (kind)
            {
                case JobKind.Ride:
                {
                    if (!assignments.TryGetValue(c.OwnerClientId, out var a) || a.worker != OwnerClientId) return "not their driver";
                    var mine = seat.Value; var theirs = c.seat.Value;
                    if (!mine.Taken || mine.seat != 0) return "the driver isn't driving";
                    if (!theirs.Taken || theirs.car != mine.car || theirs.seat == 0) return "the passenger isn't in the car";
                    if (!SidCozyData.Load() || ask.place >= SidCozyData.Places.Count) return "no such stop";
                    var at = drive.Value.on != 0 ? drive.Value.pos : transform.position;
                    var stop = SidCozyData.Places[ask.place].stand;
                    if (new Vector2(at.x - stop.x, at.z - stop.z).magnitude > 45f) return "not at the stop yet";
                    return null;
                }
                case JobKind.Delivery:
                {
                    if (!assignments.TryGetValue(c.OwnerClientId, out var a) || a.worker != OwnerClientId) return "not their courier";
                    if ((transform.position - c.transform.position).sqrMagnitude > 8f * 8f) return "too far from the customer";
                    return null;
                }
                case JobKind.Checkout:
                {
                    var d = jobDuty.Value;
                    if (d.job != (byte)SidJob.Cashier || d.venue != ask.place) return "not working that register";
                    if ((transform.position - c.transform.position).sqrMagnitude > 25f * 25f) return "not in the same shop";
                    return null;
                }
            }
            return "unknown job";
        }

        [Rpc(SendTo.Owner)]
        void JobPaidRpc(byte kind, ulong customer, uint serial) => SidJobs.NetPaid((JobKind)kind, customer, serial);

        [Rpc(SendTo.Owner)]
        void JobRefusedRpc(byte kind, ulong customer, uint serial) => SidJobs.NetRefused((JobKind)kind, customer, serial);

        [Rpc(SendTo.Owner)]
        void JobServedRpc(byte kind, uint serial, ulong worker) => SidJobCustomer.Served((JobKind)kind, serial, worker);

        [Rpc(SendTo.Owner)]
        void JobAssignRpc(byte kind, ulong customer, uint serial, byte place) => SidJobs.NetAssigned((JobKind)kind, customer, serial, place);

        [Rpc(SendTo.Owner)]
        void JobAssignedRpc(byte kind, uint serial, ulong worker) => SidJobCustomer.Assigned((JobKind)kind, serial, worker);

        [Rpc(SendTo.Owner)]
        void JobCancelRpc(byte kind, ulong customer, uint serial) => SidJobs.NetCancelled((JobKind)kind, customer, serial);
    }
}
