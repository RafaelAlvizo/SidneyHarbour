using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>The photo mode routines of the online test (Tools/test_online_on_d.ps1 -Scenario photo): the host opens photo
    /// mode, takes three photos and strikes a pose while the visitor walks round it; the visitor sees the host stay in town
    /// (and dance), and the host sees the visitor walk the whole time.  Then the other way round: the visitor takes photos
    /// while the host walks.  Each side checks that its session, clock and player carry on, that its photos are saved as
    /// separate files (into the test folder), and that leaving gives back the play camera.</summary>
    public partial class SidOnlineTest
    {
        readonly List<SidPhotoMode.Result> shots = new List<SidPhotoMode.Result>();

        void PhotoSetup()
        {
            SidPhotoMode.FolderOverride = Path.Combine(dir, role + "-photos");
            SidPhotoMode.BackupOverride = Path.Combine(dir, role + "-photos-backup");
            SidPhotoMode.Finished += r => shots.Add(r);
        }

        /// <summary>Photo mode for <paramref name="seconds"/>, three photos and (optionally) a dance, watching
        /// <paramref name="other"/>: how far it moved here and whether it stayed in town the whole time.</summary>
        IEnumerator PhotoSession(SidNetPlayer other, float seconds, bool dance, System.Action<float, bool> watched)
        {
            var g = SidGame.I;
            float clock0 = SidSave.State.minutes;
            bool entered = SidPhotoMode.Enter();
            yield return null; yield return null;
            Check(entered && g.Mode == SidGame.GameMode.Photo && SidCamera.I.mode == SidCamera.CamMode.Photo, "photo mode opens in the online town");
            Event("photo mode on");
            int before = shots.Count;
            float path = 0; bool stayed = true; Vector3 last = other ? other.transform.position : Vector3.zero;
            int snapped = 0; bool posed = false;
            for (float t = 0; t < seconds; t += Time.unscaledDeltaTime)
            {
                yield return null;
                SidPhotoMode.TestLook = new Vector2(Mathf.Sin(t) * 0.3f, 0);         // slowly framing the shot
                if (snapped < 3 && t > 2 + snapped * 3) { SidPhotoMode.Snap(); snapped++; Event("photo " + snapped); }
                if (dance && !posed && t > 2) { posed = true; Emote(3, "dance on (photo pose)"); }
                if (!other || !other.Visible || !SidNetPlayer.All.Contains(other)) { stayed = false; continue; }
                path += Vector3.Distance(last, other.transform.position); last = other.transform.position;
            }
            SidPhotoMode.TestLook = Vector2.zero;
            if (dance && posed) Emote(3, "dance off");
            if (dance) Check(posed, "struck a pose (dance) in photo mode");
            float until = Time.unscaledTime + 10;
            while (shots.Count < before + 3 && Time.unscaledTime < until) yield return null;
            var mine = shots.Skip(before).ToList();
            Check(mine.Count == 3 && mine.All(r => r.ok && File.Exists(r.path)), "three photos saved during the session (" + string.Join(", ", mine.Select(r => r.ok ? r.FileName : r.message)) + ")");
            Check(mine.Select(r => r.path).Distinct().Count() == mine.Count, "each photo is its own file");
            Check(SidOnline.InSession && SidNetPlayer.Local && g.Mode == SidGame.GameMode.Photo, "still in the session, still in photo mode");
            Check(SidSave.State.minutes > clock0, "the town clock ran on in photo mode (" + (SidSave.State.minutes - clock0).ToString("0.0") + " min)");
            watched(path, stayed);
            SidPhotoMode.Exit();
            yield return null; yield return null;
            Check(g.Mode == SidGame.GameMode.Play && SidCamera.I.mode == SidCamera.CamMode.Follow && SidCamera.I.target == SidPlayer.I.transform, "leaving photo mode gives back the play camera");
            Event("photo mode off");
        }

        // ------------------------------------------------------------ the host takes photos first
        IEnumerator PhotoHostRoutine()
        {
            float give = Time.unscaledTime + 120;
            while (SidNetPlayer.All.Count(p => p && !p.IsOwner && p.Visible) < 1 && Time.unscaledTime < give) yield return null;
            t0 = Time.unscaledTime;
            Event("visitor in town: photo routine starts");
            PhotoSetup();
            var visitor = SidNetPlayer.All.FirstOrDefault(p => p && !p.IsOwner);
            yield return At(7);
            yield return PhotoSession(visitor, 12, true, (path, stayed) =>
            {
                Check(stayed, "the visitor stayed in town, seen here, while we took photos");
                Check(path > 6, "the visitor kept walking here while we were in photo mode (" + path.ToString("0.0") + " m)");
            });
            // now we walk while the visitor takes photos
            yield return At(25); StartCircle(2.4f, 4f); Event("walk circle while the visitor takes photos");
            yield return At(52); StopWalk(); Event("stop");
            float until = Time.unscaledTime + 40;
            while (SidNetPlayer.All.Count > 1 && Time.unscaledTime < until) yield return null;
        }

        // ------------------------------------------------------------ the visitor walks, then takes photos
        IEnumerator PhotoGuestRoutine()
        {
            yield return Until(() => SidNetPlayer.Host && SidNetPlayer.Host.Visible, 60);
            var host = SidNetPlayer.Host;
            if (!host) { Check(false, "the host is here"); yield break; }
            PhotoSetup();
            ulong hostId = host.OwnerClientId;
            yield return At(4); StartCircle(2.4f, 5f); Event("walk circle while the host takes photos");
            bool hostStayed = true;
            while (Now() < 24) { yield return null; if (!host || !host.Visible) hostStayed = false; }
            StopWalk(); Event("stop");
            Check(hostStayed, "the host stayed in town, seen here, while in photo mode");
            Check(seen.Contains("dancing " + hostId), "the host's photo pose (a dance) was seen here");
            yield return At(30);
            yield return PhotoSession(host, 12, false, (path, stayed) =>
            {
                Check(stayed, "the host stayed in town, seen here, while we took photos");
                Check(path > 6, "the host kept walking here while we were in photo mode (" + path.ToString("0.0") + " m)");
            });
            yield return At(48);
            Event("leaving");
        }
    }
}
