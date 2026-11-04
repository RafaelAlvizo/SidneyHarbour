using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;
using static System.FormattableString;

namespace SidneyHarbor.Game
{
    /// <summary>Complete the Stitch (StitchingGame "four" pack): a sampler of embroidered tiles with one missing; pick
    /// which of four pieces completes it.  Fifteen samplers in three difficulties; each design is generated from its
    /// rules (row motif, column colour, quarter-turns, mirrors...).  The motifs are the original SVG stitch paths,
    /// drawn with <see cref="SidVector"/>.</summary>
    public sealed class ArcCompleteStitch : ArcGame
    {
        // ------------------------------------------------------------------ the pieces
        public sealed class Piece
        {
            public string motif = "rose", color = "rose", accent = "gold", frame = "scallop", symmetry;
            public int rotation, variant = 1, petals = 6; public bool mirrored; public string id;
            public Piece With(Action<Piece> f) { var p = (Piece)MemberwiseClone(); f?.Invoke(p); return p; }
            public string Key => $"{motif}|{color}|{accent}|{frame}|{symmetry}|{rotation}|{variant}|{petals}|{mirrored}";
        }
        sealed class Puzzle { public string id, difficulty, layout, hint, success; public int cols, rows, missR, missC; public Piece[,] grid; public Piece[] choices; public int answer; }

        static readonly Dictionary<string, Color> Colors = new Dictionary<string, Color>
        {
            { "rose", SidUI.Hex("#ac6570") }, { "sage", SidUI.Hex("#627e58") }, { "blue", SidUI.Hex("#587f98") }, { "gold", SidUI.Hex("#af833e") },
            { "burgundy", SidUI.Hex("#854757") }, { "cream", SidUI.Hex("#e6d5ad") }, { "brown", SidUI.Hex("#806047") },
        };
        static readonly string[] Difficulties = { "beginner", "intermediate", "advanced" };
        static readonly string[] ColorCycle = { "blue", "rose", "sage", "gold", "burgundy" }, Motifs = { "rose", "sprig", "daisy", "leaf", "star" }, Frames = { "diamond", "circle", "square", "scallop", "knot" };
        static readonly Dictionary<string, string> Retry = new Dictionary<string, string> { { "beginner", "Look at the whole pattern again." }, { "intermediate", "More than one detail is changing." }, { "advanced", "Compare the relationships across the entire design." } };

        static Piece P(string motif = "rose", string color = "rose", Action<Piece> extra = null) { var p = new Piece { motif = motif, color = color }; extra?.Invoke(p); return p; }
        static Piece[,] Grid(int rows, int cols, Func<int, int, Piece> rule) { var g = new Piece[rows, cols]; for (int r = 0; r < rows; r++) for (int c = 0; c < cols; c++) g[r, c] = rule(r, c); return g; }
        static Puzzle Make(string id, string diff, string layout, Piece[,] tiles, int row, int col, Action<Piece>[] changes, string hint, string success, int answerIndex = 0)
        {
            var answer = tiles[row, col];
            var options = changes.Select(ch => answer.With(ch)).ToList();
            options.Insert(answerIndex, answer);
            for (int i = 0; i < options.Count; i++) options[i] = options[i].With(p => p.id = id + "-" + i);
            var board = (Piece[,])tiles.Clone(); board[row, col] = null;
            return new Puzzle { id = id, difficulty = diff, layout = layout, cols = tiles.GetLength(1), rows = tiles.GetLength(0), grid = board, missR = row, missC = col, choices = options.ToArray(), answer = answerIndex, hint = hint, success = success };
        }
        static Piece Reflected(int r, int c, int n, Piece b) { bool left = c < (n - 1) / 2f, top = r < (n - 1) / 2f; return b.With(p => { p.rotation = top ? 0 : 180; p.mirrored = left ? !top : top; }); }
        static Piece Quarter(int r, int c)
        {
            if (r == 2 && c == 2) return P("daisy", "gold", p => { p.frame = "scallop"; p.variant = 3; p.petals = 8; });
            int y = r - 2, x = c - 2, turn = 0;
            while (!(y < 0 && x >= 0)) { int ny = -x, nx = y; y = ny; x = nx; turn++; }
            int ay = Math.Abs(y), ax = Math.Abs(x);
            return P((ay + ax) % 2 == 1 ? "sprig" : "rose", ay == 2 ? "burgundy" : "sage", p => { p.frame = ax == 2 ? "diamond" : "scallop"; p.rotation = (360 - turn * 90) % 360; p.variant = 2; });
        }

        static Dictionary<string, Puzzle[]> levels;
        static Dictionary<string, Puzzle[]> Levels
        {
            get
            {
                if (levels != null) return levels;
                Action<Piece> A(Action<Piece> f) => f;
                levels = new Dictionary<string, Puzzle[]>
                {
                    { "beginner", new[] {
                        Make("floral-checker", "beginner", "grid", Grid(4, 4, (r, c) => P((r + c) % 2 == 1 ? "leaf" : "rose", (r + c) % 2 == 1 ? "sage" : "rose")), 2, 2,
                            new[] { A(p => p.color = "blue"), A(p => { p.motif = "leaf"; p.color = "sage"; }), A(p => p.mirrored = true) }, "Compare the two medallions along a row, then the row beneath it.", "The rose medallion restores the alternating floral blocks.", 1),
                        Make("thread-border", "beginner", "border", Grid(2, 6, (r, c) => P("daisy", new[] { "rose", "sage", "blue" }[c % 3], p => p.frame = "circle")), 0, 4,
                            new[] { A(p => p.color = "rose"), A(p => p.color = "blue"), A(p => p.color = "gold") }, "Follow the thread colours from left to right along each border.", "Rose, sage, blue repeats along both stitched borders.", 2),
                        Make("mirrored-vine", "beginner", "symmetrical", Grid(3, 4, (r, c) => P("sprig", r == 1 ? "rose" : "sage", p => { p.frame = "circle"; p.mirrored = c >= 2; p.variant = c == 0 || c == 3 ? 2 : 1; })), 1, 2,
                            new[] { A(p => p.mirrored = false), A(p => p.color = "blue"), A(p => p.variant = 2) }, "Compare the branches on opposite sides of the centre seam.", "The branch mirrors its partner across the centre seam.", 0),
                        Make("turning-garden", "beginner", "radial", Grid(3, 3, (r, c) =>
                        {
                            if (r == 1 && c == 1) return P("rose", "rose", p => { p.frame = "scallop"; p.variant = 3; });
                            int angle = r == 0 && c == 1 ? 0 : r == 1 && c == 2 ? 90 : r == 2 && c == 1 ? 180 : r == 1 && c == 0 ? 270 : -1;
                            return angle < 0 ? P("knot", "gold", p => p.frame = "diamond") : P("sprig", "sage", p => { p.rotation = angle; p.frame = "circle"; p.variant = 2; });
                        }), 1, 0, new[] { A(p => p.rotation = 0), A(p => p.rotation = 90), A(p => p.rotation = 180) }, "Trace the four leaf clusters clockwise around the central flower.", "Each cluster turns a quarter-turn around the flower.", 3),
                        Make("heirloom-border", "beginner", "border", Grid(2, 6, (r, c) => P(new[] { "rose", "diamond", "leaf" }[c % 3], new[] { "rose", "gold", "sage" }[c % 3], p => { p.frame = "square"; p.variant = 2; p.symmetry = r == 2 || c == 2 ? "both" : null; })), 1, 5,
                            new[] { A(p => { p.motif = "rose"; p.color = "rose"; }), A(p => { p.motif = "diamond"; p.color = "gold"; }), A(p => { p.motif = "leaf"; p.mirrored = true; }) }, "Follow the flower, diamond, and paired leaves along the stitched bands.", "The paired leaves complete the repeating border.", 1),
                    } },
                    { "intermediate", new[] {
                        Make("column-garden", "intermediate", "grid", Grid(4, 4, (r, c) => P(r % 2 == 1 ? "leaf" : "rose", ColorCycle[c], p => { p.frame = "diamond"; p.variant = 2; })), 3, 2,
                            new[] { A(p => p.motif = "rose"), A(p => p.color = "blue"), A(p => { p.motif = "rose"; p.color = "rose"; }) }, "Rows choose the motif; columns keep their thread colour.", "The leaf matches its row and sage matches its column.", 2),
                        Make("turning-diamonds", "intermediate", "radial", Grid(3, 3, (r, c) =>
                        {
                            var ring = new[] { (0, 0), (0, 1), (0, 2), (1, 2), (2, 2), (2, 1), (2, 0), (1, 0) };
                            int i = Array.FindIndex(ring, t => t.Item1 == r && t.Item2 == c);
                            return i < 0 ? P("rose", "gold", p => p.variant = 3) : P("diamond", i % 2 == 1 ? "blue" : "burgundy", p => { p.rotation = (i % 4) * 90; p.frame = "diamond"; p.variant = 2; });
                        }), 2, 1, new[] { A(p => p.rotation = 270), A(p => p.color = "burgundy"), A(p => { p.rotation = 180; p.color = "burgundy"; }) }, "Follow the outer ring clockwise: watch both the asymmetric bud and the thread colour.", "A quarter-turn and alternating blue thread complete the ring.", 0),
                        Make("two-fold-bloom", "intermediate", "symmetrical", Grid(4, 4, (r, c) => Reflected(r, c, 4, P(r == 0 || r == 3 ? "sprig" : "rose", c == 0 || c == 3 ? "sage" : "burgundy", p => { p.variant = 2; p.frame = "scallop"; }))), 3, 3,
                            new[] { A(p => p.mirrored = !p.mirrored), A(p => p.rotation = 0), A(p => p.color = "burgundy") }, "Fold the sampler across its centre, then from top to bottom.", "Both reflections agree on the lower corner branch.", 3),
                        Make("offset-rows", "intermediate", "grid", Grid(5, 5, (r, c) => P(new[] { "rose", "leaf", "diamond" }[(c + r % 2) % 3], r % 2 == 1 ? "blue" : "burgundy", p => { p.frame = "square"; p.variant = 2; p.symmetry = r == 2 || c == 2 ? "both" : null; })), 3, 3,
                            new[] { A(p => p.motif = "rose"), A(p => p.color = "burgundy"), A(p => p.motif = "diamond") }, "Compare matching rows: every other row starts one motif later and uses blue thread.", "The offset row needs a blue leaf medallion.", 1),
                        Make("nested-stitches", "intermediate", "grid", Grid(4, 4, (r, c) => P(new[] { "rose", "leaf", "star", "daisy" }[r], "burgundy", p => { p.frame = new[] { "diamond", "circle", "square", "scallop" }[c]; p.accent = "sage"; p.variant = 2; })), 2, 1,
                            new[] { A(p => p.frame = "diamond"), A(p => p.motif = "leaf"), A(p => { p.frame = "square"; p.motif = "daisy"; }) }, "Track the outer frames across a row and the inner flowers down a column.", "The circular frame and star satisfy the independent sequences.", 2),
                    } },
                    { "advanced", new[] {
                        Make("three-thread-laws", "advanced", "grid", Grid(5, 5, (r, c) => P(Motifs[r], ColorCycle[c], p => { p.rotation = ((r + c) % 4) * 90; p.frame = "diamond"; p.variant = 3; p.accent = "brown"; })), 3, 3,
                            new[] { A(p => p.motif = "daisy"), A(p => p.color = "blue"), A(p => p.rotation = 270) }, "Separate three rules: the row motif, column colour, and quarter-turn from each neighbour.", "Leaf, gold, and a half-turn satisfy all three rules.", 3),
                        Make("quarter-turn-medallion", "advanced", "medallion", Grid(5, 5, Quarter), 0, 3,
                            new[] { A(p => p.mirrored = true), A(p => p.rotation = 180), A(p => p.variant = 3) }, "Turn the whole medallion a quarter-turn; compare the matching sections and their small buds.", "The rotated section preserves every internal stitch.", 1),
                        Make("growing-blossoms", "advanced", "sequence", Grid(2, 5, (r, c) => P("daisy", new[] { "rose", "sage", "blue" }[c % 3], p => { p.petals = c + 4; p.rotation = c * 45; p.frame = "circle"; p.variant = 2; })), 0, 3,
                            new[] { A(p => p.petals = 6), A(p => p.color = "sage"), A(p => p.rotation = 90) }, "Across each ribbon, count petals, follow the colour cycle, and track the small branch as it turns.", "Seven petals, rose thread, and the next turn complete the blossom.", 0),
                        Make("woven-axes", "advanced", "grid", Grid(5, 5, (r, c) => P(Motifs[r], ColorCycle[(r + c) % 5], p => { p.frame = Frames[c]; p.variant = 3; p.accent = "brown"; })), 2, 3,
                            new[] { A(p => p.motif = "leaf"), A(p => p.frame = "circle"), A(p => p.color = "gold") }, "Each row keeps its motif, each column keeps its frame, and colours move one step along each row.", "The daisy, scalloped frame, and blue thread meet at this crossing.", 2),
                        Make("final-sampler", "advanced", "sampler", Grid(5, 5, (r, c) =>
                        {
                            bool edge = r == 0 || r == 4 || c == 0 || c == 4, corner = (r == 0 || r == 4) && (c == 0 || c == 4);
                            if (r == 2 && c == 2) return P("rose", "burgundy", p => { p.variant = 3; p.frame = "scallop"; p.symmetry = "both"; });
                            if (corner) return Reflected(r, c, 5, P("sprig", "sage", p => { p.frame = "knot"; p.variant = 3; }));
                            if (edge) return Reflected(r, c, 5, P((r + c) % 2 == 1 ? "diamond" : "star", (r + c) % 2 == 1 ? "gold" : "blue", p => { p.frame = "square"; p.variant = 2; p.symmetry = r == 2 || c == 2 ? "both" : null; }));
                            return Reflected(r, c, 5, P(c == 2 || r == 2 ? "daisy" : "rose", c == 2 || r == 2 ? "gold" : "burgundy", p => { p.frame = "circle"; p.variant = 3; p.symmetry = r == 2 || c == 2 ? "both" : null; }));
                        }), 4, 4, new[] { A(p => p.mirrored = !p.mirrored), A(p => p.color = "burgundy"), A(p => p.motif = "leaf") }, "Compare all four corners, then check how the border and flowers reflect across both centre seams.", "The sage branch mirrors the other corners and closes the sampler.", 1),
                    } },
                };
                return levels;
            }
        }

        // ------------------------------------------------------------------ drawing a tile (the original SVG, path for path)
        static readonly Dictionary<string, Sprite> tileCache = new Dictionary<string, Sprite>();

        public static Sprite Tile(Piece piece, int px = 192)
        {
            string key = piece.Key + "@" + px;
            if (tileCache.TryGetValue(key, out var s) && s) return s;
            var v = new SidVector(px, px, 100, 100);
            var color = Colors[piece.color]; var accent = Colors.TryGetValue(piece.accent ?? "gold", out var ac) ? ac : Colors["gold"];
            v.transform = SidVector.Aff.I;
            Frame(v, piece.frame, accent);
            var spots = piece.symmetry == "both"
                ? new[] { (32f, 32f, 1f, 1f), (68f, 32f, -1f, 1f), (32f, 68f, 1f, -1f), (68f, 68f, -1f, -1f) }
                : new[] { (50f, 50f, piece.mirrored ? -1f : 1f, 1f) };
            float k = piece.symmetry == "both" ? 0.48f : 1f;
            foreach (var (x, y, sx, sy) in spots)
            {
                var g = SidVector.Aff.T(x, y).Then(SidVector.Aff.R(piece.symmetry != null ? 0 : piece.rotation)).Then(SidVector.Aff.S(sx * k, sy * k));
                Motif(v, g, piece, color);
                Detail(v, g, piece, accent);
            }
            s = v.ToSprite("Stitch tile");
            tileCache[key] = s;
            return s;
        }

        static void St(SidVector v, string d, Color c, float w) => v.Stroke(d, c, w);
        static void FillSt(SidVector v, string d, Color c, float opacity, float w) { v.Fill(d, new Color(c.r, c.g, c.b, opacity)); v.Stroke(d, c, w); }
        static string Cross(float x, float y, float s = 2) => Invariant($"M{x - s} {y - s}l{s * 2} {s * 2}m0 {-s * 2}l{-s * 2} {s * 2}");

        static void Frame(SidVector v, string type, Color c)
        {
            const float w = 1.3f;
            switch (type)
            {
                case "circle": v.Circle(50, 50, 44, null, c, w); v.Circle(50, 50, 40, null, c, w, new[] { 1f, 4f }); break;
                case "diamond":
                    St(v, "M50 4 96 50 50 96 4 50ZM50 10 90 50 50 90 10 50Z", c, w);
                    foreach (var (x, y) in new[] { (12f, 12f), (88f, 12f), (12f, 88f), (88f, 88f) }) St(v, Cross(x, y, 3), c, w);
                    break;
                case "square": St(v, "M10 7H90Q93 7 93 10V90Q93 93 90 93H10Q7 93 7 90V10Q7 7 10 7Z", c, w); v.Stroke("M14 12H86Q88 12 88 14V86Q88 88 86 88H14Q12 88 12 86V14Q12 12 14 12Z", c, w, new[] { 1f, 4f }); break;
                case "knot":
                    St(v, "M20 6H80L94 20V80L80 94H20L6 80V20ZM20 12H80L88 20V80L80 88H20L12 80V20Z", c, w);
                    foreach (int a in new[] { 0, 90, 180, 270 }) { var old = v.transform; v.transform = SidVector.Aff.T(50, 50).Then(SidVector.Aff.R(a)).Then(SidVector.Aff.T(-50, -50)); St(v, "M35 9l6 6 9-8 9 8 6-6", c, w); v.transform = old; }
                    break;
                default:
                    St(v, "M50 5Q62-1 68 11Q83 5 87 20Q102 25 94 39Q105 50 94 61Q101 76 87 80Q83 96 68 89Q61 102 50 95Q38 102 32 89Q17 96 13 80Q-1 75 6 61Q-5 50 6 39Q-1 25 13 20Q17 4 32 11Q38-1 50 5Z", c, w);
                    v.Circle(50, 50, 38, null, c, w, new[] { 1f, 4f });
                    break;
            }
        }

        static void Leaf(SidVector v, SidVector.Aff g, Color c, float x, float y, float angle)
        {
            var old = v.transform; v.transform = g.Then(SidVector.Aff.T(x, y)).Then(SidVector.Aff.R(angle));
            FillSt(v, "M0 0Q-14-15 0-26Q14-15 0 0Z", c, 0.17f, 1.7f);
            St(v, "M0-2V-23M0-8l-6-6m6 1 6-6M0-16l-3-4", c, 1.7f);
            v.transform = old;
        }

        static void Motif(SidVector v, SidVector.Aff g, Piece p, Color c)
        {
            const float w = 1.7f;
            v.transform = g;
            switch (p.motif)
            {
                case "rose":
                    FillSt(v, "M0-23C12-31 25-18 20-9C33-2 24 15 15 17C10 31-10 29-15 18C-31 16-30-5-21-10C-22-24-9-30 0-23Z", c, 0.17f, w);
                    St(v, "M-12-10Q0-24 12-10Q25 0 10 12Q-1 23-12 10Q-22-2-10-8Q4-17 11-3Q13 10 0 10Q-11 9-6-2Q0-9 5-2Q8 5 0 4", c, w);
                    St(v, "M-16-14-11-19M15-15l4 5M17 14l-5 5M-18 11l3 6", c, w);
                    break;
                case "daisy":
                    for (int i = 0; i < p.petals; i++)
                    {
                        v.transform = g.Then(SidVector.Aff.R(i * 360f / p.petals));
                        FillSt(v, "M-3-7Q-13-17-5-25Q4-30 5-20Q7-13 3-7Z", c, 0.15f, w);
                        St(v, "M0-10-2-22", c, w);
                    }
                    v.transform = g; v.Circle(0, 0, 6, null, c, w); St(v, Cross(0, 0, 3), c, w);
                    break;
                case "leaf":
                case "sprig":
                    St(v, "M-16 27Q0 5 5-28", c, w);
                    Leaf(v, g, c, 1, -8, -38); Leaf(v, g, c, -5, 6, 48); Leaf(v, g, c, -11, 17, -58);
                    if (p.motif == "sprig") Leaf(v, g, c, 3, -15, 35);
                    v.transform = g; v.Circle(6, -30, 3, null, c, w);
                    if (p.variant >= 2) { Leaf(v, g, c, -2, 0, -64); v.transform = g; St(v, "M-9 15q19 0 24-12", c, w); v.Circle(17, 1, 3, null, c, w); }
                    break;
                case "diamond":
                    FillSt(v, "M0-28 25 0 0 28-25 0ZM0-19 17 0 0 19-17 0Z", c, 0.12f, w);
                    St(v, "M0-10 9 0 0 10-9 0ZM-25 0H25M0-28V28", c, w);
                    St(v, Cross(-18, 0), c, w); St(v, Cross(18, 0), c, w);
                    break;
                case "star":
                    FillSt(v, "M0-28 7-13 21-21 13-7 28 0 13 7 21 21 7 13 0 28-7 13-21 21-13 7-28 0-13-7-21-21-7-13Z", c, 0.13f, w);
                    St(v, "M0-18 6-6 18 0 6 6 0 18-6 6-18 0-6-6Z", c, w); St(v, Cross(0, 0, 4), c, w);
                    break;
                default:
                    St(v, "M0-25Q24-25 24 0T0 24Q-24 24-24 0T0-25ZM-16-16 16 16M16-16-16 16M0-25V25M-25 0H25", c, w);
                    v.Circle(0, 0, 11, null, c, w); St(v, Cross(0, 0, 4), c, w);
                    break;
            }
            v.transform = g;
        }

        static void Detail(SidVector v, SidVector.Aff g, Piece p, Color c)
        {
            const float w = 1.3f;
            v.transform = g;
            St(v, "M20 25q12-7 10-24M25 18q-10-1-9-8q9 0 9 8M30 9q8-2 7-10q-9 0-7 10", c, w);
            v.Circle(30, -5, 3, null, c, w);
            if (p.variant >= 2) { St(v, Cross(-26, 22), c, w); St(v, Cross(-21, 28), c, w); St(v, "M-29-22q-10-4-6-11q10 1 6 11", c, w); }
            if (p.variant >= 3) { St(v, "M-31 6q-10-2-8-10q9 0 8 10M-31 6q3 9-4 12", c, w); St(v, Cross(19, -29), c, w); St(v, Cross(24, -24), c, w); }
            v.transform = SidVector.Aff.I;
        }

        // ------------------------------------------------------------------ the game
        string difficulty = "beginner"; int index; int selected = -1; string status; bool showHint, solved;
        RectTransform board, choicesBox; Text headT, msgT; Button checkB, hintB; Image bar;
        readonly List<RectTransform> choiceCards = new List<RectTransform>(), choiceTiles = new List<RectTransform>();
        RectTransform missingSlot; Vector2 slotPos; float tileSize;

        Puzzle Current => Levels[difficulty][index];

        public override void Build() { difficulty = "beginner"; index = 0; Screen(); }

        void Screen()
        {
            ClearStage();
            selected = -1; status = null; showHint = false; solved = false;
            Backdrop(SidUI.Hex("#FFFDFA"), SidUI.Hex("#ECDDCD"));
            var pz = Current;
            var hud = ArcUI.Hud(Stage);
            headT = ArcUI.Badge(hud, "thread", difficulty.ToUpperInvariant() + " · " + (index + 1) + " / " + Levels[difficulty].Length, 16, 14, 380);
            ArcUI.Txt(hud, "Which piece completes the sampler?", 30, ArcUI.Heading, ArcUI.Ink, TextAnchor.MiddleLeft, 420, 0, 640, 84);
            bar = ArcUI.Bar(hud, 1080, 31, 340, 22, ArcUI.Neon, index / (float)Levels[difficulty].Length);
            hintB = ArcUI.Btn(hud, "Give me a hint", () => { showHint = true; Sfx("chime_soft", 0.6f); Refresh(); }, ArcUI.Look.Hint, ArcGame.W - 340, 8, 284, 66, 23, null, "sparkles");

            // the fabric mat and the sampler
            float areaW = 1060, areaH = 770;
            tileSize = Mathf.Min((areaW - 80) / pz.cols - 10, (areaH - 80) / pz.rows - 10, 176);
            float gw = pz.cols * (tileSize + 10) - 10, gh = pz.rows * (tileSize + 10) - 10;
            float mx = 40 + (areaW - gw) / 2 - 40, my = 108 + (areaH - gh) / 2 - 30;
            ArcUI.Shadow(Stage, mx, my, gw + 80, gh + 80, 0.25f, 16);
            var mat = ArcUI.Panel(Stage, SidUI.Hex("#F4E8D2"), mx, my, gw + 80, gh + 80, SidUI.RoundLg, "Mat");
            var weave = ArcUI.Img(mat.transform, SidArcadeArt.FabricSprite("linen", SidUI.Hex("#F4E8D2"), "solid", SidUI.Hex("#E3D2B4"), SidUI.Hex("#E3D2B4")), Color.white, 14, 14, gw + 52, gh + 52, false);
            weave.type = Image.Type.Tiled;
            var hoopRing = ArcUI.Img(mat.transform, SidArcadeArt.Outline(36, 6), SidUI.Hex("#C9A06A"), 8, 8, gw + 64, gh + 64, false); hoopRing.type = Image.Type.Sliced;
            board = ArcUI.Box(mat.transform, "Sampler", 40, 40, gw, gh);
            for (int r = 0; r < pz.rows; r++)
                for (int c = 0; c < pz.cols; c++)
                {
                    float x = c * (tileSize + 10), y = r * (tileSize + 10);
                    var cell = ArcUI.Panel(board, SidUI.Hex("#FFF9EE"), x, y, tileSize, tileSize, SidUI.Round, "Cell");
                    var pc = pz.grid[r, c];
                    if (pc != null) ArcUI.Img(cell.transform, Tile(pc), Color.white, 4, 4, tileSize - 8, tileSize - 8);
                    else
                    {
                        missingSlot = (RectTransform)cell.transform; slotPos = new Vector2(mx + 40 + x, my + 40 + y);
                        var dash = ArcUI.Img(cell.transform, SidArcadeArt.DashedBox(), ArcUI.Neon, 0, 0, tileSize, tileSize, false);
                        dash.name = "Missing"; ArcFx.Pulse(dash, 0.03f, 4);
                        ArcUI.Icon(cell.transform, "question", ArcUI.Neon, tileSize / 2, tileSize / 2, tileSize * 0.42f);
                    }
                }

            // the choices
            var side = ArcUI.CardPanel(Stage, 1140, 108, 660, 770);
            choicesBox = (RectTransform)side.transform;
            ArcUI.Txt(choicesBox, "Choose the missing piece", 32, ArcUI.Heading, ArcUI.Ink, TextAnchor.MiddleCenter, 20, 22, 620, 48);
            choiceCards.Clear(); choiceTiles.Clear();
            for (int i = 0; i < pz.choices.Length; i++)
            {
                int k = i;
                var b = ArcUI.Btn(choicesBox, null, () => Choose(k), ArcUI.Look.Cream, 36 + (i % 2) * 302, 84 + (i / 2) * 264, 286, 250, 22, null, null, false);
                var face = b.transform.Find("Face"); UnityEngine.Object.Destroy(face.Find("HStack").gameObject);
                choiceTiles.Add(ArcUI.Img(face, Tile(pz.choices[i], 160), Color.white, 63, 24, 160, 160).rectTransform);
                var letter = ArcUI.Panel(face, ArcUI.Ink, 12, 12, 44, 44, SidUI.Pill, "Letter");
                ArcUI.Txt(letter.transform, "ABCD"[i].ToString(), 24, ArcUI.Display, Color.white, TextAnchor.MiddleCenter, 0, 0, 44, 44);
                ArcUI.Txt(face, "Choose", 21, ArcUI.Heavy, ArcUI.InkSoft, TextAnchor.MiddleCenter, 0, 196, 286, 36, "State");
                choiceCards.Add((RectTransform)b.transform);
            }
            msgT = ArcUI.Txt(choicesBox, "", 23, ArcUI.Bold, ArcUI.Ink, TextAnchor.MiddleCenter, 30, 616, 600, 64, "Message");
            checkB = ArcUI.Btn(choicesBox, "Check answer", Check, ArcUI.Look.Sage, 150, 684, 360, 72, 27, "check");
            Refresh();
        }

        void Refresh()
        {
            var pz = Current;
            for (int i = 0; i < choiceCards.Count; i++)
            {
                var b = choiceCards[i].GetComponent<Button>(); bool on = i == selected;
                b.GetComponent<Image>().color = on ? ArcUI.NeonDark : ArcUI.Line;
                b.targetGraphic.color = on ? SidUI.Hex("#FFE9F2") : ArcUI.Card;
                var st = choiceCards[i].Find("Face/State").GetComponent<Text>(); st.text = on ? "Selected" : "Choose"; st.color = on ? ArcUI.NeonDark : ArcUI.InkSoft;
                b.interactable = !solved;
            }
            if (solved) { msgT.text = pz.success; msgT.color = ArcUI.SageDark; }
            else if (status == "wrong") { msgT.text = "Not quite. " + Retry[difficulty]; msgT.color = ArcUI.Bad; }
            else if (showHint) { msgT.text = pz.hint; msgT.color = SidUI.Hex("#5B3BA8"); }
            else { msgT.text = "Pick A, B, C or D, then check."; msgT.color = ArcUI.InkSoft; }
            ArcUI.Enable(hintB, !showHint && !solved);
            if (showHint) ArcUI.SetText(hintB, "Hint revealed");
            ArcUI.SetText(checkB, solved ? "Next" : "Check answer");
            ArcUI.Enable(checkB, solved || selected >= 0);
            ArcUI.SetBar(bar, (index + (solved ? 1 : 0)) / (float)Levels[difficulty].Length);
        }

        void Choose(int i) { if (solved) return; selected = i; status = null; Sfx("pop", 0.5f); Refresh(); }

        void Check()
        {
            var pz = Current;
            if (solved) { Next(); return; }
            if (selected < 0) return;
            if (selected == pz.answer)
            {
                solved = true; showHint = false; Progress();
                Sfx("ui_chime", 0.8f);
                // the chosen piece flies into its place
                var tile = ArcUI.Img(missingSlot, Tile(pz.choices[pz.answer]), Color.white, 4, 4, tileSize - 8, tileSize - 8);
                foreach (Transform ch in missingSlot) if (ch != tile.transform) ch.gameObject.SetActive(false);
                Vector3 from = missingSlot.InverseTransformPoint(choiceTiles[selected].position);
                ArcFx.Fly(tile, new Vector2(from.x, from.y), 0.55f);
                var tick = ArcUI.Panel(missingSlot, ArcUI.Good, tileSize - 34, -10, 40, 40, SidUI.Pill, "Placed");
                ArcUI.Icon(tick.transform, "check", Color.white, 20, 20, 26); ArcFx.Pop(tick, 0.3f, 0.55f);
            }
            else { status = "wrong"; Sfx("ui_error", 0.6f); ArcFx.Shake(choiceCards[selected], 0.35f); }
            Refresh();
        }

        void Next()
        {
            if (index < Levels[difficulty].Length - 1) { index++; Screen(); return; }
            int d = Array.IndexOf(Difficulties, difficulty);
            if (d < Difficulties.Length - 1)
            {
                string nextD = Difficulties[d + 1];
                ArcUI.Dialog(Stage, null, (nextD == "intermediate" ? "Intermediate" : "Advanced") + " unlocked",
                    nextD == "intermediate" ? "The patterns are becoming more intricate." : "Now look for several relationships at once.", out var r,
                    ("Continue", () => { difficulty = nextD; index = 0; Screen(); }, ArcUI.Look.Sage, "right"));
                Push(r, false);
                Sfx("success", 0.6f);
                return;
            }
            Complete();
            ArcUI.Confetti(Stage);
            ArcUI.Result(Stage, null, "Pattern collection complete", -1, "trophy", "Every missing stitch is now exactly where it belongs.", null, out var res,
                ("Play again", () => Build(), ArcUI.Look.Sage, "restart"), ("All games", BackToMenu, ArcUI.Look.Cream, "left"));
            Push(res, false);
        }

        public override string AutoPlay()
        {
            selected = Current.answer; Check();
            return "answered " + Current.id;
        }

        // ------------------------------------------------------------------ cover
        public static void Cover(RectTransform r, float w, float h)
        {
            ArcUI.Img(r, SidArcadeArt.Gradient(SidUI.Hex("#FFF5EC"), SidUI.Hex("#F2D9DE"), "stitch-cover"), Color.white, 0, 0, w, h, false);
            var pieces = new[] { P("rose", "rose", p => p.variant = 2), P("daisy", "sage", p => { p.frame = "circle"; p.petals = 7; }), P("star", "blue", p => p.frame = "diamond") };
            float s = h * 0.62f, gap = s * 0.12f, x0 = (w - s * 3 - gap * 2) / 2;
            for (int i = 0; i < 3; i++)
            {
                var cell = ArcUI.Panel(r, SidUI.Hex("#FFFBF3"), x0 + i * (s + gap), (h - s) / 2, s, s, SidUI.Round, "Cell");
                if (i == 2) { var d = ArcUI.Img(cell.transform, SidArcadeArt.DashedBox(), ArcUI.Neon, 0, 0, s, s, false); ArcUI.Icon(cell.transform, "question", ArcUI.Neon, s / 2, s / 2, s * 0.45f); }
                else ArcUI.Img(cell.transform, Tile(pieces[i], 128), Color.white, 3, 3, s - 6, s - 6);
            }
        }
    }
}
