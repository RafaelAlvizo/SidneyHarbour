using System.Collections.Generic;
using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>The catch of the pier and the wharf, drawn: one vertex-coloured low-poly model per species in the town's
    /// Sidney/Toy look (SidFishing shows them swimming, leaping out of the water and held up; the bag and the results
    /// show their pictures).  Each species keeps the name the game always gave it, and reads as itself by its outline,
    /// size, colours, pattern and fins: a slim silver herring, a flat speckled sole, a spiny copper rockfish, a red
    /// Dungeness crab, a pink salmon with a spotted back and tail, and a long mottled lingcod with a big head.
    /// Models are +Z forward (the head), Y up, about life size (a herring 24 cm, a lingcod 80 cm).</summary>
    public static class SidFishArt
    {
        // ---------------------------------------------------------------- the catch: tiers and coins
        public enum Tier { Common, Uncommon, Rare, Prize }

        /// <summary>The species the pier and the wharf give (their catalog ids: SidData), their tier, and how often each
        /// turns up within its tier.  Coins are the catch's own market value (SidItem.sell).</summary>
        public static readonly (string id, Tier tier, float weight)[] Species =
        {
            ("fish_herring", Tier.Common, 60), ("fish_sole", Tier.Common, 40),
            ("fish_rockfish", Tier.Uncommon, 55), ("crab", Tier.Uncommon, 45),
            ("fish_salmon", Tier.Rare, 100),
            ("fish_lingcod", Tier.Prize, 100),
        };

        public static Tier TierOf(string id) { foreach (var s in Species) if (s.id == id) return s.tier; return Tier.Common; }
        public static int Coins(string id) => Mathf.Max(1, SidCatalog.Get(id)?.sell ?? 10);
        public static string TierName(Tier t) => t == Tier.Common ? "Common" : t == Tier.Uncommon ? "Uncommon" : t == Tier.Rare ? "Rare" : "Prize catch";
        public static Color TierColour(Tier t) => t == Tier.Common ? SidUI.Hex("#6E8B8A") : t == Tier.Uncommon ? SidUI.Hex("#3F7FC4") : t == Tier.Rare ? SidUI.Hex("#B8578B") : SidUI.Hex("#C98A2B");
        /// <summary>Length of the model (m), for placing and scaling it.</summary>
        public static float Length(string id) => id == "fish_herring" ? .24f : id == "fish_sole" ? .30f : id == "fish_rockfish" ? .34f : id == "crab" ? .22f : id == "fish_salmon" ? .55f : id == "fish_lingcod" ? .80f : .3f;

        // ---------------------------------------------------------------- models
        static readonly Dictionary<string, Mesh> meshes = new Dictionary<string, Mesh>();
        static Material submerged;

        /// <summary>A new object drawing the species (its own child "Model": the swimming code wiggles that).
        /// underwater: seen through the sea (translucent and tinted the water's colour, so it sits in the sea instead of
        /// on it); otherwise the solid toy look.</summary>
        public static GameObject Spawn(string id, Transform parent, bool underwater)
        {
            var root = new GameObject("Fish " + id);
            if (parent) root.transform.SetParent(parent, false);
            var model = new GameObject("Model"); model.transform.SetParent(root.transform, false);
            model.AddComponent<MeshFilter>().sharedMesh = MeshOf(id);
            var r = model.AddComponent<MeshRenderer>();
            r.sharedMaterial = underwater ? Submerged : SidGardenMesh.Toy;
            r.shadowCastingMode = underwater ? UnityEngine.Rendering.ShadowCastingMode.Off : UnityEngine.Rendering.ShadowCastingMode.On;
            r.receiveShadows = !underwater;
            return root;
        }

        /// <summary>Under the surface: the species' own colours, blended toward the sea's and see-through (Sidney/Ghost:
        /// vertex colour, a tint and its opacity, with a depth pre-pass so a fish never shows its own far side).</summary>
        static Material Submerged
        {
            get
            {
                if (submerged) return submerged;
                var sh = Shader.Find("Sidney/Ghost");
                if (!sh) return SidGardenMesh.Toy;
                submerged = new Material(sh) { name = "Fish under water" };
                submerged.SetColor("_Color", Color.white);
                submerged.SetColor("_Tint", new Color(0.3f, 0.55f, 0.6f, 0.9f));
                submerged.SetFloat("_TintAmount", 0.16f);
                return submerged;
            }
        }

        public static Mesh MeshOf(string id)
        {
            if (meshes.TryGetValue(id, out var m) && m) return m;
            var b = new Builder();
            switch (id)
            {
                case "fish_herring": Herring(b); break;
                case "fish_sole": Sole(b); break;
                case "fish_rockfish": Rockfish(b); break;
                case "crab": Crab(b); break;
                case "fish_salmon": Salmon(b); break;
                case "fish_lingcod": Lingcod(b); break;
                default: Herring(b); break;
            }
            m = b.Build(id);
            meshes[id] = m;
            return m;
        }

        static Color C(string hex) => SidUI.Hex(hex);
        /// <summary>Repeatable speckle noise for patterns (0..1).</summary>
        static float Noise(float a, float b) { float n = Mathf.Sin(a * 127.1f + b * 311.7f) * 43758.5453f; return n - Mathf.Floor(n); }

        /// <summary>Pacific herring: small, slim and silver, a blue-green back, a deeply forked tail.</summary>
        static void Herring(Builder b)
        {
            Color back = C("#2E6A7E"), side = C("#C9D6DE"), belly = C("#F2F5F6");
            b.Body(.24f, t => .045f * Shape(t, .55f), t => .022f * Shape(t, .55f), (t, th) =>
            {
                var c = th < .55f ? Color.Lerp(back, side, Mathf.SmoothStep(.25f, .55f, th)) : Color.Lerp(side, belly, Mathf.SmoothStep(.6f, .9f, th));
                // a faint shine along the side
                if (th > .42f && th < .5f && t > .2f && t < .85f) c = Color.Lerp(c, Color.white, .35f);
                return c;
            });
            b.Tail(.24f, .055f, .05f, true, back);
            b.Fin(new Vector3(0, .02f, .01f), new Vector3(0, .05f, -.03f), new Vector3(0, .02f, -.05f), C("#5D8796"));
            b.Eyes(.24f, .035f, .009f, .013f);
        }

        /// <summary>Rock sole: a flatfish, wide and thin, mottled brown with pale and dark speckles on top, a frilled fin
        /// all the way round, both eyes on the top side.</summary>
        static void Sole(Builder b)
        {
            Color top = C("#8A7154"), dark = C("#5B4834"), light = C("#C7AE86"), under = C("#EFE6D8");
            b.Body(.30f, t => .016f * Shape(t, .5f), t => .085f * Shape(t, .5f) + .004f, (t, th) =>
            {
                if (th > .5f) return under;
                float n = Noise(Mathf.Round(t * 18), Mathf.Round(th * 14));
                return n > .78f ? dark : n < .16f ? light : top;
            });
            // the frill: a thin skirt round the body's edge
            for (int i = 0; i < 16; i++)
            {
                float t0 = .1f + .8f * i / 16f, t1 = .1f + .8f * (i + 1) / 16f;
                foreach (float s in new[] { -1f, 1f })
                {
                    Vector3 a = new Vector3(s * (.085f * Shape(t0, .5f) + .004f), 0, Mathf.Lerp(-.15f, .15f, t0)), c = new Vector3(s * (.085f * Shape(t1, .5f) + .004f), 0, Mathf.Lerp(-.15f, .15f, t1));
                    b.Tri(a, c, a + new Vector3(s * .02f, 0, 0), C("#A38763")); b.Tri(c, c + new Vector3(s * .02f, 0, 0), a + new Vector3(s * .02f, 0, 0), C("#A38763"));
                }
            }
            b.Tail(.30f, .04f, .07f, false, top, flat: true);
            // both eyes look up from the top
            b.Sphere(new Vector3(-.012f, .016f, .11f), .007f, Color.black); b.Sphere(new Vector3(.014f, .016f, .095f), .007f, Color.black);
        }

        /// <summary>Copper rockfish: deep-bodied and coppery orange with a pale belly and a pale stripe along the rear of
        /// the side, a big head and eyes, and a row of spines along the back.</summary>
        static void Rockfish(Builder b)
        {
            Color copper = C("#B8653A"), deep = C("#7E3F22"), pale = C("#F0CFA4"), stripe = C("#E8B98A");
            b.Body(.34f, t => .085f * Shape(t, .62f), t => .042f * Shape(t, .62f), (t, th) =>
            {
                var c = th < .45f ? Color.Lerp(deep, copper, th / .45f) : Color.Lerp(copper, pale, Mathf.SmoothStep(.55f, .85f, th));
                if (t < .55f && th > .43f && th < .5f) c = stripe;              // the pale stripe toward the tail
                if (Noise(Mathf.Round(t * 14), Mathf.Round(th * 10)) > .86f && th < .5f) c = Color.Lerp(c, deep, .5f);
                return c;
            });
            b.Tail(.34f, .07f, .07f, false, copper);
            // the spiny dorsal: a membrane with spines standing out of it
            for (int i = 0; i < 7; i++)
            {
                float z = Mathf.Lerp(.07f, -.06f, i / 6f), h = .05f * (1 - Mathf.Abs(i - 2) / 6f);
                b.Tri(new Vector3(0, .07f, z + .012f), new Vector3(0, .07f + h, z), new Vector3(0, .07f, z - .012f), C("#D88A55"));
                b.Spike(new Vector3(0, .07f, z), new Vector3(0, .07f + h + .012f, z - .006f), .004f, C("#5A2D18"));
            }
            b.Fin(new Vector3(0, -.06f, -.02f), new Vector3(0, -.09f, -.05f), new Vector3(0, -.055f, -.08f), C("#C9744A"));
            b.Eyes(.34f, .05f, .016f, .028f, iris: C("#D9A441"));
        }

        /// <summary>Pink salmon: silver sides washed with pink, a blue-green back and tail with dark oval spots, a small
        /// fatty fin behind the dorsal.</summary>
        static void Salmon(Builder b)
        {
            Color back = C("#4B6A74"), side = C("#D9B7BC"), pink = C("#E58D9C"), belly = C("#F7F1F0"), spot = C("#1F2A2E");
            b.Body(.55f, t => .1f * Shape(t, .58f), t => .05f * Shape(t, .58f), (t, th) =>
            {
                var c = th < .35f ? back : th < .55f ? Color.Lerp(back, side, Mathf.SmoothStep(.35f, .5f, th)) : Color.Lerp(side, belly, Mathf.SmoothStep(.6f, .9f, th));
                if (th > .46f && th < .6f && t > .15f && t < .8f) c = Color.Lerp(c, pink, .75f);        // the pink band
                if (th < .4f && Noise(Mathf.Round(t * 24), Mathf.Round(th * 16)) > .72f) c = spot;       // spots on the back
                return c;
            });
            b.Tail(.55f, .1f, .11f, true, back, spots: spot);
            b.Fin(new Vector3(0, .085f, .06f), new Vector3(0, .14f, .0f), new Vector3(0, .085f, -.04f), C("#3E5A63"));
            b.Fin(new Vector3(0, .07f, -.14f), new Vector3(0, .095f, -.16f), new Vector3(0, .065f, -.18f), C("#3E5A63"));   // adipose
            b.Eyes(.55f, .06f, .014f, .03f);
        }

        /// <summary>Lingcod: long and powerful, olive-brown with copper and dark blotches, a big head and wide mouth, a
        /// long dorsal fin running most of the back, a rounded tail.</summary>
        static void Lingcod(Builder b)
        {
            Color olive = C("#5E6A3E"), brown = C("#6E5235"), copperSpot = C("#C08440"), darkSpot = C("#2F3322"), belly = C("#E6DDC4");
            b.Body(.8f, t => .1f * Shape(t, .7f, head: 1.25f), t => .065f * Shape(t, .7f, head: 1.35f), (t, th) =>
            {
                if (th > .66f) return belly;
                var c = Color.Lerp(olive, brown, Noise(Mathf.Round(t * 9), Mathf.Round(th * 6)));
                float n = Noise(Mathf.Round(t * 22), Mathf.Round(th * 15));
                if (n > .8f) c = copperSpot; else if (n < .14f) c = darkSpot;
                if (t > .9f && th > .52f && th < .6f) c = C("#3A2A20");      // the wide mouth
                return c;
            });
            b.Tail(.8f, .09f, .12f, false, brown);
            // the long dorsal fin, in two parts
            for (int i = 0; i < 10; i++)
            {
                float z0 = Mathf.Lerp(.22f, -.3f, i / 10f), z1 = Mathf.Lerp(.22f, -.3f, (i + 1) / 10f), h = i < 4 ? .05f : .04f;
                b.Quad(new Vector3(0, .09f, z0), new Vector3(0, .09f + h, z0), new Vector3(0, .09f + h, z1), new Vector3(0, .09f, z1), i % 2 == 0 ? C("#6B6A44") : C("#585A38"));
            }
            b.Fin(new Vector3(.06f, -.03f, .2f), new Vector3(.12f, -.07f, .12f), new Vector3(.06f, -.05f, .1f), C("#6B6A44"));
            b.Fin(new Vector3(-.06f, -.03f, .2f), new Vector3(-.12f, -.07f, .12f), new Vector3(-.06f, -.05f, .1f), C("#6B6A44"));
            b.Eyes(.8f, .07f, .02f, .055f, iris: C("#C9A13A"));
        }

        /// <summary>Dungeness crab: a broad red-orange shell, cream underneath, eight walking legs and two big claws with
        /// pale tips, eyes on little stalks.</summary>
        static void Crab(Builder b)
        {
            Color shell = C("#C0502F"), shellDark = C("#8E3420"), under = C("#F1DEC0"), leg = C("#B8502F"), tip = C("#F4E6D2");
            b.Ellipsoid(new Vector3(0, .035f, 0), new Vector3(.11f, .035f, .075f), (p, n) =>
            {
                if (n.y < -.2f) return under;
                return Noise(Mathf.Round(p.x * 60), Mathf.Round(p.z * 60)) > .8f ? shellDark : shell;
            });
            for (int s = -1; s <= 1; s += 2)
                for (int k = 0; k < 4; k++)
                {
                    float z = Mathf.Lerp(.035f, -.05f, k / 3f);
                    var hip = new Vector3(s * .09f, .03f, z); var knee = new Vector3(s * .16f, .06f, z - .01f); var foot = new Vector3(s * .2f, -.01f, z - .025f);
                    b.Spike(hip, knee, .009f, leg); b.Spike(knee, foot, .007f, leg);
                }
            for (int s = -1; s <= 1; s += 2)
            {
                var arm = new Vector3(s * .07f, .035f, .07f); var wrist = new Vector3(s * .1f, .05f, .12f);
                b.Spike(arm, wrist, .012f, leg);
                b.Ellipsoid(wrist + new Vector3(s * .012f, 0, .03f), new Vector3(.025f, .018f, .035f), (p, n) => p.z > .16f ? tip : shell);
                b.Spike(wrist + new Vector3(s * .02f, .005f, .05f), wrist + new Vector3(s * .012f, .002f, .085f), .006f, tip);
            }
            for (int s = -1; s <= 1; s += 2) { b.Spike(new Vector3(s * .02f, .06f, .07f), new Vector3(s * .025f, .08f, .078f), .003f, shellDark); b.Sphere(new Vector3(s * .025f, .082f, .079f), .006f, Color.black); }
        }

        /// <summary>A fish body's outline along its length (t: 0 the tail stalk, 1 the snout), widest at peak.</summary>
        static float Shape(float t, float peak, float head = 1f)
        {
            float s = t < peak ? Mathf.Sin(Mathf.PI * .5f * t / peak) : Mathf.Cos(Mathf.PI * .5f * (t - peak) / (1 - peak) * .92f);
            s = Mathf.Max(s, 0) * (t > peak ? Mathf.Lerp(1, head, (t - peak) / (1 - peak)) : 1);
            return Mathf.Lerp(.16f, 1, s) * (t > .97f ? Mathf.Lerp(1, .55f, (t - .97f) / .03f) : 1);
        }

        // ---------------------------------------------------------------- pictures (the bag, the catch card, the results)
        static readonly Dictionary<string, Texture2D> icons = new Dictionary<string, Texture2D>();
        public static bool Has(string id) { foreach (var s in Species) if (s.id == id) return true; return false; }

        /// <summary>The species' picture: its own model drawn on the CPU (a small rasteriser, no camera: it works the same
        /// in every build and in batch runs), seen from its side (a crab from above, a sole from a little above), with soft
        /// light from the upper left and a gentle outline.  Drawn once, 192 px.</summary>
        public static Texture2D Icon(string id)
        {
            if (!Has(id)) return null;
            if (icons.TryGetValue(id, out var tex) && tex) return tex;
            const int S = 192, K = 2, N = S * K;
            var mesh = MeshOf(id);
            var view = id == "crab" ? Quaternion.Euler(-62, 0, 0)
                : id == "fish_sole" ? Quaternion.Euler(-55, 0, 0) * Quaternion.Euler(0, 90, 0)
                : Quaternion.Euler(0, 90, 0);           // (the head to the right, the near side toward the viewer)
            var verts = mesh.vertices; var cols = mesh.colors; var tris = mesh.triangles;
            var p = new Vector3[verts.Length];
            Vector3 min = Vector3.one * 1e9f, max = -Vector3.one * 1e9f;
            for (int i = 0; i < verts.Length; i++) { p[i] = view * verts[i]; min = Vector3.Min(min, p[i]); max = Vector3.Max(max, p[i]); }
            float span = Mathf.Max(max.x - min.x, max.y - min.y) / .86f, cx = (min.x + max.x) / 2, cy = (min.y + max.y) / 2;
            var colour = new Color[N * N]; var depth = new float[N * N];
            for (int i = 0; i < depth.Length; i++) depth[i] = float.MaxValue;
            var light = new Vector3(-.45f, .7f, -.55f).normalized;
            for (int t = 0; t < tris.Length; t += 3)
            {
                Vector3 a = p[tris[t]], b = p[tris[t + 1]], c = p[tris[t + 2]];
                var n = Vector3.Cross(b - a, c - a).normalized;
                if (n.z > 0) n = -n;                    // (two-sided pieces: light whichever face looks at us)
                float lit = .62f + .38f * Mathf.Max(0, Vector3.Dot(n, light)) + .1f * Mathf.Pow(1 - Mathf.Abs(n.z), 3);
                var col = cols[tris[t]] * lit; col.a = 1;
                Vector2 A = Px(a), B = Px(b), C = Px(c);
                int x0 = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(A.x, Mathf.Min(B.x, C.x)))), x1 = Mathf.Min(N - 1, Mathf.CeilToInt(Mathf.Max(A.x, Mathf.Max(B.x, C.x))));
                int y0 = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(A.y, Mathf.Min(B.y, C.y)))), y1 = Mathf.Min(N - 1, Mathf.CeilToInt(Mathf.Max(A.y, Mathf.Max(B.y, C.y))));
                float den = (B.y - C.y) * (A.x - C.x) + (C.x - B.x) * (A.y - C.y);
                if (Mathf.Abs(den) < 1e-9f) continue;
                for (int y = y0; y <= y1; y++)
                    for (int x = x0; x <= x1; x++)
                    {
                        float px = x + .5f, py = y + .5f;
                        float w0 = ((B.y - C.y) * (px - C.x) + (C.x - B.x) * (py - C.y)) / den, w1 = ((C.y - A.y) * (px - C.x) + (A.x - C.x) * (py - C.y)) / den, w2 = 1 - w0 - w1;
                        if (w0 < 0 || w1 < 0 || w2 < 0) continue;
                        float z = w0 * a.z + w1 * b.z + w2 * c.z; int k = y * N + x;
                        if (z >= depth[k]) continue;
                        depth[k] = z; colour[k] = col;
                    }
            }
            // down to the picture's size (soft edges), with a thin warm outline round the shape
            tex = new Texture2D(S, S, TextureFormat.RGBA32, false) { name = id + " icon", wrapMode = TextureWrapMode.Clamp };
            var outp = new Color[S * S];
            var ink = new Color(.29f, .23f, .21f, 1);
            for (int y = 0; y < S; y++)
                for (int x = 0; x < S; x++)
                {
                    Color sum = Color.clear; float cover = 0, near = 0;
                    for (int j = 0; j < K; j++) for (int i = 0; i < K; i++) { var c = colour[(y * K + j) * N + x * K + i]; if (c.a > 0) { sum += c; cover++; } }
                    if (cover > 0) { var c = sum / cover; c.a = cover / (K * K); outp[y * S + x] = c; continue; }
                    for (int dy = -2; dy <= 2 && near == 0; dy++) for (int dx = -2; dx <= 2; dx++)
                    {
                        int xx = (x + dx) * K, yy = (y + dy) * K;
                        if (xx >= 0 && yy >= 0 && xx < N && yy < N && colour[yy * N + xx].a > 0) { near = 1; break; }
                    }
                    outp[y * S + x] = near > 0 ? new Color(ink.r, ink.g, ink.b, .55f) : Color.clear;
                }
            tex.SetPixels(outp); tex.Apply();
            icons[id] = tex;
            return tex;

            Vector2 Px(Vector3 v) => new Vector2((v.x - cx) / span * N + N / 2f, (v.y - cy) / span * N + N / 2f);
        }
        // ---------------------------------------------------------------- the mesh builder
        sealed class Builder
        {
            readonly List<Vector3> v = new List<Vector3>(); readonly List<Color> c = new List<Color>(); readonly List<int> t = new List<int>();

            public Mesh Build(string name)
            {
                var m = new Mesh { name = "Fish " + name };
                m.SetVertices(v); m.SetColors(c); m.SetTriangles(t, 0);
                m.RecalculateNormals(); m.RecalculateBounds();
                return m;
            }

            /// <summary>A lathed body along Z (tail at -len/2, snout at +len/2): height and width half-sizes along the
            /// length, and a colour from (t along it, th round it: 0 the back, 1 the belly).  Flat-shaded rings.</summary>
            public void Body(float len, System.Func<float, float> h, System.Func<float, float> w, System.Func<float, float, Color> colour)
            {
                const int N = 16, M = 14;
                for (int i = 0; i < N; i++)
                    for (int j = 0; j < M; j++)
                    {
                        float t0 = (float)i / N, t1 = (float)(i + 1) / N;
                        float a0 = 2 * Mathf.PI * j / M, a1 = 2 * Mathf.PI * (j + 1) / M;
                        Vector3 P(float tt, float a) => new Vector3(Mathf.Sin(a) * w(tt), Mathf.Cos(a) * h(tt), Mathf.Lerp(-len / 2, len / 2, tt));
                        float tm = (t0 + t1) / 2, am = (a0 + a1) / 2;
                        float th = am <= Mathf.PI ? am / Mathf.PI : (2 * Mathf.PI - am) / Mathf.PI;
                        var col = colour(tm, th);
                        Out(P(t0, a0), P(t0, a1), P(t1, a1), P(t1, a0), col, new Vector3(0, 0, Mathf.Lerp(-len / 2, len / 2, tm)));
                    }
                // close the snout
                float tip = len / 2;
                for (int j = 0; j < M; j++)
                {
                    float a0 = 2 * Mathf.PI * j / M, a1 = 2 * Mathf.PI * (j + 1) / M;
                    var p0 = new Vector3(Mathf.Sin(a0) * w(1), Mathf.Cos(a0) * h(1), tip); var p1 = new Vector3(Mathf.Sin(a1) * w(1), Mathf.Cos(a1) * h(1), tip);
                    Orient(p0, p1, new Vector3(0, 0, tip + .004f), colour(1, .5f), new Vector3(0, 0, tip - .02f));
                }
            }

            /// <summary>The tail fin behind the body: forked (two lobes) or rounded; flat: lying flat (a flatfish's).</summary>
            public void Tail(float len, float reach, float spread, bool forked, Color col, bool flat = false, Color? spots = null)
            {
                var root = new Vector3(0, 0, -len / 2 + .01f);
                Vector3 Up(float y, float z) => flat ? new Vector3(y, 0, z) : new Vector3(0, y, z);
                var end = root.z - reach;
                if (forked)
                {
                    Tri(root, Up(spread, end - .01f), Up(.012f, end + reach * .35f), col);
                    Tri(root, Up(-.012f, end + reach * .35f), Up(-spread, end - .01f), col);
                    if (spots.HasValue) { Sphere(Up(spread * .45f, end + reach * .3f) + (flat ? Vector3.zero : new Vector3(.002f, 0, 0)), .006f, spots.Value); Sphere(Up(-spread * .4f, end + reach * .25f) + new Vector3(.002f, 0, 0), .005f, spots.Value); }
                }
                else
                {
                    const int K = 6;
                    for (int i = 0; i < K; i++)
                    {
                        float a0 = Mathf.Lerp(-1, 1, (float)i / K), a1 = Mathf.Lerp(-1, 1, (float)(i + 1) / K);
                        Tri(root, Up(a0 * spread, end + (1 - a0 * a0) * -.01f), Up(a1 * spread, end + (1 - a1 * a1) * -.01f), col);
                    }
                }
            }

            public void Fin(Vector3 a, Vector3 b, Vector3 d, Color col) => Tri(a, b, d, col);

            /// <summary>Two eyes on the sides of the head: dark pupils in a ring (iris).</summary>
            public void Eyes(float len, float fromSnout, float radius, float halfWidth, Color? iris = null)
            {
                foreach (float s in new[] { -1f, 1f })
                {
                    var p = new Vector3(s * halfWidth, radius * .8f, len / 2 - fromSnout);
                    Sphere(p, radius * 1.25f, iris ?? C("#E9EEF0"));
                    Sphere(p + new Vector3(s * radius * .55f, 0, 0), radius * .8f, Color.black);
                }
            }

            public void Sphere(Vector3 centre, float r, Color col) => Ellipsoid(centre, Vector3.one * r, (p, n) => col, 6, 8);

            public void Ellipsoid(Vector3 centre, Vector3 radii, System.Func<Vector3, Vector3, Color> colour, int rows = 8, int cols = 12)
            {
                for (int i = 0; i < rows; i++)
                    for (int j = 0; j < cols; j++)
                    {
                        Vector3 P(int ii, int jj)
                        {
                            float th = Mathf.PI * ii / rows, ph = 2 * Mathf.PI * jj / cols;
                            return centre + Vector3.Scale(new Vector3(Mathf.Sin(th) * Mathf.Cos(ph), Mathf.Cos(th), Mathf.Sin(th) * Mathf.Sin(ph)), radii);
                        }
                        var mid = (P(i, j) + P(i + 1, j + 1)) / 2;
                        var col = colour(mid, (mid - centre).normalized);
                        Out(P(i, j), P(i, j + 1), P(i + 1, j + 1), P(i + 1, j), col, centre);
                    }
            }

            /// <summary>A thin four-sided stick from a to b (legs, spines).</summary>
            public void Spike(Vector3 a, Vector3 b, float r, Color col)
            {
                var dir = (b - a).normalized; var side = Vector3.Cross(dir, Mathf.Abs(dir.y) > .9f ? Vector3.right : Vector3.up).normalized * r; var up = Vector3.Cross(side, dir).normalized * r;
                var ring = new[] { side, up, -side, -up };
                for (int i = 0; i < 4; i++) Out(a + ring[i], a + ring[(i + 1) % 4], b + ring[(i + 1) % 4] * .5f, b + ring[i] * .5f, col, (a + b) / 2);
                Orient(b + ring[0] * .5f, b + ring[1] * .5f, b + ring[2] * .5f, col, a); Orient(b + ring[0] * .5f, b + ring[2] * .5f, b + ring[3] * .5f, col, a);
            }

            /// <summary>A two-sided triangle (fins).</summary>
            public void Tri(Vector3 a, Vector3 b, Vector3 d, Color col) { Add(a, b, d, col); Add(a, d, b, col); }

            public void Quad(Vector3 a, Vector3 b, Vector3 d, Vector3 e, Color col, bool oneSided = false, bool flip = false)
            {
                if (flip) { Add(a, d, b, col); Add(a, e, d, col); }
                else { Add(a, b, d, col); Add(a, d, e, col); }
                if (!oneSided) { Add(a, d, b, col); Add(a, e, d, col); }
            }

            /// <summary>A quad of a closed shape, facing away from a point inside it.</summary>
            void Out(Vector3 a, Vector3 b, Vector3 d, Vector3 e, Color col, Vector3 inside) { Orient(a, b, d, col, inside); Orient(a, d, e, col, inside); }
            void Orient(Vector3 a, Vector3 b, Vector3 d, Color col, Vector3 inside)
            {
                var n = Vector3.Cross(b - a, d - a);
                if (Vector3.Dot(n, (a + b + d) / 3 - inside) < 0) Add(a, d, b, col); else Add(a, b, d, col);
            }

            void Add(Vector3 a, Vector3 b, Vector3 d, Color col)
            {
                int i = v.Count; v.Add(a); v.Add(b); v.Add(d); c.Add(col); c.Add(col); c.Add(col); t.Add(i); t.Add(i + 1); t.Add(i + 2);
            }
        }
    }
}
