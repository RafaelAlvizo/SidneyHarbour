using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;

namespace SidneyHarbor.Game
{
    /// <summary>The character screen, one screen for two occasions:
    ///  - Create: a new life (or a save with no finished character) opens it before the town appears.  Nothing is saved
    ///    until "Confirm" - and creation only counts as done once that save reached the disk.
    ///  - Closet: the dresser at home, Coastal Threads and the phone's Actions open it.  Every choice is put on the
    ///    playable character and saved at once ("Undo changes" goes back to how you came in).
    /// It has two steps.  Pick: the character selector, one tile a playable character.  Edit: the things that can be
    /// changed on the chosen character - hair colour, beard colour (when it has a beard), skin colour, eye colour - each
    /// a tab of colour tiles, used in any order, any number of times.  Changing character keeps the chosen colours.
    /// The state is one SidAppearance; the preview (SidAvatarStage), the player's body (SidPlayer.SetModel), other
    /// players (SidNetPlayer) and the save all receive its key.</summary>
    public class SidCustomizer : MonoBehaviour, IDragHandler
    {
        public enum Kind { Create, Closet }
        public enum Step { Pick, Edit }
        public enum Tab { Hair, Beard, Skin, Eyes }
        public static SidCustomizer Current { get; private set; }
        public static bool IsOpen => Current;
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
        static readonly Color SelectedFill = SidUI.Hex("#E3F0DC");
        static readonly string[] TabNames = { "Hair colour", "Beard colour", "Skin colour", "Eye colour" };
        static readonly string[] TabHelp = {
            "Pick a hair colour. The eyebrows change with it.",
            "Pick a beard colour. It can match the hair or not.",
            "Pick a skin colour.",
            "Pick an eye colour." };
        const int Tabs = 4;

        class Tile { public string id; public Button button; public Image face; public Outline ring; public GameObject badge; public Text badgeText; }

        Kind kind; Step step = Step.Pick; Tab tab = Tab.Hair; string place;
        SidAppearance cur;                 // the character being shown (also while the classic look is worn)
        bool wearingClassic; string classicModel;      // an older save's catalog look, offered as one "classic look" tile
        string openedWith;                 // the model worn when the closet opened (Undo changes)
        SidAvatarStage stage; bool closing, done;
        RectTransform optionsContent, leftColumn, footer; ScrollRect scroll; GridLayoutGroup grid;
        Text headerT, helpT, statusT, titleT, subT; Button confirm, undo;
        readonly Button[] tabButtons = new Button[Tabs]; readonly Text[] tabValues = new Text[Tabs];
        readonly List<Tile> tiles = new List<Tile>();
        readonly Dictionary<string, Sprite> sprites = new Dictionary<string, Sprite>();
        Func<bool> escape;

        // ------------------------------------------------------------ opening
        /// <summary>First-time creation.  It cannot be closed without confirming a character.</summary>
        public static void OpenCreate()
        {
            if (Current || !SidPlayer.I || !SidGame.I || !SidUI.RootRT || !SidAvatarCatalog.Ready) return;
            Make().Build(Kind.Create, null);
        }

        /// <summary>The closet (dresser, clothes shop, phone): the same screen, opened on the worn character's colours.</summary>
        public static void OpenCloset(string place = null)
        {
            if (SidHouseSecurity.Gate(SidHouseAction.Closet, () => OpenCloset(place))) return;
            var pl = SidPlayer.I;
            if (!pl || !SidGame.I || Current || !SidUI.RootRT) return;
            if (!SidAvatarCatalog.Ready) { SidHUD.I?.Toast("The closet is empty: the characters are not installed in this build.", SidUI.Coral, 5); return; }
            if (pl.Swimming || pl.InVehicle || pl.Aboard || pl.RidingIn) { SidHUD.I?.Toast("Find a dry spot on solid ground to change your look.", SidUI.Sea, 3); return; }
            Make().Build(Kind.Closet, place);
        }

        static SidCustomizer Make()
        {
            var go = new GameObject("Customizer", typeof(RectTransform));
            go.transform.SetParent(SidUI.RootRT, false);
            return go.AddComponent<SidCustomizer>();
        }

        void Build(Kind k, string where)
        {
            Current = this; kind = k; place = where;
            var pl = SidPlayer.I; var look = SidSave.State.look ?? (SidSave.State.look = new SidLook());
            openedWith = string.IsNullOrEmpty(pl.ModelId) ? SidLooks.DefaultModel : pl.ModelId;
            classicModel = !string.IsNullOrEmpty(look.legacyModel) && SidCharacterCatalog.IsWearable(look.legacyModel) ? look.legacyModel : null;
            if (SidAppearance.TryParse(SidAppearance.Normalize(openedWith), out var worn)) cur = worn;
            else
            {
                // wearing a look from before character creation (or nothing yet): start from the first character
                cur = SidAppearance.Of(SidAvatarCatalog.Default.id);
                if (kind == Kind.Closet) { wearingClassic = true; if (classicModel == null && SidCharacterCatalog.IsWearable(openedWith)) classicModel = openedWith; }
            }
            // creation starts at the selector; the closet opens on the colours of the character being worn
            step = kind == Kind.Closet && !wearingClassic ? Step.Edit : Step.Pick;

            ((RectTransform)transform).Fill();
            BuildScreen();
            stage = SidAvatarStage.Create();
            preview.texture = stage.Texture;
            SidWindows.Push(gameObject, Closed);
            SidGame.I.SetMode(SidGame.GameMode.Window);
            SidGame.OnModeChanged += ModeChanged;
            // Esc never abandons a character half made; in the closet it closes the screen (the choices are already worn)
            escape = () =>
            {
                if (!this || closing || kind != Kind.Create) return false;
                if (step == Step.Edit) { ShowStep(Step.Pick); return true; }
                Status("Choose a character, then \"" + ConfirmLabel + "\" when you're happy with it.", SidUI.Sea); return true;
            };
            SidGame.EscapeHandlers.Add(escape);
            ShowStep(step);
            Apply(false);
            SidAudio.Play("ui_open", 0.5f, true);
        }

        string ConfirmLabel => kind == Kind.Create ? "Confirm and start playing" : "Done";

        // ------------------------------------------------------------ the screen
        RawImage preview;
        void BuildScreen()
        {
            // the dressing room, filling the screen whatever its shape
            var back = SidUI.Panel(transform, SidUI.Hex("#C9A27C"), null, "Background"); back.sprite = null;
            ((RectTransform)back.transform).Fill();
            var tex = Resources.Load<Texture2D>("Avatars/background_costumization");
            if (tex)
            {
                var art = SidUI.Panel(back.transform, Color.white, null, "Dressing room");
                art.sprite = MakeSprite("background", tex); art.type = Image.Type.Simple; art.preserveAspect = false; art.raycastTarget = false;
                var ar = (RectTransform)art.transform; ar.anchorMin = ar.anchorMax = new Vector2(0.5f, 0.5f); ar.pivot = new Vector2(0.5f, 0.5f);
                var fit = art.gameObject.AddComponent<AspectRatioFitter>(); fit.aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent; fit.aspectRatio = (float)tex.width / tex.height;
            }
            // the character, standing on the rug
            var shadow = SidUI.Panel(transform, new Color(0.25f, 0.15f, 0.08f, 0.2f), SidUI.Circle, "Shadow");
            shadow.type = Image.Type.Simple; shadow.preserveAspect = false; shadow.raycastTarget = false;
            ((RectTransform)shadow.transform).At(new Vector2(0.5f, 0), new Vector2(0, 126), new Vector2(310, 58));
            var pv = SidUI.New("Preview", transform); pv.At(new Vector2(0.5f, 0), new Vector2(0, 92), new Vector2(660, 898));
            preview = pv.gameObject.AddComponent<RawImage>(); preview.raycastTarget = false;
            var turn = SidUI.HStack(transform, 16, 0, TextAnchor.MiddleCenter);
            turn.At(new Vector2(0.5f, 0), new Vector2(0, 24), new Vector2(520, 64));
            HoldButton(turn, "◀  Turn", -1); HoldButton(turn, "Turn  ▶", 1);

            // left: the step we are on - who you are, or what can be changed
            var left = SidUI.Panel(transform, new Color(1f, 0.973f, 0.925f, 0.96f), SidUI.RoundLg, "Categories", true);
            var lr = ((RectTransform)left.transform).At(new Vector2(0, 0.5f), new Vector2(36, 0), new Vector2(520, 980));
            var lfit = left.gameObject.AddComponent<SidScreenFit>(); lfit.designSize = lr.sizeDelta; lfit.Refresh();
            titleT = SidUI.Label(lr, "", 44, SidUI.Title, SidUI.Ink, TextAnchor.UpperLeft, "Title");
            titleT.rectTransform.Place(new Vector2(0, 1), Vector2.one, new Vector2(34, -96), new Vector2(-30, -30));
            titleT.resizeTextForBestFit = true; titleT.resizeTextMinSize = 28; titleT.resizeTextMaxSize = 44;
            subT = SidUI.Label(lr, "", 22, SidUI.Body, SidUI.InkSoft, TextAnchor.UpperLeft, "Subtitle");
            subT.rectTransform.Place(new Vector2(0, 1), Vector2.one, new Vector2(34, -196), new Vector2(-30, -100));
            leftColumn = SidUI.VStack(lr, 14); leftColumn.Place(new Vector2(0, 0), new Vector2(1, 1), new Vector2(30, 150), new Vector2(-30, -210));
            var hint = SidUI.Label(lr, "Drag the character, or hold the Turn buttons, to look all round.", 20, SidUI.Body, SidUI.InkSoft, TextAnchor.LowerLeft, "Hint");
            hint.rectTransform.Place(Vector2.zero, new Vector2(1, 0), new Vector2(34, 30), new Vector2(-30, 130));

            // right: the choices of the step, and the way on
            var right = SidUI.Panel(transform, new Color(1f, 0.973f, 0.925f, 0.96f), SidUI.RoundLg, "Choices", true);
            var rr = ((RectTransform)right.transform).At(new Vector2(1, 0.5f), new Vector2(-36, 0), new Vector2(660, 980));
            var rfit = right.gameObject.AddComponent<SidScreenFit>(); rfit.designSize = rr.sizeDelta; rfit.Refresh();
            headerT = SidUI.Label(rr, "", 36, SidUI.Title, SidUI.Ink, TextAnchor.UpperLeft, "Header");
            headerT.rectTransform.Place(new Vector2(0, 1), Vector2.one, new Vector2(34, -84), new Vector2(-30, -28));
            helpT = SidUI.Label(rr, "", 22, SidUI.Body, SidUI.InkSoft, TextAnchor.UpperLeft, "Help");
            helpT.rectTransform.Place(new Vector2(0, 1), Vector2.one, new Vector2(34, -150), new Vector2(-30, -86));
            var view = SidUI.Scroll(rr, out optionsContent);
            view.Place(Vector2.zero, Vector2.one, new Vector2(26, 196), new Vector2(-22, -160));
            scroll = view.GetComponent<ScrollRect>();
            grid = optionsContent.gameObject.AddComponent<GridLayoutGroup>();
            grid.spacing = new Vector2(14, 14); grid.padding = new RectOffset(6, 16, 6, 10); grid.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            SidUI.Fit(optionsContent);
            statusT = SidUI.Label(rr, "", 21, SidUI.Bold, SidUI.Sea, TextAnchor.MiddleLeft, "Status");
            statusT.rectTransform.Place(Vector2.zero, new Vector2(1, 0), new Vector2(34, 112), new Vector2(-30, 188));
            statusT.resizeTextForBestFit = true; statusT.resizeTextMinSize = 15; statusT.resizeTextMaxSize = 21;
            footer = SidUI.HStack(rr, 16, 0, TextAnchor.MiddleRight); footer.Place(Vector2.zero, new Vector2(1, 0), new Vector2(30, 28), new Vector2(-30, 104));
        }

        void HoldButton(Transform parent, string label, int dir)
        {
            var b = SidUI.Button(parent, label, () => { if (stage) stage.Yaw += dir * 30; }, SidUI.Style.Secondary, 24, 230, 60);
            var h = b.gameObject.AddComponent<SidHoldRepeat>(); h.onHeld = dt => { if (stage) stage.Yaw += dir * 150 * dt; };
        }

        Sprite MakeSprite(string key, Texture2D tex)
        {
            if (sprites.TryGetValue(key, out var s) && s) return s;
            s = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f)); s.name = "Customizer " + key;
            sprites[key] = s; return s;
        }
        Sprite Thumb(string path)
        {
            if (string.IsNullOrEmpty(path)) return null;
            var tex = Resources.Load<Texture2D>(path);
            return tex ? MakeSprite(path, tex) : null;
        }

        // ------------------------------------------------------------ the two steps
        SidAvatarCatalog.CharacterEntry Entry => SidAvatarCatalog.Character(cur.character);

        void ShowStep(Step s)
        {
            step = s;
            SidUI.Clear(leftColumn); SidUI.Clear(footer); undo = null; confirm = null;
            for (int i = 0; i < Tabs; i++) { tabButtons[i] = null; tabValues[i] = null; }
            if (step == Step.Pick)
            {
                titleT.text = kind == Kind.Create ? "Choose a character" : "Your character";
                subT.text = kind == Kind.Create ? "Pick who you'll be in Sidney. Next you can change the hair, skin and eye colours."
                    : string.IsNullOrEmpty(place) ? "Pick a character, then change its hair, skin and eye colour." : place + ": pick a character, then change its hair, skin and eye colour.";
                var who = SidUI.Label(leftColumn, "", 34, SidUI.Heavy, SidUI.Ink, TextAnchor.UpperLeft, "Who");
                who.gameObject.AddComponent<LayoutElement>().preferredHeight = 96; who.resizeTextForBestFit = true; who.resizeTextMinSize = 22; who.resizeTextMaxSize = 34;
                var about = SidUI.Label(leftColumn, "", 22, SidUI.Body, SidUI.InkSoft, TextAnchor.UpperLeft, "About");
                about.gameObject.AddComponent<LayoutElement>().preferredHeight = 200;
                if (kind == Kind.Closet) undo = SidUI.Button(footer, "Undo changes", Undo, SidUI.Style.Secondary, 24, 230, 72);
                confirm = SidUI.Button(footer, "", Proceed, SidUI.Style.Primary, 26, 340, 72);
                confirm.name = "Proceed";
                headerT.text = "Characters";
                BuildTiles();
            }
            else
            {
                titleT.text = kind == Kind.Create ? "Make it yours" : "Your look";
                subT.text = kind == Kind.Create ? "Change the hair, skin and eye colour, in any order, as often as you like."
                    : string.IsNullOrEmpty(place) ? "Change your hair, skin and eye colour." : place + ": change your hair, skin and eye colour.";
                // (the beard tab only for a character that has one)
                if (!Has(tab)) tab = Tab.Hair;
                for (int i = 0; i < Tabs; i++)
                {
                    var t = (Tab)i;
                    if (t == Tab.Beard && !Has(t)) continue;
                    var b = SidUI.Button(leftColumn, "", () => SetTab(t), SidUI.Style.Secondary, 26, 0, 96);
                    b.name = "Tab " + t;
                    var name = SidUI.Label(b.transform, TabNames[i], 27, SidUI.Heavy, SidUI.Ink, TextAnchor.UpperLeft, "Name");
                    name.rectTransform.Place(Vector2.zero, Vector2.one, new Vector2(26, 46), new Vector2(-20, -12)); name.raycastTarget = false;
                    var val = SidUI.Label(b.transform, "", 22, SidUI.Body, SidUI.InkSoft, TextAnchor.LowerLeft, "Value");
                    val.rectTransform.Place(Vector2.zero, Vector2.one, new Vector2(26, 12), new Vector2(-20, -50)); val.raycastTarget = false;
                    val.resizeTextForBestFit = true; val.resizeTextMinSize = 15; val.resizeTextMaxSize = 22;
                    tabButtons[i] = b; tabValues[i] = val;
                }
                var change = SidUI.Button(leftColumn, "◀  Change character", () => ShowStep(Step.Pick), SidUI.Style.Secondary, 24, 0, 72);
                change.name = "Change character";
                if (kind == Kind.Closet) undo = SidUI.Button(footer, "Undo changes", Undo, SidUI.Style.Secondary, 24, 230, 72);
                confirm = SidUI.Button(footer, ConfirmLabel, Confirm, SidUI.Style.Primary, 26, kind == Kind.Create ? 420 : 240, 72);
                confirm.name = "Confirm";
                SetTab(tab);
            }
            Refresh();
        }

        /// <summary>The selector's way on: to the colours of the chosen character (the classic look has none to change).</summary>
        void Proceed()
        {
            if (closing || step != Step.Pick) return;
            if (wearingClassic) { Confirm(); return; }
            if (!Apply(false)) return;
            ShowStep(Step.Edit);
            SidAudio.Play("ui_open", 0.4f, true);
        }

        /// <summary>Can this colour be changed on the chosen character (is that part of it mapped)?</summary>
        bool Has(Tab t)
        {
            var e = Entry; if (e == null) return false;
            return t == Tab.Hair ? e.hasHair : t == Tab.Beard ? e.hasBeard : t == Tab.Skin ? e.hasSkin : e.hasIris;
        }
        Color Own(Tab t) { var e = Entry; var c = t == Tab.Hair ? e.hairRef : t == Tab.Beard ? e.beardRef : t == Tab.Skin ? e.skinRef : e.eyeRef; c.a = 1; return c; }
        static SidAppearance.Tone[] Tones(Tab t) => t == Tab.Skin ? SidAppearance.Skins : t == Tab.Eyes ? SidAppearance.Eyes : SidAppearance.Hairs;
        string Chosen(Tab t) => t == Tab.Hair ? cur.hair : t == Tab.Beard ? cur.beard : t == Tab.Skin ? cur.skin : cur.eyes;

        void SetTab(Tab t)
        {
            tab = Has(t) || t != Tab.Beard ? t : Tab.Hair;
            if (step != Step.Edit) return;
            headerT.text = TabNames[(int)t];
            BuildTiles();
            Refresh();
        }

        void BuildTiles()
        {
            SidUI.Clear(optionsContent); tiles.Clear();
            if (step == Step.Pick)
            {
                Layout(2, 286, 400);
                if (classicModel != null)
                {
                    var e = SidCharacterCatalog.Find(classicModel);
                    PictureTile(Classic, "Classic look" + (e != null ? " · " + e.displayName : ""), SidUI.Portrait(classicModel), 286);
                }
                foreach (var c in SidAvatarCatalog.Characters) PictureTile(c.id, c.name, Thumb(c.thumb), 286);
            }
            else
            {
                Layout(3, 188, 200);
                if (Has(tab))
                {
                    SwatchTile(SidAppearance.Natural, "Original", Own(tab));
                    foreach (var s in Tones(tab)) SwatchTile(s.id, s.name, s.color);
                }
            }
            if (scroll) scroll.verticalNormalizedPosition = 1;
        }
        void Layout(int cols, float w, float h) { grid.constraintCount = cols; grid.cellSize = new Vector2(w, h); }

        Tile NewTile(string id, string label)
        {
            var t = new Tile { id = id };
            t.button = SidUI.Button(optionsContent, "", () => Choose(id), SidUI.Style.Tile);
            t.button.name = "Choice " + id;
            t.face = (Image)t.button.targetGraphic;
            t.ring = t.face.GetComponent<Outline>(); if (!t.ring) t.ring = t.face.gameObject.AddComponent<Outline>();
            var n = SidUI.Label(t.face.transform, label, 22, SidUI.Bold, SidUI.Ink, TextAnchor.MiddleCenter, "Name");
            n.rectTransform.Place(Vector2.zero, new Vector2(1, 0), new Vector2(8, 8), new Vector2(-8, 62)); n.raycastTarget = false;
            n.resizeTextForBestFit = true; n.resizeTextMinSize = 15; n.resizeTextMaxSize = 22;
            var badge = SidUI.Panel(t.face.transform, SidUI.SageDark, SidUI.Pill, "Selected");
            ((RectTransform)badge.transform).At(new Vector2(0.5f, 1), new Vector2(0, -8), new Vector2(150, 32)); badge.raycastTarget = false;
            t.badgeText = SidUI.Label(badge.transform, "✓ Selected", 16, SidUI.Heavy, Color.white, TextAnchor.MiddleCenter); t.badgeText.rectTransform.Fill(); t.badgeText.raycastTarget = false;
            t.badge = badge.gameObject;
            tiles.Add(t);
            return t;
        }
        void PictureTile(string id, string label, Sprite picture, float width)
        {
            var t = NewTile(id, label);
            if (picture)
            {
                var ic = SidUI.Icon(t.face.transform, picture, Color.white, width - 24); ic.preserveAspect = true; ic.raycastTarget = false;
                ((RectTransform)ic.transform).Place(Vector2.zero, Vector2.one, new Vector2(10, 64), new Vector2(-10, -14));
                ic.transform.SetAsFirstSibling();
            }
            else
            {
                var m = SidUI.Monogram(t.face.transform, label, 110, SidUI.SoftTint(id)); m.raycastTarget = false;
                ((RectTransform)m.transform).At(new Vector2(0.5f, 0.6f), Vector2.zero, new Vector2(110, 110)); m.transform.SetAsFirstSibling();
            }
        }
        void SwatchTile(string id, string label, Color colour)
        {
            var t = NewTile(id, label);
            var disc = SidUI.Icon(t.face.transform, SidUI.Circle, colour, 104); disc.raycastTarget = false;
            ((RectTransform)disc.transform).At(new Vector2(0.5f, 0.62f), Vector2.zero, new Vector2(104, 104));
            var rim = SidUI.Icon(t.face.transform, SidUI.Ring, new Color(0.3f, 0.22f, 0.18f, 0.35f), 110); rim.raycastTarget = false;
            ((RectTransform)rim.transform).At(new Vector2(0.5f, 0.62f), Vector2.zero, new Vector2(110, 110));
            disc.transform.SetAsFirstSibling();
        }

        // ------------------------------------------------------------ choosing
        void Choose(string id)
        {
            if (closing || string.IsNullOrEmpty(id)) return;
            var before = cur; bool wasClassic = wearingClassic;
            if (step == Step.Pick)
            {
                if (id == Classic) wearingClassic = classicModel != null;
                else { cur.character = id; wearingClassic = false; }          // (the chosen colours carry over to the new character)
            }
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
            if (!Apply(kind == Kind.Closet))
            {
                // could not be shown or worn: put the choice back (the message is already up)
                cur = before; wearingClassic = wasClassic; Apply(false);
            }
            else SidAudio.Play(step == Step.Pick ? "fabric" : "pop", 0.45f, true);
            Refresh();
        }

        string WornId => wearingClassic && classicModel != null ? classicModel : cur.Key;

        /// <summary>Show the current choice on the preview and on the playable character; in the closet also save it and
        /// tell the other players.  False when the look could not be made (nothing changes then).</summary>
        bool Apply(bool commit)
        {
            string id = WornId;
            if (stage && !stage.Show(id)) { Status("That one can't be shown right now (" + stage.LastError + ").", SidUI.Coral); SidAudio.Play("ui_error", 0.5f, true); return false; }
            var pl = SidPlayer.I;
            if (pl)
            {
                if (!pl.SetModel(id, false)) { Status("That one doesn't fit right now (" + pl.LastModelError + ").", SidUI.Coral); SidAudio.Play("ui_error", 0.5f, true); return false; }
                if (commit && !Save()) return true;          // worn, but not saved: the status line says so and Done tries again
            }
            if (commit) Status(wearingClassic ? "Wearing your classic look. Saved." : "Saved. That's your look now.", SidUI.SageDark);
            return true;
        }

        /// <summary>Write the worn look to the save (and so to the profile and the other players).  False when the save
        /// did not reach the disk; the screen says so and stays open.</summary>
        bool Save()
        {
            var pl = SidPlayer.I; if (!pl) return false;
            pl.SetModel(pl.ModelId, true);
            if (SidSave.LastSaveOk) return true;
            Status("Your character couldn't be saved. Check that the disk isn't full, then choose \"" + ConfirmLabel + "\" to try again.", SidUI.Coral);
            SidAudio.Play("ui_error", 0.5f, true);
            return false;
        }

        void Confirm()
        {
            if (closing) return;
            var look = SidSave.State.look ?? (SidSave.State.look = new SidLook());
            if (!Apply(false)) return;
            bool was = look.created;
            look.created = true;                                   // written with this save; taken back if the save fails
            if (!Save()) { look.created = was; return; }
            done = true;
            if (kind == Kind.Create)
            {
                SidHUD.I?.Toast("Welcome to Sidney, " + SidSave.Settings.playerName + "! You can change your look any time at a closet.", SidUI.Coral, 6);
                SidAudio.Play("success", 0.5f, true);
            }
            SidWindows.CloseTop();
        }

        void Undo()
        {
            if (closing || kind != Kind.Closet) return;
            if (SidAppearance.TryParse(SidAppearance.Normalize(openedWith), out var a)) { cur = a; wearingClassic = false; }
            else if (classicModel != null) wearingClassic = true;
            if (Apply(true)) Status("Back to how you came in.", SidUI.Sea);
            if (step == Step.Edit && wearingClassic) ShowStep(Step.Pick); else { BuildTiles(); Refresh(); }
        }

        void Status(string text, Color c) { if (statusT) { statusT.text = text; statusT.color = c; } }

        string Selected()
        {
            if (step == Step.Pick) return wearingClassic ? Classic : cur.character;
            if (wearingClassic) return null;
            return Chosen(tab);
        }
        static string ToneName(SidAppearance.Tone t, string id) => id == SidAppearance.Natural ? "Original" : t != null ? t.name : "";

        void Refresh()
        {
            string sel = Selected();
            foreach (var t in tiles)
            {
                bool on = t.id == sel;
                t.face.color = on ? SelectedFill : SidUI.Cream;
                t.ring.effectColor = on ? SidUI.SageDark : new Color(0.42f, 0.36f, 0.3f, 0.12f);
                t.ring.effectDistance = on ? new Vector2(4, -4) : new Vector2(1.5f, -1.5f);
                t.badge.SetActive(on);
            }
            var entry = Entry; var classic = classicModel != null ? SidCharacterCatalog.Find(classicModel) : null;
            if (undo) undo.interactable = WornId != openedWith;
            if (step == Step.Pick)
            {
                string name = wearingClassic ? "Classic look" + (classic != null ? " · " + classic.displayName : "") : entry != null ? entry.name : "";
                foreach (var x in leftColumn.GetComponentsInChildren<Text>(true))
                {
                    if (x.name == "Who") x.text = name;
                    else if (x.name == "About") x.text = wearingClassic ? "The look this save had before characters. It stays exactly as it is: its colours can't be changed."
                        : "A complete character: body, clothes and hair. You can change the hair, skin and eye colour, and come back here to change character whenever you like.";
                }
                helpT.text = SidAvatarCatalog.Characters.Count > 1 || classicModel != null ? "Tap a character to try it on." : "More characters will join this one.";
                if (confirm) SidUI.SetLabel(confirm, wearingClassic ? (kind == Kind.Create ? ConfirmLabel : "Keep this look") : "Customize  ▶");
                return;
            }
            for (int i = 0; i < Tabs; i++)
            {
                if (!tabButtons[i]) continue;
                bool on = (Tab)i == tab; string chosen = Chosen((Tab)i);
                tabButtons[i].targetGraphic.color = on ? SidUI.SageDark : SidUI.Cream;
                foreach (var x in tabButtons[i].GetComponentsInChildren<Text>()) x.color = on ? Color.white : x.name == "Value" ? SidUI.InkSoft : SidUI.Ink;
                SidAppearance.Tone tone = null; foreach (var t in Tones((Tab)i)) if (t.id == chosen) tone = t;
                tabValues[i].text = ToneName(tone, chosen);
            }
            bool mapped = Has(tab);
            helpT.text = mapped ? TabHelp[(int)tab] : "This character's " + TabNames[(int)tab].ToLowerInvariant() + " can't be changed. Your choice is kept for your other characters.";
        }

        // ------------------------------------------------------------ every frame
        void Update()
        {
            if (closing || !stage) return;
            float steer = (Input.GetKey(KeyCode.D) || Input.GetKey(KeyCode.RightArrow) ? 1 : 0) - (Input.GetKey(KeyCode.A) || Input.GetKey(KeyCode.LeftArrow) ? 1 : 0);
            if (steer != 0) stage.Yaw += steer * 140f * Time.unscaledDeltaTime;
        }
        public void OnDrag(PointerEventData e) { if (!closing && stage) stage.Yaw -= e.delta.x * 0.4f; }

        // ------------------------------------------------------------ closing
        /// <summary>SidWindows closes us (Done, Confirm, Esc in the closet, or the game moving on).  The closet's
        /// choices are already worn and saved.  A creation that was not confirmed leaves no character behind: the
        /// player is still on their way in, and the screen opens again next time.</summary>
        void Closed()
        {
            if (closing) return;
            closing = true;
            var pl = SidPlayer.I;
            if (pl && kind == Kind.Create && !done) pl.SetModel(SidLooks.ModelId(SidSave.State.look), false);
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
            if (stage) stage.Dispose(); stage = null;
            foreach (var s in sprites.Values) if (s) Destroy(s);
            sprites.Clear();
            if (Current == this) Current = null;
        }
        void OnDestroy() { if (!closing) { closing = true; Cleanup(); } }

        // ------------------------------------------------------------ automated test hooks
        public static Kind Mode => Current ? Current.kind : Kind.Closet;
        public static Step OpenStep => Current ? Current.step : Step.Pick;
        public static Tab OpenTab => Current ? Current.tab : Tab.Hair;
        /// <summary>The model id the screen is showing and the player is wearing.</summary>
        public static string Showing => Current ? Current.WornId : null;
        public static string PreviewShowing => Current && Current.stage ? Current.stage.Showing : null;
        public static int TileCount => Current ? Current.tiles.Count : 0;
        public static string SelectedTile { get { if (!Current) return null; string s = Current.Selected(); foreach (var t in Current.tiles) if (t.id == s && t.badge.activeSelf) return t.id; return null; } }
        public static bool HasTile(string id) { if (Current) foreach (var t in Current.tiles) if (t.id == id) return true; return false; }
        public static string StatusText => Current && Current.statusT ? Current.statusT.text : "";
        public static void TestStep(Step s) { if (Current && !Current.closing) Current.ShowStep(s); }
        /// <summary>Press the selector's "Customize" button.</summary>
        public static void TestProceed() { if (Current) Current.Proceed(); }
        public static void TestTab(Tab t) { if (Current) Current.SetTab(t); }
        /// <summary>Click a tile of the open step (a character) or tab (a colour) by id; false when there is no such tile.</summary>
        public static bool TestChoose(string id) { if (!HasTile(id)) return false; Current.Choose(id); return true; }
        public static void TestConfirm() { if (Current) Current.Confirm(); }
        public static void TestUndo() { if (Current) Current.Undo(); }
    }
}
