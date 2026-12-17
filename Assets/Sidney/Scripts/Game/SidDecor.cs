using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Rendering;

namespace SidneyHarbor.Game
{
    /// <summary>Decorate mode (Update 2.0), for whichever home you're standing in (the cottage or a plot house,
    /// through its SidHomeContext).  Browse: point at a piece (gold outline) and click to pick it up, or choose
    /// one from the tray.  Holding: the piece becomes a see-through ghost that glides to a snapped pose on the
    /// interior grid (Ctrl = fine), flush against walls, hung on walls or stood on table tops, with a green or
    /// coral footprint and the reason when it doesn't fit; click to set it down (the snapped pose is what is
    /// saved), R / wheel turns it, Delete puts it away (always back in the bag), Esc puts it back where it was.
    /// Things standing on a table travel with it.  The camera looks square-on into the room you're in, fitted so the
    /// whole room shows above the tray, and orbits a room-centred pivot (right-drag, Q / E a quarter turn, Tab from
    /// above, WASD, wheel) with the walls in front cut away; leaving puts the camera, the cursor and your body back
    /// exactly as they were.  Time stands still meanwhile, and anything else taking over the mode ends it cleanly.</summary>
    public class SidDecor : MonoBehaviour
    {
        public static SidDecor I;
        public static bool Active => I && I.ctx != null;
        public static SidHomeContext Ctx => I ? I.ctx : null;
        /// <summary>Id of the piece in hand ("" when nothing is held).</summary>
        public static string HeldItem => I && I.held ? I.held.item : "";
        /// <summary>The piece in hand (null when none): the cut-away never hides it.</summary>
        public static SidFurniture Held => I ? I.held : null;
        /// <summary>The decorating screen while it is up (Summer's tour points at its tabs and tiles).</summary>
        internal static SidDecorUI Ui => Active ? I.ui : null;
        /// <summary>Why the last test call (TestPlace / TestMove / TestStore) was refused.</summary>
        public static string LastTestError;

        enum Hold { None, New, Move }
        SidHomeContext ctx;
        SidDecorUI ui;
        Hold hold; SidFurniture held; SidItem heldItem; Bounds heldBounds;
        SidPose target, original, checkedPose; bool hasTarget, hasChecked, ghostShown; string why;
        float wantYaw;
        string refusal; float refusalUntil;
        readonly List<SidFurniture> carried = new List<SidFurniture>();
        readonly List<Vector4> carriedRel = new List<Vector4>();      // offset (host frame) and yaw of what rides on a table
        SidFurniture hover; string hoverLine;

        // camera, in the home's frame (SidCamera does the damping).  The view looks square-on into a room (yaw a
        // multiple of 90° in the home's frame) from a moderate height, and stands back just far enough for the whole
        // room (its floor and the tops of its far walls) to fit the screen above the tray: fitDist.  The wheel zooms
        // relative to that (zoom = dist / fitDist), so turning to another side or toggling the top view keeps it.
        Vector3 pivot; float viewYaw, pitch = DefaultPitch, dist = 9, fitDist = 9, zoom = 1; Rect area, focusRoom;
        Vector2 anchor; float fitAspect;
        public const float DefaultPitch = 50, TopPitch = 80, MinPitch = 35, MaxPitch = 82;
        /// <summary>How far the wheel zooms in and out of the fitted view.</summary>
        const float ZoomIn = 0.45f, ZoomOut = 1.7f;
        /// <summary>The fitted pivot may sit this far off the room's middle (so the view can centre it), and panning
        /// may take it as far past the walls.</summary>
        const float PivotSlack = 1.6f;
        float camYaw0, camPitch0, camDist0; bool fp0;
        readonly List<Renderer> bodyHidden = new List<Renderer>();
        int enteredFrame = -10, exitedFrame = -10;
        bool ending;

        // looks
        Material ghostMat, lineMat, markMat; bool madeMats;
        struct Swap { public Renderer r; public Material[] mats; public ShadowCastingMode shadows; public SidFurniture owner; }
        readonly List<Swap> swaps = new List<Swap>();
        readonly Dictionary<int, Material[]> ghostArrays = new Dictionary<int, Material[]>();
        MaterialPropertyBlock mpb;
        GameObject outline, marks; Mesh outlineMesh, marksMesh; SidItem outlineItem; bool outlineWall;
        static readonly RaycastHit[] rayHits = new RaycastHit[32];
        static readonly int TintId = Shader.PropertyToID("_Tint"), MainTexId = Shader.PropertyToID("_MainTex"), ColorId = Shader.PropertyToID("_Color"), FlatId = Shader.PropertyToID("_Flat");
        static readonly Color Fits = new Color(0.42f, 0.82f, 0.6f, 0.58f), NoFit = new Color(0.96f, 0.42f, 0.36f, 0.62f), Pointing = new Color(1f, 0.8f, 0.36f, 0.85f);
        static readonly Color FitsLine = new Color(0.36f, 0.86f, 0.6f, 0.95f), NoFitLine = new Color(0.98f, 0.4f, 0.32f, 0.95f);

        void Awake()
        {
            I = this;
            SidGame.EscapeHandlers.Add(OnEscape);
            SidGame.OnModeChanged += ModeChanged;
        }
        void OnDestroy()
        {
            if (I != this) return;
            SidGame.EscapeHandlers.Remove(OnEscape);
            SidGame.OnModeChanged -= ModeChanged;
            I = null;
        }

        /// <summary>Esc: a piece in hand goes back first; with empty hands it ends decorating.</summary>
        bool OnEscape()
        {
            if (!Active || !SidGame.I || SidGame.I.Mode != SidGame.GameMode.Decorate) return false;
            if (held) CancelHeld(); else End(false);
            return true;
        }
        /// <summary>Anything else taking over (a cutscene, sleep, the title screen) ends decorating cleanly; a window
        /// opened from here (buying) comes back to it.</summary>
        void ModeChanged(SidGame.GameMode from, SidGame.GameMode to)
        {
            if (!Active || ending || to == SidGame.GameMode.Decorate || to == SidGame.GameMode.Window) return;
            End(true);
        }

        // ------------------------------------------------------------ in and out
        /// <summary>The H key / phone / HUD route can decorate now (not on the frame decorating just ended).</summary>
        public bool CanBegin => !Active && Time.frameCount - exitedFrame >= 2;

        public void Begin(SidHomeContext home)
        {
            if (SidHouseSecurity.Gate(SidHouseAction.Decorate, () => Begin(home), home)) return;
            var g = SidGame.I; var pl = SidPlayer.I; var cam = SidCamera.I;
            if (!CanBegin || home == null || !home.layout || !home.frame || !g || !pl || !cam || !cam.cam) return;
            if (!madeMats) Materials();
            if (pl.IsSeated) pl.Stand();                         // never left sitting on a chair you then move
            if (SidTaxi.Coming || SidTaxi.Waiting) SidTaxi.Cancel();
            ctx = home; hold = Hold.None; held = null; hover = null; refusal = null;
            SidHouseSecurity.DecorBegin(home);
            camYaw0 = cam.yaw; camPitch0 = cam.pitch; camDist0 = cam.distance; fp0 = cam.firstPerson;
            if (ui == null) ui = new SidDecorUI(this);
            Frame(pl.transform.position, cam.transform.eulerAngles.y);
            enteredFrame = Time.frameCount;
            g.SetMode(SidGame.GameMode.Decorate);                // frees the cursor, stops the clock
            Push(); cam.BeginDecorate(ctx);
            Body(false);
            ui.Show(ctx); ui.SetState("browse");
            Marks();
            SidAudio.Play("ui_open", 0.5f, true);
            var s = SidSave.State;
            // (on Summer's tour her task card says what to click: the tip keeps for the next time)
            if (!s.Flag("decor_tips") && !SidTutorial.Active)
            {
                s.SetFlag("decor_tips");
                SidHUD.I?.Toast("Click a piece to pick it up, or choose one from the tray. Green means it fits.", SidUI.Sage, 6);
            }
        }

        /// <summary>Done (the button, H, Esc with empty hands).</summary>
        public void Finish() => End(false);
        /// <summary>Look at the home afresh (the garden just grew round you): re-fit the view, refresh the tray and header.</summary>
        public void Reframe()
        {
            if (!Active || !SidPlayer.I || !SidCamera.I) return;
            Frame(SidPlayer.I.transform.position, SidCamera.I.transform.eulerAngles.y);
            ui?.Refresh();
        }

        /// <summary>Leave decorating: whatever is in hand goes back, the camera, cursor and body are restored,
        /// you're never left standing inside a piece, and the home is saved.  force = something else changed the
        /// mode (or the game is restarting): don't fight it.</summary>
        public void End(bool force)
        {
            if (ctx == null || ending) return;
            ending = true;
            var home = ctx;
            try
            {
                // a piece still in hand where it fits stays there (Done right after choosing a spot is the same as clicking it);
                // one that doesn't fit goes back (a new one to the bag), and says so
                if (!force) SettleHeld();
                else if (held && HeldFits()) Commit(false);
                CancelHeld(); TestNoAim = false; dragging = false;
                // online, the host checks the whole arrangement again: if it would send it back, say which piece now
                // (and stay in decorate mode to move it) rather than lose everything after Done
                if (!force)
                {
                    var stop = SidHouseSecurity.Precheck(home);
                    if (stop != null) { SidHUD.I?.Toast(stop, SidUI.Coral, 7); SidAudio.Play("ui_error", 0.45f, true); return; }
                }
                HideOutline(); if (marks) marks.SetActive(false);
                hover = null;
                ui?.Hide();
                Body(true);
                var cam = SidCamera.I;
                if (cam) cam.EndDecorate(camYaw0, camPitch0, camDist0, fp0);
                Unstick(home);
                ctx = null; exitedFrame = Time.frameCount;
                var g = SidGame.I;
                if (g && g.Mode == SidGame.GameMode.Decorate) g.SetMode(SidGame.GameMode.Play);    // locks the cursor again
                Debug.Log("decor: done in " + home.id + " (" + (home.items != null ? home.items.Count : 0) + " pieces)");
                if (g && g.Started && !SidHouseSecurity.DecorEnd(home))
                {
                    SidHome.RewardCozy(home);
                    if (force) SidSave.Save(); else g.SaveNow(false);
                }
            }
            finally { ending = false; }
        }

        /// <summary>Start looking square-on into the room you're standing in, from the side nearest to the current view
        /// (unless another side frames the room much closer: a long kitchen is seen across, not down its length), at a
        /// moderate height, stood back just far enough to see all of it above the tray.  It used to look in across a
        /// corner (45° off the walls: the room read as a tilted diamond), steeply, with a fixed rule-of-thumb distance
        /// through a narrow lens that left the near half of the room under the tray.</summary>
        void Frame(Vector3 playerWorld, float camWorldYaw)
        {
            var L = ctx.layout;
            float x0 = float.MaxValue, z0 = float.MaxValue, x1 = float.MinValue, z1 = float.MinValue;
            foreach (var r in L.rooms) { x0 = Mathf.Min(x0, r.xMin); z0 = Mathf.Min(z0, r.yMin); x1 = Mathf.Max(x1, r.xMax); z1 = Mathf.Max(z1, r.yMax); }
            if (x1 <= x0) { x0 = -L.size.x / 2; x1 = L.size.x / 2; z0 = -L.size.y / 2; z1 = L.size.y / 2; }
            area = Rect.MinMaxRect(x0, z0, x1, z1);
            // a house shown room by room: the view stays over the room you are in
            var shown = SidRoomView.Of(ctx);
            if (shown) area = shown.CurrentRect;
            var lp = ctx.ToLocal(playerWorld);
            focusRoom = area;
            foreach (var r in L.rooms) if (r.Contains(new Vector2(lp.x, lp.z))) { focusRoom = r; break; }
            pitch = DefaultPitch; zoom = 1;
            float rel = ctx.YawToLocal(camWorldYaw), best = float.MaxValue;
            for (int k = 0; k < 4; k++) { sideFit[k] = Fit(focusRoom, k * 90, pitch, out _); best = Mathf.Min(best, sideFit[k]); }
            float pickTurn = float.MaxValue; viewYaw = 0;
            for (int k = 0; k < 4; k++)
            {
                if (sideFit[k] > best * 1.15f) continue;
                float turn = Mathf.Abs(Mathf.DeltaAngle(rel, k * 90));
                if (turn < pickTurn) { pickTurn = turn; viewYaw = k * 90; }
            }
            // keep the turn from the play camera short (LerpAngle takes the short way round anyway)
            viewYaw = rel + Mathf.DeltaAngle(rel, viewYaw);
            Refit(true);
        }
        readonly float[] sideFit = new float[4];

        /// <summary>Fit the view again at the current side and pitch (the zoom is kept): recentre = look at the middle
        /// of the room again, else only the distance changes (a resized window).</summary>
        void Refit(bool recentre)
        {
            if (ctx == null) return;
            fitDist = Fit(focusRoom, viewYaw, pitch, out var centre);
            if (recentre) pivot = centre;
            dist = fitDist * zoom;
        }

        /// <summary>The room the view is over now (WASD may have taken it into the next room of a whole-floor home).</summary>
        void FocusOnPivotRoom()
        {
            if (ctx == null || !ctx.layout) return;
            var p2 = new Vector2(pivot.x, pivot.z);
            foreach (var r in ctx.layout.rooms) if (r.Contains(p2) && (SidRoomView.Of(ctx) == null || r == area)) { focusRoom = r; return; }
        }

        /// <summary>Q / E: a quarter turn to the next side of the room, square-on again (after a free right-drag too).</summary>
        void Turn90(int dir)
        {
            FocusOnPivotRoom();
            viewYaw = Mathf.Round(viewYaw / 90) * 90 + 90 * dir;
            Refit(true);
        }

        /// <summary>The tray's turn buttons: face the next wall, as Q (-1) and E (+1) do.</summary>
        public void TurnView(int dir)
        {
            if (!Active || !SidGame.I || SidGame.I.Mode != SidGame.GameMode.Decorate) return;
            Turn90(dir); Push();
        }

        /// <summary>The wall the view faces, named from the front door (the frame's x runs right, z to the back),
        /// or "Free view" while a right-drag has it between two walls.</summary>
        public string Facing
        {
            get
            {
                float side = Mathf.Round(viewYaw / 90) * 90;
                if (Mathf.Abs(Mathf.DeltaAngle(viewYaw, side)) >= SettleAngle) return "Free view";
                switch (((int)(side / 90) % 4 + 4) % 4)
                {
                    case 0: return "Back wall";
                    case 1: return "Right wall";
                    case 2: return "Front wall";
                    default: return "Left wall";
                }
            }
        }

        /// <summary>Letting go of a right-drag close to a side settles the view square-on to it.</summary>
        void Settle()
        {
            float side = Mathf.Round(viewYaw / 90) * 90;
            if (Mathf.Abs(Mathf.DeltaAngle(viewYaw, side)) < SettleAngle) viewYaw = side;
        }
        const float SettleAngle = 12;

        /// <summary>The camera's height over the floor at the pivot (SidCamera looks at pivot + this).</summary>
        const float PivotHeight = 0.5f;

        /// <summary>How far back (along the ray through the middle of the free part of the screen) the camera must stand
        /// at this side and pitch to see the whole room: every corner of its floor inside the free part of the screen
        /// (above the tray, below the header, out from under the controls card), its far walls on screen up to picture
        /// height (WallView).
        /// The pivot slides up to PivotSlack towards or away from the camera so the room sits in the middle; centre =
        /// that pivot (frame-local, floor level).  Also sets the screen anchor for the free part of the screen.</summary>
        float Fit(Rect room, float yaw, float pitchDeg, out Vector3 centre)
        {
            var c = SidCamera.I ? SidCamera.I.cam : null;
            float aspect = c ? c.aspect : 16f / 9f; fitAspect = aspect;
            var view = SidDecorUI.FreeView(out var card);
            anchor = new Vector2(view.center.x * 2 - 1, view.center.y * 2 - 1);
            var rot = Quaternion.Euler(pitchDeg, yaw, 0);
            var flat = Quaternion.Euler(0, yaw, 0) * Vector3.forward;
            var ray = rot * SidCamera.AnchorRay(anchor, SidCamera.DecorFov, aspect);
            float tv = Mathf.Tan(SidCamera.DecorFov * 0.5f * Mathf.Deg2Rad);
            var L = ctx.layout;
            float ceiling = Mathf.Min(L && L.ceiling > 0.5f ? L.ceiling : 2.8f, WallView);
            var r = Rect.MinMaxRect(room.xMin - 0.1f, room.yMin - 0.1f, room.xMax + 0.1f, room.yMax + 0.1f);
            var mid = new Vector3(room.center.x, 0, room.center.y);
            float bestD = float.MaxValue; centre = mid;
            for (int i = -6; i <= 6; i++)
            {
                var piv = mid + flat * (i * PivotSlack / 6);
                float lo = 1.5f, hi = 26f;
                if (FitsAt(hi, piv, rot, ray, tv, aspect, r, ceiling, view, card, flat))
                    for (int k = 0; k < 16; k++) { float m = (lo + hi) / 2; if (FitsAt(m, piv, rot, ray, tv, aspect, r, ceiling, view, card, flat)) hi = m; else lo = m; }
                if (hi < bestD - 0.005f) { bestD = hi; centre = piv; }
            }
            return bestD;
        }
        /// <summary>How much of the far walls the fitted view must show: up to where pictures hang.  A tall room's wall
        /// above that may run off the top of the screen (fitting all 3.5 m of it left a small room far away).</summary>
        const float WallView = 2.3f;

        static bool FitsAt(float d, Vector3 piv, Quaternion rot, Vector3 ray, float tv, float aspect, Rect r, float wallTop, Rect view, Rect card, Vector3 flat)
        {
            var eye = piv + Vector3.up * PivotHeight - ray * d;
            Vector3 fwd = rot * Vector3.forward, right = rot * Vector3.right, up = rot * Vector3.up;
            float th = tv * aspect;
            card = Rect.MinMaxRect(card.xMin - 0.012f, card.yMin - 0.012f, card.xMax, card.yMax);
            // per corner: the floor (in the free view, clear of the card) and a far wall's top (on screen); the walls
            // nearest the camera are cut away.  (Keeping tall pieces in a far corner clear of the card too pushed a big
            // room down and away from the middle of the screen: worse than a card over the top of a corner.)
            for (int j = 0; j < 8; j++)
            {
                bool top = j >= 4;
                var p = new Vector3((j & 1) == 0 ? r.xMin : r.xMax, top ? wallTop : 0, (j & 2) == 0 ? r.yMin : r.yMax);
                if (top && Vector3.Dot(p - piv, flat) < 0.05f) continue;
                var v = p - eye;
                float z = Vector3.Dot(v, fwd); if (z < 0.3f) return false;
                var s = new Vector2(0.5f + 0.5f * Vector3.Dot(v, right) / (z * th), 0.5f + 0.5f * Vector3.Dot(v, up) / (z * tv));
                if (top ? s.x < 0.01f || s.x > 0.99f || s.y < view.yMin || s.y > 0.985f : !view.Contains(s) || card.Contains(s)) return false;
            }
            return true;
        }

        /// <summary>Hide (or show again) the player's own body: renderers only, nothing about the model changes.</summary>
        void Body(bool show)
        {
            if (show) { foreach (var r in bodyHidden) if (r) r.enabled = true; bodyHidden.Clear(); return; }
            bodyHidden.Clear();
            var pl = SidPlayer.I; if (!pl) return;
            foreach (var r in pl.GetComponentsInChildren<Renderer>()) if (r.enabled) { r.enabled = false; bodyHidden.Add(r); }
        }

        /// <summary>A piece set down where you stand: step to the nearest free spot in the home (or its front door).</summary>
        static void Unstick(SidHomeContext h)
        {
            var pl = SidPlayer.I; if (!pl || h == null || !h.layout) return;
            var feet = pl.transform.position;
            Physics.SyncTransforms();
            if (!SidHome.Crowded(feet)) return;
            if (pl.Navigation.FindStanding(feet, h.frame.position.y, feet, null, out var standing))
                pl.Navigation.Place(standing);
            else if (pl.Navigation.Floor(h.entrance.pos, h.entrance.pos.y, out standing))
                pl.Navigation.Place(standing);
        }

        // ------------------------------------------------------------ frame
        static bool Key(KeyCode a, KeyCode b) => Input.GetKey(a) || Input.GetKey(b);
        static bool Ctrl => Key(KeyCode.LeftControl, KeyCode.RightControl);
        static bool Shift => Key(KeyCode.LeftShift, KeyCode.RightShift);

        void Update()
        {
            if (!Active) return;
            var g = SidGame.I; var cam = SidCamera.I ? SidCamera.I.cam : null;
            if (!g || !cam) return;
            if (g.Mode != SidGame.GameMode.Decorate) { ui?.Follow(cam, false, Vector3.zero, null, false, Vector3.zero, null); return; }   // a window is open over us
            float dt = Time.unscaledDeltaTime;
            bool overUI = !TestMouse && EventSystem.current && EventSystem.current.IsPointerOverGameObject();
            if (Input.GetKeyDown(KeyCode.H) && Time.frameCount != enteredFrame) { End(false); return; }
            Look(dt, overUI);
            var ray = cam.ScreenPointToRay(MousePos);
            if (held) Holding(ray, overUI, dt, cam); else Browsing(ray, overUI, cam);
            TestMouseDown = false;
        }

        void Look(float dt, bool overUI)
        {
            float sens = SidSave.Settings.mouse;
            float x = (Key(KeyCode.D, KeyCode.RightArrow) ? 1 : 0) - (Key(KeyCode.A, KeyCode.LeftArrow) ? 1 : 0);
            float y = (Key(KeyCode.W, KeyCode.UpArrow) ? 1 : 0) - (Key(KeyCode.S, KeyCode.DownArrow) ? 1 : 0);
            if (x != 0 || y != 0) pivot += (Quaternion.Euler(0, viewYaw, 0) * new Vector3(x, 0, y)).normalized * dt * (2.2f + dist * 0.3f);
            if (Input.GetKeyDown(KeyCode.Q)) Turn90(-1);
            if (Input.GetKeyDown(KeyCode.E)) Turn90(1);
            // right-drag only ever turns the view (it used to drop the piece in hand when released)
            if (Input.GetMouseButton(1))
            {
                viewYaw += Input.GetAxis("Mouse X") * 3.2f * sens;
                pitch = Mathf.Clamp(pitch - Input.GetAxis("Mouse Y") * 2.4f * sens * (SidSave.Settings.invertY ? -1 : 1), MinPitch, MaxPitch);
            }
            if (Input.GetMouseButtonUp(1)) Settle();
            if (Input.GetKeyDown(KeyCode.Tab)) TopView();
            // the wheel zooms only over the room with empty hands (with a piece it turns the piece; over the tray it scrolls the tray)
            if (!overUI && !held) { float w = Input.mouseScrollDelta.y; if (Mathf.Abs(w) > 0.01f) Zoom(w); }
            // a resized window: fit the room to the new shape of the screen
            var c = SidCamera.I ? SidCamera.I.cam : null;
            if (c && Mathf.Abs(c.aspect - fitAspect) > 0.01f) Refit(false);
            ClampPivot();
            Push();
        }
        /// <summary>Tab: straight down from above, and back (each fitted to the room).</summary>
        void TopView() { pitch = pitch < 70 ? TopPitch : DefaultPitch; Refit(true); }
        /// <summary>Wheel notches (+ in): about 10% closer per notch, between ZoomIn and ZoomOut of the fitted view.</summary>
        void Zoom(float notches) { zoom = Mathf.Clamp(zoom * Mathf.Pow(0.9f, notches), ZoomIn, ZoomOut); dist = fitDist * zoom; }
        void ClampPivot()
        {
            pivot.x = Mathf.Clamp(pivot.x, area.xMin - PivotSlack, area.xMax + PivotSlack);
            pivot.z = Mathf.Clamp(pivot.z, area.yMin - PivotSlack, area.yMax + PivotSlack); pivot.y = 0;
        }
        void Push()
        {
            var cam = SidCamera.I; if (!cam || ctx == null) return;
            cam.decorPivot = ctx.ToWorld(pivot + Vector3.up * PivotHeight);
            cam.decorYaw = ctx.YawToWorld(viewYaw); cam.decorPitch = pitch; cam.decorDist = dist; cam.decorAnchor = anchor;
            ui?.SetFacing(Facing);
        }

        // ------------------------------------------------------------ browsing
        void Browsing(Ray ray, bool overUI, Camera cam)
        {
            var h = overUI ? null : PieceUnder(ray);
            if (h != hover)
            {
                hover = h;
                hoverLine = h ? (h.Item != null ? h.Item.name : h.item) + "  ·  click to move" : null;
            }
            if (hover)
            {
                ShowOutline(hover.Item, hover.bounds, new SidPose { pos = hover.lpos, yaw = hover.lyaw, mount = hover.mount, wall = -1 }, Pointing, hover.mount == "wall");
                ui.SetState("hover");
                ui.Follow(cam, false, Vector3.zero, null, true, ctx.ToWorld(hover.lpos + Vector3.up * (hover.bounds.max.y + 0.25f)), hoverLine);
                if (Mouse0Down) Pick(hover, ray);
                else if (Input.GetKeyDown(KeyCode.Delete) || Input.GetKeyDown(KeyCode.Backspace)) PutAwayPiece(hover);
            }
            else
            {
                HideOutline();
                ui.SetState("browse");
                ui.Follow(cam, false, Vector3.zero, null, false, Vector3.zero, null);
            }
        }

        /// <summary>The nearest piece of this home under the cursor, never one behind a wall that is still standing
        /// (cut-away walls keep their colliders, so the ray passes them).</summary>
        SidFurniture PieceUnder(Ray ray)
        {
            int n = Physics.RaycastNonAlloc(ray, rayHits, 80f, SidDecorPlacement.Mask, QueryTriggerInteraction.Collide);
            SidFurniture best = null; float bd = float.MaxValue;
            var focus = SidCamera.I.DecorFocus;
            for (int i = 0; i < n; i++)
            {
                var col = rayHits[i].collider; if (!col || rayHits[i].distance >= bd) continue;
                var f = col.GetComponentInParent<SidFurniture>();
                if (!f || f.home != ctx || f == held) continue;
                if (SidDecorPlacement.BehindVisibleWall(ctx, ray.origin, rayHits[i].point, focus)) continue;
                best = f; bd = rayHits[i].distance;
            }
            return best;
        }

        void Pick(SidFurniture f, Ray ray)
        {
            if (!f || f.home != ctx || f.Item == null) return;
            // keep hold of it where you grabbed it: the cursor's floor point behind a tall piece is not its middle
            grab = Vector2.zero;
            if ((f.mount == "floor" || f.mount == "rug") && SidDecorPlacement.FloorPoint(ctx, ray, 0, out var at))
            {
                var c = SidDecorPlacement.Rot(f.bounds.center.x, f.bounds.center.z, f.lyaw);
                grab = Vector2.ClampMagnitude(new Vector2(f.lpos.x + c.x - at.x, f.lpos.z + c.y - at.z), 1.5f);
            }
            hover = null;
            held = f; hold = Hold.Move; heldItem = f.Item; heldBounds = f.bounds;
            original = new SidPose { pos = f.lpos, yaw = f.lyaw, mount = f.mount, wall = -1 };
            wantYaw = f.lyaw;
            target = original; hasTarget = heldItem.mount != "wall"; hasChecked = false; ghostShown = true; refusal = null;
            carried.Clear(); carriedRel.Clear();
            if (heldItem.IsHost)
                foreach (var o in SidHome.Pieces)
                    if (o && o != f && SidDecorPlacement.IsOn(o, f))
                    {
                        carried.Add(o);
                        var d = Quaternion.Euler(0, -f.lyaw, 0) * (o.lpos - f.lpos);
                        carriedRel.Add(new Vector4(d.x, d.y, d.z, Mathf.DeltaAngle(f.lyaw, o.lyaw)));
                    }
            Lift(f, true);
            foreach (var c in carried) Lift(c, true);
            SidAudio.Play("pickup", 0.45f);
            dragging = Mouse0; pickMouse = MousePos;
        }

        /// <summary>A piece from the bag into your hands; it appears in the middle of the view and then follows the cursor.</summary>
        public void StartNew(string id)
        {
            if (!Active) return;
            if (held) { SettleHeld(); if (held) CancelHeld(); }      // the piece in hand goes down where it fits first
            var s = SidSave.State; var it = SidCatalog.Get(id);
            if (it == null || s.Count(id) < 1) return;
            float yaw = Mathf.Repeat(Mathf.Round((viewYaw + 180) / 90) * 90 + 180, 360) - 180;     // its front towards you
            var f = SidHome.SpawnLoose(ctx, id, new Vector3(pivot.x, 0, pivot.z), yaw, it.mount == "any" ? "floor" : it.mount);
            if (!f) { SidHUD.I?.Toast("That piece can't be set out right now.", SidUI.Coral, 3); return; }
            held = f; hold = Hold.New; heldItem = it; heldBounds = f.bounds; wantYaw = yaw;
            original = new SidPose { pos = f.lpos, yaw = f.lyaw, mount = f.mount, wall = -1 };
            hasTarget = false; hasChecked = false; ghostShown = false; refusal = null; grab = Vector2.zero;
            carried.Clear(); carriedRel.Clear();
            Lift(f, true); GhostVisible(f, false);
            hover = null;
            var cam = SidCamera.I ? SidCamera.I.cam : null;
            if (cam) Aim(cam.ViewportPointToRay(new Vector3((anchor.x + 1) / 2, (anchor.y + 1) / 2, 0)), false);   // the middle of the room in view
            SidAudio.Play("pickup", 0.4f);
        }

        // ------------------------------------------------------------ holding
        void Holding(Ray ray, bool overUI, float dt, Camera cam)
        {
            bool fine = Ctrl;
            if (Input.GetKeyDown(KeyCode.R)) Turn(Shift ? -1 : 1, fine);
            if (!overUI) { float w = Input.mouseScrollDelta.y; if (w > 0.01f) Turn(1, fine); else if (w < -0.01f) Turn(-1, fine); }
            if (!overUI && !TestNoAim) Aim(ray, fine);               // over the tray the piece waits where it was
            if (hasTarget && (!hasChecked || !target.Same(checkedPose)))
            {
                why = SidDecorPlacement.Check(ctx, heldItem, heldBounds, target, held, carried);
                checkedPose = target; hasChecked = true;
            }
            bool ok = hasTarget && why == null;
            // the ghost glides to the snapped pose; only the snapped pose is ever saved
            var t = held.transform;
            if (hasTarget)
            {
                var wp = ctx.ToWorld(target.pos); var wr = Quaternion.Euler(0, ctx.YawToWorld(target.yaw), 0);
                if (!ghostShown) { t.SetPositionAndRotation(wp, wr); GhostVisible(held, true); ghostShown = true; }
                else t.SetPositionAndRotation(Vector3.Lerp(t.position, wp, 1 - Mathf.Exp(-26 * dt)), Quaternion.Slerp(t.rotation, wr, 1 - Mathf.Exp(-20 * dt)));
                for (int i = 0; i < carried.Count; i++)
                {
                    var c = carried[i]; if (!c) continue; var r = carriedRel[i];
                    c.transform.SetPositionAndRotation(t.position + t.rotation * new Vector3(r.x, r.y, r.z), t.rotation * Quaternion.Euler(0, r.w, 0));
                }
                ShowOutline(heldItem, heldBounds, target, ok ? FitsLine : NoFitLine, target.mount == "wall");
            }
            else HideOutline();
            if (ghostMat) ghostMat.SetColor(TintId, ok || !hasTarget ? Fits : NoFit);
            if (marks) { bool show = hasTarget && target.mount == "floor"; if (marks.activeSelf != show) marks.SetActive(show); }
            string m = heldItem.mount;
            ui.SetState(m == "wall" ? "wall" : m == "rug" ? "rug" : m == "surface" ? "surface" : "floor");
            string say = refusal != null && Time.unscaledTime < refusalUntil ? refusal : hasTarget ? why : null;
            ui.Follow(cam, true, t.position + Vector3.up * (heldBounds.max.y + 0.3f), say, false, Vector3.zero, null);
            if (dragging && !Mouse0)
            {
                dragging = false;
                // let go after dragging it somewhere: down it goes (a click without moving keeps it in hand, as before)
                if ((MousePos - pickMouse).sqrMagnitude > 20 * 20 && !overUI) { if (ok) { Commit(false); return; } Refuse(null); }
            }
            if (Mouse0Down && !overUI) { if (ok) Commit(Shift); else Refuse(null); }
            else if (Input.GetKeyDown(KeyCode.Delete) || Input.GetKeyDown(KeyCode.Backspace)) PutAwayHeld();
        }

        /// <summary>Turn the piece in hand: to the next quarter turn, or 15° in fine mode (Ctrl).</summary>
        void Turn(int dir, bool fine)
        {
            if (heldItem == null || heldItem.mount == "wall") return;        // pictures face out of their wall
            if (fine) wantYaw += 15 * dir;
            else wantYaw = (dir > 0 ? Mathf.Floor(wantYaw / 90 + 0.001f) + 1 : Mathf.Ceil(wantYaw / 90 - 0.001f) - 1) * 90;
            wantYaw = Mathf.Repeat(wantYaw + 180, 360) - 180;
            SidAudio.Play("tick", 0.35f, true);
        }
        /// <summary>The action bar's Rotate button (the cursor is on the button, so aim where it last pointed in the room).</summary>
        public void RotateHeld() { if (held) { Turn(1, Ctrl); if (hasAimRay) Aim(aimRay, Ctrl); } }
        Ray aimRay; bool hasAimRay; Vector2 grab;
        // drag and drop: a piece picked up with the button held goes down where the button is let go (if it fits there)
        bool dragging; Vector3 pickMouse;

        /// <summary>Does the piece in hand fit where it is now (checked afresh if it moved)?</summary>
        bool HeldFits()
        {
            if (!held || !hasTarget) return false;
            if (!hasChecked || !target.Same(checkedPose)) { why = SidDecorPlacement.Check(ctx, heldItem, heldBounds, target, held, carried); checkedPose = target; hasChecked = true; }
            return why == null;
        }
        /// <summary>Leaving the piece in hand (Done, H, choosing another piece): where it fits it stays; otherwise it goes back
        /// (a new one to the bag) and says so, never silently.</summary>
        void SettleHeld()
        {
            if (!held) return;
            if (HeldFits()) { Commit(false); return; }
            string name = SidDecorPlacement.Lower(heldItem.name);
            SidHUD.I?.Toast(hold == Hold.New ? "The " + name + " didn't fit where it was, so it's back in your bag."
                : "The " + name + " couldn't stay where it was (" + SidDecorPlacement.Lower(why ?? "no room") + "), so it went back to its place.", SidUI.Coral, 4.5f);
            CancelHeld();
        }

        /// <summary>Where the cursor would put the piece: a wall, a table top, or the floor grid.</summary>
        void Aim(Ray ray, bool fine)
        {
            aimRay = ray; hasAimRay = true;
            var it = heldItem; var b = heldBounds; SidPose p;
            string m = it.mount;
            if (m == "wall")
            {
                if (SidDecorPlacement.WallPose(ctx, ray, b, it.wallY, fine, out p)) { target = p; hasTarget = true; }
                return;
            }
            if ((m == "surface" || m == "any") && SidDecorPlacement.SurfacePose(ctx, ray, b, wantYaw, fine, held, carried, out p)) { target = p; hasTarget = true; return; }
            if (!SidDecorPlacement.FloorPoint(ctx, ray, 0, out var fp)) return;
            fp.x += grab.x; fp.z += grab.y;
            p = SidDecorPlacement.FloorPose(ctx, fp, b, wantYaw, fine, m == "rug");
            if (m == "surface") { p.mount = "surface"; p.host = null; }       // tops only: it shows coral until it's over one
            target = p; hasTarget = true;
        }

        void Commit(bool another)
        {
            var f = held; var pose = target; var h = hold; string id = f.item;
            Lift(f, false);
            SidHome.SetPose(f, pose);
            if (h == Hold.New) SidHome.Adopt(f);
            for (int i = 0; i < carried.Count; i++)
            {
                var c = carried[i]; if (!c) continue; var r = carriedRel[i];
                Lift(c, false);
                SidHome.SetPose(c, new SidPose { pos = pose.pos + Quaternion.Euler(0, pose.yaw, 0) * new Vector3(r.x, r.y, r.z), yaw = pose.yaw + r.w, mount = "surface", host = f, wall = -1 });
            }
            Release();
            Physics.SyncTransforms();
            SidAudio.Play("place", 0.55f); SidAudio.Play("pop", 0.3f, true);
            SidSave.State.SetFlag("decorated");
            SidHome.RewardCozy(ctx);
            ui.Refresh();
            // Shift + click: set out another of the same straight away
            if (another && h == Hold.New && SidSave.State.Count(id) > 0) StartNew(id);
        }

        /// <summary>Put the piece in hand back where it was (a new one goes back in the bag).</summary>
        public void CancelHeld()
        {
            if (!held) return;
            var f = held;
            if (hold == Hold.New) { Lift(f, false); SidHome.Despawn(f); }
            else
            {
                Lift(f, false); SidHome.SetPose(f, original);
                foreach (var c in carried) if (c) { Lift(c, false); SidHome.SetPose(c, new SidPose { pos = c.lpos, yaw = c.lyaw, mount = c.mount, wall = -1 }); }
            }
            Release();
            Physics.SyncTransforms();
            SidAudio.Play("pop", 0.3f, true);
        }

        /// <summary>Delete / the action bar: the piece in hand (and whatever stood on it) back in the bag.</summary>
        public void PutAwayHeld()
        {
            if (!held) return;
            if (hold == Hold.New)
            {
                string n = heldItem != null ? heldItem.name : held.item;
                CancelHeld();
                SidHUD.I?.Toast(n + " is back in your bag.", SidUI.Sea, 2.5f);
                return;
            }
            var f = held;
            if (!SidHome.CanPutAway(f, out var whyNot)) { Refuse(whyNot); return; }
            foreach (var c in carried) if (c) { Lift(c, false); SidHome.PutAway(c); }
            int extra = carried.Count;
            Lift(f, false);
            string label = SidDecorPlacement.Lower(heldItem.name);
            SidHome.PutAway(f);
            Release();
            Stored(label, extra);
        }
        /// <summary>Delete over a piece you're only pointing at.</summary>
        void PutAwayPiece(SidFurniture f)
        {
            if (!f) return;
            if (!SidHome.CanPutAway(f, out var whyNot)) { SidHUD.I?.Toast(whyNot + ".", SidUI.Coral, 3); SidAudio.Play("ui_error", 0.45f, true); return; }
            int extra = 0;
            if (f.Item != null && f.Item.IsHost)
            {
                carried.Clear();
                foreach (var o in SidHome.Pieces) if (o && o != f && SidDecorPlacement.IsOn(o, f)) carried.Add(o);
                foreach (var c in carried) SidHome.PutAway(c);
                extra = carried.Count; carried.Clear();
            }
            string label = SidDecorPlacement.Lower(f.Item != null ? f.Item.name : f.item);
            SidHome.PutAway(f);
            hover = null; HideOutline();
            Stored(label, extra);
        }
        void Stored(string label, int extra)
        {
            Physics.SyncTransforms();
            SidAudio.Play("pickup", 0.45f);
            SidHUD.I?.Toast("The " + label + (extra > 0 ? " and what stood on it went" : " went") + " back in your bag.", SidUI.Sage, 3);
            SidHome.RewardCozy(ctx);
            ui.Refresh();
        }

        void Refuse(string reason)
        {
            if (reason != null) { refusal = reason; refusalUntil = Time.unscaledTime + 2.5f; }
            SidAudio.Play("ui_error", 0.45f, true);
            StartCoroutine(ui.Nudge());
        }

        void Release()
        {
            held = null; hold = Hold.None; heldItem = null; hasTarget = false; hasChecked = false; why = null; refusal = null; dragging = false;
            carried.Clear(); carriedRel.Clear();
            HideOutline(); if (marks) marks.SetActive(false);
        }

        // ------------------------------------------------------------ the tray
        /// <summary>A tile was clicked: something in the bag goes into your hands; otherwise offer to buy it (the
        /// Woods &amp; Co. friend price, after a confirmation).</summary>
        public void Choose(SidItem it)
        {
            if (!Active || !SidGame.I || SidGame.I.Mode != SidGame.GameMode.Decorate || it == null) return;
            var s = SidSave.State;
            if (s.Count(it.id) > 0) { StartNew(it.id); return; }
            if (it.price <= 0) return;
            int price = SidDecorUI.Price(it);
            string name = SidDecorPlacement.Lower(it.name);
            if (s.coins < price)
            {
                SidHUD.I?.Toast("The " + name + " is " + price + " coins - you have " + s.coins + ".", SidUI.Coral, 3.5f);
                SidAudio.Play("ui_error", 0.45f, true);
                return;
            }
            string who = SidDecorUI.KeeperName;
            string note = price + " coins" + (price < it.price && who != null ? " (friend price)" : "") + "  ·  you have " + s.coins + ".\nWoods & Co. brings it round, and it goes straight into your hands to place.";
            SidWindows.Confirm("Buy the " + name + "?", note, "Buy & place", () =>
            {
                if (!Active || !SidSave.State.Spend(price, it.name, "Woods & Co.")) return;
                SidSave.State.Add(it.id, 1);
                SidAudio.Play("coin", 0.6f);
                SidSave.Save();
                ui.Refresh();
                StartNew(it.id);
            }, "Not now", null);
        }

        /// <summary>A paint swatch: walls or floor of this home.</summary>
        public void Paint(Color c, bool walls)
        {
            if (!Active || !SidGame.I || SidGame.I.Mode != SidGame.GameMode.Decorate) return;
            SidHome.SetPaint(ctx, c, walls);
            SidAudio.Play("pop", 0.4f, true);
            SidHome.RewardCozy(ctx);
            ui.Refresh();
        }

        // ------------------------------------------------------------ looks
        void Materials()
        {
            madeMats = true;
            mpb = new MaterialPropertyBlock();
            var src = Resources.Load<Material>("Fx/M_Ghost");
            if (!src || !src.shader || !src.shader.isSupported)
            {
                Debug.LogWarning("decor: Resources/Fx/M_Ghost (Sidney/Ghost) is missing; pieces in hand keep their own look");
                var sh = Shader.Find("Sprites/Default");
                lineMat = new Material(sh) { name = "Decor outline" }; markMat = new Material(sh) { name = "Decor keep-clear" };
                markMat.color = new Color(1f, 0.78f, 0.52f, 0.2f);
                return;
            }
            ghostMat = new Material(src) { name = "Decor ghost" };
            lineMat = new Material(src) { name = "Decor outline" }; lineMat.SetFloat(FlatId, 1);
            markMat = new Material(src) { name = "Decor keep-clear" }; markMat.SetFloat(FlatId, 1); markMat.SetColor(TintId, new Color(1f, 0.74f, 0.5f, 0.24f));
        }
        static void Tint(Material m, Color c) { if (!m) return; if (m.HasProperty(TintId)) m.SetColor(TintId, c); else m.color = c; }

        Material[] GhostArray(int n)
        {
            if (!ghostArrays.TryGetValue(n, out var a)) { a = new Material[n]; for (int i = 0; i < n; i++) a[i] = ghostMat; ghostArrays[n] = a; }
            return a;
        }

        /// <summary>In hand (true): no collider, the ghost look (its own texture and tint carried over per slot,
        /// so the ghost keeps the piece's colours), no shadow.  Set down (false): exactly as it was.</summary>
        void Lift(SidFurniture f, bool on)
        {
            if (!f) return;
            if (f.box) f.box.enabled = !on;
            if (!on) { Unswap(f); return; }
            if (!ghostMat) return;
            foreach (var r in f.GetComponentsInChildren<Renderer>())
            {
                if (!r.enabled) continue;
                var mats = r.sharedMaterials;
                swaps.Add(new Swap { r = r, mats = mats, shadows = r.shadowCastingMode, owner = f });
                r.sharedMaterials = GhostArray(mats.Length);
                for (int i = 0; i < mats.Length; i++)
                {
                    mpb.Clear();
                    var m = mats[i];
                    if (m)
                    {
                        if (m.HasProperty(MainTexId)) { var tex = m.GetTexture(MainTexId); if (tex) mpb.SetTexture(MainTexId, tex); }
                        if (m.HasProperty(ColorId)) mpb.SetColor(ColorId, m.GetColor(ColorId));
                    }
                    r.SetPropertyBlock(mpb, i);
                }
                r.shadowCastingMode = ShadowCastingMode.Off;
            }
        }
        void Unswap(SidFurniture f)
        {
            for (int i = swaps.Count - 1; i >= 0; i--)
            {
                var s = swaps[i]; if (s.owner != f) continue;
                if (s.r)
                {
                    mpb.Clear();
                    for (int k = 0; k < s.mats.Length; k++) s.r.SetPropertyBlock(mpb, k);
                    s.r.sharedMaterials = s.mats; s.r.shadowCastingMode = s.shadows; s.r.enabled = true;
                }
                swaps.RemoveAt(i);
            }
        }
        void GhostVisible(SidFurniture f, bool on)
        {
            foreach (var s in swaps) if (s.owner == f && s.r) s.r.enabled = on;
        }

        /// <summary>The footprint under a piece (floor, rug, table top) or round it on its wall, in the frame.</summary>
        void ShowOutline(SidItem it, Bounds b, SidPose p, Color c, bool wall)
        {
            if (ctx == null) return;
            if (!outline)
            {
                outline = new GameObject("Decor outline") { layer = 2 };
                outline.transform.SetParent(transform, false);
                outlineMesh = new Mesh { name = "Decor outline" };
                outline.AddComponent<MeshFilter>().sharedMesh = outlineMesh;
                var r = outline.AddComponent<MeshRenderer>(); r.sharedMaterial = lineMat;
                r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false; r.lightProbeUsage = LightProbeUsage.Off; r.reflectionProbeUsage = ReflectionProbeUsage.Off;
            }
            if (it != outlineItem || wall != outlineWall)
            {
                var m = new SidDecorMesh();
                const float pad = 0.03f;
                if (wall) m.Outline(b.min.x - pad, -(b.max.y + pad), b.max.x + pad, -(b.min.y - pad), 0.06f, 0.1f);
                else m.Outline(b.min.x - pad, b.min.z - pad, b.max.x + pad, b.max.z + pad, 0.07f, 0.2f);
                m.Build("Decor outline", outlineMesh);
                outlineItem = it; outlineWall = wall;
            }
            var rot = ctx.frame.rotation * Quaternion.Euler(0, p.yaw, 0);
            Vector3 pos;
            if (wall) { pos = ctx.ToWorld(p.pos) + rot * new Vector3(0, 0, b.min.z + 0.004f); rot *= Quaternion.Euler(90, 0, 0); }
            else pos = ctx.ToWorld(p.pos + Vector3.up * (p.mount == "surface" ? 0.006f : 0.016f));
            outline.transform.SetPositionAndRotation(pos, rot);
            Tint(lineMat, c);
            if (!outline.activeSelf) outline.SetActive(true);
        }
        void HideOutline() { if (outline && outline.activeSelf) outline.SetActive(false); }

        /// <summary>Soft marks on the floor where nothing may stand (doorways, the way through), shown while a floor
        /// piece is in hand so the "keep the doorway clear" answer is never a surprise.</summary>
        void Marks()
        {
            if (!marks)
            {
                marks = new GameObject("Decor keep-clear marks") { layer = 2 };
                marks.transform.SetParent(transform, false);
                marksMesh = new Mesh { name = "Decor keep-clear marks" };
                marks.AddComponent<MeshFilter>().sharedMesh = marksMesh;
                var r = marks.AddComponent<MeshRenderer>(); r.sharedMaterial = markMat;
                r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false; r.lightProbeUsage = LightProbeUsage.Off; r.reflectionProbeUsage = ReflectionProbeUsage.Off;
            }
            var m = new SidDecorMesh(); var L = ctx.layout;
            foreach (var k in L.keepClear)
                m.Patch(new Vector3(k.xMin, 0, k.yMin), new Vector3(k.xMax, 0, k.yMin), new Vector3(k.xMax, 0, k.yMax), new Vector3(k.xMin, 0, k.yMax), 1);
            foreach (var w in L.walls)
            {
                if (w.openings == null) continue;
                var d = w.b - w.a; float len = d.magnitude; if (len < 1e-4f) continue; d /= len;
                foreach (var op in w.openings)
                {
                    if (!op.door) continue;
                    var p0 = w.a + d * (op.from - 0.05f); var p1 = w.a + d * (op.to + 0.05f); var n = w.inward;
                    m.Patch(new Vector3(p0.x, 0, p0.y), new Vector3(p1.x, 0, p1.y), new Vector3(p1.x + n.x, 0, p1.y + n.y), new Vector3(p0.x + n.x, 0, p0.y + n.y), 1);
                }
            }
            m.Build("Decor keep-clear marks", marksMesh);
            marks.transform.SetPositionAndRotation(ctx.frame.position + Vector3.up * 0.011f, ctx.frame.rotation);
            marks.SetActive(false);
        }

        // ------------------------------------------------------------ automated tour / test hooks
        /// <summary>Tour hook: the dollhouse view from corner k (0-3).</summary>
        public void TestView(int k) { if (!Active) return; viewYaw = 90 * k; Refit(true); Push(); }
        // camera test hooks (SidDecorCameraAudit): the same paths as Q / E, Tab, the wheel and a right-drag
        public void TestTurn(int dir) { if (Active) { Turn90(dir); Push(); } }
        public void TestTopView() { if (Active) { TopView(); Push(); } }
        public void TestZoom(float notches) { if (Active) { Zoom(notches); Push(); } }
        public void TestDrag(float yawDelta, float pitchDelta) { if (!Active) return; viewYaw += yawDelta; pitch = Mathf.Clamp(pitch + pitchDelta, MinPitch, MaxPitch); Settle(); Push(); }
        public void TestPan(Vector2 metres) { if (!Active) return; pivot += Quaternion.Euler(0, viewYaw, 0) * new Vector3(metres.x, 0, metres.y); ClampPivot(); Push(); }
        /// <summary>The view's targets (frame-local yaw, pitch, distance, fitted distance, zoom) and the room it frames.</summary>
        public float ViewYaw => viewYaw;
        public float ViewPitch => pitch;
        public float ViewDist => dist;
        public float FitDist => fitDist;
        public float ViewZoom => zoom;
        public Rect FocusRoom => focusRoom;
        public Vector2 ViewAnchor => anchor;
        public static bool TestBegin() { SidHome.Enter(); return Active; }
        public static void TestEnd() { if (Active) I.End(false); }

        public static SidFurniture Find(string uid)
        {
            foreach (var f in SidHome.Pieces) if (f && f.uid == uid) return f;
            return null;
        }
        static SidHomeContext TestHome() => Ctx ?? SidHome.HomeHere() ?? SidHomes.Active;

        /// <summary>A pose from a test's frame position: on the table top under it, on the nearest wall face, or the floor.</summary>
        static SidPose Resolve(SidHomeContext h, Bounds b, Vector3 local, float yaw, string mount, SidFurniture self)
        {
            var p = new SidPose { pos = new Vector3(local.x, 0, local.z), yaw = yaw, mount = mount, wall = -1 };
            if (mount == "surface")
            {
                foreach (var f in SidHome.Pieces)
                {
                    var hi = f ? f.Item : null; if (hi == null || !hi.IsHost || f.home != h || f == self) continue;
                    var hl = SidDecorPlacement.Rot(local.x - f.lpos.x, local.z - f.lpos.z, -f.lyaw);
                    if (!hi.surfaceRect.Contains(hl)) continue;
                    p.host = f; p.pos.y = f.lpos.y + hi.surfaceTop; break;
                }
            }
            else if (mount == "wall" && h.layout)
            {
                float best = float.MaxValue; var at2 = new Vector2(local.x, local.z);
                for (int i = 0; i < h.layout.walls.Count; i++)
                {
                    var w = h.layout.walls[i]; var d = (w.b - w.a); float len = d.magnitude; if (len < 1e-4f) continue; d /= len;
                    float s = Mathf.Clamp(Vector2.Dot(at2 - w.a, d), 0, len);
                    float dd = Vector2.Distance(at2, w.a + d * s);
                    if (dd >= best) continue;
                    best = dd; p.wall = i; p.yaw = SidDecorPlacement.YawOf(w.inward);
                    var on = w.a + d * s + w.inward * (SidDecorPlacement.Gap * 0.5f - b.min.z);
                    p.pos = new Vector3(on.x, local.y, on.y);
                }
            }
            return p;
        }
        static string MountFor(SidItem it, string mount) => !string.IsNullOrEmpty(mount) ? mount : it.mount == "any" ? "floor" : it.mount;

        /// <summary>Test: would this piece be allowed at a frame pose of the home you're in (or your active home)?
        /// Null = yes; otherwise the reason a player would see.</summary>
        public static string IsValidAt(string itemId, Vector3 local, float yaw, string mount = null, string ignoreUid = null)
        {
            var h = TestHome(); var it = SidCatalog.Get(itemId);
            if (h == null || it == null) return "no home here, or an unknown item";
            var b = SidHome.ModelBounds(itemId); var self = ignoreUid != null ? Find(ignoreUid) : null;
            return SidDecorPlacement.Check(h, it, b, Resolve(h, b, local, yaw, MountFor(it, mount), self), self, null);
        }
        /// <summary>Test: place a piece by the same rules a player has (it is added to the bag first if needed).
        /// Returns its uid, or null with LastTestError set.</summary>
        /// <summary>Test: take a piece into your hands and hold it at a frame pose (the mouse no longer moves it), as a
        /// player who chose a spot but hasn't clicked yet.</summary>
        public static bool TestHoldAt(string itemId, Vector3 local, float yaw)
        {
            var it = SidCatalog.Get(itemId);
            if (!Active || it == null) return false;
            if (SidSave.State.Count(itemId) < 1) SidSave.State.Add(itemId, 1);
            I.StartNew(itemId);
            if (!I.held) return false;
            TestNoAim = true;
            I.target = Resolve(I.ctx, I.heldBounds, local, yaw, MountFor(it, null), I.held); I.hasTarget = true; I.hasChecked = false;
            return true;
        }
        internal static bool TestNoAim;
        /// <summary>Test: a virtual mouse (left button only) driving the real pointing, picking, dragging and clicking code.</summary>
        internal static bool TestMouse, TestMouseHeld, TestMouseDown; internal static Vector3 TestMousePos;
        static Vector3 MousePos => TestMouse ? TestMousePos : Input.mousePosition;
        static bool Mouse0 => TestMouse ? TestMouseHeld : Input.GetMouseButton(0);
        static bool Mouse0Down => TestMouse ? TestMouseDown : Input.GetMouseButtonDown(0);
        /// <summary>Test: what the pointer is over, and what's in hand.</summary>
        public static string TestHover => I && I.hover ? I.hover.uid : null;
        /// <summary>Test: pick up a placed piece and hold it at a frame pose, not set down yet.</summary>
        public static bool TestPickAt(string uid, Vector3 local, float yaw)
        {
            var f = Find(uid);
            if (!Active || !f || f.home != I.ctx) return false;
            if (I.held) I.CancelHeld();                   // (a player's hands are empty when they pick a piece up)
            I.Pick(f, new Ray(Vector3.zero, Vector3.down)); I.dragging = false;
            TestNoAim = true;
            I.target = Resolve(I.ctx, I.heldBounds, local, yaw, f.mount == "rug" || f.mount == "wall" || f.mount == "surface" ? f.mount : "floor", f); I.hasTarget = true; I.hasChecked = false;
            return true;
        }
        /// <summary>Test: choose a piece from the tray (as clicking its tile with something in hand).</summary>
        public static void TestChoose(string itemId) { if (Active && SidSave.State.Count(itemId) > 0) I.StartNew(itemId); }
        public static string TestPlace(string itemId, Vector3 local, float yaw, string mount = null)
        {
            LastTestError = null;
            var h = TestHome(); var it = SidCatalog.Get(itemId);
            if (h == null || it == null || !SidHome.I) { LastTestError = "no home here, or an unknown item"; return null; }
            var b = SidHome.ModelBounds(itemId);
            var pose = Resolve(h, b, local, yaw, MountFor(it, mount), null);
            var why = SidDecorPlacement.Check(h, it, b, pose, null, null);
            if (why != null) { LastTestError = why; return null; }
            var s = SidSave.State; if (s.Count(itemId) < 1) s.Add(itemId, 1);
            var f = SidHome.SpawnLoose(h, itemId, pose.pos, pose.yaw, pose.mount);
            if (!f) { LastTestError = "no model for " + itemId; return null; }
            SidHome.SetPose(f, pose); SidHome.Adopt(f);
            Physics.SyncTransforms();
            return f.uid;
        }
        /// <summary>Test: move a placed piece (with whatever stands on it) to a frame pose, if the rules allow.</summary>
        public static bool TestMove(string uid, Vector3 local, float yaw)
        {
            LastTestError = null;
            var f = Find(uid); if (!f || f.Item == null) { LastTestError = "no such piece"; return false; }
            var top = new List<SidFurniture>();
            if (f.Item.IsHost) foreach (var o in SidHome.Pieces) if (o && o != f && SidDecorPlacement.IsOn(o, f)) top.Add(o);
            var pose = Resolve(f.home, f.bounds, local, yaw, f.mount == "rug" || f.mount == "wall" || f.mount == "surface" ? f.mount : "floor", f);
            var why = SidDecorPlacement.Check(f.home, f.Item, f.bounds, pose, f, top);
            if (why != null) { LastTestError = why; return false; }
            var rel = new List<Vector4>();
            foreach (var o in top) { var d = Quaternion.Euler(0, -f.lyaw, 0) * (o.lpos - f.lpos); rel.Add(new Vector4(d.x, d.y, d.z, Mathf.DeltaAngle(f.lyaw, o.lyaw))); }
            SidHome.SetPose(f, pose);
            for (int i = 0; i < top.Count; i++)
                SidHome.SetPose(top[i], new SidPose { pos = pose.pos + Quaternion.Euler(0, pose.yaw, 0) * new Vector3(rel[i].x, rel[i].y, rel[i].z), yaw = pose.yaw + rel[i].w, mount = "surface", host = f, wall = -1 });
            Physics.SyncTransforms();
            return true;
        }
        /// <summary>Test: put a placed piece away (refused for a home's last bed, sewing table, sink, stove or fridge).</summary>
        public static bool TestStore(string uid)
        {
            LastTestError = null;
            var f = Find(uid); if (!f) { LastTestError = "no such piece"; return false; }
            if (!SidHome.CanPutAway(f, out var w)) { LastTestError = w; return false; }
            SidHome.PutAway(f); Physics.SyncTransforms();
            return true;
        }
        /// <summary>Test: a one-line picture of decorating right now.</summary>
        public static string Describe()
        {
            var h = TestHome();
            int n = 0; if (h != null) foreach (var f in SidHome.Pieces) if (f && f.home == h) n++;
            return "decor: active=" + Active + " home=" + (h != null ? h.id : "none") + " pieces=" + n + " saved=" + (h != null && h.items != null ? h.items.Count : 0)
                + " held=" + (HeldItem == "" ? "-" : HeldItem) + " cozyGain=" + (h != null ? SidHome.CozyGain(h) : 0) + " stars=" + SidSave.State.cozyStars
                + " tab=" + (I && I.ui != null ? I.ui.Group : "-");
        }
    }
}
