using System.Collections.Generic;
using System.Linq;
using Unity.Netcode;
using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>SidNetPlayer's bed: the night ends for the whole town at once.  Each player publishes the day they are in
    /// bed for (SidGame.InBed; <see cref="NotInBed"/> while up) and whether their pause menu is open (Pose <see cref="Paused"/>).
    /// The host starts the next morning once at least one player is in bed and either everyone who isn't in the pause menu
    /// is in bed too, or more than half of the town is (<see cref="CountBeds"/>).  At 2 am every game sends its player to bed
    /// whatever they are doing (SidWorld, SidGame.Bedtime), so no night lasts longer.  The morning is a new mark on the town
    /// clock (SidNetPlayerClock) and one message (MorningRpc), so the whole town wakes up together; whoever is still up
    /// starts the new day where they stand.  Players still on their way into town don't count: they arrive in the morning.
    /// The night is skipped once: after the morning nobody is in bed for the new day yet.</summary>
    public partial class SidNetPlayer
    {
        public const int NotInBed = -1;
        readonly NetworkVariable<int> inBedFor = new NetworkVariable<int>(NotInBed, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);
        int morningFor = NotInBed;             // host: the night it has already ended (until its own day moves on)
        int remindedDay = -1, reminded;        // owner: tonight's bedtime reminders shown so far (1 midnight, 2 half past one)

        /// <summary>In bed for tonight (the host's day, which every player shares).</summary>
        public bool Asleep => SidSave.State != null && inBedFor.Value == SidSave.State.day;
        /// <summary>Their pause menu is open: they don't hold up the night.</summary>
        public bool InPauseMenu => Current.Has(Paused);
        /// <summary>In bed tonight: this game's own player straight from SidGame, everyone else as published.</summary>
        bool InBedTonight => IsOwner ? SidGame.I && SidGame.I.InBed : Asleep;

        // ------------------------------------------------------------ owner: are we in bed?
        void PublishBed(bool active)
        {
            int next = active && SidGame.I.InBed && SidSave.State != null ? SidSave.State.day : NotInBed;
            if (inBedFor.Value != next) inBedFor.Value = next;
        }

        // ------------------------------------------------------------ everyone: tonight's beds
        /// <summary>Tonight's beds, as every game sees them: the players in town (their games started: anyone still on the
        /// way in doesn't count), how many are in bed, and how many more must go before the morning (0: it is morning).</summary>
        public static void CountBeds(out int here, out int asleep, out int needed)
        {
            here = asleep = 0; int paused = 0;
            foreach (var p in All)
            {
                if (!p || !p.IsSpawned || !p.Current.Has(Active)) continue;
                here++;
                if (p.InBedTonight) asleep++;
                else if (p.InPauseMenu) paused++;
            }
            int everyone = here - paused - asleep;       // everyone up who isn't in the pause menu
            int most = here / 2 + 1 - asleep;             // more than half of the town
            needed = Mathf.Max(asleep == 0 ? 1 : 0, Mathf.Min(everyone, most));
        }

        // ------------------------------------------------------------ host: is it morning?
        void CheckBeds()
        {
            var s = SidSave.State; var game = SidGame.I;
            if (s == null || !game || !game.Started || morningFor == s.day) return;
            CountBeds(out int here, out int asleep, out int needed);
            if (needed > 0) return;
            morningFor = s.day;
            int day = s.day + 1; float minutes = SidWorld.MorningMinutes(s.minutes);
            SidOnline.Log(asleep + " of " + here + " in bed: morning of day " + day);
            MarkClock(day, minutes);
            MorningRpc(day, minutes);
            SendWeather();
        }

        [Rpc(SendTo.Everyone)]
        void MorningRpc(int day, float minutes) { if (SidGame.I) SidGame.I.MorningTogether(day, minutes); }

        // ------------------------------------------------------------ everyone: who is in bed
        /// <summary>For the bed card: how many are in bed, how many more the morning needs, and who is still up.</summary>
        public static string BedStatus(bool passedOut)
        {
            CountBeds(out int here, out int asleep, out int needed);
            string count = "In bed: " + asleep + " of " + here;
            if (needed == 0) return count + "\nGood night, everyone!";
            var up = All.Where(p => p && p.IsSpawned && p.Current.Has(Active) && !p.InBedTonight)
                .Select(p => (p.IsOwner ? "you" : p.PlayerName) + (p.InPauseMenu ? " (paused)" : "")).ToList();
            return count + " · " + needed + " more needed"
                + (up.Count > 0 ? "\nStill up: " + string.Join(", ", up) : "")
                + (passedOut ? "" : "\nMorning comes at 2:00 at the latest");
        }

        /// <summary>For the HUD while we're up: who is in bed tonight (null outside a town, or while nobody is).</summary>
        public static string BedLine()
        {
            if (!SidOnline.InSession || !Local || (SidGame.I && SidGame.I.InBed)) return null;
            CountBeds(out int here, out int asleep, out int needed);
            if (asleep == 0) return null;
            return "In bed: " + asleep + " of " + here + (needed > 0 ? " · " + needed + " more for morning" : "");
        }

        /// <summary>Owner, still up late: at midnight, who is waiting in bed; at half past one, that everyone goes to bed at 2.</summary>
        void RemindBedtime()
        {
            var s = SidSave.State; var game = SidGame.I;
            if (s == null || !game || !game.Started) return;
            if (remindedDay != s.day) { remindedDay = s.day; reminded = 0; }
            int due = s.minutes >= 25.5f * 60 ? 2 : s.minutes >= 24 * 60 ? 1 : 0;
            if (due <= reminded) return;
            reminded = due;
            if (game.InBed || game.Mode == SidGame.GameMode.Cutscene) return;
            var waiting = All.Where(p => p && p.IsSpawned && !p.IsOwner && p.Asleep).Select(p => p.PlayerName).ToList();
            if (due == 1 && waiting.Count > 0)
                SidHUD.I?.Toast("It's getting late! " + Names(waiting) + (waiting.Count == 1 ? " is" : " are") + " waiting for you in bed.", SidUI.Sea, 6);
            else if (due == 2) SidHUD.I?.Toast("Bedtime is at 2:00. Everyone will be sent to bed then.", SidUI.Sea, 6);
        }

        static string Names(List<string> names) =>
            names.Count > 3 ? names.Count + " players" : names.Count == 1 ? names[0] : string.Join(", ", names.Take(names.Count - 1)) + " and " + names[names.Count - 1];

        void BedChanged(int before, int after)
        {
            var s = SidSave.State;
            if (IsOwner || s == null || !SidGame.I || !SidGame.I.Started || SidGame.I.InBed) return;    // the bed card says it in bed
            CountBeds(out int here, out int asleep, out _);
            if (after == s.day) SidHUD.I?.Toast(PlayerName + " went to bed (" + asleep + " of " + here + " in bed)", SidUI.Sea, 4);
            else if (before == s.day) SidHUD.I?.Toast(PlayerName + " got up again", SidUI.Sea, 3);     // (not the morning: that is a new day)
        }
    }
}
