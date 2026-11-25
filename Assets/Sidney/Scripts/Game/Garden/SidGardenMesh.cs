using System.Collections.Generic;
using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>Vertex-coloured low-poly shapes in the town's Sidney/Toy look, for what grows in the home gardens: raised
    /// beds, soil, every plant at every growth stage, weeds, fruit trees, the small yard garden's hedge and gate.  One mesh
    /// per bed (or per yard), so a big garden is a few dozen draw calls.  The full garden and the yard outside draw the
    /// same plant from the same record with the same builder; the yard only passes a smaller scale.</summary>
    public class SidGardenMesh
    {
        readonly List<Vector3> v = new List<Vector3>(), n = new List<Vector3>();
        readonly List<Color> c = new List<Color>();
        readonly List<int> t = new List<int>();
        static readonly Vector3[] Dirs = { Vector3.right, Vector3.left, Vector3.up, Vector3.down, Vector3.forward, Vector3.back };
        public int Vertices => v.Count;

        public void Box(Vector3 center, Vector3 size, Color col, Quaternion? rot = null)
        {
            var q = rot ?? Quaternion.identity; var h = size * 0.5f;
            foreach (var d in Dirs)
            {
                var u = Mathf.Abs(d.y) > 0.5f ? Vector3.right : Vector3.up; var w = Vector3.Cross(d, u);
                var fc = Vector3.Scale(d, h); var uu = Vector3.Scale(u, h); var ww = Vector3.Scale(w, h);
                int i = v.Count; var nn = q * d;
                var cc = Shade(col, d);
                v.Add(center + q * (fc - uu - ww)); v.Add(center + q * (fc + uu - ww)); v.Add(center + q * (fc + uu + ww)); v.Add(center + q * (fc - uu + ww));
                for (int k = 0; k < 4; k++) { n.Add(nn); c.Add(cc); }
                Quad(i, nn);
            }
        }

        static Color Shade(Color col, Vector3 d)
        {
            var cc = col * (d.y > 0.5f ? 1.06f : d.y < -0.5f ? 0.8f : Mathf.Abs(d.x) > 0.5f ? 0.93f : 0.98f); cc.a = 1;
            return cc;
        }
        void Quad(int i, Vector3 nn)
        {
            bool flip = Vector3.Dot(Vector3.Cross(v[i + 1] - v[i], v[i + 2] - v[i]), nn) < 0;
            if (flip) { t.Add(i); t.Add(i + 2); t.Add(i + 1); t.Add(i); t.Add(i + 3); t.Add(i + 2); }
            else { t.Add(i); t.Add(i + 1); t.Add(i + 2); t.Add(i); t.Add(i + 2); t.Add(i + 3); }
        }
        /// <summary>One flat-shaded triangle, turned to face away from <paramref name="inside"/> (the shape's middle).</summary>
        void Tri(Vector3 a, Vector3 b, Vector3 d, Color col, Vector3 inside)
        {
            var nn = Vector3.Cross(b - a, d - a);
            if (nn.sqrMagnitude < 1e-12f) return;
            nn.Normalize();
            if (Vector3.Dot(nn, (a + b + d) / 3 - inside) < 0) { var x = b; b = d; d = x; nn = -nn; }
            int i = v.Count;
            var cc = col * Mathf.Lerp(0.82f, 1.06f, nn.y * 0.5f + 0.5f); cc.a = 1;
            v.Add(a); v.Add(b); v.Add(d);
            for (int k = 0; k < 3; k++) { n.Add(nn); c.Add(cc); }
            t.Add(i); t.Add(i + 1); t.Add(i + 2);
        }

        static readonly Vector3[] Ico;
        static readonly int[] IcoTris = { 0, 11, 5, 0, 5, 1, 0, 1, 7, 0, 7, 10, 0, 10, 11, 1, 5, 9, 5, 11, 4, 11, 10, 2, 10, 7, 6, 7, 1, 8,
            3, 9, 4, 3, 4, 2, 3, 2, 6, 3, 6, 8, 3, 8, 9, 4, 9, 5, 2, 4, 11, 6, 2, 10, 8, 6, 7, 9, 8, 1 };
        static SidGardenMesh()
        {
            float p = (1 + Mathf.Sqrt(5)) / 2;
            Ico = new[] { new Vector3(-1, p, 0), new Vector3(1, p, 0), new Vector3(-1, -p, 0), new Vector3(1, -p, 0), new Vector3(0, -1, p), new Vector3(0, 1, p),
                new Vector3(0, -1, -p), new Vector3(0, 1, -p), new Vector3(p, 0, -1), new Vector3(p, 0, 1), new Vector3(-p, 0, -1), new Vector3(-p, 0, 1) };
            for (int i = 0; i < Ico.Length; i++) Ico[i] = Ico[i].normalized;
        }
        /// <summary>A faceted blob (icosahedron) of radii r, flat-shaded: leaves, blossoms, fruit, hedge tops.</summary>
        public void Blob(Vector3 center, Vector3 r, Color col, Quaternion? rot = null)
        {
            var q = rot ?? Quaternion.identity;
            for (int k = 0; k < IcoTris.Length; k += 3)
                Tri(center + q * Vector3.Scale(Ico[IcoTris[k]], r), center + q * Vector3.Scale(Ico[IcoTris[k + 1]], r), center + q * Vector3.Scale(Ico[IcoTris[k + 2]], r), col, center);
        }
        public void Blob(Vector3 center, float r, Color col) => Blob(center, new Vector3(r, r, r), col);
        /// <summary>A six-sided cone from base centre b (radius r) up to the tip: carrot tops, tulip cups, weeds, fir-like sprigs.</summary>
        public void Cone(Vector3 b, Vector3 tip, float r, Color col, int sides = 6)
        {
            var axis = (tip - b).normalized; var ortho = Vector3.Cross(axis, Mathf.Abs(axis.y) > 0.9f ? Vector3.right : Vector3.up).normalized; var o2 = Vector3.Cross(axis, ortho);
            for (int i = 0; i < sides; i++)
            {
                float a0 = i * Mathf.PI * 2 / sides, a1 = (i + 1) * Mathf.PI * 2 / sides;
                var p0 = b + (ortho * Mathf.Cos(a0) + o2 * Mathf.Sin(a0)) * r; var p1 = b + (ortho * Mathf.Cos(a1) + o2 * Mathf.Sin(a1)) * r;
                var mid = b + (tip - b) * 0.3f;
                Tri(p0, tip, p1, col, mid); Tri(p0, p1, b, col * 0.85f, tip);
            }
        }
        /// <summary>A stem: a thin square box from a to b.</summary>
        public void Stem(Vector3 a, Vector3 b, float w, Color col)
        {
            var d = b - a; if (d.sqrMagnitude < 1e-6f) return;
            Box((a + b) / 2, new Vector3(w, d.magnitude, w), col, Quaternion.FromToRotation(Vector3.up, d.normalized));
        }
        /// <summary>A flat disc (octagon) at height y: soil round a tree, a sunflower's face.</summary>
        public void Disc(Vector3 center, float r, Color col, Vector3? up = null, int sides = 8)
        {
            var axis = (up ?? Vector3.up).normalized; var ortho = Vector3.Cross(axis, Mathf.Abs(axis.y) > 0.9f ? Vector3.right : Vector3.up).normalized; var o2 = Vector3.Cross(axis, ortho);
            for (int i = 0; i < sides; i++)
            {
                float a0 = i * Mathf.PI * 2 / sides, a1 = (i + 1) * Mathf.PI * 2 / sides;
                Tri(center, center + (ortho * Mathf.Cos(a1) + o2 * Mathf.Sin(a1)) * r, center + (ortho * Mathf.Cos(a0) + o2 * Mathf.Sin(a0)) * r, col, center - axis);
            }
        }

        public Mesh Build(string name)
        {
            var m = new Mesh { name = name };
            if (v.Count > 65000) m.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            m.SetVertices(v); m.SetNormals(n); m.SetColors(c); m.SetTriangles(t, 0);
            m.RecalculateBounds();
            return m;
        }
        public void Clear() { v.Clear(); n.Clear(); c.Clear(); t.Clear(); }

        /// <summary>A child object drawing a built mesh with the toy material (the mesh is destroyed with it).</summary>
        public static GameObject Show(Transform parent, string name, Mesh mesh, Material mat, bool shadows = true)
        {
            var go = new GameObject(name); go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>(); r.sharedMaterial = mat;
            r.shadowCastingMode = shadows ? UnityEngine.Rendering.ShadowCastingMode.On : UnityEngine.Rendering.ShadowCastingMode.Off;
            r.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
            go.AddComponent<SidHousingMeshOwner>();
            return go;
        }

        /// <summary>The vertex-coloured material: the town's Sidney/Toy (from SidHousing), else a plain lit one.</summary>
        public static Material Toy
        {
            get
            {
                if (SidHousing.I && SidHousing.I.toy) return SidHousing.I.toy;
                if (!fallback) { var sh = Shader.Find("Sidney/Toy") ?? Shader.Find("Standard"); fallback = new Material(sh) { name = "Garden toy (fallback)" }; }
                return fallback;
            }
        }
        static Material fallback;

        // ================================================================ garden pieces
        public static readonly Color Soil = new Color(0.47f, 0.33f, 0.23f), WetSoil = new Color(0.33f, 0.22f, 0.15f), Wood = new Color(0.66f, 0.47f, 0.3f),
            WoodDark = new Color(0.52f, 0.36f, 0.23f), Weed = new Color(0.3f, 0.45f, 0.18f), Wilt = new Color(0.7f, 0.6f, 0.32f), Stone = new Color(0.78f, 0.75f, 0.69f),
            Bark = new Color(0.45f, 0.32f, 0.22f), Hedge = new Color(0.32f, 0.55f, 0.3f), Picket = new Color(0.96f, 0.94f, 0.9f);

        /// <summary>A raised bed: a wooden frame round a square of soil (darker when watered), centred on c, side s.</summary>
        public void Bed(Vector3 c, float s, bool wet, float scale = 1) => Bed(c, s, s, wet, scale);
        /// <summary>A raised bed w by d: a cedar frame with corner posts round a bed of soil.</summary>
        public void Bed(Vector3 c, float w, float d, bool wet, float scale = 1)
        {
            float h = 0.26f * scale, th = 0.07f * scale;
            var soil = wet ? WetSoil : Soil;
            Box(c + new Vector3(0, h * 0.42f, 0), new Vector3(w - th, h * 0.84f, d - th), soil);
            Box(c + new Vector3(0, h / 2, (d - th) / 2), new Vector3(w, h, th), Wood);
            Box(c + new Vector3(0, h / 2, -(d - th) / 2), new Vector3(w, h, th), Wood);
            Box(c + new Vector3((w - th) / 2, h / 2, 0), new Vector3(th, h, d - 2 * th), Wood);
            Box(c + new Vector3(-(w - th) / 2, h / 2, 0), new Vector3(th, h, d - 2 * th), Wood);
            foreach (var sx in new[] { -1f, 1f }) foreach (var sz in new[] { -1f, 1f })
                Box(c + new Vector3(sx * (w / 2 - th / 2), h * 0.55f, sz * (d / 2 - th / 2)), new Vector3(th * 1.25f, h * 1.1f, th * 1.25f), WoodDark);
            // a lip of soil a shade lighter along the top, so the bed reads as freshly dug
            Box(c + new Vector3(0, h * 0.85f, 0), new Vector3(w - th * 2.2f, 0.012f, d - th * 2.2f), Color.Lerp(soil, Color.white, 0.06f));
        }
        /// <summary>A long, low border w by d: a painted edge round its soil (a lighter, garden-edge look than a raised bed).</summary>
        public void Border(Vector3 c, float w, float d, bool wet)
        {
            float h = 0.2f, th = 0.06f; var soil = wet ? WetSoil : Soil; var edge = new Color(0.93f, 0.9f, 0.84f);
            Box(c + new Vector3(0, h * 0.4f, 0), new Vector3(w - th, h * 0.8f, d - th), soil);
            Box(c + new Vector3(0, h / 2, (d - th) / 2), new Vector3(w, h, th), edge);
            Box(c + new Vector3(0, h / 2, -(d - th) / 2), new Vector3(w, h, th), edge);
            Box(c + new Vector3((w - th) / 2, h / 2, 0), new Vector3(th, h, d - 2 * th), edge);
            Box(c + new Vector3(-(w - th) / 2, h / 2, 0), new Vector3(th, h, d - 2 * th), edge);
        }
        /// <summary>The empty planter itself (its catalogue model): soil, frame or stones.</summary>
        public void Planter(SidGardenRules.Planter p, bool wet)
        {
            if (p.tree) TreeSpot(Vector3.zero, p.w * 0.44f, wet);
            else if (p.id == "garden_border") Border(Vector3.zero, p.w, p.d, wet);
            else Bed(Vector3.zero, p.w, p.d, wet);
        }
        /// <summary>The soil height in a planter, where plants and weeds stand.</summary>
        public static float SoilTop(SidGardenRules.Planter p) => p.tree ? 0.04f : p.id == "garden_border" ? 0.16f : BedTop();
        public static float BedTop(float scale = 1) => 0.22f * scale;

        /// <summary>A fruit tree's spot: a disc of soil ringed with stones (darker soil when watered).</summary>
        public void TreeSpot(Vector3 c, float r, bool wet, float scale = 1)
        {
            Disc(c + new Vector3(0, 0.035f * scale, 0), r, wet ? WetSoil : Soil, null, 10);
            for (int i = 0; i < 12; i++)
            {
                float a = i * Mathf.PI * 2 / 12;
                Box(c + new Vector3(Mathf.Cos(a) * r, 0.05f * scale, Mathf.Sin(a) * r), new Vector3(0.26f, 0.1f, 0.18f) * scale, Color.Lerp(Stone, Color.white, (i % 3) * 0.08f), Quaternion.Euler(0, -a * Mathf.Rad2Deg, 0));
            }
        }

        /// <summary>Weeds: little dark spiky tufts at the bed's corners (one, two or three of them).</summary>
        public void Weeds(Vector3 c, float s, int count, float baseY, int seed, float scale = 1)
        {
            var rng = new System.Random(seed * 13 + 7);
            var corners = new[] { new Vector2(-1, -1), new Vector2(1, 1), new Vector2(1, -1), new Vector2(-1, 1) };
            for (int i = 0; i < Mathf.Min(3, count); i++)
            {
                var at = c + new Vector3(corners[i].x * s * 0.3f, baseY, corners[i].y * s * 0.3f);
                for (int k = 0; k < 4; k++)
                {
                    float a = (float)rng.NextDouble() * Mathf.PI * 2, lean = 0.05f + (float)rng.NextDouble() * 0.06f;
                    Cone(at, at + new Vector3(Mathf.Cos(a) * lean, 0.16f + (float)rng.NextDouble() * 0.1f, Mathf.Sin(a) * lean) * scale, 0.03f * scale, Weed, 4);
                }
            }
        }

        /// <summary>What grows in one bed or tree spot at its stage, centred on c at height baseY (the soil), at a scale
        /// (1 in the full garden, smaller in the yard outside).  Wilting plants fade to straw and droop.</summary>
        public void Plant(Vector3 c, float s, SidGardenPlant p, int seed, float baseY, float scale = 1)
        {
            var crop = p != null ? SidGardenRules.Get(p.crop) : null;
            if (crop == null) return;
            int stage = SidGardenRules.Stage(p);
            bool wilt = SidGardenRules.Wilting(p);
            float droop = wilt ? 0.8f : 1f;
            Color leaf = wilt ? Color.Lerp(crop.leaf, Wilt, 0.55f) : crop.leaf, bloom = wilt ? Color.Lerp(crop.bloom, Wilt, 0.35f) : crop.bloom;
            var rng = new System.Random(seed * 31 + (int)(SidGardenRules.Hash(0, p.uid) & 0xffff));
            float R() => (float)rng.NextDouble();
            var b = c + new Vector3(0, baseY, 0);
            if (stage == 0)
            {
                // freshly sown: little mounds (a sapling: a stake and a twig)
                if (crop.Tree) { Stem(b, b + new Vector3(0, 0.5f, 0) * scale, 0.04f * scale, Bark); Blob(b + new Vector3(0, 0.48f, 0) * scale, 0.07f * scale, leaf); return; }
                for (int i = 0; i < 4; i++) Blob(b + Cell(i, s, 0.25f) + new Vector3(0, 0.01f, 0), new Vector3(0.1f, 0.04f, 0.1f) * scale, WetSoil);
                return;
            }
            float grow = stage == 1 ? 0.3f : stage == 2 ? 0.6f : 1f;
            switch (crop.kind)
            {
                case SidGardenRules.Kind.Tree: TreePlant(b, crop, stage, grow, leaf, bloom, droop, rng, scale); return;
                case SidGardenRules.Kind.Bush: Bush(b, s, crop, p, stage, grow, leaf, bloom, droop, rng, scale); return;
            }
            int count = crop.kind == SidGardenRules.Kind.Flower && (crop.look == "sunflower" || crop.look == "dahlia") ? 3 : crop.kind == SidGardenRules.Kind.Vine ? 2 : 4;
            for (int i = 0; i < count; i++)
            {
                var at = b + (count == 2 ? new Vector3((i == 0 ? -0.25f : 0.25f) * s, 0, 0) : count == 3 ? new Vector3((i - 1) * 0.3f * s, 0, (i == 1 ? 0.12f : -0.1f) * s) : Cell(i, s, 0.26f));
                at += new Vector3((R() - 0.5f) * 0.05f, 0, (R() - 0.5f) * 0.05f) * scale;
                switch (crop.kind)
                {
                    case SidGardenRules.Kind.Leafy:
                    {
                        int leaves = 4 + stage * 2; float rad = (0.08f + 0.13f * grow) * scale;
                        for (int k = 0; k < leaves; k++)
                        {
                            float a = k * 2.4f + R() * 0.4f, d = rad * (k < leaves / 2 ? 0.4f : 0.85f);
                            Blob(at + new Vector3(Mathf.Cos(a) * d, rad * 0.45f * droop, Mathf.Sin(a) * d), new Vector3(rad * 0.75f, rad * 0.4f * droop, rad * 0.75f), Color.Lerp(leaf, Color.white, k < leaves / 2 ? 0.18f : 0f), Quaternion.Euler(0, a * Mathf.Rad2Deg, 0));
                        }
                        break;
                    }
                    case SidGardenRules.Kind.Root:
                    {
                        int fronds = 3 + stage; float h = (0.12f + 0.24f * grow) * scale * droop;
                        for (int k = 0; k < fronds; k++)
                        {
                            float a = k * 2.1f + R(); var lean = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * 0.07f * scale;
                            Cone(at, at + lean + new Vector3(0, h, 0), 0.035f * scale, leaf, 4);
                        }
                        if (stage >= 3) Cone(at + new Vector3(0, 0.02f, 0) * scale, at - new Vector3(0, 0.06f, 0) * scale, 0.05f * scale, bloom, 6);   // orange shoulders show
                        if (stage == 4) Blob(at + new Vector3(0, 0.02f, 0) * scale, 0.055f * scale, bloom);
                        break;
                    }
                    case SidGardenRules.Kind.Vine:
                    {
                        float h = (0.35f + 0.65f * grow) * scale * droop;
                        Stem(at, at + new Vector3(0, h + 0.1f * scale, 0), 0.03f * scale, Wood);           // the cane
                        int leaves = 2 + stage * 2;
                        for (int k = 0; k < leaves; k++)
                        {
                            float y = h * (0.2f + 0.8f * k / Mathf.Max(1, leaves - 1)); float a = k * 2.6f;
                            Blob(at + new Vector3(Mathf.Cos(a) * 0.09f * scale, y, Mathf.Sin(a) * 0.09f * scale), new Vector3(0.11f, 0.07f, 0.11f) * scale, leaf);
                        }
                        if (stage >= 3)
                            for (int k = 0; k < 5; k++)
                            {
                                float a = k * 1.9f + R(), y = h * (0.35f + 0.11f * k);
                                Blob(at + new Vector3(Mathf.Cos(a) * 0.13f * scale, y, Mathf.Sin(a) * 0.13f * scale), 0.04f * scale, stage == 4 ? bloom : new Color(0.55f, 0.75f, 0.35f));
                            }
                        break;
                    }
                    case SidGardenRules.Kind.Berry:
                    {
                        float rad = (0.07f + 0.1f * grow) * scale;
                        for (int k = 0; k < 3 + stage; k++)
                        {
                            float a = k * 2.2f + R() * 0.5f;
                            Blob(at + new Vector3(Mathf.Cos(a) * rad * 0.7f, rad * 0.45f * droop, Mathf.Sin(a) * rad * 0.7f), new Vector3(rad * 0.7f, rad * 0.35f, rad * 0.7f), leaf, Quaternion.Euler(0, a * Mathf.Rad2Deg, 0));
                        }
                        if (stage == 3) for (int k = 0; k < 3; k++) { float a = k * 2.1f; Blob(at + new Vector3(Mathf.Cos(a) * rad, rad * 0.8f, Mathf.Sin(a) * rad), 0.025f * scale, Color.white); }
                        if (stage == 4) for (int k = 0; k < 4; k++) { float a = k * 1.6f + 0.4f; Blob(at + new Vector3(Mathf.Cos(a) * rad * 1.1f, rad * 0.35f, Mathf.Sin(a) * rad * 1.1f), new Vector3(0.035f, 0.045f, 0.035f) * scale, bloom); }
                        break;
                    }
                    case SidGardenRules.Kind.Flower: Flower(at, crop, stage, grow, leaf, bloom, droop, rng, scale); break;
                }
            }
        }

        static Vector3 Cell(int i, float s, float f) => new Vector3(((i & 1) == 0 ? -1 : 1) * s * f, 0, ((i & 2) == 0 ? -1 : 1) * s * f);

        void Flower(Vector3 at, SidGardenRules.Crop crop, int stage, float grow, Color leaf, Color bloom, float droop, System.Random rng, float scale)
        {
            float tall = crop.look == "sunflower" ? 1.5f : crop.look == "sweetpea" ? 0.75f : crop.look == "dahlia" ? 0.85f : 0.45f;
            float h = (0.12f + tall * grow) * scale * droop;
            var top = at + new Vector3(0, h, 0) + new Vector3((float)rng.NextDouble() - 0.5f, 0, (float)rng.NextDouble() - 0.5f) * 0.04f * scale * (droop < 1 ? 3 : 1);
            if (crop.look == "sweetpea")
            {
                // a little bamboo tripod the peas climb
                Stem(at + new Vector3(-0.08f, 0, -0.06f) * scale, top + new Vector3(0, 0.08f, 0) * scale, 0.02f * scale, Wood);
                Stem(at + new Vector3(0.08f, 0, -0.06f) * scale, top + new Vector3(0, 0.08f, 0) * scale, 0.02f * scale, Wood);
                Stem(at + new Vector3(0, 0, 0.09f) * scale, top + new Vector3(0, 0.08f, 0) * scale, 0.02f * scale, Wood);
                for (int k = 0; k < 2 + stage * 2; k++)
                {
                    float y = h * (0.15f + 0.8f * k / (1 + stage * 2)), a = k * 2.3f;
                    Blob(at + new Vector3(Mathf.Cos(a) * 0.07f * scale, y, Mathf.Sin(a) * 0.07f * scale), new Vector3(0.07f, 0.05f, 0.07f) * scale, leaf);
                    if (stage == 4 && k % 2 == 1) Blob(at + new Vector3(Mathf.Cos(a + 1) * 0.1f * scale, y + 0.03f * scale, Mathf.Sin(a + 1) * 0.1f * scale), 0.045f * scale, Color.Lerp(bloom, Color.white, (k % 3) * 0.2f));
                }
                return;
            }
            Stem(at, top, (crop.look == "sunflower" ? 0.035f : 0.02f) * scale, Color.Lerp(leaf, Color.black, 0.15f));
            int leaves = crop.look == "tulip" ? 2 : 2 + stage;
            for (int k = 0; k < leaves; k++)
            {
                float y = h * (crop.look == "tulip" ? 0.05f : 0.2f + 0.5f * k / Mathf.Max(1, leaves)), a = k * 2.7f;
                if (crop.look == "tulip") Cone(at + new Vector3(Mathf.Cos(a) * 0.02f, 0, Mathf.Sin(a) * 0.02f) * scale, at + new Vector3(Mathf.Cos(a) * 0.08f * scale, h * 0.75f, Mathf.Sin(a) * 0.08f * scale), 0.035f * scale, leaf, 4);
                else Blob(at + new Vector3(Mathf.Cos(a) * 0.08f * scale, y, Mathf.Sin(a) * 0.08f * scale), new Vector3(0.1f, 0.03f, 0.05f) * scale * (crop.look == "sunflower" ? 1.6f : 1f), leaf, Quaternion.Euler(0, -a * Mathf.Rad2Deg, 15));
            }
            if (stage < 3) return;
            var bud = stage == 3 ? Color.Lerp(leaf, bloom, 0.35f) : bloom;
            switch (crop.look)
            {
                case "tulip": Cone(top - new Vector3(0, 0.03f, 0) * scale, top + new Vector3(0, stage == 4 ? 0.1f : 0.07f, 0) * scale, (stage == 4 ? 0.06f : 0.04f) * scale, bud, 6); Blob(top - new Vector3(0, 0.02f, 0) * scale, 0.045f * scale, bud); break;
                case "sunflower":
                    if (stage == 4)
                    {
                        var face = Vector3.Lerp(Vector3.up, Vector3.forward, 0.6f).normalized;
                        for (int k = 0; k < 10; k++) { float a = k * Mathf.PI / 5; var off = Quaternion.FromToRotation(Vector3.up, face) * new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * 0.13f * scale; Blob(top + off, new Vector3(0.07f, 0.02f, 0.07f) * scale, bloom, Quaternion.FromToRotation(Vector3.up, face)); }
                        Disc(top + face * 0.025f * scale, 0.09f * scale, new Color(0.45f, 0.3f, 0.15f), face);
                    }
                    else Blob(top, 0.08f * scale, bud);
                    break;
                case "dahlia":
                    if (stage == 4) { Blob(top, new Vector3(0.13f, 0.08f, 0.13f) * scale, bloom); Blob(top + new Vector3(0, 0.05f, 0) * scale, new Vector3(0.08f, 0.05f, 0.08f) * scale, Color.Lerp(bloom, Color.white, 0.25f)); }
                    else Blob(top, 0.06f * scale, bud);
                    break;
                default: Blob(top, 0.07f * scale, bud); break;
            }
        }

        void Bush(Vector3 b, float s, SidGardenRules.Crop crop, SidGardenPlant p, int stage, float grow, Color leaf, Color bloom, float droop, System.Random rng, float scale)
        {
            bool shaggy = SidGardenRules.NeedsTrim(p) || p.untrimmed >= 2;
            float rad = (0.18f + 0.34f * grow) * scale;
            for (int k = 0; k < 6; k++)
            {
                float a = k * Mathf.PI / 3 + (float)rng.NextDouble() * 0.3f;
                Blob(b + new Vector3(Mathf.Cos(a) * rad * 0.45f, rad * 0.8f * droop, Mathf.Sin(a) * rad * 0.45f), rad * 0.7f, Color.Lerp(leaf, Color.black, k % 2 * 0.08f));
            }
            Blob(b + new Vector3(0, rad * 1.35f * droop, 0), rad * 0.62f, leaf);
            if (shaggy)
                for (int k = 0; k < 7; k++)
                {
                    float a = k * 0.9f; var from = b + new Vector3(Mathf.Cos(a) * rad * 0.6f, rad * 1.2f, Mathf.Sin(a) * rad * 0.6f);
                    Cone(from, from + new Vector3(Mathf.Cos(a) * 0.25f, 0.2f + (float)rng.NextDouble() * 0.15f, Mathf.Sin(a) * 0.25f) * scale, 0.04f * scale, Color.Lerp(leaf, new Color(0.45f, 0.4f, 0.2f), 0.4f), 4);
                }
            if (stage >= 3 && !SidGardenRules.NeedsTrim(p))
                for (int k = 0; k < (stage == 4 ? 9 : 4); k++)
                {
                    float a = k * 2.4f, y = rad * (0.8f + 0.55f * ((k * 7) % 5) / 5f);
                    Blob(b + new Vector3(Mathf.Cos(a) * rad * 0.95f, y * droop, Mathf.Sin(a) * rad * 0.95f), (stage == 4 ? 0.065f : 0.04f) * scale, stage == 4 ? bloom : Color.Lerp(leaf, bloom, 0.3f));
                }
        }

        void TreePlant(Vector3 b, SidGardenRules.Crop crop, int stage, float grow, Color leaf, Color bloom, float droop, System.Random rng, float scale)
        {
            float h = (0.9f + 2.1f * grow) * scale, crown = (0.35f + 0.85f * grow) * scale;
            Stem(b, b + new Vector3(0, h * 0.62f, 0), (0.06f + 0.08f * grow) * scale, Bark);
            var top = b + new Vector3(0, h * 0.62f + crown * 0.55f, 0);
            Blob(top, new Vector3(crown, crown * 0.8f * droop, crown), leaf);
            for (int k = 0; k < 4; k++)
            {
                float a = k * Mathf.PI / 2 + 0.4f;
                Blob(top + new Vector3(Mathf.Cos(a) * crown * 0.65f, -crown * 0.15f, Mathf.Sin(a) * crown * 0.65f), crown * 0.6f, Color.Lerp(leaf, Color.black, (k % 2) * 0.08f));
            }
            if (stage == 3) for (int k = 0; k < 8; k++) { var d = Random(rng); Blob(top + Vector3.Scale(d, new Vector3(crown * 1.05f, crown * 0.75f, crown * 1.05f)), 0.04f * scale, Color.white); }     // blossom
            if (stage == 4) for (int k = 0; k < 12; k++) { var d = Random(rng); d.y = Mathf.Min(d.y, 0.3f); Blob(top + Vector3.Scale(d, new Vector3(crown * 1.02f, crown * 0.78f, crown * 1.02f)), 0.075f * scale, bloom); }
        }
        static Vector3 Random(System.Random rng)
        {
            var d = new Vector3((float)rng.NextDouble() * 2 - 1, (float)rng.NextDouble() * 2 - 1, (float)rng.NextDouble() * 2 - 1);
            return d.sqrMagnitude < 1e-4f ? Vector3.up : d.normalized;
        }
    }
}
