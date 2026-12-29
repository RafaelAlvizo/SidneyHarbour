using System;
using System.Globalization;
using System.Linq;
using System.Collections.Generic;
using UnityEngine;

namespace SidneyHarbor.Game
{
    // Keep the legacy Tutorial slot so older saves retain the same location IDs.
    public enum SidKind { Mail, Board, Shop, Bed, Kitchen, Sewing, Seat, Npc, Fishing, Garden, Sink, Florist, Cafe, Thimble, Wardrobe, Landmark, Door, Market, Mailbox, Easel, Vehicle, Taxi, Pet, Plot, Decorate, Arcade, Restaurant, CoffeeShop, Chores, Garage, Library, Bank, Stitchery, DepartmentStore, Handshake, Job, HomeGarden, Tutorial, Visit, Mystery, Crab, Butterfly, Tv, Tea, Bookstore, Theater }


    /// <summary>Clock, day cycle, weather, layout data (points of interest), seats and the
    /// home lot.  One per scene.</summary>
    public class SidWorld : MonoBehaviour
    {
        public static SidWorld I;
        public Light sun;
        public float minutesPerSecond = 1.0f;     // accelerated clock for existing automated runs
        public bool clockRunning = true;
        public static bool UsesSidneyTime => !SidAccount.Automated;
        // B.C. has used UTC-7 year-round since March 2026. Keep the Monday-based day numbers
        // used by NPC schedules, with a range separate from the old save's simulated days.
        static readonly DateTime CalendarEpoch = new DateTime(1970, 1, 5);
        const int CalendarDayOne = 100003;
        internal const float RealMinutesPerSecond = 1f / 60f;
        internal const float LastMinuteOfDay = 1439.9999f;

        static bool IsCalendarDay(int day) => day >= CalendarDayOne && day - CalendarDayOne <= (DateTime.MaxValue - CalendarEpoch).Days;
        internal static string CalendarDate(int day) => IsCalendarDay(day)
            ? CalendarEpoch.AddDays(day - CalendarDayOne).ToString("dddd, MMMM d", CultureInfo.InvariantCulture)
            : null;

        // ---- the tutorial's town: the same sunny morning for every player, whatever the hour or the forecast
        internal const float TourMinutes = 10 * 60 + 30;
        float? beforeTour;
        /// <summary>Summer's slides open: half past ten and sunny, until ReleaseFromTour (nothing is saved meanwhile).</summary>
        internal void HoldForTour()
        {
            if (!beforeTour.HasValue) beforeTour = SidSave.State.minutes;
            SidSave.State.minutes = TourMinutes;
            RefreshSky();
        }
        internal void ReleaseFromTour()
        {
            if (!beforeTour.HasValue) return;
            SidSave.State.minutes = beforeTour.Value; beforeTour = null;
            RefreshSky();
        }
        void RefreshSky()
        {
            if (!weather) return;
            weather.Snap(); weather.ApplyLight(SidSave.State.Hours % 24f);
            cycleTimer = 0; lampTimer = 0; lampsSettled = true;
        }

        internal void SyncSidneyClock()
        {
            if (!UsesSidneyTime || !clockRunning || SidTutorial.Active ||
                ((SidOnline.InSession || SidOnline.Migrating) && !SidOnline.IsHost)) return;
            var now = DateTime.UtcNow.AddHours(-7);
            int day = CalendarDayOne + (now.Date - CalendarEpoch).Days;
            // Keep the date and the fractional minute on the same side of midnight.
            float minutes = Mathf.Min((float)now.TimeOfDay.TotalMinutes, LastMinuteOfDay);
            var s = SidSave.State;
            bool hadCalendar = IsCalendarDay(s.day);
            if (!hadCalendar || day < s.day)
            {
                // Keep this day's watering when a simulated save first takes on a calendar date.
                if (!hadCalendar)
                {
                    foreach (var plot in s.garden)
                        if (plot.watered == s.day) plot.watered = day;
                }
                s.day = day; s.minutes = minutes;
                StartDay(false);
            }
            else if (day > s.day) SidGame.I.MorningTogether(day, minutes, false);
            else s.minutes = minutes;
        }
        public Dictionary<string, object> layout;
        public List<Dictionary<string, object>> pois = new List<Dictionary<string, object>>();
        public Vector3 homeCenter, homeDoor, homeInside; public Vector2 homeSize; public float homeYaw, homeFloor;
        /// <summary>The walk-in starter cottage still stands.  SidneyCottageLot retired it (its lot is now plot P8, and a
        /// new life starts by choosing a home), so this is false in the current scene; the home_* points remain for the
        /// Bevan Avenue spawn, the community garden and old saves.</summary>
        public bool HasCottage { get; private set; }
        /// <summary>Cumulus cover and falling rain (0..1), kept by SidWeather for every reader (umbrellas, gardens, HUD...).
        /// Writing them directly still works (shot tours): the weather settles at the written values.</summary>
        public float cloud = 0.3f, rain;
        /// <summary>Showers planned for today (game hours, strength 0..1): light ~0.35, heavy ~0.9.</summary>
        public readonly List<(float from, float to, float strength)> showers = new List<(float, float, float)>();
        int plannedDay = -1; float baseCloud = 0.3f;
        public bool HeavyRain => rain > 0.6f;
        public static readonly string[] WeatherNames = { "Automatic forecast", "Sunny", "Light rain", "Heavy rain" };
        /// <summary>The weather in force: the Harbour Office's override when there is one, otherwise this save's choice.</summary>
        public int WeatherChoice => SidSlideTour.Locked ? 1 : AdminWeather > 0 ? AdminWeather : SavedWeatherChoice;
        /// <summary>The player's own choice (pause menu → Weather), kept while an override is on.</summary>
        public int SavedWeatherChoice => Mathf.Clamp(SidSave.State.weatherChoice, 0, 3);
        /// <summary>The Harbour Office's weather for every player (1 sunny, 2 light rain, 3 heavy rain; 0 = none), set by
        /// SidHarbourOffice from sidneyHarbor/live/weather.  Never saved: clearing it hands the sky back to the save.</summary>
        public int AdminWeather { get; private set; }
        float adminRain = -1;

        /// <summary>Apply or clear (choice 0) the office's override; snap = at once, otherwise the usual gradual change.
        /// rain = the shower's strength for a rain preset (inside the preset's band), or below 0 for the preset's own.</summary>
        public void SetAdminWeather(int choice, float rain, bool snap)
        {
            choice = Mathf.Clamp(choice, 0, 3);
            float r = choice >= 2 && rain >= 0 ? (choice == 2 ? Mathf.Clamp(rain, .15f, .55f) : Mathf.Clamp(rain, .6f, 1f)) : -1;
            if (choice == AdminWeather && Mathf.Approximately(r, adminRain)) return;
            AdminWeather = choice; adminRain = r;
            if (plannedDay != SidSave.State.day) PlanShowers();
            if (!weather) return;
            if (snap || !(SidGame.I && SidGame.I.Started)) { weather.Snap(); weather.ApplyLight(SidSave.State.Hours % 24f); cycleTimer = 0; }
            else weather.BeginTransition();
        }
        /// <summary>The state machine behind rain / cloud (Update 2.0): sky deck, wet streets, puddles, shelter.</summary>
        [NonSerialized] public SidWeather weather;

        /// <summary>Pick the town's weather (0 forecast, 1 sunny, 2 light rain, 3 heavy rain; saved).  Code callers
        /// (loading, tests) get it at once; the pause menu passes snap = false, and then the sky changes gradually:
        /// clouds gather first, the rain follows, and afterwards the streets dry slowly.</summary>
        public void SetWeatherChoice(int choice, bool save = true, bool snap = true)
        {
            SidSave.State.weatherChoice = Mathf.Clamp(choice, 0, 3);
            if (plannedDay != SidSave.State.day) PlanShowers();
            if (snap || !(SidGame.I && SidGame.I.Started))
            {
                weather.Snap();
                weather.ApplyLight(SidSave.State.Hours % 24f);
                cycleTimer = 0;
            }
            else weather.BeginTransition();
            if (save) SidSave.Save();
        }

        /// <summary>Where the sky is heading now: rain strength (returned), cumulus cover and the grey deck (0..1).
        /// The forecast closes the deck about half an hour (game time) before each shower and holds it until the
        /// shower ends, so rain never starts under a clear sky.</summary>
        public float WeatherTarget(out float clouds, out float overcast)
        {
            int choice = WeatherChoice;
            if (choice != 0)
            {
                clouds = choice == 1 ? .15f : choice == 2 ? .7f : .95f;
                overcast = choice == 1 ? 0 : choice == 2 ? .88f : 1f;
                if (AdminWeather > 1 && adminRain >= 0) return adminRain;          // the office tuned the shower's strength
                return choice == 1 ? 0 : choice == 2 ? .4f : .95f;
            }
            var s = SidSave.State;
            float target = ShowerAt(s.Hours % 24f, out float soon, out float coming);
            float fair = s.weather == 0 ? .06f : s.weather == 1 ? .15f : .23f;
            float deck = coming > 0 ? .96f : .73f;
            overcast = Mathf.Lerp(fair, deck, soon);
            clouds = Mathf.Lerp(baseCloud, coming > 0 ? .96f : .82f, soon);
            return target;
        }
        public float seaY = -1.7f;               // height of the sea surface (from the layout)
        public SidNavigationArea NavigationArea { get; private set; }
        float lampTimer, cycleTimer;
        /// <summary>The next lamp update applies at once (the first after loading): later ones ease in.</summary>
        bool lampsSettled = true;
        public event Action<int> OnNewDay;
        public ParticleSystem rainFx;
        List<Vector2> shore;
        Vector3 parkLawn;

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
                HasCottage = GameObject.Find("Sidney_Home");          // the cottage's town chunk
            }
            shore = layout.L("shore")?.Select(p => SidneyJson.ToV2(p as List<object>)).ToList() ?? new List<Vector2>();
            parkLawn = Poi("npc_spot", "park_lawn").V3("pos");
            seaY = layout.F("seaY", -1.7f);
            NavigationArea = new SidNavigationArea(layout.L("bounds"), FindObjectsByType<MeshFilter>(FindObjectsSortMode.None));
            SidWharfDeck.Ensure(seaY);                 // the floating deck beside the wharf and its gangway are solid (SH-053)
            if (!sun) sun = FindObjectsByType<Light>(FindObjectsSortMode.None).FirstOrDefault(l => l.type == LightType.Directional);
            // last, so the cottage footprint and the sea level are known when it sets up its shelters
            weather = GetComponent<SidWeather>(); if (!weather) weather = gameObject.AddComponent<SidWeather>();
        }

        void Start() => SidResidentialStreets.Build(this);

        // ------------------------------------------------------------ rain showers
        // Dry marine cloud banks alternate with clear spells. Rain is rolled separately
        // for each bank, keeping the same local forecast for everyone in a town.
        void PlanShowers()
        {
            var s = SidSave.State;
            plannedDay = s.day; showers.Clear();
            baseCloud = s.weather == 0 ? .18f : s.weather == 1 ? .28f : .36f;
            var random = new System.Random(s.day * 7349 + 11);
            float unit = UsesSidneyTime ? 1f / 60f : 1f / 12f;
            float from = -(float)random.NextDouble() * 7 * unit;
            while (from < 24)
            {
                float duration = (3.5f + (float)random.NextDouble() * 4.5f) * unit;
                float strength = 0;
                if (random.NextDouble() < .14 + .065 * s.weather)
                    strength = random.NextDouble() < .035 ? .86f : .13f + (float)random.NextDouble() * .15f;
                showers.Add((from, from + duration, strength));
                from += duration + (3 + (float)random.NextDouble() * 5) * unit;
            }
        }

        /// <summary>Rain strength wanted at this hour (with soft edges and a little gusting), and how close the
        /// next shower is (0..1: rising over the half hour before it, 1 while it lasts; for the clouds).</summary>
        public float ShowerAt(float h, out float soon) => ShowerAt(h, out soon, out _);
        /// <summary>As above; coming = the strength of that shower.</summary>
        public float ShowerAt(float h, out float soon, out float coming)
        {
            soon = 0; coming = 0; float best = 0;
            foreach (var (from, to, strength) in showers)
            {
                float ramp = Mathf.Min(.12f, (to - from) * .22f);
                float edge = Mathf.Clamp01((h - from) / ramp) * Mathf.Clamp01((to - h) / ramp);
                float gust = 0.85f + 0.15f * Mathf.PerlinNoise(h * 3f, from);
                best = Mathf.Max(best, strength * edge * gust);
                // (this used to drop to 0 once the shower began, so the clouds thinned just as the rain started)
                float shoulder = UsesSidneyTime ? .022f : .11f;
                float near = Mathf.SmoothStep(0, 1, 1 - Mathf.Max(0, Mathf.Max(from-h,h-to)) / shoulder);
                if (near > soon) { soon = near; coming = strength; }
            }
            return best;
        }

        public Dictionary<string, object> Poi(string kind, string id) => pois.FirstOrDefault(p => p.S("kind") == kind && p.S("id") == id);
        public IEnumerable<Dictionary<string, object>> Pois(string kind) => pois.Where(p => p.S("kind") == kind);

        /// <summary>Is a world position inside the player's cottage?</summary>
        public bool InHome(Vector3 p)
        {
            if (!HasCottage) return false;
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
            return best;
        }

        float HabitatAt(Vector3 position)
        {
            var p = new Vector2(position.x, position.z);
            float level = Mathf.Clamp01((40 - Vector2.Distance(p, new Vector2(parkLawn.x, parkLawn.z))) / 20);
            if (SidHousing.I)
                foreach (var plot in SidHousing.I.plots)
                    level = Mathf.Max(level, Mathf.Clamp01((32 - Vector2.Distance(p, plot.center)) / 18));
            foreach (var home in SidNeighbourHome.All)
                level = Mathf.Max(level, Mathf.Clamp01((30 - Vector2.Distance(p, home.lotCenter)) / 17));
            return level;
        }

        public void StartDay(bool snapWeather = true)
        {
            var s = SidSave.State;
            var rng = new System.Random(s.day * 7919);
            double r = rng.NextDouble();
            s.weather = s.day <= 2 ? 0 : r < 0.55 ? 0 : r < 0.8 ? 1 : 2;
            PlanShowers();
            // After sleep the sky settles behind the fade. At natural dawn, keep the ongoing weather transition.
            if (snapWeather) weather.Snap();
            OnNewDay?.Invoke(s.day);
        }

        /// <summary>Plan the showers again for the day and weather in the save (back home from a visit to another town).</summary>
        public void ReplanShowers() => PlanShowers();

        public void Sleep() { var s = SidSave.State; Sleep(s.day + 1, MorningMinutes(s.minutes)); }

        /// <summary>Move the clock to this time of the current town day (an admin's /timeset): the sun, sky and lamps
        /// follow at once.  The day doesn't change, so nothing daily (chores, gifts, rewards) refreshes.  Online, the
        /// host's town clock notices the change and carries it to everyone (SidNetPlayer.FollowTownClock).</summary>
        public void SetClock(float minutes)
        {
            var s = SidSave.State;
            s.minutes = UsesSidneyTime ? Mathf.Repeat(minutes, 24 * 60) : Mathf.Clamp(minutes, 7 * 60, 31 * 60 - 1);
            if (weather) weather.ApplyLight(s.Hours % 24f);
            cycleTimer = 0; lampTimer = 0; lampsSettled = true;
        }

        /// <summary>A town day runs from 7 am through the following night. Keep the extended hours used by saves
        /// and sleep, then roll over at 7 am without moving players or skipping any part of the lighting cycle.</summary>
        public static void NormalizeClock(ref int day, ref float minutes)
        {
            int days = Mathf.Max(0, Mathf.FloorToInt((minutes - 7 * 60) / (24 * 60)));
            day += days;
            minutes -= days * (24 * 60);
        }

        /// <summary>When you wake up after going to bed at this clock time: 7 am, or 8 am after a night past midnight.</summary>
        public static float MorningMinutes(float bedtime) => 7 * 60 + (bedtime > 24 * 60 ? 60 : 0);

        /// <summary>Wake up on this day at this time (online: the morning the host started for the whole town).</summary>
        public void Sleep(int day, float minutes, bool snapWeather = true)
        {
            var s = SidSave.State;
            int was = s.day;
            if (UsesSidneyTime && IsCalendarDay(day) && day > was) s.daysInSidney = s.DaysInSidney + 1;
            s.day = day; s.minutes = minutes;
            SidGarden.GrowAll();
            SidHomeGarden.Nights(day - was, s.weather == 2);      // (s.weather is still the night's day: StartDay picks the new one)
            StartDay(snapWeather);
            SidSave.Save();
        }

        void Update()
        {
            var s = SidSave.State;
            bool tour = SidSlideTour.Locked;           // (Summer's slides: the clock stands at TourMinutes)
            if (!tour && SidGame.I && SidGame.I.Started) SyncSidneyClock();
            if (!tour && !SidNetPlayer.FollowTownClock() && !UsesSidneyTime && clockRunning && SidGame.I && SidGame.I.ClockShouldRun)
            {
                int day = s.day;
                float minutes = s.minutes + Time.deltaTime * minutesPerSecond;
                NormalizeClock(ref day, ref minutes);
                if (day > s.day) SidGame.I.MorningTogether(day, minutes, false);
                else s.minutes = minutes;
            }
            if (plannedDay != s.day) PlanShowers();
            SidneyDayCycle.TickLamps(Time.deltaTime);
            // clouds gather before a shower, the rain follows, the streets dry after it (SidWeather)
            weather.Tick(Time.deltaTime);
            cycleTimer -= Time.deltaTime;
            if (cycleTimer <= 0)
            {
                cycleTimer = 0.1f;
                float h = s.Hours % 24f;
                float night = weather.ApplyLight(h);
                lampTimer -= 0.1f;
                if (lampTimer <= 0)
                {
                    lampTimer = 0.5f;
                    var cam = Camera.main;
                    SidneyDayCycle.UpdateLamps(SidneyDayCycle.Lamps, night, cam ? cam.transform.position : Vector3.zero, -1, lampsSettled);
                    lampsSettled = false;
                }
                var p = SidPlayer.I ? SidPlayer.I.transform.position : Vector3.zero;
                float sea = Mathf.Clamp01(1 - ShoreDistance(p) / 60f);
                bool indoors = SidPlayer.I && SidPlayer.I.Indoors;
                float busy = Mathf.Clamp01(1 - Mathf.Abs(p.z) / 60f) * Mathf.Clamp01((p.x + 330) / 100f);
                float habitat = HabitatAt(p);
                // a closed room (shop, lobby, plot house) hears the town and the rain only faintly; the cottage, muffled
                if (SidAudio.I) SidAudio.I.Tick(h, sea, habitat, rain, indoors, busy, weather.InRoom);
            }
        }
    }
}
