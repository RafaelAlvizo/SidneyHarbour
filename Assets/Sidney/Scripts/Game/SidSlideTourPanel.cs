using System.Collections.Generic;
using System.Text.RegularExpressions;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using UnityEngine.UIElements;
using UButton = UnityEngine.UI.Button;
using UImage = UnityEngine.UI.Image;

namespace SidneyHarbor.Game
{
    /// <summary>Summer and her pop-up for the tutorial slides (SidSlideTour), after the approved dialogue design: Summer
    /// at the lower left, a cream card with rounded corners beside her, her name on a green tab over its top edge, her
    /// words in Sour Gummy, Previous slide (white) and Continue (blue) under them, a small blue arrow in the corner, and
    /// Skip Tutorial at the bottom left of the screen.  On the ATM slide she stands in the middle, in front of the
    /// machines, with the card centred under her.  Its own canvas sits over every game screen (the Map is 21) with a
    /// clear sheet under the card that takes every click, so only the three buttons answer.</summary>
    public sealed partial class SidSlideTour
    {
        // the design's colours (Sidney Harbour variables): Surface/Page, Secondary/600, Primary/600, Text/Heading, Text/Caption, Primary/500
        static readonly Color CardFill = SidUI.Hex("#FEF7EE"), TabFill = SidUI.Hex("#3E967E"), TitleInk = SidUI.Hex("#1357AE"),
            WordsInk = SidUI.Hex("#1B283A"), CaptionInk = SidUI.Hex("#576981"), Marker = SidUI.Hex("#186DD9");
        const int SortOrder = 60;
        const float CardWidth = 880, NarrowWidth = 660, Pad = 56, CardLeft = 560, CardBottom = 28, ButtonWidth = 236, ButtonHigh = 58;

        GameObject canvasGo;
        RectTransform card, row, marker;
        CanvasGroup cardFade;
        RawImage summer;
        Text title, progress, words;
        UButton skip, previous, next;
        Text nextLabel;
        GameObject lastSelected;
        float shownAt;
        static Sprite backArrow, caret;

        // ---------------------------------------------------------------- building
        void Build()
        {
            Teardown();
            canvasGo = new GameObject("Tutorial pop-up", typeof(RectTransform));
            var canvas = canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay; canvas.sortingOrder = SortOrder;
            var scaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize; scaler.referenceResolution = new Vector2(1920, 1080); scaler.matchWidthOrHeight = .5f;
            canvasGo.AddComponent<GraphicRaycaster>();
            var rootRt = (RectTransform)canvasGo.transform;

            // the sheet that keeps the town and the game's screens from being clicked
            var sheet = SidUI.New("Click shield", rootRt).Fill();
            var shield = sheet.gameObject.AddComponent<UImage>();
            shield.color = new Color(0, 0, 0, 0); shield.raycastTarget = true;

            // Summer (never mirrored: the name on her jacket would read backwards)
            var s = SidUI.New("Summer", rootRt);
            summer = s.gameObject.AddComponent<RawImage>();
            summer.raycastTarget = false;

            // the card
            card = SidUI.New("Pop-up", rootRt);
            cardFade = card.gameObject.AddComponent<CanvasGroup>();
            var face = SidUI.Panel(card, CardFill, SidUI.RoundLg, "Card", true);
            ((RectTransform)face.transform).Fill();
            face.raycastTarget = true;

            var tab = SidUI.Panel(card, TabFill, SidUI.Round, "Name tab");
            var tabRt = tab.rectTransform;
            tabRt.anchorMin = tabRt.anchorMax = new Vector2(0, 1); tabRt.pivot = new Vector2(0, 0);
            tabRt.anchoredPosition = new Vector2(Pad - 6, -16); tabRt.sizeDelta = new Vector2(150, 50);
            var tabText = SidDesign.Label(tab.transform, SidSummer.Name, SidDesign.Type.GeneralBold, Color.white, TextAnchor.MiddleCenter, "Name");
            tabText.rectTransform.Fill(); tabText.lineSpacing = 1;

            title = SidUI.Label(card, "", 31, SidDesign.PrimarySemiBold, TitleInk, TextAnchor.MiddleLeft, "Title");
            title.horizontalOverflow = HorizontalWrapMode.Overflow;
            var tr = title.rectTransform; tr.anchorMin = tr.anchorMax = tr.pivot = new Vector2(0, 1);
            tr.anchoredPosition = new Vector2(Pad, -50); tr.sizeDelta = new Vector2(CardWidth - Pad * 2 - 130, 40);

            progress = SidUI.Label(card, "", 19, SidDesign.SecondaryBold, CaptionInk, TextAnchor.MiddleRight, "Progress");
            var pr = progress.rectTransform; pr.anchorMin = pr.anchorMax = pr.pivot = new Vector2(1, 1);
            pr.anchoredPosition = new Vector2(-Pad + 8, -52); pr.sizeDelta = new Vector2(130, 36);

            words = SidUI.Label(card, "", 27, SidDesign.PrimaryMedium, WordsInk, TextAnchor.UpperLeft, "Words");
            words.lineSpacing = 1.12f;
            var wr = words.rectTransform; wr.anchorMin = wr.anchorMax = wr.pivot = new Vector2(0, 1);

            // Previous slide and Continue, left to right under her words
            row = SidUI.New("Buttons", card);
            row.anchorMin = row.anchorMax = row.pivot = new Vector2(0, 0);
            row.anchoredPosition = new Vector2(Pad, 32); row.sizeDelta = new Vector2(ButtonWidth * 2 + 18, ButtonHigh);
            previous = SidDesign.Button(row, "Previous slide", Previous, SidDesign.ButtonKind.Secondary, ButtonWidth, BackArrow, false, "Previous slide", ButtonHigh, SidDesign.Type.LargeBodyBold);
            Size(previous, 21);
            next = SidDesign.Button(row, "Continue", Next, SidDesign.ButtonKind.Primary, ButtonWidth, null, false, "Continue", ButtonHigh, SidDesign.Type.LargeBodyBold);
            nextLabel = Size(next, 21);

            // the little "more" arrow in the corner
            marker = SidUI.New("More", card);
            marker.anchorMin = marker.anchorMax = marker.pivot = new Vector2(1, 0);
            marker.anchoredPosition = new Vector2(-34, 34); marker.sizeDelta = new Vector2(30, 26);
            var caretImage = marker.gameObject.AddComponent<UImage>();
            caretImage.sprite = Caret; caretImage.color = Marker; caretImage.raycastTarget = false;

            // Skip Tutorial, at the bottom left of the screen on every slide
            skip = SidDesign.Button(rootRt, "Skip Tutorial", Skip, SidDesign.ButtonKind.Secondary, 214, null, false, "Skip Tutorial", ButtonHigh, SidDesign.Type.LargeBodyBold);
            Size(skip, 21);
            var sk = (RectTransform)skip.transform;
            sk.anchorMin = sk.anchorMax = sk.pivot = Vector2.zero; sk.anchoredPosition = new Vector2(46, CardBottom); sk.sizeDelta = new Vector2(214, ButtonHigh);
            skip.transform.SetAsLastSibling();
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
        internal static string TitleText => I && I.title ? I.title.text : null;
        internal static RectTransform CardRect => I ? I.card : null;
        internal static RectTransform SummerRect => I && I.summer ? I.summer.rectTransform : null;

        // ---------------------------------------------------------------- a slide
        static readonly Regex Bold = new Regex(@"\*\*(.+?)\*\*");
        /// <summary>Summer's words as the card shows them: **bold** to rich text, a short gap between paragraphs.</summary>
        internal static string Words(Slide s) => string.Join("\n<size=12> </size>\n", System.Array.ConvertAll(s.speech, p => Bold.Replace(p, "<b>$1</b>")));

        void Present(Slide s, int i)
        {
            if (!canvasGo) Build();
            bool first = i == 0, last = i == Count - 1, centre = s.pop == Pop.Centre;
            title.text = s.title;
            progress.text = (i + 1) + " of " + Count;
            words.text = Words(s);
            bool right = s.pop == Pop.Right;
            float width = right ? NarrowWidth : CardWidth, inner = width - Pad * 2;
            title.rectTransform.sizeDelta = new Vector2(inner - 130, 40);
            float textHigh = SidUI.TextHeight(words, inner);
            var wr = words.rectTransform;
            wr.anchoredPosition = new Vector2(Pad, -100); wr.sizeDelta = new Vector2(inner, textHigh);
            float high = 100 + textHigh + 30 + ButtonHigh + 32;

            if (centre) { card.anchorMin = card.anchorMax = card.pivot = new Vector2(.5f, 0); card.anchoredPosition = new Vector2(0, CardBottom); }
            else if (right) { card.anchorMin = card.anchorMax = card.pivot = new Vector2(1, 0); card.anchoredPosition = new Vector2(-48, CardBottom + 84 + s.lift); }
            else { card.anchorMin = card.anchorMax = card.pivot = Vector2.zero; card.anchoredPosition = new Vector2(CardLeft, CardBottom + s.lift); }
            card.sizeDelta = new Vector2(width, high);

            // Summer: beside the card, or (the ATMs) in the middle, in front of them, the card over her feet
            summer.texture = SidSummer.Picture(s.pose);
            var sr = summer.rectTransform;
            if (centre)
            {
                sr.anchorMin = sr.anchorMax = sr.pivot = new Vector2(.5f, 0);
                sr.sizeDelta = new Vector2(560, 840); sr.anchoredPosition = new Vector2(0, Mathf.Min(high - 330, 210));
            }
            else
            {
                sr.anchorMin = sr.anchorMax = sr.pivot = Vector2.zero;
                sr.sizeDelta = new Vector2(460, 690); sr.anchoredPosition = new Vector2(196, -64);
            }

            previous.gameObject.SetActive(!first);
            ((RectTransform)previous.transform).anchorMin = ((RectTransform)previous.transform).anchorMax = ((RectTransform)previous.transform).pivot = Vector2.zero;
            ((RectTransform)previous.transform).anchoredPosition = Vector2.zero;
            var nr = (RectTransform)next.transform;
            nr.anchorMin = nr.anchorMax = nr.pivot = Vector2.zero;
            nr.anchoredPosition = new Vector2(first ? 0 : ButtonWidth + 18, 0);
            nextLabel.text = last ? "Finish Tutorial" : "Continue";
            next.name = last ? "Button Finish Tutorial" : "Button Continue";

            // keyboard: Skip ← Previous ← → Continue (the event system's arrows; Enter or Space presses)
            Link(skip, null, first ? next : previous);
            if (!first) Link(previous, skip, next);
            Link(next, first ? skip : previous, null);

            shownAt = Time.unscaledTime;
            cardFade.alpha = 0;
            Refocus();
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
            float t = Mathf.Clamp01((Time.unscaledTime - shownAt) / .22f);
            float ease = 1 - (1 - t) * (1 - t);
            cardFade.alpha = ease;
            card.localScale = Vector3.one * Mathf.Lerp(.96f, 1f, ease);
            if (marker) marker.anchoredPosition = new Vector2(-34, 34 + Mathf.Abs(Mathf.Sin(Time.unscaledTime * 3f)) * 4f);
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

        /// <summary>The corner marker: a short bar over a triangle pointing down.</summary>
        static Sprite Caret => caret ? caret : caret = Draw(60, 52, (x, y) =>
        {
            float bar = Box(x, y, 30, 45, 24, 4.5f);
            float tri = Tri(x, y, new Vector2(4, 36), new Vector2(56, 36), new Vector2(30, 4));
            return Mathf.Max(bar, tri);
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
