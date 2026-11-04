using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.UI;
using static SidneyHarbor.Game.ArcNotionsRules;

namespace SidneyHarbor.Game
{
    /// <summary>The Notions Cabinet (StitchingGame "stitcher" pack): a sorting puzzle.  Click an item, then the drawer it
    /// should go to, until every drawer holds one kind of notion.  Easy drawers are labelled; Medium leaves the choice to
    /// you; Hard stacks the drawers (only the top item comes out); Extra Hard adds wrapped parcels, a tied-shut drawer
    /// and an optional move limit.  Stars compare your moves with the fewest possible.</summary>
    public sealed class ArcNotionsCabinet : ArcGame
    {
        const string Game = "notions-cabinet";
        static readonly string[] Headlines = { "", "All sorted!", "Tidy work!", "Neat as a pin!" };

        int diffIndex; bool moveLimit;
        Difficulty diff; Level level; int levelIndex;
        Comp[] board; readonly List<Comp[]> history = new List<Comp[]>();
        HashSet<string> seen = new HashSet<string>(); List<string> justRevealed = new List<string>();
        readonly HashSet<int> paidDrawers = new HashSet<int>();
        string selectedId; (string itemId, int toIndex, int toSlot, int movesLeft)? hint;
        int moves, hintsThis, hintsAll, undos, par, budget; float time; bool paused, locked, warnedPast; string outcome;
        int revision; Task<(string itemId, int toIndex, int toSlot, int movesLeft)?> hintTask; int hintRev; Task<bool> deadTask; int deadRev;
        RectTransform cabinet; Text movesT, starsT, budgetT, timeT; Image sortedBar; Text sortedT; Button hintB, undoB;
        ArcToast toast; GameObject pauseCard, helpCard;

        public override void Build()
        {
            diffIndex = Mathf.Clamp(SidArcadeRecords.Int(Game, "difficulty"), 0, Difficulties.Count - 1);
            moveLimit = SidArcadeRecords.Int(Game, "move-limit") == 1;
            Menu();
        }

        // ================================================================== art
        public static Sprite Art(string type)
        {
            switch (type)
            {
                case "woodButton": return SidArcadeArt.SewingButton(SidUI.Hex("#B98A5E"));
                case "pearlButton": return SidArcadeArt.SewingButton(SidUI.Hex("#EFE6D6"));
                case "blueButton": return SidArcadeArt.SewingButton(SidUI.Hex("#6F8497"));
                case "spoolRose": return SidArcadeArt.Spool(SidUI.Hex("#C46A7A"));
                case "spoolSage": return SidArcadeArt.Spool(SidUI.Hex("#7F936F"));
                case "spoolBlue": return SidArcadeArt.Spool(SidUI.Hex("#6F8FB3"));
                case "spoolGold": return SidArcadeArt.Spool(SidUI.Hex("#D2A45D"));
                case "thimble": return SidArcadeArt.Thimble(SidUI.Hex("#C9CCD3"));
                case "yarn": return SidArcadeArt.Emoji("yarn");
                case "scissors": return SidArcadeArt.Emoji("scissors");
                case "pins": return SidArcadeArt.Emoji("round_pushpin");
                case "ribbon": return SidArcadeArt.Emoji("ribbon");
                default: return SidArcadeArt.Emoji("needle");
            }
        }
        // a small mark that tells look-alike spools apart without relying on colour
        static string Mark(string type) => type == "spoolRose" ? "heart" : type == "spoolSage" ? "ring" : type == "spoolBlue" ? "sparkle" : type == "spoolGold" ? "star" : null;

        public static void ItemPicture(Transform parent, string type, float cx, float cy, float size)
        {
            var img = ArcUI.Img(parent, Art(type), Color.white, 0, 0, size, size); img.rectTransform.CC(cx, cy, size, size);
            var m = Mark(type);
            if (m != null)
            {
                var badge = ArcUI.Panel(img.transform, Color.white, size * 0.62f, size * 0.62f, size * 0.36f, size * 0.36f, SidUI.Pill, "Mark");
                ArcUI.Icon(badge.transform, m, ArcUI.Ink, size * 0.18f, size * 0.18f, size * 0.24f);
            }
        }

        // ================================================================== menu
        void Menu()
        {
            ClearStage(); level = null;
            Backdrop(SidUI.Hex("#FFF6EE"), SidUI.Hex("#EED8C4"));
            ArcUI.TitleScreen(Stage, "The Notions Cabinet", "Plan each move so every drawer holds one kind of item.", out var hero, out var content, ShowHelp);
            var demo = new[] { "spoolRose", "woodButton", "thimble" };
            for (int i = 0; i < 3; i++)
            {
                var d = ArcUI.Panel(hero, SidUI.Hex("#9A6E40"), 160 + i * 160, 20, 140, 260, SidUI.RoundLg, "Drawer");
                ArcUI.Panel(d.transform, SidUI.Hex("#5A3F2E"), 10, 10, 120, 240, SidUI.RoundLg, "Inside");
                for (int k = 0; k < 3; k++) ItemPicture(d.transform, demo[(i + k) % 3], 70, 52 + k * 78, 70);
            }
            var items = Difficulties.Select(d => (d.name, d.emoji, SidArcadeRecords.Int(Game, "done-" + d.id))).ToArray();
            List<Button> tabs = null; Button limitB = null; Text limitT = null;
            void Limit() { bool show = Difficulties[diffIndex].puzzles.Any(p => p.budget); limitB.gameObject.SetActive(show); limitT.gameObject.SetActive(show); ArcUI.SetText(limitB, moveLimit ? "Move limit: on" : "Move limit: off"); ArcUI.Restyle(limitB, moveLimit ? ArcUI.Look.Coral : ArcUI.Look.Cream); }
            tabs = ArcUI.Tabs(content, 0, 0, 1100, items, diffIndex, i => { diffIndex = i; SidArcadeRecords.SetInt(Game, "difficulty", i); ArcUI.SelectTab(tabs, i); Sfx("ui_hover", 0.5f); Limit(); });
            ArcUI.Btn(content, "Play", () => PlayNew(diffIndex), ArcUI.Look.Neon, 350, 170, 400, 96, 38, "play");
            limitB = ArcUI.Btn(content, "Move limit", () => { moveLimit = !moveLimit; SidArcadeRecords.SetInt(Game, "move-limit", moveLimit ? 1 : 0); Limit(); }, ArcUI.Look.Cream, 800, 184, 290, 68, 22, null, "hourglass");
            limitT = ArcUI.Txt(content, "With the limit on, Extra Hard cabinets are lost if you run past their move budget.", 20, ArcUI.Bold, ArcUI.InkSoft, TextAnchor.MiddleCenter, 0, 290, 1100, 36);
            Limit();
        }

        void ShowHelp()
        {
            var d = diff ?? Difficulties[diffIndex];
            var steps = new List<(string, string)> { ("round_pushpin", "Click an item to pick it up"), ("drawer", "Click a drawer to put it there"), ("sparkles", "Every drawer ends up holding one kind"), ("star", "Fewer moves and hints = more stars") };
            if (d.id == "hard" || d.id == "extra") steps.Add(("cabinet", "Stacked drawers: only the top item comes out"));
            if (d.id == "extra") { steps.Add(("gift", "Wrapped parcels show what they are once on top")); steps.Add(("knot", "A tied drawer opens once its kind is sorted")); }
            if (helpCard) UnityEngine.Object.Destroy(helpCard);
            helpCard = ArcUI.Help(Stage, "How to play", steps.ToArray(), () => { if (helpCard) UnityEngine.Object.Destroy(helpCard); });
            Push(helpCard);
        }

        void PlayNew(int di)
        {
            var d = Difficulties[di];
            var q = SidArcadeRecords.Str(Game, "deck-" + d.id).Split(',').Where(s => s.Length > 0).Select(int.Parse).Where(i => i < d.puzzles.Count).ToList();
            int last = SidArcadeRecords.Int(Game, "last-" + d.id, -1);
            if (q.Count == 0) { q = Enumerable.Range(0, d.puzzles.Count).OrderBy(_ => UnityEngine.Random.value).ToList(); if (q.Count > 1 && q[0] == last) { q.Add(q[0]); q.RemoveAt(0); } }
            int idx = q[0]; q.RemoveAt(0);
            SidArcadeRecords.SetStr(Game, "deck-" + d.id, string.Join(",", q)); SidArcadeRecords.SetInt(Game, "last-" + d.id, idx);
            Start(di, idx);
        }

        void Start(int di, int li)
        {
            diffIndex = di; diff = Difficulties[di]; levelIndex = li; level = diff.puzzles[li];
            par = Par(level); budget = moveLimit ? BudgetFor(level, par) : -1;
            board = CreateBoard(level); history.Clear();
            seen = new HashSet<string>(Uncovered(board)); justRevealed.Clear(); paidDrawers.Clear();
            dragItem = null; dragGhost = null; dragSource = null;
            selectedId = null; hint = null; moves = 0; hintsThis = 0; time = 0; paused = false; locked = false; warnedPast = false; outcome = null;
            revision++; hintTask = null; deadTask = null;
            Sfx("coin", 0.5f);
            BuildPlay();
        }

        // ================================================================== play screen
        void BuildPlay()
        {
            ClearStage();
            Backdrop(SidUI.Hex("#FFF6EE"), SidUI.Hex("#EED8C4"));
            var hud = ArcUI.Hud(Stage);
            ArcUI.Badge(hud, diff.emoji, diff.name + " · " + level.number, 16, 14, 250);
            sortedT = ArcUI.Txt(hud, "", 22, ArcUI.Heavy, ArcUI.Ink, TextAnchor.MiddleRight, 280, 0, 150, 84);
            sortedBar = ArcUI.Bar(hud, 440, 31, 300, 22, ArcUI.Good);
            movesT = ArcUI.Chip(hud, "shuffle", "", 770, 14, 270, 56);
            starsT = ArcUI.Chip(hud, "star", "", 1056, 14, 130, 56);
            if (budget > 0) budgetT = ArcUI.Chip(hud, "hourglass", "", 1202, 14, 190, 56, null, true);
            timeT = ArcUI.Chip(hud, "stopwatch", "0:00", budget > 0 ? 1408 : 1202, 14, 160, 56, null, true);
            ArcUI.Btn(hud, null, ShowHelp, ArcUI.Look.Cream, ArcGame.W - 260, 12, 96, 60, 22, "question");
            ArcUI.Btn(hud, null, () => SetPaused(true), ArcUI.Look.Cream, ArcGame.W - 150, 12, 96, 60, 22, "pause");
            cabinet = ArcUI.Box(Stage, "Cabinet", 0, 110, ArcGame.W, 670);
            undoB = ArcUI.Btn(Stage, "Undo", () => Undo(false), ArcUI.Look.Cream, ArcGame.W / 2 - 430, 806, 260, 76, 26, "undo");
            ArcUI.ConfirmBtn(Stage, "Restart", "Click again", Restart, ArcGame.W / 2 - 130, 810, 260, "restart");
            hintB = ArcUI.Btn(Stage, "Hint", TakeHint, ArcUI.Look.Hint, ArcGame.W / 2 + 170, 806, 260, 76, 26, null, "bulb");
            toast = new ArcToast(Stage, 780);
            Refresh();
        }

        void Refresh()
        {
            var complete = CompleteFlags(board); var open = OpenFlags(board, complete);
            int goal = LevelTypes(level).Count, sorted = complete.Count(c => c);
            sortedT.text = "Sorted " + sorted + "/" + goal;
            ArcUI.SetBar(sortedBar, sorted / (float)goal);
            movesT.text = moves + " moves · target " + par;
            starsT.text = StarsFor(moves, par, hintsThis) + " / 3";
            if (budgetT) { int left = Mathf.Max(0, budget - moves); budgetT.text = left + " left"; budgetT.color = left <= 5 ? ArcUI.Bad : ArcUI.Ink; }
            ArcUI.Enable(undoB, history.Count > 0 && !locked);
            ArcUI.Enable(hintB, !locked && hint == null && hintTask == null);
            DrawCabinet(complete, open);
        }

        void DrawCabinet(bool[] complete, bool[] open)
        {
            // never rebuild the cabinet mid-drag: the dragged item would be destroyed and never hear the end of the drag
            if (dragItem != null) { cabinetDirty = true; return; }
            cabinetDirty = false;
            drawerRects.Clear(); wellRects.Clear();
            SidUI.Clear(cabinet);
            int n = board.Length, cap = board.Max(c => c.slots.Length);
            float colW = Mathf.Min(220, (ArcGame.W - 120 - (n - 1) * 22) / n), slotH = Mathf.Min(122, (600 - 90) / (float)cap);
            float total = n * colW + (n - 1) * 22, x0 = (ArcGame.W - total) / 2;
            var uncovered = new HashSet<string>(Uncovered(board));
            for (int i = 0; i < n; i++)
            {
                var c = board[i]; bool spare = c.kind == "spare";
                float x = x0 + i * (colW + 22), h = 90 + c.slots.Length * slotH + 20, y = 640 - h;
                int idx = i;
                ArcUI.Shadow(cabinet, x, y, colW, h, 0.28f, 14);
                var frame = ArcUI.Panel(cabinet, spare ? SidUI.Hex("#7F936F") : SidUI.Hex("#9A6E40"), x, y, colW, h, SidUI.RoundLg, "Drawer " + c.id);
                frame.raycastTarget = true;
                var fb = frame.gameObject.AddComponent<Button>(); fb.transition = Selectable.Transition.None; fb.onClick.AddListener(() => PressCompartment(idx));
                var dropRing = ArcUI.Img(frame.transform, SidArcadeArt.Outline(30, 7), ArcUI.Teal, -8, -8, colW + 16, h + 16, false); dropRing.type = Image.Type.Sliced; dropRing.enabled = false; dropRing.name = "Drop ring";
                drawerRects.Add((i, (RectTransform)frame.transform, dropRing));
                // label plate
                var plate = ArcUI.Panel(frame.transform, complete[i] ? ArcUI.Gold : SidUI.Hex("#F3E1C2"), 10, 10, colW - 20, 66, SidUI.Round, "Label");
                if (complete[i]) { ArcUI.Emoji(plate.transform, "ribbon", 34, 33, 46); ArcUI.Txt(plate.transform, "Sorted", 22, ArcUI.Heavy, SidUI.Hex("#5A3A0A"), TextAnchor.MiddleLeft, 62, 0, colW - 80, 66); }
                else if (c.label != null) { ItemPicture(plate.transform, c.label, 34, 33, 50); ArcUI.Fit(ArcUI.Txt(plate.transform, ItemNames[c.label], 19, ArcUI.Heavy, ArcUI.Ink, TextAnchor.MiddleLeft, 64, 0, colW - 84, 66), 12); }
                else ArcUI.Txt(plate.transform, spare ? "Spare tray" : "Drawer " + (i + 1), 22, ArcUI.Heavy, ArcUI.Ink, TextAnchor.MiddleCenter, 0, 0, colW - 20, 66);
                var inside = ArcUI.Panel(frame.transform, spare ? SidUI.Hex("#4F6345") : SidUI.Hex("#5A3F2E"), 10, 84, colW - 20, c.slots.Length * slotH + 6, SidUI.RoundLg, "Inside");
                if (hint.HasValue && hint.Value.toIndex == i) { var g = ArcUI.Img(frame.transform, SidArcadeArt.Outline(30, 6), ArcUI.Gold, -6, -6, colW + 12, h + 12, false); g.type = Image.Type.Sliced; ArcFx.Pulse(g, 0.02f, 7); }
                // slots: slot 0 at the bottom, like a stack
                for (int s = 0; s < c.slots.Length; s++)
                {
                    float sy = 84 + (c.slots.Length - 1 - s) * slotH + 3;
                    var well = ArcUI.Panel(frame.transform, ArcUI.A(Color.white, 0.08f), 18, sy + 4, colW - 36, slotH - 8, SidUI.RoundLg, "Slot " + s);
                    well.raycastTarget = true;
                    int ss = s;
                    var wb = well.gameObject.AddComponent<Button>(); wb.transition = Selectable.Transition.None; wb.onClick.AddListener(() => PressSlot(idx, ss));
                    wellRects.Add((i, s, (RectTransform)well.transform));
                    var it = c.slots[s];
                    if (it == null) continue;
                    bool sel = it.id == selectedId, glow = hint.HasValue && hint.Value.itemId == it.id;
                    float isz = Mathf.Min(slotH - 14, colW - 50);
                    var holder = ArcUI.Box(frame.transform, "Item " + it.type, (colW - isz) / 2, sy + (slotH - isz) / 2 - (sel ? 12 : 0), isz, isz);
                    if (sel || glow) { var gl = ArcUI.Img(holder, SidArcadeArt.Glow(), sel ? ArcUI.A(ArcUI.Teal, 0.9f) : ArcUI.A(ArcUI.Gold, 0.95f), -24, -24, isz + 48, isz + 48, false); if (glow) ArcFx.Pulse(gl, 0.12f, 8); }
                    bool wrapped = level.wrapped && !seen.Contains(it.id);
                    if (wrapped) ArcUI.Img(holder, SidArcadeArt.Parcel(), Color.white, 0, 0, isz, isz);
                    else ItemPicture(holder, it.type, isz / 2, isz / 2, isz);
                    if (c.stacked && !uncovered.Contains(it.id)) { var dim = ArcUI.Img(holder, SidUI.Circle, ArcUI.A(Color.black, 0.18f), 0, 0, isz, isz); }
                    if (justRevealed.Contains(it.id)) ArcFx.Pop(holder, 0.45f);
                    var ib = ArcUI.Hit(holder, () => PressItem(it.id), 0, 0, isz, isz, "Pick " + it.id);
                    // drag and drop: pick the item up and drop it on a drawer (clicking works as before)
                    var ptr = ArcPointer.On(ib.targetGraphic);
                    string itemId = it.id; var itemHolder = holder; bool shownWrapped = wrapped; string itemType = it.type;
                    ptr.rawBeginDrag = e => BeginItemDrag(itemId, itemType, shownWrapped, itemHolder, e);
                    ptr.rawDrag = e => ItemDragging(e);
                    ptr.rawEndDrag = e => EndItemDrag(e);
                }
                if (!open[i])
                {
                    var tie = ArcUI.Panel(frame.transform, ArcUI.A(ArcUI.Night, 0.55f), 10, 84, colW - 20, c.slots.Length * slotH + 6, SidUI.RoundLg, "Tied");
                    ArcUI.Emoji(tie.transform, "knot", (colW - 20) / 2, (c.slots.Length * slotH) / 2 - 20, Mathf.Min(110, colW - 60));
                    ArcUI.Fit(ArcUI.Txt(tie.transform, "Tied until " + ItemNames[c.tiedUntil] + " is sorted", 18, ArcUI.Heavy, Color.white, TextAnchor.MiddleCenter, 8, (c.slots.Length * slotH) / 2 + 40, colW - 36, 60), 12);
                }
            }
        }

        // ================================================================== drag and drop
        string dragItem; RectTransform dragSource, dragGhost; int dragLost; bool cabinetDirty;
        readonly List<(int index, RectTransform rt, Image ring)> drawerRects = new List<(int, RectTransform, Image)>();
        readonly List<(int index, int slot, RectTransform rt)> wellRects = new List<(int, int, RectTransform)>();

        void BeginItemDrag(string id, string type, bool wrapped, RectTransform source, UnityEngine.EventSystems.PointerEventData e)
        {
            if (locked || paused || dragItem != null) return;
            var problem = PickProblem(board, id);
            if (problem != null)
            {
                var f = Find(board, id);
                if (problem != "missing" && f.HasValue) { Sfx("ui_error", 0.5f); toast.Bad(ProblemText(problem, f.Value.index)); ArcFx.Shake(cabinet, 0.3f); }
                return;
            }
            dragItem = id; dragSource = source; selectedId = id; dragLost = 0;
            var cg = source.GetComponent<CanvasGroup>() ?? source.gameObject.AddComponent<CanvasGroup>(); cg.alpha = 0.3f;
            float size = Mathf.Max(96, source.rect.width * 1.1f);
            dragGhost = ArcUI.Box(Stage, "Ghost", 0, 0, size, size);
            dragGhost.pivot = new Vector2(0.5f, 0.5f);
            var glow = ArcUI.Img(dragGhost, SidArcadeArt.Glow(), ArcUI.A(ArcUI.Teal, 0.8f), -26, -26, size + 52, size + 52, false);
            if (wrapped) ArcUI.Img(dragGhost, SidArcadeArt.Parcel(), Color.white, 0, 0, size, size);
            else ItemPicture(dragGhost, type, size / 2, size / 2, size);
            var gcg = dragGhost.gameObject.AddComponent<CanvasGroup>(); gcg.blocksRaycasts = false; gcg.interactable = false;
            Sfx("pop", 0.45f);
            ItemDragging(e);
        }

        int DrawerAt(Vector2 screen, Camera cam, out int slot)
        {
            slot = -1;
            foreach (var w in wellRects) if (w.rt && RectTransformUtility.RectangleContainsScreenPoint(w.rt, screen, cam)) { slot = w.slot; return w.index; }
            foreach (var d in drawerRects) if (d.rt && RectTransformUtility.RectangleContainsScreenPoint(d.rt, screen, cam)) return d.index;
            return -1;
        }

        void ItemDragging(UnityEngine.EventSystems.PointerEventData e)
        {
            if (dragItem == null || !dragGhost) return;
            RectTransformUtility.ScreenPointToLocalPointInRectangle(Stage, e.position, e.pressEventCamera, out var local);
            dragGhost.anchorMin = dragGhost.anchorMax = new Vector2(0, 1);      // the stage's pivot is its top-left corner
            dragGhost.anchoredPosition = local;
            // light up the drawer under the pointer: teal if the item can go there, coral if not
            int over = DrawerAt(e.position, e.pressEventCamera, out _);
            foreach (var d in drawerRects)
            {
                if (!d.ring) continue;
                bool on = d.index == over && Find(board, dragItem)?.index != over;
                d.ring.enabled = on;
                if (on) d.ring.color = MoveProblem(board, dragItem, over) == null ? ArcUI.Teal : ArcUI.Coral;
            }
        }

        void EndItemDrag(UnityEngine.EventSystems.PointerEventData e)
        {
            if (dragItem == null) return;
            string id = dragItem;
            int to = DrawerAt(e.position, e.pressEventCamera, out int slot);
            CancelItemDrag(false);
            var from = Find(board, id);
            if (to >= 0 && from.HasValue && from.Value.index != to) { TryMove(id, to, slot); if (selectedId == id) selectedId = null; }
            Refresh();
        }

        /// <summary>Ends a drag and removes its ghost; the item stays where it was.  Safe to call any time.</summary>
        void CancelItemDrag(bool refresh)
        {
            if (dragGhost) UnityEngine.Object.Destroy(dragGhost.gameObject);
            if (dragSource) { var cg = dragSource.GetComponent<CanvasGroup>(); if (cg) cg.alpha = 1; }
            dragGhost = null; dragSource = null; dragItem = null;
            foreach (var d in drawerRects) if (d.ring) d.ring.enabled = false;
            if (refresh) Refresh();
        }

        string ProblemText(string p, int index)
        {
            if (p == "locked") return "That drawer is finished";
            if (p == "buried") return "Only the top item comes out";
            if (p == "tied" || p == "tied-target") return "Tied shut until " + ItemNames[board[index].tiedUntil] + " is sorted";
            return "No room there";
        }

        // ================================================================== moves
        void PressItem(string id)
        {
            if (locked || paused) return;
            var complete = CompleteFlags(board); var open = OpenFlags(board, complete);
            var problem = PickProblem(board, id, complete, open);
            if (problem == "missing") return;
            var f = Find(board, id).Value;
            if (problem != null)
            {
                // holding an item and clicking one that can't be picked up means "put it in this drawer"
                var held = selectedId != null ? Find(board, selectedId) : null;
                if (held.HasValue && held.Value.index != f.index) { TryMove(selectedId, f.index); return; }
                Sfx("ui_error", 0.5f); toast.Bad(ProblemText(problem, f.index)); ArcFx.Shake(cabinet, 0.3f);
                return;
            }
            if (selectedId != null && selectedId != id)
            {
                var held = Find(board, selectedId);
                if (held.HasValue && held.Value.index != f.index) { TryMove(selectedId, f.index); return; }
            }
            selectedId = selectedId == id ? null : id;
            if (selectedId != null) Sfx("pop", 0.45f);
            Refresh();
        }

        void PressSlot(int index, int slot) { if (selectedId != null) TryMove(selectedId, index, slot); }
        void PressCompartment(int index) { if (selectedId == null) { toast.Show("Pick an item first"); return; } TryMove(selectedId, index); }

        void TryMove(string id, int to, int toSlot = -1)
        {
            if (locked || paused) return;
            var problem = MoveProblem(board, id, to);
            if (problem == "same" || problem == "missing") { selectedId = null; Refresh(); return; }
            var f = Find(board, id).Value;
            if (problem != null)
            {
                int at = problem == "full" || problem == "tied-target" ? to : f.index;
                Sfx("ui_error", 0.5f); toast.Bad(ProblemText(problem, at)); ArcFx.Shake(cabinet, 0.3f);
                return;
            }
            var next = Move(board, id, to, toSlot);
            var before = CompleteFlags(board); var after = CompleteFlags(next);
            int newlyDone = -1;
            for (int i = 0; i < after.Length; i++) if (after[i] && !before[i]) { newlyDone = i; break; }
            var openBefore = OpenFlags(board, before);
            bool untied = OpenFlags(next, after).Where((o, i) => o && !openBefore[i]).Any();
            var revealed = level.wrapped ? Uncovered(next).Where(x => !seen.Contains(x)).ToList() : new List<string>();
            foreach (var r in revealed) seen.Add(r);
            history.Add(board); board = next; justRevealed = revealed;
            moves++; selectedId = null; hint = null; revision++;
            hintTask = null;
            if (newlyDone >= 0 && paidDrawers.Add(newlyDone)) Progress();
            if (IsSolved(board)) { Finish(); return; }
            if (budget > 0 && moves >= budget) { Fail("out-of-moves"); return; }
            // is the cabinet jammed for good?  checked off the main thread, like the web game's worker
            var snapshot = board; deadRev = revision;
            deadTask = Task.Run(() => IsDeadEnd(snapshot));
            if (newlyDone >= 0)
            {
                int done = after.Count(d => d);
                Sfx("ui_chime", 0.7f);
                toast.Good(untied ? "A drawer came untied!" : "Sorted! " + done + "/" + LevelTypes(level).Count);
            }
            else
            {
                Sfx("place", 0.55f);
                int left = budget > 0 ? budget - moves : -1;
                if (left == 5 || left == 1) toast.Warn(left + (left == 1 ? " move left" : " moves left"));
                else if (moves > par && !warnedPast) { warnedPast = true; toast.Warn("Past the target moves"); }
            }
            Refresh();
        }

        void Undo(bool fromStuck)
        {
            if ((locked && !fromStuck) || paused || history.Count == 0) return;
            if (fromStuck) { locked = false; outcome = null; CloseOverlays(); }
            board = history[history.Count - 1]; history.RemoveAt(history.Count - 1);
            justRevealed.Clear(); selectedId = null; hint = null; undos++; revision++; hintTask = null; deadTask = null;
            Sfx("paper", 0.5f);
            toast.Show(fromStuck ? "Backed out, keep going" : "Undone (it still counts)");
            Refresh();
        }

        void Restart()
        {
            if (paused) return;
            CloseOverlays();
            board = CreateBoard(level); history.Clear(); seen = new HashSet<string>(Uncovered(board)); justRevealed.Clear(); paidDrawers.Clear();
            selectedId = null; hint = null; hintsThis = 0; warnedPast = false; moves = 0; locked = false; outcome = null; revision++; hintTask = null; deadTask = null;
            Sfx("fabric", 0.5f); toast.Show("Fresh start");
            Refresh();
        }

        void TakeHint()
        {
            if (locked || paused || hint != null || hintTask != null) return;
            var snapshot = board; hintRev = revision;
            hintTask = Task.Run(() => NextHint(snapshot));
            ArcUI.Enable(hintB, false);
            toast.Show("Thinking...");
        }

        void Finish()
        {
            locked = true; outcome = "completed";
            int stars = StarsFor(moves, par, hintsThis);
            SidArcadeRecords.SetInt(Game, "done-" + diff.id, SidArcadeRecords.Int(Game, "done-" + diff.id) + 1);
            SidArcadeRecords.Best(Game, "best-" + level.id, stars);
            Complete();
            Refresh();
            ArcUI.Confetti(Stage);
            Later(1.1f, () =>
            {
                ArcUI.Result(Stage, diff.name + " · Cabinet " + level.number, Headlines[stars], stars, null, moves <= par ? "Hardly a wasted move!" : "Try again and see if you can reach the target moves.",
                    new[] { ("shuffle", "Moves", moves.ToString()), ("target", "Target", par.ToString()), ("stopwatch", "Time", Clock(time)), ("bulb", "Hints", hintsThis.ToString()) }, out var r,
                    ("Play again", () => PlayNew(diffIndex), ArcUI.Look.Neon, "play"), ("Retry", () => Start(diffIndex, levelIndex), ArcUI.Look.Cream, "restart"), ("Menu", Menu, ArcUI.Look.Cream, "menu"));
                Push(r, false);
            });
        }

        void Fail(string why)
        {
            locked = true; outcome = why;
            Sfx("ui_error", 0.6f);
            Refresh();
            toast.Bad(why == "stuck" ? "No way to sort it from here" : "Out of moves");
            Later(1.1f, () =>
            {
                if (outcome != why) return;
                GameObject root;
                if (why == "stuck")
                    ArcUI.Result(Stage, diff.name, "The cabinet is jammed", -1, "knot", "No move can sort it from here. Undo the last move, or start this cabinet again.", null, out root,
                        ("Undo last move", () => Undo(true), ArcUI.Look.Sage, "undo"), ("Restart", Restart, ArcUI.Look.Cream, "restart"), ("Menu", Menu, ArcUI.Look.Cream, "menu"));
                else
                    ArcUI.Result(Stage, diff.name, "Out of moves", -1, "hourglass", "This cabinet allows " + budget + " moves. Plan a shorter route and try again.", null, out root,
                        ("Try again", () => Start(diffIndex, levelIndex), ArcUI.Look.Sage, "restart"), ("Menu", Menu, ArcUI.Look.Cream, "menu"));
                Push(root, false);
            });
        }

        static string Clock(float s) { int t = Mathf.FloorToInt(s); return (t / 60) + ":" + (t % 60).ToString("00"); }

        void SetPaused(bool p)
        {
            if (level == null || locked && p) return;
            paused = p;
            if (p && dragItem != null) CancelItemDrag(true);
            if (pauseCard) UnityEngine.Object.Destroy(pauseCard);
            if (p) { pauseCard = ArcUI.Pause(Stage, () => SetPaused(false), () => { SetPaused(false); Restart(); }, ShowHelp, Menu); Sfx("ui_open", 0.5f); }
        }

        // ================================================================== frame
        public override void Tick(float dt)
        {
            if (level == null) return;
            // a drag whose end never arrived: put the item back (a few frames' grace for the real end of the drag)
            if (dragItem != null && !Input.GetMouseButton(0)) { if (++dragLost > 3) CancelItemDrag(true); } else dragLost = 0;
            if (!paused && !locked && !(helpCard && helpCard.activeInHierarchy)) { time += dt; if (timeT) timeT.text = Clock(time); }
            if (hintTask != null && hintTask.IsCompleted)
            {
                var t = hintTask; hintTask = null;
                if (hintRev == revision && !locked)
                {
                    var h = t.Status == TaskStatus.RanToCompletion ? t.Result : null;
                    if (h == null) toast.Show("No hint right now");
                    else { hint = h; selectedId = h.Value.itemId; hintsThis++; hintsAll++; Sfx("chime_soft", 0.6f); toast.Hint("Move the glowing item"); }
                    Refresh();
                }
            }
            if (deadTask != null && deadTask.IsCompleted)
            {
                var t = deadTask; deadTask = null;
                if (deadRev == revision && !locked && t.Status == TaskStatus.RanToCompletion && t.Result) Fail("stuck");
            }
        }

        public override bool Escape()
        {
            if (helpCard) { UnityEngine.Object.Destroy(helpCard); helpCard = null; return true; }
            if (level == null) return false;
            if (paused) { SetPaused(false); return true; }
            if (HasOverlay || locked) return false;
            if (dragItem != null) { CancelItemDrag(true); return true; }
            if (selectedId != null) { selectedId = null; Refresh(); return true; }
            SetPaused(true); return true;
        }

        public override void Dispose() { revision++; }

        public override string AutoPlay()
        {
            if (level == null) Start(0, 0);
            // first, one real drag through the event system, as a player would do it with the mouse
            string drag = "no drag";
            var first = NextHint(board);
            if (first != null)
            {
                var pick = cabinet.GetComponentsInChildren<Button>().FirstOrDefault(b => b.name == "Pick " + first.Value.itemId);
                var target = drawerRects.FirstOrDefault(d => d.index == first.Value.toIndex).rt;
                if (pick && target)
                {
                    int before = moves;
                    var es = UnityEngine.EventSystems.EventSystem.current;
                    var ev = new UnityEngine.EventSystems.PointerEventData(es) { button = UnityEngine.EventSystems.PointerEventData.InputButton.Left, pointerDrag = pick.gameObject };
                    ev.position = RectTransformUtility.WorldToScreenPoint(null, pick.transform.position);
                    UnityEngine.EventSystems.ExecuteEvents.Execute(pick.gameObject, ev, UnityEngine.EventSystems.ExecuteEvents.beginDragHandler);
                    bool ghostShown = dragGhost;
                    ev.position = RectTransformUtility.WorldToScreenPoint(null, target.TransformPoint(target.rect.center));
                    UnityEngine.EventSystems.ExecuteEvents.Execute(pick.gameObject, ev, UnityEngine.EventSystems.ExecuteEvents.dragHandler);
                    UnityEngine.EventSystems.ExecuteEvents.Execute(pick.gameObject, ev, UnityEngine.EventSystems.ExecuteEvents.endDragHandler);
                    drag = "drag " + (ghostShown ? "showed the item" : "showed nothing") + ", " + (moves == before + 1 ? "moved it" : "missed") + ", ghosts left " + (dragGhost ? 1 : 0);
                }
            }
            for (int guard = 0; guard < 60 && !locked; guard++)
            {
                var h = NextHint(board);
                if (h == null) break;
                selectedId = h.Value.itemId;
                TryMove(h.Value.itemId, h.Value.toIndex, h.Value.toSlot);
            }
            return drag + "; " + (locked ? "sorted " + level.id + " in " + moves + " moves (target " + par + ")" : "made " + moves + " moves");
        }

        public static void Cover(RectTransform r, float w, float h)
        {
            ArcUI.Img(r, SidArcadeArt.Gradient(SidUI.Hex("#FFB4A8"), SidUI.Hex("#E8434F"), "notions-cover"), Color.white, 0, 0, w, h, false);
            var types = new[] { "spoolRose", "woodButton", "thimble", "spoolGold" };
            float dw = h * 0.42f, gap = dw * 0.18f, x0 = (w - 4 * dw - 3 * gap) / 2;
            for (int i = 0; i < 4; i++)
            {
                var d = ArcUI.Panel(r, SidUI.Hex("#9A6E40"), x0 + i * (dw + gap), h * 0.12f, dw, h * 0.76f, SidUI.Round, "Drawer");
                ArcUI.Panel(d.transform, SidUI.Hex("#5A3F2E"), dw * 0.08f, dw * 0.08f, dw * 0.84f, h * 0.76f - dw * 0.16f, SidUI.Round, "Inside");
                ItemPicture(d.transform, types[i], dw / 2, h * 0.26f, dw * 0.7f);
                ItemPicture(d.transform, types[(i + 1) % 4], dw / 2, h * 0.52f, dw * 0.7f);
            }
        }
    }
}
