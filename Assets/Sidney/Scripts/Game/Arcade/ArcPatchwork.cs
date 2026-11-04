using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;
using static SidneyHarbor.Game.ArcPatchworkRules;

namespace SidneyHarbor.Game
{
    /// <summary>Patchwork Assembly (StitchingGame "stitcher" pack): copy the little pattern by sewing fabric pieces
    /// onto the quilt.  Drag a piece from the basket (or click it, then a square); R turns it, F flips it.  Easy shows
    /// the colours, Medium only the seams, Hard nothing (and no snapping); Extra Hard deals a fresh quilt each time with
    /// look-alike decoys, hidden patterns, flips, unpicking and a thread budget.</summary>
    public sealed class ArcPatchwork : ArcGame
    {
        const string Game = "patchwork-assembly";
        static readonly string[] Praise = { "Perfect fit!", "Neatly stitched!", "Lovely seam!", "Snug!", "Sew good!", "Spot on!" };
        static readonly Dictionary<string, string> Failure = new Dictionary<string, string>
        { { "rotate", "Right spot, turn it" }, { "fabric", "Wrong fabric there" }, { "overlap", "Those squares are taken" }, { "offBoard", "Off the edge" }, { "stuck", "That leaves a gap" } };
        static readonly string[] Headlines = { "", "Stitched!", "Lovely work!", "Flawless!" };

        int diffIndex;
        // ---- a puzzle in play
        Difficulty diff; Puzzle pz; int puzzleIndex;
        readonly Dictionary<string, int> rotations = new Dictionary<string, int>();
        readonly Dictionary<string, bool> flips = new Dictionary<string, bool>();
        readonly List<(string pieceId, string fabric, List<Vector2Int> cells)> placements = new List<(string, string, List<Vector2Int>)>();
        readonly HashSet<string> paid = new HashSet<string>();
        string selectedId; Vector2Int? hover; HashSet<Vector2Int> hintKeys; bool ripping;
        int mistakes, rips, hints, peeks; float time; bool paused, finished;
        float countdown; bool peeking; float peekLeft;
        // ---- views
        RectTransform board, cellsLayer, overlayLayer, trayContent, refWindow, refCloth; ArcPointer boardPointer;
        Text starsT, threadT, timeT, slipsT, countdownT; Image fillBar; Button hintB, ripB, gotItB, peekB, pauseB;
        Image ghost; ArcToast toast; GameObject pauseCard, helpCard;
        float cell; const float BoardSize = 700, BoardX = 450, BoardY = 112;

        List<Difficulty> All => Difficulties;

        public override void Build() { diffIndex = Mathf.Clamp(SidArcadeRecords.Int(Game, "difficulty"), 0, All.Count - 1); Menu(); }

        // ================================================================== menu
        void Menu()
        {
            ClearStage(); diff = null; pz = null;
            Backdrop();
            ArcUI.TitleScreen(Stage, "Patchwork Assembly", "Copy the pattern, piece by piece.", out var hero, out var content, ShowHelp);
            QuiltPicture(hero, All[0].puzzles[3], 380 - 130, 20, 260);
            var items = All.Select(d => (d.name, d.emoji, SidArcadeRecords.Int(Game, "plays-" + d.id))).ToArray();
            List<Button> tabs = null;
            tabs = ArcUI.Tabs(content, 0, 0, 1100, items, diffIndex, i => { diffIndex = i; SidArcadeRecords.SetInt(Game, "difficulty", i); ArcUI.SelectTab(tabs, i); Sfx("ui_hover", 0.5f); });
            ArcUI.Btn(content, "Play", () => PlayNew(diffIndex), ArcUI.Look.Neon, 350, 170, 400, 96, 38, "play");
            ArcUI.Txt(content, "Drag pieces onto the quilt, or click a piece and then a square.  R turns, F flips.", 22, ArcUI.Bold, ArcUI.InkSoft, TextAnchor.MiddleCenter, 0, 290, 1100, 40);
        }

        static void QuiltPicture(RectTransform parent, Puzzle p, float x, float y, float size)
        {
            var frame = ArcUI.Panel(parent, SidUI.Hex("#B9875A"), x - 10, y - 10, size + 20, size + 20, SidUI.Round, "Pattern frame");
            float c = size / p.size;
            for (int yy = 0; yy < p.size; yy++)
                for (int xx = 0; xx < p.size; xx++)
                {
                    var img = ArcUI.Img(frame.transform, Fabric(p.fabrics[p.layout[yy][xx]]), Color.white, 10 + xx * c, 10 + yy * c, c, c, false);
                    img.type = Image.Type.Tiled; img.pixelsPerUnitMultiplier = 2.2f;
                }
        }

        void ShowHelp()
        {
            var steps = new List<(string, string)> { ("eye", "Copy the small pattern"), ("puzzle", "Drag a piece onto the quilt, or click it, then click a square"), ("swap", "Click the turn button (or press R) to turn a piece"), ("star", "Fewer slips, hints and peeks = more stars") };
            var d = diff ?? All[diffIndex];
            if (d.id == "hard" || d.id == "extra") steps.Add(("target", "No snapping: a piece lands exactly where its outline shows"));
            if (d.id == "extra")
            {
                steps.Add(("wave", "Click flip (or press F) to flip a piece over"));
                steps.Add(("lipstick", "Some pieces don't belong: leave them in the basket"));
                steps.Add(("thread", "Slips and unpicks use thread; run out and the quilt comes apart"));
            }
            if (helpCard) UnityEngine.Object.Destroy(helpCard);
            helpCard = ArcUI.Help(Stage, "How to play", steps.ToArray(), () => { if (helpCard) UnityEngine.Object.Destroy(helpCard); });
            Push(helpCard);
        }

        // ---- the deck: every puzzle once before any repeats, never the same twice in a row
        int NextIndex(Difficulty d)
        {
            var q = SidArcadeRecords.Str(Game, "deck-" + d.id).Split(',').Where(s => s.Length > 0).Select(int.Parse).Where(i => i >= 0 && i < d.puzzles.Count).ToList();
            int last = SidArcadeRecords.Int(Game, "last-" + d.id, -1);
            if (q.Count == 0)
            {
                q = Shuffle(Enumerable.Range(0, d.puzzles.Count), () => UnityEngine.Random.value);
                if (q.Count > 1 && q[0] == last) { q.Add(q[0]); q.RemoveAt(0); }
            }
            int idx = q[0]; q.RemoveAt(0);
            SidArcadeRecords.SetStr(Game, "deck-" + d.id, string.Join(",", q));
            SidArcadeRecords.SetInt(Game, "last-" + d.id, idx);
            return idx;
        }

        void PlayNew(int di)
        {
            var d = All[di];
            Start(di, d.generated ? UnityEngine.Random.Range(1, 1000000000) : NextIndex(d));
        }

        void Start(int di, int index)
        {
            diffIndex = di; diff = All[di]; puzzleIndex = index;
            pz = diff.generated ? diff.Generate(index) : diff.puzzles[index];
            rotations.Clear(); flips.Clear(); placements.Clear(); paid.Clear();
            foreach (var p in pz.pieces) { rotations[p.id] = p.initialRotation; flips[p.id] = p.initialFlip; }
            selectedId = null; hover = null; hintKeys = null; ripping = false; dragId = null; ghost = null; trayDirty = false;
            mistakes = rips = hints = peeks = 0; time = 0; paused = finished = false;
            countdown = pz.hiddenReference ? pz.memorizeSeconds : 0; peeking = false;
            Sfx("coin", 0.5f);
            BuildPlay();
        }

        // ================================================================== play screen
        int ThreadLeft => pz.thread > 0 ? Mathf.Max(0, pz.thread - mistakes - rips) : -1;
        int PeeksLeft => pz.maxPeeks > 0 ? Mathf.Max(0, pz.maxPeeks - peeks) : -1;
        HashSet<Vector2Int> Occupied => new HashSet<Vector2Int>(placements.SelectMany(p => p.cells));
        List<Piece> Remaining => pz.pieces.Where(p => !placements.Any(q => q.pieceId == p.id)).ToList();
        Piece Selected => Remaining.FirstOrDefault(p => p.id == selectedId);

        void BuildPlay()
        {
            ClearStage();
            Backdrop(SidUI.Hex("#FBF6EC"), SidUI.Hex("#EADCC4"));
            var hud = ArcUI.Hud(Stage);
            ArcUI.Badge(hud, diff.emoji, diff.name + (diff.generated ? "" : " · " + (puzzleIndex + 1)), 16, 14, 260);
            fillBar = ArcUI.Bar(hud, 300, 31, 560, 22, ArcUI.Good);
            starsT = ArcUI.Chip(hud, "star", "", 900, 14, 150, 56);
            if (pz.thread > 0) threadT = ArcUI.Chip(hud, "thread", "", 1066, 14, 150, 56, null, true);
            timeT = ArcUI.Chip(hud, "stopwatch", "0:00", 1232, 14, 170, 56, null, true);
            ArcUI.Btn(hud, null, ShowHelp, ArcUI.Look.Cream, ArcGame.W - 290, 12, 110, 60, 22, "question");
            pauseB = ArcUI.Btn(hud, null, () => SetPaused(true), ArcUI.Look.Cream, ArcGame.W - 170, 12, 110, 60, 22, "pause");

            // reference
            var refCard = ArcUI.CardPanel(Stage, 30, 112, 390, 470);
            ArcUI.Txt(refCard.transform, "Copy this pattern", 26, ArcUI.Heading, ArcUI.Ink, TextAnchor.MiddleCenter, 0, 22, 390, 40);
            refWindow = ArcUI.Box(refCard.transform, "Window", 45, 80, 300, 300);
            QuiltPicture(refWindow, pz, 10, 10, 280);
            refCloth = ArcUI.Box(refWindow, "Cloth", 0, 0, 300, 300);
            var cloth = refCloth.gameObject.AddComponent<Image>(); cloth.sprite = Fabric("lavender"); cloth.type = Image.Type.Tiled; cloth.color = SidUI.Hex("#D9CCE4");
            ArcUI.Emoji(refCloth, "needle", 150, 150, 110);
            countdownT = ArcUI.Txt(refWindow, "", 120, ArcUI.Display, Color.white, TextAnchor.MiddleCenter, 0, 0, 300, 300, "Countdown");
            var cs = countdownT.gameObject.AddComponent<Outline>(); cs.effectColor = ArcUI.A(ArcUI.Ink, 0.8f); cs.effectDistance = new Vector2(3, -3);
            gotItB = ArcUI.Btn(refCard.transform, "Got it", () => { countdown = 0; RefreshRef(); }, ArcUI.Look.Sage, 75, 394, 240, 62, 24, "check");
            peekB = ArcUI.Btn(refCard.transform, "Hold to peek", null, ArcUI.Look.Hint, 45, 394, 300, 62, 22, "eye");
            var pp = ArcPointer.On(peekB.targetGraphic);
            pp.down = _ => StartPeek(); pp.up = _ => peeking = false; pp.exit = () => peeking = false;
            var tip = ArcUI.Txt(Stage, pz.assist ? "Pieces snap into place when they fit." : "No snapping: the outline shows exactly where a piece lands.", 20, ArcUI.Bold, ArcUI.InkSoft, TextAnchor.UpperCenter, 40, 600, 370, 90);

            // board
            cell = BoardSize / pz.size;
            ArcUI.Shadow(Stage, BoardX - 14, BoardY - 14, BoardSize + 28, BoardSize + 28, 0.3f, 16);
            var frame = ArcUI.Panel(Stage, SidUI.Hex("#B9875A"), BoardX - 14, BoardY - 14, BoardSize + 28, BoardSize + 28, SidUI.Round, "Quilt frame");
            board = ArcUI.Box(Stage, "Quilt", BoardX, BoardY, BoardSize, BoardSize);
            var bImg = board.gameObject.AddComponent<Image>(); bImg.color = SidUI.Hex("#F6EEDD");
            cellsLayer = ArcUI.Box(board, "Cells", 0, 0, BoardSize, BoardSize);
            overlayLayer = ArcUI.Box(board, "Overlay", 0, 0, BoardSize, BoardSize);
            boardPointer = ArcPointer.On(bImg);
            boardPointer.move = uv => SetHover(CellAt(uv));
            boardPointer.exit = () => SetHover(null);
            boardPointer.click = uv => { var c = CellAt(uv); if (c.HasValue) CellClick(c.Value); };

            // board tools
            hintB = ArcUI.Btn(Stage, "Hint", GiveHint, ArcUI.Look.Hint, BoardX, 832, 200, 62, 24, null, "bulb");
            if (pz.ripper) ripB = ArcUI.Btn(Stage, "Unpick", ToggleRip, ArcUI.Look.Cream, BoardX + 216, 832, 220, 62, 24, "undo");
            slipsT = ArcUI.Chip(Stage, "scissors", "", BoardX + BoardSize - 180, 835, 180, 56, null, true);

            // basket
            var trayCard = ArcUI.CardPanel(Stage, 1180, 112, 630, 784);
            ArcUI.Txt(trayCard.transform, "Fabric basket", 30, ArcUI.Heading, ArcUI.Ink, TextAnchor.MiddleLeft, 30, 20, 400, 46);
            ArcUI.Txt(trayCard.transform, "R turn" + (pz.flips ? " · F flip" : ""), 20, ArcUI.Heavy, ArcUI.InkSoft, TextAnchor.MiddleRight, 330, 20, 270, 46);
            var view = SidUI.Scroll(trayCard.transform, out trayContent); view.TL(18, 76, 594, 694);
            toast = new ArcToast(Stage, 160);
            RefreshAll();
        }

        Vector2Int? CellAt(Vector2 uv)
        {
            if (uv.x < 0 || uv.y < 0 || uv.x >= 1 || uv.y >= 1) return null;
            return new Vector2Int(Mathf.Clamp((int)(uv.x * pz.size), 0, pz.size - 1), Mathf.Clamp((int)(uv.y * pz.size), 0, pz.size - 1));
        }

        void SetHover(Vector2Int? c) { if (hover == c) return; hover = c; DrawOverlay(); }

        void RefreshAll() { DrawBoard(); DrawOverlay(); DrawTray(); RefreshHud(); RefreshRef(); }

        void RefreshHud()
        {
            int total = pz.size * pz.size, filled = placements.Sum(p => p.cells.Count);
            ArcUI.SetBar(fillBar, filled / (float)total);
            starsT.text = Stars(mistakes, rips, hints, peeks) + " / 3";
            if (threadT) { threadT.text = ThreadLeft + " left"; threadT.color = ThreadLeft <= 2 ? ArcUI.Bad : ArcUI.Ink; }
            slipsT.text = mistakes + " slips";
            ArcUI.Enable(hintB, !finished && hintKeys == null);
            if (ripB) { ArcUI.Enable(ripB, !finished && placements.Count > 0); ArcUI.Restyle(ripB, ripping ? ArcUI.Look.Coral : ArcUI.Look.Cream); }
            ArcUI.Enable(pauseB, !finished);
        }

        void RefreshRef()
        {
            bool memorizing = pz.hiddenReference && countdown > 0 && !finished;
            bool canPeek = pz.hiddenReference && !memorizing && !finished;
            refCloth.gameObject.SetActive(canPeek && !peeking);
            countdownT.text = memorizing ? Mathf.CeilToInt(countdown).ToString() : "";
            gotItB.gameObject.SetActive(memorizing);
            peekB.gameObject.SetActive(canPeek);
            if (canPeek)
            {
                int left = PeeksLeft;
                ArcUI.SetText(peekB, peeking ? "Peeking" : left == 0 ? "No peeks left" : left > 0 ? "Hold to peek (" + left + ")" : "Hold to peek");
                peekB.interactable = left != 0 || peeking;
            }
        }

        void StartPeek()
        {
            bool canPeek = pz.hiddenReference && countdown <= 0 && !finished;
            if (!canPeek || PeeksLeft == 0 || peeking || paused) return;
            peeking = true; peekLeft = pz.peekSeconds > 0 ? pz.peekSeconds : 999; peeks++;
            Sfx("paper", 0.5f);
            RefreshRef(); RefreshHud();
        }

        bool HasSeam(Dictionary<Vector2Int, int> owner, Vector2Int a, Vector2Int b)
        {
            if (owner.TryGetValue(a, out var pa)) return !owner.TryGetValue(b, out var pb) || pb != pa;
            return pz.guides != "none" && pz.fabricAt[b] != pz.fabricAt[a];
        }

        void DrawBoard()
        {
            SidUI.Clear(cellsLayer);
            var owner = new Dictionary<Vector2Int, int>();
            for (int i = 0; i < placements.Count; i++) foreach (var c in placements[i].cells) owner[c] = i;
            for (int y = 0; y < pz.size; y++)
                for (int x = 0; x < pz.size; x++)
                {
                    var k = new Vector2Int(x, y);
                    if (owner.TryGetValue(k, out var pi))
                    {
                        var img = ArcUI.Img(cellsLayer, Fabric(placements[pi].fabric), Color.white, x * cell, y * cell, cell, cell, false);
                        img.type = Image.Type.Tiled; img.pixelsPerUnitMultiplier = 1.6f;
                    }
                    else if (pz.guides == "color")
                    {
                        var img = ArcUI.Img(cellsLayer, Fabric(pz.fabricAt[k]), new Color(1, 1, 1, 0.42f), x * cell, y * cell, cell, cell, false);
                        img.type = Image.Type.Tiled; img.pixelsPerUnitMultiplier = 1.6f;
                        ArcUI.Icon(cellsLayer, "plus", ArcUI.A(ArcUI.Ink, 0.22f), x * cell + cell / 2, y * cell + cell / 2, cell * 0.24f);
                    }
                    else ArcUI.Icon(cellsLayer, "plus", ArcUI.A(ArcUI.InkSoft, 0.28f), x * cell + cell / 2, y * cell + cell / 2, cell * 0.28f);
                    // seams
                    if (x < pz.size - 1 && HasSeam(owner, k, new Vector2Int(x + 1, y))) ArcUI.Panel(cellsLayer, ArcUI.A(SidUI.Hex("#5A4030"), 0.75f), (x + 1) * cell - 2, y * cell, 4, cell, null, "Seam").sprite = null;
                    if (y < pz.size - 1 && HasSeam(owner, k, new Vector2Int(x, y + 1))) ArcUI.Panel(cellsLayer, ArcUI.A(SidUI.Hex("#5A4030"), 0.75f), x * cell, (y + 1) * cell - 2, cell, 4, null, "Seam").sprite = null;
                    if (owner.ContainsKey(k)) ArcUI.Img(cellsLayer, SidArcadeArt.Outline(8, 2), new Color(1, 1, 1, 0.35f), x * cell + 4, y * cell + 4, cell - 8, cell - 8, false).type = Image.Type.Sliced;
                }
        }

        void DrawOverlay()
        {
            if (!overlayLayer) return;
            SidUI.Clear(overlayLayer);
            if (pz == null || finished) return;
            var occupied = Occupied;
            if (hintKeys != null) foreach (var k in hintKeys) { var g = ArcUI.Panel(overlayLayer, ArcUI.A(ArcUI.Gold, 0.55f), k.x * cell + 3, k.y * cell + 3, cell - 6, cell - 6, SidUI.Round, "Hint"); ArcFx.Pulse(g, 0.05f, 8); }
            if (ripping && hover.HasValue)
            {
                var pl = placements.FirstOrDefault(p => p.cells.Contains(hover.Value));
                if (pl.cells != null) foreach (var k in pl.cells) ArcUI.Panel(overlayLayer, ArcUI.A(ArcUI.Bad, 0.45f), k.x * cell, k.y * cell, cell, cell, null, "Rip").sprite = null;
            }
            var piece = Selected;
            if (piece != null && hover.HasValue && !ripping)
            {
                Outcome o;
                if (!pz.assist) o = new Outcome { neutral = true, cells = ExactCells(piece, rotations[piece.id], flips[piece.id], hover.Value.x, hover.Value.y) };
                else o = EvaluateDrop(pz, occupied, Remaining, piece, rotations[piece.id], flips[piece.id], hover.Value.x, hover.Value.y);
                var col = o.neutral == true ? ArcUI.Teal : o.ok ? ArcUI.Good : ArcUI.Bad;
                foreach (var k in o.cells)
                {
                    if (k.x < 0 || k.y < 0 || k.x >= pz.size || k.y >= pz.size) continue;
                    ArcUI.Panel(overlayLayer, ArcUI.A(col, 0.3f), k.x * cell, k.y * cell, cell, cell, null, "Preview").sprite = null;
                    var ring = ArcUI.Img(overlayLayer, SidArcadeArt.Outline(10, 4), col, k.x * cell + 2, k.y * cell + 2, cell - 4, cell - 4, false); ring.type = Image.Type.Sliced;
                }
            }
        }

        void DrawTray()
        {
            // never rebuild the basket mid-drag: that would destroy the card being dragged, and Unity would then never
            // send it the end of the drag (the old bug that left ghost pieces stuck on the screen)
            if (dragId != null) { trayDirty = true; return; }
            trayDirty = false;
            SidUI.Clear(trayContent);
            var rem = Remaining;
            float cw = 280, ch = 238;
            for (int i = 0; i < rem.Count; i++)
            {
                var p = rem[i]; bool sel = p.id == selectedId;
                float x = 8 + (i % 2) * (cw + 14), y = 6 + (i / 2) * (ch + 14);
                var card = ArcUI.Panel(trayContent, sel ? SidUI.Hex("#E4F5EC") : Color.white, x, y, cw, ch, SidUI.RoundLg, "Piece " + p.id);
                card.raycastTarget = true;
                var o = card.gameObject.AddComponent<Outline>(); o.effectColor = sel ? ArcUI.SageDark : ArcUI.Line; o.effectDistance = new Vector2(sel ? 3 : 1.5f, sel ? -3 : -1.5f);
                var cells = Orient(p.shape, rotations[p.id], flips[p.id]);
                var b0 = Bounds(p.shape); float cs = Mathf.Min(40, Mathf.Floor(150f / Mathf.Max(b0.x, b0.y)));
                var bb = Bounds(cells);
                var shape = ArcUI.Box(card.transform, "Shape", (cw - bb.x * cs) / 2, 30 + (170 - bb.y * cs) / 2, bb.x * cs, bb.y * cs);
                foreach (var c in cells)
                {
                    var img = ArcUI.Img(shape, Fabric(p.fabric), Color.white, c.x * cs, c.y * cs, cs, cs, false);
                    img.type = Image.Type.Tiled; img.pixelsPerUnitMultiplier = 1.6f;
                    ArcUI.Img(shape, SidArcadeArt.Outline(6, 2), new Color(0.35f, 0.25f, 0.18f, 0.5f), c.x * cs, c.y * cs, cs, cs, false).type = Image.Type.Sliced;
                }
                string pid = p.id;
                var ptr = ArcPointer.On(card);
                ptr.click = _ => SelectPiece(pid);
                ptr.rawBeginDrag = e => BeginDrag(pid, e);
                ptr.rawDrag = e => Dragging(e);
                ptr.rawEndDrag = e => EndDrag(pid, e);
                ArcUI.Btn(card.transform, null, () => RotatePiece(pid), ArcUI.Look.Cream, cw - 64, 8, 56, 50, 20, "rotate");
                if (pz.flips) ArcUI.Btn(card.transform, null, () => FlipPiece(pid), ArcUI.Look.Cream, cw - 126, 8, 56, 50, 20, "flip");
                ArcUI.Txt(card.transform, FabricNames[p.fabric], 17, ArcUI.Heavy, ArcUI.InkSoft, TextAnchor.MiddleLeft, 14, ch - 34, cw - 28, 28);
            }
            int rows = (rem.Count + 1) / 2;
            trayContent.sizeDelta = new Vector2(0, rows * (ch + 14) + 10);
            if (rem.Count == 0 || finished)
            {
                ArcUI.Emoji(trayContent, "thread", 297, 160, 140);
                trayContent.sizeDelta = new Vector2(0, 320);
            }
        }

        // ================================================================== actions
        void SelectPiece(string id)
        {
            if (finished || paused) return;
            if (id != selectedId) Sfx("pop", 0.45f);
            selectedId = id; ripping = false;
            HighlightTray(); DrawOverlay(); RefreshHud();
        }

        /// <summary>Selection colours on the basket cards, without rebuilding them.</summary>
        void HighlightTray()
        {
            if (!trayContent) return;
            foreach (Transform t in trayContent)
            {
                if (!t.name.StartsWith("Piece ")) continue;
                bool sel = t.name == "Piece " + selectedId;
                var img = t.GetComponent<Image>(); if (img) img.color = sel ? SidUI.Hex("#E4F5EC") : Color.white;
                var o = t.GetComponent<Outline>(); if (o) { o.effectColor = sel ? ArcUI.SageDark : ArcUI.Line; o.effectDistance = new Vector2(sel ? 3 : 1.5f, sel ? -3 : -1.5f); }
                var cg = t.GetComponent<CanvasGroup>() ?? t.gameObject.AddComponent<CanvasGroup>();
                cg.alpha = t.name == "Piece " + dragId ? 0.35f : 1;
            }
        }

        void RotatePiece(string id)
        {
            if (finished || paused) return;
            rotations[id] = rotations[id] + 1; selectedId = id; ripping = false;
            Sfx("fabric", 0.5f);
            if (dragId == id) MakeGhost();
            DrawTray(); HighlightTray(); DrawOverlay(); RefreshHud();
        }

        void FlipPiece(string id)
        {
            if (finished || paused || !pz.flips) return;
            rotations[id] = -rotations[id]; flips[id] = !flips[id]; selectedId = id; ripping = false;
            Sfx("fabric", 0.5f);
            if (dragId == id) MakeGhost();
            DrawTray(); HighlightTray(); DrawOverlay(); RefreshHud();
        }

        // ---- dragging a piece from the basket onto the quilt
        string dragId; bool trayDirty; Vector2 ghostMouse; int dragLost;

        void BeginDrag(string id, UnityEngine.EventSystems.PointerEventData e)
        {
            if (finished || paused) return;
            KillGhost();
            dragId = id;                       // set first: from here on the basket isn't rebuilt
            SelectPiece(id);
            MakeGhost();
            Dragging(e);
        }

        /// <summary>The piece under the mouse while dragging, at quilt size, with the square that will land on the
        /// hovered quilt square right under the pointer.</summary>
        void MakeGhost()
        {
            if (ghost) UnityEngine.Object.Destroy(ghost.gameObject);
            ghost = null;
            var p = Remaining.FirstOrDefault(r => r.id == dragId); if (p == null) return;
            var cells = Orient(p.shape, rotations[p.id], flips[p.id]); var bb = Bounds(cells);
            var g = ArcUI.Box(Stage, "Ghost", 0, 0, bb.x * cell, bb.y * cell);
            foreach (var c in cells)
            {
                var img = ArcUI.Img(g, Fabric(p.fabric), Color.white, c.x * cell, c.y * cell, cell, cell, false);
                img.type = Image.Type.Tiled; img.pixelsPerUnitMultiplier = 1.6f;
                ArcUI.Img(g, SidArcadeArt.Outline(8, 3), new Color(0.35f, 0.25f, 0.18f, 0.6f), c.x * cell, c.y * cell, cell, cell, false).type = Image.Type.Sliced;
            }
            var sh = g.gameObject.AddComponent<Shadow>(); sh.effectColor = new Color(0, 0, 0, 0.3f);
            ghost = g.gameObject.AddComponent<Image>(); ghost.color = new Color(0, 0, 0, 0); ghost.raycastTarget = false;
            var cg = g.gameObject.AddComponent<CanvasGroup>(); cg.blocksRaycasts = false; cg.interactable = false; cg.alpha = 0.9f;
            // the grab point: the square ExactCells puts on the drop square (its middle square)
            var rel = ExactCells(p, rotations[p.id], flips[p.id], 0, 0);
            int mx = rel.Min(c => c.x), my = rel.Min(c => c.y);
            g.pivot = new Vector2((-mx + 0.5f) / bb.x, 1 - (-my + 0.5f) / bb.y);
            PlaceGhost();
        }

        void PlaceGhost()
        {
            if (!ghost) return;
            var g = (RectTransform)ghost.transform;
            g.anchorMin = g.anchorMax = new Vector2(0, 1);      // the stage's pivot is its top-left corner
            g.anchoredPosition = ghostMouse;
            // over the quilt, fade the ghost so the green / red landing outline underneath reads clearly
            ghost.GetComponent<CanvasGroup>().alpha = hover.HasValue ? 0.45f : 0.92f;
        }

        void Dragging(UnityEngine.EventSystems.PointerEventData e)
        {
            if (dragId == null) return;
            RectTransformUtility.ScreenPointToLocalPointInRectangle(Stage, e.position, e.pressEventCamera, out ghostMouse);
            SetHover(CellAt(boardPointer.UV(e.position, e.pressEventCamera)));
            PlaceGhost();
        }

        void EndDrag(string id, UnityEngine.EventSystems.PointerEventData e)
        {
            if (dragId == null) return;
            var c = CellAt(boardPointer.UV(e.position, e.pressEventCamera));
            KillGhost();
            if (c.HasValue && !finished && !paused) TryPlace(id, c.Value);
            if (trayDirty || !finished) { DrawTray(); DrawOverlay(); }
        }

        /// <summary>Ends a drag and removes its ghost; safe to call any time.</summary>
        void KillGhost()
        {
            if (ghost) UnityEngine.Object.Destroy(ghost.gameObject);
            ghost = null;
            dragId = null;
            foreach (var g in Stage.GetComponentsInChildren<RectTransform>(true).Where(r => r && r.name == "Ghost").ToList()) UnityEngine.Object.Destroy(g.gameObject);
        }

        void CellClick(Vector2Int c)
        {
            if (finished || paused) return;
            if (ripping)
            {
                var idx = placements.FindIndex(p => p.cells.Contains(c));
                if (idx >= 0) Unpick(idx); else toast.Show("Click a sewn piece to unpick it");
                return;
            }
            if (selectedId == null) { if (!Occupied.Contains(c)) toast.Show("Pick a piece first"); return; }
            TryPlace(selectedId, c);
        }

        void Flash(string text, Color c, bool shake) { toast.Show(text, c); if (shake) ArcFx.Shake(board, 0.35f); }

        void TryPlace(string id, Vector2Int c)
        {
            var piece = Remaining.FirstOrDefault(p => p.id == id);
            if (piece == null || finished || paused) return;
            var occupied = Occupied;
            if (occupied.Contains(c)) { Sfx("ui_error", 0.5f); Flash("That square is taken", ArcUI.Bad, true); return; }
            var o = EvaluateDrop(pz, occupied, Remaining, piece, rotations[id], flips[id], c.x, c.y);
            if (!o.ok)
            {
                mistakes++;
                Sfx("ui_error", 0.5f);
                int left = ThreadLeft;
                if (pz.thread > 0 && left <= 0) { Unravel(); return; }
                string msg = Failure[o.reason];
                if (pz.thread > 0 && left <= 2) msg += " · " + left + " thread left";
                Flash(msg, ArcUI.Bad, true);
                RefreshHud();
                return;
            }
            placements.Add((piece.id, piece.fabric, o.cells));
            if (paid.Add(piece.id)) Progress();
            selectedId = null; hintKeys = null;
            Sfx("stitch", 0.7f);
            int total = pz.size * pz.size;
            if (occupied.Count + o.cells.Count == total) { Solve(); return; }
            Flash(Praise[placements.Count % Praise.Length], ArcUI.Good, false);
            RefreshAll();
        }

        void Unpick(int idx)
        {
            placements.RemoveAt(idx); rips++; ripping = false; hintKeys = null;
            Sfx("scrub", 0.5f);
            int left = ThreadLeft;
            if (pz.thread > 0 && left <= 0) { Unravel(); return; }
            toast.Warn("Unpicked, back in the basket" + (pz.thread > 0 && left <= 2 ? " · " + left + " thread left" : ""));
            RefreshAll();
        }

        void ToggleRip()
        {
            if (finished || paused || placements.Count == 0) return;
            ripping = !ripping; selectedId = null;
            if (ripping) toast.Show("Click a sewn piece to unpick it");
            RefreshAll();
        }

        bool SolvableWithout(IEnumerable<int> taken)
        {
            var t = taken.ToList();
            var without = Occupied; foreach (int i in t) foreach (var c in placements[i].cells) without.Remove(c);
            var returned = t.Select(i => pz.pieces.First(p => p.id == placements[i].pieceId));
            return FindSolution(pz, without, Remaining.Concat(returned).ToList()) != null;
        }

        void GiveHint()
        {
            if (finished || paused || hintKeys != null || Remaining.Count == 0) return;
            var solution = FindSolution(pz, Occupied, Remaining);
            if (solution == null)
            {
                if (!pz.ripper) { toast.Show("Something is in the way"); return; }
                // point at a sewn piece that has to come out
                int blocker = -1; bool more = false;
                for (int i = placements.Count - 1; i >= 0 && blocker < 0; i--) if (SolvableWithout(new[] { i })) blocker = i;
                for (int i = placements.Count - 1; i >= 0 && blocker < 0; i--)
                    for (int j = i - 1; j >= 0 && blocker < 0; j--) if (SolvableWithout(new[] { i, j })) { blocker = i; more = true; }
                if (blocker < 0) { toast.Show("Something is in the way, unpick a few pieces"); return; }
                hints++; selectedId = null; ripping = true; hintKeys = new HashSet<Vector2Int>(placements[blocker].cells);
                Sfx("chime_soft", 0.6f);
                toast.Hint(more ? "Unpick the glowing piece, and one more after it" : "Unpick the glowing piece");
                RefreshAll();
                return;
            }
            var sel = Selected;
            var step = sel != null && solution.Any(s => s.typeKey == sel.typeKey) ? solution.First(s => s.typeKey == sel.typeKey) : solution[0];
            var piece = sel != null && sel.typeKey == step.typeKey ? sel : Remaining.First(p => p.typeKey == step.typeKey);
            bool twist = Signature(Orient(piece.shape, rotations[piece.id], flips[piece.id])) != Signature(step.cells);
            hints++; selectedId = piece.id; ripping = false; hintKeys = new HashSet<Vector2Int>(step.cells);
            Sfx("chime_soft", 0.6f);
            toast.Hint(twist ? "Glowing squares: " + (pz.flips ? "turn or flip it" : "turn it") + " first" : "Try the glowing squares");
            RefreshAll();
        }

        // ================================================================== endings
        void Solve()
        {
            finished = true;
            int stars = Stars(mistakes, rips, hints, peeks);
            SidArcadeRecords.SetInt(Game, "plays-" + diff.id, SidArcadeRecords.Int(Game, "plays-" + diff.id) + 1);
            if (!diff.generated) SidArcadeRecords.Best(Game, "best-" + pz.id, stars);
            Complete();
            RefreshAll();
            ArcFx.Pulse(board, 0.02f, 6);
            ArcUI.Confetti(Stage);
            Later(0.9f, () =>
            {
                var stats = new List<(string, string, string)> { ("stopwatch", "Time", Clock(time)), ("scissors", "Slips", mistakes.ToString()) };
                if (pz.ripper) stats.Add(("undo", "Unpicks", rips.ToString()));
                stats.Add(("bulb", "Hints", hints.ToString()));
                if (pz.hiddenReference) stats.Add(("eye", "Peeks", peeks.ToString()));
                var card = ArcUI.Result(Stage, diff.name, Headlines[stars], stars, null, null, stats.ToArray(), out var r,
                    ("Play again", () => PlayNew(diffIndex), ArcUI.Look.Neon, "play"), ("Retry quilt", () => Start(diffIndex, puzzleIndex), ArcUI.Look.Cream, "restart"), ("Menu", Menu, ArcUI.Look.Cream, "menu"));
                Push(r, false);
            });
        }

        void Unravel()
        {
            finished = true; selectedId = null; ripping = false; hintKeys = null;
            Sfx("ui_error", 0.7f);
            RefreshAll();
            ArcFx.Shake(board, 0.6f);
            Later(0.9f, () =>
            {
                int total = pz.size * pz.size, filled = placements.Sum(p => p.cells.Count);
                ArcUI.Result(Stage, diff.name, "Out of thread", -1, "thread", "The quilt came apart. Every slip and unpick uses a spool of thread.",
                    new[] { ("puzzle", "Quilt filled", Mathf.RoundToInt(filled * 100f / total) + "%"), ("scissors", "Slips", mistakes.ToString()), ("undo", "Unpicks", rips.ToString()), ("stopwatch", "Time", Clock(time)) }, out var r,
                    ("Try again", () => Start(diffIndex, puzzleIndex), ArcUI.Look.Sage, "restart"), ("New quilt", () => PlayNew(diffIndex), ArcUI.Look.Cream, "play"), ("Menu", Menu, ArcUI.Look.Cream, "menu"));
                Push(r, false);
            });
        }

        static string Clock(float s) { int t = Mathf.FloorToInt(s); return (t / 60) + ":" + (t % 60).ToString("00"); }

        void SetPaused(bool p)
        {
            if (pz == null || finished) return;
            paused = p; peeking = false;
            if (p && dragId != null) { KillGhost(); SetHover(null); DrawTray(); }
            if (pauseCard) UnityEngine.Object.Destroy(pauseCard);
            if (p)
            {
                pauseCard = ArcUI.Pause(Stage, () => SetPaused(false), () => Start(diffIndex, puzzleIndex), ShowHelp, Menu);
                Sfx("ui_open", 0.5f);
            }
            RefreshRef();
        }

        // ================================================================== frame
        public override void Tick(float dt)
        {
            if (pz == null) return;
            // a drag whose end never arrived (the window lost focus, the card went away...): put the piece back
            // (a few frames' grace: the event system may deliver the real end of the drag after this runs)
            if (dragId != null && !Input.GetMouseButton(0)) { if (++dragLost > 3) { KillGhost(); SetHover(null); DrawTray(); } } else dragLost = 0;
            bool frozen = paused || (helpCard && helpCard.activeInHierarchy) || finished;
            if (!frozen)
            {
                time += dt;
                if (timeT) timeT.text = Clock(time);
                if (countdown > 0) { countdown -= dt; if (countdown <= 0) countdown = 0; RefreshRef(); }
                if (peeking) { peekLeft -= dt; if (peekLeft <= 0) { peeking = false; RefreshRef(); } }
            }
            if (!frozen && !HasOverlay)
            {
                if (selectedId != null && Input.GetKeyDown(KeyCode.R)) RotatePiece(selectedId);
                if (selectedId != null && pz.flips && Input.GetKeyDown(KeyCode.F)) FlipPiece(selectedId);
                if (Input.GetKeyDown(KeyCode.P)) SetPaused(true);
            }
        }

        public override bool Escape()
        {
            if (helpCard) { UnityEngine.Object.Destroy(helpCard); helpCard = null; return true; }
            if (pz == null) return false;                                       // the title screen: back to the list
            if (paused) { SetPaused(false); return true; }
            if (finished) return false;
            if (dragId != null) { KillGhost(); SetHover(null); DrawTray(); return true; }
            if (selectedId != null || ripping) { selectedId = null; ripping = false; RefreshAll(); return true; }
            SetPaused(true);
            return true;
        }

        /// <summary>Turns a piece to a solution step's orientation and returns the square to drop it on.</summary>
        Vector2Int Prepare(Piece piece, List<Vector2Int> stepCells)
        {
            for (int t = 0; t < 8 && Signature(Orient(piece.shape, rotations[piece.id], flips[piece.id])) != Signature(stepCells); t++)
            { if (t == 4 && pz.flips) { flips[piece.id] = !flips[piece.id]; } rotations[piece.id]++; }
            if (pz.assist) return stepCells[0];
            var rel = ExactCells(piece, rotations[piece.id], flips[piece.id], 0, 0);
            return new Vector2Int(stepCells.Min(c => c.x) - rel.Min(c => c.x), stepCells.Min(c => c.y) - rel.Min(c => c.y));
        }

        public override string AutoPlay()
        {
            if (pz == null) PlayNew(0);
            // first, one real drag through the event system, as a player would do it with the mouse
            string drag = "no drag";
            var first = FindSolution(pz, Occupied, Remaining);
            if (first != null && !finished)
            {
                var piece = Remaining.First(p => p.typeKey == first[0].typeKey);
                var target = Prepare(piece, first[0].cells);
                DrawTray();
                var card = trayContent.Cast<Transform>().FirstOrDefault(t => t.gameObject.activeSelf && t.name == "Piece " + piece.id);
                if (card)
                {
                    var es = UnityEngine.EventSystems.EventSystem.current;
                    var ev = new UnityEngine.EventSystems.PointerEventData(es) { button = UnityEngine.EventSystems.PointerEventData.InputButton.Left, pointerDrag = card.gameObject };
                    ev.position = RectTransformUtility.WorldToScreenPoint(null, card.position);
                    UnityEngine.EventSystems.ExecuteEvents.Execute(card.gameObject, ev, UnityEngine.EventSystems.ExecuteEvents.beginDragHandler);
                    bool ghostShown = ghost;
                    ev.position = RectTransformUtility.WorldToScreenPoint(null, board.TransformPoint(new Vector3((target.x + 0.5f) * cell, -(target.y + 0.5f) * cell, 0)));
                    UnityEngine.EventSystems.ExecuteEvents.Execute(card.gameObject, ev, UnityEngine.EventSystems.ExecuteEvents.dragHandler);
                    UnityEngine.EventSystems.ExecuteEvents.Execute(card.gameObject, ev, UnityEngine.EventSystems.ExecuteEvents.endDragHandler);
                    bool placed = placements.Any(q => q.pieceId == piece.id);
                    drag = "drag " + (ghostShown ? "showed the piece" : "showed nothing") + ", " + (placed ? "sewed it" : "missed") + ", ghosts left " + (ghost ? 1 : 0);
                }
            }
            int guard = 0;
            while (!finished && guard++ < 40)
            {
                var sol = FindSolution(pz, Occupied, Remaining);
                if (sol == null) break;
                var step = sol[0];
                var piece = Remaining.First(p => p.typeKey == step.typeKey);
                var target = Prepare(piece, step.cells);
                selectedId = piece.id;
                TryPlace(piece.id, target);
            }
            return drag + "; " + (finished ? "sewed the whole quilt (" + pz.id + ")" : "placed " + placements.Count + " pieces");
        }

        public static void Cover(RectTransform r, float w, float h)
        {
            ArcUI.Img(r, SidArcadeArt.Gradient(SidUI.Hex("#BFEDE5"), SidUI.Hex("#2FBFA8"), "patch-cover"), Color.white, 0, 0, w, h, false);
            var p = Difficulties[0].puzzles[3];
            float s = h * 0.8f, c = s / p.size;
            var q = ArcUI.Box(r, "Quilt", (w - s) / 2, (h - s) / 2, s, s);
            q.localRotation = Quaternion.Euler(0, 0, -6);
            for (int y = 0; y < p.size; y++)
                for (int x = 0; x < p.size; x++)
                {
                    var img = ArcUI.Img(q, Fabric(p.fabrics[p.layout[y][x]]), Color.white, x * c, y * c, c, c, false);
                    img.type = Image.Type.Tiled; img.pixelsPerUnitMultiplier = 2.5f;
                }
        }
    }
}
