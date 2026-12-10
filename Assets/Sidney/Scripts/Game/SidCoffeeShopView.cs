using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace SidneyHarbor.Game
{
    /// <summary>Morning Tide Coffee House seen from one fixed camera (the Current Sitemap's "Coffee House" location).
    /// While the player is inside the coffee shop:
    /// <list type="bullet">
    /// <item>the camera stands still in front of the room and above it, looking in at the counter over the front wall,
    /// like a doll's house: the whole room in one picture.  The player cannot turn, zoom or move it
    /// (<see cref="SidCamera.FixedView"/>): the Follow orbit waits untouched and carries on, exactly as it was, when
    /// they leave.  The room is shown open for it: the ceiling and the front wall are left out
    /// (<see cref="OpenRoomMesh"/>, cut from the room's own model by SidneyCafeOpenRoom), the things on the front wall
    /// with them, and a dark backdrop lies round the room.  Nothing in the room moves or changes;</item>
    /// <item>the three things the sitemap lists are clicked on themselves (<see cref="SidClickMove.Areas"/>): the cash
    /// register = Order Coffee, the pastry display = Look Pastry Case, the menu board = Read Menu.  Each has its own
    /// area, the size of the thing; a click walks up to it and uses it, as a click on anything in town does;</item>
    /// <item>an Exit button on the HUD goes back out to Beacon Avenue through the room's own door.</item>
    /// </list>
    /// Lives on the venue's store root next to <see cref="SidCoffeeShop"/>, which adds it.  Only point and click play
    /// gets the view (automated runs written for the classic camera keep that camera).</summary>
    [DefaultExecutionOrder(200)]         // after SidCamera's LateUpdate: by then it is known whether the view placed the camera
    public sealed class SidCoffeeShopView : MonoBehaviour, SidClickMove.IClickAreas
    {
        public static SidCoffeeShopView I;

        // ---------------------------------------------------------------- the room and the camera
        /// <summary>The room's half width, half depth and height (cafe_furniture.json, "cafe_room": the door is at +z,
        /// the counter along the back wall at -z).</summary>
        public const float HalfWidth = 5.9f, HalfDepth = 4.9f, Height = 3.9f;
        /// <summary>How steeply the camera looks down, and its lens: a long lens from well back keeps the walls upright.</summary>
        public const float Pitch = 31f, Fov = 36f;
        /// <summary>The point of the room in the middle of the picture (room space).</summary>
        static readonly Vector3 Pivot = new Vector3(0, 1.0f, 0.4f);
        /// <summary>The model of the room without its ceiling and front wall (Resources).</summary>
        public const string OpenRoomMesh = "CoffeeShop/cafe_room_open";
        static readonly Color Backdrop = new Color(0.075f, 0.062f, 0.058f, 1);
        static readonly Quaternion Look = Quaternion.Euler(Pitch, 180, 0);

        SidCoffeeShop shop;
        int drivenFrame = -1;
        float fitAspect = -1; Vector3 localEye;
        bool presented;

        /// <summary>The fixed view is on screen (the camera is the coffee shop's).</summary>
        public bool Active => presented;
        /// <summary>The camera's place and direction (world) for this picture shape.</summary>
        public void Pose(float aspect, out Vector3 eye, out Quaternion rotation)
        {
            if (!Mathf.Approximately(aspect, fitAspect)) { fitAspect = aspect; localEye = Fit(aspect); }
            var room = Room;
            eye = room.TransformPoint(localEye); rotation = room.rotation * Look;
        }

        Transform Room => shop && shop.store && shop.store.room ? shop.store.room.transform : null;

        void OnEnable()
        {
            I = this; shop = GetComponent<SidCoffeeShop>();
            drive = Drive;
            if (!SidCamera.FixedViews.Contains(drive)) SidCamera.FixedViews.Add(drive);
        }
        System.Func<SidCamera, bool> drive;

        void OnDisable()
        {
            Present(false);
            if (drive != null) SidCamera.FixedViews.Remove(drive);
            if (ReferenceEquals(SidClickMove.Areas, this)) SidClickMove.Areas = null;
            if (exitHolder) Destroy(exitHolder.gameObject);
            if (I == this) I = null;
        }

        /// <summary>SidCamera asks, each frame its own camera would run: the player is in the coffee shop, so the camera
        /// is ours.</summary>
        bool Drive(SidCamera c)
        {
            var game = SidGame.I; var pl = SidPlayer.I;
            if (!SidPov.Click || !shop || !game || !game.Starting || !pl || c.target != pl.transform || !shop.PlayerInside || !Room) return false;
            Pose(c.cam.aspect, out var eye, out var rot);
            c.transform.SetPositionAndRotation(eye, rot);
            c.cam.fieldOfView = Fov;
            drivenFrame = Time.frameCount;
            return true;
        }

        void LateUpdate()
        {
            Present(drivenFrame == Time.frameCount);
            if (presented && exitButton)
            {
                // (the HUD shows and hides its own children; the button is ours)
                bool show = SidGame.I && SidGame.I.Mode == SidGame.GameMode.Play;
                if (exitButton.gameObject.activeSelf != show) exitButton.gameObject.SetActive(show);
            }
        }

        /// <summary>How far back the camera stands so the whole room is in the picture: the floor to its front edge, the
        /// side walls to their front ends and the back wall to its top (and the crest of the menu board), with a little
        /// air round them.  A narrower window puts it further back.</summary>
        static Vector3 Fit(float aspect)
        {
            Vector3 fwd = Look * Vector3.forward, right = Look * Vector3.right, up = Look * Vector3.up;
            float tv = Mathf.Tan(Fov * 0.5f * Mathf.Deg2Rad), th = tv * Mathf.Max(0.5f, aspect);
            var pts = new List<Vector3>();
            foreach (float x in new[] { -HalfWidth, HalfWidth })
            {
                pts.Add(new Vector3(x, 0, HalfDepth)); pts.Add(new Vector3(x, Height, HalfDepth));
                pts.Add(new Vector3(x, 0, -HalfDepth)); pts.Add(new Vector3(x, Height, -HalfDepth));
            }
            bool Fits(float d)
            {
                var eye = Pivot - fwd * d;
                foreach (var p in pts)
                {
                    var v = p - eye; float z = Vector3.Dot(v, fwd);
                    if (z < 0.5f) return false;
                    float x = Vector3.Dot(v, right) / z, y = Vector3.Dot(v, up) / z;
                    if (Mathf.Abs(x) > th * 0.96f || y > tv * 0.92f || y < -tv * 0.94f) return false;
                }
                return true;
            }
            float lo = 6f, hi = 60f;
            for (int k = 0; k < 20; k++) { float mid = (lo + hi) / 2; if (Fits(mid)) hi = mid; else lo = mid; }
            return Pivot - fwd * hi;
        }

        // ---------------------------------------------------------------- the room shown open
        Camera cam; CameraClearFlags savedClear; Color savedBackground; bool savedOcclusion;
        readonly List<(Renderer r, UnityEngine.Rendering.ShadowCastingMode mode)> shells = new List<(Renderer, UnityEngine.Rendering.ShadowCastingMode)>();
        readonly List<GameObject> openShells = new List<GameObject>();
        readonly List<Renderer> frontProps = new List<Renderer>();
        readonly List<(GameObject g, int layer)> seenThrough = new List<(GameObject, int)>();
        Transform preparedRoom; bool warned;
        const int IgnoreRaycast = 2;

        void Present(bool on)
        {
            if (on == presented) return;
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
                // the room's own shell goes on casting its shadows (so the light in the room is what it was) while the
                // open copy is what is drawn
                if (openShells.Count > 0)
                {
                    foreach (var (r, _) in shells) if (r) r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly;
                    foreach (var g in openShells) if (g) g.SetActive(true);
                    foreach (var r in frontProps) if (r) r.forceRenderingOff = true;
                }
                // the pointer looks in over the front wall and through where the ceiling is: their collision boxes still
                // keep everyone in the room, but a click goes through them to the floor it is on
                foreach (var (g, _) in seenThrough) if (g) g.layer = IgnoreRaycast;
                SidClickMove.Areas = this;
                EnsureHud();
                if (exitButton) exitButton.gameObject.SetActive(true);
                TurnButtons(false);
            }
            else
            {
                if (cam) { cam.clearFlags = savedClear; cam.backgroundColor = savedBackground; cam.useOcclusionCulling = savedOcclusion; }
                cam = null;
                foreach (var (r, mode) in shells) if (r) r.shadowCastingMode = mode;
                foreach (var g in openShells) if (g) g.SetActive(false);
                foreach (var r in frontProps) if (r) r.forceRenderingOff = false;
                foreach (var (g, layer) in seenThrough) if (g) g.layer = layer;
                if (ReferenceEquals(SidClickMove.Areas, this)) SidClickMove.Areas = null;
                if (exitButton) exitButton.gameObject.SetActive(false);
                TurnButtons(true);
            }
        }

        /// <summary>Once per room: its shell and the open copy of it, the things on the front wall, the three things
        /// that are clicked and their areas.</summary>
        void Prepare()
        {
            var room = Room;
            if (!room || preparedRoom == room) return;
            preparedRoom = room;
            shells.Clear(); openShells.Clear(); frontProps.Clear(); seenThrough.Clear();
            // the collision boxes of the ceiling and of the front wall (SidneyCafe.CafeRoom: "Ceiling", and the "Wall" at +z)
            foreach (Transform t in room)
            {
                if (!t.GetComponent<BoxCollider>() || t.GetComponent<Renderer>()) continue;
                if (t.name == "Ceiling" || (t.name == "Wall" && room.InverseTransformPoint(t.position).z > HalfDepth)) seenThrough.Add((t.gameObject, t.gameObject.layer));
            }
            var mesh = Resources.Load<Mesh>(OpenRoomMesh);
            var shell = room.Find("Coffee shop shell");
            if (mesh && shell)
            {
                foreach (var mf in shell.GetComponentsInChildren<MeshFilter>(true))
                {
                    var src = mf.GetComponent<MeshRenderer>();
                    if (!src || src.sharedMaterials.Length != mesh.subMeshCount) continue;
                    shells.Add((src, src.shadowCastingMode));
                    var g = new GameObject("Open room (fixed view)") { layer = mf.gameObject.layer };
                    g.transform.SetParent(mf.transform, false);
                    g.AddComponent<MeshFilter>().sharedMesh = mesh;
                    var r = g.AddComponent<MeshRenderer>();
                    r.sharedMaterials = src.sharedMaterials;
                    r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; r.receiveShadows = src.receiveShadows;
                    r.lightProbeUsage = src.lightProbeUsage; r.reflectionProbeUsage = src.reflectionProbeUsage;
                    r.lightmapIndex = src.lightmapIndex; r.lightmapScaleOffset = src.lightmapScaleOffset;
                    g.SetActive(false);
                    openShells.Add(g);
                    break;
                }
            }
            if (openShells.Count == 0 && !warned)
            {
                warned = true;
                Debug.LogWarning("coffee shop view: the open room model (Resources/" + OpenRoomMesh + ") does not fit the room's shell; the room is shown closed. Run Sidney Harbor > Coffee House > Build the open room.");
            }
            // what hangs on the front wall goes with it: the street behind the windows, the plants on the window sills
            foreach (var r in room.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (shell && r.transform.IsChildOf(shell)) continue;
                if (r.GetComponentInParent<Animator>(true)) continue;        // (people are never hidden)
                var l = room.InverseTransformPoint(r.bounds.center);
                if (l.z > HalfDepth - 0.42f && l.y > 0.3f) frontProps.Add(r);
            }
            FindThings(room);
            exitDoor = null; _ = ExitDoor;
        }

        // ---------------------------------------------------------------- the three things that are clicked
        /// <summary>One click area: a box in room space, the size of the thing, and what a click on it uses.</summary>
        public struct Area { public string action; public Bounds box; public SidInteractable use; }
        readonly List<Area> areas = new List<Area>();
        /// <summary>The click areas (room space), for the checks.</summary>
        public IReadOnlyList<Area> Areas => areas;
        /// <summary>The names of the three actions, as the sitemap lists them.</summary>
        public const string OrderCoffee = "Order Coffee", LookPastryCase = "Look Pastry Case", ReadMenu = "Read Menu";

        void FindThings(Transform room)
        {
            areas.Clear();
            var its = room.GetComponentsInChildren<SidInteractable>(true);
            var order = its.FirstOrDefault(i => i.kind == SidKind.Shop && i.id == SidCoffeeShop.StoreId);
            var pastry = its.FirstOrDefault(i => i.kind == SidKind.CoffeeShop && i.id == "pastry");
            var menu = its.FirstOrDefault(i => i.kind == SidKind.CoffeeShop && i.id == "menu");
            // where the things stand (the room's own furniture; the numbers are the models': make_cafe_furniture.py)
            var counter = Child(room, "Coffee counter"); var display = Child(room, "Pastry case"); var board = Child(room, "cafe_menu_board");
            Vector3 At(Transform t, Vector3 offset, Vector3 fallback) => t ? room.InverseTransformPoint(t.TransformPoint(offset)) : fallback;
            // the cash register on the counter (its end by the pastry case): the base, the keys and the little screen
            if (order) areas.Add(new Area { action = OrderCoffee, use = order,
                box = new Bounds(At(counter, new Vector3(-1.62f, 1.235f, -0.06f), new Vector3(-0.42f, 1.235f, -3.71f)), new Vector3(0.50f, 0.47f, 0.46f)) });
            // the pastry display: the cabinet, the glass case and what stands on it
            if (pastry) areas.Add(new Area { action = LookPastryCase, use = pastry,
                box = new Bounds(At(display, new Vector3(0, 0.89f, 0), new Vector3(-2.35f, 0.89f, -3.65f)), new Vector3(2.9f, 1.78f, 0.88f)) });
            // the menu board on the wall over the counter: the board in its frame, and the arch with the gold cup on top
            if (menu)
            {
                areas.Add(new Area { action = ReadMenu, use = menu,
                    box = new Bounds(At(board, new Vector3(0, 0, 0.06f), new Vector3(1.2f, 2.42f, -4.82f)), new Vector3(2.84f, 1.44f, 0.2f)) });
                areas.Add(new Area { action = ReadMenu, use = menu,
                    box = new Bounds(At(board, new Vector3(0, 0.96f, 0.06f), new Vector3(1.2f, 3.38f, -4.82f)), new Vector3(1.84f, 0.48f, 0.2f)) });
            }
        }

        static Transform Child(Transform root, string name)
        {
            foreach (var t in root.GetComponentsInChildren<Transform>(true)) if (t.name == name) return t;
            return null;
        }

        /// <summary>The thing the pointer is on: the nearest of the areas its ray goes through.</summary>
        public SidInteractable Pick(Ray ray) => PickArea(ray, out var a) ? a.use : null;

        /// <summary>The area the pointer's ray goes through first.</summary>
        public bool PickArea(Ray ray, out Area hit)
        {
            hit = default;
            var room = Room;
            if (!presented || !room) return false;
            var local = new Ray(room.InverseTransformPoint(ray.origin), room.InverseTransformDirection(ray.direction));
            float best = float.MaxValue; bool any = false;
            foreach (var a in areas)
                if (a.use && a.box.IntersectRay(local, out float d) && d < best) { best = d; hit = a; any = true; }
            return any;
        }

        public bool Owns(SidInteractable it)
        {
            if (!presented || !it) return false;
            foreach (var a in areas) if (a.use == it) return true;
            // the door stands in the front wall, which is not in the picture: the pointer crosses the place where it is
            // on its way to the floor behind, so a click there is a click on the floor (Exit, or its prompt beside it, leaves)
            return it == exitDoor;
        }

        // ---------------------------------------------------------------- the HUD: Exit, and no turn arrows
        RectTransform exitHolder; Button exitButton;
        /// <summary>The Exit button (for the checks).</summary>
        public Button ExitButton => exitButton;

        void EnsureHud()
        {
            if (exitHolder || !SidHUD.I) return;
            var hud = SidHUD.I.transform;
            exitHolder = SidUI.New("Coffee shop exit", hud).Fill();
            // (under the HUD's fade, so the door's fade to black covers it too)
            var fade = hud.Find("Fade");
            if (fade) exitHolder.SetSiblingIndex(fade.GetSiblingIndex());
            exitButton = SidUI.Button(exitHolder, "Exit", Leave, SidUI.Style.Primary, 24, 166, 56);
            exitButton.name = "Button Exit";
            // in the bottom right corner, where the HUD's own view button stands in town (it steps aside in here)
            ((RectTransform)exitButton.transform).At(new Vector2(1, 0), new Vector2(-28, 24), new Vector2(166, 56));
            exitButton.navigation = new Navigation { mode = Navigation.Mode.None };
        }

        /// <summary>The Exit button: back out to Beacon Avenue through the room's own door (the same fade, the same spot
        /// on the pavement, the Follow camera behind you again).</summary>
        public void Leave()
        {
            var game = SidGame.I; var pl = SidPlayer.I;
            if (!game || !pl || !shop || !shop.PlayerInside || !game.CanUseGameplayInput) return;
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
                var room = Room; var store = shop ? shop.store : null;
                if (!room || !store) return null;
                return exitDoor = room.GetComponentsInChildren<SidInteractable>(true).FirstOrDefault(i => i.kind == SidKind.Door && i.target && i.target == store.outside);
            }
        }
        SidInteractable exitDoor;

        /// <summary>The HUD's one-line hint, for this room (the town's speaks of turning and zooming the view).</summary>
        public const string Hint = "Click to walk · Click the register, the pastry case or the menu board to use them · Exit to leave · M map · B actions · Esc menu";
        Text hint;

        /// <summary>The HUD's two turn arrows turn the Follow camera and its "Town view" button opens Town Overview; here
        /// there is nothing to turn and no town to look over, so they step aside, and the hint line says what this room
        /// has instead.  Leaving hands them all back to the HUD.</summary>
        void TurnButtons(bool shown)
        {
            if (!SidHUD.I) return;
            // "Town view" opens Town Overview, which only opens outdoors: in here it has nothing to do, and Exit takes its corner
            var townView = SidHUD.I.transform.Find("View controls/Button View");
            if (townView && townView.gameObject.activeSelf != shown) townView.gameObject.SetActive(shown);
            if (!shown)
            {
                foreach (Transform c in SidHUD.I.transform)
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
            foreach (var name in new[] { "View controls/Button Turn left", "View controls/Button Turn right" })
            {
                var b = SidHUD.I.transform.Find(name);
                var g = b ? b.GetComponent<CanvasGroup>() : null;
                if (!g) continue;
                g.alpha = shown ? 0.83f : 0; g.interactable = shown; g.blocksRaycasts = shown;
            }
        }
    }
}
