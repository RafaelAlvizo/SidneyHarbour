using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>Opt-in regression check using a copied save, never the player's live save.</summary>
    public sealed class SidMailboxAudit : MonoBehaviour
    {
        readonly List<string> checks = new List<string>();
        string report;
        int failures;
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (SidSave.Arg("-sidneyMailboxAudit") != null && SidSave.Arg("-sidneySaveDir") != null)
                new GameObject("Mailbox regression check").AddComponent<SidMailboxAudit>();
        }
        void Check(bool ok, string label)
        {
            if (!ok) failures++;
            checks.Add((ok ? "PASS " : "FAIL ") + label);
            File.WriteAllLines(Path.Combine(report, "checks.txt"), checks);
        }
        IEnumerator Start()
        {
            report = Path.GetFullPath(SidSave.Arg("-sidneyMailboxAudit"));
            Directory.CreateDirectory(report);
            yield return new WaitForSecondsRealtime(4);
            SidGame.I.Continue();
            float deadline = Time.realtimeSinceStartup + 60;
            while (!SidGame.I.Started && Time.realtimeSinceStartup < deadline) yield return null;
            Check(SidGame.I.Started, "copied existing adventure loads");
            if (SidGame.I.Started)
            {
                for (int pass = 0; pass < 2; pass++)
                {
                    yield return new WaitForSecondsRealtime(2);
                    var housing = SidHousing.I;
                    var home = housing.Mine;
                    Check(home != null && home.plot.id == "R_-13000_-9528", "saved Bevan Avenue home retained, pass " + pass);
                    var props = GameObject.Find("Sidney (town)").transform.Find("Props");
                    bool duplicate = false;
                    foreach (Transform post in props)
                        if (post.name == "mailbox_post" && Vector3.Distance(post.position, new Vector3(-128.7f, .18f, -87.6f)) < .1f) duplicate = true;
                    Check(!duplicate, "sidewalk mailbox removed with its colliders, pass " + pass);
                    Check(home != null && home.root.transform.Find("Your mailbox")
                        && home.mailbox && home.mailbox.Available, "garden mailbox visual and interaction retained, pass " + pass);
                    Check(home != null && home.mailbox,
                        "garden mailbox still present, pass " + pass);
                    if (home != null && home.mailbox)
                    {
                        bool wasRead = SidSave.State.Flag("read_letter");
                        SidSave.State.flags.Remove("read_letter");
                        SidGame.I.Interact(home.mailbox);
                        // a letter opens a window; the day's mail is only a message
                        Check(SidAccount.WelcomeLetterDue || SidGame.I.Mode == SidGame.GameMode.Play && !SidWindows.HasOpen, "garden mailbox gives the day's mail and no window, pass " + pass);
                        SidWindows.CloseAll();
                        if (wasRead) SidSave.State.SetFlag("read_letter");
                        else SidSave.State.flags.Remove("read_letter");
                        SidGame.I.Resume();
                    }
                    Check(home != null && home.door && home.door.target && home.ctx != null && home.furniture,
                        "home doorway, interior and furniture remain configured, pass " + pass);
                    if (pass == 0)
                    {
                        SidGame.I.SaveNow(false);
                        SidGame.I.QuitToMenu();
                        yield return new WaitForSecondsRealtime(1);
                        SidGame.I.Continue();
                        deadline = Time.realtimeSinceStartup + 60;
                        while (!SidGame.I.Started && Time.realtimeSinceStartup < deadline) yield return null;
                    }
                }
            }
            checks.Add("RESULT " + (failures == 0 ? "PASS" : "FAIL") + " failures=" + failures);
            File.WriteAllLines(Path.Combine(report, "checks.txt"), checks);
            Application.Quit(failures == 0 ? 0 : 1);
        }
    }
}
