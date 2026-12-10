using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>SidNetPlayer's Mystery Club (Docs/MYSTERY_CLUB.md).  A player's request (join a team, share a clue, agree on
    /// the answer...) goes to the host on the player's own object, bound to its sender; the host applies it with
    /// <see cref="SidMysteryHost"/> (which checks the team, the role and the phase), then sends every screen the town's
    /// teams as one JSON snapshot and the affected team its notes (a clue shared, a wrong answer, a teammate dropped).
    /// A player who drops keeps their place: on their way back in their game says hello with its saved copy of the team,
    /// which also rebuilds a team after the town passed to a new host.</summary>
    public partial class SidNetPlayer
    {
        float mysteryTokens = 10, mysteryStamp; float mysteryTimer;

        /// <summary>Local player: send a request to the host.</summary>
        internal static bool MysteryRequest(MysOp op, int a = 0, string s = "")
        {
            if (!Local || !Local.IsSpawned) return false;
            Local.MysteryOpRpc((byte)op, a, s ?? "");
            return true;
        }

        /// <summary>Local player: a map ping for the team (where we stand).</summary>
        internal static void MysteryPing(Vector3 at) { if (Local && Local.IsSpawned) Local.MysteryPingRpc(at); }

        bool MysterySender(RpcParams rpc)
        {
            if (rpc.Receive.SenderClientId != OwnerClientId) return false;
            mysteryTokens = Mathf.Min(10, mysteryTokens + (Time.unscaledTime - mysteryStamp) * 4);
            mysteryStamp = Time.unscaledTime;
            if (mysteryTokens < 1) return false;
            mysteryTokens--; return true;
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        void MysteryOpRpc(byte op, int a, string s, RpcParams rpc = default)
        {
            if (!MysterySender(rpc)) { MysteryRefusedRpc("One moment, please try again.", RpcTarget.Single(OwnerClientId, RpcTargetUse.Temp)); return; }
            if (s != null && s.Length > 20000) return;
            var notes = new List<SidMysteryHost.Note>();
            string why;
            bool changed;
            try { why = SidMysteryHost.Apply((MysOp)op, OwnerClientId, Key, PlayerName, a, s, notes, out changed); }
            catch (System.Exception e) { Debug.LogException(e); return; }
            SidOnline.Log("mystery: " + (MysOp)op + " " + a + " from client " + OwnerClientId + (why != null ? " refused: " + why : ""));
            if (why != null) MysteryRefusedRpc(why, RpcTarget.Single(OwnerClientId, RpcTargetUse.Temp));
            if (changed) BroadcastMystery();
            SendMysteryNotes(notes);
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        void MysteryPingRpc(Vector3 at, RpcParams rpc = default)
        {
            if (!MysterySender(rpc)) return;
            foreach (var t in SidMysteryHost.Teams)
                if (t.Member(Key) != null) { var relay = Host; if (relay) relay.MysteryNoteRpc(t.id, (byte)MysNote.Ping, PlayerName, Key, "", 0, at); }
        }

        static void BroadcastMystery()
        {
            var relay = Host;
            if (relay && relay.IsSpawned) relay.MysteryTownRpc(SidMysteryHost.Json());
        }

        static void SendMysteryNotes(List<SidMysteryHost.Note> notes)
        {
            var relay = Host;
            if (!relay || notes == null) return;
            foreach (var n in notes)
            {
                if (n.kind != MysNote.Say) { relay.MysteryNoteRpc(n.team, (byte)n.kind, n.who, n.key ?? "", n.text, n.arg, Vector3.zero); continue; }
                // what a team says goes to its own members, and to nobody else in town
                MysTeam team = null;
                foreach (var t in SidMysteryHost.Teams) if (t.id == n.team) { team = t; break; }
                if (team == null) continue;
                var ids = relay.NetworkManager.ConnectedClientsIds;
                foreach (var m in team.members)
                {
                    if (!m.connected || m.client < 0) continue;
                    ulong id = (ulong)m.client; bool here = false;
                    foreach (var c in ids) if (c == id) { here = true; break; }
                    if (here) relay.MysterySayRpc(n.team, n.who, n.key ?? "", n.text, n.arg, relay.RpcTarget.Single(id, RpcTargetUse.Temp));
                }
            }
        }

        [Rpc(SendTo.SpecifiedInParams)]
        void MysterySayRpc(string team, string who, string key, string text, int arg, RpcParams rpc = default) => SidMystery.Notice(team, MysNote.Say, who, key, text, arg, Vector3.zero);

        [Rpc(SendTo.ClientsAndHost)]
        void MysteryTownRpc(string json) => SidMystery.Receive(json);

        [Rpc(SendTo.ClientsAndHost)]
        void MysteryNoteRpc(string team, byte kind, string who, string key, string text, int arg, Vector3 at) => SidMystery.Notice(team, (MysNote)kind, who, key, text, arg, at);

        [Rpc(SendTo.SpecifiedInParams)]
        void MysteryRefusedRpc(string why, RpcParams rpc = default) => SidMystery.Refused(why);

        /// <summary>Host, from its own player's Publish: housekeeping about once a second.</summary>
        void ServerMysteryTick()
        {
            if ((mysteryTimer -= Time.unscaledDeltaTime) > 0) return;
            mysteryTimer = 1f;
            if (SidMysteryHost.Tick()) BroadcastMystery();
        }

        /// <summary>Host: a player's object went away (they left town or dropped).</summary>
        void MysteryDespawned()
        {
            if (!IsServer || IsOwner) return;
            var notes = new List<SidMysteryHost.Note>();
            if (SidMysteryHost.Disconnected(OwnerClientId, notes)) BroadcastMystery();
            SendMysteryNotes(notes);
        }
    }
}
