using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.AI;

namespace SidneyHarbor.Game
{
    /// <summary>How a neighbour or townsperson moves its body (Update 2.0). Added at runtime by <see cref="SidNPC"/> and
    /// <see cref="SidWalker"/>, which keep deciding where to go; this decides how:
    /// · speed the stride can carry (the body's measured walk x a personal cadence of 1.3-1.55, so ~0.5-0.65 m/s), with
    ///   the blend and cycle rate smoothed (they used to follow the raw agent speed every frame, jittering in crowds);
    ///   out of sight and far away the old brisk errand pace, so schedules still get people across town;
    /// · the agent no longer turns the body: the body turns at a capped rate and the agent waits while it does, and a
    ///   big turn from standing steps round on the spot (TurnL/TurnR) instead of spinning on planted feet;
    /// · braking on the remaining distance, a tidy Stop step timed to the walk cycle, a Start step from standing;
    ///   stand-still requests (<see cref="hold"/>) brake instead of the old instant isStopped;
    /// · facing someone: the head turns first (the callers' look-at), the body follows a beat later;
    /// · avoidance quality and priority by distance to the player and by state;
    /// · near the player, a ground probe lifts or lowers the hips onto the real ground where the navmesh differs.
    /// Diagnostics (<see cref="metrics"/>, <see cref="Report"/>) measure foot slide, hand-to-body clearance and ground
    /// offset for the automated test.</summary>
    [DefaultExecutionOrder(50)]
    public class SidNpcMotor : MonoBehaviour
    {
        public static readonly List<SidNpcMotor> All = new List<SidNpcMotor>();
        /// <summary>Normalised times of Walk_Loop where the swinging foot passes the planted one (right swinging, left
        /// swinging; from the planted-foot trace in Reports/Sidney/QualityPass/stride-diagnose.txt). The Stop step is built
        /// from the first and mirrored for the second; SidneyNpcAnimation re-measures them and warns if they drift.</summary>
        public const float PassA = 0.27f, PassB = 0.77f;
        const float HeadLead = 0.3f, StartTurn = 60f, FaceTurn = 25f, TurnDone = 10f, TurnInPlaceRate = 150f, MoveTurnRate = 150f,
            StandTurnRate = 50f, TurnCadence = 1.2f, BrakeDecel = 1.4f;
        static readonly int TurnId = Animator.StringToHash("Turn"), StopId = Animator.StringToHash("Stop"), StopMirrorId = Animator.StringToHash("StopMirror"),
            StartId = Animator.StringToHash("Start"), LocomotionId = Animator.StringToHash("Locomotion");
        static readonly int GroundMask = ~((1 << 2) | (1 << 4) | (1 << SidPerf.DetailLayer));

        public SidCharacter body;
        public NavMeshAgent agent;
        /// <summary>This body's walk / jog ground speed at normal playback (from SidNPC / SidWalker).</summary>
        public float walkSpeed, jogSpeed;
        public bool jogger;
        /// <summary>Pace when nobody can see the feet (far from the player and off screen).</summary>
        public float errandSpeed = 1.25f;
        /// <summary>Stand still (talking, waving, a pause): the body brakes to a halt, then the agent is pinned.</summary>
        [System.NonSerialized] public bool hold;

        public bool TurningInPlace => turnDir != 0;
        /// <summary>Speed this person walks at where you can see them.</summary>
        public float Cruise => cruise;
        internal bool WaitingAtKerb { get; private set; }
        float nextClearance, stalledOnRoad, crossingTime;
        Vector3 crossingPosition;
        NavMeshPath clearancePath;

        bool ready, hasTurn, hasStop, hasStart, errand, faceWanted, faceHad, stopArmed, startFired;
        Behaviour owner;
        RuntimeAnimatorController knownController;
        Renderer[] renderers;
        float cadence, cruise, param, rate = 1, faceYaw, faceSince, lastFaceYaw, nextSlow, groundTarget, stillFor, walkedAt, triggerAt, cruiseFor = -1;
        int turnDir, seed;

        void OnEnable() { All.Add(this); }
        void OnDisable()
        {
            All.Remove(this);
            if (body && body.animator) body.animator.speed = 1;
            if (body) body.npcFootLock = false;
            turnDir = 0;
        }

        /// <summary>Called by the owner (SidNPC / SidWalker) once its stride numbers and errand pace are known (safe to
        /// call again). While the owner is disabled (an audit or cutscene posing the body by hand) the motor keeps off it.</summary>
        public void Configure(Behaviour by, SidCharacter b, NavMeshAgent a, float walk, float jog, bool isJogger, float errand)
        {
            owner = by; body = b; agent = a; walkSpeed = walk; jogSpeed = jog; jogger = isJogger; errandSpeed = errand;
            seed = Mathf.Abs(name.GetHashCode() ^ Mathf.RoundToInt(transform.position.x * 37 + transform.position.z * 11));
            // a personal cadence, so a street of townsfolk doesn't march in step
            cadence = jogger ? 0.95f + (seed % 16) / 100f : 1.3f + (seed % 26) / 100f;
            UpdateCruise();
            if (agent) agent.updateRotation = false;
            renderers = GetComponentsInChildren<Renderer>();
            nextSlow = Time.time + (seed % 50) / 100f;
            ready = true;
        }

        void UpdateCruise()
        {
            cruiseFor = walkSpeed;
            cruise = jogger ? (jogSpeed > 0.3f ? jogSpeed * cadence : errandSpeed) : walkSpeed > 0.05f ? walkSpeed * cadence : errandSpeed;
        }

        /// <summary>Face a point this frame (call every frame while wanted). The body follows the head a beat later,
        /// stepping round if it is a big turn.</summary>
        public void Face(Vector3 point)
        {
            var d = point - transform.position; d.y = 0;
            if (d.sqrMagnitude > 0.0025f) FaceYaw(Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg);
        }
        public void FaceYaw(float yaw) { faceYaw = yaw; faceWanted = true; }

        void Inspect(Animator a)
        {
            knownController = a.runtimeAnimatorController;
            hasTurn = hasStop = hasStart = false;
            if (!knownController) return;
            bool mirror = false;
            foreach (var p in a.parameters)
            {
                if (p.nameHash == TurnId) hasTurn = true;
                else if (p.nameHash == StopId) hasStop = true;
                else if (p.nameHash == StopMirrorId) mirror = true;
                else if (p.nameHash == StartId) hasStart = true;
            }
            hasStop &= mirror;
        }

        // A partial path or a change of plans can leave an agent on the stripes.
        // Check both pavements for a complete route. Measure real displacement
        // because avoidance can report velocity while a walker is pinned in place.
        void ClearCrosswalk(Vector3 pos, Vector3 heading, float dt)
        {
            crossingTime += dt;
            if ((pos - crossingPosition).sqrMagnitude > .25f * .25f)
            {
                crossingPosition = pos;
                stalledOnRoad = 0;
            }
            stalledOnRoad += dt;
            // A walker shuffling back and forth in a crowd never counts as
            // stationary. Bound the wait even then, allowing a full Beacon crossing.
            bool pinned = stalledOnRoad > 4f || crossingTime > 11f;
            if (Time.time < nextClearance) return;
            bool moving = stalledOnRoad < 1.5f && agent.hasPath && agent.remainingDistance > agent.stoppingDistance + .75f;
            if (!pinned && (agent.pathPending || moving)) return;
            nextClearance = Time.time + .5f;
            var filter = new NavMeshQueryFilter { agentTypeID = agent.agentTypeID, areaMask = agent.areaMask };
            for (int side = 0; side < 2; side++)
            {
                if (!SidSignal.CrosswalkExit(pos, heading.normalized, out var pavement, side == 1)) return;
                if (pinned) pavement = SidVehiclePlacement.KeepOutsideCars(SidVehiclePlacement.KeepOutsidePeople(pavement));
                if (!NavMesh.SamplePosition(pavement, out var hit, 1.5f, filter) || SidSignal.OnCrosswalk(hit.position)) continue;
                if (pinned)
                {
                    if (SidVehiclePlacement.KeepOutsideCars(hit.position) != hit.position ||
                        SidVehiclePlacement.KeepOutsidePeople(hit.position) != hit.position || !agent.Warp(hit.position)) continue;
                    agent.ResetPath();
                    return;
                }
                clearancePath ??= new NavMeshPath();
                if (agent.CalculatePath(hit.position, clearancePath) && clearancePath.status == NavMeshPathStatus.PathComplete &&
                    agent.SetPath(clearancePath)) return;
            }
        }

        void Update()
        {
            float dt = Time.deltaTime;
            if (body) body.npcFootLock = false;     // set again below while walking straight on
            if (!ready || !body || dt <= 0 || (owner && !owner.enabled)) return;
            if (walkSpeed != cruiseFor) UpdateCruise();    // the owner's stride numbers (an audit may zero them for the old gait)
            var a = body.animator;
            // (an animator that is not initialised yet lists no parameters: wait for it)
            if (a && a.isInitialized && a.runtimeAnimatorController != knownController) Inspect(a);
            bool driving = agent && agent.enabled && agent.isOnNavMesh;
            bool wantFace = faceWanted; faceWanted = false;
            if (!driving)
            {
                // seated, in a shop, knocked over or not placed yet: the cycle rate goes straight back to normal
                param = 0; rate = 1; turnDir = 0; faceHad = false;
                body.Move(0);
                if (a) { a.speed = 1; if (hasTurn) a.SetFloat(TurnId, 0); }
                groundTarget = 0;
                return;
            }
            var pos = transform.position;
            var pl = SidPlayer.I;
            bool waiting = false, crossing = false;
            if (Mathf.Abs(pos.y) < 5)
            {
                var safe = SidVehiclePlacement.KeepOutsideCars(pos);
                if (pl && !pl.InVehicle && !pl.RidingIn && !pl.InInterior)
                {
                    var d = safe - pl.transform.position;
                    if (Mathf.Abs(d.y) < 1.25f && d.sqrMagnitude < .68f*.68f)
                    {
                        d.y = 0;
                        safe += (d.sqrMagnitude < .0001f ? transform.right : d.normalized) * (.68f - d.magnitude);
                        safe = SidVehiclePlacement.KeepOutsideCars(safe);
                    }
                }
                var correction = safe - pos;
                if (correction.sqrMagnitude > .000001f)
                {
                    // Tangential movement helps a walker round the corner of a parked car.
                    var side = Vector3.Cross(Vector3.up, correction.normalized);
                    var along = Vector3.Dot(agent.steeringTarget - pos, side);
                    if (agent.hasPath && !hold) correction += side * Mathf.Sign(along) * dt * .85f;
                    agent.Move(correction);
                }
                var heading = agent.hasPath ? agent.steeringTarget - pos : transform.forward;
                waiting = SidSignal.WaitAtKerb(pos, heading, out crossing) && agent.hasPath;
                if (crossing && SidSignal.OnCrosswalk(pos)) ClearCrosswalk(pos, heading, dt);
                else stalledOnRoad = crossingTime = 0;
                if (waiting && !agent.isStopped) agent.isStopped = true;
            }
            WaitingAtKerb = waiting;
            float d2 = pl ? (pl.transform.position - pos).sqrMagnitude : 0;
            if (Time.time > nextSlow) SlowChecks(d2);

            var vel = agent.velocity; vel.y = 0;
            float v = vel.magnitude;
            bool route = agent.hasPath && !agent.pathPending && agent.remainingDistance > agent.stoppingDistance + 0.03f;
            // on the way somewhere: face where the feet go (or, setting off, the next corner); a nudge from a passer-by
            // while standing doesn't turn anyone round
            Vector3 want = Vector3.zero;
            bool stop = hold && !crossing;
            if (!stop && route) { want = v > 0.12f ? vel : agent.steeringTarget - pos; want.y = 0; }

            // ------------------------------------------------------------ heading
            float yaw = transform.eulerAngles.y, target = yaw; bool steer = false, facing = false;
            if (want.sqrMagnitude > 1e-4f) { target = Mathf.Atan2(want.x, want.z) * Mathf.Rad2Deg; steer = true; }
            else if (wantFace)
            {
                // head first (the callers' look-at turns it), then the body; a new or much changed target restarts the beat
                if (!faceHad || Mathf.Abs(Mathf.DeltaAngle(lastFaceYaw, faceYaw)) > 30) faceSince = Time.time;
                lastFaceYaw = faceYaw;
                if (Time.time - faceSince > HeadLead) { target = faceYaw; steer = facing = true; }
            }
            faceHad = wantFace;
            float diff = Mathf.DeltaAngle(yaw, target);
            if (turnDir != 0) { if (!steer || Mathf.Abs(diff) < TurnDone || v > 0.3f * cruise) turnDir = 0; }
            else if (steer && v < 0.25f * cruise && Mathf.Abs(diff) > (facing ? FaceTurn : StartTurn)) turnDir = diff > 0 ? 1 : -1;
            if (steer)
            {
                float cap = turnDir != 0 ? TurnInPlaceRate : Mathf.Lerp(StandTurnRate, MoveTurnRate, Mathf.Clamp01(v / Mathf.Max(0.1f, cruise)));
                float step = Mathf.Sign(diff) * Mathf.Min(Mathf.Abs(diff) * (1 - Mathf.Exp(-8 * dt)), cap * dt);
                if (Mathf.Abs(step) > 1e-4f) transform.rotation = Quaternion.Euler(0, yaw + step, 0);
            }

            // ------------------------------------------------------------ speed: cruise, braking, waiting for the body to turn
            float top = errand ? errandSpeed : cruise;
            if (crossing) top = Mathf.Max(top, 1.35f);
            float speedWanted = 0;
            if (!stop && route)
            {
                float brake = Mathf.Sqrt(2 * BrakeDecel * Mathf.Max(0, agent.remainingDistance - agent.stoppingDistance)) + 0.08f;
                float align = Mathf.Clamp01((Mathf.Cos(Mathf.Abs(diff) * Mathf.Deg2Rad) - 0.26f) / 0.74f);   // nothing beyond ~75 degrees off
                speedWanted = turnDir != 0 ? 0 : Mathf.Min(top, brake) * align;
            }
            if (Mathf.Abs(agent.speed - speedWanted) > 0.01f) agent.speed = speedWanted;
            if (stop || waiting) { if (v < 0.04f && !agent.isStopped) agent.isStopped = true; }
            else if (agent.isStopped) agent.isStopped = false;

            // ------------------------------------------------------------ gait
            SidStride.Solve(v, StrideWalk, StrideJog, out float p, out float r);
            if (turnDir != 0) r = TurnCadence;
            param = Mathf.Lerp(param, p, 1 - Mathf.Exp(-7 * dt));
            rate = Mathf.Lerp(rate, r, 1 - Mathf.Exp(-5 * dt));
            body.Move(param);
            if (!a) return;
            a.speed = walkSpeed > 0.05f ? Mathf.Clamp(rate, 0.6f, 2.4f) : 1;
            if (hasTurn) a.SetFloat(TurnId, turnDir);
            Steps(a, v, speedWanted, diff, dt);
            // planted feet are pinned where they land (SidCharacter) while walking straight on at pace; let go for a turn,
            // braking and stopping, and out of sight at the errand pace
            body.npcFootLock = body.npc && turnDir == 0 && !errand && !hold && Mathf.Abs(diff) < 20 && v > 0.15f && speedWanted > 0.3f * cruise;
        }

        /// <summary>Start and Stop steps, timed to the walk cycle so neither pops.</summary>
        void Steps(Animator a, float v, float speedWanted, float diff, float dt)
        {
            if (triggerAt > 0 && Time.time - triggerAt > 0.2f)
            {
                // not taken (mid-transition, or another state): drop it rather than fire an old step later
                if (hasStop) a.ResetTrigger(StopId);
                if (hasStart) a.ResetTrigger(StartId);
                triggerAt = 0;
            }
            // armed by real walking only, so the Stop step can't fire again as the blend settles back to standing after it
            if (param > 0.8f && v > 0.5f * cruise) { walkedAt = Time.time; stopArmed = true; }
            stillFor = v < 0.05f && param < 0.1f ? stillFor + dt : 0;
            if (v > 0.3f * cruise) startFired = false;      // walked off: the next set-off from standing steps again (one held back by a crowd doesn't step on the spot)
            if (turnDir != 0 || errand || a.IsInTransition(0)) return;
            var st = a.GetCurrentAnimatorStateInfo(0);
            if (st.shortNameHash != LocomotionId) return;
            if (hasStop && stopArmed && speedWanted < 0.3f * cruise && v < 0.35f * cruise && Time.time - walkedAt < 0.8f)
            {
                float ph = st.normalizedTime - Mathf.Floor(st.normalizedTime);
                bool atA = Mathf.Abs(Mathf.DeltaAngle(ph * 360, PassA * 360)) < 18, atB = Mathf.Abs(Mathf.DeltaAngle(ph * 360, PassB * 360)) < 18;
                if (atA || atB) { a.SetBool(StopMirrorId, atB); a.SetTrigger(StopId); triggerAt = Time.time; stopArmed = false; }
            }
            else if (hasStart && !startFired && stillFor > 0.4f && speedWanted > 0.2f && Mathf.Abs(diff) < 30)
            {
                a.SetTrigger(StartId); triggerAt = Time.time; startFired = true;
            }
        }

        /// <summary>A few times a second: errand pace out of sight, avoidance quality and priority, the ground probe.</summary>
        void SlowChecks(float d2)
        {
            nextSlow = Time.time + 0.25f;
            bool seen = false;
            if (renderers != null) foreach (var r in renderers) if (r && r.isVisible) { seen = true; break; }
            errand = !seen && d2 > 32 * 32;
            var quality = d2 < 15 * 15 ? ObstacleAvoidanceType.MedQualityObstacleAvoidance
                : d2 < 90 * 90 ? ObstacleAvoidanceType.LowQualityObstacleAvoidance : ObstacleAvoidanceType.NoObstacleAvoidance;
            if (agent.obstacleAvoidanceType != quality) agent.obstacleAvoidanceType = quality;
            // Give someone leaving a crossing priority over the crowd at the kerb.
            int priority = crossingTime > 0 ? 10 + seed % 10 : hold || agent.velocity.sqrMagnitude < 0.0025f ? 20 : jogger ? 70 : 40 + seed % 20;
            if (agent.avoidancePriority != priority) agent.avoidancePriority = priority;
            float accel = errand ? 6 : Mathf.Max(1.6f, cruise * 3.5f);
            if (agent.acceleration != accel) agent.acceleration = accel;
            if (body.npc && d2 < 30 * 30)
            {
                var pos = transform.position;
                groundTarget = Physics.Raycast(pos + Vector3.up * 0.5f, Vector3.down, out var hit, 0.9f, GroundMask, QueryTriggerInteraction.Ignore)
                    && Mathf.Abs(hit.point.y - pos.y) < 0.15f ? hit.point.y - pos.y : 0;
            }
            else groundTarget = 0;
        }

        void LateUpdate()
        {
            if (!ready || !body || (owner && !owner.enabled)) return;
            body.groundOffset = Mathf.Lerp(body.groundOffset, groundTarget, 1 - Mathf.Exp(-6 * Time.deltaTime));
            TrackStride();
            if (Sampling) Sample();
        }

        // ------------------------------------------------------------ stride, measured on the walking body
        // The cadence that keeps a planted foot still is (ground speed) / (stride per second of animation). The stride
        // the editor measured (SidneyStride / the NPC installer) differs from what the body really does in play (foot IK,
        // grounding and the controller's blend all shape it): in the Update 2.0 tour the planted foot travelled 0.47 m per
        // second of walk animation against 0.37 calibrated, so every walker's feet slipped backwards ~40% of the way. Each
        // motor now measures its own planted foot while walking on screen and steers the cadence by that.
        Transform footL, footR; Renderer seenBy;
        Vector3 tLastL, tLastR, tLastRoot, tBallL, tBallR; float tMinY = float.MaxValue; bool tHave, tBall;
        float strideScale = 1;       // measured stride / calibrated stride (1 until measured)
        float relSum, expSum;        // planted-foot travel relative to the body, and the travel the calibration predicted (~5 s forgetting)
        /// <summary>Stride per second of walk / jog animation in use (calibration x what the body is seen to do in play).</summary>
        public float StrideWalk => walkSpeed * strideScale;
        public float StrideJog => jogSpeed * strideScale;
        public float StrideScale => strideScale;
        /// <summary>The calibrated stride per second of animation at a locomotion blend value (walk and jog mix linearly).</summary>
        float Expected(float p)
        {
            if (p <= SidStride.WalkParam) return walkSpeed * Mathf.Max(0, p) / SidStride.WalkParam;
            float k = Mathf.Clamp01((p - SidStride.WalkParam) / (SidStride.JogParam - SidStride.WalkParam));
            return Mathf.Lerp(walkSpeed, jogSpeed > walkSpeed ? jogSpeed : walkSpeed, k);
        }
        void TrackStride()
        {
            var a = body.animator;
            if (!a || !a.isHuman || !agent || !agent.enabled) { tHave = false; return; }
            if (!footL) { footL = a.GetBoneTransform(HumanBodyBones.LeftFoot); footR = a.GetBoneTransform(HumanBodyBones.RightFoot); seenBy = body.GetComponentInChildren<SkinnedMeshRenderer>(); }
            if (!footL || !footR) return;
            // off screen the animator skips its bone updates: nothing to learn there
            if (a.cullingMode != AnimatorCullingMode.AlwaysAnimate && seenBy && !seenBy.isVisible) { tHave = false; return; }
            float dt = Time.deltaTime; if (dt <= 0) return;
            Vector3 root = transform.position;
            // the ball of the foot (taken once, standing with the feet flat) is the point that stays put through a step
            if (!tBall && body.npcAnkle > 0.01f && agent.velocity.sqrMagnitude < 0.0004f && !body.Sitting)
            {
                var f = transform.forward; float h = body.npcAnkle;
                tBallL = Quaternion.Inverse(footL.rotation) * (f * 1.3f * h - Vector3.up * h);
                tBallR = Quaternion.Inverse(footR.rotation) * (f * 1.3f * h - Vector3.up * h);
                tBall = true;
            }
            Vector3 L = tBall ? footL.position + footL.rotation * tBallL : footL.position, R = tBall ? footR.position + footR.rotation * tBallR : footR.position;
            // learn from the foot the animation makes, not the one the foot lock pins (that would hold any scale in place)
            L -= body.FootLockShift(0); R -= body.FootLockShift(1);
            tMinY = Mathf.Min(tMinY + dt * 0.05f, Mathf.Min(L.y, R.y));
            if (tHave)
            {
                bool left = L.y < R.y; var low = left ? L : R; var lowLast = left ? tLastL : tLastR;
                var moved = root - tLastRoot; moved.y = 0; float v = moved.magnitude / dt;
                bool walking = v > 0.2f && turnDir == 0 && !errand && param > SidStride.WalkParam * 0.85f && a.speed > 0.3f;
                if (walking && low.y < tMinY + 0.012f)
                {
                    var fwd = transform.forward; fwd.y = 0; fwd.Normalize();
                    float rel = -Vector3.Dot((low - lowLast) - (root - tLastRoot), fwd), expected = Expected(param) * dt * a.speed;
                    // a ratio of sums (not an average of per-frame ratios, which single noisy frames skew), across the whole
                    // walk-to-jog blend: the same body-wide bias applies to every gait
                    if (rel > -0.05f && rel < 0.3f && expected > 1e-5f)
                    {
                        float keep = Mathf.Exp(-dt / 5f);
                        relSum = relSum * keep + rel; expSum = expSum * keep + expected;
                        if (expSum > 0.25f) strideScale = Mathf.Clamp(relSum / expSum, 0.6f, 1.8f);
                    }
                }
            }
            tLastL = L; tLastR = R; tLastRoot = root; tHave = true;
        }

        // ------------------------------------------------------------ diagnostics for the automated test
        public struct Metrics
        {
            /// <summary>Planted-foot ground speed while walking (m/s), and that slide as a share of the distance walked.</summary>
            public float footSlide, slideRatio;
            /// <summary>Planted-foot slide while turning on the spot (m/s).</summary>
            public float turnSlide;
            /// <summary>Hand to body side gap standing (m; negative = hand inside the body), averaged.</summary>
            public float clearanceL, clearanceR;
            /// <summary>Soles above (+) or below (-) the ground standing (m), averaged.</summary>
            public float groundOffset;
            public float strideObserved;      // planted foot's backward travel relative to the body per second of animation (= stride at rate 1)
            public float netSlideRatio;       // |signed forward slip of the planted foot| / distance walked: skating you can see (jitter cancels)
            public int walkFrames, turnFrames, standFrames;
        }
        /// <summary>Switch on to collect <see cref="metrics"/> on every NPC (costs a few bone reads per NPC per frame).</summary>
        public static bool Sampling;
        [System.NonSerialized] public Metrics metrics;
        Vector3 lastL, lastR, lastRoot; float minFootY = float.MaxValue, slideSum, walkDist, turnSlideSum, walkTime, turnTime; bool sampled;
        /// <summary>Ground distance represented by the current planted-foot walking metrics.</summary>
        public float SampledWalkDistance => walkDist;
        Vector3 ballL, ballR; bool ballKnown;        // the ball of each foot in its foot bone's space (the contact point that stays put)
        float relBackSum, animTime, fwdSlipSum;
        /// <summary>Walking off screen and far away at the faster errand pace (not something the player sees).</summary>
        public bool OnErrand => errand;

        public void ResetMetrics() { metrics = default; sampled = false; ballKnown = false; slideSum = walkDist = turnSlideSum = walkTime = turnTime = relBackSum = animTime = 0; minFootY = float.MaxValue; }
        /// <summary>Restart the slide counters only (keeps the contact points and everything learned).</summary>
        public void ResetSlide() { slideSum = walkDist = walkTime = turnSlideSum = turnTime = relBackSum = animTime = fwdSlipSum = 0; metrics.walkFrames = metrics.turnFrames = 0; metrics.footSlide = metrics.slideRatio = metrics.turnSlide = metrics.strideObserved = metrics.netSlideRatio = 0; }
        /// <summary>The ball-of-foot contact points were captured (the slide metric is measured on them).</summary>
        public bool BallKnown => ballKnown;
        /// <summary>Test hook: start collecting (from zero) or stop collecting metrics on every NPC.</summary>
        public static void SetSampling(bool on)
        {
            if (on && !Sampling) foreach (var m in All) if (m) m.ResetMetrics();
            Sampling = on;
        }

        void Sample()
        {
            var a = body.animator;
            if (!a || !a.isHuman || !agent || !agent.enabled) { sampled = false; return; }
            var l = a.GetBoneTransform(HumanBodyBones.LeftFoot); var r = a.GetBoneTransform(HumanBodyBones.RightFoot);
            if (!l || !r) return;
            // measure the ball of the foot, not the ankle: in a planted step the ankle rolls forward over the ball (heel-off),
            // which read as ~1/3 "slide" on every body alike.  The ball sits about one ankle height down and 1.3 forward.
            if (!ballKnown && body.npcAnkle > 0.01f && agent.velocity.sqrMagnitude < 0.0004f && !body.Sitting)      // feet flat: standing
            {
                var fwd = transform.forward; float h = body.npcAnkle;
                ballL = Quaternion.Inverse(l.rotation) * (fwd * 1.3f * h - Vector3.up * h);
                ballR = Quaternion.Inverse(r.rotation) * (fwd * 1.3f * h - Vector3.up * h);
                ballKnown = true;
            }
            Vector3 L = ballKnown ? l.position + l.rotation * ballL : l.position, R = ballKnown ? r.position + r.rotation * ballR : r.position, root = transform.position;
            float dt = Time.deltaTime;
            // the lowest foot height seen recently (decaying upwards, so slopes and steps don't pin it)
            minFootY = Mathf.Min(minFootY + dt * 0.05f, Mathf.Min(L.y, R.y));
            if (sampled && dt > 0)
            {
                var low = L.y < R.y ? L : R; var lowLast = L.y < R.y ? lastL : lastR;
                var slip = low - lowLast; slip.y = 0;
                var moved = root - lastRoot; moved.y = 0;
                bool planted = low.y < minFootY + 0.012f;
                float v = moved.magnitude / dt;
                if (turnDir != 0 && planted) { turnSlideSum += slip.magnitude; turnTime += dt; metrics.turnFrames++; }
                else if (v > 0.15f && planted && ballKnown && !errand)
                {
                    slideSum += slip.magnitude; walkDist += moved.magnitude; walkTime += dt; metrics.walkFrames++;
                    // how far the planted foot went back relative to the body, per second of animation played
                    var fwd = transform.forward; fwd.y = 0; fwd.Normalize();
                    fwdSlipSum += Vector3.Dot(slip, fwd);
                    metrics.netSlideRatio = walkDist > 0 ? Mathf.Abs(fwdSlipSum) / walkDist : 0;
                    relBackSum += -Vector3.Dot((low - lowLast) - (root - lastRoot), fwd); animTime += dt * a.speed;
                    metrics.strideObserved = animTime > 0 ? relBackSum / animTime : 0;
                }
                else if (v < 0.02f && !body.Sitting && turnDir == 0)
                {
                    int n = ++metrics.standFrames;
                    var hl = a.GetBoneTransform(HumanBodyBones.LeftHand); var hr = a.GetBoneTransform(HumanBodyBones.RightHand);
                    if (hl && hr && body.npcHalfWidth > 0)
                    {
                        metrics.clearanceL += (Mathf.Abs(transform.InverseTransformPoint(hl.position).x) - body.npcHalfWidth - metrics.clearanceL) / n;
                        metrics.clearanceR += (Mathf.Abs(transform.InverseTransformPoint(hr.position).x) - body.npcHalfWidth - metrics.clearanceR) / n;
                    }
                    float sole = Mathf.Min(L.y, R.y) - (ballKnown ? 0 : body.npcAnkle);
                    metrics.groundOffset += (sole - (root.y + body.groundOffset) - metrics.groundOffset) / n;
                }
                metrics.footSlide = walkTime > 0 ? slideSum / walkTime : 0;
                metrics.slideRatio = walkDist > 0 ? slideSum / walkDist : 0;
                metrics.turnSlide = turnTime > 0 ? turnSlideSum / turnTime : 0;
            }
            lastL = L; lastR = R; lastRoot = root; sampled = true;
        }

        /// <summary>One line per NPC with its metrics (for the test log).</summary>
        public static string Report()
        {
            var sb = new StringBuilder();
            foreach (var m in All)
            {
                if (!m || !m.body) continue;
                var x = m.metrics;
                sb.AppendFormat("{0} cruise {1:0.00} m/s walk {2:0.00} net skate {13:0%} slide {3:0.000} m/s ({4:0%} incl. jitter) stride seen {12:0.00} turn-slide {5:0.000} clearance L {6:0.000} R {7:0.000} ground {8:+0.000;-0.000} frames w{9} t{10} s{11} measured distance {14:0.00} m",
                    m.name, m.cruise, m.StrideWalk, x.footSlide, x.slideRatio, x.turnSlide, x.clearanceL, x.clearanceR, x.groundOffset, x.walkFrames, x.turnFrames, x.standFrames, x.strideObserved, x.netSlideRatio, m.SampledWalkDistance).AppendLine();
            }
            return sb.ToString();
        }

        /// <summary>Test hook: walk to a point at the visible pace (as SidNPC / SidWalker would send them).</summary>
        public bool TestWalkTo(Vector3 point)
        {
            if (!agent || !agent.isActiveAndEnabled || !agent.isOnNavMesh) return false;
            hold = false;
            return NavMesh.SamplePosition(point, out var hit, 3f, NavMesh.AllAreas) && agent.SetDestination(hit.position);
        }
    }
}
