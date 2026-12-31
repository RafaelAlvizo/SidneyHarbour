using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>The doormat (SH-099): a little rug like any other piece of furniture.  Every home comes with one inside its front
    /// door; decorating moves, turns, colours and puts it away, and it waits in the bag like the rest.
    /// It used to be drawn as part of the house, so the interiors still have a mat of their own ("Floor mat"): that one shows where
    /// it goes, and is hidden in every home that has the real one (<see cref="SidHouse.mat"/>); neighbours' rooms keep it.
    /// The model is built at run time, like the classic TV's.</summary>
    public static class SidDoormat
    {
        public const string Item = "furn_doormat";
        const float W = 1.1f, D = 0.62f, H = 0.014f;
        static readonly Color Coir = SidUI.Hex("#D9A066"), Edge = SidUI.Hex("#B5784A");
        /// <summary>Its own colours, for SidDye: the mat and its border.</summary>
        internal static SidDye.Own Own => new SidDye.Own { main = Coir, second = Edge };
        static GameObject prefab;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { prefab = null; }

        /// <summary>SidCatalog.Load.  Not sold: a home comes with it.</summary>
        internal static void AddToCatalog(Dictionary<string, SidItem> items)
            => items[Item] = new SidItem
            {
                id = Item, name = "Doormat", category = "Decor", price = 0, sell = 0, furniture = true, surface = "floor", desc = "A sturdy mat for sandy shoes. Every home comes with one.",
                size = new[] { W, D }, group = "rugs", mount = "rug", box = new Bounds(new Vector3(0, H / 2, 0), new Vector3(W, H, D)), color = Coir, variants = new string[0],
            };

        /// <summary>The model (SidHome.Prefab): built once, kept out of sight under <paramref name="root"/>.</summary>
        internal static GameObject Prefab(Transform root)
        {
            if (prefab) return prefab;
            var go = new GameObject(Item); go.transform.SetParent(root, false);
            var v = new List<Vector3>(); var uv = new List<Vector2>(); var t = new List<int>(); float x = W / 2, z = D / 2;
            void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, bool top)
            {
                int i = v.Count; v.AddRange(new[] { a, b, c, d }); t.AddRange(new[] { i, i + 1, i + 2, i, i + 2, i + 3 });
                uv.AddRange(top ? new[] { new Vector2(0, 0), new Vector2(0, 1), new Vector2(1, 1), new Vector2(1, 0) } : Enumerable.Repeat(new Vector2(0.02f, 0.02f), 4).ToArray());
            }
            Quad(new Vector3(-x, H, -z), new Vector3(-x, H, z), new Vector3(x, H, z), new Vector3(x, H, -z), true);
            Quad(new Vector3(-x, 0, -z), new Vector3(-x, H, -z), new Vector3(x, H, -z), new Vector3(x, 0, -z), false);
            Quad(new Vector3(x, 0, z), new Vector3(x, H, z), new Vector3(-x, H, z), new Vector3(-x, 0, z), false);
            Quad(new Vector3(-x, 0, z), new Vector3(-x, H, z), new Vector3(-x, H, -z), new Vector3(-x, 0, -z), false);
            Quad(new Vector3(x, 0, -z), new Vector3(x, H, -z), new Vector3(x, H, z), new Vector3(x, 0, z), false);
            var m = new Mesh { name = "Doormat" }; m.SetVertices(v); m.SetUVs(0, uv); m.SetTriangles(t, 0); m.RecalculateNormals(); m.RecalculateBounds();
            go.AddComponent<MeshFilter>().sharedMesh = m;
            var r = go.AddComponent<MeshRenderer>(); var shader = Resources.Load<Shader>("Fx/SidneyDyed");
            r.sharedMaterial = new Material(shader) { name = "M_Doormat", mainTexture = Weave() }; r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return prefab = go;
        }
        /// <summary>Its measured shape: flat, all of it on the floor.</summary>
        internal static SidDecorShape Shape()
        {
            int nx = Mathf.CeilToInt(W / SidDecorShape.Cell - 0.001f), nz = Mathf.CeilToInt(D / SidDecorShape.Cell - 0.001f);
            return new SidDecorShape { nx = nx, nz = nz, x0 = -nx * SidDecorShape.Cell / 2, z0 = -nz * SidDecorShape.Cell / 2, cells = Enumerable.Repeat(1ul, nx * nz).ToArray() };
        }
        /// <summary>Woven coir: fine rows, a border, and a thin line of it inside.</summary>
        static Texture2D Weave()
        {
            const int w = 176, h = 100, border = 11; var px = new Color[w * h]; var rnd = new System.Random(7);
            for (int y = 0; y < h; y++) for (int x = 0; x < w; x++)
            {
                int e = Mathf.Min(Mathf.Min(x, w - 1 - x), Mathf.Min(y, h - 1 - y)); bool edge = e < border || e >= border + 5 && e < border + 8;
                var c = (edge ? Edge : Coir) * (0.97f + ((x / 2 + y / 2) % 2 == 0 ? 0.03f : -0.03f) + (float)(rnd.NextDouble() - 0.5) * 0.05f); c.a = 1; px[y * w + x] = c;
            }
            var t = new Texture2D(w, h, TextureFormat.RGBA32, true) { name = "T_Doormat", wrapMode = TextureWrapMode.Clamp, anisoLevel = 4 }; t.SetPixels(px); t.Apply(true, true); return t;
        }

        // ------------------------------------------------------------ in a home
        /// <summary>Is this the mat an interior is built with?</summary>
        internal static bool BuiltIn(Renderer r) => r && r.name.StartsWith("Floor mat", System.StringComparison.Ordinal);
        /// <summary>Where the doormat goes in a plan: just inside the front door, where the built-in one lies.</summary>
        public static bool Spot(Transform frame, out Vector3 at)
        {
            var box = new Bounds(); bool any = false; at = default; if (!frame) return false;
            foreach (Transform c in frame)
            {
                var r = c.GetComponent<MeshRenderer>(); var mf = c.GetComponent<MeshFilter>(); if (!BuiltIn(r) || !mf || !mf.sharedMesh) continue;
                var b = mf.sharedMesh.bounds; var m = frame.worldToLocalMatrix * c.localToWorldMatrix;
                foreach (var p in new[] { m.MultiplyPoint3x4(b.min), m.MultiplyPoint3x4(b.max) }) if (any) box.Encapsulate(p); else { box = new Bounds(p, Vector3.zero); any = true; }
            }
            at = new Vector3(box.center.x, 0, box.center.z); return any;
        }
        /// <summary>Give a home its doormat, once; from then on it is the player's to arrange.  In a house with its rooms elsewhere
        /// (<paramref name="refit"/>) it goes to the new front door.  A rug in its place sends it to the bag.</summary>
        internal static void Ensure(SidHouse save, Transform frame, bool refit)
        {
            if (save == null || save.items == null || !Spot(frame, out var at)) return;
            var mine = save.items.FirstOrDefault(p => p != null && p.item == Item); var s = SidSave.State;
            if (save.mat && (!refit || mine == null)) return;
            string variant = ""; bool away = false;
            if (!save.mat && save.paints != null)
            {   // (how it was kept while it was part of the house: its colour among the paints, "nomat" when put away)
                var c = save.paints.FirstOrDefault(p => p != null && p.part == "mat")?.color ?? Color.white; away = save.paints.Any(p => p != null && p.part == "nomat");
                save.paints.RemoveAll(p => p != null && (p.part == "mat" || p.part == "nomat"));
                if (c != Color.white) variant = SidDye.With(SidDye.With("", 0, c), 1, new Color(c.r * 0.74f, c.g * 0.74f, c.b * 0.74f, 1));
            }
            save.mat = true;
            bool taken = away || save.items.Any(p => p != null && p != mine && p.local && p.mount == "rug" && Meet(p, at));
            if (mine != null)
            {
                if (taken) { save.items.Remove(mine); s?.Add(Item, 1); SidDye.Stash(Item, mine.variant); return; }
                mine.lx = at.x; mine.ly = 0; mine.lz = at.z; mine.lyaw = 0; mine.mount = "rug"; return;
            }
            bool bag = s != null && s.Count(Item) > 0;
            if (taken) { if (!bag && s != null) { s.Add(Item, 1); SidDye.Stash(Item, variant); } return; }
            if (bag) { variant = SidDye.Take(Item); s.Add(Item, -1); }
            save.items.Add(new SidPlaced { uid = System.Guid.NewGuid().ToString("N"), item = Item, local = true, lx = at.x, lz = at.z, mount = "rug", variant = variant });
        }
        static bool Meet(SidPlaced rug, Vector3 at)
        {
            var b = SidHome.ModelBounds(rug.item); float a = rug.lyaw * Mathf.Deg2Rad, c = Mathf.Abs(Mathf.Cos(a)), s = Mathf.Abs(Mathf.Sin(a)); var mid = Quaternion.Euler(0, rug.lyaw, 0) * b.center;
            return Mathf.Abs(rug.lx + mid.x - at.x) < W / 2 + b.extents.x * c + b.extents.z * s && Mathf.Abs(rug.lz + mid.z - at.z) < D / 2 + b.extents.x * s + b.extents.z * c;
        }
    }
}
