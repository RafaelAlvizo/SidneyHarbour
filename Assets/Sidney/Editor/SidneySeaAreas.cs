using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace SidneyHarbor.EditorTools
{
    /// <summary>Open water by data (ticket 14J, Dec 2026: the Port Sidney Marina and the Pier Hotel's platform; approved by the user,
    /// Reports/Sidney/GraceHouse/README.md).  sidney_layout.json "sea" lists areas, each a set of convex pieces (x, z, counter-clockwise
    /// seen from above).  Everything the town chunks hold inside an area (the ground: paving, lawn, sand, the breakwater's rock and
    /// gravel; the details: docks, piles, the gangway) is clipped away at the area's outline, and the sea plane, which runs under the
    /// whole town, shows there.  Where land meets an area above the water, a rock sea wall is drawn down the cut (the "Sea areas"
    /// object), so no thin ground sheet is left open at its edge.  The props inside are data (plan_grace_house.py removes them).
    ///
    /// One producer (TOWN_RULES §4, the marina and shore row): <see cref="Apply"/>, run by SidneyTownBuilder.Build after the old
    /// buildings are rebuilt, and on the saved scene by SidneyPolish.InstallGraceHouse.  No coordinates in code: the outline is data,
    /// and the cut is generic (any Ground_*, Details_* or Buildings_* mesh, and any generated "Ground ..." mesh, that reaches into an
    /// area).  Idempotent: a mesh with nothing left inside an area is not touched, and the sea walls are drawn again from the meshes as
    /// they are.</summary>
    public static class SidneySeaAreas
    {
        public static readonly List<string> Log = new List<string>();
        const string GenDir = "Assets/Sidney/Town/Generated/SeaAreas";
        public const string RootName = "Sea areas";
        const float SeaY = -1.7f, WallFoot = -4.6f;

        public class Area { public string id, why; public List<Vector2[]> pieces = new List<Vector2[]>(); }

        public static List<Area> Load(Dictionary<string, object> layout)
        {
            var list = new List<Area>();
            var sea = layout != null ? layout.L("sea") : null; if (sea == null) return list;
            foreach (var o in sea.OfType<Dictionary<string, object>>())
            {
                var a = new Area { id = o.S("id"), why = o.S("why") };
                foreach (var pc in (o.L("pieces") ?? new List<object>()).OfType<List<object>>())
                    a.pieces.Add(pc.OfType<List<object>>().Select(p => new Vector2(Convert.ToSingle(p[0]), Convert.ToSingle(p[1]))).ToArray());
                list.Add(a);
            }
            return list;
        }

        /// <summary>The cut on the saved scene, written to Reports/Sidney/GraceHouse/sea-probe.txt and NOT saved (a check of what
        /// Apply would do).</summary>
        public static void Probe()
        {
            UnityEditor.SceneManagement.EditorSceneManager.OpenScene("Assets/Sidney/Scenes/Sidney.unity", UnityEditor.SceneManagement.OpenSceneMode.Single);
            var town = GameObject.Find("Sidney (town)").transform; SidneyTownBuilder.Root = town; SidneyTownBuilder.LoadLayout();
            Physics.SyncTransforms();
            Apply(town);
            foreach (var mf in town.GetComponentsInChildren<MeshFilter>(true).Where(m => m.name == "Ground_-1_1" || m.name == "Ground_0_0"))
            {
                var m = mf.sharedMesh; var w = m.vertices.Select(p => mf.transform.TransformPoint(p)).ToArray(); var tri = m.triangles;
                int near = 0, flat = 0; var sample = new List<string>();
                for (int k = 0; k + 2 < tri.Length; k += 3)
                {
                    var A = w[tri[k]]; var B = w[tri[k + 1]]; var C = w[tri[k + 2]];
                    foreach (var (p, q) in new[] { (A, B), (B, C), (C, A) })
                        if (Mathf.Abs(p.x + 15.1f) < 0.05f && Mathf.Abs(q.x + 15.1f) < 0.05f && p.z > 98 && p.z < 150)
                        { near++; var n = Vector3.Cross(B - A, C - A).normalized; if (Mathf.Abs(n.y) >= 0.6f) flat++; if (sample.Count < 6) sample.Add(p.ToString("F4") + " " + q.ToString("F4") + " n " + n.ToString("F2")); }
                }
                Log.Add("PROBE " + mf.name + " (" + m.name + "): " + near + " edges within 5 cm of x -15.1, " + flat + " on flat triangles; " + string.Join(" | ", sample));
            }
            File.WriteAllLines("Reports/Sidney/GraceHouse/sea-probe.txt", Log);
            if (Application.isBatchMode) EditorApplication.Exit(0);
        }

        /// <summary>True when a point (x, z) lies in open water by the data.</summary>
        public static bool InSea(List<Area> areas, Vector3 p) => areas.Any(a => a.pieces.Any(pc => Inside(pc, new Vector2(p.x, p.z), 0f)));

        static bool Inside(Vector2[] pc, Vector2 p, float margin)
        {
            for (int i = 0; i < pc.Length; i++)
            {
                var a = pc[i]; var b = pc[(i + 1) % pc.Length];
                var e = b - a; float side = (e.x * (p.y - a.y) - e.y * (p.x - a.x)) / e.magnitude;
                if (side < margin) return false;
            }
            return true;
        }

        static bool Candidate(MeshFilter mf)
        {
            string n = mf.name;
            if (n.StartsWith("Water", StringComparison.Ordinal) || n.StartsWith("Land", StringComparison.Ordinal) || n.StartsWith("Backdrop", StringComparison.Ordinal)) return false;
            return n.StartsWith("Ground", StringComparison.Ordinal) || n.StartsWith("Details_", StringComparison.Ordinal) || n.StartsWith("Buildings_", StringComparison.Ordinal);
        }

        /// <summary>Cut every area out of the town's meshes and draw the sea walls.  Returns the number of triangles cut.</summary>
        public static int Apply(Transform town)
        {
            Log.Clear();
            var layout = SidneyTownBuilder.Layout ?? SidneyTownBuilder.LoadLayout();
            var areas = Load(layout);
            var old = town.Find(RootName); if (old) Object.DestroyImmediate(old.gameObject);
            if (areas.Count == 0) { Log.Add("sea areas: none in the data"); return 0; }
            Directory.CreateDirectory(GenDir);
            var pieces = areas.SelectMany(a => a.pieces).ToList();
            var box = Bounds2(pieces.SelectMany(p => p));
            int cut = 0, meshes = 0, emptied = 0;
            var walls = new List<(Vector3 a, Vector3 b, Vector2 into)>();
            // (the scene roots too: the generated ground pieces some passes leave beside the town root)
            var filters = town.GetComponentsInChildren<MeshFilter>(true).Concat(town.gameObject.scene.GetRootGameObjects().Where(r => r.transform != town).SelectMany(r => r.GetComponentsInChildren<MeshFilter>(true)))
                .Where(m => m && m.sharedMesh && Candidate(m)).Distinct().ToList();
            foreach (var mf in filters)
            {
                // (the mesh's own bounds in the world: a renderer's bounds are empty while it is switched off)
                var mb = mf.sharedMesh.bounds; var M = mf.transform.localToWorldMatrix; var b = new Bounds(M.MultiplyPoint3x4(mb.center), Vector3.zero);
                for (int k = 0; k < 8; k++) b.Encapsulate(M.MultiplyPoint3x4(mb.center + Vector3.Scale(mb.extents, new Vector3((k & 1) == 0 ? -1 : 1, (k & 2) == 0 ? -1 : 1, (k & 4) == 0 ? -1 : 1))));
                if (b.max.x < box.xMin || b.min.x > box.xMax || b.max.z < box.yMin || b.min.z > box.yMax) continue;
                var src = mf.sharedMesh;
                if (!src.isReadable) { Log.Add("REVIEW " + mf.name + ": mesh " + src.name + " is not readable; not cut"); continue; }
                var result = Clip(src, mf.transform.localToWorldMatrix, pieces, out int removed);
                if (removed > 0)
                {
                    cut += removed; meshes++;
                    int left = Enumerable.Range(0, result.subMeshCount).Sum(s => (int)result.GetIndexCount(s)) / 3;
                    Log.Add(mf.name + " (" + src.name + "): " + removed + " triangles in open water cut, " + left + " left");
                    if (left == 0)
                    {
                        Object.DestroyImmediate(result);
                        Log.Add("  " + mf.name + " lay wholly in open water: removed");
                        Object.DestroyImmediate(mf.gameObject); emptied++;
                        continue;
                    }
                    result.name = San(mf.name) + "_sea";
                    string path = GenDir + "/" + result.name + ".asset";
                    var saved = AssetDatabase.LoadAssetAtPath<Mesh>(path);
                    if (saved && saved != src) { EditorUtility.CopySerialized(result, saved); Object.DestroyImmediate(result); result = saved; }
                    else if (saved == src) { EditorUtility.CopySerialized(result, saved); Object.DestroyImmediate(result); result = saved; }
                    else AssetDatabase.CreateAsset(result, path);
                    mf.sharedMesh = result;
                    foreach (var mc in mf.GetComponents<MeshCollider>()) { mc.sharedMesh = null; mc.sharedMesh = result; }
                    EditorUtility.SetDirty(mf);
                }
                else Object.DestroyImmediate(result);

            }
            // the sea walls down every cut edge of the ground above the water
            Physics.SyncTransforms();
            Outline(pieces, walls);
            if (walls.Count > 0)
            {
                var root = new GameObject(RootName).transform; root.SetParent(town, false);
                var mesh = WallMesh(walls);
                string path = GenDir + "/Sea walls.asset";
                var saved = AssetDatabase.LoadAssetAtPath<Mesh>(path);
                if (saved) { EditorUtility.CopySerialized(mesh, saved); Object.DestroyImmediate(mesh); mesh = saved; } else AssetDatabase.CreateAsset(mesh, path);
                var go = new GameObject("Sea wall"); go.transform.SetParent(root, false);
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                var r = go.AddComponent<MeshRenderer>(); r.sharedMaterial = AssetDatabase.LoadAssetAtPath<Material>("Assets/Sidney/Materials/M_Rock.mat");
                r.reflectionProbeUsage = ReflectionProbeUsage.Off;
                go.AddComponent<MeshCollider>().sharedMesh = mesh;
                GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.BatchingStatic | StaticEditorFlags.OccludeeStatic | StaticEditorFlags.OccluderStatic);
            }
            Log.Add("sea areas " + string.Join(", ", areas.Select(a => a.id)) + ": " + cut + " triangles cut from " + meshes + " meshes (" + emptied + " wholly in open water and removed); "
                + walls.Count + " sea wall edges (" + walls.Sum(w => Vector3.Distance(w.a, w.b)).ToString("F1") + " m)");
            AssetDatabase.SaveAssets();
            return cut;
        }

        static Rect Bounds2(IEnumerable<Vector2> pts)
        {
            var l = pts.ToList();
            return Rect.MinMaxRect(l.Min(p => p.x), l.Min(p => p.y), l.Max(p => p.x), l.Max(p => p.y));
        }
        static string San(string s) => new string(s.Where(ch => char.IsLetterOrDigit(ch) || ch == '_').ToArray());

        // ------------------------------------------------------------------ the clip
        struct V { public Vector3 p, n, w; public Color c; public Vector4 u0, u1; }
        static V Lerp(V a, V b, float t) => new V { p = Vector3.Lerp(a.p, b.p, t), n = Vector3.Lerp(a.n, b.n, t), w = Vector3.Lerp(a.w, b.w, t), c = Color.Lerp(a.c, b.c, t), u0 = Vector4.Lerp(a.u0, b.u0, t), u1 = Vector4.Lerp(a.u1, b.u1, t) };

        /// <summary>The mesh less everything inside the pieces (in world x, z).  A triangle that reaches into a piece is split at its
        /// outline: what lies outside stays.  removed = triangles taken out or split.</summary>
        internal static Mesh Clip(Mesh src, Matrix4x4 toWorld, List<Vector2[]> pieces, out int removed)
        {
            removed = 0;
            var pos = src.vertices; var nor = src.normals; var col = src.colors;
            var uv0 = new List<Vector4>(); src.GetUVs(0, uv0); var uv1 = new List<Vector4>(); src.GetUVs(1, uv1);
            bool hasN = nor.Length == pos.Length, hasC = col.Length == pos.Length, hasU0 = uv0.Count == pos.Length, hasU1 = uv1.Count == pos.Length;
            var world = pos.Select(p => toWorld.MultiplyPoint3x4(p)).ToArray();
            var rects = pieces.Select(pc => Bounds2(pc)).ToList();
            var outV = new List<V>(); var subs = new List<List<int>>();
            var map = new Dictionary<int, int>();
            int Keep(int i)
            {
                if (map.TryGetValue(i, out int j)) return j;
                j = outV.Count; map[i] = j;
                outV.Add(new V { p = pos[i], w = world[i], n = hasN ? nor[i] : Vector3.up, c = hasC ? col[i] : Color.white, u0 = hasU0 ? uv0[i] : Vector4.zero, u1 = hasU1 ? uv1[i] : Vector4.zero });
                return j;
            }
            for (int s = 0; s < src.subMeshCount; s++)
            {
                var tri = src.GetTriangles(s); var list = new List<int>(tri.Length); subs.Add(list);
                for (int k = 0; k + 2 < tri.Length; k += 3)
                {
                    int a = tri[k], b = tri[k + 1], c = tri[k + 2];
                    float x0 = Mathf.Min(world[a].x, Mathf.Min(world[b].x, world[c].x)), x1 = Mathf.Max(world[a].x, Mathf.Max(world[b].x, world[c].x));
                    float z0 = Mathf.Min(world[a].z, Mathf.Min(world[b].z, world[c].z)), z1 = Mathf.Max(world[a].z, Mathf.Max(world[b].z, world[c].z));
                    bool touches = false;
                    for (int r = 0; r < rects.Count && !touches; r++) touches = x1 > rects[r].xMin && x0 < rects[r].xMax && z1 > rects[r].yMin && z0 < rects[r].yMax;
                    if (!touches) { list.Add(Keep(a)); list.Add(Keep(b)); list.Add(Keep(c)); continue; }
                    var polys = new List<List<V>> { new List<V> { Vert(a), Vert(b), Vert(c) } };
                    foreach (var pc in pieces)
                    {
                        var next = new List<List<V>>();
                        foreach (var poly in polys) next.AddRange(Subtract(poly, pc));
                        polys = next;
                    }
                    // unchanged: the triangle reached into an area's bounds but not into the area
                    if (polys.Count == 1 && polys[0].Count == 3 && Same(polys[0][0].w, world[a]) && Same(polys[0][1].w, world[b]) && Same(polys[0][2].w, world[c]))
                    { list.Add(Keep(a)); list.Add(Keep(b)); list.Add(Keep(c)); continue; }
                    removed++;
                    foreach (var poly in polys)
                    {
                        if (poly.Count < 3 || Area2(poly) < 1e-5f) continue;
                        int baseI = outV.Count; outV.AddRange(poly);
                        for (int m = 1; m + 1 < poly.Count; m++) { list.Add(baseI); list.Add(baseI + m); list.Add(baseI + m + 1); }
                    }
                }
            }
            V Vert(int i) => new V { p = pos[i], w = world[i], n = hasN ? nor[i] : Vector3.up, c = hasC ? col[i] : Color.white, u0 = hasU0 ? uv0[i] : Vector4.zero, u1 = hasU1 ? uv1[i] : Vector4.zero };
            var mesh = new Mesh { indexFormat = IndexFormat.UInt32 };
            mesh.SetVertices(outV.Select(v => v.p).ToList());
            if (hasN) mesh.SetNormals(outV.Select(v => v.n.normalized).ToList());
            if (hasC) mesh.SetColors(outV.Select(v => v.c).ToList());
            if (hasU0) mesh.SetUVs(0, outV.Select(v => v.u0).ToList());
            if (hasU1) mesh.SetUVs(1, outV.Select(v => v.u1).ToList());
            mesh.subMeshCount = subs.Count;
            for (int s = 0; s < subs.Count; s++) mesh.SetTriangles(subs[s], s, false);
            mesh.RecalculateBounds();
            if (!hasN) mesh.RecalculateNormals();
            return mesh;
        }
        static bool Same(Vector3 a, Vector3 b) => (a - b).sqrMagnitude < 1e-8f;
        static float Area2(List<V> poly)
        {
            float s = 0;
            for (int i = 1; i + 1 < poly.Count; i++) s += Vector3.Cross(poly[i].w - poly[0].w, poly[i + 1].w - poly[0].w).magnitude;
            return s;
        }

        /// <summary>A convex polygon less a convex piece: the parts outside each of the piece's edges in turn; what is inside them all goes.</summary>
        static List<List<V>> Subtract(List<V> poly, Vector2[] pc)
        {
            var outside = new List<List<V>>(); var rem = poly;
            for (int i = 0; i < pc.Length && rem.Count >= 3; i++)
            {
                var a = pc[i]; var b = pc[(i + 1) % pc.Length];
                Split(rem, a, b, out var inner, out var outer);
                if (outer.Count >= 3 && Area2(outer) > 1e-6f) outside.Add(outer);
                rem = inner;
            }
            return outside;
        }
        /// <summary>Split a convex polygon by the line a-b: inner = the left side (inside a counter-clockwise piece), outer = the right.</summary>
        static void Split(List<V> poly, Vector2 a, Vector2 b, out List<V> inner, out List<V> outer)
        {
            inner = new List<V>(); outer = new List<V>();
            var e = b - a; float len = e.magnitude;
            float D(V v) { float d = (e.x * (v.w.z - a.y) - e.y * (v.w.x - a.x)) / len; return Mathf.Abs(d) < 1e-4f ? 0f : d; }
            for (int i = 0; i < poly.Count; i++)
            {
                var p = poly[i]; var q = poly[(i + 1) % poly.Count];
                float dp = D(p), dq = D(q);
                if (dp >= 0) inner.Add(p);
                if (dp <= 0) outer.Add(p);
                if ((dp > 0 && dq < 0) || (dp < 0 && dq > 0))
                {
                    var x = Lerp(p, q, dp / (dp - dq));
                    inner.Add(x); outer.Add(x);
                }
            }
        }

        // ------------------------------------------------------------------ the sea walls
        /// <summary>Where the areas' outline runs along land: every 0.5 m of an outline edge, the ground just outside it (the town's
        /// ground meshes' collision) stands above the water while just inside lies open water: a wall goes down there (into = the way
        /// to the water).  From the outline and the ground as they are, so a second run draws the same walls.</summary>
        static void Outline(List<Vector2[]> pieces, List<(Vector3, Vector3, Vector2)> walls)
        {
            float Ground(Vector2 p)
            {
                float best = float.NaN;
                foreach (var h in Physics.RaycastAll(new Vector3(p.x, 30f, p.y), Vector3.down, 40f, ~0, QueryTriggerInteraction.Ignore))
                    if (h.collider is MeshCollider && h.collider.name.StartsWith("Ground", StringComparison.Ordinal) && (float.IsNaN(best) || h.point.y > best)) best = h.point.y;
                return best;
            }
            const float step = 0.5f;
            foreach (var pc in pieces)
                for (int i = 0; i < pc.Length; i++)
                {
                    var a = pc[i]; var b = pc[(i + 1) % pc.Length]; var e = b - a; float len = e.magnitude; var u = e / len; var into = new Vector2(-u.y, u.x);
                    Vector3? prev = null;
                    int n = Mathf.Max(1, Mathf.CeilToInt(len / step));
                    for (int k = 0; k <= n; k++)
                    {
                        var s = a + u * Mathf.Min(len, k * step);
                        var land = s - into * 0.06f;
                        bool shore = !pieces.Any(x => Inside(x, land, -0.001f)) && pieces.Any(x => Inside(x, s + into * 0.06f, 0f));
                        float y = shore ? Ground(land) : float.NaN;
                        if (float.IsNaN(y) || y < SeaY + 0.05f) { prev = null; continue; }
                        var here = new Vector3(s.x, y, s.y);
                        if (prev.HasValue) walls.Add((prev.Value, here, into));
                        prev = here;
                    }
                }
        }

        /// <summary>The sea wall: a rough rock face from the cut edge down to the sea bed, leaning out over a metre (a revetment).</summary>
        static Mesh WallMesh(List<(Vector3 a, Vector3 b, Vector2 into)> walls)
        {
            var v = new List<Vector3>(); var n = new List<Vector3>(); var c = new List<Color>(); var uv = new List<Vector2>(); var t = new List<int>();
            void Quad(Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, Vector3 outward, float along0, float along1)
            {
                int i = v.Count; v.Add(p0); v.Add(p1); v.Add(p2); v.Add(p3);
                var nn = Vector3.Cross(p1 - p0, p3 - p0).normalized; if (Vector3.Dot(nn, outward) < 0) nn = -nn;
                for (int k = 0; k < 4; k++) { n.Add(nn); c.Add(new Color(0.66f, 0.62f, 0.57f, 1f)); }
                uv.Add(new Vector2(along0 * 0.5f, p0.y * 0.5f)); uv.Add(new Vector2(along1 * 0.5f, p1.y * 0.5f)); uv.Add(new Vector2(along1 * 0.5f, p2.y * 0.5f)); uv.Add(new Vector2(along0 * 0.5f, p3.y * 0.5f));
                var face = Vector3.Cross(p1 - p0, p2 - p0);
                if (Vector3.Dot(face, nn) >= 0) { t.Add(i); t.Add(i + 1); t.Add(i + 2); t.Add(i); t.Add(i + 2); t.Add(i + 3); }
                else { t.Add(i); t.Add(i + 2); t.Add(i + 1); t.Add(i); t.Add(i + 3); t.Add(i + 2); }
            }
            foreach (var (a, b, into) in walls)
            {
                var o = new Vector3(into.x, 0, into.y);
                float s0 = a.x * 0.37f + a.z * 0.61f, s1 = b.x * 0.37f + b.z * 0.61f;
                // a lip just below the cut, then the face leaning out to the sea bed
                var a1 = new Vector3(a.x, a.y - 0.35f, a.z) + o * 0.25f; var b1 = new Vector3(b.x, b.y - 0.35f, b.z) + o * 0.25f;
                Quad(a, b, b1, a1, o + Vector3.up, s0, s1);
                var a2 = new Vector3(a.x, WallFoot, a.z) + o * 1.6f; var b2 = new Vector3(b.x, WallFoot, b.z) + o * 1.6f;
                Quad(a1, b1, b2, a2, o, s0, s1);
            }
            var m = new Mesh { name = "Sea walls", indexFormat = IndexFormat.UInt32 };
            m.SetVertices(v); m.SetNormals(n); m.SetColors(c); m.SetUVs(0, uv); m.SetTriangles(t, 0); m.RecalculateBounds();
            return m;
        }
    }
}
