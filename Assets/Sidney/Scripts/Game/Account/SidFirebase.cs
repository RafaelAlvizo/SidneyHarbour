using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using UnityEngine;
using UnityEngine.Networking;

namespace SidneyHarbor.Game
{
    /// <summary>Firebase over plain REST (UnityWebRequest, no SDK to install): Authentication with email and password
    /// (Identity Toolkit + Secure Token APIs) and the Realtime Database.  The web config is read from
    /// Resources/Account/firebase.json, which the editor writes from the git-ignored env.local.txt (SidneyFirebaseConfig);
    /// the editor reads env.local.txt directly when present.  Everything Sidney Harbour stores lives under <see cref="Root"/>,
    /// beside whatever else the Firebase project holds.  See Docs/ACCOUNTS.md.</summary>
    public static class SidFirebase
    {
        /// <summary>The web config.  authEmulator / databaseNamespace are only set by a development config (the Firebase
        /// emulators, see -sidneyFirebaseConfig); released builds talk to the real project.</summary>
        [Serializable] public class Config { public string apiKey = "", authDomain = "", databaseURL = "", projectId = "", storageBucket = "", authEmulator = "", databaseNamespace = "", functionsEmulator = "", storageEmulator = ""; }

        /// <summary>The database branch the game owns (its rules are in Docs/firebase/database.rules.json).</summary>
        public const string Root = "sidneyHarbor";
        const int TimeoutSeconds = 20;

        static Config cfg; static bool loaded;
        public static Config Cfg { get { Load(); return cfg; } }
        public static bool Configured => Cfg != null;
        /// <summary>Why there is no config (null when there is one).</summary>
        public static string ConfigProblem { get; private set; }

        /// <summary>Talking to the local Firebase emulators (development and the admin integration tests).</summary>
        public static bool Emulated => Cfg != null && !string.IsNullOrEmpty(Cfg.authEmulator);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { cfg = null; loaded = false; ConfigProblem = null; SimulateOffline = false; serverOffset = 0; serverOffsetQuality = 0; }

        static void Load()
        {
            if (loaded) return;
            loaded = true;
            string text = null, from = null;
            // development: -sidneyFirebaseConfig path\to\emulator.json points the game at the local emulators instead
            var args = Environment.GetCommandLineArgs();
            int at = Array.FindIndex(args, a => string.Equals(a, "-sidneyFirebaseConfig", StringComparison.OrdinalIgnoreCase));
            if (at >= 0 && at + 1 < args.Length && System.IO.File.Exists(args[at + 1])) { text = System.IO.File.ReadAllText(args[at + 1]); from = args[at + 1]; }
#if UNITY_EDITOR
            if (text == null)
            {
                string env = System.IO.Path.GetFullPath(System.IO.Path.Combine(Application.dataPath, "..", "env.local.txt"));
                if (System.IO.File.Exists(env)) { text = System.IO.File.ReadAllText(env); from = "env.local.txt"; }
            }
#endif
            var asset = text == null ? Resources.Load<TextAsset>("Account/firebase") : null;
            if (asset) { text = asset.text; from = "Resources/Account/firebase.json"; }
            if (text == null) { ConfigProblem = "This build has no Firebase config (Resources/Account/firebase.json). See Docs/ACCOUNTS.md."; return; }
            var c = Parse(text);
            var problem = ConfigError(c);
            if (problem != null) { ConfigProblem = "The Firebase config in " + from + " " + problem; return; }
            c.databaseURL = c.databaseURL.TrimEnd('/');
            cfg = c;
        }

        /// <summary>Reads the fields of a Firebase web config from JSON or from the JavaScript snippet the console
        /// shows (<c>apiKey: "..."</c>).  Shared with the editor tool that writes the Resources copy.</summary>
        public static Config Parse(string text)
        {
            string F(string name) { var m = Regex.Match(text ?? "", "\"?" + name + "\"?\\s*[:=]\\s*\"([^\"]*)\""); return m.Success ? m.Groups[1].Value.Trim() : ""; }
            return new Config { apiKey = F("apiKey"), authDomain = F("authDomain"), databaseURL = F("databaseURL"), projectId = F("projectId"), storageBucket = F("storageBucket"), authEmulator = F("authEmulator").TrimEnd('/'), databaseNamespace = F("databaseNamespace"), functionsEmulator = F("functionsEmulator").TrimEnd('/'), storageEmulator = F("storageEmulator").TrimEnd('/') };
        }

        /// <summary>Describes a config problem before the game tries to sign in.</summary>
        public static string ConfigError(Config config)
        {
            if (string.IsNullOrEmpty(config.apiKey)) return "is missing its apiKey.";
            if (string.IsNullOrEmpty(config.databaseURL)) return "is missing its databaseURL.";

            bool emulated = !string.IsNullOrEmpty(config.authEmulator);
            if (Uri.TryCreate(config.databaseURL, UriKind.Absolute, out var url) && !string.IsNullOrEmpty(url.Host)
                && string.IsNullOrEmpty(url.UserInfo) && string.IsNullOrEmpty(url.Query) && string.IsNullOrEmpty(url.Fragment))
            {
                if (emulated && (url.Scheme == Uri.UriSchemeHttp || url.Scheme == Uri.UriSchemeHttps)) return null;
                if (url.Scheme == Uri.UriSchemeHttps && url.AbsolutePath == "/" &&
                    (url.Host.EndsWith(".firebaseio.com", StringComparison.OrdinalIgnoreCase) ||
                     url.Host.EndsWith(".firebasedatabase.app", StringComparison.OrdinalIgnoreCase))) return null;
            }
            return emulated ? "has an invalid Realtime Database emulator URL (databaseURL)."
                : "has an invalid databaseURL. Use the HTTPS URL from Firebase Console > Realtime Database.";
        }

        // ------------------------------------------------------------ replies
        /// <summary>One HTTP exchange.  <see cref="error"/> is null on success, otherwise the Firebase code
        /// (EMAIL_EXISTS, INVALID_LOGIN_CREDENTIALS...), PERMISSION_DENIED (database rules), NETWORK or HTTP_n.</summary>
        public class Reply
        {
            public long status;
            public string text = "", error, message = "";
            public bool Ok => error == null;
            public bool Network => error == "NETWORK" || status >= 500;
            object value; bool parsed;
            /// <summary>The parsed body (Dictionary / List / string / double / bool, or null for JSON null).</summary>
            public object Value { get { if (!parsed) { parsed = true; try { value = string.IsNullOrEmpty(text) ? null : SidneyJson.Parse(text); } catch { value = null; } } return value; } }
            public Dictionary<string, object> Json => Value as Dictionary<string, object>;
        }

        /// <summary>Account test only: every request fails as if the computer were offline.</summary>
        internal static bool SimulateOffline;

        static IEnumerator Send(string method, string url, string body, string contentType, Action<Reply> done, string bearer = null)
        {
            if (SimulateOffline) { yield return null; done(new Reply { error = "NETWORK", message = "simulated offline" }); yield break; }
            using (var req = new UnityWebRequest(url, method))
            {
                if (body != null) { req.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(body)); req.SetRequestHeader("Content-Type", contentType); }
                if (bearer != null) req.SetRequestHeader("Authorization", "Bearer " + bearer);
                req.downloadHandler = new DownloadHandlerBuffer();
                req.timeout = TimeoutSeconds;
                yield return req.SendWebRequest();
                var r = new Reply { status = req.responseCode, text = req.downloadHandler != null ? req.downloadHandler.text ?? "" : "" };
                NoteDateHeader(req.GetResponseHeader("Date"));
                if (req.result == UnityWebRequest.Result.ConnectionError || req.result == UnityWebRequest.Result.DataProcessingError || r.status == 0)
                { r.error = "NETWORK"; r.message = req.error ?? ""; }
                else if (r.status < 200 || r.status >= 300) ReadError(r);
                done(r);
            }
        }

        static void ReadError(Reply r)
        {
            var j = r.Json;
            object e = null; j?.TryGetValue("error", out e);
            if (e is Dictionary<string, object> d) r.message = d.S("message");      // Auth: {"error":{"code":400,"message":"EMAIL_EXISTS"}}
            else if (e is string s) r.message = s;                                   // Database: {"error":"Permission denied"}
            var code = Regex.Match(r.message, "^[A-Z][A-Z_]+");
            if (code.Success && code.Value.Length > 3) r.error = code.Value;          // "WEAK_PASSWORD : Password should be..."
            else if (r.status == 401 || r.message.IndexOf("Permission denied", StringComparison.OrdinalIgnoreCase) >= 0) r.error = "PERMISSION_DENIED";
            else if (r.message.IndexOf("API key", StringComparison.OrdinalIgnoreCase) >= 0) r.error = "API_KEY_INVALID";
            else r.error = "HTTP_" + r.status;
        }

        // ------------------------------------------------------------ Authentication
        /// <summary>POST identitytoolkit accounts:<paramref name="op"/> (signUp, signInWithPassword, lookup, update,
        /// sendOobCode, delete).</summary>
        public static IEnumerator Auth(string op, Dictionary<string, object> body, Action<Reply> done)
        {
            if (!Configured) { done(new Reply { error = "NOT_CONFIGURED", message = ConfigProblem }); yield break; }
            yield return Send("POST", AuthBase("identitytoolkit.googleapis.com") + "/v1/accounts:" + op + "?key=" + Uri.EscapeDataString(Cfg.apiKey), Json(body), "application/json", done);
        }
        /// <summary>A Google auth endpoint, or the Auth emulator's copy of it (http://host:port/&lt;service&gt;).</summary>
        static string AuthBase(string service) => Emulated ? Cfg.authEmulator + "/" + service : "https://" + service;

        /// <summary>A fresh ID token for a refresh token (the reply has id_token, refresh_token, user_id, expires_in).</summary>
        public static IEnumerator Refresh(string refreshToken, Action<Reply> done)
        {
            if (!Configured) { done(new Reply { error = "NOT_CONFIGURED", message = ConfigProblem }); yield break; }
            yield return Send("POST", AuthBase("securetoken.googleapis.com") + "/v1/token?key=" + Uri.EscapeDataString(Cfg.apiKey),
                "grant_type=refresh_token&refresh_token=" + Uri.EscapeDataString(refreshToken ?? ""), "application/x-www-form-urlencoded", done);
        }

        // ------------------------------------------------------------ Realtime Database
        /// <summary>GET / PUT / PATCH / DELETE <see cref="Root"/>/<paramref name="path"/>.json.  Build paths from
        /// <see cref="Seg"/>-escaped segments; a PATCH on "" writes several paths at once, atomically.</summary>
        public static IEnumerator Db(string method, string path, string idToken, object body, Action<Reply> done) => Db(method, path, idToken, body, null, done);
        /// <summary>The same with query parameters (e.g. orderBy / startAt / limitToFirst), values already JSON-quoted
        /// where the database expects it; they are URL-escaped here.</summary>
        public static IEnumerator Db(string method, string path, string idToken, object body, IDictionary<string, string> query, Action<Reply> done)
        {
            if (!Configured) { done(new Reply { error = "NOT_CONFIGURED", message = ConfigProblem }); yield break; }
            yield return Send(method, DbUrl(path, idToken, query), body == null ? null : Json(body), "application/json", done);
        }
        /// <summary>The REST address of <see cref="Root"/>/<paramref name="path"/> (also for streaming, SidDbWatch).</summary>
        public static string DbUrl(string path, string idToken, IDictionary<string, string> query = null)
        {
            var q = new List<string>();
            if (!string.IsNullOrEmpty(idToken)) q.Add("auth=" + Uri.EscapeDataString(idToken));
            if (!string.IsNullOrEmpty(Cfg.databaseNamespace)) q.Add("ns=" + Uri.EscapeDataString(Cfg.databaseNamespace));
            if (query != null) foreach (var kv in query) q.Add(Uri.EscapeDataString(kv.Key) + "=" + Uri.EscapeDataString(kv.Value));
            return Cfg.databaseURL + "/" + Root + (string.IsNullOrEmpty(path) ? "" : "/" + path) + ".json" + (q.Count > 0 ? "?" + string.Join("&", q) : "");
        }

        // ------------------------------------------------------------ Cloud Functions (the Harbour Office's callables)
        /// <summary>The region SidneyAdmin's Cloud Functions run in (functions/src/index.ts).</summary>
        public const string FunctionsRegion = "us-central1";

        /// <summary>Call one of the Harbour Office's callable Cloud Functions as the signed-in account (admin chat
        /// commands use weatherControl).  The reply's Json holds "result"; a refusal comes back with the server's own
        /// message in <see cref="Reply.message"/>.  A development config's functionsEmulator points it at the emulator.</summary>
        public static IEnumerator Call(string name, Dictionary<string, object> data, string idToken, Action<Reply> done)
        {
            if (!Configured) { done(new Reply { error = "NOT_CONFIGURED", message = ConfigProblem }); yield break; }
            if (string.IsNullOrEmpty(Cfg.projectId)) { done(new Reply { error = "NOT_CONFIGURED", message = "The Firebase config has no projectId, so the Harbour Office server can't be found." }); yield break; }
            yield return Send("POST", FunctionUrl(name), Json(new Dictionary<string, object> { { "data", data } }), "application/json", done, idToken);
        }
        public static string FunctionUrl(string name) => !string.IsNullOrEmpty(Cfg.functionsEmulator)
            ? Cfg.functionsEmulator + "/" + Cfg.projectId + "/" + FunctionsRegion + "/" + name
            : "https://" + FunctionsRegion + "-" + Cfg.projectId + ".cloudfunctions.net/" + name;

        // ------------------------------------------------------------ the server's clock
        // Bans, timeouts, the radio's start time and announcements all use the server's clock (ms since 1970).  The
        // best estimate comes from a write whose server timestamp we read back (NoteServerTime, half the round trip
        // either side); every reply's Date header gives a rougher one (to the second) until then.
        static long serverOffset; static int serverOffsetQuality;
        /// <summary>The server's clock now, in ms since 1970 (this PC's clock corrected by the last measurement).</summary>
        public static long ServerNow => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() + serverOffset;
        public static bool ServerClockKnown => serverOffsetQuality > 0;
        /// <summary>A server timestamp written between <paramref name="sentAt"/> and <paramref name="receivedAt"/> (local ms).</summary>
        public static void NoteServerTime(long serverMs, long sentAt, long receivedAt)
        {
            if (serverMs <= 0 || receivedAt < sentAt || receivedAt - sentAt > 10000) return;
            serverOffset = serverMs - (sentAt + receivedAt) / 2; serverOffsetQuality = 2;
        }
        static void NoteDateHeader(string date)
        {
            if (serverOffsetQuality >= 2 || string.IsNullOrEmpty(date)) return;
            if (DateTimeOffset.TryParse(date, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var d))
            { serverOffset = d.ToUnixTimeMilliseconds() + 500 - DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(); serverOffsetQuality = 1; }
        }
        public static long LocalNow => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        /// <summary>One escaped path segment (nametag keys contain spaces and commas).</summary>
        public static string Seg(string s) => Uri.EscapeDataString(s ?? "");
        /// <summary>{".sv": "timestamp"}: the server writes its own clock (ms since 1970).</summary>
        public static Dictionary<string, object> ServerTime => new Dictionary<string, object> { { ".sv", "timestamp" } };

        // ------------------------------------------------------------ messages
        public const string RulesMissing = "The Sidney Harbour account server isn't set up yet (database rules missing). See Docs/ACCOUNTS.md.";

        /// <summary>What to tell the player about a failed reply.</summary>
        public static string Friendly(Reply r)
        {
            switch (r.error)
            {
                case null: return null;
                case "NETWORK": return "Can't reach the Sidney Harbour servers. Check your internet connection and try again.";
                case "NOT_CONFIGURED": return ConfigProblem;
                case "EMAIL_EXISTS": return "There's already an account with that email. Try signing in instead.";
                case "INVALID_EMAIL": case "MISSING_EMAIL": return "That doesn't look like an email address.";
                case "WEAK_PASSWORD": return "Choose a stronger password (at least 6 characters).";
                case "PASSWORD_DOES_NOT_MEET_REQUIREMENTS": return "That password doesn't meet the requirements: " + r.message.Replace("PASSWORD_DOES_NOT_MEET_REQUIREMENTS", "").Trim(' ', ':');
                case "MISSING_PASSWORD": return "Type your password.";
                case "INVALID_LOGIN_CREDENTIALS": case "INVALID_PASSWORD": case "EMAIL_NOT_FOUND": return "That email and password don't match. Check them and try again.";
                case "USER_DISABLED": return "This account has been suspended by the Sidney Harbour team, so it can't sign in right now.";
                case "TOO_MANY_ATTEMPTS_TRY_LATER": return "Too many tries. Wait a few minutes, then try again.";
                case "OPERATION_NOT_ALLOWED": case "PASSWORD_LOGIN_DISABLED": return "Email sign-in is switched off in the game's Firebase project (Authentication → Sign-in method).";
                case "CREDENTIAL_TOO_OLD_LOGIN_AGAIN": return "For your safety, type your password again.";
                case "TOKEN_EXPIRED": case "INVALID_REFRESH_TOKEN": case "INVALID_ID_TOKEN": case "USER_NOT_FOUND": return "Your session has ended. Please sign in again.";
                case "PERMISSION_DENIED": return SidModeration.BlockedMessage ?? RulesMissing;      // a ban or timeout also refuses writes
                case "API_KEY_INVALID": return "This build's Firebase key isn't valid. See Docs/ACCOUNTS.md.";
                default: return "Something went wrong (" + r.error + "). Please try again.";
            }
        }

        /// <summary>The session can't be renewed: sign in again (as opposed to a network hiccup).</summary>
        public static bool SessionGone(Reply r) => r.error == "TOKEN_EXPIRED" || r.error == "INVALID_REFRESH_TOKEN" || r.error == "USER_NOT_FOUND"
            || r.error == "USER_DISABLED" || r.error == "INVALID_ID_TOKEN" || r.error == "INVALID_GRANT_TYPE" || r.error == "MISSING_REFRESH_TOKEN";

        // ------------------------------------------------------------ JSON out (the reader is SidneyJson)
        public static string Json(object v) { var sb = new StringBuilder(); Write(sb, v); return sb.ToString(); }
        static void Write(StringBuilder sb, object v)
        {
            switch (v)
            {
                case null: sb.Append("null"); break;
                case string s: Quote(sb, s); break;
                case bool b: sb.Append(b ? "true" : "false"); break;
                case IDictionary<string, object> d:
                {
                    sb.Append('{'); bool first = true;
                    foreach (var kv in d) { if (!first) sb.Append(','); first = false; Quote(sb, kv.Key); sb.Append(':'); Write(sb, kv.Value); }
                    sb.Append('}'); break;
                }
                case IFormattable f: sb.Append(f.ToString(null, CultureInfo.InvariantCulture)); break;
                case IEnumerable list:
                {
                    sb.Append('['); bool first = true;
                    foreach (var x in list) { if (!first) sb.Append(','); first = false; Write(sb, x); }
                    sb.Append(']'); break;
                }
                default: Quote(sb, v.ToString()); break;
            }
        }
        static void Quote(StringBuilder sb, string s)
        {
            sb.Append('"');
            foreach (char c in s)
            {
                switch (c)
                {
                    case '"': sb.Append("\\\""); break;
                    case '\\': sb.Append("\\\\"); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\t': sb.Append("\\t"); break;
                    default: if (c < ' ') sb.Append("\\u").Append(((int)c).ToString("x4")); else sb.Append(c); break;
                }
            }
            sb.Append('"');
        }
    }
}
