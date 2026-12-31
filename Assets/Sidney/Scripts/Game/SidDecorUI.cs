using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace SidneyHarbor.Game
{
    /// <summary>Decorate mode's screen, drawn afresh for SH-099 in the game's interface guide (the phone's inventory look: a
    /// yellow patterned drawer, cream panels, navy edges, pixel icons).  Everything is a button; no list of keys.
    ///
    /// * The drawer along the bottom has two pages.  "My items" shows every piece you own: first what waits in the bag (click or
    ///   drag it into the room), then what is already out in the home (click: you are shown where it stands).  A strip of
    ///   categories, "See all" for the whole collection at once, and the way to the Department Store, which is also what an empty
    ///   shelf offers.  "Colours" paints any part of the room (walls, the panels under them, trim, curtains, floor, doors,
    ///   stairs), a whole ready-made look, or a piece of furniture.  A colour changes only when it is clicked, never by pointing;
    ///   and furniture is chosen, dragged, turned and put away there exactly as on the other page.
    /// * "Outside", beside the rooms, shows the front of the house on its street: the same Colours page paints its walls, roof, trim,
    ///   door and the rest.
    /// * A clicked piece gets its buttons beside it: turn, move, colour, put away, one more.
    /// * The view has buttons of its own at the right; rooms at the top; Undo and Done in the corner.
    ///
    /// Built once and reused.  The labels that follow a piece never take the mouse, so they can't steal a click from the room.
    /// SH-076: nothing is sold here.  SH-088: a piece is in one place at a time, set out or in the bag; a tile only offers to
    /// place what is in the bag.</summary>
    public class SidDecorUI
    {
        public static readonly string[] Groups = { All, "garden", "beds", "seating", "tables", "storage", "lighting", "plants", "wall", "rugs", "kitchen_bath", "misc", "paint" };
        static readonly string[] GroupNames = { "All", "Planters", "Beds", "Seating", "Tables", "Storage", "Lighting", "Plants", "Wall", "Rugs", "Kitchen", "Extras", "Colours" };
        static readonly string[] GroupPics = { null, "garden_bed", "furn_bed_double", "furn_sofa", "furn_dining_table", "furn_dresser", "furn_table_lamp", "furn_plant_tall", "furn_wall_art", "furn_rug_round", "furn_stove", "furn_clock", null };
        /// <summary>The tab with everything you own.</summary>
        internal const string All = "all";
        const int Looks = -1, Furniture = -2;

        class Chip { public string group; public int part; public GameObject go; public Image face, pic, badge; public Text label, count; public SidDecorHit hit; }
        class Tile { public SidItem item; public GameObject go; public SidDecorHit hit; public Image face, badge; public Text count, sub; public bool home; }
        class Swatch { public Color c; public GameObject go; public Image dot, ring; }
        class RoomTab { public GameObject go; public Image face, icon; public Text label; }

        readonly SidDecor decor;
        SidHomeContext home; string group = "seating", state; bool colours, expanded;
        /// <summary>How many of each piece are set out in this home (or garden), counted on each Refresh.</summary>
        readonly Dictionary<string, int> placedHere = new Dictionary<string, int>(); readonly Dictionary<string, string> placedIn = new Dictionary<string, string>();
        RectTransform root, drawer, body, chipRow, partRow, itemsView, items, roomBar, holdBar, bubble, reason, hoverTag, tip, hint, coloursPanel, header, dock;
        Text homeLabel, cozyNote, cozyCoins, reasonText, hoverText, tipText, hintText, holdText, emptyText, coinsText, seeAllText, bubbleName, bagTitle, homeTitle, growText, partTitle, partNote;
        readonly Image[] stars = new Image[5]; Image cozyFill; RectTransform emptyCard, bagHead, homeHead, bodyRight;
        Button undoButton, storeButton, emptyStore, growButton, shrinkButton, seeAll, turnL, turnR, holdL, holdR, colourButton, moreButton; int coinsShown = -1;
        Image pageItems, pageColours; Text pageItemsText, pageColoursText; Image pageItemsIcon, pageColoursIcon;
        readonly List<Chip> chips = new List<Chip>(), parts = new List<Chip>(); readonly List<Tile> tiles = new List<Tile>(), homeTiles = new List<Tile>(), order = new List<Tile>();
        readonly List<Swatch> swatches = new List<Swatch>(); readonly List<RoomTab> roomTabs = new List<RoomTab>();
        SidDecorFx fx; 
        Vector3[] corners = new Vector3[8];

        // ---- the Colours page
        int part = Looks, which; bool wholeHouse; SidFurniture piece; string pieceUid; Image scopeRoom, scopeHouse; Text scopeRoomText, scopeHouseText; RectTransform scope, looksView, swatchView, mixer, pieceHint;
        SidDecorSlider hue, strength, bright; Image mixed, hueStrip, strengthStrip, brightStrip; Texture2D strengthTex, brightTex; float hv, sv, vv; bool mixing;
        readonly Color[] own = new Color[SidHomePaint.All]; int partsHere;

        public SidDecorUI(SidDecor d) { decor = d; Build(); }
        public bool Visible => root && root.gameObject.activeSelf;
        public string Group => colours ? "paint" : group;
        internal bool Colours => colours;
        internal bool Expanded => expanded;
        /// <summary>The piece of furniture the Colours page is for (null: a part of the room, or no piece chosen yet).</summary>
        internal SidFurniture Piece => colours && part == Furniture ? piece : null;
        internal string StarLine => cozyNote.text + (cozyCoins.gameObject.activeSelf ? " " + cozyCoins.text : "");
        // ---- for Summer's tour, which points at them: a category, a piece's tile, the Done button (null when not on screen)
        internal RectTransform TabOf(string g) { if (g == "paint") return pageColours && pageColours.gameObject.activeInHierarchy ? pageColours.rectTransform : null; foreach (var t in chips) if (t.group == g && t.go.activeInHierarchy) return (RectTransform)t.go.transform; return null; }
        internal RectTransform TileOf(string id) { foreach (var t in tiles) if (t.item.id == id && t.go.activeInHierarchy) return (RectTransform)t.go.transform; return null; }
        internal RectTransform DoneButton { get; private set; }
        internal Button UndoButton => undoButton; internal Button StoreButton => storeButton;
        internal string StoreLine => "Shop at the Department Store"; internal string CoinsLine => coinsText ? coinsText.text : "";
        // ---- automated checks
        /// <summary>The pieces waiting in the bag that this category shows, in order.</summary>
        internal List<string> ShownIds { get { var l = new List<string>(); foreach (var t in order) if (!t.home && t.go.activeSelf) l.Add(t.item.id); return l; } }
        /// <summary>The pieces already set out in the home that this category shows.</summary>
        internal List<string> HomeIds { get { var l = new List<string>(); foreach (var t in order) if (t.home && t.go.activeSelf) l.Add(t.item.id); return l; } }
        /// <summary>What a tile of the bag offers ("Place", "Place ×2"), or null when it isn't on this category.</summary>
        internal string TagOf(string id) { foreach (var t in tiles) if (t.item.id == id && t.go.activeSelf) { int n = SidSave.State.Count(id); return n > 1 ? "Place  ×" + n : "Place"; } return null; }
        internal string EmptyNote => emptyCard && emptyCard.gameObject.activeInHierarchy ? emptyText.text : null;
        internal Button EmptyStoreButton => emptyStore;
        internal int RoomTabCount { get { int n = 0; foreach (var t in roomTabs) if (t.go.activeSelf && !t.icon.enabled) n++; return n; } }
        internal Button OutsideButton { get { foreach (var t in roomTabs) if (t.go.activeInHierarchy && t.icon.enabled) return t.go.GetComponent<Button>(); return null; } }
        internal string RoomShown { get { foreach (var t in roomTabs) if (t.go.activeSelf && t.face.color == SidDecorKit.Action) return t.label.text; return null; } }
        internal RectTransform Bubble => bubble; internal int PartShown => part; internal int PartsHere => partsHere;
        internal Button BubbleButton(string name) { foreach (var b in bubble.GetComponentsInChildren<Button>(false)) if (b.name == name) return b; return null; }

        // ------------------------------------------------------------ the part of the screen left for the room
        /// <summary>Top of the drawer and bottom of the header, in 1920x1080 reference pixels from their screen edge.</summary>
        internal const float DrawerTop = 312, DrawerAll = 760, HeaderBottom = 118;
        /// <summary>The part of the screen the decorate camera frames the room in (viewport fractions): above the drawer, below the
        /// header, clear of the view buttons at the right.  (card: nothing covers a corner any more.)</summary>
        public static Rect FreeView(out Rect card)
        {
            float sf = SidUI.Root ? SidUI.Root.scaleFactor : Screen.height / 1080f, h = Mathf.Max(1, Screen.height), w = Mathf.Max(1, Screen.width);
            float lo = (DrawerTop + 18) * sf / h, hi = 1 - (HeaderBottom + 6) * sf / h;
            if (!(hi - lo > 0.3f) || lo < 0.05f) { lo = 0.3f; hi = 0.88f; }     // an odd window: the 16:9 layout's numbers
            card = new Rect(3, 3, 0, 0);
            float side = Mathf.Min(0.12f, 100 * sf / w);
            return Rect.MinMaxRect(side, lo, 1 - side, hi);
        }

        // ------------------------------------------------------------ building (once)
        void Build()
        {
            root = SidUI.New("Decorate UI", SidUI.RootRT); root.Fill();
            Header(); Corner(); Dock(); Drawer(); HoldBar(); BubbleBar();
            reason = Floating("Reason", SidDecorKit.Error, out reasonText, SidDecorKit.ErrorText);
            hoverTag = Floating("Hover", SidDecorKit.Page, out hoverText, SidDecorKit.Body);
            tip = Floating("Tip", SidDecorKit.Page, out tipText, SidDecorKit.Body);
            fx = SidDecorFx.On(root);
            root.gameObject.SetActive(false);
        }

        void Header()
        {
            var face = SidDecorKit.Panel(root, "Header", SidDecorKit.Page, out header, 4, true); header.At(new Vector2(0, 1), new Vector2(24, -20), new Vector2(384, HeaderBottom - 20));
            homeLabel = SidDecorKit.Text(face, "", 26, true, SidDecorKit.Heading); homeLabel.rectTransform.Place(new Vector2(0, 1), Vector2.one, new Vector2(18, -46), new Vector2(-14, -8));
            for (int i = 0; i < 5; i++) { stars[i] = SidUI.Icon(face, SidDecorKit.Px("star"), SidDecorKit.BorderLight, 26); ((RectTransform)stars[i].transform).At(Vector2.zero, new Vector2(18 + i * 29, 12), new Vector2(26, 26)); }
            var track = SidDesign.Track(face, "Cozy", SidDecorKit.YellowDeep, out cozyFill); track.raycastTarget = false; track.rectTransform.At(Vector2.zero, new Vector2(172, 10), new Vector2(188, 14)); foreach (var im in track.GetComponentsInChildren<Image>()) SidDecorKit.Round(im, 14); cozyFill.pixelsPerUnitMultiplier = track.pixelsPerUnitMultiplier * 1.4f;
            cozyNote = SidDecorKit.Text(face, "", 14, false, SidDecorKit.Caption); cozyNote.rectTransform.At(Vector2.zero, new Vector2(172, 26), new Vector2(188, 19));
            // what the next star pays
            cozyCoins = SidDecorKit.Text(face, "", 15, false, SidDecorKit.Heading, TextAnchor.MiddleRight, name: "Star coins"); cozyCoins.rectTransform.At(Vector2.zero, new Vector2(290, 25), new Vector2(70, 21));
            var starCoin = SidUI.Icon(cozyCoins.transform, SidDecorKit.Art("img-coin"), Color.white, 20); ((RectTransform)starCoin.transform).At(new Vector2(0, 0.5f), new Vector2(-6, 0), new Vector2(20, 20));
            // a garden's size, where a house has its rooms
            growButton = SidDecorKit.Button(root, "Bigger", SidDecorKit.Px("plus"), () => SidHomeGarden.ResizeFromDecorate(1), true, 270, 53);
            ((RectTransform)growButton.transform).At(new Vector2(0, 1), new Vector2(588, -26), new Vector2(270, 53)); growText = growButton.GetComponentInChildren<Text>(); growButton.gameObject.SetActive(false);
            shrinkButton = SidDecorKit.Button(root, "Smaller", null, () => SidHomeGarden.ResizeFromDecorate(-1), false, 148, 53);
            ((RectTransform)shrinkButton.transform).At(new Vector2(0, 1), new Vector2(428, -26), new Vector2(148, 53)); shrinkButton.gameObject.SetActive(false);
            // the rooms
            var bar = SidUI.Panel(root, SidDecorKit.Border, SidDesign.Rounded, "Rooms", true); roomBar = bar.rectTransform; roomBar.pivot = new Vector2(0.5f, 1);
            var inside = SidUI.Panel(roomBar, SidDecorKit.Page, SidDesign.Rounded, "Inside"); inside.rectTransform.Fill(2); inside.raycastTarget = false;
        }

        void Corner()
        {
            var done = SidDecorKit.Button(root, "Done", SidDecorKit.Px("check"), decor.Finish, true, 164, 57); DoneButton = (RectTransform)done.transform;
            DoneButton.At(new Vector2(1, 1), new Vector2(-24, -24), new Vector2(164, 57));
            undoButton = SidDecorKit.Button(root, "Undo", SidDecorKit.Px("undo"), decor.Undo, false, 150, 57);
            ((RectTransform)undoButton.transform).At(new Vector2(1, 1), new Vector2(-200, -24), new Vector2(150, 57));
        }

        void Dock()
        {
            dock = SidUI.New("View buttons", root); dock.At(new Vector2(1, 0.5f), new Vector2(-24, 90), new Vector2(57, 57 * 5 + 62)); dock.pivot = new Vector2(1, 0.5f);
            var cap = SidUI.Panel(dock, SidDecorKit.Border, SidUI.Pill, "View"); cap.raycastTarget = false; SidDecorKit.Round(cap, 24); cap.rectTransform.At(new Vector2(0.5f, 1), Vector2.zero, new Vector2(57, 24));
            SidDecorKit.Text(cap.transform, "View", 14, false, Color.white, TextAnchor.MiddleCenter).rectTransform.Fill();
            float y = 30;
            Button B(string icon, string name, Action a, bool mirror = false)
            {
                var b = SidDecorKit.Button(dock, "", SidDecorKit.Px(icon), a, false, 57, 57, name, mirror); ((RectTransform)b.transform).At(new Vector2(0.5f, 1), new Vector2(0, -y), new Vector2(57, 57)); y += 65;
                Tip(b.gameObject, name, true); return b;
            }
            B("turn", "See it from the left", () => decor.TurnView(-1), true); B("turn", "See it from the right", () => decor.TurnView(1));
            B("zoomin", "Closer", () => decor.ZoomView(2)); B("zoomout", "Further away", () => decor.ZoomView(-2));
            B("above", "From above, and back", () => decor.ToggleAbove());
        }

        RectTransform pagesBox;
        void Drawer()
        {
            drawer = SidDecorKit.Drawer(root, "Tray"); drawer.Place(Vector2.zero, new Vector2(1, 0), new Vector2(24, 16), new Vector2(-24, DrawerTop));
            var top = SidUI.New("Top row", drawer); top.Place(new Vector2(0, 1), Vector2.one, new Vector2(14, -78), new Vector2(-14, -10));
            // the two pages
            var pages = SidDecorKit.Panel(top, "Pages", SidDecorKit.Page, out var po); po.Place(Vector2.zero, new Vector2(0, 1), new Vector2(0, 3), new Vector2(306, -3)); pagesBox = po;
            void Page(string label, string icon, float x, Action a, out Image face, out Text text, out Image pic)
            {
                SidDecorKit.Hit(pages, "Page " + label, a, SidDecorKit.Action, out face, 1); face.rectTransform.Place(Vector2.zero, new Vector2(0, 1), new Vector2(x * 302 + 4, 4), new Vector2(x * 302 + 147, -4));
                pic = SidUI.Icon(face.transform, SidDecorKit.Px(icon), Color.white, 24); ((RectTransform)pic.transform).At(new Vector2(0, 0.5f), new Vector2(14, 0), new Vector2(24, 24));
                text = SidDecorKit.Text(face.transform, label, 18, false, Color.white); text.rectTransform.Place(Vector2.zero, Vector2.one, new Vector2(45, 0), new Vector2(-6, 0));
            }
            Page("My items", "sofa", 0, () => { decor.GoInside(); SetGroup(group); }, out pageItems, out pageItemsText, out pageItemsIcon);
            Page("Colours", "paint", 0.5f, () => { var s = SidDecor.Selected; if (s && SidDye.Can(s)) ShowPiece(s); else ShowPart(part); }, out pageColours, out pageColoursText, out pageColoursIcon);
            // categories, or parts to paint
            chipRow = SidUI.New("Categories", top); chipRow.Place(Vector2.zero, Vector2.one, new Vector2(318, 0), new Vector2(-306, 0));
            for (int i = 0; i < Groups.Length; i++) { if (Groups[i] == "paint") continue; string g = Groups[i]; var c = MakeChip(chipRow, GroupNames[i], g == All ? SidDecorKit.Px("star") : SidUI.ItemIcon(GroupPics[i]), g != All, () => SetGroup(g)); c.group = g; chips.Add(c); }
            partRow = SidUI.New("Parts", top); partRow.Place(Vector2.zero, Vector2.one, new Vector2(318, 0), Vector2.zero);
            void P(int k, string label, Sprite s) { var c = MakeChip(partRow, label, s, false, () => ShowPart(k)); c.part = k; parts.Add(c); }
            P(Looks, "Ready-made", SidDecorKit.Px("sparkle")); for (int k = 0; k < SidHomePaint.All; k++) P(k, k == SidHomePaint.Trim ? "Trim" : SidHomePaint.Names[k], null); P(Furniture, "Furniture", SidDecorKit.Px("sofa"));
            // coins, and the whole collection
            var purse = SidDecorKit.Panel(top, "Coins", SidDecorKit.Page, out var pr); pr.Place(new Vector2(1, 0), Vector2.one, new Vector2(-150, 8), new Vector2(0, -8)); purseBox = pr;
            var coin = SidUI.Icon(purse, SidDecorKit.Art("img-coin"), Color.white, 30); ((RectTransform)coin.transform).At(new Vector2(0, 0.5f), new Vector2(10, 0), new Vector2(30, 30));
            coinsText = SidDecorKit.Text(purse, "", 17, false, SidDecorKit.Heading, name: "Coins"); coinsText.rectTransform.Place(new Vector2(0, 0.5f), new Vector2(1, 0.5f), new Vector2(46, -12), new Vector2(-8, 12));
            seeAll = SidDecorKit.Button(top, "See all", null, () => Expand(!expanded), false, 138, 53, "See all"); ((RectTransform)seeAll.transform).At(new Vector2(1, 0.5f), new Vector2(-160, 0), new Vector2(138, 53));
            seeAllText = seeAll.GetComponentInChildren<Text>();

            // My items
            SidDecorKit.Panel(drawer, "Items", SidDecorKit.Page, out body); body.Place(Vector2.zero, Vector2.one, new Vector2(14, 14), new Vector2(-264, -84));
            itemsView = SidUI.Scroll(body, out items, false); itemsView.Fill(8);
            bagHead = Heading("bag", out bagTitle); homeHead = Heading("home", out homeTitle);
            Empty(); Store();
            foreach (var it in SidCatalog.Items.Values) if (it.furniture && SidHome.I && SidHome.I.Prefab(it.id)) tiles.Add(MakeTile(it, false));
            ColoursPage();
        }
        RectTransform purseBox;

        Chip MakeChip(Transform parent, string label, Sprite pic, bool picture, Action onClick)
        {
            var c = new Chip(); c.hit = SidDecorKit.Hit(parent, "Tab " + label, onClick, SidDecorKit.Page, out c.face, 1.06f); c.go = c.face.gameObject;
            c.pic = SidUI.Icon(c.face.transform, pic ? pic : SidDesign.Rounded, picture ? Color.white : SidDecorKit.Body, 34); ((RectTransform)c.pic.transform).At(new Vector2(0.5f, 1), new Vector2(0, -5), picture ? new Vector2(40, 38) : new Vector2(31, 31));
            if (!pic) { c.pic.type = Image.Type.Sliced; c.pic.preserveAspect = false; c.pic.pixelsPerUnitMultiplier = 1.8f; var o = c.pic.gameObject.AddComponent<Outline>(); o.effectColor = SidDecorKit.Border; o.effectDistance = new Vector2(1.5f, 1.5f); }
            c.label = SidDecorKit.Text(c.face.transform, label, 14, false, SidDecorKit.Body, TextAnchor.MiddleCenter); c.label.rectTransform.Place(Vector2.zero, new Vector2(1, 0), new Vector2(2, 4), new Vector2(-2, 24));
            c.badge = SidUI.Panel(c.face.transform, SidDecorKit.Border, SidUI.Pill, "Count"); c.badge.raycastTarget = false; SidDecorKit.Round(c.badge, 20); c.badge.rectTransform.At(Vector2.one, new Vector2(3, 3), new Vector2(26, 20));
            c.count = SidDecorKit.Text(c.badge.transform, "", 13, false, Color.white, TextAnchor.MiddleCenter); c.count.rectTransform.Fill(); c.badge.gameObject.SetActive(false);
            return c;
        }
        RectTransform Heading(string icon, out Text title)
        {
            var r = SidUI.New("Heading " + icon, items);
            var i = SidUI.Icon(r, SidDecorKit.Px(icon), SidDecorKit.Body, 30); i.name = "Icon";
            title = SidDecorKit.Text(r, "", 17, true, SidDecorKit.Heading, TextAnchor.MiddleCenter, true); return r;
        }
        Tile MakeTile(SidItem it, bool atHome)
        {
            var t = new Tile { item = it, home = atHome };
            t.hit = SidDecorKit.Hit(items, (atHome ? "At home " : "Piece ") + it.name, () => { if (atHome) { Expand(false); decor.FindPiece(it.id); } else { Expand(false); decor.Choose(it); } }, atHome ? SidDecorKit.Disabled : SidDecorKit.Cream2, out t.face);
            t.go = t.face.gameObject; var br = t.face.rectTransform; br.anchorMin = br.anchorMax = br.pivot = new Vector2(0, 1);
            var ic = SidUI.Icon(br, SidUI.ItemIcon(it.id), Color.white, 96); ((RectTransform)ic.transform).At(new Vector2(0.5f, 1), new Vector2(0, -6), new Vector2(96, 92));
            var n = SidDecorKit.Text(br, it.name, 15, false, SidDecorKit.Heading, TextAnchor.MiddleCenter, true); n.rectTransform.Place(Vector2.zero, new Vector2(1, 0), new Vector2(6, 23), new Vector2(-6, 61));
            t.sub = SidDecorKit.Text(br, atHome ? "" : WhereItGoes(it), 12, false, SidDecorKit.Caption, TextAnchor.MiddleCenter); t.sub.rectTransform.Place(Vector2.zero, new Vector2(1, 0), new Vector2(5, 6), new Vector2(-5, 23));
            t.badge = SidUI.Panel(br, atHome ? SidDecorKit.Action : SidDecorKit.Border, SidUI.Pill, "Count"); t.badge.raycastTarget = false; SidDecorKit.Round(t.badge, 24); t.badge.rectTransform.At(Vector2.one, new Vector2(-6, -6), new Vector2(34, 24));
            t.count = SidDecorKit.Text(t.badge.transform, "", 14, false, Color.white, TextAnchor.MiddleCenter); t.count.rectTransform.Fill();
            if (!atHome) t.hit.pull = e =>
            {
                // up out of the drawer: the piece comes along (a sideways drag scrolls the row)
                var d = e.position - e.pressPosition; float sf = SidUI.Root.scaleFactor;
                if (!(OverDrawer(e.position) ? !expanded && d.y > 26 * sf && d.y > Mathf.Abs(d.x) * 1.2f : true)) return false;
                Expand(false); return decor.DragNew(it.id);
            };
            return t;
        }
        void Empty()
        {
            var f = SidDecorKit.Panel(items, "Nothing here yet", SidDecorKit.Cream2, out emptyCard, 0, false, SidDecorKit.YellowDeep); emptyCard.anchorMin = emptyCard.anchorMax = emptyCard.pivot = new Vector2(0, 1);
            var pic = SidUI.Icon(f, SidDecorKit.Art("img-act-furniture"), Color.white, 110); ((RectTransform)pic.transform).At(new Vector2(0, 0.5f), new Vector2(18, 0), new Vector2(118, 118));
            emptyText = SidDecorKit.Text(f, "", 19, false, SidDecorKit.Heading, TextAnchor.UpperLeft, true); emptyText.rectTransform.Place(Vector2.zero, Vector2.one, new Vector2(150, 74), new Vector2(-16, -14));
            emptyStore = SidDecorKit.Button(f, "Go to the Department Store", SidDecorKit.Px("gift"), decor.GoToStore, true, 320, 50, "Empty shelf: go to the store"); ((RectTransform)emptyStore.transform).At(Vector2.zero, new Vector2(150, 14), new Vector2(320, 50));
        }
        void Store()
        {
            var f = SidDecorKit.Panel(drawer, "Department Store card", SidDecorKit.White, out var card); card.Place(new Vector2(1, 0), Vector2.one, new Vector2(-252, 14), new Vector2(-14, -84)); storeCard = card;
            var pic = SidUI.Icon(f, SidDecorKit.Art("img-store"), Color.white, 90); ((RectTransform)pic.transform).At(new Vector2(0, 1), new Vector2(10, -8), new Vector2(84, 84));
            storeTitle = SidDecorKit.Text(f, "Need more furniture?", 18, true, SidDecorKit.Heading, TextAnchor.MiddleLeft, true); storeTitle.rectTransform.Place(new Vector2(0, 1), Vector2.one, new Vector2(100, -58), new Vector2(-8, -10));
            var line = SidDecorKit.Text(f, "Department Store, Beacon Avenue", 13, false, SidDecorKit.Caption, TextAnchor.UpperLeft, true); line.rectTransform.Place(new Vector2(0, 1), Vector2.one, new Vector2(100, -96), new Vector2(-8, -60));
            storeButton = SidDecorKit.Button(f, "Go shopping", SidDecorKit.Px("gift"), decor.GoToStore, true, 210, 53, "Go to the Department Store"); ((RectTransform)storeButton.transform).At(new Vector2(0.5f, 0), new Vector2(0, 12), new Vector2(210, 53));
        }
        RectTransform storeCard; Text storeTitle;

        // ------------------------------------------------------------ the Colours page
        void ColoursPage()
        {
            var f = SidDecorKit.Panel(drawer, "Colours", SidDecorKit.Page, out coloursPanel); coloursPanel.Place(Vector2.zero, Vector2.one, new Vector2(14, 14), new Vector2(-14, -84));
            // what is being painted, and where
            partTitle = SidDecorKit.Text(f, "", 25, true, SidDecorKit.Heading); partTitle.rectTransform.At(new Vector2(0, 1), new Vector2(20, -12), new Vector2(250, 36));
            partNote = SidDecorKit.Text(f, "", 15, false, SidDecorKit.Caption, TextAnchor.UpperLeft, true); partNote.rectTransform.At(new Vector2(0, 1), new Vector2(20, -50), new Vector2(250, 42));
            var s = SidDecorKit.Panel(f, "Where", SidDecorKit.White, out scope); scope.At(Vector2.zero, new Vector2(18, 16), new Vector2(252, 54));
            void Seg(string label, float x, Action a, out Image face, out Text text) { SidDecorKit.Hit(s, label, a, SidDecorKit.Action, out face, 1); face.rectTransform.Place(new Vector2(x, 0), new Vector2(x + 0.5f, 1), new Vector2(4, 4), new Vector2(-4, -4)); text = SidDecorKit.Text(face.transform, label, 16, false, Color.white, TextAnchor.MiddleCenter); text.rectTransform.Fill(3); }
            Seg("This room", 0, () => { if (part == Furniture) which = 0; else wholeHouse = false; Refresh(); }, out scopeRoom, out scopeRoomText);
            Seg("Whole house", 0.5f, () => { if (part == Furniture) which = 1; else wholeHouse = true; Refresh(); }, out scopeHouse, out scopeHouseText);

            // ready-made looks: a little room in each one's colours
            looksView = SidUI.Scroll(f, out var looks, false); looksView.Place(Vector2.zero, Vector2.one, new Vector2(288, 8), new Vector2(-10, -8));
            looks.anchorMin = Vector2.zero; looks.anchorMax = new Vector2(0, 1); looks.pivot = new Vector2(0, 0.5f); float lx = 4;
            foreach (var k in SidHomePaint.Looks)
            {
                var look = k; SidDecorKit.Hit(looks, "Look " + k.name, () => decor.PaintLook(look, Room), SidDecorKit.Cream2, out var face);
                face.rectTransform.Place(new Vector2(0, 0), new Vector2(0, 1), new Vector2(lx, 6), new Vector2(lx + 142, -6)); lx += 152;
                var pic = SidUI.Panel(face.transform, SidDecorKit.Border, SidDesign.Rounded, "Room"); pic.raycastTarget = false; pic.rectTransform.Place(Vector2.zero, Vector2.one, new Vector2(10, 38), new Vector2(-10, -10));
                bool orig = k.name == "Original"; Color C(int p) => orig ? new[] { SidUI.Hex("#F4E7D3"), SidUI.Hex("#A9C2A4"), SidUI.Hex("#FFF8EE"), SidUI.Hex("#EBB59F"), SidUI.Hex("#B9662F"), SidUI.Hex("#9A6440") }[p] : look.c[p];
                void Box(float x0, float y0, float x1, float y1, Color c) { var b = SidUI.Panel(pic.transform, c, null, "Part"); b.sprite = null; b.raycastTarget = false; b.rectTransform.Place(new Vector2(x0, y0), new Vector2(x1, y1), Vector2.zero, Vector2.zero); }
                Box(0.03f, 0.05f, 0.97f, 0.95f, C(SidHomePaint.Wall)); Box(0.03f, 0.22f, 0.97f, 0.48f, C(SidHomePaint.Lower)); Box(0.03f, 0.47f, 0.97f, 0.52f, C(SidHomePaint.Trim)); Box(0.03f, 0.05f, 0.97f, 0.22f, C(SidHomePaint.Floor));
                Box(0.10f, 0.22f, 0.32f, 0.84f, C(SidHomePaint.Trim)); Box(0.13f, 0.22f, 0.29f, 0.80f, C(SidHomePaint.Door));
                Box(0.50f, 0.52f, 0.84f, 0.88f, C(SidHomePaint.Trim)); Box(0.54f, 0.56f, 0.80f, 0.84f, SidUI.Hex("#BFE3F2")); Box(0.47f, 0.42f, 0.57f, 0.90f, C(SidHomePaint.Curtain)); Box(0.77f, 0.42f, 0.87f, 0.90f, C(SidHomePaint.Curtain));
                var n = SidDecorKit.Text(face.transform, k.name, 16, false, SidDecorKit.Heading, TextAnchor.MiddleCenter); n.rectTransform.Place(Vector2.zero, new Vector2(1, 0), new Vector2(4, 8), new Vector2(-4, 34));
            }
            looks.sizeDelta = new Vector2(lx, 0);

            // and for the outside: a little house in each one's colours
            outLooks = SidUI.Scroll(f, out var fronts, false); outLooks.Place(Vector2.zero, Vector2.one, new Vector2(288, 8), new Vector2(-10, -8));
            fronts.anchorMin = Vector2.zero; fronts.anchorMax = new Vector2(0, 1); fronts.pivot = new Vector2(0, 0.5f); lx = 4;
            foreach (var k in SidHouseFront.Looks)
            {
                var look = k; SidDecorKit.Hit(fronts, "Outside look " + k.name, () => decor.PaintFront(look), SidDecorKit.Cream2, out var face);
                face.rectTransform.Place(new Vector2(0, 0), new Vector2(0, 1), new Vector2(lx, 6), new Vector2(lx + 142, -6)); lx += 152;
                var pic = SidUI.Panel(face.transform, SidDecorKit.Border, SidDesign.Rounded, "House"); pic.raycastTarget = false; pic.rectTransform.Place(Vector2.zero, Vector2.one, new Vector2(10, 38), new Vector2(-10, -10));
                bool orig = k.name == "Original"; Color C(int p) => orig ? new[] { SidUI.Hex("#FFFBEE"), SidUI.Hex("#505A72"), SidUI.Hex("#E3C49A"), SidUI.Hex("#B98A62"), SidUI.Hex("#4E7DB5"), Color.white, SidUI.Hex("#D8D3C8") }[p - SidHomePaint.Outside] : look[p];
                Image Box(float x0, float y0, float x1, float y1, Color c) { var b = SidUI.Panel(pic.transform, c, null, "Part"); b.sprite = null; b.raycastTarget = false; b.rectTransform.Place(new Vector2(x0, y0), new Vector2(x1, y1), Vector2.zero, Vector2.zero); return b; }
                Box(0.03f, 0.05f, 0.97f, 0.95f, SidUI.Hex("#BFE3F2")); Box(0.03f, 0.05f, 0.97f, 0.17f, SidUI.Hex("#9CC78B"));
                Box(0.70f, 0.60f, 0.79f, 0.93f, C(SidHomePaint.OutStone)); Box(0.20f, 0.12f, 0.80f, 0.60f, C(SidHomePaint.OutWall)); Box(0.18f, 0.09f, 0.82f, 0.17f, C(SidHomePaint.OutStone));
                var roof = Box(0.10f, 0.52f, 0.90f, 1.02f, C(SidHomePaint.OutRoof)); roof.sprite = SidDecorKit.Px("roofshape"); roof.type = Image.Type.Simple; roof.preserveAspect = false; Box(0.12f, 0.50f, 0.88f, 0.55f, C(SidHomePaint.OutTrim));
                Box(0.27f, 0.17f, 0.43f, 0.47f, C(SidHomePaint.OutTrim)); Box(0.29f, 0.17f, 0.41f, 0.44f, C(SidHomePaint.OutDoor));
                Box(0.50f, 0.25f, 0.56f, 0.44f, C(SidHomePaint.OutShutter)); Box(0.69f, 0.25f, 0.75f, 0.44f, C(SidHomePaint.OutShutter)); Box(0.56f, 0.25f, 0.69f, 0.44f, C(SidHomePaint.OutTrim)); Box(0.58f, 0.28f, 0.67f, 0.41f, SidUI.Hex("#8FC4DE"));
                var n = SidDecorKit.Text(face.transform, k.name, 16, false, SidDecorKit.Heading, TextAnchor.MiddleCenter); n.rectTransform.Place(Vector2.zero, new Vector2(1, 0), new Vector2(4, 8), new Vector2(-4, 34));
            }
            fronts.sizeDelta = new Vector2(lx, 0);

            // swatches: the house's own colour first, then the paints, in three rows
            swatchView = SidUI.New("Swatches", f); swatchView.Place(Vector2.zero, Vector2.one, new Vector2(288, 8), new Vector2(-590, -8));
            for (int i = 0; i < Mathf.Max(SidHomePaint.Paints.Length, SidHomePaint.FloorPaints.Length, SidHouseFront.RoofPaints.Length); i++)
            {
                var sw = new Swatch(); int k = i;
                SidDecorKit.Hit(swatchView, "Swatch " + i, () => Give(sw.c), Color.white, out var face, 1.12f, SidUI.Circle); face.type = Image.Type.Simple; face.color = new Color(1, 1, 1, 0.002f);
                sw.go = face.gameObject;
                sw.ring = SidUI.Icon(face.transform, SidUI.Circle, SidDecorKit.Action, 60); sw.ring.preserveAspect = false; ((RectTransform)sw.ring.transform).Fill(-4);
                var edge = SidUI.Icon(face.transform, SidUI.Circle, SidDecorKit.Border, 50); ((RectTransform)edge.transform).Fill();
                sw.dot = SidUI.Icon(face.transform, SidUI.Circle, Color.white, 46); ((RectTransform)sw.dot.transform).Fill(2);
                if (i == 0) { var t = SidDecorKit.Text(swatchView, "Original", 15, false, SidDecorKit.Body, TextAnchor.MiddleCenter, name: "Original"); t.rectTransform.At(new Vector2(0, 0.5f), new Vector2(0, -58), new Vector2(100, 22)); }
                swatches.Add(sw);
            }
            // a colour of your own
            mixer = SidUI.New("Mixer", f); mixer.Place(new Vector2(1, 0), Vector2.one, new Vector2(-570, 8), new Vector2(-14, -8));
            var mt = SidDecorKit.Text(mixer, "Mix your own", 18, true, SidDecorKit.Heading); mt.rectTransform.At(new Vector2(0, 1), new Vector2(102, -4), new Vector2(300, 28));
            var pot = SidDecorKit.Panel(mixer, "Mixed colour", Color.white, out var potR, 4); potR.At(new Vector2(0, 0.5f), new Vector2(0, -2), new Vector2(84, 118)); mixed = pot.GetComponent<Image>();
            SidDecorSlider Slide(string label, float y, out Image strip)
            {
                var l = SidDecorKit.Text(mixer, label, 14, false, SidDecorKit.Caption); l.rectTransform.At(new Vector2(0, 1), new Vector2(102, y - 4), new Vector2(82, 34));
                var edge = SidUI.Panel(mixer, SidDecorKit.Border, SidUI.Pill, "Slider " + label); edge.rectTransform.At(new Vector2(0, 1), new Vector2(190, y - 6), new Vector2(350, 28));
                var mask = SidUI.Panel(edge.transform, Color.white, SidUI.Pill, "Strip"); mask.rectTransform.Fill(2); mask.raycastTarget = false; SidDecorKit.Round(edge, 28); SidDecorKit.Round(mask, 24); mask.gameObject.AddComponent<Mask>().showMaskGraphic = true;
                strip = SidUI.Panel(mask.transform, Color.white, null, "Colours"); strip.type = Image.Type.Simple; strip.raycastTarget = false; strip.rectTransform.Fill();
                var sl = edge.gameObject.AddComponent<SidDecorSlider>(); var knob = SidUI.Icon(edge.transform, SidUI.Circle, SidDecorKit.Border, 36); knob.name = "Knob"; sl.knob = (RectTransform)knob.transform; sl.knob.pivot = new Vector2(0.5f, 0.5f);
                var kf = SidUI.Icon(knob.transform, SidUI.Circle, Color.white, 30); ((RectTransform)kf.transform).Fill(3); sl.knobFace = kf;
                sl.done = () => { if (mixing) { mixing = false; Give(Mix()); } }; return sl;
            }
            hue = Slide("Colour", -36, out hueStrip); strength = Slide("Strength", -80, out strengthStrip); bright = Slide("Brightness", -124, out brightStrip);
            hue.changed = v => { hv = v; if (sv < 0.12f) sv = 0.45f; Mixing(); }; strength.changed = v => { sv = v; Mixing(); }; bright.changed = v => { vv = v; Mixing(); };
            var ht = Strip(64); for (int x = 0; x < 64; x++) ht.SetPixel(x, 0, Color.HSVToRGB(x / 63f, 0.62f, 0.95f)); ht.Apply(); hueStrip.sprite = Of(ht);
            strengthTex = Strip(16); brightTex = Strip(16); strengthStrip.sprite = Of(strengthTex); brightStrip.sprite = Of(brightTex);
            // no piece chosen yet
            var hintIn = SidDecorKit.Panel(f, "Click a piece", SidDecorKit.Cream2, out pieceHint, 0, false, SidDecorKit.YellowDeep); pieceHint.Place(Vector2.zero, Vector2.one, new Vector2(288, 18), new Vector2(-14, -18));
            var hi = SidUI.Icon(hintIn, SidDecorKit.Px("hand"), SidDecorKit.Body, 44); ((RectTransform)hi.transform).At(new Vector2(0, 0.5f), new Vector2(28, 0), new Vector2(44, 44));
            pieceNote = SidDecorKit.Text(hintIn, "", 20, false, SidDecorKit.Heading, TextAnchor.MiddleLeft, true); pieceNote.rectTransform.Place(Vector2.zero, Vector2.one, new Vector2(94, 8), new Vector2(-20, -8));
        }
        Text pieceNote;
        static Texture2D Strip(int w) => new Texture2D(w, 1, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
        static Sprite Of(Texture2D t) => Sprite.Create(t, new Rect(0, 0, t.width, 1), new Vector2(0.5f, 0.5f), 100, 0, SpriteMeshType.FullRect);

        RectTransform outLooks; bool Out => SidDecor.Outside; bool wasColours; int wasPart = Looks;
        /// <summary>The room a colour goes to (-1: the whole house); outside, the design the colours belong to.</summary>
        int Room => Out ? SidHouseFront.Slot(home) : wholeHouse ? -1 : decor.RoomNow;
        int Here => Out ? SidHouseFront.Slot(home) : decor.RoomNow;
        /// <summary>The front of the house came into view, or the room again: the Colours page for it, and afterwards the page there was.</summary>
        internal void ShowOutside(bool on)
        {
            mixing = false; hoverTag.gameObject.SetActive(false);
            if (on) { wasColours = colours; wasPart = part; ShowPart(Looks); return; }
            part = wasPart; if (part == Furniture && !piece) part = Looks;
            if (wasColours) ShowPart(part); else SetGroup(group);
        }
        /// <summary>The Colours page, on one part of the room (or the ready-made looks, or furniture).</summary>
        public void ShowPart(int p)
        {
            if (Garden) return;
            bool was = colours; colours = true; part = p; if (p != Furniture) { piece = null; pieceUid = null; decor.Deselect(); }
            if (!was) { expanded = false; Size(); }
            Refresh();
            if (p >= 0) Mixer(SidHomePaint.Get(home, p, Here), own[p]);
        }
        /// <summary>The Colours page, on a piece of furniture.</summary>
        internal void ShowPiece(SidFurniture f)
        {
            if (Garden || !f) return;
            if (pieceUid != f.uid) which = 0;
            piece = f; pieceUid = f.uid; ShowPart(Furniture);
            if (piece && SidDye.Can(piece)) Mixer(SidDye.Get(piece.placed.variant, 0), SidDye.Of(piece.item).main);
        }
        /// <summary>The colour being mixed, shown while the slider is held.</summary>
        void TryOn(Color c)
        {
            if (home == null || !colours) return;
            if (part == Furniture) { if (piece) decor.Try(piece, which, c); }
            else if (part >= 0) SidHomePaint.Preview(home, part, Room, c);
        }
        void Give(Color c)
        {
            if (part == Furniture) { if (piece) { decor.PaintPiece(piece, which, c); } }
            else if (part >= 0) decor.PaintPart(part, Room, c);
            if (!Same(c, Color.white)) Mixer(c, c);
        }
        void Mixer(Color c, Color ownColour) { if (c == Color.white) c = ownColour.a > 0 ? ownColour : new Color(0.9f, 0.8f, 0.7f); Color.RGBToHSV(c, out hv, out sv, out vv); Strips(); }
        /// <summary>The mixed colour (pure white means "as built", so a mixed white is a hair off it).</summary>
        Color Mix() { var c = Color.HSVToRGB(Mathf.Min(hv, 0.999f), sv, Mathf.Lerp(0.12f, 1, vv)); if (c.r > 0.996f && c.g > 0.996f && c.b > 0.996f) c = new Color(0.992f, 0.992f, 0.992f); c.a = 1; return (Color)(Color32)c; }
        void Mixing() { mixing = true; Strips(); TryOn(Mix()); }
        void Strips()
        {
            for (int x = 0; x < 16; x++) { strengthTex.SetPixel(x, 0, Color.HSVToRGB(hv, x / 15f, Mathf.Lerp(0.12f, 1, vv))); brightTex.SetPixel(x, 0, Color.HSVToRGB(hv, sv, Mathf.Lerp(0.12f, 1, x / 15f))); }
            strengthTex.Apply(); brightTex.Apply(); hue.Set(hv); strength.Set(sv); bright.Set(vv); var c = Mix(); mixed.color = c; hue.knobFace.color = Color.HSVToRGB(hv, 0.62f, 0.95f); strength.knobFace.color = bright.knobFace.color = c;
        }

        // ------------------------------------------------------------ a piece in hand, a piece chosen
        void HoldBar()
        {
            var f = SidDecorKit.Panel(root, "In your hands", SidDecorKit.Page, out holdBar, 4, true); holdBar.At(new Vector2(0.5f, 0), new Vector2(0, DrawerTop + 14), new Vector2(980, 78));
            holdText = SidDecorKit.Text(f, "", 19, false, SidDecorKit.Heading, TextAnchor.MiddleLeft, true); holdText.rectTransform.Place(Vector2.zero, Vector2.one, new Vector2(24, 2), new Vector2(-560, -2));
            float x = -12;
            Button B(string label, string icon, Action a, float w, bool mirror = false) { var b = SidDecorKit.Button(f, label, SidDecorKit.Px(icon), a, false, w, 53, label == "" ? mirror ? "Turn left" : "Turn right" : label, mirror); ((RectTransform)b.transform).At(new Vector2(1, 0.5f), new Vector2(x, 0), new Vector2(w, 53)); x -= w + 10; return b; }
            B("Cancel", "close", decor.CancelHeld, 142); B("Put away", "bag", decor.PutAwayHeld, 162); holdR = B("Turn", "turn", () => decor.RotateHeld(1), 118); holdL = B("", "turn", () => decor.RotateHeld(-1), 57, true);
            holdBar.gameObject.SetActive(false);
            // a word of advice until something has been clicked
            var hf = SidDecorKit.Panel(root, "Advice", SidDecorKit.Page, out hint); hint.At(new Vector2(0.5f, 0), new Vector2(0, DrawerTop + 14), new Vector2(760, 46)); foreach (var g in hint.GetComponentsInChildren<Graphic>()) g.raycastTarget = false;
            hintText = SidDecorKit.Text(hf, "", 17, false, SidDecorKit.Body, TextAnchor.MiddleCenter); hintText.rectTransform.Fill(4);
        }
        void BubbleBar()
        {
            var f = SidDecorKit.Panel(root, "Piece buttons", SidDecorKit.Page, out bubble, 4, true); bubble.anchorMin = bubble.anchorMax = new Vector2(0.5f, 0.5f); bubble.pivot = new Vector2(0.5f, 0.5f);
            f.GetComponent<Image>().raycastTarget = true;
            bubbleName = SidDecorKit.Text(f, "", 19, true, SidDecorKit.Heading, TextAnchor.MiddleCenter); bubbleName.rectTransform.Place(new Vector2(0, 1), Vector2.one, new Vector2(14, -36), new Vector2(-46, -6));
            var close = SidDecorKit.Hit(f, "Close", decor.Deselect, SidDecorKit.Cream2, out var cf); cf.rectTransform.At(Vector2.one, new Vector2(-8, -6), new Vector2(32, 30)); var ci = SidUI.Icon(cf.transform, SidDecorKit.Px("close"), SidDecorKit.Body, 16); ((RectTransform)ci.transform).At(new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(16, 16));
            Button B(string label, string icon, Action a, bool mirror = false)
            {
                var h = SidDecorKit.Hit(f, label, a, SidDecorKit.Cream2, out var face); h.enter = () => face.color = SidDecorKit.Hover; h.exit = () => face.color = SidDecorKit.Cream2; face.rectTransform.anchorMin = face.rectTransform.anchorMax = face.rectTransform.pivot = Vector2.zero; face.rectTransform.sizeDelta = new Vector2(78, 70);
                var i = SidUI.Icon(face.transform, SidDecorKit.Px(icon), SidDecorKit.Body, 30); ((RectTransform)i.transform).At(new Vector2(0.5f, 1), new Vector2(0, -8), new Vector2(30, 30)); if (mirror) i.transform.localScale = new Vector3(-1, 1, 1);
                var t = SidDecorKit.Text(face.transform, label, 14, false, SidDecorKit.Body, TextAnchor.MiddleCenter); t.rectTransform.Place(Vector2.zero, new Vector2(1, 0), new Vector2(2, 6), new Vector2(-2, 28)); return h.button;
            }
            turnL = B("Turn left", "turn", () => decor.TurnSelected(-1), true); turnR = B("Turn right", "turn", () => decor.TurnSelected(1)); moveButton = B("Move", "move", () => decor.MoveSelected());
            colourButton = B("Colour", "paint", () => { var s = SidDecor.Selected; if (s) ShowPiece(s); }); awayButton = B("Put away", "bag", decor.PutAwaySelected); moreButton = B("One more", "more", decor.AnotherOfSelected);
            bubble.gameObject.SetActive(false);
        }
        Button moveButton, awayButton; SidFurniture bubbled; bool learned;
        /// <summary>Show a chosen piece's buttons (null: none is chosen).</summary>
        internal void Select(SidFurniture f)
        {
            bubbled = f;
            if (!f) { if (bubble.gameObject.activeSelf) bubble.gameObject.SetActive(false); return; }
            learned = true; if (colours) ShowPiece(f);          // (its buttons beside it, its colours in the drawer)
            bubbleName.text = f.Item.name; bubble.gameObject.SetActive(true); BubbleButtons();
            bubble.localScale = Vector3.one * (SidSave.Settings.reduceMotion ? 1 : 0.8f);
            Track(SidCamera.I ? SidCamera.I.cam : null);
        }
        void BubbleButtons()
        {
            var f = bubbled; if (!f || f.Item == null) return; bool wall = f.mount == "wall"; float x = 10;
            void Put(Button b, bool on) { b.gameObject.SetActive(on); if (!on) return; ((RectTransform)b.transform).anchoredPosition = new Vector2(x, 10); x += 84; }
            Put(turnL, !wall); Put(turnR, !wall); Put(moveButton, true); Put(colourButton, !colours && !Garden && !SidTutorial.Active && SidDye.Can(f)); Put(awayButton, true); Put(moreButton, SidSave.State.Count(f.item) > 0);
            bubble.sizeDelta = new Vector2(x + 8, 128);
        }
        /// <summary>Keep the buttons beside their piece: above it, or at its side when there is no room above.</summary>
        void Track(Camera cam)
        {
            if (!bubbled || !cam) { if (bubble.gameObject.activeSelf) bubble.gameObject.SetActive(false); return; }
            var s = bubble.localScale.x; if (s < 1) bubble.localScale = Vector3.one * Mathf.Min(1, Mathf.Lerp(s, 1.04f, 1 - Mathf.Exp(-16 * Time.unscaledDeltaTime)));
            var box = bubbled.box; var tr = bubbled.transform;
            var c = box ? box.center : Vector3.up * 0.5f; var e = box ? box.size / 2 : Vector3.one * 0.3f;
            float x0 = float.MaxValue, y0 = float.MaxValue, x1 = float.MinValue, y1 = float.MinValue; bool seen = false;
            for (int k = 0; k < 8; k++)
            {
                var sp = cam.WorldToScreenPoint(tr.TransformPoint(c + new Vector3((k & 1) == 0 ? -e.x : e.x, (k & 2) == 0 ? -e.y : e.y, (k & 4) == 0 ? -e.z : e.z))); if (sp.z <= 0) continue;
                seen = true; RectTransformUtility.ScreenPointToLocalPointInRectangle(root, sp, null, out var l); x0 = Mathf.Min(x0, l.x); y0 = Mathf.Min(y0, l.y); x1 = Mathf.Max(x1, l.x); y1 = Mathf.Max(y1, l.y);
            }
            if (!seen) return;
            var h = root.rect.size / 2; var z = bubble.sizeDelta / 2; float top = h.y - HeaderBottom - 14 - z.y, low = -h.y + DrawerTop + 14 + z.y, left = -h.x + 24 + z.x, right = h.x - 100 - z.x;
            Vector2 at;
            if (y1 + 14 + z.y <= top) at = new Vector2((x0 + x1) / 2, y1 + 14 + z.y);
            else if (x1 + 14 + z.x <= right) at = new Vector2(x1 + 14 + z.x, (y0 + y1) / 2);
            else if (x0 - 14 - z.x >= left) at = new Vector2(x0 - 14 - z.x, (y0 + y1) / 2);
            else at = new Vector2((x0 + x1) / 2, top);
            bubble.anchoredPosition = new Vector2(Mathf.Clamp(at.x, left, right), Mathf.Clamp(at.y, low, top));
        }

        RectTransform Floating(string name, Color bg, out Text text, Color ink)
        {
            var f = SidDecorKit.Panel(root, name, bg, out var r); foreach (var g in r.GetComponentsInChildren<Graphic>()) g.raycastTarget = false;
            r.anchorMin = r.anchorMax = new Vector2(0.5f, 0.5f); r.pivot = new Vector2(0.5f, 0); r.sizeDelta = new Vector2(300, 46);
            text = SidDecorKit.Text(f, "", 18, false, ink, TextAnchor.MiddleCenter); text.rectTransform.Place(Vector2.zero, Vector2.one, new Vector2(14, 0), new Vector2(-14, 0));
            r.gameObject.SetActive(false); return r;
        }
        /// <summary>A name beside a button that has only a picture.</summary>
        void Tip(GameObject on, string text, bool left)
        {
            var h = on.AddComponent<SidDecorHit>(); h.swell = 1;
            h.enter = () => { tipText.text = text; tip.sizeDelta = new Vector2(text.Length * 9.5f + 40, 42); var c = root.InverseTransformPoint(((RectTransform)on.transform).TransformPoint(((RectTransform)on.transform).rect.center)); tip.pivot = new Vector2(1, 0.5f); tip.anchoredPosition = new Vector2(c.x - 40, c.y); tip.gameObject.SetActive(true); tip.SetAsLastSibling(); };
            h.exit = () => tip.gameObject.SetActive(false);
        }

        // ------------------------------------------------------------ showing
        public void Show(SidHomeContext h)
        {
            home = h; state = null; colours = false; expanded = false; part = Looks; piece = null; pieceUid = null; wholeHouse = false; learned = false; mixing = false;
            root.gameObject.SetActive(true); root.SetAsLastSibling();
            homeLabel.text = h != null && !string.IsNullOrEmpty(h.label) ? h.label : "Your home";
            var s = SidSave.State;
            // a garden shows only its own categories; planters go in gardens only
            foreach (var c in chips)
            {
                bool any = c.group != "garden";
                if (Garden && c.group != All) { any = false; foreach (var t in tiles) if (t.item.group == c.group && Fits(t.item) && (t.item.price > 0 || s.Count(t.item.id) > 0 || SidDeptItems.IsDeptItem(t.item.id))) { any = true; break; } }
                c.go.SetActive(any);
            }
            LayChips(chips);
            bool one = Garden || SidTutorial.Active; pageColours.gameObject.SetActive(!one); pagesBox.offsetMax = new Vector2(one ? 155 : 306, -3);      // (a lone tab gets a pill its own size)
            bubble.gameObject.SetActive(false); holdBar.gameObject.SetActive(false); reason.gameObject.SetActive(false); hoverTag.gameObject.SetActive(false); tip.gameObject.SetActive(false); bubbled = null; fx.Clear();
            Size();
            // everything you own at a glance; Summer's tour points at the categories one by one, a garden starts on its planters
            string first = null; foreach (var t in tiles) if (s.Count(t.item.id) > 0 && Fits(t.item)) { first = t.item.group; break; }
            SetGroup(SidTutorial.Active ? first ?? "seating" : Garden && first == null ? "garden" : All);
        }
        public void Hide()
        {
            if (Visible && !SidTutorial.Active) SidHUD.I?.SetToastOffset(0);
            if (root) root.gameObject.SetActive(false); home = null; bubbled = null; piece = null;
        }
        public void SetFacing(string text) { if (Facing != text) Facing = text; }
        /// <summary>The wall the view faces ("Back wall"...).</summary>
        public string Facing { get; private set; } = "";

        public void SetGroup(string g)
        {
            if (g == "paint") { ShowPart(colours ? part : SidHomePaint.Wall); return; }
            group = Array.IndexOf(Groups, g) >= 0 ? g : "seating"; colours = false; piece = null; decor.StopTrying();
            items.anchoredPosition = Vector2.zero; Refresh();
        }
        /// <summary>The whole collection at once (the drawer opens up over the room), or a single row again.</summary>
        internal void Expand(bool on)
        {
            if (expanded == on) return;
            expanded = on; if (on) { colours = false; decor.Deselect(); }
            items.anchoredPosition = Vector2.zero; Size(); Refresh();
        }
        void Size() { dock.gameObject.SetActive(!expanded); drawer.offsetMax = new Vector2(-24, expanded ? DrawerAll : DrawerTop); }
        /// <summary>Is a point of the screen on the drawer (a piece let go there goes back in the bag)?</summary>
        internal bool OverDrawer(Vector2 screen) => root && RectTransformUtility.RectangleContainsScreenPoint(drawer, screen, null);

        /// <summary>How many of a piece are set out in this home (counted by the last Refresh).</summary>
        public int PlacedHere(string id) => id != null && placedHere.TryGetValue(id, out var n) ? n : 0;
        bool Garden => home != null && home.garden;
        bool Fits(SidItem it) => Garden ? SidGardenRules.Outdoor(it) : !SidGardenRules.GardenOnly(it);
        static bool Same(Color a, Color b) => Mathf.Abs(a.r - b.r) + Mathf.Abs(a.g - b.g) + Mathf.Abs(a.b - b.b) < 0.012f;

        void LayChips(List<Chip> list)
        {
            int n = 0; foreach (var c in list) if (c.go.activeSelf) n++;
            var row = (RectTransform)list[0].go.transform.parent; Canvas.ForceUpdateCanvases(); float w = Mathf.Clamp((row.rect.width > 100 ? row.rect.width : 1200) / Mathf.Max(1, n), 60, 108), x = 0;
            foreach (var c in list) { if (!c.go.activeSelf) continue; c.face.rectTransform.Place(Vector2.zero, new Vector2(0, 1), new Vector2(x + 3, 0), new Vector2(x + w - 3, 0)); c.face.rectTransform.pivot = new Vector2(0.5f, 0.5f); x += w; }
        }
        static void Tab(Image face, Text text, Image icon, bool on, bool tint = true) { face.color = on ? SidDecorKit.Action : SidDecorKit.Page; if (text) text.color = on ? Color.white : SidDecorKit.Body; if (icon && tint) icon.color = on ? Color.white : SidDecorKit.Body; }

        /// <summary>What you own, the colours, the rooms and the cozy stars, as they are now.</summary>
        public void Refresh()
        {
            if (!root || home == null) return;
            Purse(); Counts();
            bool tour = SidTutorial.Active;
            Tab(pageItems, pageItemsText, pageItemsIcon, !colours); Tab(pageColours, pageColoursText, pageColoursIcon, colours);
            chipRow.gameObject.SetActive(!colours); partRow.gameObject.SetActive(colours); body.gameObject.SetActive(!colours); storeCard.gameObject.SetActive(!colours && !expanded); coloursPanel.gameObject.SetActive(colours); seeAll.gameObject.SetActive(!colours); purseBox.gameObject.SetActive(!colours);
            body.offsetMax = new Vector2(expanded ? -14 : -264, -84); seeAllText.text = expanded ? "Show less" : "See all";
            storeButton.interactable = emptyStore.interactable = !tour;          // (Summer walks you there herself)
            storeTitle.text = Garden ? "More for your garden?" : "Need more furniture?";
            if (colours) ColoursNow(); else Items();
            undoButton.gameObject.SetActive(!Garden && !tour); undoButton.interactable = decor.CanUndo;
            Rooms(); Cozy(); Advice(); BubbleButtons();
        }
        void Counts()
        {
            placedHere.Clear(); placedIn.Clear();
            if (home.items == null) return;
            foreach (var p in home.items)
            {
                if (p == null || string.IsNullOrEmpty(p.item)) continue;
                placedHere[p.item] = PlacedHere(p.item) + 1;
                string at = Garden ? "In the garden" : home.layout ? RoomName(p) : "In your home";
                placedIn[p.item] = placedIn.TryGetValue(p.item, out var other) && other != at ? "In your home" : at;
            }
        }
        string RoomName(SidPlaced p)
        {
            for (int i = 0; i < home.layout.rooms.Count; i++) if (home.layout.rooms[i].Contains(new Vector2(p.lx, p.lz))) return SidHomeRooms.Name(home, i);
            return "In your home";
        }

        // ------------------------------------------------------------ my items
        void Items()
        {
            var s = SidSave.State; order.Clear(); int bag = 0, out_ = 0;
            foreach (var t in tiles)
            {
                int n = s.Count(t.item.id); bool show = (group == All || t.item.group == group) && n > 0 && Fits(t.item);
                t.go.SetActive(show); if (!show) continue;
                order.Add(t); bag += n; t.badge.gameObject.SetActive(n > 1); if (n > 1) t.count.text = "×" + n;
            }
            foreach (var kv in placedHere)
            {
                var it = SidCatalog.Get(kv.Key); if (it == null || !it.furniture || homeTiles.Exists(t => t.item == it)) continue;
                homeTiles.Add(MakeTile(it, true));
            }
            foreach (var t in homeTiles)
            {
                int n = PlacedHere(t.item.id); bool show = n > 0 && (group == All || t.item.group == group);
                t.go.SetActive(show); if (!show) continue;
                order.Add(t); out_ += n; t.badge.gameObject.SetActive(n > 1); if (n > 1) t.count.text = "×" + n; t.sub.text = placedIn.TryGetValue(t.item.id, out var at) ? at : "";
            }
            // the bag first, by kind, then by name
            order.Sort((a, b) =>
            {
                if (a.home != b.home) return a.home ? 1 : -1;
                int oa = Array.IndexOf(Groups, a.item.group), ob = Array.IndexOf(Groups, b.item.group); if (oa != ob) return oa - ob;
                int c = string.Compare(a.item.name, b.item.name, StringComparison.OrdinalIgnoreCase); return c != 0 ? c : string.CompareOrdinal(a.item.id, b.item.id);
            });
            foreach (var c in chips)
            {
                Tab(c.face, c.label, c.pic, c.group == group, c.group == All);
                int n = 0, have = 0; foreach (var t in tiles) if ((c.group == All || t.item.group == c.group) && Fits(t.item)) { n += s.Count(t.item.id); have += PlacedHere(t.item.id); }
                c.badge.gameObject.SetActive(n > 0); if (n > 0) c.count.text = n > 99 ? "99+" : n.ToString();
                if (c.group != All) c.pic.color = new Color(1, 1, 1, n + have > 0 || c.group == group ? 1 : 0.55f);
            }
            Lay(bag, out_);
        }
        void Lay(int bag, int out_)
        {
            const float W = 128, H = 176, gap = 8; float width = Mathf.Max(400, root.rect.width - 48 - 28 - 16 - (expanded ? 0 : 250)), x = 0, y = 0;
            bool any = order.Exists(t => !t.home), anyHome = order.Exists(t => t.home), empty = !any;
            var sr = itemsView.GetComponent<ScrollRect>(); sr.horizontal = !expanded; sr.vertical = expanded;
            items.anchorMin = new Vector2(0, 1); items.anchorMax = new Vector2(0, 1); items.pivot = new Vector2(0, 1);
            void Head(RectTransform r, Text title, bool on, string words)
            {
                r.gameObject.SetActive(on); if (!on) return; var icon = (RectTransform)r.Find("Icon"); title.text = words;
                r.anchorMin = r.anchorMax = r.pivot = new Vector2(0, 1);
                if (expanded) { if (x > 0) { x = 0; y += H + gap; } r.anchoredPosition = new Vector2(0, -y); r.sizeDelta = new Vector2(width, 40); icon.At(new Vector2(0, 0.5f), new Vector2(6, 0), new Vector2(28, 28)); title.alignment = TextAnchor.MiddleLeft; title.rectTransform.Place(Vector2.zero, Vector2.one, new Vector2(44, 0), Vector2.zero); y += 46; }
                else { r.anchoredPosition = new Vector2(x, 0); r.sizeDelta = new Vector2(96, H); icon.At(new Vector2(0.5f, 0.5f), new Vector2(0, 34), new Vector2(34, 34)); title.alignment = TextAnchor.UpperCenter; title.rectTransform.Place(Vector2.zero, Vector2.one, new Vector2(4, 8), new Vector2(-4, -84)); x += 96 + gap; }
            }
            void Put(RectTransform r, float w) { if (expanded && x + w > width + 0.5f && x > 0) { x = 0; y += H + gap; } r.anchorMin = r.anchorMax = new Vector2(0, 1); r.pivot = new Vector2(0.5f, 0.5f); r.sizeDelta = new Vector2(w, H); r.anchoredPosition = new Vector2(x + w / 2, -y - H / 2); x += w + gap; }
            string sep = expanded ? "  ·  " : "\n";
            Head(bagHead, bagTitle, any, "Ready to place" + sep + bag);
            emptyCard.gameObject.SetActive(empty);
            if (empty)
            {
                int k = Array.IndexOf(Groups, group); string kind = group == All ? "furniture" : group == "wall" ? "pictures and wall decor" : group == "kitchen_bath" ? "kitchen and bath pieces" : group == "misc" ? "little extras" : group == "garden" ? "planters" : GroupNames[k].ToLowerInvariant();
                emptyText.text = Garden ? "Nothing in your bag to set out. Planters and garden pieces are at the Department Store's Gardening section."
                    : anyHome ? (group == All ? "Everything you own is already out in your home. The Department Store has plenty more!" : "All your " + kind + " are out already. The Department Store has more!")
                    : "You don't own any " + kind + " yet. The Department Store has plenty to choose from!";
                Put(emptyCard, 560);
            }
            foreach (var t in order) if (!t.home) Put(t.face.rectTransform, W);
            Head(homeHead, homeTitle, anyHome, (Garden ? "In your garden" : "In your home") + sep + out_);
            foreach (var t in order) if (t.home) Put(t.face.rectTransform, W);
            items.sizeDelta = expanded ? new Vector2(width, y + H + 6) : new Vector2(x, H);
        }

        // ------------------------------------------------------------ colours, as they are
        void ColoursNow()
        {
            // undo may have made it anew; put away, or left in another room, there is nothing here to colour
            if (part == Furniture) { piece = pieceUid != null ? SidDecor.Find(pieceUid) : null; if (piece && (piece.home != home || !SidRoomView.Allows(home, piece.lpos))) piece = null; }
            int room = Here; bool outs = Out; Array.Clear(own, 0, own.Length); partsHere = outs ? SidHouseFront.PartsOf(home, own) : SidHomePaint.PartsIn(home, room, own);
            if (part >= 0 && (partsHere & (1 << part)) == 0) part = Looks;
            foreach (var c in parts)
            {
                bool on = c.part < 0 ? c.part == Looks || !outs : (partsHere & (1 << c.part)) != 0; c.go.SetActive(on); if (!on) continue;
                Tab(c.face, c.label, c.pic, c.part == part, c.part < 0);
                if (c.part >= 0) { var now = SidHomePaint.Get(home, c.part, room); c.pic.color = now == Color.white ? own[c.part] : now; }
            }
            LayChips(parts);
            bool looks = part == Looks, furn = part == Furniture, can = furn && piece && SidDye.Can(piece); var ownNow = furn ? can ? SidDye.Of(piece.item) : null : null;
            if (furn && (ownNow == null || ownNow.second.a <= 0)) which = 0;
            looksView.gameObject.SetActive(looks && !outs); outLooks.gameObject.SetActive(looks && outs); pieceHint.gameObject.SetActive(furn && !can); swatchView.gameObject.SetActive(!looks && (!furn || can)); mixer.gameObject.SetActive(!looks && (!furn || can));
            bool scopeHas = !outs && room >= 0 && home.layout.rooms.Count > 1;
            partTitle.text = looks ? "Ready-made looks" : furn ? piece ? piece.Item.name : "Furniture" : SidHomePaint.Names[part];
            partNote.text = looks ? "One click colours the whole " + (outs ? "outside." : Room < 0 && scopeHas ? "house." : "room.") + " Undo takes it back." : furn && !can ? "" : "Click the colour you like. Undo takes it back.";
            pieceNote.text = piece ? "The " + SidDecorPlacement.Lower(piece.Item.name) + " only comes in its own colours. Click another piece to colour it." : "Click any piece of furniture in the room to see its colours. You can move, turn and put things away here too.";
            bool two = furn && ownNow != null && ownNow.second.a > 0; scope.gameObject.SetActive(furn ? two : scopeHas);
            scopeRoomText.text = furn ? "Main colour" : "This room"; scopeHouseText.text = furn ? "Second colour" : "Whole house"; bool right = furn ? which == 1 : wholeHouse;
            Tab(scopeRoom, scopeRoomText, null, !right); Tab(scopeHouse, scopeHouseText, null, right); if (right) scopeRoom.color = SidDecorKit.White; else scopeHouse.color = SidDecorKit.White;
            if (looks || furn && !can) return;
            var pal = furn ? SidHomePaint.Paints : SidHomePaint.PaletteFor(part); var cur = furn ? SidDye.Get(piece.placed.variant, which) : SidHomePaint.Get(home, part, room); var mine = furn ? which == 0 ? ownNow.main : ownNow.second : own[part];
            const float D = 52, G = 7, X = 66;
            for (int i = 0; i < swatches.Count; i++)
            {
                var sw = swatches[i]; bool on = i < pal.Length; sw.go.SetActive(on); if (!on) continue;
                sw.c = pal[i]; sw.dot.color = i == 0 ? mine : pal[i]; bool chosen = Same(cur, pal[i]); sw.ring.enabled = chosen;
                var r = (RectTransform)sw.go.transform;
                if (i == 0) r.At(new Vector2(0, 0.5f), new Vector2(15, 10), new Vector2(70, 70));
                else { int col = (i - 1) / 3, row = (i - 1) % 3; r.At(new Vector2(0, 0.5f), new Vector2(122 + col * X, (1 - row) * (D + G)), new Vector2(D, D)); }
                r.pivot = new Vector2(0.5f, 0.5f); r.anchoredPosition += new Vector2(r.sizeDelta.x / 2, 0);
            }
            if (!mixing && (partShown != part || pieceUid != partPiece || whichShown != which || !Same(cur, curShown))) Mixer(cur, mine);
            partShown = part; curShown = cur; partPiece = pieceUid; whichShown = which;
        }
        Color curShown; int partShown = -9, whichShown; string partPiece;

        // ------------------------------------------------------------ rooms, stars
        /// <summary>A button per room at the top, in a house shown room by room: decorate another room without leaving (what is in
        /// hand comes along).</summary>
        void Rooms()
        {
            var view = !Garden && !SidTutorial.Active ? SidRoomView.Of(home) : null; int n = view ? home.layout.rooms.Count : 0, inside = n; if (n > 0 && decor.HasOutside) n++; if (n < 2) n = inside = 0;       // (the last one is the outside of the house)
            while (roomTabs.Count < n)
            {
                int k = roomTabs.Count; SidDecorKit.Hit(roomBar, "Room " + k, () => { if (roomTabs[k].icon.enabled) decor.GoOutside(); else decor.GoToRoom(k); }, SidDecorKit.Page, out var face, 1.03f);
                var t = SidDecorKit.Text(face.transform, "", 17, false, SidDecorKit.Body, TextAnchor.MiddleCenter); t.rectTransform.Fill(4); var ic = SidUI.Icon(face.transform, SidDecorKit.Px("home"), SidDecorKit.Body, 24); ((RectTransform)ic.transform).At(new Vector2(0, 0.5f), new Vector2(14, 0), new Vector2(24, 24)); roomTabs.Add(new RoomTab { go = face.gameObject, face = face, label = t, icon = ic });
            }
            roomBar.gameObject.SetActive(n > 0);
            float wide = Mathf.Max(500, root.rect.width - 440 - 390), total = 0; var ws = new float[n];
            for (int i = 0; i < n; i++) { bool o = i == inside; string name = o ? "Outside" : SidHomeRooms.Name(home, i); roomTabs[i].label.text = name; roomTabs[i].icon.enabled = o; roomTabs[i].label.rectTransform.Place(Vector2.zero, Vector2.one, new Vector2(o ? 38 : 4, 4), new Vector2(-4, -4)); total += ws[i] = name.Length * 10 + (o ? 64 : 38); }
            // one row, or two when the house has many rooms
            int rows = total + 12 > wide ? 2 : 1; float x = 6, y = -6, most = 0; int at = 0; float half = total / rows;
            for (int i = 0; i < roomTabs.Count; i++)
            {
                var t = roomTabs[i]; t.go.SetActive(i < n); if (i >= n) continue;
                if (rows == 2 && at == 0 && x + ws[i] / 2 > half + 6) { most = x; x = 6; y -= 46; at = 1; }
                t.face.rectTransform.At(new Vector2(0, 1), new Vector2(x + 2, y), new Vector2(ws[i] - 4, 42)); t.face.rectTransform.pivot = new Vector2(0.5f, 0.5f); t.face.rectTransform.anchoredPosition += new Vector2(ws[i] / 2 - 2, -21); x += ws[i];
                Tab(t.face, t.label, t.icon, i == inside ? Out : !Out && view.Current == i);
            }
            most = Mathf.Max(most, x);
            roomBar.anchorMin = roomBar.anchorMax = new Vector2(0.5f, 1); roomBar.sizeDelta = new Vector2(most + 6, 12 + rows * 46 - 4); roomBar.anchoredPosition = new Vector2((440 - 390) / 2f, -24);
            // messages show under the room buttons, not over them (Summer's tour keeps its own place for them)
            if (!SidTutorial.Active) SidHUD.I?.SetToastOffset(n > 0 ? 34 + rows * 46 : Garden ? 80 : 40);
        }

        /// <summary>A tile's small print: where the piece goes.</summary>
        internal static string WhereItGoes(SidItem it)
        {
            if (it.hangs) return "Ceiling";
            switch (it.mount)
            {
                case "wall": return "Wall";
                case "rug": return "Under furniture";
                case "surface": return "On a table or shelf";
                case "any": return "Floor or table";
                default: return SidDecorPlacement.Holds(it) ? "Floor, holds things" : "Floor";
            }
        }

        void Cozy()
        {
            growButton.gameObject.SetActive(false); shrinkButton.gameObject.SetActive(false); cozyCoins.gameObject.SetActive(false); cozyNote.rectTransform.sizeDelta = new Vector2(188, 19);
            var bar = cozyFill.rectTransform; void Bar(float v) { bar.anchorMax = new Vector2(Mathf.Clamp01(Mathf.Max(0.03f, v)), 1); }
            if (home.garden)
            {
                // the garden at a glance: its size (the bar fills as it grows), what's laid out and growing, and growing it
                var g = SidHomeGarden.ByContext(home) ?? SidHomeGarden.Current; int level = g != null ? g.data.level : 0; var lv = SidGardenRules.At(level);
                for (int i = 0; i < 5; i++) { stars[i].sprite = SidDecorKit.Art("icon-tree-pine"); stars[i].enabled = i <= SidGardenRules.MaxLevel; stars[i].color = i <= level ? SidDecorKit.Green : SidDecorKit.BorderLight; }
                Bar((level + 1) / (float)(SidGardenRules.MaxLevel + 1));
                int planters = g != null ? g.Planters : 0, growing = g != null ? g.Growing : 0;
                cozyNote.text = lv.name + "  ·  " + (planters == 0 ? "no planters yet" : growing + " of " + planters + " growing");
                if (g != null && g.own)
                {
                    // smaller (free), bigger (free up to the largest size bought, else its price)
                    growButton.gameObject.SetActive(true); shrinkButton.gameObject.SetActive(true); shrinkButton.interactable = level > 0;
                    bool more = level < SidGardenRules.MaxLevel; int price = more ? SidGardenRules.ResizePrice(g.data, level + 1) : -1;
                    growButton.interactable = more && SidSave.State.coins >= Mathf.Max(0, price);
                    if (growText) growText.text = !more ? "Largest size" : price > 0 ? "Bigger  ·  " + price.ToString("N0") + " coins" : "Bigger  ·  free";
                }
                return;
            }
            int gain = SidHome.CozyGain(home), have = SidHome.StarsFor(gain), max = SidHome.Stars.Length;
            for (int i = 0; i < 5; i++) { stars[i].sprite = SidDecorKit.Px("star"); stars[i].enabled = i < max; stars[i].color = i < have ? SidDecorKit.YellowDeep : SidDecorKit.BorderLight; }
            float prev = have > 0 ? SidHome.Stars[have - 1] : 0, next = have < max ? SidHome.Stars[have] : prev;
            Bar(have >= max ? 1 : (gain - prev) / Mathf.Max(1, next - prev));
            cozyNote.text = have >= max ? "As cozy as can be!" : Mathf.CeilToInt(next - gain) + " cozy to the next star";
            int pays = SidHome.NextStarCoins(home); if (pays <= 0) return;
            cozyCoins.gameObject.SetActive(true); cozyCoins.text = "+" + pays.ToString("N0", System.Globalization.CultureInfo.InvariantCulture);
            cozyNote.rectTransform.sizeDelta = new Vector2(108, 19); cozyNote.text = Mathf.CeilToInt(next - gain) + " cozy to go";
        }

        // ------------------------------------------------------------ what you're doing
        /// <summary>browse, chosen, drag, or how the piece in hand goes: floor, rug, wall, surface, any, hang.</summary>
        public void SetState(string st)
        {
            if (st == state) return;
            state = st; bool holding = st != "browse" && st != "chosen", drag = st == "drag";
            if (holding) { learned = true; bubble.gameObject.SetActive(false); if (expanded) Expand(false); }
            holdText.text = drag ? "Let go where it should stand. Drop it here in the tray to put it away." : st == "wall" ? "Click a wall to hang it" : st == "hang" ? "Click where it should hang" : st == "surface" ? "Click a glowing table or shelf to stand it on" : st == "rug" ? "Click where the rug should lie" : st == "any" ? "Click the floor or a glowing top to stand it there" : "Click a spot to set it down";
            holdBar.gameObject.SetActive(holding); holdL.gameObject.SetActive(st != "wall"); holdR.gameObject.SetActive(st != "wall");             // (a picture faces out of its wall)
            Advice();
        }
        void Advice()
        {
            bool on = !SidTutorial.Active && !expanded && (state == "browse" || state == null) && (colours ? !learnedColour : !learned) && home != null;
            if (Garden && (home.items == null || home.items.Count == 0)) on = false;          // (nothing to click yet)
            hint.gameObject.SetActive(on);
            if (on) hintText.text = Out ? "Click the walls, the roof, the trim or the front door to colour them" : colours ? "Click a wall, curtain, floor or piece to colour it. Moving things works here too" : Garden ? "Click a piece in the garden to turn or move it, or drag it to a new spot" : "Click a piece in the room to turn, move or colour it, or drag it to a new spot";
        }
        bool learnedColour;

        /// <summary>Sparkles at a spot of the screen, the cozy points it brought, and what a new star paid (paid at once, or online
        /// with Done, when the home is saved).</summary>
        internal void Cheer(Vector3 at, int cozyBefore, int paid)
        {
            int gain = SidHome.CozyGain(home), cozy = gain - cozyBefore, had = SidHome.StarsFor(cozyBefore), have = SidHome.StarsFor(gain); bool star = have > had;
            if (colours) learnedColour = true;
            fx.transform.SetAsLastSibling(); fx.Burst(at, star ? 40 : 12, star ? 520 : 260, star);
            if (cozy > 0) fx.Say(at + Vector3.up * 100 * SidUI.Root.scaleFactor, "+" + cozy + " cozy");
            if (star) foreach (var s in stars) if (s.enabled) fx.Burst(RectTransformUtility.WorldToScreenPoint(null, s.transform.position), 4, 160, true);
            if (!star) return;
            int due = 0; if (paid == 0) for (int k = Mathf.Max(had, SidHome.PaidStars(home)) + 1; k <= have; k++) due += SidEconomy.CozyStar * k;
            if (paid + due > 0) fx.Say(RectTransformUtility.WorldToScreenPoint(null, header.TransformPoint(new Vector3(header.rect.center.x, header.rect.yMin))) + Vector2.down * 50 * SidUI.Root.scaleFactor, "New star!  +" + (paid + due).ToString("N0", System.Globalization.CultureInfo.InvariantCulture) + " coins" + (due > 0 ? " with Done" : ""), 3);
        }

        // ------------------------------------------------------------ labels that follow the piece
        /// <summary>Per frame: the reason a pose doesn't work (null hides it) near the piece, and the name of the piece or part under
        /// the cursor, or what the piece in hand lines up with; the chosen piece's buttons stay beside it.</summary>
        public void Follow(Camera cam, bool holding, Vector3 heldTop, string why, bool hovering, Vector3 hoverTop, string hoverLine)
        {
            Place(reason, reasonText, cam, holding && why != null, heldTop, why);
            Place(hoverTag, hoverText, cam, hovering, hoverTop, hoverLine);
            if (bubbled) Track(cam);
            Purse();
        }

        /// <summary>The purse's words, when the coins change (a purchase, a refund).</summary>
        void Purse()
        {
            var s = SidSave.State; if (!coinsText || s == null || s.coins == coinsShown) return;
            coinsShown = s.coins; coinsText.text = s.coins.ToString("N0", System.Globalization.CultureInfo.InvariantCulture) + " coins";
        }
        void Place(RectTransform r, Text t, Camera cam, bool show, Vector3 world, string text)
        {
            show &= text != null && cam;
            if (show)
            {
                var sp = cam.WorldToScreenPoint(world); show = sp.z > 0;
                if (show)
                {
                    if (t.text != text) { t.text = text; t.resizeTextForBestFit = false; r.sizeDelta = new Vector2(Mathf.Clamp(t.preferredWidth + 36, 90, 700), 46); t.resizeTextForBestFit = true; }
                    RectTransformUtility.ScreenPointToLocalPointInRectangle(root, sp, null, out var lp);
                    // keep it on screen and clear of the drawer
                    var half = root.rect.size * 0.5f; float w = r.sizeDelta.x / 2 + 20;
                    lp.x = Mathf.Clamp(lp.x, -half.x + w, half.x - w); lp.y = Mathf.Clamp(lp.y, -half.y + DrawerTop + (holding(r) ? 100 : 16), half.y - HeaderBottom - 50);
                    r.anchoredPosition = lp;
                }
            }
            if (r.gameObject.activeSelf != show) r.gameObject.SetActive(show);
            bool holding(RectTransform q) => holdBar.gameObject.activeSelf;
        }

        /// <summary>A little nudge on the reason label when a click was refused.</summary>
        public System.Collections.IEnumerator Nudge()
        {
            var r = reason;
            for (float t = 0; t < 0.35f && r; t += Time.unscaledDeltaTime)
            {
                float a = Mathf.Exp(-t * 10) * Mathf.Sin(t * 60) * 0.08f; r.localScale = new Vector3(1 + a, 1 + a, 1);
                yield return null;
            }
            if (r) r.localScale = Vector3.one;
        }
    }
}
