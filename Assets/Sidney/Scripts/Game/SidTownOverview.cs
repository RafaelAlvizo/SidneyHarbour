using System;
using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>Town Overview: the second of the two camera views (SidPov.ViewMode).  C, the HUD's View button or
    /// Settings ▸ Controls ▸ Camera view lift the camera high over Sidney Harbour so you can look round the whole town,
    /// while your character stays exactly where you left it.
    ///
    /// * Its own game mode (<see cref="SidGame.GameMode.Overview"/>), the way photo mode has one: every gameplay control
    ///   (walking, clicking to walk, E, the car, the phone keys) is off, so the character cannot move.  The HUD, the town
    ///   clock, voice chat and the online session carry on; nothing is sent to other players, who simply see you
    ///   standing where you were.  The player's position is never written here.
    /// * The camera (<see cref="SidCamera.CamMode.Overview"/>) looks down at a point on the ground: drag with the left
    ///   mouse button (or W A S D / the arrow keys) to pan, drag with the right button (or Q / R, the HUD's arrows) to
    ///   turn and tilt, roll the wheel (or + / −) to zoom; it zooms out only as far as the town still reads well.  Space
    ///   brings it back over your character.  It stays inside the town map and keeps above roofs and the ground, so it
    ///   never clips into buildings.  The little "Camera" menu at the bottom right does the same with buttons, and a
    ///   click on a building opens a card of what you can do there (SidTownOverviewPick.cs).
    /// * Leaving (C, Esc, the View button, Settings) glides the camera back down to your character and hands it to the
    ///   Follow view at the same heading, with the controls back in your hands.  Anything else that takes over (a window,
    ///   the pause menu, the phone, an invitation) closes it straight away and the camera is back on you.</summary>
    public sealed partial class SidTownOverview : MonoBehaviour
    {
        public static SidTownOverview I;
        /// <summary>Town Overview is on (including the glide back down to the player).</summary>
        public static bool Active => I && I.active;
        /// <summary>Gliding back down to the player (the controls come back when it lands).</summary>
        public static bool Returning => I && I.active && I.returning;

        /// <summary>How far the camera stands back from the point it looks at: nearest, farthest, on opening.</summary>
        public const float MinDistance = 14f, MaxDistance = 150f, StartDistance = 75f;      // (farther out the town turns to specks)
        /// <summary>Degrees it looks down: shallowest, steepest, on opening.  Low and slanted, like a city builder's
        /// camera (Rafa's reference pictures): the fronts of the buildings show and the town runs off towards the
        /// horizon, rather than a map seen from straight above.</summary>
        public const float MinPitch = 24f, MaxPitch = 62f, StartPitch = 36f;
        public const float Fov = 50f;
        /// <summary>Seconds the opening rise takes: one calm move from the play camera up to the overview.</summary>
        public const float OpenTime = 2f;
        /// <summary>The lens keeps at least this far above whatever is under it (a roof, a tree, the ground).</summary>
        public const float Clearance = 3f;
        /// <summary>How far past the town map's edges the view may wander.</summary>
        const float MapMargin = 40f;
        static readonly int Mask = ~(1 << 4) & ~(1 << 2) & ~(1 << 8);

        // ---------------------------------------------------------------- state
        bool active, returning, dragPan, dragTurn, pressing, grabbed;
        Vector2 pressAt;         // where the left button went down: a click if it comes up close by, else a drag
        int enteredFrame;
        Func<bool> escape;
        // where the camera is now, and where pan / turn / zoom are taking it (it glides there)
        Vector3 focus, wantFocus; float yaw, wantYaw, pitch, wantPitch, dist, wantDist, fov, groundY;
        Vector3 grab;            // the ground point held by a left-drag
        // the glide back down
        float backT, backTime; Vector3 backFocus; float backYaw, backPitch, backDist, backFov, toPitch, toDist;
        // the rise on opening
        float openT = 1, openPitch, openDist, openFov;
        // the play camera as it was, for the automated runs' classic camera (point and click glides back to Follow)
        float savedPitch, savedDistance, savedFar = -1, savedShadows = -1;
        /// <summary>Where the character stood when the overview opened (it must still be there: tests).</summary>
        public static Vector3 PlayerWasAt { get; private set; }

        /// <summary>Tests: input added each frame — pan (x right, y forward, metres), turn and tilt (degrees), zoom (a
        /// factor: 0.1 is ten percent closer).</summary>
        internal static Vector2 TestPan; internal static float TestTurn, TestTilt, TestZoom;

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
            if (SidTutorial.Active) return "Town Overview opens once you're in Sidney Harbour.";
            if (g.Mode != SidGame.GameMode.Play) return "Close what's open first, then press C for Town Overview.";
            if (pl.InVehicle || pl.Aboard || pl.RidingIn || SidVehicle.Inside) return "Step out first to look over the town.";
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

        void Begin()
        {
            var c = SidCamera.I; var t = c.transform; var pl = SidPlayer.I;
            pl.HoldStill();                                      // a walk under way stops here, on the spot
            PlayerWasAt = pl.transform.position;
            savedPitch = c.pitch; savedDistance = c.distance;
            // start from the play camera exactly as it is on screen, then rise from there
            var pivot = pl.transform.position + Vector3.up * 1.4f;
            yaw = c.yaw; pitch = Mathf.Clamp(t.eulerAngles.x > 180 ? t.eulerAngles.x - 360 : t.eulerAngles.x, 5, MaxPitch);
            dist = Mathf.Max(2f, Vector3.Distance(t.position, pivot));
            focus = pivot; groundY = pl.transform.position.y; fov = c.cam.fieldOfView;
            wantFocus = new Vector3(focus.x, groundY, focus.z); wantYaw = yaw; wantPitch = StartPitch; wantDist = StartDistance;
            openT = 0; openPitch = pitch; openDist = dist; openFov = fov;
            active = true; returning = false; dragPan = dragTurn = pressing = false; busy = false;
            enteredFrame = Time.frameCount;
            // the whole town has to fit in the picture, with its shadows
            savedFar = c.cam.farClipPlane; c.cam.farClipPlane = Mathf.Max(savedFar, 900f);
            savedShadows = QualitySettings.shadowDistance;
            SidGame.I.SetMode(SidGame.GameMode.Overview);
            c.mode = SidCamera.CamMode.Overview;
            // Esc: closes a building's card first, then glides back down
            escape = () => { if (!active || SidWindows.HasOpen) return false; if (card) { CloseCard(); return true; } if (!busy) StartReturn(); return true; };
            SidGame.EscapeHandlers.Add(escape);
            BuildMenu();
            SidPov.RaiseViewChanged();
            Debug.Log("TOWN OVERVIEW on at " + PlayerWasAt.ToString("F2"));
        }

        /// <summary>The glide back down to the player: high over the town it first travels, then comes down.</summary>
        void StartReturn()
        {
            if (!active || returning) return;
            returning = true; dragPan = dragTurn = pressing = false; backT = 0;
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
            active = false; returning = false; dragPan = dragTurn = pressing = false;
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
        public static void Turn(float degrees) { if (Active && !I.returning) I.wantYaw += degrees; }
        /// <summary>A turn button kept pressed: this many degrees, this frame.</summary>
        public static void TurnHeld(float degrees) { if (Active && !I.returning) { I.wantYaw += degrees; I.yaw += degrees; } }
        /// <summary>Space: back over the player's character (still in the overview).</summary>
        public static void Recentre() { if (Active && !I.returning && SidPlayer.I) { var p = SidPlayer.I.transform.position; I.wantFocus = new Vector3(p.x, p.y, p.z); } }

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
            if (Input.GetKeyDown(KeyCode.C)) { SidPov.SetView(SidPov.ViewMode.Follow); return; }
            if (Input.GetKeyDown(KeyCode.Space)) Recentre();
        }

        void DriveCamera(SidCamera c)
        {
            float dt = Mathf.Min(Time.unscaledDeltaTime, 0.1f);
            var pl = SidPlayer.I;
            if (returning) { Glide(c, dt, pl); return; }
            var st = SidSave.Settings;
            bool overUI = SidPov.PointerOverUI;
            bool input = Time.frameCount != enteredFrame && !SidWindows.HasOpen && !busy;
            // ---- turn and tilt: right (or middle) drag, Q / R
            float turn = TestTurn, tilt = TestTilt;
            if (input)
            {
                if ((Input.GetMouseButtonDown(1) || Input.GetMouseButtonDown(2)) && !overUI) dragTurn = true;
                if (!Input.GetMouseButton(1) && !Input.GetMouseButton(2)) dragTurn = false;
                if (dragTurn)
                {
                    turn += Input.GetAxis("Mouse X") * 2.2f * st.mouse;
                    tilt += -Input.GetAxis("Mouse Y") * 1.6f * st.mouse;
                }
                if (Input.GetKey(KeyCode.Q)) turn -= 90 * dt;
                if (Input.GetKey(KeyCode.R)) turn += 90 * dt;
                if (Input.GetKey(KeyCode.PageUp)) tilt -= 40 * dt;
                if (Input.GetKey(KeyCode.PageDown)) tilt += 40 * dt;
            }
            if (turn != 0) { wantYaw += turn; if (dragTurn) yaw += turn; }          // (a drag turns at once; keys glide)
            wantPitch = Mathf.Clamp(wantPitch + tilt, MinPitch, MaxPitch);
            // ---- zoom: the wheel, + / −
            float zoom = TestZoom;
            if (input)
            {
                if (!overUI) zoom += Input.GetAxis("Mouse ScrollWheel") * 2.5f;
                if (Input.GetKey(KeyCode.Equals) || Input.GetKey(KeyCode.KeypadPlus)) zoom += 1.2f * dt;
                if (Input.GetKey(KeyCode.Minus) || Input.GetKey(KeyCode.KeypadMinus)) zoom -= 1.2f * dt;
            }
            if (zoom != 0) wantDist = Mathf.Clamp(wantDist * Mathf.Exp(-zoom), MinDistance, MaxDistance);
            // ---- pan: the keys move the view along the ground, faster the further out it is
            var level = Quaternion.Euler(0, yaw, 0);
            Vector2 keys = TestPan / Mathf.Max(dt, 1e-4f) / PanSpeed;
            if (input)
            {
                if (Input.GetKey(KeyCode.W) || Input.GetKey(KeyCode.UpArrow)) keys.y += 1;
                if (Input.GetKey(KeyCode.S) || Input.GetKey(KeyCode.DownArrow)) keys.y -= 1;
                if (Input.GetKey(KeyCode.D) || Input.GetKey(KeyCode.RightArrow)) keys.x += 1;
                if (Input.GetKey(KeyCode.A) || Input.GetKey(KeyCode.LeftArrow)) keys.x -= 1;
            }
            if (keys.sqrMagnitude > 0)
            {
                float fast = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift) ? 2.5f : 1f;
                if (TestPan == Vector2.zero && keys.sqrMagnitude > 1) keys.Normalize();
                wantFocus += level * new Vector3(keys.x, 0, keys.y) * PanSpeed * fast * dt;
            }
            // ---- the left button: a click picks the building under the pointer (SidTownOverviewPick); moved more than a few
            // pixels while held, it holds the ground it went down on and drags it instead (a map on a table)
            if (input && Input.GetMouseButtonDown(0) && !overUI) { pressing = true; pressAt = Input.mousePosition; grabbed = GroundUnderPointer(c, out grab); }
            if (pressing && !dragPan && grabbed && ((Vector2)Input.mousePosition - pressAt).magnitude > DragPixels) dragPan = true;
            if (pressing && Input.GetMouseButtonUp(0))
            {
                if (!dragPan && input) ClickAt(c, Input.mousePosition);
                pressing = false;
            }
            if (!Input.GetMouseButton(0)) dragPan = pressing = false;
            if (input && TestPress) { TestPress = false; if (TestPointer.HasValue) ClickAt(c, TestPointer.Value); }
            if (dragPan && GroundUnderPointer(c, out var now))
            {
                var d = grab - now; d.y = 0;
                wantFocus += d; focus += d;                         // (no glide: the ground stays under the pointer)
            }
            wantFocus = ClampToTown(wantFocus);
            // ---- glide towards where the view is going
            float k = 1 - Mathf.Exp(-6f * dt);
            focus = Vector3.Lerp(focus, wantFocus, dragPan ? 1 : k);
            yaw = Mathf.LerpAngle(yaw, wantYaw, k);
            if (openT < 1)
            {
                // opening: one rise from the play camera, easing in and out over OpenTime (the distance eased on its
                // square root, so it neither lurches at the start nor rushes at the end)
                openT = Mathf.Min(1, openT + dt / OpenTime);
                float e = Mathf.SmoothStep(0, 1, openT);
                pitch = Mathf.Lerp(openPitch, wantPitch, e);
                float s = Mathf.Lerp(Mathf.Sqrt(openDist), Mathf.Sqrt(wantDist), e); dist = s * s;
                fov = Mathf.Lerp(openFov, Fov, e);
            }
            else
            {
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
            // what the pointer is on (named beside it by the HUD), and the menu and the card where they belong
            Hover(c, input && !dragPan && !dragTurn, overUI);
            UpdateUI(c);
        }

        /// <summary>How far the pointer may move while the left button is held and still count as a click.</summary>
        static float DragPixels => Mathf.Max(6f, Screen.height * 0.006f);

        float PanSpeed => Mathf.Clamp(dist * 0.6f, 10f, 140f);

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
