using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace SidneyHarbor.Game
{
    /// <summary>A small position tween for UI (unscaled time, ease out), with a callback.</summary>
    public sealed class MysTween : MonoBehaviour
    {
        RectTransform rt; Vector2 from, to; float t, dur; Action done; float s0 = 1, s1 = 1;
        public static MysTween Move(RectTransform r, Vector2 target, float seconds = 0.25f, Action done = null, float scaleTo = -1)
        {
            if (!r.TryGetComponent<MysTween>(out var tw)) tw = r.gameObject.AddComponent<MysTween>();
            tw.rt = r; tw.from = r.anchoredPosition; tw.to = target; tw.t = 0; tw.dur = Mathf.Max(0.01f, seconds); tw.done = done;
            tw.s0 = r.localScale.x; tw.s1 = scaleTo > 0 ? scaleTo : r.localScale.x; tw.enabled = true;
            return tw;
        }
        void Update()
        {
            if (!rt) { enabled = false; return; }
            t += Time.unscaledDeltaTime / dur;
            float e = 1 - (1 - Mathf.Clamp01(t)) * (1 - Mathf.Clamp01(t));
            rt.anchoredPosition = Vector2.LerpUnclamped(from, to, e);
            rt.localScale = Vector3.one * Mathf.Lerp(s0, s1, e);
            if (t >= 1) { enabled = false; var d = done; done = null; d?.Invoke(); }
        }
    }

    /// <summary>The three leads' puzzles: the Observer's torn packing label, the Interviewer's three questions and the
    /// Analyst's dispatch grid.  Each ends with an evidence card and Share clue, which the host checks.</summary>
    public static class MysPuzzles
    {
        // ------------------------------------------------------------------------------------------------ drag helper
        /// <summary>Make <paramref name="item"/> draggable inside its parent: <paramref name="drop"/> gets the pointer
        /// at release and says whether the item was taken (otherwise it slides home).  A tap calls <paramref name="tap"/>.</summary>
        static void Draggable(RectTransform item, Func<bool> can, Func<PointerEventData, bool> drop, Action tap = null)
        {
            var g = item.GetComponent<Graphic>(); if (g) g.raycastTarget = true;
            var ptr = ArcPointer.On(item);
            Vector2 home = Vector2.zero, offset = Vector2.zero; bool dragging = false; float tilt = 0;
            var parent = (RectTransform)item.parent;
            ptr.rawBeginDrag = e =>
            {
                if (!can()) return;
                dragging = true; home = item.anchoredPosition; tilt = item.localEulerAngles.z;
                item.SetAsLastSibling();
                RectTransformUtility.ScreenPointToLocalPointInRectangle(parent, e.position, e.pressEventCamera, out var lp);
                offset = item.anchoredPosition - lp;
                item.localScale = Vector3.one * 1.06f;
                SidAudio.Play("pickup", 0.4f, true);
            };
            ptr.rawDrag = e =>
            {
                if (!dragging) return;
                RectTransformUtility.ScreenPointToLocalPointInRectangle(parent, e.position, e.pressEventCamera, out var lp);
                item.anchoredPosition = lp + offset;
            };
            ptr.rawEndDrag = e =>
            {
                if (!dragging) return;
                dragging = false; item.localScale = Vector3.one;
                bool taken = false;
                try { taken = drop(e); } catch (Exception ex) { Debug.LogException(ex); }
                if (!taken && item) { MysTween.Move(item, home, 0.28f); ArcFx.Shake(item, 0.3f); }
            };
            if (tap != null) ptr.click = _ => { if (can()) tap(); };
        }

        static bool Over(RectTransform target, PointerEventData e) => target && RectTransformUtility.RectangleContainsScreenPoint(target, e.position, e.pressEventCamera);

        /// <summary>Close the screen a moment after our clue is in (the host confirmed it).</summary>
        static void CloseWhenShared(MysScreen s, MysRole role, Text status)
        {
            Action check = null;
            check = () =>
            {
                if (!s.Alive) { SidMystery.Changed -= check; return; }
                var t = SidMystery.Team;
                if (t != null && MysRoles.Has(t.clues, role))
                {
                    SidMystery.Changed -= check;
                    if (status) status.text = "Shared with the team!";
                    SidMystery.I?.StartCoroutine(MysScreens.After(1.4f, () => { if (s.Alive) s.Close(); }));
                }
            };
            SidMystery.Changed += check;
        }

        static void ShareRow(MysScreen s, Transform c, MysRole role, string title, string note, Sprite pic, float x, float y, string answer = "")
        {
            var card = MysUI.Evidence(c, role, title, note, x, y, 560, 250, pic);
            ArcFx.Pop(card, 0.4f);
            var status = ArcUI.Txt(c, "", 22, ArcUI.Bold, MysUI.InkSoft, TextAnchor.MiddleLeft, x, y + 350, 560, 40);
            Button b = null;
            b = ArcUI.Btn(c, "Share clue", () =>
            {
                if (SidMystery.Request(MysOp.Clue, (int)role, answer)) { ArcUI.Enable(b, false); status.text = "Sending to your team..."; }
            }, ArcUI.Look.Gold, x, y + 270, 560, 76, 28, null, "pushpin");
            CloseWhenShared(s, role, status);
            SidAudio.Play("success", 0.6f, true);
        }

        // ================================================================================================ Observer
        public static void Label()
        {
            var cs = SidMystery.Case; if (cs == null) return;
            var s = MysScreen.Open("label", null, true);
            var c = MysUI.Frame(s, "Observer · Sidney Library", "The recycling basket", MysRoles.Tint(MysRole.Observer));
            var table = ArcUI.Panel(c, SidUI.Hex("#B68457"), 0, 0, 1080, 700, SidUI.RoundLg, "Table");
            for (int i = 0; i < 7; i++) ArcUI.Panel(table.transform, SidUI.Hex("#A9774C"), 0, 40 + i * 96, 1080, 6, null, "Grain").sprite = null;
            // the rebuilt label on the right
            var right = ArcUI.CardPanel(c, 1110, 0, 650, 700, MysUI.Card, true, "Label board");
            ArcUI.Txt(right.transform, "Rebuild the packing label", 34, ArcUI.Display, MysUI.Ink, TextAnchor.MiddleLeft, 40, 26, 580, 50);
            var tip = ArcUI.Txt(right.transform, "Two torn pieces share the library's wave mark. Drag them here (or tap a piece, then tap here).", 22, ArcUI.Body, MysUI.InkSoft, TextAnchor.UpperLeft, 40, 82, 580, 80);
            const float PW = 300, PH = 275;
            var slot = ArcUI.Box(right.transform, "Slot", 175, 180, PW, PH);
            var dash = ArcUI.Img(slot, SidArcadeArt.DashedBox(), SidUI.Hex("#C9B79C"), 0, 0, PW, PH, false); dash.type = Image.Type.Sliced;
            ArcUI.Txt(slot, "drop the\npieces here", 26, ArcUI.Bold, SidUI.Hex("#B5A58C"), TextAnchor.MiddleCenter, 0, 0, PW, PH, "Slot hint");
            var slotHit = ArcUI.Hit(slot, null, 0, 0, PW, PH, "Slot area");
            var question = ArcUI.Box(right.transform, "Question", 0, 470, 650, 230);
            // the scraps go over the label board, so a dragged piece stays in sight over the slot
            var area = ArcUI.Box(c, "Scraps", 0, 0, 1760, 700);

            int placed = 0; RectTransform selected = null; int mistakes = 0;
            var pieces = new List<RectTransform>();
            var rnd = new System.Random();
            // 2 halves with the wave mark, 1 torn decoy half with another mark, 5 other scraps
            var kinds = new List<int> { -1, -2, -3, 0, 1, 2, 4, 5 }.OrderBy(_ => rnd.Next()).ToList();
            for (int i = 0; i < kinds.Count; i++)
            {
                int k = kinds[i];
                float cx = 150 + (i % 4) * 260 + (float)(rnd.NextDouble() - 0.5) * 50, cy = 190 + (i / 4) * 320 + (float)(rnd.NextDouble() - 0.5) * 50;
                RectTransform piece;
                if (k <= -1)
                {
                    bool left = k != -2;
                    var img = ArcUI.Img(area, SidMysteryArt.LabelHalf(left), Color.white, 0, 0, PW, PH, false);
                    piece = img.rectTransform; piece.CC(cx, cy, PW * 0.8f, PH * 0.8f);
                    var mask = img.gameObject.AddComponent<Mask>(); mask.showMaskGraphic = true;
                    bool decoy = k == -3;
                    // a piece is 240 x 220 with the tear down x = 120: the left half's paper is left of it, the right half's right of it
                    ArcUI.Img(piece, decoy ? SidMysteryArt.Engraving("anchor", SidMysteryArt.Stamp) : SidMysteryArt.WaveMark(), Color.white, left ? 20 : PW * 0.8f - 70, 28, 50, 50);
                    ArcUI.Txt(piece, decoy ? "HARBOUR OFF" : left ? "SIDNEY LIB" : "RARY", 18, ArcUI.Heavy, SidMysteryArt.Navy, left ? TextAnchor.MiddleRight : TextAnchor.MiddleLeft, left ? 0 : PW * 0.4f + 4, 82, PW * 0.4f - 4, 28);
                    ArcUI.Txt(piece, decoy ? "ICE · FRAGILE" : left ? "SMALL PAR" : "CEL · FRAGILE", 14, ArcUI.Bold, SidMysteryArt.Navy, left ? TextAnchor.MiddleRight : TextAnchor.MiddleLeft, left ? 0 : PW * 0.4f + 4, 108, PW * 0.4f - 4, 22);
                    // the bird stamp straddles the tear: each half shows its own half of it (the paper masks the rest)
                    ArcUI.Img(piece, SidUI.Ring, ArcUI.A(SidMysteryArt.Stamp, 0.55f), PW * 0.4f - 40, 132, 80, 80);
                    ArcUI.Img(piece, SidMysteryArt.Bird(decoy ? "gull" : cs.birds[cs.rightBird], SidMysteryArt.Stamp), ArcUI.A(Color.white, 0.5f), PW * 0.4f - 34, 138, 68, 68);
                    piece.name = decoy ? "Decoy piece" : left ? "Left piece" : "Right piece";
                }
                else
                {
                    var img = ArcUI.Img(area, SidMysteryArt.Scrap(k), Color.white, 0, 0, 220, 176, false);
                    piece = img.rectTransform; piece.CC(cx, cy, 220, 176);
                    if (k == 0) ArcUI.Img(piece, SidMysteryArt.Engraving("star", SidUI.Hex("#B5534F")), Color.white, 150, 18, 46, 46);
                    piece.name = "Scrap " + k;
                }
                piece.localEulerAngles = new Vector3(0, 0, (float)(rnd.NextDouble() - 0.5) * 36);
                pieces.Add(piece);
            }

            Action allIn = null;
            Func<RectTransform, bool> place = p =>
            {
                bool good = p && (p.name == "Left piece" || p.name == "Right piece");
                if (!good)
                {
                    mistakes++; SidAudio.Play("ui_error", 0.4f, true);
                    tip.text = mistakes >= 2 ? "<b>Maria:</b> " + cs.labelHint : "That piece doesn't match. Look for the wave mark on both halves.";
                    if (p) ArcFx.Shake(p, 0.35f);
                    return false;
                }
                p.SetParent(slot, true);
                p.localEulerAngles = Vector3.zero;
                p.anchorMin = p.anchorMax = p.pivot = new Vector2(0, 1);
                MysTween.Move(p, Vector2.zero, 0.25f, null, PW / (PW * 0.8f));
                p.sizeDelta = new Vector2(PW * 0.8f, PH * 0.8f);
                var ptr = p.GetComponent<ArcPointer>(); if (ptr) UnityEngine.Object.Destroy(ptr);
                p.name = "Placed";
                foreach (var g in p.GetComponentsInChildren<Graphic>()) g.raycastTarget = false;     // taps reach the slot under it
                placed++;
                SidAudio.Play("place", 0.6f, true);
                MysUI.Sparkle(right.transform, 325, 320, 8);
                if (placed == 2) allIn();
                return true;
            };
            foreach (var p in pieces)
            {
                var piece = p;
                Draggable(piece, () => piece && piece.name != "Placed", e => Over(slot, e) && place(piece), () =>
                {
                    if (selected) selected.localScale = Vector3.one;
                    selected = piece; piece.localScale = Vector3.one * 1.1f; piece.SetAsLastSibling();
                    SidAudio.Play("pickup", 0.3f, true);
                });
            }
            slotHit.onClick.AddListener(() =>
            {
                if (!selected) return;
                var p = selected; selected = null; p.localScale = Vector3.one;
                place(p);
            });

            allIn = () =>
            {
                foreach (var p in pieces) if (p && p.name != "Placed") { var cg = p.gameObject.AddComponent<CanvasGroup>(); cg.alpha = 0.45f; cg.blocksRaycasts = false; }
                tip.text = "The label is whole again! There's a bird stamped across the tear.";
                ArcFx.Pulse(slot, 0.03f, 4f);
                SidAudio.Play("chime_soft", 0.6f, true);
                ArcUI.Txt(question, "Which bird is on the stamp?", 28, ArcUI.Display, MysUI.Ink, TextAnchor.MiddleCenter, 0, 0, 650, 44);
                float bx = 40;
                for (int i = 0; i < cs.birds.Length && i < 3; i++)
                {
                    int k = i;
                    var b = ArcUI.Btn(question, null, null, ArcUI.Look.Cream, bx, 60, 180, 150, 22, null, null, false);
                    var face = b.transform.Find("Face");
                    UnityEngine.Object.Destroy(face.Find("HStack").gameObject);
                    ArcUI.Img(face, SidMysteryArt.Bird(cs.birds[i]), Color.white, 30, 6, 120, 100);
                    ArcUI.Txt(face, SidMysteryArt.BirdName(cs.birds[i]), 20, ArcUI.Heavy, MysUI.Ink, TextAnchor.MiddleCenter, 0, 104, 180, 34);
                    b.onClick.AddListener(() =>
                    {
                        if (k != cs.rightBird) { SidAudio.Play("ui_error", 0.4f, true); ArcFx.Shake(b, 0.3f); tip.text = "<b>Maria:</b> Match the details: long legs? a long beak? wings spread wide?"; return; }
                        SidUI.Clear(question);
                        tip.text = "<b>Maria:</b> " + cs.labelHint;
                        // the evidence over the table
                        var dim = ArcUI.Panel(c, ArcUI.A(Color.black, 0.35f), 0, 0, 1080, 700, SidUI.RoundLg, "Dim"); dim.raycastTarget = true;
                        ShareRow(s, dim.transform, MysRole.Observer, cs.observer.evidence, cs.observer.evidenceNote, SidMysteryArt.Bird(cs.birds[cs.rightBird]), 260, 120, k.ToString());
                    });
                    bx += 200;
                }
            };
        }

        // ================================================================================================ Interviewer
        public static void Interview()
        {
            var cs = SidMystery.Case; if (cs == null) return;
            var lead = cs.interviewer;
            var s = MysScreen.Open("interview");
            var c = MysUI.Frame(s, "Interviewer · " + lead.placeName, "A word with " + lead.npc, MysRoles.Tint(MysRole.Interviewer));
            var who = ArcUI.CardPanel(c, 0, 0, 440, 700, MysUI.Card, true, "Witness");
            MysUI.Portrait(who.transform, SidMysteryArt.PortraitOf(lead.npcModel), lead.npc, MysRoles.Tint(MysRole.Interviewer), 220, 200, 300);
            ArcUI.Fit(ArcUI.Txt(who.transform, lead.npc, 40, ArcUI.Display, MysUI.Ink, TextAnchor.MiddleCenter, 20, 370, 400, 56), 18);
            ArcUI.Txt(who.transform, lead.npcRole, 24, ArcUI.Bold, MysUI.InkSoft, TextAnchor.MiddleCenter, 20, 426, 400, 36);
            ArcUI.Txt(who.transform, "Only the Interviewer can ask. Choose a question: no typing needed.", 20, ArcUI.Body, MysUI.InkSoft, TextAnchor.UpperCenter, 30, 500, 380, 90);
            var talk = ArcUI.Box(c, "Talk", 480, 0, 1280, 430);
            var ask = ArcUI.Box(c, "Questions", 480, 450, 1280, 250);
            var log = new List<(string who, string text, Color color, bool right)>();
            bool busy = false; bool solved = false;
            Action drawQuestions = null;

            Action<Action> drawLog = then =>
            {
                SidUI.Clear(talk);
                float y = 0; var last = log.Skip(Math.Max(0, log.Count - 3)).ToList();
                for (int i = 0; i < last.Count; i++)
                {
                    var (w, text, color, right) = last[i];
                    float h = Mathf.Clamp(60 + text.Length * 0.9f, 96, 150);
                    var b = ArcUI.CardPanel(talk, right ? 280 : 0, y, 1000, h, right ? MysRoles.Soft(MysRole.Interviewer) : color, false, "Line");
                    ArcUI.Txt(b.transform, w.ToUpperInvariant(), 17, ArcUI.Heavy, MysUI.InkSoft, TextAnchor.MiddleLeft, 26, 8, 900, 26);
                    var t = ArcUI.Txt(b.transform, "", 26, ArcUI.Bold, MysUI.Ink, TextAnchor.UpperLeft, 26, 36, 950, h - 40);
                    if (i == last.Count - 1 && !right) MysTyper.On(t, text, then, 2);
                    else t.text = text;
                    y += h + 14;
                }
                if (last.Count == 0 || last[last.Count - 1].right) then?.Invoke();
            };

            drawQuestions = () =>
            {
                SidUI.Clear(ask);
                if (solved) return;
                for (int i = 0; i < cs.questions.Length; i++)
                {
                    int k = i;
                    var b = ArcUI.Btn(ask, (char)('A' + i) + ".  " + cs.questions[i].ask, () =>
                    {
                        if (busy) return;
                        busy = true; SidUI.Clear(ask);
                        log.Add(("You", cs.questions[k].ask, Color.white, true));
                        drawLog(null);
                        SidMystery.I?.StartCoroutine(MysScreens.After(0.6f, () =>
                        {
                            if (!s.Alive) return;
                            log.Add((lead.npc, cs.questions[k].reply, MysUI.Card, false));
                            drawLog(() =>
                            {
                                busy = false;
                                if (k == cs.rightQuestion) { solved = true; Slip(); }
                                else
                                {
                                    log.Add(("Maria (tip)", lead.hint, MysUI.TealSoft, false));
                                    drawLog(() => drawQuestions());
                                }
                            });
                        }));
                    }, ArcUI.Look.Cream, 0, i * 84, 1280, 72, 26, null, null);
                    var label = b.transform.Find("Face/HStack/Label")?.GetComponent<Text>(); if (label) label.alignment = TextAnchor.MiddleLeft;
                }
            };

            void Slip()
            {
                SidUI.Clear(ask);
                var dim = ArcUI.Panel(c, ArcUI.A(Color.black, 0.35f), 0, 0, 1760, 700, SidUI.RoundLg, "Dim"); dim.raycastTarget = true;
                var slip = ArcUI.CardPanel(dim.transform, 120, 80, 520, 420, SidUI.Hex("#FFFDF0"), true, "Collection slip");
                MysUI.Kicker(slip.transform, "Collection slip", 40, 30, 440, SidMysteryArt.Red);
                ArcUI.Txt(slip.transform, cs.slipText, 26, SidUI.Hand ?? ArcUI.Bold, SidMysteryArt.Navy, TextAnchor.UpperLeft, 40, 74, 450, 260);
                var stamp = ArcUI.Panel(slip.transform, ArcUI.A(SidMysteryArt.Red, 0.15f), 300, 300, 190, 90, SidUI.Round, "Stamp");
                ArcUI.Txt(stamp.transform, cs.AnswerTime, 44, ArcUI.Display, SidMysteryArt.Red, TextAnchor.MiddleCenter, 0, 0, 190, 90);
                stamp.rectTransform.localEulerAngles = new Vector3(0, 0, 8);
                slip.rectTransform.localEulerAngles = new Vector3(0, 0, -3);
                ArcFx.Pop(slip, 0.4f);
                SidAudio.Play("paper", 0.6f, true);
                ShareRow(s, dim.transform, MysRole.Interviewer, cs.interviewer.evidence, cs.interviewer.evidenceNote, null, 760, 120, cs.rightQuestion.ToString());
            }

            log.Add((lead.npc, cs.interviewIntro, MysUI.Card, false));
            busy = true;
            drawLog(() => { busy = false; drawQuestions(); });
        }

        // ================================================================================================ Analyst
        public static void Dispatch()
        {
            var cs = SidMystery.Case; if (cs == null || SidMystery.Team == null) return;
            var lead = cs.analyst;
            var s = MysScreen.Open("dispatch", null, true);
            var c = MysUI.Frame(s, "Analyst · " + lead.placeName, "Reconstruct the dispatch grid", MysRoles.Tint(MysRole.Analyst));
            var tray = ArcUI.CardPanel(c, 0, 0, 640, 700, SidUI.Hex("#F6EBD8"), true, "Tray");
            ArcUI.Txt(tray.transform, lead.npc + "'s shuffled slips", 28, ArcUI.Display, MysUI.Ink, TextAnchor.MiddleLeft, 30, 18, 580, 44);
            var help = ArcUI.Txt(tray.transform, "Drag each slip to the row of its time and the column of its bird.", 21, ArcUI.Body, MysUI.InkSoft, TextAnchor.UpperLeft, 30, 62, 580, 56);
            var slipsArea = ArcUI.Box(c, "Slips", 0, 0, 640, 700);
            var grid = ArcUI.Box(c, "Grid", 680, 0, 1080, 700);
            const float CX = 170, CW = 440, CH = 250, GAP = 20, HY = 100;
            var cells = new RectTransform[4];
            var rowHeads = new Image[2]; var colHeads = new Image[2];
            for (int col = 0; col < 2; col++)
            {
                var hd = ArcUI.Panel(grid, Color.white, CX + col * (CW + GAP), 0, CW, HY - 10, SidUI.RoundLg, "Bird " + col);
                colHeads[col] = hd;
                ArcUI.Img(hd.transform, SidMysteryArt.Bird(cs.cols[col]), Color.white, 40, 5, 120, 80);
                ArcUI.Txt(hd.transform, SidMysteryArt.BirdName(cs.cols[col]), 34, ArcUI.Display, MysUI.Ink, TextAnchor.MiddleLeft, 170, 0, 260, 90);
            }
            for (int row = 0; row < 2; row++)
            {
                var hd = ArcUI.Panel(grid, Color.white, 0, HY + row * (CH + GAP), CX - 16, CH, SidUI.RoundLg, "Time " + row);
                rowHeads[row] = hd;
                ArcUI.Icon(hd.transform, "rotate", MysUI.InkSoft, (CX - 16) / 2, 70, 44);
                ArcUI.Txt(hd.transform, cs.times[row], 34, ArcUI.Display, MysUI.Ink, TextAnchor.MiddleCenter, 0, 110, CX - 16, 60);
                for (int col = 0; col < 2; col++)
                {
                    var cell = ArcUI.Box(grid, "Cell " + (row * 2 + col), CX + col * (CW + GAP), HY + row * (CH + GAP), CW, CH);
                    var d = ArcUI.Img(cell, SidArcadeArt.DashedBox(), SidUI.Hex("#C9B79C"), 0, 0, CW, CH, false); d.type = Image.Type.Sliced;
                    cells[row * 2 + col] = cell;
                }
            }
            var done = ArcUI.Box(c, "Done", 0, 0, 1760, 700);
            int hintStage = 0; int hintFor = -1; int selected = -1;
            var slipRects = new RectTransform[4]; var slipOwners = new string[4]; var slipHomes = new Vector2[4];
            var order = Enumerable.Range(0, 4).OrderBy(i => (SidMystery.Team.id.GetHashCode() ^ (i * 7919)) & 0xffff).ToList();

            RectTransform SlipCard(Transform parent, int i, float x, float y, float w, float h, bool small)
            {
                var card = ArcUI.CardPanel(parent, x, y, w, h, SidUI.Hex("#FFFDF4"), false, "Slip " + i);
                var r = card.rectTransform;
                var timeBg = ArcUI.Panel(r, ArcUI.A(SidMysteryArt.Red, 0.12f), 16, 14, small ? 130 : 150, small ? 50 : 60, SidUI.Round, "Time");
                ArcUI.Txt(timeBg.transform, cs.times[i / 2], small ? 30 : 36, ArcUI.Display, SidMysteryArt.Red, TextAnchor.MiddleCenter, 0, 0, small ? 130 : 150, small ? 50 : 60);
                var birdBg = ArcUI.Panel(r, ArcUI.A(SidMysteryArt.Navy, 0.1f), w - (small ? 170 : 186), 10, small ? 156 : 170, small ? 58 : 68, SidUI.Round, "Bird");
                ArcUI.Img(birdBg.transform, SidMysteryArt.Bird(cs.cols[i % 2]), Color.white, 4, 2, small ? 70 : 80, small ? 54 : 64);
                ArcUI.Fit(ArcUI.Txt(birdBg.transform, SidMysteryArt.BirdName(cs.cols[i % 2]), 18, ArcUI.Heavy, SidMysteryArt.Navy, TextAnchor.MiddleLeft, small ? 74 : 84, 0, 80, small ? 58 : 68), 11);
                ArcUI.Fit(ArcUI.Txt(r, cs.cells[i].placeName, small ? 24 : 26, ArcUI.Bold, MysUI.Ink, TextAnchor.MiddleLeft, 18, small ? 76 : 90, w - 36, 40), 12);
                ArcUI.Badge(r, "gift", "Crate " + cs.cells[i].crate, 16, h - (small ? 58 : 64), 180, small ? 44 : 50);
                return r;
            }

            Action draw = null;
            draw = () =>
            {
                if (!s.Alive) return;
                var t = SidMystery.Team; if (t == null) return;
                for (int i = 0; i < 4; i++)
                {
                    bool placed = (t.slips & (1 << i)) != 0;
                    var filled = cells[i].Find("Filled");
                    if (placed && !filled) { var f = SlipCard(cells[i], i, 0, 0, CW, CH, true); f.name = "Filled"; ArcFx.Pop(f, 0.25f); }
                    if (placed && slipRects[i]) { UnityEngine.Object.Destroy(slipRects[i].gameObject); slipRects[i] = null; }
                }
                // a partner dropped out or came back: the slips change hands, so the tray is dealt again
                bool dealt = false;
                for (int i = 0; i < 4; i++)
                    if (slipRects[i] && (t.SlipOwner(i)?.key ?? "") != slipOwners[i] && (t.slips & (1 << i)) == 0) dealt = true;
                if (dealt) for (int i = 0; i < 4; i++) if (slipRects[i] && (t.slips & (1 << i)) == 0) { UnityEngine.Object.Destroy(slipRects[i].gameObject); slipRects[i] = null; }
                // the tray: slips not on the grid yet (ours draggable, a partner's shown as theirs)
                int n = 0;
                foreach (var i in order)
                {
                    bool placed = (t.slips & (1 << i)) != 0;
                    if (placed) continue;
                    var owner = t.SlipOwner(i); bool mine = owner != null && owner.key == SidMystery.MyKey;
                    if (!slipRects[i])
                    {
                        var r = SlipCard(slipsArea, i, 30 + (n % 2) * 300, 130 + (n / 2) * 280, 290, 250, false);
                        r.localEulerAngles = new Vector3(0, 0, (n % 2 == 0 ? -3 : 2));
                        slipRects[i] = r; slipOwners[i] = owner?.key ?? ""; slipHomes[i] = r.anchoredPosition;
                        if (!mine)
                        {
                            var cg = r.gameObject.AddComponent<CanvasGroup>(); cg.alpha = 0.55f; cg.blocksRaycasts = false;
                            var tag = ArcUI.Panel(r, MysRoles.Tint(MysRole.Analyst), 60, 110, 170, 40, SidUI.Pill, "Theirs");
                            ArcUI.Fit(ArcUI.Txt(tag.transform, (owner?.name ?? "Analyst") + "'s slip", 18, ArcUI.Heavy, Color.white, TextAnchor.MiddleCenter, 6, 0, 158, 40), 10);
                        }
                        else
                        {
                            int k = i; var rr = r;
                            Draggable(r, () => (SidMystery.Team?.slips & (1 << k)) == 0, e =>
                            {
                                int target = -1;
                                for (int ci = 0; ci < 4; ci++) if (Over(cells[ci], e)) target = ci;
                                return TryPlace(k, target, rr);
                            }, () => { selected = k; foreach (var sr in slipRects) if (sr) sr.localScale = Vector3.one; rr.localScale = Vector3.one * 1.07f; });
                        }
                    }
                    n++;
                }
                if (t.slips == 15 && !done.Find("Complete"))
                {
                    var dim = ArcUI.Panel(done, ArcUI.A(Color.black, 0.35f), 0, 0, 1760, 700, SidUI.RoundLg, "Complete"); dim.raycastTarget = true;
                    var banner = ArcUI.Panel(dim.transform, MysUI.Good, 0, 20, 1760, 70, null, "Banner"); banner.sprite = null;
                    ArcUI.Txt(banner.transform, "Dispatch grid complete! Four possible destinations, no compass named.", 30, ArcUI.Display, Color.white, TextAnchor.MiddleCenter, 0, 0, 1760, 70);
                    if (SidMystery.Has(MysRole.Analyst) && !MysRoles.Has(t.clues, MysRole.Analyst)) ShareRow(s, dim.transform, MysRole.Analyst, cs.analyst.evidence, cs.analyst.evidenceNote, null, 600, 130);
                    else ArcUI.Txt(dim.transform, "Shared with the team.", 30, ArcUI.Bold, Color.white, TextAnchor.MiddleCenter, 0, 300, 1760, 60);
                    MysUI.Sparkle(grid, 610, 360, 18);
                }
            };

            bool TryPlace(int slip, int cell, RectTransform r)
            {
                if (cell < 0) return false;
                if (cell != slip)
                {
                    SidAudio.Play("ui_error", 0.4f, true);
                    bool rowOk = cell / 2 == slip / 2, colOk = cell % 2 == slip % 2;
                    help.text = !rowOk && !colOk ? "Neither the time nor the bird match that square." : !rowOk ? "Right bird, wrong time: check the row." : "Right time, wrong bird: check the column.";
                    if (!rowOk) ArcFx.Shake(rowHeads[cell / 2], 0.3f); else ArcFx.Shake(colHeads[cell % 2], 0.3f);
                    return false;
                }
                if (!SidMystery.Request(MysOp.Slip, slip)) return false;
                // slide over the square (the slip stays in the tray's space): the host's answer redraws it there, or it goes back
                var parent = (RectTransform)r.parent; var cellRect = cells[cell];
                Vector2 centre = parent.InverseTransformPoint(cellRect.TransformPoint(cellRect.rect.center));
                MysTween.Move(r, centre - new Vector2(r.sizeDelta.x * (0.5f - r.pivot.x), r.sizeDelta.y * (0.5f - r.pivot.y)), 0.2f);
                r.localEulerAngles = Vector3.zero;
                SidMystery.I?.StartCoroutine(MysScreens.After(3f, () =>
                {
                    if (r && s.Alive && SidMystery.Team != null && (SidMystery.Team.slips & (1 << slip)) == 0) { MysTween.Move(r, slipHomes[slip], 0.3f); ArcFx.Shake(r, 0.3f); }
                }));
                SidAudio.Play("place", 0.6f, true);
                help.text = "That's it! " + (SidMystery.Team.SlipCount + 1) + " of 4 slips in place.";
                hintStage = 0; hintFor = -1;
                return true;
            }

            for (int ci = 0; ci < 4; ci++)
            {
                int cell = ci;
                ArcUI.Hit(cells[ci], () =>
                {
                    if (selected < 0 || !slipRects[selected]) return;
                    var r = slipRects[selected]; int k = selected; selected = -1; r.localScale = Vector3.one;
                    TryPlace(k, cell, r);
                }, 0, 0, CW, CH, "Tap target");
            }

            ArcUI.Btn(tray.transform, "Hint", () =>
            {
                var t = SidMystery.Team; if (t == null) return;
                int next = order.FirstOrDefault(i => (t.slips & (1 << i)) == 0 && t.SlipOwner(i)?.key == SidMystery.MyKey);
                if ((t.slips & (1 << next)) != 0 || t.SlipOwner(next)?.key != SidMystery.MyKey) { help.text = "Your slips are all in place!"; return; }
                if (hintFor != next) { hintFor = next; hintStage = 0; }
                hintStage++;
                var r = slipRects[next];
                if (hintStage == 1) { help.text = "Hint: this slip left at " + cs.times[next / 2] + ". Find that row on the grid."; if (r) ArcFx.Shake(r.Find("Time"), 0.4f); ArcFx.Shake(rowHeads[next / 2], 0.5f); }
                else { help.text = "Hint: its bird is the " + SidMysteryArt.BirdName(cs.cols[next % 2]) + ". Now find that column."; if (r) ArcFx.Shake(r.Find("Bird"), 0.4f); ArcFx.Shake(colHeads[next % 2], 0.5f); }
                SidAudio.Play("chime_soft", 0.4f, true);
            }, ArcUI.Look.Hint, 30, 620, 220, 64, 24, "question");

            Action redraw = null;
            redraw = () => { if (!s.Alive) { SidMystery.Changed -= redraw; return; } draw(); };
            SidMystery.Changed += redraw;
            draw();
            if (SidMystery.Team.Two) help.text = "Two investigators: you place your two slips, " + (SidMystery.Team.members.FirstOrDefault(m => m.key != SidMystery.MyKey)?.name ?? "your partner") + " places theirs. Drag each to its time row and bird column.";
        }
    }
}
