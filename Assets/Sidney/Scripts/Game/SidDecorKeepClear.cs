using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace SidneyHarbor.Game
{
    /// <summary>The way through a room that has to stay free, drawn on its floor while a floor piece is in hand.  The rules know it
    /// as many rectangles (the walk from the door, the strip at each doorway...) that lie over each other; drawn one by one they
    /// made a patchwork of darker and lighter boxes.  Here they are one shape per room: joined, small gaps and steps closed,
    /// corners rounded, run flush up to the walls, and kept as a distance to the edge in a small texture, which Sidney/Ghost
    /// (_Flat = 2) draws as a striped path with a clean border.  Only the look: the rules themselves are in SidDecorPlacement.</summary>
    internal sealed class SidDecorKeepClear
    {
        const float Pad = 0.6f, Close = 0.14f, Open = 0.08f;
        readonly GameObject root; readonly Material mat; readonly List<GameObject> parts = new List<GameObject>();
        readonly List<Object> made = new List<Object>(); readonly List<(Rect room, Rect area, float cell, int nx, int nz, float[] d)> fields = new List<(Rect, Rect, float, int, int, float[])>();
        static readonly int MainTexId = Shader.PropertyToID("_MainTex");

        internal SidDecorKeepClear(Transform parent, Material m)
        {
            mat = m; root = new GameObject("Decor keep-clear path") { layer = 2 }; root.transform.SetParent(parent, false); root.SetActive(false);
        }
        internal bool Shown => root && root.activeSelf;
        internal void Show(bool on) { if (root && root.activeSelf != on) root.SetActive(on); }
        internal int Parts => parts.Count;

        /// <summary>What the rules keep clear: the plan's areas and a metre before every door, in the home's frame.</summary>
        internal static List<Rect> Areas(SidInteriorLayout L)
        {
            var all = new List<Rect>(L.keepClear);
            foreach (var w in L.walls)
            {
                if (w.openings == null) continue;
                var d = w.b - w.a; float len = d.magnitude; if (len < 1e-4f) continue; d /= len;
                foreach (var op in w.openings)
                {
                    if (!op.door) continue;
                    Vector2 a = w.a + d * (op.from - 0.05f), b = w.a + d * (op.to + 0.05f), c = a + w.inward, e = b + w.inward;
                    all.Add(Rect.MinMaxRect(Mathf.Min(a.x, b.x, c.x, e.x), Mathf.Min(a.y, b.y, c.y, e.y), Mathf.Max(a.x, b.x, c.x, e.x), Mathf.Max(a.y, b.y, c.y, e.y)));
                }
            }
            return all;
        }

        /// <summary>Draw the path of one room, or of every room (room -1: a home that shows them all).</summary>
        internal void Build(SidHomeContext ctx, int room)
        {
            foreach (var p in parts) Object.Destroy(p); parts.Clear();
            foreach (var o in made) Object.Destroy(o); made.Clear(); fields.Clear();
            var L = ctx.layout; var areas = Areas(L);
            root.transform.SetPositionAndRotation(ctx.frame.position + Vector3.up * 0.011f, ctx.frame.rotation);
            if (L.rooms.Count == 0) Room(Rect.MinMaxRect(-L.size.x / 2, -L.size.y / 2, L.size.x / 2, L.size.y / 2), areas);
            for (int i = 0; i < L.rooms.Count; i++) if (room < 0 || i == room) Room(L.rooms[i], areas);
        }

        void Room(Rect r, List<Rect> areas)
        {
            // the areas inside this room; one that reaches a wall runs on under it, so the path ends flush there
            var mine = new List<Rect>();
            foreach (var k in areas)
            {
                float x0 = Mathf.Max(k.xMin, r.xMin), x1 = Mathf.Min(k.xMax, r.xMax), z0 = Mathf.Max(k.yMin, r.yMin), z1 = Mathf.Min(k.yMax, r.yMax);
                if (x1 - x0 < 0.03f || z1 - z0 < 0.03f) continue;
                const float near = 0.09f;
                mine.Add(Rect.MinMaxRect(x0 < r.xMin + near ? r.xMin - Pad : x0, z0 < r.yMin + near ? r.yMin - Pad : z0, x1 > r.xMax - near ? r.xMax + Pad : x1, z1 > r.yMax - near ? r.yMax + Pad : z1));
            }
            if (mine.Count == 0) return;
            var area = Rect.MinMaxRect(r.xMin - Pad, r.yMin - Pad, r.xMax + Pad, r.yMax + Pad);
            float cell = Mathf.Clamp(Mathf.Max(area.width, area.height) / 240, 0.03f, 0.1f); int nx = Mathf.CeilToInt(area.width / cell), nz = Mathf.CeilToInt(area.height / cell);
            var inside = new bool[nx * nz];
            foreach (var k in mine)
                for (int z = Mathf.Max(0, Mathf.CeilToInt((k.yMin - area.yMin) / cell - 0.5f)); z < nz && (z + 0.5f) * cell + area.yMin < k.yMax; z++)
                    for (int x = Mathf.Max(0, Mathf.CeilToInt((k.xMin - area.xMin) / cell - 0.5f)); x < nx && (x + 0.5f) * cell + area.xMin < k.xMax; x++) inside[z * nx + x] = true;
            // gaps closed (grow, shrink), then corners rounded and slivers dropped (shrink, grow)
            float close = Close / cell, open = Open / cell;
            Cut(inside, Distance(inside, nx, nz, true), close, true); Cut(inside, Distance(inside, nx, nz, false), close, false);
            Cut(inside, Distance(inside, nx, nz, false), open, false); Cut(inside, Distance(inside, nx, nz, true), open, true);
            var to = Distance(inside, nx, nz, true); var from = Distance(inside, nx, nz, false); var d = new float[nx * nz];
            for (int i = 0; i < d.Length; i++) d[i] = (inside[i] ? 0.5f - from[i] : to[i] - 0.5f) * cell;
            Soften(d, nx, nz); Soften(d, nx, nz);

            var tex = new Texture2D(nx, nz, TextureFormat.RHalf, false, true) { name = "Decor keep-clear path", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, hideFlags = HideFlags.DontSave };
            var half = new ushort[d.Length]; for (int i = 0; i < d.Length; i++) half[i] = Mathf.FloatToHalf(Mathf.Clamp(d[i], -2, 2));
            tex.SetPixelData(half, 0); tex.Apply(false, true); made.Add(tex);
            Vector2 Uv(float x, float z) => new Vector2((x - area.xMin) / (nx * cell), (z - area.yMin) / (nz * cell));
            var mesh = new Mesh { name = "Decor keep-clear path", hideFlags = HideFlags.DontSave }; made.Add(mesh);
            mesh.vertices = new[] { new Vector3(r.xMin, 0, r.yMin), new Vector3(r.xMin, 0, r.yMax), new Vector3(r.xMax, 0, r.yMax), new Vector3(r.xMax, 0, r.yMin) };
            mesh.uv = new[] { Uv(r.xMin, r.yMin), Uv(r.xMin, r.yMax), Uv(r.xMax, r.yMax), Uv(r.xMax, r.yMin) };
            mesh.normals = new[] { Vector3.up, Vector3.up, Vector3.up, Vector3.up }; mesh.colors = new[] { Color.white, Color.white, Color.white, Color.white };
            mesh.triangles = new[] { 0, 1, 2, 0, 2, 3 }; mesh.RecalculateBounds();
            var go = new GameObject("Path") { layer = 2 }; go.transform.SetParent(root.transform, false); parts.Add(go);
            go.AddComponent<MeshFilter>().sharedMesh = mesh; var mr = go.AddComponent<MeshRenderer>(); mr.sharedMaterial = mat;
            mr.shadowCastingMode = ShadowCastingMode.Off; mr.receiveShadows = false; mr.lightProbeUsage = LightProbeUsage.Off; mr.reflectionProbeUsage = ReflectionProbeUsage.Off;
            var block = new MaterialPropertyBlock(); block.SetTexture(MainTexId, tex); mr.SetPropertyBlock(block);
            fields.Add((r, area, cell, nx, nz, d));
        }

        /// <summary>For checks: how far a spot of the floor is from the path's edge (below zero: on it), or null outside the rooms drawn.</summary>
        internal float? Edge(Vector2 p)
        {
            foreach (var f in fields)
                if (f.room.Contains(p)) return f.d[Mathf.Clamp((int)((p.y - f.area.yMin) / f.cell), 0, f.nz - 1) * f.nx + Mathf.Clamp((int)((p.x - f.area.xMin) / f.cell), 0, f.nx - 1)];
            return null;
        }
        internal IEnumerable<Rect> Rooms { get { foreach (var f in fields) yield return f.room; } }

        /// <summary>grow: everything within reach of the shape joins it; else everything within reach of its edge leaves it.</summary>
        static void Cut(bool[] inside, float[] distance, float reach, bool grow)
        {
            for (int i = 0; i < inside.Length; i++) { if (grow) inside[i] |= distance[i] <= reach; else inside[i] &= distance[i] > reach; }
        }
        static void Soften(float[] d, int nx, int nz)
        {
            var row = new float[Mathf.Max(nx, nz)];
            for (int z = 0; z < nz; z++) { for (int x = 0; x < nx; x++) row[x] = d[z * nx + x]; for (int x = 1; x < nx - 1; x++) d[z * nx + x] = (row[x - 1] + 2 * row[x] + row[x + 1]) / 4; }
            for (int x = 0; x < nx; x++) { for (int z = 0; z < nz; z++) row[z] = d[z * nx + x]; for (int z = 1; z < nz - 1; z++) d[z * nx + x] = (row[z - 1] + 2 * row[z] + row[z + 1]) / 4; }
        }

        /// <summary>Per cell, how many cells it is to the nearest one that is inside (or, with want false, outside): the exact
        /// distance, a row and a column pass (Felzenszwalb and Huttenlocher).</summary>
        static float[] Distance(bool[] inside, int nx, int nz, bool want)
        {
            const float Far = 1e8f; int most = Mathf.Max(nx, nz); var f = new float[nx * nz]; var line = new float[most]; var res = new float[most]; var v = new int[most]; var e = new float[most + 1];
            for (int i = 0; i < f.Length; i++) f[i] = inside[i] == want ? 0 : Far;
            void Pass(int n)
            {
                int k = 0; v[0] = 0; e[0] = -Far; e[1] = Far;
                for (int q = 1; q < n; q++)
                {
                    float s = (line[q] + q * q - (line[v[k]] + v[k] * v[k])) / (2f * (q - v[k]));
                    while (k > 0 && s <= e[k]) { k--; s = (line[q] + q * q - (line[v[k]] + v[k] * v[k])) / (2f * (q - v[k])); }
                    if (s > e[k]) { k++; v[k] = q; e[k] = s; } else v[k] = q;
                    e[k + 1] = Far;
                }
                k = 0; for (int q = 0; q < n; q++) { while (e[k + 1] < q) k++; res[q] = (q - v[k]) * (q - v[k]) + line[v[k]]; }
            }
            for (int x = 0; x < nx; x++) { for (int z = 0; z < nz; z++) line[z] = f[z * nx + x]; Pass(nz); for (int z = 0; z < nz; z++) f[z * nx + x] = Mathf.Min(res[z], Far); }
            for (int z = 0; z < nz; z++) { for (int x = 0; x < nx; x++) line[x] = f[z * nx + x]; Pass(nx); for (int x = 0; x < nx; x++) f[z * nx + x] = Mathf.Sqrt(Mathf.Min(res[x], Far)); }
            return f;
        }
    }
}
