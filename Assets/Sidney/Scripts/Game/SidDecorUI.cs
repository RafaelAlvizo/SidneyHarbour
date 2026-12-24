using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace SidneyHarbor.Game
{
    /// <summary>Decorate mode's screen (Update 2.0), built once and reused: a header where the clock usually sits
    /// (which home, its cozy stars), "Done", a small controls card that changes with what you're doing, the
    /// bottom tray (room tabs, a pooled tile per piece you own, paint swatches), an action bar while a piece is in
    /// hand, and soft labels that follow the piece (why it doesn't fit, what you're pointing at).  The labels never
    /// take the mouse, so they can't steal a click from the room.
    /// SH-076: the tray is the home's inventory, not a shop.  It shows only what the player owns: the pieces waiting in
    /// the bag ("Place") and the ones already set out in this home ("In your home"); nothing is sold here.  A card by the
    /// purse points to the Department Store for more furniture (Directions starts a route there).</summary>
    public class SidDecorUI
    {
        public static readonly string[] Groups = { "garden", "beds", "seating", "tables", "storage", "lighting", "plants", "wall", "rugs", "kitchen_bath", "misc", "paint" };
        static readonly string[] GroupNames = { "Planters", "Beds", "Seating", "Tables", "Storage", "Lighting", "Plants", "Wall decor", "Rugs", "Kitchen & bath", "Misc", "Paint" };
        static readonly Color Card = new Color(1, 0.985f, 0.955f, 0.95f), CreamLip = new Color(0.88f, 0.8f, 0.7f, 1);

        class Tab { public string group; public Image lip, face, dot; public Text label; public GameObject go; }
        class Tile { public SidItem item; public GameObject go; public Image tag; public Text tagText; }
        /// <summary>How many of each piece are set out in this home (or garden), counted on each Refresh.</summary>
        readonly Dictionary<string, int> placedHere = new Dictionary<string, int>();
        class Swatch { public bool walls; public Color c; public GameObject go; public Image ring; }
        class Row { public GameObject go; public Image cap; public Text keys, text; }

        readonly SidDecor decor;
        RectTransform root, content, controls, actionBar, reason, hoverTag;
        Text homeLabel, cozyStars, cozyNote, reasonText, hoverText, emptyNote, controlsTitle, facingText;
        /// <summary>Room at the tray's top right for the view buttons and the wall you're facing (reference pixels).</summary>
        const float ViewWidth = 420;
        Image cozyFill;
        Button growButton, shrinkButton; Text growText;
        /// <summary>The coins in the player's purse, in the tray's bottom-right corner.</summary>
        Text coinsText; int coinsShown = -1;
        /// <summary>Room at the tray's right for the purse and the Department Store card above it (reference pixels).</summary>
        const float PurseWidth = 270;
        /// <summary>SH-076: the "More furniture?" card above the purse: where to buy more, and directions there.</summary>
        Button storeButton; Text storeTitle, storeLine;
        internal Button StoreButton => storeButton;
        internal string StoreLine => (storeTitle ? storeTitle.text : "") + " · " + (storeLine ? storeLine.text : "");
        internal string CoinsLine => coinsText ? coinsText.text : "";
        readonly List<Tab> tabs = new List<Tab>();
        readonly List<Tile> tiles = new List<Tile>();
        readonly List<Swatch> swatches = new List<Swatch>();
        readonly List<GameObject> paintHeads = new List<GameObject>();
        readonly List<Row> rows = new List<Row>();
        readonly List<Tile> order = new List<Tile>();
        string group = "seating", state;
        SidHomeContext home;

        public SidDecorUI(SidDecor d) { decor = d; Build(); }
        public bool Visible => root && root.gameObject.activeSelf;
        /// <summary>For Summer's tour, which points at them: a room tab, a piece's tile, the Done button (null when not on screen).</summary>
        internal RectTransform TabOf(string g) { foreach (var t in tabs) if (t.group == g && t.go && t.go.activeInHierarchy) return (RectTransform)t.go.transform; return null; }
        internal RectTransform TileOf(string id) { foreach (var t in tiles) if (t.item.id == id && t.go && t.go.activeInHierarchy) return (RectTransform)t.go.transform; return null; }
        internal RectTransform DoneButton { get; private set; }
        // ---- automated checks (SidHomeInventoryAudit)
        /// <summary>The pieces the tray shows on this tab, in order.</summary>
        internal List<string> ShownIds { get { var l = new List<string>(); foreach (var t in order) if (t.go && t.go.activeSelf) l.Add(t.item.id); return l; } }
        /// <summary>A shown tile's tag ("Place ×2", "In your home"), or null when it isn't on this tab.</summary>
        internal string TagOf(string id) { foreach (var t in tiles) if (t.item.id == id && t.go && t.go.activeSelf) return t.tagText.text; return null; }
        internal string EmptyNote => emptyNote && emptyNote.gameObject.activeSelf ? emptyNote.text : null;
        public string Group => group;

        // ------------------------------------------------------------ the part of the screen left for the room
        /// <summary>Top of the tray and bottom of the header, in 1920x1080 reference pixels from their screen edge.</summary>
        const float TrayTop = 300, HeaderBottom = 156;
        /// <summary>The controls card in the top right corner (reference pixels from the top right; its height in the
        /// browsing state, the one decorating starts in).</summary>
        static readonly Vector2 CardSize = new Vector2(460, 420);
        /// <summary>The part of the screen the decorate camera frames the room in (viewport fractions): above the tray,
        /// below the header.  card = the controls card's corner, where the floor shouldn't go either.</summary>
        public static Rect FreeView(out Rect card)
        {
            float sf = SidUI.Root ? SidUI.Root.scaleFactor : Screen.height / 1080f;
            float h = Mathf.Max(1, Screen.height), w = Mathf.Max(1, Screen.width);
            float lo = (TrayTop + 18) * sf / h, hi = 1 - (HeaderBottom + 6) * sf / h;
            if (!(hi - lo > 0.3f) || lo < 0.05f) { lo = 0.3f; hi = 0.85f; }     // an odd window: the 16:9 layout's numbers
            card = Rect.MinMaxRect(1 - CardSize.x * sf / w, 1 - CardSize.y * sf / h, 1, 1);
            return Rect.MinMaxRect(0.03f, lo, 0.97f, hi);
        }

        // ------------------------------------------------------------ building (once)
        void Build()
        {
            root = SidUI.New("Decorate UI", SidUI.RootRT); root.Fill();
            // header: where the clock sits in play (the HUD hides the clock, the minimap and the goal while decorating)
            var head = SidUI.Panel(root, Card, SidUI.RoundLg, "Header", true);
            var hr = ((RectTransform)head.transform).At(new Vector2(0, 1), new Vector2(32, -28), new Vector2(540, HeaderBottom - 28));
            var kicker = SidUI.Label(hr, "Decorating", 17, SidUI.Heavy, SidUI.Sage, TextAnchor.UpperLeft);
            kicker.rectTransform.Place(new Vector2(0, 1), new Vector2(1, 1), new Vector2(28, -42), new Vector2(-20, -14));
            homeLabel = SidUI.Label(hr, "", 32, SidUI.Title, SidUI.Ink, TextAnchor.UpperLeft);
            homeLabel.rectTransform.Place(new Vector2(0, 1), new Vector2(1, 1), new Vector2(26, -84), new Vector2(-20, -38));
            homeLabel.resizeTextForBestFit = true; homeLabel.resizeTextMinSize = 20; homeLabel.resizeTextMaxSize = homeLabel.fontSize;
            cozyStars = SidUI.Label(hr, "", 24, SidUI.Heavy, SidUI.Gold, TextAnchor.MiddleLeft);
            cozyStars.rectTransform.At(new Vector2(0, 0), new Vector2(26, 12), new Vector2(150, 34));
            var barBg = SidUI.Panel(hr, new Color(0, 0, 0, 0.08f), SidUI.Pill, "Cozy bar"); barBg.raycastTarget = false;
            ((RectTransform)barBg.transform).At(new Vector2(0, 0), new Vector2(180, 22), new Vector2(120, 14));
            cozyFill = SidUI.Panel(barBg.transform, SidUI.Gold, SidUI.Pill, "Fill"); cozyFill.raycastTarget = false;
            var fr = (RectTransform)cozyFill.transform; fr.anchorMin = Vector2.zero; fr.anchorMax = new Vector2(0, 1); fr.offsetMin = fr.offsetMax = Vector2.zero;
            cozyNote = SidUI.Label(hr, "", 18, SidUI.Bold, SidUI.InkSoft, TextAnchor.MiddleLeft);
            cozyNote.rectTransform.Place(new Vector2(0, 0), new Vector2(1, 0), new Vector2(312, 10), new Vector2(-16, 46));
            cozyNote.resizeTextForBestFit = true; cozyNote.resizeTextMinSize = 13; cozyNote.resizeTextMaxSize = cozyNote.fontSize;

            // Done (where the minimap sits in play)
            var done = SidUI.Button(root, "Done", decor.Finish, SidUI.Style.Primary, 26, 230, 70);
            DoneButton = (RectTransform)done.transform;
            ((RectTransform)done.transform).At(new Vector2(1, 1), new Vector2(-40, -34), new Vector2(230, 70));

            // controls card (what the keys do right now)
            var cc = SidUI.Panel(root, Card, SidUI.RoundLg, "Controls", true);
            controls = ((RectTransform)cc.transform).At(new Vector2(1, 1), new Vector2(-40, -128), new Vector2(420, 100));
            var v = cc.gameObject.AddComponent<VerticalLayoutGroup>(); v.padding = new RectOffset(24, 20, 18, 20); v.spacing = 8;
            v.childControlWidth = true; v.childControlHeight = true; v.childForceExpandWidth = true; v.childForceExpandHeight = false;
            var fit = cc.gameObject.AddComponent<ContentSizeFitter>(); fit.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            cc.transform.GetChild(0).gameObject.AddComponent<LayoutElement>().ignoreLayout = true;     // the drop shadow is not a row
            controlsTitle = SidUI.Label(controls, "", 19, SidUI.Heavy, SidUI.Sage, TextAnchor.MiddleLeft);
            controlsTitle.rectTransform.Size(0, 30);
            for (int i = 0; i < 8; i++)
            {
                var row = SidUI.HStack(controls, 12);
                var cap = SidUI.KeyBadge(row, "E", 18);
                var keys = cap.GetComponentInChildren<Text>();
                var text = SidUI.Label(row, "", 20, SidUI.Body, SidUI.InkSoft); text.rectTransform.Flex();
                row.Size(0, 34);
                rows.Add(new Row { go = row.gameObject, cap = cap, keys = keys, text = text });
            }

            // the tray
            var tray = SidUI.Panel(root, new Color(1, 0.985f, 0.955f, 0.97f), SidUI.RoundLg, "Tray", true);
            var tr = ((RectTransform)tray.transform).Place(new Vector2(0, 0), new Vector2(1, 0), new Vector2(40, 22), new Vector2(-40, TrayTop));
            var tabRow = SidUI.HStack(tr, 8, 0, TextAnchor.MiddleLeft);
            tabRow.Place(new Vector2(0, 1), new Vector2(1, 1), new Vector2(22, -68), new Vector2(-22 - ViewWidth, -12));
            for (int i = 0; i < Groups.Length; i++)
            {
                string g = Groups[i];
                var b = SidUI.Button(tabRow, GroupNames[i], () => { SetGroup(g); }, SidUI.Style.Secondary, 19, GroupNames[i].Length * 11 + 44, 50);
                var t = new Tab { group = g, lip = b.GetComponent<Image>(), face = (Image)b.targetGraphic, label = b.GetComponentInChildren<Text>(), go = b.gameObject };
                t.dot = SidUI.Icon(t.face.transform, SidUI.Circle, SidUI.Sage, 12);
                ((RectTransform)t.dot.transform).At(new Vector2(1, 1), new Vector2(-9, -7), new Vector2(12, 12));
                tabs.Add(t);
            }

            // which wall you're facing, and buttons to face the next one (the same as Q / E, which they no longer name: SH-079),
            // at the tray's top right
            var turn = SidUI.HStack(tr, 8, 0, TextAnchor.MiddleRight);
            turn.At(new Vector2(1, 1), new Vector2(-22, -15), new Vector2(ViewWidth - 8, 50));
            SidUI.Button(turn, "◀  Turn", () => decor.TurnView(-1), SidUI.Style.Secondary, 18, 128, 50);
            facingText = SidUI.Label(turn, "", 18, SidUI.Heavy, SidUI.Sage, TextAnchor.MiddleCenter);
            facingText.rectTransform.Size(132, 50);
            facingText.resizeTextForBestFit = true; facingText.resizeTextMinSize = 13; facingText.resizeTextMaxSize = 18;
            SidUI.Button(turn, "Turn  ▶", () => decor.TurnView(1), SidUI.Style.Secondary, 18, 128, 50);
            // in your garden: its size, from the tray's top row (a garden has only a few tabs).  Bigger is free back up to the
            // largest size ever bought, and asks first for a new one; smaller is always free (SidHomeGarden.ResizeFromDecorate)
            growButton = SidUI.Button(tr, "Bigger", () => SidHomeGarden.ResizeFromDecorate(1), SidUI.Style.Primary, 19, 250, 50);
            ((RectTransform)growButton.transform).At(new Vector2(1, 1), new Vector2(-22 - ViewWidth - 16, -15), new Vector2(250, 50));
            growText = growButton.GetComponentInChildren<Text>(); if (growText) growText.supportRichText = true;
            growButton.gameObject.SetActive(false);
            shrinkButton = SidUI.Button(tr, "Smaller", () => SidHomeGarden.ResizeFromDecorate(-1), SidUI.Style.Secondary, 19, 150, 50);
            ((RectTransform)shrinkButton.transform).At(new Vector2(1, 1), new Vector2(-22 - ViewWidth - 16 - 250 - 10, -15), new Vector2(150, 50));
            shrinkButton.gameObject.SetActive(false);
            var view = SidUI.Scroll(tr, out content, false);
            view.Place(Vector2.zero, Vector2.one, new Vector2(18, 14), new Vector2(-18 - PurseWidth, -76));
            // the purse: what the player has to spend, in the bottom-right corner
            var purse = SidUI.Panel(tr, CreamLip, SidUI.Pill, "Coins");
            purse.raycastTarget = false;
            ((RectTransform)purse.transform).At(new Vector2(1, 0), new Vector2(-22, 22), new Vector2(PurseWidth - 14, 58));
            var purseFace = SidUI.Panel(purse.transform, SidUI.Cream, SidUI.Pill, "Face");
            purseFace.raycastTarget = false;
            ((RectTransform)purseFace.transform).Place(Vector2.zero, Vector2.one, new Vector2(2, 5), new Vector2(-2, -2));
            var coin = SidUI.Icon(purseFace.transform, SidUI.Circle, SidUI.Gold, 34);
            coin.raycastTarget = false;
            ((RectTransform)coin.transform).At(new Vector2(0, .5f), new Vector2(14, 0), new Vector2(34, 34));
            var rim = SidUI.Icon(coin.transform, SidUI.Ring, SidUI.Hex("#C98A1E"), 34);
            rim.raycastTarget = false; ((RectTransform)rim.transform).Fill(4);
            coinsText = SidUI.Label(purseFace.transform, "", 20, SidUI.Heavy, SidUI.Ink, TextAnchor.MiddleLeft, "Coins");
            coinsText.raycastTarget = false;
            coinsText.rectTransform.Place(Vector2.zero, Vector2.one, new Vector2(56, 0), new Vector2(-10, 0));
            coinsText.resizeTextForBestFit = true; coinsText.resizeTextMinSize = 14; coinsText.resizeTextMaxSize = 20;
            // SH-076: more furniture is bought at the Department Store, not here: a card above the purse says so
            var cardLip = SidUI.Panel(tr, CreamLip, SidUI.RoundLg, "Department Store card");
            ((RectTransform)cardLip.transform).At(new Vector2(1, 0), new Vector2(-22, 90), new Vector2(PurseWidth - 14, 116));
            var card = SidUI.Panel(cardLip.transform, SidUI.Cream, SidUI.RoundLg, "Face");
            ((RectTransform)card.transform).Place(Vector2.zero, Vector2.one, new Vector2(2, 5), new Vector2(-2, -2));
            storeTitle = SidUI.Label(card.transform, "More furniture?", 19, SidUI.Heavy, SidUI.Ink, TextAnchor.UpperLeft, "Store card title");
            storeTitle.raycastTarget = false;
            storeTitle.rectTransform.Place(new Vector2(0, 1), new Vector2(1, 1), new Vector2(14, -32), new Vector2(-10, -8));
            storeLine = SidUI.Label(card.transform, "Shop at the Department Store", 15, SidUI.Bold, SidUI.InkSoft, TextAnchor.UpperLeft, "Store card line");
            storeLine.raycastTarget = false;
            storeLine.rectTransform.Place(new Vector2(0, 1), new Vector2(1, 1), new Vector2(14, -56), new Vector2(-10, -32));
            storeLine.resizeTextForBestFit = true; storeLine.resizeTextMinSize = 11; storeLine.resizeTextMaxSize = 15;
            storeButton = SidUI.Button(card.transform, "Directions", StoreDirections, SidUI.Style.Primary, 17, PurseWidth - 42, 44);
            storeButton.name = "Button Department Store directions";
            ((RectTransform)storeButton.transform).At(new Vector2(0.5f, 0), new Vector2(0, 10), new Vector2(PurseWidth - 42, 44));
            content.anchorMin = new Vector2(0, 0); content.anchorMax = new Vector2(0, 1); content.pivot = new Vector2(0, 0.5f);
            content.offsetMin = content.offsetMax = Vector2.zero;
            var h = content.gameObject.AddComponent<HorizontalLayoutGroup>(); h.spacing = 12; h.padding = new RectOffset(4, 4, 4, 4);
            h.childControlWidth = false; h.childControlHeight = false; h.childForceExpandHeight = false; h.childForceExpandWidth = false; h.childAlignment = TextAnchor.MiddleLeft;
            SidUI.Fit(content, false);
            emptyNote = SidUI.Label(view, "", 22, SidUI.Bold, SidUI.InkSoft, TextAnchor.MiddleCenter);
            emptyNote.rectTransform.Fill(30);

            // one tile per piece that has a model (pooled: refreshed, never rebuilt)
            foreach (var it in SidCatalog.Items.Values)
            {
                if (!it.furniture || !SidHome.I || !SidHome.I.Prefab(it.id)) continue;
                var item = it;
                var b = SidUI.Button(content, "", () => decor.Choose(item), SidUI.Style.Tile, 18, 0, 0);
                var br = (RectTransform)b.transform; br.sizeDelta = new Vector2(150, 178);
                var ic = SidUI.Icon(br, SidUI.ItemIcon(it.id), Color.white, 96);
                ((RectTransform)ic.transform).At(new Vector2(0.5f, 1), new Vector2(0, -10), new Vector2(96, 96));
                var n = SidUI.Label(br, it.name, 16, SidUI.Bold, SidUI.Ink, TextAnchor.MiddleCenter);
                n.rectTransform.Place(Vector2.zero, new Vector2(1, 0), new Vector2(8, 40), new Vector2(-8, 80));
                n.resizeTextForBestFit = true; n.resizeTextMinSize = 12; n.resizeTextMaxSize = n.fontSize; n.verticalOverflow = VerticalWrapMode.Truncate;
                var tag = SidUI.Panel(br, SidUI.Sage, SidUI.Pill, "Tag"); tag.raycastTarget = false;
                ((RectTransform)tag.transform).Place(new Vector2(0.08f, 0), new Vector2(0.92f, 0), new Vector2(0, 9), new Vector2(0, 37));
                var tt = SidUI.Label(tag.transform, "", 16, SidUI.Heavy, Color.white, TextAnchor.MiddleCenter); tt.rectTransform.Fill();
                tiles.Add(new Tile { item = it, go = b.gameObject, tag = tag, tagText = tt });
            }
            // paint: a heading and a row of swatches each for the walls and the floor
            void PaintRow(string label, Color[] cols, bool walls)
            {
                var hd = SidUI.Panel(content, new Color(1, 1, 1, 0), null, "Paint " + label); hd.raycastTarget = false;
                ((RectTransform)hd.transform).sizeDelta = new Vector2(104, 178);
                var l = SidUI.Label(hd.transform, label, 22, SidUI.Heavy, SidUI.InkSoft, TextAnchor.MiddleCenter); l.rectTransform.Fill();
                paintHeads.Add(hd.gameObject);
                foreach (var c in cols)
                {
                    var col = c;
                    var b = SidUI.Button(content, "", () => decor.Paint(col, walls), SidUI.Style.Tile, 18, 0, 0);
                    ((RectTransform)b.transform).sizeDelta = new Vector2(100, 178);
                    var ring = SidUI.Icon(b.transform, SidUI.Ring, SidUI.Sage, 86); ((RectTransform)ring.transform).At(new Vector2(0.5f, 0.5f), new Vector2(0, 4), new Vector2(86, 86));
                    var sw = SidUI.Icon(b.transform, SidUI.Circle, col, 66); ((RectTransform)sw.transform).At(new Vector2(0.5f, 0.5f), new Vector2(0, 4), new Vector2(66, 66));
                    sw.gameObject.AddComponent<Outline>().effectColor = new Color(0, 0, 0, 0.16f);
                    swatches.Add(new Swatch { walls = walls, c = col, go = b.gameObject, ring = ring });
                }
            }
            PaintRow("Walls", SidHome.WallPaints, true);
            PaintRow("Floor", SidHome.FloorPaints, false);

            // action bar while a piece is in hand (fixed above the tray, so it never runs away from the mouse)
            actionBar = SidUI.HStack(root, 12, 0, TextAnchor.MiddleCenter);
            actionBar.At(new Vector2(0.5f, 0), new Vector2(0, 318), new Vector2(720, 62));
            SidUI.Button(actionBar, "Rotate", decor.RotateHeld, SidUI.Style.Secondary, 21, 170, 58);
            SidUI.Button(actionBar, "Put away", decor.PutAwayHeld, SidUI.Style.Secondary, 21, 190, 58);
            SidUI.Button(actionBar, "Cancel", decor.CancelHeld, SidUI.Style.Ghost, 21, 170, 58);
            actionBar.gameObject.SetActive(false);

            // soft labels that follow the piece (never take the mouse)
            reason = Floating("Reason", SidUI.Hex("#FDE6E0"), out reasonText, SidUI.Hex("#B5503C"));
            hoverTag = Floating("Hover", Card, out hoverText, SidUI.Ink);
            root.gameObject.SetActive(false);
        }

        RectTransform Floating(string name, Color bg, out Text text, Color ink)
        {
            var p = SidUI.Panel(root, bg, SidUI.Pill, name, true); p.raycastTarget = false;
            foreach (var g in p.GetComponentsInChildren<Graphic>()) g.raycastTarget = false;
            var r = (RectTransform)p.transform; r.anchorMin = r.anchorMax = new Vector2(0.5f, 0.5f); r.pivot = new Vector2(0.5f, 0); r.sizeDelta = new Vector2(360, 50);
            text = SidUI.Label(r, "", 21, SidUI.Bold, ink, TextAnchor.MiddleCenter); text.rectTransform.Fill(); text.rectTransform.offsetMin = new Vector2(20, 0); text.rectTransform.offsetMax = new Vector2(-20, 0);
            r.gameObject.SetActive(false);
            return r;
        }

        // ------------------------------------------------------------ showing
        public void Show(SidHomeContext h)
        {
            home = h; state = null;
            root.gameObject.SetActive(true); root.SetAsLastSibling();
            homeLabel.text = h != null && !string.IsNullOrEmpty(h.label) ? h.label : "Your home";
            // start on the tab of something waiting in the bag, else seating
            var s = SidSave.State; string first = null;
            foreach (var t in tiles) if (s.Count(t.item.id) > 0 && Fits(t.item)) { first = t.item.group; break; }
            // a garden shows only its tabs (seating, tables, lighting, plants, misc): no paint, beds or kitchen
            foreach (var t in tabs)
            {
                bool any = Garden ? t.group != "paint" : t.group != "garden";      // (planters go in gardens only)
                if (Garden && t.group != "paint") { any = false; foreach (var tl in tiles) if (tl.item.group == t.group && Fits(tl.item) && (tl.item.price > 0 || s.Count(tl.item.id) > 0 || SidDeptItems.IsDeptItem(tl.item.id))) { any = true; break; } }
                t.go.SetActive(any);
            }
            if (Garden && first == null) first = "garden";                   // a garden starts on its planters
            if (!Garden && (first == "garden" || group == "garden")) { if (first == "garden") first = null; group = "seating"; }
            SetGroup(first ?? (group == "paint" ? "seating" : group));
            actionBar.gameObject.SetActive(false); reason.gameObject.SetActive(false); hoverTag.gameObject.SetActive(false);
        }
        public void Hide() { if (root) root.gameObject.SetActive(false); home = null; }
        /// <summary>The wall the view faces ("Back wall"...), shown between the turn buttons.</summary>
        public void SetFacing(string text) { if (facingText && facingText.text != text) facingText.text = text; }
        public string Facing => facingText ? facingText.text : "";

        public void SetGroup(string g)
        {
            group = System.Array.IndexOf(Groups, g) >= 0 ? g : "seating";
            foreach (var t in tabs)
            {
                bool on = t.group == group;
                t.lip.color = on ? SidUI.SageDark : CreamLip; t.face.color = on ? SidUI.Sage : SidUI.Cream; t.label.color = on ? Color.white : SidUI.Ink;
            }
            content.anchoredPosition = Vector2.zero;
            Refresh();
        }

        /// <summary>How many of a piece are set out in this home (counted by the last Refresh).</summary>
        public int PlacedHere(string id) => id != null && placedHere.TryGetValue(id, out var n) ? n : 0;

        /// <summary>SH-076: the Department Store card's button: a route to the store's door, shown on the minimap once you head
        /// out (decorating goes on).</summary>
        void StoreDirections()
        {
            var store = SidStore.Get(SidDepartmentStore.StoreId);
            if (!store) { SidHUD.I?.Toast("The " + SidDepartmentStore.VenueName + " is on Beacon Avenue.", SidUI.Sea, 4); return; }
            if (!RoutingToStore) SidRoute.Start(store.DoorPosition, SidDepartmentStore.VenueName);
            SidAudio.Play("paper", 0.4f, true);
            SidHUD.I?.Toast("Route to the Department Store set: follow the blue line on your minimap when you head out.", SidUI.Sea, 4.5f);
            StoreCard();
        }
        static bool RoutingToStore => SidRoute.Active && SidRoute.Label == SidDepartmentStore.VenueName;
        void StoreCard()
        {
            if (!storeButton) return;
            bool g = Garden;
            storeTitle.text = g ? "More for your garden?" : "More furniture?";
            storeLine.text = g ? "Planters & more: Department Store" : "Shop at the Department Store";
            SidUI.SetLabel(storeButton, RoutingToStore ? "Route set  ✓" : "Directions");
        }

        /// <summary>What you own on this tab (in the bag, set out here), the paint marks and the cozy stars.</summary>
        public void Refresh()
        {
            if (!root) return;
            var s = SidSave.State; bool paint = group == "paint";
            Purse();
            StoreCard();
            placedHere.Clear();
            if (home != null && home.items != null)
                foreach (var p in home.items)
                    if (p != null && !string.IsNullOrEmpty(p.item)) placedHere[p.item] = PlacedHere(p.item) + 1;
            order.Clear();
            foreach (var t in tiles)
            {
                int inBag = s.Count(t.item.id), here = PlacedHere(t.item.id);
                bool show = !paint && t.item.group == group && (inBag > 0 || here > 0) && Fits(t.item);
                t.go.SetActive(show);
                if (!show) continue;
                order.Add(t);
                if (inBag > 0) { t.tag.color = SidUI.Sage; t.tagText.color = Color.white; t.tagText.text = inBag > 1 ? "Place  ×" + inBag : "Place"; }
                else { t.tag.color = CreamLip; t.tagText.color = SidUI.Ink; t.tagText.text = here > 1 ? "In home  ×" + here : "In your home"; }
            }
            // what's waiting in the bag first, then what's already out, each by name
            order.Sort((a, b) =>
            {
                int oa = s.Count(a.item.id) > 0 ? 0 : 1, ob = s.Count(b.item.id) > 0 ? 0 : 1;
                return oa != ob ? oa - ob : string.Compare(a.item.name, b.item.name, System.StringComparison.OrdinalIgnoreCase) != 0
                    ? string.Compare(a.item.name, b.item.name, System.StringComparison.OrdinalIgnoreCase) : string.CompareOrdinal(a.item.id, b.item.id);
            });
            for (int i = 0; i < order.Count; i++) order[i].go.transform.SetSiblingIndex(i);
            foreach (var h in paintHeads) h.SetActive(paint);
            var wall = home != null && home.getWallTint != null ? home.getWallTint() : Color.white;
            var floor = home != null && home.getFloorTint != null ? home.getFloorTint() : Color.white;
            foreach (var sw in swatches)
            {
                sw.go.SetActive(paint);
                sw.ring.enabled = paint && Close(sw.c, sw.walls ? wall : floor);
            }
            if (paint) { paintHeads[0].transform.SetSiblingIndex(order.Count); int k = order.Count + 1; foreach (var sw in swatches) { if (!sw.walls) continue; sw.go.transform.SetSiblingIndex(k++); } paintHeads[1].transform.SetSiblingIndex(k++); foreach (var sw in swatches) if (!sw.walls) sw.go.transform.SetSiblingIndex(k++); }
            emptyNote.gameObject.SetActive(!paint && order.Count == 0);
            if (!paint && order.Count == 0) emptyNote.text = Garden
                ? "Nothing for this tab yet. Planters and garden pieces are sold at the Department Store's Gardening section."
                : "You don't own anything for this tab yet. Find more furniture at the Department Store on Beacon Avenue.";
            foreach (var t in tabs)
            {
                bool any = false;
                if (t.group != "paint") foreach (var tl in tiles) if (tl.item.group == t.group && s.Count(tl.item.id) > 0 && Fits(tl.item)) { any = true; break; }
                t.dot.enabled = any;
            }
            Cozy();
        }
        /// <summary>Decorating a garden: only what belongs outdoors (SidGardenRules.Outdoor).</summary>
        bool Garden => home != null && home.garden;
        bool Fits(SidItem it) => Garden ? SidGardenRules.Outdoor(it) : !SidGardenRules.GardenOnly(it);
        static bool Close(Color a, Color b) => Mathf.Abs(a.r - b.r) + Mathf.Abs(a.g - b.g) + Mathf.Abs(a.b - b.b) < 0.02f;

        void Cozy()
        {
            if (home == null) return;
            if (growButton) growButton.gameObject.SetActive(false);
            if (shrinkButton) shrinkButton.gameObject.SetActive(false);
            if (home.garden)
            {
                // the garden at a glance: its size (the bar fills as it grows), what's laid out and growing, and growing it
                var g = SidHomeGarden.ByContext(home) ?? SidHomeGarden.Current; int level = g != null ? g.data.level : 0; var lv = SidGardenRules.At(level);
                cozyStars.text = "<size=20>SIZE</size> " + (level + 1) + "<color=#D8CBB8>/" + (SidGardenRules.MaxLevel + 1) + "</color>";
                ((RectTransform)cozyFill.transform).anchorMax = new Vector2(Mathf.Clamp01((level + 1) / (float)(SidGardenRules.MaxLevel + 1)), 1);
                int planters = g != null ? g.Planters : 0, growing = g != null ? g.Growing : 0;
                cozyNote.text = lv.name + " · " + lv.w + " × " + lv.d + " m · " + (planters == 0 ? "no planters yet" : planters + " planter" + (planters == 1 ? "" : "s") + ", " + growing + " growing");
                if (growButton && g != null && g.own)
                {
                    // smaller (free), bigger (free up to the largest size bought, else its price)
                    growButton.gameObject.SetActive(true); shrinkButton.gameObject.SetActive(true);
                    shrinkButton.interactable = level > 0;
                    bool more = level < SidGardenRules.MaxLevel;
                    int price = more ? SidGardenRules.ResizePrice(g.data, level + 1) : -1;
                    growButton.interactable = more && SidSave.State.coins >= Mathf.Max(0, price);
                    if (growText) growText.text = !more ? "Largest size" : price > 0 ? "Bigger  ·  " + price + " coins" : "Bigger  ·  free";
                }
                return;
            }
            int gain = SidHome.CozyGain(home), stars = SidHome.StarsFor(gain), max = SidHome.Stars.Length;
            cozyStars.text = new string('★', stars) + "<color=#D8CBB8>" + new string('★', max - stars) + "</color>";
            float prev = stars > 0 ? SidHome.Stars[stars - 1] : 0, next = stars < max ? SidHome.Stars[stars] : prev;
            ((RectTransform)cozyFill.transform).anchorMax = new Vector2(stars >= max ? 1 : Mathf.Clamp01((gain - prev) / Mathf.Max(1, next - prev)), 1);
            cozyNote.text = stars >= max ? "Perfectly cozy!" : stars == 0 && gain == 0 ? "Add your own touches to earn stars" : "Cozy  ·  " + Mathf.CeilToInt(next - gain) + " to the next star";
        }

        // ------------------------------------------------------------ controls card
        /// <summary>The controls card for a state: browse, hover, floor, rug, wall, surface.</summary>
        public void SetState(string st)
        {
            if (st == state) return;
            state = st;
            int n = 0;
            void R(string keys, string text)
            {
                var r = rows[n++]; r.go.SetActive(true);
                r.keys.text = keys; r.text.text = text;
                ((RectTransform)r.cap.transform).Size(Mathf.Max(36, 16 + keys.Length * 11), 32);
            }
            switch (st)
            {
                case "floor": case "rug": case "surface": case "wall":
                    controlsTitle.text = st == "wall" ? "Hanging it" : st == "surface" ? "Setting it on a top" : st == "rug" ? "Laying the rug" : "Placing it";
                    R("Click", st == "wall" ? "Hang it here" : "Set it down here");
                    if (st == "wall") R("Move", "Slide it along any wall");
                    else if (st == "surface") R("Move", "Over a table, shelf or counter");
                    else R("R · Wheel", "Turn it (Shift + R the other way)");
                    R("Ctrl", st == "wall" ? "Fine: 5 cm steps, choose the height" : "Fine: 5 cm and 15° steps");
                    if (st == "surface") R("R · Wheel", "Turn it");
                    R("Delete", "Put it away in your bag");
                    R("Esc", "Cancel (it goes back)");
                    R("Q · E", "Face another wall");
                    break;
                case "hover":
                    controlsTitle.text = "Moving things";
                    R("Click", "Pick it up to move or turn it");
                    R("Delete", "Put it away in your bag");
                    R("Q · E", "Face another wall");
                    R("H · Esc", "Done decorating");
                    break;
                default:
                    controlsTitle.text = "Decorating";
                    R("Click", "Pick a piece up, or choose one below");
                    R("Q · E", "Face another wall");
                    R("W A S D", "Look around the house");
                    R("Wheel", "Zoom  ·  Tab: from above");
                    R("H · Esc", "Done decorating");
                    break;
            }
            for (int i = n; i < rows.Count; i++) rows[i].go.SetActive(false);
            // (on Summer's tour her task card says the one thing to do: the list of keys would only crowd a first look)
            if (controls.gameObject.activeSelf == SidTutorial.Active) controls.gameObject.SetActive(!SidTutorial.Active);
            actionBar.gameObject.SetActive(st == "floor" || st == "rug" || st == "surface" || st == "wall");
        }

        // ------------------------------------------------------------ labels that follow the piece
        /// <summary>Per frame: the reason a pose doesn't work (null hides it) near the piece, and the name of the
        /// piece under the cursor.  Allocation-free (text only changes when the reason does).</summary>
        public void Follow(Camera cam, bool holding, Vector3 heldTop, string why, bool hovering, Vector3 hoverTop, string hoverLine)
        {
            Place(reason, reasonText, cam, holding && why != null, heldTop, why);
            Place(hoverTag, hoverText, cam, !holding && hovering, hoverTop, hoverLine);
            Purse();
        }

        /// <summary>The purse's words, when the coins change (a purchase, a refund).</summary>
        void Purse()
        {
            var s = SidSave.State;
            if (!coinsText || s == null || s.coins == coinsShown) return;
            coinsShown = s.coins;
            coinsText.text = s.coins.ToString("N0", System.Globalization.CultureInfo.InvariantCulture) + " coins";
        }
        void Place(RectTransform r, Text t, Camera cam, bool show, Vector3 world, string text)
        {
            if (show && cam)
            {
                var sp = cam.WorldToScreenPoint(world);
                show = sp.z > 0;
                if (show)
                {
                    RectTransformUtility.ScreenPointToLocalPointInRectangle(root, sp, null, out var lp);
                    // keep it on screen and clear of the tray
                    var half = root.rect.size * 0.5f;
                    lp.x = Mathf.Clamp(lp.x, -half.x + 220, half.x - 220); lp.y = Mathf.Clamp(lp.y, -half.y + 330, half.y - 120);
                    r.anchoredPosition = lp;
                    if (t.text != text)
                    {
                        t.text = text;
                        r.sizeDelta = new Vector2(Mathf.Clamp(60 + text.Length * 11.5f, 200, 640), 50);
                    }
                }
            }
            if (r.gameObject.activeSelf != show) r.gameObject.SetActive(show);
        }

        /// <summary>A little nudge on the reason label when a click was refused.</summary>
        public System.Collections.IEnumerator Nudge()
        {
            var r = reason;
            for (float t = 0; t < 0.35f && r; t += Time.unscaledDeltaTime)
            {
                float a = Mathf.Exp(-t * 10) * Mathf.Sin(t * 60) * 0.08f;
                r.localScale = new Vector3(1 + a, 1 + a, 1);
                yield return null;
            }
            if (r) r.localScale = Vector3.one;
        }
    }
}
