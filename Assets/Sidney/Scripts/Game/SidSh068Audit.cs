using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace SidneyHarbor.Game
{
    /// <summary>Opt-in acceptance checks for SH-068 (-sidneySh068Audit folder, with an isolated -sidneySaveDir): a new home
    /// starts with only its bed, wardrobe and TV (and the last of each cannot be put away); the TV plays; the Department
    /// Store has free pieces and a working "Show free" filter (a free piece goes to the bag for nothing); a chore started
    /// from its note on the board pays its coins once; the HUD's chores list takes the pointer and starts the chore; the
    /// kitchen's cards; the tea game played through; the dishes game played through from the sink.  Writes checks.txt
    /// and pictures to the folder, then quits (exit code 0 = pass).</summary>
    public sealed class SidSh068Audit : MonoBehaviour
    {
        readonly List<string> lines = new List<string>();
        string folder;
        int failures, errors;
        SidGame Game => SidGame.I;
        SidHousing Housing => SidHousing.I;
        bool Playing => Game && Game.Started && Game.Mode == SidGame.GameMode.Play;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (SidSave.Arg("-sidneySh068Audit") != null && SidSave.Arg("-sidneySaveDir") != null)
                new GameObject("SH-068 checks").AddComponent<SidSh068Audit>();
        }
        void Awake()
        {
            folder = Path.GetFullPath(SidSave.Arg("-sidneySh068Audit"));
            Directory.CreateDirectory(folder);
            Application.logMessageReceived += Log;
            StartCoroutine(Guarded());
            StartCoroutine(Watchdog());
        }
        void OnDestroy() { Application.logMessageReceived -= Log; }
        void Log(string message, string stack, LogType type)
        {
            if (type != LogType.Error && type != LogType.Exception) return;
            errors++; Write("ERROR " + message + (type == LogType.Exception ? " " + stack.Split('\n').FirstOrDefault() : ""));
        }
        void Write(string line) { lines.Add(line); try { File.WriteAllLines(Path.Combine(folder, "checks.txt"), lines); } catch { } }
        void Check(bool ok, string label) { if (!ok) failures++; Write((ok ? "PASS " : "FAIL ") + label); }
        void Info(string label) => Write("INFO " + label);
        IEnumerator Until(System.Func<bool> predicate, float seconds = 30)
        {
            float end = Time.realtimeSinceStartup + seconds;
            while (!predicate() && Time.realtimeSinceStartup < end) yield return null;
        }
        IEnumerator Watchdog() { yield return new WaitForSecondsRealtime(900); Check(false, "finished within fifteen minutes"); Finish(); }
        void Finish()
        {
            Write("RESULT " + (failures == 0 && errors == 0 ? "PASS" : "FAIL") + " failures=" + failures + " errors=" + errors);
            Application.Quit(failures == 0 && errors == 0 ? 0 : 1);
#if UNITY_EDITOR
            UnityEditor.EditorApplication.Exit(failures == 0 && errors == 0 ? 0 : 1);
#endif
        }
        IEnumerator Guarded()
        {
            var run = Run();
            while (true)
            {
                object step;
                try { if (!run.MoveNext()) break; step = run.Current; }
                catch (System.Exception e) { errors++; Write("ERROR the checks stopped: " + e.GetType().Name + " " + e.Message + " " + (e.StackTrace ?? "").Split('\n').FirstOrDefault()); break; }
                yield return step;
            }
            Finish();
        }
        /// <summary>The whole screen, UI included.</summary>
        IEnumerator Shot(string name, float wait = 0.6f)
        {
            yield return new WaitForSecondsRealtime(wait);
            yield return new WaitForEndOfFrame();
            var shot = ScreenCapture.CaptureScreenshotAsTexture();
            File.WriteAllBytes(Path.Combine(folder, name + ".png"), shot.EncodeToPNG());
            Destroy(shot);
            yield return null;
        }

        IEnumerator Run()
        {
            yield return new WaitForSecondsRealtime(4);
            // ---- the catalog: three essentials, nothing else mandatory
            Check(SidCatalog.Get(SidHomeEssentials.TvItem) is SidItem tv && tv.essential == SidHomeEssentials.Tv, "the classic TV is in the catalog as the home's TV");
            Check(SidHomeEssentials.Role(SidHomeEssentials.WardrobeItem) == SidHomeEssentials.Wardrobe && SidHomeEssentials.Role(SidHomeEssentials.BedItem) == SidHomeEssentials.Bed,
                "the double bed and the dresser are the home's bed and wardrobe");
            foreach (var id in new[] { "furn_kitchen_counter", "furn_stove", "furn_fridge", "furn_sewing_table" })
                Check(SidHomeEssentials.Role(id) == "", id + " is no longer a piece every home must keep");

            Game.NewGame("SH-068 test", new SidLook { modelId = SidLooks.DefaultModel });
            yield return Until(() => Playing, 150);
            Check(Playing, "a fresh adventure starts");
            if (!Playing) yield break;
            SidWorld.I.clockRunning = false; SidSave.State.minutes = 660;
            yield return new WaitForSecondsRealtime(2);
            if (SidTutorial.Busy) { SidTutorial.Abandon(); yield return null; Info("the guided tour was put away"); }
            var s = SidSave.State;
            s.coins = Mathf.Max(s.coins, 5000);

            // ---- a new home: only the bed, the wardrobe and the TV
            var lot = Housing.Mine != null ? Housing.Mine.plot : Housing.plots.FirstOrDefault(p => p != null && p.types.Contains("primrose") && Housing.IsFree(p.id));
            if (Housing.Mine == null && lot != null) Housing.TestClaim(lot.id, "primrose");
            yield return Until(() => Housing.Mine != null && !Housing.Building, 60);
            var home = Housing.Mine;
            Check(home != null, "a home is built" + (home != null ? " (" + home.type.id + " on " + home.plot.id + ")" : ""));
            if (home == null) yield break;
            yield return new WaitForSecondsRealtime(1);
            var items = home.ctx.items.Where(p => p.item != SidDoormat.Item).ToList();      // (and its doormat, SH-099)
            var roles = items.Select(p => SidHomeEssentials.Role(p.item)).ToList();
            Info("the new home holds: " + string.Join(", ", items.Select(p => p.item)));
            Check(roles.Count(r => r == SidHomeEssentials.Bed) == 1 && roles.Count(r => r == SidHomeEssentials.Wardrobe) == 1 && roles.Count(r => r == SidHomeEssentials.Tv) == 1,
                "it has one bed, one wardrobe and one TV");
            Check(roles.All(r => r != ""), "and nothing else: no ready-made furniture (" + items.Count + " pieces)");

            Check(Housing.TestEnter(), "the front door opens");
            yield return Until(() => Playing && Housing.InsideHouse, 10);
            yield return new WaitForSecondsRealtime(1.2f);
            Check(Housing.InsideHouse, "inside the new home");
            yield return Shot("01-unfurnished-home");
            var furniture = Object.FindObjectsByType<SidFurniture>(FindObjectsSortMode.None).Where(f => f.home == home.ctx).ToList();
            var tvPiece = furniture.FirstOrDefault(f => SidHomeEssentials.Role(f.item) == SidHomeEssentials.Tv);
            var bedPiece = furniture.FirstOrDefault(f => SidHomeEssentials.Role(f.item) == SidHomeEssentials.Bed);
            string why = null;
            Check(tvPiece && !SidHome.CanPutAway(tvPiece, out why) && !string.IsNullOrEmpty(why), "the only TV cannot be put away: " + why);
            Check(bedPiece && bedPiece.GetComponentsInChildren<SidInteractable>().Any(i => i.kind == SidKind.Seat) && bedPiece.GetComponentsInChildren<SidInteractable>().Any(i => i.kind == SidKind.Bed),
                "the bed can be slept in and sat on (a seat even in an empty home)");
            var fixtures = home.plot.frame ? home.plot.frame.GetComponentsInChildren<Transform>(true).Where(t => t.name.StartsWith("Fixtures")).ToList() : new List<Transform>();
            Check(fixtures.All(f => !f.gameObject.activeInHierarchy), "no built-in TV fixture left in the room (" + fixtures.Count + " retired)");

            // ---- the TV
            var tvSpot = tvPiece ? tvPiece.GetComponentsInChildren<SidInteractable>().FirstOrDefault(i => i.kind == SidKind.Tv) : null;
            Check(tvSpot, "the TV has a Watch TV spot");
            if (tvSpot)
            {
                Game.Interact(tvSpot);
                yield return Until(() => SidTv.IsOpen, 10);
                Check(SidTv.IsOpen && !string.IsNullOrEmpty(SidTv.Current.ChannelName), "Watch TV opens the TV (" + (SidTv.IsOpen ? SidTv.Current.ChannelName : "closed") + ")");
                yield return Shot("02-tv");
                if (SidTv.IsOpen)
                {
                    int ch = SidTv.Current.ChannelIndex;
                    var next = SidUI.RootRT.GetComponentsInChildren<Button>().FirstOrDefault(b => b.GetComponentInChildren<Text>()?.text?.Contains("Channel  ▶") == true);
                    if (next) next.onClick.Invoke();
                    yield return null;
                    Check(SidTv.IsOpen && SidTv.Current.ChannelIndex != ch, "the remote changes the channel (" + SidTv.Current.ChannelName + ")");
                    SidTv.Current.Quit();
                }
                yield return Until(() => Playing, 5);
            }

            // ---- chores: started from the note, paid once
            var today = SidChores.Today();
            Check(today.Count > 0, "there are chores today (" + string.Join(", ", today.Select(e => e.id)) + ")");
            var boardSpot = SidInteractable.All.FirstOrDefault(it => it && it.kind == SidKind.Chores && it.isActiveAndEnabled && home.ctx.Contains(it.transform.position, -.6f));
            Check(boardSpot, "the chore board hangs in the home");
            if (boardSpot && today.Count > 0)
            {
                var view = SidRoomView.Of(home.ctx);
                var local = home.ctx.ToLocal(boardSpot.transform.position);
                Info("the board hangs at " + local.ToString("F2") + " in room " + (view ? view.RoomAt(local) : -1) + "; the player stands at " + home.ctx.ToLocal(SidPlayer.I.transform.position).ToString("F2"));
                // it can be seen from the door: drawn (not cut away with a wall) and on screen
                var cam = SidCamera.I.cam;
                var parts = SidChoreBoardSpot.RenderersOf(home.ctx);
                var drawn = parts.Where(r => r && r.enabled && r.gameObject.activeInHierarchy && r.shadowCastingMode != UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly && !r.forceRenderingOff).ToList();
                var vp = cam.WorldToViewportPoint(boardSpot.transform.position);
                Check(parts.Count > 0 && drawn.Count == parts.Count && vp.z > 0 && vp.x > 0.03f && vp.x < 0.97f && vp.y > 0.03f && vp.y < 0.97f,
                    "the chore board is drawn and on screen as you come in (" + drawn.Count + " of " + parts.Count + " parts drawn, at " + ((Vector2)vp).ToString("F2") + ")");
                var board = SidChoreBoard.Open(boardSpot);
                yield return null; yield return null;
                var chore = today.First(e => !SidChores.IsDone(e.id));
                Check(board && board.NoteCount == today.Count, "the board shows today's " + today.Count + " notes");
                yield return Shot("03-chore-board");
                int coins = s.coins, pay = SidChores.RewardFor(chore.id);
                Check(pay > 0 && pay == chore.coins, chore.title + " pays " + pay + " coins");
                Check(board.TestNoteStart(chore.id), "the note's own Start button");
                yield return null;
                Check(board.InGame && board.Game?.Entry?.id == chore.id, "and the chore starts straight away");
                yield return Shot("04-chore-started");
                board.TestComplete();
                yield return new WaitForSecondsRealtime(1.2f);
                Check(s.coins == coins + pay + (SidChores.LastBonus ? SidChores.AllDoneBonus : 0) && SidChores.IsDone(chore.id), "finishing it pays " + pay + " coins (" + coins + " -> " + s.coins + ")");
                Check(SidChores.EarnedToday >= pay, "the board counts today's earnings (" + SidChores.EarnedToday + ")");
                yield return Shot("05-chore-paid");
                int after = s.coins;
                board.TestToBoard(); yield return new WaitForSecondsRealtime(0.3f);
                Check(!board.Launch(chore) && !board.InGame, "a chore done today can't be played again (its card says so)");
                yield return Shot("05b-done-card", 0.3f);
                board.TestCloseCard(); yield return null;
                Check(s.coins == after, "and nothing more is paid");
                Check(!board.BoardView.GetComponentsInChildren<Button>(true).Any(b => b.name.Contains("All chores") || b.name.Contains("Today")), "the board has no All chores / Today's list toggle");
                board.Quit();
                yield return Until(() => Playing, 5);

                // the HUD's list: the rows take the pointer and start the chore
                var next = SidChores.Today().FirstOrDefault(e => !SidChores.IsDone(e.id) && e.id != "laundry");
                if (next != null)
                {
                    // (the HUD comes back a moment after the board has gone)
                    yield return Until(() => SidPhoneScreen.HudShowing && SidPhoneScreen.Settled && SidPhoneScreen.TakesPointer("Quest"), 8);
                    Check(SidPhoneScreen.TakesPointer("Quest"), "the HUD is back after the board and its Quest button takes the pointer");
                    SidPhoneScreen.TestClick("Quest");
                    yield return Until(() => SidPhoneScreen.QuestsOpen && SidPhoneScreen.Settled, 5);
                    SidPhoneScreen.Press("quests:tab:home");
                    yield return new WaitForSecondsRealtime(0.8f);
                    Check(SidPhoneScreen.QuestsOpen && SidPhoneScreen.QuestList == "home", "the Quest button opens Home Tasks");
                    yield return Shot("06-hud-chores");
                    Check(SidPhoneScreen.TakesPointer("Quest button " + next.id), "Go for " + next.title + " takes the pointer");
                    Check(SidPhoneScreen.TestClick("Quest button " + next.id), "click it");
                    yield return Until(() => SidChoreBoard.IsOpen && SidChoreBoard.Current.InGame, 25);
                    Check(SidChoreBoard.IsOpen && SidChoreBoard.Current.InGame && SidChoreBoard.Current.Game.Entry.id == next.id, "clicking Go starts " + next.title);
                    if (SidChoreBoard.IsOpen) SidChoreBoard.Current.Quit();
                    yield return Until(() => Playing, 5);
                }
                else Info("no chore left for the HUD list check");
            }

            // ---- a stove: Cook (the picnic) and the kettle (Make tea) are two prompts
            string stoveUid = null;
            foreach (var w in home.ctx.layout.walls)
            {
                for (float k = 0.3f; k <= 0.7f && stoveUid == null; k += 0.2f)
                {
                    var at = Vector2.Lerp(w.a, w.b, k) + w.inward * 0.45f;
                    stoveUid = SidDecor.TestPlace("furn_stove", new Vector3(at.x, 0, at.y), Mathf.Atan2(w.inward.x, w.inward.y) * Mathf.Rad2Deg);
                }
                if (stoveUid != null) break;
            }
            Check(stoveUid != null, "a stove placed in the home" + (stoveUid == null ? " (" + SidDecor.LastTestError + ")" : ""));
            yield return null;
            var stove = Object.FindObjectsByType<SidFurniture>(FindObjectsSortMode.None).FirstOrDefault(f => f.uid == stoveUid);
            var spots = stove ? stove.GetComponentsInChildren<SidInteractable>() : new SidInteractable[0];
            Check(spots.Any(i => i.kind == SidKind.Kitchen && i.verb == "Cook") && spots.Any(i => i.kind == SidKind.Tea && i.verb == "Make tea"),
                "the stove offers Cook and, on its kettle, Make tea (" + string.Join(", ", spots.Select(i => i.verb)) + ")");
            Check(SidCatalog.Shop("market").Any(i => i.id == "lettuce") && SidCatalog.Shop("market").Any(i => i.id == "tomato"), "the Fresh Market sells lettuce and tomatoes (for the picnic)");

            // Cook: the picnic game (no tea, no washing-up). Without the ingredients it says what is missing and where to get it
            foreach (var id in new[] { "bread", "lettuce", "tomato" }) s.Add(id, -s.Count(id));
            var cookSpot = spots.FirstOrDefault(i => i.kind == SidKind.Kitchen);
            if (cookSpot) Game.Interact(cookSpot); else SidWindows.Kitchen();
            yield return null; yield return null;
            var picnic = SidPicnic.Instance;
            Check(picnic && picnic.MissingShown && SidUI.RootRT.GetComponentsInChildren<Text>().Any(t => t.text.Contains("Fresh Market")),
                "Cook opens the picnic; with no bread or vegetables it says what's missing and where to get it");
            Check(!SidUI.RootRT.GetComponentsInChildren<Button>().Any(b => b.name.Contains("tea") || b.name.Contains("dishes")), "no tea or washing-up under Cook");
            yield return Shot("07-picnic-missing");
            if (SidPicnic.Instance) SidPicnic.Instance.Quit();
            yield return Until(() => Playing, 5);

            s.Add("bread", 1); s.Add("lettuce", 1);
            int picnics = s.Count("picnic"), coinsBeforePicnic = s.coins;
            if (cookSpot) Game.Interact(cookSpot); else SidWindows.Kitchen();
            yield return null; yield return null;
            picnic = SidPicnic.Instance;
            Check(picnic && !picnic.MissingShown, "with a loaf and a lettuce the picnic starts");
            if (picnic)
            {
                yield return Shot("07b-picnic-slice", 1.0f);
                var seen = new List<SidPicnic.Step>();
                for (int i = 0; i < 20 && picnic && picnic.Current != SidPicnic.Step.Done; i++)
                {
                    yield return Until(() => !picnic.Busy, 3);
                    if (picnic.Current == SidPicnic.Step.Done) break;
                    if (!seen.Contains(picnic.Current))
                    {
                        seen.Add(picnic.Current);
                        if (picnic.Current == SidPicnic.Step.Fill) yield return Shot("07c-picnic-fill", 0.3f);
                        if (picnic.Current == SidPicnic.Step.Wrap)
                        {
                            picnic.TestHold(true);
                            yield return new WaitForSecondsRealtime(1.2f);
                            Check(picnic.TestWrap > 0.15f, "holding the sandwich wraps it (" + picnic.TestWrap.ToString("F2") + ")");
                            yield return Shot("07d-picnic-wrap", 0f);
                            picnic.TestHold(false);
                            yield return null;
                            continue;
                        }
                        if (picnic.Current == SidPicnic.Step.Pack) yield return Shot("07e-picnic-pack", 0.3f);
                        if (picnic.Current == SidPicnic.Step.Cover) yield return Shot("07f-picnic-cover", 0.3f);
                    }
                    picnic.TestStep();
                    yield return null;
                }
                yield return Until(() => picnic && picnic.ResultShown, 4);
                Check(seen.Count >= 5, "the steps: " + string.Join(" → ", seen));
                Check(picnic && picnic.ResultShown && s.Count("picnic") == picnics + 1 && s.Count("bread") == 0 && s.Count("lettuce") == 0,
                    "a picnic basket goes in the bag (the loaf and the lettuce are used)");
                Check(picnic && picnic.Paid == SidHomeTasks.Reward(SidHomeTasks.Picnic) && s.coins == coinsBeforePicnic + picnic.Paid, "the first picnic of the day pays " + (picnic ? picnic.Paid : 0) + " coins");
                yield return Shot("07g-picnic-done", 1.2f);
                var lovely = SidUI.RootRT.GetComponentsInChildren<Button>().FirstOrDefault(b => b.GetComponentInChildren<Text>()?.text == "Lovely!");
                lovely?.onClick.Invoke();
                yield return Until(() => Playing, 5);
                Check(Playing, "Lovely! goes back to the kitchen");
            }

            // tea: the coffee-bar style screen, every step as a careful player would
            int teas = s.Count("tea"), coinsBeforeTea = s.coins;
            var teaSpot = spots.FirstOrDefault(i => i.kind == SidKind.Tea);
            if (teaSpot) Game.Interact(teaSpot); else SidTea.Open();
            yield return null; yield return null;
            var tea = SidTea.Instance;
            Check(tea, "Make tea opens the tea screen");
            if (tea)
            {
                Check(SidUI.RootRT.GetComponentsInChildren<Button>().Any(b => b.name == "Button Exit") && SidUI.RootRT.GetComponentsInChildren<Text>().Any(t => t.text.StartsWith("Tea time")),
                    "it has the game's top bar: title and Exit");
                yield return new WaitForSecondsRealtime(1.2f);
                Check(tea.GlowOn("Tap") && tea.HandShown, "the first time, the tap glows and the hand shows what to do");
                yield return Shot("08-tea-fill");
                tea.TestHold(true);
                yield return new WaitForSecondsRealtime(1.2f);
                Check(tea.TestWater > 0.2f, "holding the tap fills the kettle (" + tea.TestWater.ToString("F2") + ")");
                yield return Shot("08b-tea-filling", 0f);
                tea.TestHold(false);
                yield return null;
                var seen = new List<SidTea.Step>();
                for (int i = 0; i < 12 && tea && tea.Current != SidTea.Step.Done; i++)
                {
                    seen.Add(tea.Current);
                    if (tea.Current == SidTea.Step.Pour)
                    {
                        tea.TestHold(true);
                        yield return new WaitForSecondsRealtime(1.4f);
                        Check(tea.TestCup > 0.05f, "holding the kettle pours (" + tea.TestCup.ToString("F2") + ")");
                        yield return Shot("09-tea-pour", 0f);
                        tea.TestHold(false);
                        yield return null;
                        if (tea.Current != SidTea.Step.Pour) continue;
                    }
                    if (tea.Current == SidTea.Step.Steep) yield return Shot("09b-tea-steep", 1.5f);
                    if (tea.Current == SidTea.Step.Extras) yield return Shot("09c-tea-extras", 0.5f);
                    tea.TestStep();
                    yield return null; yield return null;
                }
                Check(seen.Distinct().Count() >= 6, "the steps: " + string.Join(" → ", seen.Distinct()));
                Check(s.Count("tea") == teas + 1, "a cup of tea goes into the bag");
                Check(tea.ResultShown && tea.Paid == SidHomeTasks.Reward(SidHomeTasks.Tea) && s.coins == coinsBeforeTea + tea.Paid, "the first cup of the day pays " + tea.Paid + " coins");
                yield return Shot("10-tea-done");
                // another cup: no more coins today
                var again = SidUI.RootRT.GetComponentsInChildren<Button>().FirstOrDefault(b => b.GetComponentInChildren<Text>()?.text == "Another cup");
                Check(again, "the result offers Another cup");
                again?.onClick.Invoke();
                yield return null; yield return null;
                tea = SidTea.Instance;
                int coins2 = s.coins;
                for (int i = 0; i < 12 && tea && tea.Current != SidTea.Step.Done; i++) { tea.TestStep(); yield return null; }
                Check(tea && tea.ResultShown && tea.Paid == 0 && s.coins == coins2, "a second cup the same day pays nothing more");
                yield return Shot("10b-tea-again", 0.4f);
                if (SidTea.Instance) SidTea.Instance.Quit();
                yield return Until(() => Playing, 5);
            }

            // dishes from the sink: the household game, smoothed; it pays as today's chore when on the list, otherwise
            // the sink's own coins once a day
            int washed = s.dishesWashed, coinsBeforeSink = s.coins;
            bool dishesOnList = SidChores.IsToday("washingDishes"), dishesDone = SidChores.IsDone("washingDishes");
            int sinkPay = dishesOnList ? (dishesDone ? 0 : SidChores.RewardFor("washingDishes")) : SidHomeTasks.Reward(SidHomeTasks.Dishes);
            Info("washing-up is " + (dishesOnList ? "on today's list" + (dishesDone ? " (done)" : "") : "not on today's list") + ": the sink should pay " + sinkPay);
            SidDishes.Open();
            yield return Until(() => SidChoreBoard.IsOpen && SidChoreBoard.Current.InGame, 5);
            var dishes = SidChoreBoard.IsOpen ? SidChoreBoard.Current.Game as ChoreDishes : null;
            Check(dishes != null, "Wash the dishes opens the dishes game straight away");
            if (dishes != null)
            {
                yield return new WaitForSecondsRealtime(1.0f);
                Check(dishes.State == "Scrubbing", "the first dish slides into the sink by itself (" + dishes.State + ")");
                yield return Shot("11-dishes");
                for (int d = 0; d < dishes.Total && !dishes.IsCompleted; d++)
                {
                    yield return Until(() => dishes.State == "Scrubbing", 3);
                    dishes.TestScrubAll(); yield return null;
                    Check(dishes.State == "ReadyToRinse", "scrubbed: ready to rinse");
                    if (d == 0) yield return Shot("12-dishes-soapy", 0.2f);
                    dishes.TestRinse();
                    yield return Until(() => dishes.Racked > d || dishes.IsCompleted, 4);
                }
                yield return Until(() => dishes.IsCompleted, 4);
                Check(dishes.IsCompleted && dishes.Racked == dishes.Total, "all " + dishes.Total + " dishes in the rack: scrub, one click to rinse, and they rack themselves");
                yield return new WaitForSecondsRealtime(1.5f);
                Check(s.dishesWashed == washed + 1, "the washing-up is counted");
                int bonus = SidChores.LastBonus ? SidChores.AllDoneBonus : 0;
                Check(s.coins == coinsBeforeSink + sinkPay + bonus, "washing up at the sink pays " + sinkPay + " coins (" + coinsBeforeSink + " -> " + s.coins + ")");
                yield return Shot("13-dishes-done");
                var done = SidUI.RootRT.GetComponentsInChildren<Button>().FirstOrDefault(b => b.GetComponentInChildren<Text>()?.text == "Done");
                Check(done, "from the sink the done card says Done (not back to the board)");
                if (done) done.onClick.Invoke();
                yield return Until(() => Playing, 5);
                Check(Playing && !SidChoreBoard.IsOpen, "Done goes straight back to the kitchen");
            }

            // ---- the Department Store: free pieces and Show free
            var freeItems = SidDeptCatalog.Sections.SelectMany(x => x.items).Where(i => i.IsFree && i.Purchasable).ToList();
            Check(freeItems.Count >= 5, freeItems.Count + " free pieces in the store (" + string.Join(", ", freeItems.Take(6).Select(i => i.name)) + ")");
            var section = SidDeptCatalog.Sections.FirstOrDefault(x => x.items.Any(i => i.IsFree && i.Purchasable));
            if (section != null)
            {
                var shop = SidDeptShop.Open(section.id);
                yield return null; yield return null;
                Check(SidDeptShop.IsOpen && shop.FreeButtonLabel != null && shop.FreeButtonLabel.Contains("Show free"), "the shop has a Show free button (" + shop?.FreeButtonLabel + ")");
                int all = shop.CardCount;
                shop.PressShowFree(); yield return null;
                shop = SidDeptShop.Current;
                Check(SidDeptShop.FreeOnly && shop.CardCount > 0 && shop.CardItems.All(i => i.IsFree), "Show free lists only free pieces (" + shop.CardCount + " of " + all + ")");
                yield return Shot("14-store-show-free");
                var free = shop.CardItems.First();
                int have = s.Count(free.id), coins = s.coins;
                shop.Select(free.id); yield return null;
                Check(shop.DetailPriceShown == "Free", "the piece says Free (" + shop.DetailPriceShown + ")");
                shop.PressBuy(); yield return null;
                Check(s.Count(free.id) == have + 1 && s.coins == coins, "taking " + free.name + " puts it in the bag for nothing");
                shop = SidDeptShop.Current;
                if (shop) { shop.PressShowFree(); yield return null; }
                Check(!SidDeptShop.FreeOnly && SidDeptShop.Current.CardCount == all, "Show free again shows everything");
                SidDeptShop.CloseCurrent();
                yield return Until(() => Playing, 5);
            }
            else Check(false, "a section has free pieces");
        }
    }
}
