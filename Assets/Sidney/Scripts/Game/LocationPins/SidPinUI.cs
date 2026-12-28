using System;
using UnityEngine;
using UnityEngine.UI;

namespace SidneyHarbor.Game
{
    /// <summary>Shared pin, introduction and options artwork in HUD canvas units.</summary>
    internal static class SidPinUI
    {
        internal static readonly Color Ink = SidUI.Hex("#2D4361"), Paper = SidUI.Hex("#FEF7EE"),
            Blue = SidUI.Hex("#186DD9"), Green = SidUI.Hex("#3E967E"),
            Ice = SidUI.Hex("#E8F1FC"), Mint = SidUI.Hex("#EEF9F6");
        internal static readonly Vector2 Bottom = new Vector2(.5f, 0);
        static readonly Vector2 Left = new Vector2(0, .5f), Right = new Vector2(1, .5f), Top = new Vector2(0, 1);

        static Image Box(Transform parent, string name, Color color, float radius = 12)
        {
            var image = SidUI.Panel(parent, color, radius > 16 ? SidUI.RoundLg : SidUI.Round, name);
            image.pixelsPerUnitMultiplier = (radius > 16 ? 40f : 16f) / radius;
            image.raycastTarget = false;
            return image;
        }

        static Text Label(Transform parent, string copy, int size, Font font, Color ink, TextAnchor align = TextAnchor.MiddleLeft)
        {
            var text = SidUI.Label(parent, copy, size, font, ink, align);
            text.horizontalOverflow = HorizontalWrapMode.Overflow;
            return text;
        }

        // The stepped plus from the reference's 10 x 10 glyph.
        static Sprite plus;
        internal static Image Plus(Transform parent, Color ink)
        {
            if (!plus)
            {
                var tex = new Texture2D(10, 10, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
                int[] inset = { 4, 3, 3, 1, 0, 0, 1, 3, 3, 4 };
                for (int y = 0; y < 10; y++)
                    for (int x = 0; x < 10; x++) tex.SetPixel(x, y, x >= inset[y] && x < 10 - inset[y] ? Color.white : Color.clear);
                tex.Apply();
                plus = Sprite.Create(tex, new Rect(0, 0, 10, 10), Vector2.one * .5f);
            }
            return SidUI.Icon(parent, plus, ink, 15);
        }

        static PinButton Button(Image image, Action run)
        {
            image.raycastTarget = true;
            var b = image.gameObject.AddComponent<PinButton>();
            b.targetGraphic = image;
            b.transition = Selectable.Transition.None;
            b.navigation = new Navigation { mode = Navigation.Mode.None };
            b.onClick.AddListener(() => { SidAudio.Click(); run(); });
            return b;
        }

        internal sealed class Pin
        {
            internal readonly SidLocationOptions data;
            internal readonly RectTransform rt;
            internal readonly PinButton button;
            internal readonly CanvasGroup group;
            readonly Text text;
            internal bool Shown => rt && rt.gameObject.activeInHierarchy && visible;
            internal Vector2 position;
            internal bool visible, hover;
            readonly Image edge, face, tail, mark;
            readonly CanvasGroup tag;
            readonly float width;
            readonly Color fill, light;
            float expanded;

            internal Pin(Transform parent, SidLocationOptions data, Action<Pin> select)
            {
                this.data = data;
                fill = data.job ? Green : Blue; light = data.job ? Mint : Ice;
                rt = SidUI.New(data.title, parent).At(Vector2.one * .5f, Vector2.zero, new Vector2(40, 50));
                rt.pivot = Bottom;
                group = rt.gameObject.AddComponent<CanvasGroup>();
                tail = SidUI.Icon(rt, SidDesign.BubbleTail, light, 12);
                tail.preserveAspect = false;
                tail.rectTransform.At(Bottom, Vector2.zero, new Vector2(12, 8));
                edge = Box(rt, "Edge", light);
                edge.rectTransform.Place(Vector2.zero, Vector2.one, Vector2.up * 7, Vector2.zero);
                face = Box(edge.transform, "Face", fill, 10);
                face.rectTransform.Place(Vector2.zero, Vector2.one, new Vector2(2, 5), new Vector2(-2, -2));
                mark = Plus(face.transform, light);
                mark.rectTransform.At(Left, new Vector2(10.5f, 0), new Vector2(15, 15));
                text = Label(face.transform, data.label, 20, SidDesign.SecondaryBold, Ink);
                SidUI.OneLine(text, 358, 33);
                width = Mathf.Ceil(text.preferredWidth) + 54;
                var clip = SidUI.New("Reveal", face.transform);
                clip.Place(Vector2.zero, Vector2.one, new Vector2(36, 0), Vector2.zero);
                clip.gameObject.AddComponent<RectMask2D>();
                text.transform.SetParent(clip, false);
                text.rectTransform.Fill();
                if (data.external)
                {
                    var badge = Box(rt, "External Link", fill, 8);
                    badge.rectTransform.At(Bottom, new Vector2(0, 54), new Vector2(142, 30));
                    tag = badge.gameObject.AddComponent<CanvasGroup>();
                    var caption = Label(badge.transform, "External Link", 16, SidDesign.SecondaryBold, Color.white, TextAnchor.MiddleCenter);
                    SidUI.OneLine(caption, 134, 28).rectTransform.Fill();
                }
                if (select == null) { group.blocksRaycasts = false; return; }
                button = Button(edge, () => select(this));
                edge.raycastPadding = new Vector4(-8, -14, -8, -8);
            }

            internal void Draw(bool active, float dt)
            {
                expanded = Mathf.MoveTowards(expanded, hover || active ? 1 : 0, dt / .26f);
                float t = 1 - Mathf.Pow(1 - expanded, 3);
                rt.sizeDelta = new Vector2(Mathf.Lerp(40, width, t), 50);
                edge.color = tail.color = Color.Lerp(light, Ink, t);
                face.color = active ? fill : Color.Lerp(fill, Paper, t);
                mark.color = active ? Color.white : Color.Lerp(light, fill, t);
                text.color = active ? Color.white : Ink;
                text.canvasRenderer.SetAlpha(Mathf.SmoothStep(0, 1, expanded));
                if (tag) tag.alpha = expanded;
                edge.rectTransform.offsetMax = button && button.Down ? Vector2.down * 2 : Vector2.zero;      // (a pin that is only drawn has no button)
            }
        }

        static RectTransform Card(Transform parent, string name, float w, float h, bool interactive)
        {
            var edge = Box(parent, name, Ink, 32);
            edge.raycastTarget = interactive;
            edge.rectTransform.At(Bottom, Vector2.zero, new Vector2(w, h));
            var face = Box(edge.transform, "Paper", Paper, 32);
            face.rectTransform.Place(Vector2.zero, Vector2.one, Vector2.up * 6, Vector2.zero);
            return face.rectTransform;
        }

        internal static RectTransform Banner(Transform parent, out RectTransform icon)
        {
            const string copy = "Hover to see the action or click to interact.";
            var card = Card(parent, "Pin introduction", 620, 102, false);
            var tile = Box(card, "Tile", SidUI.Hex("#74A7E8"), 24);
            tile.rectTransform.At(Left, new Vector2(8, 0), new Vector2(80, 80));
            icon = new Pin(tile.transform, new SidLocationOptions(Vector3.zero, "", ""), null).rt;
            var label = Label(card, copy, 24, SidDesign.PrimaryMedium, SidUI.Hex("#1B283A"));
            SidUI.OneLine(label, 530, 60);
            label.rectTransform.Place(Vector2.zero, Vector2.one, new Vector2(104, 0), Vector2.zero);
            var root = (RectTransform)card.parent;
            root.sizeDelta = new Vector2(136 + label.preferredWidth, 102);
            return root;
        }

        /// <summary>How wide <see cref="Shortcut"/> makes its button for a caption (24 px Sour Gummy, 16 px each side).</summary>
        internal static float ShortcutWidth(string caption) => caption.Length > 5 ? 160 : 108;

        /// <summary>The white corner button of a room or a sheet ("Exit", "Exit house", "Close"): its caption centred.  Esc
        /// does the same thing, and the button no longer says so (SH-079).</summary>
        internal static Button Shortcut(Transform parent, string caption, Action run)
        {
            float width = ShortcutWidth(caption);
            var face = Box(parent, caption, Color.white, 20);
            face.rectTransform.At(Bottom, Vector2.zero, new Vector2(width, 60)).Size(width, 60);
            var label = Label(face.transform, caption, 24, SidDesign.PrimaryMedium, Ink, TextAnchor.MiddleCenter);
            SidUI.OneLine(label, width - 32, 50).rectTransform.Place(Vector2.zero, Vector2.one, new Vector2(16, 0), new Vector2(-16, 0));
            var button = Button(face, run);
            button.transition = Selectable.Transition.ColorTint;
            return button;
        }

        internal static RectTransform Sheet(Transform parent, SidLocationOptions data, Action<int> choose, Action close)
        {
            var card = Card(parent, data.title + " options", 540, 230 + data.choices.Length * 73, true);
            var tile = Box(card, "Tile", data.job ? Mint : Ice, 10);
            tile.rectTransform.At(Top, new Vector2(24, -35), new Vector2(36, 36));
            var inside = Box(tile.transform, "Face", data.job ? Green : Blue, 8);
            inside.rectTransform.Fill(2);
            Plus(inside.transform, tile.color).rectTransform.At(Vector2.one * .5f, Vector2.zero, new Vector2(14, 14));
            var title = Label(card, data.title, 32, SidDesign.PrimaryMedium, Ink);
            SidUI.OneLine(title, 438, 40).rectTransform.At(Top, new Vector2(78, -30), new Vector2(438, 38));
            var caption = Label(card, data.external ? "This opens in a new browser tab" : "Select one of the options below",
                16, SidDesign.SecondaryMedium, SidUI.Hex("#576981"));
            SidUI.OneLine(caption, 438, 26).rectTransform.At(Top, new Vector2(78, -68), new Vector2(438, 24));
            for (int i = 0; i < data.choices.Length; i++)
            {
                int index = i;
                var edge = Box(card, "Option " + i, Ink, 20);
                edge.rectTransform.At(Top, new Vector2(24, -124 - i * 73), new Vector2(492, 57));
                var face = Box(edge.transform, "Face", i == 0 ? Blue : Paper, 18);
                var ink = i == 0 ? Color.white : Ink;
                var label = Label(face.transform, data.choices[i].label, 20, SidDesign.SecondaryBold, ink);
                SidUI.OneLine(label, 398, 42).rectTransform.At(Left, new Vector2(24, 0), new Vector2(398, 44));
                var arrow = SidSettingsUI.Icon(face.transform, "arrow", ink);
                arrow.At(Right, new Vector2(-24, 0), new Vector2(20, 20));
                if (data.external) arrow.localRotation = Quaternion.Euler(0, 0, 45);
                var b = Button(edge, () => choose(index));
                b.Primary = i == 0;
                b.Face = face;
                b.Paint();
            }
            ((RectTransform)Shortcut(card, "Close", close).transform).At(Vector2.zero, new Vector2(24, 24), new Vector2(ShortcutWidth("Close"), 60));
            return (RectTransform)card.parent;
        }
    }

    internal sealed class PinButton : Button
    {
        internal bool Over => IsHighlighted() || Down;
        internal bool Down => IsPressed();
        internal Image Face;
        internal bool Primary;

        internal void Paint()
        {
            if (!Face) return;
            Face.rectTransform.Place(Vector2.zero, Vector2.one, new Vector2(2, Down ? 4 : 7), new Vector2(-2, Down ? -5 : -2));
            Face.color = Primary ? (Over ? SidUI.Hex("#468AE1") : SidPinUI.Blue) : (Over ? SidUI.Hex("#FCEEDC") : SidPinUI.Paper);
        }

        protected override void DoStateTransition(SelectionState state, bool instant)
        {
            base.DoStateTransition(state, instant);
            Paint();
        }
    }
}
