using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>Predict with the existing CharacterController; the host sweeps each movement before publishing
    /// its NetworkTransform. Acknowledgements replay only still-unacknowledged displacement, not stale poses.</summary>
    public partial class SidNetPlayer
    {
        public struct MotionState : INetworkSerializeByMemcpy
        {
            public Vector3 position;
            public Vector3 velocity;
            public double time;
            public uint sequence;
            public byte ready;
            public byte warp;
        }
        readonly NetworkVariable<MotionState> motion = new NetworkVariable<MotionState>();
        struct Pending { public uint sequence; public Vector3 delta; }
        readonly List<Pending> motionPending = new List<Pending>(64);
        readonly List<SidPlayerContacts.Body> motionPeers = new List<SidPlayerContacts.Body>(4);
        readonly List<SidPlayerContacts.Body> predictionObstacle = new List<SidPlayerContacts.Body>(1);
        uint motionSequence, receivedSequence;
        float motionTimer;
        bool motionPublished, motionWarp;
        Vector3 motionSent;
        float motionSentAt;
        CapsuleCollider contactProxy;
        public bool MotionReady => motion.Value.ready != 0;
        public Vector3 AcceptedPosition => motion.Value.position;
        public SidPlayerContacts.Body ContactBody
        {
            get
            {
                var at = motion.Value.position;
                // Predict only the short unobserved part of a peer's last host-accepted motion. This avoids
                // driving into an approaching player's old interpolation position before the acknowledgement.
                var body = SidPlayerContacts.Shape(OwnerClientId, at,
                    MotionReady && Current.Has(Active) && !Current.Has(Hidden) && !InSeat, Current.Has(Seated | GroundSit), Current.seatTop);
                if (!IsServer && NetworkManager && !IsOwner && Local && Local.MotionReady)
                {
                    predictionObstacle.Clear();
                    predictionObstacle.Add(SidPlayerContacts.Shape(Local.OwnerClientId, Local.AcceptedPosition, SidPlayerContacts.LocalSolid));
                    body.feet = SidPlayerContacts.Resolve(body, motion.Value.velocity * Mathf.Clamp((float)(NetworkManager.LocalTime.Time - motion.Value.time), 0, .2f), predictionObstacle, false, out _);
                }
                return body;
            }
        }

        void MotionSpawned()
        {
            contactProxy = SidPlayerContacts.Proxy(transform);
            motion.OnValueChanged += MotionChanged;
            motionPublished = false; motionPending.Clear();
        }
        void MotionDespawned()
        {
            motion.OnValueChanged -= MotionChanged;
            if (contactProxy) { contactProxy.enabled = false; Destroy(contactProxy.gameObject); }
            motionPending.Clear();
        }
        internal void MarkMotionWarp() { if (IsOwner) motionWarp = true; }

        void PublishMotion(bool active)
        {
            if (!active || !IsOwner) return;
            var pl = SidPlayer.I;
            bool warp = !motionPublished || motionWarp || (pl.transform.position - motionSent).sqrMagnitude > 25;
            motionTimer -= Time.unscaledDeltaTime;
            if (!warp && motionTimer > 0) return;
            motionTimer = 1f / 30;
            var position = pl.transform.position;
            var delta = motionPublished ? position - motionSent : Vector3.zero;
            uint seq = ++motionSequence;
            if (warp) motionPending.Clear();
            motionPending.Add(new Pending { sequence = seq, delta = warp ? Vector3.zero : delta });
            float duration = Mathf.Clamp(Time.unscaledTime - motionSentAt, .01f, .25f);
            motionSentAt = Time.unscaledTime;
            motionSent = position; motionPublished = true; motionWarp = false;
            MoveBodyRpc(seq, position, delta, pl.transform.eulerAngles.y, warp, duration);
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        void MoveBodyRpc(uint seq, Vector3 position, Vector3 delta, float yaw, bool warp, float duration, RpcParams rpc = default)
        {
            if (rpc.Receive.SenderClientId != OwnerClientId || seq <= receivedSequence || !FiniteMotion(position) || !FiniteMotion(delta) || float.IsNaN(yaw) || float.IsInfinity(yaw)) return;
            receivedSequence = seq;
            motionPeers.Clear();
            foreach (var p in All) if (p && p != this && p.IsSpawned && p.MotionReady) motionPeers.Add(p.ContactBody);
            bool solid = Current.Has(Active) && !Current.Has(Hidden) && !InSeat;
            var from = MotionReady ? motion.Value.position : position;
            var shape = SidPlayerContacts.Shape(OwnerClientId, from, solid, Current.Has(Seated | GroundSit), Current.seatTop);
            if (solid && motionPeers.Exists(p => p.solid && p.id < OwnerClientId && SidPlayerContacts.Separation(shape, p, out _) < 0))
                shape.feet = from = SidPlayerContacts.Free(shape, motionPeers);
            Vector3 accepted;
            if (warp || !MotionReady || !solid)
            {
                shape.feet = position; accepted = SidPlayerContacts.Free(shape, motionPeers);
            }
            else accepted = SidPlayerContacts.Accept(shape, Vector3.ClampMagnitude(delta, 3), position.y, motionPeers);
            if (warp || !MotionReady) netTransform.Teleport(accepted, Quaternion.Euler(0, yaw, 0), Vector3.one);
            else transform.SetPositionAndRotation(accepted, Quaternion.Euler(0, yaw, 0));
            motion.Value = new MotionState { position = accepted, sequence = seq, ready = 1, warp = (byte)(warp ? 1 : 0),
                velocity = warp || !solid ? Vector3.zero : Vector3.ClampMagnitude((accepted - from) / Mathf.Clamp(duration, .01f, .25f), 8),
                time = NetworkManager.ServerTime.Time };
        }
        static bool FiniteMotion(Vector3 p) => !float.IsNaN(p.x + p.y + p.z) && !float.IsInfinity(p.x) && !float.IsInfinity(p.y) && !float.IsInfinity(p.z);

        void MotionChanged(MotionState before, MotionState next)
        {
            // A door/spawn warp may have happened since the last send. Its old
            // acknowledgement must never drag the controller back across rooms.
            if (!IsOwner || !motionPublished || motionWarp || !SidPlayer.I) return;
            var pl = SidPlayer.I;
            if (motionPending.Count == 0 || next.sequence < motionPending[0].sequence) return;
            var unsent = pl.transform.position - motionSent;
            motionPending.RemoveAll(p => p.sequence <= next.sequence);
            var target = next.position;
            foreach (var p in motionPending) target += p.delta;
            target += unsent;
            var shape = SidPlayerContacts.Shape(OwnerClientId, next.position, SidPlayerContacts.LocalSolid, pl.IsSeated);
            target = SidPlayerContacts.Resolve(shape, target - next.position, SidPlayerContacts.Peers(), true, out _);
            var old = pl.transform.position;
            pl.Navigation.Correct(target, next.warp != 0);
            motionSent += pl.transform.position - old;
        }
        void MotionTick() => SidPlayerContacts.UpdateProxy(contactProxy, IsOwner ? default : ContactBody);
    }
}
