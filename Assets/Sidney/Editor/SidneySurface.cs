using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEditor;
using SidneyHarbor.Game;

namespace SidneyHarbor.EditorTools
{
    /// <summary>v0.7 street surface: a clean new layer of road, kerbs and pavement laid over the old town
    /// ground (planned by Tools/art_scripts/town/plan_surface.py into Town/Generated/surface_plan.bytes).
    /// Roads sit a little lower than raised kerbs and pavements so it's always clear what is street and
    /// what is sidewalk; the old raised parking lots become paved plazas; holes in the old road mesh are
    /// covered; and the Beacon roundabout gets a proper round island with a ring road all the way round.</summary>
    public static class SidneySurface
    {
        /// <summary>Surface classes.  Verge (Nov 2026 narrower streets): the grass strip a pavement left behind when it moved in
        /// towards the street with its kerb, between the pavement and the gardens.</summary>
        public const byte None = 0, Road = 1, Kerb = 2, Pave = 3, Round = 4, Verge = 5;
        public const float RoadY = 0.06f, KerbY = 0.19f, PaveY = 0.18f, VergeY = 0.165f;
        public static readonly Vector3 RbCenter = new Vector3(-26, 0, 0);
        public const float RbIsland = 4.6f, RbRoad = 10.6f, RbKerb = 10.9f, RbZone = 12.75f, RbOuter = 13.0f;
        /// <summary>The pavement behind the kerb in the scanned plan: 2.25 m (nine cells) along every residential street.
        /// Narrowing keeps it this wide.</summary>
        public const float SidewalkWidth = 2.25f;
        /// <summary>The largest pocket of unclassified cells (at 0.25 m) that counts as a seam of the scan.</summary>
        const int SeamCells = 4;
        public const string PlanPath = "Assets/Sidney/Town/Generated/surface_plan.bytes", FrontagePath = "Assets/Sidney/Town/Generated/frontage_plan.bytes";
        public static List<string> Log = new List<string>();

        static byte[] plan, wide; static float x0, z0, res; static int nx, nz;
        /// <summary>What narrowing changed (cells): road and kerb given back, pavement, verge, paved verge.</summary>
        public static string NarrowSummary = "";

        /// <summary>The scanned plan (Tools/art_scripts/town/plan_surface.py, the old town's widths) narrowed to the street
        /// widths in sidney_cozy.json (<see cref="Narrow"/>).  Every editor pass that asks what surface is where gets the
        /// narrowed answer.</summary>
        public static bool Load()
        {
            if (plan != null) return true;
            var path = PlanPath;
            if (!File.Exists(path)) { Log.Add("surface plan missing"); return false; }
            var b = File.ReadAllBytes(path);
            if (b.Length < 24 || b[0] != 'S' || b[1] != 'U') { Log.Add("surface plan bad header"); return false; }
            x0 = BitConverter.ToSingle(b, 4); z0 = BitConverter.ToSingle(b, 8); res = BitConverter.ToSingle(b, 12);
            nx = BitConverter.ToInt32(b, 16); nz = BitConverter.ToInt32(b, 20);
            var scanned = new byte[nx * nz]; Array.Copy(b, 24, scanned, 0, scanned.Length);
            wide = SidneyInfillStreets.ApplyPlan(scanned, x0, z0, res, nx);
            plan = Narrow(wide);
            return true;
        }
        /// <summary>Forget the loaded plan (after the data changed).</summary>
        public static void Reload() { plan = wide = null; mouths = null; Load(); }
        /// <summary>Class under a point before narrowing (the scanned plan with the streets and parks added since,
        /// SidneyInfillStreets.ApplyPlan): for reports.</summary>
        public static byte ScannedAt(Vector3 p)
        {
            if (!Load()) return None;
            int i = Mathf.FloorToInt((p.x - x0) / res), j = Mathf.FloorToInt((p.z - z0) / res);
            return i < 0 || j < 0 || i >= nx || j >= nz ? None : wide[j * nx + i];
        }
        /// <summary>Write the narrowed plan in the scanned plan's layout (for previews and checks).</summary>
        public static void WritePlan(string path)
        {
            if (!Load()) return;
            var head = new byte[24]; Array.Copy(File.ReadAllBytes(PlanPath), head, 24);
            using (var f = File.Create(path)) { f.Write(head, 0, 24); f.Write(plan, 0, plan.Length); }
        }

        // ------------------------------------------------------------ narrower streets (Nov 2026)
        /// <summary>Narrow every street of the scanned plan.  Each kerb moves in towards the street by the street's kerb inset
        /// (sidney_cozy.json traffic.kerbInset; Beacon Avenue beaconKerbInset), and the pavement moves in with it, the
        /// same width as before (<see cref="SidewalkWidth"/>, as a whole section: kerb, then pavement).  The strip the
        /// pavement leaves behind becomes a grass verge where a garden lies behind it, and stays paved where paving
        /// continues behind it: a plaza, a shop forecourt, or a front path or driveway of the old ground
        /// (frontage_plan.bytes, Tools/art_scripts/town/plan_frontage.py), so every path still reaches the pavement.
        /// Streets run along x or z, so a kerb moves along x by the inset of the north-south street beside it and along z
        /// by the east-west street's: corners stay square.  Road ends at the edge of town (no kerb) stay where they are.</summary>
        static byte[] Narrow(byte[] old)
        {
            SidCozyData.Load();
            int n = nx * nz;
            var outp = (byte[])old.Clone();
            // the streets: east-west (along x) and north-south (along z) runs of the graph with their insets, in cells
            var ew = new List<(float z, float xa, float xb, int cells)>(); var ns = new List<(float x, float za, float zb, int cells)>();
            foreach (var (a, b) in SidCozyData.Edges)
            {
                var pa = SidCozyData.Nodes[a]; var pb = SidCozyData.Nodes[b];
                int cells = Mathf.RoundToInt(SidTraffic.KerbInset(a, b) / res);
                if (Mathf.Abs(pb.x - pa.x) >= Mathf.Abs(pb.z - pa.z)) ew.Add(((pa.z + pb.z) / 2, Mathf.Min(pa.x, pb.x), Mathf.Max(pa.x, pb.x), cells));
                else ns.Add(((pa.x + pb.x) / 2, Mathf.Min(pa.z, pb.z), Mathf.Max(pa.z, pb.z), cells));
            }
            if (ew.Count + ns.Count == 0 || ew.All(e => e.cells == 0) && ns.All(e => e.cells == 0)) { NarrowSummary = "no kerb insets: plan as scanned"; return outp; }
            // the inset across z (from the nearest east-west street) and across x (nearest north-south street) of a cell
            int InsetZ(int i, int j)
            {
                float x = x0 + (i + .5f) * res, z = z0 + (j + .5f) * res, best = float.MaxValue; int cells = 0;
                foreach (var e in ew) { float d = Mathf.Abs(z - e.z) + Mathf.Max(0, Mathf.Max(e.xa - x, x - e.xb)); if (d < best) { best = d; cells = e.cells; } }
                return cells;
            }
            int InsetX(int i, int j)
            {
                float x = x0 + (i + .5f) * res, z = z0 + (j + .5f) * res, best = float.MaxValue; int cells = 0;
                foreach (var e in ns) { float d = Mathf.Abs(x - e.x) + Mathf.Max(0, Mathf.Max(e.za - z, z - e.zb)); if (d < best) { best = d; cells = e.cells; } }
                return cells;
            }
            bool IsRoadCell(byte c) => c == Road || c == Kerb;
            byte Old(int i, int j) => i < 0 || j < 0 || i >= nx || j >= nz ? None : old[j * nx + i];
            // where the road meets raised ground: the pavement, and the ground next to a kerb (a road end against a lawn).
            // A road that simply stops at the edge of the scan (no kerb) has no such edge, and does not move.
            var edge = new bool[n];
            for (int j = 0; j < nz; j++)
                for (int i = 0; i < nx; i++)
                {
                    byte c = old[j * nx + i];
                    if (c == Pave) { edge[j * nx + i] = true; continue; }
                    if (c != None) continue;
                    for (int dj = -1; dj <= 1 && !edge[j * nx + i]; dj++)
                        for (int di = -1; di <= 1; di++) if (Old(i + di, j + dj) == Kerb) { edge[j * nx + i] = true; break; }
                }
            var edgeSum = Sums(edge);
            // the new road: every road cell farther from that edge than the street's inset (a box: square corners)
            var road = new bool[n]; var freed = new bool[n];
            int roadBefore = 0, roadAfter = 0;
            for (int j = 0; j < nz; j++)
                for (int i = 0; i < nx; i++)
                {
                    int k = j * nx + i;
                    if (!IsRoadCell(old[k])) continue;
                    roadBefore++;
                    int ax = InsetX(i, j), az = InsetZ(i, j);
                    if (Any(edgeSum, i - ax, j - az, i + ax, j + az)) freed[k] = true;
                    else { road[k] = true; roadAfter++; }
                }
            var roadSum = Sums(road);
            bool hardOk = LoadFrontage(out var hard);
            int kerbs = 0, paved = 0, verge = 0, kept = 0;
            int reach = Mathf.CeilToInt((SidewalkWidth + 2f) / res) + 2;
            int widthCells = Mathf.RoundToInt(SidewalkWidth / res);
            for (int j = 0; j < nz; j++)
                for (int i = 0; i < nx; i++)
                {
                    int k = j * nx + i;
                    if (road[k])
                    {
                        // a kerb where the road now meets the pavement (the freed strip or the old raised edge)
                        bool kerb = false;
                        for (int dj = -1; dj <= 1 && !kerb; dj++)
                            for (int di = -1; di <= 1; di++)
                            {
                                int ii = i + di, jj = j + dj;
                                if (ii < 0 || jj < 0 || ii >= nx || jj >= nz) continue;
                                int q = jj * nx + ii;
                                if (!road[q] && (freed[q] || edge[q])) { kerb = true; break; }
                            }
                        outp[k] = kerb ? Kerb : Road; if (kerb) kerbs++;
                        continue;
                    }
                    if (!freed[k] && old[k] != Pave) continue;
                    // Chebyshev distance (cells) to the new road
                    int d = 0;
                    while (d <= reach && !Any(roadSum, i - d, j - d, i + d, j + d)) d++;
                    if (d > reach) { if (freed[k]) outp[k] = Pave; continue; }
                    if (d <= widthCells) { outp[k] = Pave; paved++; continue; }
                    if (old[k] != Pave) { outp[k] = Pave; continue; }
                    // which way the road is, and how far the pavement in front of this cell moved
                    // the ring of cells at that distance: the side holding more than its corner cell faces the road (a cell
                    // diagonal to a street corner only meets the road at a corner of the ring)
                    int left = Count(roadSum, i - d, j - d, i - d, j + d), right = Count(roadSum, i + d, j - d, i + d, j + d);
                    int down = Count(roadSum, i - d, j - d, i + d, j - d), up = Count(roadSum, i - d, j + d, i + d, j + d);
                    int sx = left > 1 && left >= right ? -1 : right > 1 ? 1 : 0, sz = down > 1 && down >= up ? -1 : up > 1 ? 1 : 0;
                    if (sx == 0 && sz == 0) { sx = left > 0 ? -1 : right > 0 ? 1 : 0; sz = down > 0 ? -1 : up > 0 ? 1 : 0; }
                    int moved = Math.Max(sx != 0 ? InsetX(i, j) : 0, sz != 0 ? InsetZ(i, j) : 0);
                    if (d > widthCells + moved) continue;               // pavement beyond the band (a plaza): unchanged
                    // the strip left behind: grass where a garden lies behind it, paved where paving goes on
                    bool grass = false, decided = false;
                    for (int s = 1; s <= moved + 2 && !decided; s++)
                    {
                        int ii = i - sx * s, jj = j - sz * s;
                        byte c = Old(ii, jj);
                        if (c == Pave || c == Road || c == Kerb || c == Round) continue;
                        decided = true;
                        grass = !(hardOk && ii >= 0 && jj >= 0 && ii < nx && jj < nz && hard[jj * nx + ii]);
                    }
                    if (grass) { outp[k] = Verge; verge++; } else { outp[k] = Pave; kept++; }
                }
            // a pocket of a few unclassified cells left between the old kerb and the paving (the scan's seams, such as the three
            // cells where Beacon Avenue's old kerb met the roundabout) is paved with the pavement round it, so no hole shows
            // where a pavement moved
            int holes = 0;
            var pocket = new List<int>();
            for (int k = 0; k < n; k++)
            {
                if (!edge[k] || outp[k] != None) continue;
                pocket.Clear(); pocket.Add(k); bool closed = true, paving = false;
                for (int q = 0; q < pocket.Count && closed; q++)
                {
                    int i = pocket[q] % nx, j = pocket[q] / nx;
                    if (i == 0 || j == 0 || i == nx - 1 || j == nz - 1) { closed = false; break; }
                    foreach (int next in new[] { pocket[q] - 1, pocket[q] + 1, pocket[q] - nx, pocket[q] + nx })
                    {
                        if (outp[next] == Pave) paving = true;
                        if (outp[next] == None && !pocket.Contains(next)) pocket.Add(next);
                    }
                    closed = pocket.Count <= SeamCells;
                }
                if (!closed || !paving) continue;
                foreach (int q in pocket) outp[q] = Pave;
                holes += pocket.Count;
            }
            NarrowSummary = "road cells " + roadBefore + " -> " + roadAfter + ", kerb cells " + kerbs + ", pavement band cells " + paved +
                ", verge cells " + verge + ", strip cells kept paved (path, driveway or plaza behind) " + kept + ", seam cells paved " + holes + (hardOk ? "" : " (frontage plan missing)");
            return outp;
        }

        /// <summary>Summed-area table of a mask: (nx + 1) x (nz + 1).</summary>
        static int[] Sums(bool[] m)
        {
            var s = new int[(nx + 1) * (nz + 1)]; int w = nx + 1;
            for (int j = 0; j < nz; j++)
            {
                int row = 0;
                for (int i = 0; i < nx; i++) { row += m[j * nx + i] ? 1 : 0; s[(j + 1) * w + i + 1] = s[j * w + i + 1] + row; }
            }
            return s;
        }
        /// <summary>Any cell of the mask in the box [i0..i1] x [j0..j1] (clipped to the plan).</summary>
        static bool Any(int[] s, int i0, int j0, int i1, int j1) => Count(s, i0, j0, i1, j1) > 0;
        /// <summary>Cells of the mask in the box [i0..i1] x [j0..j1] (clipped to the plan).</summary>
        static int Count(int[] s, int i0, int j0, int i1, int j1)
        {
            i0 = Math.Max(i0, 0); j0 = Math.Max(j0, 0); i1 = Math.Min(i1, nx - 1); j1 = Math.Min(j1, nz - 1);
            if (i0 > i1 || j0 > j1) return 0;
            int w = nx + 1;
            return s[(j1 + 1) * w + i1 + 1] - s[j0 * w + i1 + 1] - s[(j1 + 1) * w + i0] + s[j0 * w + i0];
        }
        static bool LoadFrontage(out bool[] hard)
        {
            hard = null;
            if (!File.Exists(FrontagePath)) { Log.Add("frontage plan missing: the verge is grass everywhere"); return false; }
            byte[] b;
            using (var gz = new System.IO.Compression.GZipStream(File.OpenRead(FrontagePath), System.IO.Compression.CompressionMode.Decompress))
            using (var ms = new MemoryStream()) { gz.CopyTo(ms); b = ms.ToArray(); }
            if (b.Length != 24 + nx * nz || b[0] != 'F' || BitConverter.ToInt32(b, 16) != nx || BitConverter.ToInt32(b, 20) != nz) { Log.Add("frontage plan does not match the surface plan"); return false; }
            hard = new bool[nx * nz];
            for (int k = 0; k < hard.Length; k++) hard[k] = b[24 + k] != 0;
            return true;
        }

        static byte At(int i, int j) => i < 0 || j < 0 || i >= nx || j >= nz ? None : plan[j * nx + i];
        /// <summary>Surface class under a world point (the roundabout is answered analytically).</summary>
        public static byte ClassAt(Vector3 p)
        {
            if (!Load()) return None;
            float r = Vector2.Distance(new Vector2(p.x, p.z), new Vector2(RbCenter.x, RbCenter.z));
            if (r < RbZone)
            {
                if (r < RbIsland) return Kerb;          // the island counts as 'not road, not pavement'
                if (r < RbRoad) return Road;
                byte street = MouthClass(p);
                return street != None ? street : r < RbKerb ? Kerb : Pave;
            }
            return At(Mathf.FloorToInt((p.x - x0) / res), Mathf.FloorToInt((p.z - z0) / res));
        }
        public static bool IsRoad(Vector3 p) { var c = ClassAt(p); return c == Road || c == Kerb && !InIsland(p); }
        public static bool InIsland(Vector3 p) => Vector2.Distance(new Vector2(p.x, p.z), new Vector2(RbCenter.x, RbCenter.z)) < RbIsland;
        /// <summary>Top of the new surface at a point, or NaN where the old ground shows.</summary>
        public static float Top(Vector3 p)
        {
            switch (ClassAt(p)) { case Road: return RoadY; case Kerb: return InIsland(p) ? float.NaN : KerbY; case Pave: return PaveY; case Verge: return VergeY; default: return float.NaN; }
        }
        /// <summary>A street running into the roundabout: which way it leaves (outward), and across it (along side, from the
        /// ring's centre) its two kerb faces and the width of its kerb, all read from the plan just outside the ring.</summary>
        struct Mouth { public Vector3 outward, side; public float lo, hi, kerb; }
        static List<Mouth> mouths;
        /// <summary>The streets that meet the ring (they run along x or z).  Each one's road and kerbs carry straight on over the
        /// ring's outer band until they meet the ring road and its kerb: the mesh (Roundabout) and ClassAt share this one
        /// outline, so the kerb has no gap and the carriageway keeps its width up to the ring (ST-5).</summary>
        static List<Mouth> Mouths()
        {
            if (mouths != null) return mouths;
            mouths = new List<Mouth>();
            byte Cell(Vector3 q) => At(Mathf.FloorToInt((q.x - x0) / res), Mathf.FloorToInt((q.z - z0) / res));
            foreach (var outward in new[] { Vector3.left, Vector3.right, Vector3.forward, Vector3.back })
            {
                var side = Mathf.Abs(outward.x) > 0.5f ? Vector3.forward : Vector3.right;
                var from = RbCenter + outward * (RbZone + 0.6f);
                if (Cell(from + side * res / 2) != Road) continue;
                float Face(int s, out float kerb)
                {
                    int k = 0; while (k < 100 && Cell(from + side * (s * (k + 0.5f) * res)) == Road) k++;
                    int wide = 0; while (wide < 8 && Cell(from + side * (s * (k + wide + 0.5f) * res)) == Kerb) wide++;
                    kerb = Mathf.Max(1, wide) * res;
                    return s * k * res;
                }
                float hi = Face(1, out float kerbHi), lo = Face(-1, out float kerbLo);
                mouths.Add(new Mouth { outward = outward, side = side, lo = lo, hi = hi, kerb = Mathf.Max(kerbLo, kerbHi) });
            }
            return mouths;
        }
        /// <summary>Road or Kerb where a street crosses the ring's outer band, None elsewhere on it.</summary>
        static byte MouthClass(Vector3 p)
        {
            foreach (var m in Mouths())
            {
                if (Vector3.Dot(p - RbCenter, m.outward) <= 0) continue;
                float t = Vector3.Dot(p - RbCenter, m.side);
                if (t > m.lo && t < m.hi) return Road;
                if (t > m.lo - m.kerb && t < m.hi + m.kerb) return Kerb;
            }
            return None;
        }

        // ------------------------------------------------------------ mesh building
        class Builder
        {
            public readonly List<Vector3> v = new List<Vector3>(); public readonly List<Vector3> n = new List<Vector3>();
            public readonly List<Vector2> uv = new List<Vector2>(); public readonly List<Color> c = new List<Color>(); public readonly List<int> t = new List<int>();
            public Color tint = Color.white;
            public void Quad(Vector3 a, Vector3 b, Vector3 cc, Vector3 d, Vector3 normal, bool wall = false)
            {
                int i = v.Count;
                foreach (var p in new[] { a, b, cc, d })
                {
                    v.Add(p); n.Add(normal); c.Add(tint);
                    uv.Add(wall ? new Vector2((p.x + p.z) * 0.5f, p.y * 0.5f) : new Vector2(p.x * 0.25f, p.z * 0.25f));
                }
                // wind so the face looks along +normal
                var cr = Vector3.Cross(b - a, cc - a);
                if (Vector3.Dot(cr, normal) >= 0) t.AddRange(new[] { i, i + 1, i + 2, i, i + 2, i + 3 });
                else t.AddRange(new[] { i, i + 2, i + 1, i, i + 3, i + 2 });
            }
            /// <summary>A flat convex polygon at height y, facing up.</summary>
            public void Flat(List<Vector3> p, float y)
            {
                if (p.Count < 3) return;
                int i = v.Count;
                foreach (var q in p) { v.Add(new Vector3(q.x, y, q.z)); n.Add(Vector3.up); c.Add(tint); uv.Add(new Vector2(q.x * 0.25f, q.z * 0.25f)); }
                float turn = 0;
                for (int k = 1; k + 1 < p.Count; k++) turn += Vector3.Cross(p[k] - p[0], p[k + 1] - p[0]).y;
                for (int k = 1; k + 1 < p.Count; k++) t.AddRange(turn >= 0 ? new[] { i, i + k, i + k + 1 } : new[] { i, i + k + 1, i + k });
            }
            public Mesh ToMesh(string name, Mesh m = null)
            {
                if (m) m.Clear();
                else m = new Mesh { name = name, indexFormat = IndexFormat.UInt32 };
                m.SetVertices(v); m.SetNormals(n); m.SetUVs(0, uv); m.SetColors(c); m.SetTriangles(t, 0);
                m.RecalculateTangents(); m.RecalculateBounds();
                return m;
            }
        }

        static float Height(byte c) => c == Road ? RoadY : c == Kerb ? KerbY : c == Pave ? PaveY : c == Verge ? VergeY : -0.06f;

        public static void Build(Transform root)
        {
            Log.Clear();
            if (!Load()) return;
            var parent = new GameObject("Street surface").transform; parent.SetParent(root);
            Directory.CreateDirectory("Assets/Sidney/Town/Generated/Surface");
            foreach (var f in Directory.GetFiles("Assets/Sidney/Town/Generated/Surface", "*.asset")) AssetDatabase.DeleteAsset(f.Replace('\\', '/'));
            Tiles(parent, null);
            Roundabout(parent, new Dictionary<byte, Material> { [Road] = Mat("M_StreetRoad"), [Kerb] = Mat("M_StreetKerb"), [Pave] = Mat("M_StreetPave") });
            LaneLines(parent);
            Log.Add("narrower streets: " + NarrowSummary);
        }

        internal static void Tiles(Transform parent, List<Rect> bounds)
        {
            var mats = new Dictionary<byte, Material> { [Road] = Mat("M_StreetRoad"), [Kerb] = Mat("M_StreetKerb"), [Pave] = Mat("M_StreetPave"), [Verge] = SidneyCozyTown.Mat("M_Grass") };
            const int Tile = 256;          // 64 m tiles: culling + one collider each
            int meshes = 0, quads = 0;
            for (int tj = 0; tj < nz; tj += Tile)
                for (int ti = 0; ti < nx; ti += Tile)
                {
                    var area = new Rect(x0 + ti * res, z0 + tj * res, Tile * res, Tile * res);
                    if (bounds != null && !bounds.Any(r => r.Overlaps(area))) continue;
                    foreach (var cls in new[] { Road, Kerb, Pave, Verge })
                    {
                        var b = new Builder();
                        quads += Greedy(b, cls, ti, tj, Math.Min(ti + Tile, nx), Math.Min(tj + Tile, nz));
                        string name = "Surface_" + cls + "_" + ti + "_" + tj;
                        string path = "Assets/Sidney/Town/Generated/Surface/" + name + ".asset";
                        var old = parent.Find(name);
                        if (b.t.Count == 0)
                        {
                            if (old) { UnityEngine.Object.DestroyImmediate(old.gameObject); AssetDatabase.DeleteAsset(path); }
                            continue;
                        }
                        var saved = AssetDatabase.LoadAssetAtPath<Mesh>(path);
                        var mesh = b.ToMesh(name, saved);
                        if (saved) EditorUtility.SetDirty(saved);
                        else AssetDatabase.CreateAsset(mesh, path);
                        if (old) { old.GetComponent<MeshFilter>().sharedMesh = mesh; var collider = old.GetComponent<MeshCollider>(); collider.sharedMesh = null; collider.sharedMesh = mesh; }
                        else Add(parent, mesh, mats[cls]);
                        meshes++;
                    }
                }
            Log.Add("surface meshes " + meshes + " quads " + quads);
        }

        internal static Material Mat(string name)
        {
            // cozy toy palette: soft blue-grey road, pale stone kerbs, warm cream pavers (matches the references)
            string path = SidneyMaterials.Folder + "/" + name + ".mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!m) { m = new Material(Shader.Find("Sidney/Lit")); AssetDatabase.CreateAsset(m, path); }
            m.shader = Shader.Find("Sidney/Lit");
            string tex = name == "M_StreetRoad" ? "T_Asphalt_D" : name == "M_StreetKerb" ? "T_ConcreteSmooth_D" : "T_Cobble_D";
            string nrm = name == "M_StreetRoad" ? "T_Asphalt_N" : name == "M_StreetKerb" ? "T_ConcreteSmooth_N" : "T_Cobble_N";
            m.SetTexture("_MainTex", SidneyMaterials.FindTexture(tex)); m.SetColor("_Color", Color.white);
            var n = SidneyMaterials.FindTexture(nrm); m.SetTexture("_BumpMap", n); m.SetFloat("_BumpScale", n ? 0.6f : 0);
            m.SetFloat("_Glossiness", name == "M_StreetRoad" ? 0.25f : 0.15f); m.SetFloat("_Metallic", 0); m.SetFloat("_AOStrength", 1); m.SetFloat("_Macro", 0);
            string hex = name == "M_StreetRoad" ? "#7C8399" : name == "M_StreetKerb" ? "#F3EEE4" : "#EADCC6";
            ColorUtility.TryParseHtmlString(hex, out var c); c.a = name == "M_StreetRoad" ? 0.88f : 0.8f;
            m.SetColor("_CozyColor", c); m.SetFloat("_Lift", 0.1f); m.SetFloat("_Detail", name == "M_StreetPave" ? 0.45f : 0.25f);
            m.SetFloat("_Sat", 1.15f); m.SetFloat("_Fill", 0.1f); m.SetFloat("_Rim", 0.05f);
            // Update 2.0 rain: road and pavement collect small puddles (SidWeather / Sidney/Lit); the kerbs do not
            m.SetFloat("_Puddles", name == "M_StreetRoad" ? 1f : name == "M_StreetPave" ? .8f : 0f);
            m.enableInstancing = true;
            EditorUtility.SetDirty(m);
            return m;
        }

        static void Add(Transform parent, Mesh mesh, Material mat)
        {
            var go = new GameObject(mesh.name); go.transform.SetParent(parent);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>(); mr.sharedMaterial = mat; mr.shadowCastingMode = ShadowCastingMode.Off; mr.reflectionProbeUsage = ReflectionProbeUsage.Off;
            go.AddComponent<MeshCollider>().sharedMesh = mesh;
            GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.BatchingStatic | StaticEditorFlags.OccludeeStatic);
        }

        /// <summary>Greedy rectangles of one class (top faces) plus the vertical faces wherever a
        /// neighbour sits lower.  Returns the number of top quads.</summary>
        static int Greedy(Builder b, byte cls, int i0, int j0, int i1, int j1)
        {
            float h = Height(cls);
            int w = i1 - i0, hgt = j1 - j0;
            var used = new bool[w * hgt];
            int count = 0;
            for (int j = j0; j < j1; j++)
                for (int i = i0; i < i1; i++)
                {
                    if (used[(j - j0) * w + (i - i0)] || At(i, j) != cls) continue;
                    int ie = i; while (ie + 1 < i1 && At(ie + 1, j) == cls && !used[(j - j0) * w + (ie + 1 - i0)]) ie++;
                    int je = j;
                    while (je + 1 < j1)
                    {
                        bool ok = true;
                        for (int k = i; k <= ie && ok; k++) ok = At(k, je + 1) == cls && !used[(je + 1 - j0) * w + (k - i0)];
                        if (!ok) break; je++;
                    }
                    for (int jj = j; jj <= je; jj++) for (int k = i; k <= ie; k++) used[(jj - j0) * w + (k - i0)] = true;
                    float xa = x0 + i * res, xb = x0 + (ie + 1) * res, za = z0 + j * res, zb = z0 + (je + 1) * res;
                    b.Quad(new Vector3(xa, h, za), new Vector3(xa, h, zb), new Vector3(xb, h, zb), new Vector3(xb, h, za), Vector3.up);
                    count++;
                }
            // side faces: merged runs along each cell edge where the neighbour is lower
            // (a run is broken wherever the neighbour's height changes, so every face reaches exactly down to it)
            float Lower(int i, int j) { float lo = Height(At(i, j)); return lo < h - 0.001f ? lo : float.NaN; }
            for (int j = j0; j < j1; j++)
                foreach (var dj in new[] { -1, 1 })
                {
                    int run = -1; float runLo = 0;
                    for (int i = i0; i <= i1; i++)
                    {
                        float lo = i < i1 && At(i, j) == cls ? Lower(i, j + dj) : float.NaN;
                        bool edge = !float.IsNaN(lo);
                        if (run >= 0 && (!edge || lo != runLo))
                        {
                            float z = z0 + (dj > 0 ? j + 1 : j) * res;
                            b.Quad(new Vector3(x0 + run * res, h, z), new Vector3(x0 + i * res, h, z), new Vector3(x0 + i * res, runLo, z), new Vector3(x0 + run * res, runLo, z), new Vector3(0, 0, dj), true);
                            run = -1;
                        }
                        if (edge && run < 0) { run = i; runLo = lo; }
                    }
                }
            for (int i = i0; i < i1; i++)
                foreach (var di in new[] { -1, 1 })
                {
                    int run = -1; float runLo = 0;
                    for (int j = j0; j <= j1; j++)
                    {
                        float lo = j < j1 && At(i, j) == cls ? Lower(i + di, j) : float.NaN;
                        bool edge = !float.IsNaN(lo);
                        if (run >= 0 && (!edge || lo != runLo))
                        {
                            float x = x0 + (di > 0 ? i + 1 : i) * res;
                            b.Quad(new Vector3(x, h, z0 + run * res), new Vector3(x, h, z0 + j * res), new Vector3(x, runLo, z0 + j * res), new Vector3(x, runLo, z0 + run * res), new Vector3(di, 0, 0), true);
                            run = -1;
                        }
                        if (edge && run < 0) { run = j; runLo = lo; }
                    }
                }
            return count;
        }

        // ------------------------------------------------------------ the roundabout
        static void Roundabout(Transform parent, Dictionary<byte, Material> mats)
        {
            var road = new Builder(); var kerb = new Builder(); var pave = new Builder(); var grass = new Builder();
            const int N = 96;
            var c = RbCenter;
            Vector3 P(float a, float r, float y) => new Vector3(c.x + Mathf.Cos(a) * r, y, c.z + Mathf.Sin(a) * r);
            const float IslandY = 0.3f, MoundY = 0.62f;
            // The band outside the ring road, cut along the kerb lines of the streets that run into it: road between them, their
            // kerbs carried on to the ring's own kerb (with the face down to the road), the ring's kerb and pavement elsewhere.
            void Band(float a0, float a1, float inner, float outer, Builder own, float ownY, Vector3 outward)
            {
                var rest = new List<List<Vector3>> { new List<Vector3> { P(a0, inner, 0), P(a1, inner, 0), P(a1, outer, 0), P(a0, outer, 0) } };
                foreach (var m in Mouths())
                {
                    if (Vector3.Dot(outward, m.outward) <= 0) continue;
                    var left = new List<List<Vector3>>();
                    foreach (var piece in rest)
                    {
                        var street = Clip(Clip(piece, m.side, m.hi), -m.side, -m.lo);
                        road.Flat(street, RoadY);
                        foreach (var (face, to) in new[] { (m.hi, 1), (m.lo, -1) })
                        {
                            var away = m.side * to; float d = face * to;
                            kerb.Flat(Clip(Clip(piece, -away, -d), away, d + m.kerb), KerbY);
                            left.Add(Clip(piece, -away, -(d + m.kerb)));
                            var line = street.Where(q => Mathf.Abs(Vector3.Dot(q - c, away) - d) < 0.001f).ToList();
                            if (line.Count < 2) continue;
                            Vector3 p0 = line[0], p1 = line.OrderByDescending(q => (q - p0).sqrMagnitude).First();
                            kerb.Quad(Up(p0, KerbY), Up(p1, KerbY), Up(p1, RoadY), Up(p0, RoadY), -away, true);
                        }
                    }
                    rest = left;
                }
                foreach (var piece in rest) own.Flat(piece, ownY);
            }
            // the ring kerb's face towards the road, left open where a street comes in
            void Face(Vector3 p0, Vector3 p1, Vector3 outward)
            {
                var open = Mouths().Where(m => Vector3.Dot(outward, m.outward) > 0).ToList();
                var cuts = new List<float> { 0, 1 };
                foreach (var m in open)
                    foreach (float face in new[] { m.lo, m.hi })
                    {
                        float d0 = Vector3.Dot(p0 - c, m.side) - face, d1 = Vector3.Dot(p1 - c, m.side) - face;
                        if (d0 * d1 < 0) cuts.Add(d0 / (d0 - d1));
                    }
                cuts.Sort();
                for (int i = 0; i + 1 < cuts.Count; i++)
                {
                    if (cuts[i + 1] - cuts[i] < 0.0001f) continue;
                    Vector3 q0 = Vector3.Lerp(p0, p1, cuts[i]), q1 = Vector3.Lerp(p0, p1, cuts[i + 1]);
                    if (MouthClass((q0 + q1) / 2) == Road) continue;
                    kerb.Quad(Up(q0, KerbY), Up(q1, KerbY), Up(q1, RoadY), Up(q0, RoadY), -outward, true);
                }
            }
            static Vector3 Up(Vector3 p, float y) => new Vector3(p.x, y, p.z);
            for (int k = 0; k < N; k++)
            {
                float a0 = k * Mathf.PI * 2 / N, a1 = (k + 1) * Mathf.PI * 2 / N, am = (a0 + a1) / 2;
                var outward = new Vector3(Mathf.Cos(am), 0, Mathf.Sin(am));
                // island: stone kerb ring, then grass, then a raised flower mound round the clock
                kerb.Quad(P(a0, RbIsland - 0.35f, KerbY + 0.05f), P(a1, RbIsland - 0.35f, KerbY + 0.05f), P(a1, RbIsland, KerbY + 0.05f), P(a0, RbIsland, KerbY + 0.05f), Vector3.up);
                kerb.Quad(P(a0, RbIsland, KerbY + 0.05f), P(a1, RbIsland, KerbY + 0.05f), P(a1, RbIsland, RoadY), P(a0, RbIsland, RoadY), outward, true);
                grass.Quad(P(a0, RbIsland - 0.35f, IslandY), P(a1, RbIsland - 0.35f, IslandY), P(a1, 2.6f, IslandY), P(a0, 2.6f, IslandY), Vector3.up);
                grass.Quad(P(a0, RbIsland - 0.35f, IslandY), P(a1, RbIsland - 0.35f, IslandY), P(a1, RbIsland - 0.35f, KerbY + 0.05f), P(a0, RbIsland - 0.35f, KerbY + 0.05f), outward, true);
                grass.Quad(P(a0, 2.6f, IslandY), P(a1, 2.6f, IslandY), P(a1, 2.2f, MoundY), P(a0, 2.2f, MoundY), (Vector3.up + outward).normalized);
                grass.Quad(P(a0, 2.2f, MoundY), P(a1, 2.2f, MoundY), P(a1, 0.01f, MoundY + 0.08f), P(a0, 0.01f, MoundY + 0.08f), Vector3.up);
                // ring road, then its kerb and pavement, open where a street comes in
                road.Quad(P(a0, RbIsland, RoadY), P(a1, RbIsland, RoadY), P(a1, RbRoad, RoadY), P(a0, RbRoad, RoadY), Vector3.up);
                Band(a0, a1, RbRoad, RbKerb, kerb, KerbY, outward);
                Band(a0, a1, RbKerb, RbOuter, pave, PaveY, outward);
                Face(P(a0, RbRoad, 0), P(a1, RbRoad, 0), outward);
            }
            road.tint = Color.white;
            foreach (var (b, m, name) in new[] { (road, mats[Road], "Roundabout road"), (kerb, mats[Kerb], "Roundabout kerbs"), (pave, mats[Pave], "Roundabout pavement"), (grass, SidneyCozyTown.Mat("M_Grass"), "Roundabout island") })
            {
                string id = name.Replace(" ", "_"), path = "Assets/Sidney/Town/Generated/Surface/" + id + ".asset";
                var saved = AssetDatabase.LoadAssetAtPath<Mesh>(path);
                var mesh = b.ToMesh(id, saved);
                if (saved) EditorUtility.SetDirty(saved); else AssetDatabase.CreateAsset(mesh, path);
                var old = parent.Find(id);
                if (old) { old.GetComponent<MeshFilter>().sharedMesh = mesh; var collider = old.GetComponent<MeshCollider>(); collider.sharedMesh = null; collider.sharedMesh = mesh; }
                else Add(parent, mesh, m);
            }
            Log.Add("roundabout: island r" + RbIsland + ", ring road to r" + RbRoad + "; streets into it: " +
                string.Join(", ", Mouths().Select(m => m.outward.ToString("F0") + " road " + m.lo + " to " + m.hi + " m, kerb " + m.kerb + " m")));
        }
        /// <summary>The part of a flat convex polygon where dot(p - RbCenter, normal) is at most d (empty if only an edge is left).</summary>
        static List<Vector3> Clip(List<Vector3> polygon, Vector3 normal, float d)
        {
            var kept = new List<Vector3>();
            void Keep(Vector3 p) { if (kept.Count == 0 || (kept[kept.Count - 1] - p).sqrMagnitude > 0.00000001f && (kept[0] - p).sqrMagnitude > 0.00000001f) kept.Add(p); }
            for (int i = 0; i < polygon.Count; i++)
            {
                var a = polygon[i]; var b = polygon[(i + 1) % polygon.Count];
                float da = Vector3.Dot(a - RbCenter, normal) - d, db = Vector3.Dot(b - RbCenter, normal) - d;
                if (da <= 0) Keep(a);
                if (da < 0 && db > 0 || da > 0 && db < 0) Keep(Vector3.Lerp(a, b, da / (da - db)));
            }
            float area = 0;
            for (int i = 1; i + 1 < kept.Count; i++) area += Mathf.Abs(Vector3.Cross(kept[i] - kept[0], kept[i + 1] - kept[0]).y);
            if (area < 0.00001f) kept.Clear();
            return kept;
        }

        /// <summary>The saved scene: lay the roundabout and the surface tiles round it again, in place, from the plan.
        /// Everything else of the street surface stays as it is.  Idempotent.</summary>
        internal static void RebuildRoundabout(Transform surface)
        {
            Tiles(surface, new List<Rect> { Rect.MinMaxRect(RbCenter.x - RbOuter, RbCenter.z - RbOuter, RbCenter.x + RbOuter, RbCenter.z + RbOuter) });
            Roundabout(surface, new Dictionary<byte, Material> { [Road] = Mat("M_StreetRoad"), [Kerb] = Mat("M_StreetKerb"), [Pave] = Mat("M_StreetPave") });
        }

        // ------------------------------------------------------------ lane markings
        /// <summary>Double yellow lines down Beacon Avenue, dashed white centre lines elsewhere (the old
        /// painted lines are under the new road).</summary>
        internal static void LaneLines(Transform parent)
        {
            SidCozyData.Load();
            var adj = new Dictionary<string, List<string>>();
            foreach (var (a, b) in SidCozyData.Edges)
            {
                if (!adj.ContainsKey(a)) adj[a] = new List<string>(); if (!adj.ContainsKey(b)) adj[b] = new List<string>();
                adj[a].Add(b); adj[b].Add(a);
            }
            var v = new List<Vector3>(); var col = new List<Color>(); var tri = new List<int>();
            void Strip(Vector3 p0, Vector3 p1, float width, Color cl)
            {
                var side = Vector3.Cross(Vector3.up, (p1 - p0).normalized) * width / 2;
                // quality pass: these quads were wound facing down, so back-face culling hid every lane line
                // in town; and 2 cm (not 1.2) above the asphalt keeps them clear of depth fighting further off
                int i = v.Count; float y = RoadY + 0.02f;
                foreach (var p in new[] { p0 - side, p0 + side, p1 + side, p1 - side }) { v.Add(new Vector3(p.x, y, p.z)); col.Add(cl); }
                tri.AddRange(new[] { i, i + 2, i + 1, i, i + 3, i + 2 });
            }
            var yellow = SidUI.Hex("#F6C945"); var white = SidUI.Hex("#F7F4EC");
            int n = 0;
            foreach (var (a, b) in SidCozyData.Edges)
            {
                var pa = SidCozyData.Nodes[a]; var pb = SidCozyData.Nodes[b]; var dir = (pb - pa).normalized; float L = Vector3.Distance(pa, pb);
                float sa = SidTraffic.CrosswalkStart(SidTraffic.CrossHalf(a, -dir, adj)) + SidTraffic.CrosswalkWidth + 1.5f;
                float sb = SidTraffic.CrosswalkStart(SidTraffic.CrossHalf(b, dir, adj)) + SidTraffic.CrosswalkWidth + 1.5f;
                if (adj[b].Count <= 1 && (pb - RbCenter).magnitude < 20) sb = (pb - RbCenter).magnitude > RbRoad ? 0 : RbRoad - (pb - RbCenter).magnitude + 1.5f;
                if (L - sa - sb < 2) continue;
                var side = Vector3.Cross(Vector3.up, dir);
                bool beacon = Mathf.Abs(pa.z) < 0.5f && Mathf.Abs(pb.z) < 0.5f;
                if (beacon) { Strip(pa + dir * sa + side * 0.13f, pb - dir * sb + side * 0.13f, 0.12f, yellow); Strip(pa + dir * sa - side * 0.13f, pb - dir * sb - side * 0.13f, 0.12f, yellow); }
                else for (float d = sa; d + 2.4f < L - sb; d += 5f) Strip(pa + dir * d, pa + dir * (d + 2.4f), 0.14f, white);
                n++;
            }
            var mesh = new Mesh { name = "Lane_lines", indexFormat = IndexFormat.UInt32 };
            mesh.SetVertices(v); mesh.SetColors(col); mesh.SetTriangles(tri, 0); mesh.SetUVs(0, v.Select(q => new Vector2(q.x, q.z)).ToList());
            mesh.RecalculateNormals(); mesh.RecalculateBounds();
            AssetDatabase.CreateAsset(mesh, "Assets/Sidney/Town/Generated/Surface/Lane_lines.asset");
            var go = new GameObject("Lane lines"); go.transform.SetParent(parent);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>(); mr.sharedMaterial = SidneyCozyTown.ToyMat("M_Zebra", Color.white); mr.shadowCastingMode = ShadowCastingMode.Off;
            Log.Add("lane lines on " + n + " street legs");
        }

        // ------------------------------------------------------------ helpers for the other passes
        /// <summary>Lift props that were authored on the old ground up onto the new surface.</summary>
        public static int LiftOntoSurface(params Transform[] roots)
        {
            int n = 0;
            foreach (var root in roots)
            {
                if (!root) continue;
                foreach (Transform t in root)
                {
                    float top = Top(t.position);
                    if (float.IsNaN(top)) continue;
                    var p = t.position;
                    if (p.y < top - 0.001f && p.y > top - 0.35f) { p.y = top; t.position = p; n++; }
                }
            }
            return n;
        }
    }
}
