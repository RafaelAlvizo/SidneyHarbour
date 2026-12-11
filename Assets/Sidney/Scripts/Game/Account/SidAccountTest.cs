using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;
using D = System.Collections.Generic.Dictionary<string, object>;

namespace SidneyHarbor.Game
{
    /// <summary>End-to-end check of player accounts against the real Firebase project (only with -sidneyAccountTest; give
    /// it its own -sidneySaveDir).  Makes two throwaway accounts (sidtest-...@example.com), walks the sign-in card, nametag
    /// uniqueness (in the game and on the server), the profile on the title, pause menu and phone, sessions (relaunch,
    /// offline, wrong and changed passwords), per-account saves and adopting a pre-account save, then deletes both
    /// accounts.  Whatever happens, accounts it made are deleted at the end.  Writes checks.txt and screenshots to
    /// -sidneyAccountOut (default Reports/Sidney/AccountAudit), then quits.  Run by Tools/test_account_on_d.ps1.</summary>
    public class SidAccountTest : MonoBehaviour
    {
        string outDir;
        readonly List<string> lines = new List<string>();
        int passed, failed;
        readonly Dictionary<string, string> made = new Dictionary<string, string>();     // email -> current password
        bool ok; string result; bool finished;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (!Environment.GetCommandLineArgs().Contains("-sidneyAccountTest")) return;
            var go = new GameObject("Account test"); DontDestroyOnLoad(go); go.AddComponent<SidAccountTest>();
        }

        IEnumerator Start()
        {
            outDir = SidSave.Arg("-sidneyAccountOut") ?? Path.Combine(SidSave.ReportsDir, "AccountAudit");
            Directory.CreateDirectory(outDir);
            SidAccount.SendVerifyOnRegister = false;      // no mail to the throwaway addresses
            float started = Time.realtimeSinceStartup;
            var scenario = Scenario();
            while (true)
            {
                object step;
                try { if (!scenario.MoveNext()) break; step = scenario.Current; }
                catch (Exception e) { Check(false, "exception: " + e); break; }
                if (Time.realtimeSinceStartup - started > 480) { Check(false, "the scenario ran past 8 minutes"); break; }
                yield return step;
            }
            SidFirebase.SimulateOffline = false;
            yield return Cleanup();
            lines.Insert(0, "Account test " + DateTime.Now.ToString("yyyy-MM-dd HH:mm") + " · project " + (SidFirebase.Cfg != null ? SidFirebase.Cfg.projectId : "(none)")
                + " · " + passed + " passed, " + failed + " failed");
            File.WriteAllLines(Path.Combine(outDir, "checks.txt"), lines);
            Debug.Log("account test: done, " + passed + " passed, " + failed + " failed");
            yield return new WaitForSecondsRealtime(0.5f);
            Application.Quit();
        }

        void Check(bool good, string what)
        {
            lines.Add((good ? "PASS " : "FAIL ") + what);
            if (good) passed++; else failed++;
            Debug.Log("account test: " + lines[lines.Count - 1]);
        }

        // ------------------------------------------------------------ helpers
        IEnumerator Until(Func<bool> cond, float seconds, string what)
        {
            float end = Time.realtimeSinceStartup + seconds;
            while (!cond() && Time.realtimeSinceStartup < end) yield return null;
            ok = cond();
            if (!ok) Check(false, "timed out waiting for " + what);
        }
        /// <summary>Run one account operation and wait for its answer (in <see cref="result"/>: null = success).</summary>
        IEnumerator Do(Action<Action<string>> op)
        {
            finished = false; result = null;
            op(e => { result = e; finished = true; });
            float end = Time.realtimeSinceStartup + 45;
            while (!finished && Time.realtimeSinceStartup < end) yield return null;
            if (!finished) result = "timed out";
        }
        IEnumerator Availability(string nametag, Action<SidAccount.Availability> got)
        {
            SidAccount.Availability? a = null;
            SidAccount.CheckNametag(nametag, (x, m) => a = x);
            float end = Time.realtimeSinceStartup + 20;
            while (!a.HasValue && Time.realtimeSinceStartup < end) yield return null;
            got(a ?? SidAccount.Availability.Error);
        }
        IEnumerator Shot(string name)
        {
            yield return new WaitForSecondsRealtime(0.6f);
            yield return new WaitForEndOfFrame();
            ScreenCapture.CaptureScreenshot(Path.Combine(outDir, name + ".png"));
            yield return null; yield return null;
        }

        static bool Visible(GameObject g)
        {
            if (!g || !g.activeInHierarchy) return false;
            foreach (var cg in g.GetComponentsInParent<CanvasGroup>()) if (cg.alpha < 0.01f) return false;
            return true;
        }
        static Button FindButton(string name) => SidUI.RootRT.GetComponentsInChildren<Button>().FirstOrDefault(b => Visible(b.gameObject)
            && (b.name == name || b.name == "Button " + name || b.GetComponentsInChildren<Text>().Any(t => t.text == name)));
        // the title's buttons are UI Toolkit (SidTitleScreen): old uGUI names map to its element names; "Play" is Multiplayer
        static string TitleName(string name) => name == "Play" || name == "Multiplayer" ? "multiplayer" : name == "Single Player" ? "single-player" : name == "Settings" ? "settings"
            : name == "Quit" || name == "Exit" ? "exit" : name == "My profile" || name == "Button Profile chip" ? "login-button" : null;
        static bool TitleBtn(string name) { var t = SidTitleScreen.Current; var n = TitleName(name); return t != null && n != null && t.Visible(n) && t.Enabled(n); }
        bool ClickTitle(string name)
        {
            if (!TitleBtn(name)) { Check(false, "title button \"" + name + "\" is on screen and enabled"); return false; }
            return SidTitleScreen.Current.Press(TitleName(name));
        }
        static InputField FindField(string caption) => SidUI.RootRT.GetComponentsInChildren<InputField>().FirstOrDefault(f => Visible(f.gameObject) && f.name == "Field " + caption);
        static string Named(string name) => SidUI.RootRT.GetComponentsInChildren<Text>().FirstOrDefault(t => Visible(t.gameObject) && t.name == name)?.text ?? "";
        static bool TextVisible(string part) => SidUI.RootRT.GetComponentsInChildren<Text>().Any(t => Visible(t.gameObject) && t.text.Contains(part));
        bool Click(string name)
        {
            var b = FindButton(name);
            if (!b) { Check(false, "button \"" + name + "\" is on screen"); return false; }
            b.onClick.Invoke();
            return true;
        }
        void Type(string caption, string text)
        {
            var f = FindField(caption);
            if (!f) { Check(false, "field \"" + caption + "\" is on screen"); return; }
            f.text = text;
        }

        IEnumerator RawSignIn(string email, string password, Action<string, string> got)
        {
            SidFirebase.Reply r = null;
            yield return SidFirebase.Auth("signInWithPassword", new D { { "email", email }, { "password", password }, { "returnSecureToken", true } }, x => r = x);
            got(r.Ok ? r.Json.S("idToken") : null, r.Ok ? r.Json.S("localId") : null);
        }
        static D Claim(string uid, string key, string name) => new D { { "uid", uid }, { "name", name }, { "at", SidFirebase.ServerTime } };
        static string StoredToken()
        {
            try { return (SidneyJson.Parse(File.ReadAllText(SidAccount.StoredFile)) as D).S("refreshToken"); }
            catch { return ""; }
        }

        // ------------------------------------------------------------ the walk-through
        IEnumerator Scenario()
        {
            string id = Guid.NewGuid().ToString("N").Substring(0, 6);
            string tagA = "Sid Test " + id, tagB = tagA + " Jr.", tagB2 = tagA + " II";
            string emailA = "sidtest-" + id + "-a@example.com", emailB = "sidtest-" + id + "-b@example.com";
            string pwA = "Tide-" + Guid.NewGuid().ToString("N").Substring(0, 10), pwB = "Gull-" + Guid.NewGuid().ToString("N").Substring(0, 10), pwB2 = "Kelp-" + Guid.NewGuid().ToString("N").Substring(0, 10);
            lines.Add("run " + id + ": " + emailA + " as \"" + tagA + "\", " + emailB + " as \"" + tagB + "\"");

            // ---- the nametag rules (no server)
            Check(SidNametag.Clean("  John   Smith  ") == "John Smith", "nametag: extra spaces are tidied away");
            Check(SidNametag.Problem("John Smith") == null && SidNametag.Problem("John Smith Jr.") == null, "nametag: \"John Smith\" and \"John Smith Jr.\" are both valid");
            Check(SidNametag.Key("John Smith") != SidNametag.Key("John Smith Jr."), "nametag: \"John Smith Jr.\" is a different nametag from \"John Smith\"");
            Check(SidNametag.Key("JOHN smith") == SidNametag.Key("john SMITH"), "nametag: case doesn't make a new nametag");
            Check(SidNametag.Key("John Smith Jr.") == "john smith jr,", "nametag: database key \"" + SidNametag.Key("John Smith Jr.") + "\"");
            foreach (var bad in new[] { "Jo", "John@Smith", "-John", "John-", "12345", "admin", new string('a', 21), "José" })
                Check(SidNametag.Problem(bad) != null, "nametag: \"" + bad + "\" is refused (" + SidNametag.Problem(bad) + ")");

            // ---- the gate
            yield return Until(() => SidGame.I && SidAccount.Current != SidAccount.Status.Restoring && Visible(GameObject.Find("Main menu")), 40, "the title screen");
            Check(SidFirebase.Configured, "the build carries the Firebase config (" + (SidFirebase.Cfg != null ? SidFirebase.Cfg.projectId : SidFirebase.ConfigProblem) + ")");
            Check(SidAccount.Current == SidAccount.Status.SignedOut, "a new computer starts signed out (" + SidAccount.Current + ")");
            Check(!SidAccount.CanPlay && !TitleBtn("Play") && !FindButton("New life in Sidney") && !FindButton("Continue"), "there is no way to play before signing in");
            var login = SidLoginScreen.Current;
            Check(login != null && login.Ready && login.Visible("email-field") && login.Visible("password-field") && login.Visible("login-button") && login.Visible("signup-button"), "the login screen is shown (email, password, Log In, Sign Up)");
            SidGame.I.NewGame("Sneaky", new SidLook());
            yield return new WaitForSecondsRealtime(0.5f);
            Check(!SidGame.I.Started, "starting a game without an account is refused");
            yield return Shot("01-sign-in");
            login.Email = emailA; login.Password = "not-the-password";
            login.Press("login-button");
            yield return Until(() => !login.Busy && login.Message.Length > 0, 30, "the sign-in answer");
            Check(login.Message.Contains("don't match") && login.Element("password-field").ClassListContains("is-error"), "an unknown account can't sign in: \"" + login.Message + "\"");

            // ---- account A through the registration screen
            login.Press("signup-button");
            yield return Until(() => SidRegisterScreen.Current != null && SidRegisterScreen.Current.Ready, 10, "the registration screen");
            var reg = SidRegisterScreen.Current;
            reg.Username = tagA; reg.Email = emailA; reg.Password = pwA;
            yield return Until(() => reg.NoteOf("username").Contains("is available"), 20, "the username hint");
            Check(reg.NoteOf("username").Contains("is available") && reg.Element("username-field").ClassListContains("is-success"), "live username hint: \"" + reg.NoteOf("username") + "\"");
            yield return Shot("02-create-account");
            made[emailA] = pwA;
            reg.Press("adult-row");                                   // "I Am at least 18 years old of age."
            reg.Press("create-button");
            yield return null;
            yield return Until(() => SidAccount.Current == SidAccount.Status.Ready && !SidAccount.Busy, 45, "account A");
            string uidA = SidAccount.Uid;
            Check(SidAccount.Nametag == tagA, "account A holds its nametag (\"" + SidAccount.Nametag + "\")");
            Check(SidSave.Settings.playerName == tagA, "the in-game name is the nametag");
            Check(SidSave.AccountId == uidA && !string.IsNullOrEmpty(uidA), "saves go to the account's own folder (accounts/" + uidA + ")");
            yield return Until(() => TitleBtn("Play"), 5, "the Play button");
            Check(TitleBtn("My profile") && TextVisible(tagA), "the title shows the profile chip with the nametag, and My profile");
            yield return Shot("03-title-signed-in");
            ClickTitle("My profile");
            yield return new WaitForSecondsRealtime(0.5f);
            yield return Until(() => SidProfileScreen.Current != null && SidProfileScreen.Current.Ready, 10, "the My Profile screen");
            var profileScreen = SidProfileScreen.Current;
            Check(SidGame.I.Mode == SidGame.GameMode.Window && profileScreen != null && profileScreen.Ready && profileScreen.TextOf("pp-name") == tagA, "the profile opens from the title");
            // the bio is the profile's motto: Edit Profile > Apply Changes saves it through the account
            Check(SidProfileScreen.Press(profileScreen.Element("edit-button")), "Edit Profile can be pressed");
            yield return new WaitForSecondsRealtime(0.3f);
            profileScreen.BioValue = "  Happiest   by the harbour ";
            SidProfileScreen.Press(profileScreen.Element("edit-apply"));
            yield return Until(() => SidAccount.Profile.motto == "Happiest by the harbour" && !SidAccount.Busy, 25, "the motto");
            yield return new WaitForSecondsRealtime(0.3f);
            Check(profileScreen.TextOf("pp-bio") == "Happiest by the harbour" && profileScreen.TextOf("pp-toast-text") == "Profile updated.", "the bio is saved and shown");
            yield return Shot("04-profile-title");
            SidWindows.CloseAll();
            yield return null;
            Check(SidGame.I.Mode == SidGame.GameMode.Menu && TitleBtn("Play"), "closing the profile returns to the title");

            // ---- uniqueness
            var a = SidAccount.Availability.Error;
            yield return Availability(tagA.ToLowerInvariant(), x => a = x);
            Check(a == SidAccount.Availability.Mine, "the same nametag in other letters reads as A's own (" + a + ")");
            SidAccount.SignOut();
            yield return null;
            Check(SidAccount.Current == SidAccount.Status.SignedOut && !SidAccount.CanPlay && SidLoginScreen.Current != null, "signing out brings the login screen back");
            yield return Availability(tagA.ToUpperInvariant(), x => a = x);
            Check(a == SidAccount.Availability.Taken, "\"" + tagA.ToUpperInvariant() + "\" is taken: nametags ignore case (" + a + ")");
            yield return Do(d => SidAccount.Register(tagA.ToUpperInvariant(), emailB, pwB, pwB, true, "", true, d));
            Check(result != null && result.Contains("already taken") && !SidAccount.SignedIn, "registering with a taken nametag is refused before any account is made: \"" + result + "\"");
            yield return Do(d => SidAccount.Register("Sid Other " + id, emailA, pwB, pwB, true, "", true, d));
            Check(result != null && result.Contains("already an account") && !SidAccount.SignedIn, "an email can only have one account: \"" + result + "\"");
            yield return Availability("Sid Other " + id, x => a = x);
            Check(a == SidAccount.Availability.Free, "...and that failed sign-up claimed no nametag (" + a + ")");
            made[emailB] = pwB;
            yield return Do(d => SidAccount.Register(tagB, emailB, pwB, pwB, true, "", true, d));
            string uidB = SidAccount.Uid;
            Check(result == null && SidAccount.Current == SidAccount.Status.Ready && SidAccount.Nametag == tagB, "\"" + tagB + "\" is accepted beside \"" + tagA + "\" (" + (result ?? "ok") + ")");
            yield return Do(d => SidAccount.ClaimNametag(tagA, d));
            Check(result != null && result.Contains("already taken") && SidAccount.Nametag == tagB, "changing to a nametag someone holds is refused: \"" + result + "\"");

            // ---- the server enforces it too (requests that skip the game's own checks)
            string tokenB = null, unused = null;
            yield return RawSignIn(emailB, pwB, (t, u) => { tokenB = t; unused = u; });
            SidFirebase.Reply raw = null;
            string keyA = SidNametag.Key(tagA), keyB = SidNametag.Key(tagB);
            yield return SidFirebase.Db("PATCH", "", tokenB, new D { { "nametags/" + keyA, Claim(uidB, keyA, tagA) }, { "nametags/" + keyB, null },
                { "users/" + uidB + "/nametagKey", keyA }, { "users/" + uidB + "/nametag", tagA } }, x => raw = x);
            Check(raw.error == "PERMISSION_DENIED", "server: a nametag can't get a second owner (" + (raw.error ?? "ACCEPTED") + ")");
            string fake = "zz" + id;
            yield return SidFirebase.Db("PATCH", "", tokenB, new D { { "nametags/" + fake, Claim(uidB, fake, tagA) }, { "nametags/" + keyB, null },
                { "users/" + uidB + "/nametagKey", fake }, { "users/" + uidB + "/nametag", tagA } }, x => raw = x);
            Check(raw.error == "PERMISSION_DENIED", "server: a name can't hide under another key (" + (raw.error ?? "ACCEPTED") + ")");
            string spare = tagA + " IV", spareKey = SidNametag.Key(spare);
            yield return SidFirebase.Db("PATCH", "", tokenB, new D { { "nametags/" + spareKey, Claim(uidB, spareKey, spare) },
                { "users/" + uidB + "/nametagKey", spareKey }, { "users/" + uidB + "/nametag", spare } }, x => raw = x);
            Check(raw.error == "PERMISSION_DENIED", "server: one nametag per account, the old one must be released (" + (raw.error ?? "ACCEPTED") + ")");
            yield return SidFirebase.Db("PATCH", "users/" + uidA, tokenB, new D { { "motto", "hacked" } }, x => raw = x);
            Check(raw.error == "PERMISSION_DENIED", "server: nobody can write someone else's profile (" + (raw.error ?? "ACCEPTED") + ")");
            yield return SidFirebase.Db("PATCH", "users/" + uidB, tokenB, new D { { "coins", 999999 } }, x => raw = x);
            Check(raw.error == "PERMISSION_DENIED", "server: unknown profile fields are refused (" + (raw.error ?? "ACCEPTED") + ")");
            yield return SidFirebase.Db("GET", "", null, null, x => raw = x);
            Check(raw.error == "PERMISSION_DENIED", "server: the nametag list can't be downloaded whole (" + (raw.error ?? "READABLE") + ")");

            // ---- changing nametag frees the old one
            yield return Do(d => SidAccount.ClaimNametag(tagB2, d));
            Check(result == null && SidAccount.Nametag == tagB2, "B changes nametag to \"" + tagB2 + "\" (" + (result ?? "ok") + ")");
            yield return Availability(tagB, x => a = x);
            Check(a == SidAccount.Availability.Free, "the old nametag \"" + tagB + "\" is free again (" + a + ")");
            yield return SidFirebase.Db("GET", "users/" + uidB, tokenB, null, x => raw = x);
            var profile = raw.Json;
            Check(profile != null && profile.S("nametag") == tagB2 && profile.S("nametagKey") == SidNametag.Key(tagB2), "the server profile carries the new nametag");

            // ---- sessions
            Check(StoredToken().Length > 20, "\"keep me signed in\" stores the session on this computer");
            SidAccount.TestRelaunch();
            yield return Until(() => SidAccount.Current == SidAccount.Status.Ready && !SidAccount.Busy, 30, "the relaunch sign-in");
            Check(SidAccount.Nametag == tagB2 && !SidAccount.Offline, "a relaunch signs straight back in");
            SidFirebase.SimulateOffline = true;
            SidAccount.TestRelaunch();
            yield return Until(() => SidAccount.Current == SidAccount.Status.Ready, 15, "offline sign-in");
            Check(SidAccount.Offline && SidAccount.CanPlay, "without internet a remembered account still plays (offline)");
            yield return null;
            Check(TextVisible("Offline · view my profile"), "the chip says offline");
            yield return Shot("05-title-offline");
            SidFirebase.SimulateOffline = false;
            yield return Until(() => !SidAccount.Offline, 50, "the reconnect");
            Check(!SidAccount.Offline && SidAccount.Current == SidAccount.Status.Ready, "it reconnects by itself when the internet is back");
            SidAccount.SignOut();
            yield return Do(d => SidAccount.SignIn(emailB, "wrong-" + pwB, true, d));
            Check(result != null && result.Contains("don't match") && !SidAccount.SignedIn, "a wrong password is refused: \"" + result + "\"");
            yield return Do(d => SidAccount.SignIn(emailB, pwB, false, d));
            Check(result == null && SidAccount.Current == SidAccount.Status.Ready, "signing in without \"keep me signed in\" works");
            Check(StoredToken().Length == 0 && File.Exists(SidAccount.StoredFile), "...and leaves no session on this computer");
            yield return Do(d => SidAccount.ChangePassword(pwB, pwB2, pwB2, d));
            Check(result == null, "changing the password works (" + (result ?? "ok") + ")");
            if (result == null) made[emailB] = pwB2;
            SidAccount.SignOut();
            yield return Do(d => SidAccount.SignIn(emailB, pwB, true, d));
            Check(result != null && !SidAccount.SignedIn, "the old password no longer works");
            yield return Do(d => SidAccount.SignIn(emailB, made[emailB], true, d));
            Check(result == null && SidAccount.Nametag == tagB2, "the new password does");

            // ---- playing as B
            yield return Until(() => TitleBtn("Play"), 5, "the title's Play button");
            ClickTitle("Play");
            yield return null;
            Check(FindButton("Create public town") && FindButton("New life in Sidney"), "Play opens the town browser, then solo");
            Click("New life in Sidney");
            yield return null;
            var creator = GameObject.Find("Creator");
            var nameField = creator ? creator.GetComponentInChildren<InputField>() : null;
            Check(nameField && nameField.text == tagB2 && !nameField.interactable, "the new-life card uses the nametag");
            yield return Shot("06-creator");
            Click("Begin your new life");
            yield return Until(() => SidGame.I.Started && SidGame.I.Mode == SidGame.GameMode.Play, 90, "the game");
            yield return new WaitForSecondsRealtime(2.5f);
            SidGame.I.SaveNow(false);
            string mine = Path.Combine(SidSave.Dir, "accounts", uidB, "sidney_save.json");
            Check(File.Exists(mine) && !File.Exists(Path.Combine(SidSave.Dir, "sidney_save.json")), "the save is written to B's own folder only");
            SidMenu.ShowPause();
            yield return null;
            // (the pause menu follows its approved design, SH-043, and has no My profile button: the profile opens over it)
            SidAccountUI.OpenProfile();
            yield return new WaitForSecondsRealtime(0.5f);
            yield return Until(() => SidProfileScreen.Current != null && SidProfileScreen.Current.Ready, 10, "the My Profile screen");
            Check(SidProfileScreen.Current != null && SidProfileScreen.Current.TextOf("pp-name") == tagB2
                && SidProfileScreen.Current.TextOf("pp-coins-text") == SidSave.State.coins.ToString("N0", System.Globalization.CultureInfo.InvariantCulture), "the in-game profile shows the town being played (name and coins)");
            yield return Shot("07-profile-pause");
            SidWindows.CloseAll();
            yield return null;
            SidMenu.HidePause();
            yield return null;
            SidPhone.Open("profile");
            yield return new WaitForSecondsRealtime(0.5f);
            Check(SidPhone.IsOpen && TextVisible("Life in Sidney"), "the phone has a Profile tab");
            yield return Shot("08-profile-phone");
            SidPhone.Close();
            SidAccount.SyncStats(true);
            yield return new WaitForSecondsRealtime(5);
            yield return RawSignIn(emailB, made[emailB], (t, u) => tokenB = t);
            yield return SidFirebase.Db("GET", "users/" + uidB + "/stats", tokenB, null, x => raw = x);
            Check(raw.Json != null && raw.Json.I("day") == SidSave.State.day && raw.Json.S("look") != "", "the profile's numbers reach the server (day " + (raw.Json != null ? raw.Json.I("day") : -1) + ")");
            SidGame.I.QuitToMenu();
            yield return Until(() => TitleBtn("Play"), 15, "Play on the title");
            ClickTitle("Play");
            yield return null;
            Check(FindButton("Continue"), "B's town waits under Play (Continue)");
            SidWindows.CloseAll();
            yield return null;

            // ---- a town from before accounts
            SidAccount.SignOut();
            yield return null;
            Check(SidSave.AccountId == null, "signing out on the title leaves no account folder in use");
            File.Copy(mine, Path.Combine(SidSave.Dir, "sidney_save.json"), true);
            yield return Do(d => SidAccount.SignIn(emailA, pwA, true, d));
            yield return Until(() => TextVisible("Is this your town?"), 10, "the old-town question");
            Check(TextVisible("Is this your town?"), "A is asked about the town saved before accounts");
            yield return Shot("09-old-town");
            Click("Yes, it's mine");
            yield return null; yield return null;
            Check(File.Exists(Path.Combine(SidSave.Dir, "accounts", uidA, "sidney_save.json")) && !File.Exists(Path.Combine(SidSave.Dir, "sidney_save.json")), "the old town moves into A's folder");
            yield return Until(() => TitleBtn("Play"), 5, "Play for A");
            ClickTitle("Play");
            yield return null;
            Check(FindButton("Continue"), "A's adopted town waits under Play (Continue)");
            SidWindows.CloseAll();
            yield return null;

            // ---- deleting accounts frees their nametags
            ClickTitle("My profile");
            yield return new WaitForSecondsRealtime(0.3f);
            Click("Delete account");
            yield return null;
            Type("Password", "wrong-" + pwA);
            Click("Delete my account");
            yield return Until(() => Named("Status").Contains("isn't right"), 25, "the delete answer");
            Check(SidAccount.Current == SidAccount.Status.Ready, "deleting needs the right password");
            Type("Password", pwA);
            Click("Delete my account");
            yield return Until(() => SidAccount.Current == SidAccount.Status.SignedOut && !SidAccount.Busy, 30, "the deletion");
            yield return null;
            Check(TextVisible("has been deleted") && SidLoginScreen.Current != null, "after deleting, the title asks for a sign-in");
            yield return Shot("10-deleted");
            if (SidAccount.Current == SidAccount.Status.SignedOut) made.Remove(emailA);
            yield return Availability(tagA, x => a = x);
            Check(a == SidAccount.Availability.Free, "A's nametag is free again (" + a + ")");
            yield return Do(d => SidAccount.SignIn(emailA, pwA, true, d));
            Check(result != null, "the deleted account can't sign in");
            yield return Do(d => SidAccount.SignIn(emailB, made[emailB], true, d));
            yield return Do(d => SidAccount.DeleteAccount(made[emailB], d));
            Check(result == null && SidAccount.Current == SidAccount.Status.SignedOut, "B deletes its account (" + (result ?? "ok") + ")");
            if (result == null) made.Remove(emailB);
            yield return Availability(tagB2, x => a = x);
            Check(a == SidAccount.Availability.Free, "B's nametag is free again (" + a + ")");
        }

        /// <summary>Delete every account this run made that is still there, whatever went wrong before.</summary>
        IEnumerator Cleanup()
        {
            foreach (var pair in made.ToList())
            {
                string token = null, uid = null;
                yield return RawSignIn(pair.Key, pair.Value, (t, u) => { token = t; uid = u; });
                if (token == null) { lines.Add("cleanup: " + pair.Key + " could not sign in (already gone?)"); continue; }
                SidFirebase.Reply r = null;
                yield return SidFirebase.Db("GET", "users/" + uid, token, null, x => r = x);
                yield return SidFirebase.Db("PUT", "rewards/" + uid + "/gone", token, SidFirebase.ServerTime, x => { });      // the rules want this mark before a profile is deleted
                var patch = new D { { "users/" + uid, null } };
                string key = r.Json != null ? r.Json.S("nametagKey") : "";
                if (!string.IsNullOrEmpty(key)) patch["nametags/" + key] = null;
                yield return SidFirebase.Db("PATCH", "", token, patch, x => r = x);
                yield return SidFirebase.Auth("delete", new D { { "idToken", token } }, x => r = x);
                lines.Add("cleanup: deleted " + pair.Key + (r.Ok ? "" : " FAILED " + r.error));
            }
        }
    }
}
