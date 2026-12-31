using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.Networking;

namespace SidneyHarbor.Game
{
    /// <summary>Pictures that live in Firebase Storage, not in the project (Docs/MEDIA.md).  A picture is asked for by its path
    /// under <see cref="Root"/> ("images/ui/phone/img-controls.png"); it is downloaded once and kept beside the save, so it is
    /// there at once, and without a connection, from then on.  A changed picture gets a new name.  In the editor a picture that
    /// can't be downloaded yet comes from this computer's own copy in Media/.</summary>
    public sealed class SidMedia : MonoBehaviour
    {
        /// <summary>The folder of the bucket the game owns.</summary>
        public const string Root = "sidneyHarbor/";
        const int TimeoutSeconds = 20;

        static SidMedia runner;
        static readonly Dictionary<string, (Texture2D picture, string from)> ready = new Dictionary<string, (Texture2D, string)>();
        static readonly Dictionary<string, Action<Texture2D>> waiting = new Dictionary<string, Action<Texture2D>>();
        static readonly HashSet<string> told = new HashSet<string>();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { runner = null; ready.Clear(); waiting.Clear(); told.Clear(); }

        /// <summary>The download address of a file, or null without a bucket in the Firebase config.</summary>
        internal static string Url(string path)
        {
            var c = SidFirebase.Cfg;
            if (c == null || string.IsNullOrEmpty(c.storageBucket)) return null;
            string host = string.IsNullOrEmpty(c.storageEmulator) ? "https://firebasestorage.googleapis.com" : c.storageEmulator;
            return host + "/v0/b/" + c.storageBucket + "/o/" + Uri.EscapeDataString(Root + path) + "?alt=media";
        }

        /// <summary>Hands the picture over once it is there (at once if it already is).  Never called when it can't be had: the
        /// caller shows a stand-in until then, and asking again tries again.</summary>
        public static void Picture(string path, Action<Texture2D> done)
        {
            if (ready.TryGetValue(path, out var have) && have.picture) { done(have.picture); return; }
            if (waiting.ContainsKey(path)) { waiting[path] += done; return; }
            var kept = Read(Kept(path));
            if (kept) { ready[path] = (kept, "kept"); done(kept); return; }
            waiting[path] = done;
            if (!runner) { runner = new GameObject("Media").AddComponent<SidMedia>(); DontDestroyOnLoad(runner.gameObject); }
            runner.StartCoroutine(Fetch(path));
        }

        /// <summary>For the checks: where a picture came from ("storage", "kept", "local"), or null while a stand-in shows.</summary>
        internal static string From(string path) => ready.TryGetValue(path, out var have) && have.picture ? have.from : null;
        internal static bool Waiting(string path) => waiting.ContainsKey(path);

        static IEnumerator Fetch(string path)
        {
            Texture2D picture = null; string from = "storage", why = "no storageBucket in the Firebase config", url = Url(path);
            if (url != null)
                using (var req = UnityWebRequest.Get(url))
                {
                    req.timeout = TimeoutSeconds;
                    yield return req.SendWebRequest();
                    if (req.result == UnityWebRequest.Result.Success)
                    {
                        var bytes = req.downloadHandler.data;
                        picture = Decode(bytes, path); why = "not a picture";
                        if (picture) Keep(path, bytes);
                    }
                    else why = req.error;
                }
#if UNITY_EDITOR
            if (!picture) { picture = Read(Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Media", path))); from = "local"; }
#endif
            if (from == "local" || !picture)
                if (told.Add(path)) Debug.LogWarning("media: " + path + " can't be downloaded (" + why + ")" + (picture ? "; using Media/" : "") + ". See Docs/MEDIA.md.");
            waiting.TryGetValue(path, out var done); waiting.Remove(path);
            if (!picture) yield break;
            ready[path] = (picture, from);
            done?.Invoke(picture);
        }

        static string Kept(string path) => Path.Combine(SidSave.Dir, "Media", path);

        static void Keep(string path, byte[] bytes)
        {
            try
            {
                string file = Kept(path), part = file + ".part";
                Directory.CreateDirectory(Path.GetDirectoryName(file));
                File.WriteAllBytes(part, bytes);
                if (File.Exists(file)) File.Delete(file);
                File.Move(part, file);
            }
            catch (Exception e) { Debug.LogWarning("media: could not keep " + path + ": " + e.Message); }
        }

        static Texture2D Read(string file)
        {
            try { return File.Exists(file) ? Decode(File.ReadAllBytes(file), Path.GetFileName(file)) : null; }
            catch (Exception e) { Debug.LogWarning("media: could not read " + file + ": " + e.Message); return null; }
        }

        static Texture2D Decode(byte[] bytes, string name)
        {
            var t = new Texture2D(2, 2, TextureFormat.RGBA32, false) { name = name, wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, hideFlags = HideFlags.DontSave };
            if (bytes != null && t.LoadImage(bytes, true)) return t;
            Destroy(t);
            return null;
        }
    }
}
