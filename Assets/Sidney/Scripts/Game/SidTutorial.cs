using System;
using System.Collections;
using System.Linq;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.UI;

namespace SidneyHarbor.Game
{
    /// <summary>Summer's tour (Docs/SH-050.md): the Sidney BC News reporter walks a new player through their home, a
    /// drive to Beacon Avenue, the Fresh Market, the bank's daily reward, Beacon Wharf and, last, the Harbour Noticeboard
    /// (where she shows how to find friends before she says goodbye).
    /// The guide watches the ordinary game screens and moves on when the player does the thing: only a stop to look at
    /// something (the chore board, the market, the view, the goodbye) has a button.  This file is the route and its
    /// rules; SidTutorialStage.cs draws Summer, her words, the task card and the marker.</summary>
    [DefaultExecutionOrder(300)]
    public sealed partial class SidTutorial : MonoBehaviour
    {
        internal enum Step
        {
            Welcome, Home, Sit, Chores, Decorate, LeaveHome,
            Car, Choose, Ride, Retry,
            ToMarket, Market, MarketInside, LeaveMarket,
            ToBank, Bank, Teller, LeaveBank,
            ToWharf, View, Fish, Fished, Return, Friends, Finale,
            Town, HomePin, Teleport
        }
        internal Step Current { get; private set; }
        public static SidTutorial I { get; private set; }
        public static bool Active => I && I.panel;
        public static bool Busy => pending || Active || (I && I.waiting);
        public const string DoneFlag = "tutorial_done";
        /// <summary>Summer's housewarming gift (once a save): the piece the decorating step places for free.</summary>
        internal const string GiftFlag = "tutorial_gift", GiftItem = "furn_plant_small";
        internal const string MeetingPoint = "Harbour Noticeboard", Avenue = "Beacon Avenue", Wharf = "Beacon Wharf", MarketId = "market";
        internal static bool TownAllowed => Active && I.Current >= Step.Town;
        /// <summary>The phone stays shut on the tour, but for the stop where Summer shows how to find friends.</summary>
        internal static bool PhoneAllowed => Active && I.Current == Step.Friends;
        /// <summary>Summer stands where the minimap is.  It comes back, with the way drawn on it, while the player walks a leg.</summary>
        internal static bool HidesMinimap => Active && !(I.walkTo.HasValue && !I.expanded);
        static bool pending;
        bool waiting, opened, placed, framing, going, routeMine, gift, bonusWaiting, markerWalk;
        float walkIdle; int walkTries; Vector3 walkFrom;
        // a first catch at the wharf: the fish landed (and when), how often the walk to the water's edge was tried
        string caught; float caughtAt; int edgeTries;
        float goingAt, stillSince, nudgedAt = -9, lookedAt, viewSide;
        int itemsBefore, remarks;
        Vector3 lastCar, meet, meetMark, wharf, wharfMark, seaward, indoorFrom;
        Vector3? walkTo; string walkLabel, task = "";
        SidInteractable target, bankDoor, marketDoor, seat, board, counter;
        SidStore market;
        SidHousing.House house;
        bool hasMarket, hasWharf;
        Button labelled; string[] labelledFor;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { I = null; pending = false; FromTitle = false; }

        /// <summary>This arrival in town came from Play tutorial on the title screen: the whole tour again, from the
        /// character screen, whoever the player is (a new one, or one who has had their look and their home for months).</summary>
        internal static bool FromTitle { get; private set; }

        public static void StartFromTitle()
        {
            if (!SidGame.I || SidGame.I.Starting || !SidAccount.CanPlay) return;
            pending = true;
            if (SidAccount.Automated)
            {
                if (SidSave.HasSave) SidGame.I.Continue();
                else SidGame.I.NewGame(SidSave.Settings.playerName, new SidLook());
            }
            else SidOnline.PlayPrivate();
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
            if (!game || !game.Started) yield break;
            house = SidHousing.I ? SidHousing.I.Mine : null;
            bankDoor = SidTownOverview.DoorInto(SidStore.Get(SidBank.StoreId));
            if (house?.ctx == null || !house.door || !SidVehicle.Player || !bankDoor || !SidBank.I)
            {
                SidHUD.I?.Toast("The tour needs a home, a car and an open bank. Try Play tutorial from the title.", SidUI.Sea, 5);
                yield break;
            }
            FindPlaces();
            Build();
            Restart();
        }

        /// <summary>The stops in town: the Fresh Market, the end of the wharf and the noticeboard by the roundabout (the last
        /// stop; the car parks beside it).</summary>
        void FindPlaces()
        {
            SidCozyData.Load(); SidNavMesh.Ensure();
            var world = SidWorld.I; var round = SidCozyData.Roundabout;
            Vector3 Ground(Vector3 p) => NavMesh.SamplePosition(p, out var hit, 8, NavMesh.AllAreas) ? hit.position : p;
            var notice = world ? world.Poi("board", "board") : null;
            meetMark = notice != null ? notice.V3("pos") : round + new Vector3(20, .15f, -5.5f);
            meet = Ground(meetMark);
            market = SidStore.Get(MarketId);
            marketDoor = SidTownOverview.DoorInto(market);
            hasMarket = market && market.outside && market.room && marketDoor;
            var pier = world ? world.Poi("fishing", "wharf_fishing") : null;
            hasWharf = pier != null;
            wharfMark = hasWharf ? pier.V3("pos") : meetMark;
            wharf = Ground(wharfMark);
            seaward = Vector3.ProjectOnPlane(wharfMark - round, Vector3.up).normalized;
            if (seaward.sqrMagnitude < .1f) seaward = Vector3.right;
        }

        internal static void Restart()
        {
            if (!Active) return;
            I.going = false;
            SidCarCall.Cancel();
            if (SidVehicle.Driving) SidVehicle.Driving.Exit();
            SidGame.I.PlaceAt(I.house.ctx.outside);
            SidVehicle.Player.ParkAtHome(true);
            // She has already said hello on the screens before the town: straight to the front door.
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
            opened = placed = going = markerWalk = false;
            target = null; walkTo = null; walkLabel = null; labelled = null; remarks = 0;
            string chapter = "Your new home", line = "", label = "";
            task = "";
            var pose = SidSummer.Pose.Present;
            bool sticky = false;
            offers.Clear();
            var s = SidSave.State; var player = SidPlayer.I;
            switch (next)
            {
                case Step.Welcome:
                    chapter = "Welcome"; pose = SidSummer.Pose.Wave; sticky = true;
                    line = "Welcome to Sidney Harbour! I’m Summer, and I’ll be your tour guide today. Shall we start with your new home?";
                    Offer("Show me my home", () => Show(Step.Home));
                    break;
                case Step.Home:
                    target = house.door; label = "Front door";
                    line = "Here’s your place on " + house.plot.street + "! See the front door? Click it to walk up the path and step inside.";
                    task = "Click your front door to go inside";
                    break;
                case Step.Sit:
                    seat = FindSeat();
                    if (!seat) { Show(Step.Chores, cheer); return; }
                    target = seat; label = "Sit here"; pose = SidSummer.Pose.Point;
                    line = "This is your sitting area. Click the highlighted " + SeatName(seat) + " to sit down. Point at other things around the house to see what they do.";
                    task = "Click the highlighted " + SeatName(seat) + " to sit down";
                    break;
                case Step.Chores:
                    board = FindBoard();
                    target = board; label = board ? "Chore board" : "";
                    pose = SidSummer.Pose.Notepad; sticky = true;
                    line = (player.IsSeated ? "Comfy? One quick thing: " : "One quick thing: ") +
                        (board ? "that cork board on the wall is your chore board." : "your home has a chore board on the wall.") +
                        " A few small jobs show up on it each day, so check it whenever you like.";
                    task = "That’s your chore board";
                    Offer("Got it", () => Show(Step.Decorate));
                    break;
                case Step.Decorate:
                    if (!s.Flag(GiftFlag) && SidCatalog.Get(GiftItem) != null)
                    {
                        s.SetFlag(GiftFlag);
                        if (s.Count(GiftItem) < 1) s.Add(GiftItem, 1);
                    }
                    gift = s.Count(GiftItem) > 0;
                    itemsBefore = house.ctx.items.Count;
                    line = gift ? "Let’s put something of yours in the room. I’ve tucked a housewarming gift in your bag: a little fern! Click Decorate to find it."
                        : "Let’s put something of yours in the room. Click Decorate, pick a piece from the tray and set it down where you like.";
                    task = "Click Decorate";
                    break;
                case Step.LeaveHome:
                    pose = SidSummer.Pose.Point;
                    line = "This home is all yours: Rooms shows the rest of the house, and Avatar changes your look. Ready to see the town? Click Exit house.";
                    task = "Click Exit house when you’re ready";
                    break;
                case Step.Car:
                    chapter = "Off to " + Avenue; target = SidVehicle.Player.door; label = "My car";
                    line = "All the shops are on " + Avenue + ", a short drive from here. There’s your car! Click it to hop in.";
                    task = "Click your car to get in";
                    break;
                case Step.Choose:
                    chapter = "Off to " + Avenue; label = "Destinations"; pose = SidSummer.Pose.Notepad;
                    line = "Click Destinations to open the menu again, then choose " + Avenue + ".";
                    task = "Click Destinations";
                    break;
                case Step.Ride:
                    chapter = "Off to " + Avenue; pose = SidSummer.Pose.Mic; sticky = true;
                    lastCar = SidVehicle.Player.transform.position; stillSince = Time.time;
                    line = "Sit back and enjoy the ride! Your car follows the traffic lights and parks itself. Try Cinematic for a different view.";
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
                case Step.ToMarket:
                    chapter = Avenue; pose = SidSummer.Pose.Mic; Walk(market.outside.position, market.label);
                    line = "We’re downtown! This is " + Avenue + ", where you’ll find all the shops. First, let’s head to the " + market.label + ". Click the marker and you’ll walk right to it.";
                    task = "Follow the marker to the " + market.label;
                    break;
                case Step.Market:
                    chapter = market.label; target = marketDoor; label = market.label;
                    line = "Here’s the market. Let’s step inside! Click the door.";
                    task = "Click the door to step inside";
                    break;
                case Step.MarketInside:
                    chapter = market.label; pose = SidSummer.Pose.Notepad; sticky = true;
                    counter = FindCounter();
                    target = counter; label = counter ? "Browse" : "";
                    line = "Welcome to the " + market.label + "! This is where you’ll find groceries for your kitchen and seeds for a garden. " +
                        (counter ? "Click the counter to see what’s fresh today. There’s no need to buy anything." : "Have a look around. There’s no need to buy anything.");
                    task = "Have a look around the market";
                    Offer("Continue", () => Show(Step.LeaveMarket));
                    break;
                case Step.LeaveMarket:
                    chapter = market.label; target = ExitOf(market.room); label = "Exit"; pose = SidSummer.Pose.Point;
                    line = "Ready for another stop? Click the door to head back out.";
                    task = "Click the door to head back out";
                    break;
                case Step.ToBank:
                    chapter = Avenue; pose = SidSummer.Pose.Point; Walk(SidBank.I.store.DoorPosition, SidBank.VenueName);
                    line = hasMarket ? "Next up: the " + SidBank.VenueName + ", just along the avenue. There’s a little something waiting for you there. Follow the marker!"
                        : "We’re downtown! This is " + Avenue + ", where you’ll find all the shops. First, the " + SidBank.VenueName + ": there’s a little something waiting for you there. Click the marker and you’ll walk right to it.";
                    task = "Follow the marker to the bank";
                    break;
                case Step.Bank:
                    chapter = SidBank.VenueName; target = bankDoor; label = "Bank";
                    line = "Here’s the " + SidBank.VenueName + ". Come on in! Click the door.";
                    task = "Click the door to step inside";
                    break;
                case Step.Teller:
                    chapter = SidBank.VenueName; pose = SidSummer.Pose.Notepad;
                    target = BankPoint("teller", SidBankZone.Kind.Teller) ?? BankPoint("atm", SidBankZone.Kind.Atm); label = "Teller";
                    bonusWaiting = SidBankAccount.TodaysBonus.ready;
                    line = bonusWaiting ? "Welcome to the " + SidBank.VenueName + "! You’ll find your daily reward with the teller. Click the highlighted teller, then choose Daily bank bonus."
                        : "Welcome to the " + SidBank.VenueName + "! You’ve already had today’s reward, so come back tomorrow for more. Click the teller to say hello, then close the window.";
                    task = bonusWaiting ? "Click the teller to collect your daily reward" : "Click the teller to say hello";
                    break;
                case Step.LeaveBank:
                    chapter = SidBank.VenueName; target = BankPoint(null, SidBankZone.Kind.Entrance) ?? ExitOf(SidBank.I.store.room); label = "Exit"; pose = SidSummer.Pose.Point;
                    line = hasWharf ? "Ready for another stop? Let’s go to the waterfront. Click the door to head out." : "One last stop. Click the door to head out.";
                    task = "Click the door to head out";
                    break;
                case Step.ToWharf:
                    chapter = "The waterfront"; pose = SidSummer.Pose.Point; Walk(wharf, Wharf);
                    line = "Follow the marker to " + Wharf + ", at the far end of the avenue. I’ll point out a few sights on the way!";
                    task = "Follow the marker to " + Wharf;
                    break;
                case Step.View:
                    chapter = "The waterfront"; pose = SidSummer.Pose.Mic; sticky = true;
                    if (player) player.Click.Stop();
                    line = "This is " + Wharf + ". Look out over the water and take a moment to enjoy the view. You can fish right off the pier, too. Want to try? I’ll lend you my rod!";
                    task = "Enjoy the view";
                    Offer("Try fishing", () => Show(Step.Fish));
                    Offer("Back to " + Avenue, () => Show(Step.Return), false);
                    break;
                case Step.Fish:
                    // the fishing game itself, with one short instruction at a time on the task card (TaskNow)
                    chapter = "The waterfront"; pose = SidSummer.Pose.Point;
                    caught = null; caughtAt = 0; edgeTries = 0;
                    line = "Here’s my rod! Step up to the water’s edge and I’ll talk you through it.";
                    task = "Step up to the water’s edge";
                    break;
                case Step.Fished:
                    chapter = "The waterfront"; pose = caught != null ? SidSummer.Pose.Clap : SidSummer.Pose.Present; sticky = true;
                    line = (caught != null ? "You caught a " + SidCatalog.Name(caught) + "! It’s in your bag. " : "No catch this time? The fish will still be here. ") +
                        "To fish on your own, press I outdoors, pick Fishing rod, then press E by the water.";
                    task = "Fish again, or continue the tour";
                    Offer("Continue the tour", () => Show(Step.Return));
                    Offer("Fish again", () => Show(Step.Fish), false);
                    break;
                case Step.Return:
                    chapter = Avenue; pose = SidSummer.Pose.Point; Walk(meet, MeetingPoint);
                    line = "One last stop: the " + MeetingPoint + " by the roundabout, where neighbours meet up. Follow the marker!";
                    task = "Follow the marker to the " + MeetingPoint;
                    break;
                case Step.Friends:
                    chapter = "Friends"; pose = SidSummer.Pose.Present; sticky = true;
                    line = "Before we wrap up: Sidney Harbour is even more fun with friends! Open Add Friends to find yours by their username, then gather right here at the " + MeetingPoint + ". It’s on your phone whenever you need it.";
                    task = "Choose Find friends or Maybe later";
                    Offer("Find friends", () => SidPhone.Open("add-friends"));
                    Offer("Maybe later", () => Show(Step.Finale), false);
                    break;
                case Step.Finale:
                    chapter = "That’s the tour!"; pose = SidSummer.Pose.Wave; sticky = true;
                    line = "That’s the end of our tour. Stay and explore the shops, or head home if you’re ready to settle in. Your phone’s map shows the way to everything. I’ll see you around town!";
                    Offer("Finish tour", Finish);
                    Offer("Take me home", () => Show(Step.Town), false);
                    break;
                case Step.Town:
                    chapter = "The way home"; pose = SidSummer.Pose.Point; sticky = true;
                    line = "Here’s a handy shortcut. Click Town view for a bird’s-eye look at Sidney Harbour.";
                    task = "Click Town view";
                    break;
                case Step.HomePin:
                    chapter = "The way home"; label = "My home"; sticky = true;
                    line = "Drag to look around and scroll to zoom. Click a place to see what you can do there. Try your house!";
                    break;
                case Step.Teleport:
                    chapter = "The way home"; pose = SidSummer.Pose.Wave; sticky = true;
                    line = "Choose Teleport to front door and you’re home. I’ll see you around town!";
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
                if (caught != null && Time.unscaledTime - caughtAt > 1.8f) fishing.Quit();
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

        /// <summary>A seat in the room the player came into: the armchair or the sofa before a dining chair.</summary>
        SidInteractable FindSeat()
        {
            var ctx = house.ctx; int room = ctx.layout.rooms.Count > 0 ? SidHomeRooms.Current(ctx) : -1;
            bool InRoom(SidInteractable it)
            {
                if (room < 0) return true;
                var l = ctx.ToLocal(it.transform.position);
                return ctx.layout.rooms[room].Contains(new Vector2(l.x, l.z));
            }
            return SidInteractable.All.Where(it => it && it.kind == SidKind.Seat && it.id == "home_seat" && it.isActiveAndEnabled && !it.occupied && it.Available &&
                    it.GetComponentInParent<SidFurniture>() is SidFurniture f && f.home == ctx && InRoom(it))
                .OrderBy(it => SeatName(it) == "chair" ? 1 : 0)
                .ThenBy(it => (it.transform.position - SidPlayer.I.transform.position).sqrMagnitude).FirstOrDefault();
        }

        static string SeatName(SidInteractable it)
        {
            var f = it ? it.GetComponentInParent<SidFurniture>() : null; string item = f ? f.item ?? "" : "";
            return item.Contains("sofa") || item.Contains("couch") ? "sofa" : item.Contains("armchair") ? "armchair" : item.Contains("bench") ? "bench" : "chair";
        }

        /// <summary>The chore board, when it hangs in the room on screen.</summary>
        SidInteractable FindBoard()
        {
            var ctx = house.ctx; int room = ctx.layout.rooms.Count > 0 ? SidHomeRooms.Current(ctx) : -1;
            return SidInteractable.All.FirstOrDefault(it =>
            {
                if (!it || it.kind != SidKind.Chores || !it.isActiveAndEnabled || !ctx.Contains(it.transform.position, -.6f)) return false;
                if (room < 0) return true;
                var l = ctx.ToLocal(it.transform.position);
                var r = ctx.layout.rooms[room];
                return new Rect(r.xMin - .5f, r.yMin - .5f, r.width + 1, r.height + 1).Contains(new Vector2(l.x, l.z));
            });
        }

        SidInteractable FindCounter() => SidInteractable.All.FirstOrDefault(it => it && it.kind == SidKind.Shop && it.id == MarketId &&
            it.isActiveAndEnabled && SidRoom.Of(it.transform) == market.room);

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
                case Step.Market:
                case Step.Bank:
                    if (!target) return;
                    centre = target.transform.position;
                    Vector3 outside = Current == Step.Home ? house.outside.position : Current == Step.Market ? market.outside.position : SidBank.I.store.outside.position;
                    outward = Vector3.ProjectOnPlane(outside - centre, Vector3.up).normalized;
                    if (outward.sqrMagnitude < .1f) outward = target.transform.forward;
                    centre.y = outside.y + (Current == Step.Home ? 2f : 2.6f);
                    back = Current == Step.Home ? 11 : 13; elevation = 5;
                    break;
                case Step.Teller:
                case Step.LeaveBank:
                case Step.LeaveMarket:
                    if (!target) return;
                    centre = target.transform.position;
                    var middle = Current == Step.LeaveMarket ? null : SidBank.I.Zones.FirstOrDefault(z => z.kind == SidBankZone.Kind.Waiting);
                    outward = Vector3.ProjectOnPlane((middle ? middle.transform.position : indoorFrom) - centre, Vector3.up);
                    outward = outward.sqrMagnitude < 1f ? target.transform.forward : outward.normalized;
                    centre.y = player.transform.position.y + 1.1f;
                    back = 3.4f; elevation = 1.25f; cut = true;
                    break;
                case Step.View:
                case Step.Fished:
                    // Over the player's shoulder and out across the water, drifting a little.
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
                case Step.Chores: return it == I.board;
                case Step.MarketInside: return it == I.counter;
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
            if (I.Current == Step.Home || I.Current == Step.Bank || I.Current == Step.Market) { radius = 4; hit += Vector3.up; }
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
                player.Click.GoTo(walkTo.Value, false, true);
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
            I.Show(SidCarCall.DriveTo(SidVehicle.Driving, I.meet, true, destinationName: Avenue) ? Step.Ride : Step.Retry);
        }

        /// <summary>The first stop on foot, once the car has parked by the roundabout.</summary>
        Step Downtown => hasMarket ? Step.ToMarket : Step.ToBank;

        internal bool ParkNearTown()
        {
            if (Current != Step.Retry || !SidVehicle.Driving || !SidVehicle.Driving.ParkForVisit(meet)) return false;
            Show(Downtown, "Here we are!");
            return true;
        }

        internal static void ReturnedHome(Transform spot)
        {
            if (!TownAllowed || spot != I.house.outside || (SidPlayer.I.transform.position - spot.position).sqrMagnitude > 4) return;
            Leave();
            SidHUD.I?.Toast("Welcome home! Enjoy exploring Sidney Harbour.", SidUI.Sea, 5);
            SidAudio.Play("success", .45f, true);
        }

        /// <summary>The Finish tour button: Summer waves goodbye where the player stands.</summary>
        void Finish()
        {
            Leave();
            SidSummer.Confetti(new Vector2(0, -120), 34);
            SidAudio.Play("success", .5f, true);
            SidHUD.I?.Toast("That’s the tour! Explore at your own pace. Town view takes you home whenever you like.", SidUI.Sea, 6);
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
            if (Current == Step.Teller && (SidAtm.IsOpen || SidWindows.HasOpen)) opened = true;
            if (Current == Step.MarketInside && SidWindows.HasOpen) opened = true;
            if (Current == Step.Chores && SidChoreBoard.IsOpen) opened = true;
            if (Current == Step.Friends && SidPhone.IsOpen) opened = true;
            if (Current == Step.Fish) { FishTick(); return; }
            if (TownAllowed && SidTownOverview.Active && !SidTownOverview.Busy)
            {
                var next = SidTownOverview.Card?.kind == SidTownOverview.PickKind.YourHome ? Step.Teleport : Step.HomePin;
                if (Current != next) Show(next);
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
                    if (SidHousing.I.InsideHouse) Show(Step.Sit, "Come inside. I’ll show you how things work here.");
                    break;
                case Step.Sit:
                    if (player.IsSeated) { Celebrate(); Show(Step.Chores, "There you go!"); }
                    else if (!seat || !seat.isActiveAndEnabled) Show(Step.Chores);
                    break;
                case Step.Chores:
                    if (opened && !SidChoreBoard.IsOpen) Show(Step.Decorate);
                    break;
                case Step.Decorate:
                    if (opened && !SidDecor.Active)
                    {
                        if (placed) Celebrate();
                        Show(Step.LeaveHome, placed ? "That looks good there!" : null);
                    }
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
                        if (SidCarCall.Outcome == "arrived") { Celebrate(); Show(Downtown, "Here we are!"); }
                        else Show(Step.Car);
                        break;
                    }
                    if (!SidCarCall.DrivingRoute(vehicle)) { Show(Step.Retry); break; }
                    if ((lastCar - vehicle.transform.position).sqrMagnitude > 2.25f)
                    {
                        lastCar = vehicle.transform.position;
                        stillSince = Time.time;
                    }
                    if (Time.time - stillSince > 45)
                    {
                        SidCarCall.Cancel();
                        Show(Step.Retry);
                    }
                    break;
                case Step.ToMarket:
                    if (Near(at, market.outside.position, 7.5f)) Show(Step.Market);
                    break;
                case Step.Market:
                    if (SidRoom.Current == market.room) Show(Step.MarketInside);
                    break;
                case Step.MarketInside:
                    if (opened && !SidWindows.HasOpen) Show(Step.LeaveMarket);
                    break;
                case Step.LeaveMarket:
                    if (!player.InInterior && !SidRoom.Current) Show(Step.ToBank);
                    break;
                case Step.ToBank:
                    if (Near(at, SidBank.I.store.DoorPosition, 7.5f)) Show(Step.Bank);
                    break;
                case Step.Bank:
                    if (SidBank.I.PlayerInside) Show(Step.Teller);
                    break;
                case Step.Teller:
                    if (opened && !SidAtm.IsOpen && !SidWindows.HasOpen && !SidBankAccount.TodaysBonus.ready)
                    {
                        if (bonusWaiting) Celebrate();
                        Show(Step.LeaveBank, bonusWaiting ? "Coins in your pocket! Come back every day for more." : null);
                    }
                    break;
                case Step.LeaveBank:
                    if (!player.InInterior && !SidRoom.Current) Show(hasWharf ? Step.ToWharf : Step.Return);
                    break;
                case Step.ToWharf:
                    Sights(at);
                    if (Near(at, wharfMark, 9)) { Celebrate(); Show(Step.View, "We made it!"); }
                    break;
                case Step.View:
                case Step.Fished:
                    if (!SidSave.Settings.reduceMotion) Frame();
                    break;
                case Step.Return:
                    if (Near(at, meetMark, 7.5f)) { Celebrate(); Show(Step.Friends, "Here’s the " + MeetingPoint + "!"); }
                    break;
                case Step.Friends:
                    if (opened && !SidPhone.IsOpen) Show(Step.Finale, "Now you know where to find your friends!");
                    break;
                case Step.HomePin:
                case Step.Teleport:
                    Show(Step.Town);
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
                    if (walkTries++ < 4 && !Near(at, walkTo.Value, 3)) player.Click.GoTo(walkTo.Value, false, true);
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
            if (framing && !going && Current != Step.View && Current != Step.Fished && SidCamera.I.mode == SidCamera.CamMode.Follow) Frame();
        }

        /// <summary>A word about what the walk to the wharf goes past.</summary>
        void Sights(Vector3 at)
        {
            var stitchery = SidStore.Get(SidStitchery.StoreId);
            if (remarks == 0 && stitchery && Near(at, stitchery.DoorPosition, 16))
            { remarks = 1; Remark("That’s " + stitchery.label + " across the way: fabric, quilts and everything for sewing."); }
            else if (remarks <= 1 && Near(at, meetMark, 14))
            { remarks = 2; Remark("That’s the " + MeetingPoint + " by the roundabout: we’ll stop there on the way back. The wharf is straight ahead!"); }
            else if (remarks <= 2 && SidStore.Get("fishmarket") is SidStore fish && fish && Near(at, fish.DoorPosition, 14))
            { remarks = 3; Remark("The " + fish.label + " sells the catch straight off the boats."); }
        }

        /// <summary>What the task card says right now (some stops have a few small steps).</summary>
        string TaskNow()
        {
            switch (Current)
            {
                case Step.Decorate:
                    if (!SidDecor.Active) return task;
                    if (SidDecor.Held) return "Move it to an open spot, then click to set it down  ·  R turns it";
                    if (placed) return "That looks good there! Click Done when you’re happy";
                    if (gift && SidSave.State.Count(GiftItem) > 0)
                        return SidDecor.Ui != null && SidDecor.Ui.Group == "plants" ? "Pick your " + SidCatalog.Name(GiftItem) : "Open the Plants tab";
                    return "Pick a piece from the tray, or click one in the room";
                case Step.Choose:
                    return SidWindows.HasOpen ? "Choose a destination, then " + Avenue : task;
                case Step.Fish:
                    var fishing = SidFishing.Current;
                    if (!fishing) return task;
                    if (caught != null) return "You caught a " + SidCatalog.Name(caught) + "!";
                    switch (fishing.Stage)
                    {
                        case 0: return "Step 1: hold the mouse button to fill the bar, then let go to cast";
                        case 1: return "Step 2: wait for the bobber to dip. Don’t click yet!";
                        case 2: return "Step 3: a bite! Click now!";
                        default: return "Step 4: hold to raise the green zone, let go to lower it. Keep the fish inside!";
                    }
                case Step.Teller:
                    if (SidAtm.IsOpen) return SidBankAccount.TodaysBonus.ready ? "Choose Collect" : "Choose Done";
                    if (SidWindows.HasOpen) return SidBankAccount.TodaysBonus.ready ? "Choose Daily bank bonus" : "Close the window when you’re ready";
                    return task;
            }
            return task;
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
        static readonly string[] DriveChoices = { "Choose a destination", Avenue }, BonusChoice = { "Daily bank bonus" };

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
                case Step.Fish:
                    var fishing = SidFishing.Current;
                    return !fishing || caught != null ? null : fishing.Stage == 0 ? fishing.PowerBar : fishing.Stage == 3 ? fishing.ReelMeter : null;
                case Step.Ride: return (RectTransform)SidHUD.I.cinemaButton.transform;
                case Step.Town: return (RectTransform)SidHUD.I.viewButton.transform;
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
            if (walkTo.HasValue) return (Current == Step.Return ? meetMark : Current == Step.ToWharf ? wharfMark : walkTo.Value) + Vector3.up * 2.4f;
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
            I.going = false; I.walkTo = null; I.target = null;
            if (I.panel) Destroy(I.panel.gameObject);
            I.panel = null; I.toastDown = 0;
            SidHUD.I?.SetToastOffset(0);
        }

        /// <summary>Checks: jump to a stop.</summary>
        internal void TestShow(Step step) => Show(step);

        public static void NotHere() => SidHUD.I?.Toast("That opens after the tour. Finish it, or choose Skip tour.", SidUI.Sea, 2.5f);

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
                case Step.Sit: case Step.Chores: case Step.Decorate: case Step.LeaveHome: game.PlaceAt(t.house.ctx.entrance); break;
                case Step.Market: case Step.MarketInside: case Step.LeaveMarket:
                    game.PlaceAt(Spot(t.market.outside.position)); t.Show(Step.Market); return;
                case Step.ToMarket: game.PlaceAt(Spot(t.meet)); break;
                case Step.ToBank: game.PlaceAt(Spot(t.hasMarket ? t.market.outside.position : t.meet)); break;
                case Step.Bank: case Step.Teller: case Step.LeaveBank:
                    game.PlaceAt(Spot(SidBank.I.store.DoorPosition)); t.Show(Step.Bank); return;
                case Step.ToWharf: game.PlaceAt(Spot(SidBank.I.store.DoorPosition)); break;
                case Step.Fish: case Step.Fished:
                    if (SidFishing.Current) SidFishing.Current.Quit();
                    game.PlaceAt(Spot(t.wharf)); t.Show(Step.View); return;
                case Step.View: case Step.Return: game.PlaceAt(Spot(t.wharf)); break;
                default: game.PlaceAt(Spot(t.meet)); break;
            }
            t.Show(t.Current);
        }
    }
}
