using System.Collections.Generic;
using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>Orbit camera: mouse look, wheel zoom, shoulder offset, collision, a two-shot
    /// framing for conversations, a dollhouse cut-away inside the cottage (roof and the walls
    /// between camera and player are hidden) and scripted shots for menus / cutscenes.
    /// In point and click play (SidPov) the same orbit is the Follow view: it looks down from behind and above and
    /// comes round behind you as you walk (ClickView below).  The other camera view, Town Overview, flies the camera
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

        internal void FrameStreetExit(SidPlayer player, float facing)
        {
            target = player.transform;
            mode = CamMode.Follow;
            cutawayBlend = garageBlend = liftNow = turnLeft = 0;
            overheadCast = true;
            pitch = SidPov.Follow.pitch;
            distance = SidPov.Follow.distance;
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
            turnedAt = Time.time;
            Snap();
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
        public void Shot(Vector3 pos, Vector3 look, float fov = 50) { mode = CamMode.Shot; shotPos = pos; shotLook = look; shotFov = fov; }

        void LateUpdate()
        {
            if (!cam) cam = GetComponent<Camera>();
            var game = SidGame.I;
            var st = SidSave.Settings;
            bool look = game && (game.Mode == SidGame.GameMode.Play || game.Mode == SidGame.GameMode.Decorate) && Cursor.lockState == CursorLockMode.Locked;
            bool click = SidPov.Click;
            Shader.SetGlobalVector(PovFocusId, Vector4.zero);     // (set again below while the overhead view follows you on foot)
            if (!click || mode != CamMode.Follow) { dragTurn = overheadCast = false; liftNow = 0; }
            if (cinema && cinema.enabled)
            {
                if (mode == CamMode.Follow && game && game.Mode == SidGame.GameMode.Play && SidCarCall.DrivingRoute(SidVehicle.Driving))
                {
                    if (Input.GetKeyDown(KeyCode.C)) { SidTownOverview.Enter(); return; }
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
            if (look)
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
            else if (game && game.Mode == SidGame.GameMode.Play && Input.GetKeyDown(KeyCode.C)) SetFirstPerson(!firstPerson);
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
            if (Input.GetKey(KeyCode.Q) && (!click || (game && game.Mode == SidGame.GameMode.Play))) yaw -= 90 * Time.deltaTime;
            if (Input.GetKey(KeyCode.R) && game && game.Mode == SidGame.GameMode.Play) yaw += 90 * Time.deltaTime;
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
            pivot = snapped ? Vector3.Lerp(pivot, targetPivot, 1 - Mathf.Exp(-(click && onFoot ? 7 : 12) * Time.deltaTime)) : targetPivot;
            var rot = Quaternion.Euler(pitch, yaw, 0);
            Vector3 shoulder = rot * new Vector3(click ? 0 : 0.38f * (1 - cutawayBlend), 0, 0);
            int camMask = ~(1 << 4) & ~(1 << 2) & ~(1 << 8);
            // a wall right beside the player: keep the cast origin out of it, or the cast starts inside and misses
            if (shoulder.sqrMagnitude > 0.0001f && NearestHit(pivot, 0.2f, shoulder.normalized, shoulder.magnitude + 0.05f, camMask, out float sh))
                shoulder = shoulder.normalized * Mathf.Max(0, sh - 0.05f);
            Vector3 dir = rot * Vector3.back;
            float want = cutawayBlend < 0.5f ? Collide(pivot + shoulder, dir, dist, camMask) : dist;
            curDist = snapped ? (want < curDist ? want : Mathf.Lerp(curDist, want, 1 - Mathf.Exp(-4 * Time.deltaTime))) : want;
            transform.position = pivot + shoulder + dir * curDist;
            // swimming: never let the camera dip under the waves
            if (SidPlayer.I && SidPlayer.I.Swimming && SidWorld.I && transform.position.y < SidWorld.I.seaY + 0.35f)
                transform.position = new Vector3(transform.position.x, SidWorld.I.seaY + 0.35f, transform.position.z);
            transform.rotation = rot;
            if (garageBlend > 0.001f)
            {
                float k = Mathf.SmoothStep(0, 1, garageBlend);
                transform.position = Vector3.Lerp(transform.position, garageEye, k);
                transform.rotation = Quaternion.Slerp(rot, Quaternion.LookRotation(garageLook - garageEye), k);
            }
            cam.fieldOfView = Mathf.Lerp(cam.fieldOfView, SidVehicle.Inside ? 58 + Mathf.Abs(SidVehicle.Inside.Speed) * 0.5f : click && onFoot ? clickFov : FollowFov, Time.deltaTime * 3);
            snapped = true;
            overheadCast = false;
            // seen from above, leaves between the lens and you open up round you (Sidney/Foliage reads this)
            if (click && onFoot && cutawayBlend < 0.5f && !SidPlayer.I.InInterior)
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
            var home = !on ? null : mode == CamMode.Decorate ? decorHome : SidHome.HomeHere();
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
        /// <summary>Turn the view by this many degrees (the HUD's turn buttons); it glides there.</summary>
        public void Turn(float degrees) { turnLeft = Mathf.Clamp(turnLeft + degrees, -180, 180); }
        /// <summary>Turn the view to this compass direction, the short way round.</summary>
        public void TurnTo(float heading) { turnLeft = Mathf.DeltaAngle(yaw, heading); }
        /// <summary>A turn button kept pressed: this many degrees, this frame.</summary>
        public void TurnHeld(float degrees) { yaw += degrees; turnLeft = 0; turnedAt = Time.time; }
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
            if (game && game.Mode == SidGame.GameMode.Play)
            {
                if (Input.GetKeyDown(KeyCode.C)) { SidPov.CycleView(); if (SidTownOverview.Active) return; }     // C: Town Overview
                bool overUI = SidPov.PointerOverUI;
                if ((Input.GetMouseButtonDown(1) || Input.GetMouseButtonDown(2)) && !overUI) dragTurn = true;
                if (!Input.GetMouseButton(1) && !Input.GetMouseButton(2)) dragTurn = false;
                if (dragTurn)
                {
                    float dx = Input.GetAxis("Mouse X") * 2.2f * st.mouse;
                    if (Mathf.Abs(dx) > 0.001f) { yaw += dx; turnLeft = 0; turnedAt = Time.time; }
                }
                float wheel = Input.GetAxis("Mouse ScrollWheel");
                if (Mathf.Abs(wheel) > 0.01f && !overUI)
                {
                    st.viewZoom = Mathf.Clamp(st.viewZoom - wheel * 0.9f, SidPov.MinZoom, SidPov.MaxZoom);
                    zoomSaveAt = Time.unscaledTime + 2f;         // (remembered with the other settings once the wheel rests)
                }
                if (Input.GetKey(KeyCode.Q) || Input.GetKey(KeyCode.R)) { turnLeft = 0; turnedAt = Time.time; }     // (turned further down, as ever)
            }
            else dragTurn = false;
            if (zoomSaveAt > 0 && Time.unscaledTime > zoomSaveAt) { zoomSaveAt = 0; SidSave.SaveSettings(); }
            if (Mathf.Abs(turnLeft) > 0.01f)
            {
                float step = Mathf.Clamp(turnLeft, -240 * dt, 240 * dt);
                yaw += step; turnLeft -= step; turnedAt = Time.time;
            }
            float zoom = Mathf.Clamp(st.viewZoom <= 0 ? 1 : st.viewZoom, SidPov.MinZoom, SidPov.MaxZoom);
            float wantPitch, wantDist; bool trail = false;
            overheadCast = false; clickFov = FollowFov;
            if (!pl || target != pl.transform || SidVehicle.Inside)
            {
                // at the wheel, at the helm or in a taxi: from behind and a little above, coming round as it turns
                wantPitch = 24; wantDist = (pl && pl.Aboard ? 12f : 9.5f) * Mathf.Lerp(1, zoom, 0.6f); liftNow = 0;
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
                wantPitch = InteriorPitch; wantDist = Mathf.Min(view.distance * zoom, 5.5f); trail = true;
                float lift = Lift(wantPitch, wantDist, InteriorMaxPitch - 1, InteriorPitch);
                liftNow = snapped ? Mathf.MoveTowards(liftNow, lift, (lift > liftNow ? 60f : 20f) * dt) : lift;
                wantPitch += liftNow;
            }
            else
            {
                wantPitch = view.pitch; wantDist = view.distance * zoom; trail = true; clickFov = view.fov;
                overheadCast = true;         // (posts, people and parked cars never push this camera about)
                // something tall between the lens and you (the shop fronts you walk along): look over it rather than zoom in
                float lift = Lift(wantPitch, wantDist, 80, 14);
                liftNow = snapped ? Mathf.MoveTowards(liftNow, lift, (Mathf.Abs(lift) > Mathf.Abs(liftNow) ? 70f : 16f) * dt) : lift;
                wantPitch += liftNow;
            }
            // which way the player is going (measured here, so walking, swimming and being carried all count)
            var v = snapped && dt > 0 ? (target.position - trailFrom) / dt : Vector3.zero; v.y = 0;
            trailFrom = target.position;
            if (trail && Time.time - turnedAt > 2f)
            {
                if (v.sqrMagnitude > 1f && v.sqrMagnitude < 400f)
                {
                    float heading = Mathf.Atan2(v.x, v.z) * Mathf.Rad2Deg;
                    // (walking back towards the lens does not swing the whole town round)
                    if (Mathf.Abs(Mathf.DeltaAngle(yaw, heading)) < 150) yaw = Mathf.LerpAngle(yaw, heading, 1 - Mathf.Exp(-1.2f * dt));
                }
            }
            float k = snapped ? 1 - Mathf.Exp(-5f * dt) : 1;
            pitch = Mathf.Lerp(pitch, wantPitch, k); distance = Mathf.Lerp(distance, wantDist, k);
        }

        /// <summary>Indoors, under a ceiling: the angle the camera looks down at when there is room behind the player.</summary>
        public const float InteriorPitch = 22;

        /// <summary>How many degrees steeper (or, under a roof, shallower) than <paramref name="basePitch"/> the camera
        /// has to look for a clear line to the player at <paramref name="dist"/>: 0 when nothing is in the way.  Steeper
        /// angles are tried first (look over it), then shallower ones (look in under it); when no angle between
        /// <paramref name="lowest"/> and <paramref name="steepest"/> is clear, the one that leaves the camera the most
        /// room (the collision below then brings it in that far, rather than right up to the player's head).</summary>
        float Lift(float basePitch, float dist, float steepest, float lowest)
        {
            var origin = target.position + Vector3.up * 1.4f;
            int mask = ~(1 << 4) & ~(1 << 2) & ~(1 << 8);
            float best = 0, room = -1;
            for (int pass = 0; pass < 2; pass++)
                for (float p = pass == 0 ? basePitch : basePitch - 8f; pass == 0 ? p <= steepest : p >= lowest; p += pass == 0 ? 8f : -8f)
                {
                    if (!NearestHit(origin, 0.3f, Quaternion.Euler(p, yaw, 0) * Vector3.back, dist, mask, out float free)) return p - basePitch;
                    // (an angle further from the view's own has to be clearly roomier to be worth the tilt)
                    if (free > room + 0.75f) { room = free; best = p - basePitch; }
                }
            return best;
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
        /// to the helm and back out every few frames, hiding and showing the captain.</summary>
        bool NearestHit(Vector3 origin, float radius, Vector3 dir, float range, int mask, out float distance)
        {
            distance = float.MaxValue;
            int n = Physics.SphereCastNonAlloc(origin, radius, dir, castHits, range, mask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
            {
                var h = castHits[i];
                if (h.distance <= 0 || Own(h.collider)) continue;
                if (h.distance < distance) distance = h.distance;
            }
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
