using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using UnityEngine.UIElements;
using UButton = UnityEngine.UI.Button;
using UImage = UnityEngine.UI.Image;

namespace SidneyHarbor.Game
{
    /// <summary>Summer and her dialogue box for the tutorial slides (SidSlideTour, Docs/SH-077.md): one low cream card with
    /// Summer from the waist up set into its left edge (cut off by the card's own rounded corner, her head over its top),
    /// her name on a green tab, two or three lines of what she says, and Skip Tutorial, Previous and Continue under them.
    /// No title and no "n of 20".  A slide can have more than one line of dialogue: Continue and Previous go through them.
    /// Its own canvas sits over every game screen (the Map is 21) with a clear sheet under the card that takes every
    /// click, so only the three buttons answer.</summary>
    public sealed partial class SidSlideTour
    {
        // the design's colours (Sidney Harbour variables): Surface/Page, Secondary/600, Text/Heading
        internal static readonly Color CardFill = SidUI.Hex("#FEF7EE");
        static readonly Color TabFill = SidUI.Hex("#3E967E"), WordsInk = SidUI.Hex("#1B283A");
        const int SortOrder = 60;
        /// <summary>The most lines one dialogue may take.</summary>
        internal const int MaxLines = 3;
        // (low, so the slide's place stays in view over it)
        const float CardWidth = 912, Pad = 32, Edge = 24, ButtonGap = 12, ButtonHigh = 50,
            SkipWide = 172, PreviousWide = 158, NextWide = 188, WordsTop = 42,
            // Summer: her picture is 1024 x 1536; what shows is its top half, from her hair to just under her jacket's button
            BustCrop = .5f, BustScale = .37f, BustLeft = 46, WordsLeft = 312,
            // beside the Phone there is less room: a narrower card and a smaller Summer
            NarrowWidth = 640, NarrowBust = .29f, NarrowLeft = 40, NarrowWords = 236,
            WelcomeScale = 1.1f,
            // SH-085: a slide's whole message in one box: wider, and as tall as its words (Summer is shown further down
            // her picture, so her head still stands over the top); PlainHigh is the three-line card's height
            WholeWidth = 1040, PlainHigh = 222, ParagraphGap = 9,
            // the Town view pin drawn beside her words: its tile, and the room it takes from the words
            SampleTile = 92, SampleWide = SampleTile + 20;
        /// <summary>The ring and the name tag that point something out (SH-085): the design's Primary/500.</summary>
        static readonly Color MarkBlue = SidUI.Hex("#186DD9");

        GameObject canvasGo;
        RectTransform card, row;
        CanvasGroup cardFade;
        RawImage summer;
        RectTransform bust, tabRt, sample, mark, markTag;
        UImage markRing, markPulse;
        Text markText;
        Canvas tourCanvas;
        Text words;
        UButton skip, previous, next;
        Text nextLabel;
        GameObject lastSelected;
        float shownAt, cardScale = 1;
        bool waiting;
        Pop? corner;             // (the corner a slide with something to keep clear settled on)
        static Sprite backArrow;

        // ---------------------------------------------------------------- building
        void Build()
        {
            Teardown();
            canvasGo = new GameObject("Tutorial pop-up", typeof(RectTransform));
            var canvas = tourCanvas = canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay; canvas.sortingOrder = SortOrder;
            var scaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize; scaler.referenceResolution = new Vector2(1920, 1080); scaler.matchWidthOrHeight = .5f;
            canvasGo.AddComponent<GraphicRaycaster>();
            var rootRt = (RectTransform)canvasGo.transform;

            // the sheet that keeps the town and the game's screens from being clicked
            var sheet = SidUI.New("Click shield", rootRt).Fill();
            var shield = sheet.gameObject.AddComponent<UImage>();
            shield.color = new Color(0, 0, 0, 0); shield.raycastTarget = true;

            // what Summer points out on a slide (the Bank's pin, the Phone button): a ring round it and its name, under her card
            mark = SidUI.New("Marker", rootRt);
            mark.anchorMin = mark.anchorMax = Vector2.zero; mark.pivot = Vector2.one * .5f; mark.sizeDelta = Vector2.zero;
            markPulse = SidUI.Icon(mark, ChoreArt.Ring(.1f), MarkBlue, 10); markPulse.name = "Pulse"; markPulse.raycastTarget = false;
            markRing = SidUI.Icon(mark, ChoreArt.Ring(.16f), MarkBlue, 10); markRing.name = "Ring"; markRing.raycastTarget = false;
            var tagEdge = SidUI.Panel(mark, MarkBlue, SidUI.Pill, "Name");
            tagEdge.raycastTarget = false; markTag = tagEdge.rectTransform;
            markTag.anchorMin = markTag.anchorMax = Vector2.one * .5f;
            var tagFace = SidUI.Panel(markTag, Color.white, SidUI.Pill, "Face");
            tagFace.rectTransform.Fill(3); tagFace.raycastTarget = false;
            markText = SidUI.Label(tagFace.transform, "", 22, SidDesign.SecondaryBold, WordsInk, TextAnchor.MiddleCenter, "Name");
            markText.rectTransform.Fill(); markText.raycastTarget = false; markText.horizontalOverflow = HorizontalWrapMode.Overflow;
            mark.gameObject.SetActive(false);

            // the card, its shadow behind it (SidUI.Panel's own shadow is drawn over the face and greys it)
            card = SidUI.New("Pop-up", rootRt);
            cardFade = card.gameObject.AddComponent<CanvasGroup>();
            var shade = SidUI.New("Shadow", card); shade.Place(Vector2.zero, Vector2.one, new Vector2(-26, -34), new Vector2(26, 18));
            var soft = shade.gameObject.AddComponent<UImage>(); soft.sprite = SidUI.Soft; soft.type = UImage.Type.Sliced; soft.color = new Color(0, 0, 0, .3f); soft.raycastTarget = false;
            var face = SidUI.Panel(card, CardFill, SidUI.RoundLg, "Card");
            ((RectTransform)face.transform).Fill();
            face.raycastTarget = true;

            // Summer from the waist up, standing in the card: a window with the card's own rounded corner at the lower left
            // (taller than she is and wider than her picture, so its other corners cut nothing).  Never mirrored: the name
            // on her jacket would read backwards
            bust = SidUI.New("Summer window", card);
            bust.anchorMin = bust.anchorMax = bust.pivot = Vector2.zero; bust.anchoredPosition = Vector2.zero;
            var hole = bust.gameObject.AddComponent<UImage>(); hole.sprite = SidUI.RoundLg; hole.type = UImage.Type.Sliced; hole.raycastTarget = false;
            bust.gameObject.AddComponent<Mask>().showMaskGraphic = false;
            var s = SidUI.New("Summer", bust);
            s.anchorMin = s.anchorMax = s.pivot = Vector2.zero;
            summer = s.gameObject.AddComponent<RawImage>();
            summer.raycastTarget = false; summer.uvRect = new Rect(0, 1 - BustCrop, 1, BustCrop);

            var tab = SidUI.Panel(card, TabFill, SidUI.Round, "Name tab");
            tabRt = tab.rectTransform;
            tabRt.anchorMin = tabRt.anchorMax = new Vector2(0, 1); tabRt.pivot = new Vector2(0, 0);
            tabRt.sizeDelta = new Vector2(126, 42);
            var tabText = SidDesign.Label(tab.transform, SidSummer.Name, SidDesign.Type.GeneralBold, Color.white, TextAnchor.MiddleCenter, "Name");
            tabText.rectTransform.Fill(); tabText.lineSpacing = 1; tabText.fontSize = 22; tabText.resizeTextMaxSize = 22;

            words = SidUI.Label(card, "", 23, SidDesign.PrimaryMedium, WordsInk, TextAnchor.UpperLeft, "Words");
            words.lineSpacing = 1.1f;
            var wr = words.rectTransform; wr.anchorMin = wr.anchorMax = wr.pivot = new Vector2(0, 1);

            // a Town view pin, as it is drawn over the town, on a tile at the right of her words (the slide about the pins)
            sample = SidUI.New("Pin example", card);
            sample.anchorMin = sample.anchorMax = sample.pivot = Vector2.one;
            sample.anchoredPosition = new Vector2(-Pad, -(WordsTop + 4)); sample.sizeDelta = Vector2.one * SampleTile;
            var tile = SidUI.Panel(sample, SidUI.Hex("#E8F1FC"), SidUI.Round, "Tile");
            tile.rectTransform.Fill(); tile.raycastTarget = false;
            var pinArt = SidMapMarkers.Badge(tile.transform, SidMapMarkers.Cat.Shop, null, 64);
            pinArt.name = "Pin"; pinArt.At(Vector2.one * .5f, Vector2.zero, Vector2.one * 64);
            foreach (var g in pinArt.GetComponentsInChildren<Graphic>()) g.raycastTarget = false;
            sample.gameObject.SetActive(false);

            // Skip Tutorial, Previous and Continue, left to right under her words
            row = SidUI.New("Buttons", card);
            row.anchorMin = row.anchorMax = row.pivot = new Vector2(0, 0);
            row.sizeDelta = new Vector2(SkipWide + PreviousWide + NextWide + ButtonGap * 2, ButtonHigh);
            skip = SidDesign.Button(row, "Skip Tutorial", Skip, SidDesign.ButtonKind.Secondary, SkipWide, null, false, "Skip Tutorial", ButtonHigh, SidDesign.Type.LargeBodyBold);
            Size(skip, 18);
            previous = SidDesign.Button(row, "Previous", Previous, SidDesign.ButtonKind.Secondary, PreviousWide, BackArrow, false, "Previous", ButtonHigh, SidDesign.Type.LargeBodyBold);
            Size(previous, 18);
            next = SidDesign.Button(row, "Continue", Next, SidDesign.ButtonKind.Primary, NextWide, null, false, "Continue", ButtonHigh, SidDesign.Type.LargeBodyBold);
            nextLabel = Size(next, 18);
        }

        /// <summary>The guide's buttons are Body Bold; on a slide over the live town they read better a little larger.</summary>
        static Text Size(UButton b, int size)
        {
            var t = b.GetComponentInChildren<Text>(true);
            if (t) { t.fontSize = size; t.resizeTextMaxSize = size; }
            return t;
        }

        void Teardown()
        {
            if (canvasGo) Destroy(canvasGo);
            canvasGo = null;
            var es = EventSystem.current;
            if (es && lastSelected && es.currentSelectedGameObject == lastSelected) es.SetSelectedGameObject(null);
            lastSelected = null;
        }

        // ---------------------------------------------------------------- for the audit (SidSlideTourAudit)
        internal static UButton SkipButton => I ? I.skip : null;
        internal static UButton PreviousButton => I ? I.previous : null;
        internal static UButton NextButton => I ? I.next : null;
        internal static string NextText => I && I.nextLabel ? I.nextLabel.text : null;
        internal static string WordsText => I && I.words ? I.words.text : null;
        /// <summary>How many lines the dialogue on screen takes, as drawn.</summary>
        internal static int LinesShown
        {
            get
            {
                if (!I || !I.words) return 0;
                var t = I.words; var g = new TextGenerator();
                g.Populate(t.text, t.GetGenerationSettings(new Vector2(t.rectTransform.rect.width, 4000)));
                return g.lineCount;
            }
        }
        /// <summary>The card's face as it is on screen: the colour drawn, and that nothing dark lies over it.</summary>
        internal static bool CardPlain
        {
            get
            {
                var face = I && I.card ? I.card.Find("Card") : null; var shade = I && I.card ? I.card.Find("Shadow") : null;
                return face && face.GetComponent<UImage>().color == CardFill && face.childCount == 0 && shade && shade.GetSiblingIndex() < face.GetSiblingIndex();
            }
        }
        internal static RectTransform CardRect => I ? I.card : null;
        /// <summary>For the click audit (SidSlideTourClickAudit): how much of the box shows, and one of its buttons on the
        /// screen (pixels).</summary>
        internal static float CardAlpha => I && I.cardFade ? I.cardFade.alpha : 0;
        internal static Rect ButtonOnScreen(UButton b)
        {
            if (!I || !I.card || !b) return default;
            var w = new Vector3[4]; ((RectTransform)b.transform).GetWorldCorners(w);
            return Rect.MinMaxRect(w[0].x, w[0].y, w[2].x, w[2].y);
        }
        internal static RectTransform SummerRect => I && I.summer ? I.summer.rectTransform : null;

        // ---------------------------------------------------------------- a slide
        static readonly Regex Bold = new Regex(@"\*\*(.+?)\*\*");
        /// <summary>One line of Summer's dialogue as the card shows it: **bold** to rich text, and a small gap between the
        /// paragraphs of a slide that says everything in one box.</summary>
        internal static string Words(Slide s, int line) => Bold.Replace((s.bare != null && KitchenBare() ? s.bare : s.speech)[line], "<b>$1</b>")
            .Replace("\n", "\n<size=" + ParagraphGap + "> </size>\n");

        void Present(Slide s, int i, int line)
        {
            if (!canvasGo) Build();
            bool first = i == 0 && line == 0, last = i == Count - 1 && line == s.speech.Length - 1, narrow = s.pop == Pop.Narrow;
            words.text = Words(s, line);
            float width = narrow ? NarrowWidth : s.whole ? WholeWidth : CardWidth, left = narrow ? NarrowWords : WordsLeft;
            float inner = width - left - Pad - (s.pinSample ? SampleWide : 0);
            sample.gameObject.SetActive(s.pinSample);
            cardScale = s.pop == Pop.Welcome ? WelcomeScale : 1;
            card.localScale = Vector3.one * cardScale;
            // (the same height whether the slide's lines are long or short, so the buttons stay put from line to line)
            float textHigh = 0;
            for (int k = 0; k < s.speech.Length; k++) { words.text = Words(s, k); textHigh = Mathf.Max(textHigh, SidUI.TextHeight(words, inner)); }
            words.text = Words(s, line);
            var wr = words.rectTransform;
            wr.anchoredPosition = new Vector2(left, -WordsTop); wr.sizeDelta = new Vector2(inner, textHigh);
            // in the narrow card the buttons take the whole width under Summer's words and are a little smaller
            float buttons = narrow ? (inner - ButtonGap * 2) / (SkipWide + PreviousWide + NextWide) : 1;
            float high = WordsTop + textHigh + 18 + ButtonHigh + 22;
            card.sizeDelta = new Vector2(width, high);
            row.anchoredPosition = new Vector2(left, 22);
            tabRt.anchoredPosition = new Vector2(left - 6, -14);

            // Summer stands on the card's lower edge with her head over its top: a taller card shows more of her
            float scale = narrow ? NarrowBust : BustScale, full = 1536 * scale;
            float crop = Mathf.Clamp((high + full * BustCrop - PlainHigh) / full, BustCrop, 1);
            summer.texture = SidSummer.Picture(s.pose);
            summer.uvRect = new Rect(0, 1 - crop, 1, crop);
            var sr = summer.rectTransform;
            sr.sizeDelta = new Vector2(1024 * scale, full * crop);
            sr.anchoredPosition = new Vector2(-(narrow ? NarrowLeft : BustLeft), 0);
            bust.sizeDelta = sr.sizeDelta + new Vector2(60, 60);

            PlaceCard(corner ?? s.pop);

            previous.gameObject.SetActive(!first);
            float x = 0;
            foreach (var (b, wide) in new[] { (skip, SkipWide), (previous, PreviousWide), (next, NextWide) })
            {
                if (!b.gameObject.activeSelf) continue;
                var rt = (RectTransform)b.transform;
                rt.anchorMin = rt.anchorMax = rt.pivot = Vector2.zero;
                rt.anchoredPosition = new Vector2(x, 0); rt.sizeDelta = new Vector2(wide * buttons, ButtonHigh);
                x += wide * buttons + ButtonGap;
                Size(b, narrow ? 15 : 18);
            }
            nextLabel.text = last ? "Finish Tutorial" : "Continue";
            next.name = last ? "Button Finish Tutorial" : "Button Continue";

            // keyboard: Skip ← Previous ← → Continue (the event system's arrows; Enter or Space presses)
            Link(skip, null, first ? next : previous);
            if (!first) Link(previous, skip, next);
            Link(next, first ? skip : previous, null);

            Refocus();
        }

        /// <summary>The card at its place on the screen.</summary>
        void PlaceCard(Pop pop)
        {
            const float over = 1536 * BustCrop * BustScale;          // (her head stands over the top of the card)
            switch (pop)
            {
                case Pop.Centre: case Pop.Welcome: Place(card, new Vector2(.5f, 0), new Vector2(0, pop == Pop.Welcome ? 40 : Edge)); break;
                case Pop.BottomRight: Place(card, new Vector2(1, 0), new Vector2(-Edge - 12, Edge)); break;
                case Pop.TopLeft: Place(card, new Vector2(0, 1), new Vector2(Edge + 12, -(Edge + over - card.sizeDelta.y))); break;
                case Pop.TopRight: Place(card, Vector2.one, new Vector2(-Edge - 12, -(Edge + over - card.sizeDelta.y))); break;
                case Pop.Wall: Place(card, new Vector2(0, 1), new Vector2(396, -262)); break;      // (on the coffee bar's wall, between the order card and the jars)
                default: Place(card, Vector2.zero, new Vector2(Edge + 12, Edge)); break;
            }
        }

        /// <summary>A slide that keeps something in view (Slide.clear): the card goes to the corner of the screen where it
        /// covers the least of <paramref name="keep"/> (screen pixels), the lower corners first.</summary>
        void PlaceClear(List<Rect> keep)
        {
            float best = float.MaxValue; var at = Pop.BottomLeft;
            foreach (var pop in new[] { Pop.BottomLeft, Pop.BottomRight, Pop.TopLeft, Pop.TopRight })
            {
                PlaceCard(pop);
                float covered = keep.Sum(k => Overlap(BoxOnScreen(), k));
                if (covered < best - 1) { best = covered; at = pop; }
            }
            corner = at;
            PlaceCard(at);
        }

        internal static float Overlap(Rect a, Rect b) =>
            Mathf.Max(0, Mathf.Min(a.xMax, b.xMax) - Mathf.Max(a.xMin, b.xMin)) * Mathf.Max(0, Mathf.Min(a.yMax, b.yMax) - Mathf.Max(a.yMin, b.yMin));

        /// <summary>The dialogue box with Summer's head over it, in screen pixels.</summary>
        internal static Rect BoxOnScreen()
        {
            if (!I || !I.card) return default;
            var w = new Vector3[4]; I.card.GetWorldCorners(w); var box = Rect.MinMaxRect(w[0].x, w[0].y, w[2].x, w[2].y);
            I.summer.rectTransform.GetWorldCorners(w); box.yMax = Mathf.Max(box.yMax, w[2].y);
            return box;
        }

        /// <summary>Anchors and pivots a box at one corner (or edge middle) of the screen, at an offset from it.</summary>
        static void Place(RectTransform rt, Vector2 corner, Vector2 at)
        {
            rt.anchorMin = rt.anchorMax = rt.pivot = corner;
            rt.anchoredPosition = at;
        }

        static void Link(UButton b, UButton left, UButton right)
        {
            b.navigation = new Navigation { mode = Navigation.Mode.Explicit, selectOnLeft = left, selectOnRight = right };
        }

        /// <summary>The tutorial has the keyboard: Continue is selected (with the guide's focus ring), and nothing in the
        /// game's own panels keeps focus.</summary>
        void Refocus()
        {
            var es = EventSystem.current;
            if (!es || !next) return;
            es.SetSelectedGameObject(next.gameObject);
            lastSelected = next.gameObject;
            BlurPanels();
        }

        void Update()
        {
            if (!running || !card) return;
            // (a card that looks for its corner waits until the slide's place is up)
            if (waiting) { if (staged) { waiting = false; shownAt = Time.unscaledTime; } else { cardFade.alpha = 0; return; } }
            // SH-092: the box fades in where it stands.  It used to grow in from 96% of its size as well, about its
            // corner: for a moment after every slide change its buttons were not yet where they are drawn (the far end
            // of Continue most of all), and a click there fell on the box and was lost
            float t = Mathf.Clamp01((Time.unscaledTime - shownAt) / .22f);
            cardFade.alpha = 1 - (1 - t) * (1 - t);
        }

        // ---------------------------------------------------------------- what Summer points out (SH-085)
        /// <summary>Each frame, after the game has drawn its own screens: the ring and the name round the thing this slide
        /// points out (Slide.mark), where that is on the screen now.  The name stands under it, or over it near the
        /// bottom of the screen.</summary>
        void DrawMark()
        {
            if (!mark) return;
            var s = Now; Rect? at = staged && !closing && s?.mark != null ? s.mark() : null;
            if (mark.gameObject.activeSelf != at.HasValue) mark.gameObject.SetActive(at.HasValue);
            if (!at.HasValue) return;
            float k = tourCanvas && tourCanvas.scaleFactor > 0 ? 1 / tourCanvas.scaleFactor : 1;
            var r = at.Value; float size = Mathf.Max(r.width, r.height) * k * 1.42f;
            mark.anchoredPosition = r.center * k;
            bool calm = SidSave.Settings != null && SidSave.Settings.reduceMotion;
            float beat = calm ? 0 : Time.unscaledTime * .9f % 1f;
            // a ring round a button or a pin; a rounded frame round something larger (the minimap)
            Shape(markRing, s.markBox, .16f); Shape(markPulse, s.markBox, .1f);
            if (s.markBox)
            {
                var frame = new Vector2(r.width, r.height) * k + Vector2.one * 24;
                markRing.rectTransform.sizeDelta = frame;
                markPulse.rectTransform.sizeDelta = frame + Vector2.one * 70 * beat;
                size = frame.y;
            }
            else
            {
                markRing.rectTransform.sizeDelta = Vector2.one * size;
                markPulse.rectTransform.sizeDelta = Vector2.one * size * (1 + .55f * beat);
            }
            markPulse.color = new Color(MarkBlue.r, MarkBlue.g, MarkBlue.b, calm ? 0 : 1 - beat);
            bool named = !string.IsNullOrEmpty(s.markName);
            if (markTag.gameObject.activeSelf != named) markTag.gameObject.SetActive(named);
            if (!named) return;
            if (markText.text != s.markName) markText.text = s.markName;
            bool above = r.center.y < Screen.height * .25f;
            markTag.pivot = new Vector2(.5f, above ? 0 : 1);
            markTag.anchoredPosition = new Vector2(0, (size * .5f + 8) * (above ? 1 : -1));
            markTag.sizeDelta = new Vector2(Mathf.Ceil(markText.preferredWidth) + 36, 40);
        }

        /// <summary>The mark's picture: a ring, or the same ring sliced into a rounded frame (its corners the ring's
        /// quarters, its sides the ring's thickness).</summary>
        static void Shape(UImage image, bool box, float thickness)
        {
            var want = box ? Frame(thickness) : ChoreArt.Ring(thickness);
            if (image.sprite == want) return;
            image.sprite = want;
            image.type = box ? UImage.Type.Sliced : UImage.Type.Simple;
            image.fillCenter = false;
            image.pixelsPerUnitMultiplier = 1.7f;          // (corners of about 56 px, round the minimap's own)
        }
        static readonly Dictionary<float, Sprite> frames = new Dictionary<float, Sprite>();
        static Sprite Frame(float thickness)
        {
            if (frames.TryGetValue(thickness, out var made) && made) return made;
            var ring = ChoreArt.Ring(thickness * .75f); var rect = ring.rect; float half = Mathf.Floor(rect.width * .5f) - 1;
            made = Sprite.Create(ring.texture, rect, Vector2.one * .5f, 100, 0, SpriteMeshType.FullRect, Vector4.one * half);
            made.name = "Tour frame";
            return frames[thickness] = made;
        }

        /// <summary>For the audit: the ring is drawn, and where it is on the screen (pixels).</summary>
        internal static Rect? MarkOnScreen()
        {
            if (!I || !I.mark || !I.mark.gameObject.activeInHierarchy) return null;
            var w = new Vector3[4]; I.markRing.rectTransform.GetWorldCorners(w);
            return Rect.MinMaxRect(w[0].x, w[0].y, w[2].x, w[2].y);
        }
        internal static string MarkName => I && I.markTag && I.markTag.gameObject.activeInHierarchy ? I.markText.text : null;
        /// <summary>For the audit: the Town view pin drawn in the box, when this slide has one.</summary>
        internal static RectTransform PinSample => I && I.sample && I.sample.gameObject.activeInHierarchy ? I.sample : null;
        internal static RectTransform WordsRect => I && I.words ? I.words.rectTransform : null;

        // ---------------------------------------------------------------- the game's own buttons, put away
        // Nothing on screen but Summer's three buttons can be pressed, so nothing else that looks pressable shows: the HUD
        // (Menu, Quest, Town View, Phone, Exit, the driving controls, the side arrows, the hints and toasts), the house's
        // and the shops' own Exit and action buttons, the Map's and the Phone's Close, and the chore board's Close board
        // and All chores.  What a slide is about stays: the character screen, the coffee bar, the chore notes, the Map
        // and its lists, the Phone's apps, the Town view pins; and so do the game buttons Summer names on that slide
        // (Slide.shows: the side arrows, Decorate, Rooms, Avatar, the driving controls), on that slide only.  The click
        // shield keeps those from being pressed.  All of it comes back when the tutorial closes.
        static readonly HashSet<string> HudKeeps = new HashSet<string> { "Fade", "Player names", "Player name leaders", "Barks", "Your car tag layer" };
        static readonly HashSet<string> Pressables = new HashSet<string> { "Exit", "Exit house", "Exit location", "Leave", "Town View", "Back to Me",
            "Cinematic", "Close", "Close board", "All chores", "Today's list", "Get out of the car", "Destinations", "Park", "Phone",
            "Rooms", "Decorate", "Avatar" };
        const string PhoneClose = "phone-close";          // ("Close Phone", under the Phone's screen)
        static readonly string[] PressableClasses = { "hudbtn", "altbtn", PhoneClose };
        // (the HUD's clock comes up with its tiles on the slide that shows the Phone button; the Quests window's own X)
        static readonly string[] PutAwayNames = { "Clock", "Button Close Quests" };
        readonly HashSet<VisualElement> closeShown = new HashSet<VisualElement>();
        readonly Dictionary<GameObject, (CanvasGroup group, bool added, float alpha, bool rays, bool interactable)> putAway =
            new Dictionary<GameObject, (CanvasGroup, bool, float, bool, bool)>();
        readonly Dictionary<VisualElement, StyleEnum<Visibility>> putAwayElements = new Dictionary<VisualElement, StyleEnum<Visibility>>();
        // (the ones this slide shows: its named buttons and what holds them)
        readonly HashSet<GameObject> showing = new HashSet<GameObject>();
        float chromeAt;
        int chromeFor = -2;

        string[] Shows => index >= 0 && index < Count ? Slides[index].shows : null;
        Slide Now => index >= 0 && index < Count ? Slides[index] : null;
        bool PinsShown => index >= 0 && index < Count && Slides[index].pins;
        const string PinsLayer = "Location pins";

        /// <summary>For the audit: the blue location pins can be seen (drawn, and none of what holds them hidden).</summary>
        internal static bool PinsSeen()
        {
            var root = SidLocationHud.I ? SidLocationHud.I.Root : null;
            var layer = root ? root.Find(PinsLayer) : null;
            if (!layer || !layer.gameObject.activeInHierarchy || layer.childCount == 0) return false;
            float alpha = 1;
            foreach (var g in layer.GetComponentsInParent<CanvasGroup>()) { alpha *= g.alpha; if (g.ignoreParentGroups) break; }
            return alpha > .5f && layer.GetComponentsInChildren<Selectable>().Any(s => Seen(s) > .5f);     // (the blue bubbles, not just their tails)
        }

        /// <summary>A button Summer names on this slide (by its label, or by its name).</summary>
        static bool Named(Selectable s, string[] shows)
        {
            if (shows == null || !s) return false;
            if (System.Array.IndexOf(shows, s.name) >= 0) return true;
            var label = s.GetComponentInChildren<Text>();
            return label && System.Array.IndexOf(shows, label.text.Trim()) >= 0;
        }

        static bool HoldsNamed(GameObject go, string[] shows)
        {
            if (shows == null || !go) return false;
            foreach (var s in go.GetComponentsInChildren<Selectable>())
                if (Named(s, shows)) return true;
            return false;
        }

        /// <summary>A part of the game's HUD: it goes, or (when it holds a button this slide names) only the rest of it
        /// goes: its other parts and its other buttons.</summary>
        void Sort(GameObject holder, string[] shows)
        {
            PutAway(holder);
            // (the blue location pins are drawn in the location HUD: on the slide that points them out they stay)
            var pins = PinsShown ? holder.transform.Find(PinsLayer) : null;
            if (!HoldsNamed(holder, shows) && !pins) return;
            showing.Add(holder);
            foreach (Transform part in holder.transform)
            {
                PutAway(part.gameObject);
                if (HoldsNamed(part.gameObject, shows) || part == pins) showing.Add(part.gameObject);
            }
            // the pins themselves are buttons: they stay; their "Hover to see the action" card goes
            if (pins)
                foreach (Transform part in pins)
                    if (part.GetComponentsInChildren<Text>().Any(x => x.text.StartsWith("Hover to see"))) PutAway(part.gameObject);
            foreach (var s in holder.GetComponentsInChildren<Selectable>())
            {
                if (pins && s.transform.IsChildOf(pins)) continue;
                PutAway(s.gameObject);
                if (Named(s, shows)) showing.Add(s.gameObject);
            }
        }

        /// <summary>Each frame (after the game's own HUD has drawn): the game's buttons stay hidden. Looks for new ones
        /// ten times a second (screens open as the slides change).</summary>
        void HideChrome()
        {
            if (Time.unscaledTime >= chromeAt || chromeFor != index)
            {
                chromeAt = Time.unscaledTime + .1f; chromeFor = index;
                var shows = Shows;
                showing.Clear();
                if (SidHUD.I)
                    foreach (Transform c in SidHUD.I.transform)
                    {
                        // (the minimap, on the slide that shows where the Map is: there as the game draws it)
                        if (Now != null && Now.minimap && c == SidHUD.I.MinimapRect) { Release(c.gameObject); continue; }
                        if (!HudKeeps.Contains(c.name) && !(Now != null && Now.town && c.name == SidTownOverview.PinsName)) Sort(c.gameObject, shows);
                    }
                if (Now != null && Now.home) KeepHomePin();
                if (SidLocationHud.I && SidLocationHud.I.Root) Sort(SidLocationHud.I.Root.gameObject, shows);
                foreach (var canvas in FindObjectsByType<Canvas>(FindObjectsSortMode.None))
                {
                    if (!canvas || !canvas.isRootCanvas || !canvas.isActiveAndEnabled || canvas.gameObject == canvasGo) continue;
                    foreach (var s in canvas.GetComponentsInChildren<Selectable>())
                    {
                        var label = s.GetComponentInChildren<Text>();
                        if (label && Pressables.Contains(label.text.Trim()))
                        {
                            PutAway(s.gameObject);
                            if (Named(s, shows)) showing.Add(s.gameObject);
                        }
                    }
                }
                closeShown.Clear();
                foreach (var doc in FindObjectsByType<UIDocument>(FindObjectsSortMode.None))
                {
                    var root = doc ? doc.rootVisualElement : null;
                    if (root == null) continue;
                    foreach (var cls in PressableClasses) root.Query(className: cls).ForEach(PutAway);
                    root.Query<UnityEngine.UIElements.Button>("close-button").ForEach(e => PutAway(e));
                    foreach (var name in PutAwayNames) PutAway(root.Q(name));
                    // (the Phone's own Close button, on the slide that names it)
                    if (Now != null && Now.close)
                        root.Query(className: PhoneClose).ForEach(e => closeShown.Add(e));
                    // (the HUD tile this slide is about: the Quest button, the Phone button)
                    if (Now?.tile != null && root.Q(Now.tile) is VisualElement shownTile) closeShown.Add(shownTile);
                }
            }
            foreach (var kv in putAway)
            {
                if (!kv.Key || !kv.Value.group) continue;
                var g = kv.Value.group;
                // (a named button shows as the game draws it; the click shield still takes the click)
                if (showing.Contains(kv.Key)) { if (kv.Value.added) g.alpha = 1; else g.alpha = kv.Value.alpha; }
                else { g.alpha = 0; g.blocksRaycasts = false; g.interactable = false; }
            }
            foreach (var e in putAwayElements.Keys)
            {
                if (e == null) continue;
                if (closeShown.Contains(e)) e.style.visibility = putAwayElements[e];
                else if (e.style.visibility != Visibility.Hidden) e.style.visibility = Visibility.Hidden;
            }
        }

        /// <summary>Town view's "Your house" pin stays (with what holds it); the other pins beside it are put away.</summary>
        void KeepHomePin()
        {
            var home = SidTownOverview.HomeBadge; var hud = SidHUD.I ? SidHUD.I.transform : null;
            if (!home || !hud || !home.IsChildOf(hud)) return;
            for (Transform at = home; at && at != hud; at = at.parent)
            {
                showing.Add(at.gameObject);
                var up = at.parent; if (!up || up == hud) break;
                foreach (Transform other in up) if (other != at && !HudKeeps.Contains(other.name)) PutAway(other.gameObject);
            }
            foreach (var s in home.GetComponentsInChildren<Selectable>(true)) showing.Add(s.gameObject);
        }

        /// <summary>For the audit: Town view's "Your house" pin can be seen.</summary>
        internal static bool HomePinSeen()
        {
            var home = SidTownOverview.HomeBadge;
            if (!home || !home.gameObject.activeInHierarchy) return false;
            float alpha = 1;
            foreach (var g in home.GetComponentsInParent<CanvasGroup>()) { alpha *= g.alpha; if (g.ignoreParentGroups) break; }
            return alpha > .5f;
        }

        /// <summary>For the audit: the Phone's own Close button can be seen (the slide that names it).</summary>
        internal static bool PhoneCloseSeen() => I && I.closeShown.Any(e => e.resolvedStyle.visibility == Visibility.Visible &&
            e.resolvedStyle.opacity > .5f && e.worldBound.width > 1 && string.Concat(e.Query<TextElement>().ToList().Select(t => t.text)).Contains("Close"));

        /// <summary>For the audit: how many Town view pins can be seen, and how many of those the dialogue box covers.</summary>
        internal static (int seen, int covered, float size) TownPinsSeen()
        {
            int seen = 0, covered = 0; float size = 0; var box = BoxOnScreen(); var w = new Vector3[4];
            foreach (var pin in SidTownOverview.Pins)
            {
                if (!pin || !pin.gameObject.activeInHierarchy) continue;
                float alpha = 1; foreach (var g in pin.GetComponentsInParent<CanvasGroup>()) { alpha *= g.alpha; if (g.ignoreParentGroups) break; }
                if (alpha < .5f) continue;
                pin.GetWorldCorners(w); seen++; size = Mathf.Max(size, (w[2].y - w[0].y) * 1080 / Screen.height);
                if (box.Contains((w[0] + w[2]) / 2)) covered++;
            }
            return (seen, covered, size);
        }

        void PutAway(GameObject go)
        {
            if (!go || putAway.ContainsKey(go)) return;
            var g = go.GetComponent<CanvasGroup>(); bool added = !g;
            if (added) g = go.AddComponent<CanvasGroup>();
            putAway[go] = (g, added, g.alpha, g.blocksRaycasts, g.interactable);
        }

        /// <summary>Hands one put-away piece back to the game, to draw as it does (its own fade is the game's to set).</summary>
        void Release(GameObject go)
        {
            if (!go || !putAway.TryGetValue(go, out var was)) return;
            if (was.group)
            {
                if (was.added) Destroy(was.group);
                else { was.group.blocksRaycasts = was.rays; was.group.interactable = was.interactable; }
            }
            putAway.Remove(go);
        }

        void PutAway(VisualElement e)
        {
            if (e == null || putAwayElements.ContainsKey(e)) return;
            putAwayElements[e] = e.style.visibility;
        }

        /// <summary>Brings back everything HideChrome put away, as it was.</summary>
        void ShowChrome()
        {
            foreach (var kv in putAway)
            {
                if (!kv.Key || !kv.Value.group) continue;
                if (kv.Value.added) Destroy(kv.Value.group);
                else { kv.Value.group.alpha = kv.Value.alpha; kv.Value.group.blocksRaycasts = kv.Value.rays; kv.Value.group.interactable = kv.Value.interactable; }
            }
            putAway.Clear();
            foreach (var kv in putAwayElements) if (kv.Key != null) kv.Key.style.visibility = kv.Value;
            putAwayElements.Clear();
        }

        /// <summary>For the audit: how much of a game button shows (its groups' alpha together; 0 when inactive).</summary>
        internal static float Seen(Selectable s)
        {
            if (!s || !s.isActiveAndEnabled) return 0;
            float alpha = 1;
            foreach (var g in s.GetComponentsInParent<CanvasGroup>()) { alpha *= g.alpha; if (g.ignoreParentGroups) break; }
            return alpha;
        }

        /// <summary>For the audit: the buttons this slide names that can't be seen (empty when all of them show).</summary>
        internal static List<string> MissingNamed()
        {
            var missing = new List<string>();
            var shows = I ? I.Shows : null;
            if (shows == null) return missing;
            foreach (var want in shows)
            {
                bool seen = false;
                foreach (var canvas in FindObjectsByType<Canvas>(FindObjectsSortMode.None))
                {
                    if (!canvas || !canvas.isRootCanvas || !canvas.isActiveAndEnabled || canvas.gameObject == I.canvasGo) continue;
                    foreach (var s in canvas.GetComponentsInChildren<Selectable>())
                        if (Named(s, new[] { want }) && Seen(s) > .5f) { seen = true; break; }
                    if (seen) break;
                }
                if (!seen) missing.Add(want);
            }
            return missing;
        }

        /// <summary>For the audit: a game button that can be seen while the slides show (null when none).</summary>
        internal static string VisiblePressable()
        {
            if (!I) return null;
            foreach (var canvas in FindObjectsByType<Canvas>(FindObjectsSortMode.None))
            {
                if (!canvas || !canvas.isRootCanvas || !canvas.isActiveAndEnabled || canvas.gameObject == I.canvasGo) continue;
                foreach (var s in canvas.GetComponentsInChildren<Selectable>())
                {
                    var label = s.GetComponentInChildren<Text>();
                    if (!label || !Pressables.Contains(label.text.Trim()) || Named(s, I.Shows)) continue;
                    float alpha = 1;
                    foreach (var g in s.GetComponentsInParent<CanvasGroup>()) { alpha *= g.alpha; if (g.ignoreParentGroups) break; }
                    if (alpha > .01f) return label.text.Trim();
                }
            }
            foreach (var doc in FindObjectsByType<UIDocument>(FindObjectsSortMode.None))
            {
                var root = doc ? doc.rootVisualElement : null;
                if (root == null) continue;
                foreach (var cls in PressableClasses)
                    foreach (var e in root.Query(className: cls).ToList())
                        if (!I.closeShown.Contains(e) && e.resolvedStyle.display != DisplayStyle.None && e.resolvedStyle.visibility == Visibility.Visible && e.resolvedStyle.opacity > .01f && e.worldBound.width > 1)
                            return "." + cls;
            }
            return null;
        }

        // ---------------------------------------------------------------- keeping the game's input away
        float scanAt;
        static readonly HashSet<VisualElement> shielded = new HashSet<VisualElement>();

        /// <summary>Each frame: the keyboard stays on Summer's buttons, and every UI Toolkit screen the slide opened (the
        /// character screen, the Map, the Phone) ignores the pointer and the keys.</summary>
        void Guard()
        {
            var es = EventSystem.current;
            if (es && next)
            {
                var now = es.currentSelectedGameObject;
                bool ours = now && (now == next.gameObject || now == skip.gameObject || now == previous.gameObject) && now.activeInHierarchy;
                if (ours) lastSelected = now;
                else es.SetSelectedGameObject(lastSelected && lastSelected.activeInHierarchy ? lastSelected : next.gameObject);
            }
            if (Time.unscaledTime >= scanAt) { scanAt = Time.unscaledTime + .2f; ShieldPanels(); }
        }

        static void ShieldPanels()
        {
            shielded.RemoveWhere(e => e == null || e.panel == null);
            foreach (var doc in FindObjectsByType<UIDocument>(FindObjectsSortMode.None))
            {
                var root = doc ? doc.rootVisualElement : null;
                if (root == null || !shielded.Add(root)) continue;
                root.RegisterCallback<PointerDownEvent>(Swallow, TrickleDown.TrickleDown);
                root.RegisterCallback<PointerUpEvent>(Swallow, TrickleDown.TrickleDown);
                root.RegisterCallback<PointerMoveEvent>(Swallow, TrickleDown.TrickleDown);
                root.RegisterCallback<ClickEvent>(Swallow, TrickleDown.TrickleDown);
                root.RegisterCallback<WheelEvent>(Swallow, TrickleDown.TrickleDown);
                root.RegisterCallback<KeyDownEvent>(Swallow, TrickleDown.TrickleDown);
                root.RegisterCallback<KeyUpEvent>(Swallow, TrickleDown.TrickleDown);
                root.RegisterCallback<NavigationMoveEvent>(Swallow, TrickleDown.TrickleDown);
                root.RegisterCallback<NavigationSubmitEvent>(Swallow, TrickleDown.TrickleDown);
                root.RegisterCallback<NavigationCancelEvent>(Swallow, TrickleDown.TrickleDown);
            }
            BlurPanels();
        }

        static void Swallow<T>(T e) where T : EventBase<T>, new()
        {
            if (Locked) e.StopImmediatePropagation();
        }

        static void BlurPanels()
        {
            foreach (var root in shielded)
                root?.panel?.focusController?.focusedElement?.Blur();
        }

        // ---------------------------------------------------------------- the two little drawings
        /// <summary>The arrow on Previous slide: a shaft and a head pointing left.</summary>
        static Sprite BackArrow => backArrow ? backArrow : backArrow = Draw(48, 48, (x, y) =>
        {
            float shaft = Box(x, y, 27, 24, 15, 3.2f);
            float head = Tri(x, y, new Vector2(6, 24), new Vector2(22, 38), new Vector2(22, 10));
            return Mathf.Max(shaft, head);
        });

        static Sprite Draw(int w, int h, System.Func<float, float, float> alpha)
        {
            var t = new Texture2D(w, h, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            var px = new Color32[w * h];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                    px[y * w + x] = new Color32(255, 255, 255, (byte)(Mathf.Clamp01(alpha(x + .5f, y + .5f)) * 255));
            t.SetPixels32(px); t.Apply();
            return Sprite.Create(t, new Rect(0, 0, w, h), new Vector2(.5f, .5f), 100);
        }
        static float Box(float x, float y, float cx, float cy, float hx, float hy)
        {
            float r = Mathf.Min(hx, hy);
            float qx = Mathf.Abs(x - cx) - (hx - r), qy = Mathf.Abs(y - cy) - (hy - r);
            float outside = new Vector2(Mathf.Max(qx, 0), Mathf.Max(qy, 0)).magnitude + Mathf.Min(Mathf.Max(qx, qy), 0) - r;
            return Mathf.Clamp01(.5f - outside);
        }
        static float Tri(float x, float y, Vector2 a, Vector2 b, Vector2 c)
        {
            var p = new Vector2(x, y);
            float Edge(Vector2 u, Vector2 v) { var d = v - u; var n = new Vector2(-d.y, d.x).normalized; return Vector2.Dot(p - u, n); }
            float e1 = Edge(a, b), e2 = Edge(b, c), e3 = Edge(c, a);
            float sign = Edge(a, b) >= 0 && Edge(b, c) >= 0 && Edge(c, a) >= 0 ? 1 : -1;
            float inside = Mathf.Min(Mathf.Abs(e1), Mathf.Min(Mathf.Abs(e2), Mathf.Abs(e3)));
            if (sign > 0) return Mathf.Clamp01(inside + .5f);
            // (the other winding)
            bool allNeg = e1 <= 0 && e2 <= 0 && e3 <= 0;
            return allNeg ? Mathf.Clamp01(inside + .5f) : 0;
        }
    }
}
