using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using SidneyHarbor.Game;

namespace SidneyHarbor.EditorTools
{
    /// <summary>Measures every piece of furniture from its model for decorating (SidDecorShapes): the flat places things can
    /// stand on (table tops, shelf boards, counters: with what is already on them left out, and the height free over each),
    /// and its coarse solid shape.  The game's meshes can't be read at run time, so this is done once here and saved to
    /// Assets/Sidney/Resources/decor_shapes.bytes, with a readable list in Reports/Sidney/Decor/shapes.txt.
    /// Run it again after furniture models are added or changed:
    ///   Tools/run_unity_on_d.ps1 -Method SidneyHarbor.EditorTools.SidneyDecorShapes.Bake</summary>
    public static class SidneyDecorShapes
    {
        const string Out = "Assets/Sidney/Resources/decor_shapes.bytes", Report = "Reports/Sidney/Decor/shapes.txt";
        /// <summary>Pieces outside the table / storage / kitchen groups with a place to put things.</summary>
        static readonly HashSet<string> Extra = new HashSet<string> { "furn_piano", "dept_liv_stone_fireplace", "dept_bed_tv_console", "dept_liv_stepped_shelf" };
        /// <summary>Pieces that only have one sensible place to put things (never on the piano's keys).</summary>
        static readonly HashSet<string> MainOnly = new HashSet<string> { "furn_piano" };
        /// <summary>Pieces of those groups that nothing belongs on (a rail for quilts, a leaning ladder).</summary>
        static readonly HashSet<string> Never = new HashSet<string> { "furn_quilt_rack", "dept_sew_blanket_ladder" };
        /// <summary>The smallest place worth offering, metres.</summary>
        const float MinA = 0.20f, MinB = 0.14f, MinRoom = 0.12f;

        struct Tri { public Vector3 a, b, c, n; }

        [MenuItem("Sidney Harbor/Update 2.0/Measure furniture shapes (decorating)")]
        public static void Bake()
        {
            var lines = new List<string>(); var shapes = new Dictionary<string, SidDecorShape>(); int failed = 0; var boxes = new Dictionary<string, Bounds>();
            foreach (var it in SidCatalog.Items.Values.Where(i => i.furniture).OrderBy(i => i.id, StringComparer.Ordinal))
            {
                var model = Model(it.id);
                if (!model) { lines.Add("no model  " + it.id); if (!SidGardenRules.IsPlanter(it.id)) failed++; continue; }
                var tris = Triangles(model);
                if (tris.Count == 0) { lines.Add("no mesh   " + it.id); failed++; continue; }
                var b = new Bounds(tris[0].a, Vector3.zero);
                foreach (var t in tris) { b.Encapsulate(t.a); b.Encapsulate(t.b); b.Encapsulate(t.c); }
                var s = Solid(tris, b, it.mount == "wall");
                if (Holds(it))
                {
                    s.tops.AddRange(Tops(tris, b));
                    if (s.tops.Count == 0) s.tops.AddRange(Tops(tris, b, b.max.y - 0.03f));      // no smooth top: what its highest parts carry (a stove's grates)
                    if (MainOnly.Contains(it.id) && s.tops.Count > 1) s.tops.RemoveRange(1, s.tops.Count - 1);
                }
                shapes[it.id] = s; boxes[it.id] = b;
            }
            // what can stand on things, smallest first; a board none of it fits on (a cubby full of yarn) is no place to offer
            var small = SidCatalog.Items.Values.Where(i => i.furniture && (i.mount == "surface" || i.mount == "any") && shapes.ContainsKey(i.id)).OrderBy(i => boxes[i.id].size.x * boxes[i.id].size.z).ToList();
            foreach (var it in SidCatalog.Items.Values.Where(i => i.furniture && shapes.ContainsKey(i.id)).OrderBy(i => i.id, StringComparer.Ordinal))
            {
                var s = shapes[it.id]; var b = boxes[it.id];
                var dropped = s.tops.Where(t => !small.Any(i => i.id != it.id && Fits(boxes[i.id], shapes[i.id], t))).ToList();
                foreach (var t in dropped) s.tops.Remove(t);
                float filled = s.cells.Sum(c => (float)Bits(c)) * SidDecorShape.Cell * SidDecorShape.Cell * SidDecorShape.Cell;
                lines.Add(it.id + "  " + it.mount + "/" + it.group + "  box " + b.size.ToString("F2") + "  filled " + (100 * filled / Mathf.Max(0.0001f, b.size.x * b.size.y * b.size.z)).ToString("0") + "%"
                    + (it.surfaceTop > 0 ? "  (catalogue top " + it.surfaceTop.ToString("0.00") + ")" : ""));
                foreach (var t in s.tops)
                {
                    int board = t.cells.Count(SidDecorTop.Board), open = t.cells.Count(c => SidDecorTop.Free(c, 0.3f));
                    lines.Add("    top " + t.y.ToString("0.000") + "  " + t.Rect.width.ToString("0.00") + " x " + t.Rect.height.ToString("0.00") + "  board "
                        + (board * SidDecorTop.Cell * SidDecorTop.Cell).ToString("0.00") + " m2, room for 30 cm on " + (open * SidDecorTop.Cell * SidDecorTop.Cell).ToString("0.00") + " m2");
                }
                foreach (var t in dropped) lines.Add("    (left out: nothing fits on " + t.y.ToString("0.000") + ")");
                if (Holds(it) && s.tops.Count == 0) lines.Add("    WARN nowhere to put anything");
                if (it.surfaceTop > 0 && !s.tops.Any(t => Mathf.Abs(t.y - it.surfaceTop) < 0.03f)) lines.Add("    WARN no measured top at the catalogue's height");
            }
            File.WriteAllBytes(Out, SidDecorShapes.Write(shapes));
            AssetDatabase.ImportAsset(Out);
            Directory.CreateDirectory(Path.GetDirectoryName(Report));
            lines.Insert(0, "SidneyDecorShapes.Bake: " + shapes.Count + " pieces, " + shapes.Values.Count(s => s.tops.Count > 0) + " that hold things, " + new FileInfo(Out).Length / 1024 + " KB, failed " + failed);
            File.WriteAllLines(Report, lines);
            Debug.Log(lines[0]);
            if (Application.isBatchMode && failed > 0) EditorApplication.Exit(1);
        }

        /// <summary>Does it stand somewhere on this top, either way round (the game's own rule)?</summary>
        static bool Fits(Bounds b, SidDecorShape shape, SidDecorTop top)
        {
            var r = top.Rect;
            for (int turn = 0; turn < 2; turn++)
                for (float z = r.center.y - Mathf.Floor(r.height / 0.1f) * 0.05f; z <= r.yMax; z += 0.05f)       // (the 5 cm steps things are set down in)
                    for (float x = r.center.x - Mathf.Floor(r.width / 0.1f) * 0.05f; x <= r.xMax; x += 0.05f)
                    {
                        var c = SidDecorPlacement.Rot(b.center.x, b.center.z, turn * 90);
                        if (SidDecorPlacement.Stands(b, shape, top, new Vector2(x - c.x, z - c.y), turn * 90, "") == null) return true;
                    }
            return false;
        }

        static bool Holds(SidItem it)
        {
            if (Never.Contains(it.id)) return false;
            if (it.surfaceTop > 0.05f || Extra.Contains(it.id)) return true;
            if (it.mount == "surface" || it.mount == "any" || it.mount == "rug") return false;
            return it.group == "tables" || it.group == "storage" || it.group == "kitchen_bath";
        }

        static GameObject Model(string id)
        {
            var fbx = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Sidney/Props/" + id + ".fbx");
            if (fbx) return fbx;
            var dept = SidDeptItems.Prefab(id);
            return dept ? dept : SidHomeEssentials.Prefab(id);
        }

        static List<Tri> Triangles(GameObject model)
        {
            var list = new List<Tri>(); var root = model.transform.worldToLocalMatrix;
            foreach (var mf in model.GetComponentsInChildren<MeshFilter>(true))
            {
                var mesh = mf.sharedMesh; if (!mesh) continue;
                var repaired = Resources.Load<Mesh>("StableFurniture/" + mesh.name + "_stable"); if (repaired) mesh = repaired;      // as in the game (SidStableFurnitureMesh)
                var m = root * mf.transform.localToWorldMatrix; bool flip = m.determinant < 0;
                var v = mesh.vertices; for (int i = 0; i < v.Length; i++) v[i] = m.MultiplyPoint3x4(v[i]);
                var t = mesh.triangles;
                for (int i = 0; i + 2 < t.Length; i += 3)
                {
                    var q = new Tri { a = v[t[i]], b = v[t[i + (flip ? 2 : 1)]], c = v[t[i + (flip ? 1 : 2)]] };
                    q.n = Vector3.Cross(q.b - q.a, q.c - q.a); float l = q.n.magnitude; if (l < 1e-10f) continue;
                    q.n /= l; list.Add(q);
                }
            }
            return list;
        }

        static int Bits(ulong v) { int n = 0; while (v != 0) { v &= v - 1; n++; } return n; }

        /// <summary>The filled 5 cm cells: everything the surface passes through, and what air can't reach from outside.</summary>
        static SidDecorShape Solid(List<Tri> tris, Bounds b, bool onWall)
        {
            const float C = SidDecorShape.Cell; const int Ny = 64;
            var s = new SidDecorShape { x0 = Mathf.Floor(b.min.x / C + 0.02f) * C, z0 = Mathf.Floor(b.min.z / C + 0.02f) * C };
            s.nx = Mathf.Max(1, Mathf.CeilToInt((b.max.x - s.x0) / C - 0.02f)); s.nz = Mathf.Max(1, Mathf.CeilToInt((b.max.z - s.z0) / C - 0.02f));
            int px = s.nx + 2, pz = s.nz + 2; var full = new bool[px * pz * (Ny + 1)];
            int At(int x, int y, int z) => (y * pz + z) * px + x;
            foreach (var t in tris)
            {
                float longest = Mathf.Max((t.b - t.a).magnitude, Mathf.Max((t.c - t.b).magnitude, (t.a - t.c).magnitude));
                int n = Mathf.Clamp(Mathf.CeilToInt(longest / 0.02f), 1, 200);
                for (int i = 0; i <= n; i++)
                    for (int j = 0; j <= n - i; j++)
                    {
                        // a hair inside the surface, so a board lying on a cell's edge fills the cell it is in
                        var p = t.a + (t.b - t.a) * ((float)i / n) + (t.c - t.a) * ((float)j / n) - t.n * 0.004f;
                        int x = Mathf.Clamp(Mathf.FloorToInt((p.x - s.x0) / C), 0, s.nx - 1), z = Mathf.Clamp(Mathf.FloorToInt((p.z - s.z0) / C), 0, s.nz - 1);
                        full[At(x + 1, Mathf.Clamp(Mathf.FloorToInt(p.y / C), 0, Ny - 1), z + 1)] = true;
                    }
            }
            // air from the sides and above (not from the floor; not through the back of a piece that hangs on a wall)
            var air = new bool[full.Length]; var queue = new Queue<int>();
            void Seed(int x, int y, int z) { int i = At(x, y, z); if (!air[i] && !full[i]) { air[i] = true; queue.Enqueue(i); } }
            Seed(0, Ny, pz - 1);
            while (queue.Count > 0)
            {
                int i = queue.Dequeue(); int x = i % px, z = i / px % pz, y = i / px / pz;
                if (x > 0) Seed(x - 1, y, z); if (x < px - 1) Seed(x + 1, y, z);
                if (z > (onWall ? 1 : 0)) Seed(x, y, z - 1); if (z < pz - 1) Seed(x, y, z + 1);
                if (y > 0) Seed(x, y - 1, z); if (y < Ny) Seed(x, y + 1, z);
            }
            openAt = p =>
            {
                int x = Mathf.FloorToInt((p.x - s.x0) / C), z = Mathf.FloorToInt((p.z - s.z0) / C), y = Mathf.FloorToInt(p.y / C);
                if (x < 0 || z < 0 || x >= s.nx || z >= s.nz || y >= Ny) return true;
                return air[At(x + 1, Mathf.Max(0, y), z + 1)];
            };
            s.cells = new ulong[s.nx * s.nz];
            for (int z = 0; z < s.nz; z++)
                for (int x = 0; x < s.nx; x++)
                    for (int y = 0; y < Ny; y++)
                        if (!air[At(x + 1, y, z + 1)]) s.cells[z * s.nx + x] |= 1ul << y;
            return s;
        }

        /// <summary>Can a hand reach this point of the piece measured last (air from outside gets there)?  Not the inside of a
        /// closed cupboard.</summary>
        static Func<Vector3, bool> openAt;

        struct Hit { public float y; public bool up, flat; }

        static List<SidDecorTop> Tops(List<Tri> tris, Bounds b, float grates = 0)
        {
            const float C = SidDecorTop.Cell;
            float x0 = b.min.x, z0 = b.min.z;
            int nx = Mathf.Max(1, Mathf.CeilToInt(b.size.x / C)), nz = Mathf.Max(1, Mathf.CeilToInt(b.size.z / C));
            var hits = new List<Hit>[nx * nz]; for (int i = 0; i < hits.Length; i++) hits[i] = new List<Hit>();
            foreach (var t in tris)
            {
                if (Mathf.Abs(t.n.y) < 0.02f) continue;
                float minX = Mathf.Min(t.a.x, Mathf.Min(t.b.x, t.c.x)), maxX = Mathf.Max(t.a.x, Mathf.Max(t.b.x, t.c.x)), minZ = Mathf.Min(t.a.z, Mathf.Min(t.b.z, t.c.z)), maxZ = Mathf.Max(t.a.z, Mathf.Max(t.b.z, t.c.z));
                float den = (t.b.z - t.c.z) * (t.a.x - t.c.x) + (t.c.x - t.b.x) * (t.a.z - t.c.z); if (Mathf.Abs(den) < 1e-12f) continue;
                for (int k = Mathf.Max(0, Mathf.FloorToInt((minZ - z0) / C) - 1); k <= Mathf.Min(nz - 1, Mathf.FloorToInt((maxZ - z0) / C) + 1); k++)
                    for (int i = Mathf.Max(0, Mathf.FloorToInt((minX - x0) / C) - 1); i <= Mathf.Min(nx - 1, Mathf.FloorToInt((maxX - x0) / C) + 1); i++)
                    {
                        float x = x0 + (i + 0.5f) * C + 0.00037f, z = z0 + (k + 0.5f) * C + 0.00053f;
                        float u = ((t.b.z - t.c.z) * (x - t.c.x) + (t.c.x - t.b.x) * (z - t.c.z)) / den, v = ((t.c.z - t.a.z) * (x - t.c.x) + (t.a.x - t.c.x) * (z - t.c.z)) / den, w = 1 - u - v;
                        if (u < 0 || v < 0 || w < 0) continue;
                        hits[k * nx + i].Add(new Hit { y = u * t.a.y + v * t.b.y + w * t.c.y, up = t.n.y > 0, flat = t.n.y > 0.94f });
                    }
            }
            foreach (var h in hits) h.Sort((p, q) => p.y.CompareTo(q.y));
            // free height over a place at height y in a column (0 = something stands there)
            float Room(List<Hit> column, float y)
            {
                foreach (var h in column) if (h.y > y + 0.015f) return h.up ? 0 : h.y - y;
                return 100;
            }
            var count = new int[320];
            foreach (var column in hits) foreach (var h in column) if (h.flat && h.y > 0.1f && h.y < 3.1f && Room(column, h.y) >= MinRoom) count[Mathf.RoundToInt(h.y * 100)]++;
            var tops = new List<SidDecorTop>(); float same = 0.014f;
            if (grates > 0)
            {   // one level: wherever the piece reaches near its full height
                Array.Clear(count, 0, count.Length); same = 0.045f;
                foreach (var h in hits) if (h.Count > 0 && h[h.Count - 1].y > grates - 0.2f) count[Mathf.Clamp(Mathf.RoundToInt(h[h.Count - 1].y * 100), 0, count.Length - 1)]++;
                int at = 2; for (int i = 2; i < count.Length - 2; i++) if (Band(i) > Band(at)) at = i;
                int Band(int i) => count[i - 2] + count[i - 1] + count[i] + count[i + 1] + count[i + 2];
                int most0 = Band(at); Array.Clear(count, 0, count.Length); count[at] = most0;
            }
            for (int guard = 0; guard < 40 && tops.Count < 8; guard++)
            {
                int best = -1, most = 0;
                for (int i = 1; i < count.Length - 1; i++) { int n = count[i - 1] + count[i] + count[i + 1]; if (n > most) { most = n; best = i; } }
                if (best < 0 || most * C * C < MinA * MinB) break;
                // the exact height: the middle of what was found there
                var ys = new List<float>();
                foreach (var column in hits) foreach (var h in column) if (h.flat && Mathf.Abs(h.y - best / 100f) < 0.016f && Room(column, h.y) >= MinRoom) ys.Add(h.y);
                for (int i = Mathf.Max(0, best - 2); i <= Mathf.Min(count.Length - 1, best + 2); i++) count[i] = 0;
                if (ys.Count == 0 && grates <= 0) continue;
                ys.Sort(); float y = ys.Count == 0 ? best / 100f : ys[ys.Count / 2];
                if (tops.Any(t => Mathf.Abs(t.y - y) < 0.07f)) continue;
                var cells = new byte[nx * nz]; 
                for (int k = 0; k < nz; k++)
                    for (int i = 0; i < nx; i++)
                    {
                        var column = hits[k * nx + i]; bool board = column.Any(h => (h.flat || grates > 0) && Mathf.Abs(h.y - y) < same);
                        bool level = grates > 0 && column.Count > 0 && Mathf.Abs(column[column.Count - 1].y - y) < same;
                        int room = Mathf.Clamp(Mathf.FloorToInt((level ? 100 : Room(column, y)) / C + 0.05f), 0, 127);
                        // a board nobody can reach (inside a closed cupboard) is no place to put anything
                        if (board && !level && !openAt(new Vector3(x0 + (i + 0.5f) * C, y + 0.075f, z0 + (k + 0.5f) * C)) && !openAt(new Vector3(x0 + (i + 0.5f) * C, y + 0.125f, z0 + (k + 0.5f) * C))) room = 0;
                        cells[k * nx + i] = (byte)(room | (board ? 128 : 0));
                    }
                if (!HasRoom(cells, nx, nz)) continue;
                tops.Add(new SidDecorTop { y = y, x0 = x0, z0 = z0, nx = nx, nz = nz, cells = cells });      // (the whole footprint: a bookcase's sides bound its shelves)
            }
            tops.Sort((p, q) => q.cells.Count(c => SidDecorTop.Free(c, 0.3f)).CompareTo(p.cells.Count(c => SidDecorTop.Free(c, 0.3f))));   // the main top first
            return tops;
        }

        /// <summary>Is there a clear MinA x MinB patch (either way round) somewhere?</summary>
        static bool HasRoom(byte[] cells, int nx, int nz)
        {
            int a = Mathf.RoundToInt(MinA / SidDecorTop.Cell), b = Mathf.RoundToInt(MinB / SidDecorTop.Cell);
            bool Patch(int w, int d)
            {
                for (int k = 0; k + d <= nz; k++)
                    for (int i = 0; i + w <= nx; i++)
                    {
                        bool ok = true;
                        for (int z = 0; z < d && ok; z++) for (int x = 0; x < w && ok; x++) ok = SidDecorTop.Free(cells[(k + z) * nx + i + x], MinRoom);
                        if (ok) return true;
                    }
                return false;
            }
            return Patch(a, b) || Patch(b, a);
        }
    }
}
