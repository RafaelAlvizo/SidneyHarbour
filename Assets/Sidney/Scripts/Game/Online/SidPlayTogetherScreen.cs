using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UIElements;

namespace SidneyHarbor.Game
{
    /// <summary>Play Together (SH-044): the title's way into other people's towns, built with UI Toolkit from
    /// Resources/UI/PlayTogether/SidPlayTogether.uxml and .uss, the approved interactive prototype (Docs/PLAY_TOGETHER.md).  Four views
    /// share one document:
    /// <list type="bullet">
    /// <item><b>Play Together</b>: "Towns you can visit", one row per open town with Visit, a refresh button and Open Your Town; when
    /// no town is open, the lighthouse and a single Open Your Town;</item>
    /// <item><b>Your town is open!</b> (Open Your Town): Start Playing opens a public town and steps into it, Back returns;</item>
    /// <item><b>Heading to …</b> (Visit): shown while the game joins that town, with Cancel;</item>
    /// <item><b>How Play Together Works</b>: opened first from the title until Never Show Again (SidSettings.hidePlayTogetherIntro).</item>
    /// </list>
    /// Toasts at the top say what happened ("List updated.", why a visit didn't work); the key hints at the bottom name what the keys do.
    /// Arrows (and W / S / A / D, Tab) move the keyboard focus the way the prototype does (to the nearest button that way), Enter or Space
    /// picks, Esc (the game's one Esc route, SidWindows.Escape) closes, cancels or goes back.  The mouse hides the focus ring.
    /// SidOnline owns it (ShowLobby): it is a window on SidWindows' stack named "Modal Play Together", and every visit or opening goes
    /// through SidOnline (Visit, OpenYourTown, CancelAttempt) as before.</summary>
    public sealed class SidPlayTogetherScreen : MonoBehaviour
    {
        public enum View { Main, Opened, Going, Intro }

        public static SidPlayTogetherScreen Current { get; private set; }

        /// <summary>Audits: the towns to show instead of the real list (the prototype's Sunny Cove, Lighthouse Point, Blossom Bay...).</summary>
        internal static Func<IReadOnlyList<SidOnline.OpenTown>> TownsOverride;
        /// <summary>Audits: called before an action reaches online play ("visit:&lt;id&gt;", "start", "invite", "refresh"); true when the
        /// audit stood in for it, so nothing connects.</summary>
        internal static Func<string, bool> ActionOverride;

        // the prototype's timings (styles.css / script.js)
        const float LayerTime = 0.24f, RiseTime = 0.30f, RiseDelay = 0.06f, ToastTime = 0.20f, SpinTime = 0.70f, MinRefresh = 0.75f, BobTime = 1.6f;
        // line heights of wrapped text: 1.34 x 28.8 (body), 1.15 x 64 (dialog titles), 1.3 x 32 (the intro's lede)
        const string ListTag = "<line-height=39px>", TitleTag = "<line-height=74px>", LedeTag = "<line-height=42px>";
        public const string TextUpdated = "List updated.", TextStillEmpty = "Still no towns open. You can open yours.",
            TextNeverAgain = "Okay, we won't show this screen again.", TextOneMoment = "Just a moment, please…";

        static PanelSettings panelSettings;
        static Texture2D vignette;

        sealed class Layer
        {
            public VisualElement el, card;
            public bool open, dialog;
            public float t, openedAt = -10;
            public (VisualElement e, float delay)[] rise;
            public bool rising;
        }

        UIDocument doc;
        bool introFirst, bound, keyboard, hidden;
        int openedFrame;
        View view = View.Main;
        string focus, mainMemory, hovered;
        VisualElement root, listArea, empty, toast, goingIcon, refreshIcon, refreshEmptyIcon;
        ScrollView townsView;
        Label note, toastText, promptBack;
        Layer main, opened, going, intro;
        readonly Dictionary<string, Button> buttons = new Dictionary<string, Button>();
        readonly Dictionary<string, SidOnline.OpenTown> rowTowns = new Dictionary<string, SidOnline.OpenTown>();
        readonly List<string> rowIds = new List<string>();
        readonly List<(string text, SidOnline.Problem why)> early = new List<(string, SidOnline.Problem)>();
        string shownRows; float nextRows; bool showingEmpty;
        // refresh: the button spins and the list dims until a new answer is in (at least MinRefresh)
        bool refreshing; int refreshFrom; float refreshStart;
        // the visit or opening under way, started here (pendingSince) or elsewhere (a friend's Join), and one cancelled but still winding down
        float pendingSince = -1; bool opening, windingDown;
        float toastAt = -10, toastUntil = -10, toastT;
        Func<bool> escape;
        static bool Reduce => SidSave.Settings != null && SidSave.Settings.reduceMotion;

        // ------------------------------------------------------------ creation
        /// <summary>Build Play Together under <paramref name="parent"/> (SidUI.RootRT).  <paramref name="intro"/>: open on "How Play
        /// Together Works".</summary>
        public static SidPlayTogetherScreen Create(Transform parent, bool intro)
        {
            var go = new GameObject("Modal Play Together");
            go.SetActive(false);
            go.transform.SetParent(parent, false);
            var asset = Resources.Load<VisualTreeAsset>("UI/PlayTogether/SidPlayTogether");
            if (!asset) Debug.LogError("play together: Resources/UI/PlayTogether/SidPlayTogether.uxml is missing");
            var doc = go.AddComponent<UIDocument>();
            doc.panelSettings = Settings();
            doc.visualTreeAsset = asset;
            var screen = go.AddComponent<SidPlayTogetherScreen>();
            screen.doc = doc; screen.introFirst = intro; screen.openedFrame = Time.frameCount;
            screen.view = intro ? View.Intro : View.Main;
            go.SetActive(true);
            return screen;
        }

        /// <summary>1920 x 1080 reference, drawn above the uGUI canvas (10) so it covers the painted title backdrop, below Settings (20)
        /// and the tutorial card (40).  Scaled like the prototype's stage: the whole 1920 x 1080 design always fits (Expand), so a window
        /// shorter than 16:9 (a maximized 1920 x 991 one) still has 1080 units of height and the cards stay clear of the key hints.</summary>
        internal static PanelSettings Settings()
        {
            if (panelSettings) return panelSettings;
            panelSettings = ScriptableObject.CreateInstance<PanelSettings>();
            panelSettings.name = "Play Together panel settings";
            panelSettings.hideFlags = HideFlags.HideAndDontSave;
            panelSettings.scaleMode = PanelScaleMode.ScaleWithScreenSize;
            panelSettings.referenceResolution = new Vector2Int(1920, 1080);
            panelSettings.screenMatchMode = PanelScreenMatchMode.Expand;
            panelSettings.sortingOrder = 15;
            panelSettings.themeStyleSheet = Resources.Load<ThemeStyleSheet>("UI/PlayTogether/SidPlayTogetherTheme");
            return panelSettings;
        }
        internal static PanelSettings PanelSettingsForAudit => Settings();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { panelSettings = null; Current = null; TownsOverride = null; ActionOverride = null; }

        // ------------------------------------------------------------ binding
        void OnEnable()
        {
            Current = this; bound = false;
            escape = () =>
            {
                if (!SidWindows.IsTop(gameObject)) return false;
                Back(); return true;
            };
            SidGame.EscapeHandlers.Add(escape);
            SidOnline.Notice += OnNotice;
            TryBind();
        }

        void OnDisable()
        {
            if (Current == this) Current = null;
            if (escape != null) SidGame.EscapeHandlers.Remove(escape);
            SidOnline.Notice -= OnNotice;
            bound = false; buttons.Clear(); rowTowns.Clear(); rowIds.Clear(); shownRows = null;
        }

        void TryBind()
        {
            root = doc ? doc.rootVisualElement?.Q("pt-root") : null;
            if (root == null) return;
            bound = true;
            buttons.Clear();

            main = new Layer { el = root.Q("pt-main"), card = root.Q("pt-main-card") };
            main.rise = new[] { (root.Q("pt-close"), 0f), (root.Q("pt-main-head"), 0f), (root.Q("pt-list-area"), RiseDelay), (root.Q("pt-empty"), RiseDelay) };
            intro = new Layer { el = root.Q("pt-intro"), card = root.Q("pt-intro-card") };
            intro.rise = new[] { (root.Q("pt-intro-close"), 0f), (root.Q("pt-intro-head"), 0f), (root.Q("pt-intro-rows"), RiseDelay), (root.Q("pt-intro-btns"), 0f) };
            opened = new Layer { el = root.Q("pt-opened"), card = root.Q("pt-opened-card"), dialog = true };
            going = new Layer { el = root.Q("pt-going"), card = root.Q("pt-going-card"), dialog = true };
            // The cards scale in every frame as they open.  Without this hint, Unity's renderer asserts ("Assertion failed", no
            // stack, one per town row) the first time the rows draw inside the clipped list while the card is still scaled.
            foreach (var l in new[] { main, intro, opened, going })
                if (l.card != null) l.card.usageHints |= UsageHints.DynamicTransform;

            listArea = root.Q("pt-list-area"); empty = root.Q("pt-empty");
            townsView = root.Q<ScrollView>("pt-towns");
            townsView.verticalScrollerVisibility = ScrollerVisibility.Hidden;
            townsView.horizontalScrollerVisibility = ScrollerVisibility.Hidden;
            townsView.touchScrollBehavior = ScrollView.TouchScrollBehavior.Clamped;
            note = root.Q<Label>("pt-note");
            toast = root.Q("pt-toast"); toastText = root.Q<Label>("pt-toast-text");
            promptBack = root.Q<Label>("pt-prompt-back");
            goingIcon = root.Q("pt-going-icon");

            Dress("close", "pt-close", null, "pt-icon--x");
            refreshIcon = Dress("refresh", "pt-refresh", null, "pt-icon--refresh");
            Dress("open-mine", "pt-open-mine", "Open Your Town", "pt-icon--house");
            Dress("empty-open", "pt-empty-open", "Open Your Town", "pt-icon--house");
            refreshEmptyIcon = Dress("refresh-empty", "pt-refresh-empty", null, "pt-icon--refresh");
            Dress("start", "pt-start", "Start Playing", null);
            Dress("opened-back", "pt-opened-back", "Back", null);
            Dress("opened-close", "pt-opened-close", null, "pt-icon--x");
            Dress("cancel", "pt-cancel", "Cancel", null);
            Dress("intro-never", "pt-intro-never", "Never Show Again", null);
            Dress("intro-ok", "pt-intro-ok", "Got It", null);
            Dress("intro-close", "pt-intro-close", null, "pt-icon--x");

            // clicking the shade beside a dialog goes back, as Esc does
            root.Q("pt-opened-scrim").RegisterCallback<PointerDownEvent>(_ => { if (view == View.Opened) Back(); });
            root.Q("pt-going-scrim").RegisterCallback<PointerDownEvent>(_ => { if (view == View.Going) Back(); });
            // moving the mouse hands the focus to the pointer: the ring goes
            root.RegisterCallback<PointerMoveEvent>(e =>
            {
                if (e.deltaPosition.sqrMagnitude < 0.25f || !keyboard) return;
                keyboard = false; Rings();
            }, TrickleDown.TrickleDown);

            var rows = root.Q("pt-intro-rows").Children().ToList();
            for (int i = 0; i < rows.Count; i++) rows[i].EnableInClassList("pt-i-row--first", i == 0);
            Wrap("pt-intro-lede", LedeTag); Wrap("pt-intro-p1", ListTag); Wrap("pt-intro-p2", ListTag); Wrap("pt-intro-p3", ListTag);
            Wrap("pt-opened-title", TitleTag); Wrap("pt-opened-body", ListTag); Wrap("pt-going-body", ListTag);
            root.Q("pt-vignette").style.backgroundImage = new StyleBackground(Vignette());

            shownRows = null; Rows(true);
            Show(view, null);
            foreach (var (text, why) in early) OnNotice(text, why);
            early.Clear();
        }

        /// <summary>Give a .pt-btn its insides (focus ring, lip, face with the bottom shade, icon, label) and its click.</summary>
        VisualElement Dress(string id, string name, string label, string icon) => Dress(id, root.Q<Button>(name), label, icon);

        VisualElement Dress(string id, Button b, string label, string icon)
        {
            if (b == null) { Debug.LogError("play together: no button for " + id); return null; }
            b.text = ""; b.focusable = false;
            b.Clear();
            b.Add(Part("pt-btn__ring")); b.Add(Part("pt-btn__outline")); b.Add(Part("pt-btn__lip"));
            var face = Part("pt-btn__face"); b.Add(face);
            face.Add(Part("pt-btn__dots"));
            face.Add(Part("pt-btn__shade"));
            VisualElement ic = null;
            if (icon != null) { ic = Part("pt-btn__icon"); ic.AddToClassList(icon); face.Add(ic); }
            if (label != null) { var l = new Label(label) { name = name + "-label", pickingMode = PickingMode.Ignore, enableRichText = false }; l.AddToClassList("pt-btn__label"); face.Add(l); }
            b.clicked += () => { SidAudio.Click(); keyboard = false; Activate(id); };
            b.RegisterCallback<PointerEnterEvent>(_ =>
            {
                if (!Shown(id)) return;
                focus = id; if (view == View.Main) mainMemory = id;
                if (hovered != id) { hovered = id; SidAudio.Hover(); }
                Rings();
            });
            b.RegisterCallback<PointerLeaveEvent>(_ => { if (hovered == id) hovered = null; });
            buttons[id] = b;
            return ic;
        }

        static VisualElement Part(string cls) { var e = new VisualElement { pickingMode = PickingMode.Ignore }; e.AddToClassList(cls); return e; }

        void Wrap(string name, string tag) { var l = root.Q<Label>(name); if (l != null && !l.text.StartsWith(tag)) l.text = tag + l.text; }

        /// <summary>The prototype's .bg-tint: transparent in the middle, navy towards the edges (ellipse at centre, from 45 %).  Alpha is a
        /// little higher than its 0.26 because UI blends in linear light here.</summary>
        static Texture2D Vignette()
        {
            if (vignette) return vignette;
            const int W = 128, H = 72;
            vignette = new Texture2D(W, H, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, name = "Play Together vignette", hideFlags = HideFlags.HideAndDontSave };
            var px = new Color32[W * H];
            for (int y = 0; y < H; y++)
                for (int x = 0; x < W; x++)
                {
                    float dx = (x + 0.5f) / W - 0.5f, dy = (y + 0.5f) / H - 0.5f;
                    float d = Mathf.Sqrt(dx * dx * 4 + dy * dy * 4) / Mathf.Sqrt(2);          // 1 at the corners (farthest-corner ellipse)
                    float a = 0.34f * Mathf.Clamp01((d - 0.45f) / 0.55f);
                    px[y * W + x] = new Color32(46, 69, 99, (byte)Mathf.RoundToInt(a * 255));
                }
            vignette.SetPixels32(px); vignette.Apply();
            return vignette;
        }

        // ------------------------------------------------------------ frame
        void Update()
        {
            if (!bound) { TryBind(); if (!bound) return; }
            // another window on top of this one (rare: a confirmation) hides it; it comes back when that closes
            bool top = SidWindows.IsTop(gameObject);
            if (top == hidden) { hidden = !top; root.style.display = top ? DisplayStyle.Flex : DisplayStyle.None; }
            float now = Time.unscaledTime, dt = Mathf.Min(0.05f, Time.unscaledDeltaTime);
            Animate(main, now, dt); Animate(intro, now, dt); Animate(opened, now, dt); Animate(going, now, dt);
            Rows(false);
            Refreshing(now);
            Outcome(now);
            Toasting(now, dt);
            Bob(now);
            if (!top || Time.frameCount == openedFrame) return;
            Keys();
        }

        void Keys()
        {
            bool shift = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
            if (Input.GetKeyDown(KeyCode.UpArrow) || Input.GetKeyDown(KeyCode.W) || (Input.GetKeyDown(KeyCode.Tab) && shift)) Move(0, -1);
            else if (Input.GetKeyDown(KeyCode.DownArrow) || Input.GetKeyDown(KeyCode.S) || (Input.GetKeyDown(KeyCode.Tab) && !shift)) Move(0, 1);
            else if (Input.GetKeyDown(KeyCode.LeftArrow) || Input.GetKeyDown(KeyCode.A)) Move(-1, 0);
            else if (Input.GetKeyDown(KeyCode.RightArrow) || Input.GetKeyDown(KeyCode.D)) Move(1, 0);
            else if (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter) || Input.GetKeyDown(KeyCode.Space)) Enter();
        }

        // ------------------------------------------------------------ views
        /// <summary>Change view; the focus goes to <paramref name="focusOn"/> or the view's default button (the first Visit, Start Playing,
        /// Cancel, Got It).  Play Together stays up under its dialogs, as in the prototype.</summary>
        void Show(View v, string focusOn)
        {
            if (view == View.Main && v != View.Main && focus != null && Shown(focus)) mainMemory = focus;
            view = v;
            Open(main, v != View.Intro); Open(intro, v == View.Intro);
            Open(opened, v == View.Opened); Open(going, v == View.Going);
            if (v != View.Opened) opening = false;
            StartButton();
            focus = focusOn != null && Shown(focusOn) ? focusOn : DefaultFocus();
            if (promptBack != null) promptBack.text = v == View.Going ? "Cancel" : v == View.Opened ? "Back" : "Close";
            Rings();
        }

        void Open(Layer l, bool on)
        {
            if (l == null || l.open == on) return;
            l.open = on;
            if (on && l.t <= 0) { l.openedAt = Time.unscaledTime; l.rising = l.rise != null && !Reduce ; }
        }

        string DefaultFocus()
        {
            switch (view)
            {
                case View.Opened: return "start";
                case View.Going: return "cancel";
                case View.Intro: return "intro-ok";
                default:
                    if (mainMemory != null && Shown(mainMemory)) return mainMemory;
                    if (showingEmpty) return "empty-open";
                    var first = rowIds.FirstOrDefault(id => Shown(id));
                    return first ?? "open-mine";
            }
        }

        /// <summary>The buttons of the current view, in reading order (the prototype's DOM order, its tie-break).</summary>
        List<string> NavList()
        {
            IEnumerable<string> ids;
            switch (view)
            {
                case View.Opened: ids = new[] { "opened-close", "start", "opened-back" }; break;
                case View.Going: ids = new[] { "cancel" }; break;
                case View.Intro: ids = new[] { "intro-close", "intro-never", "intro-ok" }; break;
                default: ids = showingEmpty ? new[] { "close", "refresh-empty", "empty-open" } : new[] { "close", "refresh" }.Concat(rowIds).Concat(new[] { "open-mine" }); break;
            }
            return ids.Where(Shown).ToList();
        }

        bool Shown(string id)
        {
            if (!bound || id == null || !buttons.TryGetValue(id, out var b) || b == null || !b.enabledInHierarchy) return false;
            // what the view offers (a view that is still fading in counts: its buttons answer from the first frame)
            return NavIds().Contains(id);
        }

        IEnumerable<string> NavIds()
        {
            switch (view)
            {
                case View.Opened: return new[] { "opened-close", "start", "opened-back" };
                case View.Going: return new[] { "cancel" };
                case View.Intro: return new[] { "intro-close", "intro-never", "intro-ok" };
                default: return showingEmpty ? new[] { "close", "refresh-empty", "empty-open" } : new[] { "close", "refresh", "open-mine" }.Concat(rowIds);
            }
        }

        void Rings()
        {
            if (!bound) return;
            foreach (var p in buttons) p.Value?.EnableInClassList("is-focused", keyboard && p.Key == focus && Shown(p.Key));
        }

        /// <summary>Arrow keys: to the nearest button that way (the prototype's move(): distance along the way, plus 2.2 x the distance
        /// across, plus a small tie-break by reading order); Up / Down wrap round when nothing is further that way.</summary>
        void Move(int dx, int dy)
        {
            var list = NavList();
            if (list.Count == 0) return;
            keyboard = true;
            if (focus == null || !list.Contains(focus)) { focus = DefaultFocus(); Rings(); return; }
            Vector2 C(string id) => buttons[id].worldBound.center;
            var a = C(focus);
            string best = null; float bs = float.MaxValue;
            for (int i = 0; i < list.Count; i++)
            {
                var id = list[i]; if (id == focus) continue;
                var b = C(id);
                float ddx = b.x - a.x, ddy = b.y - a.y;
                float along = dx != 0 ? ddx * dx : ddy * dy, cross = dx != 0 ? Mathf.Abs(ddy) : Mathf.Abs(ddx);
                if (along <= 4) continue;
                float score = along + cross * 2.2f + i * 2;
                if (score < bs - 0.01f) { bs = score; best = id; }
            }
            if (best == null && dy != 0)
            {
                best = list.Where(id => id != focus).OrderByDescending(id => C(id).y * -dy).ThenBy(id => list.IndexOf(id)).FirstOrDefault();
                if (best != null && Mathf.Abs(C(best).y - a.y) < 4) best = null;
            }
            if (best != null)
            {
                focus = best; if (view == View.Main) mainMemory = best;
                SidAudio.Hover();
                if (rowIds.Contains(best)) townsView.ScrollTo(buttons[best].parent);
            }
            Rings();
        }

        void Enter()
        {
            keyboard = true;
            if (focus == null || !Shown(focus)) { focus = DefaultFocus(); Rings(); return; }
            SidAudio.Click();
            Activate(focus);
            Rings();
        }

        // ------------------------------------------------------------ actions
        /// <summary>A button was picked (clicked, or Enter on the focused one).</summary>
        void Activate(string id)
        {
            if (!Shown(id)) return;
            if (view == View.Main) { focus = id; mainMemory = id; }        // a dialog it opens comes back to it
            if (id.StartsWith("visit:")) { Visit(id); return; }
            switch (id)
            {
                case "close": case "intro-close": Close(); break;
                case "refresh": case "refresh-empty": StartRefresh(); break;
                case "open-mine": case "empty-open": mainMemory = id; Show(View.Opened, "start"); break;
                case "start":
                    if (opening) return;
                    if (SidOnline.Busy) { Toast(TextOneMoment); return; }
                    opening = true; pendingSince = Time.unscaledTime; StartButton();
                    if (Net("start")) { pendingSince = -1; return; }
                    SidOnline.OpenYourTown();
                    break;
                case "opened-back": case "opened-close":
                    if (opening) { SidOnline.CancelAttempt(); windingDown = SidOnline.Busy; }
                    pendingSince = -1; Show(View.Main, mainMemory);
                    break;
                case "cancel":
                    SidOnline.CancelAttempt(); windingDown = SidOnline.Busy || SidInvites.AcceptingFrom != null;
                    pendingSince = -1; Show(View.Main, mainMemory);
                    break;
                case "invite":
                {
                    var inv = Invitation();
                    if (inv == null) return;
                    if (SidOnline.Busy || SidInvites.AcceptingFrom != null) { Toast(TextOneMoment); return; }
                    mainMemory = id; Going(SidInvites.SenderName(inv) + "'s town");
                    if (Net("invite")) { pendingSince = -1; return; }
                    SidInviteView.Accept(inv);
                    break;
                }
                case "intro-ok": Show(View.Main, null); break;
                case "intro-never":
                    SidSave.Settings.hidePlayTogetherIntro = true;
                    SidSave.SaveSettings();
                    Show(View.Main, null);
                    Toast(TextNeverAgain);
                    break;
            }
        }

        void Visit(string id)
        {
            if (!rowTowns.TryGetValue(id, out var town) || !town.canVisit) return;
            if (SidOnline.Busy) { Toast(TextOneMoment); return; }
            mainMemory = id; Going(town.name);
            if (Net(id)) { pendingSince = -1; return; }
            SidOnline.Visit(town.id, town.name);
        }

        void Going(string where)
        {
            var title = root.Q<Label>("pt-going-title");
            if (title != null) title.text = TitleTag + "Heading to " + (where ?? "the town").Replace("<", "‹") + "…";
            pendingSince = Time.unscaledTime; windingDown = false;
            Show(View.Going, "cancel");
        }

        bool Net(string what) { try { return ActionOverride != null && ActionOverride(what); } catch (Exception e) { Debug.LogException(e); return false; } }

        /// <summary>Start Playing while the town opens: "Opening your town…", not pressable again.</summary>
        void StartButton()
        {
            if (!bound || !buttons.TryGetValue("start", out var b) || b == null) return;
            var l = b.Q<Label>("pt-start-label");
            if (l != null) l.text = opening ? "Opening your town…" : "Start Playing";
            b.SetEnabled(!opening);
        }

        /// <summary>Esc: Play Together and its "How it works" page close; a dialog goes back (Heading to … cancels the visit).</summary>
        public void Back()
        {
            switch (view)
            {
                case View.Going: Activate("cancel"); break;
                case View.Opened: Activate("opened-back"); break;
                default: Close(); break;
            }
        }

        void Close()
        {
            if (opening || view == View.Going) SidOnline.CancelAttempt();
            if (SidWindows.IsTracked(gameObject)) { if (SidWindows.IsTop(gameObject)) SidWindows.CloseTop(); }
            else Destroy(gameObject);
        }

        /// <summary>The newest invitation from a friend, shown as the first row (Visit accepts it).</summary>
        static SidInvites.Invite Invitation()
        {
            try { return SidInvites.Incoming.FirstOrDefault(); } catch { return null; }
        }

        // ------------------------------------------------------------ the list
        /// <summary>Draw the towns (and an invitation) when they change; switch between the list, "Looking for open towns…" and the
        /// empty state.  Rows are only rebuilt when something they show changed, so a click never lands on a row being replaced.</summary>
        void Rows(bool force)
        {
            if (!force && Time.unscaledTime < nextRows) return;
            nextRows = Time.unscaledTime + 0.2f;
            var towns = TownsOverride != null ? TownsOverride() ?? new List<SidOnline.OpenTown>() : SidOnline.OpenTowns;
            bool known = TownsOverride != null || SidOnline.TownsKnown;
            string problem = TownsOverride != null ? null : SidOnline.TownsProblem;
            var inv = TownsOverride != null ? null : Invitation();
            string sig = known + "|" + problem + "|" + (inv != null ? inv.id + "/" + inv.players + "/" + inv.capacity : "") + "|"
                + string.Join(",", towns.Select(t => t.id + "/" + t.name + "/" + t.here + "/" + t.max + "/" + t.canVisit));
            if (!force && sig == shownRows) return;
            shownRows = sig;

            var dropped = new HashSet<string>(rowIds);
            foreach (var id in rowIds) buttons.Remove(id);
            rowIds.Clear(); rowTowns.Clear();
            townsView.Clear();
            var names = towns.GroupBy(t => t.name).Where(g => g.Count() > 1).Select(g => g.Key).ToHashSet();
            if (inv != null)
                Row("invite", SidInvites.SenderName(inv) + "'s town", null, "Invited you", true);
            foreach (var t in towns)
            {
                string id = "visit:" + t.id;
                rowTowns[id] = t;
                Row(id, t.name, names.Contains(t.name) ? "#" + SidOnline.ShortTag(t.id) : null, t.max > 0 ? t.here + " of " + t.max + " people" : "", t.canVisit);
            }
            bool rows = rowIds.Count > 0;
            showingEmpty = known && !rows;
            listArea.style.display = showingEmpty ? DisplayStyle.None : DisplayStyle.Flex;
            empty.style.display = showingEmpty ? DisplayStyle.Flex : DisplayStyle.None;
            townsView.style.display = rows ? DisplayStyle.Flex : DisplayStyle.None;
            note.style.display = rows ? DisplayStyle.None : DisplayStyle.Flex;
            note.text = problem != null ? "Couldn't look for towns just now. Please try again in a moment." : "Looking for open towns…";
            // a focused row that went away hands the focus on
            if (focus != null && (dropped.Contains(focus) && !rowIds.Contains(focus) || !NavIds().Contains(focus)) && view == View.Main)
                focus = DefaultFocus();
            Rings();
        }

        void Row(string id, string name, string tag, string people, bool can)
        {
            var row = new VisualElement { name = "pt-row-" + rowIds.Count };
            row.AddToClassList("pt-town");
            if (rowIds.Count == 0) row.AddToClassList("pt-town--first");
            var n = new Label(name) { pickingMode = PickingMode.Ignore, enableRichText = false };
            n.AddToClassList("pt-text"); n.AddToClassList("pt-t-name");
            row.Add(n);
            if (tag != null) { var tg = new Label(tag) { pickingMode = PickingMode.Ignore, enableRichText = false }; tg.AddToClassList("pt-text"); tg.AddToClassList("pt-t-tag"); row.Add(tg); }
            var p = new Label(people) { pickingMode = PickingMode.Ignore, enableRichText = false };
            p.AddToClassList("pt-text"); p.AddToClassList("pt-t-ppl");
            row.Add(p);
            var b = new Button { name = "pt-" + id.Replace(':', '-') };
            b.AddToClassList("pt-btn"); b.AddToClassList("pt-btn--visit");
            if (can) b.AddToClassList("pt-btn--primary");
            row.Add(b);
            townsView.Add(row);
            Dress(id, b, can ? "Visit" : "Full", null);
            b.SetEnabled(can);
            rowIds.Add(id);
        }

        void StartRefresh()
        {
            if (refreshing) return;
            refreshing = spinning = true; refreshStart = turnStart = Time.unscaledTime; refreshFrom = SidOnline.TownsVersion;
            townsView.AddToClassList("is-loading");
            if (!Net("refresh")) SidOnline.RefreshTowns();
        }
        bool spinning; float turnStart;

        /// <summary>The refresh in progress, as the prototype: the arrow makes one 0.7 s turn (another while the answer is still on its
        /// way), the rows dim, and after at least 0.75 s a toast says what came back.</summary>
        void Refreshing(float now)
        {
            float spin = 0;
            if (refreshing)
            {
                float since = now - refreshStart;
                bool answered = TownsOverride != null || SidOnline.TownsVersion != refreshFrom || since > 20;
                if (spinning && now - turnStart >= SpinTime) { if (answered) spinning = false; else turnStart += SpinTime; }
                if (spinning && !Reduce) spin = 360f * Ease((now - turnStart) / SpinTime);
                if (answered && (!spinning || Reduce) && since >= (Reduce ? 0.2f : MinRefresh))
                {
                    refreshing = spinning = false;
                    townsView.RemoveFromClassList("is-loading");
                    Rows(true);
                    Toast(TownsOverride == null && SidOnline.TownsProblem != null ? "Couldn't look for towns just now. Please try again in a moment."
                        : showingEmpty ? TextStillEmpty : TextUpdated);
                }
            }
            var r = new StyleRotate(new Rotate(new Angle(spin, AngleUnit.Degree)));
            if (refreshIcon != null) refreshIcon.style.rotate = r;
            if (refreshEmptyIcon != null) refreshEmptyIcon.style.rotate = r;
        }

        // ------------------------------------------------------------ outcomes
        /// <summary>Follow the visit or opening under way: a visit started elsewhere (a friend's Join on the title) shows "Heading to …"
        /// too; one that ended without a town goes back to the list (its toast comes from SidOnline.Notice).  Arriving in a town closes
        /// Play Together (SidOnline.Began).</summary>
        void Outcome(float now)
        {
            bool active = SidOnline.Busy || SidInvites.AcceptingFrom != null;
            if (windingDown && !active) windingDown = false;
            if (view == View.Main && pendingSince < 0 && active && !windingDown)
            {
                var accepting = SidInvites.AcceptingFrom;
                string where = SidOnline.Heading;
                if (where == null && accepting != null)
                {
                    var inv = SidInvites.Incoming.FirstOrDefault(i => i.from == accepting);
                    where = inv != null ? SidInvites.SenderName(inv) + "'s town" : null;
                }
                Going(where ?? "your friend's town");
            }
            if (pendingSince < 0 || now - pendingSince < 0.5f) return;
            if (active || SidOnline.InSession || (SidGame.I && SidGame.I.Starting)) return;
            pendingSince = -1;
            if (view == View.Going) Show(View.Main, mainMemory);
            else if (view == View.Opened && opening) { opening = false; StartButton(); Rings(); }
        }

        void OnNotice(string message, SidOnline.Problem why)
        {
            if (!bound) { early.Add((message, why)); return; }
            if (why == SidOnline.Problem.None && (view == View.Going || opening)) return;      // progress, not news
            if (why != SidOnline.Problem.None)
            {
                pendingSince = -1;
                if (view == View.Going) Show(View.Main, mainMemory);
                else if (view == View.Opened && opening) { opening = false; StartButton(); Rings(); }
            }
            Toast(Friendly(message, why));
        }

        /// <summary>What went wrong, in the screen's own plain words (no versions, codes or services).</summary>
        public static string Friendly(string message, SidOnline.Problem why)
        {
            var m = (message ?? "").Trim();
            bool Says(string s) => m.IndexOf(s, StringComparison.OrdinalIgnoreCase) >= 0;
            switch (why)
            {
                case SidOnline.Problem.Full: return "That town is full right now. Please choose another one.";
                case SidOnline.Problem.Version: return "That town is on a different version of the game. Please update to visit it.";
                case SidOnline.Problem.Busy: return "Too many tries in a row. Wait a few seconds, then try again.";
                case SidOnline.Problem.Private: return "That town isn't open to visitors.";
                case SidOnline.Problem.Offline: return Says("just closed") ? "That town just closed. Please choose another one." : "Couldn't connect. Check your internet, then try again.";
                case SidOnline.Problem.Closed: return Says("invit") || Says("Your time in that town ended") ? m : "That town has closed. Please choose another one.";
                case SidOnline.Problem.None: return m;
                default: return Says("Something went wrong") || Says("Exception") ? "Something went wrong. Please try again." : m;
            }
        }

        // ------------------------------------------------------------ toast
        /// <summary>A note at the top of the screen for a couple of seconds (longer ones stay a little longer).</summary>
        public void Toast(string text)
        {
            if (string.IsNullOrEmpty(text) || toastText == null) return;
            toastText.text = text;
            toastAt = Time.unscaledTime;
            toastUntil = toastAt + Mathf.Clamp(1.4f + text.Length * 0.045f, 2.2f, 7f);
        }

        void Toasting(float now, float dt)
        {
            if (toast == null) return;
            float target = now < toastUntil ? 1 : 0;
            toastT = Mathf.MoveTowards(toastT, target, Reduce ? 1 : dt / ToastTime);
            float e = 1 - (1 - toastT) * (1 - toastT);                    // ease-out
            toast.style.opacity = e;
            toast.style.translate = new StyleTranslate(new Translate(0, -14 * (1 - e)));
        }

        // ------------------------------------------------------------ motion
        /// <summary>A layer fading in (or out) over 240 ms with the prototype's curve: Play Together and How it works rise 18 px and grow
        /// from 98.5 %, a dialog card rises 16 px from 96 %; on opening, the card's parts rise 12 px one after another (300 ms).</summary>
        /// <summary>How far to raise a centred card so that it and its lip end at least 12 px above the key hints (the explainer, 930 high,
        /// would otherwise touch them, as it does in the prototype); never above 12 px from the top.  0 for cards that fit.</summary>
        float ClearOfHints(VisualElement card)
        {
            var bar = root.Q("pt-prompts");
            float H = root.layout.height, h = card.layout.height;
            if (bar == null || float.IsNaN(H) || float.IsNaN(h) || h <= 0 || H <= 0) return 0;
            float barTop = bar.worldBound.yMin - root.worldBound.yMin;
            if (float.IsNaN(barTop) || barTop <= 0) return 0;
            float over = (H + h) / 2 + 6.4f + 12 - barTop;
            return Mathf.Clamp(over, 0, Mathf.Max(0, (H - h) / 2 - 12));
        }

        void Animate(Layer l, float now, float dt)
        {
            if (l == null || l.el == null) return;
            float target = l.open ? 1 : 0;
            if (l.t != target) l.t = Mathf.MoveTowards(l.t, target, Reduce ? 1 : dt / LayerTime);
            bool shown = l.open || l.t > 0;
            l.el.style.display = shown ? DisplayStyle.Flex : DisplayStyle.None;
            if (!shown) return;
            float e = Ease(l.t);
            l.el.style.opacity = e;
            float lift = l.dialog ? 16 : 18, from = l.dialog ? 0.96f : 0.985f;
            l.card.style.translate = new StyleTranslate(new Translate(0, lift * (1 - e) - ClearOfHints(l.card)));
            float s = from + (1 - from) * e;
            l.card.style.scale = new StyleScale(new Scale(new Vector2(s, s)));
            if (!l.rising) return;
            bool done = true;
            foreach (var (part, delay) in l.rise)
            {
                if (part == null) continue;
                float p = Mathf.Clamp01((now - l.openedAt - delay) / RiseTime);
                if (p < 1) done = false;
                float k = Ease(p);
                part.style.opacity = k;
                part.style.translate = new StyleTranslate(new Translate(0, 12 * (1 - k)));
            }
            if (done)
            {
                l.rising = false;
                foreach (var (part, _) in l.rise) if (part != null) { part.style.opacity = StyleKeyword.Null; part.style.translate = StyleKeyword.Null; }
            }
        }

        /// <summary>The boat in "Heading to …" rocks gently (1.6 s, ±4°, 6 px).</summary>
        void Bob(float now)
        {
            if (goingIcon == null) return;
            if (view != View.Going || Reduce) { goingIcon.style.translate = StyleKeyword.Null; goingIcon.style.rotate = StyleKeyword.Null; return; }
            float p = (now % BobTime) / BobTime, s = 0.5f - 0.5f * Mathf.Cos(p * Mathf.PI * 2);
            goingIcon.style.translate = new StyleTranslate(new Translate(0, 2 - 6 * s));
            goingIcon.style.rotate = new StyleRotate(new Rotate(new Angle(-4 + 8 * s, AngleUnit.Degree)));
        }

        /// <summary>cubic-bezier(.2, .7, .2, 1), the prototype's --ease.</summary>
        static float Ease(float x)
        {
            x = Mathf.Clamp01(x);
            if (x <= 0 || x >= 1) return x;
            const float x1 = 0.2f, y1 = 0.7f, x2 = 0.2f, y2 = 1f;
            float t = x;
            for (int i = 0; i < 8; i++)
            {
                float u = 1 - t;
                float bx = 3 * u * u * t * x1 + 3 * u * t * t * x2 + t * t * t - x;
                float d = 3 * u * u * x1 + 6 * u * t * (x2 - x1) + 3 * t * t * (1 - x2);
                if (Mathf.Abs(d) < 1e-5f) break;
                t = Mathf.Clamp01(t - bx / d);
            }
            float w = 1 - t;
            return 3 * w * w * t * y1 + 3 * w * t * t * y2 + t * t * t;
        }

        // ------------------------------------------------------------ for audits and other code
        public View CurrentView => view;
        public string Focused => focus;
        public bool FocusRingShown => keyboard;
        public bool Ready => bound;
        public bool EmptyShown => showingEmpty;
        public bool Opening => opening;
        public bool Has(string id) => Shown(id);
        public IReadOnlyList<string> RowIds => rowIds;
        public VisualElement Element(string name) => root?.Q(name);
        public Button ButtonOf(string id) => buttons.TryGetValue(id, out var b) ? b : null;
        /// <summary>The toast's text while it is up (null when none is).</summary>
        public string ToastText => Time.unscaledTime < toastUntil ? toastText?.text : null;
        /// <summary>A label's text without its line-height tag.</summary>
        public string TextOf(string name)
        {
            var t = root?.Q<Label>(name)?.text;
            if (t == null) return null;
            foreach (var tag in new[] { ListTag, TitleTag, LedeTag }) t = t.Replace(tag, "");
            return t;
        }

        /// <summary>Pick a button of the open screen as a click would ("close", "refresh", "visit:&lt;id&gt;", "invite", "open-mine",
        /// "empty-open", "start", "opened-back", "cancel", "intro-ok", "intro-never", ...).  False when it isn't shown.</summary>
        public static bool Press(string id)
        {
            var s = Current;
            if (!s || !s.Shown(id)) return false;
            s.keyboard = false;
            s.Activate(id);
            return true;
        }
        /// <summary>Audits: the keys without a keyboard (dx, dy: an arrow; 0, 0: Enter).</summary>
        internal void KeyForAudit(int dx, int dy) { if (dx == 0 && dy == 0) Enter(); else Move(dx, dy); }
        internal void PointerForAudit() { keyboard = false; Rings(); }
        /// <summary>Audits: draw the rows again now (after changing <see cref="TownsOverride"/>).</summary>
        internal void RedrawForAudit() { if (bound) Rows(true); }
    }
}
