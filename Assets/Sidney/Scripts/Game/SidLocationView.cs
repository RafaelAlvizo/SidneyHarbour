using System;
using System.Collections.Generic;
using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>Static POV in a location (ticket SH-034).  Lives on a room's root (beside its SidRoom) and gives that room a
    /// fixed, locked camera: the whole room seen from in front and a little above, like a doll's house with its front
    /// wall and ceiling taken off.  Entering the room switches to it; the camera can't be turned, zoomed or moved
    /// while you're inside (the turn arrows and the View button go away, and the wheel, Q / R, C and dragging do
    /// nothing).  You walk and use things with point and click, as everywhere else.
    ///
    /// Your own house is the one place this view turns (SH-053): the HUD's side arrows walk the camera round the
    /// room you are in, an eighth of a turn a click (<see cref="Turn"/>), or steadily while one is held
    /// (<see cref="TurnHeld"/>).  The picture is fitted again at every heading, so the room always fills it, and the
    /// home's own cut-away (SidDecorCutaway) opens whichever walls now stand between the camera and you.
    ///
    /// The producer that builds the room fills this in: the room box (local: floor centre, +Z towards the door),
    /// the renderers the view takes away (front wall, ceiling: they keep casting shadows, so the room's light does
    /// not change), the trim shown only in this view (the wooden frame round the cut walls), the way out, and the
    /// location's actions.  <see cref="SidLocationHud"/> draws its quiet corner buttons (Exit, and actions if it has any)
    /// and the bubble over what the pointer is on; the room itself gets the whole screen.  An action is an id here and a handler registered by the venue's own runtime code
    /// (<see cref="Register"/>), so the producer never needs to know about game code.
    ///
    /// Where a location has a few different things to do (the department store's five sections), each wears a marker:
    /// a small bubble with its icon and name that stays over it (<see cref="markers"/>), so what can be done is in
    /// plain sight without a row of buttons; a click on the marker, or on anything that belongs to it in the room
    /// (SidClickProxy), walks you there and uses it.
    ///
    /// The Harbor Arcade was the first location with this view (SH-034), the Sidney Harbour Department Store the
    /// second (SH-040).</summary>
    public class SidLocationView : MonoBehaviour
    {
        // ---------------------------------------------------------------- authored by the producer
        public string title = "", hint = "";
        /// <summary>The badge beside the name: an emoji from Resources/ArcadeGames/Emoji, on the accent colour.</summary>
        public string emoji = "";
        public Color accent = new Color(0.48f, 0.31f, 0.82f);
        /// <summary>Ids of the actions offered beside Exit (handlers: <see cref="Register"/>), in order; none when the
        /// things in the room are clicked instead.</summary>
        public string[] actions = new string[0];
        /// <summary>The door back out (the Exit button goes through it).</summary>
        public SidInteractable exit;
        /// <summary>The room's inside, local to this transform: half width (x), wall height, half depth (z).</summary>
        public float halfWidth = 5, height = 3.5f, halfDepth = 5;
        /// <summary>The planks in front of the door, local (centre, size): clicking them takes you out.</summary>
        public Vector3 entranceCentre, entranceSize;
        /// <summary>Points the picture must hold besides the room box (the frame's outer corners, the entrance), local.</summary>
        public Vector3[] framePoints = new Vector3[0];
        /// <summary>Degrees the camera looks down, and its vertical lens.</summary>
        public float pitch = 40, fov = 30;
        public Color backdrop = new Color(0.075f, 0.06f, 0.085f);
        /// <summary>Taken away in this view (shadows only): the front wall, the ceiling, whatever hangs from them.</summary>
        public Renderer[] cutaway = new Renderer[0];
        /// <summary>Shown only in this view: the wooden frame round the cut walls, the plinth, the entrance planks.</summary>
        public Renderer[] frame = new Renderer[0];
        /// <summary>The things in the room that wear a marker in this view (the department store's section points), and
        /// where each marker's tip floats (local to this transform, same order).  What a marker shows comes from the
        /// venue's runtime code (<see cref="RegisterMarker"/>).</summary>
        public SidInteractable[] markers = new SidInteractable[0];
        public Vector3[] markerPoints = new Vector3[0];
        /// <summary>A second, closer picture of one part of the room (the Star Theater's screen): the points it holds
        /// (local), how far it looks down and its lens.  Empty: the room has only the one view.  The venue's runtime
        /// code asks for it with <see cref="closeWanted"/>; the camera glides between the two.</summary>
        public Vector3[] closePoints = new Vector3[0];
        public float closePitch = 4, closeFov = 30;
        [NonSerialized] public bool closeWanted;

        // ---------------------------------------------------------------- the actions (ids -> runtime handlers)
        public sealed class LocationAction
        {
            public string id, label;
            public Func<Sprite> icon;
            /// <summary>Primary (blue) or Secondary (cream) button.</summary>
            public bool primary = true;
            public Action<SidLocationView> run;
            /// <summary>Whether its button shows just now (null: always).</summary>
            public Func<bool> shown;
        }
        static readonly Dictionary<string, LocationAction> registry = new Dictionary<string, LocationAction>();
        public static void Register(LocationAction a) { if (a != null && !string.IsNullOrEmpty(a.id)) registry[a.id] = a; }
        public static LocationAction Find(string id) => id != null && registry.TryGetValue(id, out var a) ? a : null;

        // ---------------------------------------------------------------- the markers (kinds -> what they show)
        public sealed class MarkerLook
        {
            public string label;
            /// <summary>A white glyph (tinted).</summary>
            public Sprite icon;
            public Color color = new Color(0.16f, 0.46f, 0.83f);
        }
        static readonly Dictionary<SidKind, Func<SidInteractable, MarkerLook>> markerLooks = new Dictionary<SidKind, Func<SidInteractable, MarkerLook>>();
        /// <summary>How the markers of one kind of thing look (its venue's runtime code says: name, icon, colour).</summary>
        public static void RegisterMarker(SidKind kind, Func<SidInteractable, MarkerLook> look) { if (look != null) markerLooks[kind] = look; }
        /// <summary>The marker a thing wears in the view that is on now (null: none).</summary>
        public static MarkerLook LookOf(SidInteractable it)
        {
            var v = Active;
            if (!v || !it || !v.HasMarker(it) || !markerLooks.TryGetValue(it.kind, out var look)) return null;
            try { return look(it); } catch (Exception e) { Debug.LogException(e); return null; }
        }
        public bool HasMarker(SidInteractable it) => it && Array.IndexOf(markers, it) >= 0;
        /// <summary>Where marker <paramref name="i"/>'s tip is (world).</summary>
        public Vector3 MarkerWorld(int i) => i >= 0 && i < markerPoints.Length ? transform.TransformPoint(markerPoints[i])
            : i >= 0 && i < markers.Length && markers[i] ? markers[i].transform.position + Vector3.up * 1.3f : transform.position;

        // ---------------------------------------------------------------- state
        /// <summary>The location whose view is on screen now (null: the usual cameras).</summary>
        public static SidLocationView Active { get; private set; }
        public static bool On => Active;
        /// <summary>The view on screen is (more than half way to) its close picture: the room's pins are put away.</summary>
        public static bool CloseUp => Active && Active.closeness > 0.5f;
        /// <summary>0: the whole room; 1: the close picture (in between while the camera glides).</summary>
        public float Closeness => closeness;
        float closeness, closeAspect = -1; Vector3 closePos;
        /// <summary>Raised when a location's view comes on or goes off (the new one, or null).</summary>
        public static event Action<SidLocationView> Changed;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { Active = null; Changed = null; saved = false; }

        internal SidHomeContext home;
        public SidRoom Room => home != null ? home.room : room ? room : room = GetComponent<SidRoom>();
        Rect framed;
        Rect BoundsXZ => framed.width > 0 ? framed : new Rect(-halfWidth, -halfDepth, halfWidth*2, halfDepth*2);
        SidRoom room;
        readonly Dictionary<Renderer, UnityEngine.Rendering.ShadowCastingMode> hiddenModes = new Dictionary<Renderer, UnityEngine.Rendering.ShadowCastingMode>();
        float fitAspect = -1, fitFov, fitPitch; Vector3 fitPos; Quaternion fitRot;
        // the camera as it was before the view took it
        static bool saved; static CameraClearFlags savedClear; static Color savedBg; static float savedNear, savedFar;

        void OnEnable() { SetFrame(Active == this); }
        void OnDisable() { if (Active == this) Switch(null, SidCamera.I); }

        public Quaternion ViewRotation => transform.rotation * Quaternion.Euler(0, 180 + turn, 0) * Quaternion.Euler(pitch, 0, 0);

        // ---------------------------------------------------------------- turning (your own house only)
        float turn, turnWant;
        /// <summary>The view on screen is of your own house: it can be turned (the HUD's side arrows show).</summary>
        public static bool CanTurn => Active && Active.home != null;
        /// <summary>How far the view is turned from the way it looks in at the door, degrees.</summary>
        public float Turned => turn;
        /// <summary>The view has come to rest at the heading it was sent to.</summary>
        public bool TurnSettled => Mathf.Abs(turnWant - turn) < 0.01f;
        /// <summary>Turn the house's view by this many degrees (an arrow clicked); it glides there.</summary>
        public static void Turn(float degrees) { if (CanTurn) Active.turnWant += degrees; }
        /// <summary>An arrow kept pressed: this many degrees, this frame.</summary>
        public static void TurnHeld(float degrees)
        {
            if (!CanTurn) return;
            Active.turn += degrees; Active.turnWant = Active.turn; Active.fitAspect = -1;
        }
        /// <summary>The view's compass heading (where the camera looks): into the room, from the door.</summary>
        public float ViewYaw => ViewRotation.eulerAngles.y;
        public Vector3 CameraPosition => fitPos;

        /// <summary>A world point inside the room box (with a margin, metres).</summary>
        public bool Contains(Vector3 world, float margin)
        {
            var l = transform.InverseTransformPoint(world);
            return Mathf.Abs(l.x) <= halfWidth + margin && Mathf.Abs(l.z) <= halfDepth + margin && l.y >= -2f - margin && l.y <= height + margin;
        }

        // ---------------------------------------------------------------- the camera (SidCamera.LateUpdate asks every frame)
        /// <summary>Which location's view should be on now: you're inside a room that has one, on foot, playing or
        /// talking (a photo, a scripted shot or the decorate camera fly the camera themselves).</summary>
        static SidLocationView Wanted(SidCamera c)
        {
            var g = SidGame.I; var pl = SidPlayer.I;
            if (!c || !g || !g.Started || !pl || c.target != pl.transform) return null;
            if (c.mode != SidCamera.CamMode.Follow && c.mode != SidCamera.CamMode.Dialogue) return null;
            if (!pl.InInterior || pl.InVehicle || pl.Aboard) return null;
            var r = SidRoom.Current;
            var mine = SidHousing.I ? SidHousing.I.Mine : null;
            var v = r && mine?.ctx != null && mine.ctx.room == r && mine.ctx.frame
                ? mine.ctx.frame.GetComponent<SidLocationView>() : r ? r.GetComponent<SidLocationView>() : null;
            return v && v.isActiveAndEnabled && v.Contains(pl.transform.position, 1.5f) ? v : null;
        }

        /// <summary>Called by the camera every frame: switches the view on or off as needed, and when it is on, puts
        /// the camera in its place.  True while the view has the camera.</summary>
        internal static bool Drive(SidCamera c)
        {
            var want = Wanted(c);
            if (want != Active) Switch(want, c);
            if (!Active || !c || !c.cam) return false;
            Active.Place(c);
            return true;
        }

        static void Switch(SidLocationView to, SidCamera c)
        {
            var from = Active;
            if (from) { from.Show(false); from.closeness = 0; from.closeWanted = false; }
            // (out of the house: next time it is seen from the door again.  Decorating or a photo only borrow the camera.)
            if (from && !to && !(SidPlayer.I && SidPlayer.I.InInterior)) { from.turn = from.turnWant = 0; from.fitAspect = -1; }
            Active = to;
            var cam = c ? c.cam : null;
            if (to)
            {
                if (cam && !saved) { saved = true; savedClear = cam.clearFlags; savedBg = cam.backgroundColor; savedNear = cam.nearClipPlane; savedFar = cam.farClipPlane; }
                to.Show(true);
                to.fitAspect = -1;
                if (SidPlayer.I) SidPlayer.I.Click.Stop();          // (a walk planned in the old view's picture)
            }
            else if (cam && saved)
            {
                saved = false;
                cam.clearFlags = savedClear; cam.backgroundColor = savedBg; cam.nearClipPlane = savedNear; cam.farClipPlane = savedFar;
            }
            try { Changed?.Invoke(to); } catch (Exception e) { Debug.LogException(e); }
        }

        /// <summary>Front wall and ceiling away (shadows only), the frame on; or everything back as built.</summary>
        void Show(bool on)
        {
            if (on)
            {
                foreach (var r in cutaway)
                {
                    if (!r || hiddenModes.ContainsKey(r)) continue;
                    hiddenModes[r] = r.shadowCastingMode;
                    r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly;
                }
            }
            else
            {
                foreach (var pair in hiddenModes) if (pair.Key) pair.Key.shadowCastingMode = pair.Value;
                hiddenModes.Clear();
            }
            SetFrame(on);
        }

        void SetFrame(bool on) { foreach (var r in frame) if (r) r.enabled = on; }

        void Place(SidCamera c)
        {
            var cam = c.cam;
            if (home != null)
            {
                var bounds = SidHomeRooms.CurrentBounds(home);
                if (framed != bounds) { framed = bounds; fitAspect = -1; }
            }
            if (turn != turnWant)
            {
                turn = Mathf.MoveTowards(turn, turnWant, 240f * Time.unscaledDeltaTime);
                if (turn == turnWant && Mathf.Abs(turn) >= 360f) turn = turnWant = Mathf.Repeat(turn, 360f);       // (the same heading, a whole turn less)
                fitAspect = -1;
            }
            float aspect = cam.aspect;
            if (Mathf.Abs(aspect - fitAspect) > 0.001f || fitFov != fov || fitPitch != pitch) Fit(aspect);
            Vector3 at = fitPos; Quaternion look = fitRot; float lens = fov;
            if (closePoints.Length > 0 && (closeWanted || closeness > 0))
            {
                bool still = SidSave.Settings != null && SidSave.Settings.reduceMotion;
                closeness = still ? (closeWanted ? 1 : 0) : Mathf.MoveTowards(closeness, closeWanted ? 1 : 0, Time.unscaledDeltaTime / 1.2f);
                ClosePose(aspect, out var nearPos, out var nearRot);
                float k = Mathf.SmoothStep(0, 1, closeness);
                at = Vector3.Lerp(fitPos, nearPos, k); look = Quaternion.Slerp(fitRot, nearRot, k); lens = Mathf.Lerp(fov, closeFov, k);
            }
            c.transform.SetPositionAndRotation(at, look);
            cam.fieldOfView = lens;
            cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = backdrop;
            float reach = Vector3.Distance(fitPos, transform.position) + Mathf.Max(halfWidth, halfDepth) * 2f + 10f;
            cam.nearClipPlane = 0.3f; cam.farClipPlane = Mathf.Max(60f, reach);
            // (the orbit keeps this heading, so leaving through another way than the door starts from it)
            c.yaw = ViewYaw; c.pitch = pitch;
        }

        // ---------------------------------------------------------------- framing
        /// <summary>The part of the screen the room fills (viewport): all of it, bar a hair at the edges.  The HUD's
        /// corner pieces (clock, coins, Exit) sit over the room, as in a doll's-house picture.</summary>
        public static readonly Rect Safe = Rect.MinMaxRect(0.004f, 0.012f, 0.996f, 0.99f);

        /// <summary>The corners the picture holds: the room box at floor and wall-top height, and the producer's extra
        /// points (the frame's outer edge, the entrance).</summary>
        public List<Vector3> FrameCorners()
        {
            var pts = new List<Vector3>();
            var box = BoundsXZ;
            foreach (var sx in new[] { box.xMin, box.xMax })
                foreach (var sz in new[] { box.yMin, box.yMax })
                    foreach (var y in new[] { 0f, height })
                        pts.Add(transform.TransformPoint(new Vector3(sx, y, sz)));
            foreach (var p in framePoints) pts.Add(transform.TransformPoint(p));
            return pts;
        }

        /// <summary>Finds the camera spot for this lens and screen shape: looking into the room from the door side at
        /// <see cref="pitch"/>, as close as it can be while every frame corner stays inside <see cref="Safe"/>, the
        /// picture centred in it.</summary>
        void Fit(float aspect)
        {
            fitAspect = aspect; fitFov = fov; fitPitch = pitch;
            fitRot = ViewRotation;
            fitPos = FitTo(aspect, fitRot, fov, FrameCorners(), transform.TransformPoint(new Vector3(BoundsXZ.center.x, height * 0.4f, BoundsXZ.center.y)));
        }

        /// <summary>Where the camera stands and looks for the close picture (<see cref="closePoints"/>).</summary>
        public void ClosePose(float aspect, out Vector3 position, out Quaternion rotation)
        {
            rotation = transform.rotation * Quaternion.Euler(0, 180, 0) * Quaternion.Euler(closePitch, 0, 0);
            if (Mathf.Abs(aspect - closeAspect) > 0.001f && closePoints.Length > 0)
            {
                closeAspect = aspect;
                var pts = new List<Vector3>(); var mid = Vector3.zero;
                foreach (var p in closePoints) { var w = transform.TransformPoint(p); pts.Add(w); mid += w / closePoints.Length; }
                closePos = FitTo(aspect, rotation, closeFov, pts, mid);
            }
            position = closePos;
        }

        static Vector3 FitTo(float aspect, Quaternion rot, float lens, List<Vector3> pts, Vector3 centre)
        {
            var fwd = rot * Vector3.forward; var right = rot * Vector3.right; var up = rot * Vector3.up;
            float tv = Mathf.Tan(lens * 0.5f * Mathf.Deg2Rad), th = tv * aspect;

            Vector3 Centred(float d, out bool fits)
            {
                var t = centre; var pos = t - fwd * d; fits = false;
                for (int k = 0; k < 12; k++)
                {
                    pos = t - fwd * d;
                    if (!Bounds(pos, out var b)) return pos;
                    float dx = b.center.x - Safe.center.x, dy = b.center.y - Safe.center.y;
                    fits = b.xMin >= Safe.xMin - 1e-4f && b.xMax <= Safe.xMax + 1e-4f && b.yMin >= Safe.yMin - 1e-4f && b.yMax <= Safe.yMax + 1e-4f;
                    if (Mathf.Abs(dx) < 0.0005f && Mathf.Abs(dy) < 0.0005f) break;
                    t += right * (dx * 2f * d * th) + up * (dy * 2f * d * tv);
                }
                return pos;
            }
            bool Bounds(Vector3 pos, out Rect b)
            {
                float x0 = 1e9f, x1 = -1e9f, y0 = 1e9f, y1 = -1e9f;
                foreach (var p in pts)
                {
                    var q = p - pos;
                    float z = Vector3.Dot(q, fwd);
                    if (z < 0.2f) { b = default; return false; }
                    float vx = 0.5f + 0.5f * Vector3.Dot(q, right) / (z * th), vy = 0.5f + 0.5f * Vector3.Dot(q, up) / (z * tv);
                    x0 = Mathf.Min(x0, vx); x1 = Mathf.Max(x1, vx); y0 = Mathf.Min(y0, vy); y1 = Mathf.Max(y1, vy);
                }
                b = Rect.MinMaxRect(x0, y0, x1, y1);
                return true;
            }

            float lo = 2f, hi = 250f; Vector3 best = Centred(hi, out _);
            for (int it = 0; it < 30; it++)
            {
                float d = (lo + hi) * 0.5f;
                var pos = Centred(d, out bool fits);
                if (fits) { best = pos; hi = d; } else lo = d;
            }
            return best;
        }

        /// <summary>Where the camera stands and looks for a screen of this shape (review pictures, tests).</summary>
        public void Pose(float aspect, out Vector3 position, out Quaternion rotation) { Fit(aspect); position = fitPos; rotation = fitRot; }

        /// <summary>Where on the screen (viewport) a world point of this room lies in the view (tests).</summary>
        public Vector3 Viewport(Vector3 world)
        {
            var q = world - fitPos; var rot = fitRot;
            float tv = Mathf.Tan(fov * 0.5f * Mathf.Deg2Rad), th = tv * fitAspect;
            float z = Vector3.Dot(q, rot * Vector3.forward);
            return new Vector3(0.5f + 0.5f * Vector3.Dot(q, rot * Vector3.right) / (z * th), 0.5f + 0.5f * Vector3.Dot(q, rot * Vector3.up) / (z * tv), z);
        }

        // ---------------------------------------------------------------- the pointer
        /// <summary>The view looks in from outside the room, through where its front wall and ceiling are: a pointer
        /// ray starts where it enters the room (the hidden wall's and ceiling's colliders are behind it).  False when
        /// the ray misses the room; <paramref name="direct"/> is the way out when it is on the entrance planks.</summary>
        public static bool ClipRay(ref Ray ray, out SidInteractable direct)
        {
            direct = null;
            var v = Active; if (!v) return true;
            var t = v.transform;
            var o = t.InverseTransformPoint(ray.origin); var d = t.InverseTransformDirection(ray.direction);
            const float m = 0.02f;
            var box = v.BoundsXZ;
            bool inRoom = Slab(o, d, new Vector3(box.xMin + m, -0.5f, box.yMin + m), new Vector3(box.xMax - m, v.height - m, box.yMax - m), out float tIn);
            if (v.entranceSize.sqrMagnitude > 0.0001f && v.exit
                && Slab(o, d, v.entranceCentre - v.entranceSize * 0.5f, v.entranceCentre + v.entranceSize * 0.5f, out float tDoor) && (!inRoom || tDoor < tIn))
            {
                direct = v.exit;
                return false;
            }
            if (!inRoom) return false;
            if (tIn > 0) ray.origin += ray.direction * (tIn + 0.01f);
            return true;
        }

        /// <summary>Where a ray (local) enters a box (0 when it starts inside); false when it misses it.</summary>
        static bool Slab(Vector3 o, Vector3 d, Vector3 min, Vector3 max, out float tIn)
        {
            float t0 = 0, t1 = float.MaxValue; tIn = 0;
            for (int i = 0; i < 3; i++)
            {
                if (Mathf.Abs(d[i]) < 1e-6f) { if (o[i] < min[i] || o[i] > max[i]) return false; continue; }
                float a = (min[i] - o[i]) / d[i], b = (max[i] - o[i]) / d[i];
                if (a > b) { var s = a; a = b; b = s; }
                t0 = Mathf.Max(t0, a); t1 = Mathf.Min(t1, b);
                if (t0 > t1) return false;
            }
            tIn = t0;
            return true;
        }

        // ---------------------------------------------------------------- leaving
        /// <summary>The Exit button: out through the location's door to the street, where the usual camera takes over
        /// again.  False when it can't be used right now.</summary>
        public static bool Leave()
        {
            var door = Active ? Active.exit : SidHouseSecurity.CurrentExit;
            var g = SidGame.I; var pl = SidPlayer.I;
            if (!door || !g || !pl || g.Mode != SidGame.GameMode.Play || !SidTutorial.Allows(door)) return false;
            pl.Click.Stop();
            if (pl.IsSeated) pl.Stand();
            g.Interact(door);
            return true;
        }

        /// <summary>A click on a marker: walk up to its thing and use it (as a click on the thing itself does).  False
        /// when it can't be used right now.</summary>
        public static bool Use(SidInteractable it)
        {
            var v = Active; var g = SidGame.I; var pl = SidPlayer.I;
            if (!v || !it || !g || !pl || !g.CanUseGameplayInput || !SidPov.Click) return false;
            if (!it.isActiveAndEnabled || it.occupied || !it.Available) return false;
            if (pl.IsSeated) pl.Stand();
            pl.Click.GoUse(it);
            return pl.Click.Using == it || pl.Click.Active;
        }

        /// <summary>Runs one of this location's actions (the buttons beside Exit).</summary>
        public static void Run(LocationAction a)
        {
            var v = Active; var g = SidGame.I;
            if (a == null || !v || !g || !g.CanUseGameplayInput || !SidTutorial.AllowsAction(a.id)) return;
            try { a.run?.Invoke(v); } catch (Exception e) { Debug.LogException(e); }
        }
    }
}
