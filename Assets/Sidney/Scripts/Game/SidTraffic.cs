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
            foreach (var k in new List<string>(crossings.Keys)) ReleaseJunction(k, car);
            foreach (var q in queues.Values) q.Remove(car);
            Passing.Remove(car); BayClaims.Remove(car);
        }

        public bool ExitClear(string node, string next, SidTrafficCar car) =>
            ExitClear(node, next, car.HalfLength, car.HalfWidth, car);

        internal bool ExitClear(string node, string next, float halfLength, float halfWidth, SidTrafficCar car = null) =>
            ValidEdge(node, next) && !ExitBlocker(node, next, halfLength, halfWidth, car) && !PassingAgainst(node, next, car) &&
            !ParkedInExit(node, next, halfLength, halfWidth);

        /// <summary>A player's car (or a friend's) left standing just beyond the junction in the lane out towards 'next':
        /// a driver sees it and takes another way out rather than drive in and be stuck in the middle of the junction.</summary>
        bool ParkedInExit(string node, string next, float halfLength, float halfWidth)
        {
            var dir = (SidCozyData.Nodes[next] - SidCozyData.Nodes[node]).normalized;
            var side = Vector3.Cross(Vector3.up, dir);
            var lane = SidCozyData.Nodes[node] + side * LaneFor(node, next);
            float cross = CrossHalf(node, dir, Adj), required = cross + CrosswalkWidth + halfLength * 2 + 2;
            foreach (var v in DrivenCars())
            {
                if (!v || Mathf.Abs(v.Speed) > .5f || v.Autopilot) continue;     // (a self-driving car is on its way: it asks too)
                var d = v.transform.position - lane;
                float ahead = Vector3.Dot(d, dir);
                if (ahead > cross - 3 && ahead < required + 2 && Mathf.Abs(Vector3.Dot(d, side)) < halfWidth + 1.2f) return true;
            }
            return false;
        }

        /// <summary>The car standing in the way out of a junction towards <paramref name="next"/> (null: the way is clear).
        /// A car already pulling away down that street at speed will be gone in time: followers roll through a green
        /// together (each keeping its own distance) instead of stopping at the line one by one.</summary>
        internal SidTrafficCar ExitBlocker(string node, string next, float halfLength, float halfWidth, SidTrafficCar car = null)
        {
            if (!ValidEdge(node, next)) return null;
            var dir = (SidCozyData.Nodes[next] - SidCozyData.Nodes[node]).normalized;
            var side = Vector3.Cross(Vector3.up, dir);
            var lane = SidCozyData.Nodes[node] + side * LaneFor(node, next);
            float cross = CrossHalf(node, dir, Adj);
            float required = cross + CrosswalkWidth + halfLength * 2 + 2;
            // rolling through behind a car that is pulling away only where the street beyond has room for both of us
            // (on a short block the leader soon stops at the next light and we would be left standing in the box)
            bool roomy = Vector3.Distance(SidCozyData.Nodes[node], SidCozyData.Nodes[next]) - required > 25;
            foreach (var other in Cars)
            {
                if (!other || other == car) continue;
                // Opposing queues wait on their own side of the centreline. Only the chosen departure lane
                // needs space beyond the crossing; moving conflicts inside the crossing are reserved separately.
                if (other.To == node && other.HeldJunction != node) continue;
                var d = other.transform.position - lane;
                float ahead = Vector3.Dot(d, dir);
                if (ahead > cross - other.HalfLength && ahead < required && Mathf.Abs(Vector3.Dot(d, side)) < halfWidth + other.ProjectedRadius(side) + .25f)
                {
                    if (roomy && other.Speed > 2f && !other.InQueue && Vector3.Dot(other.transform.forward, dir) > .8f && ahead > cross) continue;
                    return other;
                }
            }
            return null;
        }

        // ------------------------------------------------------------ overtaking (Dec 2026)
        /// <summary>Who is driving round something in the other lane right now, and on which street (a -> b). Traffic and
        /// the player's self-driving car register here, so nobody turns into that lane against them.</summary>
        internal readonly Dictionary<MonoBehaviour, (string a, string b)> Passing = new Dictionary<MonoBehaviour, (string, string)>();

        /// <summary>Somebody is passing on street next -> node, in the lane a car leaving 'node' towards 'next' would use.</summary>
        internal bool PassingAgainst(string node, string next, MonoBehaviour except = null)
        {
            foreach (var pair in Passing)
                if (pair.Key && pair.Key != except && pair.Value.a == next && pair.Value.b == node) return true;
            return false;
        }

        internal struct PassPlan { public float start, end, lateral; }

        /// <summary>What a pass of the stopped thing ahead in our lane on a -> b would need: where the stopped group starts
        /// and ends along the street (a car parked just behind another counts as one group) and how far across the car must
        /// be (lateral offset of its centre from the centreline, negative = the other lane). False if something in the
        /// group is moving, nothing stands ahead, or the road isn't wide enough.</summary>
        internal bool PlanPass(Transform self, Bounds footprint, float halfWidth, float halfLength, string a, string b, Collider solid, out PassPlan plan)
        {
            plan = default;
            if (!ValidEdge(a, b)) return false;
            var pa = SidCozyData.Nodes[a]; var dir = (SidCozyData.Nodes[b] - pa).normalized; var right = Vector3.Cross(Vector3.up, dir);
            float lane = LaneFor(a, b);
            float sCar = Vector3.Dot(self.position - pa, dir);
            float lo = lane - halfWidth - .15f, hi = lane + halfWidth + .15f;
            var items = new List<(float s0, float s1, float l0, float l1, bool moving, bool inLane)>();
            void Box(Vector3 centre, Quaternion rotation, Vector3 extents, bool moving)
            {
                float s0 = float.MaxValue, s1 = float.MinValue, l0 = float.MaxValue, l1 = float.MinValue;
                for (int i = 0; i < 4; i++)
                {
                    var corner = centre + rotation * new Vector3((i & 1) == 0 ? -extents.x : extents.x, 0, (i & 2) == 0 ? -extents.z : extents.z);
                    var rel = corner - pa;
                    float s = Vector3.Dot(rel, dir), l = Vector3.Dot(rel, right);
                    s0 = Mathf.Min(s0, s); s1 = Mathf.Max(s1, s); l0 = Mathf.Min(l0, l); l1 = Mathf.Max(l1, l);
                }
                // (something parked just off our lane beyond it counts too: we'd swing back into lane right beside it)
                if (l1 < lo - .7f || l0 > hi + .7f || s1 < sCar + halfLength * .5f) return;
                items.Add((s0, s1, l0, l1, moving, !(l1 < lo || l0 > hi)));
            }
            SidVehiclePlacement.RoadUsersNear(self, 45, passUsers);
            foreach (var u in passUsers)
            {
                bool moving = u.Person ? u.velocity.sqrMagnitude > .25f
                    : u.who && (u.who.TryGetComponent<SidTrafficCar>(out var t) && t.enabled ? Mathf.Abs(t.Speed) > .5f
                        : u.who.TryGetComponent<SidVehicle>(out var v) && Mathf.Abs(v.Speed) > .5f);
                Box(u.position + u.rotation * u.body.center, u.rotation, u.body.extents, moving);
            }
            if (solid) { var bb = solid.bounds; Box(bb.center, Quaternion.identity, bb.extents, false); }
            if (items.Count == 0) return false;
            items.Sort((x, y) => x.s0.CompareTo(y.s0));
            int first = items.FindIndex(x => x.inLane);
            if (first < 0) return false;
            if (first > 0) items.RemoveRange(0, first);
            if (items[0].s0 > sCar + halfLength + 25 || items[0].moving) return false;
            float start = items[0].s0, end = items[0].s1, left = items[0].l0;
            for (int i = 1; i < items.Count; i++)
            {
                // anything close enough beyond it that we could not get back into our lane in between is passed too
                if (items[i].s0 > end + 2 * halfLength + 10) break;
                if (items[i].moving) return false;
                end = Mathf.Max(end, items[i].s1); left = Mathf.Min(left, items[i].l0);
            }
            float lateral = Mathf.Min(left - .4f - halfWidth, lane - 1.2f);
            if (lateral - halfWidth < -HalfWidth(a, b) + .2f) return false;
            plan = new PassPlan { start = start, end = end, lateral = lateral };
            return true;
        }
        readonly List<SidVehiclePlacement.RoadUser> passUsers = new List<SidVehiclePlacement.RoadUser>();

        /// <summary>The other lane of a -> b is free between sFrom and sTo (metres along the street), and nothing is about
        /// to come into it: no traffic coming the other way anywhere ahead on this street or turning into it, nobody else
        /// already passing here, no driven car heading through.</summary>
        internal bool OncomingClear(string a, string b, float sFrom, float sTo, Transform self)
        {
            var pa = SidCozyData.Nodes[a]; var pb = SidCozyData.Nodes[b]; var dir = (pb - pa).normalized; var right = Vector3.Cross(Vector3.up, dir);
            float len = Vector3.Distance(pa, pb);
            // As a driver judges it: will anything coming the other way reach the stretch we use before we are back in
            // our lane? (A car far up the street, or waiting at the far junction, leaves time to go round.)
            // (callers pass sFrom a few metres behind the car and sTo some 8 m past the merge back: ~4.5 m/s in between)
            float window = Mathf.Max(2.5f, (sTo - sFrom - 12) / 4.5f) + 1f;
            bool Reaches(float s, float speed) => s > sFrom - 3 && s - Mathf.Max(speed, 2.5f) * window < sTo;
            foreach (var c in Cars)
            {
                if (!c || c.transform == self || !c.isActiveAndEnabled) continue;
                if (c.From == b && c.To == a) { if (Reaches(Vector3.Dot(c.transform.position - pa, dir), Mathf.Abs(c.Speed))) return false; }
                else if (c.To == b && c.NextNode == a && (c.HeldJunction == b || Vector3.Distance(c.transform.position, pb) < 26))
                { if (Reaches(len + Vector3.Distance(c.transform.position, pb), Mathf.Max(Mathf.Abs(c.Speed), 4f))) return false; }
                else if (c.From == a && c.To == b && c.Overtaking) return false;
            }
            foreach (var pair in Passing) if (pair.Key && pair.Key.transform != self && (pair.Value == (a, b) || pair.Value == (b, a))) return false;
            foreach (var v in DrivenCars())
            {
                if (!v || v.transform == self || Mathf.Abs(v.Speed) < .4f) continue;
                var rel = v.transform.position - pa;
                float s = Vector3.Dot(rel, dir), l = Vector3.Dot(rel, right);
                if (l < .6f && l > -HalfWidth(a, b) - 1 && s > sFrom - 8 && s < sTo + 40) return false;
            }
            return true;
        }

        /// <summary>Every drivable car that might be moving: our own, a friend's copy, a borrowed town car.</summary>
        internal static IEnumerable<SidVehicle> DrivenCars()
        {
            if (SidVehicle.Player) yield return SidVehicle.Player;
            if (SidVehicle.Driving && SidVehicle.Driving != SidVehicle.Player) yield return SidVehicle.Driving;
            foreach (var c in SidNetCars.Copies) if (c) yield return c;
            foreach (var t in SidTownCar.All.Values) if (t && t.Vehicle && t.Vehicle != SidVehicle.Driving) yield return t.Vehicle;
        }

        // ------------------------------------------------------------ kerb visits
        /// <summary>Kerb bays a traffic car is pulling into or parked in for a visit.</summary>
        internal readonly Dictionary<SidTrafficCar, Vector3> BayClaims = new Dictionary<SidTrafficCar, Vector3>();

        /// <summary>A bay is not free for a visit when another car has claimed one beside it, the player's self-driving car
        /// is heading for it, or somebody stands in it.</summary>
        internal bool BayTaken(Vector3 bay, SidTrafficCar self)
        {
            foreach (var pair in BayClaims) if (pair.Key && pair.Key != self && (pair.Value - bay).sqrMagnitude < 6 * 6) return true;
            if (SidCarCall.Active && (SidCarCall.Destination - bay).sqrMagnitude < 8 * 8) return true;
            return PersonNear(bay, 2.6f);
        }

        /// <summary>Anyone on foot (a player, a townsperson, a friend) within r metres of p.</summary>
        internal bool PersonNear(Vector3 p, float r)
        {
            bool Near(Vector3 q) { var d = q - p; return Mathf.Abs(d.y) < 2 && d.x * d.x + d.z * d.z < r * r; }
            var pl = SidPlayer.I;
            if (pl && !pl.InVehicle && !pl.RidingIn && Near(pl.transform.position)) return true;
            foreach (var n in SidNPC.All) if (n && n.isActiveAndEnabled && !n.atHome && Near(n.transform.position)) return true;
            foreach (var w in SidWalker.All) if (w && w.isActiveAndEnabled && w.Visible && Near(w.transform.position)) return true;
            foreach (var a in SidJobActor.All) if (a && a.OnFoot && Near(a.transform.position)) return true;
            foreach (var peer in SidNetPlayer.All) if (peer && !peer.IsOwner && peer.IsSpawned && peer.OnFoot && Near(peer.transform.position)) return true;
            return false;
        }

        // ------------------------------------------------------------ out of sight (GTA-style population recycling)
        /// <summary>Someone could see this spot: the camera looks at it, it is close to the player, or close to a friend
        /// online (whose camera we can't see, so a wide margin).</summary>
        /// <summary>On the player's screen right now.</summary>
        internal bool InView(Vector3 p)
        {
            var cam = SidCamera.I && SidCamera.I.cam ? SidCamera.I.cam : Camera.main;
            if (!cam || !cam.isActiveAndEnabled) return false;
            var v = cam.WorldToViewportPoint(p + Vector3.up);
            return v.z > 0 && v.z < 260 && v.x > -.05f && v.x < 1.05f && v.y > -.05f && v.y < 1.05f;
        }

        internal bool Observed(Vector3 p, float near = 45f)
        {
            var pl = SidPlayer.I;
            if (pl && (pl.transform.position - p).sqrMagnitude < near * near) return true;
            var cam = SidCamera.I && SidCamera.I.cam ? SidCamera.I.cam : Camera.main;
            if (cam && cam.isActiveAndEnabled)
            {
                var v = cam.WorldToViewportPoint(p + Vector3.up);
                if (v.z > 0 && v.z < 260 && v.x > -.12f && v.x < 1.12f && v.y > -.12f && v.y < 1.12f) return true;
            }
            foreach (var peer in SidNetPlayer.All)
                if (peer && !peer.IsOwner && peer.IsSpawned && (peer.transform.position - p).sqrMagnitude < 95 * 95) return true;
            foreach (var q in SidNet.RemotePositions) if ((q - p).sqrMagnitude < 95 * 95) return true;
            return false;
        }

        /// <summary>A free spot in a lane where nobody is looking (as traffic is placed at the start).</summary>
        internal bool FindHiddenLane(System.Random rng, out string from, out string to, out float t, out Vector3 at)
        {
            from = to = null; t = 0; at = default;
            var edges = SidCozyData.Edges;
            if (!BuildGraph() || edges == null || edges.Count == 0) return false;
            for (int tries = 0; tries < 12; tries++)
            {
                var (a, b) = edges[rng.Next(edges.Count)];
                if (rng.Next(2) == 0) (a, b) = (b, a);
                float len = Vector3.Distance(SidCozyData.Nodes[a], SidCozyData.Nodes[b]);
                if (!ValidEdge(a, b) || len < 2 * SpawnClearance + 4) continue;
                float f = Mathf.Lerp(SpawnClearance / len, 1 - SpawnClearance / len, .2f + (float)rng.NextDouble() * .6f);
                var p = LanePosition(a, b, f);
                var dir = (SidCozyData.Nodes[b] - SidCozyData.Nodes[a]).normalized;
                if (Observed(p, 55) || !SpawnClear(p, dir)) continue;
                from = a; to = b; t = f; at = p;
                return true;
            }
            return false;
        }

        /// <summary>A dead-end street at the edge of the map (not the Beacon roundabout): where cars leave and enter town.</summary>
        internal bool Portal(string node) =>
            Adj.TryGetValue(node, out var n) && n.Count == 1 && (SidCozyData.Nodes[node] - SidCozyData.Roundabout).sqrMagnitude > 20 * 20 &&
            Mathf.Max(Mathf.Abs(SidCozyData.Nodes[node].z), -SidCozyData.Nodes[node].x) > 200;

        /// <summary>A free spot just inside another edge street, heading into town, that nobody is looking at.</summary>
        internal bool PortalEntry(System.Random rng, string leaving, out string from, out string to, out float t, out Vector3 at)
        {
            from = to = null; t = 0; at = default;
            var portals = new List<string>();
            foreach (var node in Adj.Keys) if (node != leaving && Portal(node)) portals.Add(node);
            for (int tries = 0; tries < 6 && portals.Count > 0; tries++)
            {
                var p = portals[rng.Next(portals.Count)];
                var nb = Adj[p][0];
                float len = Vector3.Distance(SidCozyData.Nodes[p], SidCozyData.Nodes[nb]);
                if (len < 2 * SpawnClearance + 2) continue;
                float f = (SpawnClearance + 1) / len;
                var spot = LanePosition(p, nb, f);
                var dir = (SidCozyData.Nodes[nb] - SidCozyData.Nodes[p]).normalized;
                if (Observed(spot, 55) || !SpawnClear(spot, dir)) continue;
                from = p; to = nb; t = f; at = spot;
                return true;
            }
            return false;
        }

        /// <summary>The traffic car crossing a junction now (null: none, or not a traffic car).</summary>
        internal SidTrafficCar JunctionHolder(string node) => Reserved.TryGetValue(node, out var driver) ? driver as SidTrafficCar : null;

        public static void Honk(Vector3 at, Transform car = null)
        {
            if (!I) return;
            foreach (var c in I.Cars)
                if (c && (c.transform.position - at).sqrMagnitude < 30 * 30 && Random.value < 0.6f) c.TootBack();
            // anyone standing in the road just in front of the horn steps aside
            if (!car) return;
            I.honkUsers.Clear();
            SidVehiclePlacement.RoadUsersNear(car, 10, I.honkUsers);
            foreach (var u in I.honkUsers)
            {
                if (!u.Person || !u.who) continue;
                var d = u.position - car.position;
                if (Vector3.Dot(d, car.forward) > 0 && Mathf.Abs(Vector3.Dot(d, car.right)) < 2.2f) SidRoadPeople.MakeWay(u.who, car);
            }
        }
        readonly List<SidVehiclePlacement.RoadUser> honkUsers = new List<SidVehiclePlacement.RoadUser>();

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
            return (IsBeacon(from, to) ? 50f : 40f) / 3.6f;      // Dec 2026: brisker town traffic (was 40 / 30)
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
        /// whenever another way exists.  With ahead (a car that steers: the player's), the way round is looked for
        /// street by street: straight on or a turn at the junction ahead, then the shortest way from there that does
        /// not come back through it.  (Without it only a street whose own quickest way on does not lead back counts,
        /// and on this town's even grid the ways round often tie with the way back: the car turned round.)</summary>
        public List<string> RouteTo(string start, string a, string b, string cameFrom = null, ICollection<string> blocked = null, bool ahead = false)
        {
            if (!BuildGraph() || !ValidEdge(a, b) || start == null || !Adj.ContainsKey(start)) return null;
            string banned = b;
            var dist = DistancesTo(a, b, out var towards, blocked);
            // a stop on a dead-end street is only reachable through b: allow the U-turn at the end
            if (start != a && !dist.ContainsKey(start)) { banned = null; dist = DistancesTo(a, null, out towards, blocked); }
            if (blocked != null && start != a && !dist.ContainsKey(start)) return RouteTo(start, a, b, cameFrom, null, ahead);     // no way round: try anyway
            if (start != a && !dist.ContainsKey(start)) return null;
            string first = start == a ? b : towards[start];
            if (cameFrom != null && first == cameFrom)
            {
                float bestCost = (start == a ? 0 : dist[start]) + 260;
                foreach (var nb in Adj[start])
                {
                    if (ahead)
                    {
                        if (nb == cameFrom) continue;
                        // the shortest way on from that street which does not turn round in it to come back through here
                        var shut = blocked != null ? new HashSet<string>(blocked) : new HashSet<string>();
                        shut.Add(nb + ">" + start);
                        var onward = DistancesTo(a, banned, out var way, shut);
                        if (!onward.TryGetValue(nb, out var left)) continue;
                        float through = Vector3.Distance(SidCozyData.Nodes[start], SidCozyData.Nodes[nb]) + left;
                        if (through < bestCost) { bestCost = through; first = nb; towards = way; }
                        continue;
                    }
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
