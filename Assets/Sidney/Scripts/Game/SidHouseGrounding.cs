using System;
using System.Collections.Generic;
using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>Terrain support shared by previews, built houses, visiting houses and the town's residential producer.</summary>
    public static class SidHouseGrounding
    {
        public const string SupportName = "Residential terrain support";
        /// <summary>A named town house's own front path and driveway (SidneyRebuild.Approach): not part of its footprint.</summary>
        public const string ApproachName = "Front path and driveway";
        // Outdoor controller: 0.35 m step offset, with 0.03 m skin clearance.
        public const float MaximumRise = .32f;
        const int Mask = ~((1 << 2) | (1 << 4) | (1 << 8));
        static readonly RaycastHit[] Hits = new RaycastHit[64];
        static readonly Dictionary<Mesh, int[]> TriangleEnds = new Dictionary<Mesh, int[]>();

        public struct Support
        {
            public float baseY, minY, maxY, approachY, extraDepth;
            public int missing;
            public bool fits;
            public List<Bounds> foundations, steps;
        }

        public static bool IsGround(Collider c) => c && !c.GetComponentInParent<SidRoom>() &&
            (c.name == "Lawn" && c.GetComponent<Renderer>() || c is MeshCollider &&
                (c.name.StartsWith("Ground", StringComparison.Ordinal) || c.name.StartsWith("Surface", StringComparison.Ordinal) || c.name.StartsWith("Land", StringComparison.Ordinal)));

        static bool Surface(RaycastHit hit)
        {
            if (hit.normal.y < .65f) return false;
            var collider = hit.collider as MeshCollider; var renderer = hit.collider.GetComponent<Renderer>();
            if (!collider || !renderer || !collider.sharedMesh || hit.triangleIndex < 0) return true;
            var mesh = collider.sharedMesh;
            if (!TriangleEnds.TryGetValue(mesh, out var ends))
            {
                ends = new int[mesh.subMeshCount]; int end = 0;
                for (int i = 0; i < ends.Length; i++) { end += (int)mesh.GetIndexCount(i) / 3; ends[i] = end; }
                TriangleEnds[mesh] = ends;
            }
            var materials = renderer.sharedMaterials;
            int sub = Array.FindIndex(ends, end => hit.triangleIndex < end);
            if (sub < 0 || sub >= materials.Length || !materials[sub]) return true;
            string name = materials[sub].name;
            return !name.StartsWith("M_Trim", StringComparison.Ordinal) && !name.StartsWith("M_Wood", StringComparison.Ordinal) &&
                !name.Contains("Boundary");
        }

        public static bool TryHeight(Vector3 point, out float height)
        {
            var ray = new Ray(point + Vector3.up * 8, Vector3.down);
            int count = Physics.RaycastNonAlloc(ray, Hits, 24, Mask, QueryTriggerInteraction.Ignore);
            var results = count == Hits.Length ? Physics.RaycastAll(ray, 24, Mask, QueryTriggerInteraction.Ignore) : Hits;
            if (count == Hits.Length) count = results.Length;
            height = float.NegativeInfinity;
            for (int i = 0; i < count; i++)
            {
                var hit = results[i]; if (!IsGround(hit.collider)) continue;
                // A merged terrain collider can contain fence/table caps above the actual lawn.
                for (int layer = 0; layer < 16; layer++)
                {
                    if (Surface(hit)) { height = Mathf.Max(height, hit.point.y); break; }
                    if (!hit.collider.Raycast(new Ray(hit.point + Vector3.down * .003f, Vector3.down), out hit, 24)) break;
                }
            }
            return !float.IsNegativeInfinity(height);
        }

        public static float Height(Vector3 point, float fallback) => TryHeight(point, out float height) ? height : fallback;

        public static Support Measure(SidHousePlot plot, SidHouseType type)
        {
            var origin = plot.HousePosition(type, plot.groundY);
            float room = plot.size.y / 2 - plot.FrontZ(type) - type.stepsFront - .05f;
            return Measure(type, origin, plot.Rotation, Vector3.one, plot.groundY, Mathf.Max(0, room));
        }

        public static Support Measure(SidHouseType type, Vector3 origin, Quaternion rotation, Vector3 scale, float fallback, float availableApproach = 1f)
        {
            var result = new Support { minY = float.PositiveInfinity, maxY = float.NegativeInfinity,
                foundations = new List<Bounds>(), steps = new List<Bounds>(), fits = true };
            Vector3 World(float x, float z) => new Vector3(origin.x, fallback, origin.z) + rotation * new Vector3(x * scale.x, 0, z * scale.z);
            void Sample(float x0, float x1, float z0, float z1)
            {
                int nx = Mathf.Max(1, Mathf.CeilToInt((x1 - x0) * scale.x / .35f));
                int nz = Mathf.Max(1, Mathf.CeilToInt((z1 - z0) * scale.z / .35f));
                for (int i = 0; i <= nx; i++) for (int j = 0; j <= nz; j++)
                {
                    if (!TryHeight(World(Mathf.Lerp(x0 + .015f, x1 - .015f, i / (float)nx), Mathf.Lerp(z0 + .015f, z1 - .015f, j / (float)nz)), out float y))
                    { result.missing++; continue; }
                    result.minY = Mathf.Min(result.minY, y); result.maxY = Mathf.Max(result.maxY, y);
                }
            }
            Sample(type.bodyMin.x, type.bodyMax.x, type.bodyMin.z, type.bodyMax.z);
            Bounds first = new Bounds(); float firstTop = float.PositiveInfinity;
            foreach (var box in type.colliders)
            {
                if (box.center.z <= 0 || box.size.x < .8f || box.max.y > type.deckTop + .01f) continue;
                Sample(box.min.x, box.max.x, box.min.z, box.max.z);
                if (box.max.y < firstTop) { firstTop = box.max.y; first = box; }
            }
            if (float.IsNegativeInfinity(result.maxY)) result.minY = result.maxY = fallback;
            result.baseY = result.maxY;
            int extra = 0;
            for (int iteration = 0; iteration < 4; iteration++)
            {
                result.approachY = Height(World(type.StepsCentreX, type.stepsFront + (extra * .28f + .08f) / scale.z), fallback);
                int next = Mathf.Max(0, Mathf.CeilToInt((result.baseY + firstTop * scale.y - result.approachY) / MaximumRise) - 1);
                if (next == extra) break;
                extra = next;
            }
            result.extraDepth = extra * .28f / scale.z;
            result.fits = extra * .28f <= availableApproach + .001f;
            float top = result.baseY + firstTop * scale.y;
            for (int i = 0; i < extra; i++)
            {
                float stepTop = Mathf.Lerp(result.approachY, top, (i + 1f) / (extra + 1));
                float bottom = result.approachY - .015f;
                result.steps.Add(new Bounds(new Vector3(first.center.x, ((stepTop + bottom) / 2 - result.baseY) / scale.y,
                    type.stepsFront + (extra - i - .5f) * .28f / scale.z),
                    new Vector3(first.size.x, (stepTop - bottom) / scale.y, .28f / scale.z)));
            }
            float depth = Mathf.Max(.6f, (result.baseY - result.minY + .04f) / scale.y);
            // under the walls only: a house whose walls are several boxes (House 2's garage) gets one foundation per box, so
            // none lies bare on the lawn beside it (its top, level with the lawn, would flicker against it)
            if (type.parts != null && type.parts.Count > 0)
                foreach (var p in type.parts)
                    result.foundations.Add(new Bounds(new Vector3((p.x + p.y) / 2, -depth / 2, (p.z + p.w) / 2), new Vector3(p.y - p.x + .04f, depth, p.w - p.z + .04f)));
            else
                result.foundations.Add(new Bounds(new Vector3(type.BodyCentreX, -depth / 2, (type.bodyMin.z + type.bodyMax.z) / 2),
                    new Vector3(type.bodyMax.x - type.bodyMin.x + .04f, depth, type.bodyMax.z - type.bodyMin.z + .04f)));
            float left = Mathf.Min(type.deckX.x, type.stepsX.x), right = Mathf.Max(type.deckX.y, type.stepsX.y);
            result.foundations.Add(new Bounds(new Vector3((left + right) / 2, -depth / 2, type.stepsFront / 2),
                new Vector3(right - left + .04f, depth, type.stepsFront + .02f)));
            return result;
        }

        public static void BuildSupports(Transform visual, Transform physics, Support support, Material material, bool collisions = true)
        {
            var mesh = new SidHousingMesh(); var stone = new Color(.79f, .73f, .65f);
            foreach (var box in support.foundations) mesh.Box(box.center, box.size, stone);
            foreach (var box in support.steps) mesh.Box(box.center, box.size, stone);
            var go = new GameObject(SupportName); go.transform.SetParent(visual, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh.Build(SupportName);
            go.AddComponent<MeshRenderer>().sharedMaterial = material; go.AddComponent<SidHousingMeshOwner>();
            if (!collisions) return;
            var cols = new GameObject(SupportName + " collision"); cols.transform.SetParent(physics, false);
            foreach (var box in support.foundations) { var c = cols.AddComponent<BoxCollider>(); c.center = box.center; c.size = box.size; }
            foreach (var box in support.steps) { var c = cols.AddComponent<BoxCollider>(); c.center = box.center; c.size = box.size; }
        }

        public static Bounds Obstacle(SidHouseType type, Support support)
        {
            var box = type.obstacle; var max = box.max;
            max.z = Mathf.Max(max.z, type.stepsFront + support.extraDepth + .05f); box.SetMinMax(box.min, max);
            return box;
        }
    }
}
