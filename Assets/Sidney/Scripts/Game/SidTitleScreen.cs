using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace SidneyHarbor.Game
{
    /// <summary>The title screen's buttons and lettering, built with UI Toolkit from Resources/UI/Title/SidTitle.uxml and
    /// SidTitle.uss (the approved 1920 x 1080 Figma frame).  SidMenu owns it: it is a child of the "Main menu" object, so it
    /// is shown, hidden and destroyed with the title.  It only presents state and reports clicks; what each button does
    /// (Play, Settings, sign-in, Quit) stays in SidMenu.  The rest of the game's UI is uGUI (SidUI), which draws above this
    /// panel (sorting order below the uGUI canvas), so the sign-in card, Settings and the Play window cover it.</summary>
    public sealed class SidTitleScreen : MonoBehaviour
    {
        public struct Actions { public Action singlePlayer, multiplayer, settings, quit, tutorial, account; }

        /// <summary>Optional art from the design team: drop these into Resources/UI/Title and they replace the stand-ins.</summary>
        public const string BackgroundArt = "UI/Title/background", LogoArt = "UI/Title/logo";

        public static SidTitleScreen Current { get; private set; }

        const string LogoText = "SIDNEY HARBOUR";
        // the arch of the lettering in the Figma frame: a circle of this radius, text 600 px wide at 1920 x 1080
        const float ArcRadius = 1195, ArcWidth = 600, LetterSize = 80, ArcPeak = 60;

        static PanelSettings panelSettings;
        UIDocument doc;
        Actions actions;
        bool introPending, bound, arcPlaced, wasLoading;
        VisualElement root, arc, column;
        Button login, single, multi, settings, exit, tutorial;
        Label hint, version, welcome;
        readonly List<Label> letters = new List<Label>();

        /// <summary>Build the title's UI Toolkit panel under <paramref name="parent"/> (the uGUI "Main menu" object).</summary>
        public static SidTitleScreen Create(Transform parent, Actions actions, bool intro)
        {
            var go = new GameObject("Title screen (UI Toolkit)");
            go.SetActive(false);                                    // so the components below start together, in this order
            go.transform.SetParent(parent, false);
            var asset = Resources.Load<VisualTreeAsset>("UI/Title/SidTitle");
            if (!asset) Debug.LogError("title: Resources/UI/Title/SidTitle.uxml is missing");
            var doc = go.AddComponent<UIDocument>();                // first: its tree must exist when the controller binds
            doc.panelSettings = Settings();
            doc.visualTreeAsset = asset;
            var screen = go.AddComponent<SidTitleScreen>();
            screen.doc = doc; screen.actions = actions; screen.introPending = intro && !SidSave.Settings.reduceMotion;
            go.SetActive(true);
            return screen;
        }

        /// <summary>1920 x 1080 reference, scaled like the uGUI canvas (width and height weighted evenly), drawn under it.</summary>
        static PanelSettings Settings()
        {
            if (panelSettings) return panelSettings;
            panelSettings = ScriptableObject.CreateInstance<PanelSettings>();
            panelSettings.name = "Title panel settings";
            panelSettings.hideFlags = HideFlags.HideAndDontSave;
            panelSettings.scaleMode = PanelScaleMode.ScaleWithScreenSize;
            panelSettings.referenceResolution = new Vector2Int(1920, 1080);
            panelSettings.screenMatchMode = PanelScreenMatchMode.MatchWidthOrHeight;
            panelSettings.match = 0.5f;
            panelSettings.sortingOrder = 0;                         // the uGUI canvas is 10: its windows and cards stay on top
            panelSettings.themeStyleSheet = Resources.Load<ThemeStyleSheet>("UI/Title/SidTitleTheme");
            return panelSettings;
        }

        /// <summary>The panel's settings (the audit draws it into render textures of other sizes).</summary>
        internal static PanelSettings PanelSettingsForAudit => Settings();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { panelSettings = null; Current = null; focusOnReturn = null; }

        // ------------------------------------------------------------ binding
        void OnEnable() { Current = this; bound = false; arcPlaced = false; wasLoading = false; TryBind(); }
        void OnDisable() { if (Current == this) Current = null; bound = false; letters.Clear(); }
        void Update()
        {
            if (!bound) TryBind();
            // while a town is opening, keep the play buttons disabled and the hint in sync with progress
            bool loading = SidOnline.Busy || (SidGame.I && SidGame.I.Starting);
            if (loading != wasLoading) { wasLoading = loading; if (bound) Refresh(); }
        }

        void TryBind()
        {
            var top = doc ? doc.rootVisualElement : null;
            root = top?.Q("title-root");
            if (root == null) return;
            bound = true;
            column = root.Q("title-column");
            arc = root.Q("logo-arc");
            welcome = root.Q<Label>("logo-welcome");
            login = root.Q<Button>("login-button");
            single = root.Q<Button>("single-player");
            multi = root.Q<Button>("multiplayer");
            settings = root.Q<Button>("settings");
            exit = root.Q<Button>("exit");
            tutorial = root.Q<Button>("tutorial");
            hint = root.Q<Label>("play-hint");
            version = root.Q<Label>("version");

            Hook(login, actions.account);
            Hook(single, actions.singlePlayer);
            Hook(multi, actions.multiplayer);
            Hook(settings, actions.settings);
            Hook(exit, actions.quit);
            Hook(tutorial, actions.tutorial);
            version.text = SidMenu.Version + " · made in British Columbia with love";

            ApplyArt();
            BuildArc();
            Refresh();
            if (introPending) { introPending = false; Intro(); }
            if (focusOnReturn != null)
            {
                // back from the tutorial: the button that opened it has the keyboard again (as the login screen focuses its
                // first field), once the panel has laid out
                // (a town that is still closing keeps the play buttons disabled for a moment: try until it can take focus)
                string name = focusOnReturn; focusOnReturn = null;
                float until = Time.unscaledTime + 4f; bool focused = false;
                root.schedule.Execute(() =>
                {
                    var e = Element(name);
                    if (e != null && e.enabledInHierarchy && e.resolvedStyle.display != DisplayStyle.None) { e.Focus(); focused = true; }
                }).StartingIn(60).Every(100).Until(() => focused || !bound || Time.unscaledTime > until);
            }
        }

        static string focusOnReturn;
        /// <summary>The next title screen to bind focuses this button (Skip or Finish Tutorial: Play Tutorial).</summary>
        internal static void FocusOnReturn(string name) => focusOnReturn = name;
        /// <summary>The name of the focused element on the title screen (the tutorial's audit).</summary>
        internal string FocusedName => doc ? (doc.rootVisualElement?.panel?.focusController?.focusedElement as VisualElement)?.name : null;

        void Hook(Button b, Action act)
        {
            // while a town is loading the title stays up (fading to black behind the game's own fade): only Exit still answers
            if (b != null) b.clicked += () =>
            {
                if (b == multi && !SidOnline.PlayTogetherAvailable) return;      // SH-088 (a disabled button sends no click; this is the second lock)
                if (SidTownLoading.Visible) return;
                if (SidGame.I && SidGame.I.Starting && act != actions.quit) return;
                SidAudio.Click(); act?.Invoke();
            };
        }

        // ------------------------------------------------------------ state
        /// <summary>Match the buttons to the account: nobody plays before signing in (Single Player and Multiplayer are
        /// disabled, with a hint), and the top-left button is "Log In" or the player's nametag, which opens the profile.</summary>
        public void Refresh()
        {
            if (!bound) return;
            bool play = SidAccount.CanPlay, profile = play && !SidAccount.Automated;
            bool loading = SidOnline.Busy || (SidGame.I && SidGame.I.Starting);
            single.SetEnabled(play && !loading);
            // SH-088: Play Together is closed until further notice: its button stays where it is, greyed out, and answers nothing
            bool together = SidOnline.PlayTogetherAvailable;
            multi.SetEnabled(together && play && !loading);
            multi.EnableInClassList("sh-button--unavailable", !together);
            multi.focusable = together;
            tutorial.SetEnabled(play && !loading);
            login.text = profile ? SidAccount.Nametag + (SidAccount.Offline ? " (offline)" : "") : "Log In";
            Show(login, !SidAccount.Automated);
            Show(tutorial, play && !loading);
            Show(hint, !play || loading);
            if (loading)
            {
                var status = SidOnline.Status;
                hint.text = !string.IsNullOrEmpty(status) ? status : "Opening your town…";
            }
            else hint.text = SidAccount.Current == SidAccount.Status.Restoring ? "Signing you in…" : "Log in to start playing";
            // the text size setting (Settings > Graphics) grows the labels a little; the fixed button height caps how far
            float k = Mathf.Clamp(SidUI.Scale, 0.9f, 1.2f);
            foreach (var b in new[] { login, single, multi, settings, exit }) b.style.fontSize = 21 * k;
        }

        static void Show(VisualElement e, bool on) => e.style.display = on ? DisplayStyle.Flex : DisplayStyle.None;

        /// <summary>A full screen is drawn over the title (Summer's welcome): its buttons answer nothing until it has gone.</summary>
        internal void Cover(bool on) { if (root != null) root.SetEnabled(!on); }

        // ------------------------------------------------------------ art
        /// <summary>The painted backdrop and logo from the design team, when they have been added to Resources/UI/Title.</summary>
        void ApplyArt()
        {
            var bg = Resources.Load<Texture2D>(BackgroundArt);
            var back = root.Q("title-background");
            if (bg) { back.style.backgroundImage = new StyleBackground(bg); back.AddToClassList("title-background--art"); }
            var art = Resources.Load<Texture2D>(LogoArt);
            if (art)
            {
                var image = root.Q("logo-image");
                image.style.backgroundImage = new StyleBackground(art);
                image.AddToClassList("logo-image--art");
                arc.AddToClassList("logo-arc--art"); welcome.style.display = DisplayStyle.None;
            }
        }

        // ------------------------------------------------------------ the arched lettering
        /// <summary>"SIDNEY HARBOUR" on an arch, one label per letter (a stand-in for the logo art, which was not supplied).
        /// The letters are measured once they have a layout, then placed along a circle and turned to follow it.</summary>
        void BuildArc()
        {
            if (arc == null || arc.ClassListContains("logo-arc--art")) return;
            arc.Clear(); letters.Clear();
            foreach (char c in LogoText)
            {
                if (c == ' ') { letters.Add(null); continue; }
                var l = new Label(c.ToString()) { pickingMode = PickingMode.Ignore };
                l.AddToClassList("logo-letter");
                l.style.fontSize = LetterSize; l.style.opacity = 0;
                arc.Add(l); letters.Add(l);
            }
            arc.schedule.Execute(PlaceArc).Every(16).Until(() => arcPlaced || !bound);
        }

        void PlaceArc()
        {
            if (arcPlaced || letters.Count == 0) return;
            var width = new float[letters.Count]; float total = 0, space = LetterSize * 0.30f;
            for (int i = 0; i < letters.Count; i++)
            {
                if (letters[i] == null) { width[i] = space; total += space; continue; }
                float w = letters[i].resolvedStyle.width;
                if (float.IsNaN(w) || w <= 0) return;               // not laid out yet: try again next tick
                width[i] = w; total += w;
            }
            arcPlaced = true;
            float k = Mathf.Min(1.15f, ArcWidth / total);           // fit the design's width whatever the font's letter widths
            float centreX = arc.resolvedStyle.width > 0 ? arc.resolvedStyle.width / 2 : 380, at = -total * k / 2;
            for (int i = 0; i < letters.Count; i++)
            {
                float w = width[i] * k; var l = letters[i];
                if (l != null)
                {
                    float theta = (at + w / 2) / ArcRadius;         // radians round the circle from the top
                    float h = l.resolvedStyle.height * k;
                    l.style.fontSize = LetterSize * k;
                    l.style.width = w; l.style.height = h;
                    float baseline = ArcPeak + ArcRadius * (1 - Mathf.Cos(theta));
                    l.style.left = centreX + ArcRadius * Mathf.Sin(theta) - w / 2;
                    l.style.top = baseline - h * 0.80f;
                    l.style.rotate = new StyleRotate(new Rotate(new Angle(theta * Mathf.Rad2Deg, AngleUnit.Degree)));
                    l.style.opacity = 1;
                }
                at += w;
            }
        }

        // ------------------------------------------------------------ entrance
        /// <summary>Things ease in one after another (skipped with Reduce motion).</summary>
        void Intro()
        {
            var items = new List<(VisualElement e, float delay)>
            {
                (column.Q("logo"), 0.05f), (single, 0.25f), (multi, 0.32f), (settings, 0.39f), (exit, 0.46f), (tutorial, 0.55f), (hint, 0.55f), (login, 0.6f), (version, 0.9f)
            };
            float start = Time.unscaledTime;
            foreach (var (e, _) in items) { e.style.opacity = 0; e.style.translate = new StyleTranslate(new Translate(0, 14)); }
            root.schedule.Execute(() =>
            {
                float t = Time.unscaledTime - start; bool done = true;
                foreach (var (e, delay) in items)
                {
                    float p = Mathf.Clamp01((t - delay) / 0.5f);
                    if (p < 1) done = false;
                    float ease = 1 - (1 - p) * (1 - p) * (1 - p);
                    e.style.opacity = ease;
                    e.style.translate = new StyleTranslate(new Translate(0, 14 * (1 - ease)));
                }
                if (done) foreach (var (e, _) in items) { e.style.opacity = StyleKeyword.Null; e.style.translate = StyleKeyword.Null; }
            }).Every(16).Until(() => Time.unscaledTime - start > 1.6f || !bound);
        }

        // ------------------------------------------------------------ for the audits
        public bool Ready => bound && (arcPlaced || arc == null || arc.ClassListContains("logo-arc--art"));
        public VisualElement Root => root;
        public VisualElement Element(string name) => root?.Q(name);
        public bool Visible(string name) { var e = Element(name); return e != null && e.resolvedStyle.display != DisplayStyle.None && e.resolvedStyle.visibility == Visibility.Visible; }
        public bool Enabled(string name) { var e = Element(name); return e != null && e.enabledInHierarchy; }
        public string TextOf(string name) => (Element(name) as TextElement)?.text;
        public IReadOnlyList<Label> Letters => letters;

        /// <summary>Press a button the way the keyboard does (Enter on the focused button): false if it is disabled or hidden.</summary>
        public bool Press(string name)
        {
            var b = Element(name) as Button;
            if (b == null || !b.enabledInHierarchy || b.resolvedStyle.display == DisplayStyle.None) return false;
            b.Focus();
            using (var ev = NavigationSubmitEvent.GetPooled()) { ev.target = b; b.SendEvent(ev); }
            return true;
        }
    }
}
