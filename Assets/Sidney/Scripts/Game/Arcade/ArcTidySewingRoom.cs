using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace SidneyHarbor.Game
{
    /// <summary>The Tidy Sewing Room (StitchingGame "stitcher" pack): craft supplies tumble off Grandma Maple's shelf.
    /// Steer a basket with labelled pockets (mouse, A/D or the arrows) and catch each item in the right pocket; let
    /// everything else fall.  Five levels in one run: orders that change, two and three pockets, look-alikes, sorting
    /// by project and power-ups.  The simulation is the web game's catchEngine.js.</summary>
    public sealed class ArcTidySewingRoom : ArcGame
    {
        const string Game = "tidy-sewing-room";
        // ------------------------------------------------------------------ data (levels.js)
        sealed class Cat { public string name, shortName, art, hint; public Color color; }
        sealed class ItemT { public string name, art, tip; public Color? tint; }
        sealed class Level
        {
            public string id, title, icon, difficulty, blurb, twist; public int number, goal, hearts, switchEvery;
            public string[] pockets, clutter; public string[][] orders; public bool shuffle, guides, powerUps;
            public float[] speed, spawnEvery; public float wanted;
        }
        static Cat Ca(string name, string sh, string art, string col, string hint) => new Cat { name = name, shortName = sh, art = art, color = SidUI.Hex(col), hint = hint };
        static readonly Dictionary<string, Cat> Cats = new Dictionary<string, Cat>
        {
            { "threads", Ca("Threads & Yarn", "Threads", "thread", "#a6697a", "spools, yarn & floss") }, { "buttons", Ca("Buttons", "Buttons", "btn:#c9a27a", "#c07a5a", "round, with little holes") },
            { "fabric", Ca("Fabric Scraps", "Fabric", "sw:sage", "#7f936f", "squares of cloth") }, { "pins", Ca("Pins & Needles", "Pins", "pushpin", "#6f8497", "pointy things that pierce fabric") },
            { "cutting", Ca("Cutting Tools", "Cutting", "scissors", "#8b6f5a", "blades that snip & slice") }, { "ribbons", Ca("Ribbons & Trims", "Ribbons", "ribbon", "#c77d95", "decorative edgings & bows") },
            { "measure", Ca("Measure & Mark", "Measure", "ruler", "#c9a060", "rulers, gauges & chalk") }, { "knitting", Ca("Knitting Bag", "Knitting", "yarn", "#9a83a3", "wool worked on two needles") },
            { "embroidery", Ca("Embroidery Kit", "Embroidery", "blossom", "#c26f8f", "pictures stitched in a hoop") }, { "quilting", Ca("Quilting Box", "Quilting", "sw:gold", "#c9a060", "layers of patchwork") },
            { "mending", Ca("Mending Tin", "Mending", "bandage", "#6f8497", "fixing holes & worn patches") }, { "household", Ca("Household odds & ends", "Clutter", "tea", "#8d7f75", "not sewing supplies") },
        };
        static ItemT I(string name, string art, string tint = null, string tip = null) => new ItemT { name = name, art = art, tint = tint != null ? SidUI.Hex(tint) : (Color?)null, tip = tip };
        static readonly Dictionary<string, ItemT[]> Items = new Dictionary<string, ItemT[]>
        {
            { "threads", new[] { I("Spool of thread", "thread", "#f4d9d9"), I("Ball of yarn", "yarn", "#ece0f0"), I("Bobbin", "thread", "#e0e6ee", "A bobbin is a little spool of thread."), I("Embroidery floss", "thread", "#dfeee0"), I("Gold thread", "thread", "#f3e3b5", "It sparkles, but it's still thread.") } },
            { "buttons", new[] { I("Wooden button", "btn:#b98a5e"), I("Pearl button", "btn:#efe6d6"), I("Coat button", "btn:#6f8497"), I("Toggle button", "btn:#5f4636") } },
            { "fabric", new[] { I("Rose cotton", "sw:rose"), I("Blue gingham", "sw:blue"), I("Lavender check", "sw:lavender"), I("Terracotta print", "sw:terracotta") } },
            { "pins", new[] { I("Sewing needle", "needle"), I("Glass-head pins", "round_pushpin"), I("Quilting pin", "pushpin"), I("Tomato pincushion", "tomato", null, "That tomato is a pincushion full of pins, not a snack!") } },
            { "cutting", new[] { I("Fabric scissors", "scissors"), I("Rotary cutter", "wheel", null, "That wheel is a round blade for slicing fabric."), I("Pinking shears", "scissors", "#f3e3b5", "Pinking shears have zig-zag blades for cutting.") } },
            { "ribbons", new[] { I("Satin ribbon", "ribbon", "#f4dde3"), I("Ric-rac braid", "wavy", "#e5eddf", "Ric-rac is a wavy braid sewn on as decoration."), I("Bias binding", "reminder_ribbon", "#fbeee0"), I("Piping cord", "knot", "#efe3d2", "Piping looks like cord, but it's a decorative trim.") } },
            { "measure", new[] { I("Yardstick", "ruler"), I("Tailor's chalk", "crayon", null, "Chalk marks fabric; it measures and marks."), I("Hem gauge", "triangle_ruler") } },
            { "knitting", new[] { I("Knitting needles", "chopsticks", null, "Knitting needles have no eye; they loop wool into rows."), I("Chunky wool", "yarn", "#e6efe0"), I("Row counter", "abacus", null, "A row counter keeps count of knitted rows."), I("Mohair yarn", "yarn", "#efe0ea") } },
            { "embroidery", new[] { I("Embroidery hoop", "ring"), I("Skein of floss", "thread", "#f4d9e4", "Floss is fine thread for stitching pictures, too thin to knit."), I("Transfer pencil", "pencil", null, "A transfer pencil traces a design to embroider over."), I("Pattern booklet", "book") } },
            { "quilting", new[] { I("Cotton batting", "cloud", "#eef0f4", "Batting is the fluffy middle of a quilt."), I("Fat quarters", "sw:terracotta", null, "Fat quarters are pre-cut patchwork fabric."), I("Quilting ruler", "triangle_ruler") } },
            { "mending", new[] { I("Darning mushroom", "mushroom", null, "A darning mushroom goes inside a sock to fix holes."), I("Iron-on patch", "bandage"), I("Holey sock", "socks", null, "A holey sock is a mending job.") } },
            { "household", new[] { I("Teacup", "tea", null, "Grandma's teacup is definitely not sewing stuff!"), I("Biscuit", "cookie", null, "A biscuit! Tasty, but not sewing stuff."), I("Toy mouse", "mouse", null, "Mischief the cat's toy mouse doesn't belong in the basket!"), I("Reading glasses", "glasses", null, "Grandma's reading glasses aren't a sewing supply.") } },
        };
        static readonly Dictionary<string, (string name, string art, string blurb, float duration)> Powers = new Dictionary<string, (string, string, string, float)>
        { { "golden", ("Golden star", "star", "+50 points and a heart back", 0) }, { "slow", ("Hourglass", "hourglass", "everything falls slower for a bit", 6) }, { "wide", ("Big basket", "basket", "a wider basket for a bit", 8) } };

        static readonly Level[] Levels =
        {
            new Level { id = "thread-shower", number = 1, title = "Thread Shower", icon = "thread", difficulty = "Gentle", blurb = "Spools are tumbling off Grandma Maple's shelf! Catch every thread and yarn, and let everything else drop.", twist = "One pocket: catch threads, dodge the rest",
                pockets = new[] { "threads" }, clutter = new[] { "buttons", "household" }, goal = 10, hearts = 3, speed = new[] { 0.24f, 0.3f }, spawnEvery = new[] { 1.1f, 0.9f }, wanted = 0.6f, guides = true },
            new Level { id = "change-of-plans", number = 2, title = "Change of Plans", icon = "note", difficulty = "Easy", blurb = "Grandma keeps changing her mind. Every five catches she wants something new, so watch the order card!", twist = "The order changes every 5 catches",
                orders = new[] { new[] { "buttons" }, new[] { "pins" }, new[] { "fabric" } }, switchEvery = 5, clutter = new[] { "threads", "household" }, goal = 15, hearts = 3, speed = new[] { 0.26f, 0.33f }, spawnEvery = new[] { 1.0f, 0.85f }, wanted = 0.55f, guides = true },
            new Level { id = "two-pocket-basket", number = 3, title = "Two-Pocket Basket", icon = "ribbon", difficulty = "Trickier", blurb = "Your basket has two pockets now: threads on the left, ribbons on the right. They look awfully alike...", twist = "Two pockets, look-alikes, power-ups",
                pockets = new[] { "threads", "ribbons" }, clutter = new[] { "buttons", "pins", "household" }, goal = 16, hearts = 3, speed = new[] { 0.27f, 0.35f }, spawnEvery = new[] { 1.0f, 0.82f }, wanted = 0.65f, powerUps = true },
            new Level { id = "project-pockets", number = 4, title = "Project Pockets", icon = "yarn", difficulty = "Thoughtful", blurb = "New rule: sort by project, not by look. Knitting goes in one pocket and embroidery in the other.", twist = "Sort by project, not by look",
                pockets = new[] { "knitting", "embroidery" }, clutter = new[] { "quilting", "mending", "household" }, goal = 16, hearts = 3, speed = new[] { 0.28f, 0.36f }, spawnEvery = new[] { 0.95f, 0.8f }, wanted = 0.65f, guides = true, powerUps = true },
            new Level { id = "grand-tidy-up", number = 5, title = "The Grand Tidy-up", icon = "sparkles", difficulty = "Challenging", blurb = "Three pockets and the fastest shower yet. Every six catches Grandma rearranges your basket, so keep an eye on the labels!", twist = "Three pockets that get rearranged",
                pockets = new[] { "threads", "ribbons", "cutting" }, shuffle = true, switchEvery = 6, clutter = new[] { "buttons", "pins", "measure", "household" }, goal = 20, hearts = 4, speed = new[] { 0.3f, 0.4f }, spawnEvery = new[] { 0.92f, 0.75f }, wanted = 0.7f, powerUps = true },
        };
        static readonly (float min, string title, string emoji, string note)[] Ranks =
        {
            (0.9f, "Master Organiser", "cabinet", "Lightning hands and a sharp eye. Grandma Maple's shelf has never been tidier."),
            (0.7f, "Tidy Tailor", "basket", "Quick catches and clever sorting. Grandma Maple's studio has never looked better."),
            (0.45f, "Handy Helper", "thread", "You caught the tricky ones. Another round and those pockets will be spotless."),
            (0f, "Budding Sorter", "yarn", "Every tidy studio starts with one basket. Try again and see how many stars you can catch."),
        };

        // ------------------------------------------------------------------ the engine (catchEngine.js)
        const float RimY = 0.83f, SpawnY = -0.08f, ExitY = 1.08f, Edge = 0.07f, Tolerance = 0.025f, KeySpeed = 1.35f, PointerSpeed = 3.4f, SwitchCalm = 1.8f;
        sealed class Falling { public int id; public float x, y, rot, spin; public string category, power; public ItemT item; public RectTransform rt; }
        sealed class Engine
        {
            public Level level; public float time, spawnTimer = 0.5f, lastX = 0.5f, powerReadyAt = 6, calmUntil, slowUntil, wideUntil; public string lastName;
            public string[] pockets; public int orderIndex, nextId = 1, sinceWanted, sinceSwitch, switches, hearts, heartsLost, correct, wrongPocket, clutterCaught, missed, dodged, powerUps, score, combo, bestCombo;
            public bool switchPending; public float basketX = 0.5f; public string done;
            public List<Falling> items = new List<Falling>();
            public List<(string item, string pocket)> mistakes = new List<(string, string)>();
        }
        Engine eng;
        float BasketWidth => (0.06f + 0.12f * eng.pockets.Length) * (eng.time < eng.wideUntil ? 1.35f : 1);
        (float min, float max) BasketRange() { float w = BasketWidth, over = w - w / eng.pockets.Length; return (w / 2 - over, 1 - w / 2 + over); }
        IEnumerable<string> LevelCategories(Level l) => (l.orders != null ? l.orders.SelectMany(o => o) : l.pockets).Concat(l.clutter).Distinct();
        static T Pick<T>(IList<T> list) => list[UnityEngine.Random.Range(0, list.Count)];

        void Step(float dt, int keys, float? pointerX)
        {
            if (eng.done != null) return;
            var lv = eng.level; eng.time += dt;
            // the basket
            var (min, max) = BasketRange(); float target = eng.basketX;
            if (keys != 0) target += keys * KeySpeed * dt;
            else if (pointerX.HasValue) { float goal = min + Mathf.Clamp01(pointerX.Value) * (max - min), stepMax = PointerSpeed * dt; target += Mathf.Clamp(goal - eng.basketX, -stepMax, stepMax); }
            eng.basketX = Mathf.Clamp(target, min, max);
            float progress = Mathf.Min(1, eng.correct / (float)lv.goal);
            bool slow = eng.time < eng.slowUntil;
            float speed = Mathf.Lerp(lv.speed[0], lv.speed[1], progress) * (slow ? 0.5f : 1);
            if (eng.time >= eng.calmUntil)
            {
                eng.spawnTimer -= dt * (slow ? 0.5f : 1);
                if (eng.spawnTimer <= 0) { Spawn(); eng.spawnTimer += Mathf.Lerp(lv.spawnEvery[0], lv.spawnEvery[1], progress); }
            }
            float width = BasketWidth, left = eng.basketX - width / 2;
            var kept = new List<Falling>();
            foreach (var it in eng.items)
            {
                if (eng.done != null) { kept.Add(it); continue; }
                float prevY = it.y; it.y += speed * dt; it.rot += it.spin * dt;
                if (prevY < RimY && it.y >= RimY && it.x >= left - Tolerance && it.x <= left + width + Tolerance)
                {
                    if (it.power != null) ApplyPower(it);
                    else Catch(it, Mathf.Clamp(Mathf.FloorToInt((it.x - left) / width * eng.pockets.Length), 0, eng.pockets.Length - 1));
                    Gone(it, true);
                    continue;
                }
                if (it.y > ExitY) { Exit(it); Gone(it, false); continue; }
                kept.Add(it);
            }
            eng.items = kept;
            if (eng.switchPending && eng.done == null) SwitchPockets();
        }

        void Spawn()
        {
            var lv = eng.level; float x = 0.5f;
            for (int a = 0; a < 8; a++) { x = Edge + UnityEngine.Random.value * (1 - 2 * Edge); if (Mathf.Abs(x - eng.lastX) > 0.2f) break; }
            eng.lastX = x;
            var f = new Falling { id = eng.nextId++, x = x, y = SpawnY, rot = UnityEngine.Random.value * 30 - 15, spin = (UnityEngine.Random.value - 0.5f) * 70 };
            bool powerReady = lv.powerUps && eng.time >= eng.powerReadyAt && !eng.items.Any(i => i.power != null);
            if (powerReady && UnityEngine.Random.value < 0.12f)
            {
                f.power = Pick(Powers.Keys.ToList()); f.spin = 0; eng.powerReadyAt = eng.time + 9;
                eng.items.Add(f); MakeView(f); return;
            }
            bool wanted = eng.sinceWanted >= 2 || UnityEngine.Random.value < lv.wanted;
            eng.sinceWanted = wanted ? 0 : eng.sinceWanted + 1;
            var cats = wanted ? eng.pockets.ToList() : LevelCategories(lv).Where(c => !eng.pockets.Contains(c)).ToList();
            f.category = Pick(cats);
            var choices = Items[f.category].Where(i => i.name != eng.lastName).ToList();
            f.item = Pick(choices.Count > 0 ? choices : Items[f.category].ToList());
            eng.lastName = f.item.name;
            eng.items.Add(f); MakeView(f);
        }

        void Catch(Falling it, int pocketIndex)
        {
            string pocket = eng.pockets[pocketIndex];
            if (it.category == pocket)
            {
                eng.correct++; eng.combo++; eng.bestCombo = Mathf.Max(eng.bestCombo, eng.combo);
                int mult = Mathf.Min(4, 1 + eng.combo / 5), pts = 10 * mult;
                eng.score += pts; eng.sinceSwitch++;
                Progress();
                Sfx("ui_chime", 0.55f);
                FloatText("+" + pts + (mult > 1 ? " x" + mult : ""), it.x, ArcUI.Good);
                if (eng.correct >= eng.level.goal) { eng.done = "won"; Later(0.4f, EndLevel); }
                else if (eng.level.switchEvery > 0 && eng.sinceSwitch >= eng.level.switchEvery) eng.switchPending = true;
                return;
            }
            bool wrongPocket = eng.pockets.Contains(it.category);
            if (wrongPocket) eng.wrongPocket++; else eng.clutterCaught++;
            eng.combo = 0; eng.hearts--; eng.heartsLost++;
            if (eng.mistakes.Count < 60) eng.mistakes.Add((it.item.name, pocket));
            Sfx("ui_error", 0.55f);
            ArcFx.Shake(basket, 0.35f);
            string msg = wrongPocket ? (it.item.tip != null ? it.item.tip + " " : "") + it.item.name + " goes in the " + Cats[it.category].shortName + " pocket, not " + Cats[pocket].shortName + "."
                : it.category == "household" ? it.item.tip : (it.item.tip ?? it.item.name + " belongs with " + Cats[it.category].name + ".") + " It's not on this order.";
            toast.Show(msg, ArcUI.Bad, 2.6f);
            if (eng.hearts <= 0) { eng.done = "lost"; Later(0.5f, EndLevel); }
        }

        void ApplyPower(Falling it)
        {
            eng.powerUps++;
            if (it.power == "golden") { eng.score += 50; eng.hearts = Mathf.Min(eng.level.hearts, eng.hearts + 1); }
            if (it.power == "slow") eng.slowUntil = eng.time + Powers["slow"].duration;
            if (it.power == "wide") eng.wideUntil = eng.time + Powers["wide"].duration;
            Sfx("success", 0.5f);
            toast.Show(Powers[it.power].name + ": " + Powers[it.power].blurb, ArcUI.Hint, 2f);
        }

        void Exit(Falling it)
        {
            if (it.power != null) return;
            if (eng.pockets.Contains(it.category)) { eng.missed++; eng.combo = 0; } else eng.dodged++;
        }

        void SwitchPockets()
        {
            var lv = eng.level; eng.switchPending = false; eng.sinceSwitch = 0; eng.switches++;
            foreach (var it in eng.items.Where(i => i.power == null).ToList()) Gone(it, false);
            eng.items = eng.items.Where(i => i.power != null).ToList();
            if (lv.orders != null) { eng.orderIndex = (eng.orderIndex + 1) % lv.orders.Length; eng.pockets = lv.orders[eng.orderIndex].ToArray(); }
            else if (eng.pockets.Length > 1)
            {
                string before = string.Join(",", eng.pockets);
                for (int a = 0; a < 20 && string.Join(",", eng.pockets) == before; a++) eng.pockets = eng.pockets.OrderBy(_ => UnityEngine.Random.value).ToArray();
            }
            eng.calmUntil = eng.time + SwitchCalm; eng.spawnTimer = 0.3f;
            Sfx("ui_open", 0.6f);
            Banner(lv.orders != null ? "New order! Now catch " + Cats[eng.pockets[0]].shortName : "Pockets rearranged! Check the labels");
            BuildBasket();
        }

        float Accuracy() { int bad = eng.wrongPocket + eng.clutterCaught + eng.missed, tot = eng.correct + bad; return tot > 0 ? eng.correct / (float)tot : 1; }

        // ================================================================== screens
        int levelIndex; enum Phase { Menu, Ready, Countdown, Playing, Over }
        Phase phase; float countdown; bool paused;
        readonly List<(int level, int stars, int score, float accuracy)> runResults = new List<(int, int, int, float)>();
        readonly List<(string item, string pocket)> runMistakes = new List<(string, string)>();
        RectTransform field, itemsLayer, basket; Text heartsT, scoreT, comboT, countT, orderT, bannerT; Image goalBar;
        ArcToast toast; GameObject pauseCard, helpCard;
        const float FieldW = 1760, FieldH = 760;

        public override void Build() { Menu(); }

        void Menu()
        {
            ClearStage(); phase = Phase.Menu; eng = null;
            Backdrop(SidUI.Hex("#FBF4FF"), SidUI.Hex("#E7D9F2"));
            ArcUI.TitleScreen(Stage, "The Tidy Sewing Room", "Catch the falling notions in the right pockets.", out var hero, out var content, ShowHelp);
            ArcUI.Emoji(hero, "basket", 380, 210, 170);
            var art = new[] { "thread", "scissors", "ribbon", "yarn", "tea" };
            for (int i = 0; i < art.Length; i++) { var e = ArcUI.Emoji(hero, art[i], 140 + i * 120, 60 + (i % 2) * 40, 70); e.transform.localRotation = Quaternion.Euler(0, 0, i * 17 - 30); ArcFx.Bob(e, 8, 0.5f + i * 0.1f); }
            for (int i = 0; i < Levels.Length; i++)
            {
                var l = Levels[i]; int best = SidArcadeRecords.Int(Game, "stars-" + l.id);
                var card = ArcUI.Panel(content, ArcUI.Card, i * 222, 0, 206, 150, SidUI.RoundLg, "Level " + l.number);
                var o = card.gameObject.AddComponent<Outline>(); o.effectColor = ArcUI.Line; o.effectDistance = new Vector2(1.5f, -1.5f);
                ArcUI.Emoji(card.transform, l.icon, 40, 40, 50);
                ArcUI.Txt(card.transform, l.number.ToString(), 34, ArcUI.Display, ArcUI.Violet, TextAnchor.MiddleRight, 100, 10, 90, 50);
                ArcUI.Fit(ArcUI.Txt(card.transform, l.title, 20, ArcUI.Heavy, ArcUI.Ink, TextAnchor.MiddleLeft, 14, 72, 180, 30), 12);
                ArcUI.Stars(card.transform, best, 3, 103, 124, 26);
            }
            ArcUI.Btn(content, "Start the tidy-up", StartRun, ArcUI.Look.Neon, 300, 186, 500, 96, 34, "play");
            ArcUI.Txt(content, "Move the basket with the mouse, or A/D and the arrow keys.", 22, ArcUI.Bold, ArcUI.InkSoft, TextAnchor.MiddleCenter, 0, 296, 1100, 36);
        }

        void ShowHelp()
        {
            if (helpCard) UnityEngine.Object.Destroy(helpCard);
            helpCard = ArcUI.Help(Stage, "How to play", new[] { ("basket", "Move the basket with the mouse, or A/D and the arrows"), ("thread", "Catch each item in its matching pocket"), ("tea", "Let clutter fall: it costs a heart"), ("note", "Watch for new orders and rearranged pockets"), ("star", "Golden stars, hourglasses and big baskets help") },
                () => { if (helpCard) UnityEngine.Object.Destroy(helpCard); });
            Push(helpCard);
        }

        void StartRun() { runResults.Clear(); runMistakes.Clear(); levelIndex = 0; Ready(); }

        void Ready()
        {
            var lv = Levels[levelIndex];
            eng = new Engine { level = lv, pockets = (lv.orders != null ? lv.orders[0] : lv.pockets).ToArray(), hearts = lv.hearts };
            phase = Phase.Ready; paused = false;
            BuildPlay();
            float w = 860;
            var card = ArcUI.Modal(Stage, w, 640, out var root, null, "Ready");
            Push(root, false);
            ArcUI.Emoji(card, lv.icon, w / 2, 80, 90);
            ArcUI.Txt(card, "LEVEL " + lv.number + " · " + lv.difficulty.ToUpperInvariant(), 20, ArcUI.Heavy, ArcUI.Violet, TextAnchor.MiddleCenter, 40, 130, w - 80, 30);
            ArcUI.Txt(card, lv.title, 50, ArcUI.Display, ArcUI.Ink, TextAnchor.MiddleCenter, 40, 160, w - 80, 66);
            ArcUI.Txt(card, lv.blurb, 24, ArcUI.Body, ArcUI.InkSoft, TextAnchor.UpperCenter, 60, 236, w - 120, 100);
            var tw = ArcUI.Panel(card, SidUI.Hex("#F4EDFF"), 120, 344, w - 240, 54, SidUI.Pill, "Twist");
            ArcUI.Txt(tw.transform, lv.twist, 23, ArcUI.Heavy, SidUI.Hex("#5B3BA8"), TextAnchor.MiddleCenter, 0, 0, w - 240, 54);
            var pk = eng.pockets; float pw = 200, px = (w - pk.Length * (pw + 16) + 16) / 2;
            for (int i = 0; i < pk.Length; i++)
            {
                var p = ArcUI.Panel(card, Cats[pk[i]].color, px + i * (pw + 16), 414, pw, 100, SidUI.RoundLg, "Pocket");
                Art(p.transform, Cats[pk[i]].art, 50, 50, 60, null);
                ArcUI.Fit(ArcUI.Txt(p.transform, Cats[pk[i]].shortName, 22, ArcUI.Heavy, Color.white, TextAnchor.MiddleLeft, 88, 0, pw - 96, 100), 12);
            }
            ArcUI.Txt(card, "Catch " + lv.goal + " · " + lv.hearts + " hearts", 22, ArcUI.Bold, ArcUI.InkSoft, TextAnchor.MiddleCenter, 40, 520, w - 80, 30);
            ArcUI.Btn(card, "Start", () => { UnityEngine.Object.Destroy(root); phase = Phase.Countdown; countdown = 3; Sfx("coin", 0.5f); }, ArcUI.Look.Neon, w / 2 - 160, 556, 320, 70, 28, "play");
        }

        void BuildPlay()
        {
            ClearStage();
            Backdrop(SidUI.Hex("#FBF4FF"), SidUI.Hex("#E7D9F2"));
            var hud = ArcUI.Hud(Stage);
            ArcUI.Badge(hud, eng.level.icon, "Level " + eng.level.number + " · " + eng.level.title, 16, 14, 420);
            goalBar = ArcUI.Bar(hud, 460, 31, 300, 22, ArcUI.Good);
            countT = ArcUI.Txt(hud, "", 22, ArcUI.Heavy, ArcUI.Ink, TextAnchor.MiddleLeft, 776, 0, 140, 84);
            heartsT = ArcUI.Chip(hud, "heart", "", 930, 14, 150, 56, ArcUI.Bad);
            scoreT = ArcUI.Chip(hud, "star", "", 1096, 14, 190, 56);
            comboT = ArcUI.Txt(hud, "", 24, ArcUI.Display, ArcUI.Neon, TextAnchor.MiddleLeft, 1300, 0, 200, 84);
            ArcUI.Btn(hud, null, () => SetPaused(true), ArcUI.Look.Cream, ArcGame.W - 170, 12, 110, 60, 22, "pause");
            // the room
            var bg = ArcUI.Panel(Stage, SidUI.Hex("#F6EEDC"), 40, 104, FieldW, FieldH + 30, SidUI.RoundLg, "Room");
            var wall = ArcUI.Img(bg.transform, SidArcadeArt.FabricSprite("tidy-wall", SidUI.Hex("#F3E6D2"), "stripe", new Color(1, 1, 1, 0.35f), new Color(0.8f, 0.68f, 0.55f, 0.18f)), Color.white, 0, 0, FieldW, FieldH + 30, false);
            wall.type = Image.Type.Tiled; wall.pixelsPerUnitMultiplier = 0.6f;
            ArcUI.Panel(bg.transform, SidUI.Hex("#9A6E40"), 0, 20, FieldW, 26, SidUI.Round, "Shelf");
            field = ArcUI.Box(bg.transform, "Field", 0, 0, FieldW, FieldH + 30);
            field.gameObject.AddComponent<RectMask2D>();
            var hit = field.gameObject.AddComponent<Image>(); hit.color = new Color(0, 0, 0, 0);
            itemsLayer = ArcUI.Box(field, "Items", 0, 0, FieldW, FieldH);
            orderT = null;
            if (eng.level.orders != null)
            {
                var order = ArcUI.Panel(Stage, Color.white, 60, 150, 330, 70, SidUI.RoundLg, "Order card");
                var oo = order.gameObject.AddComponent<Outline>(); oo.effectColor = ArcUI.Line; oo.effectDistance = new Vector2(2, -2);
                orderT = ArcUI.Txt(order.transform, "", 23, ArcUI.Heavy, ArcUI.Ink, TextAnchor.MiddleLeft, 20, 0, 300, 70);
            }
            bannerT = ArcUI.Txt(Stage, "", 40, ArcUI.Display, ArcUI.Violet, TextAnchor.MiddleCenter, 0, 380, ArcGame.W, 80, "Banner");
            BuildBasket();
            toast = new ArcToast(Stage, 290);
            RefreshHud();
        }

        void BuildBasket()
        {
            if (basket) UnityEngine.Object.Destroy(basket.gameObject);
            float w = BasketWidth * FieldW;
            basket = ArcUI.Box(field, "Basket", 0, 0, w, 150);
            basket.anchorMin = basket.anchorMax = new Vector2(0, 1); basket.pivot = new Vector2(0.5f, 1);
            ArcUI.Panel(basket, SidUI.Hex("#B98A5E"), 0, 6, w, 120, SidUI.RoundLg, "Wicker");
            var weave = ArcUI.Img(basket, SidArcadeArt.FabricSprite("wicker", SidUI.Hex("#C99A62"), "weave", new Color(0.55f, 0.38f, 0.2f, 0.35f), new Color(0, 0, 0, 0)), Color.white, 8, 14, w - 16, 104, false);
            weave.type = Image.Type.Tiled;
            float pw = (w - 16) / eng.pockets.Length;
            for (int i = 0; i < eng.pockets.Length; i++)
            {
                var c = Cats[eng.pockets[i]];
                var p = ArcUI.Panel(basket, ArcUI.A(c.color, 0.92f), 8 + i * pw + 4, 0, pw - 8, 74, SidUI.RoundLg, "Pocket " + c.shortName);
                Art(p.transform, c.art, 38, 37, 52, null);
                ArcUI.Fit(ArcUI.Txt(p.transform, c.shortName, 22, ArcUI.Heavy, Color.white, TextAnchor.MiddleLeft, 70, 0, pw - 84, 74), 12);
                if (eng.level.guides) ArcUI.Fit(ArcUI.Txt(basket, c.hint, 17, ArcUI.Bold, ArcUI.InkSoft, TextAnchor.MiddleCenter, 8 + i * pw, 126, pw, 24), 11);
            }
            PlaceBasket();
            if (orderT) orderT.text = "Grandma wants: " + Cats[eng.pockets[0]].name;
        }

        void PlaceBasket() { if (basket) basket.anchoredPosition = new Vector2(eng.basketX * FieldW, -(RimY * FieldH - 6)); }

        /// <summary>Draws an item, category or power-up picture: an emoji, a drawn sewing button or a fabric swatch.</summary>
        static void Art(Transform parent, string art, float cx, float cy, float size, Color? tint)
        {
            if (tint.HasValue) { var t = ArcUI.Img(parent, SidUI.Circle, tint.Value, 0, 0, size * 1.15f, size * 1.15f); t.rectTransform.CC(cx, cy, size * 1.15f, size * 1.15f); }
            if (art.StartsWith("btn:")) { var b = ArcUI.Img(parent, SidArcadeArt.SewingButton(SidUI.Hex(art.Substring(4))), Color.white, 0, 0, size, size); b.rectTransform.CC(cx, cy, size, size); }
            else if (art.StartsWith("sw:"))
            {
                var sw = ArcUI.Img(parent, ArcPatchworkRules.Fabric(art.Substring(3)), Color.white, 0, 0, size * 0.8f, size * 0.8f, false); sw.type = Image.Type.Tiled; sw.pixelsPerUnitMultiplier = 2f;
                sw.rectTransform.CC(cx, cy, size * 0.8f, size * 0.8f); sw.rectTransform.localRotation = Quaternion.Euler(0, 0, 8);
                var o = sw.gameObject.AddComponent<Outline>(); o.effectColor = new Color(1, 1, 1, 0.8f); o.effectDistance = new Vector2(2, -2);
            }
            else ArcUI.Emoji(parent, art, cx, cy, size);
        }

        void MakeView(Falling f)
        {
            float s = 100;
            f.rt = ArcUI.Box(itemsLayer, "Falling", 0, 0, s, s);
            f.rt.anchorMin = f.rt.anchorMax = new Vector2(0, 1); f.rt.pivot = new Vector2(0.5f, 0.5f);
            if (f.power != null) { var g = ArcUI.Img(f.rt, SidArcadeArt.Glow(), ArcUI.A(ArcUI.Gold, 0.8f), -30, -30, s + 60, s + 60, false); ArcFx.Pulse(g, 0.15f, 7); Art(f.rt, Powers[f.power].art, s / 2, s / 2, s * 0.85f, null); }
            else Art(f.rt, f.item.art, s / 2, s / 2, s * 0.78f, f.item.tint);
            Place(f);
        }

        void Place(Falling f) { if (!f.rt) return; f.rt.anchoredPosition = new Vector2(f.x * FieldW, -f.y * FieldH); f.rt.localRotation = Quaternion.Euler(0, 0, -f.rot); }

        void Gone(Falling f, bool caught)
        {
            if (!f.rt) return;
            var fx = ArcFx.Life(f.rt, caught ? 0.18f : 0.01f, caught ? 0.18f : 0.01f);
            f.rt = null;
        }

        void FloatText(string text, float x, Color c)
        {
            var t = ArcUI.Txt(field, text, 36, ArcUI.Display, c, TextAnchor.MiddleCenter, 0, 0, 200, 50, "Points");
            t.rectTransform.CC(x * FieldW, RimY * FieldH - 100, 200, 50);
            var o = t.gameObject.AddComponent<Outline>(); o.effectColor = Color.white; o.effectDistance = new Vector2(2, -2);
            var fx = ArcFx.Life(t, 0.8f, 0.4f); fx.drift = new Vector2(0, 80);
        }

        void Banner(string text)
        {
            bannerT.text = text;
            var g = bannerT.GetComponent<CanvasGroup>() ?? bannerT.gameObject.AddComponent<CanvasGroup>(); g.alpha = 1;
            ArcFx.Pop(bannerT, 0.3f);
            Later(1.8f, () => { if (bannerT) bannerT.text = ""; });
        }

        void RefreshHud()
        {
            if (eng == null || !heartsT) return;
            heartsT.text = Mathf.Max(0, eng.hearts) + " / " + eng.level.hearts;
            scoreT.text = eng.score.ToString();
            comboT.text = eng.combo >= 5 ? "x" + Mathf.Min(4, 1 + eng.combo / 5) + " combo" : "";
            countT.text = eng.correct + " / " + eng.level.goal;
            ArcUI.SetBar(goalBar, eng.correct / (float)eng.level.goal);
        }

        void EndLevel()
        {
            if (phase != Phase.Playing) return;
            phase = Phase.Over;
            bool won = eng.done == "won";
            float acc = Accuracy();
            int stars = !won ? 0 : acc >= 0.9f ? 3 : acc >= 0.7f ? 2 : 1;
            runMistakes.AddRange(eng.mistakes);
            var lv = eng.level;
            if (won)
            {
                runResults.Add((lv.number, stars, eng.score, acc));
                SidArcadeRecords.Best(Game, "stars-" + lv.id, stars);
                ArcUI.Confetti(Stage);
                ArcUI.Result(Stage, "Level " + lv.number + " · " + lv.title, stars == 3 ? "Spotless!" : stars == 2 ? "Nicely sorted!" : "All caught!", stars, null, null,
                    new[] { ("check", "Caught", eng.correct.ToString()), ("target", "Accuracy", Mathf.RoundToInt(acc * 100) + "%"), ("star", "Score", eng.score.ToString()), ("sparkles", "Best combo", eng.bestCombo.ToString()) }, out var r,
                    (levelIndex < Levels.Length - 1 ? "Next level" : "See results", NextLevel, ArcUI.Look.Neon, "right"));
                Push(r, false);
            }
            else
            {
                Sfx("ui_error", 0.6f);
                ArcUI.Result(Stage, "Level " + lv.number + " · " + lv.title, "Out of hearts", -1, "socks", "Wrong catches cost a heart. Watch the pocket labels and let clutter drop.",
                    new[] { ("check", "Caught", eng.correct + " / " + lv.goal), ("target", "Accuracy", Mathf.RoundToInt(acc * 100) + "%") }, out var r,
                    ("Try again", Ready, ArcUI.Look.Sage, "restart"), ("Menu", Menu, ArcUI.Look.Cream, "menu"));
                Push(r, false);
            }
        }

        void NextLevel()
        {
            if (levelIndex < Levels.Length - 1) { levelIndex++; Sfx("paper", 0.5f); Ready(); return; }
            // the whole run
            Complete();
            int stars = runResults.Sum(r => r.stars), max = Levels.Length * 3, score = runResults.Sum(r => r.score);
            float share = stars / (float)max;
            int runStars = share >= 0.9f ? 3 : share >= 0.6f ? 2 : share > 0 ? 1 : 0;
            var rank = Ranks.First(r => share >= r.min);
            int best = SidArcadeRecords.Int(Game, "best-score");
            bool newBest = score > best && best > 0; SidArcadeRecords.Best(Game, "best-score", score);
            var mixups = runMistakes.GroupBy(m => m.item + " → " + Cats[m.pocket].shortName + " pocket").OrderByDescending(g => g.Count()).Take(3).ToList();
            ClearStage(); Backdrop(SidUI.Hex("#FBF4FF"), SidUI.Hex("#E7D9F2"));
            phase = Phase.Menu; eng = null;
            ArcUI.Confetti(Stage);
            ArcUI.ResultEx(Stage, "Studio tidied" + (newBest ? " · New best score!" : ""), rank.title, runStars, rank.emoji, rank.note,
                new[] { ("star", "Score", score.ToString()), ("sparkles", "Stars", stars + " / " + max), ("target", "Accuracy", Mathf.RoundToInt(runResults.Average(r => r.accuracy) * 100) + "%") },
                mixups.Count > 0 ? 50 + mixups.Count * 36 : 0, (c, y) =>
                {
                    if (mixups.Count == 0) return;
                    ArcUI.Txt(c, "Tricky ones", 22, ArcUI.Heavy, ArcUI.InkSoft, TextAnchor.MiddleCenter, 40, y, c.sizeDelta.x - 80, 34);
                    for (int i = 0; i < mixups.Count; i++) ArcUI.Txt(c, mixups[i].Key + (mixups[i].Count() > 1 ? "  x" + mixups[i].Count() : ""), 21, ArcUI.Bold, ArcUI.Ink, TextAnchor.MiddleCenter, 40, y + 38 + i * 36, c.sizeDelta.x - 80, 34);
                }, out var root,
                ("Play again", StartRun, ArcUI.Look.Neon, "restart"), ("Menu", Menu, ArcUI.Look.Cream, "menu"));
            Push(root, false);
        }

        void SetPaused(bool p)
        {
            if (phase != Phase.Playing && phase != Phase.Countdown) return;
            paused = p;
            if (pauseCard) UnityEngine.Object.Destroy(pauseCard);
            if (p) { pauseCard = ArcUI.Pause(Stage, () => SetPaused(false), Ready, ShowHelp, Menu); Sfx("ui_open", 0.5f); }
        }

        public override void Tick(float dt)
        {
            if (eng == null || paused || (helpCard && helpCard.activeInHierarchy)) return;
            if (phase == Phase.Countdown)
            {
                int before = Mathf.CeilToInt(countdown);
                countdown -= dt;
                int now = Mathf.CeilToInt(countdown);
                if (now != before || bannerT.text == "") { bannerT.text = now > 0 ? now.ToString() : "Go!"; ArcFx.Pop(bannerT, 0.25f); Sfx(now > 0 ? "tick" : SidAudio.Done, 0.6f); }
                if (countdown <= 0) { phase = Phase.Playing; Later(0.6f, () => { if (bannerT && bannerT.text == "Go!") bannerT.text = ""; }); }
                return;
            }
            if (phase != Phase.Playing || eng.done != null) return;
            int keys = (Input.GetKey(KeyCode.LeftArrow) || Input.GetKey(KeyCode.A) ? -1 : 0) + (Input.GetKey(KeyCode.RightArrow) || Input.GetKey(KeyCode.D) ? 1 : 0);
            float? px = null;
            var ptr = field.GetComponent<ArcPointer>() ?? ArcPointer.On(field.GetComponent<Image>());
            var uv = ptr.MouseUV();
            if (uv.x >= -0.05f && uv.x <= 1.05f && uv.y >= -0.1f && uv.y <= 1.1f && (Input.GetAxis("Mouse X") != 0 || mouseActive)) { px = uv.x; mouseActive = true; }
            if (keys != 0) mouseActive = false;
            Step(Mathf.Min(dt, 0.05f), keys, px);
            foreach (var f in eng.items) Place(f);
            PlaceBasket();
            RefreshHud();
        }
        bool mouseActive;

        public override bool Escape()
        {
            if (helpCard) { UnityEngine.Object.Destroy(helpCard); helpCard = null; return true; }
            if (paused) { SetPaused(false); return true; }
            if (phase == Phase.Playing || phase == Phase.Countdown) { SetPaused(true); return true; }
            return false;
        }

        public override string AutoPlay()
        {
            if (eng == null) { StartRun(); }
            CloseOverlays(); phase = Phase.Playing; countdown = 0;
            // a perfect sorter: put the right pocket under every wanted item, step the world until the level ends
            for (int frame = 0; frame < 6000 && eng.done == null; frame++)
            {
                var next = eng.items.Where(i => i.y < RimY && (i.power != null || eng.pockets.Contains(i.category))).OrderByDescending(i => i.y).FirstOrDefault();
                float? px = null;
                if (next != null)
                {
                    int pi = next.power != null ? 0 : Array.IndexOf(eng.pockets, next.category);
                    float w = BasketWidth, centre = next.x - (-w / 2 + (pi + 0.5f) * w / eng.pockets.Length);
                    var (min, max) = BasketRange(); px = Mathf.InverseLerp(min, max, centre);
                }
                Step(1 / 30f, 0, px);
            }
            RefreshHud(); PlaceBasket();
            return "level " + eng.level.number + " " + (eng.done ?? "running") + " with " + eng.correct + " caught";
        }

        public static void Cover(RectTransform r, float w, float h)
        {
            ArcUI.Img(r, SidArcadeArt.Gradient(SidUI.Hex("#E4D5FF"), SidUI.Hex("#7C5BD6"), "tidy-cover"), Color.white, 0, 0, w, h, false);
            ArcUI.Emoji(r, "basket", w / 2, h * 0.72f, h * 0.5f);
            var art = new[] { "thread", "scissors", "ribbon", "yarn" };
            for (int i = 0; i < art.Length; i++) { var e = ArcUI.Emoji(r, art[i], w * (0.18f + i * 0.21f), h * (0.22f + (i % 2) * 0.12f), h * 0.3f); e.transform.localRotation = Quaternion.Euler(0, 0, i * 25 - 30); }
        }
    }
}
