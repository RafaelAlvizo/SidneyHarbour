using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UIElements;

namespace SidneyHarbor.Game
{
    /// <summary>The Settings screen (title screen and pause menu), built with UI Toolkit from Resources/UI/Settings/SidSettings.uxml and
    /// SidSettings.uss (the approved Settings frames, see Docs/SETTINGS_SCREEN.md).  The UXML holds the card, the four section tabs and the
    /// footer; this class builds the rows of the scrolling list (Audio, Graphics, Controls, Accessibility) from the game's own settings
    /// (SidSave.Settings) and applies each change at once: audio is heard while the screen is open, graphics and text size follow
    /// SidGame.ApplySettings.  <b>Apply Changes</b> and <b>Close</b> both save (the way the old window did on its cross).  <b>Reset Settings</b> (two presses) puts the visible settings back to their defaults.
    /// SidMenu owns it: it is the "Modal Settings" surface, shown over the title or over a paused game.</summary>
    public sealed class SidSettingsScreen : MonoBehaviour
    {
        public enum Section { Audio, Graphics, Controls, Accessibility }

        public static SidSettingsScreen Current { get; private set; }

        static PanelSettings panelSettings;
        UIDocument doc;
        Action closeAction;
        bool overWorld, bound, resetArmed;
        Section section = Section.Audio;
        string snapshot;
        int deviceCount;
        VisualElement root, card;
        ScrollView scroll;
        readonly Button[] tabs = new Button[4];
        Button reset, close, apply;
        Label resetText, applyText;
        readonly List<Action> refreshers = new List<Action>();
        IVisualElementScheduledItem armTimer, appliedTimer, devicePoll;

        // ------------------------------------------------------------ creation
        /// <summary>Build the screen's panel under <paramref name="parent"/>.  <paramref name="close"/> runs for Close (SidMenu saves and
        /// removes the screen); <paramref name="overWorld"/> shades the town behind it instead of showing the painted harbour.</summary>
        public static SidSettingsScreen Create(Transform parent, Action close, bool overWorld, Section start = Section.Audio)
        {
            var go = new GameObject("Modal Settings");
            go.SetActive(false);
            go.transform.SetParent(parent, false);
            var asset = Resources.Load<VisualTreeAsset>("UI/Settings/SidSettings");
            if (!asset) Debug.LogError("settings: Resources/UI/Settings/SidSettings.uxml is missing");
            var doc = go.AddComponent<UIDocument>();
            doc.panelSettings = Settings();
            doc.visualTreeAsset = asset;
            var screen = go.AddComponent<SidSettingsScreen>();
            screen.doc = doc; screen.closeAction = close; screen.overWorld = overWorld; screen.section = start;
            screen.snapshot = Snap();
            go.SetActive(true);
            return screen;
        }

        /// <summary>1920 x 1080 reference, scaled like the uGUI canvas (width and height weighted evenly).  Sorted above the uGUI canvas (10),
        /// so it covers the pause menu's surroundings and the HUD, and below the tutorial card (40).</summary>
        internal static PanelSettings Settings()
        {
            if (panelSettings) return panelSettings;
            panelSettings = ScriptableObject.CreateInstance<PanelSettings>();
            panelSettings.name = "Settings panel settings";
            panelSettings.hideFlags = HideFlags.HideAndDontSave;
            panelSettings.scaleMode = PanelScaleMode.ScaleWithScreenSize;
            panelSettings.referenceResolution = new Vector2Int(1920, 1080);
            panelSettings.screenMatchMode = PanelScreenMatchMode.MatchWidthOrHeight;
            panelSettings.match = 0.5f;
            panelSettings.sortingOrder = 20;
            panelSettings.themeStyleSheet = Resources.Load<ThemeStyleSheet>("UI/Settings/SidSettingsTheme");
            return panelSettings;
        }
        internal static PanelSettings PanelSettingsForAudit => Settings();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { panelSettings = null; Current = null; }

        static string Snap() => JsonUtility.ToJson(SidSave.Settings);

        // ------------------------------------------------------------ binding
        void OnEnable() { Current = this; bound = false; TryBind(); }
        void OnDisable()
        {
            if (Current == this) Current = null;
            bound = false; resetArmed = false;
        }
        void Update() { if (!bound) TryBind(); }

        void TryBind()
        {
            var top = doc ? doc.rootVisualElement : null;
            root = top?.Q("settings-root");
            if (root == null) return;
            bound = true;

            root.EnableInClassList("is-title", !overWorld);
            root.EnableInClassList("is-world", overWorld);
            var art = Resources.Load<Texture2D>(SidTitleScreen.BackgroundArt);               // the harbour, shared with the title and login
            if (art) root.Q("settings-background").style.backgroundImage = new StyleBackground(art);

            card = root.Q("settings-card");
            scroll = root.Q<ScrollView>("settings-scroll");
            string[] names = { "tab-audio", "tab-graphics", "tab-controls", "tab-accessibility" };
            for (int i = 0; i < tabs.Length; i++)
            {
                int k = i;
                tabs[i] = root.Q<Button>(names[i]);
                tabs[i].clicked += () => { SidAudio.Click(); Select((Section)k); };
            }
            reset = root.Q<Button>("reset-button"); resetText = root.Q<Label>("reset-text");
            close = root.Q<Button>("close-button"); apply = root.Q<Button>("apply-button"); applyText = root.Q<Label>("apply-text");
            reset.clicked += OnReset;
            close.clicked += () => { SidAudio.Click(); Close(); };
            apply.clicked += OnApply;
            scroll.contentContainer.RegisterCallback<GeometryChangedEvent>(_ => UpdateScrollClass());
            scroll.RegisterCallback<GeometryChangedEvent>(_ => UpdateScrollClass());
            root.RegisterCallback<KeyDownEvent>(OnKeyDown, TrickleDown.TrickleDown);

            Build(section, false);
            devicePoll = root.schedule.Execute(PollDevices).Every(1000);
        }

        void UpdateScrollClass()
        {
            if (scroll == null) return;
            bool scrolls = scroll.contentContainer.layout.height > scroll.contentViewport.layout.height + 0.5f;
            scroll.EnableInClassList("no-scroll", !scrolls);
        }

        /// <summary>A microphone plugged in or out while the Audio list is showing: redraw the Microphone selector.</summary>
        void PollDevices()
        {
            if (section == Section.Audio && SidVoice.Devices.Length != deviceCount) Build(section, true);
        }

        void OnKeyDown(KeyDownEvent e)
        {
            // Ctrl+Tab / Ctrl+Shift+Tab (and Page Up / Page Down on a tab) walk the four sections; plain Tab walks the controls
            if ((e.keyCode == KeyCode.Tab && e.ctrlKey) || ((e.keyCode == KeyCode.PageDown || e.keyCode == KeyCode.PageUp) && tabs.Any(t => t == root.panel?.focusController?.focusedElement)))
            {
                int dir = e.keyCode == KeyCode.PageUp || (e.keyCode == KeyCode.Tab && e.shiftKey) ? -1 : 1;
                Select((Section)(((int)section + dir + 4) % 4));
                e.StopPropagation(); e.PreventDefault();
            }
        }

        // ------------------------------------------------------------ sections
        void Select(Section s) { if (s == section && scroll.contentContainer.childCount > 0) return; Build(s, false); }

        void Close() { closeAction?.Invoke(); }

        void Build(Section s, bool keepScroll)
        {
            section = s;
            var offset = scroll.scrollOffset;
            for (int i = 0; i < tabs.Length; i++) tabs[i].EnableInClassList("is-selected", i == (int)s);
            var list = scroll.contentContainer;
            list.Clear(); refreshers.Clear();
            var set = SidSave.Settings;
            switch (s)
            {
                case Section.Audio: BuildAudio(list, set); break;
                case Section.Graphics: BuildGraphics(list, set); break;
                case Section.Controls: BuildControls(list, set); break;
                default: BuildAccessibility(list, set); break;
            }
            var bottom = new VisualElement { pickingMode = PickingMode.Ignore }; bottom.AddToClassList("sr-bottom"); list.Add(bottom);
            deviceCount = SidVoice.Devices.Length;
            RefreshAll(); UpdateApply();
            if (keepScroll) scroll.schedule.Execute(() => scroll.scrollOffset = new Vector2(0, Mathf.Min(offset.y, Mathf.Max(0, list.layout.height - scroll.contentViewport.layout.height)))).StartingIn(20);
            else scroll.scrollOffset = Vector2.zero;
        }

        void BuildAudio(VisualElement list, SidSettings s)
        {
            var general = Group(list, "General", true);
            Slider(general, "Music", () => s.music, v => { s.music = v; SidAudio.ApplySettings(); SidRadio.SettingsChanged(); });
            Slider(general, "Effects", () => s.sfx, v => { s.sfx = v; SidAudio.ApplySettings(); }, v => SidAudio.Click());       // a click when you let go: hear the level
            Slider(general, "Ambience", () => s.ambience, v => { s.ambience = v; SidAudio.ApplySettings(); });
            Switch(general, "Harbour Radio in Town", "Off", "On", () => s.radioOn, v => { s.radioOn = v; SidRadio.SettingsChanged(); });

            if (SidOnline.PersonalTown) return;
            var mic = Group(list, "Microphone", false);
            Slider(mic, "Volume", () => s.micGain / 2f, v => s.micGain = v * 2f);
            Selector(mic, "Microphone", () => new[] { "Default" }.Concat(SidVoice.Devices).ToArray(),
                () => string.IsNullOrEmpty(s.micDevice) ? 0 : Mathf.Max(0, Array.IndexOf(SidVoice.Devices, s.micDevice) + 1),
                i => SidVoice.UseDevice(i <= 0 || i > SidVoice.Devices.Length ? "" : SidVoice.Devices[i - 1]));
            Selector(mic, "Voice chat mode", () => new[] { "Push to talk", "Open mic" }, () => s.openMic ? 1 : 0, i => s.openMic = i == 1);
            Switch(mic, "Voice chat in online sessions", "Off", "On", () => s.voiceOn, v => s.voiceOn = v);

            var voice = Group(list, "Voice Chat", false);
            Slider(voice, "Microphone Volume", () => s.micGain / 2f, v => s.micGain = v * 2f);        // the same setting as Volume above: the two stay level
            Slider(voice, "Sensitivity", () => s.micSensitivity, v => s.micSensitivity = v);
            Slider(voice, "Players Voices", () => s.voice, v => { s.voice = v; SidVoiceSpeaker.ApplySettings(); });
        }

        // Quick Setup is a shorthand for the two settings below it: Low, Medium and High are (quality, frame rate) pairs; anything else is Custom
        static readonly (int quality, int fps)[] Presets = { (0, 30), (1, 60), (2, 60) };
        static readonly string[] QualityNames = { "Low", "Medium", "High" };
        static int Preset(SidSettings s) => Array.FindIndex(Presets, p => p.quality == s.quality && p.fps == (s.fps == 30 ? 30 : 60)) + 1;      // 0 = Custom

        void BuildGraphics(VisualElement list, SidSettings s)
        {
            var general = Group(list, "General", true);
            Selector(general, "Quick Setup", () => new[] { "Custom", "Low", "Medium", "High" }, () => Preset(s),
                i => { if (i > 0) { s.quality = Presets[i - 1].quality; s.fps = Presets[i - 1].fps; SidGame.ApplySettings(); } },
                (at, dir) => at == 0 ? (dir > 0 ? 1 : 3) : ((at - 1 + dir + 3) % 3) + 1);                  // Custom is a place to be shown, not one to step to
            Selector(general, "Frame Rate", () => new[] { "30 FPS", "60 FPS" }, () => s.fps == 30 ? 0 : 1, i => { s.fps = i == 0 ? 30 : 60; SidGame.ApplySettings(); });
            Selector(general, "Graphics Quality", () => QualityNames, () => Mathf.Clamp(s.quality, 0, 2), i => { s.quality = i; SidGame.ApplySettings(); },
                (at, dir) => Mathf.Clamp(at + dir, 0, 2));
            Switch(general, "Invert Camera", "No", "Yes", () => s.invertY, v => s.invertY = v);
            Selector(general, "Display Mode", () => new[] { "Windowed", "Full screen" }, () => s.fullscreen ? 1 : 0,
                i => SidGame.SetFullscreen(i == 1));
        }

        void BuildControls(VisualElement list, SidSettings s)
        {
            var general = Group(list, "General", true);
            Slider(general, "Mouse Sensitivity", () => s.mouse / 2f, v => s.mouse = Mathf.Max(.2f, v * 2f));
            Switch(general, "Always Jog", "No", "Yes", () => s.alwaysRun, v => s.alwaysRun = v);
        }

        static readonly float[] TextScales = { 0.8f, 1.0f, 1.2f, 1.4f };
        static readonly string[] TextNames = { "Small", "Default", "Large", "Extra Large" };
        static int NearestScale(float scale) { int best = 0; for (int i = 1; i < TextScales.Length; i++) if (Mathf.Abs(TextScales[i] - scale) < Mathf.Abs(TextScales[best] - scale)) best = i; return best; }

        void BuildAccessibility(VisualElement list, SidSettings s)
        {
            var general = Group(list, "General", true);
            Selector(general, "Minimap", () => new[] { "Off", "Turns", "North up" }, () => !s.showMinimap ? 0 : s.minimapNorthUp ? 2 : 1, i => { s.showMinimap = i > 0; s.minimapNorthUp = i == 2; });
            Selector(general, "Font Size", () => TextNames, () => NearestScale(s.textScale), i => { s.textScale = TextScales[i]; SidGame.ApplySettings(); }, (at, dir) => Mathf.Clamp(at + dir, 0, 3));
            Switch(general, "Reduce Motion", "No", "Yes", () => s.reduceMotion, v => s.reduceMotion = v);
            Switch(general, "Subtitles for Voices", "No", "Yes", () => s.subtitles, v => s.subtitles = v);
        }

        // ------------------------------------------------------------ rows
        static string Key(string label) => new string(label.ToLowerInvariant().Select(c => char.IsLetterOrDigit(c) ? c : '-').ToArray()).Trim('-');

        VisualElement Group(VisualElement list, string title, bool first)
        {
            var heading = new Label(title) { name = "title-" + Key(title), pickingMode = PickingMode.Ignore };
            heading.AddToClassList("sr-title"); if (first) heading.AddToClassList("sr-title--first");
            list.Add(heading);
            var cardBox = new VisualElement { name = "card-" + Key(title) };
            cardBox.AddToClassList("sr-card");
            list.Add(cardBox);
            return cardBox;
        }

        VisualElement Row(VisualElement cardBox, string label, bool isSwitch)
        {
            var row = new VisualElement { name = "row-" + Key(label) };
            row.AddToClassList("sr-row"); if (isSwitch) row.AddToClassList("sr-row--switch");
            var text = new Label(label) { name = "label", pickingMode = PickingMode.Ignore };
            text.AddToClassList("sr-label");
            row.Add(text);
            cardBox.Add(row);
            return row;
        }

        static VisualElement Control(VisualElement row)
        {
            var ctl = new VisualElement { name = "control", pickingMode = PickingMode.Ignore };
            ctl.AddToClassList("sr-ctl");
            row.Add(ctl);
            return ctl;
        }

        /// <summary>A step button: held down it repeats.</summary>
        static Button Step(bool left, Action act)
        {
            var b = new Button { name = left ? "step-left" : "step-right", focusable = true };
            b.AddToClassList("sr-btn"); b.AddToClassList("sr-step");
            var face = new VisualElement { pickingMode = PickingMode.Ignore }; face.AddToClassList("sr-step__face");
            var strip = new VisualElement { pickingMode = PickingMode.Ignore }; strip.AddToClassList("sr-step__strip"); face.Add(strip);
            b.Add(face);
            var icon = new VisualElement { pickingMode = PickingMode.Ignore }; icon.AddToClassList("sr-step__icon"); icon.AddToClassList(left ? "sr-step__icon--left" : "sr-step__icon--right");
            b.Add(icon);
            b.clickable = new Clickable(() => { SidAudio.Click(); act(); }, 400, 80);
            return b;
        }

        /// <summary>[<] slider [>]: the track is dragged or clicked, the arrows step by 5 %, Left / Right / Home / End work on the focused track.</summary>
        void Slider(VisualElement cardBox, string label, Func<float> get, Action<float> set, Action<float> released = null, float step = 0.05f)
        {
            var row = Row(cardBox, label, false); var ctl = Control(row);
            var track = new VisualElement { name = "track", focusable = true };
            track.AddToClassList("sr-track");
            var inner = new VisualElement { name = "inner", pickingMode = PickingMode.Ignore }; inner.AddToClassList("sr-track__inner");
            var fill = new VisualElement { name = "fill", pickingMode = PickingMode.Ignore }; fill.AddToClassList("sr-track__fill");
            inner.Add(fill); track.Add(inner);

            void Change(float v)
            {
                v = Mathf.Clamp01(Mathf.Round(v * 100f) / 100f);
                if (Mathf.Abs(v - get()) < 0.0005f) return;
                set(v); Touched();
            }
            var left = Step(true, () => Change(get() - step));
            var right = Step(false, () => Change(get() + step));
            ctl.Add(left); ctl.Add(track); ctl.Add(right);

            float FromPointer(IPointerEvent e) { float w = inner.layout.width; return w < 1 ? get() : inner.WorldToLocal(e.position).x / w; }
            track.RegisterCallback<PointerDownEvent>(e =>
            {
                if (e.button != 0 || !track.enabledInHierarchy) return;
                track.CapturePointer(e.pointerId); track.Focus(); Change(FromPointer(e)); e.StopPropagation();
            });
            track.RegisterCallback<PointerMoveEvent>(e => { if (track.HasPointerCapture(e.pointerId)) Change(FromPointer(e)); });
            track.RegisterCallback<PointerUpEvent>(e =>
            {
                if (!track.HasPointerCapture(e.pointerId)) return;
                track.ReleasePointer(e.pointerId); released?.Invoke(get()); e.StopPropagation();
            });
            track.RegisterCallback<KeyDownEvent>(e =>
            {
                float v = get(); bool used = true;
                switch (e.keyCode)
                {
                    case KeyCode.LeftArrow: case KeyCode.DownArrow: Change(v - step); break;
                    case KeyCode.RightArrow: case KeyCode.UpArrow: Change(v + step); break;
                    case KeyCode.Home: Change(0); break;
                    case KeyCode.End: Change(1); break;
                    default: used = false; break;
                }
                if (used) { e.StopPropagation(); e.PreventDefault(); }
            });
            refreshers.Add(() =>
            {
                float v = Mathf.Clamp01(get());
                fill.style.width = Length.Percent(v * 100f);
                left.SetEnabled(v > 0.001f); right.SetEnabled(v < 0.999f);
            });
        }

        /// <summary>[<] value [>]: the arrows step through the options (wrapping, unless <paramref name="move"/> says otherwise), pressing the value goes forward.</summary>
        void Selector(VisualElement cardBox, string label, Func<string[]> options, Func<int> get, Action<int> set, Func<int, int, int> move = null)
        {
            var row = Row(cardBox, label, false); var ctl = Control(row);
            var pill = new Button { name = "value", focusable = true };
            pill.AddToClassList("sr-btn"); pill.AddToClassList("sr-pill");
            var text = new Label { name = "value-text", pickingMode = PickingMode.Ignore }; text.AddToClassList("sr-text"); pill.Add(text);

            void Go(int dir)
            {
                var all = options(); if (all.Length < 2) return;
                int at = Mathf.Clamp(get(), 0, all.Length - 1);
                int to = move != null ? move(at, dir) : (at + dir + all.Length) % all.Length;
                if (to == at) return;
                set(to); Touched();
            }
            var left = Step(true, () => Go(-1));
            var right = Step(false, () => Go(1));
            pill.clicked += () => { SidAudio.Click(); Go(1); };
            ctl.Add(left); ctl.Add(pill); ctl.Add(right);
            refreshers.Add(() =>
            {
                var all = options();
                text.text = all.Length == 0 ? "" : all[Mathf.Clamp(get(), 0, all.Length - 1)];
                bool many = all.Length > 1;
                left.SetEnabled(many && (move == null || move(Mathf.Clamp(get(), 0, all.Length - 1), -1) != Mathf.Clamp(get(), 0, all.Length - 1)));
                right.SetEnabled(many && (move == null || move(Mathf.Clamp(get(), 0, all.Length - 1), 1) != Mathf.Clamp(get(), 0, all.Length - 1)));
                pill.SetEnabled(many);
            });
        }

        /// <summary>The On / Off (or Yes / No) switch: a dash when it is off, a green square when it is on.</summary>
        void Switch(VisualElement cardBox, string label, string off, string on, Func<bool> get, Action<bool> set)
        {
            var row = Row(cardBox, label, true);
            var b = new Button { name = "switch", focusable = true };
            b.AddToClassList("sr-btn"); b.AddToClassList("sr-switch");
            var mark = new VisualElement { pickingMode = PickingMode.Ignore }; mark.AddToClassList("sr-switch__mark");
            var text = new Label { name = "switch-text", pickingMode = PickingMode.Ignore }; text.AddToClassList("sr-text");
            b.Add(mark); b.Add(text);
            b.clicked += () => { SidAudio.Click(); set(!get()); Touched(); };
            row.Add(b);
            refreshers.Add(() => { bool v = get(); b.EnableInClassList("is-on", v); text.text = v ? on : off; });
        }

        void RefreshAll() { foreach (var r in refreshers) r(); }
        void Touched() { RefreshAll(); UpdateApply(); }
        internal void DisplayModeChanged() { if (bound && section == Section.Graphics) Touched(); }
        void UpdateApply() { }                       // Apply Changes always looks as designed (enabled); Dirty tells whether anything is unsaved

        // ------------------------------------------------------------ footer
        /// <summary>Save the settings and apply them everywhere (what Close also does).</summary>
        public void Commit()
        {
            SidSave.SaveSettings(); SidGame.ApplySettings();
            snapshot = Snap(); UpdateApply();
        }

        void OnApply()
        {
            SidAudio.Click(); Commit();
            applyText.text = "Applied!";
            appliedTimer?.Pause();
            appliedTimer = root.schedule.Execute(() => applyText.text = "Apply Changes");
            appliedTimer.StartingIn(1300);
        }

        /// <summary>Reset Settings needs a second press (within three seconds): it puts every setting shown here back to its default.</summary>
        void OnReset()
        {
            if (!resetArmed)
            {
                resetArmed = true; reset.AddToClassList("is-armed"); resetText.text = "Click to confirm";
                armTimer?.Pause(); armTimer = root.schedule.Execute(Disarm); armTimer.StartingIn(3000);
                return;
            }
            Disarm(); SidAudio.Click();
            ResetToDefaults();
            Build(section, true);
        }
        void Disarm()
        {
            resetArmed = false; armTimer?.Pause();
            if (reset == null) return;
            reset.RemoveFromClassList("is-armed"); resetText.text = "Reset Settings";
        }

        /// <summary>Every setting the four sections show goes back to what a fresh install has.  The player's name, id, friends and the
        /// settings with no row here (first-person view, voice range, microphone mute) are left alone.</summary>
        public static void ResetToDefaults()
        {
            var s = SidSave.Settings; var d = new SidSettings();
            s.music = d.music; s.sfx = d.sfx; s.ambience = d.ambience; s.voice = d.voice; s.mouse = d.mouse; s.textScale = d.textScale;
            s.invertY = d.invertY; s.reduceMotion = d.reduceMotion; s.subtitles = d.subtitles; s.alwaysRun = d.alwaysRun;
            s.showMinimap = d.showMinimap; s.minimapNorthUp = d.minimapNorthUp; s.quality = d.quality; s.fps = d.fps;
            if (s.fullscreen != d.fullscreen) SidGame.SetFullscreen(d.fullscreen);
            s.voiceOn = d.voiceOn; s.openMic = d.openMic; s.micGain = d.micGain; s.micSensitivity = d.micSensitivity; s.radioOn = d.radioOn;
            if (!string.IsNullOrEmpty(s.micDevice)) SidVoice.UseDevice("");
            SidGame.ApplySettings(); SidRadio.SettingsChanged(); SidVoiceSpeaker.ApplySettings();
        }

        // ------------------------------------------------------------ for the audits
        public bool Ready => bound;
        public Section ActiveSection => section;
        public bool ResetArmed => resetArmed;
        public bool Dirty => Snap() != snapshot;
        public VisualElement Root => root;
        public VisualElement Element(string name) => root?.Q(name);
        public VisualElement RowOf(string key) => scroll?.contentContainer.Q("row-" + key);
        public string TextOf(string name) => (Element(name) as TextElement)?.text;
        public string Diagnose()
        {
            if (!doc) return "no UIDocument";
            var top = doc.rootVisualElement;
            string kids = top == null ? "(no root)" : string.Join(",", top.Children().Select(c => c.name + "/" + c.GetType().Name));
            return "asset=" + (doc.visualTreeAsset ? doc.visualTreeAsset.name : "null") + " panelSettings=" + (doc.panelSettings ? "yes" : "null") + " theme=" + (doc.panelSettings && doc.panelSettings.themeStyleSheet ? "yes" : "null")
                + " enabled=" + isActiveAndEnabled + " rootChildren=[" + kids + "]";
        }
        public void ShowSection(Section s) => Select(s);
        public ScrollView List => scroll;

        /// <summary>Press a button the way the keyboard does (Enter on the focused button): false if it is disabled.</summary>
        public static bool Press(VisualElement e)
        {
            var b = e as Button;
            if (b == null || !b.enabledInHierarchy || b.resolvedStyle.display == DisplayStyle.None) return false;
            b.Focus();
            using (var ev = NavigationSubmitEvent.GetPooled()) { ev.target = b; b.SendEvent(ev); }
            return true;
        }
    }
}
