using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;
using Random = UnityEngine.Random;

namespace SidneyHarbor.Game
{
    /// <summary>Laundry (web LaundryGame): a pile of ten to twelve clothes on the rug.  Drag each one into its basket
    /// (Lights, Darks, Delicates), drag the basket the note asks for into the washer, turn the dial to the right cycle
    /// (Delicate for delicates; Heavy when the load has jeans, towels or a jacket; otherwise Normal) and press Start.
    /// Like the web chore the wash runs in real time (12 to 18 minutes): you can stay and watch, or leave it running and
    /// come back to the board later; once it has finished, open the door and the clean clothes fly back into their basket.
    /// The garments, baskets and washer are the web chore's own art; logical space 1092 x 818.</summary>
    public sealed class ChoreLaundry : ChoreGame
    {
        const float SW = 1092, SH = 818, Piece = 140;
        static readonly string[] Cats = { "light", "dark", "delicate" };
        static readonly Dictionary<string, string> CatLabel = new Dictionary<string, string> { { "light", "Lights" }, { "dark", "Darks" }, { "delicate", "Delicates" } };
        static readonly Dictionary<string, string> CycleLabel = new Dictionary<string, string> { { "normal", "Normal" }, { "delicate", "Delicate" }, { "heavy", "Heavy" } };
        static readonly (string cycle, float angle)[] CyclePos = { ("delicate", 210), ("normal", 270), ("heavy", 330) };
        static readonly string[] Stages = { "fill", "wash", "drain", "rinse", "spin" };
        static readonly string[] StageVerb = { "Filling", "Washing", "Draining", "Rinsing", "Spinning" };
        static readonly Dictionary<string, float[]> Programmes = new Dictionary<string, float[]>   // minutes per stage
        {
            { "delicate", new[] { 2, 4, 1.5f, 2.5f, 2 } }, { "normal", new[] { 2, 4.5f, 1.5f, 3, 4 } }, { "heavy", new[] { 2, 7, 1.5f, 3.5f, 4 } },
        };
        public static double ProgrammeMs(string cycle) => Programmes.TryGetValue(cycle ?? "", out var p) ? p.Sum() * 60000.0 : 15 * 60000.0;

        sealed class Def { public string id, kind, cat; public bool heavy; public Def(string id, string kind, string cat, bool heavy = false) { this.id = id; this.kind = kind; this.cat = cat; this.heavy = heavy; } }
        static readonly Def[] Pool =
        {
            new Def("white-shirt", "shirt", "light"), new Def("white-tshirt", "tshirt", "light"), new Def("sky-shirt", "shirt", "light"), new Def("white-socks", "socks", "light"),
            new Def("white-cap", "cap", "light"), new Def("white-shorts", "shorts", "light"), new Def("cream-sweater", "sweater", "light"), new Def("bath-towel", "towel", "light", true),
            new Def("hand-towel", "towel", "light", true),
            new Def("black-socks", "socks", "dark"), new Def("navy-socks", "socks", "dark"), new Def("dark-tshirt", "tshirt", "dark"), new Def("black-cap", "cap", "dark"),
            new Def("navy-shorts", "shorts", "dark"), new Def("black-hoodie", "hoodie", "dark"), new Def("charcoal-sweater", "sweater", "dark"), new Def("blue-jeans", "jeans", "dark", true),
            new Def("black-jeans", "jeans", "dark", true), new Def("navy-jacket", "jacket", "dark", true),
            new Def("silk-scarf", "scarf", "delicate"), new Def("lilac-scarf", "scarf", "delicate"), new Def("lace-blouse", "blouse", "delicate"), new Def("peach-blouse", "blouse", "delicate"),
            new Def("silk-slip", "slip", "delicate"), new Def("lace-dress", "dress", "delicate"), new Def("silk-dress", "dress", "delicate"),
        };

        sealed class Item { public Def def; public int slot; public float jx, jy, tilt; public RectTransform rt; public Vector2 home, pos, from; public float t = 1, shake; }

        readonly List<Item> items = new List<Item>();
        readonly Dictionary<string, List<Item>> sorted = new Dictionary<string, List<Item>> { { "light", new List<Item>() }, { "dark", new List<Item>() }, { "delicate", new List<Item>() } };
        string requested, correctCycle, selected;
        bool loaded, unloaded;
        string wash = "idle";                // idle | running | finished | unloaded
        long startedUtc; double washMs;
        float dialRotation = 90; bool dialDrag; float dialPointer; string dialNear; float dialMoved; string tappedLabel;
        Item drag; Vector2 dragOff; int basketDrag = -1; Vector2 basketOff;
        readonly RectTransform[] baskets = new RectTransform[3];
        readonly RectTransform[] basketContents = new RectTransform[3];
        readonly Text[] basketTags = new Text[3];
        readonly float[] basketShake = new float[3];
        RectTransform drum, knob, water, bubbles, doorOpen, doorClosed, sparkleLayer;
        Text timeT, washTag, cycleTag; Image led, startFace; Button startBtn; Text startLbl;
        readonly Text[] dialLabels = new Text[3];
        readonly Image[] stageLights = new Image[6];
        bool flying; float doneAt = -1;

        static readonly Rect Pile = R(0.03f, 0.03f, 0.515f, 0.7226f), WasherR = R(0.575f, 0.0453f, 0.3972f, 0.8257f), DialFace = R(0.6981f, 0.1204f, 0.1509f, 0.2016f);
        static readonly Rect[] BasketR = { R(0.03f, 0.7975f, 0.155f, 0.1725f), R(0.21f, 0.7975f, 0.155f, 0.1725f), R(0.39f, 0.7975f, 0.155f, 0.1725f) };
        static Rect R(float x, float y, float w, float h) => new Rect(x * SW, y * SH, w * SW, h * SH);
        static Vector2 DialC => DialFace.center;

        public override bool KeepsRunning => wash == "running" || wash == "finished";

        public override void Build()
        {
            View(SW, SH, ChoreArt.Get("Laundry/scene"));
            var saved = SidChores.Laundry;
            if (saved.Active) Restore(saved); else Generate();

            // the washer's moving parts over the captured shell
            float dD = 0.236f * SW;
            drum = ArcUI.Box(Scene, "Drum", 0, 0, dD, dD).CC((0.6556f + 0.118f) * SW, (0.4845f + 0.15765f) * SH, dD, dD);
            ArcUI.Img(drum, ChoreArt.Get("Laundry/drum"), Color.white, 0, 0, dD, dD, false);
            water = ArcUI.Box(Scene, "Water", 0, 0, dD * 0.9f, dD * 0.9f).CC((0.6556f + 0.118f) * SW, (0.4845f + 0.15765f) * SH, dD * 0.9f, dD * 0.9f);
            var wImg = ArcUI.Img(water, ChoreArt.Disc(), new Color(0.5f, 0.78f, 0.95f, 0.38f), 0, 0, dD * 0.9f, dD * 0.9f, false);
            wImg.type = Image.Type.Filled; wImg.fillMethod = Image.FillMethod.Vertical; wImg.fillOrigin = (int)Image.OriginVertical.Bottom; wImg.fillAmount = 0;
            bubbles = ArcUI.Box(Scene, "Bubbles", 0, 0, dD, dD).CC((0.6556f + 0.118f) * SW, (0.4845f + 0.15765f) * SH, dD, dD);
            for (int i = 0; i < 6; i++) { var b = ArcUI.Img(bubbles, ChoreArt.Ring(0.2f), new Color(1, 1, 1, 0.8f), 0, 0, 18, 18, false); b.rectTransform.CC(dD * Random.Range(0.25f, 0.75f), dD * Random.Range(0.3f, 0.8f), 18, 18); ArcFx.Bob(b, 6, 0.6f + i * 0.1f); }
            doorClosed = ArcUI.Box(Scene, "Door closed", 0.6179f * SW, 0.4343f * SH, 0.3383f * SW, 0.4158f * SH);
            ArcUI.Img(doorClosed, ChoreArt.Get("Laundry/door-closed"), Color.white, 0, 0, 0.3383f * SW, 0.4158f * SH, false);
            doorOpen = ArcUI.Box(Scene, "Door open", 0.6179f * SW, 0.2728f * SH, 0.0658f * SW, 0.7387f * SH);
            ArcUI.Img(doorOpen, ChoreArt.Get("Laundry/door-open"), Color.white, 0, 0, 0.0658f * SW, 0.7387f * SH, false);

            knob = ArcUI.Box(Scene, "Knob", 0, 0, 0.119f * SW, 0.159f * SH).CC((0.7141f + 0.0595f) * SW, (0.1417f + 0.0795f) * SH, 0.119f * SW, 0.159f * SH);
            ArcUI.Img(knob, ChoreArt.Get("Laundry/knob"), Color.white, 0, 0, 0.119f * SW, 0.159f * SH, false);
            Label(Scene, "OFF", 11, SidUI.Hex("#9aa2ad"), (0.7575f + 0.0161f) * SW, (0.3363f + 0.0139f) * SH, 60, 20);
            var lr = new[] { R(0.6083f, 0.1174f, 0.111f, 0.0382f), R(0.7207f, 0.069f, 0.1058f, 0.0382f), R(0.8398f, 0.1174f, 0.0872f, 0.0382f) };
            for (int i = 0; i < 3; i++)
            {
                dialLabels[i] = ArcUI.Txt(Scene, CycleLabel[CyclePos[i].cycle].ToUpperInvariant(), 15, ArcUI.Heavy, SidUI.Hex("#b5bcc6"), TextAnchor.MiddleCenter, lr[i].x - 6, lr[i].y, lr[i].width + 12, lr[i].height, "Dial " + CyclePos[i].cycle);
            }
            Art("Laundry/display", 0.8505f, 0.2707f, 0.102f, 0.0604f);
            led = Pic(Scene, ChoreArt.Disc(), (0.8602f + 0.007f) * SW, (0.2916f + 0.0093f) * SH, 0.0139f * SW, 0.0139f * SW, 0, SidUI.Hex("#5a6270"), false, "Led");
            timeT = ArcUI.Txt(Scene, "-:--", 18, ArcUI.Heavy, SidUI.Hex("#7d8796"), TextAnchor.MiddleRight, 0.8705f * SW, 0.2707f * SH, 0.075f * SW, 0.0604f * SH, "Time");
            string[] lights = { "FILL", "WASH", "DRAIN", "RINSE", "SPIN", "DONE" };
            for (int i = 0; i < 6; i++)
            {
                float x = (0.5965f + i * 0.059f + 0.0295f) * SW, y = 0.3954f * SH;
                stageLights[i] = Pic(Scene, ChoreArt.Disc(), x, y + 9, 11, 11, 0, SidUI.Hex("#cdd3dc"), false, "Light " + lights[i]);
                Label(Scene, lights[i], 10, SidUI.Hex("#9aa2ad"), x, y + 25, 60, 16);
            }
            startBtn = ArcUI.Btn(Scene, "Start", OnStart, ArcUI.Look.Coral, 0.6306f * SW, 0.896f * SH - 6, 0.286f * SW, 0.0587f * SH + 12, 20, "play");
            startLbl = startBtn.transform.Find("Face/HStack/Label").GetComponent<Text>();

            // baskets (back, contents, front, tag), then the pile on top
            for (int c = 0; c < 3; c++)
            {
                var r = BasketR[c];
                var b = ArcUI.Box(Scene, "Basket " + Cats[c], r.x, r.y, r.width, r.height);
                ArcUI.Img(b, ChoreArt.Get("Laundry/basket-back-" + Cats[c]), Color.white, 0, 0, r.width, r.height, false);
                basketContents[c] = ArcUI.Box(b, "Contents", 0, 0, r.width, r.height);
                ArcUI.Img(b, ChoreArt.Get("Laundry/basket-front-" + Cats[c]), Color.white, 0, 0, r.width, r.height, false);
                var tag = ArcUI.Panel(b, c == 1 ? SidUI.Hex("#2f2f36") : c == 2 ? SidUI.Hex("#f6c6de") : SidUI.Hex("#fbf9f3"), r.width / 2 - 52, r.height * 0.69f, 104, 26, SidUI.Round, "Tag");
                basketTags[c] = ArcUI.Txt(tag.transform, CatLabel[Cats[c]], 14, ArcUI.Heavy, c == 1 ? Color.white : ArcUI.Ink, TextAnchor.MiddleCenter, 0, 0, 104, 26);
                baskets[c] = b;
            }
            sparkleLayer = ArcUI.Box(Scene, "Sparkles", 0, 0, SW, SH);
            foreach (var it in items.Where(i => !Sorted(i))) MakePiece(it);
            RefreshBaskets();
            Badge("Wash: " + CatLabel[requested]);
            UpdateUi();
        }

        Image Art(string path, float x, float y, float w, float h) => ArcUI.Img(Scene, ChoreArt.Get(path), Color.white, x * SW, y * SH, w * SW, h * SH, false);
        bool Sorted(Item it) => sorted.Values.Any(l => l.Contains(it));

        void Generate()
        {
            requested = Cats[Random.Range(0, 3)];
            bool wantHeavy = requested != "delicate" && Random.value < 0.5f;
            int loadSize = Random.Range(4, 8);
            var reqPool = Pool.Where(d => d.cat == requested).ToList(); Shuffle(reqPool);
            List<Def> load;
            if (wantHeavy) { var h = reqPool.First(d => d.heavy); load = new List<Def> { h }; load.AddRange(reqPool.Where(d => d != h).Take(loadSize - 1)); }
            else load = reqPool.Where(d => !d.heavy).Take(loadSize).ToList();
            var others = Cats.Where(c => c != requested).Select(c => { var l = Pool.Where(d => d.cat == c).ToList(); Shuffle(l); return l; }).ToList();
            var guaranteed = others.SelectMany(l => l.Take(2)).ToList();
            var extras = others.SelectMany(l => l.Skip(2)).ToList(); Shuffle(extras);
            int pileSize = Random.Range(Mathf.Max(10, load.Count + guaranteed.Count), 13);
            var defs = new List<Def>(load); defs.AddRange(guaranteed); defs.AddRange(extras.Take(pileSize - load.Count - guaranteed.Count));
            Shuffle(defs);
            var slots = Enumerable.Range(0, 12).ToList(); Shuffle(slots);
            for (int i = 0; i < defs.Count; i++) items.Add(new Item { def = defs[i], slot = slots[i], jx = Random.value * 2 - 1, jy = Random.value * 2 - 1, tilt = Mathf.Round((Random.value * 2 - 1) * 14) });
            correctCycle = requested == "delicate" ? "delicate" : load.Any(d => d.heavy) ? "heavy" : "normal";
            washMs = ProgrammeMs(correctCycle);
        }

        /// <summary>A washer left running: everything is sorted and in, the right cycle set, the clock still going.</summary>
        void Restore(SidChoreLaundry s)
        {
            requested = Cats.Contains(s.category) ? s.category : "light";
            correctCycle = Programmes.ContainsKey(s.cycle) ? s.cycle : "normal";
            selected = correctCycle; washMs = ProgrammeMs(correctCycle);
            foreach (var id in s.items) { var d = Pool.FirstOrDefault(p => p.id == id); if (d != null) { var it = new Item { def = d }; items.Add(it); sorted[requested].Add(it); } }
            loaded = true; startedUtc = s.startedUtc; wash = "running";
            dialRotation = CyclePos.First(c => c.cycle == correctCycle).angle;
            if (Elapsed() >= washMs) wash = "finished";
        }

        double Elapsed() => (DateTime.UtcNow.Ticks - startedUtc) / (double)TimeSpan.TicksPerMillisecond;

        Vector2 PilePos(Item it)
        {
            // landscape layout: a 4 x 4 grid on the round rug, corners skipped
            var cells = new List<int>(); for (int i = 0; i < 16; i++) if (i != 0 && i != 3 && i != 12 && i != 15) cells.Add(i);
            int cell = cells[it.slot % cells.Count]; int col = cell % 4, row = cell / 4;
            float x = (col + 0.5f) / 4 * 100 + it.jx * 25 * 0.16f, y = (row + 0.5f) / 4 * 100 + it.jy * 25 * 0.12f;
            return new Vector2(Pile.x + x / 100 * Pile.width, Pile.y + y / 100 * Pile.height);
        }

        void MakePiece(Item it)
        {
            it.home = it.pos = PilePos(it);
            var img = Pic(Scene, ChoreArt.Get("Laundry/garment-" + it.def.id), it.pos.x, it.pos.y, Piece, Piece, it.tilt, null, true, it.def.id);
            it.rt = img.rectTransform;
        }

        void RefreshBaskets()
        {
            for (int c = 0; c < 3; c++)
            {
                var cat = Cats[c];
                SidUI.Clear(basketContents[c]);
                bool isReq = cat == requested;
                var list = isReq && loaded && !unloaded ? new List<Item>() : sorted[cat];
                var r = BasketR[c];
                int shown = Mathf.Min(list.Count, 5);
                for (int i = 0; i < list.Count; i++)
                {
                    int k = i % 5; float pos = shown <= 1 ? 0 : k / (float)(shown - 1) * 2 - 1;
                    float x = r.width * (0.5f + pos * 0.26f), y = r.height * (0.04f + Mathf.Abs(pos) * 0.08f - (i / 5) * 0.06f);
                    float w = r.width * 0.46f;
                    var g = ArcUI.Img(basketContents[c], ChoreArt.Get("Laundry/garment-" + list[i].def.id), Color.white, 0, 0, w, w, true);
                    g.rectTransform.CC(x, y + w / 2, w, w); g.rectTransform.localRotation = Quaternion.Euler(0, 0, -pos * 18);
                }
                basketTags[c].text = isReq && unloaded ? "Clean!" : isReq && loaded ? "In washer" : CatLabel[cat];
            }
        }

        string Phase()
        {
            if (unloaded) return "done";
            if (wash == "finished") return "unload";
            if (wash == "running") return "wash";
            if (items.Any(i => !Sorted(i))) return "sort";
            if (!loaded) return "load";
            if (selected != correctCycle) return "cycle";
            return "start";
        }

        int StageIndex()
        {
            if (wash != "running") return 0;
            double el = Elapsed(); var mins = Programmes[correctCycle]; double at = 0;
            for (int i = 0; i < 5; i++) { at += mins[i] * 60000; if (el < at) return i; }
            return 4;
        }

        void UpdateUi()
        {
            var ph = Phase();
            int step = ph == "sort" ? 1 : ph == "load" ? 2 : ph == "cycle" ? 3 : ph == "start" || ph == "wash" ? 4 : 5;
            Step(ph == "done" ? "OK" : step.ToString());
            Badge("Wash: " + CatLabel[requested] + (loaded ? "  ·  Cycle: " + CycleLabel[correctCycle] : ""));
            string h;
            if (ph == "done") h = "Fresh and clean!";
            else if (ph == "unload") h = "Done! Click the washer door to take out the clean clothes.";
            else if (ph == "wash") h = StageVerb[StageIndex()] + "... You can stay and watch, or leave it running.";
            else if (ph == "sort") h = "Drag each item into its basket.";
            else if (ph == "load") h = "Drag the " + CatLabel[requested] + " basket into the washer.";
            else if (ph == "cycle") h = selected != null ? "Not that one. Try another setting." : "Turn the dial.";
            else h = "Press Start!";
            Hint(h);
            int sortedCount = items.Count(Sorted);
            float progress = sortedCount / (float)Mathf.Max(1, items.Count) * 0.4f + (loaded ? 0.1f : 0) + (selected == correctCycle && loaded ? 0.1f : 0)
                + (wash == "running" ? (float)Math.Min(1, Elapsed() / washMs) * 0.3f : wash == "finished" || unloaded ? 0.3f : 0) + (unloaded ? 0.1f : 0);
            Meter(progress);

            bool canStart = ph == "start", finished = wash == "finished";
            ArcUI.Enable(startBtn, canStart || finished);
            startLbl.text = finished ? "Open door" : unloaded ? "Clean!" : wash == "running" ? StageVerb[StageIndex()] + " " + SidChores.Clock((washMs - Elapsed()) / 1000) : "Start";
            ArcUI.Restyle(startBtn, canStart || finished ? ArcUI.Look.Coral : ArcUI.Look.Cream);
            timeT.text = unloaded ? "" : finished ? "End" : wash == "running" ? SidChores.Clock((washMs - Elapsed()) / 1000) : loaded && selected != null ? SidChores.Clock(ProgrammeMs(selected) / 1000) : "-:--";
            timeT.color = wash == "running" || finished || loaded && selected != null ? SidUI.Hex("#8ef0a8") : SidUI.Hex("#7d8796");
            led.color = canStart ? SidUI.Hex("#ffd166") : wash == "running" ? SidUI.Hex("#7ed68b") : finished ? SidUI.Hex("#8ecdf2") : SidUI.Hex("#5a6270");
            int si = StageIndex();
            for (int i = 0; i < 6; i++)
            {
                bool done = unloaded || finished && i < 5 || wash == "running" && i < si;
                bool cur = finished && i == 5 || wash == "running" && i == si;
                stageLights[i].color = cur ? SidUI.Hex("#f2b441") : done ? SidUI.Hex("#7ed68b") : SidUI.Hex("#cdd3dc");
            }
            string preview = dialDrag ? Nearest(dialRotation) : selected;
            for (int i = 0; i < 3; i++)
            {
                bool sel = preview == CyclePos[i].cycle;
                dialLabels[i].color = sel ? (selected == correctCycle && !dialDrag ? SidUI.Hex("#4FB38E") : SidUI.Hex("#e0875a")) : SidUI.Hex("#b5bcc6");
            }
            doorClosed.gameObject.SetActive(loaded && !unloaded);
            doorOpen.gameObject.SetActive(!(loaded && !unloaded));
        }

        // ---------------------------------------------------------------- input
        static string Nearest(float rotation)
        {
            float a = ((rotation % 360) + 360) % 360;
            return CyclePos.OrderBy(c => Mathf.Abs(Mathf.DeltaAngle(a, c.angle))).First().cycle;
        }
        static float Toward(float rotation, float angle) => rotation + Mathf.DeltaAngle(((rotation % 360) + 360) % 360, angle);

        protected override void OnDown(Vector2 p)
        {
            var ph = Phase();
            // the door when the wash is over
            if (wash == "finished" && new Rect(0.6179f * SW, 0.4343f * SH, 0.3383f * SW, 0.4158f * SH).Contains(p)) { OpenDoor(); return; }
            // the dial (tap a label, or drag the knob round)
            if (loaded && wash == "idle")
            {
                for (int i = 0; i < 3; i++)
                    if (RectOf(dialLabels[i].rectTransform).Contains(p)) { tappedLabel = CyclePos[i].cycle; break; }
                if (tappedLabel != null || Vector2.Distance(p, DialC) < DialFace.width * 0.5f)
                {
                    dialDrag = true; dialMoved = 0; dialPointer = Ang(p); dialNear = Nearest(dialRotation);
                    return;
                }
            }
            // a garment from the pile (topmost first)
            if (ph == "sort")
                for (int i = items.Count - 1; i >= 0; i--)
                {
                    var it = items[i];
                    if (it.rt == null || Sorted(it)) continue;
                    if (Vector2.Distance(p, it.pos) < Piece * 0.42f) { drag = it; dragOff = p - it.pos; it.rt.SetAsLastSibling(); it.t = 1; Sfx("fabric", 0.4f); return; }
                }
            // the requested basket into the washer
            if (ph == "load")
            {
                int c = Array.IndexOf(Cats, requested);
                if (BasketR[c].Contains(p)) { basketDrag = c; basketOff = p - BasketR[c].position; baskets[c].SetAsLastSibling(); Sfx("pickup", 0.5f); }
            }
        }

        static Rect RectOf(RectTransform rt) { var a = rt.anchoredPosition; var s = rt.sizeDelta; return new Rect(a.x, -a.y, s.x, s.y); }
        float Ang(Vector2 p) => Mathf.Atan2(p.y - DialC.y, p.x - DialC.x) * Mathf.Rad2Deg;

        protected override void OnHold(Vector2 p, Vector2 delta, float dt)
        {
            if (dialDrag)
            {
                dialMoved = Mathf.Max(dialMoved, delta.magnitude);
                float a = Ang(p);
                if (Vector2.Distance(p, DialC) > DialFace.width * 0.12f) dialRotation += Mathf.DeltaAngle(dialPointer, a);
                dialPointer = a;
                var n = Nearest(dialRotation);
                if (n != dialNear) { dialNear = n; Sfx("tick", 0.4f); }
                UpdateUi();
                return;
            }
            if (drag != null)
            {
                drag.pos = p - dragOff;
                drag.rt.localScale = Vector3.one * 1.12f;
                for (int c = 0; c < 3; c++) baskets[c].localScale = Vector3.one * (Over(drag.pos, BasketR[c], 0.25f) ? 1.05f : 1);
                return;
            }
            if (basketDrag >= 0)
            {
                var r = BasketR[basketDrag];
                baskets[basketDrag].anchoredPosition = new Vector2(p.x - basketOff.x, -(p.y - basketOff.y));
                bool over = Over(p - basketOff + r.size / 2, WasherR, 0.1f);
                baskets[basketDrag].localScale = Vector3.one * (over ? 1.06f : 1.03f);
            }
        }

        static bool Over(Vector2 centre, Rect target, float margin) =>
            centre.x >= target.x - target.width * margin && centre.x <= target.xMax + target.width * margin && centre.y >= target.y - target.height * margin && centre.y <= target.yMax + target.height * margin;

        protected override void OnUp(Vector2 p)
        {
            if (dialDrag)
            {
                dialDrag = false;
                if (tappedLabel != null && dialMoved < 8) { var cp = CyclePos.First(c => c.cycle == tappedLabel); dialRotation = Toward(dialRotation, cp.angle); Select(tappedLabel); }
                else { var n = Nearest(dialRotation); dialRotation = Toward(dialRotation, CyclePos.First(c => c.cycle == n).angle); Select(n); }
                tappedLabel = null;
                return;
            }
            if (drag != null)
            {
                var it = drag; drag = null;
                it.rt.localScale = Vector3.one;
                for (int c = 0; c < 3; c++) baskets[c].localScale = Vector3.one;
                int hit = -1; for (int c = 0; c < 3; c++) if (Over(it.pos, BasketR[c], 0.25f)) { hit = c; break; }
                if (hit < 0) { it.from = it.pos; it.t = 0; return; }
                if (Cats[hit] != it.def.cat) { basketShake[hit] = 0.34f; it.shake = 0.34f; it.from = it.pos; it.t = 0; Sfx("ui_error", 0.4f); return; }
                sorted[Cats[hit]].Add(it);
                UnityEngine.Object.Destroy(it.rt.gameObject); it.rt = null;
                Sfx("fabric", it.def.heavy ? 0.8f : 0.6f);
                baskets[hit].localScale = Vector3.one * 1.08f;
                RefreshBaskets(); UpdateUi();
                return;
            }
            if (basketDrag >= 0)
            {
                int c = basketDrag; basketDrag = -1;
                var r = BasketR[c];
                bool over = Over(p - basketOff + r.size / 2, WasherR, 0.1f);
                baskets[c].anchoredPosition = new Vector2(r.x, -r.y); baskets[c].localScale = Vector3.one;
                if (over && !loaded) { loaded = true; Sfx("place", 0.8f); RefreshBaskets(); UpdateUi(); }
            }
        }

        void Select(string cycle) { selected = cycle; Sfx("tick", 0.7f); UpdateUi(); }

        void OnStart()
        {
            if (wash == "finished") { OpenDoor(); return; }
            if (Phase() != "start") return;
            wash = "running"; startedUtc = DateTime.UtcNow.Ticks;
            Sfx("ui_open", 0.7f); Sfx("water", 0.5f);
            UpdateUi();
        }

        void OpenDoor()
        {
            if (wash != "finished") return;
            wash = "unloaded"; unloaded = true;
            Sfx("ui_open", 0.7f);
            SidChores.ClearLaundry();
            // the clean clothes fly from the drum back into their basket
            int c = Array.IndexOf(Cats, requested);
            var list = sorted[requested];
            var from = drum.anchoredPosition;
            for (int i = 0; i < list.Count; i++)
            {
                var g = Pic(sparkleLayer, ChoreArt.Get("Laundry/garment-" + list[i].def.id), from.x, -from.y, 70, 70, 0, null, true, "Flying");
                var dest = BasketR[c].center + new Vector2(Rand(-30, 30), -10);
                g.rectTransform.anchoredPosition = new Vector2(dest.x, -dest.y);
                var fx = ArcFx.Fly(g, from, 0.7f); fx.fly = -0.14f - i * 0.09f;
                ArcFx.Life(g, 0.9f + i * 0.09f, 0.15f);
                Later(0.84f + i * 0.09f, () => Sfx("fabric", 0.4f));
            }
            Later(0.9f + list.Count * 0.09f, () => { RefreshBaskets(); baskets[c].localScale = Vector3.one * 1.06f; Sparkles(BasketR[c].center.x, BasketR[c].center.y, 60, 6); });
            UpdateUi();
            Later(1.6f + list.Count * 0.09f, Complete);
        }

        public override void LeaveRunning()
        {
            if (wash == "running" || wash == "finished")
                SidChores.StartLaundry(requested, correctCycle, sorted[requested].Select(i => i.def.id), startedUtc);
        }

        public override void Dispose()
        {
            // a wash still going when the board closes some other way carries on too
            if (!IsCompleted && (wash == "running" || wash == "finished")) LeaveRunning();
        }

        float uiClock, drumAngle;
        protected override void Tick(float dt)
        {
            float now = Time.unscaledTime;
            foreach (var it in items)
            {
                if (it.rt == null) continue;
                if (it != drag && it.t < 1) { it.t = Mathf.Min(1, it.t + dt / 0.28f); it.pos = Vector2.Lerp(it.from, it.home, 1 - Mathf.Pow(1 - it.t, 3)); }
                it.shake -= dt;
                it.rt.anchoredPosition = new Vector2(it.pos.x + (it.shake > 0 ? Mathf.Sin(now * 60) * 5 : 0), -it.pos.y);
                it.rt.localRotation = Quaternion.Euler(0, 0, -(it == drag ? 0 : it.tilt));
            }
            for (int c = 0; c < 3; c++)
            {
                basketShake[c] -= dt;
                if (basketDrag != c) baskets[c].anchoredPosition = new Vector2(BasketR[c].x + (basketShake[c] > 0 ? Mathf.Sin(now * 60) * 6 : 0), -BasketR[c].y);
                if (basketDrag != c && drag == null && baskets[c].localScale.x > 1.001f && basketShake[c] < -0.2f) baskets[c].localScale = Vector3.Lerp(baskets[c].localScale, Vector3.one, dt * 8);
                bool req = Cats[c] == requested && Phase() == "load";
                if (req && basketDrag != c) baskets[c].localScale = Vector3.one * (1 + Mathf.Sin(now * 5) * 0.03f);
            }
            knob.localRotation = Quaternion.Euler(0, 0, -(dialRotation - 270));
            startBtn.transform.localScale = Vector3.one * (Phase() == "start" || wash == "finished" ? 1 + Mathf.Sin(now * 5) * 0.03f : 1);

            // the wash itself
            int si = StageIndex();
            string stage = wash == "running" ? Stages[si] : "";
            if (wash == "running")
            {
                if (Elapsed() >= washMs) { wash = "finished"; Sfx(SidAudio.Done, 0.7f); UpdateUi(); }
                float spin = stage == "wash" ? Mathf.Sin(now * Mathf.PI * 2 / 2.6f) * 160 : stage == "rinse" ? now * 330 : stage == "spin" ? now * 1500 : 0;
                drumAngle = stage == "wash" ? spin : spin % 360;
            }
            else drumAngle = Mathf.MoveTowardsAngle(drumAngle, 0, dt * 360);
            drum.localRotation = Quaternion.Euler(0, 0, -drumAngle);
            var wImg = water.GetComponentInChildren<Image>();
            float wantWater = wash == "running" && stage != "spin" && stage != "drain" ? 0.45f : wash == "running" && stage == "drain" ? 0.1f : 0;
            wImg.fillAmount = Mathf.MoveTowards(wImg.fillAmount, wantWater, dt * 0.2f);
            bubbles.gameObject.SetActive(wash == "running" && (stage == "wash" || stage == "rinse"));
            BuildDrumContents();
            if ((uiClock -= dt) <= 0) { uiClock = 0.25f; UpdateUi(); }
        }

        int drumBuilt = -1;
        void BuildDrumContents()
        {
            int n = loaded && !unloaded ? sorted[requested].Count : 0;
            if (n == drumBuilt) return;
            drumBuilt = n;
            for (int i = drum.childCount - 1; i >= 1; i--) UnityEngine.Object.Destroy(drum.GetChild(i).gameObject);
            float D = drum.sizeDelta.x;
            bool centre = n >= 6; int ring = centre ? n - 1 : n;
            for (int i = 0; i < n; i++)
            {
                float size = (n < 4 ? 0.44f : centre ? 0.30f : 0.36f) * D, r = n < 2 ? 0 : (n < 4 ? 0.15f : centre ? 0.25f : 0.21f) * D, a;
                if (centre && i == 0) { r = 0; a = 0; } else a = 360f / ring * (centre ? i - 1 : i);
                var g = ArcUI.Img(drum, ChoreArt.Get("Laundry/garment-" + sorted[requested][i].def.id), Color.white, 0, 0, size, size, true);
                g.rectTransform.CC(D / 2 + Mathf.Cos(a * Mathf.Deg2Rad) * r, D / 2 + Mathf.Sin(a * Mathf.Deg2Rad) * r, size, size);
            }
        }

        // ---- automated checks (SidChoreAudit)
        internal bool TestFinished => wash == "finished";
        internal bool TestStartWash()
        {
            foreach (var it in items.Where(i => !Sorted(i)).ToList()) { sorted[it.def.cat].Add(it); if (it.rt) UnityEngine.Object.Destroy(it.rt.gameObject); it.rt = null; }
            loaded = true; selected = correctCycle; dialRotation = CyclePos.First(c => c.cycle == correctCycle).angle;
            RefreshBaskets();
            OnStart();
            return wash == "running";
        }

        public override string AutoPlay()
        {
            foreach (var it in items.Where(i => !Sorted(i)).ToList()) { sorted[it.def.cat].Add(it); if (it.rt) UnityEngine.Object.Destroy(it.rt.gameObject); it.rt = null; }
            loaded = true; selected = correctCycle; dialRotation = CyclePos.First(c => c.cycle == correctCycle).angle;
            RefreshBaskets();
            wash = "finished"; startedUtc = DateTime.UtcNow.Ticks - (long)(washMs * TimeSpan.TicksPerMillisecond);
            OpenDoor();
            return "sorted, washed (" + CycleLabel[correctCycle] + ") and unloaded the " + CatLabel[requested].ToLowerInvariant();
        }
    }
}
