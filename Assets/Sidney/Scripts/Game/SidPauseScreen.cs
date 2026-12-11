using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UIElements;

namespace SidneyHarbor.Game
{
    /// <summary>The pause menu (Esc in town), built with UI Toolkit from Resources/UI/Pause/SidPause.uxml and SidPause.uss: the approved
    /// Figma frames (Docs/PAUSE_MENU.md).  Three views share one document:
    /// <list type="bullet">
    /// <item><b>Paused</b>: the day and time, Resume, Unstuck me (and, in the tutorial, Skip this step / Leave the tutorial), Settings and Exit Game;</item>
    /// <item><b>Go back to your house?</b> (Unstuck me): Stay here / Go home;</item>
    /// <item><b>Leave Sidney Harbour?</b> (Exit Game): Back to Title / Exit Game, and a cross.</item>
    /// </list>
    /// Up / Down (and Left / Right, Tab, W / S) move the keyboard focus, Enter or Space picks, Esc (the game's one Esc route, through
    /// SidMenu.Back) resumes or cancels a dialog.  The focus ring is shown while the keyboard is used; moving the mouse hands over to the
    /// buttons' own hover and pressed looks.  SidMenu owns it: it is the "Modal Paused" surface and decides what every button does.</summary>
    public sealed class SidPauseScreen : MonoBehaviour
    {
        public enum View { Main, GoHome, Leave }

        /// <summary>What the menu says: filled in by SidMenu for where you are (your house, cottage, Bevan Avenue, the tutorial).</summary>
        public sealed class Content
        {
            public bool tutorial;
            public Func<string> subtitle;                       // "Thursday · 9:31 am" (read every second: online the clock runs on)
            public string unstuckWhere = "Back to my house";
            public string goHomeTitle = "Go back to your house?";
            public string goHomeBody = "You'll appear at your front door. Use this if you're stuck. Your progress isn't affected.";
            public string goHomeButton = "Go home";
        }

        public sealed class Actions { public Action resume, unstuck, settings, backToTitle, exitGame, skipStep, leaveTutorial; }

        public static SidPauseScreen Current { get; private set; }

        // the order the keyboard walks each view in (Up / Down), as the eye reads them
        static readonly string[] MainOrder = { "resume", "unstuck", "skip-step", "leave-tutorial", "settings", "exit" };
        static readonly string[] HomeOrder = { "stay", "go-home" };
        static readonly string[] LeaveOrder = { "back-to-title", "exit-game", "close" };
        static readonly string[] TutorialOnly = { "skip-step", "leave-tutorial" };
        const string LineHeight = "<line-height=37px>";

        static PanelSettings panelSettings;
        UIDocument doc;
        Content content;
        Actions actions;
        View view = View.Main;
        string focus = "resume";
        bool keyboard = true, bound;
        int openedFrame;
        VisualElement root;
        Label subtitle;
        readonly Dictionary<string, Button> buttons = new Dictionary<string, Button>();
        IVisualElementScheduledItem clock;

        // ------------------------------------------------------------ creation
        /// <summary>Build the menu under <paramref name="parent"/> (a GameObject named "Modal Paused").</summary>
        public static SidPauseScreen Create(Transform parent, Content content, Actions actions)
        {
            var go = new GameObject("Modal Paused");
            go.SetActive(false);
            go.transform.SetParent(parent, false);
            var asset = Resources.Load<VisualTreeAsset>("UI/Pause/SidPause");
            if (!asset) Debug.LogError("pause menu: Resources/UI/Pause/SidPause.uxml is missing");
            var doc = go.AddComponent<UIDocument>();
            doc.panelSettings = Settings();
            doc.visualTreeAsset = asset;
            var screen = go.AddComponent<SidPauseScreen>();
            screen.doc = doc; screen.content = content ?? new Content(); screen.actions = actions ?? new Actions();
            screen.openedFrame = Time.frameCount;
            go.SetActive(true);
            return screen;
        }

        /// <summary>1920 x 1080 reference, scaled like the uGUI canvas.  Sorted above the uGUI canvas (10) so it covers the HUD's toasts, below
        /// the Settings screen (20) it opens and the tutorial card (40), which explains it during the tutorial.</summary>
        internal static PanelSettings Settings()
        {
            if (panelSettings) return panelSettings;
            panelSettings = ScriptableObject.CreateInstance<PanelSettings>();
            panelSettings.name = "Pause menu panel settings";
            panelSettings.hideFlags = HideFlags.HideAndDontSave;
            panelSettings.scaleMode = PanelScaleMode.ScaleWithScreenSize;
            panelSettings.referenceResolution = new Vector2Int(1920, 1080);
            panelSettings.screenMatchMode = PanelScreenMatchMode.MatchWidthOrHeight;
            panelSettings.match = 0.5f;
            panelSettings.sortingOrder = 15;
            panelSettings.themeStyleSheet = Resources.Load<ThemeStyleSheet>("UI/Pause/SidPauseTheme");
            return panelSettings;
        }
        internal static PanelSettings PanelSettingsForAudit => Settings();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { panelSettings = null; Current = null; }

        // ------------------------------------------------------------ binding (again each time the menu comes back from Settings or a window:
        // a UIDocument rebuilds its tree when it is enabled, so the view and the focus are kept here)
        // back from Settings the ring is on Settings again, as the design frames have it
        void OnEnable() { Current = this; bound = false; keyboard = true; TryBind(); }
        void OnDisable()
        {
            if (Current == this) Current = null;
            bound = false; buttons.Clear(); clock?.Pause(); clock = null;
        }

        void TryBind()
        {
            root = doc ? doc.rootVisualElement?.Q("pm-root") : null;
            if (root == null) return;
            bound = true;
            buttons.Clear();
            foreach (var id in MainOrder.Concat(HomeOrder).Concat(LeaveOrder))
            {
                var b = root.Q<Button>("pm-" + id);
                if (b == null) { Debug.LogError("pause menu: no button pm-" + id); continue; }
                b.focusable = false;
                string key = id;
                b.clicked += () => { SidAudio.Click(); keyboard = false; Activate(key); };
                b.RegisterCallback<PointerEnterEvent>(_ => { if (Shown(key)) SidAudio.Hover(); });
                buttons[id] = b;
            }
            // moving the mouse hands the focus to the pointer: the ring goes, and Enter picks what is under it
            root.RegisterCallback<PointerMoveEvent>(e =>
            {
                if (e.deltaPosition.sqrMagnitude < 0.25f) return;
                var over = (e.target as VisualElement)?.GetFirstOfType<Button>() ?? e.target as Button;
                string id = over == null ? null : buttons.FirstOrDefault(p => p.Value == over).Key;
                if (id != null && Shown(id)) focus = id;
                if (keyboard || id != null) { keyboard = false; Refresh(); }
            }, TrickleDown.TrickleDown);

            Paint("icon-play", SidPauseIcons.Glyph.Play);
            Paint("icon-house", SidPauseIcons.Glyph.House);
            Paint("icon-gear", SidPauseIcons.Glyph.Gear);
            Paint("icon-exit", SidPauseIcons.Glyph.Exit);
            Paint("icon-exit-red", SidPauseIcons.Glyph.Exit);
            Paint("icon-arrow-left", SidPauseIcons.Glyph.ArrowLeft);
            Paint("icon-cross", SidPauseIcons.Glyph.Cross);
            Paint("icon-key-up", SidPauseIcons.Glyph.ChevronUp);
            Paint("icon-key-down", SidPauseIcons.Glyph.ChevronDown);

            foreach (var id in TutorialOnly) buttons[id].style.display = content.tutorial ? DisplayStyle.Flex : DisplayStyle.None;
            subtitle = root.Q<Label>("pm-subtitle");
            SetText("pm-unstuck-where", "· " + content.unstuckWhere);
            SetText("pm-home-title", content.goHomeTitle);
            SetText("pm-home-body", LineHeight + content.goHomeBody);
            SetText("pm-go-home-text", content.goHomeButton);
            var leaveBody = root.Q<Label>("pm-leave-body");
            if (leaveBody != null && !leaveBody.text.StartsWith(LineHeight)) leaveBody.text = LineHeight + leaveBody.text;
            UpdateClock();
            clock = root.schedule.Execute(UpdateClock).Every(1000);
            Refresh();
        }

        void Paint(string name, SidPauseIcons.Glyph glyph)
        {
            var e = root.Q(name);
            if (e != null) SidPauseIcons.Paint(e, glyph);
        }
        void SetText(string name, string text) { var l = root.Q<Label>(name); if (l != null) l.text = text; }
        void UpdateClock() { if (subtitle != null && content.subtitle != null) subtitle.text = content.subtitle(); }

        void Update()
        {
            if (!bound) { TryBind(); if (!bound) return; }
            var g = SidGame.I;
            if (!g || g.Mode != SidGame.GameMode.Paused || SidWindows.HasOpen || Time.frameCount == openedFrame) return;
            int dir = 0;
            bool shift = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
            if (Input.GetKeyDown(KeyCode.DownArrow) || Input.GetKeyDown(KeyCode.RightArrow) || Input.GetKeyDown(KeyCode.S) || (Input.GetKeyDown(KeyCode.Tab) && !shift)) dir = 1;
            else if (Input.GetKeyDown(KeyCode.UpArrow) || Input.GetKeyDown(KeyCode.LeftArrow) || Input.GetKeyDown(KeyCode.W) || (Input.GetKeyDown(KeyCode.Tab) && shift)) dir = -1;
            if (dir != 0) { Move(dir); return; }
            if (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter) || Input.GetKeyDown(KeyCode.Space))
            {
                keyboard = true;
                SidAudio.Click();
                Activate(focus);
            }
        }

        // ------------------------------------------------------------ views and focus
        string[] Order(View v) => (v == View.Main ? MainOrder : v == View.GoHome ? HomeOrder : LeaveOrder)
            .Where(id => content.tutorial || !TutorialOnly.Contains(id)).ToArray();
        bool Shown(string id) => Order(view).Contains(id);

        /// <summary>The keyboard: the next / previous button of the view, round the end.</summary>
        void Move(int dir)
        {
            var order = Order(view);
            int at = Array.IndexOf(order, focus);
            focus = order[at < 0 ? 0 : (at + dir + order.Length) % order.Length];
            keyboard = true;
            SidAudio.Hover();
            Refresh();
        }

        /// <summary>Change view.  A dialog opens with its default button ringed (Go home, Back to Title), and closing one rings the button
        /// that opened it, as the design frames show; the mouse takes the ring away again as soon as it moves.</summary>
        void Show(View v, string focusOn)
        {
            view = v; focus = focusOn; keyboard = true;
            Refresh();
        }

        void Refresh()
        {
            if (!bound || root == null) return;
            root.Q("pm-main").style.display = view == View.Main ? DisplayStyle.Flex : DisplayStyle.None;
            root.Q("pm-home").style.display = view == View.GoHome ? DisplayStyle.Flex : DisplayStyle.None;
            root.Q("pm-leave").style.display = view == View.Leave ? DisplayStyle.Flex : DisplayStyle.None;
            root.Q("pm-dim").style.display = view == View.Main ? DisplayStyle.None : DisplayStyle.Flex;
            SetText("pm-hint-esc", view == View.Main ? "Resume" : "Cancel");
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
                case "stay": Show(View.Main, "unstuck"); break;
                case "go-home": actions.unstuck?.Invoke(); break;
                case "back-to-title": actions.backToTitle?.Invoke(); break;
                case "exit-game": actions.exitGame?.Invoke(); break;
                case "close": Show(View.Main, "exit"); break;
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
        public bool Ready => bound;
        public bool Has(string id) => Shown(id);
        public VisualElement Element(string name) => root?.Q(name);
        public Button ButtonOf(string id) => buttons.TryGetValue(id, out var b) ? b : null;
        public string TextOf(string name) => root?.Q<Label>(name)?.text?.Replace(LineHeight, "");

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
        /// <summary>Audits: the keys, without a keyboard.</summary>
        internal void KeyForAudit(int dir) { if (dir == 0) { keyboard = true; Activate(focus); } else Move(dir); }
        internal void PointerForAudit() { keyboard = false; Refresh(); }
        /// <summary>Audits: lay the card out as the tutorial has it (or not), without starting the tutorial.</summary>
        internal void TutorialForAudit(bool on)
        {
            content.tutorial = on;
            if (bound) foreach (var id in TutorialOnly) buttons[id].style.display = on ? DisplayStyle.Flex : DisplayStyle.None;
            Refresh();
        }
    }

    /// <summary>The pause menu's line icons, drawn with Painter2D in a 24 x 24 box scaled to the element and tinted by its colour: the
    /// Figma's play triangle, house, cog, exit-arrow, left arrow, cross and the key caps' chevrons.</summary>
    public static class SidPauseIcons
    {
        public enum Glyph { Play, House, Gear, Exit, ArrowLeft, Cross, ChevronUp, ChevronDown }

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
            float s = Mathf.Min(r.width, r.height) / 24f;
            var o = new Vector2(r.x + (r.width - 24 * s) / 2, r.y + (r.height - 24 * s) / 2);
            Vector2 P(float x, float y) => o + new Vector2(x, y) * s;
            var p = ctx.painter2D;
            var c = e.resolvedStyle.color;
            p.strokeColor = c; p.fillColor = c;
            p.lineWidth = 2.2f * s; p.lineCap = LineCap.Round; p.lineJoin = LineJoin.Round;
            void Line(params Vector2[] pts)
            {
                p.BeginPath(); p.MoveTo(pts[0]);
                for (int i = 1; i < pts.Length; i++) p.LineTo(pts[i]);
                p.Stroke();
            }
            switch (glyph)
            {
                case Glyph.Play:
                    p.lineWidth = 2f * s;
                    p.BeginPath(); p.MoveTo(P(6, 3)); p.LineTo(P(20, 12)); p.LineTo(P(6, 21)); p.ClosePath();
                    p.Fill(); p.Stroke();
                    break;
                case Glyph.House:
                    Line(P(1.6f, 11.4f), P(12, 2.2f), P(22.4f, 11.4f));
                    Line(P(4.6f, 9.4f), P(4.6f, 21.8f), P(19.4f, 21.8f), P(19.4f, 9.4f));
                    Line(P(9.6f, 21.8f), P(9.6f, 15.2f), P(14.4f, 15.2f), P(14.4f, 21.8f));
                    break;
                case Glyph.Gear:
                {
                    // a cog: eight square teeth on a disc, a hole, and a ring inside it
                    var centre = P(12, 12);
                    float body = 8.4f * s, tip = 11.6f * s, half = 12.5f;           // tooth half-width in degrees at the tip
                    p.BeginPath();
                    for (int k = 0; k <= 360; k += 2)
                    {
                        float a = k, d = Mathf.Abs(Mathf.DeltaAngle(a, Mathf.Round(a / 45f) * 45f));
                        float rad = d <= half ? tip : body;
                        var pt = centre + new Vector2(Mathf.Cos(a * Mathf.Deg2Rad), Mathf.Sin(a * Mathf.Deg2Rad)) * rad;
                        if (k == 0) p.MoveTo(pt); else p.LineTo(pt);
                    }
                    p.ClosePath();
                    p.MoveTo(centre + new Vector2(5.6f * s, 0));
                    p.Arc(centre, 5.6f * s, Angle.Degrees(0), Angle.Degrees(360));
                    p.ClosePath();
                    p.Fill(FillRule.OddEven);
                    p.lineWidth = 2.1f * s;
                    p.BeginPath(); p.Arc(centre, 2.9f * s, Angle.Degrees(0), Angle.Degrees(360)); p.ClosePath(); p.Stroke();
                    break;
                }
                case Glyph.Exit:
                    p.lineCap = LineCap.Butt; p.lineJoin = LineJoin.Miter;
                    Line(P(9.4f, 2.6f), P(3.1f, 2.6f), P(3.1f, 21.4f), P(9.4f, 21.4f));
                    p.lineCap = LineCap.Round; p.lineJoin = LineJoin.Round;
                    Line(P(8.8f, 12), P(21.4f, 12));
                    Line(P(16.4f, 7), P(21.4f, 12), P(16.4f, 17));
                    break;
                case Glyph.ArrowLeft:
                    Line(P(3, 12), P(21, 12));
                    Line(P(9.5f, 5.5f), P(3, 12), P(9.5f, 18.5f));
                    break;
                case Glyph.Cross:
                    p.lineWidth = 2.6f * s;
                    Line(P(3.5f, 3.5f), P(20.5f, 20.5f));
                    Line(P(20.5f, 3.5f), P(3.5f, 20.5f));
                    break;
                case Glyph.ChevronUp:
                    Line(P(4.5f, 15.5f), P(12, 8), P(19.5f, 15.5f));
                    break;
                case Glyph.ChevronDown:
                    Line(P(4.5f, 8.5f), P(12, 16), P(19.5f, 8.5f));
                    break;
            }
        }
    }

    /// <summary>The pause menu's backdrop: the town, softly blurred, live (online the world keeps moving behind the menu).  An image
    /// effect on each camera that draws to the screen while the menu is up (SidMenu adds it with the menu and takes it away with it): the
    /// frame is reduced to a quarter and blurred there with Resources/UI/Pause/SidPauseBlur.shader (a Gaussian about 13 px wide on a
    /// 1080 p screen, as the Figma's), or, should the shader be missing, by halving it down to an eighth and back.</summary>
    [RequireComponent(typeof(Camera))]
    public sealed class SidPauseBlur : MonoBehaviour
    {
        static readonly List<SidPauseBlur> live = new List<SidPauseBlur>();
        static Material material;
        static bool looked;
        static readonly int Dir = Shader.PropertyToID("_Dir");
        /// <summary>Kernel spread (texels of the quarter-size frame per tap step); two passes each way.</summary>
        const float Spread = 1.15f;

        public static bool Active => live.Any(b => b);

        public static void Begin()
        {
            End();
            foreach (var cam in Camera.allCameras)
                if (cam && cam.targetTexture == null && cam.isActiveAndEnabled && !cam.GetComponent<SidPauseBlur>())
                    live.Add(cam.gameObject.AddComponent<SidPauseBlur>());
        }

        public static void End()
        {
            foreach (var b in live) if (b) Destroy(b);
            live.Clear();
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { live.Clear(); material = null; looked = false; }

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
