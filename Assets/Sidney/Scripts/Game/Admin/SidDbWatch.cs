using System;
using System.Collections;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.Networking;

namespace SidneyHarbor.Game
{
    /// <summary>Keeps one Realtime Database location up to date over REST streaming (Server-Sent Events: the database
    /// pushes every change, and a keep-alive every 30 s), with polling as the fallback when a stream can't be held open.
    /// One open connection per watched location; nothing is downloaded while nothing changes.  The signed-in account's
    /// ID token is renewed through SidAccount.Token; the stream reconnects when the database says it ran out
    /// (auth_revoked).  Used by SidLiveLink for sidneyHarbor/live and the player's own control/&lt;uid&gt;.</summary>
    public sealed class SidDbWatch
    {
        public readonly string Path;
        /// <summary>The location's current value (Dictionary / List / string / double / bool, or null).</summary>
        public object Value { get; private set; }
        public bool Loaded { get; private set; }
        public bool Streaming { get; private set; }
        /// <summary>Why the last attempt failed ("" while fine), for logs and tests.</summary>
        public string Problem { get; private set; } = "";
        /// <summary>The value changed (also raised once when it first loads).</summary>
        public event Action Changed;

        readonly MonoBehaviour host;
        readonly float pollSeconds;
        bool stopped;
        int streamFailures;
        float streamRetryAt;
        Coroutine loop;

        public SidDbWatch(MonoBehaviour host, string path, float pollSeconds = 15)
        {
            this.host = host; Path = path; this.pollSeconds = pollSeconds;
        }

        public void Start() { stopped = false; if (loop == null) loop = host.StartCoroutine(Run()); }
        public void Stop()
        {
            stopped = true;
            if (loop != null && host) host.StopCoroutine(loop);
            loop = null; active?.Abort(); active = null; Streaming = false;
        }

        /// <summary>Read the location now (after one of our own writes, or when a caller can't wait for the stream).</summary>
        public IEnumerator Refresh()
        {
            string token = null;
            yield return SidAccount.Token((t, e) => token = t);
            if (token == null) yield break;
            SidFirebase.Reply r = null;
            yield return SidFirebase.Db("GET", Path, token, null, x => r = x);
            if (r != null && r.Ok) Set(r.Value);
        }

        UnityWebRequest active;

        IEnumerator Run()
        {
            while (!stopped)
            {
                string token = null, why = null;
                yield return SidAccount.Token((t, e) => { token = t; why = e; });
                if (stopped) yield break;
                if (token == null) { Problem = why ?? "no token"; yield return new WaitForSecondsRealtime(10); continue; }
                bool tryStream = streamFailures < 3 || Time.unscaledTime >= streamRetryAt;
                if (tryStream)
                {
                    bool ok = false;
                    yield return Stream(token, opened => ok = opened);
                    if (stopped) yield break;
                    if (ok) { streamFailures = 0; continue; }          // a stream that ran and ended (token expiry, server close): reconnect
                    if (++streamFailures >= 3) { streamRetryAt = Time.unscaledTime + 300; Debug.Log("admin link: streaming " + Path + " isn't working (" + Problem + "), polling instead"); }
                    yield return new WaitForSecondsRealtime(Mathf.Min(30, 2 * streamFailures));
                    continue;
                }
                // polling fallback
                SidFirebase.Reply r = null;
                yield return SidFirebase.Db("GET", Path, token, null, x => r = x);
                if (r != null && r.Ok) { Problem = ""; Set(r.Value); } else Problem = r?.error ?? "no reply";
                yield return new WaitForSecondsRealtime(pollSeconds);
            }
        }

        /// <summary>Hold one event stream open until it ends.  opened(true) once the server answered with events.</summary>
        IEnumerator Stream(string token, Action<bool> opened)
        {
            var events = new EventReader(this);
            using (var req = new UnityWebRequest(SidFirebase.DbUrl(Path, token), "GET"))
            {
                req.downloadHandler = events;
                req.SetRequestHeader("Accept", "text/event-stream");
                req.timeout = 0;                          // a stream stays open: no overall timeout
                active = req;
                var op = req.SendWebRequest();
                float lastData = Time.unscaledTime;
                long seen = 0;
                while (!op.isDone && !stopped)
                {
                    if (events.Received != seen) { seen = events.Received; lastData = Time.unscaledTime; }
                    if (events.Gotten) Streaming = true;
                    // the database sends a keep-alive every 30 s; silence for much longer means the connection is gone
                    if (Time.unscaledTime - lastData > 75) { Problem = "stream went quiet"; req.Abort(); break; }
                    if (events.Ended) { req.Abort(); break; }
                    yield return null;
                }
                active = null;
                Streaming = false;
                if (!events.Gotten) Problem = req.responseCode == 401 || events.Cancelled ? "PERMISSION_DENIED" : req.error ?? ("HTTP " + req.responseCode);
                else if (events.Cancelled) Problem = "PERMISSION_DENIED";
                opened(events.Gotten && !events.Cancelled);
                if (events.Cancelled) yield return new WaitForSecondsRealtime(60);    // the rules refused: don't hammer them
            }
        }

        void Set(object v)
        {
            bool first = !Loaded;
            string before = Loaded ? SidFirebase.Json(Value) : null;
            Value = v; Loaded = true;
            if (first || SidFirebase.Json(v) != before) Raise();
        }

        void Raise() { try { Changed?.Invoke(); } catch (Exception e) { Debug.LogException(e); } }

        // ------------------------------------------------------------ server-sent events
        /// <summary>Parses "event: put\ndata: {...}\n\n" blocks as they arrive and applies them to the value.</summary>
        sealed class EventReader : DownloadHandlerScript
        {
            readonly SidDbWatch owner;
            readonly Decoder utf8 = Encoding.UTF8.GetDecoder();
            readonly StringBuilder pending = new StringBuilder();
            char[] chars = new char[4096];
            public long Received;
            public bool Gotten, Cancelled, Ended;

            public EventReader(SidDbWatch owner) : base(new byte[8192]) { this.owner = owner; }

            protected override bool ReceiveData(byte[] data, int length)
            {
                if (data == null || length <= 0) return true;
                Received += length;
                if (chars.Length < length * 2) chars = new char[length * 2];
                int n = utf8.GetChars(data, 0, length, chars, 0);
                pending.Append(chars, 0, n);
                for (int cut; (cut = IndexOfBlankLine(pending)) >= 0;)
                {
                    var block = pending.ToString(0, cut);
                    pending.Remove(0, cut + 2);
                    Handle(block.Replace("\r", ""));
                }
                return true;
            }

            static int IndexOfBlankLine(StringBuilder sb)
            {
                for (int i = 0; i + 1 < sb.Length; i++) if (sb[i] == '\n' && sb[i + 1] == '\n') return i;
                return -1;
            }

            void Handle(string block)
            {
                string ev = null; var data = new StringBuilder();
                foreach (var line in block.Split('\n'))
                {
                    if (line.StartsWith("event:")) ev = line.Substring(6).Trim();
                    else if (line.StartsWith("data:")) data.Append(line.Substring(5).Trim());
                }
                if (ev == null) return;
                switch (ev)
                {
                    case "put":
                    case "patch":
                    {
                        Gotten = true;
                        Dictionary<string, object> msg = null;
                        try { msg = SidneyJson.Parse(data.ToString()) as Dictionary<string, object>; } catch { }
                        if (msg == null) return;
                        msg.TryGetValue("path", out var p); msg.TryGetValue("data", out var d);
                        owner.Apply(p as string ?? "/", d, ev == "patch");
                        break;
                    }
                    case "keep-alive": Gotten = true; break;
                    case "cancel": Cancelled = true; Ended = true; break;          // the rules no longer allow this read
                    case "auth_revoked": Ended = true; break;                      // the ID token ran out: reconnect with a fresh one
                }
            }
        }

        /// <summary>Apply a put (replace at path) or patch (merge children at path) to the local copy.  A patch's child
        /// keys can themselves be paths ("commands/abc": a multi-location update written below the watched node).</summary>
        void Apply(string path, object data, bool patch)
        {
            bool first = !Loaded;
            string before = Loaded ? SidFirebase.Json(Value) : null;
            var at = Split(path);
            if (patch)
            {
                if (data is Dictionary<string, object> kids)
                    foreach (var kv in kids) { var p = new List<string>(at); p.AddRange(Split(kv.Key)); Set(p, kv.Value); }
            }
            else Set(at, data);
            Loaded = true;
            if (first || SidFirebase.Json(Value) != before) Raise();
        }

        static List<string> Split(string path)
        {
            var parts = new List<string>();
            foreach (var s in (path ?? "").Split('/')) if (s.Length > 0) parts.Add(s);
            return parts;
        }

        /// <summary>Replace the value at a path below the watched location (null removes it), making parents as needed.</summary>
        void Set(List<string> parts, object value)
        {
            if (parts.Count == 0) { Value = value; return; }
            if (!(Value is Dictionary<string, object> root)) Value = root = new Dictionary<string, object>();
            var node = root;
            for (int i = 0; i < parts.Count - 1; i++)
            {
                if (!(node.TryGetValue(parts[i], out var child) && child is Dictionary<string, object> cd))
                {
                    if (value == null) return;                         // removing below something that isn't there
                    cd = new Dictionary<string, object>(); node[parts[i]] = cd;
                }
                node = cd;
            }
            var key = parts[parts.Count - 1];
            if (value == null) node.Remove(key); else node[key] = value;
        }
    }
}
