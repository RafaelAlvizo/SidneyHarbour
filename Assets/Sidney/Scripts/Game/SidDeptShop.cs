using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace SidneyHarbor.Game
{
    /// <summary>The department store's shop window: one full-screen online-storefront page, reused by all five sections.
    /// <see cref="Open"/> builds it for one section (<see cref="SidDeptCatalog"/>): a top bar with the store's name, the breadcrumb
    /// and the round close button; the section's banner (its cloud sign, name and tagline); filter chips (the room the items come
    /// from, then their category) and the item count; the product grid (a card per item: its preview picture, name and price, or
    /// "Price coming soon"), and beside it the selected item's details with the Buy button, which only works for an active item
    /// with a price the Harbour Office has set; a footer with Esc, where the catalog comes from and a big Close button.  An empty
    /// catalog says "No items available yet".  The catalog is re-read from Firebase when the shop opens and every 20 s while it is
    /// open, and the page follows any change at once.  It goes on the window stack (<see cref="SidWindows.Push"/>), so the game is
    /// in Window mode while it is open: the character stands still, the camera and the HUD rest, the cursor is free; Esc, the
    /// cross or Close shut it and the stack gives the controls back where the player stood.</summary>
    public sealed class SidDeptShop : MonoBehaviour
    {
        public static SidDeptShop Current { get; private set; }
        public static bool IsOpen => Current && Current.root;
        /// <summary>Raised when a product card is clicked (selected).</summary>
        public static event Action<SidDeptSection, SidDeptItem> ItemChosen;
        /// <summary>Raised after an item was bought (coins spent, the item in the bag).</summary>
        public static event Action<SidDeptSection, SidDeptItem> ItemBought;

        public SidDeptSection Section { get; private set; }
        GameObject root;
        Button closeButton, crossButton, buyButton;
        Text titleText, countText, emptyText, statusText, coinsText;
        Text dName, dMeta, dDesc, dPrice, dNote;
        RawImage dPicture;
        RectTransform grid, area, roomRow, catRow, detail, emptyRoot;
        bool closing;
        string room = "", category = "";       // "" = all
        /// <summary>"Show free" (SH-068): only the items given away.  Remembered from one section to the next.</summary>
        static bool freeOnly;
        Button freeButton;
        RectTransform freeEmpty;
        SidDeptItem selected;
        readonly List<(SidDeptItem item, Button card, Image ring, Text price)> cards = new List<(SidDeptItem, Button, Image, Text)>();

        // the page's own palette on top of SidUI's (cream paper, warm ink)
        static readonly Color Bar = SidUI.Hex("#FFFDF8"), Line = SidUI.Hex("#EADCC6"), Field = SidUI.Hex("#F6ECDC"), PriceInk = SidUI.Hex("#C98A1E"), Muted = SidUI.Hex("#A09083"),
            FreeInk = SidUI.Hex("#3E9A6A");
        const float DetailW = 500;

        /// <summary>Open the shop of one section (null if the section is unknown or a shop is already open).</summary>
        public static SidDeptShop Open(string sectionId)
        {
            var s = SidDeptCatalog.Get(sectionId);
            if (s == null || IsOpen || !SidGame.I) return null;
            var bg = SidUI.Panel(SidUI.RootRT, SidUI.Paper, null, "Department store shop " + s.id); bg.sprite = null; bg.raycastTarget = true;
            var rt = ((RectTransform)bg.transform).Fill(); rt.SetAsLastSibling();
            var shop = bg.gameObject.AddComponent<SidDeptShop>();
            shop.root = bg.gameObject; shop.Section = s; Current = shop;
            shop.Build(rt);
            SidWindows.Push(bg.gameObject, shop.OnClosed);
            SidAudio.Play("ui_open", 0.5f, true);
            SidDeptCatalog.Changed += shop.OnCatalogChanged;
            SidDeptCatalog.Refresh();
            return shop;
        }

        /// <summary>Close the open shop (the same as its Close button).</summary>
        public static void CloseCurrent() { if (IsOpen) Current.Close(); }

        public void Close()
        {
            if (closing || !root) return;
            if (SidWindows.IsTracked(root)) SidWindows.CloseTop();      // the stack runs OnClosed, destroys the page and gives control back
            else { OnClosed(); Destroy(root); }
        }

        void OnClosed()
        {
            closing = true;
            SidDeptCatalog.Changed -= OnCatalogChanged;
            if (Current == this) Current = null;
            SidAudio.Play("pop", 0.35f, true);
        }

        void OnDestroy() { SidDeptCatalog.Changed -= OnCatalogChanged; if (Current == this) Current = null; }

        void Update()
        {
            if (closing || !root) return;
            SidDeptCatalog.Refresh();                       // throttled: at most every 20 s after a good read
            if (statusText && Time.frameCount % 30 == 0) statusText.text = SidDeptCatalog.SourceText;
        }

        void OnCatalogChanged()
        {
            if (closing || !root) return;
            Section = SidDeptCatalog.Get(Section.id) ?? Section;
            Refill();
        }

        // ------------------------------------------------------------------ the page
        void Build(RectTransform page)
        {
            var s = Section;
            // ---- top bar: the store, the breadcrumb, the cross
            var bar = SidUI.Panel(page, Bar, null, "Top bar"); bar.sprite = null;
            ((RectTransform)bar.transform).Place(new Vector2(0, 1), new Vector2(1, 1), new Vector2(0, -84), Vector2.zero);
            var line = SidUI.Panel(bar.transform, Line, null, "Rule"); line.sprite = null; ((RectTransform)line.transform).Place(Vector2.zero, new Vector2(1, 0), Vector2.zero, new Vector2(0, 3));
            var badge = SidUI.Panel(bar.transform, SidUI.Hex("#D9783F"), SidUI.Circle, "Store badge");
            ((RectTransform)badge.transform).At(new Vector2(0, 0.5f), new Vector2(48, 0), new Vector2(56, 56));      // At: the pivot is the anchor (the left edge)
            var bagIcon = SidUI.Label(badge.transform, "SH", 22, SidUI.Heavy, Color.white, TextAnchor.MiddleCenter); bagIcon.rectTransform.Fill();
            SidUI.Label(bar.transform, "Sidney Harbour", 17, SidUI.Bold, SidUI.InkSoft, TextAnchor.LowerLeft, "Store name small").rectTransform.Place(new Vector2(0, 0.5f), new Vector2(0, 1), new Vector2(118, 0), new Vector2(520, -10));
            SidUI.Label(bar.transform, "Department Store", 28, SidUI.Heavy, SidUI.Ink, TextAnchor.UpperLeft, "Store name").rectTransform.Place(Vector2.zero, new Vector2(0, 0.5f), new Vector2(118, 6), new Vector2(520, 4));
            var crumb = SidUI.Label(bar.transform, "Department Store  ›  <b>" + s.name + "</b>", 21, SidUI.Body, SidUI.InkSoft, TextAnchor.MiddleCenter, "Breadcrumb");
            crumb.rectTransform.Place(new Vector2(0.5f, 0), new Vector2(0.5f, 1), new Vector2(-420, 0), new Vector2(420, 0));
            coinsText = SidUI.Label(bar.transform, "", 21, SidUI.Heavy, PriceInk, TextAnchor.MiddleRight, "Coins");
            coinsText.rectTransform.Place(new Vector2(1, 0), new Vector2(1, 1), new Vector2(-440, 0), new Vector2(-124, 0));
            crossButton = SidUI.CloseButton(bar.transform, Close, 52); crossButton.name = "Button Close (cross)";
            ((RectTransform)crossButton.transform).At(new Vector2(1, 0.5f), new Vector2(-50, 0), new Vector2(52, 52));

            // ---- the section's banner: its cloud sign, name and tagline
            var hero = SidUI.Panel(page, s.color, SidUI.RoundLg, "Section banner", true);
            var hr = ((RectTransform)hero.transform).Place(new Vector2(0, 1), new Vector2(1, 1), new Vector2(64, -196), new Vector2(-64, -96));
            float signW = 200;
            var signTex = Resources.Load<Texture2D>(s.sign);
            if (signTex)
            {
                var ri = SidUI.New("Section sign", hr).gameObject.AddComponent<RawImage>(); ri.texture = signTex; ri.raycastTarget = false;
                float h = 86, w = h * signTex.width / Mathf.Max(1f, signTex.height); signW = w;
                ri.rectTransform.At(new Vector2(0, 0.5f), new Vector2(24, 0), new Vector2(w, h));
            }
            titleText = SidUI.Label(hr, s.name, 42, SidUI.Heavy, Color.white, TextAnchor.LowerLeft, "Section name");
            titleText.rectTransform.Place(new Vector2(0, 0.5f), new Vector2(1, 1), new Vector2(signW + 52, -6), new Vector2(-40, -8));
            titleText.gameObject.AddComponent<Shadow>().effectColor = new Color(0, 0, 0, 0.18f);
            var tag = SidUI.Label(hr, s.tagline, 20, SidUI.Bold, new Color(1, 1, 1, 0.92f), TextAnchor.UpperLeft, "Tagline");
            tag.rectTransform.Place(Vector2.zero, new Vector2(1, 0.5f), new Vector2(signW + 54, 10), new Vector2(-40, -4));

            // ---- filters: the rooms, then the categories; the item count
            roomRow = SidUI.New("Room filters", page); roomRow.Place(new Vector2(0, 1), new Vector2(1, 1), new Vector2(64, -258), new Vector2(-64 - DetailW - 24 - 220, -208));
            var rl = roomRow.gameObject.AddComponent<HorizontalLayoutGroup>(); rl.spacing = 12; rl.childAlignment = TextAnchor.MiddleLeft; rl.childControlWidth = rl.childControlHeight = true; rl.childForceExpandWidth = rl.childForceExpandHeight = false;
            catRow = SidUI.New("Category filters", page); catRow.Place(new Vector2(0, 1), new Vector2(1, 1), new Vector2(64, -306), new Vector2(-64 - DetailW - 24 - 250, -266));
            // SH-068: the free shelf, on its own switch at the end of the filters
            freeButton = SidUI.Button(page, "Show free", () => { freeOnly = !freeOnly; SidAudio.Play("paper", 0.4f, true); Refill(); }, SidUI.Style.Secondary, 20, 236, 46);
            freeButton.name = "Filter Show free";
            // (At pins the top-right corner: level with the category chips, clear of the grid below them)
            ((RectTransform)freeButton.transform).At(new Vector2(1, 1), new Vector2(-64 - DetailW - 24, -264), new Vector2(236, 44));
            var cl = catRow.gameObject.AddComponent<HorizontalLayoutGroup>(); cl.spacing = 10; cl.childAlignment = TextAnchor.MiddleLeft; cl.childControlWidth = cl.childControlHeight = true; cl.childForceExpandWidth = cl.childForceExpandHeight = false;
            countText = SidUI.Label(page, "", 24, SidUI.Heavy, SidUI.Ink, TextAnchor.MiddleRight, "Item count");
            countText.rectTransform.Place(new Vector2(1, 1), new Vector2(1, 1), new Vector2(-64 - DetailW - 24 - 220, -258), new Vector2(-64 - DetailW - 24, -208));

            // ---- the product grid (a scrolling area of cards)
            var areaImg = SidUI.Panel(page, Bar, SidUI.RoundLg, "Product area");
            area = ((RectTransform)areaImg.transform).Place(Vector2.zero, Vector2.one, new Vector2(64, 76), new Vector2(-64 - DetailW - 24, -316));
            var view = SidUI.Scroll(area, out grid); view.Fill(20); view.name = "Product grid view";
            grid.name = "Product grid";
            var gl = grid.gameObject.AddComponent<GridLayoutGroup>(); gl.cellSize = new Vector2(250, 318); gl.spacing = new Vector2(22, 22);
            gl.padding = new RectOffset(8, 8, 8, 8); gl.constraint = GridLayoutGroup.Constraint.Flexible; gl.childAlignment = TextAnchor.UpperLeft;
            SidUI.Fit(grid);

            // ---- the selected item's details
            BuildDetail(page);

            // ---- footer: Esc, where the catalog comes from, the Close button
            var hint = SidUI.KeyHint(page, "Esc", "Close the shop", 19);
            hint.At(new Vector2(0, 0), new Vector2(200, 38), new Vector2(300, 40));
            statusText = SidUI.Label(page, SidDeptCatalog.SourceText, 19, SidUI.Body, SidUI.InkSoft, TextAnchor.MiddleCenter, "Catalog status");
            statusText.rectTransform.At(new Vector2(0.5f, 0), new Vector2(0, 38), new Vector2(800, 36));
            closeButton = SidUI.Button(page, "Close", Close, SidUI.Style.Primary, 23, 200, 50);
            closeButton.name = "Button Close";
            ((RectTransform)closeButton.transform).At(new Vector2(1, 0), new Vector2(-164, 38), new Vector2(200, 50));

            Refill();
        }

        void BuildDetail(RectTransform page)
        {
            var panel = SidUI.Panel(page, Bar, SidUI.RoundLg, "Item details", true);
            detail = ((RectTransform)panel.transform).Place(new Vector2(1, 0), new Vector2(1, 1), new Vector2(-64 - DetailW, 76), new Vector2(-64, -208));
            var picBg = SidUI.Panel(detail, Field, SidUI.RoundLg, "Picture");
            ((RectTransform)picBg.transform).Place(new Vector2(0, 1), new Vector2(1, 1), new Vector2(24, -330), new Vector2(-24, -20));
            dPicture = SidUI.New("Image", picBg.transform).gameObject.AddComponent<RawImage>(); dPicture.raycastTarget = false; dPicture.rectTransform.Fill(10);
            KeepSquare(dPicture);
            dName = SidUI.Label(detail, "", 32, SidUI.Heavy, SidUI.Ink, TextAnchor.UpperLeft, "Name");
            dName.rectTransform.Place(new Vector2(0, 1), new Vector2(1, 1), new Vector2(28, -406), new Vector2(-28, -338));
            dName.horizontalOverflow = HorizontalWrapMode.Wrap; dName.verticalOverflow = VerticalWrapMode.Truncate; dName.lineSpacing = 0.9f; dName.resizeTextForBestFit = true; dName.resizeTextMinSize = 20; dName.resizeTextMaxSize = 30;
            dMeta = SidUI.Label(detail, "", 21, SidUI.Bold, SidUI.InkSoft, TextAnchor.UpperLeft, "Room and category");
            dMeta.rectTransform.Place(new Vector2(0, 1), new Vector2(1, 1), new Vector2(28, -436), new Vector2(-28, -410));
            dDesc = SidUI.Label(detail, "", 21, SidUI.Body, SidUI.Ink, TextAnchor.UpperLeft, "Description");
            dDesc.rectTransform.Place(new Vector2(0, 0), new Vector2(1, 1), new Vector2(28, 196), new Vector2(-28, -442));
            dDesc.horizontalOverflow = HorizontalWrapMode.Wrap; dDesc.verticalOverflow = VerticalWrapMode.Truncate;
            dPrice = SidUI.Label(detail, "", 34, SidUI.Heavy, PriceInk, TextAnchor.MiddleLeft, "Price");
            dPrice.rectTransform.Place(Vector2.zero, new Vector2(1, 0), new Vector2(28, 142), new Vector2(-28, 192));
            dNote = SidUI.Label(detail, "", 19, SidUI.Body, SidUI.InkSoft, TextAnchor.UpperLeft, "Price note");
            dNote.rectTransform.Place(Vector2.zero, new Vector2(1, 0), new Vector2(28, 98), new Vector2(-28, 142));
            dNote.horizontalOverflow = HorizontalWrapMode.Wrap;
            buyButton = SidUI.Button(detail, "Buy", Buy, SidUI.Style.Primary, 28, DetailW - 56, 72);
            buyButton.name = "Button Buy";
            ((RectTransform)buyButton.transform).At(new Vector2(0.5f, 0), new Vector2(0, 24), new Vector2(DetailW - 56, 72));
        }

        /// <summary>Rebuild the filters, the cards and the details from the section's catalog (keeps the filters and the
        /// selected item when they still exist).</summary>
        void Refill()
        {
            var s = Section;
            var stock = s.items;
            int freeHere = stock.Count(i => i.free);
            var all = freeOnly ? stock.Where(i => i.free).ToList() : stock;
            if (freeButton)
            {
                SidUI.SetLabel(freeButton, (freeOnly ? "✓ " : "") + "Show free (" + freeHere + ")");
                SidUI.SetChoice(freeButton, freeOnly);
            }
            var rooms = all.Select(i => i.room ?? "").Where(r => r.Length > 0).Distinct().ToList();
            if (room.Length > 0 && !rooms.Contains(room)) room = "";
            var inRoom = all.Where(i => room.Length == 0 || i.room == room).ToList();
            var cats = inRoom.Select(i => i.category ?? "").Where(c => c.Length > 0).Distinct().ToList();
            if (category.Length > 0 && !cats.Contains(category)) category = "";
            var shown = inRoom.Where(i => category.Length == 0 || i.category == category).ToList();

            // filters: rooms only when the section holds more than one; categories when there is more than one to pick
            SidUI.Clear(roomRow); SidUI.Clear(catRow);
            if (rooms.Count > 1)
            {
                Chip(roomRow, "All rooms", room.Length == 0, () => { room = ""; category = ""; Refill(); }, 22, 54);
                foreach (var r in rooms) { var rr = r; Chip(roomRow, r, room == r, () => { room = rr; category = ""; Refill(); }, 22, 54); }
            }
            else if (cats.Count > 1)        // one room (the garden): its categories go on the first row
            {
                Chip(roomRow, "All", category.Length == 0, () => { category = ""; Refill(); }, 22, 54);
                foreach (var c in cats) { var cc = c; Chip(roomRow, c, category == c, () => { category = cc; Refill(); }, 22, 54); }
            }
            if (rooms.Count > 1 && cats.Count > 1)
            {
                Chip(catRow, "All", category.Length == 0, () => { category = ""; Refill(); }, 19, 44);
                foreach (var c in cats) { var cc = c; Chip(catRow, c, category == c, () => { category = cc; Refill(); }, 19, 44); }
            }

            int n = shown.Count;
            countText.text = n == 0 ? "0 items" : n == 1 ? "1 item" : n + " items";
            coinsText.text = "You have " + (SidSave.State != null ? SidSave.State.coins : 0) + " coins";
            statusText.text = SidDeptCatalog.SourceText;

            SidUI.Clear(grid); cards.Clear();
            foreach (var item in shown) Card(item);
            if (emptyRoot) { emptyRoot.gameObject.SetActive(false); Destroy(emptyRoot.gameObject); emptyRoot = null; emptyText = null; }
            if (freeEmpty) { freeEmpty.gameObject.SetActive(false); Destroy(freeEmpty.gameObject); freeEmpty = null; }
            if (stock.Count == 0) BuildEmpty();
            else if (all.Count == 0) BuildFreeEmpty();
            detail.gameObject.SetActive(all.Count > 0);

            if (selected != null) selected = shown.FirstOrDefault(i => i.id == selected.id);
            if (selected == null) selected = shown.FirstOrDefault();
            ShowDetail();
        }

        void BuildEmpty()
        {
            var s = Section;
            emptyRoot = SidUI.New("Empty catalog", area); emptyRoot.Fill(24);
            var iconTex = Resources.Load<Texture2D>(s.icon);
            if (iconTex)
            {
                var disc = SidUI.Panel(emptyRoot, new Color(s.color.r, s.color.g, s.color.b, 0.16f), SidUI.Circle, "Icon disc");
                ((RectTransform)disc.transform).At(new Vector2(0.5f, 0.5f), new Vector2(0, 110), new Vector2(170, 170));
                var ri = SidUI.New("Icon", disc.transform).gameObject.AddComponent<RawImage>(); ri.texture = iconTex; ri.color = s.color; ri.raycastTarget = false;
                ri.rectTransform.At(new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(110, 110));
            }
            emptyText = SidUI.Label(emptyRoot, "No items available yet", 46, SidUI.Heavy, SidUI.Ink, TextAnchor.MiddleCenter, "Empty message");
            emptyText.rectTransform.At(new Vector2(0.5f, 0.5f), new Vector2(0, -30), new Vector2(1100, 70));
            var sub = SidUI.Label(emptyRoot, "New " + s.name + " products are on their way. Check back soon!", 26, SidUI.Body, SidUI.InkSoft, TextAnchor.MiddleCenter, "Empty note");
            sub.rectTransform.At(new Vector2(0.5f, 0.5f), new Vector2(0, -90), new Vector2(1100, 50));
        }

        /// <summary>"Show free" in a section that gives nothing away: where the free pieces are.</summary>
        void BuildFreeEmpty()
        {
            freeEmpty = SidUI.New("No free items", area); freeEmpty.Fill(24);
            var t = SidUI.Label(freeEmpty, "Nothing free in " + Section.name + " right now", 40, SidUI.Heavy, SidUI.Ink, TextAnchor.MiddleCenter, "Free empty message");
            t.rectTransform.At(new Vector2(0.5f, 0.5f), new Vector2(0, 40), new Vector2(1100, 60));
            var where = SidDeptCatalog.Sections.Where(x => x != Section && x.items.Any(i => i.free)).Select(x => x.name + " (" + x.items.Count(i => i.free) + ")").ToList();
            var sub = SidUI.Label(freeEmpty, where.Count > 0 ? "Free pieces wait in " + string.Join(", ", where) + "." : "Check back soon!", 26, SidUI.Body, SidUI.InkSoft, TextAnchor.MiddleCenter, "Free empty note");
            sub.rectTransform.At(new Vector2(0.5f, 0.5f), new Vector2(0, -20), new Vector2(1100, 50));
        }

        static Button Chip(RectTransform row, string label, bool on, Action click, int size, float h)
        {
            var b = SidUI.Button(row, label, click, SidUI.Style.Secondary, size, 0, h);
            b.name = "Filter " + label;
            var le = b.GetComponent<LayoutElement>() ?? b.gameObject.AddComponent<LayoutElement>();
            le.preferredWidth = Mathf.Max(h * 1.6f, label.Length * size * 0.56f + 48); le.preferredHeight = h; le.minHeight = h;
            SidUI.SetChoice(b, on);
            return b;
        }

        /// <summary>A product card: its picture, name and price (or "Price coming soon"); a click selects it.</summary>
        void Card(SidDeptItem item)
        {
            var s = Section;
            var b = SidUI.Button(grid, "", () => { selected = item; ShowDetail(); ItemChosen?.Invoke(Section, item); }, SidUI.Style.Tile, 22, 250, 318);
            b.name = "Item " + item.id;
            var ring = SidUI.Panel(b.transform, SidUI.Sage, SidUI.RoundLg, "Selected ring"); ring.raycastTarget = false;
            ((RectTransform)ring.transform).Place(Vector2.zero, Vector2.one, new Vector2(-5, -5), new Vector2(5, 5)); ring.transform.SetAsFirstSibling();
            ring.enabled = false;
            var face = b.targetGraphic.transform;
            var pic = SidUI.Panel(face, Field, SidUI.RoundLg, "Picture"); ((RectTransform)pic.transform).Place(new Vector2(0, 1), new Vector2(1, 1), new Vector2(14, -206), new Vector2(-14, -14));
            var tex = Picture(item);
            var ri = SidUI.New("Image", pic.transform).gameObject.AddComponent<RawImage>(); ri.raycastTarget = false;
            if (tex) { ri.texture = tex; ri.rectTransform.Fill(6); KeepSquare(ri); }
            else { ri.texture = Resources.Load<Texture2D>(s.icon); ri.color = new Color(s.color.r, s.color.g, s.color.b, 0.55f); ri.rectTransform.At(new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(96, 96)); }
            var nm = SidUI.Label(face, item.name ?? item.id, 21, SidUI.Heavy, SidUI.Ink, TextAnchor.UpperLeft, "Name");
            nm.rectTransform.Place(new Vector2(0, 0), new Vector2(1, 0), new Vector2(16, 46), new Vector2(-12, 104));
            nm.horizontalOverflow = HorizontalWrapMode.Wrap; nm.verticalOverflow = VerticalWrapMode.Truncate; nm.lineSpacing = 0.9f;
            bool shown = item.free || item.HasPrice;
            var price = SidUI.Label(face, item.PriceText, shown ? 22 : 19, shown ? SidUI.Heavy : SidUI.Bold, item.free ? FreeInk : item.HasPrice ? PriceInk : Muted, TextAnchor.MiddleLeft, "Price");
            price.rectTransform.Place(Vector2.zero, new Vector2(1, 0), new Vector2(16, 10), new Vector2(-12, 44));
            if (item.free)
            {
                // a green FREE tag on the picture's corner
                var tag = SidUI.Panel(pic.transform, FreeInk, SidUI.Pill, "Free tag"); tag.raycastTarget = false;
                ((RectTransform)tag.transform).At(new Vector2(0, 1), new Vector2(8, -8), new Vector2(84, 32));
                var tt = SidUI.Label(tag.transform, "FREE", 17, SidUI.Heavy, Color.white, TextAnchor.MiddleCenter, "Free tag text"); tt.rectTransform.Fill();
            }
            cards.Add((item, b, ring, price));
        }

        void ShowDetail()
        {
            foreach (var c in cards) if (c.ring) c.ring.enabled = selected != null && c.item.id == selected.id;
            var it = selected;
            if (!detail || it == null)
            {
                if (dName) { dName.text = ""; dMeta.text = ""; dDesc.text = Section.items.Count > 0 ? "Pick something to see it here." : ""; dPrice.text = ""; dNote.text = ""; dPicture.texture = null; dPicture.enabled = false; }
                if (buyButton) { buyButton.interactable = false; SidUI.SetLabel(buyButton, "Buy"); }
                return;
            }
            var tex = Picture(it);
            dPicture.texture = tex; dPicture.enabled = tex;
            dName.text = it.name;
            dMeta.text = string.Join("  ·  ", new[] { it.room, it.category }.Where(x => !string.IsNullOrEmpty(x)));
            int owned = SidSave.State != null ? SidSave.State.Count(it.id) : 0;
            dDesc.text = (it.description ?? "") + (owned > 0 ? "\n\nYou own " + owned + "." : "");
            dPrice.text = it.PriceText;
            dPrice.color = it.free ? FreeInk : it.HasPrice ? PriceInk : Muted; dPrice.fontSize = it.free || it.HasPrice ? 34 : 28;
            bool afford = (it.free || it.HasPrice) && SidSave.State != null && SidSave.State.coins >= it.Cost;
            dNote.text = !it.free && !it.HasPrice ? "This item can't be bought until its price is set." : !it.InThisGame ? "Not available in this version of the game."
                : it.free ? "A free piece for your home: delivered there, press H to decorate."
                : afford ? "Delivered to your home: press H there to decorate." : "You need " + (it.price.Value - (SidSave.State?.coins ?? 0)) + " more coins.";
            buyButton.interactable = it.Purchasable && afford;
            SidUI.SetLabel(buyButton, !it.Purchasable ? "Not for sale yet" : it.free ? "Get it free" : "Buy  ·  " + it.price.Value.ToString("N0", System.Globalization.CultureInfo.InvariantCulture) + " coins");
        }

        /// <summary>Buy the selected item: only an active item with a valid price, paid in coins, into the bag (delivered home).</summary>
        void Buy()
        {
            var it = selected;
            if (it == null || !it.Purchasable) { SidAudio.Play("ui_error", 0.45f, true); return; }
            var s = SidSave.State; int price = it.Cost;
            if (it.free)
            {
                // nothing to pay, so nothing waits at a player's checkout either
                s.Add(it.id, 1);
                SidSave.Save();
                SidAudio.Play("gift", 0.6f, true);
                SidHUD.I?.Toast(it.name + " is yours, free! It will be delivered to your home. Press H at home to decorate.", SidUI.Sage, 5);
                coinsText.text = "You have " + s.coins + " coins";
                ShowDetail();
                ItemBought?.Invoke(Section, it);
                return;
            }
            if (!s.Spend(price, it.name, "Department Store"))
            {
                SidHUD.I?.Toast("The " + SidDecorPlacement.Lower(it.name) + " is " + price + " coins - you have " + s.coins + ".", SidUI.Coral, 3.5f);
                SidAudio.Play("ui_error", 0.45f, true);
                return;
            }
            // Jobs: a player works the checkout, so the item waits in your basket until they check you out
            var held = it;
            if (SidJobCustomer.Hold(SidDepartmentStore.StoreId, it.name, price, "Department Store", () => { SidSave.State?.Add(held.id, 1); SidHUD.I?.Toast(held.name + " will be delivered to your home. Press H at home to decorate!", SidUI.Sage, 5); }))
            {
                coinsText.text = "You have " + s.coins + " coins";
                ShowDetail();
                return;
            }
            s.Add(it.id, 1);
            SidSave.Save();
            SidAudio.Play("coin", 0.6f);
            SidHUD.I?.Toast(it.name + " will be delivered to your home. Press H at home to decorate!", SidUI.Sage, 5);
            coinsText.text = "You have " + s.coins + " coins";
            ShowDetail();
            ItemBought?.Invoke(Section, it);
        }

        /// <summary>An item's picture: the store's preview, or for the game's own classic pieces and planters (SH-076) the
        /// item's icon, the same one the bag and the decorate tray show.</summary>
        static Texture Picture(SidDeptItem it)
        {
            if (it == null) return null;
            var tex = SidDeptItems.PreviewAt(it.icon);
            if (tex) return tex;
            var sp = it.classic ? SidUI.ItemIcon(it.id) : null;
            return sp ? sp.texture : null;
        }

        /// <summary>The previews are square pictures: keep them square (centred, as big as fits) whatever the slot's shape.</summary>
        static void KeepSquare(RawImage ri)
        {
            var f = ri.gameObject.AddComponent<AspectRatioFitter>();
            f.aspectMode = AspectRatioFitter.AspectMode.FitInParent; f.aspectRatio = 1f;
        }

        // ---- automated checks (SidDeptStoreAudit) ----
        internal Button CloseButton => closeButton;
        internal Button CrossButton => crossButton;
        internal Button BuyButton => buyButton;
        internal string TitleShown => titleText ? titleText.text : null;
        internal string EmptyShown => emptyText && emptyText.isActiveAndEnabled ? emptyText.text : null;
        internal int CardCount => grid ? cards.Count : 0;
        internal GameObject Root => root;
        internal SidDeptItem Selected => selected;
        internal IEnumerable<SidDeptItem> CardItems => cards.Select(c => c.item);
        internal string CardPriceShown(string id) => cards.Where(c => c.item.id == id).Select(c => c.price ? c.price.text : null).FirstOrDefault();
        internal bool CardHasPicture(string id) => cards.Any(c => c.item.id == id && c.card && c.card.GetComponentsInChildren<RawImage>().Any(r => r.name == "Image" && r.texture && r.texture.name == id));
        internal string DetailPriceShown => dPrice ? dPrice.text : null;
        internal void Select(string id) { var it = cards.Select(c => c.item).FirstOrDefault(i => i.id == id); if (it != null) { selected = it; ShowDetail(); } }
        internal void FilterRoom(string r) { room = r ?? ""; category = ""; Refill(); }
        internal void PressBuy() { if (buyButton && buyButton.interactable) buyButton.onClick.Invoke(); }
        internal static bool FreeOnly => freeOnly;
        internal void PressShowFree() { if (freeButton) freeButton.onClick.Invoke(); }
        internal string FreeButtonLabel => freeButton ? freeButton.GetComponentInChildren<Text>()?.text : null;
    }
}
