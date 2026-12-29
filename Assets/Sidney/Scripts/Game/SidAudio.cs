using System.Collections.Generic;
using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>Music (one slow jazz theme that plays from the title screen on and never stops), ambience layers
    /// (sea, birds, crickets, rain, town) and one-shot effects.  Clips live in Resources/Audio.</summary>
    public class SidAudio : MonoBehaviour
    {
        public static SidAudio I;
        AudioSource music, sfx, ui, steps, swim, plunge;
        readonly Dictionary<string, AudioSource> amb = new Dictionary<string, AudioSource>();
        // Ambience fades describe the world (near the sea, indoors, raining...), independently
        // of the player's volume.  Keeping that level separate lets a settings change rescale
        // an already-playing loop immediately, even while the world tick is paused.
        readonly Dictionary<string, float> ambienceLevels = new Dictionary<string, float>();
        readonly Dictionary<string, AudioClip> cache = new Dictionary<string, AudioClip>();
        /// <summary>The soundtrack (SH-053): one slow jazz ballad, a seamless loop (Tools/art_scripts/audio/cozy_jazz.py).
        /// It plays wherever you are (the title screen, the town, a shop, your home, a minigame), so going through a
        /// door or opening a game never cuts it, starts it again or lays a second tune over it.</summary>
        public const string Theme = "music_jazz";
        /// <summary>What finishing something sounds like (SH-053; it took the place of the bell): three soft mallet notes.</summary>
        public const string Done = "complete_cozy";
        float musicFade;
        /// <summary>The town as it is seen in play, out of doors (the harbour radio plays there: SidRadio).</summary>
        internal static bool TownMusic => SidTownOverview.Active || (SidGame.I && SidGame.I.Started
            && SidCamera.I && SidCamera.I.mode == SidCamera.CamMode.Follow && !SidCamera.I.FirstPersonActive
            && !SidTutorial.Active && SidPlayer.I && !SidPlayer.I.InInterior);
        int previousStep = -1;
        public bool MusicPlaying => music && music.isPlaying;
        /// <summary>Where the theme is in its loop, seconds; a swimming sound is sounding (the checks).</summary>
        public float MusicTime => music ? music.time : 0;
        public bool SwimPlaying => (swim && swim.isPlaying && swimLevel > 0.01f) || (plunge && plunge.isPlaying);
        /// <summary>How loud the water's sound is just now, 0 to 1 (the checks).</summary>
        public float SwimLevel => swimLevel;
        bool inWater; float swimLevel, swimWant, plungeFade = 1; int swimFrame = -99;
        readonly Calls birds = new Calls(13, 27, 2, 5);
        readonly Calls crickets = new Calls(18, 34, 3, 7);
        readonly Calls surf = new Calls(5, 12, 3, 6);

        sealed class Calls
        {
            readonly float minRest, maxRest, minCall, maxCall;
            float until;
            bool sounding;
            public Calls(float minRest, float maxRest, float minCall, float maxCall)
            {
                this.minRest = minRest; this.maxRest = maxRest;
                this.minCall = minCall; this.maxCall = maxCall;
            }
            public float Sample(float habitat, float now)
            {
                if (habitat < .015f) { until = 0; sounding = false; return 0; }
                if (now >= until)
                {
                    sounding = !sounding;
                    until = now + (sounding ? Random.Range(minCall, maxCall) : Random.Range(minRest, maxRest));
                }
                return sounding ? habitat : 0;
            }
        }
        /// <summary>0..1: how far the harbour radio (SidRadio) has faded the game's own music out while it plays.</summary>
        [System.NonSerialized] public float RadioDuck;
        /// <summary>A film with its own sound is on in front of the player (0..1): the soundtrack and the radio give way (SidTheater).</summary>
        [System.NonSerialized] public float ShowDuck;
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
            I.music = I.Src(true); I.sfx = I.Src(false); I.ui = I.Src(false); I.swim = I.Src(true); I.plunge = I.Src(false);
            var feet = new GameObject("Footsteps");
            feet.transform.SetParent(go.transform, false);
            I.steps = feet.AddComponent<AudioSource>(); I.steps.playOnAwake = false;
            var softness = feet.AddComponent<AudioLowPassFilter>();
            softness.cutoffFrequency = 1900; softness.lowpassResonanceQ = 1;
            foreach (var n in new[] { "amb_sea", "amb_birds", "amb_night", "amb_rain", "amb_town", "amb_wind" })
            {
                var s = n == "amb_rain" ? I.RainSrc() : I.Src(true); s.clip = Clip(n); if (s.clip) s.Play(); s.volume = 0; I.amb[n] = s; I.ambienceLevels[n] = 0;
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
            (isUi ? I.ui : I.sfx).PlayOneShot(c, vol);
        }
        /// <summary>A footstep: one of four variations for the surface, with a little pitch wobble.</summary>
        public static void Step(string surface, float vol = 0.3f)
        {
            if (!I) return;
            int index = (I.previousStep + Random.Range(1, 4)) % 4;
            I.previousStep = index;
            var c = Clip(surface + "_" + index) ?? Clip(surface); if (!c) return;
            I.steps.pitch = Random.Range(.84f, .96f);
            I.steps.PlayOneShot(c, vol * Random.Range(0.85f, 1f));
        }
        public static void PlayAt(string name, Vector3 pos, float vol = 1)
        {
            if (!I) return; var c = Clip(name); if (!c) return;
            var go = new GameObject("One shot " + name); go.transform.position = pos;
            var source = go.AddComponent<AudioSource>(); source.clip = c; source.spatialBlend = 1; source.volume = SidSave.Settings.sfx * vol;
            var oneShot = go.AddComponent<SidSpatialOneShot>(); oneShot.Source = source; oneShot.Level = vol;
            source.Play();
        }

        void Update() { PlayTheme(); SwimSound(); ApplySettings(); }

        /// <summary>The one theme, looping.  Started once (it fades in over a few seconds) and looked after from here,
        /// not from the world's tick, so it also plays where the world stands still: menus, minigames, a paused game.</summary>
        void PlayTheme()
        {
            if (!music.clip)
            {
                var c = Clip(Theme); if (!c) return;
                music.clip = c; music.loop = true; musicFade = 0;
            }
            if (!music.isPlaying && !AudioListener.pause) music.Play();
            musicFade = Mathf.MoveTowards(musicFade, 1, Time.unscaledDeltaTime / 4f);
        }

        // ---------------------------------------------------------------- swimming (SH-053)
        // The water's sound is one loop of soft strokes (swim_loop: Tools/art_scripts/audio/cozy_jazz.py) on a source of
        // its own.  It fades in as the swimmer moves and out as they stop, so nothing starts with a splash, nothing is
        // laid over itself however fast they swim, and it is gone within a breath of leaving the water.
        /// <summary>Slipping into the water: one soft plunge.</summary>
        public static void SwimEnter()
        {
            if (!I) return;
            I.inWater = true; I.swimWant = 0; I.swimFrame = Time.frameCount;
            var c = Clip("swim_enter"); if (!c) return;
            I.plunge.Stop(); I.plungeFade = 1;
            I.plunge.clip = c; I.plunge.volume = SidSave.Settings.sfx * 0.4f; I.plunge.Play();
        }
        /// <summary>Each frame in the water: how hard the swimmer is swimming, 0 (floating still) to 1.</summary>
        public static void SwimMove(float effort)
        {
            if (!I) return;
            I.inWater = true; I.swimWant = Mathf.Clamp01(effort); I.swimFrame = Time.frameCount;
        }
        /// <summary>Out of the water: whatever water sound is still sounding dies away at once (a short fade, no click).</summary>
        public static void SwimStop() { if (I) { I.inWater = false; I.swimWant = 0; } }
        void SwimSound()
        {
            float dt = Time.unscaledDeltaTime;
            // (nobody has spoken for the swimmer for a few frames: a window is open, the game is paused; the water falls quiet)
            float want = inWater && Time.frameCount - swimFrame <= 3 ? swimWant : 0;
            swimLevel = Mathf.MoveTowards(swimLevel, want, (!inWater ? 7f : want > swimLevel ? 2.2f : 1.4f) * dt);
            if (swimLevel > 0.001f)
            {
                if (!swim.clip) { swim.clip = Clip("swim_loop"); swim.loop = true; }
                if (swim.clip && !swim.isPlaying)
                {
                    // (not from the same stroke every time)
                    swim.pitch = Random.Range(.96f, 1.04f); swim.time = Random.Range(0f, swim.clip.length * 0.9f); swim.Play();
                }
                swim.volume = SidSave.Settings.sfx * 0.34f * swimLevel;
            }
            else if (swim.isPlaying) swim.Stop();
            if (!inWater && plunge.isPlaying)
            {
                plungeFade = Mathf.MoveTowards(plungeFade, 0, 7f * dt);
                plunge.volume = SidSave.Settings.sfx * 0.4f * plungeFade;
                if (plungeFade <= 0) plunge.Stop();
            }
        }

        /// <summary>Apply the saved category levels to every live source now.  Update also calls this so sources
        /// continue to follow settings and the harbour-radio duck while scaled game time is stopped.</summary>
        public static void ApplySettings()
        {
            if (!I) return;
            var st = SidSave.Settings;
            I.sfx.volume = I.ui.volume = I.steps.volume = st.sfx;
            foreach (var pair in I.amb)
                pair.Value.volume = I.ambienceLevels.TryGetValue(pair.Key, out var level) ? level * st.ambience : 0;
            // (the harbour radio, where it plays, takes the soundtrack's place and hands it back)
            I.music.volume = I.musicFade * st.music * 0.6f * (1 - Mathf.Clamp01(I.RadioDuck)) * (1 - Mathf.Clamp01(I.ShowDuck));
        }

        /// <summary>Called by the world (about ten times a second) with context for the mix.</summary>
        public void Tick(float hours, float seaProximity, float habitat, float rain, bool indoors, float townBusy, bool room)
        {
            // fades step by the real time since the last tick: Tick runs at 10 Hz, and stepping by the frame time
            // made every fade frame-rate dependent (0 -> 0.7 rain took ~8 s at 60 fps, ~4 s at 30 fps)
            float now = Time.unscaledTime;
            tickDt = lastTick < 0 ? 0.1f : Mathf.Clamp(now - lastTick, 0f, 0.25f); lastTick = now;
            float day = SidneyDayCycle.IsNight(hours) ? 0f : 1f;
            float muffle = room ? 0.12f : indoors ? 0.35f : 1f;
            float outside = room || indoors ? 0 : 1;
            Set("amb_sea", surf.Sample(seaProximity * outside, now) * .29f);
            Set("amb_birds", birds.Sample(day * (1 - rain) * habitat * outside, now) * .22f);
            Set("amb_night", crickets.Sample((1 - day) * (1 - rain) * habitat * outside, now) * .15f);
            Set("amb_rain", rain * .55f * (room ? .17f : indoors ? .55f : 1f));
            Set("amb_town", townBusy * day * .15f * muffle);
            Set("amb_wind", (.045f + rain * .16f) * (room ? .04f : muffle));
            if (rainMuffle)
            {
                // under a roof the patter loses its hiss: a soft drum in a shop, a gentle patter in the cottage
                float want = room ? 650f : indoors ? 1500f : 22000f;
                float f = Mathf.Exp(Mathf.Lerp(Mathf.Log(rainMuffle.cutoffFrequency), Mathf.Log(want), 1 - Mathf.Exp(-tickDt * 4f)));
                rainMuffle.cutoffFrequency = f;
                rainMuffle.enabled = f < 20000f;
            }
        }
        void Set(string n, float v)
        {
            if (!amb.TryGetValue(n, out var s) || !s.clip) return;
            float level = ambienceLevels.TryGetValue(n, out var current) ? current : 0;
            level = Mathf.MoveTowards(level, v, tickDt * 0.5f);
            ambienceLevels[n] = level;
            s.volume = level * SidSave.Settings.ambience;
        }
    }

    /// <summary>A spatial effect whose live output follows the Effects slider, including while gameplay is paused.</summary>
    internal sealed class SidSpatialOneShot : MonoBehaviour
    {
        internal AudioSource Source;
        internal float Level;
        void Update()
        {
            if (!Source || !Source.isPlaying) { Destroy(gameObject); return; }
            Source.volume = Level * SidSave.Settings.sfx;
        }
    }
}
