using System.Linq;
using Unity.Netcode;
using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>SidNetPlayer's bed: sleeping through the night together.  Each player publishes the day they are in bed
    /// for (SidGame.InBed; <see cref="NotInBed"/> while up).  The host skips to the next morning only when every
    /// connected player is in bed for the current day, and tells everyone in one message (MorningRpc), so the whole town
    /// wakes up together.  Getting up again, leaving the session or a new player arriving changes the count at once.
    /// The night is skipped once: after the morning nobody is in bed for the new day yet.</summary>
    public partial class SidNetPlayer
    {
        public const int NotInBed = -1;
        readonly NetworkVariable<int> inBedFor = new NetworkVariable<int>(NotInBed, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);
        int morningFor = NotInBed;             // host: the night it has already ended (until its own day moves on)

        /// <summary>In bed for tonight (the host's day, which every player shares).</summary>
        public bool Asleep => SidSave.State != null && inBedFor.Value == SidSave.State.day;

        // ------------------------------------------------------------ owner: are we in bed?
        void PublishBed(bool active)
        {
            int next = active && SidGame.I.InBed && SidSave.State != null ? SidSave.State.day : NotInBed;
            if (inBedFor.Value != next) inBedFor.Value = next;
        }

        // ------------------------------------------------------------ host: is everyone asleep?
        void CheckBeds()
        {
            var s = SidSave.State; var game = SidGame.I;
            if (s == null || !game || !game.Started || morningFor == s.day) return;
            // every connected client counts, also one whose player object or game is still on its way in
            foreach (var id in NetworkManager.ConnectedClientsIds)
            {
                var p = ById(id);
                if (!p || !p.Asleep) return;
            }
            morningFor = s.day;
            int day = s.day + 1; float minutes = SidWorld.MorningMinutes(s.minutes);
            SidOnline.Log("everyone (" + NetworkManager.ConnectedClientsIds.Count + ") is asleep: morning of day " + day);
            MorningRpc(day, minutes);
            SendClock();
        }

        [Rpc(SendTo.Everyone)]
        void MorningRpc(int day, float minutes) { if (SidGame.I) SidGame.I.MorningTogether(day, minutes); }

        // ------------------------------------------------------------ everyone: who is asleep
        /// <summary>For the bed card: how many are asleep, and who is still up.</summary>
        public static string BedStatus()
        {
            var here = All.Where(p => p && p.IsSpawned).ToList();
            var up = here.Where(p => !(p.IsOwner ? SidGame.I && SidGame.I.InBed : p.Asleep)).Select(p => p.IsOwner ? "you" : p.PlayerName).ToList();
            string count = (here.Count - up.Count) + " of " + here.Count + " asleep";
            return up.Count == 0 ? count + "\nGood night, everyone!" : count + "\nThe night goes on until " + string.Join(", ", up) + (up.Count == 1 ? " goes" : " go") + " to bed too.";
        }

        void BedChanged(int before, int after)
        {
            var s = SidSave.State;
            if (IsOwner || s == null || !SidGame.I || !SidGame.I.Started || SidGame.I.InBed) return;    // the bed card says it in bed
            int asleep = All.Count(p => p && p.IsSpawned && p.Asleep), here = All.Count(p => p && p.IsSpawned);
            if (after == s.day) SidHUD.I?.Toast(PlayerName + " went to bed (" + asleep + " of " + here + " asleep)", SidUI.Sea, 4);
            else if (before == s.day) SidHUD.I?.Toast(PlayerName + " got up again", SidUI.Sea, 3);     // (not the morning: that is a new day)
        }
    }
}
