using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>The town's coin economy in one place (Economy Consistency, Docs/ECONOMY.md).  The anchor is the Department
    /// Store, whose prices the Harbour Office sets (650 to about 20,000 coins, a typical piece of furniture about 3,500): every
    /// reward is sized so active play earns about <see cref="CoinsPerMinute"/> coins a minute, and every other price sits on
    /// the same scale (Woods &amp; Co., food, fabric, seeds and the garden were ten times their old prices; a house costs
    /// more than any single piece of furniture).
    /// <list type="bullet">
    /// <item>Per-activity numbers that live with their own data stay there: each chore's coins (SidChoreCatalog), each
    /// fish's market value (SidData: SidCatalog, its "sell"), a mystery case's coins (MysteryClub/Cases/*.json), house prices
    /// (Resources/sidney_plots.json) and Woods &amp; Co. prices (Resources/sidney_catalog.json).</item>
    /// <item>Job pay defaults to <see cref="OrderPay"/>, <see cref="TaxiPay"/> and <see cref="DeliveryPay"/>;
    /// Resources/sidney_jobs.json and the Harbour Office (sidneyHarbor/live/jobs) can still change it.  Each counter pays its
    /// <see cref="CounterShare"/> of the cashier pay.</item>
    /// <item>Saves from before the rescale (<see cref="SidState.economy"/> 0) get their coins multiplied by
    /// <see cref="LegacyScale"/> once, so savings keep their value (<see cref="Migrate"/>).</item>
    /// </list></summary>
    public static class SidEconomy
    {
        /// <summary>The economy a save is on (SidState.economy).  0 = before the rescale.</summary>
        public const int Version = 1;
        /// <summary>The pace every repeatable reward is sized for: coins per minute of active play (about 5,400 an hour).</summary>
        public const int CoinsPerMinute = 90;
        /// <summary>Old prices were this many times smaller; older saves' coins are multiplied by it once.</summary>
        public const int LegacyScale = 10;

        // ---- a new life
        /// <summary>Coins in the purse of a new game.</summary>
        public const int NewGameCoins = 1000;
        /// <summary>The one-time welcome gift by mail (new accounts; the database rules check the same number).</summary>
        public const int WelcomeCoins = 800;

        // ---- jobs (one finished task; the Harbour Office can override the base pay live)
        // Each pays about CoinsPerMinute for the time a task takes: a department store checkout ~40 s, a coffee bar order
        // ~30 s, a library visit ~22 s, a till served with E ~11 s, a taxi ride ~100 s, a delivery ~80 s (Docs/ECONOMY.md).
        /// <summary>The cashier job's pay (Resources/sidney_jobs.json "cashier", sidneyHarbor/live/jobs): one customer at the
        /// department store's checkout, the longest counter.  The other counters pay their share of it
        /// (<see cref="CounterShare"/>), so a change to the cashier pay moves them all.</summary>
        public const int OrderPay = 45;
        public const int CoffeeOrderPay = 30, LibraryVisitPay = 20, TillPay = 15;
        public const int TaxiPay = 150, DeliveryPay = 120;
        /// <summary>A townsperson's tip (or the library's bonus) for a two- and a three-star order.</summary>
        public const int TipGood = 10, TipGreat = 20;
        /// <summary>A counter's part of the cashier pay: the checkout all of it, the coffee bar, the library desk and the E tills
        /// (the restaurant and bar, the bank, The Stitchery, the arcade) less, as they take less time.</summary>
        public static float CounterShare(string venueId) =>
            venueId == SidDepartmentStore.StoreId ? 1f
            : venueId == SidCoffeeShop.StoreId ? CoffeeOrderPay / (float)OrderPay
            : venueId == SidLibrary.StoreId ? LibraryVisitPay / (float)OrderPay
            : TillPay / (float)OrderPay;

        // ---- home (once a town day each)
        /// <summary>Paid on top of the last chore when all of today's chores are done.</summary>
        public const int ChoresAllDoneBonus = 200;
        /// <summary>The fallback for a chore whose catalogue entry sets no coins.</summary>
        public const int ChoreDefault = 130;
        public const int TeaPay = 70, DishesPay = 100, PicnicPay = 80;

        // ---- the bank's daily bonus (a five-day run)
        public const int BankDaily = 75, BankRunDay = 400;

        // ---- one-time and occasional
        /// <summary>Default for a Mystery Club case that names no coins of its own.</summary>
        public const int MysteryCase = 600;
        /// <summary>Visiting a postcard spot for the first time.</summary>
        public const int Postcard = 75;
        /// <summary>The cozy-home milestones: reaching star k pays k times this, once.</summary>
        public const int CozyStar = 250;
        /// <summary>Seaside Florist's arrangement: base + this many a star.</summary>
        public const int FlowersBase = 60, FlowersPerStar = 40;
        /// <summary>A parking ticket (at most what the purse holds).</summary>
        public const int ParkingTicket = 50;
        /// <summary>The bank transfer quick picks.</summary>
        public static readonly int[] TransferPicks = { 100, 500, 1000, 5000 };

        /// <summary>Bring an older save onto this economy: coins (and transfers still being confirmed, which may come back)
        /// times <see cref="LegacyScale"/>, once.  A new game starts on <see cref="Version"/> and is never scaled.</summary>
        public static void Migrate(SidState s)
        {
            if (s == null || s.economy >= Version) return;
            long coins = (long)s.coins * LegacyScale;
            s.coins = (int)System.Math.Max(0, System.Math.Min(coins, int.MaxValue));
            if (s.bankPending != null)
                foreach (var p in s.bankPending) if (p != null) p.amount = (int)System.Math.Max(0, System.Math.Min((long)p.amount * LegacyScale, int.MaxValue));
            Debug.Log("economy: an older save's coins were scaled x" + LegacyScale + " to " + s.coins + " (economy v" + Version + ")");
            s.economy = Version;
        }

        /// <summary>Minutes of active play at <see cref="CoinsPerMinute"/> to earn a price (for the docs and the audit).</summary>
        public static float MinutesFor(int price) => price <= 0 ? 0 : price / (float)CoinsPerMinute;
    }
}
