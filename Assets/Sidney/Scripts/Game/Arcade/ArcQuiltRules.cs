using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>Cozy Quilt Studio's rules, ported from the web game's quiltGrid.js, fabrics.js and evaluation.js: pieced
    /// patches (triangles, halves, hourglass, four-patch), the symmetry brushes, bucket / swap / fill / surprise, and the
    /// gentle design notes for a finished quilt (no wrong answers: every meter is at least 2 of 5).</summary>
    public static class ArcQuiltRules
    {
        // ------------------------------------------------------------------ fabrics
        public sealed class Fab { public string id, name, family, tone, pattern; public float? hue; public Color color, ink, ink2; }
        static Fab F(string id, string name, string family, float? hue, string tone, string pattern, string col, Color ink, Color ink2) => new Fab { id = id, name = name, family = family, hue = hue, tone = tone, pattern = pattern, color = SidUI.Hex(col), ink = ink, ink2 = ink2 };
        static Color W(float a) => new Color(1, 1, 1, a);
        static Color K(float r, float g, float b, float a) => new Color(r, g, b, a);
        public static readonly Fab[] Fabrics =
        {
            F("muslin", "Cream Muslin", "neutral", null, "light", "solid", "#efe3cc", K(0.47f, 0.37f, 0.24f, 0.08f), K(0.47f, 0.37f, 0.24f, 0.05f)),
            F("rosy", "Rosy Floral", "pink", 345, "medium", "floral", "#d9909e", K(1f, 0.94f, 0.91f, 0.95f), SidUI.Hex("#a2566a")),
            F("berry", "Berry Gingham", "red", 352, "dark", "check", "#b24a5c", W(0.28f), W(0.28f)),
            F("terracotta", "Terracotta Plaid", "orange", 18, "medium", "plaid", "#c07a5a", K(1f, 0.89f, 0.78f, 0.3f), K(0.43f, 0.23f, 0.15f, 0.22f)),
            F("marigold", "Marigold Stripe", "orange", 32, "medium", "stripe", "#dd9142", K(1f, 0.93f, 0.78f, 0.45f), K(1f, 0.93f, 0.78f, 0.2f)),
            F("butter", "Butter Dots", "yellow", 45, "light", "dots", "#ecc96f", K(1f, 0.98f, 0.92f, 0.95f), K(0.59f, 0.43f, 0.16f, 0.3f)),
            F("sage", "Sage Sprig", "green", 90, "medium", "sprig", "#93a67e", K(0.94f, 0.96f, 0.89f, 0.85f), K(0.27f, 0.36f, 0.23f, 0.45f)),
            F("mint", "Mint Linen", "green", 110, "light", "solid", "#cfe1c8", W(0.25f), W(0.15f)),
            F("forest", "Forest Plaid", "green", 118, "dark", "plaid", "#4f6b4a", K(0.91f, 0.8f, 0.55f, 0.38f), K(0, 0, 0, 0.16f)),
            F("teal", "Teal Waves", "teal", 178, "medium", "waves", "#4f8f8c", W(0.28f), W(0.28f)),
            F("sky", "Sky Chambray", "blue", 206, "light", "solid", "#a9c3d8", W(0.25f), K(0.24f, 0.35f, 0.47f, 0.12f)),
            F("denim", "Starry Denim", "blue", 214, "dark", "dots", "#3f5b7c", K(1f, 0.96f, 0.86f, 0.9f), K(1f, 0.96f, 0.86f, 0.5f)),
            F("lavender", "Lavender Weave", "purple", 270, "medium", "check", "#a693b9", W(0.2f), W(0.2f)),
            F("plum", "Plum Polka", "purple", 312, "dark", "dots", "#6f4a69", K(0.94f, 0.82f, 0.88f, 0.55f), K(0.94f, 0.82f, 0.88f, 0.3f)),
            F("cocoa", "Cocoa Ticking", "neutral", null, "dark", "stripe", "#7b5a45", K(0.97f, 0.91f, 0.82f, 0.5f), K(0.97f, 0.91f, 0.82f, 0.3f)),
            F("ink", "Ink Cotton", "neutral", null, "dark", "solid", "#3d3a40", W(0.06f), W(0.04f)),
        };
        public static readonly Dictionary<string, Fab> ById = Fabrics.ToDictionary(f => f.id);
        public const string DefaultBinding = "cocoa";
        public static readonly (int size, string name, string emoji)[] Sizes = { (4, "Cozy Cushion", "teddy"), (6, "Lap Throw", "couch"), (8, "Bed Quilt", "bed"), (10, "Big Quilt", "house"), (12, "Grand Quilt", "crown") };

        static readonly Dictionary<string, Color[]> pixels = new Dictionary<string, Color[]>();
        /// <summary>The fabric's 64 x 64 print as pixels (for painting the quilt texture).</summary>
        public static Color[] Pixels(string id)
        {
            if (pixels.TryGetValue(id, out var p)) return p;
            var f = ById[id];
            var t = SidArcadeArt.Fabric("quilt-" + id, f.color, f.pattern, f.ink, f.ink2);
            return pixels[id] = t.GetPixels();
        }
        public static Sprite Swatch(string id) { var f = ById[id]; return SidArcadeArt.FabricSprite("quilt-" + id, f.color, f.pattern, f.ink, f.ink2); }

        // ------------------------------------------------------------------ patches
        public sealed class Patch
        {
            public readonly string split; public readonly string[] parts;
            public Patch(string split, string[] parts) { this.split = split; this.parts = parts; }
            public static readonly Patch Empty = new Patch(null, new string[] { null });
            public bool IsEmpty => parts.All(x => x == null);
            public bool IsComplete => parts.All(x => x != null);
            public bool Same(Patch o) => split == o.split && parts.Length == o.parts.Length && parts.SequenceEqual(o.parts);
        }

        public static readonly (string id, string name)[] Shapes = { ("square", "Square"), ("back", "Triangle"), ("fwd", "Triangle"), ("h", "Halves"), ("v", "Halves"), ("x", "Hourglass"), ("q", "4-patch") };
        public static readonly (string id, string name, string icon)[] Symmetries = { ("none", "Freehand", "pencil"), ("mirror", "Mirror", "flip"), ("mirrorY", "Flip", "up"), ("quad", "Four-way", "plus"), ("pinwheel", "Pinwheel", "rotate"), ("kaleido", "Kaleido", "sparkle") };
        static readonly Dictionary<string, string[][]> Chains = new Dictionary<string, string[][]>
        {
            { "none", new[] { new string[0] } },
            { "mirror", new[] { new string[0], new[] { "flipX" } } },
            { "mirrorY", new[] { new string[0], new[] { "flipY" } } },
            { "quad", new[] { new string[0], new[] { "flipX" }, new[] { "flipY" }, new[] { "flipX", "flipY" } } },
            { "pinwheel", new[] { new string[0], new[] { "rotate" }, new[] { "rotate", "rotate" }, new[] { "rotate", "rotate", "rotate" } } },
            { "kaleido", new[] { new string[0], new[] { "rotate" }, new[] { "rotate", "rotate" }, new[] { "rotate", "rotate", "rotate" }, new[] { "flipX" }, new[] { "rotate", "flipX" }, new[] { "rotate", "rotate", "flipX" }, new[] { "rotate", "rotate", "rotate", "flipX" } } },
        };
        static readonly Dictionary<string, int> PartCount = new Dictionary<string, int> { { "back", 2 }, { "fwd", 2 }, { "h", 2 }, { "v", 2 }, { "x", 4 }, { "q", 4 } };
        static readonly Dictionary<string, Vector2[]> Centres = new Dictionary<string, Vector2[]>
        {
            { "back", new[] { new Vector2(2 / 3f, 1 / 3f), new Vector2(1 / 3f, 2 / 3f) } }, { "fwd", new[] { new Vector2(1 / 3f, 1 / 3f), new Vector2(2 / 3f, 2 / 3f) } },
            { "h", new[] { new Vector2(0.5f, 0.25f), new Vector2(0.5f, 0.75f) } }, { "v", new[] { new Vector2(0.25f, 0.5f), new Vector2(0.75f, 0.5f) } },
            { "x", new[] { new Vector2(0.5f, 0.2f), new Vector2(0.8f, 0.5f), new Vector2(0.5f, 0.8f), new Vector2(0.2f, 0.5f) } },
            { "q", new[] { new Vector2(0.25f, 0.25f), new Vector2(0.75f, 0.25f), new Vector2(0.75f, 0.75f), new Vector2(0.25f, 0.75f) } },
        };
        static readonly Dictionary<string, Dictionary<string, (string shape, int[] map)>> Transforms = new Dictionary<string, Dictionary<string, (string, int[])>>
        {
            { "back", new Dictionary<string, (string, int[])> { { "flipX", ("fwd", new[] { 0, 1 }) }, { "flipY", ("fwd", new[] { 1, 0 }) }, { "rotate", ("fwd", new[] { 1, 0 }) } } },
            { "fwd", new Dictionary<string, (string, int[])> { { "flipX", ("back", new[] { 0, 1 }) }, { "flipY", ("back", new[] { 1, 0 }) }, { "rotate", ("back", new[] { 0, 1 }) } } },
            { "h", new Dictionary<string, (string, int[])> { { "flipX", ("h", new[] { 0, 1 }) }, { "flipY", ("h", new[] { 1, 0 }) }, { "rotate", ("v", new[] { 1, 0 }) } } },
            { "v", new Dictionary<string, (string, int[])> { { "flipX", ("v", new[] { 1, 0 }) }, { "flipY", ("v", new[] { 0, 1 }) }, { "rotate", ("h", new[] { 0, 1 }) } } },
            { "x", new Dictionary<string, (string, int[])> { { "flipX", ("x", new[] { 0, 3, 2, 1 }) }, { "flipY", ("x", new[] { 2, 1, 0, 3 }) }, { "rotate", ("x", new[] { 1, 2, 3, 0 }) } } },
            { "q", new Dictionary<string, (string, int[])> { { "flipX", ("q", new[] { 1, 0, 3, 2 }) }, { "flipY", ("q", new[] { 3, 2, 1, 0 }) }, { "rotate", ("q", new[] { 1, 2, 3, 0 }) } } },
        };

        public static Patch[] Create(int size) => Enumerable.Repeat(Patch.Empty, size * size).ToArray();
        public static int CountComplete(Patch[] q) => q.Count(p => p.IsComplete);

        public static int HitPart(string shape, float u, float v)
        {
            switch (shape)
            {
                case "back": return u > v ? 0 : 1;
                case "fwd": return u + v < 1 ? 0 : 1;
                case "h": return v < 0.5f ? 0 : 1;
                case "v": return u < 0.5f ? 0 : 1;
                case "x": return v < u ? (u + v < 1 ? 0 : 1) : (u + v >= 1 ? 2 : 3);
                case "q": return v < 0.5f ? (u < 0.5f ? 0 : 1) : (u < 0.5f ? 3 : 2);
                default: return 0;
            }
        }
        public static string PartFabric(Patch p, int part) => p.split != null ? p.parts[part] : p.parts[0];

        static Patch Normalize(string split, string[] parts)
        {
            if (split == null || parts.All(x => x == parts[0])) return parts[0] != null ? new Patch(null, new[] { parts[0] }) : Patch.Empty;
            return new Patch(split, parts);
        }

        public static Patch ApplyPaint(Patch p, string shape, int part, string fabric)
        {
            if (shape == "square") return fabric != null ? new Patch(null, new[] { fabric }) : Patch.Empty;
            var parts = p.split == shape ? (string[])p.parts.Clone() : Centres[shape].Select(c => PartFabric(p, p.split != null ? HitPart(p.split, c.x, c.y) : 0)).ToArray();
            parts[part] = fabric;
            return Normalize(shape, parts);
        }

        static (string shape, int part) Turn(string shape, int part, string kind)
        {
            if (shape == "square" || shape == null) return (shape, part);
            var ch = Transforms[shape][kind]; return (ch.shape, ch.map[part]);
        }
        static (int x, int y) TurnPos(int size, int x, int y, string kind) => kind == "flipX" ? (size - 1 - x, y) : kind == "flipY" ? (x, size - 1 - y) : (size - 1 - y, x);
        public static int TransformIndex(int size, int index, string[] chain)
        {
            int x = index % size, y = index / size;
            foreach (var k in chain) (x, y) = TurnPos(size, x, y, k);
            return y * size + x;
        }
        public static Patch TransformPatch(Patch p, string[] chain)
        {
            if (p.split == null) return p;
            string shape = p.split; var places = Enumerable.Range(0, p.parts.Length).ToArray();
            foreach (var k in chain) { var ch = Transforms[shape][k]; places = places.Select(pl => ch.map[pl]).ToArray(); shape = ch.shape; }
            var parts = new string[p.parts.Length];
            for (int i = 0; i < p.parts.Length; i++) parts[places[i]] = p.parts[i];
            return new Patch(shape, parts);
        }

        static List<(int index, string shape, int part)> Targets(int size, int index, string shape, int part, string symmetry)
        {
            var seen = new HashSet<string>(); var targets = new List<(int, string, int)>();
            foreach (var chain in Chains[symmetry])
            {
                var next = (shape, part);
                foreach (var k in chain) next = Turn(next.shape, next.part, k);
                var t = (TransformIndex(size, index, chain), next.shape, next.part);
                if (seen.Add(t.Item1 + ":" + t.shape + ":" + t.part)) targets.Add(t);
            }
            var clashes = targets.GroupBy(t => t.Item1).Where(g => g.Select(t => t.Item2).Distinct().Count() > 1).Select(g => g.Key).ToList();
            if (clashes.Count == 0) return targets;
            return targets.Where(t => !clashes.Contains(t.Item1)).Concat(clashes.Select(c => (c, "square", 0))).ToList();
        }

        public static (Patch[] quilt, List<int> changed) Paint(Patch[] q, int size, int index, string shape, int part, string fabric, string symmetry)
        {
            var next = q; var touched = new List<int>();
            foreach (var t in Targets(size, index, shape, part, symmetry))
            {
                var cur = next[t.index]; var up = ApplyPaint(cur, t.shape, t.part, fabric);
                if (up.Same(cur)) continue;
                if (next == q) next = (Patch[])q.Clone();
                next[t.index] = up; if (!touched.Contains(t.index)) touched.Add(t.index);
            }
            return (next, touched);
        }

        public static (Patch[] quilt, List<int> changed) Flood(Patch[] q, int size, int index, int part, string fabric)
        {
            var start = q[index]; var target = PartFabric(start, part);
            if (target == fabric) return (q, new List<int>());
            if (start.split != null)
            {
                var up = Normalize(start.split, start.parts.Select(x => x == target ? fabric : x).ToArray());
                if (up.Same(start)) return (q, new List<int>());
                var n = (Patch[])q.Clone(); n[index] = up; return (n, new List<int> { index });
            }
            var next = (Patch[])q.Clone(); var seen = new HashSet<int> { index }; var stack = new Stack<int>(); stack.Push(index);
            bool Matches(Patch p) => p.split == null && p.parts[0] == target;
            while (stack.Count > 0)
            {
                int cur = stack.Pop();
                next[cur] = fabric != null ? new Patch(null, new[] { fabric }) : Patch.Empty;
                int x = cur % size;
                foreach (int nb in new[] { x > 0 ? cur - 1 : -1, x < size - 1 ? cur + 1 : -1, cur - size, cur + size })
                    if (nb >= 0 && nb < q.Length && !seen.Contains(nb) && Matches(q[nb])) { seen.Add(nb); stack.Push(nb); }
            }
            return (next, seen.ToList());
        }

        public static (Patch[] quilt, List<int> changed) Recolour(Patch[] q, int index, int part, string fabric)
        {
            var target = PartFabric(q[index], part);
            if (target == null || target == fabric) return (q, new List<int>());
            var changed = new List<int>();
            var next = q.Select((p, i) => { if (!p.parts.Contains(target)) return p; changed.Add(i); return Normalize(p.split, p.parts.Select(x => x == target ? fabric : x).ToArray()); }).ToArray();
            return (changed.Count > 0 ? next : q, changed);
        }

        public static (Patch[] quilt, List<int> changed) FillEmpty(Patch[] q, string fabric)
        {
            var changed = new List<int>();
            var next = q.Select((p, i) => { if (p.IsComplete) return p; changed.Add(i); return Normalize(p.split, p.parts.Select(x => x ?? fabric).ToArray()); }).ToArray();
            return (changed.Count > 0 ? next : q, changed);
        }

        static readonly string[] SurpriseSplits = { "back", "fwd", "back", "fwd", "h", "v", "x", "q" };
        public static (Patch[] quilt, List<int> changed) Surprise(Patch[] q, int size, List<string> palette, string symmetry)
        {
            var next = (Patch[])q.Clone(); var changed = new List<int>();
            string Pick() => palette[UnityEngine.Random.Range(0, palette.Count)];
            for (int index = 0; index < next.Length; index++)
            {
                if (!next[index].IsEmpty) continue;
                var made = new Patch(null, new[] { Pick() });
                if (palette.Count > 1 && UnityEngine.Random.value < 0.4f)
                {
                    var split = SurpriseSplits[UnityEngine.Random.Range(0, SurpriseSplits.Length)];
                    var first = Pick(); var others = palette.Where(x => x != first).ToList(); var second = others[UnityEngine.Random.Range(0, others.Count)];
                    made = new Patch(split, Enumerable.Range(0, PartCount[split]).Select(k => k % 2 == 0 ? first : second).ToArray());
                }
                List<(int target, Patch piece)> Plan(Patch piece) => Chains[symmetry].Select(c => (TransformIndex(size, index, c), TransformPatch(piece, c))).ToList();
                var placements = Plan(made);
                bool clash = placements.Any(a => placements.Any(b => !ReferenceEquals(a.piece, b.piece) && a.target == b.target && !a.piece.Same(b.piece)));
                if (clash) placements = Plan(new Patch(null, new[] { made.parts[0] }));
                foreach (var (target, piece) in placements) { if (!next[target].IsEmpty) continue; next[target] = piece; changed.Add(target); }
            }
            return (changed.Count > 0 ? next : q, changed);
        }

        public static Dictionary<string, float> Usage(Patch[] q)
        {
            var u = new Dictionary<string, float>();
            foreach (var p in q) { float w = 1f / p.parts.Length; foreach (var f in p.parts) if (f != null) u[f] = (u.TryGetValue(f, out var v) ? v : 0) + w; }
            return u;
        }

        public static (int size, Patch[] quilt, string binding) Sample()
        {
            int size = 4; var q = Create(size);
            void P(int i, string s, int part, string f) => q = Paint(q, size, i, s, part, f, "pinwheel").quilt;
            P(0, "square", 0, "sky"); P(1, "back", 0, "muslin"); P(1, "back", 1, "rosy"); P(4, "fwd", 0, "butter"); P(4, "fwd", 1, "muslin"); P(5, "back", 0, "berry"); P(5, "back", 1, "sage");
            return (size, q, "denim");
        }

        // ------------------------------------------------------------------ the design notes (evaluation.js)
        public sealed class Notes { public Dictionary<string, int> meters; public Dictionary<string, string> notes; public string idea, title, emoji, description; public int fabricCount; }

        static float Lightness(Color c) => (Mathf.Max(c.r, c.g, c.b) + Mathf.Min(c.r, c.g, c.b)) / 2;
        static float HueDist(float a, float b) { float d = Mathf.Abs(a - b) % 360; return d > 180 ? 360 - d : d; }
        static float PairHarmony(float d) => d <= 40 ? 1 : d <= 90 ? 1 - (d - 40) / 50 * 0.45f : d <= 105 ? 0.55f : d <= 135 ? 0.85f : d <= 150 ? 0.65f : 0.92f;

        public static Notes Evaluate(Patch[] quilt, int size)
        {
            var usage = Usage(quilt).Select(kv => (fab: ById[kv.Key], squares: kv.Value)).OrderByDescending(x => x.squares).ToList();
            float total = Mathf.Max(0.0001f, usage.Sum(x => x.squares));
            // harmony
            var chroma = usage.Where(x => x.fab.hue.HasValue).ToList();
            float chromaArea = chroma.Sum(x => x.squares), neutralShare = 1 - chromaArea / total;
            float harmony; string htype;
            if (chroma.Count <= 1) { harmony = 0.9f; htype = chroma.Count > 0 ? "tonal" : "neutral"; }
            else
            {
                float weighted = 0, weights = 0, maxD = 0; bool comp = false, triad = false;
                for (int i = 0; i < chroma.Count; i++) for (int j = i + 1; j < chroma.Count; j++)
                    {
                        float d = HueDist(chroma[i].fab.hue.Value, chroma[j].fab.hue.Value), w = chroma[i].squares * chroma[j].squares;
                        weighted += PairHarmony(d) * w; weights += w; maxD = Mathf.Max(maxD, d);
                        if (d >= 150) comp = true; if (d > 105 && d <= 135) triad = true;
                    }
                htype = maxD <= 60 ? "analogous" : comp ? "complementary" : triad ? "triadic" : "eclectic";
                harmony = Mathf.Clamp01(weighted / weights + neutralShare * 0.15f);
            }
            // variety
            int count = usage.Count;
            float fabricScore = count < 4 ? new[] { 0f, 0.25f, 0.5f, 0.75f }[count] : count <= 7 ? 1 : count <= 10 ? 0.9f : 0.8f;
            int patterns = usage.Select(x => x.fab.pattern).Distinct().Count(), tones = usage.Select(x => x.fab.tone).Distinct().Count();
            float variety = Mathf.Clamp01(fabricScore * 0.5f + Mathf.Min(1, patterns / 4f) * 0.3f + tones / 3f * 0.2f);
            // balance
            float Matches(string[] chain) => quilt.Where((p, i) => TransformPatch(p, chain).Same(quilt[TransformIndex(size, i, chain)])).Count() / (float)quilt.Length;
            var checks = new[] { ("pinwheel", "Pinwheel", Matches(new[] { "rotate" })), ("mirror", "Mirror", Matches(new[] { "flipX" })), ("vertical", "Top-to-bottom", Matches(new[] { "flipY" })), ("rotational", "Rotational", Matches(new[] { "rotate", "rotate" })) };
            var best = checks.OrderByDescending(c => c.Item3).First();
            float mirror = checks[1].Item3, vertical = checks[2].Item3;
            if (mirror >= 0.85f && vertical >= 0.85f) best = ("quad", "Four-way", Mathf.Min(mirror, vertical));
            var quarters = new (float sum, int count)[4]; float half = size / 2f;
            for (int i = 0; i < quilt.Length; i++)
            {
                int x = i % size, y = i / size, qi = (y < half ? 0 : 2) + (x < half ? 0 : 1);
                foreach (var f in quilt[i].parts) if (f != null) { quarters[qi].sum += Lightness(ById[f].color); quarters[qi].count++; }
            }
            var avgs = quarters.Where(q => q.count > 0).Select(q => q.sum / q.count).ToList();
            float evenness = avgs.Count > 0 ? Mathf.Clamp01(1 - (avgs.Max() - avgs.Min()) * 2.2f) : 1;
            float balance = Mathf.Clamp01(Mathf.Max(best.Item3, 0.3f + evenness * 0.65f));
            string symmetry = best.Item3 >= 0.85f && count >= 2 ? best.Item2 : null;
            // pattern play
            float printShare = usage.Where(x => x.fab.pattern != "solid").Sum(x => x.squares) / total;
            float mix = Mathf.Clamp01(1 - Mathf.Abs(printShare - 0.6f) * 1.4f);
            string Sig(Patch p) => string.Join("|", p.parts.Select(x => x ?? "").OrderBy(x => x, StringComparer.Ordinal));
            int pairs = 0, different = 0;
            for (int i = 0; i < quilt.Length; i++)
            {
                int x = i % size;
                if (x < size - 1) { pairs++; if (Sig(quilt[i]) != Sig(quilt[i + 1])) different++; }
                if (i + size < quilt.Length) { pairs++; if (Sig(quilt[i]) != Sig(quilt[i + size])) different++; }
            }
            float rhythm = Mathf.Clamp01(different / (float)Mathf.Max(1, pairs) / 0.5f);
            int pieced = quilt.Count(p => p.split != null);
            float patternPlay = Mathf.Clamp01(mix * 0.45f + rhythm * 0.4f + (pieced > 0 ? 0.15f : 0.06f));

            var scores = new Dictionary<string, float> { { "harmony", harmony }, { "variety", variety }, { "balance", balance }, { "patternPlay", patternPlay } };
            var notes = new Dictionary<string, string>
            {
                { "harmony", htype == "analogous" ? "Neighbouring colours that glow together: calm and cohesive." : htype == "complementary" ? "Opposites on the colour wheel give it a lively, happy spark."
                    : htype == "triadic" ? "A three-way colour dance: cheerful and nicely balanced." : htype == "eclectic" ? "A joyful scrap-bag mix with loads of personality."
                    : htype == "tonal" ? "One colour story with soft neutrals: serene and unified." : "Quiet neutrals with a timeless, farmhouse calm." },
                { "variety", count + " fabric" + (count == 1 ? "" : "s") + " in " + patterns + " pattern style" + (patterns == 1 ? "" : "s") + ": " + (variety >= 0.8f ? "a rich, layered fabric story." : variety >= 0.55f ? "a focused selection that lets each fabric shine." : "beautifully simple and restful.") },
                { "balance", symmetry != null ? symmetry + " symmetry gives it a classic, heirloom feel." : evenness >= 0.7f ? "Light and dark are spread evenly: it feels settled and cosy." : "An asymmetric, modern layout with a bold focal point." },
                { "patternPlay", (printShare > 0.9f ? "Pattern-on-pattern: brave and full of energy." : printShare < 0.15f ? "Clean blocks of colour with a crisp, graphic look." : "Prints and calmer blenders take turns nicely.") + (pieced > 0 ? " Those pieced shapes add lovely movement!" : "") },
            };
            // mood and style
            float Area(Func<float, bool> test) => usage.Where(x => x.fab.hue.HasValue && test(x.fab.hue.Value)).Sum(x => x.squares);
            float chromatic = Area(_ => true);
            (string word, string emoji) mood = chromatic / total < 0.4f ? ("Farmhouse", "barn") : Area(h => h >= 70 && h < 150) / chromatic >= 0.6f ? ("Meadow", "seedling")
                : Area(h => h >= 320 || h < 70) / chromatic >= 0.7f ? ("Sunny", "sunflower") : Area(h => h >= 150 && h < 320) / chromatic >= 0.7f ? ("Seaside", "wave") : ("Rainbow", "rainbow");
            string style = symmetry != null ? "Heirloom" : pieced >= quilt.Length * 0.3f ? "Geometric" : count >= 7 ? "Scrapbook" : count <= 3 ? "Minimalist" : "Patchwork";
            var styleText = new Dictionary<string, string>
            {
                { "Heirloom", "Carefully mirrored and timeless: the kind of quilt that gets passed down." }, { "Scrapbook", "A generous, story-filled mix of fabrics with something new to spot every time." },
                { "Minimalist", "A calm, confident palette where every fabric earns its place." }, { "Geometric", "Triangles and angles give this quilt lots of movement and sparkle." },
                { "Patchwork", "A cheerful, cosy patchwork with a personality all its own." },
            };
            var ideas = new Dictionary<string, string>
            {
                { "harmony", "Try picking fabrics that sit next to each other on the shelf for a soft, glowing palette." }, { "variety", "Try slipping in one unexpected print: a little surprise can make a quilt sing." },
                { "balance", "Try the Mirror or Pinwheel tool for a classic, balanced layout." }, { "patternPlay", "Try pairing a busy print with a calm solid, or piece in a few triangles, halves or hourglasses." },
            };
            var lowest = scores.OrderBy(kv => kv.Value).First();
            return new Notes
            {
                meters = scores.ToDictionary(kv => kv.Key, kv => Mathf.Clamp(Mathf.RoundToInt(1 + kv.Value * 4), 2, 5)),
                notes = notes, fabricCount = count,
                idea = lowest.Value >= 0.8f ? "We wouldn't change a stitch. Why not try a completely different palette next?" : ideas[lowest.Key],
                title = mood.word + " " + style, emoji = mood.emoji, description = styleText[style],
            };
        }

        // ------------------------------------------------------------------ saving a finished quilt
        public static string Encode(int size, string binding, Patch[] q) => size + "/" + binding + "/" + string.Join(";", q.Select(p => (p.split ?? "-") + ":" + string.Join(",", p.parts.Select(x => x ?? "_"))));
        public static (int size, string binding, Patch[] quilt)? Decode(string s)
        {
            try
            {
                var a = s.Split('/'); int size = int.Parse(a[0]);
                var q = a[2].Split(';').Select(t => { var b = t.Split(':'); return new Patch(b[0] == "-" ? null : b[0], b[1].Split(',').Select(x => x == "_" ? null : x).ToArray()); }).ToArray();
                if (q.Length != size * size || q.Any(p => p.parts.Any(x => x != null && !ById.ContainsKey(x)))) return null;
                return (size, ById.ContainsKey(a[1]) ? a[1] : DefaultBinding, q);
            }
            catch { return null; }
        }
    }
}
