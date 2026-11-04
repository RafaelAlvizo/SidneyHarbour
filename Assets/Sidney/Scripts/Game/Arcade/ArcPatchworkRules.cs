using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>Patchwork Assembly's rules, ported from the web game's geometry.js / levels.js: piece shapes, turning and
    /// flipping, the placement checks (snapping, safety net), the exact-cover solver behind hints, and the seeded quilt
    /// generator for Extra Hard.  No Unity UI in here.</summary>
    public static class ArcPatchworkRules
    {
        public sealed class Piece
        {
            public string id, fabric, typeKey; public List<Vector2Int> shape; public int initialRotation; public bool initialFlip;
        }
        public sealed class Puzzle
        {
            public string id, guides = "color"; public int size; public string[] layout; public Dictionary<char, string> fabrics;
            public bool assist = true, safetyNet = true, flips, ripper, hiddenReference; public int thread, maxPeeks; public float memorizeSeconds = 10, peekSeconds;
            public Dictionary<Vector2Int, string> fabricAt = new Dictionary<Vector2Int, string>();
            public List<Piece> pieces = new List<Piece>();
        }
        public sealed class Difficulty
        {
            public string id, name, emoji, guides = "color"; public bool assist = true, safetyNet = true, flips, ripper, hiddenReference, generated;
            public int thread, maxPeeks; public float memorizeSeconds = 10, peekSeconds;
            public List<Puzzle> puzzles = new List<Puzzle>();
            public Puzzle Generate(int seed) => Build(this, GenerateDefinition(seed), id + "-" + seed);
        }
        sealed class Def
        {
            public string[] layout; public Dictionary<char, string> fabrics; public Dictionary<char, int> turns = new Dictionary<char, int>();
            public Dictionary<char, bool> flipped = new Dictionary<char, bool>(); public bool hidden;
            public List<(string fabric, List<Vector2Int> cells, int turns, bool flipped)> decoys = new List<(string, List<Vector2Int>, int, bool)>();
        }

        public static readonly Dictionary<string, string> FabricNames = new Dictionary<string, string>
        { { "rose", "Rose Sprig" }, { "blue", "Blue Check" }, { "gold", "Golden Dots" }, { "sage", "Sage Stripe" }, { "lavender", "Lavender Weave" }, { "terracotta", "Terracotta Plaid" } };

        public static Sprite Fabric(string id)
        {
            switch (id)
            {
                case "rose": return SidArcadeArt.FabricSprite("pw-rose", SidUI.Hex("#B97886"), "floral", new Color(1, 0.92f, 0.88f, 0.95f), SidUI.Hex("#814C55"));
                case "blue": return SidArcadeArt.FabricSprite("pw-blue", SidUI.Hex("#8AA1B0"), "check", new Color(1, 1, 1, 0.28f), new Color(0.28f, 0.36f, 0.41f, 0.24f));
                case "gold": return SidArcadeArt.FabricSprite("pw-gold", SidUI.Hex("#CBA660"), "dots", new Color(1, 0.96f, 0.85f, 0.9f), new Color(0.5f, 0.36f, 0.18f, 0.35f));
                case "sage": return SidArcadeArt.FabricSprite("pw-sage", SidUI.Hex("#91A07D"), "stripe", new Color(1, 1, 1, 0.2f), new Color(0.31f, 0.38f, 0.26f, 0.15f));
                case "lavender": return SidArcadeArt.FabricSprite("pw-lavender", SidUI.Hex("#9B8BA6"), "weave", new Color(1, 1, 1, 0.22f), new Color(1, 1, 1, 0.22f));
                default: return SidArcadeArt.FabricSprite("pw-terracotta", SidUI.Hex("#C07A5A"), "plaid", new Color(1, 0.89f, 0.78f, 0.3f), new Color(0.43f, 0.23f, 0.15f, 0.22f));
            }
        }
        public static Color FabricColor(string id) => id == "rose" ? SidUI.Hex("#B97886") : id == "blue" ? SidUI.Hex("#8AA1B0") : id == "gold" ? SidUI.Hex("#CBA660") : id == "sage" ? SidUI.Hex("#91A07D") : id == "lavender" ? SidUI.Hex("#9B8BA6") : SidUI.Hex("#C07A5A");

        // ================================================================== geometry
        static readonly Vector2Int[] Neighbours = { new Vector2Int(1, 0), new Vector2Int(-1, 0), new Vector2Int(0, 1), new Vector2Int(0, -1) };

        public static List<Vector2Int> Normalize(IEnumerable<Vector2Int> cells)
        {
            var l = cells.ToList(); int mx = l.Min(c => c.x), my = l.Min(c => c.y);
            return l.Select(c => new Vector2Int(c.x - mx, c.y - my)).ToList();
        }
        /// <summary>Clockwise (on screen) by 90 degrees per turn; any integer.</summary>
        public static List<Vector2Int> Rotate(List<Vector2Int> cells, int turns)
        {
            var r = cells.ToList();
            for (int i = 0; i < ((turns % 4) + 4) % 4; i++) r = Normalize(r.Select(c => new Vector2Int(-c.y, c.x)));
            return Normalize(r);
        }
        public static Vector2Int Bounds(List<Vector2Int> cells) => new Vector2Int(cells.Max(c => c.x) + 1, cells.Max(c => c.y) + 1);
        public static List<Vector2Int> Mirror(List<Vector2Int> cells) { int w = Bounds(cells).x; return Normalize(cells.Select(c => new Vector2Int(w - 1 - c.x, c.y))); }
        public static List<Vector2Int> Orient(List<Vector2Int> shape, int turns, bool flipped) => Rotate(flipped ? Mirror(shape) : shape, turns);
        static List<Vector2Int> Sort(IEnumerable<Vector2Int> cells) => cells.OrderBy(c => c.y).ThenBy(c => c.x).ToList();
        public static string Signature(IEnumerable<Vector2Int> cells) => string.Join("|", Sort(Normalize(cells)).Select(c => c.x + ":" + c.y));

        public static List<List<Vector2Int>> UniqueOrientations(List<Vector2Int> shape, bool withFlips)
        {
            var seen = new HashSet<string>(); var result = new List<List<Vector2Int>>();
            foreach (bool f in withFlips ? new[] { false, true } : new[] { false })
                for (int t = 0; t < 4; t++)
                {
                    var cells = Sort(Orient(shape, t, f)); var sig = Signature(cells);
                    if (seen.Add(sig)) result.Add(cells);
                }
            return result;
        }
        public static string Canonical(List<Vector2Int> shape, bool withFlips) => UniqueOrientations(shape, withFlips).Select(Signature).OrderBy(s => s, StringComparer.Ordinal).First();

        static bool Connected(List<Vector2Int> cells)
        {
            if (cells.Count == 0) return false;
            var keys = new HashSet<Vector2Int>(cells); var reached = new HashSet<Vector2Int> { cells[0] }; var q = new Stack<Vector2Int>(); q.Push(cells[0]);
            while (q.Count > 0) { var c = q.Pop(); foreach (var n in Neighbours) { var k = c + n; if (keys.Contains(k) && reached.Add(k)) q.Push(k); } }
            return reached.Count == keys.Count;
        }

        static string CellsProblem(Puzzle lv, HashSet<Vector2Int> occupied, List<Vector2Int> cells, string fabric)
        {
            if (cells.Any(c => c.x < 0 || c.y < 0 || c.x >= lv.size || c.y >= lv.size)) return "offBoard";
            if (cells.Any(occupied.Contains)) return "overlap";
            if (cells.Any(c => lv.fabricAt[c] != fabric)) return "fabric";
            return null;
        }

        /// <summary>A way to fill every empty square with the remaining pieces (decoys may be left over), or null.</summary>
        public static List<(string typeKey, List<Vector2Int> cells)> FindSolution(Puzzle lv, HashSet<Vector2Int> occupied, List<Piece> pieces)
        {
            var filled = new HashSet<Vector2Int>(occupied);
            var steps = new List<(string, List<Vector2Int>)>();
            var groups = new List<(string typeKey, string fabric, List<List<Vector2Int>> orientations, int[] count)>();
            foreach (var p in pieces)
            {
                int gi = groups.FindIndex(g => g.typeKey == p.typeKey);
                if (gi >= 0) groups[gi].count[0]++;
                else groups.Add((p.typeKey, p.fabric, UniqueOrientations(p.shape, lv.flips), new[] { 1 }));
            }
            int budget = 400000;
            bool Search()
            {
                if (--budget < 0) return false;
                Vector2Int? first = null;
                for (int y = 0; y < lv.size && first == null; y++) for (int x = 0; x < lv.size; x++) { var k = new Vector2Int(x, y); if (!filled.Contains(k)) { first = k; break; } }
                if (first == null) return true;
                var f = first.Value; string fabric = lv.fabricAt[f];
                foreach (var g in groups)
                {
                    if (g.count[0] == 0 || g.fabric != fabric) continue;
                    foreach (var o in g.orientations)
                    {
                        var o0 = o[0];
                        var cells = o.Select(c => new Vector2Int(c.x - o0.x + f.x, c.y - o0.y + f.y)).ToList();
                        if (CellsProblem(lv, filled, cells, fabric) != null) continue;
                        foreach (var c in cells) filled.Add(c);
                        g.count[0]--; steps.Add((g.typeKey, cells));
                        if (Search()) return true;
                        steps.RemoveAt(steps.Count - 1); g.count[0]++;
                        foreach (var c in cells) filled.Remove(c);
                    }
                }
                return false;
            }
            return Search() ? steps : null;
        }

        static Vector2Int Centre(List<Vector2Int> cells)
        {
            var b = Bounds(cells); float cx = (b.x - 1) / 2f, cy = (b.y - 1) / 2f;
            float D(Vector2Int c) => (c.x - cx) * (c.x - cx) + (c.y - cy) * (c.y - cy);
            return Sort(cells).Aggregate((best, c) => D(c) < D(best) ? c : best);
        }

        /// <summary>Where a piece lands without snapping: its middle square covers the drop square.</summary>
        public static List<Vector2Int> ExactCells(Piece p, int turns, bool flipped, int dx, int dy)
        {
            var cells = Orient(p.shape, turns, flipped); var c = Centre(cells);
            return cells.Select(q => new Vector2Int(q.x - c.x + dx, q.y - c.y + dy)).ToList();
        }

        static readonly Dictionary<string, int> FailureRank = new Dictionary<string, int> { { "offBoard", 0 }, { "overlap", 1 }, { "fabric", 2 }, { "stuck", 3 } };
        public struct Outcome { public bool ok; public bool? neutral; public List<Vector2Int> cells; public string reason; }

        static Outcome Check(Puzzle lv, HashSet<Vector2Int> occupied, List<Piece> others, List<Vector2Int> cells, string fabric)
        {
            var reason = CellsProblem(lv, occupied, cells, fabric);
            if (reason != null) return new Outcome { ok = false, cells = cells, reason = reason };
            if (!lv.safetyNet) return new Outcome { ok = true, cells = cells };
            var next = new HashSet<Vector2Int>(occupied); foreach (var c in cells) next.Add(c);
            return FindSolution(lv, next, others) != null ? new Outcome { ok = true, cells = cells } : new Outcome { ok = false, cells = cells, reason = "stuck" };
        }

        static Outcome TryAt(Puzzle lv, HashSet<Vector2Int> occupied, List<Piece> others, List<Vector2Int> shape, string fabric, int dx, int dy)
        {
            Outcome? best = null;
            foreach (var l in shape)
            {
                var cells = shape.Select(c => new Vector2Int(c.x - l.x + dx, c.y - l.y + dy)).ToList();
                var o = Check(lv, occupied, others, cells, fabric);
                if (o.ok) return o;
                if (best == null || FailureRank[o.reason] > FailureRank[best.Value.reason]) best = o;
            }
            return best.Value;
        }

        /// <summary>Dropping a piece (in its current orientation) on (dx, dy).  assist: snap to any fitting spot and say
        /// when only a turn is missing.  safetyNet: refuse moves that leave the quilt unfinishable.</summary>
        public static Outcome EvaluateDrop(Puzzle lv, HashSet<Vector2Int> occupied, List<Piece> remaining, Piece p, int turns, bool flipped, int dx, int dy)
        {
            var others = remaining.Where(r => r.id != p.id).ToList();
            if (!lv.assist) return Check(lv, occupied, others, ExactCells(p, turns, flipped, dx, dy), p.fabric);
            var current = Orient(p.shape, turns, flipped);
            var outcome = TryAt(lv, occupied, others, current, p.fabric, dx, dy);
            if (outcome.ok) return outcome;
            for (int t = 1; t < 4; t++)
            {
                var turned = Orient(p.shape, turns + t, flipped);
                if (Signature(turned) == Signature(current)) continue;
                if (TryAt(lv, occupied, others, turned, p.fabric, dx, dy).ok) { outcome.reason = "rotate"; return outcome; }
            }
            return outcome;
        }

        public static int Stars(int mistakes, int rips, int hints, int peeks)
        {
            int penalty = mistakes + rips + hints * 2 + peeks;
            return penalty <= 2 ? 3 : penalty <= 5 ? 2 : 1;
        }

        // ================================================================== the puzzles
        static Def D(string[] layout, string fabrics, string turns = "", bool hidden = false)
        {
            var d = new Def { layout = layout, fabrics = new Dictionary<char, string>(), hidden = hidden };
            foreach (var kv in fabrics.Split(' ')) { var p = kv.Split('='); d.fabrics[p[0][0]] = p[1]; }
            if (turns != "") foreach (var kv in turns.Split(' ')) { var p = kv.Split('='); d.turns[p[0][0]] = int.Parse(p[1]); }
            return d;
        }

        static List<Difficulty> all;
        public static List<Difficulty> Difficulties
        {
            get
            {
                if (all != null) return all;
                var easy = new Difficulty { id = "easy", name = "Easy", emoji = "thread", guides = "color" };
                var medium = new Difficulty { id = "medium", name = "Medium", emoji = "scissors", guides = "seams" };
                var hard = new Difficulty { id = "hard", name = "Hard", emoji = "needle", guides = "none", assist = false };
                var extra = new Difficulty { id = "extra", name = "Extra Hard", emoji = "yarn", guides = "none", assist = false, safetyNet = false, flips = true, ripper = true, thread = 6, hiddenReference = true, memorizeSeconds = 6, maxPeeks = 3, peekSeconds = 3, generated = true };
                var easyDefs = new[]
                {
                    D(new[] { "CBB", "CAB", "CAA" }, "A=terracotta B=lavender C=gold"),
                    D(new[] { "BBB", "CDD", "CAA" }, "A=sage B=terracotta C=lavender D=rose"),
                    D(new[] { "BDDD", "BBAD", "CCAA", "CCAA" }, "A=terracotta B=blue C=sage D=lavender"),
                    D(new[] { "AACC", "DACC", "DAAB", "DDBB" }, "A=sage B=blue C=gold D=rose", "A=2 B=1 D=2"),
                    D(new[] { "EBBD", "EEBD", "ECCD", "AACC" }, "A=blue B=rose C=sage D=lavender E=gold", "B=3 C=1 D=1 E=1"),
                    D(new[] { "DDCC", "DDCA", "EEEA", "BBAA" }, "A=lavender B=blue C=rose D=terracotta E=gold", "A=2 B=3 C=1 D=1 E=2"),
                };
                var mediumDefs = new[]
                {
                    D(new[] { "DDDB", "ECDB", "ECCB", "EAAA" }, "A=rose B=sage C=lavender D=terracotta E=gold", "A=3 B=1 C=1 D=1 E=3"),
                    D(new[] { "BBAA", "CBAA", "CCFE", "DDFE" }, "A=rose B=blue C=terracotta D=lavender E=rose F=gold", "A=2 C=3 E=2 F=2"),
                    D(new[] { "ECCCA", "EECAA", "EECBA", "DFFBB", "DDFFB" }, "A=gold B=blue C=rose D=rose E=lavender F=terracotta", "A=1 B=2 C=2 D=3 F=2"),
                    D(new[] { "DDCGA", "DDCGA", "BEEGA", "BBEFF", "BEEFF" }, "A=sage B=terracotta C=gold D=sage E=lavender F=sage G=rose", "A=2 B=3 C=2 D=3 E=2 F=2 G=3"),
                    D(new[] { "CCAAG", "CCAAG", "ECDGG", "EFDDB", "EFFFB" }, "A=lavender B=sage C=blue D=gold E=gold F=rose G=terracotta", "B=1 C=1 D=2 E=1 F=3 G=3"),
                    D(new[] { "CCHHA", "CBHHA", "CBBAA", "EGGFF", "EEDDF" }, "A=lavender B=lavender C=gold D=sage E=blue F=rose G=terracotta H=terracotta", "B=2 D=1 E=3 F=3 G=3 H=1"),
                };
                var hardDefs = new[]
                {
                    D(new[] { "DDDCC", "DECCG", "DEAAG", "BEFFG", "BBFFF" }, "A=sage B=terracotta C=blue D=sage E=terracotta F=blue G=terracotta", "A=2 B=3 C=3 D=3 E=2 G=1"),
                    D(new[] { "DDDCC", "DHFFC", "EHHFF", "EAHGG", "EAABB" }, "A=sage B=blue C=rose D=sage E=gold F=blue G=gold H=rose", "A=1 B=3 D=1 E=3 F=3 G=1 H=3"),
                    D(new[] { "FFFBBB", "FDDBHH", "DDDAHH", "IEEAAC", "IIEGGC", "IIEGGC" }, "A=terracotta B=gold C=terracotta D=rose E=blue F=blue G=rose H=gold I=terracotta", "A=2 B=2 E=2 F=3 G=3 H=1 I=1"),
                    D(new[] { "HHGGG", "HDCEE", "DDCCE", "AABCF", "AABBF" }, "A=blue B=terracotta C=sage D=rose E=blue F=sage G=terracotta H=sage", "A=2 B=3 C=3 D=1 E=1 F=2 G=1", true),
                    D(new[] { "FFCCCA", "FEECAA", "FDEEAA", "DDIIHH", "DGGIHH", "GGGBBB" }, "A=terracotta B=gold C=blue D=gold E=lavender F=terracotta G=blue H=lavender I=rose", "A=1 B=2 C=2 D=3 E=2 F=2 G=1 H=2", true),
                    D(new[] { "AAABHH", "AIFBBH", "IIFBDD", "JJFCCD", "EGGGCD", "EEGGCC" }, "A=gold B=blue C=gold D=terracotta E=blue F=rose G=lavender H=blue I=rose J=terracotta", "A=1 B=3 E=1 F=1 G=2 H=1 I=3 J=3", true),
                };
                for (int i = 0; i < easyDefs.Length; i++) easy.puzzles.Add(Build(easy, easyDefs[i], "easy-" + (i + 1)));
                for (int i = 0; i < mediumDefs.Length; i++) medium.puzzles.Add(Build(medium, mediumDefs[i], "medium-" + (i + 1)));
                for (int i = 0; i < hardDefs.Length; i++) hard.puzzles.Add(Build(hard, hardDefs[i], "hard-" + (i + 1)));
                return all = new List<Difficulty> { easy, medium, hard, extra };
            }
        }

        static Puzzle Build(Difficulty d, Def def, string id)
        {
            var pz = new Puzzle
            {
                id = id, guides = d.guides, assist = d.assist, safetyNet = d.safetyNet, flips = d.flips, ripper = d.ripper, thread = d.thread,
                hiddenReference = d.hiddenReference || def.hidden, memorizeSeconds = d.memorizeSeconds, maxPeeks = d.maxPeeks, peekSeconds = d.peekSeconds,
                size = def.layout.Length, layout = def.layout, fabrics = def.fabrics,
            };
            var byLetter = new Dictionary<char, List<Vector2Int>>(); var order = new List<char>();
            for (int y = 0; y < def.layout.Length; y++)
                for (int x = 0; x < def.layout[y].Length; x++)
                {
                    char l = def.layout[y][x];
                    if (!byLetter.ContainsKey(l)) { byLetter[l] = new List<Vector2Int>(); order.Add(l); }
                    byLetter[l].Add(new Vector2Int(x, y));
                    pz.fabricAt[new Vector2Int(x, y)] = def.fabrics[l];
                }
            var pieces = order.Select(l => MakePiece(l.ToString(), def.fabrics[l], byLetter[l], def.turns.TryGetValue(l, out var t) ? t : 0, def.flipped.TryGetValue(l, out var f) && f, pz.flips)).ToList();
            for (int i = 0; i < def.decoys.Count; i++) { var dc = def.decoys[i]; pieces.Add(MakePiece("decoy-" + (i + 1), dc.fabric, dc.cells, dc.turns, dc.flipped, pz.flips)); }
            pz.pieces = Shuffle(pieces, MakeRandom(id));
            return pz;
        }

        static Piece MakePiece(string id, string fabric, List<Vector2Int> cells, int turns, bool flipped, bool withFlips)
        {
            var shape = Normalize(cells);
            return new Piece { id = id, fabric = fabric, shape = shape, typeKey = fabric + "#" + Canonical(shape, withFlips), initialRotation = turns, initialFlip = withFlips && flipped };
        }

        // ================================================================== generated quilts (Extra Hard)
        const string Letters = "ABCDEFGHIJKLMNOPQRSTUVWXYZ";
        const int DecoyCount = 3;

        static uint Hash(string text) { uint h = 2166136261; foreach (char c in text) { h ^= c; h = unchecked(h * 16777619); } return h; }
        /// <summary>Seeded random numbers in [0, 1) (mulberry32, as in the web game).</summary>
        public static Func<double> MakeRandom(string seedText)
        {
            uint seed = Hash(seedText);
            return () =>
            {
                unchecked
                {
                    seed += 0x6d2b79f5; uint t = seed;
                    t = (t ^ (t >> 15)) * (t | 1);
                    t ^= t + (t ^ (t >> 7)) * (t | 61);
                    return (t ^ (t >> 14)) / 4294967296.0;
                }
            };
        }
        static T Pick<T>(IList<T> items, Func<double> r) => items[(int)Math.Floor(r() * items.Count)];
        public static List<T> Shuffle<T>(IEnumerable<T> items, Func<double> r)
        {
            var l = items.ToList();
            for (int i = l.Count - 1; i > 0; i--) { int j = (int)Math.Floor(r() * (i + 1)); var tmp = l[i]; l[i] = l[j]; l[j] = tmp; }
            return l;
        }

        static Dictionary<Vector2Int, int> RegionIndex(List<List<Vector2Int>> regions)
        {
            var at = new Dictionary<Vector2Int, int>();
            for (int id = 0; id < regions.Count; id++) foreach (var c in regions[id]) at[c] = id;
            return at;
        }
        static List<int> NeighbourIds(List<Vector2Int> cells, int id, Dictionary<Vector2Int, int> at)
        {
            var found = new List<int>();
            foreach (var c in cells) foreach (var n in Neighbours) if (at.TryGetValue(c + n, out var o) && o != id && !found.Contains(o)) found.Add(o);
            return found;
        }
        static List<List<Vector2Int>> MergeSlivers(List<List<Vector2Int>> regions)
        {
            var live = regions.Select(c => c.ToList()).ToList();
            for (; ; )
            {
                int id = live.FindIndex(c => c.Count > 0 && c.Count < 3);
                if (id == -1) return live.Where(c => c.Count > 0).ToList();
                var near = NeighbourIds(live[id], id, RegionIndex(live));
                var target = near.OrderBy(a => live[a].Count).First();
                live[target].AddRange(live[id]); live[id] = new List<Vector2Int>();
            }
        }
        static List<List<Vector2Int>> Partition(int size, Func<double> r)
        {
            List<List<Vector2Int>> regions = null;
            for (int attempt = 0; attempt < 30; attempt++)
            {
                var owner = new int[size, size]; for (int y = 0; y < size; y++) for (int x = 0; x < size; x++) owner[y, x] = -1;
                var grown = new List<List<Vector2Int>>();
                for (int sy = 0; sy < size; sy++)
                    for (int sx = 0; sx < size; sx++)
                    {
                        if (owner[sy, sx] != -1) continue;
                        int id = grown.Count, target = 3 + (int)Math.Floor(r() * 3);
                        var cells = new List<Vector2Int> { new Vector2Int(sx, sy) }; owner[sy, sx] = id;
                        while (cells.Count < target)
                        {
                            var frontier = new List<Vector2Int>();
                            foreach (var c in cells) foreach (var n in Neighbours) { var q = c + n; if (q.x >= 0 && q.y >= 0 && q.x < size && q.y < size && owner[q.y, q.x] == -1) frontier.Add(q); }
                            if (frontier.Count == 0) break;
                            var pick = Pick(frontier, r); owner[pick.y, pick.x] = id; cells.Add(pick);
                        }
                        grown.Add(cells);
                    }
                regions = MergeSlivers(grown);
                if (regions.All(c => c.Count <= 6)) break;
            }
            return regions;
        }
        static List<string> AssignFabrics(List<List<Vector2Int>> regions, int size, Func<double> r)
        {
            var at = RegionIndex(regions);
            var palette = Shuffle(FabricNames.Keys, r).Take(size == 6 ? 4 : 5).ToList();
            var fabrics = new string[regions.Count];
            for (int id = 0; id < regions.Count; id++)
            {
                var near = NeighbourIds(regions[id], id, at).Select(o => fabrics[o]).Where(f => f != null).ToList();
                var fresh = palette.Where(f => !near.Contains(f)).ToList();
                fabrics[id] = near.Count > 0 && (r() < 0.3 || fresh.Count == 0) ? Pick(near, r) : Pick(fresh, r);
            }
            return fabrics.ToList();
        }
        static List<Vector2Int> ShapeVariant(List<Vector2Int> cells, Func<double> r)
        {
            var taken = new HashSet<Vector2Int>(cells);
            for (int tries = 0; tries < 40; tries++)
            {
                int dropped = (int)Math.Floor(r() * cells.Count);
                var kept = cells.Where((_, i) => i != dropped).ToList();
                if (!Connected(kept)) continue;
                var spots = new List<Vector2Int>();
                foreach (var c in kept) foreach (var n in Neighbours) if (!taken.Contains(c + n)) spots.Add(c + n);
                var variant = Normalize(kept.Concat(new[] { Pick(spots, r) }));
                if (Canonical(variant, true) != Canonical(cells, true)) return variant;
            }
            return null;
        }
        static List<(string fabric, List<Vector2Int> cells)> MakeDecoys(List<List<Vector2Int>> regions, List<string> fabrics, Func<double> r)
        {
            var used = new HashSet<string>(regions.Select((c, id) => fabrics[id] + "#" + Canonical(Normalize(c), true)));
            var boardFabrics = fabrics.Distinct().ToList();
            var decoys = new List<(string, List<Vector2Int>)>();
            foreach (int id in Shuffle(Enumerable.Range(0, regions.Count), r))
            {
                if (decoys.Count == DecoyCount) break;
                var cells = Normalize(regions[id]);
                var others = boardFabrics.Where(f => f != fabrics[id]).ToList();
                (string fabric, List<Vector2Int> cells) decoy = decoys.Count < DecoyCount - 1 ? (fabrics[id], ShapeVariant(cells, r)) : (others.Count > 0 ? Pick(others, r) : null, cells);
                if (decoy.cells == null || decoy.fabric == null) continue;
                var key = decoy.fabric + "#" + Canonical(decoy.cells, true);
                if (!used.Add(key)) continue;
                decoys.Add(decoy);
            }
            return decoys;
        }
        static Def GenerateDefinition(int seed)
        {
            var r = MakeRandom("quilt-" + seed);
            int size = r() < 0.6 ? 6 : 7;
            var regions = Partition(size, r);
            var regionFabrics = AssignFabrics(regions, size, r);
            var rows = new char[size, size];
            var def = new Def { fabrics = new Dictionary<char, string>(), hidden = true };
            for (int id = 0; id < regions.Count; id++)
            {
                char l = Letters[id];
                foreach (var c in regions[id]) rows[c.y, c.x] = l;
                def.fabrics[l] = regionFabrics[id];
                def.turns[l] = (int)Math.Floor(r() * 4);
                def.flipped[l] = r() < 0.5;
            }
            foreach (var d in MakeDecoys(regions, regionFabrics, r)) def.decoys.Add((d.fabric, d.cells, (int)Math.Floor(r() * 4), r() < 0.5));
            def.layout = Enumerable.Range(0, size).Select(y => new string(Enumerable.Range(0, size).Select(x => rows[y, x]).ToArray())).ToArray();
            return def;
        }
    }
}
