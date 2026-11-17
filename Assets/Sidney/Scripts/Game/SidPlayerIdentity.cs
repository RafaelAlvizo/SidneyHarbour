using System.Collections.Generic;
using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>Presentation data supplied by the existing network transports. No additional position messages.</summary>
    public static class SidPlayerIdentity
    {
        public enum VoiceBadge { None, Talking, TalkingMuted, MicOff }
        public sealed class Player
        {
            public string Name { get; internal set; }
            public bool Local { get; internal set; }
            /// <summary>What the nameplate shows about voice chat (set by SidNetPlayer from SidVoice).</summary>
            public VoiceBadge Voice;
            public bool Active, Hidden, Interior, HasPosition;
            public Vector3 Position, MapPosition;
            public Transform Target;
            public SidCharacter Body;
            bool outdoor;
            public void Move(Vector3 position, Transform target, SidCharacter body, bool active, bool hidden = false, bool interior = false)
            {
                Target = target; Body = body; Active = active; Hidden = hidden; Interior = interior;
                // A player who is not in the game right now (loading, between worlds) has no position: no frozen, outdated marker.
                if (!active) { HasPosition = false; return; }
                Position = position; HasPosition = true;
                // Rooms behind doors are staged below the town: the map shows the door of the room (see SidMapMarkers.PlaceOnMap).
                var onMap = SidMapMarkers.PlaceOnMap(position, interior);
                if (!interior) { MapPosition = position; outdoor = true; }
                else if (onMap != position || !outdoor) MapPosition = onMap;     // unknown room: keep the last outdoor spot
            }
        }
        static readonly Dictionary<object, Player> byOwner = new Dictionary<object, Player>();
        static readonly List<Player> players = new List<Player>();
        public static IReadOnlyList<Player> Players => players;
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Reset() { byOwner.Clear(); players.Clear(); }
        internal static Player Join(object owner, bool local, string name)
        {
            if (byOwner.TryGetValue(owner, out var player)) return player;
            player = new Player { Local = local, Name = Name(name) }; byOwner.Add(owner, player); players.Add(player);
            return player;
        }
        internal static void Rename(Player player, string name) { if (player != null) player.Name = Name(name); }
        internal static void Leave(object owner)
        {
            if (!byOwner.TryGetValue(owner, out var player)) return;
            byOwner.Remove(owner); players.Remove(player);
        }
        static string Name(string value)
        {
            if (string.IsNullOrWhiteSpace(value)) return "Friend";
            return value.Replace('\n', ' ').Replace('\r', ' ').Replace('\t', ' ').Trim();
        }
    }
}
