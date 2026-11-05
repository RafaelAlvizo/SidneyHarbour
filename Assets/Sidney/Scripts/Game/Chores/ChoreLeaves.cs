using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace SidneyHarbor.Game
{
    /// <summary>Leaf Cleaning / Blowing (web LeafBlowingGame): 28 fallen leaves on the lawn and a tarp at one edge.
    /// Hold the leaf blower and drag: it turns toward the pointer and its cone of air pushes the leaves; a leaf that
    /// reaches the tarp stays on the pile.  Leaves bounce gently off the yard's edges.  Done when every leaf is on the
    /// tarp.  Logical space 800 x 480.</summary>
    public sealed class ChoreLeaves : ChoreGame
    {
        const int LeafCount = 28;
        const float BlowRange = 300, ConeHalf = Mathf.PI * 0.325f, BlowForce = 880, Follow = 16, Lead = 44, EdgeAssist = 46;
        static readonly Rect Yard = Rect.MinMaxRect(24, 24, 776, 456);

        sealed class Leaf { public Vector2 pos, vel, settle; public float rot, rotVel, size, settleDelay; public int kind; public bool collected; public RectTransform rt; public Image img; }
        readonly List<Leaf> leaves = new List<Leaf>();
        Vector2 zone; float zrx, zry;
        Vector2 blower, targetPt; float angle;
        bool blowing, done, started;
        int collected; float lastCollected, lastParticle, finishAt;
        RectTransform blowerRt, zoneRt, air, cue;
        Image zoneRing;

        public override void Build()
        {
            View(800, 480, ChoreArt.Get("Leaves/yard"));
            ArcUI.Img(Scene, SidArcadeArt.Vignette(), new Color(0.18f, 0.32f, 0.1f, 0.35f), 0, 0, 800, 480, false);
            MakeRound();

            zoneRt = ArcUI.Box(Scene, "Tarp", 0, 0, zrx * 2, zry * 2).CC(zone.x, zone.y, zrx * 2, zry * 2);
            ArcUI.Img(zoneRt, ChoreArt.Blob(0.6f), new Color(0.19f, 0.24f, 0.11f, 0.35f), 3 - 6, 7 - 5, zrx * 2 + 12, zry * 2 + 10, false).name = "Shadow";
            ArcUI.Img(zoneRt, ChoreArt.Disc(), SidUI.Hex("#75451f"), -2, -2, zrx * 2 + 4, zry * 2 + 4, false).name = "Edge";
            ArcUI.Img(zoneRt, ChoreArt.Disc(), SidUI.Hex("#d7aa58"), 0, 0, zrx * 2, zry * 2, false).name = "Tarp";
            ArcUI.Img(zoneRt, ChoreArt.Blob(0.2f), new Color(0.95f, 0.84f, 0.55f, 0.8f), zrx * 0.3f, zry * 0.2f, zrx * 1.1f, zry * 1.1f, false).name = "Sheen";
            zoneRing = ArcUI.Img(zoneRt, ChoreArt.Ring(0.04f, true), new Color(1, 0.92f, 0.66f, 0.92f), 8, 8, zrx * 2 - 16, zry * 2 - 16, false);
            var pile = ArcUI.Panel(zoneRt, new Color(0.42f, 0.22f, 0.1f, 0.9f), zrx - 29, zry - 13, 58, 26, SidUI.Round, "Pile");
            ArcUI.Txt(pile.transform, "PILE", 13, ArcUI.Heavy, SidUI.Hex("#ffe6a4"), TextAnchor.MiddleCenter, 0, 0, 58, 26);

            for (int i = 0; i < leaves.Count; i++)
            {
                var l = leaves[i];
                var sp = ChoreArt.Get("Leaves/leaf-" + (l.kind + 1));
                float h = l.size * 2.8f, w = h * (sp.rect.height > 0 ? sp.rect.width / sp.rect.height : 1);
                l.img = Pic(Scene, sp, l.pos.x, l.pos.y, w, h, l.rot * Mathf.Rad2Deg, null, false, "Leaf");
                var shadow = l.img.gameObject.AddComponent<Shadow>(); shadow.effectColor = new Color(0.23f, 0.16f, 0.08f, 0.3f); shadow.effectDistance = new Vector2(0, -2);
                l.rt = l.img.rectTransform;
            }
            air = ArcUI.Box(Scene, "Air", 0, 0, 1, 1);
            for (int i = 0; i < 5; i++) ArcUI.Img(air, ChoreArt.Blob(0.1f), new Color(0.88f, 0.97f, 0.84f, 0.6f), 0, 0, 52, 4, false).name = "Gust";
            air.gameObject.SetActive(false);

            blowerRt = ArcUI.Box(Scene, "Blower", 0, 0, 1, 1);
            ArcUI.Img(blowerRt, ChoreArt.Blob(0.4f), new Color(0.16f, 0.22f, 0.11f, 0.26f), -65, 11, 120, 28, false).name = "Shadow";
            var art = ArcUI.Img(blowerRt, ChoreArt.Get("Leaves/blower"), Color.white, -68, -45, 136, 91, true); art.name = "Art";
            art.rectTransform.pivot = new Vector2(0.5f, 0.5f); art.rectTransform.anchoredPosition = new Vector2(0.5f, -0.5f) ; art.rectTransform.localScale = new Vector3(-1, 1, 1);
            PlaceBlower(0);
            cue = ArcUI.Panel(Scene, new Color(0.38f, 0.24f, 0.12f, 0.88f), 0, 0, 170, 30, SidUI.Pill, "Cue").rectTransform;
            ArcUI.Txt(cue, "Hold + drag to blow", 14, ArcUI.Heavy, Color.white, TextAnchor.MiddleCenter, 0, 0, 170, 30);
            cue.CC(Mathf.Clamp(blower.x, 100, 700), Mathf.Clamp(blower.y - 70, 30, 450), 170, 30);
            ArcFx.Bob(cue, 4, 0.8f);
            Hint("Hold the blower and drag toward the tarp.");
            Step("1"); Meter(0); Badge("0%");
            lastCollected = Time.unscaledTime;
        }

        void MakeRound()
        {
            int side = Random.Range(0, 4);
            if (side == 0) { zone = new Vector2(95, Rand(155, 325)); zrx = 67; zry = 58; blower = new Vector2(690, Rand(150, 330)); }
            else if (side == 1) { zone = new Vector2(705, Rand(155, 325)); zrx = 67; zry = 58; blower = new Vector2(110, Rand(150, 330)); }
            else if (side == 2) { zone = new Vector2(Rand(255, 545), 91); zrx = 76; zry = 52; blower = new Vector2(Rand(210, 590), 385); }
            else { zone = new Vector2(Rand(255, 545), 389); zrx = 76; zry = 52; blower = new Vector2(Rand(210, 590), 95); }
            targetPt = blower;
            angle = Mathf.Atan2(zone.y - blower.y, zone.x - blower.x);
            int offset = Random.Range(0, 8);
            for (int id = 0; id < LeafCount; id++)
            {
                Vector2 p;
                do p = new Vector2(Rand(115, 685), Rand(100, 380));
                while (Mathf.Sqrt(Sq((p.x - zone.x) / zrx) + Sq((p.y - zone.y) / zry)) < 1.5f || Vector2.Distance(p, blower) < 75);
                float pa = Rand(0, Mathf.PI * 2), pr = Mathf.Sqrt(Random.value) * 42;
                leaves.Add(new Leaf { pos = p, rot = Rand(0, Mathf.PI * 2), size = Rand(9, 14), kind = (id * 5 + offset) % 8,
                    settle = new Vector2(zone.x + Mathf.Cos(pa) * pr, zone.y + Mathf.Sin(pa) * pr * 0.55f) });
            }
        }
        static float Sq(float v) => v * v;

        bool InZone(Leaf l) => Sq((l.pos.x - zone.x) / zrx) + Sq((l.pos.y - zone.y) / zry) <= 0.8f;

        Vector2 EdgeSafe(Leaf l, Vector2 d)
        {
            float m = l.size + 3;
            float left = l.pos.x - (Yard.xMin + m), right = Yard.xMax - m - l.pos.x, top = l.pos.y - (Yard.yMin + m), bottom = Yard.yMax - m - l.pos.y;
            if (left < EdgeAssist && d.x < 0) d.x = Mathf.Max(0.28f, 1 - left / EdgeAssist);
            if (right < EdgeAssist && d.x > 0) d.x = -Mathf.Max(0.28f, 1 - right / EdgeAssist);
            if (top < EdgeAssist && d.y < 0) d.y = Mathf.Max(0.28f, 1 - top / EdgeAssist);
            if (bottom < EdgeAssist && d.y > 0) d.y = -Mathf.Max(0.28f, 1 - bottom / EdgeAssist);
            return d.magnitude > 0 ? d.normalized : Vector2.right;
        }

        protected override void OnDown(Vector2 p)
        {
            if (done || Vector2.Distance(p, blower) > 140) return;
            targetPt = p; blowing = true;
            if (!started) { started = true; cue.gameObject.SetActive(false); Hint("Keep holding: sweep the airflow behind the leaves."); }
            Sfx("amb_wind", 0.35f);
        }
        protected override void OnHold(Vector2 p, Vector2 delta, float dt) { if (blowing) targetPt = p; }
        protected override void OnUp(Vector2 p) { blowing = false; targetPt = blower; }

        void Collect(Leaf l)
        {
            if (l.collected) return;
            l.collected = true; l.vel = Vector2.zero; l.settleDelay = 0;
            collected++; lastCollected = Time.unscaledTime;
            int pct = Mathf.RoundToInt(collected * 100f / LeafCount);
            Meter(pct / 100f); Badge(pct + "%");
            if (collected % 4 == 0) Sfx("fabric", 0.3f);
            if (collected == LeafCount) Finish();
        }

        void Finish()
        {
            if (done) return;
            done = true; blowing = false; finishAt = Time.unscaledTime;
            for (int i = 0; i < leaves.Count; i++)
            {
                var l = leaves[i];
                l.settle = zone + (l.settle - zone) * 0.82f;
                if (!l.collected) { l.collected = true; l.settleDelay = (i % 5) * 0.07f; }
            }
            Meter(1); Badge("100%"); Step("OK");
            Hint("The yard is clear!");
            var tick = ArcUI.Box(Scene, "Done", 0, 0, 50, 50).CC(zone.x, zone.y - zry - 24, 50, 50);
            ArcUI.Img(tick, ChoreArt.Disc(), SidUI.Hex("#fff8dc"), 0, 0, 50, 50, false);
            ArcUI.Icon(tick, "check", SidUI.Hex("#4c9b4e"), 25, 25, 34);
            ArcFx.Pop(tick, 0.38f);
            Sparkles(zone.x, zone.y, zrx, 7);
            Sfx("chime_soft", 0.7f);
            Later(1.25f, Complete);
        }

        void PlaceBlower(float now)
        {
            float vib = blowing ? Mathf.Sin(now * 70) * 1.2f : 0;
            blowerRt.anchoredPosition = new Vector2(blower.x, -(blower.y + vib));
            blowerRt.localRotation = Quaternion.Euler(0, 0, -angle * Mathf.Rad2Deg);
        }

        protected override void Tick(float dt)
        {
            float now = Time.unscaledTime;
            dt = Mathf.Min(dt, 0.033f);
            if (blowing && !done)
            {
                var d = targetPt - blower;
                if (d.magnitude > 3)
                {
                    angle = Mathf.Atan2(d.y, d.x);
                    var want = targetPt - new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * Lead;
                    float f = 1 - Mathf.Exp(-Follow * dt);
                    blower.x += (Mathf.Clamp(want.x, Yard.xMin + 30, Yard.xMax - 30) - blower.x) * f;
                    blower.y += (Mathf.Clamp(want.y, Yard.yMin + 30, Yard.yMax - 30) - blower.y) * f;
                }
            }
            var nozzle = blower + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * 68;
            float drag = Mathf.Pow(0.23f, dt);
            foreach (var l in leaves)
            {
                if (l.collected)
                {
                    if (l.settleDelay > 0) { l.settleDelay -= dt; }
                    else
                    {
                        float ease = 1 - Mathf.Pow(0.015f, dt);
                        l.pos += (l.settle - l.pos) * ease; l.rot += 0.9f * dt;
                    }
                }
                else
                {
                    if (blowing && !done)
                    {
                        var dd = l.pos - nozzle; float dist = dd.magnitude;
                        if (dist > 1 && dist < BlowRange)
                        {
                            var dir = dd / dist;
                            float align = Vector2.Dot(dir, new Vector2(Mathf.Cos(angle), Mathf.Sin(angle))), minA = Mathf.Cos(ConeHalf);
                            if (align > minA)
                            {
                                float center = (align - minA) / (1 - minA), ds = 1 - dist / BlowRange;
                                float force = BlowForce * center * (0.22f + ds * ds);
                                var push = EdgeSafe(l, dir);
                                l.vel += push * force * dt;
                                l.rotVel += (leaves.IndexOf(l) % 2 == 1 ? 1 : -1) * force * 0.018f * dt;
                            }
                        }
                    }
                    l.pos += l.vel * dt; l.rot += l.rotVel * dt;
                    l.vel *= drag; l.rotVel *= Mathf.Pow(0.1f, dt);
                    float m = l.size + 3;
                    if (l.pos.x < Yard.xMin + m) { l.pos.x = Yard.xMin + m + 1; l.vel.x = Mathf.Abs(l.vel.x) * 0.58f + 12; l.vel.y *= 0.94f; }
                    if (l.pos.x > Yard.xMax - m) { l.pos.x = Yard.xMax - m - 1; l.vel.x = -Mathf.Abs(l.vel.x) * 0.58f - 12; l.vel.y *= 0.94f; }
                    if (l.pos.y < Yard.yMin + m) { l.pos.y = Yard.yMin + m + 1; l.vel.y = Mathf.Abs(l.vel.y) * 0.58f + 12; l.vel.x *= 0.94f; }
                    if (l.pos.y > Yard.yMax - m) { l.pos.y = Yard.yMax - m - 1; l.vel.y = -Mathf.Abs(l.vel.y) * 0.58f - 12; l.vel.x *= 0.94f; }
                    if (InZone(l)) Collect(l);
                }
                Move(l.rt, l.pos.x, l.pos.y); Turn(l.rt, l.rot * Mathf.Rad2Deg);
            }
            // a leaf or two left far from the pile: the tarp pulses and the stray leaves glow
            bool stalled = !done && collected >= LeafCount * 0.65f && now - lastCollected > 3.5f;
            bool glow = stalled && Mathf.Sin(now * 9) > -0.15f;
            foreach (var l in leaves) l.img.color = !l.collected && glow ? new Color(1, 1, 0.65f) : Color.white;
            zoneRt.localScale = Vector3.one * (stalled ? 1 + Mathf.Sin(now * 7) * 0.055f : 1);
            zoneRing.color = stalled ? SidUI.Hex("#fff0a2") : new Color(1, 0.92f, 0.66f, 0.92f);

            air.gameObject.SetActive(blowing && !done);
            if (blowing && !done)
            {
                air.anchoredPosition = new Vector2(nozzle.x, -nozzle.y);
                air.localRotation = Quaternion.Euler(0, 0, -angle * Mathf.Rad2Deg);
                for (int i = 0; i < air.childCount; i++)
                {
                    float ph = Mathf.Repeat(now * 240 + i * 47, 120);
                    var g = (RectTransform)air.GetChild(i);
                    g.anchoredPosition = new Vector2(10 + ph + 26, -((i - 2) * 11 * (ph / 120)));
                    g.GetComponent<Image>().color = new Color(0.88f, 0.97f, 0.84f, 0.62f * (1 - ph / 120));
                }
                if (now - lastParticle > 0.055f)
                {
                    lastParticle = now;
                    float dir = angle + Rand(-0.38f, 0.38f), sp = Rand(90, 175);
                    var s = Pic(Scene, ChoreArt.Disc(), nozzle.x, nozzle.y, 4.4f, 4.4f, 0, new Color(0.85f, 0.78f, 0.5f, 0.65f), false, "Dust");
                    var fx = ArcFx.Life(s, Rand(0.28f, 0.55f), 0.25f); fx.drift = new Vector2(Mathf.Cos(dir) * sp, -Mathf.Sin(dir) * sp);
                }
            }
            PlaceBlower(now);
            blowerRt.SetAsLastSibling();
        }

        public override string AutoPlay()
        {
            foreach (var l in leaves.ToList()) if (!l.collected) { l.pos = zone; Collect(l); }
            return "blew " + LeafCount + " leaves onto the tarp";
        }
    }
}
