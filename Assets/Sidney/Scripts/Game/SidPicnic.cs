using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace SidneyHarbor.Game
{
    /// <summary>Packing a picnic at your own stove ("Cook"; SH-068).  The same full-screen frame as the tea
    /// (<see cref="SidTea"/>) and the café's coffee bar: top bar (title, today's coins, Exit), a hint line with the step and
    /// a meter, the counter with the recipe card on the left, a tip card, a glow on the next thing and a pointing hand.
    /// <list type="number">
    /// <item><b>Slice</b>: a knife sweeps over the loaf; click when it is on the green line (two slices).</item>
    /// <item><b>Fill</b>: click the lettuce and/or tomato you have onto the bottom slice, then the top slice on.</item>
    /// <item><b>Wrap</b>: hold the sandwich to wrap it; let go when the gauge is in the green.</item>
    /// <item><b>Pack</b>: click the sandwich, the lemonade and the cup into the basket.</item>
    /// <item><b>Cover</b>: click the gingham cloth over the basket.</item>
    /// </list>
    /// Uses a loaf of bread and the fillings put in; the basket goes in the bag; the first picnic of the day pays
    /// <see cref="SidHomeTasks"/>' picnic coins.  Without bread or a vegetable a card says what is missing and where to get
    /// it.  Stage 1840 × 850, measured from its top-left.</summary>
    public sealed class SidPicnic : SidMini
    {
        public enum Step { Slice, Fill, Wrap, Pack, Cover, Done }
        const float SW = 1920, SH = 1080, StageX = 40, StageY = 208, W = 1840, H = 850;
        static readonly Color Tint = SidUI.Hex("#D9823B"), Crust = SidUI.Hex("#B8742F"), Crumb = SidUI.Hex("#F3D9A6"), Leaf = SidUI.Hex("#7DBA4A"),
            LeafDark = SidUI.Hex("#4F8F2E"), Tomato = SidUI.Hex("#E2504A"), Paper = SidUI.Hex("#F4E9D6"), Red = SidUI.Hex("#D9534F");
        static readonly string[] StepNames = { "Slice the bread", "Fill it and top it", "Wrap it up", "Pack the basket", "Cover it" };

        const float WrapLo = 0.7f, WrapHi = 0.9f, KnifeLo = 520, KnifeHi = 850, LoafRight = 880, CutWidth = 72, CutOk = 24;
        static readonly Vector2 Plate = new Vector2(1150, 712), SandwichAt = new Vector2(1150, 640), BasketAt = new Vector2(1610, 640),
            LettuceAt = new Vector2(1080, 186), TomatoAt = new Vector2(1250, 190), TopRest = new Vector2(520, 700),
            LemonadeAt = new Vector2(1415, 520), CupAt = new Vector2(1420, 742), ClothAt = new Vector2(1760, 790);

        sealed class Thing { public string name; public RectTransform rt; public Image glow; public Vector2 pos, half; }
        sealed class Fly { public RectTransform rt; public Vector2 from, to; public float t, dur; public Action done; }

        RectTransform screen, scene, clip, ticketRt, tipRt, handRt, loafRt, knifeRt, cutBand, wrapPaper, ribbon, cover;
        Text hintT, stepT, coinsT, tipT, packT;
        Image stepDot, meterFill, gaugeBand, gaugeFill, gaugeNeedle;
        RectTransform gaugeRt;
        Image bottomSlice, topLayer, lettuceLayer, tomatoLayer;
        Thing loaf, lettuce, tomato, topSlice, sandwich, lemonade, cup, cloth, basket;
        ArcToast toast;
        GameObject modal; string modalKind;
        readonly List<(Image dot, Text num, Image check, Text label, Image row)> rows = new List<(Image, Text, Image, Text, Image)>();
        readonly List<Fly> flying = new List<Fly>();

        Step step;
        float knifeT, wrap, idle, handClock, loafLeft = 500;
        int cuts, good, packed, haveBread, haveLettuce, haveTomato;
        bool held, learning, usedLettuce, usedTomato, testHold, missing;
        int paid = -1;
        readonly HashSet<string> inBasket = new HashSet<string>();

        public static SidPicnic Instance { get; private set; }
        /// <summary>The step being made.</summary>
        public Step Current => step;

        public static SidPicnic Open()
        {
            if (Instance) return Instance;
            if (Active || !SidGame.I) return null;
            if (SidHouseSecurity.Gate(SidHouseAction.Other, () => Open())) return null;
            var t = new GameObject("Picnic").AddComponent<SidPicnic>(); t.Show(); return t;
        }

        // ================================================================== building
        void Show()
        {
            Instance = this;
            var s = SidSave.State;
            haveBread = s?.Count("bread") ?? 0; haveLettuce = s?.Count("lettuce") ?? 0; haveTomato = s?.Count("tomato") ?? 0;
            missing = haveBread < 1 || haveLettuce + haveTomato < 1;
            SidGame.I.SetMode(SidGame.GameMode.Minigame);
            Active = this;
            var bg = SidUI.Panel(SidUI.RootRT, SidUI.Hex("#2E2620"), null, "Picnic screen");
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
            learning = s != null && !s.Flag("picnic_learned");
            Go(Step.Slice);
            if (missing) ShowMissing();
        }

        void BuildFrame()
        {
            var bar = ArcUI.Panel(screen, ArcUI.A(SidUI.Hex("#FFF9EE"), 0.96f), 0, 0, SW, 104, null, "Top bar"); bar.sprite = null;
            ArcUI.Panel(screen, Tint, 0, 100, SW, 6, null, "Trim").sprite = null;
            var help = ArcUI.Btn(screen, "Show me", () => { idle = 99; handClock = 0; SidAudio.Play("tick", 0.4f, true); }, ArcUI.Look.Cream, 30, 16, 230, 72, 27, "question");
            help.name = "Button Show me";
            ArcUI.Emoji(screen, "basket", 330, 52, 64);
            ArcUI.Fit(ArcUI.Txt(screen, "Picnic time · Your kitchen", 46, ArcUI.Display, ArcUI.Ink, TextAnchor.MiddleLeft, 378, 12, SW - 700 - 378, 80, "Title"), 26);
            coinsT = ArcUI.Chip(screen, "coin", "", SW - 590, 24, 320, 56, ArcUI.GoldDark);
            var exit = ArcUI.Btn(screen, "Exit", AskLeave, ArcUI.Look.Coral, SW - 250, 16, 220, 72, 27, "cross");
            exit.name = "Button Exit";
            RefreshCoins();

            var status = ArcUI.Panel(screen, ArcUI.Card, 40, 118, SW - 80, 74, SidUI.RoundLg, "Status");
            var o = status.gameObject.AddComponent<Outline>(); o.effectColor = ArcUI.Line; o.effectDistance = new Vector2(2, -2);
            stepDot = ArcUI.Panel(status.transform, Tint, 14, 9, 56, 56, SidUI.Circle, "Step");
            stepT = ArcUI.Txt(stepDot.transform, "1", 28, ArcUI.Display, Color.white, TextAnchor.MiddleCenter, 0, 0, 56, 56);
            hintT = ArcUI.Fit(ArcUI.Txt(status.transform, "", 29, ArcUI.Bold, ArcUI.Ink, TextAnchor.MiddleLeft, 88, 0, SW - 80 - 88 - 380, 74, "Hint"), 16);
            meterFill = ArcUI.Bar(status.transform, SW - 80 - 330, 26, 300, 22, Tint, 0, SidUI.Hex("#EFE3D0"));
        }

        void RefreshCoins()
        {
            if (!coinsT) return;
            int r = SidHomeTasks.Reward(SidHomeTasks.Picnic);
            coinsT.text = paid > 0 ? "+" + paid + " coins!" : SidHomeTasks.Claimed(SidHomeTasks.Picnic) ? "Coins collected today" : "First picnic today: +" + r;
        }

        void BuildStage()
        {
            var st = ArcUI.Box(screen, "Stage", StageX, StageY, W, H);
            stage = st;
            ArcUI.Panel(st, new Color(0, 0, 0, 0.22f), -12, -6, W + 24, H + 26, SidUI.Soft, "Shadow");
            ArcUI.Panel(st, SidUI.Hex("#FFF7E8"), -8, -8, W + 16, H + 16, SidUI.RoundLg, "Rim");
            var c = ArcUI.Panel(st, SidUI.Hex("#F3E6D2"), 0, 0, W, H, SidUI.RoundLg, "Scene");
            c.raycastTarget = true;
            c.gameObject.AddComponent<Mask>().showMaskGraphic = true;
            clip = (RectTransform)c.transform;
            scene = ArcUI.Box(clip, "Content", 0, 0, W, H);
            ArcUI.Cover(scene, ChoreArt.Get("Dishes/background"), 0, 0, W, H);
            var input = ArcPointer.On(c);
            input.down = uv => Down(Vector2.Scale(uv, new Vector2(W, H)));
            input.up = _ => Up();
            toast = new ArcToast(st, 60);

            // the vegetable shelf on the wall: what you have of each under it
            ArcUI.Panel(scene, SidUI.Hex("#9A6B43"), 975, 252, 400, 20, SidUI.Round, "Shelf");
            ArcUI.Panel(scene, new Color(0, 0, 0, 0.12f), 985, 272, 380, 10, SidUI.Round, "Shelf shadow");
            lettuce = Thing0("Lettuce", LettuceAt, new Vector2(150, 130), new Vector2(76, 70));
            LettuceArt(lettuce.rt, 150, 130);
            tomato = Thing0("Tomato", TomatoAt, new Vector2(130, 130), new Vector2(66, 66));
            ArcUI.Img(tomato.rt, ChoreArt.Emoji("tomato"), Color.white, 0, 0, 130, 130);
            CountTag(LettuceAt, haveLettuce); CountTag(TomatoAt, haveTomato);
            if (haveLettuce < 1) Dim(lettuce.rt);
            if (haveTomato < 1) Dim(tomato.rt);

            // the chopping board and the loaf on it
            var board = ArcUI.Panel(scene, SidUI.Hex("#C8935B"), 420, 540, 560, 240, SidUI.RoundLg, "Board");
            ArcUI.Panel(board.transform, SidUI.Hex("#D6A36B"), 14, 14, 532, 212, SidUI.RoundLg, "Board top");
            ArcUI.Img(board.transform, ChoreArt.Disc(), SidUI.Hex("#A9773F"), 516, 104, 28, 28, false).name = "Hole";
            loafRt = ArcUI.Box(scene, "Loaf", loafLeft, 556, LoafRight - loafLeft, 140);
            loaf = new Thing { name = "Loaf", rt = loafRt, pos = new Vector2((loafLeft + LoafRight) / 2, 626), half = new Vector2(200, 90) };
            loaf.glow = ArcUI.Img(scene, ChoreArt.Blob(0.35f), new Color(1f, 0.86f, 0.45f, 0), 0, 0, 10, 10, false);
            loaf.glow.rectTransform.CC(700, 626, 460, 300); loaf.glow.transform.SetSiblingIndex(loafRt.GetSiblingIndex());
            LayoutLoaf();
            cutBand = ArcUI.Panel(scene, ArcUI.A(ArcUI.Good, 0.35f), 0, 0, CutOk * 2, 170, SidUI.Round, "Cut here").rectTransform;
            // the knife (handle up, blade down over the loaf)
            knifeRt = ArcUI.Box(scene, "Knife", 0, 0, 40, 250);
            var blade = ArcUI.Panel(knifeRt, SidUI.Hex("#C9D2D6"), 8, 86, 24, 164, SidUI.Round, "Blade");
            ArcUI.Panel(blade.transform, SidUI.Hex("#EEF3F5"), 3, 4, 8, 150, SidUI.Round, "Shine");
            ArcUI.Panel(knifeRt, SidUI.Hex("#6B4426"), 6, 0, 28, 90, SidUI.Round, "Handle");
            knifeRt.pivot = new Vector2(0.5f, 0.5f);

            // the plate, where the sandwich is made
            ArcUI.Img(scene, SidCoffeeArt.Get("plate"), Color.white, 0, 0, 320, 100, false).rectTransform.CC(Plate.x, Plate.y, 320, 100);
            sandwich = Thing0("Sandwich", SandwichAt, new Vector2(260, 180), new Vector2(140, 100));
            bottomSlice = Slab(sandwich.rt, 130, 150, "Bottom slice");
            lettuceLayer = ArcUI.Panel(sandwich.rt, Leaf, 0, 0, 236, 28, SidUI.Pill, "Lettuce layer"); lettuceLayer.rectTransform.CC(130, 120, 236, 28);
            tomatoLayer = ArcUI.Panel(sandwich.rt, Tomato, 0, 0, 206, 22, SidUI.Pill, "Tomato layer");
            topLayer = Slab(sandwich.rt, 130, 80, "Top slice");
            wrapPaper = ArcUI.Panel(sandwich.rt, Paper, 8, 180, 244, 0, SidUI.Round, "Paper").rectTransform;
            for (int i = 0; i < 3; i++) ArcUI.Panel(wrapPaper, ArcUI.A(SidUI.Hex("#C9B79A"), 0.6f), 0, 26 + i * 40, 244, 6, null, "Stripe").sprite = null;
            ribbon = ArcUI.Panel(sandwich.rt, Red, 118, 50, 24, 130, SidUI.Round, "Ribbon").rectTransform;
            foreach (var g in new Graphic[] { bottomSlice, lettuceLayer, tomatoLayer, topLayer }) g.gameObject.SetActive(false);
            wrapPaper.gameObject.SetActive(false); ribbon.gameObject.SetActive(false);
            // the top slice waits on the board once it is cut
            topSlice = Thing0("Top slice", TopRest, new Vector2(220, 60), new Vector2(115, 45));
            Slab(topSlice.rt, 110, 30, "Slice");
            topSlice.rt.gameObject.SetActive(false);

            // the wrap gauge
            gaugeRt = ArcUI.Box(scene, "Wrap gauge", 1330, 420, 64, 250);
            var gc = ArcUI.Panel(gaugeRt, ArcUI.A(SidUI.Hex("#FFFBF3"), 0.94f), 0, 0, 64, 250, SidUI.RoundLg, "Card");
            var go = gc.gameObject.AddComponent<Outline>(); go.effectColor = ArcUI.Line; go.effectDistance = new Vector2(1.5f, -1.5f);
            ArcUI.Panel(gaugeRt, SidUI.Hex("#EFE3D0"), 14, 12, 36, 190, SidUI.Pill, "Track");
            gaugeBand = ArcUI.Panel(gaugeRt, ArcUI.A(ArcUI.Good, 0.45f), 10, 12 + 190 * (1 - WrapHi), 44, 190 * (WrapHi - WrapLo), SidUI.Round, "Green");
            gaugeFill = ArcUI.Panel(gaugeRt, SidUI.Hex("#D9B98A"), 18, 202, 28, 0, SidUI.Pill, "Fill");
            gaugeNeedle = ArcUI.Panel(gaugeRt, ArcUI.Ink, 4, 199, 56, 6, SidUI.Pill, "Needle");
            ArcUI.Fit(ArcUI.Txt(gaugeRt, "WRAP", 15, ArcUI.Heavy, ArcUI.InkSoft, TextAnchor.MiddleCenter, 0, 208, 64, 36, "Label"), 10);
            gaugeRt.gameObject.SetActive(false);

            // the basket and what goes in it
            basket = Thing0("Basket", BasketAt, new Vector2(300, 300), new Vector2(150, 140));
            ArcUI.Img(basket.rt, ChoreArt.Emoji("basket"), Color.white, 0, 0, 300, 300);
            var tag = ArcUI.Panel(basket.rt, ArcUI.A(SidUI.Hex("#FFFBF3"), 0.96f), 95, 262, 110, 40, SidUI.Pill, "Packed");
            packT = ArcUI.Txt(tag.transform, "0/3", 22, ArcUI.Heavy, ArcUI.Ink, TextAnchor.MiddleCenter, 0, 0, 110, 40);
            cover = ArcUI.Box(basket.rt, "Cover", 40, 96, 220, 70);
            Gingham(cover, 220, 70);
            cover.gameObject.SetActive(false);
            lemonade = Thing0("Lemonade", LemonadeAt, new Vector2(80, 170), new Vector2(50, 90));
            ArcUI.Panel(lemonade.rt, ArcUI.A(SidUI.Hex("#E8F2F4"), 0.95f), 6, 40, 68, 130, SidUI.RoundLg, "Bottle");
            ArcUI.Panel(lemonade.rt, SidUI.Hex("#F5D547"), 12, 70, 56, 94, SidUI.RoundLg, "Lemonade");
            ArcUI.Panel(lemonade.rt, ArcUI.A(SidUI.Hex("#E8F2F4"), 0.95f), 24, 12, 32, 34, SidUI.Round, "Neck");
            ArcUI.Panel(lemonade.rt, SidUI.Hex("#A8743E"), 22, 0, 36, 18, SidUI.Round, "Cork");
            ArcUI.Img(lemonade.rt, ChoreArt.Disc(), SidUI.Hex("#FBEFA0"), 22, 96, 36, 36, false).name = "Lemon";
            cup = Thing0("Cup", CupAt, new Vector2(96, 102), new Vector2(54, 56));
            ArcUI.Img(cup.rt, SidCoffeeArt.Get("mug"), Color.white, 0, 0, 96, 102, false);
            cloth = Thing0("Cloth", ClothAt, new Vector2(150, 74), new Vector2(80, 44));
            Gingham(cloth.rt, 150, 74);
            foreach (var t in new[] { lemonade, cup, cloth }) t.rt.gameObject.SetActive(false);

            // the recipe card and the tip card
            ticketRt = ArcUI.Box(scene, "Recipe", 24, 24, 330, 560);
            tipRt = ArcUI.Box(scene, "Tip", 24, 600, 330, 226);
            ArcUI.CardPanel(tipRt, 0, 0, 330, 226, SidUI.Hex("#FFFBF3"), false);
            var disc = ArcUI.Panel(tipRt, SidUI.Hex("#F6EBD8"), 16, 16, 70, 70, SidUI.Circle, "Face");
            ArcUI.Emoji(disc.transform, "basket", 35, 35, 50);
            ArcUI.Txt(tipRt, "PICNIC TIP", 18, ArcUI.Heavy, ArcUI.SageDark, TextAnchor.MiddleLeft, 100, 22, 210, 28);
            ArcUI.Txt(tipRt, "From the basket", 18, ArcUI.Bold, ArcUI.InkSoft, TextAnchor.MiddleLeft, 100, 50, 210, 28);
            tipT = ArcUI.Txt(tipRt, "", 21, ArcUI.Bold, ArcUI.Ink, TextAnchor.UpperLeft, 18, 100, 296, 118, "Tip");
            tipT.lineSpacing = 0.95f; ArcUI.Fit(tipT, 14); tipT.verticalOverflow = VerticalWrapMode.Truncate;
            BuildTicket();

            handRt = ArcUI.Img(scene, SidCoffeeArt.Get("hand"), Color.white, 0, 0, 96, 122, true).rectTransform;
            handRt.name = "Hand"; handRt.pivot = new Vector2(30f / 110, 1 - 8f / 140); handRt.gameObject.SetActive(false);
            NoRays();
        }

        Thing Thing0(string name, Vector2 at, Vector2 size, Vector2 half)
        {
            var g = ArcUI.Box(scene, name, 0, 0, size.x, size.y).CC(at.x, at.y, size.x, size.y);
            var t = new Thing { name = name, rt = g, pos = at, half = half };
            t.glow = ArcUI.Img(g, ChoreArt.Blob(0.35f), new Color(1f, 0.86f, 0.45f, 0), 0, 0, 10, 10, false);
            float s = Mathf.Max(size.x, size.y) * 1.25f;
            t.glow.rectTransform.CC(size.x / 2, size.y / 2, s, s); t.glow.name = "Glow";
            return t;
        }

        /// <summary>A slice of bread seen from the side: crust round a soft crumb (centred on cx, cy of its parent).</summary>
        static Image Slab(RectTransform parent, float cx, float cy, string name)
        {
            var crust = ArcUI.Panel(parent, Crust, 0, 0, 220, 46, SidUI.Pill, name);
            crust.rectTransform.CC(cx, cy, 220, 46);
            ArcUI.Panel(crust.transform, Crumb, 8, 7, 204, 30, SidUI.Pill, "Crumb");
            return crust;
        }

        static void LettuceArt(RectTransform rt, float w, float h)
        {
            foreach (var (x, y, s, c) in new[] { (0.3f, 0.55f, 0.62f, LeafDark), (0.7f, 0.55f, 0.62f, LeafDark), (0.5f, 0.42f, 0.7f, Leaf), (0.35f, 0.6f, 0.5f, Leaf), (0.65f, 0.6f, 0.5f, Leaf), (0.5f, 0.55f, 0.36f, SidUI.Hex("#C7E59A")) })
            {
                var d = ArcUI.Img(rt, ChoreArt.Disc(), c, 0, 0, w * s, w * s, false);
                d.rectTransform.CC(w * x, h * y, w * s, w * s * 0.9f);
            }
        }

        static void Gingham(RectTransform rt, float w, float h)
        {
            ArcUI.Panel(rt, SidUI.Hex("#FFF7EE"), 0, 0, w, h, SidUI.Round, "Cloth");
            for (float x = 8; x < w - 8; x += 28) ArcUI.Panel(rt, ArcUI.A(Red, 0.55f), x, 4, 14, h - 8, null, "Stripe").sprite = null;
            for (float y = 8; y < h - 8; y += 28) ArcUI.Panel(rt, ArcUI.A(Red, 0.55f), 4, y, w - 8, 14, null, "Stripe").sprite = null;
        }

        void CountTag(Vector2 at, int n)
        {
            var tag = ArcUI.Panel(scene, n > 0 ? ArcUI.A(SidUI.Hex("#FFFBF3"), 0.96f) : ArcUI.A(SidUI.Hex("#F3E0DA"), 0.96f), at.x - 50, 290, 100, 36, SidUI.Pill, "Count");
            ArcUI.Txt(tag.transform, n > 0 ? "×" + n : "none", 20, ArcUI.Heavy, n > 0 ? ArcUI.Ink : ArcUI.Bad, TextAnchor.MiddleCenter, 0, 0, 100, 36);
        }

        static void Dim(RectTransform rt) { foreach (var i in rt.GetComponentsInChildren<Image>()) if (i.name != "Glow") { var c = i.color; c.a *= 0.35f; i.color = c; } }

        void LayoutLoaf()
        {
            float w = Mathf.Max(60, LoafRight - loafLeft);
            SidUI.Clear(loafRt);
            loafRt.TL(loafLeft, 556, w, 140);
            ArcUI.Panel(loafRt, Crust, 0, 0, w, 140, SidUI.Pill, "Crust");
            ArcUI.Panel(loafRt, SidUI.Hex("#D9984F"), 6, 6, w - 12, 70, SidUI.Pill, "Top");
            if (cuts > 0) ArcUI.Panel(loafRt, Crumb, 2, 14, 26, 112, SidUI.Pill, "Cut face");
            for (float x = 60; x < w - 30; x += 70) { var sc = ArcUI.Panel(loafRt, SidUI.Hex("#EBC283"), x, 22, 34, 8, SidUI.Pill, "Score"); sc.rectTransform.localRotation = Quaternion.Euler(0, 0, 25); }
            loaf.pos = new Vector2(loafLeft + w / 2, 626); loaf.half = new Vector2(w / 2 + 40, 110);
            foreach (var g in loafRt.GetComponentsInChildren<Graphic>()) g.raycastTarget = false;
        }

        void NoRays()
        {
            foreach (var gr in scene.GetComponentsInChildren<Graphic>(true))
                if (!gr.GetComponentInParent<Button>()) gr.raycastTarget = false;
        }

        // ================================================================== the recipe card
        void BuildTicket()
        {
            SidUI.Clear(ticketRt); rows.Clear();
            var card = ArcUI.CardPanel(ticketRt, 0, 0, 330, 560);
            ArcUI.Panel(card.transform, Tint, 14, 12, 302, 10, SidUI.Pill, "Band");
            ArcUI.Txt(card.transform, "PICNIC AT HOME", 18, ArcUI.Heavy, ArcUI.A(ArcUI.InkSoft, 0.9f), TextAnchor.MiddleCenter, 20, 28, 290, 28);
            ArcUI.Fit(ArcUI.Txt(card.transform, "A picnic basket", 38, ArcUI.Display, ArcUI.Ink, TextAnchor.MiddleCenter, 16, 58, 298, 54, "Title"), 20);
            ArcUI.Emoji(card.transform, "basket", 165, 158, 96);
            // what it uses, and what you have
            ArcUI.Fit(ArcUI.Txt(card.transform, "Uses 1 bread (you have " + haveBread + ") and lettuce or tomato (" + (haveLettuce + haveTomato) + ")", 17, ArcUI.Bold, missing ? ArcUI.Bad : ArcUI.InkSoft,
                TextAnchor.MiddleCenter, 20, 206, 290, 40, "Uses"), 12);
            float y = 254, h = 46;
            for (int i = 0; i < StepNames.Length; i++)
            {
                var row = ArcUI.Panel(card.transform, new Color(1, 1, 1, 0), 14, y, 302, h - 4, SidUI.RoundLg, "Row " + (i + 1));
                var dot = ArcUI.Panel(row.transform, SidUI.Hex("#E8DCCB"), 8, (h - 4 - 36) / 2, 36, 36, SidUI.Circle, "Dot");
                var num = ArcUI.Txt(dot.transform, (i + 1).ToString(), 19, ArcUI.Display, Color.white, TextAnchor.MiddleCenter, 0, 0, 36, 36);
                var chk = ArcUI.Icon(dot.transform, "check", Color.white, 18, 18, 24); chk.gameObject.SetActive(false);
                var lab = ArcUI.Fit(ArcUI.Txt(row.transform, StepNames[i], 22, ArcUI.Bold, ArcUI.Ink, TextAnchor.MiddleLeft, 54, 0, 240, h - 4), 13);
                rows.Add((dot, num, chk, lab, row));
                y += h;
            }
            bool claimed = SidHomeTasks.Claimed(SidHomeTasks.Picnic) && paid <= 0;
            ArcUI.Fit(ArcUI.Txt(card.transform, claimed ? "Today's picnic coins are collected. Pack one anyway!" : "Your first picnic each day earns " + SidHomeTasks.Reward(SidHomeTasks.Picnic) + " coins.",
                18, ArcUI.Bold, claimed ? ArcUI.InkSoft : ArcUI.GoldDark, TextAnchor.MiddleCenter, 20, y + 6, 290, 46), 12);
            ArcFx.Pop(card, 0.3f);
            MarkRows();
        }

        void MarkRows()
        {
            int at = (int)step;
            for (int i = 0; i < rows.Count; i++)
            {
                var r = rows[i];
                bool done = i < at, now = i == at;
                r.dot.color = done ? ArcUI.Good : now ? Tint : SidUI.Hex("#E8DCCB");
                r.num.gameObject.SetActive(!done); r.check.gameObject.SetActive(done);
                r.label.color = done ? ArcUI.A(ArcUI.InkSoft, 0.75f) : ArcUI.Ink;
                r.label.font = now ? ArcUI.Heavy : ArcUI.Bold;
                r.row.color = now ? ArcUI.A(Tint, 0.16f) : new Color(1, 1, 1, 0);
                if (now) ArcFx.Pop(r.row, 0.25f);
            }
        }

        // ================================================================== steps
        void Go(Step s)
        {
            step = s; idle = 0; handClock = 0;
            MarkRows();
            stepT.text = s >= Step.Done ? "✓" : ((int)s + 1).ToString();
            ArcUI.SetBar(meterFill, (int)s / 5f);
            knifeRt.gameObject.SetActive(s == Step.Slice);
            cutBand.gameObject.SetActive(s == Step.Slice);
            gaugeRt.gameObject.SetActive(s == Step.Wrap);
            if (s == Step.Pack) foreach (var t in new[] { lemonade, cup }) { t.rt.gameObject.SetActive(true); ArcFx.Pop(t.rt, 0.3f); }
            if (s == Step.Cover) { cloth.rt.gameObject.SetActive(true); ArcFx.Pop(cloth.rt, 0.3f); }
            SetHint(Hint(), true);
            tipT.text = Tip(s);
            ArcFx.Pop(tipRt, 0.25f);
        }

        string Hint()
        {
            switch (step)
            {
                case Step.Slice: return "Click when the knife is on the green line to cut a slice (" + cuts + "/2).";
                case Step.Fill:
                    return !usedLettuce && !usedTomato ? "Click the " + (haveLettuce > 0 && haveTomato > 0 ? "lettuce or the tomato" : haveLettuce > 0 ? "lettuce" : "tomato") + " to put it on the bread."
                        : haveLettuce > 0 && !usedLettuce ? "Add the lettuce too if you like, or click the top slice to close the sandwich."
                        : haveTomato > 0 && !usedTomato ? "Add the tomato too if you like, or click the top slice to close the sandwich."
                        : "Now click the top slice to close the sandwich.";
                case Step.Wrap: return wrap > 0.02f && wrap < WrapLo ? "Keep going: hold the sandwich again and let go in the green." : "Press and hold the sandwich to wrap it. Let go when the gauge is in the green.";
                case Step.Pack: return "Click the sandwich, the lemonade and the cup to pack them in the basket (" + packed + "/3).";
                case Step.Cover: return "Click the cloth to tuck it over the basket.";
                default: return "Ready for a picnic!";
            }
        }

        static string Tip(Step s)
        {
            switch (s)
            {
                case Step.Slice: return "Watch the knife, not the bread: wait for it to reach the green line, then click.";
                case Step.Fill: return "Lettuce, tomato, or both! Each one you add comes out of your bag.";
                case Step.Wrap: return "Snug, not squashed: let go while the needle is in the green.";
                case Step.Pack: return "Any order you like. The basket keeps count.";
                case Step.Cover: return "The cloth keeps everything fresh until you find a sunny spot.";
                default: return "";
            }
        }

        void SetHint(string text, bool pulse)
        {
            if (!hintT || hintT.text == text) return;
            hintT.text = text;
            if (pulse) ArcFx.Pop(hintT, 0.22f);
        }

        // ---- the pointer
        void Down(Vector2 p)
        {
            if (!running || modal) return;
            idle = 0; handClock = 0;
            switch (step)
            {
                case Step.Slice:
                    if (p.x > 400 && p.x < 1000 && p.y > 420 && p.y < 800) Cut();
                    break;
                case Step.Fill:
                    if (Over(lettuce, p)) AddFilling(true);
                    else if (Over(tomato, p)) AddFilling(false);
                    else if (Over(topSlice, p)) PutTopOn();
                    break;
                case Step.Wrap:
                    if (Over(sandwich, p)) held = true;
                    break;
                case Step.Pack:
                    if (Over(sandwich, p)) Pack(sandwich);
                    else if (Over(lemonade, p)) Pack(lemonade);
                    else if (Over(cup, p)) Pack(cup);
                    break;
                case Step.Cover:
                    if (Over(cloth, p) || Over(basket, p)) CoverIt();
                    break;
            }
        }

        void Up()
        {
            if (!held) return;
            held = false;
            if (step == Step.Wrap) StopWrap();
        }

        static bool Over(Thing t, Vector2 p) => t != null && t.rt && t.rt.gameObject.activeInHierarchy && Mathf.Abs(p.x - t.pos.x) <= t.half.x && Mathf.Abs(p.y - t.pos.y) <= t.half.y;
        float KnifeX => Mathf.Lerp(KnifeLo, KnifeHi, 0.5f - 0.5f * Mathf.Cos(knifeT));
        float CutX => loafLeft + CutWidth;

        // ---- 1 slice
        void Cut() => CutAt(KnifeX);

        void CutAt(float x)
        {
            if (step != Step.Slice || cuts >= 2) return;
            bool ok = Mathf.Abs(x - CutX) <= CutOk;
            if (ok) { good++; toast.Show(cuts == 0 ? "Neat slice!" : "Another neat one!", ArcUI.Good, 1.2f); SidAudio.Play("chime_soft", 0.5f, true); }
            else toast.Show(x < CutX ? "A thin one! Still tasty." : "A thick one! Extra hearty.", ArcUI.Warn, 1.4f);
            SidAudio.Play("tick", 0.6f, true);
            float cutAt = Mathf.Clamp(x, loafLeft + 30, loafLeft + 130);
            cuts++;
            // the slice hops off: the first to the plate (the bottom of the sandwich), the second to the board's end
            var flyer = ArcUI.Box(scene, "Flying slice", 0, 0, 220, 46);
            Slab(flyer, 110, 23, "Slice");
            flyer.SetSiblingIndex(handRt.GetSiblingIndex());
            var from = new Vector2((loafLeft + cutAt) / 2, 626);
            loafLeft = cutAt;
            LayoutLoaf();
            ArcFx.Shake(knifeRt, 0.2f);
            if (cuts == 1)
                Launch(flyer, from, SandwichAt + new Vector2(0, 60), 0.5f, () => { Destroy(flyer.gameObject); bottomSlice.gameObject.SetActive(true); ArcFx.Pop(bottomSlice, 0.2f); });
            else
            {
                topSlice.rt.gameObject.SetActive(false);
                Launch(flyer, from, TopRest, 0.4f, () => { Destroy(flyer.gameObject); topSlice.rt.gameObject.SetActive(true); ArcFx.Pop(topSlice.rt, 0.2f); });
            }
            if (cuts >= 2) Later(0.5f, () => Go(Step.Fill)); else SetHint(Hint(), true);
        }

        // ---- 2 fill and top
        void AddFilling(bool isLettuce)
        {
            if (step != Step.Fill) return;
            int have = isLettuce ? haveLettuce : haveTomato;
            bool used = isLettuce ? usedLettuce : usedTomato;
            if (have < 1) { toast.Show("You have no " + (isLettuce ? "lettuce" : "tomatoes") + ": the Fresh Market sells them.", ArcUI.Warn, 2.2f); ArcFx.Shake((isLettuce ? lettuce : tomato).rt, 0.3f); return; }
            if (used) { toast.Show("That's already on!", SidUI.Sea, 1.2f); return; }
            if (isLettuce) usedLettuce = true; else usedTomato = true;
            SidAudio.Play("pop", 0.5f, true);
            var src = isLettuce ? lettuce : tomato;
            var flyer = ArcUI.Box(scene, "Flying filling", 0, 0, 100, 100);
            if (isLettuce) LettuceArt(flyer, 100, 90); else ArcUI.Img(flyer, ChoreArt.Emoji("tomato"), Color.white, 0, 0, 100, 100);
            flyer.SetSiblingIndex(handRt.GetSiblingIndex());
            Launch(flyer, src.pos, SandwichAt + new Vector2(0, 20), 0.45f, () =>
            {
                Destroy(flyer.gameObject);
                StackLayers();
                var layer = isLettuce ? lettuceLayer : tomatoLayer;
                layer.gameObject.SetActive(true); ArcFx.Pop(layer, 0.2f);
                Sparkle(SandwichAt + new Vector2(0, 10));
                SetHint(Hint(), true);
            });
        }

        /// <summary>The layers from the plate up: bottom slice, lettuce, tomato, the top slice.</summary>
        void StackLayers()
        {
            float y = 150 - 23;
            if (usedLettuce) { y -= 12; lettuceLayer.rectTransform.CC(130, y, 236, 28); y -= 12; }
            if (usedTomato) { y -= 10; tomatoLayer.rectTransform.CC(130, y, 206, 22); y -= 10; }
            topLayer.rectTransform.CC(130, y - 22, 220, 46);
        }

        void PutTopOn()
        {
            if (step != Step.Fill) return;
            if (!usedLettuce && !usedTomato) { toast.Show("Put a filling on first!", ArcUI.Warn, 1.4f); ArcFx.Shake(topSlice.rt, 0.3f); return; }
            SidAudio.Play("place", 0.6f, true);
            StackLayers();
            topSlice.rt.gameObject.SetActive(false);
            var flyer = ArcUI.Box(scene, "Flying top", 0, 0, 220, 46);
            Slab(flyer, 110, 23, "Slice");
            Launch(flyer, TopRest, SandwichAt + new Vector2(0, topLayer.rectTransform.anchoredPosition.y * -1 - 90), 0.45f, () =>
            {
                Destroy(flyer.gameObject);
                topLayer.gameObject.SetActive(true); ArcFx.Pop(sandwich.rt, 0.25f);
                Sparkle(SandwichAt + new Vector2(0, -40));
                Go(Step.Wrap);
            });
        }

        // ---- 3 wrap
        void StopWrap()
        {
            if (wrap < WrapLo) { SetHint(Hint(), true); return; }
            FinishWrap(wrap <= WrapHi);
        }

        void FinishWrap(bool ok)
        {
            held = false;
            if (ok) { good++; toast.Show("Wrapped up snug!", ArcUI.Good, 1.4f); SidAudio.Play("chime_soft", 0.5f, true); }
            else toast.Show("A little squashed, but it'll travel!", ArcUI.Warn, 1.8f);
            wrapPaper.TL(8, 30, 244, 150);
            ribbon.gameObject.SetActive(true); ribbon.SetAsLastSibling(); ArcFx.Pop(ribbon, 0.25f);
            Go(Step.Pack);
        }

        // ---- 4 pack
        void Pack(Thing t)
        {
            if (step != Step.Pack || inBasket.Contains(t.name)) return;
            inBasket.Add(t.name);
            SidAudio.Play("pickup", 0.5f, true);
            HideHand();
            t.rt.SetSiblingIndex(handRt.GetSiblingIndex());
            Launch(t.rt, t.pos, BasketAt + new Vector2(0, -20), 0.5f, () =>
            {
                t.rt.gameObject.SetActive(false);
                packed++;
                packT.text = packed + "/3";
                SidAudio.Play("place", 0.5f, true);
                ArcFx.Pop(basket.rt, 0.25f);
                Sparkle(BasketAt + new Vector2(0, -60));
                if (packed >= 3) Go(Step.Cover); else SetHint(Hint(), true);
            }, 0.6f);
        }

        // ---- 5 cover
        void CoverIt()
        {
            if (step != Step.Cover) return;
            step = Step.Done;
            SidAudio.Play("fabric", 0.6f, true);
            Launch(cloth.rt, cloth.pos, BasketAt + new Vector2(0, -24), 0.45f, () =>
            {
                cloth.rt.gameObject.SetActive(false);
                cover.gameObject.SetActive(true); ArcFx.Pop(cover, 0.25f); ArcFx.Pop(basket.rt, 0.3f);
                Sparkle(BasketAt + new Vector2(-60, -80)); Sparkle(BasketAt + new Vector2(60, -80));
                Later(0.5f, Finish);
            });
        }

        void Finish()
        {
            if (!running) return;
            MarkRows();
            stepT.text = "✓";
            SetHint(Hint(), true);
            ArcUI.SetBar(meterFill, 1);
            HideHand();
            SidSave.State?.SetFlag("picnic_learned");
            int stars = 1 + (good >= 2 ? 1 : 0) + (good >= 3 ? 1 : 0);
            string fill = usedLettuce && usedTomato ? "lettuce and tomato" : usedLettuce ? "lettuce" : "tomato";
            SidHouseSecurity.Run(SidHouseAction.Other, () =>
            {
                var s = SidSave.State;
                if (s != null)
                {
                    s.Add("bread", -1);
                    if (usedLettuce) s.Add("lettuce", -1);
                    if (usedTomato) s.Add("tomato", -1);
                    s.Add("picnic", 1);
                }
                paid = SidHomeTasks.Claim(SidHomeTasks.Picnic);
                RefreshCoins();
                SidAudio.Play("gift", 0.6f, true);
                if (paid > 0) SidAudio.Play("coin", 0.7f, true);
                string body = "A " + fill + " sandwich, lemonade and a cup, under a gingham cloth. The basket is in your bag: share it with a friend!"
                    + (paid > 0 ? "" : "\nToday's picnic coins are already collected: come back tomorrow.");
                bool more = s != null && s.Count("bread") > 0 && s.Count("lettuce") + s.Count("tomato") > 0;
                var buttons = more
                    ? new[] { ("Pack another", (Action)(() => { Shutdown(); Open(); }), ArcUI.Look.Cream, "restart"), ("Lovely!", (Action)Shutdown, ArcUI.Look.Sage, "check") }
                    : new[] { ("Lovely!", (Action)Shutdown, ArcUI.Look.Sage, "check") };
                var card = ArcUI.Result(stage, "Picnic time", stars == 3 ? "A perfect picnic!" : stars == 2 ? "A lovely picnic" : "A picnic basket", stars, "basket", body,
                    new[] { ("coin", "Coins", paid > 0 ? "+" + paid : "0"), ("star", "Done well", good + "/3") }, out modal, buttons);
                card.name = "Picnic result";
                modalKind = "result";
                ArcUI.Confetti(stage);
            });
        }

        // ---- the card shown when something is missing
        void ShowMissing()
        {
            CloseModal();
            string need = (haveBread < 1 ? "a loaf of bread (Morning Tide Coffee House on " + SidMapMarkers.ShopStreet("cafe") + " or the Fresh Market on Beacon Ave)" : "")
                + (haveBread < 1 && haveLettuce + haveTomato < 1 ? " and " : "")
                + (haveLettuce + haveTomato < 1 ? "a lettuce or a tomato (the Fresh Market, or grow them in your garden)" : "");
            var card = ArcUI.Dialog(stage, "Picnic time", "Missing ingredients", "To pack a picnic you need " + need + ". You have " + haveBread + " bread, "
                + haveLettuce + " lettuce and " + haveTomato + " tomatoes.", out modal, ("OK", Shutdown, ArcUI.Look.Sage, "check"));
            card.name = "Missing card";
            modalKind = "missing";
        }

        // ================================================================== every frame
        readonly List<(float at, Action a)> timers = new List<(float, Action)>();
        void Later(float s, Action a) => timers.Add((Time.unscaledTime + s, a));

        void Launch(RectTransform rt, Vector2 from, Vector2 to, float dur, Action done, float endScale = 1)
        {
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = new Vector2(from.x, -from.y);
            flying.Add(new Fly { rt = rt, from = from, to = to, dur = dur, done = done, t = 0 });
        }

        void Update()
        {
            if (!running) return;
            float dt = Mathf.Min(Time.unscaledDeltaTime, 0.1f);
            for (int i = 0; i < timers.Count; i++)
                if (Time.unscaledTime >= timers[i].at) { var a = timers[i].a; timers.RemoveAt(i); i--; try { a(); } catch (Exception e) { Debug.LogException(e); } }
            for (int i = flying.Count - 1; i >= 0; i--)
            {
                var f = flying[i]; f.t += dt;
                float k = Mathf.Clamp01(f.t / f.dur), e = 1 - (1 - k) * (1 - k);
                var p = Vector2.Lerp(f.from, f.to, e) + new Vector2(0, -Mathf.Sin(k * Mathf.PI) * 90);
                if (f.rt) { f.rt.anchoredPosition = new Vector2(p.x, -p.y); f.rt.localScale = Vector3.one * Mathf.Lerp(1, 0.85f, k); }
                if (k >= 1) { flying.RemoveAt(i); if (f.rt) f.rt.localScale = Vector3.one; try { f.done?.Invoke(); } catch (Exception ex) { Debug.LogException(ex); } }
            }
            if (held && !Input.GetMouseButton(0) && !testHold) Up();
            switch (step)
            {
                case Step.Slice:
                    if (!modal) knifeT += dt * Mathf.PI / 1.1f;
                    knifeRt.anchoredPosition = new Vector2(KnifeX, -560);
                    ((RectTransform)cutBand.transform).CC(CutX, 626, CutOk * 2, 170);
                    cutBand.GetComponent<Image>().color = ArcUI.A(ArcUI.Good, Mathf.Abs(KnifeX - CutX) <= CutOk ? 0.7f : 0.32f);
                    break;
                case Step.Wrap:
                    if (held)
                    {
                        wrap += dt * 0.3f;
                        if (wrap > 1.05f) { wrap = 1; FinishWrap(false); break; }
                    }
                    wrapPaper.gameObject.SetActive(wrap > 0.01f);
                    float wv = Mathf.Clamp01(wrap);
                    wrapPaper.TL(8, 180 - 150 * wv, 244, 150 * wv);
                    ((RectTransform)gaugeFill.transform).TL(18, 12 + 190 * (1 - wv), 28, 190 * wv);
                    ((RectTransform)gaugeNeedle.transform).TL(4, 9 + 190 * (1 - wv), 56, 6);
                    gaugeBand.color = ArcUI.A(ArcUI.Good, wv >= WrapLo && wv <= WrapHi ? 0.75f : 0.45f);
                    break;
            }
            Guide(dt);
        }

        void Sparkle(Vector2 at)
        {
            var s = ArcUI.Img(scene, ChoreArt.Sparkle(), new Color(1f, 0.92f, 0.55f, 1), 0, 0, 60, 60, false);
            s.raycastTarget = false;
            s.rectTransform.CC(at.x + UnityEngine.Random.Range(-30f, 30f), at.y, 60, 60);
            ArcFx.Pop(s, 0.3f); ArcFx.Life(s, 0.7f, 0.3f);
        }

        // ================================================================== guidance: glow, then the hand
        Thing Needed()
        {
            switch (step)
            {
                case Step.Slice: return Mathf.Abs(KnifeX - CutX) <= CutOk ? loaf : null;
                case Step.Fill: return !usedLettuce && !usedTomato ? (haveLettuce > 0 ? lettuce : tomato) : topSlice;
                case Step.Wrap: return sandwich;
                case Step.Pack: return new[] { sandwich, lemonade, cup }.FirstOrDefault(t => !inBasket.Contains(t.name));
                case Step.Cover: return cloth;
                default: return null;
            }
        }

        void Guide(float dt)
        {
            foreach (var t in new[] { loaf, lettuce, tomato, topSlice, sandwich, lemonade, cup, cloth, basket }) if (t?.glow) SetA(t.glow, 0);
            if (modal || step == Step.Done || flying.Count > 0) { HideHand(); return; }
            var need = Needed();
            if (need == null || held) { HideHand(); return; }
            idle += dt;
            bool timing = step == Step.Slice;
            bool glow = learning || timing || idle > 3, hand = !timing && (learning ? idle > 0.8f : idle > 8);
            if (glow) Glow(need);
            if (hand) ShowHand(need, dt); else HideHand();
        }

        static void Glow(Thing t)
        {
            if (t?.glow == null) return;
            float pulse = 0.5f + Mathf.Sin(Time.unscaledTime * 5) * 0.5f;
            SetA(t.glow, 0.35f + pulse * 0.45f);
            t.glow.rectTransform.localScale = Vector3.one * (1 + pulse * 0.08f);
        }

        static void SetA(Image i, float a) { var c = i.color; c.a = a; i.color = c; }

        void ShowHand(Thing need, float dt)
        {
            handRt.gameObject.SetActive(true);
            handRt.SetAsLastSibling();
            handClock += dt;
            bool hold = step == Step.Wrap;
            float c = handClock % (hold ? 2.4f : 1.2f);
            float press = hold ? (c < 1.8f ? 1 : 0) : (c < 0.4f ? Mathf.Sin(c / 0.4f * Mathf.PI) : 0);
            float s = 1 - press * 0.12f;
            handRt.localScale = new Vector3(s, s, 1);
            var tip = need.pos + new Vector2(0, -10);
            handRt.anchoredPosition = new Vector2(tip.x, -tip.y);
        }

        void HideHand()
        {
            if (handRt && handRt.gameObject.activeSelf) handRt.gameObject.SetActive(false);
            handClock = 0;
        }

        // ================================================================== leaving
        void CloseModal()
        {
            if (modal) Destroy(modal);
            modal = null; modalKind = null;
        }

        void AskLeave()
        {
            if (!running) return;
            if (step == Step.Done || missing) { Shutdown(); return; }
            if (modalKind == "leave") return;
            CloseModal();
            var card = ArcUI.Dialog(stage, null, "Leave your picnic?", "Nothing is used up until the basket is packed: you can come back any time.",
                out modal,
                ("Keep packing", CloseModal, ArcUI.Look.Sage, null),
                ("Leave", Shutdown, ArcUI.Look.Coral, null));
            card.name = "Leave card";
            modalKind = "leave";
        }

        bool OnEscape()
        {
            if (!running) return false;
            if (modal && modalKind == "leave") { CloseModal(); return true; }
            if (step == Step.Done || missing) { Shutdown(); return true; }
            AskLeave();
            return true;
        }

        void Shutdown()
        {
            SidGame.EscapeHandlers.Remove(OnEscape);
            if (Instance == this) Instance = null;
            Close();
        }

        void OnDestroy() { SidGame.EscapeHandlers.Remove(OnEscape); if (Instance == this) Instance = null; }

        public override void Quit() => Shutdown();

        // ================================================================== automated checks
        internal int Paid => paid;
        internal bool ResultShown => modal && modalKind == "result";
        internal bool MissingShown => modal && modalKind == "missing";
        internal bool HandShown => handRt && handRt.gameObject.activeInHierarchy;
        internal bool Busy => flying.Count > 0 || timers.Count > 0;
        internal float TestWrap => wrap;

        /// <summary>Plays the current step as a careful player would (wait for <see cref="Busy"/> between calls).</summary>
        internal void TestStep()
        {
            switch (step)
            {
                case Step.Slice: CutAt(CutX); break;
                case Step.Fill:
                    if (!usedLettuce && !usedTomato) AddFilling(haveLettuce > 0);
                    else PutTopOn();
                    break;
                case Step.Wrap: wrap = (WrapLo + WrapHi) / 2; held = true; Up(); break;
                case Step.Pack: var t = Needed(); if (t != null) Pack(t); break;
                case Step.Cover: CoverIt(); break;
            }
        }

        /// <summary>Holds the pointer down on the sandwich (wrapping).</summary>
        internal void TestHold(bool on)
        {
            testHold = on;
            if (on) { held = true; idle = 0; } else Up();
        }
    }
}
