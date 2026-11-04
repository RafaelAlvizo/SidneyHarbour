using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace SidneyHarbor.Game
{
    /// <summary>Find the Differences (StitchingGame "four" pack): two paintings of the same room side by side; click
    /// every change in either one.  Three rooms, five to seven differences each, a hint that points one out.</summary>
    public sealed class ArcFindDifferences : ArcGame
    {
        struct Spot { public float x, y, w, h; public Spot(float x, float y, float w, float h) { this.x = x; this.y = y; this.w = w; this.h = h; } public bool Has(Vector2 p) => p.x >= x && p.x <= x + w && p.y >= y && p.y <= y + h; }
        sealed class Diff { public string id, label; public Spot[] spots; }
        sealed class Level { public string title, difficulty, original, changed; public Diff[] diffs; }

        static Diff D(string id, string label, params Spot[] s) => new Diff { id = id, label = label, spots = s };
        static Spot S(float x, float y, float w, float h) => new Spot(x, y, w, h);

        static readonly Level[] Levels =
        {
            new Level { title = "The Cozy Stitching Room", difficulty = "Gentle start", original = "fd1_original", changed = "fd1_changed", diffs = new[] {
                D("spool", "Thread spool colour", S(72, 15, 16, 22)), D("frame", "Framed embroidery design", S(12, 16, 11, 20)), D("cushion", "Cushion pattern", S(13, 47, 19, 21)),
                D("plant", "Right-side plants", S(75, 0, 18, 21), S(88, 27, 12, 25)), D("lamp", "Lampshade design", S(68, 30, 13, 20)) } },
            new Level { title = "The Needlework Shop", difficulty = "More to notice", original = "fd2_original", changed = "fd2_changed", diffs = new[] {
                D("basket", "Basket colour", S(34, 69, 13, 13)), D("sampler", "Framed sampler", S(17, 12, 12, 16)), D("spools", "Thread arrangement", S(42, 24, 12, 16)),
                D("vase", "Flowers in vase", S(42, 45, 12, 17)), D("scissors", "Scissors orientation", S(70, 19, 9, 17)), D("bird", "Shelf decoration", S(52, 10, 10, 14)) } },
            new Level { title = "The Cozy Mystery Study", difficulty = "Most challenging", original = "fd3_original", changed = "fd3_changed", diffs = new[] {
                D("clock", "Clock hands", S(47, 3, 10, 12)), D("book", "Missing book", S(56, 69, 13, 10)), D("cup", "Tea cup colour", S(88, 65, 9, 12)),
                D("picture", "Picture design", S(40, 28, 10, 13)), D("cushion", "Cushion stitching", S(64, 48, 15, 13)), D("plant", "Plant flower", S(89, 57, 9, 12)),
                D("basket", "Basket contents", S(57, 80, 13, 12)) } },
        };

        int level;
        readonly HashSet<string> found = new HashSet<string>();
        RectTransform[] pics = new RectTransform[2];
        RectTransform[] markers = new RectTransform[2];
        Text countT, sceneT, titleT; Image bar; Button hintB;
        string hinted; float hintLeft;
        ArcToast toast;

        const float PicW = 820, PicH = 615;

        public override void Build() { level = 0; Screen(); }

        void Screen()
        {
            ClearStage();
            found.Clear(); hinted = null;
            var lv = Levels[level];
            Backdrop();
            var hud = ArcUI.Hud(Stage);
            sceneT = ArcUI.Badge(hud, "magnifier", "Scene " + (level + 1) + " of " + Levels.Length, 16, 14, 260);
            titleT = ArcUI.Txt(hud, lv.title, 34, ArcUI.Heading, ArcUI.Ink, TextAnchor.MiddleLeft, 300, 4, 620, 50);
            ArcUI.Txt(hud, lv.difficulty.ToUpperInvariant(), 18, ArcUI.Heavy, ArcUI.InkSoft, TextAnchor.MiddleLeft, 302, 46, 400, 28);
            countT = ArcUI.Txt(hud, "", 26, ArcUI.Heavy, ArcUI.Ink, TextAnchor.MiddleRight, 930, 0, 330, 84);
            bar = ArcUI.Bar(hud, 1280, 31, 220, 22, ArcUI.Good);
            hintB = ArcUI.Btn(hud, "Give me a hint", Hint, ArcUI.Look.Hint, ArcGame.W - 40 - 300, 8, 284, 66, 23, null, "sparkles");

            for (int k = 0; k < 2; k++)
            {
                float x = 40 + k * (PicW + 40 + 40);
                var card = ArcUI.CardPanel(Stage, x, 112, PicW + 40, PicH + 100);
                var num = ArcUI.Panel(card.transform, k == 0 ? ArcUI.Teal : ArcUI.Neon, 24, 22, 44, 44, SidUI.Pill, "Number");
                ArcUI.Txt(num.transform, (k + 1).ToString(), 26, ArcUI.Display, Color.white, TextAnchor.MiddleCenter, 0, 0, 44, 44);
                ArcUI.Txt(card.transform, k == 0 ? "Original" : "Changed", 30, ArcUI.Heading, ArcUI.Ink, TextAnchor.MiddleLeft, 80, 18, 400, 52);
                var frame = ArcUI.Panel(card.transform, SidUI.Hex("#B9875A"), 14, 74, PicW + 12, PicH + 12, SidUI.Round, "Frame");
                var pic = ArcUI.Img(frame.transform, SidArcadeArt.Scene(k == 0 ? lv.original : lv.changed), Color.white, 6, 6, PicW, PicH, false);
                pic.name = k == 0 ? "Original" : "Changed";
                pics[k] = pic.rectTransform;
                markers[k] = ArcUI.Box(pic.rectTransform, "Markers", 0, 0, PicW, PicH);
                int side = k;
                ArcPointer.On(pic).click = uv => Click(side, uv);
            }
            ArcUI.Txt(Stage, "Click a difference in either picture.", 24, ArcUI.Bold, ArcUI.InkSoft, TextAnchor.MiddleCenter, 0, 840, ArcGame.W, 44, "Tip");
            toast = new ArcToast(Stage, 846);
            Refresh();
        }

        void Refresh()
        {
            var lv = Levels[level];
            countT.text = "Differences found " + found.Count + " / " + lv.diffs.Length;
            ArcUI.SetBar(bar, found.Count / (float)lv.diffs.Length);
            ArcUI.Enable(hintB, found.Count < lv.diffs.Length);
            for (int k = 0; k < 2; k++)
            {
                SidUI.Clear(markers[k]);
                foreach (var d in lv.diffs)
                {
                    bool isFound = found.Contains(d.id), isHint = hinted == d.id;
                    if (!isFound && !isHint) continue;
                    foreach (var s in d.spots)
                    {
                        float x = s.x / 100 * PicW, y = s.y / 100 * PicH, w = s.w / 100 * PicW, h = s.h / 100 * PicH;
                        var ring = ArcUI.Img(markers[k], SidArcadeArt.Outline(30, 6), isFound ? ArcUI.Good : ArcUI.Gold, x - 6, y - 6, w + 12, h + 12, false);
                        ring.type = Image.Type.Sliced;
                        var o = ring.gameObject.AddComponent<Shadow>(); o.effectColor = new Color(0, 0, 0, 0.5f); o.effectDistance = new Vector2(0, -2);
                        var tick = ArcUI.Panel(markers[k], isFound ? ArcUI.Good : ArcUI.Gold, x + w - 14, y - 16, 34, 34, SidUI.Pill, "Mark");
                        ArcUI.Icon(tick.transform, isFound ? "check" : "sparkle", Color.white, 17, 17, 22);
                        if (isHint && !isFound) { ArcFx.Pulse(ring, 0.06f, 9); }
                    }
                }
            }
        }

        void Click(int side, Vector2 uv)
        {
            var lv = Levels[level];
            if (found.Count == lv.diffs.Length) return;
            var p = uv * 100;
            var hit = lv.diffs.FirstOrDefault(d => d.spots.Any(s => s.Has(p)));
            if (hit != null) { Find(hit.id); return; }
            // a miss: a little × where you clicked, on that picture only
            var x = ArcUI.Icon(markers[side], "cross", ArcUI.Bad, uv.x * PicW, uv.y * PicH, 44);
            var sh = x.gameObject.AddComponent<Outline>(); sh.effectColor = Color.white; sh.effectDistance = new Vector2(2, -2);
            ArcFx.Pop(x, 0.15f); ArcFx.Life(x, 0.7f, 0.3f);
            Sfx("ui_error", 0.35f);
        }

        void Find(string id)
        {
            var lv = Levels[level];
            if (found.Contains(id)) return;
            found.Add(id);
            if (hinted == id) hinted = null;
            Progress();
            Sfx("ui_chime", 0.7f);
            toast.Good(lv.diffs.First(d => d.id == id).label + "!");
            Refresh();
            if (found.Count == lv.diffs.Length) Later(0.6f, Finished);
        }

        void Finished()
        {
            bool final = level == Levels.Length - 1;
            if (final) Complete();
            ArcUI.Confetti(Stage);
            var lv = Levels[level];
            if (final)
            {
                ArcUI.Result(Stage, "All scenes complete", "You found them all!", -1, "trophy", "You completed all three scenes.", null, out var r,
                    ("Play again", () => { level = 0; Screen(); }, ArcUI.Look.Sage, "restart"), ("All games", BackToMenu, ArcUI.Look.Cream, "left"));
                Push(r, false);
            }
            else
            {
                ArcUI.Result(Stage, "Scene complete", "Level complete!", -1, "sparkles", "You found all " + lv.diffs.Length + " differences.", null, out var r2,
                    ("Next level", () => { level++; Screen(); }, ArcUI.Look.Sage, "right"));
                Push(r2, false);
            }
        }

        void Hint()
        {
            var lv = Levels[level];
            var left = lv.diffs.Where(d => !found.Contains(d.id)).ToList();
            if (left.Count == 0) return;
            hinted = left[Random.Range(0, left.Count)].id; hintLeft = 1.8f;
            Sfx("chime_soft", 0.6f);
            Refresh();
        }

        public override void Tick(float dt)
        {
            if (hinted != null && (hintLeft -= dt) <= 0) { hinted = null; Refresh(); }
        }

        public override string AutoPlay()
        {
            var lv = Levels[level];
            foreach (var d in lv.diffs) Find(d.id);
            return "found all " + lv.diffs.Length + " differences in " + lv.title;
        }
    }
}
