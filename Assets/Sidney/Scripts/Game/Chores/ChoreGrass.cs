using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace SidneyHarbor.Game
{
    /// <summary>Cutting Grass (web CuttingGrassGame): a lawn of tall grass with two bushes or pots on it.  Press near the
    /// mower and drag: it follows the pointer, slides round the obstacles and cuts the grass it passes.  Done when every
    /// patch of lawn is mowed.  Logical space 800 x 480; the lawn is a 24 x 14 grid of patches.</summary>
    public sealed class ChoreGrass : ChoreGame
    {
        const int Cols = 24, Rows = 14;
        static readonly Rect Lawn = new Rect(28, 28, 744, 424);
        static readonly float CellW = Lawn.width / Cols, CellH = Lawn.height / Rows;
        const float CellInset = 4, MowerRadius = 23, CutRadius = 40, EdgeCutRadius = 55, FollowSpeed = 390, BoundaryGap = 30, PairGap = 24;

        sealed class Obstacle { public string kind; public Vector2 pos; public float radius; }
        struct Body { public Vector2 c; public float r, pad; }

        readonly List<Obstacle> obstacles = new List<Obstacle>();
        byte[] cells;                       // 0 uncut, 1 cut, 2 blocked
        float[] cutAt;
        RectTransform[] tufts;
        int mowable, cut;
        Vector2 mower, targetPt, velocity;
        float angle, slideDir = 1, bumpUntil;
        bool active, done, started;
        RectTransform mowerRt, cue;

        static Body BodyOf(Obstacle o)
        {
            if (o.kind == "tree") return new Body { c = new Vector2(o.pos.x, o.pos.y - 30), r = 55, pad = 34 };
            if (o.kind == "rock") return new Body { c = new Vector2(o.pos.x, o.pos.y - 22), r = 61, pad = 34 };
            return new Body { c = o.pos, r = o.radius, pad = MowerRadius };
        }
        static float Travel(Obstacle o) { var b = BodyOf(o); return b.r + b.pad; }

        public override void Build()
        {
            View(800, 480, null, SidUI.Hex("#e9dcae"));
            ArcUI.Img(Scene, ChoreArt.Gradient(SidUI.Hex("#f8efcf"), SidUI.Hex("#d8c896")), Color.white, 0, 0, 800, 480, false);
            ArcUI.Panel(Scene, new Color(0.27f, 0.31f, 0.12f, 0.18f), 18, 21, 764, 446, SidUI.RoundLg, "Shade");
            ArcUI.Panel(Scene, SidUI.Hex("#ae9a62"), 16, 16, 768, 444, SidUI.RoundLg, "Border");
            var lawn = ArcUI.Panel(Scene, SidUI.Hex("#72a940"), Lawn.x, Lawn.y, Lawn.width, Lawn.height, SidUI.RoundLg, "Lawn");
            lawn.gameObject.AddComponent<Mask>().showMaskGraphic = true;
            // the painted long grass, tiled, under a short-lawn glaze: the mowed look
            var src = ChoreArt.Get("Grass/grass");
            if (src && src.texture)
            {
                float k = src.texture.width / 877f;
                var crop = Sprite.Create(src.texture, new Rect(24 * k, src.texture.height - (82 + 108) * k, 220 * k, 108 * k), new Vector2(0.5f, 0.5f), 100, 0, SpriteMeshType.FullRect);
                var tile = ArcUI.Img(lawn.transform, crop, Color.white, 0, 0, Lawn.width, Lawn.height, false); tile.type = Image.Type.Tiled; tile.pixelsPerUnitMultiplier = 0.55f;
            }
            ArcUI.Panel(lawn.transform, new Color(157 / 255f, 185 / 255f, 75 / 255f, 0.55f), 0, 0, Lawn.width, Lawn.height, null, "Short lawn").sprite = null;

            CreateRound();
            // a tuft of long grass on every patch (lower rows drawn over upper ones)
            tufts = new RectTransform[Cols * Rows];
            var tuftSprites = new[] { Tuft(0), Tuft(1), Tuft(2) };
            for (int r = 0; r < Rows; r++)
                for (int c = 0; c < Cols; c++)
                {
                    int i = r * Cols + c;
                    float x = (c + 0.5f) * CellW + Rand(-3, 3), y = (r + 0.5f) * CellH + CellH * 0.45f + Rand(-2, 2);
                    var t = ArcUI.Box(lawn.transform, "Tuft", 0, 0, CellW * 1.7f, 34);
                    t.pivot = new Vector2(0.5f, 0); t.anchoredPosition = new Vector2(x, -y);
                    ArcUI.Img(t, tuftSprites[(i * 7 + r) % 3], Color.white, 0, 0, CellW * 1.7f, 34, false);
                    t.localScale = new Vector3(Random.value < 0.5f ? 1 : -1, 0.85f + Random.value * 0.3f, 1);
                    tufts[i] = t;
                }
            ArcUI.Img(Scene, SidArcadeArt.Outline(19, 3), new Color(1, 0.97f, 0.82f, 0.62f), Lawn.x + 1.5f, Lawn.y + 1.5f, Lawn.width - 3, Lawn.height - 3, false).type = Image.Type.Sliced;

            int idx = 0;
            var sizes = new Dictionary<string, (float w, float h, float bottom)> { { "bush-1", (102, 127, 30) }, { "bush-2", (126, 108, 30) }, { "flower-pot-1", (67, 61, 27) }, { "flower-pot-2", (57, 68, 27) } };
            var sorted = new List<Obstacle>(obstacles); sorted.Sort((a, b) => a.pos.y.CompareTo(b.pos.y));
            foreach (var o in sorted)
            {
                string art = o.kind == "tree" ? "bush-1" : o.kind == "rock" ? "bush-2" : idx % 2 == 0 ? "flower-pot-1" : "flower-pot-2";
                idx++;
                var sz = sizes[art];
                Pic(Scene, ChoreArt.Blob(0.4f), o.pos.x + 3, o.pos.y + o.radius * 0.75f, o.radius * 2.6f, o.radius * 0.96f, 0, new Color(0.18f, 0.24f, 0.09f, 0.3f), false, "Shadow");
                Pic(Scene, ChoreArt.Get("Grass/" + art), o.pos.x, o.pos.y + sz.bottom - sz.h / 2, sz.w, sz.h, 0, null, true, art);
            }
            mowerRt = ArcUI.Box(Scene, "Mower", 0, 0, 78, 117);
            mowerRt.pivot = new Vector2(0.5f, 1 - 32f / 117);
            ArcUI.Img(mowerRt, ChoreArt.Blob(0.4f), new Color(0.11f, 0.2f, 0.1f, 0.26f), 39 - 34 + 3, 32 - 28 + 6, 68, 56, false).name = "Shadow";
            ArcUI.Img(mowerRt, ChoreArt.Get("Grass/lawnmower"), Color.white, 0, 0, 78, 117, true);
            PlaceMower(0);
            cue = ArcUI.Panel(Scene, new Color(0.24f, 0.4f, 0.17f, 0.88f), 0, 0, 130, 30, SidUI.Pill, "Cue").rectTransform;
            ArcUI.Txt(cue, "Drag to mow", 15, ArcUI.Heavy, Color.white, TextAnchor.MiddleCenter, 0, 0, 130, 30);
            cue.CC(Mathf.Clamp(mower.x, 90, 710), Mathf.Clamp(mower.y - 62, 40, 440), 130, 30);
            ArcFx.Bob(cue, 4, 0.8f);
            Hint("Press near the mower, then drag to steer across the lawn.");
            Step("1"); Meter(0); Badge("0%");
        }

        /// <summary>A tuft of grass blades (the web lawn's blade shapes), dark and light greens.</summary>
        static Sprite Tuft(int variant)
        {
            var rng = new System.Random(31 + variant * 17);
            var parts = new List<(string, Color, float)>();
            for (int k = 0; k < 9; k++)
            {
                float x = 8 + (float)rng.NextDouble() * 44, h = 18 + (float)rng.NextDouble() * 18, lean = ((float)rng.NextDouble() - 0.5f) * 14, w = 2.6f + (float)rng.NextDouble() * 2;
                bool dark = rng.NextDouble() > 0.5;
                float tx = x + lean, ty = 40 - h, y = 40;
                string d = string.Format(System.Globalization.CultureInfo.InvariantCulture, "M{0} {1}C{2} {3} {4} {5} {6} {7}C{8} {9} {10} {11} {12} {1}Z",
                    x - w * 0.48f, y, x - w * 0.78f, y - h * 0.3f, tx - w * 0.42f, ty + h * 0.28f, tx, ty, tx + w * 0.46f, ty + h * 0.3f, x + w * 0.74f, y - h * 0.24f, x + w * 0.48f);
                parts.Add((d, dark ? new Color(43 / 255f, 112 / 255f, 45 / 255f, 0.85f) : new Color(171 / 255f, 202 / 255f, 78 / 255f, 0.9f), 0));
            }
            return ChoreArt.Path("tuft" + variant, 96, 60, 40, parts.ToArray());
        }

        void CreateRound()
        {
            var kinds = new[] { "tree", "rock", "pot" };
            var radii = new[] { 30f, 25f, 22f };
            var desc = new List<(string kind, float r)>();
            for (int i = 0; i < 3; i++) desc.Add((kinds[(i + Random.Range(0, 3)) % 3], radii[i]));
            for (int attempt = 0; attempt < 80 && obstacles.Count != 3; attempt++)
            {
                var placed = new List<Obstacle>();
                foreach (var d in desc)
                {
                    Obstacle ok = null;
                    for (int t = 0; t < 160 && ok == null; t++)
                    {
                        var proto = new Obstacle { kind = d.kind, radius = d.r };
                        var b = BodyOf(proto); float travel = b.r + b.pad, inset = MowerRadius + BoundaryGap + travel;
                        float bx = Rand(Lawn.x + inset, Lawn.xMax - inset), by = Rand(Lawn.y + inset, Lawn.yMax - inset);
                        var cand = new Obstacle { kind = d.kind, radius = d.r, pos = new Vector2(bx - (b.c.x - proto.pos.x), by - (b.c.y - proto.pos.y)) };
                        bool room = true;
                        foreach (var o in placed) if (Vector2.Distance(BodyOf(cand).c, BodyOf(o).c) < Travel(cand) + Travel(o) + PairGap) { room = false; break; }
                        if (room) ok = cand;
                    }
                    if (ok == null) break;
                    placed.Add(ok);
                }
                if (placed.Count == 3) { obstacles.Clear(); obstacles.AddRange(placed); }
            }
            if (obstacles.Count != 3)
            {
                obstacles.Clear();
                var safe = new[] { new Vector2(190, 210), new Vector2(400, 290), new Vector2(610, 210) };
                for (int i = 0; i < 3; i++) { var p = new Obstacle { kind = desc[i].kind, radius = desc[i].r }; var b = BodyOf(p); p.pos = safe[i] - (b.c - p.pos); obstacles.Add(p); }
            }
            int edge = Random.Range(0, 4);
            var starts = new[] { (new Vector2(74, Rand(100, 380)), 0f), (new Vector2(726, Rand(100, 380)), 180f), (new Vector2(Rand(130, 670), 72), 90f), (new Vector2(Rand(130, 670), 408), -90f) };
            mower = targetPt = starts[edge].Item1; angle = starts[edge].Item2 * Mathf.Deg2Rad;
            cells = new byte[Cols * Rows]; cutAt = new float[Cols * Rows];
            for (int r = 0; r < Rows; r++)
                for (int c = 0; c < Cols; c++)
                {
                    var center = new Vector2(Lawn.x + (c + 0.5f) * CellW, Lawn.y + (r + 0.5f) * CellH);
                    bool blocked = false;
                    foreach (var o in obstacles) { var b = BodyOf(o); if (Vector2.Distance(center, b.c) < b.r + 5) blocked = true; }
                    if (blocked) cells[r * Cols + c] = 2; else mowable++;
                }
        }

        float CutRadiusAt(Vector2 p)
        {
            foreach (var o in obstacles) { var b = BodyOf(o); if (Vector2.Distance(p, b.c) <= b.r + EdgeCutRadius) return EdgeCutRadius; }
            return CutRadius;
        }

        bool Crosses(Vector2 a, Vector2 b)
        {
            var d = b - a; float len2 = d.sqrMagnitude; if (len2 < 0.001f) return false;
            foreach (var o in obstacles)
            {
                var body = BodyOf(o);
                float t = Mathf.Clamp01(Vector2.Dot(body.c - a, d) / len2);
                if (Vector2.Distance(a + d * t, body.c) < body.r) return true;
            }
            return false;
        }

        void CutAt(Vector2 p)
        {
            if (done) return;
            int changed = 0;
            for (int r = 0; r < Rows; r++)
                for (int c = 0; c < Cols; c++)
                {
                    int i = r * Cols + c;
                    if (cells[i] == 1 || cells[i] == 3) continue;
                    var cp = new Vector2(Mathf.Clamp(p.x, Lawn.x + c * CellW + CellInset, Lawn.x + (c + 1) * CellW - CellInset), Mathf.Clamp(p.y, Lawn.y + r * CellH + CellInset, Lawn.y + (r + 1) * CellH - CellInset));
                    if (Vector2.Distance(cp, p) > CutRadiusAt(cp) || Crosses(p, cp)) continue;
                    if (cells[i] == 2) { if (cutAt[i] == 0) cutAt[i] = Time.unscaledTime; cells[i] = 3; continue; }   // grass beside an obstacle: looks cut, isn't counted
                    cells[i] = 1; cutAt[i] = Time.unscaledTime; changed++;
                    if (Random.value < 0.5f) Clipping(new Vector2(Lawn.x + (c + 0.5f) * CellW, Lawn.y + (r + 0.5f) * CellH), p);
                }
            if (changed == 0) return;
            cut += changed;
            int pct = cut == mowable ? 100 : Mathf.FloorToInt(cut * 100f / mowable);
            Meter(pct / 100f); Badge(pct + "%");
            if (cut >= mowable) Finish();
        }

        void Clipping(Vector2 at, Vector2 from)
        {
            float a = Mathf.Atan2(at.y - from.y, at.x - from.x) + Rand(-0.58f, 0.58f), sp = Rand(52, 105);
            var s = Pic(Scene, ChoreArt.Leaf(Random.value < 0.5f ? 0 : 1), from.x + (at.x - from.x) * 0.62f, from.y + (at.y - from.y) * 0.62f, 12, 6, Rand(0, 360));
            var fx = ArcFx.Life(s, Rand(0.5f, 0.94f), 0.4f); fx.drift = new Vector2(Mathf.Cos(a) * sp, -Mathf.Sin(a) * sp); fx.spin = Rand(-500, 500);
        }

        void Finish()
        {
            done = true; active = false;
            Hint("Beautifully mowed!"); Step("OK"); Meter(1); Badge("100%");
            var tick = ArcUI.Box(Scene, "Done", 0, 0, 84, 84).CC(400, 240, 84, 84);
            ArcUI.Img(tick, ChoreArt.Disc(), new Color(1, 1, 1, 0.93f), 0, 0, 84, 84, false);
            ArcUI.Icon(tick, "check", SidUI.Hex("#5eae64"), 42, 42, 56);
            ArcFx.Pop(tick, 0.4f); ArcFx.Pulse(tick, 0.05f, 6);
            Sfx("chime_soft", 0.7f);
            Later(1.1f, Complete);
        }

        protected override void OnDown(Vector2 p)
        {
            if (done || Vector2.Distance(p, mower) > 88) return;
            targetPt = p; velocity = Vector2.zero; active = true;
            if (!started) { started = true; if (cue) cue.gameObject.SetActive(false); Hint("Keep sweeping across the tall grass."); }
            Sfx("car_engine", 0.25f);
            CutAt(mower);
        }

        protected override void OnHold(Vector2 p, Vector2 delta, float dt) { if (active) targetPt = p; }
        protected override void OnUp(Vector2 p) { active = false; targetPt = mower; velocity = Vector2.zero; }

        (Vector2 point, bool collided) MoveWithSliding(Vector2 start, Vector2 move)
        {
            float dist = move.magnitude; int steps = Mathf.Max(1, Mathf.CeilToInt(dist / 3));
            var step = move / steps; float stepDist = step.magnitude;
            var point = start; bool collided = false;
            for (int s = 0; s < steps; s++)
            {
                var intended = point + step;
                var cand = new Vector2(Mathf.Clamp(intended.x, Lawn.x + MowerRadius, Lawn.xMax - MowerRadius), Mathf.Clamp(intended.y, Lawn.y + MowerRadius, Lawn.yMax - MowerRadius));
                if (cand != intended) collided = true;
                for (int pass = 0; pass < 2; pass++)
                    foreach (var o in obstacles)
                    {
                        var b = BodyOf(o); float safe = b.r + b.pad;
                        var off = cand - b.c; float cd = off.magnitude;
                        if (cd >= safe) continue;
                        collided = true;
                        var cur = point - b.c; float curD = cur.magnitude;
                        if (curD > 0.001f)
                        {
                            var n = cur / curD; float inward = Vector2.Dot(step, n);
                            if (inward < 0)
                            {
                                var tan = new Vector2(-n.y, n.x); float ta = Vector2.Dot(step, tan);
                                if (Mathf.Abs(ta) > 0.02f) slideDir = Mathf.Sign(ta);
                                float mag = Mathf.Max(Mathf.Abs(ta), stepDist * 0.22f);
                                float keep = Mathf.Min(1.55f, stepDist / Mathf.Max(mag, 0.001f));
                                cand = point + tan * slideDir * mag * keep;
                                cand = new Vector2(Mathf.Clamp(cand.x, Lawn.x + MowerRadius, Lawn.xMax - MowerRadius), Mathf.Clamp(cand.y, Lawn.y + MowerRadius, Lawn.yMax - MowerRadius));
                                off = cand - b.c; cd = off.magnitude;
                                if (cd >= safe) continue;
                            }
                        }
                        Vector2 nn = cd > 0.001f ? off / cd : (curD > 0.001f ? cur / curD : Vector2.up);
                        cand = b.c + nn * (safe + 0.05f);
                        cand = new Vector2(Mathf.Clamp(cand.x, Lawn.x + MowerRadius, Lawn.xMax - MowerRadius), Mathf.Clamp(cand.y, Lawn.y + MowerRadius, Lawn.yMax - MowerRadius));
                    }
                point = cand;
            }
            return (point, collided);
        }

        void PlaceMower(float now)
        {
            float shake = bumpUntil > now ? Mathf.Sin((bumpUntil - now) * 35) * 0.7f : 0;
            float vib = active ? Mathf.Sin(now * 90) * 0.8f : 0;
            mowerRt.anchoredPosition = new Vector2(mower.x + shake, -(mower.y + vib));
            mowerRt.localRotation = Quaternion.Euler(0, 0, -(angle * Mathf.Rad2Deg + 90));
        }

        protected override void Tick(float dt)
        {
            float now = Time.unscaledTime;
            if (active && !done)
            {
                var d = targetPt - mower; float dist = d.magnitude;
                if (dist > 0.5f)
                {
                    float speed = Mathf.Min(FollowSpeed, dist * 26);
                    var want = d / dist * speed;
                    float resp = 1 - Mathf.Exp(-38 * dt);
                    velocity += (want - velocity) * resp;
                    if (Vector2.Dot(velocity, want) < 0) velocity = want * resp;
                    if (velocity.magnitude > FollowSpeed) velocity = velocity.normalized * FollowSpeed;
                    float moveLen = Mathf.Min(dist, velocity.magnitude * dt);
                    var move = velocity.magnitude > 0 ? velocity.normalized * moveLen : Vector2.zero;
                    var (pt, col) = MoveWithSliding(mower, move);
                    if (col && now - bumpUntil > 0.5f) bumpUntil = now + 0.18f;
                    var moved = pt - mower;
                    if (col) velocity = dt > 0 ? moved / dt : Vector2.zero;
                    if (moved.magnitude > 0.01f)
                    {
                        mower = pt;
                        if (moved.magnitude > 0.1f)
                        {
                            float want2 = Mathf.Atan2(moved.y, moved.x);
                            float delta = Mathf.Atan2(Mathf.Sin(want2 - angle), Mathf.Cos(want2 - angle));
                            angle += delta * (1 - Mathf.Exp(-28 * dt));
                        }
                        CutAt(pt);
                    }
                    if (moveLen >= dist - 0.01f) velocity = Vector2.zero;
                }
                else velocity = Vector2.zero;
            }
            PlaceMower(now);
            // cut tufts shrink to short lawn
            for (int i = 0; i < tufts.Length; i++)
            {
                if (cutAt[i] <= 0) continue;
                var t = tufts[i]; if (!t) continue;
                float k = Mathf.Clamp01((now - cutAt[i]) / 0.28f); k = 1 - Mathf.Pow(1 - k, 3);
                t.localScale = new Vector3(t.localScale.x, Mathf.Min(Mathf.Abs(t.localScale.y), Mathf.Max(0.22f, 1.1f - k)), 1);
                if (k >= 1) { t.localScale = new Vector3(t.localScale.x, 0.22f, 1); cutAt[i] = -1; }
            }
        }

        public override string AutoPlay()
        {
            for (int i = 0; i < cells.Length; i++) if (cells[i] == 0) { cells[i] = 1; cutAt[i] = Time.unscaledTime; cut++; }
            Finish();
            return "mowed " + mowable + " patches";
        }
    }
}
