using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace SidneyHarbor.Game
{
    /// <summary>Mop Floor (web MopFloorGame): a bedroom, bathroom, kitchen or living room with eight to ten stains on the
    /// floor and more hidden under the furniture.  Drop the mop in the bucket's water and let go to soak it, click it to
    /// lift and wring it, then mop: each stain fades as you pass over it, but the mop dries out and gets muddy (two
    /// soakings do the room).  Click furniture to lift it and mop underneath; it settles back once that spot is clean.
    /// Done when every stain is gone.  Logical space 900 x 540.</summary>
    public sealed class ChoreMop : ChoreGame
    {
        const float MopR = 84, WringSeconds = 0.66f, WaterEnter = 82, WaterExit = 116, CleanEps = 0.012f;
        const int TotalWettings = 2;

        sealed class Furn { public string id, kind, label, asset; public Vector2 pos; public float w, h, imgScale = 1, squash = 1; public bool lifted, returning, cleaned; public RectTransform rt; public float liftT; public Text cue; }
        sealed class Stain { public Vector2 pos; public string kind; public float size, stretch, angle, left = 1; public Furn owner; public Image img; }
        sealed class Room { public string type, label, bg; public Furn[] objects; public Vector2[] open; }

        static Room[] Rooms() => new[]
        {
            new Room { type = "bedroom", label = "Bedroom", bg = "Mop/bg-bedroom", objects = new[]
            {
                new Furn { id = "bed", kind = "bed", label = "bed", pos = new Vector2(450, 345), asset = "bedroom-bed", w = 468, h = 297 },
                new Furn { id = "flowers", kind = "nightstand", label = "flower nightstand", pos = new Vector2(655, 330), asset = "bedroom-flowers", w = 108, h = 92, imgScale = 1.25f },
                new Furn { id = "lamp", kind = "dresser", label = "lamp nightstand", pos = new Vector2(245, 330), asset = "bedroom-lamp", w = 198, h = 227, imgScale = 1.25f },
                new Furn { id = "bedroom-rug", kind = "bathmat", label = "bedroom rug", pos = new Vector2(450, 500), asset = "bedroom-rug", w = 252, h = 43, squash = 0.58f },
            }, open = new[] { V(95, 315), V(345, 315), V(455, 335), V(620, 315), V(835, 315), V(100, 430), V(305, 435), V(635, 430), V(820, 440), V(185, 495), V(690, 500), V(855, 500) } },
            new Room { type = "bathroom", label = "Bathroom", bg = "Mop/bg-bathroom", objects = new[]
            {
                new Furn { id = "bathmat", kind = "bathmat", label = "bath mat", pos = new Vector2(350, 460), asset = "bathroom-mat", w = 306, h = 86 },
                new Furn { id = "bathroom-bin", kind = "hamper", label = "bathroom bin", pos = new Vector2(845, 400), asset = "bathroom-bin", w = 108, h = 157 },
            }, open = new[] { V(90, 340), V(230, 330), V(390, 340), V(550, 330), V(690, 325), V(840, 335), V(105, 440), V(545, 430), V(840, 445), V(180, 505), V(585, 500), V(800, 505) } },
            new Room { type = "kitchen", label = "Kitchen", bg = "Mop/bg-kitchen", objects = new[]
            {
                new Furn { id = "fridge", kind = "fridge", label = "refrigerator", pos = new Vector2(810, 300), asset = "kitchen-fridge", w = 432, h = 497 },
                new Furn { id = "table", kind = "table", label = "kitchen table", pos = new Vector2(485, 400), asset = "kitchen-table", w = 360, h = 216 },
                new Furn { id = "chair-left", kind = "chair", label = "left dining chair", pos = new Vector2(350, 405), asset = "kitchen-chair-right", w = 189, h = 265 },
                new Furn { id = "chair-right", kind = "chair", label = "right dining chair", pos = new Vector2(620, 405), asset = "kitchen-chair-left", w = 189, h = 265 },
            }, open = new[] { V(210, 325), V(355, 325), V(505, 315), V(650, 325), V(825, 330), V(165, 420), V(385, 430), V(610, 425), V(825, 430), V(250, 500), V(520, 500), V(785, 500) } },
            new Room { type = "living-room", label = "Living Room", bg = "Mop/bg-living-room", objects = new[]
            {
                new Furn { id = "sofa", kind = "sofa", label = "sofa", pos = new Vector2(450, 245), asset = "living-sofa", w = 792, h = 410 },
                new Furn { id = "coffee-table", kind = "coffee-table", label = "coffee table", pos = new Vector2(450, 425), asset = "living-table", w = 342, h = 184 },
                new Furn { id = "tv", kind = "tv", label = "TV stand", pos = new Vector2(800, 325), asset = "living-tv", w = 549, h = 400 },
            }, open = new[] { V(85, 320), V(355, 315), V(500, 320), V(650, 315), V(850, 320), V(115, 420), V(355, 425), V(675, 425), V(845, 430), V(210, 500), V(545, 500), V(805, 500) } },
        };
        static Vector2 V(float x, float y) => new Vector2(x, y);

        Room room; bool bucketLeft;
        readonly List<Stain> stains = new List<Stain>();
        float costPerDirt, cleaned, cleanliness = 100, wetness;
        int wettings;
        string prep = "dry";                 // dry | soaking | soaked | wringing | ready
        bool dragging, complete, wringingBusy, parked;
        Vector2 mop, dragOff;
        float lean, wringT, reminder, lastTrail;
        RectTransform mopRt, bucketRt, trails; Image mopImg; Text bucketLbl;

        Vector2 BucketPt => new Vector2(bucketLeft ? 78 : 900 - 78, 540 - 66);
        Vector2 WaterPt => new Vector2(bucketLeft ? 58 : 900 - 58, 540 - 64);

        public override void Build()
        {
            var rooms = Rooms();
            room = rooms[Random.Range(0, rooms.Length)];
            bucketLeft = Random.value < 0.5f;
            View(900, 540, ChoreArt.Get(room.bg));
            var lbl = ArcUI.Panel(Scene, new Color(0.37f, 0.27f, 0.23f, 0.62f), 450 - 70, 14, 140, 30, SidUI.Pill, "Room");
            ArcUI.Txt(lbl.transform, room.label.ToUpperInvariant(), 14, ArcUI.Heavy, Color.white, TextAnchor.MiddleCenter, 0, 0, 140, 30);

            // stains in spread-out open spots, plus one or two hidden under each piece of furniture
            var kinds = room.type == "kitchen" ? new[] { "spill", "crumbs", "mud", "scuff" } : room.type == "bathroom" ? new[] { "spill", "scuff", "mud", "spill" } : new[] { "mud", "scuff", "spill", "crumbs" };
            var spots = room.open.Where(s => Vector2.Distance(s, BucketPt) > 180).ToList();
            int pub = Mathf.Min(spots.Count, 8 + Random.Range(0, 3));
            foreach (var s in Spread(spots, pub))
                stains.Add(new Stain { kind = kinds[Random.Range(0, kinds.Length)], pos = s + new Vector2((Random.value - 0.5f) * 28, (Random.value - 0.5f) * 22), size = 58 + Random.value * 34, stretch = 0.58f + Random.value * 0.42f, angle = Random.value * 180 });
            for (int oi = 0; oi < room.objects.Length; oi++)
            {
                var o = room.objects[oi];
                int hidden = oi == 0 && Random.value > 0.45f ? 2 : 1;
                for (int k = 0; k < hidden; k++)
                    stains.Add(new Stain { kind = k > 0 ? "crumbs" : "mud", owner = o, pos = o.pos + new Vector2((k > 0 ? 25 : -12) + (Random.value - 0.5f) * 12, 18 + (Random.value - 0.5f) * 10), size = 56 + Random.value * 22, stretch = 0.68f + Random.value * 0.25f, angle = Random.value * 180 });
            }
            costPerDirt = TotalWettings * 100f / stains.Count;

            var stainLayer = ArcUI.Box(Scene, "Stains", 0, 0, 900, 540);
            foreach (var s in stains)
            {
                Color c; float hard = 0.3f;
                switch (s.kind)
                {
                    case "mud": c = new Color(0.42f, 0.29f, 0.18f, 0.8f); break;
                    case "spill": c = new Color(0.78f, 0.6f, 0.3f, 0.62f); hard = 0.55f; break;
                    case "scuff": c = new Color(0.3f, 0.27f, 0.25f, 0.5f); break;
                    default: c = new Color(0.54f, 0.41f, 0.25f, 0.85f); hard = 0.75f; break;
                }
                s.img = Pic(stainLayer, s.kind == "crumbs" ? Crumbs() : ChoreArt.Blob(hard), s.pos.x, s.pos.y, s.size, s.size * s.stretch * (s.kind == "scuff" ? 0.5f : 1), s.angle, c, false, "Stain " + s.kind);
            }
            trails = ArcUI.Box(Scene, "Trails", 0, 0, 900, 540);
            foreach (var o in room.objects.OrderBy(o => o.pos.y))
            {
                var g = ArcUI.Box(Scene, "Furniture " + o.label, 0, 0, o.w, o.h).CC(o.pos.x, o.pos.y, o.w, o.h);
                float iw = o.w * o.imgScale, ih = o.h * o.imgScale;
                var img = ArcUI.Img(g, ChoreArt.Get("Mop/" + o.asset), Color.white, (o.w - iw) / 2, (o.h - ih) / 2, iw, ih, true);
                if (o.squash != 1) { img.rectTransform.localScale = new Vector3(1, o.squash, 1); img.preserveAspect = false; img.rectTransform.sizeDelta = new Vector2(iw, iw * img.sprite.rect.height / Mathf.Max(1, img.sprite.rect.width)); img.rectTransform.anchoredPosition = new Vector2(0, -(o.h - img.rectTransform.sizeDelta.y * o.squash) / 2); }
                var cue = ArcUI.Panel(g, new Color(0.33f, 0.22f, 0.15f, 0.82f), o.w / 2 - 44, o.h / 2 + Mathf.Min(o.h * 0.25f, 50), 88, 22, SidUI.Pill, "Cue");
                o.cue = ArcUI.Txt(cue.transform, "tap to lift", 12, ArcUI.Heavy, Color.white, TextAnchor.MiddleCenter, 0, 0, 88, 22);
                o.rt = g;
            }
            // the bucket of water, then the mop
            bucketRt = ArcUI.Box(Scene, "Bucket", 0, 0, 126, 162).CC(BucketPt.x, 540 - 2.7f - 81, 126, 162);
            ArcUI.Img(bucketRt, ChoreArt.Blob(0.2f), new Color(0.6f, 0.95f, 0.95f, 0.0f), -28, -28, 182, 218, false).name = "Glow";
            ArcUI.Img(bucketRt, ChoreArt.Get("Mop/bucket"), Color.white, 0, 0, 126, 162, true);
            float blx = bucketLeft ? -BucketPt.x + 63 + 12 : -48;
            var bl = ArcUI.Panel(bucketRt, new Color(0.2f, 0.42f, 0.45f, 0.88f), blx, -30, 176, 26, SidUI.Pill, "Bucket label");
            bucketLbl = ArcUI.Txt(bl.transform, "", 12, ArcUI.Heavy, Color.white, TextAnchor.MiddleCenter, 0, 0, 176, 26);
            mop = new Vector2(BucketPt.x + (bucketLeft ? 68 : -68), BucketPt.y - 10);
            mopRt = ArcUI.Box(Scene, "Mop", 0, 0, 117, 227);
            mopRt.pivot = new Vector2(0.5f, 0.11f);
            mopImg = ArcUI.Img(mopRt, ChoreArt.Get("Mop/mop"), Color.white, 0, 0, 117, 227, true);
            PlaceMop();
            Step("1"); Meter(0);
            UpdateUi();
        }

        static Sprite crumbs;
        static Sprite Crumbs()
        {
            if (crumbs) return crumbs;
            var v = new SidVector(96, 96, 40, 40);
            var r = new System.Random(5);
            for (int i = 0; i < 14; i++) v.Circle(6 + (float)r.NextDouble() * 28, 6 + (float)r.NextDouble() * 28, 1.2f + (float)r.NextDouble() * 1.8f, Color.white);
            return crumbs = v.ToSprite("Crumbs");
        }

        static List<Vector2> Spread(List<Vector2> pts, int count)
        {
            var pool = new List<Vector2>(pts); Shuffle(pool);
            var sel = new List<Vector2>();
            if (pool.Count > 0) { sel.Add(pool[0]); pool.RemoveAt(0); }
            while (pool.Count > 0 && sel.Count < count)
            {
                int best = 0; float bs = -1;
                for (int i = 0; i < pool.Count; i++) { float sp = sel.Min(s => Vector2.Distance(s, pool[i])); if (sp > bs) { bs = sp; best = i; } }
                sel.Add(pool[best]); pool.RemoveAt(best);
            }
            return sel;
        }

        void PlaceMop()
        {
            mopRt.anchoredPosition = new Vector2(mop.x, -mop.y);
            mopRt.localRotation = Quaternion.Euler(0, 0, -lean);
            mopRt.SetAsLastSibling();
        }

        protected override void OnDown(Vector2 p)
        {
            if (complete) return;
            // the mop (its head is at the pivot; the handle reaches up)
            var local = p - mop;
            bool onMop = local.x > -58 && local.x < 58 && local.y > -200 && local.y < 30;
            if (onMop)
            {
                if (prep == "soaked") { BeginWring(); return; }
                if (prep == "wringing") return;
                dragging = true;
                dragOff = parked ? Vector2.zero : new Vector2(Mathf.Clamp(mop.x - p.x, -30, 30), Mathf.Clamp(mop.y - p.y, -42, 42));
                Sfx("pickup", 0.4f);
                return;
            }
            foreach (var o in room.objects.OrderByDescending(o => o.pos.y))
                if (!o.lifted && !o.returning && !o.cleaned && Mathf.Abs(p.x - o.pos.x) < o.w * 0.4f && Mathf.Abs(p.y - o.pos.y) < o.h * 0.4f)
                {
                    o.lifted = true; o.cue.text = "mop below"; Sfx("pickup", 0.5f); UpdateUi();
                    return;
                }
        }

        protected override void OnHold(Vector2 p, Vector2 delta, float dt)
        {
            if (!dragging || complete) return;
            var target = new Vector2(Mathf.Clamp(p.x + dragOff.x, 34, 866), Mathf.Clamp(p.y + dragOff.y, 82, 515));
            var from = mop;
            mop = target;
            if (prep == "soaking")
            {
                if (Vector2.Distance(target, WaterPt) > WaterExit) { prep = "dry"; UpdateUi(); }
                PlaceMop(); return;
            }
            if ((prep == "dry" || prep == "ready") && Vector2.Distance(target, WaterPt) < WaterEnter && prep == "dry")
            {
                prep = "soaking"; parked = false; Sfx("splash", 0.6f); UpdateUi(); PlaceMop(); return;
            }
            Sweep(from, target, dt);
            PlaceMop();
        }

        protected override void OnUp(Vector2 p)
        {
            if (!dragging) return;
            dragging = false; lean = 0; PlaceMop();
            if (prep == "soaking" && Vector2.Distance(mop, WaterPt) <= WaterExit) { prep = "soaked"; parked = true; mop = WaterPt + new Vector2(0, -6); PlaceMop(); Sfx("water", 0.5f); UpdateUi(); }
        }

        void BeginWring()
        {
            prep = "wringing"; wringingBusy = true; parked = false; wringT = 0;
            mop = new Vector2(bucketLeft ? 190 : 900 - 190, 540 - 170);
            PlaceMop(); Sfx("pour", 0.5f);
            UpdateUi();
        }

        void Sweep(Vector2 from, Vector2 to, float dt)
        {
            float span = Vector2.Distance(from, to);
            if (span < 0.3f) return;
            float targetLean = Mathf.Clamp((to.x - from.x) * 0.13f, -13, 13);
            lean = lean * 0.42f + targetLean * 0.58f;
            if (prep != "ready") { Remind(); return; }
            float eff = 0.16f + 0.84f * Mathf.Pow(cleanliness / 100f, 1.2f);
            float strength = Mathf.Clamp(dt * 5.7f, 0.075f, 0.2f) * eff;
            int steps = Mathf.Max(1, Mathf.CeilToInt(span / 13));
            for (int s = 1; s <= steps; s++) CleanAt(Vector2.Lerp(from, to, s / (float)steps), strength);
            if (wetness > 0 && Time.unscaledTime - lastTrail > 0.045f)
            {
                lastTrail = Time.unscaledTime;
                var mid = (from + to) / 2;
                var t = Pic(trails, ChoreArt.Blob(0.35f), mid.x, mid.y + 6, span + 132, 46, Mathf.Atan2(to.y - from.y, to.x - from.x) * Mathf.Rad2Deg, new Color(0.85f, 0.95f, 1f, 0.22f), false, "Trail");
                ArcFx.Life(t, 0.9f, 0.8f);
                if (Time.unscaledTime - lastMopSfx > 0.3f) { lastMopSfx = Time.unscaledTime; Sfx("scrub", 0.3f); }
            }
        }
        float lastMopSfx;

        void Remind() { if (reminder <= 0) { reminder = 0.72f; UpdateUi(); } }

        void CleanAt(Vector2 p, float strength)
        {
            if (prep != "ready" || wetness <= 0 || complete) return;
            float removed = 0;
            bool finalFill = wettings >= TotalWettings;
            float budget = finalFill ? float.MaxValue : wetness / costPerDirt;
            foreach (var s in stains)
            {
                float left = budget - removed; if (left <= 0) break;
                if (s.left <= 0) continue;
                if (s.owner != null && (!s.owner.lifted || s.owner.returning)) continue;
                float reach = MopR + s.size * 0.18f, gap = Vector2.Distance(p, s.pos);
                if (gap > reach) continue;
                float prox = 1 - gap / reach;
                float amt = Mathf.Min(s.left, strength * (0.7f + prox * 0.55f), left);
                float next = s.left - amt;
                if (next <= CleanEps && s.left <= left) next = 0;
                removed += s.left - next;
                s.left = next;
                if (next == 0) Sparkles(s.pos.x, s.pos.y, 20, 3, 12);
            }
            if (removed <= 0) return;
            cleaned += removed;
            float dep = Mathf.Clamp(wetness - removed * costPerDirt, 0, 100);
            wetness = finalFill ? 100 : dep < 0.5f ? 0 : dep;
            cleanliness = Mathf.Clamp(cleanliness - removed * 13, 0, 100);
            bool all = stains.All(s => s.left == 0);
            Meter(all ? 1 : Mathf.Min(0.99f, cleaned / stains.Count));
            CheckFurniture();
            if (all) Finish();
            else if (wetness <= 0) { prep = "dry"; Remind(); }
            UpdateUi();
        }

        void CheckFurniture()
        {
            foreach (var o in room.objects)
            {
                if (!o.lifted || o.returning || o.cleaned) continue;
                if (stains.Where(s => s.owner == o).All(s => s.left == 0)) { o.returning = true; o.liftT = 1; Sfx("place", 0.5f); }
            }
        }

        void Finish()
        {
            complete = true; dragging = false;
            Hint(room.label + " floor spotless: beautiful work!"); Step("OK"); Meter(1); Badge("100%");
            for (int i = 0; i < 4; i++) Sparkles(150 + i * 200, 380 + (i % 2) * 60, 60, 5);
            Sfx("chime_soft", 0.7f);
            Later(1.25f, Complete);
        }

        void UpdateUi()
        {
            if (complete) return;
            var lifted = room.objects.FirstOrDefault(o => o.lifted && !o.returning);
            string h = prep == "soaking" ? "Release the mop in the water to soak it."
                : prep == "wringing" ? "Lifting and wringing automatically..."
                : reminder > 0 ? "The mop is dry. Wet it, then wring it before cleaning."
                : prep == "dry" ? "Drag the mop into the water, then release it."
                : prep == "soaked" ? "Mop is wet. Click it once to lift and wring."
                : wetness <= 24 ? "The mop is nearly dry. Return it to the bucket soon."
                : lifted != null ? "Mop underneath the lifted " + lifted.label + "."
                : room.objects.Any(o => !o.cleaned) ? "Mop the visible mess, and click furniture to clean underneath."
                : "Clean every remaining stain to reach 100%.";
            Hint(h);
            string mopState = cleanliness > 65 ? "Clean" : cleanliness > 28 ? "Muddy" : "Needs water";
            string prepLbl = prep == "dry" ? "Dry" : prep == "soaking" ? "Soaking" : prep == "soaked" ? "Wet" : prep == "wringing" ? "Wringing" : "Ready";
            Badge(prepLbl + " · water " + Mathf.RoundToInt(wetness) + "%");
            Step(prep == "ready" ? "3" : prep == "soaked" || prep == "wringing" ? "2" : "1");
            bucketLbl.text = prep == "dry" ? "DROP MOP IN WATER" : prep == "soaked" ? "CLICK WET MOP" : prep == "ready" ? "MOP " + mopState.ToUpperInvariant() : prep == "soaking" ? "RELEASE TO SOAK" : "AUTO WRINGING";
        }

        protected override void Tick(float dt)
        {
            float now = Time.unscaledTime;
            if (reminder > 0) { reminder -= dt; if (reminder <= 0) UpdateUi(); }
            if (prep == "wringing")
            {
                wringT += dt;
                mopRt.localScale = new Vector3(1 + Mathf.Sin(wringT * 40) * 0.04f, 1 - Mathf.Abs(Mathf.Sin(wringT * 20)) * 0.05f, 1);
                if (wringT >= WringSeconds)
                {
                    prep = "ready"; wringingBusy = false; cleanliness = 100; wetness = 100;
                    wettings = Mathf.Min(TotalWettings, wettings + 1);
                    mopRt.localScale = Vector3.one;
                    Sfx("splash", 0.4f);
                    UpdateUi();
                }
            }
            foreach (var s in stains)
            {
                bool covered = s.owner != null && !s.owner.lifted && !s.owner.returning && !s.owner.cleaned;
                var c = s.img.color; c.a = Mathf.MoveTowards(c.a, covered ? 0 : s.left * (s.kind == "spill" ? 0.62f : s.kind == "scuff" ? 0.5f : 0.82f), dt * 3); s.img.color = c;
                s.img.rectTransform.localScale = Vector3.one * (0.84f + s.left * 0.16f);
            }
            foreach (var o in room.objects)
            {
                if (o.returning) { o.liftT -= dt / 0.5f; if (o.liftT <= 0) { o.returning = false; o.lifted = false; o.cleaned = true; o.cue.transform.parent.gameObject.SetActive(false); UpdateUi(); } }
                else o.liftT = Mathf.MoveTowards(o.liftT, o.lifted ? 1 : 0, dt / 0.3f);
                float e = Mathf.SmoothStep(0, 1, Mathf.Clamp01(o.liftT));
                o.rt.anchoredPosition = new Vector2(o.pos.x, -o.pos.y + e * Mathf.Min(o.h * 0.3f, 90));
                o.rt.localScale = Vector3.one * (1 + 0.02f * e);
            }
            // the mop gets muddier as it cleans; the bucket glows when it wants the mop
            mopImg.color = Color.Lerp(Color.white, new Color(0.62f, 0.5f, 0.38f), (100 - cleanliness) / 100f * 0.8f);
            bool wants = !complete && (prep == "dry" || prep == "soaking" || prep == "soaked");
            var glow = bucketRt.Find("Glow").GetComponent<Image>();
            glow.color = new Color(0.6f, 0.95f, 0.95f, wants ? 0.4f + Mathf.Sin(now * 4.6f) * 0.2f : 0);
            if (!wringingBusy) PlaceMop();
        }

        public override string AutoPlay()
        {
            prep = "ready"; wetness = 100; wettings = TotalWettings;
            foreach (var o in room.objects) o.lifted = true;
            foreach (var s in stains) s.left = 0;
            cleaned = stains.Count;
            CheckFurniture();
            Finish();
            return "mopped the " + room.label.ToLowerInvariant();
        }
    }
}
