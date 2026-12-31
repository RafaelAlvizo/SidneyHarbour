using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.AI;

namespace SidneyHarbor.Game
{
    /// <summary>Play Tutorial on the title screen (Docs/SH-077.md, Docs/SH-085.md): Summer's 26-stop tutorial, played over the live town.
    /// Each slide puts the player and the camera where the slide is (the bank, the Bookstore, the Arcade, the Star Theater, the Stitchery, the café, Harbour Homes Realty, Town view, the
    /// house and its rooms, the chore board, the Map, the Quests window, the Phone, a drive) and opens the game's own screen there; nothing
    /// can be touched but Summer's three buttons: Continue (Finish Tutorial on the last slide), Previous slide and Skip
    /// Tutorial.  Skip and Finish go straight back to the title screen.  Nothing is saved: the town is only looked at.
    /// The Phone's Help plays the same slides in the town the player is in; Skip and Finish then put them back where they were.
    /// This file is the slides and the staging; SidSlideTourPanel.cs draws Summer and her pop-up.</summary>
    [DefaultExecutionOrder(10000)]
    public sealed partial class SidSlideTour : MonoBehaviour
    {
        /// <summary>Where Summer's dialogue box stands, so the place or screen she talks about stays in view: a corner of
        /// the screen, the bottom middle (the ATMs; larger for the welcome), up on the coffee bar's wall (its machine, order
        /// card and Pick-up fill the bottom of that screen), or a narrower box at the lower left, beside the Phone.</summary>
        internal enum Pop { BottomLeft, BottomRight, TopLeft, TopRight, Centre, Wall, Narrow, Welcome }

        /// <summary>The stops, in order (Slides has one for each).</summary>
        internal enum Stop { Welcome, Avatar, Town, Bank, Atms, Bookstore, Arcade, Theater, Stitchery, Coffee, Barista, Realty, FindHome, Doorstep, Living, Chores, Kitchen, Bedroom, MapButton, Map, QuestButton, Quests, PhoneButton, Phone, Drive, Goodbye }

        internal sealed class Slide
        {
            public Stop stop;
            /// <summary>What Summer says here, one dialogue at a time: each fits in three lines of the box.  A <see cref="whole"/>
            /// slide has one, as long as it needs; a line break in it starts a new paragraph.</summary>
            public string[] speech;
            /// <summary>What she says instead in a home whose kitchen has no sink yet (as many lines).</summary>
            public string[] bare;
            public SidSummer.Pose pose = SidSummer.Pose.Present;
            public Pop pop = Pop.BottomLeft;
            /// <summary>SH-085: the slide's whole message in one larger box (wider, and as tall as its words), not three
            /// lines at a time.</summary>
            public bool whole;
            /// <summary>SH-085: a Town view pin is drawn in the box, beside Summer's words about the pins.</summary>
            public bool pinSample;
            /// <summary>SH-085: the place on screen Summer points out with a gold ring and its name (screen pixels; null
            /// while it is not on screen), and that name.</summary>
            public System.Func<Rect?> mark;
            public string markName;
            /// <summary>The mark is a rounded frame round the thing (the minimap), not a ring.</summary>
            public bool markBox;
            /// <summary>The HUD's minimap stays in view, as the game draws it (the slide that shows where the Map is).</summary>
            public bool minimap;
            /// <summary>The game's own buttons Summer names on this slide: they stay in view here (and still can't be
            /// pressed), and are hidden on every other slide.  By label, or by name for the arrows (which have none).</summary>
            public string[] shows;
            /// <summary>SH-085: the HUD's own tiles (Menu, Quest, the clock, Phone) are up on this slide, and the one named
            /// here stays in view ("Phone button"); the others are put away like every other game button.</summary>
            public string tile;
            /// <summary>The blue location pins stay in view (Summer points them out).</summary>
            public bool pins;
            /// <summary>SH-085: of the blue location pins, only these stay (null: all of them), opened as they are under the
            /// pointer, so their names can be read.</summary>
            public System.Func<SidLocationOptions, bool> pinsOnly;
            /// <summary>A link among the choices a blue pin opens (by its name there): on this slide it is drawn as a
            /// marker of its own under each pin that leads to it, so it can be seen where it is found.</summary>
            public string pinLink;
            /// <summary>Town view's red "Your house" pin stays in view (the other Town view pins are put away).</summary>
            public bool home;
            /// <summary>Town view's location pins stay in view, drawn large, over the same part of town for every player.</summary>
            public bool town;
            /// <summary>The Phone's own Close button stays in view.</summary>
            public bool close;
            /// <summary>What the box must not cover (corners of boxes in the world): it picks the corner of the screen that leaves them clear.</summary>
            public System.Func<IEnumerable<Vector3[]>> keep;
        }

        /// <summary>Summer's tutorial (SH-077, SH-085).  **Bold** marks the game's own names for things.</summary>
        internal static readonly Slide[] Slides =
        {
            new Slide { stop = Stop.Welcome, pose = SidSummer.Pose.Wave, pop = Pop.Welcome, whole = true, speech = new[] {
                "Hello, neighbour! I’m Summer from Sidney BC News. Let me show you how to create your avatar, get around town, and earn coins.\n" +
                "We’ll peek inside a few of my favourite spots, look around your new home, and finish with a drive. Select **Continue** whenever you’re ready." } },
            new Slide { stop = Stop.Avatar, pose = SidSummer.Pose.Present, speech = new[] {
                "Your Sidney look starts here! Pick a starter look in **Character**, then use **Hair**, **Eyes**, and **Skin** to make it yours.",
                "**Undo changes** takes back your edits. **Done** saves your look." } },
            new Slide { stop = Stop.Town, pose = SidSummer.Pose.Point, town = true, whole = true, pinSample = true,
                mark = () => SidTownOverview.PinOnScreen(SidBank.StoreId), markName = "Bank",
                shows = new[] { "Button Turn left", "Button Turn right" }, speech = new[] {
                "Here’s Sidney from above! **Town view** is the fastest way to get around. In the game, click a pin like this one to teleport straight there.\n" +
                "To look around, hold down the left mouse button and move your mouse. Use the side arrows to turn the view, and scroll to zoom in or out. See those pins downtown? Our first stop is the **Bank**." } },
            new Slide { stop = Stop.Bank, pose = SidSummer.Pose.Present, speech = new[] {
                "**Welcome to the bank!** Each day you visit Sidney Harbour, stop by to pick up your daily reward.",
                "See the **ATMs** on the right? In the game, click one to open the daily bonus screen." } },
            new Slide { stop = Stop.Atms, pose = SidSummer.Pose.Present, pop = Pop.Centre, whole = true, speech = new[] {
                "Click **Collect** at the ATM for **" + SidEconomy.BankDaily + " coins a day** on days one through four, and **" + SidEconomy.BankRunDay + " coins** on the fifth day in a row. Miss a day and it starts over.\n" +
                "Earn more with chores or a job as a **barista**, **Library clerk**, or **Department Store cashier**. Spend your coins on things for your home." } },
            new Slide { stop = Stop.Bookstore, pose = SidSummer.Pose.Notepad, whole = true, keep = () => SidBookstore.I ? SidBookstore.I.Showpieces : Enumerable.Empty<Vector3[]>(), speech = new[] {
                "Fancy a cozy mystery? **Thea Dueck’s collection** is on the tables at the **Sidney Bookstore**. Hover over the books and click to visit her official website.\n" +
                "I always leave here with something to read!" } },
            new Slide { stop = Stop.Arcade, pose = SidSummer.Pose.Clap, speech = new[] {
                "Time to play! Sit down at any machine in the **Harbour Arcade** to start a game. Go and explore!" } },
            new Slide { stop = Stop.Theater, pose = SidSummer.Pose.Present, speech = new[] {
                "It’s movie time! At the **Star Theater** enjoy a film on the big screen. New releases are coming soon!" } },
            // (the blue markers of the hoop display and the workshop table: where her designs, her free patterns and The Victoria Sampler are)
            new Slide { stop = Stop.Stitchery, pose = SidSummer.Pose.Present, pins = true, pinLink = "The Victoria Sampler",
                pinsOnly = p => p.target && p.target.kind == SidKind.Stitchery && (p.target.id == SidStitchery.DesignsPoint || p.target.id == "craft"), speech = new[] {
                "Love needlework? At **The Stitchery**, look for the framed hoops on the wall. That’s where you’ll find **Thea Dueck’s designs** and her **free patterns**.",
                "You’ll find **The Victoria Sampler** there too, and at the workshop table, along with needlework courses." } },
            new Slide { stop = Stop.Coffee, pose = SidSummer.Pose.Thumbs, speech = new[] {
                "Something smells good! At **Morning Tide Coffee**, order a coffee or pastry at the counter, then find a seat and enjoy.",
                "If you want a job as a barista to earn coins, I’ll show you how in the next slide." } },
            new Slide { stop = Stop.Barista, pose = SidSummer.Pose.Present, pop = Pop.Wall, speech = new[] {
                "Choose **Work as a Barista** at the café counter to earn coins. Read the order, follow the **Recipes** steps, and serve it at **Pick-up**.",
                "For this coffee, you’d start with a clean mug, brew a shot, and top it up with hot water." } },
            // SH-094: the house catalogue on the left, the room's marker that opens it on the right, her box under them
            new Slide { stop = Stop.Realty, pose = SidSummer.Pose.Point, pop = Pop.BottomRight, pins = true, pinsOnly = p => p.target && IsHomes(p.target),
                mark = HomesPinOnScreen, markBox = true, speech = new[] {
                "Want to upgrade your house? At **Harbour Homes Realty**, click **Explore Homes** to see what’s for sale. To buy another house, earn more coins first!" } },
            new Slide { stop = Stop.FindHome, pose = SidSummer.Pose.Point, home = true, speech = new[] {
                "Time to see your new place! In **Town view**, look for the red house pin labelled **Your house**. Selecting it takes you straight to your front steps." } },
            new Slide { stop = Stop.Doorstep, pose = SidSummer.Pose.Clap, speech = new[] {
                "And here we are, right outside your place! When you’re playing, click the front door to go inside. I’ll show you the living room next." } },
            new Slide { stop = Stop.Living, pose = SidSummer.Pose.Present, shows = new[] { "Decorate" }, speech = new[] {
                "Make yourself at home! The items and furniture you buy at the **Department Store** are ready to place in any room when you open **Decorate**.",
                "Your **Chore board** hangs on the wall and lists your daily chores. Let’s go take a look!" } },
            new Slide { stop = Stop.Chores, pose = SidSummer.Pose.Notepad, speech = new[] {
                "**Daily chores** are quick tasks around the house, like watering plants or doing the laundry. Click a note, play it through, and earn its coins.",
                "Each chore pays once a day, and there’s a fresh list on the board every day to earn more coins." } },
            new Slide { stop = Stop.Kitchen, pose = SidSummer.Pose.Point, shows = new[] { "Rooms" }, pins = true, speech = new[] {
                "Use the **Rooms** button to go straight to any room. In the kitchen, hover over the blue markers to see what you can use, like **Wash dishes** at the sink." },
                bare = new[] { "Use the **Rooms** button to go straight to any room. To set up your kitchen, pick up a **stove**, **sink**, and **fridge** at the **Department Store**." } },
            new Slide { stop = Stop.Bedroom, pose = SidSummer.Pose.Thumbs, shows = new[] { "Avatar" }, keep = () => Bed() ? new[] { SidBookstore.Corners(Bed().transform, Bed().bounds) } : Enumerable.Empty<Vector3[]>(), speech = new[] {
                "That bed looks inviting! Click it and choose **Sleep** when you’re ready to rest. Use **Avatar** to change your outfit." } },
            // (out in the street, the minimap alone in its corner: where the Map is opened from)
            new Slide { stop = Stop.MapButton, pose = SidSummer.Pose.Thumbs, pop = Pop.BottomRight, minimap = true,
                mark = SidHUD.MinimapOnScreen, markName = "Map", markBox = true, speech = new[] {
                "Need to find your way? Look for the small **Map** in the bottom left corner of your screen. Click it, or press **M**, to open the full map." } },
            new Slide { stop = Stop.Map, pose = SidSummer.Pose.Point, speech = new[] {
                "The red pin on the **Sidney Harbour Map** shows where you are. Use **+** or **−** to zoom, or the location button to centre the map on yourself.",
                "When you’re playing, choose a map icon or a name from either list to visit places like the Library or the Department Store." } },
            new Slide { stop = Stop.QuestButton, pose = SidSummer.Pose.Point, tile = SidPhoneScreen.QuestTileName,
                mark = () => SidPhoneScreen.OnScreen(SidPhoneScreen.QuestTileName), markName = "Quest", speech = new[] {
                "Looking for something to do? Find the **Quest** button in the top left corner of your screen. Click it to see your tasks for the day." } },
            new Slide { stop = Stop.Quests, pose = SidSummer.Pose.Notepad, speech = new[] {
                "**Quests** are your to-do list! **Home Tasks** are your daily chores, and **Town Tasks** take you out to places like the bank and the arcade.",
                "Every task pays coins, and both lists are new each day. To open them, click the **Quest** button at the top left of your screen." } },
            new Slide { stop = Stop.PhoneButton, pose = SidSummer.Pose.Point, tile = SidPhoneScreen.PhoneTileName,
                mark = () => SidPhoneScreen.OnScreen(SidPhoneScreen.PhoneTileName), markName = "Phone", speech = new[] {
                "Your **Phone** is always with you! Look for the **Phone** button in the bottom right corner of your screen. Click it, or press **P**, to open it." } },
            new Slide { stop = Stop.Phone, pose = SidSummer.Pose.Present, pop = Pop.Narrow, close = true, whole = true, speech = new[] {
                "Here’s your **Phone**! **Inventory** holds your items: food, yarn, furniture, and decor.\n" +
                "**Wallet** shows your coins, **My Profile** your info, and **Friends** and **Add Friends** your neighbours.\n" +
                "**My House** switches houses and **Call My Car** brings your ride. To exit, click the **Close Phone** button." } },
            new Slide { stop = Stop.Drive, pose = SidSummer.Pose.Mic, pop = Pop.TopLeft,
                shows = new[] { "Destinations", "Cinematic", "Park", "Get out of the car" }, speech = new[] {
                "Ready for a ride? On your **Phone**, choose **Call My Car**. Hop in and open **Destinations** to pick a stop. Your car can drive there on its own.",
                "Try **Cinematic** for a different view. When you’re ready to stop, use **Park**, then **Get out of the car**." } },
            new Slide { stop = Stop.Goodbye, pose = SidSummer.Pose.Wave, speech = new[] {
                "You’ve seen just a few of the places to visit in Sidney Harbour. Have fun finding your own favourite spots. I’ll see you around town!" } },
        };
        internal static int Count => Slides.Length;

        public static SidSlideTour I { get; private set; }
        static bool pending, holding;
        /// <summary>Play Tutorial was pressed and its town is on the way.</summary>
        internal static bool Pending => pending;
        /// <summary>The slides are on screen: the game's own input is switched off (only Summer's buttons answer).</summary>
        internal static bool Locked => I && I.running;
        /// <summary>From Play Tutorial until the title screen (or, played from the Phone, the player's own game) is back: nothing is saved, Summer's tips and the welcome
        /// home choice wait, and the clock stands still.</summary>
        internal static bool Busy => pending || holding || Locked;
        /// <summary>The slide on screen (0-based), or -1.</summary>
        internal static int Index => I && I.running ? I.index : -1;
        /// <summary>Which of the slide's dialogues is on screen (0-based).</summary>
        internal static int Line => I && I.running ? I.line : -1;
        /// <summary>The slide's place and screen have been set up (the audit's pictures wait for it).</summary>
        internal static bool Staged => I && I.running && I.staged;
        /// <summary>The blue location pins are put away (they can't be clicked here), but for the slide that points them
        /// out (SidLocationPins).</summary>
        internal static bool HidesPins => I && I.running && !(I.index >= 0 && I.index < Count && Slides[I.index].pins);
        /// <summary>SH-085: this blue location pin stays on the slide on screen (all of them, unless the slide names the
        /// ones it keeps: The Stitchery's links to Thea Dueck's designs and The Victoria Sampler).</summary>
        internal static bool KeepsPin(SidLocationOptions pin) => !(I && I.running) || I.Now?.pinsOnly == null || I.Now.pinsOnly(pin);
        /// <summary>SH-085: the pins that stay are drawn open, as under the pointer, so their names can be read.</summary>
        internal static bool OpensPins => I && I.running && I.Now?.pinsOnly != null;
        /// <summary>SH-085: the HUD's tiles are up on this slide (one of them stays in view: the Phone button).</summary>
        internal static bool ShowsHud => I && I.running && !I.closing && I.staged && I.Now?.tile != null;
        /// <summary>The minimap is up on this slide whatever the player's own setting for it (it shows where the Map is).</summary>
        internal static bool ShowsMinimap => I && I.running && !I.closing && I.Now != null && I.Now.minimap;
        /// <summary>The link this slide draws as a marker under this blue pin (one of the pin's own choices), or null.</summary>
        internal static string LinkUnder(SidLocationOptions pin)
        {
            string link = I && I.running ? I.Now?.pinLink : null;
            if (link == null || pin?.choices == null) return null;
            foreach (var c in pin.choices) if (c.label == link) return link;
            return null;
        }

        bool running, closing, staged;
        // furniture put away for the ATMs' picture (it stood between the camera and the machines)
        readonly List<Renderer> tucked = new List<Renderer>();
        int index = -1, line;
        Coroutine staging;
        float stagedAt;
        string ownModel;         // the look the player came in, while the tutorial wears the default character (null: their own is kept)
        // where the slides happen
        Vector3 wharf, seaward, downtown;
        // the drive: the car's parking spot before the ride
        bool drove; Vector3 carPos; Quaternion carRot;

        /// <summary>Where the player and their car were when the Phone's Help started the tutorial (null: played from the title).</summary>
        sealed class Before { public SidSpawn at; public bool inRoom, hasCar; public Vector3 carPos; public Quaternion carRot; }
        Before before;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { I = null; pending = holding = false; SidTownOverview.HomeBoost = SidTownOverview.PinBoost = 1; }

        // ---------------------------------------------------------------- in and out
        /// <summary>Play Tutorial on the title screen: the town opens (as Single Player does) and the slides start at the first.</summary>
        public static void StartFromTitle()
        {
            var g = SidGame.I;
            if (!g || g.Starting || !SidAccount.CanPlay || SidSummer.WelcomeOpen || Busy || SidTownLoading.Visible) return;
            pending = holding = true;
            if (SidAccount.Automated)
            {
                if (SidSave.HasSave) g.Continue();
                else g.NewGame(SidSave.Settings.playerName, SidSlideTourAudit.StartLook());
            }
            else SidTownLoading.Show().Begin(SidOnline.PlayPrivate);
            g.StartCoroutine(WatchLoading());
        }

        /// <summary>Played from the Phone: why it can't start just now, in the player's words (null: it can).</summary>
        internal static string WhyNotNow()
        {
            var pl = SidPlayer.I;
            if (!pl) return "Try again in a moment.";
            if (pl.InVehicle || pl.RidingIn) return "Get out of the car first, then try again.";
            if (pl.Aboard) return "Get off the boat first, then try again.";
            if (SidJobs.Current != SidJob.None) return "Finish your shift first, then try again.";
            return null;
        }

        /// <summary>Play game tutorial in the Phone's Help: the slides from the first, in the town the player is in.  The game is
        /// saved first; Skip or Finish Tutorial puts the player back where they were (<see cref="PutBack"/>).</summary>
        public static void StartFromTown()
        {
            var g = SidGame.I;
            if (!g || !g.Started || g.Mode != SidGame.GameMode.Play || !SidHUD.I || I || Busy || SidTutorial.Busy || WhyNotNow() != null) return;
            g.SaveNow(false);
            holding = true;
            I = new GameObject("Sidney Harbour tutorial").AddComponent<SidSlideTour>();
            I.StartCoroutine(I.OpenFromTown());
        }

        IEnumerator OpenFromTown()
        {
            var g = SidGame.I; var pl = SidPlayer.I;
            pl.frozen = true; pl.HoldStill();
            yield return SidHUD.I.Fade(1, .35f);
            // (something else came up while the picture went dark: the pause menu, a lost connection)
            if (!g.Started || g.Mode != SidGame.GameMode.Play || WhyNotNow() != null)
            {
                pl.frozen = false; holding = false;
                g.StartCoroutine(SidHUD.I.Fade(0, .35f));
                I = null; Destroy(gameObject);
                yield break;
            }
            Stand();
            SidTaxi.Cancel(); SidCarCall.Cancel(); SidRoute.End();
            var car = SidVehicle.Player;
            before = new Before
            {
                at = new SidSpawn { pos = pl.transform.position, yaw = pl.transform.eulerAngles.y, room = SidRoom.Current, interior = pl.InInterior },
                inRoom = SidRoom.Current, hasCar = car && car.gameObject.activeInHierarchy,
            };
            if (before.hasCar) { before.carPos = car.transform.position; before.carRot = car.transform.rotation; }
            Open();
            yield return SidHUD.I.Fade(0, .9f);
        }

        /// <summary>The end of a tutorial played from the Phone: the player and the car where they were, and the game goes on.</summary>
        void PutBack()
        {
            var g = SidGame.I; var pl = SidPlayer.I; var car = SidVehicle.Player;
            g.StartCoroutine(SidHUD.I.Fade(1, 0));          // (dark at once, and up again on the player's own place)
            SidRoute.End();
            if (before.hasCar && car && !SidNetCars.Occupied(car)) car.SetDown(before.carPos, before.carRot);
            bool indoors = pl.InInterior || pl.Indoors || SidRoom.Current;
            var at = before.at;
            if (before.inRoom && !at.room) at = HouseFront();          // (that room is gone)
            if (at.room)
            {
                Stand();
                var last = SidRoom.Current;
                g.PlaceAt(at);
                if (last && last != SidRoom.Current) last.Unload();
            }
            else if (at.interior) { Stand(); SidRoom.LeaveCurrent(); g.PlaceAt(at); }
            else Street(at);
            g.StartCoroutine(Reveal(at.yaw, indoors && !at.room && !at.interior));
        }

        static IEnumerator Reveal(float yaw, bool steppedOut)
        {
            // (out of a room the camera comes round to meet the player: see FrontOfHouse)
            var pl = SidPlayer.I;
            for (int f = 0; steppedOut && f < 12 && pl && pl.Indoors; f++) yield return null;
            yield return null; yield return null;
            if (steppedOut && SidCamera.I) SidCamera.I.StandBehind(yaw);
            yield return SidHUD.I.Fade(0, .6f);
        }

        /// <summary>A town that never opened (no connection, a ban card, Exit on the loading screen): back to normal play rules.</summary>
        static IEnumerator WatchLoading()
        {
            yield return null;
            var g = SidGame.I;
            while (g && pending && !g.Started && (SidTownLoading.Visible || SidOnline.Busy || g.Starting)) yield return null;
            if (pending && (!g || !g.Started)) pending = holding = false;
        }

        /// <summary>SidGame.Begin: true once, when this arrival is the tutorial's.</summary>
        internal static bool TakePending() { bool start = pending; pending = false; return start; }

        /// <summary>SidGame.Begin, the town in place: slide 1.</summary>
        internal static void BeginAfterArrival()
        {
            if (!I) I = new GameObject("Sidney Harbour tutorial").AddComponent<SidSlideTour>();
            I.Open();
        }

        void Open()
        {
            holding = true; running = true; closing = false;
            FindPlaces();
            if (SidWorld.I) SidWorld.I.HoldForTour();
            var pl = SidPlayer.I;
            if (pl) { pl.frozen = true; pl.HoldStill(); }
            WearDefault();
            SidHUD.I?.ClearToasts();
            Build();
            Show(0);
            Debug.Log("TUTORIAL: slides open");
        }

        /// <summary>SH-094: a player who has not chosen one of the characters yet (they would stand there as Alex) plays the
        /// tutorial as the catalog's first, the Woodland Wanderer.  Only worn, never saved; <see cref="WearOwn"/> undoes it.</summary>
        void WearDefault()
        {
            ownModel = null;
            var pl = SidPlayer.I;
            if (!pl || !SidAvatarCatalog.Ready || SidAppearance.IsKey(pl.ModelId)) return;
            string was = pl.ModelId;
            if (pl.SetModel(SidAppearance.Of(SidAvatarCatalog.Default.id).Key, false)) ownModel = was;
        }

        void WearOwn()
        {
            if (ownModel != null && SidPlayer.I) SidPlayer.I.SetModel(ownModel, false);
            ownModel = null;
        }

        /// <summary>Skip Tutorial (any slide) or Finish Tutorial (the last): straight back to the title screen, with Play
        /// Tutorial focused there; or, played from the Phone, back to where the player was.</summary>
        void Close(bool finished)
        {
            if (closing || !running) return;
            closing = true;
            if (staging != null) StopCoroutine(staging);
            staging = null;
            try { Unstage(); } catch (System.Exception e) { Debug.LogException(e); }
            try { WearOwn(); } catch (System.Exception e) { Debug.LogException(e); }
            try { ShowChrome(); } catch (System.Exception e) { Debug.LogException(e); }
            running = false;
            try { if (SidWorld.I) SidWorld.I.ReleaseFromTour(); } catch (System.Exception e) { Debug.LogException(e); }
            var pl = SidPlayer.I;
            if (pl) pl.frozen = false;
            Teardown();
            Debug.Log("TUTORIAL: " + (finished ? "finished" : "skipped") + " on slide " + (index + 1));
            bool town = before != null;
            if (!town) SidTitleScreen.FocusOnReturn("tutorial");
            try
            {
                if (SidGame.I && SidGame.I.Started) { if (town) PutBack(); else SidGame.I.QuitToMenu(); }
            }
            finally
            {
                holding = false;
                if (I == this) I = null;
                Destroy(gameObject);
            }
        }

        void OnDestroy()
        {
            if (I != this) return;
            // (the scene is going away mid-tour: put the rules back)
            I = null; holding = false; running = false;
            SidHouseCatalogue.EndPreview(); SidFixedRoomView.Aside = 0;
            Teardown();
        }

        // ---------------------------------------------------------------- the three buttons
        internal void Next()
        {
            if (!running || closing) return;
            if (line < Slides[index].speech.Length - 1) Say(line + 1);
            else if (index >= Count - 1) Close(true);
            else Show(index + 1);
        }
        internal void Previous()
        {
            if (!running || closing) return;
            if (line > 0) Say(line - 1);
            else if (index > 0) Show(index - 1, true);
        }
        internal void Skip() => Close(false);

        /// <summary>SidGame.Update, while the slides are up (the game's own keys are off): Esc is Skip Tutorial.  Enter,
        /// Space and the arrow keys work the focused button through the event system.</summary>
        internal static void Keys()
        {
            if (!Locked || I.closing) return;
            if (Input.GetKeyDown(KeyCode.Escape)) I.Skip();
        }

        /// <summary>The checks: straight to a stop.</summary>
        internal static void TestShow(Stop stop) { if (I && I.running) I.Show(System.Array.FindIndex(Slides, s => s.stop == stop)); }

        /// <summary>Another dialogue of the slide on screen: the place stays as it is.</summary>
        void Say(int k) { line = k; Present(Slides[index], index, line); }

        void Show(int i, bool atEnd = false)
        {
            index = Mathf.Clamp(i, 0, Count - 1);
            line = atEnd ? Slides[index].speech.Length - 1 : 0;
            staged = false; corner = null;
            waiting = Slides[index].keep != null;
            shownAt = Time.unscaledTime;
            Present(Slides[index], index, line);
            cardFade.alpha = 0;
            if (staging != null) StopCoroutine(staging);
            staging = StartCoroutine(Stage(index));
        }

        // ---------------------------------------------------------------- the places
        static SidHousing.House Home => SidHousing.I ? SidHousing.I.Mine : null;

        void FindPlaces()
        {
            SidCozyData.Load();
            var round = SidCozyData.Roundabout;
            var world = SidWorld.I;
            var pier = world ? world.Poi("fishing", "wharf_fishing") : null;
            wharf = pier != null ? pier.V3("pos") : round + new Vector3(20, 0, -5.5f);
            seaward = Vector3.ProjectOnPlane(wharf - round, Vector3.up);
            seaward = seaward.sqrMagnitude > .1f ? seaward.normalized : Vector3.right;
            var store = SidStore.Get(SidDepartmentStore.StoreId);
            downtown = store && store.outside ? store.outside.position : round;
        }

        /// <summary>On the path in front of the player's house, facing the door (the town's start without a house).</summary>
        SidSpawn HouseFront()
        {
            var h = Home;
            if (h != null && h.outside)
            {
                var spot = h.outside.position;
                var look = h.door ? h.door.transform.position - spot : -h.outside.forward;
                look.y = 0;
                float yaw = look.sqrMagnitude > .01f ? Quaternion.LookRotation(look).eulerAngles.y : h.outside.eulerAngles.y + 180;
                return new SidSpawn { pos = spot + Vector3.up * .05f, yaw = yaw };
            }
            return SidGame.I.TownStart();
        }

        static void Stand()
        {
            var pl = SidPlayer.I;
            if (pl && pl.IsSeated) pl.Stand();
        }

        /// <summary>Out on the street (no door, no fade): the room the player was in is switched off first.</summary>
        void Street(SidSpawn at)
        {
            var pl = SidPlayer.I; var g = SidGame.I;
            if (!pl || !g) return;
            Stand();
            SidRoom.LeaveCurrent();
            pl.InInterior = false;
            at.room = null; at.interior = false;
            g.PlaceAt(at);
        }

        /// <summary>Out in front of the house with the street view behind the player, facing the door.  Straight out of
        /// a room the camera still takes the player for indoors for a frame or two; when it finds otherwise it starts
        /// to come round to meet the player (SidCamera: stepping out of a home), which from the doorstep ends over the
        /// porch, looking straight down.  So from indoors the view is set behind the player again once that has begun.</summary>
        IEnumerator FrontOfHouse()
        {
            var pl = SidPlayer.I; bool indoors = pl && (pl.InInterior || pl.Indoors || SidRoom.Current);
            var at = HouseFront();
            Street(at);
            if (!indoors) yield break;
            for (int f = 0; f < 12 && pl && pl.Indoors; f++) yield return null;
            yield return null; yield return null;
            if (SidCamera.I) SidCamera.I.StandBehind(at.yaw);
        }

        /// <summary>Just inside a building's front door, in its own room view.</summary>
        bool Inside(string storeId)
        {
            var g = SidGame.I; var store = SidStore.Get(storeId);
            var door = SidTownOverview.DoorInto(store);
            if (!g || !door || !door.target) return false;
            var room = SidRoom.Of(door.target);
            if (SidRoom.Current == room && room && SidPlayer.I.InInterior) return true;
            Stand();
            var before = SidRoom.Current;
            g.PlaceAt(new SidSpawn { pos = door.target.position, yaw = door.target.eulerAngles.y, room = room, interior = door.interior || room });
            if (before && before != SidRoom.Current) before.Unload();
            return true;
        }

        /// <summary>Whoever works in this shop is behind its counter now, not still on the way there.</summary>
        static void Staff(string storeId)
        {
            foreach (var n in SidNPC.All.ToList()) if (n && n.person != null && n.person.shop == storeId && !n.InsideStore) n.Replan();
            SidJobCashier.Attend(storeId);
        }

        /// <summary>The person behind this shop's counter, while there is one.</summary>
        internal static Transform Keeper(string storeId)
        {
            var n = SidNPC.All.FirstOrDefault(p => p && p.person != null && p.person.shop == storeId && p.InsideStore);
            if (n) return n.transform;
            var a = SidJobCashier.Attendant(storeId);
            return a ? a.transform : null;
        }

        /// <summary>A room of the player's house, by its name (the living room, the kitchen, the bedroom).</summary>
        bool InHouse(params string[] names)
        {
            var g = SidGame.I; var ctx = Home?.ctx; var pl = SidPlayer.I;
            if (!g || ctx == null || !pl) return false;
            Stand();
            if (!pl.InInterior || SidRoom.Current != ctx.room)
            {
                var before = SidRoom.Current;
                var e = ctx.entrance; e.room = ctx.room; e.interior = true;
                g.PlaceAt(e);
                if (before && before != SidRoom.Current) before.Unload();
            }
            int want = RoomNamed(ctx, names);
            if (want >= 0 && SidHomeRooms.Current(ctx) != want) SidHomeRooms.Visit(ctx, want);
            return true;
        }

        /// <summary>The bed of the player's house: the one in the bedroom, or wherever this house has it.</summary>
        static SidFurniture Bed()
        {
            var ctx = Home?.ctx; SidFurniture bed = null;
            if (ctx == null) return null;
            foreach (var f in SidHome.Pieces)
            {
                if (!f || f.home != ctx || SidHomeEssentials.Role(f.item) != SidHomeEssentials.Bed) continue;
                int r = RoomOf(ctx, f);
                bool inBedroom = r >= 0 && SidHomeRooms.Name(ctx, r).IndexOf("bed", System.StringComparison.OrdinalIgnoreCase) >= 0;
                if (inBedroom) return f;
                if (!bed) bed = f;
            }
            return bed;
        }

        static int RoomOf(SidHomeContext ctx, SidFurniture f)
        {
            var l = ctx.ToLocal(f.transform.TransformPoint(f.bounds.center));
            for (int i = 0; ctx.layout && i < ctx.layout.rooms.Count; i++) if (ctx.layout.rooms[i].Contains(new Vector2(l.x, l.z))) return i;
            return -1;
        }

        /// <summary>The things this slide keeps clear of the box, as they are on the screen (pixels), and the game's
        /// buttons it names.</summary>
        internal static List<Rect> KeepOnScreen()
        {
            var rects = new List<Rect>(); var cam = SidCamera.I ? SidCamera.I.cam : null; var s = I ? I.Now : null;
            if (s?.keep == null || !cam) return rects;
            foreach (var b in s.keep())
            {
                float x0 = float.MaxValue, y0 = float.MaxValue, x1 = float.MinValue, y1 = float.MinValue;
                foreach (var c in b)
                {
                    var p = cam.WorldToScreenPoint(c); if (p.z <= 0) continue;
                    x0 = Mathf.Min(x0, p.x); x1 = Mathf.Max(x1, p.x); y0 = Mathf.Min(y0, p.y); y1 = Mathf.Max(y1, p.y);
                }
                if (x1 > x0) rects.Add(Rect.MinMaxRect(x0, y0, x1, y1));
            }
            if (s.shows != null)
                foreach (var b in FindObjectsByType<UnityEngine.UI.Selectable>(FindObjectsSortMode.None))
                    if (Named(b, s.shows)) { var w = new Vector3[4]; ((RectTransform)b.transform).GetWorldCorners(w); rects.Add(Rect.MinMaxRect(w[0].x, w[0].y, w[2].x, w[2].y)); }
            return rects;
        }

        static bool IsHomes(SidInteractable it) => it.kind == SidKind.Shop && it.id == SidHouseCatalogue.StoreId;

        /// <summary>Where the realty's "Explore Homes" marker is on the screen (pixels); null while it does not show.</summary>
        internal static Rect? HomesPinOnScreen()
        {
            var layer = SidLocationHud.I ? SidLocationHud.I.Pins : null;
            var pin = layer ? layer.pins.FirstOrDefault(p => p.Shown && p.group.alpha > .5f && p.data.target && IsHomes(p.data.target)) : null;
            if (pin == null) return null;
            var w = new Vector3[4]; pin.rt.GetWorldCorners(w);
            return Rect.MinMaxRect(w[0].x, w[0].y, w[2].x, w[2].y);
        }

        static int RoomNamed(SidHomeContext ctx, string[] names)
        {
            var layout = ctx.layout;
            if (!layout || layout.rooms.Count == 0) return -1;
            foreach (var n in names)
                for (int i = 0; i < layout.rooms.Count; i++)
                    if (SidHomeRooms.Name(ctx, i).IndexOf(n, System.StringComparison.OrdinalIgnoreCase) >= 0) return i;
            return -1;
        }

        /// <summary>A camera that stands still where the slide wants it (straight there, no glide).</summary>
        static void Shot(Vector3 eye, Vector3 look, float fov)
        {
            var c = SidCamera.I;
            if (!c) return;
            c.Shot(eye, look, fov);
            c.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(look - eye));
            if (c.cam) c.cam.fieldOfView = fov;
        }

        // ---------------------------------------------------------------- staging
        /// <summary>Put away whatever the last slide opened, back to plain play on foot.</summary>
        void Unstage()
        {
            var g = SidGame.I;
            SidTownOverview.HomeBoost = SidTownOverview.PinBoost = 1;
            foreach (var rend in tucked) if (rend) rend.enabled = true;
            tucked.Clear();
            if (SidWindows.HasOpen) SidWindows.CloseAll();           // the character screen (no save), the Map, the driving sheets
            if (SidPhone.IsOpen) SidPhone.Close();
            if (SidChoreBoard.IsOpen) SidChoreBoard.Current.Quit();
            SidCoffeeBar.EndPreview();
            SidHouseCatalogue.EndPreview();
            SidFixedRoomView.Aside = 0;
            if (drove) UndoDrive();
            if (SidTownOverview.Active && g) g.SetMode(SidGame.GameMode.Play);       // (ModeChanged takes the overview down at once)
            // (the house's view back the way it looks in at the door, if the kitchen slide turned it)
            if (SidLocationView.CanTurn && Mathf.Abs(SidLocationView.Active.Turned) > .01f) SidLocationView.TurnHeld(-SidLocationView.Active.Turned);
            var c = SidCamera.I;
            if (c)
            {
                c.StopCinematic();
                if (c.mode == SidCamera.CamMode.Shot) { c.mode = SidCamera.CamMode.Follow; c.Snap(); }
            }
            if (g && g.Started && g.Mode != SidGame.GameMode.Play) g.SetMode(SidGame.GameMode.Play);
            SidHUD.I?.ClearToasts();
        }

        IEnumerator Stage(int i)
        {
            Unstage();
            yield return null;
            var g = SidGame.I; var pl = SidPlayer.I;
            if (!g || !pl) yield break;
            switch (Slides[i].stop)
            {
                case Stop.Welcome:         // Welcome: the harbour from the water, the town behind the wharf
                {
                    Street(HouseFront());
                    yield return null;
                    var side = Vector3.Cross(Vector3.up, seaward);
                    Shot(wharf + seaward * 30 + side * 10 + Vector3.up * 9, wharf - seaward * 22 + Vector3.up * 3, 50);
                    break;
                }
                case Stop.Avatar:         // the character screen, on the Character tab (closed without saving)
                    Street(HouseFront());
                    yield return null;
                    SidCustomizer.OpenCloset();
                    for (int f = 0; f < 3 && SidCustomizer.IsOpen; f++) yield return null;
                    SidCustomizer.TestTab(SidCustomizer.Tab.Character);
                    break;
                case Stop.Town:         // Town view over downtown, the same for everyone, its pins large
                    yield return TownView(null, 1f, false);
                    SidTownOverview.PinBoost = 2.5f;
                    break;
                case Stop.Bank:         // the bank, in its own view
                    if (!Inside(SidBank.StoreId)) Street(HouseFront());
                    break;
                case Stop.Atms:         // the bank's ATMs, close: Summer stands in front of them
                    if (Inside(SidBank.StoreId))
                    {
                        yield return null; yield return null;
                        AtmShot();
                    }
                    break;
                case Stop.Bookstore:
                    if (!Inside(SidBookstore.StoreId)) Street(HouseFront()); else Staff(SidBookstore.StoreId);
                    break;
                case Stop.Arcade:
                    if (!Inside("arcade")) Street(HouseFront());
                    break;
                case Stop.Theater:         // the hall, its screen in view (whatever the programme has on just now)
                    if (!Inside(SidTheater.StoreId)) Street(HouseFront());
                    break;
                case Stop.Stitchery:
                    if (!Inside(SidStitchery.StoreId)) Street(HouseFront()); else Staff(SidStitchery.StoreId);
                    break;
                case Stop.Coffee:
                    if (!Inside(SidCoffeeShop.StoreId)) Street(HouseFront());
                    break;
                case Stop.Barista:         // behind the counter: the coffee bar screen with its recipes (a preview: no shift, no coins)
                    Inside(SidCoffeeShop.StoreId);
                    yield return null;
                    SidCoffeeBar.Preview();
                    break;
                case Stop.Realty:         // the realty's room moved to the right, its marker in view, and the catalogue at the left
                    if (!Inside(SidHouseCatalogue.StoreId)) { Street(HouseFront()); break; }
                    SidFixedRoomView.Aside = .17f;
                    yield return null; yield return null;
                    SidHouseCatalogue.Preview();
                    break;
                case Stop.FindHome:         // Town view over the player's house, its pin made big
                    yield return TownView(Home?.outside ? Home.outside.position : (Vector3?)null, 1f, true);
                    break;
                case Stop.Doorstep:         // the doorstep
                    yield return FrontOfHouse();
                    break;
                case Stop.Living:
                    if (!InHouse("living", "lounge", "family", "sitting")) Street(HouseFront());
                    break;
                case Stop.Chores:        // the chore board's own screen
                {
                    var ctx = Home?.ctx;
                    if (!InHouse("living", "lounge", "family", "sitting")) { Street(HouseFront()); break; }
                    yield return null;
                    var board = ctx != null ? SidChoreBoardSpot.BoardOf(ctx) : null;
                    if (board) SidChoreBoard.Open(board);
                    break;
                }
                case Stop.Kitchen:        // the kitchen from the front: the view turned to face the counter, sink, stove and fridge
                    if (!InHouse("kitchen", "dining")) { Street(HouseFront()); break; }
                    yield return null; yield return null;
                    if (FaceKitchen())
                    {
                        float until = Time.unscaledTime + 3;
                        while (SidLocationView.Active && !SidLocationView.Active.TurnSettled && Time.unscaledTime < until) yield return null;
                    }
                    break;
                case Stop.Bedroom:
                {
                    // (the room the bed is in, whatever this house calls it)
                    var bed = Bed(); var ctx = Home?.ctx; int at = bed ? RoomOf(ctx, bed) : -1;
                    if (!InHouse("bedroom", "bed")) { Street(HouseFront()); break; }
                    if (at >= 0 && SidHomeRooms.Current(ctx) != at) SidHomeRooms.Visit(ctx, at);
                    break;
                }
                case Stop.MapButton:        // out in front of the house, the minimap in its corner
                case Stop.QuestButton:        // ...and the HUD's Quest button in its own
                    yield return FrontOfHouse();
                    break;
                case Stop.Map:        // the Map
                    Street(HouseFront());
                    yield return null;
                    SidMapScreen.Open();
                    break;
                case Stop.Quests:        // the Quests window (Home Tasks and Town Tasks), over the street
                    Street(HouseFront());
                    yield return null;
                    SidPhone.Open("quests");
                    break;
                case Stop.PhoneButton:        // out in front of the house, the HUD's Phone button in its corner
                    yield return FrontOfHouse();
                    break;
                case Stop.Phone:        // the Phone, out in front of the house
                    Street(HouseFront());
                    yield return null;
                    SidPhone.Open();
                    break;
                case Stop.Drive:        // a drive downtown with the driving controls
                    yield return Drive();
                    break;
                case Stop.Goodbye:        // the whole town from above
                    yield return TownView(null, 1.35f, false);
                    break;
            }
            if (g.Mode == SidGame.GameMode.Play && !SidTownOverview.Active && SidCamera.I && SidCamera.I.mode != SidCamera.CamMode.Shot)
                SidCamera.I.Snap();
            pl.HoldStill();
            if (Slides[i].keep != null)
            {
                for (int f = 0; f < 4; f++) yield return null;         // (the room's own camera takes its place first)
                Canvas.ForceUpdateCanvases();
                PlaceClear(KeepOnScreen());
            }
            staged = true; stagedAt = Time.unscaledTime;
            staging = null;
            Refocus();
        }

        IEnumerator TownView(Vector3? focus, float widen, bool home)
        {
            Street(HouseFront());
            yield return null; yield return null;          // (the player's indoors check runs again on the street)
            if (!SidTownOverview.Enter()) yield break;
            SidTownOverview.LookOverTown(widen);
            if (focus.HasValue) SidTownOverview.LookAt(focus.Value, 70, 52);
            SidTownOverview.HomeBoost = home ? 3f : 1;
        }

        /// <summary>The ATMs from in front, close enough for Summer to stand before them (she is drawn in the middle).</summary>
        void AtmShot()
        {
            var bank = SidBank.I;
            if (!bank) return;
            var stands = bank.Zones.Where(z => z && z.kind == SidBankZone.Kind.Atm).SelectMany(z => z.points)
                .Where(p => p).Select(p => p.transform.position).ToList();
            var bodies = new List<Bounds>();
            var room = SidStore.Get(SidBank.StoreId)?.room;
            var seen = new HashSet<Collider>();
            foreach (Component root in new Component[] { bank, room })
                if (root)
                    foreach (var col in root.GetComponentsInChildren<Collider>())
                        if (col.name == "ATM" && seen.Add(col)) bodies.Add(col.bounds);
            if (bodies.Count == 0 && stands.Count == 0) return;
            // (the machines' own pieces too: a collider can be shorter than the model)
            foreach (var col in seen)
                foreach (var rend in col.GetComponentsInChildren<Renderer>())
                    if (rend.enabled) bodies.Add(rend.bounds);
            Vector3 machine = bodies.Count > 0 ? Average(bodies.Select(b => b.center)) : Average(stands);
            Vector3 stand = stands.Count > 0 ? Average(stands) : machine;
            var outward = Vector3.ProjectOnPlane(stand - machine, Vector3.up);
            if (outward.sqrMagnitude < .04f && SidCamera.I) outward = Vector3.ProjectOnPlane(SidCamera.I.transform.position - machine, Vector3.up);
            outward = outward.sqrMagnitude > .001f ? outward.normalized : Vector3.forward;
            var side = Vector3.Cross(Vector3.up, outward).normalized;

            // both machines, whole, above the centred pop-up: the row of them fills the top half of the picture
            Bounds all;
            if (bodies.Count > 0) { all = bodies[0]; foreach (var b in bodies) all.Encapsulate(b); }
            else all = new Bounds(stand + Vector3.up * .2f, new Vector3(2.4f, 1.9f, .6f));
            float floor = all.min.y, top = all.max.y + .25f, tall = Mathf.Max(1.4f, top - floor);
            float across = 0;
            foreach (var corner in Corners(all)) across = Mathf.Max(across, Mathf.Abs(Vector3.Dot(corner - all.center, side)));
            float wide = across * 2 + .8f;
            const float fov = 40, share = .44f, aspect = 16f / 9f;
            float tan = Mathf.Tan(fov * .5f * Mathf.Deg2Rad);
            float distance = Mathf.Max(tall / (share * 2 * tan), wide / (.8f * 2 * tan * aspect), 3.2f);
            var middle = new Vector3(all.center.x, (floor + top) * .5f, all.center.z);
            var eye = middle + outward * distance + Vector3.up * .25f;
            float use = fov;
            // a wall or a counter behind: come in as close as the room allows and widen the lens to keep them whole
            float clear = float.MaxValue;
            var me = SidPlayer.I ? SidPlayer.I.transform : null;
            foreach (var hit in Physics.RaycastAll(middle + outward * .6f, (eye - middle).normalized, distance, ~0, QueryTriggerInteraction.Ignore))
                if (!(me && hit.transform.IsChildOf(me)) && !seen.Contains(hit.collider)) clear = Mathf.Min(clear, hit.distance);
            if (clear + .6f < distance)
            {
                float space = Mathf.Max(2.4f, clear + .6f - .35f);
                use = Mathf.Min(70, 2 * Mathf.Atan(distance * tan / space) * Mathf.Rad2Deg);
                distance = space; eye = middle + outward * distance + Vector3.up * .25f;
                tan = Mathf.Tan(use * .5f * Mathf.Deg2Rad);
            }
            // look a little below the machines, so they sit in the upper part of the picture over the card
            var look = middle - Vector3.up * (.2f * 2 * distance * tan);
            Shot(eye, look, use);
            Clear(eye, middle, outward, seen, room);
        }

        /// <summary>Hides the small things (chairs, plants, benches) between the camera and the ATMs, so nothing blurry
        /// stands in front of the lens; the floor, the walls and the machines stay. Unstage puts them back.</summary>
        void Clear(Vector3 eye, Vector3 middle, Vector3 outward, HashSet<Collider> machines, SidRoom room)
        {
            var me = SidPlayer.I ? SidPlayer.I.transform : null;
            float front = Vector3.Dot(middle, outward) + 1.1f, back = Vector3.Dot(eye, outward) + .5f;
            foreach (Component root in new Component[] { SidBank.I, room })
                if (root)
                    foreach (var rend in root.GetComponentsInChildren<Renderer>())
                    {
                        if (!rend.enabled || rend is ParticleSystemRenderer || (me && rend.transform.IsChildOf(me))) continue;
                        if (machines.Any(c => rend.transform.IsChildOf(c.transform))) continue;
                        var b = rend.bounds;
                        if (Mathf.Max(b.size.x, b.size.z) > 2.6f || b.size.y < .12f || b.min.y > eye.y + .2f) continue;  // floors, walls, ceilings
                        float along = Vector3.Dot(b.center, outward);
                        if (along < front || along > back) continue;            // behind the machines, or behind the camera
                        var view = SidCamera.I && SidCamera.I.cam ? SidCamera.I.cam.WorldToViewportPoint(b.center) : Vector3.zero;
                        bool inPicture = view.z > 0 && view.x > -.2f && view.x < 1.2f && view.y > -.3f && view.y < 1.1f;
                        if (!inPicture) continue;
                        rend.enabled = false; tucked.Add(rend);
                    }
        }

        /// <summary>The player's home has no sink (a new house comes without a kitchen, SH-068): nothing to wash dishes at.</summary>
        internal static bool KitchenBare()
        {
            var items = Home?.ctx?.items;
            return items != null && !items.Any(p => p != null && (p.item == "furn_kitchen_counter" || SidDeptItems.Get(p.item)?.use == "sink"));
        }

        /// <summary>The kitchen's working pieces (counter and sink, stove, fridge) near the player, in the house.</summary>
        static List<SidFurniture> KitchenPieces()
        {
            var ctx = Home?.ctx; var pl = SidPlayer.I;
            var found = new List<SidFurniture>();
            if (ctx == null || !pl) return found;
            foreach (var fu in FindObjectsByType<SidFurniture>(FindObjectsSortMode.None))
            {
                if (!fu || fu.home != ctx || string.IsNullOrEmpty(fu.item)) continue;
                string use = SidDeptItems.Get(fu.item)?.use ?? "";
                bool kitchen = fu.item.Contains("stove") || fu.item.Contains("kitchen") || fu.item.Contains("fridge") || fu.item.Contains("sink")
                    || use == "stove" || use == "sink";
                if (kitchen && Vector3.Distance(fu.transform.position, pl.transform.position) < 9) found.Add(fu);
            }
            return found;
        }

        /// <summary>Which way the kitchen's pieces face (their fronts, +z), on the ground; zero when there are none.</summary>
        static Vector3 KitchenFront()
        {
            var sum = Vector3.zero;
            foreach (var fu in KitchenPieces()) sum += Vector3.ProjectOnPlane(fu.transform.forward, Vector3.up).normalized;
            return sum.sqrMagnitude > .01f ? sum.normalized : Vector3.zero;
        }

        /// <summary>Turns the house's view (as its side arrows do, by eighths of a turn) until it looks at the fronts of
        /// the kitchen's pieces.  False when there's nothing to face or the view can't turn.</summary>
        static bool FaceKitchen()
        {
            var front = KitchenFront();
            if (front == Vector3.zero || !SidLocationView.CanTurn) return false;
            float want = Quaternion.LookRotation(-front).eulerAngles.y;         // (the camera looks the other way to the fronts)
            float delta = Mathf.Round(Mathf.DeltaAngle(SidLocationView.Active.ViewYaw, want) / 45f) * 45f;
            if (Mathf.Abs(delta) < 1) return false;
            SidLocationView.Turn(delta);
            return true;
        }

        /// <summary>For the audit: how squarely the camera looks at the kitchen's fronts (1 = straight on; 0 none).</summary>
        internal static float KitchenFacing()
        {
            var front = KitchenFront(); var cam = SidCamera.I ? SidCamera.I.cam : null;
            if (front == Vector3.zero || !cam) return 0;
            return Vector3.Dot(Vector3.ProjectOnPlane(cam.transform.forward, Vector3.up).normalized, -front);
        }

        static IEnumerable<Vector3> Corners(Bounds b)
        {
            for (int k = 0; k < 8; k++)
                yield return new Vector3((k & 1) == 0 ? b.min.x : b.max.x, (k & 2) == 0 ? b.min.y : b.max.y, (k & 4) == 0 ? b.min.z : b.max.z);
        }

        static Vector3 Average(IEnumerable<Vector3> points)
        {
            Vector3 sum = Vector3.zero; int n = 0;
            foreach (var p in points) { sum += p; n++; }
            return n > 0 ? sum / n : Vector3.zero;
        }

        IEnumerator Drive()
        {
            var car = SidVehicle.Player; var g = SidGame.I;
            Street(HouseFront());
            if (!car || !SidVehicle.Available) yield break;
            car.ParkAtHome(true);
            carPos = car.transform.position; carRot = car.transform.rotation;
            drove = true;
            for (int f = 0; f < 4; f++) yield return null;     // (a car can't be entered in the frames after leaving one)
            if (SidPlayer.I.InVehicle || car.Autopilot) yield break;
            car.Enter();
            yield return null;
            if (SidWindows.HasOpen) SidWindows.CloseAll();       // ("Where to?": the slide picks the destination)
            if (g.Mode != SidGame.GameMode.Play) g.SetMode(SidGame.GameMode.Play);
            if (SidVehicle.Driving == car) SidCarCall.DriveTo(car, downtown, false, null, "Beacon Avenue");
        }

        /// <summary>Out of the car and the car back where it was parked (no parking ticket: it never stood in the road).</summary>
        void UndoDrive()
        {
            drove = false;
            SidCamera.I?.StopCinematic();
            SidCarCall.Cancel();
            var pl = SidPlayer.I; var car = SidVehicle.Player;
            if (pl && pl.InVehicle) { var v = pl.InVehicle; SidVehicle.Abandon(v); pl.ExitVehicle(pl.transform.position, 0); }
            if (car) car.SetDown(carPos, carRot);
            Street(HouseFront());
        }

        // ---------------------------------------------------------------- the game's own input, held off
        void LateUpdate()
        {
            if (!running) return;
            var pl = SidPlayer.I;
            if (pl && !pl.frozen) pl.frozen = true;
            Guard();
            if (staged && Now?.stop == Stop.Avatar) SidCustomizer.TourScroll(Time.unscaledTime - stagedAt);
            HideChrome();
            DrawMark();
        }
    }
}
