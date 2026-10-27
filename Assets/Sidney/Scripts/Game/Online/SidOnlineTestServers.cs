using System.Collections;
using System.IO;
using System.Linq;
using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>Public / private town routines for SidOnlineTest (Tools/test_servers_on_d.ps1, Relay only).  The script
    /// steers the copies with files in the test folder:
    /// <list type="bullet">
    /// <item>srvhold: a player in a town (host or guest) who waits until -sidneyOnlineTestExpect players are in, checks
    /// the town's kind (-sidneyOnlineTestTown public|private) and size (-sidneyOnlineTestCap), writes ROLE-ready.txt,
    /// and leaves when ROLE-leave.txt or end.txt appears.</item>
    /// <item>srvprobe: stays on the title screen; a code no town uses must fail as a bad code, then the code in
    /// full-code.txt (a full town) as full.</item>
    /// <item>srvopen: played public while only a private town is open (phost-code.txt): must host a new public town.</item>
    /// <item>srvpublic: played public after that: must be a visitor in the opener's town (opener-code.txt).</item>
    /// </list></summary>
    public partial class SidOnlineTest
    {
        int Expect => int.TryParse(Arg("-sidneyOnlineTestExpect"), out var n) ? n : 2;
        string FileText(string name) { try { var f = Path.Combine(dir, name); return File.Exists(f) ? File.ReadAllText(f).Trim() : null; } catch { return null; } }
        void Mark(string name, string text = "") { try { File.WriteAllText(Path.Combine(dir, name), text); } catch { } }
        bool AllHere(int n) => SidNetPlayer.All.Count(p => p) >= n && SidNetPlayer.All.Where(p => p && !p.IsOwner).All(p => p.Visible);

        IEnumerator WaitFor(System.Func<bool> ok, float seconds)
        {
            float until = Time.unscaledTime + seconds;
            while (!ok() && Time.unscaledTime < until) yield return null;
        }

        /// <summary>Wait for the end of the last attempt to play online: in a town, or a problem reported.</summary>
        IEnumerator Outcome(float seconds) => WaitFor(() => SidOnline.InSession || SidOnline.LastProblem != SidOnline.Problem.None, seconds);

        IEnumerator HoldRoutine()
        {
            int expect = Expect;
            yield return WaitFor(() => AllHere(expect), 150);
            Check(AllHere(expect), "all " + expect + " players in town and visible (saw " + SidNetPlayer.All.Count(p => p) + ")");
            Event("players here: " + string.Join(", ", SidNetPlayer.All.Where(p => p).Select(p => p.PlayerName)));
            var town = Arg("-sidneyOnlineTestTown");
            if (town != null) Check(SidOnline.Town.ToString().ToLowerInvariant() == town, "the town is " + town + " (" + SidOnline.Town + ")");
            if (int.TryParse(Arg("-sidneyOnlineTestCap"), out var cap)) Check(SidOnline.MaxPlayers == cap, "the town holds " + cap + " players (" + SidOnline.MaxPlayers + ")");
            yield return new WaitForSecondsRealtime(2);
            yield return Shoot("town");
            Mark(role + "-ready.txt", SidOnline.Code ?? "");
            bool Told() => FileText(role + "-leave.txt") != null || FileText("end.txt") != null;
            yield return WaitFor(() => Told() || !SidOnline.InSession, 900);
            Check(SidOnline.InSession || Told(), "stayed in the town until told to leave");     // the host may go first at the end
            Event("leaving");
            SidOnline.Leave();
            yield return new WaitForSecondsRealtime(2);
        }

        IEnumerator ProbeRoutine()
        {
            while (!SidGame.I) yield return null;
            yield return new WaitForSecondsRealtime(4);
            t0 = Time.unscaledTime;
            // a code no town uses
            SidOnline.JoinByCode("QQ7QQ7");
            yield return Outcome(90);
            Event("bad code: " + SidOnline.LastProblem + " / " + SidOnline.Status);
            Check(!SidOnline.InSession && SidOnline.LastProblem == SidOnline.Problem.BadCode && SidOnline.Status.Contains("No town uses the code"), "a code no town uses is refused as a bad code: \"" + SidOnline.Status + "\"");
            // a full town
            yield return WaitFor(() => FileText("full-code.txt") != null, 240);
            var full = FileText("full-code.txt");
            if (full == null) Check(false, "the full town was ready (full-code.txt)");
            else
            {
                yield return new WaitForSecondsRealtime(3);         // joins are rate limited
                SidOnline.JoinByCode(full);
                yield return Outcome(120);
                Event("full town " + full + ": " + SidOnline.LastProblem + " / " + SidOnline.Status);
                Check(!SidOnline.InSession && SidOnline.LastProblem == SidOnline.Problem.Full && SidOnline.Status.Contains("full"), "a full town turns us away as full: \"" + SidOnline.Status + "\"");
            }
            Check(!SidOnline.InSession && SidGame.I.Mode == SidGame.GameMode.Menu, "still on the title screen, offline, after both refusals");
            Check(!events.Any(e => e.Contains(" ERR ")), "no errors or exceptions logged");
            Write(true);
            Application.Quit();
        }

        /// <summary>srvopen (with -sidneyOnlinePublic): no public town is open in this pool, only a private one
        /// (phost-code.txt), so Play public must open a new public town, as its host.</summary>
        IEnumerator OpenRoutine()
        {
            var privateCode = FileText("phost-code.txt");
            Event("play public: " + SidOnline.Town + " code " + SidOnline.Code + (SidOnline.IsHost ? " (host)" : ""));
            Check(SidOnline.IsPublic, "Play public put us in a public town (" + SidOnline.Town + ")");
            Check(privateCode != null && SidOnline.Code != privateCode, "Play public skipped the open private town " + privateCode);
            Check(SidOnline.IsHost, "with no public town open, Play public opened a new one");
            yield return HoldRoutine();
        }

        /// <summary>srvpublic (with -sidneyOnlinePublic): must arrive as a visitor in the open public town (opener-code.txt).</summary>
        IEnumerator PublicGuestRoutine()
        {
            var openCode = FileText("opener-code.txt"); var privateCode = FileText("phost-code.txt");
            Check(!SidOnline.IsHost && SidOnline.IsPublic, "joined a public town as a visitor (" + SidOnline.Town + (SidOnline.IsHost ? ", host" : "") + ")");
            Check(openCode != null && SidOnline.Code == openCode, "it is the open public town " + openCode + " (got " + SidOnline.Code + ")");
            Check(SidOnline.Code != privateCode, "not the private town " + privateCode);
            yield return HoldRoutine();
        }
    }
}
