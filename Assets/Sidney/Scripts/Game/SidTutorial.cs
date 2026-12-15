using System.Collections;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace SidneyHarbor.Game
{
    // The guide observes the regular game screens and transitions. Only the greeting has a Next button.
    [DefaultExecutionOrder(300)]
    public sealed class SidTutorial : MonoBehaviour
    {
        internal enum Step { Welcome, Home, Decorate, Avatar, Rooms, LeaveHome, Car, Choose, Ride, Retry, Bank, Atm, LeaveBank, Town, HomePin, Teleport }
        internal Step Current { get; private set; }
        public static SidTutorial I { get; private set; }
        public static bool Active => I && I.panel;
        public static bool Busy => pending || Active || (I && I.waiting);
        public const string DoneFlag = "tutorial_done";
        internal static bool TownAllowed => Active && I.Current >= Step.Town;
        static bool pending;
        bool waiting, opened, framing, boarding;
        float boardingAt, stillSince;
        Vector3 lastCar;
        SidInteractable target, bankDoor, atm, bankExit;
        SidHousing.House house;
        RectTransform panel, conversation, pin, pointer;
        RawImage mayor;
        Text words, section, pinLabel;
        internal Button StartButton, TargetButton;
        Button finishRide;
        Texture2D wave, think;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { I = null; pending = false; }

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

        public static bool TakePending() { bool start = pending; pending = false; return start; }

        public static void BeginAfterArrival(bool newLife)
        {
            if (!I) I = new GameObject("Mayor’s welcome").AddComponent<SidTutorial>();
            if (!Active && !I.waiting) I.StartCoroutine(I.Greet());
        }

        IEnumerator Greet()
        {
            waiting = true;
            var game = SidGame.I;
            while (game && game.Started && (SidCustomizer.IsOpen || game.Mode != SidGame.GameMode.Play ||
                SidTownLoading.Visible || (SidHousing.I && (SidHousing.I.Choosing || SidHousing.I.Building))))
                yield return null;
            waiting = false;
            if (!game || !game.Started) yield break;
            house = SidHousing.I ? SidHousing.I.Mine : null;
            bankDoor = SidTownOverview.DoorInto(SidStore.Get(SidBank.StoreId));
            if (house?.ctx == null || !house.door || !SidVehicle.Player || !bankDoor)
            {
                SidHUD.I?.Toast("The tour needs a home, a car and an open bank. Try Play tutorial from the title.", SidUI.Sea, 5);
                yield break;
            }
            Build();
            Restart();
        }

        internal static void Restart()
        {
            if (!Active) return;
            I.boarding = false;
            SidCarCall.Cancel();
            if (SidVehicle.Driving) SidVehicle.Driving.Exit();
            SidGame.I.PlaceAt(I.house.ctx.outside);
            SidVehicle.Player.ParkAtHome(true);
            I.Show(Step.Welcome);
        }

        void Show(Step next)
        {
            ReleaseShot();
            Current = next;
            opened = false;
            target = null;
            string title = "At home", line = "", label = "";
            switch (next)
            {
                case Step.Welcome:
                    title = "Welcome";
                    line = "Hello there, and welcome to Sidney Harbour! I’m the mayor. Shall we take a look at your new home?";
                    break;
                case Step.Home:
                    target = house.door; label = "My home";
                    line = "Here’s your place on " + house.plot.street + ". Click your house to step inside.";
                    break;
                case Step.Decorate:
                    line = "Let’s make it yours. Click Decorate, pick a piece of furniture and click the floor to place it. Choose Done when you’re ready.";
                    break;
                case Step.Avatar:
                    line = "Click Avatar to try a new look. Pick a character, customize your colours and choose Done. You can keep your current look, too.";
                    break;
                case Step.Rooms:
                    line = "Click the floor to walk. Open Rooms and " + (house.ctx.layout.rooms.Count > 1 ?
                        "choose another room. The camera will show you the whole room." : "choose your room to see it from the front.");
                    break;
                case Step.LeaveHome:
                    line = "You can visit any room from here. When you’re ready for a ride, click Exit house to step outside.";
                    break;
                case Step.Car:
                    title = "Your first ride"; target = SidVehicle.Player.door; label = "My car";
                    line = "There’s your car! Click it to get in. We’ll take a short trip to the bank together.";
                    break;
                case Step.Choose:
                    title = "Your first ride"; label = "Destinations";
                    line = "Click Destinations to reopen the menu, then choose Sidney Harbour Bank.";
                    break;
                case Step.Ride:
                    title = "On the way to the bank";
                    lastCar = SidVehicle.Player.transform.position; stillSince = Time.time;
                    line = "Sit back and relax. Your car follows the traffic lights and parks itself. Try Cinematic for a different view of the ride.";
                    break;
                case Step.Retry:
                    title = "On the way to the bank"; label = "Try route again";
                    line = "This route is blocked. Try the route again, or choose Park near bank to finish the trip.";
                    break;
                case Step.Bank:
                    title = "Sidney Harbour Bank"; target = bankDoor; label = "Enter bank";
                    line = "Here we are. Click the bank to go inside and I’ll show you where to collect your daily reward.";
                    break;
                case Step.Atm:
                    title = "Your daily reward"; target = atm; label = "ATM";
                    line = SidBankAccount.TodaysBonus.ready ?
                        "Visit the bank each day for coins. Click the highlighted ATM, choose Collect, then click Done." :
                        "You’ve already collected today’s coins. Click the ATM to check your streak, then choose Done. Come back tomorrow!";
                    break;
                case Step.LeaveBank:
                    title = "Sidney Harbour Bank"; target = bankExit; label = "Exit";
                    line = "That’s it for today! Click Exit to go back outside. I’ll show you a shortcut home.";
                    break;
                case Step.Town:
                    title = "Town view";
                    line = "Click Town view for a bird’s-eye look at Sidney Harbour. You can travel from there, too.";
                    break;
                case Step.HomePin:
                    title = "Town view"; label = "My home";
                    line = "Drag with the left mouse button to move. Scroll to zoom in or out. Click a place to see its options. Try your house.";
                    break;
                case Step.Teleport:
                    title = "Back home";
                    line = "Choose Teleport to front door to go straight home. You can explore on your own from there!";
                    break;
            }
            Frame();
            section.text = "Mayor   ·   " + title;
            words.text = line;
            mayor.texture = next == Step.Welcome || next == Step.Teleport || next == Step.LeaveBank ? wave : think;
            StartButton.gameObject.SetActive(next == Step.Welcome);
            finishRide.gameObject.SetActive(next == Step.Retry);
            pinLabel.text = label;
            pin.gameObject.SetActive(false);
            pointer.gameObject.SetActive(false);
        }

        // Keep the camera on the building, car or machine even if the normal follow view faces away from it.
        void Frame()
        {
            var focus = Current == Step.Welcome ? house.door : target;
            if (!focus || !SidCamera.I) return;
            Vector3 centre = focus.transform.position;
            Vector3 outward;
            float back, elevation;
            if (Current == Step.Car)
            {
                var car = SidVehicle.Player.transform;
                centre = car.position + Vector3.up * .75f;
                outward = (car.right - car.forward * .45f).normalized;
                if (Vector3.Dot(outward, house.outside.position-car.position) > 0) outward = -outward;
                back = 6.5f; elevation = 5.5f;
            }
            else if (Current == Step.Welcome)
            {
                // Start on the path, looking at the player from the street. The ordinary
                // follow camera can land behind the front wall on the first frame.
                outward = Vector3.ProjectOnPlane(house.outside.position - centre, Vector3.up).normalized;
                if (outward.sqrMagnitude < .1f) outward = house.outside.forward;
                centre = house.ctx.outside.pos + Vector3.up * 1.1f;
                back = 4.3f; elevation = 1.6f;
            }
            else if (Current == Step.Home || Current == Step.Bank)
            {
                Vector3 outside = Current == Step.Home ? house.outside.position : SidBank.I.store.outside.position;
                outward = Vector3.ProjectOnPlane(outside - centre, Vector3.up).normalized;
                if (outward.sqrMagnitude < .1f) outward = target.transform.forward;
                centre.y = outside.y + (Current == Step.Home ? 2f : 2.6f);
                back = Current == Step.Home ? 11 : 13; elevation = 5;
            }
            else
            {
                var middle = SidBank.I.Zones.FirstOrDefault(z => z.kind == SidBankZone.Kind.Waiting);
                outward = Vector3.ProjectOnPlane((middle ? middle.transform.position : SidPlayer.I.transform.position) - centre, Vector3.up).normalized;
                centre.y = SidPlayer.I.transform.position.y + 1.1f;
                back = 3.4f; elevation = 1.25f;
            }
            var c = SidCamera.I;
            var pos = centre + outward * back + Vector3.up * elevation;
            c.Shot(pos, centre, 47);
            if (SidSave.Settings.reduceMotion || Current == Step.Welcome || Current == Step.Atm || Current == Step.LeaveBank)
                c.transform.SetPositionAndRotation(pos, Quaternion.LookRotation(centre - pos));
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

        internal static bool Allows(SidInteractable it) => !Active || it == I.target ||
            (I.Current == Step.LeaveHome && it == I.house.plot.exitDoor) ||
            (I.Current == Step.Atm && it.kind == SidKind.Bank && it.id == "atm");

        internal static bool WorldPress(Ray ray)
        {
            if (!Active || !I.target) return false;
            var hit = I.target.transform.position;
            float radius = 1.35f;
            if (I.Current == Step.Car) { hit = SidVehicle.Player.transform.position + Vector3.up * .8f; radius = 2.25f; }
            if (I.Current == Step.Home || I.Current == Step.Bank) { radius = 4; hit += Vector3.up; }
            if (!new Bounds(hit, Vector3.one * radius * 2).IntersectRay(ray)) return false;
            I.Select();
            return true;
        }

        void Select()
        {
            if (!Active) return;
            if (Current == Step.HomePin) { SidTownOverview.SelectHome(); return; }
            if (SidGame.I.Mode != SidGame.GameMode.Play) return;
            if (Current == Step.Choose) { SidDriveMenu.Open(SidVehicle.Driving); return; }
            if (Current == Step.Retry) { DriveToBank(); return; }
            if (!target) return;
            if (Current == Step.Car && !boarding)
            {
                boarding = true; boardingAt = Time.time;
                SidPlayer.I.Click.GoUse(target);
                return;
            }
            if (boarding) return;
            SidPlayer.I.Click.Stop();
            ReleaseShot();
            SidGame.I.Interact(target);
        }

        internal static void DriveToBank()
        {
            if (!Active || !SidVehicle.Driving) return;
            I.Show(SidCarCall.DriveTo(SidVehicle.Driving, SidBank.I.store.DoorPosition, true) ? Step.Ride : Step.Retry);
        }

        internal bool ParkNearBank()
        {
            if (Current != Step.Retry || !SidVehicle.Driving || !SidVehicle.Driving.ParkForVisit(SidBank.I.store.DoorPosition)) return false;
            Show(Step.Bank);
            return true;
        }

        internal static void RoomVisited(bool changed)
        {
            if (Active && I.Current == Step.Rooms && (changed || I.house.ctx.layout.rooms.Count <= 1)) I.Show(Step.LeaveHome);
        }

        internal static void ReturnedHome(Transform spot)
        {
            if (!TownAllowed || spot != I.house.outside || (SidPlayer.I.transform.position - spot.position).sqrMagnitude > 4) return;
            Leave();
            SidHUD.I?.Toast("Welcome home! Enjoy exploring Sidney Harbour.", SidUI.Sea, 4);
        }

        void Update()
        {
            if (!Active) return;
            var game = SidGame.I;
            if (!game || !game.Started || !house.root) { Abandon(); return; }
            bool play = game.Mode == SidGame.GameMode.Play;
            if (Current == Step.Car && SidVehicle.Driving) { boarding = false; Show(Step.Choose); }
            if (Current == Step.Decorate && SidDecor.Active || Current == Step.Avatar && SidCustomizer.IsOpen ||
                Current == Step.Atm && SidAtm.IsOpen) opened = true;
            if (TownAllowed && SidTownOverview.Active && !SidTownOverview.Busy)
            {
                var next = SidTownOverview.Card?.kind == SidTownOverview.PickKind.YourHome ? Step.Teleport : Step.HomePin;
                if (Current != next) Show(next);
            }
            if (!play || SidTownOverview.Busy) return;
            switch (Current)
            {
                case Step.Welcome:
                    if (Input.GetKeyDown(KeyCode.Return)) Show(Step.Home);
                    break;
                case Step.Home:
                    if (SidHousing.I.InsideHouse) Show(Step.Decorate);
                    break;
                case Step.Decorate:
                    if (opened && !SidDecor.Active) Show(Step.Avatar);
                    break;
                case Step.Avatar:
                    if (opened && !SidCustomizer.IsOpen) Show(Step.Rooms);
                    break;
                case Step.LeaveHome:
                    if (!SidPlayer.I.InInterior) Show(Step.Car);
                    break;
                case Step.Car:
                    if (boarding && Time.time - boardingAt > .6f && (!SidPlayer.I.Click.Active || Time.time - boardingAt > 9))
                    {
                        // The walk can end early when something blocks the pavement. The server still validates the seat.
                        boarding = false;
                        var car = SidVehicle.Player;
                        if ((SidPlayer.I.transform.position - car.transform.position).sqrMagnitude > 49)
                            game.PlaceAt(new SidSpawn { pos = car.BoardingSpot, yaw = car.transform.eulerAngles.y });
                        game.Interact(car.door);
                    }
                    break;
                case Step.Choose:
                case Step.Retry:
                    if (!SidVehicle.Driving) Show(Step.Car);
                    break;
                case Step.Ride:
                    var vehicle = SidVehicle.Driving;
                    if (!vehicle)
                    {
                        Show(SidCarCall.Outcome == "arrived" ? Step.Bank : Step.Car);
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
                case Step.Bank:
                    if (!SidBank.I.PlayerInside) break;
                    SidInteractable In(SidBankZone.Kind kind) => SidBank.I.Zones.Where(z => z.kind == kind)
                        .SelectMany(z => z.points).FirstOrDefault(p => p && p.isActiveAndEnabled);
                    atm = In(SidBankZone.Kind.Atm);
                    bankExit = In(SidBankZone.Kind.Entrance);
                    if (atm && bankExit) Show(Step.Atm);
                    break;
                case Step.Atm:
                    if (opened && !SidAtm.IsOpen && !SidBankAccount.TodaysBonus.ready) Show(Step.LeaveBank);
                    break;
                case Step.LeaveBank:
                    if (!SidPlayer.I.InInterior) Show(Step.Town);
                    break;
                case Step.HomePin:
                case Step.Teleport:
                    Show(Step.Town);
                    break;
            }
            if ((target || Current == Step.Welcome) && !boarding && SidCamera.I.mode == SidCamera.CamMode.Follow) Frame();
        }

        internal static bool AllowsAction(string id) => !Active ||
            (id == SidHomeRooms.Decor && I.Current == Step.Decorate) ||
            (id == SidHomeRooms.Avatar && I.Current == Step.Avatar) ||
            (id == SidHomeRooms.Rooms && (I.Current == Step.Rooms || I.Current == Step.LeaveHome));

        Button Highlight()
        {
            if (SidAtm.IsOpen && Current == Step.Atm)
                return SidBankAccount.TodaysBonus.ready ? SidAtm.Current.CollectButton : SidAtm.Current.DoneButton;
            if (Current == Step.Ride) return SidHUD.I.cinemaButton;
            if (Current == Step.Town) return SidHUD.I.viewButton;
            var hud = SidLocationHud.I;
            if (!hud) return null;
            if (Current == Step.LeaveHome) return hud.ExitButton;
            foreach (var entry in hud.Actions) if (AllowsAction(entry.action.id)) return entry.button;
            return null;
        }

        void Build()
        {
            wave = Resources.Load<Texture2D>("Harbour/mayor1");
            think = Resources.Load<Texture2D>("Harbour/mayor2");
            panel = SidUI.New("Mayor", SidUI.RootRT).Fill();
            conversation = SidUI.New("Conversation", panel).At(Vector2.zero, new Vector2(22, 0), new Vector2(904, 358));
            mayor = SidUI.New("Mayor portrait", conversation).gameObject.AddComponent<RawImage>();
            mayor.rectTransform.At(Vector2.zero, new Vector2(0,-164), new Vector2(336,504));
            mayor.raycastTarget = false;
            var bubble = SidUI.Panel(conversation, SidUI.Hex("#FFF7ED"), SidUI.RoundLg, "Mayor’s advice", true);
            bubble.rectTransform.At(Vector2.zero, new Vector2(238,25), new Vector2(662,192));
            var ink = SidUI.Hex("#153650");
            section = SidUI.Label(bubble.transform, "", 20, SidUI.Bold, SidUI.Hex("#176997"));
            section.rectTransform.At(Vector2.zero, new Vector2(34,139), new Vector2(424,40));
            words = SidUI.Label(bubble.transform, "", 26, SidUI.Bold, ink, TextAnchor.MiddleLeft);
            words.rectTransform.Place(Vector2.zero, Vector2.one, new Vector2(34,18), new Vector2(-34,-49));
            words.verticalOverflow = VerticalWrapMode.Truncate;
            words.resizeTextForBestFit = true; words.resizeTextMinSize = 18; words.resizeTextMaxSize = 26;
            var skip = SidUI.Label(bubble.transform, "Skip tour", 20, SidUI.Bold, SidUI.Hex("#34688E"), TextAnchor.MiddleCenter);
            skip.rectTransform.At(Vector2.one, new Vector2(-14,-6), new Vector2(126,52));
            skip.raycastTarget = true;
            var end = skip.gameObject.AddComponent<Button>(); end.targetGraphic = skip; end.onClick.AddListener(Leave);
            StartButton = SidUI.Button(conversation, "Show me my home", () => Show(Step.Home), SidUI.Style.Primary, 24, 294, 62);
            ((RectTransform)StartButton.transform).At(Vector2.zero, new Vector2(268,232), new Vector2(294,62));

            finishRide = SidUI.Button(conversation, "Park near bank", () =>
            {
                if (!ParkNearBank()) SidHUD.I?.Toast("There’s no space by the bank yet. Try the route again.", SidUI.Sea, 3);
            }, SidUI.Style.Primary, 24, 294, 62);
            ((RectTransform)finishRide.transform).At(Vector2.zero, new Vector2(268,232), new Vector2(294,62));
            var gold = SidUI.Hex("#FFD868");
            var tag = SidUI.Panel(panel, gold, SidUI.Pill, "Guide marker", true);
            pin = tag.rectTransform.At(Vector2.one * .5f, Vector2.zero, new Vector2(218,62));
            pinLabel = SidUI.Label(pin, "", 24, SidUI.Bold, ink, TextAnchor.MiddleCenter);
            pinLabel.rectTransform.Fill(6);
            TargetButton = pin.gameObject.AddComponent<Button>(); TargetButton.targetGraphic = tag;
            TargetButton.onClick.AddListener(Select);
            pointer = SidUI.New("Guide arrow", panel).At(Vector2.one*.5f, Vector2.zero, new Vector2(40,30));
            for (int i = -1; i <= 1; i += 2)
            {
                var stroke = SidUI.Panel(pointer, gold, SidUI.Pill);
                stroke.raycastTarget = false;
                stroke.rectTransform.At(Vector2.one*.5f, new Vector2(i*9,0), new Vector2(30,11));
                stroke.rectTransform.localRotation = Quaternion.Euler(0,0,i*42);
                var outline = stroke.gameObject.AddComponent<Outline>();
                outline.effectColor = ink; outline.effectDistance = new Vector2(2,-2);
            }
        }

        void LateUpdate()
        {
            if (!Active) return;
            bool visible = SidGame.I.Mode == SidGame.GameMode.Play ||
                (SidTownOverview.Active && !SidTownOverview.Busy && !SidTownOverview.Returning && !SidWindows.HasOpen);
            conversation.gameObject.SetActive(visible);
            conversation.localScale = Vector3.one * Mathf.Min(1, Mathf.Min(panel.rect.width / 1580f, panel.rect.height / 740f));
            bool showPin = visible && !boarding && !string.IsNullOrEmpty(pinLabel.text);
            pin.gameObject.SetActive(showPin);
            var button = visible || SidAtm.IsOpen ? Highlight() : null;
            bool markButton = button && button.gameObject.activeInHierarchy;
            pointer.gameObject.SetActive(showPin || markButton);
            if (!showPin && !markButton) return;
            if (SidAtm.IsOpen) panel.SetAsLastSibling();
            float bounce = SidSave.Settings.reduceMotion ? 0 : 5 * Mathf.Sin(Time.unscaledTime * 4);
            Vector2 screen;
            if (markButton)
            {
                var rt = (RectTransform)button.transform;
                screen = RectTransformUtility.WorldToScreenPoint(null, rt.TransformPoint(new Vector3(rt.rect.center.x, rt.rect.yMax, 0)));
            }
            else if (target || Current == Step.HomePin)
            {
                var at = Current == Step.HomePin ? house.door.transform.position + Vector3.up * 3 :
                    Current == Step.Car ? SidVehicle.Player.transform.position + Vector3.up * 1.6f : target.transform.position + Vector3.up * .8f;
                var pt = SidCamera.I.cam.WorldToScreenPoint(at);
                screen = pt.z > 0 ? (Vector2)pt : new Vector2(Screen.width*.5f, Screen.height*.5f);
            }
            else screen = new Vector2(Screen.width*.5f, Screen.height*.5f);
            RectTransformUtility.ScreenPointToLocalPointInRectangle(panel, screen, null, out var p);
            if (showPin)
            {
                p.x = Mathf.Clamp(p.x, panel.rect.xMin + 125, panel.rect.xMax - 125);
                p.y = Mathf.Clamp(p.y, panel.rect.yMin + 90, panel.rect.yMax - 133);
                pin.anchoredPosition = p + Vector2.up * 81;
            }
            pointer.anchoredPosition = p + Vector2.up * (23+bounce);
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
            I.ReleaseShot();
            if (I.panel) Destroy(I.panel.gameObject);
            I.panel = null;
        }

        public static void NotHere() => SidHUD.I?.Toast("Finish or skip the tour to explore.", SidUI.Sea, 2);
        public static void Unstuck()
        {
            if (!Active) return;
            if (I.Current == Step.Ride || I.Current == Step.Retry) { DriveToBank(); return; }
            if (I.Current == Step.Car) { I.boarding = false; SidVehicle.Player.ParkAtHome(true); }
            if (I.Current >= Step.Decorate && I.Current <= Step.LeaveHome) SidGame.I.PlaceAt(I.house.ctx.entrance);
            else if (I.Current <= Step.Car) SidGame.I.PlaceAt(I.house.ctx.outside);
            I.Show(I.Current);
        }
    }
}
