using System;
using System.Collections.Generic;
using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>One car of town traffic, following lane paths built on the fly from the
    /// street network (straight runs, smooth Bezier turns, U-turns at dead ends and a lap
    /// of the Beacon roundabout).  Signals before turning, shows brake lights, and can be
    /// given a route that ends at a kerbside stop (taxis).
    ///
    /// Dec 2026 traffic pass (methods borrowed from open-world games such as GTA):
    /// · every driver has a personality: reaction time, following distance, braking comfort and patience;
    /// · speed comes from the Intelligent Driver Model: smooth following of the car ahead, rolling starts at a green
    ///   (no stop-start platoons), braking early for bends, stop lines and stopped cars;
    /// · drivers look ahead for people about to step into the road and slow down; someone who steps out right in
    ///   front gets an emergency stop, a horn and a startled hop back (<see cref="SidRoadPeople"/>);
    /// · a stopped car, a waiting taxi, a parked player car or a box in the lane is driven round when the other lane
    ///   is clear (overtaking), never into a junction; anyone standing in the road gets a toot and steps aside;
    /// · stuck escalation: wait → honk → go round → back up → turn round → (out of everyone's sight) quietly reappear on
    ///   a free street, like GTA's population recycling; a visible car stuck for very long shrinks away and reappears;
    /// · cars that drive off the edge of the map (the dead-end streets at the town's edge) come back in by another
    ///   edge street when nobody is looking, instead of a U-turn;
    /// · a car pulling into a kerb bay that finds it blocked gives up and rejoins the lane at once.</summary>
    public class SidTrafficCar : MonoBehaviour
    {
        SidTraffic net;
        string from, to, upcoming;
        readonly List<Vector3> path = new List<Vector3>();
        int idx, turnEnds;
        float speed, cruise, tootAt = -1, spin, blinkT;
        System.Random rng;
        Transform[] wheels;
        AudioSource engine;
        bool reserved; string heldNode;
        int signal;                                   // -1 left, 0 none, +1 right
        GameObject[] brakeLights, leftLights, rightLights;
        // routing (taxis)
        Queue<string> route; float stopT = -1; bool arriving; Action onArrive;
        public bool Parked { get; private set; }
        public string From => from;
        public string To => to;
        public string NextNode => upcoming;
        readonly List<SidVehiclePlacement.RoadUser> nearby = new List<SidVehiclePlacement.RoadUser>();
        float nextScan, checkExitAt, blockedTime, reverseLeft, retryAt;
        string nearestObstacle;
        public float Speed => speed;
        public float cruiseOverride = -1;
        float acceleration = 3.6f;
        internal void SportHandling() { cruise = SidTownCar.SportsTopSpeed; acceleration = 5.7f; }
        BoxCollider body;
        Bounds footprint;
        readonly RaycastHit[] sweepHits = new RaycastHit[24];
        float freeTravel = 99, progressAt, obstacleGap = 99;
        string obstacleNote;
        Vector3 progressAnchor;
        public string BlockedBy { get; private set; } = "";
        string diagnosticName;
        public float DistanceTravelled { get; private set; }
        public int JunctionsPassed { get; private set; }
        public float NoProgressFor => Parked ? 0 : Time.time - progressAt;
        public bool HasRoute => route != null;
        internal Bounds Footprint => footprint;
        public float HalfWidth => body ? body.size.x * .5f : .92f;
        public float HalfLength => body ? body.size.z * .5f : 1.75f;
        public string HeldJunction => heldNode ?? (reserved ? to : null);

        // ------------------------------------------------------------ the driver
        // A personality per driver (seeded): how quickly they react, how close they follow, how hard they like to brake,
        // how long they wait before going round something.
        float reaction = .25f, headway = 1.2f, comfortBrake = 3f, jamGap = 1.7f, patience = 2.5f, limitFactor = 1;
        const float EmergencyBrake = 9.5f, LateralGrip = 3.6f, PassSpeed = 7f;   // (grip: turns at a town pace, ~20 km/h)
        float goTimer;
        enum Kind { None, Car, Vehicle, Person, Solid }
        Kind obstacleKind;
        Transform obstacleWho; Collider obstacleCollider; SidTrafficCar obstacleCar;
        float obstacleSpeed, obstacleStill; Transform lastObstacle;
        bool personOnCrosswalk;
        /// <summary>Waiting in an ordinary queue (a light, a junction, the car ahead moving or waiting itself, someone on a
        /// crossing): nothing to go round, nothing stuck.</summary>
        public bool InQueue { get; private set; }
        /// <summary>Stopped by something that isn't moving and isn't a queue (s).</summary>
        public float BlockedFor => blockedFor;
        float blockedFor, nextPassTry, nextRespawnTry, honkAt = -99, nextStartle, visitHeld;
        static float anyHonkAt = -99;
        int passEndIdx = -1, passReturnIdx = -1;
        /// <summary>Driving round something in the other lane right now.</summary>
        public bool Overtaking => passEndIdx >= 0;
        bool vanishing, hidden; float vanishT; Vector3 baseScale;
        bool Host => !SidOnline.InSession || SidOnline.IsHost;

        /// <summary>Checks: cars that went round something, cars recycled out of sight, close calls with people, U-turns.</summary>
        internal static int Overtakes, Respawns, Vanishes, CloseCalls, UTurns, Portals, VisitsAbandoned, Detours;
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetCounters() { Overtakes = Respawns = Vanishes = CloseCalls = UTurns = Portals = VisitsAbandoned = Detours = 0; anyHonkAt = -99; stillness.Clear(); }

        /// <summary>How long someone (or some car) has stood still, as everybody sees it: they count as having moved once
        /// they shift 40 cm. Nobody looking at them for a few seconds forgets it.</summary>
        static readonly Dictionary<Transform, (Vector3 at, float since, float seen)> stillness = new Dictionary<Transform, (Vector3, float, float)>();
        static float StillFor(Transform who)
        {
            if (!who) return 0;
            var p = who.position; float now = Time.time;
            if (!stillness.TryGetValue(who, out var e) || now - e.seen > 4f || (p - e.at).sqrMagnitude > .16f) e = (p, now, now);
            e.seen = now; stillness[who] = e;
            if (stillness.Count > 256) stillness.Clear();
            return now - e.since;
        }

        public string Describe()
        {
            string owner = "none";
            if (net && net.Reserved.TryGetValue(to, out var holder) && holder)
                owner = holder is SidTrafficCar traffic ? traffic.From + " -> " + traffic.To + " held=" + traffic.HeldJunction + " blocker=" + traffic.BlockedBy : "player driving route";
            int light = SidSignal.At.TryGetValue(to, out var lamp) ? lamp.State(SidSignal.Axis(SidCozyData.Nodes[to] - SidCozyData.Nodes[from])) : -1;
            return from + " -> " + to + " at " + transform.position.ToString("F2") + " path=" + idx + "/" + path.Count +
                " turnEnds=" + turnEnds + " reserved=" + reserved + " held=" + heldNode + " next=" + upcoming +
                " light=" + light + " obstacle=" + obstacleNote + " kind=" + obstacleKind + " gap=" + obstacleGap.ToString("F2") +
                " queue=" + InQueue + " blockedFor=" + blockedFor.ToString("F1") + " passing=" + Overtaking + " visiting=" + visiting + " pass=" + passNote + " speed=" + speed.ToString("F2") + " acc=" + lastAcc.ToString("F2") + " vDes=" + lastVDes.ToString("F1") + " why=" + why + (enabled ? "" : " DISABLED") + " owner=" + owner;
        }
        static readonly int Mask = ~((1 << 2) | (1 << 4));

        static int nextSerial; int serial;
        internal void Init(SidTraffic n, string a, string b, float t, int seed, Vector3 admittedPosition)
        {
            serial = ++nextSerial;
            net = n; from = a; to = b; rng = new System.Random(seed);
            diagnosticName = name;
            parkCheck = Time.time + 12 + rng.Next(40);
            cruise = 8.6f + (float)rng.NextDouble() * 4.6f;               // 31–48 km/h: most drive at the limit, some below it
            limitFactor = .9f + (float)rng.NextDouble() * .22f;           // and some a little over it
            reaction = .12f + (float)rng.NextDouble() * .28f;
            headway = 1.0f + (float)rng.NextDouble() * .5f;
            comfortBrake = 2.8f + (float)rng.NextDouble() * .8f;
            jamGap = 1.5f + (float)rng.NextDouble() * .5f;
            patience = 1.6f + (float)rng.NextDouble() * 2.2f;
            acceleration = 3.2f + (float)rng.NextDouble() * .8f;
            foreach (var r in GetComponentsInChildren<Transform>(true)) r.gameObject.layer = 2;
            var bounds = SidVehiclePlacement.Measure(transform);
            // TryGetComponent: in the editor GetComponent returns a fake-null object, so '??' never added the collider there
            if (!TryGetComponent<BoxCollider>(out var bc)) bc = gameObject.AddComponent<BoxCollider>();
            body = bc;
            bc.center = bounds.center; bc.size = bounds.size;
            footprint = bounds;
            SidVehiclePlacement.Register(transform, footprint);
            var rb = gameObject.AddComponent<Rigidbody>(); rb.isKinematic = true; rb.interpolation = RigidbodyInterpolation.None;
            var w = new List<Transform>();
            foreach (var nm in new[] { "Wheel_FL", "Wheel_FR", "Wheel_RL", "Wheel_RR" }) { var x = Find(transform, nm); if (x) w.Add(x); }
            wheels = w.ToArray();
            engine = gameObject.AddComponent<AudioSource>();
            engine.clip = SidAudio.Clip("car_engine"); engine.loop = true; engine.spatialBlend = 1; engine.rolloffMode = AudioRolloffMode.Linear;
            engine.minDistance = 3; engine.maxDistance = 28; engine.volume = 0.22f * SidSave.Settings.sfx; engine.dopplerLevel = 0;
            if (engine.clip) { engine.time = (float)rng.NextDouble() * engine.clip.length; engine.Play(); }
            Lamps(bc.center, bc.size);
            BuildEdge(from, to, t);
            path[0] = admittedPosition;
            transform.position = path[0];
            if (path.Count > 1) transform.rotation = Quaternion.LookRotation(Flat(path[1] - path[0]));
            speed = cruise * 0.6f;
            progressAnchor = transform.position; progressAt = Time.time;
        }
        static Transform Find(Transform t, string n) { if (t.name == n) return t; foreach (Transform c in t) { var r = Find(c, n); if (r) return r; } return null; }
        static Vector3 Flat(Vector3 v) { v.y = 0; return v.sqrMagnitude < 1e-6f ? Vector3.forward : v; }

        /// <summary>Little glowing blocks for brake lights and indicators, sized from the car's bounds.</summary>
        void Lamps(Vector3 c, Vector3 size)
        {
            GameObject Lamp(Vector3 local, Vector3 s, Material m)
            {
                var g = GameObject.CreatePrimitive(PrimitiveType.Cube); Destroy(g.GetComponent<Collider>());
                g.name = "Lamp"; g.layer = 2; g.transform.SetParent(transform, false); g.transform.localPosition = local; g.transform.localScale = s;
                var r = g.GetComponent<Renderer>(); r.sharedMaterial = m; r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                g.SetActive(false); return g;
            }
            float back = c.z - size.z / 2 - 0.01f, front = c.z + size.z / 2 + 0.01f, low = c.y - size.y / 2;
            float y = low + Mathf.Min(0.72f, size.y * 0.45f), hx = size.x * 0.33f;
            if (net && net.brakeMat) brakeLights = new[] { Lamp(new Vector3(-hx, y, back), new Vector3(0.24f, 0.12f, 0.05f), net.brakeMat), Lamp(new Vector3(hx, y, back), new Vector3(0.24f, 0.12f, 0.05f), net.brakeMat) };
            if (net && net.signalMat)
            {
                float sx = size.x * 0.44f;
                leftLights = new[] { Lamp(new Vector3(-sx, y - 0.14f, back), Vector3.one * 0.1f, net.signalMat), Lamp(new Vector3(-sx, y - 0.1f, front), Vector3.one * 0.1f, net.signalMat) };
                rightLights = new[] { Lamp(new Vector3(sx, y - 0.14f, back), Vector3.one * 0.1f, net.signalMat), Lamp(new Vector3(sx, y - 0.1f, front), Vector3.one * 0.1f, net.signalMat) };
            }
        }

        Vector3 Lane(string a, string b, float t, out Vector3 dir)
        {
            var pa = SidCozyData.Nodes[a]; var pb = SidCozyData.Nodes[b];
            dir = (pb - pa).normalized;
            var right = Vector3.Cross(Vector3.up, dir);
            var p = Vector3.Lerp(pa, pb, t) + right * net.LaneFor(a, b);
            p.y = SidVehiclePlacement.Ground(p, out float height) ? height : .05f;
            return p;
        }

        void Add(Vector3 p) { if (SidVehiclePlacement.Ground(p, out float height)) p.y = height; path.Add(p); }

        /// <summary>Straight lane run along edge a->b starting at fraction t (stops short of b).</summary>
        void BuildEdge(string a, string b, float t)
        {
            EndPass();
            reverseLeft = blockedTime = 0;
            path.Clear(); idx = 0; turnEnds = 0;
            var pa = SidCozyData.Nodes[a]; var pb = SidCozyData.Nodes[b];
            float len = Vector3.Distance(pa, pb);
            float t0 = Mathf.Max(t, net.approach / len), t1 = 1 - net.approach / len;
            if (t0 > t1) t0 = t1;
            for (int i = 0; i <= 4; i++) path.Add(Lane(a, b, Mathf.Lerp(t0, t1, i / 4f), out _));
            upcoming = null;
        }

        /// <summary>Fraction along the current edge (from -> to) of the car's position.</summary>
        public float EdgeT()
        {
            var pa = SidCozyData.Nodes[from]; var pb = SidCozyData.Nodes[to]; var d = pb - pa;
            var p = transform.position; p.y = 0;
            return Mathf.Clamp01(Vector3.Dot(p - pa, d) / Mathf.Max(0.01f, d.sqrMagnitude));
        }
        public float EdgeLength => Vector3.Distance(SidCozyData.Nodes[from], SidCozyData.Nodes[to]);
        /// <summary>On a straight run along from -> to (not still turning through the junction behind).</summary>
        public bool OnStraight => idx >= turnEnds;
        /// <summary>The point this far along the way ahead (checks).</summary>
        internal Vector3 PointAhead(float metres)
        {
            var at = transform.position;
            for (int i = idx; i < path.Count; i++)
            {
                float l = Flat0(path[i] - at).magnitude;
                if (l >= metres) return at + (path[i] - at) * (metres / Mathf.Max(l, 1e-4f));
                metres -= l; at = path[i];
            }
            return at;
        }

        // ------------------------------------------------------------ routing
        /// <summary>Drive through these nodes (after the current one), then stop at fraction stopAt
        /// along the last edge and call back.  An empty route stops on the current edge.
        /// False (and the old plan kept) if the route doesn't follow the streets.</summary>
        public bool SetRoute(IEnumerable<string> nodes, float stopAt, Action arrived)
        {
            if (nodes == null) { Debug.LogWarning("Rejected missing traffic route"); return false; }
            var planned = new Queue<string>(nodes); var previous = to;
            foreach (var next in planned)
            {
                if (!net.ValidEdge(previous, next)) { Debug.LogWarning("Rejected disconnected traffic route: " + previous + " -> " + next); return false; }
                previous = next;
            }
            if (visiting) LeaveVisit();
            visiting = false;
            route = planned; stopT = Mathf.Clamp01(stopAt); onArrive = arrived; arriving = false; pullOver = false;
            upcoming = null;
            if (Parked) return true;                                    // Depart() plans the way out
            float t1 = 1 - net.approach / EdgeLength;
            if (route.Count == 0)
            {
                // the stop is on the edge we are already on: re-plan the rest of this run.  A junction
                // reserved for a turn we no longer take must not stay held while we wait at the kerb.
                if (reserved) { net.ReleaseJunction(to, this); reserved = false; }
                ReplanRun(Mathf.Min(stopT, t1));
                arriving = true; pendingSignal = 1;
            }
            else
            {
                // a run cut short for an earlier stop must reach the junction again
                ReplanRun(t1);
                upcoming = route.Peek(); pendingSignal = SignalFor(upcoming);
            }
            return true;
        }
        /// <summary>Ordinary traffic on no errand of its own (no planned trip, no kerbside visit): the tour may ask it to
        /// step aside for the new player's car, and the stuck-traffic recovery may move it.</summary>
        internal bool Ambient => route == null && !arriving && !visiting && !Parked && onArrive == null && !pullOver;

        /// <summary>Back into traffic after stepping aside for the tour car, or recycled out of sight: a fresh start on a
        /// free lane, holding no junction and in no queue.</summary>
        internal void Rejoin(string a, string b, float t, Vector3 at)
        {
            from = a; to = b;
            reserved = false; heldNode = null; pullOver = false;
            visiting = arriving = false; Parked = false; onArrive = null; route = null; stopT = -1;
            signal = pendingSignal = 0; retryAt = 0; checkExitAt = 0;
            blockedFor = obstacleStill = goTimer = visitHeld = 0; obstacleKind = Kind.None; obstacleGap = 99;
            BuildEdge(a, b, t);
            path[0] = at;
            transform.position = at;
            if (path.Count > 1) transform.rotation = Quaternion.LookRotation(Flat(path[1] - path[0]));
            speed = cruise * .6f;
            progressAnchor = transform.position; progressAt = Time.time;
            SidVehiclePlacement.Register(transform, footprint);
            if (!net.Cars.Contains(this)) net.Cars.Add(this);
            enabled = true;
        }

        /// <summary>Forget any route and just wander like ordinary traffic.</summary>
        public void Release()
        {
            bool cutShort = arriving && !Parked;
            route = null; stopT = -1; onArrive = null; arriving = false; pullOver = false;
            // a run planned to end at the kerb must reach the junction (and queue for it) again
            if (cutShort) { ReplanRun(1 - net.approach / EdgeLength); pendingSignal = 0; signal = 0; }
        }
        /// <summary>Pull away from a kerbside stop.</summary>
        public void Depart()
        {
            if (!Parked) return;
            Parked = false;
            if (route != null && (route.Count > 0 || stopT > EdgeT() + 0.01f) && SetRoute(route.ToArray(), stopT, onArrive)) return;
            ReplanRun(1 - net.approach / EdgeLength);
        }

        /// <summary>Replace the straight run along from -> to (after any turn still being driven)
        /// with one that ends at fraction tEnd.</summary>
        void ReplanRun(float tEnd)
        {
            EndPass();
            float t0;
            if (idx >= turnEnds)
            {
                t0 = EdgeT(); path.Clear(); idx = 0; turnEnds = 0;
                if (signalOffAt >= 0) { signal = 0; signalOffAt = -1; }
            }
            else { t0 = net.approach / EdgeLength; path.RemoveRange(turnEnds, path.Count - turnEnds); }
            tEnd = Mathf.Max(tEnd, t0 + 0.02f);
            for (int i = 1; i <= 4; i++) path.Add(Lane(from, to, Mathf.Lerp(t0, tEnd, i / 4f), out _));
        }

        /// <summary>Indicator for the turn from this edge onto 'next'.</summary>
        int SignalFor(string next)
        {
            var pa = SidCozyData.Nodes[from]; var pb = SidCozyData.Nodes[to];
            var outD = next != null ? (SidCozyData.Nodes[next] - pb).normalized : -((pb - pa).normalized);
            float cross = Vector3.Cross((pb - pa).normalized, outD).y;
            return next == from ? -1 : cross > 0.3f ? 1 : cross < -0.3f ? -1 : 0;
        }

        // ------------------------------------------------------------ pulling over (taxi passengers hopping out)
        bool pullOver;
        /// <summary>Stop at the kerb as soon as it is safe and call back: further along this street, or
        /// just past the next junction when that is too close (never in a junction or on a crossing).</summary>
        public void PullOver(Action stopped)
        {
            onArrive = stopped;
            if (Parked) { onArrive = null; stopped?.Invoke(); return; }
            pullOver = true;
            TryPullOver();
        }

        /// <summary>Kerbside stops keep this far (as a fraction of the street) from either junction.</summary>
        float KerbMargin(float len) => Mathf.Min(0.45f, Mathf.Max(16, net.approach + 3) / len);

        void TryPullOver()
        {
            // mid-turn, or already admitted to the junction ahead: settle on the next street instead
            if (!pullOver || idx < turnEnds || reserved || Overtaking) return;
            float len = EdgeLength, m = KerbMargin(len);
            float stop = Mathf.Max(EdgeT() + (speed * speed / (2 * 2.6f) + 1.5f) / len, m);
            if (arriving && stopT <= stop) { pullOver = false; return; }      // already pulling in sooner than that
            if (stop > 1 - m) return;
            pullOver = false;
            route = new Queue<string>(); stopT = stop; upcoming = null;
            ReplanRun(stop);
            arriving = true; pendingSignal = 1;
        }

        string ChooseNext(string at, string cameFrom, bool consume)
        {
            if (route != null && route.Count > 0) return consume ? route.Dequeue() : route.Peek();
            if (route != null && stopT >= 0) return null;                       // final edge: no further turn
            var options = net.Adj[at];
            if (options.Count <= 1) return cameFrom;
            var inDir = (SidCozyData.Nodes[at] - SidCozyData.Nodes[cameFrom]).normalized;
            string best = cameFrom; float bestScore = float.NegativeInfinity;
            foreach (var option in options)
            {
                if (option == cameFrom) continue;
                var dir = (SidCozyData.Nodes[option] - SidCozyData.Nodes[at]).normalized;
                float score = (float)rng.NextDouble() * 3f + Vector3.Dot(dir,inDir) * .85f - net.LaneLoad(at,option) * .9f;
                if (net.Adj[option].Count == 1) score -= .65f;
                if (score > bestScore) { best = option; bestScore = score; }
            }
            return best;
        }

        internal static void TurningLoop(SidTraffic net, string nodeId, Vector3 inDir, Vector3 inRight, float inLane, Action<Vector3> add)
        {
            var node = SidCozyData.Nodes[nodeId];
            // dead end or a planned U-turn: the Beacon roundabout gets a full lap; elsewhere a gentle U-turn
            var rb = SidCozyData.Roundabout;
            if ((node - rb).sqrMagnitude < 20 * 20 && net.Adj[nodeId].Count <= 1)
            {
                float r = SidCozyData.RoundaboutR;
                for (int i = 0; i <= 14; i++)
                {
                    float a = (200f + 320f * i / 14f) * Mathf.Deg2Rad;
                    add(rb + new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * r);
                }
            }
            else
            {
                var c = node - inDir * (net.approach - 1.5f);
                for (int i = 0; i <= 10; i++)
                {
                    float a = Mathf.PI * i / 10f;
                    add(c + inRight * inLane * Mathf.Cos(a) + inDir * 4.2f * Mathf.Sin(a));
                }
            }
        }

        /// <summary>At the end of an edge: take the planned turn (or choose one) and add it.</summary>
        void PlanNext()
        {
            JunctionsPassed++;
            EndPass();
            var node = SidCozyData.Nodes[to];
            if (pendingSignal != 0) signal = pendingSignal;        // the turn we are about to take
            string next = upcoming ?? ChooseNext(to, from, true);
            if (upcoming != null && route != null && route.Count > 0 && route.Peek() == upcoming) route.Dequeue();
            if (next == null || !net.ValidEdge(to, next)) next = from;
            upcoming = null;
            // Off the edge of the map: like GTA's population, a car driving out of town comes back in along another
            // edge street while nobody is looking, instead of turning round at the town's edge.
            if (next == from && Ambient && Host && net.Portal(to) && !net.Observed(node, 60) &&
                net.PortalEntry(rng, to, out var pa0, out var pb0, out var pt0, out var at0))
            {
                if (reserved) { net.ReleaseJunction(to, this); reserved = false; }
                net.Forget(this);
                Rejoin(pa0, pb0, pt0, at0);
                Portals++;
                return;
            }
            path.Clear(); idx = 0;
            TurnPoints(to, from, next, Add);
            turnEnds = path.Count; signalOffAt = signal != 0 ? turnEnds : -1;
            // then the following straight run (cut short at a planned kerbside stop)
            var a0 = to; from = to; to = next;
            var pa = SidCozyData.Nodes[from]; var pb = SidCozyData.Nodes[to];
            float len = Vector3.Distance(pa, pb);
            float t0 = net.approach / len, t1 = 1 - net.approach / len;
            // asked to pull over too close to the last junction: the first safe kerb on this street
            if (pullOver) { pullOver = false; route = new Queue<string>(); stopT = KerbMargin(len); }
            bool final = route != null && route.Count == 0 && stopT >= 0;
            if (final) { t1 = Mathf.Clamp(stopT, t0 + 0.01f, Mathf.Max(t0 + 0.01f, t1)); arriving = true; }
            for (int i = 1; i <= 4; i++) path.Add(Lane(from, to, Mathf.Lerp(t0, Mathf.Max(t0, t1), i / 4f), out _));
            if (reserved) { heldNode = a0; reserved = false; }
            // decide the turn after this run now, so we can signal it in good time
            if (!final)
            {
                upcoming = ChooseNext(to, from, false);
                pendingSignal = SignalFor(upcoming);
            }
            else pendingSignal = 1;          // pulling over to the kerb
        }
        int pendingSignal, signalOffAt = -1;

        /// <summary>The way through junction 'at' coming from 'cameFrom' and leaving for 'next' (a turning loop when next is
        /// where we came from), from the end of one lane run to the start of the next.</summary>
        void TurnPoints(string at, string cameFrom, string next, Action<Vector3> add)
        {
            var node = SidCozyData.Nodes[at];
            var inDir = (node - SidCozyData.Nodes[cameFrom]).normalized;
            var inRight = Vector3.Cross(Vector3.up, inDir);
            float inLane = net.LaneFor(cameFrom, at);
            if (next == cameFrom) { TurningLoop(net, at, inDir, inRight, inLane, add); return; }
            var outDir = (SidCozyData.Nodes[next] - node).normalized;
            var outRight = Vector3.Cross(Vector3.up, outDir);
            float outLane = net.LaneFor(at, next);
            var p0 = node - inDir * net.approach + inRight * inLane;
            var p2 = node + outDir * net.approach + outRight * outLane;
            // straight on: midpoint; turning: the corner where the two lane lines meet
            var p1 = Vector3.Dot(inDir, outDir) > 0.9f ? (p0 + p2) * 0.5f : node + inRight * inLane + outRight * outLane;
            for (int i = 1; i <= 7; i++)
            {
                float u = i / 7f;
                add((1 - u) * (1 - u) * p0 + 2 * (1 - u) * u * p1 + u * u * p2);
            }
        }

        /// <summary>The player's car bumped into us: a little shove, a startled toot.</summary>
        public void Bumped(Vector3 dir)
        {
            // A visible reaction must not push the car through the vehicle in front.
            speed *= Mathf.Clamp01(.48f + Vector3.Dot(transform.forward,dir) * .35f);
            if (tootAt < 0) tootAt = Time.time + 0.35f;
        }

        public void TootBack() { if (tootAt < 0) tootAt = Time.time + 0.4f + UnityEngine.Random.value * 0.8f; }

        /// <summary>A polite (or, for a close call, urgent) toot — never a wall of horns: each driver waits a few seconds
        /// between toots and the whole town less than a second.</summary>
        void Honk(bool urgent)
        {
            if (Time.time - honkAt < (urgent ? 2.5f : 6f) || Time.time - anyHonkAt < .8f) return;
            honkAt = anyHonkAt = Time.time;
            SidAudio.PlayAt("car_horn", transform.position, urgent ? .5f : .28f);
        }

        bool mirroring;
        Vector3 mirrorPosition;
        Quaternion mirrorRotation;
        internal void MirrorPose(Vector3 position, Quaternion rotation)
        {
            if (!mirroring || (position - transform.position).sqrMagnitude > 36) transform.SetPositionAndRotation(position, rotation);
            mirroring = true; mirrorPosition = position; mirrorRotation = rotation;
        }
        internal void YieldToDriver()
        {
            enabled = false;
            net.Forget(this);
            SetLamps(false, 0, 0);
            if (engine) engine.volume = 0;
        }

        // ------------------------------------------------------------ kerbside visits
        // A short visit on the current block. Reserve no junction while parked.
        // The same tests used for the player's parking button apply along the pull-in.
        float parkCheck, departAt;
        bool visiting;
        void LookForParking()
        {
            parkCheck = Time.time + 15 + rng.Next(30);
            if (route != null || reserved || heldNode != null || arriving || !OnStraight || pullOver || Overtaking ||
                speed < 3 || rng.Next(4) != 0 || !TryGetComponent<SidTownCar>(out var town) || town.Model == -3) return;
            var dir = (SidCozyData.Nodes[to] - SidCozyData.Nodes[from]).normalized;
            float start = EdgeT()*EdgeLength;
            float target = start + Mathf.Max(15, speed*speed/5.2f + 4);
            if (target > EdgeLength - 16) return;
            var look = SidCozyData.Nodes[from]+dir*target;
            foreach (var bay in SidVehiclePlacement.Bays(transform,footprint,look,9))
            {
                if (bay.u != from || bay.v != to || bay.s < target || bay.s > EdgeLength-16) continue;
                // a bay someone else is heading for (another car, the player's own car) or somebody stands in is not free
                if (net.BayTaken(bay.pos, this)) continue;
                if (!SidVehiclePlacement.TryPose(transform,footprint,bay.pos,bay.yaw,out var parked,out var rotation) ||
                    !SidVehiclePlacement.ParkingClear(transform,footprint,parked,rotation)) continue;
                const float pull = 9;
                var first = Lane(from,to,(bay.s-pull)/EdgeLength,out _);
                var points = new List<Vector3>{first};
                bool clear = true;
                for (int i=1;i<=8;i++)
                {
                    float t = i/8f;
                    var p = first + dir*(pull*t) + (parked-first-dir*pull)*Mathf.SmoothStep(0,1,t);
                    var tangent = p - points[points.Count-1]; tangent.y = 0;
                    var q = i == 8 ? rotation : Quaternion.LookRotation(tangent);
                    if (!SidVehiclePlacement.VehiclesClear(transform,footprint,p,q,.25f) ||
                        !SidVehiclePlacement.OnRoad(transform,footprint,p,q) || net.PersonNear(p, 1.6f)) { clear = false; break; }
                    points.Add(p);
                }
                if (!clear) continue;
                path.Clear(); path.AddRange(points); idx = turnEnds = 0;
                visiting = arriving = true; pendingSignal = signal = 1; upcoming = null; visitHeld = 0;
                net.BayClaims[this] = parked;
                onArrive = () => { transform.rotation = rotation; departAt = Time.time + 12 + rng.Next(14); };
                break;
            }
        }

        /// <summary>The pull-in got blocked (someone parked there first, a person stepped into the bay, a car in the way):
        /// give up the visit at once and rejoin the lane instead of standing half across it.</summary>
        void AbandonVisit()
        {
            LeaveVisit();
            visiting = arriving = false; onArrive = null; pendingSignal = 0; signal = 0; visitHeld = 0;
            parkCheck = Time.time + 25 + rng.Next(20);
            VisitsAbandoned++;
            ReplanRun(1 - net.approach / EdgeLength);
        }
        void LeaveVisit() { if (net) net.BayClaims.Remove(this); }

        /// <summary>Time spent switched off (paused by a check, say) is not time spent stuck.</summary>
        void OnEnable() { progressAt = Time.time; progressAnchor = transform.position; blockedFor = blockedTime = 0; }

        /// <summary>Leave a kerb bay the way it was entered: a gentle S back into the lane over several metres, so the
        /// tail never swings over the kerb (heading straight for the lane would pivot the car about its middle).</summary>
        void PullOutPath()
        {
            var pa = SidCozyData.Nodes[from]; var pb = SidCozyData.Nodes[to];
            var dir = (pb - pa).normalized; var right = Vector3.Cross(Vector3.up, dir);
            float len = Vector3.Distance(pa, pb), lane = net.LaneFor(from, to);
            var rel = transform.position - pa;
            float s = Vector3.Dot(rel, dir), l0 = Vector3.Dot(rel, right);
            if (Mathf.Abs(l0 - lane) < .35f) return;
            float tEnd = Mathf.Max(1 - net.approach / len, (s + 1) / len);
            float pull = Mathf.Clamp(tEnd * len - s - 2, 4, 9);
            var pts = new List<Vector3>();
            for (int i = 1; i <= 6; i++)
            {
                float k = i / 6f;
                var p = pa + dir * (s + pull * k) + right * Mathf.Lerp(l0, lane, Mathf.SmoothStep(0, 1, k));
                p.y = SidVehiclePlacement.Ground(p, out float h) ? h : transform.position.y;
                pts.Add(p);
            }
            float t1 = (s + pull) / len;
            if (tEnd > t1 + .02f) for (int i = 1; i <= 3; i++) pts.Add(Lane(from, to, Mathf.Lerp(t1, tEnd, i / 3f), out _));
            path.Clear(); path.AddRange(pts); idx = 0; turnEnds = 0;
        }

        /// <summary>Pulling out of a kerb bay: wait for the lane behind to be clear, as a real driver checks the mirror.</summary>
        bool SafeToPullOut()
        {
            var lane = Lane(from,to,EdgeT(),out var dir);
            if (!SidVehiclePlacement.VehiclesClear(transform,footprint,lane,transform.rotation,1.4f)) return false;
            if (net.PersonNear(transform.position + transform.forward * (HalfLength + 1.2f), 1.4f)) return false;
            float me = EdgeT() * EdgeLength;
            foreach (var c in net.Cars)
            {
                if (!c || c == this || c.From != from || c.To != to || c.Parked) continue;
                float behind = me - c.EdgeT() * EdgeLength;
                if (behind > 0 && behind < 22 && c.Speed > .5f) return false;
            }
            var player = SidVehicle.Driving;
            if (player)
            {
                var d = transform.position - player.transform.position;
                if (d.sqrMagnitude < 22 * 22 && Vector3.Dot(d, player.transform.forward) > 0 && player.Speed > .5f &&
                    Vector3.Dot(player.transform.forward, dir) > .6f) return false;
            }
            return true;
        }

        // ------------------------------------------------------------ driving
        void Update()
        {
            if (mirroring && SidOnline.InSession && !SidOnline.IsHost)
            {
                float delta = 1 - Mathf.Exp(-Time.deltaTime * 15);
                var position = Vector3.Lerp(transform.position, mirrorPosition, delta);
                spin += Vector3.Distance(position, transform.position) * Mathf.Rad2Deg / .35f;
                foreach (var wheel in wheels) wheel.localRotation = Quaternion.Euler(spin, 0, 0);
                transform.SetPositionAndRotation(position, Quaternion.Slerp(transform.rotation, mirrorRotation, delta));
                return;
            }
            if (mirroring) { mirroring = false; BuildEdge(from, to, Mathf.Clamp01(EdgeT())); }

            if (!net) return;
            float dt = Time.deltaTime;
            if (vanishing) { Vanish(dt); return; }
            if (engine) engine.volume = 0.22f * SidSave.Settings.sfx;
            if (tootAt > 0 && Time.time > tootAt) { tootAt = -1; SidAudio.PlayAt("car_horn", transform.position, 0.45f); }
            if (Parked)
            {
                reverseLeft = blockedTime = blockedFor = 0;
                if (visiting && Time.time >= departAt)
                {
                    if (SafeToPullOut())
                    {
                        visiting = false; LeaveVisit(); Depart();
                        if (!Parked && route == null) PullOutPath();
                        progressAt = Time.time; progressAnchor = transform.position;
                    }
                    else departAt = Time.time+1;
                }
                speed = 0; SetLamps(true, visiting ? 0 : 2, dt);
                if (engine) engine.pitch = 0.7f;
                return;
            }
            if (reverseLeft > 0) { why = "reversing"; BackUp(dt); return; }
            while (idx < path.Count && Vector3.Distance(transform.position, path[idx]) < .03f) idx++;
            if (Overtaking && idx > passEndIdx) EndPass();
            if (!visiting && Time.time >= parkCheck && Host) LookForParking();
            if (pullOver) TryPullOver();
            if (idx >= path.Count)
            {
                if (arriving)
                {
                    arriving = false; Parked = true; speed = 0;
                    // kerbside stops are clear of the junctions: a parked car must not keep one held
                    if (heldNode != null) { net.ReleaseJunction(heldNode, this); heldNode = null; }
                    if (reserved) { net.ReleaseJunction(to, this); reserved = false; }
                    var cb = onArrive; onArrive = null; cb?.Invoke();
                    return;
                }
                PlanNext();
            }
            var target = path[idx];
            var pos = transform.position;
            var to3 = target - pos; to3.y = 0;

            // ---- how fast this driver wants to go: the street, the bends ahead, the kerb stop
            float vDes = cruiseOverride > 0 ? cruiseOverride : Mathf.Min(cruise, SidTraffic.SpeedLimit(from, to) * limitFactor);
            vDes = Mathf.Min(vDes, CurveSpeed(pos));
            if (Overtaking) vDes = Mathf.Min(vDes, PassSpeed);
            if (arriving)
            {
                float left = to3.magnitude; for (int i = idx; i + 1 < path.Count; i++) left += Vector3.Distance(path[i], path[i + 1]);
                vDes = Mathf.Min(vDes, Mathf.Sqrt(2 * 2.6f * Mathf.Max(0, left - 0.3f)) + 0.4f);
                if (visiting) vDes = Mathf.Min(vDes, 4.5f);
            }

            // ---- what is ahead
            BlockedBy = "";
            if (Time.time >= nextScan)
            {
                nextScan = Time.time + .1f;
                ScanLane();
            }
            obstacleNote = nearestObstacle ?? "";
            BlockedBy = obstacleNote;
            // how long a person or a car stands still is their own (every driver behind sees the same), so a queue behind
            // someone who stays put doesn't wait the whole time over again car by car
            if (obstacleWho && (obstacleKind == Kind.Person || obstacleKind == Kind.Vehicle)) { obstacleStill = StillFor(obstacleWho); lastObstacle = obstacleWho; }
            else if (obstacleWho && obstacleWho == lastObstacle && obstacleSpeed < .3f) obstacleStill += dt;
            else { obstacleStill = 0; lastObstacle = obstacleWho; }
            float acc = Idm(speed, vDes, 99, 0, 0);
            float hardGap = 99;
            if (obstacleKind != Kind.None)
            {
                float s0 = obstacleKind == Kind.Person ? 2.4f : obstacleKind == Kind.Solid ? 1.2f : jamGap;
                // behind something that isn't going anywhere, keep room to pull out and round it
                if (obstacleSpeed < .3f && obstacleStill > .5f && Overtakeable()) s0 = Mathf.Max(s0, 3.5f);
                acc = Mathf.Min(acc, Idm(speed, vDes, obstacleGap, Mathf.Max(0, obstacleSpeed), s0));
                hardGap = obstacleGap - (obstacleKind == Kind.Solid ? .25f : .45f);
            }
            freeTravel = Mathf.Max(0, hardGap);

            // ---- the junction ahead: lights, turns, room on the far side
            var node = SidCozyData.Nodes[to];
            float dn = Vector3.Distance(new Vector3(pos.x, 0, pos.z), node);
            bool junctionWait = false;
            // Release only after the tail has cleared the crossing, never after a timeout.
            if (heldNode != null && idx >= turnEnds)
            {
                var outDir = (SidCozyData.Nodes[to] - SidCozyData.Nodes[from]).normalized;
                float cleared = Vector3.Dot(pos - SidCozyData.Nodes[heldNode], outDir);
                if (cleared > SidTraffic.CrossHalf(heldNode, outDir, net.Adj) + HalfLength + .4f)
                { net.ReleaseJunction(heldNode, this); heldNode = null; }
            }
            // A reservation made several metres early must not survive a full
            // cycle when an obstruction prevents us reaching the line.
            // (whatever holds us up: a car admitted early that hasn't moved for seconds must not keep everyone else out)
            if (reserved && NoProgressFor > 4 && speed < .3f && dn > net.approach + HalfLength + 1 && !Overtaking)
            {
                reserved = false; net.ReleaseJunction(to,this);
            }
            if (!reserved && heldNode == null && !arriving && idx >= turnEnds && !Overtaking)
            {
                var inDir = (node - SidCozyData.Nodes[from]).normalized;
                float stopDistance = StopDistance(to, inDir);
                float toLine = Vector3.Dot(node - pos, inDir) - stopDistance;
                // brake for the line in good time, and ask for the junction early enough to roll through a green
                float braking = speed * speed / (2 * comfortBrake);
                if (toLine < Mathf.Max(15, braking + 10))
                {
                    if (upcoming == null) upcoming = ChooseNext(to, from, false);
                    bool red = SidSignal.MustStop(to, inDir, toLine, speed);
                    // a driver who waited at the line through a whole green (turning across a steady stream, say) goes as
                    // it turns red, like a real one: the junction is still only entered when nothing crossing is in it
                    lineWait = speed < .3f && toLine < 1.5f ? lineWait + dt : 0;
                    if (red && lineWait > 6f && toLine < 1f && SidSignal.JustTurnedRed(to, inDir, 1.5f)) red = false;
                    bool exit = upcoming != null && net.ExitClear(to, upcoming, this);
                    if (!exit && route == null && Time.time>=checkExitAt && !reserved)
                    {
                        checkExitAt = Time.time + 2f;
                        // Try every connected exit, not another random choice of the blocked one.
                        int load = int.MaxValue;
                        foreach (var alternative in net.Adj[to])
                        {
                            if (alternative == from && net.Adj[to].Count > 1) continue;
                            int n = net.LaneLoad(to,alternative);
                            if (n >= load || !net.ExitClear(to,alternative,this)) continue;
                            load = n; upcoming = alternative; pendingSignal = SignalFor(upcoming); exit = true;
                        }
                    }
                    // A follower cannot reserve a box while its own leader blocks the
                    // approach: that would make each wait permanently for the other.
                    bool approachClear = SidTraffic.StopLineReachable(toLine, freeTravel);
                    bool admitted = net.RequestJunction(to, this, !red && exit && approachClear && toLine < Mathf.Max(7, braking + 4), from, upcoming);
                    if (admitted) reserved = true;
                    else
                    {
                        acc = Mathf.Min(acc, Idm(speed, vDes, Mathf.Max(0, toLine), 0, .25f));
                        freeTravel = Mathf.Min(freeTravel, Mathf.Max(0, toLine));
                        // on a green with the way out clear, a person or car that stays put before the line is not a
                        // queue for the junction: it's in the way (the patience below goes round it)
                        junctionWait = approachClear || red || !exit || obstacleKind == Kind.Car || obstacleKind == Kind.None || obstacleStill < 4f;
                        if (toLine < 1 && obstacleGap > jamGap) BlockedBy = red ? "red light" : !exit ? "occupied exit" : "junction queue";
                    }
                }
            }
            InQueue = junctionWait || QueuedBehind();

            // ---- people: look out for them, and a fright for anyone who steps out right in front
            if (obstacleKind == Kind.Person && obstacleWho && !personOnCrosswalk && speed > 2.2f && Host &&
                obstacleGap < speed * speed / (2 * comfortBrake) + 1.5f && Time.time >= nextStartle)
            {
                nextStartle = Time.time + 3;
                CloseCalls++;
                Honk(true);
                SidRoadPeople.Startle(obstacleWho, transform);
            }
            // Traffic yields ahead, but a pedestrian stepping into a moving bumper still receives the impact.
            if (speed > .12f && Host)
            {
                var person = SidVehicleImpact.Pedestrian(transform, footprint, transform.forward, speed * dt);
                if (person)
                {
                    if (SidVehicleImpact.Bump(person, transform, transform.forward, speed, null))
                        SidAudio.PlayAt("bonk", transform.position, .65f);
                    speed = 0; acc = Mathf.Min(acc, 0);
                }
            }

            // ---- reaction: a driver standing still takes a moment to move off (each driver their own moment)
            if (Time.time < stayUntil && obstacleKind != Kind.None && obstacleSpeed < .3f && obstacleGap < 9) acc = Mathf.Min(acc, -comfortBrake);
            if (speed < .2f && acc > .05f) { goTimer += dt; if (goTimer < reaction) acc = 0; }
            else if (acc <= .05f) goTimer = 0;
            acc = Mathf.Clamp(acc, -EmergencyBrake, acceleration);
            bool braking2 = acc < -.6f || speed < 0.4f;
            speed = Mathf.Max(0, speed + acc * dt);

            // ---- patience: toot, go round, back up, turn round, and (unseen) start again elsewhere
            lastAcc = acc; lastVDes = vDes; why = "drove";
            if (Host && Manners(dt, junctionWait)) { why = "manners"; return; }

            float step = Mathf.Min(speed * dt, freeTravel);
            if (dt > 0 && step < speed * dt) speed = step / dt;
            var dir = to3.sqrMagnitude > 1e-4f ? to3.normalized : transform.forward;
            var np = pos + dir * Mathf.Min(step, to3.magnitude);
            np.y = Mathf.Lerp(pos.y, target.y, 1 - Mathf.Exp(-8 * dt));
            var rotation = speed > .05f ? Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(dir), 1 - Mathf.Exp(-6 * dt)) : transform.rotation;
            bool occupied = !SidVehiclePlacement.VehiclesClear(transform, footprint, np, rotation, .01f);
            if (visiting && arriving)
            {
                // a pull-in that can't finish is abandoned within a second or so
                bool held = occupied || (obstacleKind != Kind.None && obstacleGap < 1.5f && speed < .3f) || net.PersonNear(np, .9f);
                visitHeld = held ? visitHeld + dt : 0;
                if (visitHeld > 1.1f) { AbandonVisit(); return; }
            }
            bool jammed = !junctionWait && !InQueue && obstacleKind != Kind.Person && (occupied || freeTravel < .05f);
            blockedTime = jammed ? blockedTime + dt : 0;
            // a swerve wedged against another car: drop it (the way on stays) and let the usual unjamming work
            if (blockedTime > 3 && Overtaking && !OnStraight) EndPass();
            if (blockedTime > 3 && Time.time >= retryAt)
            {
                reverseLeft = 1.8f; speed = 0; blockedTime = 0; retryAt = Time.time + 10;
                why = "unjam"; BackUp(dt); return;
            }
            if (occupied) { why = "occupied"; speed = 0; BlockedBy = "occupied vehicle footprint"; SetLamps(true, signal, dt); return; }
            if (to3.magnitude <= step + 0.05f) { idx++; }
            transform.position = np;
            DistanceTravelled += Vector3.Distance(pos, np);
            if (Vector3.Distance(progressAnchor, np) > 1)
            { progressAnchor = np; progressAt = Time.time; }
            transform.rotation = rotation;
            spin += speed * dt / 0.335f * Mathf.Rad2Deg;      // the road-trip car's tyre radius (0.37 made the wheels skid)
            for (int i = 0; i < wheels.Length; i++) wheels[i].localRotation = Quaternion.Euler(spin, 0, 0);
            if (engine) engine.pitch = 0.75f + speed / 10f * 0.6f;
            // indicators: on for the last stretch before a turn, off once the turn is done; left to pull out and round
            // something, right to pull back in
            if (Overtaking) signal = idx < passReturnIdx ? passSide : -passSide;
            else if (arriving) signal = 1;
            else
            {
                if (signalOffAt >= 0 && idx >= signalOffAt) { signal = 0; signalOffAt = -1; }
                if (signalOffAt < 0 && pendingSignal != 0 && dn < 26f) signal = pendingSignal;
                if (signalOffAt < 0 && pendingSignal == 0 && signal != 0 && dn >= 26f && idx >= turnEnds) signal = 0;
            }
            SetLamps(braking2, signal, dt);
        }

        /// <summary>Where the front of the queue stops before junction 'node' (clear of its zebra crossing).</summary>
        float StopDistance(string node, Vector3 inDir) => Mathf.Max(net.approach + .5f,
            SidTraffic.CrosswalkStart(SidTraffic.CrossHalf(node, inDir, net.Adj)) + SidTraffic.CrosswalkWidth + HalfLength + .7f);

        /// <summary>Intelligent Driver Model acceleration for a gap (bumper to bumper, m) to something moving at leaderV
        /// along our way, with standstill distance s0. A gap of 99 or more means a free road.</summary>
        float Idm(float v, float vDes, float gap, float leaderV, float s0)
        {
            vDes = Mathf.Max(.5f, vDes);
            float free = acceleration * (1 - Mathf.Pow(v / vDes, 4));
            free = Mathf.Max(free, -comfortBrake * 1.3f);          // above the wanted speed (a bend ahead): ease off, don't stamp
            if (gap >= 98) return free;
            float dv = v - leaderV;
            float sStar = s0 + Mathf.Max(0, v * headway + v * dv / (2 * Mathf.Sqrt(acceleration * comfortBrake)));
            float s = Mathf.Max(gap, .05f);
            return free - acceleration * (sStar / s) * (sStar / s);
        }

        /// <summary>The speed this driver can carry now so as to take each bend ahead at a comfortable sideways pull.</summary>
        float CurveSpeed(Vector3 pos)
        {
            float best = 99, travelled = 0;
            var prevDir = Flat(transform.forward).normalized;
            var prev = pos;
            for (int i = idx; i < path.Count && travelled < 32; i++)
            {
                var d = path[i] - prev; d.y = 0;
                float l = d.magnitude;
                if (l < .05f) continue;
                var dir = d / l;
                travelled += l;
                if (i + 1 < path.Count)
                {
                    var n = path[i + 1] - path[i]; n.y = 0;
                    float ln = n.magnitude;
                    if (ln > .05f)
                    {
                        float angle = Vector3.Angle(dir, n / ln) * Mathf.Deg2Rad;
                        if (angle > .02f)
                        {
                            float radius = Mathf.Max(Mathf.Min(l, ln), .5f) / angle;
                            float vmax = Mathf.Clamp(Mathf.Sqrt(LateralGrip * radius), 4.2f, 20);
                            best = Mathf.Min(best, Mathf.Sqrt(vmax * vmax + 2 * comfortBrake * travelled));
                        }
                    }
                }
                prev = path[i]; prevDir = dir;
            }
            return best;
        }

        /// <summary>The car ahead is moving, or waiting in an ordinary queue itself, or someone is using a crossing.</summary>
        bool QueuedBehind()
        {
            if (obstacleKind == Kind.None || obstacleGap > 12) return false;
            if (obstacleSpeed > .6f) return true;
            // wait for whoever is using the crossing, but not for someone who just stands on it
            if (obstacleKind == Kind.Person) return personOnCrosswalk && obstacleStill < 5f;
            if (obstacleKind == Kind.Car && obstacleCar && obstacleCar.Parked) return false;
            // two cars each waiting for the other is a deadlock, not a queue (lets the stuck ladder act)
            if (obstacleKind == Kind.Car && obstacleCar && obstacleCar.obstacleCar == this && obstacleCar.Speed < .3f) return false;
            // whatever stands just before the stop line is waiting for the junction (a player at a red light, say)... but
            // someone who stays put there through the green is simply in the way
            if (OnStraight && !Overtaking)
            {
                var inDir = (SidCozyData.Nodes[to] - SidCozyData.Nodes[from]).normalized;
                float toLine = Vector3.Dot(SidCozyData.Nodes[to] - transform.position, inDir) - StopDistance(to, inDir);
                if (toLine - obstacleGap < 10)
                {
                    if (obstacleKind == Kind.Car || obstacleStill < 4f) return true;
                    if (SidSignal.At.TryGetValue(to, out var lamp) && lamp && lamp.State(SidSignal.Axis(inDir)) != 0) return true;
                }
            }
            if (obstacleKind == Kind.Car && obstacleCar)
                return !obstacleCar.Parked && (obstacleCar.InQueue || obstacleCar.Overtaking || obstacleCar.reverseLeft > 0 ||
                    obstacleCar.visiting || obstacleCar.Speed > .3f || obstacleCar.blockedFor < 1.5f && obstacleCar.NoProgressFor < 4);
            return false;
        }

        /// <summary>Something worth driving round: a parked or waiting car (a taxi at the kerb, a pulled-over car), a car
        /// that is itself stuck, a parked or stopped player car, a box in the road, or someone who stays standing in the
        /// road (not on a crossing).</summary>
        bool Overtakeable()
        {
            switch (obstacleKind)
            {
                case Kind.Car:
                    return obstacleCar && (obstacleCar.Parked || !obstacleCar.InQueue && !obstacleCar.visiting && !obstacleCar.Overtaking &&
                        obstacleCar.NoProgressFor > 5 && obstacleCar.Speed < .3f);
                case Kind.Vehicle: return obstacleStill > 1.5f;
                // someone standing on a crossing (not walking over it) is gone round too, only later
                case Kind.Person: return obstacleStill > (personOnCrosswalk ? 6f : 3.5f);
                case Kind.Solid: return obstacleStill > .5f;
            }
            return false;
        }

        /// <summary>The stuck ladder. True when the car was moved this frame (nothing more to do).</summary>
        bool Manners(float dt, bool junctionWait)
        {
            bool stopped = speed < .3f;
            bool blocked = stopped && !junctionWait && !InQueue && obstacleKind != Kind.None && obstacleGap < 6;
            blockedFor = blocked ? blockedFor + dt : 0;
            if (blocked)
            {
                if (obstacleKind == Kind.Person && obstacleWho)
                {
                    // a townsperson standing in the road steps aside after a polite toot; a player gets the toot
                    if (blockedFor > 1.1f)
                    {
                        if (SidRoadPeople.Movable(obstacleWho)) { Honk(false); SidRoadPeople.MakeWay(obstacleWho, transform, force: personOnCrosswalk); }
                        else if (blockedFor > 1.6f) Honk(false);
                    }
                }
                else if (obstacleKind == Kind.Vehicle && blockedFor > 2.2f) Honk(false);
                // a pass or a swerve that ran into something after all: give it up, back to our lane, think again
                if (Overtaking && blockedFor > 3f && obstacleStill > 1f)
                {
                    // (in a junction the swerve stays the way on, and the next try starts from where we are)
                    if (OnStraight) ReplanRun(1 - net.approach / EdgeLength); else EndPass();
                    blockedFor = patience; nextPassTry = Time.time + .5f; passNote = "gave up the pass";
                    return false;
                }
                // nose to nose with a car that is waiting for us: one of the two (always the same one) backs off a little
                if (obstacleKind == Kind.Car && obstacleCar && obstacleCar.obstacleCar == this && blockedFor > 3f &&
                    serial > obstacleCar.serial && Time.time >= retryAt)
                { reverseLeft = 1.6f; retryAt = Time.time + 6; blockedFor = 0; return true; }
                // go round: through the other lane on a straight; otherwise (in a junction, by the stop line, someone standing
                // in the middle) steer round it along our own way
                if (blockedFor > patience && Time.time >= nextPassTry && Overtakeable())
                {
                    nextPassTry = Time.time + .7f;
                    if (OnStraight && TryOvertake()) return true;
                    if (reverseLeft > 0) return true;
                    string overtakeNote = OnStraight ? passNote + "; " : "";
                    bool round = TryDetour();
                    passNote = overtakeNote + passNote;
                    if (round) return true;
                    if (reverseLeft > 0) return true;
                }
            }
            if (!Ambient) return false;
            // Out of everyone's sight a car that cannot get on is quietly put back on a free street (GTA's population
            // recycling); in sight it first tries turning round; a car stuck in sight for very long shrinks away.
            float stuck = Mathf.Max(blockedFor, NoProgressFor > 40 ? NoProgressFor - 22 : 0);
            if (stuck > 14 && Time.time >= nextRespawnTry)
            {
                nextRespawnTry = Time.time + 1.5f;
                if (!net.Observed(transform.position)) return Respawn();
                if (stuck > 22 && TryUTurnHere()) return true;
                // the very last resort, and not while the player is looking right at it (unless it's been minutes)
                if (NoProgressFor > 75 && (!net.InView(transform.position) || NoProgressFor > 180)) { StartVanish(); return true; }
            }
            return false;
        }

        /// <summary>Plan a pass of what stands in our lane ahead (and anything parked close behind it) through the other
        /// lane, if that lane is free all the way and the pass ends well before the next junction.</summary>
        string passNote = "";
        bool TryOvertake()
        {
            if (reserved || heldNode != null || Overtaking || visiting) { passNote = "busy"; return false; }
            if (!net.PlanPass(transform, footprint, HalfWidth, HalfLength, from, to, obstacleKind == Kind.Solid ? obstacleCollider : null, out var plan))
            { passNote = "no plan"; return false; }
            var pa = SidCozyData.Nodes[from]; var pb = SidCozyData.Nodes[to];
            var dir = (pb - pa).normalized; var right = Vector3.Cross(Vector3.up, dir);
            float len = Vector3.Distance(pa, pb);
            float sCar = Vector3.Dot(transform.position - pa, dir);
            float lane = net.LaneFor(from, to);
            float sOut = plan.end + HalfLength + 2.2f, sBack = sOut + 5.5f;
            float limit = len - StopDistance(to, dir) + .5f;          // back in lane by the time we'd stop for the light
            if (arriving) limit = Mathf.Min(limit, stopT * len - 4);
            if (sBack > limit) { passNote = "too near the end " + sBack.ToString("F0") + ">" + limit.ToString("F0"); return false; }
            // room to swing out before reaching it: back up a little first if we stopped too close
            float room = plan.start - HalfLength - .3f - sCar;
            // (couldn't back up: something close behind) a sharper swing out at a crawl, each pose still checked
            bool tight = Time.time - backBlockedAt < 8;
            if (room < (tight ? 1.4f : 2.6f))
            {
                if (Time.time >= retryAt && room > -.5f) { reverseLeft = Mathf.Clamp(3.2f - room, .8f, 3f); retryAt = Time.time + 4; backGap = .7f; }
                passNote = "backing " + room.ToString("F1"); return false;
            }
            if (!net.OncomingClear(from, to, sCar - 4, sBack + 8, transform)) { passNote = "oncoming"; return false; }
            float rampIn = Mathf.Clamp(room, tight ? 1.6f : 2.6f, 9f);
            var pts = new List<Vector3>();
            int returnIdx = -1, endIdx = -1;
            float Lat(float s)
            {
                if (s < sCar + rampIn) return Mathf.Lerp(lane, plan.lateral, Mathf.SmoothStep(0, 1, (s - sCar) / rampIn));
                if (s < sOut) return plan.lateral;
                if (s < sBack) return Mathf.Lerp(plan.lateral, lane, Mathf.SmoothStep(0, 1, (s - sOut) / (sBack - sOut)));
                return lane;
            }
            var prevP = transform.position;
            for (float s = sCar + 1.1f; ; s += 1.1f)
            {
                bool last = s >= sBack;
                if (last) s = sBack;
                var p = pa + dir * s + right * Lat(s);
                p.y = SidVehiclePlacement.Ground(p, out float h) ? h : transform.position.y;
                var tangent = Flat(p - prevP);
                float yaw = Quaternion.LookRotation(tangent).eulerAngles.y;
                if (!SidVehiclePlacement.PassPose(transform, footprint, p, Quaternion.Euler(0, yaw, 0)) ||
                    s - sCar > 2.5f && !SidVehiclePlacement.VehiclesClear(transform, footprint, p, Quaternion.Euler(0, yaw, 0), .3f, allowSeparation: true)) { passNote = "pose " + (s - sCar).ToString("F1") + " lat " + Lat(s).ToString("F2") + " " + SidVehiclePlacement.PassPoseWhy; return false; }
                if (returnIdx < 0 && s >= sOut) returnIdx = pts.Count;
                pts.Add(p); prevP = p;
                if (last) break;
            }
            if (!SweepClear(pts)) { passNote = "pose " + SidVehiclePlacement.PassPoseWhy; return false; }
            endIdx = pts.Count - 1;
            float t1 = 1 - net.approach / len;
            if (arriving) t1 = Mathf.Min(t1, stopT);
            float tb = sBack / len;
            if (t1 > tb + .01f) for (int i = 1; i <= 3; i++) pts.Add(Lane(from, to, Mathf.Lerp(tb, t1, i / 3f), out _));
            EndPass();
            path.Clear(); path.AddRange(pts); idx = 0; turnEnds = 0;
            passReturnIdx = Mathf.Max(0, returnIdx); passEndIdx = endIdx;
            net.Passing[this] = (from, to);
            blockedFor = 0; nextPassTry = Time.time + 2; passSide = -1;
            Overtakes++; passNote = "passing";
            return true;
        }

        void EndPass()
        {
            if (passEndIdx < 0) return;
            passEndIdx = passReturnIdx = -1;
            if (net) net.Passing.Remove(this);
            if (signal != 0 && !arriving) signal = 0;
        }

        // ------------------------------------------------------------ steering round
        int passSide = -1;                       // the side a pass or detour swings out to: -1 left, +1 right
        readonly List<Vector3> detourPoly = new List<Vector3>(), detourPts = new List<Vector3>();
        readonly List<float> detourS = new List<float>(), detourAt = new List<float>();
        float detourHoldEnd, detourEnd, detourLat, stayUntil, backGap = .01f, lineWait, backBlockedAt = -99;
        string why = ""; float lastAcc, lastVDes;           // (checks: what the driver did last frame)
        static Vector3 Flat0(Vector3 v) { v.y = 0; return v; }

        /// <summary>What stands in our way, as a flat box: centre, rotation and half extents.</summary>
        bool ObstacleBox(out Vector3 centre, out Quaternion rotation, out Vector3 half)
        {
            centre = default; rotation = Quaternion.identity; half = default;
            if (obstacleWho)
                foreach (var u in nearby)
                    if (u.who == obstacleWho) { centre = u.position + u.rotation * u.body.center; rotation = u.rotation; half = u.body.extents; return true; }
            if (obstacleCollider) { var bb = obstacleCollider.bounds; centre = bb.center; half = bb.extents; return true; }
            return false;
        }

        void PolyLengths()
        {
            detourS.Clear(); float s = 0;
            for (int i = 0; i < detourPoly.Count; i++)
            {
                if (i > 0) s += Flat0(detourPoly[i] - detourPoly[i - 1]).magnitude;
                detourS.Add(s);
            }
        }
        float PolyLength => detourS[detourS.Count - 1];
        Vector3 PolyAt(float s)
        {
            s = Mathf.Clamp(s, 0, PolyLength);
            for (int i = 1; i < detourPoly.Count; i++)
                if (detourS[i] >= s)
                {
                    float l = detourS[i] - detourS[i - 1];
                    return Vector3.Lerp(detourPoly[i - 1], detourPoly[i], l > 1e-4f ? (s - detourS[i - 1]) / l : 1);
                }
            return detourPoly[detourPoly.Count - 1];
        }
        /// <summary>Direction of the way at s, smoothed over a metre or so each side (turns are polylines).</summary>
        Vector3 PolyDir(float s) => Flat(PolyAt(s + .9f) - PolyAt(s - .9f)).normalized;
        float PolyProject(Vector3 p, out float lateral)
        {
            float best = float.MaxValue, at = 0;
            var q = Flat0(p);
            for (int i = 1; i < detourPoly.Count; i++)
            {
                var a = Flat0(detourPoly[i - 1]); var d = Flat0(detourPoly[i]) - a;
                float f = Mathf.Clamp01(Vector3.Dot(q - a, d) / Mathf.Max(1e-4f, d.sqrMagnitude));
                float e = (q - (a + d * f)).sqrMagnitude;
                if (e < best) { best = e; at = Mathf.Lerp(detourS[i - 1], detourS[i], f); }
            }
            lateral = Vector3.Dot(Flat0(p - PolyAt(at)), Vector3.Cross(Vector3.up, PolyDir(at)));
            return at;
        }
        /// <summary>The look-ahead a driver does every moment (<see cref="ScanLane"/>), done once along a planned way: nothing
        /// standing still on it that the car would run into (a parked car's real body, a post, a box).</summary>
        bool SweepClear(List<Vector3> pts)
        {
            var origin = transform.position; var facing = transform.rotation;
            var ext = new Vector3(Mathf.Max(.1f, HalfWidth - .04f), .58f, Mathf.Max(.1f, HalfLength - .04f));
            SidVehiclePlacement.RoadUsersNear(transform, 40, sweepUsers);
            foreach (var target in pts)
            {
                var delta = Flat0(target - origin); float length = delta.magnitude;
                if (length < .015f) continue;
                var dir = delta / length; var along = Quaternion.LookRotation(dir);
                int hits = Physics.BoxCastNonAlloc(origin + Vector3.up, ext, dir, sweepHits, along, length, Mask, QueryTriggerInteraction.Ignore);
                for (int h = 0; h < hits; h++)
                {
                    var hit = sweepHits[h];
                    if (!hit.collider || hit.normal.y > .65f || SidVehiclePlacement.IsGround(hit.collider) || hit.transform.IsChildOf(transform)) continue;
                    if (hit.distance <= 0 && hit.point == Vector3.zero) continue;      // touching at the start: where we are now
                    SidVehiclePlacement.PassPoseWhy = "sweep " + hit.collider.name; return false;
                }
                for (float at = .5f; at < length + .25f; at += .5f)
                {
                    var pose = origin + dir * Mathf.Min(at, length);
                    var rot = Quaternion.RotateTowards(facing, along, at * 45);
                    foreach (var u in sweepUsers)
                    {
                        if (u.Person) continue;
                        bool moving = u.who && (u.who.TryGetComponent<SidTrafficCar>(out var t) && t.enabled ? Mathf.Abs(t.Speed) > .5f
                            : u.who.TryGetComponent<SidVehicle>(out var v) && Mathf.Abs(v.Speed) > .5f);
                        if (moving || (u.position - pose).sqrMagnitude > 36) continue;
                        if (SidVehiclePlacement.Intersects(footprint, pose, rot, u)) { SidVehiclePlacement.PassPoseWhy = "sweep " + u.label; return false; }
                    }
                }
                origin = target; facing = along;
            }
            return true;
        }
        readonly List<SidVehiclePlacement.RoadUser> sweepUsers = new List<SidVehiclePlacement.RoadUser>();

        bool PersonIn(Vector3 p, Quaternion q)
        {
            var shape = SidVehiclePlacement.Scaled(footprint, transform);
            var person = new Bounds(Vector3.up * .8f, new Vector3(.65f, 1.6f, .65f));
            foreach (var u in nearby)
                if (u.Person && Mathf.Abs(u.position.y - p.y) < 3 && SidVehiclePlacement.Penetration(shape, p, q, person, u.position, Quaternion.identity, .55f) > 0) return true;
            return false;
        }

        /// <summary>Plan a swerve round the box along the way we know (detourPoly). 1: planned (detourPts); 2: the way we
        /// know ends before we would be round it; 0: no room (or too close: then a little back-up is asked for).</summary>
        int PlanDetour(Vector3 oc, Quaternion orot, Vector3 oh, out string reason)
        {
            float sC = PolyProject(oc, out float latC);
            var d = PolyDir(sC); var n = Vector3.Cross(Vector3.up, d);
            var r = Flat0(orot * Vector3.right).normalized; var f = Flat0(orot * Vector3.forward).normalized;
            float depth = Mathf.Abs(Vector3.Dot(d, r)) * oh.x + Mathf.Abs(Vector3.Dot(d, f)) * oh.z;
            float across = Mathf.Abs(Vector3.Dot(n, r)) * oh.x + Mathf.Abs(Vector3.Dot(n, f)) * oh.z;
            // where our body is alongside it, and how far across we must be to clear it with room to spare
            var body = SidVehiclePlacement.Scaled(footprint, transform).extents;
            float hold0 = sC - depth - body.z - .4f, hold1 = sC + depth + body.z + .7f;
            float clear = body.x + across + .85f;
            // in a turn the way can curl back past it: stay out until the way itself is well clear of it
            for (float t = sC; t < PolyLength && Flat0(PolyAt(t) - oc).magnitude < clear + body.z; t += .5f)
                hold1 = Mathf.Max(hold1, t + body.z + .7f);
            var options = new List<float> { latC - clear, latC + clear, latC - clear - .6f, latC + clear + .6f };
            options.Sort((x, y) => Mathf.Abs(x).CompareTo(Mathf.Abs(y)));        // the smallest swerve first
            bool needMore = false; float short_ = 0; reason = "no room";
            foreach (float L in options)
            {
                // a comfortable swing out wants some room; a sharper one is tried when there's less (each pose is checked)
                float comfortable = Mathf.Max(3f, 1.8f * Mathf.Abs(L)),
                    rampIn = Time.time - backBlockedAt < 8 ? Mathf.Max(1.5f, .8f * Mathf.Abs(L)) : Mathf.Max(2f, 1.2f * Mathf.Abs(L));
                if (hold0 < comfortable && short_ == 0) short_ = comfortable - hold0;     // (for the smallest swerve)
                if (hold0 < rampIn) continue;
                float start = Mathf.Max(0, hold0 - Mathf.Max(rampIn, 7f));
                float rampOut = Mathf.Max(5f, 2.2f * Mathf.Abs(L)), end = hold1 + rampOut;
                if (end > PolyLength - .2f) { needMore = true; continue; }
                float Lat(float s) => s < hold0 ? L * Mathf.SmoothStep(0, 1, (s - start) / (hold0 - start)) :
                    s < hold1 ? L : L * (1 - Mathf.SmoothStep(0, 1, (s - hold1) / rampOut));
                detourPts.Clear(); detourAt.Clear();
                for (float s = .9f; ; s += .9f)
                {
                    bool last = s >= end; if (last) s = end;
                    var p = PolyAt(s) + Vector3.Cross(Vector3.up, PolyDir(s)) * Lat(s);
                    p.y = SidVehiclePlacement.Ground(p, out float h) ? h : transform.position.y;
                    detourPts.Add(p); detourAt.Add(s);
                    if (last) break;
                }
                // every pose on the way, facing both where it came from and where it heads next (the car turns somewhere
                // in between), with a little more room from people, and from cars further on, than a pass gets: a swerve
                // is sharper than the car will drive it (cars already alongside, parked at the kerb, keep the usual room)
                bool ok = SweepClear(detourPts);
                if (!ok && reason == "no room") reason = "no room (L " + L.ToString("F1") + ": " + SidVehiclePlacement.PassPoseWhy + ")";
                for (int i = 0; i < detourPts.Count && ok; i++)
                {
                    var p = detourPts[i];
                    var back = Quaternion.LookRotation(Flat(p - (i > 0 ? detourPts[i - 1] : transform.position)));
                    var ahead = i + 1 < detourPts.Count ? Quaternion.LookRotation(Flat(detourPts[i + 1] - p)) : back;
                    foreach (var q in new[] { back, ahead })
                    {
                        bool person = false;
                        if (!SidVehiclePlacement.PassPose(transform, footprint, p, q) || (person = PersonIn(p, q)) ||
                            detourAt[i] > 2.5f && !SidVehiclePlacement.VehiclesClear(transform, footprint, p, q, .3f, allowSeparation: true))
                        {
                            if (reason == "no room") reason = "no room (L " + L.ToString("F1") + " at " + detourAt[i].ToString("F1") + ": " + (person ? "person" : SidVehiclePlacement.PassPoseWhy) + ")";
                            ok = false; break;
                        }
                    }
                }
                if (!ok) continue;
                detourHoldEnd = hold1; detourEnd = end; detourLat = L;
                return 1;
            }
            if (needMore) { reason = "needs the junction"; return 2; }
            if (short_ > .3f)
            {
                // stopped too close to swing out: back up a little first
                if (Time.time >= retryAt) { reverseLeft = Mathf.Clamp(short_ + .3f, .8f, 3f); retryAt = Time.time + 4; backGap = .7f; }
                reason = "backing " + short_.ToString("F1") + " / " + reason;
            }
            return 0;
        }

        /// <summary>Steer round something that stays put in our way (someone standing in the road or on a crossing, a car
        /// stopped across the lane, a box), on a straight or in the middle of a junction: our own way bends out to the side
        /// that is free, just far enough to clear it, and back again. Close to the end of a street the bend carries on
        /// through the junction ahead, once the light and the junction let us in.</summary>
        bool TryDetour()
        {
            if (visiting || Overtaking || pullOver || reverseLeft > 0 || path.Count == 0) { passNote = "detour: busy"; return false; }
            SidVehiclePlacement.RoadUsersNear(transform, 32, nearby);
            if (!ObstacleBox(out var oc, out var orot, out var oh)) { passNote = "detour: nothing to measure"; return false; }
            bool straight = OnStraight;
            float sCar = straight ? EdgeT() * EdgeLength : 0;
            detourPoly.Clear(); detourPoly.Add(transform.position);
            for (int i = idx; i < path.Count; i++) detourPoly.Add(path[i]);
            PolyLengths();
            int planned = PlanDetour(oc, orot, oh, out var reason);
            bool extended = false;
            if (planned == 2 && straight && heldNode == null && !arriving &&
                upcoming != null && upcoming != from && net.ValidEdge(to, upcoming))
            {
                TurnPoints(to, from, upcoming, p => { if (SidVehiclePlacement.Ground(p, out float h)) p.y = h; detourPoly.Add(p); });
                PolyLengths();
                extended = true;
                planned = PlanDetour(oc, orot, oh, out reason);
            }
            if (planned != 1) { passNote = "detour: " + reason; return false; }
            // swinging out over the middle of the street: nothing may be coming the other way
            if (straight && detourLat + net.LaneFor(from, to) - HalfWidth < .2f &&
                !net.OncomingClear(from, to, sCar - 4, sCar + Mathf.Min(detourEnd, EdgeLength - sCar) + 8, transform))
            { passNote = "detour: oncoming"; return false; }
            if (extended)
            {
                var node = SidCozyData.Nodes[to]; var inDir = (node - SidCozyData.Nodes[from]).normalized;
                float toLine = Vector3.Dot(node - transform.position, inDir) - StopDistance(to, inDir);
                bool red = SidSignal.MustStop(to, inDir, toLine, 0);
                if (!reserved && !net.RequestJunction(to, this, !red && net.ExitClear(to, upcoming, this), from, upcoming))
                { passNote = "detour: waiting for the junction"; return false; }
                reserved = true;
                var before = path.GetRange(idx, path.Count - idx);
                PlanNext();                                  // the turn after this street, holding the junction
                path.InsertRange(0, before); idx = 0;
                turnEnds += before.Count; if (signalOffAt >= 0) signalOffAt += before.Count;
            }
            // the new way: round it, then on along the rest of the way we were going
            int firstKept = -1;
            for (int k = idx; k < path.Count; k++)
            {
                int pi = k - idx + 1;
                if (pi >= detourS.Count || detourS[pi] > detourEnd + .3f) { firstKept = k; break; }
            }
            int Map(int t)
            {
                if (t <= idx) return 0;
                if (firstKept >= 0 && t >= firstKept) return detourPts.Count + (t - firstKept);
                float sT = detourS[Mathf.Clamp(t - idx, 0, detourS.Count - 1)];
                int c = 0; while (c < detourAt.Count && detourAt[c] <= sT + .01f) c++;
                return c;
            }
            int newTurnEnds = Map(turnEnds), newSignalOff = signalOffAt >= 0 ? Map(signalOffAt) : -1;
            var rest = firstKept >= 0 ? path.GetRange(firstKept, path.Count - firstKept) : new List<Vector3>();
            path.Clear(); path.AddRange(detourPts); path.AddRange(rest);
            idx = 0; turnEnds = newTurnEnds; signalOffAt = newSignalOff;
            int back = 0; while (back < detourAt.Count && detourAt[back] < detourHoldEnd) back++;
            passReturnIdx = back; passEndIdx = detourPts.Count - 1; passSide = detourLat < 0 ? -1 : 1;
            if (straight && !extended && detourLat + net.LaneFor(from, to) - HalfWidth < .2f) net.Passing[this] = (from, to);
            blockedFor = 0; nextPassTry = Time.time + 2;
            Detours++; passNote = "detour" + (extended ? " through the junction" : straight ? "" : " in the junction");
            return true;
        }

        /// <summary>The way on is blocked for good and someone is watching: turn round in the street (the other lane
        /// must be free) and drive back the way we came.</summary>
        bool TryUTurnHere()
        {
            if (!OnStraight || reserved || heldNode != null || Overtaking || !Ambient) return false;
            var pa = SidCozyData.Nodes[from]; var pb = SidCozyData.Nodes[to];
            var dir = (pb - pa).normalized; var right = Vector3.Cross(Vector3.up, dir);
            float len = Vector3.Distance(pa, pb);
            float s = Vector3.Dot(transform.position - pa, dir);
            if (s < 14 || s > len - 14) return false;
            foreach (var c in net.Cars)
            {
                if (!c || c == this || c.From != to || c.To != from) continue;
                float sc = Vector3.Dot(c.transform.position - pa, dir);
                if (sc > s - 8 && sc < s + 30) return false;
            }
            float lane = net.LaneFor(from, to);
            float depth = Mathf.Clamp(obstacleGap - 1.2f, 2f, 4.2f);
            var c0 = pa + dir * s;
            // from wherever across the street we are now (out of our lane after a pass given up, say) to the other lane
            float l0 = Vector3.Dot(transform.position - pa, right), mid = (l0 - lane) * .5f, swing = (l0 + lane) * .5f;
            if (Vector3.Dot(transform.forward, dir) < .9f) return false;           // only from facing along the street
            var pts = new List<Vector3>();
            for (int i = 1; i <= 10; i++)
            {
                float a = Mathf.PI * i / 10f;
                var p = c0 + right * (mid + swing * Mathf.Cos(a)) + dir * depth * Mathf.Sin(a);
                p.y = SidVehiclePlacement.Ground(p, out float h) ? h : transform.position.y;
                pts.Add(p);
            }
            // each point facing the way in, the way on and the way before that: the car's heading lags in a tight turn
            Vector3 At(int i) => i < 0 ? transform.position - transform.forward * (-i) : pts[Mathf.Min(i, pts.Count - 1)];
            for (int i = 0; i < pts.Count; i++)
                for (int k = -2; k <= 0; k++)
                {
                    var heading = Flat(At(i + k + 1) - At(i + k));
                    if (k == 0 && i + 1 >= pts.Count) continue;
                    if (!SidVehiclePlacement.PassPose(transform, footprint, pts[i], Quaternion.LookRotation(heading))) return false;
                }
            EndPass();
            path.Clear(); path.AddRange(pts); idx = 0; turnEnds = path.Count;
            (from, to) = (to, from);
            float t0 = Mathf.Clamp01(1 - s / len), t1 = 1 - net.approach / len;
            if (t1 > t0 + .02f) for (int i = 1; i <= 4; i++) path.Add(Lane(from, to, Mathf.Lerp(t0, t1, i / 4f), out _));
            upcoming = null; pendingSignal = 0; signal = -1; signalOffAt = turnEnds;
            blockedFor = 0; progressAt = Time.time; progressAnchor = transform.position;
            UTurns++;
            return true;
        }

        /// <summary>Out of sight: start again on a free street somewhere nobody is looking.</summary>
        bool Respawn()
        {
            if (!net.FindHiddenLane(rng, out var a, out var b, out var t, out var at)) return false;
            if (reserved) net.ReleaseJunction(to, this);
            if (heldNode != null) net.ReleaseJunction(heldNode, this);
            net.Forget(this);
            Rejoin(a, b, t, at);
            Respawns++;
            return true;
        }

        /// <summary>The last resort for a car stuck in plain sight for over a minute: it shrinks away (as on Summer's tour)
        /// and comes back on a free street out of sight.</summary>
        void StartVanish()
        {
            vanishing = true; hidden = false; vanishT = 0; baseScale = transform.localScale;
            if (reserved) net.ReleaseJunction(to, this);
            if (heldNode != null) net.ReleaseJunction(heldNode, this);
            reserved = false; heldNode = null;
            net.Forget(this);
            SidVehiclePlacement.Forget(transform);
            if (body) body.enabled = false;
            SetLamps(false, 0, 0);
            if (engine) engine.volume = 0;
            Vanishes++;
        }
        void Vanish(float dt)
        {
            if (!hidden)
            {
                vanishT += dt;
                float k = Mathf.Clamp01(vanishT / .4f);
                transform.localScale = baseScale * Mathf.Max(.001f, 1 - Mathf.SmoothStep(0, 1, k));
                if (k >= 1) hidden = true;
                return;
            }
            if (Time.time < nextRespawnTry) return;
            nextRespawnTry = Time.time + 1;
            if (!net.FindHiddenLane(rng, out var a, out var b, out var t, out var at)) return;
            transform.localScale = baseScale;
            if (body) body.enabled = true;
            vanishing = hidden = false;
            Rejoin(a, b, t, at);
        }

        void SetLamps(bool brake, int sig, float dt)
        {
            blinkT += dt;
            bool on = (blinkT % 0.8f) < 0.42f;
            if (brakeLights != null) foreach (var l in brakeLights) if (l.activeSelf != brake) l.SetActive(brake);
            if (leftLights != null) foreach (var l in leftLights) { bool v = (sig < 0 || sig == 2) && on; if (l.activeSelf != v) l.SetActive(v); }
            if (rightLights != null) foreach (var l in rightLights) { bool v = sig > 0 && on; if (l.activeSelf != v) l.SetActive(v); }
        }

        /// <summary>Speed allowed by whatever is ahead: other cars, the player, people.</summary>
        public float ProjectedRadius(Vector3 axis) => Mathf.Abs(Vector3.Dot(transform.right, axis)) * HalfWidth + Mathf.Abs(Vector3.Dot(transform.forward, axis)) * HalfLength;

        // Keep the next waypoint and any held junction while making room to turn.
        void BackUp(float dt)
        {
            float step = Mathf.Min(reverseLeft, 1.25f * dt);
            var rear = transform.position - transform.forward * (step + .35f);
            SidVehiclePlacement.RoadUsersNear(transform, 9, nearby);
            var shape = SidVehiclePlacement.Scaled(footprint, transform);
            bool clear = true;
            foreach (var user in nearby)
                if (SidVehiclePlacement.Intersects(shape, rear, transform.rotation, user)) { clear = false; break; }
            // Only the strip swept behind the rear bumper is new ground.
            // A car tight against the nose must still be able to separate.
            var bumper = transform.position + transform.rotation * (shape.center - Vector3.forward * shape.extents.z);
            var half = new Vector3(shape.extents.x, shape.extents.y * .6f, .05f);
            int hits = Physics.BoxCastNonAlloc(bumper, half, -transform.forward, sweepHits, transform.rotation, step + .35f, Mask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < hits; i++)
            {
                var hit = sweepHits[i];
                if (hit.collider && !hit.transform.IsChildOf(transform) && hit.normal.y < .65f && !SidVehiclePlacement.IsGround(hit.collider))
                    clear = false;
            }
            var edge = bumper - transform.forward * (step + .35f);
            var side = transform.right * shape.extents.x;
            if (clear && SidVehiclePlacement.RoadAt(edge + side) && SidVehiclePlacement.RoadAt(edge - side) &&
                // (backing up for room to swing out keeps room from a car behind too: the tail swings as we turn)
                SidVehiclePlacement.VehiclesClear(transform, footprint, transform.position - transform.forward * step,
                    transform.rotation, backGap, allowSeparation: true))
            {
                transform.position -= transform.forward * step;
                reverseLeft -= step;
                spin -= step / .335f * Mathf.Rad2Deg;
                foreach (var wheel in wheels) wheel.localRotation = Quaternion.Euler(spin, 0, 0);
                BlockedBy = "reversing";
            }
            else { if (backGap > .1f) backBlockedAt = Time.time; reverseLeft = 0; }
            // backed up to make room: stay there a moment rather than creep straight back up to what we backed away from
            if (reverseLeft <= 1e-4f) { if (backGap > .1f) stayUntil = Time.time + 4f; backGap = .01f; }
            nextScan = 0;
            SetLamps(true, signal, dt);
        }

        // ------------------------------------------------------------ looking ahead
        /// <summary>Sweep the car's own body along the path it is about to drive: the nearest thing it would touch (a car,
        /// a person, a solid) and how far away that is, bumper to bumper. People walking towards the path are counted
        /// where they will be when the car gets there, so a driver slows for someone about to cross.</summary>
        void ScanLane()
        {
            float v = speed;
            float horizon = Mathf.Max(12f, v * v / (2 * comfortBrake) + v * 1.6f + 8f);
            SidVehiclePlacement.RoadUsersNear(transform,horizon+7,nearby);
            obstacleGap = 99; nearestObstacle = null; obstacleKind = Kind.None; obstacleWho = null; obstacleCollider = null;
            obstacleCar = null; obstacleSpeed = 0; personOnCrosswalk = false;
            var origin = transform.position; var facing = transform.rotation;
            float travelled = 0;
            // Measure headway along the actual polyline. A tangent projected through a corner
            // sees lawful queues on other arms as though they were stopped in our lane.
            var ext = new Vector3(Mathf.Max(.1f,HalfWidth-.04f),.58f,Mathf.Max(.1f,HalfLength-.04f));
            for (int i=idx; i<path.Count && travelled < horizon; i++)
            {
                var delta = path[i] - origin; delta.y = 0;
                float segment = delta.magnitude;
                if (segment < .015f) continue;
                var dir = delta/segment; var along = Quaternion.LookRotation(dir);
                float length = Mathf.Min(segment,horizon-travelled);
                int hits = Physics.BoxCastNonAlloc(origin+Vector3.up,ext,dir,sweepHits,along,length,Mask,QueryTriggerInteraction.Ignore);
                for (int h=0;h<hits;h++)
                {
                    var hit = sweepHits[h]; if (!hit.collider || hit.normal.y>.65f || SidVehiclePlacement.IsGround(hit.collider)) continue;
                    if (hit.transform.IsChildOf(transform)) continue;
                    float gap = Mathf.Max(0,travelled+hit.distance);
                    if (gap<obstacleGap) SetSolid(gap, hit.collider, dir);
                }
                float prev = 0;
                for (float d=.5f;;d+=1f)
                {
                    float at=Mathf.Min(d,length);
                    if (travelled + at > obstacleGap + .5f) break;
                    int found = Touch(origin, dir, facing, along, at, travelled);
                    if (found >= 0)
                    {
                        // home in on the first touching distance
                        float lo = prev, hi = at;
                        for (int k = 0; k < 6; k++)
                        {
                            float mid = (lo + hi) * .5f;
                            int f = Touch(origin, dir, facing, along, mid, travelled);
                            if (f >= 0) { hi = mid; found = f; } else lo = mid;
                        }
                        float gap = travelled + lo;
                        if (gap < obstacleGap) SetUser(gap, nearby[found], dir);
                        break;
                    }
                    prev = at;
                    if (at>=length) break;
                }
                travelled += length;
                if (travelled>obstacleGap+.5f) break;
                origin = path[i]; facing=along;
            }
        }

        int Touch(Vector3 origin, Vector3 dir, Quaternion facing, Quaternion along, float at, float travelled)
        {
            var pose = origin + dir * at;
            var rot = Quaternion.RotateTowards(facing, along, at * 45);
            float tau = Mathf.Clamp((travelled + at) / Mathf.Max(speed, 2.5f), 0, 1.6f);
            for (int b = 0; b < nearby.Count; b++)
            {
                var user = nearby[b];
                if ((user.position - pose).sqrMagnitude < 36 && SidVehiclePlacement.Intersects(footprint, pose, rot, user)) return b;
                if (user.Person && user.velocity.sqrMagnitude > .04f)
                {
                    // where this person will be by the time we get there
                    var ahead = user; ahead.position += new Vector3(user.velocity.x, 0, user.velocity.z) * tau;
                    if ((ahead.position - pose).sqrMagnitude < 36 && SidVehiclePlacement.Intersects(footprint, pose, rot, ahead)) return b;
                }
            }
            return -1;
        }

        void SetUser(float gap, SidVehiclePlacement.RoadUser user, Vector3 dir)
        {
            obstacleGap = gap; nearestObstacle = user.label; obstacleWho = user.who; obstacleCollider = null; obstacleCar = null;
            if (user.Person)
            {
                obstacleKind = Kind.Person;
                obstacleSpeed = Vector3.Dot(user.velocity, dir);
                personOnCrosswalk = SidSignal.OnCrosswalk(user.position);
            }
            else if (user.who && user.who.TryGetComponent<SidTrafficCar>(out var car) && car.enabled)
            {
                obstacleKind = Kind.Car; obstacleCar = car;
                obstacleSpeed = car.Speed * Vector3.Dot(car.transform.forward, dir);
            }
            else if (user.who && user.who.TryGetComponent<SidVehicle>(out var vehicle))
            {
                obstacleKind = Kind.Vehicle;
                obstacleSpeed = vehicle.Speed * Vector3.Dot(vehicle.transform.forward, dir);
            }
            else { obstacleKind = Kind.Vehicle; obstacleSpeed = 0; }
        }

        void SetSolid(float gap, Collider c, Vector3 dir)
        {
            obstacleGap = gap; nearestObstacle = c.name; obstacleCollider = c; obstacleCar = null; personOnCrosswalk = false;
            var vehicle = c.GetComponentInParent<SidVehicle>();
            if (vehicle) { obstacleKind = Kind.Vehicle; obstacleWho = vehicle.transform; obstacleSpeed = vehicle.Speed * Vector3.Dot(vehicle.transform.forward, dir); return; }
            var player = c.GetComponentInParent<SidPlayer>();
            if (player) { obstacleKind = Kind.Person; obstacleWho = player.transform; obstacleSpeed = 0; personOnCrosswalk = SidSignal.OnCrosswalk(player.transform.position); return; }
            var town = c.GetComponentInParent<SidTownCar>();
            obstacleKind = town ? Kind.Vehicle : Kind.Solid;
            obstacleWho = town ? town.transform : c.transform;
            obstacleSpeed = 0;
        }

        void OnDestroy()
        {
            SidVehiclePlacement.Forget(transform);
            if (!net) return;
            net.Forget(this);
        }
    }
}
