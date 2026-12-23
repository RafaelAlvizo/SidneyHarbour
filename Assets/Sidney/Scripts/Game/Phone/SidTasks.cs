using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>The Quests window's two lists (SH-073): <b>Home Tasks</b> are today's chores (<see cref="SidChores"/>: they pay the
    /// moment they are ticked off, as they always have), and <b>Town Tasks</b> are five things to do around Sidney, new every town
    /// day, whose coins are collected with Claim.  A Town Task finished and not claimed is never lost: at the daily reset its coins
    /// move to the rewards that wait at the top of the list.
    /// Progress is told by the places it happens in, through <see cref="Count"/>: the bank (SidBankAccount), the arcade
    /// (SidArcadeMachine), Call My Car (SidCarCall), the jobs (SidJobs); driving is measured here (<see cref="Tick"/>).
    /// Each player's list lives in their own save, so in an online town everyone has their own.</summary>
    public static class SidTasks
    {
        public const string Bank = "bank", Drive = "drive", Arcade = "arcade", Summon = "summon", Job = "job", Bonus = "bonus";
        /// <summary>Paid on top (with Claim Bonus) once every Town Task of the day is done.  Coins are on the scale of the chores.</summary>
        public const int TownBonus = 25;
        /// <summary>Metres that count as one block for the driving task.</summary>
        public const float Block = 120;

        public sealed class Def { public string id, title, icon; public int goal, coins; }
        public static readonly Def[] Town =
        {
            new Def { id = Bank, title = "Go to the bank to claim your reward", icon = "task-bank", goal = 1, coins = 15 },
            new Def { id = Drive, title = "Drive for 2 blocks", icon = "task-car", goal = 2, coins = 15 },
            new Def { id = Arcade, title = "Play 2 different minigames at the arcade", icon = "task-arcade", goal = 2, coins = 30 },
            new Def { id = Summon, title = "Summon your car 2 times", icon = "task-car-green", goal = 2, coins = 10 },
            new Def { id = Job, title = "Finish 2 tasks at a job in town", icon = "task-home", goal = 2, coins = 25 },
        };

        public enum Stage { Open, Ready, Claimed }
        /// <summary>One line of a list, as the window shows it.</summary>
        public sealed class Row
        {
            public string id, title, icon;      // icon: a picture of the phone's set, or null with a chore's own emoji and colour
            public string emoji; public Color color;
            public int progress, goal, coins;
            public Stage stage;
        }

        /// <summary>A task moved on, was claimed, or the day changed.</summary>
        public static event Action Changed;
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { Changed = null; driving = null; }

        static SidState S => SidSave.State;
        static Def Get(string id) => Array.Find(Town, d => d.id == id);
        static int Whole(SidTownTask t, Def d) => Mathf.Clamp(Mathf.FloorToInt(t.progress + 0.0001f), 0, d.goal);

        /// <summary>A new town day brings a fresh list; what was finished and never claimed moves to the waiting rewards.</summary>
        static void Ensure()
        {
            var s = S;
            if (s.townTasks == null) s.townTasks = new List<SidTownTask>();
            if (s.townRewards == null) s.townRewards = new List<SidTownReward>();
            if (s.townTaskDay != s.day)
            {
                if (s.townTaskDay != 0)
                {
                    bool all = true;
                    foreach (var d in Town)
                    {
                        var t = s.townTasks.Find(x => x.id == d.id);
                        bool done = t != null && Whole(t, d) >= d.goal;
                        all &= done;
                        if (done && !t.claimed) Keep(d.id, d.coins);
                    }
                    if (all && !s.townBonusClaimed) Keep(Bonus, TownBonus);
                }
                s.townTaskDay = s.day;
                s.townTasks.Clear();
                s.townBonusClaimed = false;
                foreach (var d in Town) s.townTasks.Add(new SidTownTask { id = d.id });
                Changed?.Invoke();
            }
            foreach (var d in Town) if (!s.townTasks.Exists(x => x.id == d.id)) s.townTasks.Add(new SidTownTask { id = d.id });      // (a list that gained a task in an update)
        }
        static void Keep(string id, int coins)
        {
            var r = S.townRewards.Find(x => x.id == id);
            if (r == null) S.townRewards.Add(r = new SidTownReward { id = id });
            r.times++; r.coins += coins;
        }

        // ------------------------------------------------------------ progress
        /// <summary>Something that counts towards a Town Task happened.  With <paramref name="key"/> each key counts once
        /// ("2 different minigames").</summary>
        public static void Count(string id, string key = null)
        {
            var d = Get(id);
            if (d == null || S == null || !(SidGame.I && SidGame.I.Started) || SidSlideTour.Busy) return;     // (nothing Summer does in the tutorial counts)
            Ensure();
            var t = S.townTasks.Find(x => x.id == id);
            if (Whole(t, d) >= d.goal) return;
            if (key != null)
            {
                if (t.seen == null) t.seen = new List<string>();
                if (t.seen.Contains(key)) return;
                t.seen.Add(key);
            }
            Add(t, d, 1);
        }

        static void Add(SidTownTask t, Def d, float amount)
        {
            int was = Whole(t, d);
            t.progress = Mathf.Min(d.goal, t.progress + amount);
            int now = Whole(t, d);
            if (now == was) return;
            Changed?.Invoke();
            if (now < d.goal) return;
            Debug.Log("town task done: " + d.id);
            SidHUD.I?.Toast("Town Task done: " + d.title + ". Claim your coins in Quests.", SidUI.Gold, 4);
        }

        static SidVehicle driving; static Vector3 last;
        /// <summary>Each frame: the way driven at the wheel.</summary>
        public static void Tick()
        {
            var car = SidVehicle.Driving;
            if (!car || S == null || !(SidGame.I && SidGame.I.Started) || SidSlideTour.Busy) { driving = null; return; }
            var at = car.transform.position; at.y = 0;
            if (car == driving)
            {
                float step = Vector3.Distance(at, last);
                if (step > 0.001f && step < 8)       // (a longer step is the car being set down somewhere, not driven)
                {
                    Ensure();
                    var d = Get(Drive); var t = S.townTasks.Find(x => x.id == Drive);
                    if (t.progress < d.goal) Add(t, d, step / Block);
                }
            }
            driving = car; last = at;
        }

        // ------------------------------------------------------------ the lists
        public static List<Row> HomeRows()
        {
            var rows = new List<Row>();
            if (S == null) return rows;
            foreach (var c in SidChores.Today())
            {
                bool done = SidChores.IsDone(c.id);
                rows.Add(new Row { id = c.id, title = c.title, emoji = c.emoji, color = c.color, goal = 1, progress = done ? 1 : 0, coins = c.coins, stage = done ? Stage.Claimed : Stage.Open });
            }
            return rows;
        }

        /// <summary>The rewards of earlier days first, then today's five.</summary>
        public static List<Row> TownRows()
        {
            var rows = new List<Row>();
            if (S == null) return rows;
            Ensure();
            foreach (var r in S.townRewards)
            {
                var d = Get(r.id);
                string title = r.id == Bonus ? "Town Tasks bonus" : d != null ? d.title : "Town Task";
                rows.Add(new Row { id = "kept:" + r.id, title = title + (r.times > 1 ? " (" + r.times + " earlier days)" : " (earlier)"), icon = d != null ? d.icon : "task-home", goal = 1, progress = 1, coins = r.coins, stage = Stage.Ready });
            }
            foreach (var d in Town)
            {
                var t = S.townTasks.Find(x => x.id == d.id);
                int n = Whole(t, d);
                rows.Add(new Row { id = d.id, title = d.title, icon = d.icon, goal = d.goal, progress = n, coins = d.coins, stage = t.claimed ? Stage.Claimed : n >= d.goal ? Stage.Ready : Stage.Open });
            }
            return rows;
        }

        public static int TownDone { get { if (S == null) return 0; Ensure(); return Town.Count(d => Whole(S.townTasks.Find(x => x.id == d.id), d) >= d.goal); } }
        public static bool BonusReady => S != null && TownDone >= Town.Length && !S.townBonusClaimed;
        public static bool BonusClaimed { get { if (S == null) return false; Ensure(); return S.townBonusClaimed; } }
        /// <summary>Rewards that wait for a Claim.</summary>
        public static int ReadyCount => TownRows().Count(r => r.stage == Stage.Ready) + (BonusReady ? 1 : 0);
        /// <summary>Tasks of both lists still to do today.</summary>
        public static int OpenCount => TownRows().Count(r => r.stage == Stage.Open) + HomeRows().Count(r => r.stage == Stage.Open);

        // ------------------------------------------------------------ claiming
        /// <summary>Pays a finished Town Task (or a waiting reward, "kept:..."), once.  Returns the coins paid (0: nothing to claim).</summary>
        public static int Claim(string id)
        {
            if (S == null || string.IsNullOrEmpty(id)) return 0;
            Ensure();
            if (id.StartsWith("kept:", StringComparison.Ordinal))
            {
                var r = S.townRewards.Find(x => "kept:" + x.id == id);
                if (r == null) return 0;
                S.townRewards.Remove(r);
                return Pay(r.coins, id);
            }
            var d = Get(id); var t = d == null ? null : S.townTasks.Find(x => x.id == id);
            if (t == null || t.claimed || Whole(t, d) < d.goal) return 0;
            t.claimed = true;
            return Pay(d.coins, id);
        }
        public static int ClaimBonus()
        {
            if (!BonusReady) return 0;
            S.townBonusClaimed = true;
            return Pay(TownBonus, Bonus);
        }
        static int Pay(int coins, string id)
        {
            S.coins += coins;
            Debug.Log("town task: " + id + " paid " + coins + " coins");
            Changed?.Invoke();
            try { if (SidGame.I) SidGame.I.SaveNow(false); } catch (Exception e) { Debug.LogException(e); }
            return coins;
        }

        // ------------------------------------------------------------ the day
        /// <summary>Minutes until both lists change: midnight in Sidney, or 7 am on the simulated clock of automated runs.</summary>
        public static int MinutesToReset
        {
            get
            {
                if (S == null) return 0;
                float end = SidWorld.UsesSidneyTime ? 24 * 60 : 31 * 60;
                return Mathf.Max(1, Mathf.CeilToInt(end - S.minutes));
            }
        }
        public static string ResetText { get { int m = MinutesToReset; return "Daily Reset in " + (m >= 60 ? m / 60 + "h " : "") + m % 60 + "m"; } }

        /// <summary>The task the HUD's Quest button names: the one the player picked while it is still to do, else the first left
        /// (in town first).  Null when both lists are done.</summary>
        public static Row Tracked(out bool home)
        {
            home = false;
            if (S == null) return null;
            var town = TownRows(); var chores = HomeRows();
            var pick = town.Find(r => r.id == S.questTracked && r.stage == Stage.Open);
            if (pick != null) return pick;
            pick = chores.Find(r => r.id == S.questTracked && r.stage == Stage.Open);
            if (pick != null) { home = true; return pick; }
            pick = town.Find(r => r.stage == Stage.Open);
            if (pick != null) return pick;
            pick = chores.Find(r => r.stage == Stage.Open);
            home = pick != null;
            return pick;
        }

        /// <summary>Checks: the day turns now.</summary>
        internal static void TestNewDay() { if (S == null) return; Ensure(); S.townTaskDay = -1; Ensure(); }
    }
}
