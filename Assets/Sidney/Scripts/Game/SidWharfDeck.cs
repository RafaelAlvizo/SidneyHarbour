using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>The floating deck beside the wharf: the long wooden platform the three fishing boats are moored at, at
    /// the foot of the gangway that comes down from the pier.  The town's model draws it and gives it nothing solid,
    /// so you walked down the gangway and through the deck into the water, and swam about underneath it; and the box
    /// that stood in for the gangway lay a metre to one side of the gangway that is drawn.
    ///
    /// This gives them bodies when the town starts (SH-053), the same for everyone in a shared town:
    /// <list type="bullet">
    /// <item>the deck: a box its own size, from its planks down to well under the surface.  It is walked on like any
    /// quay, cannot be walked or swum through, and a swimmer climbs out onto it as onto any ledge;</item>
    /// <item>the gangway: a sloping box under the slope that is drawn, from the pier down to the deck, in the place of
    /// the one that lay beside it.</item>
    /// </list>
    /// Their sizes are read from the model's own faces; where a game was built without them, the deck takes the
    /// size measured from the model and the gangway keeps the box it had.</summary>
    public static class SidWharfDeck
    {
        const string DeckName = "Collider floating deck", GangwayName = "Collider gangway";
        // the stretch of the harbour they stand in, and the deck as measured in the model (Details_0_-1, M_Wood)
        static readonly Bounds Site = MinMax(new Vector3(60, -3, -27), new Vector3(96, 1, -9));
        static readonly Bounds Measured = MinMax(new Vector3(65, -1.2f, -23), new Vector3(91, -1.2f, -19));
        const float Depth = 1.6f;               // how far under the surface the deck's body reaches

        /// <summary>The deck's body, and the gangway's (null where the model could not be read).</summary>
        public static BoxCollider Deck { get; private set; }
        public static BoxCollider Gangway { get; private set; }
        /// <summary>The deck's size came from the model itself (the checks).</summary>
        public static bool FromModel { get; private set; }

        static Bounds MinMax(Vector3 min, Vector3 max) { var b = new Bounds(); b.SetMinMax(min, max); return b; }

        public static void Ensure(float sea)
        {
            if (Deck) return;
            var town = GameObject.Find("Sidney (town)");
            if (!town) return;
            var holder = town.transform.Find("Colliders") ? town.transform.Find("Colliders") : town.transform;
            var old = holder.Find(DeckName);
            if (old) { Deck = old.GetComponent<BoxCollider>(); var g = holder.Find(GangwayName); Gangway = g ? g.GetComponent<BoxCollider>() : null; if (Deck) return; }

            var deck = Measured; FromModel = false;
            var slope = new List<Vector3>();
            var details = town.transform.Find("Town chunks/Sidney_0_-1/Details_0_-1");
            var filter = details ? details.GetComponent<MeshFilter>() : null;
            var renderer = details ? details.GetComponent<MeshRenderer>() : null;
            if (filter && renderer && filter.sharedMesh && filter.sharedMesh.isReadable)
            {
                var mesh = filter.sharedMesh; var verts = mesh.vertices; var l2w = details.localToWorldMatrix;
                var planks = new List<Vector3>();
                for (int sub = 0; sub < mesh.subMeshCount && sub < renderer.sharedMaterials.Length; sub++)
                {
                    var material = renderer.sharedMaterials[sub];
                    bool wood = material && material.name.StartsWith("M_Wood"), metal = material && material.name.StartsWith("M_Metal");
                    if ((!wood && !metal) || mesh.GetTopology(sub) != MeshTopology.Triangles) continue;
                    var tris = mesh.GetTriangles(sub);
                    for (int t = 0; t < tris.Length; t += 3)
                    {
                        Vector3 a = l2w.MultiplyPoint3x4(verts[tris[t]]), b = l2w.MultiplyPoint3x4(verts[tris[t + 1]]), c = l2w.MultiplyPoint3x4(verts[tris[t + 2]]);
                        if (!Site.Contains(a) || !Site.Contains(b) || !Site.Contains(c)) continue;
                        var n = Vector3.Cross(b - a, c - a).normalized;
                        // the deck's planks: level, half a metre above the sea
                        if (wood && n.y > 0.99f && Mathf.Abs(a.y - (sea + 0.5f)) < 0.2f && Mathf.Abs(b.y - a.y) < 0.02f && Mathf.Abs(c.y - a.y) < 0.02f)
                        { planks.Add(a); planks.Add(b); planks.Add(c); }
                        // the gangway's floor: a gentle slope between the pier and the deck, north of the deck
                        else if (metal && n.y > 0.9f && n.y < 0.9995f && Mathf.Min(a.z, Mathf.Min(b.z, c.z)) > Measured.max.z - 0.6f)
                        { slope.Add(a); slope.Add(b); slope.Add(c); }
                    }
                }
                if (planks.Count >= 6)
                {
                    var read = MinMax(planks[0], planks[0]);
                    foreach (var p in planks) read.Encapsulate(p);
                    // (the deck and nothing else: about its measured size, where it was measured)
                    if (Mathf.Abs(read.size.x - Measured.size.x) < 3 && Mathf.Abs(read.size.z - Measured.size.z) < 2 && (read.center - Measured.center).magnitude < 3)
                    { deck = read; FromModel = true; }
                }
            }

            float top = deck.max.y, bottom = sea - Depth;
            Deck = Box(holder, DeckName, new Vector3(deck.center.x, (top + bottom) / 2, deck.center.z), Quaternion.identity,
                new Vector3(deck.size.x, top - bottom, deck.size.z));

            // the gangway: the box that fits under the slope as it is drawn (a line through its floor, from end to end)
            if (slope.Count >= 6)
            {
                float zMin = slope.Min(p => p.z), zMax = slope.Max(p => p.z), xMin = slope.Min(p => p.x), xMax = slope.Max(p => p.x);
                float zMean = slope.Average(p => p.z), yMean = slope.Average(p => p.y);
                float sxx = slope.Sum(p => (p.z - zMean) * (p.z - zMean)), sxy = slope.Sum(p => (p.z - zMean) * (p.y - yMean));
                float rise = sxx > 0.01f ? sxy / sxx : 0;                 // metres up per metre north
                if (zMax - zMin > 4 && xMax - xMin > 1 && xMax - xMin < 6 && Mathf.Abs(rise) > 0.03f && Mathf.Abs(rise) < 0.4f)
                {
                    var low = new Vector3((xMin + xMax) / 2, yMean + rise * (zMin - zMean), zMin);
                    var high = new Vector3((xMin + xMax) / 2, yMean + rise * (zMax - zMean), zMax);
                    var rotation = Quaternion.LookRotation((high - low).normalized, Vector3.up);
                    const float thick = 0.2f;
                    Gangway = Box(holder, GangwayName, (low + high) / 2 - rotation * Vector3.up * (thick / 2), rotation,
                        new Vector3(xMax - xMin, thick, (high - low).magnitude));
                    // the box that lay beside it steps down
                    foreach (var box in holder.GetComponentsInChildren<BoxCollider>())
                        if (box != Gangway && box.name == "Collider ramp" && Site.Contains(box.transform.position)
                            && Mathf.Abs(box.transform.position.z - (zMin + zMax) / 2) < 2 && Mathf.Abs(box.transform.position.x - low.x) < 3)
                            box.enabled = false;
                }
            }
            Physics.SyncTransforms();
        }

        static BoxCollider Box(Transform holder, string name, Vector3 center, Quaternion rotation, Vector3 size)
        {
            var go = new GameObject(name) { layer = holder.gameObject.layer };
            go.transform.SetParent(holder, false);
            go.transform.SetPositionAndRotation(center, rotation);
            var scale = go.transform.lossyScale;
            var box = go.AddComponent<BoxCollider>();
            box.size = new Vector3(size.x / Mathf.Max(0.0001f, Mathf.Abs(scale.x)), size.y / Mathf.Max(0.0001f, Mathf.Abs(scale.y)), size.z / Mathf.Max(0.0001f, Mathf.Abs(scale.z)));
            return box;
        }
    }
}
