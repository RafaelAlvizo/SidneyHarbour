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
        float speed, cruise, wait, tootAt = -1, spin, stuckFor, blinkT;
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
        public float Speed => speed;
        public float cruiseOverride = -1;
        static readonly int Mask = ~((1 << 2) | (1 << 4));

        public void Init(SidTraffic n, string a, string b, float t, int seed)
        {
            net = n; from = a; to = b; rng = new System.Random(seed);
            cruise = 7.2f + (float)rng.NextDouble() * 2.2f;
            foreach (var r in GetComponentsInChildren<Transform>(true)) r.gameObject.layer = 2;
            var bc = gameObject.AddComponent<BoxCollider>();
            var bounds = new Bounds(transform.position, Vector3.zero);
            foreach (var r in GetComponentsInChildren<Renderer>()) bounds.Encapsulate(r.bounds);
            bc.center = transform.InverseTransformPoint(bounds.center); bc.size = bounds.size;
            var rb = gameObject.AddComponent<Rigidbody>(); rb.isKinematic = true; rb.interpolation = RigidbodyInterpolation.None;
            var w = new List<Transform>();
            foreach (var nm in new[] { "Wheel_FL", "Wheel_FR", "Wheel_RL", "Wheel_RR" }) { var x = Find(transform, nm); if (x) w.Add(x); }
            wheels = w.ToArray();
            engine = gameObject.AddComponent<AudioSource>();
            engine.clip = SidAudio.Clip("car_engine"); engine.loop = true; engine.spatialBlend = 1; engine.rolloffMode = AudioRolloffMode.Linear;
            engine.minDistance = 3; engine.maxDistance = 28; engine.volume = 0.22f; engine.dopplerLevel = 0;
            if (engine.clip) { engine.time = (float)rng.NextDouble() * engine.clip.length; engine.Play(); }
            Lamps(bc.center, bc.size);
            BuildEdge(from, to, t);
            transform.position = path[0];
            if (path.Count > 1) transform.rotation = Quaternion.LookRotation(Flat(path[1] - path[0]));
            speed = cruise * 0.6f;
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
            p.y = SidCozyData.Ground(p, 0.05f);
            return p;
        }

        void Add(Vector3 p) { p.y = SidCozyData.Ground(p, p.y); path.Add(p); }

        /// <summary>Straight lane run along edge a->b starting at fraction t (stops short of b).</summary>
        void BuildEdge(string a, string b, float t)
        {
            path.Clear(); idx = 0;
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

        // ------------------------------------------------------------ routing
        /// <summary>Drive through these nodes (after the current one), then stop at fraction stopAt
        /// along the last edge and call back.  An empty route stops on the current edge.</summary>
        public void SetRoute(IEnumerable<string> nodes, float stopAt, Action arrived)
        {
            route = new Queue<string>(nodes); stopT = stopAt; onArrive = arrived; arriving = false;
            upcoming = null;
            if (route.Count == 0 && !Parked)
            {
                // the stop is on the edge we are already on: re-plan the rest of this run
                float t = EdgeT();
                path.Clear(); idx = 0;
                float end = Mathf.Max(t + 0.02f, Mathf.Min(stopAt, 1 - net.approach / Vector3.Distance(SidCozyData.Nodes[from], SidCozyData.Nodes[to])));
                for (int i = 1; i <= 4; i++) path.Add(Lane(from, to, Mathf.Lerp(t, end, i / 4f), out _));
                arriving = true;
            }
        }
        /// <summary>Forget any route and just wander like ordinary traffic.</summary>
        public void Release() { route = null; stopT = -1; onArrive = null; arriving = false; }
        /// <summary>Pull away from a kerbside stop.</summary>
        public void Depart()
        {
            if (!Parked) return;
            Parked = false;
            if (route != null && route.Count == 0 && stopT >= 0 && stopT > EdgeT() + 0.01f) { SetRoute(route, stopT, onArrive); return; }
            float t = EdgeT(), len = Vector3.Distance(SidCozyData.Nodes[from], SidCozyData.Nodes[to]);
            float t1 = Mathf.Max(t + 0.01f, 1 - net.approach / len);
            path.Clear(); idx = 0;
            for (int i = 1; i <= 3; i++) path.Add(Lane(from, to, Mathf.Lerp(t, t1, i / 3f), out _));
        }

        string ChooseNext(string at, string cameFrom, bool consume)
        {
            if (route != null && route.Count > 0) return consume ? route.Dequeue() : route.Peek();
            if (route != null && stopT >= 0) return null;                       // final edge: no further turn
            var opts = new List<string>(net.Adj[at]);
            if (opts.Count <= 1) return cameFrom;
            opts.Remove(cameFrom);
            return opts[rng.Next(opts.Count)];
        }

        /// <summary>At the end of an edge: take the planned turn (or choose one) and add it.</summary>
        void PlanNext()
        {
            var node = SidCozyData.Nodes[to];
            var inDir = (node - SidCozyData.Nodes[from]).normalized;
            var inRight = Vector3.Cross(Vector3.up, inDir);
            float inLane = net.LaneFor(from, to);
            if (pendingSignal != 0) signal = pendingSignal;        // the turn we are about to take
            string next = upcoming ?? ChooseNext(to, from, true);
            if (upcoming != null && route != null && route.Count > 0 && route.Peek() == upcoming) route.Dequeue();
            if (next == null) next = from;
            upcoming = null;
            path.Clear(); idx = 0;
            if (next == from)
            {
                // dead end or a planned U-turn: the Beacon roundabout gets a full lap; elsewhere a gentle U-turn
                var rb = SidCozyData.Roundabout;
                if ((node - rb).sqrMagnitude < 20 * 20 && net.Adj[to].Count <= 1)
                {
                    float r = SidCozyData.RoundaboutR;
                    for (int i = 0; i <= 14; i++)
                    {
                        float a = (200f + 320f * i / 14f) * Mathf.Deg2Rad;
                        Add(rb + new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * r);
                    }
                }
                else
                {
                    var c = node - inDir * (net.approach - 1.5f);
                    for (int i = 0; i <= 10; i++)
                    {
                        float a = Mathf.PI * i / 10f;
                        Add(c + inRight * inLane * Mathf.Cos(a) + inDir * 4.2f * Mathf.Sin(a));
                    }
                }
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
            bool final = route != null && route.Count == 0 && stopT >= 0;
            if (final) { t1 = Mathf.Clamp(stopT, t0 + 0.01f, Mathf.Max(t0 + 0.01f, t1)); arriving = true; }
            for (int i = 1; i <= 4; i++) path.Add(Lane(from, to, Mathf.Lerp(t0, Mathf.Max(t0, t1), i / 4f), out _));
            if (reserved) { heldNode = a0; reserved = false; }
            // decide the turn after this run now, so we can signal it in good time
            if (!final)
            {
                upcoming = ChooseNext(to, from, false);
                var outD = upcoming != null ? (SidCozyData.Nodes[upcoming] - pb).normalized : -((pb - pa).normalized);
                float cross = Vector3.Cross((pb - pa).normalized, outD).y;
                pendingSignal = upcoming == from ? -1 : cross > 0.3f ? 1 : cross < -0.3f ? -1 : 0;
            }
            else pendingSignal = 1;          // pulling over to the kerb
        }
        int pendingSignal, signalOffAt = -1;

        /// <summary>The player's car bumped into us: a little shove, a startled toot.</summary>
        public void Bumped(Vector3 dir)
        {
            dir.y = 0; transform.position += dir.normalized * 0.35f; speed = 0;
            if (tootAt < 0) tootAt = Time.time + 0.35f;
        }

        public void TootBack() { if (tootAt < 0) tootAt = Time.time + 0.4f + UnityEngine.Random.value * 0.8f; }

        void Update()
        {
            if (!net) return;
            float dt = Time.deltaTime;
            if (tootAt > 0 && Time.time > tootAt) { tootAt = -1; SidAudio.PlayAt("car_horn", transform.position, 0.45f); }
            if (Parked)
            {
                speed = 0; SetLamps(true, 2, dt);
                if (engine) engine.pitch = 0.7f;
                return;
            }
            if (idx >= path.Count)
            {
                if (arriving)
                {
                    arriving = false; Parked = true; speed = 0;
                    var cb = onArrive; onArrive = null; cb?.Invoke();
                    return;
                }
                PlanNext();
            }
            var target = path[idx];
            var pos = transform.position;
            var to3 = target - pos; to3.y = 0;
            // slow down for turns: compare heading with the segment after the target
            float want = cruiseOverride > 0 ? cruiseOverride : cruise;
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
            float clear = Clearance();
            want = Mathf.Min(want, clear);
            // traffic lights: wait behind the zebra crossing on red (and on amber when there's room to stop)
            bool signalled = SidSignal.At.ContainsKey(to);
            if (signalled && !arriving && idx >= turnEnds)
            {
                var inDirS = (SidCozyData.Nodes[to] - SidCozyData.Nodes[from]).normalized;
                float rem = to3.magnitude; for (int i = idx; i + 1 < path.Count; i++) rem += Vector3.Distance(path[i], path[i + 1]);
                float cross = SidTraffic.CrossHalf(to, inDirS, net.Adj);
                float toLine = rem - (SidTraffic.CrosswalkStart(cross) + SidTraffic.CrosswalkWidth + 2.4f - net.approach);
                if (toLine > -1f && SidSignal.MustStop(to, inDirS, toLine, speed)) want = Mathf.Min(want, toLine < 0.3f ? 0 : Mathf.Sqrt(2 * 4f * toLine));
            }
            // junction etiquette: one car in the intersection box at a time (with patience)
            var node = SidCozyData.Nodes[to];
            float dn = Vector3.Distance(new Vector3(pos.x, 0, pos.z), node);
            bool junctionWait = false;
            if (!reserved && !arriving && !signalled && dn < net.approach + 5 && idx >= path.Count - 2)
            {
                if (net.Reserved.TryGetValue(to, out var holder) && holder && holder != this && wait < 5f && Vector3.Distance(holder.transform.position, node) < net.approach + 6)
                { want = 0; wait += dt; junctionWait = true; }
                else { net.Reserved[to] = this; reserved = true; wait = 0; }
            }
            // let go of the junction once we are through it
            if (heldNode != null && Vector3.Distance(new Vector3(pos.x, 0, pos.z), SidCozyData.Nodes[heldNode]) > net.approach + 1.5f)
            {
                if (net.Reserved.TryGetValue(heldNode, out var h) && h == this) net.Reserved.Remove(heldNode);
                heldNode = null;
            }
            bool braking = want < speed - 0.25f || speed < 0.4f;
            speed = Mathf.MoveTowards(speed, want, (want < speed ? 9f : 3f) * dt);
            // stuck behind someone standing in the road: a friendly toot now and then
            stuckFor = speed < 0.3f && !junctionWait && clear < 1f ? stuckFor + dt : 0;
            if (stuckFor > 7f) { stuckFor = 0; SidAudio.PlayAt("car_horn", transform.position, 0.35f); }
            float step = speed * dt;
            if (to3.magnitude <= step + 0.05f) { idx++; }
            var dir = to3.sqrMagnitude > 1e-4f ? to3.normalized : transform.forward;
            var np = pos + dir * Mathf.Min(step, to3.magnitude);
            np.y = Mathf.Lerp(pos.y, target.y, 1 - Mathf.Exp(-8 * dt));
            transform.position = np;
            if (speed > 0.05f) transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(dir), 1 - Mathf.Exp(-6 * dt));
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
        float Clearance()
        {
            var fwd = transform.forward; var p = transform.position;
            float best = 99;
            void Check(Vector3 q, float gap)
            {
                var d = q - p; d.y = 0;
                float ahead = Vector3.Dot(d, fwd);
                if (ahead < 0.5f || ahead > 14) return;
                float side = Mathf.Abs(Vector3.Dot(d, Vector3.Cross(Vector3.up, fwd)));
                if (side > 1.9f) return;
                best = Mathf.Min(best, Mathf.Max(0, (ahead - gap) * 1.1f));
            }
            foreach (var c in net.Cars) if (c && c != this && !c.Parked) Check(c.transform.position, 6.5f);
            foreach (var c in net.Cars) if (c && c != this && c.Parked) Check(c.transform.position, 6.0f);
            var pl = SidPlayer.I;
            if (pl && !pl.RidingIn) Check(pl.transform.position, pl.InVehicle ? 6.5f : 4f);
            if (SidVehicle.Player && SidVehicle.Driving != SidVehicle.Player) Check(SidVehicle.Player.transform.position, 6f);
            foreach (var n in SidNPC.All) if (n) Check(n.transform.position, 4f);
            foreach (var w in SidWalker.All) if (w && w.isActiveAndEnabled) Check(w.transform.position, 4f);
            return best;
        }

        void OnDestroy()
        {
            if (!net) return;
            net.Cars.Remove(this);
            foreach (var k in new List<string>(net.Reserved.Keys)) if (net.Reserved[k] == this) net.Reserved.Remove(k);
        }
    }
}
