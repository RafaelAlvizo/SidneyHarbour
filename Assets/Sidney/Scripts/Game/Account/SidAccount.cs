using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEngine;
using D = System.Collections.Generic.Dictionary<string, object>;

namespace SidneyHarbor.Game
{
    /// <summary>What the profile shows about life in Sidney (copied from the save, synced to the account).</summary>
    [Serializable] public class SidProfileStats
    {
        public int day, coins, friends, bestHearts, quilts, fish, coffees, flowers;
        public int houses;                        // houses owned (the profile's "Total Houses")
        public float playMinutes;
        public string look = "", home = "", homePlot = "", homeType = "";
        public string nationality = "";           // ISO 3166 country code ("CA"), shown with its flag on the profile; the stats node takes new numbers and short strings
    }

    /// <summary>The public side of an account: database sidneyHarbor/users/&lt;uid&gt;.</summary>
    [Serializable] public class SidProfile
    {
        public string nametag = "", nametagKey = "", motto = "";
        public long createdAt, lastSeen;          // ms since 1970 (server clock)
        public long welcomeAt;                    // when the one-time welcome gift was claimed (server clock), 0 = not yet
        public SidProfileStats stats = new SidProfileStats();
    }

    /// <summary>Player accounts (Firebase email + password, see SidFirebase).  Nobody plays without one: the title screen
    /// shows the sign-in card until the account is <see cref="Status.Ready"/> (signed in and holding a unique nametag).
    /// The session is remembered on this computer (a refresh token in UserData/sidney_account.json), so the next launch
    /// signs straight in; without a connection a remembered account plays offline and reconnects in the background.
    /// Each account keeps its own save (SidSave.AccountId).  Automated runs skip all of this (<see cref="Automated"/>).
    /// Operations report through done(null) on success or done(message for the player).</summary>
    public class SidAccount : MonoBehaviour
    {
        public enum Status { Unconfigured, Restoring, SignedOut, NeedsNametag, Ready }
        public enum Availability { Free, Mine, Taken, Invalid, Error }
        public const int MottoMax = 80;

        [Serializable] class Stored
        {
            public string uid = "", email = "", refreshToken = "";
            public int progressVersion;
            public bool remember = true, emailVerified;
            public bool marketing;                            // "Send me news and special offers" on the Registration screen (kept on this computer only)
            public long accountCreated;                       // Firebase Auth createdAt (ms)
            public string deedUid, deedPlot, deedType;  // still to be acknowledged by the database
            public bool welcomeUnpaid;                        // the server paid out the welcome gift but the coins aren't in a save yet
            public SidProfile profile = new SidProfile();
        }
        class Op { public string error; public bool changed, network; }
        class Check { public Availability result = Availability.Error; public string message; }

        public static SidAccount I;
        static Stored stored = new Stored();
        static string idToken, refreshToken;
        static float tokenUntil, lastPush = -999;
        static bool booted, pushing;
        static bool? automated;
        static Coroutine reconnect;

        public static Status Current { get; private set; } = Status.SignedOut;
        /// <summary>Playing a remembered account without reaching the server (it keeps trying every 30 s).</summary>
        public static bool Offline { get; private set; }
        /// <summary>A request is running; the forms wait for it.</summary>
        public static bool Busy { get; private set; }
        /// <summary>A message for the next card the title shows ("Your session has ended...").</summary>
        public static string Notice;
        /// <summary>The status, profile or offline state changed (the title rebuilds its card, the profile window redraws).</summary>
        public static event Action Changed;
        /// <summary>The automated account test turns this off so no mail goes to its throwaway addresses.</summary>
        public static bool SendVerifyOnRegister = true;

        public static string Uid => stored.uid;
        public static string Email => stored.email;
        public static bool EmailVerified => stored.emailVerified;
        public static bool Remember => stored.remember;
        /// <summary>The Registration screen's "Send me news and special offers from Sidney Harbour." box.  Recorded on this computer
        /// only: the database rules accept no extra field on a profile (users/$uid/$other is refused), so nothing is sent yet.</summary>
        public static bool MarketingOptIn { get => stored.marketing; set => stored.marketing = value; }
        public static SidProfile Profile => stored.profile;
        /// <summary>The profile's numbers: from the running game when there is one, otherwise as last saved.</summary>
        public static SidProfileStats Stats { get { CaptureStats(); return stored.profile.stats; } }
        public static string Nametag => stored.profile != null ? stored.profile.nametag : "";
        public static bool SignedIn => Current == Status.Ready || Current == Status.NeedsNametag;
        public static bool CanPlay => Automated || Current == Status.Ready;
        /// <summary>When the account joined Sidney (its first nametag), or when it was created.</summary>
        public static DateTime? MemberSince
        {
            get
            {
                long ms = stored.profile != null && stored.profile.createdAt > 0 ? stored.profile.createdAt : stored.accountCreated;
                return ms > 0 ? DateTimeOffset.FromUnixTimeMilliseconds(ms).LocalDateTime : (DateTime?)null;
            }
        }

        static readonly string[] ManualFlags = { "-sidneySaveDir", "-sidneyAccountTest", "-sidneyAccountOut", "-sidneyRequireAccount", "-sidneyFirebaseConfig", "-sidneyAdminTest", "-sidneyAdminOut", "-sidneyOnlinePool", "-sidneyMysterySolo" };
        /// <summary>Automated runs (tours, audits, online tests: any other -sidney... flag) skip the account gate and keep the
        /// shared save folder exactly as before.  -sidneyRequireAccount puts the gate back.</summary>
        public static bool Automated
        {
            get
            {
                if (automated == null)
                {
                    var args = Environment.GetCommandLineArgs();
                    bool flagged = args.Any(a => a.StartsWith("-sidney", StringComparison.OrdinalIgnoreCase) && !ManualFlags.Any(m => string.Equals(m, a, StringComparison.OrdinalIgnoreCase)));
                    automated = flagged && !args.Any(a => string.Equals(a, "-sidneyRequireAccount", StringComparison.OrdinalIgnoreCase));
                }
                return automated.Value;
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            I = null; stored = new Stored(); idToken = refreshToken = null; tokenUntil = 0; lastPush = -999;
            booted = pushing = Busy = Offline = false; automated = null; reconnect = null; Notice = null; Changed = null;
            Current = Status.SignedOut; SendVerifyOnRegister = true;
        }

        static void Ensure()
        {
            if (I) return;
            I = new GameObject("Sidney Account").AddComponent<SidAccount>();
            DontDestroyOnLoad(I.gameObject);
        }

        /// <summary>At start-up (SidGame.Start, before the title): read the remembered session and renew it.</summary>
        public static void Boot()
        {
            Ensure();
            if (booted) return;
            booted = true;
            if (Automated) { Current = Status.SignedOut; return; }
            if (!SidFirebase.Configured) { Current = Status.Unconfigured; Debug.LogWarning("account: " + SidFirebase.ConfigProblem); return; }
            LoadStored();
            if (!string.IsNullOrEmpty(refreshToken)) { Current = Status.Restoring; Launch(op => I.RestoreRoutine(op), null); }
            else Current = Status.SignedOut;
        }

        void Update()
        {
            var g = SidGame.I;
            if (Current == Status.Ready && g && g.Started && g.Mode != SidGame.GameMode.Paused)
                stored.profile.stats.playMinutes += Time.unscaledDeltaTime / 60f;
        }
        void OnApplicationQuit() { if (Current == Status.Ready) { CaptureStats(); SaveStored(); } }

        // ------------------------------------------------------------ operations
        public static void SignIn(string email, string password, bool remember, Action<string> done)
            => Launch(op => I.SignInRoutine(op, (email ?? "").Trim(), password ?? "", remember), done);
        public static void Register(string nametag, string email, string password, string confirm, bool adult, string country, bool remember, Action<string> done)
            => Launch(op => I.RegisterRoutine(op, nametag, (email ?? "").Trim(), password ?? "", confirm ?? "", adult, country, remember), done);
        /// <summary>Take a nametag (the first one, or a new one: the old one is released in the same write).</summary>
        public static void ClaimNametag(string nametag, Action<string> done) => Launch(op => I.ClaimRoutine(op, nametag), done);
        /// <summary>The first nametag of an account that has no profile yet: it also needs the confirmation that the player is of age.</summary>
        public static void ClaimFirstNametag(string nametag, bool adult, Action<string> done) => Launch(op => I.FirstClaimRoutine(op, nametag, adult), done);

        // ------------------------------------------------------------ age confirmation
        /// <summary>The youngest age that may play.  Registration asks the player to confirm that they are this old (the box on the
        /// Registration screen).  A profile can only be created together with an ageGate/&lt;uid&gt; record, which the database rules accept
        /// only when it is written by the account itself and its date is not in the future (server clock): it holds the moment the
        /// player confirmed their age, taken from the server's clock.  No date of birth is asked, kept or sent.</summary>
        public const int MinAge = 18;
        public const string AgeRequired = "Please confirm that you are 18 or older to continue.";
        /// <summary>This account is signed in but has no profile yet: its first nametag also needs the age confirmation.</summary>
        public static bool AgeNeeded => Current == Status.NeedsNametag && stored.profile != null && stored.profile.createdAt == 0 && ageOkUid != stored.uid;
        // the age was already confirmed for this account in this session (the claim failed afterwards): it is not asked twice
        static string ageOkUid;
        /// <summary>The nametag typed while registering, kept if saving it failed so it need not be typed again.</summary>
        public static string PendingNametag;

        public static void SaveMotto(string motto, Action<string> done) => Launch(op => I.MottoRoutine(op, motto), done);
        public static void SendPasswordReset(string email, Action<string> done) => Launch(op => I.ResetRoutine(op, (email ?? "").Trim()), done);
        public static void SendVerification(Action<string> done) => Launch(op => I.VerifyRoutine(op), done);
        /// <summary>Ask the server whether the email has been verified since (done(null) = verified).</summary>
        public static void CheckVerified(Action<string> done) => Launch(op => I.CheckVerifiedRoutine(op), done);
        public static void ChangePassword(string current, string next, string confirm, Action<string> done) => Launch(op => I.PasswordRoutine(op, current ?? "", next ?? "", confirm ?? ""), done);
        /// <summary>Delete the account and free its nametag (asks for the password again).  The save on this computer stays.</summary>
        public static void DeleteAccount(string password, Action<string> done) => Launch(op => I.DeleteRoutine(op, password ?? ""), done);

        /// <summary>Forget the session on this computer (also cancels a sign-in in progress).</summary>
        public static void SignOut(string notice = null)
        {
            if (!I) return;
            I.StopAllCoroutines();
            Busy = pushing = false; reconnect = null;
            idToken = refreshToken = null; tokenUntil = 0;
            stored.uid = ""; stored.profile = new SidProfile(); stored.emailVerified = false; stored.accountCreated = 0;
            stored.welcomeUnpaid = false;
            Current = SidFirebase.Configured ? Status.SignedOut : Status.Unconfigured;
            Offline = false; Notice = notice; PendingNametag = null;
            if (!(SidGame.I && SidGame.I.Started)) SidSave.AccountId = null;
            SaveStored();
            Raise();
        }

        /// <summary>Account test only: drop the session from memory and sign back in from this computer's copy, as a
        /// relaunch of the game would.</summary>
        internal static void TestRelaunch()
        {
            if (!I) return;
            I.StopAllCoroutines();
            Busy = pushing = false; reconnect = null; idToken = refreshToken = null; tokenUntil = 0;
            stored = new Stored(); Current = Status.SignedOut; Offline = false; booted = false;
            Boot();
            Raise();
        }
        internal static string StoredFile => StoredPath;

        /// <summary>Is this nametag free?  For the live hint under the nametag fields; no sign-in needed.</summary>
        public static void CheckNametag(string nametag, Action<Availability, string> done)
        {
            Ensure();
            var problem = SidNametag.Problem(nametag);
            if (problem != null) { done(Availability.Invalid, problem); return; }
            if (!SidFirebase.Configured) { done(Availability.Error, SidFirebase.ConfigProblem); return; }
            I.StartCoroutine(I.CheckLive(SidNametag.Clean(nametag), done));
        }
        IEnumerator CheckLive(string nametag, Action<Availability, string> done)
        {
            var c = new Check();
            yield return CheckRoutine(nametag, c);
            done(c.result, c.result == Availability.Taken ? Taken(nametag) : c.result == Availability.Mine ? "That's your nametag already." : c.message);
        }

        /// <summary>For other systems' requests (friends, presence): a valid ID token, renewed when it is about to run
        /// out.  done(token, null), or done(null, why) when signed out, offline or the session has ended.</summary>
        public static IEnumerator Token(Action<string, string> done)
        {
            if (!I || Automated || !SignedIn || string.IsNullOrEmpty(stored.uid)) { done(null, "Sign in with an account first."); yield break; }
            if (Offline) { done(null, SidFirebase.Friendly(new SidFirebase.Reply { error = "NETWORK" })); yield break; }
            var op = new Op();
            yield return I.Fresh(op);
            if (op.changed) Raise();
            done(op.error == null ? idToken : null, op.error);
        }

        /// <summary>Copy the save's numbers into the profile and send them (at most once a minute unless forced).</summary>
        public static void SyncStats(bool force = false)
        {
            if (!I || Automated || Current != Status.Ready) return;
            CaptureStats(); SaveStored();
            if (Offline || pushing || (!force && Time.realtimeSinceStartup - lastPush < 60)) return;
            I.StartCoroutine(I.PushStats());
        }


        // ------------------------------------------------------------ the welcome gift
        /// <summary>Accounts created after this moment (server clock, ms since 1970) get the welcome gift; every account that
        /// existed before it never does.  The same number is in Docs/firebase/database.rules.json (rewards/$uid/welcome).</summary>
        public const long WelcomeCutoffMs = 1795111072000L;
        public const int WelcomeCoins = SidEconomy.WelcomeCoins;
        /// <summary>The gift's amount in the rules published before the economy rescale (rewards/$uid/welcome: coins === 100).
        /// A claim the database refuses with the new amount is tried once more with this one, so the gift still arrives (as
        /// <see cref="WelcomeCoins"/>) until the new rules are published; a claim written already is refused both times.</summary>
        public const int WelcomeCoinsBeforeRescale = 100;
        public enum WelcomeResult { Granted, AlreadyClaimed, NotEligible, Failed }
        static bool claimingWelcome;
        /// <summary>The tests answer the database calls of the gift with their own copy of its rules (method, path, body).</summary>
        internal static Func<string, string, object, SidFirebase.Reply> TestDb;

        /// <summary>The account was made after the gift began (an older account is never offered it).</summary>
        public static bool WelcomeNewAccount => SignedIn && (!Automated || TestDb != null) && stored.profile != null && stored.profile.createdAt >= WelcomeCutoffMs
            && (stored.accountCreated == 0 || stored.accountCreated >= WelcomeCutoffMs);
        /// <summary>This account has already collected its gift (in any town, on any computer).</summary>
        public static bool WelcomeClaimed => stored.profile != null && stored.profile.welcomeAt > 0;
        /// <summary>The server paid the gift out but the coins haven't reached a save yet (the game closed in between).</summary>
        public static bool WelcomeUnpaid => stored.welcomeUnpaid;
        /// <summary>The welcome letter is in the mailbox: while the gift waits, and for a week after it was collected.</summary>
        public static bool WelcomeLetterDue => WelcomeNewAccount && (!WelcomeClaimed || stored.welcomeUnpaid || NowMs() - stored.profile.welcomeAt < 7L * 24 * 3600 * 1000);
        /// <summary>The coins are in a save: nothing is owed any more.</summary>
        public static void ConfirmWelcomePaid() { stored.welcomeUnpaid = false; SaveStored(); }

        /// <summary>Collect the welcome gift.  The database lets rewards/&lt;uid&gt;/welcome be written exactly once (by its own account,
        /// only for accounts made after <see cref="WelcomeCutoffMs"/>), so even two sessions asking at the same moment can
        /// be paid once: the one that wrote it is Granted, the other is AlreadyClaimed.  Granted means the caller adds
        /// <see cref="WelcomeCoins"/> to the save and calls <see cref="ConfirmWelcomePaid"/>.</summary>
        public static void ClaimWelcome(Action<WelcomeResult, string> done)
        {
            Ensure();
            if (claimingWelcome) { done?.Invoke(WelcomeResult.Failed, "Your welcome gift is already being collected."); return; }
            I.StartCoroutine(I.WelcomeRoutine(done));
        }

        /// <summary>The welcome-gift audit: act as this signed-in account (no local memory of any claim).</summary>
        internal static void TestSignIn(string uid, long profileCreated, long authCreated)
        {
            Ensure(); stored = new Stored { uid = uid, accountCreated = authCreated };
            stored.profile = new SidProfile { nametag = "Tester", createdAt = profileCreated };
            Current = Status.Ready; Offline = false; claimingWelcome = false;
        }

        IEnumerator DbCall(string method, string path, object body, Action<SidFirebase.Reply> done)
        {
            if (TestDb != null) { done(TestDb(method, path, body)); yield break; }
            yield return SidFirebase.Db(method, path, idToken, body, done);
        }

        IEnumerator WelcomeRoutine(Action<WelcomeResult, string> done)
        {
            claimingWelcome = true;
            var result = WelcomeResult.Failed; string message = null;
            if (!WelcomeNewAccount) result = WelcomeResult.NotEligible;
            else if (WelcomeClaimed) result = WelcomeResult.AlreadyClaimed;
            else if (Offline && TestDb == null) message = "Your welcome gift is held for you. Open your mailbox again once you're back online.";
            else
            {
                var op = new Op();
                if (TestDb == null) yield return Fresh(op);
                if (op.error != null) message = op.error;
                else
                {
                    string path = "rewards/" + SidFirebase.Seg(stored.uid) + "/welcome";
                    SidFirebase.Reply r = null;
                    yield return DbCall("PUT", path, new D { { "at", SidFirebase.ServerTime }, { "coins", WelcomeCoins } }, x => r = x);
                    if (!r.Ok && r.error == "PERMISSION_DENIED" && WelcomeCoins != WelcomeCoinsBeforeRescale)
                        yield return DbCall("PUT", path, new D { { "at", SidFirebase.ServerTime }, { "coins", WelcomeCoinsBeforeRescale } }, x => r = x);
                    if (r.Ok) { stored.profile.welcomeAt = NowMs(); stored.welcomeUnpaid = true; SaveStored(); result = WelcomeResult.Granted; }
                    else
                    {
                        // refused (written already, or not an account the gift is for), or the connection dropped: read what the server holds
                        SidFirebase.Reply held = null;
                        yield return DbCall("GET", path, null, x => held = x);
                        var d = held != null && held.Ok ? held.Value as D : null;
                        if (d != null)
                        {
                            long at = Ms(d, "at");
                            // after a dropped connection the write may have landed a moment ago: then it was ours
                            bool ours = r.Network && at > 0 && Math.Abs(SidFirebase.ServerNow - at) < 120000 && !WelcomeClaimed;
                            stored.profile.welcomeAt = Math.Max(1, at);
                            if (ours) { stored.welcomeUnpaid = true; result = WelcomeResult.Granted; } else result = WelcomeResult.AlreadyClaimed;
                            SaveStored();
                        }
                        else if (held != null && held.Ok && r.error == "PERMISSION_DENIED") result = WelcomeResult.NotEligible;
                        else if (r.error == "PERMISSION_DENIED" && (held == null || !held.Ok))
                        {
                            // the rewards rules aren't published yet: keep the claim on the account itself (users/<uid>/stats/welcomeAt,
                            // which the published rules already allow), so the gift still arrives once per account
                            string mark = "users/" + SidFirebase.Seg(stored.uid) + "/stats/welcomeAt";
                            SidFirebase.Reply have = null;
                            yield return DbCall("GET", mark, null, x => have = x);
                            if (have != null && have.Ok && have.Value is double hv && hv > 0) { stored.profile.welcomeAt = Math.Max(1, (long)hv); SaveStored(); result = WelcomeResult.AlreadyClaimed; }
                            else if (have != null && have.Ok)
                            {
                                SidFirebase.Reply put = null;
                                yield return DbCall("PUT", mark, SidFirebase.ServerTime, x => put = x);
                                if (put.Ok) { stored.profile.welcomeAt = NowMs(); stored.welcomeUnpaid = true; SaveStored(); result = WelcomeResult.Granted; }
                                else message = SidFirebase.Friendly(put);
                            }
                            else message = SidFirebase.Friendly(have ?? r);
                        }
                        else message = r.error == "PERMISSION_DENIED" ? SidFirebase.RulesMissing : SidFirebase.Friendly(r);
                    }
                }
            }
            claimingWelcome = false;
            done?.Invoke(result, message);
        }

        // ------------------------------------------------------------ running operations
        static void Launch(Func<Op, IEnumerator> body, Action<string> done)
        {
            Ensure();
            if (Busy) { done?.Invoke("Hang on, still working on the last request..."); return; }
            if (!SidFirebase.Configured) { done?.Invoke(SidFirebase.ConfigProblem); return; }
            I.StartCoroutine(I.Guard(body, done));
        }
        /// <summary>Runs one operation: Busy while it runs, Changed once at the end (so a form isn't rebuilt under the
        /// player halfway through), then the caller's done.  An exception ends the operation instead of leaving Busy set.</summary>
        IEnumerator Guard(Func<Op, IEnumerator> body, Action<string> done)
        {
            var op = new Op();
            var routine = body(op);
            Busy = true;
            while (true)
            {
                object step;
                try { if (!routine.MoveNext()) break; step = routine.Current; }
                catch (Exception e) { Debug.LogException(e); op.error = "Something went wrong (" + e.GetType().Name + "). Please try again."; break; }
                yield return step;
            }
            Busy = false;
            if (op.changed) Raise();
            done?.Invoke(op.error);
        }
        static void Raise() { try { Changed?.Invoke(); } catch (Exception e) { Debug.LogException(e); } }

        IEnumerator RestoreRoutine(Op op)
        {
            op.changed = true;
            SidFirebase.Reply r = null;
            yield return SidFirebase.Refresh(refreshToken, x => r = x);
            if (r.Ok) { TakeRefresh(r); yield return LoadAccount(op); }
            else { op.error = SidFirebase.Friendly(r); op.network = r.Network; }
            if (op.error == null) yield break;
            if (op.network && !string.IsNullOrEmpty(stored.profile.nametag)) { GoReady(true); op.error = null; yield break; }    // play offline
            if (SidFirebase.SessionGone(r)) { refreshToken = null; Notice = "Your session has ended. Please sign in again."; }
            else Notice = op.error;
            idToken = null; Current = Status.SignedOut; SaveStored();
        }

        IEnumerator SignInRoutine(Op op, string email, string password, bool remember)
        {
            if (email.Length == 0) { op.error = "Type the email you signed up with."; yield break; }
            if (password.Length == 0) { op.error = "Type your password."; yield break; }
            SidFirebase.Reply r = null;
            yield return SidFirebase.Auth("signInWithPassword", new D { { "email", email }, { "password", password }, { "returnSecureToken", true } }, x => r = x);
            if (!r.Ok) { op.error = SidFirebase.Friendly(r); yield break; }
            TakeSignIn(r, remember);
            yield return LoadAccount(op);
            if (op.error != null) { idToken = refreshToken = null; stored.uid = ""; Current = Status.SignedOut; }
            op.changed = true;
        }

        IEnumerator FirstClaimRoutine(Op op, string nametag, bool adult)
        {
            if (!adult) { op.error = AgeRequired; yield break; }
            ageOkUid = stored.uid;
            yield return ClaimRoutine(op, nametag, true);
        }

        IEnumerator RegisterRoutine(Op op, string nametag, string email, string password, string confirm, bool adult, string country, bool remember)
        {
            // the age confirmation comes first: nothing is sent to the server (no account, no nametag) without it
            if (!adult) { op.error = AgeRequired; yield break; }
            nametag = SidNametag.Clean(nametag);
            op.error = SidNametag.Problem(nametag) ?? EmailProblem(email) ?? PasswordProblem(password, confirm);
            if (op.error != null) yield break;
            // free right now?  (checked again, atomically, when it is claimed)
            var check = new Check();
            yield return CheckRoutine(nametag, check);
            if (check.result == Availability.Taken) { op.error = Taken(nametag); yield break; }
            if (check.result == Availability.Error) { op.error = check.message; yield break; }
            SidFirebase.Reply r = null;
            yield return SidFirebase.Auth("signUp", new D { { "email", email }, { "password", password }, { "returnSecureToken", true } }, x => r = x);
            if (!r.Ok) { op.error = SidFirebase.Friendly(r); yield break; }
            TakeSignIn(r, remember);
            ageOkUid = stored.uid; PendingNametag = nametag;
            stored.profile = new SidProfile(); stored.accountCreated = NowMs(); stored.emailVerified = false;
            if (!string.IsNullOrEmpty(country)) stored.profile.stats.nationality = country.Trim().ToUpperInvariant();      // the Registration screen's Country; synced with the other stats
            Current = Status.NeedsNametag; Offline = false; op.changed = true;     // if the claim fails, the title asks for another nametag
            SaveStored();
            yield return ClaimRoutine(op, nametag, true);
            if (op.error != null) { Notice = "Your account was created, but the nametag couldn't be saved: " + op.error; yield break; }
            if (SendVerifyOnRegister) StartCoroutine(Quietly(VerifyRoutine));
        }

        IEnumerator ClaimRoutine(Op op, string nametag, bool adult = false)
        {
            nametag = SidNametag.Clean(nametag);
            if ((op.error = SidNametag.Problem(nametag)) != null) yield break;
            if (nametag == stored.profile.nametag && Current == Status.Ready) yield break;      // nothing to change
            yield return Fresh(op);
            if (op.error != null) yield break;
            string uid = stored.uid, key = SidNametag.Key(nametag), old = stored.profile.nametagKey;
            if (Current == Status.Ready && !string.IsNullOrEmpty(old) && old != key)
            {
                // a nametag can be changed once every NametagChangeDays: the server's own record of when the current one was taken says when
                SidFirebase.Reply held = null;
                yield return SidFirebase.Db("GET", "nametags/" + SidFirebase.Seg(old), null, null, x => held = x);
                var until = held != null && held.Ok && held.Value is D hd ? CooldownEnd(Ms(hd, "at")) : null;
                if (until.HasValue) { op.error = NametagWait(until.Value); yield break; }
            }
            var check = new Check();
            yield return CheckRoutine(nametag, check);
            if (check.result == Availability.Taken) { op.error = Taken(nametag); yield break; }
            if (check.result == Availability.Error) { op.error = check.message; yield break; }
            // one atomic write: the new nametag, the profile pointing at it, and the old nametag released
            var patch = new D
            {
                { "nametags/" + key, new D { { "uid", uid }, { "name", nametag }, { "at", SidFirebase.ServerTime } } },
                { "users/" + uid + "/nametag", nametag },
                { "users/" + uid + "/nametagKey", key },
                { "users/" + uid + "/lastSeen", SidFirebase.ServerTime },
            };
            if (!string.IsNullOrEmpty(old) && old != key) patch["nametags/" + old] = null;
            bool first = stored.profile.createdAt == 0;
            if (first)
            {
                if (!adult && ageOkUid == uid) adult = true;                              // confirmed a moment ago: not asked again
                if (!adult) { op.error = AgeRequired; yield break; }
                // the profile can only be created together with the age record (the rules refuse it otherwise)
                patch["ageGate/" + uid] = new D { { "adultSince", SidFirebase.ServerTime }, { "at", SidFirebase.ServerTime } };
                patch["users/" + uid + "/createdAt"] = SidFirebase.ServerTime;
            }
            SidFirebase.Reply r = null;
            yield return SidFirebase.Db("PATCH", "", idToken, patch, x => r = x);
            if (!r.Ok && r.error == "PERMISSION_DENIED" && first && patch.ContainsKey("ageGate/" + uid))
            {
                // a database whose rules don't know ageGate yet (not published): the profile is still created, without the age
                // record; once the rules are published the record is required and this retry is refused like the first write
                Debug.LogWarning("account: the database rules don't include ageGate yet (publish Docs/firebase/database.rules.json)");
                patch.Remove("ageGate/" + uid);
                yield return SidFirebase.Db("PATCH", "", idToken, patch, x => r = x);
            }
            if (!r.Ok)
            {
                if (r.error == "PERMISSION_DENIED")
                {
                    // the rules allow one owner per nametag: if it is held now, someone else claimed it a moment ago
                    var again = new Check();
                    yield return CheckRoutine(nametag, again);
                    op.error = again.result == Availability.Taken ? Taken(nametag) : SidFirebase.RulesMissing;
                }
                else op.error = SidFirebase.Friendly(r);
                yield break;
            }
            stored.profile.nametag = nametag; stored.profile.nametagKey = key; PendingNametag = null;
            if (first) stored.profile.createdAt = NowMs();
            GoReady(false); op.changed = true;
            StartCoroutine(SetDisplayName(nametag));
        }

        IEnumerator MottoRoutine(Op op, string motto)
        {
            motto = SidNametag.Clean(motto);
            if (motto.Length > MottoMax) motto = motto.Substring(0, MottoMax).TrimEnd();
            yield return Fresh(op);
            if (op.error != null) yield break;
            SidFirebase.Reply r = null;
            yield return SidFirebase.Db("PATCH", "users/" + SidFirebase.Seg(stored.uid), idToken, new D { { "motto", motto }, { "lastSeen", SidFirebase.ServerTime } }, x => r = x);
            if (!r.Ok) { op.error = SidFirebase.Friendly(r); yield break; }
            stored.profile.motto = motto; SaveStored(); op.changed = true;
        }

        IEnumerator ResetRoutine(Op op, string email)
        {
            if ((op.error = EmailProblem(email)) != null) yield break;
            SidFirebase.Reply r = null;
            yield return SidFirebase.Auth("sendOobCode", new D { { "requestType", "PASSWORD_RESET" }, { "email", email } }, x => r = x);
            // the same answer whether or not the email has an account
            if (!r.Ok && r.error != "EMAIL_NOT_FOUND") op.error = SidFirebase.Friendly(r);
        }

        IEnumerator VerifyRoutine(Op op)
        {
            yield return Fresh(op);
            if (op.error != null) yield break;
            SidFirebase.Reply r = null;
            yield return SidFirebase.Auth("sendOobCode", new D { { "requestType", "VERIFY_EMAIL" }, { "idToken", idToken } }, x => r = x);
            if (!r.Ok) op.error = SidFirebase.Friendly(r);
        }

        IEnumerator CheckVerifiedRoutine(Op op)
        {
            yield return Fresh(op);
            if (op.error != null) yield break;
            yield return Lookup(op);
            if (op.error == null && !stored.emailVerified) op.error = "Not verified yet. Open the link in the email sent to " + stored.email + ", then check again.";
        }

        IEnumerator PasswordRoutine(Op op, string current, string next, string confirm)
        {
            if (current.Length == 0) { op.error = "Type your current password."; yield break; }
            if ((op.error = PasswordProblem(next, confirm)) != null) yield break;
            yield return Reauth(op, current);
            if (op.error != null) yield break;
            SidFirebase.Reply r = null;
            yield return SidFirebase.Auth("update", new D { { "idToken", idToken }, { "password", next }, { "returnSecureToken", true } }, x => r = x);
            if (!r.Ok) { op.error = SidFirebase.Friendly(r); yield break; }
            TakeSignIn(r, stored.remember);           // other computers are signed out; this one carries on
            SaveStored();
        }

        IEnumerator DeleteRoutine(Op op, string password)
        {
            if (password.Length == 0) { op.error = "Type your password to confirm."; yield break; }
            yield return Reauth(op, password);
            if (op.error != null) yield break;
            string uid = stored.uid, key = stored.profile.nametagKey, nametag = stored.profile.nametag;
            // friends, requests, blocks and presence first, on their own: an older rules file must not stop the deletion
            var social = SidFriends.CleanupPatch(uid);
            if (social.Count > 0) yield return SidFirebase.Db("PATCH", "", idToken, social, x => { if (!x.Ok) Debug.LogWarning("account: friends not cleaned up (" + x.error + ")"); });
            // the database only lets a profile be deleted once this account is marked as gone (a write-once mark), so that
            // deleting and re-creating the profile can never make an old account look new; an older rules file just refuses it
            yield return SidFirebase.Db("PUT", "rewards/" + SidFirebase.Seg(uid) + "/gone", idToken, SidFirebase.ServerTime, x => { });
            var patch = new D { { "users/" + uid, null } };
            if (!string.IsNullOrEmpty(key)) patch["nametags/" + key] = null;
            SidFirebase.Reply r = null;
            yield return SidFirebase.Db("PATCH", "", idToken, patch, x => r = x);
            if (!r.Ok) { op.error = SidFirebase.Friendly(r); yield break; }
            yield return SidFirebase.Auth("delete", new D { { "idToken", idToken } }, x => r = x);
            if (!r.Ok) { op.error = SidFirebase.Friendly(r); stored.profile = new SidProfile(); Current = Status.NeedsNametag; op.changed = true; SaveStored(); yield break; }
            idToken = refreshToken = null; tokenUntil = 0;
            stored.uid = ""; stored.email = ""; stored.profile = new SidProfile(); stored.emailVerified = false; stored.accountCreated = 0;
            Current = Status.SignedOut; Offline = false; op.changed = true;
            Notice = "Your account has been deleted" + (string.IsNullOrEmpty(nametag) ? "." : " and \"" + nametag + "\" is free again.");
            if (!(SidGame.I && SidGame.I.Started)) SidSave.AccountId = null;
            SaveStored();
        }

        // ------------------------------------------------------------ pieces
        /// <summary>After a sign-in or a renewed token: the auth record and the profile decide Ready or NeedsNametag.</summary>
        IEnumerator LoadAccount(Op op)
        {
            yield return Lookup(op);
            op.error = null;                          // email / verified are extras; the profile is what matters
            SidFirebase.Reply r = null;
            yield return SidFirebase.Db("GET", "users/" + SidFirebase.Seg(stored.uid), idToken, null, x => r = x);
            if (!r.Ok) { op.error = SidFirebase.Friendly(r); op.network = r.Network; yield break; }
            var user = r.Value as D;
            var stats = user?.D("stats");
            bool beta = stats != null && stats.I("progressVersion") < SidSave.ProgressVersion;
            ReadProfile(user);
            op.changed = true;
            // the gift is per account: ask the server whether it was collected (in any town, on any computer)
            SidFirebase.Reply gift = null;
            yield return SidFirebase.Db("GET", "rewards/" + SidFirebase.Seg(stored.uid) + "/welcome", idToken, null, x => gift = x);
            if (gift != null && gift.Ok && gift.Value is D gd) stored.profile.welcomeAt = Math.Max(1, Ms(gd, "at"));
            if (string.IsNullOrEmpty(stored.profile.nametag)) { Current = Status.NeedsNametag; Offline = false; SaveStored(); yield break; }
            GoReady(false);
            if (beta) StartCoroutine(PushStats(clearOldDeed: true));
            else StartCoroutine(Touch());
        }

        IEnumerator Lookup(Op op)
        {
            SidFirebase.Reply r = null;
            yield return SidFirebase.Auth("lookup", new D { { "idToken", idToken } }, x => r = x);
            if (!r.Ok) { op.error = SidFirebase.Friendly(r); yield break; }
            if (r.Json.L("users")?.FirstOrDefault() is D u)
            {
                stored.email = u.S("email", stored.email);
                stored.emailVerified = u.B("emailVerified");
                if (long.TryParse(u.S("createdAt"), out var created)) stored.accountCreated = created;
                op.changed = true;
            }
            SaveStored();
        }

        /// <summary>A valid ID token for the next request (renewed a minute before it runs out).</summary>
        IEnumerator Fresh(Op op)
        {
            if (!string.IsNullOrEmpty(idToken) && Time.realtimeSinceStartup < tokenUntil - 60) yield break;
            if (string.IsNullOrEmpty(refreshToken)) { op.error = "Please sign in again."; yield break; }
            // Profile sync, verification and registration can all need a fresh token.
            // A late response for an earlier session must never replace the new login.
            string requested = refreshToken, account = stored.uid, previous = idToken;
            SidFirebase.Reply r = null;
            yield return SidFirebase.Refresh(requested, x => r = x);
            if (requested != refreshToken || previous != idToken || account != stored.uid)
            {
                if (account != stored.uid || string.IsNullOrEmpty(idToken)) op.error = "Your account changed. Please try again.";
                yield break;
            }
            if (r.Ok) { TakeRefresh(r); yield break; }
            op.error = SidFirebase.Friendly(r); op.network = r.Network;
            if (SidFirebase.SessionGone(r))
            {
                // the account was deleted or its password changed elsewhere: the title will ask for a sign-in
                idToken = refreshToken = null; Current = Status.SignedOut; Offline = false;
                Notice = "Your session has ended. Please sign in again."; op.changed = true; SaveStored();
            }
        }

        IEnumerator Reauth(Op op, string password)
        {
            SidFirebase.Reply r = null;
            yield return SidFirebase.Auth("signInWithPassword", new D { { "email", stored.email }, { "password", password }, { "returnSecureToken", true } }, x => r = x);
            if (!r.Ok) { op.error = r.error == "INVALID_LOGIN_CREDENTIALS" || r.error == "INVALID_PASSWORD" ? "That password isn't right." : SidFirebase.Friendly(r); yield break; }
            if (r.Json.S("localId") != stored.uid) { op.error = "That password belongs to a different account."; yield break; }
            TakeSignIn(r, stored.remember);
        }

        // ------------------------------------------------------------ one nametag change every two weeks
        /// <summary>The profile's username can be changed once every this many days (the first nametag, taken when the account is made, doesn't count).</summary>
        public const int NametagChangeDays = 14;

        /// <summary>When the nametag taken at <paramref name="claimedAt"/> (server ms) may be changed, or null when it may be changed now.</summary>
        static DateTime? CooldownEnd(long claimedAt)
        {
            if (claimedAt <= 0 || stored.profile == null || claimedAt <= stored.profile.createdAt + 60000) return null;     // the account's first nametag
            long end = claimedAt + NametagChangeDays * 24L * 3600 * 1000;
            return end > NowMs() ? DateTimeOffset.FromUnixTimeMilliseconds(end).LocalDateTime : (DateTime?)null;
        }
        public static string NametagWait(DateTime when) => "You can change your username again on " + when.ToString("MMMM d, yyyy", CultureInfo.InvariantCulture) + ".";

        /// <summary>When can this account change its nametag?  done(null, null) = now, done(date, null) = not before that day, done(null, why) = couldn't find out.</summary>
        public static void NametagCooldown(Action<DateTime?, string> done)
        {
            if (!I || Current != Status.Ready || Offline || string.IsNullOrEmpty(stored.profile.nametagKey)) { done(null, Offline ? SidFirebase.Friendly(new SidFirebase.Reply { error = "NETWORK" }) : null); return; }
            I.StartCoroutine(I.CooldownLive(done));
        }
        IEnumerator CooldownLive(Action<DateTime?, string> done)
        {
            SidFirebase.Reply r = null;
            yield return SidFirebase.Db("GET", "nametags/" + SidFirebase.Seg(stored.profile.nametagKey), null, null, x => r = x);
            if (!r.Ok) { done(null, SidFirebase.Friendly(r)); yield break; }
            done(r.Value is D d ? CooldownEnd(Ms(d, "at")) : null, null);
        }

        IEnumerator CheckRoutine(string nametag, Check c)
        {
            SidFirebase.Reply r = null;
            yield return SidFirebase.Db("GET", "nametags/" + SidFirebase.Seg(SidNametag.Key(nametag)), null, null, x => r = x);
            if (!r.Ok) { c.result = Availability.Error; c.message = SidFirebase.Friendly(r); yield break; }
            var d = r.Value as D;
            if (d == null) c.result = Availability.Free;
            else c.result = SignedIn && !string.IsNullOrEmpty(stored.uid) && d.S("uid") == stored.uid ? Availability.Mine : Availability.Taken;
        }

        IEnumerator PushStats(bool clearOldDeed = false)
        {
            pushing = true; lastPush = Time.realtimeSinceStartup;
            string uid = stored.uid;
            var op = new Op();
            if (TestDb == null) yield return Fresh(op);
            if (op.error == null && uid == stored.uid)
            {
                var st = stored.profile.stats;
                var body = new D
                {
                    { "stats/progressVersion", SidSave.ProgressVersion },
                    { "stats/day", st.day }, { "stats/coins", st.coins }, { "stats/friends", st.friends }, { "stats/bestHearts", st.bestHearts },
                    { "stats/quilts", st.quilts }, { "stats/fish", st.fish }, { "stats/coffees", st.coffees }, { "stats/flowers", st.flowers },
                    { "stats/playMinutes", Math.Round(st.playMinutes, 1) }, { "stats/look", st.look ?? "" }, { "stats/home", st.home ?? "" },
                    { "stats/houses", st.houses }, { "stats/nationality", st.nationality ?? "" }, { "lastSeen", SidFirebase.ServerTime }
                };
                string plot = stored.deedUid == uid ? stored.deedPlot : null, type = stored.deedType;
                if (!string.IsNullOrEmpty(plot))
                {
                    body["stats/homePlot"] = plot;
                    body["stats/homeType"] = type;
                }
                else if (clearOldDeed)
                {
                    body["stats/homePlot"] = null;
                    body["stats/homeType"] = null;
                }
                SidFirebase.Reply r = null;
                yield return DbCall("PATCH", "users/" + SidFirebase.Seg(uid), body, x => r = x);
                if (!r.Ok) Debug.LogWarning("account: profile stats not synced (" + r.error + ")");
                else if (uid == stored.deedUid && plot == stored.deedPlot && type == stored.deedType)
                {
                    stored.deedUid = stored.deedPlot = stored.deedType = null;
                    SaveStored();
                }
            }
            pushing = false;
            if (op.changed) Raise();
        }

        IEnumerator Touch()
        {
            var op = new Op();
            yield return Fresh(op);
            if (op.error != null || Current != Status.Ready) yield break;
            yield return SidFirebase.Db("PATCH", "users/" + SidFirebase.Seg(stored.uid), idToken, new D { { "lastSeen", SidFirebase.ServerTime } }, x => { });
        }

        IEnumerator SetDisplayName(string nametag)
        {
            var op = new Op();
            yield return Fresh(op);
            if (op.error != null) yield break;
            yield return SidFirebase.Auth("update", new D { { "idToken", idToken }, { "displayName", nametag }, { "returnSecureToken", false } }, x => { if (!x.Ok) Debug.LogWarning("account: display name not set (" + x.error + ")"); });
        }

        /// <summary>Offline play: try the server every 30 s and switch back online when it answers.</summary>
        IEnumerator Reconnect()
        {
            while (Current == Status.Ready && Offline && !string.IsNullOrEmpty(refreshToken))
            {
                yield return new WaitForSecondsRealtime(30);
                if (Current != Status.Ready || !Offline || string.IsNullOrEmpty(refreshToken)) break;
                if (Busy) continue;
                string requested = refreshToken, account = stored.uid;
                SidFirebase.Reply r = null;
                yield return SidFirebase.Refresh(requested, x => r = x);
                if (Busy || requested != refreshToken || account != stored.uid || !Offline || Current != Status.Ready) continue;
                if (r.Ok)
                {
                    TakeRefresh(r);
                    var op = new Op();
                    yield return LoadAccount(op);
                    if (op.error == null) { Raise(); SyncStats(true); }
                }
                else if (SidFirebase.SessionGone(r))
                {
                    idToken = refreshToken = null; Current = Status.SignedOut; Offline = false;
                    Notice = "Your session has ended. Please sign in again."; SaveStored(); Raise();
                }
            }
            reconnect = null;
        }

        IEnumerator Quietly(Func<Op, IEnumerator> body)
        {
            var op = new Op();
            yield return body(op);
            if (op.error != null) Debug.LogWarning("account: " + op.error);
        }

        static void GoReady(bool offline)
        {
            Offline = offline; Current = Status.Ready; Notice = null;
            SidSave.AccountId = stored.uid;
            if (SidSave.Settings.playerName != stored.profile.nametag) { SidSave.Settings.playerName = stored.profile.nametag; SidSave.SaveSettings(); }
            SaveStored();
            if (offline && reconnect == null && I) reconnect = I.StartCoroutine(I.Reconnect());
        }

        static void TakeSignIn(SidFirebase.Reply r, bool remember)
        {
            var j = r.Json;
            string uid = j.S("localId");
            if (uid != stored.uid) { stored.profile = new SidProfile(); stored.emailVerified = false; stored.accountCreated = 0; }
            stored.uid = uid; stored.email = j.S("email", stored.email); stored.remember = remember;
            idToken = j.S("idToken"); refreshToken = j.S("refreshToken", refreshToken);
            tokenUntil = Time.realtimeSinceStartup + Seconds(j.S("expiresIn"));
        }
        static void TakeRefresh(SidFirebase.Reply r)
        {
            var j = r.Json;
            idToken = j.S("id_token"); refreshToken = j.S("refresh_token", refreshToken);
            tokenUntil = Time.realtimeSinceStartup + Seconds(j.S("expires_in"));
            string uid = j.S("user_id");
            if (!string.IsNullOrEmpty(uid) && uid != stored.uid) { stored.uid = uid; stored.profile = new SidProfile(); }
        }
        static float Seconds(string s) => float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var f) && f > 0 ? f : 3600;
        static long NowMs() => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        static long Ms(D d, string k) => d != null && d.TryGetValue(k, out var v) && v is double x ? (long)x : 0;

        static void ReadProfile(D d)
        {
            var p = new SidProfile();
            if (stored.profile != null) p.welcomeAt = stored.profile.welcomeAt;
            if (d != null)
            {
                p.nametag = d.S("nametag"); p.nametagKey = d.S("nametagKey"); p.motto = d.S("motto");
                p.createdAt = Ms(d, "createdAt"); p.lastSeen = Ms(d, "lastSeen");
                var s = d.D("stats");
                if (s != null)
                {
                    p.stats.nationality = s.S("nationality");
                    long wa = Ms(s, "welcomeAt"); if (wa > 0) p.welcomeAt = Math.Max(p.welcomeAt, wa);
                }
                if (s != null && s.I("progressVersion") >= SidSave.ProgressVersion)
                {
                    p.stats.day = s.I("day"); p.stats.coins = s.I("coins"); p.stats.friends = s.I("friends"); p.stats.bestHearts = s.I("bestHearts");
                    p.stats.quilts = s.I("quilts"); p.stats.fish = s.I("fish"); p.stats.coffees = s.I("coffees"); p.stats.flowers = s.I("flowers");
                    p.stats.playMinutes = s.F("playMinutes"); p.stats.look = s.S("look"); p.stats.home = s.S("home");
                    p.stats.homePlot = s.S("homePlot"); p.stats.homeType = s.S("homeType");
                    p.stats.houses = s.I("houses");
                }
            }
            // this computer may have counted play time the server hasn't heard about yet
            if (stored.profile != null) p.stats.playMinutes = Mathf.Max(p.stats.playMinutes, stored.profile.stats.playMinutes);
            if (stored.profile != null && string.IsNullOrEmpty(p.stats.nationality)) p.stats.nationality = stored.profile.stats.nationality ?? "";
            if (stored.deedUid == stored.uid && !string.IsNullOrEmpty(stored.deedPlot))
            {
                p.stats.homePlot = stored.deedPlot; p.stats.homeType = stored.deedType;
            }
            stored.profile = p;
        }

        /// <summary>The save's numbers, while a game is running.</summary>
        static void CaptureStats()
        {
            var g = SidGame.I;
            if (!g || !g.Started || SidSlideTour.Busy || stored.profile == null) return;
            var s = SidSave.State; var st = stored.profile.stats;
            st.day = s.DaysInSidney; st.coins = s.coins; st.quilts = s.quiltsMade; st.fish = s.fishCaught; st.coffees = s.coffeesServed; st.flowers = s.flowersArranged;
            st.friends = s.friends.Count(f => f.met);
            st.bestHearts = s.friends.Count == 0 ? 0 : s.friends.Max(f => f.Hearts);
            st.houses = s.houses.Count;
            if (st.houses > 0 && SidHousing.I && (!SidHousing.I.Online || SidOnline.PersonalTown && !SidHousing.I.Choosing) && SidSave.AccountId == stored.uid
                && !string.IsNullOrEmpty(s.houses[0].plotId) && (st.homePlot != s.houses[0].plotId || st.homeType != s.houses[0].type))
            {
                st.homePlot = s.houses[0].plotId;
                st.homeType = s.houses[0].type;
                stored.deedUid = stored.uid; stored.deedPlot = st.homePlot; stored.deedType = st.homeType;
            }
            if (string.IsNullOrEmpty(st.nationality)) st.nationality = SidNationality.SystemCode();
            st.look = SidAppearance.ProfileLook(SidLooks.ModelId(s.look));
            st.home = s.houses.Count > 0 ? "A house of my own" : SidWorld.I && SidWorld.I.HasCottage ? "The seaside cottage" : "Still looking for a home";
        }

        static string Taken(string nametag) => "\"" + SidNametag.Clean(nametag) + "\" is already taken. How about \"" + SidNametag.Suggest(nametag, 0) + "\"?";
        static string EmailProblem(string email) => Regex.IsMatch(email ?? "", @"^[^@\s]+@[^@\s]+\.[^@\s]+$") ? null : "That doesn't look like an email address.";
        static string PasswordProblem(string password, string confirm) =>
            password.Length < 6 ? "Passwords need at least 6 characters." : password.Length > 128 ? "Keep your password under 128 characters." : password != confirm ? "The two passwords don't match." : null;

        // ------------------------------------------------------------ this computer's copy
        static string StoredPath => Path.Combine(SidSave.Dir, "sidney_account.json");
        static void LoadStored()
        {
            try { if (File.Exists(StoredPath)) stored = JsonUtility.FromJson<Stored>(File.ReadAllText(StoredPath)) ?? new Stored(); }
            catch (Exception e) { Debug.LogWarning("account: " + e.Message); stored = new Stored(); }
            if (stored.profile == null) stored.profile = new SidProfile();
            if (stored.profile.stats == null) stored.profile.stats = new SidProfileStats();
            // Offline restore happens before any server reads. Retain the identity but
            // never replay a pending beta deed or an unpaid beta reward.
            if (stored.progressVersion < SidSave.ProgressVersion)
            {
                stored.profile.stats = new SidProfileStats { nationality = stored.profile.stats.nationality };
                stored.deedUid = stored.deedPlot = stored.deedType = null;
                stored.welcomeUnpaid = false;
            }
            refreshToken = SidSessionToken.Decode(stored.refreshToken);
        }
        static void SaveStored()
        {
            if (Automated) return;
            try
            {
                // "keep me signed in" off: only the email (to fill in next time) and marketing preference stay
                var keep = stored.remember ? stored : new Stored { email = stored.email, remember = false, marketing = stored.marketing };
                keep.progressVersion = SidSave.ProgressVersion;
                keep.refreshToken = stored.remember ? SidSessionToken.Encode(refreshToken) : "";
                string tmp = StoredPath + ".tmp";
                File.WriteAllText(tmp, JsonUtility.ToJson(keep, true));
                if (File.Exists(StoredPath)) File.Replace(tmp, StoredPath, null);
                else File.Move(tmp, StoredPath);
            }
            catch (Exception e) { Debug.LogWarning("account: could not save the session: " + e.Message); }
        }
    }
}
