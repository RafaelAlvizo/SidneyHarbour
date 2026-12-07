using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using UnityEngine;
using UnityEngine.UIElements;

namespace SidneyHarbor.Game
{
    /// <summary>The My Profile screen ("Sidney Passport"), built with UI Toolkit from Resources/UI/Profile/SidProfile.uxml and SidProfile.uss (the
    /// approved Profile, Edit Profile and More Options frames, see Docs/PROFILE_SCREEN.md).  It shows the signed-in account (SidAccount: nametag,
    /// bio = the profile's motto, member since, friends, houses, nationality, the portrait of the outfit being worn, the coin balance) and is
    /// opened by SidAccountUI.OpenProfile (title chip, pause menu), as a window on SidWindows' stack.
    /// <b>Back</b> closes it.  <b>Edit Profile</b> opens the username / bio modal (Apply Changes saves through SidAccount.ClaimNametag and
    /// SaveMotto; the username can change once every two weeks).  <b>More</b> opens Sign Out, Email Me a Reset Link, Change Password and Delete
    /// Account; the three that need more than a press ask in a small dialog in the same style.</summary>
    public sealed class SidProfileScreen : MonoBehaviour
    {
        /// <summary>What the screen shows (read from the account each time; the audits swap it with <see cref="DataOverride"/>).</summary>
        public sealed class Data
        {
            public string name = "", bio = "", nationality = "";
            public DateTime? since;
            public int friends, houses, coins;
            public bool verified;
            public Texture2D avatar;
        }
        public enum Modal { None, Edit, More, Dialog }

        public static SidProfileScreen Current { get; private set; }

        // ---- the audits stand in for the account system (nothing real is created, changed or deleted)
        internal static Func<Data> DataOverride;
        internal static Action<string, Action<string>> ClaimOverride, MottoOverride, ResetOverride, DeleteOverride;
        internal static Action<string, string, string, Action<string>> PasswordOverride;
        internal static Action<Action<DateTime?, string>> CooldownOverride;
        internal static Action<string, Action<SidAccount.Availability, string>> CheckOverride;
        internal static Action SignOutOverride;

        const string UserNote = "You can change your username once every two weeks";
        // The supplied prototype recording: the blue page wipes down first, then the passport rises and straightens.
        const float WipeSeconds = 0.52f, CardDelay = 0.43f, CardSeconds = 0.55f;
        const float ModalSeconds = 0.18f;
        static PanelSettings panelSettings;
        UIDocument doc;
        Action closeAction;
        bool bound;
        Modal open;
        VisualElement root, background, design, modalLayer, scrim, toast, editModal, moreModal, dialog;
        enum Motion { Entering, Idle, Leaving }
        Motion motion = Motion.Entering;
        float motionStart, modalStart, modalFrom, exitWipeFrom = 1f, exitCardFrom = 1f;
        VisualElement animatedModal;
        bool modalClosing, closeRequested;
        VisualElement userBox, bioBox;
        TextField userInput, bioInput;
        Label userNote, bioNote, toastText, nameLabel, bioLabel;
        Button editBtn, moreBtn, backBtn, plusBtn, applyBtn, editClose, editX, moreX, resetBtn;
        bool locked, editBusy, dialogBusy, resetBusy;
        int checkSerial, cooldownSerial;
        float lastSubmit;
        IVisualElementScheduledItem nameCheck, toastTimer;
        Func<bool> escape;
        readonly List<VisualElement> dialogControls = new List<VisualElement>();

        // ------------------------------------------------------------ creation
        /// <summary>Build the screen under <paramref name="parent"/>.  <paramref name="close"/> runs for Back (SidAccountUI passes SidWindows.CloseTop).</summary>
        public static SidProfileScreen Create(Transform parent, Action close)
        {
            var go = new GameObject("Modal Profile");
            go.SetActive(false);
            go.transform.SetParent(parent, false);
            var asset = Resources.Load<VisualTreeAsset>("UI/Profile/SidProfile");
            if (!asset) Debug.LogError("profile: Resources/UI/Profile/SidProfile.uxml is missing");
            var doc = go.AddComponent<UIDocument>();
            doc.panelSettings = Settings();
            doc.visualTreeAsset = asset;
            var screen = go.AddComponent<SidProfileScreen>();
            screen.doc = doc; screen.closeAction = close;
            go.SetActive(true);
            return screen;
        }

        /// <summary>1920 x 1080 reference, scaled like the other UI Toolkit screens; above the uGUI canvas (10) and Settings (20), below the tutorial card (40).</summary>
        internal static PanelSettings Settings()
        {
            if (panelSettings) return panelSettings;
            panelSettings = ScriptableObject.CreateInstance<PanelSettings>();
            panelSettings.name = "Profile panel settings";
            panelSettings.hideFlags = HideFlags.HideAndDontSave;
            panelSettings.scaleMode = PanelScaleMode.ScaleWithScreenSize;
            panelSettings.referenceResolution = new Vector2Int(1920, 1080);
            panelSettings.screenMatchMode = PanelScreenMatchMode.MatchWidthOrHeight;
            panelSettings.match = 0.5f;
            panelSettings.sortingOrder = 21;
            panelSettings.themeStyleSheet = Resources.Load<ThemeStyleSheet>("UI/Profile/SidProfileTheme");
            return panelSettings;
        }
        internal static PanelSettings PanelSettingsForAudit => Settings();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            panelSettings = null; Current = null;
            DataOverride = null; ClaimOverride = MottoOverride = ResetOverride = DeleteOverride = null; PasswordOverride = null; CooldownOverride = null; CheckOverride = null; SignOutOverride = null;
        }

        // ------------------------------------------------------------ binding
        void OnEnable()
        {
            Current = this; bound = false;
            SidAccount.Changed += AccountChanged;
            escape = () =>
            {
                if (SidWindows.IsTracked(gameObject) && !SidWindows.IsTop(gameObject)) return false;
                if (open != Modal.None) { HideModal(); return true; }
                RequestClose(); return true;
            };      // Esc closes a modal first, then animates the screen away
            SidGame.EscapeHandlers.Add(escape);
            TryBind();
        }
        void OnDisable()
        {
            if (Current == this) Current = null;
            SidAccount.Changed -= AccountChanged;
            if (escape != null) SidGame.EscapeHandlers.Remove(escape);
            bound = false; checkSerial++; cooldownSerial++;
        }
        void Update()
        {
            if (!bound) TryBind();
            if (!bound) return;
            TickScreenMotion();
            TickModalMotion();
        }

        void TryBind()
        {
            var top = doc ? doc.rootVisualElement : null;
            root = top?.Q("pp-root");
            if (root == null) return;
            bound = true;

            background = root.Q("pp-background"); design = root.Q("pp-design"); modalLayer = root.Q("pp-modal-layer"); scrim = root.Q("pp-scrim"); toast = root.Q("pp-toast");
            toastText = root.Q<Label>("pp-toast-text"); nameLabel = root.Q<Label>("pp-name"); bioLabel = root.Q<Label>("pp-bio");
            editModal = root.Q("edit-modal"); moreModal = root.Q("more-modal"); dialog = root.Q("dialog-modal");
            backBtn = root.Q<Button>("back-button"); editBtn = root.Q<Button>("edit-button"); moreBtn = root.Q<Button>("more-button"); plusBtn = root.Q<Button>("plus-button");
            root.RegisterCallback<GeometryChangedEvent>(_ => Fit());
            bioLabel.RegisterCallback<GeometryChangedEvent>(_ => MoveFacts());          // a longer bio pushes the dashed rule and the facts down

            backBtn.clicked += () => { SidAudio.Click(); RequestClose(); };
            editBtn.clicked += () => { SidAudio.Click(); OpenEdit(); };
            moreBtn.clicked += () => { SidAudio.Click(); OpenMore(); };
            plusBtn.clicked += () => { SidAudio.Click(); Toast("Buying coins isn't available yet."); };

            // Edit Profile
            userBox = root.Q("user-box"); bioBox = root.Q("bio-box");
            userInput = root.Q<TextField>("user-input"); bioInput = root.Q<TextField>("bio-input");
            userNote = root.Q<Label>("user-note"); bioNote = root.Q<Label>("bio-note");
            applyBtn = root.Q<Button>("edit-apply"); editClose = root.Q<Button>("edit-close"); editX = root.Q<Button>("edit-x");
            SetupField(userInput, userBox, SidNametag.Max);
            SetupField(bioInput, bioBox, SidAccount.MottoMax);
            userInput.RegisterValueChangedCallback(e => OnUserChanged(e.newValue));
            bioInput.RegisterValueChangedCallback(_ => { bioBox.RemoveFromClassList("is-error"); SetNote(bioNote, "", null); });
            userInput.RegisterCallback<KeyDownEvent>(e => { if (e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter) { ApplyEdit(); e.StopPropagation(); } }, TrickleDown.TrickleDown);
            applyBtn.clicked += () => ApplyEdit();
            editClose.clicked += () => { SidAudio.Click(); HideModal(); };
            editX.clicked += () => { SidAudio.Click(); HideModal(); };

            // More Options
            moreX = root.Q<Button>("more-x"); resetBtn = root.Q<Button>("reset-button");
            moreX.clicked += () => { SidAudio.Click(); HideModal(); };
            root.Q<Button>("signout-button").clicked += () => { SidAudio.Click(); OpenSignOut(); };
            resetBtn.clicked += () => { SidAudio.Click(); SendReset(); };
            root.Q<Button>("password-button").clicked += () => { SidAudio.Click(); OpenPassword(); };
            root.Q<Button>("delete-button").clicked += () => { SidAudio.Click(); OpenDelete(); };

            Refresh();
            Fit();
            motionStart = Time.unscaledTime;
            SetScreenMotion(0f, 0f);
            design.style.overflow = Overflow.Hidden;
            root.style.opacity = 1f;
        }

        static float Ease(float t)
        {
            t = Mathf.Clamp01(t);
            return t * t * (3f - 2f * t);
        }

        void SetScreenMotion(float wipe, float card)
        {
            float height = Mathf.Max(1080f, root.layout.height);
            background.style.translate = new StyleTranslate(new Translate(0, -height * (1f - wipe)));
            // The card's art starts 1200 px above its design box, so move the whole box far enough
            // that no part of the passport can ghost through the blue wipe.
            design.style.translate = new StyleTranslate(new Translate(0, (height + 1200f) * (1f - card)));
            design.style.rotate = new StyleRotate(new Rotate(new Angle(-7f * (1f - card), AngleUnit.Degree)));
            design.style.opacity = card;
        }

        void TickScreenMotion()
        {
            if (motion == Motion.Idle) return;
            float elapsed = Time.unscaledTime - motionStart;
            if (motion == Motion.Entering)
            {
                SetScreenMotion(Ease(elapsed / WipeSeconds), Ease((elapsed - CardDelay) / CardSeconds));
                if (elapsed >= CardDelay + CardSeconds)
                {
                    SetScreenMotion(1f, 1f);
                    design.style.overflow = Overflow.Visible;
                    motion = Motion.Idle;
                }
            }
            else
            {
                // Return along the same path, so the screen beneath is uncovered without a jump.
                float card = exitCardFrom * (1f - Ease(elapsed / CardSeconds));
                float wipe = exitWipeFrom * (1f - Ease((elapsed - CardSeconds * 0.7f) / WipeSeconds));
                SetScreenMotion(wipe, card);
                if (elapsed >= CardSeconds * 0.7f + WipeSeconds) { motion = Motion.Idle; closeAction?.Invoke(); }
            }
        }

        void RequestClose()
        {
            if (closeRequested) return;
            if (open != Modal.None) { HideModal(); return; }
            closeRequested = true;
            if (motion == Motion.Entering)
            {
                float elapsed = Time.unscaledTime - motionStart;
                exitWipeFrom = Ease(elapsed / WipeSeconds);
                exitCardFrom = Ease((elapsed - CardDelay) / CardSeconds);
            }
            motion = Motion.Leaving;
            motionStart = Time.unscaledTime;
            design.style.overflow = Overflow.Hidden;
            foreach (var b in design.Query<Button>().ToList()) b.focusable = false;
        }

        static void SetupField(TextField field, VisualElement box, int maxLength)
        {
            field.maxLength = maxLength;
            field.selectAllOnFocus = false; field.selectAllOnMouseUp = false;      // the design opens with the caret, not a selection
            field.textSelection.cursorColor = new Color(0.176f, 0.263f, 0.380f);
            field.textSelection.selectionColor = new Color(0.165f, 0.459f, 0.831f, 0.30f);
            field.RegisterCallback<FocusInEvent>(_ => box.AddToClassList("is-focused"));
            field.RegisterCallback<FocusOutEvent>(_ => box.RemoveFromClassList("is-focused"));
        }

        /// <summary>The 1920 x 1080 design box is shown whole (never enlarged past 1:1) and centred; the blue backdrop fills the rest.</summary>
        void Fit()
        {
            if (root == null) return;
            float w = root.layout.width, h = root.layout.height;
            if (float.IsNaN(w) || w < 1 || h < 1) return;
            float k = Mathf.Min(1f, Mathf.Min(w / 1920f, h / 1080f));
            foreach (var e in new[] { design, modalLayer })
            {
                e.style.left = (w - 1920f) / 2f; e.style.top = (h - 1080f) / 2f;
                e.style.scale = new StyleScale(new Scale(new Vector3(k, k, 1)));
            }
        }

        void AccountChanged()
        {
            if (!SidAccount.SignedIn && DataOverride == null) { closeAction?.Invoke(); return; }       // signed out or deleted from somewhere else
            if (bound) Refresh();
        }

        // ------------------------------------------------------------ what it shows
        static Data Read()
        {
            if (DataOverride != null) return DataOverride();
            var p = SidAccount.Profile; var st = SidAccount.Stats;
            var d = new Data
            {
                name = SidAccount.Nametag, bio = p != null ? p.motto ?? "" : "", since = SidAccount.MemberSince,
                friends = st.friends, houses = st.houses, coins = st.coins, verified = SidAccount.EmailVerified,
                nationality = string.IsNullOrEmpty(st.nationality) ? SidNationality.SystemCode() : st.nationality,
            };
            d.avatar = PassportPortrait(LookId());
            return d;
        }
        internal static Texture2D PassportPortrait(string lookId)
        {
            SidAvatarCatalog.CharacterEntry character = SidAppearance.Pictured(lookId);
            if (character == null && !string.IsNullOrEmpty(lookId)) character = SidAvatarCatalog.Character(lookId);
            if (character != null) return string.IsNullOrEmpty(character.passportPortrait)
                ? null : Resources.Load<Texture2D>(character.passportPortrait);
            var sprite = SidUI.Portrait(lookId);
            return sprite ? sprite.texture : null;
        }
        static string LookId()
        {
            if (SidGame.I && SidGame.I.Started) return SidLooks.ModelId(SidSave.State.look);
            string look = SidAccount.Profile != null && SidAccount.Profile.stats != null ? SidAccount.Profile.stats.look : "";
            return string.IsNullOrEmpty(look) ? SidSave.Settings.modelId : look;
        }

        /// <summary>Put the account's numbers and words into the screen.</summary>
        public void Refresh()
        {
            if (!bound) return;
            var d = Read();
            nameLabel.text = string.IsNullOrEmpty(d.name) ? "No username yet" : d.name;
            bool noBio = string.IsNullOrWhiteSpace(d.bio);
            bioLabel.text = noBio ? "No bio yet. Press Edit Profile to write one." : d.bio.Trim();
            bioLabel.EnableInClassList("is-empty", noBio);
            root.Q<Label>("pp-since").text = d.since.HasValue ? d.since.Value.ToString("MMM d yyyy", CultureInfo.InvariantCulture).ToUpperInvariant() : "–";
            root.Q<Label>("pp-joined").text = d.since.HasValue ? d.since.Value.ToString("MMMM d yyyy", CultureInfo.InvariantCulture) : "–";
            root.Q<Label>("pp-friends").text = d.friends.ToString(CultureInfo.InvariantCulture);
            root.Q<Label>("pp-houses").text = d.houses.ToString(CultureInfo.InvariantCulture);
            string word = SidNationality.Word(d.nationality);
            root.Q<Label>("pp-nation").text = string.IsNullOrEmpty(word) ? "Not set" : word;
            ShowFlag(root.Q("pp-flag"), d.nationality);
            root.Q<Label>("pp-coins-text").text = d.coins.ToString("N0", CultureInfo.InvariantCulture);
            var face = ShowPortrait ? d.avatar : null;
            root.Q("pp-avatar-image").style.backgroundImage = face ? new StyleBackground(face) : new StyleBackground(StyleKeyword.None);
            root.Q("pp-badge").EnableInClassList("is-shown", d.verified);
            MoveFacts();
        }

        /// <summary>Show the saved character's portrait on the passport.</summary>
        public const bool ShowPortrait = true;

        /// <summary>The nationality's flag (Resources/UI/Flags/&lt;code&gt;.png, one per country of <see cref="SidNationality.Countries"/>), fitted into a
        /// 42 x 28 box keeping its shape, so it reads at the text's size whether it is 3:2, 2:1 or square.  Hidden when there is none.</summary>
        public const float FlagBoxWidth = 42f, FlagBoxHeight = 28f;
        static void ShowFlag(VisualElement box, string code)
        {
            var flag = string.IsNullOrWhiteSpace(code) ? null : Resources.Load<Texture2D>("UI/Flags/" + code.Trim().ToLowerInvariant());
            box.style.backgroundImage = flag ? new StyleBackground(flag) : new StyleBackground(StyleKeyword.None);
            box.style.display = flag ? DisplayStyle.Flex : DisplayStyle.None;
            if (!flag) return;
            float k = Mathf.Min(FlagBoxWidth / flag.width, FlagBoxHeight / flag.height);
            box.style.width = Mathf.Round(flag.width * k); box.style.height = Mathf.Round(flag.height * k);
        }

        const float BioRoom = 64f;                                              // the two lines the frame has room for
        void MoveFacts()
        {
            float extra = Mathf.Max(0f, bioLabel.layout.height - BioRoom - 1f);
            var shift = new StyleTranslate(new Translate(0, extra));
            root.Q("pp-dash-2").style.translate = shift;
            root.Q("pp-facts").style.translate = shift;
        }

        // ------------------------------------------------------------ the short message
        public void Toast(string message, bool error = false)
        {
            if (!bound) return;
            toastText.text = message;
            toast.EnableInClassList("is-error", error);
            toast.AddToClassList("is-shown");
            toastTimer?.Pause();
            toastTimer = root.schedule.Execute(() => toast.RemoveFromClassList("is-shown"));
            toastTimer.StartingIn(error ? 5000 : 3500);
        }

        // ------------------------------------------------------------ modals
        void ShowModal(Modal which)
        {
            FinishModalMotion();
            open = which;
            foreach (var b in design.Query<Button>().ToList()) b.focusable = false;       // nothing behind the shade takes the keyboard
            scrim.AddToClassList("is-open");
            editModal.EnableInClassList("is-open", which == Modal.Edit);
            moreModal.EnableInClassList("is-open", which == Modal.More);
            dialog.EnableInClassList("is-open", which == Modal.Dialog);
            animatedModal = which == Modal.Edit ? editModal : which == Modal.More ? moreModal : dialog;
            animatedModal.SetEnabled(true);
            modalClosing = false; modalStart = Time.unscaledTime;
            animatedModal.style.opacity = 0.04f;
            animatedModal.style.translate = new StyleTranslate(new Translate(0, 18));
            scrim.style.opacity = 0.04f;
        }

        /// <summary>Close whichever modal is up (Close, the cross, Esc).</summary>
        public void HideModal()
        {
            if (open == Modal.None) return;
            open = Modal.None; checkSerial++; cooldownSerial++;
            nameCheck?.Pause();
            modalClosing = true; modalStart = Time.unscaledTime;
            modalFrom = animatedModal == null ? 1f : Mathf.Clamp01(animatedModal.resolvedStyle.opacity);
            animatedModal?.SetEnabled(false);
            foreach (var b in design.Query<Button>().ToList()) b.focusable = true;
            editBusy = dialogBusy = false;
            editBtn.Focus();
        }

        void TickModalMotion()
        {
            if (animatedModal == null) return;
            float eased = Ease((Time.unscaledTime - modalStart) / ModalSeconds);
            if (modalClosing)
            {
                animatedModal.style.opacity = modalFrom * (1f - eased);
                animatedModal.style.translate = new StyleTranslate(new Translate(0, 18f * eased));
                scrim.style.opacity = modalFrom * (1f - eased);
                if (eased >= 1f) FinishModalMotion();
            }
            else
            {
                animatedModal.style.opacity = Mathf.Lerp(0.04f, 1f, eased);
                animatedModal.style.translate = new StyleTranslate(new Translate(0, 18f * (1f - eased)));
                scrim.style.opacity = Mathf.Lerp(0.04f, 1f, eased);
            }
        }

        void FinishModalMotion()
        {
            if (animatedModal == null) return;
            animatedModal.RemoveFromClassList("is-open");
            animatedModal.style.opacity = 1f;
            animatedModal.style.translate = new StyleTranslate(new Translate(0, 0));
            animatedModal = null;
            scrim.RemoveFromClassList("is-open");
            scrim.style.opacity = 1f;
        }

        // ------------------------------------------------------------ Edit Profile
        public void OpenEdit()
        {
            if (!bound) return;
            userInput.SetEnabled(true); userBox.RemoveFromClassList("is-locked"); locked = false;
            var d = Read();
            userInput.SetValueWithoutNotify(d.name);
            bioInput.SetValueWithoutNotify(d.bio ?? "");
            userBox.RemoveFromClassList("is-error"); userBox.RemoveFromClassList("is-good"); bioBox.RemoveFromClassList("is-error");
            SetNote(userNote, UserNote, null); SetNote(bioNote, "", null);
            SetEditBusy(false);
            ShowModal(Modal.Edit);
            int mine = ++cooldownSerial;
            var ask = CooldownOverride ?? SidAccount.NametagCooldown;
            ask((until, err) => { if (mine == cooldownSerial && open == Modal.Edit && until.HasValue) LockName(until.Value); });
            // no field is focused on opening: the design's Edit Profile frame shows both fields at rest (Tab or a click starts typing)
        }

        void LockName(DateTime until)
        {
            locked = true;
            userInput.SetEnabled(false); userBox.AddToClassList("is-locked");
            userBox.RemoveFromClassList("is-error"); userBox.RemoveFromClassList("is-good");
            userInput.SetValueWithoutNotify(Read().name);
            SetNote(userNote, SidAccount.NametagWait(until), "is-error");
        }

        static void SetNote(Label note, string text, string tone)
        {
            note.text = text;
            note.EnableInClassList("is-error", tone == "is-error"); note.EnableInClassList("is-good", tone == "is-good");
        }

        void OnUserChanged(string value)
        {
            userBox.RemoveFromClassList("is-error"); userBox.RemoveFromClassList("is-good");
            nameCheck?.Pause(); int mine = ++checkSerial;
            if (locked) return;
            string clean = SidNametag.Clean(value);
            if (clean.Length == 0 || clean == Read().name) { SetNote(userNote, UserNote, null); return; }
            string problem = SidNametag.Problem(clean);
            if (problem != null) { SetNote(userNote, problem, "is-error"); userBox.AddToClassList("is-error"); return; }
            SetNote(userNote, "Checking…", null);
            nameCheck = root.schedule.Execute(() =>
            {
                var check = CheckOverride ?? SidAccount.CheckNametag;
                check(clean, (a, message) =>
                {
                    if (mine != checkSerial || open != Modal.Edit) return;
                    switch (a)
                    {
                        case SidAccount.Availability.Free: SetNote(userNote, "“" + clean + "” is available.", "is-good"); userBox.AddToClassList("is-good"); break;
                        case SidAccount.Availability.Mine: SetNote(userNote, UserNote, null); break;
                        default: SetNote(userNote, message, "is-error"); userBox.AddToClassList("is-error"); break;
                    }
                });
            });
            nameCheck.StartingIn(500);
        }

        void SetEditBusy(bool busy)
        {
            editBusy = busy;
            applyBtn.SetEnabled(!busy); editClose.SetEnabled(!busy); editX.SetEnabled(!busy);
            if (!locked) userInput.SetEnabled(!busy);
            bioInput.SetEnabled(!busy);
            root.Q<Label>("edit-apply-text").text = busy ? "Saving…" : "Apply Changes";
        }

        /// <summary>Apply Changes: a new username first (the account system checks it, the two-week rule and that nobody holds it), then the bio.
        /// Nothing changed just closes.  Whatever goes wrong is said under the field it belongs to and the modal stays open.</summary>
        public void ApplyEdit()
        {
            if (!bound || open != Modal.Edit || editBusy || Time.unscaledTime - lastSubmit < 0.25f) return;
            lastSubmit = Time.unscaledTime;
            var d = Read();
            string name = SidNametag.Clean(userInput.value), bio = SidNametag.Clean(bioInput.value);
            if (bio.Length > SidAccount.MottoMax) bio = bio.Substring(0, SidAccount.MottoMax).TrimEnd();
            string was = SidNametag.Clean(d.bio ?? "");
            if (was.Length > SidAccount.MottoMax) was = was.Substring(0, SidAccount.MottoMax).TrimEnd();       // the field holds no more than the account allows
            bool nameChanged = !locked && name != d.name, bioChanged = bio != was;
            if (nameChanged)
            {
                string problem = SidNametag.Problem(name);
                if (problem != null) { SetNote(userNote, problem, "is-error"); userBox.AddToClassList("is-error"); userInput.Focus(); return; }
            }
            if (!nameChanged && !bioChanged) { SidAudio.Click(); HideModal(); return; }
            SidAudio.Click();
            SetEditBusy(true);
            Action saveBio = () =>
            {
                if (!this || open != Modal.Edit) return;
                if (!bioChanged) { Saved(); return; }
                var save = MottoOverride ?? SidAccount.SaveMotto;
                save(bio, e =>
                {
                    if (!this || open != Modal.Edit) return;
                    if (e != null) { SetEditBusy(false); SetNote(bioNote, e, "is-error"); bioBox.AddToClassList("is-error"); return; }
                    Saved();
                });
            };
            if (!nameChanged) { saveBio(); return; }
            var claim = ClaimOverride ?? SidAccount.ClaimNametag;
            claim(name, e =>
            {
                if (!this || open != Modal.Edit) return;
                if (e != null) { SetEditBusy(false); SetNote(userNote, e, "is-error"); userBox.AddToClassList("is-error"); return; }
                saveBio();
            });
        }
        void Saved() { HideModal(); Refresh(); Toast("Profile updated."); }

        // ------------------------------------------------------------ More Options
        public void OpenMore() { if (bound) ShowModal(Modal.More); }

        void SendReset()
        {
            if (resetBusy) return;
            resetBusy = true; resetBtn.SetEnabled(false);
            string mail = SidAccount.Email;
            var send = ResetOverride ?? ((m, done) => SidAccount.SendPasswordReset(m, done));
            send(mail, e =>
            {
                if (!this) return;
                resetBusy = false; resetBtn.SetEnabled(true);
                HideModal();
                if (e != null) Toast(e, true); else Toast("A password reset link is on its way to " + mail + ".");
            });
        }

        // ------------------------------------------------------------ the small dialogs
        Button Make(string text, string classes, Action click)
        {
            var b = new Button { focusable = true };
            b.AddToClassList("pp-btn");
            foreach (var c in classes.Split(' ')) b.AddToClassList(c);
            var face = new VisualElement { pickingMode = PickingMode.Ignore }; face.AddToClassList("pp-cbtn__face");
            var strip = new VisualElement { pickingMode = PickingMode.Ignore }; strip.AddToClassList("pp-cbtn__strip"); face.Add(strip);
            b.Add(face);
            var label = new Label(text) { pickingMode = PickingMode.Ignore }; label.AddToClassList("pp-cbtn__text");
            b.Add(label);
            b.clicked += () => { SidAudio.Click(); click(); };
            return b;
        }

        /// <summary>A fresh dialog card: the title, the cross, then what <paramref name="fill"/> adds.</summary>
        void OpenDialogCard(string title, Action<VisualElement> fill)
        {
            dialog.Clear(); dialogControls.Clear(); dialogBusy = false;
            var x = Make("", "pp-cbtn pp-cbtn--x", HideModal);
            x.Q(className: "pp-cbtn__text").RemoveFromHierarchy();
            var cross = new VisualElement { pickingMode = PickingMode.Ignore }; cross.AddToClassList("pp-cbtn__cross"); x.Add(cross);
            x.name = "dialog-x";
            dialog.Add(x);
            var t = new Label(title) { name = "dialog-title", pickingMode = PickingMode.Ignore }; t.AddToClassList("pp-dlg__title");
            dialog.Add(t);
            fill(dialog);
            ShowModal(Modal.Dialog);
        }

        static Label Para(string text, string cls, string name = null)
        {
            var l = new Label(text) { pickingMode = PickingMode.Ignore };
            if (name != null) l.name = name;
            l.AddToClassList(cls);
            return l;
        }

        /// <summary>A labelled field of a dialog (password or text).</summary>
        TextField DialogField(VisualElement card, string caption, string name, bool secret)
        {
            card.Add(Para(caption, "pp-dlg__label"));
            var box = new VisualElement(); box.AddToClassList("pp-input"); box.AddToClassList("pp-input--flow");
            var field = new TextField { name = name }; field.AddToClassList("pp-input__field");
            field.isPasswordField = secret; field.maskChar = '•'; field.maxLength = 128;
            SetupField(field, box, 128);
            field.RegisterValueChangedCallback(_ => box.RemoveFromClassList("is-error"));
            box.Add(field); card.Add(box);
            dialogControls.Add(field);
            return field;
        }

        VisualElement DialogFooter(VisualElement card, Button right)
        {
            var row = new VisualElement(); row.AddToClassList("pp-dlg__footer");
            var cancel = Make("Cancel", "pp-mbtn pp-mbtn--flow", HideModal); cancel.name = "dialog-cancel";
            right.AddToClassList("pp-mbtn"); right.AddToClassList("pp-mbtn--flow");
            row.Add(cancel); row.Add(right); card.Add(row);
            dialogControls.Add(cancel); dialogControls.Add(right);
            return row;
        }

        void SetDialogBusy(bool busy)
        {
            dialogBusy = busy;
            foreach (var c in dialogControls) c.SetEnabled(!busy);
            dialog.Q<Button>("dialog-x")?.SetEnabled(!busy);
        }

        public void OpenSignOut()
        {
            if (!bound) return;
            bool inGame = SidGame.I && SidGame.I.Started;
            OpenDialogCard("Sign Out?", card =>
            {
                card.Add(Para(inGame ? "Your game is saved first, then you go back to the title screen." : "You'll need your email and password to sign in again.", "pp-dlg__body", "dialog-body"));
                var go = Make("Sign Out", "pp-mbtn--primary", () =>
                {
                    if (SignOutOverride != null) { SignOutOverride(); HideModal(); return; }
                    SidAccountUI.SignOutNow();
                });
                go.name = "dialog-confirm";
                DialogFooter(card, go);
            });
        }

        public void OpenPassword()
        {
            if (!bound) return;
            OpenDialogCard("Change Password", card =>
            {
                card.Add(Para("Other computers signed in to this account will need to sign in again.", "pp-dlg__body", "dialog-body"));
                var now = DialogField(card, "Current password", "password-current", true);
                var next = DialogField(card, "New password", "password-new", true);
                var again = DialogField(card, "Confirm new password", "password-again", true);
                var note = Para("", "pp-dlg__note", "dialog-note"); card.Add(note);
                Button go = null;
                Action submit = () =>
                {
                    if (dialogBusy || Time.unscaledTime - lastSubmit < 0.25f) return;
                    lastSubmit = Time.unscaledTime;
                    SetDialogBusy(true); SetNote(note, "Saving…", null);
                    var change = PasswordOverride ?? SidAccount.ChangePassword;
                    change(now.value, next.value, again.value, e =>
                    {
                        if (!this || open != Modal.Dialog) return;
                        SetDialogBusy(false);
                        if (e != null) { SetNote(note, e, "is-error"); return; }
                        HideModal(); Toast("Password changed.");
                    });
                };
                go = Make("Change Password", "pp-mbtn--primary", submit); go.name = "dialog-confirm";
                foreach (var f in new[] { now, next, again }) f.RegisterCallback<KeyDownEvent>(e => { if (e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter) { submit(); e.StopPropagation(); } }, TrickleDown.TrickleDown);
                DialogFooter(card, go);
                root.schedule.Execute(() => { if (open == Modal.Dialog) now.Focus(); }).StartingIn(40);
            });
        }

        public void OpenDelete()
        {
            if (!bound) return;
            string tag = SidAccount.Nametag;
            OpenDialogCard("Delete Account?", card =>
            {
                card.Add(Para("This deletes your Sidney Harbour account and frees the username \"" + tag + "\" for someone else. It can't be undone. The town saved on this computer is not deleted.", "pp-dlg__body", "dialog-body"));
                var pass = DialogField(card, "Password", "password-delete", true);
                var note = Para("", "pp-dlg__note", "dialog-note"); card.Add(note);
                Action submit = () =>
                {
                    if (dialogBusy || Time.unscaledTime - lastSubmit < 0.25f) return;
                    lastSubmit = Time.unscaledTime;
                    SetDialogBusy(true); SetNote(note, "Deleting…", null);
                    var delete = DeleteOverride ?? ((p, done) => SidAccount.DeleteAccount(p, done));
                    delete(pass.value, e =>
                    {
                        if (!this || open != Modal.Dialog) return;
                        if (e != null) { SetDialogBusy(false); SetNote(note, e, "is-error"); return; }
                        SidWindows.CloseAll();
                        SidAccountUI.LeaveGame();
                    });
                };
                var go = Make("Delete Account", "pp-mbtn--danger", submit); go.name = "dialog-confirm";
                pass.RegisterCallback<KeyDownEvent>(e => { if (e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter) { submit(); e.StopPropagation(); } }, TrickleDown.TrickleDown);
                DialogFooter(card, go);
                root.schedule.Execute(() => { if (open == Modal.Dialog) pass.Focus(); }).StartingIn(40);
            });
        }

        // ------------------------------------------------------------ for the audits and tests
        internal void PreviewMotionForAudit(float wipe, float card)
        {
            if (!bound) return;
            motion = Motion.Idle;
            SetScreenMotion(wipe, card);
            design.style.overflow = Overflow.Hidden;
        }

        internal void ReplayEntranceForAudit()
        {
            if (!bound) return;
            closeRequested = false;
            motion = Motion.Entering;
            motionStart = Time.unscaledTime;
            SetScreenMotion(0f, 0f);
            design.style.overflow = Overflow.Hidden;
        }

        public bool Ready => bound;
        public Modal OpenModal => open;
        public VisualElement Root => root;
        public VisualElement Design => design;
        public VisualElement Element(string name) => root?.Q(name);
        public string TextOf(string name) => (Element(name) as TextElement)?.text;
        public string UserValue { get => userInput.value; set => userInput.value = value; }
        public string BioValue { get => bioInput.value; set => bioInput.value = value; }
        public int UserMaxLength => userInput.maxLength;
        public int BioMaxLength => bioInput.maxLength;
        public bool Busy => editBusy || dialogBusy;
        public bool NameLocked => locked;
        public string Diagnose()
        {
            if (!doc) return "no UIDocument";
            var top = doc.rootVisualElement;
            string kids = top == null ? "(no root)" : string.Join(",", top.Children().Select(c => c.name + "/" + c.GetType().Name));
            return "asset=" + (doc.visualTreeAsset ? doc.visualTreeAsset.name : "null") + " panelSettings=" + (doc.panelSettings ? "yes" : "null") + " theme=" + (doc.panelSettings && doc.panelSettings.themeStyleSheet ? "yes" : "null")
                + " enabled=" + isActiveAndEnabled + " rootChildren=[" + kids + "]";
        }

        /// <summary>Press a button the way the keyboard does (Enter on the focused button): false if it is disabled or hidden.</summary>
        public static bool Press(VisualElement e)
        {
            var b = e as Button;
            if (b == null || !b.enabledInHierarchy || b.resolvedStyle.display == DisplayStyle.None) return false;
            using (var ev = NavigationSubmitEvent.GetPooled()) { ev.target = b; b.SendEvent(ev); }
            return true;
        }
    }
}
