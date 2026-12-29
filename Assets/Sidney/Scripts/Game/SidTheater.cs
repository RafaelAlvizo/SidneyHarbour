using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Video;

namespace SidneyHarbor.Game
{
    /// <summary>The Star Theater, by the roundabout on Beacon Avenue: the town's cinema.  Lives on the venue's store root,
    /// which stays active while the hall below the town is switched off, and runs the show on its 16:9 screen: the films of
    /// <see cref="SidTheaterProgramme"/> (MP4s on the web, changed without a new build), at the moment the shared clock says
    /// (<see cref="Clock"/>), so everyone in the hall watches the same picture.  Between films the screen shows the idle
    /// picture (Resources/StarTheater/Idle).
    ///
    /// While a film runs the house lights go down, the game's music and the radio give way, and the film's sound follows the
    /// Sound effects slider.  Nothing is loaded while the player is outside.  A film that can't be opened leaves the idle
    /// picture up and is tried again after a while.
    ///
    /// Sitting down brings the camera close to the screen (SidLocationView's close picture); a corner button goes between
    /// that and the whole hall.  Interactions (<see cref="SidKind.Theater"/>): "seat", "snacks", "board".</summary>
    public class SidTheater : MonoBehaviour
    {
        public static SidTheater I;
        public const string StoreId = "theater", VenueName = "The Star Theater", ShortName = "Star Theater";

        // ---------------------------------------------------------------- authored by the producer (SidneyTheater.cs)
        public SidStore store;
        public Renderer screen;
        public Light[] houseLights = new Light[0];
        /// <summary>The light the picture throws into the hall (off with the house lights up).</summary>
        public Light screenLight;
        /// <summary>The low gates' leaves (hinged at their own origin) and which way each opens, degrees.</summary>
        public Transform[] gates = new Transform[0];
        public float[] gateSwing = new float[0];
        public TextMesh boardHead, boardTitle, boardFoot;

        // ---------------------------------------------------------------- state
        public enum Show { Dark, Idle, Loading, Film, Error }
        /// <summary>What the screen is doing now.</summary>
        public Show State { get; private set; } = Show.Dark;
        public string Fault { get; private set; } = "";
        /// <summary>The film on the screen (null: the idle picture).</summary>
        public SidTheaterProgramme.Film OnScreen { get; private set; }
        /// <summary>How far the film's own time is from where the clock says it should be, seconds (0 when nothing plays).</summary>
        public double Drift { get; private set; }
        public double FilmTime => player && player.isPrepared ? player.time : 0;
        public long Frame => player && player.isPrepared ? player.frame : -1;
        public int Seeks { get; private set; }
        /// <summary>0: house lights up; 1: down for the film.</summary>
        public float Dark { get; private set; }
        public float Volume => sound ? sound.volume : 0;
        public bool PlayerInside => store && store.room && SidRoom.Current == store.room;

        VideoPlayer player; AudioSource sound; RenderTexture film; Texture idle; Material screenMat;
        SidTheaterProgramme.Film loaded; bool ready, ended, seeking, sat, inside;
        float picture = 1, retryAt, checkAt, loadedAt, lead, boardAt, requestAt;
        bool filmPicture; string failed;
        bool? wantClose;
        float[] lightLevels; float screenLevel; float[] gateOpen; Quaternion[] gateShut;

        static readonly int ShowId = Shader.PropertyToID("_SidneyShow"), BoostId = Shader.PropertyToID("_Boost"), TexId = Shader.PropertyToID("_MainTex");
        const float FilmBoost = 1f, IdleBoost = 0.92f, FadeTime = 0.45f, LightsTime = 2.5f;
        /// <summary>Further out than this and the film is moved to where it should be.</summary>
        internal const double Tolerance = 0.6;

        void OnEnable()
        {
            I = this;
            SidGame.Handlers[SidKind.Theater] = Use;
            SidLocationView.Register(new SidLocationView.LocationAction { id = "theater_screen", label = "Watch the Screen", run = v => wantClose = true, shown = () => InHall && !SidLocationView.Active.closeWanted });
            SidLocationView.Register(new SidLocationView.LocationAction { id = "theater_hall", label = "See the Hall", primary = false, run = v => wantClose = false, shown = () => InHall && SidLocationView.Active.closeWanted });
        }
        static bool InHall => I && SidLocationView.Active && I.store && I.store.room && SidLocationView.Active.Room == I.store.room;

        void Awake()
        {
            lightLevels = houseLights.Select(l => l ? l.intensity : 0).ToArray();
            screenLevel = screenLight ? screenLight.intensity : 0; if (screenLight) { screenLight.intensity = 0; screenLight.enabled = false; }
            gateOpen = new float[gates.Length]; gateShut = gates.Select(g => g ? g.localRotation : Quaternion.identity).ToArray();
        }

        void OnDisable()
        {
            Close();
            if (I == this) I = null;
            if (SidGame.Handlers.TryGetValue(SidKind.Theater, out var h) && h == (Action<SidInteractable>)Use) SidGame.Handlers.Remove(SidKind.Theater);
        }
        void OnDestroy() { if (screenMat) Destroy(screenMat); }

        /// <summary>The clock the programme is counted on (ms since 1970): the town's when online, the server's otherwise.</summary>
        public static double Clock => SidNetPlayer.ShowClock(out var ms) ? ms : SidFirebase.ServerNow;

        // ---------------------------------------------------------------- frame
        void Update()
        {
            // (the host keeps the town's show clock whether or not it is in here itself)
            double now = Clock;
            bool here = PlayerInside;
            if (here != inside) { inside = here; if (here) Open(); else Close(); }
            if (!here) return;

            if (Time.unscaledTime >= requestAt) { requestAt = Time.unscaledTime + 5; SidTheaterProgramme.Request(); }
            var slot = SidTheaterProgramme.At(now);
            Projector(slot);
            Picture();
            House();
            Gates();
            Camera();
            Quiet();
            if (Time.unscaledTime >= boardAt) { boardAt = Time.unscaledTime + 1; Board(slot); }
        }

        void Open()
        {
            if (!screenMat && screen) { screenMat = new Material(screen.sharedMaterial); screen.sharedMaterial = screenMat; }
            if (!idle) idle = Resources.Load<Texture2D>("StarTheater/Idle");
            State = Show.Idle; filmPicture = false; picture = 1; requestAt = 0; boardAt = 0; retryAt = 0; failed = null; Fault = "";
            ShowTexture(idle, IdleBoost);
        }

        void Close()
        {
            Unload();
            if (film) { film.Release(); Destroy(film); film = null; }
            State = Show.Dark; Dark = 0; filmPicture = false; wantClose = null; sat = false; inside = false; quiet = false;
            Lights();
            SidWeather.RoomDim = 1; Shader.SetGlobalFloat(ShowId, 0);
            if (SidAudio.I) SidAudio.I.ShowDuck = 0;
        }

        // ---------------------------------------------------------------- the projector
        void Projector(SidTheaterProgramme.Slot slot)
        {
            // the film on now, or the one about to start (threaded early, so it begins on time)
            var want = slot.film ?? (slot.next != null && slot.nextIn < 12 ? slot.next : null);
            if (loaded != null && (want == null || want.Key != loaded.Key)) Unload();
            if (want != null && loaded == null && !filmPicture && (want.Key != failed || Time.unscaledTime >= retryAt)) Load(want);        // (the last film has faded out)
            if (loaded == null) { OnScreen = null; Drift = 0; if (State != Show.Error) State = Show.Idle; return; }

            bool on = slot.film != null && slot.film.Key == loaded.Key;
            double at = slot.at;
            if (!ready)
            {
                State = on ? Show.Loading : Show.Idle;
                if (Time.unscaledTime - loadedAt > 45) Fail("it took too long to open");
                return;
            }
            if (!on)
            {
                State = Show.Idle; OnScreen = null;
                if (slot.film == null && (ended || player.time > 1)) Unload();          // (it has been shown: the next one, or this one again, is threaded afresh)
                return;
            }
            if (ended && player.length > 0.5 && at < player.length - 2) { Unload(); return; }          // (the same film again without a pause)
            // (a file shorter than the programme says: its place is kept, the idle picture fills it)
            if (player.length > 0.5 && at > player.length - 0.1) ended = true;
            if (ended) { State = Show.Idle; OnScreen = null; Drift = 0; return; }

            if (!player.isPlaying && !seeking)
            {
                if (at > 0.4 && Math.Abs(player.time - at) > Tolerance) Seek(at);
                else { player.Play(); checkAt = Time.unscaledTime + 1.5f; }
            }
            else if (!seeking && Time.unscaledTime >= checkAt)
            {
                checkAt = Time.unscaledTime + 1f;
                Drift = player.time - at;
                if (Math.Abs(Drift) > Tolerance && player.canSetTime) { lead = Mathf.Clamp(lead - (float)Drift * 0.5f, 0, 4); Seek(at); }
            }
            bool running = player.isPlaying && !seeking && player.frame >= 0;
            State = running || OnScreen == loaded ? Show.Film : Show.Loading;
            if (running) OnScreen = loaded;
        }

        /// <summary>Move the film on to where it should be by the time it gets there (<see cref="lead"/>: how long moving takes here).</summary>
        void Seek(double at)
        {
            seeking = true; Seeks++;
            double to = at + lead;
            if (player.length > 0.5) to = Math.Min(to, player.length - 0.1);
            player.time = Math.Max(0, to);
            checkAt = Time.unscaledTime + 8;                    // (if it never reports back)
            Invoke(nameof(SeekGivenUp), 8);
        }
        void SeekGivenUp()
        {
            seeking = false; checkAt = Time.unscaledTime + 1.5f;
            if (player && ready && !player.isPlaying) player.Play();
        }

        void Load(SidTheaterProgramme.Film f)
        {
            loaded = f; ready = ended = seeking = false; loadedAt = Time.unscaledTime; OnScreen = null; Fault = "";
            if (!film)
            {
                film = new RenderTexture(1920, 1080, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB) { name = "Star Theater film", useMipMap = true, autoGenerateMips = true, filterMode = FilterMode.Trilinear, anisoLevel = 4 };
                film.Create();
            }
            var was = RenderTexture.active; RenderTexture.active = film; GL.Clear(false, true, Color.black); RenderTexture.active = was;
            if (!sound)
            {
                sound = gameObject.AddComponent<AudioSource>();
                sound.playOnAwake = false; sound.spatialBlend = 0; sound.volume = 0; sound.ignoreListenerPause = true;
            }
            player = gameObject.AddComponent<VideoPlayer>();
            player.playOnAwake = false; player.isLooping = false; player.skipOnDrop = true; player.waitForFirstFrame = true;
            player.source = VideoSource.Url; player.url = f.Source;
            player.renderMode = VideoRenderMode.RenderTexture; player.targetTexture = film; player.aspectRatio = VideoAspectRatio.FitInside;
            player.audioOutputMode = VideoAudioOutputMode.AudioSource;
            player.controlledAudioTrackCount = 1; player.EnableAudioTrack(0, true); player.SetTargetAudioSource(0, sound);
            player.prepareCompleted += Prepared; player.errorReceived += Failed; player.loopPointReached += Finished; player.seekCompleted += Sought;
            player.Prepare();
        }
        void Unload()
        {
            CancelInvoke(nameof(SeekGivenUp));
            if (player)
            {
                player.prepareCompleted -= Prepared; player.errorReceived -= Failed; player.loopPointReached -= Finished; player.seekCompleted -= Sought;
                player.Stop(); Destroy(player); player = null;
            }
            loaded = null; OnScreen = null; ready = ended = seeking = false; Drift = 0;
        }
        void Prepared(VideoPlayer p) { if (p == player) ready = true; }
        void Finished(VideoPlayer p) { if (p == player) ended = true; }
        void Sought(VideoPlayer p)
        {
            if (p != player) return;
            CancelInvoke(nameof(SeekGivenUp)); seeking = false; checkAt = Time.unscaledTime + 1.5f;
            if (!p.isPlaying) p.Play();
        }
        void Failed(VideoPlayer p, string message) { if (p == player) Fail(message); }
        void Fail(string why)
        {
            Debug.LogWarning("Star Theater: \"" + (loaded != null ? loaded.title : "?") + "\" can't be shown: " + why);
            failed = loaded?.Key; Unload(); Fault = why; State = Show.Error; retryAt = Time.unscaledTime + 30;
        }

        // ---------------------------------------------------------------- the picture
        /// <summary>The screen: the film while one runs, the idle picture otherwise, one fading out before the other fades in.</summary>
        void Picture()
        {
            bool want = State == Show.Film && OnScreen != null;
            float step = Time.unscaledDeltaTime / FadeTime;
            if (want != filmPicture)
            {
                picture = Mathf.MoveTowards(picture, 0, step);
                if (picture <= 0) { filmPicture = want; if (screenMat) screenMat.SetTexture(TexId, want ? (Texture)film : idle); }
            }
            else picture = Mathf.MoveTowards(picture, 1, step);
            if (screenMat) screenMat.SetFloat(BoostId, (filmPicture ? FilmBoost : IdleBoost) * picture);
            if (sound) sound.volume = (SidSave.Settings != null ? SidSave.Settings.sfx : 1) * (filmPicture ? picture : 0);
        }
        void ShowTexture(Texture t, float boost) { if (screenMat) { screenMat.SetTexture(TexId, t); screenMat.SetFloat(BoostId, boost); } }

        /// <summary>The house lights go down for a film and come up after it.</summary>
        void House()
        {
            Dark = Mathf.MoveTowards(Dark, filmPicture ? 1 : 0, Time.unscaledDeltaTime / LightsTime);
            Lights();
            float k = Mathf.SmoothStep(0, 1, Dark);
            SidWeather.RoomDim = Mathf.Lerp(1, 0.34f, k); Shader.SetGlobalFloat(ShowId, k);
            if (SidAudio.I) SidAudio.I.ShowDuck = k;
        }
        void Lights()
        {
            if (lightLevels == null) return;
            float k = Mathf.SmoothStep(0, 1, Dark);
            for (int i = 0; i < houseLights.Length; i++) if (houseLights[i]) houseLights[i].intensity = lightLevels[i] * Mathf.Lerp(1, 0.16f, k);
            if (screenLight) { screenLight.enabled = k > 0.01f; screenLight.intensity = screenLevel * k; }
        }

        /// <summary>The low gates swing towards the seats while someone is at them.</summary>
        void Gates()
        {
            if (gates.Length == 0 || !SidPlayer.I) return;
            var mid = gates.Aggregate(Vector3.zero, (s, g) => s + (g ? g.position : Vector3.zero)) / gates.Length;
            bool Near(Vector3 p) => Vector3.ProjectOnPlane(p - mid, Vector3.up).sqrMagnitude < 2.1f * 2.1f && Mathf.Abs(p.y - mid.y) < 2.5f;
            bool open = Near(SidPlayer.I.transform.position) || SidNet.RemotePositions.Any(Near);
            for (int i = 0; i < gates.Length; i++)
            {
                if (!gates[i]) continue;
                gateOpen[i] = Mathf.MoveTowards(gateOpen[i], open ? 1 : 0, Time.deltaTime * 2.6f);
                gates[i].localRotation = gateShut[i] * Quaternion.Euler(0, gateSwing[i] * Mathf.SmoothStep(0, 1, gateOpen[i]), 0);
            }
        }

        /// <summary>Seated: close to the screen.  The corner button overrules it either way until you stand up again.</summary>
        void Camera()
        {
            var v = SidLocationView.Active;
            if (!InHall) return;
            var pl = SidPlayer.I;
            bool seated = pl && pl.IsSeated && pl.SeatedOn && pl.SeatedOn.kind == SidKind.Theater;
            if (seated != sat) { sat = seated; wantClose = null; }
            v.closeWanted = wantClose ?? seated;
        }

        // ---------------------------------------------------------------- nothing over the film
        /// <summary>Close to the screen with a film on and the mouse at rest: the HUD, the "Stand up" pill and the corner buttons
        /// step aside (any mouse move, click or key brings them back at once), as in any film player.</summary>
        public static bool Watching => I && I.quiet;
        internal const float QuietAfter = 3.5f;
        bool quiet; float stirredAt; Vector3 mouseWas;
        /// <summary>The player did something: the controls are back for a few seconds.</summary>
        internal void Stir() { stirredAt = Time.unscaledTime; quiet = false; }
        void Quiet()
        {
            var mouse = Input.mousePosition;
            if ((mouse - mouseWas).sqrMagnitude > 4 || Input.anyKey || Input.touchCount > 0) { mouseWas = mouse; stirredAt = Time.unscaledTime; }
            bool film = State == Show.Film && InHall && SidLocationView.CloseUp && SidGame.I && SidGame.I.Mode == SidGame.GameMode.Play;
            if (!film) stirredAt = Time.unscaledTime;
            quiet = film && Time.unscaledTime - stirredAt > QuietAfter;
        }

        // ---------------------------------------------------------------- the board in the foyer
        static string Plain(string s) => (s ?? "").Replace("<", "").Replace(">", "").Replace("\n", " ").Trim();
        void Board(SidTheaterProgramme.Slot slot)
        {
            if (!boardTitle) return;
            var f = slot.film ?? slot.next;
            boardHead.text = slot.film != null ? "Now Showing" : f != null ? "Coming Up" : "Welcome";
            var lines = Wrap(f != null ? Plain(f.title) : "The Star Theater", 13, 3);
            boardTitle.text = string.Join("\n", lines);
            boardFoot.text = f == null ? "Next show soon" : slot.film != null ? "Take a seat!" : "in " + Span(slot.nextIn);
        }
        internal static List<string> Wrap(string text, int width, int most)
        {
            var lines = new List<string>(); string line = "";
            foreach (var raw in text.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries))
            {
                string word = raw.Length > width ? raw.Substring(0, width - 1) + "…" : raw;
                if (line != "" && line.Length + 1 + word.Length > width) { lines.Add(line); line = word; }
                else line = line == "" ? word : line + " " + word;
            }
            if (line != "") lines.Add(line);
            if (lines.Count > most) { lines.RemoveRange(most, lines.Count - most); lines[most - 1] = lines[most - 1].TrimEnd('…') + "…"; }
            return lines;
        }
        static string Span(double seconds)
        {
            if (seconds < 60) return "a moment";
            int m = (int)Math.Round(seconds / 60);
            return m < 60 ? m + (m == 1 ? " minute" : " minutes") : m / 60 + " h " + m % 60 + " min";
        }

        /// <summary>The programme in words: what is on, what comes after it.</summary>
        internal static string Programme()
        {
            var slot = SidTheaterProgramme.At(Clock); var films = SidTheaterProgramme.Films;
            if (slot.film == null && slot.next == null) return "There is nothing on the screen just now. Come back soon, the next show is on its way!";
            var text = slot.film != null ? "On now: " + Plain(slot.film.title) + "\n" : "";
            if (slot.next != null && (slot.film == null || slot.next.Key != slot.film.Key || films.Count > 1)) text += "Next: " + Plain(slot.next.title) + ", in " + Span(slot.nextIn) + "\n";
            else if (slot.next != null) text += "It starts again in " + Span(slot.nextIn) + "\n";
            if (films.Count > 2) text += "\nAlso today: " + string.Join(", ", films.Where(f => f != slot.film && f != slot.next).Take(6).Select(f => Plain(f.title)));
            return text.Trim();
        }

        // ---------------------------------------------------------------- the things in the hall
        IEnumerable<SidInteractable> Seats => store && store.room ? store.room.GetComponentsInChildren<SidInteractable>().Where(i => i.kind == SidKind.Theater && i.id == "seat" && i.seat) : Enumerable.Empty<SidInteractable>();

        public static void Use(SidInteractable it)
        {
            var player = SidPlayer.I;
            if (!it || !player) return;
            switch (it.id)
            {
                case "seat":
                    if (!it.seat) return;
                    if (SidRestaurant.Busy(it)) { SidHUD.I?.Toast("Someone's already sitting there. There's another seat close by!", SidUI.Coral, 3); return; }
                    player.SitOn(it);
                    break;
                case "snacks":
                    SidAudio.Play("chime_soft", 0.4f);
                    SidHUD.I?.Toast("A warm box of buttery popcorn, on the house. Find a seat and enjoy the show!", SidUI.Gold, 4);
                    break;
                case "board":
                    SidAudio.Play("paper", 0.4f);
                    SidWindows.Confirm("What's On", Programme(), "Take a Seat", () =>
                    {
                        var seat = I ? I.Seats.Where(s => s.isActiveAndEnabled && !s.occupied && !SidRestaurant.Busy(s))
                            .OrderBy(s => Vector3.ProjectOnPlane(s.seat.position - I.store.room.transform.position, Vector3.up).sqrMagnitude).FirstOrDefault() : null;
                        if (seat) SidPlayer.I.Click.GoUse(seat); else SidHUD.I?.Toast("All the seats here are taken.", SidUI.Sea, 4);
                    }, "Close", null);
                    break;
            }
        }
    }
}
