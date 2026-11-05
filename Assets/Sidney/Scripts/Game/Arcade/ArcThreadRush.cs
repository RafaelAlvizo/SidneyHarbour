using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace SidneyHarbor.Game
{
    /// <summary>Thread Rush (StitchingGame "html" pack): the 30-second challenge.  Pairs of notions drift across the
    /// shop in opposite directions; click two that match to stitch them together.  Pairs bounce off the edges so a
    /// match never escapes.  Esc pauses.</summary>
    public sealed class ArcThreadRush : ArcGame
    {
        static readonly string[] Objects = { "pink_bag", "hoop_fabric", "empty_hoop", "green_bag", "floral_hoop", "floral_bag", "thread_cream", "thread_rainbow", "thread_purple", "thread_red", "thread_pink", "sunflower_hoop", "thread_yellow", "thread_blue", "thread_sage", "thread_teal", "scissors", "handbook", "patterns" };
        const float GameSeconds = 30; const int MaxItems = 18;
        const float FieldW = 1760, FieldH = 680, Token = 118;

        sealed class Floater { public int id; public string item; public float x, y, dir; public RectTransform rt; public Image ring; }

        enum Phase { Ready, Playing, Ended }
        Phase phase;
        bool paused;
        float elapsed, spawn; int nextId, pairs, combo, best;
        readonly List<Floater> live = new List<Floater>();
        int selection = -1;
        RectTransform field; Text timeT, pairsT, badgeT, comboT; Image timeBar; Button pauseB;
        GameObject card;

        public override void Build()
        {
            best = SidArcadeRecords.Int("thread-rush", "best");
            Backdrop(SidUI.Hex("#FFF1F3"), SidUI.Hex("#F6D9DD"));
            var hud = ArcUI.Hud(Stage);
            ArcUI.Txt(hud, "THE 30-SECOND CHALLENGE", 17, ArcUI.Heavy, ArcUI.NeonDark, TextAnchor.MiddleLeft, 28, 8, 400, 26);
            ArcUI.Txt(hud, "Thread Rush", 38, ArcUI.Heading, ArcUI.Ink, TextAnchor.MiddleLeft, 26, 30, 500, 50);
            timeT = ArcUI.Chip(hud, "stopwatch", "", ArcGame.W - 640, 14, 200, 56, null, true);
            pairsT = ArcUI.Chip(hud, "sparkles", "", ArcGame.W - 420, 14, 220, 56, null, true);
            pauseB = ArcUI.Btn(hud, null, () => SetPaused(true), ArcUI.Look.Cream, ArcGame.W - 180, 12, 120, 60, 22, "pause");
            timeBar = ArcUI.Bar(Stage, 40, 104, FieldW, 16, ArcUI.Neon, 1);

            var wood = ArcUI.Panel(Stage, SidUI.Hex("#B28B5A"), 34, 130, FieldW + 12, FieldH + 12, SidUI.RoundLg, "Frame");
            var fieldImg = ArcUI.Cover(wood.transform, SidArcadeArt.Scene("shop_interior"), 6, 6, FieldW, FieldH, new Color(0.55f, 0.6f, 0.55f));
            field = (RectTransform)fieldImg.transform.parent;
            var veil = ArcUI.Panel(field, new Color(0.14f, 0.23f, 0.16f, 0.35f), 0, 0, FieldW, FieldH, null, "Veil"); veil.sprite = null;
            var bottom = ArcUI.Panel(Stage, ArcUI.A(ArcUI.Ink, 0.85f), ArcGame.W / 2 - 380, 834, 760, 56, SidUI.Pill, "Badge");
            badgeT = ArcUI.Txt(bottom.transform, "", 24, ArcUI.Heavy, Color.white, TextAnchor.MiddleCenter, 0, 0, 760, 56);
            comboT = ArcUI.Txt(Stage, "", 26, ArcUI.Display, ArcUI.Gold, TextAnchor.MiddleRight, ArcGame.W - 440, 834, 400, 56, "Combo");
            phase = Phase.Ready;
            Refresh();
            ShowCard();
        }

        void Begin()
        {
            foreach (var f in live) if (f.rt) Object.Destroy(f.rt.gameObject);
            live.Clear();
            elapsed = 0; spawn = 0; nextId = 0; pairs = 0; combo = 0; selection = -1; paused = false;
            badgeT.text = "Find two matching notions";
            for (int i = 0; i < 4; i++) SpawnPair(true);
            phase = Phase.Playing;
            if (card) Object.Destroy(card);
            Sfx("coin", 0.6f);
            Refresh();
        }

        void SpawnPair(bool initial = false)
        {
            if (live.Count > MaxItems - 2) return;
            string item = Objects[Random.Range(0, Objects.Length)];
            int row = Random.Range(0, 4);
            for (int index = 0; index < 2; index++)
            {
                var f = new Floater { id = ++nextId, item = item, x = initial ? 15 + Random.value * 65 : index == 1 ? 105 : -5, y = 17 + ((row + index * 2) % 4) * 19, dir = index == 1 ? -1 : 1 };
                var rt = ArcUI.Box(field, "Token " + item, 0, 0, Token, Token);
                rt.anchorMin = rt.anchorMax = new Vector2(0, 1); rt.pivot = new Vector2(0.5f, 0.5f);
                var disc = rt.gameObject.AddComponent<Image>(); disc.sprite = SidUI.Circle; disc.color = new Color(1, 0.98f, 0.94f, 0.95f);
                var sh = rt.gameObject.AddComponent<Shadow>(); sh.effectColor = new Color(0, 0, 0, 0.35f); sh.effectDistance = new Vector2(0, -5);
                f.ring = ArcUI.Img(rt, SidUI.Ring, ArcUI.Neon, -8, -8, Token + 16, Token + 16, false); f.ring.enabled = false;
                ArcUI.Img(rt, SidArcadeArt.Notion(item), Color.white, 12, 12, Token - 24, Token - 24);
                var b = rt.gameObject.AddComponent<Button>(); b.transition = Selectable.Transition.None;
                var ff = f; b.onClick.AddListener(() => ChooseToken(ff));
                f.rt = rt;
                Place(f);
                live.Add(f);
            }
        }

        void Place(Floater f) => f.rt.anchoredPosition = new Vector2(f.x / 100 * FieldW, -f.y / 100 * FieldH);

        void ChooseToken(Floater item)
        {
            if (phase != Phase.Playing || paused || !live.Contains(item)) return;
            var first = live.FirstOrDefault(e => e.id == selection);
            if (first == null || first.id == item.id)
            {
                selection = first != null ? -1 : item.id;
                badgeT.text = first != null ? "Find two matching notions" : "Now find its twin!";
                Sfx("pop", 0.4f);
                Refresh();
                return;
            }
            if (first.item == item.item)
            {
                foreach (var f in new[] { first, item })
                {
                    live.Remove(f);
                    f.rt.GetComponent<Button>().interactable = false;
                    var fx = ArcFx.Life(f.rt, 0.28f, 0.28f); fx.pulse = 0.25f; fx.pulseSpeed = 12;
                }
                Progress();
                pairs++; combo++;
                badgeT.text = "Perfect pair! +1";
                selection = -1;
                Sfx("ui_chime", 0.7f);
                var plus = ArcUI.Txt(field, "+1", 46, ArcUI.Display, ArcUI.Gold, TextAnchor.MiddleCenter, 0, 0, 120, 60, "Plus");
                plus.rectTransform.CC(item.x / 100 * FieldW, item.y / 100 * FieldH - 40, 120, 60);
                var pf = ArcFx.Life(plus, 0.8f, 0.4f); pf.drift = new Vector2(0, 90);
                if (live.Count < 6) SpawnPair(true);
            }
            else
            {
                combo = 0;
                badgeT.text = "Different notions. Try another twin!";
                selection = item.id;
                Sfx("ui_error", 0.4f);
                ArcFx.Shake(item.rt, 0.3f);
            }
            Refresh();
        }

        void Refresh()
        {
            int left = Mathf.Max(0, Mathf.CeilToInt(GameSeconds - elapsed));
            timeT.text = left + "s"; timeT.color = left <= 5 && phase == Phase.Playing ? ArcUI.Bad : ArcUI.Ink;
            pairsT.text = pairs + " pairs";
            ArcUI.SetBar(timeBar, phase == Phase.Ready ? 1 : left / GameSeconds);
            foreach (var f in live) if (f.ring) f.ring.enabled = f.id == selection;
            comboT.text = combo > 1 && phase == Phase.Playing ? combo + " in a row!" : "";
            ArcUI.Enable(pauseB, phase == Phase.Playing && !paused);
        }

        public override void Tick(float dt)
        {
            if (phase != Phase.Playing || paused) return;
            elapsed += dt; spawn += dt;
            int left = Mathf.Max(0, Mathf.CeilToInt(GameSeconds - elapsed));
            if (left == 0) { End(); return; }
            if (spawn > 1.8f && live.Count <= MaxItems - 2) { spawn = 0; SpawnPair(); }
            float speed = (4.5f + elapsed / 10f) * dt;
            foreach (var f in live)
            {
                f.x += f.dir * speed;
                if (f.x > 94) f.dir = -1;
                if (f.x < 6) f.dir = 1;
                Place(f);
            }
            Refresh();
        }

        void End()
        {
            phase = Phase.Ended;
            if (pairs > best) { best = pairs; SidArcadeRecords.SetInt("thread-rush", "best", best); }
            Complete();
            selection = -1;
            Refresh();
            ShowCard();
        }

        void SetPaused(bool p)
        {
            if (phase != Phase.Playing) return;
            paused = p;
            if (p) { Sfx("ui_open", 0.5f); ShowCard(); }
            else if (card) Object.Destroy(card);
            Refresh();
        }

        void ShowCard()
        {
            if (card) Object.Destroy(card);
            string kicker = paused ? "TAKE A BREATHER" : phase == Phase.Ended ? "RUSH COMPLETE" : "QUICK HANDS, SHARP EYES";
            string title = paused ? "A stitch in time" : phase == Phase.Ended ? pairs + " perfect pairs!" : "Ready, set, stitch!";
            string body = paused ? "Your time is safe. Pick up right where you left off." : phase == Phase.Ended ? "Personal best: " + best + " pairs. Can you beat it?" : "Click two matching notions. Keep your streak going before the thread runs out.";
            int stars = phase == Phase.Ended && !paused ? (pairs >= 10 ? 3 : pairs >= 5 ? 2 : pairs > 0 ? 1 : 0) : -1;
            var r = ArcUI.Result(Stage, kicker, title, stars, paused ? "teacup" : "thread", body, null, out card,
                paused ? new (string, System.Action, ArcUI.Look, string)[] { ("Resume play", () => SetPaused(false), ArcUI.Look.Sage, "play") }
                : phase == Phase.Ended ? new (string, System.Action, ArcUI.Look, string)[] { ("One more round", Begin, ArcUI.Look.Neon, "restart"), ("All games", BackToMenu, ArcUI.Look.Cream, "left") }
                : new (string, System.Action, ArcUI.Look, string)[] { ("Start rush", Begin, ArcUI.Look.Neon, "play") });
            ArcUI.Txt(r, "Click to match · Esc to pause", 19, ArcUI.Bold, ArcUI.A(ArcUI.InkSoft, 0.8f), TextAnchor.MiddleCenter, 0, r.sizeDelta.y - 144, r.sizeDelta.x, 30);
        }

        public override bool Escape()
        {
            if (phase == Phase.Playing) { SetPaused(!paused); return true; }
            return false;
        }

        public override string AutoPlay()
        {
            if (phase != Phase.Playing) Begin();
            int made = 0;
            for (int guard = 0; guard < 20; guard++)
            {
                var pair = live.GroupBy(f => f.item).FirstOrDefault(g => g.Count() >= 2);
                if (pair == null) break;
                var two = pair.Take(2).ToList();
                selection = -1; ChooseToken(two[0]); ChooseToken(two[1]); made++;
                if (made >= 5) break;
            }
            elapsed = GameSeconds; Tick(0.01f);
            return "matched " + made + " pairs and ran the clock out";
        }

        public static void Cover(RectTransform r, float w, float h)
        {
            ArcUI.Img(r, SidArcadeArt.Gradient(SidUI.Hex("#FF9DB8"), SidUI.Hex("#E8434F"), "rush-cover"), Color.white, 0, 0, w, h, false);
            var items = new[] { "thread_blue", "thread_pink", "thread_yellow", "thread_teal", "thread_blue", "thread_pink" };
            for (int i = 0; i < items.Length; i++)
            {
                float s = h * 0.42f, x = w * (0.12f + (i % 3) * 0.3f) + (i / 3) * w * 0.12f, y = h * (i < 3 ? 0.3f : 0.72f);
                var d = ArcUI.Img(r, SidUI.Circle, new Color(1, 0.98f, 0.94f, 0.95f), 0, 0, s, s); d.rectTransform.CC(x, y, s, s);
                ArcUI.Img(d.transform, SidArcadeArt.Notion(items[i]), Color.white, s * 0.1f, s * 0.1f, s * 0.8f, s * 0.8f);
            }
            ArcUI.Emoji(r, "stopwatch", w - h * 0.28f, h * 0.3f, h * 0.42f);
        }
    }
}
