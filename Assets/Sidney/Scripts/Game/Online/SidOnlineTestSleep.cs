using System.Collections;
using System.Linq;
using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>The sleeping-together routines of the online test (Tools/test_online_on_d.ps1 -Scenario sleep | sleep3):
    /// the night may only end once every player in town is in bed, exactly once, and for everyone together.
    /// sleep: sleepguest goes to bed and gets up again while the host is up (no morning), sleephost goes to bed while
    /// the visitor is up (no morning), then the visitor goes to bed too: morning for both.
    /// sleep3: sleephost and sleepstay go to bed while sleepthird stays up (no morning); sleepthird leaves the session
    /// and the two left in town wake up.  Every step waits for what the others' games do, with a time limit.</summary>
    public partial class SidOnlineTest
    {
        int mornings, startDay;

        void CountMornings(int day) { mornings++; Event("morning of day " + day + " at " + SidSave.State.Clock); }

        void SleepSetup()
        {
            startDay = SidSave.State.day; mornings = 0;
            SidWorld.I.OnNewDay += CountMornings;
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
            s.minutes = 21 * 60; SidNetPlayer.Local.SendClock();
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
            yield return Until(() => mornings > 0, 90);
            if (expected == 2) Check(SidNetPlayer.All.Count(p => p) == 2, "the morning came once the player who stayed up had left");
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
            yield return new WaitForSecondsRealtime(4);
            Check(NightGoesOn, "the host in bed and us up: the night goes on");
            SidGame.I.TestSleep(); Event("to bed: everyone is asleep now");
            yield return Woke();
            yield return new WaitForSecondsRealtime(3);
        }

        IEnumerator SleepStayRoutine()
        {
            yield return Until(() => SidNetPlayer.Host && SidNetPlayer.Host.Asleep, 90); Check(waited, "saw the host go to bed");
            SleepSetup();
            yield return new WaitForSecondsRealtime(1);
            SidGame.I.TestSleep();
            yield return Until(() => SidGame.I.InBed, 5); Check(waited, "in bed, waiting for the others");
            yield return Woke();
            yield return new WaitForSecondsRealtime(3);
        }

        IEnumerator SleepThirdRoutine()
        {
            yield return Until(() => SidNetPlayer.All.Count(p => p && !p.IsOwner && p.Asleep) == 2, 90); Check(waited, "saw both others go to bed");
            SleepSetup();
            yield return new WaitForSecondsRealtime(5);
            Check(NightGoesOn && !SidGame.I.InBed, "two of three in bed and us up: the night goes on");
            Event("leaving the session while the others sleep");
        }
    }
}
