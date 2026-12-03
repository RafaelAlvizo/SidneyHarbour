using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace SidneyHarbor.Game
{
    /// <summary>Solving together: the case board (each investigator pins their clue, the team points at a square of the
    /// dispatch grid and everyone agrees), the harbour attendant and the crates (each role checks its own detail on the
    /// crate the team chose, then the engraving on what's inside), and the finale with Maria and the badge.</summary>
    public static class MysBoard
    {
        static readonly Color StringRed = SidUI.Hex("#C8544B");
        static string typedLine;

        // ================================================================================================ the case board
        public static void CaseBoard()
        {
            var cs = SidMystery.Case; if (cs == null || SidMystery.Team == null) return;
            typedLine = null;
            var s = MysScreen.Open("board", null, true);
            string mariaLine = cs.boardIntro != null && cs.boardIntro.Length > 0 ? cs.boardIntro[0] : "Together, they should tell us exactly where to look.";
            bool celebrating = false;
            Action draw = null;
            draw = () =>
            {
                if (!s.Alive) return;
                var t = SidMystery.Team; if (t == null) { s.Close(); return; }
                if (celebrating) return;
                if (t.Phase >= MysPhase.Recover) { celebrating = true; Solved(s, cs); return; }
                if (t.Phase != MysPhase.Board) { s.Close(); return; }
                DrawBoard(s, cs, t, mariaLine);
            };
            Action redraw = null;
            redraw = () => { if (!s.Alive) { SidMystery.Changed -= redraw; SidMystery.Noted -= noted; return; } draw(); };
            void noted(MysNote kind, string who, string text, int arg, bool mine)
            {
                if (!s.Alive) return;
                if (kind == MysNote.Wrong)
                {
                    var hints = cs.wrongHint ?? new string[0];
                    var tries = SidMystery.Team?.tries ?? 1;
                    mariaLine = hints.Length > 0 ? hints[Mathf.Clamp(tries - 1, 0, hints.Length - 1)] : "Check which row and column match your evidence.";
                    draw();
                    SidHUD.I?.Toast("Not quite. Maria has a hint on the board; nothing is lost.", SidUI.Coral, 4);
                }
            }
            SidMystery.Changed += redraw;
            SidMystery.Noted += noted;
            draw();
        }

        static void DrawBoard(MysScreen s, MysCase cs, MysTeam t, string mariaLine)
        {
            s.Clear();
            var c = MysUI.Frame(s, "Case " + cs.number + " · Sidney Library", "The case board", SidUI.Hex("#7A5236"));
            var cork = ArcUI.Img(c, SidMysteryArt.Cork(), Color.white, 0, 0, 1760, 700, false); cork.type = Image.Type.Tiled; cork.raycastTarget = true;
            var frame = cork.gameObject.AddComponent<Outline>(); frame.effectColor = SidUI.Hex("#6B4630"); frame.effectDistance = new Vector2(6, -6);
            // the three clues: pinned on the board, or waiting in their investigator's hand
            float x = 24;
            foreach (var role in MysRoles.Order)
            {
                var lead = cs.Lead(role);
                bool pinned = MysRoles.Has(t.pins, role);
                var holder = t.Holder(role);
                var card = MysUI.Evidence(c, role, lead.evidence, lead.evidenceNote, x, pinned ? 24 : 40, 400, 210);
                card.rectTransform.localEulerAngles = new Vector3(0, 0, pinned ? (role == MysRole.Interviewer ? 2 : -2) : 0);
                if (pinned) { var pin = ArcUI.Emoji(card.transform, "pushpin", 200, 4, 54); ArcFx.Pop(pin, 0.3f); }
                else
                {
                    var cg = card.gameObject.AddComponent<CanvasGroup>(); cg.alpha = 0.75f;
                    if (SidMystery.Has(role)) ArcUI.Btn(c, "Pin my clue", () => SidMystery.Request(MysOp.Pin, (int)role), ArcUI.Look.Gold, x + 60, 210, 280, 60, 24, null, "pushpin");
                    else ArcUI.Fit(ArcUI.Txt(c, holder != null ? (holder.connected ? "Waiting for " + holder.name + " to pin it" : holder.name + " is away") : "Needs someone to take this lead", 20, ArcUI.Bold, Color.white, TextAnchor.MiddleCenter, x, 222, 400, 40), 12);
                }
                x += 420;
            }
            // Maria, top right
            var mb = ArcUI.CardPanel(c, 1290, 24, 450, 250, MysUI.Card, false, "Maria");
            MysUI.Portrait(mb.transform, SidMysteryArt.Maria, "Maria", MysUI.Teal, 70, 70, 110);
            ArcUI.Txt(mb.transform, "MARIA", 18, ArcUI.Heavy, MysUI.Teal, TextAnchor.MiddleLeft, 140, 20, 280, 30);
            var line = ArcUI.Txt(mb.transform, "", 21, ArcUI.Bold, MysUI.Ink, TextAnchor.UpperLeft, 140, 52, 290, 190);
            if (typedLine == mariaLine) line.text = mariaLine;          // already said: no retyping on every update
            else { typedLine = mariaLine; MysTyper.On(line, mariaLine, null, 1); }
            // the dispatch grid, lit up by the pinned clues
            bool heron = MysRoles.Has(t.pins, MysRole.Observer), time = MysRoles.Has(t.pins, MysRole.Interviewer), grid = MysRoles.Has(t.pins, MysRole.Analyst);
            int ansCol = cs.answer % 2, ansRow = cs.answer / 2;
            var g = ArcUI.Box(c, "Grid", 24, 290, 1240, 400);
            const float HX = 150, HY = 64, CW = 530, CH = 150, GAP = 12;
            var paper = ArcUI.Panel(g, SidUI.Hex("#FFFDF4"), 0, 0, 1240, 400, SidUI.RoundLg, "Paper");
            if (heron) ArcUI.Panel(g, ArcUI.A(MysRoles.Tint(MysRole.Observer), 0.18f), HX + ansCol * (CW + GAP) - 6, 4, CW + 12, 392, SidUI.RoundLg, "Bird column");
            if (time) ArcUI.Panel(g, ArcUI.A(MysRoles.Tint(MysRole.Interviewer), 0.18f), 4, HY + ansRow * (CH + GAP) - 6, 1232, CH + 12, SidUI.RoundLg, "Time row");
            for (int col = 0; col < 2; col++)
            {
                ArcUI.Img(g, SidMysteryArt.Bird(cs.cols[col]), Color.white, HX + col * (CW + GAP) + 130, 4, 80, 56);
                ArcUI.Txt(g, SidMysteryArt.BirdName(cs.cols[col]), 28, ArcUI.Display, MysUI.Ink, TextAnchor.MiddleLeft, HX + col * (CW + GAP) + 220, 4, 200, 56);
            }
            for (int row = 0; row < 2; row++)
                ArcUI.Txt(g, cs.times[row], 32, ArcUI.Display, SidMysteryArt.Red, TextAnchor.MiddleCenter, 0, HY + row * (CH + GAP), HX, CH);
            bool canPick = t.pins == MysRoles.All;
            for (int i = 0; i < 4; i++)
            {
                int row = i / 2, col = i % 2, k = i;
                bool picked = t.pick == i;
                var cell = ArcUI.Panel(g, picked ? SidUI.Hex("#FFF1C9") : Color.white, HX + col * (CW + GAP), HY + row * (CH + GAP), CW, CH, SidUI.RoundLg, "Cell " + i);
                var o = cell.gameObject.AddComponent<Outline>(); o.effectColor = picked ? StringRed : MysUI.Line; o.effectDistance = picked ? new Vector2(4, -4) : new Vector2(2, -2);
                if (grid)
                {
                    ArcUI.Fit(ArcUI.Txt(cell.transform, cs.cells[i].placeName, 30, ArcUI.Display, MysUI.Ink, TextAnchor.MiddleLeft, 24, 20, CW - 48, 50), 16);
                    ArcUI.Badge(cell.transform, "gift", "Crate " + cs.cells[i].crate, 24, 84, 180, 46);
                }
                else ArcUI.Txt(cell.transform, "?", 60, ArcUI.Display, SidUI.Hex("#D9CBB5"), TextAnchor.MiddleCenter, 0, 0, CW, CH);
                if (picked) { var p = ArcUI.Emoji(cell.transform, "round_pushpin", CW - 40, 28, 56); ArcFx.Bob(p, 4, 1.5f); }
                if (canPick) { var hit = ArcUI.Hit(cell.transform, () => SidMystery.Request(MysOp.Pick, k), 0, 0, CW, CH, "Pick"); hit.gameObject.AddComponent<SidHover>(); }
            }
            if (!canPick) ArcUI.Txt(g, "Pin all three clues to read the board together.", 22, ArcUI.Bold, MysUI.InkSoft, TextAnchor.MiddleCenter, 0, 372, 1240, 28);
            // the agree bar
            var bar = ArcUI.CardPanel(c, 1290, 300, 450, 390, MysUI.Card, true, "Agree");
            ArcUI.Txt(bar.transform, t.pick < 0 ? "Choose a square together" : "Everyone agrees?", 28, ArcUI.Display, MysUI.Ink, TextAnchor.MiddleCenter, 20, 20, 410, 44);
            float y = 76;
            foreach (var m in t.members)
            {
                var row = ArcUI.Panel(bar.transform, m.agree ? SidUI.Hex("#E4F5EC") : SidUI.Hex("#F6EBD8"), 24, y, 402, 50, SidUI.Pill, "Member");
                ArcUI.Fit(ArcUI.Txt(row.transform, m.name + (m.connected ? "" : " (away)"), 22, ArcUI.Heavy, MysUI.Ink, TextAnchor.MiddleLeft, 20, 0, 260, 50), 12);
                ArcUI.Txt(row.transform, m.agree ? "Agrees" : "...", 20, ArcUI.Bold, m.agree ? MysUI.Good : MysUI.InkSoft, TextAnchor.MiddleRight, 220, 0, 160, 50);
                y += 58;
            }
            var me = SidMystery.Me;
            bool agreed = me != null && me.agree;
            var b = ArcUI.Btn(bar.transform, agreed ? "Wait, let's rethink" : "Agree", () => SidMystery.Request(MysOp.Agree, agreed ? 0 : 1), agreed ? ArcUI.Look.Cream : ArcUI.Look.Sage, 40, 300, 370, 70, 26, agreed ? "undo" : "check");
            ArcUI.Enable(b, t.pick >= 0);
        }

        static void Solved(MysScreen s, MysCase cs)
        {
            s.Clear();
            var c = MysUI.Frame(s, "Case " + cs.number + " · the answer", "Solved on the board!", SidUI.Hex("#7A5236"));
            var cork = ArcUI.Img(c, SidMysteryArt.Cork(), Color.white, 0, 0, 1760, 700, false); cork.type = Image.Type.Tiled;
            var ans = cs.cells[cs.answer];
            var card = ArcUI.CardPanel(c, 480, 40, 800, 330, SidUI.Hex("#FFFDF4"), true, "Answer");
            ArcUI.Txt(card.transform, cs.AnswerTime + "  +  " + SidMysteryArt.BirdName(cs.AnswerBird), 40, ArcUI.Display, SidMysteryArt.Red, TextAnchor.MiddleCenter, 0, 30, 800, 60);
            ArcUI.Fit(ArcUI.Txt(card.transform, ans.placeName, 54, ArcUI.Display, MysUI.Ink, TextAnchor.MiddleCenter, 20, 110, 760, 80), 24);
            ArcUI.Badge(card.transform, "gift", "Crate " + ans.crate, 310, 210, 180, 56);
            var stamp = ArcUI.Panel(c, ArcUI.A(MysUI.Good, 0.9f), 1180, 30, 260, 110, SidUI.RoundLg, "Stamp");
            ArcUI.Txt(stamp.transform, "LOOK HERE!", 36, ArcUI.Display, Color.white, TextAnchor.MiddleCenter, 0, 0, 260, 110);
            stamp.rectTransform.localEulerAngles = new Vector3(0, 0, -12);
            ArcFx.Pop(stamp, 0.35f, 0.4f); ArcFx.Pop(card, 0.4f);
            ArcUI.Confetti(s.Stage, 40);
            var lines = (cs.solved != null && cs.solved.Length > 0 ? cs.solved : new[] { "That's where we look." }).ToList();
            MysUI.Speech(c, 0, 420, 1760, 260, SidMysteryArt.Maria, "Maria", MysUI.Teal, lines, "To " + cs.recoverPlaceName + "!", () => s.Close());
        }

        // ================================================================================================ the wharf
        public static void Attendant()
        {
            var cs = SidMystery.Case; if (cs == null) return;
            var s = MysScreen.Open("attendant");
            var c = MysUI.Frame(s, "Recovery · " + cs.recoverPlaceName, "The harbour attendant");
            MysUI.Speech(c, 120, 220, 1520, 260, SidMysteryArt.PortraitOf(cs.attendantModel), cs.attendant, SidUI.Hex("#4F8FA0"), new List<string> { cs.attendantLine }, "Check the crates", () => { s.Close(); Crates(); }, 0);
            var dr = ArcUI.CardPanel(c, 120, 20, 700, 170, SidUI.Hex("#FFFDF4"), true, "Record");
            MysUI.Kicker(dr.transform, "Your verified dispatch record", 30, 24, 640, MysUI.Teal);
            var ans = cs.cells[cs.answer];
            ArcUI.Fit(ArcUI.Txt(dr.transform, cs.AnswerTime + " · " + SidMysteryArt.BirdName(cs.AnswerBird) + " · " + ans.placeName + " · crate " + ans.crate, 28, ArcUI.Display, MysUI.Ink, TextAnchor.MiddleLeft, 30, 64, 640, 80), 14);
        }

        public static void Crates()
        {
            var cs = SidMystery.Case; if (cs == null || SidMystery.Team == null) return;
            var s = MysScreen.Open("crates", null, true);
            string note = "Pick a crate together. Then each investigator checks their own clue on it.";
            bool closeUp = false;
            Action draw = null;
            draw = () =>
            {
                if (!s.Alive) return;
                var t = SidMystery.Team; if (t == null) { s.Close(); return; }
                if (t.Phase >= MysPhase.Return) { Recovered(s, cs); return; }
                if (t.Phase != MysPhase.Recover) { s.Close(); return; }
                if (t.opened) { if (!closeUp) { closeUp = true; CloseUp(s, cs); } return; }
                DrawCrates(s, cs, t, note);
            };
            void noted(MysNote kind, string who, string text, int arg, bool mine)
            {
                if (!s.Alive) return;
                if (kind == MysNote.CheckBad) { note = (mine ? "" : who + ": ") + text; draw(); }
                if (kind == MysNote.CheckOk) { note = (mine ? "You" : who) + " confirmed the " + text + "'s detail."; draw(); }
            }
            Action redraw = null;
            redraw = () => { if (!s.Alive) { SidMystery.Changed -= redraw; SidMystery.Noted -= noted; return; } draw(); };
            SidMystery.Changed += redraw; SidMystery.Noted += noted;
            draw();
        }

        static void DrawCrates(MysScreen s, MysCase cs, MysTeam t, string note)
        {
            s.Clear();
            var c = MysUI.Frame(s, "Recovery · " + cs.recoverPlaceName, "The storeroom crates", SidUI.Hex("#4F8FA0"));
            ArcUI.Panel(c, SidUI.Hex("#DCEBF0"), 0, 0, 1760, 700, SidUI.RoundLg, "Wharf");
            for (int i = 0; i < 8; i++) ArcUI.Panel(c, SidUI.Hex("#C9A57E"), 0, 380 + i * 40, 1760, 34, null, "Plank").sprite = null;
            int n = Mathf.Min(cs.crates.Length, 5);
            float w = 300, gap = (1760 - n * w) / (n + 1);
            for (int i = 0; i < n; i++)
            {
                var cr = cs.crates[i]; int k = i;
                bool sel = t.crate == i;
                float x = gap + i * (w + gap);
                var box = ArcUI.Panel(c, SidUI.Hex("#9C6B44"), x, 120, w, 300, SidUI.Round, "Crate " + cr.number);
                for (int sl = 0; sl < 3; sl++) ArcUI.Panel(box.transform, SidUI.Hex("#6B4630"), 0, 20 + sl * 110, w, 16, null, "Slat").sprite = null;
                var label = ArcUI.Panel(box.transform, SidUI.Hex("#F3E4C6"), 30, 60, w - 60, 120, SidUI.Round, "Label");
                ArcUI.Img(label.transform, SidMysteryArt.Bird(cr.bird), Color.white, 10, 10, 120, 100);
                ArcUI.Txt(label.transform, SidMysteryArt.BirdName(cr.bird), 24, ArcUI.Heavy, SidMysteryArt.Navy, TextAnchor.MiddleLeft, 130, 10, w - 200, 100);
                var stamp = ArcUI.Panel(box.transform, ArcUI.A(SidMysteryArt.Red, 0.15f), 24, 200, 130, 60, SidUI.Round, "Stamp");
                ArcUI.Txt(stamp.transform, cr.time, 30, ArcUI.Display, SidMysteryArt.Red, TextAnchor.MiddleCenter, 0, 0, 130, 60);
                stamp.rectTransform.localEulerAngles = new Vector3(0, 0, -6);
                ArcUI.Txt(box.transform, "No. " + cr.number, 36, ArcUI.Display, Color.white, TextAnchor.MiddleRight, 150, 200, w - 170, 60);
                if (sel) { var o = box.gameObject.AddComponent<Outline>(); o.effectColor = MysUI.Gold; o.effectDistance = new Vector2(7, -7); var a = ArcUI.Icon(c, "down", MysUI.Gold, x + w / 2, 80, 60); ArcFx.Bob(a, 8, 2f); }
                var hit = ArcUI.Hit(box.transform, () => SidMystery.Request(MysOp.Crate, k), 0, 0, w, 300, "Pick crate"); hit.gameObject.AddComponent<SidHover>();
            }
            // the three checks
            float bx = 120;
            foreach (var role in MysRoles.Order)
            {
                bool done = MysRoles.Has(t.checks, role); bool mine = SidMystery.Has(role);
                string what = role == MysRole.Observer ? "Check the label's bird" : role == MysRole.Interviewer ? "Check the time stamp" : "Check the crate number";
                var holder = t.Holder(role);
                if (done) { MysUI.RoleChip(c, role, "confirmed", bx, 470, 480, true); }
                else if (mine)
                {
                    var b = ArcUI.Btn(c, MysRoles.Name(role) + ": " + what, () => SidMystery.Request(MysOp.Check, (int)role), ArcUI.Look.Cream, bx, 462, 480, 72, 22, null, MysRoles.Emoji(role));
                    ArcUI.Enable(b, t.crate >= 0);
                }
                else MysUI.RoleChip(c, role, holder != null ? (holder.connected ? holder.name + " checks" : holder.name + " is away") : "needs someone", bx, 470, 480);
                bx += 520;
            }
            ArcUI.Txt(c, note, 26, ArcUI.Bold, MysUI.Ink, TextAnchor.MiddleCenter, 60, 580, 1640, 90);
        }

        static void CloseUp(MysScreen s, MysCase cs)
        {
            s.Clear();
            var c = MysUI.Frame(s, "Recovery · " + cs.recoverPlaceName, "Inside crate " + cs.AnswerCrate, SidUI.Hex("#4F8FA0"));
            var straw = ArcUI.Panel(c, SidUI.Hex("#E8C66A"), 560, 20, 1180, 660, SidUI.RoundLg, "Straw");
            var rnd = new System.Random(5);
            for (int i = 0; i < 60; i++)
            {
                var p = ArcUI.Panel(straw.transform, i % 2 == 0 ? SidUI.Hex("#D9B24F") : SidUI.Hex("#F3D98A"), (float)rnd.NextDouble() * 1100, (float)rnd.NextDouble() * 620, 90, 8, SidUI.Pill, "Straw bit");
                p.rectTransform.localEulerAngles = new Vector3(0, 0, (float)rnd.NextDouble() * 180);
            }
            MysUI.Polaroid(c, SidMysteryArt.Engraving(cs.engravings[cs.rightEngraving], SidMysteryArt.BrassDark), "Exhibition photo: the lid", 40, 60, 440, 480, -3, SidMysteryArt.Brass);
            ArcUI.Txt(c, "Which mark on the lid matches the photo?", 28, ArcUI.Display, MysUI.Ink, TextAnchor.MiddleCenter, 0, 600, 560, 80);
            var lid = ArcUI.Img(straw.transform, SidMysteryArt.Lid(), Color.white, 270, 30, 640, 640);
            ArcFx.Pop(lid, 0.5f);
            int n = cs.engravings.Length;
            for (int i = 0; i < n; i++)
            {
                int k = i;
                float cx = 320 + (i - (n - 1) / 2f) * Mathf.Min(200, 560f / Mathf.Max(1, n)), cy = 330;      // a row across the lid, 30 px apart
                var b = ArcUI.Btn(lid.transform, null, null, ArcUI.Look.Gold, cx - 85, cy - 85, 170, 170, 20, null, null, false);
                var face = b.transform.Find("Face"); UnityEngine.Object.Destroy(face.Find("HStack").gameObject);
                face.GetComponent<Image>().color = SidMysteryArt.BrassLight;
                ArcUI.Img(face, SidMysteryArt.Engraving(cs.engravings[i], SidMysteryArt.BrassDark), Color.white, 25, 20, 120, 120);
                b.onClick.AddListener(() =>
                {
                    if (k != cs.rightEngraving) { SidAudio.Play("ui_error", 0.4f, true); ArcFx.Shake(b, 0.35f); SidHUD.I?.Toast("Not that one: compare it with the exhibition photo.", SidUI.Coral, 3); return; }
                    SidMystery.Request(MysOp.Wave, k);
                    MysUI.Sparkle(lid.transform, cx, cy, 16);
                });
            }
        }

        static void Recovered(MysScreen s, MysCase cs)
        {
            if (s.Stage.Find("Recovered")) return;
            s.Clear();
            var c = MysUI.Frame(s, "Recovery · " + cs.recoverPlaceName, "Recovered!", SidUI.Hex("#4F8FA0"));
            c.name = "Recovered";
            var card = ArcUI.CardPanel(c, 80, 30, 640, 520, SidUI.Hex("#FFFDF4"), true, "Item card");
            MysUI.Kicker(card.transform, "Recovered item · shared by the team", 40, 30, 560, MysUI.Good);
            ArcUI.Img(card.transform, SidMysteryArt.Compass(true), Color.white, 170, 80, 300, 300);
            ArcUI.Fit(ArcUI.Txt(card.transform, "The " + cs.item, 40, ArcUI.Display, MysUI.Ink, TextAnchor.MiddleCenter, 20, 390, 600, 60), 18);
            ArcUI.Txt(card.transform, "Safe, sound and ticking north.", 24, ArcUI.Body, MysUI.InkSoft, TextAnchor.MiddleCenter, 20, 450, 600, 40);
            ArcFx.Pop(card, 0.45f);
            MysUI.Speech(c, 760, 120, 1000, 300, SidMysteryArt.PortraitOf(cs.attendantModel), cs.attendant, SidUI.Hex("#4F8FA0"), new List<string> { cs.attendantExplain }, "Back to Maria!", () => s.Close(), 0);
            ArcUI.Confetti(s.Stage, 30);
        }

        // ================================================================================================ the finale
        public static void Finale(bool first, int coins)
        {
            var cs = SidMystery.Case; var t = SidMystery.Team; if (cs == null) return;
            var s = MysScreen.Open("finale", null, true);
            var c = MysUI.Frame(s, "Case " + cs.number + " · closed", "A packing mistake, not a theft");
            ArcUI.Cover(c, SidMysteryArt.LibraryScene(), 0, 0, 1760, 470);
            var dc = ArcUI.Box(c, "Display", 1250, 120, 340, 340);
            ArcUI.Panel(dc, SidUI.Hex("#6B4630"), 80, 170, 180, 170, SidUI.Round, "Plinth");
            ArcUI.Panel(dc, SidUI.Hex("#8E2F3A"), 100, 150, 140, 24, SidUI.Round, "Cushion");
            var cmp = ArcUI.Img(dc, SidMysteryArt.Compass(true), Color.white, 110, 50, 120, 120);
            ArcFx.Pop(cmp, 0.5f, 0.6f);
            ArcUI.Panel(dc, ArcUI.A(Color.white, 0.25f), 70, 20, 200, 150, SidUI.Round, "Glass");
            SidMystery.I?.StartCoroutine(MysScreens.After(1.1f, () => { if (s.Alive) MysUI.Sparkle(dc, 170, 110, 16); }));
            var lines = (cs.finale != null && cs.finale.Length > 0 ? cs.finale : new[] { "Very good work." }).ToList();
            MysUI.Speech(c, 0, 490, 1760, 210, SidMysteryArt.Maria, "Maria", MysUI.Teal, lines, "Our reward?", () => Badge(s, cs, t, first, coins));
        }

        static void Badge(MysScreen s, MysCase cs, MysTeam t, bool first, int coins)
        {
            s.Clear();
            var c = MysUI.Frame(s, "Case " + cs.number + " · solved", "Case solved!");
            var ring = ArcUI.Panel(c, SidUI.Hex("#D99A1E"), 640, 20, 480, 480, SidUI.Circle, "Badge");
            var face = ArcUI.Panel(ring.transform, SidUI.Hex("#FFC94A"), 30, 30, 420, 420, SidUI.Circle, "Face");
            ArcUI.Img(face.transform, SidMysteryArt.Compass(false), Color.white, 90, 40, 240, 240);
            ArcUI.Fit(ArcUI.Txt(face.transform, cs.badge ?? "Harbour Helpers", 40, ArcUI.Display, SidUI.Hex("#5A3A0A"), TextAnchor.MiddleCenter, 30, 290, 360, 60), 18);
            ArcUI.Txt(face.transform, "SIDNEY HARBOUR MYSTERY CLUB", 18, ArcUI.Heavy, SidUI.Hex("#8E6420"), TextAnchor.MiddleCenter, 30, 350, 360, 30);
            ArcFx.Pop(ring, 0.5f); ArcFx.Pulse(ring, 0.02f, 2f);
            ArcUI.Confetti(s.Stage, 60);
            SidAudio.Play("success", 0.8f, true);
            var names = t != null ? string.Join(", ", t.members.Select(m => m.name)) : "";
            ArcUI.Txt(c, (cs.badgeNote ?? "Every investigator earns the badge.") + (string.IsNullOrEmpty(names) ? "" : "\nAwarded to " + names + "."), 24, ArcUI.Body, MysUI.InkSoft, TextAnchor.UpperCenter, 160, 520, 1440, 70);
            ArcUI.Badge(c, "star", first ? "+" + coins + " coins" : "Practice run: the coins come with a case's first solve", first ? 760 : 520, 470, first ? 240 : 720, 50).transform.parent.SetAsLastSibling();
            if (first) SidAudio.Play("coin", 0.7f, true);
            bool lead = t != null && (t.leader == SidMystery.MyKey || !t.members.Any(m => m.key == t.leader && m.connected));
            var again = ArcUI.Btn(c, "Replay", () => { SidMystery.Request(MysOp.Replay); s.Close(); SidMystery.UseBoard(); }, ArcUI.Look.Cream, 220, 610, 400, 80, 28, "restart");
            ArcUI.Enable(again, lead);
            bool more = SidMysteryCases.All.Count > 1;
            ArcUI.Btn(c, "Next mystery", () =>
            {
                if (!more) { SidHUD.I?.Toast(cs.nextTeaser ?? "A new case is on its way to the club board. Check back soon!", SidUI.Sea, 5); return; }
                SidMystery.Request(MysOp.Replay); s.Close(); SidMystery.UseBoard();
            }, ArcUI.Look.Gold, 680, 610, 400, 80, 28, "right");
            ArcUI.Btn(c, "Return to town", () => { SidMystery.Request(MysOp.Leave); s.Close(); }, ArcUI.Look.Sage, 1140, 610, 400, 80, 28, "home");
        }
    }
}
