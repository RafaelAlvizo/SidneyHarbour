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
    /// <summary>Opt-in library front desk check (-sidneyLibraryDeskAudit [dir]) in the real game: a new adventure walks
    /// into the Sidney Library and starts the librarian shift; the desk opens with Rowan's welcome card; the first patron
    /// borrows one book and the tutorial (Rowan's tip, the glow, the hand) shows each new step; a wrong press is refused
    /// with a hint; the wand dropped short goes back; borrowing, a return sorted onto the cart (a wrong shelf refused), a
    /// hold found on the holds shelf (someone else's refused), a new library card printed, and a two-request visit are all
    /// done with pointer presses through the EventSystem; each visit pays the job once plus the bonus by its stars; a long
    /// wait costs a star; idling makes the next thing glow, then the hand show the move; Exit offers a break (E at the desk
    /// opens it again) or the end of the shift.  Screenshots and checks.txt go to the folder given (default
    /// LocalToolData/LibraryDeskAudit).</summary>
    public sealed class SidLibraryDeskAudit : MonoBehaviour
    {
        readonly List<string> results = new List<string>();
        string folder;
        int failures, errors;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (Environment.GetCommandLineArgs().Contains("-sidneyLibraryDeskAudit") && !FindAnyObjectByType<SidLibraryDeskAudit>())
                new GameObject("Library desk audit").AddComponent<SidLibraryDeskAudit>();
        }

        void Awake()
        {
            var args = Environment.GetCommandLineArgs();
            int i = Array.IndexOf(args, "-sidneyLibraryDeskAudit");
            folder = i >= 0 && i + 1 < args.Length && !args[i + 1].StartsWith("-") ? args[i + 1]
                : Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "..", "LocalToolData", "LibraryDeskAudit"));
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

        /// <summary>Presses the desk at a screen point (through the EventSystem: the desk must be the thing on top).</summary>
        static bool Press(SidLibraryDesk b, Vector2 screen)
        {
            b.TestPointer(screen, true);
            var go = TopHit(screen, out var d);
            if (!go || go.name != "Scene") return false;
            ExecuteEvents.ExecuteHierarchy(go, d, ExecuteEvents.pointerDownHandler);
            return true;
        }

        IEnumerator Drag(SidLibraryDesk b, string from, string to, Action<bool> pressed)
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

        IEnumerator Tap(SidLibraryDesk b, string what, Action<bool> pressed)
        {
            var a = b.TestScreen(what);
            bool ok = Press(b, a);
            pressed?.Invoke(ok);
            yield return null; yield return null;
            b.TestPointer(a, false);
            yield return null; yield return null;
        }

        /// <summary>Helps the current patron, step by step, as a player: drags, or plain clicks.</summary>
        IEnumerator Serve(SidLibraryDesk b, string tag, bool clicks, Func<SidLibraryDesk.Act, IEnumerator> during = null)
        {
            int guard = 0;
            yield return WaitFor(() => !b.TestBusy, 4);
            while (!b.TestWaiting && b.TestAct != SidLibraryDesk.Act.Wait && guard++ < 16)
            {
                var a = b.TestAct; int before = b.TestStepIndex, count = b.TestSteps;
                bool pressed = false; string what;
                switch (a)
                {
                    case SidLibraryDesk.Act.Card:
                    case SidLibraryDesk.Act.Scan:
                        what = "wand"; if (clicks) yield return Tap(b, what, r => pressed = r); else yield return Drag(b, what, "drop", r => pressed = r); break;
                    case SidLibraryDesk.Act.Stamp: what = "stamp"; yield return Tap(b, what, r => pressed = r); break;
                    case SidLibraryDesk.Act.Sort:
                        what = "shelf" + (int)b.TestGenre;
                        if (clicks) yield return Tap(b, what, r => pressed = r); else yield return Drag(b, "book", what, r => pressed = r); break;
                    case SidLibraryDesk.Act.Find: what = "book"; if (clicks) yield return Tap(b, what, r => pressed = r); else yield return Drag(b, what, "drop", r => pressed = r); break;
                    case SidLibraryDesk.Act.Print: what = "stack"; if (clicks) yield return Tap(b, what, r => pressed = r); else yield return Drag(b, what, "printer", r => pressed = r); break;
                    default: what = "next"; if (clicks) yield return Tap(b, what, r => pressed = r); else yield return Drag(b, what, "handover", r => pressed = r); break;
                }
                Check(pressed, tag + ": the press on the " + what + " reaches the desk (" + a + ")");
                if (during != null) yield return during(a);
                yield return WaitFor(() => !b.TestBusy && (b.TestStepIndex > before || b.TestWaiting), 8);
                if (b.TestWaiting || before == count - 1) break;
                Check(b.TestStepIndex == before + 1, tag + ": " + a + " done (" + (clicks ? "click" : "drag") + ")");
                if (b.TestStepIndex == before) yield break;
            }
        }

        IEnumerator NextPatron(Func<SidLibraryDesk> d, float seconds = 25)
        {
            yield return WaitFor(() => d() && !d().TestWaiting && !d().TestBusy, seconds);
            yield return new WaitForSecondsRealtime(0.6f);
        }

        IEnumerator Run()
        {
            yield return new WaitForSecondsRealtime(5);
            var game = SidGame.I;
            game.NewGame("Library desk check", new SidLook());
            yield return new WaitForSecondsRealtime(6);
            var player = SidPlayer.I;
            SidWorld.I.clockRunning = false; SidSave.State.minutes = 11 * 60;
            var s = SidSave.State;
            var store = SidStore.Get(SidLibrary.StoreId);
            Check(store && store.outside && store.room, "the Sidney Library is in town");
            if (!store) { Finish(); yield break; }
            foreach (var art in new[] { "backdrop", "book_open", "spine", "slip", "card", "card_blank", "card_stack", "printer", "wand", "cradle", "monitor", "cart", "bell" }
                .Concat(SidLibraryDesk.Books.Select(x => "book_" + x.key)))
                Check(Resources.Load<Sprite>("LibraryDesk/" + art) || Resources.Load<Texture2D>("LibraryDesk/" + art), "desk art " + art + " is in the build");
            // requests: parsing and townsfolk's visits
            var rng = new System.Random(4);
            Check(SidLibraryDesk.Parse("Borrow: Knots and Nets", rng)?.book?.key == "knots" && SidLibraryDesk.Parse("Reserve: Stitches in Time", rng)?.kind == SidLibraryDesk.Kind.Hold
                && SidLibraryDesk.Parse("Library card", rng)?.kind == SidLibraryDesk.Kind.NewCard && SidLibraryDesk.Parse("Return a book", rng)?.book != null, "requests are read from their names (and a player's \"Return a book\" gets a book)");
            int twos = 0, cardsAlone = 0, bad = 0, n = 80; var kinds = new HashSet<SidLibraryDesk.Kind>();
            for (int i = 0; i < n; i++)
            {
                var bk = SidLibraryDesk.Basket(rng);
                var rs = bk.Select(x => SidLibraryDesk.Parse(x.name, rng)).ToList();
                foreach (var r in rs) if (r != null) kinds.Add(r.kind);
                if (rs.Count == 2) twos++;
                if (rs.Any(r => r == null) || rs.Count < 1 || rs.Count > 2 || (rs.Count == 2 && (rs.Any(r => r.kind == SidLibraryDesk.Kind.NewCard) || rs[0].book == rs[1].book))) bad++;
                if (rs.Count == 1 && rs[0].kind == SidLibraryDesk.Kind.NewCard) cardsAlone++;
            }
            Check(bad == 0 && kinds.Count == 5 && twos > 5 && twos < n / 2, "visits hold one or two requests of all five kinds, a new card always alone (" + twos + " of " + n + " have two)");

            // ---- into the library and onto the desk
            SidCamera.I.mode = SidCamera.CamMode.Follow;
            player.Teleport(store.outside.position, store.outside.eulerAngles.y + 180);
            yield return new WaitForSecondsRealtime(0.5f);
            yield return WaitFor(() => player.Target && player.Target.kind == SidKind.Door, 4);
            var door = player.Target;
            if (door && door.kind == SidKind.Door) game.Interact(door);
            yield return WaitFor(() => SidRoom.Current == store.room, 6);
            yield return new WaitForSecondsRealtime(1f);
            Check(SidRoom.Current == store.room, "walked into the Sidney Library");
            int coins0 = s.coins, checkouts0 = s.jobCheckouts, pay = SidJobs.PayFor(SidJob.Cashier);
            Check(SidJobs.Start(SidJob.Cashier, SidLibrary.StoreId), "the librarian shift starts");
            yield return WaitFor(() => SidLibraryDesk.IsOpen, 6);
            var b = SidLibraryDesk.Current;
            Check(b, "starting the shift opens the front desk");
            if (!b) { Finish(); yield break; }
            Check(game.Mode == SidGame.GameMode.Minigame, "the desk takes the controls");
            yield return new WaitForSecondsRealtime(0.8f);
            Check(b.TestModal && b.TestModalKind == "intro", "the first visit opens with Rowan's welcome card");
            yield return Capture("01-welcome", 0.6f);
            var go = b.TestButton("Button Open the desk");
            Check(go, "the welcome card has Open the desk!");
            if (go) Info("Open the desk! click hit " + Click(Centre(go)));
            yield return null;
            Check(!b.TestModal && s.Flag("libdesk_intro"), "Open the desk! closes the card (and it won't show again)");
            yield return Capture("02-waiting", 0.2f);

            // ---- the first patron: the tutorial
            yield return NextPatron(() => SidLibraryDesk.Current);
            Check(!b.TestWaiting, "a patron comes to the desk (" + b.TestCustomer + ")");
            var t0 = b.TestTicket;
            Check(t0 != null && t0.requests.Count == 1 && t0.requests[0].kind == SidLibraryDesk.Kind.Borrow && b.TestStepList == "Card, Scan, Stamp, Hand",
                "the first patron ever borrows one book: card, scan, stamp, hand over (" + b.TestStepList + ")");
            yield return new WaitForSecondsRealtime(1.2f);
            Check(b.TestCoach && b.TestHand && b.TestGlow, "the first step is taught: Rowan's tip, the glow and the hand");
            Check(b.TestHint.Contains("card"), "the hint line says what to do (\"" + b.TestHint + "\")");
            Check(b.TestStars == 3 && b.TestMood == "+" + SidLibraryDesk.BonusFor(3) + " bonus", "the patron starts happy: 3 stars, the best bonus on the badge (" + b.TestMood + ")");
            yield return Capture("03-tutorial-first-step", 0.1f);
            bool pr = false;
            yield return Tap(b, "stamp", r => pr = r);
            Check(pr && b.TestAct == SidLibraryDesk.Act.Card && (b.TestToast ?? "").Contains("Not that one"), "the stamp before the card is refused with a hint (\"" + b.TestToast + "\")");
            // the wand dropped short goes back
            var far = b.StageToScreen(new Vector2(1200, 470));
            pr = Press(b, b.TestScreen("wand"));
            for (int i = 1; i <= 10; i++) { b.TestPointer(Vector2.Lerp(b.TestScreen("wand"), far, i / 10f), true); yield return null; }
            b.TestPointer(far, false);
            yield return null; yield return null;
            yield return WaitFor(() => !b.TestBusy, 3); yield return new WaitForSecondsRealtime(0.3f);
            Check(pr && b.TestAct == SidLibraryDesk.Act.Card && b.TestStepIndex == 0, "the wand waved over nothing goes back to its cradle (\"" + b.TestToast + "\")");
            yield return Drag(b, "wand", "drop", r => pr = r);
            yield return WaitFor(() => !b.TestBusy, 4);
            Check(pr && b.TestAct == SidLibraryDesk.Act.Scan && b.TestScreenText.Contains(t0.who), "the wand on the card: beep, the patron's name on the screen (" + b.TestScreenText + ")");
            yield return Capture("04-card-scanned", 0.1f);
            yield return Serve(b, "tutorial", false, a => a == SidLibraryDesk.Act.Stamp ? Capture("05-stamp", 0.05f) : a == SidLibraryDesk.Act.Hand ? Capture("06-handed", 0.5f) : null);
            yield return WaitFor(() => b.TestWaiting, 6);
            Check(b.TestLastStars == 3 && b.TestLastBonus == SidLibraryDesk.BonusFor(3), "the tutorial visit earns 3 stars and the full bonus (Rowan's tips don't count against the time): " + b.TestLastStars + " stars, bonus " + b.TestLastBonus);
            int expect = coins0 + pay + b.TestLastBonus;
            Check(s.coins == expect && s.jobCheckouts == checkouts0 + 1, "the visit pays the job once, plus the bonus (" + (s.coins - coins0) + " coins, " + (s.jobCheckouts - checkouts0) + " task)");
            foreach (var st in new[] { "card", "scan", "stamp", "hand" }) Check(s.Flag("libdesk_" + st), "step learned: " + st);

            // ---- a return, sorted onto the cart
            yield return NextPatron(() => SidLibraryDesk.Current);
            b.TestOrder("Return: The Picnic on Pier Street");
            yield return WaitFor(() => !b.TestBusy, 4);
            Check(b.TestStepList == "Scan, Sort" && !b.TestCoach, "a return: scan it in, then shelve it (the wand is known: Rowan stays quiet) (" + b.TestStepList + ")");
            yield return Tap(b, "wand", r => pr = r);
            yield return WaitFor(() => !b.TestBusy, 4);
            Check(b.TestAct == SidLibraryDesk.Act.Sort && b.TestCoach && b.TestScreenText.Contains("Returned"), "scanned back in; Rowan explains the cart's colours (" + b.TestScreenText + ")");
            yield return Capture("07-sort", 0.3f);
            int cart0 = b.TestOnCart;
            yield return Drag(b, "book", "shelf2", r => pr = r);
            yield return WaitFor(() => !b.TestBusy, 3);
            Check(b.TestAct == SidLibraryDesk.Act.Sort && (b.TestToast ?? "").Contains("Stories"), "the wrong shelf is refused, naming the right one (\"" + b.TestToast + "\")");
            yield return Drag(b, "book", "shelf0", r => pr = r);
            yield return WaitFor(() => b.TestWaiting || !b.TestBusy, 6);
            Check(b.TestOnCart == cart0 + 1, "it stands on the Stories shelf of the cart");
            yield return Capture("08-sorted", 0.2f);
            yield return WaitFor(() => b.TestWaiting, 6);
            expect += pay + b.TestLastBonus;
            Check(s.coins == expect && s.Flag("libdesk_sort"), "a return pays like any visit (bonus " + b.TestLastBonus + ")");

            // ---- a hold: find it on the holds shelf
            yield return NextPatron(() => SidLibraryDesk.Current);
            b.TestOrder("Pick up: Stitches in Time");
            yield return WaitFor(() => !b.TestBusy, 4);
            Check(b.TestStepList == "Find, Card, Scan, Stamp, Hand", "a hold: find it, then card, scan, stamp, hand over (" + b.TestStepList + ")");
            int mine = b.TestHoldSlot(true), other = b.TestHoldSlot(false);
            Check(mine >= 0 && b.TestHoldName(mine) == b.TestCustomer && other >= 0 && b.TestHoldName(other) != b.TestCustomer, "the holds shelf has the patron's book among others (" + string.Join(", ", Enumerable.Range(0, 3).Select(b.TestHoldName)) + ")");
            yield return Capture("09-holds", 0.3f);
            yield return Tap(b, "hold" + other, r => pr = r);
            Check(b.TestAct == SidLibraryDesk.Act.Find && (b.TestToast ?? "").Contains("That one's for"), "someone else's hold is refused (\"" + b.TestToast + "\")");
            yield return Serve(b, "hold", false, a => a == SidLibraryDesk.Act.Find ? Capture("10-found", 0.2f) : null);
            yield return WaitFor(() => b.TestWaiting, 6);
            expect += pay + b.TestLastBonus;
            Check(s.coins == expect && s.Flag("libdesk_find"), "the hold visit pays (bonus " + b.TestLastBonus + ")");

            // ---- a new library card
            yield return NextPatron(() => SidLibraryDesk.Current);
            b.TestOrder("Library card");
            yield return WaitFor(() => !b.TestBusy, 4);
            Check(b.TestStepList == "Print, Hand", "a new member: print the card, hand it over (" + b.TestStepList + ")");
            yield return Drag(b, "stack", "printer", r => pr = r);
            yield return WaitFor(() => !b.TestBusy, 5);
            Check(pr && b.TestAct == SidLibraryDesk.Act.Hand && b.TestNewCardName == b.TestCustomer, "a blank card into the printer comes out with their name (" + b.TestNewCardName + ")");
            yield return Capture("11-new-card", 0.2f);
            yield return Serve(b, "card", true, null);
            yield return WaitFor(() => b.TestWaiting, 6);
            expect += pay + b.TestLastBonus;
            Check(s.coins == expect && s.Flag("libdesk_print"), "the new-card visit pays (bonus " + b.TestLastBonus + ")");

            // ---- two requests, with plain clicks
            yield return NextPatron(() => SidLibraryDesk.Current);
            b.TestOrder("Return: Knots and Nets", "Renew: The Tidal Quilt");
            yield return WaitFor(() => !b.TestBusy, 4);
            Check(b.TestStepList == "Scan1, Sort1, Card2, Scan2, Stamp2, Hand2", "two requests: the return first, then the renewal (" + b.TestStepList + ")");
            yield return Capture("12-two-requests", 0.3f);
            yield return Serve(b, "two", true, a => a == SidLibraryDesk.Act.Stamp ? Capture("13-renewed", 0.05f) : null);
            yield return WaitFor(() => b.TestWaiting, 6);
            expect += pay + b.TestLastBonus;
            Check(s.coins == expect, "two requests, one payment (bonus " + b.TestLastBonus + ")");

            // ---- a slow visit: a star (and some of the bonus) goes
            yield return NextPatron(() => SidLibraryDesk.Current);
            b.TestOrder("Borrow: A Year of Sweet Peas");
            yield return new WaitForSecondsRealtime(0.3f);
            b.TestAge(b.TestPatience + 0.5f);
            yield return new WaitForSecondsRealtime(0.4f);
            Check(b.TestStars == 2 && b.TestMood == "+" + SidLibraryDesk.BonusFor(2) + " bonus" && (b.TestToast ?? "").Contains("waiting"), "a long wait costs a star, and the badge shows the smaller bonus (" + b.TestMood + ", \"" + b.TestToast + "\")");
            yield return Capture("14-lost-star", 0.2f);
            yield return Serve(b, "slow", true, null);
            yield return WaitFor(() => b.TestWaiting, 6);
            expect += pay + b.TestLastBonus;
            Check(b.TestLastStars == 2 && b.TestLastBonus == SidLibraryDesk.BonusFor(2) && s.coins == expect, "the slow visit pays with 2 stars' bonus (" + b.TestLastBonus + ")");

            // ---- a townsperson's own requests, idling first
            yield return NextPatron(() => SidLibraryDesk.Current);
            Info("random patron " + b.TestCustomer + ": " + string.Join(", ", b.TestTicket.requests.Select(r => r.Name)) + " (" + b.TestStepList + ")");
            yield return Capture("15-random-patron", 1.0f);
            yield return new WaitForSecondsRealtime(1.5f);
            Check(!b.TestGlow && !b.TestHand, "a known step waits quietly at first");
            yield return new WaitForSecondsRealtime(2.5f);
            Check(b.TestGlow && !b.TestHand, "after a few idle seconds the next thing glows");
            yield return new WaitForSecondsRealtime(5.5f);
            yield return WaitFor(() => b.TestHand, 2);
            Check(b.TestHand, "after longer the hand shows the move");
            yield return Capture("16-idle-hint", 0.3f);
            yield return Serve(b, "random", false, null);
            yield return WaitFor(() => b.TestWaiting, 6);
            Check(b.TestWaiting && b.TestLastPay > 0, "the random patron is helped (" + b.TestLastStars + " stars, bonus " + b.TestLastBonus + ")");
            expect += pay + b.TestLastBonus;
            Check(SidJobs.ShiftEarned == s.coins - coins0 && s.coins == expect, "the shift's earnings include the bonuses (" + SidJobs.ShiftEarned + ")");

            // ---- a break, and back with E at the desk
            var exit = b.TestTopButton("Button Exit");
            Check(exit, "the top bar has Exit");
            if (exit) Info("Exit click hit " + Click(Centre(exit)));
            yield return null;
            Check(b.TestModal && b.TestModalKind == "leave", "Exit asks first (keep going / take a break / end shift)");
            yield return Capture("17-leave", 0.3f);
            var brk = b.TestButton("Button Take a break");
            if (brk) Click(Centre(brk));
            yield return new WaitForSecondsRealtime(0.5f);
            Check(!SidLibraryDesk.IsOpen && game.Mode == SidGame.GameMode.Play && SidJobs.Current == SidJob.Cashier, "Take a break closes the desk; the shift goes on");
            var serve = SidInteractable.All.FirstOrDefault(i => i && i.kind == SidKind.Job && i.id == "cashier:serve:" + SidLibrary.StoreId);
            Check(serve && serve.verb == "Front desk", "the desk's prompt is the front desk (" + (serve ? serve.Prompt : "none") + ")");
            if (serve) game.Interact(serve);
            yield return WaitFor(() => SidLibraryDesk.IsOpen, 3);
            b = SidLibraryDesk.Current;
            Check(b && !b.TestModal, "E at the desk opens it again (no welcome card the second time)");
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
            Check(!SidLibraryDesk.IsOpen && SidJobs.Current == SidJob.None && game.Mode == SidGame.GameMode.Play, "End shift closes the desk and ends the job");
            yield return Capture("18-after-shift", 0.4f);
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
