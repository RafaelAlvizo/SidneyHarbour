using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;

namespace SidneyHarbor.Game
{
    /// <summary>The wardrobe (Update 2.0): every look in SidCharacterCatalog as portrait tiles under group tabs,
    /// tried on by the real player in the world — the camera turns to face them beside the panel — then kept
    /// with "Wear this look" or undone with Cancel / Esc.  Opened from the cottage dresser, Coastal Threads
    /// and the phone's Actions.  One window on the SidWindows stack (Window mode freezes the player);
    /// portraits load in the background and their sprites are destroyed when it closes.</summary>
    public class SidWardrobe : MonoBehaviour, IDragHandler
    {
        public static SidWardrobe Current { get; private set; }
        public static bool IsOpen => Current;

        const string All = "All";
        const float Fov = 34f, CamHeight = 1.05f, LookHeight = 0.7f;
        static readonly int CamMask = ~((1 << 2) | (1 << 4) | (1 << 8));     // the follow camera's mask
        static readonly Vector3[] corners = new Vector3[4];
        static readonly Color PortraitBackdrop = SidUI.Hex("#E9DFCB");      // the studio backdrop of every portrait

        class Tile
        {
            public SidCharacterCatalog.Entry e;
            public Button button; public Image face; public Outline ring;
            public Image portrait; public GameObject monogram, badge;
        }

        string worn, selected, group = All;
        bool confirmed, closing, restoreFirstPerson, loading;
        int request, openFrame;
        float baseYaw, faceYaw, turn, camDist = 3.1f, pop = 1;
        Vector3 anchor, camDir;
        RectTransform panel, caption; ScrollRect scroll;
        Text nameT, detailT, captionT; GameObject wearingBadge; Button wearButton;
        readonly List<Tile> tiles = new List<Tile>();
        readonly Dictionary<string, Button> tabs = new Dictionary<string, Button>();
        readonly List<Sprite> madeSprites = new List<Sprite>();

        // ------------------------------------------------------------ opening
        public static void Open(string place = null)
        {
            if (SidHouseSecurity.Gate(SidHouseAction.Closet, () => Open(place))) return;
            var pl = SidPlayer.I; var g = SidGame.I;
            if (!pl || !g || Current || !SidUI.RootRT) return;
            if (pl.Swimming || pl.InVehicle || pl.RidingIn) { SidHUD.I?.Toast("Find a dry spot on solid ground to change clothes.", SidUI.Sea, 3); return; }
            var go = new GameObject("Wardrobe", typeof(RectTransform));
            go.transform.SetParent(SidUI.RootRT, false);
            go.AddComponent<SidWardrobe>().Build(place);
        }

        void Build(string place)
        {
            Current = this; openFrame = Time.frameCount;
            var pl = SidPlayer.I;
            worn = selected = string.IsNullOrEmpty(pl.ModelId) ? SidLooks.DefaultModel : pl.ModelId;
            if (!SidCharacterCatalog.IsWearable(worn)) worn = selected = SidLooks.DefaultModel;
            anchor = pl.transform.position; baseYaw = pl.transform.eulerAngles.y;
            camDir = CameraDirection(pl);
            faceYaw = pl.IsSeated ? baseYaw : Quaternion.LookRotation(camDir).eulerAngles.y;
            if (!pl.IsSeated) pl.transform.rotation = Quaternion.Euler(0, faceYaw, 0);
            // first person hides the body; the camera shows it again in third person (it is restored on close)
            var cam = SidCamera.I;
            if (cam && cam.firstPerson) { restoreFirstPerson = true; cam.firstPerson = false; }

            var root = (RectTransform)transform; root.Fill();
            var catcher = gameObject.AddComponent<Image>(); catcher.color = new Color(1, 1, 1, 0);   // drag anywhere off the panel to turn
            BuildPanel(place);
            SidWindows.Push(gameObject, Closed);
            SidGame.I.SetMode(SidGame.GameMode.Window);
            SidGame.OnModeChanged += ModeChanged;
            StartCoroutine(LoadPortraits());
            SidAudio.Play("ui_open", 0.5f, true);
        }

        /// <summary>Where the camera can stand to look at the player: behind them first (at the dresser the room is
        /// at their back), then round the sides.  A seated player is filmed from the front of the seat.</summary>
        Vector3 CameraDirection(SidPlayer pl)
        {
            var fwd = pl.transform.forward; fwd.y = 0; if (fwd.sqrMagnitude < 0.01f) fwd = Vector3.forward; fwd.Normalize();
            var from = pl.transform.position + Vector3.up * CamHeight;
            float want = camDist + 0.35f;
            if (pl.IsSeated) { camDist = Mathf.Clamp(Clearance(from, fwd, want, pl.transform) - 0.35f, 1.7f, camDist); return fwd; }
            Vector3 best = -fwd; float bestClear = -1;
            foreach (float a in new[] { 180f, 150f, 210f, 120f, 240f, 90f, 270f, 30f, 330f, 0f })
            {
                var d = Quaternion.Euler(0, a, 0) * fwd;
                float clear = Clearance(from, d, want, pl.transform);
                if (clear >= want - 0.01f) return d;
                if (clear > bestClear) { bestClear = clear; best = d; }
            }
            camDist = Mathf.Clamp(bestClear - 0.35f, 1.7f, camDist);
            return best;
        }
        static float Clearance(Vector3 from, Vector3 dir, float max, Transform self)
        {
            float clear = max;
            foreach (var h in Physics.SphereCastAll(from, 0.25f, dir, max, CamMask, QueryTriggerInteraction.Ignore))
                if (!h.transform.IsChildOf(self) && h.distance < clear) clear = h.distance;
            return clear;
        }

        // ------------------------------------------------------------ the panel
        void BuildPanel(string place)
        {
            var card = SidUI.Panel(transform, SidUI.Paper, SidUI.RoundLg, "Card", true);
            panel = ((RectTransform)card.transform).At(new Vector2(0, 0.5f), new Vector2(40, 0), new Vector2(960, 1000));
            var fit = card.gameObject.AddComponent<SidScreenFit>(); fit.designSize = panel.sizeDelta; fit.Refresh();
            var title = SidUI.Label(panel, "Wardrobe", 46, SidUI.Title, SidUI.Ink, TextAnchor.UpperLeft, "Title");
            var sub = SidUI.Label(panel, string.IsNullOrEmpty(place) ? "Who would you like to be today? Try on any look; nothing changes until you choose it." : place,
                22, SidUI.Body, SidUI.InkSoft, TextAnchor.UpperLeft, "Subtitle");
            var x = SidUI.CloseButton(panel, SidWindows.CloseTop);
            ((RectTransform)x.transform).At(new Vector2(1, 1), new Vector2(-28, -28), new Vector2(56, 56));
            // everything under the heading; SidModalLayout measures the wrapped title and subtitle (larger text sizes too)
            var body = SidUI.New("Body", panel); body.Place(Vector2.zero, Vector2.one, new Vector2(40, 28), new Vector2(-48, -170));
            var layout = card.gameObject.AddComponent<SidModalLayout>(); layout.title = title; layout.subtitle = sub; layout.body = body; layout.Refresh();

            // group tabs
            var tabRow = SidUI.HStack(body, 10, 0, TextAnchor.MiddleLeft);
            tabRow.Place(new Vector2(0, 1), Vector2.one, new Vector2(4, -56), Vector2.zero);
            var wearable = SidCharacterCatalog.Wearable;
            AddTab(tabRow, All, wearable.Count);
            foreach (var g in SidCharacterCatalog.Groups) AddTab(tabRow, g, wearable.FindAll(e => e.group == g).Count);

            // the tiles
            var view = SidUI.Scroll(body, out var content);
            view.Place(Vector2.zero, Vector2.one, new Vector2(0, 220), new Vector2(0, -70));
            scroll = view.GetComponent<ScrollRect>();
            var grid = content.gameObject.AddComponent<GridLayoutGroup>();
            grid.cellSize = new Vector2(196, 236); grid.spacing = new Vector2(16, 16); grid.padding = new RectOffset(4, 18, 6, 10);
            grid.constraint = GridLayoutGroup.Constraint.FixedColumnCount; grid.constraintCount = 4;
            SidUI.Fit(content);
            Scrollbar(view);
            foreach (var e in wearable) tiles.Add(MakeTile(content, e));

            // the chosen look, and the footer
            var strip = SidUI.Panel(body, SidUI.PaperDark, SidUI.RoundLg, "Chosen");
            ((RectTransform)strip.transform).Place(Vector2.zero, new Vector2(1, 0), new Vector2(0, 86), new Vector2(0, 208));
            nameT = SidUI.Label(strip.transform, "", 34, SidUI.Title, SidUI.Ink, TextAnchor.UpperLeft, "Name");
            nameT.rectTransform.Place(new Vector2(0, 1), Vector2.one, new Vector2(26, -56), new Vector2(-190, -10));
            nameT.resizeTextForBestFit = true; nameT.resizeTextMinSize = 20; nameT.resizeTextMaxSize = nameT.fontSize;
            var badge = SidUI.Panel(strip.transform, SidUI.Sage, SidUI.Pill, "Wearing");
            ((RectTransform)badge.transform).At(new Vector2(1, 1), new Vector2(-20, -14), new Vector2(150, 38));
            var bt = SidUI.Label(badge.transform, "Wearing now", 17, SidUI.Heavy, Color.white, TextAnchor.MiddleCenter); bt.rectTransform.Fill();
            wearingBadge = badge.gameObject;
            detailT = SidUI.Label(strip.transform, "", 21, SidUI.Body, SidUI.InkSoft, TextAnchor.UpperLeft, "Detail");
            detailT.rectTransform.Place(Vector2.zero, Vector2.one, new Vector2(28, 6), new Vector2(-24, -56));
            detailT.resizeTextForBestFit = true; detailT.resizeTextMinSize = 14; detailT.resizeTextMaxSize = detailT.fontSize;
            detailT.verticalOverflow = VerticalWrapMode.Truncate;
            var foot = SidUI.New("Footer", body); foot.Place(Vector2.zero, new Vector2(1, 0), Vector2.zero, new Vector2(0, 72));
            SidUI.Footer(foot, "Cancel", SidWindows.CloseTop, "Wear this look", Wear, out wearButton);

            // under the player: what you're looking at and how to turn round
            caption = SidUI.Panel(transform, new Color(1, 0.985f, 0.955f, 0.92f), SidUI.Pill, "Preview caption", true).rectTransform;
            caption.At(new Vector2(0.5f, 0), new Vector2(0, 44), new Vector2(560, 58));
            captionT = SidUI.Label(caption, "", 21, SidUI.Bold, SidUI.Ink, TextAnchor.MiddleCenter); captionT.rectTransform.Fill(12);
            captionT.resizeTextForBestFit = true; captionT.resizeTextMinSize = 14; captionT.resizeTextMaxSize = captionT.fontSize;

            SetGroup(All);
            Refresh();
        }

        void AddTab(Transform row, string g, int count)
        {
            string label = g == SidCharacterCatalog.Explorers ? g : g + "  " + count;
            var b = SidUI.Button(row, label, () => SetGroup(g), SidUI.Style.Secondary, 21, Mathf.Max(120, label.Length * 13 + 44), 54);
            b.GetComponent<LayoutElement>().minWidth = 96;     // a future extra group squeezes the row (labels shrink to fit) instead of spilling out
            tabs[g] = b;
        }

        Tile MakeTile(Transform parent, SidCharacterCatalog.Entry e)
        {
            var t = new Tile { e = e };
            t.button = SidUI.Button(parent, "", () => Select(e.id), SidUI.Style.Tile);
            t.button.name = "Look " + e.id;
            t.face = (Image)t.button.targetGraphic;
            t.ring = t.face.GetComponent<Outline>(); if (!t.ring) t.ring = t.face.gameObject.AddComponent<Outline>();
            // a round medallion: the square studio portrait is clipped to the disc (its backdrop is the disc's colour)
            var frame = SidUI.Panel(t.face.transform, PortraitBackdrop, SidUI.Circle, "Frame");
            ((RectTransform)frame.transform).At(new Vector2(0.5f, 1), new Vector2(0, -16), new Vector2(150, 150));
            frame.raycastTarget = false;
            frame.gameObject.AddComponent<Mask>().showMaskGraphic = true;
            t.monogram = SidUI.Monogram(frame.transform, e.displayName, 138, SidUI.SoftTint(e.id)).gameObject;
            ((RectTransform)t.monogram.transform).At(new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(138, 138));
            t.portrait = SidUI.Icon(frame.transform, null, Color.white, 150);
            ((RectTransform)t.portrait.transform).Fill();
            t.portrait.enabled = false;
            var rim = SidUI.Icon(t.face.transform, SidUI.Ring, new Color(1, 1, 1, 0.9f), 156);
            ((RectTransform)rim.transform).At(new Vector2(0.5f, 1), new Vector2(0, -13), new Vector2(156, 156));
            var n = SidUI.Label(t.face.transform, e.displayName, 22, SidUI.Bold, SidUI.Ink, TextAnchor.MiddleCenter, "Name");
            n.rectTransform.Place(Vector2.zero, new Vector2(1, 0), new Vector2(8, 12), new Vector2(-8, 66));
            n.resizeTextForBestFit = true; n.resizeTextMinSize = 15; n.resizeTextMaxSize = n.fontSize;
            var badge = SidUI.Panel(t.face.transform, SidUI.Sage, SidUI.Pill, "Wearing");
            ((RectTransform)badge.transform).At(new Vector2(1, 1), new Vector2(-8, -8), new Vector2(92, 30));
            var bt = SidUI.Label(badge.transform, "Wearing", 15, SidUI.Heavy, Color.white, TextAnchor.MiddleCenter); bt.rectTransform.Fill();
            t.badge = badge.gameObject;
            return t;
        }

        void Scrollbar(RectTransform view)
        {
            var track = SidUI.Panel(view, SidUI.PaperDark, SidUI.Pill, "Scrollbar");
            ((RectTransform)track.transform).Place(new Vector2(1, 0), Vector2.one, new Vector2(-10, 6), new Vector2(-2, -6));
            var slide = SidUI.New("Sliding area", track.transform); slide.Fill(1);
            var handle = SidUI.Panel(slide, SidUI.SageDark, SidUI.Pill, "Thumb"); ((RectTransform)handle.transform).Fill();
            var bar = track.gameObject.AddComponent<UnityEngine.UI.Scrollbar>();
            bar.handleRect = (RectTransform)handle.transform; bar.targetGraphic = handle; bar.direction = UnityEngine.UI.Scrollbar.Direction.BottomToTop;
            scroll.verticalScrollbar = bar; scroll.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.AutoHide;
        }

        /// <summary>Portraits arrive one by one in the background, the visible group first; the monogram shows until then.</summary>
        IEnumerator LoadPortraits()
        {
            var order = new List<Tile>(tiles);
            order.Sort((a, b) => (a.button.gameObject.activeSelf ? 0 : 1).CompareTo(b.button.gameObject.activeSelf ? 0 : 1));
            foreach (var t in order)
            {
                if (string.IsNullOrEmpty(t.e.portrait)) continue;
                var rq = Resources.LoadAsync<Texture2D>(t.e.portrait);
                yield return rq;
                if (closing) yield break;
                if (!(rq.asset is Texture2D tex) || !t.portrait) continue;
                var s = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f));
                madeSprites.Add(s);
                t.portrait.sprite = s; t.portrait.enabled = true; t.monogram.SetActive(false);
            }
        }

        // ------------------------------------------------------------ choosing
        void SetGroup(string g)
        {
            group = g;
            foreach (var t in tiles) t.button.gameObject.SetActive(g == All || t.e.group == g);
            foreach (var pair in tabs)
            {
                bool on = pair.Key == g;
                pair.Value.targetGraphic.color = on ? SidUI.SageDark : SidUI.Cream;
                pair.Value.GetComponentInChildren<Text>().color = on ? Color.white : SidUI.Ink;
            }
            if (scroll) scroll.verticalNormalizedPosition = 1;
        }

        void Select(string id)
        {
            if (closing || string.IsNullOrEmpty(id)) return;
            selected = id;
            Refresh();
            StartCoroutine(TryOn(id, ++request));
        }

        IEnumerator TryOn(string id, int r)
        {
            var rq = SidCharacterCatalog.Preload(id);       // load in the background so the switch doesn't hitch
            if (rq != null && !rq.isDone) { loading = true; Refresh(); yield return rq; }
            if (r != request) yield break;                  // a newer choice took over
            loading = false;
            var pl = SidPlayer.I;
            if (closing || !pl) yield break;
            if (pl.ModelId != id)
            {
                if (pl.body) pl.body.transform.localScale = Vector3.one;      // only the newest body is ever mid-"ta-da"
                if (pl.SetModel(id, false)) { pop = 0; SidAudio.Play("fabric", 0.55f, true); }
                else
                {
                    SidAudio.Play("ui_error", 0.5f, true);
                    SidHUD.I?.Toast("That look doesn't quite fit right now.", SidUI.Coral, 3);
                    selected = pl.ModelId;
                }
            }
            Refresh();
        }

        void Wear()
        {
            if (SidHouseSecurity.Gate(SidHouseAction.Closet, Wear)) return;
            var pl = SidPlayer.I;
            if (closing || !pl || loading) return;                 // still trying it on: the next click keeps it
            string id = selected;
            if (id != worn)
            {
                if (!pl.SetModel(id, true)) { SidHUD.I?.Toast("That look doesn't quite fit right now.", SidUI.Coral, 3); return; }
                worn = id;
                var e = SidCharacterCatalog.Find(id);
                SidHUD.I?.Toast(id == SidLooks.DefaultModel ? "Back in your explorer's hoodie. Lovely!" : "Looking lovely! You're dressed as " + (e != null ? e.displayName : "someone new") + " today.", SidUI.Sage, 4);
                SidAudio.Play("success", 0.5f, true);
            }
            confirmed = true;
            SidWindows.CloseTop();
        }

        void Refresh()
        {
            foreach (var t in tiles)
            {
                bool sel = t.e.id == selected;
                t.face.color = sel ? SidUI.Hex("#E3F0DC") : SidUI.Cream;
                t.ring.effectColor = sel ? SidUI.SageDark : new Color(0.42f, 0.36f, 0.3f, 0.12f);
                t.ring.effectDistance = sel ? new Vector2(3, -3) : new Vector2(1.5f, -1.5f);
                t.badge.SetActive(t.e.id == worn);
            }
            var e = SidCharacterCatalog.Find(selected);
            if (e == null) return;
            nameT.text = e.displayName;
            detailT.text = Detail(e);
            wearingBadge.SetActive(selected == worn);
            wearButton.interactable = !loading && selected != worn;
            SidUI.SetLabel(wearButton, loading ? "Trying it on…" : selected == worn ? "You're wearing this" : "Wear this look");
            captionT.text = (selected == worn ? "Wearing " : "Trying on ") + e.displayName + (SidPlayer.I && SidPlayer.I.IsSeated ? "" : "   ·   drag, or A / D, to turn");
        }

        static string Detail(SidCharacterCatalog.Entry e)
        {
            if (e.id == SidLooks.DefaultModel) return SidLooks.Heroes[0].blurb;
            if (e.group == SidCharacterCatalog.Neighbours)
                return (string.IsNullOrEmpty(e.fullName) || e.fullName == e.displayName ? "" : e.fullName + "  ·  ") + e.role + "\nYour neighbour will be tickled to see you in their look.";
            return string.IsNullOrEmpty(e.role) ? e.group : e.role;
        }

        // ------------------------------------------------------------ every frame
        void Update()
        {
            if (closing) return;
            var pl = SidPlayer.I; if (!pl) return;
            if (!pl.IsSeated)
            {
                float steer = (Input.GetKey(KeyCode.D) || Input.GetKey(KeyCode.RightArrow) ? 1 : 0) - (Input.GetKey(KeyCode.A) || Input.GetKey(KeyCode.LeftArrow) ? 1 : 0);
                turn += steer * 140f * Time.unscaledDeltaTime;
                pl.transform.rotation = Quaternion.Euler(0, faceYaw + turn, 0);
            }
            if (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter)) Wear();
            // a little "ta-da" as the new look appears
            if (pop < 1 && pl.body)
            {
                pop = Mathf.MoveTowards(pop, 1, Time.unscaledDeltaTime / 0.22f);
                float k = 1 - (1 - pop) * (1 - pop);
                pl.body.transform.localScale = Vector3.one * Mathf.Lerp(0.9f, 1f, k);
            }
            if (Time.frameCount > openFrame) UpdateShot();   // one follow frame first, so leaving first person un-hides the body
        }

        public void OnDrag(PointerEventData e)
        {
            if (closing || !SidPlayer.I || SidPlayer.I.IsSeated) return;
            turn -= e.delta.x * 0.35f;
        }

        /// <summary>Film the player from the chosen side, aimed so they stand in the middle of the screen space the panel
        /// leaves free (the aim shifts, the camera spot stays where the clearance test put it).</summary>
        void UpdateShot()
        {
            var cam = SidCamera.I; if (!cam || !panel) return;
            panel.GetWorldCorners(corners);                     // overlay canvas: screen pixels
            float free = Mathf.Clamp01(corners[2].x / Mathf.Max(1, Screen.width));
            float aspect = cam.cam ? cam.cam.aspect : 16f / 9f;
            // a closer camera (a small room) widens a little so the whole body, feet to hair, stays in frame
            float fov = Mathf.Clamp(2f * Mathf.Atan(0.78f / camDist) * Mathf.Rad2Deg, Fov, 60f);
            float halfW = Mathf.Tan(fov * 0.5f * Mathf.Deg2Rad) * camDist * aspect;
            var left = Vector3.Cross(Vector3.up, camDir);       // the camera's screen-left
            var pos = anchor + camDir * camDist + Vector3.up * CamHeight;
            var look = anchor + Vector3.up * LookHeight + left * (halfW * free);
            cam.Shot(pos, look, fov);
            if (caption && SidUI.RootRT)
            {
                float w = SidUI.RootRT.rect.width;
                caption.anchoredPosition = new Vector2(free * 0.5f * w, 44);
                caption.sizeDelta = new Vector2(Mathf.Clamp((1 - free) * w - 60, 240, 560), 58);
            }
        }

        // ------------------------------------------------------------ closing
        /// <summary>SidWindows closes us (Cancel, the cross, Esc, Wear): undo a try-on unless it was kept.</summary>
        void Closed()
        {
            if (closing) return;
            closing = true;
            var pl = SidPlayer.I;
            if (pl)
            {
                if (!confirmed && pl.ModelId != worn) pl.SetModel(worn, false);
                if (pl.body) pl.body.transform.localScale = Vector3.one;
                if (!pl.IsSeated) pl.transform.rotation = Quaternion.Euler(0, baseYaw, 0);
            }
            if (restoreFirstPerson && SidCamera.I) SidCamera.I.firstPerson = true;
            Cleanup();
        }

        void ModeChanged(SidGame.GameMode from, SidGame.GameMode to)
        {
            // something else took over (a cutscene, passing out): put everything back and go
            if (closing || to == SidGame.GameMode.Window) return;
            Closed();
            Destroy(gameObject);
        }

        void Cleanup()
        {
            SidGame.OnModeChanged -= ModeChanged;
            StopAllCoroutines(); loading = false;
            foreach (var t in tiles) if (t.portrait) t.portrait.sprite = null;
            foreach (var s in madeSprites) if (s) DestroyImmediate(s);
            madeSprites.Clear();
            if (Current == this) Current = null;
            // the portraits and the looks tried on but not kept, once this window and those bodies are really gone
            if (SidGame.I && SidGame.I.isActiveAndEnabled) SidGame.I.StartCoroutine(UnloadSoon());
        }
        static IEnumerator UnloadSoon() { yield return null; Resources.UnloadUnusedAssets(); }

        void OnDestroy() { if (!closing) { closing = true; Cleanup(); } }

        // ------------------------------------------------------------ automated test hooks
        public static bool TestOpen() { Open(); return IsOpen; }
        /// <summary>Try a look on right away (no background load).</summary>
        public static bool TestTryOn(string id)
        {
            var w = Current; if (!w || !SidPlayer.I) return false;
            w.request++; w.loading = false;                    // cancels a try-on still loading
            w.selected = id; bool ok = SidPlayer.I.SetModel(id, false); if (!ok) w.selected = SidPlayer.I.ModelId;
            w.Refresh(); return ok;
        }
        public static void TestConfirm() { if (Current) Current.Wear(); }
        public static void TestCancel() { if (Current) SidWindows.CloseTop(); }
        public static string Previewing => Current ? Current.selected : null;
        public static int TileCount => Current ? Current.tiles.Count : 0;
    }
}
