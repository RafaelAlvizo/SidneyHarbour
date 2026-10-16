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
                var s = I.Src(true); s.clip = Clip(n); if (s.clip) s.Play(); s.volume = 0; I.amb[n] = s;
            }
        }
        AudioSource Src(bool loop) { var s = gameObject.AddComponent<AudioSource>(); s.loop = loop; s.playOnAwake = false; s.spatialBlend = 0; return s; }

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

        /// <summary>Called each frame by the world with context for the mix.</summary>
        public void Tick(float hours, float seaProximity, float rain, bool indoors, float townBusy)
        {
            var st = SidSave.Settings;
            float day = Mathf.Clamp01(Mathf.InverseLerp(5.5f, 7f, hours)) * (1 - Mathf.Clamp01(Mathf.InverseLerp(19.5f, 21f, hours)));
            float muffle = indoors ? 0.35f : 1f;
            Set("amb_sea", (0.15f + 0.6f * seaProximity) * muffle * st.ambience);
            Set("amb_birds", day * (1 - rain) * 0.45f * muffle * st.ambience);
            Set("amb_night", (1 - day) * (1 - rain) * 0.35f * muffle * st.ambience);
            Set("amb_rain", rain * 0.7f * (indoors ? 0.5f : 1f) * st.ambience);
            Set("amb_town", townBusy * day * 0.25f * muffle * st.ambience);
            Set("amb_wind", (0.12f + rain * 0.3f) * muffle * st.ambience);
            // music: pick a playlist for the time of day
            string want = forcedTrack ?? (SidVehicle.Driving ? "music_drive" : hours < 11 ? "music_morning" : hours < 18 ? "music_afternoon" : hours < 21.5f ? "music_evening" : "music_night");
            if (want != currentTrack || (Time.time > nextTrackAt && forcedTrack == null)) Crossfade(want);
            musicFade = Mathf.MoveTowards(musicFade, 1, Time.unscaledDeltaTime / 3f);
            var a = useA ? musicA : musicB; var b = useA ? musicB : musicA;
            a.volume = musicFade * st.music * 0.6f; b.volume = (1 - musicFade) * st.music * 0.6f;
            if (musicFade >= 1 && b.isPlaying) b.Stop();
        }
        void Set(string n, float v) { if (amb.TryGetValue(n, out var s) && s.clip) s.volume = Mathf.MoveTowards(s.volume, v, Time.unscaledDeltaTime * 0.5f); }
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
