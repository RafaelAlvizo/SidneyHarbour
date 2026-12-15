using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace SidneyHarbor.Game
{
    /// <summary>The guided tutorial: ten short steps in a practice meadow of its own (SidTutorialWorld), for players who
    /// have never played a game like this.  Each step says in a sentence or two what to do and why, shows the keys,
    /// and ticks itself off as you do it (SidTutorialCard):
    ///  1 look around with the mouse (find three balloons), 2 walk with W A S D, 3 walk and steer together (three
    ///  flower arches), 4 walk to the next stop (a green spot by the hedge), 5 jump with Space (over a log),
    ///  6 use things with E (a neighbour, a bench, a mailbox, a flower box), 7 the chat (T, a practice box),
    ///  8 the game menu (Esc), 9 the emotes (1 to 5, on a little stage), 10 driving (at a parked car).
    /// With point and click controls (SidPov, the default) the first six steps teach those instead: turning the view,
    /// clicking where to walk, clicking things to use them (the same places, the same checks; only the words and the
    /// little pictures differ, and the log is hopped by clicking past it).
    ///
    /// How it starts: a brand-new player is asked on the title's Play (<see cref="BeforePlay"/>); the title's
    /// "Play tutorial" and the pause menu's "Play tutorial" start it any time.  It is played on your own: from an
    /// online town the pause menu leaves the town first.  The game is online only, so at the end the game saves and
    /// goes back to the title with the Play window open to choose a town; nothing of the meadow is saved.  The clock
    /// stands still and the meadow keeps its own sunny morning while you're there.</summary>
    public class SidTutorial : MonoBehaviour
    {
        public static SidTutorial I { get; private set; }
        /// <summary>The player is in the practice meadow.</summary>
        public static bool Active => I && I.active;
        /// <summary>The tutorial is on its way in, running, or on its way out (town hints wait until it's over).</summary>
        public static bool Busy => pending || (I && (I.active || I.run != null || I.leaving));
        public const int Steps = 10;
        /// <summary>The meadow's time of day for the sun, sky and music (the town clock doesn't move meanwhile).</summary>
        public const float LightHour = 10.5f;
        /// <summary>Save flag: the tutorial was played to the end at least once.</summary>
        public const string DoneFlag = "tutorial_done";
        public static string NeighbourName => I && I.world != null ? I.world.NeighbourName : "Rosie";

        static bool pending, offeredThisRun;
        bool active, leaving, moving, cardWanted;
        SidTutorialWorld world;
        SidTutorialCard card;
        int step = -1;                       // the step being played, 0-based (Steps = the farewell)
        bool stepDone, skipStep;
        Coroutine run, stepRun;
        SidSpawn back; bool welcomeAfter;
        float savedFar = -1, savedDistance; bool savedFirstPerson;
        GameObject info;                     // the explanation window on screen (the guide card steps aside for it)
        readonly List<GameObject> stepObjects = new List<GameObject>();
        // what the player did, for the steps' checklists
        readonly HashSet<int> emotes = new HashSet<int>();
        bool talked, letterRead, watered, carUsed, carInfoClosed;
        int talks;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { I = null; pending = offeredThisRun = false; }

        static void Ensure() { if (!I) new GameObject("Tutorial").AddComponent<SidTutorial>(); }

        void Awake()
        {
            I = this;
            SidGame.Handlers[SidKind.Tutorial] = Use;
            SidPlayer.EmotePlayed += Emoted;
        }

        void OnDestroy()
        {
            SidPlayer.EmotePlayed -= Emoted;
            SidGame.Handlers.Remove(SidKind.Tutorial);
            if (I == this) I = null;
        }

        // ================================================================== starting and leaving
        /// <summary>Has this account never played?  (No save of its own, nor one from before accounts to adopt.)</summary>
        public static bool IsNewcomer => SidAccount.CanPlay && !SidAccount.Automated && !SidSave.HasSave && !SidSave.HasLegacySave;

        /// <summary>The title's Play: a brand-new player is first asked whether they'd like the tutorial (once a
        /// session); everyone else goes straight on to <paramref name="play"/>.</summary>
        public static void BeforePlay(Action play, Action tutorial = null)
        {
            if (!offeredThisRun && IsNewcomer) { offeredThisRun = true; Offer(play, tutorial ?? StartFromTitle); return; }
            play?.Invoke();
        }

        /// <summary>"Would you like a short tutorial?"  Yes starts it; No (or Esc) carries on to <paramref name="skip"/>.</summary>
        static void Offer(Action skip, Action tutorial)
        {
            bool chosen = false;
            var body = SidUI.Modal("Welcome to Sidney Harbour!", out var root, 1040, 760, "Would you like a short, gentle tutorial first?");
            var col = SidUI.VStack(body, 14); col.Place(Vector2.zero, Vector2.one, new Vector2(0, 108), Vector2.zero);
            SidTutorialCard.Para(col, "In a quiet practice meadow, we'll show you how to play, one small step at a time:", 27);
            foreach (var line in Pointing ? new[] { "Walk by clicking, and look around", "Use things by clicking on them", "Chat with others and open the game menu", "Wave, dance, and drive" }
                : new[] { "Look around and walk", "Jump, and use things with the E key", "Chat with others and open the game menu", "Wave, dance, and drive" })
            {
                var row = SidUI.HStack(col, 14, 0, TextAnchor.MiddleLeft); row.Size(0, 44);
                var dot = SidUI.Panel(row, SidUI.Sage, SidUI.Circle, "Dot"); ((RectTransform)dot.transform).Size(34, 34);
                var t = SidTutorialCard.TickMark(dot.transform, 24, Color.white); t.At(new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(24, 24));
                SidUI.Label(row, line, 27, SidUI.Bold, SidUI.Ink, TextAnchor.MiddleLeft).rectTransform.Flex(1);
            }
            SidTutorialCard.Para(col, "It takes about 10 minutes, and you can leave whenever you like. You can also play it again later from the menu.", 23, SidUI.InkSoft);
            var buttons = SidUI.HStack(body, 18, 0, TextAnchor.MiddleRight); buttons.Place(Vector2.zero, new Vector2(1, 0), Vector2.zero, new Vector2(0, 80));
            SidUI.Button(buttons, "No thanks, skip it", SidWindows.CloseTop, SidUI.Style.Secondary, 25, 300, 74);
            SidUI.Button(buttons, "Yes, show me how", () => { chosen = true; SidWindows.CloseTop(); tutorial(); }, SidUI.Style.Primary, 29, 380, 76);
            SidWindows.Push(root, () => { if (!chosen) skip?.Invoke(); });
            SidAudio.Play("ui_open", 0.5f, true);
        }

        /// <summary>From the title screen: your save is loaded (a new life starts by making its character), straight
        /// into the tutorial.  Played on your own, never in an online town; it ends on the title's Play window.</summary>
        public static void StartFromTitle()
        {
            var g = SidGame.I;
            if (!g || g.Starting || !SidAccount.CanPlay) return;
            Ensure();
            pending = true;
            if (SidSave.HasSave) g.Continue(); else g.NewGame(SidSave.Settings.playerName, new SidLook());
            if (!g.Starting) pending = false;                 // refused (a timeout, maintenance...): nothing begins
        }

        /// <summary>SidGame.Begin: should the tutorial follow this arrival?  (Once.)</summary>
        public static bool TakePending() { bool p = pending; pending = false; return p; }

        /// <summary>SidGame.Begin, once the town is up: the tutorial starts as soon as the character is made.</summary>
        public static void BeginAfterArrival(bool newLife) { Ensure(); I.Launch(newLife); }

        /// <summary>The pause menu's "Play tutorial".</summary>
        public static void FromPause()
        {
            var g = SidGame.I;
            if (Active || !g || !g.Started) return;
            // the game is online only: the town is left first, and the tutorial ends on the title's Play window
            SidWindows.Confirm("Play the tutorial?",
                "The tutorial is a quiet practice meadow just for you, so it's played on your own.\n\nYou'll leave this town first. Everything you've done is kept, and when you finish you can choose a town to play in again.",
                "Leave and start", () => { Ensure(); I.StartCoroutine(I.LeaveOnlineThenStart()); }, "Stay here", null);
        }

        IEnumerator LeaveOnlineThenStart()
        {
            SidMenu.HidePause();
            SidGame.I.QuitToMenu();                       // saves, and the title leaves the online town
            float until = Time.unscaledTime + 8;
            while (Time.unscaledTime < until && (SidOnline.InSession || (SidOnline.Net && SidOnline.Net.IsListening) || (SidNet.I && SidNet.I.Connected)))
                yield return null;
            yield return new WaitForSecondsRealtime(0.3f);
            StartFromTitle();
        }

        /// <summary>Pause menu: "Skip this step".</summary>
        public static void SkipStep() { if (Active && !I.leaving) I.skipStep = true; }

        /// <summary>Pause menu: "Leave the tutorial" (back to town, with the usual fade).</summary>
        public static void Leave()
        {
            if (!Active || I.leaving) return;
            I.StopAllCoroutines();                          // the steps, and any move or animation under way
            I.run = I.stepRun = null; I.moving = false;
            I.StartCoroutine(I.Exit(false));
        }

        /// <summary>Pause menu: "Unstuck me" in the meadow puts you back at the start of the step.</summary>
        public static void Unstuck() { if (Active && !I.leaving && !I.moving) I.StartCoroutine(I.MoveTo(I.Checkpoint(), 0)); }

        /// <summary>The game is going back to the title (or into an online town): leave the meadow at once.</summary>
        public static void Abandon()
        {
            if (!Active) return;
            I.StopAllCoroutines(); I.run = I.stepRun = null; I.moving = false;
            I.Teardown();
            I.leaving = false; I.welcomeAfter = false;
            // a move under way may have left the screen dark
            if (SidHUD.I) SidHUD.I.StartCoroutine(SidHUD.I.Fade(0, 0.3f));
            var g = SidGame.I;
            if (g && g.Mode == SidGame.GameMode.Cutscene && !g.InBed) g.SetMode(SidGame.GameMode.Play);
        }

        // ------------------------------------------------------------ automated checks (SidTutorialAudit)
        internal SidTutorialWorld TestWorld => world;
        internal int TestStep => step;
        internal static void TestOffer(Action skip) => Offer(skip, StartFromTitle);

        /// <summary>Keys that open things belonging to the town (map, journal, bag...) wait until you're back there.</summary>
        public static void NotHere()
        {
            SidHUD.I?.Toast("The phone, map, journal and photo mode open in town. Here it's just you and the meadow.", SidUI.Sea, 3);
        }

        /// <summary>T in the meadow: the practice chat.</summary>
        public static void OpenChat() { if (Active) SidTutorialChat.Open(I, NeighbourName); }

        void Launch(bool newLife)
        {
            if (active || run != null) return;
            welcomeAfter = newLife;
            run = StartCoroutine(Run());
        }

        IEnumerator Run()
        {
            var g = SidGame.I;
            // a new life makes its character first; anything else on screen is finished first too
            while (g && g.Started && (SidCustomizer.IsOpen || g.Mode != SidGame.GameMode.Play)) yield return null;
            if (!g || !g.Started) { run = null; yield break; }
            if (SidOnline.InSession) { SidHUD.I?.Toast("The tutorial is played on your own: leave the online town first.", SidUI.Coral, 4); run = null; yield break; }
            yield return Enter();
            yield return Intro();
            for (step = 0; step < Steps && active; step++)
            {
                stepDone = skipStep = false;
                stepRun = StartCoroutine(StepBody(step));
                while (active && !stepDone && !skipStep) yield return null;
                if (!active) yield break;
                if (stepRun != null) StopCoroutine(stepRun);
                stepRun = null;
                if (skipStep) yield return Skipped(step);
                ClearStep();
            }
            if (!active) yield break;
            step = Steps;
            yield return Farewell();
            yield return Exit(true);
        }

        IEnumerator Enter()
        {
            var g = SidGame.I; var pl = SidPlayer.I; var cam = SidCamera.I;
            g.SetMode(SidGame.GameMode.Cutscene);
            yield return SidHUD.I.Fade(1, 0.6f);
            SidTaxi.Cancel(); SidRoute.End();
            // where you'll come back to: right here outdoors, or your front path when you're inside, swimming or driving
            bool outdoors = !pl.InInterior && !SidRoom.Current && !pl.Indoors && !pl.Swimming && !pl.InVehicle && !pl.RidingIn;
            back = outdoors ? new SidSpawn { pos = pl.transform.position, yaw = pl.transform.eulerAngles.y }
                : (SidGame.HomeSpawn != null ? SidGame.HomeSpawn() : null) ?? g.TownStart();
            talked = letterRead = watered = carUsed = carInfoClosed = false; talks = 0; emotes.Clear();
            world = SidTutorialWorld.Build();
            active = true;                                   // first: the town's walking bounds don't apply out here
            pl.Teleport(SidTutorialWorld.World(SidTutorialWorld.StartSpot), 0);
            SidRoom.Current = null; pl.InInterior = false;
            if (cam)
            {
                // third person, a comfortable distance back, looking up the meadow; nothing of the town within range
                savedFirstPerson = cam.firstPerson; savedDistance = cam.distance;
                cam.firstPerson = false; cam.distance = 4.6f;
                cam.target = pl.transform; cam.mode = SidCamera.CamMode.Follow; cam.yaw = 0; cam.pitch = 14; cam.Snap();
                if (cam.cam) { savedFar = cam.cam.farClipPlane; cam.cam.farClipPlane = 420; }
            }
            var w = SidWorld.I;
            if (w && w.weather) { w.weather.Snap(); w.weather.ApplyLight(LightHour); }
            card = SidTutorialCard.Create(Steps);
            cardWanted = false; card.SetVisible(false);
            yield return new WaitForSecondsRealtime(0.3f);
            g.SetMode(SidGame.GameMode.Play);
            yield return SidHUD.I.Fade(0, 0.9f);
        }

        IEnumerator Exit(bool completed)
        {
            leaving = true;
            var g = SidGame.I;
            if (SidMenu.PauseOpen) SidMenu.HidePause();
            cardWanted = false;
            g.SetMode(SidGame.GameMode.Cutscene);             // (closes any window still open)
            yield return SidHUD.I.Fade(1, 0.6f);
            Teardown();
            if (completed && SidSave.State != null) SidSave.State.SetFlag(DoneFlag);
            bool newcomer = welcomeAfter;
            welcomeAfter = false;
            leaving = false; run = null;
            yield return new WaitForSecondsRealtime(0.25f);
            // the game is online only: there is no town of your own to stay in, so back to the title (QuitToMenu saves,
            // the done flag included) and the Play window, to choose a town
            if (g.Started) g.QuitToMenu();
            yield return null;
            SidOnline.ShowPlay();
            SidOnline.Report(newcomer && completed ? "Welcome to Sidney, " + SidSave.Settings.playerName + "! Now choose a town to move into."
                : completed ? "Tutorial complete! Choose a town to play in."
                : "You left the tutorial. Choose a town to play in.", SidOnline.Problem.None);
            yield return SidHUD.I.Fade(0, 0.9f);
        }

        /// <summary>Back to town (where you were), the meadow gone, the camera and sky as they were.</summary>
        void Teardown()
        {
            if (stepRun != null) StopCoroutine(stepRun);
            stepRun = null;
            SidTutorialChat.Close();
            info = null;
            ClearStep();
            var g = SidGame.I; var cam = SidCamera.I;
            if (g && SidPlayer.I) g.PlaceAt(back);          // (still "active": the meadow's rules hold until you've left it)
            active = false;
            if (SidPlayer.I) SidPlayer.I.Click.HopOver = null;
            world?.Destroy(); world = null;
            card?.Destroy(); card = null;
            if (cam)
            {
                cam.firstPerson = savedFirstPerson; cam.distance = savedDistance > 0 ? savedDistance : 4.2f;
                if (cam.cam && savedFar > 0) cam.cam.farClipPlane = savedFar;
                cam.mode = SidCamera.CamMode.Follow; cam.Snap();
            }
            savedFar = -1;
            var w = SidWorld.I;
            if (w && w.weather && SidSave.State != null) { w.weather.Snap(); w.weather.ApplyLight(SidSave.State.Hours % 24f); }
            step = -1;
        }

        // ================================================================== every frame
        void Update()
        {
            if (!active) return;
            var g = SidGame.I; var pl = SidPlayer.I;
            // joined an online town from the meadow (People & friends): it takes over
            if (SidOnline.InSession && !leaving) { Abandon(); return; }
            if (card != null)
            {
                card.SetVisible(cardWanted && !leaving && !(info && SidWindows.IsTracked(info)));
                card.Dock(SidTutorialChat.IsOpen);
                card.Frame();
            }
            // Enter continues an explanation window
            if (info && SidWindows.IsTracked(info) && (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter))) SidWindows.CloseTop();
            if (!pl || world == null) return;
            // a slip out of the meadow: back to the start of this step
            if (!leaving && !moving && g && g.Mode == SidGame.GameMode.Play && !SidTutorialWorld.Inside(pl.transform.position))
                StartCoroutine(MoveTo(Checkpoint(), 0));
            // the neighbour looks at you when you're near
            var n = world.Neighbour;
            if (n)
            {
                bool near = (n.transform.position - pl.transform.position).sqrMagnitude < 7 * 7;
                var head = pl.body && pl.body.animator && pl.body.animator.isHuman ? pl.body.animator.GetBoneTransform(HumanBodyBones.Head) : null;
                n.lookTarget = near ? (head ? head : pl.transform) : null; n.lookWeight = near ? 0.9f : 0;
            }
        }

        bool Playing => SidGame.I && SidGame.I.Mode == SidGame.GameMode.Play && !moving;
        /// <summary>Playing with point and click (the default) rather than the classic keyboard and mouse controls.</summary>
        static bool Pointing => SidPov.Click;
        static Vector3 Local => SidPlayer.I ? SidTutorialWorld.Local(SidPlayer.I.transform.position) : Vector3.zero;
        static Vector3 Flat(Vector3 v) { v.y = 0; return v; }
        static bool On(Vector3 centre, float half) { var p = Local; return Mathf.Abs(p.x - centre.x) < half && Mathf.Abs(p.z - centre.z) < half; }
        static float Distance(Vector3 centre) => Flat(Local - centre).magnitude;

        void Emoted(int slot) { if (active) emotes.Add(slot); }

        // ================================================================== the steps
        IEnumerator StepBody(int i)
        {
            switch (i)
            {
                case 0: return LookAround();
                case 1: return Walk();
                case 2: return Steer();
                case 3: return GoToHedge();
                case 4: return Jump();
                case 5: return UseThings();
                case 6: return Chat();
                case 7: return Menu();
                case 8: return Emotes();
                default: return Driving();
            }
        }

        void Show(string title, string body, string tip = null)
        {
            card.Show(step + 1, Steps, title, body, tip);
            cardWanted = true;
        }

        IEnumerator Complete(string message)
        {
            card.Done(message);
            yield return new WaitForSecondsRealtime(2.0f);
            stepDone = true;
        }

        /// <summary>Where "Unstuck me" (and a slip out of the meadow) puts you: the start of the current step.</summary>
        Vector3 Checkpoint()
        {
            if (step <= 2) return SidTutorialWorld.StartSpot;
            if (step == 3) return new Vector3(0, 0.05f, 22);
            if (step == 4) return SidTutorialWorld.GateSpot;
            if (step <= 7) return SidTutorialWorld.GreenSpot;
            if (step == 8) return SidTutorialWorld.StageSpot;
            return SidTutorialWorld.LaneSpot;
        }

        IEnumerator MoveTo(Vector3 local, float yaw)
        {
            moving = true;
            var g = SidGame.I;
            g.SetMode(SidGame.GameMode.Cutscene);
            yield return SidHUD.I.Fade(1, 0.35f);
            if (world != null)
            {
                SidPlayer.I.Teleport(SidTutorialWorld.World(local), yaw);
                if (SidCamera.I) { SidCamera.I.yaw = yaw; SidCamera.I.pitch = 14; SidCamera.I.Snap(); }
            }
            yield return new WaitForSecondsRealtime(0.15f);
            g.SetMode(SidGame.GameMode.Play);
            yield return SidHUD.I.Fade(0, 0.45f);
            moving = false;
        }

        IEnumerator Skipped(int i)
        {
            SidTutorialChat.Close();
            if (info && SidWindows.IsTracked(info)) SidWindows.CloseAll();
            info = null;
            // the hedge only opens by jumping the log: skipping past it carries you over
            if ((i == 3 || i == 4) && Local.z < SidTutorialWorld.LogZ) yield return MoveTo(i == 3 ? SidTutorialWorld.GateSpot : SidTutorialWorld.GreenSpot, 0);
        }

        void ClearStep()
        {
            foreach (var o in stepObjects) if (o) Destroy(o);
            stepObjects.Clear();
        }

        // ------------------------------------------------------------ 1. look around
        IEnumerator LookAround()
        {
            bool pointing = Pointing;
            if (pointing)
            {
                Show("Look around", "You see yourself from above, with the meadow all around you. To turn the view, hold down the right mouse button and slide the mouse to the left or right, like turning a map on a table.",
                    "Tip: the two arrow buttons at the bottom right of the screen turn the view too. So do the Q and R keys.");
                SidTutorialCard.Mouse(card.Visual, "hold the right button and slide");
            }
            else
            {
                Show("Look around", "Slide your mouse to turn the camera, just like turning your head. It's how you see where you're going, and spot people and things to do.",
                    "Tip: no need to click. Slide the mouse slowly to the left or right.");
                SidTutorialCard.Mouse(card.Visual, "slide to look around");
            }
            card.ShowVisual();
            card.Tasks("Find the red balloon", "Find the yellow balloon", "Find the blue balloon");
            var found = new bool[world.Balloons.Count];
            float started = Time.unscaledTime; bool hinted = false;
            while (found.Any(f => !f))
            {
                var cam = SidCamera.I ? SidCamera.I.transform : null;
                if (Playing && cam)
                    for (int i = 0; i < found.Length; i++)
                    {
                        var b = world.Balloons[i];
                        if (found[i] || !b) continue;
                        // (seen from above, a balloon is found when the view is turned towards it from where you stand)
                        var to = b.position - (pointing && SidPlayer.I ? SidPlayer.I.transform.position : cam.position);
                        if (Vector3.Angle(Flat(cam.forward), Flat(to)) < 20 && to.magnitude < 30)
                        { found[i] = true; card.Tick(i); StartCoroutine(Pop(b)); }
                    }
                if (!hinted && Time.unscaledTime - started > 40)
                {
                    hinted = true;
                    card.SetTip(pointing ? "Tip: keep the right mouse button down and slide slowly all the way round. The arrow buttons at the bottom right, and the Q and R keys, turn the view too."
                        : "Tip: the red balloon is to your left, the blue one to your right and the yellow one behind you. The Q and R keys turn the camera too.");
                }
                yield return null;
            }
            yield return Complete("Well done! You looked all around.");
        }

        IEnumerator Pop(Transform b)
        {
            SidAudio.Play("pop", 0.6f, true);
            var bob = b.GetComponent<SidTutorialBob>(); if (bob) bob.enabled = false;
            Vector3 s0 = b.localScale;
            for (float t = 0; t < 0.12f && b; t += Time.unscaledDeltaTime) { b.localScale = s0 * (1 + t / 0.12f * 0.35f); yield return null; }
            for (float t = 0; t < 0.12f && b; t += Time.unscaledDeltaTime) { b.localScale = s0 * 1.35f * (1 - t / 0.12f); yield return null; }
            if (b) b.gameObject.SetActive(false);
        }

        // ------------------------------------------------------------ 2. walk
        IEnumerator Walk()
        {
            if (Pointing) { yield return WalkByClicking(); yield break; }
            Show("Walk with W, A, S and D", "These four letter keys walk you around. W walks forward, S walks back, A goes to the left and D to the right. Press each one to try it.",
                "Tip: the arrow keys work too. Holding Shift as well makes you jog.");
            var keys = SidTutorialCard.Wasd(card.Visual); card.ShowVisual();
            card.Tasks("W  walks forward", "A  walks to the left", "S  walks back", "D  walks to the right", "Walk a few steps");
            var pressed = new bool[4];
            float walked = 0; var last = Local;
            while (!(pressed.All(p => p) && walked >= 6))
            {
                var now = Local;
                if (Playing)
                {
                    float v = Input.GetAxisRaw("Vertical"), h = Input.GetAxisRaw("Horizontal");
                    if (SidPlayer.TestInput.sqrMagnitude > 0.0001f) { v = SidPlayer.TestInput.z; h = SidPlayer.TestInput.x; }
                    int k = v > 0.5f ? 0 : h < -0.5f ? 1 : v < -0.5f ? 2 : h > 0.5f ? 3 : -1;
                    if (k >= 0 && !pressed[k]) { pressed[k] = true; SidTutorialCard.Light(keys[k], true); card.Tick(k); }
                    walked += Flat(now - last).magnitude;
                }
                last = now;
                if (walked >= 6) card.Tick(4);
                yield return null;
            }
            yield return Complete("Lovely walking!");
        }

        /// <summary>Step 2 with point and click: click on the ground, three times, and walk a little way.</summary>
        IEnumerator WalkByClicking()
        {
            Show("Walk by clicking", "To walk somewhere, point at the ground there with the mouse and click the left button. A ring shows where you're going, and you walk there by yourself, round anything in the way.",
                "Tip: keep the button held down and you keep walking after the pointer. A double click hurries.");
            SidTutorialCard.Mouse(card.Visual, "click where you want to go"); card.ShowVisual();
            card.Tasks("Click on the grass to walk there", "Click somewhere else", "And once more", "Walk a few steps");
            int trips = 0; float walked = 0; var last = Local; Vector3 lastGoal = Vector3.one * 9999; bool was = false;
            while (!(trips >= 3 && walked >= 6))
            {
                var now = Local; var mover = SidPlayer.I.Click;
                if (Playing)
                {
                    // a new place to go, a step or more from the last one (holding the button down counts as it leads you on)
                    if (mover.Active && (!was || Flat(mover.Goal - lastGoal).magnitude > 1.5f))
                    {
                        lastGoal = mover.Goal;
                        if (trips < 3) card.Tick(trips);
                        trips++;
                    }
                    was = mover.Active;
                    walked += Flat(now - last).magnitude;
                }
                last = now;
                if (walked >= 6) card.Tick(3);
                yield return null;
            }
            yield return Complete("Lovely walking!");
        }

        // ------------------------------------------------------------ 3. walk and steer
        IEnumerator Steer()
        {
            if (Pointing)
            {
                Show("Walk through the arches", "Now a little walk. Click on the green glow under a flower arch and you walk through it. Go through all three, in order: 1, 2, then 3.",
                    "Tip: the arch to walk through next has a green glow under it. Can't see it? Turn the view with the right mouse button.");
                SidTutorialCard.Mouse(card.Visual, "click on the green glow");
            }
            else
            {
                Show("Walk and look together", "Now both at once: hold W to walk, and slide the mouse to steer, like turning a steering wheel. Walk through the three flower arches, in order: 1, 2, then 3.",
                    "Tip: the arch to walk through next has a green glow under it.");
                SidTutorialCard.KeyRow(card.Visual, "hold to walk", "W");
                SidTutorialCard.Mouse(card.Visual, "slide to steer");
            }
            card.ShowVisual();
            card.Tasks("Walk through arch 1", "Walk through arch 2", "Walk through arch 3");
            for (int i = 0; i < SidTutorialWorld.ArchSpots.Length; i++)
            {
                var spot = SidTutorialWorld.ArchSpots[i];
                var pad = world.Pad("Arch glow", spot, 1.0f); stepObjects.Add(pad);
                // (point and click: a click anywhere on the glow walks onto it, so the whole of it counts)
                while (!(Playing && (Distance(spot) < 1.0f || (Pointing && On(spot, 1.1f))))) yield return null;
                card.Tick(i);
                Destroy(pad);
            }
            yield return Complete("Perfect! You're steering like a natural.");
        }

        // ------------------------------------------------------------ 4. walk to the next stop
        IEnumerator GoToHedge()
        {
            if (Pointing)
                Show("Walk to the next stop", "In Sidney you'll often walk from one place to another. Follow the stepping stones to the glowing green square by the hedge, under the big green arrow: click on it, or on the path along the way.",
                    "Tip: lost the arrow? Turn the view with the right mouse button, or roll the mouse wheel towards you to see more of the meadow.");
            else
                Show("Walk to the next stop", "In Sidney you'll often walk from one place to another. Follow the stepping stones to the glowing green square by the hedge, under the big green arrow.",
                    "Tip: hold W and steer with the mouse. Lost the arrow? Slide the mouse to look around for it.");
            stepObjects.Add(world.Beacon("Hedge spot", SidTutorialWorld.GatePad, 1.4f));
            card.Tasks("Walk to the green square");
            while (!(Playing && On(SidTutorialWorld.GatePad, 1.4f)))
            {
                card.SetTask(0, "Walk to the green square  ·  " + Mathf.Max(1, Mathf.CeilToInt(Distance(SidTutorialWorld.GatePad))) + " m to go");
                yield return null;
            }
            card.SetTask(0, "Walk to the green square");
            card.Tick(0);
            yield return Complete("You made it!");
        }

        // ------------------------------------------------------------ 5. jump
        IEnumerator Jump()
        {
            bool pointing = Pointing;
            var pl = SidPlayer.I;
            if (pointing)
            {
                // nothing in town needs a jump when you walk by clicking; here the log is hopped by clicking past it
                Show("Jump with the Space bar", "The long key at the bottom of your keyboard is the Space bar. Press it to jump, just for fun. Then click on the grass on the far side of the log: you hop over it by yourself.",
                    "Tip: the log lies in the gap in the hedge. Click a few steps beyond it.");
                pl.Click.HopOver = world.Log;
            }
            else
                Show("Jump with the Space bar", "The long key at the bottom of your keyboard is the Space bar. Press it to jump. Try a little jump first, then hop over the log in the hedge.",
                    "Tip: walk towards the log, and press Space just before you reach it.");
            SidTutorialCard.KeyRow(card.Visual, "jump", "Space"); card.ShowVisual();
            card.Tasks("Press Space to jump", pointing ? "Click beyond the log to hop over it" : "Hop over the log");
            bool jumped = false; float started = Time.unscaledTime; bool hinted = false;
            while (true)
            {
                if (!jumped && pl.Airborne) { jumped = true; card.Tick(0); }
                if (Local.z > SidTutorialWorld.LogZ + 0.7f)
                {
                    if (!jumped) card.Tick(0);
                    card.Tick(1);
                    break;
                }
                if (!hinted && Time.unscaledTime - started > 45)
                {
                    hinted = true;
                    card.SetTip(pointing ? "Tip: click on the grass a few steps past the log, and you walk up to it and hop over. Esc, then Skip this step, carries you over too."
                        : "Tip: hold W to walk straight at the log, and tap Space when you're right in front of it. Esc, then Skip this step, carries you over too.");
                }
                yield return null;
            }
            pl.Click.HopOver = null;
            yield return Complete("Hop! Well jumped.");
        }

        // ------------------------------------------------------------ 6. use things with E
        IEnumerator UseThings()
        {
            bool pointing = Pointing;
            if (pointing)
            {
                Show("Click things to use them", "All over Sidney you use things by clicking on them: talk to neighbours, sit on benches, open your mailbox, shop at counters and more. Point at something and a little label says what a click will do. Click, and you walk over and do it.",
                    "Tip: click on each thing with a green E over it. Close to one, the bubble at the bottom of the screen can be clicked too (or press the E key).");
                SidTutorialCard.Mouse(card.Visual, "click on a person or a thing");
            }
            else
            {
                Show("Press E to use things", "All over Sidney you use things with the E key: talk to neighbours, sit on benches, open your mailbox, shop at counters and more. When you're close to something, a little bubble at the bottom of the screen shows what E will do.",
                    "Tip: walk up to each green E and press the E key.");
                SidTutorialCard.KeyRow(card.Visual, "talk, sit, open, use", "E");
            }
            card.ShowVisual();
            card.Tasks("Say hello to " + world.NeighbourName, "Sit on the bench", "Open the mailbox", "Water the flowers");
            if (world.Neighbour) { world.Neighbour.Do(SidCharacter.Action.Wave); SidHUD.I?.Bark(world.Neighbour.transform, "Hello there! Come and say hi!", 4); }
            bool sat = false;
            while (!(card.IsTicked(0) && card.IsTicked(1) && card.IsTicked(2) && card.IsTicked(3)))
            {
                if (talked && card.Tick(0)) world.Done(world.NeighbourSpot);
                if (!sat && SidPlayer.I.SeatedOn && SidPlayer.I.SeatedOn == world.BenchSeat)
                {
                    sat = true; card.Tick(1); world.Done(world.BenchSeat);
                    SidHUD.I?.Toast(pointing ? "To stand up again, click where you'd like to go." : "To stand up again, press E, or just start walking.", SidUI.Sage, 5);
                }
                if (letterRead && card.Tick(2)) world.Done(world.Mailbox);
                if (watered && card.Tick(3)) world.Done(world.FlowerBox);
                yield return null;
            }
            yield return Complete(pointing ? "Wonderful! A click is all it takes." : "Wonderful! E is the key you'll use the most.");
        }

        void Use(SidInteractable t)
        {
            if (!active || world == null || !t) return;
            switch (t.id)
            {
                case "neighbour": Talk(); break;
                case "mailbox": Letter(); break;
                case "flowers": StartCoroutine(Water()); break;
                case "car":
                    if (step < 9) SidHUD.I?.Toast("This is the last stop of the tutorial. We'll come back to the car at the very end!", SidUI.Sea, 4);
                    else DrivingInfo();
                    break;
            }
        }

        void Talk()
        {
            var n = world.Neighbour; var pl = SidPlayer.I;
            string me = SidSave.Settings.playerName;
            string[] lines =
            {
                "Hello, " + me + "! I'm " + world.NeighbourName + (Pointing ? ". In Sidney, you click on neighbours like me to have a chat." : ". In Sidney, you press E to chat with neighbours like me."),
                "Neighbours love a chat. The more you talk, the better friends you become!",
                "Have a lovely time in Sidney, " + me + "!",
            };
            var spot = world.NeighbourSpot ? world.NeighbourSpot.transform.parent : null;
            if (n)
            {
                var to = Flat(pl.transform.position - n.transform.position);
                if (to.sqrMagnitude > 0.01f) n.transform.rotation = Quaternion.LookRotation(to);
                n.Do(SidCharacter.Action.Wave);
            }
            SidHUD.I?.Bark(n ? n.transform : spot ? spot : pl.transform, lines[Mathf.Min(talks, lines.Length - 1)], 6);
            SidAudio.Play("voice_" + (talks % 3), 0.5f, true);
            talks++;
            talked = true;
        }

        void Letter()
        {
            string me = SidSave.Settings.playerName;
            info = SidTutorialCard.Info("A letter for you", "From the mailbox", c =>
            {
                var paper = SidUI.Panel(c, SidUI.Hex("#FFFBF1"), SidUI.RoundLg, "Letter"); ((RectTransform)paper.transform).Size(0, 330);
                var o = paper.gameObject.AddComponent<Outline>(); o.effectColor = new Color(0.72f, 0.6f, 0.45f, 0.4f); o.effectDistance = new Vector2(2, -2);
                var t = SidUI.Label(paper.transform, "Dear " + me + ",\n\nWelcome to Sidney! In town, your very own mailbox is where letters, news and little surprises arrive. " + (Pointing ? "Click on it, just like this." : "Walk up to it and press E, just like this.") + "\n\nWith love,\nyour neighbours by the sea", 31, SidUI.Hand, SidUI.Hex("#5A3E2E"), TextAnchor.UpperLeft);
                t.rectTransform.Fill(28);
                SidTutorialCard.Para(c, "To close a window like this one, click the green button, or press Esc.", 23, SidUI.InkSoft);
            }, "Close the letter", () => { letterRead = true; info = null; }, 1000, 760);
            SidAudio.Play("paper", 0.6f, true);
        }

        IEnumerator Water()
        {
            var pl = SidPlayer.I;
            pl.body?.Do(SidCharacter.Action.Interact);
            SidAudio.Play("pour", 0.6f, true);
            if (world.FlowerBox) SidHUD.I?.Bark(world.FlowerBox.transform, "The sweet peas perk right up!", 3.5f);
            watered = true;
            var blooms = world.Blooms.ToList();
            for (float t = 0; t <= 1.2f; t += Time.unscaledDeltaTime)
            {
                float k = Mathf.SmoothStep(0.45f, 1f, t / 1.2f);
                foreach (var b in blooms) if (b) b.localScale = Vector3.one * k;
                yield return null;
            }
        }

        // ------------------------------------------------------------ 7. chat
        IEnumerator Chat()
        {
            Show("Chat with T", "In an online town you can write messages to everyone around you. Press T to open the chat box, type a friendly hello, and press Enter to send it.",
                "This is only practice: nobody else can see it.");
            SidTutorialCard.KeyRow(card.Visual, "open the chat", "T");
            SidTutorialCard.KeyRow(card.Visual, "send your message", "Enter");
            SidTutorialCard.KeyRow(card.Visual, "close the chat", "Esc");
            card.ShowVisual();
            card.Tasks("Press T to open the chat", "Type a message and press Enter", "Press Esc to close the chat");
            bool opened = false, sent = false;
            while (true)
            {
                bool open = SidTutorialChat.IsOpen;
                if (open && !opened) { opened = true; card.Tick(0); }
                if (open && !sent && SidTutorialChat.Sent > 0) { sent = true; card.Tick(1); }
                if (!open && opened)
                {
                    if (sent) { card.Tick(2); break; }
                    card.SetTip("The chat closed before a message was sent. Press T to open it again.");
                    opened = false;
                }
                yield return null;
            }
            yield return Complete("Nicely done! That's how you chat with friends.");
        }

        // ------------------------------------------------------------ 8. the game menu
        IEnumerator Menu()
        {
            Show("The game menu: Esc", "The Esc key is in the top-left corner of your keyboard. It opens the game menu, and it also closes windows, like the chat did. Press Esc now.");
            SidTutorialCard.KeyRow(card.Visual, "open or close the menu", "Esc"); card.ShowVisual();
            card.Tasks("Press Esc to open the menu", "Press Esc again (or Resume) to close it");
            while (!SidMenu.PauseOpen) yield return null;
            card.Tick(0);
            card.SetTitle("This is the game menu");
            card.SetBody("From here you can:\n–  Resume: back to playing\n–  Unstuck me: if you ever get stuck, this takes you home\n–  Settings: sound, graphics, controls and text size\n–  Exit Game: back to the title, or close the game\nThe arrow keys and Enter work here too.");
            card.SetTip("When you've had a look, press Esc again (or click Resume) to come back.");
            while (SidMenu.PauseOpen) yield return null;
            card.Tick(1);
            card.SetTitle("The game menu: Esc");
            card.SetBody("Whenever you're unsure, Esc is your way back: it closes what's open, and opens the menu.");
            card.SetTip(null);
            yield return Complete("Great! Esc is always your way back.");
        }

        // ------------------------------------------------------------ 9. emotes
        IEnumerator Emotes()
        {
            Show("Emotes: wave and dance", "Emotes are little gestures for saying hello and having fun with friends. First, walk up onto the little stage.");
            var beacon = world.Beacon("Stage spot", SidTutorialWorld.StageCentre + Vector3.up * 0.15f, 1.5f); stepObjects.Add(beacon);   // (on the deck)
            card.Tasks("Walk onto the stage");
            while (!(Playing && On(SidTutorialWorld.StageCentre, 2.3f))) yield return null;
            card.Tick(0);
            Destroy(beacon);
            yield return new WaitForSecondsRealtime(0.6f);
            Show("Emotes: wave and dance", "Stand still, then press the number keys along the top of your keyboard, one at a time:",
                "Tip: press a dance key again, or just walk, to stop dancing.");
            var row = SidUI.HStack(card.Visual, 10, 0, TextAnchor.MiddleCenter);
            var keys = new Image[SidControls.EmoteNames.Length];
            for (int i = 0; i < keys.Length; i++) keys[i] = SidTutorialCard.Key(row, (i + 1).ToString(), 66, 62, 30);
            card.ShowVisual();
            var names = new[] { "1  Wave hello", "2  Hold out your hand for a handshake", "3  Dance", "4  Groove", "5  Disco" };
            card.Tasks(names.Take(keys.Length).ToArray());
            emotes.Clear();
            while (true)
            {
                foreach (var e in emotes) if (e >= 1 && e <= keys.Length && card.Tick(e - 1)) SidTutorialCard.Light(keys[e - 1], true);
                if (Enumerable.Range(0, keys.Length).All(card.IsTicked)) break;
                yield return null;
            }
            yield return Complete("Brilliant moves!");
        }

        // ------------------------------------------------------------ 10. driving
        IEnumerator Driving()
        {
            if (Pointing)
            {
                Show("Driving in Sidney", "In Sidney you have your own car to drive around town. Click on the driver's door, where the green E is: you walk over and open it.");
                SidTutorialCard.Mouse(card.Visual, "click on the driver's door"); card.ShowVisual();
                card.Tasks("Walk to the car", "Click on the driver's door");
            }
            else
            {
                Show("Driving in Sidney", "In Sidney you have your own car to drive around town. Walk over to the car, then press E at the driver's door, where the green E is.");
                SidTutorialCard.KeyRow(card.Visual, "at the door: get in", "E"); card.ShowVisual();
                card.Tasks("Walk to the car", "Press E at the driver's door");
            }
            var door = SidTutorialWorld.Local(world.CarDoor); door.y = 0;
            var pad = world.Pad("Car door spot", door, 0.9f); stepObjects.Add(pad);
            carUsed = carInfoClosed = false;
            while (!(Playing && Distance(door) < 2.4f) && !carUsed) yield return null;
            card.Tick(0);
            while (!carInfoClosed) yield return null;
            card.Tick(1);
            world.Done(world.Car);
            yield return Complete("You're ready for the road!");
        }

        void DrivingInfo()
        {
            if (info && SidWindows.IsTracked(info)) return;
            carUsed = true;
            SidAudio.Play("car_door", 0.6f, true);
            info = SidTutorialCard.Info("Driving your car", "Your own car waits outside your home in Sidney", c =>
            {
                SidTutorialCard.Para(c, Pointing ? "Click on the driver's door to get in. Driving is done with the keyboard:" : "Walk up to the driver's door and press E to get in. Then:", 26);
                SidTutorialCard.Explain(c, "drive forward", "W");
                SidTutorialCard.Explain(c, "slow down, and reverse", "S");
                SidTutorialCard.Explain(c, "steer left and right", "A", "D");
                SidTutorialCard.Explain(c, "brake", "Space");
                SidTutorialCard.Explain(c, "sound the horn", "H");
                SidTutorialCard.Explain(c, "get out, once the car has stopped", "E");
                SidTutorialCard.Para(c, (Pointing ? "No car nearby? Click on a taxi stand in town: a taxi takes you wherever you choose." : "No car nearby? Walk to a taxi stand in town and press E: a taxi takes you wherever you choose.") + " (This practice car stays parked, so you can try the real one in town.)", 23, SidUI.InkSoft);
            }, "Got it!", () => { carInfoClosed = true; info = null; }, 1080, 890);
        }

        // ------------------------------------------------------------ the welcome and the farewell
        IEnumerator Intro()
        {
            bool closed = false;
            string me = SidSave.Settings.playerName;
            cardWanted = false;
            info = SidTutorialCard.Info("Welcome to the practice meadow", "A quiet place to learn, at your own pace", c =>
            {
                SidTutorialCard.Para(c, "Hello, " + me + "! This meadow is just for you. Nothing can go wrong here, and there's no rush.", 28);
                SidTutorialCard.Para(c, "A guide card in the top-left corner of your screen shows what to do, one small step at a time. Each little task ticks itself off when you've done it.", 27);
                SidTutorialCard.Para(c, "There are 10 short steps. If you'd like to skip one, or leave, press the Esc key to open the menu.", 27);
            }, "Let's begin", () => { closed = true; info = null; }, 1040, 660);
            while (!closed && active) yield return null;
        }

        IEnumerator Farewell()
        {
            bool closed = false;
            cardWanted = false;
            SidAudio.Play(SidAudio.Done, 0.5f, true);
            info = SidTutorialCard.Info("You did it, " + SidSave.Settings.playerName + "!", "Everything you need to enjoy Sidney Harbour", c =>
            {
                var cols = SidUI.HStack(c, 30, 0, TextAnchor.UpperLeft); cols.Size(0, 330);
                var left = SidUI.VStack(cols, 12); left.Flex(1);
                var right = SidUI.VStack(cols, 12); right.Flex(1);
                if (Pointing)
                {
                    SidTutorialCard.Explain(left, "walk there", "Click");
                    SidTutorialCard.Explain(left, "use, talk, sit: click on it", "Click");
                    SidTutorialCard.Explain(left, "turn the view", "Right-drag");
                    SidTutorialCard.Explain(left, "town overview", "C");
                }
                else
                {
                    SidTutorialCard.Explain(left, "look around", "Mouse");
                    SidTutorialCard.Explain(left, "walk", "W A S D");
                    SidTutorialCard.Explain(left, "jump", "Space");
                    SidTutorialCard.Explain(left, "use, talk, sit", "E");
                }
                SidTutorialCard.Explain(right, "chat", "T");
                SidTutorialCard.Explain(right, "the menu, or back", "Esc");
                SidTutorialCard.Explain(right, "wave and dance", "1 – 5");
                SidTutorialCard.Explain(right, "the town map", "M");
                SidTutorialCard.Para(c, "Every key is in the menu any time: press Esc, then Controls. And you can play this tutorial again from the menu whenever you like.", 24, SidUI.InkSoft);
            }, "Choose a town", () => { closed = true; info = null; }, 1240, 800);
            while (!closed && active) yield return null;
        }
    }
}
