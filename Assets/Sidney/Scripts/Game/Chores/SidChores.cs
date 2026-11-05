using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>A washer the player left running (the Laundry chore): what went in and when it started, in real time,
    /// like the web chore's wash timer.  Empty when nothing is in the washer.</summary>
    [Serializable] public class SidChoreLaundry
    {
        public string category = "", cycle = "";
        public List<string> items = new List<string>();
        public long startedUtc;                     // DateTime.UtcNow.Ticks when Start was pressed (0 = no wash)
        public bool Active => startedUtc > 0 && items != null && items.Count > 0;
    }

    /// <summary>Today's chores.  Every town day the board in your home lists <see cref="PerDay"/> chores, picked at random
    /// but fixed for the player and the day (the web chores' seeded "5 chores per day" picker, keyed by the town day
    /// rather than the calendar date).  A new list comes with the new day; unfinished chores simply drop off (no
    /// rewards or penalties yet).  Any chore can still be played from the board for practice; only today's tick off.</summary>
    public static class SidChores
    {
        public const int PerDay = 5;
        public static event Action Changed;

        static SidState S => SidSave.State;

        /// <summary>Today's chores, in board order.</summary>
        public static List<ChoreEntry> Today()
        {
            Ensure();
            return S.choreList.Select(SidChoreCatalog.Get).Where(e => e != null).ToList();
        }

        public static bool IsToday(string id) { Ensure(); return S.choreList.Contains(id); }
        public static bool IsDone(string id) { Ensure(); return S.choreDone.Contains(id); }
        public static int DoneCount { get { Ensure(); return S.choreList.Count(S.choreDone.Contains); } }
        public static int TodayCount { get { Ensure(); return S.choreList.Count; } }
        public static bool AllDone => TodayCount > 0 && DoneCount >= TodayCount;

        /// <summary>A new town day (or a save from before chores) gets a fresh list.</summary>
        static void Ensure()
        {
            var s = S;
            if (s.choreList == null) s.choreList = new List<string>();
            if (s.choreDone == null) s.choreDone = new List<string>();
            if (s.choreLaundry == null) s.choreLaundry = new SidChoreLaundry();
            if (s.choreDay == s.day && s.choreList.Count > 0 && s.choreList.All(id => SidChoreCatalog.Get(id) != null)) return;
            s.choreDay = s.day;
            s.choreList = Pick(PlayerKey, s.day);
            s.choreDone.Clear();
            Changed?.Invoke();
        }

        static string PlayerKey
        {
            get { try { var id = SidSave.Settings?.PlayerId; return string.IsNullOrEmpty(id) ? "player" : id; } catch { return "player"; } }
        }

        /// <summary>The web picker (dailyChores.ts): FNV-1a of "player:day" seeds a small PRNG that shuffles the chore
        /// list; the first <see cref="PerDay"/> are the day's chores.</summary>
        public static List<string> Pick(string player, int day)
        {
            var ids = SidChoreCatalog.All.Select(e => e.id).ToList();
            uint hash = 2166136261;
            foreach (char ch in player + ":" + day) { hash ^= ch; hash = unchecked(hash * 16777619); }
            uint value = hash == 0 ? 0x6d2b79f5u : hash;
            double Next()
            {
                unchecked
                {
                    value += 0x6d2b79f5u;
                    uint n = value;
                    n = (n ^ (n >> 15)) * (n | 1);
                    n ^= n + (n ^ (n >> 7)) * (n | 61);
                    return (n ^ (n >> 14)) / 4294967296.0;
                }
            }
            for (int i = ids.Count - 1; i > 0; i--)
            {
                int j = (int)Math.Floor(Next() * (i + 1));
                (ids[i], ids[j]) = (ids[j], ids[i]);
            }
            return ids.Take(PerDay).ToList();
        }

        /// <summary>A chore was finished.  Returns true when it ticked one of today's chores off.</summary>
        public static bool MarkDone(string id)
        {
            Ensure();
            if (!S.choreList.Contains(id) || S.choreDone.Contains(id)) return false;
            S.choreDone.Add(id);
            Changed?.Invoke();
            try { if (SidGame.I) SidGame.I.SaveNow(false); } catch (Exception e) { Debug.LogException(e); }
            return true;
        }

        // ---------------------------------------------------------------- the washer left running
        public static SidChoreLaundry Laundry { get { Ensure(); return S.choreLaundry; } }

        public static void StartLaundry(string category, string cycle, IEnumerable<string> items, long startedUtc)
        {
            var l = Laundry;
            l.category = category; l.cycle = cycle; l.items = items.ToList(); l.startedUtc = startedUtc;
            Changed?.Invoke();
        }

        public static void ClearLaundry()
        {
            var l = Laundry;
            l.category = l.cycle = ""; l.items = new List<string>(); l.startedUtc = 0;
            Changed?.Invoke();
        }

        /// <summary>Real seconds the running wash has left (0 once it's done; -1 when nothing is washing).</summary>
        public static double LaundrySecondsLeft()
        {
            var l = Laundry;
            if (!l.Active) return -1;
            double total = ChoreLaundry.ProgrammeMs(l.cycle) / 1000.0;
            double ran = (DateTime.UtcNow.Ticks - l.startedUtc) / (double)TimeSpan.TicksPerSecond;
            return Math.Max(0, total - ran);
        }

        public static string Clock(double seconds)
        {
            int s = Mathf.Max(0, Mathf.CeilToInt((float)seconds));
            return (s / 60) + ":" + (s % 60).ToString("00");
        }
    }
}
