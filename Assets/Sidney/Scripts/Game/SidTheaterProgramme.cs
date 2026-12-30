using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using UnityEngine;
using D = System.Collections.Generic.Dictionary<string, object>;

namespace SidneyHarbor.Game
{
    /// <summary>What the Star Theater shows, and when.  The programme is a list of films in Firebase
    /// (sidneyHarbor/theater, public to read), so films are added, changed and taken off without a new build:
    /// <code>{ "enabled": true, "startedAt": ms, "loop": true, "gap": 10,
    ///   "videos": { "harbour_day": { "title": "...", "url": "https://....mp4", "seconds": 93.5, "order": 1, "active": true } } }</code>
    /// The films run one after another in "order", with "gap" seconds of the idle picture between them, over and over
    /// ("loop"), counted from "startedAt" on the shared clock.  So what is on, and how far in, follows from the time
    /// alone: everyone in the theater sees the same moment, and someone who walks in late comes in part way through.
    /// That needs each film's true length ("seconds"; Tools/firebase/theater_programme.py reads it from the file).
    ///
    /// A film is an MP4 (H.264 video, AAC sound) at an https address, or "bundled:name.mp4" in StreamingAssets/StarTheater.
    /// Until there is a programme in Firebase the build's own (Resources/StarTheater/programme.json) plays; without a
    /// connection the last one read does (&lt;save dir&gt;/sidney_theater_programme.json).
    /// Tests: -sidneyTheaterFile &lt;json&gt; reads that file at every request instead, and lets films come from this
    /// computer (file: and http://127.0.0.1).  Docs/THEATER.md is the guide for whoever runs the theater.</summary>
    public sealed class SidTheaterProgramme : MonoBehaviour
    {
        public const string FirebasePath = "theater", Folder = "StarTheater", CacheName = "sidney_theater_programme.json";
        public const double DefaultGap = 10, MaxSeconds = 6 * 3600;
        const float MinInterval = 25f, RetryInterval = 10f;

        public sealed class Film
        {
            public string id, title, url;
            public double seconds, order;
            /// <summary>What the player is given: the address, or the file in the build.</summary>
            public string Source => url.StartsWith("bundled:", StringComparison.OrdinalIgnoreCase)
                ? Path.Combine(Application.streamingAssetsPath, Folder, url.Substring(8)).Replace('\\', '/') : url;
            /// <summary>The same film, the same file.</summary>
            public string Key => id + "|" + url;
        }
        public enum Origin { None, Bundled, Saved, Live }

        public static bool Enabled { get; private set; } = true;
        public static bool Loop { get; private set; } = true;
        public static double StartedAt { get; private set; }
        public static double Gap { get; private set; } = DefaultGap;
        public static readonly List<Film> Films = new List<Film>();
        public static Origin From { get; private set; }
        /// <summary>Entries left out of the programme and why, for the log and tests.</summary>
        public static readonly List<string> LeftOut = new List<string>();
        public static string Problem { get; private set; } = "";
        public static int Completed { get; private set; }
        public static bool Busy { get; private set; }
        /// <summary>Goes up each time the programme changes.</summary>
        public static int Version { get; private set; }

        static SidTheaterProgramme runner;
        static float lastGood = -1000f, lastAttempt = -1000f;
        static string appliedText;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            runner = null; lastGood = lastAttempt = -1000f; appliedText = null; Films.Clear(); LeftOut.Clear();
            Enabled = Loop = true; StartedAt = 0; Gap = DefaultGap; From = Origin.None; Problem = ""; Completed = Version = 0; Busy = false;
        }

        // ------------------------------------------------------------ what is on
        public struct Slot
        {
            /// <summary>The film on now (null: the idle picture) and how far in it is, seconds.</summary>
            public Film film; public double at;
            /// <summary>The film after this one (or after the pause) and how long until it starts, seconds.</summary>
            public Film next; public double nextIn;
        }

        /// <summary>What is on at a moment of the shared clock (ms since 1970).</summary>
        public static Slot At(double nowMs)
        {
            var s = new Slot { nextIn = double.MaxValue };
            if (!Enabled || Films.Count == 0) return s;
            double t = (nowMs - StartedAt) / 1000.0, round = Films.Sum(f => f.seconds + Gap);
            if (t < 0) { s.next = Films[0]; s.nextIn = -t; return s; }
            if (Loop) t %= round; else if (t >= round) return s;
            for (int i = 0; i < Films.Count; i++)
            {
                var f = Films[i];
                bool last = i == Films.Count - 1;
                if (t < f.seconds + Gap)
                {
                    if (t < f.seconds) { s.film = f; s.at = t; }
                    if (!last || Loop) { s.next = Films[(i + 1) % Films.Count]; s.nextIn = f.seconds + Gap - t; }
                    return s;
                }
                t -= f.seconds + Gap;
            }
            return s;
        }

        // ------------------------------------------------------------ reading it
        static string FileOverride
        {
            get
            {
                var a = Environment.GetCommandLineArgs();
                int i = Array.FindIndex(a, x => string.Equals(x, "-sidneyTheaterFile", StringComparison.OrdinalIgnoreCase));
                return i >= 0 && i + 1 < a.Length ? a[i + 1] : null;
            }
        }

        /// <summary>A film's address is one the theater may open: https anywhere, or a file of the build by its plain name.</summary>
        public static bool Allowed(string url, bool testing)
        {
            if (string.IsNullOrWhiteSpace(url)) return false;
            if (url.StartsWith("bundled:", StringComparison.OrdinalIgnoreCase))
            {
                var name = url.Substring(8);
                return name.Length > 0 && name.All(c => char.IsLetterOrDigit(c) || c == '_' || c == '-' || c == '.') && !name.Contains("..");
            }
            if (!Uri.TryCreate(url, UriKind.Absolute, out var u)) return false;
            if (u.Scheme == Uri.UriSchemeHttps) return true;
            return testing && (u.IsFile || u.Scheme == Uri.UriSchemeHttp && u.IsLoopback);
        }

        static double Num(D d, string key, double fallback) => d != null && d.TryGetValue(key, out var v) && v is double x && !double.IsNaN(x) && !double.IsInfinity(x) ? x : fallback;
        static bool Flag(D d, string key, bool fallback) => d != null && d.TryGetValue(key, out var v) && v is bool b ? b : fallback;
        static string Str(D d, string key) => d != null && d.TryGetValue(key, out var v) && v is string s ? s.Trim() : "";

        /// <summary>Takes a programme on (false: it isn't one).  Entries that can't be shown are left out, the rest play.</summary>
        internal static bool Apply(object value, Origin from, bool testing = false)
        {
            if (!(value is D root)) return false;
            var films = new List<Film>(); LeftOut.Clear();
            var entries = new List<KeyValuePair<string, object>>();
            if (root.TryGetValue("videos", out var vids))
            {
                if (vids is D map) entries.AddRange(map);
                // (Firebase hands back a list when the ids are 0, 1, 2...)
                else if (vids is List<object> list) for (int i = 0; i < list.Count; i++) entries.Add(new KeyValuePair<string, object>(i.ToString(CultureInfo.InvariantCulture), list[i]));
            }
            foreach (var e in entries)
            {
                if (!(e.Value is D v) || !Flag(v, "active", true)) continue;
                var f = new Film { id = e.Key, title = Str(v, "title"), url = Str(v, "url"), seconds = Num(v, "seconds", 0), order = Num(v, "order", 1e9) };
                if (f.title == "") f.title = "Untitled film";
                string why = !Allowed(f.url, testing) ? "its url is not an https address" : f.seconds < 1 || f.seconds > MaxSeconds ? "its length in \"seconds\" is missing" : null;
                if (why != null) { LeftOut.Add(e.Key + ": " + why); continue; }
                films.Add(f);
            }
            Films.Clear(); Films.AddRange(films.OrderBy(f => f.order).ThenBy(f => f.id, StringComparer.Ordinal));
            Enabled = Flag(root, "enabled", true); Loop = Flag(root, "loop", true);
            StartedAt = Num(root, "startedAt", 0);
            Gap = Math.Min(600, Math.Max(0, Num(root, "gap", DefaultGap)));
            From = from; Version++;
            foreach (var l in LeftOut) Debug.LogWarning("Star Theater programme: left out " + l);
            return true;
        }

        static void ApplyText(string text, Origin from, bool testing = false)
        {
            if (text == appliedText && From == from) return;
            if (Apply(SidneyJson.Parse(text), from, testing)) appliedText = text;
        }

        static void UseBundled()
        {
            var own = Resources.Load<TextAsset>(Folder + "/programme");
            if (own) ApplyText(own.text, Origin.Bundled);
        }

        /// <summary>Read the programme again, if it is time to.</summary>
        public static void Request(bool force = false)
        {
            if (!Application.isPlaying || Busy) return;
            float now = Time.realtimeSinceStartup;
            if (!force && (now - lastGood < MinInterval || now - lastAttempt < RetryInterval)) return;
            lastAttempt = now;
            if (!runner)
            {
                var go = new GameObject("Star Theater programme") { hideFlags = HideFlags.HideInHierarchy };
                DontDestroyOnLoad(go);
                runner = go.AddComponent<SidTheaterProgramme>();
            }
            runner.StartCoroutine(runner.Fetch());
        }

        IEnumerator Fetch()
        {
            Busy = true;
            string text = null, problem = null;
            var file = FileOverride;
            if (file != null)
            {
                yield return null;
                try { if (File.Exists(file)) text = File.ReadAllText(file); else problem = "no file " + file; }
                catch (Exception e) { problem = e.Message; }
            }
            else if (!SidFirebase.Configured) problem = SidFirebase.ConfigProblem ?? "no Firebase config";
            else
            {
                SidFirebase.Reply r = null;
                yield return SidFirebase.Db("GET", FirebasePath, null, null, x => r = x);
                if (r != null && r.error == "PERMISSION_DENIED" && SidAccount.SignedIn)
                {
                    string token = null;
                    yield return SidAccount.Token((t, e) => token = t);
                    if (token != null) yield return SidFirebase.Db("GET", FirebasePath, token, null, x => r = x);
                }
                if (r != null && r.Ok) text = r.text;
                else problem = r == null ? "no reply" : r.error + (string.IsNullOrEmpty(r.message) ? "" : " (" + r.message + ")");
            }
            if (text != null)
            {
                lastGood = Time.realtimeSinceStartup;
                try
                {
                    if (string.IsNullOrWhiteSpace(text) || text.Trim() == "null") { problem = "no programme in Firebase yet"; UseBundled(); }
                    else
                    {
                        ApplyText(text, Origin.Live, file != null);
                        if (file == null) try { Directory.CreateDirectory(SidSave.Dir); File.WriteAllText(CachePath, text); } catch (Exception e) { Debug.LogWarning("Star Theater programme: could not keep a copy: " + e.Message); }
                    }
                }
                catch (Exception e) { problem = "the programme could not be read: " + e.Message; }
            }
            // (nothing read this session: the last good copy, or the build's own)
            if (From == Origin.None)
            {
                try { if (file == null && File.Exists(CachePath)) ApplyText(File.ReadAllText(CachePath), Origin.Saved); } catch (Exception e) { Debug.LogWarning("Star Theater programme: " + e.Message); }
                if (From == Origin.None) UseBundled();
            }
            if (problem != null && problem != Problem) Debug.Log("Star Theater programme: " + problem);
            Problem = problem ?? "";
            Busy = false; Completed++;
        }

        static string CachePath => Path.Combine(SidSave.Dir, CacheName);
    }
}
