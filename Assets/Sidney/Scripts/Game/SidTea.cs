using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace SidneyHarbor.Game
{
    /// <summary>Making a cup of tea at your own stove ("Make tea" on the kettle; SH-068).  Laid out like the café's coffee
    /// bar (<see cref="SidCoffeeBar"/>): a full-screen 1920 × 1080 frame with a top bar (title, today's coins, Exit), a
    /// hint line with the step and a progress meter, and the kitchen counter below with the recipe card on the left, a tip
    /// card under it, a glow on the next thing to touch and a pointing hand when the player waits.  Six short steps, each a
    /// press or a press-and-hold with a gauge whose green band is "just right":
    /// <list type="number">
    /// <item><b>Fill</b>: hold the tap; let go with the kettle's water in the green.</item>
    /// <item><b>Boil</b>: click the kettle onto the hob, then click it again when the heat needle is in the green.</item>
    /// <item><b>Pick</b>: click one of four tea tins (each has its own ideal strength).</item>
    /// <item><b>Pour</b>: hold the kettle to pour; let go with the mug in the green.</item>
    /// <item><b>Steep</b>: click the tea bag out when the strength needle is in this tea's green.</item>
    /// <item><b>Extras</b>: milk, honey or lemon if you like, then click the mug.</item>
    /// </list>
    /// Stars for the steps done well; the cup goes in the bag, and the first cup of the day pays
    /// <see cref="SidHomeTasks"/>' tea coins.  Stage 1840 × 850, measured from its top-left.</summary>
    public sealed class SidTea : SidMini
    {
        public enum Step { Fill, Boil, Pick, Pour, Steep, Extras, Done }
        const float SW = 1920, SH = 1080, StageX = 40, StageY = 208, W = 1840, H = 850;
        static readonly Color Tint = SidUI.Hex("#C98A4B"), Water = SidUI.Hex("#CFE6EE"), Milk = SidUI.Hex("#F3E6D2");

        sealed class Tea { public string id, name, label; public Color tin, brew; public float lo, hi; }
        static readonly Tea[] Teas =
        {
            new Tea { id = "breakfast", name = "English Breakfast", label = "Breakfast", tin = SidUI.Hex("#B5473A"), brew = SidUI.Hex("#7A3B17"), lo = 0.66f, hi = 0.86f },
            new Tea { id = "earlgrey", name = "Earl Grey", label = "Earl Grey", tin = SidUI.Hex("#4C5F8C"), brew = SidUI.Hex("#8C4E22"), lo = 0.56f, hi = 0.76f },
            new Tea { id = "chamomile", name = "Chamomile", label = "Chamomile", tin = SidUI.Hex("#D9A62E"), brew = SidUI.Hex("#D69A2A"), lo = 0.44f, hi = 0.66f },
            new Tea { id = "peppermint", name = "Peppermint", label = "Mint", tin = SidUI.Hex("#4E9A6B"), brew = SidUI.Hex("#8FA347"), lo = 0.38f, hi = 0.6f },
        };
        static readonly string[] StepNames = { "Fill the kettle", "Boil the water", "Pick a tea", "Pour", "Steep", "Make it yours" };

        // the bands on the gauges (0 at the bottom, 1 at the top)
        const float FillLo = 0.6f, FillHi = 0.85f, BoilLo = 0.8f, BoilHi = 0.96f, CupLo = 0.7f, CupHi = 0.9f;
        // where things stand on the counter (centres, stage coordinates)
        static readonly Vector2 Spout = new Vector2(546, 276), KettleHome = new Vector2(530, 604), HobAt = new Vector2(940, 690), OnHob = new Vector2(940, 604),
            MugAt = new Vector2(1450, 616), Jug = new Vector2(1655, 640), Honey = new Vector2(1772, 682), Lemon = new Vector2(1248, 704);
        static readonly Vector2 KettleSize = new Vector2(230, 194), MugSize = new Vector2(200, 212);

        sealed class Thing { public string name; public RectTransform rt; public Image glow; public Vector2 pos, half; public Image badge; }
        sealed class Gauge { public RectTransform rt; public Image band, fill, needle; public Text label; }

        RectTransform screen, scene, clip, ticketRt, tipRt, handRt;
        Text hintT, stepT, coinsT, tipT;
        Image stepDot, meterFill, liquid, burner, stream, lemonOnMug;
        Thing tap, kettle, mug, bag, jug, honey, lemon;
        readonly Thing[] tins = new Thing[4];
        Gauge waterG, heatG, cupG;
        Button enjoyBtn;
        ArcPointer input;
        ArcToast toast;
        GameObject modal; string modalKind;
        readonly List<(Image dot, Text num, Image check, Text label, Image row)> rows = new List<(Image, Text, Image, Text, Image)>();
        readonly List<(Image img, Vector2 v, float life, float size)> puffs = new List<(Image, Vector2, float, float)>();

        Step step;
        float water, heat, cup, strength, idle, handClock, puffClock;
        bool held, onHob, pouring, whistled, milk, withHoney, withLemon, learning;
        Vector2 kettlePos;
        Tea tea;
        int good;
        int paid = -1;

        /// <summary>The tea being made, if any.</summary>
        public static SidTea Instance { get; private set; }
        /// <summary>The step being made.</summary>
        public Step Current => step;

        public static SidTea Open()
        {
            if (Instance) return Instance;
            if (Active || !SidGame.I) return null;
            if (SidHouseSecurity.Gate(SidHouseAction.Other, () => Open())) return null;
            var t = new GameObject("Tea").AddComponent<SidTea>(); t.Show(); return t;
        }

        // ================================================================== building
        void Show()
        {
            Instance = this;
            SidGame.I.SetMode(SidGame.GameMode.Minigame);
            Active = this;
            var bg = SidUI.Panel(SidUI.RootRT, SidUI.Hex("#2E2620"), null, "Tea screen");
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
            learning = SidSave.State != null && !SidSave.State.Flag("tea_learned");
            Go(Step.Fill);
        }

        void BuildFrame()
        {
            var bar = ArcUI.Panel(screen, ArcUI.A(SidUI.Hex("#FFF9EE"), 0.96f), 0, 0, SW, 104, null, "Top bar"); bar.sprite = null;
            ArcUI.Panel(screen, Tint, 0, 100, SW, 6, null, "Trim").sprite = null;
            var help = ArcUI.Btn(screen, "Show me", () => { idle = 99; handClock = 0; SidAudio.Play("tick", 0.4f, true); }, ArcUI.Look.Cream, 30, 16, 230, 72, 27, "question");
            help.name = "Button Show me";
            ArcUI.Emoji(screen, "teacup", 330, 52, 64);
            ArcUI.Fit(ArcUI.Txt(screen, "Tea time · Your kitchen", 46, ArcUI.Display, ArcUI.Ink, TextAnchor.MiddleLeft, 378, 12, SW - 700 - 378, 80, "Title"), 26);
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
            int r = SidHomeTasks.Reward(SidHomeTasks.Tea);
            coinsT.text = paid > 0 ? "+" + paid + " coins!" : SidHomeTasks.Claimed(SidHomeTasks.Tea) ? "Coins collected today" : "First cup today: +" + r;
        }

        void BuildStage()
        {
            var stage = ArcUI.Box(screen, "Stage", StageX, StageY, W, H);
            this.stage = stage;
            ArcUI.Panel(stage, new Color(0, 0, 0, 0.22f), -12, -6, W + 24, H + 26, SidUI.Soft, "Shadow");
            ArcUI.Panel(stage, SidUI.Hex("#FFF7E8"), -8, -8, W + 16, H + 16, SidUI.RoundLg, "Rim");
            var c = ArcUI.Panel(stage, SidUI.Hex("#F3E6D2"), 0, 0, W, H, SidUI.RoundLg, "Scene");
            c.raycastTarget = true;
            c.gameObject.AddComponent<Mask>().showMaskGraphic = true;
            clip = (RectTransform)c.transform;
            scene = ArcUI.Box(clip, "Content", 0, 0, W, H);
            ArcUI.Cover(scene, ChoreArt.Get("Dishes/background"), 0, 0, W, H);
            input = ArcPointer.On(c);
            input.down = uv => Down(Vector2.Scale(uv, new Vector2(W, H)));
            input.up = _ => Up();
            toast = new ArcToast(stage, 60);

            // the tea shelf on the wall, four tins on it
            ArcUI.Panel(scene, SidUI.Hex("#9A6B43"), 1050, 252, 560, 20, SidUI.Round, "Shelf");
            ArcUI.Panel(scene, new Color(0, 0, 0, 0.12f), 1060, 272, 540, 10, SidUI.Round, "Shelf shadow");
            for (int i = 0; i < Teas.Length; i++)
            {
                var t = Teas[i];
                var p = new Vector2(1130 + i * 134, 176);
                var g = Thing0("Tin " + t.id, p, new Vector2(112, 150), new Vector2(60, 78));
                ArcUI.Panel(g.rt, Color.Lerp(t.tin, Color.black, 0.1f), 4, 6, 104, 144, SidUI.RoundLg, "Body");
                ArcUI.Panel(g.rt, Color.Lerp(t.tin, Color.black, 0.32f), 0, 0, 112, 26, SidUI.Round, "Lid");
                ArcUI.Panel(g.rt, Color.Lerp(t.tin, Color.white, 0.82f), 12, 54, 88, 56, SidUI.Round, "Label");
                ArcUI.Fit(ArcUI.Txt(g.rt, t.label, 20, ArcUI.Heavy, ArcUI.Ink, TextAnchor.MiddleCenter, 14, 56, 84, 52), 12);
                tins[i] = g;
            }

            // the sink and its tap (left), the kettle in the sink
            var basin = ArcUI.Panel(scene, SidUI.Hex("#B9C6CB"), 392, 528, 276, 186, SidUI.RoundLg, "Sink");
            ArcUI.Panel(basin.transform, SidUI.Hex("#98AAB1"), 14, 14, 248, 158, SidUI.RoundLg, "Basin");
            var tapGlow = GlowAt(new Vector2(510, 270), 230);
            var faucet = ArcUI.Img(scene, ChoreArt.Get("Dishes/faucet"), Color.white, 420, 150, 150, 286); faucet.name = "Tap art";
            tap = new Thing { name = "Tap", rt = faucet.rectTransform, pos = new Vector2(495, 290), half = new Vector2(80, 150), glow = tapGlow };
            stream = ArcUI.Panel(scene, new Color(0.72f, 0.88f, 0.98f, 0.85f), 0, 0, 16, 10, SidUI.Pill, "Water");
            stream.gameObject.SetActive(false);

            // the hob
            ArcUI.Panel(scene, SidUI.Hex("#3A3533"), 800, 640, 280, 112, SidUI.RoundLg, "Hob");
            var ring = ArcUI.Img(scene, ChoreArt.Ring(0.18f), SidUI.Hex("#6B625D"), 0, 0, 200, 62, false); ring.rectTransform.CC(HobAt.x, HobAt.y, 200, 62); ring.name = "Burner";
            burner = ArcUI.Img(scene, ChoreArt.Ring(0.24f), new Color(1, 0.45f, 0.15f, 0), 0, 0, 200, 62, false); burner.rectTransform.CC(HobAt.x, HobAt.y, 200, 62); burner.name = "Flame";

            // the mug on its coaster, and the tea bag in it (behind the mug's front)
            ArcUI.Img(scene, SidCoffeeArt.Get("coaster"), Color.white, 0, 0, 280, 105, false).rectTransform.CC(MugAt.x, MugAt.y + 108, 280, 105);
            bag = Thing0("Tea bag", MugAt + new Vector2(-26, -96), new Vector2(64, 80), new Vector2(60, 90));
            ArcUI.Panel(bag.rt, SidUI.Hex("#EDE3CF"), 31, -64, 3, 70, null, "String").sprite = null;
            var tag = ArcUI.Panel(bag.rt, SidUI.Hex("#FFF7E8"), 14, -96, 38, 34, SidUI.Round, "Tag");
            tag.name = "Tag";
            ArcUI.Img(bag.rt, SidCoffeeArt.Get("bag"), Color.white, 0, 0, 64, 80);
            bag.rt.gameObject.SetActive(false);
            mug = Thing0("Mug", MugAt, MugSize, new Vector2(110, 116));
            ArcUI.Img(mug.rt, SidCoffeeArt.Get("mug"), Color.white, 0, 0, MugSize.x, MugSize.y, false);
            liquid = ArcUI.Img(mug.rt, SidCoffeeArt.Get("mug_liquid"), Water, 0, 0, MugSize.x, MugSize.y, false);
            liquid.type = Image.Type.Filled; liquid.fillMethod = Image.FillMethod.Vertical; liquid.fillOrigin = 0; liquid.fillAmount = 0;
            lemonOnMug = ArcUI.Img(mug.rt, ChoreArt.Disc(), SidUI.Hex("#F2D04B"), 128, 18, 50, 50, false); lemonOnMug.name = "Lemon slice";
            lemonOnMug.gameObject.SetActive(false);

            // the extras (out from the Extras step)
            jug = Thing0("Milk jug", Jug, new Vector2(116, 143), new Vector2(64, 76));
            ArcUI.Img(jug.rt, SidCoffeeArt.Get("jug"), Color.white, 0, 0, 116, 143);
            honey = Thing0("Honey", Honey, new Vector2(86, 104), new Vector2(50, 60));
            ArcUI.Panel(honey.rt, SidUI.Hex("#E7A92D"), 4, 22, 78, 82, SidUI.RoundLg, "Jar");
            ArcUI.Panel(honey.rt, SidUI.Hex("#8A5A2B"), 10, 6, 66, 22, SidUI.Round, "Lid");
            ArcUI.Panel(honey.rt, SidUI.Hex("#FFF3D2"), 12, 48, 62, 30, SidUI.Round, "Label");
            ArcUI.Fit(ArcUI.Txt(honey.rt, "HONEY", 15, ArcUI.Heavy, SidUI.Hex("#8A5A2B"), TextAnchor.MiddleCenter, 12, 48, 62, 30), 10);
            lemon = Thing0("Lemon", Lemon, new Vector2(96, 96), new Vector2(54, 54));
            ArcUI.Img(lemon.rt, ChoreArt.Disc(), SidUI.Hex("#F2D04B"), 0, 0, 96, 96, false);
            ArcUI.Img(lemon.rt, ChoreArt.Disc(), SidUI.Hex("#FBEFA0"), 10, 10, 76, 76, false);
            for (int k = 0; k < 4; k++)
            {
                var seg = ArcUI.Panel(lemon.rt, SidUI.Hex("#F2D04B"), 46, 12, 4, 72, null, "Segment"); seg.sprite = null;
                seg.rectTransform.pivot = new Vector2(0.5f, 0.5f); seg.rectTransform.anchoredPosition = new Vector2(48, -48); seg.rectTransform.localRotation = Quaternion.Euler(0, 0, k * 45);
            }
            foreach (var x in new[] { jug, honey, lemon })
            {
                x.badge = ArcUI.Panel(x.rt, ArcUI.Good, x.rt.sizeDelta.x - 30, -8, 38, 38, SidUI.Circle, "Added");
                ArcUI.Icon(x.badge.transform, "check", Color.white, 19, 19, 26);
                x.badge.gameObject.SetActive(false);
                x.rt.gameObject.SetActive(false);
            }

            // the kettle (last of the counter things: it passes in front of the mug when pouring)
            kettle = Thing0("Kettle", KettleHome, KettleSize, new Vector2(112, 92));
            ArcUI.Img(kettle.rt, SidCoffeeArt.Get("kettle"), Color.white, 0, 0, KettleSize.x, KettleSize.y);
            kettlePos = KettleHome;

            // the gauges
            waterG = MakeGauge("Water gauge", 700, 420, "WATER", SidUI.Hex("#6FB2E0"), FillLo, FillHi);
            heatG = MakeGauge("Heat gauge", 1110, 420, "HEAT", SidUI.Hex("#F3955A"), BoilLo, BoilHi);
            cupG = MakeGauge("Cup gauge", 1290, 420, "MUG", SidUI.Hex("#6FB2E0"), CupLo, CupHi);
            heatG.rt.gameObject.SetActive(false); cupG.rt.gameObject.SetActive(false);

            enjoyBtn = ArcUI.Btn(scene, "Enjoy it", Serve, ArcUI.Look.Sage, MugAt.x - 115, 382, 230, 66, 26, "check");
            enjoyBtn.name = "Button Enjoy";
            enjoyBtn.gameObject.SetActive(false);

            // the recipe card and the tip card
            ticketRt = ArcUI.Box(scene, "Recipe", 24, 24, 330, 560);
            tipRt = ArcUI.Box(scene, "Tip", 24, 600, 330, 226);
            ArcUI.CardPanel(tipRt, 0, 0, 330, 226, SidUI.Hex("#FFFBF3"), false);
            var disc = ArcUI.Panel(tipRt, SidUI.Hex("#F6EBD8"), 16, 16, 70, 70, SidUI.Circle, "Face");
            ArcUI.Emoji(disc.transform, "teacup", 35, 35, 48);
            ArcUI.Txt(tipRt, "TEA TIP", 18, ArcUI.Heavy, ArcUI.SageDark, TextAnchor.MiddleLeft, 100, 22, 210, 28);
            ArcUI.Txt(tipRt, "From the tin", 18, ArcUI.Bold, ArcUI.InkSoft, TextAnchor.MiddleLeft, 100, 50, 210, 28);
            tipT = ArcUI.Txt(tipRt, "", 21, ArcUI.Bold, ArcUI.Ink, TextAnchor.UpperLeft, 18, 100, 296, 118, "Tip");
            tipT.lineSpacing = 0.95f; ArcUI.Fit(tipT, 14); tipT.verticalOverflow = VerticalWrapMode.Truncate;
            BuildTicket();

            // the pointing hand (fingertip at its 30, 8 of 110 x 140)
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

        Image GlowAt(Vector2 at, float size)
        {
            var g = ArcUI.Img(scene, ChoreArt.Blob(0.35f), new Color(1f, 0.86f, 0.45f, 0), 0, 0, size, size, false);
            g.rectTransform.CC(at.x, at.y, size, size); g.name = "Glow";
            return g;
        }

        Gauge MakeGauge(string name, float x, float y, string label, Color fill, float lo, float hi)
        {
            var g = new Gauge { rt = ArcUI.Box(scene, name, x, y, 64, 250) };
            var card = ArcUI.Panel(g.rt, ArcUI.A(SidUI.Hex("#FFFBF3"), 0.94f), 0, 0, 64, 250, SidUI.RoundLg, "Card");
            var o = card.gameObject.AddComponent<Outline>(); o.effectColor = ArcUI.Line; o.effectDistance = new Vector2(1.5f, -1.5f);
            ArcUI.Panel(g.rt, SidUI.Hex("#EFE3D0"), 14, 12, 36, 190, SidUI.Pill, "Track");
            g.band = ArcUI.Panel(g.rt, ArcUI.A(ArcUI.Good, 0.45f), 10, 0, 44, 10, SidUI.Round, "Green");
            g.fill = ArcUI.Panel(g.rt, fill, 18, 198, 28, 0, SidUI.Pill, "Fill");
            g.needle = ArcUI.Panel(g.rt, ArcUI.Ink, 4, 0, 56, 6, SidUI.Pill, "Needle");
            g.label = ArcUI.Fit(ArcUI.Txt(g.rt, label, 15, ArcUI.Heavy, ArcUI.InkSoft, TextAnchor.MiddleCenter, 0, 208, 64, 36, "Label"), 10);
            Band(g, lo, hi);
            Set(g, 0);
            return g;
        }

        static void Band(Gauge g, float lo, float hi) => ((RectTransform)g.band.transform).TL(10, 12 + 190 * (1 - hi), 44, 190 * (hi - lo));
        static void Set(Gauge g, float v)
        {
            v = Mathf.Clamp01(v);
            ((RectTransform)g.fill.transform).TL(18, 12 + 190 * (1 - v), 28, 190 * v);
            ((RectTransform)g.needle.transform).TL(4, 9 + 190 * (1 - v), 56, 6);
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
            ArcUI.Panel(card.transform, tea != null ? tea.tin : Tint, 14, 12, 302, 10, SidUI.Pill, "Band");
            ArcUI.Txt(card.transform, "TEA AT HOME", 18, ArcUI.Heavy, ArcUI.A(ArcUI.InkSoft, 0.9f), TextAnchor.MiddleCenter, 20, 28, 290, 28);
            ArcUI.Fit(ArcUI.Txt(card.transform, tea != null ? tea.name : "A cup of tea", 38, ArcUI.Display, ArcUI.Ink, TextAnchor.MiddleCenter, 16, 58, 298, 54, "Tea"), 20);
            // a small cup of it
            var cupG0 = ArcUI.Box(card.transform, "Cup", 0, 0, 96, 102).CC(165, 166, 96, 102);
            ArcUI.Img(cupG0, SidCoffeeArt.Get("mug"), Color.white, 0, 0, 96, 102, false);
            ArcUI.Img(cupG0, SidCoffeeArt.Get("mug_liquid"), tea != null ? tea.brew : Water, 0, 0, 96, 102, false);
            float y = 224, h = 46;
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
            bool claimed = SidHomeTasks.Claimed(SidHomeTasks.Tea) && paid <= 0;
            ArcUI.Fit(ArcUI.Txt(card.transform, claimed ? "Today's tea coins are collected. Brew one anyway!" : "Your first cup each day earns " + SidHomeTasks.Reward(SidHomeTasks.Tea) + " coins.",
                18, ArcUI.Bold, claimed ? ArcUI.InkSoft : ArcUI.GoldDark, TextAnchor.MiddleCenter, 20, y + 4, 290, 50), 12);
            ArcFx.Pop(card, 0.3f);
            if (scene) NoRays();
            MarkRows();
        }

        void MarkRows()
        {
            int at = (int)step;
            var tint = tea != null ? tea.tin : Tint;
            for (int i = 0; i < rows.Count; i++)
            {
                var r = rows[i];
                bool done = i < at, now = i == at;
                r.dot.color = done ? ArcUI.Good : now ? tint : SidUI.Hex("#E8DCCB");
                r.num.gameObject.SetActive(!done); r.check.gameObject.SetActive(done);
                r.label.color = done ? ArcUI.A(ArcUI.InkSoft, 0.75f) : ArcUI.Ink;
                r.label.font = now ? ArcUI.Heavy : ArcUI.Bold;
                r.row.color = now ? ArcUI.A(tint, 0.16f) : new Color(1, 1, 1, 0);
                if (now) ArcFx.Pop(r.row, 0.25f);
            }
        }

        // ================================================================== steps
        void Go(Step s)
        {
            step = s; idle = 0; handClock = 0;
            MarkRows();
            stepT.text = s >= Step.Done ? "✓" : ((int)s + 1).ToString();
            stepDot.color = tea != null ? tea.tin : Tint;
            ArcUI.SetBar(meterFill, (int)s / 6f);
            meterFill.color = tea != null ? tea.tin : Tint;
            waterG.rt.gameObject.SetActive(s == Step.Fill);
            heatG.rt.gameObject.SetActive(s == Step.Boil);
            cupG.rt.gameObject.SetActive(s == Step.Pour || s == Step.Steep);
            foreach (var x in new[] { jug, honey, lemon }) if (s == Step.Extras && !x.rt.gameObject.activeSelf) { x.rt.gameObject.SetActive(true); ArcFx.Pop(x.rt, 0.3f); }
            enjoyBtn.gameObject.SetActive(s == Step.Extras);
            if (s == Step.Extras) ArcFx.Pop(enjoyBtn, 0.3f);
            if (s == Step.Steep && tea != null)
            {
                cupG.label.text = "STRENGTH"; Band(cupG, tea.lo, tea.hi); cupG.fill.color = tea.brew; Set(cupG, 0);
            }
            SetHint(Hint(), true);
            tipT.text = Tip(s);
            ArcFx.Pop(tipRt, 0.25f);
        }

        string Hint()
        {
            switch (step)
            {
                case Step.Fill: return water > 0.02f && water < FillLo ? "A little more: hold the tap again and let go in the green." : "Press and hold the tap to fill the kettle. Let go when the water's in the green.";
                case Step.Boil: return !onHob ? "Click the kettle to put it on the hob." : heat >= BoilLo ? "It's whistling! Click the kettle now!" : "Heating up... click the kettle when the needle reaches the green.";
                case Step.Pick: return "Which tea today? Click a tin on the shelf.";
                case Step.Pour: return cup > 0.02f && cup < CupLo ? "Keep going: hold the kettle again and let go in the green." : "Press and hold the kettle to pour. Let go when the mug's in the green.";
                case Step.Steep: return "Steeping... click the tea bag out when the strength is in the green.";
                case Step.Extras: return "Milk, honey or lemon? Click any you like, then click your mug to enjoy it.";
                default: return "Enjoy your tea!";
            }
        }

        static string Tip(Step s)
        {
            switch (s)
            {
                case Step.Fill: return "Not too full! A kettle filled to the green boils quickest and won't splash.";
                case Step.Boil: return "Listen for the whistle. Take it off while the needle is in the green: any longer and it boils over.";
                case Step.Pick: return "Each tea likes its own strength: chamomile and mint are gentle, breakfast tea is bold.";
                case Step.Pour: return "Pour steadily and leave a little room at the top for milk.";
                case Step.Steep: return "The green band is this tea's sweet spot. Too soon is weak, too late is bitter.";
                case Step.Extras: return "Make it yours! Click again to take one back out. Or have it plain.";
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
                case Step.Fill:
                    if (Over(tap, p) || Over(kettle, p)) { held = true; SidAudio.Play("water", 0.35f, true); }
                    break;
                case Step.Boil:
                    if (Over(kettle, p)) KettleClick();
                    break;
                case Step.Pick:
                    for (int i = 0; i < tins.Length; i++) if (Over(tins[i], p)) { PickTea(i); break; }
                    break;
                case Step.Pour:
                    if (Over(kettle, p) || Over(mug, p)) { held = true; }
                    break;
                case Step.Steep:
                    if (Over(bag, p) || Over(mug, p)) LiftBag();
                    break;
                case Step.Extras:
                    if (Over(jug, p)) Toggle(ref milk, jug, "pour");
                    else if (Over(honey, p)) Toggle(ref withHoney, honey, "drop");
                    else if (Over(lemon, p)) Toggle(ref withLemon, lemon, "pop");
                    else if (Over(mug, p)) Serve();
                    break;
            }
        }

        void Up()
        {
            if (!held) return;
            held = false;
            if (step == Step.Fill) StopFill();
            else if (step == Step.Pour) StopPour();
        }

        static bool Over(Thing t, Vector2 p) => t != null && t.rt && t.rt.gameObject.activeInHierarchy && Mathf.Abs(p.x - t.pos.x) <= t.half.x && Mathf.Abs(p.y - t.pos.y) <= t.half.y;

        // ---- 1 fill
        void StopFill()
        {
            stream.gameObject.SetActive(false);
            if (water < FillLo) { SetHint(Hint(), true); if (water > 0.05f) toast.Show("Not quite enough yet.", ArcUI.Warn, 1.4f); return; }
            bool ok = water <= FillHi;
            if (ok) { good++; toast.Show("Just right!", ArcUI.Good, 1.4f); SidAudio.Play("chime_soft", 0.5f, true); }
            else toast.Show("A bit full, but it'll do.", ArcUI.Warn, 1.6f);
            Go(Step.Boil);
        }

        // ---- 2 boil
        void KettleClick()
        {
            if (step != Step.Boil) return;
            if (!onHob)
            {
                onHob = true; heat = 0; whistled = false;
                SidAudio.Play("place", 0.6f, true);
                SetHint(Hint(), true);
                return;
            }
            if (heat < BoilLo) { toast.Show("Not boiling yet: wait for the green.", SidUI.Sea, 1.6f); ArcFx.Shake(heatG.rt, 0.3f); return; }
            EndBoil(heat <= BoilHi);
        }

        void EndBoil(bool ok)
        {
            onHob = false;
            if (ok) { good++; toast.Show("Perfect boil!", ArcUI.Good, 1.4f); SidAudio.Play("chime_soft", 0.6f, true); }
            else { toast.Show("It boiled over a little! Take it off sooner next time.", ArcUI.Warn, 2.2f); SidAudio.Play("splash", 0.5f, true); ArcFx.Shake(heatG.rt, 0.4f); }
            Go(Step.Pick);
        }

        // ---- 3 pick
        void PickTea(int i)
        {
            if (step != Step.Pick) return;
            tea = Teas[i];
            SidAudio.Play("paper", 0.6f, true);
            ArcFx.Shake(tins[i].rt, 0.25f);
            bag.rt.gameObject.SetActive(true);
            var tagImg = bag.rt.Find("Tag")?.GetComponent<Image>(); if (tagImg) tagImg.color = tea.tin;
            ArcFx.Fly(bag.rt, new Vector2(tins[i].pos.x, -tins[i].pos.y), 0.45f);
            BuildTicket();
            Go(Step.Pour);
        }

        // ---- 4 pour
        void StopPour()
        {
            pouring = false;
            stream.gameObject.SetActive(false);
            if (cup < CupLo) { SetHint(Hint(), true); return; }
            FinishPour(cup <= CupHi);
        }

        void FinishPour(bool ok)
        {
            held = false; pouring = false; stream.gameObject.SetActive(false);
            if (ok) { good++; toast.Show("A lovely pour!", ArcUI.Good, 1.4f); SidAudio.Play("chime_soft", 0.5f, true); }
            else { toast.Show("Whoops, right to the brim!", ArcUI.Warn, 1.8f); SidAudio.Play("splash", 0.5f, true); }
            strength = 0;
            Go(Step.Steep);
        }

        // ---- 5 steep
        void LiftBag()
        {
            if (step != Step.Steep || tea == null) return;
            bool ok = strength >= tea.lo && strength <= tea.hi;
            if (ok) { good++; toast.Show("Steeped to perfection!", ArcUI.Good, 1.4f); SidAudio.Play("chime_soft", 0.6f, true); }
            else toast.Show(strength < tea.lo ? "A little weak, but still lovely." : "Quite strong! Just how some like it.", ArcUI.Warn, 2f);
            bag.rt.gameObject.SetActive(false);
            Tint_();
            Go(Step.Extras);
        }

        // ---- 6 extras
        void Toggle(ref bool flag, Thing t, string sfx)
        {
            if (step != Step.Extras) return;
            flag = !flag;
            SidAudio.Play(flag ? (sfx == "pour" ? "pour" : "pop") : "tick", 0.5f, true);
            t.badge.gameObject.SetActive(flag);
            ArcFx.Pop(t.rt, 0.25f);
            if (flag) Sparkle(MugAt + new Vector2(0, -90));
            lemonOnMug.gameObject.SetActive(withLemon);
            Tint_();
        }

        void Serve()
        {
            if (step != Step.Extras || !running) return;
            step = Step.Done;
            MarkRows();
            ArcUI.SetBar(meterFill, 1);
            enjoyBtn.gameObject.SetActive(false);
            HideHand();
            SidSave.State?.SetFlag("tea_learned");
            int stars = 1 + (good >= 2 ? 1 : 0) + (good >= 4 ? 1 : 0);
            string extras = string.Join(" and ", new[] { milk ? "milk" : null, withHoney ? "honey" : null, withLemon ? "lemon" : null }.Where(x => x != null));
            SidHouseSecurity.Run(SidHouseAction.Other, () =>
            {
                var s = SidSave.State; s?.Add("tea", 1);
                paid = SidHomeTasks.Claim(SidHomeTasks.Tea);
                RefreshCoins();
                if (paid > 0) SidAudio.Play("coin", 0.7f, true);
                string body = tea.name + (extras.Length > 0 ? " with " + extras : "") + ". It's in your bag: share it, or keep it for later."
                    + (paid > 0 ? "" : "\nToday's tea coins are already collected: come back tomorrow.");
                var card = ArcUI.Result(stage, "Tea time", stars == 3 ? "A perfect cup!" : stars == 2 ? "A lovely cup of tea" : "A cup of tea", stars, "teacup", body,
                    new[] { ("coin", "Coins", paid > 0 ? "+" + paid : "0"), ("star", "Done well", good + "/4") }, out modal,
                    ("Another cup", () => { Shutdown(); Open(); }, ArcUI.Look.Cream, "restart"),
                    ("Lovely!", Shutdown, ArcUI.Look.Sage, "check"));
                card.name = "Tea result";
                modalKind = "result";
                ArcUI.Confetti(stage);
            });
        }

        void Tint_()
        {
            Color c = tea == null ? Water : Color.Lerp(Water, tea.brew, Mathf.SmoothStep(0, 1, Mathf.Clamp01(strength / Mathf.Max(0.01f, tea.hi)) * 0.92f));
            if (step < Step.Steep && tea != null) c = Water;
            if (milk) c = Color.Lerp(c, Milk, 0.45f);
            if (withHoney) c = Color.Lerp(c, SidUI.Hex("#E7A92D"), 0.12f);
            if (withLemon) c = Color.Lerp(c, SidUI.Hex("#E9C85A"), 0.08f);
            liquid.color = c;
        }

        // ================================================================== every frame
        void Update()
        {
            if (!running) return;
            float dt = Mathf.Min(Time.unscaledDeltaTime, 0.1f);
            if (held && !Input.GetMouseButton(0) && !testHold) Up();
            Vector2 kettleTo = step == Step.Fill || step == Step.Boil && !onHob && heat <= 0 ? KettleHome : OnHob;
            float tilt = 0;
            switch (step)
            {
                case Step.Fill:
                    stream.gameObject.SetActive(held);
                    if (held)
                    {
                        water += dt * 0.3f;
                        float top = KettleHome.y - 34 - 40 * water;
                        ((RectTransform)stream.transform).CC(Spout.x, (Spout.y + top) / 2, 16, top - Spout.y);
                        if ((puffClock -= dt) <= 0) { puffClock = 0.45f; SidAudio.Play("water", 0.22f, true); }
                        if (water > 1) { water = 0.92f; held = false; StopFill(); }
                    }
                    Set(waterG, water);
                    waterG.band.color = ArcUI.A(ArcUI.Good, water >= FillLo && water <= FillHi ? 0.75f : 0.45f);
                    break;
                case Step.Boil:
                    if (onHob)
                    {
                        heat = Mathf.Min(1.02f, heat + dt / 5.5f);
                        if (heat >= BoilLo && !whistled) { whistled = true; SidAudio.Play("kettle", 0.7f, true); SetHint(Hint(), true); }
                        if ((puffClock -= dt) <= 0) { puffClock = Mathf.Lerp(0.6f, 0.08f, heat); Puff(Spout0() + new Vector2(-6, -10), 0.4f + heat); }
                        if (heat >= 1.02f) { EndBoil(false); break; }
                    }
                    Set(heatG, heat);
                    heatG.band.color = ArcUI.A(ArcUI.Good, heat >= BoilLo && heat <= BoilHi ? 0.8f + Mathf.Sin(Time.unscaledTime * 12) * 0.15f : 0.45f);
                    break;
                case Step.Pour:
                {
                    if (held) { kettleTo = MugAt + new Vector2(132, -206); tilt = 30; }
                    bool tipped = held && Vector2.Distance(kettlePos, kettleTo) < 24 && kettle.rt.localEulerAngles.z > 20;
                    if (tipped)
                    {
                        pouring = true;
                        cup += dt * 0.26f;
                        var sp = Spout0(); float surface = MugAt.y + 70 - 150 * Mathf.Clamp01(cup);
                        stream.gameObject.SetActive(true);
                        ((RectTransform)stream.transform).CC(sp.x, (sp.y + surface) / 2, 12, Mathf.Max(8, surface - sp.y));
                        stream.color = new Color(0.85f, 0.93f, 0.97f, 0.9f);
                        if ((puffClock -= dt) <= 0) { puffClock = 0.5f; SidAudio.Play("pour", 0.3f, true); }
                        if (cup > 1) { cup = 1; FinishPour(false); }
                    }
                    else if (pouring) { pouring = false; stream.gameObject.SetActive(false); }
                    Set(cupG, cup);
                    cupG.band.color = ArcUI.A(ArcUI.Good, cup >= CupLo && cup <= CupHi ? 0.75f : 0.45f);
                    break;
                }
                case Step.Steep:
                    strength = Mathf.Min(1, strength + dt / 8f);
                    Set(cupG, strength);
                    bool inBand = tea != null && strength >= tea.lo && strength <= tea.hi;
                    cupG.band.color = ArcUI.A(ArcUI.Good, inBand ? 0.8f + Mathf.Sin(Time.unscaledTime * 12) * 0.15f : 0.45f);
                    bag.rt.anchoredPosition = new Vector2(bag.pos.x, -bag.pos.y) + new Vector2(0, Mathf.Sin(Time.unscaledTime * 2.4f) * 6);
                    if ((puffClock -= dt) <= 0) { puffClock = 0.7f; Puff(MugAt + new Vector2(UnityEngine.Random.Range(-40f, 40f), -100), 0.6f); }
                    if (strength >= 1) { LiftBag(); break; }
                    break;
            }
            // the kettle on its way (to the tap, the hob, over the mug) and its tilt
            kettlePos = Vector2.Lerp(kettlePos, kettleTo, 1 - Mathf.Exp(-dt * 9));
            kettle.pos = kettlePos;
            kettle.rt.anchoredPosition = new Vector2(kettlePos.x, -kettlePos.y);
            kettle.rt.localRotation = Quaternion.Slerp(kettle.rt.localRotation, Quaternion.Euler(0, 0, tilt), 1 - Mathf.Exp(-dt * 10));
            if (step != Step.Fill && step != Step.Pour && stream.gameObject.activeSelf) stream.gameObject.SetActive(false);
            burner.color = new Color(1, 0.45f, 0.15f, onHob ? 0.35f + 0.5f * Mathf.Clamp01(heat) + Mathf.Sin(Time.unscaledTime * 8) * 0.05f : Mathf.MoveTowards(burner.color.a, 0, dt));
            liquid.fillAmount = cup > 0.01f ? Mathf.Lerp(0.18f, 0.86f, Mathf.Clamp01(cup)) : 0;
            if (step == Step.Steep) Tint_();
            for (int i = puffs.Count - 1; i >= 0; i--)
            {
                var p = puffs[i]; p.life -= dt;
                if (p.life <= 0 || !p.img) { if (p.img) Destroy(p.img.gameObject); puffs.RemoveAt(i); continue; }
                var rt = p.img.rectTransform; rt.anchoredPosition += p.v * dt; rt.localScale = Vector3.one * (1.6f - p.life) * p.size;
                p.img.color = new Color(1, 1, 1, Mathf.Clamp01(p.life) * 0.55f); puffs[i] = p;
            }
            Guide(dt);
        }

        /// <summary>The spout's tip (the kettle picture's spout points up-left; it turns with the kettle), stage coordinates.</summary>
        Vector2 Spout0()
        {
            float a = kettle.rt.localEulerAngles.z * Mathf.Deg2Rad;
            var o = new Vector2(-108, 51);       // from the kettle's centre, y up
            var r = new Vector2(o.x * Mathf.Cos(a) - o.y * Mathf.Sin(a), o.x * Mathf.Sin(a) + o.y * Mathf.Cos(a));
            return kettlePos + new Vector2(r.x, -r.y);
        }

        void Puff(Vector2 at, float k)
        {
            var img = ArcUI.Img(scene, ChoreArt.Blob(0.3f), new Color(1, 1, 1, 0.55f), 0, 0, 46, 46, false);
            img.raycastTarget = false;
            img.rectTransform.CC(at.x, at.y, 46, 46);
            puffs.Add((img, new Vector2(UnityEngine.Random.Range(-20f, 20f), 50 + 50 * k), 1.1f, Mathf.Clamp(k, 0.5f, 1.4f)));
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
                case Step.Fill: return tap;
                case Step.Boil: return !onHob || heat >= BoilLo ? kettle : null;
                case Step.Pick: return tins[0];
                case Step.Pour: return pouring ? null : kettle;
                case Step.Steep: return tea != null && strength >= tea.lo && strength <= tea.hi ? bag : null;
                case Step.Extras: return mug;
                default: return null;
            }
        }

        void Guide(float dt)
        {
            foreach (var t in new[] { tap, kettle, mug, bag, jug, honey, lemon }.Concat(tins)) if (t?.glow) SetA(t.glow, 0);
            if (modal || step == Step.Done) { HideHand(); return; }
            var need = Needed();
            if (step == Step.Pick) { foreach (var t in tins) Glow(t); }
            if (need == null || held) { HideHand(); return; }
            idle += dt;
            bool timing = step == Step.Boil && onHob || step == Step.Steep;
            bool glow = learning || timing || idle > 3, hand = learning ? idle > 0.8f : idle > 8;
            if (glow) Glow(need);
            if (hand) ShowHand(need, dt); else HideHand();
        }

        void Glow(Thing t)
        {
            if (t == null) return;
            var g = t.glow;
            if (!g) return;
            float pulse = 0.5f + Mathf.Sin(Time.unscaledTime * 5) * 0.5f;
            SetA(g, 0.35f + pulse * 0.45f);
            g.rectTransform.localScale = Vector3.one * (1 + pulse * 0.08f);
        }

        static void SetA(Image i, float a) { var c = i.color; c.a = a; i.color = c; }

        void ShowHand(Thing need, float dt)
        {
            handRt.gameObject.SetActive(true);
            handRt.SetAsLastSibling();
            handClock += dt;
            bool hold = step == Step.Fill || step == Step.Pour;
            float c = handClock % (hold ? 2.4f : 1.2f);
            float press = hold ? (c < 1.8f ? 1 : 0) : (c < 0.4f ? Mathf.Sin(c / 0.4f * Mathf.PI) : 0);
            float s = 1 - press * 0.12f;
            handRt.localScale = new Vector3(s, s, 1);
            var tip = need == tap ? new Vector2(520, 300) : need.pos + new Vector2(0, -10);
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
            if (step == Step.Done) { Shutdown(); return; }
            if (modalKind == "leave") return;
            CloseModal();
            var card = ArcUI.Dialog(stage, null, "Leave your tea?", "Your cup isn't ready yet. You can come back and make another any time.",
                out modal,
                ("Keep brewing", CloseModal, ArcUI.Look.Sage, null),
                ("Leave", Shutdown, ArcUI.Look.Coral, null));
            card.name = "Leave card";
            modalKind = "leave";
        }

        bool OnEscape()
        {
            if (!running) return false;
            if (modal && modalKind == "leave") { CloseModal(); return true; }
            if (step == Step.Done) { Shutdown(); return true; }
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
        bool testHold;
        internal int Paid => paid;
        internal int Good => good;
        internal bool ResultShown => modal && modalKind == "result";
        internal bool HandShown => handRt && handRt.gameObject.activeInHierarchy;
        internal bool GlowOn(string thing)
        {
            var t = new[] { tap, kettle, mug, bag, jug, honey, lemon }.Concat(tins).FirstOrDefault(x => x != null && x.name == thing);
            return t?.glow && t.glow.color.a > 0.2f;
        }

        /// <summary>Plays the current step as a careful player would.</summary>
        internal void TestStep()
        {
            switch (step)
            {
                case Step.Fill: water = (FillLo + FillHi) / 2; held = true; Up(); break;
                case Step.Boil: if (!onHob) KettleClick(); heat = (BoilLo + BoilHi) / 2; KettleClick(); break;
                case Step.Pick: PickTea(0); break;
                case Step.Pour: cup = (CupLo + CupHi) / 2; held = true; Up(); break;
                case Step.Steep: strength = (tea.lo + tea.hi) / 2; LiftBag(); break;
                case Step.Extras: Toggle(ref milk, jug, "pour"); Serve(); break;
            }
        }

        /// <summary>Holds the pointer down (as a press on the tap or the kettle) for the hold steps.</summary>
        internal void TestHold(bool on)
        {
            testHold = on;
            if (on) { held = true; idle = 0; } else Up();
        }
        internal float TestCup => cup;
        internal float TestWater => water;
    }
}
