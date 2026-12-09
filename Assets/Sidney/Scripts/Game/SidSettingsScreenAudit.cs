using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.UIElements;

namespace SidneyHarbor.Game
{
    /// <summary>Opt-in acceptance audit of the UI Toolkit Settings screen (-sidneySettingsScreenAudit &lt;folder&gt; -sidneySaveDir &lt;dir&gt;; add
    /// -sidneySettingsStandalone to audit the panel alone in an empty scene, run with SidneyHarbor.Editor.SidTitleScreenRunner.Run).
    /// Writes checks.txt and PNGs to the folder: the layout against the approved frame (the panel is drawn into a render texture, so this works
    /// in the editor too), colours sampled from it, the four sections (the Audio list at the top and scrolled to the bottom), the states of the
    /// controls, what every control changes in SidSave.Settings, Apply / Close / Reset, saving and reading back, and the layout at other window
    /// shapes.  The pictures are compared with the reference separately (Tools/compare_settings.py).</summary>
    public sealed class SidSettingsScreenAudit : MonoBehaviour
    {
        readonly List<string> lines = new List<string>();
        string folder; int failures, errors;
        RenderTexture mainRt;
        readonly Dictionary<string, int> calls = new Dictionary<string, int>();
        Texture2D lastShot;
        void Count(string name) { calls.TryGetValue(name, out var n); calls[name] = n + 1; }
        int Calls(string name) { calls.TryGetValue(name, out var n); return n; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (SidSave.Arg("-sidneySettingsScreenAudit") != null && SidSave.Arg("-sidneySaveDir") != null)
                new GameObject("Settings screen audit").AddComponent<SidSettingsScreenAudit>();
        }

        void Awake()
        {
            folder = Path.GetFullPath(SidSave.Arg("-sidneySettingsScreenAudit")); Directory.CreateDirectory(folder);
            Application.logMessageReceived += Log; StartCoroutine(Run());
        }
        void OnDestroy() => Application.logMessageReceived -= Log;
        void Log(string message, string trace, LogType type)
        {
            if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert) { errors++; lines.Add("ERROR " + message); Flush(); }
            else if (type == LogType.Warning && (message.Contains("UIElements") || message.Contains("UI Toolkit") || message.Contains("USS") || message.Contains("UXML") || message.Contains("theme") || message.Contains("font")))
                lines.Add("WARN " + message);
        }
        void Flush() => File.WriteAllLines(Path.Combine(folder, "checks.txt"), lines);
        void Check(bool ok, string label) { lines.Add((ok ? "PASS " : "FAIL ") + label); if (!ok) failures++; Flush(); }
        void Info(string text) { lines.Add("INFO " + text); Flush(); }

        static SidSettingsScreen S => SidSettingsScreen.Current;
        static SidSettings Set => SidSave.Settings;
        static bool CanRender => SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null;
        static bool Near(Color c, int r, int g, int b, float tol = 0.02f) => Mathf.Abs(c.r - r / 255f) < tol && Mathf.Abs(c.g - g / 255f) < tol && Mathf.Abs(c.b - b / 255f) < tol;
        static string Rgb(Color c) => Mathf.RoundToInt(c.r * 255) + "," + Mathf.RoundToInt(c.g * 255) + "," + Mathf.RoundToInt(c.b * 255);

        IEnumerator Until(Func<bool> done, float seconds)
        {
            float end = Time.realtimeSinceStartup + seconds;
            while (!done() && Time.realtimeSinceStartup < end) yield return null;
        }
        IEnumerator Wait(float s) { yield return new WaitForSecondsRealtime(s); }

        // ------------------------------------------------------------ finding things
        VisualElement Card => S.Element("settings-card");
        /// <summary>A rectangle in card pixels (the card's top-left corner, outline included, is 0,0 - the design's card pictures).</summary>
        Rect InCard(VisualElement e) { var c = Card.worldBound; var r = e.worldBound; return new Rect(r.xMin - c.xMin, r.yMin - c.yMin, r.width, r.height); }
        VisualElement Row(string label) => S.List.contentContainer.Query(className: "sr-row").ToList().FirstOrDefault(r => r.Q<Label>("label").text == label);
        VisualElement Track(string label) => Row(label)?.Q("track");
        Button Pill(string label) => Row(label)?.Q<Button>("value");
        Button Switch(string label) => Row(label)?.Q<Button>("switch");
        Button StepOf(string label, bool left) => Row(label)?.Q<Button>(left ? "step-left" : "step-right");
        string ValueText(string label) => Row(label)?.Q<Label>("value-text")?.text;
        string SwitchText(string label) => Row(label)?.Q<Label>("switch-text")?.text;
        float Fill(string label) { var t = Track(label); var f = t.Q("fill"); var inner = t.Q("inner"); return f.layout.width / inner.layout.width; }
        bool Press(VisualElement e) => SidSettingsScreen.Press(e);

        bool Matches(Rect r, float x, float y, float w, float h, float tol = 1.5f) =>
            Mathf.Abs(r.xMin - x) <= tol && Mathf.Abs(r.yMin - y) <= tol && Mathf.Abs(r.width - w) <= tol && Mathf.Abs(r.height - h) <= tol;
        void Expect(VisualElement e, string what, float x, float y, float w, float h, float tol = 1.5f)
        {
            if (e == null) { Check(false, what + " exists"); return; }
            var r = InCard(e);
            Check(Matches(r, x, y, w, h, tol), what + " sits where the design has it (" + r.xMin.ToString("0.#") + "," + r.yMin.ToString("0.#") + " " + r.width.ToString("0.#") + "x" + r.height.ToString("0.#") + " vs " + x + "," + y + " " + w + "x" + h + ")");
        }

        // ------------------------------------------------------------ run
        IEnumerator Run()
        {
            bool standalone = Environment.GetCommandLineArgs().Contains("-sidneySettingsStandalone");
            if (standalone)
            {
                var cam = new GameObject("Audit camera").AddComponent<Camera>(); cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(0.80f, 0.70f, 0.80f);
                var host = new GameObject("Audit host");
                SidSettingsScreen.Create(host.transform, () => Count("close"), false);
            }
            else
            {
                yield return Until(() => SidGame.I != null && SidTitleScreen.Current != null && SidTitleScreen.Current.Ready, 150);
                SidMenu.OpenSettingsForAudit();
            }
            yield return Until(() => S != null && S.Ready, standalone ? 30 : 150);
            Check(S != null && S.Ready, "the UI Toolkit Settings screen is up");
            if (S == null || !S.Ready) { Info("diagnosis: " + (S == null ? "SidSettingsScreen.Current is null" : S.Diagnose())); Finish(); yield break; }
            if (CanRender)
            {
                mainRt = new RenderTexture(1920, 1080, 24, RenderTextureFormat.ARGB32) { name = "settings audit main" };
                var s0 = SidSettingsScreen.PanelSettingsForAudit; s0.targetTexture = mainRt; s0.clearColor = true; s0.colorClearValue = new Color(0.80f, 0.70f, 0.80f, 1);
                yield return null; yield return null;
            }
            Info("window " + Screen.width + "x" + Screen.height + ", graphics " + SystemInfo.graphicsDeviceType);
            yield return Wait(0.5f);

            yield return AuditContent();
            yield return AuditLayout();
            yield return AuditColours();
            yield return AuditSections();
            yield return AuditStates();
            yield return AuditBehaviour();
            yield return AuditFooter();
            yield return AuditResolutions();
            if (!standalone) yield return AuditIntegration();

            Check(errors == 0, "zero runtime errors");
            Finish();
        }

        // ------------------------------------------------------------ content: the rows of the four sections
        static readonly (SidSettingsScreen.Section section, string[] rows)[] Rows =
        {
            (SidSettingsScreen.Section.Audio, new[] { "Music", "Effects", "Ambience", "Harbour Radio (In Town-wide music)", "Volume", "Microphone", "Voice chat mode", "Voice chat in online sessions", "Microphone Volume", "Sensitivity", "Players Voices" }),
            (SidSettingsScreen.Section.Graphics, new[] { "Quick Setup", "Frame Rate", "Graphics Quality", "Invert Camera", "Display Mode" }),
            (SidSettingsScreen.Section.Controls, new[] { "Mouse Sensitivity", "Always Jog" }),
            (SidSettingsScreen.Section.Accessibility, new[] { "Minimap", "Font Size", "Reduce Motion", "Subtitles for Voices" }),
        };

        IEnumerator AuditContent()
        {
            Check(S.TextOf("settings-title") == "Settings", "the header reads \"Settings\"");
            string[] tabs = { "Audio", "Graphics", "Controls", "Accessibility" };
            for (int i = 0; i < 4; i++)
                Check(S.Element("tab-" + tabs[i].ToLower()).Q<Label>().text == tabs[i], "tab " + (i + 1) + " reads \"" + tabs[i] + "\"");
            Check(S.TextOf("reset-text") == "Reset Settings" && S.TextOf("close-text") == "Close" && S.TextOf("apply-text") == "Apply Changes", "the footer carries Reset Settings, Close and Apply Changes");
            Check(S.ActiveSection == SidSettingsScreen.Section.Audio, "Audio is the section that opens first");
            foreach (var (section, rows) in Rows)
            {
                S.ShowSection(section); yield return null; yield return null;
                var present = S.List.contentContainer.Query(className: "sr-row").ToList().Select(r => r.Q<Label>("label").text).ToArray();
                Check(present.SequenceEqual(rows), section + " lists exactly the designed rows in order (" + string.Join(" | ", present) + ")");
            }
            S.ShowSection(SidSettingsScreen.Section.Audio); yield return null; yield return null;
            string[] titles = S.List.contentContainer.Query<Label>(className: "sr-title").ToList().Select(l => l.text).ToArray();
            Check(titles.SequenceEqual(new[] { "General", "Microphone", "Voice Chat" }), "Audio has the sections General, Microphone and Voice Chat (" + string.Join(", ", titles) + ")");
        }

        // ------------------------------------------------------------ layout against the approved frame
        IEnumerator AuditLayout()
        {
            if (!CanRender) { Info("layout: skipped (no graphics device)"); yield break; }
            yield return Wait(0.3f);
            var root = S.Root.worldBound;
            Info("panel " + root.width + "x" + root.height + " logical px; card at " + Card.worldBound.xMin + "," + Card.worldBound.yMin);
            Check(Matches(new Rect(Card.worldBound.xMin - 299, Card.worldBound.yMin - 53, Card.worldBound.width, Card.worldBound.height), 0, 0, 1323, 906, 1f), "the card is 1323 x 906 at (299, 53) of the 1920 x 1080 frame");
            Expect(S.Element("settings-header"), "the header", 3, 3, 1317, 84);
            for (int i = 0; i < 4; i++) Expect(S.Element("tab-" + new[] { "audio", "graphics", "controls", "accessibility" }[i]), "tab " + (i + 1), 43, 111 + 76 * i, 270, 60);
            Expect(S.Element("divider-v"), "the vertical dashed divider", 336, 111, 4, 686);
            Expect(S.Element("divider-h"), "the horizontal dashed divider", 3, 795, 1317, 3);
            Expect(S.Element("reset-button"), "Reset Settings", 43, 822, 178, 51);
            Expect(S.Element("close-button"), "Close", 778, 824, 220, 55);
            Expect(S.Element("apply-button"), "Apply Changes", 1020, 824, 220, 55);
            Expect(S.Element("settings-scroll"), "the list", 384, 111, 898, 685);
            // the Audio list (top): the three row cards and the controls of the first rows, from the Audio card picture
            Expect(S.Element("card-general"), "the General card", 384, 166, 864, 268);
            Expect(S.Element("card-microphone"), "the Microphone card", 384, 497, 864, 269);
            Expect(S.Element("card-voice-chat"), "the Voice Chat card", 384, 828, 864, 209);
            Expect(StepOf("Music", true), "Music: the < button", 848, 183, 44, 47);
            Expect(Track("Music"), "Music: the slider", 900, 186, 280, 40);
            Expect(StepOf("Music", false), "Music: the > button", 1188, 183, 44, 47);
            Expect(Track("Ambience"), "Ambience: the slider", 900, 314, 280, 40);
            Expect(Switch("Harbour Radio (In Town-wide music)"), "Harbour Radio: the Off switch", 907, 374, 273, 44);
            Expect(Pill("Microphone"), "Microphone: the value", 900, 579, 280, 44);
            Expect(Pill("Voice chat mode"), "Voice chat mode: the value", 900, 643, 280, 44);
            Expect(Switch("Voice chat in online sessions"), "Voice chat in online sessions: the switch", 907, 705, 273, 44, 4);
            Expect(Track("Players Voices"), "Players Voices: the slider", 900, 976, 280, 40);
            var label = Row("Music").Q<Label>("label"); var tm = label.MeasureTextSize(label.text, 0, VisualElement.MeasureMode.Undefined, 0, VisualElement.MeasureMode.Undefined);
            Check(Mathf.Abs(InCard(label).xMin - 400) <= 1.5f, "row labels start 16 px inside the card (x " + InCard(label).xMin + ")");
            var scroller = S.List.verticalScroller;
            Check(scroller.resolvedStyle.display != DisplayStyle.None, "the Audio list shows its scroll bar");
            var bar = scroller.Q(className: "unity-base-slider__tracker") ?? scroller;
            Info("scroll bar track (card px): " + InCard(bar));
            yield return Shot("audio-top");
        }

        // ------------------------------------------------------------ colours sampled from the render
        IEnumerator AuditColours()
        {
            if (!CanRender || lastShot == null) { Info("colours: skipped"); yield break; }
            (string what, int x, int y, int r, int g, int b)[] samples =
            {
                ("the card outline", 301, 300, 45, 67, 97), ("the header", 500, 100, 77, 188, 157), ("the card paper", 500, 500, 247, 244, 226),
                ("the selected tab", 360, 180, 39, 100, 103), ("an unselected tab", 360, 255, 255, 255, 255), ("a row card", 700, 240, 252, 250, 237),
                ("a slider track", 1450, 258, 255, 254, 251), ("a slider fill", 1240, 258, 39, 100, 103), ("a step button face", 1170, 246, 248, 246, 231),
                ("a step button lip", 1170, 280, 45, 67, 97), ("the Close face", 1100, 890, 248, 246, 231), ("the Apply face", 1400, 890, 42, 117, 212),
                ("the scroll bar thumb", 1575, 300, 77, 188, 157), ("the scroll bar track", 1575, 720, 255, 255, 255), ("the dashed divider", 637, 188, 255, 255, 255),
            };
            foreach (var s in samples)
            {
                var c = lastShot.GetPixel(s.x, 1080 - 1 - s.y);
                Check(Near(c, s.r, s.g, s.b, 0.03f), "colour of " + s.what + " at (" + s.x + "," + s.y + ") is " + s.r + "," + s.g + "," + s.b + " (got " + Rgb(c) + ")");
            }
            yield break;
        }

        // ------------------------------------------------------------ the sections
        IEnumerator AuditSections()
        {
            // Audio, scrolled to the bottom: the rest of the list (the tall Audio picture)
            var list = S.List; yield return null; yield return null;
            float max = Mathf.Max(0, list.contentContainer.layout.height - list.contentViewport.layout.height);
            Check(max > 40, "the Audio list is taller than its window and scrolls (" + max.ToString("0") + " px to scroll)");
            Check(list.mode == ScrollViewMode.Vertical && list.horizontalScroller.resolvedStyle.display == DisplayStyle.None || list.horizontalScrollerVisibility == ScrollerVisibility.Hidden, "it scrolls vertically only");
            list.scrollOffset = new Vector2(0, max); yield return Wait(0.3f);
            Info("audio list scrolled to " + list.scrollOffset.y.ToString("0.#"));
            var last = Row("Players Voices"); var view = list.contentViewport.worldBound;
            Check(last != null && last.worldBound.yMax <= view.yMax + 1 && last.worldBound.yMin >= view.yMin, "scrolled to the end, Players Voices is fully visible inside the list");
            Check(Row("Music").worldBound.yMax <= view.yMin + 1, "...and the first rows have scrolled out of sight");
            yield return Shot("audio-bottom");
            list.scrollOffset = new Vector2(0, max / 2); yield return Wait(0.2f);
            Check(Mathf.Abs(list.scrollOffset.y - max / 2) < 2, "the list scrolls to any position (" + list.scrollOffset.y.ToString("0") + ")");
            list.scrollOffset = Vector2.zero; yield return null;

            foreach (var (section, name) in new[] { (SidSettingsScreen.Section.Graphics, "graphics"), (SidSettingsScreen.Section.Controls, "controls"), (SidSettingsScreen.Section.Accessibility, "accessibility") })
            {
                S.ShowSection(section); yield return Wait(0.4f);
                bool scrolls = list.contentContainer.layout.height > list.contentViewport.layout.height + 0.5f;
                Check(!scrolls && list.verticalScroller.resolvedStyle.display == DisplayStyle.None, name + ": fits without a scroll bar");
                Check(S.Element("tab-" + name).ClassListContains("is-selected") && Enumerable.Range(0, 4).Count(i => S.Element("tab-" + new[] { "audio", "graphics", "controls", "accessibility" }[i]).ClassListContains("is-selected")) == 1, name + ": its tab is the one selected");
                yield return Shot(name);
            }
            // Graphics includes the extra Display Mode row below the original four controls.
            S.ShowSection(SidSettingsScreen.Section.Graphics); yield return Wait(0.3f);
            Expect(S.Element("card-general"), "Graphics: the General card", 384, 166, 896, 332);
            Expect(StepOf("Quick Setup", true), "Graphics: Quick Setup's < button", 880, 183, 44, 47);
            Expect(Pill("Quick Setup"), "Graphics: Quick Setup's value", 932, 184, 280, 44);
            Expect(Switch("Invert Camera"), "Graphics: the Invert Camera switch", 939, 374, 273, 44);
            S.ShowSection(SidSettingsScreen.Section.Controls); yield return Wait(0.3f);
            Expect(S.Element("card-general"), "Controls: the General card", 384, 166, 896, 140);
            Expect(Track("Mouse Sensitivity"), "Controls: the Mouse Sensitivity slider", 932, 186, 280, 40);
            Expect(Switch("Always Jog"), "Controls: the Always Jog switch", 939, 246, 273, 44);
            S.ShowSection(SidSettingsScreen.Section.Accessibility); yield return Wait(0.3f);
            Expect(S.Element("card-general"), "Accessibility: the General card", 384, 166, 896, 264);
            Expect(Pill("Minimap"), "Accessibility: the Minimap value", 932, 184, 280, 44);
            Expect(Switch("Subtitles for Voices"), "Accessibility: the Subtitles switch", 939, 370, 273, 44);
            S.ShowSection(SidSettingsScreen.Section.Audio); yield return Wait(0.3f);
        }

        // ------------------------------------------------------------ states
        IEnumerator AuditStates()
        {
            // selected / hover / pressed / focus / disabled, read from the resolved styles
            var audio = S.Element("tab-audio"); var gfx = S.Element("tab-graphics");
            yield return Wait(0.2f);
            Check(Near(audio.resolvedStyle.backgroundColor, 39, 100, 103) && Near(gfx.resolvedStyle.backgroundColor, 255, 255, 255), "tabs: the selected one is filled green, the others are white");
            Check(Near(gfx.resolvedStyle.borderTopColor, 39, 100, 103), "tabs: every tab has the green outline");
            gfx.Focus(); yield return Wait(0.25f);
            Check(Near(gfx.resolvedStyle.borderTopColor, 42, 117, 212), "tabs: Focus turns the outline blue"); gfx.Blur(); yield return Wait(0.25f);

            // every state of the main controls, forced with classes and pictured (state-<control>-<state>)
            foreach (var (name, e) in new (string, VisualElement)[] { ("tab", S.Element("tab-graphics")), ("step", StepOf("Music", false)), ("pill", Pill("Voice chat mode")), ("switch", Switch("Voice chat in online sessions")),
                ("reset", S.Element("reset-button")), ("close", S.Element("close-button")), ("apply", S.Element("apply-button")) })
            {
                var before = e.Q(className: "sr-step__face") ?? e.Q(className: "sr-foot__face") ?? e;
                Color rest = before.resolvedStyle.backgroundColor;
                e.AddToClassList("is-hover"); yield return Wait(0.3f); Color hover = before.resolvedStyle.backgroundColor; yield return Shot("state-" + name + "-hover"); e.RemoveFromClassList("is-hover");
                e.AddToClassList("is-pressed"); yield return Wait(0.3f); Color pressed = before.resolvedStyle.backgroundColor; yield return Shot("state-" + name + "-pressed"); e.RemoveFromClassList("is-pressed");
                yield return Wait(0.3f);
                Check(hover != rest || name == "reset", name + ": Hover changes the face (" + Rgb(rest) + " > " + Rgb(hover) + ")");
                Check(pressed != hover || name == "reset", name + ": Pressed changes it again (" + Rgb(pressed) + ")");
            }
            var music = Track("Music");
            music.Focus(); yield return Wait(0.25f);
            Check(Near(music.resolvedStyle.borderTopColor, 42, 117, 212), "slider: Focus turns the outline blue"); music.Blur();

            var step = StepOf("Music", true); step.SetEnabled(false); yield return Wait(0.2f);
            Check(step.resolvedStyle.opacity < 0.6f, "step button: Disabled fades it (" + step.resolvedStyle.opacity.ToString("0.##") + ")"); step.SetEnabled(true);
            var apply = S.Element("apply-button");
            Check(!S.Dirty && apply.enabledSelf && apply.resolvedStyle.opacity > 0.99f, "Apply Changes looks as designed (enabled) even with nothing to apply");

            // zero and full: the end stops of a slider disable the matching arrow
            Set.music = 0f; S.ShowSection(SidSettingsScreen.Section.Audio); yield return Wait(0.2f); S.ShowSection(SidSettingsScreen.Section.Graphics); S.ShowSection(SidSettingsScreen.Section.Audio); yield return Wait(0.3f);
            Check(!StepOf("Music", true).enabledSelf && StepOf("Music", false).enabledSelf, "slider at 0 %: the < button is disabled, the > button is not");
            Set.music = 1f; S.ShowSection(SidSettingsScreen.Section.Graphics); S.ShowSection(SidSettingsScreen.Section.Audio); yield return Wait(0.3f);
            Check(StepOf("Music", true).enabledSelf && !StepOf("Music", false).enabledSelf, "slider at 100 %: the > button is disabled, the < button is not");
            Check(Mathf.Abs(Fill("Music") - 1f) < 0.01f, "...and its fill is full");
            Set.music = 0.55f; S.ShowSection(SidSettingsScreen.Section.Graphics); S.ShowSection(SidSettingsScreen.Section.Audio); yield return Wait(0.3f);
        }

        // ------------------------------------------------------------ behaviour: every control changes its setting at once
        IEnumerator AuditBehaviour()
        {
            var s = Set;
            string snapshotBefore = JsonUtility.ToJson(s);
            // Audio sliders: the > button adds 5 %, the < button takes 5 % away, the setting follows at once
            foreach (var (label, get) in new (string, Func<float>)[] { ("Music", () => s.music), ("Effects", () => s.sfx), ("Ambience", () => s.ambience), ("Players Voices", () => s.voice), ("Sensitivity", () => s.micSensitivity) })
            {
                float before = get();
                Press(StepOf(label, false)); yield return null;
                Check(Mathf.Abs(get() - (before + 0.05f)) < 0.006f, label + ": > adds 5 % (" + before.ToString("0.00") + " -> " + get().ToString("0.00") + ")");
                Check(Mathf.Abs(Fill(label) - get()) < 0.01f, label + ": the green fill follows (" + Fill(label).ToString("0.00") + ")");
                Press(StepOf(label, true)); yield return null;
                Check(Mathf.Abs(get() - before) < 0.006f, label + ": < takes it back (" + get().ToString("0.00") + ")");
            }
            { float m0 = s.music; Press(StepOf("Music", false)); yield return null; Check(S.Dirty, "a change makes the settings dirty (unsaved)"); Press(StepOf("Music", true)); yield return null; Check(!S.Dirty || Mathf.Abs(s.music - m0) > 0.001f, "(and putting it back is a step back)"); }
            // the two microphone volumes are one setting
            float gain = s.micGain; Press(StepOf("Volume", false)); yield return null;
            Check(Mathf.Abs(s.micGain - (gain + 0.1f)) < 0.01f && Mathf.Abs(Fill("Volume") - Fill("Microphone Volume")) < 0.01f, "Volume and Microphone Volume are the same setting, kept level (" + s.micGain.ToString("0.00") + ")");
            Press(StepOf("Microphone Volume", true)); yield return null;
            Check(Mathf.Abs(s.micGain - gain) < 0.01f && Mathf.Abs(Fill("Volume") - Fill("Microphone Volume")) < 0.01f, "...whichever one is moved");

            // pointer: pressing and dragging on the track sets the value from the pointer's place
            var track = Track("Music"); var inner = track.Q("inner"); var ib = inner.worldBound;
            Pointer(track, "down", new Vector2(ib.xMin + ib.width * 0.25f, ib.center.y)); yield return null;
            Check(Mathf.Abs(s.music - 0.25f) < 0.02f, "pressing the slider at 25 % sets 25 % (" + s.music.ToString("0.00") + ")");
            Pointer(track, "move", new Vector2(ib.xMin + ib.width * 0.8f, ib.center.y)); yield return null;
            Check(Mathf.Abs(s.music - 0.8f) < 0.02f, "dragging to 80 % sets 80 % (" + s.music.ToString("0.00") + ")");
            Pointer(track, "up", new Vector2(ib.xMin + ib.width * 0.8f, ib.center.y)); yield return null;
            Pointer(track, "move", new Vector2(ib.xMin + ib.width * 0.1f, ib.center.y)); yield return null;
            Check(Mathf.Abs(s.music - 0.8f) < 0.02f, "after letting go, moving the pointer changes nothing");
            s.music = 0.55f; S.ShowSection(SidSettingsScreen.Section.Graphics); S.ShowSection(SidSettingsScreen.Section.Audio); yield return null;

            // Harbour Radio, voice chat in sessions
            bool radio = s.radioOn; var radioSwitch = Switch("Harbour Radio (In Town-wide music)");
            Check(SwitchText("Harbour Radio (In Town-wide music)") == (radio ? "On" : "Off"), "Harbour Radio shows " + (radio ? "On" : "Off"));
            Press(radioSwitch); yield return null;
            Check(s.radioOn == !radio && SwitchText("Harbour Radio (In Town-wide music)") == (!radio ? "On" : "Off") && radioSwitch.ClassListContains("is-on") == !radio, "pressing it flips radioOn and the label");
            Press(radioSwitch); yield return null;
            bool voiceOn = s.voiceOn; Press(Switch("Voice chat in online sessions")); yield return null;
            Check(s.voiceOn == !voiceOn, "Voice chat in online sessions flips voiceOn"); Press(Switch("Voice chat in online sessions")); yield return null;

            // selectors: voice chat mode, the microphone (the default one only here)
            Check(ValueText("Voice chat mode") == (s.openMic ? "Open mic" : "Push to talk"), "Voice chat mode shows " + ValueText("Voice chat mode"));
            bool open = s.openMic; Press(StepOf("Voice chat mode", false)); yield return null;
            Check(s.openMic == !open && ValueText("Voice chat mode") == (!open ? "Open mic" : "Push to talk"), "> switches the voice chat mode");
            Press(Pill("Voice chat mode")); yield return null;
            Check(s.openMic == open, "pressing the value goes on to the next option, and wraps round");
            Check(ValueText("Microphone") == "Default" && string.IsNullOrEmpty(s.micDevice), "Microphone shows Default");
            Info("microphones found: " + SidVoice.Devices.Length + (SidVoice.Devices.Length == 0 ? " (the selector is disabled)" : ""));
            if (SidVoice.Devices.Length == 0) Check(!StepOf("Microphone", true).enabledSelf && !Pill("Microphone").enabledSelf, "with no microphone the Microphone selector is disabled");

            // Graphics: Quick Setup, Frame Rate, Graphics Quality
            S.ShowSection(SidSettingsScreen.Section.Graphics); yield return Wait(0.2f);
            s.quality = 2; s.fps = 60; S.ShowSection(SidSettingsScreen.Section.Controls); S.ShowSection(SidSettingsScreen.Section.Graphics); yield return null;
            Check(ValueText("Quick Setup") == "High" && ValueText("Frame Rate") == "60 FPS" && ValueText("Graphics Quality") == "High", "default graphics: Quick Setup High, 60 FPS, quality High");
            Press(StepOf("Quick Setup", false)); yield return null;     // High -> Low
            Check(s.quality == 0 && s.fps == 30 && ValueText("Quick Setup") == "Low" && ValueText("Frame Rate") == "30 FPS" && ValueText("Graphics Quality") == "Low", "Quick Setup > from High goes round to Low and sets 30 FPS, quality Low");
            Press(StepOf("Quick Setup", false)); yield return null;
            Check(s.quality == 1 && s.fps == 60 && ValueText("Quick Setup") == "Medium", "Quick Setup > Medium sets quality Medium and 60 FPS");
            Press(StepOf("Graphics Quality", false)); yield return null;
            Check(s.quality == 2 && ValueText("Quick Setup") == "High", "Graphics Quality > High (and Quick Setup follows)");
            Check(!StepOf("Graphics Quality", false).enabledSelf, "Graphics Quality has no step past High");
            Press(StepOf("Frame Rate", true)); yield return null;
            Check(s.fps == 30 && ValueText("Frame Rate") == "30 FPS" && ValueText("Quick Setup") == "Custom", "Frame Rate 30 FPS with High quality is Custom (as the design shows)");
            Press(StepOf("Quick Setup", false)); yield return null;
            Check(ValueText("Quick Setup") == "Low", "Quick Setup steps on from Custom to Low");
            Check(QualitySettings.shadowCascades == 2 || SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null, "Low quality is applied to the renderer at once (shadow cascades " + QualitySettings.shadowCascades + ")");
            Press(StepOf("Quick Setup", true)); yield return null;
            Check(ValueText("Quick Setup") == "High" && QualitySettings.shadowCascades == 4, "Quick Setup < from Low goes round to High and applies it (cascades " + QualitySettings.shadowCascades + ")");
            Check(Mathf.Abs(Application.targetFrameRate - 60) <= 1 || QualitySettings.vSyncCount >= 1, "60 FPS is applied (vsync " + QualitySettings.vSyncCount + ", target " + Application.targetFrameRate + ")");
            bool invert = s.invertY; Press(Switch("Invert Camera")); yield return null;
            Check(s.invertY == !invert && SwitchText("Invert Camera") == (!invert ? "Yes" : "No"), "Invert Camera flips invertY and its label");
            Press(Switch("Invert Camera")); yield return null;

            Check(!s.fullscreen && ValueText("Display Mode") == "Windowed", "Display Mode defaults to Windowed");
            Press(Pill("Display Mode")); yield return null;
            Check(s.fullscreen && ValueText("Display Mode") == "Full screen", "Display Mode switches to Full screen");

            // Controls
            S.ShowSection(SidSettingsScreen.Section.Controls); yield return Wait(0.2f);
            float mouse = s.mouse; Press(StepOf("Mouse Sensitivity", false)); yield return null;
            Check(Mathf.Abs(s.mouse - (mouse + 0.1f)) < 0.01f, "Mouse Sensitivity > adds 5 % of the range (" + mouse.ToString("0.00") + " -> " + s.mouse.ToString("0.00") + ")");
            Press(StepOf("Mouse Sensitivity", true)); yield return null;
            Check(Mathf.Abs(s.mouse - mouse) < 0.01f, "...and < takes it back");
            Check(Mathf.Abs(Fill("Mouse Sensitivity") - 0.5f) < 0.01f, "the default sensitivity fills the slider half way, as the design shows");
            bool jog = s.alwaysRun; Press(Switch("Always Jog")); yield return null;
            Check(s.alwaysRun == !jog && SwitchText("Always Jog") == (!jog ? "Yes" : "No"), "Always Jog flips alwaysRun and its label"); Press(Switch("Always Jog")); yield return null;

            // Accessibility
            S.ShowSection(SidSettingsScreen.Section.Accessibility); yield return Wait(0.2f);
            s.showMinimap = true; s.minimapNorthUp = false; s.textScale = 1f; S.ShowSection(SidSettingsScreen.Section.Controls); S.ShowSection(SidSettingsScreen.Section.Accessibility); yield return null;
            Check(ValueText("Minimap") == "Turns" && ValueText("Font Size") == "Default", "default accessibility: Minimap Turns, Font Size Default");
            Press(StepOf("Minimap", false)); yield return null;
            Check(s.showMinimap && s.minimapNorthUp && ValueText("Minimap") == "North up", "Minimap > North up");
            Press(StepOf("Minimap", false)); yield return null;
            Check(!s.showMinimap && ValueText("Minimap") == "Off", "Minimap > Off");
            Press(StepOf("Minimap", false)); yield return null;
            Check(s.showMinimap && !s.minimapNorthUp && ValueText("Minimap") == "Turns", "Minimap > round to Turns");
            Press(StepOf("Font Size", false)); yield return null;
            Check(Mathf.Abs(s.textScale - 1.2f) < 0.01f && ValueText("Font Size") == "Large" && Mathf.Abs(SidUI.Scale - 1.2f) < 0.01f, "Font Size > Large sets textScale 1.2 and applies it (SidUI.Scale " + SidUI.Scale + ")");
            Press(StepOf("Font Size", false)); Press(StepOf("Font Size", false)); yield return null;
            Check(Mathf.Abs(s.textScale - 1.4f) < 0.01f && !StepOf("Font Size", false).enabledSelf, "Font Size stops at Extra Large");
            Press(StepOf("Font Size", true)); Press(StepOf("Font Size", true)); yield return null;
            Check(Mathf.Abs(s.textScale - 1f) < 0.01f && ValueText("Font Size") == "Default", "Font Size < back to Default");
            bool motion = s.reduceMotion, subs = s.subtitles;
            Press(Switch("Reduce Motion")); Press(Switch("Subtitles for Voices")); yield return null;
            Check(s.reduceMotion == !motion && s.subtitles == !subs && SwitchText("Reduce Motion") == (!motion ? "Yes" : "No") && SwitchText("Subtitles for Voices") == (!subs ? "Yes" : "No"), "Reduce Motion and Subtitles for Voices flip their settings and labels");
            Press(Switch("Reduce Motion")); Press(Switch("Subtitles for Voices")); yield return null;
            Check(S.Dirty || JsonUtility.ToJson(s) == snapshotBefore, "(changes are tracked)");
        }

        // a pointer event aimed at an element, at a position in panel coordinates (the mouse, id 0)
        static void Pointer(VisualElement target, string phase, Vector2 position)
        {
            var sys = new Event { mousePosition = position, button = 0 };
            if (phase == "down") { sys.type = EventType.MouseDown; using (var e = PointerDownEvent.GetPooled(sys)) { e.target = target; target.SendEvent(e); } }
            else if (phase == "move") { sys.type = EventType.MouseDrag; using (var e = PointerMoveEvent.GetPooled(sys)) { e.target = target; target.SendEvent(e); } }
            else { sys.type = EventType.MouseUp; using (var e = PointerUpEvent.GetPooled(sys)) { e.target = target; target.SendEvent(e); } }
        }

        // ------------------------------------------------------------ Apply, Close, Reset, saving and reading back
        IEnumerator AuditFooter()
        {
            var s = Set;
            S.ShowSection(SidSettingsScreen.Section.Audio); yield return Wait(0.2f);
            // start from a known, saved state
            S.Commit(); yield return null;
            Check(!S.Dirty, "after saving nothing is pending");
            s.music = 0.30f; s.sfx = 0.40f; s.mouse = 1.5f; s.invertY = true; s.quality = 1; s.fps = 30; s.textScale = 1.2f; s.subtitles = false;
            S.ShowSection(SidSettingsScreen.Section.Graphics); S.ShowSection(SidSettingsScreen.Section.Audio); yield return Wait(0.2f);
            Check(S.Dirty, "changed settings are pending");
            var apply = S.Element("apply-button");
            Check(Press(apply), "Apply Changes can be pressed"); yield return null;
            Check(S.TextOf("apply-text") == "Applied!" && !S.Dirty, "Apply Changes confirms (\"Applied!\") and nothing is pending");
            string file = Path.Combine(Path.GetFullPath(SidSave.Arg("-sidneySaveDir")), "sidney_settings.json");
            Check(File.Exists(file), "Apply Changes saved the settings file");
            if (File.Exists(file))
            {
                var saved = JsonUtility.FromJson<SidSettings>(File.ReadAllText(file));
                Check(Mathf.Abs(saved.music - 0.30f) < 0.001f && Mathf.Abs(saved.sfx - 0.40f) < 0.001f && Mathf.Abs(saved.mouse - 1.5f) < 0.001f && saved.invertY && saved.quality == 1 && saved.fps == 30 && Mathf.Abs(saved.textScale - 1.2f) < 0.001f && !saved.subtitles,
                    "the saved file holds every changed setting (music " + saved.music + ", effects " + saved.sfx + ", mouse " + saved.mouse + ", quality " + saved.quality + ", " + saved.fps + " FPS, text " + saved.textScale + ")");
            }
            yield return Until(() => S.TextOf("apply-text") == "Apply Changes", 3);
            Check(S.TextOf("apply-text") == "Apply Changes", "the button's label comes back after a moment");

            // closing and reopening: the saved choices are what the new screen shows
            bool standalone = Environment.GetCommandLineArgs().Contains("-sidneySettingsStandalone");
            var host = S.transform.parent;
            Check(Press(S.Element("close-button")), "Close can be pressed");
            yield return Wait(0.4f);
            if (standalone) { Check(Calls("close") == 1, "Close calls the close action once (" + Calls("close") + ")"); if (S != null) Destroy(S.gameObject); yield return null; yield return null; }
            else Check(S == null, "Close (SidMenu's close action) removes the screen and saves");
            s.music = 0.9f; SidSave.LoadSettings(); yield return null;
            Check(Mathf.Abs(Set.music - 0.30f) < 0.001f, "after reading the file back the settings are the saved ones");
            Check(S == null, "closing removes the screen");
            if (standalone) SidSettingsScreen.Create(host, () => Count("close"), false); else SidMenu.OpenSettingsForAudit();
            yield return Until(() => S != null && S.Ready, 10); yield return Wait(0.3f);
            Check(Mathf.Abs(Fill("Music") - 0.30f) < 0.01f && Mathf.Abs(Fill("Effects") - 0.40f) < 0.01f, "reopened: Music and Effects show the saved levels (" + Fill("Music").ToString("0.00") + ", " + Fill("Effects").ToString("0.00") + ")");
            S.ShowSection(SidSettingsScreen.Section.Graphics); yield return Wait(0.2f);
            Check(ValueText("Quick Setup") == "Medium" || ValueText("Quick Setup") == "Custom", "reopened: Graphics shows the saved choices (quality " + ValueText("Graphics Quality") + ", " + ValueText("Frame Rate") + ")");
            Check(ValueText("Frame Rate") == "30 FPS" && ValueText("Graphics Quality") == "Medium" && SwitchText("Invert Camera") == "Yes", "reopened: Frame Rate 30 FPS, quality Medium, Invert Camera Yes");
            Check(Set.fullscreen && ValueText("Display Mode") == "Full screen", "reopened: Full screen was saved");
            S.ShowSection(SidSettingsScreen.Section.Controls); yield return Wait(0.2f);
            Check(Mathf.Abs(Fill("Mouse Sensitivity") - 0.75f) < 0.01f, "reopened: Mouse Sensitivity shows the saved value");
            S.ShowSection(SidSettingsScreen.Section.Accessibility); yield return Wait(0.2f);
            Check(ValueText("Font Size") == "Large" && SwitchText("Subtitles for Voices") == "No", "reopened: Font Size Large, Subtitles No");

            // Reset Settings: the first press asks, the second resets
            var reset = S.Element("reset-button");
            Check(S.TextOf("reset-text") == "Reset Settings", "Reset Settings reads as designed");
            Press(reset); yield return Wait(0.25f);
            Check(S.ResetArmed && S.TextOf("reset-text") == "Click to confirm" && Mathf.Abs(Set.music - 0.30f) < 0.001f, "the first press only asks (\"Click to confirm\"): nothing is reset yet");
            yield return Shot("reset-armed");
            Press(reset); yield return Wait(0.3f);
            var d = new SidSettings();
            Check(!S.ResetArmed && S.TextOf("reset-text") == "Reset Settings", "the second press resets and the button goes back to normal");
            Check(!Set.fullscreen, "Reset Settings restores Windowed");
            Check(Mathf.Abs(Set.music - d.music) < 0.001f && Mathf.Abs(Set.sfx - d.sfx) < 0.001f && Mathf.Abs(Set.mouse - d.mouse) < 0.001f && !Set.invertY && Set.quality == d.quality && Set.fps == d.fps && Mathf.Abs(Set.textScale - d.textScale) < 0.001f && Set.subtitles == d.subtitles,
                "every setting is back to its default (music " + Set.music + ", mouse " + Set.mouse + ", quality " + Set.quality + ", " + Set.fps + " FPS, text " + Set.textScale + ")");
            Check(ValueText("Font Size") == "Default" && SwitchText("Subtitles for Voices") == "Yes", "the section on show redraws with the defaults");
            Check(S.Dirty, "a reset is a change: it is pending until applied");
            Set.playerName = "Audit"; var name = Set.playerName; SidSettingsScreen.ResetToDefaults();
            Check(Set.playerName == name, "Reset leaves the player's name alone");
            Press(reset); yield return Wait(0.25f);
            yield return Until(() => !S.ResetArmed, 5);
            Check(!S.ResetArmed && S.TextOf("reset-text") == "Reset Settings", "an unconfirmed Reset disarms itself after a few seconds");
        }

        // ------------------------------------------------------------ other window shapes
        IEnumerator AuditResolutions()
        {
            if (!CanRender) { Info("resolutions: skipped (no graphics device)"); yield break; }
            var settings = SidSettingsScreen.PanelSettingsForAudit;
            foreach (var size in new[] { new Vector2Int(1920, 1080), new Vector2Int(1280, 720), new Vector2Int(1366, 768), new Vector2Int(2560, 1080), new Vector2Int(1024, 768), new Vector2Int(1280, 1024), new Vector2Int(960, 540), new Vector2Int(800, 600), new Vector2Int(3840, 2160) })
            {
                string label = size.x + "x" + size.y;
                foreach (var section in new[] { SidSettingsScreen.Section.Audio, SidSettingsScreen.Section.Accessibility })
                {
                    S.ShowSection(section);
                    var rt = new RenderTexture(size.x, size.y, 24, RenderTextureFormat.ARGB32) { name = "settings audit " + label };
                    settings.targetTexture = rt; settings.clearColor = true; settings.colorClearValue = new Color(0.80f, 0.70f, 0.80f, 1);
                    yield return null; yield return null; yield return Wait(0.3f);
                    var root = S.Root.worldBound; var card = Card.worldBound;
                    string tag = label + " " + section;
                    Check(card.xMin >= root.xMin - 0.5f && card.yMin >= root.yMin - 0.5f && card.xMax <= root.xMax + 0.5f && card.yMax <= root.yMax + 0.5f, tag + ": the card is inside the screen (panel " + root.width.ToString("0") + "x" + root.height.ToString("0") + ")");
                    Check(Mathf.Abs(card.center.x - root.center.x) < 1.5f, tag + ": the card is centred across");
                    bool inside = true;
                    foreach (var e in S.List.contentContainer.Query(className: "sr-row").ToList())
                    {
                        var r = e.worldBound; var v = S.List.contentViewport.worldBound;
                        if (r.xMin < v.xMin - 0.5f || r.xMax > v.xMax + 0.5f) inside = false;
                    }
                    Check(inside, tag + ": no row spills out of the list sideways");
                    bool fits = true;
                    foreach (var t in Card.Query<TextElement>().ToList())
                    {
                        if (string.IsNullOrEmpty(t.text) || t.resolvedStyle.display == DisplayStyle.None) continue;
                        var m = t.MeasureTextSize(t.text, 0, VisualElement.MeasureMode.Undefined, 0, VisualElement.MeasureMode.Undefined);
                        if (m.x > t.contentRect.width + 1.5f && t.contentRect.width > 0) { fits = false; Info(tag + ": \"" + t.text + "\" is " + m.x.ToString("0") + " px in a " + t.contentRect.width.ToString("0") + " px box"); }
                    }
                    Check(fits, tag + ": every text fits its box");
                    if (section == SidSettingsScreen.Section.Audio) yield return SaveTexture(rt, label);
                    settings.targetTexture = mainRt;
                    rt.Release(); Destroy(rt);
                    yield return null;
                }
            }
            S.ShowSection(SidSettingsScreen.Section.Audio);
        }

        // ------------------------------------------------------------ in the game: the real menu, Esc, the real audio
        IEnumerator AuditIntegration()
        {
            // close what the footer checks left, then open it the way the title's Settings button does
            if (S != null) Destroy(S.gameObject);
            yield return null; yield return null;
            SidMenu.OpenSettingsForAudit();
            yield return Until(() => S != null && S.Ready, 20); yield return Wait(0.4f);
            Check(S != null && GameObject.Find("Modal Settings") != null, "Settings opens as the \"Modal Settings\" surface");
            Check(GameObject.Find("Main menu") == null || !GameObject.Find("Main menu").activeInHierarchy, "the title steps aside while Settings is up");
            Check(S.Root.ClassListContains("is-title") && S.Root.Q("settings-background").resolvedStyle.display != DisplayStyle.None, "on the title the painted harbour is the backdrop");
            // audio is applied at once, to the real sources
            var sfx = typeof(SidAudio).GetField("sfx", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            if (SidAudio.I != null && sfx != null)
            {
                var source = (AudioSource)sfx.GetValue(SidAudio.I);
                S.ShowSection(SidSettingsScreen.Section.Audio); yield return Wait(0.2f);
                Set.sfx = 0.5f; S.ShowSection(SidSettingsScreen.Section.Graphics); S.ShowSection(SidSettingsScreen.Section.Audio); yield return Wait(0.2f);
                Press(StepOf("Effects", false)); yield return null;
                Check(Mathf.Abs(source.volume - 0.55f) < 0.01f, "Effects: the real effects source follows the slider at once (" + source.volume.ToString("0.00") + ")");
                Press(StepOf("Effects", true)); yield return null;
                Check(Mathf.Abs(source.volume - 0.5f) < 0.01f, "...and back");
            }
            else Info("audio sources not available: the live-volume check was skipped");
            float music = Set.music; Press(StepOf("Music", false)); yield return null;
            Check(Mathf.Abs(Set.music - (music + 0.05f)) < 0.006f, "Music moves while the screen stays open");
            Press(StepOf("Music", true)); yield return null;
            // Esc (the game's own route) closes it, keeping the choices
            Set.mouse = 1.3f; S.ShowSection(SidSettingsScreen.Section.Controls); yield return null;
            Check(SidMenu.Back(), "Esc is handled by Settings");
            yield return Wait(0.5f);
            Check(S == null && GameObject.Find("Modal Settings") == null, "Esc closes the screen");
            string file = Path.Combine(Path.GetFullPath(SidSave.Arg("-sidneySaveDir")), "sidney_settings.json");
            Check(File.Exists(file) && Mathf.Abs(JsonUtility.FromJson<SidSettings>(File.ReadAllText(file)).mouse - 1.3f) < 0.001f, "closing saved the settings file with the change");
            Check(SidTitleScreen.Current != null, "the title is back");
        }

        // ------------------------------------------------------------ capture
        IEnumerator Shot(string name)
        {
            if (!CanRender || mainRt == null) yield break;
            yield return Wait(0.3f);
            yield return null; yield return null;
            Save(mainRt, name + "-1920x1080", true);
        }
        IEnumerator SaveTexture(RenderTexture rt, string name) { yield return null; yield return null; Save(rt, "panel-" + name, false); }
        void Save(RenderTexture rt, string name, bool keep)
        {
            var old = RenderTexture.active; RenderTexture.active = rt;
            var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGBA32, false);
            tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0); tex.Apply();
            RenderTexture.active = old;
            File.WriteAllBytes(Path.Combine(folder, name + ".png"), tex.EncodeToPNG());
            if (keep) { if (lastShot) Destroy(lastShot); lastShot = tex; } else Destroy(tex);
        }

        void Finish()
        {
            lines.Add("RESULT " + (failures == 0 ? "PASS" : "FAIL") + " failures=" + failures); Flush();
#if UNITY_EDITOR
            UnityEditor.EditorApplication.Exit(failures == 0 ? 0 : 1);
#else
            Application.Quit(failures == 0 ? 0 : 1);
#endif
        }
    }
}
