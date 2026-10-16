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
        [Range(0, 1)] public float overcast;
        public float Night { get; private set; }
        public static readonly List<SidneyLamp> Lamps = new List<SidneyLamp>();
        float refresh;
        static readonly int NightId = Shader.PropertyToID("_SidneyNight"), CloudId = Shader.PropertyToID("_SidneyCloud"), RainId = Shader.PropertyToID("_SidneyRain"), WindId = Shader.PropertyToID("_SidneyWind");
        static readonly int OvercastId = Shader.PropertyToID("_SidneyOvercast"), WetId = Shader.PropertyToID("_SidneyWet"), PuddleId = Shader.PropertyToID("_SidneyPuddle");

        /// <summary>Weather for the light (Update 2.0).  overcast = the grey cloud deck (0..1, leads the rain);
        /// wet / puddle = street wetness and puddle growth (lag behind the rain, dry slowly); interior = 1 while
        /// the player is inside a closed room (shops, plot houses), which then keeps its own fixed, warm ambient.</summary>
        public struct Sky { public float cloud, rain, overcast, wet, puddle, interior; }

        void Awake() { Instance = this; if (!sun) sun = RenderSettings.sun; }
        void Update()
        {
            refresh -= Time.unscaledDeltaTime;
            if (refresh > 0) return;
            refresh = .2f;
            Night = Apply(hours, sun, new Sky { cloud = cloud, rain = rain, overcast = Mathf.Max(overcast, Legacy(cloud, rain)), wet = rain });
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
        /// <summary>Overcast implied by plain cloud/rain numbers (editor renders and old callers): none on a normal day.</summary>
        static float Legacy(float cloud, float rain) => Mathf.Max(Mathf.InverseLerp(.6f, 1f, cloud), rain);

        /// <summary>Returns night factor 0..1.  (Kept for editor renders and old callers; same look as before on a
        /// clear day.)</summary>
        public static float Apply(float hours, Light sun, float cloud, float rain = 0)
            => Apply(hours, sun, new Sky { cloud = cloud, rain = rain, overcast = Legacy(cloud, rain), wet = rain });

        /// <summary>Returns night factor 0..1.  Every overcast / interior term fades to the clear-day value at 0,
        /// so a sunny day looks exactly as it always has.</summary>
        public static float Apply(float hours, Light sun, Sky w)
        {
            const float rise = 6.4f, set = 20.1f, maxElev = 54f;
            float oc = Mathf.Clamp01(w.overcast), inside = Mathf.Clamp01(w.interior);
            float dayT = (hours - rise) / (set - rise);
            float elev = Mathf.Sin(Mathf.Clamp(dayT, -0.25f, 1.25f) * Mathf.PI) * maxElev;
            if (dayT < 0 || dayT > 1) elev = -Mathf.Min(18, Mathf.Abs(dayT < 0 ? dayT : dayT - 1) * 120);
            float azimuth = Mathf.Lerp(70, 290, Mathf.Clamp01(dayT)); // degrees from north, clockwise
            var dir = Quaternion.Euler(-elev, azimuth, 0) * Vector3.forward; // direction towards the sun
            float night = Mathf.Clamp01(1 - (elev + 6) / 10f);
            // a long, warm golden hour (the storybook look of the references); muted under a full deck
            float golden = Mathf.Clamp01(1 - Mathf.Abs(elev - 7) / 26f) * (1 - night) * (1 - .7f * oc);
            if (sun)
            {
                bool moon = elev < -2;
                var lightDir = moon ? Quaternion.Euler(38, azimuth + 160, 0) * Vector3.forward : dir;
                sun.transform.rotation = Quaternion.LookRotation(-lightDir);
                Color day = new Color(1f, .92f, .78f), gold = new Color(1f, .7f, .45f), moonC = new Color(.62f, .7f, 1f);
                sun.color = Color.Lerp(moon ? moonC : Color.Lerp(day, gold, golden), new Color(.86f, .88f, .93f), oc * .7f);
                float clear = 1 - w.cloud * .4f - w.rain * .25f;
                // quality pass: a little less peak sun and firmer (still soft) shadows, so sunlit walls
                // stop clipping to white and buildings, trees and people read with real depth.
                // Update 2.0: under the deck the sun becomes a soft top light (the old 0.62 -> 0.50 shadow
                // strength left crisp sunny shadows in heavy rain); the brighter grey ambient carries the scene.
                sun.intensity = moon ? .55f * (1 - .6f * oc) : Mathf.Lerp(.6f, 1.5f, Mathf.Clamp01(elev / 20f)) * Mathf.Lerp(clear, .36f, oc);
                sun.shadowStrength = moon ? .35f * (1 - .6f * oc) : Mathf.Lerp(Mathf.Lerp(.42f, .64f, clear), .14f, oc);
                // a closed room (all of them sit below the town) never sees the sky: with partial shadow strength the
                // sun used to leak 35-65 % through the shells, so rooms changed with the hour and the weather
                sun.intensity *= 1 - inside;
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
            Color sky = Color.Lerp(skyNight, Color.Lerp(skyDay, skyGold, golden), dayAmt) * (1 - w.rain * .15f);
            Color eq = Color.Lerp(eqNight, Color.Lerp(eqDay, eqGold, golden), dayAmt);
            Color gr = Color.Lerp(grNight, grDay, dayAmt);
            Color fog = Color.Lerp(new Color(.16f, .19f, .36f), Color.Lerp(new Color(.62f, .8f, .95f), new Color(.98f, .72f, .62f), golden), dayAmt);
            // overcast: a soft, even grey-blue light from the whole sky (slightly brighter overall, since the sun is
            // mostly gone) and a grey haze; nights stay a friendly (greyer) blue
            sky = Color.Lerp(sky, Color.Lerp(new Color(.22f, .25f, .42f), new Color(.72f, .75f, .82f), dayAmt), oc);
            eq = Color.Lerp(eq, Color.Lerp(new Color(.19f, .21f, .33f), new Color(.70f, .70f, .71f), dayAmt), oc);
            gr = Color.Lerp(gr, Color.Lerp(new Color(.12f, .12f, .18f), new Color(.47f, .46f, .43f), dayAmt), oc);
            fog = Color.Lerp(fog, Color.Lerp(new Color(.16f, .18f, .28f), new Color(.71f, .74f, .79f), dayAmt), oc);
            float fogDensity = Mathf.Lerp(.00045f, .0016f, Mathf.Max(w.rain, w.cloud * .4f)) + night * .0003f + oc * w.rain * .001f;
            // inside a closed room: the same warm, even light at any hour and in any weather (its lamps do the rest);
            // a little brighter than a day's ambient, since no sun reaches in
            sky = Color.Lerp(sky, new Color(.86f, .82f, .76f), inside);
            eq = Color.Lerp(eq, new Color(.80f, .74f, .67f), inside);
            gr = Color.Lerp(gr, new Color(.56f, .51f, .45f), inside);
            RenderSettings.ambientSkyColor = sky;
            RenderSettings.ambientEquatorColor = eq;
            RenderSettings.ambientGroundColor = gr;
            RenderSettings.fogColor = fog;
            RenderSettings.fogDensity = Mathf.Lerp(fogDensity, .00045f, inside);
            Shader.SetGlobalFloat(NightId, night);
            Shader.SetGlobalFloat(CloudId, w.cloud - .35f);
            Shader.SetGlobalFloat(RainId, w.rain);
            Shader.SetGlobalFloat(WindId, .15f + w.rain * .4f + w.cloud * .2f);
            Shader.SetGlobalFloat(OvercastId, oc);
            Shader.SetGlobalFloat(WetId, Mathf.Clamp01(w.wet));
            Shader.SetGlobalFloat(PuddleId, Mathf.Clamp01(w.puddle));
            RenderSettings.reflectionIntensity = Mathf.Lerp(Mathf.Lerp(.45f, .85f, dayAmt) * Mathf.Lerp(1, .85f, oc), .7f, inside);
            return night;
        }
    }
}
