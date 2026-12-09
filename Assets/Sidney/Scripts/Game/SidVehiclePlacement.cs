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
        const float Gap = .18f;
        static readonly Dictionary<Transform, Bounds> vehicles = new Dictionary<Transform, Bounds>();
        struct Request { public Vector3 position; public float yaw; public bool street; public float maxDistance; }
        static readonly Dictionary<Transform, Request> pending = new Dictionary<Transform, Request>();
        static RaycastHit[] groundHits = new RaycastHit[64];
        static SidVehiclePlacement instance;
        BoxCollider probe;
        float retryAt;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { vehicles.Clear(); pending.Clear(); instance = null; }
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
            }
            foreach (var t in parked) Place(t, t.position, t.eulerAngles.y);
        }
        void Update()
        {
            if (pending.Count == 0 || Time.unscaledTime < retryAt) return;
            retryAt = Time.unscaledTime + 1;
            foreach (var pair in pending.ToArray())
            {
                if (!pair.Key) { pending.Remove(pair.Key); vehicles.Remove(pair.Key); continue; }
                Place(pair.Key, pair.Value.position, pair.Value.yaw, pair.Value.street, pair.Value.maxDistance);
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
            if (c.name.StartsWith("Surface_1_", StringComparison.Ordinal) || c.name == "Roundabout_road") return true;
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
        static Bounds Scaled(Bounds shape, Transform root)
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
        {
            var d = other + rotation * b.center - p - q * a.center; d.y = 0;
            for (int i = 0; i < 4; i++)
            {
                var axis = (i < 2 ? q : rotation) * (i % 2 == 0 ? Vector3.right : Vector3.forward);
                axis.y = 0; axis.Normalize();
                if (Mathf.Abs(Vector3.Dot(d, axis)) >= Radius(axis, q, a.extents) + Radius(axis, rotation, b.extents) + gap) return false;
            }
            return true;
        }
        static bool PersonTouches(Bounds shape, Vector3 p, Quaternion q, Vector3 at) =>
            Mathf.Abs(at.y - p.y) < 3 && Touching(shape, p, q,
                new Bounds(Vector3.up * .8f, new Vector3(.8f, 1.6f, .8f)), at, Quaternion.identity, Gap);
        static Vector2 TrafficExtents()
        {
            var half = Vector2.zero;
            var traffic = SidTraffic.I;
            if (traffic && traffic.carPrefabs != null)
                foreach (var prefab in traffic.carPrefabs)
                {
                    if (!prefab) continue;
                    var b = Scaled(Measure(prefab.transform), prefab.transform);
                    half.x = Mathf.Max(half.x, Mathf.Abs(b.center.x) + b.extents.x);
                    half.y = Mathf.Max(half.y, Mathf.Abs(b.center.z) + b.extents.z);
                }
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
                if (Touching(b, p, q, corridor, (a + end) / 2, Quaternion.LookRotation(delta), Gap)) return false;
            }
            var local = Quaternion.Inverse(q) * (SidCozyData.Roundabout - p) - b.center;
            float x = Mathf.Max(0, Mathf.Abs(local.x) - b.extents.x), z = Mathf.Max(0, Mathf.Abs(local.z) - b.extents.z);
            float radius = SidCozyData.RoundaboutR + trafficHalf.x + Gap;
            return x * x + z * z >= radius * radius;
        }
        // Spawns need room to settle; existing traffic can pass through smaller, still positive gaps.
        public static bool VehiclesClear(Transform self, Bounds shape, Vector3 p, Quaternion q, float gap = Gap)
        {
            shape = Scaled(shape, self);
            foreach (var entry in vehicles)
            {
                var other = entry.Key;
                if (!other || other == self || !other.gameObject.activeInHierarchy || pending.ContainsKey(other)) continue;
                if (Touching(shape, p, q, Scaled(entry.Value, other), other.position, other.rotation, gap)) return false;
            }
            // Player/visitor bodies can be on Ignore Raycast or have no physical collider.
            var player = SidPlayer.I;
            if (player && (!player.InVehicle || player.InVehicle.transform != self) && !player.RidingIn && PersonTouches(shape, p, q, player.transform.position)) return false;
            if (SidNet.I) foreach (var at in SidNet.RemotePositions) if (PersonTouches(shape, p, q, at)) return false;
            return true;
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
        public static bool Find(Transform self, Bounds shape, Vector3 desired, float yaw, out Vector3 position, out Quaternion rotation, bool street = true, float maxDistance = float.PositiveInfinity)
        {
            var b = Scaled(shape, self); var trafficHalf = TrafficExtents();
            bool Candidate(Vector3 at, out Vector3 posePosition, out Quaternion poseRotation)
            {
                return TryPose(self, shape, at, yaw, out posePosition, out poseRotation, street)
                    && (posePosition - desired).sqrMagnitude <= maxDistance * maxDistance
                    && ParkingClear(b, posePosition, poseRotation, trafficHalf);
            }
            if (Candidate(desired, out position, out rotation)) return true;
            if (float.IsNaN(yaw) || float.IsInfinity(yaw) || float.IsNaN(desired.sqrMagnitude) || float.IsInfinity(desired.sqrMagnitude)) return false;
            var q = Quaternion.Euler(0, yaw, 0);
            if (street && SidCozyData.Load())
            {
                // Search along actual curbside road bays, rather than stepping laterally
                // from one narrow bay straight onto the sidewalk or into a traffic lane.
                float reach = Mathf.Min(maxDistance, Mathf.Max(b.size.x, b.size.z) * 12 + 8);
                var bays = new List<Vector3>();
                foreach (var edge in SidCozyData.Edges)
                {
                    var a = SidCozyData.Nodes[edge.a]; var delta = SidCozyData.Nodes[edge.b] - a;
                    float length = delta.magnitude;
                    if (length < 36) continue;
                    var along = delta / length; var right = Vector3.Cross(Vector3.up, along);
                    float closest = Mathf.Clamp(Vector3.Dot(desired - a, along), 18, length - 18);
                    float bodyRadius = Radius(right, q, b.extents);
                    float lane = Mathf.Abs(a.z) < .5f && Mathf.Abs((a + delta).z) < .5f ? SidCozyData.BeaconLane : SidCozyData.Lane;
                    float inner = lane + trafficHalf.x + bodyRadius + Gap + .04f;
                    float outer = SidTraffic.HalfWidth(edge.a, edge.b) - bodyRadius - .04f;
                    if (outer < inner || Vector3.Distance(a + along * closest, new Vector3(desired.x, 0, desired.z)) > reach) continue;
                    var centerOffset = q * b.center; centerOffset.y = 0;
                    for (int step = 0; step <= Mathf.CeilToInt(reach); step++)
                        foreach (int direction in step == 0 ? new[] { 1 } : new[] { -1, 1 })
                        {
                            float distance = closest + step * direction;
                            if (distance < 18 || distance > length - 18) continue;
                            // Surface-plan edges are quantized to cells. Sample the usable bay
                            // width too, then let actual asphalt support determine its boundary.
                            for (float side = inner; side <= outer; side += .1f)
                                foreach (int bank in new[] { -1, 1 })
                                {
                                    var at = a + along * distance + right * (bank * side) - centerOffset; at.y = desired.y;
                                    if ((at - desired).sqrMagnitude <= reach * reach) bays.Add(at);
                                }
                        }
                }
                foreach (var bay in bays.OrderBy(at => (at - desired).sqrMagnitude))
                    if (Candidate(bay, out position, out rotation)) return true;
            }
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
                if (!pending.ContainsKey(root)) Debug.LogWarning("Vehicle placement deferred: " + root.name + " near " + desired);
                pending[root] = new Request { position = desired, yaw = yaw, street = street, maxDistance = maxDistance };
                root.gameObject.SetActive(false); return false;
            }
            pending.Remove(root); root.SetPositionAndRotation(p, q); root.gameObject.SetActive(true);
            Physics.SyncTransforms(); return true;
        }
    }
}
