using System.Linq;
using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>Third-person walker: camera-relative movement, walk / jog, smooth turning,
    /// gravity, sitting on seats, interaction targeting, emotes and footsteps.</summary>
    [RequireComponent(typeof(CharacterController))]
    public class SidPlayer : MonoBehaviour
    {
        public static SidPlayer I;
        public SidCharacter body;
        public SidCharacter[] heroes;           // bodies built into the Player root (Update 2.0: Alex); other looks are spawned from the catalog
        public float walkSpeed = 2.3f, jogSpeed = 5.2f, turnSpeed = 900f;
        /// <summary>Audits only: stands in for the movement keys (x strafe, z forward) and Shift while non-zero.</summary>
        public static Vector3 TestInput; public static bool TestRun;
        public bool Indoors { get; private set; }
        /// <summary>Inside one of the closed rooms reached through a door (shops, lobbies): no weather, no swimming.</summary>
        public bool InInterior;
        float faceUntil; Vector3 faceAt;
        public SidInteractable Target { get; private set; }
        public SidInteractable SeatedOn { get; private set; }
        public bool GroundSitting { get; private set; }
        public bool IsSeated => GroundSitting || SeatedOn;
        Transform groundSeatPoint;
        /// <summary>Out of our depth in the sea: floating at the surface and swimming.</summary>
        public bool Swimming { get; private set; }
        /// <summary>In the air after a jump or off a ledge.</summary>
        public bool Airborne => airborne;
        public const float SwimDepth = 0.08f;      // how far the root sits below the water surface while swimming
        float strokeDist;
        Vector3 safeDry, safeWater;
        bool hasDry, hasWater;
        SidBoat standingBoat;
        Vector3 boatFeet;
        CharacterController cc;
        SidPlayerNavigation navigation;
        Vector3 beforeSeat;
        float seatFloorY;
        public SidPlayerNavigation Navigation => navigation ?? (navigation = new SidPlayerNavigation(GetComponent<CharacterController>()));
        SidClickMove click;
        /// <summary>Point and click walking (SidPov.Click): a click on the ground walks there, a click on a thing uses it.</summary>
        public SidClickMove Click => click ?? (click = new SidClickMove(this, GetComponent<CharacterController>()));
        SidShoreSwim shore;
        /// <summary>"Go to Shore" (SH-053): finds the nearest place to climb out, swims there and climbs out.</summary>
        public SidShoreSwim Shore => shore ?? (shore = new SidShoreSwim(this));
        Vector3 velocity; float vy, stepDist, speedNow, lastGrounded = -1; bool airborne;
        const float JumpSpeed = 5.6f;
        public bool frozen;
        const float AnimRate = 1.6f;

        void Awake()
        {
            I = this; cc = GetComponent<CharacterController>(); if (!body) body = GetComponentInChildren<SidCharacter>();
            navigation = new SidPlayerNavigation(cc);
            Physics.IgnoreLayerCollision(gameObject.layer, 8);       // the shore walls (layer 8) only keep townsfolk and cars out of the sea
            // the scene's own Alex: every other look borrows her controller, culling and layer, and she stays (hidden) for an instant switch back
            if (heroes != null) foreach (var h in heroes) if (h && h.castId == SidLooks.DefaultModel) builtIn = h;
            if (!builtIn) builtIn = body;
            if (builtIn && builtIn.animator) { PlayerController = builtIn.animator.runtimeAnimatorController; playerCulling = builtIn.animator.cullingMode; }
            if (builtIn) bodyLayer = builtIn.gameObject.layer;
        }

        // ------------------------------------------------------------ wardrobe: one persistent root, interchangeable bodies
        // The root (controller, camera target, interaction, saves) never changes; only the visual child does.
        SidCharacter builtIn;
        AnimatorCullingMode playerCulling = AnimatorCullingMode.CullUpdateTransforms;
        int bodyLayer; float refScale = 0.546f, gaitScale = 1f;
        /// <summary>The animator controller every worn body plays (the heroes' shared SidneyCharacter controller).</summary>
        public RuntimeAnimatorController PlayerController { get; private set; }
        /// <summary>Catalog id of the body being worn.</summary>
        public string ModelId => body ? body.castId : "";
        /// <summary>Why the last SetModel call failed (null when it succeeded).</summary>
        public string LastModelError { get; private set; }
        static readonly HumanBodyBones[] RequiredBones = {
            HumanBodyBones.Hips, HumanBodyBones.Spine, HumanBodyBones.Chest, HumanBodyBones.Head,
            HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm, HumanBodyBones.LeftHand, HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm, HumanBodyBones.RightHand,
            HumanBodyBones.LeftUpperLeg, HumanBodyBones.LeftLowerLeg, HumanBodyBones.LeftFoot, HumanBodyBones.RightUpperLeg, HumanBodyBones.RightLowerLeg, HumanBodyBones.RightFoot };

        /// <summary>Kept for older callers that pick a built-in body by slot.</summary>
        public void SetHero(int index)
        {
            if (heroes == null || heroes.Length == 0) return;
            var h = heroes[Mathf.Clamp(index, 0, heroes.Length - 1)];
            if (h) SetModel(h.castId, false);
        }

        /// <summary>Wear a catalog model (or a body built into the Player root) without touching the root: position,
        /// facing, camera, interaction target, seat, swim and vehicle state all carry over.  <paramref name="persist"/>
        /// records it in the save and settings right away (false for wardrobe try-on previews).  Returns false and
        /// keeps the current body when the model is unknown or fails validation (LastModelError says why).</summary>
        public bool SetModel(string id, bool persist = true)
        {
            if (string.IsNullOrEmpty(id)) id = SidLooks.DefaultModel;
            LastModelError = null;
            // a character changing its hair, skin or eye colour keeps its body (no pop, the animation carries on)
            if (body && body.castId != id && body.gameObject.activeSelf && SidAppearance.IsKey(id))
            {
                var worn = body.GetComponent<SidAvatarBody>();
                if (worn && worn.Restyle(id)) { foreach (var r in body.GetComponentsInChildren<Renderer>()) r.enabled = BodyVisible; ModelChanged?.Invoke(body.castId); id = body.castId; }
            }
            if (!body || body.castId != id || !body.gameObject.activeSelf)
            {
                SidCharacter next = null; bool spawned = false;
                if (heroes != null) foreach (var h in heroes) if (h && h.castId == id) next = h;
                if (!next)
                {
                    next = SidCharacterCatalog.Spawn(id, transform, PlayerController, out var error);
                    if (!next) { LastModelError = error; Debug.LogWarning("wardrobe: cannot wear " + id + ": " + error); return false; }
                    spawned = true;
                    next.animator.cullingMode = playerCulling;
                    SetLayer(next.transform, bodyLayer);
                }
                var old = body;
                if (old) { old.CancelAction(); old.Eat(false); old.Dance(false); }
                if (old && old == builtIn && old.gameObject.activeInHierarchy && old.animator && old.animator.isHuman) refScale = old.animator.humanScale;
                next.gameObject.SetActive(true);                 // wakes the animator (avatar bound)
                if (spawned && !Fits(next, out var why))
                {
                    next.gameObject.SetActive(false); Destroy(next.gameObject); LastModelError = why;
                    Debug.LogWarning("wardrobe: " + id + " does not fit the player: " + why);
                    return false;
                }
                if (old && old != next) { if (IsBuiltIn(old)) old.gameObject.SetActive(false); else Destroy(old.gameObject); }
                if (heroes != null) foreach (var h in heroes) if (h && h != next) h.gameObject.SetActive(false);
                body = next;
                id = next.castId;                                 // (a created character's key comes back made valid)
                // a smaller body takes shorter strides: play its walk faster so the feet keep up (exactly 1 for Alex)
                gaitScale = next == builtIn || !next.animator.isHuman ? 1f : Mathf.Clamp(refScale / Mathf.Max(0.2f, next.animator.humanScale), 0.8f, 1.3f);
                RestoreBodyState();
                ModelChanged?.Invoke(id);
            }
            if (persist) Persist(id);
            return true;
        }
        /// <summary>Raised after the worn body changed (try-ons included), with the model id.</summary>
        public static event System.Action<string> ModelChanged;

        bool IsBuiltIn(SidCharacter c) { if (heroes != null) foreach (var h in heroes) if (h == c) return true; return false; }
        static void SetLayer(Transform t, int layer) { t.gameObject.layer = layer; for (int i = 0; i < t.childCount; i++) SetLayer(t.GetChild(i), layer); }

        /// <summary>Runtime check of a spawned body (the installer validated it with the idle pose too): a valid humanoid
        /// with every bone the animations, seat fitting, IK, snacks and the first-person eye use, at a scale the 1.7 m capsule suits.</summary>
        static bool Fits(SidCharacter c, out string why)
        {
            why = null;
            var a = c.animator;
            if (!a || !a.avatar || !a.avatar.isValid || !a.isHuman) { why = "not a valid humanoid"; return false; }
            float s = a.humanScale;
            if (s < 0.3f || s > 0.8f) { why = "human scale " + s.ToString("0.00") + " is outside 0.3-0.8"; return false; }
            foreach (var b in RequiredBones) if (!a.GetBoneTransform(b)) { why = "missing bone " + b; return false; }
            return true;
        }

        /// <summary>The new body picks up whatever the old one was doing.</summary>
        void RestoreBodyState()
        {
            var b = body; if (!b) return;
            b.Move(0);
            if (b.animator) b.animator.speed = 1;
            b.SetGrounded(!airborne);
            b.Swim(Swimming);
            if (InVehicle && InVehicle.OpenCabin) SeatInCabin();
            else if (SeatedOn && SeatedOn.seat) b.SitAt(SeatedOn.seat, SeatedOn.seatTop);
            else if (GroundSitting && groundSeatPoint) b.SitAt(groundSeatPoint, 0, true);
            else b.Sit(false);                                  // a body put away mid-sit must not come back sitting
            foreach (var r in b.GetComponentsInChildren<Renderer>()) r.enabled = BodyVisible;
        }

        /// <summary>Remember the worn model in the save and the settings (the title screen shows it), and tell co-op friends.</summary>
        void Persist(string id)
        {
            var s = SidSave.State;
            if (s != null) { if (s.look == null) s.look = new SidLook(); s.look.modelId = id; s.look.hero = SidLooks.LegacyAlexIndex; }
            SidSave.Settings.modelId = id;
            SidSave.SaveSettings();
            if (SidGame.I && SidGame.I.Started) SidGame.I.SaveNow(false);
            SidNet.LookChanged();
        }

        /// <summary>Automated test hook: wear a model and save it (false + LastModelError when it cannot be worn).</summary>
        public bool TestWear(string id) => SetModel(id, true);

        // ------------------------------------------------------------ taxi passenger
        public Transform RidingIn { get; private set; }
        public void Ride(Transform taxi)
        {
            StopKnock(); EndHandshake(); click?.Stop();
            if (IsSeated) Stand(true);
            body?.CancelAction();
            RidingIn = taxi; cc.enabled = false; velocity = Vector3.zero; vy = 0; speedNow = 0;
            if (body) { foreach (var r in body.GetComponentsInChildren<Renderer>()) r.enabled = false; body.Move(0); }
        }
        public void LeaveRide(Vector3 at, float yaw)
        {
            RidingIn = null;
            if (body) foreach (var r in body.GetComponentsInChildren<Renderer>()) r.enabled = true;
            transform.position = at; transform.rotation = Quaternion.Euler(0, yaw, 0);
            cc.enabled = true;
            if (SidCamera.I) { SidCamera.I.target = transform; SidCamera.I.Snap(); }
        }

        public void Teleport(Vector3 p, float yaw, SidRoom preserveRoom = null)
        {
            SidNetPlayer.Local?.MarkMotionWarp();
            if (SidNet.I) SidNet.I.MarkContactWarp();
            StopKnock(); EndHandshake(); click?.Stop();
            if (IsSeated) Stand(true);
            Navigation.Reset();
            hasDry = hasWater = false;
            standingBoat = null;
            body?.CancelAction(); body?.Eat(false);
            if (InVehicle) { SidVehicle.Abandon(InVehicle); ExitVehicle(p, yaw); if (SidCamera.I) SidCamera.I.target = transform; }
            if (Aboard) { Aboard.Abandon(); if (SidCamera.I) SidCamera.I.target = transform; }
            if (RidingIn) { RidingIn = null; if (body) foreach (var r in body.GetComponentsInChildren<Renderer>()) r.enabled = true; }
            cc.enabled = false; transform.position = p; transform.rotation = Quaternion.Euler(0, yaw, 0); cc.enabled = true;
            InInterior = false;
            if (!preserveRoom || SidRoom.Current != preserveRoom) SidRoom.LeaveCurrent();
            velocity = Vector3.zero; vy = 0; speedNow = 0; airborne = false;
            if (Swimming) SetSwimming(false);
            if (SidCamera.I) SidCamera.I.Snap();
        }

        /// <summary>The boat we are driving (SidPlayerBoat).  Unlike a car the body stays visible: friends see the captain at the helm.</summary>
        public SidPlayerBoat Aboard { get; private set; }
        public void EnterBoat(SidPlayerBoat boat)
        {
            StopKnock(); EndHandshake(); click?.Stop();
            if (IsSeated) Stand(true);
            body?.CancelAction();
            if (Swimming) SetSwimming(false);
            Aboard = boat; cc.enabled = false; velocity = Vector3.zero; vy = 0; speedNow = 0; airborne = false;
            standingBoat = null;
            body?.Move(0);
        }
        public void ExitBoat(Vector3 at, float yaw)
        {
            SidNetPlayer.Local?.MarkMotionWarp();
            if (SidNet.I) SidNet.I.MarkContactWarp();
            Aboard = null;
            transform.position = at; transform.rotation = Quaternion.Euler(0, yaw, 0);
            cc.enabled = true;
        }

        public SidVehicle InVehicle { get; private set; }
        bool BodyVisible => !RidingIn && (!InVehicle || InVehicle.OpenCabin);

        internal void SeatInCabin()
        {
            var seat = InVehicle.Seat(SidVehicle.Riding == InVehicle ? InVehicle.RideSeat : 0);
            transform.SetPositionAndRotation(seat.position, seat.rotation);
            body?.SitAt(seat, InVehicle.seatTop);
        }

        public void EnterVehicle(SidVehicle v)
        {
            StopKnock(); EndHandshake(); click?.Stop();
            if (IsSeated) Stand(true);
            body?.CancelAction();
            InVehicle = v; cc.enabled = false; velocity = Vector3.zero; vy = 0; speedNow = 0;
            standingBoat = null;
            if (v.OpenCabin) SeatInCabin();
            else if (body) foreach (var r in body.GetComponentsInChildren<Renderer>()) r.enabled = false;
            body?.Move(0);
        }
        public void ExitVehicle(Vector3 at, float yaw)
        {
            SidNetPlayer.Local?.MarkMotionWarp();
            if (SidNet.I) SidNet.I.MarkContactWarp();
            if (InVehicle && InVehicle.OpenCabin) body?.Sit(false);
            InVehicle = null;
            Navigation.Reset(); hasDry = hasWater = false;
            velocity = Vector3.zero; vy = 0; speedNow = 0;
            click?.Stop();
            if (body) foreach (var r in body.GetComponentsInChildren<Renderer>()) r.enabled = true;
            if (body && SidSave.State != null) SidLooks.Apply(body, SidSave.State.look);   // only the chosen hairstyle
            transform.position = at; transform.rotation = Quaternion.Euler(0, yaw, 0);
            cc.enabled = true;
        }

        void Update()
        {
            var game = SidGame.I;
            if (InVehicle || Aboard) { Target = null; Indoors = false; return; }
            if (RidingIn) { transform.SetPositionAndRotation(RidingIn.position, RidingIn.rotation); Target = null; Indoors = false; return; }
            // Boats update first. Sync their hulls before swimming or querying a deck.
            if (SidBoat.All.Count > 0) Physics.SyncTransforms();
            CarryByBoat();
            bool control = game && game.CanUseGameplayInput && !frozen && !Knocked && !ShakingHands;
            // the cottage, or any registered home (a house on a claimed plot) the player stands in
            // (a house's garden is a home you can decorate, but you walk and run in it as outdoors)
            var home = SidHomes.All.Count > 0 ? SidHomes.Current : null;
            Indoors = (SidWorld.I && SidWorld.I.InHome(transform.position)) || (home != null && !home.garden);
            // point and click (SidPov): the mouse says where to go; the keys below still work and take over when pressed
            bool pointing = SidPov.Click;
            if (!pointing) click?.Stop();
            if (IsSeated)
            {
                body?.Move(0);
                bool going = pointing && Click.Pointer(control);          // a click on the ground: up, and off we go
                if (control && (going || SidPov.UsePulse || Input.GetKeyDown(KeyCode.E) || Input.GetKeyDown(KeyCode.G) || Input.GetKeyDown(KeyCode.X)
                    || Mathf.Abs(Input.GetAxisRaw("Vertical")) > 0.1f || Mathf.Abs(Input.GetAxisRaw("Horizontal")) > 0.1f || Input.GetKeyDown(KeyCode.Space)))
                {
                    Stand();
                    if (going) Click.Replan();                            // (from where we stand now, not from the seat)
                }
                if (control && Input.GetKeyDown(KeyCode.B)) SidPhone.Open("actions");
                Target = null;
                return;
            }
            Vector3 input = Vector3.zero;
            if (control)
            {
                input = new Vector3(Input.GetAxisRaw("Horizontal"), 0, Input.GetAxisRaw("Vertical"));
                if (TestInput.sqrMagnitude > 0.0001f) input = TestInput;
                if (input.sqrMagnitude > 1) input.Normalize();
                if (input.sqrMagnitude > 0.01f || Input.GetKeyDown(KeyCode.X) || Input.GetKeyDown(KeyCode.Space)) body?.CancelAction();
            }
            if (pointing)
            {
                // a window, a tumble or a handshake has the controls: wherever we were going can wait for the next click
                if (!control) Click.Stop();
                else if (Click.Pointer(true)) { body?.CancelAction(); shore?.Cancel(); }      // (a click somewhere: that way instead)
            }
            if (input.sqrMagnitude > 0.01f) shore?.Cancel();                 // the movement keys take over from "Go to Shore"
            var cam = SidCamera.I ? SidCamera.I.transform : Camera.main ? Camera.main.transform : null;
            Vector3 fwd = cam ? Vector3.ProjectOnPlane(cam.forward, Vector3.up).normalized : Vector3.forward;
            if (fwd.sqrMagnitude < 0.01f) fwd = transform.forward;
            Vector3 right = Vector3.Cross(Vector3.up, fwd);
            Vector3 wish = fwd * input.z + right * input.x;
            bool shift = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift) || TestRun;
            bool run = SidSave.Settings.alwaysRun ^ shift;
            bool led = false;                                             // walking to where the pointer sent us
            SidInteractable reached = null;                               // ...and the thing it walked us up to, to use
            if (pointing && control)
            {
                if (wish.sqrMagnitude > 0.01f) Click.Stop();              // the movement keys take over
                else
                {
                    led = Click.Tick(Time.deltaTime, Swimming ? 1.9f : walkSpeed * (Indoors ? 0.85f : 1f), Swimming ? 2.9f : jogSpeed,
                        Swimming || !Indoors, SidSave.Settings.alwaysRun, out wish, out bool jogging);
                    if (led) run = jogging ^ shift;
                    reached = Click.TakeArrived();
                }
            }
            // "Go to Shore" (SH-053): the same swimming, steered along the way it found; at the ledge's foot it climbs out.
            // (Here, with the keys and the pointer, so the speed and the turn below follow it as they follow them.)
            bool shoreClimb = false; Vector3? ledge = null;
            if (Swimming && shore != null && shore.Active)
            {
                if (!control) wish = Vector3.zero;           // (a window is open: tread water till it shuts)
                else
                {
                    wish = shore.Steer(out shoreClimb, out var landing); run = true;
                    if (shoreClimb) ledge = landing;
                }
            }
            if (ShakingHands) wish = HandshakeStep();
            float targetSpeed = wish.magnitude * (run && !Indoors && !ShakingHands ? jogSpeed : walkSpeed * (Indoors ? 0.85f : 1f));
            speedNow = Mathf.MoveTowards(speedNow, targetSpeed, (targetSpeed > speedNow ? 6f : 9f) * Time.deltaTime);
            if (wish.sqrMagnitude > 0.001f && !ShakingHands)
            {
                var q = Quaternion.LookRotation(wish.normalized, Vector3.up);
                // led by the pointer the turn is unhurried, so the walk reads as one smooth line
                transform.rotation = Quaternion.RotateTowards(transform.rotation, q, (led ? 540f : turnSpeed) * Time.deltaTime);
            }
            else if (Time.time < faceUntil)
            {
                // turn to whoever we're waving at (or shaking hands with)
                var to = Vector3.ProjectOnPlane(faceAt - transform.position, Vector3.up);
                if (to.sqrMagnitude > 0.01f) transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(to), 420 * Time.deltaTime);
            }
            // first person: the (hidden) body always faces where we look
            if (SidCamera.I && SidCamera.I.FirstPersonActive && !ShakingHands) transform.rotation = Quaternion.Euler(0, SidCamera.I.yaw, 0);
            // bumped by a friend's car: carried along the push like a walk (walls, cars and people still stop it)
            if (Knocked)
            {
                wish = knockLeft > 0 ? knockDir : Vector3.zero; speedNow = knockLeft > 0 ? knockSpeed : 0;
                if (knockDown && Time.time > knockUp) { knockDown = false; body?.Down(false); }
            }
            // the sea: once the floor drops away below chest height we float and swim
            float sea = SidWorld.I ? SidWorld.I.seaY : -1.7f;
            // the tutorial's practice meadow lies far outside the town's bounds (it keeps you in with its own fence)
            var area = SidTutorial.Active ? null : SidWorld.I?.NavigationArea;
            bool outdoors = !InInterior && !Indoors && !SidHomeGarden.InGarden;     // (a house's garden is its own space, not the town)
            // Validate before entering the swim branch; otherwise the old fall rescue
            // was never reached by someone swimming outside or underneath the town.
            if (outdoors && ((area != null && !area.Contains(transform.position, SidPlayerNavigation.ClearanceRadius))
                || transform.position.y < sea - 2f))
            { RecoverOutdoors(); return; }
            bool waterHere = outdoors && WaterAccessible(transform.position, sea);
            if (Swimming && !waterHere) { RecoverOutdoors(); return; }
            bool deep = waterHere && FloorBelow() < sea - 1.15f && transform.position.y < sea + 0.6f;
            if (!Swimming && deep) { StopKnock(); SetSwimming(true); }
            if (Swimming)
            {
                // swimming beside our own boat: E climbs aboard, as it does from the dock
                var ownBoat = SidPlayerBoat.Boardable(this);
                bool board = Input.GetKeyDown(KeyCode.E) || Input.GetKeyDown(KeyCode.F) || SidPov.UsePulse || (reached && reached.kind == SidKind.Vehicle);
                if (ownBoat && control && game.Mode == SidGame.GameMode.Play && Time.frameCount > SidVehicle.ExitFrame + 2 && board) { ownBoat.Use(); if (Aboard) return; }
                // (point and click: swimming to a spot on dry land tries the ledge ahead by itself, and so does a click on the prompt)
                bool climb = control && (shoreClimb || Input.GetKeyDown(KeyCode.Space) || SidPov.UsePulse || (led && Click.ClimbNow()));
                Swim(wish, run, climb, sea, Time.deltaTime, ledge); return;
            }
            if (outdoors && transform.position.y < sea + .5f && Navigation.DryLandAbove(transform.position, sea)
                && FloorBelow() < transform.position.y - 1.5f) { RecoverOutdoors(); return; }
            // House interiors live below town, with additional room slots online. Measure a fall
            // from the loaded room, otherwise valid entry is immediately rescued to our own home.
            float fallLimit = (SidRoom.Current ? SidRoom.Current.transform.position.y : 0) - 60f;
            if (transform.position.y < fallLimit && game) { game.ResetToHome(); return; }
            // gravity, then jumping (Space) with a little coyote time
            bool grounded = (cc.isGrounded || Navigation.PlayerSupport || (standingBoat && Navigation.BoatBelow(transform.position) == standingBoat)) && vy <= 0.5f;
            if (grounded) lastGrounded = Time.time;
            vy = grounded ? -2f : Mathf.Max(-25f, vy - 18f * Time.deltaTime);
            // (point and click hops by itself over the one thing it is told to: the tutorial's log)
            if (control && (Input.GetKeyDown(KeyCode.Space) || (led && Click.JumpNow())) && Time.time - lastGrounded < 0.15f && !airborne)
            {
                vy = JumpSpeed; airborne = true; lastGrounded = -1;
                standingBoat = null;
                body?.Jump(); SidAudio.Play("hop", 0.45f, true);
            }
            var flags = Navigation.Move(wish, speedNow, vy, Time.deltaTime, Indoors || InInterior);
            if (outdoors && (flags & CollisionFlags.Below) != 0 && Navigation.Floor(transform.position, transform.position.y, out var safe))
            { safeDry = safe; hasDry = true; }
            if (vy > 0 && (flags & CollisionFlags.Above) != 0) vy = 0;
            if (airborne && (cc.isGrounded || Navigation.PlayerSupport) && vy <= 0) { airborne = false; SidAudio.Play("pop", 0.3f, true); }
            RememberBoatSupport();
            body?.SetGrounded(!airborne || (cc.isGrounded && vy <= 0));
            var hv = Navigation.Velocity; hv.y = 0;
            if (knockLeft > 0) knockLeft = (flags & CollisionFlags.Sides) != 0 ? 0 : knockLeft - hv.magnitude * Time.deltaTime;
            // faster than the townsfolk: play the walk / jog cycles quicker so the feet keep up
            float v = Mathf.Min(hv.magnitude, speedNow + 0.2f);
            body?.Move(Knocked ? 0 : v / AnimRate);
            if (body && body.animator) body.animator.speed = Mathf.Lerp(1f, AnimRate * gaitScale, Mathf.Clamp01(v / 1.2f));
            // footsteps
            if (cc.isGrounded && !airborne && !Knocked) stepDist += v * Time.deltaTime;
            float stride = speedNow > 3.6f ? 2.05f : 1.35f;
            if (stepDist > stride && cc.isGrounded) { stepDist = 0; Footstep(); }
            // interaction target
            Target = FindTarget();
            var houseExit = SidHouseSecurity.ExitNear;
            if (houseExit) Target = houseExit;
            var taxiDoor = SidTaxi.DoorNear(transform.position);      // anywhere near a waiting taxi, E hops in
            if (taxiDoor) Target = taxiDoor;
            // (the E that just got us out of the car must not count again here, or we'd hop straight back in)
            bool houseSettingsKey = control && Input.GetKeyDown(KeyCode.F) && SidHouseSecurity.PromptVisible;
            if (houseSettingsKey) SidHouseSecurity.Open();
            else if (control && reached && Time.frameCount > SidVehicle.ExitFrame + 2) UseNow(reached);     // what a click walked us up to
            else if (control && Target && Time.frameCount > SidVehicle.ExitFrame + 2 && (Input.GetKeyDown(KeyCode.E) || Input.GetKeyDown(KeyCode.F) || SidPov.UsePulse)) game.Interact(Target);
            if (control && game.Mode == SidGame.GameMode.Play)
            {
                if (Input.GetKeyDown(KeyCode.B)) { SidPhone.Open("actions"); return; }
                if (Input.GetKeyDown(KeyCode.G)) SitOnGround();
                if (input.sqrMagnitude < 0.01f && !airborne)
                    for (int i = 1; i <= SidControls.EmoteNames.Length; i++) if (Input.GetKeyDown(KeyCode.Alpha0 + i)) PlayEmote(i);
            }
        }

        /// <summary>Point and click: use the person or thing a click walked us up to.  We turn to it; the rest is what E does.</summary>
        void UseNow(SidInteractable t)
        {
            if (!t || !t.isActiveAndEnabled || t.occupied || !t.Available || !SidGame.I) return;
            faceAt = t.transform.position; faceUntil = Time.time + 0.5f;
            SidGame.I.Interact(t);
        }

        /// <summary>Town Overview (SidTownOverview) is opening: stop on the spot — a walk under way (by click or by key)
        /// ends here, with no slide to a halt — and stay there; the overview's own game mode keeps the controls off.</summary>
        public void HoldStill()
        {
            click?.Stop();
            speedNow = 0; velocity.x = 0; velocity.z = 0;
            body?.Move(0);
        }

        /// <summary>The same action slots are used by the keyboard and the phone's Actions panel (SidControls.EmoteNames):
        /// 1 waves; 2 holds a hand out for a handshake (2 again, X or moving puts it away); 3, 4 and 5 dance (the same key
        /// again stops, another key changes the dance).</summary>
        public void PlayEmote(int slot)
        {
            if (!body || slot < 1 || slot > SidControls.EmoteNames.Length || Swimming || InVehicle || RidingIn || airborne || frozen || ShakingHands) return;
            if (SidGame.I && SidGame.I.Mode != SidGame.GameMode.Play && SidGame.I.Mode != SidGame.GameMode.Photo) return;     // (photo mode: a pose)
            if (IsSeated) Stand();
            click?.Stop();                                       // (an emote is played standing still)
            speedNow = 0; body.Move(0); body.Eat(false);
            if (body.animator) body.animator.speed = 1;
            bool wasDancing = body.Dancing, wasOffering = body.Offering; int wasStyle = body.DanceStyle;
            body.CancelAction();
            switch (slot)
            {
                case 1: WaveHello(); break;
                case 2: if (!wasOffering) OfferHand(); break;
                default:
                    int style = slot - 2;
                    if (!wasDancing || wasStyle != style) body.Dance(true, style);
                    break;
            }
            EmotePlayed?.Invoke(slot);
        }
        /// <summary>An emote slot (1-5) was played (the tutorial ticks them off).</summary>
        public static event System.Action<int> EmotePlayed;

        static bool offerHinted;
        /// <summary>Hold a hand out for a handshake: a friend standing by can press E to shake it (SidNetPlayer).</summary>
        void OfferHand()
        {
            body.Offer(true);
            if (offerHinted) return;
            offerHinted = true;
            SidHUD.I?.Toast(SidOnline.InSession ? "Hand held out: a friend beside you can press E to shake it. Move to stop."
                : "Hand held out for a handshake. Friends visiting your town can shake it with E. Move to stop.", SidUI.Sage, 4);
        }

        // ------------------------------------------------------------ shaking hands (Emotes update)
        float shakeLockUntil, shakeAt = -1, shakeStepUntil; Vector3 shakeStand; bool shakeStep; SidCharacter shakeWith;
        /// <summary>Shaking a friend's hand: turning to them, stepping in and shaking, with no controls for those two seconds.</summary>
        public bool ShakingHands => Time.time < shakeLockUntil;
        /// <summary>How long the shake itself takes (the clip lets go by 1.6 s and is back to standing by 1.9 s).</summary>
        public const float ShakeTime = 1.9f;

        /// <summary>Shake hands with a friend, once the host has agreed (SidNetPlayer): turn to face them, stepping to
        /// <paramref name="standAt"/> when given (the one who accepted), and shake after <paramref name="leadIn"/> seconds.
        /// <paramref name="partner"/> is their body as seen here: the two hands meet (SidCharacter.ShakeWith).</summary>
        public void BeginHandshake(SidCharacter partner, Vector3 partnerAt, Vector3? standAt, float leadIn)
        {
            if (!body || InVehicle || RidingIn || Swimming || Knocked) return;
            if (IsSeated) Stand();
            body.Eat(false);
            if (!body.Offering) body.CancelAction();     // a held-out hand goes straight into the shake
            shakeWith = partner;
            faceAt = partnerAt; faceUntil = Time.time + leadIn + ShakeTime;
            shakeStep = standAt.HasValue; shakeStand = standAt ?? transform.position;
            shakeAt = Time.time + leadIn; shakeStepUntil = shakeAt - 0.2f; shakeLockUntil = shakeAt + ShakeTime;
            speedNow = 0;
        }

        void EndHandshake() { shakeLockUntil = 0; shakeAt = -1; shakeStep = false; shakeWith = null; }

        /// <summary>While shaking hands: the short step in front of the friend (as a walking wish), then the shake itself once
        /// we have come to a stop (a moving body would leave the gesture at once).</summary>
        Vector3 HandshakeStep()
        {
            var wish = Vector3.zero;
            if (shakeStep)
            {
                var to = Vector3.ProjectOnPlane(shakeStand - transform.position, Vector3.up);
                if (to.magnitude < 0.04f || Time.time >= shakeStepUntil) shakeStep = false;
                else wish = to.normalized * Mathf.Clamp01(to.magnitude / 0.35f);
            }
            if (shakeAt > 0 && Time.time >= shakeAt && body && (speedNow < 0.05f || Time.time > shakeAt + 0.35f))
            {
                shakeAt = -1; shakeStep = false;
                body.Do(SidCharacter.Action.Handshake);
                body.ShakeWith(shakeWith);
                shakeLockUntil = Time.time + ShakeTime;
                SidAudio.Play("pop", 0.35f, true);
            }
            return wish;
        }

        /// <summary>Rest on any dry, reasonably level floor with room for the outstretched legs.</summary>
        public bool SitOnGround()
        {
            if (GroundSitting) { Stand(); return true; }
            if (!body || Swimming || InVehicle || RidingIn || airborne || frozen || !cc.enabled) return false;
            if (SidGame.I && SidGame.I.Mode != SidGame.GameMode.Play) return false;
            if (!Physics.Raycast(transform.position + Vector3.up * 0.35f, Vector3.down, out var floor, 0.75f, GroundMask, QueryTriggerInteraction.Ignore)
                || floor.normal.y < 0.94f || (!InInterior && SidWorld.I && floor.point.y < SidWorld.I.seaY + 0.03f))
            {
                SidHUD.I?.Toast("Find a dry, level spot to sit.", SidUI.Sea, 3); return false;
            }
            var ahead = floor.point + transform.forward * 0.45f;
            if (!Physics.Raycast(ahead + Vector3.up * 0.35f, Vector3.down, out var front, 0.6f, GroundMask, QueryTriggerInteraction.Ignore)
                || Mathf.Abs(front.point.y - floor.point.y) > 0.1f
                || Physics.OverlapSphere(ahead + Vector3.up * 0.25f, 0.18f, GroundMask, QueryTriggerInteraction.Ignore).Any(c => c != cc && !c.transform.IsChildOf(transform)))
            {
                SidHUD.I?.Toast("A little more space in front is needed to sit here.", SidUI.Sea, 3); return false;
            }
            if (IsSeated) Stand();
            click?.Stop();
            if (!groundSeatPoint)
            {
                groundSeatPoint = new GameObject("Player ground seat").transform;
                groundSeatPoint.SetParent(transform.parent, false);
            }
            groundSeatPoint.SetPositionAndRotation(floor.point, transform.rotation);
            beforeSeat = transform.position;
            seatFloorY = floor.point.y;
            cc.enabled = false; transform.position = floor.point;
            GroundSitting = true; Target = null; velocity = Vector3.zero; speedNow = 0; vy = 0;
            body.Move(0); body.animator.speed = 1; body.SitAt(groundSeatPoint, 0, true);
            SidHUD.I?.Toast("Take a moment. E, G, Space or move to stand.", SidUI.Sage, 3);
            return true;
        }

        /// <summary>Wave: turn towards the nearest neighbour in view, who turns and waves back.</summary>
        public void WaveHello()
        {
            body?.Do(SidCharacter.Action.Wave);
            Transform best = null; float bd = 10f * 10f; System.Action reply = null;
            var p = transform.position;
            foreach (var n in SidNPC.All)
            {
                if (!n || n.atHome || n.talking) continue;
                float d = (n.transform.position - p).sqrMagnitude;
                if (d < bd) { bd = d; best = n.transform; var nn = n; reply = () => nn.WaveBack(transform); }
            }
            foreach (var w in SidWalker.All)
            {
                if (!w || !w.Visible) continue;
                float d = (w.transform.position - p).sqrMagnitude;
                if (d < bd) { bd = d; best = w.transform; var ww = w; reply = () => ww.WaveBack(transform); }
            }
            if (!best) return;
            faceAt = best.position; faceUntil = Time.time + 0.9f;
            reply?.Invoke();
        }

        static readonly int GroundMask = ~((1 << 2) | (1 << 4) | (1 << 8));
        /// <summary>Height of whatever we would stand on below us (the sea floor counts, the water doesn't).</summary>
        float FloorBelow()
        {
            if (Physics.Raycast(transform.position + Vector3.up * 1.0f, Vector3.down, out var hit, 80f, GroundMask, QueryTriggerInteraction.Ignore)) return hit.point.y;
            return -999f;
        }

        // ------------------------------------------------------------ bumped by a friend's car (online)
        float knockedUntil, knockUp, knockLeft, knockSpeed; Vector3 knockDir; bool knockDown;
        /// <summary>A friend's car just bumped or shoved us: no controls until we're back on our feet.</summary>
        public bool Knocked => Time.time < knockedUntil;
        /// <summary>Lying on the ground after a bump (everyone else's copy of us shows it too).</summary>
        public bool Tumbling => knockDown;

        /// <summary>A friend's car ran into us (the host passed it on: SidNetPlayer.KnockedRpc).  A proper bump is the
        /// townsfolk's cartoon tumble (SidKnock): a hop back along <paramref name="push"/>, a moment on the ground, then
        /// up again.  A car creeping into us only shoves us along.  The move is an ordinary step, so walls, cars and
        /// other players still stop it and the host checks it like any other.</summary>
        public void Knock(Vector3 push, bool tumble)
        {
            if (InVehicle || RidingIn || Swimming || IsSeated || InInterior || knockDown || !cc.enabled) return;
            push.y = 0; if (push.sqrMagnitude < .01f) push = -transform.forward;
            knockDir = push.normalized;
            EndHandshake(); click?.Stop();
            body?.CancelAction();
            if (!tumble) { knockLeft = Mathf.Max(knockLeft, .55f); knockSpeed = 2.6f; knockedUntil = Mathf.Max(knockedUntil, Time.time + .3f); return; }
            knockLeft = 2.4f; knockSpeed = 5.7f; knockUp = Time.time + 2.42f; knockedUntil = Time.time + 3.12f; knockDown = true;
            transform.rotation = Quaternion.LookRotation(-knockDir);       // facing the car, so we fall backwards
            vy = 3.4f; airborne = true; lastGrounded = -1; standingBoat = null;
            body?.Down(true);
            SidAudio.Play("whee", 0.6f, true);
            SidHUD.I?.Bark(transform, "Oof!", 2f);
        }
        void StopKnock() { if (knockDown) body?.Down(false); knockDown = false; knockedUntil = knockLeft = 0; }

        void SetSwimming(bool on)
        {
            Swimming = on;
            if (on) standingBoat = null;
            body?.Swim(on);
            if (on) { vy = 0; airborne = false; body?.SetGrounded(true); strokeDist = 0; SidAudio.SwimEnter(); }
            else { shore?.Cancel(); SidAudio.SwimStop(); }       // out of the water: no stroke rings on, no route is left over
        }

        void RememberBoatSupport()
        {
            standingBoat = !Swimming && !InInterior && !airborne && vy <= 0 ? Navigation.BoatBelow(transform.position) : null;
            if (standingBoat) boatFeet = standingBoat.transform.InverseTransformPoint(transform.position);
        }

        void CarryByBoat()
        {
            if (!standingBoat) return;
            if (Swimming || InInterior || airborne) { standingBoat = null; return; }
            var destination = standingBoat.transform.TransformPoint(boatFeet);
            var area = SidWorld.I?.NavigationArea;
            if (area != null && !area.Contains(destination, SidPlayerNavigation.ClearanceRadius + .5f))
            { if (IsSeated) Stand(true); standingBoat = null; return; }
            var delta = destination - transform.position;
            if (IsSeated)
            {
                transform.position = destination;
                if (groundSeatPoint) groundSeatPoint.position += delta;
                beforeSeat += delta; seatFloorY += delta.y;
            }
            else if (cc.enabled) standingBoat.Carry(cc, delta);
        }

        internal bool WaterAccessible(Vector3 at, float sea) => SidWorld.I?.NavigationArea != null
            && SidWorld.I.NavigationArea.Contains(at, SidPlayerNavigation.ClearanceRadius + .5f)
            && SidWorld.I.NavigationArea.WaterAt(at) && !Navigation.DryLandAbove(at, sea);

        void RecoverOutdoors()
        {
            float sea = SidWorld.I ? SidWorld.I.seaY : -1.7f;
            if (Swimming && hasWater && WaterAccessible(safeWater, sea) && Navigation.Clear(safeWater))
            { Navigation.Place(safeWater); vy = speedNow = 0; return; }
            SetSwimming(false); hasWater = false;
            if (hasDry && Navigation.Floor(safeDry, safeDry.y, out var dry))
            { Navigation.Place(dry); vy = speedNow = 0; airborne = false; SidCamera.I?.Snap(); }
            else SidGame.I?.ResetToHome();
        }

        /// <summary>Gentle breaststroke: float at the surface with a little bob, camera-relative steering,
        /// and climb out wherever a ledge (sea wall, pier, slipway) is within reach.</summary>
        internal void Swim(Vector3 wish, bool run, bool climbPressed, float sea, float dt, Vector3? climbAt = null)
        {
            if (!ResolveBoatOverlap(sea)) { RecoverOutdoors(); return; }
            float target = wish.magnitude * (run ? 2.9f : 1.9f);
            speedNow = Mathf.MoveTowards(speedNow, target, 3.5f * dt);
            if (wish.sqrMagnitude > 0.001f)
                transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(wish.normalized, Vector3.up), turnSpeed * 0.5f * dt);
            float floatY = sea - SwimDepth + Mathf.Sin(Time.time * 2.1f) * 0.05f;
            float up = Mathf.Clamp((floatY - transform.position.y) * 3.5f, -4f, 3f);
            // Swimming cannot step up ramps or automatically walk onto a beach.
            cc.stepOffset = 0;
            var before = transform.position;
            var delta = wish.sqrMagnitude > .001f ? wish.normalized * speedNow * dt : Vector3.zero;
            // Small substeps prevent a slow frame from skipping a narrow strip of land.
            int steps = Mathf.Max(1, Mathf.CeilToInt(delta.magnitude / .15f));
            delta /= steps;
            for (int i = 0; i < steps; i++)
            {
                var at = transform.position;
                if (WaterAccessible(at + delta, sea)) Navigation.MoveBody(delta);
                else
                {
                    var x = new Vector3(delta.x, 0, 0); var z = new Vector3(0, 0, delta.z);
                    if (WaterAccessible(at + x, sea)) Navigation.MoveBody(x);
                    if (WaterAccessible(transform.position + z, sea)) Navigation.MoveBody(z);
                }
            }
            Navigation.MoveBody(Vector3.up * up * dt);
            // Let a falling swimmer settle down from the entry height, while rejecting
            // collision responses that lift a floating capsule up a beach without Space.
            if (!WaterAccessible(transform.position, sea) || transform.position.y > Mathf.Max(sea + .05f, before.y)) Navigation.Place(before);
            safeWater = transform.position; hasWater = true;
            body?.Move(speedNow);
            if (body && body.animator) body.animator.speed = 1;
            strokeDist += speedNow * dt;
            // a stroke's sound each stroke's length of water (one at a time: SidAudio.SwimStroke), none while floating still
            if (strokeDist > 1.6f && speedNow > 0.4f && SidAudio.SwimStroke()) strokeDist = 0;
            Target = null;
            if (climbPressed)
            {
                // ahead of us, or ("Go to Shore") onto the very place its search found, wherever the swell has turned us
                var to = climbAt.HasValue ? Vector3.ProjectOnPlane(climbAt.Value - transform.position, Vector3.up) : Vector3.zero;
                if (to.sqrMagnitude > 0.01f) TryClimbOut(sea, to.normalized, Mathf.Min(to.magnitude, 1.6f));
                else TryClimbOut(sea, transform.forward);
            }
        }

        bool ResolveBoatOverlap(float sea)
        {
            var at = transform.position;
            var boat = Navigation.OverlappingBoat(at, 0);
            if (!boat) return true;
            // Moving mesh contact can choose an upward recovery onto a deck. A
            // swimmer instead needs the nearest clear water beside the real hull.
            var outward = Vector3.ProjectOnPlane(at - boat.transform.position, Vector3.up).normalized;
            if (outward.sqrMagnitude < .01f) outward = -transform.forward;
            for (int ring = 1; ring <= 40; ring++)
                for (int sample = 0; sample < 16; sample++)
                {
                    var direction = Quaternion.AngleAxis(sample * 22.5f, Vector3.up) * outward;
                    var candidate = at + direction * (ring * .05f);
                    if (!WaterAccessible(candidate, sea) || !Navigation.Clear(candidate)) continue;
                    Navigation.Place(candidate); return true;
                }
            return false;
        }

        /// <summary>A swimmer at <paramref name="from"/> can climb out towards <paramref name="dir"/>: a level place just
        /// above the water within reach, inside the town, with room to stand and a way on, and no tall wall between.
        /// <paramref name="feet"/> is where they would stand.  ("Go to Shore" asks this of the shore it finds; climbing
        /// out asks it of where you are.)  <paramref name="exact"/>: a distance to try before the usual three.</summary>
        internal bool ClimbSpot(Vector3 from, Vector3 dir, float sea, out Vector3 feet, float exact = 0)
        {
            feet = from;
            for (int k = exact > 0 ? -1 : 0; k < 3; k++)
            {
                float reach = k < 0 ? exact : 0.6f + 0.4f * k;
                var probe = from + dir * reach;
                if (!Physics.Raycast(new Vector3(probe.x, sea + 2.8f, probe.z), Vector3.down, out var hit, 4f, GroundMask, QueryTriggerInteraction.Ignore)) continue;
                if (hit.point.y < sea + .03f || hit.point.y > sea + 2.6f || hit.normal.y < 0.85f) continue;
                feet = hit.point + Vector3.up * .025f;
                if (SidWorld.I?.NavigationArea == null || !SidWorld.I.NavigationArea.Contains(feet, SidPlayerNavigation.ClearanceRadius + .5f)
                    || !Navigation.Floor(feet, feet.y, out feet) || !Navigation.CanLeave(feet)) continue;
                // A ledge is reachable over a low seawall, but never through a tall wall.
                float climbY = Mathf.Max(from.y + 2.7f, feet.y + .2f);
                var above = new Vector3(feet.x, climbY, feet.z);
                if (Physics.Linecast(new Vector3(from.x, climbY, from.z), above, GroundMask, QueryTriggerInteraction.Ignore)
                    || Physics.Linecast(above, feet + Vector3.up * .2f, GroundMask, QueryTriggerInteraction.Ignore)) continue;
                return true;
            }
            return false;
        }

        void TryClimbOut(float sea, Vector3 towards, float exact = 0)
        {
            if (!ClimbSpot(transform.position, towards, sea, out var feet, exact)) return;
            Navigation.Place(feet);
            safeDry = feet; hasDry = true; hasWater = false;
            SetSwimming(false); speedNow = 0; vy = 0;
            RememberBoatSupport();
            body?.Jump(); SidAudio.Play("hop", 0.45f, true);
            if (SidCamera.I) SidCamera.I.Snap();
        }

        SidInteractable FindTarget()
        {
            SidInteractable best = null; float bestScore = 1e9f;
            var p = transform.position;
            foreach (var it in SidInteractable.All)
            {
                if (!it || !it.isActiveAndEnabled || it.occupied || !it.Available) continue;
                var d = it.transform.position - p; d.y *= 0.5f;
                float dist = d.magnitude;
                if (dist > it.radius) continue;
                if (SidRoomView.Hidden(it.transform.position)) continue;     // in another room of a house shown room by room
                float facing = Vector3.Dot(transform.forward, new Vector3(d.x, 0, d.z).normalized);
                if (dist > 0.8f && facing < -0.2f) continue;
                float score = dist - facing * 0.6f;
                if (score < bestScore) { bestScore = score; best = it; }
            }
            return best;
        }

        void Footstep()
        {
            string surf = "step_stone";
            if (Physics.Raycast(transform.position + Vector3.up * 0.3f, Vector3.down, out var hit, 1f))
            {
                var r = hit.collider.GetComponent<Renderer>();
                string n = hit.collider.name;
                string m = r && r.sharedMaterial ? r.sharedMaterial.name : "";
                if (Indoors || n.Contains("Home") || m.Contains("Wood") || m.Contains("Floor")) surf = "step_wood";
                else if (m.Contains("Grass") || m.Contains("Terrain") || n == "Lawn") surf = "step_grass";
                else if (m.Contains("Sand") || m.Contains("Gravel")) surf = "step_sand";
                else if (hit.collider is MeshCollider mc && mc.sharedMesh && SurfaceAt(mc, hit) is string sub) surf = sub;
            }
            if (transform.position.x > 8 && Mathf.Abs(transform.position.z) < 12) surf = "step_wood";   // the wharf
            SidAudio.Step(surf, speedNow > 3.6f ? 0.14f : 0.095f);
        }

        static Texture2D groundMap;
        /// <summary>The town ground is one big mesh: read the painted town map under our feet instead.</summary>
        static string SurfaceAt(MeshCollider mc, RaycastHit hit)
        {
            if (!groundMap) groundMap = Resources.Load<Texture2D>("sidney_map");
            if (!groundMap || !groundMap.isReadable) return null;
            var p = hit.point;
            float u = (p.x + 420f) / 640f, v = (p.z + 300f) / 560f;
            if (u < 0 || u > 1 || v < 0 || v > 1) return "step_grass";
            var c = groundMap.GetPixelBilinear(u, v);
            if (c.g > c.r + 0.04f && c.g > c.b + 0.06f) return "step_grass";
            if (c.r > 0.7f && c.g > 0.62f && c.b < c.g - 0.08f) return "step_sand";
            return "step_stone";
        }

        /// <summary>Automated tour hook: jump as if Space were pressed.</summary>
        public void TestJump() { vy = JumpSpeed; airborne = true; lastGrounded = -1; body?.Jump(); }

        public void SitOn(SidInteractable seat)
        {
            if (!seat || !seat.seat) return;
            if (IsSeated) Stand();
            click?.Stop();
            beforeSeat = transform.position;
            // Seat points are authored on the floor, not on the cushion. The approach
            // may have been on a furniture edge, so never reuse its height for standing.
            seatFloorY = SidHomes.Current?.frame.position.y ?? seat.seat.position.y;
            SeatedOn = seat; seat.occupied = true;
            cc.enabled = false;
            transform.position = seat.seat.position - seat.seat.forward * 0.05f;
            transform.rotation = Quaternion.LookRotation(Vector3.ProjectOnPlane(seat.seat.forward, Vector3.up), Vector3.up);
            if (body && body.animator) body.animator.speed = 1;
            velocity = Vector3.zero; speedNow = 0; vy = 0; airborne = false;
            body?.Move(0);
            if (body) body.SitAt(seat.seat, seat.seatTop);
        }
        public void Stand(bool relocating = false)
        {
            if (!IsSeated) return;
            Vector3 standAt = beforeSeat;
            if (!relocating)
            {
                Physics.SyncTransforms();
                // Return to the floor we approached from, not a fixed offset inside the
                // coffee table. Search locally if furniture has moved while we were seated.
                if (!Navigation.Floor(beforeSeat, seatFloorY, out standAt) || !Navigation.CanLeave(standAt))
                {
                    var owner = SeatedOn ? SeatedOn.GetComponentInParent<SidFurniture>() : null;
                    var origin = SeatedOn && SeatedOn.seat ? SeatedOn.seat.position : transform.position;
                    // Never keep someone in the seat: indoors the motor frees a crowded spot itself.
                    if (!Navigation.FindStanding(beforeSeat, seatFloorY, origin, owner ? owner.transform : null, out standAt))
                        standAt = beforeSeat;
                }
            }
            body?.Sit(false);
            body?.Eat(false);
            if (SeatedOn)
            {
                var s = SeatedOn; SeatedOn = null; s.occupied = false;
            }
            GroundSitting = false; velocity = Vector3.zero; speedNow = 0; vy = 0; airborne = false; lastGrounded = -1;
            transform.position = standAt;
            Navigation.Reset();
            cc.enabled = true;
        }

        void OnDestroy() { if (groundSeatPoint) Destroy(groundSeatPoint.gameObject); if (I == this) I = null; }
    }
}
