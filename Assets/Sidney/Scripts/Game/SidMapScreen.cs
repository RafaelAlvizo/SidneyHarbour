using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UIElements;

namespace SidneyHarbor.Game
{
    /// <summary>The Map screen (M in town), built with UI Toolkit from Resources/UI/Map/SidMap.uxml and SidMap.uss: the approved "Map v3"
    /// design (see Docs/MAP_SCREEN.md).  The illustrated town map sits in a frame in the middle of the screen, with the places you can
    /// travel to listed either side of it and pinned on the map.  The map pans (drag, with a little inertia) and zooms (wheel about the
    /// pointer, the + and - buttons); Locate Me brings your marker back to the middle.  Hovering a place in the list highlights its pin and
    /// pans to it, and the other way round.  Clicking a place asks "You are about to be teleported to ..." and Confirm takes you to its
    /// doorstep, the way walking out of a door does (SidGame.EnterSharedHouse).
    /// <para>What it shows is the real town: the picture covers the same world rectangle as the other maps (SidMapMarkers.World), every pin is
    /// at its place's street door (SidStore), the red marker is where you are (SidMapMarkers.LocalMapPoint, the same rule as the HUD minimap
    /// and the phone map) and every other player in the session has a named marker (SidPlayerIdentity).  The place you are standing at says
    /// "You're here" instead of offering a trip.</para>
    /// It is a window on SidWindows' stack: Esc closes the pop-up first, then the map; M closes the map too.  The phone's own Map tab
    /// (directions, routes, the legend) is unchanged.</summary>
    public sealed class SidMapScreen : MonoBehaviour
    {
        // ------------------------------------------------------------ town destinations (order: left column, then right)
        public sealed class Place
        {
            public string id, label, phrase, icon, store;
            public bool left;
            internal Vector3? landmark;
            internal float yaw;
            // what the town says about it right now
            public bool available; public Vector3 world, pinWorld; public Vector2 map;      // world: its street door; pinWorld / map: where its pin is drawn
            internal bool pinKnown; internal Vector3 pinFor;
            internal Button item; internal Label goText; internal VisualElement pin; internal Vector2 screen;
        }
        static Place P(string id, string label, string phrase, string icon, string store, bool left) =>
            new Place { id = id, label = label, phrase = phrase, icon = icon, store = store, left = left };
        static List<Place> NewPlaces()
        {
            var list = new List<Place>
            {
            P("home", "My Home", "My Home", "home", null, true),
            P("arcade", "Arcade", "the Arcade", "gamepad", "arcade", true),
            P("bank", "Bank", "the Bank", "banknote", "bank", true),
            P("dept", "Dept. Store", "the Department Store", "store", "dept", true),
            P("book", SidStore.Bookstore, SidStore.Bookstore, "book-open", "books", true),
            P("library", SidLibrary.VenueName, SidLibrary.VenueName, "library", "library", false),
            P("coffee", "Coffee House", "the Coffee House", "coffee", "cafe", false),
            P("stitchery", "The Stitchery", "The Stitchery", "scissors", "stitchery", false),
            P("market", "Fresh Market", "the Fresh Market", "apple", "market", false),
            P("realty", "Homes Realty", "Homes Realty", "key", "realestate", false),
            };
            // Each registered public entrance is also a map destination. Preserve the
            // illustrated shortcuts and their stable ids for saved routes and audits.
            foreach (var s in SidStore.All.Where(s => s && s.outside && s.kind != SidStore.Kind.Home &&
                !string.IsNullOrEmpty(s.id) && !string.IsNullOrWhiteSpace(s.label)).OrderBy(s => s.label, StringComparer.Ordinal))
            {
                if (list.Exists(p => p.store == s.id || p.id == s.id)) continue;
                string icon = s.kind == SidStore.Kind.Apartment || s.kind == SidStore.Kind.Residence ? "home" :
                    s.id == "restaurant" ? "coffee" : s.id == "flowers" || s.id == SidTheater.StoreId ? "sparkle" : "store";
                list.Add(P(s.id,s.label,s.label,icon,s.id,list.Count % 2 == 0));
            }
            var town = SidWorld.I;
            if (town && town.layout != null)
            {
                var outdoors = SidMapMarkers.Landmarks(town).Concat(town.Pois("fishing"))
                    .Concat(town.Pois("npc_spot").Where(p => p.S("id") == "park_lawn"));
                foreach (var poi in outdoors)
                {
                    var id = poi.S("id");
                    var label = poi.S("label");
                    if (string.IsNullOrEmpty(label) || list.Exists(p => p.id == id || p.store == id || p.label == label)) continue;
                    var place = P(id,label,label,id == "wharfcafe" ? "coffee" : "sparkle",null,list.Count % 2 == 0);
                    place.landmark = poi.V3("pos");
                    place.yaw = poi.F("yaw");
                    list.Add(place);
                }
            }
            return list;
        }

        public enum Phase { Hud, Opening, Open, Closing }

        public static SidMapScreen Current { get; private set; }
        public static bool IsOpen => Current;

        // ---- the audits stand in for the town (no store, player or session is needed, and nobody is moved)
        internal static Func<string, Vector3?> PlaceOverride;                    // place id -> its door in the world (null: not in town)
        internal static Func<Vector3?> PlayerOverride;
        internal static Func<List<(string name, Vector3 at, bool interior)>> PeersOverride;
        internal static Func<string> BlockedOverride;
        internal static Action<string> TravelOverride;                          // called with the place id instead of travelling

        // ---- the design's numbers (src/engine.ts, src/data.ts)
        public const float MapWidth = 2682f, MapHeight = 1980f;                 // the map canvas, in map units
        const float ImageHeight = 2346f, ImageShiftY = 6.8f;                    // the picture's own height; its streets sit this much lower than the game map's
        public const float FullWidth = 1080f, FullHeight = 870f, Pad = 12f;
        public const float DesignHeight = 1080f, MinWidth = 1760f;              // the lists need 340 px either side of the frame
        const float HudZoom = 0.4f, DefaultZoom = 0.75f, MaxZoom = 1.6f, ZoomStep = 1.3f;
        const float OpenFrame = 0.72f, OpenBackdrop = 1.0f, OpenBackdropDelay = 0.07f, CloseBackdrop = 0.42f, CloseFrame = 0.64f;
        const float PinSize = 76f, PinGap = 4f, HereRadius = 12f;               // (metres: you are "at" a place this close to its door)
        const float PinInset = 9f;                                               // (metres: the pin sits on the building, this far in from its street door)

        static PanelSettings panelSettings;
        UIDocument doc;
        Action closeAction;
        bool bound;
        VisualElement root, backdrop, frame, frameDepth, frameFace, viewport, world, pinLayer, peerLayer, playerMarker, scrim, modal, note;
        Label modalTitle, modalNote, noteText;
        VisualElement modalThumb;
        Button zoomIn, zoomOut, locate, closeBtn, cancelBtn, confirmBtn;
        List<Place> places;
        readonly List<VisualElement> chrome = new List<VisualElement>();
        readonly List<int> chromeOrder = new List<int>();
        readonly Dictionary<string, VisualElement> peers = new Dictionary<string, VisualElement>();
        readonly List<string> seen = new List<string>();
        Func<bool> escape;

        // ---- engine state
        Phase phase = Phase.Hud;
        float t, b;                                                              // frame: 0 = HUD minimap, 1 = open map; backdrop: 0 = above the screen, 1 = covering it
        Vector2 stage = new Vector2(1920, 1080);
        Rect hudRect, fullRect;
        float hudRadius = 40f;
        bool interactive, hasPlayer;
        Vector2 player = new Vector2(MapWidth / 2, MapHeight / 2), cam = new Vector2(MapWidth / 2, MapHeight / 2);
        float camZ = DefaultZoom, zoomTarget = DefaultZoom, minZoom = 0.5f;
        Vector2? panTarget; Vector2 velocity;
        bool anchored; Vector2 anchorScreen, anchorMap;
        bool dragging, dragMoved; int dragPointer; Vector2 dragLast; float dragLastTime;
        Vector2 viewCentre; float viewZoom = 1f, pinScale = 1f;
        string hoverId, currentId, modalId = "dept", arriveAt;
        bool modalOpen, hoverFromList, quietFocus;
        int openedFrame = -1;
        float nextResolve, noteUntil;
        // tweens
        float tFrom, tTo, tStart, tDur; bool tRun; Func<float, float> tEase; Action tDone;
        float bFrom, bTo, bStart, bDur; bool bRun; Func<float, float> bEase; Action bDone;

        // ------------------------------------------------------------ opening it from the game
        /// <summary>M in town: the map opens over the game, as a window (the HUD steps aside, Esc and M close it).</summary>
        public static void Open()
        {
            var game = SidGame.I;
            if (Current || !game || !game.Started || game.Mode != SidGame.GameMode.Play) return;
            if (SidTutorial.Active) return;
            var screen = Create(SidUI.RootRT, SidWindows.CloseTop);
            screen.CaptureHudRect();
            SidWindows.Push(screen.gameObject, null);
            SidAudio.Play("ui_open", 0.5f, true);
        }

        /// <summary>Build the screen under <paramref name="parent"/>.  <paramref name="close"/> runs once the closing motion has finished.</summary>
        public static SidMapScreen Create(Transform parent, Action close)
        {
            var go = new GameObject("Modal Map");
            go.SetActive(false);
            go.transform.SetParent(parent, false);
            var asset = Resources.Load<VisualTreeAsset>("UI/Map/SidMap");
            if (!asset) Debug.LogError("map: Resources/UI/Map/SidMap.uxml is missing");
            var doc = go.AddComponent<UIDocument>();
            doc.panelSettings = Settings();
            doc.visualTreeAsset = asset;
            var screen = go.AddComponent<SidMapScreen>();
            screen.doc = doc; screen.closeAction = close; screen.openedFrame = Time.frameCount;
            go.SetActive(true);
            return screen;
        }

        /// <summary>The panel is the window in design pixels: 1080 tall, or (on windows narrower than 1760 : 1080) 1760 wide, so the lists always
        /// have their gutters and nothing is scaled with a transform.  Above the uGUI canvas (10) and Settings (20), below the tutorial card (40).</summary>
        internal static PanelSettings Settings()
        {
            if (panelSettings) return panelSettings;
            panelSettings = ScriptableObject.CreateInstance<PanelSettings>();
            panelSettings.name = "Map panel settings";
            panelSettings.hideFlags = HideFlags.HideAndDontSave;
            panelSettings.scaleMode = PanelScaleMode.ScaleWithScreenSize;
            panelSettings.referenceResolution = new Vector2Int((int)MinWidth, (int)DesignHeight);
            panelSettings.screenMatchMode = PanelScreenMatchMode.MatchWidthOrHeight;
            panelSettings.match = 1f;
            panelSettings.sortingOrder = 21;
            panelSettings.themeStyleSheet = Resources.Load<ThemeStyleSheet>("UI/Map/SidMapTheme");
            FitMatch(panelSettings);
            return panelSettings;
        }
        internal static PanelSettings PanelSettingsForAudit => Settings();

        /// <summary>Scale by the window's height, or by its width when it is too narrow for the frame and both lists.</summary>
        internal static void FitMatch(PanelSettings s)
        {
            if (!s) return;
            float w = s.targetTexture ? s.targetTexture.width : Screen.width, h = s.targetTexture ? s.targetTexture.height : Screen.height;
            if (w <= 0 || h <= 0) return;
            float m = w / MinWidth < h / DesignHeight ? 0f : 1f;
            if (!Mathf.Approximately(s.match, m)) s.match = m;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            panelSettings = null; Current = null;
            PlaceOverride = null; PlayerOverride = null; PeersOverride = null; BlockedOverride = null; TravelOverride = null;
        }

        // ------------------------------------------------------------ binding
        void OnEnable()
        {
            Current = this; bound = false;
            escape = () =>
            {
                if (SidWindows.IsTracked(gameObject) && !SidWindows.IsTop(gameObject)) return false;
                if (modalOpen) { CancelTravel(); return true; }
                RequestClose(); return true;
            };                                                                   // Esc cancels the pop-up first, then closes the map
            SidGame.EscapeHandlers.Add(escape);
            TryBind();
        }
        void OnDisable()
        {
            if (Current == this) Current = null;
            if (escape != null) SidGame.EscapeHandlers.Remove(escape);
            bound = false;
        }

        void Update()
        {
            FitMatch(panelSettings);
            if (!bound) TryBind();
            if (!bound) return;
            if (Input.GetKeyDown(KeyCode.M) && !SidSlideTour.Locked && !modalOpen && Time.frameCount != openedFrame && (!SidWindows.IsTracked(gameObject) || SidWindows.IsTop(gameObject)))
            {
                if (phase == Phase.Closing) BeginOpen(); else RequestClose();
            }
            Tick(Mathf.Min(0.05f, Time.unscaledDeltaTime));
        }

        void TryBind()
        {
            var top = doc ? doc.rootVisualElement : null;
            root = top?.Q("mp-root");
            if (root == null) return;
            bound = true;

            backdrop = root.Q("mp-backdrop"); frame = root.Q("mp-frame"); frameDepth = root.Q("mp-frame-depth"); frameFace = root.Q("mp-frame-face");
            viewport = root.Q("mp-viewport"); world = root.Q("mp-world"); pinLayer = root.Q("mp-pins"); peerLayer = root.Q("mp-peers");
            playerMarker = root.Q("mp-player"); scrim = root.Q("mp-scrim"); modal = root.Q("mp-modal"); note = root.Q("mp-note");
            modalTitle = root.Q<Label>("mp-modal-title"); modalNote = root.Q<Label>("mp-modal-note"); noteText = root.Q<Label>("mp-note-text"); modalThumb = root.Q("mp-modal-thumb");
            zoomIn = root.Q<Button>("zoom-in"); zoomOut = root.Q<Button>("zoom-out"); locate = root.Q<Button>("locate-me");
            closeBtn = root.Q<Button>("close-button"); cancelBtn = root.Q<Button>("modal-cancel"); confirmBtn = root.Q<Button>("modal-confirm");
            root.EnableInClassList("no-motion", ReduceMotion);

            places = NewPlaces();
            BuildLists();
            BuildPins();
            AddChrome(root.Q("mp-title"), 0); AddChrome(root.Q("mp-controls"), 6); AddChrome(closeBtn, 7);

            zoomIn.clicked += () => { SidAudio.Click(); ZoomBy(ZoomStep); };
            zoomOut.clicked += () => { SidAudio.Click(); ZoomBy(1f / ZoomStep); };
            locate.clicked += () => { SidAudio.Click(); PanTo(player); };
            closeBtn.clicked += () => { SidAudio.Click(); RequestClose(); };
            cancelBtn.clicked += () => { SidAudio.Click(); CancelTravel(); };
            confirmBtn.clicked += () => { SidAudio.Click(); ConfirmTravel(); };
            root.Q("mp-catch").RegisterCallback<PointerDownEvent>(e => { CancelTravel(); e.StopPropagation(); });

            viewport.RegisterCallback<PointerDownEvent>(OnDown);
            viewport.RegisterCallback<PointerMoveEvent>(OnMove);
            viewport.RegisterCallback<PointerUpEvent>(OnUp);
            viewport.RegisterCallback<PointerCancelEvent>(e => EndDrag());
            viewport.RegisterCallback<PointerCaptureOutEvent>(e => { if (dragging) EndDrag(); });
            viewport.RegisterCallback<PointerLeaveEvent>(e => { if (!dragging && !hoverFromList) SetHover(null, false); });
            viewport.RegisterCallback<WheelEvent>(OnWheel);
            root.RegisterCallback<GeometryChangedEvent>(_ => Layout());

            Resolve(true);
            ApplyStates();
            Layout();
            SetFocusable(false);
            BeginOpen();
        }

        static bool ReduceMotion => SidSave.Settings != null && SidSave.Settings.reduceMotion;

        void AddChrome(VisualElement e, int order) { e.AddToClassList("mp-chrome"); chrome.Add(e); chromeOrder.Add(order); }

        // ------------------------------------------------------------ the lists and the pins
        void BuildLists()
        {
            var left = root.Q("mp-left"); var right = root.Q("mp-right");
            if (places.Count > 12)
            {
                root.AddToClassList("mp-expanded");
                VisualElement Column(VisualElement side)
                {
                    var scroll = new ScrollView(ScrollViewMode.Vertical) { horizontalScrollerVisibility = ScrollerVisibility.Hidden };
                    scroll.AddToClassList("mp-destinations");
                    scroll.contentContainer.style.alignItems = Align.Center;
                    side.Add(scroll);
                    return scroll;
                }
                left = Column(left);
                right = Column(right);
            }
            var leftPlaces = places.Where(p => p.left).ToList(); var rightPlaces = places.Where(p => !p.left).ToList();
            for (int i = 0; i < leftPlaces.Count; i++)
            {
                left.Add(MakeItem(leftPlaces[i], i == 0 ? 0 : i + 1, i == leftPlaces.Count - 1));
                if (i == 0)
                {
                    var rule = new VisualElement { name = "mp-rule", pickingMode = PickingMode.Ignore }; rule.AddToClassList("mp-rule");
                    left.Add(rule); AddChrome(rule, 1);
                }
            }
            for (int i = 0; i < rightPlaces.Count; i++) right.Add(MakeItem(rightPlaces[i], i + 1, i == rightPlaces.Count - 1));
        }

        Button MakeItem(Place p, int order, bool last)
        {
            var b = new Button { name = "loc-" + p.id, focusable = true };
            b.AddToClassList("mp-btn"); b.AddToClassList("mp-loc");
            if (last) b.AddToClassList("mp-loc--last");
            var depth = Ve("mp-loc__depth"); var surface = Ve("mp-loc__surface"); var slot = Ve("mp-loc__slot");
            var name = new Label(p.label) { name = "loc-" + p.id + "-name", pickingMode = PickingMode.Ignore };
            name.AddToClassList("mp-text"); name.AddToClassList("mp-heading"); name.AddToClassList("mp-loc__name");
            var go = Ve("mp-loc__go");
            p.goText = new Label("Teleport") { name = "loc-" + p.id + "-go", pickingMode = PickingMode.Ignore };
            p.goText.AddToClassList("mp-text"); p.goText.AddToClassList("mp-heading"); p.goText.AddToClassList("mp-loc__go-text");
            var arrow = Ve("mp-icon mp-icon--arrow-right mp-loc__go-icon");
            go.Add(p.goText); go.Add(arrow);
            slot.Add(name); slot.Add(go); surface.Add(slot); depth.Add(surface); b.Add(depth);
            var thumb = Ve("mp-loc__thumb"); thumb.name = "loc-" + p.id + "-thumb";
            var art = Art(p.id);
            if (art) thumb.style.backgroundImage = new StyleBackground(art);
            else
            {
                thumb.AddToClassList("mp-venue");
                thumb.Add(Ve("mp-icon mp-icon--" + p.icon + " mp-pin__icon"));
            }
            b.Add(thumb);

            b.RegisterCallback<PointerEnterEvent>(_ => { if (interactive && !modalOpen) SetHover(p.id, true); });
            b.RegisterCallback<PointerLeaveEvent>(_ => { if (hoverId == p.id && hoverFromList) SetHover(null, true); });
            b.RegisterCallback<FocusInEvent>(_ => { if (interactive && !modalOpen && !quietFocus) SetHover(p.id, true); });
            b.RegisterCallback<FocusOutEvent>(_ => { if (hoverId == p.id && hoverFromList) SetHover(null, true); });
            b.clicked += () => AskTravel(p);
            p.item = b;
            AddChrome(b, order);
            return b;
        }

        void BuildPins()
        {
            foreach (var p in places)
            {
                var pin = Ve("mp-pin"); pin.name = "pin-" + p.id;
                var disc = Ve("mp-pin__disc"); disc.name = "pin-" + p.id + "-disc";
                disc.Add(Ve("mp-icon mp-icon--" + p.icon + " mp-pin__icon"));
                var anchor = Ve("mp-pin__label-anchor");
                var label = new Label(p.label) { name = "pin-" + p.id + "-label", pickingMode = PickingMode.Ignore };
                label.AddToClassList("mp-text"); label.AddToClassList("mp-pin__label");
                anchor.Add(label); pin.Add(disc); pin.Add(anchor);
                pinLayer.Add(pin); p.pin = pin;
            }
        }

        static VisualElement Ve(string classes)
        {
            var e = new VisualElement { pickingMode = PickingMode.Ignore };
            foreach (var c in classes.Split(' ')) e.AddToClassList(c);
            return e;
        }
        static Texture2D Art(string placeId) => Resources.Load<Texture2D>("UI/Map/place-" + placeId);

        // ------------------------------------------------------------ what the town says (places, you, the other players)
        /// <summary>A point of the town on the map canvas.  The picture covers SidMapMarkers.World, like the HUD minimap's and the phone's.</summary>
        public static Vector2 ToMap(Vector3 worldPoint)
        {
            var uv = SidMapMarkers.UV(worldPoint);
            return new Vector2(uv.x * MapWidth, ((1f - uv.y) * ImageHeight + ImageShiftY) * (MapHeight / ImageHeight));
        }

        /// <summary>The door of a place in the world, or null when it is not in town (no such shop, no home yet).</summary>
        static Vector3? DoorOf(Place p)
        {
            if (PlaceOverride != null) return PlaceOverride(p.id);
            if (p.landmark.HasValue) return p.landmark;
            if (p.store == null) return SidMapMarkers.HomeDoor();
            var store = SidStore.Get(p.store);
            return store && store.isActiveAndEnabled ? store.DoorPosition : (Vector3?)null;
        }

        /// <summary>Where a place's pin goes: on its building, a few metres in from the street door (the design pins buildings, and the
        /// shops of Beacon Avenue face each other across the street, so pins at the doors themselves would crowd the roadway).</summary>
        static Vector3 PinOf(Place p, Vector3 door)
        {
            if (PlaceOverride != null || p.landmark.HasValue) return door;
            if (p.pinKnown && (p.pinFor - door).sqrMagnitude < 0.01f) return p.pinWorld;
            var step = p.store == null ? SidTownOverview.HomeDoorstep() : SidTownOverview.Doorstep(SidStore.Get(p.store));
            var pin = door;
            if (step != null)
            {
                var into = step.faces - door; into.y = 0;
                if (into.sqrMagnitude > 0.04f) pin = door + into.normalized * PinInset;
            }
            p.pinKnown = true; p.pinFor = door;
            return pin;
        }

        void Resolve(bool force = false)
        {
            if (!force && Time.unscaledTime < nextResolve) return;
            nextResolve = Time.unscaledTime + 1f;
            bool changed = false;
            foreach (var p in places)
            {
                var door = DoorOf(p);
                if (p.available != door.HasValue) { p.available = door.HasValue; changed = true; }
                if (door.HasValue) { p.world = door.Value; p.pinWorld = PinOf(p, door.Value); p.map = ToMap(p.pinWorld); }
            }
            if (changed && !force) ApplyStates();                                // a shop opened or closed, a home was chosen
        }

        void ReadTown()
        {
            Resolve();
            var me = PlayerOverride != null ? PlayerOverride() : SidMapMarkers.LocalMapPoint();
            hasPlayer = me.HasValue;
            if (me.HasValue) player = ToMap(me.Value);
            // the place you are standing at (or inside: a room's player is drawn at its street door)
            string here = null; float best = HereRadius * HereRadius;
            if (me.HasValue)
                foreach (var p in places)
                {
                    if (!p.available) continue;
                    var d = p.world - me.Value; float flat = d.x * d.x + d.z * d.z;
                    if (flat <= best) { best = flat; here = p.id; }
                }
            if (here != currentId) { currentId = here; ApplyStates(); }
            ReadPeers();
        }

        void ReadPeers()
        {
            seen.Clear();
            if (PeersOverride != null)
                foreach (var (name, at, interior) in PeersOverride()) Peer(name, name, at, interior);
            else
                foreach (var other in SidPlayerIdentity.Players)
                {
                    if (other == null || other.Local || !other.HasPosition || other.Hidden) continue;
                    Peer(other.GetHashCode().ToString(), other.Name, other.MapPosition, other.Interior);
                }
            if (peers.Count == seen.Count) return;
            foreach (var key in peers.Keys.Where(k => !seen.Contains(k)).ToList()) { peers[key].RemoveFromHierarchy(); peers.Remove(key); }
        }

        void Peer(string key, string name, Vector3 at, bool interior)
        {
            seen.Add(key);
            if (!peers.TryGetValue(key, out var e))
            {
                e = Ve("mp-peer"); e.name = "peer-" + peers.Count;
                var disc = Ve("mp-peer__disc"); disc.Add(Ve("mp-icon mp-icon--user mp-peer__icon"));
                var anchor = Ve("mp-peer__label-anchor");
                var label = new Label { pickingMode = PickingMode.Ignore }; label.AddToClassList("mp-text"); label.AddToClassList("mp-peer__label");
                anchor.Add(label); e.Add(disc); e.Add(anchor);
                peerLayer.Add(e); peers.Add(key, e);
            }
            string text = (string.IsNullOrEmpty(name) ? "Player" : name) + (interior ? " (indoors)" : "");
            var tag = e.Q<Label>();
            if (tag.text != text) tag.text = text;
            e.userData = ToMap(at);
        }

        /// <summary>Why a trip can't start right now (shown inside the pop-up), or null.</summary>
        static string Blocked()
        {
            if (BlockedOverride != null) return BlockedOverride();
            var pl = SidPlayer.I;
            if (!pl || !SidGame.I) return "You can travel once you're in town.";
            if (pl.InVehicle || pl.Aboard || pl.RidingIn || SidVehicle.Inside) return "Step out first, then travel.";
            if (SidTravel.Busy) return "Your taxi is on its way. Finish that ride first.";
            if (SidHomeGarden.InGarden) return "Leave the garden first, then travel.";
            return null;
        }

        // ------------------------------------------------------------ layout: the frame's two rectangles
        void Layout()
        {
            if (root == null) return;
            float w = root.layout.width, h = root.layout.height;
            if (float.IsNaN(w) || w < 1 || h < 1) return;
            stage = new Vector2(w, h);
            fullRect = new Rect((w - FullWidth) / 2f, (h - FullHeight) / 2f, FullWidth, FullHeight);
            if (hudRect.width < 1) { hudRect = new Rect(w - 40 - 260, 36, 260, 260); hudRadius = 40f; }
            minZoom = Mathf.Max((FullWidth - 2 * Pad) / MapWidth, (FullHeight - 2 * Pad) / MapHeight);       // the whole town fills the panel
            zoomTarget = Mathf.Clamp(zoomTarget, minZoom, MaxZoom); camZ = Mathf.Clamp(camZ, minZoom, MaxZoom);
            ClampCam(); ShowLimits(); Render();
        }

        /// <summary>The HUD minimap's place on the screen, in panel pixels: the frame grows out of it and shrinks back into it.</summary>
        void CaptureHudRect()
        {
            var rt = SidHUD.I ? SidHUD.I.MinimapRect : null;
            if (!rt || SidSave.Settings == null || !SidSave.Settings.showMinimap || Screen.width < 1 || Screen.height < 1) return;
            var corners = new Vector3[4]; rt.GetWorldCorners(corners);
            var canvas = rt.GetComponentInParent<Canvas>(); canvas = canvas ? canvas.rootCanvas : null;
            var uiCam = canvas && canvas.renderMode != RenderMode.ScreenSpaceOverlay ? canvas.worldCamera : null;
            Vector2 a = RectTransformUtility.WorldToScreenPoint(uiCam, corners[0]), c = RectTransformUtility.WorldToScreenPoint(uiCam, corners[2]);
            float k = panelSettings ? ScaleOf(panelSettings) : 1f;
            if (k <= 0) return;
            var r = Rect.MinMaxRect(a.x / k, (Screen.height - c.y) / k, c.x / k, (Screen.height - a.y) / k);
            if (r.width < 40 || r.height < 40) return;
            hudRect = r; hudRadius = Mathf.Min(r.width, r.height) / 2f;          // the minimap is round
        }
        static float ScaleOf(PanelSettings s) => s.match < 0.5f ? Screen.width / MinWidth : Screen.height / DesignHeight;

        // ------------------------------------------------------------ open / close
        void BeginOpen()
        {
            bool fresh = t <= 0f;
            phase = Phase.Opening; interactive = false; arriveAt = null;
            ReadTown();
            if (fresh)
            {
                cam = player; camZ = zoomTarget = Mathf.Clamp(DefaultZoom, minZoom, MaxZoom);
                ClampCam(); ShowLimits();
            }
            StopCamera();
            root.AddToClassList("is-open");
            for (int i = 0; i < chrome.Count; i++)
            {
                var delay = new TimeValue(ReduceMotion ? 0 : 460 + chromeOrder[i] * 60, TimeUnit.Millisecond);
                chrome[i].style.transitionDelay = new List<TimeValue> { delay, delay };
            }
            bool still = ReduceMotion;
            TweenB(1f, still ? 0 : OpenBackdrop, BounceOut, still ? 0 : OpenBackdropDelay, null);
            TweenT(1f, still ? 0 : OpenFrame * (1f - t), EaseTravel, () => { phase = Phase.Open; interactive = true; SetFocusable(true); });
            Render();
        }

        /// <summary>Close the map: the backdrop leaves upward first, then the frame shrinks back into the HUD; then <c>close</c> runs.</summary>
        public void RequestClose() => RequestClose(null);
        void RequestClose(string arrive)
        {
            if (!bound || phase == Phase.Closing || phase == Phase.Hud) return;
            if (modalOpen) HideModal();
            arriveAt = arrive;
            phase = Phase.Closing; interactive = false;
            SetHover(null, false); StopCamera(); SetFocusable(false);
            root.RemoveFromClassList("is-open");
            foreach (var e in chrome) e.style.transitionDelay = StyleKeyword.Null;
            bool still = ReduceMotion;
            tRun = false;
            TweenB(0f, still ? 0 : CloseBackdrop * b, x => x * x * x, 0, () =>
                TweenT(0f, still ? 0 : CloseFrame * t, EaseTravel, () =>
                {
                    phase = Phase.Hud;
                    string go = arriveAt; arriveAt = null;
                    closeAction?.Invoke();
                    if (go != null) Travel(go);
                }));
        }

        void SetFocusable(bool on)
        {
            foreach (var p in places) if (p.item != null) p.item.focusable = on;
            zoomIn.focusable = zoomOut.focusable = locate.focusable = closeBtn.focusable = on;
        }

        // ------------------------------------------------------------ fast travel
        void AskTravel(Place p)
        {
            if (!interactive || modalOpen || p == null) return;
            if (p.id == currentId) return;                                       // already here
            if (!p.available)
            {
                Note(p.id == "home" ? "You don't have a home in town yet." : p.label + " isn't open in town right now.");
                return;
            }
            SidAudio.Click();
            modalId = p.id;
            modalTitle.text = "You are about to be teleported to " + p.phrase;
            var art = Art(p.id);
            if (!art) art = Resources.Load<Texture2D>("UI/Map/icon-" + p.icon);
            modalThumb.style.backgroundImage = art ? new StyleBackground(art) : new StyleBackground(StyleKeyword.None);
            string why = Blocked();
            modalNote.text = why ?? (p.id == "market" ? "Coming soon" : "");
            modalNote.EnableInClassList("is-shown", modalNote.text.Length > 0);
            confirmBtn.SetEnabled(why == null);
            modalOpen = true;
            SetFocusable(false);
            modal.AddToClassList("is-shown");
            // (a frame later, so the pop-up drops in from its resting place instead of appearing in it)
            root.schedule.Execute(() => { if (modalOpen) { root.AddToClassList("is-modal"); (why == null ? confirmBtn : cancelBtn).Focus(); } });
            ApplyStates();
        }

        public void CancelTravel()
        {
            if (!modalOpen) return;
            HideModal();
            if (interactive) SetFocusable(true);
            var back = places.FirstOrDefault(p => p.id == modalId);
            quietFocus = true;                                                   // the keyboard goes back to the place; it is not highlighted again
            back?.item?.Focus();
            quietFocus = false;
        }

        void HideModal()
        {
            modalOpen = false;
            root.RemoveFromClassList("is-modal");
            root.schedule.Execute(() => { if (!modalOpen) modal.RemoveFromClassList("is-shown"); }).StartingIn(ReduceMotion ? 0 : 160);
            ApplyStates();
        }

        public void ConfirmTravel()
        {
            if (!modalOpen || Blocked() != null) return;
            string id = modalId;
            HideModal();
            root.focusController?.focusedElement?.Blur();
            RequestClose(id);
        }

        /// <summary>Why a trip can't start right now, or null (for the buttons outside the map that travel like it).</summary>
        internal static string TravelBlocked(bool fromGarden = false) => fromGarden && BlockedOverride == null && SidHomeGarden.InGarden ? null : Blocked();
        /// <summary>The map's own trip to a place, from a button elsewhere (decorating's "Go to store").  It leaves a garden too.</summary>
        internal static void TravelTo(string placeId) => Travel(placeId, true);

        /// <summary>To the doorstep of a place, facing its door: the same transition as walking out of a door (fade, the room you were in
        /// is left, online everyone sees you arrive), then the arrival note.</summary>
        internal static void Travel(string placeId, bool fromGarden = false)
        {
            var place = NewPlaces().FirstOrDefault(p => p.id == placeId);
            if (place == null) return;
            if (TravelOverride != null) { TravelOverride(placeId); return; }
            var game = SidGame.I; var pl = SidPlayer.I;
            if (!game || !pl || game.Mode != SidGame.GameMode.Play || TravelBlocked(fromGarden) != null) return;
            if (place.landmark.HasValue)
            {
                Vector3 point = place.landmark.Value;
                var forward = Quaternion.Euler(0,place.yaw,0) * Vector3.forward;
                if (place.id == "roundabout")
                {
                    // Look towards the island from the corner, outside both travel lanes.
                    forward = new Vector3(-1,0,-1).normalized;
                    point -= forward * (SidCozyData.RoundaboutR + 6);
                }
                else if (place.id == SidArrivalHighlight.BandshellId && SidArrivalHighlight.Bandshell(point, out var stage))
                {
                    // Face the stage, not away from it.
                    forward = stage.Centre - point; forward.y = 0; forward.Normalize();
                }
                var landing = SidHousing.SafeSpot(point,-forward,point.y);
                landing = SidVehiclePlacement.KeepOutsideCars(SidVehiclePlacement.KeepOutsidePeople(landing));
                game.EnterSharedHouse(new SidSpawn { pos = landing, yaw = Quaternion.LookRotation(forward).eulerAngles.y, teleport = true });
                game.StartCoroutine(Arrived(place.phrase, () => SidArrivalHighlight.ShowLandmark(place.id, place.landmark.Value, place.yaw, place.label)));
                return;
            }
            var step = place.store == null ? SidTownOverview.HomeDoorstep() : SidTownOverview.Doorstep(SidStore.Get(place.store));
            if (step == null || !step.outside) { SidHUD.I?.Toast("That place can't be reached right now.", SidUI.Coral, 3); return; }
            var spot = step.outside.position; var look = step.faces - spot; look.y = 0;
            float yaw = look.sqrMagnitude > 0.01f ? Quaternion.LookRotation(look).eulerAngles.y : step.outside.eulerAngles.y + 180;
            Debug.Log("MAP: travelling to " + place.label + " at " + spot.ToString("F1"));
            game.EnterSharedHouse(new SidSpawn { pos = spot + Vector3.up * 0.05f, yaw = yaw, teleport = true });
            game.StartCoroutine(Arrived(place.phrase, () => SidArrivalHighlight.ShowDoorstep(step, place.label)));
        }

        /// <summary>Back in play at the destination: the note says where, and the place itself lights up.</summary>
        static IEnumerator Arrived(string phrase, Action highlight)
        {
            float until = Time.unscaledTime + 4f;
            yield return null;
            while (SidGame.I && SidGame.I.Mode != SidGame.GameMode.Play && Time.unscaledTime < until) yield return null;
            if (!SidGame.I || SidGame.I.Mode != SidGame.GameMode.Play) yield break;
            SidMapToast.Show("You arrived at " + phrase);
            highlight();
        }

        // ------------------------------------------------------------ hover: the list and the pins move together
        void SetHover(string id, bool fromList)
        {
            if (id == null) fromList = false;
            if (hoverId == id && hoverFromList == fromList) return;
            hoverId = id; hoverFromList = fromList;
            if (id != null && !fromList)
            {
                var item = places.FirstOrDefault(x => x.id == id)?.item;
                item?.GetFirstAncestorOfType<ScrollView>()?.ScrollTo(item);
            }
            if (id != null && fromList)
            {
                var p = places.FirstOrDefault(x => x.id == id);
                if (p != null && p.available) PanTo(p.map);                      // pan toward its pin (a pin under the pointer stays put)
            }
            ApplyStates();
        }

        void ApplyStates()
        {
            if (!bound) return;
            string active = modalOpen ? null : hoverId;                          // nothing stays highlighted behind the pop-up
            foreach (var p in places)
            {
                bool on = active == p.id, here = currentId == p.id, closed = !p.available;
                p.item.EnableInClassList("is-active", on); p.item.EnableInClassList("is-current", here); p.item.EnableInClassList("is-closed", closed);
                p.pin.EnableInClassList("is-active", on); p.pin.EnableInClassList("is-current", here); p.pin.EnableInClassList("is-closed", closed);
                p.pin.EnableInClassList("is-hidden", closed);
                string go = here ? "You’re here" : closed ? (p.id == "home" ? "No home yet" : "Not open") : "Teleport";
                if (p.goText.text != go) p.goText.text = go;
                if (on) p.pin.BringToFront();
            }
        }

        // ------------------------------------------------------------ the short note inside the map
        void Note(string text)
        {
            noteText.text = text;
            noteUntil = Time.unscaledTime + 3f;
            note.style.opacity = 1f; note.style.translate = new Translate(0, 0);
        }

        // ------------------------------------------------------------ camera
        void ZoomBy(float factor)
        {
            if (!interactive) return;
            zoomTarget = Mathf.Clamp(zoomTarget * factor, minZoom, MaxZoom);
            anchored = false;                                                    // zoom about the centre of the view
            ShowLimits();
        }

        /// <summary>Smoothly bring a map point to the centre of the view.</summary>
        void PanTo(Vector2 mapPoint)
        {
            if (!interactive || (dragging && dragMoved)) return;
            anchored = false; velocity = Vector2.zero; panTarget = mapPoint;
        }

        void StopCamera()
        {
            panTarget = null; anchored = false; velocity = Vector2.zero; zoomTarget = camZ;
            EndDrag(); ShowLimits();
        }

        void ShowLimits()
        {
            if (zoomIn == null) return;
            zoomIn.SetEnabled(zoomTarget < MaxZoom - 1e-3f); zoomOut.SetEnabled(zoomTarget > minZoom + 1e-3f);
        }

        static Vector2 FullView => new Vector2(FullWidth - 2 * Pad, FullHeight - 2 * Pad);

        /// <summary>Keep the view inside the map.</summary>
        static Vector2 ClampPoint(Vector2 p, float z, Vector2 view, out bool hitX, out bool hitY)
        {
            float hw = view.x / (2 * z), hh = view.y / (2 * z);
            float x = MapWidth <= 2 * hw ? MapWidth / 2 : Mathf.Clamp(p.x, hw, MapWidth - hw);
            float y = MapHeight <= 2 * hh ? MapHeight / 2 : Mathf.Clamp(p.y, hh, MapHeight - hh);
            hitX = !Mathf.Approximately(x, p.x); hitY = !Mathf.Approximately(y, p.y);
            return new Vector2(x, y);
        }
        void ClampCam(out bool hitX, out bool hitY) => cam = ClampPoint(cam, camZ, FullView, out hitX, out hitY);
        void ClampCam() => ClampCam(out _, out _);

        // ------------------------------------------------------------ input
        void OnDown(PointerDownEvent e)
        {
            if (!interactive || modalOpen || e.button != 0) return;
            dragging = true; dragMoved = false; dragPointer = e.pointerId; dragLast = e.position; dragLastTime = Time.unscaledTime;
            velocity = Vector2.zero; panTarget = null; anchored = false; zoomTarget = camZ; ShowLimits();
        }

        void OnMove(PointerMoveEvent e)
        {
            if (!dragging || e.pointerId != dragPointer)
            {
                if (interactive && !modalOpen && !dragging) HoverAt(e.localPosition);
                return;
            }
            Vector2 at = e.position;
            if (!dragMoved)
            {
                if ((at - dragLast).magnitude < 5f) return;
                dragMoved = true; dragLast = at; dragLastTime = Time.unscaledTime;
                viewport.CapturePointer(dragPointer);
                SetHover(null, false);
                return;
            }
            var delta = (at - dragLast) / camZ;
            float dt = Mathf.Max(0.001f, Time.unscaledTime - dragLastTime);
            dragLast = at; dragLastTime = Time.unscaledTime;
            cam -= delta; ClampCam();
            velocity = Vector2.Lerp(velocity, -delta / dt, 0.4f);                 // a smoothed release velocity, in map units per second
            Render();
        }

        void OnUp(PointerUpEvent e)
        {
            if (!dragging || e.pointerId != dragPointer) return;
            bool moved = dragMoved;
            if (moved && (Time.unscaledTime - dragLastTime > 0.09f || ReduceMotion)) velocity = Vector2.zero;       // held still before letting go: no throw
            Vector2 local = e.localPosition;
            EndDrag();
            if (moved) return;                                                   // a drag that ends on a pin must not also click it
            var pin = PinAt(local);
            if (pin != null) AskTravel(pin);
        }

        void EndDrag()
        {
            if (!dragging) return;
            dragging = false;
            if (dragMoved && viewport != null && viewport.HasPointerCapture(dragPointer)) viewport.ReleasePointer(dragPointer);
            dragMoved = false;
        }

        void OnWheel(WheelEvent e)
        {
            if (!interactive || modalOpen) return;
            e.StopPropagation();
            var view = FullView;
            Vector2 s = (Vector2)e.localMousePosition - view / 2f;
            float notches = Mathf.Clamp(e.delta.y, -6f, 6f) / 3f;                 // UI Toolkit reports 3 per wheel notch
            zoomTarget = Mathf.Clamp(zoomTarget * Mathf.Exp(-notches * 0.18f), minZoom, MaxZoom);
            anchored = true; anchorScreen = s; anchorMap = cam + s / camZ;        // keep the map point under the pointer where it is
            panTarget = null; velocity = Vector2.zero;
            ShowLimits();
        }

        void HoverAt(Vector2 local)
        {
            var pin = PinAt(local);
            if (pin != null) SetHover(pin.id, false);
            else if (!hoverFromList) SetHover(null, false);
        }

        /// <summary>The pin under a point of the map view (the one drawn on top wins).</summary>
        Place PinAt(Vector2 local)
        {
            Place hit = null; float best = float.MaxValue;
            foreach (var p in places)
            {
                if (!p.available || p.id == currentId) continue;
                float r = PinSize / 2f * pinScale * (hoverId == p.id ? 1.18f : 1f);
                float d = (p.screen - local).sqrMagnitude;
                if (d <= r * r && d < best) { best = d; hit = p; }
            }
            return hit;
        }

        // ------------------------------------------------------------ tweens and easing
        void TweenT(float to, float seconds, Func<float, float> ease, Action done) { tFrom = t; tTo = to; tStart = Time.unscaledTime; tDur = seconds; tEase = ease; tDone = done; tRun = true; }
        void TweenB(float to, float seconds, Func<float, float> ease, float delay, Action done) { bFrom = b; bTo = to; bStart = Time.unscaledTime + delay; bDur = seconds; bEase = ease; bDone = done; bRun = true; }

        static float Step(ref bool run, float from, float to, float start, float dur, Func<float, float> ease, out bool finished)
        {
            float p = dur <= 0f ? 1f : Mathf.Clamp01((Time.unscaledTime - start) / dur);
            finished = p >= 1f;
            if (finished) run = false;
            return finished ? to : Mathf.LerpUnclamped(from, to, ease(p));
        }

        static float BounceOut(float x)
        {
            const float n = 7.5625f, d = 2.75f;
            if (x < 1 / d) return n * x * x;
            if (x < 2 / d) { x -= 1.5f / d; return n * x * x + 0.75f; }
            if (x < 2.5f / d) { x -= 2.25f / d; return n * x * x + 0.9375f; }
            x -= 2.625f / d; return n * x * x + 0.984375f;
        }

        /// <summary>cubic-bezier(0.45, 0, 0.1, 1): a surface travelling and resizing.</summary>
        static float EaseTravel(float x)
        {
            if (x <= 0) return 0; if (x >= 1) return 1;
            const float x1 = 0.45f, y1 = 0f, x2 = 0.1f, y2 = 1f;
            float cx = 3 * x1, bx = 3 * (x2 - x1) - cx, ax = 1 - cx - bx, cy = 3 * y1, by = 3 * (y2 - y1) - cy, ay = 1 - cy - by;
            float lo = 0, hi = 1, u = x;
            for (int i = 0; i < 24; i++)
            {
                float at = ((ax * u + bx) * u + cx) * u;
                if (Mathf.Abs(at - x) < 1e-5f) break;
                if (at < x) lo = u; else hi = u;
                u = (lo + hi) / 2f;
            }
            return ((ay * u + by) * u + cy) * u;
        }

        // ------------------------------------------------------------ every frame
        void Tick(float dt)
        {
            ReadTown();
            if (bRun) { b = Step(ref bRun, bFrom, bTo, bStart, bDur, bEase, out bool done); if (done) { var a = bDone; bDone = null; a?.Invoke(); } }
            if (tRun) { t = Step(ref tRun, tFrom, tTo, tStart, tDur, tEase, out bool done); if (done) { var a = tDone; tDone = null; a?.Invoke(); } }
            if (!bound) return;                                                  // (the last tween closed the screen)

            if (interactive && !(dragging && dragMoved))
            {
                // zoom eases to its target, holding the anchored point still
                if (Mathf.Abs(zoomTarget - camZ) > 5e-4f) camZ = ReduceMotion ? zoomTarget : Mathf.Lerp(camZ, zoomTarget, 1f - Mathf.Exp(-14f * dt));
                else if (camZ != zoomTarget) { camZ = zoomTarget; anchored = false; }
                if (anchored) cam = anchorMap - anchorScreen / camZ;
                // a programmatic pan: a glide that decelerates in
                if (panTarget.HasValue)
                {
                    var goal = ClampPoint(panTarget.Value, zoomTarget, FullView, out _, out _);
                    cam = Vector2.Lerp(cam, goal, ReduceMotion ? 1f : 1f - Mathf.Exp(-6.5f * dt));
                    if ((goal - cam).magnitude < 0.4f) { cam = goal; panTarget = null; }
                }
                // inertia after a throw, damped; an edge stops it
                if (Mathf.Abs(velocity.x) > 4f || Mathf.Abs(velocity.y) > 4f) { cam += velocity * dt; velocity *= Mathf.Exp(-4.2f * dt); }
                else velocity = Vector2.zero;
                ClampCam(out bool hitX, out bool hitY);
                if (hitX) velocity.x = 0; if (hitY) velocity.y = 0;
            }

            if (noteUntil > 0 && Time.unscaledTime > noteUntil)
            {
                float fade = Mathf.Clamp01((Time.unscaledTime - noteUntil) / 0.3f);
                note.style.opacity = 1f - fade; note.style.translate = new Translate(0, -18f * fade);
                if (fade >= 1f) noteUntil = 0;
            }
            Render();
        }

        readonly List<Vector2> spread = new List<Vector2>();
        readonly List<Place> shown = new List<Place>();

        void Render()
        {
            if (!bound) return;
            var r = new Rect(Mathf.Lerp(hudRect.x, fullRect.x, t), Mathf.Lerp(hudRect.y, fullRect.y, t), Mathf.Lerp(hudRect.width, fullRect.width, t), Mathf.Lerp(hudRect.height, fullRect.height, t));
            frame.style.left = r.x; frame.style.top = r.y; frame.style.width = r.width; frame.style.height = r.height;
            float radius = Mathf.Lerp(hudRadius, 8f, t), inner = Mathf.Max(4f, radius - Pad);
            SetRadius(frameFace, radius); SetRadius(frameDepth, radius); SetRadius(viewport, inner); SetRadius(scrim, inner);
            frameDepth.style.bottom = -4f * t;

            // the HUD minimap looks at the player; the open map has its own camera; in between, the frame grows around a blend of the two
            var view = new Vector2(r.width - 2 * Pad, r.height - 2 * Pad);
            float z = HudZoom * Mathf.Pow(camZ / HudZoom, t);
            var c = ClampPoint(Vector2.Lerp(player, cam, t), z, view, out _, out _);
            world.style.translate = new Translate(view.x / 2f - c.x * z, view.y / 2f - c.y * z);
            world.style.scale = new Scale(new Vector3(z, z, 1));
            viewCentre = c; viewZoom = z; pinScale = 0.62f + 0.38f * t;           // pins keep their screen size while the map scales under them

            // pins at their doors; where several doors share a block they step apart just enough not to cover each other
            shown.Clear(); spread.Clear();
            foreach (var p in places)
            {
                p.screen = ToView(p.map, view);
                if (p.available && p.id != currentId) { shown.Add(p); spread.Add(p.screen); }
            }
            float apart = (PinSize + PinGap) * pinScale;
            for (int pass = 0; pass < 8; pass++)
            {
                bool moved = false;
                for (int i = 0; i < spread.Count; i++)
                    for (int j = i + 1; j < spread.Count; j++)
                    {
                        var d = spread[j] - spread[i]; float dist = d.magnitude;
                        if (dist >= apart) continue;
                        var dir = dist < 0.01f ? Vector2.right : d / dist; float push = (apart - dist) / 2f;
                        spread[i] -= dir * push; spread[j] += dir * push; moved = true;
                    }
                if (!moved) break;
            }
            for (int i = 0; i < shown.Count; i++) shown[i].screen = spread[i];
            var scale = new StyleScale(new Scale(new Vector3(pinScale, pinScale, 1)));
            foreach (var p in places) { p.pin.style.translate = new Translate(p.screen.x, p.screen.y); p.pin.style.scale = scale; }
            foreach (var e in peers.Values)
            {
                var at = ToView((Vector2)e.userData, view);
                e.style.translate = new Translate(at.x, at.y); e.style.scale = scale;
            }
            var me = ToView(player, view);
            playerMarker.style.translate = new Translate(me.x, me.y); playerMarker.style.scale = scale;
            playerMarker.style.display = hasPlayer ? DisplayStyle.Flex : DisplayStyle.None;
            peerLayer.style.opacity = t;

            backdrop.style.translate = new Translate(0, -(1f - b) * stage.y);
            backdrop.style.display = b <= 0f ? DisplayStyle.None : DisplayStyle.Flex;
        }

        Vector2 ToView(Vector2 mapPoint, Vector2 view) => view / 2f + (mapPoint - viewCentre) * viewZoom;

        static void SetRadius(VisualElement e, float radius)
        {
            e.style.borderTopLeftRadius = radius; e.style.borderTopRightRadius = radius;
            e.style.borderBottomLeftRadius = radius; e.style.borderBottomRightRadius = radius;
        }

        // ------------------------------------------------------------ for the audits and tests
        public bool Ready => bound;
        public Phase State => phase;
        public bool Interactive => interactive;
        public bool ModalOpen => modalOpen;
        public string ModalPlace => modalId;
        public string HoverPlace => hoverId;
        public string CurrentPlace => currentId;
        public float Zoom => camZ;
        public float ZoomTarget => zoomTarget;
        public float MinZoom => minZoom;
        public Vector2 CameraCentre => cam;
        public Vector2 PlayerOnMap => player;
        public int PeerCount => peers.Count;
        public VisualElement Root => root;
        public VisualElement Element(string name) => root?.Q(name);
        public string TextOf(string name) => (Element(name) as TextElement)?.text;
        public IReadOnlyList<Place> Places => places;
        /// <summary>Where a place's pin is drawn, in the map view's own pixels (after pins on one block have stepped apart).</summary>
        public Vector2 PinInView(string id) => places.First(p => p.id == id).screen;
        /// <summary>Where a point of the map canvas is drawn, in the map view's own pixels.</summary>
        public Vector2 MapInView(Vector2 mapPoint) => ToView(mapPoint, new Vector2(viewport.layout.width, viewport.layout.height));
        internal void HoverForAudit(string id, bool fromList) => SetHover(id, fromList);
        internal void AskForAudit(string id) => AskTravel(places.First(p => p.id == id));
        internal void ZoomForAudit(float factor) => ZoomBy(factor);
        internal void LocateForAudit() => PanTo(player);
        internal void DragForAudit(Vector2 delta, bool throwIt)
        {
            if (!interactive) return;
            panTarget = null; anchored = false;
            cam -= delta / camZ; ClampCam();
            velocity = throwIt ? -delta / camZ / 0.05f : Vector2.zero;
        }
        internal void WheelForAudit(Vector2 localInView, float notches)
        {
            if (!interactive) return;
            Vector2 s = localInView - FullView / 2f;
            zoomTarget = Mathf.Clamp(zoomTarget * Mathf.Exp(-notches * 0.18f), minZoom, MaxZoom);
            anchored = true; anchorScreen = s; anchorMap = cam + s / camZ; panTarget = null; velocity = Vector2.zero; ShowLimits();
        }
        /// <summary>Jump to the settled open map (the audit's pictures must not depend on how many frames batch mode drew).</summary>
        internal void SettleForAudit()
        {
            if (!bound) return;
            tRun = bRun = false; tDone = bDone = null;
            t = b = 1f; phase = Phase.Open; interactive = true; SetFocusable(true);
            root.AddToClassList("is-open");
            camZ = zoomTarget; if (panTarget.HasValue) { cam = ClampPoint(panTarget.Value, camZ, FullView, out _, out _); panTarget = null; }
            velocity = Vector2.zero; anchored = false;
            Render();
        }
        internal void PoseForAudit(float frameT, float backdropT, bool chromeIn)
        {
            if (!bound) return;
            tRun = bRun = false; tDone = bDone = null; t = frameT; b = backdropT; interactive = false;
            if (!chromeIn) foreach (var e in chrome) e.style.transitionDelay = StyleKeyword.Null;
            root.EnableInClassList("is-open", chromeIn); Render();
        }
        internal void RecentreForAudit() { cam = player; camZ = zoomTarget = Mathf.Clamp(DefaultZoom, minZoom, MaxZoom); ClampCam(); ShowLimits(); velocity = Vector2.zero; panTarget = null; anchored = false; Render(); }
        internal void SetHudRectForAudit(Rect r, float radius) { hudRect = r; hudRadius = radius; Render(); }
        public string Diagnose()
        {
            if (!doc) return "no UIDocument";
            var top = doc.rootVisualElement;
            string kids = top == null ? "(no root)" : string.Join(",", top.Children().Select(c => c.name + "/" + c.GetType().Name));
            return "asset=" + (doc.visualTreeAsset ? doc.visualTreeAsset.name : "null") + " panelSettings=" + (doc.panelSettings ? "yes" : "null") + " theme=" + (doc.panelSettings && doc.panelSettings.themeStyleSheet ? "yes" : "null")
                + " enabled=" + isActiveAndEnabled + " rootChildren=[" + kids + "]";
        }

        /// <summary>Press a button the way the keyboard does (Enter on the focused button): false if it is disabled or hidden.</summary>
        public static bool Press(VisualElement e)
        {
            var b = e as Button;
            if (b == null || !b.enabledInHierarchy || b.resolvedStyle.display == DisplayStyle.None) return false;
            using (var ev = NavigationSubmitEvent.GetPooled()) { ev.target = b; b.SendEvent(ev); }
            return true;
        }
    }

    /// <summary>The arrival note of the Map screen's fast travel ("You arrived at the Bank"): the design's green toast at the top of the HUD.
    /// It has its own small UI Toolkit document, since the map is already closed when it shows; it removes itself after 3.6 seconds.</summary>
    public sealed class SidMapToast : MonoBehaviour
    {
        public const float Life = 3.6f;
        public static SidMapToast Current { get; private set; }
        public string Text { get; private set; }
        public VisualElement Element { get; private set; }
        UIDocument doc; float start; bool built;

        public static SidMapToast Show(string text)
        {
            if (Current) Destroy(Current.gameObject);
            var go = new GameObject("Map arrival toast");
            go.SetActive(false);
            if (SidUI.RootRT) go.transform.SetParent(SidUI.RootRT, false);
            var doc = go.AddComponent<UIDocument>();
            doc.panelSettings = SidMapScreen.Settings();
            var toast = go.AddComponent<SidMapToast>();
            toast.doc = doc; toast.Text = text;
            go.SetActive(true);
            return toast;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => Current = null;

        void OnEnable() { Current = this; start = Time.unscaledTime; }
        void OnDisable() { if (Current == this) Current = null; }

        void Build()
        {
            var top = doc ? doc.rootVisualElement : null;
            if (top == null) return;
            built = true;
            top.pickingMode = PickingMode.Ignore;
            var sheet = Resources.Load<StyleSheet>("UI/Map/SidMap");
            if (sheet) top.styleSheets.Add(sheet);
            var row = new VisualElement { pickingMode = PickingMode.Ignore }; row.AddToClassList("mp-toast-row");
            Element = new VisualElement { name = "mp-arrival", pickingMode = PickingMode.Ignore }; Element.AddToClassList("mp-toast");
            var icon = new VisualElement { pickingMode = PickingMode.Ignore };
            icon.AddToClassList("mp-icon"); icon.AddToClassList("mp-icon--check"); icon.AddToClassList("mp-toast__icon");
            var label = new Label(Text) { name = "mp-arrival-text", pickingMode = PickingMode.Ignore }; label.AddToClassList("mp-text"); label.AddToClassList("mp-toast__text");
            Element.Add(icon); Element.Add(label); row.Add(Element); top.Add(row);
            start = Time.unscaledTime;
        }

        void Update()
        {
            SidMapScreen.FitMatch(doc ? doc.panelSettings : null);
            if (!built) { Build(); if (!built) return; }
            float p = (Time.unscaledTime - start) / Life;
            if (p >= 1f) { Destroy(gameObject); return; }
            // arrives from above, rests, leaves upward (map.css toast-life)
            float opacity, lift;
            if (p < 0.14f) { float k = 1f - Mathf.Pow(1f - p / 0.14f, 3f); opacity = k; lift = -28f * (1f - k); }
            else if (p < 0.9f) { opacity = 1f; lift = 0f; }
            else { float k = (p - 0.9f) / 0.1f; k *= k; opacity = 1f - k; lift = -18f * k; }
            Element.style.opacity = opacity; Element.style.translate = new Translate(0, lift);
        }

        internal void PoseForAudit(float life) { start = Time.unscaledTime - life * Life; }
    }
}
