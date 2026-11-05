using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace SidneyHarbor.Game
{
    /// <summary>Sitting at a Harbor Arcade cabinet (Part 2): the machine's screen fills the window with the shared
    /// minigame selection menu — every cabinet offers the same collection (<see cref="SidArcadeCatalog"/>).  Pick a game
    /// (mouse, or arrows/WASD and Enter) to play it on the same screen; "All games" (or Esc) comes back to the list, and
    /// Exit (or Esc on the list) closes the screen, stands you up from the stool and gives the controls back.
    /// Games that aren't ready are shown locked and can't be started.</summary>
    public class SidArcadeMachine : SidMini
    {
        public const float SW = 1920, SH = 1080, Cols = 4;
        SidInteractable machine;
        Button exit, gameExit, back;
        RectTransform screen, menuView, gameView, gameStage, glass, detail;
        CanvasGroup glassGroup;
        ArcGame game;
        ArcadeEntry gameEntry;
        static int selected;
        readonly List<(RectTransform rt, Image ring, ArcadeEntry e)> cards = new List<(RectTransform, Image, ArcadeEntry)>();
        readonly List<(float at, Action a)> timers = new List<(float, Action)>();
        GameObject menuToast;

        public static SidArcadeMachine Current => Active as SidArcadeMachine;
        public static bool IsOpen => Current;
        public ArcGame Game => game;
        public bool InGame => game != null;
        public static IReadOnlyList<ArcadeEntry> Entries => SidArcadeCatalog.All;
        public int Selected => selected;

        public static SidArcadeMachine Open(SidInteractable machine)
        {
            if (Active) return null;
            var go = new GameObject("Arcade machine");
            var m = go.AddComponent<SidArcadeMachine>();
            m.Show(machine);
            return m;
        }

        void Show(SidInteractable at)
        {
            machine = at;
            SidGame.I.SetMode(SidGame.GameMode.Minigame);
            Active = this;
            if (SidAudio.I) SidAudio.I.forcedTrack = "music_minigame";
            var bg = SidUI.Panel(SidUI.RootRT, Color.black, null, "Arcade machine screen");
            bg.sprite = null; bg.raycastTarget = true;
            root = ((RectTransform)bg.transform).Fill();
            root.SetAsLastSibling();
            screen = ArcFit.Make(root, new Vector2(SW, SH), "Screen", 2.2f);

            // the glass: deep night purple with the room's neon bouncing off it
            ArcUI.Img(screen, SidArcadeArt.Gradient(ArcUI.Night2, ArcUI.Night, "arcade-glass"), Color.white, 0, 0, SW, SH, false).name = "Glass";
            ArcUI.Img(screen, SidArcadeArt.Glow(), ArcUI.A(ArcUI.Neon, 0.16f), -380, -420, 1300, 1000, false).name = "Pink glow";
            ArcUI.Img(screen, SidArcadeArt.Glow(), ArcUI.A(ArcUI.Teal, 0.12f), 1100, 520, 1300, 1000, false).name = "Teal glow";
            menuView = ArcUI.Box(screen, "Menu", 0, 0, SW, SH);
            gameView = ArcUI.Box(screen, "Game", 0, 0, SW, SH);
            gameView.gameObject.SetActive(false);
            glass = ArcUI.Box(screen, "Scanlines", 0, 0, SW, SH);
            var scan = glass.gameObject.AddComponent<Image>(); scan.sprite = SidArcadeArt.Scanlines(); scan.type = Image.Type.Tiled; scan.pixelsPerUnitMultiplier = 0.34f; scan.raycastTarget = false;
            ArcUI.Img(glass, SidArcadeArt.Vignette(), Color.white, 0, 0, SW, SH, false).name = "Vignette";
            glassGroup = glass.gameObject.AddComponent<CanvasGroup>(); glassGroup.blocksRaycasts = false; glassGroup.interactable = false;

            BuildMenu();
            SidGame.EscapeHandlers.Add(OnEscape);
            running = true;
        }

        // ================================================================== the selection menu
        void BuildMenu()
        {
            SidUI.Clear(menuView);
            cards.Clear();
            glassGroup.alpha = 0.35f;
            var entries = SidArcadeCatalog.All;
            selected = Mathf.Clamp(selected, 0, entries.Count - 1);

            // marquee
            for (int i = 0; i < 26; i++)
            {
                var bulb = ArcUI.Img(menuView, SidArcadeArt.Icon("circle"), i % 2 == 0 ? ArcUI.Gold : ArcUI.Neon, 0, 0, 14, 14, false);
                bulb.rectTransform.CC(SW / 2 - 650 + i * 52, 24, 14, 14);
                var fx = ArcFx.Pulse(bulb, 0.35f, 4 + (i % 3)); fx.name = "Bulb";
            }
            ArcUI.NeonText(menuView, "HARBOR ARCADE", 100, ArcUI.Neon, TextAnchor.MiddleCenter, SW / 2 - 640, 40, 1280, 120);
            ArcUI.Txt(menuView, "Pick a game. Every machine has the whole collection.", 27, ArcUI.Bold, ArcUI.Teal, TextAnchor.MiddleCenter, SW / 2 - 640, 160, 1280, 40, "Subtitle");
            // free play & cleared counter
            var coin = ArcUI.Panel(menuView, ArcUI.A(Color.white, 0.08f), 60, 56, 250, 64, SidUI.Pill, "Free play");
            ArcUI.Emoji(coin.transform, "joystick", 38, 32, 50);
            ArcUI.Txt(coin.transform, "FREE PLAY", 26, ArcUI.Display, ArcUI.Gold, TextAnchor.MiddleLeft, 74, 0, 170, 64);
            int cleared = 0; foreach (var e in entries) if (SidArcadeRecords.Completions(e.id) > 0) cleared++;
            var tro = ArcUI.Panel(menuView, ArcUI.A(Color.white, 0.08f), SW - 330, 56, 270, 64, SidUI.Pill, "Cleared");
            ArcUI.Emoji(tro.transform, "trophy", 38, 32, 50);
            ArcUI.Txt(tro.transform, cleared + " / " + entries.Count + " cleared", 25, ArcUI.Heavy, Color.white, TextAnchor.MiddleLeft, 74, 0, 190, 64, "Cleared count");

            // the cabinet grid
            float cw = 286, ch = 236, gap = 22, gx = 60, gy = 214;
            for (int i = 0; i < entries.Count; i++)
            {
                int col = i % (int)Cols, row = i / (int)Cols;
                BuildCard(entries[i], i, gx + col * (cw + gap), gy + row * (ch + gap), cw, ch);
            }

            detail = ArcUI.Box(menuView, "Detail", 1300, 214, 560, 756);

            // footer: the way out, and the keys
            exit = ArcUI.Btn(menuView, "Exit", Quit, ArcUI.Look.Coral, 60, 990, 300, 76, 32, "cross");
            exit.name = "Button Exit";
            float hx = 400;
            foreach (var (k, what) in new[] { ("WASD / arrows", "choose"), ("Enter", "play"), ("Esc", "leave the machine") })
            {
                var kb = ArcUI.Panel(menuView, ArcUI.A(Color.white, 0.12f), hx, 1004, 26 + k.Length * 14, 48, SidUI.Round, "Key " + k);
                ArcUI.Txt(kb.transform, k, 22, ArcUI.Heavy, Color.white, TextAnchor.MiddleCenter, 0, 0, 26 + k.Length * 14, 48);
                hx += 36 + k.Length * 14;
                ArcUI.Txt(menuView, what, 22, ArcUI.Bold, ArcUI.A(Color.white, 0.6f), TextAnchor.MiddleLeft, hx, 1004, 260, 48);
                hx += what.Length * 11 + 50;
            }
            Select(selected, false);
        }

        void BuildCard(ArcadeEntry e, int index, float x, float y, float w, float h)
        {
            var rt = ArcUI.Box(menuView, "Card " + e.id, x, y, w, h);
            var ring = ArcUI.Img(rt, SidArcadeArt.Outline(34, 7), ArcUI.Neon, -10, -10, w + 20, h + 20, false);
            ring.type = Image.Type.Sliced; ring.name = "Selection"; ring.enabled = false;
            ArcUI.Shadow(rt, 0, 0, w, h, 0.45f, 16);
            var body = ArcUI.Panel(rt, ArcUI.Cream, 0, 0, w, h, SidUI.RoundLg, "Body");
            // cover with rounded corners
            var cover = ArcUI.Panel(body.transform, e.color, 10, 10, w - 20, 146, SidUI.RoundLg, "Cover");
            cover.gameObject.AddComponent<Mask>().showMaskGraphic = true;
            try { e.cover?.Invoke((RectTransform)cover.transform, w - 20, 146); } catch (Exception ex) { Debug.LogException(ex); }
            ArcUI.Fit(ArcUI.Txt(body.transform, e.title, 25, ArcUI.Heading, ArcUI.Ink, TextAnchor.MiddleLeft, 16, 162, w - 32, 36, "Title"), 14);
            ArcUI.Txt(body.transform, e.skill.ToUpperInvariant(), 17, ArcUI.Heavy, Color.Lerp(e.color, Color.black, 0.25f), TextAnchor.MiddleLeft, 16, 198, w - 100, 26, "Skill");
            int done = SidArcadeRecords.Completions(e.id);
            if (done > 0)
            {
                var badge = ArcUI.Panel(body.transform, ArcUI.Gold, w - 84, 194, 68, 32, SidUI.Pill, "Cleared");
                ArcUI.Icon(badge.transform, "star", Color.white, 18, 16, 22);
                ArcUI.Txt(badge.transform, done > 99 ? "99+" : done.ToString(), 18, ArcUI.Heavy, Color.white, TextAnchor.MiddleCenter, 28, 0, 36, 32);
            }
            if (!e.available)
            {
                var lockP = ArcUI.Panel(cover.transform, ArcUI.A(ArcUI.Night, 0.7f), 0, 0, w - 20, 146, null, "Locked");
                lockP.sprite = null;
                ArcUI.Emoji(lockP.transform, "lock", (w - 20) / 2, 56, 60);
                ArcUI.Txt(lockP.transform, "COMING SOON", 22, ArcUI.Display, ArcUI.Gold, TextAnchor.MiddleCenter, 0, 96, w - 20, 34);
            }
            var hit = ArcUI.Hit(rt, () => Launch(e), 0, 0, w, h, "Play " + e.id);
            var p = ArcPointer.On(hit);
            p.enter = () => { if (selected != index) { Select(index, true); } };
            cards.Add((rt, ring, e));
        }

        void Select(int index, bool sound)
        {
            var entries = SidArcadeCatalog.All;
            if (entries.Count == 0) return;
            selected = (index % entries.Count + entries.Count) % entries.Count;
            for (int i = 0; i < cards.Count; i++)
            {
                bool on = i == selected;
                cards[i].ring.enabled = on;
                cards[i].rt.localScale = Vector3.one * (on ? 1.05f : 1f);
                if (on) { cards[i].rt.SetAsLastSibling(); ArcFx.Pulse(cards[i].ring, 0.012f, 6); }
            }
            if (sound) SidAudio.Hover();
            BuildDetail(entries[selected]);
        }

        void BuildDetail(ArcadeEntry e)
        {
            SidUI.Clear(detail);
            float w = 560, h = 756;
            ArcUI.Shadow(detail, 0, 0, w, h, 0.5f, 20);
            var panel = ArcUI.Panel(detail, ArcUI.A(ArcUI.Night, 0.88f), 0, 0, w, h, SidUI.RoundLg, "Panel");
            var edge = ArcUI.Img(panel.transform, SidArcadeArt.Outline(34, 4), ArcUI.A(ArcUI.Teal, 0.7f), 0, 0, w, h, false); edge.type = Image.Type.Sliced;
            var cover = ArcUI.Panel(panel.transform, e.color, 20, 20, w - 40, 280, SidUI.RoundLg, "Cover");
            cover.gameObject.AddComponent<Mask>().showMaskGraphic = true;
            try { e.cover?.Invoke((RectTransform)cover.transform, w - 40, 280); } catch (Exception ex) { Debug.LogException(ex); }
            ArcUI.Fit(ArcUI.Txt(panel.transform, e.title, 46, ArcUI.Display, Color.white, TextAnchor.MiddleLeft, 24, 312, w - 48, 62, "Title"), 22);
            var chip = ArcUI.Panel(panel.transform, e.color, 24, 382, 30 + e.skill.Length * 13, 38, SidUI.Pill, "Skill");
            ArcUI.Txt(chip.transform, e.skill.ToUpperInvariant(), 19, ArcUI.Heavy, Color.white, TextAnchor.MiddleCenter, 0, 0, 30 + e.skill.Length * 13, 38);
            ArcUI.Txt(panel.transform, e.blurb, 26, ArcUI.Body, ArcUI.A(Color.white, 0.88f), TextAnchor.UpperLeft, 24, 436, w - 48, 100, "Blurb");
            ArcUI.Emoji(panel.transform, "joystick", 46, 572, 42);
            ArcUI.Txt(panel.transform, e.how, 22, ArcUI.Bold, ArcUI.Teal, TextAnchor.MiddleLeft, 80, 544, w - 104, 60, "How");
            int done = SidArcadeRecords.Completions(e.id);
            ArcUI.Txt(panel.transform, !e.available ? "This cabinet's game is still being made." : done > 0 ? "Cleared " + done + (done == 1 ? " time" : " times") : "Not cleared yet", 22, ArcUI.Heavy, ArcUI.Gold, TextAnchor.MiddleLeft, 24, 612, w - 48, 32, "Record");
            if (e.available)
            {
                var play = ArcUI.Btn(panel.transform, "PLAY", () => Launch(e), ArcUI.Look.Neon, 24, 658, w - 48, 82, 36, "play");
                play.name = "Button Play";
                var hint = ArcUI.Txt(panel.transform, "PRESS ENTER", 18, ArcUI.Display, ArcUI.Gold, TextAnchor.MiddleRight, w - 230, 618, 206, 30, "Press enter");
                ArcFx.Pulse(hint, 0.06f, 4);
            }
            else
            {
                var lockB = ArcUI.Btn(panel.transform, "Coming soon", null, ArcUI.Look.Glass, 24, 658, w - 48, 82, 32, "lock");
                ArcUI.Enable(lockB, false);
            }
        }

        void MenuToast(string text)
        {
            if (menuToast) Destroy(menuToast);
            var p = ArcUI.Panel(menuView, ArcUI.Coral, 0, 0, 640, 70, SidUI.Pill, "Menu toast");
            p.rectTransform.CC(SW / 2, 940, 640, 70);
            ArcUI.Txt(p.transform, text, 26, ArcUI.Heavy, Color.white, TextAnchor.MiddleCenter, 0, 0, 640, 70);
            ArcFx.Pop(p, 0.25f); ArcFx.Life(p, 2f);
            menuToast = p.gameObject;
        }

        // ================================================================== playing a game
        /// <summary>Starts a game on this screen (refused, with a note, if it isn't available yet).</summary>
        public bool Launch(ArcadeEntry e)
        {
            if (e == null || !running) return false;
            if (!e.available)
            {
                SidAudio.Play("ui_error", 0.6f, true);
                MenuToast(e.title + " is coming soon!");
                int i = SidArcadeCatalog.All.IndexOf(e); if (i >= 0 && i < cards.Count) ArcFx.Shake(cards[i].rt, 0.35f);
                return false;
            }
            int idx = SidArcadeCatalog.All.IndexOf(e); if (idx >= 0) selected = idx;
            SidAudio.Play("coin", 0.6f, true);
            StopGame();
            menuView.gameObject.SetActive(false);
            gameView.gameObject.SetActive(true);
            SidUI.Clear(gameView);
            glassGroup.alpha = 0.1f;

            var bar = ArcUI.Panel(gameView, ArcUI.A(ArcUI.Night, 0.92f), 0, 0, SW, 112, null, "Top bar"); bar.sprite = null;
            ArcUI.Panel(gameView, ArcUI.A(ArcUI.Gold, 0.75f), 0, 110, SW, 4, null, "Trim").sprite = null;
            back = ArcUI.Btn(gameView, "All games", ShowMenu, ArcUI.Look.Glass, 30, 20, 290, 72, 27, "left");
            back.name = "Button All games";
            ArcUI.NeonText(gameView, e.title, 50, Color.Lerp(e.color, ArcUI.Neon, 0.35f), TextAnchor.MiddleCenter, 380, 16, SW - 760, 80, false);
            gameExit = ArcUI.Btn(gameView, "Exit", Quit, ArcUI.Look.Coral, SW - 250, 20, 220, 72, 27, "cross");
            gameExit.name = "Button Exit";
            var bezel = ArcUI.Panel(gameView, ArcUI.Night, 30, 128, SW - 60, 936, SidUI.RoundLg, "Bezel");
            gameStage = ArcUI.Box(gameView, "Stage", 40, 146, ArcGame.W, ArcGame.H);
            gameStage.gameObject.AddComponent<RectMask2D>();
            var hit = gameStage.gameObject.AddComponent<Image>(); hit.color = new Color(0, 0, 0, 0); hit.raycastTarget = true;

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

        /// <summary>The web host's error boundary: a game that throws shows a friendly card instead of breaking the machine.</summary>
        void Crashed()
        {
            try { game?.Dispose(); } catch { }
            game = null;
            if (!gameStage) return;
            SidUI.Clear(gameStage);
            var card = ArcUI.CardPanel(gameStage, ArcGame.W / 2 - 380, ArcGame.H / 2 - 190, 760, 380);
            ArcUI.Txt(card.transform, "A thread came loose", 48, ArcUI.Display, ArcUI.Ink, TextAnchor.MiddleCenter, 40, 50, 680, 70);
            ArcUI.Txt(card.transform, "Restart this game to try again.", 27, ArcUI.Body, ArcUI.InkSoft, TextAnchor.MiddleCenter, 40, 130, 680, 50);
            var e = gameEntry;
            ArcUI.Btn(card.transform, "Restart", () => Launch(e), ArcUI.Look.Sage, 90, 240, 270, 76, 26, "restart");
            ArcUI.Btn(card.transform, "All games", ShowMenu, ArcUI.Look.Cream, 400, 240, 270, 76, 26, "left");
        }

        void StopGame()
        {
            if (game != null) { try { game.Dispose(); } catch (Exception ex) { Debug.LogException(ex); } }
            game = null;
            timers.Clear();
        }

        /// <summary>"All games" / Esc in a game: back to the selection menu.</summary>
        public void ShowMenu()
        {
            if (!running) return;
            StopGame();
            gameEntry = null;
            if (gameView) { SidUI.Clear(gameView); gameView.gameObject.SetActive(false); }
            menuView.gameObject.SetActive(true);
            BuildMenu();
        }

        internal void OnProgress(ArcadeEntry e, int steps) { }

        internal void OnComplete(ArcadeEntry e)
        {
            if (e == null) return;
            SidArcadeRecords.Completed(e.id);
            SidAudio.Play("success", 0.7f, true);
        }

        /// <summary>Runs <paramref name="a"/> after <paramref name="seconds"/> of real time (cancelled when the game ends).</summary>
        public void Later(float seconds, Action a) { if (a != null) timers.Add((Time.unscaledTime + seconds, a)); }

        // ================================================================== frame
        void Update()
        {
            // stood up some other way (a teleport, the session ending...): nothing left to show
            if (running && (!machine || !SidPlayer.I || SidPlayer.I.SeatedOn != machine)) { Shutdown(); return; }
            if (!running) return;

            // buttons keep keyboard focus after a click in uGUI, so Enter/Space would press them again: let go of it
            var es = EventSystem.current;
            if (es && es.currentSelectedGameObject && !es.currentSelectedGameObject.GetComponent<InputField>()) es.SetSelectedGameObject(null);

            for (int i = 0; i < timers.Count; i++)
                if (Time.unscaledTime >= timers[i].at)
                {
                    var a = timers[i].a; timers.RemoveAt(i); i--;
                    try { a(); } catch (Exception ex) { Debug.LogException(ex); }
                }

            float dt = Mathf.Min(Time.unscaledDeltaTime, 0.1f);
            if (game != null)
            {
                try { game.Tick(dt); }
                catch (Exception ex) { Debug.LogException(ex); Crashed(); }
                return;
            }
            if (!menuView || !menuView.gameObject.activeSelf) return;
            int n = SidArcadeCatalog.All.Count, c = (int)Cols;
            if (Input.GetKeyDown(KeyCode.LeftArrow) || Input.GetKeyDown(KeyCode.A)) Select(selected - 1, true);
            else if (Input.GetKeyDown(KeyCode.RightArrow) || Input.GetKeyDown(KeyCode.D)) Select(selected + 1, true);
            else if (Input.GetKeyDown(KeyCode.UpArrow) || Input.GetKeyDown(KeyCode.W)) Select(selected - c >= 0 ? selected - c : selected, true);
            else if (Input.GetKeyDown(KeyCode.DownArrow) || Input.GetKeyDown(KeyCode.S)) Select(selected + c < n ? selected + c : selected, true);
            else if (ArcInput.Enter || Input.GetKeyDown(KeyCode.Space)) Launch(SidArcadeCatalog.All[selected]);
        }

        /// <summary>Esc: inside a game the game uses it first (a dialog, pause), otherwise it goes back to the list;
        /// on the list it falls through to the minigame route, which leaves the machine (<see cref="Quit"/>).</summary>
        bool OnEscape()
        {
            if (!running || game == null && gameEntry == null) return false;
            bool used = false;
            try { used = game != null && game.Escape(); } catch (Exception ex) { Debug.LogException(ex); }
            if (!used) ShowMenu();
            return true;
        }

        void Shutdown()
        {
            StopGame();
            SidGame.EscapeHandlers.Remove(OnEscape);
            if (menuToast) Destroy(menuToast);
            Close();
        }

        void OnDestroy() { SidGame.EscapeHandlers.Remove(OnEscape); }

        /// <summary>Exit (on the list or in a game) and Esc on the list: close the screen, get up from the stool, walk again.</summary>
        public override void Quit()
        {
            if (!running) return;
            var player = SidPlayer.I;
            var at = machine;
            Shutdown();
            if (player && at && player.SeatedOn == at) player.Stand();
        }

        // ---- automated checks (SidArcadeAudit): press the buttons as a player would ----
        internal void TestExit() { if (InGame && gameExit) gameExit.onClick.Invoke(); else if (exit) exit.onClick.Invoke(); }
        internal Button ExitButton => InGame ? gameExit : exit;
        internal Button BackButton => back;
        internal void TestBack() { if (back) back.onClick.Invoke(); }
        internal bool TestLaunch(string id) { var e = SidArcadeCatalog.All.Find(x => x.id == id); return e != null && Launch(e); }
        internal RectTransform MenuView => menuView;
        internal RectTransform StageRect => gameStage;
        internal int CardCount => cards.Count;
    }
}
