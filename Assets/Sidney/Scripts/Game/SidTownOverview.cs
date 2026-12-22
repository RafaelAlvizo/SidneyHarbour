using System;
using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>A southwest view over Beacon Avenue. The player stays in place while the left mouse
    /// button pans or selects a building, the side arrows turn, and the wheel zooms.</summary>
    public sealed partial class SidTownOverview : MonoBehaviour
    {
        public static SidTownOverview I;
        /// <summary>Town Overview is on (including the glide back down to the player).</summary>
        public static bool Active => I && I.active;
        /// <summary>Gliding back down to the player (the controls come back when it lands).</summary>
        public static bool Returning => I && I.active && I.returning;

        /// <summary>How far the camera stands back from the point it looks at: nearest, farthest, on opening.</summary>
        public const float MinDistance = 14f, MaxDistance = 150f, StartDistance = 150f;      // (farther out the town turns to specks)
        /// <summary>Degrees it looks down: shallowest, steepest, on opening.  Low and slanted, like a city builder's
        /// camera (Rafa's reference pictures): the fronts of the buildings show and the town runs off towards the
        /// horizon, rather than a map seen from straight above.</summary>
        public const float MinPitch = 24f, MaxPitch = 62f, StartPitch = 36f;
        public const float Fov = 50f;
        const float StartYaw = 225f;
        /// <summary>Seconds the opening rise takes: one calm move from the play camera up to the overview.</summary>
        public const float OpenTime = 2f;
        /// <summary>The lens keeps at least this far above whatever is under it (a roof, a tree, the ground).</summary>
        public const float Clearance = 3f;
        /// <summary>How far past the town map's edges the view may wander.</summary>
        const float MapMargin = 40f;
        static readonly int Mask = ~(1 << 4) & ~(1 << 2) & ~(1 << 8);

        // ---------------------------------------------------------------- state
        bool active, returning, dragPan, pressing, grabbed, arriving;
        Vector2 pressAt;         // where the left button went down: a click if it comes up close by, else a drag
        int enteredFrame;
        SidVehicle overviewCar;
        Func<bool> escape;
        // where the camera is now, and where pan / turn / zoom are taking it (it glides there)
        Vector3 focus, wantFocus; float yaw, wantYaw, pitch, wantPitch, dist, wantDist, fov, groundY;
        Vector3 grab;            // the ground point held by a left-drag
        // the glide back down
        float backT, backTime; Vector3 backFocus; float backYaw, backPitch, backDist, backFov, toPitch, toDist;
        // the rise on opening
        float openT = 1, openPitch, openDist, openFov, openYaw;
        Vector3 openFocus;
        // join intro: hold over the town, then glide into Follow (no pins / HUD while arriving)
        float arriveHold;
        // the play camera as it was, for the automated runs' classic camera (point and click glides back to Follow)
        float savedPitch, savedDistance, savedFar = -1, savedShadows = -1;
        /// <summary>Where the character stood when the overview opened (it must still be there: tests).</summary>
        public static Vector3 PlayerWasAt { get; private set; }
        /// <summary>Join intro: high over the town, about to glide into Follow (no overview UI).</summary>
        public static bool Arriving => I && I.active && I.arriving;

        /// <summary>Tests: input added each frame — pan (x right, y forward, metres), turn (degrees), zoom (a
        /// factor: 0.1 is ten percent closer).</summary>
        internal static Vector2 TestPan; internal static float TestTurn, TestZoom;

        public static Vector3 Focus => I ? I.focus : Vector3.zero;
        public static float Distance => I ? I.dist : 0;
        public static float Yaw => I ? I.yaw : 0;
        public static float Pitch => I ? I.pitch : 0;

        static void Ensure()
        {
            if (I) return;
            var go = new GameObject("Town overview controller"); DontDestroyOnLoad(go);
            I = go.AddComponent<SidTownOverview>();
        }
        void Awake() { SidGame.OnModeChanged += ModeChanged; }
        void OnDestroy() { SidGame.OnModeChanged -= ModeChanged; if (I == this) I = null; }

        /// <summary>Something else took over (a window, the pause menu, the phone, the title screen): the overview
        /// closes at once and the camera is back on the player; the new mode keeps the controls.</summary>
        void ModeChanged(SidGame.GameMode from, SidGame.GameMode to)
        {
            if (active && from == SidGame.GameMode.Overview && to != SidGame.GameMode.Overview) End(false);
        }

        // ---------------------------------------------------------------- in and out
        /// <summary>Why the overview can't open right now (null: it can).</summary>
        public static string Blocked()
        {
            var g = SidGame.I; var pl = SidPlayer.I;
            if (!g || !g.Started || !SidCamera.I || !pl) return "Town Overview opens once you're in town.";
            if (SidTutorial.Active && !SidTutorial.TownAllowed) return "We’ll try Town view at the end of the tour.";
            if (g.Mode != SidGame.GameMode.Play) return "Close what's open first, then press C for Town Overview.";
            if ((pl.InVehicle || pl.Aboard || pl.RidingIn || SidVehicle.Inside) && !SidCarCall.DrivingRoute(SidVehicle.Driving)) return "Town view is available on foot or during auto-drive.";
            if (pl.InInterior || pl.Indoors || SidHomeGarden.InGarden) return "Step outside to look over the town.";
            return null;
        }

        /// <summary>Open the overview from play.  False, with a note why, when it can't.</summary>
        public static bool Enter()
        {
            var why = Blocked();
            if (why != null) { SidHUD.I?.Toast(why, SidUI.Coral, 3); return false; }
            Ensure();
            I.Begin();
            return true;
        }
        /// <summary>Settings ▸ Controls ▸ Camera view picked Town Overview while the pause menu was up: it opens as soon as
        /// the game is back in play.</summary>
        public static bool Pending { get; private set; }

        /// <summary>Settings ▸ Controls ▸ Camera view: Follow (true: back down now, or no overview waiting) or Town
        /// Overview (now in play, or once the pause menu closes; on the title screen there is no town to look over).</summary>
        public static void Choose(bool overview)
        {
            var g = SidGame.I;
            if (!overview) { Pending = false; if (Active) Exit(); return; }
            if (Active || Pending) return;
            if (g && g.Mode == SidGame.GameMode.Play) { Enter(); return; }
            if (!g || !g.Started) { SidHUD.I?.Toast("Town Overview opens once you're in town.", SidUI.Coral, 3); return; }
            Ensure(); Pending = true;
            SidHUD.I?.Toast("Town Overview opens when you go back to the game.", SidUI.Sea, 3);
        }

        /// <summary>Back to the Follow view: the camera glides down to the player.  (Already on its way: true.)</summary>
        public static bool Exit()
        {
            if (!Active) return false;
            I.StartReturn();
            return true;
        }

        /// <summary>Join intro for singleplayer and multiplayer: start already looking over the town (no pins), hold
        /// briefly, then glide into Follow.  False when the player is indoors/in a vehicle, Reduce motion is on, or the
        /// camera isn't ready — the caller then fades straight into play.</summary>
        public static bool BeginArrival()
        {
            var g = SidGame.I; var pl = SidPlayer.I;
            if (!g || !SidCamera.I || !pl) return false;
            if (SidAccount.Automated || SidTutorial.Active) return false;
            if (pl.InVehicle || pl.Aboard || pl.RidingIn || SidVehicle.Inside) return false;
            if (pl.InInterior || pl.Indoors || SidHomeGarden.InGarden) return false;
            if (SidSave.Settings != null && SidSave.Settings.reduceMotion) return false;
            Ensure();
            I.StartArrival();
            return true;
        }

        void Begin()
        {
            var c = SidCamera.I; var t = c.transform; var pl = SidPlayer.I;
            overviewCar = SidVehicle.Driving;
            SidCamera.I.StopCinematic();
            if (!overviewCar) pl.HoldStill();
            PlayerWasAt = pl.transform.position;
            savedPitch = c.pitch; savedDistance = c.distance;
            // start from the play camera exactly as it is on screen, then rise from there
            var pivot = pl.transform.position + Vector3.up * 1.4f;
            yaw = c.yaw; pitch = Mathf.Clamp(t.eulerAngles.x > 180 ? t.eulerAngles.x - 360 : t.eulerAngles.x, 5, MaxPitch);
            dist = Mathf.Max(2f, Vector3.Distance(t.position, pivot));
            focus = pivot; groundY = pl.transform.position.y; fov = c.cam.fieldOfView;
            // Leave the roundabout in the lower left with the waterfront in front and the town beyond.
            SidCozyData.Load();
            wantFocus = SidCozyData.Roundabout + new Vector3(-32f, 0, 18f);
            wantYaw = StartYaw; wantPitch = StartPitch; wantDist = StartDistance;
            if (SidTutorial.TownAllowed && SidHousing.I && SidHousing.I.Mine?.outside)
            {
                wantFocus = SidHousing.I.Mine.outside.position;
                wantDist = 75f;
            }
            openFocus = focus; openYaw = yaw;
            openT = 0; openPitch = pitch; openDist = dist; openFov = fov;
            active = true; returning = false; arriving = false; dragPan = pressing = false; busy = false;
            enteredFrame = Time.frameCount;
            // the whole town has to fit in the picture, with its shadows
            savedFar = c.cam.farClipPlane; c.cam.farClipPlane = Mathf.Max(savedFar, 900f);
            savedShadows = QualitySettings.shadowDistance;
            SidGame.I.SetMode(SidGame.GameMode.Overview);
            c.mode = SidCamera.CamMode.Overview;
            // Esc: closes a building's card first, then glides back down
            escape = () => { if (!active || SidWindows.HasOpen) return false; if (card) { CloseCard(); return true; } if (!busy) StartReturn(); return true; };
            SidGame.EscapeHandlers.Add(escape);
            BuildMarkers();
            SidPov.RaiseViewChanged();
            Debug.Log("TOWN OVERVIEW on at " + PlayerWasAt.ToString("F2"));
        }

        /// <summary>Open already at the overview pose (no rise, no location pins), hide the HUD, then glide to Follow.</summary>
        void StartArrival()
        {
            var c = SidCamera.I; var pl = SidPlayer.I;
            pl.HoldStill();
            PlayerWasAt = pl.transform.position;
            if (SidPov.Click)
            {
                float zoom = Mathf.Clamp(SidSave.Settings.viewZoom <= 0 ? 1 : SidSave.Settings.viewZoom, SidPov.MinZoom, SidPov.MaxZoom);
                savedPitch = SidPov.Follow.pitch; savedDistance = SidPov.Follow.distance * zoom;
            }
            else { savedPitch = c.pitch; savedDistance = c.distance; }
            SidCozyData.Load();
            wantFocus = SidCozyData.Roundabout + new Vector3(-32f, 0, 18f);
            wantYaw = StartYaw; wantPitch = StartPitch; wantDist = StartDistance;
            focus = wantFocus; yaw = wantYaw; pitch = wantPitch; dist = wantDist; fov = Fov;
            groundY = GroundY(focus); focus.y = groundY; wantFocus.y = groundY;
            openT = 1; openFocus = focus; openYaw = yaw; openPitch = pitch; openDist = dist; openFov = fov;
            active = true; returning = false; arriving = true; dragPan = pressing = false; busy = true;
            enteredFrame = Time.frameCount;
            arriveHold = 0.9f;
            savedFar = c.cam.farClipPlane; c.cam.farClipPlane = Mathf.Max(savedFar, 900f);
            savedShadows = QualitySettings.shadowDistance;
            SidGame.I.SetMode(SidGame.GameMode.Overview);
            c.mode = SidCamera.CamMode.Overview;
            Place(c, focus, yaw, pitch, dist, fov, 1);
            // Esc skips the hold and starts the glide; no building cards during the join intro
            escape = () =>
            {
                if (!active || SidWindows.HasOpen) return false;
                if (arriving && !returning) { arriveHold = 0; StartReturn(); return true; }
                if (!busy) StartReturn();
                return true;
            };
            SidGame.EscapeHandlers.Add(escape);
            // no BuildMarkers: the join intro shows the town only
            if (SidHUD.I) SidHUD.I.SetVisible(false);
            SidPov.RaiseViewChanged();
            Debug.Log("TOWN OVERVIEW arrival at " + PlayerWasAt.ToString("F2"));
        }

        /// <summary>The glide back down to the player: high over the town it first travels, then comes down.</summary>
        void StartReturn()
        {
            if (!active || returning) return;
            returning = true; arriving = false; dragPan = pressing = false; backT = 0;
            // join intro kept busy to block pins/input; clear it so the hand-over matches a normal Exit
            busy = false;
            CloseCard();
            backFocus = focus; backYaw = yaw; backPitch = pitch; backDist = dist; backFov = fov;
            if (SidPov.Click)
            {
                float zoom = Mathf.Clamp(SidSave.Settings.viewZoom <= 0 ? 1 : SidSave.Settings.viewZoom, SidPov.MinZoom, SidPov.MaxZoom);
                toPitch = SidPov.Follow.pitch; toDist = SidPov.Follow.distance * zoom;
            }
            else { toPitch = savedPitch; toDist = savedDistance; }
            float travel = SidPlayer.I ? Flat(SidPlayer.I.transform.position - focus).magnitude : 0;
            backTime = Mathf.Clamp(0.7f + travel / 450f + Mathf.Log(Mathf.Max(1, backDist / toDist)) * 0.08f, 0.7f, 1.5f);
        }

        /// <summary>Close.  <paramref name="backToPlay"/>: the glide has landed, play resumes; otherwise another mode took
        /// over and the camera simply goes back to the player.</summary>
        void End(bool backToPlay)
        {
            if (!active) return;
            overviewCar = null;
            active = false; returning = false; arriving = false; dragPan = pressing = false; busy = false;
            SidGame.EscapeHandlers.Remove(escape);
            DestroyUI();
            var c = SidCamera.I;
            if (c)
            {
                if (c.cam && savedFar > 0) c.cam.farClipPlane = savedFar;
                if (backToPlay) c.HandBack(yaw, toPitch, toDist, fov);
                else { if (c.mode == SidCamera.CamMode.Overview) c.mode = SidCamera.CamMode.Follow; c.yaw = yaw; c.pitch = savedPitch; c.distance = savedDistance; c.Snap(); }
            }
            if (savedShadows > 0) QualitySettings.shadowDistance = savedShadows;
            savedFar = savedShadows = -1;
            if (backToPlay && SidGame.I && SidGame.I.Mode == SidGame.GameMode.Overview) SidGame.I.SetMode(SidGame.GameMode.Play);
            SidPov.RaiseViewChanged();
            var pl = SidPlayer.I;
            Debug.Log("TOWN OVERVIEW off" + (pl ? ", the player moved " + Vector3.Distance(pl.transform.position, PlayerWasAt).ToString("0.000") + " m meanwhile" : ""));
        }

        // ---------------------------------------------------------------- turning from the HUD
        /// <summary>The HUD's turn buttons: a click turns an eighth of the way round (it glides there).</summary>
        public static void Turn(float degrees) { if (Active && !I.returning) { I.wantYaw += degrees; Turns++; } }
        /// <summary>How often the view has been turned (Summer's tour waits for a first turn).</summary>
        internal static int Turns { get; private set; }

        // ---------------------------------------------------------------- the camera (SidCamera.LateUpdate hands it over)
        internal static void Drive(SidCamera c) { if (I && I.active) I.DriveCamera(c); }

        void Update()
        {
            if (Pending && !active)
            {
                var g = SidGame.I;
                if (!g || !g.Started || g.Mode == SidGame.GameMode.Menu) Pending = false;
                else if (g.CanUseGameplayInput) { Pending = false; if (Enter()) SidHUD.I?.Toast("Camera view: " + SidPov.CurrentName, SidUI.Sea, 2f); }
            }
            if (!active) return;
            if (!SidGame.I || SidGame.I.Mode != SidGame.GameMode.Overview) { End(false); return; }
            if (returning || busy || Time.frameCount == enteredFrame || SidWindows.HasOpen) return;      // (the C that opened it)
            if (Input.GetKeyDown(KeyCode.C) && !SidSlideTour.Locked) { SidPov.SetView(SidPov.ViewMode.Follow); return; }
        }

        void DriveCamera(SidCamera c)
        {
            float dt = Mathf.Min(Time.unscaledDeltaTime, 0.1f);
            var pl = SidPlayer.I;
            if (returning) { Glide(c, dt, pl); return; }
            if (arriving)
            {
                // hold over the town with no UI, then glide into Follow
                arriveHold -= dt;
                groundY = Mathf.Lerp(groundY, GroundY(focus), 1 - Mathf.Exp(-2.5f * dt));
                focus.y = Mathf.Lerp(focus.y, groundY, 1 - Mathf.Exp(-6f * dt));
                Place(c, focus, yaw, pitch, dist, fov, 1);
                float arrivalShadowDistance = Mathf.Min(dist * 1.6f + 40f, 320f);
                QualitySettings.shadowDistance = Mathf.Max(savedShadows > 0 ? savedShadows : 0, arrivalShadowDistance);
                if (arriveHold <= 0) StartReturn();
                return;
            }
            bool overUI = SidPov.PointerOverUI;
            bool input = Time.frameCount != enteredFrame && !SidWindows.HasOpen && !busy;
            wantYaw += TestTurn;
            float zoom = TestZoom;
            if (input && !overUI) zoom += Input.GetAxis("Mouse ScrollWheel") * 2.5f;
            if (zoom != 0) wantDist = Mathf.Clamp(wantDist * Mathf.Exp(-zoom), MinDistance, MaxDistance);
            if (TestPan != Vector2.zero)
                wantFocus += Quaternion.Euler(0, yaw, 0) * new Vector3(TestPan.x, 0, TestPan.y);
            // ---- the left button: a click picks the building under the pointer (SidTownOverviewPick); moved more than a few
            // pixels while held, it holds the ground it went down on and drags it instead (a map on a table)
            if (input && Input.GetMouseButtonDown(0) && !overUI) { pressing = true; pressAt = Input.mousePosition; grabbed = GroundUnderPointer(c, out grab); }
            if (pressing && !dragPan && grabbed && ((Vector2)Input.mousePosition - pressAt).magnitude > DragPixels) dragPan = true;
            if (pressing && Input.GetMouseButtonUp(0))
            {
                if (!dragPan && input && !overUI) ClickAt(c, Input.mousePosition);
                pressing = false;
            }
            if (!Input.GetMouseButton(0)) dragPan = pressing = false;
            if (input && TestPress) { TestPress = false; if (TestPointer.HasValue) ClickAt(c, TestPointer.Value); }
            if (input && dragPan && GroundUnderPointer(c, out var now))
            {
                var d = grab - now; d.y = 0;
                wantFocus = ClampToTown(focus + d);
                openFocus = wantFocus;     // keep the new pan position if the opening glide is still in progress
            }
            wantFocus = ClampToTown(wantFocus);
            // ---- glide towards where the view is going
            float k = 1 - Mathf.Exp(-6f * dt);
            if (openT < 1)
            {
                // opening: one rise from the play camera, easing in and out over OpenTime (the distance eased on its
                // square root, so it neither lurches at the start nor rushes at the end)
                openT = Mathf.Min(1, openT + dt / OpenTime);
                float e = Mathf.SmoothStep(0, 1, openT);
                focus = dragPan ? wantFocus : Vector3.Lerp(openFocus, wantFocus, e);
                yaw = Mathf.LerpAngle(openYaw, wantYaw, e);
                pitch = Mathf.Lerp(openPitch, wantPitch, e);
                float s = Mathf.Lerp(Mathf.Sqrt(openDist), Mathf.Sqrt(wantDist), e); dist = s * s;
                fov = Mathf.Lerp(openFov, Fov, e);
            }
            else
            {
                focus = Vector3.Lerp(focus, wantFocus, dragPan ? 1 : k);
                yaw = Mathf.LerpAngle(yaw, wantYaw, k);
                float rise = 1 - Mathf.Exp(-3.2f * dt);
                pitch = Mathf.Lerp(pitch, wantPitch, rise);
                dist = Mathf.Exp(Mathf.Lerp(Mathf.Log(dist), Mathf.Log(wantDist), rise));
                fov = Mathf.Lerp(fov, Fov, rise);
            }
            // the point looked at rests on the ground (or the sea) under it
            groundY = Mathf.Lerp(groundY, GroundY(focus), 1 - Mathf.Exp(-2.5f * dt));
            focus.y = Mathf.Lerp(focus.y, groundY, k); wantFocus.y = groundY;
            Place(c, focus, yaw, pitch, dist, fov, 1);
            // far out, shadows have to reach the whole picture
            float shade = Mathf.Min(dist * 1.6f + 40f, 320f);
            QualitySettings.shadowDistance = Mathf.Max(savedShadows > 0 ? savedShadows : 0, shade);
            // Project the pins before hit-testing the pointer against them.
            UpdateUI(c);
            Hover(c, input && !dragPan, overUI);
        }

        /// <summary>How far the pointer may move while the left button is held and still count as a click.</summary>
        static float DragPixels => Mathf.Max(6f, Screen.height * 0.006f);

        /// <summary>Back down to the player: travel first (staying high), then come down to the Follow view's height.</summary>
        void Glide(SidCamera c, float dt, SidPlayer pl)
        {
            backT = Mathf.Min(1, backT + dt / backTime);
            var to = pl ? pl.transform.position + Vector3.up * 1.4f : backFocus;
            float move = Mathf.SmoothStep(0, 1, Mathf.Clamp01(backT / 0.75f));
            float down = Mathf.SmoothStep(0, 1, Mathf.Clamp01((backT - 0.2f) / 0.8f));
            focus = Vector3.Lerp(backFocus, to, move);
            pitch = Mathf.Lerp(backPitch, toPitch, down);
            dist = Mathf.Exp(Mathf.Lerp(Mathf.Log(Mathf.Max(0.5f, backDist)), Mathf.Log(Mathf.Max(0.5f, toDist)), down));
            fov = Mathf.Lerp(backFov, SidPov.Click ? SidPov.Follow.fov : SidCamera.FollowFov, down);
            yaw = backYaw;
            // the clearance over roofs lets go as it lands, so the hand-over to the Follow view is seamless
            Place(c, focus, yaw, pitch, dist, fov, 1 - Mathf.SmoothStep(0.55f, 1f, backT));
            UpdateUI(c);
            if (backT >= 1) End(true);
        }

        /// <summary>Put the camera <paramref name="d"/> metres back from <paramref name="at"/>, at least
        /// <see cref="Clearance"/> above whatever is under it (weighted by <paramref name="keepClear"/>).</summary>
        static void Place(SidCamera c, Vector3 at, float yawDeg, float pitchDeg, float d, float lens, float keepClear)
        {
            var rot = Quaternion.Euler(pitchDeg, yawDeg, 0);
            var pos = at + rot * Vector3.back * d;
            if (keepClear > 0)
            {
                float need = SurfaceY(pos) + Clearance;
                if (pos.y < need)
                {
                    // raised over a roof: still look at the same point (unraised this is the same rotation, so no jump)
                    pos.y = Mathf.Lerp(pos.y, need, keepClear);
                    var look = at - pos;
                    if (look.sqrMagnitude > 0.01f) rot = Quaternion.LookRotation(look);
                }
            }
            c.transform.SetPositionAndRotation(pos, rot);
            c.cam.fieldOfView = lens;
            c.cam.nearClipPlane = Mathf.Clamp(d * 0.01f, 0.15f, 1.5f);
        }

        // ---------------------------------------------------------------- the ground
        static Vector3 Flat(Vector3 v) { v.y = 0; return v; }
        static float Sea => SidWorld.I ? SidWorld.I.seaY : -1.7f;

        /// <summary>The top of whatever stands at this spot (roofs and trees included), or the sea.</summary>
        static float SurfaceY(Vector3 p)
        {
            return Physics.Raycast(new Vector3(p.x, 400f, p.z), Vector3.down, out var hit, 800f, Mask, QueryTriggerInteraction.Ignore)
                ? Mathf.Max(hit.point.y, Sea) : Sea;
        }
        /// <summary>The ground the view rests on: like <see cref="SurfaceY"/>, but a roof only lifts it a little.</summary>
        static float GroundY(Vector3 p)
        {
            float top = SurfaceY(p);
            float player = SidPlayer.I ? SidPlayer.I.transform.position.y : 0;
            return Mathf.Clamp(top, Sea, Mathf.Max(player, Sea) + 6f);
        }

        /// <summary>The ground point under the mouse pointer, on the level the view rests on.</summary>
        bool GroundUnderPointer(SidCamera c, out Vector3 point)
        {
            point = default;
            var ray = c.cam.ScreenPointToRay(Input.mousePosition);
            var plane = new Plane(Vector3.up, new Vector3(0, focus.y, 0));
            if (!plane.Raycast(ray, out float t) || t > 3000f) return false;
            point = ray.GetPoint(t);
            return true;
        }

        /// <summary>Within the town map (SidMapMarkers.World), give or take <see cref="MapMargin"/>.</summary>
        static Vector3 ClampToTown(Vector3 p)
        {
            var w = SidMapMarkers.World;
            p.x = Mathf.Clamp(p.x, w.xMin - MapMargin, w.xMax + MapMargin);
            p.z = Mathf.Clamp(p.z, w.yMin - MapMargin, w.yMax + MapMargin);
            return p;
        }
    }
}
