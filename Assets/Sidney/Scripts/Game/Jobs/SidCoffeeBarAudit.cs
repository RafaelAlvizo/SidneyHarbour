using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace SidneyHarbor.Game
{
    /// <summary>Opt-in coffee bar check (-sidneyCoffeeBarAudit [dir]) in the real game: a new adventure walks into Morning
    /// Tide and starts the barista shift; the bar opens with Rosa's welcome card; the first customer asks for a cup of
    /// coffee and the tutorial (Rosa's tip and the hand) shows each new step; a wrong item is refused with a hint; each of
    /// the three drinks is made with pointer presses that go through the EventSystem (drags, plain clicks, a held jug),
    /// pays the cashier job once and counts a coffee served; idling makes the next item glow, then the hand show the move;
    /// a mug dropped in the wrong place goes back; a coffee with a croissant plates the pastry before serving; a pastry
    /// alone is one click (the wrong pastry is refused by name); each order pays the job plus a tip by its stars; a long
    /// wait and extra-hot milk each cost a star (and some of the tip); Exit offers a break (E at the register
    /// opens the bar again) or the end of the shift.  Screenshots and checks.txt go to the folder given (default
    /// LocalToolData/CoffeeBarAudit).</summary>
    public sealed class SidCoffeeBarAudit : MonoBehaviour
    {
        readonly List<string> results = new List<string>();
        string folder;
        int failures, errors;
        bool lastHot;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (Environment.GetCommandLineArgs().Contains("-sidneyCoffeeBarAudit") && !FindAnyObjectByType<SidCoffeeBarAudit>())
                new GameObject("Coffee bar audit").AddComponent<SidCoffeeBarAudit>();
        }

        void Awake()
        {
            var args = Environment.GetCommandLineArgs();
            int i = Array.IndexOf(args, "-sidneyCoffeeBarAudit");
            folder = i >= 0 && i + 1 < args.Length && !args[i + 1].StartsWith("-") ? args[i + 1]
                : Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "..", "LocalToolData", "CoffeeBarAudit"));
            Directory.CreateDirectory(folder);
            Application.logMessageReceived += (message, stack, type) => { if (type == LogType.Error || type == LogType.Exception) { errors++; results.Add("ERROR " + message + " " + stack.Split('\n').FirstOrDefault()); } };
            StartCoroutine(Run());
        }

        void Check(bool ok, string name)
        {
            results.Add((ok ? "PASS " : "FAIL ") + name);
            if (!ok) failures++;
            File.WriteAllLines(Path.Combine(folder, "checks.txt"), results);
        }
        void Info(string s) { results.Add("INFO " + s); File.WriteAllLines(Path.Combine(folder, "checks.txt"), results); }

        IEnumerator Capture(string name, float delay = 0.4f)
        {
            yield return new WaitForSecondsRealtime(delay);
            yield return new WaitForEndOfFrame();
            var shot = ScreenCapture.CaptureScreenshotAsTexture();
            File.WriteAllBytes(Path.Combine(folder, name + ".png"), shot.EncodeToPNG());
            Destroy(shot);
            yield return null;
        }

        static IEnumerator WaitFor(Func<bool> ok, float seconds)
        {
            float until = Time.unscaledTime + seconds;
            while (Time.unscaledTime < until && !ok()) yield return null;
        }

        // ---------------------------------------------------------------- a pointer through the EventSystem
        static GameObject TopHit(Vector2 screen, out PointerEventData data)
        {
            var es = EventSystem.current;
            data = new PointerEventData(es) { position = screen, pressPosition = screen, button = PointerEventData.InputButton.Left };
            var hits = new List<RaycastResult>();
            if (es) es.RaycastAll(data, hits);
            if (hits.Count == 0) return null;
            data.pointerCurrentRaycast = data.pointerPressRaycast = hits[0];
            return hits[0].gameObject;
        }

        /// <summary>A click where a player would click: whatever is on top there gets it.  Returns what was hit.</summary>
        static string Click(Vector2 screen)
        {
            var go = TopHit(screen, out var d);
            if (!go) return "nothing";
            var down = ExecuteEvents.ExecuteHierarchy(go, d, ExecuteEvents.pointerDownHandler);
            d.pointerPress = down ?? go;
            ExecuteEvents.ExecuteHierarchy(go, d, ExecuteEvents.pointerUpHandler);
            ExecuteEvents.ExecuteHierarchy(go, d, ExecuteEvents.pointerClickHandler);
            return go.name;
        }

        static Vector2 Centre(Component c)
        {
            var rt = (RectTransform)c.transform;
            var cv = rt.GetComponentInParent<Canvas>();
            var cam = cv && cv.renderMode != RenderMode.ScreenSpaceOverlay ? cv.worldCamera : null;
            return RectTransformUtility.WorldToScreenPoint(cam, rt.TransformPoint(rt.rect.center));
        }

        /// <summary>Presses the bar at a screen point (through the EventSystem: the bar must be the thing on top).</summary>
        static bool PressBar(SidCoffeeBar b, Vector2 screen)
        {
            b.TestPointer(screen, true);
            var go = TopHit(screen, out var d);
            if (!go || go.name != "Scene") return false;
            ExecuteEvents.ExecuteHierarchy(go, d, ExecuteEvents.pointerDownHandler);
            return true;
        }

        IEnumerator Drag(SidCoffeeBar b, string from, string to, Action<bool> pressed)
        {
            var a = b.TestScreen(from); var z = b.TestScreen(to);
            bool ok = PressBar(b, a);
            pressed?.Invoke(ok);
            yield return null;
            for (int i = 1; i <= 16; i++) { b.TestPointer(Vector2.Lerp(a, z, i / 16f), true); yield return null; }
            yield return null;
            b.TestPointer(z, false);
            yield return null; yield return null;
        }

        IEnumerator Tap(SidCoffeeBar b, string what, Action<bool> pressed)
        {
            var a = b.TestScreen(what);
            bool ok = PressBar(b, a);
            pressed?.Invoke(ok);
            yield return null; yield return null;
            b.TestPointer(a, false);
            yield return null; yield return null;
        }

        /// <summary>Makes the current order, step by step, as a player: drags (or plain clicks) and a held jug.</summary>
        IEnumerator Make(SidCoffeeBar b, string tag, bool clicks, float steamTo, Func<SidCoffeeBar.Step, IEnumerator> during = null)
        {
            var d = SidCoffeeBar.OrderName(b.TestDrink, b.TestPastry);
            int guard = 0;
            while (b.TestStep is SidCoffeeBar.Step s && guard++ < 12)
            {
                int before = b.TestStepIndex, count = b.TestSteps.Length;
                if (b.TestPastryDue)
                {
                    // the drink is ready but its pastry isn't plated: serving waits, then the pastry goes on its plate
                    bool tapped = false;
                    yield return Tap(b, "mug", r => tapped = r);
                    Check(tapped && b.TestStep == SidCoffeeBar.Step.Serve && (b.TestToast ?? "").Contains("first"), tag + " " + d + ": serving waits for the pastry (\"" + b.TestToast + "\")");
                    bool pp = false;
                    if (clicks) yield return Tap(b, "pastry", r => pp = r); else yield return Drag(b, "pastry", "plate", r => pp = r);
                    yield return WaitFor(() => b.TestPastryDone, 4);
                    Check(pp && b.TestPastryDone && b.TestPlated, tag + " " + d + ": the pastry is plated before serving");
                    if (during != null) yield return during(SidCoffeeBar.Step.Pastry);
                    continue;
                }
                bool pressed = false;
                string item = s == SidCoffeeBar.Step.Cup ? "stack" : s == SidCoffeeBar.Step.Cocoa ? "cocoa" : s == SidCoffeeBar.Step.Brew ? "button"
                    : s == SidCoffeeBar.Step.Water ? "kettle" : s == SidCoffeeBar.Step.Steam || s == SidCoffeeBar.Step.Pour ? "jug"
                    : s == SidCoffeeBar.Step.Cream ? "cream" : s == SidCoffeeBar.Step.Serve ? "mug" : s == SidCoffeeBar.Step.Pastry ? "pastry" : "bag";
                if (s == SidCoffeeBar.Step.Steam)
                {
                    var at = b.TestScreen("jug");
                    pressed = PressBar(b, at);
                    yield return WaitFor(() => b.TestGauge >= steamTo, 6);
                    if (during != null) yield return during(s);
                    b.TestPointer(at, false);
                    yield return null; yield return null;
                    lastHot = b.TestHot;
                }
                else if (s == SidCoffeeBar.Step.Brew || clicks) yield return Tap(b, item, r => pressed = r);
                else yield return Drag(b, item, "drop", r => pressed = r);
                Check(pressed, tag + " " + d + ": the press on the " + item + " reaches the bar (" + s + ")");
                if (during != null && s != SidCoffeeBar.Step.Steam) yield return during(s);
                yield return WaitFor(() => !b.TestBusy && (b.TestStepIndex > before || b.TestWaiting), 8);
                if (s == SidCoffeeBar.Step.Serve || s == SidCoffeeBar.Step.Bag || before == count - 1) break;
                Check(b.TestStepIndex == before + 1, tag + " " + d + ": " + s + " done (" + (s == SidCoffeeBar.Step.Steam ? "hold" : clicks || s == SidCoffeeBar.Step.Brew ? "click" : "drag") + ")");
                if (b.TestStepIndex == before) yield break;
            }
        }

        IEnumerator NextCustomer(Func<SidCoffeeBar> bar, float seconds = 25)
        {
            yield return WaitFor(() => bar() && !bar().TestWaiting && !bar().TestBusy, seconds);
            yield return new WaitForSecondsRealtime(0.6f);
        }

        IEnumerator Run()
        {
            yield return new WaitForSecondsRealtime(5);
            var game = SidGame.I;
            game.NewGame("Coffee bar check", new SidLook());
            yield return new WaitForSecondsRealtime(6);
            var player = SidPlayer.I;
            SidWorld.I.clockRunning = false; SidSave.State.minutes = 10 * 60;
            var s = SidSave.State;
            var store = SidStore.Get(SidCoffeeShop.StoreId);
            Check(store && store.outside && store.room, "Morning Tide is in town");
            if (!store) { Finish(); yield break; }
            foreach (var art in new[] { "backdrop", "machine", "mug", "mug_liquid", "mug_heart", "mug_cream", "mug_cocoa", "mug_crema", "mug_stack", "jug", "kettle", "cocoa", "cream", "bag", "coaster", "button", "hand", "pastry_scone", "pastry_croissant", "pastry_bun", "plate", "platter" })
                Check(Resources.Load<Sprite>("CoffeeBar/" + art) || Resources.Load<Texture2D>("CoffeeBar/" + art), "coffee bar art " + art + " is in the build");

            // ---- into the café and onto the register
            SidCamera.I.mode = SidCamera.CamMode.Follow;
            player.Teleport(store.outside.position, store.outside.eulerAngles.y + 180);
            yield return new WaitForSecondsRealtime(0.5f);
            // (the door can take a moment to become the target on a slow first frame)
            yield return WaitFor(() => player.Target && player.Target.kind == SidKind.Door, 4);
            var door = player.Target;
            if (door && door.kind == SidKind.Door) game.Interact(door);
            yield return WaitFor(() => SidRoom.Current == store.room, 6);
            yield return new WaitForSecondsRealtime(1f);
            Check(SidRoom.Current == store.room, "walked into Morning Tide");
            int coins0 = s.coins, checkouts0 = s.jobCheckouts, coffees0 = s.coffeesServed, pay = SidJobs.CounterPay(SidCoffeeShop.StoreId);
            Check(SidJobs.Start(SidJob.Cashier, SidCoffeeShop.StoreId), "the barista shift starts");
            yield return WaitFor(() => SidCoffeeBar.IsOpen, 6);
            var b = SidCoffeeBar.Current;
            Check(b, "starting the shift opens the coffee bar");
            if (!b) { Finish(); yield break; }
            Check(game.Mode == SidGame.GameMode.Minigame, "the bar takes the controls");
            yield return new WaitForSecondsRealtime(0.8f);
            Check(b.TestModal && b.TestModalKind == "intro", "the first visit opens with Rosa's welcome and the menu");
            yield return Capture("01-welcome", 0.6f);
            var go = b.TestButton("Button Lets brew");
            Check(go, "the welcome card has Let's brew!");
            if (go) Info("Let's brew! click hit " + Click(Centre(go)));
            yield return null;
            Check(!b.TestModal && s.Flag("coffeebar_intro"), "Let's brew! closes the card (and it won't show again)");
            yield return Capture("02-waiting", 0.2f);

            // ---- the first customer: the tutorial
            yield return NextCustomer(() => SidCoffeeBar.Current);
            Check(!b.TestWaiting, "a customer comes to the counter (" + b.TestCustomer + ")");
            Check(b.TestDrink == SidCoffeeBar.Coffee, "the first customer ever asks for a cup of coffee (" + b.TestDrink?.name + ")");
            yield return new WaitForSecondsRealtime(1.2f);
            Check(b.TestCoach && b.TestHand && b.TestGlow, "the first step is taught: Rosa's tip, the glow and the hand");
            Check(b.TestHint.Contains("mug"), "the hint line says what to do (\"" + b.TestHint + "\")");
            Check(b.TestPastry == null && b.TestStars == 3 && b.TestMood == "+" + SidCoffeeBar.TipFor(3) + " tip", "the customer starts happy: 3 stars, the best tip on the badge (" + b.TestMood + ")");
            yield return Capture("03-tutorial-first-step", 0.1f);
            // a wrong item is refused, with the next step named
            bool pr = false;
            yield return Tap(b, "cocoa", r => pr = r);
            Check(pr && b.TestStep == SidCoffeeBar.Step.Cup && (b.TestToast ?? "").Contains("Not that one"), "the cocoa tin first is refused with a hint (\"" + b.TestToast + "\")");
            // a mug dropped in the wrong place goes back
            var far = b.StageToScreen(new Vector2(200, 760));
            pr = PressBar(b, b.TestScreen("stack"));
            for (int i = 1; i <= 10; i++) { b.TestPointer(Vector2.Lerp(b.TestScreen("stack"), far, i / 10f), true); yield return null; }
            b.TestPointer(far, false);
            yield return null; yield return null;                // the bar sees the release (and starts sending the mug back)
            yield return WaitFor(() => !b.TestBusy, 3); yield return new WaitForSecondsRealtime(0.3f);
            Check(pr && b.TestStep == SidCoffeeBar.Step.Cup && !b.TestMugOnTray, "a mug dropped away from the machine goes back (\"" + b.TestToast + "\")");

            yield return Make(b, "tutorial", false, 0.74f, st => st == SidCoffeeBar.Step.Brew ? Capture("04-brewing", 0.6f) : st == SidCoffeeBar.Step.Water ? Capture("05-kettle", 0.5f) : st == SidCoffeeBar.Step.Serve ? Capture("06-served", 0.9f) : null);
            yield return WaitFor(() => b.TestWaiting, 6);
            Check(b.TestLastStars == 3 && b.TestLastTip == SidCoffeeBar.TipFor(3), "the tutorial order earns 3 stars and the full tip (Rosa's tips don't count against the time): " + b.TestLastStars + " stars, tip " + b.TestLastTip);
            int expect = coins0 + pay + b.TestLastTip;
            Check(s.coins == expect && s.jobCheckouts == checkouts0 + 1, "serving pays the cashier job once, plus the tip (" + (s.coins - coins0) + " coins, " + (s.jobCheckouts - checkouts0) + " checkout)");
            Check(s.coffeesServed == coffees0 + 1 && s.Flag("coffeebar_first"), "a coffee served is counted");
            foreach (var st in new[] { "cup", "brew", "water" }) Check(s.Flag("coffeebar_" + st), "step learned: " + st);

            // ---- a latte, made with plain clicks
            yield return NextCustomer(() => SidCoffeeBar.Current);
            b.TestOrder("latte");
            yield return new WaitForSecondsRealtime(0.5f);
            Check(b.TestDrink == SidCoffeeBar.Latte && !b.TestCoach, "a latte: the mug step is known, so Rosa stays quiet");
            yield return Capture("07-latte-order", 0.2f);
            yield return Make(b, "latte", true, 0.74f, st =>
            {
                if (st == SidCoffeeBar.Step.Steam) return Capture("08-steaming", 0.05f);
                if (st == SidCoffeeBar.Step.Pour) return Capture("09-pouring", 0.9f);
                if (st == SidCoffeeBar.Step.Serve) return Capture("10-latte-served", 0.9f);
                return null;
            });
            Check(!lastHot, "milk let go in the green isn't extra hot");
            yield return WaitFor(() => b.TestWaiting, 6);
            expect += pay + b.TestLastTip;
            Check(s.coins == expect && s.coffeesServed == coffees0 + 2 && b.TestLastTip == SidCoffeeBar.TipFor(3), "the latte pays too, with a full tip (" + b.TestLastTip + ")");

            // ---- a mocha, dragged
            yield return NextCustomer(() => SidCoffeeBar.Current);
            b.TestOrder("mocha");
            yield return new WaitForSecondsRealtime(0.6f);
            Check(b.TestStep == SidCoffeeBar.Step.Cup, "a mocha starts with the mug");
            yield return Make(b, "mocha", false, 0.74f, st =>
            {
                if (st == SidCoffeeBar.Step.Cocoa) return Capture("11-cocoa", 0.4f);
                if (st == SidCoffeeBar.Step.Cream) return Capture("12-cream", 0.7f);
                if (st == SidCoffeeBar.Step.Serve) return Capture("13-mocha-served", 0.9f);
                return null;
            });
            yield return WaitFor(() => b.TestWaiting, 6);
            expect += pay + b.TestLastTip;
            Check(s.coins == expect && s.jobCheckouts == checkouts0 + 3 && s.coffeesServed == coffees0 + 3, "three drinks, three payments and tips (" + (s.coins - coins0) + " coins)");
            foreach (var st in new[] { "steam", "pour", "cocoa", "cream", "serve" }) Check(s.Flag("coffeebar_" + st), "step learned: " + st);

            // ---- a coffee and a croissant: the croissant is plated any time, here while the coffee brews
            yield return NextCustomer(() => SidCoffeeBar.Current);
            b.TestOrder("coffee", "croissant");
            yield return new WaitForSecondsRealtime(0.5f);
            var steps = b.TestSteps;
            Check(steps.Length == 4 && b.TestSide && !steps.Contains(SidCoffeeBar.Step.Pastry), "coffee and a croissant: the drink's steps, the croissant on the side (" + string.Join(", ", steps) + ")");
            Check(b.TestCoach, "the first order with a pastry: Rosa says it can be plated any time");
            yield return Capture("17-combo-order", 0.2f);
            bool cp = false;
            yield return Drag(b, "stack", "drop", r => cp = r);
            yield return WaitFor(() => !b.TestBusy && b.TestStepIndex == 1, 5);
            Check(cp && b.TestStep == SidCoffeeBar.Step.Brew, "combo: the mug is on the tray");
            yield return Tap(b, "button", r => cp = r);
            Check(b.TestBusy, "combo: the machine is brewing");
            bool pl = false;
            yield return Drag(b, "pastry", "plate", r => pl = r);
            Check(pl && b.TestStepIndex == 1, "combo: the croissant is picked up while the coffee brews");
            yield return Capture("18-plated-while-brewing", 0.15f);
            yield return WaitFor(() => b.TestPastryDone && !b.TestBusy, 5);
            Check(b.TestPastryDone && b.TestPlated && b.TestStep == SidCoffeeBar.Step.Water, "combo: the croissant is plated and the brew finished (" + b.TestStep + ")");
            yield return Make(b, "combo", false, 0.74f, st => st == SidCoffeeBar.Step.Serve ? Capture("19-combo-served", 1.1f) : null);
            yield return WaitFor(() => b.TestWaiting, 6);
            expect += pay + b.TestLastTip;
            Check(s.coins == expect && s.Flag("coffeebar_pastry"), "the combo pays once (with its tip) and plating is learned");

            // ---- just a cinnamon bun: the wrong pastry is refused, then one click plates and serves it
            yield return NextCustomer(() => SidCoffeeBar.Current);
            b.TestOrder(null, "bun");
            yield return new WaitForSecondsRealtime(0.5f);
            Check(b.TestDrink == null && b.TestSteps.Length == 1 && b.TestStep == SidCoffeeBar.Step.Pastry, "a pastry alone is one step");
            yield return Tap(b, "scone", r => pr = r);
            yield return WaitFor(() => !b.TestBusy, 3);
            Check(pr && b.TestStep == SidCoffeeBar.Step.Pastry && (b.TestToast ?? "").Contains("cinnamon bun"), "the wrong pastry is refused by name (\"" + b.TestToast + "\")");
            yield return Capture("20-pastry-only", 0.3f);
            int coffeesNow = s.coffeesServed;
            yield return Make(b, "pastry", true, 0.74f);
            yield return WaitFor(() => b.TestWaiting, 6);
            expect += pay + b.TestLastTip;
            Check(s.coins == expect && s.coffeesServed == coffeesNow, "a pastry pays like any order (no coffee counted)");

            // ---- a slow order: a star (and some of the tip) goes
            yield return NextCustomer(() => SidCoffeeBar.Current);
            b.TestOrder("coffee", "scone");
            yield return new WaitForSecondsRealtime(0.3f);
            b.TestAge(b.TestPatience + 0.5f);
            yield return new WaitForSecondsRealtime(0.4f);
            Check(b.TestStars == 2 && b.TestMood == "+" + SidCoffeeBar.TipFor(2) + " tip" && (b.TestToast ?? "").Contains("waiting"), "a long wait costs a star, and the badge shows the smaller tip (" + b.TestMood + ", \"" + b.TestToast + "\")");
            yield return Capture("21-lost-star", 0.2f);
            yield return Make(b, "slow", true, 0.74f);
            yield return WaitFor(() => b.TestWaiting, 6);
            expect += pay + b.TestLastTip;
            Check(b.TestLastStars == 2 && b.TestLastTip == SidCoffeeBar.TipFor(2) && s.coins == expect, "the slow order pays with 2 stars' tip (" + b.TestLastTip + ")");

            // ---- idling: glow, then the hand
            yield return NextCustomer(() => SidCoffeeBar.Current);
            b.TestOrder("latte");
            yield return new WaitForSecondsRealtime(2f);
            Check(!b.TestGlow && !b.TestHand, "a known step waits quietly at first");
            yield return new WaitForSecondsRealtime(2.5f);
            Check(b.TestGlow && !b.TestHand, "after a few idle seconds the next item glows");
            yield return new WaitForSecondsRealtime(5.5f);
            yield return WaitFor(() => b.TestHand, 2);
            Check(b.TestHand, "after longer the hand shows the move");
            yield return Capture("14-idle-hint", 0.3f);
            // extra-hot milk
            yield return Make(b, "hot", true, 0.97f);
            Check(lastHot, "milk held past the green is extra hot");
            yield return WaitFor(() => b.TestWaiting, 6);
            Check(b.TestLastStars == 2 && b.TestLastTip == SidCoffeeBar.TipFor(2), "extra-hot milk costs a star and some of the tip (" + b.TestLastStars + " stars, tip " + b.TestLastTip + ")");

            Check(SidJobs.ShiftEarned == s.coins - coins0, "the shift's earnings include the tips (" + SidJobs.ShiftEarned + ")");

            // ---- a break, and back with E at the register
            var exit = b.TestTopButton("Button Exit");
            Check(exit, "the top bar has Exit");
            if (exit) Info("Exit click hit " + Click(Centre(exit)));
            yield return null;
            Check(b.TestModal && b.TestModalKind == "leave", "Exit asks first (keep brewing / take a break / end shift)");
            yield return Capture("15-leave", 0.3f);
            var brk = b.TestButton("Button Take a break");
            if (brk) Click(Centre(brk));
            yield return new WaitForSecondsRealtime(0.5f);
            Check(!SidCoffeeBar.IsOpen && game.Mode == SidGame.GameMode.Play && SidJobs.Current == SidJob.Cashier, "Take a break closes the bar; the shift goes on");
            var serve = SidInteractable.All.FirstOrDefault(i => i && i.kind == SidKind.Job && i.id == "cashier:serve:" + SidCoffeeShop.StoreId);
            Check(serve && serve.verb == "Coffee bar", "the register's prompt is the coffee bar (" + (serve ? serve.Prompt : "none") + ")");
            if (serve) game.Interact(serve);
            yield return WaitFor(() => SidCoffeeBar.IsOpen, 3);
            b = SidCoffeeBar.Current;
            Check(b && !b.TestModal, "E at the register opens the bar again (no welcome card the second time)");
            yield return new WaitForSecondsRealtime(0.6f);
            if (b)
            {
                exit = b.TestTopButton("Button Exit");
                if (exit) Click(Centre(exit));
                yield return null;
                var end = b.TestButton("Button End shift");
                if (end) Click(Centre(end));
            }
            yield return new WaitForSecondsRealtime(0.8f);
            Check(!SidCoffeeBar.IsOpen && SidJobs.Current == SidJob.None && game.Mode == SidGame.GameMode.Play, "End shift closes the bar and ends the job");
            yield return Capture("16-after-shift", 0.4f);
            Finish();
        }

        void Finish()
        {
            results.Insert(0, (failures == 0 && errors == 0 ? "OK" : "FAILURES " + failures + " ERRORS " + errors));
            File.WriteAllLines(Path.Combine(folder, "checks.txt"), results);
            Application.Quit();
        }
    }
}
