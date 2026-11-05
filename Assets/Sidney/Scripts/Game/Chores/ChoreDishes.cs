using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace SidneyHarbor.Game
{
    /// <summary>Washing Dishes (web WashingDishesGame): two to four dirty dishes wait beside the sink.  Drag one into the
    /// glowing wash area, scrub every grime spot with the sponge, tap the faucet handle to rinse the soap off, then put
    /// it in the drying rack.  One dish at a time; done when the rack holds them all.  Logical space 900 x 520.</summary>
    public sealed class ChoreDishes : ChoreGame
    {
        const float RinseSeconds = 1.35f;
        static readonly Vector2 Wash = new Vector2(470, 322), SpongeHome = new Vector2(335, 405);
        static readonly Vector2[] Slots = { new Vector2(782, 292), new Vector2(844, 292), new Vector2(782, 398), new Vector2(844, 398) };
        static readonly Rect RackDrop = Rect.MinMaxRect(710, 165, 900, 485);

        enum St { Dirty, Scrubbing, ReadyToRinse, Rinsing, Clean, Racked }
        sealed class Grime { public Vector2 off; public float size; public string kind; public Image img; public bool cleaned; public float fade; }
        sealed class Dish
        {
            public string type, asset; public St st = St.Dirty; public Vector2 home, pos, target; public float cleanedAmount;
            public RectTransform rt; public readonly List<Grime> grime = new List<Grime>(); public RectTransform suds; public float w, h;
        }

        readonly List<Dish> dishes = new List<Dish>();
        Dish active, dragDish; Vector2 dragOffset, dragOrigin;
        bool spongeHeld, complete, faucetOn;
        Vector2 spongeTarget = SpongeHome, spongeVis = SpongeHome, lastScrub;
        RectTransform sponge, water, washZone, rackRt, faucetHint;
        Text faucetHintT;
        float rinse, lastBubble, alertWash, alertRinse, alertRack;
        Image washImg;

        public override void Build()
        {
            View(900, 520, ChoreArt.Get("Dishes/background"));
            Pic(Scene, ChoreArt.Get("Dishes/sink"), 183.6f + 256.5f, 197.6f + 160.3f, 513, 320.6f, 0, null, true, "Sink");
            washImg = Pic(Scene, ChoreArt.Ring(0.03f, true), Wash.x, Wash.y, 225, 224, 0, new Color(0.91f, 0.98f, 0.95f, 0.75f), false, "Wash");
            washZone = washImg.rectTransform;
            var washLbl = Label(washZone, "WASH", 16, new Color(1, 1, 1, 0.85f), 112, 26, 100, 24);
            var rack = ArcUI.Box(Scene, "Rack", 726, 198, 171, 307); rackRt = rack;
            ArcUI.Img(rack, ChoreArt.Get("Dishes/dry-rack"), Color.white, 0, 0, 171, 307, true);
            var dry = ArcUI.Panel(rack, new Color(0.97f, 0.93f, 0.85f, 0.85f), 55, -26, 60, 24, SidUI.Pill, "Dry"); ArcUI.Txt(dry.transform, "DRY", 13, ArcUI.Heavy, SidUI.Hex("#665444"), TextAnchor.MiddleCenter, 0, 0, 60, 24);
            var dirty = ArcUI.Panel(Scene, new Color(0.97f, 0.93f, 0.85f, 0.85f), 29, 276, 118, 24, SidUI.Pill, "Dirty label");
            ArcUI.Txt(dirty.transform, "DIRTY DISHES", 12, ArcUI.Heavy, SidUI.Hex("#665444"), TextAnchor.MiddleCenter, 0, 0, 118, 24);

            // the faucet: picture, its running water, and the handle you tap
            water = ArcUI.Box(Scene, "Water", 461, 166, 19, 110);
            ArcUI.Img(water, ChoreArt.Gradient(new Color(0.9f, 0.98f, 1f, 0.95f), new Color(0.44f, 0.8f, 0.91f, 0.6f)), Color.white, 0, 0, 19, 110, false);
            water.gameObject.SetActive(false);
            Pic(Scene, ChoreArt.Get("Dishes/faucet"), 369 + 59.4f, 46.8f + 114.4f, 118.8f, 228.8f, 0, null, false, "Faucet");
            faucetHint = ArcUI.Panel(Scene, new Color(0.15f, 0.42f, 0.45f, 0.85f), 340, 256, 110, 24, SidUI.Pill, "Faucet hint").rectTransform;
            faucetHintT = ArcUI.Txt(faucetHint, "TAP HANDLE", 12, ArcUI.Heavy, Color.white, TextAnchor.MiddleCenter, 0, 0, 110, 24);

            CreateRound();
            sponge = Pic(Scene, ChoreArt.Get("Dishes/sponge"), SpongeHome.x, SpongeHome.y, 85.5f, 85.5f, -8, null, true, "Sponge").rectTransform;
            Hint("Drag a dirty dish into the glowing wash area.");
            Badge("0/" + dishes.Count);
            Step("1");
            Meter(0);
        }

        void CreateRound()
        {
            int count = 2 + Random.Range(0, 3);
            var homes = new Dictionary<int, Vector2[]>
            {
                { 2, new[] { new Vector2(55, 345), new Vector2(118, 425) } },
                { 3, new[] { new Vector2(55, 325), new Vector2(118, 375), new Vector2(55, 440) } },
                { 4, new[] { new Vector2(55, 330), new Vector2(118, 330), new Vector2(55, 430), new Vector2(118, 430) } },
            };
            var types = new List<string> { "plate", "glass", "cup" }; Shuffle(types);
            var sel = new List<string>();
            for (int i = 0; i < count; i++) sel.Add(i < types.Count ? types[i] : types[Random.Range(0, types.Count)]);
            Shuffle(sel);
            int cupIndex = Random.value < 0.5f ? 0 : 1;
            var spots = new[] { new Vector2(-30, -19), new Vector2(0, -27), new Vector2(29, -17), new Vector2(-38, 7), new Vector2(-12, 4), new Vector2(18, 5), new Vector2(40, 10), new Vector2(-27, 28), new Vector2(4, 27), new Vector2(31, 29) };
            var residues = new Dictionary<string, string[]>
            {
                { "plate", new[] { "smear", "grease", "crumb", "streak", "smear", "crumb", "grease", "crumb", "streak", "smear" } },
                { "glass", new[] { "streak", "grease", "streak", "crumb", "grease", "streak", "crumb", "grease", "streak", "crumb" } },
                { "cup", new[] { "grease", "streak", "crumb", "smear", "grease", "crumb", "streak", "smear", "crumb", "grease" } },
            };
            for (int i = 0; i < count; i++)
            {
                string type = sel[i];
                string asset = type == "plate" ? "plate" : type == "glass" ? "glass" : (cupIndex++ % 2 == 1 ? "cup-cream" : "cup-peach");
                var d = new Dish { type = type, asset = asset, home = homes[count][i] };
                d.pos = d.target = d.home;
                d.w = type == "glass" ? 59.4f : 103.5f; d.h = type == "glass" ? 79.2f : 103.5f;
                var g = ArcUI.Box(Scene, "Dish " + type, 0, 0, d.w, d.h).CC(d.pos.x, d.pos.y, d.w, d.h);
                ArcUI.Img(g, ChoreArt.Blob(0.4f), new Color(0.27f, 0.24f, 0.21f, 0.28f), d.w * 0.12f, d.h * 0.78f, d.w * 0.76f, d.h * 0.24f, false).name = "Shadow";
                ArcUI.Img(g, ChoreArt.Get("Dishes/" + asset), Color.white, 0, 0, d.w, d.h, true).name = "Art";
                var sp = spots.ToList(); Shuffle(sp);
                var kinds = residues[type];
                for (int k = 0; k < sp.Count; k++)
                {
                    var gr = new Grime { kind = kinds[k], off = sp[k] + new Vector2((Random.value - 0.5f) * 9, (Random.value - 0.5f) * 7), size = 13 + Random.value * 10 };
                    float x = d.w * (0.5f + gr.off.x * 0.0072f), y = d.h * (0.5f + gr.off.y * 0.0072f);
                    Color c; float sx = 1, sy = 1;
                    switch (gr.kind)
                    {
                        case "grease": c = new Color(0.85f, 0.7f, 0.35f, 0.62f); break;
                        case "smear": c = new Color(0.55f, 0.36f, 0.2f, 0.58f); sx = 1.3f; break;
                        case "crumb": c = new Color(0.42f, 0.29f, 0.16f, 0.85f); sx = sy = 0.55f; break;
                        default: c = new Color(0.62f, 0.47f, 0.31f, 0.5f); sx = 1.7f; sy = 0.45f; break;
                    }
                    var gi = ArcUI.Img(g, ChoreArt.Blob(gr.kind == "crumb" ? 0.6f : 0.3f), c, 0, 0, gr.size * sx, gr.size * sy, false);
                    gi.rectTransform.CC(x, y, gr.size * sx, gr.size * sy);
                    gi.rectTransform.localRotation = Quaternion.Euler(0, 0, Random.Range(-60f, 60f));
                    gi.name = "Grime"; gr.img = gi;
                    d.grime.Add(gr);
                }
                d.suds = ArcUI.Box(g, "Suds", 0, 0, d.w, d.h);
                for (int k = 0; k < 5; k++)
                {
                    float r = Random.Range(10f, 20f);
                    var b = ArcUI.Img(d.suds, ChoreArt.Ring(0.2f), new Color(1, 1, 1, 0.9f), 0, 0, r, r, false);
                    b.rectTransform.CC(d.w * Random.Range(0.25f, 0.75f), d.h * Random.Range(0.25f, 0.75f), r, r);
                }
                d.suds.gameObject.SetActive(false);
                d.rt = g;
                dishes.Add(d);
            }
        }

        void Announce(string text, string alert = null)
        {
            Hint(text);
            if (alert == "wash") alertWash = 0.7f; else if (alert == "rinse") alertRinse = 0.7f; else if (alert == "rack") alertRack = 0.7f;
        }

        bool OnFaucet(Vector2 p) => new Rect(360, 120, 110, 140).Contains(p);

        protected override void OnDown(Vector2 p)
        {
            if (complete) return;
            if (OnFaucet(p)) { ToggleFaucet(); return; }
            // the sponge sits on top
            if (Vector2.Distance(p, spongeVis) < 46)
            {
                if (active == null || active.st != St.Scrubbing) { Announce(active == null ? "Wash a dish first: drag it into the sink." : "This dish is past scrubbing.", "wash"); return; }
                spongeHeld = true; lastScrub = p; spongeTarget = spongeVis = p; Sfx("scrub", 0.4f);
                return;
            }
            for (int i = dishes.Count - 1; i >= 0; i--)
            {
                var d = dishes[i];
                if (d.st == St.Racked) continue;
                if (Mathf.Abs(p.x - d.pos.x) > d.w / 2 || Mathf.Abs(p.y - d.pos.y) > d.h / 2) continue;
                if (d.st == St.Dirty && active != null && active != d) { Announce("Finish washing, rinsing, and drying the current dish first.", "wash"); ArcFx.Shake(d.rt, 0.3f); return; }
                if (d.st == St.ReadyToRinse || d.st == St.Rinsing) { Announce("Leave the soapy dish in the sink and tap the faucet.", "rinse"); return; }
                dragDish = d; dragOffset = p - d.pos; dragOrigin = d.pos;
                d.rt.SetAsLastSibling(); sponge.SetAsLastSibling();
                d.rt.localScale = Vector3.one * 1.06f;
                Sfx("pickup", 0.45f);
                return;
            }
        }

        protected override void OnHold(Vector2 p, Vector2 delta, float dt)
        {
            if (dragDish != null)
            {
                dragDish.pos = new Vector2(Mathf.Clamp(p.x - dragOffset.x, 50, 875), Mathf.Clamp(p.y - dragOffset.y, 145, 455));
                dragDish.target = dragDish.pos;
            }
            else if (spongeHeld)
            {
                var next = new Vector2(Mathf.Clamp(p.x, 315, 555), Mathf.Clamp(p.y, 215, 425));
                spongeTarget = next;
                Scrub(lastScrub, next);
                lastScrub = next;
            }
        }

        protected override void OnUp(Vector2 p)
        {
            if (spongeHeld) { spongeHeld = false; spongeTarget = SpongeHome; }
            if (dragDish != null) { var d = dragDish; dragDish = null; d.rt.localScale = Vector3.one; Drop(d); }
        }

        void Drop(Dish d)
        {
            var p = d.pos;
            bool inRack = RackDrop.Contains(p), inWash = Vector2.Distance(p, Wash) <= 130;
            if (inRack)
            {
                if (d.st == St.Clean) { RackDish(d); return; }
                Announce(d.st == St.ReadyToRinse || d.st == St.Rinsing ? "Rinse the soap off first." : "This dish still needs washing.", d.st == St.Dirty || d.st == St.Scrubbing ? "wash" : "rinse");
            }
            else if (inWash && (d.st == St.Dirty || d.st == St.Scrubbing))
            {
                if (active != null && active != d) Announce("Finish the dish already in the sink first.", "wash");
                else
                {
                    active = d; d.st = St.Scrubbing; d.target = Wash;
                    spongeTarget = SpongeHome;
                    Sfx("splash", 0.4f);
                    Announce("Scrub back and forth across every grime spot.");
                    return;
                }
            }
            d.target = d.st == St.Dirty ? d.home : dragOrigin;
        }

        void Scrub(Vector2 from, Vector2 to)
        {
            int n = Mathf.CeilToInt(Vector2.Distance(from, to) / 14);
            for (int i = 1; i <= n; i++) CleanAt(Vector2.Lerp(from, to, i / (float)n));
        }

        void CleanAt(Vector2 p)
        {
            var d = active;
            if (d == null || d.st != St.Scrubbing || Vector2.Distance(p, d.pos) > 92) return;
            bool changed = false;
            foreach (var g in d.grime)
            {
                if (g.cleaned) continue;
                if (Vector2.Distance(p, d.pos + g.off) < 44) { g.cleaned = true; g.fade = 0.3f; changed = true; }
            }
            if (!changed) return;
            Bubbles(p);
            if (Time.unscaledTime - lastScrubSfx > 0.18f) { lastScrubSfx = Time.unscaledTime; Sfx("scrub", 0.45f); }
            float amount = d.grime.Count(g => g.cleaned) / (float)d.grime.Count;
            d.cleanedAmount = amount;
            if (amount >= 0.9f)
            {
                foreach (var g in d.grime) if (!g.cleaned) { g.cleaned = true; g.fade = 0.3f; }
                d.st = St.ReadyToRinse; d.target = Wash;
                d.suds.gameObject.SetActive(true);
                spongeHeld = false; spongeTarget = SpongeHome;
                Announce("Nice and soapy! Tap the faucet to rinse it here in the sink.", "rinse");
            }
            else Hint("Keep scrubbing: " + Mathf.RoundToInt(amount * 100) + "% clean.");
            UpdateMeter();
        }
        float lastScrubSfx;

        void Bubbles(Vector2 p)
        {
            if (Time.unscaledTime - lastBubble < 0.065f) return;
            lastBubble = Time.unscaledTime;
            for (int i = 0; i < 3; i++)
            {
                float r = Random.Range(7f, 14f);
                var b = Pic(Scene, ChoreArt.Ring(0.22f), p.x + (Random.value - 0.5f) * 20, p.y, r, r, 0, new Color(1, 1, 1, 0.9f), false, "Bubble");
                var fx = ArcFx.Life(b, 0.8f, 0.4f); fx.drift = new Vector2((Random.value - 0.5f) * 50, 40 + Random.value * 30);
            }
        }

        void ToggleFaucet()
        {
            var d = active;
            Sfx("ui_click", 0.5f);
            if (d == null) { Announce("Wash a dish first.", "wash"); return; }
            if (d.st == St.Rinsing) { faucetOn = false; d.st = St.ReadyToRinse; Announce("Water off. Tap the faucet again to finish rinsing.", "rinse"); return; }
            if (d.st == St.ReadyToRinse && Vector2.Distance(d.pos, Wash) <= 24) { faucetOn = true; d.st = St.Rinsing; Sfx("water", 0.6f); Announce("Water on: the dish is rinsing."); return; }
            if (d.st == St.Clean) Announce("This dish is clean. Move it to DRY.", "rack");
            else Announce("Scrub away the grime before turning on the water.", "wash");
        }

        void RackDish(Dish d)
        {
            int slot = dishes.Count(x => x.st == St.Racked);
            d.st = St.Racked; d.target = Slots[slot];
            d.rt.localScale = Vector3.one * 0.62f;
            active = null; rinse = 0;
            Sfx("place", 0.8f);
            int racked = slot + 1;
            Badge(racked + "/" + dishes.Count);
            if (dishes.All(x => x.st == St.Racked))
            {
                complete = true;
                Announce("All clean: the rack is sparkling!");
                Step("OK");
                Sparkles(810, 340, 90, 8);
                Later(1.05f, Complete);
            }
            else { Announce("Clink! Choose the next dirty dish."); Step((racked + 1).ToString()); }
            UpdateMeter();
        }

        void UpdateMeter()
        {
            float sum = 0;
            foreach (var d in dishes)
                sum += d.st == St.Racked ? 1 : d.st == St.Clean ? 0.82f : d.st == St.Rinsing ? 0.65f + rinse * 0.17f : d.st == St.ReadyToRinse ? 0.65f : d.cleanedAmount * 0.65f;
            Meter(sum / dishes.Count);
        }

        protected override void Tick(float dt)
        {
            // rinsing runs while the water is on and the dish sits under the tap
            if (active != null && active.st == St.Rinsing && faucetOn)
            {
                rinse = Mathf.Clamp01(rinse + dt / RinseSeconds);
                if (rinse >= 1)
                {
                    faucetOn = false; active.st = St.Clean; active.suds.gameObject.SetActive(false);
                    Sparkles(active.pos.x, active.pos.y, 50, 5);
                    Sfx("chime_soft", 0.6f);
                    Announce("Sparkling clean! Place it in the drying rack.", "rack");
                }
                UpdateMeter();
            }
            water.gameObject.SetActive(faucetOn);
            if (faucetOn) { water.sizeDelta = new Vector2(19 + Mathf.Sin(Time.unscaledTime * 40) * 1.2f, (active != null && active.type == "cup" ? 284 : 276) - 166); }
            faucetHintT.text = faucetOn ? "WATER ON" : "TAP HANDLE";
            foreach (var d in dishes)
            {
                if (d != dragDish) d.pos = Vector2.Lerp(d.pos, d.target, 1 - Mathf.Exp(-16 * dt));
                d.rt.anchoredPosition = new Vector2(d.pos.x, -d.pos.y);
                if (d.suds.gameObject.activeSelf)
                    foreach (var img in d.suds.GetComponentsInChildren<Image>()) img.color = new Color(1, 1, 1, 0.9f * (d.st == St.Rinsing ? 1 - rinse : 1));
                foreach (var g in d.grime)
                    if (g.cleaned && g.img && g.img.enabled)
                    {
                        g.fade -= dt;
                        var c = g.img.color; c.a = Mathf.Max(0, c.a - dt * 3); g.img.color = c;
                        if (c.a <= 0) g.img.enabled = false;
                    }
            }
            spongeVis = Vector2.Lerp(spongeVis, spongeTarget, 1 - Mathf.Exp(-(spongeHeld ? 30 : 10) * dt));
            sponge.anchoredPosition = new Vector2(spongeVis.x, -spongeVis.y);
            sponge.GetComponent<Image>().color = new Color(1, 1, 1, active != null && active.st == St.Scrubbing ? 1 : 0.6f);
            sponge.localScale = Vector3.one * (active != null && active.st == St.Scrubbing && !spongeHeld ? 1 + Mathf.Sin(Time.unscaledTime * 5) * 0.04f : 1);

            alertWash -= dt; alertRinse -= dt; alertRack -= dt;
            float pulse = 0.5f + Mathf.Sin(Time.unscaledTime * 6) * 0.5f;
            washImg.color = alertWash > 0 ? Color.Lerp(new Color(0.91f, 0.98f, 0.95f, 0.75f), ArcUI.Warn, pulse) : new Color(0.91f, 0.98f, 0.95f, 0.75f);
            faucetHint.localScale = Vector3.one * (alertRinse > 0 || (active != null && active.st == St.ReadyToRinse) ? 1 + pulse * 0.08f : 1);
            rackRt.localScale = Vector3.one * (alertRack > 0 ? 1 + pulse * 0.03f : 1);
        }

        public override string AutoPlay()
        {
            foreach (var d in dishes)
            {
                active = d; d.st = St.Scrubbing; d.pos = d.target = Wash;
                foreach (var g in d.grime) g.cleaned = true;
                d.cleanedAmount = 1; d.st = St.Clean;
                RackDish(d);
            }
            return "washed " + dishes.Count + " dishes";
        }
    }
}
