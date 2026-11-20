using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Networking;
using D = System.Collections.Generic.Dictionary<string, object>;

namespace SidneyHarbor.Game
{
    /// <summary>The game's side of the Harbour Office (the admin website, SidneyAdmin):
    ///  - a <b>session</b> per running copy of the game: sidneyHarbor/sessions/&lt;sid&gt; with a heartbeat every 30 s
    ///    (server timestamps), where the player is, and what the radio and weather actually did here.  A session that
    ///    stops beating goes stale by itself, so a crash or a pulled cable never leaves anyone "online";
    ///  - <b>live settings</b> for everyone (sidneyHarbor/live: radio, weather override, announcement, maintenance), and
    ///    the player's own <b>control</b> node (control/&lt;uid&gt;: restriction and moderation commands), both streamed
    ///    (SidDbWatch) so changes arrive within a second or two.
    /// SidRadio, SidHarbourOffice (weather, announcements, maintenance) and SidModeration act on them.  Signed-in
    /// accounts only: automated runs and offline play skip all of it.  See SidneyAdmin/README.md.</summary>
    public class SidLiveLink : MonoBehaviour
    {
        public static SidLiveLink I;
        public const float HeartbeatSeconds = 30;
        /// <summary>This copy of the game's session id (new for every sign-in, and after a moderator ends a session).</summary>
        public static string SessionId { get; private set; }
        public static long SessionStartedAt { get; private set; }
        /// <summary>The link is up for this account (signed in, online, not an automated run).</summary>
        public static bool Running => I && I.uid != null;
        public static string Uid => I ? I.uid : null;
        /// <summary>The staff level of the signed-in account (0 = player); staff may play during maintenance.</summary>
        public static int StaffLevel { get; private set; }

        public static D Live => I && I.live != null ? I.live.Value as D : null;
        public static D Control => I && I.control != null ? I.control.Value as D : null;
        public static event Action LiveChanged, ControlChanged;
        /// <summary>The last heartbeat was accepted (for tests and the status line).</summary>
        public static bool HeartbeatOk { get; private set; }

        /// <summary>What each part reports in the heartbeat (radio, weather); set by those parts.</summary>
        internal static D RadioReport, WeatherReport;

        string uid;
        SidDbWatch live, control;
        bool beating, created, goodbyeSent;
        float nextBeat;
        string lastToken;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { I = null; SessionId = null; SessionStartedAt = 0; StaffLevel = 0; LiveChanged = ControlChanged = null; HeartbeatOk = false; RadioReport = WeatherReport = null; }

        /// <summary>Also called from SidGame.Start: a build can miss a new [RuntimeInitializeOnLoadMethod] in its generated
        /// list (it happened to the first Harbour Office build), so startup doesn't rely on that alone.</summary>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        internal static void Boot()
        {
            if (I) return;
            I = new GameObject("Sidney Live Link").AddComponent<SidLiveLink>();
            DontDestroyOnLoad(I.gameObject);
            I.gameObject.AddComponent<SidRadio>();
            I.gameObject.AddComponent<SidHarbourOffice>();
            I.gameObject.AddComponent<SidModeration>();
            I.gameObject.AddComponent<SidBankAccount>();      // the bank's daily bonus and transfers between players
        }

        static bool Ready => !SidAccount.Automated && SidFirebase.Configured && SidAccount.Current == SidAccount.Status.Ready && !SidAccount.Offline && !string.IsNullOrEmpty(SidAccount.Uid);

        void Update()
        {
            if (Ready && uid != SidAccount.Uid) Begin(SidAccount.Uid);
            else if (!Ready && uid != null && !SidAccount.Offline) End(true);
            else if (!Ready && uid != null && SidAccount.Offline) End(false);     // no network: the session simply goes stale
            if (uid == null) return;
            if (!beating && Time.unscaledTime >= nextBeat) StartCoroutine(Beat());
        }

        void Begin(string who)
        {
            if (uid != null) End(true);
            uid = who;
            NewSession();
            live = new SidDbWatch(this, "live", 10); live.Changed += () => Raise(LiveChanged);
            control = new SidDbWatch(this, "control/" + who, 15); control.Changed += () => Raise(ControlChanged);
            live.Start(); control.Start();
            StartCoroutine(ReadStaffLevel());
            SidOnline.Log("admin link: session " + SessionId + " for " + who);
        }

        void End(bool sayGoodbye)
        {
            if (sayGoodbye && created) StartCoroutine(Goodbye(SessionId));
            live?.Stop(); control?.Stop(); live = control = null;
            uid = null; SessionId = null; created = false; StaffLevel = 0; HeartbeatOk = false;
            Raise(LiveChanged); Raise(ControlChanged);
        }

        /// <summary>A fresh session id (sign-in, or the old one was revoked by a moderator).</summary>
        internal void NewSession()
        {
            SessionId = Guid.NewGuid().ToString("N");
            SessionStartedAt = 0; created = false; goodbyeSent = false;
            nextBeat = 0;
        }

        static void Raise(Action a) { try { a?.Invoke(); } catch (Exception e) { Debug.LogException(e); } }

        /// <summary>Send a heartbeat soon (state changed: entered town, radio started...), at most every 3 s.</summary>
        public static void Nudge() { if (I && I.uid != null) I.nextBeat = Mathf.Min(I.nextBeat, Time.unscaledTime + (I.beating ? 3 : 0.5f)); }

        /// <summary>The watched values are being refetched now (after a command, or for tests).</summary>
        public static IEnumerator RefreshAll()
        {
            if (!I || I.uid == null) yield break;
            if (I.live != null) yield return I.live.Refresh();
            if (I.control != null) yield return I.control.Refresh();
        }

        /// <summary>Read the account's staff level again (a role granted or removed while playing; chat commands ask).</summary>
        public static IEnumerator RefreshStaffLevel()
        {
            if (I && I.uid != null) yield return I.ReadStaffLevel();
        }

        IEnumerator ReadStaffLevel()
        {
            string token = null;
            yield return SidAccount.Token((t, e) => token = t);
            if (token == null || uid == null) yield break;
            SidFirebase.Reply r = null;
            yield return SidFirebase.Db("GET", "admin/roles/" + SidFirebase.Seg(uid) + "/level", token, null, x => r = x);
            StaffLevel = r != null && r.Ok && r.Value is double d ? (int)d : 0;
        }

        // ------------------------------------------------------------ heartbeat
        /// <summary>Where the player is and what the game is doing, as the admin site shows it.</summary>
        static string State()
        {
            if (SidModeration.Blocked) return "restricted";
            if (SidHarbourOffice.MaintenanceBlocks) return "maintenance";
            var g = SidGame.I;
            return g && g.Started ? "playing" : "title";
        }

        static string Where(out string code, out bool host)
        {
            code = ""; host = false;
            // while the town passes to a new host the network is briefly down, but the player is still in that town
            if (SidOnline.InSession || SidOnline.Migrating)
            {
                host = SidOnline.IsHost;
                if (SidOnline.Kind == SidOnline.Link.Relay) code = SidOnline.Code ?? "";
                // the Harbour Office counts towns by code and kind; who hosts stays a separate field players never see
                return SidOnline.Town == SidOnline.Access.Public ? "In a public town" : SidOnline.Kind == SidOnline.Link.Relay ? "In a private town" : "In a same-network town";
            }
            var g = SidGame.I;
            if (!(g && g.Started)) return "On the title screen";
            if (SidRoom.Current || (SidPlayer.I && SidPlayer.I.InInterior)) return "Playing alone, indoors";
            return "Playing alone in their own town";
        }

        static string Clip(string s, int n) => string.IsNullOrEmpty(s) ? "" : s.Length <= n ? s : s.Substring(0, n);

        IEnumerator Beat()
        {
            beating = true;
            string token = null;
            yield return SidAccount.Token((t, e) => token = t);
            string sid = SessionId;
            if (token == null || sid == null || uid == null) { beating = false; nextBeat = Time.unscaledTime + 10; yield break; }
            lastToken = token;
            var where = Where(out var code, out var host);
            var body = new D
            {
                { "at", SidFirebase.ServerTime }, { "where", Clip(where, 60) }, { "code", Clip(code, 16) }, { "host", host },
                { "state", State() }, { "online", true }, { "name", Clip(SidAccount.Nametag, 20) },
            };
            if (RadioReport != null) body["radio"] = new D(RadioReport) { { "at", SidFirebase.ServerTime } };
            if (WeatherReport != null) body["weather"] = new D(WeatherReport) { { "at", SidFirebase.ServerTime } };
            bool first = !created;
            if (first) { body["uid"] = uid; body["startedAt"] = SidFirebase.ServerTime; body["build"] = Clip(SidMenu.Version + " / " + SidOnline.Protocol, 40); }
            long sent = SidFirebase.LocalNow;
            SidFirebase.Reply r = null;
            yield return SidFirebase.Db(first ? "PUT" : "PATCH", "sessions/" + sid, token, body, x => r = x);
            long got = SidFirebase.LocalNow;
            if (sid != SessionId) { beating = false; yield break; }                // a new session began meanwhile
            if (r != null && r.Ok)
            {
                HeartbeatOk = true; created = true;
                var j = r.Json;
                if (j != null && j.TryGetValue("at", out var at) && at is double ms) SidFirebase.NoteServerTime((long)ms, sent, got);
                if (first && j != null && j.TryGetValue("startedAt", out var st) && st is double sms) SessionStartedAt = (long)sms;
                nextBeat = Time.unscaledTime + HeartbeatSeconds;
            }
            else if (r != null && r.error == "PERMISSION_DENIED" && created)
            {
                // the session was revoked (a kick, a ban or a timeout): find out why, then carry on as a new session
                HeartbeatOk = false;
                SidFirebase.Reply why = null;
                yield return SidFirebase.Db("GET", "sessions/" + sid + "/revoked", token, null, x => why = x);
                var reason = why != null && why.Json != null ? why.Json.S("reason") : "";
                SidModeration.SessionRevoked(reason);
                NewSession();
            }
            else { HeartbeatOk = false; nextBeat = Time.unscaledTime + 15; }
            beating = false;
        }

        IEnumerator Goodbye(string sid)
        {
            if (string.IsNullOrEmpty(sid) || goodbyeSent) yield break;
            goodbyeSent = true;
            string token = lastToken;
            if (token == null) yield break;
            yield return SidFirebase.Db("PATCH", "sessions/" + sid, token, new D { { "online", false }, { "state", "leaving" }, { "at", SidFirebase.ServerTime } }, x => { });
        }

        // the game is closing: a last write that says this session has ended (best effort, at most 1.5 s), like SidFriends
        void OnApplicationQuit()
        {
            if (uid == null || !created || string.IsNullOrEmpty(lastToken) || !SidFirebase.Configured) return;
            try
            {
                var body = SidFirebase.Json(new D { { "online", false }, { "state", "leaving" }, { "at", SidFirebase.ServerTime } });
                using (var req = new UnityWebRequest(SidFirebase.DbUrl("sessions/" + SessionId, lastToken), "PATCH"))
                {
                    req.uploadHandler = new UploadHandlerRaw(System.Text.Encoding.UTF8.GetBytes(body));
                    req.SetRequestHeader("Content-Type", "application/json");
                    req.downloadHandler = new DownloadHandlerBuffer();
                    req.timeout = 2;
                    var op = req.SendWebRequest();
                    var until = DateTime.UtcNow.AddMilliseconds(1500);
                    while (!op.isDone && DateTime.UtcNow < until) System.Threading.Thread.Sleep(10);
                }
            }
            catch (Exception e) { Debug.LogWarning("admin link: goodbye not sent (" + e.Message + ")"); }
        }

        // ------------------------------------------------------------ helpers for the parts
        /// <summary>Acknowledge a moderation command (control/&lt;uid&gt;/acks/&lt;cmd&gt;/&lt;sid&gt;) for the session it reached
        /// (<paramref name="sid"/>; a revoked session still counts as ours, so a kick can confirm itself).</summary>
        internal static void Ack(string cmd, string status, string detail, string sid)
        {
            if (!I || I.uid == null || string.IsNullOrEmpty(cmd)) return;
            I.StartCoroutine(I.AckRoutine(I.uid, sid ?? SessionId, cmd, status, detail));
        }
        IEnumerator AckRoutine(string who, string sid, string cmd, string status, string detail)
        {
            string token = null;
            yield return SidAccount.Token((t, e) => token = t);
            if (token == null) yield break;
            // a session that was just revoked can still acknowledge with its own id: the rule only checks it is ours
            var body = new D { { "status", status }, { "detail", Clip(detail ?? "", 200) }, { "at", SidFirebase.ServerTime } };
            SidFirebase.Reply r = null;
            yield return SidFirebase.Db("PUT", "control/" + SidFirebase.Seg(who) + "/acks/" + SidFirebase.Seg(cmd) + "/" + sid, token, body, x => r = x);
            if (r == null || !r.Ok) Debug.LogWarning("admin link: acknowledgement " + cmd + " " + status + " not stored (" + r?.error + ")");
        }

        /// <summary>A join ticket for an online town (SidOnline): proves to the host which account is knocking.  The
        /// database refuses it while the account is banned, timed out or the session revoked, and during maintenance.
        /// done(ticketId, null) or done(null, why).</summary>
        internal static IEnumerator JoinTicket(Action<string, string> done)
        {
            if (!I || I.uid == null || !I.created) { done(null, null); yield break; }        // no link (automated run, offline): no ticket
            string token = null;
            yield return SidAccount.Token((t, e) => token = t);
            if (token == null) { done(null, null); yield break; }
            var tid = Guid.NewGuid().ToString("N");
            SidFirebase.Reply r = null;
            yield return SidFirebase.Db("PUT", "joinTickets/" + tid, token, new D { { "uid", I.uid }, { "sid", SessionId }, { "name", Clip(SidAccount.Nametag, 20) }, { "at", SidFirebase.ServerTime } }, x => r = x);
            if (r != null && r.Ok) done(tid, null);
            else if (r != null && r.error == "PERMISSION_DENIED") done(null, SidModeration.BlockedMessage ?? (SidHarbourOffice.MaintenanceOn ? SidHarbourOffice.MaintenanceText : "Your account can't join online towns right now."));
            else done(null, null);                                                   // network trouble: join without one (hosts decide)
        }

        /// <summary>Host side: check a visitor's ticket (and use it up), then their session.  done(uid, sid, null) or done(null, null, why).</summary>
        internal static IEnumerator VerifyTicket(string tid, Action<string, string, string> done)
        {
            string token = null;
            yield return SidAccount.Token((t, e) => token = t);
            if (token == null) { done(null, null, "offline"); yield break; }
            SidFirebase.Reply r = null;
            yield return SidFirebase.Db("GET", "joinTickets/" + SidFirebase.Seg(tid), token, null, x => r = x);
            if (r == null || r.Network) { done(null, null, "offline"); yield break; }
            var j = r.Json;
            if (!r.Ok || j == null) { done(null, null, "That join ticket isn't valid any more. Try joining again."); yield break; }
            string who = j.S("uid"), sid = j.S("sid");
            yield return SidFirebase.Db("DELETE", "joinTickets/" + SidFirebase.Seg(tid), token, null, x => { });      // single use
            SidFirebase.Reply s = null;
            yield return SidFirebase.Db("GET", "sessions/" + SidFirebase.Seg(sid), token, null, x => s = x);
            var sj = s != null && s.Ok ? s.Json : null;
            if (sj == null || sj.S("uid") != who) { done(null, null, "Couldn't confirm who you are. Try joining again."); yield break; }
            if (sj.ContainsKey("revoked")) { done(null, null, "A moderator ended your game session."); yield break; }
            done(who, sid, null);
        }

        /// <summary>Host side, after a host change: is <paramref name="sid"/> a live, unrevoked session that says it is in the
        /// town with <paramref name="townCode"/>?  done(uid, null), or done(null, why) ("offline" when unreachable).</summary>
        internal static IEnumerator VerifyMember(string sid, string townCode, Action<string, string> done)
        {
            string token = null;
            yield return SidAccount.Token((t, e) => token = t);
            if (token == null) { done(null, "offline"); yield break; }
            SidFirebase.Reply r = null;
            yield return SidFirebase.Db("GET", "sessions/" + SidFirebase.Seg(sid), token, null, x => r = x);
            if (r == null || r.Network) { done(null, "offline"); yield break; }
            var j = r.Ok ? r.Json : null;
            bool fresh = j != null && j.TryGetValue("at", out var at) && at is double ms && SidFirebase.ServerNow - ms < 120000;
            if (j == null || j.ContainsKey("revoked") || !fresh || j.S("code") != townCode || j.S("uid") == "") { done(null, "Couldn't confirm you were in this town. Try joining again."); yield break; }
            done(j.S("uid"), null);
        }

        /// <summary>Host side: has a moderator revoked this visitor's session since they arrived?</summary>
        internal static IEnumerator SessionRevokedCheck(string sid, Action<bool> done)
        {
            string token = null;
            yield return SidAccount.Token((t, e) => token = t);
            if (token == null) { done(false); yield break; }
            SidFirebase.Reply r = null;
            yield return SidFirebase.Db("GET", "sessions/" + SidFirebase.Seg(sid) + "/revoked", token, null, x => r = x);
            done(r != null && r.Ok && r.Value != null);
        }
    }
}
