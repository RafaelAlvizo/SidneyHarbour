using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UIElements;
using static SidneyHarbor.Game.SidPhoneKit;

namespace SidneyHarbor.Game
{
    /// <summary>The full-screen pages (src/screens/PageShell.tsx) and the Inventory page (Inventory.tsx).</summary>
    public sealed partial class SidPhoneScreen
    {
        // ------------------------------------------------------------ the page shell
        /// <summary>A page with the prototype's two-stage entrance.  1. The backdrop drops from above on one spring (p: -1 to 0) whose
        /// overshoot is mirrored at 0, so the sheet lands on the bottom edge and rebounds once like a dropped shutter.  2. Only once it
        /// has landed (its second contact with the floor, or at rest) do the title, header and panels stagger in.  Closing reverses it:
        /// the content leaves first, then the sheet lifts away.  Both directions start from where it is, so either can interrupt the other.</summary>
        sealed class Shell
        {
            public string id;
            public VisualElement root, backdrop, content, veil, bannerSlot;
            public readonly List<(VisualElement e, string kind, float delay)> items = new List<(VisualElement, string, float)>();
            public float p = -1, v;
            public int contacts;
            public bool open, revealed, lifting;
            public float liftAt = -1, liftStart = -1, liftFrom;
            public Action onReveal, onHide;
            public bool Moving => (open && !revealed) || lifting;
        }

        readonly Dictionary<string, Shell> shells = new Dictionary<string, Shell>();
        const float ContentExit = 0.16f, LiftSeconds = 0.36f;
        bool PageMoving => shells.Values.Any(s => s.Moving);

        Shell NewShell(string id, string title)
        {
            var sh = new Shell { id = id };
            sh.root = E("page page--" + id, stage, (char.ToUpperInvariant(id[0]) + id.Substring(1)) + " page");
            sh.backdrop = E("page__backdrop", sh.root);
            sh.backdrop.usageHints |= UsageHints.DynamicTransform;
            E("page__pattern", sh.backdrop);
            sh.content = E("page__content", sh.root);
            var t = E("page-title page-title--" + id, sh.content, "Page title");
            E("page-title__edge", t);
            var face = E("page-title__face", t);
            Dots(id == "friends" ? "blue" : "amber", face);
            T(title, "t-h3 page-title__text", face);
            sh.items.Add((t, "title", 0));
            sh.root.style.display = DisplayStyle.None;
            shells[id] = sh;
            return sh;
        }

        /// <summary>The page's own banner slot and the veil that keeps it unpressable until it has landed (made last: on top).</summary>
        void FinishShell(Shell sh)
        {
            sh.bannerSlot = E("banner-slot banner-slot--page", sh.root, "Page banners");
            sh.veil = E("page__veil", sh.root);
            sh.veil.pickingMode = PickingMode.Position;
            sh.backdrop.style.translate = new Translate(0, Length.Percent(-100));
        }

        void SetHidden(Shell sh)
        {
            foreach (var (e, kind, _) in sh.items)
            {
                if (kind == "title") motion.Set(e, y: -110);
                else if (kind == "panel") motion.Set(e, y: 18, scale: 0.95f, opacity: 0);
                else motion.Set(e, y: 14, scale: 0.92f, opacity: 0);
            }
        }

        void OpenPage(string id, string tab = null, bool addFriends = false)
        {
            if (!shells.TryGetValue(id, out var sh)) return;
            if (page != null && page != id) ClosePage();
            if (id == "friends") PrepareFriends(tab, addFriends);
            else if (id == "inventory") PrepareInventory();
            if (page == id) return;
            page = id;
            bool fresh = !sh.lifting && sh.root.style.display == DisplayStyle.None;
            sh.open = true; sh.revealed = false; sh.contacts = 0; sh.lifting = false; sh.liftAt = -1;
            sh.root.style.display = DisplayStyle.Flex;
            sh.root.pickingMode = PickingMode.Position;
            sh.veil.style.display = DisplayStyle.Flex;
            if (fresh) { sh.p = -1; sh.v = 0; SetHidden(sh); }
            SidAudio.Play("ui_open", 0.4f, true);
        }

        /// <summary>Back: the page goes, the phone stays.</summary>
        void ClosePage()
        {
            if (page == null) return;
            var sh = shells[page];
            page = null;
            CloseAddFriends(false);
            Blur();
            bool had = sh.revealed;
            sh.open = false; sh.revealed = false;
            sh.veil.style.display = DisplayStyle.Flex;
            for (int i = sh.items.Count - 1, j = 0; i >= 0; i--, j++)
            {
                var (e, kind, _) = sh.items[i];
                float d = j * 0.018f;
                if (kind == "title") motion.Tween(e, 0.16f, SidPhoneMotion.EaseIn, y: -110, delay: d);
                else if (kind == "panel") motion.Tween(e, 0.12f, SidPhoneMotion.EaseIn, y: 18, scale: 0.95f, opacity: 0, delay: d);
                else motion.Tween(e, 0.12f, SidPhoneMotion.EaseIn, y: 14, scale: 0.92f, opacity: 0, delay: d);
            }
            sh.onHide?.Invoke();
            sh.lifting = true;
            sh.liftStart = -1;
            sh.liftAt = Time.unscaledTime + (had ? ContentExit : 0);
        }

        void Reveal(Shell sh)
        {
            if (sh.revealed) return;
            sh.revealed = true;
            sh.veil.style.display = DisplayStyle.None;
            foreach (var (e, kind, delay) in sh.items)
            {
                if (kind == "title") motion.To(e, SidPhoneMotion.Pop, y: 0, delay: delay);
                else motion.To(e, SidPhoneMotion.Reveal, y: 0, scale: 1, opacity: 1, delay: delay);
            }
            sh.onReveal?.Invoke();
        }

        void UpdatePages()
        {
            float h = stage.layout.height;
            if (float.IsNaN(h) || h <= 0) h = 1080;
            float now = Time.unscaledTime, dt = Mathf.Min(Time.unscaledDeltaTime, 1f / 20);
            foreach (var sh in shells.Values)
            {
                if (sh.root.style.display == DisplayStyle.None) continue;
                if (sh.open)
                {
                    if (SidPhoneMotion.Reduce) { sh.p = 0; sh.v = 0; }
                    else if (sh.p != 0 || sh.v != 0)
                    {
                        // the drop spring (stiffness 150, damping 17): the overshoot past 0 is the rebound
                        const int steps = 8; float step = dt / steps;
                        for (int i = 0; i < steps; i++)
                        {
                            float prev = sh.p;
                            float a = -150 * sh.p - 17 * sh.v;
                            sh.v += a * step; sh.p += sh.v * step;
                            if ((prev < 0 && sh.p >= 0) || (prev > 0 && sh.p <= 0)) sh.contacts++;
                        }
                        if (Mathf.Abs(sh.p) < 0.0005f && Mathf.Abs(sh.v) < 0.002f) { sh.p = 0; sh.v = 0; }
                    }
                    if (!sh.revealed && (sh.contacts >= 2 || (sh.p == 0 && sh.v == 0))) Reveal(sh);
                }
                else if (sh.lifting && now >= sh.liftAt)
                {
                    if (sh.liftStart < 0) { sh.liftStart = now; sh.liftFrom = sh.p; sh.v = 0; }
                    float k = SidPhoneMotion.Reduce ? 1 : Mathf.Clamp01((now - sh.liftStart) / LiftSeconds);
                    sh.p = Mathf.Lerp(sh.liftFrom, -1, SidPhoneMotion.Lift.At(k));
                    if (k >= 1)
                    {
                        sh.lifting = false; sh.p = -1;
                        sh.root.style.display = DisplayStyle.None;
                        sh.root.pickingMode = PickingMode.Ignore;
                    }
                }
                sh.backdrop.style.translate = new Translate(0, -Mathf.Abs(sh.p) * h);
            }
            if (page == "inventory") UpdateInventory(h);
            if (page == "friends" || addfOpen) UpdateFriends();
        }

        /// <summary>The panels reach the bottom of the screen whatever its shape (the stage is 1080 tall at 16:9, taller on 4:3).</summary>
        void FitPages()
        {
            float h = stage.layout.height;
            if (float.IsNaN(h) || h <= 0) return;
            if (invGridPanel != null) invGridPanel.style.height = h - 250 + 60;      // runs off the bottom, as in Figma
            FitFriendsPanel(h);
        }

        /// <summary>The header's Back and Close, the same on both pages.</summary>
        void PageHeader(Shell sh, out VisualElement header, string id)
        {
            header = E("page__header", sh.content, "Page header");
            var back = Button(header, "outline", "large", "Back", "arrow-left", null, () => { if (page == id) ClosePage(); }, "page__back");
            back.root.name = "Button Back";
            Reg(id + ":back", back.Press);
            sh.items.Add((back.root, "item", 0.06f));
        }

        // ------------------------------------------------------------ Inventory
        static readonly (string id, string label, string icon)[] InvTabs =
        {
            ("all", "All", "box"), ("food", "Food", "apple"), ("yarn", "Yarn", "tree-pine"), ("furniture", "Furniture", "sofa"),
            // the Figma frame labels this fifth tab "Furniture" as well: it holds the decorations
            ("decor", "Decor", "sparkle"),
        };
        const int InvCols = 6, InvMinSlots = 30;
        const float InvPitch = 176;     // 160 slot + 16 gap

        sealed class Slot { public VisualElement wrap, slot, art, img, qty; public Label qtyText; public string item; }

        Shell invPage;
        Tabs invTabs;
        ScrollView invScroll;
        VisualElement invGridPanel, invGrid, invRing, invBar, invPreview, invPreviewArt, invChip;
        Label invChipCat, invChipQty, invName, invDesc, invValue, invNote;
        Btn invAction, invPlace;
        readonly List<Slot> invSlots = new List<Slot>();
        List<SidStock> invItems = new List<SidStock>();
        string invTab = "all", invSelected;
        bool invRingShown;

        void BuildInventory()
        {
            var sh = invPage = NewShell("inventory", "Inventory");
            PageHeader(sh, out var header, "inventory");
            invTabs = NewTabs(header, InvTabs, "all", ChangeInvTab);
            invTabs.root.name = "Inventory tabs";
            sh.items.Add((invTabs.root, "item", 0.12f));
            foreach (var (id, _, _) in InvTabs) { string k = id; Reg("inv:tab:" + id, () => Select(invTabs, k, true)); }
            var end = E("page__header-end", header);
            var close = AltButton(end, "Close", "ESC", () => CloseAll(true));
            close.root.name = "Button Close";
            Reg("inventory:close", () => close.onClick());
            sh.items.Add((end, "item", 0.18f));

            var body = E("page__body", sh.content);
            invGridPanel = E("panel inv-grid-panel", body, "Inventory grid");
            invScroll = new ScrollView(ScrollViewMode.Vertical) { name = "Inventory scroll" };
            invScroll.AddToClassList("inv-scroll");
            invScroll.horizontalScrollerVisibility = ScrollerVisibility.Hidden;
            invScroll.verticalScrollerVisibility = ScrollerVisibility.Hidden;
            invScroll.mouseWheelScrollSize = 120;
            invGridPanel.Add(invScroll);
            invGrid = E("inv-grid", invScroll.contentContainer);
            invBar = E("inv-bar", invGridPanel);
            invBar.usageHints |= UsageHints.DynamicTransform;
            sh.items.Add((invGridPanel, "panel", 0.12f));

            var detail = E("panel inv-detail", body, "Item detail");
            invPreview = E("inv-preview", detail);
            invChip = E("inv-chip", detail);
            invChipCat = T("", "t-p-lg-bold", invChip, "Item category");
            E("inv-chip__dot", invChip);
            invChipQty = T("", "t-p-lg-bold", invChip, "Item count");
            var copy = E("inv-copy", detail);
            invName = T("", "t-h4 inv-copy__name", copy, "Item name");
            invDesc = T("", "t-p-md inv-copy__desc", copy, "Item description");
            var value = E("inv-value", detail);
            E("inv-rule", value);
            var row = E("inv-value__row", value);
            T("Value", "t-p-lg", row);
            var amount = E("inv-value__amount", row);
            var coin = E("inv-value__coin", amount);
            E("inv-value__coin-pic", coin);
            invValue = T("", "t-h5", amount, "Item value");
            E("inv-rule", value);
            var actions = E("inv-actions", detail);
            invAction = Button(actions, "primary", "large", "Decorate", "plus", null, InvDecorate, "mr-16");
            invAction.root.name = "Button Decorate";
            invPlace = Button(actions, "secondary", "large", "Place Item", "box", null, InvPlace);
            invPlace.root.name = "Button Place Item";
            Reg("inv:decorate", invAction.Press);
            Reg("inv:place", invPlace.Press);
            invNote = T("", "t-p-md inv-note", detail, "Item note");
            sh.items.Add((invPreview, "item", 0.28f));
            sh.items.Add((invChip, "item", 0.33f));
            sh.items.Add((copy, "item", 0.38f));
            sh.items.Add((value, "item", 0.43f));
            sh.items.Add((actions, "item", 0.48f));
            sh.items.Add((invNote, "item", 0.53f));
            sh.items.Add((detail, "panel", 0.18f));
            sh.onReveal = () =>
            {
                // the slots pop in after their panel (0.012 s apart)
                for (int i = 0; i < invSlots.Count; i++)
                {
                    motion.Set(invSlots[i].wrap, scale: 0.8f, opacity: 0);
                    motion.To(invSlots[i].wrap, SidPhoneMotion.Pop, scale: 1, opacity: 1, delay: 0.17f + Mathf.Min(i, 40) * 0.012f);
                }
            };
            invRing = E("inv-ring", invGrid, "Selection ring");
            motion.Set(invRing, opacity: 0);
            FinishShell(sh);
        }

        // ---- the data: the bag (SidState.inventory), sorted, filtered by tab
        static string InvCategory(SidItem it)
        {
            if (it == null) return "other";
            if (it.furniture)
                switch (it.group) { case "lighting": case "plants": case "wall": case "rugs": return "decor"; default: return "furniture"; }
            switch (it.category)
            {
                case "Food": case "Fish": case "Harvest": return "food";
                case "Fabric": case "Notions": case "Quilts": return "yarn";
                case "Flowers": case "Treasure": return "decor";
                default: return "other";
            }
        }
        static string CategoryLabel(SidItem it)
        {
            switch (InvCategory(it)) { case "food": return "Food"; case "yarn": return "Yarn"; case "furniture": return "Furniture"; case "decor": return "Decor"; }
            return it?.category ?? "Item";
        }

        static List<SidStock> AllStock()
        {
            if (Demo)
            {
                // a bag like the Figma frame's: eleven things, a few of them stacked
                int[] counts = { 1, 1, 2, 1, 6, 1, 1, 6, 1, 1, 1 };
                var pick = SidCatalog.Items.Values.Where(i => i != null && !string.IsNullOrEmpty(i.name))
                    .GroupBy(InvCategory).Where(g => g.Key != "other").SelectMany(g => g.OrderBy(i => i.id).Take(3)).Take(counts.Length).ToList();
                return pick.Select((it, i) => new SidStock { id = it.id, count = counts[i] }).ToList();
            }
            var s = SidSave.State;
            if (s?.inventory == null) return new List<SidStock>();
            return s.inventory.Where(x => x != null && x.count > 0 && !string.IsNullOrEmpty(x.id))
                .OrderBy(x => InvOrder(SidCatalog.Get(x.id))).ThenBy(x => SidCatalog.Name(x.id), StringComparer.OrdinalIgnoreCase).ToList();
        }
        static int InvOrder(SidItem it) { switch (InvCategory(it)) { case "food": return 0; case "yarn": return 1; case "furniture": return 2; case "decor": return 3; } return 4; }

        void PrepareInventory()
        {
            invTab = invTabs.value ?? "all";
            Fill(false);
        }

        void ChangeInvTab(string id)
        {
            invTab = id;
            Fill(true);
        }

        /// <summary>Put the bag in the slots; the selection stays if it survives the filter, otherwise the first item takes it.</summary>
        void Fill(bool animate)
        {
            var all = AllStock();
            invItems = invTab == "all" ? all : all.Where(x => InvCategory(SidCatalog.Get(x.id)) == invTab).ToList();
            if (invSelected == null || !invItems.Any(x => x.id == invSelected)) invSelected = invItems.Count > 0 ? invItems[0].id : null;
            int total = Mathf.Max(InvMinSlots, Mathf.CeilToInt(invItems.Count / (float)InvCols) * InvCols);
            while (invSlots.Count < total) NewSlot(invSlots.Count);
            for (int i = 0; i < invSlots.Count; i++)
            {
                var sl = invSlots[i];
                sl.wrap.style.display = i < total ? DisplayStyle.Flex : DisplayStyle.None;
                var stock = i < invItems.Count ? invItems[i] : null;
                string was = sl.item;
                sl.item = stock?.id;
                bool filled = stock != null;
                sl.slot.EnableInClassList("slot--empty", !filled);
                sl.slot.pickingMode = filled ? PickingMode.Position : PickingMode.Ignore;
                sl.art.style.display = filled ? DisplayStyle.Flex : DisplayStyle.None;
                sl.qty.style.display = filled && stock.count > 1 ? DisplayStyle.Flex : DisplayStyle.None;
                sl.slot.EnableInClassList("is-selected", filled && stock.id == invSelected);
                if (!filled) continue;
                var icon = SidUI.ItemIcon(stock.id);
                sl.img.style.backgroundImage = icon ? new StyleBackground(icon) : new StyleBackground(StyleKeyword.Null);
                sl.qtyText.text = stock.count.ToString();
                sl.qty.EnableInClassList("slot__qty--wide", stock.count >= 10);
                if (animate && was != stock.id)
                {
                    motion.Set(sl.art, scale: 0.5f, opacity: 0);
                    motion.To(sl.art, SidPhoneMotion.Pop, scale: 1, opacity: 1, delay: Mathf.Min(i, 30) * 0.02f);
                }
            }
            int rows = total / InvCols;
            invGrid.style.height = rows * InvPitch - 16 + 92;
            invRing.BringToFront();
            MoveRing(animate);
            ShowDetail(animate);
        }

        void NewSlot(int i)
        {
            var sl = new Slot();
            sl.wrap = E("slot-wrap", invGrid, "Slot " + i);
            sl.wrap.style.left = (i % InvCols) * InvPitch;
            sl.wrap.style.top = (i / InvCols) * InvPitch;
            sl.slot = E("slot", sl.wrap);
            sl.art = E("slot__art", sl.slot);
            sl.img = E("slot__img", sl.art);
            sl.qty = E("slot__qty", sl.slot);
            sl.qtyText = T("", "t-p-lg-bold", sl.qty);
            int index = i;
            Pressable(sl.slot, () => SelectSlot(index));
            Reg("inv:slot:" + i, () => SelectSlot(index));
            invSlots.Add(sl);
        }

        void SelectSlot(int i)
        {
            if (page != "inventory" || i >= invItems.Count) return;
            string id = invItems[i].id;
            if (id == invSelected) return;
            invSelected = id;
            foreach (var sl in invSlots) sl.slot.EnableInClassList("is-selected", sl.item != null && sl.item == id);
            MoveRing(true);
            ShowDetail(true);
        }

        /// <summary>The 4 px ring glides to the selected slot (glide spring); it hides when the selection isn't in this tab.</summary>
        void MoveRing(bool animate)
        {
            int i = invItems.FindIndex(x => x.id == invSelected);
            if (i < 0) { motion.Tween(invRing, 0.12f, SidPhoneMotion.EaseOut, opacity: 0); invRingShown = false; return; }
            float x = (i % InvCols) * InvPitch, y = (i / InvCols) * InvPitch;
            if (!animate || !invRingShown) motion.Set(invRing, x: x, y: y);
            else motion.To(invRing, SidPhoneMotion.Glide, x: x, y: y);
            motion.Tween(invRing, 0.12f, SidPhoneMotion.EaseOut, opacity: 1);
            invRingShown = true;
        }

        void ShowDetail(bool animate)
        {
            var stock = invItems.FirstOrDefault(x => x.id == invSelected);
            var it = stock != null ? SidCatalog.Get(stock.id) : null;
            // the picture: the new one pops in with a little turn, the old one shrinks away
            var old = invPreviewArt;
            if (old != null && (stock == null || old.name != "Preview " + stock.id))
            {
                invPreviewArt = null;
                if (animate) { motion.Tween(old, 0.12f, SidPhoneMotion.EaseOut, scale: 0.8f, opacity: 0); old.schedule.Execute(() => { motion.Forget(old); old.RemoveFromHierarchy(); }).StartingIn(140); }
                else { motion.Forget(old); old.RemoveFromHierarchy(); }
            }
            if (stock != null && invPreviewArt == null)
            {
                invPreviewArt = E("inv-preview__art", invPreview, "Preview " + stock.id);
                var icon = SidUI.ItemIcon(stock.id);
                if (icon) invPreviewArt.style.backgroundImage = new StyleBackground(icon);
                if (animate) { motion.Set(invPreviewArt, scale: 0.55f, opacity: 0, rotate: -8); motion.To(invPreviewArt, SidPhoneMotion.Pop, scale: 1, opacity: 1, rotate: 0); }
            }
            if (stock == null)
            {
                bool none = AllStock().Count == 0;
                invChip.style.visibility = Visibility.Hidden;
                invName.text = none ? "Your bag is empty" : "Nothing here yet";
                invDesc.text = none ? "Things you buy, catch, grow and make land here." : "Nothing of this kind in your bag yet.";
                invValue.text = "0";
            }
            else
            {
                invChip.style.visibility = Visibility.Visible;
                invChipCat.text = CategoryLabel(it);
                invChipQty.text = stock.count.ToString();
                invName.text = it?.name ?? stock.id;
                invDesc.text = string.IsNullOrEmpty(it?.desc) ? "" : it.desc;
                int worth = it == null ? 0 : it.price > 0 ? it.price : it.sell;
                invValue.text = worth.ToString("N0");
            }
            RefreshInvActions();
        }

        /// <summary>Decorate and Place Item work inside a home of yours (the H key's test); Place takes furniture.</summary>
        void RefreshInvActions()
        {
            var stock = invItems.FirstOrDefault(x => x.id == invSelected);
            var it = stock != null ? SidCatalog.Get(stock.id) : null;
            bool home = AtHome();
            bool furniture = it != null && it.furniture && stock.count > 0;
            invAction.Enabled = home;
            invPlace.Enabled = home && furniture;
            invNote.text = !home ? "Go inside your home to decorate and place items."
                : stock != null && !furniture ? "Only furniture and decorations can be placed in your home." : "";
        }

        static bool AtHome()
        {
            if (Demo) return false;
            var p = SidPlayer.I;
            return SidHome.I && SidDecor.I && SidDecor.I.CanBegin && p && !p.InVehicle && !p.RidingIn && SidHome.HomeHere() != null;
        }

        void InvDecorate()
        {
            if (!AtHome()) return;
            CloseAll(true);
            SidHome.Enter();
        }

        void InvPlace()
        {
            string id = invSelected;
            var it = SidCatalog.Get(id);
            if (!AtHome() || it == null || !it.furniture || SidSave.State == null || SidSave.State.Count(id) <= 0) return;
            CloseAll(true);
            SidHome.Enter();
            if (SidDecor.Active) SidDecor.I.StartNew(id);
        }

        float invCheckAt;
        void UpdateInventory(float h)
        {
            if (Time.unscaledTime > invCheckAt) { invCheckAt = Time.unscaledTime + 0.5f; RefreshInvActions(); }
            // the scrollbar follows the grid when there is more than fits
            float view = invScroll.contentViewport.layout.height, content = invScroll.contentContainer.layout.height;
            float visible = Mathf.Max(0, h - 250 - 32 - 60);
            float travel = Mathf.Max(0, visible - 416);
            float max = content - view;
            float k = max > 1 ? Mathf.Clamp01(invScroll.scrollOffset.y / max) : 0;
            invBar.style.translate = new Translate(0, k * travel);
        }
    }
}
