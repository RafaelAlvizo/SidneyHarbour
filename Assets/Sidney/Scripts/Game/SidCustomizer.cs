using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;

namespace SidneyHarbor.Game
{
    /// <summary>The character customisation screen, one screen for two occasions:
    ///  - Create: a new life (or a save with no finished character) opens it before the town appears.  Nothing is saved
    ///    until "Confirm" - and creation only counts as done once that save reached the disk.
    ///  - Closet: the dresser at home, Coastal Threads and the phone's Actions open it on Outfits.  Every choice is put
    ///    on the playable character and saved at once ("Undo changes" goes back to how you came in).
    /// Male / female, skin, eyes, hair and outfit are five tabs that can be used in any order, any number of times; a
    /// choice in one never resets another (changing male / female keeps skin and eyes, and remembers each side's own
    /// hairstyle and outfit).  The state is one SidAppearance; the preview (SidAvatarStage), the player's body
    /// (SidPlayer.SetModel), other players (SidNetPlayer) and the save all receive its key.</summary>
    public class SidCustomizer : MonoBehaviour, IDragHandler
    {
        public enum Kind { Create, Closet }
        public enum Tab { Body, Skin, Eyes, Hair, Outfit }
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
        static readonly string[] TabNames = { "Male or female", "Skin colour", "Eye colour", "Hairstyle", "Outfit" };
        static readonly string[] TabHelp = {
            "Choose a body. Your skin and eye colour stay as they are.",
            "Pick a skin colour.", "Pick an eye colour.",
            "Pick a hairstyle. Your outfit stays on.",
            "Pick an outfit. Everything else about you stays the same." };

        class Tile { public string id; public Button button; public Image face; public Outline ring; public GameObject badge; public Text badgeText; }

        Kind kind; Tab tab = Tab.Outfit;
        SidAppearance cur;                 // the created character being shown (also while the classic look is worn)
        bool wearingClassic; string classicModel;      // an older save's catalog look, offered as one "classic look" tile
        string openedWith;                 // the model worn when the closet opened (Undo changes)
        readonly Dictionary<string, (string hair, string outfit)> remembered = new Dictionary<string, (string, string)>();
        SidAvatarStage stage; bool closing, done;
        RectTransform optionsContent; ScrollRect scroll; GridLayoutGroup grid;
        Text headerT, helpT, statusT, titleT; Button confirm, undo;
        readonly Button[] tabButtons = new Button[5]; readonly Text[] tabValues = new Text[5];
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

        /// <summary>The closet (dresser, clothes shop, phone): the same screen, opened on Outfits.</summary>
        public static void OpenCloset(string place = null)
        {
            if (SidHouseSecurity.Gate(SidHouseAction.Closet, () => OpenCloset(place))) return;
            var pl = SidPlayer.I;
            if (!pl || !SidGame.I || Current || !SidUI.RootRT) return;
            if (!SidAvatarCatalog.Ready) { SidHUD.I?.Toast("The closet is empty: the character parts are not installed in this build.", SidUI.Coral, 5); return; }
            if (pl.Swimming || pl.InVehicle || pl.RidingIn) { SidHUD.I?.Toast("Find a dry spot on solid ground to change clothes.", SidUI.Sea, 3); return; }
            Make().Build(Kind.Closet, place);
        }

        static SidCustomizer Make()
        {
            var go = new GameObject("Customizer", typeof(RectTransform));
            go.transform.SetParent(SidUI.RootRT, false);
            return go.AddComponent<SidCustomizer>();
        }

        void Build(Kind k, string place)
        {
            Current = this; kind = k;
            var pl = SidPlayer.I; var look = SidSave.State.look ?? (SidSave.State.look = new SidLook());
            openedWith = string.IsNullOrEmpty(pl.ModelId) ? SidLooks.DefaultModel : pl.ModelId;
            classicModel = !string.IsNullOrEmpty(look.legacyModel) && SidCharacterCatalog.IsWearable(look.legacyModel) ? look.legacyModel : null;
            if (SidAppearance.TryParse(SidAppearance.Normalize(openedWith), out var worn)) cur = worn;
            else
            {
                // wearing a look from before character creation (or nothing yet): start from a default character
                cur = SidAppearance.Default(SidAppearance.Female);
                if (kind == Kind.Closet) { wearingClassic = true; if (classicModel == null && SidCharacterCatalog.IsWearable(openedWith)) classicModel = openedWith; }
            }
            Remember();
            tab = kind == Kind.Closet ? Tab.Outfit : Tab.Body;

            ((RectTransform)transform).Fill();
            BuildScreen(place);
            stage = SidAvatarStage.Create();
            preview.texture = stage.Texture;
            SidWindows.Push(gameObject, Closed);
            SidGame.I.SetMode(SidGame.GameMode.Window);
            SidGame.OnModeChanged += ModeChanged;
            // Esc never abandons a character half made; in the closet it closes the screen (the choices are already worn)
            escape = () => { if (!this || closing || kind != Kind.Create) return false; Status("Choose \"" + ConfirmLabel + "\" when you're happy with your character.", SidUI.Sea); return true; };
            SidGame.EscapeHandlers.Add(escape);
            SetTab(tab);
            Apply(false);
            SidAudio.Play("ui_open", 0.5f, true);
        }

        string ConfirmLabel => kind == Kind.Create ? "Confirm and start playing" : "Done";

        // ------------------------------------------------------------ the screen
        RawImage preview;
        void BuildScreen(string place)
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

            // left: what can be changed
            var left = SidUI.Panel(transform, new Color(1f, 0.973f, 0.925f, 0.96f), SidUI.RoundLg, "Categories", true);
            var lr = ((RectTransform)left.transform).At(new Vector2(0, 0.5f), new Vector2(36, 0), new Vector2(520, 980));
            var lfit = left.gameObject.AddComponent<SidScreenFit>(); lfit.designSize = lr.sizeDelta; lfit.Refresh();
            titleT = SidUI.Label(lr, kind == Kind.Create ? "Create your character" : "Your closet", 44, SidUI.Title, SidUI.Ink, TextAnchor.UpperLeft, "Title");
            titleT.rectTransform.Place(new Vector2(0, 1), Vector2.one, new Vector2(34, -96), new Vector2(-30, -30));
            titleT.resizeTextForBestFit = true; titleT.resizeTextMinSize = 28; titleT.resizeTextMaxSize = 44;
            string sub = kind == Kind.Create ? "Make yourself at home in Sidney. Change anything, in any order, as often as you like."
                : string.IsNullOrEmpty(place) ? "Change your outfit, or anything else about your character." : place + ": change your outfit, or anything else about your character.";
            var st = SidUI.Label(lr, sub, 22, SidUI.Body, SidUI.InkSoft, TextAnchor.UpperLeft, "Subtitle");
            st.rectTransform.Place(new Vector2(0, 1), Vector2.one, new Vector2(34, -196), new Vector2(-30, -100));
            var col = SidUI.VStack(lr, 14); col.Place(new Vector2(0, 0), new Vector2(1, 1), new Vector2(30, 150), new Vector2(-30, -210));
            for (int i = 0; i < 5; i++)
            {
                var t = (Tab)i;
                var b = SidUI.Button(col, "", () => SetTab(t), SidUI.Style.Secondary, 26, 0, 104);
                b.name = "Tab " + t;
                var name = SidUI.Label(b.transform, TabNames[i], 27, SidUI.Heavy, SidUI.Ink, TextAnchor.UpperLeft, "Name");
                name.rectTransform.Place(Vector2.zero, Vector2.one, new Vector2(26, 50), new Vector2(-20, -14)); name.raycastTarget = false;
                var val = SidUI.Label(b.transform, "", 22, SidUI.Body, SidUI.InkSoft, TextAnchor.LowerLeft, "Value");
                val.rectTransform.Place(Vector2.zero, Vector2.one, new Vector2(26, 14), new Vector2(-20, -54)); val.raycastTarget = false;
                val.resizeTextForBestFit = true; val.resizeTextMinSize = 15; val.resizeTextMaxSize = 22;
                tabButtons[i] = b; tabValues[i] = val;
            }
            var hint = SidUI.Label(lr, "Drag the character, or hold the Turn buttons, to look all round.", 20, SidUI.Body, SidUI.InkSoft, TextAnchor.LowerLeft, "Hint");
            hint.rectTransform.Place(Vector2.zero, new Vector2(1, 0), new Vector2(34, 30), new Vector2(-30, 130));

            // right: the choices of the open tab, and the way out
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
            var foot = SidUI.HStack(rr, 16, 0, TextAnchor.MiddleRight); foot.Place(Vector2.zero, new Vector2(1, 0), new Vector2(30, 28), new Vector2(-30, 104));
            if (kind == Kind.Closet) undo = SidUI.Button(foot, "Undo changes", Undo, SidUI.Style.Secondary, 24, 230, 72);
            confirm = SidUI.Button(foot, ConfirmLabel, Confirm, SidUI.Style.Primary, 26, kind == Kind.Create ? 420 : 240, 72);
            confirm.name = "Confirm";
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

        // ------------------------------------------------------------ tabs and tiles
        void SetTab(Tab t)
        {
            tab = t;
            for (int i = 0; i < 5; i++)
            {
                bool on = (Tab)i == t;
                tabButtons[i].targetGraphic.color = on ? SidUI.SageDark : SidUI.Cream;
                foreach (var x in tabButtons[i].GetComponentsInChildren<Text>()) x.color = on ? Color.white : x.name == "Value" ? SidUI.InkSoft : SidUI.Ink;
            }
            headerT.text = TabNames[(int)t]; helpT.text = TabHelp[(int)t];
            SidUI.Clear(optionsContent); tiles.Clear();
            switch (t)
            {
                case Tab.Body:
                    Layout(2, 286, 380);
                    foreach (var sex in new[] { SidAppearance.Female, SidAppearance.Male })
                    {
                        var o = SidAvatarCatalog.Outfit(Side(sex).outfit) ?? SidAvatarCatalog.DefaultOutfit(sex);
                        if (o != null) PictureTile(sex, sex == SidAppearance.Male ? "Male" : "Female", Thumb(o.thumb), 286);
                    }
                    break;
                case Tab.Skin: Layout(3, 188, 200); foreach (var s in SidAppearance.Skins) SwatchTile(s); break;
                case Tab.Eyes: Layout(3, 188, 200); foreach (var s in SidAppearance.Eyes) SwatchTile(s); break;
                case Tab.Hair:
                    Layout(3, 188, 236);
                    foreach (var h in SidAvatarCatalog.Hairs(cur.sex)) PictureTile(h.id, h.name, Thumb(h.thumb), 188);
                    PictureTile(SidAppearance.NoHair, "No hair", null, 188);
                    break;
                case Tab.Outfit:
                    Layout(3, 188, 272);
                    if (classicModel != null)
                    {
                        var e = SidCharacterCatalog.Find(classicModel);
                        PictureTile(Classic, "Classic look" + (e != null ? " · " + e.displayName : ""), SidUI.Portrait(classicModel), 188);
                    }
                    foreach (var o in SidAvatarCatalog.Outfits(cur.sex)) PictureTile(o.id, o.name, Thumb(o.thumb), 188);
                    break;
            }
            if (scroll) scroll.verticalNormalizedPosition = 1;
            Refresh();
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
            t.badgeText = SidUI.Label(badge.transform, "", 16, SidUI.Heavy, Color.white, TextAnchor.MiddleCenter); t.badgeText.rectTransform.Fill(); t.badgeText.raycastTarget = false;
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
        void SwatchTile(SidAppearance.Tone tone)
        {
            var t = NewTile(tone.id, tone.name);
            var disc = SidUI.Icon(t.face.transform, SidUI.Circle, tone.color, 104); disc.raycastTarget = false;
            ((RectTransform)disc.transform).At(new Vector2(0.5f, 0.62f), Vector2.zero, new Vector2(104, 104));
            var rim = SidUI.Icon(t.face.transform, SidUI.Ring, new Color(0.3f, 0.22f, 0.18f, 0.35f), 110); rim.raycastTarget = false;
            ((RectTransform)rim.transform).At(new Vector2(0.5f, 0.62f), Vector2.zero, new Vector2(110, 110));
            disc.transform.SetAsFirstSibling();
        }

        // ------------------------------------------------------------ choosing
        (string hair, string outfit) Side(string sex) => remembered.TryGetValue(sex, out var r) ? r : (null, null);
        void Remember() => remembered[cur.sex] = (cur.hair, cur.outfit);

        void Choose(string id)
        {
            if (closing || string.IsNullOrEmpty(id)) return;
            var before = cur; bool wasClassic = wearingClassic;
            switch (tab)
            {
                case Tab.Body:
                    if (id != cur.sex || wearingClassic)
                    {
                        // skin and eyes are kept; hair and outfit belong to a body, so each side keeps its own last choice
                        Remember();
                        var back = Side(id);
                        cur = new SidAppearance { sex = id, skin = cur.skin, eyes = cur.eyes, hair = back.hair ?? (cur.hair == SidAppearance.NoHair ? SidAppearance.NoHair : ""), outfit = back.outfit ?? "" };
                        cur = Fix(cur, id);
                    }
                    wearingClassic = false; break;
                case Tab.Skin: cur.skin = id; wearingClassic = false; break;
                case Tab.Eyes: cur.eyes = id; wearingClassic = false; break;
                case Tab.Hair: cur.hair = id; wearingClassic = false; break;
                case Tab.Outfit:
                    if (id == Classic) wearingClassic = classicModel != null;
                    else { cur.outfit = id; wearingClassic = false; }
                    break;
            }
            cur = Fix(cur, cur.sex);
            Remember();
            if (!Apply(kind == Kind.Closet))
            {
                // could not be shown or worn: put the choice back (the message is already up)
                cur = before; wearingClassic = wasClassic; Remember(); Apply(false);
            }
            else SidAudio.Play(tab == Tab.Outfit || tab == Tab.Body ? "fabric" : "pop", 0.45f, true);
            if (tab == Tab.Body) SetTab(Tab.Body); else Refresh();
        }

        /// <summary>Keep the chosen sex when the catalog's defaults fill a gap (Valid() lets a known outfit decide).</summary>
        static SidAppearance Fix(SidAppearance a, string sex)
        {
            var o = SidAvatarCatalog.Outfit(a.outfit);
            if (o == null || o.sex != sex) a.outfit = SidAvatarCatalog.DefaultOutfit(sex)?.id ?? a.outfit;
            a.sex = sex;
            return a.Valid();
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
            if (commit) Status(wearingClassic ? "Wearing your classic look. Saved." : "Saved. You're wearing it now.", SidUI.SageDark);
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
            if (SidAppearance.TryParse(openedWith, out var a)) { cur = a; wearingClassic = false; }
            else if (classicModel != null) wearingClassic = true;
            Remember();
            if (Apply(true)) Status("Back to how you came in.", SidUI.Sea);
            SetTab(tab);
        }

        void Status(string text, Color c) { if (statusT) { statusT.text = text; statusT.color = c; } }

        string Selected(Tab t)
        {
            switch (t)
            {
                case Tab.Body: return wearingClassic ? null : cur.sex;
                case Tab.Skin: return wearingClassic ? null : cur.skin;
                case Tab.Eyes: return wearingClassic ? null : cur.eyes;
                case Tab.Hair: return wearingClassic ? null : cur.hair;
                default: return wearingClassic ? Classic : cur.outfit;
            }
        }

        void Refresh()
        {
            string sel = Selected(tab);
            foreach (var t in tiles)
            {
                bool on = t.id == sel;
                t.face.color = on ? SelectedFill : SidUI.Cream;
                t.ring.effectColor = on ? SidUI.SageDark : new Color(0.42f, 0.36f, 0.3f, 0.12f);
                t.ring.effectDistance = on ? new Vector2(4, -4) : new Vector2(1.5f, -1.5f);
                t.badge.SetActive(on);
                t.badgeText.text = tab == Tab.Outfit ? (kind == Kind.Closet ? "✓ Wearing" : "✓ Chosen") : "✓ Selected";
            }
            var o = SidAvatarCatalog.Outfit(cur.outfit); var h = SidAvatarCatalog.Hair(cur.hair);
            var classic = classicModel != null ? SidCharacterCatalog.Find(classicModel) : null;
            tabValues[0].text = wearingClassic ? "Classic look" : cur.sex == SidAppearance.Male ? "Male" : "Female";
            tabValues[1].text = wearingClassic ? "—" : SidAppearance.Skin(cur.skin)?.name ?? "";
            tabValues[2].text = wearingClassic ? "—" : SidAppearance.Eye(cur.eyes)?.name ?? "";
            tabValues[3].text = wearingClassic ? "—" : cur.hair == SidAppearance.NoHair ? "No hair" : h != null ? h.name : "";
            tabValues[4].text = wearingClassic ? "Classic look" + (classic != null ? " · " + classic.displayName : "") : o != null ? o.name : "";
            if (undo) undo.interactable = WornId != openedWith;
            if (wearingClassic && tab != Tab.Outfit) helpT.text = TabHelp[(int)tab] + " (Choosing here swaps your classic look for a character of your own.)";
            else if (tab == Tab.Eyes && o != null && !o.hasIris) helpT.text = "This outfit's eyes keep their own colour. Your choice is remembered for your other outfits.";
            else helpT.text = TabHelp[(int)tab];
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
        public static Tab OpenTab => Current ? Current.tab : Tab.Outfit;
        /// <summary>The model id the screen is showing and the player is wearing.</summary>
        public static string Showing => Current ? Current.WornId : null;
        public static string PreviewShowing => Current && Current.stage ? Current.stage.Showing : null;
        public static int TileCount => Current ? Current.tiles.Count : 0;
        public static string SelectedTile { get { if (!Current) return null; string s = Current.Selected(Current.tab); foreach (var t in Current.tiles) if (t.id == s && t.badge.activeSelf) return t.id; return null; } }
        public static bool HasTile(string id) { if (Current) foreach (var t in Current.tiles) if (t.id == id) return true; return false; }
        public static string StatusText => Current && Current.statusT ? Current.statusT.text : "";
        public static void TestTab(Tab t) { if (Current) Current.SetTab(t); }
        /// <summary>Click a tile of the open tab by id (false when there is no such tile).</summary>
        public static bool TestChoose(string id) { if (!HasTile(id)) return false; Current.Choose(id); return true; }
        public static void TestConfirm() { if (Current) Current.Confirm(); }
        public static void TestUndo() { if (Current) Current.Undo(); }
    }
}
