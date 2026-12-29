using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Networking;
using D = System.Collections.Generic.Dictionary<string, object>;

namespace SidneyHarbor.Game
{
    /// <summary>The harbour radio: the one station the Harbour Office plays for everyone (sidneyHarbor/live/radio).
    /// Audio only, through an ordinary 2D AudioSource: a bundled game track (Resources/Audio/music_*) or an MP3 / OGG /
    /// WAV file the office links to (downloaded, at most 50 MB, then played).  YouTube is never a source here: its API
    /// policies forbid audio-only or hidden-player playback, so the office keeps YouTube links for reference only.
    ///
    /// Sync: everyone plays position (server now - startedAt), so players hear the same moment within about a second
    /// and someone who signs in mid-song starts mid-song; drift beyond 0.75 s is corrected.  Pause, resume and stop
    /// arrive with the stream (a second or two).  The player's own Music volume scales it, and Settings → "Harbour
    /// radio" switches it off on this computer (reported as "muted").  While the radio plays, the game's own music
    /// fades out (SidAudio.RadioDuck).  What actually happens here is reported in the session heartbeat.</summary>
    public class SidRadio : MonoBehaviour
    {
        public static SidRadio I;
        public const long MaxBytes = 50L * 1024 * 1024;
        /// <summary>The radio's share of the music bus, the same as SidAudio's own music (st.music * 0.6).</summary>
        const float Level = 0.6f;

        public enum Status { Idle, Loading, Playing, Paused, Stopped, Muted, Error, Unsupported, Ended }
        public Status Current { get; private set; } = Status.Idle;
        public string Detail { get; private set; } = "";
        public int Rev { get; private set; } = -1;
        /// <summary>The audible position of the track (s), for tests.</summary>
        public float Position => src && src.clip ? src.time : 0;
        public bool Audible => src && src.isPlaying && src.volume > 0.001f;
        public string ClipName => src && src.clip ? src.clip.name : "";

        AudioSource src;
        string wantKey, loadedKey;                         // "bundled:music_morning" / the file's URL
        AudioClip clip;
        readonly Dictionary<string, AudioClip> cache = new Dictionary<string, AudioClip>();
        Coroutine loading;
        float nextSync, nextReport;
        D state;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { I = null; }

        void Awake()
        {
            I = this;
            src = gameObject.AddComponent<AudioSource>();
            src.playOnAwake = false; src.spatialBlend = 0; src.loop = false; src.volume = 0; src.ignoreListenerPause = true;
            SidLiveLink.LiveChanged += OnLive;
        }
        void OnDestroy() { SidLiveLink.LiveChanged -= OnLive; if (I == this) I = null; }

        void OnLive()
        {
            state = SidLiveLink.Live.D("radio");
            int rev = state != null ? state.I("rev", 0) : -1;
            if (rev != Rev) { Rev = rev; nextSync = 0; Apply(); }
        }

        static string Key(D source)
        {
            if (source == null) return null;
            var kind = source.S("kind");
            if (kind == "bundled") return "bundled:" + source.S("track");
            if (kind == "audio") return source.S("url");
            return "unsupported:" + kind;
        }

        /// <summary>Follow the state: load what's wanted, then play / pause / stop at the server's position.</summary>
        void Apply()
        {
            if (!SidLiveLink.Running || state == null || state.D("source") == null || state.S("state") == "stopped")
            {
                Halt(state == null || state.D("source") == null ? Status.Idle : Status.Stopped, "");
                return;
            }
            var key = Key(state.D("source"));
            if (key.StartsWith("unsupported:")) { Halt(Status.Unsupported, "This game can't play that kind of source."); return; }
            if (key != wantKey) { wantKey = key; if (loading != null) StopCoroutine(loading); loading = null; }
            if (loadedKey != key)
            {
                if (loading == null) loading = StartCoroutine(Load(key, state.D("source")));
                return;
            }
            Sync(true);
        }

        void Halt(Status s, string why)
        {
            if (src.isPlaying) src.Stop();
            if (s == Status.Idle || s == Status.Stopped) { src.clip = null; loadedKey = null; wantKey = null; }
            Set(s, why);
        }

        void Set(Status s, string detail)
        {
            bool changed = s != Current || detail != Detail;
            Current = s; Detail = detail ?? "";
            Report(changed);
        }

        IEnumerator Load(string key, D source)
        {
            Set(Status.Loading, "");
            if (cache.TryGetValue(key, out var have) && have) { Loaded(key, have); loading = null; yield break; }
            AudioClip got = null; string problem = null;
            if (key.StartsWith("bundled:"))
            {
                got = SidAudio.Clip(key.Substring(8));
                if (!got) problem = "This game copy has no track called " + key.Substring(8) + ".";
            }
            else
            {
                var url = key;
                bool local = SidFirebase.Emulated && (url.StartsWith("http://127.0.0.1") || url.StartsWith("http://localhost"));
                if (!url.StartsWith("https://") && !local) problem = "Only https links can play.";
                else
                {
                    var fmt = source.S("format");
                    var type = fmt == "mp3" ? AudioType.MPEG : fmt == "wav" ? AudioType.WAV : AudioType.OGGVORBIS;
                    using (var req = UnityWebRequestMultimedia.GetAudioClip(url, type))
                    {
                        ((DownloadHandlerAudioClip)req.downloadHandler).streamAudio = false;
                        ((DownloadHandlerAudioClip)req.downloadHandler).compressed = true;     // keep the file compressed in memory
                        req.timeout = 120;
                        var op = req.SendWebRequest();
                        while (!op.isDone)
                        {
                            if ((long)req.downloadedBytes > MaxBytes) { req.Abort(); problem = "The file is bigger than 50 MB."; break; }
                            if (wantKey != key) { req.Abort(); loading = null; yield break; }       // the station changed meanwhile
                            yield return null;
                        }
                        if (problem == null)
                        {
                            if (req.result != UnityWebRequest.Result.Success) problem = req.responseCode == 404 || req.responseCode == 410 ? "The audio file is gone (HTTP " + req.responseCode + ")." : "Couldn't download the audio (" + (req.error ?? "HTTP " + req.responseCode) + ").";
                            else
                            {
                                try { got = DownloadHandlerAudioClip.GetContent(req); } catch (Exception e) { problem = "Couldn't read the audio file (" + e.Message + ")."; }
                                if (got &&(got.length <= 0 || got.loadState == AudioDataLoadState.Failed)) { problem = "The file isn't audio this game can decode."; got = null; }
                                if (got) got.name = System.IO.Path.GetFileName(new Uri(url).AbsolutePath);
                            }
                        }
                    }
                }
            }
            loading = null;
            if (wantKey != key) yield break;
            if (got == null) { loadedKey = null; Halt(Status.Error, problem ?? "Couldn't load the audio."); yield break; }
            if (!key.StartsWith("bundled:")) { if (cache.Count >= 2) cache.Clear(); cache[key] = got; }
            Loaded(key, got);
        }

        void Loaded(string key, AudioClip c)
        {
            clip = c; loadedKey = key;
            src.clip = c;
            Sync(true);
        }

        /// <summary>Where the station is now (s), by the server's clock; -1 = the track has finished.</summary>
        float Target(float length)
        {
            if (state == null) return 0;
            bool loop = state.B("loop", true);
            if (state.S("state") == "paused") { float p = state.F("positionSec"); return loop && length > 0 ? p % length : Mathf.Min(p, length); }
            double started = state.TryGetValue("startedAt", out var v) && v is double d ? d : 0;
            double pos = Math.Max(0, (SidFirebase.ServerNow - started) / 1000.0);
            if (length <= 0) return 0;
            if (loop) return (float)(pos % length);
            return pos >= length ? -1 : (float)pos;
        }

        void Sync(bool force)
        {
            if (!src.clip || state == null || loadedKey == null) return;
            var s = state.S("state");
            float len = src.clip.length;
            src.loop = state.B("loop", true);
            float want = Target(len);
            bool muted = !SidSave.Settings.radioOn || SidSave.Settings.music <= 0.001f;
            if (s == "paused")
            {
                if (src.isPlaying) src.Pause();
                if (want >= 0 && Mathf.Abs(src.time - want) > 0.05f) src.time = Mathf.Clamp(want, 0, Mathf.Max(0, len - 0.05f));
                Set(Status.Paused, "");
                return;
            }
            if (want < 0) { if (src.isPlaying) src.Stop(); Set(Status.Ended, "The track finished (repeat is off)."); return; }
            if (!src.isPlaying || force || Mathf.Abs(src.time - want) > 0.75f)
            {
                src.time = Mathf.Clamp(want, 0, Mathf.Max(0, len - 0.05f));
                if (!src.isPlaying) src.Play();
            }
            Set(muted ? Status.Muted : Status.Playing, muted ? (SidSave.Settings.radioOn ? "Music volume is off." : "The player switched the radio off.") : "");
        }

        void Update()
        {
            if (!src) return;
            // the station follows the player's own Music volume, and their radio switch
            float vol = state != null ? Mathf.Clamp01(state.F("volume", 0.8f)) : 0;
            bool on = SidSave.Settings.radioOn && SidAudio.TownMusic;
            float target = Current == Status.Playing && on ? vol * SidSave.Settings.music * Level * (1 - (SidAudio.I ? Mathf.Clamp01(SidAudio.I.ShowDuck) : 0)) : 0;
            src.volume = SidAudio.TownMusic ? Mathf.MoveTowards(src.volume, target, Time.unscaledDeltaTime * 1.5f) : 0;
            if (SidAudio.I) SidAudio.I.RadioDuck = Mathf.MoveTowards(SidAudio.I.RadioDuck, Current == Status.Playing && on ? 1 : 0, Time.unscaledDeltaTime / 2f);
            if (!SidLiveLink.Running && Current != Status.Idle) Halt(Status.Idle, "");
            if (Time.unscaledTime >= nextSync && (Current == Status.Playing || Current == Status.Muted || Current == Status.Paused))
            {
                nextSync = Time.unscaledTime + 2f;
                Sync(false);
            }
            if (Time.unscaledTime >= nextReport) Report(false);
        }

        void Report(bool changed)
        {
            nextReport = Time.unscaledTime + 10;
            if (Rev < 0) { SidLiveLink.RadioReport = null; return; }
            var status = Current.ToString().ToLowerInvariant();
            SidLiveLink.RadioReport = new D { { "rev", Rev }, { "status", status }, { "pos", Math.Round(Position, 1) }, { "detail", Detail.Length > 160 ? Detail.Substring(0, 160) : Detail } };
            if (changed && Current != Status.Loading) SidLiveLink.Nudge();      // tell the office promptly what happened
        }

        /// <summary>The radio setting changed (Settings): pick the station up again, or let it go quiet.</summary>
        public static void SettingsChanged()
        {
            if (!I) return;
            I.nextSync = 0; I.Sync(true);
            // The ordinary station transitions stay gentle, but a player moving Music expects the
            // source that is already playing to follow the slider in this callback, even when paused.
            float level = I.state != null ? Mathf.Clamp01(I.state.F("volume", 0.8f)) : 0;
            I.src.volume = I.Current == Status.Playing && SidSave.Settings.radioOn && SidAudio.TownMusic ? level * SidSave.Settings.music * Level : 0;
        }
    }
}
