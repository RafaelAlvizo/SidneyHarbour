using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace SidneyHarbor.Game
{
    /// <summary>Camera-specific controls and hover bubbles. SidLocationPins handles the shared room actions.</summary>
    public sealed class SidLocationHud : MonoBehaviour
    {
        internal static SidLocationHud I;
        RectTransform root, dock, bubble;
        /// <summary>Everything this HUD draws (Summer's tutorial puts it away while her slides show).</summary>
        internal RectTransform Root => root;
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

        internal SidLocationPins Pins { get; private set; }

        public static void Create(RectTransform hud)
        {
            if (I) return;
            var r = SidUI.New("Location view", hud); r.Fill();
            I = r.gameObject.AddComponent<SidLocationHud>();
            I.root = r;
            I.BuildBubble();
            I.Pins = r.gameObject.AddComponent<SidLocationPins>();
        }

        void OnDestroy() { if (I == this) I = null; }

        // ---------------------------------------------------------------- the corner buttons
        /// <summary>How much the corner buttons show while the pointer is elsewhere (1 over them).</summary>
        const float QuietAlpha = 0.9f;
        CanvasGroup dockGroup;

        void Build(SidLocationView v, SidInteractable houseExit)
        {
            if (dock) Destroy(dock.gameObject);
            dock = null; dockGroup = null; ExitButton = null; Actions.Clear();
            built = v;
            builtHouseExit = houseExit;
            if (!v && !houseExit) return;
            dock = SidUI.New("Location buttons", root);
            dock.anchorMin = dock.anchorMax = dock.pivot = new Vector2(1, 0); dock.anchoredPosition = SidHUD.CornerButton;      // beside the HUD's Phone tile, on its row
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
            ExitButton = SidPinUI.Shortcut(dock, houseExit ? "Exit house" : "Exit", () => SidLocationView.Leave());
            ExitButton.name = "Exit location";
            LayoutRebuilder.ForceRebuildLayoutImmediate(dock);
            dock.SetAsLastSibling();

            // the place and what to do here, as you come in
            if (v && !string.IsNullOrEmpty(v.title) && SidHUD.I && !SidTutorial.Active)      // (on the tour Summer says where we are)
                SidHUD.I.Toast(string.IsNullOrEmpty(v.hint) ? v.title : v.title + "  \u00b7  " + v.hint, v.accent, 3.5f);
            if (v) SidSummer.HomeTips(v.home);          // (your own home, after the tour: a word about the bed, then the garden)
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
            bool playing = (v || houseExit) && g && g.Mode == SidGame.GameMode.Play && !SidTheater.Watching;
            if (dock && dock.gameObject.activeSelf != playing) dock.gameObject.SetActive(playing);
            if (ExitButton) ExitButton.interactable = exit && SidTutorial.Allows(exit);
            foreach (var entry in Actions)
            {
                entry.button.interactable = SidTutorial.AllowsAction(entry.action.id);
                bool shown = entry.action.shown == null || entry.action.shown();
                if (entry.button.gameObject.activeSelf != shown) entry.button.gameObject.SetActive(shown);
            }
            if (dockGroup && playing)
            {
                // quiet until the pointer comes near it
                bool near = RectTransformUtility.RectangleContainsScreenPoint(dock, Input.mousePosition, null);
                dockGroup.alpha = Mathf.MoveTowards(dockGroup.alpha, near ? 1f : QuietAlpha, Time.unscaledDeltaTime * 6f);
            }

            // the bubble over what the pointer is on
            var pl = SidPlayer.I; var cam = SidCamera.I ? SidCamera.I.cam : Camera.main;
            var hover = playing && v && pl && cam && g.CanUseGameplayInput && SidPov.Click && !pl.IsSeated ? pl.Click.Hover : null;
            if (SidLocationPins.Open) hover = null;
            if (hover && hover != houseExit) ShowBubble(hover, cam);
            else { bubbleAlpha = 0; bubbleFor = null; }
            float a = Mathf.MoveTowards(bubbleGroup.alpha, bubbleAlpha, Time.unscaledDeltaTime * (bubbleAlpha > 0 ? 12f : 8f));
            bubbleGroup.alpha = a;
            bool on = a > 0.01f;
            if (bubble.gameObject.activeSelf != on) bubble.gameObject.SetActive(on);
        }
    }
}
