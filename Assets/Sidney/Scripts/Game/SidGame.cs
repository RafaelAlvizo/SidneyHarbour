using System.Collections;
using System.Linq;
using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>Top-level flow: menus -> play; modes and cursor; interaction dispatch; sleep.</summary>
    public class SidGame : MonoBehaviour
    {
        public static SidGame I;
        /// <summary>Photo: photo mode (SidPhotoMode) — the camera is free, the player stands still, the world carries on.
        /// Overview: the Town Overview camera view (SidTownOverview) — the same, with the HUD still up.</summary>
        public enum GameMode { Menu, Play, Dialogue, Window, Phone, Minigame, Decorate, Paused, Cutscene, Photo, Overview }
        public GameMode Mode { get; private set; } = GameMode.Menu;
        public GameObject easelPrefab;
        public SidPlayer player;
        // Solo time stands still while decorating and reading windows; it runs on while you take photos (the light changes
        // as it would in play).  Online the town clock (SidNetPlayerClock) runs whatever you are doing, and this is only
        // used while it isn't there.  The clock waits during Summer’s tour.
        public bool ClockShouldRun => (Mode == GameMode.Play || Mode == GameMode.Phone || Mode == GameMode.Photo || Mode == GameMode.Overview || inBed) && !SidTutorial.Active && !SidSlideTour.Busy;
        /// <summary>Online: the local player is in bed, waiting for everyone else in town to fall asleep too.</summary>
        public bool InBed => inBed;
        bool inBed, wakeUp, morningCame; int morningDay; float morningMinutes; GameObject bedCard;
        GameMode before;
        bool started, beginning;
        int modeChangedFrame = -1;
        internal bool CanUseGameplayInput => started && Mode == GameMode.Play && Time.frameCount != modeChangedFrame;
        /// <summary>A game is running (false on the title screen and while a new game is fading in).</summary>
        public bool Started => started;
        /// <summary>A game is running or on its way in (NewGame / Continue was accepted).</summary>
        public bool Starting => started || beginning;

        // ---- Update 2.0 extension points (so new systems don't each have to patch this file) ----
        /// <summary>Extra interaction handlers by kind (Plot, Decorate...).  Checked before the built-in switch.</summary>
        public static readonly System.Collections.Generic.Dictionary<SidKind, System.Action<SidInteractable>> Handlers = new System.Collections.Generic.Dictionary<SidKind, System.Action<SidInteractable>>();
        /// <summary>Esc handlers, newest last; the first one (from the end) that returns true consumes the key.</summary>
        public static readonly System.Collections.Generic.List<System.Func<bool>> EscapeHandlers = new System.Collections.Generic.List<System.Func<bool>>();
        /// <summary>Raised in Begin after furniture/garden are loaded and before the player is placed (arg: fresh game).</summary>
        public static event System.Action<bool> OnBegin;
        /// <summary>Raised whenever the mode changes (old, new).</summary>
        public static event System.Action<GameMode, GameMode> OnModeChanged;
        /// <summary>Where "home" is for respawning (new game, reset, missing position).  Null = Bevan Avenue, by the corner lot.</summary>
        public static System.Func<SidSpawn?> HomeSpawn;
        /// <summary>Where you wake up after sleeping (normally the bed you used).  Null = home, as for HomeSpawn.</summary>
        public static System.Func<SidSpawn?> BedSpawn;

        void Awake()
        {
            I = this;
            SidSave.LoadSettings();
            if (!Application.isEditor && !Application.isBatchMode)
                display.Initialize(System.Environment.GetCommandLineArgs().Contains("-screen-fullscreen"));
            SidUI.Init();
            SidAudio.Ensure();
            ApplySettings();
        }

        void Start()
        {
            if (!player) player = SidPlayer.I;
            SidShots.Boot();
            SidAccount.Boot();                                   // signs a remembered account back in (automated runs skip accounts)
            SidLiveLink.Boot(); SidAdminTest.Boot();             // the Harbour Office link (idempotent: also booted on scene load)
            if (System.Environment.GetCommandLineArgs().Contains("-sidneyAutoplay")) { NewGame("Alex", new SidLook { modelId = SidLooks.DefaultModel }); return; }
            SidMenu.ShowMain();
        }

        public void SetMode(GameMode m)
        {
            var old = Mode;
            SidWindows.PrepareMode(old, m);
            Mode = m;
            if (old != m) modeChangedFrame = Time.frameCount;
            SidMenu.SyncMode(m);
            SidPhone.SyncMode(m);
            SidDialogue.SyncMode(m);
            // the cursor is locked away only while playing with the classic controls; point and click keeps it (SidPov)
            SidPov.ApplyCursor(m);
            if (SidHUD.I) SidHUD.I.SetVisible(m == GameMode.Play || m == GameMode.Decorate || m == GameMode.Overview);
            if (SidCamera.I && m == GameMode.Play) SidCamera.I.mode = SidCamera.CamMode.Follow;
            if (old != m) OnModeChanged?.Invoke(old, m);
        }

        /// <summary>Put the player somewhere, loading the room it is in (or leaving rooms for the street).</summary>
        public void PlaceAt(SidSpawn at) => PlaceAt(at, at.interior || at.room, 14);

        void PlaceAt(SidSpawn at, bool interior, float exteriorPitch)
        {
            var room = at.room;
            bool streetExit = !interior && !room && !at.teleport && (player.InInterior || SidRoom.Current);
            if (streetExit)
            {
                var direction = Quaternion.Euler(0, at.yaw, 0) * Vector3.forward;
                // Use the exterior entrance to tell which side of the facade opens onto the pavement.
                var entrance = SidInteractable.All.Where(it => it && it.kind == SidKind.Door && it.interior && it.target &&
                    SidRoom.Of(it.target) == SidRoom.Current && !SidRoom.Of(it.transform))
                    .OrderBy(it => (it.transform.position - at.pos).sqrMagnitude).FirstOrDefault();
                if (entrance)
                {
                    var outward = Vector3.ProjectOnPlane(at.pos - entrance.transform.position, Vector3.up);
                    if (outward.sqrMagnitude > .04f && outward.sqrMagnitude < 100) direction = outward.normalized;
                }
                var wanted = at.pos + direction * .95f;
                if (UnityEngine.AI.NavMesh.SamplePosition(wanted, out var pavement, 1.2f, UnityEngine.AI.NavMesh.AllAreas) &&
                    Mathf.Abs(pavement.position.y - at.pos.y) < .85f)
                    wanted = pavement.position;
                at.pos = SidHousing.SafeSpot(wanted, direction, at.pos.y);
                at.yaw = Quaternion.LookRotation(direction).eulerAngles.y;
            }
            player.Teleport(at.pos, at.yaw, room);
            if (room) room.Load();                          // rooms are only loaded while you're in them
            SidRoom.Current = room;
            player.InInterior = interior;
            if (SidCamera.I)
            {
                if (streetExit) SidCamera.I.FrameStreetExit(player, at.yaw);
                else
                {
                    SidCamera.I.target = player.transform; SidCamera.I.yaw = at.yaw;
                    SidCamera.I.pitch = interior ? 22 : exteriorPitch; SidCamera.I.Snap();
                }
            }
        }
        /// <summary>The pavement on Bevan Avenue in front of the old cottage mailbox, facing the corner lot: where a new
        /// life starts, where you go back to before you have a house, and where every online town visit begins
        /// (a new server never resumes your solo save's last footsteps).</summary>
        public SidSpawn TownStart(float lift = 0.05f) => BevanPath(lift);
        SidSpawn BevanPath(float lift)
        {
            var w = SidWorld.I;
            var mail = w.Poi("home_spot", "mailbox");
            Vector3 p = mail != null ? mail.V3("pos") + new Vector3(0, lift, 2.2f) : w.homeDoor;
            return new SidSpawn { pos = p, yaw = w.homeYaw + 180 };
        }
        public void Push(GameMode m) { before = Mode; SetMode(m); }
        public void Pop() { SetMode(GameMode.Play); }
        public void Resume() => SetMode(GameMode.Play);

        public static void ApplySettings()
        {
            var s = SidSave.Settings;
            SidUI.Scale = s.textScale;
            // v0.10: capped frame rate with v-sync (the game used to run uncapped and heat the machine up),
            // shorter shadow range (the four cascades get sharper for it), detail LODs scaled by quality
            if (s.fps != 30 && s.fps != 60) s.fps = 60;
            // v-sync when the monitor divides evenly into the cap (60 Hz, 120 Hz...), otherwise (144 Hz...) a frame limiter
            double hz = Screen.currentResolution.refreshRateRatio.value; if (hz < 30) hz = 60;
            int n = Mathf.RoundToInt((float)(hz / s.fps));
            if (n >= 1 && n <= 4 && Mathf.Abs((float)(hz / n) - s.fps) < 2f) { QualitySettings.vSyncCount = n; Application.targetFrameRate = -1; }
            else { QualitySettings.vSyncCount = 0; Application.targetFrameRate = s.fps; }
            // automated benchmarks only: measure the real frame cost instead of the cap
            if (System.Environment.GetCommandLineArgs().Contains("-sidneyUncapped")) { QualitySettings.vSyncCount = 0; Application.targetFrameRate = -1; }
            QualitySettings.shadowDistance = s.quality == 0 ? 50 : s.quality == 1 ? 80 : 110;
            QualitySettings.shadowCascades = s.quality == 0 ? 2 : 4;
            QualitySettings.shadowResolution = s.quality == 0 ? ShadowResolution.Medium : s.quality == 1 ? ShadowResolution.High : ShadowResolution.VeryHigh;
            QualitySettings.lodBias = s.quality == 0 ? 0.6f : s.quality == 1 ? 0.9f : 1.25f;
            QualitySettings.pixelLightCount = s.quality == 0 ? 2 : 4;
            // night lighting: real street-lamp lights at once (every lamp's glass glows whatever the setting)
            SidneyDayCycle.LightBudget = s.quality == 0 ? 16 : s.quality == 1 ? 26 : 34;
            QualitySettings.skinWeights = s.quality == 0 ? SkinWeights.TwoBones : SkinWeights.FourBones;
            AudioListener.volume = 1;
            SidAudio.ApplySettings();
            SidVoiceSpeaker.ApplySettings();
            if (SidCamera.I) SidCamera.I.firstPerson = s.firstPerson && !SidPov.Click;      // (players have no first person: SidPov)
        }

        // ------------------------------------------------------------ start
        public void NewGame(string name, SidLook look)
        {
            if (beginning || started) return;                 // double-clicked Begin
            if (!SidAccount.CanPlay) { Debug.LogWarning("account: sign in to play"); return; }
            if (!SidModeration.AllowPlay()) return;           // a ban, a timeout or maintenance (the card says which)
            SidSave.NewGame(name, look);
            SidSave.SaveSettings();
            StartCoroutine(Begin(true));
        }
        public void Continue()
        {
            if (beginning || started) return;
            if (!SidAccount.CanPlay) { Debug.LogWarning("account: sign in to play"); return; }
            if (!SidModeration.AllowPlay()) return;
            if (!SidSave.Load())
            {
                // never silently overwrite progress we could not read: keep a copy beside the new save
                if (SidSave.HasSave) SidSave.QuarantineUnreadable();
                NewGame(SidSave.Settings.playerName, new SidLook());
                return;
            }
            StartCoroutine(Begin(false));
        }

        IEnumerator Begin(bool fresh)
        {
            beginning = true;
            SidHUD.Create();
            if (SidTownLoading.Visible) yield return null;
            else yield return SidHUD.I.Fade(1, 0.6f);
            SidMenu.HideAll();
            var w = SidWorld.I; var s = SidSave.State;
            if (SidWorld.UsesSidneyTime) s.daysInSidney = s.DaysInSidney;
            // spread heavy startup across frames so the fade doesn't hitch on one blocked frame
            SidHome.LoadFurniture();
            yield return null;
            SidGarden.Spawn();
            yield return null;
            if (!SidOnline.InSession) SidBeachCrab.Refresh(false, 0, true);
            try { OnBegin?.Invoke(fresh); } catch (System.Exception e) { Debug.LogException(e); }
            yield return null;
            // the persistent Player root wears the saved look (Alex for new lives and pre-wardrobe saves)
            if (!player.SetModel(SidLooks.ModelId(s.look), false))
            {
                // a missing or obsolete look never stops play: the look the save wore before, else Alex
                string back = !string.IsNullOrEmpty(s.look.legacyModel) && s.look.legacyModel != s.look.modelId && player.SetModel(s.look.legacyModel, false) ? s.look.legacyModel : SidLooks.DefaultModel;
                player.SetModel(back, false); s.look.modelId = back;
                if (!fresh) SidHUD.I.Toast("Your saved outfit couldn't be found, so you're back in Alex's hoodie.", SidUI.Sea, 5);
            }
            if (SidAppearance.IsKey(player.ModelId)) s.look.modelId = player.ModelId;      // (a repaired key is the one that is kept)
            SidSave.Settings.modelId = player.ModelId;          // the title screen shows whoever you last played as
            SidNet.LookChanged();                               // (co-op: friends see the saved outfit, not the title default)
            yield return null;
            bool arrivingAtHouse = SidOnline.InSession && SidHousing.I && SidHousing.I.Ready;
            if (!arrivingAtHouse) PlaceAt(HomeSpawn?.Invoke() ?? TownStart());
            // only the Harbour Office chooses the weather now: players follow the forecast (automated runs keep their choice)
            if (fresh) w.StartDay(); else w.SetWeatherChoice(SidAccount.Automated ? s.weatherChoice : 0, false);
            if (SidVehicle.Player) SidVehicle.Player.ParkAtHome();
            if (SidMenuStage.I) SidMenuStage.I.Hide();
            foreach (var n in SidNPC.All) n.SendMessage("Start", SendMessageOptions.DontRequireReceiver);
            SidCamera.I.target = player.transform;
            started = true; beginning = false;
            w.SyncSidneyClock();
            // a first arrival: Summer's welcome fills the screen before the home and the character are chosen
            // (Play tutorial on the title screen has shown it already).  Exit goes back to the title.
            if (!SidTutorial.Pending && !SidSlideTour.Pending && !SidAccount.Automated && !s.Flag(SidTutorial.DoneFlag) && (fresh || SidCustomizer.NeedsCreation(s)))
            {
                bool leave = false;
                SidSummer.Welcome(null, () => leave = true);
                while (SidSummer.WelcomeOpen) yield return null;
                if (leave) { QuitToMenu(); yield break; }
            }
            if (arrivingAtHouse) yield return SidHousing.I.ArriveInTown();
            // Play Tutorial on the title screen: Summer's slides over the town as it is (no character screen, no welcome,
            // no autosave), from slide 1; Skip or Finish Tutorial goes back to the title (SidSlideTour)
            if (SidSlideTour.TakePending())
            {
                SidCamera.I.mode = SidCamera.CamMode.Follow; SidCamera.I.Snap();
                SetMode(GameMode.Play);
                SidSlideTour.BeginAfterArrival();
                yield return SidHUD.I.Fade(0, 0.9f);
                yield break;
            }
            // the walkthrough tour (SidTutorial), when something asked for it
            bool replay = SidTutorial.TakePending();
            // a new life (or a save with no finished character) starts in the customisation screen, before the town appears;
            // so does a replay of the tour, on the look the player already has (Done keeps it as it is)
            bool creation = SidCustomizer.NeedsCreation(s) || (replay && SidAvatarCatalog.Ready);
            // Greet first-time players once character creation and plot assignment are complete.
            bool tutorial = replay || ((fresh || creation) && !SidAccount.Automated && !s.Flag(SidTutorial.DoneFlag));
            // join intro: town overview → glide into Follow, HUD only after landing (skip for creation / tutorial / Reduce motion)
            bool arrival = !creation && !tutorial && SidTownOverview.BeginArrival();
            if (arrival)
            {
                yield return SidHUD.I.Fade(0, 0.85f);
                float until = Time.unscaledTime + 10f;
                while (SidTownOverview.Active && Time.unscaledTime < until) yield return null;
                // failsafe: if the glide never finished, drop straight into play (ModeChanged closes the overview)
                if (SidTownOverview.Active) SetMode(GameMode.Play);
            }
            else
            {
                SidCamera.I.mode = SidCamera.CamMode.Follow; SidCamera.I.Snap();
                SetMode(GameMode.Play);
                if (creation) SidCustomizer.OpenCreate();
                yield return SidHUD.I.Fade(0, 1.2f);
                if (tutorial) SidTutorial.BeginAfterArrival(fresh);
            }
            if (!tutorial && !creation && fresh) SidHUD.I.Toast("Welcome to Sidney, " + SidSave.Settings.playerName + "!", SidUI.Coral, 5);
            StartCoroutine(Autosave());
        }

        IEnumerator Autosave()
        {
            while (true)
            {
                yield return new WaitForSecondsRealtime(90);
                if (Mode == GameMode.Play) SaveNow(false);
            }
        }
        public void SaveNow(bool toast = true)
        {
            if (SidSlideTour.Busy) return;                    // the tutorial's town is only looked at: nothing of it is kept
            var s = SidSave.State;
            if (player && !SidTutorial.Active) { s.position = player.transform.position; s.yaw = player.transform.eulerAngles.y; s.hasPosition = !player.IsSeated && !player.InVehicle && !player.Aboard && !player.RidingIn && !player.InInterior && !SidHomeGarden.InGarden; }
            s.hasCar = SidVehicle.Player && SidVehicle.Player.gameObject.activeInHierarchy && SidHousing.I && SidHousing.I.Owned != null;
            if (s.hasCar) { s.carPos = SidVehicle.Player.transform.position; s.carYaw = SidVehicle.Player.transform.eulerAngles.y; }
            SidSave.Save();
            SidAccount.SyncStats(toast);                      // the profile's numbers follow the save
            if (toast) SidHUD.I?.Toast("Game saved", SidUI.Sea, 2);
        }

        // ------------------------------------------------------------ frame
        readonly SidDisplayMode display = new SidDisplayMode();
        public static void SetFullscreen(bool on)
        {
            SidSave.Settings.fullscreen = on;
            if (I && !Application.isEditor && !Application.isBatchMode) I.display.Switch(on);
        }

        void Update()
        {
            if (!Application.isEditor && !Application.isBatchMode) display.Update();
            // the tutorial's slides have the keyboard: Esc is Skip Tutorial, and no game key does anything
            if (SidSlideTour.Locked) { SidSlideTour.Keys(); return; }
            // one route for Esc on every surface, the title screen included (hooks, dialogue, the top window, then the mode)
            if (Input.GetKeyDown(KeyCode.Escape) && !beginning) { SidWindows.Escape(); return; }
            if (!started || Time.frameCount == modeChangedFrame) return;
            if (CanUseGameplayInput)
            {
                if (SidTutorial.Active) return;
                if (Input.GetKeyDown(KeyCode.M)) SidMapScreen.Open();               // the Map screen (the phone keeps its own Map tab, with directions)
                else if (Input.GetKeyDown(KeyCode.Tab)) SidTownPanel.Open();
                else if (Input.GetKeyDown(KeyCode.J)) SidPhone.Open("journal");
                else if (Input.GetKeyDown(KeyCode.I))
                {
                    var player = SidPlayer.I;
                    if (player && !player.InInterior && !player.InVehicle && !player.RidingIn) SidFieldKit.Open();
                    else SidPhone.Open("inventory");
                }
                else if (Input.GetKeyDown(KeyCode.H) && SidHome.CanDecorateHere) SidHome.Enter();
                else if (Input.GetKeyDown(KeyCode.T)) SidNet.OpenChat();
                else if (!SidVehicle.Driving && Input.GetKeyDown(KeyCode.P)) SidPhone.Open();               // the phone (People & friends: the Tab panel, the chat)
                else if (Input.GetKeyDown(KeyCode.Y)) SidInviteView.Open();
                else if (Input.GetKeyDown(KeyCode.K)) SidPhotoMode.Enter();      // (K again, Esc or Leave closes it: SidPhotoMode)
            }
            else if (Mode == GameMode.Phone && Input.GetKeyDown(KeyCode.M) && !SidPhone.Typing) SidPhone.Close();
            else if (Mode == GameMode.Phone && Input.GetKeyDown(KeyCode.P) && SidPhoneScreen.PCloses) SidPhone.Close();      // (P puts it away too, as its card says)
            else if (inBed && Mode == GameMode.Cutscene && Input.GetKeyDown(KeyCode.T)) SidNet.OpenChat();     // chatting while you wait in bed
        }

        // ------------------------------------------------------------ interaction
        internal void OpenShop(SidInteractable t, string selected = null)
        {
            if (!t || !t.isActiveAndEnabled || Mode != GameMode.Play) return;
            if (SidShops.Special(t.id)) { SidShops.Open(t.id); return; }
            var keeper = SidNPC.All.FirstOrDefault(n => n.person.shop == t.id);
            bool open = keeper && !keeper.atHome && keeper.CurrentSlot().act == Act.Work && Vector3.Distance(keeper.transform.position, t.transform.position) < 12;
            if (!open && SidTutorial.Active) open = true;                             // Summer's tour stops the clock: a counter she shows is never shut
            if (!open && !SidJobCashier.PlayerCashierAt(t.id) && t.id != "furniture_catalog")
            { SidHUD.I.Toast(t.label + " is closed right now. Come back during opening hours.", SidUI.Coral); return; }
            SidWindows.Shop(t.id, keeper, selected);
        }

        public void Interact(SidInteractable t)
        {
            if (Mode != GameMode.Play || !t || SidSlideTour.Locked) return;
            if (SidTutorial.Active && !SidTutorial.Allows(t)) { SidTutorial.Nudge(); return; }
            if (SidHouseSecurity.Intercept(t)) return;
            var s = SidSave.State; var w = SidWorld.I;
            if (Handlers.TryGetValue(t.kind, out var handler)) { handler(t); return; }
            switch (t.kind)
            {
                case SidKind.Seat: player.SitOn(t); break;
                case SidKind.Npc:
                {
                    var npc = t.GetComponentInParent<SidNPC>();
                    if (npc) SidDialogue.Open(npc);
                    break;
                }
                case SidKind.Mailbox: SidWindows.Mailbox(); break;
                case SidKind.Shop: OpenShop(t); break;
                case SidKind.Bed:
                    string bedMessage = SidWorld.UsesSidneyTime ? "Take a short rest. The town keeps Sidney time."
                        : (s.Hours < 18 ? "It's still early. You can take a nap and wake up tomorrow morning." : "Sleep well. Your garden will grow overnight.")
                            + (SidOnline.InSession ? "\nThe night ends once most of the town chooses to sleep." : "");
                    SidWindows.Confirm("Go to bed?", bedMessage, SidWorld.UsesSidneyTime ? "Rest" : "Sleep",
                        () => SidHouseSecurity.Run(SidHouseAction.Other, () => StartCoroutine(SleepRoutine())));
                    break;
                case SidKind.Sewing: SidQuilt.Open(); break;
                case SidKind.Sink: SidDishes.Open(); break;
                case SidKind.Kitchen: SidWindows.Kitchen(); break;
                case SidKind.Fishing: SidFishing.Open(t); break;
                case SidKind.Garden: SidGarden.Use(t); break;
                case SidKind.Wardrobe: SidWindows.Wardrobe(); break;
                case SidKind.Landmark: SidWindows.Postcard(t); break;
                case SidKind.Butterfly: t.GetComponent<SidButterfly>()?.Catch(); break;
                case SidKind.Crab: t.GetComponent<SidBeachCrab>()?.Grab(); break;
                case SidKind.Vehicle:
                    var boat = t.GetComponentInParent<SidPlayerBoat>();
                    if (boat) { boat.Use(); break; }
                    var vehicle = t.GetComponentInParent<SidVehicle>();
                    if (vehicle) vehicle.Use(t);
                    else t.GetComponentInParent<SidTownCar>()?.Use();
                    break;
                case SidKind.Pet:
                    var pet=t.GetComponentInParent<SidYardPet>();
                    if (pet) pet.Pet();
                    break;
                case SidKind.Taxi: if (t.id == "ride") SidTaxi.Board(); else SidTravel.Open(t.id); break;
                case SidKind.Door: if (t.target) StartCoroutine(GoThrough(t)); break;
                case SidKind.Easel: SidHUD.I.Toast("A half-finished watercolour of the harbour.", SidUI.Sea); break;
            }
        }

        /// <summary>Walk through a door into a room (shop, lobby) or out again, or ride the lift to a roof garden.</summary>
        IEnumerator GoThrough(SidInteractable door)
        {
            var to = door.target;
            if (!to) yield break;
            yield return GoToHouse(new SidSpawn { pos = to.position, yaw = to.eulerAngles.y, room = SidRoom.Of(to), interior = door.interior });
        }

        public void EnterSharedHouse(SidSpawn entrance) => StartCoroutine(GoToHouse(entrance));

        IEnumerator GoToHouse(SidSpawn at)
        {
            SetMode(GameMode.Cutscene);
            if (player.IsSeated) player.Stand();
            SidAudio.Play("pop", 0.35f, true);
            yield return SidHUD.I.Fade(1, 0.3f);
            PlaceAt(at, at.interior, 12);
            if (!at.interior) SidNetPlayer.Local?.LeaveHouse();
            yield return new WaitForSecondsRealtime(0.15f);
            SetMode(GameMode.Play);
            yield return SidHUD.I.Fade(0, 0.45f);
        }

        public void Bark(SidNPC npc, string text) { if (SidHUD.I && Mode == GameMode.Play) SidHUD.I.Bark(npc.transform, text); }

        IEnumerator SleepRoutine()
        {
            SetMode(GameMode.Cutscene);
            SidTaxi.Cancel(); SidRoute.End();       // you wake up at home: yesterday's route is done
            if (player.IsSeated) player.Stand();
            int night = SidSave.State.day;
            yield return SidHUD.I.Fade(1, 1.2f);
            bool realTime = SidWorld.UsesSidneyTime;
            if (!realTime && SidOnline.InSession)
            {
                // online the night ends once enough of the town is in bed (SidNetPlayerSleep): the host starts the morning
                // for all.  If it came during the fade, the new day has already begun where we stood: just look up again.
                if (SidSave.State.day == night) yield return WaitInBed();
                if (!morningCame && SidOnline.InSession)
                {
                    // got up again before the others were asleep: same night, same spot
                    yield return new WaitForSecondsRealtime(0.3f);
                    SetMode(GameMode.Play);
                    yield return SidHUD.I.Fade(0, 0.8f);
                    yield break;
                }
            }
            // (the session ending while you lie there leaves you on your own: you simply sleep through)
            if (!realTime)
            {
                if (morningCame) SidWorld.I.Sleep(morningDay, morningMinutes); else SidWorld.I.Sleep();
            }
            morningCame = false;
            var w = SidWorld.I;
            // the active house's room (and its furniture colliders) must exist before a free spot beside the bed is chosen
            var homeCtx = SidHomes.Active;
            bool loadedForWake = false;
            if (homeCtx != null && homeCtx.room && !homeCtx.room.gameObject.activeSelf) { homeCtx.room.Load(); Physics.SyncTransforms(); loadedForWake = true; }
            var wake = BedSpawn != null ? BedSpawn() : null;
            if (!wake.HasValue && loadedForWake && SidRoom.Current != homeCtx.room) homeCtx.room.Unload();
            if (wake.HasValue) PlaceAt(wake.Value);
            else if (!w.HasCottage) PlaceAt((HomeSpawn != null ? HomeSpawn() : null) ?? BevanPath(0.05f));     // no bed of your own yet
            else
            {
                var bed = w.Poi("home_spot", "bed");
                player.Teleport(bed != null ? bed.V3("pos") + new Vector3(0, 0.05f, 0) + Quaternion.Euler(0, w.homeYaw, 0) * new Vector3(0, 0, 1.6f) : w.homeInside, w.homeYaw);
            }
            foreach (var n in SidNPC.All) n.SendMessage("Start", SendMessageOptions.DontRequireReceiver);
            if (SidVehicle.Player && !player.InVehicle) SidVehicle.Player.ParkAtHome();
            yield return new WaitForSecondsRealtime(0.8f);
            SetMode(GameMode.Play);
            yield return SidHUD.I.Fade(0, 1.4f);
            if (realTime) yield break;
            var s = SidSave.State;
            string weather = s.weather == 0 ? "Clear skies today." : s.weather == 1 ? "A soft, cloudy day." : "Rain is on the way — perfect for sewing.";
            SidHUD.I.Toast(s.DayName + ", " + s.Season + " " + s.DayOfSeason + ". " + weather, SidUI.Sea, 6);
        }

        /// <summary>Online: lie in bed (screen dark, the clock running) until the host says everyone is asleep
        /// (<see cref="MorningTogether"/>), you get up again, or the session ends.
        /// SidNetPlayer publishes <see cref="InBed"/> so the host can count who is asleep.  The chat (T) works meanwhile:
        /// its box is a window over the bed (SidWindows returns to this cutscene when it closes).</summary>
        IEnumerator WaitInBed()
        {
            inBed = true; wakeUp = false; morningCame = false;
            System.Func<bool> esc = () => { if (SidWindows.HasOpen) return false; wakeUp = true; return true; };     // Esc closes the chat first
            EscapeHandlers.Add(esc);
            ShowBedCard(out var status);
            while (!morningCame && !wakeUp && SidOnline.InSession)
            {
                status.text = SidNetPlayer.BedStatus();
                yield return null;
            }
            EscapeHandlers.Remove(esc);
            EndBedWait();
        }

        /// <summary>The note in the dark while you wait: who is still up, the chat, and a way out of
        /// bed.  It sits at the top of the screen, clear of the chat feed and box at the bottom left.</summary>
        void ShowBedCard(out UnityEngine.UI.Text status)
        {
            var card = SidUI.Panel(SidUI.RootRT, new Color(1, 0.985f, 0.955f, 0.96f), SidUI.RoundLg, "Bed card", true);
            var r = ((RectTransform)card.transform).At(new Vector2(0.5f, 1), new Vector2(0, -60), new Vector2(660, 280));
            r.SetAsLastSibling();                            // above the HUD's fade
            SidChatView.ToFront();                           // and so is the chat feed
            var title = SidUI.Label(r, "Sleeping…", 30, SidUI.Heavy, SidUI.Ink, TextAnchor.MiddleCenter);
            title.rectTransform.Place(new Vector2(0, 1), Vector2.one, new Vector2(24, -74), new Vector2(-24, -20));
            status = SidUI.Label(r, "", 22, SidUI.Body, SidUI.InkSoft, TextAnchor.UpperCenter);
            status.rectTransform.Place(Vector2.zero, Vector2.one, new Vector2(24, 96), new Vector2(-24, -84));
            var chat = SidUI.Button(r, "Chat", SidNet.OpenChat, SidUI.Style.Secondary, 24, 220, 58);
            ((RectTransform)chat.transform).At(new Vector2(0.5f, 0), new Vector2(-120, 24), new Vector2(220, 58));
            var b = SidUI.Button(r, "Wake up", () => wakeUp = true, SidUI.Style.Secondary, 24, 220, 58);
            ((RectTransform)b.transform).At(new Vector2(0.5f, 0), new Vector2(120, 24), new Vector2(220, 58));
            bedCard = card.gameObject;
            SidHUD.I?.SetToastOffset(60 + 280 + 12);          // notifications stack below the card, never over it
        }

        void EndBedWait()
        {
            if (inBed && Mode == GameMode.Window) SidWindows.CloseAll();     // the chat box over the bed: back to the cutscene first
            inBed = false;
            if (bedCard) Destroy(bedCard);
            bedCard = null;
            SidHUD.I?.SetToastOffset(0);
        }

        /// <summary>Begin a new day, either at dawn without interrupting play or after the town chooses to sleep.</summary>
        public void MorningTogether(int day, float minutes, bool slept = true)
        {
            var s = SidSave.State;
            if (!started || s == null) return;                            // still on the way in: the clock catches up
            if (inBed) { morningDay = day; morningMinutes = minutes; morningCame = true; return; }     // WaitInBed wakes us
            if (day <= s.day) return;                                     // this morning has already begun here
            // got up a moment too late to be counted awake: the new day starts where you stand
            SidWorld.I.Sleep(day, minutes, slept);
            if (slept)
            {
                foreach (var n in SidNPC.All) n.SendMessage("Start", SendMessageOptions.DontRequireReceiver);
                SidHUD.I?.Toast("Everyone else fell asleep. Good morning!", SidUI.Sea, 5);
            }
        }

        /// <summary>Automated online tests: go to bed (as the bed's Sleep button does), and get up again.</summary>
        internal void TestSleep() { if (Mode == GameMode.Play) StartCoroutine(SleepRoutine()); }
        internal void TestWakeUp() => wakeUp = true;
        /// <summary>Pause menu: if you're stuck or fell out of the world, pop back to your front path.</summary>
        public void ResetToHome()
        {
            if (SidTutorial.Active) { SidTutorial.Unstuck(); return; }
            SidTaxi.Cancel();
            if (player.IsSeated) player.Stand();
            if (player.InVehicle) { SidVehicle.Abandon(player.InVehicle); player.ExitVehicle(player.transform.position, 0); }
            if (player.Aboard) player.Aboard.Abandon();
            var at = (HomeSpawn != null ? HomeSpawn() : null) ?? BevanPath(0.1f);
            PlaceAt(at);
            if (SidCamera.I) { SidCamera.I.mode = SidCamera.CamMode.Follow; SidCamera.I.pitch = 14; SidCamera.I.Snap(); }
            SidAudio.Play("pop", 0.5f, true);
            SidHUD.I?.Toast("Back home safe and sound.", SidUI.Sea, 3);
        }
        public void QuitToMenu()
        {
            SidTutorial.Abandon();                    // close the tour before unloading
            SidTaxi.Cancel(); SidRoute.End();
            if (player.InVehicle) { SidVehicle.Abandon(player.InVehicle); player.ExitVehicle(player.transform.position, 0); }
            if (player.Aboard) player.Aboard.Abandon();
            SaveNow(false); if (!SidSlideTour.Busy) SidAccount.SyncStats(true); started = false; beginning = false; StopAllCoroutines(); EndBedWait();
            // leave any room (shop, house): rooms below the town would light the title screen as an interior
            if (SidRoom.Current || player.InInterior) PlaceAt((HomeSpawn != null ? HomeSpawn() : null) ?? BevanPath(0.05f));
            if (SidHUD.I) SidHUD.I.SetVisible(false);
            // Closing a title-screen lobby also restores Menu mode while entering a town. Only an actual exit leaves it.
            SidOnline.Leave();
            SidMenu.ShowMain();
        }
    }
}
