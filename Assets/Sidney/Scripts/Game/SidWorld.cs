using System;
using System.Linq;
using System.Collections.Generic;
using UnityEngine;

namespace SidneyHarbor.Game
{
    public enum SidKind { Mail, Board, Shop, Bed, Kitchen, Sewing, Seat, Npc, Fishing, Garden, Sink, Florist, Cafe, Thimble, Wardrobe, Landmark, Door, Market, Mailbox, Easel, Vehicle, Taxi, Pet, Plot, Decorate }


    /// <summary>Clock, day cycle, weather, layout data (points of interest), seats and the
    /// home lot.  One per scene.</summary>
    public class SidWorld : MonoBehaviour
    {
        public static SidWorld I;
        public Light sun;
        public float minutesPerSecond = 1.0f;     // 24 game hours = 24 real minutes
        public bool clockRunning = true;
        public Dictionary<string, object> layout;
        public List<Dictionary<string, object>> pois = new List<Dictionary<string, object>>();
        public Vector3 homeCenter, homeDoor, homeInside; public Vector2 homeSize; public float homeYaw, homeFloor;
        public float cloud = 0.3f, rain;
        /// <summary>Showers planned for today (game hours, strength 0..1): light ~0.35, heavy ~0.9.</summary>
        public readonly List<(float from, float to, float strength)> showers = new List<(float, float, float)>();
        int plannedDay = -1; float baseCloud = 0.3f; bool wasRaining, wasHeavy;
        public bool HeavyRain => rain > 0.6f;
        public static readonly string[] WeatherNames = { "Automatic forecast", "Sunny", "Light rain", "Heavy rain" };
        public int WeatherChoice => Mathf.Clamp(SidSave.State.weatherChoice, 0, 3);

        public void SetWeatherChoice(int choice, bool save = true)
        {
            SidSave.State.weatherChoice = Mathf.Clamp(choice, 0, 3);
            if (plannedDay != SidSave.State.day) PlanShowers();
            rain = WeatherTarget(out float clouds);
            cloud = clouds;
            Weather();
            SidneyDayCycle.Apply(SidSave.State.Hours % 24f, sun, cloud, rain);
            cycleTimer = 0;
            if (save) SidSave.Save();
        }

        float WeatherTarget(out float clouds)
        {
            int choice = WeatherChoice;
            if (choice != 0)
            {
                clouds = choice == 1 ? .15f : choice == 2 ? .7f : .95f;
                return choice == 1 ? 0 : choice == 2 ? .4f : .95f;
            }
            float target = ShowerAt(SidSave.State.Hours % 24f, out float soon);
            clouds = Mathf.Max(baseCloud, .5f * soon + .45f * Mathf.Max(target, rain) + (target > .6f ? .15f : 0));
            return target;
        }
        ParticleSystem splashes;
        public float seaY = -1.7f;               // height of the sea surface (from the layout)
        float lampTimer, cycleTimer;
        public event Action<int> OnNewDay;
        public ParticleSystem rainFx;
        List<Vector2> shore;

        void Awake()
        {
            I = this;
            var ta = Resources.Load<TextAsset>("sidney_layout");
            layout = (Dictionary<string, object>)SidneyJson.Parse(ta.text);
            foreach (var o in layout.L("pois")) pois.Add((Dictionary<string, object>)o);
            var home = Poi("home", "player_home");
            if (home != null)
            {
                homeDoor = home.V3("pos"); homeInside = home.V3("inside"); homeCenter = home.V3("center"); homeYaw = home.F("yaw") - 180;
                var sz = home.L("size"); homeSize = new Vector2((float)(double)sz[0], (float)(double)sz[1]); homeFloor = home.F("floor");
            }
            shore = layout.L("shore")?.Select(p => SidneyJson.ToV2(p as List<object>)).ToList() ?? new List<Vector2>();
            seaY = layout.F("seaY", -1.7f);
            if (!sun) sun = FindObjectsByType<Light>(FindObjectsSortMode.None).FirstOrDefault(l => l.type == LightType.Directional);
        }

        // ------------------------------------------------------------ rain showers
        /// <summary>Plan today's showers from the day number: sunny days now and then get a light shower,
        /// cloudy days one or two (sometimes heavy), rainy days several, often heavy.</summary>
        void PlanShowers()
        {
            var s = SidSave.State; if (s == null) return;
            plannedDay = s.day; showers.Clear();
            baseCloud = s.weather == 0 ? 0.25f : s.weather == 1 ? 0.6f : 0.75f;
            var r = new System.Random(s.day * 7349 + 11);
            int n = s.weather == 0 ? (r.NextDouble() < 0.4 ? 1 : 0) : s.weather == 1 ? 1 + (r.NextDouble() < 0.4 ? 1 : 0) : 2 + r.Next(3);
            for (int i = 0; i < n; i++)
            {
                bool heavy = s.weather == 0 ? false : r.NextDouble() < (s.weather == 2 ? 0.55 : 0.25);
                float from = 8.5f + (float)r.NextDouble() * 12.5f;
                float len = heavy ? 0.5f + (float)r.NextDouble() * 0.7f : 0.4f + (float)r.NextDouble() * 1.1f;
                float strength = heavy ? 0.85f + (float)r.NextDouble() * 0.15f : 0.28f + (float)r.NextDouble() * 0.17f;
                if (showers.Any(x => from < x.to + 0.4f && from + len > x.from - 0.4f)) continue;
                showers.Add((from, from + len, strength));
            }
        }

        /// <summary>Rain strength wanted at this hour (with soft edges and a little gusting), and how close
        /// the next shower is (0..1, for the clouds).</summary>
        public float ShowerAt(float h, out float soon)
        {
            soon = 0; float best = 0;
            foreach (var (from, to, strength) in showers)
            {
                float edge = Mathf.Clamp01((h - from) / 0.15f) * Mathf.Clamp01((to - h) / 0.15f);
                float gust = 0.85f + 0.15f * Mathf.PerlinNoise(h * 3f, from);
                best = Mathf.Max(best, strength * edge * gust);
                if (h < from) soon = Mathf.Max(soon, Mathf.Clamp01(1 - (from - h) / 0.5f));
            }
            return best;
        }

        void Weather()
        {
            bool inside = SidPlayer.I && SidPlayer.I.InInterior;
            if (rainFx)
            {
                var em = rainFx.emission; em.rateOverTime = inside ? 0 : rain * rain * 2600 + rain * 400;
                var main = rainFx.main; main.startSpeed = 13f + rain * 7f; main.startSize = 0.022f;
                // drops falling right past the lens must not turn into giant bars
                var pr = rainFx.GetComponent<ParticleSystemRenderer>(); if (pr) { pr.maxParticleSize = 0.0045f; pr.lengthScale = 3.5f + rain * 1.5f; }
                var cam = Camera.main; if (cam) rainFx.transform.position = cam.transform.position + Vector3.up * 8;
                if (!splashes) splashes = MakeSplashes();
                if (splashes)
                {
                    var se = splashes.emission; se.rateOverTime = inside || rain < 0.25f ? 0 : (rain - 0.2f) * 900;
                    var p = SidPlayer.I ? SidPlayer.I.transform.position : (cam ? cam.transform.position : Vector3.zero);
                    splashes.transform.position = new Vector3(p.x, p.y + 0.05f, p.z);
                }
            }
            // let the player know when a shower starts
            bool raining = rain > 0.15f, heavy = rain > 0.65f;
            if (SidHUD.I && SidGame.I && SidGame.I.Mode == SidGame.GameMode.Play)
            {
                if (raining && !wasRaining) SidHUD.I.Toast(heavy || ShowerAt(SidSave.State.Hours % 24f, out _) > 0.6f ? "Heavy rain rolling in! Out come the umbrellas." : "A light shower drifts over the harbour.", SidUI.Sea, 4);
                else if (heavy && !wasHeavy && wasRaining) SidHUD.I.Toast("It's pouring now!", SidUI.Sea, 3);
                else if (!raining && wasRaining) SidHUD.I.Toast("The rain's passing. Look, the sun!", SidUI.Gold, 3);
            }
            wasRaining = raining; wasHeavy = heavy;
        }

        /// <summary>Little splash rings around you on the ground when it rains hard.</summary>
        ParticleSystem MakeSplashes()
        {
            var go = new GameObject("Rain splashes"); go.transform.SetParent(transform, false);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main; main.startLifetime = new ParticleSystem.MinMaxCurve(0.18f, 0.3f); main.startSpeed = new ParticleSystem.MinMaxCurve(0.4f, 0.9f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.05f, 0.11f); main.maxParticles = 600; main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.gravityModifier = 1.2f; main.startColor = new Color(0.85f, 0.9f, 0.97f, 0.45f);
            var shape = ps.shape; shape.shapeType = ParticleSystemShapeType.Box; shape.scale = new Vector3(26, 0.05f, 26); shape.rotation = Vector3.zero;
            var em = ps.emission; em.rateOverTime = 0;
            var col = ps.colorOverLifetime; col.enabled = true;
            var g = new Gradient(); g.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(Color.white, 1) }, new[] { new GradientAlphaKey(0.6f, 0), new GradientAlphaKey(0, 1) });
            col.color = g;
            var r = go.GetComponent<ParticleSystemRenderer>(); r.renderMode = ParticleSystemRenderMode.Billboard;
            if (rainFx) r.sharedMaterial = rainFx.GetComponent<ParticleSystemRenderer>().sharedMaterial;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; r.receiveShadows = false;
            ps.Play();
            return ps;
        }

        public Dictionary<string, object> Poi(string kind, string id) => pois.FirstOrDefault(p => p.S("kind") == kind && p.S("id") == id);
        public IEnumerable<Dictionary<string, object>> Pois(string kind) => pois.Where(p => p.S("kind") == kind);

        /// <summary>Is a world position inside the player's cottage?</summary>
        public bool InHome(Vector3 p)
        {
            var local = Quaternion.Euler(0, -homeYaw, 0) * (p - homeCenter);
            return Mathf.Abs(local.x) < homeSize.x / 2 + 0.05f && Mathf.Abs(local.z) < homeSize.y / 2 + 0.05f && p.y > homeFloor - 0.4f && p.y < homeFloor + 2.6f;
        }

        public float ShoreDistance(Vector3 p)
        {
            float best = 1e9f; var q = new Vector2(p.x, p.z);
            for (int i = 0; i + 1 < shore.Count; i++)
            {
                var a = shore[i]; var b = shore[i + 1]; var ab = b - a;
                float t = Mathf.Clamp01(Vector2.Dot(q - a, ab) / Mathf.Max(ab.sqrMagnitude, 1e-4f));
                best = Mathf.Min(best, Vector2.Distance(q, a + ab * t));
            }
            return p.x > 8 ? 0 : best;
        }

        public void StartDay()
        {
            var s = SidSave.State;
            var rng = new System.Random(s.day * 7919);
            double r = rng.NextDouble();
            s.weather = s.day <= 2 ? 0 : r < 0.55 ? 0 : r < 0.8 ? 1 : 2;
            cloud = s.weather == 0 ? 0.25f : s.weather == 1 ? 0.65f : 0.85f;
            rain = 0;
            PlanShowers();
            if (WeatherChoice != 0) { rain = WeatherTarget(out float clouds); cloud = clouds; }
            OnNewDay?.Invoke(s.day);
        }

        public void Sleep()
        {
            var s = SidSave.State;
            bool late = s.minutes > 24 * 60;
            s.day++; s.minutes = 7 * 60 + (late ? 60 : 0);
            SidGarden.GrowAll();
            StartDay();
            SidSave.Save();
        }

        void Update()
        {
            var s = SidSave.State;
            if (clockRunning && SidGame.I && SidGame.I.ClockShouldRun)
            {
                s.minutes += Time.deltaTime * minutesPerSecond;
                if (s.minutes >= 26 * 60) SidGame.I.PassOut();
            }
            if (plannedDay != s.day) PlanShowers();
            float target = WeatherTarget(out float targetCloud);
            rain = Mathf.MoveTowards(rain, target, Time.deltaTime * 0.06f);
            // clouds gather before a shower and thin out after it
            cloud = Mathf.MoveTowards(cloud, targetCloud, Time.deltaTime * 0.03f);
            Weather();
            cycleTimer -= Time.deltaTime;
            if (cycleTimer <= 0)
            {
                cycleTimer = 0.1f;
                float h = s.Hours % 24f;
                float night = SidneyDayCycle.Apply(h, sun, cloud, rain);
                lampTimer -= 0.1f;
                if (lampTimer <= 0)
                {
                    lampTimer = 1f;
                    var cam = Camera.main;
                    SidneyDayCycle.UpdateLamps(SidneyDayCycle.Lamps, night, cam ? cam.transform.position : Vector3.zero);
                }
                var p = SidPlayer.I ? SidPlayer.I.transform.position : Vector3.zero;
                float sea = Mathf.Clamp01(1 - ShoreDistance(p) / 60f);
                bool indoors = SidPlayer.I && SidPlayer.I.Indoors;
                float busy = Mathf.Clamp01(1 - Mathf.Abs(p.z) / 60f) * Mathf.Clamp01((p.x + 330) / 100f);
                if (SidAudio.I) SidAudio.I.Tick(h, sea, rain, indoors, busy);
            }
        }
    }
}
