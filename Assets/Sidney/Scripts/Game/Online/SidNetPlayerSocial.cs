using System.Collections.Generic;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>SidNetPlayer's social half: the player's account id (what friends, mutes and blocks remember), their
    /// voice status, the voice range the host chose, text chat and proximity voice.
    /// Chat goes through the host, which stamps who said it, cleans it and rate-limits it before everyone (the sender
    /// included) gets it.  Voice packets go to the host too, which passes each one on only to the players standing within
    /// the voice range of the speaker: anyone further away receives nothing at all.  Listeners apply their own mutes and
    /// blocks (SidSocial).  See SidChat, SidVoice and Docs/SOCIAL.md.</summary>
    public partial class SidNetPlayer
    {
        public const byte VoiceOn = 1, VoiceMicMuted = 2, VoiceOpenMic = 4;
        /// <summary>A voice packet is passed on this far past the range too: everyone's view of everyone else lags a
        /// little, and the listener fades the edge out itself (SidVoice.Falloff).</summary>
        const float RangeMargin = 2.5f;
        const float ChatBurst = 5, ChatRefill = 2f;         // five lines at once, then one every 2 s
        const float VoiceBudget = 16000;                    // bytes a second (twice what a talker sends)
        public enum ChatRefusal : byte { TooFast = 1, Empty = 2 }

        readonly NetworkVariable<FixedString64Bytes> accountId = new NetworkVariable<FixedString64Bytes>(default, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);
        readonly NetworkVariable<byte> voiceFlags = new NetworkVariable<byte>(0, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);
        readonly NetworkVariable<byte> voiceRange = new NetworkVariable<byte>(0, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);
        readonly NetworkVariable<FixedString64Bytes> servicesId = new NetworkVariable<FixedString64Bytes>(default, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);

        /// <summary>The player's account id (empty without one).</summary>
        public string AccountId => accountId.Value.ToString();
        /// <summary>Who this player is to mutes, blocks and friends: the account id, or the player id without one.</summary>
        public string SocialId { get { var a = AccountId; return string.IsNullOrEmpty(a) ? Key : a; } }
        public bool VoiceAvailable => (voiceFlags.Value & VoiceOn) != 0;
        public bool MicMuted => (voiceFlags.Value & VoiceMicMuted) != 0;
        public bool OpenMic => (voiceFlags.Value & VoiceOpenMic) != 0;
        /// <summary>How far voices carry in this session: the host's setting.</summary>
        public static float VoiceRange
        {
            get
            {
                var h = Host;
                float r = h && h.voiceRange.Value > 0 ? h.voiceRange.Value : SidSave.Settings.voiceRange;
                return Mathf.Clamp(r, SidVoice.MinRange, SidVoice.MaxRange);
            }
        }

        /// <summary>Where this player's voice plays (made with their first voice packet; remote players only).</summary>
        internal SidVoiceSpeaker Speaker;

        // host: per-player allowances
        float chatTokens = ChatBurst, chatStamp, voiceBytes = VoiceBudget, voiceStamp;
        static readonly List<ulong> voiceTargets = new List<ulong>();

        void SocialSpawned()
        {
            if (IsOwner) PublishSocial(true);
        }

        void SocialDespawned(bool ending)
        {
            if (!IsOwner && announced && !ending) SidChat.Departed(this);
            if (IsServer && !IsOwner && !ending) SidOnline.Dropped(servicesId.Value.ToString());     // free their place in a Relay session
            if (Speaker) Destroy(Speaker.gameObject);
            Speaker = null;
        }

        /// <summary>The nameplate's voice mark: talking (green), talking but muted by you, or a microphone that is off.</summary>
        SidPlayerIdentity.VoiceBadge VoiceBadgeNow()
        {
            if (!SidVoice.SessionActive || !IsOwner && SidSocial.IsBlocked(SocialId)) return SidPlayerIdentity.VoiceBadge.None;
            if (SidVoice.IsTalking(this)) return !IsOwner && SidSocial.MutesVoice(SocialId) ? SidPlayerIdentity.VoiceBadge.TalkingMuted : SidPlayerIdentity.VoiceBadge.Talking;
            if (IsOwner ? SidSave.Settings.voiceOn && SidSave.Settings.micMuted : VoiceAvailable && MicMuted) return SidPlayerIdentity.VoiceBadge.MicOff;
            return SidPlayerIdentity.VoiceBadge.None;
        }

        void PublishSocial(bool force = false)
        {
            var id = Fixed(SidAccount.SignedIn ? SidAccount.Uid : "");
            if (force || !accountId.Value.Equals(id)) accountId.Value = id;
            var services = Fixed(SidOnline.ServicesId);
            if (force || !servicesId.Value.Equals(services)) servicesId.Value = services;
            var s = SidSave.Settings;
            byte f = 0;
            if (SidVoice.SessionActive)
            {
                if (s.voiceOn && SidVoice.HasMicrophone) f |= VoiceOn;
                if (s.micMuted) f |= VoiceMicMuted;
                if (s.openMic) f |= VoiceOpenMic;
            }
            if (force || voiceFlags.Value != f) voiceFlags.Value = f;
            if (IsServer)
            {
                var r = (byte)Mathf.RoundToInt(Mathf.Clamp(s.voiceRange, SidVoice.MinRange, SidVoice.MaxRange));
                if (force || voiceRange.Value != r) voiceRange.Value = r;
            }
        }

        // ------------------------------------------------------------ chat
        /// <summary>Say something to everyone in the session (SidChat.Send calls this; the host checks it first).</summary>
        public void SendChat(string text)
        {
            if (!IsOwner || !IsSpawned) return;
            text = SidChat.Clean(text);
            if (text.Length > 0) ChatUpRpc(Fixed512(text));
        }

        [Rpc(SendTo.Server)]
        void ChatUpRpc(FixedString512Bytes text, RpcParams rpc = default)
        {
            ulong from = rpc.Receive.SenderClientId;
            if (from != OwnerClientId) return;                 // a player's own object is the only one that speaks for them
            var clean = SidChat.Clean(text.ToString());
            if (clean.Length == 0) { ChatRefusedRpc((byte)ChatRefusal.Empty, RpcTarget.Single(from, RpcTargetUse.Temp)); return; }
            chatTokens = Mathf.Min(ChatBurst, chatTokens + (Time.unscaledTime - chatStamp) / ChatRefill);
            chatStamp = Time.unscaledTime;
            if (chatTokens < 1) { ChatRefusedRpc((byte)ChatRefusal.TooFast, RpcTarget.Single(from, RpcTargetUse.Temp)); return; }
            chatTokens -= 1;
            ChatDownRpc(Fixed512(clean));
        }

        [Rpc(SendTo.ClientsAndHost)]
        void ChatDownRpc(FixedString512Bytes text) => SidChat.Received(this, text.ToString());

        [Rpc(SendTo.SpecifiedInParams)]
        void ChatRefusedRpc(byte why, RpcParams rpc = default) => SidChat.Refused((ChatRefusal)why);

        static FixedString512Bytes Fixed512(string s)
        {
            while (System.Text.Encoding.UTF8.GetByteCount(s) > FixedString512Bytes.UTF8MaxLengthInBytes) s = s.Substring(0, s.Length - 1);
            return new FixedString512Bytes(s);
        }

        // ------------------------------------------------------------ voice
        public struct VoicePacket : INetworkSerializable
        {
            public ushort seq;
            public byte[] data;
            public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
            {
                serializer.SerializeValue(ref seq);
                serializer.SerializeValue(ref data);
            }
        }

        /// <summary>Owner: one packet of our voice, to the host (SidVoice calls this while we talk).</summary>
        internal void SendVoice(ushort seq, byte[] data)
        {
            if (SidVoice.SessionActive && IsOwner && IsSpawned && data != null) VoiceUpRpc(new VoicePacket { seq = seq, data = data });
        }

        [Rpc(SendTo.Server, Delivery = RpcDelivery.Unreliable)]
        void VoiceUpRpc(VoicePacket p, RpcParams rpc = default)
        {
            if (IsOwner && SidOnline.PersonalTown) return;
            if (rpc.Receive.SenderClientId != OwnerClientId || SidVoiceCodec.Samples(p.data) == 0) return;
            voiceBytes = Mathf.Min(VoiceBudget, voiceBytes + (Time.unscaledTime - voiceStamp) * VoiceBudget);
            voiceStamp = Time.unscaledTime;
            if (voiceBytes < p.data.Length) return;            // flooding: drop
            voiceBytes -= p.data.Length;
            float reach = VoiceRange + RangeMargin;
            var from = transform.position;
            voiceTargets.Clear();
            foreach (var other in All)
            {
                if (!other || other == this || !other.IsSpawned || !other.pose.Value.Has(Active) || other.IsOwner && SidOnline.PersonalTown) continue;
                if ((other.transform.position - from).sqrMagnitude <= reach * reach) voiceTargets.Add(other.OwnerClientId);
            }
            SidVoice.Routed(this, voiceTargets.Count);
            if (voiceTargets.Count > 0) VoiceDownRpc(p, RpcTarget.Group(voiceTargets, RpcTargetUse.Temp));
        }

        [Rpc(SendTo.SpecifiedInParams, Delivery = RpcDelivery.Unreliable)]
        void VoiceDownRpc(VoicePacket p, RpcParams rpc = default) { if (!IsOwner) SidVoice.Receive(this, p.seq, p.data); }
    }
}
