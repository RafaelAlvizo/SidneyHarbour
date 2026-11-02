using System.Collections;
using System.Linq;
using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>The sleeping-together routines of the online test (Tools/test_online_on_d.ps1 -Scenario sleep | sleep3 | night):
    /// the night ends once at least one player is in bed and everyone not in the pause menu is too, or more than half of
    /// the town is; exactly once, and for everyone together.
    /// sleep: sleepguest goes to bed and gets up again while the host is up (no morning), sleephost goes to bed while
    /// the visitor is up (1 of 2: no morning) and chats from bed, then the visitor goes to bed too: morning for both.
    /// sleep3: sleephost goes to bed (1 of 3: no morning), then sleepstay (2 of 3): morning for all three, and sleepthird,
    /// who stayed up, starts the new day where it stands.
    /// night: the town clock runs on through the host's pause menu; nighthost goes to bed while nightguest's pause menu is
    /// open (morning); then both stay up past 2 am and dawn, with the visitor in an open window; nightguest leaves and finds
    /// its own day again.  Every step waits for what the others' games do, with a time limit.</summary>
    public partial class SidOnlineTest
    {
        int mornings, startDay;
        const string BedChat = "good night from bed";

        void CountMornings(int day) { mornings++; Event("morning of day " + day + " at " + SidSave.State.Clock); }

        void SleepSetup()
        {
            startDay = SidSave.State.day; mornings = 0;
            SidWorld.I.OnNewDay -= CountMornings; SidWorld.I.OnNewDay += CountMornings;
            Event("night of day " + startDay + ", " + SidSave.State.Clock);
        }

        bool NightGoesOn => SidSave.State.day == startDay && mornings == 0;

        /// <summary>After the morning: everyone checks the same things.</summary>
        IEnumerator Woke()
        {
            yield return Until(() => mornings > 0, 90);
            Check(waited, "the morning came");
            yield return Until(() => SidGame.I.Mode == SidGame.GameMode.Play && !SidGame.I.InBed, 15);
            yield return new WaitForSecondsRealtime(4);
            var s = SidSave.State;
            Check(s.day == startDay + 1, "woke up on day " + (startDay + 1) + " (day " + s.day + ")");
            Check(mornings == 1, "the night ended exactly once (" + mornings + ")");
            Check(s.Hours >= 7 && s.Hours < 9.5f, "it is morning (" + s.Clock + ")");
            Check(!SidGame.I.InBed && SidGame.I.Mode == SidGame.GameMode.Play, "up and playing again");
        }

        IEnumerator SleepHostRoutine()
        {
            int expected = int.TryParse(Arg("-sidneyOnlineTestGuests"), out var n) ? n : 1;
            float give = Time.unscaledTime + 120;
            while (SidNetPlayer.All.Count(p => p && !p.IsOwner && p.Visible) < expected && Time.unscaledTime < give) yield return null;
            t0 = Time.unscaledTime;
            Event("visitors in town: sleep routine starts");
            var s = SidSave.State;
            s.minutes = 21 * 60;                      // the town clock takes it from here
            SleepSetup();
            var visitor = SidNetPlayer.All.FirstOrDefault(p => p && !p.IsOwner && p.PlayerName == "visitor");
            if (expected == 1)
            {
                // the visitor tries the bed first and gets up again: no morning while we are up
                yield return Until(() => visitor && visitor.Asleep, 60); Check(waited, "saw the visitor go to bed");
                yield return Until(() => visitor && !visitor.Asleep, 30); Check(waited, "saw the visitor get up again");
                Check(NightGoesOn, "the visitor in bed and us up: the night went on");
            }
            yield return new WaitForSecondsRealtime(2);
            SidGame.I.TestSleep();
            yield return Until(() => SidGame.I.InBed, 5); Check(waited, "in bed, waiting for the others");
            float clock = s.minutes;
            yield return new WaitForSecondsRealtime(3);
            Check(s.minutes > clock, "the clock keeps running while we wait in bed");
            Check(SidGame.I.InBed && NightGoesOn, "still night while someone is up");
            // the chat works from bed: its box opens over the dark, Esc closes it (not the bed), and what we say goes out
            SidChat.Open();
            yield return null; yield return null;
            Check(SidChatView.InputOpen && SidGame.I.InBed, "the chat box opens while we wait in bed");
            SidWindows.Escape();
            Check(!SidChatView.InputOpen && SidGame.I.InBed && SidGame.I.Mode == SidGame.GameMode.Cutscene, "Esc closes the chat box and we stay in bed");
            SidChat.Send(BedChat);
            yield return Until(() => SidChat.Lines.Any(l => l.kind == SidChat.Kind.Me && l.text == BedChat), 10); Check(waited, "a line sent from bed went out");
            yield return Until(() => mornings > 0, 90);
            if (expected == 2) Check(SidNetPlayer.All.Count(p => p) == 3, "the morning came with two of three in bed, the third still in town");
            yield return Woke();
            // stay until the visitors have gone, so their checks see us
            float until = Time.unscaledTime + 25;
            while (SidNetPlayer.All.Count > 1 && Time.unscaledTime < until) yield return null;
        }

        IEnumerator SleepGuestRoutine()
        {
            yield return Until(() => SidSave.State.Hours >= 20.9f, 60); Check(waited, "the host's evening reached us");
            SleepSetup();
            yield return new WaitForSecondsRealtime(2);
            SidGame.I.TestSleep();
            yield return Until(() => SidGame.I.InBed, 5); Check(waited, "in bed while the host is up");
            yield return new WaitForSecondsRealtime(5);
            Check(SidGame.I.InBed && NightGoesOn, "the host is up: the night goes on");
            SidGame.I.TestWakeUp(); Event("get up again");
            yield return Until(() => SidGame.I.Mode == SidGame.GameMode.Play && !SidGame.I.InBed, 10); Check(waited, "got up again, back in town");
            Check(NightGoesOn, "getting up kept the same night");
            yield return Until(() => SidNetPlayer.Host && SidNetPlayer.Host.Asleep, 60); Check(waited, "saw the host go to bed");
            yield return Until(() => SidChat.Lines.Any(l => l.kind == SidChat.Kind.Player && l.text == BedChat), 20); Check(waited, "the host chatted from bed");
            Check(NightGoesOn, "the host in bed and us up: the night goes on");
            SidGame.I.TestSleep(); Event("to bed: everyone is asleep now");
            yield return Woke();
            yield return new WaitForSecondsRealtime(3);
        }

        IEnumerator SleepStayRoutine()
        {
            yield return Until(() => SidNetPlayer.Host && SidNetPlayer.Host.Asleep, 90); Check(waited, "saw the host go to bed");
            SleepSetup();
            yield return new WaitForSecondsRealtime(5);              // the host checks the night goes on while it is alone in bed
            SidGame.I.TestSleep();
            yield return Until(() => SidGame.I.InBed, 5); Check(waited, "in bed, waiting for the others");
            yield return Woke();
            yield return new WaitForSecondsRealtime(3);
        }

        IEnumerator SleepThirdRoutine()
        {
            yield return Until(() => SidNetPlayer.Host && SidNetPlayer.Host.Asleep, 90); Check(waited, "saw the host go to bed");
            SleepSetup();
            yield return new WaitForSecondsRealtime(2);
            Check(NightGoesOn && !SidGame.I.InBed, "one of three in bed and us up: the night goes on");
            yield return Until(() => mornings > 0, 60); Check(waited, "the morning came while we stayed up (two of three in bed)");
            yield return new WaitForSecondsRealtime(2);
            var s = SidSave.State;
            Check(s.day == startDay + 1 && mornings == 1, "the new day began where we stood, once (day " + s.day + ", " + mornings + " morning(s))");
            Check(s.Hours >= 7 && s.Hours < 9.5f, "it is morning (" + s.Clock + ")");
            Check(!SidGame.I.InBed && SidGame.I.Mode == SidGame.GameMode.Play, "never sent to bed, still playing");
            yield return new WaitForSecondsRealtime(3);
        }

        IEnumerator NightHostRoutine()
        {
            float give = Time.unscaledTime + 120;
            while (!SidNetPlayer.All.Any(p => p && !p.IsOwner && p.Visible) && Time.unscaledTime < give) yield return null;
            t0 = Time.unscaledTime;
            var s = SidSave.State; var visitor = SidNetPlayer.All.FirstOrDefault(p => p && !p.IsOwner);
            s.day += 4; s.minutes = 20 * 60;                          // the town clock takes it from here
            Event("town clock moved to day " + s.day + ", " + s.Clock);
            yield return new WaitForSecondsRealtime(4);
            // the pause menu doesn't stop the town's clock
            yield return PauseSimulation(visitor);
            // Exercise the visitor's menu too, while our scaled-time walking keeps replicating.
            yield return Until(() => visitor && visitor.InPauseMenu, 30); Check(waited, "saw the visitor test its pause menu");
            StartCircle(1.9f, 4f);
            yield return Until(() => visitor && !visitor.InPauseMenu, 30); Check(waited, "visitor resumed after testing its menu");
            StopWalk();
            // a visitor in the pause menu doesn't hold up the night
            yield return Until(() => visitor && visitor.InPauseMenu, 30); Check(waited, "saw the visitor open its pause menu");
            SleepSetup();
            SidGame.I.TestSleep();
            yield return Woke();
            // Stay outside past the former deadline, then through a natural dawn.
            yield return new WaitForSecondsRealtime(3);
            s.minutes = 25 * 60 + 54;
            SleepSetup();
            var outside = SidPlayer.I.transform.position;
            yield return Until(() => SidChat.Lines.Any(l => l.text == "night window ready"), 20);
            Check(waited, "visitor is reading a window before the former deadline");
            yield return new WaitForSecondsRealtime(10);
            Check(s.minutes > 26 * 60 && NightGoesOn, "clock continues beyond 2 am without skipping the night");
            Check(!SidGame.I.InBed && SidGame.I.Mode == SidGame.GameMode.Play, "still exploring after 2 am");
            Check(Vector3.Distance(outside, SidPlayer.I.transform.position) < .3f, "no forced return home at 2 am");
            Check(NoCurfewText(), "no curfew warnings or prompts after 2 am");
            SidDishes.Open(); yield return null;
            Check(SidMini.Active && SidGame.I.Mode == SidGame.GameMode.Minigame, "online activity opens after 2 am");
            s.minutes = 30 * 60 + 54;
            yield return Until(() => mornings > 0, 20);
            Check(waited && s.day == startDay + 1 && mornings == 1, "natural dawn advances the shared day once");
            Check(!SidGame.I.InBed && SidMini.Active && SidGame.I.Mode == SidGame.GameMode.Minigame, "online activity continues through natural dawn");
            Check(Vector3.Distance(outside, SidPlayer.I.transform.position) < .3f, "natural dawn leaves the player outside");
            if (SidMini.Active) SidMini.Active.Quit();
            float leave = Time.unscaledTime + 30;
            while (SidNetPlayer.All.Count > 1 && Time.unscaledTime < leave) yield return null;
        }

        IEnumerator NightGuestRoutine()
        {
            var s = SidSave.State;
            yield return Until(() => s.homeDay > 0, 20); Check(waited, "our own day waits in the save while we visit (day " + s.homeDay + ")");
            int home = s.homeDay;
            yield return Until(() => SidNetPlayer.Host && SidNetPlayer.Host.InPauseMenu, 60); Check(waited, "saw the host open its pause menu");
            float m0 = s.minutes;
            StartCircle(1.9f, 4f);
            yield return Until(() => SidNetPlayer.Host && !SidNetPlayer.Host.InPauseMenu, 30);
            StopWalk();
            Check(s.minutes - m0 >= 5, "the town's clock ran on while the host was paused (+" + (s.minutes - m0).ToString("0.0", Inv) + " min)");
            yield return PauseSimulation(SidNetPlayer.Host);
            yield return new WaitForSecondsRealtime(2);     // let the host observe our resume before the sleep check
            // our pause menu open: the host alone in bed ends the night
            SleepSetup();
            SidMenu.ShowPause();
            yield return Until(() => mornings > 0, 60); Check(waited, "the morning came while our pause menu was open");
            yield return new WaitForSecondsRealtime(2);
            Check(s.day == startDay + 1 && mornings == 1 && s.Hours >= 7 && s.Hours < 9.5f, "a new morning, once (day " + s.day + ", " + s.Clock + ")");
            SidMenu.HidePause();
            // Reading a window at 2 am must not dismiss it or send us home.
            yield return Until(() => s.Hours >= 25.85f, 60); Check(waited, "the host's late night reached us");
            SleepSetup();
            var outside = SidPlayer.I.transform.position;
            SidWindows.Controls();
            SidChat.Send("night window ready");
            yield return Until(() => s.minutes > 26 * 60, 30);
            Check(waited && NightGoesOn, "visitor clock continues beyond 2 am in the same night");
            Check(!SidGame.I.InBed && SidWindows.HasOpen && SidGame.I.Mode == SidGame.GameMode.Window, "window remains open after 2 am");
            Check(NoCurfewText(), "visitor sees no curfew warnings or prompts");
            yield return Until(() => mornings > 0, 35);
            Check(waited && s.day == startDay + 1 && mornings == 1, "visitor receives natural dawn exactly once");
            Check(!SidGame.I.InBed && SidWindows.HasOpen && SidGame.I.Mode == SidGame.GameMode.Window, "window remains open through natural dawn");
            Check(Vector3.Distance(outside, SidPlayer.I.transform.position) < .3f, "visitor stays outside all night");
            SidWindows.CloseAll();
            // home again
            SidOnline.Leave();
            yield return new WaitForSecondsRealtime(3);
            Check(s.day == home && s.homeDay == 0, "back home: our own day " + home + " again (day " + s.day + ")");
            SidMenu.ShowPause();
            float soloTime = Time.time, soloMinutes = s.minutes;
            yield return new WaitForSecondsRealtime(2);
            Check(SidMenu.PauseOpen && Time.timeScale == 0 && Time.time == soloTime && s.minutes == soloMinutes, "solo pause still freezes simulation and clock");
            SidMenu.HidePause(); yield return null;
            Check(Time.timeScale == 1 && SidGame.I.CanUseGameplayInput, "solo resume restores gameplay");
        }

        static bool NoCurfewText() => !FindObjectsByType<UnityEngine.UI.Text>(FindObjectsSortMode.None)
            .Any(t => t.text.Contains("Head home to bed") || t.text.Contains("Everyone will be sent to bed")
                || t.text.Contains("Morning comes at 2:00") || t.text.Contains("waiting for you in bed")
                || t.text.Contains("Nora walked you home"));

        IEnumerator NightSoloRoutine()
        {
            var s = SidSave.State;
            SidPlayer.I.frozen = true;
            s.minutes = 23 * 60 + 54;
            SleepSetup();
            var outside = SidPlayer.I.transform.position;
            // Accelerate only the solo clock so midnight, the old deadline and dawn are all crossed by Update.
            float speed = SidWorld.I.minutesPerSecond;
            SidWorld.I.minutesPerSecond = 60;
            yield return Until(() => s.minutes > 26 * 60 + 6, 15);
            Check(waited && NightGoesOn, "solo clock passes midnight and 2 am without skipping the night");
            Check(!SidGame.I.InBed && SidGame.I.Mode == SidGame.GameMode.Play, "solo player keeps exploring after 2 am");
            Check(Vector3.Distance(outside, SidPlayer.I.transform.position) < .3f, "solo player remains outside");
            Check(NoCurfewText(), "solo has no curfew messages");
            float nightLight = SidWorld.I.sun ? SidWorld.I.sun.intensity : -1;
            yield return Until(() => mornings > 0, 15);
            yield return new WaitForSecondsRealtime(.3f);
            Check(waited && s.day == startDay + 1 && mornings == 1, "solo natural dawn advances the day once");
            Check(!SidGame.I.InBed && SidGame.I.Mode == SidGame.GameMode.Play, "solo natural dawn preserves gameplay");
            Check(Vector3.Distance(outside, SidPlayer.I.transform.position) < .3f, "solo natural dawn does not return home");
            Check(SidWorld.I.sun && SidWorld.I.sun.intensity > nightLight, "lighting brightens naturally from night to morning");
            SidWorld.I.minutesPerSecond = speed;
            // Normal night activities still open; time in solo windows retains its existing pause behavior.
            s.minutes = 27 * 60;
            SidDishes.Open(); yield return null;
            Check(SidMini.Active && SidGame.I.Mode == SidGame.GameMode.Minigame, "solo activity opens at 3 am");
            if (SidMini.Active) SidMini.Active.Quit();
            SidGame.I.TestSleep();
            yield return Until(() => s.day == startDay + 2 && SidGame.I.Mode == SidGame.GameMode.Play, 15);
            Check(waited, "voluntary solo sleep still advances the day and returns to play");
        }

        // Check actual scaled simulation, not just the unscaled network clock. The other player walks during this menu.
        IEnumerator PauseSimulation(SidNetPlayer other)
        {
            SidMenu.ShowPause(); SidMenu.ShowPause();
            Check(SidMenu.PauseOpen && Time.timeScale == 1 && !SidGame.I.CanUseGameplayInput, "online menu keeps simulation running and blocks local gameplay input");
            var playerAt = SidPlayer.I.transform.position;
            var otherAt = other.transform.position;
            var probe = new GameObject("Pause physics probe");
            probe.transform.position = playerAt + Vector3.up * 100;
            probe.AddComponent<Rigidbody>();     // no collider: isolated from gameplay
            float probeY = probe.transform.position.y, scaled = Time.time, minutes = SidSave.State.minutes;
            float until = Time.unscaledTime + 8, moved = 0;
            var settings = FindObjectsByType<UnityEngine.UI.Button>(FindObjectsSortMode.None)
                .First(b => b.GetComponentInChildren<UnityEngine.UI.Text>()?.text == "Settings");
            settings.onClick.Invoke();
            yield return new WaitForSecondsRealtime(2);
            Check(SidMenu.PauseOpen && Time.timeScale == 1 && !SidGame.I.CanUseGameplayInput, "online settings keeps simulation running and blocks gameplay input");
            SidMenu.Back();
            SidWindows.Controls();
            yield return new WaitForSecondsRealtime(2);
            Check(SidWindows.HasOpen && Time.timeScale == 1 && !SidGame.I.CanUseGameplayInput, "controls over online menu keeps simulation running");
            SidWindows.CloseTop();
            Check(SidMenu.PauseOpen && SidGame.I.Mode == SidGame.GameMode.Paused && Time.timeScale == 1, "closing controls returns to running online menu");
            while (Time.unscaledTime < until)
            {
                moved = Mathf.Max(moved, Vector3.Distance(otherAt, other.transform.position));
                yield return null;
            }
            Check(Time.time - scaled >= 6 && probeY - probe.transform.position.y > 5, "scaled time and physics advance during online pause");
            Destroy(probe);
            Check(SidSave.State.minutes - minutes >= 6, "town clock advances during online pause");
            Check(moved > 1 && other.Visible, "other player's movement remains visible during online pause");
            var displacement = SidPlayer.I.transform.position - playerAt; displacement.y = 0;
            Check(displacement.magnitude < .2f, "menu does not drive or teleport local player");
            SidMenu.HidePause(); yield return null;
            Check(!SidMenu.PauseOpen && SidOnline.InSession && Time.timeScale == 1 && SidGame.I.CanUseGameplayInput
                && Cursor.lockState == CursorLockMode.Locked, "resume returns to ongoing session with gameplay controls");
        }
    }
}
