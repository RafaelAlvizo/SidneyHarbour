using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace SidneyHarbor.Game
{
    /// <summary>Window Cleaning (web WindowCleaningGame): a grimy window over a painted view, with a dull film over the
    /// whole pane and six to nine spots (smudges, fingerprints, streaks, dust, clusters).  Spray cleaner where it's dirty,
    /// then switch to the cloth: one pass lifts everything under wet glass, while dry grime only gives up a little per
    /// pass.  Done when not a trace of grime, film or spray is left; the glass then shines.  Logical space 800 x 600; the
    /// grime lives in a 400 x 300 buffer stretched over the glass.</summary>
    public sealed class ChoreWindows : ChoreGame
    {
        const int BW = 400, BH = 300, ZX = 8, ZY = 6;
        const float WipeR = 32, SoakR = 30, WetR = 46, DryErase = 0.1f, HazeDryErase = 0.16f;
        static readonly Rect Glass = new Rect(60, 54, 680, 432);
        static readonly string[] Views = { "village-street", "harbor", "cottage-bay", "island-bay", "countryside" };
        static readonly Queue<string> viewQueue = new Queue<string>();
        static string lastView;

        // the layers, in buffer pixels (y down): grime colour + alpha, film colour + alpha, damp film alpha, sprayed mask
        readonly Color32[] grimeC = new Color32[BW * BH], hazeC = new Color32[BW * BH];
        readonly float[] grimeA = new float[BW * BH], hazeA = new float[BW * BH], wetA = new float[BW * BH];
        readonly bool[] sprayed = new bool[BW * BH];
        readonly Color32[] outPx = new Color32[BW * BH];
        Texture2D tex; bool texDirty = true;
        float initGrime = 1, initHaze = 1, percent, lastProgress, sampleClock, lastDryNotice = -10, lastSprayFx;
        float[] zoneGrime = new float[ZX * ZY], zoneHaze = new float[ZX * ZY];
        bool spray = true, pressed, sprayedThisStroke, hasSprayed, finishing, idleHint;
        float dryHintUntil, finishT = -1;
        Vector2 lastB;
        Button sprayBtn, clothBtn;
        RectTransform cursorSpray, cursorCloth, glowLayer;
        Image shine;
        string phase = "play";

        public override void Build()
        {
            View(800, 600, null, SidUI.Hex("#E9DCC6"));
            ArcUI.Img(Scene, ChoreArt.Gradient(SidUI.Hex("#F3E6D2"), SidUI.Hex("#DCC7A6")), Color.white, 0, 0, 800, 600, false);
            // the window: a wooden frame, the view through the glass, the grime over it, then the glass's own sheen and bars
            ArcUI.Shadow(Scene, 48, 42, 704, 456, 0.3f, 14);
            ArcUI.Panel(Scene, SidUI.Hex("#7E5530"), 46, 40, 708, 460, SidUI.RoundLg, "Frame");
            ArcUI.Panel(Scene, SidUI.Hex("#A8743F"), 50, 44, 700, 452, SidUI.RoundLg, "Frame face");
            var glass = ArcUI.Panel(Scene, new Color(1, 1, 1, 1), Glass.x, Glass.y, Glass.width, Glass.height, SidUI.Round, "Glass");
            glass.gameObject.AddComponent<Mask>().showMaskGraphic = true;
            ArcUI.Cover(glass.transform, ChoreArt.Get("Windows/" + NextView()), 0, 0, Glass.width, Glass.height, new Color(0.94f, 0.94f, 0.94f));
            tex = new Texture2D(BW, BH, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, name = "Grime" };
            var grime = SidUI.New("Grime", glass.transform).Fill().gameObject.AddComponent<RawImage>();
            grime.texture = tex; grime.raycastTarget = false;
            glowLayer = ArcUI.Box(glass.transform, "Hints", 0, 0, Glass.width, Glass.height);
            ArcUI.Img(glass.transform, ChoreArt.Gradient(new Color(1, 1, 1, 0.14f), new Color(1, 1, 1, 0)), Color.white, 0, 0, Glass.width, Glass.height * 0.5f, false).name = "Sheen";
            shine = ArcUI.Img(glass.transform, ChoreArt.Blob(0.1f), new Color(1, 1, 1, 0), 0, -60, 200, Glass.height + 120, false);
            shine.rectTransform.localRotation = Quaternion.Euler(0, 0, -20); shine.name = "Shine";
            ArcUI.Panel(glass.transform, new Color(1, 1, 1, 0.5f), Glass.width / 2 - 1.5f, 0, 3, Glass.height, null, "Mullion").sprite = null;
            ArcUI.Panel(glass.transform, new Color(1, 1, 1, 0.5f), 0, Glass.height / 2 - 1.5f, Glass.width, 3, null, "Transom").sprite = null;
            ArcUI.Panel(Scene, SidUI.Hex("#8a5f30"), 24, 500, 752, 14, SidUI.Round, "Sill");

            sprayBtn = ArcUI.Btn(Scene, "Spray", () => SetTool(true), ArcUI.Look.Teal, 400 - 190, 532, 180, 54, 22);
            clothBtn = ArcUI.Btn(Scene, "Cloth", () => SetTool(false), ArcUI.Look.Cream, 400 + 10, 532, 180, 54, 22);
            AddIcon(sprayBtn, SprayIcon()); AddIcon(clothBtn, ClothIcon());

            cursorSpray = ArcUI.Box(Scene, "Spray cursor", 0, 0, 36, 48);
            ArcUI.Img(cursorSpray, SprayIcon(), Color.white, 0, 0, 36, 48, true);
            cursorCloth = ArcUI.Box(Scene, "Cloth cursor", 0, 0, 72, 62);
            ArcUI.Img(cursorCloth, ClothIcon(), Color.white, 0, 0, 72, 62, true);
            cursorSpray.gameObject.SetActive(false); cursorCloth.gameObject.SetActive(false);

            Generate();
            Compose();
            SetTool(true);
            Step("1"); Meter(0); Badge("0%");
            lastProgress = Time.unscaledTime;
            UpdateHint();
        }

        static string NextView()
        {
            if (viewQueue.Count == 0)
            {
                var l = new List<string>(Views); Shuffle(l);
                if (l.Count > 1 && l[0] == lastView) (l[0], l[1]) = (l[1], l[0]);
                foreach (var v in l) viewQueue.Enqueue(v);
            }
            return lastView = viewQueue.Dequeue();
        }

        static void AddIcon(Button b, Sprite s)
        {
            var row = b.transform.Find("Face/HStack");
            var ic = SidUI.Icon(row, s, Color.white, 34); ic.preserveAspect = true; ic.name = "Tool icon"; ic.transform.SetAsFirstSibling();
        }
        static Sprite SprayIcon() => ChoreArt.Path("spray", 96, 48, 64,
            ("M6 5H14Q16 5 16 7V9Q16 11 14 11H6Q4 11 4 9V7Q4 5 6 5Z", SidUI.Hex("#c96f43"), 0),
            ("M16 3H28Q31 3 31 6V10Q31 13 28 13H16Q13 13 13 10V6Q13 3 16 3Z", SidUI.Hex("#e0875a"), 0),
            ("M27 12L35 23L28 23Z", SidUI.Hex("#c96f43"), 0),
            ("M17 12H28V20H17Z", SidUI.Hex("#eef3f5"), 0),
            ("M18 19H28Q37 19 37 28V52Q37 61 28 61H18Q9 61 9 52V28Q9 19 18 19Z", SidUI.Hex("#8fd0ec"), 0),
            ("M18 19H28Q37 19 37 28V52Q37 61 28 61H18Q9 61 9 52V28Q9 19 18 19Z", SidUI.Hex("#4a9bbf"), 2),
            ("M18 30H28Q31 30 31 33V44Q31 47 28 47H18Q15 47 15 44V33Q15 30 18 30Z", Color.white, 0),
            ("M19 36H27M19 41H24", SidUI.Hex("#6bb6d6"), 2));
        static Sprite ClothIcon() => ChoreArt.Path("cloth", 112, 56, 48,
            ("M7 11Q5 4 13 4H43Q52 4 50 12L52 35Q53 44 44 44H13Q4 44 5 36Z", SidUI.Hex("#f2c46d"), 0),
            ("M7 11Q5 4 13 4H43Q52 4 50 12L52 35Q53 44 44 44H13Q4 44 5 36Z", SidUI.Hex("#d59f3c"), 2),
            ("M12 15Q28 11 45 15M10 25Q28 21 47 25M12 35Q28 31 45 35", SidUI.Hex("#d59f3c"), 1.6f),
            ("M40 4Q50 3 50 12L44 10Z", SidUI.Hex("#e7b458"), 0));

        void SetTool(bool s)
        {
            if (finishing) return;
            spray = s;
            ArcUI.Restyle(sprayBtn, s ? ArcUI.Look.Teal : ArcUI.Look.Cream);
            ArcUI.Restyle(clothBtn, !s ? ArcUI.Look.Teal : ArcUI.Look.Cream);
            dryHintUntil = 0;
            UpdateHint();
        }

        // ---------------------------------------------------------------- painting the grime (web windowCleaningUtils)
        static float RR(float a, float b) => Random.Range(a, b);

        void Blend(float[] a, Color32[] c, int x, int y, Color32 col, float alpha)
        {
            if (x < 0 || y < 0 || x >= BW || y >= BH || alpha <= 0) return;
            int i = y * BW + x;
            float da = a[i], oa = alpha + da * (1 - alpha);
            if (oa <= 0) return;
            var dc = c[i];
            c[i] = new Color32((byte)((col.r * alpha + dc.r * da * (1 - alpha)) / oa), (byte)((col.g * alpha + dc.g * da * (1 - alpha)) / oa), (byte)((col.b * alpha + dc.b * da * (1 - alpha)) / oa), 255);
            a[i] = oa;
        }

        void Radial(float[] a, Color32[] c, float cx, float cy, float r, Color32 col, float a0, float a1 = 0)
        {
            for (int y = Mathf.FloorToInt(cy - r); y <= Mathf.CeilToInt(cy + r); y++)
                for (int x = Mathf.FloorToInt(cx - r); x <= Mathf.CeilToInt(cx + r); x++)
                {
                    float d = Mathf.Sqrt((x + 0.5f - cx) * (x + 0.5f - cx) + (y + 0.5f - cy) * (y + 0.5f - cy)) / r;
                    if (d > 1) continue;
                    Blend(a, c, x, y, col, Mathf.Lerp(a0, a1, d));
                }
        }

        void Segment(float[] a, Color32[] c, Vector2 p0, Vector2 p1, float width, Color32 col, System.Func<float, float> alphaAt)
        {
            float len = Vector2.Distance(p0, p1);
            int minX = Mathf.FloorToInt(Mathf.Min(p0.x, p1.x) - width), maxX = Mathf.CeilToInt(Mathf.Max(p0.x, p1.x) + width);
            int minY = Mathf.FloorToInt(Mathf.Min(p0.y, p1.y) - width), maxY = Mathf.CeilToInt(Mathf.Max(p0.y, p1.y) + width);
            var d = p1 - p0;
            for (int y = minY; y <= maxY; y++)
                for (int x = minX; x <= maxX; x++)
                {
                    var p = new Vector2(x + 0.5f, y + 0.5f);
                    float t = len > 0 ? Mathf.Clamp01(Vector2.Dot(p - p0, d) / (len * len)) : 0;
                    float dist = Vector2.Distance(p, p0 + d * t);
                    float cov = Mathf.Clamp01(width / 2 - dist + 0.5f);
                    if (cov > 0) Blend(a, c, x, y, col, cov * alphaAt(t));
                }
        }

        void Generate()
        {
            var baseHaze = new Color32(74, 62, 46, 255);
            for (int i = 0; i < hazeA.Length; i++) { hazeA[i] = 0.42f; hazeC[i] = baseHaze; }
            for (int i = 0; i < 70; i++)
            {
                bool dark = Random.value < 0.6f; float a = RR(0.05f, 0.12f);
                Radial(hazeA, hazeC, RR(0, BW), RR(0, BH), RR(18, 60), dark ? new Color32(60, 48, 34, 255) : new Color32(210, 200, 180, 255), dark ? a : a * 0.8f);
            }
            for (int i = 0; i < 14; i++)
            {
                float x = RR(0, BW), y0 = RR(0, BH * 0.6f), len = RR(40, 120);
                Segment(hazeA, hazeC, new Vector2(x, y0), new Vector2(x + RR(-6, 6), y0 + len), RR(2, 5), new Color32(70, 58, 42, 255), t => 0.1f * (1 - t));
            }
            int count = RandInt(6, 9);
            var placed = new List<Vector2>();
            for (int i = 0; i < count; i++)
            {
                float x = 0, y = 0;
                for (int at = 0; at < 6; at++)
                {
                    x = RR(34, BW - 34); y = RR(34, BH - 34);
                    bool close = false; foreach (var p in placed) if (Vector2.Distance(p, new Vector2(x, y)) < 46) close = true;
                    if (!close) break;
                }
                placed.Add(new Vector2(x, y));
                Patch(Random.Range(0, 5), Mathf.Clamp(x, 60, BW - 60), Mathf.Clamp(y, 50, BH - 50));
            }
            for (int i = 0; i < grimeA.Length; i++) { initGrime += grimeA[i] > 6 / 255f ? grimeA[i] : 0; initHaze += hazeA[i]; }
        }

        void Patch(int type, float x, float y)
        {
            switch (type)
            {
                case 0:   // smudge
                    for (int k = RandInt(3, 5); k > 0; k--) Radial(grimeA, grimeC, x + RR(-14, 14), y + RR(-14, 14), RR(16, 30), new Color32(66, 52, 36, 255), RR(0.32f, 0.52f));
                    break;
                case 1:   // fingerprint
                {
                    var col = new Color32(56, 44, 32, 255);
                    Radial(grimeA, grimeC, x, y, RR(13, 19), col, 0.18f);
                    for (int k = RandInt(4, 6); k > 0; k--)
                    {
                        float cx = x + RR(-7, 7), cy = y + RR(-7, 7), len = RR(9, 16), ang = RR(0, 360) * Mathf.Deg2Rad, curve = RR(-18, 18);
                        var a = new Vector2(cx, cy); var e = a + new Vector2(Mathf.Cos(ang), Mathf.Sin(ang)) * len;
                        var m = (a + e) / 2 + new Vector2(Mathf.Cos(ang + Mathf.PI / 2), Mathf.Sin(ang + Mathf.PI / 2)) * curve;
                        Vector2 prev = a;
                        for (int s = 1; s <= 8; s++) { float t = s / 8f; var q = (1 - t) * (1 - t) * a + 2 * (1 - t) * t * m + t * t * e; Segment(grimeA, grimeC, prev, q, 2, col, _ => 0.5f); prev = q; }
                    }
                    break;
                }
                case 2:   // streak
                {
                    var col = new Color32(96, 98, 86, 255);
                    float len = RR(70, 150), w = RR(6, 13), ang = RR(0, 180) * Mathf.Deg2Rad, op = RR(0.3f, 0.48f);
                    var d = new Vector2(Mathf.Cos(ang), Mathf.Sin(ang)) * len / 2;
                    var p0 = new Vector2(x, y) - d; var p1 = new Vector2(x, y) + d;
                    Segment(grimeA, grimeC, p0, p1, w, col, t => t < 0.45f ? Mathf.Lerp(0.05f, op, t / 0.45f) : t > 0.55f ? Mathf.Lerp(op, 0.05f, (t - 0.55f) / 0.45f) : op);
                    var perp = new Vector2(-Mathf.Sin(ang), Mathf.Cos(ang)) * w * 0.7f;
                    Segment(grimeA, grimeC, p0 + perp, p1 + perp, w * 0.4f, col, _ => op * 0.5f);
                    break;
                }
                case 3:   // dust
                {
                    float radius = RR(28, 48);
                    for (int k = RandInt(14, 22); k > 0; k--)
                    {
                        float a = RR(0, Mathf.PI * 2), dist = Mathf.Sqrt(Random.value) * radius;
                        Radial(grimeA, grimeC, x + Mathf.Cos(a) * dist, y + Mathf.Sin(a) * dist, RR(1, 2.6f), new Color32(82, 68, 50, 255), RR(0.22f, 0.4f), RR(0.22f, 0.4f));
                    }
                    break;
                }
                default:  // cluster
                    for (int k = RandInt(4, 7); k > 0; k--) Radial(grimeA, grimeC, x + RR(-16, 16), y + RR(-16, 16), RR(4, 9), new Color32(68, 54, 38, 255), RR(0.3f, 0.5f));
                    break;
            }
        }

        void Compose()
        {
            for (int y = 0; y < BH; y++)
                for (int x = 0; x < BW; x++)
                {
                    int i = y * BW + x;
                    float ha = hazeA[i], ga = Mathf.Min(1, grimeA[i] * 1.8f), wa = wetA[i];
                    // film, then grime over it, then the damp film over both (premultiplied over)
                    float r = hazeC[i].r * ha, g = hazeC[i].g * ha, b = hazeC[i].b * ha, a = ha;
                    r = grimeC[i].r * ga + r * (1 - ga); g = grimeC[i].g * ga + g * (1 - ga); b = grimeC[i].b * ga + b * (1 - ga); a = ga + a * (1 - ga);
                    r = 205 * wa + r * (1 - wa); g = 236 * wa + g * (1 - wa); b = 248 * wa + b * (1 - wa); a = wa + a * (1 - wa);
                    if (finishT >= 0 && phase == "fade") { float k = 1 - Mathf.Clamp01(finishT / 0.8f); a *= k; r *= k; g *= k; b *= k; }
                    if (a <= 0.001f) { outPx[(BH - 1 - y) * BW + x] = new Color32(0, 0, 0, 0); continue; }
                    outPx[(BH - 1 - y) * BW + x] = new Color32((byte)Mathf.Min(255, r / a), (byte)Mathf.Min(255, g / a), (byte)Mathf.Min(255, b / a), (byte)(Mathf.Clamp01(a) * 255));
                }
            tex.SetPixels32(outPx); tex.Apply(false);
            texDirty = false;
        }

        // ---------------------------------------------------------------- spraying and wiping
        Vector2 ToBuf(Vector2 p) => new Vector2((p.x - Glass.x) / Glass.width * BW, (p.y - Glass.y) / Glass.height * BH);
        Vector2 FromBuf(Vector2 b) => new Vector2(Glass.x + b.x / BW * Glass.width, Glass.y + b.y / BH * Glass.height);
        static int Zone(float bx, float by) => Mathf.Clamp((int)(by / (BH / (float)ZY)), 0, ZY - 1) * ZX + Mathf.Clamp((int)(bx / (BW / (float)ZX)), 0, ZX - 1);

        void Spray(Vector2 b)
        {
            sprayedThisStroke = true;
            for (int y = Mathf.FloorToInt(b.y - WetR); y <= Mathf.CeilToInt(b.y + WetR); y++)
                for (int x = Mathf.FloorToInt(b.x - WetR); x <= Mathf.CeilToInt(b.x + WetR); x++)
                {
                    if (x < 0 || y < 0 || x >= BW || y >= BH) continue;
                    float d = Mathf.Sqrt((x - b.x) * (x - b.x) + (y - b.y) * (y - b.y)) / WetR;
                    if (d > 1) continue;
                    int i = y * BW + x;
                    sprayed[i] = true;
                    float a = d < 0.8f ? Mathf.Lerp(0.22f, 0.16f, d / 0.8f) : Mathf.Lerp(0.16f, 0.07f, (d - 0.8f) / 0.2f);
                    wetA[i] = a + wetA[i] * (1 - a);
                }
            for (int k = 0; k < 3; k++)
            {
                float a = RR(0, Mathf.PI * 2), r = Mathf.Sqrt(Random.value) * WetR * 0.8f;
                int x = (int)(b.x + Mathf.Cos(a) * r), y = (int)(b.y + Mathf.Sin(a) * r);
                if (x >= 0 && y >= 0 && x < BW && y < BH) wetA[y * BW + x] = Mathf.Max(wetA[y * BW + x], 0.55f);
            }
            texDirty = true;
            if (Time.unscaledTime - lastSprayFx > 0.09f)
            {
                lastSprayFx = Time.unscaledTime;
                var p = FromBuf(b);
                var mist = Pic(Scene, ChoreArt.Blob(0.1f), p.x, p.y, 30, 30, 0, new Color(0.87f, 0.96f, 0.98f, 0.5f), false, "Mist");
                var fx = ArcFx.Life(mist, 0.6f, 0.6f); mist.rectTransform.localScale = Vector3.one; ArcFx.Pop(mist, 0.6f);
                for (int k = 0; k < 2; k++)
                {
                    var d = Pic(Scene, ChoreArt.Disc(), p.x + RR(-18, 18), p.y, 4, 6.5f, 0, new Color(0.59f, 0.8f, 0.88f, 0.75f), false, "Drop");
                    var f2 = ArcFx.Life(d, RR(0.5f, 0.7f), 0.5f); f2.gravity = 90;
                }
                Sfx("splash", 0.18f);
            }
        }

        void Wipe(Vector2 a, Vector2 b, bool includeStart)
        {
            float dist = Vector2.Distance(a, b);
            if (!includeStart && dist < 1) return;
            int steps = Mathf.Max(1, Mathf.CeilToInt(dist / (WipeR * 0.4f)));
            bool dryGrime = false;
            for (int s = includeStart ? 0 : 1; s <= steps; s++)
            {
                var p = Vector2.Lerp(a, b, s / (float)steps);
                int px = Mathf.Clamp((int)p.x, 0, BW - 1), py = Mathf.Clamp((int)p.y, 0, BH - 1);
                int z = Zone(p.x, p.y);
                if (!sprayed[py * BW + px] && (zoneGrime[z] > 40 || zoneHaze[z] > 147)) dryGrime = true;
                for (int y = Mathf.FloorToInt(p.y - WipeR); y <= Mathf.CeilToInt(p.y + WipeR); y++)
                    for (int x = Mathf.FloorToInt(p.x - WipeR); x <= Mathf.CeilToInt(p.x + WipeR); x++)
                    {
                        if (x < 0 || y < 0 || x >= BW || y >= BH) continue;
                        float d = Mathf.Sqrt((x - p.x) * (x - p.x) + (y - p.y) * (y - p.y)) / WipeR;
                        if (d > 1) continue;
                        int i = y * BW + x;
                        if (sprayed[i]) { grimeA[i] = 0; hazeA[i] = 0; }
                        else
                        {
                            grimeA[i] *= 1 - DryErase * (1 - d);
                            float hz = d < 0.6f ? Mathf.Lerp(1, 0.7f, d / 0.6f) : Mathf.Lerp(0.7f, 0, (d - 0.6f) / 0.4f);
                            hazeA[i] *= 1 - HazeDryErase * hz;
                        }
                        wetA[i] = 0;
                        if (d * WipeR <= SoakR) sprayed[i] = false;
                    }
                if (Random.value < 0.06f) { var q = FromBuf(p); var sp = Pic(Scene, ChoreArt.Sparkle(), q.x, q.y, 10, 10, 0, Color.white); ArcFx.Life(sp, 0.32f, 0.3f); }
            }
            texDirty = true;
            if (dryGrime && Time.unscaledTime - lastDryNotice > 0.9f) { lastDryNotice = Time.unscaledTime; dryHintUntil = Time.unscaledTime + 2.2f; UpdateHint(); }
            if (Time.unscaledTime - lastWipeSfx > 0.25f) { lastWipeSfx = Time.unscaledTime; Sfx("scrub", 0.3f); }
        }
        float lastWipeSfx, composeClock;

        protected override void OnDown(Vector2 p)
        {
            if (finishing || !Glass.Contains(p)) return;
            pressed = true; sprayedThisStroke = false;
            var b = ToBuf(p); lastB = b;
            if (spray) Spray(b); else Wipe(b, b, true);
        }
        protected override void OnHold(Vector2 p, Vector2 delta, float dt)
        {
            if (!pressed || finishing) return;
            var b = ToBuf(new Vector2(Mathf.Clamp(p.x, Glass.xMin, Glass.xMax), Mathf.Clamp(p.y, Glass.yMin, Glass.yMax)));
            if (spray) Spray(b); else Wipe(lastB, b, false);
            lastB = b;
        }
        protected override void OnUp(Vector2 p)
        {
            if (!pressed) return;
            pressed = false;
            if (sprayedThisStroke) { hasSprayed = true; UpdateHint(); }
        }

        void Sample()
        {
            float g = 0, h = 0;
            System.Array.Clear(zoneGrime, 0, zoneGrime.Length); System.Array.Clear(zoneHaze, 0, zoneHaze.Length);
            for (int y = 0; y < BH; y++)
                for (int x = 0; x < BW; x++)
                {
                    int i = y * BW + x, z = Zone(x, y);
                    if (grimeA[i] > 6 / 255f) { g += grimeA[i]; zoneGrime[z] += grimeA[i]; }
                    if (hazeA[i] > 6 / 255f) { h += hazeA[i]; zoneHaze[z] += hazeA[i]; }
                }
            float gp = Mathf.Clamp(100 * (1 - g / initGrime), 0, 100), hp = Mathf.Clamp(100 * (1 - h / initHaze), 0, 100);
            float pc = Mathf.Min(gp, hp);
            if (pc > percent + 0.4f) { lastProgress = Time.unscaledTime; SetIdle(false); }
            percent = pc;
            bool spotless = false;
            if (pc >= 90)
            {
                spotless = true;
                for (int i = 0; i < grimeA.Length && spotless; i++) if (grimeA[i] > 10 / 255f || hazeA[i] > 10 / 255f || wetA[i] > 10 / 255f) spotless = false;
            }
            int shown = spotless ? 100 : Mathf.Min(99, Mathf.FloorToInt(pc));
            Meter(shown / 100f); Badge(shown + "%");
            if (spotless) BeginFinish();
            else if (pc >= 50 && Time.unscaledTime - lastProgress > 5) SetIdle(true);
        }

        void SetIdle(bool on)
        {
            if (idleHint == on) return;
            idleHint = on;
            SidUI.Clear(glowLayer);
            if (on)
            {
                // the three dirtiest zones glow
                var order = new List<int>();
                for (int z = 0; z < ZX * ZY; z++) order.Add(z);
                order.Sort((a, b) => (zoneGrime[b] + zoneHaze[b] + Wet(b)).CompareTo(zoneGrime[a] + zoneHaze[a] + Wet(a)));
                for (int k = 0; k < 3; k++)
                {
                    int z = order[k];
                    float cx = (z % ZX + 0.5f) / ZX * Glass.width, cy = (z / ZX + 0.5f) / ZY * Glass.height;
                    var r = ArcUI.Img(glowLayer, ChoreArt.Ring(0.25f), new Color(1, 0.94f, 0.63f, 0.5f), 0, 0, 90, 90, false);
                    r.rectTransform.CC(cx, cy, 90, 90); ArcFx.Pulse(r, 0.1f, 4);
                }
            }
            UpdateHint();
        }
        float Wet(int z) { float s = 0; int zx = z % ZX, zy = z / ZX; for (int y = zy * BH / ZY; y < (zy + 1) * BH / ZY; y += 2) for (int x = zx * BW / ZX; x < (zx + 1) * BW / ZX; x += 2) s += wetA[y * BW + x]; return s; }

        void BeginFinish()
        {
            if (finishing) return;
            finishing = true; pressed = false; phase = "fade"; finishT = 0;
            SetIdle(false);
            UpdateHint();
            Sfx("chime_soft", 0.7f);
        }

        void UpdateHint()
        {
            string h;
            if (finishing) h = "Sparkling clean!";
            else if (idleHint) h = "Almost there. Check the glowing spots.";
            else if (!spray && Time.unscaledTime < dryHintUntil) h = "Dry grime is stubborn. Spray it first!";
            else if (spray && hasSprayed) h = "Nice and wet! One cloth pass lifts it all.";
            else if (spray) h = "Hold and drag to spray cleaner on the grime.";
            else h = "Scrub back and forth to wipe the grime away.";
            Hint(h);
            Step(spray ? "1" : "2");
        }

        protected override void Tick(float dt)
        {
            float now = Time.unscaledTime;
            if (!finishing && (sampleClock -= dt) <= 0) { sampleClock = 0.11f; Sample(); }
            if (dryHintUntil > 0 && now > dryHintUntil) { dryHintUntil = 0; UpdateHint(); }
            // nudge the other tool's button
            var nudge = finishing ? null : !spray && now < dryHintUntil ? sprayBtn : spray && hasSprayed ? clothBtn : null;
            sprayBtn.transform.localScale = Vector3.one * (nudge == sprayBtn ? 1 + Mathf.Sin(now * 7) * 0.05f : 1);
            clothBtn.transform.localScale = Vector3.one * (nudge == clothBtn ? 1 + Mathf.Sin(now * 7) * 0.05f : 1);
            if (finishing)
            {
                finishT += dt;
                if (phase == "fade") { texDirty = true; if (finishT >= 0.8f) { phase = "shine"; finishT = 0; for (int i = 0; i < 14; i++) Sparkles(RR(80, 720), RR(80, 460), 10, 2); } }
                else if (phase == "shine")
                {
                    float t = Mathf.Clamp01(finishT / 0.7f);
                    shine.rectTransform.anchoredPosition = new Vector2(Glass.width * (-0.3f + t * 1.6f) - 100, 60);
                    shine.color = new Color(1, 1, 1, Mathf.Max(0, 0.6f * (1 - Mathf.Abs(t - 0.5f) * 1.6f)));
                    if (finishT >= 0.7f) { phase = "done"; Meter(1); Badge("100%"); Step("OK"); Complete(); }
                }
            }
            composeClock -= dt;
            if (texDirty && composeClock <= 0) { composeClock = 0.03f; Compose(); }
            // the tool follows the mouse over the glass
            bool over = !finishing && Glass.Contains(Mouse);
            cursorSpray.gameObject.SetActive(over && spray); cursorCloth.gameObject.SetActive(over && !spray);
            var m = Mouse;
            cursorSpray.anchoredPosition = new Vector2(m.x - 3, -(m.y - 6));
            cursorCloth.anchoredPosition = new Vector2(m.x - 36, -(m.y - 31));
            cursorCloth.localRotation = Quaternion.Euler(0, 0, pressed ? Mathf.Sin(now * 30) * 8 : 0);
            cursorSpray.SetAsLastSibling(); cursorCloth.SetAsLastSibling();
        }

        public override string AutoPlay()
        {
            for (int i = 0; i < grimeA.Length; i++) { grimeA[i] = 0; hazeA[i] = 0; wetA[i] = 0; sprayed[i] = false; }
            texDirty = true;
            Sample();
            return "cleaned the window";
        }
    }
}
