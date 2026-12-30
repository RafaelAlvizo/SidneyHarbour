using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace SidneyHarbor.Game
{
    /// <summary>A room behind a door seen from one fixed camera, like a doll's house: the camera stands in front of the
    /// room and above it and looks in over the front wall, the whole room in one picture.  While the player is in the
    /// room:
    /// <list type="bullet">
    /// <item>the camera is the room's (<see cref="SidCamera.FixedViews"/>): the player cannot turn, zoom or move it, and
    /// the Follow orbit waits untouched, so leaving gives back the camera exactly as leaving the room always did;</item>
    /// <item>the room is shown open: an open copy of its shell (<see cref="OpenRoomMesh"/>: the shell's own mesh without
    /// the ceiling and the front wall) is drawn instead of the shell, which goes on casting its shadows; what hangs on
    /// the front wall goes with it; a dark backdrop lies round the room.  Nothing in the room moves or changes;</item>
    /// <item>the pointer looks in through where the ceiling and the front wall are, so their collision boxes let clicks
    /// through to the floor (they still keep everyone in the room), and the door in the hidden front wall is not
    /// clicked from across the room;</item>
    /// <item>an Exit button on the HUD leaves through the room's own door.  The HUD's turn arrows and its Town view
    /// button (there is nothing to turn, and Town Overview only opens outdoors) step aside meanwhile.</item>
    /// </list>
    /// A place adds a small class of its own that names its store, its open room and its hint line
    /// (<see cref="SidSaanichMotorsView"/>).  Only point and click play gets the view: automated runs written for the
    /// classic camera keep that camera.</summary>
    [DefaultExecutionOrder(200)]         // after SidCamera's LateUpdate: by then it is known whether the view placed the camera
    public abstract class SidFixedRoomView : MonoBehaviour, SidClickMove.IClickAreas
    {
        // ---------------------------------------------------------------- what a place says about itself
        /// <summary>The place (its room, its street door).</summary>
        public abstract SidStore Store { get; }
        /// <summary>The room's shell without its ceiling and front wall (a mesh under Resources).</summary>
        protected virtual string OpenRoomMesh => null;
        /// <summary>The HUD's one-line hint while in the room.</summary>
        public abstract string Hint { get; }
        /// <summary>The name of the room's shell (the child of the room that holds its walls, floor and ceiling).</summary>
        protected virtual string ShellName => "Shell";
        /// <summary>How steeply the camera looks down, and its lens: a long lens from well back keeps the walls upright.</summary>
        public virtual float Pitch => 31f;
        public virtual float Fov => 36f;

        static readonly Color Backdrop = new Color(0.075f, 0.062f, 0.058f, 1);

        // ---------------------------------------------------------------- the room and the camera
        /// <summary>The room's half width, half depth and height (the door is at +z), read from its collision boxes.</summary>
        public float HalfWidth { get; protected set; }
        public float HalfDepth { get; protected set; }
        public float Height { get; protected set; }
        protected virtual Vector3 FloorCentre => Vector3.zero;
        protected virtual float FrontWallZ => HalfDepth;

        /// <summary>The tutorial's realty slide (SidSlideTour): the room is drawn this much of the screen's width further
        /// right, so its marker stands clear of the house catalogue on the left.  0 everywhere else.</summary>
        internal static float Aside;
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetAside() => Aside = 0;

        System.Func<SidCamera, bool> drive;
        int drivenFrame = -1;
        float fitAspect = -1; Vector3 localEye;
        bool presented;
        Quaternion Look => Quaternion.Euler(Pitch, 180, 0);

        /// <summary>The fixed view is on screen (the camera is the room's).</summary>
        public bool Active => presented;
        public Transform Room { get { var s = Store; return s && s.room ? s.room.transform : null; } }
        /// <summary>The room's own frame: the middle of its floor, +z towards the door.  The shell stands on it (a room's
        /// root object may stand anywhere: SidneyPolish.ClosedRoom leaves it at the scene's origin).</summary>
        public Transform Frame
        {
            get
            {
                var room = Room;
                if (!room) return null;
                if (frame && framedRoom == room) return frame;
                framedRoom = room;
                var shell = room.Find(ShellName);
                return frame = shell ? shell : room;
            }
        }
        Transform frame, framedRoom;
        bool PlayerInside { get { var s = Store; return s && s.room && SidRoom.Current == s.room; } }

        /// <summary>The camera's place and direction (world) for this picture shape.</summary>
        public void Pose(float aspect, out Vector3 eye, out Quaternion rotation)
        {
            Measure();
            if (!Mathf.Approximately(aspect, fitAspect)) { fitAspect = aspect; localEye = Fit(aspect); }
            var f = Frame;
            eye = f.TransformPoint(localEye + FloorCentre); rotation = f.rotation * Look;
        }

        protected virtual void OnEnable()
        {
            drive = Drive;
            if (!SidCamera.FixedViews.Contains(drive)) SidCamera.FixedViews.Add(drive);
        }

        protected virtual void OnDisable()
        {
            Present(false);
            if (drive != null) SidCamera.FixedViews.Remove(drive);
            if (ReferenceEquals(SidClickMove.Areas, this)) SidClickMove.Areas = null;
            if (exitHolder) Destroy(exitHolder.gameObject);
        }

        /// <summary>SidCamera asks, each frame its own camera would run: the player is in this room, so the camera is ours.</summary>
        bool Drive(SidCamera c)
        {
            var game = SidGame.I; var pl = SidPlayer.I;
            if (!SidPov.Click || !game || !game.Starting || !pl || c.target != pl.transform || !PlayerInside) return false;
            Pose(c.cam.aspect, out var eye, out var rot);
            if (Aside != 0)
            {
                float away = Vector3.Dot(Frame.TransformPoint(FloorCentre) - eye, rot * Vector3.forward);
                eye -= rot * Vector3.right * (Aside * 2 * away * Mathf.Tan(Fov * .5f * Mathf.Deg2Rad) * c.cam.aspect);
            }
            c.transform.SetPositionAndRotation(eye, rot);
            c.cam.fieldOfView = Fov;
            drivenFrame = Time.frameCount;
            return true;
        }

        protected virtual void LateUpdate()
        {
            Present(drivenFrame == Time.frameCount);
            PointedPrompts();
            if (presented && exitButton)
            {
                // (the HUD shows and hides its own children; the button is ours)
                bool show = SidGame.I && SidGame.I.Mode == SidGame.GameMode.Play;
                if (exitButton.gameObject.activeSelf != show) exitButton.gameObject.SetActive(show);
            }
        }

        Transform measured;
        /// <summary>The room's size, from the collision boxes every room behind a door has (SidneyPolish.Shell): its side
        /// walls, its front wall and its ceiling.</summary>
        protected virtual void Measure()
        {
            var room = Room;
            if (!room || measured == room) return;
            measured = room; fitAspect = -1;
            float hw = 0, hd = 0, h = 0; var f = Frame;
            foreach (Transform t in room)
            {
                var b = t.GetComponent<BoxCollider>(); if (!b || t.GetComponent<Renderer>()) continue;
                var l = f.InverseTransformPoint(t.position);
                if (t.name == "Ceiling") h = l.y - b.size.y / 2;
                else if (t.name == "Wall" && b.size.x < b.size.z) hw = Mathf.Max(hw, Mathf.Abs(l.x) - b.size.x / 2);
                else if (t.name == "Wall" && l.z > 0) hd = Mathf.Max(hd, l.z - b.size.z / 2);
            }
            HalfWidth = hw > 1 ? hw : 5; HalfDepth = hd > 1 ? hd : 4; Height = h > 1 ? h : 3.4f;
        }

        /// <summary>Where the camera stands (room space) so the whole room is in the picture: the floor to its front edge,
        /// the side walls to their front ends and the back wall to its top, with a little air round them and as much
        /// above the room as below it.  A narrower window puts it further back.</summary>
        Vector3 Fit(float aspect)
        {
            var look = Look;
            Vector3 fwd = look * Vector3.forward, right = look * Vector3.right, up = look * Vector3.up;
            float tv = Mathf.Tan(Fov * 0.5f * Mathf.Deg2Rad), th = tv * Mathf.Max(0.5f, aspect);
            var pts = new List<Vector3>();
            foreach (float x in new[] { -HalfWidth, HalfWidth })
            {
                pts.Add(new Vector3(x, 0, HalfDepth)); pts.Add(new Vector3(x, Height, HalfDepth));
                pts.Add(new Vector3(x, 0, -HalfDepth)); pts.Add(new Vector3(x, Height, -HalfDepth));
            }
            var pivot = new Vector3(0, Height * 0.25f, 0);
            Vector3 Eye(float d, float lift) => pivot - fwd * d + up * lift;
            void Extent(Vector3 eye, out float side, out float top, out float bottom, out bool ahead)
            {
                side = 0; top = float.MinValue; bottom = float.MaxValue; ahead = true;
                foreach (var p in pts)
                {
                    var v = p - eye; float z = Vector3.Dot(v, fwd);
                    if (z < 0.5f) { ahead = false; return; }
                    float x = Vector3.Dot(v, right) / z, y = Vector3.Dot(v, up) / z;
                    side = Mathf.Max(side, Mathf.Abs(x)); top = Mathf.Max(top, y); bottom = Mathf.Min(bottom, y);
                }
            }
            float lift = 0, dist = 20;
            for (int pass = 0; pass < 4; pass++)
            {
                float lo = 4f, hi = 80f;
                for (int k = 0; k < 22; k++)
                {
                    float mid = (lo + hi) / 2;
                    Extent(Eye(mid, lift), out float side, out float top, out float bottom, out bool ahead);
                    if (ahead && side <= th * 0.96f && top <= tv * 0.93f && bottom >= -tv * 0.93f) hi = mid; else lo = mid;
                }
                dist = hi;
                // as much air above the room as below it
                Extent(Eye(dist, lift), out _, out float t2, out float b2, out bool ok);
                if (!ok) break;
                lift += (t2 + b2) * 0.5f * dist;
            }
            return Eye(dist, lift);
        }

        // ---------------------------------------------------------------- the room shown open
        Camera cam; CameraClearFlags savedClear; Color savedBackground; bool savedOcclusion;
        readonly List<(Renderer r, UnityEngine.Rendering.ShadowCastingMode mode)> shells = new List<(Renderer, UnityEngine.Rendering.ShadowCastingMode)>();
        readonly List<GameObject> openShells = new List<GameObject>();
        readonly List<Renderer> frontProps = new List<Renderer>();
        readonly SidRoomSeeThrough seenThrough = new SidRoomSeeThrough();
        Transform preparedRoom; bool warned;

        static SidFixedRoomView showing;
        void Present(bool on)
        {
            if (on == presented) return;
            // (straight from one room into another, as the tutorial goes: the first gives the camera back before this one
            // takes it, whichever of them runs first)
            if (on) { if (showing && showing != this) showing.Present(false); showing = this; }
            else if (showing == this) showing = null;
            presented = on;
            if (on)
            {
                Prepare();
                cam = SidCamera.I ? SidCamera.I.cam : null;
                if (cam)
                {
                    savedClear = cam.clearFlags; savedBackground = cam.backgroundColor; savedOcclusion = cam.useOcclusionCulling;
                    // nothing but the room is in this picture: a dark backdrop round it, and no town occlusion data
                    // (the camera stands outside the room's walls)
                    cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = Backdrop; cam.useOcclusionCulling = false;
                }
                if (openShells.Count > 0)
                {
                    foreach (var (r, _) in shells) if (r) r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly;
                    foreach (var g in openShells) if (g) g.SetActive(true);
                    foreach (var r in frontProps) if (r) r.forceRenderingOff = true;
                }
                seenThrough.Set(true);
                SidClickMove.Areas = this;
                EnsureHud();
                if (exitButton) exitButton.gameObject.SetActive(true);
                Hud(false);
            }
            else
            {
                if (cam) { cam.clearFlags = savedClear; cam.backgroundColor = savedBackground; cam.useOcclusionCulling = savedOcclusion; }
                cam = null;
                foreach (var (r, mode) in shells) if (r) r.shadowCastingMode = mode;
                foreach (var g in openShells) if (g) g.SetActive(false);
                foreach (var r in frontProps) if (r) r.forceRenderingOff = false;
                seenThrough.Set(false);
                if (ReferenceEquals(SidClickMove.Areas, this)) SidClickMove.Areas = null;
                if (exitButton) exitButton.gameObject.SetActive(false);
                Hud(true);
            }
        }

        /// <summary>Once per room: its shell and the open copy of it, the things on the front wall, the collision boxes
        /// the pointer looks through, the door.</summary>
        void Prepare()
        {
            var room = Room;
            if (!room || preparedRoom == room) return;
            preparedRoom = room;
            Measure();
            shells.Clear(); openShells.Clear(); frontProps.Clear(); pointedThings.Clear();
            var f = Frame;
            seenThrough.Find(room, f, FrontWallZ);
            var shell = room.Find(ShellName);
            OpenShell(room, shell);
            // what hangs on the front wall goes with it
            foreach (var r in room.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (shell && r.transform.IsChildOf(shell)) continue;
                if (r.GetComponentInParent<Animator>(true)) continue;
                var l = f.InverseTransformPoint(r.bounds.center);
                if (l.z > FrontWallZ - 0.42f && l.y > 0.3f) frontProps.Add(r);
            }
            exitDoor = null; _ = ExitDoor;
            OnPrepared(room);
        }

        protected virtual void OpenShell(Transform room, Transform shell)
        {
            AddShell(shell ? shell.GetComponentInChildren<MeshFilter>(true) : null, Resources.Load<Mesh>(OpenRoomMesh));
        }

        protected void AddShell(MeshFilter filter, Mesh mesh)
        {
            var src = filter ? filter.GetComponent<MeshRenderer>() : null;
            if (mesh && src && src.sharedMaterials.Length == mesh.subMeshCount)
            {
                shells.Add((src, src.shadowCastingMode));
                var g = new GameObject("Open room (fixed view)") { layer = filter.gameObject.layer };
                g.transform.SetParent(filter.transform, false);
                g.AddComponent<MeshFilter>().sharedMesh = mesh;
                var r = g.AddComponent<MeshRenderer>();
                r.sharedMaterials = src.sharedMaterials;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; r.receiveShadows = src.receiveShadows;
                r.lightProbeUsage = src.lightProbeUsage; r.reflectionProbeUsage = src.reflectionProbeUsage;
                r.lightmapIndex = src.lightmapIndex; r.lightmapScaleOffset = src.lightmapScaleOffset;
                g.SetActive(false);
                openShells.Add(g);
            }
            else if (!warned)
            {
                warned = true;
                Debug.LogWarning(name + ": cannot show the open room for " + ShellName);
            }
        }

        /// <summary>The room has been looked over (once per room): a place finds the things of its own here.</summary>
        protected virtual void OnPrepared(Transform room) { }

        // ---------------------------------------------------------------- clicks
        /// <summary>A thing of the room that answers only to the pointer: it has click areas of its own (boxes in the room's
        /// frame, the size of the thing), and its prompt shows only while the pointer is on one of them.</summary>
        public sealed class Pointed
        {
            /// <summary>What a click on the thing uses (the player walks up to it first, as with any click).</summary>
            public SidInteractable use;
            public readonly List<Bounds> areas = new List<Bounds>();
            internal int pointedFrame = -9, walkingFrame = -9;
        }
        readonly List<Pointed> pointedThings = new List<Pointed>();
        /// <summary>The room's things that answer only to the pointer (none in most rooms).</summary>
        public IReadOnlyList<Pointed> PointedThings => pointedThings;

        /// <summary>Make a thing of the room answer only to the pointer (from <see cref="OnPrepared"/>).  While the view
        /// is on it can be used while the pointer is on one of its areas, and while the player is walking up to it after
        /// a click (so the click is carried out on arriving); standing beside it is not enough, so its prompt does not
        /// sit on the screen.  With the classic camera, where the view is off, it is used like every other point.</summary>
        protected Pointed AddPointed(SidInteractable use, params Bounds[] areas)
        {
            if (!use) return null;
            var thing = new Pointed { use = use }; thing.areas.AddRange(areas);
            var before = use.available;
            use.available = () => (before == null || before()) && (!presented || Time.frameCount - thing.pointedFrame <= 1 || Time.frameCount - thing.walkingFrame <= 1);
            pointedThings.Add(thing);
            return thing;
        }

        /// <summary>The pointed thing the pointer's ray goes through first (most rooms have none: their things are
        /// clicked as everywhere else).</summary>
        public virtual SidInteractable Pick(Ray ray)
        {
            var f = Frame;
            if (!presented || !f || pointedThings.Count == 0) return null;
            var local = new Ray(f.InverseTransformPoint(ray.origin), f.InverseTransformDirection(ray.direction));
            Pointed hit = null; float best = float.MaxValue;
            foreach (var thing in pointedThings)
            {
                if (!thing.use) continue;
                foreach (var b in thing.areas) if (b.IntersectRay(local, out float d) && d < best) { best = d; hit = thing; }
            }
            if (hit == null) return null;
            hit.pointedFrame = Time.frameCount;
            return hit.use;
        }

        /// <summary>The door stands in the front wall, which is not in the picture: the pointer crosses the place where it
        /// is on its way to the floor behind, so a click there is a click on the floor (Exit, or the door's prompt
        /// beside it, leaves).  A pointed thing is clicked on itself, not by pointing near its prompt.</summary>
        public virtual bool Owns(SidInteractable it)
        {
            if (!presented || !it) return false;
            if (it == exitDoor) return true;
            foreach (var thing in pointedThings) if (thing.use == it) return true;
            return false;
        }

        RectTransform promptPill; Text promptText;
        /// <summary>Each frame: which pointed thing the player is walking up to, and the HUD's prompt at the bottom of the
        /// screen, which belongs to the pointer for these things: up while the pointer is on one, wherever the player
        /// stands, and down again as soon as it leaves.  Every other prompt is the HUD's own, untouched.</summary>
        void PointedPrompts()
        {
            if (!presented || pointedThings.Count == 0 || !SidHUD.I) return;
            var pl = SidPlayer.I; var game = SidGame.I;
            Pointed now = null;
            foreach (var thing in pointedThings)
            {
                if (!thing.use || !pl) continue;
                if (pl.Click.Using == thing.use) thing.walkingFrame = Time.frameCount;
                if (pl.Click.Hover == thing.use && game && game.CanUseGameplayInput) now = thing;
            }
            // (a thing with a location pin is named by its pin and the hover bubble: no prompt card under them as well)
            if (now != null && SidLocationPins.Covers(now.use)) now = null;
            if (!promptPill)
            {
                promptPill = SidHUD.I.transform.Find("Prompt") as RectTransform;
                if (!promptPill) return;
                foreach (Transform c in promptPill) { var t = c.GetComponent<Text>(); if (t) promptText = t; }
            }
            if (!promptText) return;
            if (now != null)
            {
                if (!promptPill.gameObject.activeSelf) promptPill.gameObject.SetActive(true);
                if (promptText.text != now.use.Prompt) promptText.text = now.use.Prompt;
            }
            else if (promptPill.gameObject.activeSelf)
                foreach (var thing in pointedThings)
                    if (thing.use && promptText.text == thing.use.Prompt) { promptPill.gameObject.SetActive(false); break; }
        }

        // ---------------------------------------------------------------- the HUD: Exit, and no camera buttons
        RectTransform exitHolder; Button exitButton; SidInteractable exitDoor; Text hint;
        /// <summary>The Exit button (for the checks).</summary>
        public Button ExitButton => exitButton;

        void EnsureHud()
        {
            if (exitHolder || !SidHUD.I) return;
            var hud = SidHUD.I.transform;
            exitHolder = SidUI.New(name + " exit", hud).Fill();
            // (under the HUD's fade, so the door's fade to black covers it too)
            var fade = hud.Find("Fade");
            if (fade) exitHolder.SetSiblingIndex(fade.GetSiblingIndex());
            exitButton = SidPinUI.Shortcut(exitHolder, "Exit", Leave);
            exitButton.name = "Button Exit";
            // in the bottom right corner, where the HUD's own view button stands in town (it steps aside in here)
            ((RectTransform)exitButton.transform).At(new Vector2(1, 0), SidHUD.CornerButton, new Vector2(SidPinUI.ShortcutWidth("Exit"), 56));      // beside the Phone button (SH-051)
            exitButton.navigation = new Navigation { mode = Navigation.Mode.None };
        }

        /// <summary>The Exit button: back out through the room's own door (the same fade, the same spot on the pavement,
        /// the Follow camera behind you again).</summary>
        public void Leave()
        {
            var game = SidGame.I; var pl = SidPlayer.I;
            if (!game || !pl || !PlayerInside || !game.CanUseGameplayInput) return;
            var door = ExitDoor;
            if (!door) return;
            pl.Click.Stop();
            game.Interact(door);
        }

        /// <summary>The room's door back to the street.</summary>
        public SidInteractable ExitDoor
        {
            get
            {
                if (exitDoor) return exitDoor;
                var room = Room; var store = Store;
                if (!room || !store) return null;
                return exitDoor = room.GetComponentsInChildren<SidInteractable>(true).FirstOrDefault(i => i.kind == SidKind.Door && i.target && i.target == store.outside);
            }
        }

        /// <summary>The HUD's "Town view" button opens Town Overview; here there is no town to look over, so it steps
        /// aside, and the hint line says what this room has instead.  Leaving hands them back to the HUD.  (The HUD's
        /// turn arrows are Town view's own since SH-053: they are not on the screen here or in the street.)</summary>
        void Hud(bool town)
        {
            if (!SidHUD.I) return;
            var root = SidHUD.I.transform;
            var townView = root.Find("View controls/Button View");
            if (townView && townView.gameObject.activeSelf != town) townView.gameObject.SetActive(town);
            if (!town)
            {
                foreach (Transform c in root)
                {
                    var t = c.GetComponent<Text>();
                    if (t && t.text == SidControls.HudHintPointing) { hint = t; t.text = Hint; break; }
                }
            }
            else if (hint)
            {
                if (hint.text == Hint) hint.text = "";         // (empty: the HUD writes its own hint again)
                hint = null;
            }
        }
    }
}
