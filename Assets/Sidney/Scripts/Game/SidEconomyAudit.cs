using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>Opt-in (-sidneyEconomyAudit &lt;dir&gt; -sidneySaveDir &lt;dir&gt;, optionally -sidneyDeptCatalogFile &lt;json&gt;) checks of
    /// Economy Consistency (Docs/ECONOMY.md): a new life's purse, the one-time rescale of older saves, what a minute of each
    /// activity pays against <see cref="SidEconomy.CoinsPerMinute"/>, the daily rewards, and the prices: the Department
    /// Store's (read from the Harbour Office's catalog like the game does), the houses, Woods &amp; Co., food, the garden and
    /// the checkout's money.  Writes checks.txt and economy.txt (the rate and price tables) to the folder.
    /// <para>The seconds a task takes are the design's estimates for a player who knows the game (the coffee bar's patience
    /// is 20 s + 9 s a step, so a practised order takes about half of it; a fishing catch is aim, approach, one or two
    /// nibbles, a 2.4 to 4.2 s reel and the catch card).  They are listed with the table so a play test can correct them.</para></summary>
    public sealed class SidEconomyAudit : MonoBehaviour
    {
        readonly List<string> lines = new List<string>(), table = new List<string>();
        string folder;
        int failures, errors;
        bool finished;
        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
        SidGame Game => SidGame.I;
        bool Playing => Game && Game.Started && Game.Mode == SidGame.GameMode.Play;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (SidSave.Arg("-sidneyEconomyAudit") != null && SidSave.Arg("-sidneySaveDir") != null)
                new GameObject("Economy checks").AddComponent<SidEconomyAudit>();
        }
        void Awake()
        {
            folder = Path.GetFullPath(SidSave.Arg("-sidneyEconomyAudit"));
            Directory.CreateDirectory(folder);
            Application.logMessageReceived += Log;
            StartCoroutine(Run());
            StartCoroutine(Watchdog());
        }
        void OnDestroy() { Application.logMessageReceived -= Log; }
        void Log(string message, string stack, LogType type)
        {
            if (type != LogType.Error && type != LogType.Exception) return;
            errors++; Write("ERROR " + message);
        }
        void Write(string line) { lines.Add(line); File.WriteAllLines(Path.Combine(folder, "checks.txt"), lines); }
        void Check(bool ok, string label) { if (!ok) failures++; Write((ok ? "PASS " : "FAIL ") + label); }
        void Info(string label) => Write("INFO " + label);
        void Row(string line) { table.Add(line); File.WriteAllLines(Path.Combine(folder, "economy.txt"), table); }
        IEnumerator Until(System.Func<bool> p, float seconds = 30) { float end = Time.realtimeSinceStartup + seconds; while (!p() && Time.realtimeSinceStartup < end) yield return null; }
        IEnumerator Watchdog() { yield return new WaitForSecondsRealtime(180); if (!finished) { Check(false, "the economy checks complete within three minutes"); Finish(); } }
        void Finish()
        {
            if (finished) return;
            finished = true;
            Write("RESULT " + (failures == 0 && errors == 0 ? "PASS" : "FAIL") + " failures=" + failures + " errors=" + errors);
            Application.Quit(failures == 0 && errors == 0 ? 0 : 1);
        }
        static string N(int v) => v.ToString("N0", Inv);
        static string Min(float minutes) => minutes < 90 ? minutes.ToString("0", Inv) + " min" : (minutes / 60f).ToString("0.0", Inv) + " h";

        /// <summary>A fishing session's coins, on average: <paramref name="cycle"/> seconds a catch for the whole session, the
        /// species drawn with the game's own odds (SidFishing.TierWeight, ProgressionAt) at midday.</summary>
        static float FishingSession(float cycle, out float catches)
        {
            float coins = 0; int n = 0;
            for (float t = 0; t + cycle <= SidFishing.SessionSeconds; t += cycle, n++)
            {
                float p = SidFishing.ProgressionAt(t, n);
                var pool = SidFishArt.Species.Select(s => (s.id, w: SidFishing.TierWeight(s.tier, p) * s.weight / 100f)).Where(x => x.w > 0).ToList();
                float sum = pool.Sum(x => x.w);
                coins += pool.Sum(x => x.w / sum * SidFishArt.Coins(x.id));
            }
            catches = n;
            return coins;
        }

        IEnumerator Run()
        {
            yield return new WaitForSecondsRealtime(3);
            Game.NewGame("Economy", new SidLook { modelId = SidLooks.DefaultModel });
            yield return Until(() => Playing, 60);
            Check(Playing, "a new game reaches play");
            if (!Playing) { Finish(); yield break; }
            if (SidTutorial.Busy) { SidTutorial.Abandon(); yield return null; }
            var s = SidSave.State;
            int cpm = SidEconomy.CoinsPerMinute;
            Row("Economy Consistency: what the game pays and charges (SidEconomyAudit, " + System.DateTime.Now.ToString("yyyy-MM-dd HH:mm", Inv) + ")");
            Row("Target pace: " + cpm + " coins a minute of active play (" + N(cpm * 60) + " an hour)");

            // ---------------------------------------------------------------- a new life, and older saves
            Check(s.coins == SidEconomy.NewGameCoins && s.economy == SidEconomy.Version, "a new life starts with " + N(SidEconomy.NewGameCoins) + " coins on economy v" + SidEconomy.Version + " (" + s.coins + ", v" + s.economy + ")");
            var old = new SidState { coins = 1234 };
            old.bankPending.Add(new SidBankPending { id = "audit", to = "x", amount = 50 });
            SidEconomy.Migrate(old);
            Check(old.coins == 12340 && old.bankPending[0].amount == 500 && old.economy == SidEconomy.Version, "an older save's coins (and a transfer still being confirmed) are scaled x" + SidEconomy.LegacyScale + " (" + old.coins + ", " + old.bankPending[0].amount + ")");
            SidEconomy.Migrate(old);
            Check(old.coins == 12340, "and only once (" + old.coins + ")");
            var rich = new SidState { coins = int.MaxValue / 3 }; SidEconomy.Migrate(rich);
            Check(rich.coins == int.MaxValue, "a huge purse is capped, never wraps round (" + rich.coins + ")");
            var fresh = new SidState { economy = SidEconomy.Version, coins = 777 }; SidEconomy.Migrate(fresh);
            Check(fresh.coins == 777, "a save already on this economy is left alone");

            // ---------------------------------------------------------------- what a minute pays
            float tip = SidEconomy.TipGreat * 0.6f + SidEconomy.TipGood * 0.3f;      // most customers leave happy
            var chores = SidChoreCatalog.All;
            float chore = (float)chores.Average(e => e.coins);
            float fishSession = FishingSession(18, out float catches);
            var acts = new List<(string what, float coins, float seconds, string note)>
            {
                ("Department store checkout", SidJobs.CounterPay(SidDepartmentStore.StoreId) + tip, 40, "patience 20 s + 8 s an action; 4 to 8 actions"),
                ("Coffee bar order", SidJobs.CounterPay(SidCoffeeShop.StoreId) + tip, 30, "patience 20 s + 9 s a step; 4 or 5 steps"),
                ("Library desk visit", SidJobs.CounterPay(SidLibrary.StoreId) + tip, 22, "patience 20 s + 8 s a step; 1 to 3 steps"),
                ("Other tills (E to serve)", SidJobs.CounterPay(""), 11, "E, E an item, E; the next customer in 4 to 9 s"),
                ("Taxi ride", SidJobs.PayFor(SidJob.Taxi), 100, "pick up at a stop, drive across town"),
                ("Delivery", SidJobs.PayFor(SidJob.Delivery), 80, "a shop's door to a customer"),
                ("Fishing (a 5-minute session)", fishSession, SidFishing.SessionSeconds, catches.ToString("0", Inv) + " catches at 18 s"),
                ("Chore (5 a day)", chore, 75, "a short minigame; once a day each"),
                ("Tea at the stove (once a day)", SidHomeTasks.Reward(SidHomeTasks.Tea), 45, ""),
                ("Washing up at the sink (once a day)", SidHomeTasks.Reward(SidHomeTasks.Dishes), 60, ""),
            };
            Row("");
            Row("Activity | coins | seconds | coins a minute | timing");
            foreach (var a in acts)
            {
                float rate = a.coins / a.seconds * 60f;
                Row(a.what + " | " + a.coins.ToString("0", Inv) + " | " + a.seconds.ToString("0", Inv) + " | " + rate.ToString("0", Inv) + " | " + a.note);
                Check(rate >= cpm * 0.6f && rate <= cpm * 1.6f, a.what + " pays about the target pace: " + rate.ToString("0", Inv) + " coins a minute (" + (cpm * 0.6f).ToString("0", Inv) + " to " + (cpm * 1.6f).ToString("0", Inv) + ")");
            }
            float fastest = acts.Max(a => a.coins / a.seconds), slowest = acts.Min(a => a.coins / a.seconds);
            Check(fastest / slowest < 2.5f, "no activity pays more than 2.5 times another a minute (" + (fastest / slowest).ToString("0.0", Inv) + "x)");
            Check(chores.All(e => e.coins >= 100 && e.coins <= 200), "every chore pays 100 to 200 coins (" + string.Join(", ", chores.Select(e => e.id + " " + e.coins)) + ")");
            int choreDay = chores.Select(e => e.coins).OrderByDescending(c => c).Take(SidChores.PerDay).Sum() + SidChores.AllDoneBonus;
            Check(choreDay <= 1200 && SidChores.AllDoneBonus >= 100, "a full chore day pays at most " + N(choreDay) + " (the bonus " + SidChores.AllDoneBonus + ")");
            int fishMax = SidFishArt.Species.Max(f => SidFishArt.Coins(f.id)), fishMin = SidFishArt.Species.Min(f => SidFishArt.Coins(f.id));
            Check(fishMax <= SidChoreCatalog.All.Min(e => e.coins), "even the prize fish (" + fishMax + ") pays less than the smallest chore: a catch is quick (" + fishMin + " to " + fishMax + " a fish)");
            int bankRun = (SidBankAccount.RunLength - 1) * SidBankAccount.DailyCoins + SidBankAccount.RunCoins;
            Check(SidBankAccount.DailyCoins == SidEconomy.BankDaily && SidBankAccount.RunCoins == SidEconomy.BankRunDay, "the bank pays " + SidBankAccount.DailyCoins + " a day and " + SidBankAccount.RunCoins + " on day " + SidBankAccount.RunLength + " (" + N(bankRun) + " a run)");
            Check(SidAccount.WelcomeCoins == SidEconomy.WelcomeCoins, "the welcome gift is " + N(SidAccount.WelcomeCoins) + " coins");
            Row("");
            Row("Once a day: chores up to " + N(choreDay) + ", tea " + SidHomeTasks.Reward(SidHomeTasks.Tea) + ", dishes " + SidHomeTasks.Reward(SidHomeTasks.Dishes) + ", picnic " + SidHomeTasks.Reward(SidHomeTasks.Picnic) + ", bank " + SidBankAccount.DailyCoins + " (" + SidBankAccount.RunCoins + " on day " + SidBankAccount.RunLength + ")");
            Row("Once: new game " + N(SidEconomy.NewGameCoins) + ", welcome gift " + N(SidAccount.WelcomeCoins) + ", mystery case " + N(SidEconomy.MysteryCase) + ", postcard " + SidEconomy.Postcard + ", cozy star k: " + SidEconomy.CozyStar + " x k");

            // ---------------------------------------------------------------- the Department Store (the anchor)
            SidDeptCatalogSync.Request(true);
            yield return Until(() => SidDeptCatalog.Sections.SelectMany(x => x.items).Any(i => i.HasPrice) && !SidDeptCatalogSync.Busy, 30);
            var dept = SidDeptCatalog.Sections.SelectMany(x => x.items).Where(i => i.HasPrice && !i.free).ToList();
            Check(dept.Count > 0, "the Department Store's prices reached the game (" + dept.Count + " priced items, " + SidDeptCatalog.CatalogSource + (string.IsNullOrEmpty(SidDeptCatalogSync.Problem) ? "" : ", " + SidDeptCatalogSync.Problem) + ")");
            int furnMax = 0, furnMedian = 0;
            Row("");
            Row("Department Store section | items | cheapest | median | dearest | minutes for cheapest / median / dearest");
            foreach (var g in dept.GroupBy(i => i.section).OrderBy(g => g.Key))
            {
                var p = g.Select(i => i.Cost).OrderBy(v => v).ToList();
                int med = p[p.Count / 2];
                if (g.Key == "furniture") { furnMax = p.Last(); furnMedian = med; }
                Row(g.Key + " | " + p.Count + " | " + N(p.First()) + " | " + N(med) + " | " + N(p.Last()) + " | " + Min(SidEconomy.MinutesFor(p.First())) + " / " + Min(SidEconomy.MinutesFor(med)) + " / " + Min(SidEconomy.MinutesFor(p.Last())));
            }
            if (dept.Count > 0)
            {
                int cheap = dept.Min(i => i.Cost), top = dept.Max(i => i.Cost);
                Check(SidEconomy.MinutesFor(cheap) <= 15, "the cheapest store item (" + N(cheap) + ") takes " + Min(SidEconomy.MinutesFor(cheap)) + " of play");
                Check(furnMedian == 0 || SidEconomy.MinutesFor(furnMedian) <= 60, "a typical piece of furniture (" + N(furnMedian) + ") takes " + Min(SidEconomy.MinutesFor(furnMedian)));
                Check(SidEconomy.MinutesFor(top) <= 8 * 60, "the dearest item (" + N(top) + ") is a goal of " + Min(SidEconomy.MinutesFor(top)) + ", not a lifetime");
                Check(SidEconomy.NewGameCoins + SidAccount.WelcomeCoins >= cheap, "a new player can buy the cheapest item with the starting coins and the welcome gift (" + N(SidEconomy.NewGameCoins + SidAccount.WelcomeCoins) + ")");
            }

            // ---------------------------------------------------------------- houses
            var hs = SidHousing.I;
            var houses = hs ? hs.types.Where(t => t != null && !t.free).OrderBy(t => t.Cost).ToList() : new List<SidHouseType>();
            Check(houses.Count >= 4, "the houses for sale (" + string.Join(", ", houses.Select(t => t.id + " " + N(t.Cost))) + ")");
            Row("");
            Row("House | price | hours of play");
            foreach (var t in houses) Row(t.label + " (" + t.id + ") | " + N(t.Cost) + " | " + (SidEconomy.MinutesFor(t.Cost) / 60f).ToString("0.0", Inv));
            if (houses.Count > 0)
            {
                Check(houses.All(t => t.Cost >= 20000), "every house costs 20,000 coins or more (cheapest " + N(houses[0].Cost) + ")");
                if (furnMax > 0) Check(houses.All(t => t.Cost > furnMax), "every house costs more than the dearest piece of furniture (" + N(furnMax) + ")");
                Check(houses.Where(t => t.lots > 1).All(t => houses.Where(o => o.lots < 2).All(o => t.Cost > o.Cost)), "a two-lot house costs more than any one-lot house");
                Check(hs.Starter != null && hs.CostFor(hs.Starter) == 0, "the welcome deed still makes the first cottage free (" + hs.Starter?.label + ")");
            }

            // ---------------------------------------------------------------- the other prices on the same scale
            var woods = SidCatalog.Items.Values.Where(i => i.furniture && i.price > 0 && i.category != "Garden" && !i.id.StartsWith("dept_")).Select(i => i.price).OrderBy(v => v).ToList();
            Check(woods.Count >= 20 && woods.First() >= 100, "Woods & Co. prices are on the new scale (" + woods.Count + " pieces, " + N(woods.FirstOrDefault()) + " to " + N(woods.LastOrDefault()) + ")");
            if (woods.Count > 0 && furnMedian > 0) Check(woods[woods.Count / 2] <= furnMedian && woods.Last() <= furnMax, "Woods & Co. (median " + N(woods[woods.Count / 2]) + ") is the town's plainer, cheaper furniture next to the store (median " + N(furnMedian) + ")");
            var food = SidCatalog.Items.Values.Where(i => i.category == "Food" && i.price > 0).ToList();
            Check(food.All(i => i.price >= 10 && i.price <= 200), "food costs 10 to 200 (" + N(food.Min(i => i.price)) + " to " + N(food.Max(i => i.price)) + ")");
            var coffee = SidCatalog.Get("coffee");
            Check(coffee != null && coffee.price <= SidJobs.CounterPay(SidCoffeeShop.StoreId) * 2, "a cup of coffee (" + coffee?.price + ") costs about what serving one or two pays");
            Check(SidCoffeeBar.Menu.All(d => d.price == 0 || d.price % 10 == 0) && SidCheckout.Catalog.Where(g => g.drawn).All(g => g.price >= 10 && g.price % 10 == 0),
                "the counters' own prices are on the new scale, in tens (so the checkout's change can always be counted)");
            Check(SidCheckout.Notes.All(n => n % 10 == 0) && SidCheckout.Notes.Min() >= 50, "the checkout's notes are " + string.Join(", ", SidCheckout.Notes));
            var levels = SidGardenRules.Levels;
            Check(levels.Skip(1).All(l => l.price >= 1000), "garden sizes cost " + string.Join(", ", levels.Select(l => N(l.price))));
            Check(SidGardenRules.Planters.All(p => p.price >= 100), "planters cost " + string.Join(", ", SidGardenRules.Planters.Select(p => N(p.price))));
            var seeds = SidCatalog.Items.Values.Where(i => i.category == "Seeds").ToList();
            var crops = SidCatalog.Items.Values.Where(i => i.category == "Harvest").ToList();
            Check(seeds.All(i => i.price >= 50) && crops.All(i => i.sell >= 30), "seeds and harvests moved to the new scale (seeds " + N(seeds.Min(i => i.price)) + " to " + N(seeds.Max(i => i.price)) + ", harvests sell " + N(crops.Min(i => i.sell)) + " to " + N(crops.Max(i => i.sell)) + ")");
            Row("");
            Row("Other prices: Woods & Co. " + N(woods.FirstOrDefault()) + " to " + N(woods.LastOrDefault()) + " (median " + (woods.Count > 0 ? N(woods[woods.Count / 2]) : "-") + "); food " + N(food.Min(i => i.price)) + " to " + N(food.Max(i => i.price))
                + "; garden sizes " + string.Join(" / ", levels.Skip(1).Select(l => N(l.price))) + "; planters " + string.Join(" / ", SidGardenRules.Planters.Select(p => N(p.price))));
            Finish();
        }
    }
}
