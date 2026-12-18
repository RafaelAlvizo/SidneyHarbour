using System;
using System.Collections.Generic;
using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>One car of town traffic, following lane paths built on the fly from the
    /// street network (straight runs, smooth Bezier turns, U-turns at dead ends and a lap
    /// of the Beacon roundabout).  Signals before turning, shows brake lights, and can be
    /// given a route that ends at a kerbside stop (taxis).</summary>
    public class SidTrafficCar : MonoBehaviour
    {
        SidTraffic net;
        string from, to, upcoming;
        readonly List<Vector3> path = new List<Vector3>();
        int idx, turnEnds;
        float speed, cruise, tootAt = -1, spin, stuckFor, blinkT;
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
        float acceleration = 3f;
        internal void SportHandling() { cruise = SidTownCar.SportsTopSpeed; acceleration = 5.7f; }
        BoxCollider body;
        Bounds footprint;
        readonly RaycastHit[] sweepHits = new RaycastHit[24];
        float freeTravel = 99, progressAt, obstacleGap;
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
        public string Describe()
        {
            string owner = "none";
            if (net && net.Reserved.TryGetValue(to, out var holder) && holder)
                owner = holder is SidTrafficCar traffic ? traffic.From + " -> " + traffic.To + " held=" + traffic.HeldJunction + " blocker=" + traffic.BlockedBy : "player driving route";
            int light = SidSignal.At.TryGetValue(to, out var lamp) ? lamp.State(SidSignal.Axis(SidCozyData.Nodes[to] - SidCozyData.Nodes[from])) : -1;
            return from + " -> " + to + " at " + transform.position.ToString("F2") + " path=" + idx + "/" + path.Count +
                " turnEnds=" + turnEnds + " reserved=" + reserved + " held=" + heldNode + " next=" + upcoming +
                " light=" + light + " obstacle=" + obstacleNote + " gap=" + obstacleGap.ToString("F2") + " owner=" + owner;
        }
        static readonly int Mask = ~((1 << 2) | (1 << 4));

        internal void Init(SidTraffic n, string a, string b, float t, int seed, Vector3 admittedPosition)
        {
            net = n; from = a; to = b; rng = new System.Random(seed);
            diagnosticName = name;
            parkCheck = Time.time + 12 + rng.Next(40);
            cruise = 7.2f + (float)rng.NextDouble() * 2.2f;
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
        /// step aside for the new player's car.</summary>
        internal bool Ambient => route == null && !arriving && !visiting && !Parked && onArrive == null && !pullOver;

        /// <summary>Back into traffic after stepping aside for the tour car: a fresh start on a free lane, holding no
        /// junction and in no queue (the old plan went with <see cref="YieldToDriver"/>).</summary>
        internal void Rejoin(string a, string b, float t, Vector3 at)
        {
            from = a; to = b;
            reserved = false; heldNode = null; pullOver = false;
            signal = pendingSignal = 0; stuckFor = 0; retryAt = 0; checkExitAt = 0;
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
            if (!pullOver || idx < turnEnds || reserved) return;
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
            var node = SidCozyData.Nodes[to];
            var inDir = (node - SidCozyData.Nodes[from]).normalized;
            var inRight = Vector3.Cross(Vector3.up, inDir);
            float inLane = net.LaneFor(from, to);
            if (pendingSignal != 0) signal = pendingSignal;        // the turn we are about to take
            string next = upcoming ?? ChooseNext(to, from, true);
            if (upcoming != null && route != null && route.Count > 0 && route.Peek() == upcoming) route.Dequeue();
            if (next == null || !net.ValidEdge(to, next)) next = from;
            upcoming = null;
            path.Clear(); idx = 0;
            if (next == from)
            {
                TurningLoop(net, to, inDir, inRight, inLane, p => Add(p));
            }
            else
            {
                var outDir = (SidCozyData.Nodes[next] - node).normalized;
                var outRight = Vector3.Cross(Vector3.up, outDir);
                float outLane = net.LaneFor(to, next);
                var p0 = node - inDir * net.approach + inRight * inLane;
                var p2 = node + outDir * net.approach + outRight * outLane;
                // straight on: midpoint; turning: the corner where the two lane lines meet
                var p1 = Vector3.Dot(inDir, outDir) > 0.9f ? (p0 + p2) * 0.5f : node + inRight * inLane + outRight * outLane;
                for (int i = 1; i <= 7; i++)
                {
                    float u = i / 7f;
                    Add((1 - u) * (1 - u) * p0 + 2 * (1 - u) * u * p1 + u * u * p2);
                }
            }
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

        /// <summary>The player's car bumped into us: a little shove, a startled toot.</summary>
        public void Bumped(Vector3 dir)
        {
            // A visible reaction must not push the car through the vehicle in front.
            speed *= Mathf.Clamp01(.48f + Vector3.Dot(transform.forward,dir) * .35f);
            if (tootAt < 0) tootAt = Time.time + 0.35f;
        }

        public void TootBack() { if (tootAt < 0) tootAt = Time.time + 0.4f + UnityEngine.Random.value * 0.8f; }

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
        // A short visit on the current block. Reserve no junction while parked.
        // The same tests used for the player's parking button apply along the pull-in.
        float parkCheck, departAt;
        bool visiting;
        void LookForParking()
        {
            parkCheck = Time.time + 15 + rng.Next(30);
            if (route != null || reserved || heldNode != null || arriving || !OnStraight || pullOver ||
                speed < 3 || rng.Next(4) != 0 || !TryGetComponent<SidTownCar>(out var town) || town.Model == -3) return;
            var dir = (SidCozyData.Nodes[to] - SidCozyData.Nodes[from]).normalized;
            float start = EdgeT()*EdgeLength;
            float target = start + Mathf.Max(15, speed*speed/5.2f + 4);
            if (target > EdgeLength - 16) return;
            var look = SidCozyData.Nodes[from]+dir*target;
            foreach (var bay in SidVehiclePlacement.Bays(transform,footprint,look,9))
            {
                if (bay.u != from || bay.v != to || bay.s < target || bay.s > EdgeLength-16) continue;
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
                        !SidVehiclePlacement.OnRoad(transform,footprint,p,q)) { clear = false; break; }
                    points.Add(p);
                }
                if (!clear) continue;
                path.Clear(); path.AddRange(points); idx = turnEnds = 0;
                visiting = arriving = true; pendingSignal = signal = 1; upcoming = null;
                onArrive = () => { transform.rotation = rotation; departAt = Time.time + 12 + rng.Next(14); };
                break;
            }
        }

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
            if (engine) engine.volume = 0.22f * SidSave.Settings.sfx;
            float dt = Time.deltaTime;
            if (tootAt > 0 && Time.time > tootAt) { tootAt = -1; SidAudio.PlayAt("car_horn", transform.position, 0.45f); }
            if (Parked)
            {
                reverseLeft = blockedTime = 0;
                if (visiting && Time.time >= departAt)
                {
                    var lane = Lane(from,to,EdgeT(),out _);
                    if (SidVehiclePlacement.VehiclesClear(transform,footprint,lane,transform.rotation,1.4f))
                    {
                        visiting = false; Depart();
                        progressAt = Time.time; progressAnchor = transform.position;
                    }
                    else departAt = Time.time+1;
                }
                speed = 0; SetLamps(true, visiting ? 0 : 2, dt);
                if (engine) engine.pitch = 0.7f;
                return;
            }
            if (reverseLeft > 0) { BackUp(dt); return; }
            while (idx < path.Count && Vector3.Distance(transform.position, path[idx]) < .03f) idx++;
            if (!visiting && Time.time >= parkCheck && (!SidOnline.InSession || SidOnline.IsHost)) LookForParking();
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
            // slow down for turns: compare heading with the segment after the target
            float want = cruiseOverride > 0 ? cruiseOverride : Mathf.Min(cruise, SidTraffic.SpeedLimit(from, to));
            if (idx + 1 < path.Count)
            {
                var seg = Flat(path[idx + 1] - target).normalized;
                if (Vector3.Dot(seg, transform.forward) < 0.85f) want = 4.2f;
            }
            if (arriving)
            {
                float left = to3.magnitude; for (int i = idx; i + 1 < path.Count; i++) left += Vector3.Distance(path[i], path[i + 1]);
                want = Mathf.Min(want, Mathf.Sqrt(2 * 2.6f * Mathf.Max(0, left - 0.3f)) + 0.4f);
            }
            var moveDir = to3.sqrMagnitude > 1e-4f ? to3.normalized : transform.forward;
            BlockedBy = "";
            if (Time.time >= nextScan)
            {
                nextScan = Time.time + .12f;
                ScanLane();
            }
            freeTravel = obstacleGap; BlockedBy = nearestObstacle ?? "";
            float clear = Mathf.Sqrt(2 * 4 * freeTravel);
            obstacleNote = BlockedBy;
            want = Mathf.Min(want, clear);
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
            if (reserved && NoProgressFor > 5 && dn > net.approach + HalfLength + 1 && obstacleGap < .6f)
            {
                reserved = false; net.ReleaseJunction(to,this);
            }
            if (!reserved && heldNode == null && !arriving && idx >= turnEnds)
            {
                var inDir = (node - SidCozyData.Nodes[from]).normalized;
                float stopDistance = Mathf.Max(net.approach + .5f,
                    SidTraffic.CrosswalkStart(SidTraffic.CrossHalf(to, inDir, net.Adj)) + SidTraffic.CrosswalkWidth + HalfLength + .7f);
                float toLine = Vector3.Dot(node - pos, inDir) - stopDistance;
                if (toLine < 15)
                {
                    if (upcoming == null) upcoming = ChooseNext(to, from, false);
                    bool red = SidSignal.MustStop(to, inDir, toLine, speed);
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
                    bool approachClear = SidTraffic.StopLineReachable(toLine, obstacleGap);
                    bool admitted = net.RequestJunction(to, this, !red && exit && approachClear && toLine < 7, from, upcoming);
                    if (admitted) reserved = true;
                    else
                    {
                        freeTravel = Mathf.Min(freeTravel, Mathf.Max(0, toLine));
                        want = Mathf.Min(want, Mathf.Sqrt(2 * 4 * Mathf.Max(0, toLine)));
                        junctionWait = true;
                        if (toLine < 1 && obstacleGap > .05f) BlockedBy = red ? "red light" : !exit ? "occupied exit" : "junction queue";
                    }
                }
            }
            // Traffic yields ahead, but a pedestrian stepping into a moving bumper still receives the impact.
            if (speed > .12f && (!SidOnline.InSession || SidOnline.IsHost))
            {
                var person = SidVehicleImpact.Pedestrian(transform, footprint, transform.forward, speed * dt);
                if (person)
                {
                    if (SidVehicleImpact.Bump(person, transform, transform.forward, speed, null))
                        SidAudio.PlayAt("bonk", transform.position, .65f);
                    speed = want = 0;
                }
            }
            bool braking = want < speed - 0.25f || speed < 0.4f;
            speed = Mathf.MoveTowards(speed, want, (want < speed ? 9f : acceleration) * dt);
            // stuck behind someone standing in the road: a friendly toot now and then
            stuckFor = speed < .3f && !junctionWait && clear < 1f && nearestObstacle == "pedestrian" ? stuckFor + dt : 0;
            if (stuckFor > 14f) { stuckFor = -10f; SidAudio.PlayAt("car_horn", transform.position, .22f); }
            float step = Mathf.Min(speed * dt, freeTravel);
            if (dt > 0 && step < speed * dt) speed = step / dt;
            var dir = to3.sqrMagnitude > 1e-4f ? to3.normalized : transform.forward;
            var np = pos + dir * Mathf.Min(step, to3.magnitude);
            np.y = Mathf.Lerp(pos.y, target.y, 1 - Mathf.Exp(-8 * dt));
            var rotation = speed > .05f ? Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(dir), 1 - Mathf.Exp(-6 * dt)) : transform.rotation;
            bool occupied = !SidVehiclePlacement.VehiclesClear(transform, footprint, np, rotation, .01f);
            bool jammed = !junctionWait && nearestObstacle != "pedestrian" && (occupied || freeTravel < .05f);
            blockedTime = jammed ? blockedTime + dt : 0;
            if (blockedTime > 5 && Time.time >= retryAt)
            {
                reverseLeft = 1.8f; speed = 0; blockedTime = 0; retryAt = Time.time + 12;
                BackUp(dt); return;
            }
            if (occupied) { speed = 0; BlockedBy = "occupied vehicle footprint"; return; }
            if (to3.magnitude <= step + 0.05f) { idx++; }
            transform.position = np;
            obstacleGap = Mathf.Max(0, obstacleGap - Vector3.Distance(pos,np));
            DistanceTravelled += Vector3.Distance(pos, np);
            if (Vector3.Distance(progressAnchor, np) > 1)
            { progressAnchor = np; progressAt = Time.time; }
            transform.rotation = rotation;
            spin += speed * dt / 0.335f * Mathf.Rad2Deg;      // the road-trip car's tyre radius (0.37 made the wheels skid)
            for (int i = 0; i < wheels.Length; i++) wheels[i].localRotation = Quaternion.Euler(spin, 0, 0);
            if (engine) engine.pitch = 0.75f + speed / 10f * 0.6f;
            // indicators: on for the last stretch before a turn, off once the turn is done
            if (arriving) signal = 1;
            else
            {
                if (signalOffAt >= 0 && idx >= signalOffAt) { signal = 0; signalOffAt = -1; }
                if (signalOffAt < 0 && pendingSignal != 0 && dn < 26f) signal = pendingSignal;
            }
            SetLamps(braking, signal, dt);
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
                SidVehiclePlacement.VehiclesClear(transform, footprint, transform.position - transform.forward * step,
                    transform.rotation, .01f, allowSeparation: true))
            {
                transform.position -= transform.forward * step;
                reverseLeft -= step;
                spin -= step / .335f * Mathf.Rad2Deg;
                foreach (var wheel in wheels) wheel.localRotation = Quaternion.Euler(spin, 0, 0);
                BlockedBy = "reversing";
            }
            else reverseLeft = 0;
            nextScan = 0;
            SetLamps(true, signal, dt);
        }

        void ScanLane()
        {
            float horizon = Mathf.Max(8, speed * speed / 8f + speed * .4f + 3f);
            var start = transform.position;
            SidVehiclePlacement.RoadUsersNear(transform,horizon+7,nearby);
            obstacleGap = 99; nearestObstacle = null;
            var origin = start; var facing = transform.rotation;
            float travelled = 0;
            // Measure headway along the actual polyline. A tangent projected through a corner
            // sees lawful queues on other arms as though they were stopped in our lane.
            for (int i=idx; i<path.Count && travelled < horizon; i++)
            {
                var delta = path[i] - origin; delta.y = 0;
                float segment = delta.magnitude;
                if (segment < .015f) continue;
                var dir = delta/segment; var along = Quaternion.LookRotation(dir);
                float length = Mathf.Min(segment,horizon-travelled);
                var ext = new Vector3(Mathf.Max(.1f,HalfWidth-.04f),.58f,Mathf.Max(.1f,HalfLength-.04f));
                int hits = Physics.BoxCastNonAlloc(origin+Vector3.up,ext,dir,sweepHits,along,length,Mask,QueryTriggerInteraction.Ignore);
                for (int h=0;h<hits;h++)
                {
                    var hit = sweepHits[h]; if (!hit.collider || hit.normal.y>.65f || SidVehiclePlacement.IsGround(hit.collider)) continue;
                    if (hit.transform.IsChildOf(transform)) continue;
                    float gap = Mathf.Max(0,travelled+hit.distance-.27f);
                    if (gap<obstacleGap) { obstacleGap=gap; nearestObstacle=hit.collider.name; }
                }
                for (float d=.5f;;d+=.75f)
                {
                    float at=Mathf.Min(d,length); var pose=origin+dir*at;
                    var rot=Quaternion.RotateTowards(facing,along,at*45);
                    foreach (var body in nearby)
                    {
                        if ((body.position-pose).sqrMagnitude>36 || !SidVehiclePlacement.Intersects(footprint,pose,rot,body)) continue;
                        float gap=Mathf.Max(0,travelled+at-1.4f);
                        if (gap<obstacleGap) { obstacleGap=gap; nearestObstacle=body.label; }
                    }
                    if (at>=length || travelled+at>obstacleGap+1.4f) break;
                }
                travelled += length;
                if (travelled>obstacleGap+1.4f) break;
                origin = path[i]; facing=along;
            }
        }

        void OnDestroy()
        {
            SidVehiclePlacement.Forget(transform);
            if (!net) return;
            net.Forget(this);
        }
    }
}
