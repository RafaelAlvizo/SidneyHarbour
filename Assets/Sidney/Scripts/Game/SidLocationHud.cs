using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace SidneyHarbor.Game
{
    /// <summary>The interface of a location's fixed view (SidLocationView), on the HUD (so it hides with it while a
    /// window, a dialogue or an arcade screen is up):
    /// * the location bar, bottom centre: the place's badge and name, a one-line hint of what to do, its action
    ///   buttons and Exit (back out to the street);
    /// * a speech bubble over the thing the pointer is on (a machine: "Play"), in place of the pointer's name tag.
    /// Built from SidDesign (the Sidney Harbour interface guide).</summary>
    public sealed class SidLocationHud : MonoBehaviour
    {
        internal static SidLocationHud I;
        RectTransform root, dock, bubble;
        CanvasGroup bubbleGroup;
        Image bubbleIcon; Text bubbleText; RectTransform bubbleBody;
        SidLocationView built;
        SidInteractable bubbleFor;
        float bubbleAlpha, bubbleAt;
        internal Button ExitButton { get; private set; }
        internal readonly List<(Button button, SidLocationView.LocationAction action)> Actions = new List<(Button, SidLocationView.LocationAction)>();
        /// <summary>The bar and the bubble as they are on screen (tests).</summary>
        internal RectTransform Dock => dock;
        internal bool BubbleShown => bubble && bubble.gameObject.activeSelf && bubbleAlpha > 0.5f;
        internal string BubbleText => bubbleText ? bubbleText.text : "";
        internal SidInteractable BubbleFor => bubbleFor;

        public static void Create(RectTransform hud)
        {
            if (I) return;
            var r = SidUI.New("Location view", hud); r.Fill();
            I = r.gameObject.AddComponent<SidLocationHud>();
            I.root = r;
            I.BuildBubble();
        }

        void OnDestroy() { if (I == this) I = null; }

        // ---------------------------------------------------------------- the bar
        void Build(SidLocationView v)
        {
            if (dock) Destroy(dock.gameObject);
            dock = null; ExitButton = null; Actions.Clear();
            built = v;
            if (!v) return;
            var edge = SidUI.Panel(root, SidDesign.Strokes, SidUI.RoundLg, "Location bar", true);
            dock = (RectTransform)edge.transform;
            dock.anchorMin = dock.anchorMax = new Vector2(0.5f, 0); dock.pivot = new Vector2(0.5f, 0); dock.anchoredPosition = new Vector2(0, 22);
            foreach (Transform c in dock) c.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;      // (its shadow)
            var fill = SidUI.Panel(dock, SidDesign.Background1, SidUI.RoundLg, "Inside");
            ((RectTransform)fill.transform).Fill(2);
            fill.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
            var row = dock.gameObject.AddComponent<HorizontalLayoutGroup>();
            row.padding = new RectOffset(16, 18, 14, 16); row.spacing = 14; row.childAlignment = TextAnchor.MiddleLeft;
            row.childControlWidth = row.childControlHeight = true; row.childForceExpandWidth = row.childForceExpandHeight = false;
            var fit = dock.gameObject.AddComponent<ContentSizeFitter>();
            fit.horizontalFit = fit.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            // the badge and the name, with what to do here
            var badge = SidUI.Panel(dock, v.accent, SidUI.Circle, "Badge");
            ((RectTransform)badge.transform).Size(62, 62);
            var em = string.IsNullOrEmpty(v.emoji) ? null : SidArcadeArt.Emoji(v.emoji);
            if (em)
            {
                var icon = SidUI.Icon(badge.transform, em, Color.white, 40);
                icon.rectTransform.anchorMin = icon.rectTransform.anchorMax = new Vector2(0.5f, 0.5f); icon.rectTransform.anchoredPosition = Vector2.zero;
            }
            var words = SidUI.VStack(dock, 0, 0, TextAnchor.MiddleLeft, false);
            words.name = "Name";
            var title = SidDesign.Label(words, v.title, SidDesign.Type.H3, SidDesign.FontColor, TextAnchor.MiddleLeft, "Title");
            title.horizontalOverflow = HorizontalWrapMode.Overflow; title.fontSize = 30;
            if (!string.IsNullOrEmpty(v.hint))
            {
                var hint = SidDesign.Label(words, v.hint, SidDesign.Type.LargeBody, SidDesign.FontSoft, TextAnchor.MiddleLeft, "Hint");
                hint.horizontalOverflow = HorizontalWrapMode.Overflow;
            }
            // a hairline between the name and the buttons
            var rule = SidUI.Panel(dock, new Color(SidDesign.Strokes.r, SidDesign.Strokes.g, SidDesign.Strokes.b, 0.22f), null, "Rule");
            rule.sprite = null; rule.raycastTarget = false; ((RectTransform)rule.transform).Size(2, 52);
            ((RectTransform)rule.transform).GetComponent<LayoutElement>().flexibleHeight = 0;

            foreach (var id in v.actions)
            {
                var a = SidLocationView.Find(id);
                if (a == null) { Debug.LogWarning("location view: no handler for the action '" + id + "' (" + v.title + ")"); continue; }
                float w = Mathf.Clamp(96 + a.label.Length * 10.5f, 170, 300);
                var b = SidDesign.Button(dock, a.label, () => SidLocationView.Run(a), a.primary ? SidDesign.ButtonKind.Primary : SidDesign.ButtonKind.Secondary, w, a.icon?.Invoke());
                Actions.Add((b, a));
            }
            ExitButton = SidDesign.Button(dock, "Exit", () => SidLocationView.Leave(), SidDesign.ButtonKind.Secondary, 136, SidDesign.LeaveIcon);
            ExitButton.name = "Button Exit location";
            // (the emoji keep their own colours on a blue button: its ink is white)
            LayoutRebuilder.ForceRebuildLayoutImmediate(dock);
            dock.SetAsLastSibling();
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

        static Sprite IconFor(SidInteractable it)
        {
            switch (it.kind)
            {
                case SidKind.Arcade: return SidArcadeArt.Emoji("joystick");
                case SidKind.Door: return SidDesign.LeaveIcon;
                default: return null;
            }
        }

        void ShowBubble(SidInteractable it, Camera cam)
        {
            if (it != bubbleFor)
            {
                bubbleFor = it; bubbleAt = Time.unscaledTime;
                var icon = IconFor(it);
                bubbleIcon.sprite = icon; bubbleIcon.enabled = icon;
                bubbleIcon.color = it.kind == SidKind.Door ? SidDesign.FontColor : Color.white;
                bubbleText.text = string.IsNullOrEmpty(it.verb) || it.verb == "Use" ? it.Prompt : it.verb;
                float iw = icon ? 34 + 8 : 0;
                float w = Mathf.Ceil(14 + iw + bubbleText.preferredWidth + 18);
                bubble.sizeDelta = new Vector2(w, 64);
                bubbleText.rectTransform.Place(Vector2.zero, Vector2.one, new Vector2(14 + iw, 0), new Vector2(-14, 0));
            }
            var sp = cam.WorldToScreenPoint(SidClickProxy.BubblePoint(it));
            if (sp.z <= 0) { bubbleAlpha = 0; return; }
            RectTransformUtility.ScreenPointToLocalPointInRectangle(root, sp, null, out var lp);
            float t = Time.unscaledTime - bubbleAt;
            float bob = SidSave.Settings != null && SidSave.Settings.reduceMotion ? 0 : Mathf.Sin(Time.unscaledTime * 3.2f) * 3f;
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
            if (v != built) Build(v);
            bool playing = v && g && g.Mode == SidGame.GameMode.Play;
            if (dock && dock.gameObject.activeSelf != playing) dock.gameObject.SetActive(playing);
            if (ExitButton) ExitButton.interactable = v && v.exit;

            // the bubble over what the pointer is on
            var pl = SidPlayer.I; var cam = SidCamera.I ? SidCamera.I.cam : Camera.main;
            var hover = playing && pl && cam && g.CanUseGameplayInput && SidPov.Click && !pl.IsSeated ? pl.Click.Hover : null;
            if (hover) ShowBubble(hover, cam);
            else { bubbleAlpha = 0; bubbleFor = null; }
            float a = Mathf.MoveTowards(bubbleGroup.alpha, bubbleAlpha, Time.unscaledDeltaTime * (bubbleAlpha > 0 ? 12f : 8f));
            bubbleGroup.alpha = a;
            bool on = a > 0.01f;
            if (bubble.gameObject.activeSelf != on) bubble.gameObject.SetActive(on);
        }
    }
}
