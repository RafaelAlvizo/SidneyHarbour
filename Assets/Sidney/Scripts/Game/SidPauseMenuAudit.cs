using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.UIElements;

namespace SidneyHarbor.Game
{
    /// <summary>Opt-in acceptance audit of the pause menu (SH-043, SidPauseScreen) in the real game:
    /// -sidneyPauseMenuAudit &lt;folder&gt; -sidneySaveDir &lt;dir&gt; (folders without spaces; LocalToolData/pause-run.ps1 runs it).
    /// It starts a new game, opens the menu the way Esc does and checks every view against the approved Figma frames
    /// (Docs/pause-menu/reference): where each card, button and the key hints sit (panel pixels are the design's 1920 x 1080), the copy,
    /// the focus ring, the keys (Up / Down / Enter / Esc), both dialogs, the blurred backdrop, Settings and back, Unstuck me really taking
    /// you home, Exit Game saving and quitting (stood in for) and Back to Title.  Writes checks.txt and a PNG of every screen.</summary>
    public sealed class SidPauseMenuAudit : MonoBehaviour
    {
        readonly List<string> lines = new List<string>();
        string folder; int failures, errors;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (SidSave.Arg("-sidneyPauseMenuAudit") != null && SidSave.Arg("-sidneySaveDir") != null)
                new GameObject("Pause menu audit").AddComponent<SidPauseMenuAudit>();
        }

        void Awake()
        {
            try { folder = Path.GetFullPath(SidSave.Arg("-sidneyPauseMenuAudit")); Directory.CreateDirectory(folder); }
            catch (Exception e) { Debug.LogError("pause audit: " + e.Message); Application.Quit(2); return; }
            DontDestroyOnLoad(gameObject);
            Application.logMessageReceived += Log; StartCoroutine(Guard());
        }
        void OnDestroy() => Application.logMessageReceived -= Log;
        void Log(string message, string trace, LogType type)
        {
            if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert) { errors++; lines.Add("ERROR " + message); Flush(); }
            else if (type == LogType.Warning && (message.Contains("UIElements") || message.Contains("UI Toolkit") || message.Contains("USS") || message.Contains("UXML") || message.Contains("pause menu") || message.Contains("font")))
                lines.Add("WARN " + message);
        }
        void Flush() { try { File.WriteAllLines(Path.Combine(folder, "checks.txt"), lines); } catch { } }
        void Check(bool ok, string label) { lines.Add((ok ? "PASS " : "FAIL ") + label); if (!ok) failures++; Flush(); }
        void Info(string text) { lines.Add("INFO " + text); Flush(); }

        IEnumerator Guard()
        {
            var stack = new Stack<IEnumerator>(); stack.Push(Sequence());
            while (stack.Count > 0)
            {
                var top = stack.Peek(); bool more; object current = null;
                try { more = top.MoveNext(); if (more) current = top.Current; }
                catch (Exception e) { errors++; failures++; lines.Add("FAIL the audit threw: " + e); Flush(); Finish(); yield break; }
                if (!more) { stack.Pop(); continue; }
                if (current is IEnumerator nested) { stack.Push(nested); continue; }
                yield return current;
            }
        }

        static SidPauseScreen S => SidPauseScreen.Current;
        static IEnumerator Wait(float s) { yield return new WaitForSecondsRealtime(s); }
        static IEnumerator Frames(int n) { for (int i = 0; i < n; i++) yield return null; }
        IEnumerator Until(Func<bool> done, float seconds) { float end = Time.realtimeSinceStartup + seconds; while (!done() && Time.realtimeSinceStartup < end) yield return null; }
        static string F(float v) => v.ToString("0.#");
        static string F(Rect r) => F(r.xMin) + "," + F(r.yMin) + " " + F(r.width) + "x" + F(r.height);
        static Rect R(string name) { var e = S?.Element(name); return e == null ? new Rect(-9999, -9999, 0, 0) : e.worldBound; }
        static bool Shown(string name)
        {
            var e = S?.Element(name);
            for (var p = e; p != null; p = p.parent) if (p.resolvedStyle.display == DisplayStyle.None) return false;
            return e != null;
        }
        void Expect(string name, string what, float x, float y, float w, float h, float tol = 1.5f)
        {
            var r = R(name);
            bool ok = Mathf.Abs(r.xMin - x) <= tol && Mathf.Abs(r.yMin - y) <= tol && Mathf.Abs(r.width - w) <= tol && Mathf.Abs(r.height - h) <= tol;
            Check(ok, what + " sits where the design has it (" + F(r) + " vs " + x + "," + y + " " + w + "x" + h + ")");
        }
        bool Ring(string id) { var b = S?.ButtonOf(id); return b != null && b.ClassListContains("is-focused"); }
        /// <summary>A real click (press and release through the panel), landing on the button itself.</summary>
        bool Click(string id) { bool ok = SidPauseScreen.ClickForAudit("pm-" + id); if (!ok) Check(false, "the pointer reaches " + id); return ok; }
        IEnumerator Settled() { yield return Until(() => S != null && S.AtRest, 5); yield return Frames(2); }
        static bool HudUp => SidPhoneScreen.HudShowing || SidHUD.I && SidHUD.I.MinimapRect && SidHUD.I.MinimapRect.gameObject.activeInHierarchy;
        static bool Escape() => SidWindows.Escape();        // the game's one Esc route (SidGame.Update calls it); one frame apart

        IEnumerator Shot(string name)
        {
            yield return Wait(0.35f);
            yield return new WaitForEndOfFrame();
            var tex = ScreenCapture.CaptureScreenshotAsTexture();
            try { File.WriteAllBytes(Path.Combine(folder, name + ".png"), tex.EncodeToPNG()); } catch (Exception e) { Info("could not save " + name + ": " + e.Message); }
            Destroy(tex);
        }

        // ------------------------------------------------------------ run
        IEnumerator Run()
        {
            yield return Wait(5f);
            Info("window " + Screen.width + "x" + Screen.height);
            if (SidGame.I) SidGame.I.NewGame("Pause check", new SidLook());
            yield return Wait(7f);
            yield return Until(() => SidGame.I && SidGame.I.Started && SidGame.I.Mode == SidGame.GameMode.Play && SidPlayer.I, 120);
            var g = SidGame.I;
            Check(g && g.Started && g.Mode == SidGame.GameMode.Play, "the game is running in town");
            if (!g || !g.Started) yield break;
            yield return Wait(3f);
            yield return Shot("00-town");

            // ---- Esc opens the menu
            yield return Frames(2);
            Check(Escape() && SidMenu.PauseOpen && g.Mode == SidGame.GameMode.Paused, "Esc opens the pause menu");
            yield return Until(() => S != null && S.Ready, 5);
            Check(S != null && S.Ready, "it is the UI Toolkit pause menu (SidPauseScreen)");
            if (S == null) yield break;
            Check(S.gameObject.name == "Modal Paused" && S.transform.parent == SidUI.RootRT, "it is the \"Modal Paused\" surface");
            Check(Time.timeScale == (SidOnline.InSession ? 1 : 0), "solo the town stands still behind it (online it runs on); timeScale " + Time.timeScale);
            Check(SidPauseBlur.Active && Camera.main && Camera.main.GetComponent<SidPauseBlur>(), "the town behind it is blurred");
            Check(!SidPauseBlur.Holding && SidPauseBlur.HasStill, "the HUD is in the blurred picture behind the menu");
            yield return Frames(2);
            Check(!HudUp, "and the HUD itself has stepped aside");
            Check(!g.CanUseGameplayInput, "gameplay input is blocked");
            yield return Wait(0.5f);

            // ---- Paused Game: the final frame (1920 x 1080)
            yield return Settled();
            Check(S.CurrentView == SidPauseScreen.View.Main && Shown("pm-main") && !Shown("pm-home") && !Shown("pm-leave"), "the Paused Game card is shown alone");
            Expect("pm-main-face", "the Paused Game card", 686, 271, 548, 535);
            Expect("pm-resume", "Back to Game", 759, 493, 402, 57);
            Expect("pm-unstuck", "Unstuck Me", 759, 566, 402, 57);
            Expect("pm-settings", "Settings", 759, 639, 402, 57);
            Expect("pm-exit", "Exit Game", 759, 712, 402, 57);
            var pill = R("pm-close");
            Check(Mathf.Abs(pill.xMax - 1840) <= 1.5f && Mathf.Abs(pill.yMax - 1040) <= 1.5f && Mathf.Abs(pill.width - 93) <= 6, "\"Close\" is in the corner (" + F(pill) + ")");
            Check(S.TextOf("pm-title") == "Paused Game", "the title says Paused Game");
            Check(S.TextOf("pm-resume") == "Back to Game" && S.TextOf("pm-unstuck").StartsWith("Unstuck Me - Back to ") && S.TextOf("pm-settings") == "Settings" && S.TextOf("pm-exit") == "Exit Game",
                "the four buttons say what the design has (" + S.TextOf("pm-unstuck") + ")");
            Check(S.TextOf("pm-close").Contains("Close") && !S.TextOf("pm-close").Contains("ESC"), "the pill says Close, with no key on it (\"" + S.TextOf("pm-close") + "\")");
            Check(!S.Has("skip-step") && !S.Has("leave-tutorial") && !Shown("pm-skip-step") && !Shown("pm-leave-tutorial"), "outside the tutorial there are exactly the four designed buttons");
            Check(S.Focused == "resume" && !S.FocusRingShown && !Ring("resume"), "Back to Game is the button Enter picks; no ring before the keyboard is used");
            yield return Shot("01-paused");

            // ---- the keyboard walks the buttons in reading order, round the end
            S.KeyForAudit(1); Check(S.Focused == "resume" && Ring("resume"), "the first key shows where the focus is");
            S.KeyForAudit(1); Check(S.Focused == "unstuck" && Ring("unstuck") && !Ring("resume"), "Down: Unstuck Me");
            S.KeyForAudit(1); Check(S.Focused == "settings" && Ring("settings"), "Down: Settings");
            yield return Shot("02-paused-settings-focus");
            S.KeyForAudit(1); Check(S.Focused == "exit" && Ring("exit"), "Down: Exit Game");
            S.KeyForAudit(1); Check(S.Focused == "close" && Ring("close"), "Down: Close");
            S.KeyForAudit(1); Check(S.Focused == "resume" && Ring("resume"), "Down again: round to Back to Game");
            S.KeyForAudit(-1); Check(S.Focused == "close", "Up: back round to Close");
            for (int i = 0; i < 4; i++) S.KeyForAudit(-1);
            Check(S.Focused == "resume", "Up four times: Back to Game");
            S.PointerForAudit(); Check(!S.FocusRingShown && !Ring("resume"), "moving the mouse takes the ring away (hover and pressed looks are the mouse's)");

            // ---- the mouse: every way back to the game
            foreach (var way in new[] { "resume", "close", "scrim" })
            {
                if (S == null) { SidMenu.ShowPause(); yield return Settled(); }
                Click(way); yield return Frames(3);
                Check(!SidMenu.PauseOpen && g.Mode == SidGame.GameMode.Play && !SidPauseBlur.Active, "a click on " + (way == "resume" ? "Back to Game" : way == "close" ? "Close ESC" : "the game beside the card") + " goes back to the game");
                yield return Until(() => HudUp, 3); Check(HudUp, "and the HUD comes back");
                yield return Wait(0.6f);
            }
            SidMenu.ShowPause(); yield return Settled();
            SidPauseScreen.ClickForAudit("pm-title"); yield return Frames(2);
            Check(SidMenu.PauseOpen, "a click on the card's paper does nothing");

            // ---- Unstuck Me: "Go back to your house?"
            // (not with a click here: "Stay here" comes up under the pointer, which would take the focus)
            SidPauseScreen.Press("unstuck"); Check(S.CurrentView == SidPauseScreen.View.GoHome, "Unstuck Me opens its dialog");
            yield return Settled();
            Check(Shown("pm-home") && !Shown("pm-main"), "the dialog replaces the card");
            Expect("pm-home-face", "the dialog card", 686, 314, 548, 448);
            Expect("pm-go-home", "Go home", 759, 490, 402, 57);
            Expect("pm-stay", "Stay here", 759, 563, 402, 57);
            Check(S.Focused == "go-home", "Go home is the button Enter picks");
            Check(S.TextOf("pm-close").Contains("Back to menu"), "the pill says Back to menu");
            Check(S.TextOf("pm-home-body").EndsWith("Use this if you're stuck.") && S.TextOf("pm-home-face").EndsWith("Your progress isn't affected."), "the dialog says what it does (" + S.TextOf("pm-home-body").Replace("\n", " / ") + ")");
            yield return Shot("03-go-home");
            S.KeyForAudit(1); S.KeyForAudit(1); Check(S.Focused == "stay" && Ring("stay"), "Down: Stay here");
            yield return Frames(2);
            Check(Escape() && S.CurrentView == SidPauseScreen.View.Main && SidMenu.PauseOpen && S.Focused == "unstuck" && Ring("unstuck"), "Esc cancels the dialog only, back to Unstuck Me");
            foreach (var way in new[] { "stay", "close", "scrim" })
            {
                yield return Settled(); Click("unstuck"); yield return Settled(); Click(way);
                Check(S.CurrentView == SidPauseScreen.View.Main && S.Focused == "unstuck" && SidMenu.PauseOpen, "a click on " + (way == "stay" ? "Stay here" : way == "close" ? "Back to menu ESC" : "the game beside it") + " cancels too");
            }

            // Go home really takes you home
            var target = (SidGame.HomeSpawn != null ? SidGame.HomeSpawn() : null) ?? g.TownStart(0.1f);
            SidMenu.HidePause(); yield return Frames(2);
            var away = target.pos + new Vector3(28, 0, 0);
            if (UnityEngine.AI.NavMesh.SamplePosition(away, out var hit, 12, UnityEngine.AI.NavMesh.AllAreas)) away = hit.position;
            SidPlayer.I.Teleport(away, 0); yield return Wait(0.5f);
            float before = Vector3.Distance(SidPlayer.I.transform.position, target.pos);
            SidMenu.ShowPause(); yield return Frames(2);
            yield return Settled(); Click("unstuck"); yield return Settled(); Click("go-home"); yield return Wait(0.6f);
            float after = Vector3.Distance(SidPlayer.I.transform.position, target.pos);
            Check(!SidMenu.PauseOpen && g.Mode == SidGame.GameMode.Play && Time.timeScale == 1 && !SidPauseBlur.Active, "Go home closes the menu and the game goes on");
            Check(before > 10 && after < 3, "Go home puts you at your front door (" + F(before) + " m away before, " + F(after) + " m after)");
            yield return Wait(1f);

            // ---- Settings, and back
            SidMenu.ShowPause(); yield return Settled();
            Check(Click("settings"), "Settings is on the menu");
            yield return Until(() => SidSettingsScreen.Current != null, 5);
            Check(SidSettingsScreen.Current != null && !SidPauseScreen.Current && SidMenu.PauseOpen && g.Mode == SidGame.GameMode.Paused, "Settings opens the Settings screen over the paused town");
            Check(SidPauseBlur.Active, "the town stays blurred under Settings");
            yield return Shot("04-settings-over-pause");
            yield return Frames(2);
            Check(Escape() && SidSettingsScreen.Current == null, "Esc closes Settings");
            yield return Until(() => S != null && S.Ready, 5);
            Check(S != null && S.CurrentView == SidPauseScreen.View.Main && S.Focused == "settings" && Time.timeScale == (SidOnline.InSession ? 1 : 0),
                "back on the Paused Game card with Settings focused, still paused");
            yield return Settled();
            yield return Shot("05-back-from-settings");

            // ---- Exit Game: "Leave Sidney Harbour"
            Click("exit"); Check(S.CurrentView == SidPauseScreen.View.Leave, "Exit Game opens its dialog");
            yield return Settled();
            Expect("pm-leave-face", "the dialog card", 686, 314, 548, 448);
            Expect("pm-back-to-title", "Back to Title", 759, 490, 402, 57);
            Expect("pm-exit-game", "Exit Game", 759, 563, 402, 57);
            pill = R("pm-close");
            Check(Mathf.Abs(pill.xMax - 1840) <= 1.5f && Mathf.Abs(pill.yMax - 1040) <= 1.5f && Mathf.Abs(pill.width - 186) <= 8, "\"Back to menu\" is in the corner (" + F(pill) + ")");
            Check(S.TextOf("pm-leave-title") == "Leave Sidney Harbour" && S.TextOf("pm-leave-body") == "Back to Title returns to the main menu.\nExit game closes the game"
                && S.TextOf("pm-leave-face").EndsWith("Anything since your last save\nwill be lost."), "the copy is the design's");
            Check(S.Focused == "back-to-title", "Back to Title is the button Enter picks (the safe choice)");
            yield return Shot("06-leave");
            S.KeyForAudit(1); S.KeyForAudit(1); Check(S.Focused == "exit-game" && Ring("exit-game"), "Down: Exit Game");
            S.KeyForAudit(1); Check(S.Focused == "close", "Down: Back to menu");
            S.KeyForAudit(1); Check(S.Focused == "back-to-title", "Down: round to Back to Title");
            S.PointerForAudit();
            foreach (var way in new[] { "close", "scrim" })
            {
                Click(way); Check(S.CurrentView == SidPauseScreen.View.Main && S.Focused == "exit" && SidMenu.PauseOpen, "a click on " + (way == "close" ? "Back to menu ESC" : "the game beside it") + " goes back to the card");
                yield return Settled(); Click("exit"); yield return Settled();
            }
            Check(Escape() && S.CurrentView == SidPauseScreen.View.Main && S.Focused == "exit", "Esc does the same");
            yield return Frames(2);
            Check(Escape() && !SidMenu.PauseOpen && g.Mode == SidGame.GameMode.Play && Time.timeScale == 1, "Esc on the card resumes");
            yield return Wait(0.5f);

            // Exit Game saves and closes the game (stood in for)
            int quits = 0;
            SidMenu.QuitOverride = () => quits++;
            var savePath = Path.Combine(SidSave.Dir, "sidney_save.json");
            var savedBefore = File.Exists(savePath) ? File.GetLastWriteTimeUtc(savePath) : DateTime.MinValue;
            yield return Wait(1.1f);
            SidMenu.ShowPause(); yield return Frames(2);
            SidPauseScreen.Press("exit"); S.KeyForAudit(1); S.KeyForAudit(1); S.KeyForAudit(0);        // the ring, Down to Exit Game, Enter
            Check(quits == 1, "Exit Game closes the game (keyboard)");
            yield return Settled(); Click("exit-game"); Check(quits == 2, "Exit Game closes the game (mouse)");
            var saves = Directory.Exists(SidSave.Dir) ? Directory.GetFiles(SidSave.Dir, "sidney_save.json", SearchOption.AllDirectories) : new string[0];
            Check(saves.Any(p => File.GetLastWriteTimeUtc(p) > savedBefore), "and saves first (" + saves.Length + " save file(s))");
            SidMenu.QuitOverride = null;
            SidMenu.HidePause(); yield return Frames(3);

            // ---- the tutorial's version of the card (two more buttons, the card grows)
            SidMenu.ShowPause(); yield return Frames(2);
            S.TutorialForAudit(true); yield return Frames(3);
            Check(S.Has("skip-step") && S.Has("leave-tutorial") && Shown("pm-skip-step") && Shown("pm-leave-tutorial"), "in the tutorial the card adds Restart tour and Leave the tutorial");
            yield return Settled();
            var card = R("pm-main-face"); var hints = R("pm-close");
            Check(Mathf.Abs(card.height - (535 + 2 * 73)) <= 4f && card.yMax < hints.yMin - 10 && card.yMin > 10, "and grows to fit them, clear of the corner pill (" + F(card) + ")");
            S.KeyForAudit(1); S.KeyForAudit(1); S.KeyForAudit(1); Check(S.Focused == "skip-step", "the keys walk through them in order");
            yield return Shot("08-paused-tutorial");
            S.TutorialForAudit(false);
            SidMenu.HidePause(); yield return Frames(3);

            // ---- other window shapes: the card and the pill stay whole and apart
            foreach (var size in new[] { new Vector2Int(1280, 720), new Vector2Int(1024, 768), new Vector2Int(1366, 768) })
            {
                Screen.SetResolution(size.x, size.y, false); yield return Wait(0.8f);
                SidMenu.ShowPause(); yield return Settled();
                var root = S.Element("pm-root").worldBound; card = R("pm-main-face"); hints = R("pm-close");
                Check(root.Contains(card.min) && root.Contains(card.max) && card.yMax < hints.yMin && root.Contains(hints.max), size.x + "x" + size.y + ": the card and the corner pill fit, apart (" + F(card) + " in " + F(root) + ")");
                yield return Shot("09-paused-" + size.x + "x" + size.y);
                SidMenu.HidePause(); yield return Frames(2);
            }

            // ---- Back to Title
            SidMenu.ShowPause(); yield return Frames(2);
            yield return Settled(); Click("exit"); yield return Settled(); Click("back-to-title"); yield return Wait(1f);
            Check(g.Mode == SidGame.GameMode.Menu && !g.Started && !SidMenu.PauseOpen && Time.timeScale == 1 && !SidPauseBlur.Active, "Back to Title returns to the title screen, nothing left frozen or blurred");
            yield return Shot("10-title");
        }

        void Finish()
        {
            Check(errors == 0, "zero runtime errors");
            lines.Add("RESULT " + (failures == 0 ? "PASS" : "FAIL") + " failures=" + failures); Flush();
#if UNITY_EDITOR
            UnityEditor.EditorApplication.Exit(failures == 0 ? 0 : 1);
#else
            Application.Quit(failures == 0 ? 0 : 1);
#endif
        }

        IEnumerator Sequence() { yield return Run(); Finish(); }
    }
}
