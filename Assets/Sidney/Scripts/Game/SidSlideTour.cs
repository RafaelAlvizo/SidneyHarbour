using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.AI;

namespace SidneyHarbor.Game
{
    /// <summary>Play Tutorial on the title screen (Docs/SH-072.md): Summer's 18-slide tutorial, played over the live town.
    /// Each slide puts the player and the camera where the slide is (the bank, the Library, the café, Town view, the
    /// house and its rooms, the chore board, the Map, the Phone, a drive) and opens the game's own screen there; nothing
    /// can be touched but Summer's three buttons: Continue (Finish Tutorial on the last slide), Previous slide and Skip
    /// Tutorial.  Skip and Finish go straight back to the title screen.  Nothing is saved: the town is only looked at.
    /// This file is the slides and the staging; SidSlideTourPanel.cs draws Summer and her pop-up.</summary>
    [DefaultExecutionOrder(10000)]
    public sealed partial class SidSlideTour : MonoBehaviour
    {
        /// <summary>Where Summer and her card stand, so the place or screen she talks about stays in view: the lower
        /// left or right corner, the middle (in front of the ATMs), a column down the right edge (beside the Map), or up
        /// on the coffee bar's wall (its machine, order card and Pick-up fill the bottom of that screen); or, for the
        /// welcome, the first design's large Summer and card across the bottom middle of the screen.</summary>
        internal enum Pop { BottomLeft, BottomRight, Centre, Column, Wall, Welcome }

        internal sealed class Slide
        {
            public string title;
            public string[] speech;
            public SidSummer.Pose pose = SidSummer.Pose.Present;
            public Pop pop = Pop.BottomLeft;
            /// <summary>The game's own buttons Summer names on this slide: they stay in view here (and still can't be
            /// pressed), and are hidden on every other slide.  By label, or by name for the arrows (which have none).</summary>
            public string[] shows;
            /// <summary>The blue location pins stay in view (Summer points them out).</summary>
            public bool pins;
            /// <summary>Town view's red "Your house" pin stays in view (the other Town view pins are put away).</summary>
            public bool home;
        }

        /// <summary>The published tutorial (sidney-harbour-tutorial, 18 slides): titles and Summer's words, word for word.
        /// **Bold** marks the game's own names for things.</summary>
        internal static readonly Slide[] Slides =
        {
            new Slide { title = "Welcome to Sidney Harbour", pose = SidSummer.Pose.Wave, pop = Pop.Welcome, speech = new[] {
                "Hello, neighbour! I’m Summer from Sidney BC News. Let me show you how to create your avatar, get around town, and earn coins.",
                "We’ll peek inside a few of my favourite spots, look around your new home, and finish with a drive. Select **Continue** whenever you’re ready. I’ll show you each stop along the way." } },
            new Slide { title = "Make your avatar your own", pose = SidSummer.Pose.Present, speech = new[] {
                "Your Sidney look starts here! Pick a starter look in **Character**, then use **Hair**, **Eyes**, and **Skin** to make it yours.",
                "**Undo changes** takes back your edits. **Done** saves your look." } },
            new Slide { title = "Get to know Town view", pose = SidSummer.Pose.Point, shows = new[] { "Button Turn left", "Button Turn right" }, speech = new[] {
                "Here’s Sidney from above! **Town view** is the fastest way to get around. In the game, click a destination pin to teleport straight there.",
                "Click and drag with the left mouse button to pan, use the side arrows to turn, or scroll to zoom. See those pins downtown? Our first stop is the **Bank**." } },
            new Slide { title = "A little bonus at the Bank", pose = SidSummer.Pose.Present, speech = new[] {
                "Welcome to the Bank! Each day you visit Sidney Harbour, stop by to pick up your daily reward. See the **ATMs** on the right? In the game, click one to open the daily bonus screen." } },
            new Slide { title = "Collect and earn coins", pose = SidSummer.Pose.Present, pop = Pop.Centre, speech = new[] {
                "Select **Collect** at the ATM for **" + SidEconomy.BankDaily + " coins a day** on days one through four, and **" + SidEconomy.BankRunDay + " coins** on the fifth day in a row. Miss a day and the streak starts over.",
                "Earn more coins by doing chores or working as a **barista**, **Library clerk**, or **Department Store cashier**. Spend them on items and decorations for your home." } },
            new Slide { title = "A mystery at the Library", pose = SidSummer.Pose.Notepad, speech = new[] {
                "Fancy a cozy mystery? Click the **first display counter** in the Library to find Thea Dueck’s collection and the link to her official website.",
                "You can also play **Mystery Club** games or earn coins as a **Library clerk**. I always leave here with something to read." } },
            new Slide { title = "A break at Morning Tide Coffee", pose = SidSummer.Pose.Thumbs, speech = new[] {
                "Something smells good! At **Morning Tide Coffee**, order a coffee or pastry at the counter, then find a seat and enjoy. Next, I’ll show you what it looks like behind the counter." } },
            new Slide { title = "Work a barista shift", pose = SidSummer.Pose.Present, pop = Pop.Wall, speech = new[] {
                "Choose **Work as a Barista** at the café counter to earn coins. You’ll read the customer’s order, follow the **Recipes** steps, and serve it at **Pick-up**.",
                "For this coffee, you’d start with a clean mug, brew a shot, and top it up with hot water. One cup for Mateo, coming right up!" } },
            new Slide { title = "Find your way home", pose = SidSummer.Pose.Point, home = true, speech = new[] {
                "Time to see your new place! Open **Town view** and look for the red house pin labelled **Your house**. In the game, selecting it takes you straight to your front steps." } },
            new Slide { title = "Welcome to your doorstep", pose = SidSummer.Pose.Clap, speech = new[] {
                "And here we are, right outside your place! When you’re playing, move up to the front door and click it to go inside. I’ll show you the living room next." } },
            new Slide { title = "Make yourself at home", pose = SidSummer.Pose.Present, shows = new[] { "Decorate" }, speech = new[] {
                "Open **Decorate** when you’re ready to arrange furniture or add a few personal touches to any room in your house.",
                "See the **Chore board** by the door? It shows your daily chores. Let’s go take a look!" } },
            new Slide { title = "Today’s chores", pose = SidSummer.Pose.Notepad, speech = new[] {
                "The **Chore board** has a fresh list every day. Click a note to start a chore, like watering plants or doing the laundry. Each chore you finish earns you coins.",
                "Now let’s head to the kitchen. I’ll show you how to switch rooms along the way." } },
            new Slide { title = "A look around the kitchen", pose = SidSummer.Pose.Point, shows = new[] { "Rooms" }, pins = true, speech = new[] {
                "Use the **Rooms** button to go straight to any room in the house.",
                "The kitchen has a stove, fridge, and dining table. Hover over the blue markers to see what you can use, like **Wash dishes** at the sink." } },
            new Slide { title = "Unwind in the bedroom", pose = SidSummer.Pose.Thumbs, shows = new[] { "Avatar" }, speech = new[] {
                "That bed looks inviting! Click it and choose **Sleep** when you’re ready to rest. Use **Avatar** to change your outfit." } },
            new Slide { title = "Find a destination on the map", pose = SidSummer.Pose.Point, speech = new[] {
                "The red pin on the **Sidney Harbour Map** shows where you are. Use **+** or **−** to zoom, or the location button to centre the map on yourself.",
                "When you’re playing, choose a map icon or a name from either list to visit places like the Library or the Department Store." } },
            new Slide { title = "Meet your in-game phone", pose = SidSummer.Pose.Present, pop = Pop.BottomRight, speech = new[] {
                "Press **P** or click **Phone** to open it. **Inventory** shows your items, **Wallet** shows your coins, and **My Profile** shows your player info.",
                "**Friends** shows your friends and **Add Friends** lets you add new ones. **My House** is a shortcut home, and **Call My Car** brings your ride. The home icon takes you back to the phone’s main screen, and **Esc** closes it." } },
            new Slide { title = "Take the scenic route", pose = SidSummer.Pose.Mic, pop = Pop.Column,
                shows = new[] { "Destinations", "Cinematic", "Park", "Get out of the car" }, speech = new[] {
                "Ready for a ride? On your **Phone**, choose **Call My Car**. Hop in and open **Destinations** to pick a stop. Your car can drive there automatically.",
                "Try **Cinematic** for a different view. When you’re ready to stop, use **Park**, then **Get out of the car**." } },
            new Slide { title = "See you around town!", pose = SidSummer.Pose.Wave, speech = new[] {
                "You’ve seen just a few of the places to visit and things to do in Sidney Harbour. There’s plenty more to discover!",
                "Have fun exploring and finding your own favourite spots. I’ll see you around town!" } },
        };
        internal static int Count => Slides.Length;

        public static SidSlideTour I { get; private set; }
        static bool pending, holding;
        /// <summary>Play Tutorial was pressed and its town is on the way.</summary>
        internal static bool Pending => pending;
        /// <summary>The slides are on screen: the game's own input is switched off (only Summer's buttons answer).</summary>
        internal static bool Locked => I && I.running;
        /// <summary>From Play Tutorial until the title screen is back: nothing is saved, Summer's tips and the welcome
        /// home choice wait, and the clock stands still.</summary>
        internal static bool Busy => pending || holding || Locked;
        /// <summary>The slide on screen (0-based), or -1.</summary>
        internal static int Index => I && I.running ? I.index : -1;
        /// <summary>The slide's place and screen have been set up (the audit's pictures wait for it).</summary>
        internal static bool Staged => I && I.running && I.staged;
        /// <summary>The blue location pins are put away (they can't be clicked here), but for the slide that points them
        /// out (SidLocationPins).</summary>
        internal static bool HidesPins => I && I.running && !(I.index >= 0 && I.index < Count && Slides[I.index].pins);

        bool running, closing, staged;
        // furniture put away for the ATMs' picture (it stood between the camera and the machines)
        readonly List<Renderer> tucked = new List<Renderer>();
        int index = -1;
        Coroutine staging;
        // where the slides happen
        Vector3 wharf, seaward, downtown;
        // the drive: the car's parking spot before the ride
        bool drove; Vector3 carPos; Quaternion carRot;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { I = null; pending = holding = false; SidTownOverview.HomeBoost = 1; }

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
                else g.NewGame(SidSave.Settings.playerName, new SidLook());
            }
            else SidTownLoading.Show().Begin(SidOnline.PlayPrivate);
            g.StartCoroutine(WatchLoading());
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
            var pl = SidPlayer.I;
            if (pl) { pl.frozen = true; pl.HoldStill(); }
            SidHUD.I?.ClearToasts();
            Build();
            Show(0);
            Debug.Log("TUTORIAL: slides open");
        }

        /// <summary>Skip Tutorial (any slide) or Finish Tutorial (the last): straight back to the title screen, with Play
        /// Tutorial focused there.</summary>
        void Close(bool finished)
        {
            if (closing || !running) return;
            closing = true;
            if (staging != null) StopCoroutine(staging);
            staging = null;
            try { Unstage(); } catch (System.Exception e) { Debug.LogException(e); }
            try { ShowChrome(); } catch (System.Exception e) { Debug.LogException(e); }
            running = false;
            var pl = SidPlayer.I;
            if (pl) pl.frozen = false;
            Teardown();
            Debug.Log("TUTORIAL: " + (finished ? "finished" : "skipped") + " on slide " + (index + 1));
            SidTitleScreen.FocusOnReturn("tutorial");
            try { if (SidGame.I && SidGame.I.Started) SidGame.I.QuitToMenu(); }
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
            Teardown();
        }

        // ---------------------------------------------------------------- the three buttons
        internal void Next()
        {
            if (!running || closing) return;
            if (index >= Count - 1) Close(true);
            else Show(index + 1);
        }
        internal void Previous()
        {
            if (!running || closing || index <= 0) return;
            Show(index - 1);
        }
        internal void Skip() => Close(false);

        /// <summary>SidGame.Update, while the slides are up (the game's own keys are off): Esc is Skip Tutorial.  Enter,
        /// Space and the arrow keys work the focused button through the event system.</summary>
        internal static void Keys()
        {
            if (!Locked || I.closing) return;
            if (Input.GetKeyDown(KeyCode.Escape)) I.Skip();
        }

        void Show(int i)
        {
            index = Mathf.Clamp(i, 0, Count - 1);
            staged = false;
            Present(Slides[index], index);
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
            SidTownOverview.HomeBoost = 1;
            foreach (var rend in tucked) if (rend) rend.enabled = true;
            tucked.Clear();
            if (SidWindows.HasOpen) SidWindows.CloseAll();           // the character screen (no save), the Map, the driving sheets
            if (SidPhone.IsOpen) SidPhone.Close();
            if (SidChoreBoard.IsOpen) SidChoreBoard.Current.Quit();
            SidCoffeeBar.EndPreview();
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
            switch (i)
            {
                case 0:         // Welcome: the harbour from the water, the town behind the wharf
                {
                    Street(HouseFront());
                    yield return null;
                    var side = Vector3.Cross(Vector3.up, seaward);
                    Shot(wharf + seaward * 30 + side * 10 + Vector3.up * 9, wharf - seaward * 22 + Vector3.up * 3, 50);
                    break;
                }
                case 1:         // the character screen, on the Character tab (closed without saving)
                    Street(HouseFront());
                    yield return null;
                    SidCustomizer.OpenCloset();
                    for (int f = 0; f < 3 && SidCustomizer.IsOpen; f++) yield return null;
                    SidCustomizer.TestTab(SidCustomizer.Tab.Character);
                    break;
                case 2:         // Town view, as it opens over downtown
                    yield return TownView(null, 1f, false);
                    break;
                case 3:         // the bank, in its own view
                    if (!Inside(SidBank.StoreId)) Street(HouseFront());
                    break;
                case 4:         // the bank's ATMs, close: Summer stands in front of them
                    if (Inside(SidBank.StoreId))
                    {
                        yield return null; yield return null;
                        AtmShot();
                    }
                    break;
                case 5:
                    if (!Inside(SidLibrary.StoreId)) Street(HouseFront());
                    break;
                case 6:
                    if (!Inside(SidCoffeeShop.StoreId)) Street(HouseFront());
                    break;
                case 7:         // behind the counter: the coffee bar screen with its recipes (a preview: no shift, no coins)
                    Inside(SidCoffeeShop.StoreId);
                    yield return null;
                    SidCoffeeBar.Preview();
                    break;
                case 8:         // Town view over the player's house, its pin made big
                    yield return TownView(Home?.outside ? Home.outside.position : (Vector3?)null, 1f, true);
                    break;
                case 9:         // the doorstep
                    Street(HouseFront());
                    break;
                case 10:
                    if (!InHouse("living", "lounge", "family", "sitting")) Street(HouseFront());
                    break;
                case 11:        // the chore board's own screen
                {
                    var ctx = Home?.ctx;
                    if (!InHouse("living", "lounge", "family", "sitting")) { Street(HouseFront()); break; }
                    yield return null;
                    var board = ctx != null ? SidChoreBoardSpot.BoardOf(ctx) : null;
                    if (board) SidChoreBoard.Open(board);
                    break;
                }
                case 12:        // the kitchen from the front: the view turned to face the counter, sink, stove and fridge
                    if (!InHouse("kitchen", "dining")) { Street(HouseFront()); break; }
                    yield return null; yield return null;
                    if (FaceKitchen())
                    {
                        float until = Time.unscaledTime + 3;
                        while (SidLocationView.Active && !SidLocationView.Active.TurnSettled && Time.unscaledTime < until) yield return null;
                    }
                    break;
                case 13:
                    if (!InHouse("bedroom", "bed")) Street(HouseFront());
                    break;
                case 14:        // the Map
                    Street(HouseFront());
                    yield return null;
                    SidMapScreen.Open();
                    break;
                case 15:        // the Phone, out in front of the house
                    Street(HouseFront());
                    yield return null;
                    SidPhone.Open();
                    break;
                case 16:        // a drive downtown with the driving controls
                    yield return Drive();
                    break;
                case 17:        // the whole town from above
                    yield return TownView(null, 1.35f, false);
                    break;
            }
            if (g.Mode == SidGame.GameMode.Play && !SidTownOverview.Active && SidCamera.I && SidCamera.I.mode != SidCamera.CamMode.Shot)
                SidCamera.I.Snap();
            pl.HoldStill();
            staged = true;
            staging = null;
            Refocus();
        }

        IEnumerator TownView(Vector3? focus, float widen, bool home)
        {
            Street(HouseFront());
            yield return null; yield return null;          // (the player's indoors check runs again on the street)
            if (!SidTownOverview.Enter()) yield break;
            SidTownOverview.Settle(widen);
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
            HideChrome();
        }
    }
}
