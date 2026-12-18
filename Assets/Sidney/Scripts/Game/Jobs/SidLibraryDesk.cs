using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace SidneyHarbor.Game
{
    /// <summary>Pictures of the library desk (Resources/LibraryDesk, made by Tools/art_scripts/art/make_library_desk.py) as
    /// UI sprites; the stamp and its pad come from the checkout's pictures, the hand from the coffee bar's.</summary>
    public static class SidLibraryDeskArt
    {
        static readonly Dictionary<string, Sprite> cache = new Dictionary<string, Sprite>();
        public static Sprite Get(string name)
        {
            if (name == "stamp" || name == "stamp_pad") return SidCheckoutArt.Get(name);
            if (name == "hand") return SidCoffeeArt.Get("hand");
            string path = "LibraryDesk/" + name;
            if (cache.TryGetValue(path, out var s) && s) return s;
            s = Resources.Load<Sprite>(path);
            if (!s) { var t = Resources.Load<Texture2D>(path); if (t) s = Sprite.Create(t, new Rect(0, 0, t.width, t.height), new Vector2(0.5f, 0.5f), 100); }
            if (!s) { Debug.LogWarning("Library desk art missing: " + path); s = SidArcadeArt.Blank; }
            return cache[path] = s;
        }
    }

    /// <summary>The librarian's screen at the Sidney Library's circulation desk: the library's cashier job
    /// (SidJobCashier, venue "library") opens it instead of the plain E-to-process desk.  The patron shows in the archway
    /// on the right and comes with one or two requests, each done its own way:
    /// <list type="bullet">
    /// <item><b>Borrow</b> and <b>Renew</b>: scan their library card and the book with the scanner wand (drag the wand
    /// onto them), tap the date stamp (the book opens and its due-date slip is stamped), hand the book over.</item>
    /// <item><b>Return</b>: scan the book in, then sort it onto the returns cart: the shelf with the same colour as the
    /// sticker on its cover (Stories, Crafts, Nature &amp; Sea).</item>
    /// <item><b>Pick up a hold</b>: find the book with the patron's name slip on the holds shelf, then card, scan, stamp,
    /// hand over.</item>
    /// <item><b>A new library card</b>: feed a blank card from the stack into the card printer (it prints their name and
    /// photo), hand it over.</item>
    /// </list>
    /// The library slip on the left lists every step and lights the next; the hint line says it in words; idling makes the
    /// next thing glow, wiggle, then a hand shows the move, and Rowan (the head librarian) explains each new kind of step
    /// the first time.  Stars and patience work as at the coffee bar (<see cref="SidCoffeeBar"/>), and happy patrons
    /// earn the library's bonus (paid like a tip).  Exit asks: keep going, take a break or end the shift.</summary>
    public sealed class SidLibraryDesk : SidMini
    {
        public const float SW = 1920, SH = 1080, W = 1840, H = 850;
        const float StageX = 40, StageY = 208;
        public const string CoachName = "Rowan";

        // ================================================================== the books and the requests
        public enum Genre { Stories, Crafts, Nature }
        public static readonly string[] GenreNames = { "Stories", "Crafts", "Nature & Sea" };
        public static readonly string[] GenreHex = { "#E98B73", "#7DB08A", "#6FA3D1" };
        public static Color GenreColor(Genre g) => SidUI.Hex(GenreHex[(int)g]);

        public sealed class Book
        {
            public string key, title; public Genre genre; public string hex;
            public Sprite Cover => SidLibraryDeskArt.Get("book_" + key);
        }

        public static readonly Book[] Books =
        {
            new Book { key = "quilt", title = "The Tidal Quilt", genre = Genre.Crafts, hex = "#7FBFB3" },
            new Book { key = "lights", title = "Harbour Lights at Dusk", genre = Genre.Stories, hex = "#4B5785" },
            new Book { key = "knots", title = "Knots and Nets", genre = Genre.Nature, hex = "#6FA3D1" },
            new Book { key = "peas", title = "A Year of Sweet Peas", genre = Genre.Nature, hex = "#F2B8C6" },
            new Book { key = "cat", title = "The Lighthouse Keeper's Cat", genre = Genre.Stories, hex = "#F2C46D" },
            new Book { key = "stitches", title = "Stitches in Time", genre = Genre.Crafts, hex = "#B49AD8" },
            new Book { key = "pools", title = "Tide Pools of the Saanich Shore", genre = Genre.Nature, hex = "#5FB3B3" },
            new Book { key = "picnic", title = "The Picnic on Pier Street", genre = Genre.Stories, hex = "#E98B73" },
            new Book { key = "patch", title = "Patchwork for Beginners", genre = Genre.Crafts, hex = "#D9B44A" },
        };
        public static Book FindBook(string title)
            => string.IsNullOrEmpty(title) ? null : Books.FirstOrDefault(b => string.Equals(b.title, title.Trim(), StringComparison.OrdinalIgnoreCase) || b.key == title.Trim());

        public enum Kind { Borrow, Return, Renew, Hold, NewCard }
        static readonly string[] KindPrefix = { "Borrow: ", "Return: ", "Renew: ", "Pick up: ", "" };
        public const string NewCardRequest = "Library card";

        public sealed class Request
        {
            public Kind kind; public Book book;
            public string Name => kind == Kind.NewCard ? NewCardRequest : KindPrefix[(int)kind] + book.title;
            public bool Lends => kind == Kind.Borrow || kind == Kind.Renew || kind == Kind.Hold;
        }

        /// <summary>A request from its name ("Borrow: The Tidal Quilt", "Library card"; a player's "Borrow a book" or "Return
        /// a book" gets a book from the random numbers given), or null.</summary>
        public static Request Parse(string name, System.Random rng)
        {
            if (string.IsNullOrEmpty(name)) return null;
            if (name.StartsWith(NewCardRequest, StringComparison.OrdinalIgnoreCase)) return new Request { kind = Kind.NewCard };
            if (name.StartsWith("Borrow a", StringComparison.OrdinalIgnoreCase)) return new Request { kind = Kind.Borrow, book = Books[rng.Next(Books.Length)] };
            if (name.StartsWith("Return a", StringComparison.OrdinalIgnoreCase)) return new Request { kind = Kind.Return, book = Books[rng.Next(Books.Length)] };
            for (int k = 0; k < 4; k++)
                if (name.StartsWith(KindPrefix[k], StringComparison.OrdinalIgnoreCase))
                {
                    var b = FindBook(name.Substring(KindPrefix[k].Length)) ?? Books[rng.Next(Books.Length)];
                    return new Request { kind = (Kind)k, book = b };
                }
            if (name.StartsWith("Reserve: ", StringComparison.OrdinalIgnoreCase)) return new Request { kind = Kind.Hold, book = FindBook(name.Substring(9)) ?? Books[0] };
            return null;
        }

        /// <summary>A townsperson's requests (one, sometimes two: borrowing, returning, renewing, picking up a hold, now and
        /// then a new library card, which comes alone), the same on every machine for the same random numbers.</summary>
        public static List<(string name, int price)> Basket(System.Random rng)
        {
            var list = new List<(string, int)>();
            var used = new HashSet<Book>();
            int n = rng.NextDouble() < 0.3 ? 2 : 1;
            for (int i = 0; i < n; i++)
            {
                double r = rng.NextDouble();
                var kind = r < 0.36 ? Kind.Borrow : r < 0.66 ? Kind.Return : r < 0.78 ? Kind.Renew : r < 0.92 ? Kind.Hold : Kind.NewCard;
                if (kind == Kind.NewCard)
                {
                    if (i == 0) { list.Add((NewCardRequest, 0)); break; }
                    kind = Kind.Borrow;
                }
                Book b; int guard = 0;
                do b = Books[rng.Next(Books.Length)]; while (used.Contains(b) && guard++ < 10);
                used.Add(b);
                list.Add((new Request { kind = kind, book = b }.Name, 0));
            }
            return list;
        }

        /// <summary>One patron at the desk (SidJobCashier.LibTake).</summary>
        public sealed class Ticket
        {
            public string who, face; public bool player; public uint serial;
            public readonly List<Request> requests = new List<Request>();
            /// <summary>Names on the other books waiting on the holds shelf.</summary>
            public string[] others = { "Ruby", "Felix", "Clara" };
        }

        // ================================================================== how happy the patron is
        public static int BonusFor(int stars) => SidCoffeeBar.TipFor(stars);
        public static float PatienceFor(int steps) => 20 + 8 * steps;

        // ================================================================== state
        public static SidLibraryDesk Current => Active as SidLibraryDesk;
        public static bool IsOpen => Current;

        public enum Act { Wait, Card, Scan, Stamp, Hand, Sort, Find, Print }

        sealed class Step { public Act act; public int req; public bool done; public Image dot, row, check; public Text num, label; }

        sealed class Thing
        {
            public string name; public RectTransform rt; public Image img; public Vector2 home, pos, size; public float rot;
            public Rect hit;                    // relative to the centre
            public Image glow;
            public bool Contains(Vector2 p) => hit.Contains(p - pos);
            public void Sync() { if (!rt) return; rt.anchoredPosition = new Vector2(pos.x, -pos.y); rt.localRotation = Quaternion.Euler(0, 0, -rot); }
        }

        /// <summary>A request in progress: its book on the desk (or on the holds shelf), stamped, scanned.</summary>
        sealed class Job { public Request r; public Thing book; public bool onShelf, gone; public int mat; }

        RectTransform screen, stage, scene, clip;
        ArcPointer input;
        Text hintT, stepT, servedT, coinsT;
        Image stepDot, meterFill;
        ArcToast toast;
        GameObject modal; string modalKind;
        Ticket ticket;
        readonly List<Job> jobs = new List<Job>();
        readonly List<Step> steps = new List<Step>();
        int stepIndex;
        bool busy, dragging, pressed, serving;
        Thing grabbed; Vector2 grabOffset, pressAt; float pressTime;
        float idle, wiggleClock, waitPoll, handClock;
        float waited, patience; int lostTime, lastStars, lastBonus, lastPay;
        int perfectRun;
        bool learning;
        int Stars => Mathf.Clamp(3 - lostTime, 1, 3);

        Thing wand, stamp, card, stack, newCard, blank;
        readonly Thing[] holds = new Thing[3];
        readonly Text[] holdNames = new Text[3], holdTitles = new Text[3];
        RectTransform customerRt, bubbleRt, waitNote, coachRt, slipRt, handRt, nameRt, queueRt, moodRt, openBook;
        Text bubbleT, nameT, queueT, coachT, waitT, moodT, screenTop, screenBig, screenLow, cardName;
        Image portrait, cardPhoto;
        readonly Image[] moodStars = new Image[3];
        readonly List<GameObject> onCart = new List<GameObject>();
        readonly int[] cartCount = new int[3];

        // the desk's fixed spots (stage px, centres)
        static readonly Vector2 WandAt = new Vector2(1100, 700), CradleAt = new Vector2(1100, 770), StampAt = new Vector2(1245, 705),
            PadAt = new Vector2(1245, 776), MonitorAt = new Vector2(1300, 466), PrinterAt = new Vector2(500, 640),
            PrinterIn = new Vector2(500, 585), PrinterOut = new Vector2(500, 668), StackAt = new Vector2(500, 772),
            CardAt = new Vector2(650, 745), OpenAt = new Vector2(862, 690), CartAt = new Vector2(1665, 702),
            Handover = new Vector2(1652, 430), BellAt = new Vector2(1772, 468),
            CustomerAt = new Vector2(1505, 40), PortraitAt = new Vector2(1655, 262);
        static readonly Vector2[] Mats = { new Vector2(790, 690), new Vector2(935, 690) };
        static readonly float[] HoldX = { 990, 1080, 1170 };
        const float HoldBase = 330, HoldScale = 0.75f;
        static readonly float[] ShelfTop = { 642, 732, 820 };        // the returns cart's shelves, top to bottom
        const float CartX0 = 1520, CartX1 = 1810, BookW = 120, BookH = 156;
        static Vector2 HoldAt(int i) => new Vector2(HoldX[i], HoldBase - BookH * HoldScale / 2);

        // ================================================================== opening
        public static SidLibraryDesk Open()
        {
            if (Current) return Current;
            if (Active || !SidGame.I) return null;
            var b = new GameObject("Library desk").AddComponent<SidLibraryDesk>();
            b.Show();
            return b;
        }

        void Show()
        {
            SidGame.I.SetMode(SidGame.GameMode.Minigame);
            Active = this;
            var bg = SidUI.Panel(SidUI.RootRT, SidUI.Hex("#232A26"), null, "Library desk screen");
            bg.sprite = null; bg.raycastTarget = true;
            root = ((RectTransform)bg.transform).Fill();
            root.SetAsLastSibling();
            screen = ArcFit.Make(root, new Vector2(SW, SH), "Screen", 2.2f);
            ArcUI.Img(screen, ChoreArt.Gradient(SidUI.Hex("#EEF1E6"), SidUI.Hex("#D9E0CF")), Color.white, 0, 0, SW, SH, false).name = "Wall";
            BuildFrame();
            BuildStage();
            SidGame.EscapeHandlers.Add(OnEscape);
            SidAudio.Play("ui_open", 0.6f, true);
            running = true;
            Waiting();
            var s = SidSave.State;
            if (s != null && !s.Flag("libdesk_intro")) ShowGuideCard(true);
        }

        // ================================================================== the frame: top bar and hint line
        void BuildFrame()
        {
            var bar = ArcUI.Panel(screen, ArcUI.A(SidUI.Hex("#FFF9EE"), 0.96f), 0, 0, SW, 104, null, "Top bar"); bar.sprite = null;
            ArcUI.Panel(screen, SidUI.Hex("#3F6B5C"), 0, 100, SW, 6, null, "Trim").sprite = null;
            var how = ArcUI.Btn(screen, "How to", () => ShowGuideCard(false), ArcUI.Look.Cream, 30, 16, 230, 72, 27, "menu");
            how.name = "Button How to";
            ArcUI.Img(screen, SidLibraryDeskArt.Get("book_quilt"), Color.white, 300, 14, 60, 78, true).name = "Logo";
            ArcUI.Fit(ArcUI.Txt(screen, "Sidney Library · Front Desk", 46, ArcUI.Display, ArcUI.Ink, TextAnchor.MiddleLeft, 382, 12, SW - 720 - 382, 80, "Title"), 26);
            servedT = ArcUI.Chip(screen, "check", "", SW - 690, 24, 190, 56, ArcUI.Good);
            coinsT = ArcUI.Chip(screen, "coin", "", SW - 486, 24, 210, 56, ArcUI.GoldDark);
            var exit = ArcUI.Btn(screen, "Exit", AskLeave, ArcUI.Look.Coral, SW - 250, 16, 220, 72, 27, "cross");
            exit.name = "Button Exit";
            RefreshChips();

            var status = ArcUI.Panel(screen, ArcUI.Card, 40, 118, SW - 80, 74, SidUI.RoundLg, "Status");
            var o = status.gameObject.AddComponent<Outline>(); o.effectColor = ArcUI.Line; o.effectDistance = new Vector2(2, -2);
            stepDot = ArcUI.Panel(status.transform, SidUI.Hex("#3F6B5C"), 14, 9, 56, 56, SidUI.Circle, "Step");
            stepT = ArcUI.Txt(stepDot.transform, "", 28, ArcUI.Display, Color.white, TextAnchor.MiddleCenter, 0, 0, 56, 56);
            hintT = ArcUI.Fit(ArcUI.Txt(status.transform, "", 29, ArcUI.Bold, ArcUI.Ink, TextAnchor.MiddleLeft, 88, 0, SW - 80 - 88 - 380, 74, "Hint"), 16);
            meterFill = ArcUI.Bar(status.transform, SW - 80 - 330, 26, 300, 22, SidUI.Hex("#3F6B5C"), 0, SidUI.Hex("#E3E9DE"));
        }

        void RefreshChips()
        {
            if (servedT) servedT.text = SidJobs.ShiftTasks + " helped";
            if (coinsT) coinsT.text = "+" + SidJobs.ShiftEarned + " coins";
        }

        void SetHint(string text, bool pulse = false)
        {
            if (!hintT) return;
            hintT.text = text ?? "";
            if (pulse) Bump(hintT);
        }

        // ================================================================== the desk
        void BuildStage()
        {
            stage = ArcUI.Box(screen, "Stage", StageX, StageY, W, H);
            ArcUI.Panel(stage, new Color(0, 0, 0, 0.22f), -12, -6, W + 24, H + 26, SidUI.Soft, "Shadow");
            ArcUI.Panel(stage, SidUI.Hex("#FFF7E8"), -8, -8, W + 16, H + 16, SidUI.RoundLg, "Rim");
            var c = ArcUI.Panel(stage, SidUI.Hex("#E6EEE4"), 0, 0, W, H, SidUI.RoundLg, "Scene");
            c.raycastTarget = true;
            c.gameObject.AddComponent<Mask>().showMaskGraphic = true;
            clip = (RectTransform)c.transform;
            scene = ArcUI.Box(clip, "Content", 0, 0, W, H);
            ArcUI.Img(scene, SidLibraryDeskArt.Get("backdrop"), Color.white, 0, 0, W, H, false).name = "Backdrop";
            input = ArcPointer.On(c);
            input.down = uv => OnDown(Vector2.Scale(uv, new Vector2(W, H)));
            toast = new ArcToast(stage, 60);

            BuildCustomer();
            ArcUI.Fit(ArcUI.Txt(scene, "Holds", 26, ArcUI.Display, SidUI.Hex("#FFF6E2"), TextAnchor.MiddleCenter, 1010, 108, 140, 42, "Holds"), 16);
            ArcUI.Img(scene, SidLibraryDeskArt.Get("bell"), Color.white, 0, 0, 70, 56, false).rectTransform.CC(BellAt.x, BellAt.y, 70, 56).name = "Bell";
            // the computer
            ArcUI.Img(scene, SidLibraryDeskArt.Get("monitor"), Color.white, 0, 0, 240, 230, false).rectTransform.CC(MonitorAt.x, MonitorAt.y, 240, 230).name = "Monitor";
            float sx = MonitorAt.x - 120 + 18, sy = MonitorAt.y - 115 + 16;
            screenTop = ArcUI.Fit(ArcUI.Txt(scene, "", 20, ArcUI.Heavy, SidUI.Hex("#9FE3C9"), TextAnchor.MiddleCenter, sx + 6, sy + 8, 192, 30, "Screen top"), 12);
            screenBig = ArcUI.Fit(ArcUI.Txt(scene, "", 34, ArcUI.Display, SidUI.Hex("#DDF7EC"), TextAnchor.MiddleCenter, sx + 6, sy + 38, 192, 56, "Screen big"), 16);
            screenLow = ArcUI.Fit(ArcUI.Txt(scene, "", 19, ArcUI.Bold, SidUI.Hex("#9FE3C9"), TextAnchor.MiddleCenter, sx + 6, sy + 94, 192, 34, "Screen low"), 11);
            // the card printer and its blank cards
            ArcUI.Img(scene, SidLibraryDeskArt.Get("printer"), Color.white, 0, 0, 220, 150, false).rectTransform.CC(PrinterAt.x, PrinterAt.y, 220, 150).name = "Printer";
            stack = Make("Blank cards", "card_stack", StackAt.x, StackAt.y, 150, 64, Rect.MinMaxRect(-76, -34, 76, 34));
            // the wand in its cradle, the date stamp on its pad
            ArcUI.Img(scene, SidLibraryDeskArt.Get("cradle"), Color.white, 0, 0, 100, 46, false).rectTransform.CC(CradleAt.x, CradleAt.y, 100, 46).name = "Cradle";
            wand = Make("Scanner wand", "wand", WandAt.x, WandAt.y, 64, 150, Rect.MinMaxRect(-36, -76, 36, 76));
            ArcUI.Img(scene, SidLibraryDeskArt.Get("stamp_pad"), Color.white, 0, 0, 120, 52, false).rectTransform.CC(PadAt.x, PadAt.y, 120, 52).name = "Stamp pad";
            stamp = Make("Date stamp", "stamp", StampAt.x, StampAt.y, 80, 110, Rect.MinMaxRect(-42, -56, 42, 56));
            // the returns cart: a name tag on each shelf, a book or two already on it
            ArcUI.Img(scene, SidLibraryDeskArt.Get("cart"), Color.white, 0, 0, 290, 280, false).rectTransform.CC(CartAt.x, CartAt.y, 290, 280).name = "Cart";
            for (int i = 0; i < 3; i++)
            {
                var tag = ArcUI.Panel(scene, GenreColor((Genre)i), 0, 0, 118, 30, SidUI.Pill, "Shelf " + GenreNames[i]);
                tag.rectTransform.CC(CartX1 - 72, ShelfTop[i] - 22, 118, 30);
                ArcUI.Fit(ArcUI.Txt(tag.transform, GenreNames[i], 17, ArcUI.Heavy, Color.white, TextAnchor.MiddleCenter, 4, 0, 110, 30), 11);
            }
            // the patron's card (lending), and the card being printed
            var cg = ArcUI.Box(scene, "Library card", 0, 0, 130, 82).CC(CardAt.x, CardAt.y, 130, 82);
            var cimg = ArcUI.Img(cg, SidLibraryDeskArt.Get("card"), Color.white, 0, 0, 130, 82, false); cimg.name = "Art";
            card = new Thing { name = "Library card", rt = cg, img = cimg, size = new Vector2(130, 82), hit = Rect.MinMaxRect(-66, -42, 66, 42), home = CardAt, pos = CardAt };
            card.glow = Glow(cg, 160); card.glow.transform.SetAsFirstSibling();
            ArcUI.Fit(ArcUI.Txt(cg, "SIDNEY LIBRARY", 11, ArcUI.Heavy, Color.white, TextAnchor.MiddleCenter, 0, 1, 130, 18), 8);
            var photo = ArcUI.Panel(cg, SidUI.Hex("#DCE7DE"), 9, 23, 38, 50, SidUI.Round, "Photo");
            photo.gameObject.AddComponent<Mask>().showMaskGraphic = true;
            cardPhoto = ArcUI.Img(photo.transform, null, Color.white, -6, 0, 50, 50, true); cardPhoto.name = "Face";
            cardName = ArcUI.Fit(ArcUI.Txt(cg, "", 15, ArcUI.Heavy, ArcUI.Ink, TextAnchor.MiddleLeft, 54, 28, 72, 26, "Name"), 9);
            cg.gameObject.SetActive(false);
            // the open book (stamping)
            openBook = ArcUI.Box(scene, "Open book", 0, 0, 300, 196).CC(OpenAt.x, OpenAt.y, 300, 196);
            ArcUI.Img(openBook, SidLibraryDeskArt.Get("book_open"), Color.white, 0, 0, 300, 196, false).name = "Art";
            openBook.gameObject.SetActive(false);
            // the holds shelf: three books standing, their name slips up
            for (int i = 0; i < 3; i++) holds[i] = MakeHold(i);

            // the library slip and Rowan's tips
            slipRt = ArcUI.Box(scene, "Slip", 24, 24, 330, 570);
            coachRt = ArcUI.Box(scene, CoachName, 24, 610, 330, 220);
            ArcUI.CardPanel(coachRt, 0, 0, 330, 220, SidUI.Hex("#FFFBF3"), false);
            var face = SidUI.Portrait(SidJobCashier.StaffFace(SidLibrary.StoreId));
            var disc = ArcUI.Panel(coachRt, SidUI.Hex("#E3ECE2"), 16, 16, 76, 76, SidUI.Circle, "Face");
            disc.gameObject.AddComponent<Mask>().showMaskGraphic = true;
            if (face) ArcUI.Img(disc.transform, face, Color.white, 0, 0, 76, 76, true).name = CoachName;
            else { var m = SidUI.Monogram(disc.transform, CoachName, 76, SidUI.SoftTint(CoachName)); m.rectTransform.CC(38, 38, 76, 76); }
            ArcUI.Txt(coachRt, CoachName.ToUpperInvariant() + "'S TIP", 18, ArcUI.Heavy, SidUI.Hex("#3F6B5C"), TextAnchor.MiddleLeft, 106, 22, 210, 28);
            ArcUI.Txt(coachRt, "Head librarian", 18, ArcUI.Bold, ArcUI.InkSoft, TextAnchor.MiddleLeft, 106, 50, 210, 28);
            coachT = ArcUI.Txt(coachRt, "", 21, ArcUI.Bold, ArcUI.Ink, TextAnchor.UpperLeft, 18, 104, 296, 110, "Tip");
            coachT.lineSpacing = 0.95f;
            ArcUI.Fit(coachT, 14); coachT.verticalOverflow = VerticalWrapMode.Truncate;
            coachRt.gameObject.SetActive(false);

            handRt = ArcUI.Img(scene, SidLibraryDeskArt.Get("hand"), Color.white, 0, 0, 96, 122, true).rectTransform;
            handRt.name = "Hand"; handRt.pivot = new Vector2(30f / 110, 1 - 8f / 140); handRt.gameObject.SetActive(false);
            NoRays();
        }

        Thing MakeHold(int i)
        {
            var at = HoldAt(i);
            float w = BookW * HoldScale, h = BookH * HoldScale;
            var g = ArcUI.Box(scene, "Hold " + (i + 1), 0, 0, w, h + 30).CC(at.x, at.y - 15, w, h + 30);
            g.pivot = new Vector2(0.5f, 0.5f);
            var t = new Thing { name = "Hold " + (i + 1), rt = g, size = new Vector2(w, h + 30), hit = Rect.MinMaxRect(-w / 2, -(h + 30) / 2, w / 2, (h + 30) / 2), home = at + new Vector2(0, -15), pos = at + new Vector2(0, -15) };
            t.glow = Glow(g, h * 1.3f);
            var slip = ArcUI.Img(g, SidLibraryDeskArt.Get("slip"), Color.white, w / 2 - 32, 0, 64, 40, false); slip.name = "Slip";
            holdNames[i] = ArcUI.Fit(ArcUI.Txt(g, "", 15, ArcUI.Heavy, ArcUI.Ink, TextAnchor.MiddleCenter, w / 2 - 30, 8, 60, 28, "Name"), 9);
            t.img = ArcUI.Img(g, Books[i].Cover, Color.white, 0, 30, w, h, false); t.img.name = "Cover";
            holdTitles[i] = ArcUI.Txt(g, "", 11, ArcUI.Heavy, ArcUI.Ink, TextAnchor.MiddleCenter, 13, 30 + 17, 64, 31, "Title");
            ArcUI.Fit(holdTitles[i], 7); holdTitles[i].lineSpacing = 0.85f;
            return t;
        }

        Thing Make(string name, string art, float cx, float cy, float w, float h, Rect hit)
        {
            var g = ArcUI.Box(scene, name, 0, 0, w, h).CC(cx, cy, w, h);
            g.pivot = new Vector2(0.5f, 0.5f); g.anchoredPosition = new Vector2(cx, -cy);
            var t = new Thing { name = name, rt = g, size = new Vector2(w, h), hit = hit, home = new Vector2(cx, cy), pos = new Vector2(cx, cy) };
            t.glow = Glow(g, Mathf.Max(w, h) * 1.15f);
            t.img = ArcUI.Img(g, SidLibraryDeskArt.Get(art), Color.white, 0, 0, w, h, false);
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

        /// <summary>A book on the desk: its cover, the title on its label, its section's sticker.</summary>
        Thing MakeBook(Book b, Vector2 at, float scale = 1)
        {
            float w = BookW, h = BookH;
            var g = ArcUI.Box(scene, "Book " + b.title, 0, 0, w, h).CC(at.x, at.y, w, h);
            g.pivot = new Vector2(0.5f, 0.5f);
            var t = new Thing { name = b.title, rt = g, size = new Vector2(w, h), hit = Rect.MinMaxRect(-w / 2, -h / 2, w / 2, h / 2), home = at, pos = at };
            t.glow = Glow(g, h * 1.25f);
            t.img = ArcUI.Img(g, b.Cover, Color.white, 0, 0, w, h, false); t.img.name = "Cover";
            Label(g, b, w);
            g.localScale = Vector3.one * scale;
            return t;
        }

        static void Label(RectTransform g, Book b, float w)
        {
            var tt = ArcUI.Txt(g, b.title, 15, ArcUI.Heavy, ArcUI.Ink, TextAnchor.MiddleCenter, 18, 24, 84, 40, "Title");
            ArcUI.Fit(tt, 8); tt.lineSpacing = 0.85f;
            // the section sticker: a white disc with the section's colour, easy to spot on any cover
            var ring = ArcUI.Panel(g, Color.white, 0, 0, 40, 40, SidUI.Circle, "Sticker");
            ring.rectTransform.CC(w - 24, 130, 40, 40);
            var o = ring.gameObject.AddComponent<Outline>(); o.effectColor = new Color(0.24f, 0.2f, 0.16f, 0.55f); o.effectDistance = new Vector2(1.5f, -1.5f);
            ArcUI.Panel(ring.transform, GenreColor(b.genre), 6, 6, 28, 28, SidUI.Circle, "Colour");
        }

        void BuildCustomer()
        {
            customerRt = ArcUI.Box(scene, "Patron", CustomerAt.x, CustomerAt.y, 300, 370);
            var ring = ArcUI.Panel(customerRt, SidUI.Hex("#FFF7E8"), 0, 0, 204, 204, SidUI.Circle, "Ring");
            ring.rectTransform.CC(150, 222, 204, 204);
            var disc = ArcUI.Panel(customerRt, SidUI.Hex("#E3ECE2"), 0, 0, 186, 186, SidUI.Circle, "Face");
            disc.rectTransform.CC(150, 222, 186, 186);
            disc.gameObject.AddComponent<Mask>().showMaskGraphic = true;
            portrait = ArcUI.Img(disc.transform, null, Color.white, 0, 0, 186, 186, true); portrait.name = "Portrait";
            var mood = ArcUI.Panel(customerRt, SidUI.Hex("#FFFBF3"), 0, 0, 220, 40, SidUI.Pill, "Mood");
            moodRt = mood.rectTransform.CC(150, 330, 220, 40);
            var mo = mood.gameObject.AddComponent<Outline>(); mo.effectColor = ArcUI.Line; mo.effectDistance = new Vector2(2, -2);
            for (int i = 0; i < 3; i++) moodStars[i] = ArcUI.Img(moodRt, SidArcadeArt.Icon("star"), ArcUI.Gold, 12 + i * 28, 7, 26, 26);
            moodT = ArcUI.Fit(ArcUI.Txt(moodRt, "", 19, ArcUI.Heavy, ArcUI.GoldDark, TextAnchor.MiddleCenter, 96, 0, 116, 40, "Bonus"), 11);
            bubbleRt = ArcUI.Box(customerRt, "Bubble", 14, 10, 272, 92);
            ArcUI.Shadow(bubbleRt, 0, 0, 272, 84, 0.18f, 10);
            ArcUI.Panel(bubbleRt, Color.white, 0, 0, 272, 84, SidUI.RoundLg, "Card");
            var tail = ArcUI.Panel(bubbleRt, Color.white, 118, 66, 34, 34, SidUI.Round, "Tail"); tail.rectTransform.localRotation = Quaternion.Euler(0, 0, 45);
            bubbleT = ArcUI.Fit(ArcUI.Txt(bubbleRt, "", 23, ArcUI.Heading, ArcUI.Ink, TextAnchor.MiddleCenter, 12, 0, 248, 84, "Says"), 14);
            nameRt = ArcUI.Panel(scene, SidUI.Hex("#FFFBF3"), 0, 0, 220, 36, SidUI.Pill, "Name").rectTransform.CC(PortraitAt.x, 22, 220, 36);
            nameT = ArcUI.Fit(ArcUI.Txt(nameRt, "", 21, ArcUI.Heavy, ArcUI.Ink, TextAnchor.MiddleCenter, 8, 0, 204, 36), 12);
            queueRt = ArcUI.Panel(scene, SidUI.Hex("#E3ECE2"), 0, 0, 150, 30, SidUI.Pill, "Queue").rectTransform.CC(PortraitAt.x, 420, 150, 30);
            var qo = queueRt.gameObject.AddComponent<Outline>(); qo.effectColor = ArcUI.Line; qo.effectDistance = new Vector2(1.5f, -1.5f);
            queueT = ArcUI.Fit(ArcUI.Txt(queueRt, "", 18, ArcUI.Bold, ArcUI.InkSoft, TextAnchor.MiddleCenter, 8, 0, 134, 30), 11);
            waitNote = ArcUI.Panel(scene, ArcUI.A(SidUI.Hex("#FFFBF3"), 0.92f), 1525, 180, 260, 110, SidUI.RoundLg, "Waiting").rectTransform;
            waitT = ArcUI.Fit(ArcUI.Txt(waitNote, "", 22, ArcUI.Bold, ArcUI.InkSoft, TextAnchor.MiddleCenter, 14, 0, 232, 110), 13);
            customerRt.gameObject.SetActive(false); nameRt.gameObject.SetActive(false); queueRt.gameObject.SetActive(false);
        }

        // ================================================================== patrons
        void Waiting()
        {
            ticket = null;
            foreach (var j in jobs) if (j.book != null && j.book.rt && !j.onShelf) Destroy(j.book.rt.gameObject);
            jobs.Clear(); steps.Clear(); stepIndex = 0;
            busy = false; dragging = false; serving = false; grabbed = null;
            customerRt.gameObject.SetActive(false); nameRt.gameObject.SetActive(false); queueRt.gameObject.SetActive(false);
            waitNote.gameObject.SetActive(true);
            waitT.text = "Waiting for the next patron…";
            SidUI.Clear(slipRt);
            var c = ArcUI.CardPanel(slipRt, 0, 0, 330, 570);
            ArcUI.Img(c.transform, SidLibraryDeskArt.Get("book_open"), Color.white, 75, 150, 180, 118, true);
            ArcUI.Txt(c.transform, "No one yet", 32, ArcUI.Display, ArcUI.Ink, TextAnchor.MiddleCenter, 20, 300, 290, 50);
            ArcUI.Txt(c.transform, "The patron's library slip shows up here.", 22, ArcUI.Body, ArcUI.InkSoft, TextAnchor.UpperCenter, 30, 360, 270, 90);
            coachRt.gameObject.SetActive(false);
            card.rt.gameObject.SetActive(false); card.pos = CardAt; card.Sync(); card.rt.localScale = Vector3.one;
            var ccg = card.rt.GetComponent<CanvasGroup>(); if (ccg) ccg.alpha = 1;
            if (newCard != null && newCard.rt) Destroy(newCard.rt.gameObject);
            if (blank != null && blank.rt) Destroy(blank.rt.gameObject);
            newCard = null; blank = null;
            openBook.gameObject.SetActive(false);
            wand.pos = WandAt; wand.rot = 0; wand.Sync();
            stamp.pos = StampAt; stamp.Sync();
            FillHolds(null);
            ScreenSay("Sidney Library", "Welcome!", "");
            if (stepDot) stepDot.color = SidUI.Hex("#3F6B5C");
            if (stepT) stepT.text = "";
            ArcUI.SetBar(meterFill, 0);
            SetHint("Patrons come to the desk with their books. The next one will be here in a moment.");
            waitPoll = 0;
            NoRays();
        }

        /// <summary>The holds shelf: three books waiting with names on their slips (one of them the patron's, if they
        /// came for a hold).</summary>
        void FillHolds(Job mine)
        {
            var names = ticket?.others ?? new[] { "Ruby", "Felix", "Clara" };
            int mineSlot = mine != null ? (int)((ticket.serial + 1) % 3) : -1;
            int o = 0;
            var usedBooks = new HashSet<Book>(jobs.Select(j => j.r.book).Where(b => b != null));
            for (int i = 0; i < 3; i++)
            {
                var t = holds[i];
                t.rt.gameObject.SetActive(true);
                t.pos = t.home; t.Sync(); t.rt.localScale = Vector3.one;
                var hcg = t.rt.GetComponent<CanvasGroup>(); if (hcg) hcg.alpha = 1;
                if (i == mineSlot)
                {
                    t.img.sprite = mine.r.book.Cover; holdNames[i].text = ticket.who; holdTitles[i].text = mine.r.book.title;
                    mine.book = t; mine.onShelf = true;
                }
                else
                {
                    var b = Books.Where(x => !usedBooks.Contains(x)).Skip(((int)(ticket?.serial ?? 0) + i * 2) % 5).FirstOrDefault() ?? Books[i];
                    usedBooks.Add(b);
                    t.img.sprite = b.Cover; holdNames[i].text = names[o++ % names.Length]; holdTitles[i].text = b.title;
                }
            }
        }

        void ScreenSay(string top, string big, string low)
        {
            if (screenTop) screenTop.text = top ?? "";
            if (screenBig) screenBig.text = big ?? "";
            if (screenLow) screenLow.text = low ?? "";
        }

        void Arrive(Ticket t)
        {
            ticket = t;
            idle = 0; wiggleClock = 0; handClock = 0;
            waited = 0; lostTime = 0;
            jobs.Clear(); steps.Clear(); stepIndex = 0;
            // the steps, request by request (the patron's card is scanned once, for the first book they take home)
            bool cardDone = false; int mat = 0;
            for (int i = 0; i < t.requests.Count; i++)
            {
                var r = t.requests[i];
                var j = new Job { r = r, mat = -1 };
                jobs.Add(j);
                switch (r.kind)
                {
                    case Kind.NewCard:
                        Add(Act.Print, i); Add(Act.Hand, i); break;
                    case Kind.Return:
                        j.mat = mat++; Add(Act.Scan, i); Add(Act.Sort, i); break;
                    case Kind.Hold:
                        j.mat = mat++; Add(Act.Find, i);
                        if (!cardDone) { Add(Act.Card, i); cardDone = true; }
                        Add(Act.Scan, i); Add(Act.Stamp, i); Add(Act.Hand, i); break;
                    default:
                        j.mat = mat++;
                        if (!cardDone) { Add(Act.Card, i); cardDone = true; }
                        Add(Act.Scan, i); Add(Act.Stamp, i); Add(Act.Hand, i); break;
                }
            }
            patience = PatienceFor(steps.Count);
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
            // their card and books come onto the desk; a hold waits on the shelf
            FillHolds(jobs.FirstOrDefault(j => j.r.kind == Kind.Hold));
            if (steps.Any(s => s.act == Act.Card))
            {
                card.rt.gameObject.SetActive(true);
                cardName.text = t.who; cardPhoto.sprite = face; cardPhoto.color = face ? Color.white : new Color(1, 1, 1, 0);
                card.pos = PortraitAt + new Vector2(0, 80); card.Sync();
                StartCoroutine(Move(card, CardAt, 0, 0.45f));
            }
            foreach (var j in jobs)
                if (j.mat >= 0 && j.r.kind != Kind.Hold)
                {
                    j.book = MakeBook(j.r.book, PortraitAt + new Vector2(0, 80), 0.8f);
                    j.book.home = Mats[Mathf.Min(j.mat, 1)];
                    StartCoroutine(Slide(j.book, j.book.home, 0.5f, 0.1f + j.mat * 0.15f));
                }
            BuildSlip();
            ScreenSay("Next patron", t.who, t.requests.Count + (t.requests.Count == 1 ? " request" : " requests"));
            busy = true; Later(0.8f, () => { busy = false; Refresh(); });
            Refresh();
        }

        void Add(Act a, int req) => steps.Add(new Step { act = a, req = req });

        static string Ask(Ticket t)
        {
            if (t.requests.Count == 2)
            {
                var a = t.requests[0].kind; var b = t.requests[1].kind;
                if (a == Kind.Return || b == Kind.Return) return "Hi! One to return, and one more thing, please.";
                return "Hello! Two books today, please.";
            }
            switch (t.requests.Count == 0 ? Kind.Borrow : t.requests[0].kind)
            {
                case Kind.Return: return "Hi! I'm returning this one. Lovely read!";
                case Kind.Renew: return "Could I keep this a little longer, please?";
                case Kind.Hold: return "Hello! I think a book is waiting for me?";
                case Kind.NewCard: return "Hi! Could I get a library card, please?";
                default: return "Hello! I'd like to borrow this one, please.";
            }
        }

        IEnumerator Slide(Thing t, Vector2 to, float secs, float delay)
        {
            yield return Wait(delay);
            Vector2 a = t.pos; float s0 = t.rt.localScale.x;
            for (float e = 0; e < secs; e += Dt)
            {
                float k = 1 - Mathf.Pow(1 - e / secs, 3);
                t.pos = Vector2.Lerp(a, to, k); t.rt.localScale = Vector3.one * Mathf.Lerp(s0, 1, k); t.Sync();
                yield return null;
            }
            t.pos = to; t.rt.localScale = Vector3.one; t.Sync();
        }

        string StepLabel(Step s)
        {
            var j = jobs[s.req]; var b = j.r.book;
            switch (s.act)
            {
                case Act.Card: return "Scan " + ticket.who + "'s card";
                case Act.Scan: return j.r.kind == Kind.Return ? "Scan it back in" : "Scan the book";
                case Act.Stamp: return j.r.kind == Kind.Renew ? "Stamp: renewed" : "Stamp the due date";
                case Act.Hand: return j.r.kind == Kind.NewCard ? "Hand over the card" : "Hand it over";
                case Act.Sort: return "Shelve it: <color=" + GenreHex[(int)b.genre] + ">" + GenreNames[(int)b.genre] + "</color>";
                case Act.Find: return "Find it on the holds shelf";
                case Act.Print: return "Print a new card";
                default: return "";
            }
        }

        static string KindName(Kind k) => k == Kind.Borrow ? "Borrow" : k == Kind.Return ? "Return" : k == Kind.Renew ? "Renew" : k == Kind.Hold ? "Pick up a hold" : "New library card";

        void BuildSlip()
        {
            SidUI.Clear(slipRt);
            var c = ArcUI.CardPanel(slipRt, 0, 0, 330, 570);
            ArcUI.Panel(c.transform, SidUI.Hex("#3F6B5C"), 14, 12, 302, 10, SidUI.Pill, "Band");
            ArcUI.Fit(ArcUI.Txt(c.transform, ("Library slip for " + ticket.who).ToUpperInvariant(), 18, ArcUI.Heavy, ArcUI.A(ArcUI.InkSoft, 0.9f), TextAnchor.MiddleCenter, 20, 28, 290, 28), 12);
            ArcUI.Fit(ArcUI.Txt(c.transform, ticket.requests.Count == 1 ? KindName(ticket.requests[0].kind) : "Two requests", 36, ArcUI.Display, ArcUI.Ink, TextAnchor.MiddleCenter, 16, 56, 298, 50, "Title"), 20);
            int heads = jobs.Count, rowsN = steps.Count;
            float y = 116, head = 50, step = Mathf.Min(48, (552 - y - heads * head) / Mathf.Max(1, rowsN));
            int si = 0;
            for (int r = 0; r < jobs.Count; r++)
            {
                var j = jobs[r];
                var hd = ArcUI.Panel(c.transform, SidUI.Hex("#F2F5EE"), 14, y, 302, head - 6, SidUI.RoundLg, "Request " + (r + 1));
                if (j.r.book != null)
                {
                    ArcUI.Img(hd.transform, j.r.book.Cover, Color.white, 8, 3, 30, 38, true).name = "Cover";
                    var tx = ArcUI.Fit(ArcUI.Txt(hd.transform, "<b>" + KindName(j.r.kind) + "</b> · " + j.r.book.title, 17, ArcUI.Body, ArcUI.Ink, TextAnchor.MiddleLeft, 46, 0, 250, head - 6), 10);
                    tx.supportRichText = true;
                }
                else
                {
                    ArcUI.Img(hd.transform, SidLibraryDeskArt.Get("card"), Color.white, 6, 8, 40, 26, true).name = "Card";
                    ArcUI.Fit(ArcUI.Txt(hd.transform, "New library card for " + ticket.who, 17, ArcUI.Bold, ArcUI.Ink, TextAnchor.MiddleLeft, 52, 0, 244, head - 6), 10);
                }
                y += head;
                for (; si < steps.Count && steps[si].req == r; si++)
                {
                    var s = steps[si];
                    var row = ArcUI.Panel(c.transform, new Color(1, 1, 1, 0), 14, y, 302, step - 4, SidUI.RoundLg, "Step " + (si + 1));
                    float dy = (step - 4 - 34) / 2;
                    s.row = row;
                    s.dot = ArcUI.Panel(row.transform, SidUI.Hex("#D8E0D4"), 18, dy, 34, 34, SidUI.Circle, "Dot");
                    s.num = ArcUI.Txt(s.dot.transform, (si + 1).ToString(), 18, ArcUI.Display, Color.white, TextAnchor.MiddleCenter, 0, 0, 34, 34);
                    s.check = ArcUI.Icon(s.dot.transform, "check", Color.white, 17, 17, 22); s.check.gameObject.SetActive(false);
                    s.label = ArcUI.Fit(ArcUI.Txt(row.transform, StepLabel(s), 20, ArcUI.Bold, ArcUI.Ink, TextAnchor.MiddleLeft, 64, 0, 232, step - 4), 12);
                    s.label.supportRichText = true;
                    y += step;
                }
                y += 4;
            }
            ArcFx.Pop(c, 0.3f);
            NoRays();
        }

        // ================================================================== what to do now
        Step Cur => !serving && stepIndex < steps.Count ? steps[stepIndex] : null;
        Act Doing() { var s = Cur; return ticket == null || s == null ? Act.Wait : s.act; }
        Job CurJob => Cur != null ? jobs[Cur.req] : null;

        static bool Learned(Act a) => SidSave.State == null || SidSave.State.Flag("libdesk_" + a.ToString().ToLowerInvariant());
        static void Learn(Act a) => SidSave.State?.SetFlag("libdesk_" + a.ToString().ToLowerInvariant());

        string HintFor(Act a)
        {
            var j = CurJob; string who = ticket != null ? ticket.who : "the patron";
            string title = j?.r.book != null ? j.r.book.title : "";
            switch (a)
            {
                case Act.Card: return "Scan " + who + "'s library card: drag the scanner wand onto it.";
                case Act.Scan: return "Scan \"" + title + "\": drag the scanner wand onto the book." + (j.r.kind == Kind.Return ? " (It's being returned.)" : "");
                case Act.Stamp: return j.r.kind == Kind.Renew ? "Tap the date stamp to stamp the new due date." : "Tap the date stamp to stamp the due date inside the book.";
                case Act.Hand: return j.r.kind == Kind.NewCard ? "Hand " + who + " their new card: drag it to them." : "Hand \"" + title + "\" to " + who + ": drag it to them.";
                case Act.Sort: return "Shelve it on the returns cart: drag it to the " + GenreNames[(int)j.r.book.genre] + " shelf (the " + ColourWord(j.r.book.genre) + " sticker).";
                case Act.Find: return "Find the book with " + who + "'s name slip on the holds shelf, and bring it down.";
                case Act.Print: return "Drag a blank card from the stack into the card printer.";
                default: return "";
            }
        }

        static string ColourWord(Genre g) => g == Genre.Stories ? "coral" : g == Genre.Crafts ? "green" : "blue";

        /// <summary>What Rowan says the first time each kind of step comes up.</summary>
        string Coach(Act a)
        {
            switch (a)
            {
                case Act.Card: return "Hi, I'm Rowan! First, their library card: drag the scanner wand onto it. Beep! Their name comes up on the screen.";
                case Act.Scan: return "Now the book: same trick, wand onto the cover. The computer knows what's going out and what's coming back.";
                case Act.Stamp: return "Tap the date stamp: the book opens, and the date it's due back goes on the slip inside. Thunk!";
                case Act.Hand: return "All done: drag it to the patron. Happy reading!";
                case Act.Sort: return "Returned books go on the cart. See the sticker on the cover? Drag it to the shelf with the same colour.";
                case Act.Find: return "A hold! Books waiting for patrons sit on the holds shelf with a name slip. Find theirs and drag it down.";
                case Act.Print: return "A new member! Drag a blank card into the printer: it prints their name and photo.";
                default: return "";
            }
        }

        void Refresh()
        {
            if (ticket == null) return;
            idle = 0; wiggleClock = 0; handClock = 0;
            var a = Doing();
            learning = a != Act.Wait && !Learned(a);
            for (int i = 0; i < steps.Count; i++)
            {
                var s = steps[i];
                bool now = i == stepIndex && !serving;
                s.dot.color = s.done ? ArcUI.Good : now ? SidUI.Hex("#3F6B5C") : SidUI.Hex("#D8E0D4");
                s.num.gameObject.SetActive(!s.done); s.check.gameObject.SetActive(s.done);
                s.label.color = s.done ? ArcUI.A(ArcUI.InkSoft, 0.8f) : ArcUI.Ink;
                s.label.font = now ? ArcUI.Heavy : ArcUI.Bold;
                s.row.color = now ? ArcUI.A(SidUI.Hex("#3F6B5C"), 0.14f) : new Color(1, 1, 1, 0);
            }
            int doneN = steps.Count(s => s.done), all = Mathf.Max(1, steps.Count);
            stepT.text = Mathf.Min(all, doneN + 1).ToString();
            ArcUI.SetBar(meterFill, doneN / (float)all);
            if (a != Act.Wait) SetHint(HintFor(a), true);
            coachRt.gameObject.SetActive(learning);
            if (learning) { coachT.text = Coach(a); Bump(coachRt); }
            NoRays();
        }

        /// <summary>The current step is done: the next one comes up (or the patron is helped).</summary>
        void Done()
        {
            var s = Cur; if (s == null) return;
            Learn(s.act);
            s.done = true; stepIndex++;
            if (stepIndex >= steps.Count) { StartCoroutine(Served()); return; }
            Refresh();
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
            if (newCard != null && newCard.rt && newCard.rt.gameObject.activeSelf) yield return newCard;
            foreach (var j in jobs) if (j.book != null && !j.gone && j.book.rt && j.book.rt.gameObject.activeSelf) yield return j.book;
            foreach (var h in holds) if (h.rt.gameObject.activeSelf && !jobs.Any(j => j.book == h)) yield return h;
            yield return wand; yield return stamp;
            if (card.rt.gameObject.activeSelf) yield return card;
            yield return stack;
        }

        /// <summary>The thing the next step is done with.</summary>
        Thing Needed()
        {
            var j = CurJob;
            switch (Doing())
            {
                case Act.Card: case Act.Scan: return wand;
                case Act.Stamp: return stamp;
                case Act.Hand: return j.r.kind == Kind.NewCard ? newCard : j.book;
                case Act.Sort: case Act.Find: return j.book;
                case Act.Print: return stack;
                default: return null;
            }
        }

        /// <summary>Where the next step's thing is dragged to (null: it's tapped).</summary>
        Vector2? DropAt()
        {
            var j = CurJob;
            switch (Doing())
            {
                case Act.Card: return card.pos + new Vector2(0, -WandHead.y);
                case Act.Scan: return j.book.pos + new Vector2(0, -WandHead.y);
                case Act.Hand: return Handover;
                case Act.Sort: return ShelfSpot((int)j.r.book.genre);
                case Act.Find: return Mats[Mathf.Min(j.mat, 1)];
                case Act.Print: return PrinterIn;
                default: return null;
            }
        }

        static readonly Vector2 WandHead = new Vector2(0, -56);     // the wand's red window, from its centre
        static Vector2 ShelfSpot(int shelf) => new Vector2(CartX0 + 70, ShelfTop[shelf] - 52);
        static int ShelfAt(Vector2 p)
        {
            if (p.x < CartX0 - 40 || p.x > CartX1 + 20) return -1;
            for (int i = 0; i < 3; i++) if (p.y > ShelfTop[i] - 100 && p.y <= ShelfTop[i] + 16) return i;
            return -1;
        }

        void OnDown(Vector2 p)
        {
            if (!running || modal || serving || ticket == null || dragging || busy) return;
            var a = Doing(); var j = CurJob;
            if (a == Act.Wait) return;
            var hit = Pickables().FirstOrDefault(t => t.rt.gameObject.activeInHierarchy && t.Contains(p));
            int shelf = ShelfAt(p);
            idle = 0; HideHand();
            pressed = true; pressAt = p; pressTime = Time.unscaledTime;
            if (hit == null)
            {
                // a tap on a cart shelf puts the returned book there
                if (a == Act.Sort && shelf >= 0) { TrySort(shelf); return; }
                if (a == Act.Hand && Vector2.Distance(p, PortraitAt) < 120) { StartCoroutine(HandOver()); return; }
                return;
            }
            switch (a)
            {
                case Act.Card:
                    if (hit == wand) { Grab(wand, p); return; }
                    if (hit == card) { StartCoroutine(Scan(card)); return; }
                    break;
                case Act.Scan:
                    if (hit == wand) { Grab(wand, p); return; }
                    if (hit == j.book) { StartCoroutine(Scan(j.book)); return; }
                    break;
                case Act.Stamp:
                    if (hit == stamp || hit == j.book) { StartCoroutine(Stamp(j)); return; }
                    break;
                case Act.Hand:
                    var give = j.r.kind == Kind.NewCard ? newCard : j.book;
                    if (hit == give) { Grab(give, p); return; }
                    break;
                case Act.Sort:
                    if (hit == j.book) { Grab(j.book, p); return; }
                    break;
                case Act.Find:
                    if (hit == j.book) { Grab(j.book, p); return; }
                    int hi = Array.IndexOf(holds, hit);
                    if (hi >= 0) { Nudge(hit, "That one's for " + holdNames[hi].text + ". Look for " + ticket.who + "'s name."); return; }
                    break;
                case Act.Print:
                    if (hit == stack) { blank = MakeBlank(); Grab(blank, p); return; }
                    break;
            }
            Nudge(hit, null);
        }

        Thing MakeBlank()
        {
            var g = ArcUI.Box(scene, "Blank card", 0, 0, 130, 82).CC(StackAt.x, StackAt.y - 20, 130, 82);
            g.pivot = new Vector2(0.5f, 0.5f);
            var t = new Thing { name = "Blank card", rt = g, size = new Vector2(130, 82), hit = Rect.MinMaxRect(-66, -42, 66, 42), home = StackAt + new Vector2(0, -20), pos = StackAt + new Vector2(0, -20) };
            t.glow = Glow(g, 150);
            t.img = ArcUI.Img(g, SidLibraryDeskArt.Get("card_blank"), Color.white, 0, 0, 130, 82, false);
            NoRays();
            return t;
        }

        void Grab(Thing t, Vector2 p)
        {
            grabbed = t; grabOffset = p - t.pos;
            dragging = true;
            t.rt.SetAsLastSibling(); handRt.SetAsLastSibling();
            if (t.rt.localScale.x < 0.99f) t.rt.localScale = Vector3.one;
            t.rt.localScale = Vector3.one * 1.06f;
            SidAudio.Play("pickup", 0.45f, true);
        }

        void Nudge(Thing wrong, string say)
        {
            pressed = false;
            var a = Doing();
            if (say != null) toast.Hint(say);
            else if (a == Act.Wait) return;
            else toast.Hint("Not that one yet. " + HintFor(a));
            if (wrong != null) ArcFx.Shake(wrong.rt, 0.3f);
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
                // the wand's window over the card or the book: beep
                if (grabbed == wand)
                {
                    var target = Doing() == Act.Card ? card : CurJob?.book;
                    var head = wand.pos + WandHead;
                    if (target != null && Rect.MinMaxRect(target.hit.xMin - 14, target.hit.yMin - 14, target.hit.xMax + 14, target.hit.yMax + 14).Contains(head - target.pos))
                    {
                        dragging = false; pressed = false; wand.rt.localScale = Vector3.one; grabbed = null;
                        StartCoroutine(Scanned(target));
                        return;
                    }
                }
                if (!Held) Release(m);
            }
            else if (pressed && !Held) pressed = false;
        }

        void Release(Vector2 m)
        {
            dragging = false; pressed = false;
            var t = grabbed; grabbed = null;
            t.rt.localScale = Vector3.one;
            bool click = Vector2.Distance(m, pressAt) < 12 && Time.unscaledTime - pressTime < 0.6f;
            var a = Doing(); var j = CurJob;
            if (t == wand)
            {
                if (click) { StartCoroutine(Scan(a == Act.Card ? card : j.book)); return; }
                StartCoroutine(Back(wand, WandAt, a == Act.Card ? "Wave the wand right over the card." : "Wave the wand right over the book."));
                return;
            }
            switch (a)
            {
                case Act.Hand:
                    if (click || Vector2.Distance(t.pos, Handover) < 190) { StartCoroutine(HandOver()); return; }
                    StartCoroutine(Back(t, t.home, "Drag it up to " + ticket.who + ", over the ledge."));
                    return;
                case Act.Sort:
                    int shelf = ShelfAt(t.pos);
                    if (shelf >= 0) { TrySort(shelf); return; }
                    if (click) { toast.Hint("Drag it to the shelf with the " + ColourWord(j.r.book.genre) + " tag, or tap that shelf."); return; }
                    StartCoroutine(Back(t, t.home, "Drop it on a shelf of the returns cart."));
                    return;
                case Act.Find:
                    if (click || t.pos.y > HoldBase + 60) { StartCoroutine(BringDown(j)); return; }
                    StartCoroutine(Back(t, t.home, "Bring it down onto the desk."));
                    return;
                case Act.Print:
                    if (click || Vector2.Distance(t.pos, PrinterIn) < 120) { StartCoroutine(Print()); return; }
                    StartCoroutine(Back(t, t.home, "Feed it into the slot on top of the printer."));
                    return;
            }
        }

        IEnumerator Back(Thing t, Vector2 to, string say)
        {
            busy = true;
            if (say != null) toast.Hint(say);
            SidAudio.Play("place", 0.35f, true);
            yield return Move(t, to, 0, 0.28f);
            if (t == blank) { Destroy(t.rt.gameObject); blank = null; }
            busy = false;
        }

        // ================================================================== the actions
        /// <summary>A click on the wand (or on the card or book): the wand goes over it by itself.</summary>
        IEnumerator Scan(Thing target)
        {
            busy = true;
            wand.rt.SetAsLastSibling(); handRt.SetAsLastSibling();
            yield return Move(wand, target.pos - WandHead + new Vector2(0, -10), -14, 0.3f);
            yield return Scanned(target);
        }

        IEnumerator Scanned(Thing target)
        {
            busy = true;
            var a = Doing(); var j = CurJob;
            SidAudio.Play("beep", 0.55f, true);
            Bump(target.rt, 1.06f);
            Sparkle(target.pos + new Vector2(0, -20), 40, 5);
            if (a == Act.Card) ScreenSay("Patron", ticket.who, "Card OK ✓");
            else
            {
                var r = j.r;
                ScreenSay(r.kind == Kind.Return ? "Returned" : r.kind == Kind.Renew ? "Renewing" : r.kind == Kind.Hold ? "Hold for " + ticket.who : "Lending", Short(r.book.title),
                    r.kind == Kind.Return ? "Thank you! ✓" : "Due back in 2 weeks");
            }
            yield return Wait(0.15f);
            yield return Move(wand, WandAt, 0, 0.3f);
            busy = false;
            Done();
        }

        static string Short(string t) => t.Length > 22 && t.StartsWith("The ") ? t.Substring(4) : t;

        IEnumerator Stamp(Job j)
        {
            busy = true;
            var b = j.book;
            // the book opens on the blotter
            b.rt.gameObject.SetActive(false);
            openBook.gameObject.SetActive(true); openBook.SetAsLastSibling();
            foreach (Transform ch in openBook) if (ch.name == "Mark") Destroy(ch.gameObject);
            SidAudio.Play("paper", 0.5f, true);
            openBook.localScale = new Vector3(0.4f, 1, 1);
            for (float e = 0, secs = 0.25f; e < secs; e += Dt) { openBook.localScale = new Vector3(Mathf.Lerp(0.4f, 1, e / secs), 1, 1); yield return null; }
            openBook.localScale = Vector3.one;
            var slip = OpenAt + new Vector2(80, 0);
            stamp.rt.SetAsLastSibling();
            yield return Move(stamp, slip + new Vector2(0, -110), 0, 0.3f);
            yield return Move(stamp, slip + new Vector2(0, -50), 0, 0.09f);
            SidAudio.Play("stamp", 0.8f, true);
            var mark = ArcUI.Panel(openBook, new Color(1, 1, 1, 0), 0, 0, 104, 50, SidUI.Round, "Mark");
            mark.rectTransform.CC(230, 112, 104, 50); mark.rectTransform.localRotation = Quaternion.Euler(0, 0, 8);
            var mo = mark.gameObject.AddComponent<Outline>(); mo.effectColor = SidUI.Hex("#C2453A"); mo.effectDistance = new Vector2(2, -2);
            ArcUI.Fit(ArcUI.Txt(mark.transform, j.r.kind == Kind.Renew ? "RENEWED\n2 MORE WEEKS" : "DUE BACK\nIN 2 WEEKS", 15, ArcUI.Heavy, SidUI.Hex("#C2453A"), TextAnchor.MiddleCenter, 2, 0, 100, 50), 9);
            Bump(openBook, 1.04f);
            NoRays();
            yield return Wait(0.15f);
            yield return Move(stamp, stamp.home, 0, 0.3f);
            yield return Wait(0.35f);
            SidAudio.Play("paper", 0.4f, true);
            for (float e = 0, secs = 0.2f; e < secs; e += Dt) { openBook.localScale = new Vector3(Mathf.Lerp(1, 0.4f, e / secs), 1, 1); yield return null; }
            openBook.gameObject.SetActive(false);
            b.rt.gameObject.SetActive(true);
            Bump(b.rt, 1.06f);
            toast.Good(j.r.kind == Kind.Renew ? "Renewed for two more weeks!" : "Due back in two weeks!");
            busy = false;
            Done();
        }

        IEnumerator BringDown(Job j)
        {
            busy = true;
            var b = j.book;
            Learn(Act.Find);
            SidAudio.Play("pickup", 0.5f, true);
            // off the shelf: it's a desk book from now on (full size, its title on its label)
            var to = Mats[Mathf.Min(j.mat, 1)];
            Vector2 a = b.pos; float s0 = b.rt.localScale.x;
            for (float e = 0, secs = 0.4f; e < secs; e += Dt)
            {
                float k = 1 - Mathf.Pow(1 - e / secs, 3);
                b.pos = Vector2.Lerp(a, to, k); b.Sync();
                yield return null;
            }
            b.rt.gameObject.SetActive(false);
            var desk = MakeBook(j.r.book, to);
            desk.rt.SetAsLastSibling();
            j.book = desk; j.onShelf = false;
            Bump(desk.rt, 1.08f);
            toast.Good("Found " + ticket.who + "'s book!");
            NoRays();
            busy = false;
            Done();
        }

        void TrySort(int shelf)
        {
            var j = CurJob; var b = j.book;
            int want = (int)j.r.book.genre;
            if (shelf != want)
            {
                toast.Hint("That's the " + GenreNames[shelf] + " shelf. This one has a " + ColourWord(j.r.book.genre) + " sticker: " + GenreNames[want] + ".");
                ArcFx.Shake(b.rt, 0.3f);
                SidAudio.Play("bonk", 0.25f, true);
                if (b.pos != b.home) StartCoroutine(Back(b, b.home, null));
                return;
            }
            StartCoroutine(Shelve(j, shelf));
        }

        IEnumerator Shelve(Job j, int shelf)
        {
            busy = true;
            var b = j.book;
            var at = new Vector2(CartX0 + 30 + cartCount[shelf] * 28, ShelfTop[shelf] - 48);
            yield return Move(b, at + new Vector2(0, -40), 0, 0.25f);
            // it stands on the shelf, spine out
            b.rt.gameObject.SetActive(false);
            var sp = ArcUI.Img(scene, SidLibraryDeskArt.Get("spine"), SidUI.Hex(j.r.book.hex), 0, 0, 24, 96, false);
            sp.rectTransform.CC(at.x, at.y, 24, 96); sp.name = "On cart " + j.r.book.title;
            var dot = ArcUI.Panel(sp.transform, GenreColor(j.r.book.genre), 0, 0, 14, 14, SidUI.Circle, "Sticker");
            dot.rectTransform.CC(12, 74, 14, 14);
            onCart.Add(sp.gameObject);
            cartCount[shelf] = (cartCount[shelf] + 1) % 5;
            j.gone = true;
            SidAudio.Play("place", 0.55f, true);
            Sparkle(at, 30, 4);
            toast.Good("Shelved in " + GenreNames[shelf] + "!");
            NoRays();
            busy = false;
            Done();
        }

        IEnumerator Print()
        {
            busy = true;
            var bl = blank; blank = null;
            yield return Move(bl, PrinterIn + new Vector2(0, -20), 0, 0.2f);
            for (float e = 0, secs = 0.3f; e < secs; e += Dt)
            {
                float k = e / secs;
                bl.pos = PrinterIn + new Vector2(0, -20 + 40 * k); bl.rt.localScale = new Vector3(1, 1 - k, 1); bl.Sync();
                yield return null;
            }
            Destroy(bl.rt.gameObject);
            SidAudio.Play("pour", 0.25f, true);
            ArcFx.Shake(scene.Find("Printer"), 0.6f);
            ScreenSay("New member", ticket.who, "Printing card…");
            yield return Wait(0.7f);
            // out comes their card: name and photo
            var g = ArcUI.Box(scene, "New card", 0, 0, 130, 82).CC(PrinterOut.x, PrinterOut.y, 130, 82);
            g.pivot = new Vector2(0.5f, 0.5f);
            var t = new Thing { name = "New card", rt = g, size = new Vector2(130, 82), hit = Rect.MinMaxRect(-66, -42, 66, 42), home = CardAt, pos = PrinterOut };
            t.glow = Glow(g, 160);
            t.img = ArcUI.Img(g, SidLibraryDeskArt.Get("card"), Color.white, 0, 0, 130, 82, false);
            ArcUI.Fit(ArcUI.Txt(g, "SIDNEY LIBRARY", 11, ArcUI.Heavy, Color.white, TextAnchor.MiddleCenter, 0, 1, 130, 18), 8);
            var photo = ArcUI.Panel(g, SidUI.Hex("#DCE7DE"), 9, 23, 38, 50, SidUI.Round, "Photo");
            photo.gameObject.AddComponent<Mask>().showMaskGraphic = true;
            var face = SidUI.Portrait(ticket.face);
            var fi = ArcUI.Img(photo.transform, face, Color.white, -6, 0, 50, 50, true); fi.color = face ? Color.white : new Color(1, 1, 1, 0);
            ArcUI.Fit(ArcUI.Txt(g, ticket.who, 15, ArcUI.Heavy, ArcUI.Ink, TextAnchor.MiddleLeft, 54, 28, 72, 26, "Name"), 9);
            newCard = t;
            t.Sync(); g.SetAsLastSibling();
            NoRays();
            yield return Move(t, CardAt, 0, 0.45f);
            SidAudio.Play("success", 0.4f, true);
            Sparkle(CardAt, 50, 6);
            toast.Good(ticket.who + "'s very own library card!");
            ScreenSay("New member", ticket.who, "Welcome! ✓");
            busy = false;
            Done();
        }

        IEnumerator HandOver()
        {
            busy = true;
            var j = CurJob;
            var t = j.r.kind == Kind.NewCard ? newCard : j.book;
            t.rt.SetAsLastSibling();
            Vector2 a = t.pos;
            for (float e = 0, secs = 0.35f; e < secs; e += Dt)
            {
                float k = 1 - Mathf.Pow(1 - e / secs, 3);
                t.pos = Vector2.Lerp(a, Handover, k); t.rt.localScale = Vector3.one * Mathf.Lerp(1, 0.82f, k); t.Sync();
                yield return null;
            }
            SidAudio.Play("place", 0.7f, true);
            Bump(customerRt, 1.05f);
            yield return Wait(0.25f);
            yield return Fade(t.rt, 0.25f);
            t.rt.gameObject.SetActive(false);
            j.gone = true;
            busy = false;
            Done();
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

        IEnumerator Fade(RectTransform rt, float secs)
        {
            var cg = rt.GetComponent<CanvasGroup>(); if (!cg) cg = rt.gameObject.AddComponent<CanvasGroup>();
            for (float e = 0; e < secs; e += Dt) { cg.alpha = 1 - e / secs; yield return null; }
            cg.alpha = 0;
        }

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

        /// <summary>Nothing on the desk takes the pointer but the desk itself (texts would swallow presses).</summary>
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
            var g = customerRt.GetComponent<CanvasGroup>(); if (!g) g = customerRt.gameObject.AddComponent<CanvasGroup>();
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

        // ================================================================== helped
        IEnumerator Served()
        {
            serving = true; busy = true;
            ArcUI.SetBar(meterFill, 1);
            Refresh();
            coachRt.gameObject.SetActive(false);
            HideHand();
            int stars = Stars;
            int pay = SidJobCashier.I ? SidJobCashier.I.OrderServed() : 0;
            int bonus = pay > 0 && !ticket.player ? SidJobs.Tip(SidJob.Cashier, BonusFor(stars), "Library bonus: " + ticket.who) : 0;
            lastStars = stars; lastPay = pay; lastBonus = bonus;
            var s = SidSave.State;
            bool first = s != null && !s.Flag("libdesk_first");
            if (s != null) s.SetFlag("libdesk_first");
            perfectRun = stars == 3 ? perfectRun + 1 : 0;
            RefreshChips();
            Bump(servedT); Bump(coinsT);

            bool lent = ticket.requests.Any(r => r.Lends);
            string say = stars == 3 ? (lent ? "Wonderful! I can't wait to read it." : "Wonderful, thank you!") : stars == 2 ? "Lovely, thanks!" : "Thanks. That took a while!";
            bubbleT.text = say; Bump(bubbleRt); Bump(customerRt, 1.08f);
            moodRt.gameObject.SetActive(false); queueRt.gameObject.SetActive(false);
            SidAudio.Play("success", 0.6f, true);
            ScreenSay("Thank you!", ticket.who, "Happy reading!");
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
                chip.rectTransform.CC(1360, 590, 170, 56);
                ArcUI.Icon(chip.transform, "coin", SidUI.Hex("#5A3A0A"), 34, 28, 34);
                ArcUI.Txt(chip.transform, pay > 0 ? "+" + pay : "Done", 28, ArcUI.Display, SidUI.Hex("#5A3A0A"), TextAnchor.MiddleCenter, 54, 0, 110, 56);
                ArcFx.Pop(chip, 0.3f); var fx = ArcFx.Life(chip, 1.8f, 0.5f); fx.drift = new Vector2(0, 70);
                SidAudio.Play("coin", 0.7f, true);
            }
            if (bonus > 0)
            {
                var tc = ArcUI.Panel(scene, ArcUI.Good, 0, 0, 190, 50, SidUI.Pill, "Bonus");
                tc.rectTransform.CC(1360, 648, 190, 50);
                ArcUI.Txt(tc.transform, "+" + bonus + " bonus", 26, ArcUI.Display, Color.white, TextAnchor.MiddleCenter, 0, 0, 190, 50);
                ArcFx.Pop(tc, 0.3f, 0.2f); var fx = ArcFx.Life(tc, 1.9f, 0.5f); fx.drift = new Vector2(0, 60);
                Later(0.25f, () => SidAudio.Play("coin", 0.6f, true));
            }
            string praise = first ? "Your first patron! You're a natural." : perfectRun >= 3 && perfectRun % 3 == 0 ? perfectRun + " perfect visits in a row!" : stars == 3 ? "Perfect!" : stars == 2 ? "Lovely!" : "Done!";
            toast.Show(praise, ArcUI.Good, 2.2f);
            if (first || (perfectRun >= 3 && perfectRun % 3 == 0)) ArcUI.Confetti(stage, 50);
            NoRays();
            SetHint(first ? "That's a happy patron! Every visit pays for the job, and quick, happy visits earn the library's bonus."
                : bonus > 0 ? "All done, with a " + bonus + " coin bonus! The next patron is on their way." : "All done! The next patron is on their way.");
            yield return Wait(1.9f);

            var from = new Vector2(CustomerAt.x, -CustomerAt.y);
            var g = customerRt.GetComponent<CanvasGroup>(); if (!g) g = customerRt.gameObject.AddComponent<CanvasGroup>();
            for (float e = 0, secs = 0.45f; e < secs; e += Dt)
            {
                float k = e / secs;
                customerRt.anchoredPosition = from + new Vector2(300 * k * k, 0);
                g.alpha = 1 - k;
                yield return null;
            }
            customerRt.anchoredPosition = from; g.alpha = 1;
            if (starRow) Destroy(starRow.gameObject);
            // the cart is wheeled off now and then to put the books back on the shelves
            if (onCart.Count > 7) { foreach (var o in onCart) if (o) Destroy(o); onCart.Clear(); Array.Clear(cartCount, 0, 3); }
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
            if (idle > 6 && idle - dt <= 6) { var a = Doing(); if (a != Act.Wait) SetHint(HintFor(a), true); }
        }

        IEnumerable<Thing> GuideThings()
        {
            foreach (var j in jobs) yield return j.book;
            foreach (var h in holds) yield return h;
            yield return wand; yield return stamp; yield return stack; yield return card; yield return newCard;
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
            bool bonusy = ticket != null && !ticket.player;
            moodT.text = !bonusy ? (st == 3 ? "Happy" : st == 2 ? "Okay" : "Waiting…") : BonusFor(st) > 0 ? "+" + BonusFor(st) + " bonus" : "No bonus";
            moodT.color = bonusy && BonusFor(st) > 0 || !bonusy && st == 3 ? ArcUI.GoldDark : ArcUI.InkSoft;
            if (bump) { Bump(moodRt, 1.18f); ArcFx.Shake(moodRt, 0.3f); }
        }

        void ShowHand(Thing need, float dt)
        {
            handRt.gameObject.SetActive(true);
            handRt.SetAsLastSibling();
            handClock += dt;
            var to = DropAt();
            Vector2 tip; float press;
            var cg = handRt.GetComponent<CanvasGroup>(); if (!cg) cg = handRt.gameObject.AddComponent<CanvasGroup>();
            var at = need.pos;
            if (to.HasValue)
            {
                float c = handClock % 2.4f;
                var from = at + new Vector2(0, -10);
                var dest = to.Value;
                if (c < 0.35f) { tip = from; press = c / 0.35f; }
                else if (c < 1.5f) { float k = (c - 0.35f) / 1.15f; k = k * k * (3 - 2 * k); tip = Vector2.Lerp(from, dest, k); press = 1; }
                else if (c < 1.8f) { tip = dest; press = 1 - (c - 1.5f) / 0.3f; }
                else { tip = dest; press = 0; }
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
        /// <summary>How the desk works: the kinds of requests.  The first visit opens with it.</summary>
        void ShowGuideCard(bool welcome)
        {
            CloseModal();
            float w = 1500, h = 780;
            var card = ArcUI.Modal(stage, w, h, out modal, null, "Guide card");
            modalKind = welcome ? "intro" : "guide";
            var face = SidUI.Portrait(SidJobCashier.StaffFace(SidLibrary.StoreId));
            var disc = ArcUI.Panel(card, SidUI.Hex("#E3ECE2"), 50, 36, 110, 110, SidUI.Circle, "Face");
            disc.gameObject.AddComponent<Mask>().showMaskGraphic = true;
            if (face) ArcUI.Img(disc.transform, face, Color.white, 0, 0, 110, 110, true);
            else { var m = SidUI.Monogram(disc.transform, CoachName, 110, SidUI.SoftTint(CoachName)); m.rectTransform.CC(55, 55, 110, 110); }
            ArcUI.Fit(ArcUI.Txt(card, welcome ? "Welcome to the front desk!" : "How the front desk works", 52, ArcUI.Display, ArcUI.Ink, TextAnchor.MiddleLeft, 186, 36, w - 240, 70, "Title"), 26);
            ArcUI.Fit(ArcUI.Txt(card, welcome ? "Hi, I'm Rowan, the head librarian! Patrons come to the desk to borrow, return and renew books, pick up holds and get library cards. The slip on the left shows each step. Quick, happy visits earn a bonus!"
                : "The slip on the left lists each step and lights the next one. Quick, happy visits earn 3 stars and the library's best bonus.", 25, ArcUI.Body, ArcUI.InkSoft, TextAnchor.UpperLeft, 186, 100, w - 240, 80), 16);
            float cw = 320, gap = 26, x0 = (w - 4 * cw - 3 * gap) / 2;
            var cols = new (string title, string body, string art, Color c)[]
            {
                ("Borrow & renew", "Scan their card and the book with the wand, tap the date stamp, then hand the book over.", "wand", SidUI.Hex("#3F6B5C")),
                ("Returns", "Scan the book in, then put it on the returns cart: the shelf with the same colour as its sticker.", "cart", SidUI.Hex("#E98B73")),
                ("Holds", "A book waiting for them sits on the holds shelf with their name on a slip. Find it and bring it down.", "slip", SidUI.Hex("#F2C46D")),
                ("Library cards", "New members: drag a blank card into the printer, then hand them their very own card.", "card", SidUI.Hex("#6FA3D1")),
            };
            for (int i = 0; i < cols.Length; i++)
            {
                var d = cols[i]; float x = x0 + i * (cw + gap);
                var col = ArcUI.Panel(card, SidUI.Hex("#F2F5EE"), x, 196, cw, 452, SidUI.RoundLg, "Kind " + i);
                ArcUI.Panel(col.transform, d.c, 0, 0, cw, 12, SidUI.Round, "Band");
                ArcUI.Img(col.transform, SidLibraryDeskArt.Get(d.art), Color.white, cw / 2 - 70, 36, 140, 120, true);
                ArcUI.Fit(ArcUI.Txt(col.transform, d.title, 32, ArcUI.Display, ArcUI.Ink, TextAnchor.MiddleCenter, 16, 170, cw - 32, 56), 18);
                ArcUI.Fit(ArcUI.Txt(col.transform, d.body, 23, ArcUI.Bold, ArcUI.InkSoft, TextAnchor.UpperLeft, 26, 236, cw - 52, 200), 14);
                ArcFx.Pop(col, 0.3f, 0.08f + i * 0.08f);
            }
            var go = ArcUI.Btn(card, welcome ? "Open the desk!" : "Back to the desk", CloseModal, ArcUI.Look.Sage, w / 2 - 170, h - 98, 340, 76, 30, "play");
            go.name = welcome ? "Button Open the desk" : "Button Back";
            SidAudio.Play("paper", 0.5f, true);
        }

        void CloseModal()
        {
            if (modalKind == "intro") SidSave.State?.SetFlag("libdesk_intro");
            if (modal) Destroy(modal);
            modal = null; modalKind = null;
        }

        void AskLeave()
        {
            if (!running) return;
            if (modalKind == "leave") return;
            CloseModal();
            var card = ArcUI.Dialog(stage, null, "Leaving the front desk?",
                "You're still on shift: patrons keep coming. Take a break and press E at the desk to come back, or end your shift.",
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
            SidHUD.I?.Toast("You're still on shift at the Sidney Library. Press E at the desk to open it again.", SidUI.Sea, 5);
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

        /// <summary>Close the desk and walk again (the shift goes on).</summary>
        public override void Quit() => Break();

        // ================================================================== every frame
        void Update()
        {
            if (!running) return;
            var cashJob = SidJobCashier.I;
            if (!cashJob || SidJobs.Current != SidJob.Cashier || cashJob.CurrentVenue == null || cashJob.CurrentVenue.id != SidLibrary.StoreId) { Shutdown(); return; }
            var es = EventSystem.current;
            if (es && es.currentSelectedGameObject && !es.currentSelectedGameObject.GetComponent<InputField>()) es.SetSelectedGameObject(null);
            for (int i = 0; i < timers.Count; i++)
                if (Time.unscaledTime >= timers[i].at) { var a = timers[i].a; timers.RemoveAt(i); i--; try { a(); } catch (Exception ex) { Debug.LogException(ex); } }

            float dt = Dt, real = Mathf.Min(Time.unscaledDeltaTime, 0.25f);
            if (ticket == null)
            {
                waitT.text = "Waiting for the next patron" + new string('.', 1 + (int)(Time.unscaledTime * 2) % 3);
                if (!modal && (waitPoll -= dt) <= 0)
                {
                    waitPoll = 0.5f;
                    cashJob.Hurry();
                    var t = cashJob.LibTake();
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

        // ================================================================== automated checks (SidLibraryDeskAudit)
        internal Act TestAct => Doing();
        internal int TestStepIndex => stepIndex;
        internal int TestSteps => steps.Count;
        internal string TestStepList => string.Join(", ", steps.Select(s => s.act + (jobs.Count > 1 ? "" + (s.req + 1) : "")));
        internal Ticket TestTicket => ticket;
        internal Kind TestKind => CurJob != null ? CurJob.r.kind : Kind.Borrow;
        internal Genre TestGenre => CurJob?.r.book != null ? CurJob.r.book.genre : Genre.Stories;
        internal int TestStars => Stars;
        internal int TestLastStars => lastStars;
        internal int TestLastBonus => lastBonus;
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
        internal string TestScreenText => (screenTop ? screenTop.text : "") + " " + (screenBig ? screenBig.text : "") + " " + (screenLow ? screenLow.text : "");
        internal bool TestWaiting => ticket == null;
        internal string TestCustomer => ticket?.who;
        internal int TestOnCart => onCart.Count;
        internal string TestNewCardName => newCard != null && newCard.rt ? newCard.rt.GetComponentsInChildren<Text>().Select(t => t.text).LastOrDefault() : "";
        internal int TestHoldSlot(bool mine)
        {
            var j = jobs.FirstOrDefault(x => x.r.kind == Kind.Hold);
            for (int i = 0; i < 3; i++) if ((j != null && j.book == holds[i]) == mine) return i;
            return -1;
        }
        internal string TestHoldName(int i) => holdNames[i].text;
        internal void TestAge(float seconds) { waited = seconds; }
        internal float TestPatience => patience;

        /// <summary>Where something is on the screen, for a pointer: "wand", "stamp", "card", "book" (the current request's),
        /// "stack", "printer", "newcard", "handover", "hold0".."hold2", "shelf0".."shelf2" (the cart), "drop" (where the
        /// current step's thing goes), "next" (the thing it needs).</summary>
        internal Vector2 TestScreen(string what)
        {
            Vector2 p;
            if (what.StartsWith("hold") && int.TryParse(what.Substring(4), out int h) && h < 3) p = holds[h].pos;
            else if (what.StartsWith("shelf") && int.TryParse(what.Substring(5), out int s) && s < 3) p = new Vector2(CartX0 + 110, ShelfTop[s] - 40);
            else switch (what)
            {
                case "wand": p = wand.pos; break;
                case "stamp": p = stamp.pos; break;
                case "card": p = card.pos; break;
                case "book": p = CurJob?.book != null ? CurJob.book.pos : Mats[0]; break;
                case "stack": p = stack.pos; break;
                case "printer": p = PrinterIn; break;
                case "newcard": p = newCard != null ? newCard.pos : CardAt; break;
                case "handover": p = Handover; break;
                case "next": { var n = Needed(); p = n != null ? n.pos : WandAt; break; }
                default: p = DropAt() ?? WandAt; break;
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

        /// <summary>The current patron asks for these instead (request names: "Borrow: Knots and Nets", "Library card"...).</summary>
        internal void TestOrder(params string[] requests)
        {
            if (ticket == null) return;
            StopAllCoroutines(); busy = false; dragging = false; grabbed = null; serving = false;
            timers.Clear();
            var t = ticket;
            t.requests.Clear();
            var rng = new System.Random(3);
            foreach (var n in requests) { var r = Parse(n, rng); if (r != null) t.requests.Add(r); }
            foreach (var j in jobs) if (j.book != null && j.book.rt && !j.onShelf && Array.IndexOf(holds, j.book) < 0) Destroy(j.book.rt.gameObject);
            if (newCard != null && newCard.rt) Destroy(newCard.rt.gameObject);
            if (blank != null && blank.rt) Destroy(blank.rt.gameObject);
            newCard = null; blank = null;
            openBook.gameObject.SetActive(false);
            card.rt.gameObject.SetActive(false);
            wand.pos = WandAt; wand.rot = 0; wand.Sync(); stamp.pos = StampAt; stamp.Sync();
            bubbleRt.localScale = Vector3.one; customerRt.localScale = Vector3.one; customerRt.anchoredPosition = new Vector2(CustomerAt.x, -CustomerAt.y);
            var cg = customerRt.GetComponent<CanvasGroup>(); if (cg) cg.alpha = 1;
            jobs.Clear();
            Arrive(t);
        }
        internal Button TestButton(string name) => modal ? modal.GetComponentsInChildren<Button>().FirstOrDefault(b => b.name == name) : null;
        internal Button TestTopButton(string name) => screen ? screen.GetComponentsInChildren<Button>().FirstOrDefault(b => b.name == name) : null;
    }
}
