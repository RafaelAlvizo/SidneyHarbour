using System;
using System.Linq;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace SidneyHarbor.Game
{
    /// <summary>Modal windows: letters, the noticeboard, shops, confirmations, kitchen,
    /// wardrobe, controls and postcards.  One stack; Esc closes the top one.
    /// Update 2.0: the stack also owns Esc for every surface (Escape), a window may bring its own way of
    /// closing (the wardrobe undoes a try-on), and closing the last window returns to the mode the first
    /// one was opened from (pause menu, title, decorating, phone) instead of always to play.</summary>
    public static class SidWindows
    {
        /// <summary>Open windows, newest last.  Roots destroyed some other way drop out by themselves.</summary>
        sealed class WindowStack
        {
            readonly List<(GameObject root, Action close)> items = new List<(GameObject, Action)>();
            public int Count { get { Prune(); return items.Count; } }
            public GameObject Peek() { Prune(); return items.Count > 0 ? items[items.Count - 1].root : null; }
            public void Push(GameObject root, Action close = null) { Prune(); items.Add((root, close)); ShowTop(); }
            public (GameObject root, Action close) Pop() { var e = items[items.Count - 1]; items.RemoveAt(items.Count - 1); return e; }
            public bool Contains(GameObject root) { Prune(); return items.Exists(e => e.root == root); }
            public void ShowTop()
            {
                Prune();
                for (int i = 0; i < items.Count; i++)
                {
                    // Keep a covered window's coroutines and undo state alive, but remove its graphics and input.
                    var group = items[i].root.GetComponent<CanvasGroup>();
                    if (!group) group = items[i].root.AddComponent<CanvasGroup>();
                    bool top = i == items.Count - 1;
                    group.alpha = top ? 1 : 0; group.interactable = group.blocksRaycasts = top;
                    if (top) items[i].root.transform.SetAsLastSibling();
                }
            }
            void Prune() { for (int i = items.Count - 1; i >= 0; i--) if (!items[i].root) items.RemoveAt(i); }
        }
        static readonly WindowStack stack = new WindowStack();
        static SidGame.GameMode returnMode = SidGame.GameMode.Play;
        static int escFrame = -1, modeFrame = -1;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Hook() { SidGame.OnModeChanged -= ModeChanged; SidGame.OnModeChanged += ModeChanged; escFrame = modeFrame = -1; returnMode = SidGame.GameMode.Play; }
        static void ModeChanged(SidGame.GameMode from, SidGame.GameMode to) => modeFrame = Time.frameCount;

        // Capture the caller before externally built windows switch mode, and discard obsolete surfaces
        // when gameplay/title/cutscenes take over. Never restore a previous mode during that transition.
        internal static void PrepareMode(SidGame.GameMode from, SidGame.GameMode to)
        {
            if (to == SidGame.GameMode.Window)
            {
                if (from != to && stack.Count == 0) returnMode = ReturnTo(from);
                return;
            }
            while (stack.Count > 0) Dismiss(stack.Pop());
            returnMode = SidGame.GameMode.Play;
        }

        static SidGame.GameMode ReturnTo(SidGame.GameMode mode) =>
            mode == SidGame.GameMode.Paused || mode == SidGame.GameMode.Menu || mode == SidGame.GameMode.Decorate
            || mode == SidGame.GameMode.Phone || mode == SidGame.GameMode.Minigame
            || (mode == SidGame.GameMode.Cutscene && SidGame.I && SidGame.I.InBed) ? mode : SidGame.GameMode.Play;     // (the chat, online in bed)

        /// <summary>Is any window open?</summary>
        public static bool HasOpen => stack.Count > 0;

        /// <summary>The first window remembers where it was opened from; closing the last one goes back there.</summary>
        static void Remember()
        {
            if (stack.Count > 0) return;
            var m = SidGame.I ? SidGame.I.Mode : SidGame.GameMode.Play;
            if (m != SidGame.GameMode.Window) returnMode = ReturnTo(m);
        }
        static void Restore()
        {
            var m = returnMode; returnMode = SidGame.GameMode.Play;
            if (m == SidGame.GameMode.Phone && !SidPhone.IsOpen) m = SidGame.GameMode.Play;
            if (m == SidGame.GameMode.Minigame && !SidMini.Active) m = SidGame.GameMode.Play;
            if (m == SidGame.GameMode.Decorate && !SidHome.I) m = SidGame.GameMode.Play;
            if (m == SidGame.GameMode.Cutscene && !(SidGame.I && SidGame.I.InBed)) m = SidGame.GameMode.Play;
            if (SidGame.I) SidGame.I.SetMode(m);
        }
        static void Dismiss((GameObject root, Action close) e)
        {
            if (e.root) e.root.SetActive(false);
            if (e.close != null) { try { e.close(); } catch (Exception ex) { Debug.LogException(ex); } }
            if (e.root) UnityEngine.Object.Destroy(e.root);
        }

        static RectTransform Open(string title, float w, float h, string sub = null)
        {
            Remember();
            SidGame.I.SetMode(SidGame.GameMode.Window);
            var body = SidUI.Modal(title, out var root, w, h, sub, CloseTop);
            Track(root);
            SidAudio.Play("ui_open", 0.5f, true);
            return body;
        }
        internal static GameObject ChooseWelcomeHome(List<SidHousePlot> lots, List<SidHouseType> cottages,
            string defaultLot, string defaultDesign, Action<SidHousePlot, SidHouseType> choose)
        {
            int lot = Mathf.Max(0, lots.FindIndex(p => p.id == defaultLot));
            int design = Mathf.Max(0, cottages.FindIndex(t => t.id == defaultDesign));
            var body = SidUI.Modal("Choose your free home", out var root, 920, 560,
                "Pick a cottage and its address, or keep the assigned home.", CloseTop);
            var column = SidUI.VStack(body, 16); column.Fill();
            void Selector(string label, int count, Func<int> current, Action<int> set, Func<string> caption)
            {
                var row = SidSettingsUI.Row(column, label, 72, 132);
                Text value = null;
                void Step(int by) { set((current() + by + count) % count); value.text = caption(); }
                SidUI.Button(row, "‹", () => Step(-1), SidUI.Style.Secondary, 32, 64, 64);
                value = SidUI.Label(row, caption(), 26, SidUI.Bold, SidUI.Ink, TextAnchor.MiddleCenter);
                value.rectTransform.Flex(1);
                SidUI.Button(row, "›", () => Step(1), SidUI.Style.Secondary, 32, 64, 64);
            }
            Selector("Cottage", cottages.Count, () => design, i => design = i, () => cottages[design].label);
            Selector("Address", lots.Count, () => lot, i => lot = i, () => lots[lot].label);
            var buttons = SidUI.HStack(column, 16, 0, TextAnchor.MiddleCenter);
            SidUI.Button(buttons, "Keep assigned home", CloseTop, SidUI.Style.Secondary, 24, 325, 66);
            SidUI.Button(buttons, "Choose this home", () => { choose(lots[lot], cottages[design]); CloseTop(); },
                SidUI.Style.Primary, 24, 325, 66);
            Push(root, null);
            return root;
        }

        public static void CloseTop()
        {
            if (stack.Count == 0)
            {
                if (SidDialogue.IsOpen) { SidDialogue.Close(); return; }
                if (SidGame.I && SidGame.I.Mode == SidGame.GameMode.Window) Restore();     // a window vanished without closing
                return;
            }
            Dismiss(stack.Pop());
            if (stack.Count == 0) Restore(); else stack.ShowTop();
        }
        /// <summary>Put a window built elsewhere on the stack and give it exclusive window input.</summary>
        public static void Track(GameObject root) => Push(root, null);
        /// <summary>Like Track, with the window's own way of closing: <paramref name="close"/> runs whenever it is
        /// closed through the stack (its buttons should call CloseTop, Esc does too); the root is destroyed after.</summary>
        public static void Push(GameObject root, Action close)
        {
            if (!root || stack.Contains(root)) return;
            Remember(); stack.Push(root, close);
            if (SidGame.I) SidGame.I.SetMode(SidGame.GameMode.Window);
        }
        public static bool IsTracked(GameObject root) => root && stack.Contains(root);
        /// <summary>Is this window the one on top (the one Esc and CloseTop would close)?</summary>
        public static bool IsTop(GameObject root) => root && stack.Peek() == root;
        public static void CloseAll()
        {
            if (stack.Count == 0)
            {
                if (SidGame.I && SidGame.I.Mode == SidGame.GameMode.Window) Restore();
                return;
            }
            while (stack.Count > 0) Dismiss(stack.Pop());
            Restore();
        }

        /// <summary>The one route for Esc on every surface (SidGame calls it each time Esc goes down, the title screen
        /// included): the newest SidGame.EscapeHandlers hook first (a held decoration...), then the top window, an open
        /// conversation, and finally whatever the current mode backs out of — the pause menu, the phone, decorating,
        /// a minigame, the title's settings or creator.  At most once a frame, and not on a frame where the mode already
        /// changed (fishing still reads Esc itself).  True when the key did something.</summary>
        public static bool Escape()
        {
            int frame = Time.frameCount;
            if (frame == escFrame || frame == modeFrame) return false;
            escFrame = frame;
            var g = SidGame.I; if (!g) return false;
            var hooks = SidGame.EscapeHandlers;
            for (int i = hooks.Count - 1; i >= 0; i--)
            {
                bool used = false;
                try { used = hooks[i] != null && hooks[i](); } catch (Exception e) { Debug.LogException(e); }
                if (used) return true;
            }
            if (stack.Count > 0) { CloseTop(); return true; }
            if (SidDialogue.IsOpen) { SidDialogue.Close(); return true; }
            switch (g.Mode)
            {
                case SidGame.GameMode.Play: if (!g.Started) return false; SidMenu.ShowPause(); return true;
                case SidGame.GameMode.Phone: SidPhone.Close(); return true;
                case SidGame.GameMode.Decorate: SidHome.Exit(); return true;
                case SidGame.GameMode.Minigame:
                {
                    if (SidMini.Active) { SidMini.Active.Quit(); return true; }
                    var fishing = UnityEngine.Object.FindAnyObjectByType<SidFishing>();     // only on the key press
                    if (fishing) { fishing.Quit(); return true; }
                    return false;
                }
                case SidGame.GameMode.Paused: case SidGame.GameMode.Menu: return SidMenu.Back();
                case SidGame.GameMode.Window: Restore(); return true;                         // nothing left open: give control back
                default: return false;                                                        // cutscenes run to the end
            }
        }

        public static void Weather()
        {
            var body = Open("Weather", 690, 760, "Choose the weather for your town");
            var col = SidUI.VStack(body, 16); col.Fill();
            // visiting a friend in co-op: the sky is theirs (SidWeather follows the host), so show it and don't offer a choice
            int host = SidWeather.I ? SidWeather.I.HostChoice : -1, current = host >= 0 ? host : SidWorld.I.WeatherChoice;
            // the Harbour Office's override (SidHarbourOffice) wins for now; the player's own choice is kept for later
            bool office = host < 0 && SidWorld.I.AdminWeather > 0;
            int mine = office ? SidWorld.I.SavedWeatherChoice : current;
            SidUI.Label(col, "Current: " + SidWorld.WeatherNames[current] + (office ? " (Harbour Office)" : ""), 24, SidUI.Heavy, SidUI.Sea).rectTransform.Size(0, 60);
            for (int i = 0; i < SidWorld.WeatherNames.Length; i++)
            {
                int choice = i;
                var b = SidUI.Button(col, SidWorld.WeatherNames[i], () =>
                {
                    // the sky changes gradually (clouds first, then the rain); the toast says what is on its way
                    string news = office ? "Saved: " + SidWorld.WeatherNames[choice] + ". It takes over when the Harbour Office's weather ends." : SidWeather.ChoiceNews(choice);
                    SidWorld.I.SetWeatherChoice(choice, true, false);
                    CloseTop();
                    SidHUD.I?.Toast(news, SidUI.Sea);
                }, i == mine ? SidUI.Style.Primary : SidUI.Style.Secondary, 26, 0, 64);
                if (host >= 0) b.interactable = false;
            }
            SidUI.Label(col, host >= 0 ? "You're visiting a friend: the weather follows their choice."
                : office ? "The Harbour Office has set the weather for everyone. Your own choice is saved and comes back when it ends."
                : "Your choice is saved. Automatic restores the daily forecast.", 20, SidUI.Body, SidUI.Ink).rectTransform.Size(0, 90);
        }

        // ------------------------------------------------------------ letters
        static bool openingWelcome;
        public static void Mailbox()
        {
            if (SidAccount.WelcomeLetterDue) { OpenWelcomeLetter(); return; }
            RegularMail();
        }

        /// <summary>The Welcome Mail: a letter from the Harbour Office that carries a one-time gift of 100 coins for a new account.
        /// Opening it collects the gift (once per account); reading it again later pays nothing.</summary>
        static void OpenWelcomeLetter()
        {
            if (openingWelcome) return;
            if (SidAccount.WelcomeUnpaid) { PayWelcome(); ShowWelcomeLetter("paid", null); return; }
            if (SidAccount.WelcomeClaimed) { ShowWelcomeLetter("kept", null); return; }
            openingWelcome = true;
            SidHUD.I.Toast("Opening your mail...", SidUI.Sea, 2);
            SidAccount.ClaimWelcome((result, message) =>
            {
                openingWelcome = false;
                if (!SidGame.I || !SidGame.I.Started) return;
                if (result == SidAccount.WelcomeResult.Granted) { PayWelcome(); ShowWelcomeLetter("paid", null); }
                else if (result == SidAccount.WelcomeResult.AlreadyClaimed) ShowWelcomeLetter("kept", null);
                else if (result == SidAccount.WelcomeResult.Failed) ShowWelcomeLetter("held", message);
                else RegularMail();
            });
        }

        static void PayWelcome()
        {
            var s = SidSave.State;
            s.coins += SidAccount.WelcomeCoins;
            SidSave.Save();                                   // the coins reach the save before the gift counts as paid
            SidAccount.ConfirmWelcomePaid();
            SidAccount.SyncStats(true);
            SidAudio.Play("coin", 0.8f, true);
            SidHUD.I.Toast("+" + SidAccount.WelcomeCoins + " coins! Your welcome gift is in your purse (" + s.coins + " coins).", SidUI.Gold, 6);
        }

        static void ShowWelcomeLetter(string state, string problem)
        {
            if (SidGame.I.Mode != SidGame.GameMode.Play) return;
            string name = SidSave.Settings.playerName;
            string gift = state == "paid" ? "To help you settle in, we've tucked " + SidAccount.WelcomeCoins + " coins into this envelope. They have just been added to your purse!"
                : state == "kept" ? "Your welcome gift of " + SidAccount.WelcomeCoins + " coins is already in your purse. It is a one-time present, so there is nothing more in this envelope."
                : "Your welcome gift of " + SidAccount.WelcomeCoins + " coins is waiting for you, but we couldn't deliver it just now." + (string.IsNullOrEmpty(problem) ? "" : " (" + problem + ")") + "\n\nOpen your mailbox again in a moment.";
            Letter("Welcome to Sidney", "Dear " + name + ",\n\nWelcome to Sidney!\n\n" + gift + "\n\nSpend them at the shops on Beacon Avenue, and make your home cosy.\n\nWarmly,\nThe Harbour Office", "The Harbour Office", RegularMail);
        }

        static void RegularMail()
        {
            var s = SidSave.State;
            string mail = s.day % 3 == 0 ? "Just a seed catalogue and a flyer for Sidney Days." : "No new mail today.";
            if (SidHousing.I && SidHousing.I.CanRenovate)
            {
                Confirm("Your mailbox", mail, "My houses", () => SidHouseCatalogue.Open(false), "Close", null);
                return;
            }
            SidHUD.I.Toast(mail, SidUI.Sea);
        }

        public static void Letter(string title, string text, string from, Action onClose)
        {
            Remember();
            SidGame.I.SetMode(SidGame.GameMode.Window);
            var dim = SidUI.Panel(SidUI.RootRT, SidUI.Shade, null, "Letter"); ((RectTransform)dim.transform).Fill(); dim.sprite = null;
            Track(dim.gameObject);
            var paper = SidUI.Panel(dim.transform, SidUI.Hex("#FBF6EA"), SidUI.Round, "Paper", true);
            var pr = ((RectTransform)paper.transform).At(new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(860, 900));
            paper.transform.localRotation = Quaternion.Euler(0, 0, -1.2f);
            for (int i = 0; i < 22; i++)
            {
                var line = SidUI.Panel(pr, new Color(0.62f, 0.72f, 0.8f, 0.35f), null, "Rule"); line.sprite = null;
                ((RectTransform)line.transform).Place(new Vector2(0, 1), new Vector2(1, 1), new Vector2(60, -150 - i * 34), new Vector2(-60, -148 - i * 34));
            }
            var t = SidUI.Label(pr, text, 33, SidUI.Hand, SidUI.Hex("#2F3B52"), TextAnchor.UpperLeft); t.lineSpacing = 0.92f;
            ((RectTransform)t.transform).Place(Vector2.zero, Vector2.one, new Vector2(70, 110), new Vector2(-60, -90));
            var b = SidUI.Button(pr, "Fold the letter", () => { CloseTop(); onClose?.Invoke(); }, SidUI.Style.Primary, 24, 260, 60);
            ((RectTransform)b.transform).At(new Vector2(0.5f, 0), new Vector2(0, 30), new Vector2(260, 60));
            SidAudio.Play("paper", 0.7f, true);
        }

        // ------------------------------------------------------------ shops
        public static void Shop(string fn, SidNPC keeper, string selected = null)
        {
            var s = SidSave.State;
            string title = fn == "supplies" ? "Needle & Thread" : fn == "cafe" ? SidCoffeeShop.VenueName : fn == "flowers" ? "Seaside Florist" : fn == "furniture" ? "Woods & Co." : fn == "market" ? "Fresh Market" : fn == "books" ? SidStore.Bookstore : fn == "wardrobe" ? "Coastal Threads" : fn == "fishmarket" ? "Fish Market" : fn == "restaurant" ? SidRestaurant.VenueName : "Shop";
            if (fn == "wardrobe") { Wardrobe(title); return; }
            var items = SidCatalog.Shop(fn).Where(i => i != null).ToList();
            if (fn == "fishmarket") { SellFish(); return; }
            int discount = keeper && s.Friend(keeper.person.id).Hearts >= 4 ? 10 : 0;
            var body = Open(fn == "market" ? SidStore.MarketPreview : title, 1500, 860, "You have " + s.coins + " coins" + (discount > 0 ? " · friend discount 10%" : ""));
            var cols = SidUI.HStack(body, 30, 0, TextAnchor.UpperLeft, true); cols.Fill();
            var view = SidUI.Scroll(cols, out var content); view.Flex(1, 1);
            var grid = content.gameObject.AddComponent<GridLayoutGroup>(); grid.cellSize = new Vector2(232, 300); grid.spacing = new Vector2(18, 18); grid.constraint = GridLayoutGroup.Constraint.FixedColumnCount; grid.constraintCount = 4;
            SidUI.Fit(content);
            var detail = SidUI.Panel(cols, SidUI.Cream, SidUI.RoundLg, "Detail"); var dr = (RectTransform)detail.transform; dr.Size(330, 0);
            var dIcon = SidUI.Icon(dr, SidUI.Circle, Color.white, 220); ((RectTransform)dIcon.transform).At(new Vector2(0.5f, 1), new Vector2(0, -24), new Vector2(220, 220));
            var dName = SidUI.Label(dr, "Pick something", 30, SidUI.Title, SidUI.Ink, TextAnchor.UpperCenter); ((RectTransform)dName.transform).Place(new Vector2(0, 1), new Vector2(1, 1), new Vector2(20, -340), new Vector2(-20, -256));
            var dDesc = SidUI.Label(dr, "", 22, SidUI.Body, SidUI.InkSoft, TextAnchor.UpperCenter); ((RectTransform)dDesc.transform).Place(new Vector2(0, 0), new Vector2(1, 1), new Vector2(24, 120), new Vector2(-24, -350));
            Button buy = null; SidItem sel = null;
            buy = SidUI.Button(dr, "Buy", () =>
            {
                if (sel == null) return;
                int price = Mathf.RoundToInt(sel.price * (100 - discount) / 100f);
                if (!s.Spend(price, sel.name, title)) { SidHUD.I.Toast("Not enough coins", SidUI.Coral); SidAudio.Play("ui_error", 0.5f, true); return; }
                // Jobs: a player works this till, so the item waits in your basket until they check you out
                var held = sel;
                if (SidJobCustomer.Hold(fn, held.name, price, title, () => { SidSave.State?.Add(held.id, 1); if (held.furniture) SidHUD.I?.Toast(held.name + " will be delivered to your home. Press H at home to decorate!", SidUI.Sage, 5); }))
                {
                    var subtitle = stack.Peek().GetComponentsInChildren<Text>().FirstOrDefault(x => x.name == "Subtitle"); if (subtitle) subtitle.text = "You have " + s.coins + " coins";
                    return;
                }
                s.Add(sel.id, 1); SidAudio.Play("coin", 0.6f);
                if (sel.id.StartsWith("fabric") || sel.id == "thread") { if (s.Count("thread") > 0 && s.inventory.Count(i => i.id.StartsWith("fabric")) > 0) s.SetFlag("bought_fabric"); }
                if (sel.furniture) SidHUD.I.Toast(sel.name + " will be delivered to your home. Press H at home to decorate!", SidUI.Sage, 5);
                else SidHUD.I.Toast("Bought " + sel.name, SidUI.Sage, 2.5f);
                if (keeper) s.Friend(keeper.person.id).points += 2;
                var sub = stack.Peek().GetComponentsInChildren<Text>().FirstOrDefault(x => x.name == "Subtitle"); if (sub) sub.text = "You have " + s.coins + " coins";
            }, SidUI.Style.Primary, 26, 240, 64);
            ((RectTransform)buy.transform).At(new Vector2(0.5f, 0), new Vector2(0, 30), new Vector2(240, 64));
            buy.interactable = false;
            if (fn == "books")
            {
                var books = SidUI.Button(dr, "Buy Thea’s Books Online", SidLibrary.BuyTheaBooks, SidUI.Style.Secondary, 21, 296, 60);
                ((RectTransform)books.transform).At(new Vector2(.5f, 0), new Vector2(0, 108), new Vector2(296, 60));
                dDesc.rectTransform.offsetMin = new Vector2(24, 180);
            }
            foreach (var it in items)
            {
                var item = it;
                int price = Mathf.RoundToInt(it.price * (100 - discount) / 100f);
                var tile = SidUI.Button(content, "", () =>
                {
                    sel = item; dIcon.sprite = SidUI.ItemIcon(item.id); dName.text = item.name; dDesc.text = (item.desc ?? "") + "\n\n<b>" + price + " coins</b>\nOwned: " + s.Count(item.id);
                    buy.interactable = true; SidUI.SetLabel(buy, "Buy · " + price);
                }, SidUI.Style.Tile);
                if (item.id == selected) tile.onClick.Invoke();
                var tr = (RectTransform)tile.transform;
                var ic = SidUI.Icon(tr, SidUI.ItemIcon(it.id), Color.white, 160); ((RectTransform)ic.transform).At(new Vector2(0.5f, 1), new Vector2(0, -14), new Vector2(170, 170));
                var nm = SidUI.Label(tr, it.name, 21, SidUI.Bold, SidUI.Ink, TextAnchor.UpperCenter); ((RectTransform)nm.transform).Place(new Vector2(0, 0), new Vector2(1, 0), new Vector2(10, 46), new Vector2(-10, 112));
                var pr = SidUI.Label(tr, price + " coins", 21, SidUI.Heavy, SidUI.Gold, TextAnchor.MiddleCenter); ((RectTransform)pr.transform).Place(new Vector2(0, 0), new Vector2(1, 0), new Vector2(10, 12), new Vector2(-10, 46));
            }
            // sell garden produce at the market
            if (fn == "market" || fn == "flowers")
            {
                var sellable = s.inventory.Where(i => { var c = SidCatalog.Get(i.id)?.category; return c == "Harvest"; }).ToList();
                if (sellable.Count > 0)
                {
                    var sb = SidUI.Button(dr, "Sell my harvest", () =>
                    {
                        int total = 0; foreach (var i in s.inventory.Where(x => SidCatalog.Get(x.id)?.category == "Harvest").ToList()) { total += SidCatalog.Get(i.id).sell * i.count; s.Add(i.id, -i.count); }
                        s.coins += total; SidAudio.Play("coin"); SidHUD.I.Toast("Sold your harvest for " + total + " coins", SidUI.Gold);
                        if (keeper) s.Friend(keeper.person.id).points += 10;
                    }, SidUI.Style.Secondary, 22, 240, 54);
                    ((RectTransform)sb.transform).At(new Vector2(0.5f, 0), new Vector2(0, 104), new Vector2(240, 54));
                }
            }
        }

        static void SellFish()
        {
            var s = SidSave.State;
            int total = 0; var parts = new List<string>();
            foreach (var i in s.inventory.Where(x => SidCatalog.Get(x.id)?.category == "Fish").ToList()) { var it = SidCatalog.Get(i.id); total += it.sell * i.count; parts.Add(i.count + " × " + it.name); s.Add(i.id, -i.count); }
            if (total == 0) { SidHUD.I.Toast("Nothing to sell. Try fishing off the pier!", SidUI.Sea); return; }
            s.coins += total; SidAudio.Play("coin");
            SidHUD.I.Toast("Sold " + string.Join(", ", parts) + " for " + total + " coins", SidUI.Gold, 5);
        }

        // ------------------------------------------------------------ misc
        public static void Confirm(string title, string text, string yes, Action onYes) => Confirm(title, text, yes, onYes, "Not yet", null);
        /// <summary>Yes/no question.  onNo runs once however the window is closed without saying yes
        /// (the No button, the close cross or Esc).</summary>
        public static void Confirm(string title, string text, string yes, Action onYes, string no, Action onNo)
        {
            bool longMessage = text.Length > 400 || text.Count(c => c == '\n') > 4;
            var body = Open(title, longMessage ? 1000 : 820, longMessage ? 820 : 480);
            var view = SidUI.Scroll(body, out var message);
            view.Place(Vector2.zero, Vector2.one, new Vector2(0, 94), Vector2.zero);
            var layout = message.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.padding = new RectOffset(2, 12, 2, 8); layout.childControlWidth = layout.childControlHeight = true;
            layout.childForceExpandWidth = true; layout.childForceExpandHeight = false;
            SidUI.Fit(message);
            SidUI.Label(message, text, 25, SidUI.Body, SidUI.InkSoft, TextAnchor.UpperLeft);
            var row = SidUI.HStack(body, 16, 0, TextAnchor.MiddleRight); row.Place(new Vector2(0, 0), new Vector2(1, 0), new Vector2(0, 0), new Vector2(0, 70));
            var watch = stack.Peek().AddComponent<SidOnClose>(); watch.onClose = onNo;
            SidUI.Button(row, no, CloseTop, SidUI.Style.Secondary, 24, 200, 62);
            SidUI.Button(row, yes, () => { watch.onClose = null; CloseTop(); onYes(); }, SidUI.Style.Primary, 24, 220, 62);
        }

        /// <summary>The stove's Cook (SH-068): packing a picnic, with what it needs and where to get it.  Tea has its own
        /// "Make tea" prompt on the stove's kettle (<see cref="SidTea"/>) and the washing-up is done at the sink
        /// (<see cref="SidDishes"/>), so neither is offered here.</summary>
        public static void Kitchen()
        {
            if (SidHouseSecurity.Gate(SidHouseAction.Other, Kitchen)) return;
            var s = SidSave.State;
            var body = Open("Your stove", 900, 600, "Pack a picnic to take outside");
            var row = SidUI.HStack(body, 24, 0, TextAnchor.MiddleCenter); row.Fill();
            int bread = s.Count("bread"), veg = s.Count("lettuce") + s.Count("tomato");
            bool canPicnic = bread > 0 && veg > 0;
            KitchenCard(row, "Pack a picnic", canPicnic ? "Bread and a lettuce or tomato: ready to go." : "Needs a loaf of bread and a lettuce or a tomato.",
                ChoreArt.Emoji("basket"), "Pack it", canPicnic, () => SidHouseSecurity.Run(SidHouseAction.Other, () =>
                {
                    s.Add("bread", -1); if (s.Count("lettuce") > 0) s.Add("lettuce", -1); else s.Add("tomato", -1);
                    s.Add("picnic", 1); SidAudio.Play("gift", 0.6f); SidHUD.I.Toast("Picnic basket packed! It's in your bag.", SidUI.Sage); CloseTop();
                }));
            // what it takes, and where to find it
            var card = SidUI.Panel(row, SidUI.Cream, SidUI.RoundLg, "Card Picnic needs");
            ((RectTransform)card.transform).Size(440, 440);
            var v = card.gameObject.AddComponent<VerticalLayoutGroup>();
            v.padding = new RectOffset(28, 28, 26, 24); v.spacing = 14; v.childAlignment = TextAnchor.UpperLeft;
            v.childControlWidth = v.childControlHeight = true; v.childForceExpandWidth = true; v.childForceExpandHeight = false;
            SidUI.Label(card.transform, "What you need", 30, SidUI.Title, SidUI.Ink, TextAnchor.MiddleLeft);
            PicnicNeed(card.transform, "A loaf of bread", bread, "Morning Tide Coffee House or the Fresh Market, on Beacon Ave.");
            PicnicNeed(card.transform, "A lettuce or a tomato", veg, "The Fresh Market, or grow them from seeds in your garden.");
        }

        static void PicnicNeed(Transform card, string what, int have, string where)
        {
            var l = SidUI.Label(card, (have > 0 ? "<color=#4FB38E>✓</color> " : "<color=#E2655A>•</color> ") + what + "  <color=#8C7B6B>(you have " + have + ")</color>", 24, SidUI.Heavy, SidUI.Ink, TextAnchor.MiddleLeft);
            l.supportRichText = true; l.name = "Need " + what;
            var w = SidUI.Label(card, where, 21, SidUI.Body, SidUI.InkSoft, TextAnchor.UpperLeft);
            ((RectTransform)w.transform).Size(0, 60);
        }

        static void KitchenCard(RectTransform row, string title, string line, Sprite pic, string button, bool can, Action go)
        {
            var card = SidUI.Panel(row, SidUI.Cream, SidUI.RoundLg, "Card " + title);
            ((RectTransform)card.transform).Size(340, 440);
            var v = card.gameObject.AddComponent<VerticalLayoutGroup>();
            v.padding = new RectOffset(24, 24, 22, 24); v.spacing = 12; v.childAlignment = TextAnchor.UpperCenter;
            v.childControlWidth = v.childControlHeight = true; v.childForceExpandWidth = true; v.childForceExpandHeight = false;
            var holder = SidUI.New("Picture", card.transform); holder.Size(0, 170);
            var img = SidUI.Icon(holder, pic, can ? Color.white : new Color(1, 1, 1, 0.45f), 170); img.preserveAspect = true;
            ((RectTransform)img.transform).At(new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(170, 170));
            SidUI.Label(card.transform, title, 30, SidUI.Title, SidUI.Ink, TextAnchor.MiddleCenter);
            var l = SidUI.Label(card.transform, line, 21, SidUI.Body, SidUI.InkSoft, TextAnchor.UpperCenter);
            ((RectTransform)l.transform).Size(0, 84);
            var b = SidUI.Button(card.transform, button, go, can ? SidUI.Style.Primary : SidUI.Style.Secondary, 25, 0, 64);
            b.interactable = can; b.name = "Button " + title;
        }

        /// <summary>The closet: the character screen creation uses, opened on the worn character's colours (SidCustomizer).
        /// It replaced the wardrobe's list of whole characters (SidWardrobe is no longer reachable from play).
        /// <paramref name="place"/> names where it was opened ("Coastal Threads"...), shown under the title.</summary>
        public static void Wardrobe(string place = null) => SidCustomizer.OpenCloset(place);

        /// <summary>Every control, grouped, from the one SidControls table (pause menu → Controls).</summary>
        public static void Controls()
        {
            var body = Open("Controls", 1500, 900, "Everything you can press, all in one place");
            var view = SidUI.Scroll(body, out var content);
            view.Place(Vector2.zero, Vector2.one, new Vector2(0, 92), Vector2.zero);
            var cols = content.gameObject.AddComponent<HorizontalLayoutGroup>();
            cols.spacing = 26; cols.padding = new RectOffset(2, 18, 2, 8);
            cols.childControlWidth = cols.childControlHeight = true; cols.childForceExpandWidth = true; cols.childForceExpandHeight = false;
            cols.childAlignment = TextAnchor.UpperLeft;
            SidUI.Fit(content);
            var column = new[] { SidUI.VStack(content, 22), SidUI.VStack(content, 22) };
            foreach (var c in column) c.Size(640, 0).Flex(1);        // two even columns, whatever the longest line is
            var rows = new int[2];
            foreach (var group in SidControls.Groups)
            {
                var entries = SidControls.In(group).ToList(); if (entries.Count == 0) continue;
                int c = rows[0] <= rows[1] ? 0 : 1; rows[c] += entries.Count + 2;     // keep the two columns about even
                var card = SidUI.Panel(column[c], SidUI.Cream, SidUI.RoundLg, group);
                var v = card.gameObject.AddComponent<VerticalLayoutGroup>();
                v.padding = new RectOffset(26, 26, 20, 22); v.spacing = 10;
                v.childControlWidth = v.childControlHeight = true; v.childForceExpandWidth = true; v.childForceExpandHeight = false;
                SidUI.Label(card.transform, group, 18, SidUI.Heavy, SidUI.SageDark);
                foreach (var b in entries) SidUI.KeyHint(card.transform, b.keys, b.action, 19);
            }
            var done = SidUI.Button(body, "Got it", CloseTop, SidUI.Style.Primary, 26, 240, 66);
            ((RectTransform)done.transform).At(new Vector2(1, 0), Vector2.zero, new Vector2(240, 66));
        }

        public static void Postcard(SidInteractable t)
        {
            var s = SidSave.State;
            if (s.Flag("pc_" + t.id)) { SidHUD.I.Toast(t.label + " — lovely as ever.", SidUI.Sea); return; }
            s.SetFlag("pc_" + t.id); s.coins += 10;
            var facts = new Dictionary<string, string> {
                { "bandshell", "Beacon Park's bandshell hosts free summer concerts. On warm evenings half the town brings lawn chairs." },
                { "cove", "Sidney's little beach is perfect for beachcombing. Look for sea glass after a storm." },
                { "marina", "From the Harbour Promenade the open water runs all the way to the islands and Mount Baker." },
                { "roundabout", "The roundabout at the foot of Beacon Avenue, with its heritage clock, is the heart of downtown." } };
            SidHUD.I.Toast("Postcard spot: " + t.label + ". " + (facts.TryGetValue(t.id, out var f) ? f : ""), SidUI.Sea, 7);
        }
    }
}
