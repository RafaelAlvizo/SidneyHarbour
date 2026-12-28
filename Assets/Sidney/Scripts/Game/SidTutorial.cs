using System;
using System.Collections;
using System.Linq;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.UI;

namespace SidneyHarbor.Game
{
    /// <summary>Summer's tour (Docs/SH-050.md): the Sidney BC News reporter welcomes a new player on a screen of her own
    /// (SidSummer.Welcome: Get started or Exit), then walks them through their home and a first decoration, a drive to
    /// Beacon Avenue, the Department Store (a little window-shopping), the bank's daily reward and Beacon Wharf, where
    /// she lends her rod for a first catch, shows Town view and says goodbye.  Before leaving the house she points
    /// out the chore board (to explore then, or later).
    /// The guide watches the ordinary game screens and moves on when the player does the thing: only a stop to look at
    /// something (the view, the goodbye) has a button.  This file is the route and its rules; SidTutorialStage.cs draws
    /// Summer, her words, the task card, the marker and the fishing coach.</summary>
    [DefaultExecutionOrder(300)]
    public sealed partial class SidTutorial : MonoBehaviour
    {
        internal enum Step
        {
            Welcome, Home, Sit, Decorate, Chores, LeaveHome,
            Car, Choose, Ride, Retry,
            ToStore, Store, StoreInside, StoreMore, LeaveStore,
            ToBank, Bank, Teller, LeaveBank,
            ToWharf, View, Fish, Fished,
            Town, TownLook, HomePin, Teleport, Finale
        }
        internal Step Current { get; private set; }
        public static SidTutorial I { get; private set; }
        public static bool Active => I && I.panel;
        public static bool Busy => pending || Active || (I && I.waiting);
        public const string DoneFlag = "tutorial_done";
        /// <summary>Summer's housewarming gift (once a save): the piece the decorating step places for free.</summary>
        internal const string GiftFlag = "tutorial_gift", GiftItem = "furn_plant_small";
        internal const string Avenue = "Beacon Avenue", Wharf = "Beacon Wharf", StoreName = "Department Store";
        internal static bool TownAllowed => Active && I.Current >= Step.Town;
        /// <summary>Summer stands where the minimap is.  It comes back, with the way drawn on it, while the player walks a leg.</summary>
        internal static bool HidesMinimap => SidSlideTour.Locked && !SidSlideTour.ShowsMinimap || Active && !(I.walkTo.HasValue && !I.expanded);
        static bool pending, skippedEarly;
        /// <summary>Skip was chosen on the character screen, before the town: the tour does not start.</summary>
        internal static bool SkippedEarly => skippedEarly;
        /// <summary>Play tutorial was pressed and its town is on the way (the welcome screen has been shown).</summary>
        internal static bool Pending => pending;
        bool waiting, opened, placed, framing, going, routeMine, gift, gifted, bonusWaiting, markerWalk, picked;
        /// <summary>SH-068: the home's stops can be done again before moving on (sit down again, decorate some more, open
        /// the board again).  Each has been done once; the player sat down this time (so standing up and sitting again counts).</summary>
        bool satOnce, decoratedOnce, boardOnce, seatedSeen;
        /// <summary>"Sit again" was pressed: the player stands, and sits back down at this time (so it shows).</summary>
        float sitAgainAt;
        float walkIdle; int walkTries, rideTries; Vector3 walkFrom;
        // a first catch at the wharf: the fish landed (and when), how often the walk to the water's edge was tried
        string caught; float caughtAt; int edgeTries;
        float goingAt, stillSince, nudgedAt = -9, lookedAt, viewSide;
        int itemsBefore;
        Vector3 lastCar, meet, wharf, wharfMark, seaward, indoorFrom, downtown;
        Vector3? walkTo; string walkLabel, task = "";
        SidInteractable target, bankDoor, storeDoor, seat, board;
        /// <summary>Sections of the store looked into since the choice became the player's (the whole store is theirs).</summary>
        int browsed;
        /// <summary>The town view's two lessons: it has been turned, and where it stood when the lesson began.</summary>
        int turnsFrom; bool turned;
        SidStore store;
        /// <summary>The section of the store Summer opened with the player (the others are theirs to pick from).</summary>
        string seenSection;
        SidHousing.House house;
        bool hasStore, hasWharf;
        Button labelled; string[] labelledFor;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { I = null; pending = false; skippedEarly = false; FromTitle = false; }

        void OnEnable() { SidDeptShop.ItemChosen += ItemChosen; }
        void OnDisable() { SidDeptShop.ItemChosen -= ItemChosen; }
        void ItemChosen(SidDeptSection section, SidDeptItem item) { if (Active && InStore) picked = true; }
        bool InStore => Current == Step.StoreInside || Current == Step.StoreMore;

        /// <summary>This arrival in town came from Play tutorial on the title screen: the whole tour again, from the
        /// character screen, whoever the player is (a new one, or one who has had their look and their home for months).</summary>
        internal static bool FromTitle { get; private set; }

        /// <summary>Play tutorial on the title screen: Summer's welcome first.  Get started opens the town for the tour
        /// (the character screen, then the front door); Exit leaves the player on the title screen.</summary>
        public static void StartFromTitle()
        {
            if (!SidGame.I || SidGame.I.Starting || !SidAccount.CanPlay || SidSummer.WelcomeOpen) return;
            skippedEarly = false;
            SidSummer.Welcome(BeginFromTitle, null);
        }

        static void BeginFromTitle()
        {
            if (!SidGame.I || SidGame.I.Starting || !SidAccount.CanPlay) return;
            pending = true;
            if (SidAccount.Automated)
            {
                if (SidSave.HasSave) SidGame.I.Continue();
                else SidGame.I.NewGame(SidSave.Settings.playerName, new SidLook());
            }
            else SidTownLoading.Show().Begin(SidOnline.PlayPrivate);
        }

        public static bool TakePending() { bool start = pending; pending = false; FromTitle = start; return start; }

        public static void BeginAfterArrival(bool newLife)
        {
            if (!I) I = new GameObject("Summer’s tour").AddComponent<SidTutorial>();
            if (!Active && !I.waiting) I.StartCoroutine(I.Greet());
        }

        IEnumerator Greet()
        {
            waiting = true;
            var game = SidGame.I;
            while (game && game.Started && (SidCustomizer.IsOpen || game.Mode != SidGame.GameMode.Play ||
                SidTownLoading.Visible || (SidHousing.I && (SidHousing.I.Choosing || SidHousing.I.Building))))
                yield return null;
            waiting = false; FromTitle = false;          // (the screens before the town have been and gone)
            if (skippedEarly) { skippedEarly = false; yield break; }          // (Skip, on the character screen)
            if (!game || !game.Started) yield break;
            house = SidHousing.I ? SidHousing.I.Mine : null;
            bankDoor = SidTownOverview.DoorInto(SidStore.Get(SidBank.StoreId));
            if (house?.ctx == null || !house.door || !SidVehicle.Player || !bankDoor || !SidBank.I)
            {
                SidHUD.I?.Toast("The tour needs a home, a car and an open bank. Play Tutorial on the title screen shows you around in the meantime.", SidUI.Sea, 5);
                yield break;
            }
            FindPlaces();
            Build();
            Restart();
        }

        /// <summary>The stops in town: the Department Store (where the car parks), the bank and the end of the wharf.
        /// Without a store the car parks by the noticeboard at the roundabout, as it used to.</summary>
        void FindPlaces()
        {
            SidCozyData.Load(); SidNavMesh.Ensure();
            var world = SidWorld.I; var round = SidCozyData.Roundabout;
            Vector3 Ground(Vector3 p) => NavMesh.SamplePosition(p, out var hit, 8, NavMesh.AllAreas) ? hit.position : p;
            var notice = world ? world.Poi("board", "board") : null;
            meet = Ground(notice != null ? notice.V3("pos") : round + new Vector3(20, .15f, -5.5f));
            store = SidStore.Get(SidDepartmentStore.StoreId);
            storeDoor = SidTownOverview.DoorInto(store);
            hasStore = store && store.outside && store.room && storeDoor && SidDepartmentStore.I;
            downtown = hasStore ? store.outside.position : meet;
            var pier = world ? world.Poi("fishing", "wharf_fishing") : null;
            hasWharf = pier != null;
            wharfMark = hasWharf ? pier.V3("pos") : meet;
            wharf = Ground(wharfMark);
            seaward = Vector3.ProjectOnPlane(wharfMark - round, Vector3.up).normalized;
            if (seaward.sqrMagnitude < .1f) seaward = Vector3.right;
        }

        internal static void Restart()
        {
            if (!Active) return;
            I.going = false; I.gifted = false;
            I.satOnce = I.decoratedOnce = I.boardOnce = I.seatedSeen = false; I.sitAgainAt = 0;
            SidCarCall.Cancel();
            if (SidVehicle.Driving) SidVehicle.Driving.Exit();
            SidGame.I.PlaceAt(I.house.ctx.outside);
            SidVehicle.Player.ParkAtHome(true);
            // She has already said hello on her welcome screen: straight to the front door.
            if (SidSummer.Introduced)
            {
                SidSummer.Introduced = false; I.cheerPose = SidSummer.Pose.Wave;
                I.Show(Step.Home, "Ready? Come on, I’ll show you your new home.");
            }
            else I.Show(Step.Welcome);
        }

        // ---------------------------------------------------------------- the stops
        void Show(Step next, string cheer = null)
        {
            ReleaseShot(); EndRoute();
            Current = next;
            opened = placed = going = markerWalk = picked = false;
            target = null; walkTo = null; walkLabel = null; labelled = null;
            string chapter = "Your new home", line = "", label = "";
            task = "";
            var pose = SidSummer.Pose.Present;
            bool sticky = false;
            offers.Clear();
            var s = SidSave.State; var player = SidPlayer.I;
            switch (next)
            {
                case Step.Welcome:
                    // (a tour that starts without her welcome screen: Skip this step in the pause menu, the checks)
                    chapter = "Welcome"; pose = SidSummer.Pose.Wave; sticky = true;
                    line = "Welcome to Sidney Harbour! I’m Summer, and I’ll show you around town. Shall we start with your new home?";
                    Offer("Show me my home", () => Show(Step.Home));
                    break;
                case Step.Home:
                    target = house.door; label = "Front door";
                    line = "Here’s your new home on " + house.plot.street + "! Click the front door to step inside.";
                    task = "Click your front door";
                    break;
                case Step.Sit:
                    if (!satOnce || !seat || !seat.isActiveAndEnabled) seat = FindSeat();
                    if (!seat) { Show(Step.Decorate, cheer); return; }
                    target = seat; pose = SidSummer.Pose.Point;
                    if (!satOnce)
                    {
                        // (a home starts with just a bed, a wardrobe and a TV: the seat may be in another room)
                        string room = ShowRoomOf(seat);
                        label = "Sit here";
                        line = (room != null ? "Here’s your " + room + ". " : "") + "Make yourself at home! Click the highlighted " + SeatName(seat) + " to sit down.";
                        task = "Click the highlighted " + SeatName(seat);
                    }
                    else
                    {
                        label = "Sit again";
                        line = "Comfy? Sit down again as often as you like. When you’re ready, we’ll find a spot for your first decoration.";
                        task = "Sit again, or continue the tour";
                        Offer("Sit again", SitAgain);
                        Offer("Continue the tour", () => Show(Step.Decorate), false);
                    }
                    break;
                case Step.Decorate:
                    // her housewarming fern, on every tour (a replay too), unless one is still waiting in the bag
                    if (!gifted && SidCatalog.Get(GiftItem) != null)
                    {
                        gifted = true; s.SetFlag(GiftFlag);
                        if (s.Count(GiftItem) < 1) s.Add(GiftItem, 1);
                    }
                    gift = s.Count(GiftItem) > 0;
                    itemsBefore = house.ctx.items.Count;
                    if (decoratedOnce)
                    {
                        line = "Your home is yours to make. Decorate some more, or shall we carry on? You can come back to it any time.";
                        task = "Decorate again, or continue the tour";
                        Offer("Decorate again", () => SidHome.Enter());
                        Offer("Continue the tour", () => Show(Step.Chores), false);
                        break;
                    }
                    line = gift ? "Now let’s find a spot for your first decoration. I’ve tucked a housewarming gift in your bag: a little fern! Click Decorate."
                        : "Now let’s find a spot for your first decoration. Click Decorate, pick a piece and set it down where you like.";
                    task = "Click Decorate";
                    break;
                case Step.Chores:
                    // before heading out: the chore board, to explore now or to leave for later
                    board = FindBoard();
                    if (!board) { Show(Step.LeaveHome, cheer); return; }
                    s.SetFlag("summer_tip_chores");          // (her tip about the board, after the tour, has been given here)
                    target = board; label = "Chore board"; pose = SidSummer.Pose.Notepad;
                    ShowRoomOf(board);
                    if (boardOnce)
                    {
                        line = "Every chore you finish pays coins, and the board has new ones each day. Open it again, or shall we head out?";
                        task = "Open the chore board again, or continue the tour";
                        Offer("Open the board again", Select);
                        Offer("Continue the tour", () => Show(Step.LeaveHome), false);
                        break;
                    }
                    line = "Before we go: that cork board on the wall is your chore board. A few small jobs show up on it every day; each one is a quick little game that pays coins. Want to take a look?";
                    task = "Explore the chore board, or continue the tour";
                    Offer("Explore the chore board", Select);
                    Offer("Continue the tour", () => Show(Step.LeaveHome), false);
                    break;
                case Step.LeaveHome:
                    pose = SidSummer.Pose.Point;
                    line = "This home is all yours. Ready to see the town? Click Exit house.";
                    task = "Click Exit house";
                    break;
                case Step.Car:
                    chapter = "Off to " + Avenue; target = SidVehicle.Player.door; label = "My car";
                    line = "The shops are on " + Avenue + ", a short drive away. There’s your car! Click it to hop in.";
                    task = "Click your car";
                    break;
                case Step.Choose:
                    chapter = "Off to " + Avenue; label = "Destinations"; pose = SidSummer.Pose.Notepad;
                    line = "Click Destinations, then choose " + Avenue + ".";
                    task = "Click Destinations";
                    break;
                case Step.Ride:
                    chapter = "Off to " + Avenue; pose = SidSummer.Pose.Mic; sticky = true;
                    lastCar = SidVehicle.Player.transform.position; stillSince = Time.time;
                    line = "Sit back and enjoy the ride! Your car follows the traffic lights and parks itself.";
                    task = "Enjoy the ride";
                    break;
                case Step.Retry:
                    chapter = "Off to " + Avenue; pose = SidSummer.Pose.Notepad; sticky = true;
                    line = "Hmm, that route is blocked. Try it again, or park nearby and we’ll walk the rest.";
                    Offer("Try the route again", DriveToTown);
                    Offer("Park nearby", () =>
                    {
                        if (!ParkNearTown()) SidHUD.I?.Toast("There’s no space near " + Avenue + " yet. Try the route again.", SidUI.Sea, 3);
                    }, false);
                    break;
                case Step.ToStore:
                    chapter = Avenue; pose = SidSummer.Pose.Mic; Walk(store.outside.position, StoreName);
                    line = "Here we are: " + Avenue + ", where you’ll find all the shops! First stop: the " + StoreName + ". Click the marker and you’ll walk right to it.";
                    task = "Click the marker to walk to the " + StoreName;
                    break;
                case Step.Store:
                    chapter = StoreName; target = storeDoor; label = StoreName;
                    line = "This is the " + store.label + ", our first stop on " + Avenue + ". Click the door to step inside.";
                    task = "Click the door to go in";
                    break;
                case Step.StoreInside:
                {
                    // a little window-shopping: one section together, then one of the player's own choosing
                    chapter = StoreName; pose = SidSummer.Pose.Point;
                    var section = FirstSection();
                    target = SectionPoint(section);
                    if (section == null || !target) { Show(Step.LeaveStore, cheer); return; }
                    label = section.name; seenSection = section.id; browsed = 0;
                    line = "Welcome to the " + StoreName + "! Every section has its own sign. Let’s window-shop: click the " + section.name + " sign to see what’s on the shelves.";
                    task = "Click the " + section.name + " sign";
                    break;
                }
                case Step.StoreMore:
                    chapter = StoreName;
                    // the whole store is the player's now: every section, as often as they like, until they say so
                    line = browsed == 0 ? "Your turn! The whole store is yours to explore: click any section to see its shelves. Nothing needs buying today."
                        : "Keep exploring as long as you like! Click any section, or choose Continue the tour when you’re ready.";
                    task = "Click any section, or continue the tour";
                    Offer("Continue the tour", () => Show(Step.LeaveStore), browsed > 0);
                    break;
                case Step.LeaveStore:
                    chapter = StoreName; target = StoreExit(); label = "Exit"; pose = SidSummer.Pose.Point;
                    line = "Next stop: the bank! Click the door to head back out.";
                    task = "Click the door to head out";
                    break;
                case Step.ToBank:
                    chapter = Avenue; pose = SidSummer.Pose.Point; Walk(SidBank.I.store.DoorPosition, "Bank");
                    line = hasStore ? "The " + SidBank.VenueName + " is a short walk along the avenue, and there’s a little something waiting for you there. Click the marker!"
                        : "Here we are: " + Avenue + ", where you’ll find all the shops! First stop: the " + SidBank.VenueName + ". Click the marker and you’ll walk right to it.";
                    task = "Click the marker to walk to the bank";
                    break;
                case Step.Bank:
                    chapter = SidBank.VenueName; target = bankDoor; label = "Bank";
                    line = "Here’s the " + SidBank.VenueName + ". Click the door to step inside.";
                    task = "Click the door to go in";
                    break;
                case Step.Teller:
                    chapter = SidBank.VenueName; pose = SidSummer.Pose.Notepad;
                    target = BankPoint("teller", SidBankZone.Kind.Teller) ?? BankPoint("atm", SidBankZone.Kind.Atm); label = "Teller";
                    bonusWaiting = SidBankAccount.TodaysBonus.ready;
                    line = bonusWaiting ? "A daily reward is waiting for you here! Walk up to the teller’s window, or click its marker, then choose Daily bank bonus."
                        : "You’ve already had today’s reward, so come back tomorrow for more. Walk up to the teller to say hello, then close the window.";
                    task = bonusWaiting ? "Go to the teller to collect your daily reward" : "Go to the teller to say hello";
                    break;
                case Step.LeaveBank:
                    chapter = SidBank.VenueName; target = BankPoint(null, SidBankZone.Kind.Entrance) ?? ExitOf(SidBank.I.store.room); label = "Exit"; pose = SidSummer.Pose.Point;
                    line = hasWharf ? "Last stop: the waterfront! Head for the door, or click its marker, to step out." : "That’s the bank. Head for the door, or click its marker, to step out.";
                    task = "Go to the door to head out";
                    break;
                case Step.ToWharf:
                    chapter = "The waterfront"; pose = SidSummer.Pose.Point; Walk(wharf, Wharf);
                    line = Wharf + " is at the far end of the avenue, and it’s a lovely walk. Click the marker!";
                    task = "Click the marker to walk to " + Wharf;
                    break;
                case Step.View:
                    chapter = "The waterfront"; pose = SidSummer.Pose.Mic; sticky = true;
                    if (player) player.Click.Stop();
                    line = "This is " + Wharf + ". Take a moment to enjoy the view! You can fish right off the pier, too. Want to try? I’ll lend you my rod.";
                    task = "Enjoy the view";
                    Offer("Try fishing", () => Show(Step.Fish));
                    Offer("Skip fishing", () => Show(Step.Town), false);
                    break;
                case Step.Fish:
                    // the fishing game itself, with the coach at the top of the screen (SidTutorialStage: four lamps, one instruction)
                    chapter = "The waterfront"; pose = SidSummer.Pose.Point;
                    caught = null; caughtAt = 0; edgeTries = 0;
                    line = "Here’s my rod! Watch the four lights at the top: they show each step.";
                    task = "Step up to the water’s edge";
                    break;
                case Step.Fished:
                    chapter = "The waterfront"; pose = caught != null ? SidSummer.Pose.Clap : SidSummer.Pose.Present; sticky = true;
                    line = (caught != null ? "You caught a " + SidCatalog.Name(caught) + "! That’s " + SidFishArt.Coins(caught) + " coins for you. " : "No catch this time? The fish will still be here. ") +
                        "To fish on your own, press I outdoors, pick Fishing rod, then press E by the water.";
                    task = "Fish again, or continue the tour";
                    Offer("Continue the tour", () => Show(Step.Town));
                    Offer("Fish again", () => Show(Step.Fish), false);
                    break;
                // the last lesson, one small step at a time with an arrow on each: Town view (open it, turn it, find
                // home on it, teleport there or come back), then the goodbye
                case Step.Town:
                    chapter = "Town view"; pose = SidSummer.Pose.Point; sticky = true; turned = false;
                    line = "One last thing before I go: Town view, your bird’s-eye map of Sidney Harbour. Click the Town view button to open it.";
                    task = "Click Town view";
                    // (played with the keys there is no row of buttons: hers opens it)
                    if (!SidPov.Click) Offer("Open Town view", () => SidPov.SetView(SidPov.ViewMode.TownOverview, false));
                    break;
                case Step.TownLook:
                    chapter = "Town view"; sticky = true; turnsFrom = SidTownOverview.Turns;
                    line = "Here’s the whole town from above! Drag to move around, scroll to zoom, and click the arrows at the sides to turn the view. Try an arrow now.";
                    task = "Click an arrow at the side to turn the view";
                    Offer("Next", () => { turned = true; Show(Step.HomePin); }, false);
                    break;
                case Step.HomePin:
                    chapter = "Town view"; label = "My home"; pose = SidSummer.Pose.Point; sticky = true;
                    line = "Every pin is a place you can visit. That one is your home: click it!";
                    task = "Click the pin on your home";
                    break;
                case Step.Teleport:
                    chapter = "Town view"; sticky = true;
                    line = "Teleport to front door takes you home in a blink. Or click Back to me to stay right where you are.";
                    task = "Click Teleport to front door, or Back to me";
                    break;
                case Step.Finale:
                    chapter = "That’s the tour!"; pose = SidSummer.Pose.Wave; sticky = true;
                    line = "That’s our tour! Town view takes you anywhere, and today’s chores wait on the card at the top left: click one and you’ll go home to do it. See you around town!";
                    Offer("Finish the tour", Finish);
                    break;
            }
            if (walkTo.HasValue && label == "") label = walkLabel;
            indoorFrom = player ? player.transform.position : Vector3.zero;
            lookedAt = Time.unscaledTime; viewSide = 0;
            Present(chapter, line, label, pose, cheer, sticky);
            Frame();
            if (next == Step.Fish) FishTick();
        }

        /// <summary>The fishing stop: cast as soon as there is open water in front of the player (walking to the edge of the
        /// wharf first when there is not), end the game a moment after the first catch, and move on when it is over.</summary>
        void FishTick()
        {
            var game = SidGame.I; var player = SidPlayer.I;
            var fishing = SidFishing.Current;
            if (fishing)
            {
                opened = true;
                if (fishing.Catches > 0 && caught == null) { caught = fishing.LastCatch; caughtAt = Time.unscaledTime; }
                if (caught != null && Time.unscaledTime - caughtAt > 2.2f) fishing.Quit();
                return;
            }
            if (opened)
            {
                if (caught != null) Celebrate();
                Show(Step.Fished, caught != null ? "What a catch!" : null);
                return;
            }
            if (game.Mode != SidGame.GameMode.Play) return;
            var at = player.transform.position;
            if (SidFieldKit.ClearCast(at, seaward, out var dir) || (!player.Click.Active && edgeTries >= 2))
            {
                player.Click.Stop();
                if (player.IsSeated) player.Stand();
                SidFishing.CastTowards(dir);
            }
            else if (!player.Click.Active) { edgeTries++; player.Click.GoTo(wharf, false, false); }
        }

        void Walk(Vector3 to, string name)
        {
            walkTo = to; walkLabel = name;
            SidRoute.Start(to, name); routeMine = true;
            // turn the camera the way we are going, so the marker is ahead and not behind the player's back
            var way = to - SidPlayer.I.transform.position; way.y = 0;
            if (SidCamera.I && way.sqrMagnitude > 9 && !SidLocationView.On) SidCamera.I.TurnTo(Mathf.Atan2(way.x, way.z) * Mathf.Rad2Deg);
        }

        void EndRoute()
        {
            if (routeMine && SidRoute.Active) SidRoute.End();
            routeMine = false;
        }

        /// <summary>A seat in the home, the room the player came into first: the armchair or the sofa before a dining chair,
        /// and the edge of the bed when that is all there is (SH-068: a new home has no other furniture).</summary>
        SidInteractable FindSeat()
        {
            var ctx = house.ctx; int room = ctx.layout.rooms.Count > 0 ? SidHomeRooms.Current(ctx) : -1;
            return SidInteractable.All.Where(it => it && it.kind == SidKind.Seat && it.id == "home_seat" && it.isActiveAndEnabled && !it.occupied && it.Available &&
                    it.GetComponentInParent<SidFurniture>() is SidFurniture f && f.home == ctx)
                .OrderBy(it => room < 0 || RoomOf(it.transform.position) == room ? 0 : 1)
                .ThenBy(it => SeatName(it) == "chair" ? 2 : SeatName(it) == "bed" ? 1 : 0)
                .ThenBy(it => (it.transform.position - SidPlayer.I.transform.position).sqrMagnitude).FirstOrDefault();
        }

        /// <summary>The chore board, the one in the room on screen first (it may hang in another room).</summary>
        SidInteractable FindBoard()
        {
            var ctx = house.ctx; int room = ctx.layout.rooms.Count > 0 ? SidHomeRooms.Current(ctx) : -1;
            return SidInteractable.All.Where(it => it && it.kind == SidKind.Chores && it.isActiveAndEnabled && ctx.Contains(it.transform.position, -.6f))
                .OrderBy(it => room < 0 || RoomOf(it.transform.position, .5f) == room ? 0 : 1).FirstOrDefault();
        }

        /// <summary>The room of the home a point is in (walls count with <paramref name="grow"/>), or -1.</summary>
        int RoomOf(Vector3 world, float grow = 0)
        {
            var ctx = house.ctx; var l = ctx.ToLocal(world);
            for (int i = 0; i < ctx.layout.rooms.Count; i++)
            {
                var r = ctx.layout.rooms[i];
                if (new Rect(r.xMin - grow, r.yMin - grow, r.width + grow * 2, r.height + grow * 2).Contains(new Vector2(l.x, l.z))) return i;
            }
            return -1;
        }

        /// <summary>Takes the player to the room <paramref name="it"/> is in when that is not the one on screen (the home
        /// view shows one room at a time).  Returns the room's name (lower case) when it moved, else null.</summary>
        string ShowRoomOf(SidInteractable it)
        {
            var ctx = house.ctx;
            if (!it || ctx.layout.rooms.Count < 2 || SidPlayer.I.IsSeated) return null;
            int room = RoomOf(it.transform.position, .5f), here = SidHomeRooms.Current(ctx);
            if (room < 0 || room == here) return null;
            SidHomeRooms.Visit(ctx, room);
            return SidHomeRooms.Current(ctx) == room ? SidHomeRooms.Name(ctx, room).ToLowerInvariant() : null;
        }

        /// <summary>"Sit again": up, and back down on the same seat.</summary>
        void SitAgain()
        {
            var player = SidPlayer.I;
            if (player.IsSeated) player.Stand();
            seatedSeen = false; going = false;
            sitAgainAt = Time.unscaledTime + .7f;          // (next to the seat it would sit again in the same frame)
        }

        static string SeatName(SidInteractable it)
        {
            var f = it ? it.GetComponentInParent<SidFurniture>() : null; string item = f ? f.item ?? "" : "";
            if (it && it.GetComponentInParent<SidFurniture>() is SidFurniture bf && bf.transform.GetComponentsInChildren<SidInteractable>().Any(x => x.kind == SidKind.Bed)) return "bed";
            return item.Contains("sofa") || item.Contains("couch") ? "sofa" : item.Contains("armchair") ? "armchair" : item.Contains("bench") ? "bench" : "chair";
        }

        /// <summary>The section Summer opens with the player: Furniture when it has something on its shelves, else the
        /// fullest one (an empty catalog still opens, and says so).</summary>
        static SidDeptSection FirstSection()
        {
            var furniture = SidDeptCatalog.Get(SidDeptCatalog.Furniture);
            if (furniture != null && furniture.items.Count > 0) return furniture;
            return SidDeptCatalog.Sections.OrderByDescending(s => s.items.Count).FirstOrDefault() ?? furniture;
        }

        /// <summary>A section's shop point on the sales floor (under its sign).</summary>
        static SidInteractable SectionPoint(SidDeptSection section) => section == null || !SidDepartmentStore.I ? null
            : SidDepartmentStore.I.ShopPoints.FirstOrDefault(p => p && p.id == section.id);

        /// <summary>One of the store's sections was picked on its gold label (the player's own choice): walk up to it and
        /// open its shop.</summary>
        void Browse(SidInteractable point)
        {
            var game = SidGame.I; var player = SidPlayer.I;
            if (Current != Step.StoreMore || !point || going || game.Mode != SidGame.GameMode.Play) return;
            if (player.IsSeated) player.Stand();
            target = point; going = true; goingAt = Time.time;
            player.Click.GoUse(point);
            Collapse();
        }

        /// <summary>The way out of the Department Store: its door, which is also what the room's Exit button goes through.</summary>
        SidInteractable StoreExit()
        {
            var view = SidLocationView.Active;
            return view && view.exit && SidRoom.Of(view.exit.transform) == store.room ? view.exit : ExitOf(store.room);
        }

        /// <summary>The door back out of a shop's room.</summary>
        static SidInteractable ExitOf(SidRoom room) => !room ? null : SidInteractable.All
            .Where(it => it && it.kind == SidKind.Door && it.target && it.isActiveAndEnabled && SidRoom.Of(it.transform) == room && SidRoom.Of(it.target) != room)
            .OrderBy(it => (it.transform.position - SidPlayer.I.transform.position).sqrMagnitude).FirstOrDefault();

        static SidInteractable BankPoint(string id, SidBankZone.Kind kind)
        {
            var points = SidBank.I.Zones.Where(z => z.kind == kind).SelectMany(z => z.points)
                .Where(p => p && p.isActiveAndEnabled && (id == null || p.id == id)).ToList();
            // The middle teller is the one the town's cashier stands at.
            return points.Count == 0 ? null : points.OrderBy(p => p.transform.position.x).ElementAt(points.Count / 2);
        }

        // ---------------------------------------------------------------- the camera
        // Keep the camera on the building, car or counter even if the normal follow view faces away from it.
        void Frame()
        {
            if (!SidCamera.I || SidLocationView.On) return;
            var player = SidPlayer.I;
            Vector3 centre, outward;
            float back, elevation, lens = 47;
            bool cut = SidSave.Settings.reduceMotion;
            switch (Current)
            {
                case Step.Car:
                    var car = SidVehicle.Player.transform;
                    centre = car.position + Vector3.up * .75f;
                    outward = (car.right - car.forward * .45f).normalized;
                    if (Vector3.Dot(outward, house.outside.position - car.position) > 0) outward = -outward;
                    back = 6.5f; elevation = 5.5f;
                    break;
                case Step.Welcome:
                    // Start on the path, looking at the player from the street. The ordinary
                    // follow camera can land behind the front wall on the first frame.
                    centre = house.door.transform.position;
                    outward = Vector3.ProjectOnPlane(house.outside.position - centre, Vector3.up).normalized;
                    if (outward.sqrMagnitude < .1f) outward = house.outside.forward;
                    centre = house.ctx.outside.pos + Vector3.up * 1.1f;
                    back = 4.3f; elevation = 1.6f; cut = true;
                    break;
                case Step.Home:
                case Step.Store:
                case Step.Bank:
                    if (!target) return;
                    centre = target.transform.position;
                    Vector3 outside = Current == Step.Home ? house.outside.position : Current == Step.Store ? store.outside.position : SidBank.I.store.outside.position;
                    outward = Vector3.ProjectOnPlane(outside - centre, Vector3.up).normalized;
                    if (outward.sqrMagnitude < .1f) outward = target.transform.forward;
                    centre.y = outside.y + (Current == Step.Home ? 2f : 2.6f);
                    // (the store is three lots wide: further back, to see its sign)
                    back = Current == Step.Home ? 11 : Current == Step.Store ? 17 : 13; elevation = 5;
                    break;
                // (inside the bank and the store the view is the game's own: the whole room, and the player free to walk it)
                case Step.View:
                case Step.Fished:
                case Step.Finale:
                    // Over the player's shoulder and out across the water, drifting a little.
                    if (!hasWharf || !Near(player.transform.position, wharfMark, 30)) return;
                    var feet = player.transform.position;
                    float sway = cut ? 0 : Mathf.Sin((Time.unscaledTime - lookedAt) * .25f) * 1.2f;
                    var side = Vector3.Cross(Vector3.up, seaward);
                    var far = feet + seaward * 42 + Vector3.up * .6f;
                    if (viewSide == 0)
                    {
                        // stand on the side of the pier where no shed or café wall fills the picture
                        viewSide = -1;
                        foreach (float k in new[] { -1f, 1f })
                        {
                            var from = feet - seaward * 6.5f + side * (1.6f * k) + Vector3.up * 3.1f;
                            if (Physics.CheckSphere(from, 1.4f, ~0, QueryTriggerInteraction.Ignore) ||
                                Physics.SphereCast(from, 1.2f, (far - from).normalized, out _, 30, ~0, QueryTriggerInteraction.Ignore)) continue;
                            viewSide = k; break;
                        }
                    }
                    var eye = feet - seaward * 6.5f + side * ((1.6f + sway) * viewSide) + Vector3.up * 3.1f;
                    SidCamera.I.Shot(eye, far, 54);
                    framing = true;
                    return;
                default:
                    return;
            }
            var c = SidCamera.I;
            var pos = centre + outward * back + Vector3.up * elevation;
            c.Shot(pos, centre, lens);
            if (cut) c.transform.SetPositionAndRotation(pos, Quaternion.LookRotation(centre - pos));
            framing = true;
        }

        /// <summary>The stops where the camera looks out over the water (it drifts, so it is framed every frame).</summary>
        bool Seaview => Current == Step.View || Current == Step.Fished || Current == Step.Finale;

        void ReleaseShot()
        {
            if (framing && SidCamera.I && SidCamera.I.mode == SidCamera.CamMode.Shot)
            {
                SidCamera.I.mode = SidCamera.CamMode.Follow;
                SidCamera.I.Snap();
            }
            framing = false;
        }

        // ---------------------------------------------------------------- what the player may use
        internal static bool Allows(SidInteractable it)
        {
            if (!Active || it == I.target) return true;
            switch (I.Current)
            {
                case Step.LeaveHome: return it == I.house.plot.exitDoor;
                // (any seat at home: sitting down again is part of this stop)
                case Step.Sit: return it.kind == SidKind.Seat && it.id == "home_seat";
                // (the whole store: its sections, anything else on the sales floor, and the way out for a player who has seen enough)
                case Step.StoreMore: return it.kind == SidKind.DepartmentStore || SidRoom.Of(it.transform) == I.store.room;
                case Step.Teller: return it.kind == SidKind.Bank && (it.id == "atm" || it.id == "teller");
            }
            return false;
        }

        /// <summary>The player tried something that is not part of this stop: say what is.</summary>
        internal static void Nudge()
        {
            if (!Active || Time.unscaledTime - I.nudgedAt < 4) return;
            I.nudgedAt = Time.unscaledTime;
            string now = I.TaskNow();
            SidHUD.I?.Toast(string.IsNullOrEmpty(now) ? "Let’s finish this stop first." : "Let’s finish this stop first: " + char.ToLowerInvariant(now[0]) + now.Substring(1) + ".", SidUI.Sea, 3);
            I.Expand();
        }

        internal static bool AllowsAction(string id)
        {
            if (!Active) return true;
            if (I.Current == Step.Decorate) return id == SidHomeRooms.Decor;
            return I.Current == Step.LeaveHome;
        }

        internal static bool WorldPress(Ray ray)
        {
            if (!Active || !I.target || I.going || SidGame.I.Mode != SidGame.GameMode.Play) return false;
            var hit = I.target.transform.position;
            float radius = 1.35f;
            if (I.Current == Step.Car) { hit = SidVehicle.Player.transform.position + Vector3.up * .8f; radius = 2.25f; }
            if (I.Current == Step.Home || I.Current == Step.Bank || I.Current == Step.Store) { radius = 4; hit += Vector3.up; }
            if (!new Bounds(hit, Vector3.one * radius * 2).IntersectRay(ray)) return false;
            I.Select();
            return true;
        }

        /// <summary>The marker, or the thing under it, was clicked: walk there and use it.</summary>
        void Select()
        {
            if (!Active) return;
            if (Current == Step.HomePin) { SidTownOverview.SelectHome(); return; }
            var game = SidGame.I; var player = SidPlayer.I;
            if (game.Mode != SidGame.GameMode.Play) return;
            if (Current == Step.Choose) { SidDriveMenu.Open(SidVehicle.Driving); return; }
            if (walkTo.HasValue)
            {
                if (player.IsSeated) player.Stand();
                player.Click.GoTo(walkTo.Value, false, true, pavement: true);
                markerWalk = true; walkIdle = 0; walkTries = 0; walkFrom = player.transform.position;
                Collapse();
                return;
            }
            if (!target || going) return;
            if (player.IsSeated && target.kind != SidKind.Seat) player.Stand();
            going = true; goingAt = Time.time;
            player.Click.GoUse(target);
            Collapse();
        }

        internal static void DriveToTown()
        {
            if (!Active || !SidVehicle.Driving) return;
            I.rideTries = 0;
            I.Show(SidCarCall.DriveTo(SidVehicle.Driving, I.downtown, true, destinationName: Avenue) ? Step.Ride : Step.Retry);
        }

        /// <summary>The car has parked on the avenue: on to the first stop on foot.  Parked at the store's own kerb, the
        /// driver steps out on the road side with the car between them and the door, so the tour starts them on the
        /// pavement, facing the door (no walking leg for those few steps, and no route to draw).</summary>
        void Arrive(string cheer = "Here we are!")
        {
            if (!hasStore) { Show(Step.ToBank, cheer); return; }
            var player = SidPlayer.I; var front = store.outside.position;
            if (!Near(player.transform.position, front, 16)) { Show(Step.ToStore, cheer); return; }
            var facing = storeDoor.transform.position - front; facing.y = 0;
            player.Click.Stop();
            SidGame.I.PlaceAt(new SidSpawn { pos = front + Vector3.up * .05f,
                yaw = facing.sqrMagnitude > .01f ? Mathf.Atan2(facing.x, facing.z) * Mathf.Rad2Deg : player.transform.eulerAngles.y });
            Show(Step.Store, cheer);
        }

        /// <summary>The guided drive stopped short (a jam the driver could not clear).  A new player should not have to
        /// sort that out: the driver sets off again from where the car stands, and if the road is still shut the car is
        /// parked by the first stop.  Only when neither works does Summer ask what to do (Step.Retry).</summary>
        void RideBlocked()
        {
            var car = SidVehicle.Driving;
            if (car && rideTries++ < 1 && SidCarCall.DriveTo(car, downtown, true, destinationName: Avenue))
            {
                lastCar = car.transform.position; stillSince = Time.time;
                return;
            }
            if (car && car.ParkForVisit(downtown)) { Arrive("The road is busy today, so we parked close by. Here we are!"); return; }
            Show(Step.Retry);
        }

        internal bool ParkNearTown()
        {
            if (Current != Step.Retry || !SidVehicle.Driving || !SidVehicle.Driving.ParkForVisit(downtown)) return false;
            Arrive();
            return true;
        }

        internal static void ReturnedHome(Transform spot)
        {
            if (!TownAllowed || spot != I.house.outside || (SidPlayer.I.transform.position - spot.position).sqrMagnitude > 4) return;
            // (home by Town view: the goodbye at the front door)
            SidAudio.Play("success", .45f, true);
            I.cheerPose = SidSummer.Pose.Clap;
            I.Show(Step.Finale, "Welcome home!");
        }

        /// <summary>Finish the tour: Summer waves goodbye where the player stands (the wharf, or their own front door).</summary>
        void Finish()
        {
            Leave();
            SidSummer.Confetti(new Vector2(0, -120), 34);
            SidAudio.Play("success", .5f, true);
            SidHUD.I?.Toast("That’s the tour! Explore Sidney Harbour at your own pace.", SidUI.Sea, 5);
        }

        static bool Near(Vector3 from, Vector3 to, float within)
        {
            var d = to - from; d.y = 0;
            return d.sqrMagnitude < within * within;
        }

        // ---------------------------------------------------------------- watching the player
        void Update()
        {
            if (!Active) return;
            var game = SidGame.I; var player = SidPlayer.I;
            if (!game || !game.Started || !house.root || !player) { Abandon(); return; }
            bool play = game.Mode == SidGame.GameMode.Play;
            if (Current == Step.Car && SidVehicle.Driving) { going = false; Show(Step.Choose); }
            if (Current == Step.Decorate && SidDecor.Active)
            {
                opened = true;
                if (!SidDecor.Held && house.ctx.items.Count > itemsBefore) placed = true;
            }
            if (Current == Step.Chores && SidChoreBoard.IsOpen) opened = true;
            if (Current == Step.Teller && (SidAtm.IsOpen || SidWindows.HasOpen)) opened = true;
            if (InStore && SidDeptShop.IsOpen) opened = true;
            if (Current == Step.Fish) { FishTick(); return; }
            if (TownAllowed && Current != Step.Finale && SidTownOverview.Active && !SidTownOverview.Busy)
            {
                if (Current == Step.TownLook && !turned && SidTownOverview.Turns != turnsFrom)
                {
                    turned = true; Celebrate();
                    Show(Step.HomePin, "That’s it! The whole town turns with you.");
                }
                else
                {
                    var next = SidTownOverview.Card?.kind == SidTownOverview.PickKind.YourHome ? Step.Teleport : turned ? Step.HomePin : Step.TownLook;
                    if (Current != next) Show(next);
                }
            }
            if (!play || SidTownOverview.Busy) return;
            var at = player.transform.position;
            var before = Current;
            switch (Current)
            {
                case Step.Welcome:
                    if (Input.GetKeyDown(KeyCode.Return)) Show(Step.Home);
                    break;
                case Step.Home:
                    if (SidHousing.I.InsideHouse) Show(Step.Sit, "Come on in!");
                    break;
                case Step.Sit:
                    // sitting down (each time) stays on this stop: sit again, or carry on when ready
                    if (player.IsSeated && !seatedSeen)
                    {
                        seatedSeen = true; Celebrate();
                        bool first = !satOnce; satOnce = true;
                        Show(Step.Sit, first ? "There you go!" : "Back in your seat!");
                    }
                    else if (!player.IsSeated) seatedSeen = false;
                    if (sitAgainAt > 0 && Time.unscaledTime >= sitAgainAt) { sitAgainAt = 0; if (!player.IsSeated) Select(); }
                    if (Current == Step.Sit && !satOnce && (!seat || !seat.isActiveAndEnabled)) Show(Step.Decorate);
                    break;
                case Step.Decorate:
                    if (opened && !SidDecor.Active)
                    {
                        if (placed) Celebrate();
                        decoratedOnce = true;
                        Show(Step.Decorate, placed ? "That looks good there!" : null);
                    }
                    break;
                case Step.Chores:
                    if (opened && !SidChoreBoard.IsOpen) { boardOnce = true; Show(Step.Chores, "Now you know where your chores live!"); }
                    break;
                case Step.LeaveHome:
                    if (!player.InInterior) Show(Step.Car);
                    break;
                case Step.Choose:
                case Step.Retry:
                    if (!SidVehicle.Driving) Show(Step.Car);
                    break;
                case Step.Ride:
                    var vehicle = SidVehicle.Driving;
                    if (!vehicle)
                    {
                        if (SidCarCall.Outcome == "arrived") { Celebrate(); Arrive(); }
                        else Show(Step.Car);
                        break;
                    }
                    if (!SidCarCall.DrivingRoute(vehicle)) { RideBlocked(); break; }
                    if ((lastCar - vehicle.transform.position).sqrMagnitude > 2.25f)
                    {
                        lastCar = vehicle.transform.position;
                        stillSince = Time.time;
                    }
                    if (Time.time - stillSince > 45)
                    {
                        SidCarCall.Cancel();
                        RideBlocked();
                    }
                    break;
                case Step.ToStore:
                    // (a word of praise is being said: let it finish before the next thing to do, even parked at the door)
                    if (!cheering && Near(at, store.outside.position, 9.5f)) Show(Step.Store);
                    break;
                case Step.Store:
                    if (SidRoom.Current == store.room) Show(Step.StoreInside, "In we go!");
                    break;
                case Step.StoreInside:
                    if (opened && !SidDeptShop.IsOpen) { Celebrate(); Show(Step.StoreMore, "Lovely find!"); }
                    break;
                case Step.StoreMore:
                    if (opened && !SidDeptShop.IsOpen)
                    {
                        if (browsed++ == 0) { Celebrate(); Show(Step.StoreMore, "You’re a natural shopper!"); }
                        else Show(Step.StoreMore);
                    }
                    else if (!player.InInterior && !SidRoom.Current) Show(Step.ToBank);
                    break;
                case Step.LeaveStore:
                    if (!player.InInterior && !SidRoom.Current) Show(Step.ToBank);
                    break;
                case Step.ToBank:
                    if (!cheering && Near(at, SidBank.I.store.DoorPosition, 7.5f)) Show(Step.Bank);
                    break;
                case Step.Bank:
                    if (SidBank.I.PlayerInside) Show(Step.Teller, "Welcome to the bank!");
                    break;
                case Step.Teller:
                    if (opened && !SidAtm.IsOpen && !SidWindows.HasOpen && !SidBankAccount.TodaysBonus.ready)
                    {
                        if (bonusWaiting) Celebrate();
                        Show(Step.LeaveBank, bonusWaiting ? "Coins in your pocket! Come back every day for more." : null);
                    }
                    break;
                case Step.LeaveBank:
                    if (!player.InInterior && !SidRoom.Current) Show(hasWharf ? Step.ToWharf : Step.Town);
                    break;
                case Step.ToWharf:
                    if (Near(at, wharfMark, 9)) { Celebrate(); Show(Step.View, "We made it!"); }
                    break;
                case Step.View:
                case Step.Fished:
                case Step.Finale:
                    if (!SidSave.Settings.reduceMotion) Frame();
                    break;
                case Step.TownLook:
                case Step.HomePin:
                case Step.Teleport:
                    // (Back to me: the view was closed without going home.  The goodbye, where the player stands)
                    Show(Step.Finale);
                    break;
            }
            if (Current != before) return;
            // A long walk to the marker gives up when a car or a crowd holds it too long: set off again, as the player
            // asked.  Their own click or keys take the walk back from the tour.
            if (markerWalk && walkTo.HasValue)
            {
                if (Input.GetMouseButtonDown(0)) markerWalk = false;
                else if (player.Click.Active) { walkIdle = 0; walkFrom = at; }
                else if ((at - walkFrom).sqrMagnitude > .04f) markerWalk = false;
                else if ((walkIdle += Time.deltaTime) > 1.2f)
                {
                    walkIdle = 0;
                    if (walkTries++ < 4 && !Near(at, walkTo.Value, 3)) player.Click.GoTo(walkTo.Value, false, true, pavement: true);
                    else markerWalk = false;
                }
            }
            // The walk can end early when something blocks the way. Finish the errand so nobody is left outside a door.
            if (going && Time.time - goingAt > .6f && (!player.Click.Active || Time.time - goingAt > 12))
            {
                going = false;
                if (target && Current == Step.Car)
                {
                    // The server still validates the seat.
                    var car = SidVehicle.Player;
                    if ((at - car.transform.position).sqrMagnitude > 49)
                        game.PlaceAt(new SidSpawn { pos = car.BoardingSpot, yaw = car.transform.eulerAngles.y });
                    game.Interact(car.door);
                }
                else if (target && !opened && !player.IsSeated)
                {
                    player.Click.Stop();
                    game.Interact(target);
                }
            }
            if (framing && !going && !Seaview && SidCamera.I.mode == SidCamera.CamMode.Follow) Frame();
        }

        /// <summary>What the task card says right now (some stops have a few small steps).</summary>
        string TaskNow()
        {
            switch (Current)
            {
                case Step.Chores:
                    return SidChoreBoard.IsOpen ? "" : task;          // (the board is a screen of its own, with its own way out)
                case Step.Decorate:
                    if (!SidDecor.Active) return task;
                    if (SidDecor.Held) return "Move it to an open spot, then click to set it down  ·  R turns it";
                    if (placed) return "That looks good there! Click Done when you’re happy";
                    if (gift && SidSave.State.Count(GiftItem) > 0)
                        return SidDecor.Ui != null && SidDecor.Ui.Group == "plants" ? "Pick your " + SidCatalog.Name(GiftItem) : "Open the Plants tab";
                    return "Pick a piece from the tray, or click one in the room";
                case Step.Choose:
                    return SidWindows.HasOpen ? "Choose a destination, then " + Avenue : task;
                case Step.StoreInside:
                case Step.StoreMore:
                    if (!SidDeptShop.IsOpen) return task;
                    if (SidDeptShop.Current.CardCount == 0) return "Nothing on these shelves yet. Click Close to carry on";
                    return picked ? "Nice pick! Click Close when you’re ready" : "Click any item to see it up close";
                case Step.Fish:
                    if (!SidFishing.Current) return task;
                    var cue = FishCue();
                    return cue.lamp < 4 && cue.missed == null ? "Step " + (cue.lamp + 1) + ": " + char.ToLowerInvariant(cue.line[0]) + cue.line.Substring(1) : cue.line;
                case Step.Teller:
                    if (SidAtm.IsOpen) return SidBankAccount.TodaysBonus.ready ? "Choose Collect" : "Choose Done";
                    if (SidWindows.HasOpen) return SidBankAccount.TodaysBonus.ready ? "Choose Daily bank bonus" : "Close the window when you’re ready";
                    return task;
            }
            return task;
        }

        /// <summary>The fishing coach's cue: the lamp that is lit (0 cast, 1 wait, 2 hook, 3 reel, 4 all four: landed), the
        /// signal's word and colour, and the one instruction.  A try that just ended without a fish says why for a moment.</summary>
        (int lamp, string signal, Color colour, string line, string missed) FishCue()
        {
            var fishing = SidFishing.Current;
            if (caught != null) return (4, "Caught!", SidDesign.Success, "You caught a " + SidCatalog.Name(caught) + "!", null);
            if (!fishing) return (0, "Ready", SidDesign.Tertiary, task, null);
            if (fishing.Stage == 0 && fishing.Miss != null && Time.unscaledTime - fishing.MissAt < 2.6f)
                return (0, "Oops!", SidUI.Coral, fishing.Miss + " Let’s cast again.", fishing.Miss);
            switch (fishing.Stage)
            {
                case 0: return (0, "Hold", SidDesign.Tertiary, "Hold the mouse button to fill the bar, then let go to cast.", null);
                case 1: return (1, "Wait", SidDesign.Error, "A fish is swimming up to your bait. Wait for the bobber to go under!", null);
                case 2: return (2, "Click!", SidDesign.Success, "A bite! Click now!", null);
                default: return (3, "Reel", SidDesign.Primary, "Hold the mouse button to reel it in. Letting go only pauses!", null);
            }
        }

        /// <summary>A button on one of the game's windows, found by the words on it (looked up now and then, not every frame).</summary>
        RectTransform Labelled(params string[] starts)
        {
            if (labelled && labelled.isActiveAndEnabled && labelledFor == starts) return (RectTransform)labelled.transform;
            if (labelledFor == starts && Time.frameCount % 8 != 0) return null;
            labelledFor = starts;
            labelled = SidUI.RootRT.GetComponentsInChildren<Button>().FirstOrDefault(b => b.GetComponentInChildren<Text>() is Text t && starts.Any(t.text.StartsWith));
            return labelled ? (RectTransform)labelled.transform : null;
        }
        static readonly string[] DriveChoices = { "Choose a destination", Avenue }, BonusChoice = { "Daily bank bonus" }, TeleportChoice = { SidTownOverview.TeleportHome };

        /// <summary>The button on the game's own screens that the arrow points at (pointFromSide: from its right, not from above).</summary>
        RectTransform Highlight()
        {
            pointFromSide = false;
            switch (Current)
            {
                case Step.Choose:
                    if (!SidWindows.HasOpen) return null;
                    pointFromSide = true;
                    return Labelled(DriveChoices);
                case Step.Decorate:
                    if (!SidDecor.Active)
                    {
                        if (SidLocationHud.I) foreach (var entry in SidLocationHud.I.Actions) if (entry.action.id == SidHomeRooms.Decor) return (RectTransform)entry.button.transform;
                        return null;
                    }
                    var tray = SidDecor.Ui;
                    if (tray == null || SidDecor.Held) return null;
                    if (placed) return tray.DoneButton;
                    if (gift && SidSave.State.Count(GiftItem) > 0) return tray.Group == "plants" ? tray.TileOf(GiftItem) : tray.TabOf("plants");
                    return null;
                case Step.LeaveHome:
                    return SidLocationHud.I && SidLocationHud.I.ExitButton ? (RectTransform)SidLocationHud.I.ExitButton.transform : null;
                case Step.StoreInside:
                case Step.StoreMore:
                    // (once something has been looked at, or on empty shelves: the way back to the sales floor)
                    var shop = SidDeptShop.Current;
                    if (!SidDeptShop.IsOpen || !(picked || shop.CardCount == 0) || !shop.CloseButton) return null;
                    pointFromSide = true;          // (from its right: above it is the Buy button)
                    return (RectTransform)shop.CloseButton.transform;
                case Step.Fish:
                    var fishing = SidFishing.Current;
                    return !fishing || caught != null ? null : fishing.Stage == 0 ? fishing.PowerBar : fishing.Stage == 3 ? fishing.ReelMeter : null;
                case Step.Town: return (RectTransform)SidHUD.I.viewButton.transform;
                case Step.TownLook: return SidHUD.I.TurnRightButton ? (RectTransform)SidHUD.I.TurnRightButton.transform : null;
                case Step.Teleport:
                    pointFromSide = true;
                    return Labelled(TeleportChoice);
                case Step.Teller:
                    if (SidAtm.IsOpen)
                    {
                        var press = SidBankAccount.TodaysBonus.ready ? SidAtm.Current.CollectButton : SidAtm.Current.DoneButton;
                        return press ? (RectTransform)press.transform : null;
                    }
                    if (!SidWindows.HasOpen || !SidBankAccount.TodaysBonus.ready) return null;
                    pointFromSide = true;
                    return Labelled(BonusChoice);
            }
            return null;
        }

        /// <summary>Where the marker floats in the world (null: no place to mark).</summary>
        Vector3? MarkerPlace()
        {
            if (walkTo.HasValue) return (Current == Step.ToWharf ? wharfMark : walkTo.Value) + Vector3.up * 2.4f;
            if (Current == Step.HomePin) return house.door.transform.position + Vector3.up * 3;
            if (Current == Step.Car) return SidVehicle.Player.transform.position + Vector3.up * 1.6f;
            if (target) return target.transform.position + Vector3.up * .8f;
            return null;
        }

        public static void Leave()
        {
            if (!Active) return;
            SidSave.State?.SetFlag(DoneFlag);
            Abandon();
            SidGame.I.SaveNow(false);
        }

        public static void Abandon()
        {
            pending = false;
            if (!I) return;
            I.StopAllCoroutines(); I.waiting = false;
            // (leaving in the middle of the catch: put the rod away, which gives the controls back)
            if (I.panel && I.Current == Step.Fish && SidFishing.Current) SidFishing.Current.Quit();
            I.ReleaseShot(); I.EndRoute();
            SidTourArrows.Hide();
            I.going = false; I.walkTo = null; I.target = null;
            if (I.panel) Destroy(I.panel.gameObject);
            I.panel = null; I.toastDown = 0;
            SidHUD.I?.SetToastOffset(0);
        }

        /// <summary>Checks: jump to a stop.</summary>
        internal void TestShow(Step step) => Show(step);

        public static void NotHere() => SidHUD.I?.Toast("That opens after the tour. Finish it, or choose Skip at the top left.", SidUI.Sea, 2.5f);

        /// <summary>Skip on the progress card, once its question has been answered: the tour ends where the player is, or,
        /// on the character screen, the town opens without it.</summary>
        internal static void SkipFromBar()
        {
            if (Active)
            {
                Leave();
                SidHUD.I?.Toast("Tour skipped. Play Tutorial on the title screen shows you around any time.", SidUI.Sea, 4);
                return;
            }
            skippedEarly = true; pending = false; FromTitle = false;
            SidSave.State?.SetFlag(DoneFlag);
        }

        /// <summary>The pause menu's Unstuck me: back to where this stop began.</summary>
        public static void Unstuck()
        {
            if (!Active) return;
            var t = I; var game = SidGame.I;
            static SidSpawn Spot(Vector3 p) => new SidSpawn { pos = p + Vector3.up * .05f, yaw = SidPlayer.I.transform.eulerAngles.y };
            t.going = false;
            if (SidPlayer.I.IsSeated) SidPlayer.I.Stand();
            switch (t.Current)
            {
                case Step.Ride: case Step.Retry: DriveToTown(); return;
                case Step.Welcome: case Step.Home: game.PlaceAt(t.house.ctx.outside); break;
                case Step.Car: SidVehicle.Player.ParkAtHome(true); game.PlaceAt(t.house.ctx.outside); break;
                case Step.Choose: break;
                case Step.Sit: case Step.Decorate: case Step.Chores: case Step.LeaveHome: game.PlaceAt(t.house.ctx.entrance); break;
                case Step.Store: case Step.StoreInside: case Step.StoreMore: case Step.LeaveStore:
                    if (SidDeptShop.IsOpen) SidDeptShop.CloseCurrent();
                    game.PlaceAt(Spot(t.store.outside.position)); t.Show(Step.Store); return;
                case Step.ToStore: game.PlaceAt(Spot(t.store.outside.position)); break;
                case Step.ToBank: game.PlaceAt(Spot(t.downtown)); break;
                case Step.Bank: case Step.Teller: case Step.LeaveBank:
                    game.PlaceAt(Spot(SidBank.I.store.DoorPosition)); t.Show(Step.Bank); return;
                case Step.ToWharf: game.PlaceAt(Spot(SidBank.I.store.DoorPosition)); break;
                case Step.Fish: case Step.Fished:
                    if (SidFishing.Current) SidFishing.Current.Quit();
                    game.PlaceAt(Spot(t.wharf)); t.Show(Step.View); return;
                case Step.View: game.PlaceAt(Spot(t.wharf)); break;
                case Step.Finale: break;          // (the goodbye is said where the player stands)
                default:
                    if (SidTownOverview.Active) SidTownOverview.Exit();
                    game.PlaceAt(Spot(t.hasWharf ? t.wharf : SidBank.I.store.DoorPosition)); t.Show(Step.Town); return;
            }
            t.Show(t.Current);
        }
    }
}
