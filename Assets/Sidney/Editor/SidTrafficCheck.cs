using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using SidneyHarbor.Game;

namespace SidneyHarbor.EditorTools
{
    /// <summary>Exhaustive route connectivity check over all directed destination edges.
    /// Does not save or alter the town. Run with -executeMethod SidneyHarbor.EditorTools.SidTrafficCheck.Run.</summary>
    public static class SidTrafficCheck
    {
        [MenuItem("Sidney Harbor/Town Overhaul/Check traffic routes")]
        public static void Run()
        {
            var lines = new List<string>(); int failures = 0, routes = 0;
            void Check(bool ok, string label) { lines.Add((ok ? "PASS " : "FAIL ") + label); if (!ok) failures++; }
            EditorSceneManager.OpenScene("Assets/Sidney/Scenes/Sidney.unity");
            var previous = SidTraffic.I;
            var root = new GameObject("Temporary traffic graph validation");
            var net = root.AddComponent<SidTraffic>();
            try
            {
                Check(net.BuildGraph(), "road graph loads");
                foreach (var (a, b) in SidCozyData.Edges)
                {
                    Check(net.ValidEdge(a, b) && net.ValidEdge(b, a), "bidirectional road " + a + " <-> " + b);
                    var pa = SidCozyData.Nodes[a]; var pb = SidCozyData.Nodes[b];
                    Check(Mathf.Abs(pa.x - pb.x) < .01f || Mathf.Abs(pa.z - pb.z) < .01f, "road is axis aligned " + a + " <-> " + b);
                    Check(Vector3.Distance(pa, pb) >= 32, "road has room for junction exclusions " + a + " <-> " + b);
                    Check(net.LaneFor(a, b) + 1.05f < SidTraffic.HalfWidth(a, b), "vehicle footprint fits road " + a + " <-> " + b);
                    foreach (var edge in new[] { (a, b), (b, a) })
                        foreach (var start in net.Adj.Keys)
                        {
                            var route = net.RouteTo(start, edge.Item1, edge.Item2); routes++;
                            if (route == null || route.Count == 0 || route[route.Count - 1] != edge.Item2)
                            { Check(false, "missing route " + start + " to " + edge); continue; }
                            string last = start;
                            foreach (var node in route)
                            {
                                if (!net.ValidEdge(last, node)) Check(false, "disconnected route step " + last + " -> " + node);
                                last = node;
                            }
                            if (route.Count > net.Adj.Count + 2) Check(false, "route loops " + start + " to " + edge);
                        }
                }
                Check(net.RouteTo("missing", "missing", "missing") == null, "invalid route input rejected without exception");
                foreach (var place in SidCozyData.Places)
                {
                    bool found = net.Kerb(place.stand, out var a, out var b, out var t, out _);
                    Check(found && net.ValidEdge(a, b) && t > 0 && t < 1, "taxi destination connects: " + place.id);
                }
                CheckTurnarounds(net, Check, lines);
                var firstCar = new GameObject("First junction requester"); firstCar.transform.SetParent(root.transform);
                var secondCar = new GameObject("Opposing junction requester"); secondCar.transform.SetParent(root.transform);
                var first = firstCar.AddComponent<SidTrafficCar>(); var second = secondCar.AddComponent<SidTrafficCar>();
                var junction = net.Adj.First(p => p.Value.Count >= 3).Key;
                Check(!net.RequestJunction(junction, first, false) && net.Reserved.Count == 0, "red approach cannot reserve a junction");
                // Observed regression: follower at x=-320.5 stole the reservation
                // from its leader at x=-316.1, then each waited for the other.
                Check(!net.RequestJunction(junction, second, SidTraffic.StopLineReachable(4.4f, 0)), "blocked follower cannot reserve ahead of its queue leader");
                Check(SidTraffic.StopLineReachable(0, 99), "unobstructed queue leader is eligible at stop line");
                Check(net.RequestJunction(junction, first, true), "green approach can reserve junction");
                bool stolen = false;
                for (int retry = 0; retry < 100; retry++) stolen |= net.RequestJunction(junction, second, true);
                Check(!stolen, "opposing traffic cannot steal occupied junction after repeated retries");
                net.ReleaseJunction(junction, second);
                Check(net.Reserved[junction] == first, "non-owner cannot release an occupied junction");
                net.Forget(first);
                Check(net.RequestJunction(junction, second, true), "next car enters after owner leaves");
                Object.DestroyImmediate(secondCar);
                Check(net.RequestJunction(junction, first, true), "destroyed junction owner is safely reclaimed");
                Check(routes == SidCozyData.Edges.Count * 2 * net.Adj.Count, "checked every origin and directed destination (" + routes + " routes)");
            }
            finally { Object.DestroyImmediate(root); SidTraffic.I = previous; }
            lines.Insert(0, "Traffic graph regression: " + routes + " routes, " + failures + " failures");
            Directory.CreateDirectory("Reports/Sidney/TownOverhaul/traffic");
            File.WriteAllLines("Reports/Sidney/TownOverhaul/traffic/graph-checks.txt", lines);
            Debug.Log(lines[0]);
            if (Application.isBatchMode) EditorApplication.Exit(failures == 0 ? 0 : 1);
        }
        static void CheckTurnarounds(SidTraffic net, System.Action<bool, string> check, List<string> lines)
        {
            // Sample the actual authored turn segments with a conservative car body.
            // Centreline-only checks miss the marina kerb and southeast apartment.
            byte[] cells; float x0, z0, resolution; int nx, nz;
            using (var file = new BinaryReader(File.OpenRead("Assets/Sidney/Town/Generated/surface_plan.bytes")))
            {
                file.ReadInt32(); x0 = file.ReadSingle(); z0 = file.ReadSingle(); resolution = file.ReadSingle();
                nx = file.ReadInt32(); nz = file.ReadInt32(); cells = file.ReadBytes(nx * nz);
            }
            bool Paved(Vector3 p)
            {
                int x = Mathf.FloorToInt((p.x - x0) / resolution), z = Mathf.FloorToInt((p.z - z0) / resolution);
                if (x < 0 || x >= nx || z < 0 || z >= nz) return false;
                int surface = cells[z * nx + x];
                return surface == 1 || surface == 4 && Vector3.Distance(new Vector3(p.x, 0, p.z), SidCozyData.Roundabout) > 4.6f;
            }
            Physics.SyncTransforms();
            foreach (var endpoint in net.Adj.Where(p => p.Value.Count == 1))
            {
                string nodeId = endpoint.Key, previous = endpoint.Value[0];
                var node = SidCozyData.Nodes[nodeId];
                var incoming = (node - SidCozyData.Nodes[previous]).normalized;
                var right = Vector3.Cross(Vector3.up, incoming);
                float lane = net.LaneFor(previous, nodeId);
                var path = new List<Vector3> { node - incoming * net.approach + right * lane };
                if ((node - SidCozyData.Roundabout).sqrMagnitude < 400)
                    for (int i = 0; i <= 14; i++)
                    {
                        float a = (200f + 320f * i / 14f) * Mathf.Deg2Rad;
                        path.Add(SidCozyData.Roundabout + new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * SidCozyData.RoundaboutR);
                    }
                else
                    for (int i = 0; i <= 10; i++)
                    {
                        float a = Mathf.PI * i / 10f;
                        path.Add(node - incoming * (net.approach - 1.5f) + right * lane * Mathf.Cos(a) + incoming * 4.2f * Mathf.Sin(a));
                    }
                path.Add(node - incoming * 16 - right * lane);
                int samples = 0, unpaved = 0, contacts = 0; var blockers = new HashSet<string>();
                for (int segment = 1; segment < path.Count; segment++)
                {
                    var direction = (path[segment] - path[segment - 1]).normalized;
                    var across = Vector3.Cross(Vector3.up, direction);
                    int steps = Mathf.Max(1, Mathf.CeilToInt(Vector3.Distance(path[segment], path[segment - 1]) / .5f));
                    for (int step = 0; step <= steps; step++)
                    {
                        var p = Vector3.Lerp(path[segment - 1], path[segment], step / (float)steps); samples++;
                        foreach (int side in new[] { -1, 1 }) foreach (int end in new[] { -1, 1 })
                            if (!Paved(p + across * (side * 1.1f) + direction * (end * 1.9f))) unpaved++;
                        foreach (var solid in Physics.OverlapBox(p + Vector3.up, new Vector3(1.1f, .65f, 1.9f),
                            Quaternion.LookRotation(direction), SidTraffic.WorldMask, QueryTriggerInteraction.Ignore))
                        {
                            if (solid.GetComponentInParent<SidPlayer>() || solid.GetComponentInParent<SidNPC>() ||
                                solid.GetComponentInParent<SidWalker>() || solid.GetComponentInParent<SidVehicle>() ||
                                solid.GetComponentInParent<SidTrafficCar>()) continue;
                            contacts++; blockers.Add(solid.name);
                        }
                    }
                }
                check(unpaved == 0 && contacts == 0, "turnaround footprint on road and clear of solids: " + nodeId + " at " + node +
                    " (" + samples + " body samples, " + unpaved + " unpaved corners, " + contacts + " contacts)");
                if (blockers.Count > 0) lines.Add("DETAIL turnaround blockers " + nodeId + ": " + string.Join(", ", blockers));
            }
        }
    }
}
