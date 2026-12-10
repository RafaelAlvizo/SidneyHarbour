using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace SidneyHarbor.Game
{
    /// <summary>Solving together: the case board (each investigator pins their clue, the team points at a place and
    /// everyone agrees), the harbour attendant and the crates (each role checks its own detail on the crate the team
    /// chose, then finds the compass by the wave on its lid), and the finale with Maria and the badge.</summary>
    public static class MysBoard
    {
        const float W = MysScreen.W, H = MysScreen.H, RX = 730, RW = 1080;
        static readonly Color StringRed = SidUI.Hex("#C8544B");

        // ================================================================================================ the case board
        public static void CaseBoard()
        {
            var cs = SidMystery.Case; if (cs == null || SidMystery.Team == null) return;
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
                    var st = s.Stage.Find("Content"); if (st) ArcFx.Shake(st, 0.3f);
                }
            }
            SidMystery.Changed += redraw;
            SidMystery.Noted += noted;
            draw();
        }

        static void DrawBoard(MysScreen s, MysCase cs, MysTeam t, string mariaLine)
        {
            s.Clear();
            var root = MysUI.Scene(s, "cork", 2);
            // the three clues: pinned on the board, or waiting in their investigator's hand
            float x = 40; int n = 0;
            foreach (var role in MysRoles.Order)
            {
                var lead = cs.Lead(role);
                bool pinned = MysRoles.Has(t.pins, role);
                var holder = t.Holder(role);
                Sprite pic = role == MysRole.Observer ? SidMysteryArt.Bird(cs.birds[cs.rightBird]) : null;
                if (pinned) MysUI.Rope(root, new Vector2(x + 190, 330), new Vector2(630 + (n - 1) * 60, 426), StringRed, 5);
                var card = MysUI.Evidence(root, role, lead.evidence, lead.evidenceNote, x, 150, 380, 180, pic);
                if (pinned)
                {
                    card.rectTransform.localEulerAngles = new Vector3(0, 0, n == 1 ? 1.5f : n == 0 ? -2 : 2);
                    ArcUI.Emoji(card.transform, "round_pushpin", 190, 2, 56);
                }
                else
                {
                    card.gameObject.AddComponent<CanvasGroup>().alpha = 0.7f;
                    if (SidMystery.Has(role))
                    {
                        var b = ArcUI.Btn(root, "Pin my clue", () => SidMystery.Request(MysOp.Pin, (int)role), ArcUI.Look.Gold, x + 40, 340, 300, 64, 26, null, "pushpin");
                        ArcFx.Pulse(b, 0.03f, 3f);
                    }
                    else
                    {
                        var wait = ArcUI.Panel(root, ArcUI.A(Color.black, 0.35f), x + 20, 344, 340, 50, SidUI.Pill, "Waiting");
                        ArcUI.Fit(ArcUI.Txt(wait.transform, holder != null ? (holder.connected ? "Waiting for " + holder.name : holder.name + " is away") : "Needs someone to take this lead", 21, ArcUI.Bold, Color.white, TextAnchor.MiddleCenter, 14, 0, 312, 50), 12);
                    }
                }
                x += 400; n++;
            }
            bool canPick = t.pins == MysRoles.All;
            // the one thing to do now: 1 pin the clues, 2 point at a place, 3 everyone agrees
            var self = SidMystery.Me; bool iAgree = self != null && self.agree;
            bool myPin = MysRoles.Order.Any(r => SidMystery.Has(r) && !MysRoles.Has(t.pins, r));
            var slow = (canPick ? t.members.Where(m => m.key != SidMystery.MyKey && m.connected && !m.agree)
                                : t.members.Where(m => m.key != SidMystery.MyKey && MysRoles.Order.Any(r => MysRoles.Has(m.roles, r) && !MysRoles.Has(t.pins, r)))).Select(m => m.name).ToList();
            int step = !canPick ? 0 : t.pick < 0 ? 1 : 2;
            string ask = step == 0 ? (myPin ? "Pin your clue on the board!" : slow.Count > 0 ? "Waiting for " + string.Join(" and ", slow) + " to pin a clue…" : "Pin all three clues.")
                : step == 1 ? "Which place fits <color=#D9534F>all three</color> clues?"
                : !iAgree ? "Is it " + cs.cells[t.pick].placeName + "? Agree, or point at another."
                : slow.Count > 0 ? "Waiting for " + string.Join(" and ", slow) + " to agree…" : "Everyone agrees!";
            var banner = MysUI.Pill(root, 40, 420, 1180, 64, MysUI.Cream, MysUI.Tan, "Question");
            for (int i = 0; i < 3; i++)
            {
                var dot = ArcUI.Panel(banner.transform, i < step ? MysUI.Good : i == step ? MysUI.Gold : SidUI.Hex("#E6D8BF"), 14 + i * 50, 10, 44, 44, SidUI.Circle, "Step " + (i + 1));
                if (i < step) ArcUI.Icon(dot.transform, "check", Color.white, 22, 22, 24);
                else ArcUI.Txt(dot.transform, (i + 1).ToString(), 26, ArcUI.Display, i == step ? SidUI.Hex("#5A3A0A") : MysUI.InkSoft, TextAnchor.MiddleCenter, 0, 0, 44, 44);
                if (i == step) ArcFx.Pulse(dot, 0.06f, 3f);
            }
            ArcUI.Fit(ArcUI.Txt(banner.transform, ask, 32, ArcUI.Display, MysUI.Navy, TextAnchor.MiddleCenter, 176, 0, 1180 - 200, 62), 18);
            // the dispatch grid
            const float GX = 40, GY = 500, HX = 130, HY = 46, CW = 519, CH = 92, GAP = 10;
            int ansCol = cs.answer % 2, ansRow = cs.answer / 2;
            bool grid = MysRoles.Has(t.pins, MysRole.Analyst);
            ArcUI.Shadow(root, GX, GY, 1180, 240, 0.25f, 14);
            var paper = ArcUI.Panel(root, SidUI.Hex("#FFFDF4"), GX, GY, 1180, 240, SidUI.RoundLg, "Grid");
            var g = paper.transform;
            // Maria's hints light the row, then the column (only after a wrong answer: finding them is the puzzle)
            if (canPick && t.tries >= 1) { var hl = ArcUI.Panel(g, ArcUI.A(MysRoles.Tint(MysRole.Interviewer), 0.22f), 4, HY + ansRow * (CH + GAP) - 4, 1172, CH + 8, SidUI.RoundLg, "Time row"); ArcFx.Pulse(hl, 0.01f, 3f); }
            if (canPick && t.tries >= 2) ArcUI.Panel(g, ArcUI.A(MysRoles.Tint(MysRole.Observer), 0.22f), HX + ansCol * (CW + GAP) - 4, 4, CW + 8, 232, SidUI.RoundLg, "Bird column");
            for (int col = 0; col < 2; col++)
            {
                ArcUI.Img(g, SidMysteryArt.Bird(cs.cols[col]), Color.white, HX + col * (CW + GAP) + 150, 4, 60, 40);
                ArcUI.Txt(g, SidMysteryArt.BirdName(cs.cols[col]), 26, ArcUI.Display, MysUI.Navy, TextAnchor.MiddleLeft, HX + col * (CW + GAP) + 220, 2, 200, 44);
            }
            for (int row = 0; row < 2; row++)
                ArcUI.Txt(g, cs.times[row], 32, ArcUI.Display, SidMysteryArt.Red, TextAnchor.MiddleCenter, 0, HY + row * (CH + GAP), HX, CH);
            for (int i = 0; i < 4; i++)
            {
                int row = i / 2, col = i % 2, k = i;
                bool picked = t.pick == i;
                var edge = ArcUI.Panel(g, picked ? StringRed : MysUI.Line, HX + col * (CW + GAP), HY + row * (CH + GAP), CW, CH, SidUI.RoundLg, "Cell " + i);
                var cell = ArcUI.Panel(edge.transform, picked ? SidUI.Hex("#FFF1C9") : Color.white, picked ? 5 : 2, picked ? 5 : 2, CW - (picked ? 10 : 4), CH - (picked ? 10 : 4), SidUI.RoundLg, "Face");
                if (grid)
                {
                    ArcUI.Fit(ArcUI.Txt(cell.transform, cs.cells[i].placeName, 28, ArcUI.Display, MysUI.Ink, TextAnchor.MiddleLeft, 24, 0, CW - 240, CH - 6), 16);
                    ArcUI.Badge(cell.transform, "gift", "Crate " + cs.cells[i].crate, CW - 200, (CH - 46) / 2 - 2, 160, 46);
                }
                else ArcUI.Txt(cell.transform, "?", 50, ArcUI.Display, SidUI.Hex("#D9CBB5"), TextAnchor.MiddleCenter, 0, 0, CW, CH);
                if (picked) { var p = ArcUI.Emoji(edge.transform, "round_pushpin", CW - 22, 14, 56); ArcFx.Bob(p, 4, 1.5f); }
                if (canPick) { var hit = ArcUI.Hit(edge.transform, () => SidMystery.Request(MysOp.Pick, k), 0, 0, CW, CH, "Pick"); hit.gameObject.AddComponent<SidHover>(); }
            }
            // the team
            var team = MysUI.Panel(root, 1250, 150, 560, 590, "Your Team", "party");
            float y = 50;
            foreach (var m in t.members)
            {
                var row = ArcUI.Panel(team, m.agree ? SidUI.Hex("#E4F5EC") : SidUI.Hex("#F6EBD8"), 30, y, 500, 64, SidUI.Pill, "Member");
                MysUI.Avatar(row.transform, m, m.agree ? MysUI.Good : MysUI.Tan, 34, 32, 52);
                ArcUI.Fit(ArcUI.Txt(row.transform, m.name + (m.key == SidMystery.MyKey ? " (you)" : "") + (m.connected ? "" : " · away"), 24, ArcUI.Heavy, MysUI.Ink, TextAnchor.MiddleLeft, 72, 0, 250, 64), 12);
                ArcUI.Txt(row.transform, m.agree ? "Agrees" : t.pick < 0 ? "" : "Thinking…", 21, ArcUI.Bold, m.agree ? MysUI.Good : MysUI.InkSoft, TextAnchor.MiddleRight, 300, 0, m.agree ? 140 : 180, 64);
                if (m.agree) { var c = ArcUI.Panel(row.transform, MysUI.Good, 452, 14, 36, 36, SidUI.Circle, "Tick"); ArcUI.Icon(c.transform, "check", Color.white, 18, 18, 22); }
                y += 74;
            }
            // what the team points at (the banner says what to do about it)
            var pickBox = ArcUI.Panel(team, t.pick < 0 ? SidUI.Hex("#F6EBD8") : SidUI.Hex("#FFF1C9"), 30, 310, 500, 130, SidUI.RoundLg, "Pick");
            ArcUI.Txt(pickBox.transform, t.pick < 0 ? "No place picked yet" : "THE TEAM'S PICK", t.pick < 0 ? 24 : 19, ArcUI.Heavy, MysUI.InkSoft, TextAnchor.MiddleCenter, 0, t.pick < 0 ? 0 : 14, 500, t.pick < 0 ? 130 : 30);
            if (t.pick >= 0)
            {
                ArcUI.Emoji(pickBox.transform, "round_pushpin", 46, 80, 46);
                ArcUI.Fit(ArcUI.Txt(pickBox.transform, cs.cells[t.pick].placeName, 34, ArcUI.Display, MysUI.Navy, TextAnchor.MiddleCenter, 74, 48, 400, 64), 18);
            }
            bool agreed = iAgree;
            var agree = ArcUI.Btn(team, agreed ? "Wait, let's rethink" : "I agree!", () => SidMystery.Request(MysOp.Agree, agreed ? 0 : 1), agreed ? ArcUI.Look.Cream : ArcUI.Look.Sage, 40, 470, 480, 88, 32, agreed ? "undo" : "check");
            ArcUI.Enable(agree, t.pick >= 0);
            if (t.pick >= 0 && !agreed) ArcFx.Pulse(agree, 0.02f, 3f);
            var hint = MysUI.Hint(root, mariaLine);
            if (shownLine == mariaLine && hint.TryGetComponent<MysTyper>(out var ty)) ty.Finish();       // already said: no retyping on every update
            shownLine = mariaLine;

            MysAuto.Step = () =>
            {
                var tm = SidMystery.Team; if (tm == null || !s.Alive) return;
                foreach (var role in MysRoles.Order) if (SidMystery.Has(role) && !MysRoles.Has(tm.pins, role)) { SidMystery.Request(MysOp.Pin, (int)role); return; }
                if (tm.pins != MysRoles.All) return;
                if (tm.pick != cs.answer) { SidMystery.Request(MysOp.Pick, cs.answer); return; }
                if (!(SidMystery.Me?.agree ?? false)) SidMystery.Request(MysOp.Agree, 1);
            };
        }
        static string shownLine;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { shownLine = null; }

        static void Solved(MysScreen s, MysCase cs)
        {
            s.Clear();
            shownLine = null;
            var root = MysUI.Scene(s, "cork", 2);
            var ans = cs.cells[cs.answer];
            var p = MysUI.Panel(root, RX, 150, RW, 560, "Solved on the Board!", "sparkles");
            // the three facts, each on its string to the answer
            var facts = new (MysRole role, string text, Sprite pic, string emoji)[]
            {
                (MysRole.Observer, SidMysteryArt.BirdName(cs.AnswerBird), SidMysteryArt.Bird(cs.AnswerBird), null),
                (MysRole.Interviewer, cs.AnswerTime, null, "stopwatch"),
                (MysRole.Analyst, "Dispatch grid", null, "puzzle"),
            };
            for (int i = 0; i < facts.Length; i++)
            {
                float fx = 40 + i * 340;
                MysUI.Rope(p, new Vector2(fx + 160, 150), new Vector2(RW / 2 + (i - 1) * 90, 290), StringRed, 5);
                var chip = ArcUI.Panel(p, MysRoles.Tint(facts[i].role), fx, 56, 320, 100, SidUI.RoundLg, "Fact");
                var face = ArcUI.Panel(chip.transform, Color.white, 4, 4, 312, 92, SidUI.RoundLg, "Face");
                if (facts[i].pic) ArcUI.Img(face.transform, facts[i].pic, Color.white, 14, 10, 90, 72); else ArcUI.Emoji(face.transform, facts[i].emoji, 58, 46, 62);
                ArcUI.Fit(ArcUI.Txt(face.transform, facts[i].text, 32, ArcUI.Display, MysUI.Navy, TextAnchor.MiddleLeft, 112, 0, 190, 92), 16);
                ArcUI.Emoji(chip.transform, "round_pushpin", 160, 0, 48);
                ArcFx.Pop(chip, 0.3f, i * 0.15f);
            }
            var card = ArcUI.Panel(p, StringRed, 110, 280, RW - 220, 220, SidUI.RoundLg, "Answer");
            var cface = ArcUI.Panel(card.transform, SidUI.Hex("#FFF6D8"), 6, 6, RW - 232, 208, SidUI.RoundLg, "Face");
            ArcUI.Fit(ArcUI.Txt(cface.transform, ans.placeName, 54, ArcUI.Display, MysUI.Navy, TextAnchor.MiddleCenter, 30, 24, RW - 292, 90), 26);
            ArcUI.Badge(cface.transform, "gift", "Crate " + ans.crate, (RW - 232) / 2 - 100, 130, 200, 56);
            ArcFx.Pop(card, 0.4f, 0.5f);
            var stamp = ArcUI.Panel(p, MysUI.Good, RW - 300, 236, 250, 84, SidUI.RoundLg, "Stamp");
            ArcUI.Txt(stamp.transform, "LOOK HERE!", 34, ArcUI.Display, Color.white, TextAnchor.MiddleCenter, 0, 0, 250, 84);
            stamp.rectTransform.localEulerAngles = new Vector3(0, 0, -10);
            ArcFx.Pop(stamp, 0.35f, 0.9f);
            ArcUI.Confetti(s.Stage, 40);
            var lines = (cs.solved != null && cs.solved.Length > 0 ? cs.solved : new[] { "That's where we look." }).ToList();
            MysUI.Maria(s, root, lines, "To " + cs.recoverPlaceName + "!", () => s.Close());
        }

        // ================================================================================================ the wharf
        public static void Attendant()
        {
            var cs = SidMystery.Case; if (cs == null) return;
            var s = MysScreen.Open("attendant");
            var root = MysUI.Scene(s, "wharf", 3);
            var ans = cs.cells[cs.answer];
            var p = MysUI.Panel(root, RX, 170, RW, 330, "Your Verified Dispatch Record", "note");
            var facts = new (string text, Sprite pic, string emoji)[] { (cs.AnswerTime, null, "stopwatch"), (SidMysteryArt.BirdName(cs.AnswerBird), SidMysteryArt.Bird(cs.AnswerBird), null), ("Crate " + ans.crate, null, "gift") };
            for (int i = 0; i < facts.Length; i++)
            {
                var chip = ArcUI.Panel(p, Color.white, 40 + i * 340, 60, 320, 110, SidUI.RoundLg, "Fact");
                var o = chip.gameObject.AddComponent<Outline>(); o.effectColor = MysUI.Tan; o.effectDistance = new Vector2(2, -2);
                if (facts[i].pic) ArcUI.Img(chip.transform, facts[i].pic, Color.white, 16, 16, 96, 78); else ArcUI.Emoji(chip.transform, facts[i].emoji, 62, 55, 68);
                ArcUI.Fit(ArcUI.Txt(chip.transform, facts[i].text, 34, ArcUI.Display, MysUI.Navy, TextAnchor.MiddleLeft, 122, 0, 186, 110), 16);
                ArcFx.Pop(chip, 0.3f, i * 0.12f);
            }
            ArcUI.Fit(ArcUI.Txt(p, ans.placeName, 40, ArcUI.Display, MysUI.Navy, TextAnchor.MiddleCenter, 40, 200, RW - 80, 60), 20);
            ArcUI.Txt(p, "Checked by the whole team", 22, ArcUI.Bold, MysUI.Good, TextAnchor.MiddleCenter, 40, 262, RW - 80, 36);
            MysUI.Person(s, root, SidMysteryArt.PortraitOf(cs.attendantModel), cs.attendant, SidUI.Hex("#3F7F92"), new List<string> { cs.attendantLine }, "Check the crates", () => { s.Close(); Crates(); }, null, 0);
        }

        public static void Crates()
        {
            var cs = SidMystery.Case; if (cs == null || SidMystery.Team == null) return;
            var s = MysScreen.Open("crates", null, true);
            string note = "Pick a crate together, then check your own clue on it.";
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
            var root = MysUI.Scene(s, "wharf", 3);
            // the one thing to do now
            bool myChecks = MysRoles.Order.Any(r => SidMystery.Has(r) && !MysRoles.Has(t.checks, r));
            var slow = t.members.Where(m => m.key != SidMystery.MyKey && MysRoles.Order.Any(r => MysRoles.Has(m.roles, r) && !MysRoles.Has(t.checks, r))).Select(m => m.name).ToList();
            bool chosen = t.crate >= 0 && t.crate < cs.crates.Length;
            MysUI.Tab(root, W / 2, 150, !chosen ? "Which crate matches your clues? Pick one together!"
                : myChecks ? "Crate No. " + cs.crates[t.crate].number + ": does it match your clue?"
                : slow.Count > 0 ? "Waiting for " + string.Join(" and ", slow) + " to check…" : "The Storeroom Crates", "gift");
            int n = Mathf.Min(cs.crates.Length, 4);
            float slot = (W - 80) / n;
            for (int i = 0; i < n; i++)
            {
                var cr = cs.crates[i]; int k = i;
                bool sel = t.crate == i;
                float cx = 40 + slot * (i + 0.5f);
                if (sel) { var glow = ArcUI.Img(root, SidArcadeArt.Glow(), ArcUI.A(MysUI.Gold, 0.9f), cx - 260, 150, 520, 440); ArcFx.Pulse(glow, 0.04f, 3f); }
                var pic = ArcUI.Img(root, SidMysteryArt.Crate(false), Color.white, cx - 205, 196, 410, 359);
                pic.name = "Crate " + cr.number;
                if (sel) { var a = ArcUI.Icon(root, "down", MysUI.Gold, cx, 178, 60); ArcFx.Bob(a, 8, 2f); ArcFx.Pulse(pic, 0.02f, 3f); }
                // the crate's label plate (of the picture: x 24.5-75.5 %, y 44-68.5 %): the bird of its packing label, its
                // time stamp, its number
                var plate = ArcUI.Box(pic.transform, "Label", 410 * 0.245f, 359 * 0.44f, 410 * 0.51f, 359 * 0.245f);
                ArcUI.Img(plate, SidMysteryArt.Bird(cr.bird), Color.white, 4, 2, 76, 54);
                ArcUI.Fit(ArcUI.Txt(plate, SidMysteryArt.BirdName(cr.bird), 17, ArcUI.Heavy, SidMysteryArt.Navy, TextAnchor.MiddleCenter, 0, 58, 86, 26), 10);
                var stamp = ArcUI.Panel(plate, ArcUI.A(SidMysteryArt.Red, 0.14f), 94, 4, 108, 44, SidUI.Round, "Stamp");
                ArcUI.Txt(stamp.transform, cr.time, 29, ArcUI.Display, SidMysteryArt.Red, TextAnchor.MiddleCenter, 0, 0, 108, 44);
                stamp.rectTransform.localEulerAngles = new Vector3(0, 0, -4);
                ArcUI.Txt(plate, "No. " + cr.number, 25, ArcUI.Display, MysUI.Navy, TextAnchor.MiddleCenter, 92, 50, 112, 36);
                var hit = ArcUI.Hit(root, () => SidMystery.Request(MysOp.Crate, k), cx - 210, 180, 420, 390, "Pick crate " + i); hit.gameObject.AddComponent<SidHover>();
            }
            // the three checks
            float bx = 40, bw = (W - 80 - 40) / 3f;
            foreach (var role in MysRoles.Order)
            {
                bool done = MysRoles.Has(t.checks, role); bool mine = SidMystery.Has(role);
                // each check asks about the clue its investigator found
                string bird = SidMysteryArt.BirdName(cs.AnswerBird); if (bird.Length > 1) bird = bird.Substring(0, 1).ToUpperInvariant() + bird.Substring(1).ToLowerInvariant();
                string what = role == MysRole.Observer ? "Is it a " + bird + "?" : role == MysRole.Interviewer ? "Is it stamped " + cs.AnswerTime + "?" : "Is it No. " + cs.AnswerCrate + "?";
                var holder = t.Holder(role);
                if (done) MysUI.RoleChip(root, role, "confirmed", bx, 608, bw, true);
                else if (mine)
                {
                    var b = ArcUI.Btn(root, what + "  Check!", () => SidMystery.Request(MysOp.Check, (int)role), ArcUI.Look.Gold, bx, 600, bw, 74, 26, null, MysRoles.Emoji(role));
                    ArcUI.Enable(b, t.crate >= 0);
                    if (t.crate >= 0) ArcFx.Pulse(b, 0.02f, 3f);
                }
                else MysUI.RoleChip(root, role, holder != null ? (holder.connected ? holder.name + " checks" : holder.name + " is away") : "needs someone", bx, 608, bw);
                bx += bw + 20;
            }
            var hint = MysUI.Hint(root, note);
            if (hint.TryGetComponent<MysTyper>(out var ty)) ty.Finish();
            MysAuto.Step = () =>
            {
                var tm = SidMystery.Team; if (tm == null || !s.Alive) return;
                if (tm.crate != cs.RightCrate) { SidMystery.Request(MysOp.Crate, cs.RightCrate); return; }
                foreach (var role in MysRoles.Order) if (SidMystery.Has(role) && !MysRoles.Has(tm.checks, role)) { SidMystery.Request(MysOp.Check, (int)role); return; }
            };
        }

        /// <summary>The crate is open: three little brass things lie in the straw.  The compass is the one with the wave
        /// of the exhibition photo on its lid.</summary>
        static void CloseUp(MysScreen s, MysCase cs)
        {
            s.Clear();
            var root = MysUI.Scene(s, "wharf", 3);
            MysUI.Polaroid(root, SidMysteryArt.Compass(false), "Exhibition photo", 60, 170, 400, 460, -3, SidUI.Hex("#33466B"));
            var p = MysUI.Panel(root, 500, 150, 1310, 590, "Inside Crate " + cs.AnswerCrate, "gift");
            var open = ArcUI.Img(p, SidMysteryArt.Crate(true), Color.white, 30, 90, 430, 430);
            ArcFx.Pop(open, 0.45f);
            ArcUI.Txt(p, "Which one is the " + cs.item + "?", 36, ArcUI.Display, MysUI.Navy, TextAnchor.MiddleCenter, 470, 60, 810, 90);
            int n = cs.engravings.Length; Button right = null;
            for (int i = 0; i < n; i++)
            {
                int k = i;
                float cx = 875 + (i - (n - 1) / 2f) * 268, cy = 340;
                var b = ArcUI.Hit(p, null, cx - 120, cy - 120, 240, 240, "Lid " + cs.engravings[i]);
                b.gameObject.AddComponent<SidHover>();
                ArcUI.Shadow(b.transform, 20, 30, 200, 200, 0.3f, 14);
                var lid = ArcUI.Img(b.transform, SidMysteryArt.Lid(), Color.white, 0, 0, 240, 240);
                ArcUI.Img(lid.transform, SidMysteryArt.Engraving(cs.engravings[i], SidMysteryArt.BrassDark), Color.white, 60, 56, 120, 120);
                ArcFx.Pop(b, 0.35f, 0.3f + i * 0.12f); ArcFx.Bob(lid, 3, 0.9f + i * 0.13f);
                if (k == cs.rightEngraving) right = b;
                b.onClick.AddListener(() =>
                {
                    if (k != cs.rightEngraving) { SidAudio.Play("ui_error", 0.4f, true); ArcFx.Shake(b, 0.35f); SidHUD.I?.Toast("Not that one: compare it with the exhibition photo.", SidUI.Coral, 3); return; }
                    SidMystery.Request(MysOp.Wave, k);
                    MysUI.Sparkle(p, cx, cy, 18);
                    SidAudio.Play("chime_soft", 0.6f, true);
                });
            }
            ArcUI.Txt(p, "Find the lid that matches the exhibition photo.", 24, ArcUI.Body, MysUI.InkSoft, TextAnchor.MiddleCenter, 470, 490, 810, 40);
            SidAudio.Play("pop", 0.6f, true);
            MysAuto.Step = () => { if (s.Alive && right) right.onClick.Invoke(); };
        }

        static void Recovered(MysScreen s, MysCase cs)
        {
            if (s.Stage.Find("Content/Recovered")) return;
            s.Clear();
            var root = MysUI.Scene(s, "wharf", 4);
            ArcUI.Box(root, "Recovered", 0, 0, 1, 1);
            var p = MysUI.Panel(root, RX, 150, RW, 560, "Recovered!", "sparkles", null, MysUI.Good);
            var glow = ArcUI.Img(p, SidArcadeArt.Glow(), ArcUI.A(MysUI.Gold, 0.7f), RW / 2 - 300, 10, 600, 460); ArcFx.Pulse(glow, 0.06f, 2f);
            var pic = ArcUI.Img(p, SidMysteryArt.Compass(true), Color.white, RW / 2 - 190, 50, 380, 380);
            ArcFx.Pop(pic, 0.5f); ArcFx.Bob(pic, 5, 0.7f);
            ArcUI.Fit(ArcUI.Txt(p, "The " + cs.item, 42, ArcUI.Display, MysUI.Navy, TextAnchor.MiddleCenter, 30, 436, RW - 60, 60), 20);
            ArcUI.Txt(p, "Safe, sound and pointing north.", 25, ArcUI.Body, MysUI.Ink, TextAnchor.MiddleCenter, 30, 496, RW - 60, 40);
            MysAnim.Later(root, 0.5f, () => MysUI.Sparkle(p, RW / 2, 240, 20));
            ArcUI.Confetti(s.Stage, 30);
            MysUI.Person(s, root, SidMysteryArt.PortraitOf(cs.attendantModel), cs.attendant, SidUI.Hex("#3F7F92"), new List<string> { cs.attendantExplain }, "Back to Maria!", () => s.Close(), null, 0);
        }

        // ================================================================================================ the finale
        public static void Finale(bool first, int coins)
        {
            var cs = SidMystery.Case; var t = SidMystery.Team; if (cs == null) return;
            var s = MysScreen.Open("finale", null, true);
            var root = MysUI.Scene(s, "library", 4);
            var p = MysUI.Panel(root, RX, 150, RW, 560, "Back Where It Belongs", "sparkles", SidUI.Hex("#F3E4CC"));
            // the display case, with the compass on its cushion at last
            var full = SidMysteryArt.DisplayCase(true);
            if (full)
            {
                // the modelled case on the left (empty, then the compass fades in), the case's three facts on the right
                const float CX = 250;
                var glow = ArcUI.Img(p, SidArcadeArt.Glow(), ArcUI.A(MysUI.Gold, 0.8f), CX - 290, 0, 580, 420); ArcFx.Pulse(glow, 0.06f, 2f);
                ArcUI.Shadow(p, CX - 150, 490, 300, 44, 0.3f, 30);
                var empty = SidMysteryArt.DisplayCase(false);
                if (empty) ArcUI.Img(p, empty, Color.white, CX - 191, 36, 382, 510);
                var home = ArcUI.Img(p, full, ArcUI.A(Color.white, 0), CX - 191, 36, 382, 510);
                MysAnim.Run(home, 0.6f, k => home.color = ArcUI.A(Color.white, MysAnim.Ease(k)), () => { MysUI.Sparkle(p, CX, 190, 18); SidAudio.Play("chime_soft", 0.7f, true); }, 0.5f);
                float tx = 500, tw = RW - tx - 50;
                MysUI.Kicker(p, "CASE " + cs.number + " · CLOSED", tx, 70, tw, MysUI.Good);
                ArcUI.Fit(ArcUI.Txt(p, "The " + cs.item + " is home!", 46, ArcUI.Display, MysUI.Navy, TextAnchor.UpperLeft, tx, 100, tw, 120), 26);
                ArcUI.Txt(p, "How your team found it:", 23, ArcUI.Bold, MysUI.InkSoft, TextAnchor.MiddleLeft, tx, 226, tw, 34);
                var cell = cs.cells != null && cs.answer >= 0 && cs.answer < cs.cells.Length ? cs.cells[cs.answer] : null;
                var facts = new[]
                {
                    (MysRole.Observer, cs.observer != null ? cs.observer.evidence : "The packing label"),
                    (MysRole.Interviewer, cs.interviewer != null ? cs.interviewer.evidence : "The delivery time"),
                    (MysRole.Analyst, cell != null ? cell.placeName + ", crate " + cell.crate : "The dispatch grid"),
                };
                for (int i = 0; i < facts.Length; i++)
                {
                    var (role, what) = facts[i];
                    var row = ArcUI.Panel(p, Color.white, tx, 270 + i * 78, tw, 66, SidUI.RoundLg, "Fact");
                    var ro = row.gameObject.AddComponent<Outline>(); ro.effectColor = MysRoles.Tint(role); ro.effectDistance = new Vector2(3, -3);
                    MysUI.RoleFace(row.transform, t, role, 38, 33, 54);
                    var by = t != null ? string.Join(" & ", t.members.Where(m => MysRoles.Has(m.roles, role)).Select(m => m.key == SidMystery.MyKey ? "You" : m.name)) : "";
                    ArcUI.Fit(ArcUI.Txt(row.transform, MysRoles.Name(role).ToUpperInvariant() + (by.Length > 0 ? "  ·  " + by : ""), 15, ArcUI.Heavy, MysRoles.Tint(role), TextAnchor.MiddleLeft, 74, 6, tw - 150, 22), 10);
                    ArcUI.Fit(ArcUI.Txt(row.transform, what, 24, ArcUI.Heavy, MysUI.Navy, TextAnchor.MiddleLeft, 74, 26, tw - 150, 34), 14);
                    var ok = ArcUI.Panel(row.transform, MysUI.Good, tw - 56, 15, 36, 36, SidUI.Circle, "Done"); ArcUI.Icon(ok.transform, "check", Color.white, 18, 18, 22);
                    var rr = row.rectTransform; rr.localScale = Vector3.zero;
                    MysAnim.Run(row, 0.25f, k => rr.localScale = Vector3.one * MysAnim.Back(k), null, 0.9f + i * 0.25f);
                }
            }
            else
            {
                ArcUI.Panel(p, SidUI.Hex("#6B4630"), RW / 2 - 170, 370, 340, 170, SidUI.Round, "Plinth");
                ArcUI.Panel(p, SidUI.Hex("#8A5E3B"), RW / 2 - 195, 348, 390, 36, SidUI.Round, "Plinth top");
                ArcUI.Panel(p, SidUI.Hex("#8E2F3A"), RW / 2 - 120, 306, 240, 50, SidUI.RoundLg, "Cushion");
                var glow = ArcUI.Img(p, SidArcadeArt.Glow(), ArcUI.A(MysUI.Gold, 0.75f), RW / 2 - 240, 40, 480, 340); ArcFx.Pulse(glow, 0.06f, 2f);
                var cmp = ArcUI.Img(p, SidMysteryArt.Compass(true), Color.white, RW / 2 - 110, 110, 220, 220);
                var cr = cmp.rectTransform; var to = cr.anchoredPosition;
                cr.anchoredPosition = to + new Vector2(0, 160);
                MysAnim.Run(cmp, 0.7f, k => cr.anchoredPosition = to + new Vector2(0, 160 * (1 - MysAnim.Back(k))), () => { MysUI.Sparkle(p, RW / 2, 220, 18); SidAudio.Play("chime_soft", 0.7f, true); }, 0.4f);
                var glass = ArcUI.Panel(p, ArcUI.A(Color.white, 0.2f), RW / 2 - 170, 70, 340, 282, SidUI.Round, "Glass");
                var go = glass.gameObject.AddComponent<Outline>(); go.effectColor = ArcUI.A(SidUI.Hex("#C9973A"), 0.95f); go.effectDistance = new Vector2(4, -4);
                ArcUI.Panel(p, ArcUI.A(Color.white, 0.35f), RW / 2 - 146, 90, 26, 180, SidUI.Pill, "Shine").rectTransform.localEulerAngles = new Vector3(0, 0, -8);
            }
            var lines = (cs.finale != null && cs.finale.Length > 0 ? cs.finale : new[] { "Very good work." }).ToList();
            MysUI.Maria(s, root, lines, "Our reward", () => Badge(s, cs, t, first, coins));
        }

        static void Badge(MysScreen s, MysCase cs, MysTeam t, bool first, int coins)
        {
            s.Clear();
            var root = MysUI.Scene(s, "library", 5, true, "Mystery " + cs.number.TrimStart('0') + " · Solved!");
            var p = MysUI.Panel(root, RX, 150, RW, 590, "Case Solved!", "trophy", null, MysUI.Good);
            // the badge on its ribbon
            float cx = 230, cy = 230;
            foreach (var (dx, rot) in new[] { (-46f, 14f), (46f, -14f) })
            {
                var tail = ArcUI.Panel(p, SidUI.Hex("#D9534F"), 0, 0, 74, 200, SidUI.Round, "Ribbon"); tail.rectTransform.CC(cx + dx, cy + 150, 74, 200);
                tail.rectTransform.localEulerAngles = new Vector3(0, 0, rot);
            }
            var ring = ArcUI.Panel(p, SidUI.Hex("#D99A1E"), 0, 0, 320, 320, SidUI.Circle, "Badge"); ring.rectTransform.CC(cx, cy, 320, 320);
            var face = ArcUI.Panel(ring.transform, SidUI.Hex("#FFC94A"), 22, 22, 276, 276, SidUI.Circle, "Face");
            ArcUI.Img(face.transform, SidMysteryArt.Compass(false), Color.white, 48, 40, 180, 180);
            ArcFx.Pop(ring, 0.5f); ArcFx.Pulse(ring, 0.02f, 2f);
            MysAnim.Later(root, 0.5f, () => MysUI.Sparkle(p, cx, cy, 20));
            ArcUI.Fit(ArcUI.Txt(p, cs.badge ?? "Harbour Helpers", 50, ArcUI.Display, MysUI.Navy, TextAnchor.MiddleLeft, 450, 60, RW - 490, 70), 24);
            ArcUI.Txt(p, "SIDNEY HARBOUR MYSTERY CLUB BADGE", 20, ArcUI.Heavy, MysUI.NavySoft, TextAnchor.MiddleLeft, 452, 130, RW - 490, 30);
            if (t != null && t.members.Count > 0)
            {
                float each = (RW - 490) / Mathf.Max(2, t.members.Count);
                for (int i = 0; i < t.members.Count; i++)
                {
                    var m = t.members[i];
                    var role = MysRoles.Order.FirstOrDefault(r => MysRoles.Has(m.roles, r));
                    var av = MysUI.Avatar(p, m, m.roles != 0 ? MysRoles.Tint(role) : MysUI.Tan, 486 + i * each, 216, 72);
                    ArcFx.Pop(av, 0.3f, 0.3f + i * 0.12f);
                    ArcUI.Fit(ArcUI.Txt(p, m.key == SidMystery.MyKey ? "You" : m.name, 24, ArcUI.Heavy, MysUI.Ink, TextAnchor.MiddleLeft, 530 + i * each, 196, each - 84, 40), 13);
                }
            }
            var chip = ArcUI.Panel(p, first ? SidUI.Hex("#FFF1C9") : SidUI.Hex("#F3E7D2"), 450, 272, RW - 490, 70, SidUI.Pill, "Coins");
            ArcUI.Icon(chip.transform, "coin", SidUI.Hex("#D99A1E"), 40, 35, 44);
            ArcUI.Fit(ArcUI.Txt(chip.transform, first ? "+" + coins + " coins for your first solve!" : "Practice run: coins come with a case's first solve", 26, ArcUI.Heavy, MysUI.Ink, TextAnchor.MiddleLeft, 76, 0, RW - 490 - 96, 70), 14);
            if (first) { ArcFx.Pop(chip, 0.35f, 0.6f); SidAudio.Play("coin", 0.7f, true); }
            ArcUI.Fit(ArcUI.Txt(p, cs.nextTeaser ?? "A new case is on its way to the club board. Check back soon!", 23, ArcUI.Body, MysUI.InkSoft, TextAnchor.MiddleCenter, 40, 490, RW - 80, 70), 15);
            ArcUI.Confetti(s.Stage, 60);
            SidAudio.Play("success", 0.8f, true);
            bool lead = t != null && (t.leader == SidMystery.MyKey || !t.members.Any(m => m.key == t.leader && m.connected));
            var again = ArcUI.Btn(root, "Play again", () => { SidMystery.Request(MysOp.Replay); s.Close(); SidMystery.UseBoard(); }, ArcUI.Look.Cream, RX, H - 30 - 88, 300, 80, 28, "restart");
            ArcUI.Enable(again, lead);
            MysUI.Cta(root, "Return to town", () => { SidMystery.Request(MysOp.Leave); s.Close(); });
            MysUI.Maria(s, root, cs.badgeNote ?? "Every investigator earns the badge.", null, null, ArcUI.Look.Sage, false);
        }
    }
}
