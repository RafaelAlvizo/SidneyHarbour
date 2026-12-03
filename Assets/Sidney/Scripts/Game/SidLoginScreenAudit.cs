using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.UIElements;

namespace SidneyHarbor.Game
{
    /// <summary>Opt-in acceptance audit of the UI Toolkit login screen (-sidneyLoginScreenAudit &lt;folder&gt; -sidneySaveDir &lt;dir&gt;;
    /// add -sidneyLoginStandalone to audit the panel alone in an empty scene, run with SidneyHarbor.Editor.SidTitleScreenRunner.Run).
    /// Writes checks.txt and PNGs to the folder: the layout against the approved 1920 x 1080 frame "New" (the panel is drawn into a
    /// render texture, so this works in the editor too), the layout at other window shapes, the button and field states, the
    /// validation and error handling, and what each button does.  The pictures are compared with the reference separately
    /// (Tools/compare_login.ps1).</summary>
    public sealed class SidLoginScreenAudit : MonoBehaviour
    {
        readonly List<string> lines = new List<string>();
        string folder; int failures, errors;
        RenderTexture mainRt;                       // the panel is always drawn into a 1920 x 1080 texture: batch mode has no Game view to capture
        readonly Dictionary<string, int> calls = new Dictionary<string, int>();
        string forgotEmail;
        void Count(string name) { calls.TryGetValue(name, out var n); calls[name] = n + 1; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (SidSave.Arg("-sidneyLoginScreenAudit") != null && SidSave.Arg("-sidneySaveDir") != null)
                new GameObject("Login screen audit").AddComponent<SidLoginScreenAudit>();
        }

        void Awake()
        {
            folder = Path.GetFullPath(SidSave.Arg("-sidneyLoginScreenAudit")); Directory.CreateDirectory(folder);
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

        static SidLoginScreen L => SidLoginScreen.Current;
        static Rect Box(string name) => L.Element(name).worldBound;
        static bool CanRender => SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null;

        IEnumerator Until(Func<bool> done, float seconds)
        {
            float end = Time.realtimeSinceStartup + seconds;
            while (!done() && Time.realtimeSinceStartup < end) yield return null;
        }

        IEnumerator Run()
        {
            bool standalone = Environment.GetCommandLineArgs().Contains("-sidneyLoginStandalone");
            if (standalone)
            {
                var cam = new GameObject("Audit camera").AddComponent<Camera>(); cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(0.80f, 0.70f, 0.80f);
                var host = new GameObject("Audit host");
                SidLoginScreen.Create(host.transform, new SidLoginScreen.Actions
                {
                    back = () => Count("back"), signUp = () => Count("signup"), forgot = e => { Count("forgot"); forgotEmail = e; }
                });
            }
            yield return Until(() => (standalone || SidGame.I) && L != null && L.Ready, standalone ? 30 : 150);
            Check(L != null && L.Ready, "the UI Toolkit login screen is up");
            if (L == null || !L.Ready) { Info("diagnosis: " + (L == null ? "SidLoginScreen.Current is null; documents in scene: " + FindObjectsByType<UIDocument>(FindObjectsInactive.Include).Length : L.Diagnose())); Finish(); yield break; }
            if (CanRender)
            {
                mainRt = new RenderTexture(1920, 1080, 24, RenderTextureFormat.ARGB32) { name = "login audit main" };
                var s0 = SidLoginScreen.PanelSettingsForAudit; s0.targetTexture = mainRt; s0.clearColor = true; s0.colorClearValue = new Color(0.80f, 0.70f, 0.80f, 1);
                yield return null; yield return null;
            }
            Info("window " + Screen.width + "x" + Screen.height + ", graphics " + SystemInfo.graphicsDeviceType);
            yield return new WaitForSecondsRealtime(0.5f);                        // the first focus lands

            // ---- content
            Check(L.TextOf("login-title-1") == "Welcome Back," && L.TextOf("login-title-2") == "Neighbor!", "the heading reads \"Welcome Back, Neighbor!\"");
            Check(L.TextOf("email-label") == "Username or Email Address" && L.TextOf("password-label") == "Password", "the field labels are the approved ones");
            Check(L.TextOf("email-placeholder") == "you@example.com" && L.TextOf("password-placeholder") == "Enter your password", "the placeholders are the approved ones");
            Check(L.TextOf("back-text") == "Back" && L.TextOf("forgot-button") == "Forgot your password?" && L.TextOf("login-text") == "Log In"
                && L.TextOf("signup-prompt") == "Don’t have an Account?" && L.TextOf("signup-text") == "Sign Up", "Back, Forgot your password?, Log In, Don't have an Account? and Sign Up carry the approved wording");
            Check(L.Visible("avatar-grandma") && L.Visible("avatar-grandpa") && L.Visible("login-background"), "the harbour and both neighbours are shown");
            Check(L.PasswordHidden, "the password starts masked");

            // ---- layout against the approved frame, then other window shapes
            yield return AuditLayout("1920x1080", 1920, 1080, true);
            yield return Shot("login-1920x1080");
            foreach (var size in new[] { new Vector2Int(1280, 720), new Vector2Int(1366, 768), new Vector2Int(2560, 1080), new Vector2Int(1024, 768), new Vector2Int(1280, 1024), new Vector2Int(960, 540), new Vector2Int(800, 600), new Vector2Int(3840, 2160) })
                yield return AuditLayout(size.x + "x" + size.y, size.x, size.y, false);

            // ---- states
            yield return AuditStates();

            // ---- behaviour
            yield return AuditBehaviour(standalone);
            if (!standalone) yield return AuditIntegration();

            Check(errors == 0, "zero runtime errors");
            Finish();
        }

        // ------------------------------------------------------------ layout
        static readonly (string name, float x, float y, float w, float h)[] Frame =
        {
            ("back-button", 254, 225, 72, 24), ("email-field", 230, 450, 500, 54), ("password-field", 230, 556, 500, 54), ("forgot-button", 550, 618, 180, 20),
            ("login-button", 230, 672, 500, 56), ("signup-button", 395, 813, 170, 54), ("avatar-grandma", 1209, 594, 170, 170), ("avatar-grandpa", 1608, 484, 192, 192),
        };

        IEnumerator AuditLayout(string label, int w, int h, bool compare)
        {
            if (!CanRender) { Info(label + ": skipped (no graphics device, the panel cannot be resized)"); yield break; }
            var settings = SidLoginScreen.PanelSettingsForAudit;
            var rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32) { name = "login audit " + label };
            settings.targetTexture = rt; settings.clearColor = true; settings.colorClearValue = new Color(0.80f, 0.70f, 0.80f, 1);
            yield return null; yield return null; yield return new WaitForSecondsRealtime(0.3f);

            var root = L.Root.worldBound;
            Info(label + ": panel " + root.width.ToString("0") + "x" + root.height.ToString("0") + " logical px");
            string[] names = { "back-button", "login-title-1", "email-field", "password-field", "eye-button", "forgot-button", "login-button", "signup-prompt", "signup-button" };
            var rects = names.ToDictionary(n => n, n => Box(n));
            foreach (var kv in rects)
                Check(kv.Value.xMin >= root.xMin - 0.5f && kv.Value.yMin >= root.yMin - 0.5f && kv.Value.xMax <= root.xMax + 0.5f && kv.Value.yMax <= root.yMax + 0.5f, label + ": " + kv.Key + " is inside the screen");
            // the form stays in the left half, the neighbours in the right half; nothing overlaps
            Check(names.All(n => rects[n].xMax <= root.center.x + 0.5f), label + ": the whole form sits in the left half");
            Check(Box("avatar-grandma").xMin >= root.center.x && Box("avatar-grandpa").xMax <= root.xMax + 0.5f && Box("avatar-grandpa").yMin >= root.yMin && Box("avatar-grandma").yMax <= root.yMax, label + ": the neighbours sit on the picture, inside the screen");
            var keys = names.Where(n => n != "eye-button").ToArray();      // the eye sits inside its field on purpose
            bool overlap = false;
            for (int i = 0; i < keys.Length; i++) for (int j = i + 1; j < keys.Length; j++) if (rects[keys[i]].Overlaps(rects[keys[j]])) { overlap = true; Info(label + ": " + keys[i] + " overlaps " + keys[j]); }
            Check(!overlap, label + ": no two elements of the form overlap");
            Check(rects["eye-button"].xMin >= rects["password-field"].xMin && rects["eye-button"].xMax <= rects["password-field"].xMax && rects["eye-button"].yMin >= rects["password-field"].yMin && rects["eye-button"].yMax <= rects["password-field"].yMax, label + ": the eye icon sits inside the password field");
            Check(Mathf.Abs(rects["email-field"].width - 500) < 2.5f && Mathf.Abs(rects["password-field"].width - 500) < 2.5f && Mathf.Abs(rects["login-button"].width - 500) < 2.5f, label + ": fields and Log In are 500 wide (" + rects["email-field"].width.ToString("0.##") + ", " + rects["password-field"].width.ToString("0.##") + ", " + rects["login-button"].width.ToString("0.##") + ")");
            Check(Mathf.Abs(rects["login-button"].center.x - rects["signup-button"].center.x) < 1.5f && Mathf.Abs(rects["login-button"].center.x - root.width / 4) < 1.5f, label + ": the form is centred in the left half, Sign Up centred under it (" + rects["login-button"].center.x.ToString("0.##") + ", " + rects["signup-button"].center.x.ToString("0.##") + " vs " + (root.width / 4).ToString("0.##") + ")");
            // text is never wider than its box
            foreach (var n in new[] { "back-text", "login-title-1", "email-label", "password-label", "forgot-button", "login-text", "signup-prompt", "signup-text" })
            {
                var te = L.Element(n) as TextElement; var size = te.MeasureTextSize(te.text, 0, VisualElement.MeasureMode.Undefined, 0, VisualElement.MeasureMode.Undefined);
                Check(size.x <= Mathf.Max(te.contentRect.width, 500) + 1, label + ": \"" + te.text + "\" fits (" + size.x.ToString("0") + " px)");
            }

            // 16:9: the numbers of the approved frame (1920 x 1080)
            if (compare && Mathf.Abs(root.width / root.height - 16f / 9) < 0.01f)
            {
                float k = root.width / 1920f;
                foreach (var f in Frame)
                {
                    var r = Box(f.name);
                    float tol = f.name == "forgot-button" ? 6 : 1.5f;
                    Check(Mathf.Abs(r.xMin / k - f.x) <= tol && Mathf.Abs(r.yMin / k - f.y) <= tol && Mathf.Abs(r.width / k - f.w) <= tol && Mathf.Abs(r.height / k - f.h) <= tol,
                        label + ": " + f.name + " sits where the frame has it (" + (r.xMin / k).ToString("0.#") + "," + (r.yMin / k).ToString("0.#") + " " + (r.width / k).ToString("0.#") + "x" + (r.height / k).ToString("0.#")
                        + " vs " + f.x + "," + f.y + " " + f.w + "x" + f.h + ")");
                }
            }
            yield return SaveTexture(rt, label);
            settings.targetTexture = mainRt;
            rt.Release(); Destroy(rt);
            yield return null;
        }

        // ------------------------------------------------------------ states
        struct State
        {
            public float y, bottom; public Color border, face, text;
            public override string ToString() => y.ToString("0.#") + ", " + bottom.ToString("0.#") + ", " + ColorUtility.ToHtmlStringRGB(border) + ", " + ColorUtility.ToHtmlStringRGB(face);
        }
        static State Snapshot(VisualElement e) => new State { y = e.resolvedStyle.translate.y, bottom = e.resolvedStyle.borderBottomWidth, border = e.resolvedStyle.borderTopColor, face = e.resolvedStyle.backgroundColor, text = e.resolvedStyle.color };

        IEnumerator AuditStates()
        {
            // the two push buttons: Default / Hover / Pressed / Focus / Disabled (hover and pressed are forced with the .is-hover and
            // .is-pressed classes that mirror the :hover and :active rules)
            foreach (var name in new[] { "login-button", "signup-button" })
            {
                var b = L.Element(name) as Button;
                yield return null; yield return null;
                var normal = Snapshot(b);
                b.AddToClassList("is-hover"); yield return Until(() => Snapshot(b).y < normal.y - 1.9f && Snapshot(b).bottom > normal.bottom + 1.9f, 4);
                var hover = Snapshot(b); yield return Shot("state-" + name + "-hover"); b.RemoveFromClassList("is-hover");
                b.AddToClassList("is-pressed"); yield return Until(() => Snapshot(b).y > normal.y + 2.9f, 4);
                var pressed = Snapshot(b); yield return Shot("state-" + name + "-pressed"); b.RemoveFromClassList("is-pressed");
                b.Focus(); yield return Until(() => Snapshot(b).border != normal.border && Snapshot(b).y == normal.y && Snapshot(b).bottom == normal.bottom, 4);
                var focus = Snapshot(b); yield return Shot("state-" + name + "-focus"); b.Blur();
                b.SetEnabled(false); yield return Until(() => Snapshot(b).face != normal.face, 4);
                var disabled = Snapshot(b); yield return Shot("state-" + name + "-disabled"); b.SetEnabled(true);
                yield return Until(() => Snapshot(b).face == normal.face && Snapshot(b).border == normal.border, 4);
                Info(name + " states (translateY, bottom border, border colour, face colour): normal " + normal + " | hover " + hover + " | pressed " + pressed + " | focus " + focus + " | disabled " + disabled);
                Check(hover.y < normal.y && hover.bottom > normal.bottom, name + ": Hover lifts the button and thickens its lip");
                Check(pressed.y > normal.y && pressed.bottom < normal.bottom, name + ": Pressed pushes it down onto the lip");
                Check(focus.border != normal.border, name + ": Focus changes the outline");
                Check(disabled.face != normal.face && disabled.border != normal.border, name + ": Disabled changes face and outline");
            }
            // fields: focus grows the blue outline, error turns it red
            var field = L.Element("email-field"); var frame = L.Element("email-frame");
            var rest = frame.resolvedStyle.borderTopColor; var restBox = frame.worldBound;
            (L.Element("email-input") as TextField).Focus(); yield return Until(() => Mathf.Abs(frame.worldBound.width - restBox.width - 4) < 0.6f, 4);
            var focused = frame.resolvedStyle.borderTopColor; var focusBox = frame.worldBound;
            Check(focused.b > focused.r && focused != rest, "a focused field gets the blue outline");
            Check(Mathf.Abs(focusBox.width - restBox.width - 4) < 0.6f && Mathf.Abs(focusBox.height - restBox.height - 4) < 0.6f, "a focused field grows 2 px all round (" + restBox.width + "x" + restBox.height + " > " + focusBox.width + "x" + focusBox.height + ")");
            yield return Shot("state-field-focused");
            (L.Element("email-input") as TextField).Blur();
            field.AddToClassList("is-error"); yield return Until(() => frame.resolvedStyle.borderTopColor.r > frame.resolvedStyle.borderTopColor.b, 4);
            var error = frame.resolvedStyle.borderTopColor;
            Check(error.r > error.b && error != rest, "a field in error gets the red outline");
            yield return Shot("state-field-error");
            field.RemoveFromClassList("is-error"); yield return null;
        }

        // ------------------------------------------------------------ behaviour
        IEnumerator AuditBehaviour(bool standalone)
        {
            // typing and masking
            L.Email = "neighbour@example.com"; L.Password = "s3cret-Pass";
            yield return null;
            Check(L.Email == "neighbour@example.com" && L.Password == "s3cret-Pass", "both fields accept input");
            Check(!L.Visible("email-placeholder") && !L.Visible("password-placeholder"), "the placeholders step aside once something is typed");
            Check(L.PasswordHidden, "the typed password is masked");
            yield return Shot("typed-masked");
            L.Press("eye-button"); yield return null;
            Check(!L.PasswordHidden && L.Element("eye-button").ClassListContains("is-shown"), "the eye shows the password");
            yield return Shot("typed-revealed");
            L.Press("eye-button"); yield return null;
            Check(L.PasswordHidden, "the eye hides it again");
            L.Email = ""; L.Password = ""; yield return null;
            Check(L.Visible("email-placeholder") && L.Visible("password-placeholder"), "the placeholders come back when the fields are emptied");

            // validation (nothing is sent)
            L.Press("login-button"); yield return new WaitForSecondsRealtime(0.4f);
            Check(L.Message.Contains("email") && L.Element("email-field").ClassListContains("is-error") && !L.Busy, "an empty form is refused with a message on the email field: \"" + L.Message + "\"");
            yield return Shot("error-empty");
            L.Email = "just-a-nametag"; yield return new WaitForSecondsRealtime(0.3f);
            L.Press("login-button"); yield return new WaitForSecondsRealtime(0.4f);
            Check(L.Message.Contains("email address") && L.Element("email-field").ClassListContains("is-error"), "a nametag instead of an email is refused clearly: \"" + L.Message + "\"");
            L.Email = "not@valid"; yield return new WaitForSecondsRealtime(0.3f);
            L.Press("login-button"); yield return new WaitForSecondsRealtime(0.4f);
            Check(L.Message.Contains("doesn't look like an email"), "a malformed email is refused: \"" + L.Message + "\"");
            L.Email = "neighbour@example.com"; yield return new WaitForSecondsRealtime(0.3f);
            L.Press("login-button"); yield return new WaitForSecondsRealtime(0.4f);
            Check(L.Message.Contains("password") && L.Element("password-field").ClassListContains("is-error") && !L.Element("email-field").ClassListContains("is-error"), "a missing password is refused on the password field: \"" + L.Message + "\"");
            L.Password = "x"; yield return new WaitForSecondsRealtime(0.3f);
            Check(L.Message == "" && !L.Element("password-field").ClassListContains("is-error"), "typing again clears the error");

            // a real attempt through the account system: shows the loading state, then the answer
            L.Email = "sidney-login-audit-nobody@example.com"; L.Password = "definitely-not-the-password"; yield return null;
            L.Press("login-button");                                  // the loading state is set synchronously, before the answer can arrive
            Check(L.Busy && L.TextOf("login-text") == "Logging in…" && !L.Enabled("login-button") && !L.Enabled("email-input"), "while signing in the button says \"Logging in…\" and the form is locked");
            yield return null; yield return null;
            yield return Shot("loading");
            yield return Until(() => !L.Busy, 45);
            Check(!L.Busy && L.TextOf("login-text") == "Log In" && L.Enabled("login-button"), "the form unlocks when the answer arrives");
            Check(L.Message.Length > 0, "the answer is shown under Log In: \"" + L.Message + "\"");
            if (SidFirebase.Configured && !L.Message.Contains("Can't reach"))
                Check(L.Message.Contains("don't match") && L.Element("email-field").ClassListContains("is-error") && L.Element("password-field").ClassListContains("is-error"), "invalid credentials show \"" + L.Message + "\" with both fields outlined");
            else Info("no account server reachable from here (" + (SidFirebase.Configured ? "offline" : "not configured") + "): the invalid-credentials answer was not exercised");
            yield return Shot("error-answer");

            // navigation (standalone: the audit's own counters; in the game the real destinations are checked by AuditIntegration)
            if (!standalone) yield break;
            foreach (var n in new[] { "back-button", "signup-button", "forgot-button" })
            {
                bool pressed = L.Press(n); yield return null;
                string key = n == "back-button" ? "back" : n == "signup-button" ? "signup" : "forgot";
                calls.TryGetValue(key, out var count);
                Check(pressed && count == 1, "pressing " + n + " calls its action once (" + count + ")");
            }
            Check(forgotEmail == "sidney-login-audit-nobody@example.com", "Forgot your password? carries the typed email to the reset form (\"" + forgotEmail + "\")");
        }

        // ------------------------------------------------------------ in the game: the real destinations
        static UnityEngine.UI.Button UButton(string name) => SidUI.RootRT.GetComponentsInChildren<UnityEngine.UI.Button>().FirstOrDefault(b => b.gameObject.activeInHierarchy && (b.name == name || b.name == "Button " + name));
        static UnityEngine.UI.InputField UField(string caption) => SidUI.RootRT.GetComponentsInChildren<UnityEngine.UI.InputField>().FirstOrDefault(f => f.gameObject.activeInHierarchy && f.name == "Field " + caption);
        IEnumerator Settle() { yield return new WaitForSecondsRealtime(0.7f); yield return null; }

        IEnumerator AuditIntegration()
        {
            var title = SidTitleScreen.Current;
            Check(title != null && title.Ready && title.Visible("login-button"), "the title is built underneath the login screen");
            Check(!SidAccount.CanPlay && title != null && !title.Enabled("single-player") && !title.Enabled("multiplayer"), "signed out: there is no way to play behind it");

            // Back: the title, with its Log In button, which opens the login screen again; Esc closes it like Back
            L.Press("back-button"); yield return Settle();
            Check(L == null && SidTitleScreen.Current != null && SidTitleScreen.Current.Ready, "Back closes the login screen and shows the title");
            if (SidTitleScreen.Current != null) SidTitleScreen.Current.Press("login-button");
            yield return Settle();
            Check(L != null && L.Ready, "the title's Log In button opens the login screen again");
            Check(SidMenu.Back(), "Esc is handled by the title");
            yield return Settle();
            Check(L == null, "Esc closes the login screen like Back");
            SidTitleScreen.Current?.Press("login-button"); yield return Settle();
            if (L == null) { Check(false, "the login screen is back for the next checks"); yield break; }

            // Forgot your password?: the reset form with the typed email
            L.Email = "carry@example.com";
            L.Press("forgot-button"); yield return Settle();
            Check(L == null && UButton("Send the reset link") != null, "Forgot your password? opens the reset form");
            Check(UField("Email") != null && UField("Email").text == "carry@example.com", "...with the typed email carried over");
            var back = UButton("Back to sign in"); if (back) back.onClick.Invoke(); yield return Settle();
            Check(L != null && L.Ready && L.Email == "carry@example.com", "Back to sign in returns to the login screen with the email still there");

            // Sign Up: the registration screen (UI Toolkit), and its Sign In button leads back
            L.Press("signup-button"); yield return Settle();
            Check(L == null && SidRegisterScreen.Current != null && SidRegisterScreen.Current.Ready, "Sign Up opens the registration screen");
            if (SidRegisterScreen.Current != null) SidRegisterScreen.Current.Press("signin-button");
            yield return Settle();
            Check(L != null && L.Ready && SidRegisterScreen.Current == null, "its Sign In button returns to the login screen");

            // a failed login in the game: the answer shows, the screen stays
            L.Email = "sidney-login-audit-nobody@example.com"; L.Password = "definitely-not-the-password";
            L.Press("login-button"); yield return null;
            yield return Until(() => !L.Busy, 45);
            Check(!SidAccount.SignedIn && L != null && L.Message.Length > 0, "a failed login keeps the login screen and says why: \"" + (L != null ? L.Message : "") + "\"");
        }

        // ------------------------------------------------------------ capture
        IEnumerator Shot(string name)
        {
            if (!CanRender || mainRt == null) yield break;
            yield return new WaitForSecondsRealtime(0.3f);
            yield return null; yield return null;
            Save(mainRt, name + "-1920x1080");
        }

        IEnumerator SaveTexture(RenderTexture rt, string name)
        {
            yield return null; yield return null;
            Save(rt, "panel-" + name);
        }

        void Save(RenderTexture rt, string name)
        {
            var old = RenderTexture.active; RenderTexture.active = rt;
            var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGBA32, false);
            tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0); tex.Apply();
            RenderTexture.active = old;
            File.WriteAllBytes(Path.Combine(folder, name + ".png"), tex.EncodeToPNG());
            Destroy(tex);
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
