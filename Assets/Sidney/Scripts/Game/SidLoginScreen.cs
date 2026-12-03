using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UIElements;

namespace SidneyHarbor.Game
{
    /// <summary>The login screen, built with UI Toolkit from Resources/UI/Login/SidLogin.uxml and SidLogin.uss (the approved
    /// 1920 x 1080 frame "New", see Docs/LOGIN_SCREEN.md).  SidMenu builds it, as a child of the "Main menu" object, over the
    /// title whenever the signed-out sign-in form is wanted, so it is shown, hidden and destroyed with the title.  It presents
    /// the form and talks to the existing account system (SidAccount.SignIn); where Back, Sign Up and Forgot your password?
    /// lead stays in SidMenu / SidAccountUI.  Create account, Forgot password, Choose a nametag and the other account states
    /// are still the uGUI card (SidAccountUI.Gate).</summary>
    public sealed class SidLoginScreen : MonoBehaviour
    {
        public struct Actions { public Action back, signUp; public Action<string> forgot; }
        public enum Tone { Error, Info }

        public static SidLoginScreen Current { get; private set; }

        /// <summary>Is the signed-out sign-in form what the title should show now?  (Every other account state, and the
        /// Create account and Forgot password forms, are still the uGUI card.)</summary>
        public static bool Wanted => SidAccount.AgeBlock == null && SidAccount.Current == SidAccount.Status.SignedOut && SidAccountUI.GateTab == SidAccountUI.Tab.SignIn;

        static PanelSettings panelSettings;
        UIDocument doc;
        Actions actions;
        bool bound, busy;
        float lastSubmit = -1;
        VisualElement root, emailField, passwordField;
        TextField email, password;
        Label emailPlaceholder, passwordPlaceholder, message, loginText;
        Button back, eye, forgot, login, signUp;
        IVisualElementScheduledItem pulse;

        /// <summary>Build the screen's UI Toolkit panel under <paramref name="parent"/> (the uGUI "Main menu" object).</summary>
        public static SidLoginScreen Create(Transform parent, Actions actions)
        {
            var go = new GameObject("Login screen (UI Toolkit)");
            go.SetActive(false);                                    // so the components below start together, in this order
            go.transform.SetParent(parent, false);
            var asset = Resources.Load<VisualTreeAsset>("UI/Login/SidLogin");
            if (!asset) Debug.LogError("login: Resources/UI/Login/SidLogin.uxml is missing");
            var doc = go.AddComponent<UIDocument>();                // first: its tree must exist when the controller binds
            doc.panelSettings = Settings();
            doc.visualTreeAsset = asset;
            var screen = go.AddComponent<SidLoginScreen>();
            screen.doc = doc; screen.actions = actions;
            go.SetActive(true);
            return screen;
        }

        /// <summary>1920 x 1080 reference, scaled like the uGUI canvas (width and height weighted evenly).  Drawn above the title's
        /// panel (sorting 0) and below the uGUI canvas (10), so toasts, windows and dialogs still cover it.</summary>
        internal static PanelSettings Settings()
        {
            if (panelSettings) return panelSettings;
            panelSettings = ScriptableObject.CreateInstance<PanelSettings>();
            panelSettings.name = "Login panel settings";
            panelSettings.hideFlags = HideFlags.HideAndDontSave;
            panelSettings.scaleMode = PanelScaleMode.ScaleWithScreenSize;
            panelSettings.referenceResolution = new Vector2Int(1920, 1080);
            panelSettings.screenMatchMode = PanelScreenMatchMode.MatchWidthOrHeight;
            panelSettings.match = 0.5f;
            panelSettings.sortingOrder = 1;
            panelSettings.themeStyleSheet = Resources.Load<ThemeStyleSheet>("UI/Login/SidLoginTheme");
            return panelSettings;
        }

        /// <summary>The panel's settings (the audit draws it into render textures of other sizes).</summary>
        internal static PanelSettings PanelSettingsForAudit => Settings();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { panelSettings = null; Current = null; }

        // ------------------------------------------------------------ binding
        void OnEnable() { Current = this; bound = false; TryBind(); }
        void OnDisable() { if (Current == this) Current = null; bound = false; pulse?.Pause(); }
        void Update() { if (!bound) TryBind(); }

        void TryBind()
        {
            var top = doc ? doc.rootVisualElement : null;
            root = top?.Q("login-root");
            if (root == null) return;
            bound = true;

            emailField = root.Q("email-field"); passwordField = root.Q("password-field");
            email = root.Q<TextField>("email-input"); password = root.Q<TextField>("password-input");
            emailPlaceholder = root.Q<Label>("email-placeholder"); passwordPlaceholder = root.Q<Label>("password-placeholder");
            message = root.Q<Label>("login-message"); loginText = root.Q<Label>("login-text");
            back = root.Q<Button>("back-button"); eye = root.Q<Button>("eye-button"); forgot = root.Q<Button>("forgot-button");
            login = root.Q<Button>("login-button"); signUp = root.Q<Button>("signup-button");

            var art = Resources.Load<Texture2D>(SidTitleScreen.BackgroundArt);        // the harbour, shared with the title
            if (art) root.Q("login-background").style.backgroundImage = new StyleBackground(art);

            SetupField(email, emailField, emailPlaceholder, 120, false);
            SetupField(password, passwordField, passwordPlaceholder, 128, true);
            email.SetValueWithoutNotify(SidAccountUI.GateEmail); UpdatePlaceholder(email, emailPlaceholder);

            back.clicked += () => Go(actions.back);
            signUp.clicked += () => Go(actions.signUp);
            forgot.clicked += () => Go(() => actions.forgot?.Invoke(email.value));
            login.clicked += Submit;
            eye.clicked += TogglePassword;
            root.RegisterCallback<KeyDownEvent>(OnKeyDown, TrickleDown.TrickleDown);

            if (!string.IsNullOrEmpty(SidAccount.Notice)) { Say(SidAccount.Notice, Tone.Info); SidAccount.Notice = null; }
            // focus the first empty field once the panel has its layout (the password when the email is already known)
            root.schedule.Execute(() => (string.IsNullOrEmpty(email.value) ? email : password).Focus()).StartingIn(60);
        }

        static void Go(Action act) { SidAudio.Click(); act?.Invoke(); }

        void SetupField(TextField field, VisualElement box, Label placeholder, int maxLength, bool secret)
        {
            field.maxLength = maxLength;
            field.isPasswordField = secret; field.maskChar = '•';
            field.textSelection.cursorColor = new Color(0.176f, 0.263f, 0.380f);                 // navy caret, selection a soft blue
            field.textSelection.selectionColor = new Color(0.165f, 0.459f, 0.831f, 0.30f);
            field.RegisterValueChangedCallback(e =>
            {
                UpdatePlaceholder(field, placeholder);
                // typing again clears what was wrong (and the message that said so)
                emailField.RemoveFromClassList("is-error"); passwordField.RemoveFromClassList("is-error");
                if (message.ClassListContains("is-error")) HideMessage();
            });
            field.RegisterCallback<FocusInEvent>(_ => box.AddToClassList("is-focused"));
            field.RegisterCallback<FocusOutEvent>(_ => box.RemoveFromClassList("is-focused"));
        }

        static void UpdatePlaceholder(TextField field, Label placeholder) =>
            placeholder.style.display = string.IsNullOrEmpty(field.value) ? DisplayStyle.Flex : DisplayStyle.None;

        void TogglePassword()
        {
            bool show = password.isPasswordField;                    // hidden now: reveal it
            password.isPasswordField = !show;
            eye.EnableInClassList("is-shown", show);
            eye.tooltip = show ? "Hide password" : "Show password";
            password.Focus();
        }

        // ------------------------------------------------------------ keyboard
        /// <summary>Enter in a field logs in; Tab / Shift+Tab walk the whole form in reading order.</summary>
        void OnKeyDown(KeyDownEvent e)
        {
            if (e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter)
            {
                if (e.target is VisualElement t && (email.Contains(t) || password.Contains(t))) { Submit(); e.StopPropagation(); e.PreventDefault(); }
            }
            else if (e.keyCode == KeyCode.Tab)
            {
                var order = new List<VisualElement> { email, password, eye, forgot, login, signUp, back };
                order.RemoveAll(v => !v.enabledInHierarchy || v.resolvedStyle.display == DisplayStyle.None);
                if (order.Count == 0) return;
                var focused = root.panel?.focusController?.focusedElement as VisualElement;
                int at = order.FindIndex(v => v == focused || (focused != null && v.Contains(focused)));
                int next = at < 0 ? 0 : (at + (e.shiftKey ? -1 : 1) + order.Count) % order.Count;
                order[next].Focus();
                e.StopPropagation(); e.PreventDefault();
            }
        }

        // ------------------------------------------------------------ signing in
        /// <summary>Check the form, then sign in through the account system.  Success rebuilds the title (SidMenu hears the
        /// account change), so this screen is usually gone by the time the callback runs.</summary>
        void Submit()
        {
            if (!bound || busy || Time.unscaledTime - lastSubmit < 0.25f) return;     // Enter can arrive as a key and as a "submit" at once
            lastSubmit = Time.unscaledTime;
            string mail = email.value.Trim(), pass = password.value;
            var problem = Problem(mail, pass, out bool mailWrong);
            if (problem != null)
            {
                HideMessage();
                (mailWrong ? emailField : passwordField).AddToClassList("is-error");
                Say(problem, Tone.Error);
                (mailWrong ? email : password).Focus();
                return;
            }
            SidAudio.Click();
            HideMessage(); SetBusy(true);
            SidAccount.SignIn(mail, pass, SidAccount.Remember, error =>
            {
                if (!this || !bound) return;                          // the title was rebuilt (signed in) or closed meanwhile
                SetBusy(false);
                if (error == null) return;
                bool credentials = error.Contains("don't match");
                if (credentials) { emailField.AddToClassList("is-error"); passwordField.AddToClassList("is-error"); }
                Say(error, Tone.Error);
                password.Focus();
            });
        }

        /// <summary>What is wrong with the form before anything is sent (null = fine).</summary>
        static string Problem(string mail, string pass, out bool inEmail)
        {
            inEmail = true;
            if (mail.Length == 0) return "Type the email you signed up with.";
            if (mail.IndexOf('@') < 0) return "Please log in with the email address you signed up with. Nametags can't be used to log in yet.";
            if (!System.Text.RegularExpressions.Regex.IsMatch(mail, @"^[^@\s]+@[^@\s]+\.[^@\s]+$")) return "That doesn't look like an email address.";
            inEmail = false;
            if (pass.Length == 0) return "Type your password.";
            return null;
        }

        void SetBusy(bool on)
        {
            busy = on;
            foreach (var f in new[] { emailField, passwordField }) f.EnableInClassList("is-busy", on);
            foreach (var v in new VisualElement[] { email, password, eye, forgot, signUp, login }) v.SetEnabled(!on);
            login.EnableInClassList("is-loading", on);
            loginText.text = on ? "Logging in…" : "Log In";
            if (on)
            {
                // a gentle pulse on the label while the account server answers
                pulse = root.schedule.Execute(() => loginText.style.opacity = 0.7f + 0.3f * Mathf.Abs(Mathf.Sin(Time.unscaledTime * 3f))).Every(33);
            }
            else { pulse?.Pause(); pulse = null; loginText.style.opacity = StyleKeyword.Null; }
        }

        void Say(string text, Tone tone)
        {
            message.text = text;
            message.EnableInClassList("is-error", tone == Tone.Error);
            message.EnableInClassList("is-info", tone == Tone.Info);
            message.AddToClassList("is-visible");
        }
        void HideMessage() { message.RemoveFromClassList("is-visible"); message.RemoveFromClassList("is-error"); message.RemoveFromClassList("is-info"); message.text = ""; }

        // ------------------------------------------------------------ for the audits
        public bool Ready => bound;
        /// <summary>Why the screen is not bound (for the audit's failure message).</summary>
        public string Diagnose()
        {
            if (!doc) return "no UIDocument";
            var top = doc.rootVisualElement;
            string kids = top == null ? "(no root)" : string.Join(",", top.Children().Select(c => c.name + "/" + c.GetType().Name));
            return "asset=" + (doc.visualTreeAsset ? doc.visualTreeAsset.name : "null") + " panelSettings=" + (doc.panelSettings ? "yes" : "null") + " theme=" + (doc.panelSettings && doc.panelSettings.themeStyleSheet ? "yes" : "null")
                + " enabled=" + isActiveAndEnabled + " rootChildren=[" + kids + "]";
        }
        public VisualElement Root => root;
        public bool Busy => busy;
        public VisualElement Element(string name) => root?.Q(name);
        public bool Visible(string name) { var e = Element(name); return e != null && e.resolvedStyle.display != DisplayStyle.None && e.resolvedStyle.visibility == Visibility.Visible; }
        public bool Enabled(string name) { var e = Element(name); return e != null && e.enabledInHierarchy; }
        public string TextOf(string name) => (Element(name) as TextElement)?.text;
        public string Message => message != null && message.ClassListContains("is-visible") ? message.text : "";
        public bool PasswordHidden => password != null && password.isPasswordField;
        public string Email { get => email.value; set => email.value = value; }
        public string Password { get => password.value; set => password.value = value; }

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
