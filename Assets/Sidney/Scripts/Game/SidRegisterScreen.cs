using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UIElements;

namespace SidneyHarbor.Game
{
    /// <summary>The Registration (Sign Up) screen, built with UI Toolkit from Resources/UI/Register/SidRegister.uxml and SidRegister.uss
    /// (the approved 1920 x 1080 frame, see Docs/REGISTER_SCREEN.md).  SidMenu builds it, as a child of the "Main menu" object, over the
    /// title when the signed-out Create account form is wanted (<see cref="Wanted"/>), exactly as it does the login screen.  It presents
    /// the form and talks to the existing account system (SidAccount.Register, SidAccount.CheckNametag); where Back / Sign In lead
    /// stays in SidMenu / SidAccountUI.  Choose a nametag and the other account states are still the uGUI card.</summary>
    public sealed class SidRegisterScreen : MonoBehaviour
    {
        public struct Actions { public Action back; public Action<string> signIn; }
        enum Tone { Hint, Error, Ok }
        enum Name { Idle, Checking, Free, Taken, Invalid, Unknown }

        /// <summary>A passwords shorter than this is refused (the frame's placeholder says so; the account system itself only needs 6).</summary>
        public const int MinPassword = 10;
        /// <summary>Where "Terms of Service." leads.  There is no published page yet: while this is empty the link only says so.</summary>
        public const string TermsUrl = "";
        const string UsernameHint = "You can use letters and numbers.";
        const string AdultNotice = "We required players to be 18 years old or over, please confirm your age";

        public static SidRegisterScreen Current { get; private set; }
        /// <summary>The registration audit answers registration and username checks itself (like SidAccount.TestDb), so the busy state,
        /// the error mapping and the double-submit guard can be exercised without creating real accounts.</summary>
        internal static Action<string, string, string, string, bool, string, bool, Action<string>> RegisterOverride;
        internal static Action<string, Action<SidAccount.Availability, string>> NameCheckOverride;

        /// <summary>Is the signed-out Create account form what the title should show now?</summary>
        public static bool Wanted => SidAccount.Current == SidAccount.Status.SignedOut && SidAccountUI.GateTab == SidAccountUI.Tab.Register;

        // a field of the form and the line beneath it
        sealed class Field { public TextField input; public VisualElement box; public Label placeholder; public Note note; }
        sealed class Note
        {
            public VisualElement box; public Label text; public Button link; readonly string idle;
            public Note(VisualElement root, string name, string idle)
            {
                box = root.Q(name); text = root.Q<Label>(name + "-text"); link = root.Q<Button>(name.Replace("-note", "-suggest")); this.idle = idle;
            }
            public void Set(string message, Tone tone, bool withLink = false)
            {
                text.text = message;
                box.EnableInClassList("is-error", tone == Tone.Error);
                box.EnableInClassList("is-ok", tone == Tone.Ok);
                box.EnableInClassList("has-link", withLink);
                box.AddToClassList("is-visible");
            }
            public void Clear()
            {
                box.RemoveFromClassList("is-error"); box.RemoveFromClassList("is-ok"); box.RemoveFromClassList("has-link");
                if (idle != null) text.text = idle; else { box.RemoveFromClassList("is-visible"); text.text = ""; }
            }
            public bool Showing => box.ClassListContains("is-error");
        }

        UIDocument doc;
        Actions actions;
        bool bound, busy;
        float lastSubmit = -1;
        VisualElement root, adultNote;
        Field email, password, username;
        Label createText, message, adultNoteText;
        Button back, eye, marketing, adult, create, terms, signIn;
        SidDropdown country;
        bool marketingOn, adultOn;
        Name nameState = Name.Idle; string nameChecked = "";
        int nameSerial, suggestions;
        IVisualElementScheduledItem pulse, nameTimer;

        /// <summary>Build the screen's UI Toolkit panel under <paramref name="parent"/> (the uGUI "Main menu" object).</summary>
        public static SidRegisterScreen Create(Transform parent, Actions actions)
        {
            var go = new GameObject("Registration screen (UI Toolkit)");
            go.SetActive(false);
            go.transform.SetParent(parent, false);
            var asset = Resources.Load<VisualTreeAsset>("UI/Register/SidRegister");
            if (!asset) Debug.LogError("register: Resources/UI/Register/SidRegister.uxml is missing");
            var doc = go.AddComponent<UIDocument>();
            doc.panelSettings = Settings();                           // like the login screen's panel (1920 x 1080, above the title, below the uGUI canvas), but see FitMatch
            doc.visualTreeAsset = asset;
            var screen = go.AddComponent<SidRegisterScreen>();
            screen.doc = doc; screen.actions = actions;
            go.SetActive(true);
            return screen;
        }

        // ------------------------------------------------------------ the panel
        /// <summary>The form is 1006 px tall in the 1920 x 1080 design, taller than the login form, so on very wide screens (where
        /// "width and height weighted evenly" makes the panel shorter than 1080) it would run off the top and bottom.  This screen has its own
        /// panel settings, and <see cref="FitMatch"/> leans the scaling towards the screen's height just enough for the form to fit.
        /// (Shrinking the form with a <c>scale</c> style instead made UI Toolkit assert and leave the Country list's rows undrawn.)</summary>
        const float FormHeight = 1040f;
        static PanelSettings panelSettings;

        internal static PanelSettings Settings()
        {
            if (panelSettings) return panelSettings;
            var login = SidLoginScreen.Settings();
            panelSettings = ScriptableObject.CreateInstance<PanelSettings>();
            panelSettings.name = "Registration panel settings";
            panelSettings.hideFlags = HideFlags.HideAndDontSave;
            panelSettings.scaleMode = PanelScaleMode.ScaleWithScreenSize;
            panelSettings.referenceResolution = new Vector2Int(1920, 1080);
            panelSettings.screenMatchMode = PanelScreenMatchMode.MatchWidthOrHeight;
            panelSettings.match = 0.5f;
            panelSettings.sortingOrder = login.sortingOrder;
            panelSettings.themeStyleSheet = login.themeStyleSheet;
            return panelSettings;
        }

        /// <summary>Sets the width / height match for a screen of this size: the least height weight (0.5 to 1) that leaves the form room.</summary>
        internal static void FitMatch(PanelSettings s, float width, float height)
        {
            if (!s || width <= 0 || height <= 0) return;
            float m = 0.5f;
            for (; m < 1f; m += 0.05f)
            {
                float scale = Mathf.Pow(width / 1920f, 1f - m) * Mathf.Pow(height / 1080f, m);
                if (height / scale >= FormHeight) break;
            }
            m = Mathf.Min(m, 1f);
            if (Mathf.Abs(s.match - m) > 0.001f) s.match = m;
        }

        int seenW, seenH;
        void FitToScreen()
        {
            var s = doc ? doc.panelSettings : null;
            if (!s || s.targetTexture) return;                          // the audit sizes its own render textures
            if (Screen.width == seenW && Screen.height == seenH) return;
            seenW = Screen.width; seenH = Screen.height;
            FitMatch(s, seenW, seenH);
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { Current = null; RegisterOverride = null; NameCheckOverride = null; panelSettings = null; }

        // ------------------------------------------------------------ binding
        void OnEnable() { Current = this; bound = false; TryBind(); }
        void OnDisable() { if (Current == this) Current = null; bound = false; pulse?.Pause(); nameTimer?.Pause(); }
        void Update() { FitToScreen(); if (!bound) TryBind(); }

        void TryBind()
        {
            var top = doc ? doc.rootVisualElement : null;
            root = top?.Q("register-root");
            if (root == null) return;
            bound = true;

            email = MakeField("email", "email-note", null);
            password = MakeField("password", "password-note", null);
            username = MakeField("username", "username-note", UsernameHint);
            message = root.Q<Label>("register-message"); createText = root.Q<Label>("create-text");
            back = root.Q<Button>("back-button"); eye = root.Q<Button>("eye-button"); marketing = root.Q<Button>("marketing-row");
            create = root.Q<Button>("create-button"); terms = root.Q<Button>("terms-button"); signIn = root.Q<Button>("signin-button");
            adult = root.Q<Button>("adult-row"); adultNote = root.Q("adult-note"); adultNoteText = root.Q<Label>("adult-note-text");
            country = new SidDropdown(root.Q("country-field"), root.Q<Label>("country-text"), root.Q("country-chevron"), root.Q("country-list"), root.Q<ScrollView>("country-scroll"), "Select an Option");
            country.SetOptions(SidNationality.Countries);

            var art = Resources.Load<Texture2D>(SidTitleScreen.BackgroundArt);
            if (art) root.Q("login-background").style.backgroundImage = new StyleBackground(art);

            SetupField(email, 120, false); SetupField(password, 128, true); SetupField(username, SidNametag.Max, false);
            email.input.RegisterValueChangedCallback(_ => { if (email.note.Showing) { email.box.RemoveFromClassList("is-error"); email.note.Clear(); } HideMessage(); });
            password.input.RegisterValueChangedCallback(_ =>
            {
                if (password.note.Showing && password.input.value.Length >= MinPassword) { password.box.RemoveFromClassList("is-error"); password.note.Clear(); }
                HideMessage();
            });
            username.input.RegisterValueChangedCallback(_ => { HideMessage(); UsernameChanged(); });
            email.input.RegisterCallback<FocusOutEvent>(_ => { if (email.input.value.Trim().Length > 0) CheckEmail(); });
            password.input.RegisterCallback<FocusOutEvent>(_ => { if (password.input.value.Length > 0) CheckPassword(); });

            back.clicked += () => Go(actions.back);
            signIn.clicked += () => Go(() => actions.signIn?.Invoke(email.input.value));
            create.clicked += Submit;
            eye.clicked += TogglePassword;
            marketing.clicked += () => { SidAudio.Click(); SetMarketing(!marketingOn); };
            adult.clicked += () => { SidAudio.Click(); SetAdult(!adultOn); };
            terms.clicked += OpenTerms;
            username.note.link.clicked += UseSuggestion;
            root.RegisterCallback<KeyDownEvent>(OnKeyDown, TrickleDown.TrickleDown);


            if (!string.IsNullOrEmpty(SidAccount.Notice)) { Say(SidAccount.Notice, Tone.Hint); SidAccount.Notice = null; }
            root.schedule.Execute(() => email.input.Focus()).StartingIn(60);          // the frame shows the email field focused
        }

        Field MakeField(string name, string note, string idleNote) => new Field
        {
            input = root.Q<TextField>(name + "-input"), box = root.Q(name + "-field"), placeholder = root.Q<Label>(name + "-placeholder"),
            note = new Note(root, note, idleNote)
        };

        static void Go(Action act) { SidAudio.Click(); act?.Invoke(); }

        void SetupField(Field f, int maxLength, bool secret)
        {
            f.input.maxLength = maxLength;
            f.input.isPasswordField = secret; f.input.maskChar = '•';
            f.input.textSelection.cursorColor = new Color(0.176f, 0.263f, 0.380f);
            f.input.textSelection.selectionColor = new Color(0.165f, 0.459f, 0.831f, 0.30f);
            f.input.RegisterValueChangedCallback(_ => f.placeholder.style.display = string.IsNullOrEmpty(f.input.value) ? DisplayStyle.Flex : DisplayStyle.None);
            f.input.RegisterCallback<FocusInEvent>(_ => f.box.AddToClassList("is-focused"));
            f.input.RegisterCallback<FocusOutEvent>(_ => f.box.RemoveFromClassList("is-focused"));
        }

        void TogglePassword()
        {
            bool show = password.input.isPasswordField;
            password.input.isPasswordField = !show;
            eye.EnableInClassList("is-shown", show);
            eye.tooltip = show ? "Hide password" : "Show password";
            password.input.Focus();
        }

        void SetMarketing(bool on) { marketingOn = on; marketing.EnableInClassList("is-checked", on); }

        void SetAdult(bool on)
        {
            adultOn = on; adult.EnableInClassList("is-checked", on);
            if (on) ClearAdultError();
        }
        void ShowAdultError() { adult.AddToClassList("is-error"); adultNote.AddToClassList("is-error"); adultNoteText.text = SidAccount.AgeRequired; }
        void ClearAdultError() { adult.RemoveFromClassList("is-error"); adultNote.RemoveFromClassList("is-error"); adultNoteText.text = AdultNotice; }

        void OpenTerms()
        {
            SidAudio.Click();
            if (!string.IsNullOrEmpty(TermsUrl)) Application.OpenURL(TermsUrl);
            else Say("The Terms of Service page isn’t available yet.", Tone.Hint);
        }

        // ------------------------------------------------------------ keyboard
        void OnKeyDown(KeyDownEvent e)
        {
            if (e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter)
            {
                if (e.target is VisualElement t && (email.input.Contains(t) || password.input.Contains(t) || username.input.Contains(t))) { Submit(); Stop(e); }
            }
            else if (e.keyCode == KeyCode.Escape && country.IsOpen) { CloseOverlay(); Stop(e); }
            else if (e.keyCode == KeyCode.Tab)
            {
                country.Close();
                var order = new List<VisualElement> { email.input, password.input, eye, username.input, username.note.link, country.Field, adult, marketing, create, terms, signIn, back };
                order.RemoveAll(v => !v.enabledInHierarchy || v.resolvedStyle.display == DisplayStyle.None);
                if (order.Count == 0) return;
                var focused = root.panel?.focusController?.focusedElement as VisualElement;
                int at = order.FindIndex(v => v == focused || (focused != null && v.Contains(focused)));
                int next = at < 0 ? 0 : (at + (e.shiftKey ? -1 : 1) + order.Count) % order.Count;
                order[next].Focus();
                Stop(e);
            }
        }
        static void Stop(KeyDownEvent e) { e.StopPropagation(); e.PreventDefault(); }

        // ------------------------------------------------------------ checking the form
        static string Wording(string s) => s?.Replace("Nametags", "Usernames").Replace("nametags", "usernames").Replace("Nametag", "Username").Replace("nametag", "username");

        string EmailProblem()
        {
            string mail = email.input.value.Trim();
            if (mail.Length == 0) return "Type your email address.";
            if (!System.Text.RegularExpressions.Regex.IsMatch(mail, @"^[^@\s]+@[^@\s]+\.[^@\s]+$")) return "That doesn’t look like an email address.";
            return null;
        }
        string PasswordProblem()
        {
            string pass = password.input.value;
            if (pass.Length == 0) return "Create a password.";
            if (pass.Length < MinPassword) return "Password should be at least " + MinPassword + " characters.";
            return null;
        }
        string UsernameProblem()
        {
            if (nameState == Name.Taken && nameChecked == SidNametag.Clean(username.input.value)) return TakenText;
            return Wording(SidNametag.Problem(username.input.value));
        }
        const string TakenText = "This username is not available,";

        bool CheckEmail() { var p = EmailProblem(); email.box.EnableInClassList("is-error", p != null); if (p != null) email.note.Set(p, Tone.Error); else email.note.Clear(); return p == null; }
        bool CheckPassword() { var p = PasswordProblem(); password.box.EnableInClassList("is-error", p != null); if (p != null) password.note.Set(p, Tone.Error); else password.note.Clear(); return p == null; }

        // ------------------------------------------------------------ the username: live availability
        void UsernameChanged()
        {
            nameSerial++;
            nameTimer?.Pause();
            username.box.RemoveFromClassList("is-success"); username.box.RemoveFromClassList("is-error");
            nameState = Name.Idle; nameChecked = "";
            if (string.IsNullOrWhiteSpace(username.input.value)) { username.note.Clear(); return; }
            username.note.Clear();                                    // back to the supportive text while the player is still typing
            int mine = nameSerial;
            nameTimer = root.schedule.Execute(() => { if (mine == nameSerial) RunNameCheck(mine); });
            nameTimer.StartingIn(500);
        }

        void RunNameCheck(int mine)
        {
            string value = username.input.value, clean = SidNametag.Clean(value);
            var problem = Wording(SidNametag.Problem(value));
            if (problem != null) { nameState = Name.Invalid; nameChecked = clean; ShowNameError(problem, false); return; }
            nameState = Name.Checking;
            username.note.Set("Checking “" + clean + "”…", Tone.Hint);
            (NameCheckOverride ?? SidAccount.CheckNametag)(value, (a, msg) =>
            {
                if (!this || !bound || mine != nameSerial) return;
                nameChecked = clean;
                switch (a)
                {
                    case SidAccount.Availability.Free:
                    case SidAccount.Availability.Mine:
                        nameState = Name.Free; username.box.AddToClassList("is-success"); username.note.Set("“" + clean + "” is available.", Tone.Hint); break;
                    case SidAccount.Availability.Taken:
                        nameState = Name.Taken; ShowNameError(TakenText, true); break;
                    case SidAccount.Availability.Invalid:
                        nameState = Name.Invalid; ShowNameError(Wording(msg), false); break;
                    default:
                        nameState = Name.Unknown; username.note.Set("Couldn’t check right now. It’s checked again when you create your account.", Tone.Hint); break;
                }
            });
        }

        void ShowNameError(string text, bool suggest)
        {
            username.box.RemoveFromClassList("is-success"); username.box.AddToClassList("is-error");
            username.note.Set(text, Tone.Error, suggest);
        }

        /// <summary>"Try a suggested username.": put a free-looking variation in the field.</summary>
        void UseSuggestion()
        {
            SidAudio.Click();
            username.input.value = SidNametag.Suggest(username.input.value, suggestions++);
            username.input.Focus();
        }

        // ------------------------------------------------------------ creating the account
        /// <summary>Check the form (the age box included), then register through the account system.  Success makes the account
        /// ready (SidMenu hears it and rebuilds the title signed in), so this screen is usually gone when the callback runs.</summary>
        void Submit()
        {
            if (!bound || busy || Time.unscaledTime - lastSubmit < 0.25f) return;     // Enter can arrive as a key and as a "submit" at once
            lastSubmit = Time.unscaledTime;
            HideMessage();
            bool okMail = CheckEmail(), okPass = CheckPassword();
            string nameProblem = UsernameProblem();
            if (nameProblem != null) ShowNameError(nameProblem, nameProblem == TakenText);
            if (!adultOn) ShowAdultError();
            if (!okMail || !okPass || nameProblem != null || !adultOn)
            {
                country.Close();
                (!okMail ? email.input : !okPass ? password.input : nameProblem != null ? username.input : (VisualElement)adult).Focus();
                return;
            }
            SidAudio.Click();
            Register();
        }

        /// <summary>Close what is open on top of the form (the Country list): Esc.  False when nothing was, so Esc can go on to close the screen.</summary>
        public bool CloseOverlay()
        {
            if (country == null || !country.IsOpen) return false;
            country.Close();
            country.Field.Focus();
            return true;
        }

        void Register()
        {
            country.Close();
            string mail = email.input.value.Trim(), pass = password.input.value, tag = SidNametag.Clean(username.input.value);
            bool wasOn = SidAccount.MarketingOptIn, on = marketingOn;
            SidAccount.MarketingOptIn = on;                           // saved with the account's local copy when registration goes through
            HideMessage(); SetBusy(true);
            // the design has no "confirm password" box (the eye shows what was typed), so the password is its own confirmation
            (RegisterOverride ?? SidAccount.Register)(tag, mail, pass, pass, adultOn, country.Value, SidAccount.Remember, error =>
            {
                if (error != null && SidAccount.Current == SidAccount.Status.SignedOut) SidAccount.MarketingOptIn = wasOn;       // nothing was created: forget the choice
                if (!this || !bound) return;                          // the title was rebuilt (signed in) or closed meanwhile
                SetBusy(false);
                if (error == null) return;
                Fail(error);
            });
        }

        /// <summary>Put a registration error where it belongs: under the field it is about, or in the line under the terms.</summary>
        void Fail(string error)
        {
            if (error.Contains("already an account")) { email.box.AddToClassList("is-error"); email.note.Set("That email already has an account. Try signing in.", Tone.Error); email.input.Focus(); }
            else if (error.Contains("look like an email")) { email.box.AddToClassList("is-error"); email.note.Set(error, Tone.Error); email.input.Focus(); }
            else if (error == SidAccount.AgeRequired) { ShowAdultError(); adult.Focus(); }
            else if (error.Contains("already taken"))
            {
                nameState = Name.Taken; nameChecked = SidNametag.Clean(username.input.value);
                ShowNameError(TakenText, true); username.input.Focus();
            }
            else if (error.Contains("at least 6 characters") || error.Contains("Passwords need")) { password.box.AddToClassList("is-error"); password.note.Set("Password should be at least " + MinPassword + " characters.", Tone.Error); password.input.Focus(); }
            else Say(Wording(error), Tone.Error);
        }

        void SetBusy(bool on)
        {
            busy = on;
            foreach (var f in new[] { email, password, username }) f.box.EnableInClassList("is-busy", on);
            country.Close();
            foreach (var v in new VisualElement[] { email.input, password.input, username.input, eye, country.Field, adult, marketing, terms, signIn, back, create }) v.SetEnabled(!on);
            create.EnableInClassList("is-loading", on);
            createText.text = on ? "Creating account…" : "Create Account";
            if (on) pulse = root.schedule.Execute(() => createText.style.opacity = 0.7f + 0.3f * Mathf.Abs(Mathf.Sin(Time.unscaledTime * 3f))).Every(33);
            else { pulse?.Pause(); pulse = null; createText.style.opacity = StyleKeyword.Null; }
        }

        void Say(string text, Tone tone)
        {
            message.text = text;
            message.EnableInClassList("is-error", tone == Tone.Error);
            message.EnableInClassList("is-info", tone == Tone.Hint);
            message.AddToClassList("is-visible");
        }
        void HideMessage() { if (message == null) return; message.RemoveFromClassList("is-visible"); message.RemoveFromClassList("is-error"); message.RemoveFromClassList("is-info"); message.text = ""; }

        // ------------------------------------------------------------ for the audits
        public bool Ready => bound;
        public string Diagnose()
        {
            if (!doc) return "no UIDocument";
            var top = doc.rootVisualElement;
            string kids = top == null ? "(no root)" : string.Join(",", top.Children().Select(c => c.name + "/" + c.GetType().Name));
            return "asset=" + (doc.visualTreeAsset ? doc.visualTreeAsset.name : "null") + " panelSettings=" + (doc.panelSettings ? "yes" : "null") + " enabled=" + isActiveAndEnabled + " rootChildren=[" + kids + "]";
        }
        public VisualElement Root => root;
        public bool Busy => busy;
        public VisualElement Element(string name) => root?.Q(name);
        public bool Visible(string name) { var e = Element(name); return e != null && e.resolvedStyle.display != DisplayStyle.None && e.resolvedStyle.visibility == Visibility.Visible; }
        public bool Enabled(string name) { var e = Element(name); return e != null && e.enabledInHierarchy; }
        public string TextOf(string name) => (Element(name) as TextElement)?.text;
        public string Message => message != null && message.ClassListContains("is-visible") ? message.text : "";
        public bool PasswordHidden => password != null && password.input.isPasswordField;
        public bool MarketingChecked => marketingOn;
        public string Email { get => email.input.value; set => email.input.value = value; }
        public string Password { get => password.input.value; set => password.input.value = value; }
        public string Username { get => username.input.value; set => username.input.value = value; }
        public bool AdultChecked => adultOn;
        public SidDropdown Country => country;
        public string CountryCode { get => country.Value; set => country.Value = value; }
        public string AdultNoteText => adultNoteText.text;
        public bool AdultNoteIsError => adultNote.ClassListContains("is-error");
        /// <summary>The text of the line under a field ("email", "password", "username"), or "" while it is hidden.</summary>
        public string NoteOf(string field)
        {
            var f = field == "email" ? email : field == "password" ? password : username;
            return f.note.box.resolvedStyle.display == DisplayStyle.None ? "" : f.note.text.text;
        }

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
