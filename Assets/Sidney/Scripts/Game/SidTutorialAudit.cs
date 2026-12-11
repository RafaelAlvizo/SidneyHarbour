using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>Opt-in (-sidneyTutorialAudit &lt;dir&gt; -sidneySaveDir &lt;dir&gt;) play-through of the tutorial: the title's
    /// buttons, the newcomer offer, then all ten steps driven the way a player would (walking with the movement keys,
    /// turning the camera, jumping, E on each thing, the chat, the menu, the emotes, the car), a screenshot of each,
    /// and the way out to the title's Play window.  Writes checks.txt (PASS / FAIL lines) and quits with 0 when everything passed.
    /// Run by Tools/test_tutorial.ps1.  With -sidneyClickMove (test_tutorial.ps1 -ClickMove) the tutorial is played with
    /// the point and click controls instead, the way its own words then say: clicking where to walk, clicking on each
    /// thing to use it, and clicking past the log to hop it.</summary>
    public sealed class SidTutorialAudit : MonoBehaviour
    {
        readonly List<string> lines = new List<string>();
        string folder; int failures, errors, shot; bool finished;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (SidSave.Arg("-sidneyTutorialAudit") != null && SidSave.Arg("-sidneySaveDir") != null)
                new GameObject("Tutorial checks").AddComponent<SidTutorialAudit>();
        }
        void Awake()
        {
            folder = Path.GetFullPath(SidSave.Arg("-sidneyTutorialAudit")); Directory.CreateDirectory(folder);
            Application.logMessageReceived += Log;
            StartCoroutine(Run()); StartCoroutine(Watchdog());
        }
        void OnDestroy() { Application.logMessageReceived -= Log; SidPlayer.TestInput = Vector3.zero; SidPlayer.TestRun = false; }
        void Log(string m, string s, LogType t) { if (t == LogType.Error || t == LogType.Exception) { errors++; Write("ERROR " + m + " " + s.Split('\n')[0]); } }
        void Write(string line) { lines.Add(line); File.WriteAllLines(Path.Combine(folder, "checks.txt"), lines); }
        void Check(bool ok, string label) { if (!ok) failures++; Write((ok ? "PASS " : "FAIL ") + label); }
        IEnumerator Watchdog() { yield return new WaitForSecondsRealtime(420); if (!finished) { Check(false, "completes within seven minutes (stuck at step " + Step + ")"); Finish(); } }
        void Finish()
        {
            if (finished) return; finished = true;
            SidPlayer.TestInput = Vector3.zero; SidPlayer.TestRun = false;
            Write("RESULT " + (failures == 0 && errors == 0 ? "PASS" : "FAIL") + " failures=" + failures + " errors=" + errors);
            Application.Quit(failures == 0 && errors == 0 ? 0 : 1);
        }

        static SidTutorialWorld World => SidTutorial.I ? SidTutorial.I.TestWorld : null;
        static int Step => SidTutorial.I ? SidTutorial.I.TestStep : -2;
        static Vector3 Here => SidTutorialWorld.Local(SidPlayer.I.transform.position);
        static bool Playing => SidGame.I.Mode == SidGame.GameMode.Play;

        IEnumerator Until(System.Func<bool> p, float s = 30) { float end = Time.realtimeSinceStartup + s; while (!p() && Time.realtimeSinceStartup < end) yield return null; }
        IEnumerator Shot(string name)
        {
            yield return new WaitForSecondsRealtime(0.6f);
            ScreenCapture.CaptureScreenshot(Path.Combine(folder, (++shot).ToString("00") + "-" + name + ".png"));
            yield return new WaitForEndOfFrame();
            yield return new WaitForSecondsRealtime(0.3f);
        }
        IEnumerator StepIs(int i, string label) { yield return Until(() => Step == i && Playing, 40); Check(Step == i, "step " + (i + 1) + " begins: " + label); }

        /// <summary>Walk there the way a player does: turn the camera towards it and hold W.</summary>
        IEnumerator WalkTo(Vector3 local, float within, float seconds = 25, bool jog = false)
        {
            float end = Time.realtimeSinceStartup + seconds;
            SidPlayer.TestRun = jog;
            while (Time.realtimeSinceStartup < end)
            {
                var d = local - Here; d.y = 0;
                if (d.magnitude < within) break;
                if (Playing)
                {
                    SidCamera.I.yaw = Mathf.MoveTowardsAngle(SidCamera.I.yaw, Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg, 240 * Time.deltaTime);
                    SidPlayer.TestInput = new Vector3(0, 0, 1);
                }
                else SidPlayer.TestInput = Vector3.zero;
                yield return null;
            }
            SidPlayer.TestInput = Vector3.zero; SidPlayer.TestRun = false;
            yield return new WaitForSecondsRealtime(0.25f);
        }
        static bool Pointing => SidPov.Click;
        /// <summary>Point and click: turn the view towards a spot, point at it and click, as the mouse would.</summary>
        IEnumerator ClickOn(Vector3 world)
        {
            var d = world - SidPlayer.I.transform.position; d.y = 0;
            if (d.sqrMagnitude > 1f)
            {
                float target = Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg;
                for (float t = 0; t < 0.8f; t += Time.deltaTime) { SidCamera.I.yaw = Mathf.MoveTowardsAngle(SidCamera.I.yaw, target, 240 * Time.deltaTime); yield return null; }
            }
            yield return new WaitForSecondsRealtime(0.5f);
            var mover = SidPlayer.I.Click;
            mover.TestPointer = SidCamera.I.cam.WorldToScreenPoint(world);
            yield return null;
            mover.TestPress = true;
            yield return null; yield return null;
            mover.TestPointer = null;
        }
        /// <summary>Click on a spot of the meadow and wait for the walk there to end.</summary>
        IEnumerator ClickWalk(Vector3 local, float seconds = 20)
        {
            yield return ClickOn(SidTutorialWorld.World(new Vector3(local.x, 0.02f, local.z)));
            yield return new WaitForSecondsRealtime(0.2f);
            yield return Until(() => !SidPlayer.I.Click.Active, seconds);
            yield return new WaitForSecondsRealtime(0.3f);
        }

        IEnumerator Hold(Vector3 input, float seconds) { SidPlayer.TestInput = input; yield return new WaitForSecondsRealtime(seconds); SidPlayer.TestInput = Vector3.zero; yield return new WaitForSecondsRealtime(0.2f); }

        IEnumerator Run()
        {
            yield return Until(() => SidGame.I && SidPlayer.I && SidUI.RootRT, 60);
            yield return new WaitForSecondsRealtime(2);
            // the title: Play tutorial under Play
            Check(SidTitleScreen.Current != null && SidTitleScreen.Current.Visible("tutorial"), "the title screen has a Play tutorial link");
            yield return Shot("title");
            // the newcomer's offer (an automated run is never offered it by itself)
            Check(!SidTutorial.IsNewcomer, "automated runs are never offered the tutorial on Play");
            bool skipped = false;
            SidTutorial.TestOffer(() => skipped = true);
            yield return Shot("offer");
            SidWindows.CloseTop();
            yield return null;
            Check(skipped, "No thanks (or Esc) on the offer carries on to Play");

            // Play tutorial: a new life, straight into the meadow
            SidTutorial.StartFromTitle();
            yield return Until(() => SidTutorial.Active, 90);
            Check(SidTutorial.Active, "Play tutorial opens the practice meadow");
            if (!SidTutorial.Active) { Finish(); yield break; }
            Check(SidTutorialWorld.Inside(SidPlayer.I.transform.position), "the player stands in the meadow");
            yield return Until(() => SidWindows.HasOpen, 10);
            yield return Shot("intro");
            SidWindows.CloseTop();

            // 1. look around: turn the camera to each balloon
            yield return StepIs(0, "look around");
            yield return Shot("step1-look");
            float clock = SidSave.State.minutes;
            foreach (var b in World.Balloons)
            {
                var d = SidTutorialWorld.Local(b.position) - Here;
                float target = Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg;
                for (float t = 0; t < 1.2f; t += Time.deltaTime) { SidCamera.I.yaw = Mathf.MoveTowardsAngle(SidCamera.I.yaw, target, 200 * Time.deltaTime); yield return null; }
                yield return new WaitForSecondsRealtime(0.3f);
            }
            Check(Mathf.Abs(SidSave.State.minutes - clock) < 0.01f, "the town clock waits while you're in the meadow");
            SidCamera.I.yaw = 0;

            // 2. W A S D
            yield return StepIs(1, "walk with W A S D");
            yield return Shot("step2-walk");
            if (Pointing)
            {
                Check(Cursor.lockState == CursorLockMode.None, "point and click: the cursor is free in the meadow");
                foreach (var hop in new[] { new Vector3(0, 0, 3.5f), new Vector3(2.5f, 0, 2f), new Vector3(-3f, 0, 2.5f) })
                    yield return ClickWalk(Here + hop);
            }
            else
            {
                yield return Hold(new Vector3(0, 0, 1), 1.6f);
                yield return Hold(new Vector3(-1, 0, 0), 0.8f);
                yield return Hold(new Vector3(0, 0, -1), 0.8f);
                yield return Hold(new Vector3(1, 0, 0), 0.8f);
                yield return Hold(new Vector3(0, 0, 1), 1.2f);
            }

            // 3. through the three arches
            yield return StepIs(2, "walk and steer through the arches");
            yield return Shot("step3-arches");
            foreach (var a in SidTutorialWorld.ArchSpots)
            {
                if (Pointing) { yield return ClickWalk(a); continue; }       // (a click on the green glow under the arch)
                yield return WalkTo(a + new Vector3(0, 0, -1.8f), 0.4f);
                yield return WalkTo(a, 0.35f);
            }

            // 4. to the green square by the hedge
            yield return StepIs(3, "walk to the next stop");
            yield return Shot("step4-go");
            if (Pointing) yield return ClickWalk(SidTutorialWorld.GatePad); else yield return WalkTo(SidTutorialWorld.GatePad, 0.5f);

            // 5. jump, then over the log
            yield return StepIs(4, "jump");
            yield return Shot("step5-jump");
            SidPlayer.I.TestJump();
            yield return new WaitForSecondsRealtime(1.0f);
            if (Pointing)
            {
                // a click on the grass beyond the log: the walk goes straight at it and hops over by itself
                yield return ClickOn(SidTutorialWorld.World(new Vector3(0, 0.02f, SidTutorialWorld.LogZ + 3.5f)));
                yield return Until(() => Here.z > SidTutorialWorld.LogZ + 1.2f, 15);
                Check(Here.z > SidTutorialWorld.LogZ + 0.7f, "a click beyond the log hops over it");
                yield return Until(() => !SidPlayer.I.Click.Active, 6);
            }
            else
            {
                SidPlayer.TestRun = true; SidCamera.I.yaw = 0;
                SidPlayer.TestInput = new Vector3(0, 0, 1);
                yield return Until(() => Here.z > SidTutorialWorld.LogZ - 1.1f, 10);
                SidPlayer.I.TestJump();
                yield return Until(() => Here.z > SidTutorialWorld.LogZ + 1.2f, 6);
                SidPlayer.TestInput = Vector3.zero; SidPlayer.TestRun = false;
                Check(Here.z > SidTutorialWorld.LogZ + 0.7f, "a jump carries you over the log");
            }

            // 6. E on the neighbour, the bench, the mailbox and the flowers
            yield return StepIs(5, "use things with E");
            yield return Shot("step6-use");
            var w = World;
            foreach (var it in new[] { w.NeighbourSpot, w.BenchSeat, w.Mailbox, w.FlowerBox })
            {
                if (Pointing)
                {
                    // a click on the thing itself: walk up to it and use it
                    yield return ClickOn(it.transform.position + Vector3.up * 0.4f);
                    if (it == w.NeighbourSpot) yield return Shot("step6-prompt");
                    yield return Until(() => !SidPlayer.I.Click.Active, 15);
                    yield return new WaitForSecondsRealtime(0.8f);
                    if (it == w.BenchSeat)
                    {
                        Check(SidPlayer.I.IsSeated, "the click sits on the bench"); yield return Shot("step6-bench");
                        // and a click on the grass stands up again
                        yield return ClickOn(SidPlayer.I.transform.position + SidPlayer.I.transform.forward * 2.5f);
                        yield return Until(() => !SidPlayer.I.IsSeated, 3);
                        Check(!SidPlayer.I.IsSeated, "a click on the grass stands up from the bench");
                        yield return Until(() => !SidPlayer.I.Click.Active, 8);
                    }
                    if (it == w.Mailbox) { yield return Until(() => SidWindows.HasOpen, 3); Check(SidWindows.HasOpen, "the click opens the letter"); yield return Shot("step6-letter"); SidWindows.CloseTop(); }
                    if (it == w.FlowerBox) yield return Shot("step6-flowers");
                    yield return new WaitForSecondsRealtime(0.4f);
                    continue;
                }
                var spot = SidTutorialWorld.Local(it.transform.position);
                yield return WalkTo(new Vector3(spot.x, 0, spot.z), 0.6f);
                var face = it.transform.position - SidPlayer.I.transform.position; face.y = 0;
                if (face.sqrMagnitude > 0.01f) SidPlayer.I.transform.rotation = Quaternion.LookRotation(face);
                yield return null;
                Check(SidPlayer.I.Target == it, "the E prompt shows at the " + it.id);
                if (it == w.NeighbourSpot) yield return Shot("step6-prompt");
                SidGame.I.Interact(it);
                yield return new WaitForSecondsRealtime(0.8f);
                if (it == w.BenchSeat) { Check(SidPlayer.I.IsSeated, "E sits on the bench"); yield return Shot("step6-bench"); SidPlayer.I.Stand(); }
                if (it == w.Mailbox) { yield return Shot("step6-letter"); SidWindows.CloseTop(); }
                if (it == w.FlowerBox) yield return Shot("step6-flowers");
                yield return new WaitForSecondsRealtime(0.4f);
            }

            // 7. the practice chat
            yield return StepIs(6, "chat");
            SidNet.OpenChat();
            yield return Until(() => SidTutorialChat.IsOpen, 3);
            Check(SidTutorialChat.IsOpen, "T opens the practice chat in the meadow");
            SidTutorialChat.TestSend("Hello everyone!");
            yield return new WaitForSecondsRealtime(1.5f);
            yield return Shot("step7-chat");
            SidWindows.CloseTop();

            // 8. Esc: the game menu
            yield return StepIs(7, "the game menu");
            SidMenu.ShowPause();
            yield return Until(() => SidMenu.PauseOpen, 3);
            Check(SidPauseScreen.Current != null && SidPauseScreen.Current.Has("skip-step") && SidPauseScreen.Current.Has("leave-tutorial"), "the menu offers Skip this step and Leave the tutorial");
            yield return Shot("step8-menu");
            SidMenu.HidePause();

            // 9. emotes on the stage
            yield return StepIs(8, "emotes");
            yield return WalkTo(SidTutorialWorld.StageCentre, 0.6f);
            yield return new WaitForSecondsRealtime(0.8f);
            for (int e = 1; e <= 5; e++) { SidPlayer.I.PlayEmote(e); yield return new WaitForSecondsRealtime(e == 3 ? 0.1f : 1.2f); if (e == 3) yield return Shot("step9-dance"); }

            // 10. the car
            yield return StepIs(9, "driving");
            yield return Shot("step10-car");
            var door = SidTutorialWorld.Local(w.CarDoor);
            if (Pointing)
            {
                yield return ClickOn(w.Car.transform.position + Vector3.up * 0.4f);       // a click on the driver's door
                yield return Until(() => SidWindows.HasOpen, 20);
                Check(SidWindows.HasOpen, "a click on the driver's door walks over and opens it");
            }
            else
            {
                yield return WalkTo(new Vector3(door.x, 0, door.z), 0.5f);
                SidGame.I.Interact(w.Car);
            }
            yield return Until(() => SidWindows.HasOpen, 3);
            yield return Shot("step10-driving");
            SidWindows.CloseTop();

            // the farewell, and (the game is online only) back to the title's Play window to choose a town
            yield return Until(() => SidWindows.HasOpen && SidTutorial.I.TestStep == SidTutorial.Steps, 10);
            yield return Shot("farewell");
            SidWindows.CloseTop();
            yield return Until(() => !SidTutorial.Active && !SidGame.I.Started && SidGame.I.Mode == SidGame.GameMode.Menu, 15);
            yield return new WaitForSecondsRealtime(1.5f);
            Check(!SidTutorial.Active, "the tutorial ends after the farewell");
            Check(!SidGame.I.Started && SidGame.I.Mode == SidGame.GameMode.Menu, "the tutorial ends on the title, not in a town of your own");
            Check(GameObject.Find("Modal Play together"), "the Play window opens to choose a town");
            Check(SidSave.State.Flag(SidTutorial.DoneFlag), "finishing marks the tutorial done in the save");
            yield return Shot("play-window");
            Finish();
        }
    }
}
