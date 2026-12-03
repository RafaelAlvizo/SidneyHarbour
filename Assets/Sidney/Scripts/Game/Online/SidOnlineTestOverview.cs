using System.Collections;
using System.Linq;
using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>The Town Overview routines of the online test (Tools/test_online_on_d.ps1 -Scenario overview), played with
    /// the point and click controls players have (-sidneyClickMove): the host opens Town Overview and pans, turns and zooms
    /// across the town while the visitor walks round it; the visitor sees the host stand perfectly still the whole time,
    /// and the host sees the visitor keep walking.  Then the other way round.  Each side checks that its own character never
    /// moved (here, and as it publishes itself to the others), that the session and the town clock carry on, and that going
    /// back to the Follow view puts the camera back on its character with the controls in its hands.</summary>
    public partial class SidOnlineTest
    {
        /// <summary>Town Overview for <paramref name="seconds"/>, moving the camera all over, watching <paramref name="other"/>:
        /// how far it moved here and whether it stayed in town the whole time.</summary>
        IEnumerator OverviewSession(SidNetPlayer other, float seconds, System.Action<float, bool> watched)
        {
            var g = SidGame.I; var pl = SidPlayer.I; var cam = SidCamera.I;
            float clock0 = SidSave.State.minutes;
            var at = pl.transform.position;
            bool entered = SidPov.SetView(SidPov.ViewMode.TownOverview, false);
            yield return null; yield return null;
            Check(entered && g.Mode == SidGame.GameMode.Overview && cam.mode == SidCamera.CamMode.Overview && SidPov.Current == SidPov.ViewMode.TownOverview,
                "Town Overview opens in the online town");
            Event("town overview on");
            float path = 0, drift = 0, netDrift = 0, camTravel = 0, highest = 0; bool stayed = true;
            Vector3 last = other ? other.transform.position : Vector3.zero, camLast = cam.transform.position;
            var me = SidNetPlayer.Local;
            for (float t = 0; t < seconds; t += Time.unscaledDeltaTime)
            {
                // pan along, turn and zoom in and out, the way a player looks round the town
                float dt = Time.unscaledDeltaTime;
                SidTownOverview.TestPan = new Vector2(Mathf.Sin(t * 0.7f), 1) * 22f * dt;
                SidTownOverview.TestTurn = 14f * dt;
                SidTownOverview.TestZoom = Mathf.Sin(t * 0.9f) * 0.4f * dt;
                yield return null;
                drift = Mathf.Max(drift, Vector3.Distance(pl.transform.position, at));
                if (me) netDrift = Mathf.Max(netDrift, Vector3.Distance(me.transform.position, at));
                camTravel += Vector3.Distance(cam.transform.position, camLast); camLast = cam.transform.position;
                highest = Mathf.Max(highest, cam.transform.position.y - at.y);
                if (!other || !other.Visible || !SidNetPlayer.All.Contains(other)) { stayed = false; continue; }
                path += Vector3.Distance(last, other.transform.position); last = other.transform.position;
            }
            SidTownOverview.TestPan = Vector2.zero; SidTownOverview.TestTurn = 0; SidTownOverview.TestZoom = 0;
            Check(drift < 0.05f, "our character stood still through Town Overview (moved " + drift.ToString("0.000") + " m)");
            Check(netDrift < 0.3f, "and the copy of us the others are sent stayed on that spot too (" + netDrift.ToString("0.000") + " m)");
            Check(camTravel > 80f && highest > 25f, "the overview camera flew over the town (" + camTravel.ToString("0") + " m travelled, up to " + highest.ToString("0") + " m above us)");
            Check(SidOnline.InSession && SidNetPlayer.Local && g.Mode == SidGame.GameMode.Overview, "still in the session, still in Town Overview");
            Check(SidSave.State.minutes > clock0, "the town clock ran on in Town Overview (" + (SidSave.State.minutes - clock0).ToString("0.0") + " min)");
            watched(path, stayed);
            SidPov.SetView(SidPov.ViewMode.Follow, false);
            float until = Time.unscaledTime + 4;
            while (SidTownOverview.Active && Time.unscaledTime < until) yield return null;
            yield return null;
            float back = Vector3.Distance(cam.transform.position, pl.transform.position + Vector3.up * 1.4f);
            Check(!SidTownOverview.Active && g.Mode == SidGame.GameMode.Play && cam.mode == SidCamera.CamMode.Follow && cam.target == pl.transform && back < 12f,
                "back to the Follow view: the camera is on our character again (" + back.ToString("0.0") + " m away)");
            Check(Vector3.Distance(pl.transform.position, at) < 0.05f, "and our character is still where it was left");
            Event("town overview off");
        }

        // ------------------------------------------------------------ the host looks over the town first
        IEnumerator OverviewHostRoutine()
        {
            float give = Time.unscaledTime + 120;
            while (SidNetPlayer.All.Count(p => p && !p.IsOwner && p.Visible) < 1 && Time.unscaledTime < give) yield return null;
            t0 = Time.unscaledTime;
            Event("visitor in town: overview routine starts");
            Check(SidPov.Click, "playing with the point and click controls players have");
            var visitor = SidNetPlayer.All.FirstOrDefault(p => p && !p.IsOwner);
            yield return At(7);
            yield return OverviewSession(visitor, 12, (path, stayed) =>
            {
                Check(stayed, "the visitor stayed in town, seen here, while we looked over the town");
                Check(path > 6, "the visitor kept walking here while we were in Town Overview (" + path.ToString("0.0") + " m)");
            });
            // now we walk while the visitor looks over the town
            yield return At(25); StartCircle(2.4f, 4f); Event("walk circle while the visitor is in Town Overview");
            yield return At(52); StopWalk(); Event("stop");
            float until = Time.unscaledTime + 40;
            while (SidNetPlayer.All.Count > 1 && Time.unscaledTime < until) yield return null;
        }

        // ------------------------------------------------------------ the visitor walks, then looks over the town
        IEnumerator OverviewGuestRoutine()
        {
            yield return Until(() => SidNetPlayer.Host && SidNetPlayer.Host.Visible, 60);
            var host = SidNetPlayer.Host;
            if (!host) { Check(false, "the host is here"); yield break; }
            Check(SidPov.Click, "playing with the point and click controls players have");
            yield return At(4); StartCircle(2.4f, 5f); Event("walk circle while the host is in Town Overview");
            // the host opens the overview at 7 s and leaves it at about 19 s: well inside that, it must not move at all here
            bool hostStayed = true; float hostPath = 0; Vector3 hostLast = host.transform.position; bool sampling = false;
            while (Now() < 24)
            {
                yield return null;
                if (!host || !host.Visible) { hostStayed = false; continue; }
                bool inside = Now() > 9.5f && Now() < 18f;
                if (inside && sampling) hostPath += Vector3.Distance(hostLast, host.transform.position);
                sampling = inside; hostLast = host.transform.position;
            }
            StopWalk(); Event("stop");
            Check(hostStayed, "the host stayed in town, seen here, while in Town Overview");
            Check(hostPath < 0.3f, "the host stood still here the whole time it looked over the town (" + hostPath.ToString("0.00") + " m)");
            yield return At(30);
            yield return OverviewSession(host, 12, (path, stayed) =>
            {
                Check(stayed, "the host stayed in town, seen here, while we looked over the town");
                Check(path > 6, "the host kept walking here while we were in Town Overview (" + path.ToString("0.0") + " m)");
            });
            yield return At(48);
            Event("leaving");
        }
    }
}
