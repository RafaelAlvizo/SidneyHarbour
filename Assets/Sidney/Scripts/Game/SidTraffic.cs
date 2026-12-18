using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>Town traffic: a handful of cute cars cruising the street grid on the right-hand
    /// lane, signalling and turning at intersections, taking turns at junctions, looping the
    /// Beacon roundabout, and stopping politely for people, the player and each other.
    /// Also answers route questions for taxis (shortest path, nearest kerb).</summary>
    public class SidTraffic : MonoBehaviour
    {
        public static SidTraffic I;
        public GameObject[] carPrefabs;
        public Material brakeMat, signalMat;
        public int count = AmbientLimit;
        public float approach = 6.5f;
        public readonly List<SidTrafficCar> Cars = new List<SidTrafficCar>();
        public readonly Dictionary<string, List<string>> Adj = new Dictionary<string, List<string>>();
        public readonly Dictionary<string, MonoBehaviour> Reserved = new Dictionary<string, MonoBehaviour>();
        readonly Dictionary<string, List<MonoBehaviour>> queues = new Dictionary<string, List<MonoBehaviour>>();
        public const int AmbientLimit = 40;
        const float SpawnClearance = 16f;
        public const int WorldMask = ~((1 << 2) | (1 << 4));

        void Awake() { I = this; }

        void Start()
        {
            if (!BuildGraph() || carPrefabs == null || carPrefabs.Length == 0) { enabled = false; return; }
            var rng = new System.Random(77);
            var edges = SidCozyData.Edges.OrderBy(_ => rng.Next()).ToList();
            Physics.SyncTransforms();
            float usable = edges.Sum(e => Mathf.Max(0, Vector3.Distance(SidCozyData.Nodes[e.a], SidCozyData.Nodes[e.b]) - 2 * SpawnClearance));
            int target = Mathf.Min(count, AmbientLimit, Mathf.Max(1, Mathf.FloorToInt(usable / 36)));
            int tries = 0;
            while (Cars.Count < target && tries++ < 600)
            {
                var (a, b) = edges[(tries - 1) % edges.Count];
                if (rng.Next(2) == 0) (a, b) = (b, a);
                float t = 0.2f + (float)rng.NextDouble() * 0.6f;
                int index = Cars.Count;
                int model = SidTownCar.ModelFor(index, carPrefabs.Length);
                var car = Spawn(SidTownCar.Prefab(model), a, b, t, rng.Next());
                if (car) SidTownCar.Attach(car.gameObject, (ulong)(1 + index), model, car);
            }
        }

        public bool BuildGraph()
        {
            if (Adj.Count > 0) return true;
            if (!SidCozyData.Load()) return false;
            foreach (var (a, b) in SidCozyData.Edges)
            {
                if (a == b || !SidCozyData.Nodes.ContainsKey(a) || !SidCozyData.Nodes.ContainsKey(b))
                { Debug.LogError("Invalid traffic edge: " + a + " -> " + b); Adj.Clear(); return false; }
                if (!Adj.ContainsKey(a)) Adj[a] = new List<string>();
                if (!Adj.ContainsKey(b)) Adj[b] = new List<string>();
                if (!Adj[a].Contains(b)) Adj[a].Add(b);
                if (!Adj[b].Contains(a)) Adj[b].Add(a);
            }
            foreach (var (a, b) in SidCozyData.Edges)
            {
                // A terminal spur needs room for its approaches and turnaround. A through block
                // must also provide the full clearance used to place a car between junctions.
                bool terminal = Adj[a].Count == 1 || Adj[b].Count == 1;
                float minimum = terminal ? 2 * (approach + CrosswalkWidth) : 2 * SpawnClearance;
                if (Vector3.Distance(SidCozyData.Nodes[a], SidCozyData.Nodes[b]) >= minimum) continue;
                Debug.LogError("Traffic edge too short: " + a + " -> " + b);
                Adj.Clear();
                return false;
            }
            return true;
        }

        public SidTrafficCar Spawn(GameObject prefab, string a, string b, float t, int seed)
        {
            if (!prefab || !BuildGraph() || !ValidEdge(a, b)) return null;
            float len = Vector3.Distance(SidCozyData.Nodes[a], SidCozyData.Nodes[b]);
            if (len < 2 * SpawnClearance) return null;
            t = Mathf.Clamp(t, SpawnClearance / len, 1 - SpawnClearance / len);
            var p = LanePosition(a, b, t);
            var dir = (SidCozyData.Nodes[b] - SidCozyData.Nodes[a]).normalized;
            if (!SpawnClear(p, dir)) return null;
            var shape = SidVehiclePlacement.Measure(prefab.transform);
            if (!SidVehiclePlacement.TryPose(prefab.transform, shape, p, Quaternion.LookRotation(dir).eulerAngles.y, out p, out var rotation)) return null;
            var go = Instantiate(prefab, p, rotation, transform);
            go.name = "Traffic " + prefab.name;
            if (!go.TryGetComponent<SidTrafficCar>(out var car)) car = go.AddComponent<SidTrafficCar>();
            car.Init(this, a, b, t, seed, p);
            Cars.Add(car);
            Physics.SyncTransforms();
            return car;
        }

        public bool ValidEdge(string a, string b) => a != null && b != null && Adj.TryGetValue(a, out var n) && n.Contains(b);

        public Vector3 LanePosition(string a, string b, float t)
        {
            var pa = SidCozyData.Nodes[a]; var pb = SidCozyData.Nodes[b];
            var p = Vector3.Lerp(pa, pb, t) + Vector3.Cross(Vector3.up, (pb - pa).normalized) * LaneFor(a, b);
            p.y = SidVehiclePlacement.Ground(p, out float height) ? height : .06f; return p;
        }

        public bool SpawnClear(Vector3 p, Vector3 dir)
        {
            // This street grid is authored at y=0.06. A ground ray hitting a parked
            // car roof, planter or water must not turn it into a valid driving surface.
            if (p.y < -.1f || p.y > .35f) return false;
            foreach (var car in Cars) if (car && Vector3.SqrMagnitude(car.transform.position - p) < 10 * 10) return false;
            var player = SidPlayer.I;
            if (player && Vector3.SqrMagnitude(player.transform.position - p) < 10 * 10) return false;
            if (SidVehicle.Available && Vector3.SqrMagnitude(SidVehicle.Player.transform.position - p) < 8 * 8) return false;
            foreach (var car in SidNetCars.Copies) if (car && Vector3.SqrMagnitude(car.transform.position - p) < 8 * 8) return false;
            foreach (var n in SidNPC.All) if (n && !n.atHome && Vector3.SqrMagnitude(n.transform.position - p) < 5 * 5) return false;
            foreach (var w in SidWalker.All) if (w && w.Visible && Vector3.SqrMagnitude(w.transform.position - p) < 5 * 5) return false;
            return SidVehiclePlacement.TryPose(null, new Bounds(Vector3.up, new Vector3(1.9f, 2, 3.6f)),
                p, Quaternion.LookRotation(dir).eulerAngles.y, out _, out _);
        }

        /// <summary>Only the unblocked head of an approach may reserve its junction.</summary>
        public static bool StopLineReachable(float distanceToLine, float obstacleClearance) =>
            obstacleClearance > Mathf.Max(0, distanceToLine) + .1f;

        struct Passage { public MonoBehaviour driver; public string from, next; }
        readonly Dictionary<string,List<Passage>> crossings = new Dictionary<string,List<Passage>>();

        bool Compatible(string node, Passage a, Passage b)
        {
            if (a.from == null || a.next == null || b.from == null || b.next == null) return false;
            if (a.from == b.from) return a.next == b.next;
            if (a.next == b.next || a.next == a.from || b.next == b.from) return false;
            var centre = SidCozyData.Nodes[node];
            var da = (centre - SidCozyData.Nodes[a.from]).normalized; var db = (centre - SidCozyData.Nodes[b.from]).normalized;
            var ea = (SidCozyData.Nodes[a.next] - centre).normalized; var eb = (SidCozyData.Nodes[b.next] - centre).normalized;
            bool rightA = Vector3.Cross(da,ea).y > .5f, rightB = Vector3.Cross(db,eb).y > .5f;
            if (rightA && rightB) return true;
            return Vector3.Dot(da,db)<-.9f && (rightA || Vector3.Dot(da,ea)>.9f) && (rightB || Vector3.Dot(db,eb)>.9f);
        }

        // Keep FIFO priority between conflicting turns. Vehicles following the same stream and
        // opposing through traffic can clear a green together, each maintaining its own headway.
        public bool RequestJunction(string node, MonoBehaviour car, bool eligible, string from = null, string next = null)
        {
            if (!queues.TryGetValue(node, out var q)) queues[node] = q = new List<MonoBehaviour>();
            if (!crossings.TryGetValue(node, out var inside)) crossings[node] = inside = new List<Passage>();
            for (int i = inside.Count-1; i>=0; i--)
                if (!inside[i].driver || !inside[i].driver.isActiveAndEnabled ||
                    inside[i].driver is SidTrafficCar holder && (holder.Parked || holder.HeldJunction != node)) inside.RemoveAt(i);
            if (inside.Count == 0) Reserved.Remove(node); else Reserved[node] = inside[0].driver;
            for (int i = q.Count - 1; i >= 0; i--)
                if (!q[i] || !q[i].isActiveAndEnabled || q[i] is SidTrafficCar npc && (npc.Parked || npc.To != node)) q.RemoveAt(i);
            if (!eligible) { q.Remove(car); return false; }
            if (!q.Contains(car)) q.Add(car);
            var move = new Passage { driver = car, from = from, next = next };
            foreach (var old in inside)
            {
                if (old.driver == car) return true;
                if (!Compatible(node,old,move)) return false;
            }
            foreach (var ahead in q)
            {
                if (ahead == car) break;
                if (!(ahead is SidTrafficCar waiting) || !Compatible(node, new Passage { from = waiting.From, next = waiting.NextNode }, move)) return false;
            }
            inside.Add(move); Reserved[node] = inside[0].driver; q.Remove(car); return true;
        }

        public void ReleaseJunction(string node, MonoBehaviour car)
        {
            if (node == null) return;
            if (crossings.TryGetValue(node,out var inside))
            {
                for (int i=inside.Count-1;i>=0;i--) if (inside[i].driver == car || !inside[i].driver) inside.RemoveAt(i);
                if (inside.Count == 0) Reserved.Remove(node); else Reserved[node] = inside[0].driver;
            }
            if (queues.TryGetValue(node, out var q)) q.Remove(car);
        }

        internal int LaneLoad(string from, string to)
        {
            int load = 0;
            foreach (var car in Cars) if (car && car.From == from && car.To == to && !car.Parked)
                load += car.NoProgressFor > 6 ? 3 : 1;
            return load;
        }

        public void Forget(SidTrafficCar car)
        {
            Cars.Remove(car);
            foreach (var k in new List<string>(Reserved.Keys)) ReleaseJunction(k, car);
            foreach (var q in queues.Values) q.Remove(car);
        }

        public bool ExitClear(string node, string next, SidTrafficCar car) =>
            ExitClear(node, next, car.HalfLength, car.HalfWidth, car);

        internal bool ExitClear(string node, string next, float halfLength, float halfWidth, SidTrafficCar car = null) =>
            ValidEdge(node, next) && !ExitBlocker(node, next, halfLength, halfWidth, car);

        /// <summary>The car standing in the way out of a junction towards <paramref name="next"/> (null: the way is clear).</summary>
        internal SidTrafficCar ExitBlocker(string node, string next, float halfLength, float halfWidth, SidTrafficCar car = null)
        {
            if (!ValidEdge(node, next)) return null;
            var dir = (SidCozyData.Nodes[next] - SidCozyData.Nodes[node]).normalized;
            var side = Vector3.Cross(Vector3.up, dir);
            var lane = SidCozyData.Nodes[node] + side * LaneFor(node, next);
            float required = CrossHalf(node, dir, Adj) + CrosswalkWidth + halfLength * 2 + 2;
            foreach (var other in Cars)
            {
                if (!other || other == car) continue;
                // Opposing queues wait on their own side of the centreline. Only the chosen departure lane
                // needs space beyond the crossing; moving conflicts inside the crossing are reserved separately.
                if (other.To == node && other.HeldJunction != node) continue;
                var d = other.transform.position - lane;
                float ahead = Vector3.Dot(d, dir);
                if (ahead > CrossHalf(node, dir, Adj) - other.HalfLength && ahead < required && Mathf.Abs(Vector3.Dot(d, side)) < halfWidth + other.ProjectedRadius(side) + .25f) return other;
            }
            return null;
        }

        /// <summary>The traffic car crossing a junction now (null: none, or not a traffic car).</summary>
        internal SidTrafficCar JunctionHolder(string node) => Reserved.TryGetValue(node, out var driver) ? driver as SidTrafficCar : null;

        public static void Honk(Vector3 at)
        {
            if (!I) return;
            foreach (var c in I.Cars)
                if (c && (c.transform.position - at).sqrMagnitude < 30 * 30 && Random.value < 0.6f) c.TootBack();
        }

        public float LaneFor(string a, string b)
        {
            var pa = SidCozyData.Nodes[a]; var pb = SidCozyData.Nodes[b];
            return Mathf.Abs(pa.z) < 0.5f && Mathf.Abs(pb.z) < 0.5f ? SidCozyData.BeaconLane : SidCozyData.Lane;
        }

        // ------------------------------------------------------------ road geometry (shared with the scene builder)
        /// <summary>Half-width of the road as the old town ground was scanned (surface_plan.bytes): 5.3 m, Beacon Avenue 7.6 m.</summary>
        public const float ScanHalfWidth = 5.3f, ScanBeaconHalfWidth = 7.6f;
        /// <summary>Beacon Avenue: both ends of the edge on its centreline (z = 0).</summary>
        public static bool IsBeacon(string a, string b) => Mathf.Abs(SidCozyData.Nodes[a].z) < 0.5f && Mathf.Abs(SidCozyData.Nodes[b].z) < 0.5f;
        /// <summary>How far the kerbs of edge a-b sit in from the scanned surface (sidney_cozy.json traffic.kerbInset /
        /// beaconKerbInset; SidneySurface.Narrow moves the kerbs and pavements by the same amount).</summary>
        public static float KerbInset(string a, string b) => IsBeacon(a, b) ? SidCozyData.BeaconKerbInset : SidCozyData.KerbInset;
        /// <summary>Half-width of the paved road along edge a-b (Beacon Avenue is wider).</summary>
        internal static float SpeedLimit(string from, string to)
        {
            return (IsBeacon(from, to) ? 40f : 30f) / 3.6f;
        }

        public static float HalfWidth(string a, string b) => (IsBeacon(a, b) ? ScanBeaconHalfWidth : ScanHalfWidth) - KerbInset(a, b);
        /// <summary>Half-width of the road crossing the junction at 'node' for traffic arriving along inDir
        /// (0 if nothing crosses there, at a dead end).</summary>
        public static float CrossHalf(string node, Vector3 inDir, Dictionary<string, List<string>> adj)
        {
            var p = SidCozyData.Nodes[node];
            bool alongZ = Mathf.Abs(inDir.z) > Mathf.Abs(inDir.x);
            foreach (var nb in adj[node])
            {
                var d = SidCozyData.Nodes[nb] - p;
                bool nbAlongZ = Mathf.Abs(d.z) > Mathf.Abs(d.x);
                if (nbAlongZ != alongZ) return HalfWidth(node, nb);
            }
            return 0;
        }
        /// <summary>Distance from the junction centre to the near edge of the zebra crossing on a leg.</summary>
        public static float CrosswalkStart(float crossHalf) => crossHalf > 0 ? crossHalf + 0.4f : 2.5f;
        public const float CrosswalkWidth = 3f;

        // ------------------------------------------------------------ routing
        /// <summary>Kerbside stop nearest to p, as a directed edge (a -> b) whose right-hand lane is on
        /// p's side of the street, and the fraction t along it.</summary>
        public bool Kerb(Vector3 p, out string a, out string b, out float t, out float dist)
        {
            a = b = null; t = 0; dist = float.MaxValue;
            p.y = 0;
            foreach (var (x, y) in SidCozyData.Edges)
            {
                var pa = SidCozyData.Nodes[x]; var pb = SidCozyData.Nodes[y]; var d = pb - pa;
                float len = d.magnitude; if (len < 1) continue;
                float u = Mathf.Clamp(Vector3.Dot(p - pa, d) / (len * len), 0, 1);
                // keep stops away from the junction boxes
                float m = Mathf.Min(0.45f, Mathf.Max(16, approach + 3) / len);
                u = Mathf.Clamp(u, m, 1 - m);
                float dd = Vector3.Distance(p, pa + d * u);
                if (dd < dist) { dist = dd; a = x; b = y; t = u; }
            }
            if (a == null) return false;
            var pA = SidCozyData.Nodes[a]; var pB = SidCozyData.Nodes[b];
            var right = Vector3.Cross(Vector3.up, (pB - pA).normalized);
            if (Vector3.Dot(p - Vector3.Lerp(pA, pB, t), right) < 0) { (a, b) = (b, a); t = 1 - t; }
            return true;
        }

        /// <summary>Distance (along streets) from every node to goal, never using the edge goal-banned,
        /// nor any directed edge "from>to" listed in blocked (a street a taxi got stuck on).</summary>
        public Dictionary<string, float> DistancesTo(string goal, string banned, out Dictionary<string, string> towards, ICollection<string> blocked = null)
        {
            towards = new Dictionary<string, string>();
            var dist = new Dictionary<string, float>();
            if (!BuildGraph() || goal == null || !Adj.ContainsKey(goal)) return dist;
            dist[goal] = 0;
            var open = new List<string> { goal };
            while (open.Count > 0)
            {
                var cur = open.OrderBy(n => dist[n]).First(); open.Remove(cur);
                foreach (var nb in Adj[cur])
                {
                    if ((cur == goal && nb == banned) || (nb == goal && cur == banned)) continue;
                    if (blocked != null && blocked.Contains(nb + ">" + cur)) continue;
                    float nd = dist[cur] + Vector3.Distance(SidCozyData.Nodes[cur], SidCozyData.Nodes[nb]);
                    if (!dist.TryGetValue(nb, out var old) || nd < old) { dist[nb] = nd; towards[nb] = cur; if (!open.Contains(nb)) open.Add(nb); }
                }
            }
            return dist;
        }

        /// <summary>Nodes to drive through after 'start' to reach the kerb stop on edge a -> b
        /// (ends with a, b).  Null if the street network doesn't connect.  Given cameFrom (the node
        /// the car is driving away from), a route that would begin with a U-turn in the junction
        /// goes round the block instead, unless that is a long detour.  Streets in blocked are avoided
        /// whenever another way exists.</summary>
        public List<string> RouteTo(string start, string a, string b, string cameFrom = null, ICollection<string> blocked = null)
        {
            if (!BuildGraph() || !ValidEdge(a, b) || start == null || !Adj.ContainsKey(start)) return null;
            var dist = DistancesTo(a, b, out var towards, blocked);
            // a stop on a dead-end street is only reachable through b: allow the U-turn at the end
            if (start != a && !dist.ContainsKey(start)) dist = DistancesTo(a, null, out towards, blocked);
            if (blocked != null && start != a && !dist.ContainsKey(start)) return RouteTo(start, a, b, cameFrom);     // no way round: try anyway
            if (start != a && !dist.ContainsKey(start)) return null;
            string first = start == a ? b : towards[start];
            if (cameFrom != null && first == cameFrom)
            {
                float bestCost = (start == a ? 0 : dist[start]) + 260;
                foreach (var nb in Adj[start])
                {
                    // skip the way back, and any street whose quickest way on leads straight back here
                    if (nb == cameFrom || !dist.TryGetValue(nb, out var rest) || (nb != a && towards[nb] == start)) continue;
                    float cost = Vector3.Distance(SidCozyData.Nodes[start], SidCozyData.Nodes[nb]) + rest;
                    if (cost < bestCost) { bestCost = cost; first = nb; }
                }
            }
            var nodes = new List<string>();
            if (start != a || first != b)
            {
                var n = first; nodes.Add(n);
                int guard = 0;
                while (n != a && guard++ < 200) { n = towards[n]; nodes.Add(n); }
            }
            nodes.Add(b);
            return nodes;
        }
    }
}
