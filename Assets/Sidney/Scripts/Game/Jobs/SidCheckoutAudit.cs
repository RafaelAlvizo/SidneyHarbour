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
    /// <summary>Opt-in Department Store checkout check (-sidneyCheckoutAudit [dir]) in the real game: a new adventure walks
    /// into the store and starts the cashier shift; the checkout opens with Morgan's welcome card; the first customer buys
    /// two everyday things and pays by card, and the tutorial (Morgan's tip, the glow, the hand) shows each new step; a wrong
    /// press is refused with a hint; a thing dropped short of the scanner goes back; scanning, wrapping, stamping, card
    /// and cash payments (the change counted out of the drawer, too much refused) and the hand-over are all done with
    /// pointer presses through the EventSystem; each customer pays the job once plus a tip by their stars; a delivery-only
    /// order hands over the receipt; a long wait costs a star; idling makes the next thing glow, then the hand show the
    /// move; Exit offers a break (E at the register opens the checkout again) or the end of the shift.  Screenshots and
    /// checks.txt go to the folder given (default LocalToolData/CheckoutAudit).</summary>
    public sealed class SidCheckoutAudit : MonoBehaviour
    {
        readonly List<string> results = new List<string>();
        string folder;
        int failures, errors;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (Environment.GetCommandLineArgs().Contains("-sidneyCheckoutAudit") && !FindAnyObjectByType<SidCheckoutAudit>())
                new GameObject("Checkout audit").AddComponent<SidCheckoutAudit>();
        }

        void Awake()
        {
            var args = Environment.GetCommandLineArgs();
            int i = Array.IndexOf(args, "-sidneyCheckoutAudit");
            folder = i >= 0 && i + 1 < args.Length && !args[i + 1].StartsWith("-") ? args[i + 1]
                : Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "..", "LocalToolData", "CheckoutAudit"));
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

        /// <summary>Presses the counter at a screen point (through the EventSystem: the counter must be the thing on top).</summary>
        static bool Press(SidCheckout b, Vector2 screen)
        {
            b.TestPointer(screen, true);
            var go = TopHit(screen, out var d);
            if (!go || go.name != "Scene") return false;
            ExecuteEvents.ExecuteHierarchy(go, d, ExecuteEvents.pointerDownHandler);
            return true;
        }

        IEnumerator Drag(SidCheckout b, string from, string to, Action<bool> pressed)
        {
            var a = b.TestScreen(from); var z = b.TestScreen(to);
            bool ok = Press(b, a);
            pressed?.Invoke(ok);
            yield return null;
            for (int i = 1; i <= 16; i++) { b.TestPointer(Vector2.Lerp(a, z, i / 16f), true); yield return null; }
            yield return null;
            b.TestPointer(z, false);
            yield return null; yield return null;
        }

        IEnumerator Tap(SidCheckout b, string what, Action<bool> pressed)
        {
            var a = b.TestScreen(what);
            bool ok = Press(b, a);
            pressed?.Invoke(ok);
            yield return null; yield return null;
            b.TestPointer(a, false);
            yield return null; yield return null;
        }

        /// <summary>Checks the current customer out, step by step, as a player: drags (or plain clicks on the belt).</summary>
        IEnumerator Serve(SidCheckout b, string tag, bool clicks, Func<SidCheckout.Act, IEnumerator> during = null, bool toPay = false)
        {
            int guard = 0;
            yield return WaitFor(() => !b.TestBusy, 4);
            while (!b.TestWaiting && guard++ < 24)
            {
                var a = b.TestAct;
                if (a == SidCheckout.Act.Wait) { yield return WaitFor(() => !b.TestBusy && b.TestAct != SidCheckout.Act.Wait || b.TestWaiting, 4); if (b.TestAct == SidCheckout.Act.Wait) break; continue; }
                if (toPay && (a == SidCheckout.Act.Card || a == SidCheckout.Act.Note || a == SidCheckout.Act.Change)) break;
                bool pressed = false; string what;
                switch (a)
                {
                    case SidCheckout.Act.Scan:
                        what = "item" + b.TestNextLine;
                        if (clicks) yield return Tap(b, what, r => pressed = r); else yield return Drag(b, what, "scanner", r => pressed = r);
                        break;
                    case SidCheckout.Act.Wrap: what = "tissue"; yield return Tap(b, what, r => pressed = r); break;
                    case SidCheckout.Act.Stamp: what = "stamp"; yield return Tap(b, what, r => pressed = r); break;
                    case SidCheckout.Act.Card: what = "reader"; yield return Tap(b, what, r => pressed = r); break;
                    case SidCheckout.Act.Note: what = "note"; yield return Drag(b, what, "till", r => pressed = r); break;
                    case SidCheckout.Act.Change: what = "next"; yield return Tap(b, what, r => pressed = r); break;
                    default: what = b.TestHasBag ? "bag" : "receipt"; yield return Drag(b, what, "handover", r => pressed = r); break;
                }
                Check(pressed, tag + ": the press on the " + what + " reaches the counter (" + a + ")");
                if (during != null) yield return during(a);
                if (a == SidCheckout.Act.Hand) break;
                yield return WaitFor(() => !b.TestBusy, 8);
            }
        }

        IEnumerator NextCustomer(Func<SidCheckout> co, float seconds = 25)
        {
            yield return WaitFor(() => co() && !co().TestWaiting && !co().TestBusy, seconds);
            yield return new WaitForSecondsRealtime(0.6f);
        }

        IEnumerator Run()
        {
            yield return new WaitForSecondsRealtime(5);
            var game = SidGame.I;
            game.NewGame("Checkout check", new SidLook());
            yield return new WaitForSecondsRealtime(6);
            var player = SidPlayer.I;
            SidWorld.I.clockRunning = false; SidSave.State.minutes = 11 * 60;
            var s = SidSave.State;
            var store = SidStore.Get(SidDepartmentStore.StoreId);
            Check(store && store.outside && store.room, "the Department Store is in town");
            if (!store) { Finish(); yield break; }
            foreach (var art in new[] { "backdrop", "belt", "scanner", "register", "drawer", "coin", "coin_silver", "note", "card_reader", "bank_card", "dish",
                "bag_back", "bag_front", "crate", "crate_front", "tissue", "wrapped", "stamp", "stamp_pad", "order_card", "receipt",
                "goods_soap", "goods_brush", "goods_towels", "goods_bulbs", "goods_soil", "goods_mister", "goods_seeds", "goods_honey", "goods_tea", "goods_biscuits" })
                Check(Resources.Load<Sprite>("Checkout/" + art) || Resources.Load<Texture2D>("Checkout/" + art), "checkout art " + art + " is in the build");
            var cat = SidCheckout.Catalog;
            int nPlain = cat.Count(g => g.kind == SidCheckout.Kind.Plain), nFragile = cat.Count(g => g.kind == SidCheckout.Kind.Fragile), nBig = cat.Count(g => g.kind == SidCheckout.Kind.Big);
            Check(nPlain >= 15 && nFragile >= 6 && nBig >= 40 && cat.All(g => g.price > 0), "the checkout's catalog: " + nPlain + " everyday, " + nFragile + " fragile, " + nBig + " furniture, every one priced");
            Check(cat.Where(g => !g.drawn).Take(20).All(g => g.Picture), "store items have preview pictures");
            var rng = new System.Random(5);
            int bigs = 0, baskets = 60; bool tooBig = false;
            for (int i = 0; i < baskets; i++)
            {
                var bk = SidCheckout.Basket(rng);
                int nb = bk.Count(x => SidCheckout.FindGoods(x.name)?.kind == SidCheckout.Kind.Big);
                if (nb > 0) bigs++;
                if (nb > 1 || bk.Count > 4 || bk.Count < 1) tooBig = true;
            }
            Check(!tooBig && bigs > 0 && bigs < baskets / 2, "baskets hold 1 to 4 things, at most one piece of furniture (" + bigs + " of " + baskets + " have one)");

            // ---- into the store and onto the register
            SidCamera.I.mode = SidCamera.CamMode.Follow;
            player.Teleport(store.outside.position, store.outside.eulerAngles.y + 180);
            yield return new WaitForSecondsRealtime(0.5f);
            yield return WaitFor(() => player.Target && player.Target.kind == SidKind.Door, 4);
            var door = player.Target;
            if (door && door.kind == SidKind.Door) game.Interact(door);
            yield return WaitFor(() => SidRoom.Current == store.room, 6);
            yield return new WaitForSecondsRealtime(1f);
            Check(SidRoom.Current == store.room, "walked into the Department Store");
            int coins0 = s.coins, checkouts0 = s.jobCheckouts, pay = SidJobs.CounterPay(SidDepartmentStore.StoreId);
            Check(SidJobs.Start(SidJob.Cashier, SidDepartmentStore.StoreId), "the cashier shift starts");
            yield return WaitFor(() => SidCheckout.IsOpen, 6);
            var b = SidCheckout.Current;
            Check(b, "starting the shift opens the checkout");
            if (!b) { Finish(); yield break; }
            Check(game.Mode == SidGame.GameMode.Minigame, "the checkout takes the controls");
            yield return new WaitForSecondsRealtime(0.8f);
            Check(b.TestModal && b.TestModalKind == "intro", "the first visit opens with Morgan's welcome card");
            yield return Capture("01-welcome", 0.6f);
            var go = b.TestButton("Button Open the till");
            Check(go, "the welcome card has Open the till!");
            if (go) Info("Open the till! click hit " + Click(Centre(go)));
            yield return null;
            Check(!b.TestModal && s.Flag("checkout_intro"), "Open the till! closes the card (and it won't show again)");
            yield return Capture("02-waiting", 0.2f);

            // ---- the first customer: the tutorial
            yield return NextCustomer(() => SidCheckout.Current);
            Check(!b.TestWaiting, "a customer comes to the checkout (" + b.TestCustomer + ")");
            var t0 = b.TestTicket;
            Check(t0 != null && t0.items.Count == 2 && t0.items.All(x => x.goods.kind == SidCheckout.Kind.Plain) && !t0.cash && !t0.prepaid,
                "the first customer ever buys two everyday things and pays by card (" + (t0 == null ? "" : string.Join(", ", t0.items.Select(x => x.goods.name))) + ")");
            yield return new WaitForSecondsRealtime(1.2f);
            Check(b.TestCoach && b.TestHand && b.TestGlow, "the first step is taught: Morgan's tip, the glow and the hand");
            Check(b.TestHint.Contains("scanner"), "the hint line says what to do (\"" + b.TestHint + "\")");
            Check(b.TestStars == 3 && b.TestMood == "+" + SidCheckout.TipFor(3) + " tip", "the customer starts happy: 3 stars, the best tip on the badge (" + b.TestMood + ")");
            yield return Capture("03-tutorial-first-step", 0.1f);
            bool pr = false;
            yield return Tap(b, "reader", r => pr = r);
            Check(pr && b.TestAct == SidCheckout.Act.Scan && (b.TestToast ?? "").Contains("Not that one"), "the card reader before scanning is refused with a hint (\"" + b.TestToast + "\")");
            // a thing dropped short of the scanner goes back
            var far = b.StageToScreen(new Vector2(700, 470));
            pr = Press(b, b.TestScreen("item0"));
            for (int i = 1; i <= 10; i++) { b.TestPointer(Vector2.Lerp(b.TestScreen("item0"), far, i / 10f), true); yield return null; }
            b.TestPointer(far, false);
            yield return null; yield return null;
            yield return WaitFor(() => !b.TestBusy, 3); yield return new WaitForSecondsRealtime(0.3f);
            Check(pr && !b.TestScanned(0) && b.TestState(0) == "Belt", "a thing dropped short of the scanner goes back to the belt (\"" + b.TestToast + "\")");
            // the first swipe
            yield return Drag(b, "item0", "scanner", r => pr = r);
            yield return new WaitForSecondsRealtime(0.1f);
            Check(pr && b.TestScanned(0) && b.TestTill.Contains(t0.items[0].price.ToString()), "swiping over the scanner rings it up on the till (" + b.TestTill + ")");
            yield return Capture("04-scanned", 0.15f);
            yield return WaitFor(() => !b.TestBusy, 4);
            Check(b.TestInBag(0), "an everyday thing drops into the bag");
            yield return Serve(b, "tutorial", true, a => a == SidCheckout.Act.Card ? Capture("05-card", 0.2f) : a == SidCheckout.Act.Hand ? Capture("06-handed", 0.5f) : null);
            yield return WaitFor(() => b.TestWaiting, 6);
            Check(b.TestLastStars == 3 && b.TestLastTip == SidCheckout.TipFor(3), "the tutorial checkout earns 3 stars and the full tip (Morgan's tips don't count against the time): " + b.TestLastStars + " stars, tip " + b.TestLastTip);
            int expect = coins0 + pay + b.TestLastTip;
            Check(s.coins == expect && s.jobCheckouts == checkouts0 + 1, "the checkout pays the cashier job once, plus the tip (" + (s.coins - coins0) + " coins, " + (s.jobCheckouts - checkouts0) + " checkout)");
            foreach (var st in new[] { "scan", "card", "hand" }) Check(s.Flag("checkout_" + st), "step learned: " + st);
            Check(s.Flag("checkout_first"), "the first checkout is remembered");

            // ---- something fragile and a piece of furniture: wrap and stamp
            var big = cat.First(g => g.kind == SidCheckout.Kind.Big);
            yield return NextCustomer(() => SidCheckout.Current);
            b.TestOrder(new[] { "Box of tea", "dept_kit_fruit_bowl", big.id });
            yield return WaitFor(() => !b.TestBusy, 4);
            Check(b.TestLines == 3 && b.TestKind(1) == SidCheckout.Kind.Fragile && b.TestKind(2) == SidCheckout.Kind.Big, "an order with tea, a fruit bowl (fragile) and " + big.name + " (furniture)");
            yield return Capture("07-mixed-order", 0.2f);
            yield return Drag(b, "item1", "scanner", r => pr = r);
            yield return WaitFor(() => !b.TestBusy, 4);
            Check(b.TestAct == SidCheckout.Act.Wrap && b.TestCoach, "the fruit bowl stops on the tissue paper, and Morgan explains wrapping");
            yield return Capture("08-wrap", 0.2f);
            yield return Tap(b, "item2", r => pr = r);
            Check(b.TestAct == SidCheckout.Act.Wrap && !b.TestScanned(2) && (b.TestToast ?? "").Contains("Wrap"), "the next thing waits until the fragile one is wrapped (\"" + b.TestToast + "\")");
            yield return Tap(b, "tissue", r => pr = r);
            yield return WaitFor(() => !b.TestBusy, 4);
            Check(pr && b.TestInBag(1), "a tap on the tissue wraps it, and it goes in the bag");
            yield return Tap(b, "item2", r => pr = r);
            yield return WaitFor(() => !b.TestBusy, 4);
            Check(b.TestAct == SidCheckout.Act.Stamp && b.TestCoach, "the furniture comes as an order card that waits for the stamp");
            yield return Capture("09-stamp", 0.2f);
            yield return Tap(b, "stamp", r => pr = r);
            yield return WaitFor(() => !b.TestBusy, 4);
            Check(pr && b.TestInCrate(2), "the stamp marks it for home delivery and it goes in the delivery box");
            yield return Capture("10-stamped", 0.1f);
            yield return Serve(b, "mixed", false, a => a == SidCheckout.Act.Hand ? Capture("11-bag-handed", 0.4f) : null);
            yield return WaitFor(() => b.TestWaiting, 6);
            expect += pay + b.TestLastTip;
            Check(s.coins == expect && s.Flag("checkout_wrap") && s.Flag("checkout_stamp"), "the mixed order pays (tip " + b.TestLastTip + "); wrapping and stamping are learned");

            // ---- cash with change
            yield return NextCustomer(() => SidCheckout.Current);
            b.TestOrder(new[] { "Seed packets", "Jar of honey", "Scrub brush" }, 200);
            yield return WaitFor(() => !b.TestBusy, 4);
            int total = b.TestTicket.Total;
            Check(total == 110, "seeds, honey and a scrub brush come to 110 (" + total + ")");
            yield return Serve(b, "cash", true, null, true);    // scans, then stops at the payment
            yield return WaitFor(() => b.TestAct == SidCheckout.Act.Note && !b.TestBusy, 6);
            Check(b.TestAct == SidCheckout.Act.Note && b.TestCoach, "a cash customer: their 200 note lies in the dish, and Morgan explains");
            yield return Capture("12-cash-note", 0.3f);
            yield return Drag(b, "note", "till", r => pr = r);
            yield return WaitFor(() => !b.TestBusy, 4);
            Check(pr && b.TestAct == SidCheckout.Act.Change && b.TestDue == 90 && b.TestTill.Contains("90"), "the note goes in the till, which says the change: 90 (" + b.TestTill + ")");
            yield return Capture("13-change", 0.3f);
            yield return Tap(b, "coin200", r => pr = r);
            Check(b.TestGiven == 0 && (b.TestToast ?? "").Contains("Too much"), "giving too much is refused (\"" + b.TestToast + "\")");
            yield return Tap(b, "coin50", r => pr = r);
            yield return Tap(b, "coin20", r => pr = r);
            Check(b.TestGiven == 70 && b.TestAct == SidCheckout.Act.Change, "coins counted into the dish: 70 of 90");
            yield return Capture("14-counting", 0.2f);
            yield return Tap(b, "coin20", r => pr = r);
            yield return WaitFor(() => !b.TestBusy && b.TestPaid, 4);
            Check(b.TestPaid && b.TestAct == SidCheckout.Act.Hand, "the right change completes the payment by itself");
            yield return Serve(b, "cash", false, null);
            yield return WaitFor(() => b.TestWaiting, 6);
            expect += pay + b.TestLastTip;
            Check(s.coins == expect && s.Flag("checkout_note") && s.Flag("checkout_change"), "the cash order pays (tip " + b.TestLastTip + ")");

            // ---- exact cash: no change
            yield return NextCustomer(() => SidCheckout.Current);
            b.TestOrder(new[] { "Biscuit tin" }, 5);
            yield return Serve(b, "exact", false, null, true);
            yield return WaitFor(() => b.TestAct == SidCheckout.Act.Note && !b.TestBusy, 6);
            yield return Drag(b, "note", "till", r => pr = r);
            yield return WaitFor(() => !b.TestBusy, 4);
            Check(b.TestPaid && b.TestAct == SidCheckout.Act.Hand, "exact cash needs no change");
            yield return Serve(b, "exact", false, null);
            yield return WaitFor(() => b.TestWaiting, 6);
            expect += pay + b.TestLastTip;
            Check(s.coins == expect, "the exact-cash order pays");

            // ---- furniture only: the receipt is handed over
            yield return NextCustomer(() => SidCheckout.Current);
            b.TestOrder(new[] { big.id });
            yield return WaitFor(() => !b.TestBusy, 4);
            Check(!b.TestHasBag, "a delivery-only order needs no bag");
            yield return Serve(b, "delivery", true, a => a == SidCheckout.Act.Hand ? Capture("15-receipt-handed", 0.4f) : null);
            yield return WaitFor(() => b.TestWaiting, 6);
            expect += pay + b.TestLastTip;
            Check(s.coins == expect, "handing over the receipt finishes a delivery-only order");

            // ---- a slow checkout: a star (and some of the tip) goes
            yield return NextCustomer(() => SidCheckout.Current);
            b.TestOrder(new[] { "Dish soap", "Light bulbs" });
            yield return new WaitForSecondsRealtime(0.3f);
            b.TestAge(b.TestPatience + 0.5f);
            yield return new WaitForSecondsRealtime(0.4f);
            Check(b.TestStars == 2 && b.TestMood == "+" + SidCheckout.TipFor(2) + " tip" && (b.TestToast ?? "").Contains("waiting"), "a long wait costs a star, and the badge shows the smaller tip (" + b.TestMood + ", \"" + b.TestToast + "\")");
            yield return Capture("16-lost-star", 0.2f);
            yield return Serve(b, "slow", true, null);
            yield return WaitFor(() => b.TestWaiting, 6);
            expect += pay + b.TestLastTip;
            Check(b.TestLastStars == 2 && b.TestLastTip == SidCheckout.TipFor(2) && s.coins == expect, "the slow checkout pays with 2 stars' tip (" + b.TestLastTip + ")");

            // ---- a random townsperson's basket, served as it comes
            yield return NextCustomer(() => SidCheckout.Current);
            var tr = b.TestTicket;
            Info("random customer " + tr.who + ": " + string.Join(", ", tr.items.Select(x => x.goods.name + " " + x.price + " (" + x.goods.kind + ")")) + (tr.cash ? " · cash " + tr.note : " · card"));
            yield return Capture("17-random-customer", 1.0f);
            // idling: glow, then the hand
            yield return new WaitForSecondsRealtime(1.5f);
            Check(!b.TestGlow && !b.TestHand, "a known step waits quietly at first");
            yield return new WaitForSecondsRealtime(2.5f);
            Check(b.TestGlow && !b.TestHand, "after a few idle seconds the next thing glows");
            yield return new WaitForSecondsRealtime(5.5f);
            yield return WaitFor(() => b.TestHand, 2);
            Check(b.TestHand, "after longer the hand shows the move");
            yield return Capture("18-idle-hint", 0.3f);
            yield return Serve(b, "random", false, null);
            yield return WaitFor(() => !b.TestBusy && b.TestAct != SidCheckout.Act.Wait || b.TestWaiting, 6);
            if (!b.TestWaiting)
            {
                // a cash customer: count the change, then hand over
                if (b.TestAct == SidCheckout.Act.Note) { yield return Drag(b, "note", "till", r => pr = r); yield return WaitFor(() => !b.TestBusy, 4); }
                int g2 = 0;
                while (b.TestAct == SidCheckout.Act.Change && g2++ < 12) { yield return Tap(b, "next", r => pr = r); yield return WaitFor(() => !b.TestBusy, 3); }
                yield return Serve(b, "random", false, null);
            }
            yield return WaitFor(() => b.TestWaiting, 6);
            Check(b.TestWaiting && b.TestLastPay > 0, "the random customer is checked out (" + b.TestLastStars + " stars, tip " + b.TestLastTip + ")");
            expect += pay + b.TestLastTip;
            Check(SidJobs.ShiftEarned == s.coins - coins0 && s.coins == expect, "the shift's earnings include the tips (" + SidJobs.ShiftEarned + ")");

            // ---- a break, and back with E at the register
            var exit = b.TestTopButton("Button Exit");
            Check(exit, "the top bar has Exit");
            if (exit) Info("Exit click hit " + Click(Centre(exit)));
            yield return null;
            Check(b.TestModal && b.TestModalKind == "leave", "Exit asks first (keep going / take a break / end shift)");
            yield return Capture("19-leave", 0.3f);
            var brk = b.TestButton("Button Take a break");
            if (brk) Click(Centre(brk));
            yield return new WaitForSecondsRealtime(0.5f);
            Check(!SidCheckout.IsOpen && game.Mode == SidGame.GameMode.Play && SidJobs.Current == SidJob.Cashier, "Take a break closes the checkout; the shift goes on");
            var serve = SidInteractable.All.FirstOrDefault(i => i && i.kind == SidKind.Job && i.id == "cashier:serve:" + SidDepartmentStore.StoreId);
            Check(serve && serve.verb == "Checkout", "the register's prompt is the checkout (" + (serve ? serve.Prompt : "none") + ")");
            if (serve) game.Interact(serve);
            yield return WaitFor(() => SidCheckout.IsOpen, 3);
            b = SidCheckout.Current;
            Check(b && !b.TestModal, "E at the register opens the checkout again (no welcome card the second time)");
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
            Check(!SidCheckout.IsOpen && SidJobs.Current == SidJob.None && game.Mode == SidGame.GameMode.Play, "End shift closes the checkout and ends the job");
            yield return Capture("20-after-shift", 0.4f);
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
