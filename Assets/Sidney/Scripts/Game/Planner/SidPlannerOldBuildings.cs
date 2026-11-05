using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering;

namespace SidneyHarbor.Game
{
    /// <summary>Town Planner: the old buildings that are baked into the merged chunk meshes (Buildings_X_Y, TOWN_RULES
    /// RC1).  They have no object of their own, so the planner makes one per old building from its collision box
    /// ("Sidney (town)/Colliders/Collider solid", from sidney_layout.json colliders[]), and splits the chunk mesh in
    /// memory into "this building" and "the rest" so a planned move or removal can be drawn.  Nothing is written:
    /// the chunk renderer is hidden while one of its buildings is planned and the in-memory pieces are drawn instead.
    /// Ids: old.building/collider@cx,cz (the layout collider's centre, like storybook ids).</summary>
    public sealed partial class SidPlannerCatalog
    {
        /// <summary>One merged chunk renderer, cut in memory into the old buildings it holds and the rest.</summary>
        public sealed class ChunkSplit
        {
            public Renderer renderer;
            public Material[] materials;
            public Mesh rest;                                   // world space, one submesh per material
            public readonly Dictionary<string, Mesh> pieces = new Dictionary<string, Mesh>();   // item id -> world-space piece
        }
        public readonly List<ChunkSplit> Splits = new List<ChunkSplit>();
        public readonly Dictionary<string, List<ChunkSplit>> SplitsOf = new Dictionary<string, List<ChunkSplit>>();
        public readonly List<Renderer> ChunkRenderers = new List<Renderer>();
        /// <summary>World-space triangles of each old building (for exact mouse picking: boxes of neighbours overlap).</summary>
        public readonly Dictionary<string, List<(Vector3[] v, int[] t)>> OldTris = new Dictionary<string, List<(Vector3[] v, int[] t)>>();
        public int OldRestTriangles { get; private set; }
        public int OldPieceTriangles { get; private set; }
        /// <summary>True when the merged meshes could be read in this build (the planned buildings are then drawn exactly).</summary>
        public bool OldGeometryReadable { get; private set; }
        public int OldBuildingCount { get; private set; }

        /// <summary>Free the in-memory cuts (a new scan makes its own).</summary>
        public void Release()
        {
            foreach (var sp in Splits) { if (sp.rest) UnityEngine.Object.Destroy(sp.rest); foreach (var m in sp.pieces.Values) if (m) UnityEngine.Object.Destroy(m); }
            Splits.Clear(); SplitsOf.Clear(); OldTris.Clear();
        }

        sealed class OldCand
        {
            public PlanItem item; public Vector3 center, size; public Quaternion rot, inv; public float yaw;
            public int tris; public Vector3 lmin = Vector3.positiveInfinity, lmax = Vector3.negativeInfinity;
        }

        void OldBuildings(Transform town, Dictionary<string, object> layout)
        {
            var cols = town.Find("Colliders");
            if (!cols) { Notes.Add("No 'Colliders' under the town: old merged buildings are not selectable."); return; }
            // layout collider entries, to give each box the id of its source entry
            var src = new List<(int i, Vector3 c)>();
            var lc = layout?.L("colliders");
            if (lc != null) for (int i = 0; i < lc.Count; i++) if (lc[i] is Dictionary<string, object> d && d.S("kind", "solid") == "solid" && d.Has("c")) src.Add((i, d.V3("c")));
            // footprints already catalogued (kit buildings, houses): a box under one of them is not an old building
            var taken = Items.Where(i => i.category == Buildings || i.category == Homes).ToList();
            bool UnderKit(Vector3 p) => taken.Any(b =>
            {
                var l = Quaternion.Inverse(b.origRot) * (p - b.origPos);
                return l.x > b.local.min.x - 0.5f && l.x < b.local.max.x + 0.5f && l.z > b.local.min.z - 0.5f && l.z < b.local.max.z + 0.5f;
            });

            var cands = new List<OldCand>();
            foreach (Transform t in cols)
            {
                if (!t.name.StartsWith("Collider solid")) continue;
                var bc = t.GetComponent<BoxCollider>(); if (!bc) continue;
                var e = t.eulerAngles; if (Mathf.Abs(Mathf.DeltaAngle(e.x, 0)) > 1 || Mathf.Abs(Mathf.DeltaAngle(e.z, 0)) > 1) continue;   // ramps and tilted pieces
                var size = Vector3.Scale(bc.size, t.lossyScale);
                if (size.y < 3.5f || size.x * size.z < 20) continue;      // walls, fences, steps: not buildings
                var center = t.TransformPoint(bc.center);
                if (UnderKit(center)) continue;
                var c = new OldCand { center = center, size = size, yaw = e.y, rot = Quaternion.Euler(0, e.y, 0) };
                c.inv = Quaternion.Inverse(c.rot);
                int si = -1; float best = 0.06f;
                foreach (var s in src) { float d = new Vector2(s.c.x - center.x, s.c.z - center.z).magnitude; if (d < best) { best = d; si = s.i; } }
                var it = new PlanItem
                {
                    root = t, category = Buildings, prefab = "old building",
                    origPos = new Vector3(center.x, center.y - size.y / 2, center.z), origRot = c.rot, origYaw = SidPlannerMath.Yaw360(e.y),
                    local = new Bounds(new Vector3(0, size.y / 2, 0), size), renderers = new Renderer[0],
                    hiddenByGame = !t.gameObject.activeInHierarchy,
                };
                var ctr = si >= 0 ? src.First(s => s.i == si).c : center;
                it.id = "old.building/collider@" + At(ctr);
                it.sourceKind = "old.building"; it.sourceIndex = si;
                it.sourceFile = LayoutFile + " (+ the merged Buildings_X_Y chunk mesh)";
                it.sourceRef = si >= 0 ? "colliders[" + si + "] (old building box centred at " + At(ctr) + ")" : "scene collider " + t.name + " at " + At(center);
                if (si >= 0) { it.matchDistance = 0; it.sourcePose = new PlanPose(it.origPos, it.origYaw); }
                it.name = "Old building " + size.x.ToString("0") + " x " + size.z.ToString("0") + " m (merged into the town mesh)";
                it.sceneNote = "Baked into the merged chunk mesh Buildings_X_Y (TOWN_RULES RC1): it has no object of its own, only this collision box. "
                    + "The planner draws it from an in-memory copy. To implement a move or removal, first export it as its own object (TOWN_RULES BLD-5) "
                    + "or replace it the way SidneyRebuild.Buildings replaces old buildings with the storybook kit; never edit the chunk's triangles by coordinates (§6).";
                if (Mathf.Abs(it.origPos.z) < 55) it.protectedNote = "Beacon Avenue building: its transform is one of the protected facades (TOWN_RULES §6.8). Change only with the user's explicit approval.";
                c.item = it; cands.Add(c);
            }

            // ---- the merged meshes: split each Buildings_ chunk into its old buildings and the rest (in memory only)
            foreach (var r in town.GetComponentsInChildren<MeshRenderer>(true)) if (r.name.StartsWith("Buildings_")) ChunkRenderers.Add(r);
            int readable = 0, unreadable = 0;
            // a coarse grid so each triangle only tests the boxes near it
            const float Cell = 24f;
            var grid = new Dictionary<long, List<OldCand>>();
            long Key(int x, int z) => ((long)x << 32) ^ (uint)z;
            foreach (var c in cands)
            {
                float r = new Vector2(c.size.x, c.size.z).magnitude / 2 + 3.5f;
                for (int x = Mathf.FloorToInt((c.center.x - r) / Cell); x <= Mathf.FloorToInt((c.center.x + r) / Cell); x++)
                    for (int z = Mathf.FloorToInt((c.center.z - r) / Cell); z <= Mathf.FloorToInt((c.center.z + r) / Cell); z++)
                    { if (!grid.TryGetValue(Key(x, z), out var l)) grid[Key(x, z)] = l = new List<OldCand>(); l.Add(c); }
            }
            // the Buildings_ chunks hold nothing but buildings: annexes, porches and eaves within this of a box are its own
            const float Margin = 2.5f;
            OldCand Owner(Vector3 p)
            {
                if (!grid.TryGetValue(Key(Mathf.FloorToInt(p.x / Cell), Mathf.FloorToInt(p.z / Cell)), out var l)) return null;
                OldCand best = null; float bestD = float.MaxValue;
                foreach (var c in l)
                {
                    var q = c.inv * (p - c.center);
                    float hx = c.size.x / 2 + Margin, hz = c.size.z / 2 + Margin, top = c.size.y / 2 + Mathf.Max(4f, 0.6f * Mathf.Max(c.size.x, c.size.z));
                    if (Mathf.Abs(q.x) > hx || Mathf.Abs(q.z) > hz || q.y < -c.size.y / 2 - 1.2f || q.y > top) continue;
                    float d = Mathf.Max(Mathf.Abs(q.x) / hx, Mathf.Abs(q.z) / hz);
                    if (d < bestD) { bestD = d; best = c; }
                }
                return best;
            }
            void Grow(OldCand o, Vector3 w) { var l = o.inv * (w - o.item.origPos); o.lmin = Vector3.Min(o.lmin, l); o.lmax = Vector3.Max(o.lmax, l); }
            var vcache = new Dictionary<Mesh, Vector3[]>(); var acache = new Dictionary<Mesh, MeshAttrs>();
            foreach (var r in ChunkRenderers)
            {
                var mf = r.GetComponent<MeshFilter>(); var mesh = mf ? mf.sharedMesh : null;
                if (!mesh) continue;
                if (!mesh.isReadable) { unreadable++; continue; }
                readable++;
                Matrix4x4 m; int start, count;
                var mats = r.sharedMaterials;
                if (r.isPartOfStaticBatch)
                {
                    var root = SidPlanner.BatchRootOf(r);
                    m = root ? root.localToWorldMatrix : Matrix4x4.identity;
                    start = ((MeshRenderer)r).subMeshStartIndex; count = mats.Length;
                }
                else { m = r.transform.localToWorldMatrix; start = 0; count = Mathf.Min(mesh.subMeshCount, mats.Length); }
                if (!vcache.TryGetValue(mesh, out var verts)) vcache[mesh] = verts = mesh.vertices;
                // per submesh: which building owns each triangle (null = the rest)
                var owners = new OldCand[count][]; var idxs = new int[count][];
                bool any = false;
                for (int s = 0; s < count; s++)
                {
                    if (start + s >= mesh.subMeshCount || mesh.GetTopology(start + s) != MeshTopology.Triangles) { idxs[s] = new int[0]; owners[s] = new OldCand[0]; continue; }
                    var idx = mesh.GetIndices(start + s); idxs[s] = idx;
                    var own = new OldCand[idx.Length / 3]; owners[s] = own;
                    for (int t = 0; t + 2 < idx.Length; t += 3)
                    {
                        var a = m.MultiplyPoint3x4(verts[idx[t]]); var b = m.MultiplyPoint3x4(verts[idx[t + 1]]); var cc = m.MultiplyPoint3x4(verts[idx[t + 2]]);
                        var o = Owner((a + b + cc) / 3f); own[t / 3] = o;
                        if (o == null) continue;
                        any = true; o.tris++;
                        Grow(o, a); Grow(o, b); Grow(o, cc);
                    }
                }
                if (!any) continue;
                var split = new ChunkSplit { renderer = r, materials = mats };
                if (!acache.TryGetValue(mesh, out var attrs)) acache[mesh] = attrs = new MeshAttrs(mesh);
                // one pass: the triangle starts of each owner (null = the rest), per submesh
                var byOwner = new Dictionary<OldCand, List<int>[]>(); var restTris = new List<int>[count];
                for (int s = 0; s < count; s++)
                {
                    restTris[s] = new List<int>();
                    var own = owners[s];
                    for (int t = 0; t < own.Length; t++)
                    {
                        var o = own[t];
                        if (o == null) { restTris[s].Add(t * 3); continue; }
                        if (!byOwner.TryGetValue(o, out var lists)) { byOwner[o] = lists = new List<int>[count]; for (int k = 0; k < count; k++) lists[k] = new List<int>(); }
                        lists[s].Add(t * 3);
                    }
                }
                split.rest = attrs.Build(r.name + " (rest)", m, idxs, restTris);
                OldRestTriangles += restTris.Sum(l => l.Count);
                foreach (var kv in byOwner.OrderBy(k => k.Key.item.id, StringComparer.Ordinal))
                {
                    var o = kv.Key;
                    var piece = attrs.Build(r.name + " " + o.item.id, m, idxs, kv.Value);
                    split.pieces[o.item.id] = piece;
                    OldPieceTriangles += kv.Value.Sum(l => l.Count);
                    if (!OldTris.TryGetValue(o.item.id, out var tl)) OldTris[o.item.id] = tl = new List<(Vector3[], int[])>();
                    tl.Add((piece.vertices, piece.triangles));
                    if (!SplitsOf.TryGetValue(o.item.id, out var l)) SplitsOf[o.item.id] = l = new List<ChunkSplit>();
                    l.Add(split);
                }
                Splits.Add(split);
            }
            OldGeometryReadable = readable > 0 && unreadable == 0;
            int dropped = 0;
            foreach (var c in cands)
            {
                // with readable meshes, a box with (almost) no geometry of its own is an invisible blocker, not a building
                if (OldGeometryReadable && c.tris < 8) { dropped++; continue; }
                if (c.tris > 0 && c.lmin.x < c.lmax.x)
                {
                    var b = new Bounds(); b.SetMinMax(Vector3.Min(c.lmin, c.item.local.min), Vector3.Max(c.lmax, c.item.local.max));
                    c.item.local = b;
                }
                Add(c.item); OldBuildingCount++;
            }
            if (ChunkRenderers.Count > 0 && !OldGeometryReadable)
                Notes.Add("The merged town meshes are not readable in this build (" + unreadable + " of " + ChunkRenderers.Count + "): old buildings are selectable and exported, but a planned move or removal is shown as an outline only.");
            Notes.Add(OldBuildingCount + " old buildings baked into the merged chunk meshes are selectable (old.building/...)" + (dropped > 0 ? "; " + dropped + " collision boxes with no geometry of their own were skipped" : "") + ".");
        }

        /// <summary>Distance along the ray to the old building's own triangles (world space, original pose), or -1.</summary>
        public float RayOld(string id, Ray ray)
        {
            if (!OldTris.TryGetValue(id, out var parts)) return -2;      // no geometry known: the box decides
            float best = float.MaxValue; Vector3 o = ray.origin, d = ray.direction;
            foreach (var (v, t) in parts)
                for (int i = 0; i + 2 < t.Length; i += 3)
                {
                    Vector3 a = v[t[i]], e1 = v[t[i + 1]] - a, e2 = v[t[i + 2]] - a;
                    var pv = Vector3.Cross(d, e2); float det = Vector3.Dot(e1, pv);
                    if (det > -1e-7f && det < 1e-7f) continue;
                    float inv = 1f / det; var tv = o - a;
                    float u = Vector3.Dot(tv, pv) * inv; if (u < 0 || u > 1) continue;
                    var qv = Vector3.Cross(tv, e1); float w = Vector3.Dot(d, qv) * inv; if (w < 0 || u + w > 1) continue;
                    float dist = Vector3.Dot(e2, qv) * inv;
                    if (dist > 0 && dist < best) best = dist;
                }
            return best == float.MaxValue ? -1 : best;
        }

        /// <summary>Vertex data of a mesh, copied out once so pieces can be rebuilt in world space.</summary>
        sealed class MeshAttrs
        {
            readonly Vector3[] v, n; readonly Vector4[] tan; readonly Vector2[] uv, uv2; readonly Color[] col;
            public MeshAttrs(Mesh m)
            {
                v = m.vertices; n = m.normals; tan = m.tangents; uv = m.uv; uv2 = m.uv2; col = m.colors;
                if (n.Length != v.Length) n = null; if (tan.Length != v.Length) tan = null; if (uv.Length != v.Length) uv = null;
                if (uv2.Length != v.Length) uv2 = null; if (col.Length != v.Length) col = null;
            }
            /// <summary>The given triangles (index starts per submesh slot), in world space, one submesh per slot.</summary>
            public Mesh Build(string name, Matrix4x4 m, int[][] idxs, List<int>[] tris)
            {
                var map = new Dictionary<int, int>();
                var pv = new List<Vector3>(); var pn = n != null ? new List<Vector3>() : null; var pt = tan != null ? new List<Vector4>() : null;
                var pu = uv != null ? new List<Vector2>() : null; var pu2 = uv2 != null ? new List<Vector2>() : null; var pc = col != null ? new List<Color>() : null;
                var subs = new List<int>[idxs.Length];
                for (int s = 0; s < idxs.Length; s++)
                {
                    var l = subs[s] = new List<int>(); var idx = idxs[s];
                    foreach (int t in tris[s])
                    {
                        for (int k = 0; k < 3; k++)
                        {
                            int src = idx[t + k];
                            if (!map.TryGetValue(src, out int dst))
                            {
                                dst = pv.Count; map[src] = dst;
                                pv.Add(m.MultiplyPoint3x4(v[src]));
                                pn?.Add(m.MultiplyVector(n[src]).normalized);
                                if (pt != null) { var tv = m.MultiplyVector(new Vector3(tan[src].x, tan[src].y, tan[src].z)).normalized; pt.Add(new Vector4(tv.x, tv.y, tv.z, tan[src].w)); }
                                pu?.Add(uv[src]); pu2?.Add(uv2[src]); pc?.Add(col[src]);
                            }
                            l.Add(dst);
                        }
                    }
                }
                var mesh = new Mesh { name = name, hideFlags = HideFlags.DontSave };
                if (pv.Count > 65000) mesh.indexFormat = IndexFormat.UInt32;
                mesh.SetVertices(pv);
                if (pn != null) mesh.SetNormals(pn); if (pt != null) mesh.SetTangents(pt);
                if (pu != null) mesh.SetUVs(0, pu); if (pu2 != null) mesh.SetUVs(1, pu2); if (pc != null) mesh.SetColors(pc);
                mesh.subMeshCount = subs.Length;
                for (int s = 0; s < subs.Length; s++) mesh.SetTriangles(subs[s], s, false);
                mesh.RecalculateBounds();
                return mesh;
            }
        }
    }

    public sealed partial class SidPlanner
    {
        public static Transform BatchRootOf(Renderer r) => BatchRoot(r);

        /// <summary>Old merged buildings: hide the chunk renderer while one of its buildings is planned, and draw the
        /// in-memory pieces instead (the rest in place, each building at its planned pose, removed ones not at all).</summary>
        void RefreshOldBuildingHides()
        {
            if (Catalog == null) return;
            foreach (var sp in Catalog.Splits)
            {
                bool planned = !previewOriginal && sp.pieces.Keys.Any(id => Proposal.edits.ContainsKey(id));
                SetHidden(sp.renderer, BitPlan, planned);
            }
        }

        void DrawOldBuildings()
        {
            if (previewOriginal || Catalog == null || IsLayerHidden(SidPlannerCatalog.Buildings)) return;
            foreach (var sp in Catalog.Splits)
            {
                if (!sp.renderer || !sp.renderer.gameObject.activeInHierarchy) continue;
                if (!sp.pieces.Keys.Any(id => Proposal.edits.ContainsKey(id))) continue;
                DrawPiece(sp, sp.rest, Matrix4x4.identity);
                foreach (var kv in sp.pieces)
                {
                    var it = Catalog.Get(kv.Key);     // (a piece whose box was skipped as a building is drawn as it stands)
                    if (it == null || !Proposal.edits.TryGetValue(kv.Key, out var s)) { DrawPiece(sp, kv.Value, Matrix4x4.identity); continue; }
                    if (s.removed) continue;
                    DrawPiece(sp, kv.Value, PlanDelta(it, s));
                }
            }
        }

        static Matrix4x4 PlanDelta(PlanItem it, PlanState s) => Matrix4x4.TRS(s.pos, PlannedRot(it, s), Vector3.one) * Matrix4x4.TRS(it.origPos, it.origRot, Vector3.one).inverse;

        void DrawPiece(SidPlannerCatalog.ChunkSplit sp, Mesh mesh, Matrix4x4 m, MaterialPropertyBlock mpb = null)
        {
            if (!mesh) return;
            var r = sp.renderer;
            for (int i = 0; i < sp.materials.Length && i < mesh.subMeshCount; i++)
                if (sp.materials[i]) Graphics.DrawMesh(mesh, m, sp.materials[i], r.gameObject.layer, null, i, mpb, r.shadowCastingMode, r.receiveShadows);
        }

        /// <summary>Old buildings whose geometry could not be read: show the planned pose as an outline.</summary>
        void OldBuildingGhosts()
        {
            if (previewOriginal || Catalog == null || Catalog.OldGeometryReadable) return;
            foreach (var kv in Proposal.edits)
            {
                if (kv.Value.removed) continue;
                var it = Catalog.Get(kv.Key); if (it == null || it.sourceKind != "old.building" || Selection.Contains(it.id)) continue;
                Box(it, new Color(0.4f, 0.9f, 1f, 0.9f));
            }
        }
    }
}
