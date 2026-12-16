using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace SidneyHarbor.Game
{
    /// <summary>The interface of a location's fixed view (SidLocationView), on the HUD (so it hides with it while a
    /// window, a dialogue or an arcade screen is up).  It stays out of the room's way, which fills the screen:
    /// * a small, quiet Exit button in the bottom right corner, over the room (back out to the street), with the
    ///   location's action buttons beside it when it has any (the arcade has none: its machines are clicked);
    /// * a speech bubble over the thing the pointer is on (a machine: "Play"; the entrance planks: "Leave"), in place
    ///   of the pointer's name tag;
    /// * the location's markers, where it has some (the department store's sections): a small bubble with the thing's
    ///   icon and name that stays over it, lights up in its colour while the pointer is on it or on anything that
    ///   belongs to it, and takes a click as the thing itself does;
    /// * the place's name and what to do there, once, as a note when you come in.
    /// Built from SidDesign (the Sidney Harbour interface guide).</summary>
    public sealed class SidLocationHud : MonoBehaviour
    {
        internal static SidLocationHud I;
        RectTransform root, dock, bubble;
        CanvasGroup bubbleGroup;
        Image bubbleIcon; Text bubbleText; RectTransform bubbleBody;
        SidLocationView built;
        SidInteractable bubbleFor, builtHouseExit;
        float bubbleAlpha, bubbleAt;
        internal Button ExitButton { get; private set; }
        internal readonly List<(Button button, SidLocationView.LocationAction action)> Actions = new List<(Button, SidLocationView.LocationAction)>();
        /// <summary>The corner buttons and the bubble as they are on screen (tests).</summary>
        internal RectTransform Dock => dock;
        internal bool BubbleShown => bubble && bubble.gameObject.activeSelf && bubbleAlpha > 0.5f;
        internal string BubbleText => bubbleText ? bubbleText.text : "";
        internal SidInteractable BubbleFor => bubbleFor;

        /// <summary>A marker over one of the location's things (SidLocationView.markers).</summary>
        internal sealed class Marker
        {
            public int index; public SidInteractable it; public SidLocationView.MarkerLook look;
            public RectTransform rt; public Button button; public Image inside, tail, badge, icon; public Text text;
            /// <summary>0 at rest, 1 lit (the pointer is on it or on something of its).</summary>
            public float lit; public bool wantLit;
            public bool Shown => rt && rt.gameObject.activeInHierarchy;
        }
        RectTransform markerRoot;
        internal readonly List<Marker> Markers = new List<Marker>();

        public static void Create(RectTransform hud)
        {
            if (I) return;
            var r = SidUI.New("Location view", hud); r.Fill();
            I = r.gameObject.AddComponent<SidLocationHud>();
            I.root = r;
            I.BuildBubble();
        }

        void OnDestroy() { if (I == this) I = null; }

        // ---------------------------------------------------------------- the corner buttons
        /// <summary>How much the corner buttons show while the pointer is elsewhere (1 over them).</summary>
        const float QuietAlpha = 0.9f;
        CanvasGroup dockGroup;

        void Build(SidLocationView v, SidInteractable houseExit)
        {
            if (dock) Destroy(dock.gameObject);
            if (markerRoot) Destroy(markerRoot.gameObject);
            dock = null; dockGroup = null; ExitButton = null; Actions.Clear(); markerRoot = null; Markers.Clear();
            built = v;
            builtHouseExit = houseExit;
            if (!v && !houseExit) return;
            if (v) BuildMarkers(v);
            dock = SidUI.New("Location buttons", root);
            dock.anchorMin = dock.anchorMax = dock.pivot = new Vector2(1, 0); dock.anchoredPosition = new Vector2(-216, 32);      // beside the HUD's Phone button, on its row (SH-051: Phone at right 60, 140 wide)
            dockGroup = dock.gameObject.AddComponent<CanvasGroup>(); dockGroup.alpha = QuietAlpha;
            var row = dock.gameObject.AddComponent<HorizontalLayoutGroup>();
            row.spacing = 10; row.childAlignment = TextAnchor.LowerRight;
            row.childControlWidth = row.childControlHeight = true; row.childForceExpandWidth = row.childForceExpandHeight = false;
            var fit = dock.gameObject.AddComponent<ContentSizeFitter>();
            fit.horizontalFit = fit.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            const float h = 50;
            foreach (var id in v ? v.actions : System.Array.Empty<string>())
            {
                var a = SidLocationView.Find(id);
                if (a == null) { Debug.LogWarning("location view: no handler for the action '" + id + "' (" + v.title + ")"); continue; }
                float w = Mathf.Clamp(70 + a.label.Length * 9f, 120, 240);
                var b = SidDesign.Button(dock, a.label, () => SidLocationView.Run(a), a.primary ? SidDesign.ButtonKind.Primary : SidDesign.ButtonKind.Secondary, w, a.icon?.Invoke(), height: h);
                Actions.Add((b, a));
            }
            ExitButton = SidDesign.Button(dock, houseExit ? "Exit house" : "Exit", () => SidLocationView.Leave(),
                SidDesign.ButtonKind.Secondary, houseExit ? 184 : 118, SidDesign.LeaveIcon,
                name: "Exit location", height: h, type: SidDesign.Type.LargeBodyBold);
            LayoutRebuilder.ForceRebuildLayoutImmediate(dock);
            dock.SetAsLastSibling();

            // the place and what to do here, as you come in
            if (v && !string.IsNullOrEmpty(v.title) && SidHUD.I)
                SidHUD.I.Toast(string.IsNullOrEmpty(v.hint) ? v.title : v.title + "  \u00b7  " + v.hint, v.accent, 3.5f);
            if (v) SidSummer.HomeTips(v.home);          // (your own home, after the tour: a word about the bed, then the garden)
        }

        // ---------------------------------------------------------------- the markers
        const float MarkerH = 44, MarkerTail = 11, MarkerBadge = 30;

        void BuildMarkers(SidLocationView v)
        {
            if (v.markers == null || v.markers.Length == 0) return;
            markerRoot = SidUI.New("Location markers", root); markerRoot.Fill();
            markerRoot.SetAsFirstSibling();          // (under the hover bubble and the corner buttons)
            for (int i = 0; i < v.markers.Length; i++)
            {
                var it = v.markers[i]; var look = SidLocationView.LookOf(it);
                if (!it || look == null) { if (it) Debug.LogWarning("location view: no marker look for " + it.kind + " '" + it.id + "' (" + v.title + ")"); continue; }
                var m = new Marker { index = i, it = it, look = look };
                m.rt = SidUI.New("Marker " + it.id, markerRoot);
                m.rt.anchorMin = m.rt.anchorMax = new Vector2(0.5f, 0.5f); m.rt.pivot = new Vector2(0.5f, 0);
                // the tail (a navy triangle with the fill's inside it, as the hover bubble's), the body, the badge, the name
                var tailEdge = SidUI.Icon(m.rt, SidDesign.BubbleTail, SidDesign.Strokes, 24);
                tailEdge.rectTransform.anchorMin = tailEdge.rectTransform.anchorMax = new Vector2(0.5f, 0); tailEdge.rectTransform.pivot = new Vector2(0.5f, 0);
                tailEdge.rectTransform.sizeDelta = new Vector2(24, 15); tailEdge.rectTransform.anchoredPosition = Vector2.zero; tailEdge.preserveAspect = false;
                var edge = SidUI.Panel(m.rt, SidDesign.Strokes, SidUI.RoundLg, "Edge");
                var body = (RectTransform)edge.transform; body.Place(Vector2.zero, Vector2.one, new Vector2(0, MarkerTail), Vector2.zero);
                m.inside = SidUI.Panel(body, SidDesign.Background1, SidUI.RoundLg, "Inside"); m.inside.raycastTarget = false;
                ((RectTransform)m.inside.transform).Fill(2);
                m.tail = SidUI.Icon(m.rt, SidDesign.BubbleTail, SidDesign.Background1, 18);
                m.tail.rectTransform.anchorMin = m.tail.rectTransform.anchorMax = new Vector2(0.5f, 0); m.tail.rectTransform.pivot = new Vector2(0.5f, 0);
                m.tail.rectTransform.sizeDelta = new Vector2(18, 11); m.tail.rectTransform.anchoredPosition = new Vector2(0, 3.2f); m.tail.preserveAspect = false;
                m.badge = SidUI.Panel(body, look.color, SidUI.Circle, "Badge"); m.badge.raycastTarget = false;
                ((RectTransform)m.badge.transform).At(new Vector2(0, 0.5f), new Vector2(7, 0), new Vector2(MarkerBadge, MarkerBadge));
                m.icon = SidUI.Icon(m.badge.transform, look.icon, Color.white, MarkerBadge - 10);
                m.icon.rectTransform.anchorMin = m.icon.rectTransform.anchorMax = m.icon.rectTransform.pivot = new Vector2(0.5f, 0.5f); m.icon.rectTransform.anchoredPosition = Vector2.zero;
                m.icon.enabled = look.icon;
                m.text = SidDesign.Label(body, look.label ?? it.label, SidDesign.Type.BodyBold, SidDesign.FontColor, TextAnchor.MiddleLeft, "Name");
                m.text.horizontalOverflow = HorizontalWrapMode.Overflow;
                float left = 7 + MarkerBadge + 8;
                m.text.rectTransform.Place(Vector2.zero, Vector2.one, new Vector2(left, 0), new Vector2(-14, 0));
                m.rt.sizeDelta = new Vector2(Mathf.Ceil(left + m.text.preferredWidth + 16), MarkerH + MarkerTail);
                m.button = m.rt.gameObject.AddComponent<Button>();
                m.button.transition = Selectable.Transition.None; m.button.targetGraphic = edge;
                m.button.navigation = new Navigation { mode = Navigation.Mode.None };
                var target = it;
                m.button.onClick.AddListener(() => { SidAudio.Click(); SidLocationView.Use(target); });
                Paint(m);
                Markers.Add(m);
            }
        }

        /// <summary>A marker at rest (cream, its badge in its colour) or lit (its colour all over, white ink).</summary>
        static void Paint(Marker m)
        {
            float k = Mathf.SmoothStep(0, 1, m.lit);
            var fill = Color.Lerp(SidDesign.Background1, m.look.color, k);
            m.inside.color = fill; m.tail.color = fill;
            m.badge.color = Color.Lerp(m.look.color, Color.white, k);
            m.icon.color = Color.Lerp(Color.white, m.look.color, k);
            m.text.color = Color.Lerp(SidDesign.FontColor, Color.white, k);
            m.rt.localScale = Vector3.one * Mathf.Lerp(1f, 1.08f, k);
        }

        /// <summary>Keeps the markers over their things, and lights the one the pointer is on (itself, or anything
        /// in the room that belongs to it) or that you are walking up to.</summary>
        void UpdateMarkers(SidLocationView v, bool playing, Camera cam, SidPlayer pl, SidInteractable hover)
        {
            if (!markerRoot) return;
            bool show = playing && cam;
            if (markerRoot.gameObject.activeSelf != show) markerRoot.gameObject.SetActive(show);
            if (!show) return;
            bool testing = pl && pl.Click.TestPointer.HasValue;
            bool input = SidGame.I && SidGame.I.CanUseGameplayInput && SidPov.Click;
            foreach (var m in Markers)
            {
                var sp = cam.WorldToScreenPoint(v.MarkerWorld(m.index));
                bool there = m.it && m.it.isActiveAndEnabled && sp.z > 0;
                if (m.rt.gameObject.activeSelf != there) m.rt.gameObject.SetActive(there);
                if (!there) continue;
                RectTransformUtility.ScreenPointToLocalPointInRectangle(root, sp, null, out var lp);
                m.rt.anchoredPosition = lp;
                bool usable = input && !m.it.occupied && m.it.Available;
                if (m.button.interactable != usable) m.button.interactable = usable;
                bool over = !testing && RectTransformUtility.RectangleContainsScreenPoint(m.rt, Input.mousePosition, null);
                m.wantLit = usable && (hover == m.it || over || (pl && pl.Click.Using == m.it));
                float lit = Mathf.MoveTowards(m.lit, m.wantLit ? 1 : 0, Time.unscaledDeltaTime * 9f);
                if (!Mathf.Approximately(lit, m.lit)) { m.lit = lit; Paint(m); }
            }
        }

        // ---------------------------------------------------------------- the bubble
        void BuildBubble()
        {
            bubble = SidUI.New("Hover bubble", root);
            bubble.anchorMin = bubble.anchorMax = new Vector2(0.5f, 0.5f); bubble.pivot = new Vector2(0.5f, 0);
            bubble.sizeDelta = new Vector2(140, 70);
            bubbleGroup = bubble.gameObject.AddComponent<CanvasGroup>(); bubbleGroup.blocksRaycasts = false; bubbleGroup.interactable = false;
            // the tail: a navy triangle with a cream one inside it, so the stroke runs round it
            var tailEdge = SidUI.Icon(bubble, SidDesign.BubbleTail, SidDesign.Strokes, 28);
            tailEdge.rectTransform.anchorMin = tailEdge.rectTransform.anchorMax = new Vector2(0.5f, 0); tailEdge.rectTransform.pivot = new Vector2(0.5f, 0);
            tailEdge.rectTransform.sizeDelta = new Vector2(28, 17); tailEdge.rectTransform.anchoredPosition = new Vector2(0, 0); tailEdge.preserveAspect = false;
            var edge = SidUI.Panel(bubble, SidDesign.Strokes, SidUI.RoundLg, "Edge"); edge.raycastTarget = false;
            bubbleBody = (RectTransform)edge.transform;
            bubbleBody.Place(Vector2.zero, Vector2.one, new Vector2(0, 14), Vector2.zero);
            var fill = SidUI.Panel(bubbleBody, SidDesign.Background1, SidUI.RoundLg, "Inside"); fill.raycastTarget = false;
            ((RectTransform)fill.transform).Fill(2);
            var tail = SidUI.Icon(bubble, SidDesign.BubbleTail, SidDesign.Background1, 22);
            tail.rectTransform.anchorMin = tail.rectTransform.anchorMax = new Vector2(0.5f, 0); tail.rectTransform.pivot = new Vector2(0.5f, 0);
            tail.rectTransform.sizeDelta = new Vector2(22, 13); tail.rectTransform.anchoredPosition = new Vector2(0, 3.2f); tail.preserveAspect = false;
            bubbleIcon = SidUI.Icon(bubbleBody, null, Color.white, 34);
            bubbleIcon.rectTransform.anchorMin = bubbleIcon.rectTransform.anchorMax = new Vector2(0, 0.5f); bubbleIcon.rectTransform.pivot = new Vector2(0, 0.5f);
            bubbleIcon.rectTransform.anchoredPosition = new Vector2(12, 0);
            bubbleText = SidDesign.Label(bubbleBody, "", SidDesign.Type.LargeBodyBold, SidDesign.FontColor, TextAnchor.MiddleLeft, "Verb");
            bubbleText.horizontalOverflow = HorizontalWrapMode.Overflow; bubbleText.fontSize = 20;
            bubble.gameObject.SetActive(false);
        }

        static Sprite IconFor(SidInteractable it, SidLocationView.MarkerLook look)
        {
            if (look != null) return look.icon;
            switch (it.kind)
            {
                case SidKind.Arcade: return SidArcadeArt.Emoji("joystick");
                case SidKind.Door: return SidDesign.LeaveIcon;
                default: return null;
            }
        }

        void ShowBubble(SidInteractable it, Camera cam)
        {
            // (a thing that wears a marker is named by it; the bubble says what a click on its fixture does, by the pointer)
            var look = SidLocationView.LookOf(it);
            if (it != bubbleFor)
            {
                bubbleFor = it; bubbleAt = Time.unscaledTime;
                var icon = IconFor(it, look);
                bubbleIcon.sprite = icon; bubbleIcon.enabled = icon;
                bubbleIcon.color = look != null ? look.color : it.kind == SidKind.Door ? SidDesign.FontColor : Color.white;
                bubbleText.text = look != null ? it.Prompt : string.IsNullOrEmpty(it.verb) || it.verb == "Use" ? it.Prompt : it.verb;
                float iw = icon ? 34 + 8 : 0;
                float w = Mathf.Ceil(14 + iw + bubbleText.preferredWidth + 18);
                bubble.sizeDelta = new Vector2(w, 64);
                bubbleText.rectTransform.Place(Vector2.zero, Vector2.one, new Vector2(14 + iw, 0), new Vector2(-14, 0));
            }
            Vector3 sp;
            if (look != null)
            {
                var pl = SidPlayer.I;
                Vector2 pointer = pl && pl.Click.TestPointer.HasValue ? pl.Click.TestPointer.Value : (Vector2)Input.mousePosition;
                sp = new Vector3(pointer.x, pointer.y + 14f * root.lossyScale.y, 1);
            }
            else sp = cam.WorldToScreenPoint(SidClickProxy.BubblePoint(it));
            if (sp.z <= 0) { bubbleAlpha = 0; return; }
            RectTransformUtility.ScreenPointToLocalPointInRectangle(root, sp, null, out var lp);
            float t = Time.unscaledTime - bubbleAt;
            float bob = look != null || (SidSave.Settings != null && SidSave.Settings.reduceMotion) ? 0 : Mathf.Sin(Time.unscaledTime * 3.2f) * 3f;
            if (look != null)
            {
                // (by the pointer, kept on the screen)
                float half = root.rect.width * 0.5f - bubble.sizeDelta.x * 0.5f - 8, topY = root.rect.height * 0.5f - bubble.sizeDelta.y - 14;
                lp = new Vector2(Mathf.Clamp(lp.x, -half, half), Mathf.Min(lp.y, topY));
            }
            bubble.anchoredPosition = lp + new Vector2(0, 6 + bob);
            // a little pop as it appears
            float pop = Mathf.Clamp01(t / 0.16f);
            bubble.localScale = Vector3.one * Mathf.Lerp(0.82f, 1f, 1 - (1 - pop) * (1 - pop));
            bubbleAlpha = 1;
        }

        // ---------------------------------------------------------------- frame
        void LateUpdate()
        {
            var v = SidLocationView.Active; var g = SidGame.I;
            // Guest interiors can have a front door without a fixed location camera.
            var houseExit = v ? (v.home != null ? v.exit : null) : SidHouseSecurity.CurrentExit;
            if (v != built || houseExit != builtHouseExit) Build(v, houseExit);
            var exit = v ? v.exit : houseExit;
            bool playing = (v || houseExit) && g && g.Mode == SidGame.GameMode.Play;
            if (dock && dock.gameObject.activeSelf != playing) dock.gameObject.SetActive(playing);
            if (ExitButton) ExitButton.interactable = exit && SidTutorial.Allows(exit);
            foreach (var entry in Actions) entry.button.interactable = SidTutorial.AllowsAction(entry.action.id);
            if (dockGroup && playing)
            {
                // quiet until the pointer comes near it
                bool near = RectTransformUtility.RectangleContainsScreenPoint(dock, Input.mousePosition, null);
                dockGroup.alpha = Mathf.MoveTowards(dockGroup.alpha, near ? 1f : QuietAlpha, Time.unscaledDeltaTime * 6f);
            }

            // the bubble over what the pointer is on
            var pl = SidPlayer.I; var cam = SidCamera.I ? SidCamera.I.cam : Camera.main;
            var hover = playing && v && pl && cam && g.CanUseGameplayInput && SidPov.Click && !pl.IsSeated ? pl.Click.Hover : null;
            UpdateMarkers(v, playing, cam, pl, hover);
            if (hover && hover != houseExit) ShowBubble(hover, cam);
            else { bubbleAlpha = 0; bubbleFor = null; }
            float a = Mathf.MoveTowards(bubbleGroup.alpha, bubbleAlpha, Time.unscaledDeltaTime * (bubbleAlpha > 0 ? 12f : 8f));
            bubbleGroup.alpha = a;
            bool on = a > 0.01f;
            if (bubble.gameObject.activeSelf != on) bubble.gameObject.SetActive(on);
        }
    }
}
