using System.Linq;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace SidneyHarbor.Game
{
    /// <summary>In-game overlay (uGUI): the minimap, interaction prompt, speech barks, toasts, screen fades, the point-and-click
    /// controls and chips.  SH-051: the quest card, the clock and the Phone button are the new HUD's (<see cref="SidPhoneScreen"/>, UI
    /// Toolkit); the minimap moved to the bottom-left corner in the design's rounded white frame.</summary>
    public class SidHUD : MonoBehaviour
    {
        public static SidHUD I;
        /// <summary>The HUD's full-screen layer (Town Overview puts its location pins and building cards on it).</summary>
        public RectTransform Root => root;
        /// <summary>The round minimap in the corner (the Map screen grows out of it and shrinks back into it).</summary>
        public RectTransform MinimapRect => mapRoot;
        RectTransform root, decorChip, bedChip;
        Text bedText;
        bool shown = true;         // SetVisible (windows hide the HUD; LateUpdate must not bring panels back)
        Text prompt, hint, promptKey;
        RectTransform promptKeyRT, promptFace;
        string fittedPrompt, fittedKey;
        Image promptCard, fade;
        /// <summary>The HUD's inset from the screen edges (the design's 60 px), and the top of the space under its quest card.</summary>
        public const float Inset = 80, UnderQuest = -146;
        /// <summary>Where a room's own corner button (a fixed view's Exit) stands: beside the phone HUD's Phone button, on its row
        /// (the Phone tile is 82 square at right 80, bottom 40; anchor and pivot bottom right, a 56 tall button centred on the tile).</summary>
        public static readonly Vector2 CornerButton = new Vector2(-186, 52);
        static readonly Color Paper = SidUI.Hex("#FEF7EE");     // the design's Tertiary 50
        RectTransform toastBox, barkLayer;
        readonly List<(RectTransform rt, Transform who, float until)> barks = new List<(RectTransform, Transform, float)>();
        readonly Vector3[] speechCorners = new Vector3[4];
        internal void ReserveSpeechRects(RectTransform layer, List<Rect> occupied)
        {
            foreach (var bark in barks)
            {
                if (!bark.rt || !bark.rt.gameObject.activeInHierarchy) continue;
                bark.rt.GetWorldCorners(speechCorners);
                var min = layer.InverseTransformPoint(speechCorners[0]); var max = layer.InverseTransformPoint(speechCorners[2]);
                occupied.Add(Rect.MinMaxRect(min.x - 4, min.y - 4, max.x + 4, max.y + 4));
            }
        }
        // minimap: the town turns under you (or stays north-up); markers that matter stay on the rim when out of view
        RectTransform mapRT, mapRoot, mapOverlay, youMarker, youArrow, youCone, mapKey; SidHudView viewTile; Texture2D mapTex;
        CanvasGroup mapGroup; float mapK;
        const float MapSize = 240, HintLeft = 344;      // the design's minimap; the hint starts right of it
        SidRouteLine routeLine;    // the way to your destination, drawn on the turning map under every pin
        float mapScale = 1.7f;     // pixels per metre at the minimap (zooms out while driving)
        Vector3? goalWhere;
        bool activitiesPinned;
        readonly List<(RectTransform rt, Vector3 pos)> mapPins = new List<(RectTransform, Vector3)>();
        readonly List<(CanvasGroup g, System.Func<bool> open)> activityPins = new List<(CanvasGroup, System.Func<bool>)>();
        sealed class EdgePin { public RectTransform rt, pointer; public Text distance; public System.Func<Vector3?> where; public float size; public bool pulse; }
        readonly List<EdgePin> edgePins = new List<EdgePin>();
        RectTransform taxiCard, taxiMark, taxiArrow; Text taxiText, taxiMarkText;
        readonly List<(RectTransform rt, System.Func<Transform> who)> livePins = new List<(RectTransform, System.Func<Transform>)>();

        public static void Create()
        {
            if (I) return;
            var go = new GameObject("HUD", typeof(RectTransform)); go.transform.SetParent(SidUI.RootRT, false);
            I = go.AddComponent<SidHUD>(); I.Build();
            SidPhoneScreen.Create();         // the quest card, clock, Phone button and the phone itself (UI Toolkit)
        }

        void Build()
        {
            root = (RectTransform)transform; root.Fill();
            // Update 2.0: "Decorate · H" while you're inside a home of yours (decorating had no visible way in)
            var chip = SidUI.Panel(root, Paper, SidUI.Pill, "Decorate chip", true);
            decorChip = ((RectTransform)chip.transform).At(new Vector2(0, 1), new Vector2(Inset, UnderQuest), new Vector2(214, 56));
            var chipKey = SidUI.KeyBadge(decorChip, "H", 20);
            ((RectTransform)chipKey.transform).At(new Vector2(0, 0.5f), new Vector2(10, 0), new Vector2(40, 38));
            var chipText = SidUI.Label(decorChip, "Decorate", 24, SidUI.Heavy, SidUI.Ink, TextAnchor.MiddleLeft);
            chipText.rectTransform.Place(Vector2.zero, Vector2.one, new Vector2(62, 0), new Vector2(-12, 0));
            decorChip.gameObject.SetActive(false);
            // online, while someone is already in bed: "In bed: 2 of 4 · 1 more for morning" (SidNetPlayerSleep)
            var bed = SidUI.Panel(root, Paper, SidUI.Pill, "Bed chip", true);
            bedChip = ((RectTransform)bed.transform).At(new Vector2(0, 1), new Vector2(Inset, UnderQuest), new Vector2(420, 56));
            bedText = SidUI.Label(bedChip, "", 22, SidUI.Bold, SidUI.Ink, TextAnchor.MiddleLeft);
            bedText.rectTransform.Place(Vector2.zero, Vector2.one, new Vector2(22, 0), new Vector2(-16, 0));
            bedChip.gameObject.SetActive(false);
            // prompt (bottom-centre): the design's Alternative Button, the thing to do and its key ("Get in your boat  [E]")
            promptCard = SidDesign.AltButton(root, "Prompt", "", "E", out prompt, out promptKey);
            ((RectTransform)promptCard.transform).At(new Vector2(0.5f, 0), new Vector2(0, 150), new Vector2(520, 60));
            promptFace = (RectTransform)promptCard.transform.Find("Face");
            promptKeyRT = (RectTransform)promptKey.transform.parent;
            // point and click (SidPov): the prompt is a button too, a click on it is the E key
            var promptButton = promptCard.gameObject.AddComponent<Button>(); promptButton.transition = Selectable.Transition.None;
            promptButton.onClick.AddListener(() =>
            {
                if (!PointerPlay) return;
                if (displayedTarget) SidPlayer.I.Click.GoUse(displayedTarget);
                else SidPov.PressUse();
            });
            // SH-053: "Go to Shore", only while you swim (LateUpdate): the nearest place to climb out, and out you get.
            // Bottom centre, on the line of the "Town view" button.
            shoreButton = SidDesign.Button(root, "Go to Shore", () =>
            {
                var pl = SidPlayer.I;
                if (!pl || !pl.Swimming || !SidGame.I || !SidGame.I.CanUseGameplayInput) return;
                if (pl.Shore.Active) pl.Shore.Cancel(); else pl.Shore.Begin();
            }, SidDesign.ButtonKind.Primary, 250, height: 60, type: SidDesign.Type.GeneralBold, name: "Go to Shore");
            shoreButton.name = "Button Go to Shore";
            ((RectTransform)shoreButton.transform).At(new Vector2(0.5f, 0), new Vector2(0, ViewRowY), new Vector2(250, 60));
            shoreButton.navigation = new Navigation { mode = Navigation.Mode.None };
            shoreLabel = shoreButton.GetComponentInChildren<Text>();
            shoreButton.gameObject.SetActive(false);
            // control hint (bottom-left)
            hint = SidUI.Label(root, SidControls.HudHint, 19, SidUI.Bold, new Color(1, 1, 1, 0.85f), TextAnchor.LowerLeft);     // the one controls table
            var hs = hint.gameObject.AddComponent<Shadow>(); hs.effectColor = new Color(0, 0, 0, 0.5f); hs.effectDistance = new Vector2(1.5f, -1.5f);
            ((RectTransform)hint.transform).Place(new Vector2(0, 0), new Vector2(1, 0), new Vector2(HintLeft, 40), new Vector2(-290, 100));
            // toasts (top-centre)
            toastBox = SidUI.VStack(root, 10, 0, TextAnchor.UpperCenter, false);
            toastBox.At(new Vector2(0.5f, 1), new Vector2(0, -30), new Vector2(700, 400));
            var nameLeaders = SidUI.New("Player name leaders", root); nameLeaders.Fill();
            // "This is your car", over the player's own car after Call My Car (under the names and every button)
            SidUI.New("Your car tag layer", root).Fill().gameObject.AddComponent<SidCarTag>();
            barkLayer = SidUI.New("Barks", root); barkLayer.Fill();
            var playerNames = SidUI.New("Player names", root); playerNames.Fill(); playerNames.gameObject.AddComponent<SidPlayerNames>().Init(nameLeaders);
            BuildMinimap();
            BuildTaxiTracker();
            BuildPointer();
            SidLocationHud.Create(root);             // a location's fixed view: its bar (name, actions, Exit) and hover bubble
            fade = SidUI.Panel(root, new Color(0.08f, 0.07f, 0.07f, 0), null, "Fade"); fade.sprite = null; ((RectTransform)fade.transform).Fill(); fade.raycastTarget = false;
        }

        // ------------------------------------------------------------ point and click (the pov update; SidPov)
        internal Button cinemaButton, viewButton;
        Button turnLeft, turnRight;
        /// <summary>The side arrow that turns the view to the right (Summer's tour points at it in Town view).</summary>
        internal Button TurnRightButton => turnRight;
        RectTransform hoverTip, povBar; Text hoverText; int shownView = -1; bool hintPointing, hintOverview; float turnHeldAt = -9;
        /// <summary>How far above the bottom of the screen the row of view buttons stands ("Town view", and "Go to Shore" in the middle).</summary>
        const float ViewRowY = 51;       // (60 tall, centred on the 82 px tiles whose bottom edge is at 40)

        /// <summary>Inside a place of business (a shop, the bank, the library, a restaurant: any store's own room that is
        /// not somebody's home).  In there the room is the whole picture (SH-053): no "Town view" button (it stood on top
        /// of Exit), no street map and no quest card; the clock, the Phone button and the room's own Exit stay.</summary>
        public static bool InLocal
        {
            get
            {
                var pl = SidPlayer.I; var room = SidRoom.Current;
                if (!pl || !pl.InInterior || !room) return false;
                if (room != localRoom || SidStore.Revision != localRevision)
                {
                    localRoom = room; localRevision = SidStore.Revision;
                    var store = SidStore.All.FirstOrDefault(s => s && s.room == room);
                    localIs = store && (store.kind == SidStore.Kind.Shop || store.kind == SidStore.Kind.Counter);
                }
                return localIs;
            }
        }
        static SidRoom localRoom; static bool localIs; static int localRevision = -1;
        /// <summary>Playing with point and click, the controls in the player's hands (the HUD's buttons act only then).</summary>
        static bool PointerPlay => SidPov.Click && SidGame.I && SidGame.I.CanUseGameplayInput;
        /// <summary>The row of buttons works: in play, or looking round in Town Overview (not while it glides back down).</summary>
        static bool BarLive => PointerPlay || (SidTownOverview.Active && !SidTownOverview.Returning && !SidTownOverview.Busy && !SidWindows.HasOpen);

        /// <summary>The hover label, the floating view switch, and the side arrows (Town view's, and your own house's).</summary>
        void BuildPointer()
        {
            var tip = SidDesign.Tip(root, "Hover tip");
            tip.raycastTarget = false;                       // never between the pointer and the world it points at
            hoverTip = (RectTransform)tip.transform;
            hoverTip.anchorMin = hoverTip.anchorMax = new Vector2(0.5f, 0.5f); hoverTip.pivot = new Vector2(0, 0.5f); hoverTip.sizeDelta = new Vector2(240, 46);
            hoverText = SidDesign.Label(hoverTip, "", SidDesign.Type.LargeBodyBold, SidDesign.FontColor, TextAnchor.MiddleCenter);
            hoverText.fontSize = Mathf.RoundToInt(20 * SidUI.Scale);
            hoverText.rectTransform.Fill(6); hoverText.horizontalOverflow = HorizontalWrapMode.Overflow;
            hoverTip.gameObject.SetActive(false);

            povBar = SidUI.New("View controls", root).Fill();
            turnLeft = TurnButton(-1);
            turnRight = TurnButton(1);
            viewButton = SidHudView.Create(povBar, () =>        // left of the Phone tile; "Back to Me" in the corner while Town view is open
            {
                if (BarLive) SidPov.SetView(SidTownOverview.Active ? SidPov.ViewMode.Follow : SidPov.ViewMode.TownOverview, false);
            });
            viewTile = viewButton.GetComponent<SidHudView>();
            cinemaButton = SidUI.Button(povBar, "Cinematic", () =>
            {
                if (!SidCarCall.DrivingRoute(SidVehicle.Driving)) return;
                if (SidTownOverview.Active) SidGame.I.SetMode(SidGame.GameMode.Play);
                SidCamera.I.ToggleCinematic();
            }, SidUI.Style.Secondary, 23, 174, 60);
            cinemaButton.GetComponent<RectTransform>().At(new Vector2(1,0), new Vector2(-292,ViewRowY), new Vector2(174,60));
            cinemaButton.gameObject.SetActive(false);
            povBar.gameObject.SetActive(false);
        }

        /// <summary>The two side arrows.  They are on the screen in two places (SH-053): in Town view, where each click
        /// turns the view of the town 45 degrees, and inside your own house, where a click turns the view of the room 45
        /// degrees and holding an arrow keeps it turning.  Walking round the town and inside shops there are no arrows
        /// (the walking camera is turned by dragging with the right button or with Q and R, as ever).</summary>
        Button TurnButton(int way)
        {
            var b = SidUI.Button(povBar, "", () =>
            {
                if (SidTownOverview.Active) { if (BarLive) SidTownOverview.Turn(way * 45); return; }
                if (!PointerPlay || !SidLocationView.CanTurn || Time.unscaledTime - turnHeldAt < 0.25f) return;      // (the end of a hold is not another click)
                SidLocationView.Turn(way * 45);
            }, SidUI.Style.Primary, 24, 60, 60);
            b.name = way < 0 ? "Button Turn left" : "Button Turn right";
            ((RectTransform)b.transform).At(new Vector2(way < 0 ? 0 : 1, 0.5f),
                new Vector2(-way * 18, 0), new Vector2(60, 60));
            b.navigation = new Navigation { mode = Navigation.Mode.None };
            var chevron = SidSettingsUI.Icon(b.targetGraphic.transform, "arrow", Color.white);
            chevron.At(new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(34, 34));
            if (way < 0) chevron.localRotation = Quaternion.Euler(0, 0, 180);
            var hold = b.gameObject.AddComponent<SidHoldRepeat>();
            hold.onHeld = dt =>
            {
                if (!PointerPlay || !SidLocationView.CanTurn || !Input.GetMouseButton(0)) return;
                SidLocationView.TurnHeld(way * 100 * dt);
                turnHeldAt = Time.unscaledTime;
            };
            b.gameObject.SetActive(false);
            return b;
        }

        /// <summary>Each frame: the row of buttons while you play with point and click, and the name of what the pointer is on.</summary>
        void UpdatePointer(SidGame game)
        {
            bool pointing = SidPov.Click, overview = SidTownOverview.Active;
            if (hintPointing != pointing || hintOverview != overview || hint.text.Length == 0)
            {
                hintPointing = pointing; hintOverview = overview;
                hint.text = overview ? SidControls.HudHintOverview : SidControls.HudHintFor(pointing);
                hint.rectTransform.offsetMax = new Vector2(pointing || overview ? -650 : -290, 100);      // (clear of the row of buttons and the Phone button)
            }
            // (a location's fixed view can't be turned or swapped: no arrows, no View button; its own bubble names things)
            bool held = SidPauseBlur.Holding;       // (still up for the pause menu's picture)
            bool bar = shown && game && ((pointing && (game.Mode == SidGame.GameMode.Play || held)) || game.Mode == SidGame.GameMode.Overview)
                && !SidLocationView.On && !SidRoom.Current && !(SidPlayer.I && (SidPlayer.I.InInterior || SidPlayer.I.Indoors));
            // ...but your own house's view does turn: its two arrows are there (they alone: no "Town view" in the house)
            bool homeTurns = shown && game && pointing && game.Mode == SidGame.GameMode.Play && SidLocationView.CanTurn && !SidCamera.CinematicActive;
            // (never inside a shop: the town is not looked over from in there, and Exit has that corner)
            bool canView = (!SidTutorial.Active || SidTutorial.TownAllowed) && !InLocal;
            if (bar && shownView != (int)SidPov.Current) { shownView = (int)SidPov.Current; viewTile.SetBack(overview); }
            // (for the phone it slides off to its corner like the rest of the HUD; anything else covering the screen takes it at once)
            // (and the tutorial's slides show the town without it: SidSlideTour)
            bool tile = canView && bar && !SidSlideTour.Locked;
            bool leaving = viewTile.Show(tile, !game || game.Mode != SidGame.GameMode.Phone) && !tile;
            bool row = bar || homeTurns || leaving;
            if (povBar.gameObject.activeSelf != row) povBar.gameObject.SetActive(row);
            // the side arrows: while Town view is open (the "Town view" button) and inside your own house, nowhere else
            bool showTurns = (bar && overview && !SidCamera.CinematicActive && canView) || homeTurns;
            if (turnLeft.gameObject.activeSelf != showTurns)
            {
                turnLeft.gameObject.SetActive(showTurns);
                turnRight.gameObject.SetActive(showTurns);
            }
            bool autoDrive = bar && SidCarCall.DrivingRoute(SidVehicle.Driving);
            if (cinemaButton.gameObject.activeSelf != autoDrive) cinemaButton.gameObject.SetActive(autoDrive);
            var pl = SidPlayer.I;
            // (the automated checks point with SidClickMove.TestPointer instead of the mouse)
            Vector2? test = pl ? pl.Click.TestPointer : null;
            var hover = bar && game.CanUseGameplayInput && pl && !pl.InVehicle && !pl.Aboard && !pl.RidingIn && (test.HasValue || !SidPov.PointerOverUI) ? pl.Click.Hover : null;
            // in Town Overview: the building under the pointer (a click opens its card)
            string building = bar && overview ? SidTownOverview.HoverName : null;
            // (not while the prompt button already names the same thing: one label per thing, never two)
            if (building == null && hover && hover == displayedTarget && promptCard.gameObject.activeSelf) hover = null;
            bool tip = !SidLocationPins.Open && (hover || building != null);
            if (hoverTip.gameObject.activeSelf != tip) hoverTip.gameObject.SetActive(tip);
            if (!tip) return;
            hoverText.text = building ?? hover.Prompt;
            float width = Mathf.Clamp(hoverText.preferredWidth + 44, 120, 520);
            hoverTip.sizeDelta = new Vector2(width, 46);
            RectTransformUtility.ScreenPointToLocalPointInRectangle(root, building != null ? SidTownOverview.HoverAt : test ?? (Vector2)Input.mousePosition, null, out var at);
            // to the right of the pointer and a little below it, or to its left near the edge of the screen
            bool flip = at.x + 30 + width > root.rect.width * 0.5f - 12;
            hoverTip.pivot = new Vector2(flip ? 1 : 0, 0.5f);
            hoverTip.anchoredPosition = at + new Vector2(flip ? -22 : 30, -30);
        }

        Button shoreButton; Text shoreLabel; bool shoreGoing;
        /// <summary>The "Go to Shore" button (the checks).</summary>
        public Button ShoreButton => shoreButton;
        SidInteractable displayedTarget;
        string shownKey = "E";
        /// <summary>The keycap on the prompt ("" hides it; wider keys, "Space", get a wider cap), and the prompt sized round
        /// its words and key (the Alternative Button hugs its label).</summary>
        void SetPromptKey(string k)
        {
            k = k ?? "";
            if (k != shownKey) { shownKey = k; promptKey.text = k; }
            if (fittedPrompt == prompt.text && fittedKey == k) return;
            fittedPrompt = prompt.text; fittedKey = k;
            SidDesign.FitAlt((RectTransform)promptCard.transform, prompt, promptKey);
        }
        /// <summary>The prompt's face sinks onto its depth while it is pressed (the Alternative Button's third state).</summary>
        void PressPrompt()
        {
            if (!promptFace) return;
            bool down = PointerPlay && Input.GetMouseButton(0) && RectTransformUtility.RectangleContainsScreenPoint((RectTransform)promptCard.transform, Input.mousePosition, null);
            float y = down ? 2 : 4;
            if (promptFace.offsetMin.y != y) promptFace.offsetMin = new Vector2(0, y);
        }

        void BuildMinimap()
        {
            // the painted town of the design, drawn to the same bounds as the Map screen's; the aerial photo should it be missing
            mapTex = Resources.Load<Texture2D>("UI/Phone/img-minimap");
            if (!mapTex) mapTex = Resources.Load<Texture2D>("sidney_map");
            // the design's minimap: a 240 white frame (radius 44) round a 224 map (radius 40, Secondary 300 under the map at 86 %),
            // in the bottom-left corner at the HUD inset
            var frame = SidUI.Panel(root, Color.white, SidUI.RoundXl, "Minimap");
            mapRoot = ((RectTransform)frame.transform).At(Vector2.zero, new Vector2(Inset, 40), new Vector2(MapSize, MapSize));
            mapGroup = frame.gameObject.AddComponent<CanvasGroup>();
            // a click on the minimap opens the Map screen, as M does
            var open = frame.gameObject.AddComponent<Button>();
            open.targetGraphic = frame;
            open.navigation = new Navigation { mode = Navigation.Mode.None };
            var tint = open.colors; tint.highlightedColor = new Color(0.92f, 0.95f, 1f); tint.pressedColor = new Color(0.84f, 0.89f, 0.97f); tint.selectedColor = Color.white; tint.fadeDuration = 0.08f; open.colors = tint;
            open.onClick.AddListener(OpenMapFromMinimap);
            var mask = SidUI.New("Mask", mapRoot); mask.Fill(8);
            var mi = mask.gameObject.AddComponent<Image>(); mi.sprite = SidUI.RoundLg; mi.type = Image.Type.Sliced; var m = mask.gameObject.AddComponent<Mask>(); m.showMaskGraphic = true; mi.color = SidUI.Hex("#94D7C4");
            mapRT = SidUI.New("Map", mask);
            var img = mapRT.gameObject.AddComponent<RawImage>(); img.texture = mapTex; img.raycastTarget = false; img.color = new Color(1, 1, 1, 0.86f);
            var line = SidUI.New("Route", mapRT); line.Fill();
            routeLine = line.gameObject.AddComponent<SidRouteLine>(); routeLine.width = 6; routeLine.casing = 2;
            mapRT.anchorMin = mapRT.anchorMax = new Vector2(0.5f, 0.5f); mapRT.anchoredPosition = Vector2.zero;
            mapOverlay = SidUI.New("Markers", mapRoot); mapOverlay.Fill();
            // shops (gold bag) and apartment lobbies (teal); your home is an edge marker below
            foreach (var st in SidStore.All.OrderBy(x => x.kind == SidStore.Kind.Shop ? 1 : 0)) StorePin(st);
            LivePin(() => SidTaxi.Riding ? null : SidTaxi.Car, SidMapMarkers.Cat.Taxi, "taxi");
            // markers that stay on the rim, pointing the way, when they're out of view (later ones draw on top)
            EdgeMarker(SidMapMarkers.Cat.Home, null, 30, SidMapMarkers.HomeDoor, false);
            EdgeMarker(SidMapMarkers.Cat.Car, "car", 28, () => SidVehicle.Available && SidVehicle.Inside != SidVehicle.Player ? SidVehicle.Player.transform.position : (Vector3?)null, false);
            EdgeMarker(SidMapMarkers.Cat.Goal, "flag", 32, () => goalWhere, true);
            EdgeMarker(SidMapMarkers.Cat.Destination, "pin", 32, () => SidRoute.Destination, true);
            youMarker = SidMapMarkers.PlayerMarker(mapOverlay, 30, true); youMarker.At(new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(30, 30));
            youMarker.pivot = new Vector2(0.5f, 0.5f);
            youArrow = (RectTransform)youMarker.Find("Arrow"); youCone = (RectTransform)youMarker.Find("Cone");
            youCone.SetParent(mask, true); youCone.SetAsLastSibling();      // the cone under every marker, the arrow over them
            // the design marks you with a red heading arrow, outlined in white (SH-073); it turns with you, so the camera's cone is not drawn
            var heading = Resources.Load<Texture2D>("UI/Phone/icon-heading");
            if (heading && youArrow)
            {
                foreach (var g in youArrow.GetComponentsInChildren<Graphic>(true)) g.enabled = false;
                foreach (var g in youCone.GetComponentsInChildren<Graphic>(true)) g.enabled = false;
                var h = SidUI.New("Heading", youArrow).gameObject.AddComponent<RawImage>(); h.texture = heading; h.raycastTarget = false;
                h.rectTransform.At(new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(64, 64)); h.rectTransform.pivot = new Vector2(0.5f, 0.5f);
            }
            // the key that opens the Map screen, on the frame's bottom edge
            mapKey = SidHudView.Keycap(mapRoot, "M");
            mapKey.anchorMin = mapKey.anchorMax = new Vector2(0.5f, 0); mapKey.pivot = new Vector2(0.5f, 0); mapKey.anchoredPosition = new Vector2(0, -14);
        }

        /// <summary>A marker kept inside the minimap: where it is when it's in view, otherwise on the rim with a little
        /// pointer towards it (and, for your goal and destination, how far it is).</summary>
        void EdgeMarker(SidMapMarkers.Cat cat, string glyph, float size, System.Func<Vector3?> where, bool distance)
        {
            var rt = SidMapMarkers.Badge(mapOverlay, cat, glyph, size);
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
            var pointer = SidUI.Icon(rt, SidMapMarkers.Pointer, SidMapMarkers.ColorOf(cat), 16);
            var prt = (RectTransform)pointer.transform; prt.anchorMin = prt.anchorMax = prt.pivot = new Vector2(0.5f, 0.5f);
            Text dist = null;
            if (distance)
            {
                dist = SidUI.Label(rt, "", 14, SidUI.Heavy, Color.white, TextAnchor.MiddleCenter, "Distance");
                var o = dist.gameObject.AddComponent<Outline>(); o.effectColor = new Color(0.2f, 0.15f, 0.12f, 0.85f); o.effectDistance = new Vector2(1.2f, -1.2f);
                dist.horizontalOverflow = HorizontalWrapMode.Overflow;
                dist.rectTransform.anchorMin = dist.rectTransform.anchorMax = dist.rectTransform.pivot = new Vector2(0.5f, 0.5f);
                dist.rectTransform.sizeDelta = new Vector2(70, 18);
            }
            edgePins.Add(new EdgePin { rt = rt, pointer = prt, distance = dist, where = where, size = size, pulse = distance });
        }

        /// <summary>Other players in the session, as teal person badges that stay on the rim when out of view.  One per roster entry,
        /// made when a player joins and removed when they leave; you are the blue arrow and never get a badge.</summary>
        readonly Dictionary<SidPlayerIdentity.Player, EdgePin> playerPins = new Dictionary<SidPlayerIdentity.Player, EdgePin>();
        readonly List<SidPlayerIdentity.Player> goneBuffer = new List<SidPlayerIdentity.Player>();
        void SyncPlayerPins()
        {
            var roster = SidPlayerIdentity.Players;
            goneBuffer.Clear();
            foreach (var pair in playerPins)
            {
                bool present = false; for (int i = 0; i < roster.Count; i++) if (roster[i] == pair.Key) { present = true; break; }
                if (!present) goneBuffer.Add(pair.Key);
            }
            foreach (var player in goneBuffer)
            {
                var pin = playerPins[player]; playerPins.Remove(player); edgePins.Remove(pin);
                if (pin.rt) Destroy(pin.rt.gameObject);
            }
            for (int i = 0; i < roster.Count; i++)
            {
                var peer = roster[i];
                if (peer.Local || playerPins.ContainsKey(peer)) continue;
                EdgeMarker(SidMapMarkers.Cat.Player, "person", 24, () => peer.HasPosition ? (Vector3?)peer.MapPosition : null, false);
                var pin = edgePins[edgePins.Count - 1]; pin.rt.name = "Minimap player marker"; playerPins[peer] = pin;
            }
        }

        /// <summary>The activities you can start out in town, on the turning map (faded while they're closed).</summary>
        void PinActivities()
        {
            activitiesPinned = true;
            foreach (var spot in SidMapMarkers.Activities())
            {
                var rt = SidMapMarkers.Badge(mapRT, SidMapMarkers.Cat.Activity, spot.glyph, 24);
                mapPins.Add((rt, spot.pos));
                if (spot.open != null) activityPins.Add((rt.gameObject.AddComponent<CanvasGroup>(), spot.open));
            }
        }

        /// <summary>Minimap badge for a door you can go through.  Update 2.0: also for stores that appear
        /// later (a house built on a claimed plot) — the HUD is built once, before they exist; pinning the
        /// same store twice is harmless, and <see cref="UnpinStore"/> takes the badge away with the store.
        /// Homes are left out: your own home is a rim marker that follows <see cref="SidMapMarkers.HomeDoor"/>
        /// (the cottage is not yours on an adventure where you chose a house).</summary>
        public void StorePin(SidStore st)
        {
            if (!st || !mapRT || storePins.ContainsKey(st) || st.kind == SidStore.Kind.Home) return;
            bool shop = st.kind == SidStore.Kind.Shop || st.kind == SidStore.Kind.Counter;
            var pin = SidMapMarkers.Badge(mapRT, shop ? SidMapMarkers.Cat.Shop : SidMapMarkers.Cat.Apartment, null, shop ? 30 : 22);
            mapPins.Add((pin, st.DoorPosition));
            storePins[st] = pin;
        }
        public void UnpinStore(SidStore st)
        {
            if (!st || !storePins.TryGetValue(st, out var rt)) return;
            storePins.Remove(st);
            mapPins.RemoveAll(p => p.rt == rt);
            if (rt) Destroy(rt.gameObject);
        }
        readonly Dictionary<SidStore, RectTransform> storePins = new Dictionary<SidStore, RectTransform>();

        /// <summary>A marker that follows something that moves (your taxi).</summary>
        public void LivePin(System.Func<Transform> who, SidMapMarkers.Cat cat, string glyph)
        {
            var pin = SidMapMarkers.Badge(mapRT, cat, glyph, 30);
            livePins.Add((pin, who));
        }

        void BuildTaxiTracker()
        {
            var card = SidUI.Panel(root, new Color(1, 0.96f, 0.82f, 0.96f), SidUI.Pill, "Taxi tracker", true);
            taxiCard = ((RectTransform)card.transform).At(new Vector2(0.5f, 0), new Vector2(0, 236), new Vector2(760, 64));
            var ic = SidUI.Icon(taxiCard, SidUI.Circle, SidUI.Hex("#F2B630"), 46); ((RectTransform)ic.transform).At(new Vector2(0, 0.5f), new Vector2(12, 0), new Vector2(46, 46));
            var sp = Resources.Load<Sprite>("UI/icon_taxi");
            if (sp) { var t = SidUI.Icon(ic.transform, sp, Color.white, 30); ((RectTransform)t.transform).At(new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(30, 30)); }
            taxiText = SidUI.Label(taxiCard, "", 23, SidUI.Bold, SidUI.Ink, TextAnchor.MiddleLeft); ((RectTransform)taxiText.transform).Place(Vector2.zero, Vector2.one, new Vector2(70, 0), new Vector2(-18, 0));
            // marker floating over the cab (or pinned to the screen edge, pointing at it)
            taxiMark = SidUI.New("Taxi marker", root); taxiMark.anchorMin = taxiMark.anchorMax = new Vector2(0.5f, 0.5f); taxiMark.sizeDelta = new Vector2(64, 64);
            var bub = SidUI.Panel(taxiMark, SidUI.Hex("#F2B630"), SidUI.Circle, "Bubble", true); ((RectTransform)bub.transform).Fill();
            var o = bub.gameObject.AddComponent<Outline>(); o.effectColor = Color.white; o.effectDistance = new Vector2(3, -3);
            if (sp) { var t = SidUI.Icon(bub.transform, sp, Color.white, 40); ((RectTransform)t.transform).At(new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(40, 40)); }
            var arrowSprite = Resources.Load<Sprite>("UI/icon_arrow");
            taxiArrow = SidUI.New("Arrow", taxiMark); taxiArrow.anchorMin = taxiArrow.anchorMax = new Vector2(0.5f, 0.5f); taxiArrow.sizeDelta = new Vector2(150, 150);
            var ai = SidUI.Icon(taxiArrow, arrowSprite ? arrowSprite : SidUI.Circle, SidUI.Hex("#F2B630"), 30); ((RectTransform)ai.transform).At(new Vector2(0.5f, 1), Vector2.zero, new Vector2(30, 30));
            taxiMarkText = SidUI.Label(taxiMark, "", 20, SidUI.Heavy, Color.white, TextAnchor.UpperCenter); taxiMarkText.gameObject.AddComponent<Outline>().effectColor = new Color(0.3f, 0.2f, 0.1f, 0.8f);
            ((RectTransform)taxiMarkText.transform).Place(new Vector2(-1.5f, -0.9f), new Vector2(2.5f, 0f), Vector2.zero, Vector2.zero);
            taxiCard.gameObject.SetActive(false); taxiMark.gameObject.SetActive(false);
        }

        void UpdateTaxiTracker(Camera cam)
        {
            var car = SidTaxi.Car; var pl = SidPlayer.I; var game = SidGame.I;
            bool show = !SidCamera.CinematicActive && car && pl && (SidTaxi.Coming || SidTaxi.Waiting) && game && game.Mode == SidGame.GameMode.Play;
            taxiCard.gameObject.SetActive(show); taxiMark.gameObject.SetActive(show && cam);
            if (!show || !cam) return;
            float dist = Vector3.Distance(pl.transform.position, car.position);
            taxiText.text = SidTaxi.Coming
                ? "Your taxi is coming from the " + SidTaxi.Compass(pl.transform.position, car.position) + "  ·  " + Mathf.RoundToInt(dist) + " m  ·  about " + Mathf.CeilToInt(SidTaxi.Eta(pl.transform.position)) + " s"
                : SidPov.Text("Your taxi is here! Walk up to it and click the prompt to hop in  ·  walk away to cancel", "Your taxi is here! Press E anywhere near it to hop in  ·  walk away to cancel");
            taxiMarkText.text = SidTaxi.Waiting ? SidPov.Text("Hop in", "E · Hop in") : Mathf.RoundToInt(dist) + " m";
            var sp = cam.WorldToScreenPoint(car.position + Vector3.up * (2.9f + Mathf.Sin(Time.unscaledTime * 4f) * 0.15f));
            bool behind = sp.z < 0; if (behind) { sp.x = Screen.width - sp.x; sp.y = Screen.height - sp.y; }
            float m = 90;
            bool off = behind || sp.x < m || sp.x > Screen.width - m || sp.y < m || sp.y > Screen.height - m;
            var c = new Vector2(Screen.width / 2f, Screen.height / 2f);
            var v = new Vector2(sp.x, sp.y) - c;
            if (off)
            {
                if (behind && v.sqrMagnitude < 1) v = Vector2.down;
                float sx = (Screen.width / 2f - m) / Mathf.Max(1e-3f, Mathf.Abs(v.x)), sy = (Screen.height / 2f - m) / Mathf.Max(1e-3f, Mathf.Abs(v.y));
                v *= Mathf.Min(sx, sy);
            }
            RectTransformUtility.ScreenPointToLocalPointInRectangle(root, c + v, null, out var lp);
            taxiMark.anchoredPosition = lp;
            taxiArrow.gameObject.SetActive(off);
            if (off) taxiArrow.localRotation = Quaternion.Euler(0, 0, Mathf.Atan2(v.y, v.x) * Mathf.Rad2Deg - 90);
        }

        public void AddPin(Vector3 world, Color c, string label = null)
        {
            var pin = SidUI.Icon(mapRT, SidUI.Circle, c, 16);
            mapPins.Add(((RectTransform)pin.transform, world));
        }

        sealed class ToastItem { public GameObject go; public string msg; public float until; }
        const int MaxToasts = 3, MaxQueuedToasts = 8;
        readonly List<ToastItem> toasts = new List<ToastItem>();
        readonly Queue<(string msg, Color? accent, float seconds)> toastQueue = new Queue<(string, Color?, float)>();

        /// <summary>Shows a notification in the top-centre stack. At most three show at once, each in its own layout
        /// slot (so none can cover another); further ones wait their turn instead of bumping unread messages. A message
        /// already on screen just has its time renewed, and every message stays up long enough to read.</summary>
        public void Toast(string msg, Color? accent = null, float seconds = 4f)
        {
            if (string.IsNullOrEmpty(msg) || OnTitle) return;        // the title screen shows no notifications
            seconds = Mathf.Max(seconds, Mathf.Min(10f, 2f + msg.Length * 0.045f));
            foreach (var t in toasts) if (t.go && t.msg == msg) { t.until = Mathf.Max(t.until, Time.unscaledTime + seconds); return; }
            foreach (var q in toastQueue) if (q.msg == msg) return;
            if (toasts.Count >= MaxToasts)
            {
                if (toastQueue.Count >= MaxQueuedToasts) toastQueue.Dequeue();
                toastQueue.Enqueue((msg, accent, seconds)); return;
            }
            ShowToast(msg, accent, seconds);
        }

        /// <summary>The title screen is up (not a town, not the transition into one).</summary>
        static bool OnTitle => SidGame.I && SidGame.I.Mode == SidGame.GameMode.Menu;

        /// <summary>Drops every notification on screen or waiting (the title is about to show: nothing from the town may follow).</summary>
        public void ClearToasts()
        {
            toastQueue.Clear();
            foreach (var t in toasts.ToArray()) { if (t.go) { t.go.SetActive(false); Destroy(t.go); } toasts.Remove(t); }
        }

        /// <summary>Moves the toast stack down by this many pixels (0 = default), clear of a card at the top of the screen.</summary>
        public void SetToastOffset(float down) { if (toastBox) toastBox.anchoredPosition = new Vector2(0, -30 - down); }

        void ShowToast(string msg, Color? accent, float seconds)
        {
            // the design's card: navy edge, Surface/Page face on its depth, Quicksand; the dot keeps the message's colour
            var face = SidDesign.Card(toastBox, "Toast");
            var card = face.parent.GetComponent<Image>();
            card.raycastTarget = false;                      // a message only: never between the pointer and the world
            var r = (RectTransform)card.transform; r.Size(0, 64);
            var dot = SidUI.Icon(face, SidUI.Circle, accent ?? SidUI.Sage, 20); ((RectTransform)dot.transform).At(new Vector2(0, 0.5f), new Vector2(22, 0), new Vector2(20, 20));
            var t = SidDesign.Label(face, msg, SidDesign.Type.LargeBodyBold, SidDesign.FontColor, TextAnchor.MiddleLeft); t.fontSize = Mathf.RoundToInt(22 * SidUI.Scale);
            ((RectTransform)t.transform).Place(Vector2.zero, Vector2.one, new Vector2(56, 0), new Vector2(-24, 0));
            // never wider than the screen on small windows
            float screen = SidUI.RootRT ? SidUI.RootRT.rect.width - 40 : 680;
            var le = card.gameObject.GetComponent<LayoutElement>();
            le.preferredWidth = Mathf.Min(Mathf.Clamp(110 + msg.Length * 12.5f, 260, 680), Mathf.Max(200, screen));
            float full = Mathf.Max(64, SidUI.TextHeight(t, le.preferredWidth - 82) + 24);
            var item = new ToastItem { go = card.gameObject, msg = msg, until = Time.unscaledTime + seconds };
            toasts.Add(item);
            StartCoroutine(Life(item, full));
            SidAudio.Play("ui_chime", 0.35f, true);
        }

        IEnumerator Life(ToastItem it, float full)
        {
            var g = it.go; var le = g.GetComponent<LayoutElement>(); var cg = g.AddComponent<CanvasGroup>(); cg.alpha = 0;
            void Height(float k) { le.minHeight = le.preferredHeight = full * k; }
            // open a slot first (the others slide over), then fade in
            for (float t = 0; t < 0.2f; t += Time.unscaledDeltaTime) { if (!g) { EndToast(it); yield break; } Height(t / 0.2f); yield return null; }
            for (float t = 0; t < 0.2f; t += Time.unscaledDeltaTime) { if (!g) { EndToast(it); yield break; } Height(1); cg.alpha = t / 0.2f; yield return null; }
            if (g) { Height(1); cg.alpha = 1; }
            while (g && Time.unscaledTime < it.until) yield return null;
            // fade out, then close the gap so the rest slide back into place
            for (float t = 0; t < 0.3f; t += Time.unscaledDeltaTime) { if (!g) { EndToast(it); yield break; } cg.alpha = 1 - t / 0.3f; yield return null; }
            for (float t = 0; t < 0.2f; t += Time.unscaledDeltaTime) { if (!g) { EndToast(it); yield break; } cg.alpha = 0; Height(1 - t / 0.2f); yield return null; }
            EndToast(it);
        }

        void EndToast(ToastItem it)
        {
            if (!toasts.Remove(it)) return;
            if (it.go) { it.go.SetActive(false); Destroy(it.go); }
            while (toastQueue.Count > 0 && toasts.Count < MaxToasts) { var q = toastQueue.Dequeue(); ShowToast(q.msg, q.accent, q.seconds); }
        }

        public void Bark(Transform who, string text, float seconds = 3.5f)
        {
            foreach (var b in barks) if (b.who == who && b.rt) Destroy(b.rt.gameObject);
            barks.RemoveAll(b => b.who == who || !b.rt);
            // a speech bubble like the location bubble: navy stroke, Surface/Page, Quicksand
            var card = SidDesign.Tip(barkLayer, "Bark");
            card.raycastTarget = false;                      // a speech bubble only: never between the pointer and the world
            var r = (RectTransform)card.transform; r.pivot = new Vector2(0.5f, 0); r.sizeDelta = new Vector2(Mathf.Clamp(text.Length * 12 + 50, 160, 420), text.Length > 34 ? 88 : 56);
            var t = SidDesign.Label(card.transform, text, SidDesign.Type.LargeBodyBold, SidDesign.FontColor, TextAnchor.MiddleCenter); t.fontSize = Mathf.RoundToInt(20 * SidUI.Scale);
            ((RectTransform)t.transform).Fill(12);
            r.sizeDelta = new Vector2(r.sizeDelta.x, Mathf.Max(56, SidUI.TextHeight(t, r.sizeDelta.x - 24) + 24));
            // its tail, pointing down at whoever speaks (a navy triangle with a paper one inside it, as the location bubble's)
            foreach (var (tint, w, h, y) in new[] { (SidPinUI.Ink, 24f, 14f, -12f), (SidPinUI.Paper, 18f, 10f, -8.5f) })
            {
                var tail = SidUI.Icon(r, SidDesign.BubbleTail, tint, w); tail.preserveAspect = false;
                tail.rectTransform.anchorMin = tail.rectTransform.anchorMax = new Vector2(0.5f, 0); tail.rectTransform.pivot = new Vector2(0.5f, 0);
                tail.rectTransform.sizeDelta = new Vector2(w, h); tail.rectTransform.anchoredPosition = new Vector2(0, y);
            }
            barks.Add((r, who, Time.time + seconds));
        }

        public IEnumerator Fade(float to, float seconds)
        {
            float from = fade.color.a;
            for (float t = 0; t < seconds; t += Time.unscaledDeltaTime) { var c = fade.color; c.a = Mathf.Lerp(from, to, t / seconds); fade.color = c; yield return null; }
            var cc = fade.color; cc.a = to; fade.color = cc;
        }

        /// <summary>Windows hide the HUD.  (The minimap is left to LateUpdate: it slides away and back like the design's HUD pieces.)</summary>
        /// <summary>The minimap's click: the Map screen, under the same rule as the M key (in town, playing, nothing else open).</summary>
        public void OpenMapFromMinimap()
        {
            var g = SidGame.I;
            if (!g || !g.Started || !g.CanUseGameplayInput || SidTutorial.Active || mapK < 0.5f) return;
            SidMapScreen.Open();
        }

        public void SetVisible(bool v)
        {
            if (!v && SidPauseBlur.Holding) return;      // (the pause menu takes the HUD away itself, once it is in the picture behind it)
            shown = v;
            foreach (Transform c in root) if (c != fade.transform && c != toastBox && c != mapRoot && (c != povBar || v || SnapMap)) c.gameObject.SetActive(v);
            // the minimap slides away for the phone (UpdateMinimap); a window, the pause menu or a scene covering the screen takes it at once
            if (!v && mapRoot && SnapMap) { mapK = 0; mapRoot.gameObject.SetActive(false); }
            DecorPanels();
        }
        static bool SnapMap
        {
            get
            {
                var mode = SidGame.I ? SidGame.I.Mode : SidGame.GameMode.Menu;
                return mode != SidGame.GameMode.Play && mode != SidGame.GameMode.Phone && mode != SidGame.GameMode.Overview;
            }
        }

        /// <summary>Decorating (its own header and tray), Summer's tour (except while the player walks a leg of it) and the drive's cinematic camera put the minimap away
        /// (LateUpdate); the quest card and the clock are the phone HUD's (SidPhoneScreen).</summary>
        void DecorPanels()
        {
            decorating = SidDecor.Active;
            tour = SidTutorial.HidesMinimap;
            cinematic = SidCamera.CinematicActive;
        }
        bool decorating, tour, cinematic;

        void LateUpdate()
        {
            var s = SidSave.State; var game = SidGame.I;
            var q = SidQuests.Current();      // (its text is on the phone HUD's quest card; its place is a pin on the minimap)
            if (cinematic != SidCamera.CinematicActive) DecorPanels();
            var tgt = SidPlayer.I ? SidPlayer.I.Target : null;
            bool pointing = SidPov.Click;
            bool showPrompt = tgt && game && game.Mode == SidGame.GameMode.Play && tgt != SidHouseSecurity.CurrentExit;
            if (pointing && tgt && (tgt.kind == SidKind.Mailbox || tgt.kind == SidKind.Vehicle))
                showPrompt &= SidPlayer.I.Click.Hover == tgt || (promptCard.gameObject.activeSelf && displayedTarget == tgt && SidPov.PointerOverUI);
            displayedTarget = showPrompt ? tgt : null;
            // swimming: no line of instructions (SH-053); the pill shows only beside your own boat ("Get in your boat")
            bool swimming = SidPlayer.I && SidPlayer.I.Swimming;
            bool boatBeside = swimming && SidPlayerBoat.Boardable(SidPlayer.I);
            SidDriveMenu.UpdateBar(root, shown && !cinematic);
            SidDriveMenu.UpdateStatus(root, shown);
            // (in a location's fixed view the hover bubble names what the pointer is on: the nearby-thing card would
            //  only repeat or contradict it, right over the front of the room)
            if (showPrompt && SidLocationView.On && pointing && SidPlayer.I && !SidPlayer.I.IsSeated && SidPlayer.I.Click.Hover) showPrompt = false;
            // (nor where the location pins say it: a thing with a pin of its own, or anything in a room or home with pins up;
            //  the pins are the new interface, and the card under them was the old one saying the same thing twice)
            if (showPrompt && pointing && SidLocationPins.Covers(tgt)) showPrompt = false;
            bool promptShown = showPrompt || (SidTaxi.Riding && game.Mode == SidGame.GameMode.Play) || (SidPlayer.I && (SidPlayer.I.IsSeated || boatBeside) && game.Mode == SidGame.GameMode.Play);
            promptCard.gameObject.SetActive(promptShown && !SidLocationPins.Open && !SidVehicle.Inside && !cinematic && !SidTutorial.Active);
            string keyText = "E";
            if (showPrompt) { prompt.text = tgt.Prompt; keyText = tgt.key; }
            else if (SidTaxi.RideText != null) { prompt.text = SidTaxi.RideText; keyText = SidTaxi.Stopping ? "" : "E"; }
            if (SidPlayer.I && SidPlayer.I.IsSeated) prompt.text = pointing ? "Stand up  ·  or click where to go" : "Stand up · E, G, Space or move";
            else if (boatBeside) { prompt.text = "Get in your boat"; keyText = "E"; }
            // "Go to Shore": there while you swim and gone the frame you are out (under the boat's pill when that shows)
            bool shore = shown && swimming && game && game.Mode == SidGame.GameMode.Play && !cinematic;
            if (shoreButton.gameObject.activeSelf != shore) shoreButton.gameObject.SetActive(shore);
            if (shore)
            {
                bool going = SidPlayer.I.Shore.Active;
                if (going != shoreGoing || shoreLabel.text.Length == 0) { shoreGoing = going; shoreLabel.text = going ? "Going to shore…" : "Go to Shore"; }
            }
            // point and click: the prompt itself is the button, and E still works (its keycap says so)
            SetPromptKey(keyText);
            if (promptCard.gameObject.activeSelf) PressPrompt();
            UpdatePointer(game);
            // (Town Overview always names its controls: it is used now and then, so they are easily forgotten)
            // (in the street the design's HUD has no line of help: Summer's tour teaches the controls)
            hint.gameObject.SetActive(!SidLocationPins.Open && game && game.Mode == SidGame.GameMode.Overview && !SidTutorial.Active);
            if (decorating != SidDecor.Active || tour != SidTutorial.HidesMinimap) DecorPanels();
            bool chip = shown && !decorating && !SidLocationView.On && SidHome.CanDecorateHere;
            if (decorChip.gameObject.activeSelf != chip) decorChip.gameObject.SetActive(chip);
            string beds = shown && !decorating ? SidNetPlayer.BedLine() : null;
            if (bedChip.gameObject.activeSelf != (beds != null)) bedChip.gameObject.SetActive(beds != null);
            // the chips stack under the quest card, and under the Mystery Club's card when it shows
            var club = SidMystery.HudCard;
            float top = club ? UnderQuest - club.rect.height - 14 : UnderQuest;
            if (chip) decorChip.anchoredPosition = new Vector2(Inset, top);
            if (beds != null)
            {
                bedText.text = beds;
                bedChip.anchoredPosition = new Vector2(Inset, chip ? top - 70 : top);      // under the Decorate chip when it shows
            }
            var cam = Camera.main;
            UpdateTaxiTracker(cam);
            for (int i = barks.Count - 1; i >= 0; i--)
            {
                var b = barks[i];
                if (!b.rt || !b.who || Time.time > b.until) { if (b.rt) Destroy(b.rt.gameObject); barks.RemoveAt(i); continue; }
                var sp = cam ? cam.WorldToScreenPoint(b.who.position + Vector3.up * 2.05f) : Vector3.zero;
                bool vis = sp.z > 0 && sp.z < 25;
                b.rt.gameObject.SetActive(vis);
                if (vis) { RectTransformUtility.ScreenPointToLocalPointInRectangle(barkLayer, sp, null, out var lp); b.rt.anchoredPosition = lp; b.rt.anchorMin = b.rt.anchorMax = new Vector2(0.5f, 0.5f); }
            }
            SidRoute.Tick();
            goalWhere = q.where;
            UpdateMinimap(cam);
        }

        /// <summary>The map scrolls under you and turns with the camera (or keeps north up); your arrow shows where
        /// you face and the cone where the camera looks; home, car, goal and destination stay on the rim.</summary>
        void UpdateMinimap(Camera cam)
        {
            // (not in a location's fixed view, nor anywhere inside a shop: the room fills the screen, and the street map has nothing to show in it)
            bool showMap = !SidTownOverview.Active && !cinematic && mapTex && SidPlayer.I && shown && SidSave.Settings.showMinimap && !decorating && !tour && !SidLocationView.On && !InLocal;
            // it leaves toward its corner (x -48, y +16, scale 0.94, fading: 0.18 s ease-in) and comes back from it, as the design's HUD does
            float dt = Time.unscaledDeltaTime;
            // a window, the pause menu or a scene taking over covers the screen at once: the map goes with it, no slide
            if (SidSave.Settings.reduceMotion || (SnapMap && !showMap)) mapK = showMap ? 1 : 0;
            else if (showMap) mapK = Mathf.Min(1, mapK + (1 - mapK) * (1 - Mathf.Exp(-14 * dt)) + 0.002f);
            else mapK = Mathf.Max(0, mapK - dt / 0.18f);
            bool live = mapK > 0.001f && mapTex && SidPlayer.I;
            if (mapRoot.gameObject.activeSelf != live) mapRoot.gameObject.SetActive(live);
            if (!live) return;
            float away = showMap ? 1 - mapK : 1 - mapK * mapK;
            mapRoot.anchoredPosition = new Vector2(Inset - 48 * away, 40 - 16 * away);
            mapRoot.localScale = Vector3.one * (0.94f + 0.06f * (1 - away));
            mapGroup.alpha = 1 - away;
            if (!activitiesPinned && SidWorld.I) PinActivities();
            var p = SidMapMarkers.LocalMapPoint() ?? SidPlayer.I.transform.position;
            SyncPlayerPins();
            var world = SidMapMarkers.World;
            mapScale = Mathf.Lerp(mapScale, SidVehicle.Inside || SidTaxi.Riding ? 1.35f : 1.7f, 1 - Mathf.Exp(-3 * Time.unscaledDeltaTime));
            mapRT.sizeDelta = new Vector2(world.width, world.height) * mapScale;
            mapRT.pivot = SidMapMarkers.UV(p);
            mapRT.anchoredPosition = Vector2.zero;
            float camYaw = cam ? cam.transform.eulerAngles.y : 0;
            float turn = SidSave.Settings.minimapNorthUp ? 0 : camYaw;
            var spin = Quaternion.Euler(0, 0, turn); var unspin = Quaternion.Euler(0, 0, -turn);
            mapRT.localRotation = spin;
            float facing = SidPlayer.I.transform.eulerAngles.y;      // the player rides along in the car
            youArrow.localRotation = Quaternion.Euler(0, 0, turn - facing);
            youCone.localRotation = Quaternion.Euler(0, 0, turn - camYaw);
            foreach (var (rt, wp) in mapPins)
            {
                if (!rt) continue;
                rt.anchorMin = rt.anchorMax = SidMapMarkers.UV(wp);
                rt.anchoredPosition = Vector2.zero; rt.localRotation = unspin;
            }
            foreach (var (rt, who) in livePins)
            {
                var t = who();
                rt.gameObject.SetActive(t);
                if (!t) continue;
                rt.anchorMin = rt.anchorMax = SidMapMarkers.UV(t.position);
                rt.anchoredPosition = Vector2.zero; rt.localRotation = unspin; rt.SetAsLastSibling();
            }
            if (Time.frameCount % 30 == 0) foreach (var (g, open) in activityPins) if (g) g.alpha = open() ? 1 : 0.45f;
            const float rim = MapSize / 2 - 24;      // inside the square frame
            float beat = SidSave.Settings.reduceMotion ? 1 : 1 + 0.08f * Mathf.Sin(Time.unscaledTime * 4);
            foreach (var e in edgePins)
            {
                var at = e.where();
                if (e.rt.gameObject.activeSelf != at.HasValue) e.rt.gameObject.SetActive(at.HasValue);
                if (!at.HasValue) continue;
                var flat = new Vector2(at.Value.x - p.x, at.Value.z - p.z);
                Vector2 off = spin * (flat * mapScale);
                float far = Mathf.Max(Mathf.Abs(off.x), Mathf.Abs(off.y));
                bool outside = far > rim;
                if (outside) off *= rim / far;
                e.rt.anchoredPosition = off;
                e.rt.localScale = Vector3.one * (e.pulse ? beat : 1);
                e.pointer.gameObject.SetActive(outside);
                var n = off.sqrMagnitude > 0.01f ? off.normalized : Vector2.up;
                if (outside) { e.pointer.anchoredPosition = n * (e.size * 0.5f + 4); e.pointer.localRotation = Quaternion.Euler(0, 0, Mathf.Atan2(n.y, n.x) * Mathf.Rad2Deg - 90); }
                if (e.distance)
                {
                    e.distance.gameObject.SetActive(outside);
                    if (outside) { e.distance.text = SidMapMarkers.Distance(flat.magnitude); e.distance.rectTransform.anchoredPosition = -n * (e.size * 0.5f + 11); }
                }
            }
            routeLine.Show(SidRoute.Current, SidRoute.Version);
            youMarker.SetAsLastSibling();
        }
    }
}
