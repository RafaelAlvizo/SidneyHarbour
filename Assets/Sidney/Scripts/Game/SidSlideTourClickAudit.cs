using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.EventSystems;
using UButton = UnityEngine.UI.Button;

namespace SidneyHarbor.Game
{
    /// <summary>Clicks Summer's three tutorial buttons (SidSlideTour) the way a player does: with a pointer that goes
    /// through the event system (what is under it, press, release, click), not by calling the buttons.  SidSlideTourAudit
    /// calls them, so it cannot see a click that never arrives.  Every click must take the tutorial one step, the first
    /// time: at reading pace, without waiting (while the place is still being set up and the box is coming in), as a tap
    /// (pressed and released within one frame), near the edges of a button, Previous on every slide, and Skip Tutorial.
    /// Each frame it also notes whether Continue could be pressed where it stands.
    /// Run with -sidneySlideTourClicks &lt;folder&gt; -sidneySaveDir &lt;folder&gt; -sidneyClickMove (Tools/test_slide_tour_clicks.ps1).
    ///
    /// With -sidneySlideTourRealClicks the mouse is left alone: the tutorial is opened and the game writes where its
    /// buttons are (state.txt) and what it hears of the mouse and the window's focus (events.txt), for a script that
    /// clicks with the real mouse (Tools/test_slide_tour_real_clicks.ps1).  It ends when that script writes "stop".</summary>
    [DefaultExecutionOrder(-30000)]
    public sealed class SidSlideTourClickAudit : MonoBehaviour
    {
        /// <summary>What was seen of one dialogue while it was up.</summary>
        sealed class Seen { public string name; public float up, hidden, blocked, edge, longest, staged = -1; public string blockedBy, edgeBy; }

        const int Reading = 0, Quick = 1, Taps = 2;
        static readonly float[] Delays = { 0, .04f, .08f, .12f, .16f, .2f, .3f, .5f };
        static readonly CultureInfo Plain = CultureInfo.InvariantCulture;

        readonly List<string> lines = new List<string>();
        readonly Dictionary<string, Seen> seen = new Dictionary<string, Seen>();
        SidTestPointer mouse; UButton hooked;
        string folder, round = "start"; int failures, errors, clicks, firstTime, nextCount, previousCount, skipCount; bool finished;
        // the real mouse (-sidneySlideTourRealClicks)
        bool real, lastApp = true, lastHeeds = true; (int, int) lastStep = (-2, -2); float stateAt;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (SidSave.Arg("-sidneySlideTourClicks") != null && SidSave.Arg("-sidneySaveDir") != null)
                new GameObject("Tutorial click checks").AddComponent<SidSlideTourClickAudit>();
        }
        void Awake()
        {
            folder = Path.GetFullPath(SidSave.Arg("-sidneySlideTourClicks")); Directory.CreateDirectory(folder);
            real = System.Environment.GetCommandLineArgs().Contains("-sidneySlideTourRealClicks");
            Application.logMessageReceived += Log;
            StartCoroutine(Run()); StartCoroutine(Watchdog());
        }
        void OnDestroy() => Application.logMessageReceived -= Log;
        void Log(string m, string s, LogType t) { if (t == LogType.Error || t == LogType.Exception) { errors++; Write("ERROR " + m + " " + (s ?? "").Split('\n')[0]); } }
        void Write(string line) { lines.Add(line); File.WriteAllLines(Path.Combine(folder, "checks.txt"), lines); }
        void Check(bool ok, string label) { if (!ok) failures++; Write((ok ? "PASS " : "FAIL ") + label); }
        IEnumerator Watchdog() { yield return new WaitForSecondsRealtime(1500); if (!finished) { Check(false, "completes within twenty-five minutes (stuck in " + round + " on slide " + (SidSlideTour.Index + 1) + ")"); Finish(); } }
        void Finish()
        {
            if (finished) return; finished = true;
            if (!real) Report();
            Write("RESULT " + (failures == 0 && errors == 0 ? "PASS" : "FAIL") + " failures=" + failures + " errors=" + errors + (real ? "" : " clicks=" + clicks + " first-time=" + firstTime));
            Application.Quit(failures == 0 && errors == 0 ? 0 : 1);
        }
        IEnumerator Until(System.Func<bool> p, float s = 30) { float end = Time.realtimeSinceStartup + s; while (!p() && Time.realtimeSinceStartup < end) yield return null; }

        // ---------------------------------------------------------------- the pointer
        void Install()
        {
            mouse = SidTestPointer.Install();
            Check(mouse, "an event system with its input module, and the checks' pointer in place of the mouse");
            if (mouse) mouse.Stepped += Watch;
        }

        void Update() { if (real) Publish(); }

        /// <summary>Each frame, before the event system looks at the pointer: a note of what a press would meet where
        /// Continue stands.</summary>
        void Watch()
        {
            var next = SidSlideTour.NextButton;
            if (!SidSlideTour.Locked || !next) return;
            int i = SidSlideTour.Index, k = SidSlideTour.Line; string key = round + "/" + i + "/" + k;
            if (!seen.TryGetValue(key, out var s)) seen[key] = s = new Seen { name = round + ": slide " + (i + 1) + " (" + SidSlideTour.Slides[i].stop + ") dialogue " + (k + 1) };
            float dt = Time.unscaledDeltaTime;
            s.up += dt; s.longest = Mathf.Max(s.longest, dt);
            if (s.staged < 0 && SidSlideTour.Staged) s.staged = s.up;
            if (SidSlideTour.CardAlpha < .05f) s.hidden += dt;
            var box = SidSlideTour.ButtonOnScreen(next);
            var top = SidTestPointer.Top(box.center);
            if (!SidTestPointer.Within(next, top)) { s.blocked += dt; s.blockedBy ??= SidTestPointer.Trail(top) + " (box " + SidSlideTour.CardAlpha.ToString("0.00", Plain) + ")"; }
            // (just inside each end of it)
            foreach (var x in new[] { box.xMin + 5, box.xMax - 5 })
            {
                top = SidTestPointer.Top(new Vector2(x, box.center.y));
                if (!SidTestPointer.Within(next, top)) { s.edge += dt; s.edgeBy ??= SidTestPointer.Trail(top); }
            }
        }

        void Hook()
        {
            var n = SidSlideTour.NextButton;
            if (!n || n == hooked) return;
            hooked = n;
            n.onClick.AddListener(() => { nextCount++; if (real) Event("Continue was clicked"); });
            SidSlideTour.PreviousButton.onClick.AddListener(() => { previousCount++; if (real) Event("Previous was clicked"); });
            SidSlideTour.SkipButton.onClick.AddListener(() => { skipCount++; if (real) Event("Skip Tutorial was clicked"); });
        }

        static (int index, int line) Now => (SidSlideTour.Index, SidSlideTour.Line);
        static (int index, int line) After((int index, int line) at)
        {
            if (at.line < SidSlideTour.Slides[at.index].speech.Length - 1) return (at.index, at.line + 1);
            return at.index >= SidSlideTour.Count - 1 ? (-1, -1) : (at.index + 1, 0);
        }
        static (int index, int line) Before((int index, int line) at) =>
            at.line > 0 ? (at.index, at.line - 1) : at.index > 0 ? (at.index - 1, SidSlideTour.Slides[at.index - 1].speech.Length - 1) : at;

        /// <summary>Clicks a button once and checks that this one click did its step.  A click that did nothing is
        /// tried again (as a player would), so the run goes on and the checks say how many it took.</summary>
        IEnumerator Click(UButton b, Vector2 at, Vector2 release, bool tap, string label, (int index, int line) want)
        {
            Hook();
            for (int attempt = 1; attempt <= 3; attempt++)
            {
                int counted = nextCount + previousCount + skipCount; var from = Now;
                string before = "box " + SidSlideTour.CardAlpha.ToString("0.00", Plain) + (SidSlideTour.Staged ? ", place set up" : ", place being set up") + ", under the pointer: " + SidTestPointer.Under(at);
                yield return mouse.Click(at, release, tap);
                bool heard = nextCount + previousCount + skipCount == counted + 1, moved = Now == want;
                clicks++;
                if (heard && moved) { if (attempt == 1) firstTime++; Check(attempt == 1, label + (attempt == 1 ? "" : ": took " + attempt + " clicks")); yield break; }
                Write("INFO " + label + ": click " + attempt + " at " + at.ToString("F0") + " did " + (heard ? "reach the button but left the tutorial at " + Now + " (wanted " + want + ")" : "not reach the button")
                    + " (from " + from + "; before: " + before + "; after: " + SidTestPointer.Under(release) + ")");
                if (heard) break;
            }
            Check(false, label);
            // (go on from where the click should have led)
            if (b && Now != want && SidSlideTour.Locked) { b.onClick.Invoke(); yield return null; }
        }

        // ---------------------------------------------------------------- the rounds
        IEnumerator Open()
        {
            yield return Until(() => SidTitleScreen.Current != null && SidTitleScreen.Current.Ready && SidGame.I.Mode == SidGame.GameMode.Menu && !SidSlideTour.Busy, 60);
            yield return new WaitForSecondsRealtime(1.5f);
            var title = SidTitleScreen.Current;
            Check(title != null && title.Press("tutorial"), round + ": press Play Tutorial");
            yield return Until(() => SidSlideTour.Locked && SidSlideTour.Index == 0, 180);
            Check(SidSlideTour.Locked && SidSlideTour.Index == 0, round + ": the tutorial opens on slide 1");
        }

        IEnumerator Closed(string how)
        {
            yield return Until(() => !SidSlideTour.Locked && SidTitleScreen.Current != null && SidGame.I.Mode == SidGame.GameMode.Menu, 30);
            Check(!SidSlideTour.Locked && SidTitleScreen.Current != null && SidGame.I.Mode == SidGame.GameMode.Menu, round + ": " + how + " goes back to the title screen");
        }

        /// <summary>Continue on every dialogue of every slide, to Finish Tutorial.</summary>
        IEnumerator Through(int pace)
        {
            for (int n = 0; n < 60 && SidSlideTour.Locked; n++)
            {
                var at = Now; var s = SidSlideTour.Slides[at.index];
                string label = round + ": slide " + (at.index + 1) + " (" + s.stop + ") dialogue " + (at.line + 1) + ": " + SidSlideTour.NextText;
                if (pace == Reading)
                {
                    yield return Until(() => SidSlideTour.Staged && SidSlideTour.CardAlpha > .99f, 40);
                    yield return new WaitForSecondsRealtime(.5f);
                }
                else
                {
                    float wait = Delays[n % Delays.Length];
                    if (wait > 0) yield return new WaitForSecondsRealtime(wait);
                    label += " (" + (wait * 1000).ToString("0") + " ms after the last click)";
                }
                var next = SidSlideTour.NextButton;
                var box = SidSlideTour.ButtonOnScreen(next);
                // (a player who clicks on without waiting leaves the pointer where it is while the button stays under it)
                Vector2 point = pace != Reading && box.Contains(mouse.At) ? mouse.At : box.center;
                yield return Click(next, point, point, pace == Taps, label, After(at));
            }
        }

        /// <summary>Previous and then Continue on every slide, near the ends of the buttons and with a hand that moves a
        /// little between press and release, then Skip Tutorial.</summary>
        IEnumerator BackAndForth()
        {
            for (int n = 0; n < 40 && SidSlideTour.Locked && SidSlideTour.Index < SidSlideTour.Count - 1; n++)
            {
                yield return Until(() => SidSlideTour.Staged && SidSlideTour.CardAlpha > .99f, 40);
                yield return new WaitForSecondsRealtime(.35f);
                var at = Now; string name = round + ": slide " + (at.index + 1) + " (" + SidSlideTour.Slides[at.index].stop + ") dialogue " + (at.line + 1);
                var previous = SidSlideTour.PreviousButton;
                if (at.index > 0 && at.line == 0)
                {
                    Check(previous && previous.isActiveAndEnabled, name + ": Previous shows");
                    var pb = SidSlideTour.ButtonOnScreen(previous);
                    var p = n % 2 == 0 ? pb.center : new Vector2(pb.xMin + 6, pb.yMax - 6);
                    yield return Click(previous, p, p, false, name + ": Previous" + (n % 2 == 0 ? "" : ", at its top left corner"), Before(at));
                    // straight on again, without waiting for the place before to be set up, at the end of Previous nearest Continue
                    var nb = SidSlideTour.ButtonOnScreen(SidSlideTour.NextButton);
                    var q = n % 2 == 0 ? nb.center : new Vector2(nb.xMin + 6, nb.center.y);
                    yield return Click(SidSlideTour.NextButton, q, q, n % 3 == 0, name + ": Continue again, straight after Previous" + (n % 2 == 0 ? "" : ", at its left-hand end"), at);
                    yield return Until(() => SidSlideTour.Staged && SidSlideTour.CardAlpha > .99f, 40);
                    yield return new WaitForSecondsRealtime(.2f);
                }
                var next = SidSlideTour.NextButton; var box = SidSlideTour.ButtonOnScreen(next);
                Vector2 press, release; string how;
                switch (n % 4)
                {
                    case 0: press = release = new Vector2(box.xMax - 6, box.center.y); how = "at its right-hand end"; break;
                    case 1: press = release = new Vector2(box.xMin + 6, box.yMin + 6); how = "at its bottom left corner"; break;
                    case 2: press = box.center + new Vector2(-20, 4); release = press + new Vector2(14, -9); how = "the pointer moving between press and release"; break;
                    default: press = release = new Vector2(box.center.x, box.yMax - 5); how = "at its top edge"; break;
                }
                yield return Click(next, press, release, false, name + ": Continue, " + how, After(at));
                // ...and at once again at one end of it (the slide may just have changed: the box is still coming in)
                if (n % 2 == 0 && SidSlideTour.Locked && SidSlideTour.Index < SidSlideTour.Count - 1)
                {
                    var from = Now; next = SidSlideTour.NextButton; box = SidSlideTour.ButtonOnScreen(next);
                    bool right = n % 4 == 0;
                    var p = new Vector2(right ? box.xMax - 6 : box.xMin + 6, right ? box.center.y : box.yMax - 5);
                    yield return Click(next, p, p, false, round + ": slide " + (from.index + 1) + " dialogue " + (from.line + 1) + ": Continue at its " + (right ? "right-hand end" : "top left corner") + ", straight after the last click", After(from));
                }
            }
            if (!SidSlideTour.Locked) yield break;
            yield return Until(() => SidSlideTour.Staged && SidSlideTour.CardAlpha > .99f, 40);
            yield return new WaitForSecondsRealtime(.4f);
            var skip = SidSlideTour.SkipButton; var sb = SidSlideTour.ButtonOnScreen(skip);
            yield return Click(skip, sb.center, sb.center, false, round + ": Skip Tutorial on slide " + (SidSlideTour.Index + 1), (-1, -1));
        }

        /// <summary>What a slide's staging relies on: stopping a coroutine that waits on another.  Does the one it waits
        /// on stop too?</summary>
        int inner;
        IEnumerator Inner() { for (int f = 0; f < 20; f++) { inner++; yield return null; } }
        IEnumerator Outer() { yield return Inner(); inner += 1000; }
        IEnumerator Nested()
        {
            inner = 0;
            var c = StartCoroutine(Outer());
            yield return null; yield return null;
            int at = inner; StopCoroutine(c);
            for (int f = 0; f < 8; f++) yield return null;
            Check(inner == at, "a slide's staging stops whole when the next slide is asked for (a stopped coroutine's inner one stops too: " + at + " then " + inner + ")");
        }

        IEnumerator Run()
        {
            yield return Until(() => SidGame.I && SidPlayer.I && SidUI.RootRT && SidTitleScreen.Current != null && SidTitleScreen.Current.Ready, 90);
            yield return new WaitForSecondsRealtime(2);
            Write("INFO window " + Screen.width + " x " + Screen.height + ", " + Application.targetFrameRate + " fps asked, vsync " + QualitySettings.vSyncCount);
            if (real) { yield return RealRun(); yield break; }
            Install();
            if (!mouse) { Finish(); yield break; }
            yield return Nested();

            round = "reading pace"; yield return Open();
            if (!SidSlideTour.Locked) { Finish(); yield break; }
            yield return Through(Reading); yield return Closed("Finish Tutorial");

            round = "without waiting"; yield return Open();
            if (!SidSlideTour.Locked) { Finish(); yield break; }
            yield return Through(Quick); yield return Closed("Finish Tutorial");

            round = "taps"; yield return Open();
            if (!SidSlideTour.Locked) { Finish(); yield break; }
            yield return Through(Taps); yield return Closed("Finish Tutorial");

            round = "back and forth"; yield return Open();
            if (!SidSlideTour.Locked) { Finish(); yield break; }
            yield return BackAndForth(); yield return Closed("Skip Tutorial");
            Finish();
        }

        /// <summary>What was seen of each dialogue: only the ones where Continue could not be pressed for a while, or the
        /// box was out of sight for long, and the slowest frames.</summary>
        void Report()
        {
            foreach (var s in seen.Values)
            {
                if (s.blocked <= 0 && s.edge <= 0 && s.hidden < .3f && s.longest < .4f) continue;
                Write("INFO " + s.name + ": up " + s.up.ToString("0.00", Plain) + " s, place set up after " + (s.staged < 0 ? "never" : s.staged.ToString("0.00", Plain) + " s") + ", box out of sight " + s.hidden.ToString("0.00", Plain) + " s, longest frame " + s.longest.ToString("0.00", Plain) + " s"
                    + (s.blocked > 0 ? ", Continue's middle not pressable for " + s.blocked.ToString("0.00", Plain) + " s (" + s.blockedBy + " was there)" : "")
                    + (s.edge > 0 ? ", its ends not pressable for " + s.edge.ToString("0.00", Plain) + " s (" + s.edgeBy + ")" : ""));
            }
            float blocked = seen.Values.Sum(s => s.blocked), edge = seen.Values.Sum(s => s.edge), hidden = seen.Values.Sum(s => s.hidden);
            Check(blocked <= 0 && edge <= 0, "Continue can be pressed where it stands, end to end, on every frame of every dialogue (its middle out of reach " + blocked.ToString("0.00", Plain) + " s, its ends " + edge.ToString("0.00", Plain) + " s, over " + seen.Count + " dialogues shown; the box out of sight " + hidden.ToString("0.00", Plain) + " s in all)");
        }

        // ---------------------------------------------------------------- the real mouse
        /// <summary>The tutorial is opened (again each time it closes) and left to the real mouse, until the script that
        /// clicks writes "stop" into the folder.</summary>
        IEnumerator RealRun()
        {
            string stop = Path.Combine(folder, "stop");
            for (int r = 1; r <= 8 && !File.Exists(stop); r++)
            {
                round = "real mouse " + r; yield return Open();
                if (!SidSlideTour.Locked) break;
                while (SidSlideTour.Locked && !File.Exists(stop)) yield return null;
                if (File.Exists(stop)) break;
                yield return Closed("the last click");
            }
            Finish();
        }

        void Event(string what)
        {
            try { File.AppendAllText(Path.Combine(folder, "events.txt"), Time.realtimeSinceStartup.ToString("0.000", Plain) + " f" + Time.frameCount + " " + what + "\n"); }
            catch (IOException) { }
        }

        static string Box(UButton b)
        {
            if (!b || !b.isActiveAndEnabled) return "none";
            var r = SidSlideTour.ButtonOnScreen(b);
            return string.Format(Plain, "{0:0.0} {1:0.0} {2:0.0} {3:0.0}", r.xMin, r.yMin, r.width, r.height);
        }

        /// <summary>Each frame: what the game hears of the mouse and of the window's focus (events.txt), and where the
        /// tutorial and its buttons are (state.txt; pixels from the window's bottom left corner).</summary>
        void Publish()
        {
            var es = EventSystem.current;
            bool app = Application.isFocused, heeds = es && es.isFocused;
            if (app != lastApp) { lastApp = app; Event("the window " + (app ? "has the focus" : "lost the focus")); }
            if (heeds != lastHeeds) { lastHeeds = heeds; Event("the event system " + (heeds ? "heeds" : "ignores") + " the pointer"); }
            if (Input.GetMouseButtonDown(0)) Event("mouse button down at " + ((Vector2)Input.mousePosition).ToString("F0") + " (window focus " + (app ? 1 : 0) + ", event system " + (heeds ? 1 : 0) + ") over " + SidTestPointer.Under(Input.mousePosition));
            if (Input.GetMouseButtonUp(0)) Event("mouse button up at " + ((Vector2)Input.mousePosition).ToString("F0") + " (window focus " + (app ? 1 : 0) + ", event system " + (heeds ? 1 : 0) + ")");
            Hook();
            var now = Now;
            if (now != lastStep) { lastStep = now; Event(now.index < 0 ? "the tutorial is closed" : "the tutorial is at slide " + (now.index + 1) + " dialogue " + (now.line + 1)); }
            if (Time.unscaledTime < stateAt) return;
            stateAt = Time.unscaledTime + .04f;
            bool locked = SidSlideTour.Locked;
            var state = new[]
            {
                "frame=" + Time.frameCount,
                "locked=" + (locked ? 1 : 0), "index=" + now.index, "line=" + now.line,
                "staged=" + (SidSlideTour.Staged ? 1 : 0), "alpha=" + SidSlideTour.CardAlpha.ToString("0.00", Plain),
                "focused=" + (app ? 1 : 0), "heeds=" + (heeds ? 1 : 0),
                "screen=" + Screen.width + " " + Screen.height,
                "next=" + Box(locked ? SidSlideTour.NextButton : null), "previous=" + Box(locked ? SidSlideTour.PreviousButton : null), "skip=" + Box(locked ? SidSlideTour.SkipButton : null),
                "last=" + (locked && now.index == SidSlideTour.Count - 1 && now.line == SidSlideTour.Slides[now.index].speech.Length - 1 ? 1 : 0),
                "heard=" + nextCount + " " + previousCount + " " + skipCount,
                "end=1",
            };
            try { File.WriteAllLines(Path.Combine(folder, "state.txt"), state); }
            catch (IOException) { }
        }
    }
}
