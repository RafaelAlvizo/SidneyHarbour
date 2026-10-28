using System.Collections.Generic;
using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>Music (time-of-day playlists with cross-fades), ambience layers (sea, birds,
    /// crickets, rain, town) and one-shot effects.  Clips live in Resources/Audio.</summary>
    public class SidAudio : MonoBehaviour
    {
        public static SidAudio I;
        AudioSource musicA, musicB, sfx, ui, steps;
        readonly Dictionary<string, AudioSource> amb = new Dictionary<string, AudioSource>();
        readonly Dictionary<string, AudioClip> cache = new Dictionary<string, AudioClip>();
        string currentTrack; float musicFade = 1; bool useA = true; float nextTrackAt;
        public string forcedTrack;   // menu / minigame override
        /// <summary>0..1: how far the harbour radio (SidRadio) has faded the game's own music out while it plays.</summary>
        [System.NonSerialized] public float RadioDuck;
        // Update 2.0: the rain heard through a roof is duller as well as quieter
        AudioLowPassFilter rainMuffle;
        float lastTick = -1, tickDt = 0.1f;

        public static AudioClip Clip(string name)
        {
            if (!I) return null;
            if (I.cache.TryGetValue(name, out var c)) return c;
            c = Resources.Load<AudioClip>("Audio/" + name);
            I.cache[name] = c;
            return c;
        }

        public static void Ensure()
        {
            if (I) return;
            var go = new GameObject("Sidney Audio"); DontDestroyOnLoad(go);
            I = go.AddComponent<SidAudio>();
            I.musicA = I.Src(false); I.musicB = I.Src(false); I.sfx = I.Src(false); I.ui = I.Src(false); I.steps = I.Src(false);
            foreach (var n in new[] { "amb_sea", "amb_birds", "amb_night", "amb_rain", "amb_town", "amb_wind" })
            {
                var s = n == "amb_rain" ? I.RainSrc() : I.Src(true); s.clip = Clip(n); if (s.clip) s.Play(); s.volume = 0; I.amb[n] = s;
            }
        }
        AudioSource Src(bool loop) { var s = gameObject.AddComponent<AudioSource>(); s.loop = loop; s.playOnAwake = false; s.spatialBlend = 0; return s; }
        /// <summary>The rain loop on a child of its own: a filter acts on every source of its GameObject, and only the rain is muffled by a roof.</summary>
        AudioSource RainSrc()
        {
            var go = new GameObject("Rain ambience"); go.transform.SetParent(transform, false);
            var s = go.AddComponent<AudioSource>(); s.loop = true; s.playOnAwake = false; s.spatialBlend = 0;
            rainMuffle = go.AddComponent<AudioLowPassFilter>(); rainMuffle.cutoffFrequency = 22000; rainMuffle.lowpassResonanceQ = 1; rainMuffle.enabled = false;
            return s;
        }

        public static void Click() { Play("ui_click", 0.5f, true); }
        public static void Hover() { Play("ui_hover", 0.18f, true); }
        public static void Play(string name, float vol = 1, bool isUi = false)
        {
            if (!I) return;
            var c = Clip(name); if (!c) return;
            var s = SidSave.Settings;
            (isUi ? I.ui : I.sfx).PlayOneShot(c, vol * s.sfx);
        }
        /// <summary>A footstep: one of four variations for the surface, with a little pitch wobble.</summary>
        public static void Step(string surface, float vol = 0.3f)
        {
            if (!I) return;
            var c = Clip(surface + "_" + Random.Range(0, 4)) ?? Clip(surface); if (!c) return;
            I.steps.pitch = Random.Range(0.92f, 1.08f);
            I.steps.PlayOneShot(c, vol * Random.Range(0.85f, 1f) * SidSave.Settings.sfx);
        }
        public static void PlayAt(string name, Vector3 pos, float vol = 1)
        {
            if (!I) return; var c = Clip(name); if (!c) return;
            AudioSource.PlayClipAtPoint(c, pos, vol * SidSave.Settings.sfx);
        }

        /// <summary>Called by the world (about ten times a second) with context for the mix.</summary>
        public void Tick(float hours, float seaProximity, float rain, bool indoors, float townBusy) => Tick(hours, seaProximity, rain, indoors, townBusy, false);
        /// <summary>As above; room = inside a closed room (shops, lobbies, plot houses), indoors = the walk-in cottage.</summary>
        public void Tick(float hours, float seaProximity, float rain, bool indoors, float townBusy, bool room)
        {
            // fades step by the real time since the last tick: Tick runs at 10 Hz, and stepping by the frame time
            // made every fade frame-rate dependent (0 -> 0.7 rain took ~8 s at 60 fps, ~4 s at 30 fps)
            float now = Time.unscaledTime;
            tickDt = lastTick < 0 ? 0.1f : Mathf.Clamp(now - lastTick, 0f, 0.25f); lastTick = now;
            var st = SidSave.Settings;
            float day = Mathf.Clamp01(Mathf.InverseLerp(5.5f, 7f, hours)) * (1 - Mathf.Clamp01(Mathf.InverseLerp(19.5f, 21f, hours)));
            float muffle = room ? 0.12f : indoors ? 0.35f : 1f;
            Set("amb_sea", (0.15f + 0.6f * seaProximity) * muffle * st.ambience);
            Set("amb_birds", day * (1 - rain) * 0.45f * muffle * st.ambience);
            Set("amb_night", (1 - day) * (1 - rain) * 0.35f * muffle * st.ambience);
            Set("amb_rain", rain * 0.7f * (room ? 0.17f : indoors ? 0.55f : 1f) * st.ambience);
            Set("amb_town", townBusy * day * 0.25f * muffle * st.ambience);
            Set("amb_wind", (0.12f + rain * 0.3f) * (room ? 0.04f : muffle) * st.ambience);
            if (rainMuffle)
            {
                // under a roof the patter loses its hiss: a soft drum in a shop, a gentle patter in the cottage
                float want = room ? 650f : indoors ? 1500f : 22000f;
                float f = Mathf.Exp(Mathf.Lerp(Mathf.Log(rainMuffle.cutoffFrequency), Mathf.Log(want), 1 - Mathf.Exp(-tickDt * 4f)));
                rainMuffle.cutoffFrequency = f;
                rainMuffle.enabled = f < 20000f;
            }
            // music: pick a playlist for the time of day
            string want2 = forcedTrack ?? (SidVehicle.Inside ? "music_drive" : hours < 11 ? "music_morning" : hours < 18 ? "music_afternoon" : hours < 21.5f ? "music_evening" : "music_night");
            if (want2 != currentTrack || (Time.time > nextTrackAt && forcedTrack == null)) Crossfade(want2);
            musicFade = Mathf.MoveTowards(musicFade, 1, tickDt / 6f);          // a gentle six-second cross-fade at any frame rate
            var a = useA ? musicA : musicB; var b = useA ? musicB : musicA;
            float duck = 1 - Mathf.Clamp01(RadioDuck);
            a.volume = musicFade * st.music * 0.6f * duck; b.volume = (1 - musicFade) * st.music * 0.6f * duck;
            if (musicFade >= 1 && b.isPlaying) b.Stop();
        }
        void Set(string n, float v) { if (amb.TryGetValue(n, out var s) && s.clip) s.volume = Mathf.MoveTowards(s.volume, v, tickDt * 0.5f); }
        void Crossfade(string track)
        {
            currentTrack = track;
            var c = Clip(track); if (!c) return;
            useA = !useA;
            var s = useA ? musicA : musicB;
            s.clip = c; s.loop = false; s.Play();
            musicFade = 0;
            nextTrackAt = Time.time + c.length + 20f;   // a little silence between pieces
        }
    }
}
