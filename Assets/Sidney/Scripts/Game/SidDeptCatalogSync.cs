using System;
using System.Collections;
using System.Globalization;
using System.IO;
using System.Linq;
using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>Reads the department store catalog (sidneyHarbor/store/items) from Firebase over REST and hands it to
    /// <see cref="SidDeptCatalog.Apply"/>.  The location is public to read (database.rules.json: store/.read), so it works signed
    /// in or not; if the rules in use still ask for an account, a signed-in player's ID token is tried as well.  Every good read
    /// is kept in &lt;save dir&gt;/sidney_dept_catalog.json so the shop still shows the last catalog (and its prices) offline.
    /// A request is skipped while one is running or when the last good read is less than <see cref="MinInterval"/> seconds
    /// old (unless forced).  Tests: -sidneyDeptCatalogFile &lt;json&gt; reads that file instead of the database, at every
    /// request (so a test can change it like an administrator would).  Failed requests are retried at most every
    /// <see cref="RetryInterval"/> seconds.</summary>
    public sealed class SidDeptCatalogSync : MonoBehaviour
    {
        public const float MinInterval = 20f, RetryInterval = 8f;
        const string CacheName = "sidney_dept_catalog.json";

        static SidDeptCatalogSync runner;
        static float lastGood = -1000f, lastAttempt = -1000f;
        public static bool Busy { get; private set; }
        /// <summary>Why the last request did not bring a catalog ("" when it did), for logs and tests.</summary>
        public static string Problem { get; private set; } = "";
        /// <summary>Completed requests (good or not), for tests.</summary>
        public static int Completed { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { runner = null; lastGood = -1000f; lastAttempt = -1000f; Busy = false; Problem = ""; Completed = 0; }

        /// <summary>Warm the catalog once the game has started, so the first shop opens with today's prices.</summary>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot() { if (Application.isPlaying) Request(false); }

        static string FileOverride
        {
            get
            {
                var a = Environment.GetCommandLineArgs();
                int i = Array.FindIndex(a, x => string.Equals(x, "-sidneyDeptCatalogFile", StringComparison.OrdinalIgnoreCase));
                return i >= 0 && i + 1 < a.Length ? a[i + 1] : null;
            }
        }

        public static void Request(bool force)
        {
            if (!Application.isPlaying || Busy) return;
            float now = Time.realtimeSinceStartup;
            if (!force && (now - lastGood < MinInterval || now - lastAttempt < RetryInterval)) return;
            lastAttempt = now;
            if (!runner)
            {
                var go = new GameObject("Department store catalog sync") { hideFlags = HideFlags.HideInHierarchy };
                DontDestroyOnLoad(go);
                runner = go.AddComponent<SidDeptCatalogSync>();
            }
            runner.StartCoroutine(runner.Fetch());
        }

        IEnumerator Fetch()
        {
            Busy = true;
            string text = null; string problem = null;
            var file = FileOverride;
            if (file != null)
            {
                yield return null;
                try { text = File.Exists(file) ? File.ReadAllText(file) : null; if (text == null) problem = "no file " + file; }
                catch (Exception e) { problem = e.Message; }
            }
            else if (!SidFirebase.Configured) problem = SidFirebase.ConfigProblem ?? "no Firebase config";
            else
            {
                SidFirebase.Reply r = null;
                yield return SidFirebase.Db("GET", SidDeptCatalog.FirebasePath, null, null, x => r = x);
                if (r != null && r.error == "PERMISSION_DENIED" && SidAccount.SignedIn)
                {
                    string token = null;
                    yield return SidAccount.Token((t, e) => token = t);
                    if (token != null) yield return SidFirebase.Db("GET", SidDeptCatalog.FirebasePath, token, null, x => r = x);
                }
                if (r != null && r.Ok) text = r.text;
                else problem = r == null ? "no reply" : r.error + (string.IsNullOrEmpty(r.message) ? "" : " (" + r.message + ")");
            }

            if (text != null)
            {
                object value = null; bool parsed = true;
                try { value = string.IsNullOrWhiteSpace(text) || text.Trim() == "null" ? null : SidneyJson.Parse(text); }
                catch (Exception e) { parsed = false; problem = "the catalog could not be read: " + e.Message; }
                if (parsed)
                {
                    lastGood = Time.realtimeSinceStartup;
                    if (value == null)
                    {
                        // nothing in Firebase yet: the build's own list, with no prices
                        problem = "the store catalog is not in Firebase yet (" + SidFirebase.Root + "/" + SidDeptCatalog.FirebasePath + ")";
                        SidDeptCatalog.Apply(null, SidDeptCatalog.Source.Bundled, null);
                    }
                    else
                    {
                        var now = DateTime.UtcNow;
                        SidDeptCatalog.Apply(value, SidDeptCatalog.Source.Live, now);
                        WriteCache(text, now);
                    }
                }
            }
            if (problem != null && text == null && SidDeptCatalog.CatalogSource == SidDeptCatalog.Source.Bundled)
            {
                var saved = ReadCache(out var when);       // offline: the last good copy, if this computer has one
                if (saved != null) SidDeptCatalog.Apply(saved, SidDeptCatalog.Source.Saved, when);
            }
            Problem = problem ?? "";
            if (problem != null) Debug.Log("Department store catalog: " + problem);
            Busy = false; Completed++;
        }

        static string CachePath => Path.Combine(SidSave.Dir, CacheName);

        static void WriteCache(string json, DateTime when)
        {
            try
            {
                Directory.CreateDirectory(SidSave.Dir);
                File.WriteAllText(CachePath, "{\"savedAt\":\"" + when.ToString("o", CultureInfo.InvariantCulture) + "\",\"items\":" + json + "}");
            }
            catch (Exception e) { Debug.LogWarning("Department store catalog: could not keep a copy: " + e.Message); }
        }

        /// <summary>The last catalog read from Firebase on this computer (null if none).</summary>
        public static object ReadCache(out DateTime? when)
        {
            when = null;
            try
            {
                if (FileOverride != null || !File.Exists(CachePath)) return null;
                var d = SidneyJson.Parse(File.ReadAllText(CachePath)) as System.Collections.Generic.Dictionary<string, object>;
                if (d == null || !d.TryGetValue("items", out var items) || items == null) return null;
                if (DateTime.TryParse(d.S("savedAt"), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var t)) when = t;
                return items;
            }
            catch { return null; }
        }
    }
}
