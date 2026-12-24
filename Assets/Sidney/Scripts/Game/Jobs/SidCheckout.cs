using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace SidneyHarbor.Game
{
    /// <summary>Pictures of the checkout (Resources/Checkout, made by Tools/art_scripts/art/make_checkout.py) and the store's
    /// item previews (Resources/DepartmentStore/Previews) as UI sprites.</summary>
    public static class SidCheckoutArt
    {
        static readonly Dictionary<string, Sprite> cache = new Dictionary<string, Sprite>();
        public static Sprite Get(string name)
        {
            string path = "Checkout/" + name;
            if (cache.TryGetValue(path, out var s) && s) return s;
            s = Resources.Load<Sprite>(path);
            if (!s) { var t = Resources.Load<Texture2D>(path); if (t) s = Sprite.Create(t, new Rect(0, 0, t.width, t.height), new Vector2(0.5f, 0.5f), 100); }
            if (!s && name == "hand") s = SidCoffeeArt.Get("hand");
            if (!s) { Debug.LogWarning("Checkout art missing: " + path); s = SidArcadeArt.Blank; }
            return cache[path] = s;
        }

        /// <summary>A department store item's preview picture (384 x 384, the item in its lower middle), or null.</summary>
        public static Sprite Preview(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            string key = "preview:" + id;
            if (cache.TryGetValue(key, out var s) && s) return s;
            var t = SidDeptItems.Preview(id);
            s = t ? Sprite.Create(t, new Rect(0, 0, t.width, t.height), new Vector2(0.5f, 0.5f), 100) : null;
            if (s) cache[key] = s;
            return s;
        }
    }

    /// <summary>The cashier's screen at the Department Store's checkout: the store's cashier job (SidJobCashier, venue
    /// "dept") opens it instead of the plain E-to-scan register.  The customer shows in the frame on the right; their
    /// things roll in on the conveyor belt and each is swiped over the scanner (it rings up on the till and the receipt),
    /// then handled its own way:
    /// <list type="bullet">
    /// <item><b>Everyday things</b> (soap, tea towels, a Dutch oven...) drop straight into the store bag.</item>
    /// <item><b>Fragile things</b> (lamps, dish sets, jars) stop on the tissue paper: a tap wraps them, then they go in the bag.</item>
    /// <item><b>Furniture</b> comes as an order card: a tap on the stamp marks it for home delivery and it goes in the delivery box.</item>
    /// </list>
    /// Then the customer pays: by card (a tap on the card reader, they tap their card) or cash (their note goes into the
    /// till, then the change is counted out of the drawer into the dish: the till says how much; too much is refused).  A
    /// player's own purchase is paid already.  Last, the bag (the receipt drops into it; or just the receipt when
    /// everything is delivered) is dragged to the customer.  The receipt card on the left lists every item and step and
    /// lights the next; the hint line says it in words; idling makes the next thing glow, wiggle, then a hand shows the
    /// move, and Morgan (the head cashier) explains each new kind of step the first time.  Stars, tips and patience work as
    /// at the coffee bar (<see cref="SidCoffeeBar"/>).  Exit asks: keep going, take a break or end the shift.</summary>
    public sealed class SidCheckout : SidMini
    {
        public const float SW = 1920, SH = 1080, W = 1840, H = 850;
        const float StageX = 40, StageY = 208;
        public const string CoachName = "Morgan";

        // ================================================================== what the store sells at the checkout
        public enum Kind { Plain, Fragile, Big }

        public sealed class Goods
        {
            public string id, name, label, art, section; public int price; public Kind kind; public bool drawn;
            public Sprite Picture => drawn ? SidCheckoutArt.Get(art) : SidCheckoutArt.Preview(id);
        }

        // the store's own little things, drawn for the checkout (no shelf model): key, name, short label, section, price
        static readonly (string key, string name, string label, string section, int price)[] Drawn =
        {
            ("soap", "Dish soap", "Dish soap", "cleaning", 40), ("towels", "Tea towels", "Tea towels", "cleaning", 50),
            ("brush", "Scrub brush", "Scrub brush", "cleaning", 30), ("bulbs", "Light bulbs", "Light bulbs", "appliances", 60),
            ("soil", "Potting soil", "Potting soil", "gardening", 80), ("mister", "Plant mister", "Plant mister", "gardening", 50),
            ("seeds", "Seed packets", "Seed packets", "gardening", 20), ("honey", "Jar of honey", "Honey", "grocery", 60),
            ("tea", "Box of tea", "Box of tea", "grocery", 40), ("biscuits", "Biscuit tin", "Biscuit tin", "grocery", 50),
        };
        // store items light enough to carry home in the bag; fragile ones are wrapped first.  Everything else is furniture.
        static readonly HashSet<string> SmallIds = new HashSet<string>
        {
            "dept_kit_dutch_oven", "dept_kit_knife_block", "dept_sew_steam_iron", "dept_sew_yarn_basket", "dept_sew_thread_rack",
            "dept_sew_embroidery_hoops", "dept_sew_floral_cross_stitch",
        };
        static readonly HashSet<string> FragileIds = new HashSet<string>
        {
            "dept_kit_striped_dish_set", "dept_kit_pantry_jars", "dept_kit_fruit_bowl", "dept_sew_led_desk_lamp", "dept_sew_pink_arch_lamp",
            "dept_bed_ornate_table_lamp", "dept_liv_lantern_table_lamp", "dept_bed_diffuser_trio", "dept_kit_cozy_lamp_corner",
        };

        static List<Goods> all;
        /// <summary>Everything a checkout customer can buy: the drawn things, then the store's items (small, fragile, furniture).</summary>
        public static IReadOnlyList<Goods> Catalog
        {
            get
            {
                if (all != null) return all;
                all = new List<Goods>();
                foreach (var d in Drawn) all.Add(new Goods { id = "goods_" + d.key, name = d.name, label = d.label, art = "goods_" + d.key, section = d.section, price = d.price, kind = Kind.Plain, drawn = true });
                foreach (var it in SidDeptItems.All)
                {
                    if (it == null || string.IsNullOrEmpty(it.id)) continue;
                    var kind = FragileIds.Contains(it.id) ? Kind.Fragile : SmallIds.Contains(it.id) ? Kind.Plain : Kind.Big;
                    all.Add(new Goods { id = it.id, name = it.name, label = Short(it.name), section = it.section, kind = kind, price = PriceOf(it.id, kind) });
                }
                return all;
            }
        }

        /// <summary>A short name for the receipt: "Gold Floor Lamp with Pleated Shade" is "Gold Floor Lamp".</summary>
        static string Short(string name)
        {
            if (string.IsNullOrEmpty(name)) return "Item";
            foreach (var cut in new[] { " with ", " on ", " & ", " in " })
            {
                int i = name.IndexOf(cut, StringComparison.Ordinal);
                if (i > 6) name = name.Substring(0, i);
            }
            return name;
        }

        /// <summary>The store's price (set by the Harbour Office), or a fair one for the checkout while it has none.</summary>
        static int PriceOf(string id, Kind kind)
        {
            var c = SidDeptCatalog.Item(id);
            if (c != null && c.HasPrice) return c.price.Value;
            int h = 0; foreach (char ch in id) h = h * 31 + ch; h &= 0x7fffffff;
            return 10 * (kind == Kind.Big ? 60 + (h % 37) * 5 : kind == Kind.Fragile ? 14 + h % 17 : 12 + h % 15);
        }

        public static Goods FindGoods(string name)
        {
            if (string.IsNullOrEmpty(name)) return null;
            foreach (var g in Catalog)
                if (string.Equals(g.name, name, StringComparison.OrdinalIgnoreCase) || string.Equals(g.id, name, StringComparison.OrdinalIgnoreCase) || string.Equals(g.label, name, StringComparison.OrdinalIgnoreCase)) return g;
            return null;
        }

        /// <summary>A townsperson's basket (one to four things: mostly everyday ones, sometimes something fragile, now and
        /// then a piece of furniture), the same on every machine for the same random numbers.</summary>
        public static List<(string name, int price)> Basket(System.Random rng)
        {
            var cat = Catalog;
            var drawn = cat.Where(g => g.drawn).ToList();
            var small = cat.Where(g => !g.drawn && g.kind == Kind.Plain).ToList();
            var fragile = cat.Where(g => g.kind == Kind.Fragile).ToList();
            var big = cat.Where(g => g.kind == Kind.Big).ToList();
            int n = 1 + rng.Next(3) + (rng.NextDouble() < 0.25 ? 1 : 0);
            var list = new List<(string, int)>(); bool hasBig = false;
            for (int i = 0; i < n; i++)
            {
                for (int tries = 0; tries < 4; tries++)
                {
                    double r = rng.NextDouble();
                    var pool = r < 0.5 || (r >= 0.85 && hasBig) ? drawn : r < 0.63 ? small : r < 0.85 ? fragile : big;
                    if (pool.Count == 0) pool = drawn;
                    var g = pool[rng.Next(pool.Count)];
                    if (list.Any(x => x.Item1 == g.name)) continue;
                    if (g.kind == Kind.Big) hasBig = true;
                    list.Add((g.name, g.price));
                    break;
                }
            }
            if (list.Count == 0) list.Add((drawn[0].name, drawn[0].price));
            return list;
        }

        /// <summary>One customer at the checkout (SidJobCashier.DeptTake).</summary>
        public sealed class Ticket
        {
            public string who, face; public bool player, prepaid, cash; public int note; public uint serial;
            public readonly List<(Goods goods, int price)> items = new List<(Goods, int)>();
            public int Total => items.Sum(i => i.price);
        }

        public static readonly int[] Notes = { 50, 100, 200, 500, 1000 };   // Economy Consistency: ten times the old money, like the prices
        /// <summary>How a customer pays: card, or cash for a small total (the smallest note that covers it, often one up).</summary>
        public static void ChoosePayment(Ticket t, System.Random rng)
        {
            t.cash = false; t.note = 0;
            if (t.prepaid || t.Total <= 0) return;
            t.cash = t.Total <= 400 && rng.NextDouble() < 0.55;
            if (!t.cash) return;
            int i = Array.FindIndex(Notes, v => v >= t.Total);
            if (i < 0) { t.cash = false; return; }
            if (Notes[i] == t.Total && i + 1 < Notes.Length && rng.NextDouble() < 0.7) i++;
            t.note = Notes[i];
        }

        // ================================================================== how happy the customer is
        public static int TipFor(int stars) => SidCoffeeBar.TipFor(stars);
        public static float PatienceFor(int actions) => 20 + 8 * actions;

        // ================================================================== state
        public static SidCheckout Current => Active as SidCheckout;
        public static bool IsOpen => Current;

        public enum Act { Wait, Scan, Wrap, Stamp, Card, Note, Change, Hand }
        enum State { Belt, Moving, Wrap, Stamp, Done }

        sealed class Thing
        {
            public string name; public RectTransform rt; public Image img; public Vector2 home, pos, size; public float rot;
            public Rect hit;                    // relative to the centre
            public Image glow;
            public bool Contains(Vector2 p) => hit.Contains(p - pos);
            public void Sync() { if (!rt) return; rt.anchoredPosition = new Vector2(pos.x, -pos.y); rt.localRotation = Quaternion.Euler(0, 0, -rot); }
        }

        sealed class Line
        {
            public Goods g; public int price; public Thing thing; public State state; public bool scanned;
            public Image art, mark;
            public Image dot, check, row; public Text num, name, priceT;
        }

        RectTransform screen, stage, scene, clip;
        ArcPointer input;
        Text hintT, stepT, servedT, coinsT;
        Image stepDot, meterFill;
        ArcToast toast;
        GameObject modal; string modalKind;
        Ticket ticket;
        readonly List<Line> lines = new List<Line>();
        bool busy, dragging, pressed, serving, paid, noteIn, handed;
        int given, due;
        Thing grabbed; Line grabbedLine; Vector2 grabOffset, pressAt; float pressTime;
        float idle, wiggleClock, waitPoll, handClock;
        float waited, patience; int lostTime, lastStars, lastTip, lastPay;
        int perfectRun;
        bool learning;
        int Stars => Mathf.Clamp(3 - lostTime, 1, 3);

        Thing scanner, tissue, stamp, reader, note, bag, receipt, crate, dish;
        readonly Thing[] cash = new Thing[5];
        static readonly int[] TillValues = { 10, 20, 50, 100, 200 };
        /// <summary>The till's two smallest values are coins, the rest notes.</summary>
        static bool IsCoin(int v) => v <= 20;
        RectTransform drawerRt, beltStripes, customerRt, bubbleRt, waitNote, coachRt, ticketRt, handRt, nameRt, queueRt, moodRt, changeRt;
        RectTransform bagBack, bagFront, crateBack, crateFront, laser;
        Text bubbleT, nameT, queueT, coachT, waitT, moodT, screenTop, screenBig, readerT, changeT, noteT;
        Image readerScreen, cardImg;
        readonly Image[] moodStars = new Image[3];
        Image portrait;
        readonly List<GameObject> dishCoins = new List<GameObject>();
        Image payDot, payCheck, payRow, handDot, handCheck, handRow; Text payNum, payLabel, handNum, handLabel, totalT;
        float beltOffset, beltRun;

        // the counter's fixed spots (stage px, centres)
        static readonly Vector2 ScanAt = new Vector2(1110, 612), ScannerAt = new Vector2(1110, 641), RegisterAt = new Vector2(1110, 435),
            PrinterAt = new Vector2(1110, 482), WrapAt = new Vector2(1285, 712), TissueAt = new Vector2(1285, 745),
            BagAt = new Vector2(1420, 615), CardAt = new Vector2(1700, 590), CrateAt = new Vector2(1700, 715),
            StampAt = new Vector2(1530, 700), PadAt = new Vector2(1530, 765), ReaderAt = new Vector2(1545, 452),
            DishAt = new Vector2(1748, 474), Handover = new Vector2(1652, 430),
            CustomerAt = new Vector2(1505, 40), PortraitAt = new Vector2(1655, 262);
        const float BeltX = 370, BeltY = 590, BeltW = 640, BeltH = 110, ItemY = 598;
        static readonly float[] Slots = { 460, 610, 760, 910 };
        const float DrawerX = 380, DrawerOpenY = 680, DrawerW = 700, DrawerH = 170;
        static Vector2 TillAt => new Vector2(DrawerX + DrawerW / 2, DrawerOpenY + 70);
        static Vector2 TillSlot(int i) => new Vector2(77 + i * 136, 67);                   // drawer-local (from the drawer's top-left)

        // ================================================================== opening
        public static SidCheckout Open()
        {
            if (Current) return Current;
            if (Active || !SidGame.I) return null;
            var b = new GameObject("Checkout").AddComponent<SidCheckout>();
            b.Show();
            return b;
        }

        void Show()
        {
            SidGame.I.SetMode(SidGame.GameMode.Minigame);
            Active = this;
            var bg = SidUI.Panel(SidUI.RootRT, SidUI.Hex("#2B2622"), null, "Checkout screen");
            bg.sprite = null; bg.raycastTarget = true;
            root = ((RectTransform)bg.transform).Fill();
            root.SetAsLastSibling();
            screen = ArcFit.Make(root, new Vector2(SW, SH), "Screen", 2.2f);
            ArcUI.Img(screen, ChoreArt.Gradient(SidUI.Hex("#F1ECDD"), SidUI.Hex("#E0D6C0")), Color.white, 0, 0, SW, SH, false).name = "Wall";
            BuildFrame();
            BuildStage();
            SidGame.EscapeHandlers.Add(OnEscape);
            SidAudio.Play("ui_open", 0.6f, true);
            running = true;
            Waiting();
            var s = SidSave.State;
            if (s != null && !s.Flag("checkout_intro")) ShowGuideCard(true);
        }

        // ================================================================== the frame: top bar and hint line
        void BuildFrame()
        {
            var bar = ArcUI.Panel(screen, ArcUI.A(SidUI.Hex("#FFF9EE"), 0.96f), 0, 0, SW, 104, null, "Top bar"); bar.sprite = null;
            ArcUI.Panel(screen, SidUI.Hex("#C46A3E"), 0, 100, SW, 6, null, "Trim").sprite = null;
            var how = ArcUI.Btn(screen, "How to", () => ShowGuideCard(false), ArcUI.Look.Cream, 30, 16, 230, 72, 27, "menu");
            how.name = "Button How to";
            var bagIcon = ArcUI.Img(screen, SidCheckoutArt.Get("bag_front"), Color.white, 300, 18, 64, 72, true); bagIcon.name = "Logo";
            ArcUI.Fit(ArcUI.Txt(screen, "Department Store · Checkout", 46, ArcUI.Display, ArcUI.Ink, TextAnchor.MiddleLeft, 382, 12, SW - 720 - 382, 80, "Title"), 26);
            servedT = ArcUI.Chip(screen, "check", "", SW - 690, 24, 190, 56, ArcUI.Good);
            coinsT = ArcUI.Chip(screen, "coin", "", SW - 486, 24, 210, 56, ArcUI.GoldDark);
            var exit = ArcUI.Btn(screen, "Exit", AskLeave, ArcUI.Look.Coral, SW - 250, 16, 220, 72, 27, "cross");
            exit.name = "Button Exit";
            RefreshChips();

            var status = ArcUI.Panel(screen, ArcUI.Card, 40, 118, SW - 80, 74, SidUI.RoundLg, "Status");
            var o = status.gameObject.AddComponent<Outline>(); o.effectColor = ArcUI.Line; o.effectDistance = new Vector2(2, -2);
            stepDot = ArcUI.Panel(status.transform, SidUI.Hex("#C46A3E"), 14, 9, 56, 56, SidUI.Circle, "Step");
            stepT = ArcUI.Txt(stepDot.transform, "", 28, ArcUI.Display, Color.white, TextAnchor.MiddleCenter, 0, 0, 56, 56);
            hintT = ArcUI.Fit(ArcUI.Txt(status.transform, "", 29, ArcUI.Bold, ArcUI.Ink, TextAnchor.MiddleLeft, 88, 0, SW - 80 - 88 - 380, 74, "Hint"), 16);
            meterFill = ArcUI.Bar(status.transform, SW - 80 - 330, 26, 300, 22, SidUI.Hex("#C46A3E"), 0, SidUI.Hex("#EFE3D0"));
        }

        void RefreshChips()
        {
            if (servedT) servedT.text = SidJobs.ShiftTasks + " served";
            if (coinsT) coinsT.text = "+" + SidJobs.ShiftEarned + " coins";
        }

        void SetHint(string text, bool pulse = false)
        {
            if (!hintT) return;
            hintT.text = text ?? "";
            if (pulse) Bump(hintT);
        }

        // ================================================================== the counter
        void BuildStage()
        {
            stage = ArcUI.Box(screen, "Stage", StageX, StageY, W, H);
            ArcUI.Panel(stage, new Color(0, 0, 0, 0.22f), -12, -6, W + 24, H + 26, SidUI.Soft, "Shadow");
            ArcUI.Panel(stage, SidUI.Hex("#FFF7E8"), -8, -8, W + 16, H + 16, SidUI.RoundLg, "Rim");
            var c = ArcUI.Panel(stage, SidUI.Hex("#F1EFE2"), 0, 0, W, H, SidUI.RoundLg, "Scene");
            c.raycastTarget = true;
            c.gameObject.AddComponent<Mask>().showMaskGraphic = true;
            clip = (RectTransform)c.transform;
            scene = ArcUI.Box(clip, "Content", 0, 0, W, H);
            ArcUI.Img(scene, SidCheckoutArt.Get("backdrop"), Color.white, 0, 0, W, H, false).name = "Backdrop";
            input = ArcPointer.On(c);
            input.down = uv => OnDown(Vector2.Scale(uv, new Vector2(W, H)));
            toast = new ArcToast(stage, 60);

            BuildCustomer();
            // the belt and its moving slats
            ArcUI.Img(scene, SidCheckoutArt.Get("belt"), Color.white, BeltX, BeltY, BeltW, BeltH, false).name = "Belt";
            var slats = ArcUI.Panel(scene, new Color(1, 1, 1, 0), BeltX + 16, BeltY + 18, BeltW - 32, 68, null, "Slats"); slats.sprite = null;
            slats.gameObject.AddComponent<RectMask2D>();
            beltStripes = ArcUI.Box(slats.transform, "Stripes", 0, 0, BeltW + 80, 68);
            for (int i = 0; i < 17; i++) ArcUI.Panel(beltStripes, new Color(1, 1, 1, 0.07f), i * 40, 0, 6, 68, null, "Slat").sprite = null;
            // the till and the scanner
            ArcUI.Img(scene, SidCheckoutArt.Get("register"), Color.white, RegisterAt.x - 115, RegisterAt.y - 135, 230, 270, false).name = "Register";
            screenTop = ArcUI.Fit(ArcUI.Txt(scene, "", 20, ArcUI.Heavy, SidUI.Hex("#9FE3C9"), TextAnchor.MiddleCenter, RegisterAt.x - 95, RegisterAt.y - 116, 190, 34, "Screen top"), 12);
            screenBig = ArcUI.Fit(ArcUI.Txt(scene, "", 44, ArcUI.Display, SidUI.Hex("#DDF7EC"), TextAnchor.MiddleCenter, RegisterAt.x - 95, RegisterAt.y - 84, 190, 64, "Screen big"), 20);
            scanner = Make("Scanner", "scanner", ScannerAt.x, ScannerAt.y, 170, 80, Rect.MinMaxRect(-80, -38, 80, 38));
            laser = ArcUI.Panel(scene, SidUI.Hex("#FF5A4E"), 0, 0, 140, 4, SidUI.Pill, "Laser").rectTransform.CC(ScannerAt.x, ScannerAt.y, 140, 4);
            SetLaser(0.35f);
            // wrapping, the bag, the stamp, the delivery box
            tissue = Make("Tissue paper", "tissue", TissueAt.x, TissueAt.y, 180, 100, Rect.MinMaxRect(-88, -48, 88, 48));
            bagBack = ArcUI.Img(scene, SidCheckoutArt.Get("bag_back"), Color.white, 0, 0, 160, 180, false).rectTransform.CC(BagAt.x, BagAt.y, 160, 180);
            bagBack.name = "Bag back";
            bagFront = ArcUI.Img(scene, SidCheckoutArt.Get("bag_front"), Color.white, 0, 0, 160, 180, false).rectTransform.CC(BagAt.x, BagAt.y, 160, 180);
            bagFront.name = "Bag front";
            // the bag as a thing (for the hand-over): its pictures move with it
            var bg = ArcUI.Box(scene, "Bag", 0, 0, 160, 180).CC(BagAt.x, BagAt.y, 160, 180);
            bg.pivot = new Vector2(0.5f, 0.5f);
            bag = new Thing { name = "Bag", rt = bg, size = new Vector2(160, 180), hit = Rect.MinMaxRect(-72, -60, 72, 86), home = BagAt, pos = BagAt };
            bag.glow = Glow(bg, 200); bag.glow.transform.SetAsFirstSibling();
            bagBack.SetParent(bg, true); bagFront.SetParent(bg, true);
            crateBack = ArcUI.Img(scene, SidCheckoutArt.Get("crate"), Color.white, 0, 0, 220, 130, false).rectTransform.CC(CrateAt.x, CrateAt.y, 220, 130);
            crateFront = ArcUI.Img(scene, SidCheckoutArt.Get("crate_front"), Color.white, 0, 0, 220, 130, false).rectTransform.CC(CrateAt.x, CrateAt.y, 220, 130);
            crateBack.name = "Crate"; crateFront.name = "Crate front";
            ArcUI.Fit(ArcUI.Txt(crateFront, "HOME DELIVERY", 18, ArcUI.Heavy, SidUI.Hex("#9E4F2C"), TextAnchor.MiddleCenter, 46, 66, 128, 42, "Label"), 10);
            crate = new Thing { name = "Delivery box", rt = crateFront, size = new Vector2(220, 130), hit = Rect.MinMaxRect(-104, -40, 104, 60), home = CrateAt, pos = CrateAt };
            ArcUI.Img(scene, SidCheckoutArt.Get("stamp_pad"), Color.white, 0, 0, 120, 52, false).rectTransform.CC(PadAt.x, PadAt.y, 120, 52).name = "Stamp pad";
            stamp = Make("Stamp", "stamp", StampAt.x, StampAt.y, 80, 110, Rect.MinMaxRect(-40, -54, 40, 56));
            // paying: the card reader on the ledge, the change dish beside it, the drawer under the counter
            reader = Make("Card reader", "card_reader", ReaderAt.x, ReaderAt.y, 70, 104, Rect.MinMaxRect(-38, -54, 38, 54));
            readerScreen = ArcUI.Panel(reader.rt, new Color(1, 1, 1, 0), 10, 10, 50, 30, SidUI.Round, "Screen");
            readerT = ArcUI.Fit(ArcUI.Txt(reader.rt, "", 15, ArcUI.Heavy, SidUI.Hex("#24443A"), TextAnchor.MiddleCenter, 10, 10, 50, 30, "Amount"), 9);
            cardImg = ArcUI.Img(scene, SidCheckoutArt.Get("bank_card"), Color.white, 0, 0, 84, 54, false); cardImg.name = "Bank card"; cardImg.gameObject.SetActive(false);
            dish = Make("Change dish", "dish", DishAt.x, DishAt.y, 130, 50, Rect.MinMaxRect(-64, -26, 64, 26));
            changeRt = ArcUI.Panel(scene, SidUI.Hex("#FFFBF3"), 0, 0, 150, 34, SidUI.Pill, "Change").rectTransform.CC(DishAt.x, DishAt.y + 46, 150, 34);
            var co = changeRt.gameObject.AddComponent<Outline>(); co.effectColor = ArcUI.Line; co.effectDistance = new Vector2(1.5f, -1.5f);
            changeT = ArcUI.Fit(ArcUI.Txt(changeRt, "", 19, ArcUI.Heavy, ArcUI.GoldDark, TextAnchor.MiddleCenter, 6, 0, 138, 34), 11);
            changeRt.gameObject.SetActive(false);
            var ng = ArcUI.Box(scene, "Note", 0, 0, 110, 62).CC(DishAt.x, DishAt.y - 8, 110, 62);
            ng.pivot = new Vector2(0.5f, 0.5f);
            var nimg = ArcUI.Img(ng, SidCheckoutArt.Get("note"), Color.white, 0, 0, 110, 62, false); nimg.name = "Art";
            noteT = ArcUI.Txt(ng, "", 30, ArcUI.Display, SidUI.Hex("#3E3A33"), TextAnchor.MiddleCenter, 0, 0, 110, 62, "Value");
            note = new Thing { name = "Note", rt = ng, img = nimg, size = new Vector2(110, 62), hit = Rect.MinMaxRect(-58, -34, 58, 34), home = DishAt + new Vector2(0, -8), pos = DishAt + new Vector2(0, -8) };
            note.glow = Glow(ng, 140); note.glow.transform.SetAsFirstSibling();
            ng.gameObject.SetActive(false);
            BuildDrawer();
            // the receipt (prints out of the till)
            var rg = ArcUI.Box(scene, "Receipt", 0, 0, 96, 150).CC(PrinterAt.x, PrinterAt.y, 96, 150);
            rg.pivot = new Vector2(0.5f, 0.5f);
            var rimg = ArcUI.Img(rg, SidCheckoutArt.Get("receipt"), Color.white, 0, 0, 96, 150, false); rimg.name = "Art";
            receipt = new Thing { name = "Receipt", rt = rg, img = rimg, size = new Vector2(96, 150), hit = Rect.MinMaxRect(-50, -74, 50, 74), home = PrinterAt, pos = PrinterAt };
            receipt.glow = Glow(rg, 170); receipt.glow.transform.SetAsFirstSibling();
            rg.gameObject.SetActive(false);

            // the receipt card and Morgan's tips
            ticketRt = ArcUI.Box(scene, "Ticket", 24, 24, 330, 570);
            coachRt = ArcUI.Box(scene, "Morgan", 24, 610, 330, 220);
            ArcUI.CardPanel(coachRt, 0, 0, 330, 220, SidUI.Hex("#FFFBF3"), false);
            var face = SidUI.Portrait(SidJobCashier.StaffFace(SidDepartmentStore.StoreId));
            var disc = ArcUI.Panel(coachRt, SidUI.Hex("#F6EBD8"), 16, 16, 76, 76, SidUI.Circle, "Face");
            disc.gameObject.AddComponent<Mask>().showMaskGraphic = true;
            if (face) ArcUI.Img(disc.transform, face, Color.white, 0, 0, 76, 76, true).name = "Morgan";
            else { var m = SidUI.Monogram(disc.transform, CoachName, 76, SidUI.SoftTint(CoachName)); m.rectTransform.CC(38, 38, 76, 76); }
            ArcUI.Txt(coachRt, CoachName.ToUpperInvariant() + "'S TIP", 18, ArcUI.Heavy, SidUI.Hex("#9E4F2C"), TextAnchor.MiddleLeft, 106, 22, 210, 28);
            ArcUI.Txt(coachRt, "Head cashier", 18, ArcUI.Bold, ArcUI.InkSoft, TextAnchor.MiddleLeft, 106, 50, 210, 28);
            coachT = ArcUI.Txt(coachRt, "", 21, ArcUI.Bold, ArcUI.Ink, TextAnchor.UpperLeft, 18, 104, 296, 110, "Tip");
            coachT.lineSpacing = 0.95f;
            ArcUI.Fit(coachT, 14); coachT.verticalOverflow = VerticalWrapMode.Truncate;
            coachRt.gameObject.SetActive(false);

            handRt = ArcUI.Img(scene, SidCheckoutArt.Get("hand"), Color.white, 0, 0, 96, 122, true).rectTransform;
            handRt.name = "Hand"; handRt.pivot = new Vector2(30f / 110, 1 - 8f / 140); handRt.gameObject.SetActive(false);
            NoRays();
        }

        void BuildDrawer()
        {
            drawerRt = ArcUI.Box(scene, "Drawer", DrawerX, H + 10, DrawerW, DrawerH);
            ArcUI.Img(drawerRt, SidCheckoutArt.Get("drawer"), Color.white, 0, 0, DrawerW, DrawerH, false).name = "Art";
            for (int i = 0; i < TillValues.Length; i++)
            {
                int v = TillValues[i];
                var at = TillSlot(i);
                var g = ArcUI.Box(drawerRt, "Till " + v, 0, 0, 120, 100).CC(at.x, at.y, 120, 100);
                g.pivot = new Vector2(0.5f, 0.5f);
                var glow = Glow(g, 140);
                Image top = null;
                for (int k = 0; k < 3; k++)
                {
                    if (IsCoin(v))
                        top = ArcUI.Img(g, SidCheckoutArt.Get(v == 10 ? "coin_silver" : "coin"), Color.white, 24 + k * 12 - (k == 1 ? 6 : 0), 22 - k * 8 + (k == 2 ? 14 : 0), 60, 60, false);
                    else
                        top = ArcUI.Img(g, SidCheckoutArt.Get("note"), NoteTint(v), 5 + k * 2, 26 - k * 7, 110, 62, false);
                }
                ArcUI.Fit(ArcUI.Txt(g, v.ToString(), IsCoin(v) ? 26 : 30, ArcUI.Display, SidUI.Hex("#3E3A33"), TextAnchor.MiddleCenter, IsCoin(v) ? 38 : 10, IsCoin(v) ? 22 : 12, IsCoin(v) ? 60 : 110, 62, "Value"), 14);
                cash[i] = new Thing { name = "Till " + v, rt = g, img = top, size = new Vector2(120, 100), hit = Rect.MinMaxRect(-62, -48, 62, 48), home = at, pos = at, glow = glow };
            }
        }

        static Color NoteTint(int v) => v == 50 ? SidUI.Hex("#BCD9F2") : v == 100 ? SidUI.Hex("#F6C9BE") : v == 200 ? SidUI.Hex("#C9E6BE") : v == 500 ? SidUI.Hex("#F6DE9F") : SidUI.Hex("#DCCBF0");

        Thing Make(string name, string art, float cx, float cy, float w, float h, Rect hit)
        {
            var g = ArcUI.Box(scene, name, 0, 0, w, h).CC(cx, cy, w, h);
            g.pivot = new Vector2(0.5f, 0.5f); g.anchoredPosition = new Vector2(cx, -cy);
            var t = new Thing { name = name, rt = g, size = new Vector2(w, h), hit = hit, home = new Vector2(cx, cy), pos = new Vector2(cx, cy) };
            t.glow = Glow(g, Mathf.Max(w, h) * 1.15f);
            t.img = ArcUI.Img(g, SidCheckoutArt.Get(art), Color.white, 0, 0, w, h, false);
            t.img.name = "Art";
            return t;
        }

        Image Glow(RectTransform parent, float size)
        {
            var w = parent.sizeDelta.x; var h = parent.sizeDelta.y;
            var g = ArcUI.Img(parent, ChoreArt.Blob(0.35f), new Color(1f, 0.86f, 0.45f, 0), 0, 0, size, size, false);
            g.rectTransform.CC(w / 2, h / 2, size, size);
            g.name = "Glow";
            return g;
        }

        void BuildCustomer()
        {
            customerRt = ArcUI.Box(scene, "Customer", CustomerAt.x, CustomerAt.y, 300, 370);
            var ring = ArcUI.Panel(customerRt, SidUI.Hex("#FFF7E8"), 0, 0, 204, 204, SidUI.Circle, "Ring");
            ring.rectTransform.CC(150, 222, 204, 204);
            var disc = ArcUI.Panel(customerRt, SidUI.Hex("#F6EBD8"), 0, 0, 186, 186, SidUI.Circle, "Face");
            disc.rectTransform.CC(150, 222, 186, 186);
            disc.gameObject.AddComponent<Mask>().showMaskGraphic = true;
            portrait = ArcUI.Img(disc.transform, null, Color.white, 0, 0, 186, 186, true); portrait.name = "Portrait";
            var mood = ArcUI.Panel(customerRt, SidUI.Hex("#FFFBF3"), 0, 0, 200, 40, SidUI.Pill, "Mood");
            moodRt = mood.rectTransform.CC(150, 330, 200, 40);
            var mo = mood.gameObject.AddComponent<Outline>(); mo.effectColor = ArcUI.Line; mo.effectDistance = new Vector2(2, -2);
            for (int i = 0; i < 3; i++) moodStars[i] = ArcUI.Img(moodRt, SidArcadeArt.Icon("star"), ArcUI.Gold, 12 + i * 28, 7, 26, 26);
            moodT = ArcUI.Fit(ArcUI.Txt(moodRt, "", 19, ArcUI.Heavy, ArcUI.GoldDark, TextAnchor.MiddleCenter, 96, 0, 96, 40, "Tip"), 11);
            bubbleRt = ArcUI.Box(customerRt, "Bubble", 14, 10, 272, 92);
            ArcUI.Shadow(bubbleRt, 0, 0, 272, 84, 0.18f, 10);
            ArcUI.Panel(bubbleRt, Color.white, 0, 0, 272, 84, SidUI.RoundLg, "Card");
            var tail = ArcUI.Panel(bubbleRt, Color.white, 118, 66, 34, 34, SidUI.Round, "Tail"); tail.rectTransform.localRotation = Quaternion.Euler(0, 0, 45);
            bubbleT = ArcUI.Fit(ArcUI.Txt(bubbleRt, "", 23, ArcUI.Heading, ArcUI.Ink, TextAnchor.MiddleCenter, 12, 0, 248, 84, "Says"), 14);
            nameRt = ArcUI.Panel(scene, SidUI.Hex("#FFFBF3"), 0, 0, 220, 36, SidUI.Pill, "Name").rectTransform.CC(PortraitAt.x, 22, 220, 36);
            nameT = ArcUI.Fit(ArcUI.Txt(nameRt, "", 21, ArcUI.Heavy, ArcUI.Ink, TextAnchor.MiddleCenter, 8, 0, 204, 36), 12);
            queueRt = ArcUI.Panel(scene, SidUI.Hex("#F6EBD8"), 0, 0, 150, 30, SidUI.Pill, "Queue").rectTransform.CC(PortraitAt.x, 420, 150, 30);
            var qo = queueRt.gameObject.AddComponent<Outline>(); qo.effectColor = ArcUI.Line; qo.effectDistance = new Vector2(1.5f, -1.5f);
            queueT = ArcUI.Fit(ArcUI.Txt(queueRt, "", 18, ArcUI.Bold, ArcUI.InkSoft, TextAnchor.MiddleCenter, 8, 0, 134, 30), 11);
            waitNote = ArcUI.Panel(scene, ArcUI.A(SidUI.Hex("#FFFBF3"), 0.92f), 1525, 180, 260, 110, SidUI.RoundLg, "Waiting").rectTransform;
            waitT = ArcUI.Fit(ArcUI.Txt(waitNote, "", 22, ArcUI.Bold, ArcUI.InkSoft, TextAnchor.MiddleCenter, 14, 0, 232, 110), 13);
            customerRt.gameObject.SetActive(false); nameRt.gameObject.SetActive(false); queueRt.gameObject.SetActive(false);
        }

        // ================================================================== customers
        void Waiting()
        {
            ticket = null;
            foreach (var l in lines) if (l.thing != null && l.thing.rt) Destroy(l.thing.rt.gameObject);
            lines.Clear();
            busy = false; dragging = false; serving = false; grabbed = null; grabbedLine = null;
            paid = false; noteIn = false; handed = false; given = 0; due = 0;
            customerRt.gameObject.SetActive(false); nameRt.gameObject.SetActive(false); queueRt.gameObject.SetActive(false);
            waitNote.gameObject.SetActive(true);
            waitT.text = "Waiting for the next customer…";
            SidUI.Clear(ticketRt);
            var card = ArcUI.CardPanel(ticketRt, 0, 0, 330, 570);
            ArcUI.Img(card.transform, SidCheckoutArt.Get("receipt"), Color.white, 117, 130, 96, 150, true);
            ArcUI.Txt(card.transform, "No customer yet", 32, ArcUI.Display, ArcUI.Ink, TextAnchor.MiddleCenter, 20, 300, 290, 50);
            ArcUI.Txt(card.transform, "Their receipt shows up here as you scan.", 22, ArcUI.Body, ArcUI.InkSoft, TextAnchor.UpperCenter, 30, 360, 270, 90);
            coachRt.gameObject.SetActive(false);
            ResetPayment();
            // a fresh, empty bag
            foreach (Transform ch in bag.rt) if (ch != bagBack && ch != bagFront && ch != bag.glow.transform) Destroy(ch.gameObject);
            bag.pos = BagAt; bag.rot = 0; bag.Sync(); bag.rt.localScale = Vector3.one;
            var bcg = bag.rt.GetComponent<CanvasGroup>(); if (bcg) bcg.alpha = 1;
            ClearCrate();
            receipt.rt.gameObject.SetActive(false); receipt.pos = PrinterAt; receipt.Sync(); receipt.rt.localScale = Vector3.one;
            var rcg = receipt.rt.GetComponent<CanvasGroup>(); if (rcg) rcg.alpha = 1;
            ScreenSay("Sidney Harbour", "Welcome!");
            if (stepDot) stepDot.color = SidUI.Hex("#C46A3E");
            if (stepT) stepT.text = "";
            ArcUI.SetBar(meterFill, 0);
            SetHint("Customers line up at the checkout. The next one will be here in a moment.");
            waitPoll = 0;
            NoRays();
        }

        readonly List<GameObject> inCrate = new List<GameObject>();
        void ClearCrate() { foreach (var g in inCrate) if (g) Destroy(g); inCrate.Clear(); }

        void ResetPayment()
        {
            note.rt.gameObject.SetActive(false); note.pos = note.home; note.Sync(); note.rt.localScale = Vector3.one;
            foreach (var g in dishCoins) if (g) Destroy(g);
            dishCoins.Clear();
            changeRt.gameObject.SetActive(false);
            reader.pos = reader.home; reader.Sync();
            readerScreen.color = new Color(1, 1, 1, 0); readerT.text = "";
            cardImg.gameObject.SetActive(false);
            SetDrawer(0);
        }

        void ScreenSay(string top, string big)
        {
            if (screenTop) screenTop.text = top ?? "";
            if (screenBig) screenBig.text = big ?? "";
        }

        void Arrive(Ticket t)
        {
            ticket = t;
            idle = 0; wiggleClock = 0; handClock = 0;
            paid = t.prepaid; noteIn = false; handed = false; given = 0; due = t.cash ? t.note - t.Total : 0;
            waited = 0; lostTime = 0; patience = PatienceFor(Actions(t));
            UpdateMood(false);
            waitNote.gameObject.SetActive(false);
            customerRt.gameObject.SetActive(true); nameRt.gameObject.SetActive(true);
            var face = SidUI.Portrait(t.face);
            portrait.sprite = face; portrait.color = face ? Color.white : new Color(1, 1, 1, 0);
            SidUI.Clear(portrait.transform);
            if (!face) { var m = SidUI.Monogram(portrait.transform, t.who, 186, SidUI.SoftTint(t.who)); m.rectTransform.CC(93, 93, 186, 186); }
            bubbleT.text = Ask(t);
            nameT.text = t.who + (t.player ? " (player)" : "");
            StartCoroutine(SlideIn());
            SidAudio.Play("chime_soft", 0.5f, true);
            for (int i = 0; i < t.items.Count && i < Slots.Length; i++) lines.Add(new Line { g = t.items[i].goods, price = t.items[i].price, state = State.Belt });
            for (int i = 0; i < lines.Count; i++) lines[i].thing = MakeItem(lines[i], i);
            StartCoroutine(RollIn());
            BuildTicket();
            ScreenSay("Next customer", t.who);
            Refresh();
        }

        static int Actions(Ticket t)
        {
            int n = t.items.Count + t.items.Count(i => i.goods.kind != Kind.Plain) + 1;
            if (!t.prepaid) n += t.cash ? (t.note > t.Total ? 2 : 1) : 1;
            return n;
        }

        static string Ask(Ticket t)
        {
            if (t.prepaid) return "Hi! I paid at the shelves. Could you ring me up?";
            int n = t.items.Count;
            bool big = t.items.Any(i => i.goods.kind == Kind.Big);
            if (big) return n == 1 ? "Hello! I'd like this delivered, please." : "Hi! Some to take, some to deliver, please.";
            return n == 1 ? "Hi! Just this, please." : n == 2 ? "Hello! These two, please." : "Hi! This is everything, thanks.";
        }

        /// <summary>A thing on the belt: its picture (an everyday thing or a store item), or furniture's order card.</summary>
        Thing MakeItem(Line l, int i)
        {
            var at = new Vector2(Slots[i], ItemY);
            bool card = l.g.kind == Kind.Big;
            float w = card ? 112 : 132, h = card ? 136 : 132;
            var g = ArcUI.Box(scene, "Item " + (i + 1) + " " + l.g.label, 0, 0, w, h).CC(at.x, at.y, w, h);
            g.pivot = new Vector2(0.5f, 0.5f);
            var t = new Thing { name = l.g.label, rt = g, size = new Vector2(w, h), hit = Rect.MinMaxRect(-w / 2, -h / 2, w / 2, h / 2), home = at, pos = at };
            t.glow = Glow(g, Mathf.Max(w, h) * 1.2f);
            if (card)
            {
                t.img = ArcUI.Img(g, SidCheckoutArt.Get("order_card"), Color.white, 0, 0, w, h, false);
                var pic = l.g.Picture;
                if (pic) ArcUI.Img(g, pic, Color.white, 4, 14, w - 8, w - 8, true).name = "Photo";
                else ArcUI.Emoji(g, "couch", w / 2, 62, 60);
            }
            else if (l.g.drawn) t.img = ArcUI.Img(g, l.g.Picture, Color.white, 6, 6, w - 12, h - 12, false);
            else
            {
                // a store item's preview: the item sits in its lower middle, so the picture is drawn bigger and higher
                var pic = l.g.Picture;
                t.img = pic ? ArcUI.Img(g, pic, Color.white, -26, -44, w + 52, w + 52, true) : ArcUI.Emoji(g, "gift", w / 2, h / 2, 90);
            }
            l.art = t.img;
            t.img.name = "Art";
            if (l.g.kind == Kind.Fragile)
            {
                // a little "fragile" sticker
                var tag = ArcUI.Panel(g, SidUI.Hex("#FCE4E4"), w - 46, 2, 44, 22, SidUI.Pill, "Fragile");
                ArcUI.Fit(ArcUI.Txt(tag.transform, "fragile", 12, ArcUI.Heavy, SidUI.Hex("#B5525E"), TextAnchor.MiddleCenter, 0, 0, 44, 22), 8);
            }
            var cg = g.gameObject.AddComponent<CanvasGroup>(); cg.alpha = 0;
            t.pos = new Vector2(BeltX + 40, ItemY); t.Sync();
            return t;
        }

        IEnumerator RollIn()
        {
            busy = true;
            beltRun = 1.1f + lines.Count * 0.15f;
            SidAudio.Play("scrub", 0.25f, true);
            for (int i = 0; i < lines.Count; i++)
            {
                var t = lines[i].thing; var cg = t.rt.GetComponent<CanvasGroup>();
                StartCoroutine(Glide(t, cg, 0.75f, i * 0.15f));
            }
            yield return Wait(0.8f + lines.Count * 0.15f);
            busy = false;
            Refresh();
        }

        IEnumerator Glide(Thing t, CanvasGroup cg, float secs, float delay)
        {
            yield return Wait(delay);
            Vector2 a = t.pos;
            for (float e = 0; e < secs; e += Dt)
            {
                float k = 1 - Mathf.Pow(1 - e / secs, 3);
                t.pos = Vector2.Lerp(a, t.home, k); t.Sync();
                if (cg) cg.alpha = Mathf.Clamp01(e / 0.2f);
                yield return null;
            }
            t.pos = t.home; t.Sync(); if (cg) cg.alpha = 1;
        }

        void BuildTicket()
        {
            SidUI.Clear(ticketRt);
            var card = ArcUI.CardPanel(ticketRt, 0, 0, 330, 570);
            ArcUI.Panel(card.transform, SidUI.Hex("#C46A3E"), 14, 12, 302, 10, SidUI.Pill, "Band");
            ArcUI.Fit(ArcUI.Txt(card.transform, ("Receipt for " + ticket.who).ToUpperInvariant(), 18, ArcUI.Heavy, ArcUI.A(ArcUI.InkSoft, 0.9f), TextAnchor.MiddleCenter, 20, 28, 290, 28), 12);
            string how = ticket.prepaid ? "Paid at the shelves" : ticket.cash ? "Pays cash · a " + ticket.note + " note" : "Pays by card";
            ArcUI.Fit(ArcUI.Txt(card.transform, ticket.items.Count + (ticket.items.Count == 1 ? " item" : " items"), 40, ArcUI.Display, ArcUI.Ink, TextAnchor.MiddleCenter, 16, 56, 298, 52, "Count"), 22);
            ArcUI.Fit(ArcUI.Txt(card.transform, how, 21, ArcUI.Heavy, SidUI.Hex("#B5653C"), TextAnchor.MiddleCenter, 16, 104, 298, 30, "Payment"), 13);
            int rowsN = lines.Count + 2;
            float y = 146, step = Mathf.Min(58, (476 - y) / rowsN);
            for (int i = 0; i < lines.Count; i++)
            {
                var l = lines[i];
                var row = ArcUI.Panel(card.transform, new Color(1, 1, 1, 0), 14, y, 302, step - 4, SidUI.RoundLg, "Row " + (i + 1));
                float dy = (step - 4 - 36) / 2;
                l.row = row;
                l.dot = ArcUI.Panel(row.transform, SidUI.Hex("#E8DCCB"), 6, dy, 36, 36, SidUI.Circle, "Dot");
                l.num = ArcUI.Txt(l.dot.transform, (i + 1).ToString(), 19, ArcUI.Display, Color.white, TextAnchor.MiddleCenter, 0, 0, 36, 36);
                l.check = ArcUI.Icon(l.dot.transform, "check", Color.white, 18, 18, 24); l.check.gameObject.SetActive(false);
                var pic = l.g.kind == Kind.Big ? SidCheckoutArt.Get("order_card") : l.g.Picture;
                if (pic) ArcUI.Img(row.transform, pic, Color.white, 48, (step - 4 - 40) / 2, 40, 40, true).name = "Pic";
                string tag = l.g.kind == Kind.Fragile ? "  <size=14><color=#B5525E>fragile</color></size>" : l.g.kind == Kind.Big ? "  <size=14><color=#9E4F2C>delivery</color></size>" : "";
                l.name = ArcUI.Fit(ArcUI.Txt(row.transform, l.g.label + tag, 20, ArcUI.Bold, ArcUI.Ink, TextAnchor.MiddleLeft, 94, 0, 140, step - 4), 12);
                l.name.supportRichText = true;
                l.priceT = ArcUI.Fit(ArcUI.Txt(row.transform, "", 20, ArcUI.Heavy, ArcUI.Ink, TextAnchor.MiddleRight, 236, 0, 62, step - 4, "Price"), 12);
                y += step;
            }
            (payRow, payDot, payNum, payCheck, payLabel) = Row(card.transform, lines.Count + 1, y, step, "Payment"); y += step;
            (handRow, handDot, handNum, handCheck, handLabel) = Row(card.transform, lines.Count + 2, y, step, "Hand over"); y += step;
            ArcUI.Panel(card.transform, ArcUI.A(ArcUI.InkSoft, 0.3f), 24, 490, 282, 2, null, "Rule").sprite = null;
            ArcUI.Txt(card.transform, "Total", 26, ArcUI.Display, ArcUI.Ink, TextAnchor.MiddleLeft, 26, 500, 150, 50);
            totalT = ArcUI.Txt(card.transform, "", 28, ArcUI.Display, ArcUI.Ink, TextAnchor.MiddleRight, 150, 500, 154, 50, "Total");
            ArcFx.Pop(card, 0.3f);
            NoRays();
        }

        (Image row, Image dot, Text num, Image check, Text label) Row(Transform parent, int n, float y, float step, string name)
        {
            var row = ArcUI.Panel(parent, new Color(1, 1, 1, 0), 14, y, 302, step - 4, SidUI.RoundLg, "Row " + name);
            float dy = (step - 4 - 36) / 2;
            var dot = ArcUI.Panel(row.transform, SidUI.Hex("#E8DCCB"), 6, dy, 36, 36, SidUI.Circle, "Dot");
            var num = ArcUI.Txt(dot.transform, n.ToString(), 19, ArcUI.Display, Color.white, TextAnchor.MiddleCenter, 0, 0, 36, 36);
            var chk = ArcUI.Icon(dot.transform, "check", Color.white, 18, 18, 24); chk.gameObject.SetActive(false);
            var lab = ArcUI.Fit(ArcUI.Txt(row.transform, "", 21, ArcUI.Bold, ArcUI.Ink, TextAnchor.MiddleLeft, 52, 0, 244, step - 4), 12);
            return (row, dot, num, chk, lab);
        }

        // ================================================================== what to do now
        Act Doing(out Line line)
        {
            line = null;
            if (ticket == null || serving) return Act.Wait;
            line = lines.FirstOrDefault(l => l.state == State.Wrap); if (line != null) return Act.Wrap;
            line = lines.FirstOrDefault(l => l.state == State.Stamp); if (line != null) return Act.Stamp;
            line = lines.FirstOrDefault(l => l.state == State.Belt); if (line != null) return Act.Scan;
            line = null;
            if (lines.Any(l => l.state == State.Moving)) return Act.Wait;
            if (!paid) return ticket.cash ? (noteIn ? Act.Change : Act.Note) : Act.Card;
            return handed ? Act.Wait : Act.Hand;
        }
        Act Doing() => Doing(out _);

        bool HasBag => ticket != null && ticket.items.Any(i => i.goods.kind != Kind.Big);
        Thing HandThing => HasBag ? bag : receipt;
        static bool Learned(Act a) => SidSave.State == null || SidSave.State.Flag("checkout_" + a.ToString().ToLowerInvariant());
        static void Learn(Act a) => SidSave.State?.SetFlag("checkout_" + a.ToString().ToLowerInvariant());

        string HintFor(Act a, Line l)
        {
            string who = ticket != null ? ticket.who : "the customer";
            switch (a)
            {
                case Act.Scan:
                    int left = lines.Count(x => x.state == State.Belt);
                    return "Swipe the " + l.g.label.ToLowerInvariant() + " over the scanner." + (left > 1 && Learned(Act.Scan) ? " (" + left + " to go)" : "");
                case Act.Wrap: return "Fragile! Tap the tissue paper to wrap the " + l.g.label.ToLowerInvariant() + ".";
                case Act.Stamp: return "Furniture is delivered: tap the stamp to mark the " + l.g.label.ToLowerInvariant() + " for home delivery.";
                case Act.Card: return who + " pays by card: tap the card reader. Total: " + ticket.Total + " coins.";
                case Act.Note: return who + " pays with a " + ticket.note + " note: drag it into the till.";
                case Act.Change: return "Change: " + due + " coins. Tap coins and notes in the till until the dish has " + due + ".";
                case Act.Hand: return HasBag ? "All packed! Drag the bag to " + who + "." : "Everything goes out for delivery: drag the receipt to " + who + ".";
                default: return "";
            }
        }

        /// <summary>What Morgan says the first time each kind of step comes up.</summary>
        string Coach(Act a)
        {
            switch (a)
            {
                case Act.Scan: return "Hi, I'm Morgan! Things roll in on the belt. Swipe each one over the scanner: beep! It rings up on the till.";
                case Act.Wrap: return "Lamps, dishes and jars are fragile: they stop on the tissue paper. Tap it to wrap them snug, then they go in the bag.";
                case Act.Stamp: return "Furniture is too big to carry, so it comes as an order card. Tap the stamp: it's marked for home delivery!";
                case Act.Card: return "All rung up! This customer pays by card: tap the card reader and they'll tap their card.";
                case Act.Note: return "A cash customer! Take their note: drag it from the dish into the till.";
                case Act.Change: return "Now the change: the till says how much. Tap coins and notes to put that much in the dish.";
                case Act.Hand: return HasBag ? "Last step: hand over the bag, the receipt's inside. Drag it to the customer!" : "Everything's being delivered, so just hand over the receipt. Drag it to the customer!";
                default: return "";
            }
        }

        void Refresh()
        {
            if (ticket == null) return;
            idle = 0; wiggleClock = 0; handClock = 0;
            var a = Doing(out var cur);
            learning = a != Act.Wait && !Learned(a);
            // the receipt card
            for (int i = 0; i < lines.Count; i++)
            {
                var l = lines[i];
                bool done = l.state == State.Done, now = l == cur;
                l.dot.color = done ? ArcUI.Good : now ? SidUI.Hex("#C46A3E") : l.scanned ? SidUI.Hex("#E6B48F") : SidUI.Hex("#E8DCCB");
                l.num.gameObject.SetActive(!done); l.check.gameObject.SetActive(done);
                l.name.color = done ? ArcUI.A(ArcUI.InkSoft, 0.8f) : ArcUI.Ink;
                l.name.font = now ? ArcUI.Heavy : ArcUI.Bold;
                l.priceT.text = l.scanned ? l.price.ToString() : "";
                l.row.color = now ? ArcUI.A(SidUI.Hex("#C46A3E"), 0.14f) : new Color(1, 1, 1, 0);
            }
            bool payNow = a == Act.Card || a == Act.Note || a == Act.Change, handNow = a == Act.Hand;
            payLabel.text = ticket.prepaid ? "Paid at the shelves" : ticket.cash ? (noteIn && due > 0 ? "Give " + due + " change" : "Take the " + ticket.note + " note") : "Card payment";
            SetRow(payRow, payDot, payNum, payCheck, payLabel, paid, payNow);
            handLabel.text = HasBag ? "Hand over the bag" : "Hand over the receipt";
            SetRow(handRow, handDot, handNum, handCheck, handLabel, handed, handNow);
            int scannedTotal = lines.Where(l => l.scanned).Sum(l => l.price);
            totalT.text = scannedTotal > 0 ? scannedTotal + " coins" : "–";
            // the hint line, the step dot, the meter
            int doneN = lines.Count(l => l.state == State.Done) + (paid ? 1 : 0) + (handed ? 1 : 0), all = lines.Count + 2;
            stepT.text = Mathf.Min(all, doneN + 1).ToString();
            ArcUI.SetBar(meterFill, doneN / (float)all);
            if (a != Act.Wait) SetHint(HintFor(a, cur), true);
            // Morgan explains a new kind of step
            coachRt.gameObject.SetActive(learning);
            if (learning) { coachT.text = Coach(a); Bump(coachRt); }
            if (a == Act.Note && !note.rt.gameObject.activeSelf) StartCoroutine(NoteDown());
            if (a == Act.Change) UpdateChange();
            NoRays();
        }

        static void SetRow(Image row, Image dot, Text num, Image check, Text label, bool done, bool now)
        {
            if (!row) return;
            dot.color = done ? ArcUI.Good : now ? SidUI.Hex("#C46A3E") : SidUI.Hex("#E8DCCB");
            num.gameObject.SetActive(!done); check.gameObject.SetActive(done);
            label.color = done ? ArcUI.A(ArcUI.InkSoft, 0.8f) : ArcUI.Ink;
            label.font = now ? ArcUI.Heavy : ArcUI.Bold;
            row.color = now ? ArcUI.A(SidUI.Hex("#C46A3E"), 0.14f) : new Color(1, 1, 1, 0);
        }

        // ================================================================== pointer
        bool testing; Vector2 testScreen; bool testHeld;
        Vector2 Mouse
        {
            get
            {
                if (!input) return Vector2.zero;
                var uv = testing ? input.UV(testScreen, CanvasCamera) : input.MouseUV();
                return Vector2.Scale(uv, new Vector2(W, H));
            }
        }
        bool Held => testing ? testHeld : Input.GetMouseButton(0);
        Camera CanvasCamera { get { var cv = clip ? clip.GetComponentInParent<Canvas>() : null; return cv && cv.renderMode != RenderMode.ScreenSpaceOverlay ? cv.worldCamera : null; } }

        IEnumerable<Thing> Pickables()
        {
            if (note.rt.gameObject.activeSelf) yield return note;
            if (receipt.rt.gameObject.activeSelf) yield return receipt;
            foreach (var l in lines) if (l.thing != null && l.state != State.Done) yield return l.thing;
            if (drawerRt.anchoredPosition.y > -(H - 5)) foreach (var c in cash) yield return c;
            yield return reader; yield return stamp; yield return tissue; yield return dish; yield return bag; yield return crate; yield return scanner;
        }

        /// <summary>The thing the next step is done with.</summary>
        Thing Needed()
        {
            var a = Doing(out var l);
            switch (a)
            {
                case Act.Scan: return l.thing;
                case Act.Wrap: return tissue;
                case Act.Stamp: return stamp;
                case Act.Card: return reader;
                case Act.Note: return note.rt.gameObject.activeSelf ? note : null;
                case Act.Change: { int left = due - given; for (int i = TillValues.Length - 1; i >= 0; i--) if (TillValues[i] <= left) return cash[i]; return null; }
                case Act.Hand: return HandThing.rt.gameObject.activeSelf ? HandThing : null;
                default: return null;
            }
        }

        /// <summary>Where the next step's thing is dragged to (null: it's tapped).</summary>
        Vector2? DropAt()
        {
            switch (Doing())
            {
                case Act.Scan: return ScanAt;
                case Act.Note: return TillAt;
                case Act.Hand: return Handover;
                default: return null;
            }
        }

        void OnDown(Vector2 p)
        {
            if (!running || modal || serving || ticket == null || dragging || busy) return;
            var hit = Pickables().FirstOrDefault(t => t.rt.gameObject.activeInHierarchy && t.hit.Contains(p - PosOf(t)));
            if (hit == null) return;
            var a = Doing(out var cur);
            idle = 0; HideHand();
            pressed = true; pressAt = p; pressTime = Time.unscaledTime;
            // anything still on the belt can be swiped, in any order (once the station by the till is clear)
            var onBelt = lines.FirstOrDefault(l => l.thing == hit && l.state == State.Belt);
            if (onBelt != null)
            {
                if (a == Act.Wrap || a == Act.Stamp) { Nudge(hit, a, cur); return; }
                Grab(hit, p, onBelt);
                return;
            }
            switch (a)
            {
                case Act.Wrap:
                    if (hit == tissue || hit == cur.thing) { StartCoroutine(Wrap(cur)); return; }
                    break;
                case Act.Stamp:
                    if (hit == stamp || hit == cur.thing || hit == crate) { StartCoroutine(StampCard(cur)); return; }
                    break;
                case Act.Card:
                    if (hit == reader) { StartCoroutine(CardPay()); return; }
                    break;
                case Act.Note:
                    if (hit == note) { Grab(note, p, null); return; }
                    break;
                case Act.Change:
                    int ci = Array.IndexOf(cash, hit);
                    if (ci >= 0) { Give(ci); return; }
                    break;
                case Act.Hand:
                    if (hit == HandThing) { Grab(hit, p, null); return; }
                    break;
            }
            Nudge(hit, a, cur);
        }

        void Grab(Thing t, Vector2 p, Line l)
        {
            grabbed = t; grabbedLine = l; grabOffset = p - t.pos;
            dragging = true;
            t.rt.SetAsLastSibling(); handRt.SetAsLastSibling();
            t.rt.localScale = Vector3.one * 1.06f;
            SidAudio.Play("pickup", 0.45f, true);
        }

        void Nudge(Thing wrong, Act a, Line cur)
        {
            pressed = false;
            var onBelt = lines.FirstOrDefault(l => l.thing == wrong && l.state == State.Belt);
            if (onBelt != null && (a == Act.Wrap || a == Act.Stamp))
                toast.Hint((a == Act.Wrap ? "Wrap the " : "Stamp the ") + cur.g.label.ToLowerInvariant() + " first, then scan the next one.");
            else if (wrong == reader && ticket.cash && !paid) toast.Hint(ticket.who + " pays cash, not by card.");
            else if (Array.IndexOf(cash, wrong) >= 0 && a == Act.Change) toast.Hint("Too much! " + (due - given) + " more to give: try a smaller one.");
            else if (a == Act.Hand) toast.Hint("Not that! " + HintFor(a, cur));
            else if (a == Act.Wait) return;
            else toast.Hint("Not that one yet. " + HintFor(a, cur));
            ArcFx.Shake(wrong.rt, 0.3f);
            SidAudio.Play("bonk", 0.25f, true);
            idle = Mathf.Max(idle, 6.5f);
            wiggleClock = 0;
        }

        void PointerFrame()
        {
            var m = Mouse;
            if (dragging && grabbed != null)
            {
                grabbed.pos = new Vector2(Mathf.Clamp(m.x - grabOffset.x, 40, W - 40), Mathf.Clamp(m.y - grabOffset.y, 60, H - 40));
                grabbed.Sync();
                // swiped over the scanner: beep! It carries on by itself
                if (grabbedLine != null && Vector2.Distance(grabbed.pos, ScanAt) < 78)
                {
                    var l = grabbedLine;
                    dragging = false; pressed = false; grabbed.rt.localScale = Vector3.one; grabbed = null; grabbedLine = null;
                    StartCoroutine(Scanned(l));
                    return;
                }
                if (!Held) Release(m);
            }
            else if (pressed && !Held) pressed = false;
        }

        void Release(Vector2 m)
        {
            dragging = false; pressed = false;
            var t = grabbed; var l = grabbedLine; grabbed = null; grabbedLine = null;
            t.rt.localScale = Vector3.one;
            bool click = Vector2.Distance(m, pressAt) < 12 && Time.unscaledTime - pressTime < 0.6f;
            if (l != null)
            {
                if (click) { StartCoroutine(Swipe(l)); return; }
                StartCoroutine(Back(t, t.home));
                toast.Hint("Swipe it right over the scanner, by the till.");
                SidAudio.Play("place", 0.35f, true);
                return;
            }
            if (t == note)
            {
                if (click || Vector2.Distance(t.pos, TillAt) < 230) { StartCoroutine(NoteIn()); return; }
                StartCoroutine(Back(t, t.home));
                toast.Hint("Drop the note in the open till, under the counter.");
                SidAudio.Play("place", 0.35f, true);
                return;
            }
            if (t == HandThing)
            {
                if (click || Vector2.Distance(t.pos, Handover) < 180) { StartCoroutine(HandOver()); return; }
                StartCoroutine(Back(t, t.home));
                toast.Hint("Drag it up to " + ticket.who + ", on the ledge under the window.");
                SidAudio.Play("place", 0.35f, true);
            }
        }

        IEnumerator Back(Thing t, Vector2 to)
        {
            busy = true;
            yield return Move(t, to, 0, 0.28f);
            busy = false;
        }

        // ================================================================== the actions
        /// <summary>A click on a thing on the belt: it slides over the scanner by itself.</summary>
        IEnumerator Swipe(Line l)
        {
            busy = true;
            l.thing.rt.SetAsLastSibling();
            yield return Move(l.thing, ScanAt + new Vector2(-30, 0), 0, 0.3f);
            yield return Scanned(l);
        }

        IEnumerator Scanned(Line l)
        {
            busy = true;
            l.scanned = true; l.state = State.Moving;
            SidAudio.Play("beep", 0.55f, true);
            StartCoroutine(LaserFlash());
            ScreenSay(l.g.label, l.price.ToString());
            Pop("+" + l.price, ScanAt + new Vector2(0, -90), SidUI.Hex("#C46A3E"));
            Learn(Act.Scan);
            Refresh();
            var t = l.thing;
            t.rt.SetAsLastSibling();
            yield return Move(t, ScanAt + new Vector2(70, -6), 0, 0.16f);
            switch (l.g.kind)
            {
                case Kind.Plain:
                    yield return IntoBag(l);
                    break;
                case Kind.Fragile:
                    yield return Move(t, WrapAt, 0, 0.32f);
                    SidAudio.Play("paper", 0.35f, true);
                    l.state = State.Wrap;
                    break;
                default:
                    t.rt.SetAsLastSibling();
                    yield return Move(t, CardAt, 0, 0.4f);
                    SidAudio.Play("place", 0.45f, true);
                    l.state = State.Stamp;
                    break;
            }
            busy = false;
            if (lines.All(x => x.scanned) && !paid) ScreenSay("TOTAL", ticket.Total.ToString());
            Refresh();
        }

        IEnumerator LaserFlash()
        {
            for (float e = 0; e < 0.3f; e += Dt) { SetLaser(1); yield return null; }
            SetLaser(0.35f);
        }
        void SetLaser(float a) { if (laser) { var i = laser.GetComponent<Image>(); var c = i.color; c.a = a; i.color = c; } }

        /// <summary>Into the bag: between its back and its front, peeking out of the top.</summary>
        IEnumerator IntoBag(Line l)
        {
            var t = l.thing;
            int n = lines.Count(x => x.state == State.Done && x.g.kind != Kind.Big);
            var at = BagAt + new Vector2(-24 + (n % 3) * 24, -38 - (n / 3) * 8);
            yield return Move(t, at + new Vector2(0, -60), 0, 0.22f);
            t.rt.SetParent(bag.rt, true);
            t.rt.SetSiblingIndex(bagFront.GetSiblingIndex());
            float s0 = t.rt.localScale.x;
            Vector2 a = t.pos;
            for (float e = 0, secs = 0.22f; e < secs; e += Dt)
            {
                float k = e / secs;
                t.pos = Vector2.Lerp(a, at, k); t.rt.localScale = Vector3.one * Mathf.Lerp(s0, 0.6f, k);
                t.rt.anchoredPosition = BagLocal(t.pos);
                yield return null;
            }
            t.pos = at; t.rt.localScale = Vector3.one * 0.6f; t.rt.anchoredPosition = BagLocal(at);
            SidAudio.Play("place", 0.5f, true);
            Bump(bagFront, 1.06f);
            l.state = State.Done;
        }

        /// <summary>A stage point as a position inside the bag (children are anchored to its top-left corner).</summary>
        Vector2 BagLocal(Vector2 p) => new Vector2(p.x - bag.pos.x + bag.size.x / 2, -(p.y - bag.pos.y + bag.size.y / 2));

        IEnumerator Wrap(Line l)
        {
            busy = true;
            var t = l.thing;
            SidAudio.Play("paper", 0.6f, true);
            // the tissue folds over: the thing squashes into a pink bundle
            for (float e = 0, secs = 0.45f; e < secs; e += Dt)
            {
                float k = e / secs;
                t.rt.localScale = new Vector3(1 - 0.25f * Mathf.Sin(k * Mathf.PI), 1 - 0.15f * Mathf.Sin(k * Mathf.PI * 2), 1);
                tissue.rt.localScale = new Vector3(1 - 0.3f * k, 1, 1);
                yield return null;
            }
            foreach (Transform ch in t.rt) if (ch != t.glow.transform) ch.gameObject.SetActive(false);
            t.img = ArcUI.Img(t.rt, SidCheckoutArt.Get("wrapped"), Color.white, 0, 0, t.size.x, t.size.y, true); t.img.raycastTarget = false;
            t.rt.localScale = Vector3.one; tissue.rt.localScale = Vector3.one;
            Sparkle(WrapAt + new Vector2(0, -20), 46, 5);
            toast.Good("Wrapped up snug!");
            Learn(Act.Wrap);
            yield return Wait(0.25f);
            yield return IntoBag(l);
            busy = false;
            Refresh();
        }

        IEnumerator StampCard(Line l)
        {
            busy = true;
            var t = l.thing;
            stamp.rt.SetAsLastSibling();
            yield return Move(stamp, CardAt + new Vector2(0, -110), 0, 0.3f);
            yield return Move(stamp, CardAt + new Vector2(0, -50), 0, 0.09f);
            SidAudio.Play("stamp", 0.8f, true);
            // the red mark
            var mark = ArcUI.Panel(t.rt, new Color(1, 1, 1, 0), 0, 0, 120, 40, SidUI.Round, "Mark");
            mark.rectTransform.CC(t.size.x / 2, 70, 120, 40); mark.rectTransform.localRotation = Quaternion.Euler(0, 0, 12);
            var mo = mark.gameObject.AddComponent<Outline>(); mo.effectColor = SidUI.Hex("#C2453A"); mo.effectDistance = new Vector2(2.5f, -2.5f);
            mark.color = ArcUI.A(SidUI.Hex("#FFF4F0"), 0.85f);
            ArcUI.Fit(ArcUI.Txt(mark.transform, "DELIVERY", 22, ArcUI.Display, SidUI.Hex("#C2453A"), TextAnchor.MiddleCenter, 0, 0, 120, 40), 12);
            mark.raycastTarget = false;
            Bump(t.rt, 1.08f);
            NoRays();
            yield return Wait(0.12f);
            yield return Move(stamp, stamp.home, 0, 0.3f);
            Learn(Act.Stamp);
            // into the delivery box
            yield return Move(t, CrateAt + new Vector2(0, -70), 0, 0.25f);
            t.rt.SetSiblingIndex(crateFront.GetSiblingIndex());
            Vector2 a = t.pos;
            for (float e = 0, secs = 0.25f; e < secs; e += Dt)
            {
                float k = e / secs;
                t.pos = Vector2.Lerp(a, CrateAt + new Vector2(-30 + inCrate.Count * 26, -26), k); t.rot = Mathf.Lerp(0, -8 + inCrate.Count * 8, k); t.rt.localScale = Vector3.one * Mathf.Lerp(1, 0.72f, k); t.Sync();
                yield return null;
            }
            inCrate.Add(t.rt.gameObject);
            SidAudio.Play("place", 0.55f, true);
            Bump(crateFront, 1.05f);
            toast.Good("Off to " + ticket.who + "'s home!");
            l.state = State.Done;
            busy = false;
            Refresh();
        }

        IEnumerator CardPay()
        {
            busy = true;
            reader.rt.SetAsLastSibling();
            readerScreen.color = SidUI.Hex("#CFEBDD"); readerT.text = ticket.Total.ToString();
            yield return Move(reader, ReaderAt + new Vector2(10, -30), -6, 0.3f);
            SidAudio.Play("ui_click", 0.5f, true);
            // the customer taps their card
            cardImg.gameObject.SetActive(true); cardImg.rectTransform.SetAsLastSibling();
            var from = PortraitAt + new Vector2(30, 40); var to = reader.pos + new Vector2(10, 10);
            for (float e = 0, secs = 0.45f; e < secs; e += Dt)
            {
                float k = 1 - Mathf.Pow(1 - e / secs, 3);
                var p = Vector2.Lerp(from, to, k);
                cardImg.rectTransform.CC(p.x, p.y, 84, 54);
                yield return null;
            }
            yield return Wait(0.25f);
            SidAudio.Play("beep", 0.5f, true); yield return Wait(0.12f); SidAudio.Play("beep", 0.5f, true);
            readerScreen.color = SidUI.Hex("#9BD8A6"); readerT.text = "OK";
            Sparkle(reader.pos + new Vector2(0, -20), 36, 5);
            yield return Wait(0.3f);
            cardImg.gameObject.SetActive(false);
            yield return Move(reader, ReaderAt, 0, 0.3f);
            Learn(Act.Card);
            yield return Paid();
            busy = false;
            Refresh();
        }

        IEnumerator NoteDown()
        {
            note.rt.gameObject.SetActive(true);
            noteT.text = ticket.note.ToString();
            note.img.color = NoteTint(ticket.note);
            note.pos = PortraitAt + new Vector2(0, 60); note.Sync();
            note.rt.SetAsLastSibling();
            SetDrawer(1, true);
            yield return Move(note, note.home, -4, 0.4f);
            SidAudio.Play("paper", 0.4f, true);
        }

        IEnumerator NoteIn()
        {
            busy = true;
            yield return Move(note, TillAt + new Vector2(0, -10), 0, 0.3f);
            SidAudio.Play("coin", 0.5f, true);
            yield return Fade(note.rt, 0.2f);
            note.rt.gameObject.SetActive(false);
            var ncg = note.rt.GetComponent<CanvasGroup>(); if (ncg) ncg.alpha = 1;
            noteIn = true;
            Learn(Act.Note);
            if (due <= 0)
            {
                toast.Good("Exactly right, no change!");
                yield return Paid();
            }
            else
            {
                ScreenSay("CHANGE", due.ToString());
                changeRt.gameObject.SetActive(true);
                UpdateChange();
            }
            busy = false;
            Refresh();
        }

        void UpdateChange()
        {
            if (!changeRt) return;
            changeT.text = given + " of " + due + " in the dish";
        }

        void Give(int i)
        {
            int v = TillValues[i];
            if (given + v > due) { Nudge(cash[i], Act.Change, null); return; }
            given += v;
            SidAudio.Play("coin", 0.45f, true);
            // a coin (or a note) flies to the dish
            var from = DrawerStage(cash[i].pos);
            var img = ArcUI.Img(scene, IsCoin(v) ? SidCheckoutArt.Get(v == 10 ? "coin_silver" : "coin") : SidCheckoutArt.Get("note"), IsCoin(v) ? Color.white : NoteTint(v), 0, 0, IsCoin(v) ? 40 : 70, 40, false);
            img.raycastTarget = false;
            int n = dishCoins.Count;
            var to = DishAt + new Vector2(-34 + (n % 5) * 17, -6 - (n / 5) * 6);
            StartCoroutine(Fly(img.rectTransform, from, to, 0.32f));
            dishCoins.Add(img.gameObject);
            Bump(cash[i].rt, 1.1f);
            UpdateChange(); Bump(changeRt, 1.1f);
            ScreenSay("CHANGE", (due - given).ToString());
            idle = 0;
            if (given == due) StartCoroutine(ChangeDone());
        }

        Vector2 DrawerStage(Vector2 local) => new Vector2(DrawerX + local.x, -drawerRt.anchoredPosition.y + local.y);

        IEnumerator Fly(RectTransform rt, Vector2 from, Vector2 to, float secs)
        {
            for (float e = 0; e < secs && rt; e += Dt)
            {
                float k = 1 - Mathf.Pow(1 - e / secs, 3);
                var p = Vector2.Lerp(from, to, k) + new Vector2(0, -Mathf.Sin(k * Mathf.PI) * 60);
                rt.CC(p.x, p.y, rt.sizeDelta.x, rt.sizeDelta.y);
                yield return null;
            }
            if (rt) rt.CC(to.x, to.y, rt.sizeDelta.x, rt.sizeDelta.y);
        }

        IEnumerator ChangeDone()
        {
            busy = true;
            yield return Wait(0.4f);
            Learn(Act.Change);
            toast.Good("Right change: " + due + "!");
            Sparkle(DishAt + new Vector2(0, -10), 40, 5);
            // the customer takes it
            foreach (var g in dishCoins) if (g) StartCoroutine(FadeOut(g, 0.35f));
            dishCoins.Clear();
            changeRt.gameObject.SetActive(false);
            yield return Paid();
            busy = false;
            Refresh();
        }

        IEnumerator FadeOut(GameObject g, float secs)
        {
            var cg = g.GetComponent<CanvasGroup>() ?? g.AddComponent<CanvasGroup>();
            for (float e = 0; e < secs && g; e += Dt) { cg.alpha = 1 - e / secs; yield return null; }
            if (g) Destroy(g);
        }

        IEnumerator Fade(RectTransform rt, float secs)
        {
            var cg = rt.GetComponent<CanvasGroup>() ?? rt.gameObject.AddComponent<CanvasGroup>();
            for (float e = 0; e < secs; e += Dt) { cg.alpha = 1 - e / secs; yield return null; }
            cg.alpha = 0;
        }

        /// <summary>Paid: the drawer closes, the receipt prints (and drops into the bag, if there is one).</summary>
        IEnumerator Paid()
        {
            paid = true;
            SetDrawer(0, true);
            ScreenSay("Thank you!", ticket.Total.ToString());
            SidAudio.Play("chime_soft", 0.45f, true);
            receipt.rt.gameObject.SetActive(true);
            receipt.rt.SetAsLastSibling();
            SidAudio.Play("paper", 0.45f, true);
            for (float e = 0, secs = 0.5f; e < secs; e += Dt)
            {
                float sy = Mathf.Lerp(0.1f, 1, e / secs);
                receipt.rt.localScale = new Vector3(1, sy, 1);
                receipt.pos = PrinterAt + new Vector2(0, 75 * sy); receipt.Sync();
                yield return null;
            }
            receipt.rt.localScale = Vector3.one;
            receipt.home = receipt.pos = PrinterAt + new Vector2(0, 75); receipt.Sync();
            if (HasBag)
            {
                yield return Wait(0.2f);
                yield return Move(receipt, BagAt + new Vector2(30, -96), 8, 0.3f);
                receipt.rt.SetParent(bag.rt, true);
                receipt.rt.SetSiblingIndex(bagFront.GetSiblingIndex());
                receipt.rt.anchoredPosition = BagLocal(BagAt + new Vector2(30, -70));
                receipt.rt.localScale = Vector3.one * 0.7f;
                SidAudio.Play("place", 0.4f, true);
            }
        }

        /// <summary>The till's drawer slides out (1) or back in (0).</summary>
        void SetDrawer(float open, bool animate = false)
        {
            if (!drawerRt) return;
            if (animate && running) { StartCoroutine(DrawerTo(open)); return; }
            drawerRt.anchoredPosition = new Vector2(DrawerX, -Mathf.Lerp(H + 10, DrawerOpenY, open));
        }

        IEnumerator DrawerTo(float open)
        {
            float a = -drawerRt.anchoredPosition.y, b = Mathf.Lerp(H + 10, DrawerOpenY, open);
            if (open > 0) { drawerRt.SetAsLastSibling(); handRt.SetAsLastSibling(); SidAudio.Play("place", 0.4f, true); }
            for (float e = 0, secs = 0.35f; e < secs; e += Dt)
            {
                float k = 1 - Mathf.Pow(1 - e / secs, 3);
                drawerRt.anchoredPosition = new Vector2(DrawerX, -Mathf.Lerp(a, b, k));
                yield return null;
            }
            drawerRt.anchoredPosition = new Vector2(DrawerX, -b);
        }

        IEnumerator HandOver()
        {
            busy = true;
            var t = HandThing;
            t.rt.SetAsLastSibling();
            Vector2 a = t.pos; float s0 = t.rt.localScale.x;
            for (float e = 0, secs = 0.35f; e < secs; e += Dt)
            {
                float k = 1 - Mathf.Pow(1 - e / secs, 3);
                t.pos = Vector2.Lerp(a, Handover, k); t.rt.localScale = Vector3.one * Mathf.Lerp(s0, t == bag ? 0.82f : 1f, k); t.Sync();
                yield return null;
            }
            t.pos = Handover; t.Sync();
            SidAudio.Play("place", 0.7f, true);
            handed = true;
            Learn(Act.Hand);
            StartCoroutine(Served(t));
        }

        IEnumerator Move(Thing t, Vector2 to, float rot, float secs)
        {
            Vector2 a = t.pos; float r0 = t.rot;
            for (float e = 0; e < secs; e += Dt)
            {
                float k = 1 - Mathf.Pow(1 - e / secs, 3);
                t.pos = Vector2.LerpUnclamped(a, to, k); t.rot = Mathf.LerpAngle(r0, rot, k); t.Sync();
                yield return null;
            }
            t.pos = to; t.rot = rot; t.Sync();
        }

        static float Dt => Mathf.Min(Time.unscaledDeltaTime, 0.05f);
        IEnumerator Wait(float s) { for (float e = 0; e < s; e += Dt) yield return null; }

        // ---- little effects
        void Sparkle(Vector2 at, float spread, int n = 6)
        {
            for (int i = 0; i < n; i++)
            {
                float a = i * Mathf.PI * 2 / n + UnityEngine.Random.value;
                var s = ArcUI.Img(scene, ChoreArt.Sparkle(), new Color(1, 0.97f, 0.8f), 0, 0, 30, 30, false);
                s.rectTransform.CC(at.x + Mathf.Cos(a) * spread, at.y + Mathf.Sin(a) * spread * 0.6f, 30, 30);
                s.raycastTarget = false;
                ArcFx.Pop(s, 0.3f, i * 0.04f); ArcFx.Life(s, 0.9f, 0.4f).spin = 90;
            }
        }

        void Pop(string text, Vector2 at, Color c)
        {
            var chip = ArcUI.Panel(scene, c, 0, 0, 90, 44, SidUI.Pill, "Pop");
            chip.rectTransform.CC(at.x, at.y, 90, 44); chip.raycastTarget = false;
            var t = ArcUI.Txt(chip.transform, text, 26, ArcUI.Display, Color.white, TextAnchor.MiddleCenter, 0, 0, 90, 44); t.raycastTarget = false;
            ArcFx.Pop(chip, 0.25f); var fx = ArcFx.Life(chip, 0.9f, 0.4f); fx.drift = new Vector2(0, 60);
        }

        /// <summary>Nothing on the counter takes the pointer but the counter itself (texts would swallow presses).</summary>
        void NoRays()
        {
            if (!scene) return;
            foreach (var g in scene.GetComponentsInChildren<Graphic>(true)) g.raycastTarget = false;
        }

        void Bump(Component c, float amount = 1.12f) { if (c && running) StartCoroutine(BumpCo(c.transform, amount)); }
        IEnumerator BumpCo(Transform t, float amount)
        {
            for (float e = 0, secs = 0.28f; e < secs && t; e += Dt)
            {
                float k = e / secs;
                t.localScale = Vector3.one * Mathf.Lerp(1, amount, Mathf.Sin(k * Mathf.PI));
                yield return null;
            }
            if (t) t.localScale = Vector3.one;
        }

        IEnumerator SlideIn()
        {
            var home = new Vector2(CustomerAt.x, -CustomerAt.y);
            var g = customerRt.GetComponent<CanvasGroup>() ?? customerRt.gameObject.AddComponent<CanvasGroup>();
            bubbleRt.localScale = Vector3.zero;
            for (float e = 0, secs = 0.45f; e < secs; e += Dt)
            {
                float k = 1 - Mathf.Pow(1 - e / secs, 3);
                customerRt.anchoredPosition = home + new Vector2(260 * (1 - k), 0); g.alpha = k;
                yield return null;
            }
            customerRt.anchoredPosition = home; g.alpha = 1;
            bubbleRt.localScale = Vector3.one; Bump(bubbleRt, 1.15f);
        }

        // ================================================================== served
        IEnumerator Served(Thing given)
        {
            serving = true; busy = true;
            ArcUI.SetBar(meterFill, 1);
            Refresh();
            coachRt.gameObject.SetActive(false);
            HideHand();
            int stars = Stars;
            int pay = SidJobCashier.I ? SidJobCashier.I.OrderServed() : 0;
            int tip = pay > 0 && !ticket.player ? SidJobs.Tip(SidJob.Cashier, TipFor(stars), "Tip from " + ticket.who) : 0;
            lastStars = stars; lastPay = pay; lastTip = tip;
            var s = SidSave.State;
            bool first = s != null && !s.Flag("checkout_first");
            if (s != null) s.SetFlag("checkout_first");
            perfectRun = stars == 3 ? perfectRun + 1 : 0;
            RefreshChips();
            Bump(servedT); Bump(coinsT);

            string say = stars == 3 ? (tip > 0 ? "Wonderful! A little tip for you." : "Wonderful, thank you!") : stars == 2 ? "Lovely, thanks!" : "Thanks. That took a while!";
            bubbleT.text = say; Bump(bubbleRt); Bump(customerRt, 1.08f);
            moodRt.gameObject.SetActive(false); queueRt.gameObject.SetActive(false);
            SidAudio.Play("success", 0.6f, true);
            var starRow = ArcUI.Stars(scene, stars, 3, PortraitAt.x, PortraitAt.y + 92, 54, true);
            for (int i = 0; i < stars; i++) Later(0.5f + i * 0.28f, () => SidAudio.Play("pop", 0.5f, true));
            for (int i = 0; i < 5; i++)
            {
                var h = ArcUI.Img(scene, SidArcadeArt.Icon("heart"), SidUI.Hex("#F08A9A"), 0, 0, 34, 34, true);
                h.rectTransform.CC(PortraitAt.x - 90 + i * 45, PortraitAt.y + 20, 32, 32);
                ArcFx.Pop(h, 0.3f, i * 0.08f); var fx = ArcFx.Life(h, 1.6f, 0.5f); fx.drift = new Vector2(UnityEngine.Random.Range(-20, 20), 120);
            }
            if (pay > 0 || ticket.player)
            {
                var chip = ArcUI.Panel(scene, ArcUI.Gold, 0, 0, 170, 56, SidUI.Pill, "Pay");
                chip.rectTransform.CC(Handover.x, 590, 170, 56);
                ArcUI.Icon(chip.transform, "coin", SidUI.Hex("#5A3A0A"), 34, 28, 34);
                ArcUI.Txt(chip.transform, pay > 0 ? "+" + pay : "Done", 28, ArcUI.Display, SidUI.Hex("#5A3A0A"), TextAnchor.MiddleCenter, 54, 0, 110, 56);
                ArcFx.Pop(chip, 0.3f); var fx = ArcFx.Life(chip, 1.8f, 0.5f); fx.drift = new Vector2(0, 70);
                SidAudio.Play("coin", 0.7f, true);
            }
            if (tip > 0)
            {
                var tc = ArcUI.Panel(scene, ArcUI.Good, 0, 0, 170, 50, SidUI.Pill, "Tip");
                tc.rectTransform.CC(Handover.x, 648, 170, 50);
                ArcUI.Txt(tc.transform, "+" + tip + " tip", 26, ArcUI.Display, Color.white, TextAnchor.MiddleCenter, 0, 0, 170, 50);
                ArcFx.Pop(tc, 0.3f, 0.2f); var fx = ArcFx.Life(tc, 1.9f, 0.5f); fx.drift = new Vector2(0, 60);
                Later(0.25f, () => SidAudio.Play("coin", 0.6f, true));
            }
            string praise = first ? "Your first checkout! You're a natural." : perfectRun >= 3 && perfectRun % 3 == 0 ? perfectRun + " perfect checkouts in a row!" : stars == 3 ? "Perfect!" : stars == 2 ? "Lovely!" : "Done!";
            toast.Show(praise, ArcUI.Good, 2.2f);
            if (first || (perfectRun >= 3 && perfectRun % 3 == 0)) ArcUI.Confetti(stage, 50);
            NoRays();
            SetHint(first ? "That's a checkout! Every customer pays for the job, and happy customers tip."
                : tip > 0 ? "Checked out, with a " + tip + " coin tip! The next customer is on their way." : "Checked out! The next customer is on their way.");
            yield return Wait(1.9f);

            // they leave with their bag
            var from = new Vector2(CustomerAt.x, -CustomerAt.y);
            var g = customerRt.GetComponent<CanvasGroup>() ?? customerRt.gameObject.AddComponent<CanvasGroup>();
            var gone = given.rt.GetComponent<CanvasGroup>() ?? given.rt.gameObject.AddComponent<CanvasGroup>();
            for (float e = 0, secs = 0.45f; e < secs; e += Dt)
            {
                float k = e / secs;
                customerRt.anchoredPosition = from + new Vector2(300 * k * k, 0);
                g.alpha = 1 - k; gone.alpha = 1 - k;
                yield return null;
            }
            customerRt.anchoredPosition = from; g.alpha = 1;
            if (starRow) Destroy(starRow.gameObject);
            // the bag goes with them: a new one on the stand; a handed receipt goes back to the printer, hidden
            if (given == receipt) { receipt.rt.gameObject.SetActive(false); gone.alpha = 1; }
            else
            {
                if (receipt.rt.parent == bag.rt) { receipt.rt.SetParent(scene, true); receipt.rt.gameObject.SetActive(false); }
                gone.alpha = 1;
            }
            Waiting();
            waitPoll = 0.6f;
        }

        readonly List<(float at, Action a)> timers = new List<(float, Action)>();
        void Later(float s, Action a) => timers.Add((Time.unscaledTime + s, a));

        // ================================================================== guidance
        void Guide(float dt)
        {
            var need = Needed();
            foreach (var t in GuideThings()) if (t != null && t.glow) SetA(t.glow, 0);
            if (need == null || busy || dragging || modal || serving) { HideHand(); return; }
            idle += dt;
            float pulse = 0.5f + Mathf.Sin(Time.unscaledTime * 5) * 0.5f;
            bool glow = learning || idle > 3.5f, wiggle = idle > 6, hand = learning ? idle > 0.6f : idle > 9;
            if (glow && need.glow) { SetA(need.glow, 0.35f + pulse * 0.45f); need.glow.rectTransform.localScale = Vector3.one * (1 + pulse * 0.08f); }
            if (wiggle && (wiggleClock -= dt) <= 0) { wiggleClock = 2.4f; ArcFx.Shake(need.rt, 0.35f); }
            if (hand) ShowHand(need, dt); else HideHand();
            if (idle > 6 && idle - dt <= 6) { var a = Doing(out var l); if (a != Act.Wait) SetHint(HintFor(a, l), true); }
        }

        IEnumerable<Thing> GuideThings()
        {
            foreach (var l in lines) yield return l.thing;
            foreach (var c in cash) yield return c;
            yield return tissue; yield return stamp; yield return reader; yield return note; yield return bag; yield return receipt;
        }

        static void SetA(Image i, float a) { var c = i.color; c.a = a; i.color = c; }

        void Patience(float dt)
        {
            if (ticket == null || serving || modal || (coachRt && coachRt.gameObject.activeSelf)) return;
            waited += dt;
            int lost = waited > patience * 2 ? 2 : waited > patience ? 1 : 0;
            if (lost > lostTime)
            {
                lostTime = lost;
                toast.Show(ticket.who + " has been waiting a while: one star less.", ArcUI.Warn, 2.4f);
                SidAudio.Play("bonk", 0.2f, true);
                UpdateMood(true);
            }
            bool risk = lostTime < 2 && Stars > 1 && patience * (lostTime + 1) - waited < 12;
            int at = Stars - 1;
            for (int i = 0; i < 3; i++)
            {
                var c = moodStars[i].color;
                c.a = risk && i == at ? 0.45f + 0.55f * Mathf.Abs(Mathf.Sin(Time.unscaledTime * 5)) : 1;
                moodStars[i].color = c;
            }
        }

        void UpdateMood(bool bump)
        {
            if (!moodRt) return;
            moodRt.gameObject.SetActive(ticket != null);
            int st = Stars;
            for (int i = 0; i < 3; i++) moodStars[i].color = i < st ? ArcUI.Gold : SidUI.Hex("#E3D6C3");
            bool tips = ticket != null && !ticket.player;
            moodT.text = !tips ? (st == 3 ? "Happy" : st == 2 ? "Okay" : "Waiting…") : TipFor(st) > 0 ? "+" + TipFor(st) + " tip" : "No tip";
            moodT.color = tips && TipFor(st) > 0 || !tips && st == 3 ? ArcUI.GoldDark : ArcUI.InkSoft;
            if (bump) { Bump(moodRt, 1.18f); ArcFx.Shake(moodRt, 0.3f); }
        }

        Vector2 PosOf(Thing t) => Array.IndexOf(cash, t) >= 0 ? DrawerStage(t.pos) : t.pos;

        void ShowHand(Thing need, float dt)
        {
            handRt.gameObject.SetActive(true);
            handRt.SetAsLastSibling();
            handClock += dt;
            var to = DropAt();
            Vector2 tip; float press;
            var cg = handRt.GetComponent<CanvasGroup>() ?? handRt.gameObject.AddComponent<CanvasGroup>();
            var at = PosOf(need);
            if (to.HasValue)
            {
                float c = handClock % 2.4f;
                var from = at + new Vector2(0, -10);
                if (c < 0.35f) { tip = from; press = c / 0.35f; }
                else if (c < 1.5f) { float k = (c - 0.35f) / 1.15f; k = k * k * (3 - 2 * k); tip = Vector2.Lerp(from, to.Value, k); press = 1; }
                else if (c < 1.8f) { tip = to.Value; press = 1 - (c - 1.5f) / 0.3f; }
                else { tip = to.Value; press = 0; }
                cg.alpha = c > 2.1f ? Mathf.Clamp01((2.4f - c) / 0.3f) : c < 0.15f ? c / 0.15f : 1;
            }
            else
            {
                tip = at;
                float c = handClock % 1.2f;
                press = c < 0.4f ? Mathf.Sin(c / 0.4f * Mathf.PI) : 0;
                cg.alpha = 1;
            }
            float s = 1 - press * 0.12f;
            handRt.localScale = new Vector3(s, s, 1);
            handRt.anchoredPosition = new Vector2(tip.x, -tip.y);
        }

        void HideHand()
        {
            if (handRt && handRt.gameObject.activeSelf) handRt.gameObject.SetActive(false);
            handClock = 0;
        }

        // ================================================================== cards
        /// <summary>How the checkout works: the three kinds of things and the two ways to pay.  The first visit opens with it.</summary>
        void ShowGuideCard(bool welcome)
        {
            CloseModal();
            float w = 1500, h = 780;
            var card = ArcUI.Modal(stage, w, h, out modal, null, "Guide card");
            modalKind = welcome ? "intro" : "guide";
            var face = SidUI.Portrait(SidJobCashier.StaffFace(SidDepartmentStore.StoreId));
            var disc = ArcUI.Panel(card, SidUI.Hex("#F6EBD8"), 50, 36, 110, 110, SidUI.Circle, "Face");
            disc.gameObject.AddComponent<Mask>().showMaskGraphic = true;
            if (face) ArcUI.Img(disc.transform, face, Color.white, 0, 0, 110, 110, true);
            else { var m = SidUI.Monogram(disc.transform, CoachName, 110, SidUI.SoftTint(CoachName)); m.rectTransform.CC(55, 55, 110, 110); }
            ArcUI.Fit(ArcUI.Txt(card, welcome ? "Welcome to the checkout!" : "How the checkout works", 52, ArcUI.Display, ArcUI.Ink, TextAnchor.MiddleLeft, 186, 36, w - 240, 70, "Title"), 26);
            ArcUI.Fit(ArcUI.Txt(card, welcome ? "Hi, I'm Morgan, the head cashier! Swipe each thing over the scanner, pack it the right way, take the payment and hand over the bag. The receipt on the left shows the next step. Happy customers tip!"
                : "Swipe each thing over the scanner, pack it the right way, take the payment and hand over the bag. Quick checkouts earn 3 stars and the best tip.", 25, ArcUI.Body, ArcUI.InkSoft, TextAnchor.UpperLeft, 186, 100, w - 240, 80), 16);
            float cw = 430, gap = 35, x0 = (w - 3 * cw - 2 * gap) / 2;
            var cols = new (string title, string body, string art, bool preview, Color c)[]
            {
                ("Everyday things", "Soap, tea towels, a Dutch oven... Swipe them over the scanner and they drop in the bag.", "goods_soap", false, SidUI.Hex("#8FC59B")),
                ("Fragile things", "Lamps, dish sets and jars stop on the tissue paper: tap it to wrap them, then they go in the bag.", "wrapped", false, SidUI.Hex("#E8A0AA")),
                ("Furniture", "Too big to carry: it comes as an order card. Tap the stamp and it goes in the home delivery box.", "order_card", false, SidUI.Hex("#C46A3E")),
            };
            for (int i = 0; i < cols.Length; i++)
            {
                var d = cols[i]; float x = x0 + i * (cw + gap);
                var col = ArcUI.Panel(card, SidUI.Hex("#FBF1E0"), x, 196, cw, 310, SidUI.RoundLg, "Kind " + i);
                ArcUI.Panel(col.transform, d.c, 0, 0, cw, 12, SidUI.Round, "Band");
                ArcUI.Img(col.transform, SidCheckoutArt.Get(d.art), Color.white, 28, 36, 110, 110, true);
                ArcUI.Fit(ArcUI.Txt(col.transform, d.title, 32, ArcUI.Display, ArcUI.Ink, TextAnchor.MiddleLeft, 152, 56, cw - 165, 70), 18);
                ArcUI.Fit(ArcUI.Txt(col.transform, d.body, 22, ArcUI.Bold, ArcUI.InkSoft, TextAnchor.UpperLeft, 28, 168, cw - 56, 128), 14);
                ArcFx.Pop(col, 0.3f, 0.08f + i * 0.08f);
            }
            float pw = 3 * cw + 2 * gap;
            var strip = ArcUI.Panel(card, SidUI.Hex("#FBF1E0"), x0, 522, pw, 132, SidUI.RoundLg, "Paying");
            ArcUI.Fit(ArcUI.Txt(strip.transform, "Paying", 30, ArcUI.Display, ArcUI.Ink, TextAnchor.MiddleLeft, 28, 12, 220, 44), 18);
            ArcUI.Img(strip.transform, SidCheckoutArt.Get("card_reader"), Color.white, 260, 14, 70, 104, true);
            ArcUI.Fit(ArcUI.Txt(strip.transform, "By card: tap the card reader.", 23, ArcUI.Bold, ArcUI.Ink, TextAnchor.MiddleLeft, 346, 0, 330, 132), 14);
            ArcUI.Img(strip.transform, SidCheckoutArt.Get("coin"), Color.white, 700, 36, 60, 60, true);
            ArcUI.Fit(ArcUI.Txt(strip.transform, "Cash: drag their note into the till, then tap coins and notes to give the change the till shows.", 23, ArcUI.Bold, ArcUI.Ink, TextAnchor.MiddleLeft, 776, 0, pw - 800, 132), 14);
            ArcUI.Fit(ArcUI.Txt(strip.transform, "", 20, ArcUI.Bold, ArcUI.InkSoft, TextAnchor.UpperLeft, 28, 60, 220, 60), 12);
            ArcFx.Pop(strip, 0.3f, 0.34f);
            var go = ArcUI.Btn(card, welcome ? "Open the till!" : "Back to the counter", CloseModal, ArcUI.Look.Sage, w / 2 - 170, h - 98, 340, 76, 30, "play");
            go.name = welcome ? "Button Open the till" : "Button Back";
            SidAudio.Play("paper", 0.5f, true);
        }

        void CloseModal()
        {
            if (modalKind == "intro") SidSave.State?.SetFlag("checkout_intro");
            if (modal) Destroy(modal);
            modal = null; modalKind = null;
        }

        void AskLeave()
        {
            if (!running) return;
            if (modalKind == "leave") return;
            CloseModal();
            var card = ArcUI.Dialog(stage, null, "Leaving the checkout?",
                "You're still on shift: customers keep coming. Take a break and press E at the register to come back, or end your shift.",
                out modal,
                ("Keep going", CloseModal, ArcUI.Look.Sage, null),
                ("Take a break", () => { CloseModal(); Break(); }, ArcUI.Look.Cream, null),
                ("End shift", () => { CloseModal(); Shutdown(); SidJobs.Stop(); }, ArcUI.Look.Coral, null));
            card.name = "Leave card";
            modalKind = "leave";
        }

        void Break()
        {
            Shutdown();
            SidHUD.I?.Toast("You're still on shift at the Department Store. Press E at the register to open the checkout again.", SidUI.Sea, 5);
        }

        bool OnEscape()
        {
            if (!running) return false;
            if (modal) { CloseModal(); return true; }
            AskLeave();
            return true;
        }

        void Shutdown()
        {
            if (!running) return;
            StopAllCoroutines();
            SidGame.EscapeHandlers.Remove(OnEscape);
            Close();
        }

        void OnDestroy() => SidGame.EscapeHandlers.Remove(OnEscape);

        /// <summary>Close the checkout and walk again (the shift goes on).</summary>
        public override void Quit() => Break();

        // ================================================================== every frame
        void Update()
        {
            if (!running) return;
            var cashJob = SidJobCashier.I;
            if (!cashJob || SidJobs.Current != SidJob.Cashier || cashJob.CurrentVenue == null || cashJob.CurrentVenue.id != SidDepartmentStore.StoreId) { Shutdown(); return; }
            var es = EventSystem.current;
            if (es && es.currentSelectedGameObject && !es.currentSelectedGameObject.GetComponent<InputField>()) es.SetSelectedGameObject(null);
            for (int i = 0; i < timers.Count; i++)
                if (Time.unscaledTime >= timers[i].at) { var a = timers[i].a; timers.RemoveAt(i); i--; try { a(); } catch (Exception ex) { Debug.LogException(ex); } }

            float dt = Dt, real = Mathf.Min(Time.unscaledDeltaTime, 0.25f);
            // the belt runs while things roll in
            if (beltRun > 0) { beltRun -= dt; beltOffset = (beltOffset + dt * 160) % 40; if (beltStripes) beltStripes.anchoredPosition = new Vector2(beltOffset - 40, 0); }
            if (ticket == null)
            {
                waitT.text = "Waiting for the next customer" + new string('.', 1 + (int)(Time.unscaledTime * 2) % 3);
                if (!modal && (waitPoll -= dt) <= 0)
                {
                    waitPoll = 0.5f;
                    cashJob.Hurry();
                    var t = cashJob.DeptTake();
                    if (t != null) Arrive(t);
                }
            }
            else
            {
                if (!modal) PointerFrame();
                Patience(real);
                int behind = cashJob.WaitingBehind;
                queueRt.gameObject.SetActive(behind > 0 && !serving);
                if (behind > 0) queueT.text = behind + " more in line";
            }
            Guide(real);
        }

        // ================================================================== automated checks (SidCheckoutAudit)
        internal Act TestAct => Doing();
        internal int TestLines => lines.Count;
        internal int TestNextLine => lines.FindIndex(l => l.state == State.Belt);
        internal bool TestHasBag => HasBag;
        internal string TestState(int i) => i < lines.Count ? lines[i].state.ToString() : "";
        internal Kind TestKind(int i) => lines[i].g.kind;
        internal bool TestScanned(int i) => i < lines.Count && lines[i].scanned;
        internal Ticket TestTicket => ticket;
        internal bool TestPaid => paid;
        internal int TestDue => due;
        internal int TestGiven => given;
        internal int TestStars => Stars;
        internal int TestLastStars => lastStars;
        internal int TestLastTip => lastTip;
        internal int TestLastPay => lastPay;
        internal string TestMood => moodT && moodRt.gameObject.activeInHierarchy ? moodT.text : "";
        internal bool TestBusy => busy || serving || dragging;
        internal bool TestModal => modal;
        internal string TestModalKind => modalKind;
        internal bool TestHand => handRt && handRt.gameObject.activeInHierarchy;
        internal bool TestGlow { get { var n = Needed(); return n != null && n.glow && n.glow.color.a > 0.2f; } }
        internal bool TestCoach => coachRt && coachRt.gameObject.activeInHierarchy;
        internal string TestHint => hintT ? hintT.text : "";
        internal string TestToast => toast?.Last;
        internal string TestTill => (screenTop ? screenTop.text : "") + " " + (screenBig ? screenBig.text : "");
        internal bool TestWaiting => ticket == null;
        internal string TestCustomer => ticket?.who;
        internal bool TestInBag(int i) => i < lines.Count && lines[i].state == State.Done && lines[i].thing.rt.parent == bag.rt;
        internal bool TestInCrate(int i) => i < lines.Count && lines[i].state == State.Done && inCrate.Contains(lines[i].thing.rt.gameObject);
        internal bool TestReceiptInBag => receipt.rt.parent == bag.rt;
        internal void TestAge(float seconds) { waited = seconds; }
        internal float TestPatience => patience;

        /// <summary>Where something is on the screen, for a pointer: "item0".."item3", "scanner", "tissue", "stamp", "reader",
        /// "note", "till" (the open drawer), "coin1", "coin2", "coin5", "coin10", "coin20", "dish", "bag", "receipt",
        /// "handover", "drop" (where the current step's thing goes), "next" (the thing the current step needs).</summary>
        internal Vector2 TestScreen(string what)
        {
            Vector2 p;
            if (what.StartsWith("item") && int.TryParse(what.Substring(4), out int i) && i < lines.Count) p = lines[i].thing.pos;
            else if (what.StartsWith("coin") && int.TryParse(what.Substring(4), out int v) && Array.IndexOf(TillValues, v) >= 0) p = DrawerStage(cash[Array.IndexOf(TillValues, v)].pos);
            else switch (what)
            {
                case "scanner": p = ScanAt; break;
                case "tissue": p = TissueAt; break;
                case "stamp": p = stamp.pos; break;
                case "reader": p = reader.pos; break;
                case "note": p = note.pos; break;
                case "till": p = TillAt; break;
                case "dish": p = DishAt; break;
                case "bag": p = bag.pos + new Vector2(0, 20); break;
                case "receipt": p = receipt.pos; break;
                case "handover": p = Handover; break;
                case "next": { var n = Needed(); p = n != null ? PosOf(n) : ScanAt; break; }
                default: p = DropAt() ?? ScanAt; break;
            }
            return StageToScreen(p);
        }

        internal Vector2 StageToScreen(Vector2 p)
        {
            var world = clip.TransformPoint(new Vector3(clip.rect.xMin + p.x / W * clip.rect.width, clip.rect.yMax - p.y / H * clip.rect.height, 0));
            return RectTransformUtility.WorldToScreenPoint(CanvasCamera, world);
        }

        internal void TestPointer(Vector2 screenPos, bool held) { testing = true; testScreen = screenPos; testHeld = held; }
        internal void TestPointerOff() { testing = false; testHeld = false; }

        /// <summary>The current customer buys these instead (goods names or ids), paying cash with this note (0: by card).</summary>
        internal void TestOrder(string[] goods, int cashNote = 0)
        {
            if (ticket == null) return;
            StopAllCoroutines(); busy = false; dragging = false; grabbed = null; grabbedLine = null;
            ticket.items.Clear();
            foreach (var n in goods) { var g = FindGoods(n); if (g != null) ticket.items.Add((g, g.price)); }
            ticket.prepaid = false; ticket.cash = cashNote > 0; ticket.note = cashNote;
            foreach (var l in lines) if (l.thing != null && l.thing.rt) Destroy(l.thing.rt.gameObject);
            lines.Clear(); ClearCrate();
            foreach (Transform ch in bag.rt) if (ch != bagBack && ch != bagFront && ch != bag.glow.transform && ch != receipt.rt) Destroy(ch.gameObject);
            if (receipt.rt.parent == bag.rt) receipt.rt.SetParent(scene, true);
            receipt.rt.gameObject.SetActive(false);
            ResetPayment();
            bubbleRt.localScale = Vector3.one; customerRt.localScale = Vector3.one; customerRt.anchoredPosition = new Vector2(CustomerAt.x, -CustomerAt.y);
            var cg = customerRt.GetComponent<CanvasGroup>(); if (cg) cg.alpha = 1;
            var t = ticket; ticket = null;
            Arrive(t);
        }
        internal Button TestButton(string name) => modal ? modal.GetComponentsInChildren<Button>().FirstOrDefault(b => b.name == name) : null;
        internal Button TestTopButton(string name) => screen ? screen.GetComponentsInChildren<Button>().FirstOrDefault(b => b.name == name) : null;
    }
}
