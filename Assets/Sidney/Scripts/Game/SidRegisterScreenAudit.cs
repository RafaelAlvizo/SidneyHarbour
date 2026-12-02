using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.UIElements;

namespace SidneyHarbor.Game
{
    /// <summary>Opt-in acceptance audit of the UI Toolkit registration screen (-sidneyRegisterScreenAudit &lt;folder&gt; -sidneySaveDir &lt;dir&gt;;
    /// add -sidneyRegisterStandalone to audit the panel alone in an empty scene, run with SidneyHarbor.Editor.SidTitleScreenRunner.Run).
    /// Writes checks.txt and PNGs to the folder: the layout against the approved 1920 x 1080 frame (the panel is drawn into a render
    /// texture, so this works in the editor too), the layout at other window shapes, the states of the Back button, the push buttons, the
    /// fields and the checkbox, the validation, the busy state and the double-submit guard, how registration errors are placed, and what
    /// each button does.  Registration and the username check are answered by the audit (SidRegisterScreen.RegisterOverride), so no real
    /// account is created; the live username check is exercised read-only against the account server.  The pictures are compared with the
    /// reference separately (Tools/compare_login.ps1 works on any 1920 x 1080 pair).</summary>
    public sealed class SidRegisterScreenAudit : MonoBehaviour
    {
        readonly List<string> lines = new List<string>();
        string folder; int failures, errors;
        RenderTexture mainRt;
        readonly Dictionary<string, int> calls = new Dictionary<string, int>();
        string signInEmail;
        void Count(string name) { calls.TryGetValue(name, out var n); calls[name] = n + 1; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (SidSave.Arg("-sidneyRegisterScreenAudit") != null && SidSave.Arg("-sidneySaveDir") != null)
                new GameObject("Registration screen audit").AddComponent<SidRegisterScreenAudit>();
        }

        void Awake()
        {
            folder = Path.GetFullPath(SidSave.Arg("-sidneyRegisterScreenAudit")); Directory.CreateDirectory(folder);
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

        static SidRegisterScreen R => SidRegisterScreen.Current;
        static Rect Box(string name) => R.Element(name).worldBound;
        static bool CanRender => SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null;
        static bool Near(Color c, int r, int g, int b) => Mathf.Abs(c.r - r / 255f) < 0.02f && Mathf.Abs(c.g - g / 255f) < 0.02f && Mathf.Abs(c.b - b / 255f) < 0.02f;
        static bool Overlap(Rect a, Rect b) => a.xMin < b.xMax - 1 && b.xMin < a.xMax - 1 && a.yMin < b.yMax - 1 && b.yMin < a.yMax - 1;     // touching edges and rounding are not overlap
        static bool Has(VisualElement e, string cls) => e.ClassListContains(cls);

        IEnumerator Until(Func<bool> done, float seconds)
        {
            float end = Time.realtimeSinceStartup + seconds;
            while (!done() && Time.realtimeSinceStartup < end) yield return null;
        }
        IEnumerator Wait(float s) { yield return new WaitForSecondsRealtime(s); }

        IEnumerator Run()
        {
            bool standalone = Environment.GetCommandLineArgs().Contains("-sidneyRegisterStandalone");
            if (standalone)
            {
                var cam = new GameObject("Audit camera").AddComponent<Camera>(); cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(0.80f, 0.70f, 0.80f);
                var host = new GameObject("Audit host");
                SidRegisterScreen.Create(host.transform, new SidRegisterScreen.Actions { back = () => Count("back"), signIn = e => { Count("signin"); signInEmail = e; } });
            }
            if (!standalone)
            {
                // in the game the way in is the login screen's Sign Up
                yield return Until(() => SidGame.I && SidLoginScreen.Current != null && SidLoginScreen.Current.Ready, 150);
                Check(SidLoginScreen.Current != null, "the login screen is up first (signed out)");
                SidLoginScreen.Current?.Press("signup-button");
            }
            yield return Until(() => (standalone || SidGame.I) && R != null && R.Ready, standalone ? 30 : 150);
            Check(R != null && R.Ready, "the UI Toolkit registration screen is up");
            if (R == null || !R.Ready) { Info("diagnosis: " + (R == null ? "SidRegisterScreen.Current is null" : R.Diagnose())); Finish(); yield break; }
            if (CanRender)
            {
                mainRt = new RenderTexture(1920, 1080, 24, RenderTextureFormat.ARGB32) { name = "register audit main" };
                var s0 = SidLoginScreen.Settings(); s0.targetTexture = mainRt; s0.clearColor = true; s0.colorClearValue = new Color(0.80f, 0.70f, 0.80f, 1);
                yield return null; yield return null;
            }
            Info("window " + Screen.width + "x" + Screen.height + ", graphics " + SystemInfo.graphicsDeviceType);
            yield return Wait(0.5f);

            // ---- content
            Check(R.TextOf("register-title-1") == "A New Face in" && R.TextOf("register-title-2") == "Sidney Harbour!", "the heading reads \"A New Face in Sidney Harbour!\"");
            Check(R.TextOf("email-label") == "Email Address" && R.TextOf("password-label") == "Create a Password" && R.TextOf("username-label") == "Username" && R.TextOf("prefs-label") == "Email Preferences", "the labels are the approved ones");
            Check(R.TextOf("email-placeholder") == "you@example.com" && R.TextOf("password-placeholder") == "Password should be at least 10 characters" && R.TextOf("username-placeholder") == "Harbour-Robin", "the placeholders are the approved ones");
            Check(R.TextOf("username-note-text") == "You can use letters and numbers.", "the supportive text under Username is the approved one");
            Check(R.TextOf("back-text") == "Back" && R.TextOf("marketing-text") == "Send me news and special offers from Sidney Harbour." && R.TextOf("create-text") == "Create Account"
                && R.TextOf("terms-text") == "By creating an account, you agree to the " && R.TextOf("terms-button") == "Terms of Service." && R.TextOf("signin-prompt") == "Already have an Account?" && R.TextOf("signin-text") == "Sign In",
                "Back, the checkbox line, Create Account, the terms line, Already have an Account? and Sign In carry the approved wording");
            Check(R.Visible("avatar-grandma") && R.Visible("avatar-grandpa") && R.Visible("login-background"), "the harbour and both neighbours are shown");
            Check(R.PasswordHidden && !R.MarketingChecked && !R.DialogIsOpen, "the password starts masked, the box unticked, the age question closed");

            // ---- layout against the approved frame, then other window shapes
            yield return AuditLayout("1920x1080", 1920, 1080, true);
            yield return Shot("register-1920x1080");
            foreach (var size in new[] { new Vector2Int(1280, 720), new Vector2Int(1366, 768), new Vector2Int(2560, 1080), new Vector2Int(1024, 768), new Vector2Int(1280, 1024), new Vector2Int(960, 540), new Vector2Int(800, 600), new Vector2Int(3840, 2160) })
                yield return AuditLayout(size.x + "x" + size.y, size.x, size.y, false);

            yield return AuditStates();
            yield return AuditBehaviour(standalone);
            if (!standalone) yield return AuditIntegration();

            Check(errors == 0, "zero runtime errors");
            Finish();
        }

        // ------------------------------------------------------------ layout
        static readonly (string name, float x, float y, float w, float h)[] Frame =
        {
            ("back-button", 230, 100, 120, 50), ("back-content", 254, 113, 72, 24),
            ("email-field", 230, 339, 500, 54), ("password-field", 230, 445, 500, 54), ("username-field", 230, 551, 500, 54), ("username-note", 230, 613, 500, 20),
            ("prefs-label", 230, 657, 500, 22), ("marketing-box", 230, 694, 24, 24), ("create-button", 230, 758, 500, 56),
            ("signin-prompt", 230, 887, 500, 20), ("signin-button", 395, 925, 170, 54),
            ("avatar-grandma", 1209, 594, 170, 170), ("avatar-grandpa", 1608, 484, 192, 192),
        };

        IEnumerator AuditLayout(string label, int w, int h, bool compare)
        {
            if (!CanRender) { Info(label + ": skipped (no graphics device, the panel cannot be resized)"); yield break; }
            var settings = SidLoginScreen.Settings();
            var rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32) { name = "register audit " + label };
            settings.targetTexture = rt; settings.clearColor = true; settings.colorClearValue = new Color(0.80f, 0.70f, 0.80f, 1);
            yield return null; yield return null; yield return Wait(0.3f);

            var root = R.Root.worldBound;
            Info(label + ": panel " + root.width.ToString("0") + "x" + root.height.ToString("0") + " logical px");
            string[] names = { "back-button", "register-title-1", "register-title-2", "email-label", "email-field", "password-label", "password-field", "username-label", "username-field", "username-note", "prefs-label", "marketing-row", "create-button", "terms-row", "signin-prompt", "signin-button" };
            var rects = names.ToDictionary(n => n, n => Box(n));
            foreach (var kv in rects)
                Check(kv.Value.xMin >= root.xMin - 0.5f && kv.Value.yMin >= root.yMin - 0.5f && kv.Value.xMax <= root.xMax + 0.5f && kv.Value.yMax <= root.yMax + 0.5f, label + ": " + kv.Key + " is inside the screen");
            Check(names.All(n => rects[n].xMax <= root.center.x + 0.5f), label + ": the whole form sits in the left half");
            Check(Box("avatar-grandma").xMin >= root.center.x && Box("avatar-grandpa").xMax <= root.xMax + 0.5f && Box("avatar-grandpa").yMin >= root.yMin && Box("avatar-grandma").yMax <= root.yMax, label + ": the neighbours sit on the picture, inside the screen");
            bool overlap = false;
            for (int i = 0; i < names.Length; i++) for (int j = i + 1; j < names.Length; j++) if (Overlap(rects[names[i]], rects[names[j]])) { overlap = true; Info(label + ": " + names[i] + " overlaps " + names[j]); }
            Check(!overlap, label + ": no two elements of the form overlap");
            Check(Mathf.Abs(rects["email-field"].width - 500) < 2.5f && Mathf.Abs(rects["create-button"].width - 500) < 2.5f, label + ": fields and Create Account are 500 wide (" + rects["email-field"].width.ToString("0.##") + ", " + rects["create-button"].width.ToString("0.##") + ")");
            Check(Mathf.Abs(rects["create-button"].center.x - rects["signin-button"].center.x) < 1.5f && Mathf.Abs(rects["create-button"].center.x - root.width / 4) < 1.5f, label + ": the form is centred in the left half, Sign In centred under it");
            Check(Mathf.Abs(rects["terms-row"].center.x - root.width / 4) < 1.5f, label + ": the terms line is centred under Create Account (" + rects["terms-row"].center.x.ToString("0.#") + " vs " + (root.width / 4).ToString("0.#") + ")");
            foreach (var n in new[] { "back-text", "register-title-1", "register-title-2", "email-label", "password-label", "username-label", "prefs-label", "marketing-text", "create-text", "terms-text", "terms-button", "signin-prompt", "signin-text", "username-note-text" })
            {
                var te = R.Element(n) as TextElement; var size = te.MeasureTextSize(te.text, 0, VisualElement.MeasureMode.Undefined, 0, VisualElement.MeasureMode.Undefined);
                Check(size.x <= Mathf.Max(te.contentRect.width, 500) + 1, label + ": \"" + te.text + "\" fits (" + size.x.ToString("0") + " px)");
            }

            if (compare && Mathf.Abs(root.width / root.height - 16f / 9) < 0.01f)
            {
                float k = root.width / 1920f;
                foreach (var f in Frame)
                {
                    var r = Box(f.name);
                    Check(Mathf.Abs(r.xMin / k - f.x) <= 1.5f && Mathf.Abs(r.yMin / k - f.y) <= 1.5f && Mathf.Abs(r.width / k - f.w) <= 1.5f && Mathf.Abs(r.height / k - f.h) <= 1.5f,
                        label + ": " + f.name + " sits where the frame has it (" + (r.xMin / k).ToString("0.#") + "," + (r.yMin / k).ToString("0.#") + " " + (r.width / k).ToString("0.#") + "x" + (r.height / k).ToString("0.#")
                        + " vs " + f.x + "," + f.y + " " + f.w + "x" + f.h + ")");
                }
                var t = Box("terms-row"); var tx = Box("terms-text");
                Info("terms line x " + (t.xMin / k).ToString("0.#") + ".." + (t.xMax / k).ToString("0.#") + " y " + (t.yMin / k).ToString("0.#") + " (frame: text 285..675, rows 824..837)");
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
            // the two push buttons
            foreach (var name in new[] { "create-button", "signin-button" })
            {
                var b = R.Element(name) as Button;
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

            // Back (the components sheet): default has no outline, Hover gets the navy outline and a shadow, Pressed keeps the outline
            var back = R.Element("back-button") as Button; var shadow = R.Element("back-shadow");
            yield return null; yield return null;
            var bn = Snapshot(back); float shadowRest = shadow.resolvedStyle.opacity;
            back.AddToClassList("is-hover"); yield return Until(() => Snapshot(back).border.a > 0.9f && shadow.resolvedStyle.opacity > 0.9f, 4);
            var bh = Snapshot(back); float shadowHover = shadow.resolvedStyle.opacity; yield return Shot("state-back-hover");
            back.RemoveFromClassList("is-hover"); back.AddToClassList("is-pressed"); yield return Until(() => shadow.resolvedStyle.opacity < 0.1f && Snapshot(back).face != bh.face, 4);
            var bp = Snapshot(back); yield return Shot("state-back-pressed"); back.RemoveFromClassList("is-pressed");
            back.Focus(); yield return Until(() => Snapshot(back).border.b > 0.5f && Snapshot(back).border.a > 0.9f, 4); yield return Shot("state-back-focus"); back.Blur();
            yield return Until(() => Snapshot(back).border.a < 0.05f, 4);
            Check(bn.border.a < 0.05f && shadowRest < 0.05f, "Back, default: no outline, no shadow");
            Check(bh.border.a > 0.9f && shadowHover > 0.9f, "Back, hover: navy outline and the soft shadow");
            Check(bp.border.a > 0.9f && bp.face != bh.face, "Back, pressed: outline stays, the face darkens");
            Check(Mathf.Abs(Box("back-content").xMin - 254 * Box("register-root").width / 1920f) < 2.5f, "Back's text does not move between states");

            // fields: focus grows the blue outline, error turns it red, success green with a tick
            foreach (var n in new[] { "email", "username" })
            {
                var field = R.Element(n + "-field"); var frame = R.Element(n + "-frame"); var input = R.Element(n + "-input") as TextField;
                var rest = frame.resolvedStyle.borderTopColor; var restBox = frame.worldBound;
                input.Focus(); yield return Until(() => Mathf.Abs(frame.worldBound.width - restBox.width - 4) < 0.6f, 4);
                var focused = frame.resolvedStyle.borderTopColor; var focusBox = frame.worldBound;
                Check(focused.b > focused.r && focused != rest, n + ": a focused field gets the blue outline");
                Check(Mathf.Abs(focusBox.width - restBox.width - 4) < 0.6f && Mathf.Abs(focusBox.height - restBox.height - 4) < 0.6f, n + ": a focused field grows 2 px all round (" + restBox.width + "x" + restBox.height + " > " + focusBox.width + "x" + focusBox.height + ")");
                if (n == "email") yield return Shot("state-field-focused");
                input.Blur();
                field.AddToClassList("is-error"); yield return Until(() => Near(frame.resolvedStyle.borderTopColor, 212, 42, 42), 4);
                var error = frame.resolvedStyle.borderTopColor;
                Check(Mathf.Abs(error.r - 212 / 255f) < 0.03f && Mathf.Abs(error.g - 42 / 255f) < 0.03f, n + ": a field in error gets the sheet's red #D42A2A (" + ColorUtility.ToHtmlStringRGB(error) + ")");
                if (n == "username") yield return Shot("state-field-error");
                field.RemoveFromClassList("is-error");
                if (n == "username")
                {
                    field.AddToClassList("is-success"); yield return Until(() => Near(frame.resolvedStyle.borderTopColor, 71, 152, 0), 4);
                    var ok = frame.resolvedStyle.borderTopColor;
                    Check(Mathf.Abs(ok.r - 71 / 255f) < 0.03f && Mathf.Abs(ok.g - 152 / 255f) < 0.03f && R.Visible("username-status"), "username: a valid field gets the sheet's green #479800 and the tick (" + ColorUtility.ToHtmlStringRGB(ok) + ")");
                    yield return Shot("state-field-success");
                    field.RemoveFromClassList("is-success");
                }
                yield return null;
            }

            // checkbox: unticked / hover / focus / ticked
            var row = R.Element("marketing-row") as Button; var box = R.Element("marketing-box"); var tick = R.Element("marketing-tick");
            yield return null; yield return null;
            var c0 = Snapshot(box); float t0 = tick.resolvedStyle.opacity;
            row.AddToClassList("is-checked"); yield return Until(() => Near(Snapshot(box).face, 42, 117, 212) && tick.resolvedStyle.opacity > 0.9f, 4);
            var c1 = Snapshot(box); yield return Shot("state-checkbox-checked"); row.RemoveFromClassList("is-checked");
            row.Focus(); yield return Until(() => Snapshot(box).border.b > 0.7f, 4); yield return Shot("state-checkbox-focus"); row.Blur();
            yield return Until(() => Snapshot(box).border == c0.border, 4);
            Check(c0.border.b < 0.5f && t0 < 0.05f, "checkbox, unticked: navy outline, no tick");
            Check(Mathf.Abs(c1.face.r - 42 / 255f) < 0.03f && Mathf.Abs(c1.face.b - 212 / 255f) < 0.03f, "checkbox, ticked: the sheet's blue #2A75D4 (" + ColorUtility.ToHtmlStringRGB(c1.face) + ") with a white tick");
        }

        // ------------------------------------------------------------ behaviour
        IEnumerator AuditBehaviour(bool standalone)
        {
            // typing and masking
            R.Email = "neighbour@example.com"; R.Password = "s3cret-Password"; R.Username = "Harbour-Robin";
            yield return null;
            Check(R.Email == "neighbour@example.com" && R.Password == "s3cret-Password" && R.Username == "Harbour-Robin", "all three fields accept input");
            Check(!R.Visible("email-placeholder") && !R.Visible("password-placeholder") && !R.Visible("username-placeholder"), "the placeholders step aside once something is typed");
            Check(R.PasswordHidden, "the typed password is masked");
            yield return Shot("typed-masked");
            R.Press("eye-button"); yield return null;
            Check(!R.PasswordHidden && R.Element("eye-button").ClassListContains("is-shown"), "the eye shows the password");
            yield return Shot("typed-revealed");
            R.Press("eye-button"); yield return null;
            Check(R.PasswordHidden, "the eye hides it again");

            // the checkbox: a click and the keyboard
            R.Press("marketing-row"); yield return null;
            Check(R.MarketingChecked && Has(R.Element("marketing-row"), "is-checked"), "the box ticks on a press");
            R.Press("marketing-row"); yield return null;
            Check(!R.MarketingChecked, "and unticks on the next");

            R.Email = ""; R.Password = ""; R.Username = ""; yield return Wait(0.2f);
            Check(R.Visible("email-placeholder") && R.Visible("password-placeholder") && R.Visible("username-placeholder"), "the placeholders come back when the fields are emptied");

            // the age question never opens over an invalid form; each problem is shown on its own field
            int registered = 0; string lastTag = null, lastMail = null, lastPass = null, lastConfirm = null, lastBirth = null;
            Action<string> answer = null;
            SidRegisterScreen.RegisterOverride = (tag, mail, pass, confirm, birth, remember, done) => { registered++; lastTag = tag; lastMail = mail; lastPass = pass; lastConfirm = confirm; lastBirth = birth; answer = done; };
            SidRegisterScreen.NameCheckOverride = (name, done) =>
            {
                var clean = SidNametag.Clean(name);
                done(clean.ToLowerInvariant() == "taken-name" ? SidAccount.Availability.Taken : SidAccount.Availability.Free, null);
            };

            R.Press("create-button"); yield return Wait(0.4f);
            Check(!R.DialogIsOpen && R.NoteOf("email").Contains("email") && Has(R.Element("email-field"), "is-error") && registered == 0, "an empty form is refused on the email field: \"" + R.NoteOf("email") + "\"");
            R.Password = "x"; R.Username = "ab";
            yield return Shot("error-empty");
            R.Email = "not@valid"; R.Press("create-button"); yield return Wait(0.4f);
            Check(R.NoteOf("email").Contains("doesn’t look like an email") && !R.DialogIsOpen, "a malformed email is refused: \"" + R.NoteOf("email") + "\"");
            R.Email = "neighbour@example.com"; yield return Wait(0.2f);
            Check(R.NoteOf("email") == "" && !Has(R.Element("email-field"), "is-error"), "typing again clears the email error");
            R.Press("create-button"); yield return Wait(0.4f);
            Check(R.NoteOf("password").Contains("at least 10 characters") && Has(R.Element("password-field"), "is-error") && !R.DialogIsOpen, "a short password is refused: \"" + R.NoteOf("password") + "\"");
            yield return Shot("error-password");
            R.Password = "123456789"; yield return Wait(0.2f);
            R.Press("create-button"); yield return Wait(0.3f);
            Check(R.NoteOf("password").Contains("10 characters"), "nine characters are still too short");
            R.Password = "1234567890"; yield return Wait(0.2f);
            Check(R.NoteOf("password") == "", "ten characters are accepted and the error clears");
            R.Press("create-button"); yield return Wait(0.4f);
            Check(Has(R.Element("username-field"), "is-error") && R.NoteOf("username").Contains("at least 3") && R.NoteOf("username").Contains("username") && !R.DialogIsOpen, "a too-short username is refused in the user's words: \"" + R.NoteOf("username") + "\"");
            R.Username = "bad@name!"; yield return Wait(0.9f);
            Check(Has(R.Element("username-field"), "is-error") && R.NoteOf("username").Contains("letters") && !R.DialogIsOpen && registered == 0, "forbidden characters are flagged while typing: \"" + R.NoteOf("username") + "\"");
            yield return Shot("error-username-invalid");
            R.Username = "Taken-Name"; yield return Wait(1.0f);
            Check(Has(R.Element("username-field"), "is-error") && R.NoteOf("username") == "This username is not available," && R.Visible("username-suggest") && R.TextOf("username-suggest") == "Try a suggested username.", "a taken username shows the sheet's message and a suggestion link: \"" + R.NoteOf("username") + " " + R.TextOf("username-suggest") + "\"");
            yield return Shot("error-username-taken");
            R.Press("create-button"); yield return Wait(0.3f);
            Check(!R.DialogIsOpen && registered == 0, "a taken username stops the form before anything is sent");
            R.Press("username-suggest"); yield return Wait(1.2f);
            Check(R.Username != "Taken-Name" && SidNametag.Problem(R.Username) == null && Has(R.Element("username-field"), "is-success") && !Has(R.Element("username-field"), "is-error") && R.NoteOf("username").Contains("is available") && !R.Visible("username-suggest"),
                "the suggestion link fills in a free username, checks it and turns the field green: \"" + R.Username + "\" / \"" + R.NoteOf("username") + "\"");
            yield return Shot("success-username");
            string goodTag = R.Username;

            // the age question
            R.Press("marketing-row"); yield return null;
            R.Press("create-button"); yield return Wait(0.4f);
            Check(R.DialogIsOpen && registered == 0 && !R.Enabled("create-button") && !R.Enabled("email-input"), "a valid form opens the age question and locks the form behind it");
            yield return Shot("age-dialog");
            R.Press("age-continue"); yield return Wait(0.3f);
            Check(R.DialogIsOpen && R.NoteOf("age").Contains("date of birth") && registered == 0, "an empty date is refused in the dialog: \"" + R.NoteOf("age") + "\"");
            R.Birth = "13 / 45 / 1990"; R.Press("age-continue"); yield return Wait(0.3f);
            Check(R.DialogIsOpen && R.NoteOf("age").Contains("month / day / year") && registered == 0, "an impossible date is refused: \"" + R.NoteOf("age") + "\"");
            yield return Shot("age-dialog-error");
            R.Press("age-cancel"); yield return Wait(0.3f);
            Check(!R.DialogIsOpen && R.Enabled("create-button") && R.Enabled("email-input") && registered == 0 && R.Email == "neighbour@example.com", "Cancel closes it, unlocks the form and keeps everything typed");
            R.Press("create-button"); yield return Wait(0.3f);
            Check(R.DialogIsOpen, "Create Account opens it again");
            Check(SidMenuBackClosesDialog(), "Esc closes the question first");
            yield return Wait(0.2f);
            R.Press("create-button"); yield return Wait(0.3f);

            // the busy state, the double-submit guard and the success path (the audit plays the account server)
            R.Birth = "04 / 27 / 1990";
            R.Press("age-continue"); R.Press("age-continue");               // two presses in the same frame
            yield return null;
            Check(registered == 1, "two presses register once (" + registered + ")");
            Check(R.Busy && R.TextOf("create-text") == "Creating account…" && !R.Enabled("create-button") && !R.Enabled("email-input") && !R.Enabled("username-input") && !R.Enabled("marketing-row") && !R.Enabled("signin-button") && !R.Enabled("back-button"),
                "while creating, the button says \"Creating account…\" and the whole form is locked");
            Check(lastTag == goodTag && lastMail == "neighbour@example.com" && lastPass == "1234567890" && lastConfirm == lastPass && lastBirth == "04 / 27 / 1990", "the account system receives the typed username, email, password (as its own confirmation) and date");
            Check(SidAccount.MarketingOptIn, "the ticked newsletter box is recorded");
            R.Press("create-button"); yield return Wait(0.4f);
            Check(registered == 1 && !R.DialogIsOpen, "pressing Create Account while busy does nothing");
            yield return Shot("loading");
            // the server says the email is taken
            answer("There's already an account with that email. Try signing in instead."); yield return Wait(0.3f);
            Check(!R.Busy && R.TextOf("create-text") == "Create Account" && R.Enabled("create-button") && R.Enabled("email-input"), "the form unlocks when the answer arrives");
            Check(Has(R.Element("email-field"), "is-error") && R.NoteOf("email").Contains("already has an account"), "an existing email is shown under the email field: \"" + R.NoteOf("email") + "\"");
            Check(!SidAccount.MarketingOptIn, "a failed registration forgets the newsletter choice");
            yield return Shot("error-email-exists");
            R.Email = "other@example.com"; yield return Wait(0.2f);
            // the username was taken meanwhile
            R.Press("create-button"); yield return Wait(0.3f); R.Birth = "04 / 27 / 1990"; R.Press("age-continue"); yield return null;
            answer("\"" + goodTag + "\" is already taken. How about \"" + goodTag + " Jr.\"?"); yield return Wait(0.3f);
            Check(registered == 2 && Has(R.Element("username-field"), "is-error") && R.NoteOf("username") == "This username is not available," && R.Visible("username-suggest"), "a username taken in the meantime is shown with the suggestion link");
            R.Press("username-suggest"); yield return Wait(1.2f);
            // a connection problem
            R.Press("create-button"); yield return Wait(0.3f); R.Birth = "04 / 27 / 1990"; R.Press("age-continue"); yield return null;
            answer("Can't reach the Sidney Harbour servers. Check your internet connection and try again."); yield return Wait(0.3f);
            Check(registered == 3 && R.Message.Contains("Can't reach") && !R.Busy, "a connection problem is shown under the terms line: \"" + R.Message + "\"");
            yield return Shot("error-answer");
            R.Password = "x"; yield return Wait(0.2f);
            Check(R.Message == "", "typing again clears that message");
            R.Password = "1234567890"; yield return Wait(0.2f);
            // success: the account system takes over; here (no title) the audit only checks that nothing is left locked
            R.Press("create-button"); yield return Wait(0.3f); R.Birth = "04 / 27 / 1990"; R.Press("age-continue"); yield return null;
            answer(null); yield return Wait(0.3f);
            Check(registered == 4 && !R.Busy, "a successful answer leaves nothing stuck (the account system rebuilds the title signed in)");
            SidRegisterScreen.RegisterOverride = null; SidRegisterScreen.NameCheckOverride = null;
            SidAccount.MarketingOptIn = false;

            // the live username check against the account server (read-only)
            if (SidFirebase.Configured)
            {
                R.Username = "Audit " + Guid.NewGuid().ToString("N").Substring(0, 10);
                yield return Until(() => Has(R.Element("username-field"), "is-success") || R.NoteOf("username").Contains("Couldn"), 25);
                Check(Has(R.Element("username-field"), "is-success") || R.NoteOf("username").Contains("Couldn"), "the live check answers for an unused username (\"" + R.NoteOf("username") + "\")");
                yield return Shot("live-username");
            }
            else Info("no account server configured here: the live username check was not exercised");

            // navigation (standalone: the audit's own counters; in the game the real destinations are checked by AuditIntegration)
            if (!standalone) yield break;
            R.Email = "carry@example.com";
            foreach (var n in new[] { "back-button", "signin-button" })
            {
                bool pressed = R.Press(n); yield return null;
                string key = n == "back-button" ? "back" : "signin";
                calls.TryGetValue(key, out var count);
                Check(pressed && count == 1, "pressing " + n + " calls its action once (" + count + ")");
            }
            Check(signInEmail == "carry@example.com", "Sign In carries the typed email to the login screen (\"" + signInEmail + "\")");
            R.Press("terms-button"); yield return Wait(0.3f);
            Check(R.Message.Contains("Terms of Service"), "the terms link answers (no page is published yet): \"" + R.Message + "\"");
        }

        bool SidMenuBackClosesDialog() => R != null && R.CloseDialog() && !R.DialogIsOpen;

        // ------------------------------------------------------------ in the game: the real destinations
        IEnumerator Settle() { yield return Wait(0.7f); yield return null; }

        IEnumerator AuditIntegration()
        {
            Check(SidRegisterScreen.Current != null && SidRegisterScreen.Current.Ready && SidLoginScreen.Current == null, "Sign Up on the login screen opened the registration screen (and closed the login screen)");
            var title = SidTitleScreen.Current;
            Check(title != null && title.Ready && !SidAccount.CanPlay && !title.Enabled("single-player"), "the title is built underneath, and there is no way to play behind it");

            // Back and Sign In: the login screen (the typed email comes along)
            R.Email = "carry@example.com";
            R.Press("back-button"); yield return Settle();
            Check(R == null && SidLoginScreen.Current != null && SidLoginScreen.Current.Ready, "Back returns to the login screen");
            SidLoginScreen.Current.Press("signup-button"); yield return Settle();
            R.Email = "carry2@example.com";
            R.Press("signin-button"); yield return Settle();
            Check(R == null && SidLoginScreen.Current != null && SidLoginScreen.Current.Email == "carry2@example.com", "Sign In returns to the login screen with the email carried over");
            SidLoginScreen.Current.Press("signup-button"); yield return Settle();
            Check(R != null && R.Email == "", "a new visit to Sign Up starts with a clean form");

            // Esc: the age question first, then the whole gate
            R.Email = "esc@example.com"; R.Password = "1234567890"; R.Username = "Esc Tester";
            yield return Wait(0.2f);
            R.Press("create-button"); yield return Wait(0.3f);
            Check(R.DialogIsOpen, "(the age question is open)");
            Check(SidMenu.Back() && R != null && !R.DialogIsOpen, "Esc closes the age question and keeps the registration screen");
            Check(SidMenu.Back(), "a second Esc is handled by the title");
            yield return Settle();
            Check(R == null && SidLoginScreen.Current == null && SidTitleScreen.Current != null, "...and closes the gate, back to the title");
            SidTitleScreen.Current?.Press("login-button"); yield return Settle();
            Check(SidRegisterScreen.Current != null || SidLoginScreen.Current != null, "the title's Log In button opens the gate again");

            // under age, through the real account system: nothing is sent, the restriction card appears
            if (SidRegisterScreen.Current == null) { SidLoginScreen.Current?.Press("signup-button"); yield return Settle(); }
            if (R == null) { Check(false, "the registration screen is up for the age check"); yield break; }
            R.Email = "kid@example.invalid"; R.Password = "1234567890"; R.Username = "Kid Tester";
            yield return Wait(0.2f);
            R.Press("create-button"); yield return Wait(0.3f);
            R.Birth = Mdy(DateTime.UtcNow.Date.AddYears(-12)); R.Press("age-continue");
            yield return Until(() => SidAccount.AgeBlock != null, 10); yield return Settle();
            Check(SidAccount.AgeBlock == SidAccount.AgeMessage && !SidAccount.SignedIn && SidRegisterScreen.Current == null, "an under-age date ends at the restriction message; nobody is signed in and the form is gone");
            SidAccount.AgeBlock = null; SidAccountUI.ShowSignIn(null); yield return Settle();
            Check(SidLoginScreen.Current != null, "Back to home returns to the login screen");
        }
        static string Mdy(DateTime d) => d.Month.ToString("00") + " / " + d.Day.ToString("00") + " / " + d.Year;

        // ------------------------------------------------------------ capture
        IEnumerator Shot(string name)
        {
            if (!CanRender || mainRt == null) yield break;
            yield return Wait(0.3f);
            yield return null; yield return null;
            Save(mainRt, name + "-1920x1080");
        }
        IEnumerator SaveTexture(RenderTexture rt, string name) { yield return null; yield return null; Save(rt, "panel-" + name); }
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
