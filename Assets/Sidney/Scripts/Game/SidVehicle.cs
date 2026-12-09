using System.Collections.Generic;
using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>The player's own little car: walk up and press E to get in, WASD to drive,
    /// Space to brake, H for a friendly toot, E to get out.  Arcade handling that sticks to
    /// the ground, steers like a real car (bicycle model), stops gently at walls, people
    /// and the water's edge, and spins its wheels.
    /// Online (SidNetCars), friends' cars are copies of this one, everyone's car has passenger seats, and a car
    /// driven on another machine follows that driver's pose instead of simulating.  The car we drive stops for
    /// friends on foot as for the townsfolk, and bumps them through the host (SidNetCars.Bump).
    /// Headlights and rear lights (SidCarLights): on by themselves after dusk and in heavy rain, L switches them, and the
    /// brake lights show while slowing down or standing with a driver; online the driving machine's lights are shown.</summary>
    public class SidVehicle : MonoBehaviour
    {
        public static SidVehicle Player;          // the player's car
        public static bool Available => Player && Player.gameObject.activeInHierarchy && SidHousing.I && SidHousing.I.Owned != null;
        public static SidVehicle Driving;         // the car being driven right now (if any)
        public static SidVehicle Riding;          // the car we ride in as a passenger (online)
        /// <summary>The car we're in, driving or riding.</summary>
        public static SidVehicle Inside => Driving ? Driving : Riding;
        public Transform[] wheels;                // FL, FR, RL, RR
        public float maxSpeed = 13f, reverseSpeed = 4.5f, accel = 4.2f, brake = 11f, drag = 1.6f, wheelBase = 2.2f, maxSteer = 34f, wheelRadius = 0.36f;
        public Vector3 halfExtents = new Vector3(0.9f, 0.6f, 1.7f);
        public SidInteractable door;
        public bool playerCar;
        public SidTownCar Town { get; private set; }
        public AudioSource engine;
        /// <summary>Seat centres at cushion-floor level (forward = facing); [0] is the driver's.  The road-trip car seats four,
        /// set low enough that the big-headed townsfolk clear its roof.</summary>
        public Vector3[] seatSpots = { new Vector3(-0.34f, 0.16f, -0.05f), new Vector3(0.34f, 0.16f, -0.05f), new Vector3(-0.34f, 0.18f, -0.75f), new Vector3(0.34f, 0.18f, -0.75f) };
        public float seatTop = 0.3f;              // seat cushion above a seat spot
        public float Speed => speed;
        public float Steer => steer;
        public int SeatCount => seatSpots.Length;
        /// <summary>A friend's car shown on this machine (SidNetCars made it); NetOwner is their Netcode client id.</summary>
        public bool Remote { get; private set; }
        public ulong NetOwner { get; private set; }
        /// <summary>Our passenger seat while Riding.</summary>
        public int RideSeat { get; private set; }
        public SidInteractable PassengerDoor => passengerDoor;
        float speed, steer, wheelSpin, bump, hornAt, idleLook, squash, engineLevel;
        int enteredFrame = -10;
        Transform[] visuals; Vector3[] visualScale;
        Transform[] seatAnchors;
        SidInteractable passengerDoor;
        Vector3 groundNormal = Vector3.up;
        BoxCollider box;
        Bounds footprint;
        internal Bounds Footprint => footprint;
        bool placementRequested;
        // driven on another machine: the driver's pose, received through SidNetCars
        Vector3 lastFollowPos;
        bool following, followDriven; Vector3 followPos; Quaternion followRot = Quaternion.identity; float followSpeed, followSteer; byte followLights;
        static readonly int Mask = ~((1 << 2) | (1 << 4));      // ignore 'Ignore Raycast' and water layers

        void Awake()
        {
            Town = GetComponent<SidTownCar>();
            if (Town && Town.Model == -2) { maxSpeed = SidTownCar.SportsTopSpeed; accel = 6.5f; }
            if (Town) { door = Town.Door; placementRequested = true; }
            if (playerCar) Player = this;
            SidCarLights.Strip(transform);              // a copy (SidNetCars) brings the original's lamps: not part of its footprint
            box = GetComponent<BoxCollider>();
            footprint = SidVehiclePlacement.Measure(transform);
            SidVehiclePlacement.Register(transform, footprint);
            if (Town)
            {
                halfExtents = footprint.extents;
                engine = GetComponent<AudioSource>();
                if (Town.Model == -1 || Town.Model == -2)
                    seatSpots = new[] { new Vector3(-.35f, .24f, .12f), new Vector3(.35f, .24f, .12f) };
            }
            if (wheels == null || wheels.Length < 4)
            {
                var list = new List<Transform>();
                foreach (var n in new[] { "Wheel_FL", "Wheel_FR", "Wheel_RL", "Wheel_RR" }) { var t = FindDeep(transform, n); if (t) list.Add(t); }
                wheels = list.ToArray();
            }
            // the passenger side mirrors the driver's door; only offered while friends are here (a copied car brings its own)
            var pd = transform.Find("Passenger door");
            passengerDoor = pd ? pd.GetComponent<SidInteractable>() : null;
            if (!passengerDoor && door)
            {
                passengerDoor = new GameObject("Passenger door").AddComponent<SidInteractable>();
                passengerDoor.transform.SetParent(transform, false);
                var d = door.transform.localPosition; passengerDoor.transform.localPosition = new Vector3(-d.x, d.y, d.z);
                passengerDoor.kind = SidKind.Vehicle; passengerDoor.id = "passenger"; passengerDoor.verb = "Ride along"; passengerDoor.label = door.label; passengerDoor.radius = door.radius;
            }
            if (passengerDoor) passengerDoor.available = () => SidOnline.InSession && !Autopilot;
            if (!TryGetComponent(out lights)) lights = gameObject.AddComponent<SidCarLights>();
            lights.Build(this);
        }
        static Transform FindDeep(Transform t, string n) { if (t.name == n) return t; foreach (Transform c in t) { var r = FindDeep(c, n); if (r) return r; } return null; }

        /// <summary>SidNetCars: make this (still inactive) copy the car of online player <paramref name="owner"/>.</summary>
        public void MakeRemote(ulong owner)
        {
            Remote = true; NetOwner = owner; playerCar = false; placementRequested = true;
        }

        void Start()
        {
            if (!engine)
            {
                engine = gameObject.AddComponent<AudioSource>();
                engine.clip = SidAudio.Clip("car_engine"); engine.loop = true; engine.spatialBlend = 0.6f; engine.volume = 0; engine.minDistance = 4; engine.maxDistance = 40;
                if (engine.clip) engine.Play();
            }
            else if (engine.clip && !engine.isPlaying) engine.Play();
            if (!placementRequested) { if (playerCar) ParkAtHome(); else Stage(transform.position, transform.eulerAngles.y); }
        }

        /// <summary>Where someone sits in seat <paramref name="i"/> (made on first use).</summary>
        public Transform Seat(int i)
        {
            if (seatAnchors == null || seatAnchors.Length != seatSpots.Length) seatAnchors = new Transform[seatSpots.Length];
            i = Mathf.Clamp(i, 0, seatSpots.Length - 1);
            if (!seatAnchors[i])
            {
                var t = transform.Find("Seat " + i);
                if (!t) { t = new GameObject("Seat " + i).transform; t.SetParent(transform, false); }
                t.localPosition = seatSpots[i]; t.localRotation = Quaternion.identity;
                seatAnchors[i] = t;
            }
            return seatAnchors[i];
        }
        /// <summary>First-person eye for whoever sits in <paramref name="seat"/>.</summary>
        public Vector3 Eye(int seat) => transform.TransformPoint(seatSpots[Mathf.Clamp(seat, 0, seatSpots.Length - 1)] + new Vector3(0.02f, 1.06f, -0.05f));

        /// <summary>SidNetCars, every frame: follow a pose driven on another machine (on), or simulate here again (off).</summary>
        public void Follow(bool on, Vector3 pos, Quaternion rot, float netSpeed, float netSteer, bool driven, byte netLights = 0)
        {
            followLights = netLights;
            if (on && !following && (transform.position - pos).sqrMagnitude > 64) transform.SetPositionAndRotation(pos, rot);
            if (on != following) speed = 0;
            following = on;
            followPos = pos; followRot = rot; followSpeed = netSpeed; followSteer = netSteer; followDriven = driven;
        }
        public bool Following => following;
        public void StopFollowing() { if (following) { following = false; speed = 0; } }
        void OnDestroy()
        {
            SidVehiclePlacement.Forget(transform);
            if (Player == this) Player = null;
            if (Driving == this) Driving = null;
            if (Riding == this) Riding = null;
        }

        public void WaitForHome()
        {
            speed = 0; steer = 0; placementRequested = true;
            if (Driving == this) Exit();
            if (Riding == this) GetOut();
            SidVehiclePlacement.Forget(transform);
            if (SidSave.State != null) SidSave.State.hasCar = false;
            gameObject.SetActive(false);
        }

        /// <summary>Park on the street near the owned house; no house means no player car.</summary>
        public void ParkAtHome()
        {
            var housing = SidHousing.I;
            var plot = housing && housing.Owned != null ? housing.Plot(housing.Owned.plotId) : null;
            if (plot == null) { WaitForHome(); return; }
            if (Driving == this || Riding == this || SidNetCars.Occupied(this) || !SidCozyData.Load()) return;   // never from under a friend
            var p = plot.World(0, plot.size.y / 2 + 1.1f);
            var parking = p;
            var heading = Vector3.right; float nearest = float.PositiveInfinity;
            foreach (var edge in SidCozyData.Edges)
            {
                var a = SidCozyData.Nodes[edge.a]; var delta = SidCozyData.Nodes[edge.b] - a;
                if (delta.sqrMagnitude < .01f) continue;
                var at = a + delta * Mathf.Clamp01(Vector3.Dot(p - a, delta) / delta.sqrMagnitude);
                float distance = (at - p).sqrMagnitude;
                if (distance < nearest)
                {
                    nearest = distance; heading = delta.normalized;
                    var right = Vector3.Cross(Vector3.up, heading);
                    parking = at + right * Mathf.Sign(Vector3.Dot(p - at, right)) * (SidTraffic.HalfWidth(edge.a, edge.b) - 1.15f);
                }
            }
            speed = 0; steer = 0;
            placementRequested = true;
            if (!SidVehiclePlacement.Place(transform, parking, Quaternion.LookRotation(heading).eulerAngles.y, true, 20)) return;
            if (door) door.enabled = true;
            var s = SidSave.State; s.carPos = transform.position; s.carYaw = transform.eulerAngles.y; s.hasCar = true;
        }

        /// <summary>Pose the car somewhere for the title screen.</summary>
        public void Stage(Vector3 pos, float yaw, bool street = true)
        {
            if (playerCar && (!SidHousing.I || SidHousing.I.Owned == null)) { WaitForHome(); return; }
            speed = 0; steer = 0; placementRequested = true;
            SidVehiclePlacement.Place(transform, pos, yaw, street);
        }

        /// <summary>Frame the player last got out of a car: the same E press must not put them straight back in.</summary>
        Vector2 clickStart;
        bool aiming;
        public static int ExitFrame = -10;

        /// <summary>E at one of the doors: get in and drive, or, while friends are here, ask the host for a seat
        /// (the driver's door asks to drive, the passenger door to ride along).</summary>
        public void Use(SidInteractable from)
        {
            if (SidOnline.InSession) { SidNetCars.Request(this, from != passengerDoor); return; }
            Enter();
        }

        public void Enter()
        {
            if (Remote || (playerCar && !Available)) return;
            if (Autopilot) return;
            var p = SidPlayer.I; if (!p || Driving || p.InVehicle || Time.frameCount <= ExitFrame + 2) return;
            HoldStill(); aiming=false;
            Driving = this; enteredFrame = Time.frameCount; headMode = HeadMode.Auto;
            p.EnterVehicle(this);
            if (door) door.enabled = false;
            CameraIn();
            SidAudio.Play("car_door", 0.6f);
            SidDriveMenu.Open(this);
        }

        /// <summary>Online: sit in passenger seat <paramref name="seat"/> (the host gave it to us).  No controls.</summary>
        public void Board(int seat)
        {
            var p = SidPlayer.I; if (!p || p.InVehicle) return;
            Riding = this; RideSeat = Mathf.Clamp(seat, 1, seatSpots.Length - 1); enteredFrame = Time.frameCount;
            p.EnterVehicle(this);
            CameraIn();
            SidAudio.Play("car_door", 0.6f);
            SidHUD.I?.Toast("Riding along  ·  E to get out", SidUI.Sea, 4);
        }

        /// <summary>Online: the owner no longer lets us drive (or the host moved us): keep our place as a passenger.</summary>
        public void MoveToPassengerSeat(int seat)
        {
            if (Driving != this) return;
            Driving = null; Riding = this; RideSeat = Mathf.Clamp(seat, 1, seatSpots.Length - 1);
            if (door) door.enabled = true;
        }

        void CameraIn()
        {
            if (SidCamera.I) { SidCamera.I.target = transform; SidCamera.I.distance = Mathf.Max(SidCamera.I.distance, 7f); SidCamera.I.yaw = transform.eulerAngles.y; SidCamera.I.pitch = 14; }
        }
        void CameraOut()
        {
            if (SidCamera.I) { SidCamera.I.target = SidPlayer.I.transform; SidCamera.I.distance = Mathf.Min(SidCamera.I.distance, 4.5f); SidCamera.I.Snap(); }
        }

        /// <summary>A free spot to stand beside the car: our own side first, then the other side, then behind and in front.</summary>
        Vector3 ExitSpot(bool rightSide)
        {
            var hull = footprint;
            float sign = rightSide ? 1 : -1;
            Vector3 side = transform.right * sign, front = transform.forward;
            var centre = transform.TransformPoint(hull.center);
            centre.y = transform.position.y;
            float wide = Mathf.Abs(transform.lossyScale.x) * hull.extents.x + .52f;
            float longSide = Mathf.Abs(transform.lossyScale.z) * hull.extents.z + .52f;
            Vector3 first = centre + side * wide;
            // Stay at this vehicle's doors, even between two parked cars. Corners and
            // bumpers give the passenger a way out when a wall is beside one door.
            foreach (float along in new[] { 0f, -.65f, .65f, -1f, 1f })
                for (int bank=0; bank<2; bank++)
                {
                    var point = centre + side * (bank == 0 ? wide : -wide) + front * (along * longSide);
                    if (TryExitGround(ref point)) return point;
                }
            foreach (float along in new[] { -1f, 1f })
            {
                var point = centre + front * (along * longSide);
                if (TryExitGround(ref point)) return point;
            }
            return first;
        }

        bool TryExitGround(ref Vector3 point)
        {
            if (!SidVehiclePlacement.Ground(point, out float y) || Mathf.Abs(y-transform.position.y)>1.6f) return false;
            point.y = y + .07f;
            foreach (var col in Physics.OverlapCapsule(point+Vector3.up*.36f,point+Vector3.up*1.45f,.29f,~0,QueryTriggerInteraction.Ignore))
                if (!SidVehiclePlacement.IsGround(col) && !(SidPlayer.I && col.transform.IsChildOf(SidPlayer.I.transform))) return false;
            return true;
        }

        public void Exit()
        {
            if (Driving != this) return;
            SidCarCall.Manual(this);
            HoldStill();
            SidClickMarker.Hide();
            var spot = ExitSpot(false);
            Driving = null; speed = 0; ExitFrame = Time.frameCount;
            SidPlayer.I.ExitVehicle(spot, transform.eulerAngles.y);
            if (door) door.enabled = true;
            CameraOut();
            SidAudio.Play("car_door", 0.6f);
            if (this == Player) { var s = SidSave.State; s.carPos = transform.position; s.carYaw = transform.eulerAngles.y; s.hasCar = true; }
            SidNetCars.Left(this);
        }

        /// <summary>A passenger steps out on their own side at the current vehicle position.</summary>
        public void GetOut()
        {
            if (Riding != this) return;
            var spot = ExitSpot(seatSpots[RideSeat].x > 0);
            Riding = null; ExitFrame = Time.frameCount;
            SidPlayer.I.ExitVehicle(spot, transform.eulerAngles.y);
            CameraOut();
            SidAudio.Play("car_door", 0.6f);
            SidNetCars.Left(this);
        }

        /// <summary>Out now, at whatever speed (online: the car went away, or the host took our seat).</summary>
        public void Eject()
        {
            var p = SidPlayer.I;
            if (!p || p.InVehicle != this) return;
            SidCarCall.Manual(this);
            var spot = ExitSpot(Riding == this && seatSpots[RideSeat].x > 0);
            if (Driving == this) { Driving = null; speed = 0; if (door) door.enabled = true; }
            if (Riding == this) Riding = null;
            ExitFrame = Time.frameCount;
            p.ExitVehicle(spot, transform.eulerAngles.y);
            CameraOut();
            SidAudio.Play("car_door", 0.6f);
            if (this == Player) { var s = SidSave.State; s.carPos = transform.position; s.carYaw = transform.eulerAngles.y; s.hasCar = true; }
            SidNetCars.Left(this);
        }

        /// <summary>We're leaving the car some other way (a teleport, "Unstuck me", the title screen, the car going
        /// away): forget the seat without looking for a spot; the caller puts the player somewhere.</summary>
        public static void Abandon(SidVehicle v)
        {
            if (!v) return;
            if (Driving == v)
            {
                SidCarCall.Manual(v); v.HoldStill(); SidClickMarker.Hide();
                Driving = null; if (v.door) v.door.enabled = true;
            }
            if (Riding == v) Riding = null;
            ExitFrame = Time.frameCount;
            SidNetCars.Left(v);
        }

        // ------------------------------------------------------------ autopilot (Call car)
        /// <summary>SidCarCall is driving this car: it brings its own throttle, steering and brake each frame (no driver).</summary>
        public bool Autopilot { get; private set; }
        float apThrottle, apSteer; bool apBrake;
        public void SetAutopilot(bool on)
        {
            Autopilot = on; apThrottle = apSteer = 0; apBrake = false;
            if (door && Driving != this) door.enabled = !on;      // nobody climbs into a car that is driving itself
        }
        /// <summary>Throttle and steering in -1..1 (steering to the right is positive), and the handbrake.</summary>
        public void AutoControl(float throttle, float steering, bool brake) { apThrottle = Mathf.Clamp(throttle, -1, 1); apSteer = Mathf.Clamp(steering, -1, 1); apBrake = brake; }
        /// <summary>The widest front-wheel angle (degrees) the car can steer at its present speed.</summary>
        public float SteerLimit => Mathf.Lerp(maxSteer, maxSteer * 0.38f, Mathf.Abs(speed) / maxSpeed);
        public float WheelBaseLength => wheelBase;
        /// <summary>A person, traffic car or solid thing within <paramref name="ahead"/> metres of the bumper, straight ahead.</summary>
        public string ObstacleName; public bool ObstacleStatic;
        /// <summary>A person, traffic car or solid thing within <paramref name="ahead"/> metres of the bumper, straight ahead.</summary>
        public bool ObstacleAhead(float ahead) => ObstacleAlong(transform.forward, ahead);
        /// <summary>The same, behind the car (backing out of a parking space).</summary>
        public bool ObstacleBehind(float behind) => ObstacleAlong(-transform.forward, behind);
        bool ObstacleAlong(Vector3 dir, float ahead)
        {
            ObstacleName = null; ObstacleStatic = false;
            var who = PersonAhead(dir, ahead); if (who) { ObstacleName = "person " + who.name; return true; }
            var other = CarAhead(dir, ahead); if (other) { ObstacleName = "traffic car " + other.name; return true; }
            var center = transform.position + transform.up * (halfExtents.y + 0.35f);
            if (box) box.enabled = false;
            bool hit = Physics.BoxCast(center, new Vector3(halfExtents.x * 0.92f, halfExtents.y * 0.6f, 0.2f), dir, out var h, transform.rotation, ahead + halfExtents.z * 0.5f, Mask, QueryTriggerInteraction.Ignore)
                && h.normal.y < 0.6f;
            if (box) box.enabled = true;
            if (hit) { ObstacleStatic = true; ObstacleName = "solid " + h.collider.name + " (" + (h.collider.transform.parent ? h.collider.transform.parent.name : "-") + ") at " + h.distance.ToString("F1") + " m"; }
            return hit;
        }
        /// <summary>Stand still where it is (the trip ended or was cancelled).</summary>
        public void HoldStill() { speed = 0; steer = 0; }

        // ------------------------------------------------------------ lights (SidCarLights shows them)
        public enum HeadMode : byte { Auto, On, Off }
        /// <summary>The driver's headlight switch: Auto (after dusk and in heavy rain), or switched on / off with L.
        /// Back to Auto whenever someone gets in.</summary>
        public HeadMode Headlights => headMode;
        HeadMode headMode;
        byte lightBits; bool autoDark; float brakeUntil;
        SidCarLights lights;
        public SidCarLights Lights => lights;
        /// <summary>Which lamps are lit (SidCarLights.Head / Brake): decided by the machine driving the car (a person,
        /// Call car, a test) and, for a car driven on another machine, the bits it publishes.  A parked car is dark.</summary>
        public byte LightBits => lightBits;

        /// <summary>L at the wheel: headlights on if they are off, off if they are on.</summary>
        public void ToggleHeadlights()
        {
            bool lit = (lightBits & SidCarLights.Head) != 0;
            headMode = lit ? HeadMode.Off : HeadMode.On;
            lightBits = (byte)(lit ? lightBits & ~SidCarLights.Head : lightBits | SidCarLights.Head);
            SidAudio.Play("ui_click", 0.35f, true);
            if (Driving == this && SidHUD.I && SidHUD.I.isActiveAndEnabled) SidHUD.I.Toast(lit ? "Headlights off  ·  L to switch them on" : "Headlights on", SidUI.Sea, 2);
        }
        /// <summary>Audit / test hook: set the switch directly.</summary>
        public void SetHeadlights(HeadMode mode) { headMode = mode; }

        /// <summary>Dark enough for headlights: from early dusk (the street lamps' glow) or in heavy rain, with a little
        /// hysteresis so they don't flicker at the threshold.</summary>
        bool AutoDark()
        {
            float glow = SidneyDayCycle.LampGlow(Shader.GetGlobalFloat(NightId));
            float rain = SidWeather.I ? SidWeather.I.Rain : 0;
            float dark = Mathf.Max(glow, Mathf.InverseLerp(0.35f, 0.6f, rain));
            autoDark = autoDark ? dark > 0.03f : dark > 0.09f;
            return autoDark;
        }
        static readonly int NightId = Shader.PropertyToID("_SidneyNight");

        /// <summary>Lights for a car simulated here: <paramref name="occupied"/> when someone (or Call car) drives it.</summary>
        void UpdateLights(bool occupied, float throttle, bool handbrake)
        {
            if (!occupied) { lightBits = 0; return; }
            bool headOn = headMode == HeadMode.On || (headMode == HeadMode.Auto && AutoDark());
            // braking: the handbrake, pedal against the motion, or standing still with a foot on the brake
            bool braking = handbrake || (throttle > 0.1f && speed < -0.2f) || (throttle < -0.1f && speed > 0.2f)
                || (Mathf.Abs(speed) < 0.3f && Mathf.Abs(throttle) < 0.1f);
            if (braking) brakeUntil = Time.time + 0.2f;          // hold a moment: no flicker on a tap
            lightBits = (byte)((headOn ? SidCarLights.Head : 0) | (Time.time < brakeUntil ? SidCarLights.Brake : 0));
        }

        float testThrottle, testSteer, testUntil;
        /// <summary>Automated tour hook: hold the throttle / steering for a while.</summary>
        public void TestDrive(float throttle, float steering, float seconds) { testThrottle = throttle; testSteer = steering; testUntil = Time.time + seconds; }

        void Update()
        {
            bool driving = Driving == this;
            var game = SidGame.I;
            // a passenger has no controls, only the door
            if (Riding == this && game && game.Mode == SidGame.GameMode.Play && Time.frameCount > enteredFrame + 2
                && (Input.GetKeyDown(KeyCode.E) || Input.GetKeyDown(KeyCode.F) || SidPov.UsePulse)) GetOut();
            if (following && !driving) { lightBits = followLights; FollowNet(Time.deltaTime); return; }
            bool control = driving && game && game.Mode == SidGame.GameMode.Play;
            float throttle = 0, steerIn = 0; bool handbrake = false;
            if (control)
            {
                throttle = Input.GetAxisRaw("Vertical");
                steerIn = Input.GetAxisRaw("Horizontal");
                handbrake = Input.GetKey(KeyCode.Space);
                // the same E press that got us in must not get us straight back out
                if ((Input.GetKeyDown(KeyCode.E) || Input.GetKeyDown(KeyCode.F) || SidPov.UsePulse) && Time.frameCount > enteredFrame + 2) { Exit(); return; }
                if (Time.time < testUntil) { throttle = testThrottle; steerIn = testSteer; }
                if (Mathf.Abs(throttle) > .05f || Mathf.Abs(steerIn) > .05f || handbrake) SidCarCall.Manual(this);
                else if (ReadDriveClick())
                {
                    var cam = SidCamera.I ? SidCamera.I.cam : Camera.main;
                    if (cam)
                    {
                        var ray = cam.ScreenPointToRay(Input.mousePosition);
                        float distance = float.PositiveInfinity; Vector3 point = default;
                        foreach (var hit in Physics.RaycastAll(ray, 850f, SidTraffic.WorldMask, QueryTriggerInteraction.Ignore))
                            if (hit.distance < distance && !hit.transform.IsChildOf(transform) && SidVehiclePlacement.IsGround(hit.collider))
                            { distance = hit.distance; point = hit.point; }
                        if (distance < float.PositiveInfinity)
                        {
                            SidClickMarker.PulseAtPointer(Input.mousePosition);
                            if (SidCarCall.DriveTo(this, point)) SidClickMarker.Show(point,Vector3.up,false,true,true);
                        }
                    }
                }
                if (Input.GetKeyDown(KeyCode.H) && Time.time > hornAt) { hornAt = Time.time + 0.6f; SidAudio.PlayAt("car_horn", transform.position, 0.8f); SidTraffic.Honk(transform.position); }
                if (Input.GetKeyDown(KeyCode.L)) ToggleHeadlights();
            }
            if (Autopilot && (!driving || SidCarCall.DrivingRoute(this))) { throttle = apThrottle; steerIn = apSteer; handbrake = apBrake; }
            UpdateLights(driving || Autopilot, throttle, handbrake);
            float dt = Time.deltaTime;
            // longitudinal
            if (handbrake) speed = Mathf.MoveTowards(speed, 0, brake * 1.3f * dt);
            else if (throttle > 0.1f) speed = speed < -0.2f ? Mathf.MoveTowards(speed, 0, brake * dt) : Mathf.MoveTowards(speed, maxSpeed, accel * throttle * dt * (1.15f - speed / maxSpeed * 0.6f));
            else if (throttle < -0.1f) speed = speed > 0.2f ? Mathf.MoveTowards(speed, 0, brake * dt) : Mathf.MoveTowards(speed, -reverseSpeed, accel * 0.7f * dt);
            else speed = Mathf.MoveTowards(speed, 0, drag * dt);
            // steering: tighter at low speed, gentler at high speed
            float steerMax = Mathf.Lerp(maxSteer, maxSteer * 0.38f, Mathf.Abs(speed) / maxSpeed);
            steer = Mathf.MoveTowards(steer, steerIn * steerMax, 110 * dt);
            // two cars already touching (online, two friends parked in one bay) may still drive apart
            bool boxedIn = Mathf.Abs(speed) > 0.01f && !SidVehiclePlacement.VehiclesClear(transform, footprint, transform.position, transform.rotation, .01f);
            if (Mathf.Abs(speed) > 0.05f)
            {
                float yawRate = speed / wheelBase * Mathf.Tan(steer * Mathf.Deg2Rad) * Mathf.Rad2Deg;
                var turned = Quaternion.AngleAxis(yawRate * dt, Vector3.up) * transform.rotation;
                if (boxedIn || SidVehiclePlacement.VehiclesClear(transform, footprint, transform.position, turned, .01f)) transform.rotation = turned;
            }
            // move with a forward sweep: walls, fences, other cars and people get a cute bump
            if (Mathf.Abs(speed) > 0.01f)
            {
                Vector3 dir = transform.forward * Mathf.Sign(speed);
                float dist = Mathf.Abs(speed) * dt;
                var center = transform.position + transform.up * (halfExtents.y + 0.35f);
                bool blocked = false;
                if (box) box.enabled = false;
                if (Physics.BoxCast(center, new Vector3(halfExtents.x * 0.92f, halfExtents.y * 0.6f, halfExtents.z * 0.5f), dir, out var hit, transform.rotation, dist + halfExtents.z * 0.5f + 0.15f, Mask, QueryTriggerInteraction.Ignore))
                    blocked = hit.normal.y < 0.6f;
                if (box) box.enabled = true;
                var other = driving || Autopilot ? CarAhead(dir, dist) : null;
                var person = driving || Autopilot ? PersonAhead(dir, dist) : null;
                var friend = person && !Autopilot ? person.GetComponent<SidNetPlayer>() : null;
                if (friend)
                {
                    // a friend on foot online: knocked over (or, slowly, shoved along) on their own machine, via the host
                    var side = Vector3.Dot(person.position - transform.position, transform.right) >= 0 ? transform.right : -transform.right;
                    bool fast = Mathf.Abs(speed) > SidNetCars.TumbleSpeed;
                    if (SidNetCars.Bump(friend, this, fast ? dir * 0.75f + side * 0.65f : dir, Mathf.Abs(speed)))
                    { Squash(0.6f); SidAudio.PlayAt("bonk", transform.position, 0.8f); }
                    speed = 0;
                }
                else if (person)
                {
                    // a bump knocks the pedestrian over (they're fine!) and the car stops
                    if (Mathf.Abs(speed) > 1.2f && !Autopilot)
                    {
                        var side = Vector3.Dot(person.position - transform.position, transform.right) >= 0 ? transform.right : -transform.right;
                        Knock(person, dir * 0.75f + side * 0.65f);
                        Squash(0.6f); SidAudio.PlayAt("bonk", transform.position, 0.8f);
                    }
                    speed = 0;
                }
                else if (blocked || other)
                {
                    if (Mathf.Abs(speed) > 2.2f && Time.time > bump && !Autopilot)
                    {
                        bump = Time.time + 0.35f;
                        SidAudio.PlayAt("boing", transform.position, 0.75f); SidAudio.PlayAt("car_bump", transform.position, 0.35f);
                        Squash(Mathf.Clamp01(Mathf.Abs(speed) / maxSpeed) * 0.8f + 0.3f);
                        if (other) other.Bumped(dir);
                        speed = -speed * 0.3f;                    // bounce back a little, then keep driving
                    }
                    else speed = 0;
                }
                else
                {
                    var next = transform.position + dir * dist;
                    // don't roll into the sea or off the edge of the world
                    if (!SidVehiclePlacement.Ground(next, out _) || !(boxedIn || SidVehiclePlacement.VehiclesClear(transform, footprint, next, transform.rotation, .01f))) speed = 0;
                    else transform.position = next;
                }
            }
            AnimateSquash(dt);
            SnapToGround(false);
            WheelsAndEngine(driving || Autopilot, dt);
            if (driving && SidPlayer.I) SidPlayer.I.transform.SetPositionAndRotation(transform.position, transform.rotation);
            CarryPassenger();
            // camera settles behind the car when the mouse is idle
            if (driving && SidCamera.I)
            {
                if (Mathf.Abs(Input.GetAxis("Mouse X")) + Mathf.Abs(Input.GetAxis("Mouse Y")) > 0.05f) idleLook = 1.6f;
                idleLook -= dt;
                if (idleLook <= 0 && Mathf.Abs(speed) > 1f)
                    SidCamera.I.yaw = Mathf.LerpAngle(SidCamera.I.yaw, transform.eulerAngles.y + (speed < 0 ? 0 : 0), 1 - Mathf.Exp(-1.8f * dt));
            }
        }

        bool ReadDriveClick()
        {
            bool free=SidPov.Click && !SidDriveMenu.ConsumesClick && !SidPov.PointerOverUI &&
                !Input.GetMouseButton(1) && !Input.GetMouseButton(2) && Time.frameCount>enteredFrame+2;
            if (!free) { aiming=false; return false; }
            if (Input.GetMouseButtonDown(0)) { clickStart=Input.mousePosition; aiming=true; }
            if (((Vector2)Input.mousePosition-clickStart).sqrMagnitude>64) aiming=false;
            if (!Input.GetMouseButtonUp(0)) return false;
            bool confirmed=aiming; aiming=false; return confirmed;
        }

        void WheelsAndEngine(bool driven, float dt)
        {
            wheelSpin += speed * dt / Mathf.Max(0.1f, wheelRadius) * Mathf.Rad2Deg;
            for (int i = 0; i < wheels.Length; i++)
                if (wheels[i]) wheels[i].localRotation = Quaternion.Euler(0, i < 2 ? steer : 0, 0) * Quaternion.Euler(wheelSpin, 0, 0);
            // engine hum
            if (engine && engine.clip)
            {
                float target = driven ? 0.25f + Mathf.Abs(speed) / maxSpeed * 0.35f : 0;
                engineLevel = Mathf.MoveTowards(engineLevel, target, dt);
                engine.volume = engineLevel * SidSave.Settings.sfx;
                engine.pitch = 0.8f + Mathf.Abs(speed) / maxSpeed * 0.9f;
            }
        }

        /// <summary>Our own (hidden) player root rides in its seat, so everything that asks where we are gets the car.</summary>
        void CarryPassenger()
        {
            if (Riding == this && SidPlayer.I) SidPlayer.I.transform.SetPositionAndRotation(Seat(RideSeat).position, transform.rotation);
        }

        /// <summary>Glide after the pose the driver's machine sends (about 30 times a second): no physics here.</summary>
        void FollowNet(float dt)
        {
            if ((transform.position - followPos).sqrMagnitude > 64) transform.SetPositionAndRotation(followPos, followRot);
            else
            {
                float k = 1 - Mathf.Exp(-14f * dt);
                transform.SetPositionAndRotation(Vector3.Lerp(transform.position, followPos, k), Quaternion.Slerp(transform.rotation, followRot, k));
            }
            if (followDriven) speed = followSpeed;
            else if (dt > 0 && lastFollowPos != Vector3.zero)
            {
                // a car sent off by its owner (Call car) is published as a plain pose: read its speed from how it glides
                float v = Vector3.Dot(transform.position - lastFollowPos, transform.forward) / dt;
                speed = Mathf.Lerp(speed, Mathf.Abs(v) < 0.05f ? 0 : v, 1 - Mathf.Exp(-8f * dt));
            }
            lastFollowPos = transform.position;
            steer = Mathf.MoveTowards(steer, followSteer, 110 * dt);
            AnimateSquash(dt);
            WheelsAndEngine(followDriven, dt);
            CarryPassenger();
        }

        /// <summary>A pedestrian right against the bumper, in the direction we're moving.</summary>
        Transform PersonAhead(Vector3 dir, float step)
        {
            float sgn = Vector3.Dot(dir, transform.forward) >= 0 ? 1 : -1;
            bool Touching(Vector3 at)
            {
                var l = transform.InverseTransformPoint(at);
                float z = l.z * sgn;
                return Mathf.Abs(l.x) < halfExtents.x + 0.35f && z > halfExtents.z - 0.4f && z < halfExtents.z + 0.45f + step && Mathf.Abs(l.y) < 2f;
            }
            foreach (var w in SidWalker.All) if (w && !w.Knocked && Touching(w.transform.position)) return w.transform;
            foreach (var n in SidNPC.All) if (n && !n.atHome && !n.Knocked && Touching(n.transform.position)) return n.transform;
            // friends on foot online, where this town shows them or where the host last put them; still a wall while
            // they lie on the ground, so a car can't roll over anyone
            if (SidOnline.InSession)
                foreach (var p in SidNetPlayer.All)
                    if (p && p.IsSpawned && !p.IsOwner && p.OutAndAbout && (Touching(p.transform.position) || Touching(p.AcceptedPosition))) return p.transform;
            return null;
        }

        /// <summary>A traffic car right in front of the bumper (they don't block physics casts).</summary>
        SidTrafficCar CarAhead(Vector3 dir, float step)
        {
            if (!SidTraffic.I) return null;
            float sgn = Vector3.Dot(dir, transform.forward) >= 0 ? 1 : -1;
            foreach (var c in SidTraffic.I.Cars)
            {
                if (!c) continue;
                var l = transform.InverseTransformPoint(c.transform.position);
                float z = l.z * sgn;
                if (Mathf.Abs(l.x) < halfExtents.x + 0.85f && z > 0 && z < halfExtents.z + 2.3f + step) return c;
            }
            return null;
        }

        static void Knock(Transform who, Vector3 push)
        {
            var w = who.GetComponent<SidWalker>(); if (w) { w.Knock(push); return; }
            var n = who.GetComponent<SidNPC>(); if (n) n.Knock(push);
        }

        /// <summary>A springy cartoon squash of the car body.</summary>
        public void Squash(float amount) { squash = Mathf.Max(squash, amount); squashT = 0; }
        float squashT;
        void AnimateSquash(float dt)
        {
            if (visuals == null)
            {
                var list = new List<Transform>();
                foreach (Transform c in transform) if (c.GetComponentInChildren<Renderer>() && !c.GetComponent<SidInteractable>() && !c.name.StartsWith("Seat ")) list.Add(c);
                visuals = list.ToArray(); visualScale = new Vector3[visuals.Length];
                for (int i = 0; i < visuals.Length; i++) visualScale[i] = visuals[i].localScale;
            }
            if (squash <= 0.001f) return;
            squashT += dt;
            float k = squash * Mathf.Exp(-squashT * 5f) * Mathf.Cos(squashT * 22f);
            if (squashT > 1.2f) { squash = 0; k = 0; }
            for (int i = 0; i < visuals.Length; i++)
                if (visuals[i]) visuals[i].localScale = Vector3.Scale(visualScale[i], new Vector3(1 + 0.12f * k, 1 - 0.18f * k, 1 + 0.06f * k));
        }

        void SnapToGround(bool instant)
        {
            var f = transform.position + transform.forward * halfExtents.z * 0.8f;
            var b = transform.position - transform.forward * halfExtents.z * 0.8f;
            bool hf = SidVehiclePlacement.Ground(f, out float hitF);
            bool hb = SidVehiclePlacement.Ground(b, out float hitB);
            if (!hf && !hb) return;
            float yF = hf ? hitF : hitB, yB = hb ? hitB : hitF;
            float y = (yF + yB) * 0.5f;
            var p = transform.position;
            p.y = instant ? y : Mathf.Lerp(p.y, y, 1 - Mathf.Exp(-14 * Time.deltaTime));
            transform.position = p;
            float pitch = Mathf.Atan2(yB - yF, halfExtents.z * 1.6f) * Mathf.Rad2Deg;
            var e = transform.eulerAngles;
            transform.rotation = Quaternion.Euler(Mathf.Clamp(pitch, -12, 12), e.y, 0);
        }
    }
}
