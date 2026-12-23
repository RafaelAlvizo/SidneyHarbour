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
            WordsInk = SidUI.Hex("#1B283A"), CaptionInk = SidUI.Hex("#576981");
        const int SortOrder = 60;
        // (compact, so the slide's place stays in view: a corner of the screen, never its middle)
        const float CardWidth = 640, CentreWidth = 780, ColumnWidth = 480, Pad = 36, Edge = 24, ButtonWidth = 196, ButtonGap = 12, ButtonHigh = 52,
            WordsTop = 78, SummerWide = 330, SummerHigh = 495, SummerOverlap = 58,
            // the welcome keeps the first design's size: the card drawn at 704 and shown 1.25 times (880 wide), Summer 460 x 690
            WelcomeWidth = 704, WelcomeScale = 1.25f;

        GameObject canvasGo;
        RectTransform card, row;
        CanvasGroup cardFade;
        RawImage summer;
        Text title, progress, words;
        UButton skip, previous, next;
        Text nextLabel;
        GameObject lastSelected;
        float shownAt, cardScale = 1;
        static Sprite backArrow;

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
            tabRt.anchoredPosition = new Vector2(Pad - 6, -12); tabRt.sizeDelta = new Vector2(126, 42);
            var tabText = SidDesign.Label(tab.transform, SidSummer.Name, SidDesign.Type.GeneralBold, Color.white, TextAnchor.MiddleCenter, "Name");
            tabText.rectTransform.Fill(); tabText.lineSpacing = 1; tabText.fontSize = 22; tabText.resizeTextMaxSize = 22;

            title = SidUI.Label(card, "", 26, SidDesign.PrimarySemiBold, TitleInk, TextAnchor.MiddleLeft, "Title");
            title.horizontalOverflow = HorizontalWrapMode.Wrap; title.verticalOverflow = VerticalWrapMode.Truncate;
            title.resizeTextForBestFit = true; title.resizeTextMinSize = 18; title.resizeTextMaxSize = 26;    // (a long title in the narrow column)
            var tr = title.rectTransform; tr.anchorMin = tr.anchorMax = tr.pivot = new Vector2(0, 1);
            tr.anchoredPosition = new Vector2(Pad, -38); tr.sizeDelta = new Vector2(CardWidth - Pad * 2 - 100, 34);

            progress = SidUI.Label(card, "", 17, SidDesign.SecondaryBold, CaptionInk, TextAnchor.MiddleRight, "Progress");
            var pr = progress.rectTransform; pr.anchorMin = pr.anchorMax = pr.pivot = new Vector2(1, 1);
            pr.anchoredPosition = new Vector2(-Pad + 6, -38); pr.sizeDelta = new Vector2(100, 34);

            words = SidUI.Label(card, "", 22, SidDesign.PrimaryMedium, WordsInk, TextAnchor.UpperLeft, "Words");
            words.lineSpacing = 1.1f;
            var wr = words.rectTransform; wr.anchorMin = wr.anchorMax = wr.pivot = new Vector2(0, 1);

            // Previous slide and Continue, left to right under her words
            row = SidUI.New("Buttons", card);
            row.anchorMin = row.anchorMax = row.pivot = new Vector2(0, 0);
            row.anchoredPosition = new Vector2(Pad, 24); row.sizeDelta = new Vector2(ButtonWidth * 2 + ButtonGap, ButtonHigh);
            previous = SidDesign.Button(row, "Previous slide", Previous, SidDesign.ButtonKind.Secondary, ButtonWidth, BackArrow, false, "Previous slide", ButtonHigh, SidDesign.Type.LargeBodyBold);
            Size(previous, 19);
            next = SidDesign.Button(row, "Continue", Next, SidDesign.ButtonKind.Primary, ButtonWidth, null, false, "Continue", ButtonHigh, SidDesign.Type.LargeBodyBold);
            nextLabel = Size(next, 19);

            // Skip Tutorial, at the bottom left of the screen on every slide
            skip = SidDesign.Button(rootRt, "Skip Tutorial", Skip, SidDesign.ButtonKind.Secondary, 190, null, false, "Skip Tutorial", ButtonHigh, SidDesign.Type.LargeBodyBold);
            Size(skip, 19);
            var sk = (RectTransform)skip.transform;
            sk.anchorMin = sk.anchorMax = sk.pivot = Vector2.zero; sk.anchoredPosition = new Vector2(Edge + 12, Edge); sk.sizeDelta = new Vector2(190, ButtonHigh);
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
            float width = centre ? CentreWidth : s.pop == Pop.Column ? ColumnWidth : s.pop == Pop.Welcome ? WelcomeWidth : CardWidth, inner = width - Pad * 2;
            cardScale = s.pop == Pop.Welcome ? WelcomeScale : 1;
            title.rectTransform.sizeDelta = new Vector2(inner - 100, 34);
            float textHigh = SidUI.TextHeight(words, inner);
            var wr = words.rectTransform;
            wr.anchoredPosition = new Vector2(Pad, -WordsTop); wr.sizeDelta = new Vector2(inner, textHigh);
            float high = WordsTop + textHigh + 20 + ButtonHigh + 24;
            card.sizeDelta = new Vector2(width, high);

            // Summer beside her card, in the slide's corner; in the middle (in front of the ATMs) with the card over her
            // feet; or at the foot of the right-hand column with the card above her (the Map's own list is there)
            summer.texture = SidSummer.Picture(s.pose);
            var sr = summer.rectTransform;
            sr.sizeDelta = new Vector2(SummerWide, SummerHigh);
            switch (s.pop)
            {
                case Pop.Centre:
                    Place(card, new Vector2(.5f, 0), new Vector2(0, Edge));
                    sr.sizeDelta = new Vector2(480, 720);
                    Place(sr, new Vector2(.5f, 0), new Vector2(0, Mathf.Min(high - 280, 200)));
                    break;
                case Pop.Welcome:       // (as first designed: Summer at the lower left of the middle, the card beside her)
                    sr.sizeDelta = new Vector2(460, 690);
                    Place(sr, Vector2.zero, new Vector2(196, -64));
                    Place(card, Vector2.zero, new Vector2(560, 28));
                    break;
                case Pop.BottomRight:
                    Place(card, new Vector2(1, 0), new Vector2(-Edge - 12, Edge));
                    Place(sr, new Vector2(1, 0), new Vector2(-(Edge + 12 + width - SummerOverlap), -36));
                    break;
                case Pop.Wall:          // (between the order card and the kettle, over the shelf of jars)
                    Place(sr, Vector2.zero, new Vector2(Edge - 18, -36));
                    Place(card, new Vector2(0, 1), new Vector2(396, -204));
                    break;
                case Pop.Column:
                    Place(sr, new Vector2(1, 0), new Vector2(-(Edge + 60), -36));
                    Place(card, new Vector2(1, 0), new Vector2(-Edge, SummerHigh - 36 + 14));
                    break;
                default:
                    Place(sr, Vector2.zero, new Vector2(Edge - 18, -36));
                    Place(card, Vector2.zero, new Vector2(Edge - 18 + SummerWide - SummerOverlap, Edge));
                    break;
            }

            previous.gameObject.SetActive(!first);
            ((RectTransform)previous.transform).anchorMin = ((RectTransform)previous.transform).anchorMax = ((RectTransform)previous.transform).pivot = Vector2.zero;
            ((RectTransform)previous.transform).anchoredPosition = Vector2.zero;
            var nr = (RectTransform)next.transform;
            nr.anchorMin = nr.anchorMax = nr.pivot = Vector2.zero;
            nr.anchoredPosition = new Vector2(first ? 0 : ButtonWidth + ButtonGap, 0);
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
            float t = Mathf.Clamp01((Time.unscaledTime - shownAt) / .22f);
            float ease = 1 - (1 - t) * (1 - t);
            cardFade.alpha = ease;
            card.localScale = Vector3.one * cardScale * Mathf.Lerp(.96f, 1f, ease);
        }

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
        static readonly string[] PressableClasses = { "hudbtn", "tipcard", "altbtn", "phone-close" };
        readonly Dictionary<GameObject, (CanvasGroup group, bool added, float alpha, bool rays, bool interactable)> putAway =
            new Dictionary<GameObject, (CanvasGroup, bool, float, bool, bool)>();
        readonly Dictionary<VisualElement, StyleEnum<Visibility>> putAwayElements = new Dictionary<VisualElement, StyleEnum<Visibility>>();
        // (the ones this slide shows: its named buttons and what holds them)
        readonly HashSet<GameObject> showing = new HashSet<GameObject>();
        float chromeAt;
        int chromeFor = -2;

        string[] Shows => index >= 0 && index < Count ? Slides[index].shows : null;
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
                        if (!HudKeeps.Contains(c.name)) Sort(c.gameObject, shows);
                if (index >= 0 && index < Count && Slides[index].home) KeepHomePin();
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
                foreach (var doc in FindObjectsByType<UIDocument>(FindObjectsSortMode.None))
                {
                    var root = doc ? doc.rootVisualElement : null;
                    if (root == null) continue;
                    foreach (var cls in PressableClasses) root.Query(className: cls).ForEach(PutAway);
                    root.Query<UnityEngine.UIElements.Button>("close-button").ForEach(e => PutAway(e));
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
                if (e != null && e.style.visibility != Visibility.Hidden) e.style.visibility = Visibility.Hidden;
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

        void PutAway(GameObject go)
        {
            if (!go || putAway.ContainsKey(go)) return;
            var g = go.GetComponent<CanvasGroup>(); bool added = !g;
            if (added) g = go.AddComponent<CanvasGroup>();
            putAway[go] = (g, added, g.alpha, g.blocksRaycasts, g.interactable);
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
                        if (e.resolvedStyle.display != DisplayStyle.None && e.resolvedStyle.visibility == Visibility.Visible && e.resolvedStyle.opacity > .01f && e.worldBound.width > 1)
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
