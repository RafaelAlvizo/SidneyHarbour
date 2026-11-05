using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace SidneyHarbor.Game
{
    /// <summary>Take Out the Trash (web TakeOutTrashGame): two to five garbage bags lie on the mat; drag each one to the
    /// bin of its own colour (black = inorganic, blue = organic).  The right bin opens and swallows the bag; anywhere
    /// else it slides back.  Done when the mat is empty.  Logical space 900 x 520.</summary>
    public sealed class ChoreTrash : ChoreGame
    {
        const float VWt = 900, VHt = 520;
        static readonly float[] BinX = { 585, 795 };          // black, blue
        static readonly string[] ColorName = { "black", "blue" };

        sealed class Bag
        {
            public int id, color;
            public Vector2 home, pos;
            public float rot, scale;
            public RectTransform rt;
            public string status = "waiting";              // waiting | dragging | returning | disposing
            public float t;                                // animation clock
            public Vector2 from;
        }

        readonly List<Bag> bags = new List<Bag>();
        int total;
        Bag drag; Vector2 dragOffset;
        RectTransform[] bins = new RectTransform[2];
        Image[] binImg = new Image[2];
        Text[] binTag = new Text[2];
        int accepting = -1;
        bool done;

        public override void Build()
        {
            View(VWt, VHt, ChoreArt.Get("Trash/background"));
            // the mat the bags wait on, and the colour guide
            var mat = ArcUI.Panel(Scene, new Color(0.45f, 0.36f, 0.27f, 0.55f), 63, 520 - 13 - 78, 360, 78, SidUI.RoundLg, "Mat");
            ArcUI.Txt(mat.transform, "BAGS TO SORT", 15, ArcUI.Heavy, new Color(1, 0.96f, 0.86f, 0.85f), TextAnchor.LowerCenter, 0, 0, 360, 72);
            var guide = ArcUI.Panel(Scene, new Color(1, 0.99f, 0.95f, 0.88f), 450 - 170, 72, 340, 40, SidUI.Pill, "Guide");
            ArcUI.Txt(guide.transform, "BLACK", 15, ArcUI.Heavy, SidUI.Hex("#35383b"), TextAnchor.MiddleLeft, 18, 0, 90, 40);
            ArcUI.Txt(guide.transform, "MATCH COLORS", 13, ArcUI.Heavy, SidUI.Hex("#85847d"), TextAnchor.MiddleCenter, 0, 0, 340, 40);
            ArcUI.Txt(guide.transform, "BLUE", 15, ArcUI.Heavy, SidUI.Hex("#1478bc"), TextAnchor.MiddleRight, 232, 0, 90, 40);

            for (int c = 0; c < 2; c++)
            {
                float top = c == 0 ? 237 : 239, h = 274;
                var b = ArcUI.Box(Scene, "Bin " + ColorName[c], BinX[c] - 100, top, 200, h);
                b.pivot = new Vector2(0.5f, 0); b.anchoredPosition = new Vector2(BinX[c], -(top + h));
                bins[c] = b;
                binImg[c] = ArcUI.Img(b, ChoreArt.Get("Trash/bin-" + ColorName[c]), Color.white, 0, 0, 200, h, true);
                var tag = ArcUI.Panel(b, new Color(1, 1, 1, 0.92f), 30, -40, 140, 32, SidUI.Pill, "Tag");
                binTag[c] = ArcUI.Txt(tag.transform, "Drop here", 14, ArcUI.Heavy, ArcUI.Ink, TextAnchor.MiddleCenter, 0, 0, 140, 32);
                tag.gameObject.SetActive(false);
            }
            CreateRound();
            total = bags.Count;
            Step(total.ToString());
            Hint("Match each bag to the bin with the same color.");
            Meter(0);
        }

        void CreateRound()
        {
            int count = 2 + Random.Range(0, 4);
            var layouts = new Dictionary<int, Vector2[]>
            {
                { 2, new[] { new Vector2(210, 408), new Vector2(345, 418) } },
                { 3, new[] { new Vector2(172, 410), new Vector2(286, 399), new Vector2(382, 421) } },
                { 4, new[] { new Vector2(154, 413), new Vector2(252, 400), new Vector2(351, 420), new Vector2(269, 432) } },
                { 5, new[] { new Vector2(142, 414), new Vector2(224, 400), new Vector2(316, 420), new Vector2(395, 406), new Vector2(272, 434) } },
            };
            var colors = new List<int> { 0, 1 };
            for (int i = 2; i < count; i++) colors.Add(Random.value < 0.5f ? 0 : 1);
            Shuffle(colors);
            for (int i = 0; i < count; i++)
            {
                var b = layouts[count][i];
                var home = new Vector2(b.x + (Random.value - 0.5f) * 20, b.y + (Random.value - 0.5f) * 10);
                var bag = new Bag { id = i, color = colors[i], home = home, pos = home, rot = (Random.value - 0.5f) * 18, scale = 0.93f + Random.value * 0.12f };
                var img = Pic(Scene, ChoreArt.Get("Trash/bag-" + ColorName[bag.color]), home.x, home.y, 130, 166, bag.rot, null, true, "Bag " + i);
                bag.rt = img.rectTransform; bag.rt.localScale = Vector3.one * bag.scale;
                bags.Add(bag);
            }
        }

        static int BinAt(Vector2 p)
        {
            if (p.y < 150 || p.y > 430) return -1;
            for (int c = 0; c < 2; c++) if (Mathf.Abs(p.x - BinX[c]) <= 78) return c;
            return -1;
        }

        protected override void OnDown(Vector2 p)
        {
            if (drag != null || accepting >= 0 || done) return;
            // topmost bag under the pointer (last drawn first)
            for (int i = bags.Count - 1; i >= 0; i--)
            {
                var b = bags[i];
                if (b.status != "waiting") continue;
                var d = p - b.pos;
                if (Mathf.Abs(d.x) < 56 * b.scale && Mathf.Abs(d.y) < 74 * b.scale)
                {
                    drag = b; dragOffset = d; b.status = "dragging";
                    b.rt.SetAsLastSibling(); b.rt.localScale = Vector3.one * b.scale * 1.06f;
                    Sfx("pickup", 0.5f);
                    Hint((b.color == 0 ? "Black" : "Blue") + " bag: take it to the " + ColorName[b.color] + " bin.");
                    return;
                }
            }
        }

        protected override void OnHold(Vector2 p, Vector2 delta, float dt)
        {
            if (drag == null) return;
            drag.pos = new Vector2(Mathf.Clamp(p.x - dragOffset.x, 58, 850), Mathf.Clamp(p.y - dragOffset.y, 82, 438));
            Move(drag.rt, drag.pos.x, drag.pos.y);
            int over = BinAt(drag.pos);
            for (int c = 0; c < 2; c++) ShowBin(c, over == c ? (c == drag.color ? 1 : 2) : 0);
        }

        protected override void OnUp(Vector2 p)
        {
            if (drag == null) return;
            var b = drag; drag = null;
            for (int c = 0; c < 2; c++) ShowBin(c, 0);
            int target = BinAt(b.pos);
            b.rt.localScale = Vector3.one * b.scale;
            if (target == b.color) Dispose(b);
            else
            {
                b.status = "returning"; b.t = 0; b.from = b.pos;
                Hint(target >= 0 ? "That is the " + ColorName[target] + " bin. Match the bag color." : "Drop the bag into its matching colored bin.");
                if (target >= 0) { Sfx("ui_error", 0.5f); ArcFx.Shake(bins[target], 0.3f); }
            }
        }

        /// <summary>0 = closed, 1 = open for this bag, 2 = wrong bin.</summary>
        void ShowBin(int c, int state)
        {
            binTag[c].transform.parent.gameObject.SetActive(state != 0 || accepting == c);
            binTag[c].text = state == 2 ? "Try the other bin" : "Drop here";
            binTag[c].color = state == 2 ? ArcUI.Bad : ArcUI.Ink;
            bins[c].localScale = Vector3.one * (state == 1 || accepting == c ? 1.05f : 1);
            binImg[c].color = state == 2 ? new Color(1, 0.82f, 0.8f) : Color.white;
        }

        void Dispose(Bag b)
        {
            accepting = b.color;
            ShowBin(b.color, 1);
            b.status = "disposing"; b.t = 0; b.from = b.pos;
            Hint((b.color == 0 ? "Inorganic" : "Organic") + " waste sorted!");
            Sfx("place", 0.7f);
        }

        protected override void Tick(float dt)
        {
            for (int i = bags.Count - 1; i >= 0; i--)
            {
                var b = bags[i];
                if (b.status == "returning")
                {
                    b.t += dt / 0.42f;
                    float k = 1 - Mathf.Pow(1 - Mathf.Clamp01(b.t), 3);
                    b.pos = Vector2.Lerp(b.from, b.home, k); Move(b.rt, b.pos.x, b.pos.y);
                    if (b.t >= 1) b.status = "waiting";
                }
                else if (b.status == "disposing")
                {
                    b.t += dt / 0.62f;
                    float k = Mathf.Clamp01(b.t);
                    var target = new Vector2(BinX[b.color], 205 + k * 60);
                    b.pos = Vector2.Lerp(b.from, target, Mathf.Min(1, k * 1.6f)); Move(b.rt, b.pos.x, b.pos.y);
                    Turn(b.rt, Mathf.Lerp(b.rot, 0, k));
                    b.rt.localScale = Vector3.one * b.scale * Mathf.Lerp(1, 0.45f, k);
                    var img = b.rt.GetComponent<Image>(); img.color = new Color(1, 1, 1, 1 - Mathf.Clamp01((k - 0.55f) / 0.45f));
                    if (b.t >= 1)
                    {
                        Object.Destroy(b.rt.gameObject);
                        bags.RemoveAt(i);
                        int c = accepting; accepting = -1; ShowBin(c, 0);
                        int left = bags.Count;
                        Step(left.ToString());
                        Meter((total - left) / (float)total);
                        if (left == 0)
                        {
                            done = true;
                            Hint("Everything is sorted. Great work!");
                            var fin = ArcUI.Panel(Scene, new Color(1, 1, 1, 0.94f), 0, 0, 220, 64, SidUI.Pill, "All sorted");
                            fin.rectTransform.CC(450, 234, 220, 64);
                            ArcUI.Icon(fin.transform, "check", ArcUI.Good, 38, 32, 34);
                            ArcUI.Txt(fin.transform, "ALL SORTED", 20, ArcUI.Heavy, ArcUI.SageDark, TextAnchor.MiddleCenter, 30, 0, 190, 64);
                            ArcFx.Pop(fin, 0.4f);
                            Sparkles(450, 234, 120);
                            Later(0.65f, Complete);
                        }
                        else Hint(left + " bag" + (left == 1 ? "" : "s") + " left to sort.");
                    }
                }
            }
        }

        public override string AutoPlay()
        {
            foreach (var b in bags.ToList()) if (b.status == "waiting") { b.pos = new Vector2(BinX[b.color], 300); Dispose(b); b.t = 1; Tick(0.01f); }
            return "sorted " + total + " bags";
        }
    }
}
