using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace SidneyHarbor.Game
{
    /// <summary>Pictures of the coffee bar (Resources/CoffeeBar, made by Tools/art_scripts/art/make_coffee_bar.py).</summary>
    public static class SidCoffeeArt
    {
        static readonly Dictionary<string, Sprite> cache = new Dictionary<string, Sprite>();
        public static Sprite Get(string name)
        {
            string path = "CoffeeBar/" + name;
            if (cache.TryGetValue(path, out var s) && s) return s;
            s = Resources.Load<Sprite>(path);
            if (!s) { var t = Resources.Load<Texture2D>(path); if (t) s = Sprite.Create(t, new Rect(0, 0, t.width, t.height), new Vector2(0.5f, 0.5f), 100); }
            if (!s) { Debug.LogWarning("Coffee bar art missing: " + path); s = SidArcadeArt.Blank; }
            return cache[path] = s;
        }
    }

    /// <summary>The barista's screen at Morning Tide Coffee House: the café cashier job (SidJobCashier, venue "cafe") opens it
    /// instead of the plain E-to-scan register.  The customer at the counter shows in the pick-up window and orders one of
    /// three drinks, each made its own way at the bar:
    /// <list type="bullet">
    /// <item><b>Cup of coffee</b>: a mug under the machine, brew a shot, top up from the kettle, serve.</item>
    /// <item><b>Latte</b>: a mug, brew, hold the milk jug to steam it (let go in the green), pour it in (a heart!), serve.</item>
    /// <item><b>Mocha</b>: a mug, shake in cocoa, brew, whipped cream on top, serve.</item>
    /// </list>
    /// Some customers also want a pastry from the platter on the counter (a blueberry scone, a croissant or a cinnamon
    /// bun), and a few want only a pastry: it's dragged from the platter onto a plate at the pick-up mat, one step.  The
    /// kettle, the cocoa and the whipped cream stand on the toppings shelf on the wall above the platter.
    /// Everything is dragged (or simply clicked: the item then goes where it belongs on its own).  The order ticket on the
    /// left lists the steps and lights the next one; the hint line says it in words.  If nothing happens for a few
    /// seconds the next item glows, then wiggles, then a hand shows the move.  The first time a step comes up Rosa explains
    /// it and the hand shows it straight away (a tutorial spread over the first orders, the first being a plain cup
    /// of coffee); the very first visit opens with the menu card.  The badge under the customer shows the stars they'd
    /// give now and the tip that goes with them: 3 stars, one less for extra-hot milk and one for each long wait
    /// (<see cref="PatienceFor"/>; the clock stops while Rosa explains a new step).  Serving pays the cashier job (once per
    /// customer, as before) plus a townsperson's tip (<see cref="TipFor"/>), the customer beams, and the next one steps up.
    /// Exit asks: keep brewing, take a break (the shift goes on, E at the register opens the bar again) or end the shift.</summary>
    public sealed class SidCoffeeBar : SidMini
    {
        public const float SW = 1920, SH = 1080, W = 1840, H = 850;
        const float StageX = 40, StageY = 208;

        // ================================================================== the menu
        public enum Step { Cup, Cocoa, Brew, Water, Steam, Pour, Cream, Serve, Bag, Pastry }

        public sealed class Drink
        {
            public string id, name, brief, ask; public int price; public Color color, liquid; public Step[] steps;
        }

        public static readonly Drink Coffee = new Drink
        {
            id = "coffee", name = "Cup of coffee", brief = "coffee", ask = "A cup of coffee, please!", price = 50, color = SidUI.Hex("#9A6440"), liquid = SidUI.Hex("#6B4128"),
            steps = new[] { Step.Cup, Step.Brew, Step.Water, Step.Serve }
        };
        public static readonly Drink Latte = new Drink
        {
            id = "latte", name = "Latte", brief = "latte", ask = "Could I get a latte?", price = 60, color = SidUI.Hex("#D9A066"), liquid = SidUI.Hex("#C7956A"),
            steps = new[] { Step.Cup, Step.Brew, Step.Steam, Step.Pour, Step.Serve }
        };
        public static readonly Drink Mocha = new Drink
        {
            id = "mocha", name = "Mocha", brief = "mocha", ask = "One mocha, please!", price = 60, color = SidUI.Hex("#B5654E"), liquid = SidUI.Hex("#5A3020"),
            steps = new[] { Step.Cup, Step.Cocoa, Step.Brew, Step.Cream, Step.Serve }
        };
        /// <summary>A player's order with nothing to make in it (a loaf, a London fog): handed over in a bag.</summary>
        public static readonly Drink BagOrder = new Drink { id = "bag", name = "Bakery bag", brief = "bag", ask = "Just my order, please!", color = SidUI.Hex("#C2925F"), steps = new[] { Step.Bag } };
        public static readonly Drink[] Menu = { Coffee, Latte, Mocha };

        /// <summary>A pastry from the platter on the counter: dragged onto a plate at the pick-up mat (one step).</summary>
        public sealed class Pastry
        {
            public string id, name, label, art; public int price; public Color color;
        }
        public static readonly Pastry Scone = new Pastry { id = "scone", name = "Blueberry scone", label = "Scone", art = "pastry_scone", price = 40, color = SidUI.Hex("#6E78B8") };
        public static readonly Pastry Croissant = new Pastry { id = "croissant", name = "Croissant", label = "Croissant", art = "pastry_croissant", price = 40, color = SidUI.Hex("#D99A45") };
        public static readonly Pastry Bun = new Pastry { id = "bun", name = "Cinnamon bun", label = "Cinnamon bun", art = "pastry_bun", price = 50, color = SidUI.Hex("#B8743F") };
        public static readonly Pastry[] Pastries = { Scone, Croissant, Bun };

        /// <summary>The drink an order line names ("Latte", "Cup of coffee"...), or null.</summary>
        public static Drink Find(string name)
        {
            if (string.IsNullOrEmpty(name)) return null;
            foreach (var d in Menu) if (string.Equals(d.name, name, StringComparison.OrdinalIgnoreCase) || string.Equals(d.id, name, StringComparison.OrdinalIgnoreCase)) return d;
            return null;
        }
        /// <summary>The pastry an order line names ("Blueberry scone", "scone", "Croissant"...), or null.</summary>
        public static Pastry FindPastry(string name)
        {
            if (string.IsNullOrEmpty(name)) return null;
            foreach (var p in Pastries)
                if (string.Equals(p.name, name, StringComparison.OrdinalIgnoreCase) || string.Equals(p.id, name, StringComparison.OrdinalIgnoreCase) || string.Equals(p.label, name, StringComparison.OrdinalIgnoreCase)) return p;
            return null;
        }

        /// <summary>The steps of an order: the drink's (a pastry with it is plated any time on the side, see
        /// <see cref="Side"/>; serving waits for it), or one step for a pastry alone (plating it hands it over).</summary>
        public static Step[] StepsFor(Drink d, Pastry p)
        {
            if (d != null) return d.steps;
            return p != null ? new[] { Step.Pastry } : new Step[0];
        }

        /// <summary>What the customer says when they order.</summary>
        public static string Ask(Drink d, Pastry p)
        {
            if (d == BagOrder) return d.ask;
            if (d != null && p != null) return "A " + d.brief + " and a " + p.name.ToLowerInvariant() + ", please!";
            if (p != null) return "Just a " + p.name.ToLowerInvariant() + ", please!";
            return d?.ask ?? "";
        }

        /// <summary>The order's name on the ticket ("Latte", "Croissant", "Mocha + Scone").</summary>
        public static string OrderName(Drink d, Pastry p) => d != null && p != null ? d.name + " + " + p.label : d != null ? d.name : p?.name ?? "";

        string Label(Step s)
        {
            switch (s)
            {
                case Step.Cup: return "Mug under the machine";
                case Step.Cocoa: return "Shake in cocoa";
                case Step.Brew: return "Brew a shot";
                case Step.Water: return "Top up with hot water";
                case Step.Steam: return "Steam the milk";
                case Step.Pour: return "Pour in the milk";
                case Step.Cream: return "Whipped cream on top";
                case Step.Serve: return pastry != null ? "Serve the drink" : "Serve it";
                case Step.Pastry: return "Plate the " + (pastry != null ? pastry.label.ToLowerInvariant() : "pastry");
                default: return "Hand over the bag";
            }
        }
        string HintFor(Step s)
        {
            switch (s)
            {
                case Step.Cup: return "Drag a clean mug onto the machine's drip tray.";
                case Step.Cocoa: return "Drag the cocoa tin over the mug to shake some in.";
                case Step.Brew: return "Press the round brew button on the machine.";
                case Step.Water: return "Drag the kettle over the mug to top it up.";
                case Step.Steam: return "Press and hold the milk jug to steam it. Let go when it's in the green!";
                case Step.Pour: return "Drag the milk jug over the mug to pour.";
                case Step.Cream: return "Drag the whipped cream over the mug.";
                case Step.Serve: return pastry != null ? "Drag the drink to the pick-up mat, next to the plate." : "Drag the drink to the pick-up mat.";
                case Step.Pastry: return "Drag the " + (pastry != null ? pastry.name.ToLowerInvariant() : "pastry") + " from the platter to the pick-up mat.";
                default: return "Drag the bag to the pick-up mat.";
            }
        }
        /// <summary>What Rosa says the first time a step comes up.</summary>
        string Coach(Step s)
        {
            switch (s)
            {
                case Step.Cup: return "Every drink starts with a clean mug. Drag one from the stack onto the drip tray, under the spouts.";
                case Step.Cocoa: return "Mochas get cocoa first. Drag the tin over the mug and give it a little shake.";
                case Step.Brew: return "Now the coffee! Press the round button and the machine pours a shot.";
                case Step.Water: return "A cup of coffee is a shot topped up with hot water. Drag the kettle over the mug.";
                case Step.Steam: return "Hold the milk jug down and the wand steams it. Let go when the needle is in the green part.";
                case Step.Pour: return "Lovely foam! Drag the jug over the mug and pour. Look, a heart!";
                case Step.Cream: return "The best bit: drag the whipped cream over the mug for a big swirl.";
                case Step.Serve: return "All done! Drag the mug to the pick-up mat in the window.";
                case Step.Pastry: return Side ? "This order comes with a pastry! Plate it any time, even while the coffee brews: drag it from the platter to the pick-up mat."
                    : "Pastries wait on the platter on the counter. Drag the one on the ticket to the pick-up mat: it goes on a plate.";
                default: return "This order is ready in a bag. Drag it to the pick-up mat.";
            }
        }

        /// <summary>One customer's order (SidJobCashier.CafeTake): a drink, a pastry, or both.</summary>
        public sealed class Ticket
        {
            public string who, face; public bool player; public uint serial; public Drink drink; public Pastry pastry;
            public readonly List<string> extras = new List<string>();
        }

        // ================================================================== how happy the customer is
        /// <summary>Coins a townsperson tips for a drink served with this many stars (on top of the job's pay).</summary>
        public static int TipFor(int stars) => stars >= 3 ? SidEconomy.TipGreat : stars == 2 ? SidEconomy.TipGood : 0;
        /// <summary>Seconds of making (tips and menus don't count) before a customer starts to lose patience: a star goes
        /// then, another after twice as long.</summary>
        public static float PatienceFor(int steps) => 20 + 9 * steps;

        // ================================================================== state
        public static SidCoffeeBar Current => Active as SidCoffeeBar;
        public static bool IsOpen => Current;

        RectTransform screen, stage, scene, clip;
        ArcPointer input;
        Text hintT, stepT, servedT, coinsT;
        Image stepDot, meterFill;
        ArcToast toast;
        GameObject modal; string modalKind;
        Ticket ticket; Drink drink; Pastry pastry; Step[] steps = new Step[0]; int stepIndex;
        bool busy, dragging, steaming, pressed, hot, serving;
        Thing grabbed; Vector2 grabOffset, pressAt; float pressTime;
        float idle, wiggleClock, waitPoll, gauge, steamSfx;
        float waited, patience; int lostTime, lastStars, lastTip, lastPay;
        int perfectRun;
        bool learning;
        bool plated, plating;           // the side pastry of a drink order: on its plate / on its way there
        /// <summary>A drink order with a pastry: the pastry is plated any time, on the side of the drink's steps.</summary>
        bool Side => drink != null && drink != BagOrder && pastry != null;
        /// <summary>The drink is ready to serve but its pastry isn't plated yet: serving waits for it.</summary>
        bool PastryDue => Side && !plated && stepIndex < steps.Length && Cur == Step.Serve;
        /// <summary>What the player should do now: the current step, or the pastry when serving waits for it.</summary>
        Step Doing => PastryDue ? Step.Pastry : Cur;
        Thing PastryThing => shelf[Mathf.Max(0, Array.IndexOf(Pastries, pastry))];
        Image pDot, pCheck, pRow; Text pLabel, pPlus;
        Color Tint => drink != null ? drink.color : pastry != null ? pastry.color : SidUI.Hex("#6FB8AC");
        /// <summary>Stars the customer would give right now: 3, one less for extra-hot milk and for each long wait (at least 1).</summary>
        int Stars => Mathf.Clamp(3 - lostTime - (hot ? 1 : 0), 1, 3);

        sealed class Thing
        {
            public string name; public RectTransform rt; public Image img; public Vector2 home, pos, size; public float rot, homeRot;
            public Rect hit;                    // relative to the centre
            public Image glow;
            public bool Contains(Vector2 p) => hit.Contains(p - pos);
            public void Sync() { if (!rt) return; rt.anchoredPosition = new Vector2(pos.x, -pos.y); rt.localRotation = Quaternion.Euler(0, 0, -rot); }
        }
        Thing stack, button, jug, kettle, cocoa, cream, bag, mug, coaster, treat;
        readonly Thing[] shelf = new Thing[3];          // the pastries on the platter, in Pastries order
        Image liquid, crema, cocoaDust, heart, creamTop, streamImg, gaugeFill, gaugeNeedle, treatArt;
        RectTransform gaugeRt, customerRt, bubbleRt, waitNote, coachRt, ticketRt, handRt, nameRt, queueRt, moodRt;
        Text bubbleT, nameT, queueT, coachT, waitT, moodT;
        readonly Image[] moodStars = new Image[3];
        Image portrait;
        readonly List<(Image dot, Text num, Image check, Text label, Image row)> rows = new List<(Image, Text, Image, Text, Image)>();
        float handClock;

        // the bar's fixed spots (stage px, centres)
        // the pick-up mat stands on the window's ledge, right under the customer, as if handing the order over (its centre)
        static readonly Vector2 Mat = new Vector2(1665, 498);
        static readonly Vector2 Tray = new Vector2(768, 649), Pickup = Mat + new Vector2(0, -81), Wand = new Vector2(1012, 660),
            Spout = new Vector2(760, 592), PortraitAt = new Vector2(1655, 262),
            // the customer's box, in the top part of the pick-up window (window frame 1500-1810 x 30-500, its ledge 486-534)
            CustomerAt = new Vector2(1505, 40),
            // a plated pastry (the centre of its 140 x 118 group: the plate is 38 px lower) alone on the mat, or beside the mug
            PlateSolo = Mat + new Vector2(0, -34), PlateBeside = Mat + new Vector2(80, -16), MugBeside = Mat + new Vector2(-40, -86);
        // the pastry platter on the counter (top-left, size); its pastries sit in a row on doilies at these x
        const float PlatterX = 1150, PlatterY = 700, PlatterW = 520, PlatterH = 96, PastryW = 150, PastryH = 114;
        static readonly float[] PlatterSlots = { 100, 260, 420 };
        Vector2 PlateAt => drink != null ? PlateBeside : PlateSolo;
        Vector2 MugAt => pastry != null ? MugBeside : Pickup;
        const float GreenMin = 0.62f, GreenMax = 0.86f;
        static readonly Color Espresso = SidUI.Hex("#4A2A18"), CremaC = SidUI.Hex("#C98A55"), Milk = SidUI.Hex("#FFF8EE"), Water = SidUI.Hex("#BFE3EE");

        Vector2 Rim => mug.pos + new Vector2(-8, -15);

        // ================================================================== opening
        /// <summary>Opens the bar for the player working the café's register (or brings it to the front).</summary>
        public static SidCoffeeBar Open()
        {
            if (Current) return Current;
            if (Active || !SidGame.I) return null;
            var b = new GameObject("Coffee bar").AddComponent<SidCoffeeBar>();
            b.Show();
            return b;
        }

        /// <summary>The tutorial's look behind the counter (SidSlideTour): the bar as a shift sees it (the coffee machine,
        /// the pastries, Recipes and Pick-up), but no shift, no customers and no coins (nothing on it answers: the tutorial holds the clicks).</summary>
        internal static SidCoffeeBar Preview()
        {
            if (Current || Active || !SidGame.I) return null;
            var b = new GameObject("Coffee bar (tutorial)").AddComponent<SidCoffeeBar>();
            b.preview = true;
            b.Show();
            return b;
        }
        /// <summary>Put the tutorial's preview away (a real shift's bar is left alone).</summary>
        internal static void EndPreview() { var b = Current; if (b && b.preview) b.Shutdown(); }
        bool preview;

        void Show()
        {
            SidGame.I.SetMode(SidGame.GameMode.Minigame);
            Active = this;
            var bg = SidUI.Panel(SidUI.RootRT, SidUI.Hex("#2E2620"), null, "Coffee bar screen");
            bg.sprite = null; bg.raycastTarget = true;
            root = ((RectTransform)bg.transform).Fill();
            root.SetAsLastSibling();
            screen = ArcFit.Make(root, new Vector2(SW, SH), "Screen", 2.2f);
            ArcUI.Img(screen, ChoreArt.Gradient(SidUI.Hex("#F3E7D3"), SidUI.Hex("#E2CDAE")), Color.white, 0, 0, SW, SH, false).name = "Wall";
            BuildFrame();
            BuildStage();
            SidGame.EscapeHandlers.Add(OnEscape);
            SidAudio.Play("ui_open", 0.6f, true);
            running = true;
            Waiting();
            var s = SidSave.State;
            if (!preview && s != null && !s.Flag("coffeebar_intro")) ShowMenuCard(true);
        }

        // ================================================================== the frame: top bar and hint line
        void BuildFrame()
        {
            var bar = ArcUI.Panel(screen, ArcUI.A(SidUI.Hex("#FFF9EE"), 0.96f), 0, 0, SW, 104, null, "Top bar"); bar.sprite = null;
            ArcUI.Panel(screen, SidUI.Hex("#6FB8AC"), 0, 100, SW, 6, null, "Trim").sprite = null;
            var recipes = ArcUI.Btn(screen, "Recipes", () => ShowMenuCard(false), ArcUI.Look.Cream, 30, 16, 230, 72, 27, "menu");
            recipes.name = "Button Recipes";
            MiniDrink(screen, Latte, 340, 50, 0.5f);
            ArcUI.Fit(ArcUI.Txt(screen, SidCoffeeShop.ShortName + " · Coffee bar", 46, ArcUI.Display, ArcUI.Ink, TextAnchor.MiddleLeft, 392, 12, SW - 720 - 392, 80, "Title"), 26);
            servedT = ArcUI.Chip(screen, "check", "", SW - 690, 24, 190, 56, ArcUI.Good);
            coinsT = ArcUI.Chip(screen, "coin", "", SW - 486, 24, 210, 56, ArcUI.GoldDark);
            var exit = ArcUI.Btn(screen, "Exit", AskLeave, ArcUI.Look.Coral, SW - 250, 16, 220, 72, 27, "cross");
            exit.name = "Button Exit";
            RefreshChips();

            var status = ArcUI.Panel(screen, ArcUI.Card, 40, 118, SW - 80, 74, SidUI.RoundLg, "Status");
            var o = status.gameObject.AddComponent<Outline>(); o.effectColor = ArcUI.Line; o.effectDistance = new Vector2(2, -2);
            stepDot = ArcUI.Panel(status.transform, SidUI.Hex("#6FB8AC"), 14, 9, 56, 56, SidUI.Circle, "Step");
            stepT = ArcUI.Txt(stepDot.transform, "", 28, ArcUI.Display, Color.white, TextAnchor.MiddleCenter, 0, 0, 56, 56);
            hintT = ArcUI.Fit(ArcUI.Txt(status.transform, "", 29, ArcUI.Bold, ArcUI.Ink, TextAnchor.MiddleLeft, 88, 0, SW - 80 - 88 - 380, 74, "Hint"), 16);
            meterFill = ArcUI.Bar(status.transform, SW - 80 - 330, 26, 300, 22, SidUI.Hex("#6FB8AC"), 0, SidUI.Hex("#EFE3D0"));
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

        // ================================================================== the bar itself
        void BuildStage()
        {
            stage = ArcUI.Box(screen, "Stage", StageX, StageY, W, H);
            var sh = ArcUI.Panel(stage, new Color(0, 0, 0, 0.22f), -12, -6, W + 24, H + 26, SidUI.Soft, "Shadow");
            ArcUI.Panel(stage, SidUI.Hex("#FFF7E8"), -8, -8, W + 16, H + 16, SidUI.RoundLg, "Rim");
            var c = ArcUI.Panel(stage, SidUI.Hex("#F3E6D2"), 0, 0, W, H, SidUI.RoundLg, "Scene");
            c.raycastTarget = true;
            c.gameObject.AddComponent<Mask>().showMaskGraphic = true;
            clip = (RectTransform)c.transform;
            scene = ArcUI.Box(clip, "Content", 0, 0, W, H);
            ArcUI.Img(scene, SidCoffeeArt.Get("backdrop"), Color.white, 0, 0, W, H, false).name = "Backdrop";
            input = ArcPointer.On(c);
            input.down = uv => OnDown(Vector2.Scale(uv, new Vector2(W, H)));
            toast = new ArcToast(stage, 60);

            // the customer side
            BuildCustomer();
            // the pastry platter on the counter: a scone, a croissant and a cinnamon bun, each with its name in front
            ArcUI.Img(scene, SidCoffeeArt.Get("platter"), Color.white, PlatterX, PlatterY, PlatterW, PlatterH, false).name = "Pastry platter";
            for (int i = 0; i < Pastries.Length; i++)
            {
                var p = Pastries[i];
                float cx = PlatterX + PlatterSlots[i], cy = PlatterY - 2;
                shelf[i] = Make(p.name, p.art, cx, cy, PastryW, PastryH, Rect.MinMaxRect(-72, -50, 72, 56));
                // its name tag sits in front of it (as wide as its name)
                var tag = ArcUI.Panel(scene, SidUI.Hex("#FFFBF3"), 0, 0, 96, 32, SidUI.Pill, "Tag " + p.id);
                var to = tag.gameObject.AddComponent<Outline>(); to.effectColor = ArcUI.Line; to.effectDistance = new Vector2(1.5f, -1.5f);
                var lt = ArcUI.Txt(tag.transform, p.label, 17, ArcUI.Heavy, ArcUI.Ink, TextAnchor.MiddleCenter, 0, 0, 96, 32, "Label");
                lt.horizontalOverflow = HorizontalWrapMode.Overflow;
                float tw = Mathf.Clamp(lt.preferredWidth + 22, 74, 140);
                tag.rectTransform.CC(cx, PlatterY + PlatterH + 2, tw, 32);
                lt.rectTransform.CC(tw / 2, 16, tw, 32);
            }
            // things on the counter (back to front)
            coaster = Make("Pick-up mat", "coaster", Mat.x, Mat.y, 240, 90, Rect.MinMaxRect(-110, -40, 110, 40));
            var pick = ArcUI.Txt(coaster.rt, "PICK-UP", 20, ArcUI.Heavy, new Color(1, 1, 1, 0.9f), TextAnchor.MiddleCenter, 0, 30, 240, 30); pick.name = "Pick-up label";
            stack = Make("Mug stack", "mug_stack", 475, 615, 190, 190, Rect.MinMaxRect(-90, -80, 90, 90));
            ArcUI.Img(scene, SidCoffeeArt.Get("machine"), Color.white, 560, 330, 480, 440, false).name = "Machine";
            button = Make("Brew button", "button", 872, 552, 84, 84, Rect.MinMaxRect(-48, -48, 48, 48));
            // the stream from the spouts / kettle / jug
            streamImg = ArcUI.Panel(scene, Espresso, 0, 0, 8, 10, SidUI.Pill, "Stream"); streamImg.gameObject.SetActive(false);
            // the mug and what goes in it (all on the mug's canvas)
            var mg = ArcUI.Box(scene, "Mug", 0, 0, 160, 170);
            mg.pivot = new Vector2(0.5f, 0.5f);
            ArcUI.Img(mg, SidCoffeeArt.Get("mug"), Color.white, 0, 0, 160, 170, false).name = "Mug art";
            cocoaDust = Over(mg, "mug_cocoa", "Cocoa"); liquid = Over(mg, "mug_liquid", "Liquid"); crema = Over(mg, "mug_crema", "Crema");
            heart = Over(mg, "mug_heart", "Heart"); creamTop = Over(mg, "mug_cream", "Cream");
            liquid.transform.SetSiblingIndex(1);
            var hr = heart.rectTransform; hr.pivot = new Vector2(72f / 160, 1 - 72f / 170); hr.anchoredPosition = new Vector2(72, -72);
            mug = new Thing { name = "Mug", rt = mg, size = new Vector2(160, 170), hit = Rect.MinMaxRect(-70, -40, 70, 80), home = Tray, pos = Tray };
            mug.glow = Glow(mg, 190); mug.glow.transform.SetAsFirstSibling();
            mg.gameObject.SetActive(false);
            // a pastry on its plate (taken from the platter, plated at the pick-up mat)
            var tg = ArcUI.Box(scene, "Plated pastry", 0, 0, 140, 118);
            tg.pivot = new Vector2(0.5f, 0.5f);
            ArcUI.Img(tg, SidCoffeeArt.Get("plate"), Color.white, 0, 76, 140, 42, false).name = "Plate";
            treatArt = ArcUI.Img(tg, SidCoffeeArt.Get(Scone.art), Color.white, 15, 8, 110, 84, false); treatArt.name = "Pastry";
            treat = new Thing { name = "Plated pastry", rt = tg, size = new Vector2(140, 118), hit = Rect.MinMaxRect(-66, -50, 66, 59), home = PlateSolo, pos = PlateSolo };
            treat.glow = Glow(tg, 160); treat.glow.transform.SetAsFirstSibling();
            tg.gameObject.SetActive(false);
            jug = Make("Milk jug", "jug", 1017, 683, 130, 160, Rect.MinMaxRect(-60, -50, 60, 78));
            // the toppings shelf on the wall (in the backdrop: 1015-1425, its top at y 418), clear of the pick-up window
            kettle = Make("Kettle", "kettle", 1120, 348, 190, 160, Rect.MinMaxRect(-80, -40, 80, 74));
            cocoa = Make("Cocoa tin", "cocoa", 1265, 347, 110, 150, Rect.MinMaxRect(-46, -62, 46, 72));
            cream = Make("Whipped cream", "cream", 1362, 337, 90, 170, Rect.MinMaxRect(-36, -76, 36, 84));
            bag = Make("Bag", "bag", 1745, 640, 110, 135, Rect.MinMaxRect(-48, -52, 48, 64));   // on the counter below the window
            bag.rt.gameObject.SetActive(false);
            // the steam gauge beside the jug
            gaugeRt = ArcUI.Box(scene, "Steam gauge", 1094, 502, 44, 190);
            ArcUI.Panel(gaugeRt, SidUI.Hex("#FFFBF3"), 0, 0, 44, 190, SidUI.Pill, "Track").gameObject.AddComponent<Outline>().effectColor = ArcUI.Line;
            ArcUI.Panel(gaugeRt, ArcUI.A(ArcUI.Good, 0.35f), 6, 10 + 170 * (1 - GreenMax), 32, 170 * (GreenMax - GreenMin), SidUI.Round, "Green");
            gaugeFill = ArcUI.Panel(gaugeRt, SidUI.Hex("#F3B27A"), 10, 180, 24, 0, SidUI.Pill, "Fill");
            gaugeNeedle = ArcUI.Panel(gaugeRt, ArcUI.Ink, -6, 0, 56, 6, SidUI.Pill, "Needle");
            ArcUI.Emoji(gaugeRt, "droplet", 22, 212, 34);
            gaugeRt.gameObject.SetActive(false);

            // the order ticket and Rosa's tips
            ticketRt = ArcUI.Box(scene, "Ticket", 24, 24, 330, 570);
            coachRt = ArcUI.Box(scene, "Rosa", 24, 610, 330, 220);
            ArcUI.CardPanel(coachRt, 0, 0, 330, 220, SidUI.Hex("#FFFBF3"), false);
            var face = SidUI.Portrait("rosa");
            var disc = ArcUI.Panel(coachRt, SidUI.Hex("#F6EBD8"), 16, 16, 76, 76, SidUI.Circle, "Face");
            disc.gameObject.AddComponent<Mask>().showMaskGraphic = true;
            if (face) ArcUI.Img(disc.transform, face, Color.white, 0, 0, 76, 76, true).name = "Rosa";
            ArcUI.Txt(coachRt, "ROSA'S TIP", 18, ArcUI.Heavy, ArcUI.SageDark, TextAnchor.MiddleLeft, 106, 22, 210, 28);
            ArcUI.Txt(coachRt, "Head barista", 18, ArcUI.Bold, ArcUI.InkSoft, TextAnchor.MiddleLeft, 106, 50, 210, 28);
            coachT = ArcUI.Txt(coachRt, "", 21, ArcUI.Bold, ArcUI.Ink, TextAnchor.UpperLeft, 18, 104, 296, 110, "Tip");
            coachT.lineSpacing = 0.95f;
            ArcUI.Fit(coachT, 14); coachT.verticalOverflow = VerticalWrapMode.Truncate;
            coachRt.gameObject.SetActive(false);

            // the pointing hand (fingertip at its 30, 8 of 110 x 140)
            handRt = ArcUI.Img(scene, SidCoffeeArt.Get("hand"), Color.white, 0, 0, 96, 122, true).rectTransform;
            handRt.name = "Hand"; handRt.pivot = new Vector2(30f / 110, 1 - 8f / 140); handRt.gameObject.SetActive(false);
            NoRays();
        }

        Image Over(RectTransform parent, string art, string name)
        {
            var i = ArcUI.Img(parent, SidCoffeeArt.Get(art), new Color(1, 1, 1, 0), 0, 0, 160, 170, false);
            i.name = name;
            return i;
        }

        Thing Make(string name, string art, float cx, float cy, float w, float h, Rect hit)
        {
            var g = ArcUI.Box(scene, name, 0, 0, w, h).CC(cx, cy, w, h);
            var t = new Thing { name = name, rt = g, size = new Vector2(w, h), hit = hit, home = new Vector2(cx, cy), pos = new Vector2(cx, cy) };
            t.glow = Glow(g, Mathf.Max(w, h) * 1.15f);
            t.img = ArcUI.Img(g, SidCoffeeArt.Get(art), Color.white, 0, 0, w, h, false);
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
            // a compact box over the window: the bubble at the top, the face, the mood badge at the bottom (300 x 370)
            customerRt = ArcUI.Box(scene, "Customer", CustomerAt.x, CustomerAt.y, 300, 370);
            var ring = ArcUI.Panel(customerRt, SidUI.Hex("#FFF7E8"), 0, 0, 204, 204, SidUI.Circle, "Ring");
            ring.rectTransform.CC(150, 222, 204, 204);
            var disc = ArcUI.Panel(customerRt, SidUI.Hex("#F6EBD8"), 0, 0, 186, 186, SidUI.Circle, "Face");
            disc.rectTransform.CC(150, 222, 186, 186);
            disc.gameObject.AddComponent<Mask>().showMaskGraphic = true;
            portrait = ArcUI.Img(disc.transform, null, Color.white, 0, 0, 186, 186, true); portrait.name = "Portrait";
            // how happy they are: the stars they'd give now and the tip that comes with them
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
            nameRt = ArcUI.Panel(scene, SidUI.Hex("#FFFBF3"), 0, 0, 220, 36, SidUI.Pill, "Name").rectTransform.CC(PortraitAt.x, 22, 220, 36);   // on top of the window frame
            nameT = ArcUI.Fit(ArcUI.Txt(nameRt, "", 21, ArcUI.Heavy, ArcUI.Ink, TextAnchor.MiddleCenter, 8, 0, 204, 36), 12);
            // the queue: on the counter just below the window's ledge
            queueRt = ArcUI.Panel(scene, SidUI.Hex("#F6EBD8"), 0, 0, 170, 30, SidUI.Pill, "Queue").rectTransform.CC(PortraitAt.x, 600, 170, 30);
            var qo = queueRt.gameObject.AddComponent<Outline>(); qo.effectColor = ArcUI.Line; qo.effectDistance = new Vector2(1.5f, -1.5f);
            queueT = ArcUI.Fit(ArcUI.Txt(queueRt, "", 18, ArcUI.Bold, ArcUI.InkSoft, TextAnchor.MiddleCenter, 8, 0, 154, 30), 11);
            waitNote = ArcUI.Panel(scene, ArcUI.A(SidUI.Hex("#FFFBF3"), 0.92f), 1525, 180, 260, 110, SidUI.RoundLg, "Waiting").rectTransform;
            waitT = ArcUI.Fit(ArcUI.Txt(waitNote, "", 22, ArcUI.Bold, ArcUI.InkSoft, TextAnchor.MiddleCenter, 14, 0, 232, 110), 13);
            customerRt.gameObject.SetActive(false); nameRt.gameObject.SetActive(false); queueRt.gameObject.SetActive(false);
        }

        // ================================================================== customers
        void Waiting()
        {
            ticket = null; drink = null; pastry = null; steps = new Step[0]; stepIndex = 0;
            serving = false; busy = false; steaming = false; dragging = false; grabbed = null;
            customerRt.gameObject.SetActive(false); nameRt.gameObject.SetActive(false); queueRt.gameObject.SetActive(false);
            waitNote.gameObject.SetActive(true);
            waitT.text = "Waiting for the next customer…";
            SidUI.Clear(ticketRt); rows.Clear();
            var card = ArcUI.CardPanel(ticketRt, 0, 0, 330, 570);
            ArcUI.Emoji(card.transform, "hourglass", 165, 200, 96);
            ArcUI.Txt(card.transform, "No order yet", 34, ArcUI.Display, ArcUI.Ink, TextAnchor.MiddleCenter, 20, 270, 290, 50);
            ArcUI.Txt(card.transform, "The next customer's order shows up here.", 22, ArcUI.Body, ArcUI.InkSoft, TextAnchor.UpperCenter, 30, 330, 270, 90);
            NoRays();
            ResetMug(); ResetTreat();
            coachRt.gameObject.SetActive(false);
            gaugeRt.gameObject.SetActive(false);
            bag.rt.gameObject.SetActive(false);
            if (stepDot) stepDot.color = SidUI.Hex("#6FB8AC");
            if (stepT) stepT.text = "";
            ArcUI.SetBar(meterFill, 0);
            SetHint("Customers line up at the counter. The next one will be here in a moment.");
            waitPoll = 0;
        }

        void ResetMug()
        {
            mug.rt.gameObject.SetActive(false);
            mug.rt.localScale = Vector3.one;
            mug.pos = Tray; mug.rot = 0; mug.Sync();
            SetA(liquid, 0); SetA(crema, 0); SetA(cocoaDust, 0); SetA(heart, 0); SetA(creamTop, 0);
            heart.rectTransform.localScale = Vector3.one; creamTop.rectTransform.localScale = Vector3.one;
            gauge = 0; hot = false;
            var mc = mug.rt.GetComponent<CanvasGroup>(); if (mc) mc.alpha = 1;
        }

        void ResetTreat()
        {
            plated = false; plating = false;
            treat.rt.gameObject.SetActive(false);
            treat.rt.localScale = Vector3.one; treat.pos = PlateSolo; treat.rot = 0; treat.Sync();
            var cg = treat.rt.GetComponent<CanvasGroup>(); if (cg) cg.alpha = 1;
        }

        static void SetA(Image i, float a) { var c = i.color; c.a = a; i.color = c; }

        void Arrive(Ticket t)
        {
            ticket = t; drink = t.drink; pastry = t.pastry; steps = StepsFor(drink, pastry);
            stepIndex = 0; idle = 0; wiggleClock = 0; handClock = 0;
            hot = false; gauge = 0;
            waited = 0; lostTime = 0; patience = PatienceFor(steps.Length + (Side ? 1 : 0));
            UpdateMood(false);
            waitNote.gameObject.SetActive(false);
            customerRt.gameObject.SetActive(true); nameRt.gameObject.SetActive(true);
            var face = SidUI.Portrait(t.face);
            portrait.sprite = face; portrait.color = face ? Color.white : new Color(1, 1, 1, 0);
            SidUI.Clear(portrait.transform);
            if (!face) { var m = SidUI.Monogram(portrait.transform, t.who, 186, SidUI.SoftTint(t.who)); m.rectTransform.CC(93, 93, 186, 186); }
            bubbleT.text = Ask(drink, pastry);
            nameT.text = t.who + (t.player ? " (player)" : "");
            StartCoroutine(SlideIn());
            SidAudio.Play("chime_soft", 0.5f, true);
            bag.rt.gameObject.SetActive(drink == BagOrder);
            if (drink == BagOrder) { bag.pos = bag.home; bag.rot = 0; bag.Sync(); }
            BuildTicket();
            EnterStep();
        }

        void BuildTicket()
        {
            SidUI.Clear(ticketRt); rows.Clear();
            var card = ArcUI.CardPanel(ticketRt, 0, 0, 330, 570);
            ArcUI.Panel(card.transform, Tint, 14, 12, 302, 10, SidUI.Pill, "Band");
            ArcUI.Fit(ArcUI.Txt(card.transform, ("Order for " + ticket.who).ToUpperInvariant(), 18, ArcUI.Heavy, ArcUI.A(ArcUI.InkSoft, 0.9f), TextAnchor.MiddleCenter, 20, 28, 290, 28), 12);
            bool both = drink != null && pastry != null;
            ArcUI.Fit(ArcUI.Txt(card.transform, drink != null ? drink.name : pastry.name, 40, ArcUI.Display, ArcUI.Ink, TextAnchor.MiddleCenter, 16, 58, 298, 54, "Drink"), 22);
            if (both) ArcUI.Fit(ArcUI.Txt(card.transform, "and a " + pastry.name.ToLowerInvariant(), 22, ArcUI.Heavy, pastry.color, TextAnchor.MiddleCenter, 16, 108, 298, 30, "Pastry"), 14);
            MiniOrder(card.transform, drink, pastry, 165, both ? 196 : 180, both ? 0.6f : 0.78f);
            float top = both ? 254 : 262, room = 560 - top - (ticket.extras.Count > 0 ? 46 : 0);
            int lines = steps.Length + (Side ? 1 : 0);
            float step = Mathf.Min(56, room / Mathf.Max(1, lines)), y = top;
            pRow = null;
            for (int i = 0; i < steps.Length; i++)
            {
                if (Side && steps[i] == Step.Serve)
                {
                    // the pastry: any time before serving
                    pRow = ArcUI.Panel(card.transform, new Color(1, 1, 1, 0), 14, y, 302, step - 4, SidUI.RoundLg, "Row pastry");
                    float pdy = (step - 4 - 38) / 2;
                    pDot = ArcUI.Panel(pRow.transform, pastry.color, 8, pdy, 38, 38, SidUI.Circle, "Dot");
                    pPlus = ArcUI.Txt(pDot.transform, "+", 26, ArcUI.Display, Color.white, TextAnchor.MiddleCenter, 0, -2, 38, 38);
                    pCheck = ArcUI.Icon(pDot.transform, "check", Color.white, 19, 19, 26); pCheck.gameObject.SetActive(false);
                    pLabel = ArcUI.Fit(ArcUI.Txt(pRow.transform, "", 22, ArcUI.Bold, ArcUI.Ink, TextAnchor.MiddleLeft, 56, 0, 240, step - 4), 13);
                    y += step;
                }
                var row = ArcUI.Panel(card.transform, new Color(1, 1, 1, 0), 14, y, 302, step - 4, SidUI.RoundLg, "Row " + (i + 1));
                float dy = (step - 4 - 38) / 2;
                var dot = ArcUI.Panel(row.transform, SidUI.Hex("#E8DCCB"), 8, dy, 38, 38, SidUI.Circle, "Dot");
                var num = ArcUI.Txt(dot.transform, (i + 1).ToString(), 20, ArcUI.Display, Color.white, TextAnchor.MiddleCenter, 0, 0, 38, 38);
                var chk = ArcUI.Icon(dot.transform, "check", Color.white, 19, 19, 26); chk.gameObject.SetActive(false);
                var lab = ArcUI.Fit(ArcUI.Txt(row.transform, Label(steps[i]), 22, ArcUI.Bold, ArcUI.Ink, TextAnchor.MiddleLeft, 56, 0, 240, step - 4), 13);
                rows.Add((dot, num, chk, lab, row));
                y += step;
            }
            if (ticket.extras.Count > 0)
                ArcUI.Fit(ArcUI.Txt(card.transform, "+ " + string.Join(", ", ticket.extras) + (drink == BagOrder ? "" : " (in the bag)"), 18, ArcUI.Bold, ArcUI.InkSoft,
                    TextAnchor.UpperLeft, 22, y + 4, 290, 42), 12);
            ArcFx.Pop(card, 0.3f);
            NoRays();
        }

        /// <summary>A small picture of the order: the drink, the pastry on its plate, or both side by side.</summary>
        static RectTransform MiniOrder(Transform parent, Drink d, Pastry p, float cx, float cy, float scale)
        {
            if (d != null && p != null)
            {
                var g = ArcUI.Box(parent, "Order", 0, 0, 10, 10).CC(cx, cy, 10, 10);
                MiniDrink(parent, d, cx - 52 * scale / 0.6f, cy - 4, scale);
                MiniPastry(parent, p, cx + 62 * scale / 0.6f, cy + 14, scale * 1.05f);
                return g;
            }
            return d != null ? MiniDrink(parent, d, cx, cy, scale) : MiniPastry(parent, p, cx, cy + 10, scale * 1.2f);
        }

        /// <summary>A pastry on its plate (like the bar's plated pastry), centred on (cx, cy).</summary>
        static RectTransform MiniPastry(Transform parent, Pastry p, float cx, float cy, float scale)
        {
            float w = 130 * scale, h = 110 * scale;
            var g = ArcUI.Box(parent, "Pastry " + p.id, 0, 0, w, h).CC(cx, cy, w, h);
            ArcUI.Img(g, SidCoffeeArt.Get("plate"), Color.white, 0, 70 * scale, w, 40 * scale, false);
            ArcUI.Img(g, SidCoffeeArt.Get(p.art), Color.white, 15 * scale, 10 * scale, 100 * scale, 76 * scale, false);
            return g;
        }

        /// <summary>A small picture of a finished drink (the mug and its toppings), centred on (cx, cy).</summary>
        static RectTransform MiniDrink(Transform parent, Drink d, float cx, float cy, float scale)
        {
            float w = 160 * scale, h = 170 * scale;
            var g = ArcUI.Box(parent, "Drink " + d.id, 0, 0, w, h).CC(cx, cy, w, h);
            if (d == BagOrder) { ArcUI.Img(g, SidCoffeeArt.Get("bag"), Color.white, 0, 0, w, h, true); return g; }
            ArcUI.Img(g, SidCoffeeArt.Get("mug"), Color.white, 0, 0, w, h, false);
            ArcUI.Img(g, SidCoffeeArt.Get("mug_liquid"), d.liquid, 0, 0, w, h, false);
            if (d == Coffee) ArcUI.Img(g, SidCoffeeArt.Get("mug_crema"), ArcUI.A(CremaC, 0.5f), 0, 0, w, h, false);
            if (d == Latte) ArcUI.Img(g, SidCoffeeArt.Get("mug_heart"), Color.white, 0, 0, w, h, false);
            if (d == Mocha) ArcUI.Img(g, SidCoffeeArt.Get("mug_cream"), Color.white, 0, 0, w, h, false);
            return g;
        }

        Step Cur => steps.Length == 0 ? Step.Serve : steps[Mathf.Clamp(stepIndex, 0, steps.Length - 1)];
        static bool Learned(Step s) => SidSave.State == null || SidSave.State.Flag("coffeebar_" + s.ToString().ToLowerInvariant());

        void EnterStep()
        {
            idle = 0; wiggleClock = 0; handClock = 0;
            var s = Doing;
            learning = !Learned(s);
            for (int i = 0; i < rows.Count; i++)
            {
                var r = rows[i];
                bool done = i < stepIndex, now = i == stepIndex;
                var tint = steps[i] == Step.Pastry && pastry != null ? pastry.color : Tint;
                r.dot.color = done ? ArcUI.Good : now ? tint : SidUI.Hex("#E8DCCB");
                r.num.gameObject.SetActive(!done); r.check.gameObject.SetActive(done);
                r.label.color = done ? ArcUI.A(ArcUI.InkSoft, 0.75f) : ArcUI.Ink;
                r.label.font = now ? ArcUI.Heavy : ArcUI.Bold;
                r.row.color = now ? ArcUI.A(tint, 0.16f) : new Color(1, 1, 1, 0);
                if (now) ArcFx.Pop(r.row, 0.25f);
            }
            UpdatePastryRow();
            stepDot.color = s == Step.Pastry && pastry != null ? pastry.color : Tint;
            stepT.text = (stepIndex + 1).ToString();
            SetHint(PastryDue ? "Plate the " + pastry.label.ToLowerInvariant() + " first: drag it from the platter to the pick-up mat." : HintFor(s), true);
            ArcUI.SetBar(meterFill, stepIndex / (float)steps.Length);
            meterFill.color = Tint;
            gaugeRt.gameObject.SetActive(s == Step.Steam);
            if (s == Step.Steam) UpdateGauge();
            // a drink order with a pastry, never plated before: Rosa says it can be done any time
            bool pastryTip = !learning && Side && !plated && stepIndex == 0 && !Learned(Step.Pastry);
            coachRt.gameObject.SetActive(learning || pastryTip);
            if (learning || pastryTip) { coachT.text = Coach(learning ? s : Step.Pastry); Bump(coachRt); }
        }

        /// <summary>The ticket's pastry line for a drink order: "Any time: plate the croissant", ticked once it's plated.</summary>
        void UpdatePastryRow(bool pop = false)
        {
            if (!Side || !pRow) return;
            bool now = Doing == Step.Pastry;
            pDot.color = plated ? ArcUI.Good : pastry.color;
            pPlus.gameObject.SetActive(!plated); pCheck.gameObject.SetActive(plated);
            pLabel.text = plated ? pastry.label + " plated" : "Any time: plate the " + pastry.label.ToLowerInvariant();
            pLabel.color = plated ? ArcUI.A(ArcUI.InkSoft, 0.75f) : ArcUI.Ink;
            pLabel.font = now ? ArcUI.Heavy : ArcUI.Bold;
            pRow.color = now ? ArcUI.A(pastry.color, 0.16f) : new Color(1, 1, 1, 0);
            if (pop || now) ArcFx.Pop(pRow, 0.25f);
        }

        void Advance()
        {
            var s = SidSave.State;
            s?.SetFlag("coffeebar_" + Cur.ToString().ToLowerInvariant());
            busy = false;
            stepIndex++;
            if (stepIndex >= steps.Length) return;
            SidAudio.Play("tick", 0.35f, true);
            EnterStep();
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
            if (mug.rt.gameObject.activeSelf) yield return mug;
            yield return jug; yield return kettle; yield return cocoa; yield return cream;
            if (bag.rt.gameObject.activeSelf) yield return bag;
            yield return button; yield return stack;
            foreach (var t in shelf) yield return t;
        }

        /// <summary>The item the current step is done with.</summary>
        Thing Needed()
        {
            if (ticket == null || stepIndex >= steps.Length) return null;
            switch (Doing)
            {
                case Step.Cup: return stack;
                case Step.Cocoa: return cocoa;
                case Step.Brew: return button;
                case Step.Water: return kettle;
                case Step.Steam: case Step.Pour: return jug;
                case Step.Cream: return cream;
                case Step.Serve: return mug;
                case Step.Pastry: return PastryThing;
                default: return bag;
            }
        }

        /// <summary>Where the item is dragged to for the current step (null: it's pressed, not dragged).</summary>
        Vector2? DropAt()
        {
            switch (Doing)
            {
                case Step.Cup: return Tray;
                case Step.Cocoa: case Step.Water: case Step.Pour: case Step.Cream: return Rim + new Vector2(0, -40);
                case Step.Serve: return MugAt;
                case Step.Bag: return Pickup;
                case Step.Pastry: return PlateAt;
                default: return null;
            }
        }

        void OnDown(Vector2 p)
        {
            if (!running || modal || serving || ticket == null || dragging || steaming) return;
            var hit = Pickables().FirstOrDefault(t => t.rt.gameObject.activeInHierarchy && t.Contains(p));
            if (hit == null) return;
            if (Side && !plated && !plating && hit == PastryThing) { TakePastry(p); return; }
            if (busy) return;
            var need = Needed();
            if (hit != need) { Nudge(hit); return; }
            idle = 0; HideHand();
            pressed = true; pressAt = p; pressTime = Time.unscaledTime;
            switch (Cur)
            {
                case Step.Brew:
                    pressed = false;
                    StartCoroutine(Brew());
                    return;
                case Step.Steam:
                    steaming = true; steamSfx = 0;
                    return;
                case Step.Cup:
                    // a new mug comes off the stack, in your hand
                    ResetMug();
                    mug.rt.gameObject.SetActive(true);
                    mug.pos = p; mug.Sync();
                    grabbed = mug; grabOffset = Vector2.zero;
                    break;
                case Step.Pastry:
                    // the pastry comes off the platter on a plate, in your hand (the platter stays full)
                    treatArt.sprite = SidCoffeeArt.Get(pastry.art);
                    treat.rt.gameObject.SetActive(true);
                    treat.pos = p; treat.rot = 0; treat.Sync();
                    grabbed = treat; grabOffset = Vector2.zero;
                    break;
                default:
                    grabbed = hit; grabOffset = p - hit.pos;
                    break;
            }
            dragging = true;
            grabbed.rt.SetAsLastSibling(); handRt.SetAsLastSibling();
            grabbed.rt.localScale = Vector3.one * 1.06f;
            SidAudio.Play("pickup", 0.45f, true);
        }

        /// <summary>The side pastry comes off the platter on a plate, in your hand.</summary>
        void TakePastry(Vector2 p)
        {
            idle = 0; HideHand();
            pressed = true; pressAt = p; pressTime = Time.unscaledTime;
            plating = true;
            treatArt.sprite = SidCoffeeArt.Get(pastry.art);
            treat.rt.gameObject.SetActive(true);
            treat.pos = p; treat.rot = 0; treat.Sync();
            grabbed = treat; grabOffset = Vector2.zero;
            dragging = true;
            treat.rt.SetAsLastSibling(); handRt.SetAsLastSibling();
            treat.rt.localScale = Vector3.one * 1.06f;
            SidAudio.Play("pickup", 0.45f, true);
        }

        void Nudge(Thing wrong)
        {
            int shelfAt = Array.IndexOf(shelf, wrong);
            bool wantPastry = pastry != null && (Doing == Step.Pastry || (Side && !plated));
            if (wrong == mug && PastryDue) { toast.Hint("Plate the " + pastry.label.ToLowerInvariant() + " first, then serve them together."); }
            else if (wrong == mug && Cur != Step.Serve) { toast.Hint("Not yet! " + HintFor(Cur)); }
            else if (shelfAt >= 0 && wantPastry)
            {
                ArcFx.Shake(wrong.rt, 0.3f);
                toast.Hint("That's the " + Pastries[shelfAt].label.ToLowerInvariant() + ". " + ticket.who + " would like the " + pastry.label.ToLowerInvariant() + ".");
            }
            else if (shelfAt >= 0 && Side && plated && Pastries[shelfAt] == pastry)
            {
                toast.Hint("The " + pastry.label.ToLowerInvariant() + " is already on its plate.");
            }
            else
            {
                ArcFx.Shake(wrong.rt, 0.3f);
                toast.Hint("Not that one yet. Next: " + Label(Doing).ToLowerInvariant() + ".");
            }
            SidAudio.Play("bonk", 0.25f, true);
            idle = Mathf.Max(idle, 6.5f);          // show the right one now
            wiggleClock = 0;
        }

        void PointerFrame(float dt)
        {
            var m = Mouse;
            if (dragging && grabbed != null)
            {
                grabbed.pos = new Vector2(Mathf.Clamp(m.x - grabOffset.x, 40, W - 40), Mathf.Clamp(m.y - grabOffset.y, 60, H - 40));
                grabbed.Sync();
                if (!Held) Release(m);
            }
            else if (steaming)
            {
                if (!Held) { steaming = false; StopSteam(); }
                else Steam(dt);
            }
            else if (pressed && !Held) pressed = false;
        }

        void Release(Vector2 m)
        {
            dragging = false; pressed = false;
            var t = grabbed; grabbed = null;
            t.rt.localScale = Vector3.one;
            bool click = Vector2.Distance(m, pressAt) < 12 && Time.unscaledTime - pressTime < 0.6f;
            if (t == treat && Side)
            {
                if (click || Vector2.Distance(t.pos, PlateAt) < 170) StartCoroutine(PlateSide());
                else
                {
                    StartCoroutine(ReturnPastry());
                    toast.Hint("Drop it on the pick-up mat in the window.");
                    SidAudio.Play("place", 0.35f, true);
                }
                return;
            }
            var to = DropAt();
            bool onTarget = to.HasValue && Vector2.Distance(t.pos, to.Value) < (Cur == Step.Cup ? 150 : Cur == Step.Serve || Cur == Step.Bag || Cur == Step.Pastry ? 170 : 140);
            if (click || onTarget) { StartCoroutine(Do(Cur, t)); return; }
            // dropped somewhere else: it goes back
            if (t == mug && Cur == Step.Cup) StartCoroutine(Discard(mug, stack.pos + new Vector2(0, -40)));
            else if (t == treat) StartCoroutine(Discard(treat, Needed().pos));
            else StartCoroutine(Move(t, t == mug ? Tray : t.home, 0, 0.3f));
            toast.Hint(Cur == Step.Cup ? "Drop the mug on the drip tray, under the spouts." : Cur == Step.Serve || Cur == Step.Bag || Cur == Step.Pastry ? "Drop it on the pick-up mat in the window." : "Drop it right over the mug.");
            SidAudio.Play("place", 0.35f, true);
        }

        /// <summary>The side pastry goes onto its plate at the pick-up mat (the drink's steps carry on meanwhile).</summary>
        IEnumerator PlateSide()
        {
            yield return Move(treat, PlateAt, 0, 0.32f);
            SidAudio.Play("place", 0.6f, true);
            Sparkle(PlateAt + new Vector2(0, -10), 46, 5);
            plated = true; plating = false;
            SidSave.State?.SetFlag("coffeebar_pastry");
            toast.Good(pastry.label + " plated!");
            if (Cur == Step.Serve && !busy) EnterStep();          // the drink can go out now
            else UpdatePastryRow(true);
        }

        IEnumerator ReturnPastry()
        {
            yield return Move(treat, PastryThing.pos, 0, 0.25f);
            treat.rt.gameObject.SetActive(false);
            plating = false;
        }

        /// <summary>A new mug (or a pastry) let go in the wrong place goes back where it came from.</summary>
        IEnumerator Discard(Thing t, Vector2 to)
        {
            busy = true;
            yield return Move(t, to, 0, 0.25f);
            t.rt.gameObject.SetActive(false);
            busy = false;
        }

        // ================================================================== the actions
        IEnumerator Do(Step s, Thing t)
        {
            busy = true;
            switch (s)
            {
                case Step.Cup:
                    yield return Move(mug, Tray, 0, 0.28f);
                    SidAudio.Play("place", 0.6f, true);
                    break;
                case Step.Cocoa:
                    yield return Shake(cocoa);
                    break;
                case Step.Water:
                    yield return PourFrom(kettle, new Vector2(-87, -40), -28, Water, 1.3f, k =>
                    {
                        liquid.color = Color.Lerp(Espresso, Coffee.liquid, k); SetA(liquid, 1);
                        SetA(crema, Mathf.Lerp(0.9f, 0.5f, k));
                    }, "pour");
                    break;
                case Step.Pour:
                    gaugeRt.gameObject.SetActive(false);
                    heart.rectTransform.localScale = Vector3.one * 0.2f;
                    yield return PourFrom(jug, new Vector2(-59, -56), -42, Milk, 1.5f, k =>
                    {
                        liquid.color = Color.Lerp(Espresso, Latte.liquid, Mathf.Clamp01(k * 1.6f)); SetA(liquid, 1);
                        SetA(crema, Mathf.Lerp(0.9f, 0, k * 2));
                        float hk = Mathf.Clamp01((k - 0.35f) / 0.65f);
                        SetA(heart, hk); heart.rectTransform.localScale = Vector3.one * Mathf.Lerp(0.2f, 1, hk);
                    }, "pour");
                    Sparkle(Rim, 40);
                    break;
                case Step.Cream:
                    yield return CreamOn();
                    break;
                case Step.Pastry:
                    yield return Move(treat, PlateAt, 0, 0.32f);
                    SidAudio.Play("place", 0.6f, true);
                    Sparkle(PlateAt + new Vector2(0, -10), 46, 5);
                    if (stepIndex >= steps.Length - 1) { StartCoroutine(Served(treat)); yield break; }
                    break;
                case Step.Serve:
                case Step.Bag:
                    yield return Move(t, t == bag ? Pickup + new Vector2(-8, -10) : MugAt, 0, 0.35f);
                    if (treat.rt.gameObject.activeSelf) treat.rt.SetAsLastSibling();      // the plate sits in front of the mug
                    SidAudio.Play("place", 0.7f, true);
                    StartCoroutine(Served(t));
                    yield break;
            }
            Advance();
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

        static Vector2 Turn(Vector2 v, float deg)
        {
            float r = deg * Mathf.Deg2Rad, c = Mathf.Cos(r), s = Mathf.Sin(r);
            return new Vector2(v.x * c - v.y * s, v.x * s + v.y * c);
        }

        void Stream(Vector2 from, Vector2 to, Color c, float width)
        {
            streamImg.gameObject.SetActive(true);
            streamImg.color = c;
            float h = Mathf.Max(4, to.y - from.y);
            streamImg.rectTransform.CC(from.x, from.y + h / 2, width, h);
            streamImg.rectTransform.SetSiblingIndex(mug.rt.GetSiblingIndex());
        }

        IEnumerator PourFrom(Thing t, Vector2 spout, float tilt, Color stream, float secs, Action<float> fill, string sfx)
        {
            t.rt.SetAsLastSibling();
            var over = Rim + new Vector2(16, -46);
            var at = over - Turn(spout, tilt);
            yield return Move(t, at, tilt, 0.35f);
            SidAudio.Play(sfx, 0.6f, true);
            for (float e = 0; e < secs; e += Dt)
            {
                float k = e / secs;
                Stream(t.pos + Turn(spout, t.rot), Rim + new Vector2(0, 2), stream, 7 + Mathf.Sin(e * 30) * 1.2f);
                fill(k);
                if (UnityEngine.Random.value < 0.12f) Puff(Rim + new Vector2(UnityEngine.Random.Range(-20, 20), -10), 0.5f);
                yield return null;
            }
            fill(1);
            streamImg.gameObject.SetActive(false);
            yield return Move(t, t.home, 0, 0.35f);
        }

        IEnumerator Brew()
        {
            busy = true;
            button.rt.localScale = Vector3.one * 0.88f;
            SidAudio.Play("ui_click", 0.6f, true);
            yield return Wait(0.12f);
            button.rt.localScale = Vector3.one;
            SidAudio.Play("pour", 0.7f, true);
            bool mocha = SA(cocoaDust) > 0.1f;
            liquid.color = mocha ? Mocha.liquid : Espresso;
            for (float e = 0, secs = 1.9f; e < secs; e += Dt)
            {
                float k = e / secs;
                for (int i = 0; i < 1; i++) Stream(Spout + new Vector2(Mathf.Sin(e * 40) * 0.6f, 0), Rim + new Vector2(0, 2), Espresso, 9);
                SetA(liquid, Mathf.Clamp01(k * 1.4f));
                if (mocha) SetA(cocoaDust, 1 - k);
                if (UnityEngine.Random.value < 0.08f) Puff(Rim + new Vector2(UnityEngine.Random.Range(-18, 18), -14), 0.6f);
                yield return null;
            }
            streamImg.gameObject.SetActive(false);
            SetA(cocoaDust, 0);
            SetA(crema, 0.9f); crema.color = ArcUI.A(CremaC, 0.9f);
            for (int i = 0; i < 4; i++) Puff(Rim + new Vector2(-14 + i * 10, -16), 0.9f);
            SidAudio.Play("chime_soft", 0.4f, true);
            Advance();
        }

        static float SA(Image i) => i ? i.color.a : 0;

        IEnumerator Shake(Thing t)
        {
            t.rt.SetAsLastSibling();
            var holes = new Vector2(0, -56);
            float tilt = 155;
            var over = Rim + new Vector2(0, -60);
            yield return Move(t, over - Turn(holes, tilt), tilt, 0.35f);
            SidAudio.Play("scrub", 0.45f, true);
            for (float e = 0, secs = 1.1f; e < secs; e += Dt)
            {
                t.rot = tilt + Mathf.Sin(e * 26) * 12; t.Sync();
                SetA(cocoaDust, Mathf.Clamp01(e / secs * 1.3f));
                if (UnityEngine.Random.value < 0.6f)
                {
                    var tip = t.pos + Turn(holes, t.rot);
                    var dot = ArcUI.Panel(scene, SidUI.Hex("#6B3F22"), tip.x + UnityEngine.Random.Range(-10, 10), tip.y, 5, 5, SidUI.Circle, "Cocoa");
                    var fx = ArcFx.Life(dot, 0.45f, 0.2f); fx.gravity = 900; fx.drift = new Vector2(UnityEngine.Random.Range(-20, 20), -40);
                }
                yield return null;
            }
            SetA(cocoaDust, 1);
            yield return Move(t, t.home, 0, 0.35f);
        }

        IEnumerator CreamOn()
        {
            cream.rt.SetAsLastSibling();
            var nozzle = new Vector2(0, -79);
            float tilt = 180;
            yield return Move(cream, Rim + new Vector2(0, -38) - Turn(nozzle, tilt), tilt, 0.35f);
            SidAudio.Play("pop", 0.5f, true);
            var rt = creamTop.rectTransform;
            rt.pivot = new Vector2(0.45f, 0.42f);
            rt.anchoredPosition = new Vector2(160 * 0.45f, -170 * 0.58f);
            for (float e = 0, secs = 1.0f; e < secs; e += Dt)
            {
                float k = e / secs;
                SetA(creamTop, Mathf.Clamp01(k * 3));
                float s = Mathf.Lerp(0.2f, 1, 1 - Mathf.Pow(1 - k, 3));
                rt.localScale = new Vector3(s, s, 1);
                cream.pos += new Vector2(Mathf.Sin(e * 18) * 1.4f, -0.6f); cream.Sync();
                yield return null;
            }
            rt.localScale = Vector3.one; SetA(creamTop, 1);
            Sparkle(Rim + new Vector2(0, -20), 46);
            yield return Move(cream, cream.home, 0, 0.35f);
        }

        // ---- steaming: hold the jug
        void Steam(float dt)
        {
            gaugeRt.gameObject.SetActive(true);
            gauge = Mathf.Min(1, gauge + dt / 2.6f);
            UpdateGauge();
            jug.rt.localScale = Vector3.one * (1 + Mathf.Sin(Time.unscaledTime * 60) * 0.008f);
            if ((steamSfx -= dt) <= 0) { steamSfx = 1.05f; SidAudio.Play("steam", 0.55f, true); }
            if (UnityEngine.Random.value < 0.5f) Puff(Wand + new Vector2(UnityEngine.Random.Range(-14, 14), -30), 0.8f);
            if (gauge >= 1) { steaming = false; StopSteam(); }
        }

        void UpdateGauge()
        {
            float fh = Mathf.Max(0.01f, 170 * gauge);
            gaugeFill.rectTransform.TL(10, 180 - fh, 24, fh); gaugeFill.enabled = gauge > 0.02f;
            gaugeFill.color = gauge > GreenMax ? ArcUI.Bad : gauge >= GreenMin ? ArcUI.Good : SidUI.Hex("#F3B27A");
            gaugeNeedle.rectTransform.anchoredPosition = new Vector2(-6, -(10 + 170 * (1 - gauge) - 3));
        }

        void StopSteam()
        {
            jug.rt.localScale = Vector3.one;
            if (gauge < GreenMin)
            {
                SetHint("A little more! Hold the jug again until the needle reaches the green.", true);
                toast.Show("Keep going…", ArcUI.Warn);
                return;
            }
            if (gauge > GreenMax) { hot = true; toast.Show("Ooh, extra hot! One star less, but it'll do.", ArcUI.Warn); UpdateMood(true); }
            else { toast.Good("Perfect foam!"); Sparkle(Wand + new Vector2(0, -10), 40); }
            SidAudio.Play("chime_soft", 0.5f, true);
            Advance();
        }

        // ---- little effects
        void Puff(Vector2 at, float size)
        {
            float s = UnityEngine.Random.Range(26f, 44f) * size;
            var p = ArcUI.Img(scene, ChoreArt.Blob(0.2f), new Color(1, 1, 1, 0.55f), 0, 0, s, s, false);
            p.rectTransform.CC(at.x, at.y, s, s); p.name = "Steam";
            var fx = ArcFx.Life(p, 1.1f, 0.6f); fx.drift = new Vector2(UnityEngine.Random.Range(-14, 14), 60);
        }

        void Sparkle(Vector2 at, float spread, int n = 6)
        {
            for (int i = 0; i < n; i++)
            {
                float a = i * Mathf.PI * 2 / n + UnityEngine.Random.value;
                var s = ArcUI.Img(scene, ChoreArt.Sparkle(), new Color(1, 0.97f, 0.8f), 0, 0, 30, 30, false);
                s.rectTransform.CC(at.x + Mathf.Cos(a) * spread, at.y + Mathf.Sin(a) * spread * 0.6f, 30, 30);
                ArcFx.Pop(s, 0.3f, i * 0.04f); ArcFx.Life(s, 0.9f, 0.4f).spin = 90;
            }
        }

        IEnumerator Wait(float s) { for (float e = 0; e < s; e += Dt) yield return null; }

        /// <summary>Nothing on the bar takes the pointer but the bar itself (texts would swallow presses).</summary>
        void NoRays()
        {
            if (!scene) return;
            foreach (var g in scene.GetComponentsInChildren<Graphic>(true)) g.raycastTarget = false;
        }

        /// <summary>A quick grow-and-settle, as often as wanted (ArcFx.Pop runs only once per object).</summary>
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

        // ================================================================== serving
        IEnumerator Served(Thing given)
        {
            serving = true; busy = true;
            SidSave.State?.SetFlag("coffeebar_" + Cur.ToString().ToLowerInvariant());      // serve (or bag) learned too
            stepIndex = steps.Length;
            for (int i = 0; i < rows.Count; i++) { rows[i].dot.color = ArcUI.Good; rows[i].num.gameObject.SetActive(false); rows[i].check.gameObject.SetActive(true); rows[i].row.color = new Color(1, 1, 1, 0); }
            UpdatePastryRow();
            ArcUI.SetBar(meterFill, 1);
            coachRt.gameObject.SetActive(false);
            HideHand();
            int stars = Stars;
            int pay = SidJobCashier.I ? SidJobCashier.I.CafeServed() : 0;
            // a townsperson tips for a happy visit (a player pays their own order; the job's pay is the same either way)
            int tip = pay > 0 && !ticket.player ? SidJobs.Tip(SidJob.Cashier, TipFor(stars), "Tip from " + ticket.who) : 0;
            lastStars = stars; lastPay = pay; lastTip = tip;
            var s = SidSave.State;
            bool first = s != null && !s.Flag("coffeebar_first");
            if (s != null) { if (drink != null && drink != BagOrder) s.coffeesServed++; s.SetFlag("coffeebar_first"); }
            perfectRun = stars == 3 ? perfectRun + 1 : 0;
            RefreshChips();
            Bump(servedT); Bump(coinsT);

            // the customer beams
            string say = stars == 3 ? (tip > 0 ? "Perfect! Keep the change!" : "Perfect! Thank you!") : stars == 2 ? "Lovely, thanks!" : "Thanks. That took a while!";
            bubbleT.text = say; Bump(bubbleRt); Bump(customerRt, 1.08f);
            moodRt.gameObject.SetActive(false); queueRt.gameObject.SetActive(false);   // the pay pops where the queue shows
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
                chip.rectTransform.CC(Pickup.x, Mat.y + 92, 170, 56);
                ArcUI.Icon(chip.transform, "coin", SidUI.Hex("#5A3A0A"), 34, 28, 34);
                ArcUI.Txt(chip.transform, pay > 0 ? "+" + pay : "Paid", 28, ArcUI.Display, SidUI.Hex("#5A3A0A"), TextAnchor.MiddleCenter, 54, 0, 110, 56);
                ArcFx.Pop(chip, 0.3f); var fx = ArcFx.Life(chip, 1.8f, 0.5f); fx.drift = new Vector2(0, 70);
                SidAudio.Play("coin", 0.7f, true);
            }
            if (tip > 0)
            {
                // the tip pops just under the pay (both rise from the counter below the window)
                var tc = ArcUI.Panel(scene, ArcUI.Good, 0, 0, 170, 50, SidUI.Pill, "Tip");
                tc.rectTransform.CC(Pickup.x, Mat.y + 150, 170, 50);
                ArcUI.Txt(tc.transform, "+" + tip + " tip", 26, ArcUI.Display, Color.white, TextAnchor.MiddleCenter, 0, 0, 170, 50);
                ArcFx.Pop(tc, 0.3f, 0.2f); var fx = ArcFx.Life(tc, 1.9f, 0.5f); fx.drift = new Vector2(0, 60);
                Later(0.25f, () => SidAudio.Play("coin", 0.6f, true));
            }
            string what = drink != null && drink != BagOrder ? "drink" : "order";
            string praise = first ? "Your first " + what + " served! You're a natural." : perfectRun >= 3 && perfectRun % 3 == 0 ? perfectRun + " perfect orders in a row!" : stars == 3 ? "Perfect!" : stars == 2 ? "Lovely!" : "Served!";
            toast.Show(praise, ArcUI.Good, 2.2f);
            if (first || (perfectRun >= 3 && perfectRun % 3 == 0)) ArcUI.Confetti(stage, 50);
            NoRays();
            SetHint(first ? "That's how it's done! Every customer pays when they get their order, and happy customers tip."
                : tip > 0 ? "Served, with a " + tip + " coin tip! The next customer is on their way." : "Served! The next customer is on their way.");
            yield return Wait(1.9f);

            // they leave with their order
            var from = new Vector2(CustomerAt.x, -CustomerAt.y);
            var g = customerRt.GetComponent<CanvasGroup>() ?? customerRt.gameObject.AddComponent<CanvasGroup>();
            var gone = new List<CanvasGroup>();
            foreach (var t in new[] { given, mug, treat }.Distinct())
                if (t.rt.gameObject.activeSelf) gone.Add(t.rt.GetComponent<CanvasGroup>() ?? t.rt.gameObject.AddComponent<CanvasGroup>());
            for (float e = 0, secs = 0.45f; e < secs; e += Dt)
            {
                float k = e / secs;
                customerRt.anchoredPosition = from + new Vector2(300 * k * k, 0);
                g.alpha = 1 - k; foreach (var c in gone) c.alpha = 1 - k;
                yield return null;
            }
            customerRt.anchoredPosition = from; g.alpha = 1; foreach (var c in gone) c.alpha = 1;
            if (starRow) Destroy(starRow.gameObject);
            if (given == bag) { bag.rt.gameObject.SetActive(false); bag.pos = bag.home; bag.Sync(); }
            Waiting();
            waitPoll = 0.6f;
        }

        readonly List<(float at, Action a)> timers = new List<(float, Action)>();
        void Later(float s, Action a) => timers.Add((Time.unscaledTime + s, a));

        // ================================================================== guidance
        void Guide(float dt)
        {
            var need = Needed();
            foreach (var t in new[] { stack, button, jug, kettle, cocoa, cream, bag, mug, treat, shelf[0], shelf[1], shelf[2] })
                if (t.glow) SetA(t.glow, 0);
            if (need == null || busy || dragging || steaming || modal || serving || plating) { if (!steaming) HideHand(); return; }
            idle += dt;
            float pulse = 0.5f + Mathf.Sin(Time.unscaledTime * 5) * 0.5f;
            bool glow = learning || idle > 3.5f, wiggle = idle > 6, hand = learning ? idle > 0.6f : idle > 9;
            if (glow && need.glow) { SetA(need.glow, 0.35f + pulse * 0.45f); need.glow.rectTransform.localScale = Vector3.one * (1 + pulse * 0.08f); }
            if (wiggle && (wiggleClock -= dt) <= 0) { wiggleClock = 2.4f; if (need != mug || Cur == Step.Serve) ArcFx.Shake(need.rt, 0.35f); }
            if (Cur == Step.Steam && !Learned(Step.Steam)) hand = idle > 0.6f;
            if (hand) ShowHand(need, dt); else HideHand();
            if (idle > 6 && idle - dt <= 6) SetHint(HintFor(Cur), true);
        }

        // ---- patience: the clock runs while you make the order (not while Rosa explains a new step or a card is open)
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
            // the star about to go blinks for the last 12 seconds
            bool risk = lostTime < 2 && Stars > 1 && patience * (lostTime + 1) - waited < 12;
            int at = Stars - 1;
            for (int i = 0; i < 3; i++)
            {
                var c = moodStars[i].color;
                c.a = risk && i == at ? 0.45f + 0.55f * Mathf.Abs(Mathf.Sin(Time.unscaledTime * 5)) : 1;
                moodStars[i].color = c;
            }
        }

        /// <summary>The mood badge under the customer: the stars they'd give now and the tip that comes with them.</summary>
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

        void ShowHand(Thing need, float dt)
        {
            handRt.gameObject.SetActive(true);
            handRt.SetAsLastSibling();
            handClock += dt;
            var to = DropAt();
            Vector2 tip; float press = 0;
            if (to.HasValue)
            {
                // a drag: press on the item, carry it over, let go
                float c = handClock % 2.4f;
                var from = need == stack ? stack.pos + new Vector2(0, -20) : need.pos + new Vector2(0, -10);
                if (c < 0.35f) { tip = from; press = c / 0.35f; }
                else if (c < 1.5f) { float k = (c - 0.35f) / 1.15f; k = k * k * (3 - 2 * k); tip = Vector2.Lerp(from, to.Value, k); press = 1; }
                else if (c < 1.8f) { tip = to.Value; press = 1 - (c - 1.5f) / 0.3f; }
                else { tip = to.Value; press = 0; }
                var cg = handRt.GetComponent<CanvasGroup>() ?? handRt.gameObject.AddComponent<CanvasGroup>();
                cg.alpha = c > 2.1f ? Mathf.Clamp01((2.4f - c) / 0.3f) : c < 0.15f ? c / 0.15f : 1;
            }
            else
            {
                // a press (brew) or a press-and-hold (steam)
                tip = need.pos + (need == jug ? new Vector2(0, 10) : Vector2.zero);
                float c = handClock % (Cur == Step.Steam ? 2.4f : 1.2f);
                press = Cur == Step.Steam ? (c < 1.8f ? 1 : 0) : (c < 0.4f ? Mathf.Sin(c / 0.4f * Mathf.PI) : 0);
                var cg = handRt.GetComponent<CanvasGroup>() ?? handRt.gameObject.AddComponent<CanvasGroup>();
                cg.alpha = 1;
            }
            float s = 1 - press * 0.12f;
            handRt.localScale = new Vector3(s, s, 1);
            // the hand's pivot is its fingertip
            handRt.anchoredPosition = new Vector2(tip.x, -tip.y);
        }

        void HideHand()
        {
            if (handRt && handRt.gameObject.activeSelf) handRt.gameObject.SetActive(false);
            handClock = 0;
        }

        // ================================================================== cards
        /// <summary>The menu card: the three drinks and how each is made.  The first visit opens with it (Rosa welcomes you).</summary>
        void ShowMenuCard(bool welcome)
        {
            CloseModal();
            float w = 1500, h = 810;
            var card = ArcUI.Modal(stage, w, h, out modal, null, "Menu card");
            modalKind = welcome ? "intro" : "menu";
            var face = SidUI.Portrait("rosa");
            if (face)
            {
                var disc = ArcUI.Panel(card, SidUI.Hex("#F6EBD8"), 50, 36, 110, 110, SidUI.Circle, "Face");
                disc.gameObject.AddComponent<Mask>().showMaskGraphic = true;
                ArcUI.Img(disc.transform, face, Color.white, 0, 0, 110, 110, true);
            }
            ArcUI.Fit(ArcUI.Txt(card, welcome ? "Welcome behind the counter!" : "Today's menu", 52, ArcUI.Display, ArcUI.Ink, TextAnchor.MiddleLeft, 186, 36, w - 240, 70, "Title"), 26);
            ArcUI.Fit(ArcUI.Txt(card, welcome ? "Hi, I'm Rosa! Customers order a drink, a pastry, or both. Follow the ticket on the left: the next step lights up, and I'll show you each new one. Happy customers tip!"
                : "Customers order a drink, a pastry, or both. The ticket on the left always shows the next step. Quick, careful orders earn 3 stars and the best tip.", 25, ArcUI.Body, ArcUI.InkSoft, TextAnchor.UpperLeft, 186, 100, w - 240, 80), 16);
            float cw = 430, gap = 35, x0 = (w - 3 * cw - 2 * gap) / 2;
            for (int i = 0; i < Menu.Length; i++)
            {
                var d = Menu[i]; float x = x0 + i * (cw + gap);
                var col = ArcUI.Panel(card, SidUI.Hex("#FBF1E0"), x, 196, cw, 372, SidUI.RoundLg, "Drink " + d.id);
                ArcUI.Panel(col.transform, d.color, 0, 0, cw, 12, SidUI.Round, "Band");
                MiniDrink(col.transform, d, 80, 92, 0.78f);
                ArcUI.Fit(ArcUI.Txt(col.transform, d.name, 34, ArcUI.Display, ArcUI.Ink, TextAnchor.MiddleLeft, 150, 52, cw - 165, 48), 18);
                ArcUI.Txt(col.transform, d.steps.Length + " steps", 21, ArcUI.Bold, ArcUI.InkSoft, TextAnchor.MiddleLeft, 152, 98, 200, 30);
                float y = 170;
                for (int k = 0; k < d.steps.Length; k++)
                {
                    var dot = ArcUI.Panel(col.transform, d.color, 22, y + 4, 32, 32, SidUI.Circle, "Dot");
                    ArcUI.Txt(dot.transform, (k + 1).ToString(), 18, ArcUI.Display, Color.white, TextAnchor.MiddleCenter, 0, 0, 32, 32);
                    ArcUI.Fit(ArcUI.Txt(col.transform, d.steps[k] == Step.Serve ? "Serve it" : Label(d.steps[k]), 22, ArcUI.Bold, ArcUI.Ink, TextAnchor.MiddleLeft, 66, y, cw - 80, 40), 13);
                    y += 39;
                }
                ArcFx.Pop(col, 0.3f, 0.08f + i * 0.08f);
            }
            // the pastry case
            float pw = 3 * cw + 2 * gap;
            var strip = ArcUI.Panel(card, SidUI.Hex("#FBF1E0"), x0, 584, pw, 112, SidUI.RoundLg, "Pastries");
            ArcUI.Fit(ArcUI.Txt(strip.transform, "Pastries", 30, ArcUI.Display, ArcUI.Ink, TextAnchor.MiddleLeft, 28, 12, 220, 44), 18);
            ArcUI.Fit(ArcUI.Txt(strip.transform, "Plate it any time: drag it from the platter to the pick-up mat.", 20, ArcUI.Bold, ArcUI.InkSoft, TextAnchor.UpperLeft, 28, 56, 330, 52), 13);
            for (int i = 0; i < Pastries.Length; i++)
            {
                var p = Pastries[i]; float px = 400 + i * 290;
                MiniPastry(strip.transform, p, px + 56, 56, 0.82f);
                ArcUI.Fit(ArcUI.Txt(strip.transform, p.name, 25, ArcUI.Heavy, ArcUI.Ink, TextAnchor.MiddleLeft, px + 118, 0, 160, 112), 14);
            }
            ArcFx.Pop(strip, 0.3f, 0.34f);
            var go = ArcUI.Btn(card, welcome ? "Let's brew!" : "Back to the bar", CloseModal, ArcUI.Look.Sage, w / 2 - 170, h - 98, 340, 76, 30, "play");
            go.name = welcome ? "Button Lets brew" : "Button Back";
            SidAudio.Play("paper", 0.5f, true);
        }

        void CloseModal()
        {
            if (modalKind == "intro") SidSave.State?.SetFlag("coffeebar_intro");
            if (modal) Destroy(modal);
            modal = null; modalKind = null;
        }

        void AskLeave()
        {
            if (!running) return;
            if (modalKind == "leave") return;
            CloseModal();
            var card = ArcUI.Dialog(stage, null, "Leaving the coffee bar?",
                "You're still on shift: customers keep coming. Take a break and press E at the register to come back, or end your shift.",
                out modal,
                ("Keep brewing", CloseModal, ArcUI.Look.Sage, null),
                ("Take a break", () => { CloseModal(); Break(); }, ArcUI.Look.Cream, null),
                ("End shift", () => { CloseModal(); Shutdown(); SidJobs.Stop(); }, ArcUI.Look.Coral, null));
            card.name = "Leave card";
            modalKind = "leave";
        }

        void Break()
        {
            Shutdown();
            SidHUD.I?.Toast("You're still on shift at " + SidCoffeeShop.ShortName + ". Press E at the register to open the coffee bar again.", SidUI.Sea, 5);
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

        /// <summary>Close the bar and walk again (the shift goes on).</summary>
        public override void Quit() => Break();

        // ================================================================== every frame
        void Update()
        {
            if (!running || preview) return;
            var cash = SidJobCashier.I;
            // the shift ended (walked off, ended from the phone, another player took the till): the bar closes
            if (!cash || SidJobs.Current != SidJob.Cashier || cash.CurrentVenue == null || cash.CurrentVenue.id != SidCoffeeShop.StoreId) { Shutdown(); return; }
            var es = EventSystem.current;
            if (es && es.currentSelectedGameObject && !es.currentSelectedGameObject.GetComponent<InputField>()) es.SetSelectedGameObject(null);
            for (int i = 0; i < timers.Count; i++)
                if (Time.unscaledTime >= timers[i].at) { var a = timers[i].a; timers.RemoveAt(i); i--; try { a(); } catch (Exception ex) { Debug.LogException(ex); } }

            float dt = Dt, real = Mathf.Min(Time.unscaledDeltaTime, 0.25f);      // the timers below run on real time even when frames are slow
            if (ticket == null)
            {
                waitT.text = "Waiting for the next customer" + new string('.', 1 + (int)(Time.unscaledTime * 2) % 3);
                if (!modal && (waitPoll -= dt) <= 0)
                {
                    waitPoll = 0.5f;
                    cash.Hurry();
                    var t = cash.CafeTake();
                    if (t != null) Arrive(t);
                }
            }
            else
            {
                if (!modal) PointerFrame(dt);
                Patience(real);
                int behind = cash.WaitingBehind;
                queueRt.gameObject.SetActive(behind > 0 && !serving);
                if (behind > 0) queueT.text = behind + " more in line";
            }
            Guide(real);
        }

        // ================================================================== automated checks (SidCoffeeBarAudit)
        internal Drink TestDrink => drink;
        internal Pastry TestPastry => pastry;
        internal Step[] TestSteps => steps;
        internal int TestStars => Stars;
        internal int TestLastStars => lastStars;
        internal int TestLastTip => lastTip;
        internal int TestLastPay => lastPay;
        internal string TestMood => moodT && moodRt.gameObject.activeInHierarchy ? moodT.text : "";
        internal bool TestPlated => treat.rt.gameObject.activeSelf && Vector2.Distance(treat.pos, PlateAt) < 4;
        internal bool TestSide => Side;
        internal bool TestPastryDone => plated && !plating;
        internal bool TestPastryDue => PastryDue;
        /// <summary>The customer has waited this long (seconds of making), as if the player had dawdled.</summary>
        internal void TestAge(float seconds) { waited = seconds; }
        internal float TestPatience => patience;
        internal Step? TestStep => ticket == null || stepIndex >= steps.Length ? (Step?)null : Cur;
        internal int TestStepIndex => stepIndex;
        internal bool TestBusy => busy || serving;
        internal bool TestModal => modal;
        internal string TestModalKind => modalKind;
        internal bool TestHand => handRt && handRt.gameObject.activeInHierarchy;
        internal bool TestGlow { get { var n = Needed(); return n != null && n.glow && n.glow.color.a > 0.2f; } }
        internal bool TestCoach => coachRt && coachRt.gameObject.activeInHierarchy;
        internal string TestHint => hintT ? hintT.text : "";
        internal string TestToast => toast?.Last;
        internal float TestGauge => gauge;
        internal bool TestHot => hot;
        internal bool TestMugOnTray => mug.rt.gameObject.activeSelf && Vector2.Distance(mug.pos, Tray) < 4;
        internal float TestLiquid => SA(liquid);
        internal bool TestWaiting => ticket == null;
        internal string TestCustomer => ticket?.who;

        /// <summary>Where an item (or a spot) is on the screen, for a pointer: "stack", "button", "jug", "kettle", "cocoa",
        /// "cream", "bag", "mug", "tray", "pickup", "drop" (where the current step's item goes).</summary>
        internal Vector2 TestScreen(string what)
        {
            Vector2 p;
            switch (what)
            {
                case "stack": p = stack.pos + new Vector2(0, -20); break;
                case "button": p = button.pos; break;
                case "jug": p = jug.pos + new Vector2(0, 10); break;
                case "kettle": p = kettle.pos + new Vector2(10, 20); break;
                case "cocoa": p = cocoa.pos; break;
                case "cream": p = cream.pos + new Vector2(0, 20); break;
                case "bag": p = bag.pos; break;
                case "mug": p = mug.pos + new Vector2(0, 20); break;
                case "tray": p = Tray; break;
                case "pickup": p = Pickup; break;
                case "pastry": p = pastry != null ? PastryThing.pos : shelf[0].pos; break;
                case "plate": p = PlateAt; break;
                case "scone": p = shelf[0].pos; break;
                case "croissant": p = shelf[1].pos; break;
                case "bun": p = shelf[2].pos; break;
                default: p = DropAt() ?? Rim; break;
            }
            return StageToScreen(p);
        }

        internal Vector2 StageToScreen(Vector2 p)
        {
            var world = clip.TransformPoint(new Vector3(clip.rect.xMin + p.x / W * clip.rect.width, clip.rect.yMax - p.y / H * clip.rect.height, 0));
            return RectTransformUtility.WorldToScreenPoint(CanvasCamera, world);
        }

        /// <summary>The test moves the pointer (screen px) and holds or lets go of the button; presses go through the
        /// EventSystem like a real click (TestPress).</summary>
        internal void TestPointer(Vector2 screenPos, bool held) { testing = true; testScreen = screenPos; testHeld = held; }
        internal void TestPointerOff() { testing = false; testHeld = false; }
        /// <summary>The current customer orders this instead (the audit makes each drink once): a drink id or null, and a
        /// pastry id or null.</summary>
        internal void TestOrder(string id, string pastryId = null)
        {
            if (ticket == null) return;
            var d = Find(id); var p = FindPastry(pastryId);
            if (d == null && p == null) return;
            StopAllCoroutines(); busy = false; dragging = false; steaming = false; grabbed = null;
            streamImg.gameObject.SetActive(false);
            foreach (var t in new[] { jug, kettle, cocoa, cream }) { t.pos = t.home; t.rot = 0; t.Sync(); t.rt.localScale = Vector3.one; }
            ResetMug(); ResetTreat();
            ticket.drink = d; ticket.pastry = p; drink = d; pastry = p; steps = StepsFor(d, p); stepIndex = 0;
            waited = 0; lostTime = 0; patience = PatienceFor(steps.Length + (Side ? 1 : 0));
            bubbleRt.localScale = Vector3.one; customerRt.localScale = Vector3.one; customerRt.anchoredPosition = new Vector2(CustomerAt.x, -CustomerAt.y);
            var cg = customerRt.GetComponent<CanvasGroup>(); if (cg) cg.alpha = 1;
            bubbleT.text = Ask(d, p);
            UpdateMood(false);
            BuildTicket(); EnterStep();
        }
        internal Button TestButton(string name) => modal ? modal.GetComponentsInChildren<Button>().FirstOrDefault(b => b.name == name) : null;
        internal Button TestTopButton(string name) => screen ? screen.GetComponentsInChildren<Button>().FirstOrDefault(b => b.name == name) : null;
    }
}
