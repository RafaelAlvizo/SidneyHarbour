using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using UnityEngine.UIElements;

namespace SidneyHarbor.Game
{
    /// <summary>The character screen, one screen for two occasions, built with UI Toolkit from Resources/UI/Customizer/SidCustomizer.uxml
    /// and SidCustomizer.uss: the approved design frames (Docs/CHARACTER_CREATION.md, Docs/character-creation/reference).
    ///  - Create: a new life (or a save with no finished character) opens it before the town appears.
    ///  - Closet: the dresser at home, Coastal Threads and the phone's Actions open it.
    /// One panel with a tab for everything that can be chosen: the Character (one tile a playable character), its Outfit (one tile an
    /// outfit) and its Hair, Beard (when it has one), Eyes and Skin colour (each a grid of colour tiles), used in any order, any number
    /// of times.  Changing character or outfit keeps the chosen colours.  Every choice is shown at once on the preview (SidAvatarStage) and on the playable character, but nothing is
    /// saved until "Done": that writes the look to the save, the profile and the other players, and creation only counts as done once
    /// that save reached the disk.  "Undo changes" goes back to how you came in; leaving the closet without Done does too.
    /// The state is one SidAppearance; the preview, the player's body (SidPlayer.SetModel), other players (SidNetPlayer) and the save
    /// all receive its key.</summary>
    public class SidCustomizer : MonoBehaviour
    {
        public enum Kind { Create, Closet }
        public enum Tab { Character, Outfit, Hair, Beard, Eyes, Skin }
        public static SidCustomizer Current { get; private set; }
        public static bool IsOpen => Current;
        /// <summary>Checks: is an element with this name on the open screen?</summary>
        internal static bool TestHas(string name) => Current && Current.root != null && Current.root.Q(name) != null;
        /// <summary>A new character is being made (the player has no body of their own yet).</summary>
        public static bool Creating => Current && Current.kind == Kind.Create;

        /// <summary>Does this save still need its character made?  Automated runs (tours, audits) skip creation as they
        /// skip accounts, unless -sidneyRequireCharacter asks for it.</summary>
        public static bool NeedsCreation(SidState s)
        {
            if (s == null || SidAppearance.Created(s.look) || !SidAvatarCatalog.Ready) return false;
            return !SidAccount.Automated || Array.IndexOf(Environment.GetCommandLineArgs(), "-sidneyRequireCharacter") >= 0;
        }

        const string Classic = "classic";
        const int Tabs = 6;
        const float DesignWidth = 1920f, DesignHeight = 1080f;
        const float RugX = 572f;                       // where the character stands in the 1920 x 1080 dressing room
        const float GridWidth = 860f, Gap = 17f;
        const string NothingSaved = "Nothing is saved until you press Done.";
        const string LineHeight = "<line-height=24.5px>";
        static readonly string[] TabIds = { "character", "outfit", "hair", "beard", "eyes", "skin" };
        static readonly string[] TabTitles = { "Characters", "Outfits", "Hair colour", "Beard colour", "Eye colour", "Skin tone" };
        static readonly string[] TabHelp = {
            "Choose who you play. You can come back and switch any time.",
            "Pick what to wear. The colours you chose stay the same.",
            "Pick a colour. The eyebrows follow the hair colour.",
            "Pick a colour. It can match the hair or not.",
            "Pick an eye colour.",
            "Pick a skin tone." };

        class Tile { public string id; public Button button; }

        Kind kind; Tab tab = Tab.Character;
        SidAppearance cur;                 // the character being shown (also while the classic look is worn)
        readonly Dictionary<string, string> lastOutfit = new Dictionary<string, string>();    // the outfit each character was last seen in here
        bool wearingClassic; string classicModel;      // an older save's catalog look, offered as one "classic look" tile
        string openedWith;                 // the model worn when the screen opened (the closet leaves in it unless Done was pressed)
        SidAppearance startLook; bool startClassic;    // what the screen opened on (Undo changes)
        SidAvatarStage stage; bool closing, done;
        Func<bool> escape;
        string status = NothingSaved; int statusTone;  // 0 plain, 1 good news, 2 trouble

        // the document (rebuilt by the UIDocument whenever the window is shown again, so everything is bound from the state above)
        static PanelSettings panelSettings;
        UIDocument doc; bool bound;
        VisualElement root, scene, preview, grid, info;
        Label lookName, title, help, infoText, note;
        Button undo, confirm;
        ScrollView scroll;
        readonly Button[] tabButtons = new Button[Tabs];
        readonly VisualElement[] tabDots = new VisualElement[Tabs];
        readonly List<Tile> tiles = new List<Tile>();
        VisualElement row; int rowCount;               // the row of tiles being filled
        readonly List<VisualElement> tinted = new List<VisualElement>();
        int turnHeld; float turnHeldSince; bool turnRepeated;
        int openedFrame = -1;
        bool dragging; int dragPointer;

        // ------------------------------------------------------------ opening
        /// <summary>First-time creation.  It cannot be closed without confirming a character.</summary>
        public static void OpenCreate()
        {
            if (Current || !SidPlayer.I || !SidGame.I || !SidUI.RootRT || !SidAvatarCatalog.Ready) return;
            Make(Kind.Create);
        }

        /// <summary>The closet (dresser, clothes shop, phone): the same screen, opened on the worn character's colours.</summary>
        public static void OpenCloset(string place = null)
        {
            if (SidHouseSecurity.Gate(SidHouseAction.Closet, () => OpenCloset(place))) return;
            var pl = SidPlayer.I;
            if (!pl || !SidGame.I || Current || !SidUI.RootRT) return;
            if (!SidAvatarCatalog.Ready) { SidHUD.I?.Toast("The closet is empty: the characters are not installed in this build.", SidUI.Coral, 5); return; }
            if (pl.Swimming || pl.InVehicle || pl.Aboard || pl.RidingIn) { SidHUD.I?.Toast("Find a dry spot on solid ground to change your look.", SidUI.Sea, 3); return; }
            Make(Kind.Closet);
        }

        static void Make(Kind k)
        {
            var go = new GameObject("Customizer");
            go.SetActive(false);
            go.transform.SetParent(SidUI.RootRT, false);
            var asset = Resources.Load<VisualTreeAsset>("UI/Customizer/SidCustomizer");
            if (!asset) Debug.LogError("character screen: Resources/UI/Customizer/SidCustomizer.uxml is missing");
            var document = go.AddComponent<UIDocument>();
            document.panelSettings = Settings();
            document.visualTreeAsset = asset;
            var screen = go.AddComponent<SidCustomizer>();
            screen.doc = document;
            screen.Begin(k);
            go.SetActive(true);
            screen.Opened();
        }

        /// <summary>The panel is the window in design pixels: 1920 x 1080, or more of one of them on a window of another shape (FitMatch),
        /// so the design always fits and nothing is scaled with a transform.  Above the uGUI canvas (10), below the pause menu (15).</summary>
        internal static PanelSettings Settings()
        {
            if (panelSettings) return panelSettings;
            panelSettings = ScriptableObject.CreateInstance<PanelSettings>();
            panelSettings.name = "Character screen panel settings";
            panelSettings.hideFlags = HideFlags.HideAndDontSave;
            panelSettings.scaleMode = PanelScaleMode.ScaleWithScreenSize;
            panelSettings.referenceResolution = new Vector2Int((int)DesignWidth, (int)DesignHeight);
            panelSettings.screenMatchMode = PanelScreenMatchMode.MatchWidthOrHeight;
            panelSettings.match = 0.5f;
            panelSettings.sortingOrder = 12;
            panelSettings.themeStyleSheet = Resources.Load<ThemeStyleSheet>("UI/Customizer/SidCustomizerTheme");
            FitMatch(panelSettings);
            return panelSettings;
        }
        internal static PanelSettings PanelSettingsForAudit => Settings();

        /// <summary>Scale by whichever of the window's width and height is the tighter fit for 1920 x 1080.</summary>
        internal static void FitMatch(PanelSettings s)
        {
            if (!s) return;
            float w = s.targetTexture ? s.targetTexture.width : Screen.width, h = s.targetTexture ? s.targetTexture.height : Screen.height;
            if (w <= 0 || h <= 0) return;
            float m = w / DesignWidth < h / DesignHeight ? 0f : 1f;
            if (!Mathf.Approximately(s.match, m)) s.match = m;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { panelSettings = null; Current = null; }

        void Begin(Kind k)
        {
            Current = this; kind = k; openedFrame = Time.frameCount;
            var pl = SidPlayer.I; var look = SidSave.State.look ?? (SidSave.State.look = new SidLook());
            openedWith = string.IsNullOrEmpty(pl.ModelId) ? SidLooks.DefaultModel : pl.ModelId;
            classicModel = !string.IsNullOrEmpty(look.legacyModel) && SidCharacterCatalog.IsWearable(look.legacyModel) ? look.legacyModel : null;
            bool tour = SidSlideTour.Locked;               // (Summer's tutorial shows the characters alone, without an older save's classic look: SH-094)
            if (tour) classicModel = null;
            if (SidAppearance.TryParse(SidAppearance.Normalize(openedWith), out var worn)) cur = worn;
            else
            {
                // wearing a look from before character creation (or nothing yet): start from the first character
                cur = SidAppearance.Of(SidAvatarCatalog.Default.id);
                // (the tour taken again opens creation on a finished character: an older save keeps its classic look, as in the closet)
                if (!tour && (kind == Kind.Closet || SidAppearance.Created(look))) { wearingClassic = true; if (classicModel == null && SidCharacterCatalog.IsWearable(openedWith)) classicModel = openedWith; }
            }
            startLook = cur; startClassic = wearingClassic;
            // creation starts on the characters; the closet opens on the outfits of the character being worn
            tab = kind != Kind.Closet || wearingClassic ? Tab.Character : Offered(Tab.Outfit) ? Tab.Outfit : Tab.Hair;
            stage = SidAvatarStage.Create();
        }

        void Opened()
        {
            SidWindows.Push(gameObject, Closed);
            SidGame.I.SetMode(SidGame.GameMode.Window);
            SidGame.OnModeChanged += ModeChanged;
            // Esc never abandons a character half made; in the closet it closes the screen (nothing was saved: the look you came in is back)
            escape = () =>
            {
                if (!this || closing || kind != Kind.Create) return false;
                Status("Choose your character, then press Done when you're happy with it.", 0); return true;
            };
            SidGame.EscapeHandlers.Add(escape);
            Apply();
            Refresh();
            SidAudio.Play("ui_open", 0.5f, true);
        }

        // ------------------------------------------------------------ binding
        void OnEnable() { bound = false; TryBind(); }
        void OnDisable() { bound = false; tiles.Clear(); tinted.Clear(); turnHeld = 0; dragging = false; }

        void TryBind()
        {
            root = doc ? doc.rootVisualElement?.Q("cc-root") : null;
            if (root == null) return;
            bound = true;
            if (kind == Kind.Create) SidSummer.GreetCreation(root);     // Summer's welcome, before her tour of the town
            scene = root.Q("cc-scene"); preview = root.Q("cc-preview");
            grid = root.Q("cc-grid"); info = root.Q("cc-info"); scroll = root.Q<ScrollView>("cc-scroll");
            lookName = root.Q<Label>("cc-look-name"); title = root.Q<Label>("cc-title"); help = root.Q<Label>("cc-help");
            infoText = root.Q<Label>("cc-info-text"); note = root.Q<Label>("cc-note");
            undo = root.Q<Button>("cc-undo"); confirm = root.Q<Button>("cc-done");
            tinted.Clear();
            for (int i = 0; i < Tabs; i++)
            {
                var t = (Tab)i;
                var b = root.Q<Button>("cc-tab-" + TabIds[i]);
                tabButtons[i] = b; tabDots[i] = root.Q("cc-dot-" + TabIds[i]);
                if (b == null) { Debug.LogError("character screen: no tab cc-tab-" + TabIds[i]); continue; }
                b.clicked += () => { if (CanOpen(t) && t != tab) { SidAudio.Click(); SetTab(t); } };
                b.RegisterCallback<PointerEnterEvent>(_ => { if (CanOpen(t) && t != tab) SidAudio.Hover(); });
            }
            if (undo != null) undo.clicked += () => { SidAudio.Click(); Undo(); };
            if (confirm != null) confirm.clicked += () => { SidAudio.Click(); Confirm(); };
            TurnButton("cc-turn-left", -1); TurnButton("cc-turn-right", 1);
            var drag = root.Q("cc-drag");
            if (drag != null)
            {
                drag.RegisterCallback<PointerDownEvent>(e => { if (closing || e.button != 0) return; dragging = true; dragPointer = e.pointerId; drag.CapturePointer(e.pointerId); });
                drag.RegisterCallback<PointerMoveEvent>(e => { if (dragging && e.pointerId == dragPointer && stage) stage.Yaw -= e.deltaPosition.x * 0.4f; });
                drag.RegisterCallback<PointerUpEvent>(e => { if (e.pointerId != dragPointer) return; dragging = false; if (drag.HasPointerCapture(e.pointerId)) drag.ReleasePointer(e.pointerId); });
                drag.RegisterCallback<PointerCaptureOutEvent>(_ => dragging = false);
            }
            Paint("icon-user", SidCustomizerIcons.Glyph.User); Paint("icon-shirt", SidCustomizerIcons.Glyph.Shirt); Paint("icon-scissors", SidCustomizerIcons.Glyph.Scissors);
            Paint("icon-razor", SidCustomizerIcons.Glyph.Razor); Paint("icon-eye", SidCustomizerIcons.Glyph.Eye);
            Paint("icon-hand", SidCustomizerIcons.Glyph.Hand); Paint("icon-info", SidCustomizerIcons.Glyph.Info);
            Paint("icon-undo", SidCustomizerIcons.Glyph.Undo); Paint("icon-check", SidCustomizerIcons.Glyph.Check);
            Paint("cc-shadow", SidCustomizerIcons.Glyph.Ellipse);
            if (preview != null && stage) preview.style.backgroundImage = Background.FromRenderTexture(stage.Texture);
            root.RegisterCallback<GeometryChangedEvent>(_ => FitScene());
            FitScene();
            BuildTiles();
            Refresh();
        }

        void Paint(string name, SidCustomizerIcons.Glyph glyph)
        {
            var e = root.Q(name);
            if (e == null) return;
            SidCustomizerIcons.Paint(e, glyph); tinted.Add(e);
        }

        /// <summary>A Turn button: a click is a step of 30 degrees, holding it turns the character steadily.</summary>
        void TurnButton(string name, int dir)
        {
            var b = root.Q<Button>(name);
            if (b == null) return;
            b.RegisterCallback<PointerDownEvent>(e => { if (e.button != 0) return; turnHeld = dir; turnHeldSince = Time.unscaledTime; turnRepeated = false; b.AddToClassList("is-held"); }, TrickleDown.TrickleDown);
            b.RegisterCallback<PointerUpEvent>(_ => { turnHeld = 0; b.RemoveFromClassList("is-held"); }, TrickleDown.TrickleDown);
            b.RegisterCallback<PointerCaptureOutEvent>(_ => { turnHeld = 0; b.RemoveFromClassList("is-held"); });
            b.clicked += () => { if (stage && !turnRepeated) stage.Yaw += dir * 30; turnRepeated = false; };
        }

        /// <summary>The dressing room covers the screen whatever its shape, with the rug kept at the same share of the width (29.8 %), so
        /// the character stands clear of the panel on a wide screen and on a narrow one.</summary>
        void FitScene()
        {
            if (scene == null || root == null) return;
            float w = root.resolvedStyle.width, h = root.resolvedStyle.height;
            if (float.IsNaN(w) || float.IsNaN(h) || w < 1 || h < 1) return;
            float s = Mathf.Max(w / DesignWidth, h / DesignHeight);
            float sw = DesignWidth * s, sh = DesignHeight * s;
            scene.style.width = sw; scene.style.height = sh;
            scene.style.left = Mathf.Clamp(RugX / DesignWidth * w - RugX * s, w - sw, 0);
            scene.style.top = (h - sh) / 2;
        }

        // ------------------------------------------------------------ tabs
        /// <summary>The worn outfit's entry (its model, colours and what can be changed on it).</summary>
        SidAvatarCatalog.CharacterEntry Entry => SidAvatarCatalog.Character(cur.character);
        /// <summary>The character it is an outfit of.</summary>
        string CharacterId => SidAvatarCatalog.BaseOf(Entry)?.id;

        /// <summary>Can this colour be changed on the chosen character (is that part of it mapped)?</summary>
        bool Has(Tab t)
        {
            var e = Entry; if (e == null) return false;
            return t == Tab.Character || (t == Tab.Outfit ? SidAvatarCatalog.Outfits(e.id).Count > 1 : t == Tab.Hair ? e.hasHair : t == Tab.Beard ? e.hasBeard : t == Tab.Skin ? e.hasSkin : e.hasIris);
        }
        /// <summary>Is the tab offered at all?  Only for what can be changed on the character: no Beard tab without a beard, no Skin tab for one
        /// whose skin could not be mapped.  (The classic look keeps the usual row, switched off.)</summary>
        bool Offered(Tab t) => t == Tab.Character || Has(t) || (wearingClassic && t != Tab.Beard && t != Tab.Outfit);
        /// <summary>The classic look has no outfits or colours to change: its tabs are shown switched off.</summary>
        bool CanOpen(Tab t) => !closing && Offered(t) && (t == Tab.Character || !wearingClassic);
        Color Own(Tab t) { var e = Entry; var c = t == Tab.Hair ? e.hairRef : t == Tab.Beard ? e.beardRef : t == Tab.Skin ? e.skinRef : e.eyeRef; c.a = 1; return c; }
        static SidAppearance.Tone[] Tones(Tab t) => t == Tab.Skin ? SidAppearance.Skins : t == Tab.Eyes ? SidAppearance.Eyes : SidAppearance.Hairs;
        string Chosen(Tab t) => t == Tab.Hair ? cur.hair : t == Tab.Beard ? cur.beard : t == Tab.Skin ? cur.skin : t == Tab.Eyes ? cur.eyes : cur.character;
        /// <summary>The colour a tab is set to: the chosen one, or the character's own.</summary>
        Color Worn(Tab t)
        {
            string id = Chosen(t);
            if (id != SidAppearance.Natural) foreach (var tone in Tones(t)) if (tone.id == id) return tone.color;
            return Own(t);
        }

        void SetTab(Tab t)
        {
            if (!CanOpen(t)) t = Tab.Character;
            tab = t;
            if (!bound) return;
            BuildTiles();
            Refresh();
        }

        /// <summary>Q / E: the tab before / after the open one (the ones that can be opened), stopping at the ends.</summary>
        void StepTab(int dir)
        {
            for (int i = (int)tab + dir; i >= 0 && i < Tabs; i += dir)
                if (CanOpen((Tab)i)) { SetTab((Tab)i); return; }
        }

        // ------------------------------------------------------------ the tiles of the open tab
        void BuildTiles()
        {
            if (grid == null) return;
            grid.Clear(); tiles.Clear(); row = null; rowCount = 0;
            string empty = null;
            if (tab == Tab.Character)
            {
                var cast = SidAvatarCatalog.Characters;
                int count = cast.Count + (classicModel != null ? 1 : 0);
                int columns = Mathf.Clamp(count, 4, 5);
                float width = (GridWidth - (columns - 1) * Gap) / columns;
                if (classicModel != null)
                {
                    var e = SidCharacterCatalog.Find(classicModel);
                    CardTile(Classic, "Classic look" + (e != null ? " · " + e.displayName : ""), null, SidUI.Portrait(classicModel), width, columns);
                }
                foreach (var c in cast) CardTile(c.id, c.name, string.IsNullOrEmpty(c.thumb) ? null : Resources.Load<Texture2D>(c.thumb), null, width, columns);
            }
            else if (tab == Tab.Outfit && !wearingClassic)
            {
                // three across fill the panel, each showing the whole outfit from hair to shoes
                var outfits = SidAvatarCatalog.Outfits(cur.character);
                int columns = Mathf.Clamp(outfits.Count, 3, 5);
                float width = (GridWidth - (columns - 1) * Gap) / columns;
                foreach (var o in outfits) CardTile(o.id, string.IsNullOrEmpty(o.outfit) ? o.name : o.outfit, string.IsNullOrEmpty(o.thumb) ? null : Resources.Load<Texture2D>(o.thumb), null, width, columns, true);
            }
            else if (wearingClassic) empty = "The classic look stays exactly as it is. Pick a character to change its colours.";
            else
            {
                SwatchTile(SidAppearance.Natural, "Original", Own(tab));
                foreach (var s in Tones(tab)) SwatchTile(s.id, s.name, s.color);
            }
            if (empty != null)
            {
                var l = new Label(empty) { name = "cc-empty", pickingMode = PickingMode.Ignore };
                l.AddToClassList("cc-text"); l.AddToClassList("cc-empty");
                grid.Add(l);
            }
            info?.EnableInClassList("is-hidden", tab != Tab.Character);
            if (scroll != null) scroll.scrollOffset = Vector2.zero;
        }

        Button NewTile(string id, string kindClass, int columns)
        {
            var b = new Button { name = "cc-choice-" + id, focusable = false };
            b.AddToClassList(kindClass);
            // tiles stand in rows of their own, <columns> to a row: a row cannot wrap, so the tiles stay in line at every window size
            if (row == null || rowCount >= columns) { row = Part(grid, "cc-row"); rowCount = 0; }
            if (++rowCount == columns) b.style.marginRight = 0;                          // (the row's last tile ends at the grid's edge)
            b.clicked += () => Choose(id);
            b.RegisterCallback<PointerEnterEvent>(_ => { if (Selected() != id) SidAudio.Hover(); });
            row.Add(b);
            tiles.Add(new Tile { id = id, button = b });
            return b;
        }
        static VisualElement Part(VisualElement parent, string cls)
        {
            var e = new VisualElement { pickingMode = PickingMode.Ignore };
            e.AddToClassList(cls); parent.Add(e);
            return e;
        }
        static Label Text(VisualElement parent, string text, string cls)
        {
            var l = new Label(text) { pickingMode = PickingMode.Ignore };
            l.AddToClassList("cc-text"); l.AddToClassList(cls); parent.Add(l);
            return l;
        }
        VisualElement Tick(VisualElement parent, string cls)
        {
            var t = Part(parent, cls);
            t.AddToClassList("cc-icon");
            SidCustomizerIcons.Paint(t, SidCustomizerIcons.Glyph.Check);
            return t;
        }

        /// <summary>A character: its picture (a playable character's whole-body tile picture is shown from the hair to the hips, as the
        /// design crops it, or whole on an outfit's taller card; the classic look's portrait fills the frame) and its name.</summary>
        void CardTile(string id, string label, Texture2D picture, Sprite portrait, float width, int columns, bool outfit = false)
        {
            var b = NewTile(id, "cc-card", columns);
            if (outfit) b.AddToClassList("cc-card--outfit");
            b.style.width = width;
            Part(b, "cc-card__lip");
            var face = Part(b, "cc-card__face");
            var frame = Part(face, "cc-card__picture");
            var art = Part(frame, "cc-card__art");
            if (picture && outfit)
            {
                art.AddToClassList("cc-card__art--whole");
                art.style.backgroundImage = new StyleBackground(picture);
            }
            else if (picture)
            {
                // 448 x 560 in the design's 184 px frame (smaller in a narrower one), the character's middle (48.7 % across) in the frame's middle
                float frameWidth = width - 18f, k = Mathf.Min(1f, frameWidth / 184.25f);
                art.style.backgroundImage = new StyleBackground(picture);
                art.style.width = 448f * k; art.style.height = 560f * k;
                art.style.left = frameWidth / 2f - 218.3f * k; art.style.top = -23f * k;
            }
            else
            {
                art.AddToClassList("cc-card__art--fit");
                if (portrait) art.style.backgroundImage = new StyleBackground(portrait);
            }
            var row = Part(face, "cc-card__label");
            Tick(row, "cc-card__tick");
            Text(row, label, "cc-card__name");
        }

        void SwatchTile(string id, string label, Color colour)
        {
            var b = NewTile(id, "cc-tile", 5);
            Part(b, "cc-tile__lip");
            var face = Part(b, "cc-tile__face");
            var ring = Part(face, "cc-tile__ring");
            var disc = Part(ring, "cc-tile__swatch");
            colour.a = 1; disc.style.backgroundColor = colour;
            var row = Part(face, "cc-tile__label");
            Tick(row, "cc-tile__tick");
            Text(row, label, "cc-tile__name");
        }

        // ------------------------------------------------------------ choosing
        void Choose(string id)
        {
            if (closing || string.IsNullOrEmpty(id)) return;
            var before = cur; bool wasClassic = wearingClassic;
            if (tab == Tab.Character)
            {
                if (id == Classic) wearingClassic = classicModel != null;
                else
                {
                    // (the chosen colours carry over to the new character; one already looked at here comes back in the outfit it had)
                    if (id != CharacterId) cur.character = lastOutfit.TryGetValue(id, out var had) ? had : id;
                    wearingClassic = false;
                }
            }
            else if (tab == Tab.Outfit) { cur.character = id; wearingClassic = false; }
            else
            {
                switch (tab)
                {
                    case Tab.Hair: cur.hair = id; break;
                    case Tab.Beard: cur.beard = id; break;
                    case Tab.Skin: cur.skin = id; break;
                    case Tab.Eyes: cur.eyes = id; break;
                }
                wearingClassic = false;
            }
            cur = cur.Valid();
            if (!Apply())
            {
                // could not be shown or worn: put the choice back (the message is already up)
                cur = before; wearingClassic = wasClassic; Apply(true);
            }
            else
            {
                if (!wearingClassic) lastOutfit[CharacterId] = cur.character;
                Status(NothingSaved, 0);
                SidAudio.Play(tab == Tab.Character || tab == Tab.Outfit ? "fabric" : "pop", 0.45f, true);
            }
            Refresh();
        }

        string WornId => wearingClassic && classicModel != null ? classicModel : cur.Key;
        string StartId => startClassic && classicModel != null ? classicModel : startLook.Key;

        /// <summary>Show the current choice on the preview and on the playable character.  Nothing is saved here (see Save).  False when
        /// the look could not be made: the status line says why, unless <paramref name="quiet"/>.</summary>
        bool Apply(bool quiet = false)
        {
            string id = WornId;
            if (stage && !stage.Show(id)) { if (!quiet) { Status("That one can't be shown right now (" + stage.LastError + ").", 2); SidAudio.Play("ui_error", 0.5f, true); } return false; }
            var pl = SidPlayer.I;
            if (pl && !pl.SetModel(id, false)) { if (!quiet) { Status("That one doesn't fit right now (" + pl.LastModelError + ").", 2); SidAudio.Play("ui_error", 0.5f, true); } return false; }
            return true;
        }

        /// <summary>Write the worn look to the save (and so to the profile and the other players).  False when the save
        /// did not reach the disk; the screen says so and stays open.</summary>
        bool Save()
        {
            var pl = SidPlayer.I; if (!pl) return false;
            pl.SetModel(pl.ModelId, true);
            if (SidSave.LastSaveOk) return true;
            Status("Your character couldn't be saved. Check that the disk isn't full, then press Done to try again.", 2);
            SidAudio.Play("ui_error", 0.5f, true);
            return false;
        }

        /// <summary>Done: wear the look for good.  It is saved now, and only now.</summary>
        void Confirm()
        {
            if (closing) return;
            var look = SidSave.State.look ?? (SidSave.State.look = new SidLook());
            if (!Apply()) return;
            bool was = look.created;
            look.created = true;                                   // written with this save; taken back if the save fails
            if (!Save()) { look.created = was; Refresh(); return; }
            done = true;
            if (kind == Kind.Create)
            {
                // (before Summer's tour she has said welcome herself, and the front door is next: no message over it)
                if (!SidTutorial.Busy) SidHUD.I?.Toast("Welcome to Sidney, " + SidSave.Settings.playerName + "! You can change your look any time at a closet.", SidUI.Coral, 6);
                SidAudio.Play("success", 0.5f, true);
            }
            SidWindows.CloseTop();
        }

        /// <summary>Undo changes: back to the look the screen opened on.</summary>
        void Undo()
        {
            if (closing || WornId == StartId) return;
            var before = cur; bool wasClassic = wearingClassic;
            cur = startLook; wearingClassic = startClassic;
            if (Apply()) { lastOutfit.Clear(); Status("Back to how you came in.", 0); }
            else { cur = before; wearingClassic = wasClassic; Apply(true); }
            if (!CanOpen(tab)) tab = Tab.Character;
            BuildTiles();
            Refresh();
        }

        void Status(string text, int tone)
        {
            status = text; statusTone = tone;
            if (note == null) return;
            note.text = text;
            note.EnableInClassList("is-good", tone == 1);
            note.EnableInClassList("is-error", tone == 2);
        }

        string Selected()
        {
            if (tab == Tab.Character) return wearingClassic ? Classic : CharacterId;
            return wearingClassic ? null : Chosen(tab);
        }

        /// <summary>Bring every part of the document in line with the state: the open tab, the dots, the marked tile, the copy.</summary>
        void Refresh()
        {
            if (!bound || root == null) return;
            var entry = Entry; var classic = classicModel != null ? SidCharacterCatalog.Find(classicModel) : null;
            if (!CanOpen(tab)) { tab = Tab.Character; BuildTiles(); }
            for (int i = 0; i < Tabs; i++)
            {
                var b = tabButtons[i]; if (b == null) continue;
                var t = (Tab)i;
                b.EnableInClassList("is-hidden", !Offered(t));
                b.EnableInClassList("is-off", Offered(t) && !CanOpen(t));
                b.EnableInClassList("is-on", t == tab);
                var dot = tabDots[i]; if (dot == null) continue;
                bool shown = !wearingClassic && entry != null && Has(t);
                dot.EnableInClassList("is-hidden", !shown);
                if (shown) dot.style.backgroundColor = Worn(t);
            }
            string sel = Selected();
            foreach (var t in tiles) t.button.EnableInClassList("is-on", t.id == sel);
            string name = wearingClassic ? "Classic look" + (classic != null ? " · " + classic.displayName : "") : entry != null ? entry.name : "";
            if (lookName != null) lookName.text = name;
            if (title != null) title.text = TabTitles[(int)tab];
            if (help != null) help.text = tab == Tab.Character && SidAvatarCatalog.Characters.Count <= 1 && classicModel == null ? "More characters will join this one." : TabHelp[(int)tab];
            if (infoText != null) infoText.text = LineHeight + About(name);
            if (undo != null) undo.SetEnabled(WornId != StartId);
            Status(status, statusTone);
            foreach (var e in tinted) e.MarkDirtyRepaint();
        }

        /// <summary>The note under the characters: what the chosen one is, and what can be changed on it.</summary>
        string About(string name)
        {
            string who = "<b><color=#1A2432>" + name + "</color></b>";
            if (wearingClassic) return who + " is the look this save had before characters. It stays exactly as it is: its colours can't be changed.";
            var parts = new List<string>();
            int outfits = SidAvatarCatalog.Outfits(cur.character).Count;
            if (outfits > 1) parts.Add("outfit");
            if (Has(Tab.Hair)) parts.Add("hair");
            if (Has(Tab.Beard)) parts.Add("beard");
            if (Has(Tab.Eyes)) parts.Add("eyes");
            if (Has(Tab.Skin)) parts.Add("skin");
            string what = parts.Count == 0 ? "" : parts.Count == 1 ? parts[0] : string.Join(", ", parts.GetRange(0, parts.Count - 1)) + " and " + parts[parts.Count - 1];
            return who + (outfits > 1 ? " has " + outfits + " outfits to wear." : " comes with its own body, clothes and hair.") + (what == "" ? "" : " Change the " + what + " in the next tabs.");
        }

        // ------------------------------------------------------------ every frame
        void Update()
        {
            FitMatch(panelSettings);
            if (!bound) { TryBind(); if (!bound) return; }
            if (closing || !stage) return;
            // a window opened over this one covers it (SidWindows hides uGUI windows with a CanvasGroup, which a document does not have)
            bool covered = SidWindows.IsTracked(gameObject) && !SidWindows.IsTop(gameObject);
            root.style.display = covered ? DisplayStyle.None : DisplayStyle.Flex;
            if (covered || Time.frameCount == openedFrame || SidSlideTour.Locked) return;          // (the tutorial only shows this screen)          // (the E that opened a closet is not a tab key)
            if (Input.GetKeyDown(KeyCode.Q)) { SidAudio.Click(); StepTab(-1); }
            else if (Input.GetKeyDown(KeyCode.E)) { SidAudio.Click(); StepTab(1); }
            float dt = Time.unscaledDeltaTime;
            float steer = (Input.GetKey(KeyCode.D) || Input.GetKey(KeyCode.RightArrow) ? 1 : 0) - (Input.GetKey(KeyCode.A) || Input.GetKey(KeyCode.LeftArrow) ? 1 : 0);
            if (steer != 0) stage.Yaw += steer * 140f * dt;
            if (turnHeld != 0 && Time.unscaledTime - turnHeldSince > 0.3f) { stage.Yaw += turnHeld * 150f * dt; turnRepeated = true; }
        }

        // ------------------------------------------------------------ closing
        /// <summary>SidWindows closes us (Done, Esc in the closet, or the game moving on).  Without Done nothing was saved, so the player
        /// goes back to the look they came in: the closet's is the one they wore, and a creation that was not confirmed leaves no
        /// character behind (the player is still on their way in, and the screen opens again next time).</summary>
        void Closed()
        {
            if (closing) return;
            closing = true;
            var pl = SidPlayer.I;
            if (pl && !done)
            {
                if (kind == Kind.Create) pl.SetModel(SidLooks.ModelId(SidSave.State.look), false);
                else
                {
                    // (a save that failed half-way may have left the new look in the save's memory: put the old one back there too)
                    var look = SidSave.State != null ? SidSave.State.look : null;
                    // (the tutorial may wear a character of its own for its slides: that one is never written to the save)
                    pl.SetModel(openedWith, !SidSlideTour.Busy && look != null && look.modelId != openedWith && !string.IsNullOrEmpty(look.modelId));
                }
            }
            Cleanup();
        }

        void ModeChanged(SidGame.GameMode from, SidGame.GameMode to)
        {
            if (closing || to == SidGame.GameMode.Window) return;
            if (!SidWindows.IsTracked(gameObject)) { Closed(); Destroy(gameObject); }
        }

        void Cleanup()
        {
            SidGame.OnModeChanged -= ModeChanged;
            if (escape != null) SidGame.EscapeHandlers.Remove(escape);
            if (preview != null) preview.style.backgroundImage = StyleKeyword.None;
            if (stage) stage.Dispose(); stage = null;
            if (Current == this) Current = null;
        }
        void OnDestroy() { if (!closing) { closing = true; Cleanup(); } }

        // ------------------------------------------------------------ Summer's tutorial
        const float TourPause = 2.5f, TourSpeed = 45f;      // seconds on the first row, then design pixels a second
        /// <summary>The tutorial's avatar slide: the list rests on its first row, then moves down slowly until the last
        /// row is whole, so every character is seen.  <paramref name="shown"/>: seconds since the slide's screen was up.</summary>
        internal static void TourScroll(float shown)
        {
            var c = Current;
            if (!c || c.closing || !c.bound || c.scroll == null || c.tab != Tab.Character || c.tiles.Count == 0) return;
            float down = c.TourDistance();
            if (float.IsNaN(down) || down <= 0) return;
            float k = Mathf.Clamp01((shown - TourPause) / (down / TourSpeed));
            if (SidSave.Settings != null && SidSave.Settings.reduceMotion) k = shown < TourPause ? 0 : 1;
            c.scroll.scrollOffset = new Vector2(0, down * Mathf.SmoothStep(0, 1, k));
        }
        /// <summary>How far the list goes down for its last row to be whole.</summary>
        float TourDistance()
        {
            var last = tiles[tiles.Count - 1].button.worldBound; var view = scroll.contentViewport.worldBound;
            return Mathf.Clamp(scroll.scrollOffset.y + last.yMax - view.yMax + 10, 0, scroll.verticalScroller.highValue);
        }
        /// <summary>For the audit: the characters whose tiles are whole in the list's window now.</summary>
        internal static List<string> WholeTiles()
        {
            var whole = new List<string>();
            if (!Current || Current.scroll == null) return whole;
            var view = Current.scroll.contentViewport.worldBound;
            foreach (var t in Current.tiles) { var b = t.button.worldBound; if (b.height > 1 && b.yMin >= view.yMin - 1 && b.yMax <= view.yMax + 1) whole.Add(t.id); }
            return whole;
        }

        // ------------------------------------------------------------ automated test and audit hooks
        public static Kind Mode => Current ? Current.kind : Kind.Closet;
        public static Tab OpenTab => Current ? Current.tab : Tab.Character;
        /// <summary>The model id the screen is showing and the player is wearing.</summary>
        public static string Showing => Current ? Current.WornId : null;
        public static string PreviewShowing => Current && Current.stage ? Current.stage.Showing : null;
        public static int TileCount => Current ? Current.tiles.Count : 0;
        /// <summary>The tile of the open tab that is marked as chosen (null when none is).</summary>
        public static string SelectedTile { get { if (!Current) return null; string s = Current.Selected(); foreach (var t in Current.tiles) if (t.id == s && t.button.ClassListContains("is-on")) return t.id; return null; } }
        public static bool HasTile(string id) { if (Current) foreach (var t in Current.tiles) if (t.id == id) return true; return false; }
        /// <summary>Is this tab offered (the beard tab only for a character with a beard) and can it be opened?</summary>
        public static bool HasTab(Tab t) => Current && Current.CanOpen(t);
        public static string StatusText => Current ? Current.status : "";
        public static bool CanUndo => Current && Current.WornId != Current.StartId;
        public static void TestTab(Tab t) { if (Current && !Current.closing) Current.SetTab(t); }
        /// <summary>Q / E as the keyboard would.</summary>
        public static void TestStepTab(int dir) { if (Current && !Current.closing) Current.StepTab(dir); }
        /// <summary>Click a tile of the open tab (a character, an outfit or a colour) by id; false when there is no such tile.</summary>
        public static bool TestChoose(string id) { if (!HasTile(id)) return false; Current.Choose(id); return true; }
        /// <summary>Press Done.</summary>
        public static void TestConfirm() { if (Current) Current.Confirm(); }
        public static void TestUndo() { if (Current) Current.Undo(); }
        /// <summary>Audits: the document is bound and showing the state.</summary>
        public bool Ready => bound;
        public VisualElement Element(string name) => root?.Q(name);
        public VisualElement Root => root;
        internal SidAvatarStage StageForAudit => stage;
    }

    /// <summary>The character screen's line icons (the design uses Lucide's user, shirt, scissors, eye, hand, check, undo-2 and info, ISC licence;
    /// the razor is drawn to match the design's), stroked with Painter2D from their path data in a 24 x 24 box scaled to the element and
    /// tinted by its colour, so they stay sharp at any size.  Ellipse fills the element (the character's shadow).</summary>
    public static class SidCustomizerIcons
    {
        public enum Glyph { User, Shirt, Scissors, Razor, Eye, Hand, Check, Undo, Info, Ellipse }

        static readonly Dictionary<Glyph, string[]> Paths = new Dictionary<Glyph, string[]>
        {
            { Glyph.User, new[] { "M 19 21 v -2 a 4 4 0 0 0 -4 -4 H 9 a 4 4 0 0 0 -4 4 v 2", "M 8 7 a 4 4 0 1 0 8 0 a 4 4 0 1 0 -8 0 Z" } },
            { Glyph.Shirt, new[] { "M 20.38 3.46 L 16 2 a 4 4 0 0 1 -8 0 L 3.62 3.46 a 2 2 0 0 0 -1.34 2.23 l 0.58 3.47 a 1 1 0 0 0 0.99 0.84 H 6 v 10 c 0 1.1 0.9 2 2 2 h 8 a 2 2 0 0 0 2 -2 V 10 h 2.15 a 1 1 0 0 0 0.99 -0.84 l 0.58 -3.47 a 2 2 0 0 0 -1.34 -2.23 Z" } },
            { Glyph.Scissors, new[] { "M 3 6 a 3 3 0 1 0 6 0 a 3 3 0 1 0 -6 0 Z", "M 8.12 8.12 L 12 12", "M 20 4 L 8.12 15.88", "M 3 18 a 3 3 0 1 0 6 0 a 3 3 0 1 0 -6 0 Z", "M 14.8 14.8 L 20 20" } },
            { Glyph.Razor, new[] { "M 6.5 3.5 H 17.5 V 7.5 H 6.5 Z", "M 12 7.5 V 10.5", "M 10 12.5 a 2 2 0 0 1 4 0 V 18.5 a 2 2 0 0 1 -4 0 Z" } },
            { Glyph.Eye, new[] { "M 2.062 12.348 a 1 1 0 0 1 0 -0.696 a 10.75 10.75 0 0 1 19.876 0 a 1 1 0 0 1 0 0.696 a 10.75 10.75 0 0 1 -19.876 0", "M 9 12 a 3 3 0 1 0 6 0 a 3 3 0 1 0 -6 0 Z" } },
            { Glyph.Hand, new[] { "M 18 11 V 6 a 2 2 0 0 0 -2 -2 a 2 2 0 0 0 -2 2", "M 14 10 V 4 a 2 2 0 0 0 -2 -2 a 2 2 0 0 0 -2 2 v 2", "M 10 10.5 V 6 a 2 2 0 0 0 -2 -2 a 2 2 0 0 0 -2 2 v 8",
                "M 18 8 a 2 2 0 1 1 4 0 v 6 a 8 8 0 0 1 -8 8 h -2 c -2.8 0 -4.5 -0.86 -5.99 -2.34 l -3.6 -3.6 a 2 2 0 0 1 2.83 -2.82 L 7 15" } },
            { Glyph.Check, new[] { "M 20 6 L 9 17 l -5 -5" } },
            { Glyph.Undo, new[] { "M 9 14 L 4 9 l 5 -5", "M 4 9 h 10.5 a 5.5 5.5 0 0 1 5.5 5.5 a 5.5 5.5 0 0 1 -5.5 5.5 H 11" } },
            { Glyph.Info, new[] { "M 2 12 a 10 10 0 1 0 20 0 a 10 10 0 1 0 -20 0 Z", "M 12 16 v -4", "M 12 8 h 0.01" } },
        };

        public static void Paint(VisualElement e, Glyph glyph)
        {
            e.generateVisualContent += ctx => Draw(ctx, e, glyph);
            e.RegisterCallback<CustomStyleResolvedEvent>(_ => e.MarkDirtyRepaint());
            e.MarkDirtyRepaint();
        }

        static void Draw(MeshGenerationContext ctx, VisualElement e, Glyph glyph)
        {
            var r = e.contentRect;
            if (r.width < 1 || r.height < 1) return;
            var p = ctx.painter2D;
            var c = e.resolvedStyle.color;
            if (glyph == Glyph.Ellipse)
            {
                // four quarter curves
                const float k = 0.5523f;
                float rx = r.width / 2, ry = r.height / 2; var m = r.center;
                p.fillColor = c;
                p.BeginPath();
                p.MoveTo(new Vector2(m.x + rx, m.y));
                p.BezierCurveTo(new Vector2(m.x + rx, m.y + ry * k), new Vector2(m.x + rx * k, m.y + ry), new Vector2(m.x, m.y + ry));
                p.BezierCurveTo(new Vector2(m.x - rx * k, m.y + ry), new Vector2(m.x - rx, m.y + ry * k), new Vector2(m.x - rx, m.y));
                p.BezierCurveTo(new Vector2(m.x - rx, m.y - ry * k), new Vector2(m.x - rx * k, m.y - ry), new Vector2(m.x, m.y - ry));
                p.BezierCurveTo(new Vector2(m.x + rx * k, m.y - ry), new Vector2(m.x + rx, m.y - ry * k), new Vector2(m.x + rx, m.y));
                p.ClosePath();
                p.Fill();
                return;
            }
            float s = Mathf.Min(r.width, r.height) / 24f;
            var o = new Vector2(r.x + (r.width - 24 * s) / 2, r.y + (r.height - 24 * s) / 2);
            p.strokeColor = c;
            // (Lucide's 2 px line; the tick and the undo arrow are drawn small, and heavier, as the design has them)
            p.lineWidth = (glyph == Glyph.Check ? 2.7f : glyph == Glyph.Undo ? 2.3f : 2f) * s; p.lineCap = LineCap.Round; p.lineJoin = LineJoin.Round;
            foreach (var d in Paths[glyph]) Stroke(p, d, o, s);
        }

        /// <summary>Stroke one SVG path (M L H V C A Z, absolute or relative, every number separated by a space).</summary>
        static void Stroke(Painter2D p, string d, Vector2 o, float s)
        {
            var t = d.Split(' ');
            int i = 0; char cmd = 'M';
            Vector2 cur = Vector2.zero, start = Vector2.zero;
            Vector2 P(Vector2 v) => o + v * s;
            float N() => float.Parse(t[i++], CultureInfo.InvariantCulture);
            p.BeginPath();
            while (i < t.Length)
            {
                if (t[i].Length == 0) { i++; continue; }
                if (t[i].Length == 1 && char.IsLetter(t[i][0])) cmd = t[i++][0];
                bool rel = char.IsLower(cmd);
                switch (char.ToUpperInvariant(cmd))
                {
                    case 'M': { var v = new Vector2(N(), N()); cur = rel ? cur + v : v; start = cur; p.MoveTo(P(cur)); cmd = rel ? 'l' : 'L'; break; }
                    case 'L': { var v = new Vector2(N(), N()); cur = rel ? cur + v : v; p.LineTo(P(cur)); break; }
                    case 'H': { float x = N(); cur.x = rel ? cur.x + x : x; p.LineTo(P(cur)); break; }
                    case 'V': { float y = N(); cur.y = rel ? cur.y + y : y; p.LineTo(P(cur)); break; }
                    case 'C':
                    {
                        var a = new Vector2(N(), N()); var b = new Vector2(N(), N()); var e = new Vector2(N(), N());
                        if (rel) { a += cur; b += cur; e += cur; }
                        p.BezierCurveTo(P(a), P(b), P(e)); cur = e; break;
                    }
                    case 'A':
                    {
                        float rx = N(), ry = N(), rot = N(); bool large = N() != 0, sweep = N() != 0;
                        var e = new Vector2(N(), N()); if (rel) e += cur;
                        Arc(p, o, s, cur, e, rx, ry, rot, large, sweep); cur = e; break;
                    }
                    case 'Z': p.ClosePath(); cur = start; break;
                    default: return;
                }
            }
            p.Stroke();
        }

        /// <summary>An SVG elliptical arc from <paramref name="a"/> to <paramref name="b"/>, as short straight pieces (15 degrees each).</summary>
        static void Arc(Painter2D p, Vector2 o, float s, Vector2 a, Vector2 b, float rx, float ry, float rotation, bool large, bool sweep)
        {
            rx = Mathf.Abs(rx); ry = Mathf.Abs(ry);
            if (rx < 1e-5f || ry < 1e-5f || a == b) { p.LineTo(o + b * s); return; }
            float phi = rotation * Mathf.Deg2Rad, cos = Mathf.Cos(phi), sin = Mathf.Sin(phi);
            float dx = (a.x - b.x) / 2, dy = (a.y - b.y) / 2;
            float x1 = cos * dx + sin * dy, y1 = -sin * dx + cos * dy;
            float lam = x1 * x1 / (rx * rx) + y1 * y1 / (ry * ry);
            if (lam > 1) { float k = Mathf.Sqrt(lam); rx *= k; ry *= k; }
            float num = rx * rx * ry * ry - rx * rx * y1 * y1 - ry * ry * x1 * x1, den = rx * rx * y1 * y1 + ry * ry * x1 * x1;
            float co = den <= 0 ? 0 : Mathf.Sqrt(Mathf.Max(0, num / den)) * (large == sweep ? -1 : 1);
            float cx1 = co * rx * y1 / ry, cy1 = -co * ry * x1 / rx;
            float cx = cos * cx1 - sin * cy1 + (a.x + b.x) / 2, cy = sin * cx1 + cos * cy1 + (a.y + b.y) / 2;
            float t1 = Mathf.Atan2((y1 - cy1) / ry, (x1 - cx1) / rx), t2 = Mathf.Atan2((-y1 - cy1) / ry, (-x1 - cx1) / rx);
            float dt = t2 - t1;
            if (sweep && dt < 0) dt += 2 * Mathf.PI; else if (!sweep && dt > 0) dt -= 2 * Mathf.PI;
            int n = Mathf.Max(4, Mathf.CeilToInt(Mathf.Abs(dt) / (Mathf.PI / 12)));
            for (int k = 1; k <= n; k++)
            {
                float t = t1 + dt * k / n, ex = rx * Mathf.Cos(t), ey = ry * Mathf.Sin(t);
                p.LineTo(o + new Vector2(cos * ex - sin * ey + cx, sin * ex + cos * ey + cy) * s);
            }
        }
    }
}
