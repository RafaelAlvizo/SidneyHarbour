using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace SidneyHarbor.Game
{
    /// <summary>Trim Bushes (web TrimBushesGame): one to three painted bushes, one after another, each with 28-34 stray
    /// shoots growing out of its neat shape.  Hold and drag the clippers around the edge: shoots within reach are snipped
    /// (leaves flutter down); deep inside the bush the clippers only rustle it.  A bush is done at 94% (the last strays
    /// tidy themselves), then the next bush comes.  Logical space 400 x 300 (the painting).</summary>
    public sealed class ChoreBushes : ChoreGame
    {
        const float CutR = 15, InnerGrace = 9, CompleteAt = 0.94f, SampleStep = 4;

        sealed class Shape { public bool rect; public float cx, cy, rx, ry, power, corner; }
        sealed class Scene3 { public string id; public Shape shape; }
        static readonly Scene3[] Scenes =
        {
            new Scene3 { id = "round-shrub", shape = new Shape { cx = 199.5f, cy = 155, rx = 70, ry = 84, power = 2.6f } },
            new Scene3 { id = "box-hedge", shape = new Shape { rect = true, cx = 199.5f, cy = 160.5f, rx = 98.5f, ry = 77.5f, corner = 14 } },
            new Scene3 { id = "dome-shrub", shape = new Shape { cx = 200.5f, cy = 152, rx = 109.5f, ry = 72, power = 2 } },
        };
        static string lastScene;

        sealed class Piece { public Vector2 anchor, dir, tip; public float angle, length, sway; public bool cut; public RectTransform rt; public float cutT; }

        readonly List<Scene3> rounds = new List<Scene3>();
        int index;
        Shape shape; bool flipped;
        readonly List<Piece> pieces = new List<Piece>();
        int cutCount;
        RectTransform layer, clippers; Image clipOpen, clipClosed, clipRing;
        bool pressed, finishing, resisting, showCursor;
        Vector2 cursor, last;
        float snipT, idleT, lastSnipSfx;

        public override void Build()
        {
            View(400, 300, null, SidUI.Hex("#9fc06a"));
            int count = Pick();
            var pool = Scenes.ToList();
            for (int i = 0; i < count; i++)
            {
                var fresh = i == 0 ? pool.Where(s => s.id != lastScene).ToList() : pool;
                var opts = fresh.Count > 0 ? fresh : pool;
                var sc = opts[Random.Range(0, opts.Count)];
                pool.Remove(sc); rounds.Add(sc);
            }
            lastScene = rounds[rounds.Count - 1].id;

            clippers = ArcUI.Box(Scene, "Clippers", 0, 0, 1, 1);
            clipRing = ArcUI.Img(clippers, ChoreArt.Ring(0.1f, true), new Color(1, 1, 1, 0.55f), -CutR, -CutR, CutR * 2, CutR * 2, false);
            clipOpen = ArcUI.Img(clippers, Shears(12), Color.white, -50, -14, 75, 28, false);
            clipClosed = ArcUI.Img(clippers, Shears(0), Color.white, -50, -14, 75, 28, false);
            clipClosed.enabled = false;
            StartBush();
        }

        static int Pick() { float r = Random.value; if ((r -= 0.45f) < 0) return 1; if ((r -= 0.35f) < 0) return 2; return 3; }

        /// <summary>Hedge shears pointing along +x, the cutting point at the origin (open = blades apart).</summary>
        static Sprite Shears(float open)
        {
            string key = "shears" + open;
            var v = new SidVector(300, 112, 75, 28, -50, -14);
            foreach (int side in new[] { 1, -1 })
            {
                v.transform = SidVector.Aff.T(-14, 0).Then(SidVector.Aff.R(side * open * 0.5f)).Then(SidVector.Aff.T(14, 0));
                v.Fill(side > 0 ? "M-14 -2.4L20 -1.2Q23 0 19 1.2L-14 1.4Z" : "M-14 2.4L20 1.2Q23 0 19 -1.2L-14 -1.4Z", side > 0 ? SidUI.Hex("#d6dde3") : SidUI.Hex("#c7d0d7"));
                v.Stroke(side > 0 ? "M-14 -2.4L20 -1.2Q23 0 19 1.2L-14 1.4Z" : "M-14 2.4L20 1.2Q23 0 19 -1.2L-14 -1.4Z", SidUI.Hex("#8b979f"), 0.8f);
                v.Stroke(side > 0 ? "M-14 0L-30 5" : "M-14 0L-30 -5", SidUI.Hex("#6d4c2e"), 3);
                v.Stroke(side > 0 ? "M-29 4.6L-47 10" : "M-29 -4.6L-47 -10", SidUI.Hex("#e0875a"), 5.5f);
            }
            v.transform = SidVector.Aff.I;
            v.Circle(-14, 0, 2.4f, SidUI.Hex("#59636b"));
            return v.ToSprite(key);
        }

        void StartBush()
        {
            if (layer) Object.Destroy(layer.gameObject);
            pieces.Clear(); cutCount = 0; finishing = false; idleT = 0;
            var sc = rounds[index];
            flipped = Random.value < 0.5f;
            shape = new Shape { rect = sc.shape.rect, cx = flipped ? 400 - sc.shape.cx : sc.shape.cx, cy = sc.shape.cy, rx = sc.shape.rx, ry = sc.shape.ry, power = sc.shape.power, corner = sc.shape.corner };
            layer = ArcUI.Box(Scene, "Bush " + (index + 1), 0, 0, 400, 300);
            layer.SetAsFirstSibling();
            var pic = ArcUI.Img(layer, ChoreArt.Get("Bushes/" + sc.id), Color.white, 0, 0, 400, 300, false);
            if (flipped) { pic.rectTransform.pivot = new Vector2(0.5f, 0.5f); pic.rectTransform.anchoredPosition = new Vector2(200, -150); pic.rectTransform.localScale = new Vector3(-1, 1, 1); }
            // the faint target outline
            foreach (var p in Trace(160, 4)) Pic(layer, ChoreArt.Disc(), p.x, p.y, 1.6f, 1.6f, 0, new Color(1, 1, 0.92f, 0.45f), false, "Guide");
            GeneratePieces();
            if (index > 0) ArcFx.Pop(layer, 0.4f);
            UpdateHint();
            Step(rounds.Count > 1 ? (index + 1).ToString() : "1");
            Badge(rounds.Count > 1 ? "Bush " + (index + 1) + " of " + rounds.Count : "");
            cursor = new Vector2(shape.cx + shape.rx + 40, shape.cy);
            if (auto) Later(0.3f, AutoRest);
        }
        bool auto;
        void AutoRest() { foreach (var pc in pieces.ToList()) if (!pc.cut) Snip(pc, 0); FinishBush(); }

        // ---------------------------------------------------------------- the bush's shape (web trimBushesData)
        float SD(float x, float y)
        {
            var s = shape; float px = x - s.cx, py = y - s.cy;
            if (s.rect)
            {
                float qx = Mathf.Abs(px) - (s.rx - s.corner), qy = Mathf.Abs(py) - (s.ry - s.corner);
                return new Vector2(Mathf.Max(qx, 0), Mathf.Max(qy, 0)).magnitude + Mathf.Min(Mathf.Max(qx, qy), 0) - s.corner;
            }
            float p = s.power, ax = Mathf.Abs(px) / s.rx, ay = Mathf.Abs(py) / s.ry;
            float sum = Mathf.Pow(ax, p) + Mathf.Pow(ay, p);
            if (sum < 1e-9f) return -Mathf.Min(s.rx, s.ry);
            float f = Mathf.Pow(sum, 1 / p), scale = Mathf.Pow(f, 1 - p);
            float gx = scale * Mathf.Pow(ax, p - 1) / s.rx, gy = scale * Mathf.Pow(ay, p - 1) / s.ry;
            float g = Mathf.Sqrt(gx * gx + gy * gy);
            return (f - 1) / (g > 0 ? g : 1);
        }

        Vector2 Normal(Vector2 p)
        {
            const float e = 0.5f;
            var g = new Vector2(SD(p.x + e, p.y) - SD(p.x - e, p.y), SD(p.x, p.y + e) - SD(p.x, p.y - e));
            return g.magnitude > 0 ? g.normalized : Vector2.up;
        }

        List<Vector2> Trace(int samples, float level = 0)
        {
            var pts = new List<Vector2>();
            float far = Mathf.Max(shape.rx, shape.ry) * 2 + level;
            for (int i = 0; i < samples; i++)
            {
                float a = i / (float)samples * Mathf.PI * 2, dx = Mathf.Cos(a), dy = Mathf.Sin(a), lo = 0, hi = far;
                for (int k = 0; k < 24; k++) { float mid = (lo + hi) / 2; if (SD(shape.cx + dx * mid, shape.cy + dy * mid) < level) lo = mid; else hi = mid; }
                pts.Add(new Vector2(shape.cx + dx * lo, shape.cy + dy * lo));
            }
            return pts;
        }

        void GeneratePieces()
        {
            var outline = Trace(240);
            float bottom = shape.cy + shape.ry;
            var ok = outline.Select(p => Normal(p).y < 0.45f && p.y < bottom - 14).ToList();
            var cum = new List<float> { 0 };
            for (int i = 1; i <= outline.Count; i++)
            {
                var a = outline[i - 1]; var b = outline[i % outline.Count];
                cum.Add(cum[i - 1] + (ok[i - 1] && ok[i % outline.Count] ? Vector2.Distance(a, b) : 0));
            }
            float total = cum[cum.Count - 1];
            int count = RandInt(28, 34);
            float bias = Rand(0, Mathf.PI * 2);
            var leafSprites = new[] { ChoreArt.Leaf(0), ChoreArt.Leaf(1), ChoreArt.Leaf(2) };
            for (int i = 0; i < count; i++)
            {
                float s = (i + 0.5f + Rand(-0.3f, 0.3f)) / count * total;
                int k = 1; while (k < cum.Count - 1 && cum[k] < s) k++;
                var a = outline[k - 1]; var b = outline[k % outline.Count];
                float seg = cum[k] - cum[k - 1]; if (seg <= 0) seg = 1;
                float t = Mathf.Clamp01((s - cum[k - 1]) / seg);
                var edge = Vector2.Lerp(a, b, t);
                var n = Normal(edge);
                float r = Random.value; string variant = r < 0.45f ? "sprig" : r < 0.8f ? "clump" : "shoot";
                float baseLen = variant == "shoot" ? Rand(26, 34) : variant == "clump" ? Rand(15, 22) : Rand(18, 28);
                float na = Mathf.Atan2(n.y, n.x);
                float len = Mathf.Min(38, baseLen * (1 + 0.25f * Mathf.Max(0, Mathf.Cos(na - bias))));
                float ang = na + Rand(-26, 26) * Mathf.Deg2Rad;
                var dir = new Vector2(Mathf.Cos(ang), Mathf.Sin(ang));
                var anchor = edge - n * 3;
                var pc = new Piece { anchor = anchor, dir = dir, angle = ang * Mathf.Rad2Deg, length = len, tip = anchor + dir * len, sway = Rand(0, 6) };
                // the art in the piece's frame (+x outward): a stem and rosettes of fat pointed leaves
                var g = ArcUI.Box(layer, "Shoot", 0, 0, 1, 1);
                g.anchoredPosition = new Vector2(anchor.x, -anchor.y);
                g.localRotation = Quaternion.Euler(0, 0, -pc.angle);
                float stemLen = len * 0.82f;
                var stem = ArcUI.Img(g, ChoreArt.Disc(), SidUI.Hex("#6d8f37"), 0, -0.6f, stemLen, 1.2f, false); stem.sprite = null; stem.name = "Stem";
                void LeafAt(float x, float y, float size, float rot, int shade)
                {
                    var l = ArcUI.Img(g, leafSprites[shade], Color.white, 0, 0, size * 1.2f, size * 0.9f, false);
                    l.rectTransform.pivot = new Vector2(0, 0.5f);
                    l.rectTransform.anchoredPosition = new Vector2(x, -y);
                    l.rectTransform.localRotation = Quaternion.Euler(0, 0, -rot);
                }
                LeafAt(1, 0, Rand(6.5f, 8), Rand(-75, -50), 2); LeafAt(1, 0, Rand(6.5f, 8), Rand(50, 75), 2);
                int lit() => Random.value < 0.6f ? 0 : 1;
                if (variant == "clump")
                {
                    float size = Mathf.Max(8, len * 0.6f), hub = len - size;
                    for (int q = 0; q < 4; q++) LeafAt(hub * 0.6f, 0, size * Rand(0.7f, 0.85f), (q / 3f - 0.5f) * 150 + Rand(-8, 8), 1);
                    for (int q = 0; q < 5; q++) LeafAt(hub, 0, size * Rand(0.8f, 1f), (q / 4f - 0.5f) * 120 + Rand(-8, 8), lit());
                }
                else
                {
                    float tipSize = variant == "shoot" ? Rand(6.2f, 7.2f) : Rand(8, 9.5f), sl = len - tipSize * 0.9f;
                    var pairs = variant == "shoot" ? new[] { 0.55f } : len > 22 ? new[] { 0.4f, 0.72f } : new[] { 0.55f };
                    foreach (var tt in pairs) { float ls = variant == "shoot" ? Rand(5, 6) : Rand(6.2f, 7.6f); LeafAt(tt * sl, 0, ls, -Rand(45, 65), lit()); LeafAt(tt * sl, 0, ls, Rand(45, 65), lit()); }
                    for (int q = 0; q < 3; q++) LeafAt(sl, 0, tipSize * Rand(0.85f, 1f), (q / 2f - 0.5f) * (variant == "shoot" ? 60 : 70) + Rand(-8, 8), lit());
                }
                pc.rt = g;
                pieces.Add(pc);
            }
        }

        static float DistToSeg(Vector2 p, Vector2 a, Vector2 b)
        {
            var ab = b - a; float l2 = ab.sqrMagnitude;
            float t = l2 > 0 ? Mathf.Clamp01(Vector2.Dot(p - a, ab) / l2) : 0;
            return Vector2.Distance(p, a + ab * t);
        }

        void CutAlong(Vector2 from, Vector2 to)
        {
            if (finishing) return;
            int steps = Mathf.Max(1, Mathf.CeilToInt(Vector2.Distance(from, to) / SampleStep));
            bool inside = false, outside = false; int cutNow = 0;
            for (int i = 0; i <= steps; i++)
            {
                var p = Vector2.Lerp(from, to, i / (float)steps);
                if (SD(p.x, p.y) < -InnerGrace) { inside = true; continue; }
                outside = true;
                foreach (var pc in pieces)
                    if (!pc.cut && DistToSeg(p, pc.anchor, pc.tip) <= CutR) { Snip(pc, 0); cutNow++; }
            }
            resisting = inside && !outside;
            if (resisting) UpdateHint();
            if (cutNow == 0) return;
            if (snipT <= 0) { snipT = 0.14f; if (Time.unscaledTime - lastSnipSfx > 0.1f) { lastSnipSfx = Time.unscaledTime; Sfx("stitch", 0.55f); } }
            idleT = 0;
            UpdateHint();
            UpdateMeter();
            if (cutCount / (float)pieces.Count >= CompleteAt) FinishBush();
        }

        void Snip(Piece pc, float delay)
        {
            pc.cut = true; pc.cutT = -delay; cutCount++;
            for (int i = 0; i < 3; i++)
            {
                float t = Rand(0.45f, 1);
                var at = pc.anchor + pc.dir * pc.length * t;
                var l = Pic(Scene, ChoreArt.Leaf(i == 2 ? 2 : Random.value < 0.6f ? 0 : 1), at.x, at.y, Rand(5, 7), Rand(2.5f, 3.5f), Rand(0, 360));
                var fx = ArcFx.Life(l, 0.9f + delay, 0.4f); fx.drift = new Vector2(Rand(-12, 12) + pc.dir.x * 10, -Rand(10, 20)); fx.gravity = 60; fx.spin = Rand(-220, 220);
            }
        }

        void FinishBush()
        {
            if (finishing) return;
            finishing = true; pressed = false; resisting = false;
            float delay = 0;
            foreach (var pc in pieces) if (!pc.cut) { Snip(pc, delay); delay += 0.045f; }
            Sfx("chime_soft", 0.7f);
            foreach (var p in Trace(6, 4).Where(p => p.y < shape.cy)) Sparkles(p.x, p.y, 8, 3, 9);
            UpdateHint(); UpdateMeter();
            Later(1.3f + delay, () =>
            {
                if (index + 1 >= rounds.Count) { Step("OK"); Meter(1); Complete(); }
                else { index++; StartBush(); }
            });
        }

        void UpdateMeter()
        {
            float bushPct = finishing ? 1 : Mathf.Min(1, cutCount / (float)pieces.Count / CompleteAt);
            Meter((index + bushPct) / rounds.Count);
        }

        void UpdateHint()
        {
            bool multi = rounds.Count > 1, isLast = index == rounds.Count - 1;
            string h;
            if (finishing) h = isLast ? "Nice and neat!" : "Nice and neat! On to the next bush.";
            else if (resisting) h = "That's the healthy bush. Trim the stray growth outside it.";
            else if (idleT > 4.5f && cutCount > 0) h = "Almost there. Snip the wiggling bits.";
            else if (cutCount == 0 && index > 0) h = "Bush " + (index + 1) + " of " + rounds.Count + ". Trim this one too.";
            else if (cutCount == 0 && multi) h = "Bush 1 of " + rounds.Count + ". Hold and drag the clippers around the edge to trim.";
            else if (cutCount == 0) h = "Hold and drag the clippers around the edge to trim.";
            else h = "Keep trimming around the outline.";
            Hint(h);
        }

        void PlaceClippers(Vector2 p)
        {
            cursor = p;
            float ang = Mathf.Atan2(shape.cy - p.y, shape.cx - p.x) * Mathf.Rad2Deg;
            clippers.anchoredPosition = new Vector2(p.x, -p.y);
            clippers.localRotation = Quaternion.Euler(0, 0, -ang);
        }

        protected override void OnDown(Vector2 p)
        {
            if (finishing) return;
            pressed = true; last = p; PlaceClippers(p); showCursor = true;
            CutAlong(p, p);
        }
        protected override void OnHold(Vector2 p, Vector2 delta, float dt)
        {
            if (!pressed || finishing) return;
            PlaceClippers(p); CutAlong(last, p); last = p;
        }
        protected override void OnUp(Vector2 p) { pressed = false; if (resisting) { resisting = false; UpdateHint(); } }
        protected override void OnHover(Vector2 p) { if (!finishing) { PlaceClippers(p); showCursor = true; } }

        protected override void Tick(float dt)
        {
            float now = Time.unscaledTime;
            snipT -= dt;
            if (!finishing && cutCount > 0) { float before = idleT; idleT += dt; if (before <= 4.5f && idleT > 4.5f) UpdateHint(); }
            bool hinted = idleT > 4.5f && !finishing;
            foreach (var pc in pieces)
            {
                if (!pc.rt) continue;
                if (pc.cut)
                {
                    pc.cutT += dt;
                    if (pc.cutT < 0) continue;
                    float k = Mathf.Clamp01(pc.cutT / 0.25f);
                    pc.rt.localScale = Vector3.one * (1 - k);
                    if (k >= 1) { Object.Destroy(pc.rt.gameObject); pc.rt = null; }
                    continue;
                }
                float sw = Mathf.Sin(now * (hinted ? 9 : 1.6f) + pc.sway) * (hinted ? 9 : 3);
                pc.rt.localRotation = Quaternion.Euler(0, 0, -(pc.angle + sw));
            }
            bool vis = showCursor && !finishing && MouseInside;
            clippers.gameObject.SetActive(vis);
            clipClosed.enabled = pressed && snipT > 0; clipOpen.enabled = !clipClosed.enabled;
            clipRing.color = resisting ? new Color(1, 0.6f, 0.55f, 0.75f) : new Color(1, 1, 1, pressed ? 0.75f : 0.5f);
            clippers.localScale = Vector3.one * (pressed ? 0.95f : 1);
            if (resisting && pressed) clippers.anchoredPosition += new Vector2(Mathf.Sin(now * 60) * 0.6f, 0);
            clippers.SetAsLastSibling();
        }

        public override string AutoPlay()
        {
            int bushes = rounds.Count;
            auto = true;
            AutoRest();
            return "trimming " + bushes + " bush" + (bushes == 1 ? "" : "es") + " (the next ones follow on their own timer)";
        }
    }
}
