using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace SidneyHarbor.Game
{
    /// <summary>Dusting (web DustingGame): a shelf in the bedroom, living room or garage with four dusty objects on it.
    /// Hold the feather duster and sweep the dust off the surface; click an object to lift it and dust the footprint
    /// underneath, and it settles back clean.  Done when every object is clean and 90% of the surface dust is gone.
    /// Logical space 800 x 480.</summary>
    public sealed class ChoreDusting : ChoreGame
    {
        const float SweepRadius = 64, SurfaceCleanAt = 0.9f;
        const int ObjectWeight = 6;

        sealed class Room { public string id, label, bg; public (string asset, string label, float width, float aspect)[] objects; public Vector2[][] layouts; public float left, right, top, bottom; }
        static readonly Room[] Rooms =
        {
            new Room { id = "bedroom", label = "Bedroom", bg = "Dusting/bg-bedroom",
                objects = new[] { ("bedroom-b1", "potted plant", 104f, 1300f / 1210), ("bedroom-b2", "purple jewelry box", 122f, 1536f / 1024), ("bedroom-b3", "bedside lamp", 96f, 1293f / 1217),
                                  ("bedroom-b4", "stack of books", 132f, 1536f / 1024), ("bedroom-b5", "photo frame", 102f, 1400f / 1123), ("bedroom-b6", "decorative branches", 128f, 1536f / 1024) },
                layouts = new[] { new[] { new Vector2(128, 306), new Vector2(310, 302), new Vector2(496, 304), new Vector2(676, 305) }, new[] { new Vector2(146, 306), new Vector2(326, 302), new Vector2(510, 305), new Vector2(660, 304) } },
                left = 38, right = 762, top = 267, bottom = 319 },
            new Room { id = "living-room", label = "Living Room", bg = "Dusting/bg-living-room",
                objects = new[] { ("living-l1", "blanket basket", 92f, 1374f / 1145), ("living-l2", "monstera plant", 88f, 1289f / 1221), ("living-l3", "stack of books", 104f, 1536f / 1024), ("living-l4", "dried-flower vase", 86f, 1333f / 1180) },
                layouts = new[] { new[] { new Vector2(247, 226), new Vector2(362, 224), new Vector2(476, 225), new Vector2(590, 226) }, new[] { new Vector2(242, 226), new Vector2(365, 224), new Vector2(484, 225), new Vector2(596, 226) } },
                left = 190, right = 610, top = 201, bottom = 228 },
            new Room { id = "garage", label = "Garage", bg = "Dusting/bg-garage",
                objects = new[] { ("garage-g1", "blue toolbox", 132f, 1536f / 1024), ("garage-g2", "potted cactus", 98f, 1336f / 1177), ("garage-g3", "coil of rope", 132f, 1669f / 942), ("garage-g4", "car photo", 106f, 1495f / 1052) },
                layouts = new[] { new[] { new Vector2(132, 293), new Vector2(314, 291), new Vector2(500, 293), new Vector2(675, 292) }, new[] { new Vector2(146, 293), new Vector2(326, 291), new Vector2(508, 293), new Vector2(660, 292) } },
                left = 28, right = 772, top = 245, bottom = 303 },
        };

        sealed class Obj { public string id, label; public Vector2 pos; public float w, h; public bool lifted, returning, cleaned; public RectTransform rt; public float liftT, wiggle; public Text cue; }
        sealed class Dust { public Vector2 pos; public float size, rot, amount = 1; public Obj owner; public bool clean; public Image img; public float fade; }

        Room room;
        readonly List<Obj> objects = new List<Obj>();
        readonly List<Dust> dust = new List<Dust>();
        int cleanedDust, cleanedObjects;
        RectTransform duster;
        bool dusting, done, started;
        Vector2 dusterPos = new Vector2(720, 420), lastPos;
        float lastPuff, tilt;

        public override void Build()
        {
            room = Rooms[Random.Range(0, Rooms.Length)];
            View(800, 480, ChoreArt.Get(room.bg));
            var tag = ArcUI.Panel(Scene, new Color(1, 0.99f, 0.96f, 0.75f), 400 - 70, 12, 140, 30, SidUI.Pill, "Location");
            ArcUI.Txt(tag.transform, room.label.ToUpperInvariant(), 13, ArcUI.Heavy, SidUI.Hex("#765a45"), TextAnchor.MiddleCenter, 0, 0, 140, 30);

            var layout = room.layouts[Random.Range(0, room.layouts.Length)];
            var defs = room.objects.ToList(); Shuffle(defs);
            for (int i = 0; i < 4; i++)
            {
                var d = defs[i];
                objects.Add(new Obj { id = d.asset + "-" + i, label = d.label, pos = layout[i], w = d.width, h = d.width / d.aspect });
            }
            // surface dust in a loose grid, clear of the objects; then a footprint of dust under each object
            int columns = room.id == "living-room" ? 9 : 12, rows = 3;
            for (int r = 0; r < rows; r++)
                for (int c = 0; c < columns; c++)
                {
                    float x = room.left + (c + 0.5f) / columns * (room.right - room.left) + (Random.value - 0.5f) * 8;
                    float y = room.top + (r + 0.5f) / rows * (room.bottom - room.top) + (Random.value - 0.5f) * 5;
                    if (objects.All(o => Vector2.Distance(new Vector2(x, y), o.pos) > 54))
                        dust.Add(new Dust { pos = new Vector2(x, y), size = 0.8f + Random.value * 0.55f, rot = -24 + Random.value * 48 });
                }
            var foot = new[] { new Vector2(-27, -13), new Vector2(-7, -18), new Vector2(17, -13), new Vector2(29, 7), new Vector2(7, 16), new Vector2(-22, 13) };
            foreach (var o in objects)
                foreach (var f in foot)
                    dust.Add(new Dust { pos = o.pos + f + new Vector2((Random.value - 0.5f) * 4, (Random.value - 0.5f) * 4), size = 1.05f + Random.value * 0.35f, rot = -24 + Random.value * 48, owner = o });

            var dustLayer = ArcUI.Box(Scene, "Dust", 0, 0, 800, 480);
            var blob = ChoreArt.Blob(0.25f);
            foreach (var d in dust)
                d.img = Pic(dustLayer, blob, d.pos.x, d.pos.y, 20.4f * d.size, 13.2f * d.size, d.rot, new Color(0.38f, 0.31f, 0.24f, 0.8f), false, "Dust");
            foreach (var o in objects)
            {
                var g = ArcUI.Box(Scene, "Object " + o.label, 0, 0, o.w, o.h);
                g.pivot = new Vector2(0.5f, 0); g.anchoredPosition = new Vector2(o.pos.x, -o.pos.y);
                var sh = ArcUI.Img(g, ChoreArt.Blob(0.4f), new Color(0.2f, 0.12f, 0.07f, 0.28f), o.w * 0.1f, o.h - 8, o.w * 0.8f, 14, false); sh.name = "Shadow";
                ArcUI.Img(g, ChoreArt.Get("Dusting/" + o.id.Substring(0, o.id.LastIndexOf('-'))), Color.white, 0, 0, o.w, o.h, true).name = "Art";
                // a light film of dust on the object itself
                ArcUI.Img(g, blob, new Color(0.55f, 0.47f, 0.37f, 0.35f), o.w * 0.15f, o.h * 0.2f, o.w * 0.7f, o.h * 0.6f, false).name = "Film";
                var cue = ArcUI.Panel(g, new Color(0.33f, 0.22f, 0.15f, 0.8f), o.w / 2 - 34, o.h + 4, 68, 22, SidUI.Pill, "Cue");
                o.cue = ArcUI.Txt(cue.transform, "tap", 12, ArcUI.Heavy, Color.white, TextAnchor.MiddleCenter, 0, 0, 68, 22);
                o.rt = g;
            }
            duster = ArcUI.Box(Scene, "Duster", 0, 0, 184, 92);
            duster.pivot = new Vector2(0.28f, 0.5f);
            var dimg = ArcUI.Img(duster, ChoreArt.Get("Dusting/duster"), Color.white, 0, 0, 95.7f, 178.5f, true);
            dimg.rectTransform.CC(92, 46, 95.7f, 178.5f); dimg.rectTransform.localRotation = Quaternion.Euler(0, 0, 90);
            PlaceDuster(dusterPos, 0);
            Step("1"); Meter(0); Badge("0%");
            UpdateHint();
        }

        void PlaceDuster(Vector2 p, float tiltDeg)
        {
            duster.anchoredPosition = new Vector2(p.x, -p.y);
            duster.localRotation = Quaternion.Euler(0, 0, -(-12 + tiltDeg));
        }

        Rect ObjRect(Obj o) => new Rect(o.pos.x - o.w / 2, o.pos.y - o.h, o.w, o.h);

        protected override void OnDown(Vector2 p)
        {
            if (done) return;
            // the duster first (it sits on top), then a dusty object to lift
            if (Vector2.Distance(p, dusterPos + new Vector2(30, 0)) < 70)
            {
                dusting = true; started = true; lastPos = p; dusterPos = p; PlaceDuster(p, 0);
                duster.localScale = Vector3.one * 1.06f; Sfx("fabric", 0.4f);
                return;
            }
            foreach (var o in objects)
                if (!o.cleaned && !o.lifted && !o.returning && ObjRect(o).Contains(p))
                {
                    o.lifted = true; started = true;
                    Sfx("pickup", 0.5f);
                    o.cue.text = "dust below";
                    UpdateHint();
                    return;
                }
        }

        protected override void OnHold(Vector2 p, Vector2 delta, float dt)
        {
            if (!dusting || done) return;
            var target = new Vector2(Mathf.Clamp(p.x, -12, 812), Mathf.Clamp(p.y, 120, 455));
            var from = dusterPos;
            dusterPos = target;
            var move = target - from;
            tilt = Mathf.Lerp(tilt, Mathf.Clamp(move.x * 0.08f / Mathf.Max(dt * 60, 0.5f), -8, 8), 0.5f);
            PlaceDuster(target, tilt);
            if (move.magnitude < 0.2f) return;
            int steps = Mathf.Max(1, Mathf.CeilToInt(move.magnitude / 11));
            float strength = Mathf.Clamp(dt * 5.4f, 0.07f, 0.18f);
            for (int s = 1; s <= steps; s++) CleanAt(from + move * s / steps, strength, move);
        }

        protected override void OnUp(Vector2 p)
        {
            if (!dusting) return;
            dusting = false;
            dusterPos = new Vector2(720, 420);
            duster.localScale = Vector3.one;
            PlaceDuster(dusterPos, 0);
        }

        void CleanAt(Vector2 point, float strength, Vector2 move)
        {
            int brushed = 0, completed = 0;
            foreach (var d in dust)
            {
                if (d.clean) continue;
                if (d.owner != null && (!d.owner.lifted || d.owner.returning)) continue;
                float dist = Vector2.Distance(point, d.pos);
                if (dist > SweepRadius) continue;
                float prox = 1 - dist / SweepRadius;
                float next = Mathf.Max(0, d.amount - strength * (0.5f + prox * 0.75f));
                if (next >= d.amount) continue;
                d.amount = next; brushed++;
                if (d.owner != null) d.owner.wiggle = 0.12f;
                if (next <= 0.035f) { d.clean = true; d.fade = 0.36f; cleanedDust++; completed++; }
            }
            if (brushed == 0) return;
            Puff(point, Mathf.Min(4, Mathf.CeilToInt(brushed / 2f)));
            if (Time.unscaledTime - lastSfx > 0.22f) { lastSfx = Time.unscaledTime; Sfx("fabric", 0.25f); }
            if (completed > 0) { UpdateProgress(); CheckFootprints(); FinishIfReady(); }
        }
        float lastSfx;

        void Puff(Vector2 p, int n)
        {
            if (Time.unscaledTime - lastPuff < 0.045f) return;
            lastPuff = Time.unscaledTime;
            for (int i = 0; i < Mathf.Min(7, n); i++)
            {
                var s = Pic(Scene, ChoreArt.Blob(0.3f), p.x, p.y, 7, 7, 0, new Color(0.47f, 0.4f, 0.29f, 0.65f), false, "Puff");
                var fx = ArcFx.Life(s, 0.62f, 0.5f); fx.drift = new Vector2((Random.value - 0.5f) * 100, 30 + Random.value * 60);
            }
        }

        void CheckFootprints()
        {
            foreach (var o in objects)
            {
                if (!o.lifted || o.cleaned || o.returning) continue;
                if (dust.Where(d => d.owner == o).All(d => d.clean)) { o.returning = true; o.liftT = 0; Puff(o.pos, 5); Sfx("place", 0.5f); }
            }
        }

        void UpdateProgress()
        {
            float total = dust.Count + objects.Count * ObjectWeight;
            float cleaned = cleanedDust + cleanedObjects * ObjectWeight;
            int pct = Mathf.Min(100, Mathf.RoundToInt(cleaned / total * 100));
            Meter(pct / 100f); Badge(pct + "%");
        }

        void FinishIfReady()
        {
            if (done || cleanedObjects < objects.Count || cleanedDust / (float)dust.Count < SurfaceCleanAt) return;
            done = true; dusting = false;
            foreach (var d in dust) if (!d.clean) { d.clean = true; d.fade = 0.36f; }
            cleanedDust = dust.Count;
            Meter(1); Badge("100%");
            Hint(room.label + " dusted beautifully!");
            Step("OK");
            dusterPos = new Vector2(720, 420); PlaceDuster(dusterPos, 0); duster.GetComponentInChildren<Image>().color = new Color(1, 1, 1, 0.4f);
            for (int i = 0; i < 3; i++) Sparkles(150 + i * 250, 260 - i * 30, 70, 5);
            Sfx("chime_soft", 0.7f);
            Later(0.95f, Complete);
        }

        void UpdateHint()
        {
            if (done) return;
            int left = objects.Count(o => !o.cleaned), lifted = objects.Count(o => o.lifted && !o.returning);
            Hint(lifted > 0 ? "Sweep the exposed dust to settle each object back into place."
                : left > 0 ? "Click a dusty object to lift it, then use the duster underneath."
                : "Objects are clean. Sweep away the last surface dust.");
            Step(left > 0 ? (objects.Count - left + 1).ToString() : "!");
        }

        protected override void Tick(float dt)
        {
            foreach (var d in dust)
            {
                bool covered = d.owner != null && !d.owner.lifted && !d.owner.returning && !d.owner.cleaned;
                float a = covered ? 0 : d.amount * (d.owner != null ? 1 : 0.92f);
                if (d.clean) { d.fade -= dt; a = Mathf.Max(0, d.fade / 0.36f) * 0.3f; }
                var c = d.img.color; c.a = Mathf.MoveTowards(c.a, a * 0.85f, dt * 4); d.img.color = c;
                float sc = d.clean ? 1 + (0.36f - Mathf.Max(0, d.fade)) * 1.2f : 0.78f + d.amount * 0.22f;
                d.img.rectTransform.localScale = Vector3.one * sc;
            }
            foreach (var o in objects)
            {
                float target = o.lifted && !o.returning ? 1 : 0;
                o.liftT = Mathf.MoveTowards(o.liftT, target, dt / (o.returning ? 0.48f : 0.3f));
                float e = Mathf.SmoothStep(0, 1, o.liftT);
                float wig = o.wiggle > 0 ? Mathf.Sin(Time.unscaledTime * 60) * 1.2f : 0;
                o.wiggle -= dt;
                o.rt.anchoredPosition = new Vector2(o.pos.x + wig, -o.pos.y + e * o.h * 0.37f);
                o.rt.localScale = Vector3.one * (1 + 0.035f * e);
                if (o.returning && o.liftT <= 0)
                {
                    o.returning = false; o.lifted = false; o.cleaned = true; cleanedObjects++;
                    o.cue.transform.parent.gameObject.SetActive(false);
                    var film = o.rt.Find("Film"); if (film) film.gameObject.SetActive(false);
                    Sparkles(o.pos.x, o.pos.y - o.h * 0.5f, o.w * 0.5f, 4);
                    UpdateProgress(); UpdateHint(); FinishIfReady();
                }
            }
            if (!started && Time.unscaledTime % 1.6f < dt) ArcFx.Shake(duster, 0.25f);
        }

        public override string AutoPlay()
        {
            foreach (var o in objects) o.lifted = true;
            foreach (var d in dust) { d.amount = 0; d.clean = true; }
            cleanedDust = dust.Count;
            foreach (var o in objects) { o.returning = true; o.liftT = 0; }
            Tick(0.01f);
            return "dusted the " + room.label.ToLowerInvariant();
        }
    }
}
