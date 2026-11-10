using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>Residential yards start empty: the trees, shrubs, flower beds, planters, benches, picnic tables, boulders
    /// and birdbaths that the town was authored with inside a lot are removed, so players have clear lawn to decorate.
    /// Houses, fences, gates, mailboxes, lamps, paths and everything outside a residential lot are left alone.
    ///
    /// It runs once, when the housing plots are set up (SidHousing.Awake), on the objects the scene was saved with, so it
    /// needs no saved state: a reloaded scene gives the same empty yards, and every player in an online town runs the
    /// same deterministic pass over the same plots.  Anything a player places later is created after this pass and is
    /// never matched.  Street, park and wild trees are public scenery and are not touched.</summary>
    public static class SidYardClear
    {
        /// <summary>Name prefixes of the authored yard decorations (an instance's " (1)" suffix is ignored).</summary>
        static readonly string[] Decorations = { "garden_tree", "tree_", "shrub", "hedge", "flowerbed", "planter", "bench", "picnic",
            "boulder", "flower_clump", "furn_birdbath", "furn_garden_bench", "furn_plant" };

        /// <summary>How many objects the last pass removed (for the checks).</summary>
        public static int LastRemoved { get; private set; }
        /// <summary>How many back-garden sheds the last pass removed.</summary>
        public static int LastShedsRemoved { get; private set; }

        /// <summary>The yard of a lot reaches this far past its sides and back: the lawn strips between neighbouring lots and
        /// behind them belong to the residential block, and the town's own decorations stand there.  Never towards the street
        /// (the front edge sits against the pavement), so street furniture is not touched.</summary>
        public const float YardMargin = 20f;
        /// <summary>A lot's back garden shed is looked for this far from the lot's rectangle.</summary>
        public const float ShedReach = 20f;
        /// <summary>The shed's solid collision box, as authored (sidney_layout.json colliders[]).</summary>
        static readonly Vector3 ShedBox = new Vector3(2.6f, 2.1f, 2.2f);
        /// <summary>Triangles of the merged building chunk whose centre is this close to the shed's box are the shed's own
        /// (eaves and roof reach past the collision box).</summary>
        const float ShedGeometryMargin = 1.2f;

        /// <summary>In the lot, or on the lawn at its sides and back (not towards the street).</summary>
        public static bool InYard(SidHousePlot lot, Vector3 pos)
        {
            var l = lot.Local(pos);
            return Mathf.Abs(l.x) <= lot.size.x / 2 + YardMargin && l.y >= -lot.size.y / 2 - YardMargin && l.y <= lot.size.y / 2;
        }

        /// <summary>Inside the lot's own rectangle.</summary>
        static bool InLot(SidHousePlot lot, Vector3 pos)
        {
            var l = lot.Local(pos);
            return Mathf.Abs(l.x) <= lot.size.x / 2 && Mathf.Abs(l.y) <= lot.size.y / 2;
        }

        public static bool IsDecorationName(string name)
        {
            if (string.IsNullOrEmpty(name)) return false;
            foreach (var d in Decorations) if (name.StartsWith(d, StringComparison.Ordinal)) return true;
            return false;
        }

        /// <summary>Every authored decoration standing in a residential lot, with the lot it is in.</summary>
        public static List<(GameObject go, SidHousePlot lot)> Find(IList<SidHousePlot> plots, Transform keep = null)
        {
            var found = new List<(GameObject, SidHousePlot)>();
            var lots = plots == null ? new List<SidHousePlot>() : plots.Where(p => p != null && p.size.x > 0 && p.size.y > 0).ToList();
            if (lots.Count == 0) return found;
            foreach (var t in UnityEngine.Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                bool streetTree = t && t.name.StartsWith("street_tree", StringComparison.Ordinal);   // pavement trees: only one standing in a lot goes
                if (!t || !(streetTree || IsDecorationName(t.name))) continue;
                if (SidRoom.Of(t) != null) continue;                              // furniture inside a house or shop room
                if (keep && (t == keep || t.IsChildOf(keep))) continue;           // anything the housing system built at run time
                var pos = t.position;
                foreach (var lot in lots)
                {
                    // inside the lot, standing on its lawn (not the interior plans built far below the town)
                    if (pos.y < lot.groundY - 2f || pos.y > lot.groundY + 8f) continue;
                    // natural boulders are scenery outside the lot; everything else is cleared across the whole yard
                    if (streetTree || t.name.StartsWith("boulder", StringComparison.Ordinal) ? !InLot(lot, pos) : !InYard(lot, pos)) continue;
                    found.Add((t.gameObject, lot));
                    break;
                }
            }
            return found;
        }

        public static int Clear(IList<SidHousePlot> plots, Transform keep = null)
        {
            LastRemoved = 0;
            var gone = new HashSet<GameObject>();
            foreach (var (go, _) in Find(plots, keep)) if (gone.Add(go)) UnityEngine.Object.Destroy(go);
            // the plots' own lists of retained yard props must not keep (or bring back) what was removed
            foreach (var lot in plots ?? new List<SidHousePlot>())
            {
                if (lot == null) continue;
                lot.existingYard.RemoveAll(g => !g || gone.Contains(g));
                lot.buildOnlyYard.RemoveAll(g => !g || gone.Contains(g));
            }
            LastRemoved = gone.Count;
            ClearSheds(plots);
            if (gone.Count > 0) Debug.Log("yards: cleared " + gone.Count + " preset decorations from residential lots");
            return gone.Count;
        }

        // ---- back-garden sheds: small grey outbuildings baked into the merged Buildings_X_Y chunk meshes ----

        struct Shed { public BoxCollider box; public Matrix4x4 toLocal; public Vector3 centre, half; }

        static bool IsShedBox(BoxCollider bc, out Vector3 size)
        {
            size = Vector3.Scale(bc.size, bc.transform.lossyScale);
            return bc.name.StartsWith("Collider solid", StringComparison.Ordinal)
                && Mathf.Abs(size.x - ShedBox.x) < .05f && Mathf.Abs(size.y - ShedBox.y) < .05f && Mathf.Abs(size.z - ShedBox.z) < .05f;
        }

        static float DistanceToLot(SidHousePlot lot, Vector3 w)
        {
            var q = lot.Local(w);
            float dx = Mathf.Max(0, Mathf.Abs(q.x) - lot.size.x / 2), dz = Mathf.Max(0, Mathf.Abs(q.y) - lot.size.y / 2);
            return Mathf.Sqrt(dx * dx + dz * dz);
        }

        /// <summary>The sheds beside the residential lots: their collision boxes.</summary>
        public static List<BoxCollider> FindSheds(IList<SidHousePlot> plots)
        {
            var found = new List<BoxCollider>();
            var lots = plots == null ? new List<SidHousePlot>() : plots.Where(p => p != null && p.size.x > 0 && p.size.y > 0).ToList();
            if (lots.Count == 0) return found;
            foreach (var bc in UnityEngine.Object.FindObjectsByType<BoxCollider>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (!bc || !IsShedBox(bc, out _)) continue;
                var c = bc.transform.TransformPoint(bc.center);
                if (lots.Any(l => DistanceToLot(l, c) <= ShedReach)) found.Add(bc);
            }
            return found;
        }

        /// <summary>Removes the sheds: the collision box goes, and their triangles are cut out of the Buildings_ chunk meshes
        /// (each edited chunk gets its own copy; the fences live in the Ground_ chunks and are not touched).
        /// <paramref name="dryRun"/> changes nothing and returns the number of triangles it would cut.</summary>
        public static int ClearSheds(IList<SidHousePlot> plots, bool dryRun = false, float geometryMargin = ShedGeometryMargin)
        {
            var sheds = new List<Shed>();
            foreach (var bc in FindSheds(plots))
            {
                IsShedBox(bc, out var size);
                var tr = bc.transform;
                var centre = tr.TransformPoint(bc.center);
                sheds.Add(new Shed { box = bc, centre = centre, toLocal = Matrix4x4.TRS(centre, tr.rotation, Vector3.one).inverse, half = size / 2 + Vector3.one * geometryMargin });
            }
            int cutTriangles = 0;
            if (sheds.Count > 0)
            {
                foreach (var r in UnityEngine.Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                {
                    if (!r || !r.name.StartsWith("Buildings_", StringComparison.Ordinal) || r.isPartOfStaticBatch) continue;
                    var mf = r.GetComponent<MeshFilter>(); var mesh = mf ? mf.sharedMesh : null;
                    if (!mesh || !mesh.isReadable) continue;
                    var mine = sheds.Where(sh => r.bounds.Intersects(new Bounds(sh.centre, sh.half * 2 + Vector3.one * 2f))).ToList();
                    if (mine.Count == 0) continue;
                    var m = r.transform.localToWorldMatrix; var verts = mesh.vertices;
                    var kept = new List<int[]>(); int cut = 0;
                    for (int s = 0; s < mesh.subMeshCount; s++)
                    {
                        var idx = mesh.GetIndices(s);
                        if (mesh.GetTopology(s) != MeshTopology.Triangles) { kept.Add(idx); continue; }
                        var keep = new List<int>(idx.Length);
                        for (int t = 0; t + 2 < idx.Length; t += 3)
                        {
                            var c = (m.MultiplyPoint3x4(verts[idx[t]]) + m.MultiplyPoint3x4(verts[idx[t + 1]]) + m.MultiplyPoint3x4(verts[idx[t + 2]])) / 3f;
                            bool inShed = false;
                            foreach (var sh in mine)
                            {
                                var q = sh.toLocal.MultiplyPoint3x4(c);
                                if (Mathf.Abs(q.x) <= sh.half.x && Mathf.Abs(q.y) <= sh.half.y && Mathf.Abs(q.z) <= sh.half.z) { inShed = true; break; }
                            }
                            if (inShed) { cut++; continue; }
                            keep.Add(idx[t]); keep.Add(idx[t + 1]); keep.Add(idx[t + 2]);
                        }
                        kept.Add(keep.ToArray());
                    }
                    cutTriangles += cut;
                    if (dryRun || cut == 0) continue;
                    var copy = UnityEngine.Object.Instantiate(mesh); copy.name = mesh.name;
                    for (int s = 0; s < kept.Count; s++) copy.SetIndices(kept[s], mesh.GetTopology(s), s, false);
                    copy.RecalculateBounds();
                    mf.sharedMesh = copy;
                    var mc = r.GetComponent<MeshCollider>(); if (mc && mc.sharedMesh == mesh) mc.sharedMesh = copy;
                }
            }
            if (dryRun) return cutTriangles;
            LastShedsRemoved = sheds.Count;
            foreach (var sh in sheds) if (sh.box) UnityEngine.Object.Destroy(sh.box.gameObject);
            if (sheds.Count > 0) Debug.Log("yards: removed " + sheds.Count + " back-garden sheds (" + cutTriangles + " triangles) beside residential lots");
            return sheds.Count;
        }
    }
}
