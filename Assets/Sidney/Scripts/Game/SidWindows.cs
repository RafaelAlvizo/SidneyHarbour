using System;
using System.Linq;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace SidneyHarbor.Game
{
    /// <summary>Modal windows: letters, the noticeboard, shops, confirmations, kitchen,
    /// wardrobe and postcards.  One stack; Esc closes the top one.</summary>
    public static class SidWindows
    {
        static readonly Stack<GameObject> stack = new Stack<GameObject>();
        static bool returnToPause;

        static RectTransform Open(string title, float w, float h, string sub = null)
        {
            if (stack.Count == 0) returnToPause = SidGame.I.Mode == SidGame.GameMode.Paused;
            SidGame.I.SetMode(SidGame.GameMode.Window);
            var body = SidUI.Modal(title, out var root, w, h, sub, CloseTop);
            stack.Push(root);
            SidAudio.Play("ui_open", 0.5f, true);
            return body;
        }
        public static void CloseTop()
        {
            if (SidDialogue.IsOpen) { SidDialogue.Close(); return; }
            while (stack.Count > 0 && !stack.Peek()) stack.Pop();
            if (stack.Count > 0) UnityEngine.Object.Destroy(stack.Pop());
            if (stack.Count == 0) SidGame.I.SetMode(returnToPause ? SidGame.GameMode.Paused : SidGame.GameMode.Play);
        }
        public static void Track(GameObject root) { if (stack.Count == 0) returnToPause = false; stack.Push(root); }
        public static void CloseAll() { while (stack.Count > 0) { var g = stack.Pop(); if (g) UnityEngine.Object.Destroy(g); } returnToPause = false; SidGame.I.SetMode(SidGame.GameMode.Play); }

        public static void Weather()
        {
            var body = Open("Weather", 690, 760, "Choose the weather for your town");
            var col = SidUI.VStack(body, 16); col.Fill();
            SidUI.Label(col, "Current: " + SidWorld.WeatherNames[SidWorld.I.WeatherChoice], 24, SidUI.Heavy, SidUI.Sea).rectTransform.Size(0, 60);
            for (int i = 0; i < SidWorld.WeatherNames.Length; i++)
            {
                int choice = i;
                SidUI.Button(col, SidWorld.WeatherNames[i], () =>
                {
                    SidWorld.I.SetWeatherChoice(choice);
                    CloseTop();
                    SidHUD.I?.Toast("Weather: " + SidWorld.WeatherNames[choice], SidUI.Sea);
                }, i == SidWorld.I.WeatherChoice ? SidUI.Style.Primary : SidUI.Style.Secondary, 26, 0, 64);
            }
            SidUI.Label(col, "Your choice is saved. Automatic restores the daily forecast.", 20, SidUI.Body, SidUI.Ink).rectTransform.Size(0, 90);
        }

        // ------------------------------------------------------------ letters
        public static void Mailbox()
        {
            var s = SidSave.State;
            if (!s.Flag("read_letter"))
            {
                Letter("A letter for you", "Dear " + SidSave.Settings.playerName + ",\n\nWelcome to Sidney-by-the-Sea! The cottage on Bevan has been waiting for someone to love it again, and I'm so glad it's you.\n\nCome and find me by the bandshell in Beacon Park when you've unpacked — it's at the bottom of Beacon Avenue, past the roundabout. I'll introduce you to everyone.\n\nThe kettle's always on,\nNora Whitfield\n\nP.S. The Noticeboard by the wharf is where we post odd jobs. I hear you're handy with a needle...", "Nora", () => { s.SetFlag("read_letter"); SidHUD.I.Toast("New goal: find Nora in Beacon Park", SidUI.Coral); });
                return;
            }
            if (s.Friend("bea").Hearts >= 8 && !s.Flag("bea_letter"))
            {
                Letter("A letter from Bea", "My dear " + SidSave.Settings.playerName + ",\n\nI've delivered ten thousand letters in my life and never thought I'd write one again. But here we are.\n\nThank you for walking my rounds when my hip was bad, and for sitting with me at the plaza. You've a kind heart. Sidney is lucky to have you.\n\nWith love,\nBeatrice", "Bea", () => { s.SetFlag("bea_letter"); s.Friend("bea").points += 50; });
                return;
            }
            SidHUD.I.Toast(s.day % 3 == 0 ? "Just a seed catalogue and a flyer for Sidney Days." : "No new mail today.", SidUI.Sea);
        }

        public static void Letter(string title, string text, string from, Action onClose)
        {
            if (stack.Count == 0) returnToPause = SidGame.I.Mode == SidGame.GameMode.Paused;
            SidGame.I.SetMode(SidGame.GameMode.Window);
            var dim = SidUI.Panel(SidUI.RootRT, SidUI.Shade, null, "Letter"); ((RectTransform)dim.transform).Fill(); dim.sprite = null;
            stack.Push(dim.gameObject);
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

        // ------------------------------------------------------------ noticeboard
        public static void Noticeboard()
        {
            var s = SidSave.State;
            var body = Open("Harbour Noticeboard", 1360, 780, "Commissions, errands and news from around Sidney");
            var row = SidUI.HStack(body, 26, 0, TextAnchor.UpperLeft, true); row.Fill();
            var active = s.Quest("commission");
            if (active != null)
            {
                Note(row, "Your commission", active.data + "\nfor " + SidCast.Get(active.target)?.name + "\n\nReward: " + active.reward + " coins\n\n" + (s.Count("quilt") > 0 ? "Quilt ready — go deliver it!" : "Sew it at your sewing table."), SidUI.Hex("#FFF4C9"), null, null, -2);
            }
            else
            {
                foreach (var q in SidQuests.BoardOffers())
                {
                    var who = SidCast.Get(q.target);
                    var pal = SidQuests.PaletteFor(q);
                    Note(row, "Quilt wanted", "\"" + q.data + "\"\n\nFor " + who.name + "\n" + who.role + "\n\nColours: " + string.Join(", ", pal.Select(p => SidCatalog.Name(p).Split(' ')[0])) + "\n\nReward: " + q.reward + " coins",
                        new[] { SidUI.Hex("#FFF4C9"), SidUI.Hex("#E3F0EC"), SidUI.Hex("#F9E2DA") }[q.stage % 3], "Take it", () => { SidQuests.Accept(q); CloseTop(); }, (q.stage % 3) - 1);
                }
            }
            Note(row, "Sidney News", "Sidney Days is coming at the end of the season! Pie contest, quilt show and music at the bandshell.\n\nLost: five silver thimbles. Ask Maggie at Needle & Thread.\n\nThe Saturday market runs 9 till 1 on Beacon.", SidUI.Hex("#F3F0E8"), null, null, 2);
        }
        static void Note(Transform parent, string title, string text, Color c, string button, Action act, float tilt)
        {
            var card = SidUI.Panel(parent, c, SidUI.Round, "Note", true);
            var r = (RectTransform)card.transform; r.Size(290, 560); r.localRotation = Quaternion.Euler(0, 0, tilt);
            var pin = SidUI.Icon(r, SidUI.Circle, SidUI.Coral, 26); ((RectTransform)pin.transform).At(new Vector2(0.5f, 1), new Vector2(0, -10), new Vector2(26, 26));
            var t = SidUI.Label(r, title, 32, SidUI.Title, SidUI.Ink, TextAnchor.UpperCenter); ((RectTransform)t.transform).Place(new Vector2(0, 1), new Vector2(1, 1), new Vector2(20, -100), new Vector2(-20, -46));
            var b = SidUI.Label(r, text, 25, SidUI.Hand, SidUI.Hex("#3A3F55"), TextAnchor.UpperLeft); ((RectTransform)b.transform).Place(Vector2.zero, Vector2.one, new Vector2(28, 90), new Vector2(-24, -110));
            if (button != null)
            {
                var btn = SidUI.Button(r, button, act, SidUI.Style.Primary, 24, 200, 58);
                ((RectTransform)btn.transform).At(new Vector2(0.5f, 0), new Vector2(0, 22), new Vector2(200, 58));
            }
        }

        // ------------------------------------------------------------ shops
        public static void Shop(string fn, SidNPC keeper)
        {
            var s = SidSave.State;
            string title = fn == "supplies" ? "Needle & Thread" : fn == "cafe" ? "Beacon Bakery" : fn == "flowers" ? "Seaside Florist" : fn == "furniture" ? "Woods & Co." : fn == "market" ? "Fresh Market" : fn == "books" ? "Sidney Booktown" : fn == "wardrobe" ? "Coastal Threads" : fn == "fishmarket" ? "Fish Market" : fn == "chinese" ? "Golden Lantern Kitchen" : "Shop";
            if (fn == "wardrobe") { Wardrobe(); return; }
            var items = SidCatalog.Shop(fn).Where(i => i != null).ToList();
            if (fn == "fishmarket") { SellFish(); return; }
            int discount = keeper && s.Friend(keeper.person.id).Hearts >= 4 ? 10 : 0;
            var body = Open(title, 1500, 860, (keeper ? keeper.person.first + " · " : "") + "You have " + s.coins + " coins" + (discount > 0 ? " · friend discount 10%" : ""));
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
                if (!s.Spend(price)) { SidHUD.I.Toast("Not enough coins", SidUI.Coral); SidAudio.Play("ui_error", 0.5f, true); return; }
                s.Add(sel.id, 1); SidAudio.Play("coin", 0.6f);
                if (sel.id.StartsWith("fabric") || sel.id == "thread") { if (s.Count("thread") > 0 && s.inventory.Count(i => i.id.StartsWith("fabric")) > 0) s.SetFlag("bought_fabric"); }
                if (sel.furniture) SidHUD.I.Toast(sel.name + " will be delivered to your cottage. Press H at home to decorate!", SidUI.Sage, 5);
                else SidHUD.I.Toast("Bought " + sel.name, SidUI.Sage, 2.5f);
                if (keeper) s.Friend(keeper.person.id).points += 2;
                var sub = stack.Peek().GetComponentsInChildren<Text>().FirstOrDefault(x => x.name == "Subtitle"); if (sub) sub.text = (keeper ? keeper.person.first + " · " : "") + "You have " + s.coins + " coins";
            }, SidUI.Style.Primary, 26, 240, 64);
            ((RectTransform)buy.transform).At(new Vector2(0.5f, 0), new Vector2(0, 30), new Vector2(240, 64));
            buy.interactable = false;
            foreach (var it in items)
            {
                var item = it;
                int price = Mathf.RoundToInt(it.price * (100 - discount) / 100f);
                var tile = SidUI.Button(content, "", () =>
                {
                    sel = item; dIcon.sprite = SidUI.ItemIcon(item.id); dName.text = item.name; dDesc.text = (item.desc ?? "") + "\n\n<b>" + price + " coins</b>\nOwned: " + s.Count(item.id);
                    buy.interactable = true; SidUI.SetLabel(buy, "Buy · " + price);
                }, SidUI.Style.Tile);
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

        public static void Kitchen()
        {
            var s = SidSave.State;
            var body = Open("Your Kitchen", 900, 560, "Cook something nice, or put the kettle on");
            var col = SidUI.VStack(body, 16); col.Fill();
            SidUI.Button(col, "Put the kettle on (a cup of tea)", () => { s.Add("tea", 1); SidAudio.Play("kettle", 0.6f); SidHUD.I.Toast("A fresh cup of tea. Lovely.", SidUI.Sage); CloseTop(); }, SidUI.Style.Secondary, 26, 0, 70);
            bool canPicnic = s.Count("bread") > 0 && (s.Count("lettuce") > 0 || s.Count("tomato") > 0);
            var b = SidUI.Button(col, canPicnic ? "Pack a picnic basket (bread + garden veg)" : "Pack a picnic basket — needs bread and lettuce or tomatoes", () =>
            {
                s.Add("bread", -1); if (s.Count("lettuce") > 0) s.Add("lettuce", -1); else s.Add("tomato", -1);
                s.Add("picnic", 1); SidHUD.I.Toast("Picnic basket packed!", SidUI.Sage); CloseTop();
            }, SidUI.Style.Primary, 24, 0, 70);
            b.interactable = canPicnic;
            SidUI.Button(col, "Wash the dishes", () => { CloseTop(); SidDishes.Open(); }, SidUI.Style.Secondary, 26, 0, 70);
        }

        public static void Wardrobe()
        {
            var s = SidSave.State; var look = s.look;
            var body = Open("Wardrobe", 1180, 760, "Who would you like to be today?");
            SidLooks.HeroPicker(body, look, () => { SidPlayer.I.SetHero(look.hero); SidSave.Settings.hero = look.hero; });
        }

        public static void Postcard(SidInteractable t)
        {
            var s = SidSave.State;
            if (s.Flag("pc_" + t.id)) { SidHUD.I.Toast(t.label + " — lovely as ever.", SidUI.Sea); return; }
            s.SetFlag("pc_" + t.id); s.coins += 10;
            var facts = new Dictionary<string, string> {
                { "bandshell", "Beacon Park's bandshell hosts free summer concerts. On warm evenings half the town brings lawn chairs." },
                { "cove", "Sidney's little beach is perfect for beachcombing. Look for sea glass after a storm." },
                { "marina", "Port Sidney Marina shelters hundreds of boats behind its rock breakwater." },
                { "roundabout", "The roundabout at the foot of Beacon Avenue, with its heritage clock, is the heart of downtown." } };
            SidHUD.I.Toast("Postcard spot: " + t.label + ". " + (facts.TryGetValue(t.id, out var f) ? f : ""), SidUI.Sea, 7);
        }
    }
}
