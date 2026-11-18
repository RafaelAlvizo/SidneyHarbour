using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace SidneyHarbor.Game
{
    /// <summary>The window you get at a free plot: the camera frames the lot, a see-through preview of the
    /// house stands exactly where it would be built, and a card at the side lists every cottage that fits,
    /// including ones you cannot pay for yet (you can still look at those; only buying them waits).
    /// Left and right arrows (and the matching keys) step through every free lot so you can compare them
    /// without walking; Select house sits in the middle bottom (or Move here / Choose this lot when that
    /// fits).  It goes on the SidWindows stack, so Esc, Cancel and anything else that closes windows all
    /// put everything back; only Select house keeps the house (SidHousing.Build plays the rest).
    /// Renovating (OpenRenovation: Harbour Homes Realty, the flyer in your mailbox) it opens on the lot you live on and
    /// lists the houses that can go up there instead of yours; your house steps aside while the preview stands in its
    /// place, and Buy has the new one built (SidHousing.Renovate).  The Harbour Office decides which houses are listed
    /// and which are for sale (SidHouseOffers); the list follows its changes while the window is open.</summary>
    public class SidHousingClaim : MonoBehaviour
    {
        public static SidHousingClaim Current;
        public static bool IsOpen => Current;
        SidHousing hs; SidHousePlot plot; SidHousePlotView view;
        readonly List<SidHousePlot> free = new List<SidHousePlot>();
        readonly List<SidHouseType> options = new List<SidHouseType>();
        int plotIndex, sel; string preferType; GameObject ghost; bool confirmed, renovating;
        /// <summary>The window is choosing a new house for the lot you live on.</summary>
        public bool Renovating => renovating;
        SidHousePlot framed;                    // what the camera frames: the lot, or the two lots of a two-lot house
        RectTransform list; ScrollRect houseScroll; Text title, blurb, info, wallet, counter;
        Button build, prev, next;
        readonly List<Renderer> hiddenTrees = new List<Renderer>();
        SidFoliage[] foliageMarkers;
        const float TreeClear = 22f;

        public static void Open(SidHousing hs, SidHousePlot plot)
        {
            if (Current || !SidGame.I || !hs.IsFree(plot.id)) return;
            if (hs.ChooserTypes(plot).Count == 0) return;
            var free = FreePlots(hs);
            if (free.Count == 0) return;
            int start = free.FindIndex(p => p.id == plot.id);
            if (start < 0) { free.Insert(0, plot); start = 0; }
            Show(hs, free, start, false);
        }

        /// <summary>Choose a new house for the lot you live on (Harbour Homes Realty, your mailbox's flyer).  False when
        /// there is nothing to choose: not in your own town, no house standing yet, or no other house fits your lot.</summary>
        public static bool OpenRenovation(SidHousing hs)
        {
            if (Current || !SidGame.I || !hs || !hs.CanRenovate) return false;
            var mine = hs.Mine;
            var types = hs.RenovationTypes(mine.plot);
            if (!types.Exists(t => t != mine.type)) return false;
            Show(hs, new List<SidHousePlot> { mine.plot }, 0, true);
            return true;
        }

        static void Show(SidHousing hs, List<SidHousePlot> free, int start, bool renovating)
        {
            SidGame.I.SetMode(SidGame.GameMode.Window);
            var root = SidUI.New(renovating ? "Choose a new house" : "Choose a house", SidUI.RootRT); root.Fill();
            var c = root.gameObject.AddComponent<SidHousingClaim>();
            Current = c;
            c.hs = hs;
            c.renovating = renovating;
            c.free.AddRange(free);
            c.plotIndex = start;
            c.plot = free[start];
            c.view = renovating ? null : hs.View(c.plot); if (c.view) c.view.selected = true;
            c.Build();
            c.LoadPlot(c.plotIndex);
            SidWindows.Track(root.gameObject);
            SidHouseOffers.Changed += c.OffersChanged;
            SidAudio.Play("ui_open", 0.5f, true);
        }

        /// <summary>The Harbour Office changed which houses it offers: list them again (the window closes when this lot has
        /// none left).</summary>
        void OffersChanged() { if (this && !confirmed) LoadPlot(plotIndex); }
        /// <summary>Close without building (a new game starting, a test taking over).</summary>
        public void Abort() { if (this && gameObject) SidWindows.CloseTop(); }

        static List<SidHousePlot> FreePlots(SidHousing hs)
        {
            var list = new List<SidHousePlot>();
            foreach (var p in hs.plots) if (hs.IsFree(p.id) && hs.ChooserTypes(p).Count > 0) list.Add(p);
            list.Sort((a, b) =>
            {
                int street = string.CompareOrdinal(a.street ?? "", b.street ?? "");
                return street != 0 ? street : string.CompareOrdinal(a.label ?? a.id, b.label ?? b.id);
            });
            return list;
        }

        void Build()
        {
            var own = hs.Owned;
            var from = own != null ? hs.Plot(own.plotId) : null;
            var card = SidUI.Panel(transform, SidUI.Paper, SidUI.RoundLg, "Card", true);
            // tall enough for every house type a lot offers (four with House 1); SidScreenFit scales it down on short screens
            float cardH = 900 + Mathf.Max(0, hs.types.Count - 3) * 122;
            var cr = ((RectTransform)card.transform).At(new Vector2(1, 0.5f), new Vector2(-44, 0), new Vector2(600, cardH));
            var fit = card.gameObject.AddComponent<SidScreenFit>(); fit.designSize = new Vector2(600, cardH); fit.Refresh();
            var col = SidUI.VStack(cr, 12, 34); col.Fill();
            bool visiting = hs.Online && own != null;
            Line(col, renovating ? "Harbour Homes Realty  ·  a new house for your lot" : visiting ? "Your lot in this town" : own != null ? "Move house" : "Choose your home", 18, SidUI.Heavy, SidUI.Sage, 24);
            title = Line(col, plot.label, 42, SidUI.Title, SidUI.Ink, 54);
            blurb = Line(col, plot.blurb, 22, SidUI.Body, SidUI.InkSoft, -1);
            Line(col, visiting ? "Houses on this lot" : renovating ? "Houses for sale" : "Choose your house", 26, SidUI.Heavy, SidUI.Ink, 40);
            // Every cottage that fits stays in this list, paid or not. The list scrolls instead of
            // growing the card, so a house you cannot afford yet is still there to look at.
            var houseView = SidUI.Scroll(col, out list);
            houseView.Size(0, 340);
            var houseFit = houseView.GetComponent<LayoutElement>();
            houseFit.minHeight = 220; houseFit.flexibleHeight = 1;
            var stack = list.gameObject.AddComponent<VerticalLayoutGroup>();
            stack.spacing = 10; stack.padding = new RectOffset(2, 10, 2, 2);
            stack.childAlignment = TextAnchor.UpperLeft;
            stack.childControlWidth = true; stack.childControlHeight = true;
            stack.childForceExpandWidth = true; stack.childForceExpandHeight = false;
            SidUI.Fit(list);
            houseScroll = houseView.GetComponent<ScrollRect>();
            info = Line(col, renovating
                ? "The house you choose goes up where yours stands now. Your furniture and paint come along, and your " + (own != null ? hs.Type(own.type)?.label ?? "house" : "house")
                    + " is part-exchanged, so you only pay the difference. A two-lot house takes the lot next door as well: the neighbour there sells up and moves away."
                : visiting
                ? "Your house and everything in it will stand here while you're in this town; your home in your own town stays where it is. Or buy one of the other houses for this lot: it becomes your house everywhere, your furniture comes along, and you only pay the difference."
                : hs.Online ? "This becomes your home, here and in your own town. Next time you join a town you'll choose a lot there."
                : own != null
                ? "You'll move from " + (from != null ? from.label : "your house") + ". Your furniture and paint come too, and the old lot goes back on the market."
                : hs.Neighborhood ? "Browse every free lot with the arrows. Confirming makes this your permanent home for this adventure and your neighbours move into the remaining lots. Cancel to keep exploring."
                : "Browse every free lot with the arrows. This becomes your home: it's on your map, and it's where you'll head back to.", 20, SidUI.Body, SidUI.InkSoft, -1);
            var spacer = SidUI.New("Spacer", col); spacer.Flex(1, 1);
            wallet = Line(col, "", 20, SidUI.Bold, SidUI.InkSoft, 28);
            var cancelRow = SidUI.HStack(col, 14, 0, TextAnchor.MiddleRight); cancelRow.Size(0, 66);
            SidUI.Button(cancelRow, "Cancel", SidWindows.CloseTop, SidUI.Style.Secondary, 24, 170, 62);

            // middle-bottom plot browser: left / Select house / right, with a lot counter above
            var bar = SidUI.New("Plot bar", transform);
            bar.At(new Vector2(0.5f, 0), new Vector2(0, 28), new Vector2(760, 150));
            var chrome = SidUI.Panel(bar, new Color(1, 0.985f, 0.955f, 0.94f), SidUI.RoundLg, "Chrome", true);
            ((RectTransform)chrome.transform).Fill();
            counter = SidUI.Label(chrome.transform, "", 22, SidUI.Bold, SidUI.InkSoft, TextAnchor.MiddleCenter);
            counter.rectTransform.Place(new Vector2(0, 1), Vector2.one, new Vector2(24, -48), new Vector2(-24, -10));
            var row = SidUI.HStack(chrome.transform, 18, 0, TextAnchor.MiddleCenter);
            row.Place(Vector2.zero, new Vector2(1, 0), new Vector2(28, 18), new Vector2(-28, 90));
            prev = SidUI.Button(row, "<", () => LoadPlot((plotIndex + free.Count - 1) % free.Count), SidUI.Style.Secondary, 32, 90, 70);
            build = SidUI.Button(row, renovating ? "Buy house" : "Select house", Confirm, SidUI.Style.Primary, 26, 360, 70);
            next = SidUI.Button(row, ">", () => LoadPlot((plotIndex + 1) % free.Count), SidUI.Style.Secondary, 32, 90, 70);
            bool many = free.Count > 1;
            prev.gameObject.SetActive(many); next.gameObject.SetActive(many);
        }

        static Text Line(Transform parent, string text, int size, Font font, Color color, float height)
        {
            var t = SidUI.Label(parent, text, size, font, color, TextAnchor.UpperLeft);
            t.rectTransform.Size(0, height > 0 ? height : SidUI.TextHeight(t, 532) + 6);
            return t;
        }

        void StepPlot(int delta)
        {
            if (free.Count <= 1) return;
            LoadPlot((plotIndex + delta + free.Count) % free.Count);
            SidAudio.Click();
        }

        void LoadPlot(int index)
        {
            if (view) view.selected = false;
            plotIndex = Mathf.Clamp(index, 0, free.Count - 1);
            plot = free[plotIndex]; framed = null;
            view = renovating ? null : hs.View(plot); if (view) view.selected = true;

            options.Clear();
            var opts = renovating ? hs.RenovationTypes(plot) : hs.ChooserTypes(plot);
            opts.Sort((a, b) => a.Cost.CompareTo(b.Cost));
            options.AddRange(opts);
            var own = hs.Owned;
            if (options.Count == 0 || renovating && (own == null || !options.Exists(t => t.id != own.type))) { SidWindows.CloseTop(); return; }

            // keep the cottage you were previewing (or the one you already own) when it still fits; renovating starts on
            // the first house for sale that is bigger than yours (the list is cheapest first)
            string want = renovating ? preferType : own != null ? own.type : preferType;
            int i = !string.IsNullOrEmpty(want) ? options.FindIndex(t => t.id == want) : -1;
            if (i < 0 && renovating)
            {
                int ownCost = hs.Type(own.type)?.Cost ?? 0;
                i = options.FindIndex(t => t.id != own.type && SidHouseOffers.ForSale(t.id) && t.Cost > ownCost);
                if (i < 0) i = options.FindIndex(t => t.id != own.type);
            }
            sel = Mathf.Max(0, i);

            if (title) { title.text = plot.label; title.rectTransform.Size(0, 54); }
            if (blurb)
            {
                blurb.text = plot.blurb ?? "";
                blurb.rectTransform.Size(0, SidUI.TextHeight(blurb, 532) + 6);
            }
            if (counter) counter.text = free.Count > 1
                ? "Free lot " + (plotIndex + 1) + " of " + free.Count + "  ·  " + plot.label
                : plot.label;

            Select(sel);            // (frames the lot, or both lots for a two-lot house)
        }

        /// <summary>Hide nearby trees/shrubs on this machine only while the claim camera looks at a lot,
        /// so crowns don't sit in the middle of the house preview. Other players keep seeing them.</summary>
        void ClearTreesAround(SidHousePlot p)
        {
            RestoreTrees();
            if (p == null) return;
            var center = p.World(0, 0);
            float reach = Mathf.Max(TreeClear, Mathf.Max(p.size.x, p.size.y) * 0.5f + 14f);
            float reachSq = reach * reach;
            void Hide(Renderer r)
            {
                if (!r || !r.enabled || r.forceRenderingOff || !SidFoliage.Qualifies(r)) return;
                var b = r.bounds;
                var d = b.center - center; d.y = 0;
                if (d.sqrMagnitude > reachSq && !p.Contains(b.center, TreeClear * 0.35f)) return;
                r.forceRenderingOff = true;
                hiddenTrees.Add(r);
            }
            if (foliageMarkers == null) foliageMarkers = FindObjectsByType<SidFoliage>(FindObjectsSortMode.None);
            if (foliageMarkers.Length > 0) foreach (var m in foliageMarkers) if (m) foreach (var r in m.Renderers) Hide(r);
            else foreach (var r in FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None)) Hide(r);
        }

        void RestoreTrees()
        {
            for (int i = 0; i < hiddenTrees.Count; i++)
            {
                var r = hiddenTrees[i];
                if (r) r.forceRenderingOff = false;
            }
            hiddenTrees.Clear();
        }

        void Tiles()
        {
            SidUI.Clear(list);
            for (int i = 0; i < options.Count; i++)
            {
                var t = options[i]; int k = i; bool on = i == sel;
                var b = SidUI.Button(list, "", () => Select(k), SidUI.Style.Tile, 22, 0, 112);
                var br = (RectTransform)b.transform;
                if (on)
                {
                    var face = b.targetGraphic.gameObject;
                    var o = face.GetComponent<Outline>(); if (!o) o = face.AddComponent<Outline>();
                    o.effectColor = SidUI.Sage; o.effectDistance = new Vector2(3, -3);
                }
                var sw = SidUI.Icon(br, SidUI.Circle, t.swatch, 58); ((RectTransform)sw.transform).At(new Vector2(0, 0.5f), new Vector2(22, 2), new Vector2(58, 58));
                sw.gameObject.AddComponent<Outline>().effectColor = new Color(0, 0, 0, 0.15f);
                var name = SidUI.Label(br, t.label, 25, SidUI.Heavy, SidUI.Ink, TextAnchor.LowerLeft); ((RectTransform)name.transform).Place(new Vector2(0, 0.5f), new Vector2(1, 1), new Vector2(98, 0), new Vector2(-210, -12));
                var desc = SidUI.Label(br, t.desc + "  ·  " + t.dims, 19, SidUI.Body, SidUI.InkSoft, TextAnchor.UpperLeft); ((RectTransform)desc.transform).Place(new Vector2(0, 0), new Vector2(1, 0.5f), new Vector2(98, 8), new Vector2(-24, -2));
                br.Size(0, Mathf.Max(112, 2 * (SidUI.TextHeight(desc, 410) + 10)));
                int cost = hs.CostFor(t, plot), coins = SidSave.State.coins;
                bool visiting = !renovating && hs.Online && hs.Owned != null, yours = (visiting || renovating) && hs.Owned != null && hs.Owned.type == t.id;
                bool forSale = SidHouseOffers.ForSale(t.id);         // (the Harbour Office may list a house it doesn't sell)
                bool fits = !visiting || hs.FitsHomeLot(t);           // (bought in an online town, it's your house at home too)
                bool afford = coins >= cost;
                string price = yours ? (renovating ? "Yours" : "Free")
                    : !forSale ? "Not for sale"
                    : !fits ? "Look only"
                    : cost == 0 ? "Free"
                    : !afford ? "Need " + (cost - coins).ToString("N0") + " more"
                    : (hs.Owned != null ? "+" : "") + cost.ToString("N0");
                var tag = SidUI.Panel(br, yours || (forSale && fits && cost == 0) ? SidUI.Sage : !forSale || !fits ? SidUI.InkSoft : !afford ? SidUI.Coral : SidUI.Gold, SidUI.Pill, "Price");
                ((RectTransform)tag.transform).At(new Vector2(1, 1), new Vector2(-16, -14), new Vector2(!yours && (!forSale || fits && cost > 0 && !afford) ? 188 : 124, 38));
                var tt = SidUI.Label(tag.transform, price, 17, SidUI.Heavy, Color.white, TextAnchor.MiddleCenter); ((RectTransform)tt.transform).Fill(6);
                tt.resizeTextForBestFit = true; tt.resizeTextMinSize = 12; tt.resizeTextMaxSize = tt.fontSize;
            }
        }

        void Select(int i)
        {
            sel = Mathf.Clamp(i, 0, options.Count - 1);
            var t = options[sel];
            preferType = t.id;
            if (ghost) Destroy(ghost);
            if (renovating) hs.PreviewClear(plot, t);       // your house (and a neighbour's, for two lots) steps aside
            ghost = hs.MakeGhost(plot, t);
            var site = plot.Site(t);            // a two-lot house: both lots in view
            if (site != framed) { framed = site; hs.FramePlot(site); ClearTreesAround(site); }
            Tiles();
            int cost = hs.CostFor(t, plot), coins = SidSave.State.coins;
            bool moving = hs.Owned != null, visiting = !renovating && moving && hs.Online, yours = (visiting || renovating) && moving && hs.Owned.type == t.id;
            bool forSale = yours || SidHouseOffers.ForSale(t.id);      // (your own house comes along whatever the office says)
            bool afford = yours || coins >= cost;
            bool lookOnly = visiting && !yours;
            if (renovating)
            {
                SidUI.SetLabel(build, yours ? "This is your house"
                    : !forSale ? "Not for sale right now"
                    : !afford ? "Need " + (cost - coins).ToString("N0") + " more coins"
                    : "Buy house" + (cost > 0 ? "  ·  " + cost.ToString("N0") : "  ·  free"));
                build.interactable = !yours && forSale && afford;
                var ownLabel = hs.Type(hs.Owned.type)?.label ?? "house";
                wallet.text = "You have " + coins.ToString("N0") + " coins"
                    + (yours ? "  ·  this is the house you live in now"
                    : cost > 0 ? "  ·  you only pay the difference to your " + ownLabel : "  ·  a smaller house costs nothing")
                    + (!yours && hs.NeighbourMovesFor(plot, t) ? "  ·  the neighbour next door sells you their lot" : "")
                    + (!forSale ? "  ·  the Harbour Office has taken it off the market for now" : "")
                    + (forSale && !afford ? "  ·  every house stays in the list, so you can still look" : "");
            }
            else
            {
                // in an online town your own house comes along for free, and any other house for sale can be bought for this
                // lot instead: it then becomes your house everywhere, so it has to fit your home lot as well
                bool fits = !visiting || yours || hs.FitsHomeLot(t);
                lookOnly = visiting && !yours && !fits;
                SidUI.SetLabel(build, lookOnly ? "Look only  ·  doesn't fit your home lot"
                    : !forSale ? "Not for sale right now"
                    : !afford ? "Need " + (cost - coins).ToString("N0") + " more coins"
                    : visiting ? (yours ? "Choose this lot  ·  free" : "Buy and build here" + (cost > 0 ? "  ·  " + cost.ToString("N0") : "  ·  free"))
                    : moving ? "Move here" + (cost > 0 ? "  ·  " + cost.ToString("N0") : "  ·  free")
                    : "Select house" + (cost > 0 ? "  ·  " + cost.ToString("N0") : ""));
                build.interactable = afford && !lookOnly && forSale;
                var ownedName = visiting ? hs.Type(hs.Owned.type)?.label : null;
                if (string.IsNullOrEmpty(ownedName)) ownedName = "house";
                bool ownNeedsTwo = visiting && hs.Type(hs.Owned.type)?.lots > 1 && !options.Exists(o => o.id == hs.Owned.type);
                wallet.text = ownNeedsTwo && yours ? "Your " + ownedName + " takes two lots side by side: choose a lot whose neighbour is free as well."
                    : visiting ? (yours
                        ? "Free: your " + ownedName + " comes along with everything in it. Or buy one of the others for this lot: you only pay the difference."
                        : lookOnly ? "This one doesn't fit your home lot in your own town, so it's here to look at. Your " + ownedName + " comes along for free."
                        : "You have " + coins.ToString("N0") + " coins  ·  it replaces your " + ownedName + " here and in your own town, your furniture comes along"
                            + (cost > 0 ? ", and you only pay the difference" : ", and a smaller house costs nothing")
                            + (hs.NeighbourMovesAtHome(t) ? "  ·  at home it takes the lot next door as well: that neighbour sells up" : ""))
                    : "You have " + coins.ToString("N0") + " coins" + (moving ? (cost > 0 ? "  ·  you only pay the difference" : "")
                    : "  ·  the town's welcome deed covers your first cottage")
                    + (!forSale ? "  ·  the Harbour Office has taken this one off the market for now" : "")
                    + (forSale && !afford ? "  ·  every house stays in the list, so you can still look" : "");
            }
            wallet.rectTransform.Size(0, SidUI.TextHeight(wallet, 532) + 6);
            var column = (RectTransform)wallet.transform.parent;
            LayoutRebuilder.ForceRebuildLayoutImmediate(column);
            var fit = column.parent.GetComponent<SidScreenFit>();
            fit.designSize = new Vector2(600, Mathf.Max(900, LayoutUtility.GetPreferredHeight(column)));
            fit.Refresh();
            RevealSelected();
        }

        /// <summary>Keep the cottage you are looking at inside the scrolling list.</summary>
        void RevealSelected()
        {
            if (!houseScroll || sel < 0 || sel >= list.childCount) return;
            LayoutRebuilder.ForceRebuildLayoutImmediate(list);
            var item = (RectTransform)list.GetChild(sel);
            var content = houseScroll.content;
            float contentH = content.rect.height, viewH = houseScroll.viewport.rect.height;
            if (contentH <= viewH + 1f) { houseScroll.verticalNormalizedPosition = 1f; return; }
            float top = -item.anchoredPosition.y, bottom = top + item.rect.height, maxScroll = contentH - viewH;
            float scrolled = (1f - houseScroll.verticalNormalizedPosition) * maxScroll;
            if (top < scrolled) scrolled = top;
            else if (bottom > scrolled + viewH) scrolled = bottom - viewH;
            houseScroll.verticalNormalizedPosition = 1f - Mathf.Clamp01(scrolled / maxScroll);
        }

        void Confirm()
        {
            var t = options[sel]; int cost = hs.CostFor(t, plot);
            if (renovating)
            {
                if (!hs.CanRenovate || hs.Owned == null || hs.Owned.type == t.id || !SidHouseOffers.ForSale(t.id)) { SidAudio.Play("ui_error", 0.5f, true); return; }
            }
            else
            {
                if (!hs.IsFree(plot.id)) { SidWindows.CloseTop(); return; }
                bool visiting = hs.Online && hs.Owned != null, comesAlong = visiting && hs.Owned.type == t.id;
                if (!comesAlong && !SidHouseOffers.ForSale(t.id) || visiting && !comesAlong && !hs.FitsHomeLot(t)) { SidAudio.Play("ui_error", 0.5f, true); return; }
            }
            if (SidSave.State.coins < cost) { SidAudio.Play("ui_error", 0.5f, true); return; }
            confirmed = true;
            var g = ghost; ghost = null;
            if (view) view.selected = false;
            SidWindows.CloseTop();                 // back to Play for a moment; the build cutscene takes over at once
            if (renovating) hs.Renovate(t, g); else hs.Build(plot, t, g, cost);
        }

        public bool TestConfirm()
        {
            if (!build || !build.interactable || !renovating && !hs.IsFree(plot.id)) return false;
            Confirm(); return true;
        }
        /// <summary>Select the listed house with this id (tests); false when it isn't listed.</summary>
        public bool TestSelect(string typeId)
        {
            int i = options.FindIndex(t => t.id == typeId);
            if (i < 0) return false;
            Select(i); return true;
        }
        /// <summary>The selected house can be built/bought right now (tests).</summary>
        public bool TestCanConfirm => build && build.interactable;
        /// <summary>The ids of the houses listed, in order (tests).</summary>
        public List<string> TestListed => options.ConvertAll(t => t.id);

        void Update()
        {
            if (Input.GetKeyDown(KeyCode.LeftArrow) || Input.GetKeyDown(KeyCode.A)) StepPlot(-1);
            if (Input.GetKeyDown(KeyCode.RightArrow) || Input.GetKeyDown(KeyCode.D)) StepPlot(1);
            if (Input.GetKeyDown(KeyCode.UpArrow)) { Select((sel + options.Count - 1) % options.Count); SidAudio.Click(); }
            if (Input.GetKeyDown(KeyCode.DownArrow)) { Select((sel + 1) % options.Count); SidAudio.Click(); }
            if ((Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter)) && build && build.interactable) Confirm();
        }

        void OnDestroy()
        {
            SidHouseOffers.Changed -= OffersChanged;
            RestoreTrees();
            if (ghost) Destroy(ghost);
            if (view) view.selected = false;
            if (!confirmed && hs) hs.EndPreview();     // renovating, cancelled: your house stands again
            if (Current == this) Current = null;
            // cancelled: SidWindows put the game back in Play, which hands the camera back to the follow view
            if (!confirmed && SidCamera.I && SidCamera.I.mode == SidCamera.CamMode.Shot && SidGame.I && SidGame.I.Mode == SidGame.GameMode.Play) SidCamera.I.mode = SidCamera.CamMode.Follow;
        }
    }
}
