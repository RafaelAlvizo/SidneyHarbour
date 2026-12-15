using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.UIElements;

namespace SidneyHarbor.Game
{
    /// <summary>Opt-in acceptance audit of Play Together (SH-044, SidPlayTogetherScreen) in the real game:
    /// -sidneyPlayTogetherAudit &lt;folder&gt; -sidneySaveDir &lt;dir&gt; (folders without spaces; LocalToolData/playtogether-run.ps1 runs it).
    /// From the title's Play Together button it walks the prototype's flow with the prototype's three towns standing in for the live
    /// list (and visits / openings stood in for, so nothing connects): How it works and Never Show Again (kept in the settings file),
    /// the town list, the keyboard focus, refresh and its toast, Visit ▸ Heading to … ▸ Cancel, Open Your Town ▸ Your town is open! ▸
    /// Back, a full town's toast, the empty state and its toast, Esc, reopening without the intro, then the live list for a few
    /// seconds.  It checks that no "Multiplayer", "Join", "Create", network or code wording is left.  Writes checks.txt and a PNG of
    /// every screen.</summary>
    public sealed class SidPlayTogetherAudit : MonoBehaviour
    {
        readonly List<string> lines = new List<string>();
        string folder; int failures, errors;

        static readonly SidOnline.OpenTown[] PrototypeTowns =
        {
            new SidOnline.OpenTown { id = "sunny", name = "Sunny Cove", here = 3, max = 8, canVisit = true },
            new SidOnline.OpenTown { id = "light", name = "Lighthouse Point", here = 5, max = 8, canVisit = true },
            new SidOnline.OpenTown { id = "blossom", name = "Blossom Bay", here = 1, max = 8, canVisit = true },
        };

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (SidSave.Arg("-sidneyPlayTogetherAudit") != null && SidSave.Arg("-sidneySaveDir") != null)
                new GameObject("Play Together audit").AddComponent<SidPlayTogetherAudit>();
        }

        void Awake()
        {
            try { folder = Path.GetFullPath(SidSave.Arg("-sidneyPlayTogetherAudit")); Directory.CreateDirectory(folder); }
            catch (Exception e) { Debug.LogError("play together audit: " + e.Message); Application.Quit(2); return; }
            DontDestroyOnLoad(gameObject);
            Application.SetStackTraceLogType(LogType.Assert, StackTraceLogType.ScriptOnly);
            Application.SetStackTraceLogType(LogType.Error, StackTraceLogType.ScriptOnly);
            Application.logMessageReceived += Log; StartCoroutine(Guard());
        }
        void OnDestroy() => Application.logMessageReceived -= Log;
        void Log(string message, string trace, LogType type)
        {
            if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert)
            {
                errors++; lines.Add("ERROR " + message);
                if (!string.IsNullOrEmpty(trace)) lines.Add("      " + trace.Trim().Replace("\n", "\n      "));
                Flush();
            }
            else if (type == LogType.Warning && (message.Contains("UIElements") || message.Contains("UI Toolkit") || message.Contains("USS") || message.Contains("UXML") || message.Contains("play together") || message.Contains("font")))
                lines.Add("WARN " + message);
        }
        void Flush() { try { File.WriteAllLines(Path.Combine(folder, "checks.txt"), lines); } catch { } }
        void Check(bool ok, string label) { lines.Add((ok ? "PASS " : "FAIL ") + label); if (!ok) failures++; Flush(); }
        void Info(string text) { lines.Add("INFO " + text); Flush(); }

        IEnumerator Guard()
        {
            var stack = new Stack<IEnumerator>(); stack.Push(Run());
            while (stack.Count > 0)
            {
                var top = stack.Peek(); bool more; object current = null;
                try { more = top.MoveNext(); if (more) current = top.Current; }
                catch (Exception e) { errors++; failures++; lines.Add("FAIL the audit threw: " + e); Flush(); break; }
                if (!more) { stack.Pop(); continue; }
                if (current is IEnumerator nested) { stack.Push(nested); continue; }
                yield return current;
            }
            Finish();
        }

        void Finish()
        {
            SidPlayTogetherScreen.TownsOverride = null; SidPlayTogetherScreen.ActionOverride = null;
            lines.Add((failures == 0 && errors == 0 ? "RESULT PASS" : "RESULT FAIL") + " (" + failures + " failed, " + errors + " errors)");
            Flush();
            Application.Quit(failures == 0 && errors == 0 ? 0 : 1);
        }

        static SidPlayTogetherScreen S => SidPlayTogetherScreen.Current;
        static IEnumerator Wait(float s) { yield return new WaitForSecondsRealtime(s); }
        IEnumerator Until(Func<bool> done, float seconds) { float end = Time.realtimeSinceStartup + seconds; while (!done() && Time.realtimeSinceStartup < end) yield return null; }
        static bool Press(string id) => SidPlayTogetherScreen.Press(id);
        static string F(Rect r) => r.xMin.ToString("0.#") + "," + r.yMin.ToString("0.#") + " " + r.width.ToString("0.#") + "x" + r.height.ToString("0.#");

        IEnumerator Shot(string name)
        {
            yield return Wait(0.4f);
            yield return new WaitForEndOfFrame();
            var tex = ScreenCapture.CaptureScreenshotAsTexture();
            try { File.WriteAllBytes(Path.Combine(folder, name + ".png"), tex.EncodeToPNG()); } catch (Exception e) { Info("could not save " + name + ": " + e.Message); }
            Destroy(tex);
        }

        static void Pointer(EventType type, Vector2 at)
        {
            var panel = S.Element("pt-root").panel;
            var e = new Event { type = type, mousePosition = at, button = 0, clickCount = 1 };
            EventBase pe = type == EventType.MouseDown ? PointerDownEvent.GetPooled(e) : type == EventType.MouseUp ? PointerUpEvent.GetPooled(e) : (EventBase)PointerMoveEvent.GetPooled(e);
            using (pe) panel.visualTree.SendEvent(pe);
        }
        /// <summary>The refresh button says "Refresh list" in full, inside its face, and touches neither <paramref name="beside"/> nor the cross.</summary>
        void Worded(string id, string beside)
        {
            var b = S.ButtonOf(id); var l = b?.Q<Label>(className: "pt-btn__label"); var f = b?.Q(className: "pt-btn__face");
            if (l == null || f == null) { Check(false, id + ": no words on the refresh button"); return; }
            Rect lr = l.worldBound, fr = f.worldBound, br = b.worldBound;
            Check(l.text == "Refresh list" && lr.xMin >= fr.xMin + 8 && lr.xMax <= fr.xMax - 8, id + " reads \"" + l.text + "\" in full (words " + lr.width.ToString("0") + " wide in a " + fr.width.ToString("0") + " face)");
            var other = S.Element(beside); var close = S.ButtonOf("close");
            Check(other != null && !other.worldBound.Overlaps(br) && (close == null || !close.worldBound.Overlaps(br)), id + " touches neither " + beside + " nor the cross");
        }
        static bool Same(Rect a, Rect b) => Mathf.Abs(a.x - b.x) < 0.3f && Mathf.Abs(a.y - b.y) < 0.3f && Mathf.Abs(a.width - b.width) < 0.3f && Mathf.Abs(a.height - b.height) < 0.3f;

        /// <summary>One view's buttons under a real (synthetic) pointer, as a player's mouse would: hovering and pressing must only lift /
        /// sink the face (3.2 / 1.6 px, the prototype's .fbtn) and show the dots; the button, its neighbours and the card stay where they are.
        /// Also: the card fits the window whole, and there is no key-hint bar.  <paramref name="shot"/>: a picture while the first button is hovered.</summary>
        IEnumerator Steady(string cardName, string shot, string pressShot, params string[] ids)
        {
            var cardEl = S.Element(cardName); var stage = S.Element("pt-root");
            yield return Wait(0.35f);
            Check(S.Element("pt-prompts") == null, "no key-hint bar (removed at review)");
            float bottom = cardEl.worldBound.yMax + 6.4f, top = cardEl.worldBound.yMin;
            Check(top >= stage.worldBound.yMin && bottom <= stage.worldBound.yMax, cardName + " fits the window whole (card and lip " + top.ToString("0.#") + " to " + bottom.ToString("0.#") + ", window " + stage.worldBound.yMin.ToString("0.#") + " to " + stage.worldBound.yMax.ToString("0.#") + ")");
            for (int i = 0; i < ids.Length; i++)
            {
                var id = ids[i]; var b = S.ButtonOf(id);
                if (b == null) { Check(false, id + ": no such button"); continue; }
                var face = b.Q(className: "pt-btn__face"); var dots = b.Q(className: "pt-btn__dots");
                Rect b0 = b.worldBound, c0 = cardEl.worldBound;
                Pointer(EventType.MouseMove, b0.center); yield return Wait(0.2f);
                float hy = face.resolvedStyle.translate.y; bool hd = dots.resolvedStyle.display == DisplayStyle.Flex; Rect b1 = b.worldBound, c1 = cardEl.worldBound;
                if (i == 0 && shot != null) yield return Shot(shot);
                // pressed: a synthetic pointer-down doesn't switch on Unity's :active here, so the pressed look is also put on with
                // .is-pressed, which shares the :active rule in SidPlayTogether.uss (a real click shows it the same way)
                Pointer(EventType.MouseDown, b0.center); b.AddToClassList("is-pressed"); yield return Wait(0.2f);
                float py = face.resolvedStyle.translate.y; Rect b2 = b.worldBound, c2 = cardEl.worldBound;
                if (i == ids.Length - 1 && pressShot != null) yield return Shot(pressShot);
                b.RemoveFromClassList("is-pressed");
                Pointer(EventType.MouseMove, new Vector2(3, 3)); Pointer(EventType.MouseUp, new Vector2(3, 3));
                yield return Wait(0.2f);
                Check(Same(b0, b1) && Same(b0, b2) && Same(c0, c1) && Same(c0, c2), id + ": hover and press leave the button and the card in place (" + F(b0) + " / " + F(b1) + " / " + F(b2) + "; card " + F(c0) + " / " + F(c1) + " / " + F(c2) + ")");
                Check(Mathf.Abs(hy + 3.2f) < 0.3f && Mathf.Abs(py - 1.6f) < 0.3f && hd, id + ": hover lifts the face 3.2, press sinks it 1.6, with the dots (" + hy.ToString("0.#") + ", " + py.ToString("0.#") + ", dots " + hd + ")");
            }
        }

        /// <summary>Every text of the screen, hidden views included (buttons' labels too).</summary>
        static List<string> Texts() => S == null ? new List<string>() : S.Element("pt-root").Query<Label>().ToList()
            .Select(l => string.IsNullOrEmpty(l.name) ? l.text : S.TextOf(l.name) ?? l.text).Where(t => !string.IsNullOrEmpty(t)).ToList();

        // ------------------------------------------------------------ run
        IEnumerator Run()
        {
            yield return Wait(4f);
            Info("window " + Screen.width + "x" + Screen.height);
            yield return Until(() => SidTitleScreen.Current && SidTitleScreen.Current.Ready && SidTitleScreen.Current.Enabled("multiplayer"), 60);
            var title = SidTitleScreen.Current;
            Check(title && title.Enabled("multiplayer"), "the title is up with its Play Together button");
            if (!title) yield break;
            Check(title.TextOf("multiplayer") == "Play Together", "the title's button says \"Play Together\" (was \"Multiplayer\"): " + title.TextOf("multiplayer"));
            SidSave.Settings.hidePlayTogetherIntro = false;
            yield return Shot("00-title");

            SidPlayTogetherScreen.TownsOverride = () => PrototypeTowns;
            var stood = new List<string>();
            SidPlayTogetherScreen.ActionOverride = id => { if (id.StartsWith("visit:") || id == "start") { stood.Add(id); return true; } return false; };

            // ---- How Play Together Works (first time from the title)
            Check(title.Press("multiplayer"), "pressing Play Together on the title");
            yield return Until(() => S && S.Ready, 5);
            Check(S && S.Ready, "Play Together opens (UI Toolkit, SidPlayTogetherScreen)");
            if (!S) yield break;
            Check(S.gameObject.name == "Modal Play Together" && SidWindows.IsTop(S.gameObject) && SidGame.I.Mode == SidGame.GameMode.Window, "it is the top window and owns input");
            Check(S.CurrentView == SidPlayTogetherScreen.View.Intro, "the first visit opens on How Play Together Works");
            yield return Wait(0.6f);
            Check(S.TextOf("pt-intro-title") == "How Play Together Works", "intro title");
            Check(S.TextOf("pt-intro-lede") == "Play in the same seaside town at the same time as other real people, up to 8 together.", "intro lede");
            Check(Texts().Contains("What are towns?") && Texts().Contains("Visit a town, or open yours") && Texts().Contains("Your own game stays safe"), "the three explainer rows");
            Check(S.Has("intro-never") && S.Has("intro-ok") && S.Has("intro-close"), "Never Show Again, Got It and the cross");
            Check(S.Focused == "intro-ok", "Got It is the default button (" + S.Focused + ")");
            yield return Shot("01-intro");
            yield return Steady("pt-intro-card", "01b-hover-got-it", "01c-press-cross", "intro-ok", "intro-never", "intro-close");

            Check(Press("intro-never"), "Never Show Again");
            yield return null;
            Check(SidSave.Settings.hidePlayTogetherIntro, "the choice is kept (SidSettings.hidePlayTogetherIntro)");
            var saveDir = SidSave.Arg("-sidneySaveDir");
            bool onDisk = false;
            try { onDisk = Directory.GetFiles(saveDir, "*", SearchOption.AllDirectories).Any(f => { try { return File.ReadAllText(f).Contains("\"hidePlayTogetherIntro\": true") || File.ReadAllText(f).Contains("\"hidePlayTogetherIntro\":true"); } catch { return false; } }); } catch { }
            Check(onDisk, "and written to the settings file");
            Check(S.CurrentView == SidPlayTogetherScreen.View.Main, "it carries on to the town list");
            Check(S.ToastText == SidPlayTogetherScreen.TextNeverAgain, "toast: " + S.ToastText);
            yield return Shot("02-never-show-again");

            // ---- Towns you can visit
            yield return Wait(2.4f);
            Check(S.TextOf("pt-main-title") == "Play Together" && S.TextOf("pt-main-lede") == "Visit someone's town, or open yours for others.", "title and lede");
            Check(S.TextOf("pt-list-title") == "Towns you can visit", "list heading");
            Check(S.RowIds.SequenceEqual(new[] { "visit:sunny", "visit:light", "visit:blossom" }), "three towns, in order: " + string.Join(",", S.RowIds));
            Check(Texts().Contains("Sunny Cove") && Texts().Contains("3 of 8 people") && Texts().Contains("5 of 8 people") && Texts().Contains("1 of 8 people"), "names and \"n of 8 people\"");
            Check(S.Has("open-mine") && S.Has("refresh") && S.Has("close") && !S.EmptyShown, "Open Your Town, refresh and the cross; not the empty state");
            Worded("refresh", "pt-list-title");
            Check(S.Focused == "visit:sunny" && !S.FocusRingShown, "the first Visit is focused, no ring until a key is used (" + S.Focused + ")");
            var card = S.Element("pt-main-card").worldBound;
            Info("Play Together card " + F(card) + " (panel 1920 x 1080)");
            var stage = S.Element("pt-root").worldBound;
            Info("panel " + F(stage));
            Check(stage.height > 1079 && stage.width > 1919, "the whole 1920 x 1080 design fits the window, as the prototype's stage does (" + F(stage) + ")");
            Check(Mathf.Abs(card.width - 1180) < 1.5f && Mathf.Abs(card.center.x - stage.center.x) < 2, "the card is 1180 wide and centred");
            yield return Shot("03-open-towns");

            // ---- keys (the prototype's spatial focus)
            S.KeyForAudit(0, 1);
            Check(S.FocusRingShown && S.Focused == "visit:light", "Down: the ring, on the next town's Visit (" + S.Focused + ")");
            yield return Shot("04-focus-ring");
            S.KeyForAudit(0, 1); Check(S.Focused == "visit:blossom", "Down: the third town (" + S.Focused + ")");
            S.KeyForAudit(0, 1); Check(S.Focused == "open-mine", "Down: Open Your Town (" + S.Focused + ")");
            S.KeyForAudit(0, 1); Check(S.Focused == "close" || S.Focused == "refresh", "Down at the end wraps to the top (" + S.Focused + ")");
            S.KeyForAudit(0, 1); S.KeyForAudit(0, -1);
            S.PointerForAudit(); Check(!S.FocusRingShown, "the mouse hides the ring");
            yield return Steady("pt-main-card", "04b-hover-visit", null, "visit:light", "visit:sunny", "open-mine", "refresh", "close");

            // ---- refresh
            Check(Press("refresh"), "refresh");
            yield return Wait(0.25f);
            Check(S.Element("pt-towns").ClassListContains("is-loading"), "the list dims while it looks");
            yield return Shot("05-refreshing");
            yield return Until(() => S.ToastText != null, 3);
            Check(S.ToastText == SidPlayTogetherScreen.TextUpdated, "toast: " + S.ToastText);
            yield return Shot("06-list-updated");
            yield return Wait(2.4f);

            // ---- Visit ▸ Heading to … ▸ Cancel
            Check(Press("visit:sunny"), "Visit Sunny Cove");
            Check(stood.Contains("visit:sunny"), "one click starts the visit (stood in for)");
            yield return Wait(0.5f);
            Check(S.CurrentView == SidPlayTogetherScreen.View.Going && S.TextOf("pt-going-title") == "Heading to Sunny Cove…", "Heading to Sunny Cove… (" + S.TextOf("pt-going-title") + ")");
            Check(S.TextOf("pt-going-body") == "Your own progress stays safe." && S.Focused == "cancel", "with Cancel");
            yield return Shot("07-heading-to");
            yield return Steady("pt-going-card", null, null, "cancel");
            yield return Wait(0.1f);
            Check(SidWindows.Escape() && S.CurrentView == SidPlayTogetherScreen.View.Main, "Esc cancels the visit");
            Check(S.Focused == "visit:sunny", "back on the town's Visit (" + S.Focused + ")");

            // a visit that doesn't work comes back with a toast in plain words
            Press("visit:light"); yield return null;
            SidOnline.Report("Couldn't join Kim's public Sidney · AB12. That town is full (8 of 8 players).", SidOnline.Problem.Full);
            yield return null;
            Check(S.CurrentView == SidPlayTogetherScreen.View.Main && S.ToastText == "That town is full right now. Please choose another one.", "a full town: back to the list, toast: " + S.ToastText);
            yield return Shot("08-full-town");
            yield return Wait(3f);

            // ---- Open Your Town ▸ Your town is open! ▸ Start Playing / Back
            Check(Press("open-mine"), "Open Your Town");
            yield return Wait(0.5f);
            Check(S.CurrentView == SidPlayTogetherScreen.View.Opened && S.TextOf("pt-opened-title") == "Your town is open!", "Your town is open!");
            Check(S.TextOf("pt-opened-body") == "Other people can visit you now. Your own progress stays safe.", "its line");
            Check(S.Has("start") && S.Has("opened-back") && S.Focused == "start", "Start Playing (focused) and Back");
            yield return Shot("09-town-open");
            yield return Steady("pt-opened-card", "09b-hover-back", null, "opened-back", "start", "opened-close");
            Check(Press("start") && stood.Contains("start") && S.Opening, "Start Playing opens the town in one click (stood in for)");
            yield return Shot("10-opening");
            Check(Press("opened-back") && S.CurrentView == SidPlayTogetherScreen.View.Main && !S.Opening, "Back returns to the list");

            // ---- no towns open
            SidPlayTogetherScreen.TownsOverride = () => new SidOnline.OpenTown[0];
            S.RedrawForAudit();
            yield return Wait(0.6f);
            Check(S.EmptyShown && S.Has("empty-open") && S.Has("refresh-empty") && !S.Has("open-mine"), "the empty state, with its own Open Your Town");
            Worded("refresh-empty", "pt-empty-art");
            Check(S.TextOf("pt-empty-title") == "No towns are open right now." && S.TextOf("pt-empty-body") == "Open yours so others can visit.", "its copy");
            yield return Shot("11-empty");
            yield return Steady("pt-main-card", "11b-hover-open", null, "empty-open", "refresh-empty", "close");
            Check(Press("refresh-empty"), "refresh (empty)");
            yield return Until(() => S.ToastText != null, 3);
            Check(S.ToastText == SidPlayTogetherScreen.TextStillEmpty, "toast: " + S.ToastText);
            yield return Shot("12-still-empty");
            Check(Press("empty-open") && S.CurrentView == SidPlayTogetherScreen.View.Opened, "the empty state's Open Your Town opens the dialog");
            SidWindows.Escape(); yield return null;
            Check(S.CurrentView == SidPlayTogetherScreen.View.Main, "Esc: back from the dialog");

            // ---- no jargon anywhere
            var texts = Texts();
            var banned = new[] { "Multiplayer", "Join", "Create", "LAN", "Wi-Fi", "network", "code", "IP address", "Host", "server", "session", "Relay" };
            var found = texts.Where(t => banned.Any(b => t.IndexOf(b, StringComparison.OrdinalIgnoreCase) >= 0)).ToList();
            Check(found.Count == 0, "no technical words in Play Together (" + string.Join(" | ", found) + ")");
            Info("texts: " + string.Join(" | ", texts.Distinct()));

            // ---- Esc closes; reopening skips the intro now
            yield return null;
            Check(SidWindows.Escape(), "Esc on the list");
            yield return null;
            Check(!SidPlayTogetherScreen.Current && SidGame.I.Mode == SidGame.GameMode.Menu, "closes Play Together, back on the title");
            yield return Wait(0.6f);
            SidPlayTogetherScreen.TownsOverride = () => PrototypeTowns;
            Check(SidTitleScreen.Current && SidTitleScreen.Current.Press("multiplayer"), "Play Together again");
            yield return Until(() => S && S.Ready, 5);
            Check(S && S.CurrentView == SidPlayTogetherScreen.View.Main, "Never Show Again holds: straight to the towns");
            yield return Wait(0.2f);
            yield return Shot("13-opening-animation");
            Check(Press("close"), "the cross closes it");
            yield return null;

            // ---- the live list (Unity's online services, if this build reaches them)
            SidPlayTogetherScreen.TownsOverride = null; SidPlayTogetherScreen.ActionOverride = null;
            SidOnline.ShowPlay();
            yield return Until(() => S && S.Ready, 5);
            yield return Until(() => SidOnline.TownsKnown || SidOnline.TownsProblem != null, 20);
            yield return Wait(1f);
            Info("live list: " + SidOnline.OpenTowns.Count + " towns, known " + SidOnline.TownsKnown + ", problem " + (SidOnline.TownsProblem ?? "none") + ", relay " + SidOnline.RelayAvailable);
            Check(SidOnline.TownsKnown || SidOnline.TownsProblem != null, "the live list answered");
            yield return Shot("14-live-list");
            if (S) Press("close");
            yield return null;
            Check(!SidOnline.InSession && !SidOnline.Busy, "nothing connected during the audit");
        }
    }
}
