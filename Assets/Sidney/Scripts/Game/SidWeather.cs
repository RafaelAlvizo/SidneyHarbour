using UnityEngine;
using UnityEngine.Rendering.PostProcessing;

namespace SidneyHarbor.Game
{
    /// <summary>Update 2.0 weather: one state machine for the sky, the rain, wet streets and puddles, and the
    /// shelter of rooms and the cottage.  Added at runtime by SidWorld (no scene rebuild needed), ticked by it.
    ///   Clear -> Gathering (the grey deck closes over ~25 s) -> Raining (only once the deck is over 0.7; ramps
    ///   over ~10 s) -> Easing (the rain stops first, then the deck thins) -> Drying (streets dry over minutes,
    ///   puddles last longest) -> Clear.
    /// SidWorld.rain / cloud stay the numbers every older reader uses (umbrellas, gardens, HUD...); the light,
    /// the sky, the street shader, the rain volume, the colour grade and the audio all follow this.
    /// Snaps (loading, a new day, tests) jump straight to the settled state; a pause-menu choice transitions at
    /// a brisker pace than the forecast's own showers.</summary>
    [DefaultExecutionOrder(1000)]          // LateUpdate after SidCamera: the rain volume follows the camera's final pose
    public class SidWeather : MonoBehaviour
    {
        public static SidWeather I;
        public enum Phase { Clear, Gathering, Raining, Easing, Drying }

        public Phase State { get; private set; }
        /// <summary>Storybook cumulus cover 0..1 (SidWorld.cloud).</summary>
        public float Cloud { get; private set; }
        /// <summary>The grey cloud deck 0..1: leads the rain, lingers after it.</summary>
        public float Overcast { get; private set; }
        /// <summary>Rain falling now 0..1 (SidWorld.rain).</summary>
        public float Rain { get; private set; }
        /// <summary>Street wetness 0..1: soaks in over ~half a minute, dries over a couple of minutes.</summary>
        public float Wet { get; private set; }
        /// <summary>Puddle growth 0..1: follows the wetness more slowly and lasts the longest.</summary>
        public float Puddle { get; private set; }
        public float TargetRain { get; private set; }
        public float TargetCloud { get; private set; }
        public float TargetOvercast { get; private set; }
        /// <summary>Inside a closed room (shops, lobbies, plot houses): no rain, no wet, the room's own warm light.</summary>
        public bool InRoom { get; private set; }
        /// <summary>Inside the walk-in cottage: the rain keeps falling all round it, never into it, and sounds muffled.</summary>
        public bool InCottage { get; private set; }
        /// <summary>Diagnostic latch for tests: rain ever fell while the deck was still open (must stay false).</summary>
        public bool RainedUnderClearSky { get; private set; }
        /// <summary>Night factor from the last light update.</summary>
        public float Night { get; private set; }
        public int DropsAlive => fx ? fx.particleCount : 0;
        public float EmissionRate => lastRate < 0 ? 0 : lastRate;
        public bool TransitionPending => fast;
        /// <summary>Visiting a friend: their sky is followed (their weather choice, HostChoice), not this save's.</summary>
        public bool FollowingHost => netUntil > Time.unscaledTime;
        public int HostChoice => FollowingHost ? Mathf.Clamp(netChoice, 0, 3) : -1;

        public SidneyDayCycle.Sky Sky => new SidneyDayCycle.Sky { cloud = Cloud, rain = Rain, overcast = Overcast, wet = Wet, puddle = Puddle, interior = InRoom ? 1 : 0 };

        // natural pace (seconds); a menu choice runs the sky FastPace times quicker until it has settled
        const float GatherTime = 25, ClearTime = 40, RainIn = 10, RainOut = 12, CloudTime = 30, SoakTime = 30, DryTime = 150, PoolTime = 70, PoolDryTime = 240;
        const float FastPace = 2.5f, OpenDeck = 0.7f;

        SidWorld world;
        SidCoastalPilot coastalPilot;
        ParticleSystem fx;
        bool fast; float fastUntil;
        float written = -1, writtenCloud = -1;
        bool wasRaining, wasHeavy, wasGathering, lightDirty;
        // rain volume
        Vector3 lastCam, camVel, windSet; bool prewarm = true, fxCleared, hasCam; float lastRate = -1, windTimer;
        // co-op: the host's targets while they keep arriving
        float netUntil = -1; int netChoice = -1; float netRain, netCloud, netOver;
        // colour grade
        PostProcessVolume post; ColorGrading grade;
        // night grade (night lighting pass): cool moonlit shadows, warm lamplight highlights, soft halos round the lamps
        PostProcessVolume nightPost;
        // shelters (dry boxes) shared by Sidney/Lit (wetness) and Sidney/Rain (drops)
        readonly Vector4[] dryA = new Vector4[4], dryB = new Vector4[4], dryC = new Vector4[4];
        float rainTop; bool hasHome;
        static readonly int TintId = Shader.PropertyToID("_SidneyRainTint"), SeaId = Shader.PropertyToID("_SidneySeaY");
        static readonly int DryAId = Shader.PropertyToID("_SidneyDryA"), DryBId = Shader.PropertyToID("_SidneyDryB"), DryCId = Shader.PropertyToID("_SidneyDryC");

        void Awake()
        {
            I = this;
            world = GetComponent<SidWorld>();
            coastalPilot = GetComponent<SidCoastalPilot>();
            SidRoom.Changed += OnRoomChanged;
            Cloud = world ? world.cloud : 0.3f; Rain = world ? world.rain : 0;
        }

        void OnDestroy()
        {
            SidRoom.Changed -= OnRoomChanged;
            if (post) RuntimeUtilities.DestroyVolume(post, true, true);
            if (nightPost) RuntimeUtilities.DestroyVolume(nightPost, true, true);
            if (grade) Destroy(grade);
            if (I == this) I = null;
        }

        void Start()
        {
            SetupShelters();
            SetupRain();
            SetupGrade();
            SetupNightGrade();
            lightDirty = true;
        }

        void OnRoomChanged(SidRoom room, bool loaded) { lightDirty = true; }

        // ------------------------------------------------------------ state machine
        /// <summary>Advance the weather (SidWorld.Update, scaled time: the pause menu freezes the sky with the clock).</summary>
        public void Tick(float dt)
        {
            if (!world) return;
            AdoptExternalWrites();
            float tRain = Targets(out float tCloud, out float tOver);
            TargetRain = tRain; TargetCloud = tCloud; TargetOvercast = tOver;
            float k = dt * (fast ? FastPace : 1);
            // the deck gathers ahead of the rain, holds while it falls, and thins only once the rain has eased
            float deck = tOver;
            if (Rain > 0.05f) deck = Mathf.Max(deck, Mathf.Min(Overcast, DeckFor(Rain)));
            Overcast = Mathf.MoveTowards(Overcast, deck, k / (deck > Overcast ? GatherTime : ClearTime));
            Cloud = Mathf.MoveTowards(Cloud, tCloud, k / CloudTime);
            // rain only ever falls from a closed deck
            float gate = Overcast >= OpenDeck ? tRain : 0;
            float span = Mathf.Max(0.3f, Mathf.Max(gate, Rain));
            Rain = Mathf.MoveTowards(Rain, gate, k * span / (gate > Rain ? RainIn : RainOut));
            if (Rain > 0.02f && Overcast < OpenDeck - 0.05f) RainedUnderClearSky = true;
            // streets soak quickly and dry slowly (slower still under a grey sky); puddles lag both ways
            if (Rain > 0.02f) Wet = Mathf.Min(1, Wet + dt * (0.35f + Rain) / SoakTime);
            else Wet = Mathf.Max(0, Wet - dt / DryTime * Mathf.Lerp(1.3f, 0.6f, Overcast));
            float pool = Rain > 0.02f ? PoolFor(Rain) * Mathf.InverseLerp(0.45f, 1f, Wet) : 0;
            Puddle = Mathf.MoveTowards(Puddle, pool, dt / (pool > Puddle ? PoolTime : PoolDryTime));
            State = Classify(tRain, tOver);
            if (fast && (Time.time > fastUntil || (Mathf.Abs(Overcast - deck) < 0.01f && Mathf.Abs(Rain - gate) < 0.01f && Mathf.Abs(Cloud - tCloud) < 0.01f))) fast = false;
            Publish();
            Toasts();
        }

        /// <summary>Jump straight to the settled weather for now (loading, a new day, tests): wet streets and
        /// grown puddles if it is raining, dry otherwise.</summary>
        public void Snap()
        {
            if (!world) return;
            float tRain = Targets(out float tCloud, out float tOver);
            TargetRain = tRain; TargetCloud = tCloud; TargetOvercast = tOver;
            SettleAt(tRain, tCloud, tOver);
        }

        void SettleAt(float rain, float cloud, float over)
        {
            Rain = Mathf.Clamp01(rain); Cloud = Mathf.Clamp01(cloud);
            Overcast = Rain > 0.02f ? Mathf.Max(over, DeckFor(Rain)) : Mathf.Clamp01(over);
            bool raining = Rain > 0.02f;
            Wet = raining ? 1 : 0; Puddle = raining ? PoolFor(Rain) : 0;
            fast = false;
            State = Classify(TargetRain, TargetOvercast);
            wasRaining = Rain > 0.15f; wasHeavy = Rain > 0.65f; wasGathering = State == Phase.Gathering;
            Publish();
            prewarm = true; lightDirty = true;
        }

        /// <summary>A menu choice: head for the new weather gradually (clouds first, then rain), at a brisk pace.</summary>
        public void BeginTransition() { fast = true; fastUntil = Time.time + 45f; }

        /// <summary>The toast for a weather choice from the pause menu (call before applying it): what is on its way.</summary>
        public static string ChoiceNews(int choice)
        {
            var w = I; string name = SidWorld.WeatherNames[Mathf.Clamp(choice, 0, 3)];
            if (!w || (SidWorld.I && SidWorld.I.WeatherChoice == choice)) return "Weather: " + name;
            bool wet = w.Rain > 0.05f || w.Overcast > OpenDeck;
            if (choice == 1) return wet ? "Sunny: the clouds will soon clear." : "Weather: Sunny";
            if (choice == 2) return w.Rain > 0.6f ? "Light rain: the downpour is easing to a drizzle." : w.Rain > 0.05f ? "Weather: Light rain" : "Light rain: grey clouds are gathering over the harbour.";
            if (choice == 3) return w.Rain > 0.6f ? "Weather: Heavy rain" : "Heavy rain: dark clouds are rolling in.";
            return "Automatic forecast: the sky follows the daily forecast.";
        }

        static float DeckFor(float rain) => rain > 0.02f ? Mathf.Lerp(0.85f, 1f, Mathf.InverseLerp(0.3f, 0.9f, rain)) : 0;
        static float PoolFor(float rain) => Mathf.Clamp01(0.3f + 0.75f * rain);

        Phase Classify(float tRain, float tOver)
        {
            bool brewing = tRain > 0.01f || tOver >= OpenDeck;            // a shower is falling or on its way
            if (brewing) return Rain > 0.02f ? Phase.Raining : Phase.Gathering;
            if (Rain > 0.02f || Overcast > tOver + 0.04f) return Phase.Easing;
            if (Wet > 0.02f || Puddle > 0.02f) return Phase.Drying;
            return Phase.Clear;
        }

        float Targets(out float cloud, out float over)
        {
            if (FollowingHost) { cloud = netCloud; over = netOver; return netRain; }
            return world.WeatherTarget(out cloud, out over);
        }

        void Publish()
        {
            world.rain = Rain; world.cloud = Cloud;
            written = Rain; writtenCloud = Cloud;
        }

        /// <summary>Older scripts (the shot tours) set SidWorld.rain / cloud directly: take that as the weather at once.</summary>
        void AdoptExternalWrites()
        {
            if (written < 0 || (Mathf.Abs(world.rain - written) < 1e-4f && Mathf.Abs(world.cloud - writtenCloud) < 1e-4f)) return;
            float rain = world.rain, cloud = world.cloud;
            Targets(out _, out float over);
            SettleAt(rain, cloud, rain > 0.02f ? DeckFor(rain) : Mathf.Min(over, Overcast));
        }

        void Toasts()
        {
            bool raining = Rain > 0.15f, heavy = Rain > 0.65f, gathering = State == Phase.Gathering;
            var g = SidGame.I;
            if (SidHUD.I && g && g.Mode == SidGame.GameMode.Play && !SidTutorial.Active)
            {
                bool night = SidneyDayCycle.IsNight(SidSave.State.Hours % 24f);
                if (raining && !wasRaining) SidHUD.I.Toast(heavy || TargetRain > 0.6f ? "Heavy rain rolling in! Out come the umbrellas." : "A light shower drifts over the harbour.", SidUI.Sea, 4);
                else if (heavy && !wasHeavy && wasRaining) SidHUD.I.Toast("It's pouring now!", SidUI.Sea, 3);
                else if (!raining && wasRaining) SidHUD.I.Toast(night ? "The rain's passing. Clear skies tonight!" : "The rain's passing. Sunshine on the way!", SidUI.Gold, 3);
                else if (gathering && !wasGathering && world.WeatherChoice == 0 && !InRoom) SidHUD.I.Toast("Grey clouds are gathering over the harbour.", SidUI.Sea, 3);
            }
            wasRaining = raining; wasHeavy = heavy; wasGathering = gathering;
        }

        // ------------------------------------------------------------ light, sky, grade
        /// <summary>The share of a room's ambient light left (1: all of it): the Star Theater turns its house lights down
        /// while a film runs.  Only used while the player is in a room.</summary>
        public static float RoomDim = 1;

        /// <summary>Sun, ambient, fog, sky and shader globals for this hour and weather (SidWorld, 10 times a second).</summary>
        public float ApplyLight(float hours)
        {
            var sky = Sky; bool shown = SidDecor.Outside;
            if (shown) { hours = SidDecor.OutsideHours; sky = new SidneyDayCycle.Sky { cloud = 0.25f }; }        // the front of the house is painted by daylight
            Night = SidneyDayCycle.Apply(hours, world ? world.sun : null, sky);
            if (coastalPilot && coastalPilot.isActiveAndEnabled) coastalPilot.Apply(hours, world.sun, sky);
            if (InRoom && RoomDim < 0.999f)
            {
                RenderSettings.ambientSkyColor *= RoomDim; RenderSettings.ambientEquatorColor *= RoomDim; RenderSettings.ambientGroundColor *= RoomDim;
            }
            // drops take the light of the scene: pale in daylight, a dim blue at night, grey under the deck
            var sun = world ? world.sun : null;
            Color lit = RenderSettings.ambientSkyColor * 0.85f;
            if (sun && sun.enabled) lit += sun.color * (sun.intensity * 0.18f);
            Shader.SetGlobalColor(TintId, new Color(Mathf.Min(lit.r, 1.1f), Mathf.Min(lit.g, 1.1f), Mathf.Min(lit.b, 1.15f), Mathf.Lerp(0.8f, 1.15f, Rain)));
            if (post)
            {
                float wgt = InRoom || shown ? 0 : Overcast;
                if (Mathf.Abs(post.weight - wgt) > 0.003f) post.weight = wgt;
            }
            if (nightPost)
            {
                float wgt = InRoom ? 0 : NightGrade(Night);
                if (Mathf.Abs(nightPost.weight - wgt) > 0.003f) nightPost.weight = wgt;
            }
            return Night;
        }

        /// <summary>A soft, slightly cooler and flatter grade that fades in with the deck (a global volume over the town's own).</summary>
        void SetupGrade()
        {
            try
            {
                grade = ScriptableObject.CreateInstance<ColorGrading>();
                grade.enabled.Override(true);
                grade.saturation.Override(-7f);        // town grade +8: grey days lose their candy colours, not all colour
                grade.temperature.Override(-1f);       // town grade +8: neutral, a breath cool
                grade.contrast.Override(10f);          // town grade 18: the flat light of an overcast day
                post = PostProcessManager.instance.QuickVolume(0, 50, grade);
                post.weight = 0;
                post.gameObject.name = "Weather grade";
            }
            catch (System.Exception e) { Debug.LogWarning("weather: colour grade unavailable: " + e.Message); }
        }

        /// <summary>How much of the night grade shows for a night factor: it follows the lamps in through dusk.</summary>
        public static float NightGrade(float night) => SidneyDayCycle.LampGlow(night);

        /// <summary>Night lighting pass (Nov 2026): a global volume that fades in after sunset.  The town grade's magenta
        /// lift turned every night violet; here the shadows lean moonlit blue and the highlights (lamp pools, windows,
        /// shopfronts) lean warm, a little more exposure keeps the streets readable, and a softer, stronger bloom gives
        /// every lamp and lit window a halo.  Off indoors (rooms keep their own warm light).</summary>
        void SetupNightGrade()
        {
            try
            {
                var g = ScriptableObject.CreateInstance<ColorGrading>();
                g.enabled.Override(true);
                g.temperature.Override(-4f);                              // town grade +8
                g.tint.Override(-2f);                                     // town grade +3 (magenta)
                g.postExposure.Override(0.18f);
                g.contrast.Override(22f);                                 // town grade 18
                g.saturation.Override(4f);                                // town grade 8
                g.lift.Override(new Vector4(0.97f, 1.0f, 1.06f, 0f));     // town (1, .97, 1.04): moonlit blue, not violet
                g.gain.Override(new Vector4(1.06f, 1.0f, 0.92f, 0f));     // town (1.03, 1, .95): lamplight gold
                var bloom = ScriptableObject.CreateInstance<Bloom>();
                bloom.enabled.Override(true);
                bloom.intensity.Override(1.1f);                           // town .35
                bloom.threshold.Override(1.0f);                           // town 1.25
                bloom.softKnee.Override(0.6f);
                bloom.diffusion.Override(7f);
                bloom.color.Override(new Color(1f, 0.84f, 0.64f));
                var vig = ScriptableObject.CreateInstance<Vignette>();
                vig.enabled.Override(true);
                vig.intensity.Override(0.26f);                            // town .18
                vig.color.Override(new Color(0.04f, 0.06f, 0.14f));
                nightPost = PostProcessManager.instance.QuickVolume(0, 49, g, bloom, vig);
                nightPost.weight = 0;
                nightPost.gameObject.name = "Night grade";
            }
            catch (System.Exception e) { Debug.LogWarning("weather: night grade unavailable: " + e.Message); }
        }

        // ------------------------------------------------------------ shelters
        void SetupShelters()
        {
            for (int i = 0; i < 4; i++) { dryA[i] = new Vector4(0, 0, -1, -1); dryB[i] = new Vector4(1, 0, 0, 0); dryC[i] = Vector4.zero; }
            if (world && world.HasCottage && world.homeSize.sqrMagnitude > 0.01f)
            {
                // the walk-in cottage (same footprint as SidWorld.InHome): dry floor and furniture, no drops inside
                hasHome = true; rainTop = world.homeFloor + 2.6f;
                SetBox(0, world.homeCenter, new Vector2(world.homeSize.x / 2 + 0.05f, world.homeSize.y / 2 + 0.05f), world.homeYaw, world.homeFloor - 0.4f, world.homeFloor + 2.6f);
            }
            Shader.SetGlobalVectorArray(DryAId, dryA); Shader.SetGlobalVectorArray(DryBId, dryB); Shader.SetGlobalVectorArray(DryCId, dryC);
            Shader.SetGlobalFloat(SeaId, world ? world.seaY : 0);
        }

        void SetBox(int slot, Vector3 center, Vector2 half, float yaw, float bottom, float top)
        {
            float r = yaw * Mathf.Deg2Rad;
            dryA[slot] = new Vector4(center.x, center.z, half.x, half.y);
            dryB[slot] = new Vector4(Mathf.Cos(r), Mathf.Sin(r), bottom, top);
            dryC[slot] = new Vector4(top, 0, 0, 0);
        }

        /// <summary>A sheltered space (a porch, a covered market...): slots 1-3; no wetness and no drops inside it.
        /// halfSize = half width / depth, yaw = the box's yaw in degrees, height = floor to roof.  size 0 frees the slot.</summary>
        public void SetShelter(int slot, Vector3 floorCenter, Vector2 halfSize, float yaw, float height)
        {
            if (slot < 1 || slot > 3) return;
            if (halfSize.x <= 0 || halfSize.y <= 0) { dryA[slot] = new Vector4(0, 0, -1, -1); dryB[slot] = new Vector4(1, 0, 0, 0); dryC[slot] = Vector4.zero; }
            else SetBox(slot, floorCenter, halfSize, yaw, floorCenter.y - 0.3f, floorCenter.y + height);
            Shader.SetGlobalVectorArray(DryAId, dryA); Shader.SetGlobalVectorArray(DryBId, dryB); Shader.SetGlobalVectorArray(DryCId, dryC);
        }

        // ------------------------------------------------------------ rain volume
        void SetupRain()
        {
            fx = world ? world.rainFx : null;
            if (!fx)
            {
                var go = new GameObject("Rain"); go.transform.SetParent(transform, false);
                fx = go.AddComponent<ParticleSystem>();
                if (world) world.rainFx = fx;
            }
            SidRainFx.Configure(fx, Resources.Load<Material>("Fx/M_Rain"), Resources.Load<Material>("Fx/M_RainSplash"), SidSave.Settings != null ? SidSave.Settings.quality : 1);
            lastRate = -1; SetRate(0); prewarm = true;
        }

        void SetRate(float rate)
        {
            if (!fx || (Mathf.Abs(rate - lastRate) < 0.5f && (rate > 0 || lastRate <= 0))) return;
            var em = fx.emission; em.rateOverTime = rate; lastRate = rate;
        }

        void LateUpdate()
        {
            var pl = SidPlayer.I;
            // a house's garden is behind a door but under the open sky: sun, weather and rain as in town
            bool outside = SidDecor.Outside, room = (SidRoom.Current || (pl && pl.InInterior)) && !SidHomeGarden.InGarden && !outside;      // (decorating the outside: the view is of the street)
            bool cottage = !room && !outside && pl && pl.Indoors;
            if (room != InRoom || cottage != InCottage)
            {
                if (InRoom && !room) prewarm = true;        // back on the street: rain already falling, not starting from the sky
                InRoom = room; InCottage = cottage; lightDirty = true;
            }
            if (lightDirty) { lightDirty = false; ApplyLight(SidSave.State.Hours % 24f); }
            if (hasHome)
            {
                // inside the cottage its rain column reaches up to the sky: no drops fall into the open dollhouse
                float top = world.homeFloor + (InCottage ? 60f : 2.6f);
                if (Mathf.Abs(rainTop - top) > 0.01f)
                {
                    rainTop = Mathf.MoveTowards(rainTop, top, Time.unscaledDeltaTime * 90f);
                    dryC[0].x = rainTop; Shader.SetGlobalVectorArray(DryCId, dryC);
                }
            }
            UpdateRain();
        }

        void UpdateRain()
        {
            if (!fx) return;
            if (InRoom || SidDecor.Outside)
            {
                // a closed room: nothing falls (the volume follows the camera underground) until you step out
                if (!fxCleared) { SetRate(0); fx.Clear(true); fxCleared = true; }
                return;
            }
            var cam = Camera.main; if (!cam) return;
            float dt = Time.deltaTime;
            var cp = cam.transform.position;
            if (!hasCam || (cp - lastCam).sqrMagnitude > 15f * 15f) { prewarm = true; camVel = Vector3.zero; hasCam = true; }     // a door, a taxi, a teleport
            else if (dt > 1e-5f) camVel = Vector3.Lerp(camVel, (cp - lastCam) / dt, 1 - Mathf.Exp(-3f * dt));
            lastCam = cp;
            // keep the volume a little ahead of a moving camera (driving) so you never run out of rain
            // the birth plane sits above the ground being looked at (>= 15 m) and above the lens (>= 3 m): a raised camera
            // (decorate, zoomed out, driving) no longer lifts it so high that drops fade out before they land
            var lead = Vector3.ClampMagnitude(new Vector3(camVel.x, 0, camVel.z) * 0.6f, 12f);
            var tgt = SidCamera.I ? SidCamera.I.target : null;
            float ground = tgt ? tgt.position.y : cp.y - 2f;
            float top = Mathf.Max(cp.y + 3f, ground + 15f);
            fx.transform.position = new Vector3(cp.x + lead.x, top - SidRainFx.Height, cp.z + lead.z);
            windTimer -= dt;
            if (windTimer <= 0)
            {
                windTimer = 0.5f;
                float t = Time.time * 0.03f;
                float ang = ((SidSave.State.day * 47) % 360 + Mathf.PerlinNoise(t, 3.1f) * 80f) * Mathf.Deg2Rad;
                var w = new Vector3(Mathf.Cos(ang), 0, Mathf.Sin(ang)) * (0.4f + 2.4f * Rain * (0.6f + 0.4f * Mathf.PerlinNoise(t * 3f, 7.7f)));
                if ((w - windSet).sqrMagnitude > 0.04f) { SidRainFx.SetFall(fx, w); windSet = w; }
            }
            float rate = Rain > 0.01f ? Rain * SidRainFx.RatePerRain : 0;
            SetRate(rate);
            if (rate > 0)
            {
                if (prewarm || fxCleared) { prewarm = false; fxCleared = false; fx.Simulate(1.6f, true, true, true); fx.Play(true); }
                else if (!fx.isPlaying) fx.Play(true);
            }
            else { prewarm = false; fxCleared = false; }      // dry: the next shower starts from the sky as it should
        }

        // ------------------------------------------------------------ co-op
        /// <summary>Host side: what to send friends (choice + where the sky is heading).</summary>
        public void NetState(out byte choice, out float rain, out float cloud, out float over)
        {
            choice = (byte)(world ? world.WeatherChoice : 0); rain = TargetRain; cloud = TargetCloud; over = TargetOvercast;
        }

        /// <summary>Client side: follow the host's weather while their updates keep coming (falls back to the
        /// local forecast ~15 s after they stop).  A changed choice transitions at the menu's pace.</summary>
        public void SetRemote(int choice, float rain, float cloud, float over)
        {
            if (choice != netChoice && netChoice >= 0) BeginTransition();
            bool first = netUntil < Time.unscaledTime;
            netChoice = choice; netRain = Mathf.Clamp01(rain); netCloud = Mathf.Clamp01(cloud); netOver = Mathf.Clamp01(over);
            netUntil = Time.unscaledTime + 15f;
            if (first) BeginTransition();
        }

        // ------------------------------------------------------------ test hooks
        /// <summary>Automated tests: choose the weather (0 forecast, 1 sunny, 2 light, 3 heavy) without saving;
        /// snap = settle at once, otherwise transition as the pause menu does.</summary>
        public void TestSetWeather(int choice, bool snap) { if (SidWorld.I) SidWorld.I.SetWeatherChoice(choice, false, snap); }
        /// <summary>Automated tests: run the weather forward (0.1 s steps) and refresh the light.</summary>
        public void TestFastForward(float seconds)
        {
            for (float t = 0; t < seconds; t += 0.1f) Tick(0.1f);
            ApplyLight(SidSave.State.Hours % 24f);
        }
        public void TestResetDiagnostics() { RainedUnderClearSky = false; }
        public string Describe() =>
            State + " rain " + Rain.ToString("0.00") + "/" + TargetRain.ToString("0.00") + " overcast " + Overcast.ToString("0.00") + "/" + TargetOvercast.ToString("0.00")
            + " cloud " + Cloud.ToString("0.00") + " wet " + Wet.ToString("0.00") + " puddle " + Puddle.ToString("0.00")
            + " room " + InRoom + " cottage " + InCottage + " drops " + DropsAlive + " rate " + EmissionRate.ToString("0") + (fast ? " (changing)" : "");
    }
}
