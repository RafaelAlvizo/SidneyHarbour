using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEditor;

namespace SidneyHarbor.EditorTools
{
    /// <summary>Update 2.0 geometry repair, run at build time on the real meshes (never on the source FBX files);
    /// results are saved under Assets/Sidney/Town/Generated/Repaired.
    /// · open sheets of the old town (bandshell, seawalls, rail panels, the cut edges of old blocks) get a back face of
    ///   their own, only where a surface really is open, instead of a blanket Cull Off on every material (and the terrain);
    /// · coincident, same-facing duplicate triangles (they z-fight) are removed;
    /// · kit buildings collide with their walls, roofs, porches and steps, not with flower boxes and lantern glass;
    /// · Hazel's cottage: faces wound inward (holes from outside) are turned round, normals get a crease angle.</summary>
    public static class SidneyMeshRepair
    {
        public const string Folder = "Assets/Sidney/Town/Generated/Repaired";
        public static readonly List<string> Log = new List<string>();

        /// <summary>Edit-mode editor scripts can read every mesh; a player (or play mode) only readable ones.</summary>
        public static bool CanRead(Mesh m) => m && m.vertexCount > 0 && (m.isReadable || !Application.isPlaying);
        /// <summary>The positions, or null when the data did not come back (never build an empty mesh from a refused read).</summary>
        static Vector3[] Positions(Mesh m)
        {
            if (!CanRead(m)) return null;
            var v = m.vertices;
            return v.Length == m.vertexCount ? v : null;
        }

        static readonly HashSet<string> written = new HashSet<string>();
        /// <summary>Start of a build step that writes repaired meshes (the town build, the cottage install).</summary>
        public static void BeginRun() { Log.Clear(); written.Clear(); collisionCache.Clear(); }

        /// <summary>Saves a generated mesh. Two meshes of one run never share a file (two objects can carry the same name,
        /// and overwriting the first would leave its renderer without a mesh); the order is stable, so reruns overwrite.
        /// Returns the path used.</summary>
        public static string Save(Mesh m, string path)
        {
            string ext = Path.GetExtension(path), stem = path.Substring(0, path.Length - ext.Length);
            for (int i = 2; !written.Add(path); i++) path = stem + "_" + i + ext;
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            if (AssetDatabase.LoadAssetAtPath<Mesh>(path)) AssetDatabase.DeleteAsset(path);
            AssetDatabase.CreateAsset(m, path);
            return path;
        }
        public static string San(string s) => new string(s.Select(c => char.IsLetterOrDigit(c) || c == '_' || c == '-' ? c : '_').ToArray());

        // ------------------------------------------------------------------ topology
        /// <summary>Vertex ids with positions welded on a 1 mm grid (UV / normal seams do not split a surface).</summary>
        public static int[] Weld(Vector3[] v, float cell = 0.001f)
        {
            var map = new Dictionary<Vector3Int, int>(v.Length);
            var id = new int[v.Length];
            for (int i = 0; i < v.Length; i++)
            {
                var k = new Vector3Int(Mathf.RoundToInt(v[i].x / cell), Mathf.RoundToInt(v[i].y / cell), Mathf.RoundToInt(v[i].z / cell));
                if (!map.TryGetValue(k, out int w)) { w = map.Count; map.Add(k, w); }
                id[i] = w;
            }
            return id;
        }
        static long EdgeKey(int a, int b) => a < b ? ((long)a << 32) | (uint)b : ((long)b << 32) | (uint)a;

        sealed class Topo
        {
            public int[] tris;           // all triangles, corners as mesh vertex indices
            public int[] sub;            // submesh of each triangle
            public int[] weld;           // welded id per mesh vertex
            public Dictionary<long, List<int>> edges;   // undirected welded edge -> triangles using it
            public int Count => tris.Length / 3;
            public int W(int t, int k) => weld[tris[t * 3 + k]];
        }

        static Topo Build(Mesh m, Vector3[] v)
        {
            var all = new List<int>(); var sub = new List<int>();
            for (int s = 0; s < m.subMeshCount; s++)
            {
                if (m.GetTopology(s) != MeshTopology.Triangles) continue;
                var t = m.GetTriangles(s); all.AddRange(t);
                for (int i = 0; i < t.Length / 3; i++) sub.Add(s);
            }
            var topo = new Topo { tris = all.ToArray(), sub = sub.ToArray(), weld = Weld(v), edges = new Dictionary<long, List<int>>(all.Count) };
            Edges(topo);
            return topo;
        }

        /// <summary>The same topology without the dropped triangles.</summary>
        static Topo Without(Topo src, bool[] drop)
        {
            var tris = new List<int>(src.tris.Length); var sub = new List<int>(src.Count);
            for (int t = 0; t < src.Count; t++)
            {
                if (drop[t]) continue;
                tris.Add(src.tris[t * 3]); tris.Add(src.tris[t * 3 + 1]); tris.Add(src.tris[t * 3 + 2]); sub.Add(src.sub[t]);
            }
            var topo = new Topo { tris = tris.ToArray(), sub = sub.ToArray(), weld = src.weld, edges = new Dictionary<long, List<int>>(tris.Count) };
            Edges(topo);
            return topo;
        }

        static void Edges(Topo topo)
        {
            for (int t = 0; t < topo.Count; t++)
                for (int k = 0; k < 3; k++)
                {
                    int a = topo.W(t, k), b = topo.W(t, (k + 1) % 3); if (a == b) continue;
                    long key = EdgeKey(a, b);
                    if (!topo.edges.TryGetValue(key, out var l)) topo.edges[key] = l = new List<int>(2);
                    l.Add(t);
                }
        }

        /// <summary>Connected component of every triangle (triangles sharing an edge belong together).</summary>
        static int[] Components(Topo topo, out int count)
        {
            var parent = Enumerable.Range(0, topo.Count).ToArray();
            int Find(int x) { while (parent[x] != x) { parent[x] = parent[parent[x]]; x = parent[x]; } return x; }
            foreach (var l in topo.edges.Values) for (int i = 1; i < l.Count; i++) { int a = Find(l[0]), b = Find(l[i]); if (a != b) parent[a] = b; }
            var comp = new int[topo.Count]; var ids = new Dictionary<int, int>();
            for (int t = 0; t < topo.Count; t++) { int r = Find(t); if (!ids.TryGetValue(r, out int c)) ids[r] = c = ids.Count; comp[t] = c; }
            count = ids.Count;
            return comp;
        }

        public struct Stats
        {
            public int tris, openEdges, openTris, coincident, opposite, crossSub;
            public override string ToString() => tris + " tris, " + openEdges + " open edges (" + openTris + " tris in open sheets), " + coincident + " same-facing coincident, " + opposite + " opposite pairs, " + crossSub + " coincident across materials";
        }

        /// <summary>Open edges, triangles in open components and coincident triangle pairs.</summary>
        public static Stats Analyse(Mesh m)
        {
            var s = new Stats();
            var v = Positions(m); if (v == null) return s;
            var topo = Build(m, v);
            s.tris = topo.Count;
            var comp = Components(topo, out int nc); var open = new bool[nc];
            foreach (var l in topo.edges.Values) if (l.Count == 1) { s.openEdges++; open[comp[l[0]]] = true; }
            for (int t = 0; t < topo.Count; t++) if (open[comp[t]]) s.openTris++;
            Coincident(topo, out s.coincident, out s.opposite, out s.crossSub, null);
            return s;
        }

        /// <summary>Finds coincident triangles (same welded corners). drop[t] = true for the second of every same-facing
        /// pair inside one submesh (the copy that z-fights).</summary>
        static void Coincident(Topo topo, out int same, out int opposite, out int cross, bool[] drop)
        {
            same = opposite = cross = 0;
            var seen = new Dictionary<(int, int, int), int>(topo.Count);
            for (int t = 0; t < topo.Count; t++)
            {
                int a = topo.W(t, 0), b = topo.W(t, 1), c = topo.W(t, 2);
                if (a == b || b == c || a == c) continue;
                // rotate so the smallest id leads: same-facing copies then match exactly, opposite ones match reversed
                if (b < a && b < c) (a, b, c) = (b, c, a); else if (c < a && c < b) (a, b, c) = (c, a, b);
                if (seen.TryGetValue((a, b, c), out int first))
                {
                    if (topo.sub[first] == topo.sub[t]) { same++; if (drop != null) drop[t] = true; }
                    else cross++;
                    continue;
                }
                if (seen.ContainsKey((a, c, b))) opposite++;
                seen[(a, b, c)] = t;
            }
        }

        /// <summary>Triangles whose back is already modelled: a coplanar (within 2 mm), opposite-facing triangle overlaps
        /// them.  Planes are hashed by quantised normal and offset; overlap is tested in the plane.</summary>
        static bool[] Backed(Topo topo, Vector3[] v)
        {
            int T = topo.Count; var res = new bool[T]; var n = new Vector3[T]; var d = new float[T];
            var map = new Dictionary<(int, int, int, int), List<int>>();
            (int, int, int, int) Key(Vector3 nn, float dd, int dk) => (Mathf.RoundToInt(nn.x * 40), Mathf.RoundToInt(nn.y * 40), Mathf.RoundToInt(nn.z * 40), Mathf.RoundToInt(dd / 0.002f) + dk);
            for (int t = 0; t < T; t++)
            {
                Vector3 a = v[topo.tris[t * 3]], b = v[topo.tris[t * 3 + 1]], c = v[topo.tris[t * 3 + 2]];
                var cr = Vector3.Cross(b - a, c - a); if (cr.sqrMagnitude < 1e-12f) continue;
                n[t] = cr.normalized; d[t] = Vector3.Dot(n[t], a);
                var k = Key(n[t], d[t], 0); if (!map.TryGetValue(k, out var l)) map[k] = l = new List<int>(); l.Add(t);
            }
            // 2D point-in-triangle in the plane of normal nn
            bool Inside(Vector3 p, int u, Vector3 nn)
            {
                Vector3 a = v[topo.tris[u * 3]], b = v[topo.tris[u * 3 + 1]], c = v[topo.tris[u * 3 + 2]];
                float s0 = Vector3.Dot(Vector3.Cross(b - a, p - a), nn), s1 = Vector3.Dot(Vector3.Cross(c - b, p - b), nn), s2 = Vector3.Dot(Vector3.Cross(a - c, p - c), nn);
                return (s0 >= -1e-7f && s1 >= -1e-7f && s2 >= -1e-7f) || (s0 <= 1e-7f && s1 <= 1e-7f && s2 <= 1e-7f);
            }
            for (int t = 0; t < T; t++)
            {
                if (n[t] == Vector3.zero) continue;
                Vector3 a = v[topo.tris[t * 3]], b = v[topo.tris[t * 3 + 1]], c = v[topo.tris[t * 3 + 2]], cen = (a + b + c) / 3f;
                for (int nx = -1; nx <= 1 && !res[t]; nx++)
                    for (int dk = -1; dk <= 1 && !res[t]; dk++)
                    {
                        var kk = Key(-n[t], -d[t], dk); kk.Item1 += nx;
                        if (!map.TryGetValue(kk, out var l)) continue;
                        foreach (int u in l)
                        {
                            if (Vector3.Dot(n[u], n[t]) > -0.98f || Mathf.Abs(Vector3.Dot(n[t], v[topo.tris[u * 3]]) - d[t]) > 0.002f) continue;
                            // overlap: either centroid inside the other, or any corner of u inside t
                            var cu = (v[topo.tris[u * 3]] + v[topo.tris[u * 3 + 1]] + v[topo.tris[u * 3 + 2]]) / 3f;
                            if (Inside(cen, u, n[t]) || Inside(cu, t, n[t])) { res[t] = true; break; }
                        }
                    }
            }
            return res;
        }

        // ------------------------------------------------------------------ repairs
        /// <summary>A repaired copy of <paramref name="src"/>, or null when nothing needed changing.
        /// dedupe: drop same-facing duplicates. backface(submesh): give open sheets of that submesh a reversed copy 1 mm
        /// behind (Sidney/Lit surfaces only; window glass and decals stay one-sided).</summary>
        public static Mesh Repair(Mesh src, bool dedupe, Func<int, bool> backface, out Stats before, out int removed, out int added)
        {
            removed = added = 0; before = default;
            var v = Positions(src); if (v == null) return null;
            var topo = Build(src, v);
            before.tris = topo.Count;
            var drop = new bool[topo.Count];
            if (dedupe) { Coincident(topo, out before.coincident, out before.opposite, out before.crossSub, drop); removed = before.coincident; }
            var copy = new bool[topo.Count];
            if (backface != null)
            {
                var comp = Components(topo, out int nc); var open = new bool[nc];
                foreach (var l in topo.edges.Values) if (l.Count == 1) { before.openEdges++; open[comp[l[0]]] = true; }
                // a sheet whose other side is already modelled (a coplanar, opposite-facing triangle of any material,
                // triangulated differently, so it shares no corners) needs no copy: one 1 mm in front of that face would
                // win the depth test and show the wrong material
                var backed = Backed(topo, v);
                for (int t = 0; t < topo.Count; t++)
                    if (open[comp[t]]) { before.openTris++; if (!drop[t] && !backed[t] && backface(topo.sub[t])) { copy[t] = true; added++; } }
            }
            if (removed == 0 && added == 0) return null;
            var dst = UnityEngine.Object.Instantiate(src); dst.name = src.name + "_repaired";
            var n = src.normals; var tan = src.tangents; var col = src.colors32;
            var uvs = new List<Vector4>[4];
            for (int i = 0; i < 4; i++) if (src.HasVertexAttribute(VertexAttribute.TexCoord0 + i)) { uvs[i] = new List<Vector4>(); src.GetUVs(i, uvs[i]); }
            var pv = new List<Vector3>(v); var pn = n.Length == v.Length ? new List<Vector3>(n) : null; var pt = tan.Length == v.Length ? new List<Vector4>(tan) : null;
            var pc = col.Length == v.Length ? new List<Color32>(col) : null;
            var copyOf = new Dictionary<int, int>();
            int Back(int i, Vector3 face)
            {
                if (copyOf.TryGetValue(i, out int j)) return j;
                var nn = pn != null ? n[i] : face;
                j = pv.Count; copyOf[i] = j;
                pv.Add(v[i] - nn * 0.001f);
                pn?.Add(-nn);
                pt?.Add(new Vector4(tan[i].x, tan[i].y, tan[i].z, -tan[i].w));
                pc?.Add(col[i]);
                for (int k = 0; k < 4; k++) if (uvs[k] != null) uvs[k].Add(uvs[k][i]);
                return j;
            }
            var subs = new List<int>[src.subMeshCount];
            for (int s = 0; s < subs.Length; s++) subs[s] = new List<int>();
            for (int t = 0; t < topo.Count; t++)
            {
                if (drop[t]) continue;
                int a = topo.tris[t * 3], b = topo.tris[t * 3 + 1], c = topo.tris[t * 3 + 2];
                var list = subs[topo.sub[t]]; list.Add(a); list.Add(b); list.Add(c);
                if (!copy[t]) continue;
                var face = Vector3.Cross(v[b] - v[a], v[c] - v[a]).normalized;
                list.Add(Back(a, face)); list.Add(Back(c, face)); list.Add(Back(b, face));     // reversed winding
            }
            if (pv.Count > 65535) dst.indexFormat = IndexFormat.UInt32;
            dst.SetVertices(pv);
            if (pn != null) dst.SetNormals(pn);
            if (pt != null) dst.SetTangents(pt);
            if (pc != null) dst.SetColors(pc);
            for (int k = 0; k < 4; k++)
            {
                if (uvs[k] == null) continue;
                int dim = src.GetVertexAttributeDimension(VertexAttribute.TexCoord0 + k);       // keep the source layout (most are 2D)
                if (dim == 2) dst.SetUVs(k, uvs[k].Select(q => new Vector2(q.x, q.y)).ToList());
                else if (dim == 3) dst.SetUVs(k, uvs[k].Select(q => new Vector3(q.x, q.y, q.z)).ToList());
                else dst.SetUVs(k, uvs[k]);
            }
            for (int s = 0; s < subs.Length; s++) if (src.GetTopology(s) == MeshTopology.Triangles) dst.SetTriangles(subs[s], s, false);
            dst.RecalculateBounds();
            return dst;
        }

        // ------------------------------------------------------------------ collision copies
        static readonly Dictionary<Mesh, Mesh> collisionCache = new Dictionary<Mesh, Mesh>();
        /// <summary>Soft dressing a camera or a shoulder should slide past, not snag on.</summary>
        public static bool Dressing(Material m) => m && (m.name == "M_LeafBlob" || m.name == "M_Leaves" || m.name == "M_LampGlow" || (m.shader && m.shader.name == "Sidney/Foliage"));

        /// <summary>The collision mesh of a kit building: its render mesh without the flower boxes, hanging baskets and
        /// lantern glass (a third of an apartment's triangles). Walls, roofs, porches, steps, railings and glass stay.</summary>
        public static Mesh CollisionMesh(MeshFilter mf)
        {
            var src = mf ? mf.sharedMesh : null; if (!src) return null;
            if (collisionCache.TryGetValue(src, out var hit) && hit) return hit;
            var mr = mf.GetComponent<MeshRenderer>(); var mats = mr ? mr.sharedMaterials : new Material[0];
            var keep = Enumerable.Range(0, src.subMeshCount).Where(s => src.GetTopology(s) == MeshTopology.Triangles && !(s < mats.Length && Dressing(mats[s]))).ToList();
            var v = keep.Count == src.subMeshCount || keep.Count == 0 ? null : Positions(src);
            if (v == null) return collisionCache[src] = src;
            var remap = new Dictionary<int, int>(); var pv = new List<Vector3>(); var tri = new List<int>();
            foreach (int s in keep)
                foreach (int i in src.GetTriangles(s))
                {
                    if (!remap.TryGetValue(i, out int j)) { j = pv.Count; remap[i] = j; pv.Add(v[i]); }
                    tri.Add(j);
                }
            if (tri.Count == 0) return collisionCache[src] = src;
            var col = new Mesh { name = src.name + "_collision", indexFormat = pv.Count > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
            col.SetVertices(pv); col.SetTriangles(tri, 0); col.RecalculateBounds();
            Save(col, Folder + "/Collision/" + San(src.name) + "_collision.asset");
            Log.Add("collision " + src.name + ": " + tri.Count / 3 + " of " + Enumerable.Range(0, src.subMeshCount).Sum(s => (long)src.GetIndexCount(s)) / 3 + " triangles (flower boxes and lantern glass left out)");
            return collisionCache[src] = col;
        }

        // ------------------------------------------------------------------ inward-wound faces (Hazel's cottage)
        /// <summary>Turns round triangles wound against the surface they belong to and recomputes normals with a crease
        /// angle. Each connected surface is first given one consistent winding (across manifold edges); closed parts are
        /// then oriented by their signed volume (outward = positive), open ones by the authored normals (area-weighted vote).
        /// Output: vertex colour white with AO alpha 1 for Sidney/Lit, no UVs (the cottage has none).</summary>
        public static Mesh OrientAndCrease(Mesh src, float creaseDeg, out int flipped, out int conflicts, out int duplicates)
        {
            flipped = conflicts = duplicates = 0;
            var v = Positions(src); if (v == null) return null;
            var stored = src.normals; bool hasN = stored.Length == v.Length;
            var topo = Build(src, v);
            // a decimated export can carry the same face twice: keep one (two copies z-fight, and would split the surface)
            var dup = new bool[topo.Count];
            Coincident(topo, out duplicates, out _, out _, dup);
            if (duplicates > 0) topo = Without(topo, dup);
            int T = topo.Count;
            if (T == 0) return null;
            var flip = new bool[T]; var seen = new bool[T];
            // winding of a directed edge a->b inside triangle t (true when t traverses it from the smaller id)
            bool Forward(int t, int a, int b)
            {
                for (int k = 0; k < 3; k++) if (topo.W(t, k) == a && topo.W(t, (k + 1) % 3) == b) return true;
                return false;
            }
            var compOf = new int[T]; int comps = 0; var queue = new Queue<int>();
            for (int s0 = 0; s0 < T; s0++)
            {
                if (seen[s0]) continue;
                seen[s0] = true; compOf[s0] = comps; queue.Enqueue(s0);
                while (queue.Count > 0)
                {
                    int u = queue.Dequeue();
                    for (int k = 0; k < 3; k++)
                    {
                        int a = topo.W(u, k), b = topo.W(u, (k + 1) % 3); if (a == b) continue;
                        var users = topo.edges[EdgeKey(a, b)];
                        if (users.Count != 2) continue;            // open or non-manifold: no reliable neighbour
                        int w = users[0] == u ? users[1] : users[0];
                        // u (as oriented) runs a->b; a consistent neighbour runs b->a
                        bool uRunsAB = Forward(u, a, b) != flip[u];
                        bool wRunsAB = Forward(w, a, b);
                        bool wantFlip = wRunsAB == uRunsAB;
                        if (!seen[w]) { seen[w] = true; flip[w] = wantFlip; compOf[w] = comps; queue.Enqueue(w); }
                        else if (flip[w] != wantFlip) conflicts++;
                    }
                }
                comps++;
            }
            // which way does each component face?
            var closed = Enumerable.Repeat(true, comps).ToArray();
            // closed = every edge shared by exactly two faces; only then is the signed volume independent of the origin
            foreach (var l in topo.edges.Values) if (l.Count != 2) foreach (int t in l) closed[compOf[t]] = false;
            var volume = new double[comps]; var vote = new double[comps];
            var fn = new Vector3[T]; var area = new float[T];
            for (int t = 0; t < T; t++)
            {
                int i0 = topo.tris[t * 3], i1 = topo.tris[t * 3 + 1], i2 = topo.tris[t * 3 + 2];
                if (flip[t]) (i1, i2) = (i2, i1);
                var cr = Vector3.Cross(v[i1] - v[i0], v[i2] - v[i0]);
                area[t] = cr.magnitude * 0.5f; fn[t] = area[t] > 1e-12f ? cr.normalized : Vector3.zero;
                volume[compOf[t]] += Vector3.Dot(v[i0], Vector3.Cross(v[i1], v[i2])) / 6.0;
                if (hasN) vote[compOf[t]] += area[t] * Mathf.Sign(Vector3.Dot(fn[t], stored[i0] + stored[i1] + stored[i2]));
            }
            var turn = new bool[comps];
            for (int c = 0; c < comps; c++) turn[c] = closed[c] && Math.Abs(volume[c]) > 1e-6 ? volume[c] < 0 : vote[c] < 0;
            for (int t = 0; t < T; t++) if (turn[compOf[t]]) { flip[t] = !flip[t]; fn[t] = -fn[t]; }
            // count against the triangles as imported
            for (int t = 0; t < T; t++) if (flip[t]) flipped++;
            // crease-angle normals: average the faces round a corner that bend less than the crease
            var around = new Dictionary<int, List<int>>();
            for (int t = 0; t < T; t++) for (int k = 0; k < 3; k++) { int w = topo.W(t, k); if (!around.TryGetValue(w, out var l)) around[w] = l = new List<int>(6); l.Add(t); }
            float cos = Mathf.Cos(creaseDeg * Mathf.Deg2Rad);
            var pv = new List<Vector3>(); var pn = new List<Vector3>(); var key = new Dictionary<(int, Vector3Int), int>();
            var subs = new List<int>[src.subMeshCount]; for (int s = 0; s < subs.Length; s++) subs[s] = new List<int>();
            for (int t = 0; t < T; t++)
            {
                int i0 = topo.tris[t * 3], i1 = topo.tris[t * 3 + 1], i2 = topo.tris[t * 3 + 2];
                if (flip[t]) (i1, i2) = (i2, i1);
                foreach (int i in new[] { i0, i1, i2 })
                {
                    int w = topo.weld[i]; var sum = Vector3.zero;
                    foreach (int u in around[w]) if (Vector3.Dot(fn[u], fn[t]) >= cos) sum += fn[u] * area[u];
                    var nrm = sum.sqrMagnitude > 1e-12f ? sum.normalized : (fn[t] != Vector3.zero ? fn[t] : Vector3.up);
                    var k2 = (w, new Vector3Int(Mathf.RoundToInt(nrm.x * 512), Mathf.RoundToInt(nrm.y * 512), Mathf.RoundToInt(nrm.z * 512)));
                    if (!key.TryGetValue(k2, out int j)) { j = pv.Count; key[k2] = j; pv.Add(v[i]); pn.Add(nrm); }
                    subs[topo.sub[t]].Add(j);
                }
            }
            // a sliver at a seam can collect corner normals from bigger neighbours that bend the other way: give any
            // triangle whose corners disagree with its winding its own flat normal (lighting only; winding is already right)
            for (int s = 0; s < subs.Length; s++)
            {
                var l = subs[s];
                for (int i = 0; i + 2 < l.Count; i += 3)
                {
                    var f = Vector3.Cross(pv[l[i + 1]] - pv[l[i]], pv[l[i + 2]] - pv[l[i]]);
                    if (f.sqrMagnitude <= 1e-12f || Vector3.Dot(f, pn[l[i]] + pn[l[i + 1]] + pn[l[i + 2]]) >= 0) continue;
                    var flat = f.normalized;
                    for (int k = 0; k < 3; k++) { pv.Add(pv[l[i + k]]); pn.Add(flat); l[i + k] = pv.Count - 1; }
                }
            }
            var dst = new Mesh { name = src.name + "_oriented", indexFormat = pv.Count > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
            dst.SetVertices(pv); dst.SetNormals(pn); dst.SetColors(Enumerable.Repeat(Color.white, pv.Count).ToList());
            dst.subMeshCount = subs.Length;
            for (int s = 0; s < subs.Length; s++) dst.SetTriangles(subs[s], s, false);
            dst.RecalculateBounds();
            return dst;
        }

        /// <summary>Triangles whose winding disagrees with their authored normals (validation).</summary>
        public static int WindingMismatch(Mesh m)
        {
            var v = Positions(m); if (v == null) return 0;
            var n = m.normals; if (n.Length != v.Length) return 0;
            int bad = 0;
            for (int s = 0; s < m.subMeshCount; s++)
            {
                if (m.GetTopology(s) != MeshTopology.Triangles) continue;
                var t = m.GetTriangles(s);
                for (int i = 0; i < t.Length; i += 3)
                {
                    var f = Vector3.Cross(v[t[i + 1]] - v[t[i]], v[t[i + 2]] - v[t[i]]);
                    if (f.sqrMagnitude > 1e-12f && Vector3.Dot(f, n[t[i]] + n[t[i + 1]] + n[t[i + 2]]) < 0) bad++;
                }
            }
            return bad;
        }
    }
}
