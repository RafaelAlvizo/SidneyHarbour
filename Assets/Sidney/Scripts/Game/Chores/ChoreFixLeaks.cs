using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace SidneyHarbor.Game
{
    /// <summary>Fix Leaks (web FixLeaksGame): the pipes under the kitchen sink drip at one, two or three joints.  The
    /// wrench rides the mouse: click a dripping joint to fit it on, then hold and drag round the joint clockwise to tighten
    /// it; the drips slow as it tightens and stop when it's sealed (turning back just resists).  Done when every leak is
    /// fixed.  Pipes, fittings and wrench are the web chore's own art; logical space 400 x 300.</summary>
    public sealed class ChoreFixLeaks : ChoreGame
    {
        const float F = 27;                     // fitting size in scene units (60 px on a ~880 px web scene)
        const float FloorY = 262, DeadZone = 0.35f, MaxStep = 50, GuideUntil = 0.15f;
        static readonly float[] StageGap = { 1, 1.9f, 3.2f, 5.5f };
        static readonly float[] StageWet = { 1, 0.75f, 0.5f, 0.3f };

        sealed class Layout { public string id; public Vector2[] path; public (int index, string kind)[] joints; }
        static readonly Layout[] Layouts =
        {
            new Layout { id = "wall-run", path = new[] { V(200, 36), V(200, 84), V(200, 144), V(268, 144), V(336, 144), V(336, 194), V(336, 244), V(256, 244) },
                joints = new[] { (1, "sinkJoint"), (2, "elbow"), (3, "straight"), (4, "elbow"), (5, "straight"), (6, "elbow") } },
            new Layout { id = "floor-run", path = new[] { V(200, 36), V(200, 84), V(200, 144), V(200, 204), V(272, 204), V(344, 204), V(344, FloorY) },
                joints = new[] { (1, "sinkJoint"), (2, "straight"), (3, "elbow"), (4, "straight"), (5, "elbow") } },
            new Layout { id = "step-run", path = new[] { V(200, 36), V(200, 86), V(200, 140), V(256, 140), V(312, 140), V(312, 196), V(368, 196), V(368, FloorY) },
                joints = new[] { (1, "sinkJoint"), (2, "elbow"), (3, "straight"), (4, "elbow"), (5, "elbow"), (6, "elbow") } },
        };
        static Vector2 V(float x, float y) => new Vector2(x, y);

        sealed class Fitting { public string type; public Vector2 pos; public bool leak, fixedOk; public float attachAngle, required, dripMs, nextDrip, nutTurn; public Image ring, wet; public RectTransform turn; public float wrong; }
        readonly List<Fitting> fittings = new List<Fitting>();
        Fitting target;
        string phase = "find";               // find | repair | fixed | done
        float turns, baseAngle, restAngle, lastAngle, resistT, snapT;
        Vector2 restPoint;
        RectTransform wrench, guide, ringRt; Image progress;
        bool turning;

        public override void Build()
        {
            var lay = Layouts[Random.Range(0, Layouts.Length)];
            bool mirrored = Random.value < 0.5f;
            Vector2 Place(Vector2 p) => new Vector2(mirrored ? 400 - p.x : p.x, p.y);
            View(400, 300, ChoreArt.Get("Leaks/pipes-" + lay.id + "-" + (mirrored ? "m" : "n")));
            var path = lay.path.Select(Place).ToArray();
            foreach (var (index, kind) in lay.joints)
                fittings.Add(new Fitting { type = kind == "straight" ? (Random.value < 0.45f ? "valve" : "coupling") : kind, pos = path[index] });
            float r = Random.value; int count = r < 0.22f ? 3 : r < 0.6f ? 2 : 1;
            var range = count == 1 ? (400f, 640f) : count == 2 ? (300f, 440f) : (240f, 340f);
            var open = Place(V(100, 130));
            foreach (int i in PickLeaks(fittings.Count, count))
            {
                var f = fittings[i];
                float toward = Mathf.Atan2(open.y - f.pos.y, open.x - f.pos.x) * Mathf.Rad2Deg;
                f.leak = true; f.attachAngle = Mathf.Round((toward + Rand(-40, 40)) / 60) * 60;
                f.required = Mathf.Round(Rand(range.Item1, range.Item2)); f.dripMs = Mathf.Round(Rand(360, 720));
                f.nextDrip = Rand(0.06f, 0.36f);
            }
            restPoint = Place(V(68, 280));
            float tilt = Rand(-20, 20); restAngle = mirrored ? 180 + tilt : tilt;

            foreach (var f in fittings)
            {
                f.ring = Pic(Scene, ChoreArt.Get("Leaks/ring-" + f.type), f.pos.x, f.pos.y, F * 1.333f, F * 1.333f, 0, null, false, "Ring " + f.type);
                if (f.leak) { f.wet = Pic(Scene, ChoreArt.Get("Leaks/ring-" + f.type + "-wet"), f.pos.x, f.pos.y, F * 1.533f, F * 1.533f, 0, null, false, "Wet"); f.ring.enabled = false; }
                f.turn = Pic(Scene, ChoreArt.Get("Leaks/turn-" + f.type), f.pos.x, f.pos.y, F * 1.2f, F * 1.2f, 0, null, false, "Nut").rectTransform;
            }
            ringRt = ArcUI.Box(Scene, "Progress", 0, 0, F * 1.75f, F * 1.75f);
            ArcUI.Img(ringRt, ChoreArt.Ring(0.14f), new Color(0.24f, 0.2f, 0.16f, 0.14f), 0, 0, F * 1.75f, F * 1.75f, false);
            progress = ArcUI.Img(ringRt, ChoreArt.Ring(0.14f), SidUI.Hex("#6bbf7a"), 0, 0, F * 1.75f, F * 1.75f, false);
            progress.type = Image.Type.Filled; progress.fillMethod = Image.FillMethod.Radial360; progress.fillOrigin = (int)Image.Origin360.Top; progress.fillClockwise = true;
            ringRt.gameObject.SetActive(false);
            guide = Pic(Scene, ChoreArt.Get("Leaks/guide"), 0, 0, F * 2.83f, F * 2.83f, 0, null, false, "Turn guide").rectTransform;
            guide.gameObject.SetActive(false);
            wrench = ArcUI.Box(Scene, "Wrench", 0, 0, F * 2.067f, F * 0.967f);
            wrench.pivot = new Vector2(0.234f, 0.5f);
            ArcUI.Img(wrench, ChoreArt.Get("Leaks/wrench"), Color.white, 0, 0, F * 2.067f, F * 0.967f, false).name = "Art";
            PlaceWrench(restPoint, restAngle);
            Meter(0);
            UpdateHint();
        }

        static List<int> PickLeaks(int total, int count)
        {
            var order = Enumerable.Range(0, total).ToList(); Shuffle(order);
            var chosen = new List<int>();
            foreach (var i in order) if (chosen.Count < count && chosen.All(c => Mathf.Abs(c - i) > 1)) chosen.Add(i);
            foreach (var i in order) if (chosen.Count < count && !chosen.Contains(i)) chosen.Add(i);
            return chosen;
        }

        static int LeakStage(float ratio) => ratio >= 1 ? 4 : ratio >= 0.75f ? 3 : ratio >= 0.5f ? 2 : ratio >= 0.25f ? 1 : 0;
        float Ratio => target != null && target.required > 0 ? turns / target.required : 0;

        void PlaceWrench(Vector2 p, float angle)
        {
            wrench.anchoredPosition = new Vector2(p.x, -p.y);
            wrench.localRotation = Quaternion.Euler(0, 0, -angle);
            wrench.SetAsLastSibling();
        }

        static float Norm(float d) => ((d % 360) + 360) % 360;
        static float Delta(float from, float to) { float d = Norm(to - from); return d > 180 ? d - 360 : d; }
        static float AngleAt(Vector2 c, Vector2 p) => Norm(Mathf.Atan2(p.y - c.y, p.x - c.x) * Mathf.Rad2Deg);

        protected override void OnDown(Vector2 p)
        {
            if (phase == "find")
            {
                var f = fittings.Where(x => Vector2.Distance(p, x.pos) <= F * 0.7f).OrderBy(x => Vector2.Distance(p, x.pos)).FirstOrDefault();
                if (f == null) return;
                if (f.leak && !f.fixedOk) Attach(f);
                else { f.wrong = 0.36f; Sfx("ui_error", 0.35f); }
                return;
            }
            if (phase == "repair") { turning = true; lastAngle = AngleAt(target.pos, p); }
        }

        void Attach(Fitting f)
        {
            target = f; turns = 0;
            baseAngle = restAngle + Delta(restAngle, f.attachAngle);
            phase = "repair"; snapT = 0.26f;
            Sfx("tick", 0.8f);
            ringRt.gameObject.SetActive(true);
            ringRt.CC(f.pos.x, f.pos.y, F * 1.75f, F * 1.75f);
            ringRt.SetSiblingIndex(f.ring.transform.GetSiblingIndex());
            UpdateHint();
        }

        protected override void OnHold(Vector2 p, Vector2 delta, float dt)
        {
            if (phase != "repair" || !turning) return;
            float a = AngleAt(target.pos, p), d = Delta(lastAngle, a);
            lastAngle = a;
            if (Vector2.Distance(p, target.pos) < F * DeadZone) return;
            if (d > 0) Tighten(Mathf.Min(d, MaxStep));
            else if (d < -2) { if (resistT <= 0) Sfx("bonk", 0.25f); resistT = 0.45f; UpdateHint(); }
        }

        protected override void OnUp(Vector2 p) { turning = false; }

        void Tighten(float deg)
        {
            if (phase != "repair" || target == null || deg <= 0) return;
            float prev = turns;
            turns = Mathf.Min(target.required, prev + deg);
            if (resistT > 0) { resistT = 0; UpdateHint(); }
            if (Mathf.Floor(turns / 90) > Mathf.Floor(prev / 90)) Sfx("tick", 0.5f);
            if (turns >= target.required) Seal();
            Meter((fittings.Count(f => f.fixedOk) + Ratio) / fittings.Count(f => f.leak));
        }

        void Seal()
        {
            var f = target;
            f.fixedOk = true; f.nutTurn = turns;
            if (f.wet) f.wet.enabled = false; f.ring.enabled = true;
            Drip(f, true);
            Sfx("success", 0.55f);
            Sparkles(f.pos.x, f.pos.y, F * 0.9f, 6, 7);
            turning = false;
            int remaining = fittings.Count(x => x.leak && !x.fixedOk);
            if (remaining == 0) { phase = "done"; Meter(1); Step("OK"); UpdateHint(); Later(0.9f, Complete); return; }
            phase = "fixed"; UpdateHint();
            Later(0.75f, () =>
            {
                if (phase != "fixed") return;
                restAngle = baseAngle + turns;
                turns = 0; target = null; phase = "find";
                ringRt.gameObject.SetActive(false);
                UpdateHint();
            });
        }

        void Drip(Fitting f, bool final)
        {
            var d = Pic(Scene, ChoreArt.Blob(0.55f), f.pos.x + Rand(-2, 2), f.pos.y + F * 0.36f, F * 0.16f, F * 0.22f, 0, new Color(0.36f, 0.71f, 0.91f, final ? 0.6f : 0.9f), false, "Drop");
            var fx = ArcFx.Life(d, 0.7f, 0.15f); fx.gravity = 260; fx.drift = new Vector2(0, -10);
            if (!final && Random.value < 0.35f) Sfx("water", 0.08f);
        }

        void UpdateHint()
        {
            int total = fittings.Count(f => f.leak), fixedN = fittings.Count(f => f.fixedOk), remaining = total - fixedN;
            string h;
            if (phase == "find")
            {
                if (total == 1) h = "Spot the dripping joint and click it with the wrench.";
                else if (fixedN == 0) h = "There are " + total + " leaks! Click a dripping joint with the wrench.";
                else h = (remaining == 1 ? "One more leak." : remaining + " more leaks.") + " Click the next drip with the wrench.";
            }
            else if (phase == "repair") h = resistT > 0 ? "Other way! Turn it clockwise." : "Hold and drag around the joint, clockwise.";
            else if (phase == "fixed") h = "Sealed! On to the next leak...";
            else h = total == 1 ? "Leak fixed!" : "All leaks fixed!";
            Hint(h);
            if (phase != "done") Step(phase == "find" ? "1" : "2");
            Badge(fixedN + "/" + total + " fixed");
        }

        protected override void Tick(float dt)
        {
            float now = Time.unscaledTime;
            if (resistT > 0) { resistT -= dt; if (resistT <= 0) UpdateHint(); }
            snapT -= dt;
            foreach (var f in fittings)
            {
                f.wrong -= dt;
                var basePos = new Vector2(f.pos.x + (f.wrong > 0 ? Mathf.Sin(now * 70) * 1.5f : 0), -f.pos.y);
                f.ring.rectTransform.anchoredPosition = basePos;
                if (f.wet) f.wet.rectTransform.anchoredPosition = basePos;
                f.turn.anchoredPosition = basePos;
                float nut = f.fixedOk ? f.nutTurn : f == target && phase == "repair" ? turns : 0;
                f.turn.localRotation = Quaternion.Euler(0, 0, -nut);
                if (f.leak && !f.fixedOk)
                {
                    int st = f == target ? LeakStage(Ratio) : 0;
                    if (f.wet) f.wet.color = new Color(1, 1, 1, Mathf.Lerp(0.35f, 1, StageWet[Mathf.Min(st, 3)]));
                    f.nextDrip -= dt;
                    if (f.nextDrip <= 0) { Drip(f, false); f.nextDrip = f.dripMs / 1000f * StageGap[Mathf.Min(st, 3)] * Rand(0.8f, 1.2f); }
                }
            }
            // the wrench: on the joint while repairing, riding the mouse while looking for the next drip
            if (phase == "repair" || phase == "fixed" || phase == "done")
            {
                float snap = snapT > 0 ? snapT / 0.26f : 0;
                PlaceWrench(target != null ? target.pos : restPoint, baseAngle + turns + (resistT > 0 ? Mathf.Sin(now * 50) * 3 : 0) + snap * 8);
                progress.fillAmount = Ratio;
                progress.color = phase == "repair" ? SidUI.Hex("#6bbf7a") : SidUI.Hex("#ffc94d");
            }
            else PlaceWrench(MouseInside ? Mouse : restPoint, restAngle);
            bool showGuide = phase == "repair" && target != null && ((fittings.Count(f => f.fixedOk) == 0 && Ratio < GuideUntil) || resistT > 0);
            guide.gameObject.SetActive(showGuide);
            if (showGuide) { guide.anchoredPosition = new Vector2(target.pos.x, -target.pos.y); guide.localRotation = Quaternion.Euler(0, 0, -now * 40); guide.GetComponent<Image>().color = resistT > 0 ? new Color(1, 0.6f, 0.55f) : Color.white; }
        }

        public override string AutoPlay()
        {
            foreach (var f in fittings.Where(x => x.leak && !x.fixedOk).ToList()) { phase = "find"; Attach(f); Tighten(f.required); }
            return "tightened " + fittings.Count(f => f.leak) + " leaking joint(s)";
        }
    }
}
