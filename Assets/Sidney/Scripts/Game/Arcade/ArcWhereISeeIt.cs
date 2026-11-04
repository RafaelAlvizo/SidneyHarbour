using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace SidneyHarbor.Game
{
    /// <summary>Where I See It (StitchingGame "html" pack): sewing notions are tucked around the shop at random spots,
    /// sizes and tilts; find everything on the list.  Three levels, each with smaller notions.  Zoom in with + / − or
    /// the mouse wheel (drag to look around); Help makes one notion glow.</summary>
    public sealed class ArcWhereISeeIt : ArcGame
    {
        sealed class Obj { public string id, name, img; }
        sealed class Level { public string bg; public float min, max; public Obj[] objects; }
        static Obj O(string id, string name, string img) => new Obj { id = id, name = name, img = img };

        static readonly Level[] Levels =
        {
            new Level { bg = "shop_exterior", min = 38, max = 52, objects = new[] { O("needle", "Needle", "needle"), O("scissors", "Rustic Scissors", "scissors"), O("pinkbag", "Pink Embroidered Bag", "pink_bag"), O("floralhoop", "Floral Hoop", "floral_hoop"), O("bluethread", "Blue Thread Spool", "thread_blue") } },
            new Level { bg = "shop_interior", min = 30, max = 43, objects = new[] { O("creamthread", "Cream Thread Spool", "thread_cream"), O("purplethread", "Lavender Thread Spool", "thread_purple"), O("greenbag", "Green Embroidered Bag", "green_bag"), O("handbook", "Embroidery Handbook", "handbook"), O("oceanhoop", "Ocean Embroidery Hoop", "ocean_hoop"), O("yellowthread", "Yellow Thread Spool", "thread_yellow") } },
            new Level { bg = "shop_interior", min = 24, max = 36, objects = new[] { O("redthread", "Red Thread Spool", "thread_red"), O("tealthread", "Teal Thread Spool", "thread_teal"), O("sagethread", "Sage Thread Spool", "thread_sage"), O("rainbowthread", "Rainbow Thread Spool", "thread_rainbow"), O("rack", "Thread Organizer", "thread_rack"), O("patterns", "Botanical Pattern Book", "patterns"), O("hoopfabric", "Hoop with Fabric", "hoop_fabric") } },
        };
        static readonly float[][][] PositionSets =
        {
            new[] { new[] { 7f, 15 }, new[] { 22f, 23 }, new[] { 40f, 13 }, new[] { 58f, 20 }, new[] { 78f, 14 }, new[] { 89f, 28 }, new[] { 12f, 45 }, new[] { 29f, 38 }, new[] { 47f, 47 }, new[] { 67f, 39 }, new[] { 84f, 49 }, new[] { 8f, 71 }, new[] { 25f, 76 }, new[] { 43f, 67 }, new[] { 61f, 74 }, new[] { 79f, 68 }, new[] { 91f, 80 } },
            new[] { new[] { 10f, 18 }, new[] { 31f, 15 }, new[] { 53f, 18 }, new[] { 72f, 16 }, new[] { 88f, 22 }, new[] { 16f, 38 }, new[] { 37f, 43 }, new[] { 58f, 36 }, new[] { 79f, 42 }, new[] { 8f, 62 }, new[] { 27f, 65 }, new[] { 49f, 60 }, new[] { 69f, 66 }, new[] { 88f, 60 }, new[] { 18f, 82 }, new[] { 42f, 80 }, new[] { 64f, 83 }, new[] { 82f, 78 } },
            new[] { new[] { 8f, 12 }, new[] { 26f, 18 }, new[] { 45f, 11 }, new[] { 62f, 19 }, new[] { 83f, 13 }, new[] { 13f, 34 }, new[] { 34f, 31 }, new[] { 51f, 39 }, new[] { 72f, 33 }, new[] { 90f, 38 }, new[] { 7f, 56 }, new[] { 24f, 53 }, new[] { 44f, 59 }, new[] { 62f, 52 }, new[] { 80f, 58 }, new[] { 15f, 78 }, new[] { 35f, 73 }, new[] { 55f, 81 }, new[] { 74f, 74 }, new[] { 90f, 82 } },
        };

        const float ViewW = 1040, ViewH = 780, SizeScale = 1.3f;
        int level, misses;
        float zoom = 1;
        bool complete;
        readonly HashSet<string> found = new HashSet<string>();
        readonly Dictionary<string, RectTransform> placed = new Dictionary<string, RectTransform>();
        readonly Dictionary<string, float> sizes = new Dictionary<string, float>();
        RectTransform canvas, list; ScrollRect scroll; Text levelT, countT, zoomT; Button helpB;
        ArcToast toast;

        public override void Build() { level = 0; Screen(); }

        void Screen()
        {
            ClearStage();
            found.Clear(); placed.Clear(); sizes.Clear(); misses = 0; zoom = 1; complete = false;
            var lv = Levels[level];
            Backdrop();
            var hud = ArcUI.Hud(Stage);
            ArcUI.Txt(hud, "Where I See It", 36, ArcUI.Heading, ArcUI.Ink, TextAnchor.MiddleLeft, 26, 2, 500, 50);
            ArcUI.Txt(hud, "Find the hidden notions. Complete your collection.", 20, ArcUI.Bold, ArcUI.InkSoft, TextAnchor.MiddleLeft, 28, 46, 700, 30);
            levelT = ArcUI.Chip(hud, "magnifier", "Level " + (level + 1), ArcGame.W - 500, 14, 200, 56, null, true);
            countT = ArcUI.Chip(hud, "check", "", ArcGame.W - 280, 14, 220, 56, ArcUI.Good);

            // the scene, zoomable and draggable
            var frame = ArcUI.Panel(Stage, SidUI.Hex("#8B6342"), 30, 106, ViewW + 20, ViewH + 14, SidUI.Round, "Frame");
            var view = ArcUI.Box(frame.transform, "View", 10, 7, ViewW, ViewH);
            var vimg = view.gameObject.AddComponent<Image>(); vimg.color = new Color(0, 0, 0, 1);
            view.gameObject.AddComponent<RectMask2D>();
            canvas = SidUI.New("Scene", view);
            canvas.anchorMin = canvas.anchorMax = canvas.pivot = new Vector2(0.5f, 0.5f); canvas.sizeDelta = new Vector2(ViewW, ViewH);
            var bg = canvas.gameObject.AddComponent<Image>(); bg.sprite = SidArcadeArt.Scene(lv.bg); bg.raycastTarget = true;
            scroll = view.gameObject.AddComponent<ScrollRect>();
            scroll.content = canvas; scroll.viewport = view; scroll.movementType = ScrollRect.MovementType.Clamped; scroll.inertia = true; scroll.scrollSensitivity = 0;
            var bgBtn = canvas.gameObject.AddComponent<Button>(); bgBtn.transition = Selectable.Transition.None; bgBtn.onClick.AddListener(Miss);
            ArcPointer.On(view).scroll = d => SetZoom(zoom + Mathf.Sign(d) * 0.1f);

            // scatter the notions (fresh spots, sizes and tilts every time)
            var spots = PositionSets[level].OrderBy(_ => Random.value).Take(lv.objects.Length).ToList();
            for (int i = 0; i < lv.objects.Length; i++)
            {
                var o = lv.objects[i];
                float size = Mathf.Max(32, Mathf.Round(lv.min + Random.value * (lv.max - lv.min))) * SizeScale;
                var r = SidUI.New("Notion " + o.id, canvas);
                r.anchorMin = r.anchorMax = new Vector2(spots[i][0] / 100f, 1 - spots[i][1] / 100f); r.pivot = new Vector2(0.5f, 0.5f);
                r.anchoredPosition = Vector2.zero; r.sizeDelta = new Vector2(size, size);
                r.localRotation = Quaternion.Euler(0, 0, Mathf.Round(-12 + Random.value * 24));
                var img = r.gameObject.AddComponent<Image>(); img.sprite = SidArcadeArt.Notion(o.img); img.preserveAspect = true;
                var b = r.gameObject.AddComponent<Button>(); b.transition = Selectable.Transition.None;
                var oo = o; b.onClick.AddListener(() => Find(oo.id));
                placed[o.id] = r; sizes[o.id] = size;
            }

            // zoom buttons
            var zb = ArcUI.Panel(Stage, ArcUI.A(ArcUI.Ink, 0.85f), 40 + ViewW - 270, 106 + ViewH - 80, 250, 68, SidUI.Pill, "Zoom");
            zb.raycastTarget = true;
            ArcUI.Btn(zb.transform, null, () => SetZoom(zoom - 0.1f), ArcUI.Look.Cream, 8, 6, 60, 54, 22, "minus");
            zoomT = ArcUI.Txt(zb.transform, "100%", 24, ArcUI.Heavy, Color.white, TextAnchor.MiddleCenter, 70, 0, 110, 68);
            ArcUI.Btn(zb.transform, null, () => SetZoom(zoom + 0.1f), ArcUI.Look.Cream, 182, 6, 60, 54, 22, "plus");

            // the list
            var side = ArcUI.CardPanel(Stage, 1110, 106, 700, ViewH + 14);
            ArcUI.Txt(side.transform, "Find these", 36, ArcUI.Heading, ArcUI.Ink, TextAnchor.MiddleLeft, 34, 22, 500, 52);
            list = ArcUI.Box(side.transform, "List", 30, 84, 640, 600);
            helpB = ArcUI.Btn(side.transform, "Help", Help, ArcUI.Look.Hint, 170, ViewH + 14 - 100, 360, 72, 27, null, "bulb");
            toast = new ArcToast(Stage, 846);
            Refresh();
        }

        void Refresh()
        {
            var lv = Levels[level];
            countT.text = found.Count + " / " + lv.objects.Length;
            SidUI.Clear(list);
            for (int i = 0; i < lv.objects.Length; i++)
            {
                var o = lv.objects[i]; bool done = found.Contains(o.id);
                var row = ArcUI.Panel(list, done ? SidUI.Hex("#E4F5EC") : SidUI.Hex("#FBF1E0"), 0, i * 84, 640, 74, SidUI.RoundLg, "Row " + o.id);
                ArcUI.Img(row.transform, SidArcadeArt.Notion(o.img), done ? new Color(1, 1, 1, 0.55f) : Color.white, 12, 5, 64, 64);
                var t = ArcUI.Txt(row.transform, o.name, 25, ArcUI.Heavy, done ? ArcUI.SageDark : ArcUI.Ink, TextAnchor.MiddleLeft, 92, 0, 470, 74);
                if (done) { var tick = ArcUI.Panel(row.transform, ArcUI.Good, 580, 17, 40, 40, SidUI.Pill, "Tick"); ArcUI.Icon(tick.transform, "check", Color.white, 20, 20, 26); }
            }
            ArcUI.Enable(helpB, !complete && found.Count < lv.objects.Length);
            foreach (var kv in placed)
            {
                if (!found.Contains(kv.Key)) continue;
                var img = kv.Value.GetComponent<Image>(); img.color = new Color(1, 1, 1, 0.38f);
                kv.Value.GetComponent<Button>().interactable = false;
                if (!kv.Value.Find("Found"))
                {
                    var tick = ArcUI.Panel(kv.Value, ArcUI.Good, 0, 0, 30, 30, SidUI.Pill, "Found");
                    tick.rectTransform.CC(sizes[kv.Key] / 2, sizes[kv.Key] / 2, 30, 30);
                    tick.transform.localRotation = Quaternion.Inverse(kv.Value.localRotation);
                    ArcUI.Icon(tick.transform, "check", Color.white, 15, 15, 20); ArcFx.Pop(tick, 0.3f);
                }
            }
        }

        void SetZoom(float z)
        {
            z = Mathf.Clamp(Mathf.Round(z * 10) / 10f, 1, 2);
            if (Mathf.Approximately(z, zoom)) return;
            var np = scroll.normalizedPosition;
            zoom = z;
            canvas.sizeDelta = new Vector2(ViewW * zoom, ViewH * zoom);
            foreach (var kv in placed) kv.Value.sizeDelta = Vector2.one * sizes[kv.Key] * zoom;
            foreach (var kv in placed) { var t = kv.Value.Find("Found") as RectTransform; if (t) t.CC(sizes[kv.Key] * zoom / 2, sizes[kv.Key] * zoom / 2, 30, 30); }
            Canvas.ForceUpdateCanvases();
            scroll.normalizedPosition = np;
            zoomT.text = Mathf.RoundToInt(zoom * 100) + "%";
            Sfx("ui_hover", 0.4f);
        }

        void Find(string id)
        {
            var lv = Levels[level];
            if (complete || found.Contains(id)) return;
            found.Add(id);
            Progress();
            Sfx("ui_chime", 0.7f);
            toast.Good("Found it!");

            Refresh();
            if (found.Count == lv.objects.Length) { complete = true; Later(0.45f, Done); }
        }

        void Miss()
        {
            if (complete || HasOverlay) return;
            misses++;
            toast.Show(misses >= 3 ? "Need help? Click Help." : "Keep looking!", ArcUI.A(ArcUI.Ink, 0.9f), 0.9f);
        }

        void Help()
        {
            var left = placed.Where(kv => !found.Contains(kv.Key)).Select(kv => kv.Value).ToList();
            if (left.Count == 0) return;
            var r = left[Random.Range(0, left.Count)];
            var glow = ArcUI.Img(r, SidArcadeArt.Glow(), new Color(1, 1, 0.85f, 0.95f), 0, 0, 10, 10, false);
            glow.rectTransform.anchorMin = Vector2.zero; glow.rectTransform.anchorMax = Vector2.one; glow.rectTransform.offsetMin = new Vector2(-30, -30); glow.rectTransform.offsetMax = new Vector2(30, 30);
            glow.transform.SetAsFirstSibling();
            ArcFx.Pulse(glow, 0.18f, 8); ArcFx.Life(glow, 1.7f, 0.4f);
            // bring it into view when zoomed in
            if (zoom > 1.01f)
            {
                var a = r.anchorMin;
                scroll.normalizedPosition = new Vector2(Mathf.Clamp01((a.x - 0.5f / zoom) / (1 - 1 / zoom)), Mathf.Clamp01((a.y - 0.5f / zoom) / (1 - 1 / zoom)));
            }
            toast.Hint("Here is a little help...");
            Sfx("chime_soft", 0.6f);
        }

        void Done()
        {
            bool last = level == Levels.Length - 1;
            if (last) Complete();
            ArcUI.Confetti(Stage);
            GameObject r;
            if (!last)
                ArcUI.Result(Stage, null, "Great job!", -1, "magnifier", "You found every hidden object.", null, out r,
                    ("Next level", () => { level++; Screen(); }, ArcUI.Look.Sage, "right"));
            else
                ArcUI.Result(Stage, null, "You found them all!", -1, "trophy", "All three levels are complete.", null, out r,
                    ("Play again", () => { level = 0; Screen(); }, ArcUI.Look.Sage, "restart"), ("All games", BackToMenu, ArcUI.Look.Cream, "left"));
            Push(r, false);
        }

        public override string AutoPlay()
        {
            var ids = Levels[level].objects.Select(o => o.id).ToList();
            foreach (var id in ids) Find(id);
            return "found all " + ids.Count + " notions on level " + (level + 1);
        }
    }
}
