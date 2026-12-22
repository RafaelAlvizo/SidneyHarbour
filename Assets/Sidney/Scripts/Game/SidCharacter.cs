using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>Animation front-end shared by the player, neighbours and co-op avatars:
    /// locomotion speed, sitting, talking, kneeling, one-shot actions and head look-at.
    /// v0.9: seated characters are fitted onto the actual seat (the borrowed sitting clip was made
    /// for a full-size body, so the short storybook legs sank into benches and sofas), sitting on the
    /// grass with legs stretched out, snacking, and music notes while dancing.
    /// Oct 2026: the fit uses the seat's real shape (SidSeats): thighs on the cushion, knees over the front edge.</summary>
    [RequireComponent(typeof(Animator))]
    public class SidCharacter : MonoBehaviour
    {
        public string castId;
        public string displayName;
        public Animator animator;
        public float standingHeightOffset;
        public Transform lookTarget;
        public float lookWeight;
        float lookBlend, speedSmoothed, lookAway;
        Vector3 lookAt;

        /// <summary>Update 2.0, neighbours and townsfolk only (set by SidneyNpcAnimation on NPC prefabs; the player's
        /// bodies keep it off, so nothing below changes them). Their controller plants the feet with foot IK, and the
        /// standing height is measured per body for the NPC idle and walk (clips grounded on the feet) instead of
        /// <see cref="standingHeightOffset"/>, which stays the value for the shared controller.</summary>
        public bool npc;
        /// <summary>NPC hip lift standing / walking (blended by speed), the hand-to-body calibration and the sole-to-ankle
        /// height used by <see cref="SidNpcMotor"/> diagnostics. All measured by SidneyNpcAnimation.Install.</summary>
        public float npcStandOffset, npcWalkOffset, npcHalfWidth, npcAnkle;
        /// <summary>Where the real ground is relative to the navmesh under an NPC (set by SidNpcMotor near the player).</summary>
        [System.NonSerialized] public float groundOffset;
        /// <summary>Tag of the NPC controller's states that play clips grounded on the feet (locomotion, turning, stopping,
        /// starting): the NPC heights apply there; elsewhere the clips are the shared ones at their original height.</summary>
        public const string NpcFeetTag = "NpcFeet";
        static readonly int NpcFeetId = Animator.StringToHash(NpcFeetTag);
        bool footGoalsSet;

        static readonly int SpeedId = Animator.StringToHash("Speed"), SitId = Animator.StringToHash("Sitting"), TalkId = Animator.StringToHash("Talking"),
            KneelId = Animator.StringToHash("Kneel"), DanceId = Animator.StringToHash("Dance"), ActId = Animator.StringToHash("Act"), ActNumId = Animator.StringToHash("ActId"),
            SwimId = Animator.StringToHash("Swim"), JumpId = Animator.StringToHash("Jump"), GroundedId = Animator.StringToHash("Grounded"), DownId = Animator.StringToHash("Down"),
            DanceStyleId = Animator.StringToHash("DanceStyle"), OfferId = Animator.StringToHash("Offer");

        /// <summary>One-shot gestures (the controller's ActId).  Handshake (Emotes update) is the shake that follows a held-out hand.</summary>
        public enum Action { Interact = 1, PickUp = 2, Wave = 3, Clap = 4, Cast = 5, Point = 6, Cheer = 7, Bow = 8, Shrug = 9, Stretch = 10, Handshake = 11 }
        /// <summary>The dances the player's controller knows (keys 3, 4 and 5); the neighbours' controller only has the first.</summary>
        public const int DanceStyles = 3;

        struct BlinkTarget { public SkinnedMeshRenderer renderer; public int index; }
        BlinkTarget[] blinkTargets;
        float blinkNext, blinkTime = -1, idleBlend, idlePhase;
        Transform idleChest, idleHead;
        Quaternion chestClean, headClean, chestWritten, headWritten;
        bool idleWritten;

        void Awake()
        {
            if (!animator) animator = GetComponent<Animator>();
            var targets = new System.Collections.Generic.List<BlinkTarget>();
            foreach (var r in GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                int index = r.sharedMesh ? r.sharedMesh.GetBlendShapeIndex("SidneyBlink") : -1;
                if (index >= 0) targets.Add(new BlinkTarget { renderer = r, index = index });
            }
            blinkTargets = targets.ToArray();
            idlePhase = Random.Range(0f, 100f);
            blinkNext = 0.7f + Mathf.Repeat(idlePhase, 3.1f);
        }

        public void Move(float metresPerSecond)
        {
            speedSmoothed = Mathf.Lerp(speedSmoothed, metresPerSecond, 1 - Mathf.Exp(-10 * Time.deltaTime));
            if (animator) animator.SetFloat(SpeedId, speedSmoothed);
        }
        public void Sit(bool on) { if (on) CancelAction(); if (animator) animator.SetBool(SitId, on); if (!on) seatPoint = null; }
        /// <summary>Sit on a seat: <paramref name="seat"/> marks the seat centre at floor level (forward = facing),
        /// <paramref name="top"/> is the height of the seat surface above it (0 and ground = on the grass).
        /// The seat's front edge and backrest come from its <see cref="SidInteractable"/> (<see cref="SidSeats.Find"/>).</summary>
        public void SitAt(Transform seat, float top, bool ground = false)
        {
            SitAt(seat, top, -1, -1);
            groundSeat = ground; seatKnown = ground; seatTries = 0; seatRetry = 0;
        }
        /// <summary>Sit on a seat whose shape is known: <paramref name="front"/> / <paramref name="back"/> are how far the
        /// front edge and the backrest are ahead of / behind the seat point (-1 = none or unknown).</summary>
        public void SitAt(Transform seat, float top, float front, float back)
        {
            CancelAction();
            seatPoint = seat; seatTop = top; seatFront = front; seatBack = back; groundSeat = false; seatKnown = true;
            if (animator) animator.SetBool(SitId, true);
        }
        public void Talk(bool on) { if (animator) animator.SetBool(TalkId, on); }
        public void Kneel(bool on) { if (animator) animator.SetBool(KneelId, on); }
        /// <summary>Dance (or stop).  <paramref name="style"/> 1-3 picks the dance on the player's controller (3: Dance_Loop,
        /// 4: the groove, 5: disco); a body whose controller has no styles always does the first.</summary>
        public void Dance(bool on, int style = 1)
        {
            if (animator)
            {
                if (on && Has(DanceStyleId)) animator.SetInteger(DanceStyleId, Mathf.Clamp(style, 1, DanceStyles));
                animator.SetBool(DanceId, on);
            }
            if (on) danceStyle = Mathf.Clamp(style, 1, DanceStyles);
            Notes(on);
        }
        /// <summary>Hold the right hand out for a handshake (until it is shaken, or the player moves or does something else).</summary>
        public void Offer(bool on) { if (animator && Has(OfferId)) animator.SetBool(OfferId, on); }
        public void Swim(bool on) { if (animator) animator.SetBool(SwimId, on); }
        public void Do(Action a)
        {
            if (!animator) return;
            // (the controller tries the shake before putting a held-out hand away, so the handshake can follow the offer here)
            Dance(false); Offer(false); animator.ResetTrigger(ActId);
            animator.SetInteger(ActNumId, (int)a); animator.SetTrigger(ActId);
        }
        /// <summary>Clear pending gestures as well as a gesture already playing, so moving never queues an old emote.</summary>
        public void CancelAction()
        {
            if (!animator) return;
            animator.ResetTrigger(ActId); Dance(false); Kneel(false); Offer(false);
            shakePartner = null;
            var state = animator.GetCurrentAnimatorStateInfo(0);
            if (state.IsTag("Gesture") || (animator.IsInTransition(0) && animator.GetNextAnimatorStateInfo(0).IsTag("Gesture")))
                animator.CrossFadeInFixedTime("Locomotion", 0.16f);
        }
        public bool Sitting => animator && animator.GetBool(SitId);
        public bool Dancing => animator && animator.GetBool(DanceId);
        /// <summary>Which dance (1-3) while <see cref="Dancing"/>.</summary>
        public int DanceStyle => danceStyle;
        int danceStyle = 1;
        /// <summary>Holding a hand out for a handshake.</summary>
        public bool Offering => animator && Has(OfferId) && animator.GetBool(OfferId);

        // the neighbours' controller has no dance styles or handshake: asking it for them would only log warnings
        RuntimeAnimatorController paramsOf; bool hasStyle, hasOffer;
        bool Has(int id)
        {
            var c = animator.runtimeAnimatorController;
            if (c != paramsOf && animator.isInitialized)
            {
                paramsOf = c; hasStyle = hasOffer = false;
                if (c) foreach (var p in animator.parameters) { if (p.nameHash == DanceStyleId) hasStyle = true; if (p.nameHash == OfferId) hasOffer = true; }
            }
            if (c != paramsOf) return false;
            return id == DanceStyleId ? hasStyle : id == OfferId && hasOffer;
        }

        // ------------------------------------------------------------ shaking hands
        // Both people play the same shake.  So that the two hands really meet whatever the bodies' sizes and wherever
        // they stand, each right hand is drawn to the middle of the two as the clip places them (a two-bone reach of the
        // arm after the animator has run), for as long as the clip holds the hands together.
        SidCharacter shakePartner; float shakeUntil;
        Vector3 shakeHand; int shakeHandFrame = -10;
        static readonly int HandShakeState = Animator.StringToHash("HandShake");
        /// <summary>Shake hands with <paramref name="partner"/>: the hands meet while this body plays the shake.</summary>
        public void ShakeWith(SidCharacter partner) { shakePartner = partner; shakeUntil = Time.time + 6f; }

        /// <summary>How firmly the hand is drawn to the partner's: in through the first moments of the shake, out as the arm
        /// comes down (the clip pumps until 1.3 s and lets go by 1.6 s).</summary>
        float ShakeWeight()
        {
            if (!shakePartner || Time.time > shakeUntil || !animator || !shakePartner.isActiveAndEnabled) return 0;
            var st = animator.GetCurrentAnimatorStateInfo(0);
            float t;
            if (st.shortNameHash == HandShakeState) t = st.normalizedTime * st.length;
            else if (animator.IsInTransition(0) && animator.GetNextAnimatorStateInfo(0).shortNameHash == HandShakeState) t = 0;
            else return 0;
            return Mathf.SmoothStep(0, 1, Mathf.InverseLerp(0, 0.2f, t)) * (1 - Mathf.SmoothStep(0, 1, Mathf.InverseLerp(1.3f, 1.6f, t)));
        }

        void ShakeReach()
        {
            float w = ShakeWeight();
            var hand = w > 0 ? animator.GetBoneTransform(HumanBodyBones.RightHand) : null;
            if (!hand) return;
            var mine = hand.position;
            // the partner's hand as its clip placed it (this frame if it has already run, otherwise the last)
            var theirs = shakePartner.shakeHandFrame >= Time.frameCount - 1 ? shakePartner.shakeHand : mine;
            shakeHand = mine; shakeHandFrame = Time.frameCount;
            var meet = (mine + theirs) * 0.5f;
            Reach(animator.GetBoneTransform(HumanBodyBones.RightUpperArm), animator.GetBoneTransform(HumanBodyBones.RightLowerArm), hand, Vector3.Lerp(mine, meet, w));
        }

        /// <summary>Bend a shoulder-elbow-hand chain so the hand reaches <paramref name="target"/> (as far as the arm goes),
        /// keeping the elbow in the plane it already bends in.</summary>
        static void Reach(Transform a, Transform b, Transform c, Vector3 target)
        {
            if (!a || !b || !c) return;
            Vector3 pa = a.position, pb = b.position, pc = c.position;
            float lab = (pb - pa).magnitude, lbc = (pc - pb).magnitude;
            if (lab < 1e-4f || lbc < 1e-4f) return;
            float lat = Mathf.Clamp((target - pa).magnitude, Mathf.Abs(lab - lbc) + 1e-3f, lab + lbc - 1e-3f);
            float acab0 = Vector3.Angle(pc - pa, pb - pa), babc0 = Vector3.Angle(pa - pb, pc - pb);
            float acab1 = Mathf.Acos(Mathf.Clamp((lbc * lbc - lab * lab - lat * lat) / (-2 * lab * lat), -1, 1)) * Mathf.Rad2Deg;
            float babc1 = Mathf.Acos(Mathf.Clamp((lat * lat - lab * lab - lbc * lbc) / (-2 * lab * lbc), -1, 1)) * Mathf.Rad2Deg;
            var axis = Vector3.Cross(pc - pa, pb - pa);
            if (axis.sqrMagnitude < 1e-8f) axis = Vector3.Cross(pc - pa, a.root.up);       // a straight arm: bend it downwards
            if (axis.sqrMagnitude < 1e-8f) return;
            axis.Normalize();
            a.rotation = Quaternion.AngleAxis(acab1 - acab0, axis) * a.rotation;
            b.rotation = Quaternion.AngleAxis(babc1 - babc0, axis) * b.rotation;
            a.rotation = Quaternion.FromToRotation(c.position - pa, target - pa) * a.rotation;
        }
        public void Jump() { if (animator) { animator.SetBool(GroundedId, false); animator.SetTrigger(JumpId); } }
        public void SetGrounded(bool g)
        {
            if (!animator) return;
            bool was = animator.GetBool(GroundedId);
            animator.SetBool(GroundedId, g);
            if (quickLanding && g && !was) Land();
        }
        /// <summary>The playable characters only (set by SidAvatarBody; the heroes and the townsfolk keep the controller's
        /// own timing, so nothing changes for them).  A hop is over in 0.6 s, but the controller only looks for the
        /// ground a third of the way through the one-second take-off clip and again at its end: a body that lands in
        /// between stands on the ground in the airborne pose - arms out wide - for another third of a second before
        /// the landing plays.  With this on, touching the ground goes straight to the landing.</summary>
        [System.NonSerialized] public bool quickLanding;
        static readonly int JumpStartState = Animator.StringToHash("JumpStart"), JumpLoopState = Animator.StringToHash("JumpLoop"), JumpLandState = Animator.StringToHash("JumpLand");
        void Land()
        {
            int now = animator.GetCurrentAnimatorStateInfo(0).shortNameHash;
            bool landing = animator.IsInTransition(0) && animator.GetNextAnimatorStateInfo(0).shortNameHash == JumpLandState;
            if ((now == JumpStartState || now == JumpLoopState) && !landing) animator.CrossFadeInFixedTime(JumpLandState, 0.08f, 0);
        }
        /// <summary>Knocked over (lying on the ground) or getting back up.</summary>
        public void Down(bool on) { if (animator) animator.SetBool(DownId, on); }

        public float Scale => animator && animator.isHuman ? Mathf.Max(0.3f, animator.humanScale) : 1f;

        void Update()
        {
            // Remove only our previous additive pose. Culled animators do not write a fresh pose.
            if (idleWritten)
            {
                if (idleChest && idleChest.localRotation == chestWritten) idleChest.localRotation = chestClean;
                if (idleHead && idleHead.localRotation == headWritten) idleHead.localRotation = headClean;
                idleWritten = false;
            }
            TickBlink();
            float target = lookTarget ? lookWeight : 0;
            lookBlend = Mathf.MoveTowards(lookBlend, target, Time.deltaTime * 1.5f);
            // a target that slips behind fades the look out (and back in) from where the head last pointed, instead of
            // snapping the head and shoulders straight in one frame
            if (lookTarget && animator && animator.isHuman)
            {
                var hd = animator.GetBoneTransform(HumanBodyBones.Head);
                bool behind = hd && Vector3.Dot((lookTarget.position - hd.position).normalized, transform.forward) < -0.1f;
                lookAway = lookBlend <= 0.001f ? (behind ? 1 : 0) : Mathf.MoveTowards(lookAway, behind ? 1 : 0, Time.deltaTime * 3);
                if (!behind) lookAt = lookTarget.position;
            }
            if (eating) eatClock += Time.deltaTime;
            if (notes && notesOn && !Dancing) Notes(false);
            // the umbrella folds away while dancing or snacking, and opens again afterwards
            float want = umbrellaWanted && !eating && !Dancing && !rodWanted && MainVisible ? 1 : 0;
            // the fishing rod comes up into both hands (and goes away) over a moment
            rodBlend = Mathf.MoveTowards(rodBlend, rodWanted && MainVisible && !Sitting ? 1 : 0, Time.deltaTime * 3f);
            if (rodBlend > 0.001f && !rod) BuildRod();
            if (rod && rod.activeSelf != rodBlend > 0.001f) rod.SetActive(rodBlend > 0.001f);
            umbrellaBlend = Mathf.MoveTowards(umbrellaBlend, want, Time.deltaTime * 2.5f);
            if (umbrellaBlend > 0.001f && !umbrella) BuildUmbrella();
            if (umbrella && umbrella.activeSelf != umbrellaBlend > 0.001f) umbrella.SetActive(umbrellaBlend > 0.001f);
            if (npc) NpcUpperLayer();
        }

        /// <summary>NPC controller only: its upper-body layer (talking hands, waves) gives way while a hand is held by IK
        /// (the umbrella, a snack), so the hand stays on the handle instead of gesturing through it.</summary>
        void NpcUpperLayer()
        {
            if (!animator || animator.layerCount < 2) return;
            // the umbrella / snack fade the arm layer, but a wave or gesture always shows for its moment
            bool gesture = animator.GetCurrentAnimatorStateInfo(1).IsTag("Gesture") || (animator.IsInTransition(1) && animator.GetNextAnimatorStateInfo(1).IsTag("Gesture"));
            float w = animator.GetLayerWeight(1), want = gesture || !(umbrellaBlend > 0.001f || eating) ? 1 : 0;
            if (w != want) animator.SetLayerWeight(1, Mathf.MoveTowards(w, want, Time.deltaTime * 4));
        }

        /// <summary>NPC hip lift: the measured standing / walking heights in the feet-grounded states, the shared
        /// controller's <see cref="standingHeightOffset"/> in the states that play the shared clips at their original
        /// height, blended across a transition as the pose itself blends; plus the real ground under the navmesh.</summary>
        float NpcHeight()
        {
            float feet = animator.GetCurrentAnimatorStateInfo(0).tagHash == NpcFeetId ? 1 : 0;
            if (animator.IsInTransition(0))
                feet = Mathf.Lerp(feet, animator.GetNextAnimatorStateInfo(0).tagHash == NpcFeetId ? 1 : 0, animator.GetAnimatorTransitionInfo(0).normalizedTime);
            float grounded = Mathf.Lerp(npcStandOffset, npcWalkOffset, Mathf.Clamp01(speedSmoothed / SidStride.WalkParam));
            return Mathf.Lerp(standingHeightOffset, grounded, feet) + groundOffset;
        }

        void TickBlink()
        {
            if (blinkTargets == null || blinkTargets.Length == 0) return;
            if (blinkTime < 0)
            {
                blinkNext -= Time.deltaTime;
                if (blinkNext <= 0) blinkTime = 0;
            }
            float weight = 0;
            if (blinkTime >= 0)
            {
                blinkTime += Time.deltaTime;
                const float close = 0.065f, hold = 0.025f, open = 0.115f;
                weight = blinkTime < close ? Mathf.SmoothStep(0, 1, blinkTime / close)
                    : blinkTime < close + hold ? 1 : 1 - Mathf.SmoothStep(0, 1, (blinkTime - close - hold) / open);
                if (blinkTime >= close + hold + open)
                {
                    blinkTime = -1; blinkNext = Random.Range(2.6f, 5.5f); weight = 0;
                }
            }
            foreach (var target in blinkTargets) if (target.renderer) target.renderer.SetBlendShapeWeight(target.index, weight * 100);
        }

        void IdleLife()
        {
            bool calm = speedSmoothed < 0.12f && animator.GetCurrentAnimatorStateInfo(0).IsName("Locomotion")
                && !animator.IsInTransition(0) && !Sitting && !Dancing && !eating && animator.GetBool(GroundedId);
            idleBlend = Mathf.MoveTowards(idleBlend, calm ? 1 : 0, Time.deltaTime * 3);
            if (idleBlend < 0.001f) return;
            if (!idleChest) idleChest = animator.GetBoneTransform(HumanBodyBones.Chest);
            if (!idleHead) idleHead = animator.GetBoneTransform(HumanBodyBones.Head);
            float t = Time.time + idlePhase;
            if (idleChest)
            {
                chestClean = idleChest.localRotation;
                chestWritten = chestClean * Quaternion.Euler(Mathf.Sin(t * 1.7f) * 1.35f * idleBlend, 0, Mathf.Sin(t * 0.7f) * 0.7f * idleBlend);
                idleChest.localRotation = chestWritten;
            }
            if (idleHead && lookBlend < 0.05f)
            {
                headClean = idleHead.localRotation;
                headWritten = headClean * Quaternion.Euler(Mathf.Sin(t * 0.9f) * 1.3f * idleBlend, Mathf.Sin(t * 0.42f) * 4f * idleBlend, Mathf.Sin(t * 0.63f) * 1.2f * idleBlend);
                idleHead.localRotation = headWritten;
            }
            idleWritten = true;
        }

        // ------------------------------------------------------------ seats
        Transform seatPoint; float seatTop, seatFront = -1, seatBack = -1, seatRetry; bool groundSeat, seatKnown; int seatTries;
        Transform hips; Vector3 rawHips, writtenHips, seatOffset; bool hipsKnown, settleNow; float thigh;
        /// <summary>Put the body straight onto its seat (or back on its feet) next frame instead of easing there: for a
        /// cut, where the slide would only show as the body sinking into place.</summary>
        public void Settle() => settleNow = true;
        // The sitting pose measured on the baked storybook bodies, in units of humanScale (Oct 2026): the hip bone rides
        // this far above the underside of the thighs, the seat of the trousers reaches this far behind it, and the calves
        // are this thick behind the knee. The old 0.1 lift left the thighs 4-5 cm inside every cushion.
        const float SitDrop = 0.18f, SitButt = 0.32f, SitCalf = 0.12f;

        /// <summary>Hip joint to knee: the length of the thigh lying along the seat.</summary>
        float Thigh
        {
            get
            {
                if (thigh > 0) return thigh;
                var a = animator.GetBoneTransform(HumanBodyBones.LeftUpperLeg); var b = animator.GetBoneTransform(HumanBodyBones.LeftLowerLeg);
                return thigh = a && b ? Vector3.Distance(a.position, b.position) : 0.36f * Scale;
            }
        }

        /// <summary>The surface, front edge and backrest of the seat we were sat on, from its interactable. An online
        /// friend's copy sits on its own transform and may still be gliding there, so it keeps looking for a few seconds.</summary>
        void LookUpSeat()
        {
            seatRetry = Time.time + 0.3f;
            if (++seatTries > 12) { seatKnown = true; return; }
            var it = SidSeats.Find(seatPoint); if (!it) return;
            seatKnown = true;
            var d = it.seat.position - seatPoint.position;
            float along = Vector3.Dot(d, Vector3.ProjectOnPlane(seatPoint.forward, Vector3.up).normalized);
            seatTop = it.seatTop + d.y;
            seatFront = it.seatFront > 0 ? it.seatFront + along : -1;
            seatBack = it.seatBack > 0 ? it.seatBack - along : -1;
        }

        void LateUpdate()
        {
            if (!animator || !animator.isHuman) return;
            if (!hips) { hips = animator.GetBoneTransform(HumanBodyBones.Hips); if (!hips) return; }
            // the animator rewrites the hips every frame it runs; when it is culled it doesn't, so keep the clean pose apart
            if (!hipsKnown || hips.localPosition != writtenHips) rawHips = hips.localPosition;
            hipsKnown = true;
            Vector3 want = Vector3.up * (npc ? NpcHeight() : standingHeightOffset);
            if (seatPoint && Sitting)
            {
                if (!seatKnown && Time.time >= seatRetry) LookUpSeat();
                var raw = hips.parent ? hips.parent.TransformPoint(rawHips) : rawHips;
                var fwd = Vector3.ProjectOnPlane(seatPoint.forward, Vector3.up); if (fwd.sqrMagnitude < 0.01f) fwd = transform.forward; fwd.Normalize();
                float s = Scale;
                // the thighs rest on the seat surface (on the grass, pressed into it a little)
                float y = seatPoint.position.y + seatTop + (groundSeat ? SitDrop * s - 0.01f : SitDrop * s);
                float at = groundSeat ? -0.05f : -0.07f;
                if (!groundSeat && seatFront > 0)
                {
                    // knees just past the front edge so the lower legs hang clear of it, the seat of the trousers clear
                    // of the backrest, and never so far forward that the hips leave the seat
                    at = seatFront + SitCalf * s + 0.02f - Thigh;
                    if (seatBack > 0) at = Mathf.Max(at, SitButt * s - seatBack);
                    at = Mathf.Min(at, seatFront - 0.05f);
                }
                var h = seatPoint.position + fwd * at;
                float along = Mathf.Clamp(Vector3.Dot(h - raw, fwd), -0.45f, 0.45f);
                want = Vector3.up * (y - raw.y) + fwd * along;
            }
            seatOffset = settleNow ? want : Vector3.MoveTowards(seatOffset, want, Time.deltaTime * 2.2f);
            settleNow = false;
            if (seatOffset.sqrMagnitude > 1e-7f)
            {
                var basePos = hips.parent ? hips.parent.TransformPoint(rawHips) : rawHips;
                hips.position = basePos + seatOffset;
            }
            else hips.localPosition = rawHips;
            writtenHips = hips.localPosition;
            IdleLife();
            if (food) food.SetActive(eating);
            if (umbrella && umbrella.activeSelf)
            {
                // held up over the head, a little tilted back, following the head's bob
                var head = animator.GetBoneTransform(HumanBodyBones.Head);
                var top = head ? head.position : transform.position + Vector3.up * 1.2f;
                float ease = Mathf.SmoothStep(0, 1, umbrellaBlend);
                umbrella.transform.position = top + Vector3.up * (0.36f + 0.06f * ease) - transform.forward * 0.04f + transform.right * -0.05f;
                umbrella.transform.rotation = Quaternion.LookRotation(transform.forward) * Quaternion.Euler(-9, 0, 4);
                umbrella.transform.localScale = new Vector3(ease, Mathf.Lerp(0.3f, 1, ease), ease);
            }
            if (rod && rod.activeSelf) { RodPose(out var rp, out var rr); rod.transform.SetPositionAndRotation(rp, rr); }
            ShakeReach();
        }

        void OnAnimatorIK(int layer)
        {
            if (!animator) return;
            // sitting on the grass: legs stretched out in front instead of dangling through the ground
            if (groundSeat && seatPoint && Sitting)
            {
                var fwd = Vector3.ProjectOnPlane(seatPoint.forward, Vector3.up).normalized; var right = Vector3.Cross(Vector3.up, fwd);
                float s = Scale;
                foreach (var (goal, side) in new[] { (AvatarIKGoal.LeftFoot, -1f), (AvatarIKGoal.RightFoot, 1f) })
                {
                    var p = seatPoint.position + fwd * 0.5f * s + right * side * 0.11f * s + Vector3.up * 0.05f * s - seatOffset;
                    animator.SetIKPositionWeight(goal, 1); animator.SetIKPosition(goal, p);
                    animator.SetIKRotationWeight(goal, 0.6f); animator.SetIKRotation(goal, Quaternion.LookRotation(Vector3.up, -fwd));
                }
                // hands rest on the grass a little behind the hips
                foreach (var (goal, side) in new[] { (AvatarIKGoal.LeftHand, -1f), (AvatarIKGoal.RightHand, 1f) })
                {
                    if (eating && goal == AvatarIKGoal.RightHand) continue;
                    var p = seatPoint.position - fwd * 0.14f * s + right * side * 0.24f * s + Vector3.up * 0.04f - seatOffset;
                    animator.SetIKPositionWeight(goal, 0.75f); animator.SetIKPosition(goal, p);
                }
                footGoalsSet = true;
                foreach (var f in footLocks) { f.locked = f.set = false; f.w = 0; f.shift = Vector3.zero; }
            }
            else
            {
                // an NPC keeps its state's own foot IK (the NPC controller plants the feet); only the goals a grass sit
                // set are cleared, once
                if (!npc || footGoalsSet)
                {
                    animator.SetIKPositionWeight(AvatarIKGoal.LeftFoot, 0); animator.SetIKPositionWeight(AvatarIKGoal.RightFoot, 0);
                    animator.SetIKRotationWeight(AvatarIKGoal.LeftFoot, 0); animator.SetIKRotationWeight(AvatarIKGoal.RightFoot, 0);
                    footGoalsSet = false;
                }
                animator.SetIKPositionWeight(AvatarIKGoal.LeftHand, 0);
                if (!eating) animator.SetIKPositionWeight(AvatarIKGoal.RightHand, 0);
                if (npc && layer == 0) NpcFootLock();
            }
            // holding the umbrella: the left hand grips the shaft below the canopy
            if (umbrella && umbrella.activeSelf && !(groundSeat && seatPoint && Sitting))
            {
                var grip = umbrella.transform.position - Vector3.up * 0.5f + transform.forward * 0.06f;
                animator.SetIKPositionWeight(AvatarIKGoal.LeftHand, Mathf.SmoothStep(0, 1, umbrellaBlend));
                animator.SetIKPosition(AvatarIKGoal.LeftHand, grip);
            }
            // holding the fishing rod: both hands on the handle, the right one at the butt behind the reel, the left one
            // ahead of it (the rod is placed from the body, so the hands go to it and never through it)
            if (rodBlend > 0.001f && rod)
            {
                RodPose(out var rp, out var rr);
                float w = Mathf.SmoothStep(0, 1, rodBlend);
                animator.SetIKPositionWeight(AvatarIKGoal.RightHand, w); animator.SetIKPosition(AvatarIKGoal.RightHand, rp + rr * RodRightGrip);
                animator.SetIKPositionWeight(AvatarIKGoal.LeftHand, w); animator.SetIKPosition(AvatarIKGoal.LeftHand, rp + rr * RodLeftGrip());
                animator.SetIKRotationWeight(AvatarIKGoal.RightHand, w * .6f); animator.SetIKRotation(AvatarIKGoal.RightHand, rr * Quaternion.Euler(0, 0, -90));
                animator.SetIKRotationWeight(AvatarIKGoal.LeftHand, w * .6f); animator.SetIKRotation(AvatarIKGoal.LeftHand, rr * Quaternion.Euler(0, 0, 90));
            }
            else { animator.SetIKRotationWeight(AvatarIKGoal.RightHand, 0); animator.SetIKRotationWeight(AvatarIKGoal.LeftHand, 0); }
            // a bite now and then: bring the snack up to the mouth
            if (eating)
            {
                var head = animator.GetBoneTransform(HumanBodyBones.Head);
                float cycle = eatClock % 4.5f;
                float w = cycle < 1.4f ? Mathf.Sin(cycle / 1.4f * Mathf.PI) : 0;
                if (head)
                {
                    var p = head.position + transform.forward * 0.16f * Scale - Vector3.up * 0.06f * Scale + transform.right * 0.03f;
                    animator.SetIKPositionWeight(AvatarIKGoal.RightHand, w * 0.9f); animator.SetIKPosition(AvatarIKGoal.RightHand, p);
                }
            }
            // don't twist backwards (see Update)
            float weight = lookBlend * (1 - lookAway);
            if (weight <= 0.001f || !lookTarget) { animator.SetLookAtWeight(0); return; }
            animator.SetLookAtWeight(weight, 0.25f, 0.9f, 1f, 0.6f);
            animator.SetLookAtPosition(lookAway > 0 ? lookAt : lookTarget.position);
        }

        // ------------------------------------------------------------ NPC foot locking
        // The closed-loop stride (SidNpcMotor) gets the cycle rate close, but what's left still showed as a planted foot
        // creeping forward. While walking straight on, a foot that lands (ball of the foot within ~1 cm of the ground) is
        // pinned where it landed until it lifts: its IK goal is shifted so the ball stays on that spot, the ankle and
        // rotation keep rolling as animated (heel-off), and the shift blends in and out so the knee never pops.
        /// <summary>Set every frame by <see cref="SidNpcMotor"/>: walking straight on at pace (not turning, braking or
        /// stopping), so a planted foot may be pinned.</summary>
        [System.NonSerialized] public bool npcFootLock;
        const float LockBlend = 0.08f, LockContact = 0.01f, LockMaxShift = 0.2f;
        class FootLock { public Vector3 ballLocal, pin, shift; public float w; public bool locked, set; }
        readonly FootLock[] footLocks = { new FootLock(), new FootLock() };
        readonly Vector3[] lockPos = new Vector3[2], lockBall = new Vector3[2];
        bool lockBallKnown; float lockGroundY = float.MaxValue;
        /// <summary>The ground shift the foot lock applies to the left (0) / right (1) foot this frame (SidNpcMotor takes
        /// it off to learn the stride the animation itself makes).</summary>
        public Vector3 FootLockShift(int foot) { var f = footLocks[foot]; return f.shift * f.w; }

        void NpcFootLock()
        {
            float dt = Time.deltaTime;
            bool feetState = animator.GetCurrentAnimatorStateInfo(0).tagHash == NpcFeetId;
            bool inTransition = animator.IsInTransition(0);
            // the ball of the foot in the IK goal's frame, taken once standing with the feet flat (as SidNpcMotor does)
            if (!lockBallKnown && npcAnkle > 0.01f && feetState && !inTransition && speedSmoothed < 0.02f && !Sitting)
            {
                float h = npcAnkle; var down = transform.forward * 1.3f * h - Vector3.up * h;
                footLocks[0].ballLocal = Quaternion.Inverse(animator.GetIKRotation(AvatarIKGoal.LeftFoot)) * down;
                footLocks[1].ballLocal = Quaternion.Inverse(animator.GetIKRotation(AvatarIKGoal.RightFoot)) * down;
                lockBallKnown = true;
            }
            var pos = lockPos; var ball = lockBall;
            for (int i = 0; i < 2; i++)
            {
                var goal = i == 0 ? AvatarIKGoal.LeftFoot : AvatarIKGoal.RightFoot;
                pos[i] = animator.GetIKPosition(goal);
                ball[i] = lockBallKnown ? pos[i] + animator.GetIKRotation(goal) * footLocks[i].ballLocal : pos[i];
            }
            // the ground: the lowest ball height seen recently (decaying upwards, so slopes and steps don't pin it)
            lockGroundY = Mathf.Min(lockGroundY + dt * 0.05f, Mathf.Min(ball[0].y, ball[1].y));
            bool allow = npcFootLock && lockBallKnown && feetState && !inTransition && !Sitting;
            for (int i = 0; i < 2; i++)
            {
                var f = footLocks[i]; var goal = i == 0 ? AvatarIKGoal.LeftFoot : AvatarIKGoal.RightFoot;
                bool planted = ball[i].y < lockGroundY + LockContact;
                if (allow && planted && !f.locked) { f.locked = true; f.pin = ball[i]; f.shift = Vector3.zero; }   // landed
                else if (f.locked && (!allow || !planted)) f.locked = false;                                       // lift-off, a turn, stopping
                if (f.locked)
                {
                    var s = f.pin - ball[i]; s.y = 0;
                    // a body warped or pushed a long way: let go rather than stretch the leg after the old spot
                    if (s.magnitude > LockMaxShift * Scale) { f.locked = false; f.w = 0; f.shift = Vector3.zero; }
                    else f.shift = s;
                }
                // (unlocked, the last shift fades out with the weight)
                f.w = Mathf.MoveTowards(f.w, f.locked ? 1 : 0, dt / LockBlend);
                if (f.w > 0)
                {
                    animator.SetIKPositionWeight(goal, 1);
                    animator.SetIKPosition(goal, pos[i] + f.shift * f.w);
                    f.set = true;
                }
                else if (f.set)
                {
                    // hand the foot back to its state: the feet-grounded states keep their own foot IK, the others none
                    animator.SetIKPositionWeight(goal, feetState ? 1 : 0);
                    animator.SetIKPosition(goal, pos[i]);
                    f.shift = Vector3.zero; f.set = false;
                }
            }
        }

        // ------------------------------------------------------------ snacks
        bool eating; float eatClock; GameObject food;
        static Material[] foodMats;
        public bool Eating => eating;
        /// <summary>Hold a little snack (ice cream, sandwich or an apple) and take a bite every few seconds.</summary>
        public void Eat(bool on, int kind = -1)
        {
            eating = on; eatClock = 0;
            if (!on) { if (food) food.SetActive(false); return; }
            if (food) Destroy(food);
            var hand = animator ? animator.GetBoneTransform(HumanBodyBones.RightHand) : null;
            if (!hand) { eating = false; return; }
            if (foodMats == null)
            {
                var sh = Shader.Find("Sidney/Toy") ?? Shader.Find("Standard");
                Material M(Color c) { var m = new Material(sh); m.color = c; if (m.HasProperty("_Rim")) m.SetFloat("_Rim", 0.15f); return m; }
                foodMats = new[] { M(new Color(0.85f, 0.62f, 0.36f)), M(new Color(1f, 0.78f, 0.86f)), M(new Color(0.98f, 0.95f, 0.85f)), M(new Color(0.55f, 0.8f, 0.4f)), M(new Color(0.88f, 0.3f, 0.28f)), M(new Color(0.96f, 0.85f, 0.55f)) };
            }
            if (kind < 0) kind = Random.Range(0, 3);
            food = new GameObject("Snack");
            food.transform.SetParent(hand, false);
            food.transform.localPosition = Vector3.zero; food.transform.localRotation = Quaternion.identity;
            var inv = hand.lossyScale.x > 1e-4f ? 1f / hand.lossyScale.x : 1f;
            food.transform.localScale = Vector3.one * inv;
            GameObject Part(PrimitiveType t, Vector3 pos, Vector3 size, Material m)
            {
                var g = GameObject.CreatePrimitive(t); Destroy(g.GetComponent<Collider>());
                g.transform.SetParent(food.transform, false); g.transform.localPosition = pos; g.transform.localScale = size;
                var r = g.GetComponent<Renderer>(); r.sharedMaterial = m; r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                return g;
            }
            float s = 0.06f * Scale;
            var off = new Vector3(0, 0.02f, 0.03f);
            switch (kind)
            {
                case 0: // ice cream cone
                    Part(PrimitiveType.Cylinder, off + Vector3.up * s * 0.2f, new Vector3(s * 0.7f, s * 0.9f, s * 0.7f), foodMats[0]);
                    Part(PrimitiveType.Sphere, off + Vector3.up * s * 1.3f, Vector3.one * s * 1.05f, foodMats[1]);
                    break;
                case 1: // sandwich
                    Part(PrimitiveType.Cube, off, new Vector3(s * 1.6f, s * 0.35f, s * 1.3f), foodMats[5]);
                    Part(PrimitiveType.Cube, off + Vector3.up * s * 0.3f, new Vector3(s * 1.7f, s * 0.18f, s * 1.4f), foodMats[3]);
                    Part(PrimitiveType.Cube, off + Vector3.up * s * 0.55f, new Vector3(s * 1.6f, s * 0.35f, s * 1.3f), foodMats[5]);
                    break;
                default: // apple
                    Part(PrimitiveType.Sphere, off, Vector3.one * s * 1.25f, foodMats[4]);
                    Part(PrimitiveType.Cylinder, off + Vector3.up * s * 0.7f, new Vector3(s * 0.12f, s * 0.25f, s * 0.12f), foodMats[0]);
                    break;
            }
        }

        // ------------------------------------------------------------ a fishing rod in both hands (SH-070)
        // SidFishing holds it up for the player; a friend's avatar holds it while their Fishing pose flag is set, so
        // everyone at the pier sees who is fishing, which way, and the rod dip at a bite.
        bool rodWanted; float rodBlend; GameObject rod;
        /// <summary>The rod's tip toward the water: 0 held up, 1 dipped (a bite, reeling in).  Set by whoever fishes.</summary>
        public float RodDip { get; set; }
        public bool HoldingRod => rod && rod.activeSelf;
        public void HoldRod(bool on) { rodWanted = on; if (!on) RodDip = 0; }
        /// <summary>Where the line leaves the rod (its tip), in the world.</summary>
        public Vector3 RodTip => rod ? rod.transform.TransformPoint(RodTipLocal) : transform.position + Vector3.up * Scale;
        /// <summary>Where each hand holds the handle right now (checks).</summary>
        public Vector3 RodGripRight { get { RodPose(out var p, out var r); return p + r * RodRightGrip; } }
        public Vector3 RodGripLeft { get { RodPose(out var p, out var r); return p + r * RodLeftGrip(); } }
        // the rod model (Resources/Harbour/rod): butt at its origin, the tip up and forward; the right hand just above the
        // butt, the left one further up the handle, half an arm's length on (so short arms reach it too)
        static readonly Vector3 RodTipLocal = new Vector3(0, 1.25f, .96f), RodRightGrip = new Vector3(0, .05f, .04f);
        static readonly Vector3 RodAxis = new Vector3(0, 1.25f, .96f).normalized;
        Vector3 RodLeftGrip() => RodRightGrip + RodAxis * (.5f * ArmLength());
        float armLength;
        /// <summary>Shoulder to wrist, measured on this body once (0.4 m for a body without arm bones).</summary>
        float ArmLength()
        {
            if (armLength > 0) return armLength;
            var up = animator ? animator.GetBoneTransform(HumanBodyBones.RightUpperArm) : null;
            var low = animator ? animator.GetBoneTransform(HumanBodyBones.RightLowerArm) : null;
            var hand = animator ? animator.GetBoneTransform(HumanBodyBones.RightHand) : null;
            armLength = up && low && hand ? Vector3.Distance(up.position, low.position) + Vector3.Distance(low.position, hand.position) : .4f * Scale;
            return armLength;
        }

        void BuildRod()
        {
            rod = SidHarbourArt.Spawn("rod", transform);
            rod.name = "Fishing rod";
            foreach (var c in rod.GetComponentsInChildren<Collider>()) Destroy(c);
            rod.SetActive(false);
        }

        /// <summary>The rod held in front of the body, the tip out over the water, dipped toward it at a bite.  Placed from
        /// this body's own shoulders and arm length: the right hand's grip a little below and ahead of the chest, so both
        /// hands reach the handle on every character, tall or small.</summary>
        void RodPose(out Vector3 pos, out Quaternion rot)
        {
            float s = Scale;
            var fwd = transform.forward; var right = transform.right;
            float pitch = Mathf.Lerp(6, 30, Mathf.Clamp01(RodDip)) + (1 - Mathf.SmoothStep(0, 1, rodBlend)) * 35;
            rot = Quaternion.LookRotation(fwd) * Quaternion.Euler(pitch, 0, 0);
            var ra = animator ? animator.GetBoneTransform(HumanBodyBones.RightUpperArm) : null;
            var la = animator ? animator.GetBoneTransform(HumanBodyBones.LeftUpperArm) : null;
            Vector3 grip;
            if (ra && la)
            {
                float L = ArmLength();
                // (from the body's root and the shoulders' height, not their swing, so the rod stays steady)
                var chest = transform.position + Vector3.up * (((ra.position + la.position) / 2).y - transform.position.y);
                grip = chest + fwd * (.42f * L) - Vector3.up * (.48f * L) + right * (.14f * L);
            }
            else grip = transform.position + Vector3.up * (.66f * s) + fwd * (.13f * s) + right * (.03f * s) + rot * RodRightGrip;
            pos = grip - rot * RodRightGrip;
        }
        // ------------------------------------------------------------ umbrellas in the rain
        bool umbrellaWanted; float umbrellaBlend; GameObject umbrella; Renderer mainRenderer;
        static Mesh[] umbrellaMeshes; static Material umbrellaMat;
        static readonly string[][] UmbrellaPalettes = {
            new[] { "#F07A6A", "#FFF4E6" }, new[] { "#7FB8F0", "#FFFFFF" }, new[] { "#7FD1B9", "#FFF8EC" }, new[] { "#FFD45E", "#FFFFFF" },
            new[] { "#C3A8F0", "#FFFFFF" }, new[] { "#3F5C7A", "#F4EFE6" }, new[] { "#E95D7A", "#FFE4EC" }, new[] { "#86A673", "#F3EBDD" } };
        bool MainVisible
        {
            get
            {
                if (!mainRenderer) mainRenderer = GetComponentInChildren<SkinnedMeshRenderer>();
                return !mainRenderer || mainRenderer.enabled;
            }
        }
        public bool UmbrellaUp => umbrella && umbrella.activeSelf;
        /// <summary>Open (or fold) an umbrella; it stays folded while dancing or eating.</summary>
        public void Umbrella(bool on) { umbrellaWanted = on; }

        void BuildUmbrella()
        {
            if (umbrellaMeshes == null)
            {
                umbrellaMeshes = new Mesh[UmbrellaPalettes.Length];
                for (int i = 0; i < UmbrellaPalettes.Length; i++) umbrellaMeshes[i] = UmbrellaMesh(Hex(UmbrellaPalettes[i][0]), Hex(UmbrellaPalettes[i][1]));
                var sh = Shader.Find("Sidney/Toy") ?? Shader.Find("Standard");
                umbrellaMat = new Material(sh) { color = Color.white };
                if (umbrellaMat.HasProperty("_Rim")) umbrellaMat.SetFloat("_Rim", 0.2f);
            }
            umbrella = new GameObject("Umbrella");
            umbrella.transform.SetParent(transform, false);
            var k = Mathf.Abs((castId ?? name).GetHashCode() ^ Mathf.RoundToInt(transform.position.x * 13 + transform.position.z * 7)) % umbrellaMeshes.Length;
            umbrella.AddComponent<MeshFilter>().sharedMesh = umbrellaMeshes[k];
            var mr = umbrella.AddComponent<MeshRenderer>(); mr.sharedMaterial = umbrellaMat; mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            umbrella.SetActive(false);
        }

        static Color Hex(string h) { ColorUtility.TryParseHtmlString(h, out var c); return c; }

        /// <summary>An eight-panel umbrella: two-colour domed canopy (both sides), tip, shaft and a J handle.</summary>
        static Mesh UmbrellaMesh(Color a, Color b)
        {
            var v = new System.Collections.Generic.List<Vector3>(); var n = new System.Collections.Generic.List<Vector3>();
            var c = new System.Collections.Generic.List<Color>(); var t = new System.Collections.Generic.List<int>();
            void Tri(Vector3 p0, Vector3 p1, Vector3 p2, Color col)
            {
                var nn = Vector3.Cross(p1 - p0, p2 - p0).normalized;
                for (int side = 0; side < 2; side++)
                {
                    int i = v.Count; v.Add(p0); v.Add(p1); v.Add(p2);
                    var nrm = side == 0 ? nn : -nn; n.Add(nrm); n.Add(nrm); n.Add(nrm);
                    var cc = side == 0 ? col : col * 0.78f; cc.a = 1; c.Add(cc); c.Add(cc); c.Add(cc);
                    if (side == 0) { t.Add(i); t.Add(i + 1); t.Add(i + 2); } else { t.Add(i); t.Add(i + 2); t.Add(i + 1); }
                }
            }
            const int Seg = 32; float R = 0.58f;
            Vector3 Ring(int k, float r, float y) { float ang = k * Mathf.PI * 2 / Seg; return new Vector3(Mathf.Cos(ang) * r, y, Mathf.Sin(ang) * r); }
            var apex = new Vector3(0, 0.2f, 0);
            for (int k = 0; k < Seg; k++)
            {
                var col = (k / (Seg / 8)) % 2 == 0 ? a : b;
                // scalloped rim: each panel dips a touch between ribs
                float sc0 = 1 - 0.06f * Mathf.Sin((k % (Seg / 8)) / (float)(Seg / 8) * Mathf.PI), sc1 = 1 - 0.06f * Mathf.Sin(((k % (Seg / 8)) + 1) / (float)(Seg / 8) * Mathf.PI);
                var m0 = Ring(k, R * 0.55f, 0.15f); var m1 = Ring(k + 1, R * 0.55f, 0.15f);
                var r0 = Ring(k, R * sc0, 0.0f); var r1 = Ring(k + 1, R * sc1, 0.0f);
                Tri(apex, m1, m0, col); Tri(m0, m1, r1, col); Tri(m0, r1, r0, col);
            }
            // tip, shaft and a J handle (simple boxes)
            void Box(Vector3 ctr, Vector3 size, Color col)
            {
                var h = size * 0.5f;
                Vector3[] q = { new Vector3(-h.x, -h.y, -h.z), new Vector3(h.x, -h.y, -h.z), new Vector3(h.x, h.y, -h.z), new Vector3(-h.x, h.y, -h.z), new Vector3(-h.x, -h.y, h.z), new Vector3(h.x, -h.y, h.z), new Vector3(h.x, h.y, h.z), new Vector3(-h.x, h.y, h.z) };
                int[][] f = { new[] { 0, 3, 2, 1 }, new[] { 4, 5, 6, 7 }, new[] { 0, 1, 5, 4 }, new[] { 3, 7, 6, 2 }, new[] { 0, 4, 7, 3 }, new[] { 1, 2, 6, 5 } };
                foreach (var face in f) { Tri(ctr + q[face[0]], ctr + q[face[1]], ctr + q[face[2]], col); Tri(ctr + q[face[0]], ctr + q[face[2]], ctr + q[face[3]], col); }
            }
            var wood = Hex("#8A5A36"); var metal = Hex("#3B3B44");
            Box(new Vector3(0, 0.24f, 0), new Vector3(0.03f, 0.08f, 0.03f), metal);
            Box(new Vector3(0, -0.3f, 0), new Vector3(0.02f, 0.62f, 0.02f), metal);
            Box(new Vector3(0, -0.66f, 0), new Vector3(0.04f, 0.12f, 0.04f), wood);
            Box(new Vector3(0.04f, -0.73f, 0), new Vector3(0.1f, 0.035f, 0.04f), wood);
            Box(new Vector3(0.085f, -0.7f, 0), new Vector3(0.035f, 0.07f, 0.04f), wood);
            var m = new Mesh { name = "Umbrella" };
            m.SetVertices(v); m.SetNormals(n); m.SetColors(c); m.SetTriangles(t, 0); m.RecalculateBounds();
            return m;
        }

        // ------------------------------------------------------------ music notes while dancing
        ParticleSystem notes; bool notesOn;
        static Material noteMat; static bool noteMatTried;
        void Notes(bool on)
        {
            notesOn = on;
            if (on && !notes)
            {
                if (!noteMatTried) { noteMatTried = true; noteMat = Resources.Load<Material>("Fx/M_MusicNotes"); }
                if (!noteMat) return;
                var go = new GameObject("Music notes"); go.transform.SetParent(transform, false); go.transform.localPosition = Vector3.up * 1.15f * Scale;
                notes = go.AddComponent<ParticleSystem>();
                notes.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                var main = notes.main; main.startLifetime = new ParticleSystem.MinMaxCurve(1.6f, 2.4f); main.startSpeed = new ParticleSystem.MinMaxCurve(0.35f, 0.7f);
                main.startSize = new ParticleSystem.MinMaxCurve(0.2f, 0.32f); main.maxParticles = 24; main.simulationSpace = ParticleSystemSimulationSpace.World;
                main.gravityModifier = -0.04f; main.startRotation = new ParticleSystem.MinMaxCurve(-0.35f, 0.35f);
                main.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, 0.55f, 0.65f), new Color(0.45f, 0.7f, 1f)) { mode = ParticleSystemGradientMode.TwoColors };
                var em = notes.emission; em.rateOverTime = 2.6f;
                var shape = notes.shape; shape.shapeType = ParticleSystemShapeType.Sphere; shape.radius = 0.35f;
                var vel = notes.velocityOverLifetime; vel.enabled = true; vel.space = ParticleSystemSimulationSpace.Local;
                vel.x = new ParticleSystem.MinMaxCurve(-0.25f, 0.25f); vel.y = new ParticleSystem.MinMaxCurve(0.2f, 0.4f); vel.z = new ParticleSystem.MinMaxCurve(-0.25f, 0.25f);
                var col = notes.colorOverLifetime; col.enabled = true;
                var g = new Gradient(); g.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(Color.white, 1) },
                    new[] { new GradientAlphaKey(0, 0), new GradientAlphaKey(1, 0.15f), new GradientAlphaKey(1, 0.7f), new GradientAlphaKey(0, 1) });
                col.color = g;
                var sz = notes.sizeOverLifetime; sz.enabled = true; sz.size = new ParticleSystem.MinMaxCurve(1, AnimationCurve.EaseInOut(0, 0.6f, 0.3f, 1f));
                var r = go.GetComponent<ParticleSystemRenderer>(); r.sharedMaterial = noteMat; r.renderMode = ParticleSystemRenderMode.Billboard;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; r.receiveShadows = false;
            }
            if (!notes) return;
            if (on) { if (!notes.isPlaying) notes.Play(); }
            else notes.Stop(true, ParticleSystemStopBehavior.StopEmitting);
        }

        /// <summary>Recolour a material slot at runtime (player customisation).</summary>
        public void Tint(string materialPrefix, Color c, string prop = "_Color")
        {
            foreach (var r in GetComponentsInChildren<Renderer>())
            {
                if (r is ParticleSystemRenderer || r.name == "Umbrella" || r.name == "Snack") continue;
                var mats = r.materials;
                for (int i = 0; i < mats.Length; i++)
                    if (mats[i] && mats[i].name.StartsWith(materialPrefix)) mats[i].SetColor(prop, c);
                r.materials = mats;
            }
        }
    }
}
