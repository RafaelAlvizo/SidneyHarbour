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
            foreach (var court in SidCozyData.Courts)
            {
                Vector3 a = SidCozyData.Nodes[court.a], b = SidCozyData.Nodes[court.b];
                var along = (b - a).normalized;
                var cross = Vector3.Cross(Vector3.up, along);
                var rotation = Quaternion.LookRotation(along);
                float half = SidTraffic.HalfWidth(court.a, court.b);
                for (int side = -1; side <= 1; side += 2)
                {
                    // A walking gap through the middle, facing gardens at both street ends.
                    var p = (a + b) * .5f + cross * side * Mathf.Min(half * .48f, 2.12f);
                    p.y = SidCozyData.Ground(p);
                    var planter = SidStreetFrontage.Prop("Planter", root, Vector3.zero);
                    planter.transform.SetPositionAndRotation(p, rotation);
                    var box = planter.AddComponent<BoxCollider>(); box.center = Vector3.up * .35f; box.size = new Vector3(2.98f, .7f, 1.54f);
                    var obstacle = planter.AddComponent<NavMeshObstacle>(); obstacle.shape = NavMeshObstacleShape.Box;
                    obstacle.center = box.center; obstacle.size = box.size; obstacle.carving = true;
                }
            }
            var lamps = Object.FindObjectsByType<SidneyLamp>(FindObjectsSortMode.None);
            var rows = new Dictionary<(int street, int side), List<Transform>>();
            foreach (var (a,b) in SidCozyData.Edges)
            {
                var left = SidCozyData.Nodes[a]; var right = SidCozyData.Nodes[b];
                var along = (right - left).normalized; var cross = Vector3.Cross(Vector3.up, along);
                float half = SidTraffic.HalfWidth(a, b), length = Vector3.Distance(left,right);
                if (Mathf.Min(Mathf.Abs(left.z), Mathf.Abs(right.z)) < 50) continue;
                uint seed = SidStreetFrontage.Hash(a + "/" + b);
                if (seed % 3 != 0 && length >= 40)
                {
                    float t = .32f + (seed % 32) * .01f;
                    var p = Vector3.Lerp(left, right, t) + cross * ((seed & 1) == 1 ? 1 : -1) * (half - .24f);
                    p.y = SidCozyData.Ground(p);
                    SidLeafPile.Place(root, p, Quaternion.LookRotation(along));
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
            foreach (var row in rows.Values)
            {
                var poles = row.Distinct().OrderBy(t => t.position.x).ToList();
                if (poles.Count < 2) continue;
                Transform last = null;
                foreach (var lamp in poles)
                {
                    var pole = SidStreetFrontage.Prop("CedarCrossarm", root, Vector3.zero).transform;
                    pole.position = lamp.position + Vector3.right * .30f;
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
