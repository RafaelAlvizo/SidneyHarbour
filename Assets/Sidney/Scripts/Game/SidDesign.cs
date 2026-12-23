using System;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;

namespace SidneyHarbor.Game
{
    /// <summary>The Sidney Harbour interface guide ("Documentation Sidney Harbour", drawn at 1920 x 1080, the canvas's own
    /// reference size, so its sizes are used as they are): its colours, its two typefaces and type scale, and its
    /// buttons with their states.  New interface is built from these; the Town Overview controls and building cards were
    /// the first.
    ///
    /// * Type: Sour Gummy for headings (H1 60 bold, H2 40 / H3 32 semibold, Subtitle 1 32 medium), Quicksand for the rest
    ///   (General 24, Large Body 18, Body 16, Small Body 14; bold or medium).  Sour Gummy's static weights were cut from
    ///   the Google Fonts variable font (OFL, Resources/Fonts/SourGummy-OFL.txt).
    /// * Buttons: Primary (blue) and Secondary (cream), 57 high, Body Bold, a navy stroke and lip; the Alt button
    ///   (Background 1, 52 high) gets its stroke on hover.  States: default, hover (a fine dot texture), pressed (the
    ///   face sinks onto its lip), focus (a light-blue ring, from the keyboard), disabled (grey lip, faded text).</summary>
    public static class SidDesign
    {
        // ---------------------------------------------------------------- colours
        public static readonly Color Primary = SidUI.Hex("#2A75D4"), Secondary = SidUI.Hex("#4DBC9D"), Tertiary = SidUI.Hex("#EFAC4F"),
            Background1 = SidUI.Hex("#F7F4E2"), Background2 = SidUI.Hex("#FEF1E2"), Background3 = SidUI.Hex("#E2F3FE"),
            OnPrimary = SidUI.Hex("#4FB2F0"), OnSecondary = SidUI.Hex("#276467"), OnTertiary = SidUI.Hex("#A1662C"),
            FontColor = SidUI.Hex("#2E4563"), Strokes = SidUI.Hex("#2D4361"), Success = SidUI.Hex("#479800"), Error = SidUI.Hex("#D42A2A");
        /// <summary>Secondary text (captions, hints): the font colour, softened.</summary>
        public static readonly Color FontSoft = new Color(0.18f, 0.27f, 0.39f, 0.86f);
        static readonly Color DisabledLip = SidUI.Hex("#8E949C"), AltPressedStroke = SidUI.Hex("#A9B1BC");

        // ---------------------------------------------------------------- type
        public enum Type { H1, H2, H3, Subtitle1, GeneralBold, General, LargeBodyBold, LargeBody, BodyBold, Body, SmallBodyBold, SmallBody }

        static Font gummyMedium, gummySemi, gummyBold, sandMedium, sandSemi, sandBold;
        static Font Load(ref Font cache, string path, Font fallback)
        {
            if (cache) return cache;
            var f = Resources.Load<Font>(path);
            if (f) return cache = f;
            return fallback ? fallback : Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        }
        public static Font PrimaryMedium => Load(ref gummyMedium, "Fonts/SourGummy-Medium", SidUI.Title);
        public static Font PrimarySemiBold => Load(ref gummySemi, "Fonts/SourGummy-SemiBold", SidUI.Title);
        public static Font PrimaryBold => Load(ref gummyBold, "Fonts/SourGummy-Bold", SidUI.Title);
        public static Font SecondaryMedium => Load(ref sandMedium, "Fonts/Quicksand-Medium", SidUI.Body);
        public static Font SecondarySemiBold => Load(ref sandSemi, "Fonts/Quicksand-SemiBold", SidUI.Bold);
        public static Font SecondaryBold => Load(ref sandBold, "Fonts/Quicksand-Bold", SidUI.Bold);

        /// <summary>The size and face of a step of the type scale.</summary>
        public static int SizeOf(Type t, out Font font)
        {
            switch (t)
            {
                case Type.H1: font = PrimaryBold; return 60;
                case Type.H2: font = PrimarySemiBold; return 40;
                case Type.H3: font = PrimarySemiBold; return 32;
                case Type.Subtitle1: font = PrimaryMedium; return 32;
                case Type.GeneralBold: font = SecondaryBold; return 24;
                case Type.General: font = SecondarySemiBold; return 24;
                case Type.LargeBodyBold: font = SecondaryBold; return 18;
                case Type.LargeBody: font = SecondaryMedium; return 18;
                case Type.BodyBold: font = SecondaryBold; return 16;
                case Type.Body: font = SecondaryMedium; return 16;
                case Type.SmallBodyBold: font = SecondaryBold; return 14;
                default: font = SecondaryMedium; return 14;
            }
        }

        /// <summary>A label in a step of the type scale (the font colour unless told otherwise).</summary>
        public static Text Label(Transform parent, string text, Type type, Color? color = null, TextAnchor align = TextAnchor.MiddleLeft, string name = "Label")
        {
            int size = SizeOf(type, out var font);
            var t = SidUI.Label(parent, text, size, font, color ?? FontColor, align, name);
            t.lineSpacing = type == Type.General || type == Type.GeneralBold ? 1.6f : 1.05f;          // (24 / 48: the guide's line height)
            return t;
        }

        // ---------------------------------------------------------------- buttons
        public enum ButtonKind { Primary, Secondary, Alt }
        public const float ButtonHeight = 57f, AltButtonHeight = 52f;
        const float Radius = 16f;

        /// <summary>A button from the guide.  <paramref name="icon"/> sits before the label (or alone, with an empty label);
        /// <paramref name="mirror"/> flips it left to right.  The GameObject is named "Button " + (name ?? label).</summary>
        public static Button Button(Transform parent, string label, Action onClick, ButtonKind kind = ButtonKind.Primary, float width = 0,
            Sprite icon = null, bool mirror = false, string name = null, float height = 0, Type type = Type.BodyBold)
        {
            float h = height > 0 ? height : kind == ButtonKind.Alt ? AltButtonHeight : ButtonHeight;
            var root = SidUI.New("Button " + (name ?? label), parent);
            root.Size(width, h); root.sizeDelta = new Vector2(width > 0 ? width : 160, h);

            // the focus ring, just outside the button
            var ring = SidUI.Panel(root, OnPrimary, Rounded, "Focus");
            ((RectTransform)ring.transform).Place(Vector2.zero, Vector2.one, new Vector2(-4, -4), new Vector2(4, 4));
            ring.raycastTarget = false; ring.enabled = false;
            // the stroke and, under the face, the lip
            var edge = SidUI.Panel(root, Strokes, Rounded, "Edge");
            ((RectTransform)edge.transform).Fill();
            var face = SidUI.Panel(edge.transform, kind == ButtonKind.Primary ? Primary : Background1, Rounded, "Face");
            var fr = ((RectTransform)face.transform).Place(Vector2.zero, Vector2.one, new Vector2(2, 6), new Vector2(-2, -2));
            // the hover / pressed texture, kept inside the face's rounded corners
            face.gameObject.AddComponent<Mask>().showMaskGraphic = true;
            var dots = SidUI.Panel(face.transform, Color.white, Dots, "Dots");
            dots.type = Image.Type.Tiled; dots.raycastTarget = false; dots.enabled = false;
            ((RectTransform)dots.transform).Fill();
            // icon and label, centred
            var row = SidUI.HStack(face.transform, 10, 0, TextAnchor.MiddleCenter);
            row.Fill(); row.GetComponent<HorizontalLayoutGroup>().padding = new RectOffset(12, 12, 0, 0);
            Color ink = kind == ButtonKind.Primary ? Color.white : FontColor;
            Image glyph = null; Text text = null;
            if (icon)
            {
                glyph = SidUI.Icon(row, icon, ink, Mathf.Round(h * 0.44f));
                if (mirror) glyph.transform.localScale = new Vector3(-1, 1, 1);
            }
            if (!string.IsNullOrEmpty(label))
            {
                text = Label(row, label, type, ink, TextAnchor.MiddleCenter);
                text.horizontalOverflow = HorizontalWrapMode.Overflow;
                if (width > 0)
                {
                    text.resizeTextForBestFit = true; text.resizeTextMaxSize = text.fontSize; text.resizeTextMinSize = Mathf.Max(10, text.fontSize * 2 / 3);
                }
            }

            var b = root.gameObject.AddComponent<Button>();
            b.transition = Selectable.Transition.None; b.targetGraphic = face;
            b.navigation = new Navigation { mode = Navigation.Mode.None };      // (the arrow keys belong to the game)
            if (onClick != null) b.onClick.AddListener(() => { SidAudio.Click(); onClick(); });
            var look = root.gameObject.AddComponent<SidDesignButton>();
            look.kind = kind; look.edge = edge; look.face = fr; look.faceImage = face; look.dots = dots; look.ring = ring; look.glyph = glyph; look.text = text;
            look.Refresh(true);
            return b;
        }

        // ---------------------------------------------------------------- panels
        /// <summary>A floating panel: Background 1, a fine navy stroke, a soft shadow.  Returns its inside.</summary>
        public static RectTransform Panel(Transform parent, string name, Color? fill = null)
        {
            var outer = SidUI.Panel(parent, Strokes, SidUI.RoundLg, name, true);
            var inner = SidUI.Panel(outer.transform, fill ?? Background1, SidUI.RoundLg, "Inside");
            ((RectTransform)inner.transform).Fill(2);
            return (RectTransform)outer.transform;
        }

        /// <summary>The Figma "Alternative Button": an action paired with its keyboard key.  A white face (Surface/Default)
        /// raised on a 4 px navy depth (Border/Action), its label in Sour Gummy Medium 24 (Text/On-action-alt) and, on the
        /// right, a 40 x 40 keycap (Text/Body, radius 12) with the key in Quicksand Bold 20.  The label and the "Key" are
        /// children of the root itself (the HUD's prompt is found that way by the fixed room views and the checks).
        /// <see cref="FitAlt"/> sizes it round its label.</summary>
        public static Image AltButton(Transform parent, string name, string label, string key, out Text text, out Text keyText)
        {
            var root = SidUI.Panel(parent, SidPinUI.Ink, Rounded, name);
            var face = SidUI.Panel(root.transform, Color.white, Rounded, "Face"); face.raycastTarget = false;
            ((RectTransform)face.transform).Place(Vector2.zero, Vector2.one, new Vector2(0, 4), Vector2.zero);
            text = SidUI.Label(root.transform, label, 24, PrimaryMedium, SidPinUI.Ink, TextAnchor.MiddleLeft);
            text.horizontalOverflow = HorizontalWrapMode.Overflow; text.verticalOverflow = VerticalWrapMode.Truncate;
            var cap = SidUI.Panel(root.transform, SidPinUI.Ink, SidUI.Round, "Key"); cap.raycastTarget = false;
            cap.pixelsPerUnitMultiplier = 16f / 12f;      // Border Radius/sm-md
            keyText = SidUI.Label(cap.transform, key, 20, SecondaryBold, Color.white, TextAnchor.MiddleCenter);
            keyText.rectTransform.Fill(2); keyText.horizontalOverflow = HorizontalWrapMode.Overflow;
            FitAlt(root.rectTransform, text, keyText);
            return root;
        }

        /// <summary>Sizes an <see cref="AltButton"/> round its label and key (padding 12 / 8, gap 12, max width 760); an
        /// empty key hides the keycap.</summary>
        public static void FitAlt(RectTransform root, Text text, Text keyText, float maxWidth = 760)
        {
            var cap = keyText ? (RectTransform)keyText.transform.parent : null;
            bool key = keyText && !string.IsNullOrEmpty(keyText.text);
            float kw = key ? Mathf.Max(40, Mathf.Ceil(keyText.preferredWidth) + 20) : 0;
            if (cap) { cap.gameObject.SetActive(key); cap.At(new Vector2(1, 0.5f), new Vector2(-8, 2), new Vector2(kw, 40)); }
            text.fontSize = Mathf.RoundToInt(24 * SidUI.Scale);
            float room = maxWidth - 12 - (key ? kw + 20 : 12);
            SidUI.OneLine(text, room, 40, 16);
            float tw = Mathf.Min(room, Mathf.Ceil(text.preferredWidth) + 2);
            text.rectTransform.Place(new Vector2(0, 0), new Vector2(0, 1), new Vector2(12, 4), new Vector2(12 + tw, 0));
            root.sizeDelta = new Vector2(12 + tw + (key ? 12 + kw + 8 : 12), 60);
        }

        /// <summary>A small label card (the hover tip, a speech bubble): a navy stroke round the pins' paper, as the
        /// location pins' own labels.  Its text goes on the root.</summary>
        public static Image Tip(Transform parent, string name)
        {
            var edge = SidUI.Panel(parent, SidPinUI.Ink, Rounded, name);
            var fill = SidUI.Panel(edge.transform, SidPinUI.Paper, Rounded, "Inside"); fill.raycastTarget = false;
            ((RectTransform)fill.transform).Fill(2);
            return edge;
        }

        /// <summary>A card like the pins' option sheet: a navy edge with a 6 px depth under the pins' paper face.
        /// Returns the face (put the content on it).</summary>
        public static RectTransform Card(Transform parent, string name, Color? face = null)
        {
            var edge = SidUI.Panel(parent, SidPinUI.Ink, Rounded, name);
            var inside = SidUI.Panel(edge.transform, face ?? SidPinUI.Paper, Rounded, "Face"); inside.raycastTarget = false;
            ((RectTransform)inside.transform).Place(Vector2.zero, Vector2.one, new Vector2(2, 6), new Vector2(-2, -2));
            return (RectTransform)inside.transform;
        }

        /// <summary>A pop-up card over a dimmed screen, like the location pins' option sheet: the card's navy edge with
        /// its depth under the pins' paper face, a Sour Gummy title (Text/Heading) and a Quicksand subtitle (Text/Caption).
        /// Returns the body to fill; <paramref name="root"/> is the dim (push it on SidWindows).</summary>
        public static RectTransform Modal(string title, out GameObject root, float w = 900, float h = 640, string subtitle = null)
        {
            var dim = SidUI.Panel(SidUI.RootRT, new Color(0.106f, 0.157f, 0.227f, 0.5f), null, "Modal " + title); ((RectTransform)dim.transform).Fill(); dim.sprite = null;
            root = dim.gameObject;
            var card = SidUI.Panel(dim.transform, SidPinUI.Ink, SidUI.RoundLg, "Card");
            var cr = ((RectTransform)card.transform).At(new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(w, h));
            var face = SidUI.Panel(cr, SidPinUI.Paper, SidUI.RoundLg, "Face"); face.raycastTarget = false;
            ((RectTransform)face.transform).Place(Vector2.zero, Vector2.one, new Vector2(2, 8), new Vector2(-2, -2));
            var fit = card.gameObject.AddComponent<SidScreenFit>(); fit.designSize = new Vector2(w, h); fit.Refresh();
            var head = SidUI.Label(cr, title, 46, PrimarySemiBold, SidUI.Hex("#1B283A"), TextAnchor.UpperLeft, "Title");
            ((RectTransform)head.transform).Place(new Vector2(0, 1), new Vector2(1, 1), new Vector2(48, -98), new Vector2(-120, -30));
            Text sub = null;
            if (subtitle != null)
            {
                sub = SidUI.Label(cr, subtitle, 24, SecondaryMedium, SidUI.Hex("#576981"), TextAnchor.UpperLeft, "Subtitle");
                ((RectTransform)sub.transform).Place(new Vector2(0, 1), new Vector2(1, 1), new Vector2(50, -140), new Vector2(-120, -96));
            }
            var body = SidUI.New("Body", cr); body.Place(Vector2.zero, Vector2.one, new Vector2(48, 40), new Vector2(-48, subtitle != null ? -156 : -112));
            var layout = card.gameObject.AddComponent<SidModalLayout>(); layout.title = head; layout.subtitle = sub; layout.body = body; layout.Refresh();
            return body;
        }

        /// <summary>A bar's track in the pins' style (navy edge round white); its fill goes inside, 2 px in.</summary>
        public static Image Track(Transform parent, string name, Color fillColour, out Image fill)
        {
            var edge = SidUI.Panel(parent, SidPinUI.Ink, SidUI.Pill, name);
            var inside = SidUI.Panel(edge.transform, Color.white, SidUI.Pill, "Inside"); inside.raycastTarget = false;
            ((RectTransform)inside.transform).Fill(2);
            fill = SidUI.Panel(edge.transform, fillColour, SidUI.Pill, "Fill"); fill.raycastTarget = false;
            var fr = (RectTransform)fill.transform; fr.anchorMin = Vector2.zero; fr.anchorMax = new Vector2(0, 1); fr.offsetMin = new Vector2(2, 2); fr.offsetMax = new Vector2(-2, -2);
            return edge;
        }

        // ---------------------------------------------------------------- shapes and icons (drawn once, in white, tinted)
        static Sprite rounded, dots, rotate, locate, needle;
        /// <summary>A rounded rectangle with the guide's corner (16).</summary>
        public static Sprite Rounded => rounded ? rounded : rounded = Draw(64, 64, (x, y) => Box(x, y, 32, 32, 32, 32, Radius), new Vector4(Radius + 2, Radius + 2, Radius + 2, Radius + 2));
        /// <summary>The fine dot texture of a hovered or pressed button (tiled).</summary>
        static Sprite Dots => dots ? dots : dots = Draw(14, 14, (x, y) => Disc(x, y, 7, 7, 1.3f) * 0.16f, Vector4.zero, TextureWrapMode.Repeat);
        /// <summary>A round arrow turning clockwise (mirror it for anticlockwise).</summary>
        public static Sprite RotateIcon => rotate ? rotate : rotate = Draw(64, 64, (x, y) =>
        {
            const float cx = 32, cy = 31, R = 19, w = 6.5f;
            float a = Arc(x, y, cx, cy, R, w, 60f, 330f);
            // the arc runs clockwise from the lower right round to the upper right (60°, anticlockwise from +x), where the
            // arrowhead points on, clockwise
            float end = 60f * Mathf.Deg2Rad;
            var tip = new Vector2(cx + Mathf.Cos(end) * R, cy + Mathf.Sin(end) * R);
            var along = new Vector2(Mathf.Sin(end), -Mathf.Cos(end));          // clockwise tangent
            var outw = new Vector2(Mathf.Cos(end), Mathf.Sin(end));
            float t = Tri(x, y, tip + along * 9f, tip - along * 3f + outw * 10f, tip - along * 3f - outw * 10f);
            return Mathf.Max(a, t);
        }, Vector4.zero);
        /// <summary>"Back to me": a ring with a centre dot and four ticks.</summary>
        public static Sprite LocateIcon => locate ? locate : locate = Draw(64, 64, (x, y) =>
        {
            float a = Arc(x, y, 32, 32, 17, 5.5f, 0, 360);
            a = Mathf.Max(a, Disc(x, y, 32, 32, 7));
            a = Mathf.Max(a, Box(x, y, 32, 6, 3, 6, 2)); a = Mathf.Max(a, Box(x, y, 32, 58, 3, 6, 2));
            a = Mathf.Max(a, Box(x, y, 6, 32, 6, 3, 2)); a = Mathf.Max(a, Box(x, y, 58, 32, 6, 3, 2));
            return a;
        }, Vector4.zero);
        /// <summary>A compass needle pointing up (the top half and the bottom half are tinted apart: two sprites in one,
        /// split by <paramref name="north"/>).</summary>
        public static Sprite Needle(bool north) => north
            ? (needle ? needle : needle = Draw(32, 64, (x, y) => Tri(x, y, new Vector2(16, 62), new Vector2(6, 32), new Vector2(26, 32)), Vector4.zero))
            : (needleS ? needleS : needleS = Draw(32, 64, (x, y) => Tri(x, y, new Vector2(16, 2), new Vector2(26, 32), new Vector2(6, 32)), Vector4.zero));
        static Sprite needleS;
        static Sprite leave, tail;
        /// <summary>"Exit": a doorway with an arrow walking out of it through its open side.</summary>
        public static Sprite LeaveIcon => leave ? leave : leave = Draw(64, 64, (x, y) =>
        {
            // the door frame (a rounded outline), cut open where the arrow goes out
            float frame = Mathf.Clamp01(Box(x, y, 24, 32, 15, 26, 5) - Box(x, y, 24, 32, 9.5f, 20.5f, 2));
            float gap = Box(x, y, 40, 32, 9, 10, 1);
            float a = frame * (1 - gap);
            // the arrow: a shaft from inside the door to the right, and its head
            a = Mathf.Max(a, Box(x, y, 38, 32, 14, 3.4f, 3));
            a = Mathf.Max(a, Tri(x, y, new Vector2(62, 32), new Vector2(46, 46), new Vector2(46, 18)));
            return a;
        }, Vector4.zero);
        /// <summary>The tail of a speech bubble: a triangle pointing down (tint it; draw it twice for a stroke).</summary>
        public static Sprite BubbleTail => tail ? tail : tail = Draw(40, 24, (x, y) => Tri(x, y, new Vector2(0, 24), new Vector2(40, 24), new Vector2(20, 0)), Vector4.zero);

        static Sprite Draw(int w, int h, Func<float, float, float> alpha, Vector4 border, TextureWrapMode wrap = TextureWrapMode.Clamp)
        {
            var t = new Texture2D(w, h, TextureFormat.RGBA32, false) { wrapMode = wrap, filterMode = FilterMode.Bilinear };
            var px = new Color32[w * h];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                    px[y * w + x] = new Color32(255, 255, 255, (byte)(Mathf.Clamp01(alpha(x + 0.5f, y + 0.5f)) * 255));
            t.SetPixels32(px); t.Apply();
            return Sprite.Create(t, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f), 100, 0, SpriteMeshType.FullRect, border);
        }
        static float Disc(float x, float y, float cx, float cy, float r) => Mathf.Clamp01(r - Mathf.Sqrt((x - cx) * (x - cx) + (y - cy) * (y - cy)) + 0.5f);
        /// <summary>A rounded box centred on (cx, cy), half-sizes hx, hy, corner r.</summary>
        static float Box(float x, float y, float cx, float cy, float hx, float hy, float r)
        {
            float qx = Mathf.Abs(x - cx) - (hx - r), qy = Mathf.Abs(y - cy) - (hy - r);
            float outside = new Vector2(Mathf.Max(qx, 0), Mathf.Max(qy, 0)).magnitude + Mathf.Min(Mathf.Max(qx, qy), 0) - r;
            return Mathf.Clamp01(0.5f - outside);
        }
        /// <summary>A ring of radius r and width w, from angle a0 to a1 (degrees, anticlockwise from +x), round-ended.</summary>
        static float Arc(float x, float y, float cx, float cy, float r, float w, float a0, float a1)
        {
            float dx = x - cx, dy = y - cy, d = Mathf.Sqrt(dx * dx + dy * dy);
            float ang = Mathf.Repeat(Mathf.Atan2(dy, dx) * Mathf.Rad2Deg - a0, 360f);
            if (ang <= a1 - a0) return Mathf.Clamp01(w * 0.5f - Mathf.Abs(d - r) + 0.5f);
            float best = 0;
            foreach (var e in new[] { a0, a1 })
            {
                var p = new Vector2(cx + Mathf.Cos(e * Mathf.Deg2Rad) * r, cy + Mathf.Sin(e * Mathf.Deg2Rad) * r);
                best = Mathf.Max(best, Disc(x, y, p.x, p.y, w * 0.5f));
            }
            return best;
        }
        static float Tri(float x, float y, Vector2 a, Vector2 b, Vector2 c)
        {
            var p = new Vector2(x, y);
            float e0 = Edge(p, a, b), e1 = Edge(p, b, c), e2 = Edge(p, c, a);
            bool ccw = Cross(b - a, c - a) > 0;
            float inside = ccw ? Mathf.Min(e0, Mathf.Min(e1, e2)) : Mathf.Min(-e0, Mathf.Min(-e1, -e2));
            return Mathf.Clamp01(inside + 0.5f);
        }
        static float Cross(Vector2 a, Vector2 b) => a.x * b.y - a.y * b.x;
        static float Edge(Vector2 p, Vector2 a, Vector2 b) => Cross(b - a, p - a) / Mathf.Max(1e-4f, (b - a).magnitude);
    }

    /// <summary>The look of a <see cref="SidDesign"/> button in each of its states.</summary>
    public sealed class SidDesignButton : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, IPointerDownHandler, IPointerUpHandler, ISelectHandler, IDeselectHandler
    {
        internal SidDesign.ButtonKind kind;
        internal Image edge, faceImage, dots, ring, glyph;
        internal RectTransform face;
        internal Text text;
        /// <summary>A screen with a palette of its own (Summer's welcome): the face and the stroke in its colours.</summary>
        internal Color? fillTint, strokeTint;
        Button button; bool over, down, focus; int shown = -1;

        void Awake() => button = GetComponent<Button>();
        public void OnPointerEnter(PointerEventData e) { over = true; SidAudio.Hover(); }
        public void OnPointerExit(PointerEventData e) { over = false; down = false; }
        public void OnPointerDown(PointerEventData e) { if (e.button == PointerEventData.InputButton.Left) down = true; }
        public void OnPointerUp(PointerEventData e) { down = false; }
        // the focus ring is for the keyboard / a pad: a click selects the button too, but shows no ring
        public void OnSelect(BaseEventData e) { focus = !(e is PointerEventData) && !Input.GetMouseButton(0); }
        public void OnDeselect(BaseEventData e) { focus = false; }
        void OnDisable() { over = down = focus = false; shown = -1; }
        void LateUpdate() => Refresh(false);

        /// <summary>0 default, 1 hover, 2 pressed, 3 disabled; +4 focused.</summary>
        internal int State
        {
            get
            {
                bool on = !button || button.IsInteractable();
                int s = !on ? 3 : down ? 2 : over ? 1 : 0;
                return s + (focus && on ? 4 : 0);
            }
        }

        internal void Refresh(bool force)
        {
            if (!button) button = GetComponent<Button>();
            int s = State;
            if (!force && s == shown) return;
            shown = s;
            int look = s & 3; bool focused = s >= 4;
            bool alt = kind == SidDesign.ButtonKind.Alt, primary = kind == SidDesign.ButtonKind.Primary;
            ring.enabled = focused;
            // the face: on its lip (default, hover), sunk onto it (pressed); the Alt button has a plain stroke, no lip
            if (alt) { face.offsetMin = new Vector2(2, 2); face.offsetMax = new Vector2(-2, -2); }
            else if (look == 2) { face.offsetMin = new Vector2(2, 3); face.offsetMax = new Vector2(-2, -5); }
            else { face.offsetMin = new Vector2(2, 6); face.offsetMax = new Vector2(-2, -2); }
            Color fill = fillTint ?? (primary ? SidDesign.Primary : SidDesign.Background1);
            Color stroke = look == 3 ? new Color(0.56f, 0.58f, 0.61f) : strokeTint ?? SidDesign.Strokes;
            if (alt) stroke = look == 1 ? SidDesign.Strokes : look == 2 ? new Color(0.66f, 0.69f, 0.74f) : fill;
            edge.color = stroke; faceImage.color = fill;
            dots.enabled = look == 1 || look == 2;
            dots.color = primary ? new Color(1, 1, 1, 0.9f) : new Color(0.18f, 0.26f, 0.38f, 0.75f);
            Color ink = primary ? Color.white : SidDesign.FontColor;
            if (look == 3) ink = primary ? Color.Lerp(Color.white, SidDesign.Primary, 0.42f) : new Color(0.6f, 0.64f, 0.69f);
            if (text) text.color = ink;
            if (glyph) glyph.color = ink;
        }
    }
}
