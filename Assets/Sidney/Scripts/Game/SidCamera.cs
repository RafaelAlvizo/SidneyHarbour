using System.Collections.Generic;
using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>Orbit camera: mouse look, wheel zoom, shoulder offset, collision, a two-shot
    /// framing for conversations, a dollhouse cut-away inside the cottage (roof and the walls
    /// between camera and player are hidden) and scripted shots for menus / cutscenes.
    /// In point and click play (SidPov) the same orbit is the Follow view: it looks down on you from above, meets you
    /// from the front when you come out of a door, keeps its heading as you walk and looks over or round whatever
    /// would hide you — roofs, porches and tree crowns included, which have no colliders (SidCameraSight).  Nothing in
    /// the town is hidden or faded for it (ClickView below).  The other camera view, Town Overview, flies the camera
    /// itself (SidTownOverview, CamMode.Overview) and hands it back here (HandBack).</summary>
    public class SidCamera : MonoBehaviour
    {
        public static SidCamera I;
        public Transform target;
        public float yaw, pitch = 12, distance = 4.2f;
        float curDist = 4.2f; Vector3 pivot; bool snapped;
        public enum CamMode { Follow, Dialogue, Cutaway, Shot, Decorate, Photo, Overview }
        public CamMode mode = CamMode.Follow;
        public Transform talkPartner;
        Vector3 shotPos, shotLook; float shotFov = 50;
        public Camera cam;
        readonly List<Renderer> hidden = new List<Renderer>();
        float cutawayBlend;
        int dialogueSide;
        // first person: C toggles, or zoom all the way in with the wheel (zoom back out to leave)
        public bool firstPerson;
        // (point and click play looks down from above: SidPov; first person belongs to the classic controls)
        public bool FirstPersonActive => firstPerson && !SidPov.Click && mode == CamMode.Follow && target && SidPlayer.I && (target == SidPlayer.I.transform || SidVehicle.Inside);
        Vector3 eyeSmooth; SidCharacter fpBody; float defaultNear = -1;
        readonly Dictionary<Renderer, UnityEngine.Rendering.ShadowCastingMode> bodyShadows = new Dictionary<Renderer, UnityEngine.Rendering.ShadowCastingMode>();

        public void SetFirstPerson(bool on)
        {
            if (SidPov.Click) return;
            if (firstPerson == on) return;
            firstPerson = on;
            SidSave.Settings.firstPerson = on;
            if (on) pitch = Mathf.Clamp(pitch, -10, 20);
            else distance = Mathf.Max(distance, 3.2f);
            snapped = false;
            SidHUD.I?.Toast(on ? "First-person view  ·  C or scroll out for third person" : "Third-person view", SidUI.Sea, 2);
        }

        /// <summary>Our own body stays hidden in first person (only its shadow shows).</summary>
        void HideBody(SidCharacter b)
        {
            if (fpBody == b) return;
            foreach (var pair in bodyShadows) if (pair.Key) pair.Key.shadowCastingMode = pair.Value;
            bodyShadows.Clear();
            fpBody = b;
            if (fpBody) foreach (var r in fpBody.GetComponentsInChildren<Renderer>(true))
            {
                bodyShadows[r] = r.shadowCastingMode;
                r.shadowCastingMode = r.shadowCastingMode == UnityEngine.Rendering.ShadowCastingMode.Off
                    ? UnityEngine.Rendering.ShadowCastingMode.Off : UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly;
            }
        }

        // ---------------------------------------------------------------- first-person eye height
        // The bodies are chibi: a 1.3-1.55 m figure whose head is about 40% of its height.  The Head bone sits at the
        // base of that big skull (about 60% of the height), so an eye placed on the bone looked out from the chin, about
        // 0.9 m up.  The eye now stands where a person of the body's height sees from; the head bone only adds a damped
        // share of its swing around its standing height (the walk / run bob, emotes).  Seated, the eye settles to a fixed
        // share of the standing eye: a chibi's legs are shorter than a bench is high, so its head barely drops (or even
        // rises) when it sits, and the seat fitting moves the hips after the animator.
        /// <summary>Standing eye height as a share of the body's standing height (a person's eyes are at about 93%).</summary>
        public const float EyeShare = 0.93f;
        /// <summary>Seated eye height as a share of the standing eye: on a chair or bench, and on the ground.</summary>
        public const float SeatShare = 0.8f, GroundShare = 0.72f;
        /// <summary>Share of the head's walk / run bob the eye keeps on its feet.</summary>
        const float BobShare = 0.5f;
        SidCharacter eyeBody; float eyeStand = 1.32f, headRest = -1, seatK;

        /// <summary>Standing eye height above the feet for a worn body: from its measured standing height (the wardrobe
        /// catalog, idle pose), or Alex's when the body is unknown.</summary>
        public static float StandingEye(SidCharacter b)
        {
            var e = b ? SidCharacterCatalog.Find(b.castId) : null;
            float height = e != null && e.height > 0.8f ? e.height : 1.42f;
            return Mathf.Clamp(height * EyeShare, 1.1f, 1.55f);
        }

        internal Vector3 EyePosition()
        {
            var car = SidVehicle.Inside;
            if (car) return car.Eye(SidVehicle.Driving ? 0 : car.RideSeat);     // the driver's (or our passenger) seat
            var pl = SidPlayer.I; var b = pl.body; var root = pl.transform.position;
            var flat = Quaternion.Euler(0, yaw, 0) * Vector3.forward;
            var head = b && b.animator && b.animator.isHuman ? b.animator.GetBoneTransform(HumanBodyBones.Head) : null;
            bool seated = pl.IsSeated;
            if (b != eyeBody) { eyeBody = b; eyeStand = StandingEye(b); headRest = -1; }
            seatK = snapped ? Mathf.MoveTowards(seatK, seated ? 1 : 0, Time.deltaTime * 2.5f) : seated ? 1 : 0;
            float seatEye = eyeStand * (pl.GroundSitting ? GroundShare : SeatShare);
            if (!head) return root + Vector3.up * Mathf.Lerp(eyeStand, seatEye, seatK) + flat * 0.14f;
            // swimming the body lies forward in the water: look out from just above the face (SidCamera keeps it over the waves)
            if (pl.Swimming) return head.position + Vector3.up * 0.25f + flat * 0.14f;
            // where the head bone rests while standing: learnt on the feet and averaged over the gait
            float headY = head.position.y - root.y;
            if (headRest < 0) headRest = headY;
            else if (!seated && !pl.Airborne) headRest = Mathf.Lerp(headRest, headY, 1 - Mathf.Exp(-Time.deltaTime / 1.2f));
            // Reduce motion: no head bob from the walk cycle
            float bob = SidSave.Settings.reduceMotion || seated ? 0 : (headY - headRest) * BobShare;
            float y = Mathf.Lerp(eyeStand + bob, seatEye, seatK);
            return new Vector3(head.position.x, root.y + y, head.position.z) + flat * 0.14f;
        }

        // camera spot for the conversation shot: back toward the player and out to one side
        Vector3 Cam2Shot(Vector3 toP, int sideSign)
        {
            var side = Vector3.Cross(Vector3.up, toP) * sideSign;
            return talkPartner.position + Vector3.up * 1.7f - toP * 2.5f + side * 2.0f;      // wide enough to clear a big chibi head and hat
        }

        // free distance from the partner's face toward a camera spot (the two talkers don't count)
        float Clear(Vector3 face, Vector3 spot)
        {
            var d = spot - face; float clear = d.magnitude;
            foreach (var h in Physics.SphereCastAll(face, 0.2f, d.normalized, d.magnitude, ~(1 << 4) & ~(1 << 2), QueryTriggerInteraction.Ignore))
                if (!h.transform.IsChildOf(target) && !h.transform.IsChildOf(talkPartner)) clear = Mathf.Min(clear, h.distance - 0.1f);
            return clear;
        }

        void Awake()
        {
            I = this; cam = GetComponent<Camera>();
            // The scene's 6 cm near plane loses depth precision across the 600 m town view.
            defaultNear = Mathf.Max(0.15f, cam.nearClipPlane);
            cam.nearClipPlane = defaultNear;
            if (!GetComponent<SidFoliageFade>()) gameObject.AddComponent<SidFoliageFade>();
        }

        void OnDisable() { HideBody(null); SidDecorCutaway.Restore(); }

        // out of a door, the view stands in front of you: straight ahead first, then a little to either side
        static readonly float[] FrontOffsets = { 0, 30, -30, 60, -60, 90, -90, 135, -135 };

        /// <summary>You have just come out of a building onto the street, facing <paramref name="facing"/>.  The view
        /// meets you from the street side — you seen from the front, the door you came out of behind you — instead of
        /// following you out from behind, where the building itself stands.  Straight in front is tried first, then
        /// further round to either side, until a heading sees you clearly (SidCameraSight knows roofs and crowns).</summary>
        internal void FrameStreetExit(SidPlayer player, float facing)
        {
            target = player.transform;
            mode = CamMode.Follow;
            cutawayBlend = garageBlend = liftNow = turnLeft = 0;
            overheadCast = true; autoTurning = false; leadNow = Vector3.zero; wasHome = false;
            pitch = SidPov.Follow.pitch;
            distance = SidPov.Follow.distance;
            sightOn = SidPov.Click && SidCameraSight.Enabled;
            pivotUp = 1.4f;
            if (sightOn)
            {
                SidCameraSight.Tick();
                float bestCost = float.MaxValue, bestLift = 0;
                yaw = facing + 180;
                for (int i = 0; i < FrontOffsets.Length; i++)
                {
                    float candidate = facing + 180 + FrontOffsets[i];
                    float lift = Lift(candidate, pitch, distance, 74, 14, Vector3.zero);
                    // (a heading further round has to be a good deal clearer to be worth leaving the front for)
                    bool trunk = TrunkAt(candidate, pitch + lift, distance);
                    float cost = Mathf.Abs(FrontOffsets[i]) + Mathf.Abs(lift) * 2.5f + (viewClear ? 0 : 400) + (trunk ? 70 : 0);
                    if (cost < bestCost) { bestCost = cost; bestLift = lift; yaw = candidate; }
                    if (viewClear && !trunk && Mathf.Abs(lift) < 0.5f) break;
                }
                liftNow = bestLift; pitch += bestLift;
            }
            else
            {
                var pivot = target.position + Vector3.up * 1.4f;
                float best = -1;
                for (int i = 0; i < 8; i++)
                {
                    float candidate = facing + (i % 2 == 1 ? 1 : -1) * ((i + 1) / 2) * 45;
                    var offset = Quaternion.Euler(pitch, candidate, 0) * Vector3.back;
                    float room = NearestHit(pivot, .32f, offset, distance, SidTraffic.WorldMask, out float hit) ? hit : distance;
                    if (room > best) { best = room; yaw = candidate; }
                    if (room >= distance) break;
                }
            }
            turnedAt = Time.time;
            Snap();
        }

        /// <summary>Getting into a car in point and click play: the view glides over from you to the car and comes round
        /// behind it, rather than cutting there.  False when the caller should place the camera itself (classic play).</summary>
        internal bool Board(Transform car)
        {
            if (!SidPov.Click || !SidCameraSight.Enabled || mode != CamMode.Follow || !snapped) return false;
            target = car; trailFrom = car.position; leadNow = Vector3.zero; autoTurning = false; turnLeft = 0;
            switchedAt = Time.time;
            turnedAt = Time.time - 1.2f;            // (it starts coming round behind the car in a moment)
            return true;
        }

        /// <summary>Getting out again: the view glides back to you from where it was, at the heading it had.</summary>
        internal bool Alight(Transform walker)
        {
            if (!SidPov.Click || !SidCameraSight.Enabled || mode != CamMode.Follow || !snapped) return false;
            target = walker; trailFrom = walker.position; leadNow = Vector3.zero; autoTurning = false; turnLeft = 0;
            switchedAt = Time.time;
            turnedAt = Time.time;
            return true;
        }

        SidDriveCinema cinema;
        internal static bool CinematicActive => I && I.cinema && I.cinema.enabled;
        public void ToggleCinematic()
        {
            if (cinema && cinema.enabled) { StopCinematic(); return; }
            if (!SidCarCall.DrivingRoute(SidVehicle.Driving)) return;
            if (!cinema) cinema = gameObject.AddComponent<SidDriveCinema>();
            cinema.enabled = true;
            cinema.Begin(cam, SidVehicle.Driving);
        }

        internal void StopCinematic()
        {
            if (!cinema || !cinema.enabled) return;
            cinema.enabled = false;
            Snap();
        }

        /// <summary>Places seen from a camera of their own that the player cannot turn, zoom or move (Morning Tide Coffee
        /// House: SidCoffeeShopView; Saanich Motors: SidSaanichMotorsView).  Each is asked every frame the Follow or
        /// conversation camera would run and returns true once it has placed the camera itself (the player is in that
        /// place).  Every other place keeps the orbit.</summary>
        public static readonly List<System.Func<SidCamera, bool>> FixedViews = new List<System.Func<SidCamera, bool>>();
        bool PlacedByFixedView()
        {
            for (int i = 0; i < FixedViews.Count; i++) if (FixedViews[i](this)) return true;
            return false;
        }

        public void Snap() { snapped = false; }
        /// <summary>The tutorial: the view straight behind the player at this heading, as a teleport to the street leaves
        /// it, and any turn the camera had begun by itself called off (stepping out of a home it comes round to meet
        /// you, which from the doorstep puts it over the porch, looking straight down).</summary>
        internal void StandBehind(float heading, float atPitch = 14)
        {
            yaw = heading; pitch = atPitch; turnLeft = 0; autoTurning = false; wasHome = false; liftNow = 0; snapped = false;
        }
        public void Shot(Vector3 pos, Vector3 look, float fov = 50) { mode = CamMode.Shot; shotPos = pos; shotLook = look; shotFov = fov; }

        void LateUpdate()
        {
            if (!cam) cam = GetComponent<Camera>();
            var game = SidGame.I;
            var st = SidSave.Settings;
            bool look = game && (game.Mode == SidGame.GameMode.Play || game.Mode == SidGame.GameMode.Decorate) && Cursor.lockState == CursorLockMode.Locked;
            bool click = SidPov.Click;
            Shader.SetGlobalVector(PovFocusId, Vector4.zero);     // (set again below while the overhead view follows you on foot)
            if (!click || mode != CamMode.Follow) { dragTurn = overheadCast = FollowingWalk = false; liftNow = 0; }
            if (click && game && game.Started) SidCameraSight.Tick();
            if (cinema && cinema.enabled)
            {
                if (mode == CamMode.Follow && game && game.Mode == SidGame.GameMode.Play && SidCarCall.DrivingRoute(SidVehicle.Driving))
                {
                    if (Input.GetKeyDown(KeyCode.C) && !SidSlideTour.Locked) { SidTownOverview.Enter(); return; }
                    HideBody(null); ApplyCutaway(false); cinema.Frame(); return;
                }
                StopCinematic();
            }
            // a location with a fixed view (SidLocationView, the Harbor Arcade first): the whole room from in front and
            // above, its front wall and ceiling taken away.  It can't be turned, zoomed or moved, so no mouse look, wheel,
            // Q / R or C here; on the way out the orbit starts afresh where the door leaves you.
            if (SidLocationView.Drive(this))
            {
                HideBody(null); ApplyCutaway(SidLocationView.Active.home != null);
                dragTurn = false; turnLeft = 0; liftNow = 0; cutawayBlend = 0; garageBlend = 0; snapped = false;
                return;
            }
            if (mode == CamMode.Decorate) { Decorate(); return; }
            if (mode == CamMode.Photo)
            {
                // photo mode (SidPhotoMode) flies the camera; the orbit (yaw, pitch, zoom, first person) waits untouched
                HideBody(null);         // photos show the player, even straight out of first person
                SidPhotoMode.Drive(this);
                ApplyCutaway(SidPlayer.I && SidPlayer.I.Indoors);     // in a cut-away home the walls toward the camera stay open
                return;
            }
            if (mode == CamMode.Overview)
            {
                // Town Overview (SidTownOverview) flies the camera high over the town; the character stands still below
                HideBody(null);
                cam.nearClipPlane = defaultNear > 0 ? defaultNear : cam.nearClipPlane;
                SidTownOverview.Drive(this);
                ApplyCutaway(false);
                return;
            }
            if (mode == CamMode.Shot)
            {
                HideBody(null);         // a scripted shot always shows the player, even straight out of first person
                ApplyCutaway(false);
                transform.position = Vector3.Lerp(transform.position, shotPos, 1 - Mathf.Exp(-2.5f * Time.unscaledDeltaTime));
                var q = Quaternion.LookRotation(shotLook - transform.position);
                transform.rotation = Quaternion.Slerp(transform.rotation, q, 1 - Mathf.Exp(-3f * Time.unscaledDeltaTime));
                cam.fieldOfView = Mathf.Lerp(cam.fieldOfView, shotFov, Time.unscaledDeltaTime * 2);
                return;
            }
            if (!target) return;
            // a place with a view of its own that nobody can move (FixedViews): it places the camera, and the orbit
            // waits untouched (no turning, no zoom, no first person), so leaving finds it as it was
            if ((mode == CamMode.Follow || mode == CamMode.Dialogue) && FixedViews.Count > 0 && PlacedByFixedView())
            {
                HideBody(null);
                if (defaultNear > 0) cam.nearClipPlane = defaultNear;
                dragTurn = false; turnLeft = 0; liftNow = 0; dialogueSide = 0; cutawayBlend = 0;
                snapped = false;        // (the orbit starts afresh behind the player when the place lets go)
                ApplyCutaway(false);
                return;
            }
            bool inside =SidPlayer.I && SidPlayer.I.Indoors && mode != CamMode.Dialogue;
            // out in the town the view is judged by what is drawn, not only by what has a collider (SidCameraSight)
            sightOn = click && SidCameraSight.Enabled && mode == CamMode.Follow && !inside && !SidHomeGarden.InGarden
                && !(SidPlayer.I && (SidPlayer.I.InInterior || SidPlayer.I.Aboard));
            pivotUp = sightOn && SidVehicle.Inside ? 1.9f : 1.4f;
            if (look && !SidSlideTour.Locked)
            {
                float sens = 2.2f * st.mouse;
                yaw += Input.GetAxis("Mouse X") * sens;
                pitch += Input.GetAxis("Mouse Y") * sens * (st.invertY ? 1 : -1);
                float wheel = Input.GetAxis("Mouse ScrollWheel");
                float minD = SidVehicle.Inside ? 5f : 1.6f;
                if (firstPerson) { if (wheel < -0.01f) SetFirstPerson(false); }
                else if (wheel > 0.01f && distance <= minD + 0.01f && mode == CamMode.Follow) SetFirstPerson(true);
                else distance = Mathf.Clamp(distance - wheel * 6f, minD, SidVehicle.Inside ? 12f : 9f);
            }
            if (click) { if (mode == CamMode.Follow) ClickView(game, inside); }
            else if (game && game.Mode == SidGame.GameMode.Play && !SidSlideTour.Locked && Input.GetKeyDown(KeyCode.C)) SetFirstPerson(!firstPerson);
            if (defaultNear < 0) defaultNear = cam.nearClipPlane;
            if (FirstPersonActive)
            {
                pitch = Mathf.Clamp(pitch, -80, 80);
                HideBody(SidPlayer.I.body);
                var eye = EyePosition();
                eyeSmooth = snapped ? Vector3.Lerp(eyeSmooth, eye, 1 - Mathf.Exp(-25 * Time.deltaTime)) : eye;
                if (SidPlayer.I.Swimming && SidWorld.I) eyeSmooth.y = Mathf.Max(eyeSmooth.y, SidWorld.I.seaY + 0.3f);
                transform.position = eyeSmooth;
                transform.rotation = Quaternion.Euler(pitch, yaw, 0);
                cam.nearClipPlane = 0.1f;       // the eye never comes closer to a wall than the body radius
                cam.fieldOfView = Mathf.Lerp(cam.fieldOfView, FirstPersonFov, Time.deltaTime * 4);
                snapped = true; cutawayBlend = 0;
                ApplyCutaway(false);
                return;
            }
            // pulled in right behind the head (a wall at the player's back): hide the body like first person does
            // (not while looking into your garage from its door: the camera stands well away from you then)
            bool closeBehind = curDist < 0.6f && garageBlend < 0.5f;
            HideBody(closeBehind && mode == CamMode.Follow && !SidVehicle.Inside && SidPlayer.I ? SidPlayer.I.body : null);
            cam.nearClipPlane = closeBehind ? 0.1f : defaultNear;
            // (point and click keeps its compass direction unless asked: a q typed into the chat must not turn the town)
            bool turnKeys = !SidSlideTour.Locked;          // (the tutorial's slides hold the view still)
            if (turnKeys && Input.GetKey(KeyCode.Q) && (!click || (game && game.Mode == SidGame.GameMode.Play))) yaw -= 90 * Time.deltaTime;
            if (turnKeys && Input.GetKey(KeyCode.R) && game && game.Mode == SidGame.GameMode.Play) yaw += 90 * Time.deltaTime;
            cutawayBlend = Mathf.MoveTowards(cutawayBlend, inside ? 1 : 0, Time.deltaTime * 2.5f);
            float minP = Mathf.Lerp(-30, 35, cutawayBlend), maxP = click ? 82 : Mathf.Lerp(70, 75, cutawayBlend);
            pitch = Mathf.Clamp(pitch, minP, maxP);
            // Update 2.0: rooms behind doors are 3.5 m high; looking steeply down from above the ceiling only shows its top
            if (SidPlayer.I && SidPlayer.I.InInterior && cutawayBlend < 0.5f && !SidHomeGarden.InGarden) pitch = Mathf.Min(pitch, InteriorMaxPitch);
            float dist = Mathf.Lerp(distance, Mathf.Max(distance, 6.5f), cutawayBlend);
            Vector3 targetPivot = target.position + Vector3.up * (SidVehicle.Inside ? 1.9f : Mathf.Lerp(1.4f, 1.0f, cutawayBlend));
            // a house shown room by room (SidRoomView): frame the room you are in so it fills the screen
            if (inside && cutawayBlend > 0.01f && mode == CamMode.Follow)
            {
                var room = SidRoomView.At(target.position);
                if (room && room.Frame(target.position, yaw, pitch, cam.fieldOfView, cam.aspect, out var roomPivot, out var roomDist))
                {
                    dist = Mathf.Lerp(dist, roomDist, cutawayBlend);
                    targetPivot = Vector3.Lerp(targetPivot, roomPivot, cutawayBlend);
                }
            }
            if (mode == CamMode.Dialogue && talkPartner)
            {
                // three-quarter two-shot: camera off to one side of the pair, nearer the player, so the
                // partner's face is centred and seen from the front while the player sits at the frame edge
                var toP = Vector3.ProjectOnPlane(talkPartner.position - target.position, Vector3.up); if (toP.sqrMagnitude < 0.01f) toP = target.forward; toP.Normalize();
                var face = talkPartner.position + Vector3.up * 1.15f;
                if (dialogueSide == 0) dialogueSide = Clear(face, Cam2Shot(toP, 1)) >= Clear(face, Cam2Shot(toP, -1)) ? 1 : -1;
                var want2 = Cam2Shot(toP, dialogueSide);
                var back = want2 - face; float clear = Clear(face, want2);
                var pos = face + back.normalized * Mathf.Max(1.2f, clear);
                var lookAt = talkPartner.position + Vector3.up * 1.0f - toP * 0.35f;
                transform.position = Vector3.Lerp(transform.position, pos, 1 - Mathf.Exp(-4 * Time.deltaTime));
                transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(lookAt - transform.position), 1 - Mathf.Exp(-5 * Time.deltaTime));
                cam.fieldOfView = Mathf.Lerp(cam.fieldOfView, 44, Time.deltaTime * 3);
                ApplyCutaway(false);
                return;
            }
            dialogueSide = 0;
            // in your garage (House 2): seen from its door on the driveway, not from behind you against its back wall.
            // The orbit follows that view, so stepping (or driving) out carries on from it without a jump.
            Vector3 gEye = default, gLook = default;
            bool garage = mode == CamMode.Follow && !inside && SidGarageDoor.Frame(target.position, out gEye, out gLook);
            bool easing = snapped && garageBlend > 0.001f;       // (already looking in: glide with you rather than jump)
            garageBlend = snapped ? Mathf.MoveTowards(garageBlend, garage ? 1 : 0, Time.deltaTime * 1.8f) : garage ? 1 : 0;
            if (garage)
            {
                garageEye = easing ? Vector3.Lerp(garageEye, gEye, 1 - Mathf.Exp(-6 * Time.deltaTime)) : gEye;
                garageLook = easing ? Vector3.Lerp(garageLook, gLook, 1 - Mathf.Exp(-8 * Time.deltaTime)) : gLook;
                var g = Quaternion.LookRotation(garageLook - garageEye).eulerAngles;
                yaw = Mathf.LerpAngle(yaw, g.y, garageBlend); pitch = Mathf.LerpAngle(pitch, g.x, garageBlend);
            }
            // (point and click: a softer follow, and you in the middle of the picture rather than over a shoulder)
            bool onFoot = SidPlayer.I && target == SidPlayer.I.transform && !SidVehicle.Inside;
            // on a click-to-move walk the lens aims a little ahead of the player: more of the way ahead in the picture
            // than of the way behind.  The camera stays where it is (no change of distance); only its aim moves.
            bool leading = click && FollowingWalk && mode == CamMode.Follow && cutawayBlend < 0.5f && SidPlayer.I && !SidPlayer.I.InInterior;
            var aheadWant = leading ? Quaternion.Euler(0, yaw, 0) * Vector3.forward * (WalkLead * Mathf.Clamp01(leadNow.magnitude / 2f)) : Vector3.zero;
            aheadNow = snapped ? Vector3.Lerp(aheadNow, aheadWant, 1 - Mathf.Exp(-2.2f * Time.deltaTime)) : Vector3.zero;
            // (from you to the car and back the view takes its time: an unhurried glide for the first moment, then as ever)
            float follow = Mathf.Lerp(3.5f, click && onFoot ? 7 : 12, SwitchEase);
            pivot = snapped ? Vector3.Lerp(pivot, targetPivot, 1 - Mathf.Exp(-follow * Time.deltaTime)) : targetPivot;
            var rot = Quaternion.Euler(pitch, yaw, 0);
            Vector3 shoulder = rot * new Vector3(click ? 0 : 0.38f * (1 - cutawayBlend), 0, 0);
            int camMask = ~(1 << 4) & ~(1 << 2) & ~(1 << 8);
            // a wall right beside the player: keep the cast origin out of it, or the cast starts inside and misses
            if (shoulder.sqrMagnitude > 0.0001f && NearestHit(pivot, 0.2f, shoulder.normalized, shoulder.magnitude + 0.05f, camMask, out float sh))
                shoulder = shoulder.normalized * Mathf.Max(0, sh - 0.05f);
            Vector3 dir = rot * Vector3.back;
            float want = cutawayBlend < 0.5f ? Collide(pivot + shoulder, dir, dist, camMask) : dist;
            // a roof or a crown on the way out (no collider says so): stop short of it.  A wall brings the camera in at
            // once, or it would show the inside of the wall; these it eases in front of, so the view never jumps.
            float soft = want;
            if (sightOn && cutawayBlend < 0.5f && SidCameraSight.Cast(pivot + shoulder, dir, want, 0.3f, pivot.y + 0.5f, target, out float seen))
                soft = Mathf.Max(MinDist, seen - 0.15f);
            if (!snapped) curDist = soft;
            else
            {
                if (want < curDist) curDist = want;
                curDist = Mathf.Lerp(curDist, soft, 1 - Mathf.Exp(-(soft < curDist ? 9 : 4) * Time.deltaTime));
            }
            transform.position = pivot + shoulder + dir * curDist;
            // swimming: never let the camera dip under the waves
            if (SidPlayer.I && SidPlayer.I.Swimming && SidWorld.I && transform.position.y < SidWorld.I.seaY + 0.35f)
                transform.position = new Vector3(transform.position.x, SidWorld.I.seaY + 0.35f, transform.position.z);
            transform.rotation = rot;
            if (aheadNow.sqrMagnitude > 0.0004f && curDist > 2f) transform.rotation = Quaternion.LookRotation(pivot + aheadNow - transform.position);
            if (garageBlend > 0.001f)
            {
                float k = Mathf.SmoothStep(0, 1, garageBlend);
                transform.position = Vector3.Lerp(transform.position, garageEye, k);
                transform.rotation = Quaternion.Slerp(rot, Quaternion.LookRotation(garageLook - garageEye), k);
            }
            cam.fieldOfView = Mathf.Lerp(cam.fieldOfView, SidVehicle.Inside ? 58 + Mathf.Abs(SidVehicle.Inside.Speed) * 0.5f : click && onFoot ? clickFov : FollowFov, Time.deltaTime * 3);
            snapped = true;
            overheadCast = false;
            // The camera keeps clear of tree crowns by where it stands (SidCameraSight); only the camera of the old
            // judgement still opens the leaves round you (Sidney/Foliage reads this).  Nothing in the town is cut
            // away, faded or hidden for the view any more.
            if (click && onFoot && cutawayBlend < 0.5f && !SidPlayer.I.InInterior && !SidCameraSight.Enabled)
            {
                var focus = target.position + Vector3.up * 0.9f;
                Shader.SetGlobalVector(PovFocusId, new Vector4(focus.x, focus.y, focus.z, 1.5f));
            }
            ApplyCutaway(cutawayBlend > 0.5f);
        }

        /// <summary>Update 2.0: the home's own layout says which renderers are ceiling and walls, so the cottage and
        /// plot houses cut away alike (walls between the camera and what it looks at turn shadow-only).</summary>
        void ApplyCutaway(bool on)
        {
            // HomeHere, not SidHomes.Current: the cottage's doorways lie between its room rectangles, and the roof
            // must not pop back on for the step through one
            var home = !on || SidDecor.Outside ? null : mode == CamMode.Decorate ? decorHome : SidHome.HomeHere();
            var focus = mode == CamMode.Decorate ? decorPivotNow : target ? target.position + Vector3.up : transform.position;
            SidDecorCutaway.Apply(home, transform.position, focus);
        }

        // ---------------------------------------------------------------- decorate (Update 2.0; SidDecor sets the targets)
        public SidHomeContext decorHome;
        public Vector3 decorPivot; public float decorYaw, decorPitch = 50, decorDist = 9;
        /// <summary>Where on screen the pivot sits (-1..1 each way): the middle of the part of the screen the
        /// decorating tray and header leave free, not the middle of the screen (the tray covers its bottom third).</summary>
        public Vector2 decorAnchor;
        Vector3 decorPivotNow; float dYaw, dPitch, dDist; Vector2 dAnchor; bool decorSnapped;
        /// <summary>The decorate camera's lens: a moderate field of view keeps walls upright-looking at the screen
        /// edges (a wide lens looking down splays them) without the telephoto squeeze of a narrow one.</summary>
        public const float DecorFov = 45;
        /// <summary>Resting fields of view of the play camera (third and first person).</summary>
        public const float FollowFov = 52, FirstPersonFov = 70;
        /// <summary>Where the decorate camera is looking right now (after damping).</summary>
        public Vector3 DecorFocus => decorPivotNow;
        /// <summary>Switch to the decorate camera; it glides there from the current view.</summary>
        public void BeginDecorate(SidHomeContext home) { decorHome = home; mode = CamMode.Decorate; decorSnapped = false; }
        /// <summary>To where the decorate camera should be, at once (between the rooms and the street there is nothing to glide past).</summary>
        public void DecorJump() { decorSnapped = true; decorPivotNow = decorPivot; dYaw = decorYaw; dPitch = decorPitch; dDist = decorDist; dAnchor = decorAnchor; }
        /// <summary>Back to the play camera exactly as it was before decorating: the same orbit, the same view (first
        /// or third person) and its resting lens straight away, so leaving never zooms or drifts.</summary>
        public void EndDecorate(float yaw0, float pitch0, float distance0, bool firstPerson0)
        {
            decorHome = null; mode = CamMode.Follow;
            yaw = yaw0; pitch = pitch0; distance = distance0; firstPerson = firstPerson0;
            if (cam) cam.fieldOfView = firstPerson0 ? FirstPersonFov : FollowFov;
            Snap();
        }
        /// <summary>The direction (camera space, unit length) from the eye through a point of the screen (-1..1 each way).</summary>
        public static Vector3 AnchorRay(Vector2 anchor, float vfov, float aspect)
        {
            float tv = Mathf.Tan(vfov * 0.5f * Mathf.Deg2Rad);
            return new Vector3(anchor.x * tv * aspect, anchor.y * tv, 1).normalized;
        }
        void Decorate()
        {
            // ~12/s: responsive, never floaty; a hitch (the frame decorating opens on builds its screen) eases like a
            // 1/20 s frame, so the view never leaps most of the way at once
            float k = 1 - Mathf.Exp(-12f * Mathf.Min(Time.unscaledDeltaTime, 1 / 20f));
            if (!decorSnapped)
            {
                // continue from the current view so entering decorate glides instead of cutting
                var f = transform.forward;
                dPitch = Mathf.Clamp(Mathf.Asin(Mathf.Clamp(-f.y, -1, 1)) * Mathf.Rad2Deg, 5, 85); dYaw = transform.eulerAngles.y;
                dDist = Mathf.Clamp(Vector3.Distance(transform.position, decorPivot), 2, 20); decorPivotNow = transform.position + f * dDist;
                dAnchor = Vector2.zero;
                decorSnapped = true;
            }
            decorPivotNow = Vector3.Lerp(decorPivotNow, decorPivot, k);
            dYaw = Mathf.LerpAngle(dYaw, decorYaw, k); dPitch = Mathf.Lerp(dPitch, decorPitch, k); dDist = Mathf.Lerp(dDist, decorDist, k);
            dAnchor = Vector2.Lerp(dAnchor, decorAnchor, k);
            var rot = Quaternion.Euler(dPitch, dYaw, 0);        // never any roll: the horizon stays level
            transform.SetPositionAndRotation(decorPivotNow - rot * AnchorRay(dAnchor, DecorFov, cam.aspect) * dDist, rot);
            cam.fieldOfView = Mathf.Lerp(cam.fieldOfView, DecorFov, k);
            if (defaultNear > 0) cam.nearClipPlane = defaultNear;
            HideBody(null);
            ApplyCutaway(true);
        }

        // ---------------------------------------------------------------- point and click: the view from above (the pov update)
        // The orbit above is reused as it is: this only chooses its angle, distance and lens from the view picked in
        // SidPov (instead of the mouse), so the cut-away at home, the garage view, the swimming and ceiling rules and
        // the collision all keep working.  Turning: hold the right mouse button and drag, Q / R, or the HUD's arrows.
        static readonly int PovFocusId = Shader.PropertyToID("_SidneyPovFocus");
        bool dragTurn, overheadCast; float turnedAt = -9, turnLeft, liftNow, clickFov = FollowFov, zoomSaveAt; Vector3 trailFrom;
        // judging the view by what is drawn (SidCameraSight): on this frame; the height of the point the orbit turns on;
        // whether the last Lift found an angle that sees the player; a turn the camera is making by itself; the
        // smoothed way the player is going; when it may next look for a clearer heading; indoors last frame
        bool sightOn, viewClear, autoTurning, wasHome; float pivotUp = 1.4f, lookRoundAt; Vector3 leadNow;
        /// <summary>Steeper than this many degrees above its own angle, the view comes round to a clearer heading instead.</summary>
        const float TurnLift = 30;
        /// <summary>The steepest the driving view looks down to see over something: the road ahead stays in the picture.</summary>
        const float DriveMaxPitch = 46;
        /// <summary>How far ahead of the player (seconds, in two steps) the view is kept clear.</summary>
        const float LeadStep = 0.6f;
        static readonly float[] RoundOffsets = { 40, -40, 80, -80, 120, -120, 160, -160 };
        // (stepping aside from a tree trunk takes a smaller turn than coming round a house); how long one has been in the way
        static readonly float[] AsideOffsets = { 22, -22, 44, -44, 66, -66, 90, -90 };
        float trunkFor;
        // Click to move: the view turns to look where the walk is going.  The last order it has seen, how fast it is
        // turning, when the player last turned the view themself, and how far ahead of the player it is looking.
        int walkOrder = -1; float walkYawVel, manualAt = -9; Vector3 aheadNow;
        /// <summary>How far on along the walk's way the view looks for its heading, how fast it may turn to it (degrees a
        /// second), how long that takes to ease in, and how far ahead of the player the picture is centred while walking.</summary>
        const float WalkLook = 4.5f, WalkTurnSpeed = 170f, WalkEase = 0.42f, WalkLead = 1.7f;
        /// <summary>How far from the point it turns on the camera stands right now (tests: a change is a zoom).</summary>
        public float Reach => curDist;
        /// <summary>The view is turning with a click-to-move walk this frame (tests).</summary>
        public bool FollowingWalk { get; private set; }
        // when the view last changed whom it follows (into or out of a car), and how far it is back to its usual pace (0 … 1)
        float switchedAt = -9;
        float SwitchEase => Mathf.Clamp01((Time.time - switchedAt) / 0.9f);
        /// <summary>The last look found an angle from which the player is in plain view (tests).</summary>
        public bool ViewClear => viewClear;
        /// <summary>Turn the view by this many degrees (the HUD's turn buttons); it glides there.</summary>
        public void Turn(float degrees) { turnLeft = Mathf.Clamp(turnLeft + degrees, -180, 180); autoTurning = false; manualAt = Time.time; }
        /// <summary>Turn the view to this compass direction, the short way round.</summary>
        public void TurnTo(float heading) { turnLeft = Mathf.DeltaAngle(yaw, heading); autoTurning = false; manualAt = Time.time; }
        /// <summary>A turn button kept pressed: this many degrees, this frame.</summary>
        public void TurnHeld(float degrees) { yaw += degrees; turnLeft = 0; turnedAt = Time.time; autoTurning = false; manualAt = Time.time; }
        /// <summary>How much steeper than its view the overhead camera is looking right now, to see over something (tests).</summary>
        public float OverheadLift => liftNow;

        /// <summary>Town Overview has glided back down to the player: the Follow view carries on from exactly where it
        /// landed (this heading, angle, distance and lens), so the hand-over shows no jump.</summary>
        internal void HandBack(float toYaw, float toPitch, float toDistance, float lens)
        {
            mode = CamMode.Follow;
            yaw = toYaw; pitch = toPitch; distance = toDistance; curDist = toDistance;
            turnLeft = 0; turnedAt = Time.time; dragTurn = false; liftNow = 0; clickFov = lens;
            if (cam) cam.fieldOfView = lens;
            if (target) { pivot = target.position + Vector3.up * 1.4f; trailFrom = target.position; }
            if (SidPov.Click && target) snapped = true;          // (the glide already put the lens here)
            else Snap();
        }

        void ClickView(SidGame game, bool inside)
        {
            var view = SidPov.Follow; var st = SidSave.Settings; float dt = Time.deltaTime;
            var pl = SidPlayer.I;
            if (game && game.Mode == SidGame.GameMode.Play && !SidSlideTour.Locked)
            {
                if (Input.GetKeyDown(KeyCode.C)) { SidPov.CycleView(); if (SidTownOverview.Active) return; }     // C: Town Overview
                bool overUI = SidPov.PointerOverUI;
                if ((Input.GetMouseButtonDown(1) || Input.GetMouseButtonDown(2)) && !overUI) dragTurn = true;
                if (!Input.GetMouseButton(1) && !Input.GetMouseButton(2)) dragTurn = false;
                if (dragTurn)
                {
                    float dx = Input.GetAxis("Mouse X") * 2.2f * st.mouse;
                    if (Mathf.Abs(dx) > 0.001f) { yaw += dx; turnLeft = 0; turnedAt = Time.time; autoTurning = false; manualAt = Time.time; }
                }
                float wheel = Input.GetAxis("Mouse ScrollWheel");
                if (Mathf.Abs(wheel) > 0.01f && !overUI)
                {
                    st.viewZoom = Mathf.Clamp(st.viewZoom - wheel * 0.9f, SidPov.MinZoom, SidPov.MaxZoom);
                    zoomSaveAt = Time.unscaledTime + 2f;         // (remembered with the other settings once the wheel rests)
                }
                if (Input.GetKey(KeyCode.Q) || Input.GetKey(KeyCode.R)) { turnLeft = 0; turnedAt = Time.time; manualAt = Time.time; }     // (turned further down, as ever)
            }
            else dragTurn = false;
            if (zoomSaveAt > 0 && Time.unscaledTime > zoomSaveAt) { zoomSaveAt = 0; SidSave.SaveSettings(); }
            if (Mathf.Abs(turnLeft) > 0.01f)
            {
                // (a turn the camera makes by itself, to see round something, is gentler than one you ask for)
                float rate = (autoTurning ? 130 : 240) * dt;
                float step = Mathf.Clamp(turnLeft, -rate, rate);
                yaw += step; turnLeft -= step; turnedAt = Time.time;
            }
            else autoTurning = false;
            float zoom = Mathf.Clamp(st.viewZoom <= 0 ? 1 : st.viewZoom, SidPov.MinZoom, SidPov.MaxZoom);
            // which way the player is going (measured here, so walking, swimming, driving and being carried all count)
            var v = snapped && dt > 0 ? (target.position - trailFrom) / dt : Vector3.zero; v.y = 0;
            trailFrom = target.position;
            // (smoothed, and nothing for a teleport: the view is kept clear a little way ahead along it)
            leadNow = !snapped || v.sqrMagnitude > 900f ? Vector3.zero : Vector3.Lerp(leadNow, v, 1 - Mathf.Exp(-6f * dt));
            var lead = sightOn ? leadNow : Vector3.zero;
            // stepping out of a home on foot (no door to load): the view comes round to meet you, not to follow you out
            bool atHome = inside || (pl && pl.InInterior);
            if (SidCameraSight.Enabled && wasHome && !atHome && snapped && pl && target == pl.transform && !SidVehicle.Inside)
            {
                float front = pl.transform.eulerAngles.y + 180, off = Mathf.DeltaAngle(front, yaw);
                if (Mathf.Abs(off) > 75) { turnLeft = Mathf.DeltaAngle(yaw, front + Mathf.Sign(off) * 55); autoTurning = true; }
            }
            wasHome = atHome;
            float wantPitch, wantDist; bool trail = false;
            overheadCast = false; clickFov = FollowFov; FollowingWalk = false;
            if (!pl || target != pl.transform || SidVehicle.Inside)
            {
                // at the wheel, at the helm or in a taxi: from behind and a little above, coming round as it turns
                wantPitch = 24; wantDist = (pl && pl.Aboard ? 12f : 9.5f) * Mathf.Lerp(1, zoom, 0.6f);
                if (sightOn)
                {
                    // a roof, a crown or a building between the lens and the car, now or a moment further down the
                    // road: look over it, but never so steeply that the road ahead leaves the picture (beyond that the
                    // camera comes in closer instead).  It rises quickly and settles slowly, so a row of street trees is
                    // one calm rise rather than a nod at every trunk; posts, people and other cars never zoom it in and out.
                    overheadCast = true;
                    float lift = Lift(yaw, wantPitch, wantDist, DriveMaxPitch, 16, lead);
                    liftNow = snapped ? Mathf.MoveTowards(liftNow, lift, (lift > liftNow ? 55f : 9f) * dt) : lift;
                    wantPitch += liftNow;
                }
                else liftNow = 0;
                if (Time.time - turnedAt > 2f) yaw = Mathf.LerpAngle(yaw, target.eulerAngles.y, 1 - Mathf.Exp(-2.2f * dt));
            }
            else if (inside)
            {
                // at home the roof and the near walls are cut away: a doll's house seen from above
                wantPitch = Mathf.Clamp(view.pitch + 8, 48, 68); wantDist = Mathf.Min(view.distance, 9.5f) * zoom; liftNow = 0;
                clickFov = Mathf.Max(view.fov, 45);
            }
            else if (pl.InInterior)
            {
                // a shop or a lobby, its ceiling on: the camera keeps under it, a few steps behind you and coming round as
                // you walk; with a wall at your back it rises to look down over your head instead of crowding in on it
                wantPitch = InteriorPitch; wantDist = Mathf.Min(view.distance * zoom, 5.5f);
                trail = !(FollowingWalk = SidCameraSight.Enabled && FollowWalk(pl, dt));       // (walked with the keys: as ever)
                float lift = Lift(yaw, wantPitch, wantDist, InteriorMaxPitch - 1, InteriorPitch, Vector3.zero);
                liftNow = snapped ? Mathf.MoveTowards(liftNow, lift, (lift > liftNow ? 60f : 20f) * dt) : lift;
                wantPitch += liftNow;
            }
            else
            {
                wantPitch = view.pitch; wantDist = view.distance * zoom; clickFov = view.fov;
                // Out in the town a click to go somewhere turns the view to look that way, from the frame of the click
                // (FollowWalk), so the player sees where the walk is heading.  Otherwise the view keeps the heading it
                // has — it met you from the front at the door, and standing or walking with the keys does not swing it
                // round — and turns when you turn it, or by itself only to see round something (LookRound).
                FollowingWalk = SidCameraSight.Enabled && FollowWalk(pl, dt);
                trail = !sightOn;
                overheadCast = true;         // (posts, people and parked cars never push this camera about)
                // something tall between the lens and you (a house, its roof, a crown): look over it rather than zoom in
                float lift = Lift(yaw, wantPitch, wantDist, 80, 14, lead);
                // (on a walk the way ahead comes first: the view looks over what is in the way rather than turn from it)
                if (FollowingWalk) trunkFor = 0;
                else if (sightOn && (!viewClear || lift > TurnLift)) { trunkFor = 0; LookRound(wantPitch, wantDist, lead, RoundOffsets); }
                else if (sightOn)
                {
                    // a tree trunk is too thin to turn the view for as you walk past it; one that stays right in the
                    // line of sight (you have stopped behind a tree) is stepped aside from
                    trunkFor = TrunkAt(yaw, pitch, distance) ? trunkFor + dt : 0;
                    if (trunkFor > 0.6f) LookRound(wantPitch, wantDist, lead, AsideOffsets);
                }
                liftNow = snapped ? Mathf.MoveTowards(liftNow, lift, (Mathf.Abs(lift) > Mathf.Abs(liftNow) ? 70f : 16f) * dt) : lift;
                wantPitch += liftNow;
            }
            if (trail && Time.time - turnedAt > 2f)
            {
                if (v.sqrMagnitude > 1f && v.sqrMagnitude < 400f)
                {
                    float heading = Mathf.Atan2(v.x, v.z) * Mathf.Rad2Deg;
                    // (walking back towards the lens does not swing the whole town round)
                    if (Mathf.Abs(Mathf.DeltaAngle(yaw, heading)) < 150) yaw = Mathf.LerpAngle(yaw, heading, 1 - Mathf.Exp(-1.2f * dt));
                }
            }
            float k = snapped ? 1 - Mathf.Exp(-Mathf.Lerp(2f, 5f, SwitchEase) * dt) : 1;
            pitch = Mathf.Lerp(pitch, wantPitch, k); distance = Mathf.Lerp(distance, wantDist, k);
        }

        /// <summary>Indoors, under a ceiling: the angle the camera looks down at when there is room behind the player.</summary>
        public const float InteriorPitch = 22;

        /// <summary>How many degrees steeper (or, under a roof, shallower) than <paramref name="basePitch"/> the camera
        /// has to look for a clear line to the player at <paramref name="dist"/>: 0 when nothing is in the way.  Steeper
        /// angles are tried first (look over it), then shallower ones (look in under it); when no angle between
        /// <paramref name="lowest"/> and <paramref name="steepest"/> is clear, the one that leaves the camera the most
        /// room (the collision below then brings it in that far, rather than right up to the player's head).
        /// The view is judged at heading <paramref name="atYaw"/>, where the player stands and (with
        /// <paramref name="lead"/>, the way it is going) where it will stand in a moment, so the camera is already
        /// looking over a house when the player walks behind it.  <see cref="ViewClear"/> says whether an angle that
        /// sees the player was found.</summary>
        float Lift(float atYaw, float basePitch, float dist, float steepest, float lowest, Vector3 lead)
        {
            var feet = target.position;
            int mask = ~(1 << 4) & ~(1 << 2) & ~(1 << 8);
            float best = 0, room = -1, hereLift = 0; bool here = false;
            bool ahead = lead.sqrMagnitude > 0.25f;
            viewClear = false;
            for (int pass = 0; pass < 2; pass++)
                for (float p = pass == 0 ? basePitch : basePitch - 8f; pass == 0 ? p <= steepest : p >= lowest; p += pass == 0 ? 8f : -8f)
                {
                    if (ClearView(feet, p, atYaw, dist, mask, out float free))
                    {
                        bool stays = true;
                        for (int i = 1; ahead && stays && i <= 2; i++) stays = ClearView(feet + lead * (LeadStep * i), p, atYaw, dist, mask, out _);
                        if (stays) { viewClear = true; return p - basePitch; }
                        if (!here) { here = true; hereLift = p - basePitch; }       // clear here, though not for long
                    }
                    // (an angle further from the view's own has to be clearly roomier to be worth the tilt)
                    else if (free > room + 0.75f) { room = free; best = p - basePitch; }
                }
            if (here) { viewClear = true; return hereLift; }
            return best;
        }

        /// <summary>Would a camera <paramref name="dist"/> away at this angle see what it follows, standing at
        /// <paramref name="feet"/>?  The line from the point above its head that the orbit turns on, as ever; and out
        /// in the town (SidCameraSight) the line from its middle too, since a porch roof or a ridge that leaves the top
        /// of a head showing still hides the player.  <paramref name="free"/>: how far out the view is clear.</summary>
        bool ClearView(Vector3 feet, float atPitch, float atYaw, float dist, int mask, out float free)
        {
            var head = feet + Vector3.up * pivotUp;
            var dir = Quaternion.Euler(atPitch, atYaw, 0) * Vector3.back;
            bool clear = !NearestHit(head, 0.3f, dir, dist, mask, out free, sightOn);
            if (clear) free = dist;
            if (!sightOn) return clear;
            var low = feet + Vector3.up * (pivotUp > 1.5f ? 0.75f : 0.55f);
            var to = head + dir * dist - low; float length = to.magnitude;
            if (length > 0.5f && NearestHit(low, 0.2f, to / length, length, mask, out float lowFree, true, head.y + 0.5f))
            { clear = false; free = Mathf.Min(free, lowFree); }
            // at the wheel the lens rides at the height of signal arms and lamp heads: one of those hanging close in
            // front of it fills the picture, thin as it is (near the car it hides next to nothing)
            if (pivotUp > 1.5f && SidCameraSight.Cast(head, dir, dist, 0.3f, head.y + 0.5f, target, out float thin, true) && thin > dist * 0.5f)
            { clear = false; free = Mathf.Min(free, thin); }
            return clear;
        }

        /// <summary>Click to move: the view turns to look where the walk is going — along the way it will take, a few
        /// steps on (SidClickMove.Ahead), so it faces the destination at once and comes round each corner with the
        /// player.  It starts on the frame of the click and eases there (no snap); a new click sends it the new way.
        /// The player's own turning of the view (dragging, Q / R, the HUD's arrows) has the last word for a moment, and
        /// a new click takes it back.  True while a walk is on: the view is the walk's.</summary>
        bool FollowWalk(SidPlayer pl, float dt)
        {
            var walk = pl.Click;
            if (!walk.Active || pl.IsSeated) { walkYawVel = 0; return false; }
            if (walk.Orders != walkOrder) { walkOrder = walk.Orders; if (!walk.Steering) manualAt = -9; turnLeft = 0; autoTurning = false; }
            if (dragTurn || Time.time - manualAt < 2f) { walkYawVel = 0; return true; }
            if (!walk.Ahead(WalkLook, out var point)) { walkYawVel = Mathf.MoveTowards(walkYawVel, 0, 400f * dt); return true; }
            var to = point - target.position; to.y = 0;
            if (to.sqrMagnitude < 0.25f) return true;
            float heading = Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg;
            // (the button held down, the walk follows the pointer, and the pointer the view: gentler, or it would chase itself)
            yaw = Mathf.SmoothDampAngle(yaw, heading, ref walkYawVel, walk.Steering ? WalkEase * 2.2f : WalkEase, WalkTurnSpeed, Mathf.Max(dt, 0.0001f));
            return true;
        }

        /// <summary>No angle at this heading sees the player without looking almost straight down (a house stands
        /// between): come round, gently, to the nearest heading that does.  Never while the player is turning the view,
        /// nor straight after, and only a few times a second.</summary>
        void LookRound(float basePitch, float dist, Vector3 lead, float[] offsets)
        {
            if (dragTurn || Mathf.Abs(turnLeft) > 0.5f || Time.time - turnedAt < 1.5f || Time.time < lookRoundAt) return;
            lookRoundAt = Time.time + 0.35f;
            for (int i = 0; i < offsets.Length; i++)
            {
                float lift = Lift(yaw + offsets[i], basePitch, dist, basePitch + 8f, basePitch, lead);
                if (!viewClear || TrunkAt(yaw + offsets[i], basePitch + lift, dist)) continue;
                turnLeft = offsets[i]; autoTurning = true; trunkFor = 0;
                return;
            }
        }

        /// <summary>Does a tree trunk (or a post, a lamp, a signal) stand in the line from the player to a camera at this angle?</summary>
        bool TrunkAt(float atYaw, float atPitch, float dist)
        {
            var head = target.position + Vector3.up * pivotUp;
            return SidCameraSight.Cast(head, Quaternion.Euler(atPitch, atYaw, 0) * Vector3.back, dist, 0.3f, head.y + 0.5f, target, out _, true);
        }

        /// <summary>Too small to hide the player from an overhead camera, or somebody walking by.</summary>
        static bool Slight(Collider c)
        {
            if (c is CharacterController || c is CapsuleCollider || c is SphereCollider) return true;
            var s = c.bounds.size;
            return s.x < 2.6f && s.z < 2.6f;
        }

        // ---------------------------------------------------------------- collision (Update 2.0)
        public const float InteriorMaxPitch = 55;
        // your garage seen from its door (SidGarageDoor.Frame): 0 the usual orbit … 1 that view; where it stands and looks
        float garageBlend; Vector3 garageEye, garageLook;
        /// <summary>The camera is looking into your garage from its door (tests).</summary>
        public bool GarageView => garageBlend > 0.99f;
        const float MinDist = 0.8f;      // closest the camera sits behind the player in open space
        const float CloseDist = 0.25f;   // closest it may be pulled in when a wall stands right behind the player
        static readonly RaycastHit[] castHits = new RaycastHit[16];
        static readonly Collider[] overlaps = new Collider[16];
        SidRoom ceilingRoom; float roomCeiling = float.NaN;
        /// <summary>Frames this session where the camera had to be pulled out of geometry the forward cast missed (tests).</summary>
        public static int RescuedFrames;

        bool Own(Collider c) => (target && c.transform.IsChildOf(target)) || (overheadCast && Slight(c));

        /// <summary>The nearest thing a sphere cast meets that is not what the camera follows.  A boat (or anything the camera
        /// follows that has colliders of its own) must not block its own camera: its cabin and mast pulled the camera in
        /// to the helm and back out every few frames, hiding and showing the captain.
        /// <paramref name="visual"/>: what is drawn without a collider counts as well (roofs, porches, crowns:
        /// SidCameraSight), when it rises above <paramref name="minTop"/> (by default just over the cast's own start).</summary>
        bool NearestHit(Vector3 origin, float radius, Vector3 dir, float range, int mask, out float distance, bool visual = false, float minTop = float.NaN)
        {
            distance = float.MaxValue;
            int n = Physics.SphereCastNonAlloc(origin, radius, dir, castHits, range, mask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
            {
                var h = castHits[i];
                if (h.distance <= 0 || Own(h.collider)) continue;
                if (h.distance < distance) distance = h.distance;
            }
            if (visual && SidCameraSight.Cast(origin, dir, range, radius, float.IsNaN(minTop) ? origin.y + 0.5f : minTop, target, out float seen) && seen < distance)
                distance = seen;
            return distance < float.MaxValue;
        }

        /// <summary>How far behind <paramref name="origin"/> (along <paramref name="dir"/>) the camera can sit, at most
        /// <paramref name="want"/>. The forward sphere cast alone misses one-sided shells seen from behind (old open sheets,
        /// a facade whose front faces away from the player) and anything the cast starts inside, which left the camera
        /// inside buildings looking out through culled walls.</summary>
        float Collide(Vector3 origin, Vector3 dir, float want, int mask)
        {
            float d = want;
            if (NearestHit(origin, 0.22f, dir, want, mask, out float hitDist))
                d = Mathf.Max(hitDist - 0.1f < MinDist ? CloseDist : MinDist, hitDist - 0.1f);
            // look back from the camera: front faces between it and the player block it as well
            float back = d - 0.5f;          // stop short of the player's own capsule
            if (back > 0.05f)
            {
                var from = origin + dir * d;
                int n = Physics.SphereCastNonAlloc(from, 0.18f, -dir, castHits, back, mask, QueryTriggerInteraction.Ignore);
                float limit = d;
                for (int i = 0; i < n; i++)
                {
                    var h = castHits[i];
                    if (h.distance <= 0 || Own(h.collider)) continue;     // 0 = overlapping the start: handled below
                    limit = Mathf.Min(limit, d - h.distance - 0.3f);      // the surface is a sphere radius beyond the hit centre
                }
                d = Mathf.Max(limit < MinDist ? CloseDist : MinDist, limit);
            }
            // never leave the camera inside a collider: step in until it is clear, right up to the head if a wall stands
            // behind the player (the body is hidden that close, as in first person).  The old floor of 0.8 m meant a wall
            // closer than that kept the camera inside it and the loop never ran.
            bool rescued = false;
            for (int k = 0; k < 16 && d > CloseDist; k++)
            {
                int n = Physics.OverlapSphereNonAlloc(origin + dir * d, 0.12f, overlaps, mask, QueryTriggerInteraction.Ignore);
                bool blocked = false;
                for (int i = 0; i < n && !blocked; i++) blocked = !Own(overlaps[i]);
                if (!blocked) break;
                d = Mathf.Max(CloseDist, d - 0.2f); rescued = true;
            }
            if (rescued) RescuedFrames++;
            // rooms behind doors: stay under the ceiling (works without ceiling colliders too)
            if (SidPlayer.I && SidPlayer.I.InInterior && dir.y > 0.02f && !SidHomeGarden.InGarden)
            {
                float top = CeilingAbove(origin, mask);
                if (!float.IsNaN(top)) d = Mathf.Max(MinDist, Mathf.Min(d, (top - 0.3f - origin.y) / dir.y));
            }
            return d;
        }

        /// <summary>Height of the ceiling over the player in a room: its collider, or for rooms built before ceiling
        /// colliders the top of the room's shell mesh (the ceiling slab is its uppermost 12 cm).</summary>
        float CeilingAbove(Vector3 from, int mask)
        {
            if (Physics.Raycast(from, Vector3.up, out var up, 6f, mask, QueryTriggerInteraction.Ignore)) return up.point.y;
            var room = SidRoom.Current;
            if (room != ceilingRoom)
            {
                ceilingRoom = room; roomCeiling = float.NaN;
                if (room) foreach (var r in room.GetComponentsInChildren<MeshRenderer>()) if (r.name == "Shell") { roomCeiling = r.bounds.max.y - 0.12f; break; }
            }
            return roomCeiling;
        }
    }
}
