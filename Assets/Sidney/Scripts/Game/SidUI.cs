using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;

namespace SidneyHarbor.Game
{
    /// <summary>Code-built uGUI kit: theme (paper, ink, sage, coral), fonts, rounded sprites,
    /// layout helpers and widgets used by every screen in the game.</summary>
    public static class SidUI
    {
        public static Font Body, Bold, Heavy, Title, Hand;
        public static Sprite Round, RoundLg, Pill, Circle, Soft, Ring, RoundXl;     // RoundXl: radius 44 (the minimap's frame, SH-051)
        public static Canvas Root;
        public static RectTransform RootRT;
        // a brighter, friendlier palette: creamy paper, mint buttons, peach, sky and sunshine accents
        public static readonly Color Paper = Hex("#FFF8EC"), PaperDark = Hex("#F4E8D4"), Ink = Hex("#4A3B36"), InkSoft = Hex("#7A6A60"),
            Sage = Hex("#4FB38E"), SageDark = Hex("#3A9474"), Coral = Hex("#F2866F"), Sea = Hex("#4BA3C3"), Gold = Hex("#F2B33D"), Cream = Hex("#FFFDF8"),
            Shade = new Color(0.24f, 0.17f, 0.2f, 0.45f), Heart = Hex("#F06A7A"), Sky = Hex("#BFE6F5"), Lilac = Hex("#B59BE8");
        public static float Scale = 1f;

        public static Color Hex(string h) { ColorUtility.TryParseHtmlString(h, out var c); return c; }

        public static void Init()
        {
            if (Root) return;
            Body = Resources.Load<Font>("Fonts/Nunito-Medium"); Bold = Resources.Load<Font>("Fonts/Nunito-Bold"); Heavy = Resources.Load<Font>("Fonts/Nunito-ExtraBold");
            Title = Resources.Load<Font>("Fonts/Nunito-ExtraBold"); Hand = Resources.Load<Font>("Fonts/Caveat-SemiBold");
            var fallback = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            Body = Body ? Body : fallback; Bold = Bold ? Bold : Body; Heavy = Heavy ? Heavy : Bold; Title = Title ? Title : Bold; Hand = Hand ? Hand : Body;
            Round = MakeRound(64, 16); RoundLg = MakeRound(128, 40); Pill = MakeRound(64, 31); Circle = MakeCircle(128, false); Ring = MakeCircle(128, true); Soft = MakeSoft(128); RoundXl = MakeRound(128, 44);
            var go = new GameObject("Sidney UI");
            UnityEngine.Object.DontDestroyOnLoad(go);
            Root = go.AddComponent<Canvas>(); Root.renderMode = RenderMode.ScreenSpaceOverlay; Root.sortingOrder = 10;
            var cs = go.AddComponent<CanvasScaler>(); cs.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize; cs.referenceResolution = new Vector2(1920, 1080); cs.matchWidthOrHeight = 0.5f;
            go.AddComponent<GraphicRaycaster>();
            RootRT = (RectTransform)go.transform;
            if (!UnityEngine.Object.FindAnyObjectByType<EventSystem>())
            {
                var es = new GameObject("EventSystem"); es.AddComponent<EventSystem>(); es.AddComponent<StandaloneInputModule>();
                UnityEngine.Object.DontDestroyOnLoad(es);
            }
        }

        // ------------------------------------------------------------ sprites
        static Sprite MakeRound(int size, int radius)
        {
            var t = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            var px = new Color32[size * size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float cx = Mathf.Clamp(x + 0.5f, radius, size - radius), cy = Mathf.Clamp(y + 0.5f, radius, size - radius);
                    float d = Mathf.Sqrt((x + 0.5f - cx) * (x + 0.5f - cx) + (y + 0.5f - cy) * (y + 0.5f - cy));
                    byte a = (byte)(Mathf.Clamp01(radius - d + 0.5f) * 255);
                    px[y * size + x] = new Color32(255, 255, 255, a);
                }
            t.SetPixels32(px); t.Apply();
            return Sprite.Create(t, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100, 0, SpriteMeshType.FullRect, new Vector4(radius, radius, radius, radius));
        }
        static Sprite MakeCircle(int size, bool ring)
        {
            var t = new Texture2D(size, size, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Clamp };
            var px = new Color32[size * size]; float r = size / 2f;
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float d = Mathf.Sqrt((x + 0.5f - r) * (x + 0.5f - r) + (y + 0.5f - r) * (y + 0.5f - r));
                    float a = Mathf.Clamp01(r - 1 - d);
                    if (ring) a *= Mathf.Clamp01(d - (r - 9));
                    px[y * size + x] = new Color32(255, 255, 255, (byte)(a * 255));
                }
            t.SetPixels32(px); t.Apply();
            return Sprite.Create(t, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f));
        }
        static Sprite MakeSoft(int size)
        {
            var t = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            var px = new Color32[size * size]; float r = size / 2f;
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float dx = Mathf.Max(0, Mathf.Abs(x + 0.5f - r) - r * 0.45f) / (r * 0.55f), dy = Mathf.Max(0, Mathf.Abs(y + 0.5f - r) - r * 0.45f) / (r * 0.55f);
                    float a = Mathf.Clamp01(1 - Mathf.Sqrt(dx * dx + dy * dy)); a = a * a * (3 - 2 * a);
                    px[y * size + x] = new Color32(0, 0, 0, (byte)(a * 255));
                }
            t.SetPixels32(px); t.Apply();
            return Sprite.Create(t, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100, 0, SpriteMeshType.FullRect, new Vector4(60, 60, 60, 60));
        }

        // ------------------------------------------------------------ layout
        public static RectTransform RT(GameObject go) => go.GetComponent<RectTransform>() ?? go.AddComponent<RectTransform>();
        public static RectTransform New(string name, Transform parent)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent ? parent : RootRT, false);
            return (RectTransform)go.transform;
        }
        public static RectTransform Place(this RectTransform r, Vector2 aMin, Vector2 aMax, Vector2 oMin, Vector2 oMax)
        { r.anchorMin = aMin; r.anchorMax = aMax; r.offsetMin = oMin; r.offsetMax = oMax; return r; }
        public static RectTransform Fill(this RectTransform r, float pad = 0) => r.Place(Vector2.zero, Vector2.one, new Vector2(pad, pad), new Vector2(-pad, -pad));
        public static RectTransform At(this RectTransform r, Vector2 anchor, Vector2 pos, Vector2 size)
        { r.anchorMin = r.anchorMax = anchor; r.pivot = anchor; r.anchoredPosition = pos; r.sizeDelta = size; return r; }
        public static RectTransform Size(this RectTransform r, float w, float h) { var le = r.GetComponent<LayoutElement>() ?? r.gameObject.AddComponent<LayoutElement>(); if (w > 0) { le.preferredWidth = w; le.minWidth = w; } if (h > 0) { le.preferredHeight = h; le.minHeight = h; } return r; }
        public static RectTransform Flex(this RectTransform r, float w = 1, float h = 0) { var le = r.GetComponent<LayoutElement>() ?? r.gameObject.AddComponent<LayoutElement>(); le.flexibleWidth = w; le.flexibleHeight = h; return r; }

        public static RectTransform VStack(Transform parent, float spacing = 12, int pad = 0, TextAnchor align = TextAnchor.UpperLeft, bool expandW = true)
        {
            var r = New("VStack", parent);
            var v = r.gameObject.AddComponent<VerticalLayoutGroup>(); v.spacing = spacing; v.padding = new RectOffset(pad, pad, pad, pad); v.childAlignment = align;
            v.childControlWidth = true; v.childControlHeight = true; v.childForceExpandWidth = expandW; v.childForceExpandHeight = false;
            return r;
        }
        public static RectTransform HStack(Transform parent, float spacing = 12, int pad = 0, TextAnchor align = TextAnchor.MiddleLeft, bool expandH = false)
        {
            var r = New("HStack", parent);
            var h = r.gameObject.AddComponent<HorizontalLayoutGroup>(); h.spacing = spacing; h.padding = new RectOffset(pad, pad, pad, pad); h.childAlignment = align;
            h.childControlWidth = true; h.childControlHeight = true; h.childForceExpandWidth = false; h.childForceExpandHeight = expandH;
            return r;
        }
        public static RectTransform Grid(Transform parent, Vector2 cell, Vector2 spacing, int cols)
        {
            var r = New("Grid", parent);
            var g = r.gameObject.AddComponent<GridLayoutGroup>(); g.cellSize = cell; g.spacing = spacing; g.constraint = GridLayoutGroup.Constraint.FixedColumnCount; g.constraintCount = cols;
            return r;
        }
        public static void Fit(RectTransform r, bool vertical = true)
        {
            var f = r.gameObject.GetComponent<ContentSizeFitter>() ?? r.gameObject.AddComponent<ContentSizeFitter>();
            if (vertical) f.verticalFit = ContentSizeFitter.FitMode.PreferredSize; else f.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
        }

        // ------------------------------------------------------------ widgets
        public static Image Panel(Transform parent, Color c, Sprite s = null, string name = "Panel", bool shadow = false)
        {
            var r = New(name, parent);
            if (shadow)
            {
                var sh = New("Shadow", r); sh.Place(Vector2.zero, Vector2.one, new Vector2(-26, -34), new Vector2(26, 18));
                var si = sh.gameObject.AddComponent<Image>(); si.sprite = Soft; si.type = Image.Type.Sliced; si.color = new Color(0, 0, 0, 0.32f); si.raycastTarget = false;
            }
            var img = r.gameObject.AddComponent<Image>(); img.sprite = s ?? Round; img.type = Image.Type.Sliced; img.color = c;
            if (shadow) r.GetChild(0).SetAsFirstSibling();
            return img;
        }
        /// <summary>Author UI copy in sentence case; retain proper names, key bindings and player-entered text.</summary>
        public static Text Label(Transform parent, string text, int size = 26, Font font = null, Color? color = null, TextAnchor align = TextAnchor.MiddleLeft, string name = "Label")
        {
            var r = New(name, parent);
            var t = r.gameObject.AddComponent<Text>();
            t.text = text; t.font = font ?? Body; t.fontSize = Mathf.RoundToInt(size * Scale); t.color = color ?? Ink; t.alignment = align;
            t.horizontalOverflow = HorizontalWrapMode.Wrap; t.verticalOverflow = VerticalWrapMode.Overflow; t.raycastTarget = false; t.supportRichText = true;
            t.lineSpacing = 1.08f;
            return t;
        }
        /// <summary>Keep a label on one line inside a <paramref name="width"/> x <paramref name="height"/> box: step the font down
        /// (to <paramref name="min"/>) until it fits, instead of wrapping out of the box at large text sizes.</summary>
        public static Text OneLine(Text t, float width, float height, int min = 12)
        {
            t.horizontalOverflow = HorizontalWrapMode.Overflow;
            while (t.fontSize > min && (t.preferredWidth > width || t.preferredHeight > height)) t.fontSize--;
            return t;
        }
        public static float TextHeight(Text text, float width)
        {
            var settings = text.GetGenerationSettings(new Vector2(Mathf.Max(1, width), 0));
            return Mathf.Ceil(text.cachedTextGeneratorForLayout.GetPreferredHeight(text.text, settings) / text.pixelsPerUnit);
        }
        public static Image Icon(Transform parent, Sprite s, Color c, float size)
        {
            var r = New("Icon", parent); var i = r.gameObject.AddComponent<Image>(); i.sprite = s; i.color = c; i.preserveAspect = true; i.raycastTarget = false;
            r.Size(size, size); r.sizeDelta = new Vector2(size, size);
            return i;
        }

        public enum Style { Primary, Secondary, Ghost, Danger, Tile }
        public static Button Button(Transform parent, string label, Action onClick, Style style = Style.Primary, int size = 26, float width = 0, float height = 64)
        {
            Color bg = style == Style.Primary ? Sage : style == Style.Secondary ? Cream : style == Style.Danger ? Coral : style == Style.Tile ? Cream : new Color(1, 1, 1, 0);
            Color fg = style == Style.Primary || style == Style.Danger ? Color.white : Ink;
            Color lipC = style == Style.Primary ? SageDark : style == Style.Danger ? Hex("#D46A55") : style == Style.Ghost ? new Color(1, 1, 1, 0) : new Color(0.88f, 0.8f, 0.7f, 1);
            // the root is a darker "lip"; the face sits on it, slightly raised, so buttons look soft and pressable
            var img = Panel(parent, lipC, style == Style.Tile ? RoundLg : Pill, "Button " + label);
            var r = (RectTransform)img.transform;
            var face = Panel(r, bg, style == Style.Tile ? RoundLg : Pill, "Face");
            ((RectTransform)face.transform).Place(Vector2.zero, Vector2.one, new Vector2(0, style == Style.Ghost ? 0 : 5), Vector2.zero);
            if (style == Style.Secondary || style == Style.Tile) { var o = face.gameObject.AddComponent<Outline>(); o.effectColor = new Color(0.42f, 0.36f, 0.3f, 0.12f); o.effectDistance = new Vector2(1.5f, -1.5f); }
            var b = img.gameObject.AddComponent<Button>(); b.targetGraphic = face;
            var cb = b.colors; cb.normalColor = Color.white; cb.highlightedColor = new Color(0.94f, 0.94f, 0.92f); cb.pressedColor = new Color(0.82f, 0.82f, 0.8f); cb.selectedColor = new Color(0.97f, 0.97f, 0.95f); cb.fadeDuration = 0.08f; b.colors = cb;
            if (onClick != null) b.onClick.AddListener(() => { SidAudio.Click(); onClick(); });
            var t = Label(face.transform, label, size, Heavy, fg, TextAnchor.MiddleCenter);
            ((RectTransform)t.transform).Place(Vector2.zero, Vector2.one, new Vector2(10, 4), new Vector2(-10, -4));
            t.verticalOverflow = VerticalWrapMode.Truncate;
            t.resizeTextForBestFit = true; t.resizeTextMinSize = Mathf.Max(12, Mathf.RoundToInt(t.fontSize * 0.65f)); t.resizeTextMaxSize = t.fontSize;
            r.Size(width, height);
            img.gameObject.AddComponent<SidHover>();
            return b;
        }
        /// <summary>Shared green feedback for selectable choices and contextual actions.</summary>
        public static void SetChoice(Button button, bool active)
        {
            button.targetGraphic.color = Color.white;
            var colors = button.colors;
            colors.normalColor = active ? Sage : Cream;
            colors.highlightedColor = Sage;
            colors.pressedColor = SageDark;
            colors.selectedColor = colors.normalColor;
            colors.disabledColor = Hex("#C9C2B5");
            button.colors = colors;
            button.GetComponent<Image>().color = active ? SageDark : Hex("#E0CCB3");
            button.GetComponentInChildren<Text>().color = active ? Color.white : Ink;
        }
        public static void SetLabel(Button b, string s) { var t = b.GetComponentInChildren<Text>(); if (t) t.text = s; }

        public static RectTransform Scroll(Transform parent, out RectTransform content, bool vertical = true)
        {
            var view = New("Scroll", parent);
            var sr = view.gameObject.AddComponent<ScrollRect>(); sr.horizontal = !vertical; sr.vertical = vertical; sr.scrollSensitivity = 40; sr.movementType = ScrollRect.MovementType.Clamped;
            var mask = view.gameObject.AddComponent<RectMask2D>();
            var img = view.gameObject.AddComponent<Image>(); img.color = new Color(1, 1, 1, 0.001f);
            content = New("Content", view);
            content.anchorMin = new Vector2(0, 1); content.anchorMax = new Vector2(1, 1); content.pivot = new Vector2(0.5f, 1); content.offsetMin = content.offsetMax = Vector2.zero;
            sr.content = content; sr.viewport = view;
            return view;
        }

        public static Image Bar(Transform parent, float value, Color fill, float w, float h)
        {
            var bg = Panel(parent, new Color(0, 0, 0, 0.12f), Pill, "Bar"); ((RectTransform)bg.transform).Size(w, h);
            var f = Panel(bg.transform, fill, Pill, "Fill"); var fr = (RectTransform)f.transform;
            fr.anchorMin = Vector2.zero; fr.anchorMax = new Vector2(Mathf.Clamp01(value), 1); fr.offsetMin = fr.offsetMax = Vector2.zero;
            return f;
        }
        public static void SetBar(Image fill, float v) { var r = (RectTransform)fill.transform; r.anchorMax = new Vector2(Mathf.Clamp01(v), 1); }

        public static string Hearts(int n)
        {
            var s = "";
            for (int i = 0; i < 10; i++) s += i < n ? "<color=#D9656B>♥</color>" : "<color=#CDBFAF>♥</color>";
            return s;
        }

        /// <summary>A full-screen dimmed modal with a centred card. Returns the card's content stack.</summary>
        public static RectTransform Modal(string title, out GameObject root, float w = 900, float h = 640, string subtitle = null, Action onClose = null)
        {
            var dim = Panel(RootRT, Shade, null, "Modal " + title); ((RectTransform)dim.transform).Fill(); dim.sprite = null;
            root = dim.gameObject;
            var card = Panel(dim.transform, Paper, RoundLg, "Card", true);
            var cr = ((RectTransform)card.transform).At(new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(w, h));
            var fit = card.gameObject.AddComponent<SidScreenFit>(); fit.designSize = new Vector2(w, h); fit.Refresh();
            var head = Label(cr, title, 46, Title, Ink, TextAnchor.UpperLeft, "Title");
            ((RectTransform)head.transform).Place(new Vector2(0, 1), new Vector2(1, 1), new Vector2(48, -98), new Vector2(-120, -30));
            Text sub = null;
            if (subtitle != null)
            {
                sub = Label(cr, subtitle, 24, Body, InkSoft, TextAnchor.UpperLeft, "Subtitle");
                ((RectTransform)sub.transform).Place(new Vector2(0, 1), new Vector2(1, 1), new Vector2(50, -140), new Vector2(-120, -96));
            }
            if (onClose != null)
            {
                var x = CloseButton(cr, onClose);
                ((RectTransform)x.transform).At(new Vector2(1, 1), new Vector2(-28, -28), new Vector2(56, 56));
            }
            var body = New("Body", cr); body.Place(Vector2.zero, Vector2.one, new Vector2(48, 40), new Vector2(-48, subtitle != null ? -156 : -112));
            var layout = card.gameObject.AddComponent<SidModalLayout>(); layout.title = head; layout.subtitle = sub; layout.body = body; layout.Refresh();
            return body;
        }

        public static void Clear(Transform t) { for (int i = t.childCount - 1; i >= 0; i--) { var child = t.GetChild(i).gameObject; child.SetActive(false); UnityEngine.Object.Destroy(child); } }

        // ------------------------------------------------------------ Update 2.0 window kit
        /// <summary>The round close button of every window.  The cross is drawn: Nunito has no "✕" glyph, so the
        /// old text label fell back to whatever OS font had one.</summary>
        public static Button CloseButton(Transform parent, Action onClose, float size = 56)
        {
            var b = Button(parent, "", onClose, Style.Secondary, 26, size, size);
            b.name = "Button Close";
            for (int k = 0; k < 2; k++)
            {
                var bar = Panel(b.targetGraphic.transform, Ink, Pill, "Cross"); bar.raycastTarget = false;
                var r = ((RectTransform)bar.transform).At(new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(size * 0.44f, Mathf.Max(4, size * 0.09f)));
                r.localRotation = Quaternion.Euler(0, 0, k == 0 ? 45 : -45);
            }
            return b;
        }

        /// <summary>A key cap ("E", "Esc", "1–8") in the sage style of the HUD prompt badge.</summary>
        public static Image KeyBadge(Transform parent, string keys, int size = 20)
        {
            var cap = Panel(parent, Sage, Round, "Key " + keys);
            var t = Label(cap.transform, keys, size, Heavy, Color.white, TextAnchor.MiddleCenter);
            ((RectTransform)t.transform).Place(Vector2.zero, Vector2.one, new Vector2(6, 2), new Vector2(-6, -2));
            t.resizeTextForBestFit = true; t.resizeTextMinSize = Mathf.Max(10, t.fontSize / 2); t.resizeTextMaxSize = t.fontSize;
            ((RectTransform)cap.transform).Size(Mathf.Max(size * 2f, 16 + keys.Length * size * 0.6f), Mathf.Round(size * 1.8f));
            return cap;
        }

        /// <summary>A key cap followed by what it does: control lists and window footers.</summary>
        public static RectTransform KeyHint(Transform parent, string keys, string text, int size = 20)
        {
            var row = HStack(parent, 12);
            KeyBadge(row, keys, size);
            Label(row, text, size + 2, Body, InkSoft).rectTransform.Flex();
            return row;
        }

        /// <summary>The standard window footer along the bottom of <paramref name="parent"/>: the way back on the
        /// left (Secondary), the main choice on the right (Primary).</summary>
        public static RectTransform Footer(Transform parent, string back, Action onBack, string go, Action onGo, out Button primary, float height = 66)
        {
            var row = HStack(parent, 16, 0, TextAnchor.MiddleCenter);
            row.Place(Vector2.zero, new Vector2(1, 0), Vector2.zero, new Vector2(0, height + 4));
            Button(row, back, onBack, Style.Secondary, 24, 220, height);
            New("Gap", row).Flex(1);
            primary = Button(row, go, onGo, Style.Primary, 26, 330, height);
            return row;
        }

        static readonly Dictionary<string, Sprite> portraitCache = new Dictionary<string, Sprite>();
        /// <summary>A neighbour's portrait as a sprite, made once and shared (dialogue, the friends list) instead of a
        /// new sprite every time a window opens.  Null when there is no portrait (see Monogram).</summary>
        public static Sprite Portrait(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            if (portraitCache.TryGetValue(id, out var s) && s) return s;
            // a player's own character is pictured by the character it is
            string path = "Portraits/" + id;
            if (SidAppearance.IsKey(id) || id.StartsWith(SidAppearance.ProfilePrefix)) { var worn = SidAppearance.Pictured(id); if (worn == null) return null; path = worn.thumb; }
            var tex = Resources.Load<Texture2D>(path);
            if (!tex) return null;
            s = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f));
            s.name = "Portrait " + id;
            portraitCache[id] = s;
            return s;
        }

        /// <summary>The stand-in for a missing portrait: an initial on a soft coloured disc (no texture made).</summary>
        public static Image Monogram(Transform parent, string name, float size, Color tint)
        {
            var disc = Icon(parent, Circle, tint, size);
            var t = Label(disc.transform, string.IsNullOrEmpty(name) ? "?" : name.Substring(0, 1).ToUpperInvariant(), 10, Title, Color.white, TextAnchor.MiddleCenter, "Initial");
            t.fontSize = Mathf.RoundToInt(size * 0.48f);           // fixed to the disc, not to the text-size setting
            ((RectTransform)t.transform).Fill();
            var sh = t.gameObject.AddComponent<Shadow>(); sh.effectColor = new Color(0, 0, 0, 0.18f); sh.effectDistance = new Vector2(0, -2);
            return disc;
        }
        /// <summary>A gentle pastel picked from a name, so a monogram keeps its colour every time.</summary>
        public static Color SoftTint(string key)
        {
            int h = 0; foreach (char c in key ?? "") h = unchecked(h * 31 + c);
            return SoftTints[(h & 0x7fffffff) % SoftTints.Length];
        }
        static readonly Color[] SoftTints = { Hex("#8FC9B0"), Hex("#93C3DD"), Hex("#F2B5A0"), Hex("#E9C77E"), Hex("#C3B2E6"), Hex("#E9A9B9"), Hex("#A9C98E") };

        // ------------------------------------------------------------ item icons
        static readonly Dictionary<string, Sprite> iconCache = new Dictionary<string, Sprite>();
        public static Sprite ItemIcon(string id)
        {
            if (iconCache.TryGetValue(id, out var s)) return s;
            var tex = Resources.Load<Texture2D>("Icons/" + id);
            if (!tex) tex = SidDeptItems.Preview(id);          // department store items: their shop picture
            if (!tex) tex = SidHomeGarden.Icon(id);            // a garden's planters: a picture rendered from the model
            if (!tex) tex = SidFishArt.Icon(id);               // the pier's fish and crab: each species' own model (SH-070)
            if (!tex) tex = SidHomeEssentials.Icon(id);        // the classic TV every home has (SH-068)
            if (tex) s = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f));
            else s = DrawIcon(SidCatalog.Get(id));
            iconCache[id] = s;
            return s;
        }
        static Sprite DrawIcon(SidItem it)
        {
            int S = 96; var t = new Texture2D(S, S, TextureFormat.RGBA32, false);
            var px = new Color[S * S];
            Color c = it != null ? it.color : Color.gray; string cat = it?.category ?? "";
            for (int y = 0; y < S; y++)
                for (int x = 0; x < S; x++)
                {
                    float u = (x + 0.5f) / S - 0.5f, v = (y + 0.5f) / S - 0.5f, a = 0; Color col = c;
                    switch (cat)
                    {
                        case "Fabric":    // folded bolt with a stripe
                            a = Mathf.Abs(u) < 0.36f && Mathf.Abs(v) < 0.3f ? 1 : 0;
                            if (a > 0 && Mathf.Repeat(v * 10, 1) < 0.18f) col = Color.Lerp(c, Color.white, 0.4f);
                            if (a > 0 && u > 0.26f) col = c * 0.8f;
                            break;
                        case "Fish":       // fish silhouette
                            a = (u * u / 0.12f + v * v / 0.02f < 1) || (u < -0.28f && Mathf.Abs(v) < (-0.28f - u) * 1.3f && u > -0.44f) ? 1 : 0;
                            if (a > 0 && (u - 0.2f) * (u - 0.2f) + (v - 0.03f) * (v - 0.03f) < 0.0008f) col = Color.black;
                            break;
                        case "Food":
                            a = u * u + (v + 0.05f) * (v + 0.05f) < 0.1f && v < 0.12f ? 1 : 0;
                            if (a == 0 && Mathf.Abs(u) < 0.32f && Mathf.Abs(v - 0.12f) < 0.025f) { a = 1; col = Color.white; }
                            break;
                        case "Seeds":     // seed packet
                            a = Mathf.Abs(u) < 0.26f && Mathf.Abs(v) < 0.36f ? 1 : 0; col = v > 0.1f ? Color.white * 0.95f : c;
                            if (a > 0 && v > 0.1f && (u * u + (v - 0.2f) * (v - 0.2f)) < 0.01f) col = c;
                            break;
                        default:
                            a = u * u + v * v < 0.13f ? 1 : 0;
                            break;
                    }
                    px[y * S + x] = new Color(col.r, col.g, col.b, a);
                }
            t.SetPixels(px); t.Apply();
            return Sprite.Create(t, new Rect(0, 0, S, S), new Vector2(0.5f, 0.5f));
        }
    }

}
