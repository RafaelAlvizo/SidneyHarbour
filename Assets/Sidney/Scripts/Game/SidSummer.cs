using System.Collections;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.UIElements;
using Button = UnityEngine.UI.Button;
using Image = UnityEngine.UI.Image;

namespace SidneyHarbor.Game
{
    /// <summary>Summer, the Sidney BC News reporter who shows new players round (SidTutorial).  Her pictures
    /// (Resources/Harbour/summer_*.png, made by Tools/art_scripts/art/make_summer_portraits.py), her welcome screen (the
    /// first thing of the tour: Get started or Exit), her two notes before the town appears (the free-home window and the
    /// character screen), the one-line tips she gives at home later, and the confetti for a finished step.  Never mirror
    /// her pictures: the name on her jacket would read backwards.</summary>
    internal static class SidSummer
    {
        internal enum Pose { Wave, Present, Point, Thumbs, Notepad, Clap, Mic }
        internal const string Name = "Summer", Outlet = "Sidney BC News";
        static readonly string[] files = { "wave", "present", "point", "thumbs", "notepad", "clap", "mic" };
        static readonly Texture2D[] poses = new Texture2D[7];
        static Texture2D face; static Sprite faceSprite;

        internal static Texture2D Picture(Pose p) => poses[(int)p] ? poses[(int)p] : poses[(int)p] = Resources.Load<Texture2D>("Harbour/summer_" + files[(int)p]);
        internal static Texture2D Face => face ? face : face = Resources.Load<Texture2D>("Harbour/summer_face");
        internal static Sprite FaceSprite
        {
            get
            {
                if (faceSprite || !Face) return faceSprite;
                return faceSprite = Sprite.Create(Face, new Rect(0, 0, Face.width, Face.height), new Vector2(.5f, .5f), 100);
            }
        }

        /// <summary>Summer met the player before the town appeared (this run of the game): the tour starts at the front door.</summary>
        internal static bool Introduced;
        /// <summary>The tour follows this arrival, so Summer says hello on the screens that come before it.</summary>
        internal static bool Expected => ForceGreeting || SidTutorial.FromTitle || (SidSave.State != null && !SidAccount.Automated && !SidSave.State.Flag(SidTutorial.DoneFlag));
        /// <summary>Checks: greet whatever the save says.</summary>
        internal static bool ForceGreeting;
        static float lastTip = -999;
        /// <summary>The free-home window came before the character screen (this run of the game).</summary>
        static bool choseHome;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            Introduced = false; ForceGreeting = false; choseHome = false; lastTip = -999; faceSprite = null; face = null;
            welcome = null; WelcomeStart = WelcomeExit = null;
            for (int i = 0; i < poses.Length; i++) poses[i] = null;
        }

        // (the welcome screen has said hello: these two only say what to do on their own screen)
        internal const string HomeChoiceLine = "Before we set off, pick the cottage and the address you’d like to call home.";
        internal const string CreationFirstLine = "Let’s create an avatar that feels like you! Pick the character and features you like, then press Done when you’re ready.";
        internal const string CreationAgainLine = "Here’s your avatar. Keep it just as it is or try something new, then press Done when you’re ready.";
        internal const string CreationNextLine = "Lovely choice! Now let’s create an avatar that feels like you. Pick the character and features you like, then press Done when you’re ready.";

        static readonly Color Ink = SidUI.Hex("#2E4563");

        // ---------------------------------------------------------------- the welcome screen (uGUI)
        internal const string WelcomeTitle = "Welcome to Sidney Harbour!";
        internal static readonly string[] WelcomeLines =
        {
            "We’re so glad you’re here. I’m Summer, a news anchor at Sidney BC News, and I’ll show you around town.",
            "First, we’ll create an avatar that feels like you. Then we’ll visit your new home and find a spot for your first decoration.",
            "After that, we’ll ride along Beacon Avenue, visit the Bank and the Department Store, and take in the waterfront. We’ll finish back on Sidney Avenue. Ready? Let’s go!",
        };
        /// <summary>The welcome screen's palette, taken from the painting behind it: lavender for the title and Get started,
        /// a blush paper, a plum line and plum ink.</summary>
        internal static readonly Color Lavender = SidUI.Hex("#9079DC");
        static readonly Color WelcomePaper = SidUI.Hex("#FFF8FB"), WelcomeLine = SidUI.Hex("#4F4480"), WelcomeInk = SidUI.Hex("#3E3760");
        static GameObject welcome;
        internal static bool WelcomeOpen => welcome;
        /// <summary>The welcome screen's two buttons (the checks press them).</summary>
        internal static Button WelcomeStart { get; private set; }
        internal static Button WelcomeExit { get; private set; }

        /// <summary>Summer's welcome, before the tour and the character screen: the title screen's painting over the whole
        /// screen, Summer with her microphone and her three paragraphs in big letters.  Get started runs
        /// <paramref name="start"/>, Exit runs <paramref name="exit"/>; either one puts the screen away first.</summary>
        internal static void Welcome(System.Action start, System.Action exit)
        {
            if (welcome || !SidUI.RootRT) return;
            var root = SidUI.New("Summer’s welcome", SidUI.RootRT); root.Fill(); root.SetAsLastSibling();
            welcome = root.gameObject; choseHome = false;
            if (SidTitleScreen.Current) SidTitleScreen.Current.Cover(true);
            var group = root.gameObject.AddComponent<CanvasGroup>();
            var sky = root.gameObject.AddComponent<Image>(); sky.color = SidDesign.Background3;       // (it takes every click meant for what is underneath)
            var art = Resources.Load<Texture2D>(SidTitleScreen.BackgroundArt);
            if (art)
            {
                var painting = SidUI.New("Harbour painting", root).gameObject.AddComponent<RawImage>();
                painting.texture = art; painting.raycastTarget = false;
                painting.rectTransform.At(Vector2.one * .5f, Vector2.zero, new Vector2(art.width, art.height));
                var cover = painting.gameObject.AddComponent<AspectRatioFitter>();
                cover.aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent; cover.aspectRatio = (float)art.width / art.height;
            }

            // one sheet for the 1920 x 1080 frame: it shrinks as a whole in a smaller window
            var sheet = SidUI.New("Sheet", root).At(Vector2.one * .5f, Vector2.zero, new Vector2(1760, 940));
            var fit = sheet.gameObject.AddComponent<SidScreenFit>(); fit.designSize = sheet.sizeDelta; fit.margin = 60; fit.Refresh();
            var portrait = SidUI.New("Summer", sheet).gameObject.AddComponent<RawImage>();
            portrait.texture = Picture(Pose.Mic); portrait.raycastTarget = false;
            portrait.rectTransform.At(Vector2.zero, new Vector2(0, -30), new Vector2(600, 900));

            // (the painting's own sunset colours: a blush paper, a plum line, lavender for the title and the way in)
            const float width = 1120, pad = 52, startWidth = 340, buttonHeight = 82;
            var card = SidDesign.Panel(sheet, "Summer’s welcome words", WelcomePaper);
            card.GetComponent<Image>().color = WelcomeLine;
            var tail = SidUI.Icon(card, SidDesign.BubbleTail, WelcomeLine, 30);
            tail.raycastTarget = false; tail.preserveAspect = false;
            tail.rectTransform.At(new Vector2(0, .5f), new Vector2(-17, 70), new Vector2(32, 19));
            tail.rectTransform.pivot = new Vector2(.5f, .5f);
            tail.rectTransform.localRotation = Quaternion.Euler(0, 0, -90);          // (the sprite points down: turned, it points at her)
            float y = pad;
            void Line(Text text, float gap)
            {
                float height = SidUI.TextHeight(text, width - pad * 2);
                text.rectTransform.Place(new Vector2(0, 1), Vector2.one, new Vector2(pad, -y - height), new Vector2(-pad, -y));
                y += height + gap;
            }
            Line(SidDesign.Label(card, WelcomeTitle, SidDesign.Type.H1, Lavender, TextAnchor.UpperLeft, "Welcome"), 20);
            foreach (string line in WelcomeLines)
            {
                var words = SidUI.Label(card, line, 34, SidDesign.SecondarySemiBold, WelcomeInk, TextAnchor.UpperLeft, "Summer’s words");
                words.lineSpacing = 1.14f;
                Line(words, 24);
            }
            y += 12;
            // the way in, on the right; the way out is only a word, lit softly, in the bottom-left corner
            WelcomeStart = SidDesign.Button(card, "Get started", () => { Introduced = true; CloseWelcome(start); },
                SidDesign.ButtonKind.Primary, startWidth, height: buttonHeight, type: SidDesign.Type.H3);
            ((RectTransform)WelcomeStart.transform).At(Vector2.one, new Vector2(-pad, -y), new Vector2(startWidth, buttonHeight));
            var look = WelcomeStart.GetComponent<SidDesignButton>();
            look.fillTint = Lavender; look.strokeTint = WelcomeLine; look.Refresh(true);
            var leave = SidUI.Label(card, "Exit", 26, SidDesign.SecondaryBold, Lavender, TextAnchor.MiddleLeft, "Exit");
            leave.rectTransform.At(new Vector2(0, 1), new Vector2(pad, -y - (buttonHeight - 48) / 2), new Vector2(110, 48));
            leave.raycastTarget = true;
            var glow = leave.gameObject.AddComponent<Outline>(); glow.effectColor = new Color(Lavender.r, Lavender.g, Lavender.b, .3f); glow.effectDistance = new Vector2(2, -2);
            WelcomeExit = leave.gameObject.AddComponent<Button>(); WelcomeExit.targetGraphic = leave;
            WelcomeExit.transition = Selectable.Transition.None; WelcomeExit.navigation = new Navigation { mode = Navigation.Mode.None };
            WelcomeExit.onClick.AddListener(() => { SidAudio.Click(); CloseWelcome(exit); });
            var lit = leave.gameObject.AddComponent<SidSummerGlow>(); lit.text = leave; lit.glow = glow; lit.colour = Lavender; lit.bright = WelcomeLine;
            y += buttonHeight + pad;
            card.At(new Vector2(1, .5f), Vector2.zero, new Vector2(width, y));

            group.alpha = SidSave.Settings != null && SidSave.Settings.reduceMotion ? 1 : 0;
            var screen = root.gameObject.AddComponent<SidSummerWelcome>();
            screen.group = group; screen.portrait = portrait.rectTransform;
            SidAudio.Play("pop", .3f, true);
        }

        static void CloseWelcome(System.Action then)
        {
            if (!welcome) return;
            welcome.SetActive(false); Object.Destroy(welcome);
            welcome = null; WelcomeStart = WelcomeExit = null;
            if (SidTitleScreen.Current) SidTitleScreen.Current.Cover(false);
            then?.Invoke();
        }

        // ---------------------------------------------------------------- the free-home window (uGUI)
        /// <summary>Summer beside the "Choose your free home" window.  She belongs to the window and goes with it.</summary>
        internal static void GreetHomeChoice(GameObject window)
        {
            if (!window || !Expected || !Picture(Pose.Wave)) return;
            Introduced = true; choseHome = true;
            var root = SidUI.New("Summer says hello", window.transform);
            root.Fill();
            var holder = SidUI.New("Summer", root).At(Vector2.zero, new Vector2(18, 0), new Vector2(470, 760));
            holder.pivot = Vector2.zero;
            // The window is 920 wide in the middle: she stands in what is left of the screen beside it.
            float room = (((RectTransform)window.transform).rect.width - 920) * .5f - 28;
            holder.localScale = Vector3.one * Mathf.Clamp(room / 470f, .55f, 1f);
            var picture = SidUI.New("Portrait", holder).gameObject.AddComponent<RawImage>();
            picture.texture = Picture(Pose.Wave); picture.raycastTarget = false;
            picture.rectTransform.At(Vector2.zero, new Vector2(20, -150), new Vector2(360, 540));
            var bubble = Bubble(holder, HomeChoiceLine, 440);
            bubble.anchorMin = bubble.anchorMax = Vector2.zero; bubble.pivot = Vector2.zero;
            bubble.anchoredPosition = new Vector2(14, 404);
            holder.gameObject.AddComponent<SidSummerBob>().picture = picture.rectTransform;
        }

        /// <summary>A cream speech bubble with her name over a few lines of text, as tall as the text needs.</summary>
        internal static RectTransform Bubble(Transform parent, string line, float width)
        {
            var bubble = SidDesign.Panel(parent, "Summer’s words");
            var name = SidDesign.Label(bubble, Name, SidDesign.Type.H3, SidDesign.Primary);
            name.rectTransform.Place(new Vector2(0, 1), Vector2.one, new Vector2(26, -58), new Vector2(-20, -12));
            var outlet = SidDesign.Label(bubble, Outlet, SidDesign.Type.LargeBodyBold, SidDesign.FontSoft, TextAnchor.MiddleRight);
            outlet.rectTransform.Place(new Vector2(0, 1), Vector2.one, new Vector2(26, -56), new Vector2(-24, -14));
            var words = SidUI.Label(bubble, line, 28, SidDesign.SecondarySemiBold, Ink, TextAnchor.UpperLeft);
            words.lineSpacing = 1.12f;
            float height = SidUI.TextHeight(words, width - 52) + 8;
            words.rectTransform.Place(Vector2.zero, Vector2.one, new Vector2(26, 20), new Vector2(-26, -64));
            bubble.sizeDelta = new Vector2(width, height + 64 + 24);
            var tail = SidUI.Icon(bubble, SidDesign.BubbleTail, SidDesign.Strokes, 30);
            tail.raycastTarget = false; tail.preserveAspect = false;
            tail.rectTransform.At(Vector2.zero, new Vector2(96, -17), new Vector2(32, 19));      // (the sprite points down, at her)
            return bubble;
        }

        // ---------------------------------------------------------------- the character screen (UI Toolkit)
        /// <summary>Summer on the Create Your Avatar screen: she stands in the corner of the dressing room, left of the
        /// character, with her welcome over her head.  Got it puts the words away; she stays.</summary>
        internal static void GreetCreation(VisualElement root)
        {
            if (root == null || !Expected || !Picture(Pose.Wave) || root.Q("summer-guide") != null) return;
            bool met = Introduced;
            // (a player who already has a character is taking the tour again: their look is theirs to keep)
            bool again = SidSave.State != null && SidAppearance.Created(SidSave.State.look);
            string line = choseHome ? CreationNextLine : again ? CreationAgainLine : CreationFirstLine;
            Introduced = true; choseHome = false;
            var guide = new VisualElement { name = "summer-guide", pickingMode = PickingMode.Ignore };
            guide.style.position = Position.Absolute; guide.style.left = 0; guide.style.bottom = 0; guide.style.width = 460; guide.style.top = 0;

            var picture = new VisualElement { name = "summer-picture", pickingMode = PickingMode.Ignore };
            picture.style.position = Position.Absolute; picture.style.left = 6; picture.style.bottom = -6;
            picture.style.width = 292; picture.style.height = 438;
            picture.style.backgroundImage = new StyleBackground(Picture(met ? Pose.Present : Pose.Wave));
            guide.Add(picture);

            var lip = new VisualElement { name = "summer-bubble" };
            lip.style.position = Position.Absolute; lip.style.left = 24; lip.style.bottom = 452; lip.style.width = 410;
            Round(lip, 24); lip.style.backgroundColor = SidDesign.Strokes;
            lip.style.paddingBottom = 7; lip.style.paddingLeft = 2; lip.style.paddingRight = 2; lip.style.paddingTop = 2;
            var paper = new VisualElement();
            Round(paper, 22); paper.style.backgroundColor = SidDesign.Background1;
            paper.style.paddingLeft = 22; paper.style.paddingRight = 22; paper.style.paddingTop = 14; paper.style.paddingBottom = 16;
            lip.Add(paper);

            var name = new Label(Name) { pickingMode = PickingMode.Ignore };
            name.style.unityFontDefinition = FontDefinition.FromFont(SidDesign.PrimarySemiBold);
            name.style.fontSize = 28; name.style.color = SidDesign.Primary; name.style.marginBottom = 4; Bare(name);
            paper.Add(name);
            var words = new Label(line) { name = "summer-words", pickingMode = PickingMode.Ignore };
            words.style.unityFontDefinition = FontDefinition.FromFont(SidDesign.SecondarySemiBold);
            words.style.fontSize = 24; words.style.color = Ink; words.style.whiteSpace = WhiteSpace.Normal; Bare(words);
            paper.Add(words);

            var ok = new UnityEngine.UIElements.Button { text = "Got it!", name = "summer-ok", focusable = false };
            ok.style.unityFontDefinition = FontDefinition.FromFont(SidDesign.SecondaryBold);
            ok.style.fontSize = 22; ok.style.color = Color.white; ok.style.backgroundColor = SidDesign.Primary;
            ok.style.alignSelf = Align.FlexEnd; ok.style.marginTop = 12; ok.style.marginBottom = 0; ok.style.marginLeft = 0; ok.style.marginRight = 0;
            ok.style.paddingLeft = 22; ok.style.paddingRight = 22; ok.style.paddingTop = 8; ok.style.paddingBottom = 8;
            ok.style.borderBottomWidth = 4; ok.style.borderTopWidth = 2; ok.style.borderLeftWidth = 2; ok.style.borderRightWidth = 2;
            ok.style.borderBottomColor = ok.style.borderTopColor = ok.style.borderLeftColor = ok.style.borderRightColor = SidDesign.Strokes;
            Round(ok, 14);
            ok.clicked += () => { SidAudio.Click(); lip.style.display = DisplayStyle.None; };
            paper.Add(ok);
            guide.Add(lip);
            root.Add(guide);
        }

        static void Round(VisualElement e, float r)
        {
            e.style.borderTopLeftRadius = e.style.borderTopRightRadius = e.style.borderBottomLeftRadius = e.style.borderBottomRightRadius = r;
        }
        static void Bare(VisualElement e)
        {
            e.style.marginLeft = e.style.marginRight = e.style.marginTop = 0;
            e.style.paddingLeft = e.style.paddingRight = e.style.paddingTop = e.style.paddingBottom = 0;
        }

        // ---------------------------------------------------------------- tips after the tour
        /// <summary>One line from Summer the first time the player meets a feature of their home (once a save, and
        /// never during the tour): a small card at the top of the screen that leaves by itself.</summary>
        internal static bool Tip(string id, string line)
        {
            var s = SidSave.State;
            if (s == null || SidAccount.Automated || SidTutorial.Busy || SidSlideTour.Busy || !SidUI.RootRT || s.Flag("summer_tip_" + id)) return false;
            s.SetFlag("summer_tip_" + id);
            var card = Chip(SidUI.RootRT, out var text, out _);
            text.text = line;
            FitChip(card, text, 1000);
            card.anchoredPosition = new Vector2(0, -108);          // under the game's own messages
            card.gameObject.AddComponent<SidSummerBob>().life = Mathf.Clamp(3.5f + line.Length * .05f, 5, 9);
            SidAudio.Play("chime_soft", .35f, true);
            return true;
        }

        /// <summary>Coming into your own home once the tour is behind you: one tip a visit (the chore board, the bed, then
        /// the garden behind a bigger house).</summary>
        internal static void HomeTips(SidHomeContext home)
        {
            var mine = SidHousing.I ? SidHousing.I.Mine : null;
            if (home == null || mine?.ctx != home || SidSave.State == null || !SidSave.State.Flag(SidTutorial.DoneFlag)) return;
            if (Time.unscaledTime - lastTip < 60) return;
            lastTip = Time.unscaledTime;
            if (Tip("chores", "The cork board on the wall is your chore board. A few small jobs show up on it each day.")) return;
            if (Tip("bed", "You can use your bed to rest when you’re ready to turn in.")) return;
            if (mine.backDoor) Tip("garden", "Head out the back door to find your garden. Place a planter there when you’re ready to grow something.");
        }

        /// <summary>The small card with her face: used for the tour's current task and for her tips.</summary>
        internal static RectTransform Chip(Transform parent, out Text text, out Image paper)
        {
            var card = SidUI.Panel(parent, SidDesign.Strokes, SidUI.Pill, "Summer’s note", true);
            var rt = card.rectTransform;
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(.5f, 1);
            paper = SidUI.Panel(rt, SidDesign.Background1, SidUI.Pill, "Paper");
            paper.rectTransform.Place(Vector2.zero, Vector2.one, new Vector2(2, 5), new Vector2(-2, -2));
            var ring = SidUI.Panel(rt, SidDesign.Tertiary, SidUI.Circle, "Summer");
            ring.raycastTarget = false;
            ring.rectTransform.At(new Vector2(0, .5f), new Vector2(10, 1), new Vector2(64, 64));
            ring.rectTransform.pivot = new Vector2(0, .5f);
            var mask = SidUI.Panel(ring.transform, Color.white, SidUI.Circle, "Face");
            mask.rectTransform.Fill(3); mask.raycastTarget = false;
            mask.gameObject.AddComponent<Mask>().showMaskGraphic = true;
            var head = SidUI.Icon(mask.transform, FaceSprite, Color.white, 58);
            head.rectTransform.Fill(); head.preserveAspect = false; head.raycastTarget = false;
            text = SidUI.Label(rt, "", 26, SidDesign.SecondaryBold, Ink, TextAnchor.MiddleLeft);
            text.raycastTarget = false; text.lineSpacing = 1.05f;
            text.rectTransform.Place(Vector2.zero, Vector2.one, new Vector2(ChipLeft, 5), new Vector2(-ChipRight, -2));
            return rt;
        }

        /// <summary>The card's words start after her face and stop before its round end.</summary>
        const float ChipLeft = 88, ChipRight = 32;

        /// <summary>One line when it fits in <paramref name="max"/>, two lines otherwise.</summary>
        internal static void FitChip(RectTransform chip, Text text, float max)
        {
            float one = text.preferredWidth + ChipLeft + ChipRight + 4;
            if (one <= max) { chip.sizeDelta = new Vector2(Mathf.Max(300, one), 80); return; }
            chip.sizeDelta = new Vector2(max, Mathf.Min(150, SidUI.TextHeight(text, max - ChipLeft - ChipRight) + 36));
        }

        // ---------------------------------------------------------------- confetti
        static readonly Color[] paperColours = { SidUI.Hex("#2A75D4"), SidUI.Hex("#4DBC9D"), SidUI.Hex("#EFAC4F"), SidUI.Hex("#F26D6D"), SidUI.Hex("#FFD868"), SidUI.Hex("#9B7BE0") };

        /// <summary>A burst of paper from a spot on the screen (canvas space of the uGUI root).  Skipped with Reduce motion.</summary>
        internal static void Confetti(Vector2 from, int pieces = 22)
        {
            if (!SidUI.RootRT || (SidSave.Settings != null && SidSave.Settings.reduceMotion)) return;
            var layer = SidUI.New("Confetti", SidUI.RootRT); layer.Fill();
            var burst = layer.gameObject.AddComponent<SidSummerBob>();
            burst.life = 1.7f; burst.confetti = true;
            for (int i = 0; i < pieces; i++)
            {
                var bit = SidUI.Panel(layer, paperColours[i % paperColours.Length], i % 3 == 0 ? SidUI.Circle : null, "Paper");
                bit.raycastTarget = false;
                bit.rectTransform.At(Vector2.one * .5f, from, i % 3 == 0 ? new Vector2(11, 11) : new Vector2(9, 16));
                float angle = Random.Range(25f, 155f) * Mathf.Deg2Rad;
                burst.Add(bit.rectTransform, new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * Random.Range(420f, 900f), Random.Range(-540f, 540f));
            }
        }
    }

    /// <summary>The welcome screen while it is up: it eases in, Summer breathes, and it stays over anything drawn after it.</summary>
    internal sealed class SidSummerWelcome : MonoBehaviour
    {
        internal CanvasGroup group;
        internal RectTransform portrait;
        float age; Vector2 rest; bool hasRest;

        void Update()
        {
            age += Time.unscaledDeltaTime;
            bool calm = SidSave.Settings != null && SidSave.Settings.reduceMotion;
            if (group) group.alpha = calm ? 1 : Mathf.Clamp01(age / .3f);
            if (portrait)
            {
                if (!hasRest) { rest = portrait.anchoredPosition; hasRest = true; }
                portrait.anchoredPosition = rest + Vector2.up * (calm ? 0 : 5 * Mathf.Sin(age * 2.2f));
            }
            if (transform.GetSiblingIndex() != transform.parent.childCount - 1) transform.SetAsLastSibling();
        }
    }

    /// <summary>A word that is a way out and not a button (Exit on the welcome screen): it glows softly, and lights up
    /// under the pointer.</summary>
    internal sealed class SidSummerGlow : MonoBehaviour, UnityEngine.EventSystems.IPointerEnterHandler, UnityEngine.EventSystems.IPointerExitHandler
    {
        internal Text text; internal Outline glow; internal Color colour, bright;
        bool over; float lit;
        public void OnPointerEnter(UnityEngine.EventSystems.PointerEventData e) { over = true; SidAudio.Hover(); }
        public void OnPointerExit(UnityEngine.EventSystems.PointerEventData e) { over = false; }
        void OnDisable() { over = false; }
        void Update()
        {
            bool calm = SidSave.Settings != null && SidSave.Settings.reduceMotion;
            lit = Mathf.MoveTowards(lit, over ? 1 : 0, Time.unscaledDeltaTime / .12f);
            float breath = calm ? .5f : .5f + .5f * Mathf.Sin(Time.unscaledTime * 2.4f);
            if (text) text.color = Color.Lerp(colour, bright, lit);
            if (glow) glow.effectColor = new Color(colour.r, colour.g, colour.b, Mathf.Lerp(.16f + .2f * breath, .6f, lit));
        }
    }

    /// <summary>The small motion of Summer's pictures and cards: a slow breath for a portrait, a timed card that fades
    /// away, the fall of confetti.</summary>
    internal sealed class SidSummerBob : MonoBehaviour
    {
        internal RectTransform picture;
        internal float life = -1;
        internal bool confetti;
        readonly System.Collections.Generic.List<(RectTransform rt, Vector2 v, float spin)> bits = new System.Collections.Generic.List<(RectTransform, Vector2, float)>();
        CanvasGroup group; float age; Vector2 rest; bool hasRest;

        internal void Add(RectTransform rt, Vector2 velocity, float spin) => bits.Add((rt, velocity, spin));

        void Update()
        {
            float dt = Time.unscaledDeltaTime; age += dt;
            bool calm = SidSave.Settings != null && SidSave.Settings.reduceMotion;
            if (picture)
            {
                if (!hasRest) { rest = picture.anchoredPosition; hasRest = true; }
                picture.anchoredPosition = rest + Vector2.up * (calm ? 0 : 4 * Mathf.Sin(age * 2.2f));
            }
            if (confetti)
                for (int i = 0; i < bits.Count; i++)
                {
                    var (rt, v, spin) = bits[i];
                    if (!rt) continue;
                    v += Vector2.down * 1500 * dt; v.x *= 1 - .9f * dt;
                    rt.anchoredPosition += v * dt;
                    rt.Rotate(0, 0, spin * dt);
                    bits[i] = (rt, v, spin);
                }
            if (life < 0) return;
            if (!group) group = gameObject.GetComponent<CanvasGroup>() ?? gameObject.AddComponent<CanvasGroup>();
            group.blocksRaycasts = false;
            float fade = confetti ? .5f : .35f;
            group.alpha = Mathf.Clamp01(Mathf.Min(confetti ? 1 : age / .2f, (life - age) / fade));
            if (age >= life) Destroy(gameObject);
        }
    }
}
