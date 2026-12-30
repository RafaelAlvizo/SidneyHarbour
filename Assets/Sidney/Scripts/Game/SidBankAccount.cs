using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using UnityEngine;
using D = System.Collections.Generic.Dictionary<string, object>;

namespace SidneyHarbor.Game
{
    /// <summary>The player's account at the Sidney Harbour Bank, as the ATMs (<see cref="SidAtm"/>) show it:
    /// <list type="bullet">
    /// <item><b>The daily bank bonus</b>: once per calendar day (the player's own date, on the server's clock while signed in)
    /// the ATM pays <see cref="DailyCoins"/> coins; the <see cref="RunLength"/>th day in a row pays <see cref="RunCoins"/>
    /// instead, and the next day starts a new run.  Missing a day starts the run again at day 1.  Kept in the save
    /// (bankStreak, bankLastDay).</item>
    /// <item><b>Recent expenses</b>: <see cref="SidState.Spend"/> records every purchase; the save keeps the last
    /// <see cref="ExpenseLimit"/>.</item>
    /// <item><b>Transfers</b> to another player (online, signed in): the coins leave this purse, and one atomic write puts
    /// them in the other player's bank inbox (sidneyHarbor/bank/&lt;their uid&gt;/inbox/&lt;id&gt;) and a receipt in ours
    /// (bank/&lt;uid&gt;/sent/&lt;id&gt;).  The receiving game watches its inbox, claims each transfer (the rules let exactly
    /// one session claim it), adds the coins to its save and deletes it.  A send whose answer was lost stays pending in
    /// the save and is settled later from the receipt: confirmed, or the coins come back.</item>
    /// </list>
    /// Lives beside <see cref="SidLiveLink"/> (added by its Boot).  The rules are in Docs/firebase/database.rules.json
    /// (bank); see Docs/BANK.md.</summary>
    public class SidBankAccount : MonoBehaviour
    {
        public static SidBankAccount I;
        /// <summary>How many purchases the save (and the ATM) keeps.</summary>
        public const int ExpenseLimit = 8;
        public const int RunLength = 5, DailyCoins = SidEconomy.BankDaily, RunCoins = SidEconomy.BankRunDay;
        /// <summary>The most one transfer can carry (the database rules say the same).</summary>
        public const int MaxTransfer = 100000;

        /// <summary>Something the ATM shows changed: the bonus was collected, coins arrived or a transfer settled.</summary>
        public static event Action Changed;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { I = null; Changed = null; TestToday = 0; TestOpen = false; BonusesCollected = 0; TransfersReceived = 0; sending = false; inFlight.Clear(); handled.Clear(); }

        void Awake() { I = this; }
        void OnDestroy() { if (I == this) I = null; inbox?.Stop(); }

        static void Raise() { try { Changed?.Invoke(); } catch (Exception e) { Debug.LogException(e); } }

        // ------------------------------------------------------------ the daily bank bonus
        /// <summary>Tests pin "today" (days since 1970); 0 = the real date.</summary>
        internal static int TestToday;
        /// <summary>Bonuses collected in this run of the game (tests read it).</summary>
        public static int BonusesCollected { get; private set; }

        /// <summary>A calendar day (the player's local date) as days since 1970.</summary>
        public static int DayOf(long ms) => (int)(DateTimeOffset.FromUnixTimeMilliseconds(ms).ToLocalTime().Date - new DateTime(1970, 1, 1)).TotalDays;
        /// <summary>Today, on the server's clock when it is known (this computer's otherwise).</summary>
        public static int Today => TestToday > 0 ? TestToday : DayOf(SidFirebase.ServerNow);

        /// <summary>Where the five-day run stands.  <see cref="day"/> is the day of the run today counts as (1..5),
        /// <see cref="filled"/> how many days of the run are collected, <see cref="coins"/> what collecting pays now (0
        /// once it's collected today); <see cref="broken"/>: a run was going and a missed day restarted it.</summary>
        public struct Bonus { public bool ready, broken; public int day, filled, coins; }

        /// <summary>The bonus for a save that last collected on <paramref name="lastDay"/> with <paramref name="streak"/>
        /// days into its run (0 after a finished run), on <paramref name="today"/>.</summary>
        public static Bonus BonusFor(int lastDay, int streak, int today)
        {
            streak = Mathf.Clamp(streak, 0, RunLength - 1);
            // a day that went backwards by more than one (a clock that was wrong earlier) doesn't lock the bonus away
            bool ready = lastDay <= 0 || today > lastDay || lastDay > today + 1;
            if (!ready)
            {
                int done = streak == 0 ? RunLength : streak;        // 0 after collecting: the run finished today
                return new Bonus { ready = false, day = done, filled = done, coins = 0 };
            }
            bool continues = lastDay > 0 && lastDay == today - 1;
            int day = continues ? streak + 1 : 1;
            return new Bonus { ready = true, day = day, filled = day - 1, coins = day >= RunLength ? RunCoins : DailyCoins, broken = !continues && streak > 0 };
        }

        public static Bonus TodaysBonus { get { var s = SidSave.State; return s == null ? default : BonusFor(s.bankLastDay, s.bankStreak, Today); } }

        /// <summary>Collect today's bonus into the purse and save.  Returns the coins added (0 when already collected today
        /// or no game is running).</summary>
        public static int CollectBonus()
        {
            var s = SidSave.State; var g = SidGame.I;
            if (s == null || !(g && g.Started)) return 0;
            var b = TodaysBonus;
            if (!b.ready) return 0;
            s.coins += b.coins;
            s.bankStreak = b.day >= RunLength ? 0 : b.day;
            s.bankLastDay = Today;
            SidSave.Save();
            BonusesCollected++;
            SidTasks.Count(SidTasks.Bank);
            Raise();
            return b.coins;
        }

        // ------------------------------------------------------------ transfers
        /// <summary>Transfers received in this run of the game (tests read it).</summary>
        public static int TransfersReceived { get; private set; }
        /// <summary>This run's claim mark on received transfers (another copy of the game has its own).</summary>
        static readonly string RunId = Guid.NewGuid().ToString("N");
        // Ignore outstanding beta transfers. A prefixed UUID still fits the 40-character rule.
        const string TransferPrefix = "launch_";
        static bool sending;
        static readonly HashSet<string> inFlight = new HashSet<string>(), handled = new HashSet<string>();

        /// <summary>The bank audit: show the transfer form without an account (nothing can be sent: there's no token).</summary>
        internal static bool TestOpen;
        /// <summary>Transfers work now: signed in and online, and the account's own town is being played.</summary>
        public static bool CanTransfer => I && TestOpen || I && SidLiveLink.Running && SidGame.I && SidGame.I.Started && !string.IsNullOrEmpty(SidSave.AccountId) && SidSave.AccountId == SidLiveLink.Uid;
        /// <summary>Why transfers can't be used now (null when they can).</summary>
        public static string TransferProblem =>
            CanTransfer ? null
            : SidAccount.Automated ? "Transfers need a player account."
            : !SidAccount.SignedIn ? "Sign in to send and receive coins."
            : SidAccount.Offline || !SidLiveLink.Running ? "You're offline. Transfers need a connection to the Sidney Harbour servers."
            : "Transfers are getting ready. Try again in a moment.";
        public static bool Sending => sending;

        static string Clip(string s, int n) { s = s ?? ""; return s.Length > n ? s.Substring(0, n) : s; }
        static string Coins(int n) => n.ToString("N0", CultureInfo.InvariantCulture) + (n == 1 ? " coin" : " coins");
        static string SentLabel(string toName) => "Sent to " + (string.IsNullOrEmpty(toName) ? "a player" : toName);

        /// <summary>Send <paramref name="amount"/> coins to another player.  done(null) when they're on their way, or a
        /// message for the player.</summary>
        public static void Send(string toUid, string toName, int amount, Action<string> done)
        {
            if (!I) { done?.Invoke("The bank isn't open right now."); return; }
            I.StartCoroutine(I.SendRoutine(toUid, toName, amount, done ?? (_ => { })));
        }

        IEnumerator SendRoutine(string to, string toName, int amount, Action<string> done)
        {
            string me = SidLiveLink.Uid; var s = SidSave.State;
            if (sending) { done("A transfer is already on its way. One moment..."); yield break; }
            if (!CanTransfer) { done(TransferProblem); yield break; }
            if (string.IsNullOrEmpty(to)) { done("Choose who to send coins to."); yield break; }
            if (to == me) { done("That's your own account!"); yield break; }
            if (SidFriends.IsBlocked(to)) { done("You blocked " + toName + ". Unblock them first."); yield break; }
            if (amount < 1) { done("Type how many coins to send."); yield break; }
            if (amount > MaxTransfer) { done("One transfer can carry at most " + Coins(MaxTransfer) + "."); yield break; }
            if (s.coins < amount) { done("You only have " + Coins(s.coins) + "."); yield break; }
            sending = true;
            string token = null, why = null;
            yield return SidAccount.Token((t, e) => { token = t; why = e; });
            if (token == null || !CanTransfer || SidLiveLink.Uid != me) { sending = false; done(why ?? TransferProblem ?? "Please sign in again."); yield break; }
            if (!s.Spend(amount, SentLabel(toName), "Bank transfer")) { sending = false; done("You only have " + Coins(s.coins) + "."); yield break; }

            // the coins leave the purse first and the transfer is remembered as pending, so neither a crash nor a lost
            // answer can make coins out of nothing: SettlePending gives them back if the transfer never landed
            string id = TransferPrefix + Guid.NewGuid().ToString("N");
            s.bankPending.Add(new SidBankPending { id = id, to = to, toName = Clip(toName, SidNametag.Max), amount = amount });
            SidSave.Save();
            inFlight.Add(id);
            // paths inside a multi-path write are JSON keys, not URLs: account ids are plain letters and digits
            var patch = new D
            {
                { "bank/" + to + "/inbox/" + id, new D { { "from", me }, { "fromName", Clip(SidAccount.Nametag, SidNametag.Max) }, { "amount", amount }, { "at", SidFirebase.ServerTime } } },
                { "bank/" + me + "/sent/" + id, new D { { "to", to }, { "toName", Clip(toName, SidNametag.Max) }, { "amount", amount }, { "at", SidFirebase.ServerTime } } },
            };
            SidFirebase.Reply r = null;
            yield return SidFirebase.Db("PATCH", "", token, patch, x => r = x);
            string answer;
            if (r.Ok) { Settle(id, true); answer = null; }
            else if (r.Network)
            {
                bool? landed = null;
                yield return Receipt(me, id, token, x => landed = x);
                if (landed == true) { Settle(id, true); answer = null; }
                else if (landed == false) { Settle(id, false); answer = SidFirebase.Friendly(r) + " Your coins are back in your purse."; }
                else answer = "The connection dropped while sending. If the coins didn't arrive, they come back to your purse by themselves.";
            }
            else
            {
                Settle(id, false);
                if (r.error == "PERMISSION_DENIED") Debug.LogWarning("bank: transfer refused by the database (blocked, restricted, or the bank rules aren't published: Docs/firebase/database.rules.json)");
                answer = r.error == "PERMISSION_DENIED"
                    ? (SidModeration.BlockedMessage ?? (string.IsNullOrEmpty(toName) ? "That player" : toName) + " can't receive coins from you right now.") + " Your coins are back in your purse."
                    : SidFirebase.Friendly(r) + " Your coins are back in your purse.";
            }
            inFlight.Remove(id);
            sending = false;
            Raise();
            done(answer);
        }

        /// <summary>Is our receipt of transfer <paramref name="id"/> on the server?  true / false, or null when it can't be told.</summary>
        static IEnumerator Receipt(string me, string id, string token, Action<bool?> done)
        {
            SidFirebase.Reply r = null;
            yield return SidFirebase.Db("GET", "bank/" + SidFirebase.Seg(me) + "/sent/" + SidFirebase.Seg(id), token, null, x => r = x);
            done(r != null && r.Ok ? r.Value != null : (bool?)null);
        }

        /// <summary>A pending transfer is settled: it landed (forget it), or it didn't (the coins come back).</summary>
        static void Settle(string id, bool landed)
        {
            var s = SidSave.State; if (s == null) return;
            var p = s.bankPending.Find(x => x.id == id);
            if (p == null) return;
            s.bankPending.Remove(p);
            if (!landed) s.Refund(p.amount, SentLabel(p.toName));
            SidSave.Save();
        }

        float nextSettle;
        bool settling, receiving, receiveAgain;
        SidDbWatch inbox;
        string watching;

        void Update()
        {
            // the inbox is watched for the signed-in account; it is read into the save only while that account's town is open
            string uid = SidLiveLink.Running ? SidLiveLink.Uid : null;
            if (uid != watching)
            {
                inbox?.Stop(); inbox = null; watching = uid; handled.Clear();
                if (uid != null) { inbox = new SidDbWatch(this, "bank/" + uid + "/inbox", 30); inbox.Changed += () => receiveAgain = true; inbox.Start(); }
            }
            if (!CanTransfer) return;
            if (receiveAgain && !receiving) { receiveAgain = false; StartCoroutine(Receive()); }
            if (!settling && Time.unscaledTime >= nextSettle && SidSave.State.bankPending.Count > 0) StartCoroutine(SettlePending());
        }

        /// <summary>Look again now (the ATM opening).</summary>
        public static void Refresh()
        {
            if (!I) return;
            I.nextSettle = 0;
            if (I.inbox != null && CanTransfer) I.StartCoroutine(I.RefreshInbox());
        }
        IEnumerator RefreshInbox() { yield return inbox?.Refresh(); receiveAgain = true; }

        /// <summary>Transfers whose answer was lost: the receipt says whether they landed.</summary>
        IEnumerator SettlePending()
        {
            settling = true; nextSettle = Time.unscaledTime + 30;
            string me = SidLiveLink.Uid, token = null;
            yield return SidAccount.Token((t, e) => token = t);
            foreach (var p in SidSave.State.bankPending.ToList())
            {
                if (token == null || !CanTransfer || SidLiveLink.Uid != me) break;
                if (inFlight.Contains(p.id)) continue;
                bool? landed = null;
                yield return Receipt(me, p.id, token, x => landed = x);
                if (landed == null || inFlight.Contains(p.id)) continue;
                Settle(p.id, landed.Value);
                if (landed == false) SidHUD.I?.Toast("Your transfer of " + Coins(p.amount) + " to " + p.toName + " didn't go through. The coins are back in your purse.", SidUI.Coral, 6);
                Raise();
            }
            settling = false;
        }

        /// <summary>Claim each transfer in the inbox (only one session can), add it to the save, then remove it.</summary>
        IEnumerator Receive()
        {
            receiving = true;
            string me = SidLiveLink.Uid, token = null;
            var box = inbox?.Value as D;
            if (box != null && box.Count > 0) yield return SidAccount.Token((t, e) => token = t);
            if (box != null && token != null)
            {
                foreach (var kv in box.ToList())
                {
                    if (!CanTransfer || SidLiveLink.Uid != me) break;
                    string id = kv.Key; var e = kv.Value as D;
                    if (e == null || !id.StartsWith(TransferPrefix, StringComparison.Ordinal) || handled.Contains(id)) continue;
                    string path = "bank/" + SidFirebase.Seg(me) + "/inbox/" + SidFirebase.Seg(id);
                    var claim = e.D("claim");
                    if (claim != null)
                    {
                        // another copy of the game has it (or this one, before a lost delete): tidy up once it's old
                        bool ours = claim.S("by") == RunId, old = claim.TryGetValue("at", out var at) && at is double ms && SidFirebase.ServerNow - ms > 10 * 60 * 1000;
                        if (ours || old) { handled.Add(id); yield return SidFirebase.Db("DELETE", path, token, null, x => { }); }
                        continue;
                    }
                    int amount = e.TryGetValue("amount", out var a) && a is double ad ? (int)Math.Min(MaxTransfer, Math.Max(0, Math.Floor(ad))) : 0;
                    if (amount <= 0) { handled.Add(id); yield return SidFirebase.Db("DELETE", path, token, null, x => { }); continue; }

                    SidFirebase.Reply r = null;
                    yield return SidFirebase.Db("PUT", path + "/claim", token, new D { { "by", RunId }, { "at", SidFirebase.ServerTime } }, x => r = x);
                    bool mine = r.Ok;
                    if (r.Network)
                    {
                        // the claim may have landed before the connection dropped: it's ours if our mark is there
                        SidFirebase.Reply check = null;
                        yield return SidFirebase.Db("GET", path + "/claim/by", token, null, x => check = x);
                        if (check == null || !check.Ok) continue;             // try again on the next change or refresh
                        mine = check.Value as string == RunId;
                    }
                    handled.Add(id);
                    if (!mine) continue;                                      // another session claimed it
                    if (!CanTransfer || SidLiveLink.Uid != me) { Debug.LogWarning("bank: a claimed transfer couldn't reach the save"); break; }
                    var s = SidSave.State;
                    s.coins += amount;
                    SidSave.Save();
                    TransfersReceived++;
                    string from = e.S("fromName"); if (string.IsNullOrEmpty(from)) from = "A player";
                    string line = from + " sent you " + Coins(amount) + "!";
                    SidAudio.Play("coin", 0.8f, true);
                    SidHUD.I?.Toast(line, SidUI.Gold, 6);
                    SidChat.Note(line);
                    Raise();
                    yield return SidFirebase.Db("DELETE", path, token, null, x => { });
                }
            }
            receiving = false;
        }

        /// <summary>Find players to send coins to: nametags starting with <paramref name="text"/> (with friends loaded),
        /// or the exact nametag.  done(players, null) or done(null, why).</summary>
        public static void Find(string text, Action<List<SidFriends.Person>, string> done)
        {
            if (SidFriends.Available) { SidFriends.Search(text, done); return; }
            if (!I || !CanTransfer) { done(null, TransferProblem); return; }
            I.StartCoroutine(I.FindExact(text, done));
        }
        IEnumerator FindExact(string text, Action<List<SidFriends.Person>, string> done)
        {
            var clean = SidNametag.Clean(text);
            if (clean.Length < SidNametag.Min) { done(null, "Type their whole nametag."); yield break; }
            string token = null;
            yield return SidAccount.Token((t, e) => token = t);
            SidFirebase.Reply r = null;
            yield return SidFirebase.Db("GET", "nametags/" + SidFirebase.Seg(SidNametag.Key(clean)), token, null, x => r = x);
            if (!r.Ok) { done(null, SidFirebase.Friendly(r)); yield break; }
            var found = new List<SidFriends.Person>();
            if (r.Value is D d && !string.IsNullOrEmpty(d.S("uid")) && d.S("uid") != SidLiveLink.Uid) found.Add(new SidFriends.Person { uid = d.S("uid"), name = d.S("name") });
            done(found, null);
        }
    }
}
