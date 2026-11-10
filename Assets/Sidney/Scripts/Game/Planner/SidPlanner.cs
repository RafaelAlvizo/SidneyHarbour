using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering;

namespace SidneyHarbor.Game
{
    /// <summary>Town Planner / developer mode (launch with dev.cmd; flag -sidneyTownPlanner).  It runs the real game
    /// and the real saved town, then lets you fly around, test population and plan a restructuring of the existing
    /// objects.  Planned moves are drawn on top of the untouched town (the originals are hidden and redrawn at the
    /// planned pose); nothing in the scene, the project or a normal save is changed.  Proposals are saved and
    /// exported as data under Reports/Sidney/TownPlanner.  See Docs/TOWN_PLANNER.md.</summary>
    public sealed partial class SidPlanner : MonoBehaviour
    {
        public static SidPlanner I;
        public const string Flag = "-sidneyTownPlanner", TestFlag = "-sidneyTownPlannerTest";
        public static bool Requested { get { var a = Environment.GetCommandLineArgs(); return a.Contains(Flag) || a.Contains(TestFlag); } }
        public static bool TestRun => Environment.GetCommandLineArgs().Contains(TestFlag);

        public SidPlannerCatalog Catalog { get; private set; }
        public SidPlannerProposal Proposal { get; private set; }
        public string TownState { get; private set; } = "starting";
        public bool Ready { get; private set; }
        public string Failure { get; private set; }
        public enum View { Fly, Top, Character, Showroom, Houses }
        public View CurrentView { get; private set; } = View.Fly;
        public enum Tool { Select, Area }
        public Tool CurrentTool = Tool.Select;

        /// <summary>Selected object ids; the last one is the primary (the pivot for rotation and typed values).</summary>
        public readonly List<string> Selection = new List<string>();
        public string SelectedArea;
        public bool snap = true; public float grid = 0.5f, rotSnap = 15f;
        public bool groupSelect = true;
        public bool Paused { get; private set; }
        /// <summary>Show the original town (the proposal is kept, just not drawn): hold or toggle with O.</summary>
        public bool PreviewOriginal { get => previewOriginal; set { if (previewOriginal != value) { previewOriginal = value; lastRevision = -1; } } }
        bool previewOriginal;

        Camera cam;
        Vector3 flyPos; float flyYaw, flyPitch; public float flySpeed = 14f;
        Vector3 topCenter; public float topSize = 120f;
        float camFov = 55;
        static readonly Vector3 TownCentre = new Vector3(-116, 0, -10);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (Requested && !I && UnityEngine.Object.FindAnyObjectByType<SidGame>()) new GameObject("Town Planner (dev)").AddComponent<SidPlanner>();
        }

        void Awake() { I = this; }
        void OnDestroy()
        {
            if (I == this) I = null;
            Time.timeScale = 1;
            SidGame.EscapeHandlers.Remove(OnEscape);
            if (SidUI.Root) SidUI.Root.enabled = true;
            LeaveInterior();
            RestoreAllRenderers();
        }

        IEnumerator Start()
        {
            // Never touch a real save: like the other automated runs, the planner needs its own folder.
            if (string.IsNullOrEmpty(SidSave.Arg("-sidneySaveDir")))
            {
                Failure = "The Town Planner needs -sidneySaveDir <folder> so it never touches your real save. Launch it with dev.cmd.";
                Debug.LogError("TOWN_PLANNER " + Failure); yield break;
            }
            SidGame.EscapeHandlers.Add(OnEscape);
            yield return new WaitForSecondsRealtime(2.5f);
            float deadline = Time.realtimeSinceStartup + 60;
            while ((!SidGame.I || !SidWorld.I) && Time.realtimeSinceStartup < deadline) yield return null;
            if (!SidGame.I) { Failure = "The game did not start (no SidGame in the scene)."; yield break; }
            if (!SidGame.I.Started) SidGame.I.NewGame("Town planner", new SidLook { modelId = SidLooks.DefaultModel });
            while ((!SidGame.I.Started || SidGame.I.Mode != SidGame.GameMode.Play) && Time.realtimeSinceStartup < deadline) yield return null;
            if (!SidGame.I.Started) { Failure = "A planning game could not be started (see the Unity console)."; Debug.LogError("TOWN_PLANNER " + Failure); yield break; }
            SidWorld.I.clockRunning = false; SidSave.State.minutes = 13 * 60;
            if (SidWorld.I.weather) SidWorld.I.SetWeatherChoice(1, false, true);
            // Town state: the project's own housing state, not a new phase system.  "settled" claims the first free
            // plot (deterministic) so every resident home stands, as SidTownBaseline does for its "after" views.
            bool newLife = (SidSave.Arg("-sidneyPlannerState") ?? "").ToLowerInvariant() == "new";
            if (!newLife) yield return Settle(false);
            else TownState = "new-life";
            yield return new WaitForSecondsRealtime(0.5f);
            Rescan();
            Proposal = new SidPlannerProposal { catalog = Catalog, createdUtc = DateTime.UtcNow.ToString("o") };
            cam = SidCamera.I ? SidCamera.I.cam : Camera.main;
            if (!cam) cam = Camera.main;
            camFov = cam ? cam.fieldOfView : 55;
            CaptureSimulation();
            ResetCamera();
            EnterPlanning(View.Fly);
            Ready = true;
            Status("Town Planner ready: " + Catalog.Items.Count + " objects. F1 shows the controls.", 6);
            Debug.Log("TOWN_PLANNER ready: " + Catalog.Items.Count + " objects, " + Catalog.Groups.Count + " groups, data " + Catalog.DataHash + ", scene " + Catalog.SceneHash + ", state " + TownState);
            string load = SidSave.Arg("-sidneyPlannerLoad");
            if (!string.IsNullOrEmpty(load)) LoadProposal(load);
            if (TestRun) StartCoroutine(SidPlannerSelfTest.Run(this));
            else if (Environment.GetCommandLineArgs().Contains(HousesTestFlag)) StartCoroutine(SidPlannerHousesTest.Run(this));
            else if ((SidSave.Arg("-sidneyPlannerView") ?? "").ToLowerInvariant() == "houses") EnterHouses();
        }

        /// <summary>Claim the first free plot (by id) so the neighbourhood is populated: the game's own "settled" town.</summary>
        IEnumerator Settle(bool rescan)
        {
            var hs = SidHousing.I;
            if (!hs || !hs.Ready) { TownState = "no-housing"; yield break; }
            if (hs.Owned != null) { TownState = "settled:" + hs.Owned.plotId; yield break; }
            var plot = hs.PlotIds.Where(hs.IsFree).OrderBy(x => x, StringComparer.Ordinal).FirstOrDefault();
            if (plot != null && hs.TestClaim(plot, "")) { TownState = "settled:" + plot; yield return new WaitForSecondsRealtime(1.5f); }
            else TownState = "new-life";
            if (rescan) { Rescan(); Status("Town settled on " + plot + ": resident homes are standing. The catalog was refreshed.", 5); }
        }
        public void SettleNow() { if (TownState == "new-life") StartCoroutine(Settle(true)); }

        void Rescan()
        {
            RestoreAllRenderers();
            if (CurrentView != View.Showroom) { ShowAssets = new List<ShowAsset>(); ShowSelected = null; }
            Catalog?.Release();
            Catalog = SidPlannerCatalog.Scan();
            if (Proposal != null) Proposal.catalog = Catalog;
            meshCache.Clear();
            Selection.RemoveAll(id => Catalog.Get(id) == null);
            lastRevision = -1;
            foreach (var l in hiddenLayers.ToList()) ApplyLayer(l, true);
            foreach (var n in Catalog.Notes) Debug.Log("TOWN_PLANNER " + n);
            WriteInventory();
        }

        /// <summary>Every catalogued object with its id, source and pose: Reports/Sidney/TownPlanner/baseline-objects.tsv.
        /// Handy to look an id up, and to diff two baselines.</summary>
        void WriteInventory()
        {
            try
            {
                var inv = System.Globalization.CultureInfo.InvariantCulture;
                var lines = new List<string> { "# Town Planner baseline " + Catalog.SceneHash + " (data " + Catalog.DataHash + ", state " + TownState + ")", "id\tcategory\tname\tx\tz\tyaw\tgroup\tsourceKind\tsourceFile\tsourceRef\tmatchDistance" };
                foreach (var it in Catalog.Items.OrderBy(i => i.id, StringComparer.Ordinal))
                    lines.Add(string.Join("\t", it.id, it.category, it.name, it.origPos.x.ToString("0.00", inv), it.origPos.z.ToString("0.00", inv), it.origYaw.ToString("0.0", inv),
                        it.groupId ?? "", it.sourceKind, it.sourceFile, it.sourceRef ?? "", it.matchDistance.ToString("0.00", inv)) + (it.dynamicPose ? "\t(dynamic)" : ""));
                System.IO.Directory.CreateDirectory(SidPlannerIO.Folder);
                System.IO.File.WriteAllLines(System.IO.Path.Combine(SidPlannerIO.Folder, "baseline-objects.tsv"), lines);
            }
            catch (Exception e) { Debug.LogWarning("TOWN_PLANNER inventory not written: " + e.Message); }
        }

        bool OnEscape()
        {
            if (!Ready || CurrentView == View.Character) return false;
            if (help) { help = false; return true; }
            if (photoMode) { SetPhotoMode(false); return true; }
            if (CurrentView == View.Showroom || CurrentView == View.Houses) { EnterPlanning(View.Fly); return true; }
            if (loadMenu) { loadMenu = false; return true; }
            if (dragging != Drag.None) { CancelDrag(); return true; }
            if (CurrentTool == Tool.Area) { CurrentTool = Tool.Select; return true; }
            Selection.Clear(); SelectedArea = null; return true;
        }

        // ================================================================== views
        public void EnterPlanning(View v)
        {
            if (v == View.Character) { EnterCharacter(); return; }
            if (v == View.Showroom) { EnterShowroom(); return; }
            if (v == View.Houses) { EnterHouses(); return; }
            var was = CurrentView;
            if (was == View.Showroom) ExitShowroom();
            if (was == View.Houses) ExitHouses();
            CurrentView = v;
            if (SidGame.I && SidGame.I.Mode == SidGame.GameMode.Play) SidGame.I.SetMode(SidGame.GameMode.Cutscene);
            if (SidCamera.I) SidCamera.I.enabled = false;
            if (SidPlayer.I) SidPlayer.I.frozen = true;
            Time.timeScale = Paused ? 0 : 1;
            if (was == View.Character && cam) { flyPos = cam.transform.position; var e = cam.transform.eulerAngles; flyYaw = e.y; flyPitch = e.x > 180 ? e.x - 360 : e.x; }
            if (cam) { cam.orthographic = v == View.Top; cam.fieldOfView = camFov; }
            Cursor.lockState = CursorLockMode.None; Cursor.visible = true;
            if (SidUI.Root) SidUI.Root.enabled = false;     // the game's HUD, toasts and windows stay out of the planning view
        }

        void EnterCharacter()
        {
            var pl = SidPlayer.I; if (!pl || !SidGame.I) return;
            if (CurrentView == View.Showroom || CurrentView == View.Houses) EnterPlanning(View.Fly);
            if (photoMode) SetPhotoMode(false);
            // drop the character where the camera looks unless it is already near there
            Vector3 focus = pl.transform.position;
            if (cam && Physics.Raycast(cam.transform.position, CurrentView == View.Top ? Vector3.down : cam.transform.forward, out var hit, 600, ~((1 << 2) | (1 << 4)), QueryTriggerInteraction.Ignore)) focus = hit.point;
            if (!PlayerSpawned || new Vector2(focus.x - pl.transform.position.x, focus.z - pl.transform.position.z).magnitude > 60) SpawnPlayer();
            CurrentView = View.Character;
            if (cam) { cam.orthographic = false; cam.fieldOfView = camFov; }
            Time.timeScale = 1;     // the character needs time to move; the planning pause comes back with F2
            pl.frozen = false;
            if (SidCamera.I) { SidCamera.I.enabled = true; SidCamera.I.target = pl.transform; SidCamera.I.mode = SidCamera.CamMode.Follow; SidCamera.I.yaw = flyYaw; SidCamera.I.Snap(); }
            if (SidUI.Root) SidUI.Root.enabled = true;
            SidGame.I.SetMode(SidGame.GameMode.Play);
            Status("Playing as the character. F2 returns to planning.", 4);
        }

        public void ResetCamera()
        {
            flyPos = TownCentre + new Vector3(0, 110, -170); flyYaw = 0; flyPitch = 34;
            topCenter = TownCentre; topSize = 150;
        }

        public void FrameSelection()
        {
            var b = SelectionBounds(out bool any); if (!any) return;
            float r = Mathf.Max(4, b.extents.magnitude);
            if (CurrentView == View.Top) { topCenter = new Vector3(b.center.x, 0, b.center.z); topSize = r * 1.4f; return; }
            var rot = Quaternion.Euler(Mathf.Clamp(flyPitch, 20, 60), flyYaw, 0);
            flyPitch = Mathf.Clamp(flyPitch, 20, 60);
            flyPos = b.center - rot * Vector3.forward * (r / Mathf.Tan(camFov * 0.5f * Mathf.Deg2Rad) * 1.15f);
        }

        Bounds SelectionBounds(out bool any)
        {
            any = false; var b = new Bounds();
            foreach (var id in Selection)
            {
                var it = Catalog.Get(id); if (it == null) continue;
                var s = Proposal.StateOf(it); var rot = PlannedRot(it, s);
                var c = s.pos + rot * it.local.center;
                var wb = new Bounds(c, new Vector3(it.local.size.magnitude, it.local.size.y, it.local.size.magnitude));
                if (!any) { b = wb; any = true; } else b.Encapsulate(wb);
            }
            var a = SelectedArea != null ? Proposal.Area(SelectedArea) : null;
            if (a != null) { var ab = new Bounds(new Vector3(a.cx, 0, a.cz), new Vector3(Mathf.Max(a.width, a.depth), 4, Mathf.Max(a.width, a.depth))); if (!any) { b = ab; any = true; } else b.Encapsulate(ab); }
            return b;
        }

        static Quaternion PlannedRot(PlanItem it, PlanState s) => Quaternion.Euler(0, Mathf.DeltaAngle(it.origYaw, s.yaw), 0) * it.origRot;

        // ================================================================== frame
        void Update()
        {
            if (!Ready) return;
            UpdateStats();
            bool typingNow = GUIUtility.keyboardControl != 0;
            if (Input.GetKeyDown(KeyCode.F9)) ShowStats = !ShowStats;
            if (Input.GetKeyDown(KeyCode.F2)) { if (CurrentView == View.Character) EnterPlanning(View.Fly); else EnterCharacter(); }
            if (CurrentView == View.Character)
            {
                // a cutscene or window can end in Play; the planner only claims the camera outside character mode
                return;
            }
            if (!typingNow && Input.GetKeyDown(KeyCode.F4)) { if (CurrentView == View.Showroom) EnterPlanning(View.Fly); else EnterShowroom(); }
            if (!typingNow && Input.GetKeyDown(KeyCode.F6)) { if (CurrentView == View.Houses) EnterPlanning(View.Fly); else EnterHouses(); }
            if (!typingNow && Input.GetKeyDown(KeyCode.F5)) SetPhotoMode(!photoMode);
            if (SidGame.I && SidGame.I.Mode == SidGame.GameMode.Play) SidGame.I.SetMode(SidGame.GameMode.Cutscene);
            if (SidCamera.I && SidCamera.I.enabled) SidCamera.I.enabled = false;
            if (CurrentView == View.Showroom) { ShowroomUpdate(typingNow); return; }
            if (CurrentView == View.Houses) { HousesUpdate(typingNow); return; }
            if (photoMode)
            {
                if (!typingNow) PhotoHotkeys();
                MoveCamera(typingNow);
                if (cam) cam.fieldOfView = photoFov;
                if (hiddenLayers.Contains(TrafficLayer) && Time.frameCount % 30 == 0) ApplyLayer(TrafficLayer, true);
                return;
            }
            // the game may return to Play on its own (a build cutscene, a window): planning keeps the camera
            if (SidGame.I && SidGame.I.Mode == SidGame.GameMode.Play) SidGame.I.SetMode(SidGame.GameMode.Cutscene);
            if (SidCamera.I && SidCamera.I.enabled) SidCamera.I.enabled = false;
            bool typing = GUIUtility.keyboardControl != 0;
            if (!typing) Hotkeys();
            MoveCamera(typing);
            Mouse();
            if (hiddenLayers.Contains(TrafficLayer) && Time.frameCount % 30 == 0) ApplyLayer(TrafficLayer, true);
        }

        void LateUpdate()
        {
            if (!Ready || Catalog == null) return;
            if (lastRevision != Proposal.Revision) { RefreshPlanHides(); lastRevision = Proposal.Revision; }
            if (CurrentView == View.Showroom) { ShowroomCamera(); DrawStage(); return; }
            if (CurrentView == View.Houses) { HousesCamera(); return; }
            if (CurrentView != View.Character && cam) ApplyCamera();
            if (photoMode && cam) cam.fieldOfView = photoFov;
            DrawProxies();
        }

        void ApplyCamera()
        {
            if (CurrentView == View.Top)
            {
                cam.orthographic = true; cam.orthographicSize = topSize;
                cam.transform.SetPositionAndRotation(new Vector3(topCenter.x, 260, topCenter.z), Quaternion.Euler(90, 0, 0));
                cam.farClipPlane = Mathf.Max(cam.farClipPlane, 600);
            }
            else
            {
                cam.orthographic = false; cam.fieldOfView = photoMode ? photoFov : camFov;
                cam.transform.SetPositionAndRotation(flyPos, Quaternion.Euler(flyPitch, flyYaw, 0));
            }
        }

        void MoveCamera(bool typing)
        {
            float dt = Mathf.Min(Time.unscaledDeltaTime, 0.1f);
            bool overUI = MouseOverUI();
            bool fast = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
            bool slow = Input.GetKey(KeyCode.LeftAlt) && !Input.GetMouseButton(0);
            float wheel = overUI ? 0 : Input.GetAxis("Mouse ScrollWheel");
            Vector3 move = Vector3.zero;
            bool ctrl = Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl);
            if (!typing && !ctrl)
            {
                if (Input.GetKey(KeyCode.W)) move.z += 1; if (Input.GetKey(KeyCode.S)) move.z -= 1;
                if (Input.GetKey(KeyCode.D)) move.x += 1; if (Input.GetKey(KeyCode.A)) move.x -= 1;
                if (Input.GetKey(KeyCode.E)) move.y += 1; if (Input.GetKey(KeyCode.Q)) move.y -= 1;
            }
            float mul = fast ? 5f : slow ? 0.25f : 1f;
            if (CurrentView == View.Top)
            {
                float pan = topSize * 1.2f * mul * dt;
                topCenter += new Vector3(move.x, 0, move.z) * pan;
                if (Mathf.Abs(wheel) > 0.001f)
                {
                    // zoom towards the mouse
                    var before = MouseGround(0);
                    topSize = Mathf.Clamp(topSize * (wheel > 0 ? 0.85f : 1.18f), 6, 420);
                    ApplyCamera(); var after = MouseGround(0);
                    topCenter += before - after;
                }
                if (Input.GetMouseButton(1) || Input.GetMouseButton(2))
                {
                    float k = topSize * 2 / Screen.height;
                    topCenter -= new Vector3(Input.GetAxis("Mouse X"), 0, Input.GetAxis("Mouse Y")) * k * 20;
                }
                return;
            }
            if (Input.GetMouseButtonDown(1) && !overUI) lookHeld = true;
            if (!Input.GetMouseButton(1)) lookHeld = false;
            if (lookHeld)
            {
                Cursor.lockState = CursorLockMode.Locked; Cursor.visible = false;
                flyYaw += Input.GetAxis("Mouse X") * 2.4f; flyPitch = Mathf.Clamp(flyPitch - Input.GetAxis("Mouse Y") * 2.4f, -89, 89);
                if (Mathf.Abs(wheel) > 0.001f) flySpeed = Mathf.Clamp(flySpeed * (wheel > 0 ? 1.25f : 0.8f), 1, 200);
            }
            else
            {
                if (Cursor.lockState == CursorLockMode.Locked) { Cursor.lockState = CursorLockMode.None; Cursor.visible = true; }
                if (Mathf.Abs(wheel) > 0.001f) flyPos += Quaternion.Euler(flyPitch, flyYaw, 0) * Vector3.forward * wheel * Mathf.Max(8, flyPos.y) * 1.5f;
            }
            if (Input.GetMouseButton(2) && !overUI)
            {
                var r = Quaternion.Euler(flyPitch, flyYaw, 0);
                flyPos -= (r * Vector3.right * Input.GetAxis("Mouse X") + r * Vector3.up * Input.GetAxis("Mouse Y")) * Mathf.Max(1, flyPos.y * 0.06f);
            }
            var rot = Quaternion.Euler(0, flyYaw, 0);
            var fwd = Quaternion.Euler(flyPitch, flyYaw, 0) * Vector3.forward;
            flyPos += (fwd * move.z + rot * Vector3.right * move.x + Vector3.up * move.y) * flySpeed * mul * dt;
            flyPos.y = Mathf.Clamp(flyPos.y, -1.2f, 600);
        }
        bool lookHeld;

        // ================================================================== keys
        void Hotkeys()
        {
            bool ctrl = Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl);
            bool shift = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
            if (Input.GetKeyDown(KeyCode.F1)) help = !help;
            if (Input.GetKeyDown(KeyCode.F3) || (!ctrl && Input.GetKeyDown(KeyCode.T))) EnterPlanning(CurrentView == View.Top ? View.Fly : View.Top);
            if (ctrl)
            {
                if (Input.GetKeyDown(KeyCode.Z)) { if (shift) DoRedo(); else DoUndo(); }
                if (Input.GetKeyDown(KeyCode.Y)) DoRedo();
                if (Input.GetKeyDown(KeyCode.S)) SaveProposal();
                if (Input.GetKeyDown(KeyCode.E)) ExportProposal();
                if (Input.GetKeyDown(KeyCode.O)) loadMenu = !loadMenu;
                return;
            }
            if (Input.GetKeyDown(KeyCode.F)) FrameSelection();
            if (Input.GetKeyDown(KeyCode.Home) || Input.GetKeyDown(KeyCode.H)) ResetCamera();
            if (Input.GetKeyDown(KeyCode.G)) snap = !snap;
            if (Input.GetKeyDown(KeyCode.O)) { PreviewOriginal = !PreviewOriginal; Status(PreviewOriginal ? "Showing the ORIGINAL town (O to show the proposal again)." : "Showing the proposal.", 4); }
            if (Input.GetKeyDown(KeyCode.P)) SetPaused(!Paused);
            if (Input.GetKeyDown(KeyCode.L)) panelTab = panelTab == 0 && showPanel ? -1 : 0;
            if (Input.GetKeyDown(KeyCode.Alpha1)) CurrentTool = Tool.Select;
            if (Input.GetKeyDown(KeyCode.Alpha2)) CurrentTool = Tool.Area;
            if (Input.GetKeyDown(KeyCode.J) && !MouseOverUI()) PlaceCharacter(MouseWorld());
            if (Input.GetKeyDown(KeyCode.Delete) || Input.GetKeyDown(KeyCode.Backspace)) { if (SelectedArea != null && Selection.Count == 0) DeleteArea(SelectedArea); else ToggleRemove(); }
            if (Input.GetKeyDown(KeyCode.R) && shift) ResetSelection();
            float step = snap ? grid : 0.1f;
            Vector3 nudge = Vector3.zero;
            if (Input.GetKeyDown(KeyCode.UpArrow)) nudge.z += step; if (Input.GetKeyDown(KeyCode.DownArrow)) nudge.z -= step;
            if (Input.GetKeyDown(KeyCode.RightArrow)) nudge.x += step; if (Input.GetKeyDown(KeyCode.LeftArrow)) nudge.x -= step;
            if (nudge != Vector3.zero) { if (Selection.Count > 0) MoveSelectionBy(nudge, "nudge"); else if (SelectedArea != null) MoveArea(SelectedArea, nudge); }
            float turn = shift ? 1f : rotSnap;
            if (Input.GetKeyDown(KeyCode.LeftBracket)) RotateSelectionBy(-turn);
            if (Input.GetKeyDown(KeyCode.RightBracket)) RotateSelectionBy(turn);
        }

        // ================================================================== edits (used by the UI and the self test)
        public PlanItem Primary => Selection.Count > 0 ? Catalog.Get(Selection[Selection.Count - 1]) : null;

        public IEnumerable<string> GroupOf(PlanItem it)
        {
            var g = it != null ? Catalog.Group(it.groupId) : null;
            if (g == null) return new[] { it.id };
            return g.members.Where(m => m != g.anchorId).Concat(new[] { g.anchorId });   // the anchor last: it is the pivot
        }

        /// <summary>Select an object (with its logical structure unless single).</summary>
        public void Select(string id, bool additive, bool single = false)
        {
            var it = Catalog.Get(id); if (it == null) return;
            var ids = single || !groupSelect ? new[] { id } : GroupOf(it).ToArray();
            if (!additive) { Selection.Clear(); SelectedArea = null; }
            bool all = ids.All(Selection.Contains);
            if (additive && all) { foreach (var x in ids) Selection.Remove(x); }
            else foreach (var x in ids) { Selection.Remove(x); Selection.Add(x); }
            if (!single && !additive && it.groupId == null) { Selection.Remove(id); Selection.Add(id); }
            if (single) { Selection.Remove(id); Selection.Add(id); }
            RefreshFields();
        }
        public void ClearSelection() { Selection.Clear(); SelectedArea = null; RefreshFields(); }

        public void MoveSelectionBy(Vector3 d, string label = "move")
        {
            if (Selection.Count == 0) return;
            d.y = 0;
            Proposal.Begin(label);
            foreach (var it in SelectedItems()) { var s = Proposal.StateOf(it); s.pos += d; Proposal.Set(it, s); }
            Proposal.End(); RefreshFields();
        }

        public void RotateSelectionBy(float deg, string label = "rotate")
        {
            if (Selection.Count == 0) { var a = SelectedArea != null ? Proposal.Area(SelectedArea)?.Clone() : null; if (a != null) { a.yaw = SidPlannerMath.Yaw360(a.yaw + deg); Proposal.SetArea(a.id, a); RefreshFields(); } return; }
            var pivot = Proposal.StateOf(Primary).pos; var q = Quaternion.Euler(0, deg, 0);
            Proposal.Begin(label);
            foreach (var it in SelectedItems())
            {
                var s = Proposal.StateOf(it); var off = s.pos - pivot; off.y = 0;
                var p = pivot + q * off; s.pos = new Vector3(p.x, s.pos.y, p.z); s.yaw += deg; Proposal.Set(it, s);
            }
            Proposal.End(); RefreshFields();
        }

        /// <summary>Put the primary at (x, z, yaw); the rest of the selection follows rigidly.</summary>
        public void PlacePrimary(float x, float z, float yaw)
        {
            var pr = Primary; if (pr == null) return;
            var cur = Proposal.StateOf(pr); float d = Mathf.DeltaAngle(cur.yaw, yaw); var q = Quaternion.Euler(0, d, 0);
            var target = new Vector3(x, cur.pos.y, z);
            Proposal.Begin("set position");
            foreach (var it in SelectedItems())
            {
                var s = Proposal.StateOf(it); var off = s.pos - cur.pos; off.y = 0;
                var p = target + q * off; s.pos = new Vector3(p.x, s.pos.y, p.z); s.yaw += d; Proposal.Set(it, s);
            }
            Proposal.End(); RefreshFields();
        }

        public void ToggleRemove()
        {
            var items = SelectedItems().ToList(); if (items.Count == 0) return;
            bool restore = items.All(Proposal.Removed);
            Proposal.Begin(restore ? "restore" : "mark for removal");
            foreach (var it in items) { var s = Proposal.StateOf(it); s.removed = !restore; Proposal.Set(it, s); }
            Proposal.End();
            Status(restore ? "Restored " + items.Count + " object(s)." : "Marked " + items.Count + " object(s) for removal (exported as remove operations).", 3);
            RefreshFields();
        }

        public void ResetSelection()
        {
            var items = SelectedItems().ToList(); if (items.Count == 0) return;
            Proposal.Begin("reset to original"); foreach (var it in items) Proposal.Reset(it); Proposal.End();
            Status("Reset " + items.Count + " object(s) to the original layout.", 3); RefreshFields();
        }

        public IEnumerable<PlanItem> SelectedItems() { foreach (var id in Selection) { var it = Catalog.Get(id); if (it != null) yield return it; } }

        public void DoUndo() { if (Proposal.Undo()) Status("Undid: " + Proposal.RedoLabel, 2); RefreshFields(); }
        public void DoRedo() { if (Proposal.Redo()) Status("Redid: " + Proposal.UndoLabel, 2); RefreshFields(); }

        public void MoveArea(string id, Vector3 d) { var a = Proposal.Area(id)?.Clone(); if (a == null) return; a.cx += d.x; a.cz += d.z; Proposal.SetArea(id, a); RefreshFields(); }
        public void DeleteArea(string id) { Proposal.SetArea(id, null); if (SelectedArea == id) SelectedArea = null; Status("Reserved area deleted (undo with Ctrl+Z).", 3); }
        public string AddArea(Vector3 a, Vector3 b, string label = null)
        {
            var area = new PlanArea { id = Proposal.NewAreaId(), cx = (a.x + b.x) / 2, cz = (a.z + b.z) / 2, width = Mathf.Max(1, Mathf.Abs(a.x - b.x)), depth = Mathf.Max(1, Mathf.Abs(a.z - b.z)) };
            area.label = label ?? "Reserved area " + area.id.Substring(5);
            Proposal.SetArea(area.id, area);
            Selection.Clear(); SelectedArea = area.id; RefreshFields();
            return area.id;
        }
        public string AreaAroundSelection()
        {
            var b = SelectionBounds(out bool any); if (!any) return null;
            b.Expand(new Vector3(2, 0, 2));
            return AddArea(b.min, b.max);
        }

        public void SetPaused(bool on)
        {
            Paused = on;
            if (CurrentView != View.Character) Time.timeScale = on ? 0 : 1;
            Status(on ? "Simulation paused: people and cars stand still." : "Simulation running.", 2);
        }

        // ---------------------------------------------------------------- files
        public string LastSaved, LastExportJson, LastExportMd;
        public SidPlannerIO.LoadReport LastLoad;
        public void SaveProposal()
        {
            try { LastSaved = SidPlannerIO.Save(Proposal, TownState, out _); Status("Saved " + LastSaved, 6); Debug.Log("TOWN_PLANNER saved " + LastSaved); }
            catch (Exception e) { Status("Could not save: " + e.Message, 8); Debug.LogException(e); }
        }
        public void ExportProposal()
        {
            try
            {
                LastExportJson = SidPlannerIO.Export(Proposal, TownState, out LastExportMd, out var f);
                Status("Exported " + f.summary.text + " -> " + LastExportMd, 8);
                Debug.Log("TOWN_PLANNER exported " + LastExportJson + " and " + LastExportMd);
            }
            catch (Exception e) { Status("Could not export: " + e.Message, 8); Debug.LogException(e); }
        }
        public void LoadProposal(string path)
        {
            if (!System.IO.File.Exists(path))
            {
                var alt = System.IO.Path.Combine(SidPlannerIO.ProposalsDir, path);
                if (System.IO.File.Exists(alt)) path = alt; else if (System.IO.File.Exists(alt + ".townplan.json")) path = alt + ".townplan.json";
            }
            LastLoad = SidPlannerIO.Load(path, Proposal, TownState);
            ClearSelection(); lastRevision = -1;
            if (!LastLoad.ok) { Status("Could not load: " + LastLoad.error, 10); return; }
            showValidation = !LastLoad.baselineSame || Proposal.unresolved.Count > 0 || !LastLoad.townStateSame;
            nameField = Proposal.name; notesField = Proposal.notes;
            Status("Loaded " + System.IO.Path.GetFileName(path) + ": " + string.Join(" ", LastLoad.lines), 10);
            Debug.Log("TOWN_PLANNER loaded " + path + ": " + string.Join(" | ", LastLoad.lines));
        }

        string status = ""; float statusUntil;
        public void Status(string s, float seconds) { status = s; statusUntil = Time.unscaledTime + seconds; }

        // ================================================================== rendering the proposal
        // The originals are hidden (forceRenderingOff) and redrawn at their planned pose with their own meshes and
        // materials; static-batched renderers are redrawn from their slice of the combined mesh.
        const int BitLayer = 1, BitPlan = 2, BitPlayer = 4;
        readonly Dictionary<Renderer, int> hideMask = new Dictionary<Renderer, int>();
        readonly Dictionary<Renderer, bool> origForceOff = new Dictionary<Renderer, bool>();
        readonly Dictionary<Renderer, MeshFilter> meshCache = new Dictionary<Renderer, MeshFilter>();
        int lastRevision = -1;

        void SetHidden(Renderer r, int bit, bool on)
        {
            if (!r) return;
            hideMask.TryGetValue(r, out int m);
            int nm = on ? (m | bit) : (m & ~bit);
            if (nm == m) return;
            if (!origForceOff.ContainsKey(r)) origForceOff[r] = r.forceRenderingOff;
            hideMask[r] = nm;
            r.forceRenderingOff = nm != 0 || origForceOff[r];
        }
        void RestoreAllRenderers()
        {
            foreach (var kv in origForceOff) if (kv.Key) kv.Key.forceRenderingOff = kv.Value;
            hideMask.Clear(); origForceOff.Clear();
        }
        void RefreshPlanHides()
        {
            foreach (var it in Catalog.Items)
            {
                bool planned = !previewOriginal && Proposal.Changed(it);
                foreach (var r in it.renderers) SetHidden(r, BitPlan, planned);
            }
            RefreshOldBuildingHides();
        }

        void DrawProxies()
        {
            if (previewOriginal) return;
            DrawOldBuildings();
            foreach (var kv in Proposal.edits)
            {
                if (kv.Value.removed) continue;
                var it = Catalog.Get(kv.Key); if (it == null || !it.root || !it.root.gameObject.activeInHierarchy || LayerHidden(it)) continue;
                var s = kv.Value;
                var delta = Matrix4x4.TRS(s.pos, PlannedRot(it, s), Vector3.one) * Matrix4x4.TRS(it.origPos, it.origRot, Vector3.one).inverse;
                foreach (var r in it.renderers)
                {
                    if (!r || !r.enabled || !r.gameObject.activeInHierarchy) continue;
                    if (!meshCache.TryGetValue(r, out var mf)) meshCache[r] = mf = r.GetComponent<MeshFilter>();
                    var mesh = mf ? mf.sharedMesh : null; if (!mesh) continue;
                    var mats = r.sharedMaterials; int start = 0; Matrix4x4 baseM;
                    if (r.isPartOfStaticBatch)
                    {
                        var root = BatchRoot(r);       // scene static batching combines in world space (no root)
                        baseM = root ? root.localToWorldMatrix : Matrix4x4.identity;
                        start = r is MeshRenderer mr ? mr.subMeshStartIndex : 0;
                    }
                    else baseM = r.localToWorldMatrix;
                    var m = delta * baseM;
                    for (int i = 0; i < mats.Length; i++)
                    {
                        int sub = start + Mathf.Min(i, Mathf.Max(0, (r.isPartOfStaticBatch ? mats.Length : mesh.subMeshCount) - 1));
                        if (sub >= mesh.subMeshCount || !mats[i]) continue;
                        Graphics.DrawMesh(mesh, m, mats[i], r.gameObject.layer, null, sub, null, r.shadowCastingMode, r.receiveShadows);
                    }
                }
            }
        }

        static System.Reflection.PropertyInfo batchRootProp;
        static bool batchRootLooked;
        static Transform BatchRoot(Renderer r)
        {
            if (!batchRootLooked) { batchRootLooked = true; batchRootProp = typeof(Renderer).GetProperty("staticBatchRootTransform", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic); }
            try { return batchRootProp != null ? batchRootProp.GetValue(r) as Transform : null; } catch { return null; }
        }

        // ---------------------------------------------------------------- view-only layers (never exported)
        public const string TownsfolkLayer = "Townsfolk", ResidentsLayer = "Residents (named)", TrafficLayer = "Traffic", BackdropLayer = "Backdrop & mountains",
            BoundariesLayer = "Merged white boundaries", TuftsLayer = "Meadow tufts", PlayerLayer = "Character";
        public static readonly string[] ExtraLayers = { TownsfolkLayer, ResidentsLayer, TrafficLayer, BackdropLayer, BoundariesLayer, TuftsLayer };
        readonly HashSet<string> hiddenLayers = new HashSet<string>();
        public bool IsLayerHidden(string layer) => hiddenLayers.Contains(layer);
        public bool LayerHidden(PlanItem it) => hiddenLayers.Contains(it.category);
        public void SetLayer(string layer, bool hidden)
        {
            if (hidden) hiddenLayers.Add(layer); else hiddenLayers.Remove(layer);
            ApplyLayer(layer, hidden);
            if (hidden) Selection.RemoveAll(id => { var it = Catalog.Get(id); return it != null && it.category == layer; });
        }
        void ApplyLayer(string layer, bool hidden) { foreach (var r in LayerRenderers(layer)) SetHidden(r, BitLayer, hidden); }

        IEnumerable<Renderer> LayerRenderers(string layer)
        {
            if (SidPlannerCatalog.Categories.Contains(layer))
            {
                foreach (var it in Catalog.ItemsIn(layer)) foreach (var r in it.renderers) yield return r;
                if (layer == SidPlannerCatalog.Buildings) foreach (var r in Catalog.ChunkRenderers) yield return r;     // the old merged buildings
                yield break;
            }
            IEnumerable<Renderer> Under(string root, string path)
            {
                foreach (var go in UnityEngine.SceneManagement.SceneManager.GetActiveScene().GetRootGameObjects())
                {
                    if (go.name != root) continue;
                    var t = string.IsNullOrEmpty(path) ? go.transform : go.transform.Find(path);
                    if (t) foreach (var r in t.GetComponentsInChildren<Renderer>(true)) yield return r;
                }
            }
            switch (layer)
            {
                case TownsfolkLayer: foreach (var w in Walkers()) if (w) foreach (var r in w.GetComponentsInChildren<Renderer>(true)) yield return r; break;
                case ResidentsLayer:
                    foreach (var n in FindObjectsByType<SidNPC>(FindObjectsInactive.Include, FindObjectsSortMode.None)) foreach (var r in n.GetComponentsInChildren<Renderer>(true)) yield return r;
                    break;
                case TrafficLayer: if (SidTraffic.I) foreach (var c in SidTraffic.I.Cars) if (c) foreach (var r in c.GetComponentsInChildren<Renderer>(true)) yield return r; break;
                case BackdropLayer: foreach (var r in Under("Sidney (town)", "Cozy town/Beyond the edge")) yield return r; foreach (var r in Under("Sidney Game", "Mountains")) yield return r; break;
                case BoundariesLayer: foreach (var r in Under("Sidney (town)", "White residential boundaries")) yield return r; break;
                case TuftsLayer: foreach (var r in Under("Sidney Game", "Garden dressing/Meadow tufts")) yield return r; break;
            }
        }

        // ================================================================== picking
        public PlanItem Pick(Ray ray, out float dist)
        {
            PlanItem best = null; dist = float.MaxValue;
            foreach (var it in Catalog.Items)
            {
                if (!it.root || !it.root.gameObject.activeInHierarchy || LayerHidden(it)) continue;
                var s = Proposal.StateOf(it);
                if (SidPlannerMath.RayBox(ray, s.pos, PlannedRot(it, s), it.local, out float t) && t < dist)
                {
                    if (it.sourceKind == "old.building")
                    {
                        // old buildings' boxes overlap their neighbours: test the building's own triangles (in its original pose)
                        var back = PlanDelta(it, s).inverse;
                        float exact = Catalog.RayOld(it.id, new Ray(back.MultiplyPoint3x4(ray.origin), back.MultiplyVector(ray.direction)));
                        if (exact == -1) continue;
                        if (exact >= 0) { t = exact; if (t >= dist) continue; }
                    }
                    // prefer small things standing in front of / on big ones: compare against a shrunk distance for large boxes
                    float bias = it.category == SidPlannerCatalog.Buildings || it.category == SidPlannerCatalog.Homes ? 0.6f : 0;
                    if (t + bias < dist) { dist = t + bias; best = it; }
                }
            }
            return best;
        }

        public string PickArea(Vector3 ground)
        {
            foreach (var a in Enumerable.Reverse(Proposal.areas)) if (a.Contains(ground)) return a.id;
            return null;
        }

        Ray MouseRay() => cam.ScreenPointToRay(Input.mousePosition);
        Vector3 MouseGround(float y)
        {
            var ray = MouseRay();
            if (Mathf.Abs(ray.direction.y) < 1e-4f) return ray.origin;
            float t = (y - ray.origin.y) / ray.direction.y; if (t < 0) t = 0;
            return ray.origin + ray.direction * t;
        }
        Vector3 MouseWorld()
        {
            if (Physics.Raycast(MouseRay(), out var hit, 2000, ~((1 << 2) | (1 << 4)), QueryTriggerInteraction.Ignore)) return hit.point;
            return MouseGround(0.15f);
        }

        // ================================================================== mouse: select, drag, gizmo, areas
        enum Drag { None, Pending, Box, Move, AxisX, AxisZ, Rotate, AreaDraw, AreaMove }
        Drag dragging = Drag.None;
        Vector2 downMouse; Vector3 dragStartGround, dragPivot; float dragPlaneY;
        PlanItem downHit; string downArea;
        readonly Dictionary<string, PlanState> dragStart = new Dictionary<string, PlanState>();
        PlanArea areaStart;

        void Mouse()
        {
            if (!cam) return;
            bool overUI = MouseOverUI();
            bool shift = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
            bool ctrl = Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl);
            bool alt = Input.GetKey(KeyCode.LeftAlt) || Input.GetKey(KeyCode.RightAlt);
            hover = overUI || dragging != Drag.None || lookHeld ? null : Pick(MouseRay(), out _);
            if ((Input.GetMouseButtonDown(0) || Input.GetMouseButtonDown(1)) && !overUI) GUIUtility.keyboardControl = 0;
            if (Input.GetMouseButtonDown(0) && !overUI)
            {
                downMouse = Input.mousePosition;
                if (CurrentTool == Tool.Area) { dragging = Drag.AreaDraw; dragStartGround = MouseWorld(); return; }
                var h = HandleUnderMouse();
                if (h != Drag.None) { BeginDrag(h); return; }
                downHit = Pick(MouseRay(), out _);
                downArea = downHit == null ? PickArea(MouseWorld()) : null;
                dragging = Drag.Pending;
            }
            if (dragging == Drag.None) return;
            if (Input.GetMouseButton(0))
            {
                if (dragging == Drag.Pending && ((Vector2)Input.mousePosition - downMouse).magnitude > 5)
                {
                    if (downHit != null && Selection.Contains(downHit.id) && !shift) BeginDrag(Drag.Move);
                    else if (downHit != null && !shift && !ctrl) { Select(downHit.id, false, alt); BeginDrag(Drag.Move); }
                    else if (downArea != null && downArea == SelectedArea) BeginDrag(Drag.AreaMove);
                    else dragging = Drag.Box;
                }
                UpdateDrag(ctrl);
                return;
            }
            // released
            if (dragging == Drag.Pending)
            {
                if (downHit != null) Select(downHit.id, shift || ctrl, alt);
                else if (downArea != null) { if (!shift) Selection.Clear(); SelectedArea = downArea; RefreshFields(); }
                else if (!shift && !ctrl) ClearSelection();
            }
            else if (dragging == Drag.Box) BoxSelect(shift || ctrl, alt);
            else if (dragging == Drag.AreaDraw)
            {
                var end = MouseWorld();
                if ((end - dragStartGround).magnitude > 1) { AddArea(dragStartGround, end); CurrentTool = Tool.Select; Status("Reserved area added: name it and note its purpose in the inspector.", 5); }
            }
            else if (dragging == Drag.AreaMove || dragging == Drag.Move || dragging == Drag.AxisX || dragging == Drag.AxisZ || dragging == Drag.Rotate) Proposal.End();
            dragging = Drag.None; dragStart.Clear(); RefreshFields();
        }

        void BeginDrag(Drag d)
        {
            dragging = d;
            if (d == Drag.AreaMove || (SelectedArea != null && Selection.Count == 0 && (d == Drag.AxisX || d == Drag.AxisZ || d == Drag.Rotate || d == Drag.Move)))
            {
                var a = Proposal.Area(SelectedArea); if (a == null) { dragging = Drag.None; return; }
                areaStart = a.Clone(); dragPivot = new Vector3(a.cx, 0.15f, a.cz);
                if (d == Drag.Move) dragging = Drag.AreaMove;
            }
            else
            {
                if (Selection.Count == 0) { dragging = Drag.None; return; }
                dragStart.Clear(); foreach (var it in SelectedItems()) dragStart[it.id] = Proposal.StateOf(it);
                dragPivot = Proposal.StateOf(Primary).pos;
            }
            dragPlaneY = dragPivot.y;
            dragStartGround = MouseGround(dragPlaneY);
            Proposal.Begin(d == Drag.Rotate ? "rotate" : "move");
        }

        void CancelDrag()
        {
            if (dragging == Drag.Move || dragging == Drag.AxisX || dragging == Drag.AxisZ || dragging == Drag.Rotate)
            { foreach (var kv in dragStart) { var it = Catalog.Get(kv.Key); if (it != null) Proposal.Set(it, kv.Value); } Proposal.End(); }
            if (dragging == Drag.AreaMove && areaStart != null) { Proposal.SetArea(areaStart.id, areaStart); Proposal.End(); }
            dragging = Drag.None; dragStart.Clear();
        }

        void UpdateDrag(bool invertSnap)
        {
            bool useSnap = snap != invertSnap;
            var g = MouseGround(dragPlaneY);
            if (dragging == Drag.Move || dragging == Drag.AxisX || dragging == Drag.AxisZ || dragging == Drag.AreaMove)
            {
                var d = g - dragStartGround; d.y = 0;
                if (dragging == Drag.AxisX) d.z = 0; if (dragging == Drag.AxisZ) d.x = 0;
                if (useSnap)
                {
                    var target = dragPivot + d;
                    if (dragging != Drag.AxisZ) target.x = Mathf.Round(target.x / grid) * grid;
                    if (dragging != Drag.AxisX) target.z = Mathf.Round(target.z / grid) * grid;
                    d = target - dragPivot; d.y = 0;
                }
                if (dragging == Drag.AreaMove || (SelectedArea != null && Selection.Count == 0))
                {
                    var a = areaStart.Clone(); a.cx += d.x; a.cz += d.z; Proposal.SetArea(a.id, a);
                }
                else foreach (var kv in dragStart) { var it = Catalog.Get(kv.Key); if (it == null) continue; var s = kv.Value; s.pos += d; Proposal.Set(it, s); }
            }
            else if (dragging == Drag.Rotate)
            {
                var a0 = dragStartGround - dragPivot; var a1 = g - dragPivot;
                float deg = Vector3.SignedAngle(new Vector3(a0.x, 0, a0.z), new Vector3(a1.x, 0, a1.z), Vector3.up);
                if (useSnap) deg = Mathf.Round(deg / rotSnap) * rotSnap;
                if (SelectedArea != null && Selection.Count == 0) { var a = areaStart.Clone(); a.yaw = SidPlannerMath.Yaw360(a.yaw + deg); Proposal.SetArea(a.id, a); }
                else
                {
                    var q = Quaternion.Euler(0, deg, 0);
                    foreach (var kv in dragStart)
                    {
                        var it = Catalog.Get(kv.Key); if (it == null) continue; var s = kv.Value;
                        var off = s.pos - dragPivot; off.y = 0; var p = dragPivot + q * off;
                        s.pos = new Vector3(p.x, s.pos.y, p.z); s.yaw += deg; Proposal.Set(it, s);
                    }
                }
            }
        }

        void BoxSelect(bool additive, bool single)
        {
            var a = downMouse; var b = (Vector2)Input.mousePosition;
            var r = Rect.MinMaxRect(Mathf.Min(a.x, b.x), Mathf.Min(a.y, b.y), Mathf.Max(a.x, b.x), Mathf.Max(a.y, b.y));
            if (!additive) ClearSelection();
            int n = 0;
            foreach (var it in Catalog.Items)
            {
                if (!it.root || !it.root.gameObject.activeInHierarchy || LayerHidden(it)) continue;
                var p = cam.WorldToScreenPoint(Proposal.StateOf(it).pos);
                if (p.z <= 0 || !r.Contains(p)) continue;
                foreach (var id in single || !groupSelect ? new[] { it.id } : GroupOf(it)) if (!Selection.Contains(id)) { Selection.Add(id); n++; }
            }
            RefreshFields();
            if (n > 0) Status("Selected " + Selection.Count + " object(s).", 2);
        }

        // ---------------------------------------------------------------- gizmo (screen-space hit tests)
        PlanItem hover;
        Vector3 GizmoPivot(out bool any)
        {
            any = true;
            if (Selection.Count > 0 && Primary != null) return Proposal.StateOf(Primary).pos;
            var a = SelectedArea != null ? Proposal.Area(SelectedArea) : null;
            if (a != null) return new Vector3(a.cx, 0.15f, a.cz);
            any = false; return Vector3.zero;
        }
        float GizmoSize(Vector3 p) => CurrentView == View.Top ? topSize * 0.12f : Mathf.Max(1.2f, Vector3.Distance(cam.transform.position, p) * 0.12f);

        Drag HandleUnderMouse()
        {
            var p = GizmoPivot(out bool any); if (!any) return Drag.None;
            float L = GizmoSize(p); var m = (Vector2)Input.mousePosition;
            float DSeg(Vector3 a, Vector3 b)
            {
                var sa = cam.WorldToScreenPoint(a); var sb = cam.WorldToScreenPoint(b);
                if (sa.z <= 0 || sb.z <= 0) return 999;
                var A = (Vector2)sa; var B = (Vector2)sb; var ab = B - A; float t = Mathf.Clamp01(Vector2.Dot(m - A, ab) / Mathf.Max(1e-4f, ab.sqrMagnitude));
                return (A + ab * t - m).magnitude;
            }
            var lift = Vector3.up * 0.05f;
            if (DSeg(p + lift + Vector3.right * L * 0.25f, p + lift + Vector3.right * L) < 9) return Drag.AxisX;
            if (DSeg(p + lift + Vector3.forward * L * 0.25f, p + lift + Vector3.forward * L) < 9) return Drag.AxisZ;
            float ring = 999; Vector3 prev = p + lift + Vector3.right * L * 1.35f;
            for (int i = 1; i <= 48; i++) { var q = p + lift + Quaternion.Euler(0, i * 7.5f, 0) * Vector3.right * L * 1.35f; ring = Mathf.Min(ring, DSeg(prev, q)); prev = q; }
            if (ring < 8) return Drag.Rotate;
            var sp = cam.WorldToScreenPoint(p + lift);
            if (sp.z > 0 && ((Vector2)sp - m).magnitude < 12) return Drag.Move;
            return Drag.None;
        }

        // ================================================================== GL overlay
        static Material lineMat;
        public static string LineShader { get; private set; } = "";
        static void EnsureLineMat()
        {
            if (lineMat) return;
            // our own overlay shader (Resources, so it is always in the build), then the built-in ones
            var sh = Resources.Load<Shader>("Fx/SidPlannerLines");
            if (!sh || !sh.isSupported) sh = Shader.Find("Hidden/Internal-Colored");
            if (!sh) sh = Shader.Find("Sprites/Default"); if (!sh) return;
            LineShader = sh.name;
            lineMat = new Material(sh) { hideFlags = HideFlags.HideAndDontSave };
            lineMat.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha); lineMat.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
            lineMat.SetInt("_Cull", (int)CullMode.Off); lineMat.SetInt("_ZWrite", 0); lineMat.SetInt("_ZTest", (int)CompareFunction.Always);
        }
        static readonly Color Sel = new Color(1f, 0.85f, 0.2f, 1), GroupCol = new Color(1f, 0.6f, 0.2f, 0.9f), Hover = new Color(1, 1, 1, 0.7f),
            RemovedCol = new Color(1f, 0.25f, 0.2f, 0.95f), OrigCol = new Color(0.75f, 0.8f, 0.9f, 0.55f), AreaCol = new Color(0.2f, 0.85f, 1f, 0.95f);

        void OnRenderObject()
        {
            if (!Ready || Camera.current != cam || CurrentView == View.Character && !showInCharacter || photoMode || photoCapturing) return;
            EnsureLineMat(); if (!lineMat) return;
            lineMat.SetPass(0);
            GL.PushMatrix(); GL.MultMatrix(Matrix4x4.identity);
            GL.Begin(GL.LINES);
            if (CurrentView == View.Showroom) { ShowroomLines(); GL.End(); GL.PopMatrix(); return; }
            if (CurrentView == View.Houses) { if (!HouseInterior) ShowroomLines(); GL.End(); GL.PopMatrix(); return; }
            // changes: removed footprints with a cross, the original footprint of moved objects
            foreach (var kv in previewOriginal ? new Dictionary<string, PlanState>() : Proposal.edits)
            {
                var it = Catalog.Get(kv.Key); if (it == null || LayerHidden(it) || !it.root || !it.root.gameObject.activeInHierarchy) continue;
                if (kv.Value.removed) { Footprint(it.origPos, it.origRot, it.local, RemovedCol, true); continue; }
                if (showOriginals) Footprint(it.origPos, it.origRot, it.local, OrigCol, false);
            }
            foreach (var a in Proposal.areas) AreaLines(a, a.id == SelectedArea ? Color.white : AreaCol);
            OldBuildingGhosts();
            if (hover != null && !Selection.Contains(hover.id)) Box(hover, Hover);
            var primary = Primary;
            foreach (var it in SelectedItems()) Box(it, it == primary ? Sel : GroupCol);
            if (dragging == Drag.AreaDraw)
            {
                var a = dragStartGround; var b = MouseWorld();
                AreaLines(new PlanArea { cx = (a.x + b.x) / 2, cz = (a.z + b.z) / 2, width = Mathf.Abs(a.x - b.x), depth = Mathf.Abs(a.z - b.z) }, Color.white);
            }
            if (CurrentView != View.Character) Gizmo();
            GL.End();
            GL.PopMatrix();
        }
        bool showInCharacter = true;

        void L(Vector3 a, Vector3 b, Color c) { GL.Color(c); GL.Vertex(a); GL.Vertex(b); }
        void Box(PlanItem it, Color c)
        {
            var s = Proposal.StateOf(it); var rot = PlannedRot(it, s); var b = it.local;
            var v = new Vector3[8];
            for (int i = 0; i < 8; i++) v[i] = s.pos + rot * new Vector3((i & 1) == 0 ? b.min.x : b.max.x, (i & 2) == 0 ? b.min.y : b.max.y, (i & 4) == 0 ? b.min.z : b.max.z);
            int[] e = { 0, 1, 1, 3, 3, 2, 2, 0, 4, 5, 5, 7, 7, 6, 6, 4, 0, 4, 1, 5, 2, 6, 3, 7 };
            for (int i = 0; i < e.Length; i += 2) L(v[e[i]], v[e[i + 1]], c);
            if (s.removed) { L(v[0], v[7], RemovedCol); L(v[1], v[6], RemovedCol); }
        }
        void Footprint(Vector3 pos, Quaternion rot, Bounds b, Color c, bool cross)
        {
            float y = b.min.y + 0.08f;
            var p0 = pos + rot * new Vector3(b.min.x, y, b.min.z); var p1 = pos + rot * new Vector3(b.max.x, y, b.min.z);
            var p2 = pos + rot * new Vector3(b.max.x, y, b.max.z); var p3 = pos + rot * new Vector3(b.min.x, y, b.max.z);
            L(p0, p1, c); L(p1, p2, c); L(p2, p3, c); L(p3, p0, c);
            if (cross) { L(p0, p2, c); L(p1, p3, c); }
        }
        void AreaLines(PlanArea a, Color c)
        {
            var q = Quaternion.Euler(0, a.yaw, 0); float y = 0.35f; var ctr = new Vector3(a.cx, 0, a.cz);
            Vector3 P(float x, float z) { var p = ctr + q * new Vector3(x, 0, z); p.y = GroundY(p) + y; return p; }
            float hx = a.width / 2, hz = a.depth / 2;
            var c0 = P(-hx, -hz); var c1 = P(hx, -hz); var c2 = P(hx, hz); var c3 = P(-hx, hz);
            L(c0, c1, c); L(c1, c2, c); L(c2, c3, c); L(c3, c0, c);
            // hatching so a reserved area reads as reserved from any height
            var h = new Color(c.r, c.g, c.b, 0.35f);
            for (float t = -hx - hz; t < hx + hz; t += Mathf.Max(2, (a.width + a.depth) / 20))
            {
                float x0 = Mathf.Max(-hx, t - hz), x1 = Mathf.Min(hx, t + hz);
                if (x1 > x0) L(P(x0, x0 - t), P(x1, x1 - t), h);
            }
        }
        float GroundY(Vector3 p) => Physics.Raycast(new Vector3(p.x, 60, p.z), Vector3.down, out var hit, 120, ~((1 << 2) | (1 << 4)), QueryTriggerInteraction.Ignore) ? hit.point.y : 0.15f;

        void Gizmo()
        {
            var p = GizmoPivot(out bool any); if (!any) return;
            float Lg = GizmoSize(p); p += Vector3.up * 0.05f;
            var h = dragging == Drag.None ? HandleUnderMouse() : dragging;
            Color X = h == Drag.AxisX ? Color.white : new Color(1, 0.3f, 0.3f), Z = h == Drag.AxisZ ? Color.white : new Color(0.35f, 0.55f, 1), R = h == Drag.Rotate ? Color.white : new Color(0.4f, 1, 0.5f), M = h == Drag.Move ? Color.white : Sel;
            L(p + Vector3.right * Lg * 0.25f, p + Vector3.right * Lg, X); L(p + Vector3.right * Lg, p + Vector3.right * Lg * 0.85f + Vector3.forward * Lg * 0.08f, X); L(p + Vector3.right * Lg, p + Vector3.right * Lg * 0.85f - Vector3.forward * Lg * 0.08f, X);
            L(p + Vector3.forward * Lg * 0.25f, p + Vector3.forward * Lg, Z); L(p + Vector3.forward * Lg, p + Vector3.forward * Lg * 0.85f + Vector3.right * Lg * 0.08f, Z); L(p + Vector3.forward * Lg, p + Vector3.forward * Lg * 0.85f - Vector3.right * Lg * 0.08f, Z);
            Vector3 prev = p + Vector3.right * Lg * 1.35f;
            for (int i = 1; i <= 48; i++) { var q = p + Quaternion.Euler(0, i * 7.5f, 0) * Vector3.right * Lg * 1.35f; L(prev, q, R); prev = q; }
            float s = Lg * 0.12f;
            L(p + new Vector3(-s, 0, -s), p + new Vector3(s, 0, -s), M); L(p + new Vector3(s, 0, -s), p + new Vector3(s, 0, s), M); L(p + new Vector3(s, 0, s), p + new Vector3(-s, 0, s), M); L(p + new Vector3(-s, 0, s), p + new Vector3(-s, 0, -s), M);
            // the item's facing (+z of its yaw)
            if (Primary != null && Selection.Count > 0) { var st = Proposal.StateOf(Primary); L(p, p + Quaternion.Euler(0, st.yaw, 0) * Vector3.forward * Lg * 0.6f, M); }
        }
    }
}
