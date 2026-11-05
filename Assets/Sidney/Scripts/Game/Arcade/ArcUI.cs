using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace SidneyHarbor.Game
{
    /// <summary>The Harbor Arcade look, shared by the selection screen and every game: the cabinet's night-purple glass
    /// with neon pink, teal and gold (the colours of the arcade room), and inside a game the town's cosy cream cards,
    /// Nunito text and soft pressable buttons.  Everything is placed in fixed design pixels (x, y from the parent's
    /// top-left, y down) inside a screen that <see cref="ArcFit"/> scales to the window.</summary>
    public static class ArcUI
    {
        // ------------------------------------------------------------------ palette
        public static readonly Color Night = SidUI.Hex("#150A28"), Night2 = SidUI.Hex("#271349"), Plum = SidUI.Hex("#3A1E66"), PlumLight = SidUI.Hex("#5A3592"),
            Neon = SidUI.Hex("#FF5FA8"), NeonDark = SidUI.Hex("#C93B80"), Teal = SidUI.Hex("#3DE3CF"), TealDark = SidUI.Hex("#1FA898"),
            Gold = SidUI.Hex("#FFC94A"), GoldDark = SidUI.Hex("#D99A1E"), Violet = SidUI.Hex("#B98CFF"),
            Cream = SidUI.Hex("#FFF7E8"), CreamDeep = SidUI.Hex("#F3E1C2"), Card = SidUI.Hex("#FFFBF3"), Line = SidUI.Hex("#E2CBA8"),
            Ink = SidUI.Ink, InkSoft = SidUI.InkSoft, Sage = SidUI.Sage, SageDark = SidUI.SageDark, Coral = SidUI.Coral, CoralDark = SidUI.Hex("#D46A55"),
            Good = SidUI.Hex("#4FB38E"), Bad = SidUI.Hex("#E2655A"), Warn = SidUI.Hex("#E9A23B"), Hint = SidUI.Hex("#8E6BD8");

        // the four cabinet colourways in the room (yellow, red, teal, pink) for cards and covers
        public static readonly Color[] Cabinet = { SidUI.Hex("#F2B632"), SidUI.Hex("#E8434F"), SidUI.Hex("#2FBFA8"), SidUI.Hex("#E84A8A"), SidUI.Hex("#7C5BD6"), SidUI.Hex("#4BA3C3") };

        static Font display, heading;
        public static Font Display => display ? display : display = Resources.Load<Font>("Fonts/Fredoka-Bold") ?? SidUI.Title;
        public static Font Heading => heading ? heading : heading = Resources.Load<Font>("Fonts/Fredoka-SemiBold") ?? SidUI.Heavy;
        public static Font Body => SidUI.Body;
        public static Font Bold => SidUI.Bold;
        public static Font Heavy => SidUI.Heavy;

        public static Color A(Color c, float a) { c.a = a; return c; }

        // ------------------------------------------------------------------ placement (design px, y down)
        public static RectTransform TL(this RectTransform r, float x, float y, float w, float h)
        {
            r.anchorMin = r.anchorMax = r.pivot = new Vector2(0, 1);
            r.anchoredPosition = new Vector2(x, -y); r.sizeDelta = new Vector2(w, h);
            return r;
        }
        /// <summary>Centred on (cx, cy) measured from the parent's top-left.</summary>
        public static RectTransform CC(this RectTransform r, float cx, float cy, float w, float h)
        {
            r.anchorMin = r.anchorMax = new Vector2(0, 1); r.pivot = new Vector2(0.5f, 0.5f);
            r.anchoredPosition = new Vector2(cx, -cy); r.sizeDelta = new Vector2(w, h);
            return r;
        }
        public static RectTransform Box(Transform parent, string name, float x, float y, float w, float h) => SidUI.New(name, parent).TL(x, y, w, h);

        public static Image Panel(Transform parent, Color c, float x, float y, float w, float h, Sprite s = null, string name = "Panel")
        {
            var img = SidUI.Panel(parent, c, s ?? SidUI.Round, name);
            ((RectTransform)img.transform).TL(x, y, w, h);
            img.raycastTarget = false;
            return img;
        }

        /// <summary>A soft drop shadow under a rect (add before the rect so it draws underneath).</summary>
        public static Image Shadow(Transform parent, float x, float y, float w, float h, float alpha = 0.3f, float spread = 22)
        {
            var sh = SidUI.Panel(parent, new Color(0, 0, 0, alpha), SidUI.Soft, "Shadow");
            ((RectTransform)sh.transform).TL(x - spread, y - spread * 0.5f, w + spread * 2, h + spread * 1.9f);
            sh.raycastTarget = false;
            return sh;
        }

        public static Text Txt(Transform parent, string text, int size, Font font, Color color, TextAnchor align, float x, float y, float w, float h, string name = "Text")
        {
            var t = SidUI.Label(parent, text, size, font, color, align, name);
            t.rectTransform.TL(x, y, w, h);
            return t;
        }

        /// <summary>One line that shrinks to fit its box.</summary>
        public static Text Fit(Text t, int min = 14)
        {
            t.resizeTextForBestFit = true; t.resizeTextMaxSize = t.fontSize; t.resizeTextMinSize = Mathf.Min(min, t.fontSize);
            t.verticalOverflow = VerticalWrapMode.Truncate;
            return t;
        }

        /// <summary>Neon sign text: a soft glow behind, a crisp coloured outline.</summary>
        public static Text NeonText(Transform parent, string text, int size, Color color, TextAnchor align, float x, float y, float w, float h, bool glow = true)
        {
            if (glow)
            {
                var g = Img(parent, SidArcadeArt.Glow(), A(color, 0.28f), x - w * 0.04f, y - h * 0.3f, w * 1.08f, h * 1.6f);
                g.name = "Glow";
            }
            var t = Txt(parent, text, size, Display, Color.white, align, x, y, w, h, "Neon " + text);
            var o = t.gameObject.AddComponent<Outline>(); o.effectColor = color; o.effectDistance = new Vector2(3, -3);
            var o2 = t.gameObject.AddComponent<Outline>(); o2.effectColor = A(color, 0.55f); o2.effectDistance = new Vector2(-3, 3);
            var sh = t.gameObject.AddComponent<Shadow>(); sh.effectColor = A(Color.Lerp(color, Color.black, 0.5f), 0.8f); sh.effectDistance = new Vector2(0, -7);
            return t;
        }

        public static Image Img(Transform parent, Sprite s, Color c, float x, float y, float w, float h, bool aspect = true)
        {
            var r = Box(parent, "Image", x, y, w, h);
            var i = r.gameObject.AddComponent<Image>(); i.sprite = s; i.color = c; i.preserveAspect = aspect; i.raycastTarget = false;
            return i;
        }

        /// <summary>An image that covers its box (cropping the overflow), like CSS object-fit: cover.</summary>
        public static Image Cover(Transform parent, Sprite s, float x, float y, float w, float h, Color? tint = null)
        {
            var clip = Box(parent, "Cover", x, y, w, h);
            clip.gameObject.AddComponent<RectMask2D>();
            var r = SidUI.New("Picture", clip);
            var i = r.gameObject.AddComponent<Image>(); i.sprite = s; i.color = tint ?? Color.white; i.raycastTarget = false;
            float aspect = s && s.rect.height > 0 ? s.rect.width / s.rect.height : 1;
            var f = r.gameObject.AddComponent<AspectRatioFitter>(); f.aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent; f.aspectRatio = aspect;
            return i;
        }

        public static Image Icon(Transform parent, string icon, Color c, float cx, float cy, float size)
        {
            var i = Img(parent, SidArcadeArt.Icon(icon), c, 0, 0, size, size);
            i.rectTransform.CC(cx, cy, size, size); i.name = "Icon " + icon;
            return i;
        }

        public static Image Emoji(Transform parent, string name, float cx, float cy, float size)
        {
            var i = Img(parent, SidArcadeArt.Emoji(name), Color.white, 0, 0, size, size);
            i.rectTransform.CC(cx, cy, size, size); i.name = "Emoji " + name;
            return i;
        }

        // ------------------------------------------------------------------ buttons
        public enum Look { Sage, Neon, Cream, Gold, Coral, Teal, Glass, Plum, Hint }

        static (Color face, Color lip, Color text) Colors(Look look)
        {
            switch (look)
            {
                case Look.Neon: return (Neon, NeonDark, Color.white);
                case Look.Cream: return (Card, Line, Ink);
                case Look.Gold: return (Gold, GoldDark, SidUI.Hex("#5A3A0A"));
                case Look.Coral: return (Coral, CoralDark, Color.white);
                case Look.Teal: return (Teal, TealDark, SidUI.Hex("#0F3B37"));
                case Look.Glass: return (new Color(1, 1, 1, 0.12f), new Color(0, 0, 0, 0.25f), Color.white);
                case Look.Plum: return (PlumLight, Plum, Color.white);
                case Look.Hint: return (SidUI.Hex("#F4EDFF"), SidUI.Hex("#C9B6F0"), SidUI.Hex("#5B3BA8"));
                default: return (Sage, SageDark, Color.white);
            }
        }

        /// <summary>A soft, pressable button (a darker lip under a raised face), with an optional drawn icon or emoji.</summary>
        public static Button Btn(Transform parent, string label, Action onClick, Look look, float x, float y, float w, float h, int size = 26, string icon = null, string emoji = null, bool pill = true)
        {
            var (face, lip, text) = Colors(look);
            var root = SidUI.Panel(parent, lip, pill ? SidUI.Pill : SidUI.Round, "Button " + (label ?? icon ?? emoji));
            var rt = ((RectTransform)root.transform).TL(x, y, w, h);
            var faceImg = SidUI.Panel(rt, face, pill ? SidUI.Pill : SidUI.Round, "Face");
            ((RectTransform)faceImg.transform).Place(Vector2.zero, Vector2.one, new Vector2(0, 5), Vector2.zero);
            var b = root.gameObject.AddComponent<Button>(); b.targetGraphic = faceImg;
            var cb = b.colors; cb.normalColor = Color.white; cb.highlightedColor = new Color(0.93f, 0.93f, 0.93f); cb.pressedColor = new Color(0.8f, 0.8f, 0.8f);
            cb.selectedColor = Color.white; cb.disabledColor = new Color(0.75f, 0.75f, 0.75f, 0.6f); cb.fadeDuration = 0.08f; b.colors = cb;
            var nav = b.navigation; nav.mode = Navigation.Mode.None; b.navigation = nav;
            if (onClick != null) b.onClick.AddListener(() => { SidAudio.Click(); onClick(); });
            var row = SidUI.HStack(faceImg.transform, 10, 0, TextAnchor.MiddleCenter);
            row.Place(Vector2.zero, Vector2.one, new Vector2(12, 2), new Vector2(-12, -2));
            float isz = Mathf.Min(h * 0.5f, 40);
            if (icon != null) { var ic = SidUI.Icon(row, SidArcadeArt.Icon(icon), text, isz); ic.name = "Icon"; }
            if (emoji != null) { var em = SidUI.Icon(row, SidArcadeArt.Emoji(emoji), Color.white, isz * 1.25f); em.name = "Emoji"; }
            if (!string.IsNullOrEmpty(label))
            {
                var t = SidUI.Label(row, label, size, Heavy, text, TextAnchor.MiddleCenter, "Label");
                t.horizontalOverflow = HorizontalWrapMode.Overflow;
                float avail = w - 30 - (icon != null || emoji != null ? isz + 10 : 0);
                SidUI.OneLine(t, avail, h, 12);
            }
            root.gameObject.AddComponent<SidHover>();
            return b;
        }

        public static void Enable(Button b, bool on)
        {
            if (!b) return;
            b.interactable = on;
            var g = b.GetComponent<CanvasGroup>() ?? b.gameObject.AddComponent<CanvasGroup>();
            g.alpha = on ? 1 : 0.45f;
        }

        public static void SetText(Button b, string s) { var t = b ? b.transform.Find("Face/HStack/Label")?.GetComponent<Text>() : null; if (t) t.text = s; }

        /// <summary>Re-colour a button between two looks (choices, toggles).</summary>
        public static void Restyle(Button b, Look look)
        {
            var (face, lip, text) = Colors(look);
            b.GetComponent<Image>().color = lip; b.targetGraphic.color = face;
            foreach (var t in b.GetComponentsInChildren<Text>()) t.color = text;
            var ic = b.transform.Find("Face/HStack/Icon")?.GetComponent<Image>(); if (ic) ic.color = text;
        }

        /// <summary>A plain clickable rect (no visuals of its own): hotspots, cells, whole cards.</summary>
        public static Button Hit(Transform parent, Action onClick, float x, float y, float w, float h, string name = "Hit")
        {
            var r = Box(parent, name, x, y, w, h);
            var i = r.gameObject.AddComponent<Image>(); i.color = new Color(1, 1, 1, 0); i.raycastTarget = true;
            var b = r.gameObject.AddComponent<Button>(); b.targetGraphic = i; b.transition = Selectable.Transition.None;
            var nav = b.navigation; nav.mode = Navigation.Mode.None; b.navigation = nav;
            if (onClick != null) b.onClick.AddListener(() => onClick());
            return b;
        }

        // ------------------------------------------------------------------ chips, bars, stars
        /// <summary>A rounded HUD chip with an icon (drawn icon name or emoji) and a value; returns the value text.</summary>
        public static Text Chip(Transform parent, string icon, string value, float x, float y, float w, float h = 56, Color? iconColor = null, bool emoji = false, Color? bg = null)
        {
            var p = Panel(parent, bg ?? new Color(1, 1, 1, 0.9f), x, y, w, h, SidUI.Pill, "Chip");
            var o = p.gameObject.AddComponent<Outline>(); o.effectColor = A(Line, 0.9f); o.effectDistance = new Vector2(1.5f, -1.5f);
            float isz = h * 0.6f;
            if (icon != null)
            {
                if (emoji) Emoji(p.transform, icon, h * 0.55f, h / 2, isz * 1.15f);
                else Icon(p.transform, icon, iconColor ?? Gold, h * 0.55f, h / 2, isz);
            }
            var t = Txt(p.transform, value, (int)(h * 0.46f), Heavy, Ink, TextAnchor.MiddleCenter, icon != null ? h * 0.9f : 8, 0, w - (icon != null ? h * 0.9f : 8) - 10, h, "Value");
            Fit(t, 12);
            return t;
        }

        public static Image Bar(Transform parent, float x, float y, float w, float h, Color fill, float value = 0, Color? track = null)
        {
            var bg = Panel(parent, track ?? new Color(0.29f, 0.23f, 0.21f, 0.12f), x, y, w, h, SidUI.Pill, "Bar");
            var f = SidUI.Panel(bg.transform, fill, SidUI.Pill, "Fill"); f.raycastTarget = false;
            var fr = (RectTransform)f.transform; fr.anchorMin = Vector2.zero; fr.anchorMax = new Vector2(Mathf.Clamp01(value), 1); fr.offsetMin = fr.offsetMax = Vector2.zero;
            f.enabled = value > 0.001f;
            return f;
        }
        public static void SetBar(Image fill, float v) { if (!fill) return; v = Mathf.Clamp01(v); ((RectTransform)fill.transform).anchorMax = new Vector2(v, 1); fill.enabled = v > 0.001f; }

        /// <summary>A row of stars centred on (cx, cy); with <paramref name="animate"/> they pop in one after another.</summary>
        public static RectTransform Stars(Transform parent, int count, int max, float cx, float cy, float size, bool animate = false, Color? off = null)
        {
            var row = Box(parent, "Stars", 0, 0, max * size * 1.1f, size).CC(cx, cy, max * size * 1.1f, size);
            for (int i = 0; i < max; i++)
            {
                var st = Img(row, SidArcadeArt.Icon("star"), i < count ? Gold : (off ?? SidUI.Hex("#E3D6C3")), i * size * 1.1f + size * 0.05f, 0, size, size);
                if (i < count)
                {
                    var sh = st.gameObject.AddComponent<Shadow>(); sh.effectColor = A(GoldDark, 0.9f); sh.effectDistance = new Vector2(0, -size * 0.06f);
                    if (animate) ArcFx.Pop(st, 0.4f, 0.5f + i * 0.28f);
                }
            }
            return row;
        }

        public static void PlayStars(int count, float first = 0.5f)
        {
            var m = SidArcadeMachine.Current;
            if (!m) return;
            for (int i = 0; i < count; i++) m.Later(first + i * 0.28f, () => SidAudio.Play("pop", 0.6f, true));
        }

        // ------------------------------------------------------------------ cards and overlays
        /// <summary>A cream card with a soft shadow and the stitched (dashed) inner border of the web games.</summary>
        public static Image CardPanel(Transform parent, float x, float y, float w, float h, Color? c = null, bool stitched = true, string name = "Card")
        {
            Shadow(parent, x, y, w, h, 0.28f, 18);
            var card = Panel(parent, c ?? Card, x, y, w, h, SidUI.RoundLg, name);
            card.raycastTarget = true;
            if (stitched)
            {
                var dash = Img(card.transform, SidArcadeArt.Outline(30, 3), A(Line, 0.9f), 10, 10, w - 20, h - 20, false);
                dash.type = Image.Type.Sliced; dash.name = "Stitch";
            }
            return card;
        }

        /// <summary>Dims the game and opens a card in the middle.  Returns the card (w x h, absolute layout inside).</summary>
        public static RectTransform Modal(RectTransform stage, float w, float h, out GameObject root, Action onDim = null, string name = "Modal")
        {
            var dim = SidUI.Panel(stage, new Color(0.07f, 0.03f, 0.12f, 0.62f), null, name); dim.sprite = null; dim.raycastTarget = true;
            ((RectTransform)dim.transform).Fill();
            root = dim.gameObject;
            if (onDim != null) { var b = dim.gameObject.AddComponent<Button>(); b.transition = Selectable.Transition.None; b.onClick.AddListener(() => onDim()); }
            var holder = Box(dim.transform, "Holder", 0, 0, w, h);
            holder.anchorMin = holder.anchorMax = holder.pivot = new Vector2(0.5f, 0.5f); holder.anchoredPosition = Vector2.zero;
            var card = CardPanel(holder, 0, 0, w, h);
            // a tall card is scaled down to stay inside the game area
            float fit = Mathf.Min(1, (ArcGame.H - 24) / h, (ArcGame.W - 24) / w);
            holder.localScale = Vector3.one * fit;
            ArcFx.Pop(holder, 0.32f);
            return (RectTransform)card.transform;
        }

        /// <summary>A modal with a title, a paragraph and a row of buttons — the shape of most of the games' dialogs.</summary>
        public static RectTransform Dialog(RectTransform stage, string kicker, string title, string body, out GameObject root, params (string label, Action action, Look look, string icon)[] buttons)
        {
            float w = 760; int bodyLen = body?.Length ?? 0;
            float bodyH = bodyLen == 0 ? 0 : Mathf.Clamp(36 * Mathf.Ceil(bodyLen / 52f), 40, 260);
            float h = 120 + (kicker != null ? 36 : 0) + 70 + bodyH + 130;
            var card = Modal(stage, w, h, out root);
            float y = 50;
            if (kicker != null) { Txt(card, kicker.ToUpperInvariant(), 20, Heavy, A(InkSoft, 0.85f), TextAnchor.MiddleCenter, 40, y, w - 80, 30); y += 36; }
            Fit(Txt(card, title, 46, Display, Ink, TextAnchor.MiddleCenter, 40, y, w - 80, 64), 24); y += 76;
            if (bodyH > 0) { Txt(card, body, 25, Body, InkSoft, TextAnchor.UpperCenter, 60, y, w - 120, bodyH); y += bodyH + 10; }
            Buttons(card, buttons, w, h - 110);
            return card;
        }

        public static void Buttons(RectTransform card, (string label, Action action, Look look, string icon)[] buttons, float w, float y, float bh = 74)
        {
            int n = buttons.Length; if (n == 0) return;
            float gap = 18, bw = Mathf.Min(300, (w - 80 - gap * (n - 1)) / n), total = bw * n + gap * (n - 1), x = (w - total) / 2;
            foreach (var (label, action, look, icon) in buttons) { Btn(card, label, action, look, x, y, bw, bh, 26, icon); x += bw + gap; }
        }

        /// <summary>The end-of-round card: kicker, big title, stars that pop in, stat bubbles and actions.</summary>
        public static RectTransform Result(RectTransform stage, string kicker, string title, int stars, string emoji, string body,
            (string icon, string label, string value)[] stats, out GameObject root, params (string label, Action action, Look look, string icon)[] buttons)
            => ResultEx(stage, kicker, title, stars, emoji, body, stats, 0, null, out root, buttons);

        /// <summary><see cref="Result"/> with a custom block (<paramref name="extraH"/> tall) drawn after the stats.</summary>
        public static RectTransform ResultEx(RectTransform stage, string kicker, string title, int stars, string emoji, string body,
            (string icon, string label, string value)[] stats, float extraH, Action<RectTransform, float> extra, out GameObject root, params (string label, Action action, Look look, string icon)[] buttons)
        {
            float w = 820, h = 250 + (stars >= 0 ? 110 : 0) + (emoji != null ? 110 : 0) + (string.IsNullOrEmpty(body) ? 0 : 100) + (stats != null && stats.Length > 0 ? 120 : 0) + extraH + 120;
            var card = Modal(stage, w, h, out root, null, "Result");
            float y = 44;
            if (emoji != null) { var e = Emoji(card, emoji, w / 2, y + 48, 100); ArcFx.Pop(e, 0.45f, 0.15f); y += 110; }
            if (kicker != null) { Txt(card, kicker.ToUpperInvariant(), 20, Heavy, A(InkSoft, 0.85f), TextAnchor.MiddleCenter, 40, y, w - 80, 30); y += 36; }
            Fit(Txt(card, title, 54, Display, Ink, TextAnchor.MiddleCenter, 30, y, w - 60, 70), 26); y += 84;
            if (stars >= 0) { Stars(card, stars, 3, w / 2, y + 44, 84, true); PlayStars(stars); y += 110; }
            if (!string.IsNullOrEmpty(body)) { Txt(card, body, 25, Body, InkSoft, TextAnchor.UpperCenter, 60, y, w - 120, 92); y += 100; }
            if (stats != null && stats.Length > 0)
            {
                float sw = Mathf.Min(170, (w - 80) / stats.Length - 12), sx = (w - (sw + 12) * stats.Length + 12) / 2;
                foreach (var (icon, label, value) in stats)
                {
                    var bub = Panel(card, SidUI.Hex("#F6EBD8"), sx, y, sw, 96, SidUI.RoundLg, "Stat " + label);
                    Txt(bub.transform, value, 32, Display, Ink, TextAnchor.MiddleCenter, 0, 10, sw, 44);
                    Fit(Txt(bub.transform, label, 18, Bold, InkSoft, TextAnchor.MiddleCenter, 6, 54, sw - 12, 30), 12);
                    sx += sw + 12;
                }
                y += 120;
            }
            if (extra != null) { extra(card, y); y += extraH; }
            Buttons(card, buttons, w, h - 108);
            return card;
        }

        /// <summary>Short, picture-first instructions: one icon and a few words per step.</summary>
        public static GameObject Help(RectTransform stage, string title, (string emoji, string text)[] steps, Action onClose)
        {
            float w = 860, h = 210 + steps.Length * 92;
            GameObject root = null;
            var card = Modal(stage, w, h, out root, () => onClose?.Invoke(), "Help");
            Txt(card, title, 50, Display, Ink, TextAnchor.MiddleCenter, 40, 40, w - 80, 70);
            float y = 130;
            for (int i = 0; i < steps.Length; i++)
            {
                var row = Panel(card, SidUI.Hex("#FBF1E0"), 60, y, w - 120, 80, SidUI.RoundLg, "Step");
                Emoji(row.transform, steps[i].emoji, 50, 40, 58);
                Txt(row.transform, steps[i].text, 26, Bold, Ink, TextAnchor.MiddleLeft, 100, 0, w - 240, 80);
                ArcFx.Pop(row, 0.3f, 0.05f + i * 0.06f);
                y += 92;
            }
            var b = Btn(card, "Got it!", () => onClose?.Invoke(), Look.Sage, w / 2 - 150, h - 100, 300, 72, 28);
            return root;
        }

        /// <summary>The pause card: Resume, and whichever of Restart / How to play / Quit to menu the game offers.</summary>
        public static GameObject Pause(RectTransform stage, Action onResume, Action onRestart, Action onHelp, Action onQuit)
        {
            float w = 640; int extra = (onRestart != null ? 1 : 0) + (onHelp != null ? 1 : 0) + (onQuit != null ? 1 : 0);
            float h = 260 + extra * 84;
            var card = Modal(stage, w, h, out var root, () => onResume?.Invoke(), "Pause");
            Icon(card, "pause", Ink, w / 2 - 110, 82, 50);
            Txt(card, "Paused", 54, Display, Ink, TextAnchor.MiddleLeft, w / 2 - 70, 46, 300, 72);
            float y = 140;
            Btn(card, "Resume", () => onResume?.Invoke(), Look.Sage, 80, y, w - 160, 76, 28, "play"); y += 96;
            if (onRestart != null) { ConfirmBtn(card, "Restart", "Tap again to restart", onRestart, 80, y, w - 160, "restart"); y += 84; }
            if (onHelp != null) { Btn(card, "How to play", onHelp, Look.Cream, 80, y, w - 160, 68, 24, "question"); y += 84; }
            if (onQuit != null) { ConfirmBtn(card, "Quit to menu", "Tap again to quit", onQuit, 80, y, w - 160, "home"); y += 84; }
            return root;
        }

        /// <summary>A button that asks for a second tap before doing something you'd lose progress over.</summary>
        public static Button ConfirmBtn(Transform parent, string label, string confirm, Action onConfirm, float x, float y, float w, string icon)
        {
            Button b = null; float armedAt = -10;
            b = Btn(parent, label, () =>
            {
                if (Time.unscaledTime - armedAt < 2.5f) { onConfirm?.Invoke(); return; }
                armedAt = Time.unscaledTime; SetText(b, confirm); Restyle(b, Look.Coral);
                SidArcadeMachine.Current?.Later(2.5f, () => { if (b) { SetText(b, label); Restyle(b, Look.Cream); } });
            }, Look.Cream, x, y, w, 68, 24, icon);
            return b;
        }

        // ------------------------------------------------------------------ screens shared by several games
        /// <summary>A game's title screen: big name, tagline, a hero picture area and a content area for the picker
        /// and Play button.  Returns the hero (centred, 760 x 300) and content (centred, 1100 x 330) rects.</summary>
        public static void TitleScreen(RectTransform stage, string title, string tagline, out RectTransform hero, out RectTransform content, Action onHelp)
        {
            hero = Box(stage, "Hero", ArcGame.W / 2 - 380, 30, 760, 300);
            ArcFx.Bob(hero, 6, 0.35f);
            var t = Txt(stage, title, 86, Display, Ink, TextAnchor.MiddleCenter, 200, 340, ArcGame.W - 400, 110, "Title");
            var sh = t.gameObject.AddComponent<Shadow>(); sh.effectColor = A(Line, 1); sh.effectDistance = new Vector2(0, -6);
            if (tagline != null) Txt(stage, tagline, 28, Bold, InkSoft, TextAnchor.MiddleCenter, 200, 450, ArcGame.W - 400, 44, "Tagline");
            content = Box(stage, "Content", ArcGame.W / 2 - 550, 520, 1100, 360);
            if (onHelp != null) Btn(stage, "How to play", onHelp, Look.Cream, ArcGame.W - 300, 24, 270, 64, 24, "question");
        }

        /// <summary>Difficulty tabs (radio cards).  Returns the tab buttons; call <see cref="SelectTab"/> to move the highlight.</summary>
        public static List<Button> Tabs(Transform parent, float x, float y, float w, (string name, string emoji, int count)[] items, int selected, Action<int> onSelect, Action<int> onDouble = null)
        {
            var list = new List<Button>();
            float gap = 16, tw = (w - gap * (items.Length - 1)) / items.Length;
            for (int i = 0; i < items.Length; i++)
            {
                int k = i;
                var b = Btn(parent, null, () => onSelect(k), Look.Cream, x + i * (tw + gap), y, tw, 128, 24, null, null, false);
                var face = b.transform.Find("Face");
                UnityEngine.Object.Destroy(face.Find("HStack").gameObject);
                Emoji(face, items[i].emoji, tw / 2, 40, 54);
                Fit(Txt(face, items[i].name, 26, Heavy, Ink, TextAnchor.MiddleCenter, 8, 70, tw - 16, 34, "Name"), 14);
                if (items[i].count > 0)
                {
                    var c = Panel(face, Good, tw - 64, 8, 56, 30, SidUI.Pill, "Count");
                    Icon(c.transform, "check", Color.white, 16, 15, 18);
                    Txt(c.transform, items[i].count.ToString(), 18, Heavy, Color.white, TextAnchor.MiddleCenter, 24, 0, 30, 30);
                }
                list.Add(b);
            }
            SelectTab(list, selected);
            return list;
        }

        public static void SelectTab(List<Button> tabs, int selected)
        {
            for (int i = 0; i < tabs.Count; i++)
            {
                bool on = i == selected;
                tabs[i].GetComponent<Image>().color = on ? SageDark : Line;
                tabs[i].targetGraphic.color = on ? SidUI.Hex("#E4F5EC") : Card;
                tabs[i].transform.localScale = Vector3.one * (on ? 1.04f : 1);
                var n = tabs[i].transform.Find("Face/Name")?.GetComponent<Text>(); if (n) n.color = on ? SageDark : Ink;
            }
        }

        /// <summary>The slim HUD bar along the top of a game (cream, rounded).  Returns the bar.</summary>
        public static RectTransform Hud(RectTransform stage, float h = 84)
        {
            Shadow(stage, 20, 10, ArcGame.W - 40, h, 0.18f, 12);
            var bar = Panel(stage, Card, 20, 10, ArcGame.W - 40, h, SidUI.RoundLg, "HUD");
            var o = bar.gameObject.AddComponent<Outline>(); o.effectColor = A(Line, 1); o.effectDistance = new Vector2(2, -2);
            return (RectTransform)bar.transform;
        }

        /// <summary>A small flag in the HUD: emoji + text.</summary>
        public static Text Badge(Transform parent, string emoji, string text, float x, float y, float w, float h = 56)
        {
            var p = Panel(parent, SidUI.Hex("#F6EBD8"), x, y, w, h, SidUI.Pill, "Badge");
            if (emoji != null) Emoji(p.transform, emoji, h * 0.6f, h / 2, h * 0.75f);
            return Fit(Txt(p.transform, text, (int)(h * 0.42f), Heavy, Ink, TextAnchor.MiddleLeft, emoji != null ? h * 1.1f : 16, 0, w - (emoji != null ? h * 1.1f : 16) - 12, h), 12);
        }

        /// <summary>Confetti scraps falling over the stage.</summary>
        public static void Confetti(RectTransform stage, int count = 46)
        {
            var layer = Box(stage, "Confetti", 0, 0, ArcGame.W, ArcGame.H);
            var cols = new[] { Neon, Teal, Gold, Coral, Sage, Violet };
            var rnd = new System.Random();
            for (int i = 0; i < count; i++)
            {
                var p = Panel(layer, cols[i % cols.Length], (float)rnd.NextDouble() * ArcGame.W, -40 - (float)rnd.NextDouble() * 200, 14, 22, SidUI.Round, "Scrap");
                var fx = ArcFx.Life(p, 2.6f + (float)rnd.NextDouble(), 0.6f);
                fx.drift = new Vector2(((float)rnd.NextDouble() - 0.5f) * 160, -(float)(rnd.NextDouble() * 120));
                fx.gravity = 420; fx.spin = ((float)rnd.NextDouble() - 0.5f) * 600;
            }
            ArcFx.Life(layer, 4.2f, 0.1f);
        }

        /// <summary>A floating message pill that fades away after a moment.</summary>
        public static GameObject Toast(RectTransform stage, string text, Color c, float cy = 150, float seconds = 1.8f, float width = 0)
        {
            float w = width > 0 ? width : Mathf.Clamp(28 + text.Length * 15, 260, 1100);
            var p = Panel(stage, c, 0, 0, w, 66, SidUI.Pill, "Toast");
            p.rectTransform.CC(ArcGame.W / 2, cy, w, 66);
            var sh = p.gameObject.AddComponent<Shadow>(); sh.effectColor = new Color(0, 0, 0, 0.25f); sh.effectDistance = new Vector2(0, -5);
            Fit(Txt(p.transform, text, 27, Heavy, Color.white, TextAnchor.MiddleCenter, 18, 0, w - 36, 66), 14);
            ArcFx.Pop(p, 0.25f); ArcFx.Life(p, seconds, 0.35f);
            return p.gameObject;
        }
    }

    /// <summary>One message pill at a time for a game (a new one replaces the old).</summary>
    public sealed class ArcToast
    {
        readonly RectTransform stage; readonly float cy; GameObject current;
        public string Last { get; private set; }
        public ArcToast(RectTransform stage, float cy = 150) { this.stage = stage; this.cy = cy; }
        public void Show(string text, Color? c = null, float seconds = 1.8f)
        {
            if (current) UnityEngine.Object.Destroy(current);
            Last = text;
            current = ArcUI.Toast(stage, text, c ?? ArcUI.A(ArcUI.Ink, 0.92f), cy, seconds);
        }
        public void Good(string t) => Show(t, ArcUI.Good);
        public void Bad(string t) => Show(t, ArcUI.Bad);
        public void Hint(string t) => Show(t, ArcUI.Hint, 2.4f);
        public void Warn(string t) => Show(t, ArcUI.Warn);
        public void Hide() { if (current) UnityEngine.Object.Destroy(current); current = null; }
    }

    /// <summary>Keyboard helpers for the games (the old Input Manager, like the rest of the game).</summary>
    public static class ArcInput
    {
        /// <summary>Letters typed this frame, upper-cased.</summary>
        public static IEnumerable<char> Letters()
        {
            foreach (char c in Input.inputString)
                if (c >= 'a' && c <= 'z') yield return (char)(c - 32);
                else if (c >= 'A' && c <= 'Z') yield return c;
        }
        public static bool Down(KeyCode k) => Input.GetKeyDown(k);
        public static bool Enter => Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter);
    }

    /// <summary>Arcade records (best scores, completions, chosen difficulty, saved quilts), kept the way the web games
    /// kept theirs in localStorage: per computer, in sidney_arcade.txt next to the game's settings (SidSave.Dir, so
    /// -sidneySaveDir runs stay isolated).  One "game.key=value" line each.</summary>
    public static class SidArcadeRecords
    {
        static Dictionary<string, string> data;
        static string Path => System.IO.Path.Combine(SidSave.Dir, "sidney_arcade.txt");
        static Dictionary<string, string> Data
        {
            get
            {
                if (data != null) return data;
                data = new Dictionary<string, string>();
                try
                {
                    if (System.IO.File.Exists(Path))
                        foreach (var line in System.IO.File.ReadAllLines(Path))
                        { int eq = line.IndexOf('='); if (eq > 0) data[line.Substring(0, eq)] = line.Substring(eq + 1); }
                }
                catch (Exception e) { Debug.LogWarning("Arcade records unreadable: " + e.Message); }
                return data;
            }
        }
        static void Save()
        {
            try
            {
                var lines = new List<string>(); foreach (var kv in Data) lines.Add(kv.Key + "=" + kv.Value);
                System.IO.Directory.CreateDirectory(SidSave.Dir);
                System.IO.File.WriteAllLines(Path, lines);
            }
            catch (Exception e) { Debug.LogWarning("Arcade records not saved: " + e.Message); }
        }
        static string K(string game, string key) => game + "." + key;
        public static string Str(string game, string key, string def = "") => Data.TryGetValue(K(game, key), out var v) ? v : def;
        public static void SetStr(string game, string key, string v)
        {
            v = (v ?? "").Replace('\n', ' ').Replace('\r', ' ');
            if (Data.TryGetValue(K(game, key), out var old) && old == v) return;
            Data[K(game, key)] = v; Save();
        }
        public static int Int(string game, string key, int def = 0) => int.TryParse(Str(game, key, null), out var n) ? n : def;
        public static void SetInt(string game, string key, int v) => SetStr(game, key, v.ToString());
        public static void Best(string game, string key, int v) { if (v > Int(game, key)) SetInt(game, key, v); }
        public static int Completions(string game) => Int(game, "done");
        public static void Completed(string game) => SetInt(game, "done", Completions(game) + 1);
    }
}
