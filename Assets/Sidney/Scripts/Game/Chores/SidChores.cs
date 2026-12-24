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
    /// penalties).  Any chore can still be played from the board for practice; only today's tick off.  SH-068: ticking one
    /// off pays its coins (once a day each), and the last one of the day pays a bonus on top.</summary>
    public static class SidChores
    {
        public const int PerDay = 5;
        /// <summary>Paid on top when the last of today's chores is ticked off.</summary>
        public const int AllDoneBonus = SidEconomy.ChoresAllDoneBonus;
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
            s.choreCoins = 0;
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

        /// <summary>Coins today's chores have paid so far.</summary>
        public static int EarnedToday { get { Ensure(); return S.choreCoins; } }
        /// <summary>What a chore pays when it is ticked off today (0 for one that isn't on today's list or is done).</summary>
        public static int RewardFor(string id) { Ensure(); var e = SidChoreCatalog.Get(id); return e != null && S.choreList.Contains(id) && !S.choreDone.Contains(id) ? e.coins : 0; }
        /// <summary>What the last <see cref="MarkDone"/> paid (the chore's coins, plus the bonus for the last one of the day).</summary>
        public static int LastPaid { get; private set; }
        public static bool LastBonus { get; private set; }

        /// <summary>A chore was finished.  Returns true when it ticked one of today's chores off (and paid its coins).</summary>
        public static bool MarkDone(string id)
        {
            Ensure();
            LastPaid = 0; LastBonus = false;
            if (!S.choreList.Contains(id) || S.choreDone.Contains(id)) return false;
            S.choreDone.Add(id);
            var entry = SidChoreCatalog.Get(id);
            int pay = entry != null ? Mathf.Max(0, entry.coins) : 0;
            if (S.choreList.All(S.choreDone.Contains)) { pay += AllDoneBonus; LastBonus = true; }
            S.coins += pay; S.choreCoins += pay; S.choreCoinsTotal += pay; LastPaid = pay;
            Debug.Log("chores: " + id + " done, paid " + pay + " coins" + (LastBonus ? " (with the all-done bonus)" : ""));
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

        // ---------------------------------------------------------------- the router left starting up (SH-068)
        /// <summary>Real seconds until a router left starting up is back online (0 once it is; -1 when none is).</summary>
        public static double WifiSecondsLeft()
        {
            Ensure();
            if (S.choreWifiUtc <= 0) return -1;
            double ran = (DateTime.UtcNow.Ticks - S.choreWifiUtc) / (double)TimeSpan.TicksPerSecond;
            return Math.Max(0, ChoreWifi.BootOnline - ran);
        }
        public static int WifiPort { get { Ensure(); return S.choreWifiPort; } }
        public static long WifiStartedUtc { get { Ensure(); return S.choreWifiUtc; } }
        public static void StartWifi(int port, long startedUtc) { Ensure(); S.choreWifiPort = port; S.choreWifiUtc = startedUtc; Changed?.Invoke(); }
        public static void ClearWifi() { Ensure(); if (S.choreWifiUtc == 0) return; S.choreWifiUtc = 0; Changed?.Invoke(); }

        /// <summary>A chore left running (the washer, the router): real seconds left, 0 when ready, -1 when not running.</summary>
        public static double RunningSecondsLeft(string id) => id == "laundry" ? LaundrySecondsLeft() : id == "resetWifi" ? WifiSecondsLeft() : -1;
        /// <summary>What a running chore's note says.</summary>
        public static string RunningChip(string id, double left) =>
            id == "laundry" ? (left > 0 ? "Washing " + Clock(left) : "Ready to unload") : (left > 0 ? "Restarting " + Clock(left) : "Back online!");
        /// <summary>The note's button once a running chore is ready.</summary>
        public static string RunningReady(string id) => id == "laundry" ? "Unload" : "Collect";

        public static string Clock(double seconds)
        {
            int s = Mathf.Max(0, Mathf.CeilToInt((float)seconds));
            return (s / 60) + ":" + (s % 60).ToString("00");
        }
    }

    /// <summary>Home activities that pay a little, once a town day each, apart from the chore board (SH-068): making tea at
    /// the stove, and washing up at the sink when the dishes are not today's chore (when they are, the sink ticks the
    /// chore off and pays the chore's coins instead).</summary>
    public static class SidHomeTasks
    {
        public const string Tea = "tea", Dishes = "dishes", Picnic = "picnic";
        public static int Reward(string id) => id == Tea ? SidEconomy.TeaPay : id == Dishes ? SidEconomy.DishesPay : id == Picnic ? SidEconomy.PicnicPay : 0;
        static SidState S => SidSave.State;

        static void Ensure()
        {
            var s = S;
            if (s.homeTasksDone == null) s.homeTasksDone = new List<string>();
            if (s.homeTaskDay != s.day) { s.homeTaskDay = s.day; s.homeTasksDone.Clear(); }
        }

        /// <summary>Paid already today?</summary>
        public static bool Claimed(string id) { if (S == null) return true; Ensure(); return S.homeTasksDone.Contains(id); }

        /// <summary>Pays the activity's coins if it has not paid today; returns what was paid (0: already paid today).</summary>
        public static int Claim(string id)
        {
            if (S == null || Reward(id) <= 0 || Claimed(id)) return 0;
            int pay = Reward(id);
            S.homeTasksDone.Add(id);
            S.coins += pay;
            Debug.Log("home task: " + id + " paid " + pay + " coins");
            try { if (SidGame.I) SidGame.I.SaveNow(false); } catch (Exception e) { Debug.LogException(e); }
            return pay;
        }
    }
}
