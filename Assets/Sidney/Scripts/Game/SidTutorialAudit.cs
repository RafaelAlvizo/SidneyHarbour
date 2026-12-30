using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine.UI;
using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>Play through Summer's tour from the title screen (her welcome screen, then the character screen) to the
    /// front door, as a player would (the marker, the buttons on the game's own screens), then skip, replay, Stay and
    /// explore, her two notes before the town, and Play tutorial again as a player who already has a character and has
    /// finished the tour.
    /// Run with -sidneyTutorialAudit &lt;folder&gt; -sidneySaveDir &lt;folder&gt;: checks.txt and screenshots land in the folder.</summary>
    public sealed class SidTutorialAudit : MonoBehaviour
    {
        readonly List<string> lines = new List<string>();
        string folder; int failures, errors, shot; bool finished;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (SidSave.Arg("-sidneyTutorialAudit") != null && SidSave.Arg("-sidneySaveDir") != null)
                new GameObject("Tutorial checks").AddComponent<SidTutorialAudit>();
        }
        void Awake()
        {
            folder = Path.GetFullPath(SidSave.Arg("-sidneyTutorialAudit")); Directory.CreateDirectory(folder);
            Application.logMessageReceived += Log;
            StartCoroutine(Run()); StartCoroutine(Watchdog());
        }
        void OnDestroy() { Application.logMessageReceived -= Log; SidPlayer.TestInput = Vector3.zero; SidPlayer.TestRun = false; SidDecor.TestMouse = false; SidDecor.TestNoAim = false; }
        void Log(string m, string s, LogType t) { if (t == LogType.Error || t == LogType.Exception) { errors++; Write("ERROR " + m + " " + s.Split('\n')[0]); } }
        void Write(string line) { lines.Add(line); File.WriteAllLines(Path.Combine(folder, "checks.txt"), lines); }
        void Check(bool ok, string label) { if (!ok) failures++; Write((ok ? "PASS " : "FAIL ") + label); }
        IEnumerator Watchdog() { yield return new WaitForSecondsRealtime(900); if (!finished) { Check(false, "completes within fifteen minutes (stuck at step " + Step + ")"); Finish(); } }
        void Finish()
        {
            if (finished) return; finished = true;
            Time.timeScale = 1;
            SidPlayer.TestInput = Vector3.zero; SidPlayer.TestRun = false;
            Write("RESULT " + (failures == 0 && errors == 0 ? "PASS" : "FAIL") + " failures=" + failures + " errors=" + errors);
            Application.Quit(failures == 0 && errors == 0 ? 0 : 1);
        }

        static SidTutorial.Step Step => SidTutorial.I ? SidTutorial.I.Current : (SidTutorial.Step)(-1);
        IEnumerator Until(System.Func<bool> p, float s = 30) { float end = Time.realtimeSinceStartup + s; while (!p() && Time.realtimeSinceStartup < end) yield return null; }
        /// <summary>The screen as the player sees it (UI Toolkit screens included).</summary>
        IEnumerator Shot(string name, float wait = .6f)
        {
            yield return new WaitForSecondsRealtime(wait);
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) yield break;
            yield return new WaitForEndOfFrame();
            var image = ScreenCapture.CaptureScreenshotAsTexture();
            File.WriteAllBytes(Path.Combine(folder, (++shot).ToString("00") + "-" + name + ".png"), image.EncodeToPNG());
            Destroy(image);
            yield return null;
        }

        /// <summary>A button Summer shows now (her stop's buttons wait for her word of praise to finish).</summary>
        static bool Shown(Button b) => b && b.isActiveAndEnabled && b.interactable;

        void Press(Button b, string label)
        {
            bool ok = b && b.isActiveAndEnabled && b.interactable;
            Check(ok, label);
            if (ok) b.onClick.Invoke();
        }

        Button Find(string label) => SidUI.RootRT.GetComponentsInChildren<Button>()
            .FirstOrDefault(b => b.GetComponentInChildren<Text>()?.text == label);
        Button FindStart(string label) => SidUI.RootRT.GetComponentsInChildren<Button>()
            .FirstOrDefault(b => b.GetComponentInChildren<Text>() is Text t && t.text.StartsWith(label));

        IEnumerator At(SidTutorial.Step step, float limit = 12)
        {
            yield return Until(() => SidTutorial.Active && Step == step, limit);
            yield return null; yield return null;
            Check(SidTutorial.Active && Step == step, "Reached " + step + " (now " + Step + ", " + SidGame.I.Mode + ")");
            if (Step != step) Finish();
        }

        /// <summary>Summer's own words for the stop (after any word of praise).</summary>
        IEnumerator Says(string part, string label)
        {
            var tour = SidTutorial.I;
            yield return Until(() => tour.Words.Contains(part), 6);
            Check(tour.Words.Contains(part), label + " · “" + tour.Words + "”");
        }

        /// <summary>SH-092: Ok is clicked with a pointer that goes through the event system (SidTestPointer), not called:
        /// at its right-hand end and as soon as it is up, where a click was lost while her words were still settling.
        /// The one click must reach the button.</summary>
        SidTestPointer pointer; Button hookedOk; int okClicks;
        IEnumerator ClickOk(string label)
        {
            var ok = SidTutorial.I.ContinueButton;
            if (!pointer) pointer = SidTestPointer.Install();
            if (!pointer) { Check(false, label + ": no pointer for the click on Ok"); ok.onClick.Invoke(); yield break; }
            if (hookedOk != ok) { hookedOk = ok; ok.onClick.AddListener(() => okClicks++); }
            int before = okClicks;
            var box = SidTestPointer.OnScreen((RectTransform)ok.transform);
            var at = new Vector2(box.xMax - 6, box.center.y);
            string under = SidTestPointer.Under(at);
            yield return pointer.Click(at, at);
            bool heard = okClicks == before + 1;
            Check(heard, label + ": Ok takes a click at its right-hand end, the first time" + (heard ? "" : " (under the pointer: " + under + ")"));
            // (the pointer rests on nothing between her stops)
            yield return pointer.Leave();
            if (!heard && ok && ok.isActiveAndEnabled) ok.onClick.Invoke();
        }

        /// <summary>Ok under her words (twice when a word of praise comes first): her words go, the task bar and the
        /// marker come.</summary>
        IEnumerator Continue(string label, bool marker = true)
        {
            var tour = SidTutorial.I;
            yield return Until(() => tour.ContinueButton && tour.ContinueButton.isActiveAndEnabled, 4);
            bool waited = !tour.MarkerShown;
            for (int i = 0; i < 3 && tour.Expanded && tour.ContinueButton.isActiveAndEnabled; i++)
            {
                yield return ClickOk(label);
                yield return null; yield return null;
            }
            yield return null;
            Check(waited && !tour.Expanded && tour.TaskBarLow && (!marker || tour.MarkerShown),
                label + ": Ok puts her words away; the task bar (“" + tour.TaskLine + "”) is at the bottom" + (marker ? " and the marker shows" : ""));
        }

        /// <summary>The progress card at the top left says this stage.</summary>
        void Progress(string caption) => Check(SidTourBar.Shown && SidTourBar.Caption == caption, "Progress card: “" + SidTourBar.Caption + "” (" + caption + ")");

        /// <summary>The main choice (blue) is the button on the right.</summary>
        void BlueOnRight(Button main, Button other, string label) =>
            Check(main && other && main.transform.position.x > other.transform.position.x && main.GetComponent<SidDesignButton>() is SidDesignButton look && look.kind == SidDesign.ButtonKind.Primary,
                label + ": the blue button is on the right");

        /// <summary>Follow the marker on foot: click it, watch Summer step aside for the task card and the minimap, arrive.</summary>
        IEnumerator WalkTo(SidTutorial.Step next, string place, bool look = false)
        {
            var tour = SidTutorial.I;
            Check(SidRoute.Active, "Route drawn to " + place);
            yield return Continue("On the way to " + place);
            Press(tour.TargetButton, "Click the marker to walk to " + place);
            yield return new WaitForSecondsRealtime(1.2f);
            Check(!tour.Expanded && tour.ChipButton.gameObject.activeInHierarchy && !SidTutorial.HidesMinimap,
                "Summer steps aside while walking: task card “" + tour.TaskLine + "” and the minimap show");
            Check(SidTourArrows.Shown >= 4, "Gold arrows on the ground lead the way to " + place + " (" + SidTourArrows.Shown + ")");
            if (look) yield return Shot("walking-to-" + place.ToLowerInvariant().Replace(' ', '-'), .2f);
            // the way the arrows show, from here (the same navmesh path): the walk keeps to it, on the pavements
            var lane = SidRoute.Make(SidPlayer.I.transform.position, SidRoute.Destination ?? SidPlayer.I.transform.position, SidRoute.Mode.Walk).points;
            float strayed = 0; var strayAt = Vector3.zero; bool told = false;
            string Pts(IEnumerable<Vector3> ps) => string.Join(" ", ps.Take(8).Select(q => "(" + q.x.ToString("0") + "," + q.z.ToString("0") + ")"));
            Write("  arrows from " + SidPlayer.I.transform.position + ": " + Pts(lane) + " · walk: " + Pts(SidPlayer.I.Click.PathAhead));
            Time.timeScale = 3;
            // a player whose walk stops short (a car in the way, a crowd) clicks the marker again: so does the test, and says so
            float end = Time.realtimeSinceStartup + 240, still = 0; int again = 0;
            var from = SidPlayer.I.transform.position;
            while (Step != next && SidTutorial.Active && Time.realtimeSinceStartup < end)
            {
                still = SidPlayer.I.Click.Active ? 0 : still + Time.unscaledDeltaTime;
                if (again == 0 && Off(lane, SidPlayer.I.transform.position) > strayed) { strayed = Off(lane, SidPlayer.I.transform.position); strayAt = SidPlayer.I.transform.position; }
                if (!told && strayed >= 1.6f) { told = true; Write("  off the arrows at " + strayAt + " · walk ahead: " + Pts(SidPlayer.I.Click.PathAhead) + " · route: " + Pts(SidRoute.Current?.points ?? new List<Vector3>())); }
                if (still > 2.5f && tour.TargetButton.isActiveAndEnabled)
                {
                    still = 0; again++;
                    Write("  walk to " + place + " stopped at " + SidPlayer.I.transform.position + ", " + Vector3.Distance(SidPlayer.I.transform.position, SidRoute.Destination ?? from).ToString("0") + " m short: clicking the marker again");
                    if (again <= 2 && SidTraffic.I)
                        foreach (var near in SidTraffic.I.Cars.Where(c => c && (c.transform.position - SidPlayer.I.transform.position).sqrMagnitude < 15 * 15))
                            Write("    near: " + near.Describe());
                    tour.TargetButton.onClick.Invoke();
                }
                yield return null;
            }
            Time.timeScale = 1;
            Check(again == 0, "Walked to " + place + " on one click (" + Vector3.Distance(from, SidPlayer.I.transform.position).ToString("0") + " m, extra clicks: " + again + ")");
            Check(strayed < 1.6f, "The walk to " + place + " follows the arrows’ path (at most " + strayed.ToString("0.0") + " m off it" + (strayed >= 1.6f ? ", at " + strayAt : "") + ")");
            yield return At(next, 1);
        }

        /// <summary>How far a spot is from a path on the ground (flat).</summary>
        static float Off(List<Vector3> path, Vector3 at)
        {
            at.y = 0; float best = float.MaxValue;
            for (int i = 1; i < path.Count; i++)
            {
                var a = path[i - 1]; var b = path[i]; a.y = b.y = 0;
                var d = b - a; float k = d.sqrMagnitude > 1e-4f ? Mathf.Clamp01(Vector3.Dot(at - a, d) / d.sqrMagnitude) : 0;
                best = Mathf.Min(best, Vector3.Distance(at, a + d * k));
            }
            return path.Count < 2 ? 0 : best;
        }

        IEnumerator Run()
        {
            yield return Until(() => SidGame.I && SidPlayer.I && SidUI.RootRT, 60);
            yield return new WaitForSecondsRealtime(2);
            Check(SidTitleScreen.Current != null && SidTitleScreen.Current.Visible("tutorial"), "Play tutorial on title screen");
            var title = SidTitleScreen.Current;
            Check(title != null && title.TextOf("tutorial") == "Play Tutorial" && title.Element("tutorial").ClassListContains("sh-button--wide") &&
                Mathf.Abs(title.Element("tutorial").worldBound.width - title.Element("single-player").worldBound.width) < 1 &&
                title.Element("tutorial").worldBound.y > title.Element("settings").worldBound.yMax,
                "Play Tutorial is a button like Single Player, under Settings and Exit");
            yield return Shot("title", .2f);
            foreach (SidSummer.Pose p in System.Enum.GetValues(typeof(SidSummer.Pose))) Check(SidSummer.Picture(p), "Summer’s picture: " + p);
            Check(SidSummer.Face && !Resources.Load<Texture2D>("Harbour/mayor1") && !Resources.Load<Texture2D>("Harbour/mayor2"), "Summer’s face is in; the mayor’s pictures are gone");
            SidTutorial.StartFromTitle();
            // ---- Play tutorial opens Summer's welcome screen: Exit, then Get started
            yield return WelcomeFirst();
            if (finished) yield break;
            // ---- then the character screen, with Summer's note
            yield return LookFirst(SidSummer.CreationFirstLine, "look-first");
            if (finished) yield break;
            yield return At(SidTutorial.Step.Home, 30);
            if (finished) yield break;
            var tour = SidTutorial.I;
            var house = SidHousing.I.Mine;
            var s = SidSave.State;
            Check(SidTutorial.HidesMinimap && tour.Expanded, "Summer greets from the corner (no minimap under her)");
            Check(SidAppearance.Created(s.look), "Done on the character screen keeps the character");
            yield return Says("front door", "Home: one thing to do");
            Progress("Home 2/7");
            Check(!tour.MarkerShown && tour.ContinueButton.isActiveAndEnabled, "Her words come first, with Ok (Enter works too); the marker waits");
            Check(tour.ContinueButton.GetComponentInChildren<Text>()?.text == "Ok" && tour.ContinueButton.GetComponent<SidDesignButton>()?.kind == SidDesign.ButtonKind.Primary,
                "Summer’s Ok button");
            yield return Shot("house");
            yield return Continue("Home");
            yield return Shot("house-marker", .3f);
            var bank = SidTownOverview.DoorInto(SidStore.Get(SidBank.StoreId));
            Check(!SidTutorial.Allows(bank) && SidTutorial.Allows(house.door), "Only this stop’s door answers");
            Press(tour.TargetButton, "Click the front door");
            yield return At(SidTutorial.Step.Sit, 30);
            if (finished) yield break;
            Check(SidLocationView.On && SidLocationView.Active.home == house.ctx, "Home has location POV");
            Write("Home " + house.type.id + " rooms " + house.ctx.layout.rooms.Count);
            yield return Shot("praise", .3f);

            // ---- sit down
            yield return Says("sit down", "Sitting down: one thing to do");
            yield return Shot("sit");
            Check(!SidLocationHud.I.ExitButton.interactable && SidLocationHud.I.Actions.All(a => !a.button.interactable), "No Decorate or Exit before their turn");
            yield return Continue("Sitting down");
            Press(tour.TargetButton, "Click the highlighted seat");
            // SH-068: sitting down stays on this stop, so it can be done again before moving on
            yield return Until(() => SidPlayer.I.IsSeated && Shown(tour.Choice(0)) && Shown(tour.Choice(1)), 30);
            Check(Step == SidTutorial.Step.Sit && SidPlayer.I.IsSeated && tour.Choice(0) && tour.Choice(1) && tour.TaskLine.StartsWith("Sit again"),
                "Seated, and the stop waits: Sit again or Continue the tour · " + tour.TaskLine);
            yield return Shot("sat");
            Press(tour.Choice(0), "Sit again");
            yield return Until(() => !SidPlayer.I.IsSeated, 3);
            bool roseUp = !SidPlayer.I.IsSeated;
            yield return Until(() => SidPlayer.I.IsSeated && Step == SidTutorial.Step.Sit && Shown(tour.Choice(1)), 20);
            Check(roseUp && SidPlayer.I.IsSeated && Step == SidTutorial.Step.Sit, "Stood up and sat down again, still on this stop");
            Press(tour.Choice(1), "Continue the tour");
            yield return At(SidTutorial.Step.Decorate, 10);
            if (finished) yield break;
            Check(!SidChoreBoard.IsOpen, "On to the first decoration");

            // ---- the housewarming gift
            Check(s.Flag(SidTutorial.GiftFlag) && s.Count(SidTutorial.GiftItem) == 1, "A free " + SidCatalog.Name(SidTutorial.GiftItem) + " is in the bag");
            int coins = s.coins, pieces = house.ctx.items.Count;
            yield return Shot("decorate");
            Button Action(string id) => SidLocationHud.I.Actions.FirstOrDefault(a => a.action.id == id).button;
            Check(!SidLocationHud.I.ExitButton.interactable, "No early exit");
            yield return Continue("Decorating", false);
            Press(Action(SidHomeRooms.Decor), "Decorate");
            yield return Until(() => SidDecor.Active, 3);
            yield return new WaitForSecondsRealtime(.6f);
            Check(SidDecor.Active && SidDecor.Ui != null, "Decorating");
            if (finished || !SidDecor.Active) { Finish(); yield break; }
            var tray = SidDecor.Ui;
            if (tray.Group != "plants")
            {
                Check(tour.TaskLine == "Open the Plants tab", "Task: " + tour.TaskLine);
                yield return Shot("decor-tab", .2f);
                Press(tray.TabOf("plants") ? tray.TabOf("plants").GetComponent<Button>() : null, "Plants tab");
                yield return null; yield return null;
            }
            Check(tour.TaskLine.StartsWith("Pick your"), "Task: " + tour.TaskLine);
            var keys = SidUI.RootRT.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == "Controls" && t.GetComponent<VerticalLayoutGroup>());
            Check(keys && !keys.gameObject.activeInHierarchy, "The decorating controls card stays away during the tour");
            Check(tray.CoinsLine == s.coins.ToString("N0", System.Globalization.CultureInfo.InvariantCulture) + " coins", "The tray’s bottom-right corner shows the coins: " + tray.CoinsLine);
            Check(tray.TileOf(SidTutorial.GiftItem), "The fern is on the Plants tab, ready to place");
            yield return Shot("decor-gift", .2f);
            Press(tray.TileOf(SidTutorial.GiftItem) ? tray.TileOf(SidTutorial.GiftItem).GetComponent<Button>() : null, "The gift’s tile");
            yield return null; yield return null;
            Check(SidDecor.Held && SidDecor.HeldItem == SidTutorial.GiftItem && tour.TaskLine.StartsWith("Move it"), "Holding the gift · " + tour.TaskLine);
            // move the mouse over a free spot of this room that no card or tray covers, then click: as a player does
            var room = house.ctx.layout.rooms[Mathf.Clamp(SidHomeRooms.Current(house.ctx), 0, house.ctx.layout.rooms.Count - 1)];
            var cam = SidCamera.I.cam;
            var spots = new List<Vector3>();
            for (float x = room.xMin + .7f; x < room.xMax - .6f; x += .5f)
                for (float z = room.yMin + .7f; z < room.yMax - .6f; z += .5f)
                {
                    var local = new Vector3(x, 0, z);
                    var on = cam.WorldToScreenPoint(house.ctx.ToWorld(local));
                    if (on.z > 0 && on.x > Screen.width * .3f && on.x < Screen.width * .7f && on.y > Screen.height * .42f && on.y < Screen.height * .78f &&
                        SidDecor.IsValidAt(SidTutorial.GiftItem, local, 0) == null) spots.Add(local);
                }
            Check(spots.Count > 0, "A free spot for the gift (" + spots.Count + " in view)");
            SidDecor.TestMouse = true; SidDecor.TestMouseHeld = false; SidDecor.TestMouseDown = false;
            for (int i = 0; i < spots.Count && i < 40 && SidDecor.Held; i += 4)
            {
                SidDecor.TestMousePos = cam.WorldToScreenPoint(house.ctx.ToWorld(spots[i]));
                yield return null; yield return null; yield return null;
                if (i == 0) yield return Shot("decor-holding", .2f);
                SidDecor.TestMouseDown = true; SidDecor.TestMouseHeld = true; yield return null; yield return null;
                SidDecor.TestMouseHeld = false; yield return null; yield return null;
            }
            SidDecor.TestMouse = false; SidDecor.TestMouseDown = false;
            Check(!SidDecor.Held, "A click sets the gift down");
            yield return Until(() => tour.TaskLine.StartsWith("That looks good"), 3);
            Check(house.ctx.items.Count == pieces + 1 && s.Count(SidTutorial.GiftItem) == 0 && s.coins == coins && tour.TaskLine.StartsWith("That looks good"),
                "Gift placed for free · " + tour.TaskLine);
            yield return Shot("decor-placed", .2f);
            Press(tray.DoneButton ? tray.DoneButton.GetComponent<Button>() : null, "Done decorating");
            // SH-068: decorating again before moving on
            yield return Until(() => !SidDecor.Active && Shown(tour.Choice(0)) && Shown(tour.Choice(1)), 8);
            Check(Step == SidTutorial.Step.Decorate && tour.TaskLine.StartsWith("Decorate again"), "Done decorating waits: Decorate again or Continue the tour · " + tour.TaskLine);
            yield return Shot("decorate-again");
            Press(tour.Choice(0), "Decorate again");
            yield return Until(() => SidDecor.Active && SidDecor.Ui != null, 3);
            yield return new WaitForSecondsRealtime(.4f);
            Check(SidDecor.Active && Step == SidTutorial.Step.Decorate, "Decorating a second time");
            if (SidDecor.Ui != null) Press(SidDecor.Ui.DoneButton ? SidDecor.Ui.DoneButton.GetComponent<Button>() : null, "Done again");
            yield return Until(() => !SidDecor.Active && Shown(tour.Choice(1)), 8);
            Press(tour.Choice(1), "Continue the tour");

            // ---- the chore board, before leaving: explore it now, or carry on
            yield return At(SidTutorial.Step.Chores);
            if (finished) yield break;
            yield return Says("chore board", "Before leaving: what the chore board is");
            Check(tour.Choice(0) && tour.Choice(1) && tour.TargetButton.gameObject.activeInHierarchy && !SidLocationHud.I.ExitButton.interactable,
                "Explore the chore board or Continue the tour, with the board marked");
            BlueOnRight(tour.Choice(0), tour.Choice(1), "The chore board stop");
            yield return Shot("chore-board-stop");
            Press(tour.Choice(0), "Explore the chore board");
            yield return Until(() => SidChoreBoard.IsOpen, 20);
            Check(SidChoreBoard.IsOpen && tour.TaskLine == "", "The chore board opens, with nothing of the tour over it");
            yield return Shot("chore-board", .8f);
            if (SidChoreBoard.IsOpen) SidChoreBoard.Current.Quit();
            // SH-068: the board can be opened again before moving on
            yield return Until(() => tour.TaskLine.StartsWith("Open the chore board again") && Shown(tour.Choice(1)), 8);
            Check(Step == SidTutorial.Step.Chores && tour.Choice(0) && tour.Choice(1), "Closing the board waits: Open it again or Continue the tour · " + tour.TaskLine);
            Press(tour.Choice(1), "Continue the tour");
            yield return At(SidTutorial.Step.LeaveHome);
            if (finished) yield break;
            yield return Says("Exit house", "Leaving home: Exit house");
            Check(SidLocationHud.I.ExitButton.interactable && SidLocationHud.I.Actions.All(a => a.button.interactable), "Exit house, Decorate, Avatar and Rooms are open now");
            yield return Shot("leave-home");
            Press(SidLocationHud.I.ExitButton, "Exit house");
            yield return At(SidTutorial.Step.Car);
            if (finished) yield break;

            // ---- the drive
            yield return new WaitForSecondsRealtime(1.2f);
            Progress("Drive 3/7");
            yield return Continue("The car");
            yield return Shot("car");
            Press(tour.TargetButton, "Enter car");
            yield return At(SidTutorial.Step.Choose, 16);
            if (finished) yield break;
            Check(!Find("Drive around"), "Manual option hidden");
            yield return Shot("destinations");
            SidWindows.CloseTop(); yield return null; yield return null;
            Press(tour.TargetButton, "Reopen driving menu");
            yield return null;
            Press(Find("Choose a destination"), "Choose a destination");
            yield return null;
            yield return Shot("beacon-avenue", .2f);
            Press(Find(SidTutorial.Avenue), SidTutorial.Avenue);
            yield return null;
            Write("Downtown " + SidRoute.Destination + " destination " + SidCarCall.Destination + " route " + SidCarCall.Outcome + " " + SidCarCall.Debug);
            if (Step == SidTutorial.Step.Ride)
            {
                yield return Shot("ride");
                Check(!Find("Get out of the car") && !Find("Park"), "No manual driving controls on guided trip");
                Press(SidHUD.I.cinemaButton, "Cinematic");
                yield return new WaitForSecondsRealtime(.5f);
                Check(SidCamera.CinematicActive, "Cinematic during ride");
                Time.timeScale = 2;
                float last = Time.time, stoppedAt = -1, longest = 0, rideFrom = Time.time;
                int stepped = SidTourTraffic.Stepped;
                while (Step == SidTutorial.Step.Ride && !finished)
                {
                    var moving = SidVehicle.Driving;
                    if (moving && Mathf.Abs(moving.Speed) < .3f) { if (stoppedAt < 0) stoppedAt = Time.time; longest = Mathf.Max(longest, Time.time - stoppedAt); }
                    else stoppedAt = -1;
                    if (Time.time - last > 6)
                    {
                        Write(SidCarCall.Debug); last = Time.time;
                        var car = SidVehicle.Driving;
                        if (car && car.Speed < .1f && SidTraffic.I)
                            foreach (var traffic in SidTraffic.I.Cars.Where(t => t && (t.transform.position - car.transform.position).sqrMagnitude < 30 * 30))
                                Write("  " + traffic.Describe());
                    }
                    yield return null;
                }
                Time.timeScale = 1;
                Write("Ride: " + (Time.time - rideFrom).ToString("0") + " s, longest stop " + longest.ToString("0.0") + " s, traffic cars that stepped aside " + (SidTourTraffic.Stepped - stepped));
                Check(longest < 6, "A smooth ride: the car never stood still for long (longest stop " + longest.ToString("0.0") + " s)");
            }
            bool atStore = Step == SidTutorial.Step.ToStore || Step == SidTutorial.Step.Store;
            // (a jam on the way is the tour's to sort out: the driver tries again, then parks close by.  The drive itself is still reported.)
            Check(SidCarCall.Outcome == "arrived", "The guided drive reached Beacon Avenue " + SidCarCall.Outcome + " " + SidCarCall.Debug);
            Check(atStore && !SidVehicle.Inside, "On foot by the Department Store, whatever the traffic did (now " + Step + ")");
            // Keep exercising the rest of the tour after a route failure. The failure above still fails this run.
            if (!atStore)
            {
                if (!tour.ParkNearTown()) { Finish(); yield break; }
            }
            yield return new WaitForSecondsRealtime(1.25f);

            // ---- the Department Store: first stop on Beacon Avenue (the Fresh Market is no longer on the tour)
            yield return Says(SidTutorial.StoreName, "Beacon Avenue: on to the Department Store");
            Check(!tour.Words.Contains("Fresh Market"), "No Fresh Market stop");
            yield return Shot("downtown");
            var store = SidStore.Get(SidDepartmentStore.StoreId);
            Write("Parked " + Vector3.Distance(SidPlayer.I.transform.position, store.DoorPosition).ToString("0") + " m from the Department Store");
            // (parked right at the door, the walking leg is skipped: Summer goes straight to the door)
            if (Step == SidTutorial.Step.ToStore) yield return WalkTo(SidTutorial.Step.Store, "Department Store", true);
            else yield return At(SidTutorial.Step.Store);
            if (finished) yield break;
            Progress("Store 4/7");
            yield return Continue("The store’s door");
            yield return Shot("store-door");
            Press(tour.TargetButton, "Click the store’s door");
            yield return At(SidTutorial.Step.StoreInside, 30);
            if (finished) yield break;
            // window-shopping, part one: the section Summer points at
            yield return Says("window-shop", "Department Store: window-shopping, one section together");
            yield return Shot("store");
            yield return Continue("The first section");
            Check(tour.TargetButton.gameObject.activeInHierarchy && tour.TaskLine.StartsWith("Click the "), "The first section’s sign is marked · " + tour.TaskLine);
            Press(tour.TargetButton, "Click the marked section");
            yield return Until(() => SidDeptShop.IsOpen, 20);
            Check(SidDeptShop.IsOpen, "The section’s shop opens during the tour");
            if (!SidDeptShop.IsOpen) { Finish(); yield break; }
            yield return new WaitForSecondsRealtime(.5f);
            string first = SidDeptShop.Current.Section.id;
            var card = SidDeptShop.Current.Root.GetComponentsInChildren<Button>().FirstOrDefault(b => b.name.StartsWith("Item "));
            Write("Section " + first + ": " + SidDeptShop.Current.CardCount + " items");
            Check(tour.TaskLine == (card ? "Click any item to see it up close" : "Nothing on these shelves yet. Click Close to carry on") && tour.ChipButton.gameObject.activeInHierarchy,
                "In the shop the task card says “" + tour.TaskLine + "”");
            yield return Shot("store-shelves", .2f);
            if (card)
            {
                Press(card, "Click an item");
                yield return null; yield return null;
                Check(tour.TaskLine.StartsWith("Nice pick"), "After a pick: “" + tour.TaskLine + "”");
                yield return Shot("store-pick", .2f);
            }
            Press(SidDeptShop.Current.CloseButton, "Close the shop");
            yield return At(SidTutorial.Step.StoreMore);
            if (finished) yield break;
            // part two: the whole store, every section as often as the player likes, until Continue the tour (or the door)
            yield return Says("Your turn", "Department Store: the whole store to explore");
            yield return Shot("store-more");
            var another = SidDepartmentStore.I.ShopPoints.FirstOrDefault(p => p && p.isActiveAndEnabled && p.id != first);
            Check(tour.StartButton && another && SidTutorial.Allows(another) && !SidTutorial.Allows(bank), "Continue the tour is offered, and every section answers");
            var labels = SidDepartmentStore.I.ShopPoints.Where(p => p).Select(p => tour.SectionPin(p.id)).ToList();
            Check(labels.Count == SidDeptCatalog.Sections.Count() && labels.All(b => b && b.gameObject.activeInHierarchy), "Every section (" + labels.Count + ") wears a gold label to click");
            Press(tour.SectionPin(another.id), "Click the " + another.id + " label");
            yield return Until(() => SidDeptShop.IsOpen, 25);
            Check(SidDeptShop.IsOpen && SidDeptShop.Current.Section.id == another.id, "A second section opens (" + another.id + ")");
            yield return new WaitForSecondsRealtime(.4f);
            SidDeptShop.CloseCurrent();
            yield return Says("Keep exploring", "After a second section the store is still the player’s to explore");
            Check(Step == SidTutorial.Step.StoreMore && tour.StartButton, "Still exploring: only Continue the tour moves on");
            // (and a third: the one seen with Summer can be opened again, like any other)
            yield return Until(() => tour.SectionPin(first) && tour.SectionPin(first).gameObject.activeInHierarchy, 6);
            Press(tour.SectionPin(first), "Click the " + first + " label again");
            yield return Until(() => SidDeptShop.IsOpen, 25);
            Check(SidDeptShop.IsOpen && SidDeptShop.Current.Section.id == first, "A third look opens too (" + first + ")");
            yield return new WaitForSecondsRealtime(.4f);
            SidDeptShop.CloseCurrent();
            yield return new WaitForSecondsRealtime(1f);
            Check(Step == SidTutorial.Step.StoreMore, "The store stays open to explore after any number of sections");
            yield return Shot("store-keep-exploring", .2f);
            Press(tour.StartButton, "Continue the tour");
            yield return At(SidTutorial.Step.LeaveStore);
            if (finished) yield break;
            Check(s.coins == coins, "Nothing was bought");
            yield return Continue("Leaving the store");
            Press(tour.TargetButton, "Leave the store");
            yield return At(SidTutorial.Step.ToBank, 30);
            if (finished) yield break;
            SidGame.I.ResetToHome();
            yield return null; yield return null;
            Check(Step == SidTutorial.Step.ToBank && SidTutorial.Active, "Unstuck me keeps this stop");
            SidPhone.Open("add-friends");
            yield return null;
            Check(!SidPhone.IsOpen, "The phone stays shut during the tour");
            yield return WalkTo(SidTutorial.Step.Bank, "the bank");
            if (finished) yield break;
            Progress("Bank 5/7");
            yield return Continue("The bank’s door");
            yield return Shot("bank");
            Press(tour.TargetButton, "Enter bank");
            yield return At(SidTutorial.Step.Teller, 30);
            if (finished) yield break;

            // ---- the daily reward, with the teller
            yield return Says("teller", "Bank: the teller");
            yield return new WaitForSecondsRealtime(.6f);
            Check(SidCamera.I.mode == SidCamera.CamMode.Follow, "Inside the bank the view is the game’s own (" + SidCamera.I.mode + ")");
            yield return Shot("teller");
            var bonus = SidBankAccount.TodaysBonus;
            var balance = s.coins;
            yield return Continue("The teller");
            Press(tour.TargetButton, "Walk up to the teller");
            yield return Until(() => SidWindows.HasOpen, 20);
            Check(SidWindows.HasOpen, "Teller’s window opens");
            yield return new WaitForSecondsRealtime(.5f);
            Check(tour.TaskLine == (bonus.ready ? "Choose Daily bank bonus" : "Close the window when you’re ready"), "Task: " + tour.TaskLine);
            yield return Shot("teller-window", .3f);
            if (bonus.ready) Press(FindStart("Daily bank bonus"), "Daily bank bonus");
            else SidWindows.CloseAll();
            yield return new WaitForSecondsRealtime(.4f);
            Check(!SidBankAccount.TodaysBonus.ready && s.coins == balance + (bonus.ready ? bonus.coins : 0), "Daily reward credited once (" + (bonus.ready ? bonus.coins : 0) + " coins)");
            yield return At(SidTutorial.Step.LeaveBank);
            if (finished) yield break;
            yield return Shot("leave-bank", 1.2f);
            Check(SidCamera.I.mode == SidCamera.CamMode.Follow, "Leaving the bank keeps the same view (" + SidCamera.I.mode + ")");
            yield return Continue("Leaving the bank");
            Press(tour.TargetButton, "Exit bank");
            yield return At(SidTutorial.Step.ToWharf, 30);
            if (finished) yield break;

            // ---- the waterfront and back
            yield return WalkTo(SidTutorial.Step.View, SidTutorial.Wharf, true);
            if (finished) yield break;
            yield return Says(SidTutorial.Wharf, "Wharf: enjoy the view");
            yield return Shot("wharf", 1.5f);
            Check(SidCamera.I.mode == SidCamera.CamMode.Shot, "The camera looks out over the water");
            Check(tour.Choice(0) && tour.Choice(1), "Wharf: Try fishing and Skip fishing");
            BlueOnRight(tour.Choice(0), tour.Choice(1), "The wharf");
            Progress("Waterfront 6/7");

            // ---- a first catch: the coach's four lamps, one instruction at a time
            int fishBefore = s.fishCaught, coinsBefore = s.coins; string caughtId = null;
            Press(tour.Choice(0), "Try fishing");
            yield return Until(() => SidFishing.Current, 20);
            Check(SidFishing.Current && Step == SidTutorial.Step.Fish && SidGame.I.Mode == SidGame.GameMode.Minigame, "Fishing starts at the wharf with Summer’s rod");
            if (SidFishing.Current)
            {
                yield return new WaitForSecondsRealtime(.6f);
                Check(tour.TaskLine.StartsWith("Step 1") && tour.CoachShown && tour.CoachLamp == 0 && !tour.ChipButton.gameObject.activeInHierarchy &&
                    tour.StopFishingButton.gameObject.activeInHierarchy && !SidUI.RootRT.Find("FishingUI/Help").gameObject.activeSelf,
                    "Fishing: the coach alone gives the instruction (lamp 1, “" + tour.TaskLine + "”) and Stop fishing shows");
                yield return Shot("fishing-cast", .2f);
                SidFishing.Current.TestStep();
                yield return null; yield return null;
                Check(tour.TaskLine.StartsWith("Step 2") && tour.CoachLamp == 1, "Fishing: lamp 2, “" + tour.TaskLine + "”");
                yield return Shot("fishing-wait", .3f);
                SidFishing.Current.TestStep();
                yield return Until(() => SidFishing.Current.Stage == 2, 2);
                Check(tour.TaskLine.StartsWith("Step 3") && tour.CoachLamp == 2, "Fishing: lamp 3, “" + tour.TaskLine + "”");
                yield return Shot("fishing-bite", .1f);
                // (the bite waits: there is time to read the sign and click)
                yield return new WaitForSecondsRealtime(SidFishing.BiteWindow - 1.5f);
                Check(SidFishing.Current && SidFishing.Current.Stage == 2, "The bite lasts: still there after " + (SidFishing.BiteWindow - 1.5f).ToString("0.#") + " seconds");
                if (!SidFishing.Current || SidFishing.Current.Stage != 2) { Finish(); yield break; }
                SidFishing.Current.TestStep();
                yield return null; yield return null;
                Check(tour.TaskLine.StartsWith("Step 4") && tour.CoachLamp == 3, "Fishing: lamp 4, “" + tour.TaskLine + "”");
                yield return Shot("fishing-reel", .2f);
                // holding the button reels it in; letting go only pauses (nothing is lost)
                float before = SidFishing.Current.ReelProgress;
                SidFishing.TestHold = true; yield return new WaitForSecondsRealtime(1.1f); SidFishing.TestHold = false;
                float held = SidFishing.Current ? SidFishing.Current.ReelProgress : 0;
                yield return new WaitForSecondsRealtime(.6f);
                float paused = SidFishing.Current ? SidFishing.Current.ReelProgress : 0;
                Check(held > before + .2f && paused >= held - .001f, "Reeling: holding the button brings it in (" + before.ToString("0.00") + " to " + held.ToString("0.00") + ") and letting go only pauses (" + paused.ToString("0.00") + ")");
                if (!SidFishing.Current || SidFishing.Current.Stage != 3) { Check(false, "Still reeling after holding"); Finish(); yield break; }
                SidFishing.Current.TestStep();
                yield return null; yield return null;
                caughtId = SidFishing.Current ? SidFishing.Current.LastCatch : null;
                Check(caughtId != null && tour.CoachLamp == 4, "The fish is landed and all four lamps are green · " + tour.TaskLine);
                yield return Shot("fishing-caught", .2f);
            }
            yield return At(SidTutorial.Step.Fished, 8);
            if (finished) yield break;
            Check(!SidFishing.Current && SidGame.I.Mode == SidGame.GameMode.Play, "The game ends by itself after the first catch");
            Check(caughtId != null && s.fishCaught == fishBefore + 1 && s.coins == coinsBefore + SidFishArt.Coins(caughtId) && s.Count(caughtId) == 0,
                "The catch is paid in coins once (" + (s.coins - coinsBefore) + " for a " + caughtId + "), not put in the bag");
            yield return Says("You caught a", "After the catch: how to fish on your own");
            yield return Shot("fished");
            Check(tour.Choice(0) && tour.Choice(1), "Continue the tour and Fish again");
            Press(tour.Choice(1), "Fish again");
            yield return Until(() => SidFishing.Current, 20);
            Check(SidFishing.Current && Step == SidTutorial.Step.Fish, "Fish again starts another cast");
            yield return new WaitForSecondsRealtime(.4f);
            Press(tour.StopFishingButton, "Stop fishing");
            yield return At(SidTutorial.Step.Fished, 8);
            if (finished) yield break;
            yield return Says("No catch this time", "Stopping without a catch is fine too");
            Check(SidGame.I.Mode == SidGame.GameMode.Play && s.fishCaught == fishBefore + 1, "Controls are back after Stop fishing");
            Press(tour.StartButton, "Continue the tour");

            // ---- the last lesson: Town view, one small step at a time with an arrow on each
            yield return At(SidTutorial.Step.Town);
            if (finished) yield break;
            yield return Says("Town view", "Before the goodbye: how to open Town view");
            Progress("Town view 7/7");
            yield return Continue("Town view", false);
            yield return Shot("town-view-button");
            Press(SidHUD.I.viewButton, "Town view");
            yield return At(SidTutorial.Step.TownLook);
            if (finished) yield break;
            yield return new WaitForSecondsRealtime(2.2f);
            yield return Says("arrows", "Town view: drag, zoom and the side arrows");
            Check(tour.Expanded && SidHUD.I.TurnRightButton && SidHUD.I.TurnRightButton.gameObject.activeInHierarchy && tour.StartButton, "The side arrow is there to try, and Next for a player who would rather not");
            yield return Shot("town-look");
            SidTownOverview.TestPan = Vector2.right * 4;
            SidTownOverview.TestZoom = .3f;
            yield return null; yield return null;
            SidTownOverview.TestPan = Vector2.zero; SidTownOverview.TestZoom = 0;
            Check(Step == SidTutorial.Step.TownLook, "Looking around does not hurry the lesson");
            Press(SidHUD.I.TurnRightButton, "Turn the view with the side arrow");
            yield return At(SidTutorial.Step.HomePin);
            if (finished) yield break;
            yield return Says("your home", "Town view: every pin is a place, and one is home");
            yield return Continue("Home’s pin");
            yield return Shot("town");
            Press(tour.TargetButton, "Select home in Town view");
            yield return At(SidTutorial.Step.Teleport);
            if (finished) yield break;
            yield return Continue("Teleport", false);
            yield return Shot("teleport");
            Check(SidTownOverview.TestButton(SidTownOverview.TeleportHome), "Teleport to front door");

            // ---- the goodbye, at the front door
            yield return At(SidTutorial.Step.Finale, 8);
            if (finished) yield break;
            yield return Until(() => !SidTownOverview.Busy, 5);
            Check(Vector3.Distance(SidPlayer.I.transform.position, house.outside.position) < 2 && SidGame.I.Mode == SidGame.GameMode.Play, "Home by Town view");
            yield return Says("That’s our tour", "Goodbye at the front door");
            yield return Shot("finale");
            Check(tour.StartButton && !tour.Choice(1) && !SidPhone.IsOpen, "One button: Finish the tour");
            Press(tour.StartButton, "Finish the tour");
            Check(!SidTutorial.Active && s.Flag(SidTutorial.DoneFlag) && SidGame.I.Mode == SidGame.GameMode.Play, "Completed at home");

            // ---- replay: skip, Skip fishing, and Back to me in place of the teleport home
            SidTutorial.BeginAfterArrival(false);
            yield return At(SidTutorial.Step.Welcome);
            if (finished) yield break;
            tour = SidTutorial.I;
            yield return Shot("welcome");
            Press(tour.StartButton, "Show me my home");
            yield return At(SidTutorial.Step.Home);
            if (finished) yield break;
            Press(tour.SkipButton, "Skip on the progress card");
            yield return null;
            Check(SidTourBar.Asking && SidTutorial.Active, "Skip asks first: Skip Tutorial?");
            yield return Shot("skip-question", .3f);
            Press(SidTourBar.BackToTour, "Back to Tutorial");
            yield return null;
            Check(!SidTourBar.Asking && SidTutorial.Active && Step == SidTutorial.Step.Home, "Back to Tutorial: the tour goes on");
            Press(tour.SkipButton, "Skip again");
            yield return null;
            Press(SidTourBar.SkipNow, "Skip");
            yield return null;
            Check(!SidTutorial.Active && !SidTourBar.Shown && SidGame.I.Mode == SidGame.GameMode.Play, "Skipping releases controls (and the progress card goes)");
            yield return null;
            SidTutorial.BeginAfterArrival(false);
            yield return At(SidTutorial.Step.Welcome);
            if (finished) yield break;
            tour = SidTutorial.I;
            int ferns = s.Count(SidTutorial.GiftItem);
            tour.TestShow(SidTutorial.Step.Decorate);
            yield return null;
            Check(ferns == 0 && s.Count(SidTutorial.GiftItem) == 1, "Every tour brings the fern (a replay too)");
            tour.TestShow(SidTutorial.Step.Decorate);
            Check(s.Count(SidTutorial.GiftItem) == 1, "One fern a tour");
            tour.TestShow(SidTutorial.Step.View);
            yield return null; yield return null;
            Press(tour.Choice(1), "Skip fishing");
            yield return null; yield return null;
            Check(Step == SidTutorial.Step.Town && !SidFishing.Current, "The wharf can be left without fishing: straight to Town view");
            var stood = SidPlayer.I.transform.position;
            Press(SidHUD.I.viewButton, "Town view again");
            yield return At(SidTutorial.Step.TownLook);
            if (finished) yield break;
            Press(tour.StartButton, "Next, without turning");
            yield return At(SidTutorial.Step.HomePin);
            if (finished) yield break;
            yield return new WaitForSecondsRealtime(2.2f);
            Press(SidHUD.I.viewButton, "Back to me");
            yield return At(SidTutorial.Step.Finale, 10);
            if (finished) yield break;
            Check(Vector3.Distance(stood, SidPlayer.I.transform.position) < 1.5f && SidGame.I.Mode == SidGame.GameMode.Play, "Back to me: the goodbye where the player stands");
            Press(tour.StartButton, "Finish the tour");
            Check(!SidTutorial.Active && s.Flag(SidTutorial.DoneFlag) && SidGame.I.Mode == SidGame.GameMode.Play, "Finish the tour ends it on the spot");
            yield return Shot("finished", .5f);

            yield return Greetings();
            yield return ExitActions();
            yield return PlayAgain();
            if (finished) yield break;
            yield return ChoresCard();
            yield return SkipEarly();
            Finish();
        }

        /// <summary>Skip on the character screen, before the town: the question, then the town opens without the tour.</summary>
        IEnumerator SkipEarly()
        {
            SidGame.I.QuitToMenu();
            yield return Until(() => !SidGame.I.Starting && SidTitleScreen.Current != null && SidTitleScreen.Current.Visible("tutorial"), 20);
            yield return new WaitForSecondsRealtime(1);
            SidTutorial.StartFromTitle();
            yield return Until(() => SidSummer.WelcomeOpen, 5);
            Press(SidSummer.WelcomeStart, "Get started (to skip on the character screen)");
            yield return Until(() => SidCustomizer.Creating && SidCustomizer.Current.Ready, 120);
            yield return new WaitForSecondsRealtime(1.5f);
            Progress("Your look 1/7");
            Press(SidTourBar.Skip, "Skip on the character screen");
            yield return null;
            Check(SidTourBar.Asking, "Skip asks first, over the character screen");
            yield return Shot("skip-on-look", .3f);
            Press(SidTourBar.SkipNow, "Skip");
            yield return null;
            Check(!SidTourBar.Shown && SidCustomizer.IsOpen, "The progress card goes; the character screen stays to finish");
            SidCustomizer.TestConfirm();
            yield return Until(() => !SidCustomizer.IsOpen && SidGame.I.Mode == SidGame.GameMode.Play, 10);
            yield return new WaitForSecondsRealtime(4);
            Check(!SidTutorial.Active && !SidTutorial.Busy && SidGame.I.Mode == SidGame.GameMode.Play && SidSave.State.Flag(SidTutorial.DoneFlag),
                "Skipped on the character screen: the town opens without the tour");
        }

        /// <summary>Summer's welcome screen, the first thing after Play tutorial: the title screen's painting, her three
        /// paragraphs, Get started and Exit.  Exit leaves the player on the title screen; pressed again, Get started goes on
        /// to the character screen.</summary>
        IEnumerator WelcomeFirst()
        {
            yield return Until(() => SidSummer.WelcomeOpen, 5);
            yield return new WaitForSecondsRealtime(.8f);
            var said = SidUI.RootRT.GetComponentsInChildren<Text>().Select(t => t.text).ToList();
            Check(SidSummer.WelcomeOpen && said.Contains(SidSummer.WelcomeTitle) && SidSummer.WelcomeLines.All(said.Contains),
                "Play tutorial opens Summer’s welcome screen with her three paragraphs");
            Check(SidSummer.WelcomeStart && SidSummer.WelcomeExit && !SidGame.I.Starting && !SidGame.I.Started && !SidCustomizer.IsOpen,
                "Get started and Exit are offered; nothing else has started");
            if (!SidSummer.WelcomeOpen) { Finish(); yield break; }
            Check(SidSummer.WelcomeStart.transform.position.x > SidSummer.WelcomeExit.transform.position.x + 300 &&
                SidSummer.WelcomeExit.GetComponent<Text>() && !SidSummer.WelcomeExit.GetComponent<SidDesignButton>() &&
                SidSummer.WelcomeStart.GetComponent<SidDesignButton>().fillTint == SidSummer.Lavender,
                "Get started is the lavender button on the right; Exit is a word in the bottom-left corner, not a button");
            yield return Shot("welcome-screen");
            Press(SidSummer.WelcomeExit, "Exit");
            yield return null; yield return null;
            Check(!SidSummer.WelcomeOpen && !SidGame.I.Starting && !SidGame.I.Started && SidTitleScreen.Current != null && SidTitleScreen.Current.Enabled("tutorial"),
                "Exit leaves the player on the title screen");
            SidTutorial.StartFromTitle();
            yield return Until(() => SidSummer.WelcomeOpen, 5);
            Press(SidSummer.WelcomeStart, "Get started");
        }

        /// <summary>The character screen that opens after Get started: it is creation (no way out but Done), Summer says
        /// this line beside it, and it shows the look the player is wearing.  Done starts the tour.</summary>
        IEnumerator LookFirst(string line, string shot)
        {
            yield return Until(() => SidCustomizer.Creating && SidCustomizer.Current.Ready, 120);
            yield return new WaitForSecondsRealtime(1.5f);
            bool open = SidCustomizer.Creating && SidCustomizer.Current.Ready;
            Check(open, "Get started opens the character screen");
            if (!open) { Finish(); yield break; }
            var words = SidCustomizer.Current.Element("summer-words") as UnityEngine.UIElements.Label;
            Check(words != null && words.text == line, "Summer’s note on the character screen · “" + (words != null ? words.text : "nothing") + "”");
            Check(SidCustomizer.OpenTab == SidCustomizer.Tab.Character && SidCustomizer.Showing == SidPlayer.I.ModelId,
                "It opens on the characters, showing the one being worn (" + SidCustomizer.Showing + ")");
            Check(!SidTutorial.Active, "The tour waits for Done");
            Progress("Your look 1/7");
            yield return Shot(shot);
            SidCustomizer.TestConfirm();
            yield return Until(() => !SidCustomizer.IsOpen, 5);
            Check(!SidCustomizer.IsOpen, "Done closes the character screen");
        }

        /// <summary>A player who has their character and has finished the tour goes back to the title screen and presses
        /// Play tutorial: the whole tour again, from the character screen, in the look they already have.</summary>
        IEnumerator PlayAgain()
        {
            var s = SidSave.State;
            string worn = SidPlayer.I.ModelId;
            Check(SidAppearance.Created(s.look) && s.Flag(SidTutorial.DoneFlag), "A player with a character and a finished tour (" + worn + ")");
            SidGame.I.QuitToMenu();
            yield return Until(() => !SidGame.I.Starting && SidTitleScreen.Current != null && SidTitleScreen.Current.Visible("tutorial"), 20);
            yield return new WaitForSecondsRealtime(1);
            Check(!SidGame.I.Starting && SidTitleScreen.Current != null && SidTitleScreen.Current.Visible("tutorial"), "Back on the title screen, Play tutorial is offered");
            SidTutorial.StartFromTitle();
            yield return Until(() => SidSummer.WelcomeOpen, 5);
            yield return Shot("welcome-again", .5f);
            Press(SidSummer.WelcomeStart, "The welcome screen again: Get started");
            yield return LookFirst(SidSummer.CreationAgainLine, "look-again");
            if (finished) yield break;
            yield return At(SidTutorial.Step.Home, 30);
            if (finished) yield break;
            s = SidSave.State;
            Check(SidPlayer.I.ModelId == worn && SidLooks.ModelId(s.look) == worn, "Done without a change keeps the look (" + SidPlayer.I.ModelId + ")");
            Check(Vector3.Distance(SidPlayer.I.transform.position, SidHousing.I.Mine.outside.position) < 2, "The tour starts again at the front door");
            yield return Shot("again-home");
            Press(SidTutorial.I.SkipButton, "Skip on the progress card");
            yield return null;
            Press(SidTourBar.SkipNow, "Skip");
            yield return null;
            Check(!SidTutorial.Active && SidGame.I.Mode == SidGame.GameMode.Play, "Skipping the second tour releases controls");
        }

        /// <summary>Summer on the two screens that come before the town in a new life.</summary>
        IEnumerator Greetings()
        {
            SidSummer.ForceGreeting = true; SidSummer.Introduced = false;
            var h = SidHousing.I;
            var cottages = h.types.Where(t => t != null && t.prefab && t.lots < 2).ToList();
            var window = SidWindows.ChooseWelcomeHome(h.plots.Take(3).ToList(), cottages, "", "", (p, t) => { });
            SidSummer.GreetHomeChoice(window);
            yield return null;
            Check(window && window.transform.Find("Summer says hello") && SidSummer.Introduced, "Summer greets on the free-home window");
            yield return Shot("greeting-home");
            SidWindows.CloseAll();
            yield return null;
            SidCustomizer.OpenCreate();
            yield return Until(() => SidCustomizer.IsOpen, 5);
            yield return new WaitForSecondsRealtime(1.5f);
            Check(SidCustomizer.IsOpen && SidCustomizer.TestHas("summer-guide"), "Summer greets on the character screen");
            yield return Shot("greeting-look");
            SidSummer.ForceGreeting = false; SidSummer.Introduced = false;
            SidWindows.CloseAll();
            yield return Until(() => !SidCustomizer.IsOpen && SidGame.I.Mode == SidGame.GameMode.Play, 5);
            yield return new WaitForSecondsRealtime(.5f);
            Check(!SidCustomizer.IsOpen && SidGame.I.Mode == SidGame.GameMode.Play, "Back in the town after the greetings");
        }

        /// <summary>Free play: the HUD's Quest button opens the Quests window in the street and leaves the player where they are; inside a
        /// shop it is put away, and in Town view the whole HUD is (SH-073).  Go on one of the Home Tasks takes the player home, up to
        /// the board, with that chore started.</summary>
        IEnumerator ChoresCard()
        {
            var market = SidStore.Get("market");
            var door = SidTownOverview.DoorInto(market);
            if (market) SidGame.I.PlaceAt(new SidSpawn { pos = market.outside.position + Vector3.up * .05f, yaw = market.outside.eulerAngles.y });
            yield return new WaitForSecondsRealtime(.8f);
            yield return Until(() => SidPhoneScreen.HudShowing && SidPhoneScreen.Animating == 0, 6);
            Write("Chores today " + SidChores.TodayCount + ", done " + SidChores.DoneCount + ", goal in hand " + SidQuests.Current().Has +
                ", in " + (SidRoom.Current ? SidRoom.Current.name : "the town"));
            Check(SidPhoneScreen.HudShowing && !SidPhoneScreen.QuestAway, "In the street the Quest button is on the screen");
            if (!SidPhoneScreen.HudShowing) yield break;
            yield return Shot("chores-card");
            Check(SidPhoneScreen.TakesPointer("Quest"), "The pointer lands on the Quest button");
            // (a press and release through the panel, as the mouse's: not a call to the handler)
            var at = SidPlayer.I.transform.position;
            SidPhoneScreen.TestClick("Quest");
            yield return Until(() => SidPhoneScreen.QuestsOpen && SidPhoneScreen.Settled, 5);
            Check(SidPhoneScreen.QuestsOpen && SidPhoneScreen.QuestRows > 0, "A real click on it opens the Quests window");
            Check(!SidHousing.I.InsideHouse && !SidChoreBoard.IsOpen && Vector3.Distance(at, SidPlayer.I.transform.position) < 1f, "The player stays in the street (no trip home)");
            yield return Shot("chores-card-list", .4f);
            SidPhone.Close();
            yield return Until(() => SidGame.I.Mode == SidGame.GameMode.Play, 5);
            yield return new WaitForSecondsRealtime(.6f);
            if (market && market.room && door)
            {
                SidGame.I.Interact(door);
                yield return Until(() => SidRoom.Current == market.room && SidGame.I.Mode == SidGame.GameMode.Play, 8);
                yield return new WaitForSecondsRealtime(.8f);
                SidPhoneScreen.Press("quest");
                Check(SidPhoneScreen.QuestAway && !SidPhoneScreen.QuestsOpen, "Inside the market the Quest button is put away");
                var wayOut = SidInteractable.All.FirstOrDefault(it => it && it.kind == SidKind.Door && it.target && it.isActiveAndEnabled && SidRoom.Of(it.transform) == market.room && SidRoom.Of(it.target) != market.room);
                if (wayOut) SidGame.I.Interact(wayOut);
                yield return Until(() => !SidRoom.Current && SidGame.I.Mode == SidGame.GameMode.Play, 8);
                yield return new WaitForSecondsRealtime(.8f);
            }
            if (SidRoom.Current || SidPlayer.I.InInterior) yield break;
            Check(SidPov.SetView(SidPov.ViewMode.TownOverview, false), "Town view opens in free play");
            yield return Until(() => SidTownOverview.Active && !SidPhoneScreen.HudShowing, 8);
            yield return new WaitForSecondsRealtime(2.2f);
            Check(SidTownOverview.Active && !SidPhoneScreen.HudShowing && !SidPhoneScreen.TakesPointer("Quest"), "In Town view the HUD is away and nothing of it takes the pointer");
            Check(SidPov.SetView(SidPov.ViewMode.Follow, false), "Back to the player");
            yield return Until(() => !SidTownOverview.Active && SidGame.I.Mode == SidGame.GameMode.Play && SidPhoneScreen.HudShowing, 10);
            yield return new WaitForSecondsRealtime(.8f);
            SidPhoneScreen.TestClick("Quest");
            yield return Until(() => SidPhoneScreen.QuestsOpen && SidPhoneScreen.Settled, 5);
            SidPhoneScreen.Press("quests:tab:home");
            yield return new WaitForSecondsRealtime(.8f);
            var chore = SidChores.Today().FirstOrDefault(c => !SidChores.IsDone(c.id));
            Check(chore != null && SidPhoneScreen.TestClick("Quest button " + chore.id), "Go on a Home Task" + (chore != null ? " (" + chore.title + ")" : ""));
            yield return Until(() => SidChoreBoard.IsOpen && !SidChoreBoardSpot.Fetching, 30);
            yield return new WaitForSecondsRealtime(.6f);
            // (SH-068: a chore picked from the list starts straight away)
            Check(SidHousing.I.InsideHouse && SidChoreBoard.IsOpen && chore != null && SidChoreBoard.Current.InGame && SidChoreBoard.Current.Game?.Entry?.id == chore.id && !SidTownOverview.Active,
                "At home, at the chore board, with the chosen chore started" + (SidChoreBoard.IsOpen ? " (" + SidChoreBoard.Current.Game?.Entry?.id + ")" : ""));
            yield return Shot("chore-chosen", .4f);
            if (SidChoreBoard.IsOpen) SidChoreBoard.Current.Quit();
            yield return null;
        }

        IEnumerator ExitActions()
        {
            Check(SidHousing.I.TestEnter(), "Enter home in free play");
            yield return Until(() => SidLocationView.On && SidGame.I.Mode == SidGame.GameMode.Play, 8);
            yield return Shot("house-actions");
            var homeExit = Find("Exit house");
            var labels = SidUI.RootRT.GetComponentsInChildren<Text>();
            Check(homeExit && homeExit == SidLocationHud.I.ExitButton && homeExit.transform.parent == SidLocationHud.I.Dock &&
                labels.Count(t => t.text == "Exit house") == 1 && !labels.Any(t => t.text == "Change house settings"),
                "One Exit house action in the room controls and no settings prompt");
            Press(homeExit, "Exit house");
            yield return Until(() => !SidPlayer.I.InInterior && SidGame.I.Mode == SidGame.GameMode.Play, 8);
            Check(!SidPlayer.I.InInterior && !SidLocationView.On, "Back outside");
            yield return null;
            SidVehicle.Player.Enter();
            yield return null;
            Press(Find("Drive around"), "Drive around in free play");
            yield return new WaitForSecondsRealtime(.3f);
            SidVehicle.Player.TestDrive(.45f, 0, 1);
            yield return Shot("driving-actions");
            var leave = Find("Get out of the car");
            var destinations = Find("Destinations");
            var park = Find("Park");
            Check(leave && destinations && park && leave.transform.parent == destinations.transform.parent &&
                leave.transform.parent == park.transform.parent && Mathf.Abs(leave.transform.position.y - destinations.transform.position.y) < 1 &&
                SidUI.RootRT.GetComponentsInChildren<Text>().Count(t => t.text.StartsWith("Get out of the car")) == 1,
                "One car exit beside Destinations and Park");
            Press(leave, "Get out of the car");
            yield return null; yield return null;
            Check(!SidVehicle.Inside && !SidPlayer.I.InVehicle && !Find("Get out of the car"), "Driver back on foot");
            SidVehicle.Player.Board(1);
            yield return null; yield return null;
            Check(!Find("Destinations") && !Find("Park"), "Passenger has no driving actions");
            Press(Find("Get out of the car"), "Passenger exit");
            Check(!SidVehicle.Inside && !SidPlayer.I.InVehicle, "Passenger back on foot");
        }
    }
}
