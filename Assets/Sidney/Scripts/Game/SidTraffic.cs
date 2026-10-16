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
        public int count = 18;
        public float approach = 6.5f;
        public readonly List<SidTrafficCar> Cars = new List<SidTrafficCar>();
        public readonly Dictionary<string, List<string>> Adj = new Dictionary<string, List<string>>();
        public readonly Dictionary<string, SidTrafficCar> Reserved = new Dictionary<string, SidTrafficCar>();

        void Awake() { I = this; }

        void Start()
        {
            if (!BuildGraph() || carPrefabs == null || carPrefabs.Length == 0) { enabled = false; return; }
            var rng = new System.Random(77);
            var edges = SidCozyData.Edges.ToList();
            int tries = 0;
            while (Cars.Count < count && tries++ < 600)
            {
                var (a, b) = edges[rng.Next(edges.Count)];
                if (rng.Next(2) == 0) (a, b) = (b, a);
                float t = 0.2f + (float)rng.NextDouble() * 0.6f;
                var p = Vector3.Lerp(SidCozyData.Nodes[a], SidCozyData.Nodes[b], t);
                if (Cars.Any(c => (c.transform.position - p).sqrMagnitude < 14 * 14)) continue;
                Spawn(carPrefabs[Cars.Count % carPrefabs.Length], a, b, t, rng.Next());
            }
        }

        public bool BuildGraph()
        {
            if (Adj.Count > 0) return true;
            if (!SidCozyData.Load()) return false;
            foreach (var (a, b) in SidCozyData.Edges)
            {
                if (!Adj.ContainsKey(a)) Adj[a] = new List<string>();
                if (!Adj.ContainsKey(b)) Adj[b] = new List<string>();
                Adj[a].Add(b); Adj[b].Add(a);
            }
            return true;
        }

        public SidTrafficCar Spawn(GameObject prefab, string a, string b, float t, int seed)
        {
            var go = Instantiate(prefab, transform);
            go.name = "Traffic " + prefab.name;
            var car = go.GetComponent<SidTrafficCar>() ?? go.AddComponent<SidTrafficCar>();
            car.Init(this, a, b, t, seed);
            Cars.Add(car);
            return car;
        }

        /// <summary>The player tooted: nearby drivers toot back after a moment.</summary>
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
        /// <summary>Half-width of the paved road along edge a-b (Beacon Avenue is wider).</summary>
        public static float HalfWidth(string a, string b)
        {
            var pa = SidCozyData.Nodes[a]; var pb = SidCozyData.Nodes[b];
            return Mathf.Abs(pa.z) < 0.5f && Mathf.Abs(pb.z) < 0.5f ? 7.6f : 5.3f;
        }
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
                float m = Mathf.Min(0.45f, (approach + 3) / len);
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

        /// <summary>Distance (along streets) from every node to goal, never using the edge goal-banned.</summary>
        public Dictionary<string, float> DistancesTo(string goal, string banned, out Dictionary<string, string> towards)
        {
            var dist = new Dictionary<string, float> { [goal] = 0 };
            towards = new Dictionary<string, string>();
            var open = new List<string> { goal };
            while (open.Count > 0)
            {
                var cur = open.OrderBy(n => dist[n]).First(); open.Remove(cur);
                foreach (var nb in Adj[cur])
                {
                    if ((cur == goal && nb == banned) || (nb == goal && cur == banned)) continue;
                    float nd = dist[cur] + Vector3.Distance(SidCozyData.Nodes[cur], SidCozyData.Nodes[nb]);
                    if (!dist.TryGetValue(nb, out var old) || nd < old) { dist[nb] = nd; towards[nb] = cur; if (!open.Contains(nb)) open.Add(nb); }
                }
            }
            return dist;
        }

        /// <summary>Nodes to drive through after 'start' to reach the kerb stop on edge a -> b
        /// (ends with a, b).  Null if the street network doesn't connect.</summary>
        public List<string> RouteTo(string start, string a, string b)
        {
            var dist = DistancesTo(a, b, out var towards);
            // a stop on a dead-end street is only reachable through b: allow the U-turn at the end
            if (start != a && !dist.ContainsKey(start)) dist = DistancesTo(a, null, out towards);
            var nodes = new List<string>();
            if (start != a)
            {
                if (!dist.ContainsKey(start)) return null;
                var n = start;
                int guard = 0;
                while (n != a && guard++ < 200) { n = towards[n]; nodes.Add(n); }
            }
            nodes.Add(b);
            return nodes;
        }
    }
}
