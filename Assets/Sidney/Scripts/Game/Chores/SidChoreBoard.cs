using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace SidneyHarbor.Game
{
    /// <summary>The chore board on the wall of your home.  Walking up to it and pressing E opens it full screen: today's
    /// chores pinned to the cork as paper notes (<see cref="SidChores"/>).  Clicking a note shows how the chore works
    /// with Start / Not now; Start plays it right there in 2D (the web chore, rebuilt natively) with the chore board's
    /// frame around it — back to the board, the hint line and its progress meter, Exit.  Finishing shows "Chore done!"
    /// and ticks the note off; leaving part-way asks first and loses that try (a running washer can be left running).
    /// "All chores" shows the whole collection for practice.  Esc closes whatever is on top; on the board it closes it.</summary>
    public class SidChoreBoard : SidMini
    {
        public const float SW = 1920, SH = 1080;
        SidInteractable spot;
        RectTransform screen, boardView, gameView, gameStage;
        Text hintT, stepT, badgeT;
        Image meterFill, stepDot;
        RectTransform badgeP;
        Button exitBtn, backBtn;
        ChoreGame game;
        ChoreEntry gameEntry;
        GameObject modal; string introId;
        bool showAll, leaveAsked;
        readonly List<(float at, Action a)> timers = new List<(float, Action)>();
        readonly List<(RectTransform rt, ChoreEntry e)> notes = new List<(RectTransform, ChoreEntry)>();

        public static SidChoreBoard Current => Active as SidChoreBoard;
        public static bool IsOpen => Current;
        public ChoreGame Game => game;
        public bool InGame => game != null;

        public static SidChoreBoard Open(SidInteractable at)
        {
            if (Active) return null;
            var b = new GameObject("Chore board").AddComponent<SidChoreBoard>();
            b.Show(at);
            return b;
        }

        void Show(SidInteractable at)
        {
            spot = at;
            SidGame.I.SetMode(SidGame.GameMode.Minigame);
            Active = this;
            var bg = SidUI.Panel(SidUI.RootRT, SidUI.Hex("#2E2620"), null, "Chore board screen");
            bg.sprite = null; bg.raycastTarget = true;
            root = ((RectTransform)bg.transform).Fill();
            root.SetAsLastSibling();
            screen = ArcFit.Make(root, new Vector2(SW, SH), "Screen", 2.2f);
            ArcUI.Img(screen, ChoreArt.Gradient(SidUI.Hex("#F3E7D3"), SidUI.Hex("#E2CDAE")), Color.white, 0, 0, SW, SH, false).name = "Wall";
            boardView = ArcUI.Box(screen, "Board", 0, 0, SW, SH);
            gameView = ArcUI.Box(screen, "Chore", 0, 0, SW, SH);
            gameView.gameObject.SetActive(false);
            BuildBoard();
            SidGame.EscapeHandlers.Add(OnEscape);
            SidChores.Changed += OnChoresChanged;
            SidAudio.Play("paper", 0.6f, true);
            running = true;
        }

        void OnChoresChanged() { if (running && game == null && modal == null && boardView && boardView.gameObject.activeSelf) BuildBoard(); }

        // ================================================================== the board
        void BuildBoard()
        {
            SidUI.Clear(boardView);
            notes.Clear();
            chipLive = null;
            var today = SidChores.Today();
            int done = SidChores.DoneCount, total = today.Count;
            var s = SidSave.State;

            // the frame and the cork
            ArcUI.Shadow(boardView, 70, 40, SW - 140, 880, 0.35f, 26);
            ArcUI.Panel(boardView, SidUI.Hex("#6E4527"), 70, 46, SW - 140, 880, SidUI.RoundLg, "Frame lip");
            ArcUI.Panel(boardView, SidUI.Hex("#9C6638"), 70, 40, SW - 140, 874, SidUI.RoundLg, "Frame");
            var cork = ArcUI.Img(boardView, ChoreArt.Cork(), Color.white, 100, 70, SW - 200, 814, false);
            cork.type = Image.Type.Tiled; cork.pixelsPerUnitMultiplier = 1.4f; cork.name = "Cork";
            ArcUI.Img(boardView, SidArcadeArt.Vignette(), new Color(1, 1, 1, 0.35f), 100, 70, SW - 200, 814, false).name = "Cork shade";

            // header note: the day and how far along you are
            var head = ArcUI.Box(boardView, "Header", SW / 2 - 470, 92, 940, 170);
            head.localRotation = Quaternion.Euler(0, 0, 0.6f);
            ArcUI.Shadow(head, 0, 0, 940, 170, 0.22f, 12);
            ArcUI.Panel(head, SidUI.Hex("#FFFBEF"), 0, 0, 940, 170, SidUI.Round, "Paper");
            ArcUI.Emoji(head, "round_pushpin", 470, 4, 58).name = "Pin";
            bool all = SidChores.AllDone;
            ArcUI.Txt(head, all ? "All done for today!" : "Today's chores", 58, ArcUI.Display, ArcUI.Ink, TextAnchor.MiddleCenter, 20, 22, 900, 70, "Title");
            ArcUI.Txt(head, s.TownDate + "  ·  a new list each day", 24, ArcUI.Bold, ArcUI.InkSoft, TextAnchor.MiddleCenter, 20, 88, 900, 34, "Day");
            var bar = ArcUI.Bar(head, 250, 130, 300, 18, ArcUI.Good, total == 0 ? 0 : done / (float)total, SidUI.Hex("#EEE2D2"));
            ArcUI.Txt(head, done + " / " + total + " done", 24, ArcUI.Heavy, ArcUI.SageDark, TextAnchor.MiddleLeft, 570, 120, 200, 38, "Count");
            if (all) { ArcUI.Emoji(head, "party", 80, 70, 84); ArcUI.Emoji(head, "sparkles", 860, 70, 74); }

            if (!showAll)
            {
                float w = 296, h = 400, gap = 34, x0 = SW / 2 - (today.Count * w + (today.Count - 1) * gap) / 2;
                float[] tilt = { -2.5f, 1.8f, -1f, 2.6f, -1.8f };
                for (int i = 0; i < today.Count; i++)
                    Note(today[i], x0 + i * (w + gap), 330 + (i % 2) * 18, w, h, tilt[i % tilt.Length], true);
                if (today.Count == 0) ArcUI.Txt(boardView, "No chores today. Enjoy the day!", 36, ArcUI.Heading, Color.white, TextAnchor.MiddleCenter, 0, 480, SW, 60);
            }
            else
            {
                var list = SidChoreCatalog.All;
                float w = 206, h = 268, gx = 18, gy = 22, cols = 7, x0 = SW / 2 - (cols * w + (cols - 1) * gx) / 2;
                for (int i = 0; i < list.Count; i++)
                {
                    int c = i % (int)cols, r = i / (int)cols;
                    Note(list[i], x0 + c * (w + gx), 290 + r * (h + gy), w, h, ((i * 37) % 7 - 3) * 0.6f, false);
                }
            }

            // footer
            var close = ArcUI.Btn(boardView, "Close board", Quit, ArcUI.Look.Coral, 70, 960, 300, 80, 30, "cross");
            close.name = "Button Close";
            var toggle = ArcUI.Btn(boardView, showAll ? "Today's list" : "All chores", () => { showAll = !showAll; SidAudio.Play("paper", 0.5f, true); BuildBoard(); },
                ArcUI.Look.Cream, SW - 370, 960, 300, 80, 28, showAll ? "left" : "menu");
            toggle.name = "Button All chores";
            ArcUI.Txt(boardView, showAll ? "Practice any chore. Only today's notes tick off." : "Click a note to start a chore.",
                26, ArcUI.Bold, ArcUI.InkSoft, TextAnchor.MiddleCenter, 400, 960, SW - 800, 80, "Footer hint");
        }

        void Note(ChoreEntry e, float x, float y, float w, float h, float rot, bool big)
        {
            bool today = SidChores.IsToday(e.id), done = SidChores.IsDone(e.id);
            var rt = ArcUI.Box(boardView, "Note " + e.id, x, y, w, h);
            rt.pivot = new Vector2(0.5f, 0.5f); rt.anchoredPosition = new Vector2(x + w / 2, -(y + h / 2));
            rt.localRotation = Quaternion.Euler(0, 0, -rot);
            ArcUI.Shadow(rt, 0, 0, w, h, 0.28f, 14);
            var paper = ArcUI.Panel(rt, done ? SidUI.Hex("#F4F1E6") : SidUI.Hex("#FFFDF5"), 0, 0, w, h, SidUI.Round, "Paper");
            ArcUI.Panel(rt, e.color, 0, 0, w, big ? 16 : 12, SidUI.Round, "Band");
            float u = big ? 1 : 0.7f;
            ArcUI.Emoji(rt, today && !showAll || big ? "pushpin" : "round_pushpin", w / 2, 6, 52 * u).name = "Pin";
            var icon = Emo(rt, e.emoji, w / 2, 112 * u + 6, 120 * u);
            ArcUI.Fit(ArcUI.Txt(rt, e.title, (int)(34 * u), ArcUI.Heading, ArcUI.Ink, TextAnchor.MiddleCenter, 12, 186 * u + 4, w - 24, 48 * u, "Title"), 14);
            if (big) ArcUI.Txt(rt, e.blurb, 22, ArcUI.Body, ArcUI.InkSoft, TextAnchor.UpperCenter, 22, 246, w - 44, 70, "Blurb");

            // the status chip at the bottom
            string chip; Color chipC; string chipIcon = null;
            var wash = SidChores.Laundry;
            if (e.id == "laundry" && wash.Active)
            {
                double left = SidChores.LaundrySecondsLeft();
                chip = left > 0 ? "Washing " + SidChores.Clock(left) : "Ready to unload"; chipC = left > 0 ? SidUI.Sea : ArcUI.Warn;
            }
            else if (done) { chip = "Done"; chipC = ArcUI.Good; chipIcon = "check"; }
            else if (today) { chip = "To do"; chipC = Color.Lerp(e.color, Color.black, 0.18f); }
            else { chip = "Practice"; chipC = SidUI.Hex("#B8A894"); }
            float cw = big ? 170 : 150, ch = big ? 50 : 40;
            var c = ArcUI.Panel(rt, chipC, w / 2 - cw / 2, h - ch - (big ? 22 : 14), cw, ch, SidUI.Pill, "Chip");
            if (chipIcon != null) ArcUI.Icon(c.transform, chipIcon, Color.white, 30, ch / 2, ch * 0.55f);
            ArcUI.Fit(ArcUI.Txt(c.transform, chip, (int)(ch * 0.46f), ArcUI.Heavy, Color.white, TextAnchor.MiddleCenter, chipIcon != null ? 34 : 8, 0, cw - (chipIcon != null ? 42 : 16), ch), 12);
            if (e.id == "laundry" && wash.Active) chipLive = c.GetComponentInChildren<Text>();
            if (today && showAll) { var tag = ArcUI.Panel(rt, ArcUI.Gold, w - 82, 20, 72, 30, SidUI.Pill, "Today"); ArcUI.Txt(tag.transform, "Today", 17, ArcUI.Heavy, SidUI.Hex("#5A3A0A"), TextAnchor.MiddleCenter, 0, 0, 72, 30); }
            if (done)
            {
                var stamp = ArcUI.Box(rt, "Done stamp", w / 2 - 70, 70 * u, 140, 140);
                var ring = ArcUI.Img(stamp, ChoreArt.Ring(0.14f), ArcUI.A(ArcUI.Good, 0.85f), 0, 0, 140 * u, 140 * u, false);
                ArcUI.Icon(stamp, "check", ArcUI.A(ArcUI.Good, 0.9f), 70 * u, 70 * u, 90 * u);
                stamp.localRotation = Quaternion.Euler(0, 0, 12);
                icon.color = new Color(1, 1, 1, 0.45f);
            }
            var hit = ArcUI.Hit(rt, () => Intro(e), 0, 0, w, h, "Open " + e.id);
            var p = ArcPointer.On(hit);
            p.enter = () => { if (rt) { rt.localScale = Vector3.one * 1.04f; rt.SetAsLastSibling(); SidAudio.Hover(); } };
            p.exit = () => { if (rt) rt.localScale = Vector3.one; };
            notes.Add((rt, e));
        }
        Text chipLive;

        /// <summary>A chore emoji centred on (cx, cy).</summary>
        static Image Emo(Transform parent, string name, float cx, float cy, float size)
        {
            var i = ArcUI.Img(parent, ChoreArt.Emoji(name), Color.white, 0, 0, size, size);
            i.rectTransform.CC(cx, cy, size, size); i.name = "Emoji " + name;
            return i;
        }

        // ================================================================== start card
        void Intro(ChoreEntry e)
        {
            if (!running || game != null) return;
            CloseModal();
            introId = e.id;
            SidAudio.Play("paper", 0.5f, true);
            bool today = SidChores.IsToday(e.id), done = SidChores.IsDone(e.id);
            float w = 860, h = 640;
            var card = ArcUI.Modal(screen, w, h, out modal, CloseModal, "Start card");
            ArcUI.Panel(card, e.color, 0, 0, w, 18, SidUI.Round, "Band");
            var em = Emo(card, e.emoji, 120, 120, 150); ArcFx.Bob(em, 5, 0.5f);
            ArcUI.Fit(ArcUI.Txt(card, e.title, 52, ArcUI.Display, ArcUI.Ink, TextAnchor.MiddleLeft, 230, 52, w - 270, 70, "Title"), 26);
            string tag = !today ? "Practice: not on today's list" : done ? "Done today. Play it again for fun!" : "On today's list";
            var tc = !today ? SidUI.Hex("#B8A894") : done ? ArcUI.Good : Color.Lerp(e.color, Color.black, 0.18f);
            var chip = ArcUI.Panel(card, tc, 230, 130, 22 + tag.Length * 13.5f, 44, SidUI.Pill, "Tag");
            ArcUI.Txt(chip.transform, tag, 21, ArcUI.Heavy, Color.white, TextAnchor.MiddleCenter, 0, 0, 22 + tag.Length * 13.5f, 44);
            float y = 222;
            for (int i = 0; i < e.how.Length; i++)
            {
                var row = ArcUI.Panel(card, SidUI.Hex("#FBF1E0"), 60, y, w - 120, 86, SidUI.RoundLg, "Step " + (i + 1));
                var dot = ArcUI.Panel(row.transform, e.color, 18, 17, 52, 52, SidUI.Circle, "Number");
                ArcUI.Txt(dot.transform, (i + 1).ToString(), 28, ArcUI.Display, Color.white, TextAnchor.MiddleCenter, 0, 0, 52, 52);
                ArcUI.Fit(ArcUI.Txt(row.transform, e.how[i], 27, ArcUI.Bold, ArcUI.Ink, TextAnchor.MiddleLeft, 90, 0, w - 230, 86), 16);
                ArcFx.Pop(row, 0.28f, 0.05f + i * 0.06f);
                y += 98;
            }
            var no = ArcUI.Btn(card, "Not now", CloseModal, ArcUI.Look.Cream, w / 2 - 330, h - 112, 300, 80, 28);
            no.name = "Button Not now";
            var go = ArcUI.Btn(card, "Start", () => Launch(e), ArcUI.Look.Sage, w / 2 + 30, h - 112, 300, 80, 30, "play");
            go.name = "Button Start";
        }

        void CloseModal()
        {
            if (modal) Destroy(modal);
            modal = null;
            leaveAsked = false;
        }

        // ================================================================== playing a chore
        /// <summary>Starts a chore on this screen.</summary>
        public bool Launch(ChoreEntry e)
        {
            if (e == null || !running) return false;
            CloseModal();
            StopGame();
            SidAudio.Play("ui_open", 0.6f, true);
            boardView.gameObject.SetActive(false);
            gameView.gameObject.SetActive(true);
            SidUI.Clear(gameView);

            // top bar: back to the board, the chore's name, Exit
            var bar = ArcUI.Panel(gameView, ArcUI.A(SidUI.Hex("#FFF9EE"), 0.96f), 0, 0, SW, 104, null, "Top bar"); bar.sprite = null;
            ArcUI.Panel(gameView, e.color, 0, 100, SW, 6, null, "Trim").sprite = null;
            backBtn = ArcUI.Btn(gameView, "Chore board", () => AskLeave(false), ArcUI.Look.Cream, 30, 16, 300, 72, 27, "left");
            backBtn.name = "Button Chore board";
            Emo(gameView, e.emoji, SW / 2 - 18 - e.title.Length * 13, 52, 64);
            ArcUI.Txt(gameView, e.title, 48, ArcUI.Display, ArcUI.Ink, TextAnchor.MiddleCenter, 420, 12, SW - 840, 80, "Title").rectTransform.anchoredPosition += new Vector2(26, 0);
            exitBtn = ArcUI.Btn(gameView, "Exit", () => AskLeave(true), ArcUI.Look.Coral, SW - 250, 16, 220, 72, 27, "cross");
            exitBtn.name = "Button Exit";

            // the hint line: step bubble, what to do, progress
            var status = ArcUI.Panel(gameView, ArcUI.Card, 40, 118, SW - 80, 74, SidUI.RoundLg, "Status");
            var o = status.gameObject.AddComponent<Outline>(); o.effectColor = ArcUI.Line; o.effectDistance = new Vector2(2, -2);
            stepDot = ArcUI.Panel(status.transform, e.color, 14, 9, 56, 56, SidUI.Circle, "Step");
            stepT = ArcUI.Txt(stepDot.transform, "1", 28, ArcUI.Display, Color.white, TextAnchor.MiddleCenter, 0, 0, 56, 56);
            hintT = ArcUI.Txt(status.transform, "", 29, ArcUI.Bold, ArcUI.Ink, TextAnchor.MiddleLeft, 88, 0, SW - 80 - 88 - 520, 74, "Hint");
            ArcUI.Fit(hintT, 16);
            badgeP = ArcUI.Panel(status.transform, SidUI.Hex("#F6EBD8"), SW - 80 - 540, 14, 190, 46, SidUI.Pill, "Badge").rectTransform;
            badgeT = ArcUI.Fit(ArcUI.Txt(badgeP, "", 21, ArcUI.Heavy, ArcUI.Ink, TextAnchor.MiddleCenter, 8, 0, 174, 46), 12);
            badgeP.gameObject.SetActive(false);
            meterFill = ArcUI.Bar(status.transform, SW - 80 - 330, 26, 300, 22, e.color, 0, SidUI.Hex("#EFE3D0"));

            gameStage = ArcUI.Box(gameView, "Stage", 40, 208, ChoreGame.W, ChoreGame.H);
            gameEntry = e;
            try
            {
                game = e.make();
                game.Host = this; game.Stage = gameStage; game.Entry = e;
                game.Build();
            }
            catch (Exception ex) { Debug.LogException(ex); Crashed(); }
            return true;
        }

        internal void SetHint(string t) { if (hintT) hintT.text = t ?? ""; }
        internal void SetStep(string t) { if (stepT) { stepT.text = t ?? ""; ArcUI.Fit(stepT, 14); } }
        internal void SetMeter(float v) { if (meterFill) ArcUI.SetBar(meterFill, v); }
        internal void SetBadge(string t)
        {
            if (!badgeP) return;
            badgeP.gameObject.SetActive(!string.IsNullOrEmpty(t));
            if (!badgeT) return;
            badgeT.text = t ?? "";
            float w = Mathf.Clamp(36 + (t ?? "").Length * 11.5f, 150, 520);
            badgeP.sizeDelta = new Vector2(w, 46); badgeP.anchoredPosition = new Vector2(SW - 80 - 350 - w, badgeP.anchoredPosition.y);
            badgeT.rectTransform.sizeDelta = new Vector2(w - 16, 46);
        }

        /// <summary>A chore that throws shows a friendly card instead of breaking the board.</summary>
        void Crashed()
        {
            try { game?.Dispose(); } catch { }
            game = null;
            if (!gameStage) return;
            SidUI.Clear(gameStage);
            var card = ArcUI.CardPanel(gameStage, ChoreGame.W / 2 - 380, ChoreGame.H / 2 - 190, 760, 380);
            ArcUI.Txt(card.transform, "Something slipped", 48, ArcUI.Display, ArcUI.Ink, TextAnchor.MiddleCenter, 40, 50, 680, 70);
            ArcUI.Txt(card.transform, "Start this chore again to try once more.", 27, ArcUI.Body, ArcUI.InkSoft, TextAnchor.MiddleCenter, 40, 130, 680, 50);
            var e = gameEntry;
            ArcUI.Btn(card.transform, "Try again", () => Launch(e), ArcUI.Look.Sage, 90, 240, 270, 76, 26, "restart");
            ArcUI.Btn(card.transform, "Chore board", ShowBoard, ArcUI.Look.Cream, 400, 240, 270, 76, 26, "left");
        }

        void StopGame()
        {
            if (game != null) { try { game.Dispose(); } catch (Exception ex) { Debug.LogException(ex); } }
            game = null;
            timers.Clear();
        }

        /// <summary>The chore was finished: tick its note and show the done card.</summary>
        internal void OnComplete(ChoreEntry e)
        {
            if (e == null) return;
            bool ticked = SidChores.MarkDone(e.id);
            SidAudio.Play("success", 0.75f, true);
            Later(0.75f, () => ShowDone(e, ticked));
        }

        void ShowDone(ChoreEntry e, bool ticked)
        {
            if (!running || game == null || gameEntry != e) return;
            SetMeter(1);
            int done = SidChores.DoneCount, total = SidChores.TodayCount;
            bool all = ticked && SidChores.AllDone;
            string body = all ? "That's every chore on today's list. Lovely work!"
                : ticked ? done + " of " + total + " chores done today."
                : SidChores.IsToday(e.id) ? "Already ticked off today. Nice practice!" : "A practice round: this one isn't on today's list.";
            ArcUI.Result(gameStage, e.title, "Chore done!", -1, "sparkles", body, null, out var r,
                ("Play again", () => Launch(e), ArcUI.Look.Cream, "restart"),
                ("Chore board", ShowBoard, ArcUI.Look.Sage, "left"));
            modal = r;
            if (all) ArcUI.Confetti(gameStage, 60);
        }

        /// <summary>Back to the board or out (Exit): a chore part-way asks first.</summary>
        void AskLeave(bool exit)
        {
            if (!running) return;
            if (game == null || game.IsCompleted) { if (exit) Quit(); else ShowBoard(); return; }
            if (leaveAsked) return;
            CloseModal();
            leaveAsked = true;
            bool keeps = game.KeepsRunning;
            var card = ArcUI.Dialog(gameStage, null, "Leave this chore?",
                keeps ? "The washer keeps going while you're away. Come back to the board to unload it." : "Your progress on this chore won't be saved.",
                out modal,
                (keeps ? "Keep watching" : "Keep going", CloseModal, ArcUI.Look.Sage, null),
                (keeps ? "Leave it running" : "Leave", () =>
                {
                    if (keeps) { try { game?.LeaveRunning(); } catch (Exception ex) { Debug.LogException(ex); } }
                    CloseModal();
                    if (exit) Quit(); else ShowBoard();
                }, ArcUI.Look.Coral, null));
            card.name = "Leave card";
        }

        /// <summary>"Chore board": back to the notes.</summary>
        public void ShowBoard()
        {
            if (!running) return;
            CloseModal();
            StopGame();
            gameEntry = null;
            if (gameView) { SidUI.Clear(gameView); gameView.gameObject.SetActive(false); }
            boardView.gameObject.SetActive(true);
            BuildBoard();
        }

        /// <summary>Runs <paramref name="a"/> after <paramref name="seconds"/> of real time (cancelled when the chore ends).</summary>
        public void Later(float seconds, Action a) { if (a != null) timers.Add((Time.unscaledTime + seconds, a)); }

        // ================================================================== frame
        float chipClock;
        void Update()
        {
            if (!running) return;
            // the board belongs to a home: if it went away (house moved, session ended), close
            if (!spot) { Shutdown(); return; }
            var es = EventSystem.current;
            if (es && es.currentSelectedGameObject && !es.currentSelectedGameObject.GetComponent<InputField>() && !SidSlideTour.Locked) es.SetSelectedGameObject(null);

            for (int i = 0; i < timers.Count; i++)
                if (Time.unscaledTime >= timers[i].at)
                {
                    var a = timers[i].a; timers.RemoveAt(i); i--;
                    try { a(); } catch (Exception ex) { Debug.LogException(ex); }
                }

            float dt = Mathf.Min(Time.unscaledDeltaTime, 0.1f);
            if (game != null)
            {
                try { game.Frame(dt); }
                catch (Exception ex) { Debug.LogException(ex); Crashed(); }
                return;
            }
            // the laundry note's clock
            if (chipLive && (chipClock -= dt) <= 0)
            {
                chipClock = 0.5f;
                double left = SidChores.LaundrySecondsLeft();
                if (left >= 0) chipLive.text = left > 0 ? "Washing " + SidChores.Clock(left) : "Ready to unload";
            }
        }

        /// <summary>Esc: a card on top closes; in a chore it asks to leave; on the board it falls through to the
        /// minigame route, which closes the board (<see cref="Quit"/>).</summary>
        bool OnEscape()
        {
            if (!running) return false;
            if (modal)
            {
                if (game != null && game.IsCompleted) { ShowBoard(); return true; }
                CloseModal(); return true;
            }
            if (game != null)
            {
                bool used = false;
                try { used = game.Escape(); } catch (Exception ex) { Debug.LogException(ex); }
                if (!used) AskLeave(false);
                return true;
            }
            if (showAll) { showAll = false; BuildBoard(); return true; }
            return false;
        }

        void Shutdown()
        {
            StopGame();
            SidGame.EscapeHandlers.Remove(OnEscape);
            SidChores.Changed -= OnChoresChanged;
            Close();
        }

        void OnDestroy() { SidGame.EscapeHandlers.Remove(OnEscape); SidChores.Changed -= OnChoresChanged; }

        /// <summary>Close the board and walk again.</summary>
        public override void Quit()
        {
            if (!running) return;
            Shutdown();
        }

        // ---- automated checks (SidChoreAudit): press the buttons as a player would ----
        internal int NoteCount => notes.Count;
        internal IEnumerable<string> NoteIds => notes.Select(n => n.e.id);
        internal bool ModalOpen => modal;
        internal RectTransform BoardView => boardView;
        internal void TestIntro(string id) => Intro(SidChoreCatalog.Get(id));
        /// <summary>Open a chore's start card (the HUD's list sends the player here for the chore they clicked).</summary>
        internal void Introduce(ChoreEntry e) { if (e != null) Intro(e); }
        /// <summary>Checks: the chore whose start card is open (null: none).</summary>
        internal string IntroOf => modal ? introId : null;
        internal bool TestStart() { var b = modal ? modal.GetComponentsInChildren<Button>().FirstOrDefault(x => x.name == "Button Start") : null; if (!b) return false; b.onClick.Invoke(); return true; }
        internal void TestBack() { if (backBtn) backBtn.onClick.Invoke(); }
        internal void TestExit() { if (exitBtn) exitBtn.onClick.Invoke(); }
        internal bool TestConfirmLeave() { var b = modal ? modal.GetComponentsInChildren<Button>().FirstOrDefault(x => x.name.StartsWith("Button Leave")) : null; if (!b) return false; b.onClick.Invoke(); return true; }
        internal bool TestToBoard() { var b = modal ? modal.GetComponentsInChildren<Button>().FirstOrDefault(x => x.name == "Button Chore board") : null; if (!b) return false; b.onClick.Invoke(); return true; }
        internal void TestToggleAll() { showAll = !showAll; BuildBoard(); }
    }
}
