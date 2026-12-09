using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace SidneyHarbor.Game
{
    /// <summary>The Sidney Library seen from one fixed camera (the Current Sitemap's "Library" location, whose one action
    /// is "Thea's Books").  While the player is inside the library:
    /// <list type="bullet">
    /// <item>the camera stands still in front of the room and above it, looking in over the front wall like a doll's
    /// house: the whole room in one picture.  The player cannot turn, zoom or move it
    /// (<see cref="SidCamera.FixedView"/>): the Follow orbit waits untouched and carries on, exactly as it was, when
    /// they leave.  The room is shown open for it: the ceiling and the front wall are left out (open copies of the
    /// room's own meshes, cut by SidneyLibraryOpenRoom), the things on the front wall with them, and a dark backdrop
    /// lies round the room.  Nothing in the room moves or changes;</item>
    /// <item>the author's books (the stacks on the island bookcase in the middle of the room) are clicked on themselves
    /// (<see cref="SidClickMove.Areas"/>): a click walks up to them and opens the author's page of books in the web
    /// browser (<see cref="SidLibrary.VisitTheaBooks"/>).  While the pointer is on them a small card beside it says
    /// where a click leads, before anything is clicked;</item>
    /// <item>a small sign stands over those books: "Author Thea Dueck's collection";</item>
    /// <item>an Exit button on the HUD goes back out to Beacon Avenue through the room's own door.</item>
    /// </list>
    /// Lives on the venue's store root next to <see cref="SidLibrary"/>, which adds it.  Only point and click play gets
    /// the view (automated runs written for the classic camera keep that camera).</summary>
    [DefaultExecutionOrder(200)]         // after SidCamera's LateUpdate: by then it is known whether the view placed the camera
    public sealed class SidLibraryView : MonoBehaviour, SidClickMove.IClickAreas
    {
        public static SidLibraryView I;

        // ---------------------------------------------------------------- the room and the camera
        /// <summary>The room's half width, half depth and height (SidneyLibraryRoom: the door is at +z, the big arched
        /// window on the back wall at -z).</summary>
        public const float HalfWidth = 8f, HalfDepth = 5f, Height = 4f;
        /// <summary>How steeply the camera looks down, and its lens: a long lens from well back keeps the walls upright.</summary>
        public const float Pitch = 31f, Fov = 36f;
        /// <summary>The point of the room in the middle of the picture (room space).</summary>
        static readonly Vector3 Pivot = new Vector3(0, 1.0f, 0.3f);
        /// <summary>The parts of the room that have a piece of the ceiling or of the front wall in them (the room's own
        /// objects, by name), each with an open copy in Resources; the first is the room itself and has to be there.</summary>
        public static readonly string[] OpenParts = { "Library shell", "Library window frames", "Library wall pictures" };
        /// <summary>What belongs to the ceiling altogether (the glow of its lights).</summary>
        static readonly string[] CeilingParts = { "Library ceiling glow" };
        /// <summary>Where a part's open copy is kept (Resources).</summary>
        public static string OpenMesh(string part) => "Library/" + part.ToLowerInvariant().Replace(' ', '_') + "_open";
        public const string OpenName = "Open room (fixed view)";
        static readonly Color Backdrop = new Color(0.075f, 0.062f, 0.058f, 1);
        static readonly Quaternion Look = Quaternion.Euler(Pitch, 180, 0);

        SidLibrary lib;
        int drivenFrame = -1;
        float fitAspect = -1; Vector3 localEye;
        bool presented;

        /// <summary>The fixed view is on screen (the camera is the library's).</summary>
        public bool Active => presented;
        /// <summary>The camera's place and direction (world) for this picture shape.</summary>
        public void Pose(float aspect, out Vector3 eye, out Quaternion rotation)
        {
            if (!Mathf.Approximately(aspect, fitAspect)) { fitAspect = aspect; localEye = Fit(aspect); }
            var room = Room;
            eye = room.TransformPoint(localEye); rotation = room.rotation * Look;
        }

        Transform Room => lib && lib.store && lib.store.room ? lib.store.room.transform : null;

        // The camera asks one place at a time (SidCamera.FixedView).  Other places with a view of their own put
        // themselves there too, so this one keeps itself at the front and passes the question on when it is not ours.
        System.Func<SidCamera, bool> mine, other;

        void OnEnable()
        {
            I = this; lib = GetComponent<SidLibrary>();
            if (mine == null) mine = Ask;
            Hook();
        }

        void Hook()
        {
            if (SidCamera.FixedView == mine) return;
            other = SidCamera.FixedView; SidCamera.FixedView = mine;
        }

        bool Ask(SidCamera c) => Drive(c) || (other != null && other(c));

        void Update() { Hook(); }

        void OnDisable()
        {
            Present(false);
            if (SidCamera.FixedView == mine) SidCamera.FixedView = other;
            other = null;
            if (ReferenceEquals(SidClickMove.Areas, this)) SidClickMove.Areas = null;
            if (holder) Destroy(holder.gameObject);
            if (I == this) I = null;
        }

        /// <summary>SidCamera asks, each frame its own camera would run: the player is in the library, so the camera is ours.</summary>
        bool Drive(SidCamera c)
        {
            var game = SidGame.I; var pl = SidPlayer.I;
            if (!isActiveAndEnabled || !SidPov.Click || !lib || !game || !game.Starting || !pl || c.target != pl.transform || !lib.PlayerInside || !Room) return false;
            Prepare();
            if (openShells.Count == 0) return false;        // (no open room to show: the library keeps the Follow camera)
            Pose(c.cam.aspect, out var eye, out var rot);
            c.transform.SetPositionAndRotation(eye, rot);
            c.cam.fieldOfView = Fov;
            drivenFrame = Time.frameCount;
            return true;
        }

        void LateUpdate()
        {
            Present(drivenFrame == Time.frameCount);
            // the picture ends just behind the room (other rooms stand under the town too, some of them beyond this one)
            if (presented && cam) cam.farClipPlane = Reach();
            if (!presented || !holder) return;
            // (the HUD shows and hides its own children; these are ours)
            bool play = SidGame.I && SidGame.I.Mode == SidGame.GameMode.Play;
            if (exitButton && exitButton.gameObject.activeSelf != play) exitButton.gameObject.SetActive(play);
            PlaceSign(play);
            PlacePreview(play);
        }

        /// <summary>How far back the camera stands so the whole room is in the picture: the floor to its front edge, the
        /// side walls to their front ends and the back wall to its top, with a little air round them.  A narrower
        /// window puts it further back.</summary>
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
            float lo = 6f, hi = 90f;
            for (int k = 0; k < 22; k++) { float mid = (lo + hi) / 2; if (Fits(mid)) hi = mid; else lo = mid; }
            return Pivot - fwd * hi;
        }

        /// <summary>How far the camera has to see: to the furthest corner of the room and a little more.</summary>
        float Reach()
        {
            float far = 0;
            foreach (float x in new[] { -HalfWidth, HalfWidth })
                foreach (float y in new[] { 0f, Height })
                    far = Mathf.Max(far, Vector3.Distance(localEye, new Vector3(x, y, -HalfDepth)));
            return far + 3f;
        }

        // ---------------------------------------------------------------- the room shown open
        Camera cam; CameraClearFlags savedClear; Color savedBackground; bool savedOcclusion; float savedFar;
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
                cam = SidCamera.I ? SidCamera.I.cam : null;
                if (cam)
                {
                    savedClear = cam.clearFlags; savedBackground = cam.backgroundColor; savedOcclusion = cam.useOcclusionCulling; savedFar = cam.farClipPlane;
                    // nothing but the room is in this picture: a dark backdrop round it, and no town occlusion data
                    // (the camera stands outside the room's walls)
                    cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = Backdrop; cam.useOcclusionCulling = false;
                }
                // the room's own shell goes on casting its shadows (so the light in the room is what it was) while the
                // open copies are what is drawn
                foreach (var (r, _) in shells) if (r) r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly;
                foreach (var g in openShells) if (g) g.SetActive(true);
                foreach (var r in frontProps) if (r) r.forceRenderingOff = true;
                // the pointer looks in over the front wall and through where the ceiling is: their collision boxes still
                // keep everyone in the room, but a click goes through them to the floor it is on
                foreach (var (g, _) in seenThrough) if (g) g.layer = IgnoreRaycast;
                SidClickMove.Areas = this;
                EnsureHud();
                if (holder) holder.gameObject.SetActive(true);
                TurnButtons(false);
            }
            else
            {
                if (cam) { cam.clearFlags = savedClear; cam.backgroundColor = savedBackground; cam.useOcclusionCulling = savedOcclusion; cam.farClipPlane = savedFar; }
                cam = null;
                foreach (var (r, mode) in shells) if (r) r.shadowCastingMode = mode;
                foreach (var g in openShells) if (g) g.SetActive(false);
                foreach (var r in frontProps) if (r) r.forceRenderingOff = false;
                foreach (var (g, layer) in seenThrough) if (g) g.layer = layer;
                if (ReferenceEquals(SidClickMove.Areas, this)) SidClickMove.Areas = null;
                if (holder) holder.gameObject.SetActive(false);
                TurnButtons(true);
            }
        }

        /// <summary>Once per room: its shell and the open copies of it, the things on the front wall and under the
        /// ceiling, the books that are clicked and their area.</summary>
        void Prepare()
        {
            var room = Room;
            if (!room || preparedRoom == room) return;
            preparedRoom = room;
            shells.Clear(); openShells.Clear(); frontProps.Clear(); seenThrough.Clear();
            // the collision boxes of the ceiling and of the front wall (SidneyLibraryRoom: "Ceiling", and the "Wall" at +z)
            foreach (Transform t in room)
            {
                if (!t.GetComponent<BoxCollider>() || t.GetComponent<Renderer>()) continue;
                if (t.name == "Ceiling" || (t.name == "Wall" && room.InverseTransformPoint(t.position).z > HalfDepth)) seenThrough.Add((t.gameObject, t.gameObject.layer));
            }
            var cut = new List<Transform>();
            foreach (var part in OpenParts)
            {
                var t = room.Find(part);
                var src = t ? t.GetComponent<MeshRenderer>() : null;
                var mesh = Resources.Load<Mesh>(OpenMesh(part));
                bool fits = src && mesh && src.sharedMaterials.Length == mesh.subMeshCount;
                if (!fits)
                {
                    if (part != OpenParts[0]) continue;        // (a window frame left on the front wall is not worth losing the view for)
                    foreach (var g in openShells) if (g) Destroy(g);
                    shells.Clear(); openShells.Clear();
                    break;
                }
                var old = t.Find(OpenName);
                if (old) Destroy(old.gameObject);
                var copy = new GameObject(OpenName) { layer = t.gameObject.layer };
                copy.transform.SetParent(t, false);
                copy.AddComponent<MeshFilter>().sharedMesh = mesh;
                var r = copy.AddComponent<MeshRenderer>();
                r.sharedMaterials = src.sharedMaterials;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; r.receiveShadows = src.receiveShadows;
                r.lightProbeUsage = src.lightProbeUsage; r.reflectionProbeUsage = src.reflectionProbeUsage;
                copy.SetActive(false);
                shells.Add((src, src.shadowCastingMode)); openShells.Add(copy); cut.Add(t);
            }
            if (openShells.Count == 0)
            {
                if (!warned)
                {
                    warned = true;
                    Debug.LogWarning("library view: the open room model (Resources/" + OpenMesh(OpenParts[0]) + ") is missing or does not fit the room's shell; the library keeps the Follow camera. Run Sidney Harbor > Library > Build the open room.");
                }
                return;
            }
            // what hangs under the ceiling or on the front wall goes with it: the glow of the ceiling lights, the street
            // behind the front windows
            foreach (var name in CeilingParts)
            {
                var t = room.Find(name); var r = t ? t.GetComponent<Renderer>() : null;
                if (r) frontProps.Add(r);
            }
            foreach (var r in room.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (frontProps.Contains(r) || r.name == OpenName || cut.Any(c => r.transform.IsChildOf(c))) continue;
                if (r.GetComponentInParent<Animator>(true)) continue;        // (people are never hidden)
                var l = room.InverseTransformPoint(r.bounds.center);
                if (l.z > HalfDepth - 0.42f && l.y > 0.3f) frontProps.Add(r);
            }
            FindThings(room);
            exitDoor = null; _ = ExitDoor;
        }

        // ---------------------------------------------------------------- the books that are clicked
        /// <summary>One click area: a box in room space, the size of the thing, and what a click on it uses.</summary>
        public struct Area { public string action; public Bounds box; public SidInteractable use; }
        readonly List<Area> areas = new List<Area>();
        /// <summary>The click areas (room space), for the checks.</summary>
        public IReadOnlyList<Area> Areas => areas;
        /// <summary>The name of the library's action, as the sitemap lists it.</summary>
        public const string TheaBooks = "Thea's Books";

        void FindThings(Transform room)
        {
            areas.Clear();
            var books = lib ? lib.TheaBooks : null;
            if (!books) return;
            // the island bookcase in the middle of the room: its shelves of books and the stacks lying on its top, no
            // more (the rug it stands on and the aisles beside it are floor)
            var c = SidLibrary.TheaIsland; var s = SidLibrary.TheaIslandSize; float top = SidLibrary.TheaBooksTop;
            areas.Add(new Area { action = TheaBooks, use = books, box = new Bounds(new Vector3(c.x, top / 2, c.z), new Vector3(s.x + 0.1f, top, s.z + 0.1f)) });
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

        // ---------------------------------------------------------------- the HUD: Exit, the sign, the link's preview
        RectTransform holder, sign, preview; Button exitButton; Text signText, previewSite, previewNote;
        /// <summary>The Exit button, the sign over the books and the card that says where a click leads (for the checks).</summary>
        public Button ExitButton => exitButton;
        public RectTransform Sign => sign;
        public RectTransform Preview => preview;
        /// <summary>The card is showing: the pointer is on the books.</summary>
        public bool PreviewShown => preview && preview.gameObject.activeInHierarchy;
        /// <summary>What the card says about the click, and where the sign stands (room space: over the far end of the
        /// stacks, clear of the books themselves).</summary>
        public const string PreviewTitle = "Opens a website", PreviewNote = "Click the books to visit " + SidLibrary.TheaBooksLabel + " in your web browser";
        public static readonly Vector3 SignAnchor = new Vector3(0, SidLibrary.TheaBooksTop + 0.04f, -0.5f);
        static readonly Color Wood = SidUI.Hex("#A9632B"), WoodLight = SidUI.Hex("#C98038"), Card = new Color(1, 0.985f, 0.955f, 0.97f);

        void EnsureHud()
        {
            if (holder || !SidHUD.I) return;
            var hud = SidHUD.I.transform;
            holder = SidUI.New("Library view", hud).Fill();
            // (under the HUD's fade, so the door's fade to black covers it too)
            var fade = hud.Find("Fade");
            if (fade) holder.SetSiblingIndex(fade.GetSiblingIndex());

            // the sign over the author's books: a little board on a post
            sign = SidUI.New("Sign over the books", holder);
            sign.anchorMin = sign.anchorMax = new Vector2(0.5f, 0.5f); sign.pivot = new Vector2(0.5f, 0);
            var post = SidUI.Panel(sign, Wood, SidUI.Round, "Post"); post.raycastTarget = false;
            ((RectTransform)post.transform).At(new Vector2(0.5f, 0), Vector2.zero, new Vector2(7, 18));
            var board = SidUI.Panel(sign, WoodLight, SidUI.Round, "Board", true); board.raycastTarget = false;
            var face = SidUI.Panel(board.transform, SidUI.Cream, SidUI.Round, "Face"); face.raycastTarget = false;
            ((RectTransform)face.transform).Fill(4);
            signText = SidUI.Label(face.transform, SidLibrary.TheaSignText.Replace(" collection", "\ncollection"), 19, SidUI.Heavy, SidUI.Ink, TextAnchor.MiddleCenter, "Inscription");
            signText.horizontalOverflow = HorizontalWrapMode.Overflow; signText.lineSpacing = 0.92f;
            signText.rectTransform.Fill(4);
            var size = new Vector2(Mathf.Ceil(signText.preferredWidth) + 30, Mathf.Ceil(signText.preferredHeight) + 18);
            ((RectTransform)board.transform).At(new Vector2(0.5f, 0), new Vector2(0, 12), size);
            sign.sizeDelta = new Vector2(size.x, size.y + 12);

            exitButton = SidUI.Button(holder, "Exit", Leave, SidUI.Style.Primary, 24, 166, 56);
            exitButton.name = "Button Exit";
            // bottom right, above the HUD's own view button
            ((RectTransform)exitButton.transform).At(new Vector2(1, 0), new Vector2(-28, 90), new Vector2(166, 56));
            exitButton.navigation = new Navigation { mode = Navigation.Mode.None };

            // where a click on the books leads, shown beside the pointer while it is on them (under the HUD's own
            // label, which names them)
            var card = SidUI.Panel(holder, Card, SidUI.Round, "Link preview", true); card.raycastTarget = false;
            preview = (RectTransform)card.transform;
            preview.anchorMin = preview.anchorMax = new Vector2(0.5f, 0.5f);
            var title = SidUI.Label(preview, PreviewTitle, 16, SidUI.Bold, SidUI.InkSoft, TextAnchor.UpperLeft, "Title");
            previewSite = SidUI.Label(preview, SidLibrary.TheaBooksSite, 22, SidUI.Heavy, SidUI.Sea, TextAnchor.UpperLeft, "Address");
            previewNote = SidUI.Label(preview, PreviewNote, 16, SidUI.Body, SidUI.Ink, TextAnchor.UpperLeft, "Note");
            float y = -10;
            foreach (var t in new[] { title, previewSite, previewNote })
            {
                t.horizontalOverflow = HorizontalWrapMode.Overflow;
                float h = Mathf.Ceil(t.preferredHeight);
                t.rectTransform.Place(new Vector2(0, 1), new Vector2(1, 1), new Vector2(16, y - h), new Vector2(-16, y));
                y -= h + 2;
            }
            float width = Mathf.Ceil(Mathf.Max(title.preferredWidth, previewSite.preferredWidth, previewNote.preferredWidth)) + 32;
            preview.sizeDelta = new Vector2(width, -y + 8);
            preview.gameObject.SetActive(false);
        }

        /// <summary>The canvas camera, when the HUD is drawn by one (it is an overlay in play; the checks draw it with the camera).</summary>
        Camera UiCamera()
        {
            var canvas = holder.GetComponentInParent<Canvas>();
            canvas = canvas ? canvas.rootCanvas : null;
            return canvas && canvas.renderMode != RenderMode.ScreenSpaceOverlay ? canvas.worldCamera : null;
        }

        /// <summary>The sign keeps its place over the books (the camera does not move; the window may change shape).</summary>
        void PlaceSign(bool show)
        {
            if (!sign) return;
            var room = Room; var c = SidCamera.I ? SidCamera.I.cam : null;
            Vector3 at = default;
            show = show && room && c;
            if (show) { at = c.WorldToScreenPoint(room.TransformPoint(SignAnchor)); show = at.z > 0; }
            if (sign.gameObject.activeSelf != show) sign.gameObject.SetActive(show);
            if (!show) return;
            if (RectTransformUtility.ScreenPointToLocalPointInRectangle(holder, at, UiCamera(), out var local)) sign.anchoredPosition = local;
        }

        /// <summary>The card beside the pointer while it is on the books: a click will open the author's website.</summary>
        void PlacePreview(bool play)
        {
            if (!preview) return;
            var game = SidGame.I; var pl = SidPlayer.I;
            var books = lib ? lib.TheaBooks : null;
            Vector2? test = pl ? pl.Click.TestPointer : null;
            bool show = play && books && game.CanUseGameplayInput && pl && pl.Click.Hover == books && (test.HasValue || !SidPov.PointerOverUI);
            if (preview.gameObject.activeSelf != show) preview.gameObject.SetActive(show);
            if (!show) return;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(holder, test ?? (Vector2)Input.mousePosition, UiCamera(), out var at)) return;
            // under the HUD's label for the thing (to the right of the pointer, or to its left near the edge of the
            // screen); over the pointer instead when there is no room below
            float w = preview.sizeDelta.x, h = preview.sizeDelta.y;
            bool flip = at.x + 30 + w > holder.rect.width * 0.5f - 12;
            bool above = at.y - 62 - h < -holder.rect.height * 0.5f + 12;
            preview.pivot = new Vector2(flip ? 1 : 0, above ? 0 : 1);
            preview.anchoredPosition = at + new Vector2(flip ? -22 : 30, above ? 4 : -62);
        }

        /// <summary>The Exit button: back out to Beacon Avenue through the room's own door (the same fade, the same spot
        /// on the pavement, the Follow camera behind you again).</summary>
        public void Leave()
        {
            var game = SidGame.I; var pl = SidPlayer.I;
            if (!game || !pl || !lib || !lib.PlayerInside || !game.CanUseGameplayInput) return;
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
                var room = Room; var store = lib ? lib.store : null;
                if (!room || !store) return null;
                return exitDoor = room.GetComponentsInChildren<SidInteractable>(true).FirstOrDefault(i => i.kind == SidKind.Door && i.target && i.target == store.outside);
            }
        }
        SidInteractable exitDoor;

        /// <summary>The HUD's one-line hint, for this room (the town's speaks of turning and zooming the view).</summary>
        public const string Hint = "Click to walk · Click the books on the middle bookcase to visit " + SidLibrary.TheaBooksLabel + " online · Exit to leave · M map · B actions · Esc menu";
        Text hint;

        /// <summary>The HUD's two turn arrows turn the Follow camera; here there is nothing to turn, so they step aside,
        /// and the hint line says what this room has instead.  Leaving hands both back to the HUD.</summary>
        void TurnButtons(bool shown)
        {
            if (!SidHUD.I) return;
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
