using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.UIElements;

namespace SidneyHarbor.Game
{
    /// <summary>Opt-in acceptance audit of the UI Toolkit title screen (-sidneyTitleScreenAudit &lt;folder&gt; -sidneySaveDir &lt;dir&gt;;
    /// add -sidneyRequireAccount to audit the signed-out title).  Writes checks.txt and screenshots to the folder: the layout against
    /// the approved 1920 x 1080 frame, the layout at other window shapes (the panel is drawn into a render texture of each size, so
    /// it works in the editor too), the button states, and what each button does.</summary>
    public sealed class SidTitleScreenAudit : MonoBehaviour
    {
        readonly List<string> lines = new List<string>();
        string folder; int failures, errors;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (SidSave.Arg("-sidneyTitleScreenAudit") != null && SidSave.Arg("-sidneySaveDir") != null)
                new GameObject("Title screen audit").AddComponent<SidTitleScreenAudit>();
        }

        void Awake()
        {
            folder = Path.GetFullPath(SidSave.Arg("-sidneyTitleScreenAudit")); Directory.CreateDirectory(folder);
            Application.logMessageReceived += Log; StartCoroutine(Run());
        }
        void OnDestroy() => Application.logMessageReceived -= Log;
        void Log(string message, string trace, LogType type)
        {
            if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert) { errors++; lines.Add("ERROR " + message); Flush(); }
            else if (type == LogType.Warning && (message.Contains("UIElements") || message.Contains("UI Toolkit") || message.Contains("USS") || message.Contains("UXML") || message.Contains("theme")))
                lines.Add("WARN " + message);
        }
        void Flush() => File.WriteAllLines(Path.Combine(folder, "checks.txt"), lines);
        void Check(bool ok, string label) { lines.Add((ok ? "PASS " : "FAIL ") + label); if (!ok) failures++; Flush(); }
        void Info(string text) { lines.Add("INFO " + text); Flush(); }

        static SidTitleScreen T => SidTitleScreen.Current;
        static Rect Box(string name) => T.Element(name).worldBound;

        IEnumerator Until(Func<bool> done, float seconds)
        {
            float end = Time.realtimeSinceStartup + seconds;
            while (!done() && Time.realtimeSinceStartup < end) yield return null;
        }

        // -sidneyTitleStandalone: the panel alone in an empty scene (no town), counting what each button calls
        bool standalone;
        readonly Dictionary<string, int> calls = new Dictionary<string, int>();
        void Count(string name) { calls.TryGetValue(name, out var n); calls[name] = n + 1; }

        IEnumerator Run()
        {
            standalone = SidSave.Arg("-sidneyTitleStandalone") != null;
            if (standalone)
            {
                var cam = new GameObject("Audit camera").AddComponent<Camera>(); cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(0.80f, 0.70f, 0.80f);
                var host = new GameObject("Audit host");
                SidTitleScreen.Create(host.transform, new SidTitleScreen.Actions
                {
                    singlePlayer = () => Count("single-player"), multiplayer = () => Count("multiplayer"), settings = () => Count("settings"),
                    quit = () => Count("exit"), tutorial = () => Count("tutorial"), account = () => Count("login-button")
                }, false);
            }
            yield return Until(() => (standalone || SidGame.I) && T != null && T.Ready, 120);
            Check(T != null && T.Ready, "the UI Toolkit title is up and its lettering is laid out");
            if (T == null || !T.Ready) { Finish(); yield break; }
            bool signedOut = !SidAccount.CanPlay;
            Info("mode: " + (signedOut ? "signed out (-sidneyRequireAccount)" : "signed in / automated") + ", window " + Screen.width + "x" + Screen.height);
            yield return new WaitForSecondsRealtime(2.2f);                        // the entrance finishes

            // ---- content
            Check(T.TextOf("single-player") == "Single Player" && T.TextOf("multiplayer") == "Play Together" && T.TextOf("settings") == "Settings" && T.TextOf("exit") == "Exit", "the four buttons carry the approved labels");
            Check(T.TextOf("logo-welcome") == "WELCOME TO", "the logo says WELCOME TO");
            Check(string.Concat(T.Letters.Select(l => l == null ? " " : l.text)) == "SIDNEY HARBOUR", "the arched lettering spells SIDNEY HARBOUR");
            Check(T.Visible("login-button") != SidAccount.Automated, "the top-left account button is shown (hidden only in automated runs)");
            Check(signedOut ? T.TextOf("login-button") == "Log In" : true, "the account button reads Log In when nobody is signed in");

            // ---- layout against the approved frame (valid when the panel is 16:9)
            yield return AuditLayout("window", 0, 0);
            yield return Shot("window");

            // ---- states
            yield return AuditStates();

            // ---- other window shapes, drawn into render textures
            foreach (var size in new[] { new Vector2Int(1920, 1080), new Vector2Int(1280, 720), new Vector2Int(1366, 768), new Vector2Int(2560, 1080), new Vector2Int(1024, 768), new Vector2Int(1280, 1024), new Vector2Int(960, 540), new Vector2Int(800, 600) })
                yield return AuditLayout(size.x + "x" + size.y, size.x, size.y);

            // ---- behaviour
            yield return AuditNavigation(signedOut);

            Check(errors == 0, "zero runtime errors");
            Finish();
        }

        // ------------------------------------------------------------ layout
        IEnumerator AuditLayout(string label, int w, int h)
        {
            RenderTexture rt = null;
            var settings = SidTitleScreen.PanelSettingsForAudit;
            if (w > 0 && !CanRender) { Info(label + ": skipped (no graphics device, the panel cannot be resized)"); yield break; }
            if (w > 0)
            {
                rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32) { name = "title audit " + label };
                settings.targetTexture = rt; settings.clearColor = true; settings.colorClearValue = new Color(0.80f, 0.70f, 0.80f, 1);
                yield return null; yield return null; yield return new WaitForSecondsRealtime(0.3f);
            }
            var root = T.Root.worldBound;
            Info(label + ": panel " + root.width.ToString("0") + "x" + root.height.ToString("0") + " logical px");
            string[] names = { "login-button", "single-player", "multiplayer", "settings", "exit" };
            var rects = new Dictionary<string, Rect>();
            foreach (var n in names) if (T.Visible(n)) rects[n] = Box(n);
            foreach (var kv in rects)
                Check(kv.Value.xMin >= root.xMin - 0.5f && kv.Value.yMin >= root.yMin - 0.5f && kv.Value.xMax <= root.xMax + 0.5f && kv.Value.yMax <= root.yMax + 0.5f, label + ": " + kv.Key + " is inside the screen");
            var keys = rects.Keys.ToArray();
            bool overlap = false;
            for (int i = 0; i < keys.Length; i++) for (int j = i + 1; j < keys.Length; j++) if (rects[keys[i]].Overlaps(rects[keys[j]])) { overlap = true; Info(label + ": " + keys[i] + " overlaps " + keys[j]); }
            Check(!overlap, label + ": no two buttons overlap");
            // text is never wider than its button
            foreach (var n in names.Where(T.Visible))
            {
                var te = T.Element(n) as TextElement; var size = te.MeasureTextSize(te.text, 0, VisualElement.MeasureMode.Undefined, 0, VisualElement.MeasureMode.Undefined);
                Check(size.x <= te.contentRect.width + 1, label + ": the label of " + n + " fits its button (" + size.x.ToString("0") + " of " + te.contentRect.width.ToString("0") + ")");
            }
            // the arched lettering: every letter on screen, above the buttons, and the logo clear of the Log In button
            var letters = T.Letters.Where(l => l != null).ToList();
            float lettersBottom = letters.Max(l => l.worldBound.yMax), lettersLeft = letters.Min(l => l.worldBound.xMin), lettersRight = letters.Max(l => l.worldBound.xMax);
            Check(letters.All(l => l.worldBound.xMin >= root.xMin && l.worldBound.xMax <= root.xMax && l.worldBound.yMin >= root.yMin), label + ": the lettering is inside the screen");
            Check(lettersBottom <= rects["single-player"].yMin + 4, label + ": the lettering stays above Single Player (" + lettersBottom.ToString("0") + " vs " + rects["single-player"].yMin.ToString("0") + ")");
            if (rects.ContainsKey("login-button")) Check(!rects["login-button"].Overlaps(Rect.MinMaxRect(lettersLeft, T.Element("logo-welcome").worldBound.yMin, lettersRight, lettersBottom)), label + ": Log In stays clear of the logo");
            Check(Mathf.Abs(rects["single-player"].center.x - root.center.x) < 1.5f && Mathf.Abs(rects["settings"].xMin - rects["single-player"].xMin) < 1.5f && Mathf.Abs(rects["exit"].xMax - rects["single-player"].xMax) < 1.5f, label + ": the menu is centred, the row as wide as the buttons above");
            Check(Mathf.Abs(rects["single-player"].width - rects["multiplayer"].width) < 0.5f && Mathf.Abs(rects["settings"].width - rects["exit"].width) < 0.5f, label + ": buttons of one kind are the same width");

            // 16:9: the numbers of the approved frame (1920 x 1080)
            if (Mathf.Abs(root.width / root.height - 16f / 9) < 0.01f)
            {
                float k = root.width / 1920f;
                void Near(string n, float x, float y, float width, float tol) =>
                    Check(rects.ContainsKey(n) && Mathf.Abs(rects[n].xMin / k - x) <= tol && Mathf.Abs(rects[n].yMin / k - y) <= tol && Mathf.Abs(rects[n].width / k - width) <= tol,
                        label + ": " + n + " sits where the Figma frame has it (" + (rects.ContainsKey(n) ? (rects[n].xMin / k).ToString("0") + "," + (rects[n].yMin / k).ToString("0") + " w" + (rects[n].width / k).ToString("0") : "missing") + " vs " + x + "," + y + " w" + width + ")");
                Near("single-player", 760, 437, 400, 6); Near("multiplayer", 760, 503, 400, 6); Near("settings", 760, 593, 194, 6); Near("exit", 966, 593, 194, 6);
                if (rects.ContainsKey("login-button")) Near("login-button", 204, 50, 180, 8);
            }
            if (rt != null)
            {
                yield return SaveTexture(rt, label);
                settings.targetTexture = null; settings.clearColor = false;
                rt.Release(); Destroy(rt);
                yield return null;
            }
        }

        // ------------------------------------------------------------ states
        IEnumerator AuditStates()
        {
            var b = T.Element("single-player") as Button;
            var restore = b.enabledSelf;
            b.SetEnabled(true); yield return null; yield return null;
            var normal = Snapshot(b);
            b.AddToClassList("is-hover"); yield return new WaitForSecondsRealtime(0.25f);
            var hover = Snapshot(b); b.RemoveFromClassList("is-hover");
            b.AddToClassList("is-pressed"); yield return new WaitForSecondsRealtime(0.25f);
            var pressed = Snapshot(b); b.RemoveFromClassList("is-pressed");
            b.Focus(); yield return new WaitForSecondsRealtime(0.25f);
            var focus = Snapshot(b); b.Blur();
            b.SetEnabled(false); yield return new WaitForSecondsRealtime(0.25f);
            var disabled = Snapshot(b);
            Info("states (translateY, bottom border, border colour, face colour): normal " + normal + " | hover " + hover + " | pressed " + pressed + " | focus " + focus + " | disabled " + disabled);
            Check(hover.y < normal.y && hover.bottom > normal.bottom, "Hover lifts the button and thickens its lip");
            Check(pressed.y > normal.y && pressed.bottom < normal.bottom, "Pressed pushes it down onto the lip");
            Check(focus.border != normal.border && focus.border.b > focus.border.r, "Focus draws the blue ring");
            Check(disabled.face != normal.face && disabled.border != normal.border && disabled.text != normal.text, "Disabled fades face, outline and text");
            yield return Shot("state-disabled");
            b.SetEnabled(restore); T.Refresh(); yield return null;
        }

        struct State
        {
            public float y, bottom; public Color border, face, text;
            public override string ToString() => y.ToString("0.#") + ", " + bottom.ToString("0.#") + ", " + ColorUtility.ToHtmlStringRGB(border) + ", " + ColorUtility.ToHtmlStringRGB(face);
        }
        static State Snapshot(VisualElement e) => new State { y = e.resolvedStyle.translate.y, bottom = e.resolvedStyle.borderBottomWidth, border = e.resolvedStyle.borderTopColor, face = e.resolvedStyle.backgroundColor, text = e.resolvedStyle.color };

        // ------------------------------------------------------------ navigation
        IEnumerator AuditNavigation(bool signedOut)
        {
            var game = SidGame.I;
            if (standalone)
            {
                // every button reaches its action once, and a disabled one reaches nothing
                foreach (var n in new[] { "login-button", "single-player", "multiplayer", "settings", "exit", "tutorial" })
                {
                    bool can = T.Enabled(n) && T.Visible(n);
                    bool pressed = T.Press(n); yield return null;
                    calls.TryGetValue(n, out var count);
                    Check(pressed == can && count == (can ? 1 : 0), "pressing " + n + (can ? " calls its action once" : " (disabled or hidden) calls nothing") + " (" + count + ")");
                }
                if (!signedOut) Check(T.Enabled("single-player") && T.Enabled("multiplayer") == SidOnline.PlayTogetherAvailable && T.Visible("multiplayer") && T.Visible("tutorial") && !T.Visible("play-hint"),
                    "signed in: Single Player is enabled, and Play Together " + (SidOnline.PlayTogetherAvailable ? "too" : "is there but greyed out (SH-088)"));
                else Check(!T.Enabled("single-player") && !T.Enabled("multiplayer") && T.Visible("play-hint") && T.Enabled("settings") && T.Enabled("exit"), "signed out: the play buttons are disabled with a hint, Settings and Exit work");
                yield break;
            }
            if (signedOut)
            {
                Check(!T.Enabled("single-player") && !T.Enabled("multiplayer"), "signed out: Single Player and Multiplayer are disabled");
                Check(!T.Press("single-player") && !T.Press("multiplayer"), "signed out: pressing a disabled button does nothing");
                Check(T.Visible("play-hint") && !T.Visible("tutorial"), "signed out: the hint is shown instead of the tutorial link");
                Check(T.Enabled("settings") && T.Enabled("exit"), "signed out: Settings and Exit still work");
                bool card = SidLoginScreen.Current != null;
                Check(card, "signed out: the login screen opens with the title");
                T.Press("login-button"); yield return new WaitForSecondsRealtime(0.4f);
                Check(SidLoginScreen.Current == null, "Log In closes the login screen");
                yield return Shot("signed-out-card-closed");
                T.Press("login-button"); yield return new WaitForSecondsRealtime(0.4f);
                Check(SidLoginScreen.Current != null, "Log In opens it again");
                yield return Shot("signed-out-card-open");
            }
            else
            {
                Check(T.Enabled("single-player") && T.Enabled("multiplayer"), "signed in: Single Player and Multiplayer are enabled");
                Check(T.Visible("tutorial") && !T.Visible("play-hint"), "signed in: the tutorial link is shown, the hint is not");

                // Play Together (SH-044): its own UI Toolkit screen (SidPlayTogetherAudit walks it)
                Check(T.Press("multiplayer"), "Play Together can be pressed");
                yield return new WaitForSecondsRealtime(0.8f);
                Check(game.Mode == SidGame.GameMode.Window && SidPlayTogetherScreen.Current != null, "Play Together opens its screen");
                yield return Shot("multiplayer-window");
                SidWindows.CloseTop(); yield return new WaitForSecondsRealtime(0.5f);
                Check(game.Mode == SidGame.GameMode.Menu && T != null && T.Ready && T.Visible("single-player"), "closing it returns to the title");

                // Single Player: a private town (only pressed when no real town would be created)
                if (!SidOnline.RelayAvailable)
                {
                    Check(T.Press("single-player"), "Single Player can be pressed");
                    yield return new WaitForSecondsRealtime(0.8f);
                    Check(game.Mode == SidGame.GameMode.Window && SidPlayTogetherScreen.Current != null, "Single Player opens the Play window (here: nothing to host on, so it says why)");
                    yield return Shot("single-player-window");
                    SidWindows.CloseTop(); yield return new WaitForSecondsRealtime(0.5f);
                    Check(game.Mode == SidGame.GameMode.Menu && T != null && T.Ready, "closing it returns to the title");
                }
                else Info("Single Player not pressed: this build can reach Unity Relay, and pressing it would open a real private town");

                // Settings
                Check(T.Press("settings"), "Settings can be pressed");
                yield return new WaitForSecondsRealtime(0.8f);
                Check(GameObject.Find("Modal Settings") != null && !GameObject.Find("Main menu"), "Settings opens, and the title steps aside");
                yield return Shot("settings");
                SidMenu.Back(); yield return new WaitForSecondsRealtime(0.8f);
                Check(T != null && T.Ready && T.Visible("settings") && game.Mode == SidGame.GameMode.Menu, "closing Settings returns to the title");
            }
            yield return Shot("end");
            Check(T.Enabled("exit") && T.Visible("exit"), "Exit is visible and enabled");
        }

        // ------------------------------------------------------------ capture
        static bool CanRender => SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null;

        IEnumerator Shot(string name)
        {
            if (!CanRender) yield break;                          // -nographics: layout checks only
            yield return new WaitForSecondsRealtime(0.4f);
            yield return new WaitForEndOfFrame();
            var image = ScreenCapture.CaptureScreenshotAsTexture();
            File.WriteAllBytes(Path.Combine(folder, name + "-" + Screen.width + "x" + Screen.height + ".png"), image.EncodeToPNG());
            Destroy(image);
        }

        IEnumerator SaveTexture(RenderTexture rt, string name)
        {
            yield return new WaitForEndOfFrame();
            var old = RenderTexture.active; RenderTexture.active = rt;
            var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGBA32, false);
            tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0); tex.Apply();
            RenderTexture.active = old;
            File.WriteAllBytes(Path.Combine(folder, "panel-" + name + ".png"), tex.EncodeToPNG());
            Destroy(tex);
        }

        void Finish()
        {
            Check(errors == 0, "no Unity errors were logged");
            // Exit last (it closes a player; in the editor it stops Play Mode, so the result is written first)
            if (!standalone && T != null && T.Enabled("exit")) { lines.Add("INFO pressing Exit"); Flush(); T.Press("exit"); }
            lines.Add("RESULT " + (failures == 0 ? "PASS" : "FAIL") + " failures=" + failures); Flush();
#if UNITY_EDITOR
            UnityEditor.EditorApplication.Exit(failures == 0 ? 0 : 1);
#else
            Application.Quit(failures == 0 ? 0 : 1);
#endif
        }
    }
}
