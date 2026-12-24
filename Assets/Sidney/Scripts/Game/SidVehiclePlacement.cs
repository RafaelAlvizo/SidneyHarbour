using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>One admission policy for authored parking, player resets, traffic and taxis.
    /// Only terrain/paving supports a car. Vehicle footprints reserve space even on layer 2,
    /// with disabled colliders, or before physics has advanced. Failed placements wait off-scene.</summary>
    [DefaultExecutionOrder(-900)]
    public sealed class SidVehiclePlacement : MonoBehaviour
    {
        const float Gap = .18f, PassingClearance = .12f;
        static readonly Dictionary<Transform, Bounds> vehicles = new Dictionary<Transform, Bounds>();
        struct Request { public Vector3 position; public float yaw; public bool street; public float maxDistance; }
        static readonly Dictionary<Transform, Request> pending = new Dictionary<Transform, Request>();
        static readonly Queue<Transform> retryOrder = new Queue<Transform>();
        static RaycastHit[] groundHits = new RaycastHit[64];
        static SidVehiclePlacement instance;
        BoxCollider probe;
        float retryAt;
        Transform[] streetParking;
        bool frontageChanged;
        internal static void FrontageChanged()
        {
            if (instance) instance.frontageChanged = true;
        }
        void LateUpdate()
        {
            if (!frontageChanged || streetParking == null) return;
            frontageChanged = false;
            // Frontages can be built after the authored cars were admitted. Move
            // only unclaimed scenery cars that now obstruct a driveway opening.
            foreach (var t in streetParking)
            {
                if (!t || !t.gameObject.activeInHierarchy || !vehicles.TryGetValue(t, out var shape) ||
                    pending.ContainsKey(t) || t.TryGetComponent<SidVehicle>(out _)) continue;
                var b = Scaled(shape,t);
                if (SidDriveway.BlocksEntrance(t.position+t.rotation*b.center,t.forward,b.extents.z))
                    Place(t,t.position,t.eulerAngles.y);
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { vehicles.Clear(); pending.Clear(); retryOrder.Clear(); fleetHalf = default; instance = null; }
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot() { Ensure(); }
        static void Ensure()
        {
            if (!instance) new GameObject("Vehicle placement").AddComponent<SidVehiclePlacement>();
        }
        void Awake()
        {
            instance = this;
            var go = new GameObject("Placement probe"); go.hideFlags = HideFlags.HideAndDontSave;
            go.transform.SetParent(transform, false); go.layer = 2;
            go.transform.localPosition = Vector3.down * 10000;
            // Keep its native physics shape initialized. Triggers are excluded from all admission queries.
            probe = go.AddComponent<BoxCollider>(); probe.isTrigger = true;
        }
        void Start()
        {
            // Existing scenes predate vehicle metadata. These are the authored vehicle factory roots;
            // models nested inside moving cars must never become separate parking reservations.
            bool Authored(Transform t) => t.name == "parked_car" || t.name.StartsWith("car_", StringComparison.Ordinal) && int.TryParse(t.name.Substring(4), out _);
            bool Nested(Transform t) { for (var p = t.parent; p; p = p.parent) if (Authored(p)) return true; return false; }
            var parked = FindObjectsByType<Transform>().Where(Authored).Where(t => !Nested(t))
                .Where(t => !t.GetComponentInParent<SidVehicle>() && !t.GetComponentInParent<SidTrafficCar>() && !t.GetComponentInParent<SidTownCar>()
                    && t.GetComponentInChildren<Renderer>())
                .OrderBy(t => t.position.x).ThenBy(t => t.position.z).ThenBy(t => t.GetSiblingIndex()).ToArray();
            var coastalPilot = SidWorld.I ? SidWorld.I.GetComponent<SidCoastalPilot>() : null;
            for (int i = 0; i < parked.Length; i++)
            {
                var source = parked[i];
                if (!SidTraffic.I || SidTraffic.I.carPrefabs.Length == 0) { Register(source, Measure(source)); continue; }
                int model = SidTownCar.ModelFor(i, SidTraffic.I.carPrefabs.Length);
                var prefab = SidTownCar.Prefab(model);
                if (!prefab) { Register(source, Measure(source)); continue; }
                var go = Instantiate(prefab, source.position, source.rotation, SidTraffic.I.transform);
                go.name = "Parked " + prefab.name;
                source.gameObject.SetActive(false);
                parked[i] = go.transform;
                SidTownCar.Attach(go, (ulong)(1000 + i), model);
                if (coastalPilot) coastalPilot.FollowParkedCar(source, go.transform);
            }
            streetParking = parked;
            foreach (var t in parked) Place(t, t.position, t.eulerAngles.y);
        }
        void Update()
        {
            if (pending.Count == 0 || Time.unscaledTime < retryAt) return;
            retryAt = Time.unscaledTime + 1;
            while (retryOrder.Count > 0)
            {
                var root = retryOrder.Dequeue();
                if (!pending.TryGetValue(root, out var request)) continue;
                if (!root) { pending.Remove(root); vehicles.Remove(root); continue; }
                if (!Place(root, request.position, request.yaw, request.street, request.maxDistance)) retryOrder.Enqueue(root);
                break;
            }
        }
        public static void Register(Transform root, Bounds bounds) { vehicles[root] = bounds; }
        public static void Forget(Transform root) { vehicles.Remove(root); pending.Remove(root); }
        public static bool Waiting(Transform root) => pending.ContainsKey(root);

        /// <summary>Measure model-space geometry, not a rotated world AABB or a one-size-fits-all box.</summary>
        public static Bounds Measure(Transform root)
        {
            Bounds bounds = default; bool any = false;
            foreach (var r in root.GetComponentsInChildren<Renderer>(true))
            {
                if (r is ParticleSystemRenderer || r is TrailRenderer || r is LineRenderer) continue;
                if (InLamps(r.transform, root)) continue;          // a car's lamp glows (SidCarLights) are no part of its body
                var b = r.localBounds;
                for (int i = 0; i < 8; i++)
                {
                    var corner = b.center + Vector3.Scale(b.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                    var p = root.InverseTransformPoint(r.transform.TransformPoint(corner));
                    if (!any) { bounds = new Bounds(p, Vector3.zero); any = true; } else bounds.Encapsulate(p);
                }
            }
            var body = root.GetComponent<BoxCollider>();
            if (body) { if (!any) bounds = new Bounds(body.center, body.size); else { bounds.Encapsulate(body.center - body.size / 2); bounds.Encapsulate(body.center + body.size / 2); } any = true; }
            return any ? bounds : new Bounds(Vector3.up, new Vector3(1.9f, 2, 3.6f));
        }
        static bool InLamps(Transform t, Transform root)
        {
            for (; t && t != root; t = t.parent) if (t.name == SidCarLights.ContainerName) return true;
            return false;
        }
        public static bool IsGround(Collider c)
        {
            if (!c || c.isTrigger || c.GetComponentInParent<SidVehicle>() || c.GetComponentInParent<SidTrafficCar>()) return false;
            // Terrain physics is optional in this mesh-based project; do not add a package dependency.
            if (c.GetType().Name == "TerrainCollider") return true;
            return (c is MeshCollider || c is BoxCollider) && (c.name.StartsWith("Ground", StringComparison.Ordinal)
                || c.name.StartsWith("Surface", StringComparison.Ordinal) || c.name.StartsWith("Land", StringComparison.Ordinal)
                || c.name == "Roundabout_road" || c.name == "Roundabout_kerbs" || c.name == "Roundabout_pavement" || c.name == "Roundabout_island");
        }
        static bool Road(RaycastHit hit)
        {
            // These classes are authored by SidneySurface. Pavement and kerb meshes are
            // deliberately different supports even though all three are walkable ground.
            var c = hit.collider;
            if (c.name.StartsWith("Surface_1_", StringComparison.Ordinal) || c.name == "Roundabout_road" || c.name.StartsWith("Surface_ResidentialCourt", StringComparison.Ordinal) || c.name == "Surface_ResidentialAlley") return true;
            // The repaired roundabout seam has separate road/kerb submeshes.
            if (c.name != "Surface_Roundabout_Approach_Seam" || !(c is MeshCollider mesh) || hit.triangleIndex < 0) return false;
            int index = hit.triangleIndex * 3;
            var renderer = c.GetComponent<MeshRenderer>();
            var materials = renderer ? renderer.sharedMaterials : Array.Empty<Material>();
            for (int sub = 0; sub < mesh.sharedMesh.subMeshCount; sub++)
            {
                int count = (int)mesh.sharedMesh.GetIndexCount(sub);
                if (index < count) return sub < materials.Length && materials[sub] && materials[sub].name == "M_StreetRoad";
                index -= count;
            }
            return false;
        }
        public static bool Ground(Vector3 at, out float height) => Ground(at, out height, out _);
        static bool Ground(Vector3 at, out float height, out RaycastHit support)
        {
            var origin = new Vector3(at.x, Mathf.Max(4, at.y + 4), at.z);
            int n = Physics.RaycastNonAlloc(origin, Vector3.down, groundHits, 80, SidTraffic.WorldMask, QueryTriggerInteraction.Ignore);
            if (n == groundHits.Length)
            {
                var all = Physics.RaycastAll(origin, Vector3.down, 80, SidTraffic.WorldMask, QueryTriggerInteraction.Ignore);
                groundHits = new RaycastHit[Mathf.Max(groundHits.Length * 2, all.Length + 1)];
                Array.Copy(all, groundHits, all.Length); n = all.Length;
            }
            height = float.NegativeInfinity;
            support = default;
            for (int i = 0; i < n; i++)
            {
                var h = groundHits[i];
                if (IsGround(h.collider) && h.normal.y > .9f && h.point.y > -.6f
                    && h.point.y <= at.y + .6f && h.point.y > height)
                { height = h.point.y; support = h; }
            }
            return !float.IsNegativeInfinity(height);
        }
        internal static Bounds Scaled(Bounds shape, Transform root)
        {
            var scale = root ? root.lossyScale : Vector3.one;
            return new Bounds(Vector3.Scale(shape.center, scale), Vector3.Scale(shape.size, new Vector3(Mathf.Abs(scale.x), Mathf.Abs(scale.y), Mathf.Abs(scale.z))));
        }
        public static bool OnRoad(Transform self, Bounds shape, Vector3 p, Quaternion q) =>
            RoadSupport(Scaled(shape, self), p, q, out _, out _);
        static bool RoadSupport(Bounds b, Vector3 p, Quaternion q, out float lo, out float hi)
        {
            lo = float.PositiveInfinity; hi = float.NegativeInfinity;
            // Include the outline and interior, so a long/rotated vehicle cannot straddle
            // a kerb while its center happens to remain on asphalt.
            int across = Mathf.Max(1, Mathf.CeilToInt(b.size.x / .5f));
            int along = Mathf.Max(1, Mathf.CeilToInt(b.size.z / .5f));
            for (int x = 0; x <= across; x++)
                for (int z = 0; z <= along; z++)
                {
                    var offset = new Vector3(Mathf.Lerp(b.min.x - .03f, b.max.x + .03f, x / (float)across), 0,
                        Mathf.Lerp(b.min.z - .03f, b.max.z + .03f, z / (float)along));
                    if (!Ground(p + q * offset, out float h, out var support) || !Road(support)) return false;
                    lo = Mathf.Min(lo, h); hi = Mathf.Max(hi, h);
                }
            return true;
        }
        static float Radius(Vector3 axis, Quaternion rotation, Vector3 half) =>
            Mathf.Abs(Vector3.Dot(axis, rotation * Vector3.right)) * half.x + Mathf.Abs(Vector3.Dot(axis, rotation * Vector3.forward)) * half.z
                + Mathf.Abs(Vector3.Dot(axis, rotation * Vector3.up)) * half.y;
        static bool Touching(Bounds a, Vector3 p, Quaternion q, Bounds b, Vector3 other, Quaternion rotation, float gap)
            => Penetration(a, p, q, b, other, rotation, gap) > 0;

        internal static float Penetration(Bounds a, Vector3 p, Quaternion q, Bounds b, Vector3 other, Quaternion rotation, float gap)
        {
            float depth = float.MaxValue;
            var d = other + rotation * b.center - p - q * a.center; d.y = 0;
            for (int i = 0; i < 4; i++)
            {
                var axis = (i < 2 ? q : rotation) * (i % 2 == 0 ? Vector3.right : Vector3.forward);
                axis.y = 0; axis.Normalize();
                float overlap = Radius(axis, q, a.extents) + Radius(axis, rotation, b.extents) + gap - Mathf.Abs(Vector3.Dot(d, axis));
                if (overlap <= 0) return 0;
                depth = Mathf.Min(depth, overlap);
            }
            return depth;
        }
        internal static bool PersonTouches(Bounds shape, Vector3 p, Quaternion q, Vector3 at) =>
            Mathf.Abs(at.y - p.y) < 3 && Touching(shape, p, q,
                new Bounds(Vector3.up * .8f, new Vector3(.8f, 1.6f, .8f)), at, Quaternion.identity, Gap);
        // Resolve a pedestrian capsule against every registered vehicle, including the
        // animated traffic on Ignore Raycast and town cars without a driver.
        internal static Vector3 KeepOutsideCars(Vector3 at, float radius = .36f)
        {
            foreach (var pair in vehicles)
            {
                var car = pair.Key;
                if (!car || (at - car.position).sqrMagnitude > 36 || !car.gameObject.activeInHierarchy || pending.ContainsKey(car)) continue;
                at = Outside(at, radius, Scaled(pair.Value, car), car.position, car.rotation);
            }
            return at;
        }

        internal static Vector3 Outside(Vector3 at, float radius, Bounds b, Vector3 centre, Quaternion rotation)
        {
            var right = rotation * Vector3.right;
            var forward = rotation * Vector3.forward;
            var delta = at - centre - rotation * b.center;
            float y = Vector3.Dot(delta,rotation * Vector3.up);
            if (y > b.extents.y || y < -b.extents.y - 1.6f) return at;
            float x = Vector3.Dot(delta,right), z = Vector3.Dot(delta,forward);
            float dx = b.extents.x + radius - Mathf.Abs(x), dz = b.extents.z + radius - Mathf.Abs(z);
            if (dx <= 0 || dz <= 0) return at;
            var correction = dx < dz ? right * (Mathf.Sign(x) * dx) : forward * (Mathf.Sign(z) * dz);
            correction.y = 0;
            return at + correction;
        }

        internal static Vector3 KeepOutsidePeople(Vector3 at)
        {
            void Avoid(Vector3 p)
            {
                if (Mathf.Abs(p.y - at.y) > 1.35f) return;
                var away = at - p; away.y = 0;
                if (away.sqrMagnitude >= .68f * .68f) return;
                at += (away.sqrMagnitude < .00001f ? Vector3.forward : away.normalized) * (.68f - away.magnitude);
            }
            foreach (var n in SidNPC.All) if (n && n.isActiveAndEnabled && !n.atHome && !n.Knocked) Avoid(n.transform.position);
            foreach (var w in SidWalker.All) if (w && w.isActiveAndEnabled && w.Visible && !w.Knocked) Avoid(w.transform.position);
            foreach (var a in SidJobActor.All) if (a && a.OnFoot) Avoid(a.transform.position);
            return at;
        }

        internal static bool LegalParking(Transform car, Bounds shape)
        {
            var p = car.position;
            if (InDriveway(car, shape)) return true;
            if (!ParkingClear(car, shape, p, car.rotation) || !OnRoad(car, shape, p, car.rotation)) return false;
            foreach (var bay in Bays(car, shape, p, 2.2f, visiting: true))
            {
                if (Mathf.Abs(Mathf.DeltaAngle(car.eulerAngles.y, bay.yaw)) > 4) continue;
                if (Mathf.Abs(Vector3.Dot(car.right, p - bay.pos)) < .36f) return true;
            }
            return false;
        }

        static Vector2 fleetHalf;
        static Vector2 TrafficExtents()
        {
            if (fleetHalf.x > 0) return fleetHalf;
            var half = Vector2.zero;
            var traffic = SidTraffic.I;
            if (traffic && traffic.carPrefabs != null)
                foreach (var prefab in traffic.carPrefabs.Concat(new[] { SidTownCar.Prefab(-1), SidTownCar.Prefab(-2) }))
                {
                    if (!prefab) continue;
                    var b = Scaled(Measure(prefab.transform), prefab.transform);
                    half.x = Mathf.Max(half.x, Mathf.Abs(b.center.x) + b.extents.x);
                    half.y = Mathf.Max(half.y, Mathf.Abs(b.center.z) + b.extents.z);
                }
            if (half.x > 0) fleetHalf = half;
            return half.x > 0 ? half : new Vector2(1.1f, 2);
        }
        public static bool ParkingClear(Transform self, Bounds shape, Vector3 p, Quaternion q) =>
            ParkingClear(Scaled(shape, self), p, q, TrafficExtents());
        static bool ParkingClear(Bounds b, Vector3 p, Quaternion q, Vector2 trafficHalf)
        {
            if (!SidCozyData.Load()) return false;
            // Empty lanes are still travel space. A parked car must not reserve a route that
            // will become occupied when the next traffic vehicle or taxi reaches this edge.
            foreach (var edge in SidCozyData.Edges)
            {
                var a = SidCozyData.Nodes[edge.a]; var end = SidCozyData.Nodes[edge.b];
                var delta = end - a;
                if (delta.sqrMagnitude < .01f) continue;
                float lane = Mathf.Abs(a.z) < .5f && Mathf.Abs(end.z) < .5f ? SidCozyData.BeaconLane : SidCozyData.Lane;
                var corridor = new Bounds(Vector3.zero, new Vector3(2 * (lane + trafficHalf.x), 2, delta.magnitude + 2 * trafficHalf.y));
                if (Touching(b, p, q, corridor, (a + end) / 2, Quaternion.LookRotation(delta), PassingClearance)) return false;
            }
            var local = Quaternion.Inverse(q) * (SidCozyData.Roundabout - p) - b.center;
            float x = Mathf.Max(0, Mathf.Abs(local.x) - b.extents.x), z = Mathf.Max(0, Mathf.Abs(local.z) - b.extents.z);
            float radius = SidCozyData.RoundaboutR + trafficHalf.x + Gap;
            return x * x + z * z >= radius * radius;
        }
        internal struct RoadUser
        {
            public Bounds body;
            public Vector3 position;
            public Quaternion rotation;
            public string label;
            /// <summary>The vehicle root or the person (null for a LAN visitor known only by position).</summary>
            public Transform who;
            /// <summary>A person's walking velocity (zero for vehicles and anyone whose motion isn't known).</summary>
            public Vector3 velocity;
            public bool Person => label == PersonLabel;
        }
        internal const string PersonLabel = "pedestrian";

        internal static void RoadUsersNear(Transform self, float reach, List<RoadUser> result)
        {
            result.Clear();
            var centre = self.position;
            float range = reach * reach;
            foreach (var entry in vehicles)
            {
                var other = entry.Key;
                if (!other || other == self || !other.gameObject.activeInHierarchy || pending.ContainsKey(other)) continue;
                var point = other.position;
                if ((point - centre).sqrMagnitude > range) continue;
                result.Add(new RoadUser { body = Scaled(entry.Value, other), position = point, rotation = other.rotation, label = other.name, who = other });
            }
            void Person(Vector3 p, Transform who, Vector3 velocity)
            {
                if ((p - centre).sqrMagnitude <= range && Mathf.Abs(p.y - centre.y)<2.5f)
                    result.Add(new RoadUser { body = new Bounds(Vector3.up*.8f,new Vector3(.65f,1.6f,.65f)),
                        position = p, rotation = Quaternion.identity, label = PersonLabel, who = who, velocity = velocity });
            }
            var player = SidPlayer.I;
            if (player && !player.InVehicle && !player.RidingIn)
                Person(player.transform.position, player.transform, player.TryGetComponent<CharacterController>(out var cc) ? cc.velocity : Vector3.zero);
            foreach (var npc in SidNPC.All)
                if (npc && npc.isActiveAndEnabled && !npc.atHome) Person(npc.transform.position, npc.transform, npc.agent && npc.agent.enabled ? npc.agent.velocity : Vector3.zero);
            foreach (var walker in SidWalker.All)
                if (walker && walker.isActiveAndEnabled && walker.Visible) Person(walker.transform.position, walker.transform, walker.agent && walker.agent.enabled ? walker.agent.velocity : Vector3.zero);
            foreach (var actor in SidJobActor.All) if (actor && actor.OnFoot) Person(actor.transform.position, actor.transform, Vector3.zero);
            foreach (var peer in SidNetPlayer.All)
                if (peer && !peer.IsOwner && peer.IsSpawned && peer.OnFoot) Person(peer.transform.position, peer.transform, Vector3.zero);
            if (SidNet.I) foreach (var p in SidNet.RemotePositions) Person(p, null, Vector3.zero);
        }

        internal static bool Intersects(Bounds car, Vector3 position, Quaternion rotation, RoadUser other) =>
            Mathf.Abs(position.y-other.position.y)<2.5f && Touching(car,position,rotation,other.body,other.position,other.rotation,.035f);

        // Spawns need room to settle; existing traffic can pass through smaller, still positive gaps.
        public static bool VehiclesClear(Transform self, Bounds shape, Vector3 p, Quaternion q, float gap = Gap, bool allowSeparation = false)
        {
            shape = Scaled(shape, self);
            foreach (var entry in vehicles)
            {
                var other = entry.Key;
                if (!other || other == self || !other.gameObject.activeInHierarchy || pending.ContainsKey(other)) continue;
                var at = other.position;
                if ((at - p).sqrMagnitude > 256 && shape.size.sqrMagnitude < 100 && entry.Value.size.sqrMagnitude < 100 &&
                    other.lossyScale.sqrMagnitude < 4) continue;
                var body = Scaled(entry.Value, other);
                float depth = Penetration(shape, p, q, body, at, other.rotation, gap);
                if (depth <= 0) continue;
                // Two overlapping cars after a network correction can separate, but
                // moving out of one must never give permission to enter another.
                if (!allowSeparation || depth >= Penetration(shape, self.position, self.rotation, body, at, other.rotation, gap))
                { whyKind = "vehicle "; whyOther = other; return false; }
            }
            // Player/visitor bodies can be on Ignore Raycast or have no physical collider.
            var player = SidPlayer.I;
            if (player && (!player.InVehicle || player.InVehicle.transform != self) && !player.RidingIn && PersonTouches(shape, p, q, player.transform.position)) { whyKind = "player"; whyOther = null; return false; }
            if (SidNet.I) foreach (var at in SidNet.RemotePositions) if (PersonTouches(shape, p, q, at)) return false;
            return true;
        }
        /// <summary>A pose a MOVING car may drive through (going round something): all wheels on asphalt, the moving
        /// clearance from other vehicles (smaller than the spawn clearance, as in real traffic) and no static solid.</summary>
        internal static bool PassPose(Transform self, Bounds shape, Vector3 p, Quaternion q)
        {
            Ensure();
            var b = Scaled(shape, self);
            whyKind = "road"; whyOther = null;
            if (!RoadSupport(b, p, q, out _, out float hi)) return false;
            p.y = hi - b.min.y + .025f;
            if (!VehiclesClear(self, shape, p, q, PassingClearance)) return false;
            var center = p + q * b.center;
            instance.probe.center = Vector3.zero; instance.probe.size = b.size + Vector3.one * .1f;
            foreach (var collider in Physics.OverlapBox(center, b.extents + Vector3.one * .05f, q, ~(1 << 4), QueryTriggerInteraction.Ignore))
            {
                if (self && collider.transform.IsChildOf(self)) continue;
                if (collider.GetComponentInParent<SidTrafficCar>() || collider.GetComponentInParent<SidVehicle>()) continue;
                if (!Physics.ComputePenetration(instance.probe, center, q, collider, collider.transform.position, collider.transform.rotation, out var away, out var depth)) continue;
                if (IsGround(collider) && away.y > .7f && depth < .2f) continue;
                whyKind = ""; whyOther = collider.transform;
                return false;
            }
            whyKind = ""; whyOther = null;
            return true;
        }
        /// <summary>Why the last PassPose (or VehiclesClear) failed, for diagnostics: road, a vehicle or the solid in the
        /// way. Kept as parts so the frame-by-frame checks build no strings.</summary>
        static string whyKind = ""; static Transform whyOther;
        internal static string PassPoseWhy
        {
            get => whyKind + (whyOther ? whyOther.name : "");
            set { whyKind = value; whyOther = null; }
        }
        public static bool TryPose(Transform self, Bounds shape, Vector3 desired, float yaw, out Vector3 position, out Quaternion rotation, bool street = true)
        {
            position = desired; rotation = Quaternion.identity;
            bool Finite(float v) => !float.IsNaN(v) && !float.IsInfinity(v);
            if (!Finite(desired.x) || !Finite(desired.y) || !Finite(desired.z) || !Finite(yaw)
                || !Finite(shape.center.sqrMagnitude) || !Finite(shape.size.sqrMagnitude) || shape.size.x <= 0 || shape.size.y <= 0 || shape.size.z <= 0) return false;
            rotation = Quaternion.Euler(0, yaw, 0);
            Ensure(); Physics.SyncTransforms();
            var b = Scaled(shape, self); var half = b.extents;
            if (!Finite(b.size.sqrMagnitude) || half.x <= 0 || half.y <= 0 || half.z <= 0) return false;
            float lo = float.PositiveInfinity, hi = float.NegativeInfinity;
            if (street)
            {
                if (!RoadSupport(b, desired, rotation, out lo, out hi)) return false;
            }
            else for (int i = 0; i < 5; i++)
            {
                var offset = i == 0 ? Vector3.zero : new Vector3((i & 1) == 0 ? half.x : -half.x, 0, (i & 2) == 0 ? half.z : -half.z);
                var sample = desired + rotation * new Vector3(b.center.x + offset.x, 0, b.center.z + offset.z);
                if (!Ground(sample, out float ground)) return false;
                lo = Mathf.Min(lo, ground); hi = Mathf.Max(hi, ground);
            }
            if (hi - lo > .45f) return false;
            position.y = hi - b.min.y + .025f;
            if (!VehiclesClear(self, shape, position, rotation)) return false;
            foreach (var npc in SidNPC.All)
                if (npc && npc.isActiveAndEnabled && !npc.atHome && PersonTouches(b, position, rotation, npc.transform.position)) return false;
            foreach (var walker in SidWalker.All)
                if (walker && walker.isActiveAndEnabled && PersonTouches(b, position, rotation, walker.transform.position)) return false;
            foreach (var actor in SidJobActor.All)
                if (actor && actor.OnFoot && PersonTouches(b, position, rotation, actor.transform.position)) return false;
            var center = position + rotation * b.center;
            instance.probe.center = Vector3.zero; instance.probe.size = b.size + Vector3.one * (Gap * 2);
            foreach (var collider in Physics.OverlapBox(center, half + Vector3.one * Gap, rotation, ~(1 << 4), QueryTriggerInteraction.Ignore))
            {
                if (self && collider.transform.IsChildOf(self)) continue;
                if (!Physics.ComputePenetration(instance.probe, center, rotation, collider, collider.transform.position, collider.transform.rotation, out var away, out var depth)) continue;
                if (IsGround(collider) && away.y > .7f && depth < Gap + .06f) continue;
                return false;
            }
            return true;
        }
        internal struct Bay { public Vector3 pos; public float yaw, s; public string u, v; }

        // Use the tangent and right-hand verge of the actual street for every body style.
        internal static List<Bay> Bays(Transform root, Bounds shape, Vector3 near, float reach, HashSet<(string, string)> skip = null, bool visiting = false)
        {
            var result = new List<Bay>();
            if (!SidCozyData.Load()) return result;
            var body = Scaled(shape, root);
            foreach (var edge in SidCozyData.Edges)
            for (int side = 0; side < 2; side++)
            {
                string u = side == 0 ? edge.a : edge.b, v = side == 0 ? edge.b : edge.a;
                if (skip != null && skip.Contains((u, v))) continue;
                var a = SidCozyData.Nodes[u]; var delta = SidCozyData.Nodes[v] - a;
                float length = delta.magnitude, margin = length < 40 ? 10 : 16;
                if (length < 2 * margin + 4) continue;
                var dir = delta / length; var right = Vector3.Cross(Vector3.up, dir);
                float closest = Mathf.Clamp(Vector3.Dot(near - a, dir), margin, length - margin);
                var q = Quaternion.LookRotation(dir); var offset = q * body.center; offset.y = 0;
                float outer = SidTraffic.HalfWidth(u, v) - body.extents.x - .05f;
                float lane = Mathf.Abs(a.z) < .5f && Mathf.Abs((a + delta).z) < .5f ? SidCozyData.BeaconLane : SidCozyData.Lane;
                float inner = lane + TrafficExtents().x + body.extents.x + PassingClearance + .025f;
                if (outer < inner || (a + dir * closest - near).sqrMagnitude > (reach + 7) * (reach + 7)) continue;
                int steps = Mathf.CeilToInt(Mathf.Min(length, reach + 6) / 2.4f);
                for (int step = -steps; step <= steps; step++)
                {
                    float distance = closest + step * 2.4f;
                    if (distance < margin || distance > length - margin) continue;
                    for (int band = 0; band < 3; band++)
                    {
                        var p = a + dir * distance + right * Mathf.Lerp(outer, inner, band * .5f) - offset;
                        p.y = near.y;
                        if ((p - near).sqrMagnitude > reach * reach || SidDriveway.BlocksEntrance(p + offset,dir,body.extents.z)) continue;
                        // Keep ambient parked cars away from storefronts. Visitors can use
                        // the curb beside a shop while leaving its entrance clear.
                        bool front = false;
                        foreach (var venue in SidStore.All)
                            if (venue && venue.outside && (venue.DoorPosition-p).sqrMagnitude < (visiting ? 9 : 81)) { front=true; break; }
                        if (!front)
                            result.Add(new Bay { pos = p, yaw = q.eulerAngles.y, u = u, v = v, s = distance });
                    }
                }
            }
            result.Sort((a, b) => (a.pos - near).sqrMagnitude.CompareTo((b.pos - near).sqrMagnitude));
            return result;
        }

        internal static bool InDriveway(Transform root, Bounds shape) => InDriveway(root, shape, root.position, root.rotation);

        internal static bool InDriveway(Transform root, Bounds shape, Vector3 position, Quaternion rotation)
        {
            foreach (var door in FindObjectsByType<SidGarageDoor>(FindObjectsSortMode.None))
                if (door.InGarage(position)) return true;
            var b = Scaled(shape, root);
            foreach (var drive in SidDriveway.All)
                if (drive && drive.Contains(b, position, rotation)) return true;
            foreach (int x in new[] { -1, 1 })
            foreach (int z in new[] { -1, 1 })
            {
                var p = position + rotation * (b.center + new Vector3(x * b.extents.x, -b.extents.y, z * b.extents.z) * .90f);
                bool onDrive = Ground(p, out _, out var hit) && hit.collider.name.IndexOf("Driveway", StringComparison.OrdinalIgnoreCase) >= 0;
                if (!onDrive && SidHousing.I && SidHousing.I.InDriveway(p)) onDrive = true;
                if (!onDrive) return false;
            }
            return true;
        }

        internal static bool RoadAt(Vector3 at) => Ground(at, out _, out var support) && Road(support);

        public static bool Find(Transform self, Bounds shape, Vector3 desired, float yaw, out Vector3 position, out Quaternion rotation, bool street = true, float maxDistance = float.PositiveInfinity)
        {
            position = desired; rotation = Quaternion.identity;
            var b = Scaled(shape, self); var trafficHalf = TrafficExtents();
            bool Candidate(Vector3 at, out Vector3 posePosition, out Quaternion poseRotation)
            {
                return TryPose(self, shape, at, yaw, out posePosition, out poseRotation, street)
                    && (posePosition - desired).sqrMagnitude <= maxDistance * maxDistance
                    && ParkingClear(b, posePosition, poseRotation, trafficHalf);
            }
            if (float.IsNaN(yaw) || float.IsInfinity(yaw) || float.IsNaN(desired.sqrMagnitude) || float.IsInfinity(desired.sqrMagnitude)) return false;
            if (street)
            {
                var facing = Quaternion.Euler(0, yaw, 0);
                if (!RoadAt(desired) && InDriveway(self, shape, desired, facing) && ParkingClear(b, desired, facing, trafficHalf)
                    && TryPose(self, shape, desired, yaw, out position, out rotation, false)) return true;
                // A previously saved or manually parked car keeps its exact pose when it already occupies a legal bay.
                foreach (var bay in Bays(self, shape, desired, 2.2f, visiting: true))
                {
                    var right = Quaternion.Euler(0, bay.yaw, 0) * Vector3.right;
                    if (Mathf.Abs(Mathf.DeltaAngle(bay.yaw, yaw)) > 4 || Mathf.Abs(Vector3.Dot(desired - bay.pos, right)) > .34f) continue;
                    if (Candidate(desired, out position, out rotation)) return true;
                    break;
                }
                float reach = Mathf.Min(maxDistance, 95f);
                foreach (var bay in Bays(self, shape, desired, reach))
                    if ((bay.pos - desired).sqrMagnitude <= maxDistance * maxDistance &&
                        ParkingClear(b, bay.pos, Quaternion.Euler(0, bay.yaw, 0), trafficHalf)
                        && TryPose(self, shape, bay.pos, bay.yaw, out position, out rotation)) return true;
                return false;
            }
            if (Candidate(desired, out position, out rotation)) return true;
            var q = Quaternion.Euler(0, yaw, 0);
            for (int ring = 1; ring <= 12; ring++)
                foreach (var offset in new[] { Vector3.forward, Vector3.back, Vector3.right, Vector3.left,
                    new Vector3(1, 0, 1), new Vector3(-1, 0, 1), new Vector3(1, 0, -1), new Vector3(-1, 0, -1) })
                {
                    var candidate = desired + q * new Vector3(offset.x * (b.size.x + .6f) * ring, 0, offset.z * (b.size.z + .6f) * ring);
                    if (Candidate(candidate, out position, out rotation)) return true;
                }
            return false;
        }
        public static bool Place(Transform root, Vector3 desired, float yaw, bool street = true, float maxDistance = float.PositiveInfinity)
        {
            Ensure();
            var player = root.GetComponent<SidVehicle>();
            if (player && player.playerCar && (!SidHousing.I || SidHousing.I.Owned == null)) { player.WaitForHome(); return false; }
            if (!vehicles.TryGetValue(root, out var shape)) Register(root, shape = Measure(root));
            if (!Find(root, shape, desired, yaw, out var p, out var q, street, maxDistance))
            {
                if (!pending.ContainsKey(root))
                {
                    retryOrder.Enqueue(root);
                    Debug.LogWarning("Vehicle placement deferred: " + root.name + " near " + desired);
                }
                pending[root] = new Request { position = desired, yaw = yaw, street = street, maxDistance = maxDistance };
                root.gameObject.SetActive(false); return false;
            }
            pending.Remove(root); root.SetPositionAndRotation(p, q); root.gameObject.SetActive(true);
            Physics.SyncTransforms(); return true;
        }
    }
}
