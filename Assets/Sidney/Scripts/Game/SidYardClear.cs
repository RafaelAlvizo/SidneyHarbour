using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>The residential areas start empty: the trees, shrubs, flower beds and raised beds, planters, benches, picnic
    /// tables, birdbaths and back-garden sheds that the town was authored with are removed, so players have clear lawn to
    /// decorate.  Houses, fences, walls, gates, mailboxes, lamps, paths, roads and everything outside the residential areas
    /// are left alone.
    ///
    /// The residential areas are the two blocks of lots, north and south of the town centre (see <see cref="Regions"/>):
    /// everything decorative inside them goes, whether or not it stands inside a lot's own rectangle, because the lawns between
    /// and behind the lots belong to the same residential blocks.
    ///
    /// It runs once, when the housing plots are set up (SidHousing.Awake), on the objects the scene was saved with, so it
    /// needs no saved state: a reloaded scene gives the same empty areas, and every player in an online town runs the same
    /// deterministic pass over the same plots (Solo and Multiplayer alike).  Anything a player places later is created after
    /// this pass and is never matched.</summary>
    public static class SidYardClear
    {
        /// <summary>Name prefixes of the authored decorations (an instance's " (1)" suffix is ignored).</summary>
        static readonly string[] Decorations = { "garden_tree", "tree_", "street_tree", "park_tree", "wild_tree", "shrub", "hedge", "flowerbed", "planter",
            "bench", "picnic", "flower_clump", "furn_birdbath", "furn_garden_bench", "furn_plant" };

        /// <summary>Natural boulders are scenery (the shore is lined with them): only those standing in a lot go.</summary>
        const string Boulder = "boulder";

        /// <summary>How many objects the last pass removed (for the checks).</summary>
        public static int LastRemoved { get; private set; }
        /// <summary>How many sheds the last pass removed.</summary>
        public static int LastShedsRemoved { get; private set; }

        /// <summary>The residential blocks reach this far past the outermost lots.</summary>
        public const float RegionMargin = 12f;
        /// <summary>The town centre (shops, plaza, park) lies between the two blocks: the blocks never come closer to z = 0 than this.</summary>
        public const float CentreHalfWidth = 76f;

        /// <summary>The shed's solid collision box, as authored (sidney_layout.json colliders[]).</summary>
        static readonly Vector3 ShedBox = new Vector3(2.6f, 2.1f, 2.2f);
        /// <summary>A shed's own geometry reaches this far past its collision box (eaves, roof, walls).</summary>
        const float ShedGeometryMargin = 1.2f;
        /// <summary>A connected piece of a chunk mesh that touches a shed's box and fits inside the box grown by this is the shed.</summary>
        const float ShedPieceReach = 4f;

        /// <summary>The residential blocks as world rectangles (x, z): the lots north of the centre and the lots south of it.</summary>
        public static List<Rect> Regions(IList<SidHousePlot> plots)
        {
            var rects = new List<Rect>();
            if (plots == null) return rects;
            foreach (bool north in new[] { true, false })
            {
                var lots = plots.Where(p => p != null && p.size.x > 0 && p.size.y > 0 && (north ? p.center.y > 0 : p.center.y < 0)).ToList();
                if (lots.Count == 0) continue;
                float r(SidHousePlot p) => Mathf.Max(p.size.x, p.size.y) / 2;
                float x0 = lots.Min(p => p.center.x - r(p)) - RegionMargin, x1 = lots.Max(p => p.center.x + r(p)) + RegionMargin;
                float z0 = lots.Min(p => p.center.y - r(p)) - RegionMargin, z1 = lots.Max(p => p.center.y + r(p)) + RegionMargin;
                if (north) z0 = Mathf.Max(z0, CentreHalfWidth); else z1 = Mathf.Min(z1, -CentreHalfWidth);
                rects.Add(Rect.MinMaxRect(x0, z0, x1, z1));
            }
            return rects;
        }

        public static bool InRegions(IList<Rect> regions, Vector3 w)
        {
            var p = new Vector2(w.x, w.z);
            foreach (var r in regions) if (r.Contains(p)) return true;
            return false;
        }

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

        /// <summary>Every authored decoration standing in the residential blocks, with the nearest lot.</summary>
        public static List<(GameObject go, SidHousePlot lot)> Find(IList<SidHousePlot> plots, Transform keep = null)
        {
            var found = new List<(GameObject, SidHousePlot)>();
            var lots = plots == null ? new List<SidHousePlot>() : plots.Where(p => p != null && p.size.x > 0 && p.size.y > 0).ToList();
            var regions = Regions(lots);
            if (regions.Count == 0) return found;
            foreach (var t in UnityEngine.Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (!t) continue;
                bool boulder = t.name.StartsWith(Boulder, StringComparison.Ordinal);
                if (!boulder && !IsDecorationName(t.name)) continue;
                if (SidRoom.Of(t) != null) continue;                              // furniture inside a house or shop room
                if (keep && (t == keep || t.IsChildOf(keep))) continue;           // anything the housing system built at run time
                var pos = t.position;
                if (pos.y < -2f || pos.y > 12f || !InRegions(regions, pos)) continue;   // not on the town's lawns (interior plans lie far below)
                SidHousePlot nearest = null; float best = float.MaxValue;
                foreach (var lot in lots)
                {
                    float d = (new Vector2(lot.center.x, lot.center.y) - new Vector2(pos.x, pos.z)).sqrMagnitude;
                    if (d < best) { best = d; nearest = lot; }
                }
                if (boulder && !(nearest != null && InLot(nearest, pos))) continue;
                found.Add((t.gameObject, nearest));
            }
            return found;
        }

        /// <summary>Switches the object off completely, then destroys it.  Most scenery is statically batched into combined meshes
        /// in the player; a renderer that is switched off is certain to drop out of its batch at once, so nothing can stay
        /// drawn (or solid) for the rest of the frame, or at all, whatever the batching does with a destroyed renderer.</summary>
        static void Remove(GameObject go)
        {
            foreach (var r in go.GetComponentsInChildren<Renderer>(true)) r.enabled = false;
            foreach (var c in go.GetComponentsInChildren<Collider>(true)) c.enabled = false;
            go.SetActive(false);
            UnityEngine.Object.Destroy(go);
        }

        public static int Clear(IList<SidHousePlot> plots, Transform keep = null)
        {
            LastRemoved = 0;
            var gone = new HashSet<GameObject>();
            foreach (var (go, _) in Find(plots, keep)) if (gone.Add(go)) Remove(go);
            // the plots' own lists of retained yard props must not keep (or bring back) what was removed
            foreach (var lot in plots ?? new List<SidHousePlot>())
            {
                if (lot == null) continue;
                lot.existingYard.RemoveAll(g => !g || gone.Contains(g));
                lot.buildOnlyYard.RemoveAll(g => !g || gone.Contains(g));
            }
            LastRemoved = gone.Count;
            ClearSheds(plots);
            if (gone.Count > 0) Debug.Log("yards: cleared " + gone.Count + " preset decorations from the residential areas");
            return gone.Count;
        }

        // ---- sheds: small outbuildings baked into the merged Buildings_X_Y chunk meshes ----

        struct Shed { public BoxCollider box; public Matrix4x4 toLocal; public Vector3 centre, half; }

        static bool IsShedBox(BoxCollider bc, out Vector3 size)
        {
            size = Vector3.Scale(bc.size, bc.transform.lossyScale);
            return bc.name.StartsWith("Collider solid", StringComparison.Ordinal)
                && Mathf.Abs(size.x - ShedBox.x) < .05f && Mathf.Abs(size.y - ShedBox.y) < .05f && Mathf.Abs(size.z - ShedBox.z) < .05f;
        }

        /// <summary>The sheds standing in the residential blocks: their collision boxes.</summary>
        public static List<BoxCollider> FindSheds(IList<SidHousePlot> plots)
        {
            var found = new List<BoxCollider>();
            var regions = Regions(plots);
            if (regions.Count == 0) return found;
            foreach (var bc in UnityEngine.Object.FindObjectsByType<BoxCollider>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (!bc || !IsShedBox(bc, out _)) continue;
                if (InRegions(regions, bc.transform.TransformPoint(bc.center))) found.Add(bc);
            }
            return found;
        }

        /// <summary>Removes the sheds: the collision box goes, and the shed's geometry is cut out of the Buildings_ chunk meshes
        /// (each edited chunk gets its own copy; the fences live in the Ground_ chunks and are not touched).  The geometry is the
        /// connected pieces of the mesh that touch the shed's box and lie within it (whole walls and roofs, not just the
        /// triangles whose centre falls in the box), plus any triangle centred in the box.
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
                    var mine = sheds.Where(sh => r.bounds.Intersects(new Bounds(sh.centre, (sh.half + Vector3.one * ShedPieceReach) * 2))).ToList();
                    if (mine.Count == 0) continue;
                    int cut = CutShedTriangles(r, mesh, mine, geometryMargin, out var kept);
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
            if (sheds.Count > 0) Debug.Log("yards: removed " + sheds.Count + " sheds (" + cutTriangles + " triangles) from the residential areas");
            return sheds.Count;
        }

        static bool InBox(Shed sh, Vector3 w, float extra)
        {
            var q = sh.toLocal.MultiplyPoint3x4(w);
            return Mathf.Abs(q.x) <= sh.half.x + extra && Mathf.Abs(q.y) <= sh.half.y + extra && Mathf.Abs(q.z) <= sh.half.z + extra;
        }

        /// <summary>Which triangles of the chunk belong to the given sheds; returns the count and the triangles to keep per submesh.</summary>
        static int CutShedTriangles(MeshRenderer r, Mesh mesh, List<Shed> sheds, float margin, out List<int[]> kept)
        {
            var m = r.transform.localToWorldMatrix; var verts = mesh.vertices;
            // weld vertices that share a position (normals / UV seams split them) so pieces of one object are one component
            var weld = new Dictionary<(int, int, int), int>(); var vid = new int[verts.Length]; var world = new List<Vector3>();
            for (int i = 0; i < verts.Length; i++)
            {
                var w = m.MultiplyPoint3x4(verts[i]);
                var key = (Mathf.RoundToInt(w.x * 500f), Mathf.RoundToInt(w.y * 500f), Mathf.RoundToInt(w.z * 500f));
                if (!weld.TryGetValue(key, out int id)) { id = world.Count; weld[key] = id; world.Add(w); }
                vid[i] = id;
            }
            var parent = new int[world.Count]; for (int i = 0; i < parent.Length; i++) parent[i] = i;
            int Find(int a) { while (parent[a] != a) { parent[a] = parent[parent[a]]; a = parent[a]; } return a; }
            var idxs = new int[mesh.subMeshCount][];
            for (int s = 0; s < idxs.Length; s++)
            {
                idxs[s] = mesh.GetIndices(s);
                if (mesh.GetTopology(s) != MeshTopology.Triangles) continue;
                for (int t = 0; t + 2 < idxs[s].Length; t += 3)
                {
                    int a = Find(vid[idxs[s][t]]), b = Find(vid[idxs[s][t + 1]]), c = Find(vid[idxs[s][t + 2]]);
                    parent[b] = a; parent[Find(c)] = a;
                }
            }
            // a component is a shed's when it touches a shed's box and all of it lies within the box grown by ShedPieceReach
            var compMin = new Dictionary<int, Vector3>(); var compMax = new Dictionary<int, Vector3>(); var touches = new HashSet<int>();
            for (int i = 0; i < world.Count; i++)
            {
                int c = Find(i); var w = world[i];
                compMin[c] = compMin.TryGetValue(c, out var lo) ? Vector3.Min(lo, w) : w;
                compMax[c] = compMax.TryGetValue(c, out var hi) ? Vector3.Max(hi, w) : w;
                foreach (var sh in sheds) if (InBox(sh, w, 0f)) { touches.Add(c); break; }
            }
            var shedComp = new HashSet<int>();
            foreach (int c in touches)
            {
                var corners = new[] { compMin[c], compMax[c] };
                bool inside = true;
                foreach (var sh in sheds)
                {
                    inside = true;
                    for (int k = 0; k < 8 && inside; k++)
                        inside = InBox(sh, new Vector3(corners[k & 1].x, corners[(k >> 1) & 1].y, corners[(k >> 2) & 1].z), ShedPieceReach);
                    if (inside) break;
                }
                if (inside) shedComp.Add(c);
            }
            kept = new List<int[]>(); int cut = 0;
            for (int s = 0; s < idxs.Length; s++)
            {
                var idx = idxs[s];
                if (mesh.GetTopology(s) != MeshTopology.Triangles) { kept.Add(idx); continue; }
                var keep = new List<int>(idx.Length);
                for (int t = 0; t + 2 < idx.Length; t += 3)
                {
                    var c = (world[vid[idx[t]]] + world[vid[idx[t + 1]]] + world[vid[idx[t + 2]]]) / 3f;
                    bool inShed = shedComp.Contains(Find(vid[idx[t]]));
                    if (!inShed) foreach (var sh in sheds) if (InBox(sh, c, 0f)) { inShed = true; break; }
                    if (inShed) { cut++; continue; }
                    keep.Add(idx[t]); keep.Add(idx[t + 1]); keep.Add(idx[t + 2]);
                }
                kept.Add(keep.ToArray());
            }
            return cut;
        }
    }
}
