using System.Collections.Generic;
using System.Linq;
using Unity.Netcode;
using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>SidNetPlayer's handshakes (Emotes update).  Key 2 holds a hand out: the Offering pose flag, so everyone sees
    /// it.  A friend standing by gets the prompt "E · Shake hands · name" (an interactable on each friend's copy) and
    /// presses E.  The host checks the hand is still out, the two are close and neither is already shaking, and tells
    /// everyone: the one who accepted steps in front of the other, both turn to face each other and shake, and every
    /// copy of the pair has its two hands meet (SidCharacter.ShakeWith).  Walking away (or X, or 2 again) puts the hand
    /// away, and with it the prompt.</summary>
    public partial class SidNetPlayer
    {
        /// <summary>How close a friend stands to be offered the handshake; the host allows more, for lag.</summary>
        public const float ShakeReach = 2.2f;
        const float ShakeHostReach = 3.5f;
        /// <summary>Host: who is shaking hands until when, so a held-out hand is shaken once, by one friend.</summary>
        static readonly Dictionary<ulong, float> shakingUntil = new Dictionary<ulong, float>();
        SidInteractable shakeSpot;

        void HandshakeSpawned()
        {
            if (IsOwner) { SidGame.Handlers[SidKind.Handshake] = AcceptHandshake; return; }
            var go = new GameObject("Handshake");
            go.transform.SetParent(transform, false);
            shakeSpot = go.AddComponent<SidInteractable>();
            shakeSpot.kind = SidKind.Handshake; shakeSpot.verb = "Shake hands"; shakeSpot.label = PlayerName; shakeSpot.radius = ShakeReach;
            shakeSpot.available = CanShakeHere;
        }

        void HandshakeDespawned()
        {
            if (shakeSpot) Destroy(shakeSpot.gameObject);
            shakeSpot = null;
            if (IsServer) shakingUntil.Remove(OwnerClientId);
        }

        /// <summary>On a friend's copy: their hand is out (as we see them) and we are free to take it.</summary>
        bool CanShakeHere()
        {
            if (!IsSpawned || !body || carSeat || !Visible || !pose.Value.Has(Offering)) return false;
            var me = SidPlayer.I;
            if (!me || !Local || !Local.Visible || me.IsSeated || me.InVehicle || me.Aboard || me.RidingIn || me.Swimming || me.Airborne || me.ShakingHands) return false;
            return true;
        }

        /// <summary>E at a friend's held-out hand (SidGame.Interact): ask the host.</summary>
        static void AcceptHandshake(SidInteractable spot)
        {
            var friend = spot ? spot.GetComponentInParent<SidNetPlayer>() : null;
            if (!friend || !Local || friend == Local || !Local.IsSpawned) return;
            Local.HandshakeUpRpc(friend.OwnerClientId);
        }

        [Rpc(SendTo.Server)]
        void HandshakeUpRpc(ulong offerer, RpcParams rpc = default)
        {
            if (rpc.Receive.SenderClientId != OwnerClientId) return;       // a player's own object is the only one that speaks for them
            var a = All.FirstOrDefault(p => p && p.IsSpawned && p.OwnerClientId == offerer);
            if (!a || a == this || !a.pose.Value.Has(Offering) || !a.Visible || !Visible) return;
            float now = Time.unscaledTime;
            if (Busy(offerer, now) || Busy(OwnerClientId, now)) return;
            float apart = Vector3.Distance(a.transform.position, transform.position);
            if (apart > ShakeHostReach) return;
            // time to turn and step in before the shake: longer the further there is to go
            float leadIn = Mathf.Clamp(0.35f + Mathf.Max(0, apart - 0.8f) / 1.8f, 0.4f, 1.1f);
            shakingUntil[offerer] = shakingUntil[OwnerClientId] = now + leadIn + SidPlayer.ShakeTime + 0.3f;
            HandshakeDownRpc(offerer, OwnerClientId, leadIn);
        }

        static bool Busy(ulong id, float now) => shakingUntil.TryGetValue(id, out float until) && until > now;

        [Rpc(SendTo.ClientsAndHost)]
        void HandshakeDownRpc(ulong offerer, ulong accepter, float leadIn)
        {
            var a = All.FirstOrDefault(p => p && p.IsSpawned && p.OwnerClientId == offerer);
            var b = All.FirstOrDefault(p => p && p.IsSpawned && p.OwnerClientId == accepter);
            if (!a || !b) return;
            var me = SidPlayer.I;
            if (me && a.IsOwner)
            {
                me.BeginHandshake(BodyOf(b), WhereIs(b), null, leadIn);
                SidHUD.I?.Toast(b.PlayerName + " shakes your hand.", SidUI.Sage, 3);
            }
            else if (me && b.IsOwner)
            {
                // in front of them, facing them, where the two hands meet halfway
                var from = WhereIs(a);
                var away = Vector3.ProjectOnPlane(me.transform.position - from, Vector3.up);
                if (away.sqrMagnitude < 0.01f) away = a.transform.forward;
                var stand = from + away.normalized * ShakeDistance(BodyOf(a), me.body);
                stand.y = me.transform.position.y;
                me.BeginHandshake(BodyOf(a), from, stand, leadIn);
                SidHUD.I?.Toast("You shake hands with " + a.PlayerName + ".", SidUI.Sage, 3);
            }
            // a friend's copy plays its shake when that friend's gesture arrives (GestureRpc); pair it now so the hands meet
            // (our own body is paired when its shake starts)
            if (!a.IsOwner && a.body) a.body.ShakeWith(BodyOf(b));
            if (!b.IsOwner && b.body) b.body.ShakeWith(BodyOf(a));
        }

        /// <summary>A player's body as this machine shows it: our own for the local player, the avatar for a friend.</summary>
        static SidCharacter BodyOf(SidNetPlayer p) => p.IsOwner ? (SidPlayer.I ? SidPlayer.I.body : null) : p.body;
        static Vector3 WhereIs(SidNetPlayer p) => p.IsOwner && SidPlayer.I ? SidPlayer.I.transform.position : p.transform.position;

        /// <summary>How far apart two people stand for their hands to meet halfway: the offered hand's reach in front of the
        /// body holding it out (measured on that body), plus the same reach scaled to the other's size.</summary>
        static float ShakeDistance(SidCharacter offering, SidCharacter other)
        {
            float reach = 0.42f;
            var an = offering ? offering.animator : null;
            if (an && an.isHuman && offering.Offering)
            {
                var hand = an.GetBoneTransform(HumanBodyBones.RightHand);
                if (hand) reach = Mathf.Clamp(Vector3.Dot(hand.position - offering.transform.position, offering.transform.forward), 0.2f, 0.7f);
            }
            float scale = an && other && other.animator && an.humanScale > 0.01f ? other.animator.humanScale / an.humanScale : 1;
            return Mathf.Clamp(reach * (1 + scale), 0.5f, 1.3f);
        }
    }
}
