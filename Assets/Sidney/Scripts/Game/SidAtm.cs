using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace SidneyHarbor.Game
{
    /// <summary>The bank's ATM screen: one full-screen page, opened with E at either ATM in the Sidney Harbour Bank
    /// (<see cref="SidBank"/>).  A navy top bar with the bank's name, a welcome and the round close button; then three
    /// columns:
    /// <list type="bullet">
    /// <item>the <b>current balance</b> (the purse, live) with the account holder, and the <b>daily bank bonus</b>: five day
    /// tokens (10, 10, 10, 10, 50 coins), where today's run stands and the Collect button (<see cref="SidBankAccount.CollectBonus"/>);</item>
    /// <item><b>recent expenses</b>: the last eight purchases (and coins sent), newest first;</item>
    /// <item><b>transfer coins</b> to another player: pick a friend or find a nametag, type an amount (or a quick amount), Send,
    /// confirm.  Needs a signed-in, online account; otherwise the column says why.</item>
    /// </list>
    /// A footer with Esc, the connection line and Done.  It goes on the window stack (<see cref="SidWindows.Push"/>), so the
    /// game is in Window mode while it's open; Esc, the cross or Done close it.</summary>
    public sealed class SidAtm : MonoBehaviour
    {
        public static SidAtm Current { get; private set; }
        public static bool IsOpen => Current && Current.root;

        // the bank's palette: navy and brass on warm paper
        static readonly Color Navy = SidUI.Hex("#2F4268"), NavyDeep = SidUI.Hex("#22314F"), Brass = SidUI.Hex("#E3B04B"), PageBg = SidUI.Hex("#F2ECE1"),
            CardBg = SidUI.Hex("#FFFDF8"), RowBg = SidUI.Hex("#F8F1E6"), Spent = SidUI.Hex("#D9604A"), Muted = SidUI.Hex("#A09083"), Upcoming = SidUI.Hex("#EFE5D4");
        const float LeftW = 500, RightW = 580;

        GameObject root;
        bool closing;
        bool remote;                // opened from the phone's Wallet: the daily bonus is collected at the bank itself
        Text balanceText, bonusStatus, connectionText;
        Button collectButton, sendButton, closeButton, crossButton;
        RectTransform dayRow, expenseList, transferBody;
        int shownCoins = int.MinValue, shownDay = -1;
        string shownExpenses, collectedNote;
        bool shownTransfersOn;

        // the transfer form
        SidFriends.Person recipient;
        List<SidFriends.Person> results;
        string query = "", amountText = "", searchNote = "", sendNote = "";
        bool searching, sendOk;

        /// <summary>Open the ATM screen (null when one is already open or no game is running).  <paramref name="remote"/>: from the
        /// phone's Wallet (Send), away from the bank: everything works but collecting the daily bonus, which waits at the bank.</summary>
        public static SidAtm Open(bool remote = false)
        {
            if (IsOpen || !SidGame.I || !SidGame.I.Started || SidSave.State == null) return null;
            var bg = SidUI.Panel(SidUI.RootRT, PageBg, null, "Bank ATM"); bg.sprite = null; bg.raycastTarget = true;
            var rt = ((RectTransform)bg.transform).Fill(); rt.SetAsLastSibling();
            var atm = bg.gameObject.AddComponent<SidAtm>();
            atm.root = bg.gameObject; Current = atm; atm.remote = remote;
            atm.Build(rt);
            SidWindows.Push(bg.gameObject, atm.OnClosed);
            SidAudio.Play("ui_open", 0.5f, true);
            SidBankAccount.Changed += atm.OnBankChanged;
            SidBankAccount.Refresh();
            return atm;
        }

        /// <summary>Close the open ATM screen (the same as Done).</summary>
        public static void CloseCurrent() { if (IsOpen) Current.Close(); }

        public void Close()
        {
            if (closing || !root) return;
            if (SidWindows.IsTracked(root)) SidWindows.CloseTop();
            else { OnClosed(); Destroy(root); }
        }

        void OnClosed()
        {
            closing = true;
            SidBankAccount.Changed -= OnBankChanged;
            if (Current == this) Current = null;
            SidAudio.Play("pop", 0.35f, true);
        }

        void OnDestroy() { SidBankAccount.Changed -= OnBankChanged; if (Current == this) Current = null; }

        void OnBankChanged()
        {
            if (closing || !root) return;
            RefreshBalance(); RefreshBonus(); RefreshExpenses();
        }

        void Update()
        {
            if (closing || !root || SidSave.State == null) return;
            if (SidSave.State.coins != shownCoins) { RefreshBalance(); if (!SidBankAccount.Sending) RefreshSendButton(); }
            if (Time.frameCount % 30 != 0) return;
            if (SidBankAccount.Today != shownDay) { collectedNote = null; RefreshBonus(); }
            if (ExpenseSignature() != shownExpenses) RefreshExpenses();
            bool on = SidBankAccount.TransferProblem == null;
            if (on != shownTransfersOn) ShowTransfer();
            RefreshConnection();
        }

        static string Holder => SidAccount.SignedIn && !string.IsNullOrEmpty(SidAccount.Nametag) ? SidAccount.Nametag : SidSave.Settings.playerName;
        static string Coins(int n) => n.ToString("N0", CultureInfo.InvariantCulture) + (n == 1 ? " coin" : " coins");

        // ------------------------------------------------------------------ the page
        void Build(RectTransform page)
        {
            // ---- top bar: the bank, the screen, a welcome, the cross
            var bar = SidUI.Panel(page, Navy, null, "Top bar"); bar.sprite = null;
            ((RectTransform)bar.transform).Place(new Vector2(0, 1), new Vector2(1, 1), new Vector2(0, -96), Vector2.zero);
            var rule = SidUI.Panel(bar.transform, Brass, null, "Rule"); rule.sprite = null;
            ((RectTransform)rule.transform).Place(Vector2.zero, new Vector2(1, 0), Vector2.zero, new Vector2(0, 4));
            var badge = SidUI.Panel(bar.transform, Brass, SidUI.Circle, "Bank badge");
            ((RectTransform)badge.transform).At(new Vector2(0, 0.5f), new Vector2(48, 2), new Vector2(60, 60));
            SidUI.Label(badge.transform, "SH", 22, SidUI.Heavy, NavyDeep, TextAnchor.MiddleCenter, "Badge letters").rectTransform.Fill();
            SidUI.Label(bar.transform, SidBank.VenueName, 30, SidUI.Heavy, Color.white, TextAnchor.LowerLeft, "Bank name")
                .rectTransform.Place(new Vector2(0, 0.5f), new Vector2(0, 1), new Vector2(124, -4), new Vector2(760, -8));
            SidUI.Label(bar.transform, "ATM  ·  Your account", 19, SidUI.Bold, new Color(1, 1, 1, 0.72f), TextAnchor.UpperLeft, "Screen name")
                .rectTransform.Place(Vector2.zero, new Vector2(0, 0.5f), new Vector2(126, 8), new Vector2(760, 0));
            var hello = SidUI.Label(bar.transform, "Welcome, " + Holder, 23, SidUI.Heavy, Color.white, TextAnchor.MiddleRight, "Welcome");
            hello.supportRichText = false;
            hello.rectTransform.Place(new Vector2(1, 0), new Vector2(1, 1), new Vector2(-760, 4), new Vector2(-126, 0));
            crossButton = SidUI.CloseButton(bar.transform, Close, 52); crossButton.name = "Button Close (cross)";
            ((RectTransform)crossButton.transform).At(new Vector2(1, 0.5f), new Vector2(-48, 2), new Vector2(52, 52));

            // ---- three columns
            var cols = SidUI.HStack(page, 28, 0, TextAnchor.UpperLeft, true); cols.name = "Columns";
            cols.Place(Vector2.zero, Vector2.one, new Vector2(56, 100), new Vector2(-56, -124));
            var left = SidUI.New("Account", cols); left.Size(LeftW, 0);
            var mid = Card(cols, "Recent expenses", "Your last " + SidBankAccount.ExpenseLimit + " purchases, newest first.", out var midBody);
            mid.Flex(1, 1); var midLe = mid.GetComponent<LayoutElement>(); midLe.minWidth = 380;
            var right = Card(cols, "Transfer coins", "Send coins from your purse to another player.", out transferBody);
            right.Size(RightW, 0);

            BuildBalance(left);
            BuildBonus(left);
            var view = SidUI.Scroll(midBody, out expenseList); view.Fill(); view.name = "Expenses view";
            var v = expenseList.gameObject.AddComponent<VerticalLayoutGroup>(); v.spacing = 10; v.childControlWidth = v.childControlHeight = true; v.childForceExpandWidth = true; v.childForceExpandHeight = false;
            v.padding = new RectOffset(0, 6, 2, 8);
            SidUI.Fit(expenseList);

            // ---- footer: Esc, the connection, Done
            var hint = SidUI.KeyHint(page, "Esc", "Leave the ATM", 19);
            hint.At(new Vector2(0, 0), new Vector2(56, 30), new Vector2(330, 40));
            connectionText = SidUI.Label(page, "", 19, SidUI.Body, SidUI.InkSoft, TextAnchor.MiddleCenter, "Connection");
            connectionText.rectTransform.At(new Vector2(0.5f, 0), new Vector2(0, 30), new Vector2(900, 40));
            closeButton = SidUI.Button(page, "Done", Close, SidUI.Style.Primary, 23, 200, 54);
            closeButton.name = "Button Done";
            ((RectTransform)closeButton.transform).At(new Vector2(1, 0), new Vector2(-56, 24), new Vector2(200, 54));

            RefreshBalance(); RefreshBonus(); RefreshExpenses(); ShowTransfer(); RefreshConnection();
        }

        /// <summary>A cream card with a title and a line under it; <paramref name="body"/> is the space below them.</summary>
        static RectTransform Card(Transform parent, string title, string sub, out RectTransform body)
        {
            var card = SidUI.Panel(parent, CardBg, SidUI.RoundLg, "Card " + title); Lift(card);
            var r = (RectTransform)card.transform;
            SidUI.Label(r, title, 30, SidUI.Heavy, SidUI.Ink, TextAnchor.UpperLeft, "Title").rectTransform.Place(new Vector2(0, 1), new Vector2(1, 1), new Vector2(30, -70), new Vector2(-30, -26));
            var s = SidUI.Label(r, sub, 19, SidUI.Body, SidUI.InkSoft, TextAnchor.UpperLeft, "Subtitle");
            s.rectTransform.Place(new Vector2(0, 1), new Vector2(1, 1), new Vector2(31, -104), new Vector2(-30, -72));
            s.verticalOverflow = VerticalWrapMode.Truncate;
            body = SidUI.New("Body", r); body.Place(Vector2.zero, Vector2.one, new Vector2(26, 26), new Vector2(-26, -118));
            return r;
        }

        // ------------------------------------------------------------------ balance
        void BuildBalance(RectTransform col)
        {
            var bal = SidUI.Panel(col, Navy, SidUI.RoundLg, "Balance"); Lift(bal);
            var br = ((RectTransform)bal.transform).Place(new Vector2(0, 1), new Vector2(1, 1), new Vector2(0, -280), Vector2.zero);
            SidUI.Label(br, "Current balance", 22, SidUI.Bold, new Color(1, 1, 1, 0.78f), TextAnchor.UpperLeft, "Balance caption")
                .rectTransform.Place(new Vector2(0, 1), new Vector2(1, 1), new Vector2(34, -62), new Vector2(-34, -26));
            balanceText = SidUI.Label(br, "", 74, SidUI.Heavy, Color.white, TextAnchor.MiddleLeft, "Balance");
            balanceText.rectTransform.Place(new Vector2(0, 1), new Vector2(1, 1), new Vector2(32, -146), new Vector2(-34, -60));
            balanceText.horizontalOverflow = HorizontalWrapMode.Wrap; balanceText.verticalOverflow = VerticalWrapMode.Truncate;
            balanceText.resizeTextForBestFit = true; balanceText.resizeTextMinSize = 36; balanceText.resizeTextMaxSize = 74;
            SidUI.Label(br, "coins in your purse", 22, SidUI.Heavy, Brass, TextAnchor.UpperLeft, "Balance unit")
                .rectTransform.Place(new Vector2(0, 1), new Vector2(1, 1), new Vector2(35, -180), new Vector2(-34, -146));
            var line = SidUI.Panel(br, new Color(1, 1, 1, 0.16f), null, "Rule"); line.sprite = null;
            ((RectTransform)line.transform).Place(Vector2.zero, new Vector2(1, 0), new Vector2(34, 86), new Vector2(-34, 88));
            SidUI.Label(br, "Account holder", 17, SidUI.Bold, new Color(1, 1, 1, 0.66f), TextAnchor.LowerLeft, "Holder caption")
                .rectTransform.Place(Vector2.zero, new Vector2(0.62f, 0), new Vector2(34, 50), new Vector2(0, 76));
            var holder = SidUI.Label(br, Holder, 24, SidUI.Heavy, Color.white, TextAnchor.UpperLeft, "Holder");
            holder.supportRichText = false; holder.verticalOverflow = VerticalWrapMode.Truncate;
            holder.rectTransform.Place(Vector2.zero, new Vector2(0.62f, 0), new Vector2(34, 14), new Vector2(0, 50));
            SidUI.Label(br, "Account no.", 17, SidUI.Bold, new Color(1, 1, 1, 0.66f), TextAnchor.LowerRight, "Number caption")
                .rectTransform.Place(new Vector2(0.62f, 0), new Vector2(1, 0), new Vector2(0, 50), new Vector2(-34, 76));
            SidUI.Label(br, "·· " + AccountNumber(), 24, SidUI.Heavy, Brass, TextAnchor.UpperRight, "Number")
                .rectTransform.Place(new Vector2(0.62f, 0), new Vector2(1, 0), new Vector2(0, 14), new Vector2(-34, 50));
        }

        /// <summary>Four digits that stay the same for an account (or this computer's player without one).</summary>
        static string AccountNumber()
        {
            string key = SidAccount.SignedIn && !string.IsNullOrEmpty(SidAccount.Uid) ? SidAccount.Uid : SidSave.Settings.PlayerId;
            int h = 17; foreach (char c in key ?? "") h = unchecked(h * 31 + c);
            return ((h & 0x7fffffff) % 9000 + 1000).ToString(CultureInfo.InvariantCulture);
        }

        void RefreshBalance()
        {
            if (!balanceText) return;
            shownCoins = SidSave.State.coins;
            balanceText.text = shownCoins.ToString("N0", CultureInfo.InvariantCulture);
        }

        // ------------------------------------------------------------------ the daily bank bonus
        void BuildBonus(RectTransform col)
        {
            var card = SidUI.Panel(col, CardBg, SidUI.RoundLg, "Daily bonus"); Lift(card);
            var r = ((RectTransform)card.transform).Place(Vector2.zero, Vector2.one, Vector2.zero, new Vector2(0, -304));
            SidUI.Label(r, "Daily bank bonus", 30, SidUI.Heavy, SidUI.Ink, TextAnchor.UpperLeft, "Title").rectTransform.Place(new Vector2(0, 1), new Vector2(1, 1), new Vector2(30, -70), new Vector2(-30, -26));
            var sub = SidUI.Label(r, "Visit the bank every day: " + SidBankAccount.DailyCoins + " coins a day, and " + SidBankAccount.RunCoins + " on the " + Ordinal(SidBankAccount.RunLength) + " day in a row.", 19, SidUI.Body, SidUI.InkSoft, TextAnchor.UpperLeft, "Subtitle");
            sub.rectTransform.Place(new Vector2(0, 1), new Vector2(1, 1), new Vector2(31, -128), new Vector2(-30, -72));
            dayRow = SidUI.New("Days", r); dayRow.Place(new Vector2(0, 1), new Vector2(1, 1), new Vector2(22, -276), new Vector2(-22, -142));
            var h = dayRow.gameObject.AddComponent<HorizontalLayoutGroup>(); h.spacing = 6; h.childAlignment = TextAnchor.UpperCenter;
            h.childControlWidth = h.childControlHeight = true; h.childForceExpandWidth = h.childForceExpandHeight = true;
            bonusStatus = SidUI.Label(r, "", 21, SidUI.Bold, SidUI.Ink, TextAnchor.UpperCenter, "Bonus status");
            bonusStatus.rectTransform.Place(Vector2.zero, new Vector2(1, 1), new Vector2(30, 112), new Vector2(-30, -292));
            bonusStatus.verticalOverflow = VerticalWrapMode.Truncate;
            collectButton = SidUI.Button(r, "Collect", Collect, SidUI.Style.Primary, 27, LeftW - 60, 70);
            collectButton.name = "Button Collect";
            ((RectTransform)collectButton.transform).Place(Vector2.zero, new Vector2(1, 0), new Vector2(30, 28), new Vector2(-30, 98));
        }

        static string Ordinal(int n) => n == 1 ? "first" : n == 2 ? "second" : n == 3 ? "third" : n == 4 ? "fourth" : n == 5 ? "fifth" : n + "th";

        void RefreshBonus()
        {
            if (!dayRow) return;
            shownDay = SidBankAccount.Today;
            var b = SidBankAccount.TodaysBonus;
            SidUI.Clear(dayRow);
            for (int i = 1; i <= SidBankAccount.RunLength; i++)
            {
                bool done = i <= b.filled, today = b.ready && i == b.day, big = i == SidBankAccount.RunLength;
                var cell = SidUI.New("Day " + i, dayRow);
                var disc = SidUI.Panel(cell, done ? SidUI.Sage : today ? Brass : Upcoming, SidUI.Circle, "Token");
                ((RectTransform)disc.transform).At(new Vector2(0.5f, 1), new Vector2(0, -4), new Vector2(big ? 82 : 72, big ? 82 : 72));
                if (today) { var ring = disc.gameObject.AddComponent<Outline>(); ring.effectColor = new Color(0.55f, 0.38f, 0.05f, 0.45f); ring.effectDistance = new Vector2(2, -2); }
                var amt = SidUI.Label(disc.transform, (big ? SidBankAccount.RunCoins : SidBankAccount.DailyCoins).ToString(CultureInfo.InvariantCulture), big ? 28 : 25, SidUI.Heavy,
                    done || today ? Color.white : SidUI.InkSoft, TextAnchor.MiddleCenter, "Amount");
                amt.rectTransform.Fill();
                var cap = SidUI.Label(cell, today ? "Today" : "Day " + i, 18, today ? SidUI.Heavy : SidUI.Bold, today ? SidUI.Ink : Muted, TextAnchor.UpperCenter, "Caption");
                cap.rectTransform.Place(Vector2.zero, new Vector2(1, 0), new Vector2(-4, 0), new Vector2(4, 32));
            }
            string status;
            if (b.ready)
                status = (b.broken ? "You missed a day, so a new run begins. " : "")
                    + "Day " + b.day + " of " + SidBankAccount.RunLength + ": collect " + Coins(b.coins) + " today" + (b.day == SidBankAccount.RunLength ? ". The big one!" : ".");
            else if (collectedNote != null) status = collectedNote;
            else if (b.filled >= SidBankAccount.RunLength) status = "Run complete! A new run starts tomorrow.";
            else status = "Collected today. Come back tomorrow for day " + (b.filled + 1) + (b.filled + 1 == SidBankAccount.RunLength ? " and " + Coins(SidBankAccount.RunCoins) + "!" : ".");
            bonusStatus.text = status;
            bonusStatus.color = b.ready ? SidUI.Ink : SidUI.SageDark;
            if (remote && b.ready) { status = "Today's " + Coins(b.coins) + " wait at the Harbour Bank ATM: collect them there."; bonusStatus.text = status; }
            Ready(collectButton, b.ready && !remote);
            SidUI.SetLabel(collectButton, remote && b.ready ? "Collect at the bank" : b.ready ? "Collect " + Coins(b.coins) : "Come back tomorrow");
        }

        void Collect()
        {
            if (remote) return;
            var before = SidBankAccount.TodaysBonus;
            int got = SidBankAccount.CollectBonus();
            if (got <= 0) { SidAudio.Play("ui_error", 0.45f, true); RefreshBonus(); return; }
            SidAudio.Play("coin", 0.85f, true);
            collectedNote = before.day >= SidBankAccount.RunLength
                ? "+" + Coins(got) + "! You finished a " + SidBankAccount.RunLength + "-day run. A new one starts tomorrow."
                : "+" + Coins(got) + "! Come back tomorrow for day " + (before.day + 1) + (before.day + 1 == SidBankAccount.RunLength ? " and " + Coins(SidBankAccount.RunCoins) + "." : ".");
            RefreshBalance(); RefreshBonus();
        }

        // ------------------------------------------------------------------ recent expenses
        string ExpenseSignature()
        {
            var e = SidSave.State.expenses;
            return e == null || e.Count == 0 ? "0" : e.Count + ":" + e[0].at + ":" + e[0].amount;
        }

        void RefreshExpenses()
        {
            if (!expenseList) return;
            shownExpenses = ExpenseSignature();
            SidUI.Clear(expenseList);
            var list = (SidSave.State.expenses ?? new List<SidExpense>()).Where(x => x != null).Take(SidBankAccount.ExpenseLimit).ToList();
            if (list.Count == 0)
            {
                var empty = SidUI.New("No expenses", expenseList); empty.Size(0, 220);
                SidUI.Label(empty, "No purchases yet", 30, SidUI.Heavy, SidUI.Ink, TextAnchor.LowerCenter, "Empty title").rectTransform.Place(new Vector2(0, 0.5f), Vector2.one, new Vector2(0, 6), Vector2.zero);
                SidUI.Label(empty, "What you buy around town shows up here.", 21, SidUI.Body, SidUI.InkSoft, TextAnchor.UpperCenter, "Empty note").rectTransform.Place(Vector2.zero, new Vector2(1, 0.5f), Vector2.zero, new Vector2(0, -6));
                return;
            }
            foreach (var e in list)
            {
                var row = SidUI.Panel(expenseList, RowBg, SidUI.Round, "Expense"); var rr = (RectTransform)row.transform; rr.Size(0, 80);
                string where = string.IsNullOrEmpty(e.where) ? "Purchase" : e.where;
                var disc = SidUI.Monogram(rr, where, 50, SidUI.SoftTint(where));
                ((RectTransform)disc.transform).At(new Vector2(0, 0.5f), new Vector2(16, 0), new Vector2(50, 50));
                var what = SidUI.Label(rr, string.IsNullOrEmpty(e.what) ? where : e.what, 22, SidUI.Heavy, SidUI.Ink, TextAnchor.LowerLeft, "What");
                what.supportRichText = false; what.horizontalOverflow = HorizontalWrapMode.Wrap; what.verticalOverflow = VerticalWrapMode.Truncate;
                what.rectTransform.Place(new Vector2(0, 0.5f), new Vector2(1, 1), new Vector2(82, 0), new Vector2(-170, -8));
                var meta = SidUI.Label(rr, where + "  ·  " + When(e.at), 18, SidUI.Body, SidUI.InkSoft, TextAnchor.UpperLeft, "Where");
                meta.supportRichText = false; meta.verticalOverflow = VerticalWrapMode.Truncate;
                meta.rectTransform.Place(Vector2.zero, new Vector2(1, 0.5f), new Vector2(82, 6), new Vector2(-170, -2));
                var amount = SidUI.Label(rr, "-" + e.amount.ToString("N0", CultureInfo.InvariantCulture), 26, SidUI.Heavy, Spent, TextAnchor.MiddleRight, "Amount");
                amount.rectTransform.Place(new Vector2(1, 0), Vector2.one, new Vector2(-166, 0), new Vector2(-20, 0));
            }
        }

        /// <summary>"Today, 3:40 pm", "Yesterday, 9:05 am", "Nov 18, 6:00 pm".</summary>
        static string When(long ms)
        {
            if (ms <= 0) return "Earlier";
            var t = DateTimeOffset.FromUnixTimeMilliseconds(ms).ToLocalTime();
            string clock = t.ToString("h:mm", CultureInfo.InvariantCulture) + (t.Hour < 12 ? " am" : " pm");
            var today = DateTime.Now.Date;
            if (t.Date == today) return "Today, " + clock;
            if (t.Date == today.AddDays(-1)) return "Yesterday, " + clock;
            return t.ToString(t.Year == today.Year ? "MMM d" : "MMM d yyyy", CultureInfo.InvariantCulture) + ", " + clock;
        }

        // ------------------------------------------------------------------ transfers
        void RefreshConnection()
        {
            if (!connectionText) return;
            var why = SidBankAccount.TransferProblem;
            connectionText.text = why == null ? "Connected to the " + SidBank.VenueName + "  ·  transfers are open" : why;
            connectionText.color = why == null ? SidUI.SageDark : SidUI.InkSoft;
        }

        /// <summary>Rebuild the transfer column for its state (unavailable, choosing who, the amount).</summary>
        void ShowTransfer()
        {
            if (!transferBody) return;
            SidUI.Clear(transferBody);
            sendButton = null;
            var why = SidBankAccount.TransferProblem;
            shownTransfersOn = why == null;
            if (why != null)
            {
                var box = SidUI.New("Unavailable", transferBody); box.Fill();
                var disc = SidUI.Panel(box, new Color(Navy.r, Navy.g, Navy.b, 0.1f), SidUI.Circle, "Icon disc");
                ((RectTransform)disc.transform).At(new Vector2(0.5f, 0.5f), new Vector2(0, 120), new Vector2(130, 130));
                SidUI.Label(disc.transform, "SH", 40, SidUI.Heavy, Navy, TextAnchor.MiddleCenter).rectTransform.Fill();
                SidUI.Label(box, "Transfers are closed", 30, SidUI.Heavy, SidUI.Ink, TextAnchor.MiddleCenter, "Closed title").rectTransform.At(new Vector2(0.5f, 0.5f), new Vector2(0, 10), new Vector2(RightW - 60, 50));
                var note = SidUI.Label(box, why, 21, SidUI.Body, SidUI.InkSoft, TextAnchor.UpperCenter, "Closed note");
                note.rectTransform.At(new Vector2(0.5f, 0.5f), new Vector2(0, -60), new Vector2(RightW - 80, 110));
                return;
            }

            var col = SidUI.VStack(transferBody, 10); col.Fill(); col.name = "Transfer form";
            Caption(col, "To");
            if (recipient != null)
            {
                var row = SidUI.Panel(col, RowBg, SidUI.Round, "Recipient"); var rr = (RectTransform)row.transform; rr.Size(0, 76);
                var m = SidUI.Monogram(rr, recipient.name, 50, SidUI.SoftTint(recipient.uid));
                ((RectTransform)m.transform).At(new Vector2(0, 0.5f), new Vector2(14, 0), new Vector2(50, 50));
                var n = SidUI.Label(rr, recipient.name, 25, SidUI.Heavy, SidUI.Ink, TextAnchor.MiddleLeft, "Name"); n.supportRichText = false;
                n.rectTransform.Place(Vector2.zero, Vector2.one, new Vector2(78, 0), new Vector2(-160, 0));
                var change = SidUI.Button(rr, "Change", () => { recipient = null; sendNote = ""; ShowTransfer(); }, SidUI.Style.Secondary, 20, 130, 50);
                change.name = "Button Change recipient";
                ((RectTransform)change.transform).At(new Vector2(1, 0.5f), new Vector2(-14, 0), new Vector2(130, 50));
            }
            else ChooseRecipient(col);

            Caption(col, "Amount");
            var bar = SidUI.HStack(col, 10); bar.Size(0, 58);
            var amount = Field(bar, "e.g. 25", 6, out var amountBox);
            ((RectTransform)amountBox.transform).Size(0, 56).Flex(1);
            amount.contentType = InputField.ContentType.IntegerNumber;
            amount.text = amountText;
            amount.onValueChanged.AddListener(t => { amountText = t; sendNote = ""; RefreshSendButton(); });
            amount.onEndEdit.AddListener(_ => { if (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter)) AskSend(); });
            foreach (var q in new[] { 10, 50, 100, 500 })
            {
                int qq = q;
                var chip = SidUI.Button(bar, qq.ToString(CultureInfo.InvariantCulture), () => { amount.text = qq.ToString(CultureInfo.InvariantCulture); }, SidUI.Style.Secondary, 20, 68, 54);
                chip.name = "Quick " + qq;
            }
            if (recipient != null) SidUI.New("Gap", col).Flex(1, 1);

            var noteLabel = SidUI.Label(col, sendNote, 20, SidUI.Bold, sendOk ? SidUI.SageDark : Spent, TextAnchor.MiddleLeft, "Send note");
            noteLabel.rectTransform.Size(0, 54); noteLabel.supportRichText = false; noteLabel.verticalOverflow = VerticalWrapMode.Truncate;
            sendButton = SidUI.Button(col, "Send", AskSend, SidUI.Style.Primary, 26, 0, 70);
            sendButton.name = "Button Send";
            RefreshSendButton();
        }

        static void Caption(RectTransform col, string text)
        {
            SidUI.Label(col, text, 19, SidUI.Heavy, SidUI.InkSoft, TextAnchor.LowerLeft, "Caption " + text).rectTransform.Size(0, 28);
        }

        /// <summary>Find a player (nametag) and the list to choose from: the search results, or your friends.</summary>
        void ChooseRecipient(RectTransform col)
        {
            var bar = SidUI.HStack(col, 10); bar.Size(0, 58);
            var field = Field(bar, "Their nametag, e.g. Mia", SidNametag.Max, out var box);
            ((RectTransform)box.transform).Size(0, 56).Flex(1);
            field.text = query;
            field.onValueChanged.AddListener(t => query = t);
            field.onEndEdit.AddListener(t => { if (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter)) Search(t); });
            var go = SidUI.Button(bar, searching ? "Finding..." : "Find", () => Search(field.text), SidUI.Style.Primary, 21, 140, 56);
            go.name = "Button Find"; go.interactable = !searching;

            var people = results ?? SidFriends.Friends.ToList();
            string head = results != null ? (results.Count == 0 ? "" : "Players found") : people.Count > 0 ? "Your friends" : "";
            string note = !string.IsNullOrEmpty(searchNote) ? searchNote : results == null && people.Count == 0 ? "Type a player's nametag and press Find." : head;
            var nl = SidUI.Label(col, note, 19, SidUI.Bold, SidUI.InkSoft, TextAnchor.LowerLeft, "Find note"); nl.rectTransform.Size(0, 28); nl.supportRichText = false;

            var holder = SidUI.New("People", col); holder.Size(0, 120).Flex(1, 1);
            var view = SidUI.Scroll(holder, out var list); view.Fill();
            var v = list.gameObject.AddComponent<VerticalLayoutGroup>(); v.spacing = 8; v.childControlWidth = v.childControlHeight = true; v.childForceExpandWidth = true; v.childForceExpandHeight = false;
            v.padding = new RectOffset(0, 6, 0, 6);
            SidUI.Fit(list);
            foreach (var p in people.Where(p => p != null && !string.IsNullOrEmpty(p.uid)).Take(20))
            {
                var who = p;
                var b = SidUI.Button(list, "", () => { recipient = who; sendNote = ""; SidAudio.Play("pop", 0.3f, true); ShowTransfer(); }, SidUI.Style.Tile, 20, 0, 66);
                b.name = "Person " + p.name;
                var face = b.targetGraphic.transform;
                var m = SidUI.Monogram(face, p.name, 42, SidUI.SoftTint(p.uid));
                ((RectTransform)m.transform).At(new Vector2(0, 0.5f), new Vector2(12, 0), new Vector2(42, 42));
                var n = SidUI.Label(face, p.name, 22, SidUI.Heavy, SidUI.Ink, TextAnchor.MiddleLeft, "Name"); n.supportRichText = false;
                n.rectTransform.Place(Vector2.zero, Vector2.one, new Vector2(66, 0), new Vector2(-150, 0));
                string tag = SidFriends.IsFriend(p.uid) ? (p.online ? "Online friend" : "Friend") : "Player";
                SidUI.Label(face, tag, 18, SidUI.Bold, Muted, TextAnchor.MiddleRight, "Tag").rectTransform.Place(new Vector2(1, 0), Vector2.one, new Vector2(-150, 0), new Vector2(-16, 0));
            }
        }

        void Search(string text)
        {
            if (searching) return;
            query = SidNametag.Clean(text ?? "");
            if (query.Length == 0) { results = null; searchNote = ""; ShowTransfer(); return; }
            searching = true; searchNote = "";
            ShowTransfer();
            SidBankAccount.Find(query, (found, err) =>
            {
                searching = false;
                results = found ?? new List<SidFriends.Person>();
                searchNote = err ?? (results.Count == 0 ? "No player has the nametag \"" + query + "\"." : "");
                if (this && root && !closing) ShowTransfer();
            });
        }

        int Amount => int.TryParse(amountText, NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) ? n : 0;

        void RefreshSendButton()
        {
            if (!sendButton) return;
            int n = Amount; var s = SidSave.State;
            string label; bool ok = false;
            if (SidBankAccount.Sending) label = "Sending...";
            else if (recipient == null) label = "Choose who to send to";
            else if (n <= 0) label = "Type an amount";
            else if (n > s.coins) label = "You have " + Coins(s.coins);
            else if (n > SidBankAccount.MaxTransfer) label = "At most " + Coins(SidBankAccount.MaxTransfer);
            else { label = "Send " + Coins(n) + " to " + recipient.name; ok = true; }
            Ready(sendButton, ok);
            SidUI.SetLabel(sendButton, label);
        }

        void AskSend()
        {
            if (!sendButton || !sendButton.interactable || recipient == null) return;
            var who = recipient; int n = Amount;
            SidWindows.Confirm("Send " + Coins(n) + " to " + who.name + "?",
                "The coins leave your purse now and reach " + who.name + " as soon as they're playing. A transfer can't be undone.",
                "Send", () => DoSend(who, n), "Not now", null);
        }

        void DoSend(SidFriends.Person who, int n)
        {
            sendOk = false; sendNote = "Sending...";
            bool finished = false;
            // (Send marks itself busy before its first wait, so the form below already shows "Sending...")
            SidBankAccount.Send(who.uid, who.name, n, err =>
            {
                finished = true;
                sendOk = err == null;
                sendNote = err ?? "Sent " + Coins(n) + " to " + who.name + ".";
                if (sendOk) { amountText = ""; SidAudio.Play("coin", 0.7f, true); }
                else SidAudio.Play("ui_error", 0.45f, true);
                if (this && root && !closing) { RefreshBalance(); RefreshExpenses(); ShowTransfer(); }
            });
            if (!finished) ShowTransfer();
        }

        /// <summary>A card's soft lower edge.  (SidUI.Panel's own shadow is a child image, drawn over the card's face.)</summary>
        static void Lift(Image card)
        {
            var sh = card.gameObject.AddComponent<Shadow>(); sh.effectColor = new Color(0.29f, 0.23f, 0.21f, 0.14f); sh.effectDistance = new Vector2(0, -5);
            var o = card.gameObject.AddComponent<Outline>(); o.effectColor = new Color(0.42f, 0.36f, 0.3f, 0.08f); o.effectDistance = new Vector2(1, -1);
        }

        /// <summary>A primary button that clearly can't be pressed yet: muted paper with soft ink, instead of a darker green.</summary>
        static void Ready(Button b, bool ok)
        {
            b.interactable = ok;
            var c = b.colors; c.disabledColor = Color.white; b.colors = c;
            b.targetGraphic.color = ok ? SidUI.Sage : SidUI.Hex("#ECE3D4");
            var lip = b.GetComponent<Image>(); if (lip) lip.color = ok ? SidUI.SageDark : SidUI.Hex("#D9CCB8");
            var t = b.GetComponentInChildren<Text>(); if (t) t.color = ok ? Color.white : SidUI.InkSoft;
        }

        /// <summary>A white text box (the account forms' look).</summary>
        static InputField Field(Transform parent, string hint, int limit, out Image box)
        {
            box = SidUI.Panel(parent, Color.white, SidUI.Round, "Field " + hint);
            var line = box.gameObject.AddComponent<Outline>(); line.effectColor = new Color(0.42f, 0.36f, 0.3f, 0.25f); line.effectDistance = new Vector2(1.5f, -1.5f);
            var input = box.gameObject.AddComponent<InputField>();
            var text = SidUI.Label(box.transform, "", 23, SidUI.Bold, SidUI.Ink); text.rectTransform.Place(Vector2.zero, Vector2.one, new Vector2(16, 2), new Vector2(-16, -2));
            var ph = SidUI.Label(box.transform, hint, 20, SidUI.Body, Muted); ph.rectTransform.Place(Vector2.zero, Vector2.one, new Vector2(16, 2), new Vector2(-16, -2));
            text.supportRichText = false;
            text.horizontalOverflow = ph.horizontalOverflow = HorizontalWrapMode.Overflow;
            text.verticalOverflow = ph.verticalOverflow = VerticalWrapMode.Truncate;
            input.textComponent = text; input.placeholder = ph; input.characterLimit = limit;
            return input;
        }

        // ---- automated checks (SidBankAudit) ----
        internal GameObject Root => root;
        internal string BalanceShown => balanceText ? balanceText.text : null;
        internal string BonusShown => bonusStatus ? bonusStatus.text : null;
        internal Button CollectButton => collectButton;
        internal Button DoneButton => closeButton;
        internal int ExpenseRows => expenseList ? expenseList.GetComponentsInChildren<Text>().Count(t => t.name == "What") : 0;
        internal bool TransferFormShown => sendButton;
        internal string SendLabel => sendButton ? sendButton.GetComponentInChildren<Text>().text : null;
        internal void TestChoose(SidFriends.Person p, string amount) { recipient = p; amountText = amount ?? ""; sendNote = ""; ShowTransfer(); }
        internal void TestResults(List<SidFriends.Person> found) { recipient = null; results = found; searchNote = ""; query = ""; ShowTransfer(); }
        internal void RefreshAll() { collectedNote = null; RefreshBalance(); RefreshBonus(); RefreshExpenses(); ShowTransfer(); RefreshConnection(); }
    }
}
