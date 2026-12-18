using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

namespace SidneyHarbor.Game
{
    /// <summary>An ambient townsperson: strolls between pleasant spots (shop fronts, the park,
    /// the promenade), window-shops, meets up with a neighbour for a proper chat (hands going,
    /// little speech bubbles when you're near), sits a while on a free bench or on the grass,
    /// has a snack, dances with friends at the bandshell or the plaza, or jogs the waterfront.
    /// Heads turn to look at you as you pass, and they wave back.  In the rain the umbrellas come
    /// out (folded away while they dance or eat).  Most go home after dark, but the night owls stay
    /// out for an evening stroll.  Rooftop residents (area set) keep to their roof garden.
    /// <see cref="SidTownLife"/> nudges the ones near you into these moments so there's always life to see.
    /// How the body walks, turns, stops and faces people is <see cref="SidNpcMotor"/>'s job (Update 2.0).</summary>
    public class SidWalker : MonoBehaviour
    {
        public static readonly List<SidWalker> All = new List<SidWalker>();
        public static readonly List<Vector3> Spots = new List<Vector3>();
        public SidCharacter body;
        public NavMeshAgent agent;
        [System.NonSerialized] public SidNpcMotor motor;
        public bool jogger;
        /// <summary>This body's walk / jog ground speed at normal playback, measured at build time (see SidStride).</summary>
        public float walkSpeed, jogSpeed;
        /// <summary>Out after dark too (decided by the scene builder for about a third of the town).</summary>
        public bool nightOwl;
        /// <summary>Keep to this area (a roof garden); radius 0 = the whole town.</summary>
        public Vector3 areaCenter; public float areaRadius;
        public bool Knocked { get; private set; }
        public bool Visible { get; private set; } = true;
        public bool Booted { get; private set; }
        public void Knock(Vector3 push)
        {
            if (Knocked || bench || grassSeat) return;
            Knocked = true; StopActivity(); EndChat(); pause = 0;
            StartCoroutine(SidKnock.Flop(transform, body, agent, push, () => { Knocked = false; NewGoal(); }));
        }
        float pause, repath, waved, stuck, sitUntil, gestureAt, activityUntil, faceUntil, waveAt, bubbleAt, meetUntil;
        Vector3 lastPos, faceAt, meetSpot;
        System.Random rng;
        SidWalker chatting, meeting; SidInteractable bench, benchGoal;
        Transform grassSeat, grassSeatPoint;
        enum Activity { None, Dance, Eat }
        Activity activity;
        bool goingToDance; float danceFor;
        Renderer[] renderers;
        Transform lookAt;
        bool started;

        void OnEnable()
        {
            All.Add(this);
            if (started && !Booted) StartCoroutine(Boot());       // woken up again before the first boot finished
        }
        void OnDisable()
        {
            All.Remove(this);
            // put to sleep by SidPerf (far from you): let go of anyone we were with
            if (chatting) { var o = chatting; chatting = null; o.EndChat(); }
            if (meeting) { var o = meeting; meeting = null; o.meeting = null; }
        }

        void Start()
        {
            started = true;
            rng = new System.Random(Mathf.RoundToInt(transform.position.x * 131 + transform.position.z * 17) ^ name.GetHashCode());
            if (!body) body = GetComponent<SidCharacter>();
            if (!agent) agent = GetComponent<NavMeshAgent>();
            motor = GetComponent<SidNpcMotor>(); if (!motor) motor = gameObject.AddComponent<SidNpcMotor>();
            StartCoroutine(Boot());
        }

        System.Collections.IEnumerator Boot()
        {
            // wait for the navmesh to be loaded by SidNavMesh
            for (int i = 0; i < 60 && !NavMesh.SamplePosition(transform.position, out _, 30f, NavMesh.AllAreas); i++) yield return null;
            SidNavMesh.PlaceAgent(agent, transform.position, areaRadius > 0 ? 4f : 30f);
            // the old pace (three times the stride) is now only the errand pace out of sight; the motor walks them at
            // their own stride where you can see them
            float errand = jogger ? 2.9f + (float)rng.NextDouble() * 0.5f : 1.05f + (float)rng.NextDouble() * 0.4f;
            agent.speed = errand;
            agent.angularSpeed = 360; agent.acceleration = jogger ? 6 : 4; agent.stoppingDistance = 0.4f; agent.autoBraking = true;
            agent.avoidancePriority = 30 + rng.Next(40);
            motor.Configure(this, body, agent, walkSpeed, jogSpeed, jogger, errand);
            Booted = true;
            NewGoal();
        }

        static bool Night(float h) => h < 7.5f || h > 21.5f;
        static float Rain => SidWorld.I ? SidWorld.I.rain : 0;

        // ------------------------------------------------------------ what SidTownLife can ask of us
        /// <summary>Free for something new: out, walking about, not sitting / chatting / busy.</summary>
        public bool Idle => Booted && Visible && !Knocked && !jogger && !bench && !grassSeat && !chatting && !meeting && !goingToDance && activity != Activity.Dance
                            && agent && agent.enabled && agent.isOnNavMesh && !SidSignal.OnCrosswalk(transform.position);
        public bool Chatting => chatting;
        public bool Busy => !Idle;
        public bool Snacking => activity == Activity.Eat;
        public bool DancingNow => activity == Activity.Dance || goingToDance;

        /// <summary>Walk over to meet a friend and have a chat when you both get there.</summary>
        public void Meet(SidWalker other, Vector3 spot)
        {
            if (!Idle || SidSignal.OnCrosswalk(spot)) return;
            pause = 0;
            meeting = other; meetSpot = spot; meetUntil = Time.time + Patience(spot);
            agent.SetDestination(spot); repath = Patience(spot);
        }
        /// <summary>Go to a spot and dance there for a while.</summary>
        public void DanceAt(Vector3 spot, float seconds)
        {
            if (!Idle) return;
            if (NavMesh.SamplePosition(spot, out var h, 3f, NavMesh.AllAreas)) spot = h.position;
            if (SidSignal.OnCrosswalk(spot)) return;
            if (activity == Activity.Eat) StopActivity();
            pause = 0;
            goingToDance = true; danceFor = seconds;
            agent.SetDestination(spot); repath = Patience(spot);
        }
        /// <summary>A snack on the go (or wherever we sit down next).</summary>
        public void Snack(float seconds)
        {
            if (activity != Activity.None || bench || jogger) return;
            body?.Eat(true); activity = Activity.Eat; activityUntil = Time.time + seconds;
        }
        /// <summary>Sit down on a free bench nearby for a while.</summary>
        public bool GoSit(float range = 40)
        {
            if (!Idle) return false;
            var best = NearestSeat(range);
            if (!best || !NavMesh.SamplePosition(best.seat.position + best.seat.forward * 0.7f, out var bh, 2f, NavMesh.AllAreas)) return false;
            pause = 0;
            benchGoal = best; agent.SetDestination(bh.position); repath = Patience(bh.position);
            return true;
        }

        void StartChat(SidWalker o, float len)
        {
            meeting = null; o.meeting = null;
            chatting = o; o.chatting = this; pause = len; o.pause = len;
            gestureAt = Time.time + 1.5f; o.gestureAt = Time.time + 3f;
            bubbleAt = Time.time + 0.8f; o.bubbleAt = Time.time + 3.5f;
            if (agent.isOnNavMesh) agent.ResetPath(); if (o.agent.isOnNavMesh) o.agent.ResetPath();
            body?.Talk(true); o.body?.Talk(true);
        }
        void EndChat()
        {
            if (chatting) { var o = chatting; chatting = null; if (o.chatting == this) { o.chatting = null; o.pause = Mathf.Min(o.pause, 0.5f); o.body?.Talk(false); } }
            body?.Talk(false);
        }

        // ------------------------------------------------------------ wandering
        SidInteractable NearestSeat(float range)
        {
            SidInteractable best = null; float bd = range * range;
            foreach (var it in SidInteractable.All)
            {
                if (!it || it.kind != SidKind.Seat || it.occupied || !it.seat || !(it.label == "Bench" || it.label == "Roof bench" || it.label == "Picnic table")) continue;
                float d = (it.transform.position - transform.position).sqrMagnitude;
                if (d < bd && rng.NextDouble() < 0.7) { bd = d; best = it; }
            }
            return best;
        }

        void NewGoal()
        {
            if (!agent || !agent.isOnNavMesh) return;
            benchGoal = null;
            float h = SidSave.State != null ? SidSave.State.Hours % 24f : 12f;
            // now and then: go and sit on a free bench nearby (less in heavy rain)
            if (!jogger && rng.NextDouble() < (Night(h) ? 0.12 : Rain > 0.6f ? 0.08 : 0.2))
            {
                var best = NearestSeat(areaRadius > 0 ? areaRadius + 2 : 45f);
                if (best && NavMesh.SamplePosition(best.seat.position + best.seat.forward * 0.7f, out var bh, 2f, NavMesh.AllAreas))
                { benchGoal = best; agent.SetDestination(bh.position); repath = Patience(bh.position); return; }
            }
            Vector3 goal;
            if (areaRadius > 0)
            {
                var a = (float)rng.NextDouble() * Mathf.PI * 2; var r = (float)rng.NextDouble() * areaRadius;
                goal = areaCenter + new Vector3(Mathf.Cos(a) * r, 0, Mathf.Sin(a) * r);
                if (NavMesh.SamplePosition(goal, out var rh, 3f, NavMesh.AllAreas) && Mathf.Abs(rh.position.y - areaCenter.y) < 1.5f) agent.SetDestination(rh.position);
                repath = Patience(goal);
                return;
            }
            goal = transform.position + new Vector3((float)rng.NextDouble() * 60 - 30, 0, (float)rng.NextDouble() * 60 - 30);
            if (Spots.Count > 0 && rng.NextDouble() < (jogger ? 0.5 : 0.75)) goal = Spots[rng.Next(Spots.Count)] + new Vector3((float)rng.NextDouble() * 6 - 3, 0, (float)rng.NextDouble() * 6 - 3);
            if (jogger) goal = transform.position + (goal - transform.position).normalized * 70f;
            // An idle chat or a dance should never be the destination of a walk into traffic.
            for (int attempt = 0; attempt < 5; attempt++)
            {
                if (NavMesh.SamplePosition(goal, out var hit, 8f, NavMesh.AllAreas) && !SidVehiclePlacement.RoadAt(hit.position))
                {
                    agent.SetDestination(hit.position);
                    break;
                }
                goal += new Vector3((float)rng.NextDouble()*24-12,0,(float)rng.NextDouble()*24-12);
            }
            repath = Patience(goal);
        }

        /// <summary>How long to keep heading for <paramref name="goal"/> before giving up: the walk there at this
        /// person's visible pace plus a margin (the fixed 30-50 s suited the old brisk pace).</summary>
        float Patience(Vector3 goal) => 12 + Vector3.Distance(transform.position, goal) * 1.4f / Mathf.Max(0.35f, motor ? motor.Cruise : 1f);

        void SitDown(SidInteractable seat)
        {
            if (seat.occupied) { NewGoal(); return; }
            if (activity == Activity.Dance) StopActivity();
            bench = seat; seat.occupied = true;
            agent.enabled = false;
            // turn round and back onto the seat instead of jumping there
            SidSettle.Begin(this, seat.seat.position - seat.seat.forward * 0.05f, Quaternion.LookRotation(Vector3.ProjectOnPlane(seat.seat.forward, Vector3.up), Vector3.up));
            body?.SitAt(seat.seat, seat.seatTop);
            sitUntil = Time.time + 18 + (float)rng.NextDouble() * 30;
            if (activity == Activity.None && rng.NextDouble() < 0.4) Snack(sitUntil - Time.time);
        }
        void StandUp()
        {
            if (!bench) return;
            SidSettle.Cancel(this);
            if (!SidNavMesh.PlaceAgent(agent, bench.seat.position + bench.seat.forward * 0.6f, 2f)) { sitUntil = Time.time + 2; return; }
            if (activity == Activity.Eat) StopActivity();
            body?.Sit(false);
            bench.occupied = false; bench = null;
            pause = 1.2f; NewGoal();
        }

        /// <summary>Sit down on the grass right here, legs out, for a while.</summary>
        void SitOnGrass()
        {
            if (activity == Activity.Dance) StopActivity();
            if (!grassSeatPoint) { grassSeatPoint = new GameObject(name + " grass seat").transform; grassSeatPoint.SetParent(transform.parent, false); }
            grassSeat = grassSeatPoint;
            grassSeat.position = transform.position; grassSeat.rotation = Quaternion.LookRotation(Vector3.ProjectOnPlane(transform.forward, Vector3.up));
            agent.enabled = false;
            body?.SitAt(grassSeat, 0, true);
            sitUntil = Time.time + 20 + (float)rng.NextDouble() * 35;
            if (activity == Activity.None && rng.NextDouble() < 0.45) Snack(sitUntil - Time.time);
        }
        void StandFromGrass()
        {
            if (!SidNavMesh.PlaceAgent(agent, transform.position, 2f)) { sitUntil = Time.time + 2; return; }
            if (activity == Activity.Eat) StopActivity();
            body?.Sit(false);
            grassSeat = null;
            pause = 1.4f; NewGoal();
        }

        void StopActivity()
        {
            if (activity == Activity.Dance) body?.Dance(false);
            if (activity == Activity.Eat) body?.Eat(false);
            activity = Activity.None; goingToDance = false;
        }

        static Texture2D groundMap;
        /// <summary>Is this spot lawn (the painted town map is green there)?</summary>
        static bool OnGrass(Vector3 p)
        {
            if (!groundMap) groundMap = Resources.Load<Texture2D>("sidney_map");
            if (!groundMap || !groundMap.isReadable) return false;
            float u = (p.x + 420f) / 640f, v = (p.z + 300f) / 560f;
            if (u < 0 || u > 1 || v < 0 || v > 1) return false;
            var c = groundMap.GetPixelBilinear(u, v);
            return c.g > c.r + 0.06f && c.g > c.b + 0.08f;
        }

        /// <summary>Somebody waved at us: turn to them and wave back.</summary>
        public void WaveBack(Transform who)
        {
            if (!who || Knocked || SidSignal.OnCrosswalk(transform.position)) return;
            faceAt = who.position; faceUntil = Time.time + 1.5f; waveAt = Time.time + (bench || grassSeat ? 0.1f : 0.5f);
            if (!bench && !grassSeat) pause = Mathf.Max(pause, 1.8f);
        }

        static readonly string[] ChatLines = { "Lovely day!", "Ha ha!", "Oh, really?", "Did you hear?", "No way!", "La la la!", "How are the kids?", "Mm-hm…", "That's wonderful!",
            "See you at the market?", "Ooh!", "Too true.", "Aww!", "The roses are out!", "Fresh scones today!", "Hee hee", "Nice hat!" };
        static readonly string[] RainLines = { "Brr, wet one!", "Love the rain", "Puddles!", "Nice brolly!", "Is it easing?" };
        static readonly string[] DanceLines = { "La la la!", "Wheee!", "Dance with us!", "Woo!" };
        static readonly string[] SnackLines = { "Mmm!", "Yum", "So good", "Want a bite?" };

        void Bubble(string[] lines)
        {
            var p = SidPlayer.I;
            if (!SidHUD.I || !p || SidGame.I == null || SidGame.I.Mode != SidGame.GameMode.Play) return;
            if ((p.transform.position - transform.position).sqrMagnitude > 20 * 20) return;
            SidHUD.I.Bark(transform, lines[rng.Next(lines.Length)], 2.6f);
        }

        void Update()
        {
            // seated, on the grass, knocked over or not on the navmesh: the motor puts the cycle rate back to normal
            if (motor) { motor.walkSpeed = walkSpeed; motor.jogSpeed = jogSpeed; }
            if (!agent || Knocked) return;
            float dt = Time.deltaTime;
            // most people are out in daylight (and early evening); the night owls stay out
            float h = SidSave.State.Hours % 24f;
            bool outHours = !Night(h) || nightOwl;
            if (outHours != Visible)
            {
                Visible = outHours;
                foreach (var r in renderers ??= GetComponentsInChildren<Renderer>()) if (r) r.enabled = outHours;
            }
            body?.Umbrella(outHours && Rain > 0.12f && areaRadius >= 0);
            if (!outHours) { if (bench) StandUp(); if (grassSeat) StandFromGrass(); StopActivity(); EndChat(); motor.hold = true; return; }
            LookAround();
            if (waveAt > 0 && Time.time > waveAt) { waveAt = 0; body?.Do(SidCharacter.Action.Wave); }
            if (Time.time < faceUntil && !bench && !grassSeat) Face(faceAt, dt);
            if (activity != Activity.None && Time.time > activityUntil) StopActivity();
            if (activity == Activity.Eat && Time.time > bubbleAt) { bubbleAt = Time.time + 9 + (float)rng.NextDouble() * 9; if (rng.NextDouble() < 0.4) Bubble(SnackLines); }
            if (bench)
            {
                if (Time.time > sitUntil || bench.occupied == false) StandUp();
                return;
            }
            if (grassSeat)
            {
                if (Time.time > sitUntil || Night(h) || Rain > 0.2f) StandFromGrass();
                return;
            }
            if (!agent.enabled || !agent.isOnNavMesh) return;
            motor.hold = pause > 0;
            if (pause > 0)
            {
                pause -= dt;
                if (chatting)
                {
                    Face(chatting.transform.position, dt);
                    // talking with their hands: a point, a laugh (clap), a little wave of agreement
                    if (Time.time > gestureAt)
                    {
                        gestureAt = Time.time + 2.5f + (float)rng.NextDouble() * 3.5f;
                        double g = rng.NextDouble();
                        if (g < 0.3) body?.Do(SidCharacter.Action.Point);
                        else if (g < 0.5) body?.Do(SidCharacter.Action.Clap);
                        else if (g < 0.58) body?.Do(SidCharacter.Action.Wave);
                    }
                    if (Time.time > bubbleAt) { bubbleAt = Time.time + 5 + (float)rng.NextDouble() * 5; Bubble(Rain > 0.2f && rng.NextDouble() < 0.4 ? RainLines : ChatLines); }
                }
                if (activity == Activity.Dance && Time.time > bubbleAt) { bubbleAt = Time.time + 7 + (float)rng.NextDouble() * 6; if (rng.NextDouble() < 0.5) Bubble(DanceLines); }
                if (pause <= 0)
                {
                    EndChat();
                    if (activity == Activity.Dance) StopActivity();
                    NewGoal();
                }
                return;
            }
            repath -= dt;
            // heading off to meet a friend
            if (meeting)
            {
                if (!meeting.isActiveAndEnabled || Time.time > meetUntil || (meeting.meeting != this && !meeting.chatting)) { meeting = null; NewGoal(); return; }
                if (meeting.chatting == this) return;
                float apart = (meeting.transform.position - transform.position).sqrMagnitude;
                bool here = !agent.pathPending && agent.remainingDistance < 0.8f;
                if ((apart < 1.7f * 1.7f || (here && apart < 4f * 4f && meeting.meeting == this)) &&
                    !SidSignal.OnCrosswalk(transform.position) && !SidSignal.OnCrosswalk(meeting.transform.position))
                {
                    StartChat(meeting, 14 + (float)rng.NextDouble() * 14);
                    return;
                }
                if (here && apart > 16) { agent.SetDestination(meeting.transform.position); }
                return;
            }
            if (!agent.pathPending && agent.remainingDistance < 0.7f)
            {
                if (SidSignal.OnCrosswalk(transform.position)) return; // the motor is clearing the crossing
                if (benchGoal) { SitDown(benchGoal); return; }
                if (goingToDance)
                {
                    goingToDance = false; activity = Activity.Dance; body?.Dance(true);
                    pause = danceFor; activityUntil = Time.time + danceFor; bubbleAt = Time.time + 2 + (float)rng.NextDouble() * 4;
                    return;
                }
                // a neighbour nearby who has also stopped? Have a proper chat, face to face
                foreach (var o in All)
                {
                    if (o == this || !o.Idle || jogger) continue;
                    if ((o.transform.position - transform.position).sqrMagnitude > 16) continue;
                    StartChat(o, 10 + (float)rng.NextDouble() * 10);
                    return;
                }
                if (!jogger)
                {
                    double roll = rng.NextDouble();
                    bool grass = OnGrass(transform.position) || areaRadius > 0;
                    // a sit on the lawn in the park (or the roof garden), legs out
                    if (grass && !Night(h) && Rain < 0.1f && roll < 0.3) { SitOnGrass(); return; }
                    // a little dance, music notes and all
                    if (roll > 0.9 || (Night(h) && roll > 0.82))
                    {
                        StopActivity(); activity = Activity.Dance; body?.Dance(true);
                        pause = 6 + (float)rng.NextDouble() * 8; activityUntil = Time.time + pause; bubbleAt = Time.time + 2;
                        return;
                    }
                    // a snack on the go
                    if (activity == Activity.None && roll > 0.72) Snack(25 + (float)rng.NextDouble() * 20);
                }
                pause = jogger ? 0.5f : 2 + (float)rng.NextDouble() * 6;
                if (!jogger && rng.NextDouble() < 0.25 && body) body.Do(SidCharacter.Action.Point);        // "ooh, look at that"
                NewGoal();
                return;
            }
            if (motor.WaitingAtKerb) { stuck = 0; lastPos = transform.position; return; }
            if (repath < 0) NewGoal();
            // unstick: under 5 cm/s for four seconds (a per-frame distance threshold counted the slower, stride-matched
            // walk as stuck at high frame rates); a turn on the spot takes a second at most
            stuck = (transform.position - lastPos).sqrMagnitude < 0.0025f * dt * dt ? stuck + dt : 0; lastPos = transform.position;
            if (stuck > 4) { stuck = 0; goingToDance = false; NewGoal(); }
            // greet the player: turn, then wave
            var p = SidPlayer.I;
            if (p && !p.InVehicle && !p.RidingIn && Time.time > waved && (p.transform.position - transform.position).sqrMagnitude < 9 && !jogger)
            {
                waved = Time.time + 40;
                WaveBack(p.transform);
            }
        }

        /// <summary>Turn to someone: the head first, then the body steps round (the motor).</summary>
        void Face(Vector3 at, float dt) { motor.Face(at); }

        /// <summary>Heads turn towards the player passing by, or towards whoever they're chatting with.</summary>
        void LookAround()
        {
            if (!body) return;
            var p = SidPlayer.I;
            Transform want = null;
            if (chatting) want = chatting.body ? chatting.body.animator.GetBoneTransform(HumanBodyBones.Head) : chatting.transform;
            else if (p && !p.RidingIn && (p.transform.position - transform.position).sqrMagnitude < 36) want = p.body && p.body.animator ? p.body.animator.GetBoneTransform(HumanBodyBones.Head) : p.transform;
            if (want != lookAt) { lookAt = want; body.lookTarget = want; body.lookWeight = want ? 0.8f : 0; }
        }
    }
}
