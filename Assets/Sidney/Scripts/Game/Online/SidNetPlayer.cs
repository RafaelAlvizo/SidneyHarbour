using System.Collections.Generic;
using System.Linq;
using Unity.Collections;
using Unity.Netcode;
using Unity.Netcode.Components;
using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>One per connected player (the Netcode player prefab, Resources/Online/SidNetPlayer).  The owner's
    /// copy never shows a body: it predicts the local SidPlayer, while the host publishes collision-validated
    /// positions through NetworkTransform. The owner publishes what it is doing (Pose).
    /// Everyone else's copy wears an avatar from the wardrobe catalog (Alex by default) and replays that pose.
    /// Cars, seats and driving permissions are in SidNetPlayerCar.cs; chat, voice and account ids in SidNetPlayerSocial.cs;
    /// the town's shared clock in SidNetPlayerClock.cs; sleeping through the night together in SidNetPlayerSleep.cs.</summary>
    [RequireComponent(typeof(NetworkObject), typeof(NetworkTransform))]
    public partial class SidNetPlayer : NetworkBehaviour
    {
        public static readonly List<SidNetPlayer> All = new List<SidNetPlayer>();
        /// <summary>This machine's own player object (null outside a session).</summary>
        public static SidNetPlayer Local { get; private set; }
        /// <summary>The host's player object, as seen from here.</summary>
        public static SidNetPlayer Host => All.FirstOrDefault(p => p && p.IsSpawned && p.OwnerClientId == NetworkManager.ServerClientId);

        /// <summary>What the body is doing, written by the owner whenever it changes (sent at most once a tick).</summary>
        public struct Pose : INetworkSerializeByMemcpy
        {
            public float anim, rate, seatTop;     // animator Speed parameter, animator playback rate, seat surface height
            public uint flags;
            public bool Has(uint f) => (flags & f) != 0;
        }
        public const uint Active = 1, Seated = 2, GroundSit = 4, Talking = 8, Dancing = 16, Swimming = 32, Airborne = 64, Hidden = 128, Interior = 256, Tumbled = 512, Paused = 1024,
            DanceStyleBits = 2048 | 4096, Offering = 8192,   // which dance (style - 1, two bits) while Dancing; a hand held out for a handshake
            Fishing = 16384, FishingDip = 32768;               // the rod in both hands (SidFishing), its tip dipped at a bite or while reeling
        const int DanceStyleShift = 11;
        static uint StyleFlags(int style) => (uint)((Mathf.Clamp(style, 1, SidCharacter.DanceStyles) - 1) << DanceStyleShift) & DanceStyleBits;
        static int StyleOf(uint flags) => 1 + (int)((flags & DanceStyleBits) >> DanceStyleShift);

        readonly NetworkVariable<FixedString64Bytes> playerName = new NetworkVariable<FixedString64Bytes>(default, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);
        // the worn model: a catalog id or a player's own character key (SidAppearance: character, skin, eyes, hair), which needs the room
        readonly NetworkVariable<FixedString128Bytes> model = new NetworkVariable<FixedString128Bytes>(default, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);
        readonly NetworkVariable<Pose> pose = new NetworkVariable<Pose>(default, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);

        public string PlayerName { get { var n = playerName.Value.ToString(); return string.IsNullOrEmpty(n) ? "Friend" : n; } }
        public string ModelId { get { var m = model.Value.ToString(); return string.IsNullOrEmpty(m) ? SidLooks.DefaultModel : m; } }
        public Pose Current => pose.Value;
        /// <summary>The player is in town (their game has started) and not tucked away in a car or taxi.</summary>
        public bool Visible => pose.Value.Has(Active) && !pose.Value.Has(Hidden);
        /// <summary>The remote avatar (null for the local player and before the first pose).</summary>
        public SidCharacter Avatar => body;

        NetworkTransform netTransform;
        SidPlayerIdentity.Player identity;
        // owner
        bool wasGesture; float clockTimer, socialTimer;
        // everyone else
        SidCharacter body; string bodyModel; uint lastFlags; float lastSeatTop; bool shown, announced;
        Transform carSeat;                     // the car seat the avatar sits in (null: walking about)

        static readonly int SpeedId = Animator.StringToHash("Speed"), GroundedId = Animator.StringToHash("Grounded"), ActNumId = Animator.StringToHash("ActId");

        void Awake() { townCars = new NetworkList<TownCarFrame>(); signalOffsets = new NetworkList<float>(); netTransform = GetComponent<NetworkTransform>(); }

        public override void OnNetworkSpawn()
        {
            All.Add(this);
            if (OwnerClientId == NetworkManager.ServerClientId)
            {
                caughtCrabs.OnValueChanged += CrabMaskChanged;
                SidBeachCrab.Refresh(true, caughtCrabs.Value);
            }
            name = "Online player " + OwnerClientId + (IsOwner ? " (you)" : "");
            if (IsOwner)
            {
                Local = this;
                playerName.Value = Fixed(SidSave.Settings.playerName);
                model.Value = Fixed128(SidLooks.DefaultModel);
                playerKey.Value = Fixed(SidSave.Settings.PlayerId);
            }
            identity = SidPlayerIdentity.Join(this, IsOwner, PlayerName);
            playerName.OnValueChanged += NameChanged;
            inBedFor.OnValueChanged += BedChanged;
            SocialSpawned();
            HouseSpawned();
            MotionSpawned();
            HandshakeSpawned();
            SidOnline.Log("spawned player " + OwnerClientId + (IsOwner ? " (local)" : "") + " as client " + NetworkManager.LocalClientId);
        }

        public override void OnNetworkDespawn()
        {
            if (OwnerClientId == NetworkManager.ServerClientId)
            {
                caughtCrabs.OnValueChanged -= CrabMaskChanged;
                SidBeachCrab.Refresh(false, 0);
            }
            ClearTownCars();
            HandshakeDespawned();
            JobsDespawned();
            MysteryDespawned();
            MotionDespawned();
            HouseDespawned();
            playerName.OnValueChanged -= NameChanged;
            inBedFor.OnValueChanged -= BedChanged;
            SidPlayerIdentity.Leave(this); identity = null;
            All.Remove(this);
            if (Local == this) Local = null;
            // a friend leaving while we stay online; when our own session ends SidOnline says so once instead
            bool ending = !NetworkManager || NetworkManager.ShutdownInProgress || !NetworkManager.IsListening;
            if (!IsOwner && announced && !ending) { SidHUD.I?.Toast(PlayerName + " has gone home", SidUI.Sea); }
            SocialDespawned(ending);
            SidOnline.Log("despawned player " + OwnerClientId + (ending ? " (session ending)" : ""));
            DropAvatar();
        }

        public override void OnDestroy() { SidPlayerIdentity.Leave(this); All.Remove(this); if (Local == this) Local = null; DropAvatar(); if (Speaker) Destroy(Speaker.gameObject); base.OnDestroy(); }
        void NameChanged(FixedString64Bytes before, FixedString64Bytes after)
        {
            SidPlayerIdentity.Rename(identity, after.ToString());
            if (shakeSpot) shakeSpot.label = PlayerName;
        }

        static FixedString64Bytes Fixed(string s)
        {
            s = s ?? "";
            while (System.Text.Encoding.UTF8.GetByteCount(s) > FixedString64Bytes.UTF8MaxLengthInBytes) s = s.Substring(0, s.Length - 1);
            return new FixedString64Bytes(s);
        }

        static FixedString128Bytes Fixed128(string s)
        {
            s = s ?? "";
            while (System.Text.Encoding.UTF8.GetByteCount(s) > FixedString128Bytes.UTF8MaxLengthInBytes) s = s.Substring(0, s.Length - 1);
            return new FixedString128Bytes(s);
        }

        void LateUpdate()
        {
            if (!IsSpawned) return;
            SyncTownCars();
            if (IsOwner) Publish(); else Present();
            MotionTick();
            HouseTick();
            var pl = IsOwner ? SidPlayer.I : null;
            // riding along, the avatar sits in this town's copy of the car, which runs ahead of our interpolated
            // network transform: the name (and map pin) follow the body itself, or they trail behind at speed
            var at = carSeat && body ? body.transform.position : transform.position;
            identity?.Move(pl ? pl.transform.position : at, pl ? pl.transform : transform,
                pl ? pl.body : body, Current.Has(Active), Current.Has(Hidden), Current.Has(Interior));
            if (identity != null) identity.Voice = VoiceBadgeNow();
        }

        // ------------------------------------------------------------ owner: mirror the local player
        void Publish()
        {
            var pl = SidPlayer.I; var game = SidGame.I;
            bool active = pl && game && game.Started;
            if (active)
            {
                var look = SidSave.State != null ? SidLooks.ModelId(SidSave.State.look) : SidLooks.DefaultModel;   // the chosen outfit, not wardrobe try-ons
                var fm = Fixed128(look); if (!model.Value.Equals(fm)) model.Value = fm;
                var fn = Fixed(SidSave.Settings.playerName); if (!playerName.Value.Equals(fn)) playerName.Value = fn;
            }
            var next = active ? Measure(pl) : default;
            var cur = pose.Value;
            if (cur.flags != next.flags || cur.anim != next.anim || cur.rate != next.rate || cur.seatTop != next.seatTop) pose.Value = next;
            PublishCar(active);
            PublishBoat(active);
            PublishMotion(active);
            PublishBed(active);
            PublishHouse();
            PublishJobs(active);
            if ((socialTimer -= Time.unscaledDeltaTime) <= 0) { socialTimer = 0.25f; PublishSocial(); }
            // one-shot gestures (wave, clap, cheer...) are events, replayed on everyone else's avatar
            var an = active && pl.body ? pl.body.animator : null;
            bool gesture = an && an.isActiveAndEnabled && (an.GetCurrentAnimatorStateInfo(0).IsTag("Gesture") || (an.IsInTransition(0) && an.GetNextAnimatorStateInfo(0).IsTag("Gesture")));
            if (gesture && !wasGesture) GestureRpc((byte)an.GetInteger(ActNumId));
            wasGesture = gesture;
            // the host's weather is everyone's (the clock is the town clock), and so is the morning once enough are in bed
            if (IsServer)
            {
                clockTimer -= Time.unscaledDeltaTime;
                if (clockTimer <= 0) SendWeather();
                CheckBeds();
                ServerJobsTick();
                ServerMysteryTick();
            }
        }

        static Pose Measure(SidPlayer pl)
        {
            var b = pl.body; var an = b ? b.animator : null;
            uint f = Active;
            if (pl.SeatedOn) f |= Seated;
            if (pl.GroundSitting) f |= GroundSit;
            if (SidDialogue.IsOpen) f |= Talking;
            if (b && b.Dancing) f |= Dancing | StyleFlags(b.DanceStyle);
            if (b && b.Offering && !pl.IsSeated && !pl.ShakingHands) f |= Offering;
            if (SidFishing.Current && b && b.HoldingRod) { f |= Fishing; if (b.RodDip > .5f) f |= FishingDip; }
            if (pl.Swimming) f |= Swimming;
            if (an && an.isActiveAndEnabled && !an.GetBool(GroundedId) && !pl.Tumbling) f |= Airborne;     // (a tumble's hop is no jump)
            // taxis are not shared yet: hide rather than float down the road (a car seat the host gave us is shown in the car)
            if (pl.RidingIn || (pl.InVehicle && !(Local && Local.InSeat))) f |= Hidden;
            if (SidCustomizer.Creating || SidHousing.I && SidHousing.I.Choosing) f |= Hidden; // appear once the player has a body and an address
            if (pl.InInterior) f |= Interior;
            if (pl.Tumbling) f |= Tumbled;
            if (SidMenu.PauseOpen) f |= Paused;
            return new Pose { anim = Q(an ? an.GetFloat(SpeedId) : 0), rate = Q(an ? an.speed : 1), seatTop = pl.SeatedOn ? pl.SeatedOn.seatTop : 0, flags = f };
        }
        static float Q(float v) => Mathf.Round(v * 50f) / 50f;     // 2 cm/s steps: no resend for float noise

        /// <summary>Host: send the weather to the visitors now (also every few seconds).  The day and time travel on the
        /// town clock (SidNetPlayerClock.cs).</summary>
        public void SendWeather()
        {
            if (!IsServer || !IsOwner || SidSave.State == null) return;
            clockTimer = 3f;
            var s = SidSave.State;
            byte choice = 0; float rain = 0, cloud = 0, over = 0;
            if (SidWeather.I) SidWeather.I.NetState(out choice, out rain, out cloud, out over);
            WeatherRpc((byte)s.weather, SidWeather.I != null, choice, rain, cloud, over);
        }

        [Rpc(SendTo.NotServer)]
        void WeatherRpc(byte weather, bool hasWeather, byte choice, float rain, float cloud, float over)
        {
            if (!SidGame.I || !SidGame.I.Started || SidSave.State == null) return;      // our own save is still loading
            SidSave.State.weather = weather;
            if (hasWeather && SidWeather.I) SidWeather.I.SetRemote(choice, rain, cloud, over);
        }

        [Rpc(SendTo.NotOwner)]
        void GestureRpc(byte action) { if (body && body.isActiveAndEnabled && action > 0) body.Do((SidCharacter.Action)action); }

        // ------------------------------------------------------------ everyone else: the avatar
        void Present()
        {
            var ps = pose.Value;
            bool active = ps.Has(Active);
            if (active && !announced)
            {
                announced = true;
                if (!SidOnline.QuietArrivals)          // after the town passed to a new host everyone respawns: no fanfare
                {
                    SidHUD.I?.Toast(PlayerName + " has come to visit!", SidUI.Coral, 5);
                    SidChat.Arrived(this);
                    SidAudio.Play(SidAudio.Done, 0.6f);
                }
            }
            if (active && body && bodyModel != ModelId && SidAppearance.IsKey(ModelId))
            {
                // hair, skin or eye colour changed: the same body takes them (another character is another body, below)
                var worn = body.GetComponent<SidAvatarBody>();
                if (worn && worn.Restyle(ModelId)) { bodyModel = ModelId; foreach (var r in body.GetComponentsInChildren<Renderer>(true)) r.enabled = shown; SidOnline.Log("avatar for player " + OwnerClientId + " restyled: " + ModelId); }
            }
            if (active && (!body || bodyModel != ModelId)) SpawnAvatar(ModelId);
            if (!body) return;
            var seatAt = active ? SidNetCars.SeatFor(this) : null;     // a car seat the host gave them, in that car as seen here
            if (!seatAt && active) seatAt = SidNetBoats.SeatFor(this);    // or the helm of their own boat
            bool show = active && (seatAt || !ps.Has(Hidden));
            if (show != shown)
            {
                shown = show;
                foreach (var r in body.GetComponentsInChildren<Renderer>(true)) r.enabled = show;
            }
            if (!active) { SitInCar(null); return; }
            if (SitInCar(seatAt)) return;                               // riding along: nothing else to replay
            body.Move(ps.anim);
            if (body.animator) body.animator.speed = ps.rate > 0.05f ? ps.rate : 1f;
            uint changed = ps.flags ^ lastFlags;
            if ((changed & (Seated | GroundSit)) != 0 || ps.seatTop != lastSeatTop)
            {
                if (ps.Has(GroundSit)) body.SitAt(transform, 0, true);
                else if (ps.Has(Seated)) body.SitAt(transform, ps.seatTop);
                else body.Sit(false);
            }
            if ((changed & Talking) != 0) body.Talk(ps.Has(Talking));
            if ((changed & (Dancing | DanceStyleBits)) != 0) body.Dance(ps.Has(Dancing), StyleOf(ps.flags));
            if ((changed & Offering) != 0) body.Offer(ps.Has(Offering));
            if ((changed & (Fishing | FishingDip)) != 0) { body.HoldRod(ps.Has(Fishing)); body.RodDip = ps.Has(FishingDip) ? 1 : 0; }
            if ((changed & Swimming) != 0) body.Swim(ps.Has(Swimming));
            if ((changed & Airborne) != 0) { if (ps.Has(Airborne)) body.Jump(); else body.SetGrounded(true); }
            if ((changed & Tumbled) != 0) body.Down(ps.Has(Tumbled));
            lastFlags = ps.flags; lastSeatTop = ps.seatTop;
        }

        /// <summary>Seat the avatar in a car (it rides there as the car's child, so it moves with the car exactly as
        /// this machine shows it) or, with null, bring it back to the walking body.  True while seated.</summary>
        bool SitInCar(Transform seatAt)
        {
            if (!body) return false;
            if (seatAt == carSeat) return seatAt;
            carSeat = seatAt;
            var t = body.transform;
            if (seatAt)
            {
                t.SetParent(seatAt, false); t.localPosition = Vector3.zero; t.localRotation = Quaternion.identity;
                body.Move(0); if (body.animator) body.animator.speed = 1;
                body.Talk(false); body.Dance(false); body.Offer(false); body.Swim(false); body.Down(false); body.SetGrounded(true);
                var car = seatAt.GetComponentInParent<SidVehicle>();
                body.SitAt(seatAt, car ? car.seatTop : 0.3f);
                return true;
            }
            t.SetParent(transform, false); t.localPosition = Vector3.zero; t.localRotation = Quaternion.identity;
            body.Sit(false);
            lastFlags = 0; lastSeatTop = -1;              // pick up whatever they are doing now
            return false;
        }

        /// <summary>SidNetCars, before a car copy goes away: take the avatar out of it first.</summary>
        internal void LeaveCarSeat() => SitInCar(null);

        /// <summary>Dress the avatar: a wardrobe model when the friend wears one we have, otherwise Alex (built into the
        /// Player root).  The body is a stripped copy - animation only, no colliders, brains or audio.</summary>
        void SpawnAvatar(string modelId)
        {
            DropAvatar();
            bodyModel = modelId;
            var pl = SidPlayer.I;
            SidCharacter worn = null;
            if (modelId != SidLooks.DefaultModel && SidCharacterCatalog.IsWearable(modelId))
            {
                worn = SidCharacterCatalog.Spawn(modelId, transform, pl ? pl.PlayerController : null, out var why);
                if (!worn) Debug.LogWarning("online: " + PlayerName + "'s outfit " + modelId + ": " + why);
            }
            if (!worn) worn = CopyAlex(pl);
            if (!worn) { Debug.LogWarning("online: no body to show " + PlayerName + " with"); return; }
            worn.transform.SetParent(transform, false);
            worn.transform.localPosition = Vector3.zero; worn.transform.localRotation = Quaternion.identity; worn.transform.localScale = Vector3.one;
            worn.gameObject.name = "Avatar " + modelId;
            worn.gameObject.SetActive(true);
            body = worn; lastFlags = 0; lastSeatTop = 0; shown = true; carSeat = null;
            body.Move(0);
            SidOnline.Log("avatar for player " + OwnerClientId + " (" + PlayerName + "): " + modelId);
        }

        /// <summary>A plain animated copy of the Player root's own Alex (left untouched: only the copy is stripped).</summary>
        SidCharacter CopyAlex(SidPlayer pl)
        {
            SidCharacter source = null;
            if (pl && pl.heroes != null) foreach (var h in pl.heroes) if (h && h.castId == SidLooks.DefaultModel) source = h;
            if (!source && pl) source = pl.body;
            if (!source) return null;
            var holder = new GameObject("Avatar staging"); holder.SetActive(false);
            var go = Instantiate(source.gameObject, holder.transform, false);
            SidCharacterCatalog.Strip(go);
            foreach (var r in go.GetComponentsInChildren<Renderer>(true)) r.enabled = true;     // the source may be hidden (in a car, or another outfit worn)
            var ch = go.GetComponent<SidCharacter>();
            if (!ch) { Destroy(holder); return null; }
            ch.castId = SidLooks.DefaultModel; ch.lookTarget = null; ch.lookWeight = 0; ch.npc = false;
            if (!ch.animator) ch.animator = go.GetComponent<Animator>();
            if (ch.animator) { ch.animator.applyRootMotion = false; if (pl && pl.PlayerController) ch.animator.runtimeAnimatorController = pl.PlayerController; }
            go.SetActive(false);
            go.transform.SetParent(transform, false);
            Destroy(holder);
            return ch;
        }

        void DropAvatar()
        {
            if (body) Destroy(body.gameObject);
            body = null; bodyModel = null; shown = false; carSeat = null;
        }
    }
}
