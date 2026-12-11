using System.Collections;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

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

        // Drive the same modal and buttons players use. Direct command-line starts skip the window-to-title transition.
        IEnumerator EnterFromLobby(string action)
        {
            yield return WaitFor(() => SidTitleScreen.Current != null && SidTitleScreen.Current.Enabled("multiplayer"), 45);
            if (SidTitleScreen.Current == null || !SidTitleScreen.Current.Press("multiplayer"))
            {
                Check(false, "opened Multiplayer from the title");
                yield break;
            }
            yield return WaitFor(() => GameObject.Find("Modal Play together"), 5);
            var lobby = GameObject.Find("Modal Play together");
            if (!lobby) { Check(false, "Play together window is open"); yield break; }
            Button Find(string label) => lobby.GetComponentsInChildren<Button>().FirstOrDefault(b => b.name == "Button " + label && b.IsInteractable());
            if (action == "code" || action == "private")
            {
                var tab = Find("Private town");
                if (!tab) { Check(false, "private town tab is available"); yield break; }
                tab.onClick.Invoke();
            }
            if (action == "code")
            {
                var field = lobby.GetComponentInChildren<InputField>();
                if (!field) { Check(false, "town code field is available"); yield break; }
                field.text = Arg("-sidneyOnlineTestCode");
            }
            string button = action == "code" ? "Join with code" : action == "private" ? "Create a private town"
                : action == "public" ? "Create public town" : "Join";
            yield return WaitFor(() => Find(button), 60);
            var enter = Find(button);
            Check(enter, "found " + button + " in the lobby");
            if (enter) enter.onClick.Invoke();
        }

        // Two isolated accounts, each in its own running player. The guest waits in an already open lobby.
        IEnumerator FriendVisit()
        {
            yield return WaitFor(() => SidGame.I && SidAccount.Current == SidAccount.Status.SignedOut, 30);
            if (SidAccount.Automated || SidAccount.Current != SidAccount.Status.SignedOut || string.IsNullOrEmpty(Arg("-sidneySaveDir")))
            {
                Check(false, "this test requires a fresh isolated account folder");
                Write(true); Application.Quit(); yield break;
            }
            string tag = "Visit" + System.Guid.NewGuid().ToString("N").Substring(0, 8);
            string password = System.Guid.NewGuid().ToString("N") + "aA2";
            SidAccount.SendVerifyOnRegister = false;
            yield return FriendOperation("create test account", done => SidAccount.Register(tag, tag + "@example.com", password, password, true, "", false, done));
            if (fails == 0) yield return VisitPeer();
            if (SidGame.I.Started) SidGame.I.QuitToMenu();
            if (SidAccount.SignedIn) yield return FriendOperation("remove test account", done => SidAccount.DeleteAccount(password, done));
            Write(true); Application.Quit();
        }

        IEnumerator FriendOperation(string label, System.Action<System.Action<string>> run)
        {
            string error = "timed out"; bool answered = false;
            run(e => { error = e; answered = true; });
            yield return WaitFor(() => answered, 60);
            Check(answered && error == null, label + (error == null ? "" : " (" + error + ")"));
        }

        IEnumerator VisitPeer()
        {
            bool host = role == "host";
            string peerRole = host ? "guest" : "host";
            Mark(role + "-name.txt", SidAccount.Nametag);
            Mark(role + "-uid.txt", SidAccount.Uid);
            yield return WaitFor(() => SidFriends.Loaded && !string.IsNullOrEmpty(FileText(peerRole + "-uid.txt")), 60);
            string peer = FileText(peerRole + "-uid.txt");
            Check(SidFriends.Loaded && !string.IsNullOrEmpty(peer), "both test accounts are ready");
            if (fails > 0) yield break;

            if (host)
            {
                yield return WaitFor(() => SidFriends.Incoming.Any(f => f.uid == peer), 90);
                yield return FriendOperation("accept guest as a friend", done => SidFriends.Accept(peer, done));
                if (fails > 0) yield break;
                SidOnline.PlayPrivate();
                yield return WaitFor(() => SidOnline.InSession && SidGame.I.Started, 90);
                Check(SidOnline.IsHost && !string.IsNullOrEmpty(SidOnline.Code), "host has a live private town");
                if (fails > 0) yield break;
                yield return WaitFor(() => GameObject.Find("Modal Choose your free home") ||
                    SidHousing.I && SidHousing.I.Online && !SidHousing.I.Choosing, 30);
                var welcome = GameObject.Find("Modal Choose your free home");
                if (welcome) welcome.GetComponentsInChildren<Button>()
                    .First(b => b.GetComponentInChildren<Text>()?.text == "Choose this home").onClick.Invoke();
                yield return WaitFor(() => SidHousing.I.Mine != null && !SidHousing.I.Choosing, 30);
                Check(SidHousing.I.Mine != null && Vector3.Distance(SidPlayer.I.transform.position,
                    SidHousing.I.Mine.outside.position) < 2, "single player arrives outside the chosen house");
                Check(!SidVoice.SessionActive && SidVoice.State == SidVoice.Mic.Off, "single player keeps the microphone off");
                yield return WaitFor(() => SidCustomizer.Creating || !SidCustomizer.NeedsCreation(SidSave.State), 15);
                if (SidCustomizer.Creating) SidCustomizer.TestConfirm();
                Mark("town-code.txt", SidOnline.Code);
                yield return WaitFor(() => FileText("browsing.txt") != null && SidFriends.Friends.Any(f => f.uid == peer && f.online), 90);
                var friend = SidFriends.Friends.FirstOrDefault(f => f.uid == peer && f.online);
                Check(friend != null && FileText("browsing.txt") != null, "guest is online in the lobby before the invitation");
                if (fails > 0) yield break;
                SidTownPanel.Open();
                // Only the test peer is in this fresh account's friends list.
                foreach (var buttonName in new[] { "Button Invite friends", "Button Choose", "Button Send invitations" })
                {
                    var button = GameObject.Find(buttonName)?.GetComponent<Button>();
                    Check(button && button.IsInteractable(), buttonName + " is available");
                    if (fails > 0) yield break;
                    button.onClick.Invoke();
                }
            }
            else
            {
                yield return FriendOperation("request friendship", done => SidFriends.SendRequest(peer, FileText(peerRole + "-name.txt"), done));
                if (fails > 0) yield break;
                yield return WaitFor(() => SidFriends.IsFriend(peer) && FileText("town-code.txt") != null, 150);
                SidOnline.ShowPlay();
                Mark("browsing.txt", "ready");
                yield return WaitFor(() => GameObject.Find("Button Join invitation"), 90);
                var join = GameObject.Find("Button Join invitation")?.GetComponent<Button>();
                Check(join && join.IsInteractable(), "a new invitation appears in the open lobby");
                if (fails > 0) yield break;
                join.onClick.Invoke();
            }
            if (fails > 0) yield break;
            yield return WaitFor(() => SidOnline.PlayerCount == 2 && SidGame.I.Started && SidInvites.InTown(peer), 120);
            Check(SidOnline.PlayerCount == 2 && SidInvites.InTown(peer) && SidOnline.Code == FileText("town-code.txt"), "both friends are in the invited town");
            Mark(role + "-visited.txt", "done");
            yield return WaitFor(() => FileText(peerRole + "-visited.txt") != null, 30);
        }

        IEnumerator HoldRoutine()
        {
            int expect = Expect;
            yield return WaitFor(() => AllHere(expect), 150);
            Check(AllHere(expect), "all " + expect + " players in town and visible (saw " + SidNetPlayer.All.Count(p => p) + ")");
            Event("players here: " + string.Join(", ", SidNetPlayer.All.Where(p => p).Select(p => p.PlayerName)));
            var town = Arg("-sidneyOnlineTestTown");
            if (town != null) Check(SidOnline.Town.ToString().ToLowerInvariant() == town, "the town is " + town + " (" + SidOnline.Town + ")");
            if (int.TryParse(Arg("-sidneyOnlineTestCap"), out var cap)) Check(SidOnline.MaxPlayers == cap, "the town holds " + cap + " players (" + SidOnline.MaxPlayers + ")");
            if (Arg("-sidneyOnlineTestLobby") != null)
            {
                SidTownPanel.Open();
                Check(!string.IsNullOrEmpty(SidOnline.Code) && SidUI.RootRT.GetComponentsInChildren<Text>().Any(t => t.text == "Town code  " + SidOnline.Code), "Tab displays the live town code");
                Check(GameObject.Find("Button Invite friends"), "Tab offers direct friend invitations");
                SidWindows.CloseTop();
            }
            yield return new WaitForSecondsRealtime(2);
            yield return Shoot("town");
            Mark(role + "-ready.txt", SidOnline.Code ?? "");
            bool Told() => FileText(role + "-leave.txt") != null || FileText("end.txt") != null;
            yield return WaitFor(() => Told() || !SidOnline.InSession, 900);
            Check(SidOnline.InSession || Told(), "stayed in the town until told to leave");     // the host may go first at the end
            Event("leaving");
            SidGame.I.QuitToMenu();
            Check(!SidOnline.InSession && SidGame.I.Mode == SidGame.GameMode.Menu, "Back to title leaves the town");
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
            Check(!SidOnline.InSession && !SidGame.I.Starting && GameObject.Find("Modal Play together"), "still in the title's Play window after both refusals");
            SidWindows.CloseTop();
            Check(SidGame.I.Mode == SidGame.GameMode.Menu, "closing the refusal returns to the title");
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
