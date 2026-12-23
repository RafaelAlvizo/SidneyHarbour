using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UIElements;
using static SidneyHarbor.Game.SidPhoneKit;

namespace SidneyHarbor.Game
{
    /// <summary>The pause menu (Esc in town, or the HUD's Menu tile), in Day's design (SH-073; Docs/PAUSE_MENU.md): cream cards built from
    /// the phone's components (SidPhoneKit, SidPhone.uss) and laid out by Resources/UI/Pause/SidPause.uss.  Three views share one document:
    /// <list type="bullet">
    /// <item><b>Paused Game</b>: Back to Game, Unstuck Me (and, in the tutorial, Restart tour / Leave the tutorial), Settings and Exit Game;</item>
    /// <item><b>Go back to your house?</b> (Unstuck Me): Go home / Stay here;</item>
    /// <item><b>Leave Sidney Harbour</b> (Exit Game): Back to Title / Exit Game.</item>
    /// </list>
    /// The pill in the corner ("Close ESC", "Back to menu ESC") and a click beside the card do what Esc does.
    /// Up / Down (and Left / Right, Tab, W / S) move the keyboard focus, Enter or Space picks, Esc (the game's one Esc route, through
    /// SidMenu.Back) resumes or cancels a dialog.  The focus ring is shown once the keyboard is used; moving the mouse hands over to the
    /// buttons' own hover and pressed looks.  SidMenu owns it: it is the "Modal Paused" surface and decides what every button does.</summary>
    public sealed class SidPauseScreen : MonoBehaviour
    {
        public enum View { Main, GoHome, Leave }

        /// <summary>What the menu says: filled in by SidMenu for where you are (your house, cottage, Bevan Avenue, the tutorial).</summary>
        public sealed class Content
        {
            public bool tutorial;
            public string unstuckWhere = "Back to Home";
            public string goHomeTitle = "Go back to your house?";
            public string goHomeBody = "You'll appear at your front door.";
            public string goHomeButton = "Go home";
        }

        public sealed class Actions { public Action resume, unstuck, settings, backToTitle, exitGame, skipStep, leaveTutorial; }

        public static SidPauseScreen Current { get; private set; }

        // the order the keyboard walks each view in (Up / Down), as the eye reads them; "close" is the pill in the corner
        static readonly string[] MainOrder = { "resume", "unstuck", "skip-step", "leave-tutorial", "settings", "exit", "close" };
        static readonly string[] HomeOrder = { "go-home", "stay", "close" };
        static readonly string[] LeaveOrder = { "back-to-title", "exit-game", "close" };
        static readonly string[] TutorialOnly = { "skip-step", "leave-tutorial" };

        static PanelSettings panelSettings;
        UIDocument doc;
        Content content;
        Actions actions;
        View view = View.Main;
        string focus = "resume";
        bool keyboard, bound, entered;
        int openedFrame;
        VisualElement root, scrim, cornerBox;
        Alt corner;
        SidPhoneMotion motion = new SidPhoneMotion();
        readonly Dictionary<string, VisualElement> buttons = new Dictionary<string, VisualElement>();
        readonly Dictionary<View, VisualElement> stages = new Dictionary<View, VisualElement>();

        // ------------------------------------------------------------ creation
        /// <summary>Build the menu under <paramref name="parent"/> (a GameObject named "Modal Paused").</summary>
        public static SidPauseScreen Create(Transform parent, Content content, Actions actions)
        {
            var go = new GameObject("Modal Paused");
            go.SetActive(false);
            go.transform.SetParent(parent, false);
            var doc = go.AddComponent<UIDocument>();
            doc.panelSettings = Settings();
            var screen = go.AddComponent<SidPauseScreen>();
            screen.doc = doc; screen.content = content ?? new Content(); screen.actions = actions ?? new Actions();
            screen.openedFrame = Time.frameCount;
            go.SetActive(true);
            return screen;
        }

        /// <summary>1920 x 1080 reference, scaled like the HUD it covers.  Sorted above the uGUI canvas (10) so it covers the HUD's toasts, below
        /// the Settings screen (20) it opens and the tutorial card (40), which explains it during the tutorial.</summary>
        internal static PanelSettings Settings()
        {
            if (panelSettings) return panelSettings;
            panelSettings = ScriptableObject.CreateInstance<PanelSettings>();
            panelSettings.name = "Pause menu panel settings";
            panelSettings.hideFlags = HideFlags.HideAndDontSave;
            panelSettings.scaleMode = PanelScaleMode.ScaleWithScreenSize;
            panelSettings.referenceResolution = new Vector2Int(1920, 1080);
            panelSettings.screenMatchMode = PanelScreenMatchMode.Expand;
            panelSettings.sortingOrder = 15;
            panelSettings.themeStyleSheet = Resources.Load<ThemeStyleSheet>("UI/Pause/SidPauseTheme");
            return panelSettings;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { panelSettings = null; Current = null; }

        // ------------------------------------------------------------ binding (again each time the menu comes back from Settings or a window:
        // a UIDocument rebuilds its tree when it is enabled, so the view and the focus are kept here)
        void OnEnable() { Current = this; bound = false; TryBind(); }
        void OnDisable()
        {
            if (Current == this) Current = null;
            bound = false; buttons.Clear(); stages.Clear(); motion.Clear();
        }

        void TryBind()
        {
            var host = doc ? doc.rootVisualElement : null;
            if (host == null) return;
            bound = true; entered = false;
            buttons.Clear(); stages.Clear(); motion = new SidPhoneMotion();
            host.Q("pm-root")?.RemoveFromHierarchy();
            foreach (var path in new[] { "UI/Phone/SidPhone", "UI/Pause/SidPause" })
            {
                var sheet = Resources.Load<StyleSheet>(path);
                if (!sheet) Debug.LogError("pause menu: Resources/" + path + ".uss is missing");
                else if (!host.styleSheets.Contains(sheet)) host.styleSheets.Add(sheet);
            }
            root = E("ph-root pm-root", host, "pm-root");
            root.pickingMode = PickingMode.Position;
            scrim = E("pm-scrim", root, "pm-scrim");
            Pressable(scrim, () => { keyboard = false; Activate("close"); });

            // ---- Paused Game
            var card = Card(View.Main, "pm-main");
            Pic("town", card, "pm-art");
            T("Paused Game", "t-h5 pm-title", card, "pm-title");
            var list = E("pm-actions", card);
            Add(list, "resume", "primary", "Back to Game");
            Add(list, "unstuck", "secondary", "Unstuck Me - " + content.unstuckWhere);
            Add(list, "skip-step", "secondary", "Restart tour");
            Add(list, "leave-tutorial", "secondary", "Leave the tutorial");
            Add(list, "settings", "secondary", "Settings");
            Add(list, "exit", "secondary", "Exit Game");

            // ---- Go back to your house?  (not in the design: the same card as Leave Sidney Harbour)
            card = Card(View.GoHome, "pm-home");
            T(content.goHomeTitle, "t-h5 pm-title", card, "pm-home-title");
            Body(card, "pm-home-body", content.goHomeBody, "Use this if you're stuck.");
            list = E("pm-actions", card);
            Add(list, "go-home", "primary", content.goHomeButton);
            Add(list, "stay", "secondary", "Stay here");
            Notice(card, "check", "Your progress isn't affected.");

            // ---- Leave Sidney Harbour
            card = Card(View.Leave, "pm-leave");
            T("Leave Sidney Harbour", "t-h5 pm-title", card, "pm-leave-title");
            Body(card, "pm-leave-body", "Back to Title returns to the main menu.", "Exit game closes the game");
            list = E("pm-actions", card);
            Add(list, "back-to-title", "secondary", "Back to Title");
            Add(list, "exit-game", "primary", "Exit Game", "btn--danger");
            Notice(card, "save", "Anything since your last save", "will be lost.");

            // ---- the way back, in the corner
            cornerBox = E("corner-action", root, "pm-corner");
            corner = AltButton(cornerBox, CornerWords, "ESC", () => { keyboard = false; Activate("close"); });
            E("ph-focus-ring", corner.root);
            Register("close", corner.root);

            foreach (var id in TutorialOnly) buttons[id].style.display = content.tutorial ? DisplayStyle.Flex : DisplayStyle.None;
            // moving the mouse hands the focus to the pointer: the ring goes, and Enter picks what is under it (a mouse at rest where a
            // button happens to appear changes nothing)
            root.RegisterCallback<PointerMoveEvent>(e =>
            {
                if (e.deltaPosition.sqrMagnitude < 0.25f) return;
                for (var at = e.target as VisualElement; at != null && at != root; at = at.parent)
                    foreach (var p in buttons) if (p.Value == at && Shown(p.Key)) focus = p.Key;
                if (keyboard) { keyboard = false; Refresh(); }
            }, TrickleDown.TrickleDown);

            motion.Set(scrim, opacity: 0);
            motion.Set(cornerBox, y: 28, scale: 0.9f, opacity: 0);
            foreach (var stage in stages.Values) motion.Set(stage, y: 28, scale: 0.9f, opacity: 0);
            Refresh();
        }

        VisualElement Card(View v, string name)
        {
            var stage = E("pm-stage", root, name);
            stages[v] = stage;
            var card = E("pm-card pm-card--" + v.ToString().ToLowerInvariant(), stage, name + "-face");
            card.pickingMode = PickingMode.Position;            // (a click on the card's paper is not a click beside it)
            return card;
        }
        static void Body(VisualElement card, string name, params string[] lines)
        {
            var body = E("pm-body", card, name);
            foreach (var line in lines) T(line, "t-p-lg pm-body__line", body);
        }
        static void Notice(VisualElement card, string icon, params string[] lines)
        {
            var notice = E("pm-notice", card, "pm-notice");
            Icon(icon, E("pm-notice__icon", notice));
            var words = E("pm-notice__words", notice);
            foreach (var line in lines) T(line, "pm-notice__line", words);
        }
        void Add(VisualElement list, string id, string type, string text, string classes = null)
            => Register(id, Button(list, type, "large", text, null, null, () => { keyboard = false; Activate(id); }, classes).root);
        void Register(string id, VisualElement e)
        {
            e.name = "pm-" + id;
            buttons[id] = e;
        }
        string CornerWords => view == View.Main ? "Close" : "Back to menu";

        void Update()
        {
            if (!bound) { TryBind(); if (!bound) return; }
            // the picture of the game for the backdrop is taken first (SidPauseBlur): until then nothing of the menu is drawn
            if (!entered && !SidPauseBlur.Holding) Enter();
            motion.Tick();
            var g = SidGame.I;
            if (!g || g.Mode != SidGame.GameMode.Paused || SidWindows.HasOpen || Time.frameCount == openedFrame) return;
            int dir = 0;
            bool shift = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
            if (Input.GetKeyDown(KeyCode.DownArrow) || Input.GetKeyDown(KeyCode.RightArrow) || Input.GetKeyDown(KeyCode.S) || (Input.GetKeyDown(KeyCode.Tab) && !shift)) dir = 1;
            else if (Input.GetKeyDown(KeyCode.UpArrow) || Input.GetKeyDown(KeyCode.LeftArrow) || Input.GetKeyDown(KeyCode.W) || (Input.GetKeyDown(KeyCode.Tab) && shift)) dir = -1;
            if (dir != 0) { Move(dir); return; }
            if (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter) || Input.GetKeyDown(KeyCode.Space))
            {
                SidAudio.Click();
                Activate(focus);
            }
        }

        // ------------------------------------------------------------ motion: the design's card springs up as the game behind dims
        void Enter()
        {
            entered = true;
            motion.Tween(scrim, 0.24f, SidPhoneMotion.EaseOut, opacity: 1);
            motion.To(cornerBox, SidPhoneMotion.Pop, y: 0, scale: 1, opacity: 1, delay: 0.1f);
            Pop(stages[view]);
        }
        void Pop(VisualElement stage)
        {
            motion.Set(stage, y: 28, scale: 0.9f, opacity: 0);
            motion.To(stage, SidPhoneMotion.Pop, y: 0, scale: 1);
            motion.Tween(stage, 0.12f, SidPhoneMotion.EaseOut, opacity: 1);
        }

        // ------------------------------------------------------------ views and focus
        string[] Order(View v) => (v == View.Main ? MainOrder : v == View.GoHome ? HomeOrder : LeaveOrder)
            .Where(id => content.tutorial || !TutorialOnly.Contains(id)).ToArray();
        bool Shown(string id) => Order(view).Contains(id);

        /// <summary>The keyboard: the next / previous button of the view, round the end.  The first key only shows where the focus is.</summary>
        void Move(int dir)
        {
            var order = Order(view);
            int at = Array.IndexOf(order, focus);
            if (keyboard || at < 0) focus = order[at < 0 ? 0 : (at + dir + order.Length) % order.Length];
            keyboard = true;
            SidAudio.Hover();
            Refresh();
        }

        /// <summary>Change view.  A dialog opens with its safe button focused, and closing one focuses the button that opened it.</summary>
        void Show(View v, string focusOn)
        {
            bool changed = view != v;
            view = v; focus = focusOn;
            Refresh();
            if (!changed || !bound) return;
            SetMorph(corner.label, CornerWords, motion);
            if (entered) Pop(stages[v]);
        }

        void Refresh()
        {
            if (!bound || root == null) return;
            foreach (var p in stages) p.Value.style.display = view == p.Key ? DisplayStyle.Flex : DisplayStyle.None;
            foreach (var p in buttons) p.Value.EnableInClassList("is-focused", keyboard && p.Key == focus && Shown(p.Key));
        }

        /// <summary>A button was picked (clicked, or Enter on the focused one).</summary>
        void Activate(string id)
        {
            if (!Shown(id)) return;
            switch (id)
            {
                case "resume": actions.resume?.Invoke(); break;
                case "unstuck": Show(View.GoHome, "go-home"); break;
                case "skip-step": actions.skipStep?.Invoke(); break;
                case "leave-tutorial": actions.leaveTutorial?.Invoke(); break;
                case "settings": focus = "settings"; actions.settings?.Invoke(); break;
                case "exit": Show(View.Leave, "back-to-title"); break;
                case "stay": Back(); break;
                case "go-home": actions.unstuck?.Invoke(); break;
                case "back-to-title": actions.backToTitle?.Invoke(); break;
                case "exit-game": actions.exitGame?.Invoke(); break;
                case "close": if (!Back()) actions.resume?.Invoke(); break;
            }
        }

        /// <summary>Esc (SidMenu.Back): a dialog goes back to the Paused card, with the focus on the button that opened it.  False on the
        /// Paused card itself (Esc there resumes).</summary>
        public bool Back()
        {
            if (view == View.Main) return false;
            Show(View.Main, view == View.GoHome ? "unstuck" : "exit");
            return true;
        }

        // ------------------------------------------------------------ for audits and other code
        public View CurrentView => view;
        public string Focused => focus;
        public bool FocusRingShown => keyboard;
        /// <summary>Built, and come in over the blurred game.</summary>
        public bool Ready => bound && entered;
        public bool AtRest => Ready && motion.Moving == 0;
        public bool Has(string id) => Shown(id);
        public VisualElement Element(string name) => root?.Q(name);
        public VisualElement ButtonOf(string id) => buttons.TryGetValue(id, out var b) ? b : null;
        /// <summary>Every word inside the named element, line by line.</summary>
        public string TextOf(string name)
        {
            var e = root?.Q(name);
            if (e == null) return null;
            return e is Label l ? l.text : string.Join("\n", e.Query<Label>().ToList().Select(x => x.text));
        }

        /// <summary>Pick a button of the open menu as a click would ("resume", "unstuck", "settings", "exit", "stay", "go-home",
        /// "back-to-title", "exit-game", "close", "skip-step", "leave-tutorial").  False when the menu isn't open or doesn't show it.</summary>
        public static bool Press(string id)
        {
            var s = Current;
            if (!s || !s.Shown(id)) return false;
            s.keyboard = false;
            s.Activate(id);
            return true;
        }
        /// <summary>Audits: a real press and release on the middle of the named element, sent through the panel as the mouse's would be;
        /// false when the pointer lands on something else.</summary>
        internal static bool ClickForAudit(string name)
        {
            var e = Current ? Current.Element(name) : null;
            if (e?.panel == null) return false;
            // (the shade is clicked beside the card, everything else in its middle)
            Vector2 at = name == "pm-scrim" ? new Vector2(e.worldBound.width * 0.2f, e.worldBound.height * 0.5f) : e.worldBound.center;
            var picked = e.panel.Pick(at);
            if (picked == null || (picked != e && !e.Contains(picked))) return false;
            var host = Current.doc.rootVisualElement;
            var down = new Event { type = EventType.MouseDown, mousePosition = at, button = 0, clickCount = 1 };
            using (var ev = PointerDownEvent.GetPooled(down)) host.SendEvent(ev);
            var up = new Event { type = EventType.MouseUp, mousePosition = at, button = 0, clickCount = 1 };
            using (var ev = PointerUpEvent.GetPooled(up)) host.SendEvent(ev);
            return true;
        }
        /// <summary>Audits: the keys, without a keyboard.</summary>
        internal void KeyForAudit(int dir) { if (dir == 0) Activate(focus); else Move(dir); }
        internal void PointerForAudit() { keyboard = false; Refresh(); }
        /// <summary>Audits: lay the card out as the tutorial has it (or not), without starting the tutorial.</summary>
        internal void TutorialForAudit(bool on)
        {
            content.tutorial = on;
            if (bound) foreach (var id in TutorialOnly) buttons[id].style.display = on ? DisplayStyle.Flex : DisplayStyle.None;
            Refresh();
        }
    }

    /// <summary>The pause menu's backdrop: the town, softly blurred, live (online the world keeps moving behind the menu).  An image
    /// effect on each camera that draws to the screen while the menu is up (SidMenu adds it with the menu and takes it away with it): the
    /// frame is reduced to a quarter and blurred there with Resources/UI/Pause/SidPauseBlur.shader (a Gaussian about 13 px wide on a
    /// 1080 p screen, as the Figma's), or, should the shader be missing, by halving it down to an eighth and back.
    /// SH-073: the pause menu's design shows the HUD out of focus with the town, and the HUD is drawn over the cameras, where an image
    /// effect can't reach it.  So <see cref="BeginWithHud"/> keeps the HUD up for one more frame (<see cref="Holding"/>), takes a picture
    /// of the finished screen, blurs that once and shows it for as long as the menu is up.</summary>
    [RequireComponent(typeof(Camera))]
    public sealed class SidPauseBlur : MonoBehaviour
    {
        static readonly List<SidPauseBlur> live = new List<SidPauseBlur>();
        static Material material;
        static bool looked;
        static readonly int Dir = Shader.PropertyToID("_Dir");
        /// <summary>Kernel spread (texels of the quarter-size frame per tap step); two passes each way.</summary>
        const float Spread = 1.15f;

        public static bool Active => Holding || live.Any(b => b);
        /// <summary>The HUD stays on the screen until this frame's picture is taken.</summary>
        public static bool Holding { get; private set; }
        /// <summary>The backdrop is the still picture with the HUD in it.</summary>
        public static bool HasStill => still;
        static RenderTexture still; static int stillW, stillH, holdFrame; static Action released;

        /// <summary>Blur the whole screen, HUD and all.  <paramref name="hideHud"/> runs once its picture is taken (or at once when none can be).</summary>
        public static void BeginWithHud(MonoBehaviour host, Action hideHud)
        {
            End();
            if (Application.isBatchMode || !host || !host.isActiveAndEnabled) { hideHud?.Invoke(); Begin(); return; }
            Holding = true; holdFrame = Time.frameCount; released = hideHud;
            host.StartCoroutine(TakeStill(holdFrame));
        }
        static IEnumerator TakeStill(int frame)
        {
            yield return new WaitForEndOfFrame();
            if (!Holding || holdFrame != frame) yield break;       // (closed, or Settings opened, in the same frame)
            RenderTexture shot = null;
            try
            {
                shot = RenderTexture.GetTemporary(Screen.width, Screen.height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
                shot.filterMode = FilterMode.Bilinear;
                ScreenCapture.CaptureScreenshotIntoRenderTexture(shot);
                stillW = Screen.width; stillH = Screen.height;
                still = new RenderTexture(Mathf.Max(1, stillW / 4), Mathf.Max(1, stillH / 4), 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB)
                { name = "Pause backdrop", filterMode = FilterMode.Bilinear, hideFlags = HideFlags.HideAndDontSave };
                // (the captured picture is upside down where textures start at the top)
                var upright = RenderTexture.GetTemporary(stillW, stillH, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
                if (SystemInfo.graphicsUVStartsAtTop) Graphics.Blit(shot, upright, new Vector2(1, -1), new Vector2(0, 1)); else Graphics.Blit(shot, upright);
                if ((SystemInfo.copyTextureSupport & UnityEngine.Rendering.CopyTextureSupport.Basic) != 0)
                {
                    // blurred as the design's browser does it, on the colours as they are stored: in linear light the white rims
                    // would wash the navy and blue tiles out
                    var raw = RenderTexture.GetTemporary(stillW, stillH, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear);
                    var soft = RenderTexture.GetTemporary(still.width, still.height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear);
                    raw.filterMode = FilterMode.Bilinear;
                    Graphics.CopyTexture(upright, raw);
                    Blur(raw, soft);
                    if (!still.IsCreated()) still.Create();
                    Graphics.CopyTexture(soft, still);
                    RenderTexture.ReleaseTemporary(raw); RenderTexture.ReleaseTemporary(soft);
                }
                else Blur(upright, still);
                RenderTexture.ReleaseTemporary(upright);
            }
            catch (Exception e) { Debug.LogWarning("pause menu: no picture of the HUD for the backdrop (" + e.Message + ")"); DropStill(); }
            finally { if (shot) RenderTexture.ReleaseTemporary(shot); }
            Release();
        }
        /// <summary>Stop waiting for the picture (another screen is about to cover this one): the live blur does.</summary>
        public static void Release()
        {
            if (!Holding) return;
            Holding = false;
            var then = released; released = null;
            then?.Invoke();
            AddToCameras();
        }
        static void DropStill() { if (still) { still.Release(); Destroy(still); } still = null; }

        public static void Begin()
        {
            End();
            AddToCameras();
        }
        static void AddToCameras()
        {
            foreach (var cam in Camera.allCameras)
                if (cam && cam.targetTexture == null && cam.isActiveAndEnabled && !cam.GetComponent<SidPauseBlur>())
                    live.Add(cam.gameObject.AddComponent<SidPauseBlur>());
        }

        public static void End()
        {
            foreach (var b in live) if (b) Destroy(b);
            live.Clear();
            DropStill();
            if (!Holding) return;
            Holding = false;
            var then = released; released = null; then?.Invoke();
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { live.Clear(); still = null; Holding = false; released = null; material = null; looked = false; }

        static Material Material()
        {
            if (looked) return material;
            looked = true;
            var shader = Resources.Load<Shader>("UI/Pause/SidPauseBlur");
            if (shader && shader.isSupported) material = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
            else Debug.LogWarning("pause menu: the blur shader is missing or unsupported; using the plain halving blur");
            return material;
        }

        void OnRenderImage(RenderTexture src, RenderTexture dst)
        {
            // (a window resized under the menu: the picture no longer fits it)
            if (still && still.IsCreated() && Screen.width == stillW && Screen.height == stillH) Graphics.Blit(still, dst);
            else Blur(src, dst);
        }
        static void Blur(RenderTexture src, RenderTexture dst)
        {
            int w = Mathf.Max(1, src.width / 2), h = Mathf.Max(1, src.height / 2);
            var half = RenderTexture.GetTemporary(w, h, 0, src.format);
            var a = RenderTexture.GetTemporary(Mathf.Max(1, w / 2), Mathf.Max(1, h / 2), 0, src.format);
            half.filterMode = a.filterMode = FilterMode.Bilinear;
            Graphics.Blit(src, half);
            Graphics.Blit(half, a);
            var mat = Material();
            if (mat)
            {
                var b = RenderTexture.GetTemporary(a.width, a.height, 0, src.format); b.filterMode = FilterMode.Bilinear;
                for (int i = 0; i < 2; i++)
                {
                    mat.SetVector(Dir, new Vector4(Spread, 0, 0, 0)); Graphics.Blit(a, b, mat);
                    mat.SetVector(Dir, new Vector4(0, Spread, 0, 0)); Graphics.Blit(b, a, mat);
                }
                RenderTexture.ReleaseTemporary(b);
                Graphics.Blit(a, dst);
            }
            else
            {
                var eighth = RenderTexture.GetTemporary(Mathf.Max(1, a.width / 2), Mathf.Max(1, a.height / 2), 0, src.format); eighth.filterMode = FilterMode.Bilinear;
                Graphics.Blit(a, eighth); Graphics.Blit(eighth, a); Graphics.Blit(a, half); Graphics.Blit(half, dst);
                RenderTexture.ReleaseTemporary(eighth);
            }
            RenderTexture.ReleaseTemporary(a);
            RenderTexture.ReleaseTemporary(half);
        }
    }
}
