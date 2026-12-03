using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using UnityEngine.UI;

namespace SidneyHarbor.Game
{
    /// <summary>The screens of player accounts: the title's sign-in card (create account, forgot password,
    /// choose a nametag; signing in itself is the UI Toolkit login screen, SidLoginScreen), the profile chip, and the profile itself (a window from the title and the pause menu, and the
    /// phone's Profile tab) with its dialogs (motto, nametag, password, sign out, delete).</summary>
    public static class SidAccountUI
    {
        public enum Tab { SignIn, Register, Forgot }
        /// <summary>Which form the signed-out card shows.</summary>
        public static Tab GateTab = Tab.SignIn;
        static string carriedEmail = "";
        static readonly List<RectTransform> panels = new List<RectTransform>();
        static GameObject profileRoot;
        static Text panelStatus;
        static bool hooked, askedLegacy;
        static readonly Color CardColor = new Color(0.99f, 0.965f, 0.92f, 0.97f), HintInk = new Color(0.6f, 0.55f, 0.5f);
        const float CardWidth = 820, CardInner = CardWidth - 88, DialogInner = 780 - 96, LeftWidth = 380;
        static string NametagRules => SidNametag.Min + "–" + SidNametag.Max + " characters: " + SidNametag.Allowed + ". Nobody else can have the same one.";

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { GateTab = Tab.SignIn; carriedEmail = ""; panels.Clear(); profileRoot = null; panelStatus = null; hooked = askedLegacy = false; }

        // ------------------------------------------------------------ title: the login screen's way into the other forms
        /// <summary>The email the sign-in form starts with: the one carried over from another form, or the last account's.</summary>
        public static string GateEmail => carriedEmail.Length > 0 ? carriedEmail : SidAccount.Email;
        /// <summary>Login screen > Sign Up: the Create account form (the uGUI card).</summary>
        public static void ShowRegister() { GateTab = Tab.Register; SidMenu.RefreshMain(true); }
        /// <summary>Registration screen > Back / Sign In: the login screen again, with the typed email (if any) carried over.</summary>
        public static void ShowSignIn(string email) { if (!string.IsNullOrWhiteSpace(email)) carriedEmail = email.Trim(); GateTab = Tab.SignIn; SidMenu.RefreshMain(true); }
        /// <summary>Login screen > Forgot your password?: the reset form, with the email already typed.</summary>
        public static void ShowForgot(string email) { carriedEmail = email ?? ""; GateTab = Tab.Forgot; SidMenu.RefreshMain(true); }

        // ------------------------------------------------------------ title: the sign-in card
        /// <summary>Built by SidMenu in the middle of the title, over a shade, until the account can play (or it is closed).</summary>
        public static void Gate(RectTransform menu)
        {
            var col = Card(menu, out var form);
            if (SidAccount.AgeBlock != null) { RestrictedCard(col); Finish(col); return; }
            switch (SidAccount.Current)
            {
                case SidAccount.Status.Unconfigured:
                    Heading(col, "Accounts aren't set up", null);
                    Para(col, SidFirebase.ConfigProblem ?? "This build can't reach its account server.", 22, SidUI.Body, SidUI.Coral, CardInner);
                    Para(col, "Everyone needs an account to play Sidney Harbour, so this build can't start a game yet.", 20, SidUI.Body, SidUI.InkSoft, CardInner);
                    break;
                case SidAccount.Status.Restoring:
                    Heading(col, "Welcome back", "Signing you in" + (string.IsNullOrEmpty(SidAccount.Email) ? "..." : " as " + SidAccount.Email + "..."));
                    SidUI.Button(col, "Use a different account", () => SidAccount.SignOut(), SidUI.Style.Secondary, 22, 0, 58);
                    break;
                case SidAccount.Status.NeedsNametag: NametagCard(col, form); break;
                default:
                    if (GateTab == Tab.Register) RegisterCard(col, form);
                    else if (GateTab == Tab.Forgot) ForgotCard(col, form);
                    else SignInCard(col, form);
                    break;
            }
            Finish(col);
        }

        static void SignInCard(RectTransform col, SidAccountForm form)
        {
            Heading(col, "Welcome to Sidney", "Sign in to your Sidney Harbour account to play.");
            Tabs(col);
            var email = Field(col, "Email", "you@example.com", Kind.Email, 120, carriedEmail.Length > 0 ? carriedEmail : SidAccount.Email);
            var pass = Field(col, "Password", "Your password", Kind.Password, 128);
            bool remember = SidAccount.Remember;
            Toggle(col, "Keep me signed in on this computer", remember, v => remember = v);
            var status = Status(col);
            Button go = null;
            go = SidUI.Button(col, "Sign in", () =>
            {
                Working(go, status, "Signing in...");
                SidAccount.SignIn(email.text, pass.text, remember, Finished(go, status));
            }, SidUI.Style.Primary, 28, 0, 66);
            SidUI.Button(col, "Forgot your password?", () => { carriedEmail = email.text; GateTab = Tab.Forgot; SidMenu.RefreshMain(true); }, SidUI.Style.Ghost, 20, 0, 44);
            form.Setup(() => go.onClick.Invoke(), go, email, pass);
            ShowNotice(status);
            SidAccountForm.Focus(email.text.Length > 0 ? pass : email);
        }

        static void RegisterCard(RectTransform col, SidAccountForm form)
        {
            Heading(col, "Join Sidney Harbour", "Create your account. Your nametag is the name everyone in Sidney will see.");
            Tabs(col);
            var tag = Field(col, "Nametag", "e.g. John Smith", Kind.Text, SidNametag.Max);
            var hint = Hint(col, NametagRules);
            form.WatchNametag(tag, hint, NametagRules);
            var email = Field(col, "Email", "you@example.com", Kind.Email, 120, carriedEmail);
            var pass = Field(col, "Password", "At least 6 characters", Kind.Password, 128);
            var again = Field(col, "Confirm password", "Type it again", Kind.Password, 128);
            var birth = Field(col, "Date of birth (month / day / year)", "MM / DD / YYYY", Kind.Text, 14);
            Hint(col, "You must be " + SidAccount.MinAge + " or older to play. We only use this to check your age and don't keep your birth date.");
            bool remember = SidAccount.Remember;
            Toggle(col, "Keep me signed in on this computer", remember, v => remember = v);
            var status = Status(col);
            Button go = null;
            go = SidUI.Button(col, "Create my account", () =>
            {
                Working(go, status, "Creating your account...");
                SidAccount.Register(tag.text, email.text, pass.text, again.text, birth.text, remember, Finished(go, status));
            }, SidUI.Style.Primary, 28, 0, 66);
            form.Setup(() => go.onClick.Invoke(), go, tag, email, pass, again, birth);
            ShowNotice(status);
            SidAccountForm.Focus(tag);
        }

        /// <summary>Shown when someone under the minimum age tried to join: a clear message, and the way back to the home screen,
        /// where creating an account starts the screening again.</summary>
        static void RestrictedCard(RectTransform col)
        {
            Heading(col, "You can't join yet", null);
            Para(col, SidAccount.AgeMessage, 22, SidUI.Body, SidUI.Coral, CardInner);
            Para(col, "If you entered your date of birth by mistake, you can go back and try again.", 20, SidUI.Body, SidUI.InkSoft, CardInner);
            SidUI.Button(col, "Back to home", () => { SidAccount.AgeBlock = null; GateTab = Tab.SignIn; SidMenu.RefreshMain(true); }, SidUI.Style.Primary, 26, 0, 64).name = "Button Back to home";
        }

        static void ForgotCard(RectTransform col, SidAccountForm form)
        {
            Heading(col, "Forgot your password?", "Type the email you signed up with and we'll send you a link to choose a new password.");
            var email = Field(col, "Email", "you@example.com", Kind.Email, 120, carriedEmail.Length > 0 ? carriedEmail : SidAccount.Email);
            var status = Status(col);
            Button go = null;
            go = SidUI.Button(col, "Send the reset link", () =>
            {
                Working(go, status, "Sending...");
                SidAccount.SendPasswordReset(email.text, Finished(go, status, "If that email has an account, a reset link is on its way. Check your inbox (and the spam folder)."));
            }, SidUI.Style.Primary, 26, 0, 64);
            SidUI.Button(col, "Back to sign in", () => { carriedEmail = email.text; GateTab = Tab.SignIn; SidMenu.RefreshMain(true); }, SidUI.Style.Ghost, 20, 0, 44);
            form.Setup(() => go.onClick.Invoke(), go, email);
            SidAccountForm.Focus(email);
        }

        static void NametagCard(RectTransform col, SidAccountForm form)
        {
            Heading(col, "Choose your nametag", "Signed in as " + SidAccount.Email + ". Pick the name everyone in Sidney will see.");
            var tag = Field(col, "Nametag", "e.g. John Smith", Kind.Text, SidNametag.Max, SidAccount.PendingNametag ?? "");
            var hint = Hint(col, NametagRules);
            form.WatchNametag(tag, hint, NametagRules);
            InputField birth = null;
            if (SidAccount.AgeNeeded)
            {
                birth = Field(col, "Date of birth (month / day / year)", "MM / DD / YYYY", Kind.Text, 14);
                Hint(col, "You must be " + SidAccount.MinAge + " or older to play. We only use this to check your age and don't keep your birth date.");
            }
            var status = Status(col);
            Button go = null;
            go = SidUI.Button(col, "Claim this nametag", () =>
            {
                Working(go, status, "Saving your nametag...");
                if (birth != null) SidAccount.ClaimFirstNametag(tag.text, birth.text, Finished(go, status));
                else SidAccount.ClaimNametag(tag.text, Finished(go, status));
            }, SidUI.Style.Primary, 26, 0, 64);
            SidUI.Button(col, "Sign out", () => SidAccount.SignOut(), SidUI.Style.Ghost, 20, 0, 44);
            if (birth != null) form.Setup(() => go.onClick.Invoke(), go, tag, birth); else form.Setup(() => go.onClick.Invoke(), go, tag);
            ShowNotice(status);
            SidAccountForm.Focus(tag);
        }

        /// <summary>The title's chip in the top-right corner: who is signed in, and the way to the profile.</summary>
        public static void Chip(RectTransform menu)
        {
            var b = SidUI.Button(menu, "", OpenProfile, SidUI.Style.Secondary, 24, 440, 100);
            b.name = "Button Profile chip";
            ((RectTransform)b.transform).At(new Vector2(1, 1), new Vector2(-40, -34), new Vector2(440, 100));
            var face = b.targetGraphic.transform;
            Avatar(face, 76).At(new Vector2(0, 0.5f), new Vector2(14, 1), new Vector2(76, 76));
            var name = SidUI.Label(face, SidAccount.Nametag, 28, SidUI.Heavy, SidUI.Ink, TextAnchor.LowerLeft, "Chip nametag");
            name.rectTransform.Place(new Vector2(0, 0.5f), Vector2.one, new Vector2(104, -2), new Vector2(-24, -10));
            SidUI.OneLine(name, 440 - 104 - 24, 50 + 2 - 10 + 3);       // long nametags and large text shrink rather than leave the chip
            var sub = SidUI.Label(face, SidAccount.Offline ? "Offline · view my profile" : "View my profile", 19, SidUI.Bold, SidAccount.Offline ? SidUI.Coral : SidUI.Sea, TextAnchor.UpperLeft, "Chip hint");
            sub.rectTransform.Place(Vector2.zero, new Vector2(1, 0.5f), new Vector2(104, 8), new Vector2(-24, -2));
            SidUI.OneLine(sub, 440 - 104 - 24, 50 - 8 - 2 + 3);
        }

        /// <summary>A town from before accounts sits in the shared folder: ask (once per account) whether it is this player's.</summary>
        public static void AskLegacy()
        {
            if (askedLegacy || !SidAccount.LegacyPending) return;
            askedLegacy = true;
            var old = SidSave.PeekLegacySave();
            string what = old != null ? "a town saved before accounts (day " + old.day + ", " + old.coins + " coins)" : "a town saved before accounts";
            SidWindows.Confirm("Is this your town?", "This computer has " + what + ". Keep playing it as " + SidAccount.Nametag + "?\n\nIf it belongs to someone else, choose \"Not mine\" and they can claim it when they sign in.",
                "Yes, it's mine", () => SidAccount.ResolveLegacy(true), "Not mine", () => SidAccount.ResolveLegacy(false));
        }

        // ------------------------------------------------------------ the profile
        /// <summary>The profile as a window (title chip, pause menu): the UI Toolkit My Profile screen (SidProfileScreen), on the windows' stack so
        /// Esc, Back and closing everything work as for every other window.  (The phone's Profile tab still draws the panel below.)</summary>
        public static void OpenProfile()
        {
            if (!SidAccount.SignedIn || (profileRoot && SidWindows.IsTracked(profileRoot))) return;
            var screen = SidProfileScreen.Create(SidUI.RootRT, SidWindows.CloseTop);
            profileRoot = screen.gameObject;
            SidWindows.Push(profileRoot, null);
            SidAudio.Play("ui_open", 0.5f, true);
        }

        /// <summary>The profile drawn into <paramref name="parent"/> (the window's body, or the phone's Profile tab).
        /// It redraws itself whenever the account changes.</summary>
        public static void ProfilePanel(RectTransform parent)
        {
            if (!hooked) { hooked = true; SidAccount.Changed += Redraw; }
            var root = SidUI.New("Profile", parent); root.Fill();
            panels.RemoveAll(p => !p); panels.Add(root);
            Draw(root);
        }
        static void Redraw()
        {
            panels.RemoveAll(p => !p);
            foreach (var p in panels.ToArray()) { SidUI.Clear(p); Draw(p); }
        }

        static void Draw(RectTransform root)
        {
            if (!SidAccount.SignedIn)
            {
                var msg = SidUI.Label(root, SidAccount.Automated ? "Profiles are off in automated test runs." : "Sign in on the title screen to see your profile.", 24, SidUI.Body, SidUI.InkSoft, TextAnchor.MiddleCenter);
                msg.rectTransform.Fill();
                return;
            }
            var p = SidAccount.Profile; var st = SidAccount.Stats; bool live = SidGame.I && SidGame.I.Started;
            var cols = SidUI.HStack(root, 36, 0, TextAnchor.UpperLeft, true); cols.Fill();

            // ---- who you are
            var left = SidUI.VStack(cols, 10, 0, TextAnchor.UpperCenter); left.Size(LeftWidth, 0);
            var holder = SidUI.New("Avatar holder", left); holder.Size(0, 196);
            Avatar(holder, 188).At(new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(188, 188));
            Centred(left, string.IsNullOrEmpty(p.nametag) ? "No nametag yet" : p.nametag, 38, SidUI.Title, SidUI.Ink).name = "Profile nametag";
            bool motto = !string.IsNullOrEmpty(p.motto);
            Centred(left, motto ? "“" + p.motto + "”" : "No motto yet", 28, SidUI.Hand, motto ? SidUI.SageDark : HintInk).name = "Profile motto";
            var since = SidAccount.MemberSince;
            Centred(left, since.HasValue ? "In Sidney since " + since.Value.ToString("MMMM d, yyyy", CultureInfo.InvariantCulture) : "New in Sidney", 20, SidUI.Bold, SidUI.InkSoft);
            var chips = SidUI.HStack(left, 8, 0, TextAnchor.MiddleCenter); chips.Size(0, 38);
            Pill(chips, SidAccount.Offline ? "Offline" : "Online", SidAccount.Offline ? SidUI.Coral : SidUI.Sage);
            Pill(chips, SidAccount.EmailVerified ? "Email verified" : "Email not verified", SidAccount.EmailVerified ? SidUI.Sea : SidUI.Gold);
            SidUI.New("Gap", left).Size(0, 4);
            SidUI.Button(left, "Edit my motto", EditMotto, SidUI.Style.Secondary, 22, 0, 56);
            SidUI.Button(left, "Change nametag", ChangeNametag, SidUI.Style.Secondary, 22, 0, 56);

            // ---- life in Sidney
            var right = SidUI.VStack(cols, 12); right.Flex(1, 1); right.GetComponent<LayoutElement>().preferredWidth = 0;
            Section(right, "Life in Sidney");
            var grid = SidUI.Grid(right, new Vector2(158, 100), new Vector2(12, 12), 4); grid.Size(0, 212);
            Tile(grid, st.day > 0 ? st.day.ToString() : "–", "Days in Sidney");
            Tile(grid, st.coins.ToString(), "Coins");
            Tile(grid, st.friends.ToString(), "Friends made");
            Tile(grid, st.bestHearts > 0 ? st.bestHearts + " ♥" : "–", "Best friendship");
            Tile(grid, st.quilts.ToString(), "Quilts sewn");
            Tile(grid, st.fish.ToString(), "Fish caught");
            Tile(grid, PlayTime(st.playMinutes), "Time played");
            Tile(grid, string.IsNullOrEmpty(st.home) ? "–" : st.home, "Home", true);
            SidUI.Label(right, live ? "From the town you're playing now." : st.day > 0 ? "From your last game, saved to your account." : "Start a new life in Sidney to fill these in.", 18, SidUI.Body, HintInk).rectTransform.Size(0, 26);

            // ---- account
            Section(right, "Account");
            // the address gets a full-width line of its own (long ones wrap, never clip or run under the buttons); the buttons sit beside its label
            var mail = SidUI.HStack(right, 10); mail.Size(0, 48);
            SidUI.Label(mail, "Email", 20, SidUI.Heavy, SidUI.InkSoft).rectTransform.Size(0, 46).Flex(1);
            if (!SidAccount.EmailVerified)
            {
                SidUI.Button(mail, "Verify", () => SidAccount.SendVerification(e => Say(e ?? "Verification email sent to " + SidAccount.Email + ". Open its link, then press Check.", e == null)), SidUI.Style.Secondary, 20, 120, 46);
                SidUI.Button(mail, "Check", () => SidAccount.CheckVerified(e => Say(e ?? "Email verified. Thank you!", e == null)), SidUI.Style.Secondary, 20, 110, 46);
            }
            var address = SidUI.Label(right, SidAccount.Email, 21, SidUI.Bold, SidUI.Ink, TextAnchor.UpperLeft, "Profile email");
            address.horizontalOverflow = HorizontalWrapMode.Wrap; address.verticalOverflow = VerticalWrapMode.Overflow;
            address.rectTransform.Size(0, Mathf.Max(30, SidUI.TextHeight(address, 600) + 4));
            var row = SidUI.HStack(right, 10); row.Size(0, 56);
            ((RectTransform)SidUI.Button(row, "Change password", ChangePassword, SidUI.Style.Secondary, 21, 0, 56).transform).Flex(1);
            ((RectTransform)SidUI.Button(row, "Email me a reset link", () => SidAccount.SendPasswordReset(SidAccount.Email, e => Say(e ?? "A password reset link is on its way to " + SidAccount.Email + ".", e == null)), SidUI.Style.Secondary, 21, 0, 56).transform).Flex(1);
            var exit = SidUI.HStack(right, 10); exit.Size(0, 56);
            ((RectTransform)SidUI.Button(exit, "Sign out", SignOutAsk, SidUI.Style.Secondary, 21, 0, 56).transform).Flex(1);
            ((RectTransform)SidUI.Button(exit, "Delete account", DeleteAsk, SidUI.Style.Danger, 21, 0, 56).transform).Flex(1);
            panelStatus = SidUI.Label(right, "", 20, SidUI.Bold, SidUI.SageDark, TextAnchor.UpperLeft, "Profile status");
            panelStatus.rectTransform.Size(0, 44);
        }

        static void Say(string message, bool good) => SidAccountForm.Say(panelStatus, message, good ? SidUI.SageDark : SidUI.Coral);

        static void EditMotto()
        {
            var col = Dialog("Your motto", "A line about you for your profile (up to " + SidAccount.MottoMax + " characters).", 500, out var form);
            var field = Field(col, "Motto", "e.g. Happiest by the harbour at sunset", Kind.Text, SidAccount.MottoMax, SidAccount.Profile.motto);
            var status = Status(col);
            Button go = null;
            go = Footer(col, "Save motto", () => { Working(go, status, "Saving..."); SidAccount.SaveMotto(field.text, Closed(go, status, "Motto saved.")); });
            form.Setup(() => go.onClick.Invoke(), go, field);
            SidAccountForm.Focus(field);
        }

        static void ChangeNametag()
        {
            var col = Dialog("Change nametag", "Your old nametag, \"" + SidAccount.Nametag + "\", becomes free for others.", 560, out var form);
            var field = Field(col, "New nametag", "e.g. John Smith Jr.", Kind.Text, SidNametag.Max, SidAccount.Nametag);
            var hint = Hint(col, NametagRules);
            form.WatchNametag(field, hint, NametagRules);
            var status = Status(col);
            Button go = null;
            go = Footer(col, "Save nametag", () =>
            {
                string wanted = SidNametag.Clean(field.text);
                Working(go, status, "Saving...");
                SidAccount.ClaimNametag(wanted, Closed(go, status, "You're now known as " + wanted + "."));
            });
            form.Setup(() => go.onClick.Invoke(), go, field);
            SidAccountForm.Focus(field);
        }

        static void ChangePassword()
        {
            var col = Dialog("Change password", "Other computers signed in to this account will need to sign in again.", 640, out var form);
            var now = Field(col, "Current password", "Your password today", Kind.Password, 128);
            var next = Field(col, "New password", "At least 6 characters", Kind.Password, 128);
            var again = Field(col, "Confirm new password", "Type it again", Kind.Password, 128);
            var status = Status(col);
            Button go = null;
            go = Footer(col, "Change password", () => { Working(go, status, "Saving..."); SidAccount.ChangePassword(now.text, next.text, again.text, Closed(go, status, "Password changed.")); });
            form.Setup(() => go.onClick.Invoke(), go, now, next, again);
            SidAccountForm.Focus(now);
        }

        static void SignOutAsk()
        {
            bool inGame = SidGame.I && SidGame.I.Started;
            SidWindows.Confirm("Sign out?", inGame ? "Your game is saved first, then you go back to the title screen." : "You'll need your email and password to sign in again.", "Sign out", SignOutNow);
        }

        /// <summary>Sign out (the My Profile screen's Sign Out dialog confirms first): close the windows, save and go back to the title, then drop the session.</summary>
        internal static void SignOutNow()
        {
            SidWindows.CloseAll();
            LeaveGame();
            SidAccount.SignOut("You've signed out. See you soon!");
        }

        static void DeleteAsk()
        {
            var col = Dialog("Delete your account?", null, 620, out var form);
            Para(col, "This deletes your Sidney Harbour account and frees the nametag \"" + SidAccount.Nametag + "\" for someone else. It can't be undone. The town saved on this computer is not deleted.", 22, SidUI.Body, SidUI.Ink, DialogInner);
            var pass = Field(col, "Password", "Type your password to confirm", Kind.Password, 128);
            var status = Status(col);
            Button go = null;
            go = Footer(col, "Delete my account", () =>
            {
                Working(go, status, "Deleting...");
                SidAccount.DeleteAccount(pass.text, e =>
                {
                    if (e != null) { if (go) go.interactable = true; SidAccountForm.Say(status, e, SidUI.Coral); return; }
                    SidWindows.CloseAll();
                    LeaveGame();
                });
            }, SidUI.Style.Danger);
            form.Setup(() => go.onClick.Invoke(), go, pass);
            SidAccountForm.Focus(pass);
        }

        /// <summary>Signing out or deleting from inside a game: save and go back to the title first.</summary>
        internal static void LeaveGame()
        {
            if (!SidGame.I || !SidGame.I.Started) return;
            SidMenu.HidePause();
            SidGame.I.QuitToMenu();
        }

        // ------------------------------------------------------------ pieces
        static RectTransform Card(RectTransform parent, out SidAccountForm form)
        {
            var card = SidUI.Panel(parent, CardColor, SidUI.RoundLg, "Account card", true);
            ((RectTransform)card.transform).At(new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(CardWidth, 600));       // centred over the title, which keeps its Log In button and menu
            var edge = card.gameObject.AddComponent<Outline>(); edge.effectColor = SidUI.Hex("#E2CDAE"); edge.effectDistance = new Vector2(2, -2);
            form = card.gameObject.AddComponent<SidAccountForm>();
            var col = SidUI.VStack(card.transform, 12); col.Fill(44);
            var close = SidUI.CloseButton(card.transform, SidMenu.CloseGate, 52);        // the title's Log In button opens it again
            ((RectTransform)close.transform).At(new Vector2(1, 1), new Vector2(-22, -22), new Vector2(52, 52));
            return col;
        }
        /// <summary>Size the card to what was put in it (and keep it on screen).</summary>
        static void Finish(RectTransform col)
        {
            var card = (RectTransform)col.parent;
            LayoutRebuilder.ForceRebuildLayoutImmediate(col);
            float h = Mathf.Ceil(LayoutUtility.GetPreferredHeight(col)) + 88;
            var fit = card.gameObject.AddComponent<SidScreenFit>(); fit.designSize = new Vector2(CardWidth, h); fit.margin = 120; fit.Refresh();   // shrinks to fit shorter windows
        }

        static RectTransform Dialog(string title, string sub, float h, out SidAccountForm form)
        {
            var body = SidUI.Modal(title, out var root, 780, h, sub, SidWindows.CloseTop);
            SidWindows.Track(root);
            SidAudio.Play("ui_open", 0.4f, true);
            form = root.AddComponent<SidAccountForm>();
            var col = SidUI.VStack(body, 12); col.Fill();
            return col;
        }
        static Button Footer(RectTransform col, string go, Action onGo, SidUI.Style style = SidUI.Style.Primary)
        {
            SidUI.New("Gap", col).Size(0, 4);
            var row = SidUI.HStack(col, 16, 0, TextAnchor.MiddleRight); row.Size(0, 64);
            SidUI.New("Gap", row).Flex(1);
            SidUI.Button(row, "Cancel", SidWindows.CloseTop, SidUI.Style.Secondary, 22, 180, 60);
            return SidUI.Button(row, go, onGo, style, 24, 280, 60);
        }

        static void Heading(RectTransform col, string title, string sub)
        {
            Para(col, title, 42, SidUI.Title, SidUI.Ink, CardInner);
            if (!string.IsNullOrEmpty(sub)) Para(col, sub, 21, SidUI.Body, SidUI.InkSoft, CardInner);
        }
        static Text Para(RectTransform col, string text, int size, Font font, Color color, float width)
        {
            var t = SidUI.Label(col, text, size, font, color, TextAnchor.UpperLeft);
            t.rectTransform.Size(0, Mathf.Max(size + 10, SidUI.TextHeight(t, width) + 4));
            return t;
        }
        static Text Centred(RectTransform col, string text, int size, Font font, Color color)
        {
            var t = SidUI.Label(col, text, size, font, color, TextAnchor.UpperCenter);
            t.rectTransform.Size(0, Mathf.Max(size + 10, SidUI.TextHeight(t, LeftWidth) + 4));
            return t;
        }
        static void Section(RectTransform col, string title) => SidUI.Label(col, title, 21, SidUI.Heavy, SidUI.Sage).rectTransform.Size(0, 30);
        static Text Hint(RectTransform col, string text)
        {
            var t = SidUI.Label(col, text, 18, SidUI.Bold, SidUI.InkSoft, TextAnchor.UpperLeft, "Nametag hint");
            t.rectTransform.Size(0, 46);
            return t;
        }
        static Text Status(RectTransform col)
        {
            var t = SidUI.Label(col, "", 20, SidUI.Bold, SidUI.Sea, TextAnchor.UpperLeft, "Status");
            t.rectTransform.Size(0, 52);
            return t;
        }
        static void Tabs(RectTransform col)
        {
            var row = SidUI.HStack(col, 10); row.Size(0, 56);
            foreach (var (t, label) in new[] { (Tab.SignIn, "Sign in"), (Tab.Register, "Create account") })
            {
                var k = t;
                var b = SidUI.Button(row, label, () => { if (GateTab != k) { GateTab = k; SidMenu.RefreshMain(true); } }, SidUI.Style.Secondary, 22, 0, 54);
                b.name = "Tab " + label;
                ((RectTransform)b.transform).Flex(1);
                SidUI.SetChoice(b, GateTab == k);
            }
        }

        enum Kind { Text, Email, Password }
        static InputField Field(RectTransform col, string caption, string hint, Kind kind, int limit, string value = "")
        {
            var group = SidUI.VStack(col, 6); group.name = "Group " + caption;
            SidUI.Label(group, caption, 19, SidUI.Heavy, SidUI.InkSoft).rectTransform.Size(0, 24);
            var box = SidUI.Panel(group, Color.white, SidUI.Round, "Field " + caption); ((RectTransform)box.transform).Size(0, 56);
            var line = box.gameObject.AddComponent<Outline>(); line.effectColor = new Color(0.42f, 0.36f, 0.3f, 0.2f); line.effectDistance = new Vector2(1.5f, -1.5f);
            var input = box.gameObject.AddComponent<InputField>();
            var right = new Vector2(kind == Kind.Password ? -100 : -16, -2);
            var text = SidUI.Label(box.transform, "", 23, SidUI.Bold, SidUI.Ink); text.rectTransform.Place(Vector2.zero, Vector2.one, new Vector2(16, 2), right);
            var ph = SidUI.Label(box.transform, hint, 21, SidUI.Body, HintInk); ph.rectTransform.Place(Vector2.zero, Vector2.one, new Vector2(16, 2), right);
            text.supportRichText = false;
            text.horizontalOverflow = ph.horizontalOverflow = HorizontalWrapMode.Overflow;
            text.verticalOverflow = ph.verticalOverflow = VerticalWrapMode.Truncate;
            input.textComponent = text; input.placeholder = ph; input.characterLimit = limit;
            if (kind == Kind.Email) input.contentType = InputField.ContentType.EmailAddress;
            if (kind == Kind.Password)
            {
                input.contentType = InputField.ContentType.Password; input.asteriskChar = '•';
                Button show = null;
                show = SidUI.Button(box.transform, "Show", () =>
                {
                    bool hidden = input.contentType == InputField.ContentType.Password;
                    input.contentType = hidden ? InputField.ContentType.Standard : InputField.ContentType.Password;
                    input.ForceLabelUpdate();
                    SidUI.SetLabel(show, hidden ? "Hide" : "Show");
                }, SidUI.Style.Ghost, 19, 84, 44);
                show.name = "Button Show " + caption;
                ((RectTransform)show.transform).At(new Vector2(1, 0.5f), new Vector2(-8, 0), new Vector2(84, 44));
            }
            input.text = value ?? "";
            return input;
        }

        static void Toggle(RectTransform col, string label, bool value, Action<bool> set)
        {
            var row = SidUI.HStack(col, 14); row.Size(0, 46);
            var box = SidUI.Panel(row, value ? SidUI.Sage : new Color(0, 0, 0, 0.12f), SidUI.Pill, "Toggle " + label); ((RectTransform)box.transform).Size(70, 38);
            var knob = SidUI.Icon(box.transform, SidUI.Circle, Color.white, 30); var kr = (RectTransform)knob.transform;
            kr.anchorMin = kr.anchorMax = new Vector2(value ? 0.72f : 0.28f, 0.5f); kr.anchoredPosition = Vector2.zero;
            bool v = value;
            var btn = box.gameObject.AddComponent<Button>();
            btn.onClick.AddListener(() => { v = !v; set(v); box.color = v ? SidUI.Sage : new Color(0, 0, 0, 0.12f); kr.anchorMin = kr.anchorMax = new Vector2(v ? 0.72f : 0.28f, 0.5f); SidAudio.Click(); });
            SidUI.Label(row, label, 21, SidUI.Bold, SidUI.Ink).rectTransform.Size(0, 44).Flex(1);
        }

        static void Tile(RectTransform grid, string value, string caption, bool small = false)
        {
            var tile = SidUI.Panel(grid, SidUI.Cream, SidUI.Round, "Tile " + caption);
            var edge = tile.gameObject.AddComponent<Outline>(); edge.effectColor = new Color(0.42f, 0.36f, 0.3f, 0.12f); edge.effectDistance = new Vector2(1.5f, -1.5f);
            var v = SidUI.Label(tile.transform, value, small ? 20 : 34, SidUI.Heavy, SidUI.Ink, TextAnchor.MiddleCenter, "Value");
            v.rectTransform.Place(new Vector2(0, 0.36f), Vector2.one, new Vector2(8, 0), new Vector2(-8, -6));
            v.verticalOverflow = VerticalWrapMode.Truncate; v.resizeTextForBestFit = true; v.resizeTextMinSize = 13; v.resizeTextMaxSize = v.fontSize;
            var c = SidUI.Label(tile.transform, caption, 17, SidUI.Bold, SidUI.InkSoft, TextAnchor.MiddleCenter, "Caption");
            c.rectTransform.Place(Vector2.zero, new Vector2(1, 0.36f), new Vector2(6, 6), new Vector2(-6, 0));
        }

        static void Pill(RectTransform row, string text, Color c)
        {
            var p = SidUI.Panel(row, c, SidUI.Pill, "Pill " + text);
            var t = SidUI.Label(p.transform, text, 17, SidUI.Heavy, Color.white, TextAnchor.MiddleCenter); ((RectTransform)t.transform).Fill(4);
            ((RectTransform)p.transform).Size(Mathf.Max(90, 34 + text.Length * 9.5f), 34);
        }

        /// <summary>The player's portrait (the outfit they wear) in a disc, or their initial when there is no portrait.</summary>
        static RectTransform Avatar(Transform parent, float size)
        {
            string name = SidAccount.Nametag;
            var sprite = SidUI.Portrait(LookId());
            Image disc;
            if (sprite)
            {
                disc = SidUI.Icon(parent, SidUI.Circle, SidUI.Sky, size);
                disc.gameObject.AddComponent<Mask>().showMaskGraphic = true;
                var face = SidUI.Icon(disc.transform, sprite, Color.white, size); ((RectTransform)face.transform).Fill();
            }
            else disc = SidUI.Monogram(parent, name, size, SidUI.SoftTint(name));
            disc.name = "Avatar";
            var ring = SidUI.Icon(disc.transform, SidUI.Ring, Color.white, size); ((RectTransform)ring.transform).Fill();
            return (RectTransform)disc.transform;
        }
        static string LookId()
        {
            if (SidGame.I && SidGame.I.Started) return SidLooks.ModelId(SidSave.State.look);
            string look = SidAccount.Profile != null && SidAccount.Profile.stats != null ? SidAccount.Profile.stats.look : "";
            return string.IsNullOrEmpty(look) ? SidSave.Settings.modelId : look;
        }

        static string PlayTime(float minutes)
        {
            int m = Mathf.FloorToInt(minutes);
            if (m < 1) return "< 1 m";
            return m < 60 ? m + " m" : m / 60 + " h " + m % 60 + " m";
        }

        static void Working(Button go, Text status, string what)
        {
            if (go) go.interactable = false;
            SidAccountForm.Say(status, what, SidUI.Sea);
        }
        /// <summary>done for a form that stays open: show what went wrong (or the success message) under it.</summary>
        static Action<string> Finished(Button go, Text status, string success = null) => e =>
        {
            if (go) go.interactable = true;
            if (e != null) SidAccountForm.Say(status, e, SidUI.Coral);
            else if (success != null) SidAccountForm.Say(status, success, SidUI.SageDark);
        };
        /// <summary>done for a dialog: on success close it (it is still the top window) and report on the profile.</summary>
        static Action<string> Closed(Button go, Text status, string success) => e =>
        {
            if (e != null) { if (go) go.interactable = true; SidAccountForm.Say(status, e, SidUI.Coral); return; }
            if (go) SidWindows.CloseTop();
            Say(success, true);
        };
        static void ShowNotice(Text status)
        {
            if (string.IsNullOrEmpty(SidAccount.Notice)) return;
            SidAccountForm.Say(status, SidAccount.Notice, SidUI.Sea);
            SidAccount.Notice = null;
        }
    }
}
