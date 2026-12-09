using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.AI;

namespace SidneyHarbor.Game
{
    internal static class SidResidentialStreets
    {
        internal static void Build(SidWorld world)
        {
            if (!SidCozyData.Load()) return;
            var root = new GameObject("Residential streets and shore").transform;
            root.SetParent(world.transform, false);
            // The lane graph ends at each court. A raised paved walking link makes the two ends readable.
            Material paving = null;
            foreach (var court in SidCozyData.Courts)
            {
                var a = SidCozyData.Nodes[court.a]; var b = SidCozyData.Nodes[court.b];
                var p = (a + b) * .5f; p.y = SidCozyData.Ground(p) + .07f;
                var walk = GameObject.CreatePrimitive(PrimitiveType.Cube);
                walk.name = "Surface_CourtFootway"; walk.transform.SetParent(root, false);
                walk.transform.SetPositionAndRotation(p, Quaternion.LookRotation(b - a));
                walk.transform.localScale = new Vector3(2 * SidTraffic.HalfWidth(court.a, court.b), .14f, Mathf.Min(5.5f, Vector3.Distance(a,b)));
                walk.GetComponent<Renderer>().sharedMaterial = SidStreetFrontage.Surface(ref paving, new Color(.72f,.69f,.63f));
            }
            var crowns = Object.FindObjectsByType<SidFoliage>(FindObjectsSortMode.None)
                .Where(f => f.name.IndexOf("tree", System.StringComparison.OrdinalIgnoreCase) >= 0 &&
                    !f.GetComponentsInChildren<MeshFilter>().Any(m => m.name.Contains("fir") || m.sharedMesh && m.sharedMesh.name.Contains("fir")))
                .Select(f => f.transform.position).ToArray();
            var lamps = Object.FindObjectsByType<SidneyLamp>(FindObjectsSortMode.None);
            var rows = new Dictionary<(int street, int side), List<Transform>>();
            foreach (var (a,b) in SidCozyData.Edges)
            {
                var left = SidCozyData.Nodes[a]; var right = SidCozyData.Nodes[b];
                var along = (right - left).normalized; var cross = Vector3.Cross(Vector3.up, along);
                float half = SidTraffic.HalfWidth(a, b), length = Vector3.Distance(left,right);
                if (Mathf.Min(Mathf.Abs(left.z), Mathf.Abs(right.z)) < 50) continue;
                uint seed = SidStreetFrontage.Hash(a + "/" + b);
                if (seed % 3 == 0 && length >= 40)
                {
                    float t = .32f + (seed % 32) * .01f;
                    var p = Vector3.Lerp(left, right, t) + cross * ((seed & 1) == 1 ? 1 : -1) * (half - .24f);
                    // Pick a real deciduous verge tree and set the pile below its outer crown.
                    foreach (var tree in crowns.OrderBy(c => (c - p).sqrMagnitude))
                    {
                        float at = Vector3.Dot(tree - left, along), offset = Vector3.Dot(tree - left, cross);
                        if (at < 14 || at > length - 14 || Mathf.Abs(offset) < half || Mathf.Abs(offset) > half + 3.6f) continue;
                        p = left + along * at + cross * Mathf.Sign(offset) * (half - .30f);
                        p.y = SidCozyData.Ground(p);
                        SidLeafPile.Place(root, p, Quaternion.LookRotation(along)); break;
                    }
                }
                if (Mathf.Abs(along.x) < .99f) continue;
                int street = Mathf.RoundToInt(left.z);
                foreach (var lamp in lamps)
                {
                    if (!lamp || !lamp.lightSource || lamp.transform.name != "sidney_lamp") continue;
                    var d = lamp.transform.position - left;
                    float t = Vector3.Dot(d, along), offset = Vector3.Dot(d, cross);
                    if (t < 5 || t > length - 5 || Mathf.Abs(Mathf.Abs(offset) - half) > 2.4f) continue;
                    var key = (street, offset > 0 ? 1 : -1);
                    if (!rows.TryGetValue(key, out var row)) rows[key] = row = new List<Transform>();
                    row.Add(lamp.transform);
                }
            }
            var built = new List<Vector3>();
            foreach (var row in rows.Values)
            {
                var poles = row.Distinct().OrderBy(t => t.position.x).ToList();
                if (poles.Count < 2) continue;
                Transform last = null;
                foreach (var lamp in poles)
                {
                    var p = lamp.position + Vector3.right * 7.4f;
                    if (lamps.Any(l => (l.transform.position - p).sqrMagnitude < 25) || built.Any(b => (b-p).sqrMagnitude < 28 * 28)) continue;
                    if (SidCozyData.Nodes.Values.Any(n => (n - p).sqrMagnitude < 13 * 13) || SidVehiclePlacement.RoadAt(p)) continue;
                    if (Physics.CheckCapsule(p + Vector3.up * .45f, p + Vector3.up * 2.6f, .32f, SidTraffic.WorldMask, QueryTriggerInteraction.Ignore)) continue;
                    p.y = SidCozyData.Ground(p); built.Add(p);
                    var pole = SidStreetFrontage.Prop("CedarCrossarm", root, Vector3.zero).transform;
                    pole.position = p;
                    var trunk = pole.gameObject.AddComponent<CapsuleCollider>();
                    trunk.radius = .15f; trunk.height = 7.4f; trunk.center = Vector3.up * 3.7f;
                    pole.rotation = Quaternion.Euler(0, 90, 0);
                    if (last && Vector3.Distance(last.position, pole.position) <= 74)
                        for (int i = -1; i <= 1; i += 2)
                        {
                            var anchor = new Vector3(i * .56f, 7.43f, 0);
                            Cable(root, last.TransformPoint(anchor), pole.TransformPoint(anchor));
                        }
                    last = pole;
                }
            }
            SidNeighbourLife.PublicSpaces(world);
            SidBeachCrab.Populate(world, root);
        }

        static void Cable(Transform root, Vector3 a, Vector3 b)
        {
            var cable = new GameObject("Overhead cable").AddComponent<LineRenderer>();
            cable.transform.SetParent(root, false);
            cable.sharedMaterial = SidStreetFrontage.CableMaterial;
            cable.startWidth = cable.endWidth = .036f;
            cable.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            cable.useWorldSpace = true; cable.positionCount = 11;
            float sag = Mathf.Min(1.15f, Vector3.Distance(a, b) * .019f);
            for (int i = 0; i < cable.positionCount; i++)
            {
                float t = i / (cable.positionCount - 1f);
                cable.SetPosition(i, Vector3.Lerp(a, b, t) - Vector3.up * (4 * t * (1 - t) * sag));
            }
        }
    }
}
