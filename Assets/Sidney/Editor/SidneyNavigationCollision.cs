using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace SidneyHarbor.EditorTools
{
    /// <summary>Keep existing paths clear of misplaced dressing, without changing the paths or removing collision.</summary>
    public static class SidneyNavigationCollision
    {
        public static List<string> ClearPaths(Transform town, Dictionary<string, object> layout)
        {
            var log = new List<string>();
            Physics.SyncTransforms();
            var paths = layout["paths"] as Dictionary<string, object>;
            float sea = layout.F("seaY", -1.7f);
            bool Terrain(Vector3 p, out float height)
            {
                height = float.NegativeInfinity;
                foreach (var h in Physics.RaycastAll(new Vector3(p.x, 40, p.z), Vector3.down, 80, ~0, QueryTriggerInteraction.Ignore))
                    if (SidneyScenePolish.IsGround(h.collider) && h.normal.y > .5f) height = Mathf.Max(height, h.point.y);
                return height >= sea + .03f;
            }
            foreach (var name in new[] { "promenade_park", "park_inner" })
            {
                var path = ((List<object>)paths[name]).Select(p => SidneyJson.ToV3(p as List<object>)).ToArray();
                foreach (var c in town.GetComponentsInChildren<BoxCollider>().Where(c => c.name == (name == "promenade_park" ? "boulder" : "flowerbed_long")))
                {
                    var bounds = c.bounds; var center = bounds.center; center.y = 0;
                    float best = float.MaxValue; Vector3 nearest = center, tangent = Vector3.forward;
                    for (int i = 1; i < path.Length; i++)
                    {
                        var a = path[i - 1]; var b = path[i]; a.y = b.y = 0;
                        var ab = b - a;
                        var q = a + ab * Mathf.Clamp01(Vector3.Dot(center - a, ab) / Mathf.Max(ab.sqrMagnitude, .0001f));
                        float distance = (center - q).sqrMagnitude;
                        if (distance < best) { best = distance; nearest = q; tangent = ab.normalized; }
                    }
                    // Ignore dressing away from the path, including the rest of the park.
                    if (best > Mathf.Pow(new Vector2(bounds.extents.x, bounds.extents.z).magnitude + 1, 2)) continue;
                    var normal = new Vector3(tangent.z, 0, -tangent.x);
                    float clearance = Mathf.Abs(normal.x) * bounds.extents.x + Mathf.Abs(normal.z) * bounds.extents.z + 1f;
                    var before = c.transform.position;
                    float signedDistance = Vector3.Dot(center - nearest, normal);
                    if (Mathf.Abs(signedDistance) >= clearance - .01f && Terrain(before, out var ground) && Mathf.Abs(before.y - ground) < .4f) continue;
                    // Choose the closest supported side. Pushing every rock seaward
                    // can leave it floating beyond the bank on a bend in the coast.
                    float cost = float.MaxValue; var destination = before;
                    foreach (float side in new[] { -1f, 1f })
                    {
                        var candidate = before + normal * (side * clearance - signedDistance);
                        if (!Terrain(candidate, out float height)) continue;
                        candidate.y = height - .05f;
                        float distance = (candidate - before).sqrMagnitude;
                        if (distance < cost) { cost = distance; destination = candidate; }
                    }
                    if (cost == float.MaxValue) { log.Add("REVIEW no supported path-side position for " + c.name + " at " + before); continue; }
                    c.transform.position = destination;
                    log.Add(name + ": " + c.name + " " + before.ToString("F2") + " -> " + c.transform.position.ToString("F2"));
                }
            }
            Physics.SyncTransforms();
            return log;
        }
    }
}
