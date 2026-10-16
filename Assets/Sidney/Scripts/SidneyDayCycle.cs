using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace SidneyHarbor
{
    /// <summary>Sun, moon, sky, ambient light, fog and street lights for a given hour.
    /// Sidney sits at 48.6 N: the sun rises over Haro Strait (east) and sets behind
    /// the Saanich hills (west).</summary>
    public class SidneyDayCycle : MonoBehaviour
    {
        public static SidneyDayCycle Instance { get; private set; }
        public Light sun;
        [Range(0, 24)] public float hours = 10;
        [Range(0, 1)] public float cloud = .35f;
        [Range(0, 1)] public float rain;
        public float Night { get; private set; }
        public static readonly List<SidneyLamp> Lamps = new List<SidneyLamp>();
        float refresh;
        static readonly int NightId = Shader.PropertyToID("_SidneyNight"), CloudId = Shader.PropertyToID("_SidneyCloud"), RainId = Shader.PropertyToID("_SidneyRain"), WindId = Shader.PropertyToID("_SidneyWind");

        void Awake() { Instance = this; if (!sun) sun = RenderSettings.sun; }
        void Update()
        {
            refresh -= Time.unscaledDeltaTime;
            if (refresh > 0) return;
            refresh = .2f;
            Night = Apply(hours, sun, cloud, rain);
            lampTimer -= .2f;
            if (lampTimer <= 0) { lampTimer = 1f; var cam = Camera.main; UpdateLamps(Lamps, Night, cam ? cam.transform.position : Vector3.zero); }
        }
        float lampTimer;

        /// <summary>Switches on the nearest street lamps after dusk (deferred lights are capped for performance).</summary>
        public static void UpdateLamps(IList<SidneyLamp> lamps, float night, Vector3 viewer, int maxLights = 24)
        {
            bool on = night > .35f;
            if (!on) { foreach (var l in lamps) if (l) l.Set(false, night); return; }
            var sorted = new List<SidneyLamp>(lamps);
            sorted.RemoveAll(l => !l);
            sorted.Sort((a, b) => (a.transform.position - viewer).sqrMagnitude.CompareTo((b.transform.position - viewer).sqrMagnitude));
            for (int i = 0; i < sorted.Count; i++) sorted[i].Set(i < maxLights, night);
        }

        static Color Lerp3(Color a, Color b, Color c, float t) => t < .5f ? Color.Lerp(a, b, t * 2) : Color.Lerp(b, c, t * 2 - 1);

        /// <summary>Returns night factor 0..1.</summary>
        public static float Apply(float hours, Light sun, float cloud, float rain = 0)
        {
            const float rise = 6.4f, set = 20.1f, maxElev = 54f;
            float dayT = (hours - rise) / (set - rise);
            float elev = Mathf.Sin(Mathf.Clamp(dayT, -0.25f, 1.25f) * Mathf.PI) * maxElev;
            if (dayT < 0 || dayT > 1) elev = -Mathf.Min(18, Mathf.Abs(dayT < 0 ? dayT : dayT - 1) * 120);
            float azimuth = Mathf.Lerp(70, 290, Mathf.Clamp01(dayT)); // degrees from north, clockwise
            var dir = Quaternion.Euler(-elev, azimuth, 0) * Vector3.forward; // direction towards the sun
            float night = Mathf.Clamp01(1 - (elev + 6) / 10f);
            // a long, warm golden hour (the storybook look of the references)
            float golden = Mathf.Clamp01(1 - Mathf.Abs(elev - 7) / 26f) * (1 - night);
            if (sun)
            {
                bool moon = elev < -2;
                var lightDir = moon ? Quaternion.Euler(38, azimuth + 160, 0) * Vector3.forward : dir;
                sun.transform.rotation = Quaternion.LookRotation(-lightDir);
                Color day = new Color(1f, .92f, .78f), gold = new Color(1f, .7f, .45f), moonC = new Color(.62f, .7f, 1f);
                sun.color = moon ? moonC : Color.Lerp(day, gold, golden);
                float clear = 1 - cloud * .4f - rain * .25f;
                // quality pass: a little less peak sun and firmer (still soft) shadows, so sunlit walls
                // stop clipping to white and buildings, trees and people read with real depth
                sun.intensity = moon ? .55f : Mathf.Lerp(.6f, 1.5f, Mathf.Clamp01(elev / 20f)) * clear;
                sun.shadowStrength = moon ? .35f : Mathf.Lerp(.42f, .64f, clear);
                // The small storybook bodies need close contact shadows at feet and seats.
                sun.shadowBias = .025f;
                sun.shadowNormalBias = .12f;
            }
            // bright, pastel ambient: sky blue from above, warm bounce from below, friendly blue nights
            Color skyDay = new Color(.66f, .76f, .96f), skyGold = new Color(.9f, .7f, .74f), skyNight = new Color(.26f, .30f, .55f);
            Color eqDay = new Color(.76f, .72f, .67f), eqGold = new Color(.95f, .68f, .52f), eqNight = new Color(.2f, .22f, .38f);
            Color grDay = new Color(.54f, .5f, .4f), grNight = new Color(.12f, .12f, .2f);
            RenderSettings.ambientMode = AmbientMode.Trilight;
            float dayAmt = 1 - night;
            RenderSettings.ambientSkyColor = Color.Lerp(skyNight, Color.Lerp(skyDay, skyGold, golden), dayAmt) * (1 - rain * .15f);
            RenderSettings.ambientEquatorColor = Color.Lerp(eqNight, Color.Lerp(eqDay, eqGold, golden), dayAmt);
            RenderSettings.ambientGroundColor = Color.Lerp(grNight, grDay, dayAmt);
            RenderSettings.fogColor = Color.Lerp(new Color(.16f, .19f, .36f), Color.Lerp(new Color(.62f, .8f, .95f), new Color(.98f, .72f, .62f), golden), dayAmt);
            RenderSettings.fogDensity = Mathf.Lerp(.00045f, .0016f, Mathf.Max(rain, cloud * .4f)) + night * .0003f;
            Shader.SetGlobalFloat(NightId, night);
            Shader.SetGlobalFloat(CloudId, cloud - .35f);
            Shader.SetGlobalFloat(RainId, rain);
            Shader.SetGlobalFloat(WindId, .15f + rain * .4f + cloud * .2f);
            RenderSettings.reflectionIntensity = Mathf.Lerp(.45f, .85f, dayAmt);
            return night;
        }
    }
}
