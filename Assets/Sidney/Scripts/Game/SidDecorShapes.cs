using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>One flat place on a piece that things can stand on (a table top, a shelf board, a counter), measured from
    /// the model: which cells are board, and how much room there is over each before the next thing (a shelf above, the
    /// vase that is part of the model).</summary>
    public sealed class SidDecorTop
    {
        public const float Cell = 0.025f;
        public float y, x0, z0; public int nx, nz;
        /// <summary>Per cell: bit 7 = there is board here; bits 0-6 = free height over it in 2.5 cm steps (127 = open).</summary>
        public byte[] cells;
        /// <summary>Things lower than this are not worth a place (metres).</summary>
        public const float MinRoom = 0.12f;
        Rect area; bool hasArea;
        /// <summary>The usable part (board with room over it), in the piece's own x / z.</summary>
        public Rect Rect
        {
            get
            {
                if (hasArea) return area;
                int i0 = nx, i1 = -1, k0 = nz, k1 = -1;
                for (int k = 0; k < nz; k++)
                    for (int i = 0; i < nx; i++)
                        if (Free(cells[k * nx + i], MinRoom)) { i0 = Mathf.Min(i0, i); i1 = Mathf.Max(i1, i); k0 = Mathf.Min(k0, k); k1 = Mathf.Max(k1, k); }
                area = i1 < i0 ? new Rect(x0, z0, 0, 0) : new Rect(x0 + i0 * Cell, z0 + k0 * Cell, (i1 - i0 + 1) * Cell, (k1 - k0 + 1) * Cell);
                hasArea = true;
                return area;
            }
        }
        public byte At(float x, float z)
        {
            int i = Mathf.FloorToInt((x - x0) / Cell), k = Mathf.FloorToInt((z - z0) / Cell);
            return i < 0 || k < 0 || i >= nx || k >= nz ? (byte)127 : cells[k * nx + i];
        }
        public static bool Board(byte c) => (c & 128) != 0;
        public static float Room(byte c) => (c & 127) == 127 ? 100f : (c & 127) * Cell;
        /// <summary>Whether something this tall could stand on the cell.</summary>
        public static bool Free(byte c, float height) => Board(c) && Room(c) >= height;
    }

    /// <summary>A piece's real shape, coarsely: 5 cm cells seen from above, each with the 5 cm slices of its height that
    /// are filled (the space under a table or between shelves stays empty).</summary>
    public sealed class SidDecorShape
    {
        public const float Cell = 0.05f;
        public float x0, z0; public int nx, nz; public ulong[] cells;
        public readonly List<SidDecorTop> tops = new List<SidDecorTop>();
        public ulong At(float x, float z)
        {
            int i = Mathf.FloorToInt((x - x0) / Cell), k = Mathf.FloorToInt((z - z0) / Cell);
            return i < 0 || k < 0 || i >= nx || k >= nz ? 0 : cells[k * nx + i];
        }
    }

    /// <summary>The measured shapes of the furniture (Resources/decor_shapes.bytes, written by the editor's
    /// SidneyDecorShapes.Bake from the models).  Decorating uses them for what may stand on what, for what really bumps
    /// into what (a chair slides under a table; a lamp fits beside the vase that is part of it) and for what the cursor
    /// points at.  A piece without one falls back to its bounding box.</summary>
    public static class SidDecorShapes
    {
        public const string Resource = "decor_shapes";
        const int Version = 1;
        /// <summary>Pieces may come this close without counting as touching.</summary>
        const float Skin = 0.015f;
        static Dictionary<string, SidDecorShape> all;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { all = null; }

        public static SidDecorShape Get(string id)
        {
            if (all == null) Load();
            return id != null && all.TryGetValue(id, out var s) ? s : null;
        }
        public static int Count { get { if (all == null) Load(); return all.Count; } }

        static void Load()
        {
            all = new Dictionary<string, SidDecorShape>();
            var ta = Resources.Load<TextAsset>(Resource);
            if (!ta) { Debug.LogWarning("decor: no " + Resource + " in this build; furniture is placed by its bounding boxes"); return; }
            try { all = Read(ta.bytes); }
            catch (Exception e) { Debug.LogWarning("decor: " + Resource + " could not be read: " + e.Message); all.Clear(); }
            all[SidDoormat.Item] = SidDoormat.Shape();          // (built at run time, so not among the baked ones)
        }

        public static Dictionary<string, SidDecorShape> Read(byte[] data)
        {
            var into = new Dictionary<string, SidDecorShape>();
            using (var zip = new GZipStream(new MemoryStream(data), CompressionMode.Decompress))
            using (var plain = new MemoryStream())
            {
                zip.CopyTo(plain); plain.Position = 0;
                var r = new BinaryReader(plain);
                int v = r.ReadInt32(); if (v != Version) throw new InvalidDataException("version " + v);
                for (int n = r.ReadInt32(); n > 0; n--)
                {
                    string id = r.ReadString();
                    var s = new SidDecorShape { x0 = r.ReadSingle(), z0 = r.ReadSingle(), nx = r.ReadInt32(), nz = r.ReadInt32() };
                    s.cells = new ulong[s.nx * s.nz];
                    for (int i = 0; i < s.cells.Length; i++) s.cells[i] = r.ReadUInt64();
                    for (int k = r.ReadInt32(); k > 0; k--)
                    {
                        var t = new SidDecorTop { y = r.ReadSingle(), x0 = r.ReadSingle(), z0 = r.ReadSingle(), nx = r.ReadInt32(), nz = r.ReadInt32() };
                        t.cells = r.ReadBytes(t.nx * t.nz); s.tops.Add(t);
                    }
                    into[id] = s;
                }
            }
            return into;
        }
        public static byte[] Write(Dictionary<string, SidDecorShape> shapes)
        {
            using (var file = new MemoryStream())
            {
                using (var zip = new GZipStream(file, System.IO.Compression.CompressionLevel.Optimal))
                using (var w = new BinaryWriter(zip))
                {
                    w.Write(Version); w.Write(shapes.Count);
                    var ids = new List<string>(shapes.Keys); ids.Sort(string.CompareOrdinal);
                    foreach (var id in ids)
                    {
                        var s = shapes[id];
                        w.Write(id); w.Write(s.x0); w.Write(s.z0); w.Write(s.nx); w.Write(s.nz);
                        foreach (var c in s.cells) w.Write(c);
                        w.Write(s.tops.Count);
                        foreach (var t in s.tops) { w.Write(t.y); w.Write(t.x0); w.Write(t.z0); w.Write(t.nx); w.Write(t.nz); w.Write(t.cells); }
                    }
                }
                return file.ToArray();
            }
        }

        /// <summary>Do two pieces really run into each other at these poses (interior frame; y = how high each stands)?
        /// Their bounding boxes are known to overlap already; null shapes count as solid boxes (true).</summary>
        public static bool Collide(SidDecorShape a, Bounds ab, Vector3 ap, float ayaw, SidDecorShape b, Bounds bb, Vector3 bp, float byaw)
        {
            if (a == null || b == null) return true;
            if (a.cells.Length > b.cells.Length) return Collide(b, bb, bp, byaw, a, ab, ap, ayaw);
            int lift = Mathf.RoundToInt((ap.y - bp.y) / SidDecorShape.Cell);
            if (lift <= -64 || lift >= 64) return false;
            for (int k = 0; k < a.nz; k++)
                for (int i = 0; i < a.nx; i++)
                {
                    ulong m = a.cells[k * a.nx + i]; if (m == 0) continue;
                    m = lift >= 0 ? m << lift : m >> -lift; if (m == 0) continue;
                    // the cell's middle, kept inside the piece's own box so flush pieces only touch
                    float x = Mathf.Clamp(a.x0 + (i + 0.5f) * SidDecorShape.Cell, ab.min.x + Skin, Mathf.Max(ab.min.x + Skin, ab.max.x - Skin));
                    float z = Mathf.Clamp(a.z0 + (k + 0.5f) * SidDecorShape.Cell, ab.min.z + Skin, Mathf.Max(ab.min.z + Skin, ab.max.z - Skin));
                    var w = SidDecorPlacement.Rot(x, z, ayaw);
                    var l = SidDecorPlacement.Rot(ap.x + w.x - bp.x, ap.z + w.y - bp.z, -byaw);
                    if (l.x < bb.min.x + Skin || l.x > bb.max.x - Skin || l.y < bb.min.z + Skin || l.y > bb.max.z - Skin) continue;
                    if ((b.At(l.x, l.y) & m) != 0) return true;
                }
            return false;
        }

        /// <summary>How far along a ray (in the piece's own space) its real shape is met, or infinity when the ray only
        /// crosses the empty part of its box (between the legs, over the table top).</summary>
        public static float Raycast(SidDecorShape s, Bounds b, Vector3 o, Vector3 d)
        {
            b.Expand(0.02f);
            if (!b.IntersectRay(new Ray(o, d), out float t)) return float.PositiveInfinity;
            t = Mathf.Max(0, t);
            float end = t + b.size.magnitude;
            for (; t <= end; t += 0.015f)
            {
                var p = o + d * t; int y = Mathf.FloorToInt(p.y / SidDecorShape.Cell);
                if (y == -1) y = 0;
                if (y < 0 || y > 63) continue;
                if ((s.At(p.x, p.z) >> y & 1) != 0) return t;
            }
            return float.PositiveInfinity;
        }
    }
}
