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

    /// <summary>The three leads' puzzles: the Observer's torn packing label, the Interviewer's questions and collection
    /// slip, and the Analyst's dispatch grid.  Each ends with the clue on a card and Share with the team, which the host
    /// checks.</summary>
    public static class MysPuzzles
    {
        const float W = MysScreen.W, H = MysScreen.H;

        // ------------------------------------------------------------------------------------------------ drag helper
        /// <summary>Make <paramref name="item"/> draggable inside its parent: <paramref name="drop"/> gets the pointer
        /// at release and says whether the item was taken (otherwise it slides home).  A tap calls <paramref name="tap"/>.</summary>
        static void Draggable(RectTransform item, Func<bool> can, Func<PointerEventData, bool> drop, Action tap = null)
        {
            var g = item.GetComponent<Graphic>(); if (g) g.raycastTarget = true;
            var ptr = ArcPointer.On(item);
            Vector2 home = Vector2.zero, offset = Vector2.zero; bool dragging = false;
            var parent = (RectTransform)item.parent;
            ptr.rawBeginDrag = e =>
            {
                if (!can()) return;
                dragging = true; home = item.anchoredPosition;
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
                    SidMystery.I?.StartCoroutine(MysScreens.After(1.2f, () => { if (s.Alive) s.Close(); }));
                }
            };
            SidMystery.Changed += check;
        }

        /// <summary>The clue is found: it comes up on its card over the puzzle, with the one button that sends it to
        /// the team.</summary>
        static void Share(MysScreen s, RectTransform root, MysRole role, string title, string note, Sprite pic, string answer = "")
        {
            if (root.Find("Share")) return;
            var dim = ArcUI.Panel(root, ArcUI.A(SidUI.Hex("#1B1410"), 0.6f), 6, 6, W - 12, H - 12, SidUI.RoundLg, "Share"); dim.raycastTarget = true;
            var p = MysUI.Panel(dim.transform, W / 2 - 400, 200, 800, 480, "Clue Found!", "sparkles", null, MysRoles.Tint(role));
            var card = MysUI.Evidence(p, role, title, note, 60, 60, 680, 220, pic);
            var status = ArcUI.Txt(p, "Only you found this. Your team needs it!", 23, ArcUI.Bold, MysUI.InkSoft, TextAnchor.MiddleCenter, 40, 406, 720, 40);
            Button b = null;
            b = ArcUI.Btn(p, "Share with the team", () =>
            {
                if (SidMystery.Request(MysOp.Clue, (int)role, answer)) { ArcUI.Enable(b, false); status.text = "Sending to your team…"; }
            }, ArcUI.Look.Gold, 140, 304, 520, 92, 34, null, "pushpin");
            ArcFx.Pop(card, 0.4f, 0.15f); ArcFx.Pulse(b, 0.025f, 3f);
            MysUI.Sparkle(dim.transform, W / 2, 380, 18);
            CloseWhenShared(s, role, status);
            SidAudio.Play("success", 0.6f, true);
            MysAuto.Step = () => { if (b && b.interactable) b.onClick.Invoke(); };
        }

        // ================================================================================================ Observer
        /// <summary>The recycling basket: among the scraps are the two halves of the parcel's packing label (and half of
        /// somebody else's).  Put the label back together, then read the bird stamped across the tear.</summary>
        public static void Label()
        {
            var cs = SidMystery.Case; if (cs == null) return;
            var s = MysScreen.Open("label", null, true);
            var root = MysUI.Scene(s, "table", 1);
            MysUI.Tab(root, 580, 150, "The Recycling Basket", "magnifier");
            var right = MysUI.Panel(root, 1160, 150, 650, 590, "Rebuild the Label", "puzzle");
            const float PW = 300, PH = 275, SX = 175, SY = 60;
            var slot = ArcUI.Box(right, "Slot", SX, SY, PW, PH);
            var dash = ArcUI.Img(slot, SidArcadeArt.DashedBox(), MysUI.Tan, 0, 0, PW, PH, false); dash.type = Image.Type.Sliced;
            var slotWords = ArcUI.Txt(slot, "drop the two\npieces here", 26, ArcUI.Bold, MysUI.Tan, TextAnchor.MiddleCenter, 0, 0, PW, PH, "Slot hint");
            var slotHit = ArcUI.Hit(slot, null, 0, 0, PW, PH, "Slot area");
            var question = ArcUI.Box(right, "Question", 0, 350, 650, 230);
            ArcUI.Txt(question, "Two torn pieces carry the library's wave mark.\nDrag them here, or tap a piece and then this box.", 23, ArcUI.Body, MysUI.Ink, TextAnchor.UpperCenter, 40, 10, 570, 110, "How");
            var mark = ArcUI.Img(question, SidMysteryArt.WaveMark(), Color.white, 285, 110, 80, 80);
            var hint = MysUI.Hint(root, "Somewhere in this basket is our parcel's label. Find its two halves!");
            // the scraps go over everything, so a dragged piece stays in sight over the slot
            var area = ArcUI.Box(root, "Scraps", 0, 0, W, H);

            int placed = 0; RectTransform selected = null; int mistakes = 0; bool asking = false;
            var pieces = new List<RectTransform>();
            var rnd = new System.Random();
            // 2 halves with the wave mark, 1 torn decoy half with another mark, 5 other scraps
            var kinds = new List<int> { -1, -2, -3, 0, 1, 2, 4, 5 }.OrderBy(_ => rnd.Next()).ToList();
            for (int i = 0; i < kinds.Count; i++)
            {
                int k = kinds[i];
                float cx = 190 + (i % 4) * 255 + (float)(rnd.NextDouble() - 0.5) * 44, cy = 330 + (i / 4) * 270 + (float)(rnd.NextDouble() - 0.5) * 40;
                RectTransform piece;
                if (k <= -1)
                {
                    bool left = k != -2, decoy = k == -3;
                    // a piece is 240 x 220 with the tear down x = 120: the left half's paper is left of it, the right half's right of it
                    var img = ArcUI.Img(area, SidMysteryArt.LabelHalf(left), Color.white, 0, 0, 240, 220, false);
                    piece = img.rectTransform; piece.CC(cx, cy, 240, 220);
                    img.gameObject.AddComponent<Mask>().showMaskGraphic = true;
                    ArcUI.Img(piece, decoy ? SidMysteryArt.Engraving("anchor", SidMysteryArt.Stamp) : SidMysteryArt.WaveMark(), Color.white, left ? 26 : 158, 30, 56, 56);
                    ArcUI.Txt(piece, decoy ? "HARBOUR OFF" : left ? "SIDNEY LIB" : "RARY", 20, ArcUI.Heavy, SidMysteryArt.Navy, left ? TextAnchor.MiddleRight : TextAnchor.MiddleLeft, left ? 0 : 128, 92, left ? 112 : 110, 30);
                    ArcUI.Txt(piece, decoy ? "ICE · FRAG" : left ? "SMALL PAR" : "CEL · FRAGILE", 14, ArcUI.Bold, SidMysteryArt.Navy, left ? TextAnchor.MiddleRight : TextAnchor.MiddleLeft, left ? 0 : 128, 120, left ? 112 : 110, 22);
                    // the bird stamp straddles the tear: each half shows its own half of it (the paper masks the rest)
                    ArcUI.Img(piece, SidUI.Ring, ArcUI.A(SidMysteryArt.Stamp, 0.6f), 80, 136, 80, 80);
                    ArcUI.Img(piece, SidMysteryArt.Bird(decoy ? "gull" : cs.birds[cs.rightBird], SidMysteryArt.Stamp), ArcUI.A(Color.white, 0.6f), 86, 144, 68, 64);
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
                var shadow = piece.gameObject.AddComponent<Shadow>(); shadow.effectColor = new Color(0, 0, 0, 0.25f); shadow.effectDistance = new Vector2(3, -5);
                // tumbled out of the basket
                var to = piece.anchoredPosition; var from = new Vector2(580, -40);
                piece.anchoredPosition = from;
                var pc = piece; float d = i * 0.05f;
                MysAnim.Run(piece, 0.45f, e => pc.anchoredPosition = Vector2.Lerp(from, to, MysAnim.Back(e)), null, d);
                pieces.Add(piece);
            }
            SidAudio.Play("paper", 0.6f, true);

            Action allIn = null; Button rightBird = null;
            Func<RectTransform, bool> place = p =>
            {
                bool good = p && (p.name == "Left piece" || p.name == "Right piece");
                if (!good)
                {
                    mistakes++; SidAudio.Play("ui_error", 0.4f, true);
                    MysUI.Say(hint, p && p.name == "Decoy piece" ? "Close! But that half has an anchor on it. Ours has the wave." : mistakes >= 2 ? "Look for the little wave mark, like the one on the right." : "That scrap doesn't belong to a packing label.");
                    if (p) ArcFx.Shake(p, 0.35f);
                    if (mark) ArcFx.Pulse(mark, 0.15f, 5f);
                    return false;
                }
                var sh = p.GetComponent<Shadow>(); if (sh) UnityEngine.Object.Destroy(sh);
                var an = p.GetComponent<MysAnim>(); if (an) UnityEngine.Object.Destroy(an);
                p.SetParent(slot, true);
                p.localEulerAngles = Vector3.zero;
                p.anchorMin = p.anchorMax = p.pivot = new Vector2(0, 1);
                MysTween.Move(p, Vector2.zero, 0.25f, null, PW / 240f);
                p.sizeDelta = new Vector2(240, 220);
                var ptr = p.GetComponent<ArcPointer>(); if (ptr) UnityEngine.Object.Destroy(ptr);
                p.name = "Placed";
                foreach (var g in p.GetComponentsInChildren<Graphic>()) g.raycastTarget = false;     // taps reach the slot under it
                placed++; if (slotWords) slotWords.enabled = false;
                SidAudio.Play("place", 0.6f, true);
                MysUI.Sparkle(right, SX + PW / 2, SY + PH / 2, 8);
                if (placed == 1) MysUI.Say(hint, "That's one half! Its other half is still in the pile.");
                if (placed == 2) allIn();
                return true;
            };
            foreach (var p in pieces)
            {
                var piece = p;
                Draggable(piece, () => piece && piece.name != "Placed" && !asking, e => Over(slot, e) && place(piece), () =>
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
                asking = true;
                foreach (var p in pieces) if (p && p.name != "Placed") { var cg = p.gameObject.AddComponent<CanvasGroup>(); cg.alpha = 0.4f; cg.blocksRaycasts = false; }
                dash.enabled = false;
                MysUI.Say(hint, "The label is whole again! And look: a bird is stamped right across the tear.");
                ArcFx.Pulse(slot, 0.03f, 4f);
                SidAudio.Play("chime_soft", 0.6f, true);
                SidUI.Clear(question);
                ArcUI.Txt(question, "Which bird is on the stamp?", 30, ArcUI.Display, MysUI.Navy, TextAnchor.MiddleCenter, 0, 0, 650, 48);
                float bx = 35;
                for (int i = 0; i < cs.birds.Length && i < 3; i++)
                {
                    int k = i;
                    var b = ArcUI.Btn(question, null, null, ArcUI.Look.Cream, bx, 58, 186, 150, 22, null, null, false);
                    var face = b.transform.Find("Face");
                    UnityEngine.Object.Destroy(face.Find("HStack").gameObject);
                    ArcUI.Img(face, SidMysteryArt.Bird(cs.birds[i]), Color.white, 33, 6, 120, 96);
                    ArcUI.Txt(face, SidMysteryArt.BirdName(cs.birds[i]), 21, ArcUI.Heavy, MysUI.Navy, TextAnchor.MiddleCenter, 0, 102, 186, 34);
                    ArcFx.Pop(b, 0.3f, i * 0.1f);
                    if (k == cs.rightBird) rightBird = b;
                    b.onClick.AddListener(() =>
                    {
                        if (k != cs.rightBird) { SidAudio.Play("ui_error", 0.4f, true); ArcFx.Shake(b, 0.3f); MysUI.Say(hint, "Compare the details: long legs? A long beak? Wings spread wide?"); return; }
                        MysUI.Say(hint, cs.labelHint);
                        Share(s, root, MysRole.Observer, cs.observer.evidence, cs.observer.evidenceNote, SidMysteryArt.Bird(cs.birds[cs.rightBird]), k.ToString());
                    });
                    bx += 197;
                }
            };

            MysAuto.Step = () =>
            {
                if (!s.Alive) return;
                if (placed < 2) { var p = pieces.FirstOrDefault(x => x && (x.name == "Left piece" || x.name == "Right piece")); if (p) place(p); return; }
                if (rightBird) rightBird.onClick.Invoke();
            };
        }

        // ================================================================================================ Interviewer
        /// <summary>A word with the witness: three questions (one asks for a fact), then the collection slip they hand
        /// over, where the detail that matters has to be spotted.</summary>
        public static void Interview()
        {
            var cs = SidMystery.Case; if (cs == null) return;
            var lead = cs.interviewer;
            var tint = MysRoles.Tint(MysRole.Interviewer);
            var s = MysScreen.Open("interview");
            var root = MysUI.Scene(s, "market", 1);
            // the witness
            var face = MysUI.Portrait(root, SidMysteryArt.PortraitOf(lead.npcModel), lead.npc, tint, 350, 400, 430);
            ArcFx.Pop(face, 0.35f);
            var tag = MysUI.Pill(root, 350 - 230, 610, 460, 66, tint, Color.white, "Name");
            ArcUI.Fit(ArcUI.Txt(tag.transform, lead.npc + " · " + lead.npcRole, 30, ArcUI.Display, Color.white, TextAnchor.MiddleCenter, 20, 0, 420, 64), 16);
            // what they say
            const float RX = 730, RW = 1080;
            var bubble = MysUI.Panel(root, RX, 150, RW, 250, null, null, MysUI.Sky);
            var tail = ArcUI.Img(root, SidMini.Triangle(), MysUI.Sky, RX - 34, 250, 50, 50); tail.rectTransform.localEulerAngles = new Vector3(0, 0, 90);
            var asked = ArcUI.Txt(bubble, "", 22, ArcUI.Heavy, MysUI.NavySoft, TextAnchor.MiddleLeft, 44, 26, RW - 88, 34, "Asked");
            var reply = ArcUI.Txt(bubble, "", 32, ArcUI.Bold, MysUI.Navy, TextAnchor.UpperLeft, 44, 70, RW - 88, 160, "Reply");
            ArcUI.Fit(reply, 22);
            var ask = MysUI.Panel(root, RX, 440, RW, 300, "Ask a Question", "note", null, tint);
            var qbox = ArcUI.Box(ask, "Questions", 0, 0, RW, 300);
            var hint = MysUI.Hint(root, "Only you can ask " + lead.npc + ". Choose a question!");
            var tried = new bool[cs.questions.Length];
            bool busy = true; int stage = 0;             // 0 questions, 1 the slip, 2 sharing
            Button rightQ = null, rightLine = null;
            Action drawQuestions = null;

            void Slip()
            {
                stage = 1;
                UnityEngine.Object.Destroy(ask.gameObject);
                var p = MysUI.Panel(root, RX, 440, RW, 300, "The Collection Slip", "note", null, tint);
                var slip = ArcUI.Panel(p, SidUI.Hex("#FFFDF0"), 40, 46, 470, 236, SidUI.Round, "Slip");
                var so = slip.gameObject.AddComponent<Outline>(); so.effectColor = MysUI.Tan; so.effectDistance = new Vector2(2, -2);
                slip.rectTransform.localEulerAngles = new Vector3(0, 0, -2);
                ArcUI.Txt(slip.transform, "COLLECTION SLIP", 18, ArcUI.Heavy, SidMysteryArt.Red, TextAnchor.MiddleLeft, 24, 10, 300, 30);
                ArcUI.Panel(slip.transform, ArcUI.A(SidMysteryArt.Red, 0.5f), 24, 40, 422, 3, null, "Rule").sprite = null;
                var lines = (cs.slipText ?? "").Split('\n').Where(l => l.Trim().Length > 0).Take(4).ToList();
                for (int i = 0; i < lines.Count; i++)
                {
                    string line = lines[i]; bool right = line.Contains(cs.AnswerTime);
                    var b = ArcUI.Hit(slip.transform, null, 16, 50 + i * 45, 438, 42, "Slip line " + i);
                    b.gameObject.AddComponent<SidHover>();
                    ArcUI.Fit(ArcUI.Txt(b.transform, line, 27, SidUI.Hand ?? ArcUI.Bold, SidMysteryArt.Navy, TextAnchor.MiddleLeft, 12, 0, 414, 42), 16);
                    if (right) rightLine = b;
                    b.onClick.AddListener(() =>
                    {
                        if (stage != 1) return;
                        if (!right) { SidAudio.Play("ui_error", 0.4f, true); ArcFx.Shake(b, 0.3f); MysUI.Say(hint, "Good to know, but it isn't a time. When did the parcel leave?"); return; }
                        stage = 2;
                        var ring = ArcUI.Img(b.transform, SidUI.Ring, SidMysteryArt.Red, -6, -6, 450, 54, false); ring.type = Image.Type.Sliced;
                        ArcFx.Pop(ring, 0.3f);
                        MysUI.Sparkle(slip.transform, 235, 70 + lines.IndexOf(line) * 45, 12);
                        SidAudio.Play("chime_soft", 0.6f, true);
                        MysUI.Say(hint, lead.npc + "'s statement and the slip agree: " + cs.AnswerTime + ". That's a fact we can use!");
                        MysAnim.Later(root, 0.9f, () => Share(s, root, MysRole.Interviewer, cs.interviewer.evidence, cs.interviewer.evidenceNote, null, cs.rightQuestion.ToString()));
                    });
                }
                ArcUI.Txt(p, "Which detail tells us <color=#D9534F>when</color> the parcel left?", 32, ArcUI.Display, MysUI.Navy, TextAnchor.MiddleLeft, 560, 60, RW - 600, 120);
                ArcUI.Txt(p, "Tap it on the slip.", 25, ArcUI.Body, MysUI.Ink, TextAnchor.MiddleLeft, 560, 186, RW - 600, 40);
                ArcFx.Pop(slip, 0.4f);
                SidAudio.Play("paper", 0.6f, true);
                MysUI.Say(hint, "A written record! Read it carefully.");
            }

            drawQuestions = () =>
            {
                if (!ask) return;
                SidUI.Clear(qbox);
                for (int i = 0; i < cs.questions.Length; i++)
                {
                    int k = i;
                    var b = ArcUI.Btn(qbox, cs.questions[i].ask, () =>
                    {
                        if (busy || stage != 0) return;
                        busy = true; tried[k] = true;
                        foreach (var other in qbox.GetComponentsInChildren<Button>()) ArcUI.Enable(other, false);
                        asked.text = "You asked: “" + cs.questions[k].ask + "”";
                        MysTyper.On(reply, cs.questions[k].reply, () =>
                        {
                            MysAnim.Later(root, 0.5f, () =>
                            {
                                busy = false;
                                if (k == cs.rightQuestion) { Slip(); return; }
                                MysUI.Say(hint, lead.hint);
                                drawQuestions();
                            });
                        }, 2);
                    }, ArcUI.Look.Cream, 110, 48 + i * 82, RW - 150, 72, 28, null, null);
                    var badge = ArcUI.Panel(qbox, tried[i] ? SidUI.Hex("#CFC6B8") : tint, 30, 52 + i * 82, 64, 64, SidUI.Circle, "Letter");
                    ArcUI.Txt(badge.transform, ((char)('A' + i)).ToString(), 32, ArcUI.Display, Color.white, TextAnchor.MiddleCenter, 0, 0, 64, 64);
                    var label = b.transform.Find("Face/HStack/Label")?.GetComponent<Text>(); if (label) label.alignment = TextAnchor.MiddleLeft;
                    if (tried[i]) ArcUI.Enable(b, false);
                    if (k == cs.rightQuestion) rightQ = b;
                }
            };

            MysTyper.On(reply, cs.interviewIntro, () => { busy = false; }, 2);
            drawQuestions();
            MysAuto.Step = () =>
            {
                if (!s.Alive) return;
                var ty = reply ? reply.GetComponent<MysTyper>() : null; if (ty && !ty.Finished) { ty.Finish(); return; }
                if (stage == 0) { if (!busy && rightQ) rightQ.onClick.Invoke(); }
                else if (stage == 1 && rightLine) rightLine.onClick.Invoke();
            };
        }

        // ================================================================================================ Analyst
        /// <summary>The dispatch grid: four shuffled slips, each with a time and a bird; rows are times, columns birds.
        /// In a team of two each investigator places two of them.</summary>
        public static void Dispatch()
        {
            var cs = SidMystery.Case; if (cs == null || SidMystery.Team == null) return;
            var lead = cs.analyst;
            var tint = MysRoles.Tint(MysRole.Analyst);
            var s = MysScreen.Open("dispatch", null, true);
            var root = MysUI.Scene(s, "plaza", 1);
            var tray = MysUI.Panel(root, 40, 150, 640, 590, lead.npc + "'s Shuffled Slips", "note", SidUI.Hex("#F6EBD8"), tint);
            var gridP = MysUI.Panel(root, 710, 150, 1100, 590, "The Dispatch Grid", "puzzle", null, tint);
            const float CX = 160, CW = 450, CH = 240, GAP = 14, HY = 64, GX = 13, GY = 26;
            var cells = new RectTransform[4];
            var rowHeads = new Image[2]; var colHeads = new Image[2];
            for (int col = 0; col < 2; col++)
            {
                var hd = ArcUI.Panel(gridP, Color.white, GX + CX + col * (CW + GAP), GY + 6, CW, HY - 12, SidUI.Pill, "Bird " + col);
                colHeads[col] = hd;
                ArcUI.Img(hd.transform, SidMysteryArt.Bird(cs.cols[col]), Color.white, 110, 2, 70, 48);
                ArcUI.Txt(hd.transform, SidMysteryArt.BirdName(cs.cols[col]), 30, ArcUI.Display, MysUI.Navy, TextAnchor.MiddleLeft, 190, 0, 240, 52);
            }
            for (int row = 0; row < 2; row++)
            {
                var hd = ArcUI.Panel(gridP, Color.white, GX, GY + HY + row * (CH + GAP), CX - 14, CH, SidUI.RoundLg, "Time " + row);
                rowHeads[row] = hd;
                ArcUI.Emoji(hd.transform, "stopwatch", (CX - 14) / 2, 84, 64);
                ArcUI.Txt(hd.transform, cs.times[row], 36, ArcUI.Display, SidMysteryArt.Red, TextAnchor.MiddleCenter, 0, 126, CX - 14, 56);
                for (int col = 0; col < 2; col++)
                {
                    var cell = ArcUI.Box(gridP, "Cell " + (row * 2 + col), GX + CX + col * (CW + GAP), GY + HY + row * (CH + GAP), CW, CH);
                    var d = ArcUI.Img(cell, SidArcadeArt.DashedBox(), MysUI.Tan, 0, 0, CW, CH, false); d.type = Image.Type.Sliced;
                    cells[row * 2 + col] = cell;
                }
            }
            var hint = MysUI.Hint(root, SidMystery.Team.Two
                ? "You place two slips, " + (SidMystery.Team.members.FirstOrDefault(m => m.key != SidMystery.MyKey)?.name ?? "your partner") + " places the other two. Time picks the row, bird picks the column."
                : "Drag each slip to the row of its time and the column of its bird.", W - 60 - 260);
            var slipsArea = ArcUI.Box(root, "Slips", 0, 0, W, H);
            int hintStage = 0; int hintFor = -1; int selected = -1;
            var slipRects = new RectTransform[4]; var slipOwners = new string[4]; var slipHomes = new Vector2[4];
            var order = Enumerable.Range(0, 4).OrderBy(i => (SidMystery.Team.id.GetHashCode() ^ (i * 7919)) & 0xffff).ToList();

            RectTransform SlipCard(Transform parent, int i, float x, float y, float w, float h)
            {
                var card = ArcUI.CardPanel(parent, x, y, w, h, SidUI.Hex("#FFFDF4"), false, "Slip " + i);
                var r = card.rectTransform;
                ArcUI.Panel(r, ArcUI.A(SidMysteryArt.Red, 0.85f), 0, 0, w, 12, SidUI.RoundLg, "Strip");
                float half = (w - 42) / 2;
                var timeBg = ArcUI.Panel(r, ArcUI.A(SidMysteryArt.Red, 0.12f), 14, 26, half, 62, SidUI.Round, "Time");
                ArcUI.Txt(timeBg.transform, cs.times[i / 2], 34, ArcUI.Display, SidMysteryArt.Red, TextAnchor.MiddleCenter, 0, 0, half, 62);
                var birdBg = ArcUI.Panel(r, ArcUI.A(SidMysteryArt.Navy, 0.1f), 28 + half, 26, half, 62, SidUI.Round, "Bird");
                ArcUI.Img(birdBg.transform, SidMysteryArt.Bird(cs.cols[i % 2]), Color.white, 4, 6, half * 0.42f, 50);
                ArcUI.Fit(ArcUI.Txt(birdBg.transform, SidMysteryArt.BirdName(cs.cols[i % 2]), 20, ArcUI.Heavy, SidMysteryArt.Navy, TextAnchor.MiddleLeft, 8 + half * 0.42f, 0, half * 0.58f - 12, 62), 11);
                var place = ArcUI.Txt(r, cs.cells[i].placeName, 26, ArcUI.Bold, MysUI.Ink, TextAnchor.MiddleLeft, 18, 96, w - 36, h - 96 - 66);
                ArcUI.Fit(place, 15);
                ArcUI.Badge(r, "gift", "Crate " + cs.cells[i].crate, 16, h - 60, 170, 46);
                return r;
            }

            Action draw = null;
            Func<int, int, RectTransform, bool> tryPlace = null;
            draw = () =>
            {
                if (!s.Alive) return;
                var t = SidMystery.Team; if (t == null) return;
                for (int i = 0; i < 4; i++)
                {
                    bool placed = (t.slips & (1 << i)) != 0;
                    var filled = cells[i].Find("Filled");
                    if (placed && !filled)
                    {
                        var f = SlipCard(cells[i], i, 6, 6, CW - 12, CH - 12); f.name = "Filled"; ArcFx.Pop(f, 0.25f);
                        MysUI.Sparkle(cells[i], CW / 2, CH / 2, 6);
                    }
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
                        var r = SlipCard(slipsArea, i, 40 + 26 + (n % 2) * 300, 150 + 60 + (n / 2) * 262, 286, 246);
                        r.localEulerAngles = new Vector3(0, 0, (n % 2 == 0 ? -3 : 2));
                        slipRects[i] = r; slipOwners[i] = owner?.key ?? ""; slipHomes[i] = r.anchoredPosition;
                        if (!mine)
                        {
                            var cg = r.gameObject.AddComponent<CanvasGroup>(); cg.alpha = 0.6f; cg.blocksRaycasts = false;
                            var tag = ArcUI.Panel(r, tint, 43, 100, 200, 44, SidUI.Pill, "Theirs");
                            ArcUI.Fit(ArcUI.Txt(tag.transform, (owner?.name ?? "Analyst") + "'s slip", 20, ArcUI.Heavy, Color.white, TextAnchor.MiddleCenter, 8, 0, 184, 44), 10);
                        }
                        else
                        {
                            int k = i; var rr = r;
                            Draggable(r, () => (SidMystery.Team?.slips & (1 << k)) == 0, e =>
                            {
                                int target = -1;
                                for (int ci = 0; ci < 4; ci++) if (Over(cells[ci], e)) target = ci;
                                return tryPlace(k, target, rr);
                            }, () => { selected = k; foreach (var sr in slipRects) if (sr) sr.localScale = Vector3.one; rr.localScale = Vector3.one * 1.07f; });
                        }
                    }
                    n++;
                }
                if (t.slips == 15 && !root.Find("Complete"))
                {
                    var mark = ArcUI.Box(root, "Complete", 0, 0, 1, 1);
                    MysUI.Say(hint, "The grid is complete! Four possible destinations… and not one of them names the compass.");
                    MysUI.Sparkle(gridP, 550, 300, 18);
                    if (SidMystery.Has(MysRole.Analyst) && !MysRoles.Has(t.clues, MysRole.Analyst))
                        MysAnim.Later(root, 0.9f, () => Share(s, root, MysRole.Analyst, cs.analyst.evidence, cs.analyst.evidenceNote, null));
                    else MysAnim.Later(root, 1.6f, () => { if (s.Alive) s.Close(); });
                }
            };

            tryPlace = (slip, cell, r) =>
            {
                if (cell < 0) return false;
                if (cell != slip)
                {
                    SidAudio.Play("ui_error", 0.4f, true);
                    bool rowOk = cell / 2 == slip / 2, colOk = cell % 2 == slip % 2;
                    MysUI.Say(hint, !rowOk && !colOk ? "Neither the time nor the bird match that square." : !rowOk ? "Right bird, wrong time: check the row." : "Right time, wrong bird: check the column.");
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
                int now = SidMystery.Team.SlipCount + 1;
                if (now < 4) MysUI.Say(hint, "That's it! " + now + " of 4 slips in place.");
                hintStage = 0; hintFor = -1;
                return true;
            };

            for (int ci = 0; ci < 4; ci++)
            {
                int cell = ci;
                ArcUI.Hit(cells[ci], () =>
                {
                    if (selected < 0 || !slipRects[selected]) return;
                    var r = slipRects[selected]; int k = selected; selected = -1; r.localScale = Vector3.one;
                    tryPlace(k, cell, r);
                }, 0, 0, CW, CH, "Tap target");
            }

            ArcUI.Btn(root, "Hint", () =>
            {
                var t = SidMystery.Team; if (t == null) return;
                int next = order.FirstOrDefault(i => (t.slips & (1 << i)) == 0 && t.SlipOwner(i)?.key == SidMystery.MyKey);
                if ((t.slips & (1 << next)) != 0 || t.SlipOwner(next)?.key != SidMystery.MyKey) { MysUI.Say(hint, "Your slips are all in place!"); return; }
                if (hintFor != next) { hintFor = next; hintStage = 0; }
                hintStage++;
                var r = slipRects[next];
                if (hintStage == 1) { MysUI.Say(hint, "This slip left at " + cs.times[next / 2] + ". Find that row on the grid."); if (r) ArcFx.Shake(r.Find("Time"), 0.4f); ArcFx.Shake(rowHeads[next / 2], 0.5f); }
                else { MysUI.Say(hint, "Its bird is the " + SidMysteryArt.BirdName(cs.cols[next % 2]) + ". Now find that column."); if (r) ArcFx.Shake(r.Find("Bird"), 0.4f); ArcFx.Shake(colHeads[next % 2], 0.5f); }
                SidAudio.Play("chime_soft", 0.4f, true);
            }, ArcUI.Look.Hint, W - 30 - 236, H - 30 - 92, 236, 80, 28, "question");

            Action redraw = null;
            redraw = () => { if (!s.Alive) { SidMystery.Changed -= redraw; return; } draw(); };
            SidMystery.Changed += redraw;
            draw();
            MysAuto.Step = () =>
            {
                if (!s.Alive) return;
                var t = SidMystery.Team; if (t == null) return;
                for (int i = 0; i < 4; i++)
                    if ((t.slips & (1 << i)) == 0 && t.SlipOwner(i)?.key == SidMystery.MyKey && slipRects[i]) { tryPlace(i, i, slipRects[i]); return; }
            };
        }
    }
}
