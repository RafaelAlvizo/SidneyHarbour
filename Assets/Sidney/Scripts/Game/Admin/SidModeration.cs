using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using D = System.Collections.Generic.Dictionary<string, object>;

namespace SidneyHarbor.Game
{
    /// <summary>The Harbour Office's moderation, as this game carries it out (sidneyHarbor/control/&lt;uid&gt;):
    ///  - a <b>restriction</b> (ban or timeout) closes play: the game leaves any online town, saves, returns to the title
    ///    and won't start again until it ends (server clock).  The server enforces it too (bans disable the account,
    ///    the database refuses the player's writes and join tickets, hosts drop revoked sessions), so this is the
    ///    friendly half, not the lock.  It is remembered on this computer so offline play respects it as well;
    ///  - <b>commands</b>: a warning (a card the player confirms), a kick (out of the online town and back to the title)
    ///    and send home (to their house, or the Bevan Avenue safe spawn without one).  Each command runs once per session,
    ///    only on the sessions it names, never after it expires, and is acknowledged (control/&lt;uid&gt;/acks);
    ///  - <b>rewards</b> (an admin's custom reward, for now coins): kept for the player until they are in town, claimed
    ///    by exactly one session (the database rules allow a single acknowledgement), then added to this save.</summary>
    public class SidModeration : MonoBehaviour
    {
        public static SidModeration I;

        sealed class Restriction { public string id = "", kind = "", reason = "", uid = ""; public long until; public bool permanent; }
        [Serializable] sealed class Cached { public string uid = "", id = "", kind = "", reason = ""; public long until; public bool permanent; }

        static Restriction current;
        static readonly HashSet<string> handled = new HashSet<string>();
        static string enforcedFor;                     // the restriction id already acted on (once per restriction)

        /// <summary>A ban or timeout is in force for the signed-in account.</summary>
        public static bool Blocked => Active(current);
        /// <summary>What to tell the player while blocked (null otherwise).</summary>
        public static string BlockedMessage => Blocked ? Describe(current) : null;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { I = null; current = null; handled.Clear(); enforcedFor = null; }

        void Awake() { I = this; SidLiveLink.ControlChanged += OnControl; }
        void OnDestroy() { SidLiveLink.ControlChanged -= OnControl; if (I == this) I = null; }

        static bool Active(Restriction r) => r != null && (r.permanent || r.until > (SidLiveLink.Running ? SidFirebase.ServerNow : SidFirebase.LocalNow));

        static string Describe(Restriction r)
        {
            string when = r.permanent ? null : DateTimeOffset.FromUnixTimeMilliseconds(r.until).LocalDateTime.ToString("ddd d MMM, HH:mm", System.Globalization.CultureInfo.InvariantCulture);
            string what = r.kind == "ban"
                ? (r.permanent ? "This account is banned from Sidney Harbour." : "This account is banned until " + when + ".")
                : "This account is in a timeout until " + when + ": you can't play until then.";
            return what + (string.IsNullOrEmpty(r.reason) ? "" : "\nReason: " + r.reason);
        }

        // ------------------------------------------------------------ what the office sent
        void OnControl()
        {
            var c = SidLiveLink.Control;
            if (!SidLiveLink.Running) return;
            var r = c.D("restriction");
            current = r == null ? null : new Restriction
            {
                id = r.S("id"), kind = r.S("kind"), reason = r.S("reason"), uid = SidLiveLink.Uid,
                permanent = !(r.TryGetValue("until", out var u) && u is double), until = r.TryGetValue("until", out var u2) && u2 is double ud ? (long)ud : 0,
            };
            Remember(current);
            if (Blocked && enforcedFor != current.id) { enforcedFor = current.id; StartCoroutine(Enforce(current)); }
            var cmds = c.D("commands");
            if (cmds == null) return;
            var acks = c.D("acks");
            foreach (var kv in cmds.Where(k => k.Value is D).OrderBy(k => ((D)k.Value).F("at")).ToList())
            {
                var cmd = (D)kv.Value; var id = kv.Key;
                if (handled.Contains(id)) continue;
                var mine = acks.D(id);
                // stale or replayed: expired commands, ones for another session, ones this session already did
                if (cmd.TryGetValue("expiresAt", out var e) && e is double exp && exp <= SidFirebase.ServerNow) { handled.Add(id); continue; }
                var targets = cmd.D("sessions");
                if (targets != null && !targets.ContainsKey(SidLiveLink.SessionId ?? "")) { handled.Add(id); continue; }
                if (mine != null && (mine.ContainsKey(SidLiveLink.SessionId ?? "") || (cmd.S("type") == "warn" && mine.Count > 0))) { handled.Add(id); continue; }
                if (cmd.S("type") == "reward" && (cmd.I("progressVersion") < SidSave.ProgressVersion || Claimed(mine))) { handled.Add(id); continue; }      // retired beta reward or already claimed
                handled.Add(id);
                StartCoroutine(Run(id, cmd, SidLiveLink.SessionId));
            }
        }

        IEnumerator Run(string id, D cmd, string sid)
        {
            var reason = cmd.S("reason");
            switch (cmd.S("type"))
            {
                case "warn":
                    yield return WaitFor(m => m == SidGame.GameMode.Play || m == SidGame.GameMode.Menu || m == SidGame.GameMode.Paused, 120);
                    SidLiveLink.Ack(id, "shown", SidGame.I && SidGame.I.Started ? "Shown in town" : "Shown on the title screen", sid);
                    Card("A warning from the Harbour Office", "A moderator has sent you a warning:\n\n“" + reason + "”\n\nPlease keep Sidney Harbour friendly for everyone. Repeated problems can lead to a timeout or a ban.",
                        "I understand", () => SidLiveLink.Ack(id, "acknowledged", "The player confirmed the warning", sid));
                    break;
                case "kick":
                {
                    lastSessionCommand = Time.unscaledTime;
                    bool wasPlaying = SidGame.I && SidGame.I.Started;
                    bool wasOnline = SidOnline.InSession;
                    yield return ToTitle("You were disconnected", "A moderator ended your game session:\n\n“" + reason + "”\n\nYou can sign back in and keep playing.", null);
                    SidLiveLink.Ack(id, "done", (wasOnline ? "Left the online town, " : "") + (wasPlaying ? "returned to the title screen" : "was on the title screen"), sid);
                    if (SidLiveLink.I && SidLiveLink.SessionId == sid) SidLiveLink.I.NewSession();      // the old session is revoked: carry on as a new one (unless the heartbeat already did)
                    break;
                }
                case "sendHome":
                {
                    var g = SidGame.I;
                    if (!(g && g.Started)) { SidLiveLink.Ack(id, "skipped", "The player was on the title screen", sid); break; }
                    bool ready = false;
                    yield return WaitFor(m => m == SidGame.GameMode.Play || m == SidGame.GameMode.Paused, 60, ok => ready = ok);
                    if (!ready || !(g && g.Started)) { SidLiveLink.Ack(id, "failed", "The player stayed busy (a minigame, menu or conversation) for a minute", sid); break; }
                    if (g.Mode == SidGame.GameMode.Paused) SidMenu.HidePause();
                    bool home = SidGame.HomeSpawn != null && SidGame.HomeSpawn() != null;
                    g.ResetToHome();
                    SidHUD.I?.Toast("The Harbour Office sent you home" + (string.IsNullOrEmpty(reason) ? "." : ": " + reason), SidUI.Sea, 6);
                    SidLiveLink.Ack(id, "done", home ? "Moved to their house" : "No house yet: moved to the Bevan Avenue safe spawn", sid);
                    break;
                }
                case "reward":
                    yield return Reward(id, cmd);
                    break;
                case "restrict":
                    lastSessionCommand = Time.unscaledTime;
                    // the restriction itself is enforced from control/<uid>/restriction (see Enforce); this confirms it
                    yield return new WaitForSecondsRealtime(0.5f);
                    if (Blocked) { yield return WaitFor(m => m == SidGame.GameMode.Menu, 90); SidLiveLink.Ack(id, "done", "Play is closed on this game (title screen)", sid); }
                    else SidLiveLink.Ack(id, "skipped", "No restriction in force any more", sid);
                    if (SidLiveLink.I && SidLiveLink.SessionId == sid) SidLiveLink.I.NewSession();
                    break;
                default:
                    SidLiveLink.Ack(id, "skipped", "This game doesn't know the command " + cmd.S("type"), sid);
                    break;
            }
        }

        // ------------------------------------------------------------ custom rewards
        /// <summary>Rewards added in this run of the game (tests read these).</summary>
        public static int RewardsAdded { get; private set; }
        public static string LastReward { get; private set; } = "";

        /// <summary>Some session has answered this reward (an older build's "skipped" doesn't count: the server clears it).</summary>
        static bool Claimed(D acks) => acks != null && acks.Values.OfType<D>().Any(a => a.S("status") != "skipped");

        /// <summary>An admin's custom reward.  Coins belong in a save, so it waits (as long as the server keeps it) until
        /// the player is in town, then claims it for this session (the rules let exactly one session do that, so two
        /// copies of the game can't both add it) and adds it to the save straight away.</summary>
        IEnumerator Reward(string id, D cmd)
        {
            string who = SidLiveLink.Uid, kind = cmd.S("kind"), message = cmd.S("reason");
            int amount = cmd.I("amount");
            if (kind != "coins" || amount <= 0)
            {
                // a reward this build doesn't know: the server keeps it for a game that does
                SidLiveLink.Ack(id, "skipped", "This game can't give the reward " + (kind == "" ? "(none)" : kind), SidLiveLink.SessionId);
                yield break;
            }
            string flag = "officeReward_" + id;
            float retryAt = 0;
            while (true)
            {
                yield return new WaitForSecondsRealtime(0.5f);
                if (!SidLiveLink.Running || SidLiveLink.Uid != who) yield break;           // signed out: it waits for the next sign-in
                var c = SidLiveLink.Control;
                if (c.D("commands").D(id) == null || Claimed(c.D("acks").D(id))) yield break;   // expired, or another game claimed it
                if (cmd.TryGetValue("expiresAt", out var e) && e is double exp && exp <= SidFirebase.ServerNow) yield break;
                var g = SidGame.I;
                if (!(g && g.Started) || Blocked || !SidLiveLink.HeartbeatOk || Time.unscaledTime < retryAt) continue;
                if (SidSave.State.Flag(flag)) yield break;                               // this save already has it

                string sid = SidLiveLink.SessionId, token = null;
                yield return SidAccount.Token((t, err) => token = t);
                if (token == null || sid == null) { retryAt = Time.unscaledTime + 10; continue; }
                string what = amount.ToString("N0", System.Globalization.CultureInfo.InvariantCulture) + (amount == 1 ? " coin" : " coins");
                var body = new D { { "status", "done" }, { "detail", "Added " + what + " to their purse" }, { "at", SidFirebase.ServerTime } };
                string path = "control/" + SidFirebase.Seg(who) + "/acks/" + SidFirebase.Seg(id) + "/" + sid;
                SidFirebase.Reply r = null;
                yield return SidFirebase.Db("PUT", path, token, body, x => r = x);
                bool mine = r != null && r.Ok;
                if (r != null && r.Network)
                {
                    // the claim may have landed before the connection dropped: it's ours if our answer is there
                    SidFirebase.Reply check = null;
                    yield return SidFirebase.Db("GET", path, token, null, x => check = x);
                    if (check == null || !check.Ok) { retryAt = Time.unscaledTime + 10; continue; }
                    mine = check.Json.S("status") == "done";
                    if (!mine) { retryAt = Time.unscaledTime + 5; continue; }
                }
                if (!mine) { Debug.Log("harbour office: reward " + id + " was claimed elsewhere (" + r?.error + ")"); yield break; }

                var s = SidSave.State;
                s.coins += amount; s.SetFlag(flag);
                SidSave.Save();
                RewardsAdded++; LastReward = what;
                SidAudio.Play("coin", 0.8f, true);
                string line = "The Harbour Office sent you " + what + (string.IsNullOrEmpty(message) ? "!" : ": " + message);
                SidHUD.I?.Toast(line, SidUI.Gold, 8);
                SidChat.Note(line);
                yield break;
            }
        }

        IEnumerator Enforce(Restriction r)
        {
            var title = r.kind == "ban" ? "Your account is banned" : "You're in a timeout";
            yield return ToTitle(title, Describe(r) + "\n\nIf you think this is a mistake, contact the Sidney Harbour team.", null);
        }

        /// <summary>The session was revoked (its heartbeat was refused): a kick, ban or timeout this game may not have
        /// heard about yet.  Leave the online town at once; the command or restriction tells the rest.</summary>
        internal static void SessionRevoked(string reason)
        {
            if (SidOnline.InSession) SidOnline.Leave();
            if (I && reason == "kick") I.StartCoroutine(I.KickFallback());
        }

        /// <summary>The kick command normally arrives first and explains itself; if it hasn't within a few seconds (the
        /// stream was down), still go back to the title so the player isn't left in a dead session.</summary>
        IEnumerator KickFallback()
        {
            yield return new WaitForSecondsRealtime(5);
            if (Time.unscaledTime - lastSessionCommand > 8 && SidGame.I && SidGame.I.Started)
                yield return ToTitle("You were disconnected", "A moderator ended your game session. You can sign back in and keep playing.", null);
        }
        static float lastSessionCommand = -100;

        // ------------------------------------------------------------ gates
        /// <summary>Start a game?  False (and the reason shown) while banned, timed out or closed for maintenance.</summary>
        public static bool AllowPlay()
        {
            if (!SidAccount.Automated && SidAccount.SignedIn && current == null) current = Recall(SidAccount.Uid);
            string why = Blocked ? BlockedMessage : SidHarbourOffice.MaintenanceBlocks ? SidHarbourOffice.MaintenanceText : null;
            if (why == null) return true;
            Card(Blocked ? "Play is closed for this account" : "Closed for maintenance", why, "OK", null);
            return false;
        }
        /// <summary>For the online lobby: why this account can't host or join now (null = it can).</summary>
        public static string PlayRefusal()
        {
            if (!SidAccount.Automated && SidAccount.SignedIn && current == null) current = Recall(SidAccount.Uid);
            return Blocked ? BlockedMessage : SidHarbourOffice.MaintenanceBlocks ? SidHarbourOffice.MaintenanceText : SidHarbourOffice.UpdateRequired ? SidHarbourOffice.UpdateText : null;
        }

        // ------------------------------------------------------------ UI helpers
        /// <summary>Wait until the game is in a mode where a card or a move won't break anything (a minigame or a
        /// conversation finishes first), at most <paramref name="seconds"/>.</summary>
        static IEnumerator WaitFor(Func<SidGame.GameMode, bool> ok, float seconds, Action<bool> result = null)
        {
            float until = Time.unscaledTime + seconds;
            while (Time.unscaledTime < until && !(SidGame.I && ok(SidGame.I.Mode))) yield return null;
            result?.Invoke(SidGame.I && ok(SidGame.I.Mode));
        }

        /// <summary>Leave the online town, save, return to the title screen, then explain why on a card.</summary>
        internal static IEnumerator ToTitle(string title, string message, Action after)
        {
            if (SidOnline.InSession) SidOnline.Leave();
            var g = SidGame.I;
            if (g && g.Started)
            {
                // let a minigame or conversation end first (at most a minute), then go back to the title
                yield return WaitFor(m => m == SidGame.GameMode.Play || m == SidGame.GameMode.Paused || m == SidGame.GameMode.Window || m == SidGame.GameMode.Phone, 60);
                if (g.Mode == SidGame.GameMode.Paused) SidMenu.HidePause();
                while (SidWindows.HasOpen) SidWindows.CloseTop();
                if (g.Started) g.QuitToMenu();
                yield return null; yield return null;          // the title menu builds itself first
            }
            Card(title, message, "OK", after);
        }

        /// <summary>The last Harbour Office card shown, how many so far, and the open one (tests read these).</summary>
        public static string LastCard { get; private set; } = "";
        public static int CardsShown { get; private set; }
        public static GameObject OpenCard { get; private set; }

        static void Card(string title, string text, string button, Action onClose)
        {
            if (!SidGame.I) { onClose?.Invoke(); return; }
            var body = SidUI.Modal(title, out var root, 940, 560, "From the Harbour Office", null);
            LastCard = title; CardsShown++; OpenCard = root;
            bool closed = false;
            void Close() { if (closed) return; closed = true; onClose?.Invoke(); }
            SidWindows.Push(root, Close);
            var msg = SidUI.Label(body, text, 25, SidUI.Body, SidUI.Ink, TextAnchor.UpperLeft);
            msg.supportRichText = false;
            msg.rectTransform.Place(Vector2.zero, Vector2.one, new Vector2(0, 90), Vector2.zero);
            var row = SidUI.HStack(body, 16, 0, TextAnchor.MiddleRight); row.Place(new Vector2(0, 0), new Vector2(1, 0), Vector2.zero, new Vector2(0, 70));
            SidUI.Button(row, button, SidWindows.CloseTop, SidUI.Style.Primary, 24, 260, 62);
            SidAudio.Play("ui_open", 0.5f, true);
        }

        // ------------------------------------------------------------ offline memory
        static string CachePath => Path.Combine(SidSave.Dir, "sidney_restriction.json");

        static void Remember(Restriction r)
        {
            try
            {
                if (r == null || !Active(r)) { if (File.Exists(CachePath)) { var old = JsonUtility.FromJson<Cached>(File.ReadAllText(CachePath)); if (old == null || old.uid == SidLiveLink.Uid) File.Delete(CachePath); } return; }
                File.WriteAllText(CachePath, JsonUtility.ToJson(new Cached { uid = r.uid, id = r.id, kind = r.kind, reason = r.reason, until = r.until, permanent = r.permanent }));
            }
            catch (Exception e) { Debug.LogWarning("moderation: couldn't remember the restriction (" + e.Message + ")"); }
        }

        /// <summary>The restriction last seen for this account (offline play respects it until it ends on this PC's clock).</summary>
        static Restriction Recall(string uid)
        {
            try
            {
                if (string.IsNullOrEmpty(uid) || !File.Exists(CachePath)) return null;
                var c = JsonUtility.FromJson<Cached>(File.ReadAllText(CachePath));
                if (c == null || c.uid != uid) return null;
                var r = new Restriction { id = c.id, kind = c.kind, reason = c.reason, uid = c.uid, until = c.until, permanent = c.permanent };
                return Active(r) ? r : null;
            }
            catch { return null; }
        }

        void Update()
        {
            // signed out, or another account: forget the last one's restriction (Recall brings back a remembered one)
            if (current != null && current.uid != SidAccount.Uid) { current = null; enforcedFor = null; handled.Clear(); }
        }
    }
}
