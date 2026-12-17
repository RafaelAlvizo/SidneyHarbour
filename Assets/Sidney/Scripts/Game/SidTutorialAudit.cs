using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine.UI;
using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>Play through Summer's tour from the title screen (the character screen first) to the front door, as a player
    /// would (the marker, the buttons on the game's own screens), then skip, replay, Finish tour, her two greetings before
    /// the town, and Play tutorial again as a player who already has a character and has finished the tour.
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

        /// <summary>Follow the marker on foot: click it, watch Summer step aside for the task card and the minimap, arrive.</summary>
        IEnumerator WalkTo(SidTutorial.Step next, string place, bool look = false)
        {
            var tour = SidTutorial.I;
            Check(SidRoute.Active, "Route drawn to " + place);
            Press(tour.TargetButton, "Click the marker to walk to " + place);
            yield return new WaitForSecondsRealtime(1.2f);
            Check(!tour.Expanded && tour.ChipButton.gameObject.activeInHierarchy && !SidTutorial.HidesMinimap,
                "Summer steps aside while walking: task card “" + tour.TaskLine + "” and the minimap show");
            if (look) yield return Shot("walking-to-" + place.ToLowerInvariant().Replace(' ', '-'), .2f);
            Time.timeScale = 3;
            // a player whose walk stops short (a car in the way, a crowd) clicks the marker again: so does the test, and says so
            float end = Time.realtimeSinceStartup + 240, still = 0; int again = 0;
            var from = SidPlayer.I.transform.position;
            while (Step != next && SidTutorial.Active && Time.realtimeSinceStartup < end)
            {
                still = SidPlayer.I.Click.Active ? 0 : still + Time.unscaledDeltaTime;
                if (still > 2.5f && tour.TargetButton.isActiveAndEnabled)
                {
                    still = 0; again++;
                    Write("  walk to " + place + " stopped at " + SidPlayer.I.transform.position + ", " + Vector3.Distance(SidPlayer.I.transform.position, SidRoute.Destination ?? from).ToString("0") + " m short: clicking the marker again");
                    tour.TargetButton.onClick.Invoke();
                }
                yield return null;
            }
            Time.timeScale = 1;
            Check(again == 0, "Walked to " + place + " on one click (" + Vector3.Distance(from, SidPlayer.I.transform.position).ToString("0") + " m, extra clicks: " + again + ")");
            yield return At(next, 1);
        }

        IEnumerator Run()
        {
            yield return Until(() => SidGame.I && SidPlayer.I && SidUI.RootRT, 60);
            yield return new WaitForSecondsRealtime(2);
            Check(SidTitleScreen.Current != null && SidTitleScreen.Current.Visible("tutorial"), "Play tutorial on title screen");
            foreach (SidSummer.Pose p in System.Enum.GetValues(typeof(SidSummer.Pose))) Check(SidSummer.Picture(p), "Summer’s picture: " + p);
            Check(SidSummer.Face && !Resources.Load<Texture2D>("Harbour/mayor1") && !Resources.Load<Texture2D>("Harbour/mayor2"), "Summer’s face is in; the mayor’s pictures are gone");
            SidTutorial.StartFromTitle();
            // ---- Play tutorial starts on the character screen, with Summer's welcome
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
            yield return Shot("house");
            var bank = SidTownOverview.DoorInto(SidStore.Get(SidBank.StoreId));
            Check(!SidTutorial.Allows(bank) && SidTutorial.Allows(house.door), "Only this stop’s door answers");
            Press(tour.TargetButton, "Click the front door");
            yield return At(SidTutorial.Step.Sit, 30);
            if (finished) yield break;
            Check(SidLocationView.On && SidLocationView.Active.home == house.ctx, "Home has location POV");
            Write("Home " + house.type.id + " rooms " + house.ctx.layout.rooms.Count);
            yield return Shot("praise", .3f);

            // ---- sit down, the chore board
            yield return Says("sitting area", "Sitting area");
            yield return Shot("sit");
            Check(!SidLocationHud.I.ExitButton.interactable && SidLocationHud.I.Actions.All(a => !a.button.interactable), "No Decorate or Exit before their turn");
            Press(tour.TargetButton, "Click the highlighted seat");
            yield return At(SidTutorial.Step.Chores, 30);
            if (finished) yield break;
            Check(SidPlayer.I.IsSeated, "Sitting down");
            yield return Says("chore board", "Chore board: one line");
            yield return Shot("chores");
            Check(tour.TargetButton.gameObject.activeInHierarchy, "Chore board is marked");
            Press(tour.StartButton, "Got it");
            yield return At(SidTutorial.Step.Decorate);
            if (finished) yield break;

            // ---- the housewarming gift
            Check(s.Flag(SidTutorial.GiftFlag) && s.Count(SidTutorial.GiftItem) == 1, "A free " + SidCatalog.Name(SidTutorial.GiftItem) + " is in the bag");
            int coins = s.coins, pieces = house.ctx.items.Count;
            yield return Shot("decorate");
            Button Action(string id) => SidLocationHud.I.Actions.FirstOrDefault(a => a.action.id == id).button;
            Check(!SidLocationHud.I.ExitButton.interactable, "No early exit");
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
            yield return At(SidTutorial.Step.LeaveHome);
            if (finished) yield break;
            yield return Says("Exit house", "Leaving home: Rooms, Avatar, Exit house");
            Check(SidLocationHud.I.ExitButton.interactable && SidLocationHud.I.Actions.All(a => a.button.interactable), "Exit house, Decorate, Avatar and Rooms are open now");
            yield return Shot("leave-home");
            Press(SidLocationHud.I.ExitButton, "Exit house");
            yield return At(SidTutorial.Step.Car);
            if (finished) yield break;

            // ---- the drive
            yield return new WaitForSecondsRealtime(1.2f);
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
                float last = Time.time;
                while (Step == SidTutorial.Step.Ride && !finished)
                {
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
            }
            Check(Step == SidTutorial.Step.ToMarket && !SidVehicle.Inside, "Parked and exited downtown, straight on to the market " + SidCarCall.Outcome + " " + SidCarCall.Debug);
            // Keep exercising the rest of the tour after a route failure. The failure above still fails this run.
            if (Step != SidTutorial.Step.ToMarket)
            {
                if (!tour.ParkNearTown()) { Finish(); yield break; }
            }
            yield return new WaitForSecondsRealtime(1.25f);

            // ---- Beacon Avenue on foot
            // (the noticeboard is the last stop of the tour, not the first: from the car it is straight to the market)
            yield return Says("Fresh Market", "Downtown: on to the market");
            Check(!tour.Words.Contains(SidTutorial.MeetingPoint) && SidRoute.Active, "No noticeboard stop after the drive");
            yield return Shot("downtown");
            var parked = SidPlayer.I.transform.position;
            Write("Parked " + Vector3.Distance(parked, SidRoute.Destination ?? parked).ToString("0") + " m from the market");
            yield return WalkTo(SidTutorial.Step.Market, "Fresh Market", true);
            if (finished) yield break;
            yield return Shot("market-door");
            Press(tour.TargetButton, "Click the market’s door");
            yield return At(SidTutorial.Step.MarketInside, 30);
            if (finished) yield break;
            yield return Shot("market");
            Check(tour.StartButton && tour.TargetButton.gameObject.activeInHierarchy, "Market: Continue, and the counter is marked");
            Press(tour.TargetButton, "Browse the counter");
            yield return Until(() => SidWindows.HasOpen, 15);
            Check(SidWindows.HasOpen, "The market’s shelves open during the tour");
            yield return Shot("market-shelves");
            SidWindows.CloseAll();
            yield return At(SidTutorial.Step.LeaveMarket);
            if (finished) yield break;
            Check(s.coins == coins, "Nothing was bought");
            Press(tour.TargetButton, "Leave the market");
            yield return At(SidTutorial.Step.ToBank, 30);
            if (finished) yield break;
            SidGame.I.ResetToHome();
            yield return null; yield return null;
            Check(Step == SidTutorial.Step.ToBank && SidTutorial.Active, "Unstuck me keeps this stop");
            SidPhone.Open("add-friends");
            yield return null;
            Check(!SidPhone.IsOpen, "The phone stays shut before the last stop");
            yield return WalkTo(SidTutorial.Step.Bank, "the bank");
            if (finished) yield break;
            yield return Shot("bank");
            Press(tour.TargetButton, "Enter bank");
            yield return At(SidTutorial.Step.Teller, 30);
            if (finished) yield break;

            // ---- the daily reward, with the teller
            yield return Says("teller", "Bank: the teller");
            yield return Shot("teller");
            var bonus = SidBankAccount.TodaysBonus;
            var balance = s.coins;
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
            Press(tour.TargetButton, "Exit bank");
            yield return At(SidTutorial.Step.ToWharf, 30);
            if (finished) yield break;

            // ---- the waterfront and back
            yield return WalkTo(SidTutorial.Step.View, SidTutorial.Wharf, true);
            if (finished) yield break;
            yield return Says(SidTutorial.Wharf, "Wharf: enjoy the view");
            yield return Shot("wharf", 1.5f);
            Check(SidCamera.I.mode == SidCamera.CamMode.Shot, "The camera looks out over the water");
            Check(tour.Choice(0) && tour.Choice(1), "Wharf: Try fishing and Back to " + SidTutorial.Avenue);

            // ---- a first catch, one short instruction at a time
            int fishBefore = s.fishCaught;
            Press(tour.Choice(0), "Try fishing");
            yield return Until(() => SidFishing.Current, 20);
            Check(SidFishing.Current && Step == SidTutorial.Step.Fish && SidGame.I.Mode == SidGame.GameMode.Minigame, "Fishing starts at the wharf with Summer’s rod");
            if (SidFishing.Current)
            {
                yield return new WaitForSecondsRealtime(.6f);
                Check(tour.TaskLine.StartsWith("Step 1") && tour.ChipButton.gameObject.activeInHierarchy && tour.StopFishingButton.gameObject.activeInHierarchy,
                    "Fishing: the task card says “" + tour.TaskLine + "” and Stop fishing shows");
                yield return Shot("fishing-cast", .2f);
                SidFishing.Current.TestStep();
                yield return null; yield return null;
                Check(tour.TaskLine.StartsWith("Step 2"), "Fishing: “" + tour.TaskLine + "”");
                yield return Shot("fishing-wait", .3f);
                SidFishing.Current.TestStep();
                yield return Until(() => SidFishing.Current.Stage == 2, 2);
                Check(tour.TaskLine.StartsWith("Step 3"), "Fishing: “" + tour.TaskLine + "”");
                SidFishing.Current.TestStep();
                yield return null; yield return null;
                Check(tour.TaskLine.StartsWith("Step 4"), "Fishing: “" + tour.TaskLine + "”");
                yield return Shot("fishing-reel", .2f);
                SidFishing.Current.TestStep();
                yield return null;
                Check(s.fishCaught == fishBefore + 1, "The fish goes in the bag");
            }
            yield return At(SidTutorial.Step.Fished, 8);
            if (finished) yield break;
            Check(!SidFishing.Current && SidGame.I.Mode == SidGame.GameMode.Play, "The game ends by itself after the first catch");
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
            yield return At(SidTutorial.Step.Return);
            if (finished) yield break;
            yield return WalkTo(SidTutorial.Step.Friends, "the " + SidTutorial.MeetingPoint);
            if (finished) yield break;

            // ---- the noticeboard: finding friends, then goodbye
            yield return Says("Add Friends", "Noticeboard: Summer points to finding friends");
            yield return Shot("friends");
            Check(tour.Choice(0) && tour.Choice(1), "Find friends and Maybe later");
            Press(tour.Choice(0), "Find friends");
            yield return Until(() => SidPhoneScreen.State == "add-friends", 8);
            Check(SidPhoneScreen.State == "add-friends" && SidGame.I.Mode == SidGame.GameMode.Phone && Step == SidTutorial.Step.Friends,
                "Add Friends opens on the phone during the tour (" + SidPhoneScreen.State + ")");
            yield return Shot("friends-phone", 1f);
            SidPhone.Close();
            yield return At(SidTutorial.Step.Finale);
            if (finished) yield break;
            Check(!SidPhone.IsOpen && SidGame.I.Mode == SidGame.GameMode.Play, "Closing the phone brings the goodbye");
            yield return Says("end of our tour", "Goodbye at the noticeboard");
            yield return Shot("finale");
            Check(tour.Choice(0) && tour.Choice(1), "Finish tour and Take me home");

            // ---- the way home
            Press(tour.Choice(1), "Take me home");
            yield return At(SidTutorial.Step.Town);
            yield return Shot("town-view-button");
            Press(SidHUD.I.viewButton, "Town view");
            yield return At(SidTutorial.Step.HomePin);
            yield return new WaitForSecondsRealtime(2.2f);
            SidTownOverview.TestPan = Vector2.right * 4;
            SidTownOverview.TestZoom = .3f;
            yield return null; yield return null;
            SidTownOverview.TestPan = Vector2.zero; SidTownOverview.TestZoom = 0;
            yield return Shot("town");
            Press(tour.TargetButton, "Select home in Town view");
            yield return At(SidTutorial.Step.Teleport);
            yield return Shot("teleport");
            Check(SidTownOverview.TestButton(SidTownOverview.TeleportHome), "Teleport to front door");
            yield return Until(() => !SidTutorial.Active && !SidTownOverview.Busy, 5);
            Check(!SidTutorial.Active && s.Flag(SidTutorial.DoneFlag) &&
                Vector3.Distance(SidPlayer.I.transform.position, house.outside.position) < 2, "Completed at home");

            // ---- replay: skip, and Finish tour where you stand
            SidTutorial.BeginAfterArrival(false);
            yield return At(SidTutorial.Step.Welcome);
            if (finished) yield break;
            tour = SidTutorial.I;
            yield return Shot("welcome");
            Press(tour.StartButton, "Show me my home");
            yield return At(SidTutorial.Step.Home);
            if (finished) yield break;
            Press(tour.SkipButton, "Skip tour");
            Check(!SidTutorial.Active && SidGame.I.Mode == SidGame.GameMode.Play, "Skipping releases controls");
            yield return null;
            SidTutorial.BeginAfterArrival(false);
            yield return At(SidTutorial.Step.Welcome);
            if (finished) yield break;
            tour = SidTutorial.I;
            tour.TestShow(SidTutorial.Step.View);
            yield return null; yield return null;
            Press(tour.Choice(1), "Back to " + SidTutorial.Avenue + " (no fishing)");
            yield return null; yield return null;
            Check(Step == SidTutorial.Step.Return && !SidFishing.Current, "The wharf can be left without fishing");
            tour.TestShow(SidTutorial.Step.Friends);
            yield return null; yield return null;
            Press(tour.Choice(1), "Maybe later");
            yield return null; yield return null;
            Check(Step == SidTutorial.Step.Finale && !SidPhone.IsOpen, "Maybe later goes straight to the goodbye");
            Check(s.Count(SidTutorial.GiftItem) == 0, "The gift comes once");
            Press(tour.StartButton, "Finish tour");
            Check(!SidTutorial.Active && s.Flag(SidTutorial.DoneFlag) && SidGame.I.Mode == SidGame.GameMode.Play, "Finish tour ends it on the spot");
            yield return Shot("finished", .5f);

            yield return Greetings();
            yield return ExitActions();
            yield return PlayAgain();
            if (finished) yield break;
            yield return ChoresCard();
            Finish();
        }

        /// <summary>The character screen that opens every Play tutorial: it is creation (no way out but Done), Summer says
        /// this line beside it, and it shows the look the player is wearing.  Done starts the tour.</summary>
        IEnumerator LookFirst(string line, string shot)
        {
            yield return Until(() => SidCustomizer.Creating && SidCustomizer.Current.Ready, 120);
            yield return new WaitForSecondsRealtime(1.5f);
            bool open = SidCustomizer.Creating && SidCustomizer.Current.Ready;
            Check(open, "Play tutorial opens the character screen first");
            if (!open) { Finish(); yield break; }
            var words = SidCustomizer.Current.Element("summer-words") as UnityEngine.UIElements.Label;
            Check(words != null && words.text == line, "Summer’s welcome on the character screen · “" + (words != null ? words.text : "nothing") + "”");
            Check(SidCustomizer.OpenTab == SidCustomizer.Tab.Character && SidCustomizer.Showing == SidPlayer.I.ModelId,
                "It opens on the characters, showing the one being worn (" + SidCustomizer.Showing + ")");
            Check(!SidTutorial.Active, "The tour waits for Done");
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
            yield return LookFirst(SidSummer.CreationAgainLine, "look-again");
            if (finished) yield break;
            yield return At(SidTutorial.Step.Home, 30);
            if (finished) yield break;
            s = SidSave.State;
            Check(SidPlayer.I.ModelId == worn && SidLooks.ModelId(s.look) == worn, "Done without a change keeps the look (" + SidPlayer.I.ModelId + ")");
            Check(Vector3.Distance(SidPlayer.I.transform.position, SidHousing.I.Mine.outside.position) < 2, "The tour starts again at the front door");
            yield return Shot("again-home");
            Press(SidTutorial.I.SkipButton, "Skip tour");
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

        /// <summary>Free play: the HUD's "chores left" card is a button in the street (as at home).  A click opens today's
        /// chores under it and leaves the player where they are (no trip home); inside a shop the card is put away.</summary>
        IEnumerator ChoresCard()
        {
            var market = SidStore.Get(SidTutorial.MarketId);
            var door = SidTownOverview.DoorInto(market);
            if (market) SidGame.I.PlaceAt(new SidSpawn { pos = market.outside.position + Vector3.up * .05f, yaw = market.outside.eulerAngles.y });
            yield return new WaitForSecondsRealtime(.8f);
            yield return Until(() => SidPhoneScreen.QuestLinksToChores, 5);
            Write("Chores today " + SidChores.TodayCount + ", done " + SidChores.DoneCount + ", goal in hand " + SidQuests.Current().Has +
                ", in " + (SidRoom.Current ? SidRoom.Current.name : "the town"));
            Check(SidPhoneScreen.QuestLinksToChores, "In the street the chores card is a button while chores are left");
            if (!SidPhoneScreen.QuestLinksToChores) yield break;
            yield return Shot("chores-card");
            Check(SidPhoneScreen.QuestTakesPointer, "The pointer lands on the chores card");
            // (a press and release through the panel, as the mouse's: not a call to the handler)
            var at = SidPlayer.I.transform.position;
            SidPhoneScreen.TestClickQuest();
            yield return Until(() => SidPhoneScreen.ChoresOpen && SidPhoneScreen.Animating == 0, 5);
            Check(SidPhoneScreen.ChoresOpen && SidPhoneScreen.ChoreRows > 0, "A real click on the chores card opens today's chores under it");
            Check(!SidHousing.I.InsideHouse && !SidChoreBoard.IsOpen && Vector3.Distance(at, SidPlayer.I.transform.position) < 1f, "The player stays in the street (no trip home)");
            yield return Shot("chores-card-list", .4f);
            if (market && market.room && door)
            {
                SidGame.I.Interact(door);
                yield return Until(() => SidRoom.Current == market.room && SidGame.I.Mode == SidGame.GameMode.Play, 8);
                yield return new WaitForSecondsRealtime(.8f);
                Check(SidPhoneScreen.QuestAway && !SidPhoneScreen.ChoresOpen && !SidPhoneScreen.QuestLinksToChores, "Inside the market the card and its list are put away");
            }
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
