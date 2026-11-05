using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace SidneyHarbor.Game
{
    /// <summary>The Notions Cabinet's rules, ported from the web game's puzzle.js / levels.js: drawers, the spare tray,
    /// stacked and tied drawers, legal moves, and the A* solver behind hints and dead-end checks.  Pure C# (no Unity),
    /// so the solver can run on a worker thread.</summary>
    public static class ArcNotionsRules
    {
        public sealed class Item { public string id, type; }
        public sealed class Comp
        {
            public string id, kind, label, tiedUntil; public bool stacked; public Item[] slots;
            public Comp With(Item[] s) => new Comp { id = id, kind = kind, label = label, tiedUntil = tiedUntil, stacked = stacked, slots = s };
        }
        public sealed class Level
        {
            public string id; public int capacity, spare, number; public string[] drawers, labels; public Dictionary<int, string> tied = new Dictionary<int, string>();
            public bool stacked, wrapped, budget;
        }
        public sealed class Difficulty { public string id, name, emoji; public List<Level> puzzles = new List<Level>(); }

        // ------------------------------------------------------------------ the catalogue
        public static readonly string[] ItemOrder = { "woodButton", "pearlButton", "blueButton", "spoolRose", "spoolSage", "spoolBlue", "spoolGold", "thimble", "yarn", "scissors", "pins", "ribbon", "needle" };
        public static readonly Dictionary<string, string> ItemNames = new Dictionary<string, string>
        {
            { "woodButton", "Wooden button" }, { "pearlButton", "Pearl button" }, { "blueButton", "Blue button" }, { "spoolRose", "Rose thread" }, { "spoolSage", "Sage thread" },
            { "spoolBlue", "Blue thread" }, { "spoolGold", "Gold thread" }, { "thimble", "Thimble" }, { "yarn", "Ball of yarn" }, { "scissors", "Scissors" }, { "pins", "Pins" }, { "ribbon", "Ribbon" }, { "needle", "Needle" },
        };
        static readonly Dictionary<string, int> Pars = new Dictionary<string, int>
        {
            { "easy-1", 6 }, { "easy-2", 7 }, { "easy-3", 8 }, { "easy-4", 8 }, { "easy-5", 10 }, { "medium-1", 8 }, { "medium-2", 8 }, { "medium-3", 9 }, { "medium-4", 10 }, { "medium-5", 10 },
            { "hard-1", 11 }, { "hard-2", 11 }, { "hard-3", 12 }, { "hard-4", 12 }, { "hard-5", 12 }, { "extra-1", 20 }, { "extra-2", 21 }, { "extra-3", 21 }, { "extra-4", 22 }, { "extra-5", 23 },
        };
        public static int Par(Level l) => Pars.TryGetValue(l.id, out var p) ? p : 0;

        static Level L(int cap, string[] drawers, string[] labels = null, int spare = 0, Dictionary<int, string> tied = null) => new Level { capacity = cap, drawers = drawers, labels = labels, spare = spare, tied = tied ?? new Dictionary<int, string>() };

        static List<Difficulty> all;
        public static List<Difficulty> Difficulties
        {
            get
            {
                if (all != null) return all;
                var easy = new Difficulty { id = "easy", name = "Easy", emoji = "basket" };
                easy.puzzles.AddRange(new[]
                {
                    L(3, new[] { "scissors woodButton scissors", "yarn yarn woodButton", "yarn scissors woodButton" }, new[] { "woodButton", "yarn", "scissors" }, 2),
                    L(3, new[] { "ribbon thimble needle", "thimble needle ribbon", "ribbon thimble needle" }, new[] { "thimble", "ribbon", "needle" }, 1),
                    L(3, new[] { "woodButton pins pins", "yarn woodButton pins", "woodButton yarn yarn" }, new[] { "yarn", "pins", "woodButton" }, 1),
                    L(3, new[] { "scissors ribbon scissors", "ribbon yarn scissors", "thimble ribbon thimble", "yarn thimble yarn" }, new[] { "scissors", "thimble", "ribbon", "yarn" }, 2),
                    L(3, new[] { "needle thimble pins", "woodButton needle woodButton", "woodButton pins thimble", "thimble needle pins" }, new[] { "needle", "pins", "woodButton", "thimble" }, 1),
                });
                var medium = new Difficulty { id = "medium", name = "Medium", emoji = "thread" };
                medium.puzzles.AddRange(new[]
                {
                    L(3, new[] { "woodButton pearlButton yarn", "woodButton scissors pearlButton", "pearlButton scissors woodButton", ". yarn .", "yarn . scissors" }),
                    L(3, new[] { "spoolGold spoolBlue spoolRose", "spoolRose spoolSage spoolSage", "spoolRose spoolGold spoolBlue", "spoolGold spoolBlue spoolSage" }, null, 1),
                    L(3, new[] { "woodButton pearlButton thimble", "thimble blueButton pearlButton", "blueButton pearlButton woodButton", "blueButton thimble woodButton" }, null, 1),
                    L(3, new[] { "ribbon spoolRose spoolRose", "spoolBlue needle pins", "needle spoolBlue ribbon", ". . .", "pins spoolRose spoolBlue", "pins needle ribbon" }),
                    L(3, new[] { "woodButton spoolSage pearlButton", "thimble woodButton thimble", "pearlButton thimble spoolGold", "spoolGold pearlButton spoolSage", "spoolGold spoolSage woodButton" }, null, 1),
                });
                var hard = new Difficulty { id = "hard", name = "Hard", emoji = "drawer" };
                hard.puzzles.AddRange(new[]
                {
                    L(3, new[] { "needle spoolBlue .", "needle pearlButton pearlButton", "spoolBlue spoolSage .", "needle spoolSage .", "pearlButton spoolBlue spoolSage" }, null, 1),
                    L(3, new[] { "scissors spoolRose .", "spoolRose ribbon spoolSage", "ribbon scissors .", "scissors spoolSage .", "spoolRose ribbon spoolSage" }, null, 1),
                    L(3, new[] { "scissors yarn ribbon", "spoolGold yarn .", "ribbon spoolGold .", "scissors ribbon .", "scissors yarn spoolGold" }),
                    L(3, new[] { "spoolGold needle spoolRose", "spoolRose pearlButton spoolGold", "needle pearlButton spoolGold", "pearlButton spoolRose needle" }, null, 2),
                    L(3, new[] { "pearlButton spoolRose blueButton", "pearlButton . .", "spoolRose blueButton spoolGold", "pearlButton spoolGold .", "blueButton spoolGold spoolRose" }),
                });
                foreach (var l in hard.puzzles) l.stacked = true;
                var extra = new Difficulty { id = "extra", name = "Extra Hard", emoji = "knot" };
                extra.puzzles.AddRange(new[]
                {
                    L(4, new[] { "thimble spoolRose thimble pearlButton", "spoolRose woodButton thimble woodButton", "pearlButton spoolGold spoolRose .", "woodButton spoolGold . .", "pearlButton pearlButton thimble .", "woodButton spoolGold spoolRose spoolGold" }, null, 1, new Dictionary<int, string> { { 2, "thimble" } }),
                    L(4, new[] { "spoolSage spoolSage spoolBlue .", "spoolBlue pearlButton thimble pearlButton", "spoolSage spoolBlue spoolRose .", "thimble spoolRose spoolSage spoolRose", "pearlButton thimble . .", "thimble spoolRose pearlButton spoolBlue" }, null, 0, new Dictionary<int, string> { { 3, "spoolBlue" } }),
                    L(4, new[] { "pearlButton spoolBlue pearlButton .", "spoolRose spoolBlue spoolBlue .", "pearlButton spoolRose spoolRose spoolSage", "spoolSage pearlButton thimble .", "spoolSage thimble spoolSage spoolBlue", "thimble spoolRose thimble ." }, null, 1, new Dictionary<int, string> { { 4, "pearlButton" } }),
                    L(4, new[] { "spoolRose pearlButton spoolGold pearlButton", "spoolRose woodButton pearlButton .", "spoolRose spoolRose . .", "pearlButton spoolGold thimble woodButton", "woodButton thimble spoolGold spoolGold", "woodButton thimble thimble ." }, null, 1, new Dictionary<int, string> { { 5, "spoolGold" } }),
                    L(4, new[] { "spoolBlue thimble thimble .", "woodButton pearlButton pearlButton spoolSage", "spoolBlue pearlButton spoolBlue .", "woodButton thimble spoolBlue .", "thimble spoolSage spoolSage .", "woodButton spoolSage pearlButton woodButton" }, null, 1, new Dictionary<int, string> { { 0, "spoolSage" } }),
                });
                foreach (var l in extra.puzzles) { l.stacked = true; l.wrapped = true; l.budget = true; }
                all = new List<Difficulty> { easy, medium, hard, extra };
                foreach (var d in all) for (int i = 0; i < d.puzzles.Count; i++) { d.puzzles[i].id = d.id + "-" + (i + 1); d.puzzles[i].number = i + 1; }
                return all;
            }
        }

        public static string[] Parse(string spec) => spec.Trim().Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
        public static List<string> LevelTypes(Level l) { var present = new HashSet<string>(l.drawers.SelectMany(Parse).Where(t => t != ".")); return ItemOrder.Where(present.Contains).ToList(); }

        // ------------------------------------------------------------------ the board
        public static Comp[] CreateBoard(Level l)
        {
            int next = 0;
            Comp Make(string kind, string id, string label, IEnumerable<string> types, bool stacked, string tied) => new Comp
            {
                id = id, kind = kind, label = label, stacked = stacked, tiedUntil = tied,
                slots = types.Select(t => t == "." ? null : new Item { id = "i" + (++next), type = t }).ToArray(),
            };
            var list = new List<Comp>();
            for (int i = 0; i < l.drawers.Length; i++)
            {
                var types = Parse(l.drawers[i]).ToList();
                if (l.stacked) types = types.Where(t => t != ".").Concat(types.Where(t => t == ".")).ToList();
                list.Add(Make("drawer", "d" + i, l.labels != null ? l.labels[i] : null, types, l.stacked, l.tied.TryGetValue(i, out var t) ? t : null));
            }
            if (l.spare > 0) list.Add(Make("spare", "spare", null, Enumerable.Repeat(".", l.spare), false, null));
            return list.ToArray();
        }

        public static int TopSlot(Comp c) { for (int s = c.slots.Length - 1; s >= 0; s--) if (c.slots[s] != null) return s; return -1; }
        public static List<string> Uncovered(Comp[] b) => b.SelectMany(c => !c.stacked ? c.slots.Where(i => i != null).Select(i => i.id) : (TopSlot(c) < 0 ? Enumerable.Empty<string>() : new[] { c.slots[TopSlot(c)].id })).ToList();
        public static Dictionary<string, int> Totals(Comp[] b) { var t = new Dictionary<string, int>(); foreach (var c in b) foreach (var i in c.slots) if (i != null) t[i.type] = (t.TryGetValue(i.type, out var n) ? n : 0) + 1; return t; }

        public static bool IsComplete(Comp[] b, int index, Dictionary<string, int> totals = null)
        {
            totals = totals ?? Totals(b);
            var c = b[index];
            if (c.kind == "spare") return false;
            var first = c.slots[0];
            if (first == null) return false;
            return c.slots.All(i => i != null && i.type == first.type) && (c.label == null || c.label == first.type) && totals[first.type] == c.slots.Length;
        }
        public static bool[] CompleteFlags(Comp[] b) { var t = Totals(b); return b.Select((_, i) => IsComplete(b, i, t)).ToArray(); }
        public static bool[] OpenFlags(Comp[] b, bool[] complete = null)
        {
            complete = complete ?? CompleteFlags(b);
            return b.Select(c => c.tiedUntil == null || b.Where((o, i) => complete[i] && o.slots[0].type == c.tiedUntil).Any()).ToArray();
        }
        public static bool IsSolved(Comp[] b) { var cf = CompleteFlags(b); return b.Select((c, i) => cf[i] || c.slots.All(x => x == null)).All(x => x); }

        public static (int index, int slot, Item item)? Find(Comp[] b, string itemId)
        {
            for (int i = 0; i < b.Length; i++) for (int s = 0; s < b[i].slots.Length; s++) if (b[i].slots[s]?.id == itemId) return (i, s, b[i].slots[s]);
            return null;
        }

        public static string PickProblem(Comp[] b, string itemId, bool[] complete = null, bool[] open = null)
        {
            complete = complete ?? CompleteFlags(b); open = open ?? OpenFlags(b, complete);
            var f = Find(b, itemId);
            if (f == null) return "missing";
            if (complete[f.Value.index]) return "locked";
            if (!open[f.Value.index]) return "tied";
            if (b[f.Value.index].stacked && f.Value.slot != TopSlot(b[f.Value.index])) return "buried";
            return null;
        }

        public static string MoveProblem(Comp[] b, string itemId, int to)
        {
            var f = Find(b, itemId);
            if (f == null) return "missing";
            if (f.Value.index == to) return "same";
            var complete = CompleteFlags(b); var open = OpenFlags(b, complete);
            var p = PickProblem(b, itemId, complete, open);
            if (p != null) return p;
            if (!open[to]) return "tied-target";
            if (!b[to].slots.Any(i => i == null)) return "full";
            return null;
        }

        public static bool HasLegalMove(Comp[] b, bool[] complete, bool[] open)
        {
            bool Room(int i) => open[i] && b[i].slots.Any(x => x == null);
            return Uncovered(b).Any(id =>
            {
                if (PickProblem(b, id, complete, open) != null) return false;
                int from = Find(b, id).Value.index;
                return Enumerable.Range(0, b.Length).Any(i => i != from && Room(i));
            });
        }

        public static Comp[] Move(Comp[] b, string itemId, int to, int toSlot = -1)
        {
            var f = Find(b, itemId).Value;
            int firstEmpty = Array.FindIndex(b[to].slots, i => i == null);
            int target = b[to].stacked ? firstEmpty : (toSlot >= 0 && b[to].slots[toSlot] == null ? toSlot : firstEmpty);
            return b.Select((c, i) =>
            {
                if (i != f.index && i != to) return c;
                var s = (Item[])c.slots.Clone();
                if (i == f.index) s[f.slot] = null;
                if (i == to) s[target] = f.item;
                return c.With(s);
            }).ToArray();
        }

        // ------------------------------------------------------------------ solver (A*, compartments as strings of type codes)
        sealed class Node { public string[] state; public string key; public int g; public double f; public Node parent; public (int from, int to, char type) move; }

        public static (List<(int from, int to, string type)> plan, bool exhausted) Search(Comp[] b, int limit = 250000, double weight = 1)
        {
            var typeIds = Totals(b).Keys.ToList();
            var code = typeIds.Select((t, i) => (t, (char)('a' + i))).ToDictionary(x => x.t, x => x.Item2);
            int n = b.Length;
            var caps = b.Select(c => c.slots.Length).ToArray();
            var spare = b.Select(c => c.kind == "spare").ToArray();
            var stacked = b.Select(c => c.stacked).ToArray();
            var labels = b.Select(c => c.label != null ? code[c.label] : '\0').ToArray();
            var tied = b.Select(c => c.tiedUntil != null && code.ContainsKey(c.tiedUntil) ? code[c.tiedUntil] : '\0').ToArray();
            var totals = Totals(b).ToDictionary(kv => code[kv.Key], kv => kv.Value);
            var codes = totals.Keys.ToList();
            bool allLabelled = b.All(c => c.kind == "spare" || c.label != null);
            bool anyStacked = stacked.Any(x => x);

            bool Uniform(string s) { for (int k = 1; k < s.Length; k++) if (s[k] != s[0]) return false; return true; }
            bool Complete(string s, int i) => !spare[i] && s.Length == caps[i] && Uniform(s) && (labels[i] == '\0' || labels[i] == s[0]) && totals[s[0]] == caps[i];
            bool IsOpen(string[] st, int i) { if (tied[i] == '\0') return true; for (int j = 0; j < st.Length; j++) if (st[j].Length > 0 && st[j][0] == tied[i] && Complete(st[j], j)) return true; return false; }
            int Estimate(string[] st)
            {
                int moves = 0;
                if (allLabelled) { for (int i = 0; i < st.Length; i++) foreach (char ch in st[i]) if (labels[i] != ch) moves++; return moves; }
                foreach (char ch in codes)
                {
                    int best = 0;
                    for (int i = 0; i < st.Length; i++)
                    {
                        if (spare[i] || caps[i] < totals[ch] || (labels[i] != '\0' && labels[i] != ch)) continue;
                        int count = 0; var s = st[i];
                        if (anyStacked) { while (count < s.Length && s[count] == ch) count++; }
                        else foreach (char x in s) if (x == ch) count++;
                        if (count > best) best = count;
                    }
                    moves += totals[ch] - best;
                }
                return moves;
            }
            string Sorted(IEnumerable<char> cs) { var a = cs.ToArray(); Array.Sort(a); return new string(a); }

            var start = b.Select(c => { var cs = c.slots.Where(x => x != null).Select(x => code[x.type]); return c.stacked ? new string(cs.ToArray()) : Sorted(cs); }).ToArray();
            var open = new SortedSet<(double f, int ng, long seq)>();
            var nodes = new Dictionary<long, Node>();
            var best = new Dictionary<string, int>();
            long seq = 0;
            void Push(Node node) { long id = seq++; nodes[id] = node; open.Add((node.f, -node.g, id)); }
            string Key(string[] st) => string.Join("|", st);
            var sk = Key(start); best[sk] = 0;
            Push(new Node { state = start, key = sk, g = 0, f = weight * Estimate(start) });
            int explored = 0;
            while (open.Count > 0)
            {
                var top = open.Min; open.Remove(top);
                var node = nodes[top.seq]; nodes.Remove(top.seq);
                if (best[node.key] < node.g) continue;
                bool done = true; for (int i = 0; i < n; i++) if (node.state[i].Length > 0 && !Complete(node.state[i], i)) { done = false; break; }
                if (done)
                {
                    var moves = new List<(int, int, string)>();
                    for (var cur = node; cur.parent != null; cur = cur.parent) moves.Add((cur.move.from, cur.move.to, typeIds[cur.move.type - 'a']));
                    moves.Reverse();
                    return (moves, false);
                }
                if (++explored > limit) return (null, false);
                var st = node.state;
                var usable = Enumerable.Range(0, n).Select(i => IsOpen(st, i)).ToArray();
                for (int from = 0; from < n; from++)
                {
                    var src = st[from];
                    if (src.Length == 0 || !usable[from] || Complete(src, from)) continue;
                    for (int k = stacked[from] ? src.Length - 1 : 0; k < src.Length; k++)
                    {
                        char ch = src[k];
                        if (!stacked[from] && k > 0 && src[k - 1] == ch) continue;
                        string remaining = src.Remove(k, 1);
                        var emptyCaps = new HashSet<int>();
                        for (int to = 0; to < n; to++)
                        {
                            if (to == from || !usable[to] || st[to].Length >= caps[to]) continue;
                            if (st[to].Length == 0 && !spare[to] && labels[to] == '\0')
                            {
                                if (!emptyCaps.Add(caps[to])) continue;
                                if (src.Length == 1 && !spare[from] && labels[from] == '\0' && caps[from] == caps[to]) continue;
                            }
                            var nx = (string[])st.Clone();
                            nx[from] = remaining;
                            nx[to] = stacked[to] ? st[to] + ch : Sorted(st[to] + ch);
                            var key = Key(nx); int g = node.g + 1;
                            if (best.TryGetValue(key, out var bg) && bg <= g) continue;
                            best[key] = g;
                            Push(new Node { state = nx, key = key, g = g, f = g + weight * Estimate(nx), parent = node, move = (from, to, ch) });
                        }
                    }
                }
            }
            return (null, true);
        }

        public static (string itemId, int toIndex, int toSlot, int movesLeft)? NextHint(Comp[] b)
        {
            var plan = Search(b, 40000).plan ?? Search(b, 150000, 2).plan;
            if (plan == null || plan.Count == 0) return null;
            var (from, to, type) = plan[0];
            var item = b[from].stacked ? b[from].slots[TopSlot(b[from])] : b[from].slots.First(s => s?.type == type);
            return (item.id, to, Array.FindIndex(b[to].slots, s => s == null), plan.Count);
        }

        /// <summary>A cabinet that can never be sorted again: nothing can move, or (on tight cabinets) a full search finds no way.</summary>
        public static bool IsDeadEnd(Comp[] b)
        {
            if (IsSolved(b)) return false;
            var complete = CompleteFlags(b); var open = OpenFlags(b, complete);
            if (!HasLegalMove(b, complete, open)) return true;
            int slack = 0; for (int i = 0; i < b.Length; i++) if (open[i]) slack += b[i].slots.Count(x => x == null);
            if (slack > 2) return false;
            var (plan, exhausted) = Search(b, 20000);
            return exhausted && plan == null;
        }

        // ------------------------------------------------------------------ scoring
        public static int Grace(int par) => Math.Max(2, (int)Math.Ceiling(par * 0.25));
        public static int StarsFor(int moves, int par, int hints) { int m = moves <= par ? 3 : moves <= par + Grace(par) ? 2 : 1; return Math.Max(1, m - hints); }
        public static int BudgetFor(Level l, int par) => l.budget ? par + Math.Max(3, (int)Math.Ceiling(par * 0.3)) : -1;
    }
}
