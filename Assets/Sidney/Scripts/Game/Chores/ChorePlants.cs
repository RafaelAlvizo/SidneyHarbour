using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace SidneyHarbor.Game
{
    /// <summary>Water Plants / Seeds (web WaterPlantsGame): a garden with three plants along the fence and, in front, a
    /// fourth plant and a freshly sown seed bed.  Two to four plants are wilting (a thirsty bubble shows over them) and
    /// the seed bed is always dry.  Drag the watering can over a thirsty spot and hold to pour: the plant perks up from
    /// the roots, the seed bed sprouts.  Healthy plants just splash.  Done when every thirsty spot is happy.
    /// Logical space 800 x 600.</summary>
    public sealed class ChorePlants : ChoreGame
    {
        const float FillRate = 22, PourDelay = 0.16f, CanW = 156, PourTilt = 38, LeanTilt = 8, GrabRadius = 90;
        static readonly float CanH = CanW * 398 / 520;
        static readonly Vector2 CanGrab = new Vector2(228f / 520 * CanW, 226f / 520 * CanW);
        static readonly Vector2 Rose = new Vector2(480f / 520 * CanW, 132f / 520 * CanW) - CanGrab;
        static readonly Vector2 CanRest = new Vector2(88, 526);

        static readonly Dictionary<string, (string name, float width, float aspect, float gx, float gy)> Specs = new Dictionary<string, (string, float, float, float, float)>
        {
            { "kalanchoe", ("Kalanchoe", 190, 520f / 516, 0.5f, 0.9f) },
            { "ponytail", ("Ponytail Palm", 182, 519f / 520, 0.5f, 0.965f) },
            { "lily", ("Lilies", 196, 508f / 520, 0.5f, 0.92f) },
            { "coneflower", ("Coneflowers", 164, 520f / 438, 0.52f, 0.96f) },
            { "hellebore", ("Hellebore", 192, 496f / 520, 0.5f, 0.93f) },
            { "elephantEar", ("Elephant Ear", 176, 520f / 472, 0.47f, 0.93f) },
        };

        sealed class Plant
        {
            public string kind, name; public float moisture, target, start; public bool needsWater, completed;
            public float x, baseY, scale;
            public RectTransform rt, flex, bubble; public Image healthy, wet, ring; public RectTransform[] sprouts; public bool burst;
            public float W => kind == "seeds" ? 205 * scale : Specs[kind].width * scale;
            public float Hgt => kind == "seeds" ? 50 * scale : W * Specs[kind].aspect;
            public float Top => kind == "seeds" ? baseY - 50 * scale : baseY - Hgt * Specs[kind].gy;
            public float SoilW => kind == "seeds" ? 205 * scale : W * 0.66f;
            public float Fill => !needsWater || completed ? 1 : Mathf.Clamp01((moisture - start) / (target - start));
        }

        readonly List<Plant> plants = new List<Plant>();
        Vector2 can = CanRest, grabOffset;
        RectTransform canRt, canTilt, shower;
        readonly List<Image> drops = new List<Image>();
        RectTransform splash;
        bool holding, flowing, finishing, grabbedOnce;
        int target = -1;
        float pourClock, tilt, nudge, lastPourSfx;

        static float Smooth(float a, float b, float v) { float t = Mathf.Clamp01((v - a) / (b - a)); return t * t * (3 - 2 * t); }
        static Vector2 Rot(Vector2 v, float deg) { float r = deg * Mathf.Deg2Rad; return new Vector2(v.x * Mathf.Cos(r) - v.y * Mathf.Sin(r), v.x * Mathf.Sin(r) + v.y * Mathf.Cos(r)); }
        static readonly Vector2 PourTipOff = Rot(new Vector2(Rose.x + 5, Rose.y), PourTilt);
        Vector2 PourTip => can + PourTipOff;

        public override void Build()
        {
            var backs = new[] { "garden-bay", "garden-lilac", "garden-house", "garden-cottage" };
            View(800, 600, ChoreArt.Get("Plants/" + backs[Random.Range(0, backs.Length)]));
            Generate();
            foreach (var p in plants.OrderBy(p => p.baseY)) BuildPlant(p);
            foreach (var p in plants) BuildBubble(p);

            shower = ArcUI.Box(Scene, "Shower", 0, 0, 800, 600);
            for (int i = 0; i < 30; i++) drops.Add(Pic(shower, ChoreArt.Disc(), 0, 0, 4.5f, 6, 0, new Color(0.55f, 0.82f, 0.95f, 0.9f), false, "Drop"));
            splash = ArcUI.Box(shower, "Splash", 0, 0, 40, 10);
            ArcUI.Img(splash, ChoreArt.Ring(0.18f), new Color(0.75f, 0.92f, 1, 0.85f), 0, 0, 40, 10, false);
            shower.gameObject.SetActive(false);

            canRt = ArcUI.Box(Scene, "Watering can", 0, 0, 1, 1).CC(can.x, can.y, 1, 1);
            ArcUI.Img(canRt, ChoreArt.Blob(0.4f), new Color(0.12f, 0.23f, 0.07f, 0.25f), 4 - CanW * 0.36f + 0.5f, CanH - CanGrab.y - 11, CanW * 0.72f, 14, false).name = "Shadow";
            canTilt = ArcUI.Box(canRt, "Tilt", 0.5f, 0.5f, 0, 0);
            var art = ArcUI.Img(canTilt, ChoreArt.Get("Plants/watering-can"), Color.white, -CanGrab.x, -CanGrab.y, CanW, CanH, false); art.name = "Can";
            Step("1"); Meter(0);
            UpdateHint();
        }

        void Generate()
        {
            var flowers = Specs.Keys.ToList(); Shuffle(flowers); flowers = flowers.Take(4).ToList();
            bool seedsLeft = Random.value < 0.5f;
            var order = new List<int> { 0, 1, 2, 3 }; Shuffle(order);
            var thirsty = new HashSet<int>(order.Take(new[] { 2, 3, 3, 4 }[Random.Range(0, 4)]));
            var slots = new List<(string kind, float x, float baseY, float scale)>
            {
                (flowers[0], 160, 452, 0.9f), (flowers[1], 400, 452, 0.9f), (flowers[2], 640, 452, 0.9f),
                (flowers[3], seedsLeft ? 560 : 292, 556, 1.08f), ("seeds", seedsLeft ? 292 : 560, 556, 1.08f),
            };
            for (int i = 0; i < slots.Count; i++)
            {
                var s = slots[i];
                bool needs = s.kind == "seeds" || thirsty.Contains(i);
                float tgt, cur;
                if (needs) { tgt = RandInt(62, 80); cur = Mathf.Max(8, tgt - RandInt(32, 60)); }
                else { tgt = RandInt(55, 70); cur = Mathf.Min(96, tgt + RandInt(8, 24)); }
                plants.Add(new Plant { kind = s.kind, name = s.kind == "seeds" ? "Seed Bed" : Specs[s.kind].name, moisture = cur, target = tgt, start = cur, needsWater = needs,
                    x = s.x + Rand(-12, 12), baseY = s.baseY + Rand(-4, 4), scale = s.scale });
            }
        }

        void BuildPlant(Plant p)
        {
            var g = ArcUI.Box(Scene, "Plant " + p.name, 0, 0, 1, 1).CC(p.x, p.baseY, 1, 1);
            p.rt = g;
            float sw = p.SoilW, sh = sw * 239 / 560;
            ArcUI.Img(g, ChoreArt.Blob(0.4f), new Color(0.12f, 0.23f, 0.07f, 0.22f), 0.5f - sw * 0.5f, 0.5f + sh * 0.36f - sh * 0.2f, sw, sh * 0.4f, false).name = "Shade";
            ArcUI.Img(g, ChoreArt.Get("Plants/soil-dry"), Color.white, 0.5f - sw / 2, 0.5f - sh * 0.47f, sw, sh, false).name = "Soil";
            p.wet = ArcUI.Img(g, ChoreArt.Get("Plants/soil-wet"), new Color(1, 1, 1, 0), 0.5f - sw / 2, 0.5f - sh * 0.47f, sw, sh, false);
            p.flex = ArcUI.Box(g, "Flex", 0.5f, 0.5f, 0, 0);
            p.flex.pivot = new Vector2(0, 1);
            if (p.kind == "seeds")
            {
                p.sprouts = new RectTransform[3];
                var spots = new[] { new Vector2(-52, 6), new Vector2(0, -8), new Vector2(50, 4) };
                float w = 50 * p.scale, h = w * 117 / 147;
                for (int i = 0; i < 3; i++)
                {
                    var s = ArcUI.Box(p.flex, "Sprout", 0, 0, 0, 0);
                    s.anchoredPosition = new Vector2(spots[i].x * p.scale, -spots[i].y * p.scale);
                    ArcUI.Img(s, ChoreArt.Get("Plants/sprout"), Color.white, -0.45f * w, -0.97f * h, w, h, false);
                    s.localScale = Vector3.zero;
                    p.sprouts[i] = s;
                }
            }
            else
            {
                var spec = Specs[p.kind];
                float w = p.W, h = p.Hgt;
                if (p.needsWater) ArcUI.Img(p.flex, ChoreArt.Get("Plants/" + p.kind + "-weak"), Color.white, -spec.gx * w, -spec.gy * h, w, h, false).name = "Weak";
                p.healthy = ArcUI.Img(p.flex, ChoreArt.Get("Plants/" + p.kind + "-healthy"), Color.white, -spec.gx * w, -spec.gy * h, w, h, false);
                p.healthy.name = "Healthy";
                if (p.needsWater) { p.healthy.type = Image.Type.Filled; p.healthy.fillMethod = Image.FillMethod.Vertical; p.healthy.fillOrigin = (int)Image.OriginVertical.Bottom; p.healthy.fillAmount = 0; }
            }
            Refresh(p);
        }

        Vector2 BubbleAt(Plant p) => p.kind == "seeds" ? new Vector2(p.x + p.W * 0.34f, p.Top - 22) : new Vector2(p.x + p.W * 0.3f, Mathf.Max(40, p.Top + 8));

        void BuildBubble(Plant p)
        {
            var at = BubbleAt(p);
            var b = ArcUI.Box(Scene, "Bubble " + p.name, 0, 0, 52, 52).CC(at.x, at.y, 52, 52);
            ArcUI.Img(b, ChoreArt.Disc(), new Color(1, 0.99f, 0.96f, 0.95f), 4, 4, 44, 44, false);
            ArcUI.Img(b, ChoreArt.Ring(0.16f), SidUI.Hex("#DCEBF2"), 7, 7, 38, 38, false);
            p.ring = ArcUI.Img(b, ChoreArt.Ring(0.16f), SidUI.Hex("#5bb5e8"), 7, 7, 38, 38, false);
            p.ring.type = Image.Type.Filled; p.ring.fillMethod = Image.FillMethod.Radial360; p.ring.fillOrigin = (int)Image.Origin360.Top; p.ring.fillClockwise = true; p.ring.fillAmount = 0;
            ArcUI.Img(b, ChoreArt.Emoji("droplet"), Color.white, 15, 14, 22, 24, true);
            ArcFx.Bob(b, 3, 0.7f);
            p.bubble = b;
            b.gameObject.SetActive(p.needsWater);
        }

        void Refresh(Plant p)
        {
            float f = p.Fill;
            float wetA = p.needsWater && !p.completed ? 0.9f * Smooth(0, 0.85f, f) : 0.9f;
            p.wet.color = new Color(1, 1, 1, wetA);
            if (p.kind == "seeds")
            {
                var sizes = new[] { 0.9f, 1.08f, 0.95f };
                for (int i = 0; i < 3; i++) p.sprouts[i].localScale = Vector3.one * Smooth(0.15f + i * 0.2f, 0.55f + i * 0.2f, f) * sizes[i];
            }
            else
            {
                if (p.needsWater) p.healthy.fillAmount = Smooth(0, 1, f);
                p.flex.localScale = new Vector3(1, 0.97f + 0.03f * Smooth(0, 1, f), 1);
            }
            if (p.ring) p.ring.fillAmount = f;
        }

        int FindTarget(Vector2 tip)
        {
            int best = -1; float bestScore = float.MaxValue;
            for (int i = 0; i < plants.Count; i++)
            {
                var p = plants[i];
                float dx = Mathf.Abs(tip.x - p.x);
                if (dx > Mathf.Max(p.W * 0.46f, 64)) continue;
                if (tip.y < p.Top - 140 || tip.y > p.baseY - 8) continue;
                float score = dx + 0.5f * Mathf.Abs(tip.y - (p.Top + (p.baseY - p.Top) * 0.4f));
                if (score < bestScore) { bestScore = score; best = i; }
            }
            return best;
        }

        void PlaceCan(Vector2 p)
        {
            can = new Vector2(Mathf.Clamp(p.x, 40, 740), Mathf.Clamp(p.y, 50, 550));
            canRt.anchoredPosition = new Vector2(can.x, -can.y);
            int t = FindTarget(PourTip);
            if (t != target) { target = t; pourClock = 0; if (t < 0) flowing = false; UpdateHint(); }
        }

        protected override void OnDown(Vector2 p)
        {
            if (finishing) return;
            if (Vector2.Distance(p, can) > GrabRadius) { nudge = 0.65f; return; }
            grabOffset = can - p; grabbedOnce = true; holding = true; pourClock = 0;
            Sfx("pickup", 0.45f);
            UpdateHint();
        }

        protected override void OnHold(Vector2 p, Vector2 delta, float dt) { if (holding) PlaceCan(p + grabOffset); }

        protected override void OnUp(Vector2 p) { holding = false; flowing = false; UpdateHint(); }

        protected override void Tick(float dt)
        {
            if (!finishing && holding && target >= 0)
            {
                pourClock += dt;
                if (pourClock >= PourDelay)
                {
                    if (!flowing) { flowing = true; UpdateHint(); }
                    if (Time.unscaledTime - lastPourSfx > 0.9f) { lastPourSfx = Time.unscaledTime; Sfx("pour", 0.5f); }
                    var p = plants[target];
                    if (p.needsWater && !p.completed)
                    {
                        p.moisture = Mathf.Min(p.target, p.moisture + FillRate * dt);
                        if (p.moisture >= p.target) { p.completed = true; Burst(p); UpdateHint(); if (plants.All(x => !x.needsWater || x.completed)) Finish(); }
                        Refresh(p);
                        float sum = plants.Where(x => x.needsWater).Sum(x => x.Fill), n = plants.Count(x => x.needsWater);
                        Meter(sum / n);
                    }
                }
            }
            else if (flowing) { flowing = false; UpdateHint(); }

            // the can: tilt toward pouring, wobble when nudged
            float wantTilt = finishing ? 0 : holding && target >= 0 ? PourTilt : target >= 0 ? LeanTilt : 0;
            tilt = Mathf.MoveTowards(tilt, wantTilt, dt * 220);
            float wob = nudge > 0 ? Mathf.Sin(Time.unscaledTime * 40) * 6 * (nudge / 0.65f) : (!grabbedOnce && !finishing ? Mathf.Sin(Time.unscaledTime * 2.5f) * 2 : 0);
            nudge -= dt;
            canTilt.localRotation = Quaternion.Euler(0, 0, -(tilt + wob));
            canRt.localScale = Vector3.one * (holding ? 1.04f : 1);

            // the shower from the rose to the soil
            shower.gameObject.SetActive(flowing && target >= 0);
            if (flowing && target >= 0)
            {
                var p = plants[target];
                var tip = PourTip;
                float reach = 30 * p.scale;
                var end = new Vector2(Mathf.Clamp(tip.x + 22, p.x - reach, p.x + reach), p.baseY - 2 * p.scale);
                bool bounce = !p.needsWater || p.completed;
                for (int i = 0; i < drops.Count; i++)
                {
                    int s = i % 5 - 2; float ph = Mathf.Repeat(Time.unscaledTime * 2.2f + i * 0.137f, 1);
                    var a = new Vector2(tip.x + s * 2.4f, tip.y + s * 3.6f); var e = new Vector2(end.x + s * 8, end.y + Mathf.Abs(s) * 1.5f);
                    var c = new Vector2(Mathf.Min(e.x, a.x + 30 + s * 3), a.y + 6 + s * 2);
                    var q = (1 - ph) * (1 - ph) * a + 2 * (1 - ph) * ph * c + ph * ph * e;
                    var d = drops[i]; d.rectTransform.anchoredPosition = new Vector2(q.x, -q.y);
                    d.color = new Color(0.55f, 0.82f, 0.95f, 0.9f * (1 - ph * 0.3f));
                }
                splash.anchoredPosition = new Vector2(end.x, -end.y);
                splash.localScale = new Vector3(1 + Mathf.Repeat(Time.unscaledTime * 2, 1) * 0.6f, 1, 1) * (bounce ? 1.3f : 1);
            }
        }

        void Burst(Plant p)
        {
            Sfx("chime_soft", 0.7f);
            var at = BubbleAt(p);
            p.bubble.gameObject.SetActive(false);
            var g = ArcUI.Box(Scene, "Done", 0, 0, 40, 40).CC(at.x, at.y, 40, 40);
            ArcUI.Img(g, ChoreArt.Disc(), SidUI.Hex("#fffdf6"), 0, 0, 40, 40, false);
            ArcUI.Img(g, ChoreArt.Disc(), SidUI.Hex("#6bbf7a"), 3, 3, 34, 34, false);
            ArcUI.Icon(g, "check", Color.white, 20, 20, 24);
            ArcFx.Pop(g, 0.35f); ArcFx.Life(g, 1.8f, 0.6f);
            float cy = p.kind == "seeds" ? p.baseY - 18 : (p.Top + p.baseY) / 2 - 10;
            Sparkles(p.x, cy, p.W * 0.42f, 7);
        }

        void Finish()
        {
            finishing = true; holding = false; flowing = false; target = -1;
            Hint("The whole garden is happy!"); Step("OK"); Meter(1);
            foreach (var p in plants) Sparkles(p.x, p.Top + 20, p.W * 0.3f, 3);
            Later(1.7f, Complete);
        }

        void UpdateHint()
        {
            if (finishing) return;
            var p = target >= 0 ? plants[target] : null;
            bool satisfied = p != null && (!p.needsWater || p.completed);
            int done = plants.Count(x => x.needsWater && x.completed);
            string h;
            if (flowing && p != null && !p.needsWater) h = "The " + p.name + " already has plenty of water.";
            else if (flowing && satisfied) h = "All done here. Move on to another thirsty spot.";
            else if (flowing && p.kind == "seeds") h = "Keep watering... the seeds are sprouting!";
            else if (flowing) h = "Keep pouring... it's perking up!";
            else if (holding && p != null) h = "Tilting...";
            else if (holding) h = "Move the spout over a wilted plant or the seed bed.";
            else if (p != null && !satisfied) h = "Press and hold the can to pour.";
            else if (done == 0) h = "Drag the watering can over a wilted plant and hold to pour.";
            else h = "Grab the can and water the next thirsty spot.";
            Hint(h);
            Step((done + 1).ToString());
            Badge(done + "/" + plants.Count(x => x.needsWater) + " watered");
        }

        public override string AutoPlay()
        {
            foreach (var p in plants.Where(x => x.needsWater && !x.completed)) { p.moisture = p.target; p.completed = true; Refresh(p); Burst(p); }
            Finish();
            return "watered " + plants.Count(x => x.needsWater) + " spots";
        }
    }
}
