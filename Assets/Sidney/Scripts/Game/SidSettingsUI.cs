using System.Collections.Generic;
using System;
using UnityEngine;
using UnityEngine.UI;

namespace SidneyHarbor.Game
{
    // Settings-only styling. Other game windows continue to use the shared UI kit.
    internal static class SidSettingsUI
    {
        internal static readonly Color Green = SidUI.Hex("#009D79"), Mint = SidUI.Hex("#DFEEE4"),
            Paper = SidUI.Hex("#FAF7F1"), Ink = SidUI.Hex("#492B25"), Track = SidUI.Hex("#E5E0D8");

        internal static Text Text(Transform parent, string text, int size = 28, Color? color = null)
        {
            var t = SidUI.Label(parent, text, size, SidUI.Bold, color ?? Ink);
            t.resizeTextForBestFit = true; t.resizeTextMinSize = 16; t.resizeTextMaxSize = t.fontSize;
            t.verticalOverflow = VerticalWrapMode.Truncate;
            return t;
        }

        internal static RectTransform Window(string title, string icon, out GameObject root, Vector2 size, Action close, string subtitle = null)
        {
            var dim = SidUI.Panel(SidUI.RootRT, new Color(0, 0, 0, 0.12f), null, "Modal " + title);
            dim.sprite = null; ((RectTransform)dim.transform).Fill(); root = dim.gameObject;
            var card = SidUI.Panel(dim.transform, Paper, SidUI.RoundLg, "Card", true);
            var r = ((RectTransform)card.transform).At(new Vector2(.5f, .5f), Vector2.zero, size);
            var fit = card.gameObject.AddComponent<SidScreenFit>(); fit.designSize = size; fit.Refresh();
            var badge = SidUI.Panel(r, Ink, SidUI.Circle, "Heading badge");
            ((RectTransform)badge.transform).At(new Vector2(0, 1), new Vector2(40, -24), new Vector2(76, 76));
            Icon(badge.transform, icon, Color.white).Fill(15);
            Text(r, title, 52).rectTransform.Place(new Vector2(0, 1), Vector2.one, new Vector2(144, -94), new Vector2(-130, -22));
            if (subtitle != null)
                Text(r, subtitle, 25, SidUI.InkSoft).rectTransform.Place(new Vector2(0, 1), Vector2.one, new Vector2(144, -142), new Vector2(-110, -94));
            var x = SidUI.CloseButton(r, close, 70);
            ((RectTransform)x.transform).At(Vector2.one, new Vector2(-30, -24), new Vector2(70, 70));
            var body = SidUI.New("Body", r);
            body.Place(Vector2.zero, Vector2.one, new Vector2(32, 24), new Vector2(-32, subtitle == null ? -112 : -166));
            return body;
        }

        internal static RectTransform Icon(Transform parent, string kind, Color color)
        {
            var r = SidUI.New("Icon " + kind, parent);
            var graphic = r.gameObject.AddComponent<SidSettingsIcon>(); graphic.Kind = kind; graphic.color = color; graphic.raycastTarget = false;
            return r;
        }

        internal static void Heading(Transform parent, string label, string icon = null, float height = 60)
        {
            var bar = SidUI.Panel(parent, Mint, SidUI.Pill, "Heading " + label);
            ((RectTransform)bar.transform).Size(0, height);
            if (icon != null) Icon(bar.transform, icon, Green).At(new Vector2(0, .5f), new Vector2(20, 0), new Vector2(44, 44));
            Text(bar.transform, label, 34, Green).rectTransform.Fill(10).offsetMin = new Vector2(icon == null ? 20 : 84, 4);
        }

        internal static RectTransform Row(Transform parent, string label, float height = 68, float labelWidth = 330)
        {
            var row = SidUI.HStack(parent, 20); row.name = label; row.Size(0, height);
            if (!string.IsNullOrEmpty(label)) Text(row, label).rectTransform.Size(labelWidth, height);
            return row;
        }

        internal static Button Button(Transform parent, string label, Action click, float height = 64)
        {
            var b = SidUI.Button(parent, label, click, SidUI.Style.Secondary, 27, 0, height);
            ((RectTransform)b.transform).Flex(1);
            Paint(b, false); return b;
        }

        internal static void Paint(Button b, bool selected)
        {
            var c = b.colors; c.normalColor = selected ? Green : Paper; c.selectedColor = c.normalColor;
            c.highlightedColor = selected ? SidUI.Hex("#008E6D") : Mint; c.pressedColor = Mint; b.colors = c;
            b.targetGraphic.color = Color.white;
            b.GetComponent<Image>().color = selected ? Green : Track;
            foreach (var t in b.GetComponentsInChildren<Text>()) t.color = selected ? Color.white : Ink;
        }

        internal static void Choices(Transform parent, string label, string[] names, Func<int> selected, Action<int> choose, float labelWidth = 330)
        {
            var row = Row(parent, label, 72, labelWidth); var buttons = new Button[names.Length];
            void PaintAll() { for (int j = 0; j < buttons.Length; j++) Paint(buttons[j], selected() == j); }
            for (int j = 0; j < names.Length; j++) { int k = j; buttons[j] = Button(row, names[j], () => { choose(k); PaintAll(); }); }
            PaintAll();
        }

        internal static Text Slider(Transform parent, string label, float value, Action<float> set, float captionWidth = 330, string icon = null, float height = 68)
        {
            var row = Row(parent, "", height);
            if (icon != null) Icon(row, icon, Ink).Size(44, 44);
            var caption = Text(row, label); caption.rectTransform.Size(captionWidth - (icon == null ? 0 : 64), height);
            var area = SidUI.New("Slider", row); area.Size(0, 48).Flex(1);
            var track = SidUI.Panel(area, Track, SidUI.Pill, "Track");
            ((RectTransform)track.transform).Place(new Vector2(0, .5f), new Vector2(1, .5f), new Vector2(18, -10), new Vector2(-18, 10));
            var fill = SidUI.Panel(track.transform, Green, SidUI.Pill, "Fill");
            ((RectTransform)fill.transform).Fill();
            var handle = SidUI.Panel(track.transform, Color.white, SidUI.Circle, "Handle");
            ((RectTransform)handle.transform).sizeDelta = new Vector2(42, 42);
            var outline = handle.gameObject.AddComponent<Outline>(); outline.effectColor = new Color(0, 0, 0, .16f);
            var slider = area.gameObject.AddComponent<UnityEngine.UI.Slider>(); slider.fillRect = (RectTransform)fill.transform;
            slider.handleRect = (RectTransform)handle.transform; slider.targetGraphic = handle; slider.value = Mathf.Clamp01(value);
            var pill = SidUI.Panel(row, SidUI.Hex("#EEE6DB"), SidUI.Pill, "Percentage"); ((RectTransform)pill.transform).Size(100, 44);
            var percentage = Text(pill.transform, Mathf.RoundToInt(slider.value * 100) + "%", 25); percentage.alignment = TextAnchor.MiddleCenter; percentage.rectTransform.Fill();
            slider.onValueChanged.AddListener(v => { set(v); percentage.text = Mathf.RoundToInt(v * 100) + "%"; });
            return caption;
        }

        internal static void Toggle(Transform parent, string label, bool value, Action<bool> set, bool right = false, float height = 68)
        {
            var row = Row(parent, "", height);
            if (right) Text(row, label).rectTransform.Size(0, height).Flex(1);
            var box = SidUI.Panel(row, value ? Green : Track, SidUI.Pill, "Toggle " + label); ((RectTransform)box.transform).Size(94, 48);
            var knob = SidUI.Icon(box.transform, SidUI.Circle, Color.white, 40); var kr = (RectTransform)knob.transform;
            void Paint() { box.color = value ? Green : Track; kr.At(new Vector2(value ? .75f : .25f, .5f), Vector2.zero, new Vector2(40, 40)); kr.pivot = new Vector2(.5f, .5f); }
            Paint();
            box.gameObject.AddComponent<Button>().onClick.AddListener(() => { value = !value; set(value); Paint(); SidAudio.Click(); });
            if (!right) Text(row, label).rectTransform.Size(0, height).Flex(1);
        }
    }

    // The Settings icons are drawn once into small anti-aliased textures from distance fields (smooth round-capped strokes, one stroke weight
    // for the whole set) and shown tinted, so they stay clean at every canvas scale instead of the jagged hard-edged polygons they were.
    internal sealed class SidSettingsIcon : MaskableGraphic
    {
        string kind;
        internal string Kind { get => kind; set { kind = value; SetMaterialDirty(); SetVerticesDirty(); } }
        public override Texture mainTexture => SidSettingsIconArt.Get(kind);
        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear(); var r = rectTransform.rect; if (r.width < 1 || r.height < 1) return;
            // keep the artwork square inside whatever box it is given, centred
            float side = Mathf.Min(r.width, r.height); var c = r.center; var h = side / 2;
            vh.AddVert(new Vector2(c.x - h, c.y - h), color, new Vector2(0, 0)); vh.AddVert(new Vector2(c.x - h, c.y + h), color, new Vector2(0, 1));
            vh.AddVert(new Vector2(c.x + h, c.y + h), color, new Vector2(1, 1)); vh.AddVert(new Vector2(c.x + h, c.y - h), color, new Vector2(1, 0));
            vh.AddTriangle(0, 1, 2); vh.AddTriangle(0, 2, 3);
        }
    }

    internal static class SidSettingsIconArt
    {
        const int N = 128; const float W = .085f;            // texture size, the shared stroke weight (fraction of the icon)
        static readonly Dictionary<string, Texture2D> cache = new Dictionary<string, Texture2D>();

        internal static Texture2D Get(string kind)
        {
            kind = kind ?? "audio";
            if (cache.TryGetValue(kind, out var t) && t) return t;
            var shape = Shape(kind); var px = new Color32[N * N];
            for (int y = 0; y < N; y++)
                for (int x = 0; x < N; x++)
                {
                    float d = shape(new Vector2((x + .5f) / N, (y + .5f) / N));
                    px[y * N + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(Mathf.Clamp01(.5f - d * N) * 255));
                }
            t = new Texture2D(N, N, TextureFormat.RGBA32, true) { name = "Settings icon " + kind, wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear, hideFlags = HideFlags.HideAndDontSave };
            t.SetPixels32(px); t.Apply(true); cache[kind] = t;
            return t;
        }

        // ---- distance helpers (negative inside), in 0..1 icon space, y up
        static float Capsule(Vector2 p, float ax, float ay, float bx, float by, float r)
        {
            Vector2 a = new Vector2(ax, ay), b = new Vector2(bx, by), pa = p - a, ba = b - a;
            float h = Mathf.Clamp01(Vector2.Dot(pa, ba) / Mathf.Max(1e-6f, Vector2.Dot(ba, ba)));
            return (pa - ba * h).magnitude - r;
        }
        static float Disc(Vector2 p, float x, float y, float r) => (p - new Vector2(x, y)).magnitude - r;
        static float Ring(Vector2 p, float x, float y, float r, float w) => Mathf.Abs((p - new Vector2(x, y)).magnitude - r) - w / 2;
        static float Rect(Vector2 p, float x, float y, float hx, float hy, float rad)
        {
            var q = new Vector2(Mathf.Abs(p.x - x) - (hx - rad), Mathf.Abs(p.y - y) - (hy - rad));
            return new Vector2(Mathf.Max(q.x, 0), Mathf.Max(q.y, 0)).magnitude + Mathf.Min(Mathf.Max(q.x, q.y), 0) - rad;
        }
        static float Outline(float d, float w) => Mathf.Abs(d) - w / 2;
        static float Poly(Vector2 p, params float[] xy)
        {
            int n = xy.Length / 2; float best = float.MaxValue; bool inside = false;
            for (int i = 0, j = n - 1; i < n; j = i++)
            {
                Vector2 a = new Vector2(xy[i * 2], xy[i * 2 + 1]), b = new Vector2(xy[j * 2], xy[j * 2 + 1]);
                if (((a.y > p.y) != (b.y > p.y)) && (p.x < (b.x - a.x) * (p.y - a.y) / (b.y - a.y) + a.x)) inside = !inside;
                Vector2 pa = p - a, ba = b - a; float h = Mathf.Clamp01(Vector2.Dot(pa, ba) / Mathf.Max(1e-6f, Vector2.Dot(ba, ba)));
                best = Mathf.Min(best, (pa - ba * h).magnitude);
            }
            return inside ? -best : best;
        }
        static float Star(Vector2 p, float x, float y, float outer, float inner)
        {
            var pts = new float[16];
            for (int i = 0; i < 8; i++) { float a = i * Mathf.PI / 4, r = i % 2 == 0 ? outer : inner; pts[i * 2] = x + Mathf.Cos(a) * r; pts[i * 2 + 1] = y + Mathf.Sin(a) * r; }
            return Poly(p, pts) - .012f;
        }
        // ---- the Controls icon, traced from the reference pad (reference pixels x 232..688, y 112..430 map to the icon's square, aspect kept)
        static float PadX(float px) => .055f + (px - 232f) / 456f * .89f;
        static float PadY(float py) => .5f + ((430f - py) - 159f) * .89f / 456f;
        static float PadR(float r) => r / 456f * .96f;
        static System.Func<Vector2, float> Pad()
        {
            // outline of the body, clockwise from the top-left bumper: bumpers, outer grips, the curved underside between them
            float[] outline = { 292,140, 318,120, 345,115, 380,122, 402,136, 440,140, 480,140, 520,136, 542,122, 575,115, 605,120, 630,140, 662,200, 684,290, 688,350, 676,405, 655,428,
                630,425, 600,395, 565,360, 520,347, 460,343, 400,347, 355,360, 320,395, 290,425, 265,428, 245,405, 234,350, 238,290, 260,200 };
            int n = outline.Length / 2; var line = new List<Vector2>();
            Vector2 Pt(int i) { i = (i % n + n) % n; return new Vector2(PadX(outline[i * 2]), PadY(outline[i * 2 + 1])); }
            for (int i = 0; i < n; i++)                           // Catmull-Rom through the points: a smooth closed curve
                for (int t = 0; t < 8; t++)
                {
                    float u = t / 8f, u2 = u * u, u3 = u2 * u; Vector2 a = Pt(i - 1), b = Pt(i), c = Pt(i + 1), d = Pt(i + 2);
                    line.Add(.5f * ((2 * b) + (-a + c) * u + (2 * a - 5 * b + 4 * c - d) * u2 + (-a + 3 * b - 3 * c + d) * u3));
                }
            line.Add(line[0]);
            var pts = line.ToArray(); const float body = .09f;                  // the same stroke weight as the rest of the set; the details are solid, like theirs
            float lx = PadX(335), ly = PadY(202), gx = PadX(455), gy = PadY(206), dx = PadX(390), dy = PadY(282), rx = PadX(517), ry = PadY(282);
            return p =>
            {
                float best = float.MaxValue;
                for (int i = 0; i + 1 < pts.Length; i++)
                {
                    Vector2 a = pts[i], ba = pts[i + 1] - a, pa = p - a;
                    float h = Mathf.Clamp01(Vector2.Dot(pa, ba) / Mathf.Max(1e-8f, Vector2.Dot(ba, ba)));
                    best = Mathf.Min(best, (pa - ba * h).magnitude);
                }
                return U(best - body / 2,
                    Disc(p, lx, ly, .062f), Disc(p, rx, ry, .062f),                                              // the two sticks
                    Disc(p, gx, gy, .045f),                                                                      // guide button
                    Disc(p, PadX(410), PadY(207), .024f), Disc(p, PadX(509), PadY(207), .024f),                    // back / start
                    Capsule(p, dx - .04f, dy, dx + .04f, dy, .025f), Capsule(p, dx, dy - .04f, dx, dy + .04f, .025f),   // d-pad
                    Disc(p, PadX(582), PadY(170), .038f), Disc(p, PadX(553), PadY(201), .038f), Disc(p, PadX(615), PadY(201), .038f), Disc(p, PadX(582), PadY(232), .038f)); // face buttons
            };
        }
        // Comfort & accessibility: a round head over a thick, round-topped arch (the body with its arms and legs), drawn as one smooth curve
        static System.Func<Vector2, float> Person()
        {
            float[] c = { .21f, .18f, .27f, .31f, .34f, .41f, .42f, .46f, .58f, .46f, .66f, .41f, .73f, .31f, .79f, .18f };
            int n = c.Length / 2; var line = new List<Vector2>();
            Vector2 Pt(int i) { i = Mathf.Clamp(i, 0, n - 1); return new Vector2(c[i * 2], c[i * 2 + 1]); }
            for (int i = 0; i < n - 1; i++)
                for (int t = 0; t < 10; t++)
                {
                    float u = t / 10f, u2 = u * u, u3 = u2 * u; Vector2 a = Pt(i - 1), b = Pt(i), e = Pt(i + 1), d = Pt(i + 2);
                    line.Add(.5f * ((2 * b) + (-a + e) * u + (2 * a - 5 * b + 4 * e - d) * u2 + (-a + 3 * b - 3 * e + d) * u3));
                }
            line.Add(Pt(n - 1)); var pts = line.ToArray();
            return p =>
            {
                float best = float.MaxValue;
                for (int i = 0; i + 1 < pts.Length; i++)
                {
                    Vector2 a = pts[i], ba = pts[i + 1] - a, pa = p - a;
                    float h = Mathf.Clamp01(Vector2.Dot(pa, ba) / Mathf.Max(1e-8f, Vector2.Dot(ba, ba)));
                    best = Mathf.Min(best, (pa - ba * h).magnitude);
                }
                return U(Disc(p, .5f, .79f, .13f), best - .07f);
            };
        }
        static float U(params float[] d) { float m = float.MaxValue; foreach (var v in d) m = Mathf.Min(m, v); return m; }
        static float Cut(float a, float b) => Mathf.Max(a, -b);

        static System.Func<Vector2, float> Shape(string kind)
        {
            switch (kind)
            {
                case "arrow": return p => U(Capsule(p, .36f, .2f, .66f, .5f, W * .8f), Capsule(p, .66f, .5f, .36f, .8f, W * .8f));
                case "graphics":
                    return p => U(Outline(Rect(p, .5f, .6f, .4f, .27f, .07f), W), Capsule(p, .5f, .33f, .5f, .17f, W / 2), Capsule(p, .3f, .14f, .7f, .14f, W / 2));
                case "comfort": return Person();
                case "mic":
                    return p => U(Capsule(p, .5f, .52f, .5f, .7f, .15f),
                        Mathf.Max(Ring(p, .5f, .52f, .27f, W * .85f), p.y - .52f), Disc(p, .23f, .52f, W * .42f), Disc(p, .77f, .52f, W * .42f),
                        Capsule(p, .5f, .25f, .5f, .13f, W / 2), Capsule(p, .33f, .12f, .67f, .12f, W / 2));
                case "controls": return Pad();
                case "music":
                    return p => U(Capsule(p, .35f, .26f, .35f, .84f, W * .55f), Capsule(p, .75f, .34f, .75f, .9f, W * .55f), Capsule(p, .35f, .84f, .75f, .9f, W * .75f),
                        Disc(p, .24f, .26f, .135f), Disc(p, .64f, .34f, .135f));
                case "effects":
                    return p => U(Star(p, .43f, .57f, .4f, .09f), Star(p, .78f, .24f, .17f, .04f));
                case "ambience":
                    return p => U(Disc(p, .32f, .66f, .2f), Disc(p, .72f, .5f, .17f), Capsule(p, .32f, .66f, .32f, .14f, W * .5f), Capsule(p, .72f, .5f, .72f, .14f, W * .5f), Capsule(p, .1f, .13f, .9f, .13f, W * .5f));
                case "gear":
                    return p =>
                    {
                        float teeth = float.MaxValue;
                        for (int j = 0; j < 8; j++) { float a = j * Mathf.PI / 4; teeth = Mathf.Min(teeth, Capsule(p, .5f + Mathf.Cos(a) * .3f, .5f + Mathf.Sin(a) * .3f, .5f + Mathf.Cos(a) * .4f, .5f + Mathf.Sin(a) * .4f, .075f)); }
                        return Cut(U(Disc(p, .5f, .5f, .32f), teeth), Disc(p, .5f, .5f, .14f));
                    };
                default:   // "audio": a loudspeaker with two sound waves
                    return p =>
                    {
                        float body = Poly(p, .08f, .4f, .26f, .4f, .46f, .2f, .46f, .8f, .26f, .6f, .08f, .6f) - .02f;
                        return U(body, Wave(p, .2f), Wave(p, .35f));
                    };
            }
        }
        // an arc of a circle centred on the speaker's cone, 48 degrees either side of straight ahead, round-ended
        static float Wave(Vector2 p, float radius)
        {
            const float cx = .46f, cy = .5f; float half = 48 * Mathf.Deg2Rad;
            var v = p - new Vector2(cx, cy); float len = v.magnitude;
            float sector = len * Mathf.Cos(half) - v.x;
            float arc = Mathf.Max(Mathf.Abs(len - radius) - W * .42f, sector);
            return Mathf.Min(arc, Mathf.Min(Disc(p, cx + Mathf.Cos(half) * radius, cy + Mathf.Sin(half) * radius, W * .42f), Disc(p, cx + Mathf.Cos(half) * radius, cy - Mathf.Sin(half) * radius, W * .42f)));
        }
    }
}
