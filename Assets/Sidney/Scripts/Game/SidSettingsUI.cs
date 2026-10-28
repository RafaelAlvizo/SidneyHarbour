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

    // Small mesh icons stay sharp at every canvas scale without relying on OS glyphs.
    internal sealed class SidSettingsIcon : MaskableGraphic
    {
        internal string Kind;
        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear(); var r = rectTransform.rect; var tint = color;
            Vector2 P(float x, float y) => new Vector2(r.xMin + x * r.width, r.yMin + y * r.height);
            void Line(float x, float y, float xx, float yy, float width = .09f)
            {
                Vector2 a = P(x, y), b = P(xx, yy), n = new Vector2(-(b-a).y, (b-a).x).normalized * r.width * width / 2;
                int i = vh.currentVertCount; vh.AddVert(a-n, tint, Vector2.zero); vh.AddVert(a+n, tint, Vector2.zero);
                vh.AddVert(b+n, tint, Vector2.zero); vh.AddVert(b-n, tint, Vector2.zero); vh.AddTriangle(i,i+1,i+2); vh.AddTriangle(i,i+2,i+3);
            }
            void Disc(float x, float y, float radius)
            {
                for (int j=0;j<24;j++) { float a=j*Mathf.PI/12, b=(j+1)*Mathf.PI/12; int i=vh.currentVertCount;
                    vh.AddVert(P(x,y),tint,Vector2.zero); vh.AddVert(P(x+Mathf.Cos(a)*radius,y+Mathf.Sin(a)*radius),tint,Vector2.zero);
                    vh.AddVert(P(x+Mathf.Cos(b)*radius,y+Mathf.Sin(b)*radius),tint,Vector2.zero); vh.AddTriangle(i,i+1,i+2); }
            }
            void Triangle(float x, float y, float xx, float yy, float xxx, float yyy)
            {
                int i = vh.currentVertCount; vh.AddVert(P(x,y), tint, Vector2.zero);
                vh.AddVert(P(xx,yy), tint, Vector2.zero); vh.AddVert(P(xxx,yyy), tint, Vector2.zero); vh.AddTriangle(i,i+1,i+2);
            }
            if (Kind == "arrow") { Line(.35f,.2f,.65f,.5f); Line(.65f,.5f,.35f,.8f); }
            else if (Kind == "graphics") { Line(.12f,.3f,.88f,.3f); Line(.12f,.3f,.12f,.85f); Line(.12f,.85f,.88f,.85f); Line(.88f,.85f,.88f,.3f); Line(.5f,.3f,.5f,.12f); Line(.28f,.12f,.72f,.12f); }
            else if (Kind == "comfort") { Disc(.5f,.76f,.16f); Line(.25f,.18f,.38f,.43f,.15f); Line(.38f,.43f,.62f,.43f,.15f); Line(.62f,.43f,.75f,.18f,.15f); }
            else if (Kind == "mic") { Line(.5f,.44f,.5f,.82f,.23f); Disc(.5f,.82f,.115f); Disc(.5f,.44f,.115f); Line(.23f,.55f,.23f,.32f,.06f); Line(.23f,.32f,.5f,.2f,.06f); Line(.5f,.2f,.77f,.32f,.06f); Line(.77f,.32f,.77f,.55f,.06f); Line(.5f,.2f,.5f,.06f,.06f); Line(.32f,.06f,.68f,.06f,.06f); }
            else if (Kind == "controls") { Line(.22f,.65f,.78f,.65f,.34f); Line(.22f,.65f,.12f,.28f,.22f); Line(.78f,.65f,.88f,.28f,.22f); var old=tint; tint=PaperColor; Line(.2f,.62f,.4f,.62f,.05f); Line(.3f,.52f,.3f,.72f,.05f); Disc(.7f,.67f,.04f); Disc(.8f,.56f,.04f); tint=old; }
            else if (Kind == "music") { Line(.35f,.22f,.35f,.8f); Line(.35f,.8f,.78f,.9f); Line(.78f,.9f,.78f,.32f); Disc(.22f,.22f,.14f); Disc(.65f,.32f,.14f); }
            else if (Kind == "gear") { for(int j=0;j<8;j++) { float a=j*Mathf.PI/4, b=(j+1)*Mathf.PI/4; Line(.5f+Mathf.Cos(a)*.26f,.5f+Mathf.Sin(a)*.26f,.5f+Mathf.Cos(b)*.26f,.5f+Mathf.Sin(b)*.26f,.15f); Line(.5f+Mathf.Cos(a)*.26f,.5f+Mathf.Sin(a)*.26f,.5f+Mathf.Cos(a)*.42f,.5f+Mathf.Sin(a)*.42f,.16f); } }
            else if (Kind == "ambience") { Disc(.35f,.65f,.2f); Disc(.7f,.48f,.18f); Line(.35f,.65f,.35f,.12f); Line(.7f,.48f,.7f,.12f); Line(.12f,.12f,.88f,.12f); }
            else if (Kind == "effects") { for(int j=0;j<6;j++) { float a=j*Mathf.PI/3; Line(.5f,.5f,.5f+Mathf.Cos(a)*.4f,.5f+Mathf.Sin(a)*.4f,.12f); } }
            else { Line(.12f,.5f,.36f,.5f,.28f); Triangle(.3f,.36f,.62f,.15f,.62f,.85f); Triangle(.3f,.36f,.62f,.85f,.3f,.64f); Line(.76f,.3f,.84f,.5f,.06f); Line(.84f,.5f,.76f,.7f,.06f); Line(.87f,.17f,.98f,.5f,.05f); Line(.98f,.5f,.87f,.83f,.05f); }
        }
        static Color PaperColor => SidSettingsUI.Paper;
    }
}
