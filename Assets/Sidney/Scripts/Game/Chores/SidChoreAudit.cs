using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace SidneyHarbor.Game
{
    /// <summary>Opt-in house chores check (-sidneyChoreAudit [dir]) in the real game: a new adventure claims a house and
    /// walks in; the chore board hangs on a wall and shows "E · Check · Chore board (0/5)"; it opens full screen with
    /// today's five notes (and all fourteen under "All chores"); every chore starts from its note, builds its scene and,
    /// played to the end (<see cref="ChoreGame.AutoPlay"/>), shows "Chore done!" and ticks its note; leaving part-way
    /// asks first; a washer left running keeps its clock and can be unloaded later; Close gives the controls back; a new
    /// day brings a new list.  Screenshots and checks.txt go to the folder given (default LocalToolData/ChoreAudit).</summary>
    public sealed class SidChoreAudit : MonoBehaviour
    {
        readonly List<string> results = new List<string>();
        string folder;
        int failures, errors;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (Environment.GetCommandLineArgs().Contains("-sidneyChoreAudit") && !FindAnyObjectByType<SidChoreAudit>())
                new GameObject("Chore audit").AddComponent<SidChoreAudit>();
        }

        void Awake()
        {
            var args = Environment.GetCommandLineArgs();
            int i = Array.IndexOf(args, "-sidneyChoreAudit");
            folder = i >= 0 && i + 1 < args.Length && !args[i + 1].StartsWith("-") ? args[i + 1]
                : Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "..", "LocalToolData", "ChoreAudit"));
            Directory.CreateDirectory(folder);
            Application.logMessageReceived += (message, stack, type) => { if (type == LogType.Error || type == LogType.Exception) { errors++; results.Add("ERROR " + message + " " + stack.Split('\n').FirstOrDefault()); } };
            StartCoroutine(Run());
        }

        void Check(bool ok, string name)
        {
            results.Add((ok ? "PASS " : "FAIL ") + name);
            if (!ok) failures++;
            File.WriteAllLines(Path.Combine(folder, "checks.txt"), results);
        }

        IEnumerator Capture(string name, float delay = 0.5f)
        {
            yield return new WaitForSecondsRealtime(delay);
            yield return new WaitForEndOfFrame();
            var shot = ScreenCapture.CaptureScreenshotAsTexture();
            File.WriteAllBytes(Path.Combine(folder, name + ".png"), shot.EncodeToPNG());
            Destroy(shot);
            yield return null;
        }

        static IEnumerator WaitFor(Func<bool> ok, float seconds)
        {
            float until = Time.unscaledTime + seconds;
            while (Time.unscaledTime < until && !ok()) yield return null;
        }

        IEnumerator Run()
        {
            yield return new WaitForSecondsRealtime(5);
            var game = SidGame.I;
            game.NewGame("Chore check", new SidLook());
            yield return new WaitForSecondsRealtime(6);
            var player = SidPlayer.I;
            SidWorld.I.clockRunning = false; SidSave.State.minutes = 11 * 60;
            Check(SidGame.Handlers.ContainsKey(SidKind.Chores), "chore board interaction handler registered");
            Check(SidChoreCatalog.All.Count == 14, "all fourteen web chores are on the catalog (" + SidChoreCatalog.All.Count + ")");

            // ---- a home of your own
            var housing = SidHousing.I;
            if (housing && housing.Mine == null)
            {
                yield return WaitFor(() => !housing.Building, 20);
                var me = player.transform.position;
                var lot = housing.PlotIds.Where(housing.IsFree).Select(housing.Plot).OrderBy(p => Vector2.Distance(p.center, new Vector2(me.x, me.z))).FirstOrDefault();
                Check(lot != null && housing.TestClaim(lot.id, ""), "claimed a house (" + lot?.id + ")");
                yield return WaitFor(() => !housing.Building && housing.Mine != null, 30);
            }
            yield return new WaitForSecondsRealtime(1.5f);
            var ctx = housing ? housing.HouseContext : null;
            var board = SidChoreBoardSpot.BoardOf(ctx) ?? SidChoreBoardSpot.BoardOf(SidHomes.Get("cottage"));
            Check(board, "the house has a chore board");
            if (!board) { Finish(); yield break; }
            var root = board.transform.parent;
            Check(ctx == null || ctx.layout.keepClear.Count > 0 && ctx.extraFixed.Count > 0, "the board's wall spot is kept free for decorating");

            Check(housing.TestEnter(), "walked in through the front door");
            yield return WaitFor(() => housing.InsideHouse, 6);
            yield return new WaitForSecondsRealtime(1f);
            Check(housing.InsideHouse, "inside the house");

            // ---- the board on the wall
            var front = -root.forward;
            SidCamera.I.Shot(root.position + front * 2.3f + Vector3.up * 0.15f, root.position, 50);
            yield return Capture("01-board-on-wall", 1.2f);
            SidCamera.I.Shot(root.position + front * 4.2f + root.right * 1.6f + Vector3.up * 0.9f, root.position - Vector3.up * 0.5f, 60);
            yield return Capture("02-board-in-room", 0.8f);
            SidCamera.I.mode = SidCamera.CamMode.Follow;
            var floor = root.position - Vector3.up * SidChoreBoardSpot.CentreY;
            player.Teleport(floor + front * 0.9f + Vector3.up * 0.05f, Quaternion.LookRotation(-front).eulerAngles.y, SidRoom.Current);
            yield return new WaitForSecondsRealtime(0.8f);
            Check(player.Target == board, "standing at the board shows its prompt (" + (player.Target ? player.Target.Prompt : "none") + ")");
            Check(board.Prompt.Contains("Chore board (0/5)"), "prompt reads \"" + board.Prompt + "\"");
            yield return Capture("03-board-prompt", 0.4f);

            // ---- opening it
            game.Interact(board);
            yield return new WaitForSecondsRealtime(0.8f);
            var b = SidChoreBoard.Current;
            Check(b, "E opens the chore board");
            if (!b) { Finish(); yield break; }
            Check(game.Mode == SidGame.GameMode.Minigame, "the board takes the controls");
            Check(b.NoteCount == SidChores.PerDay && SidChores.TodayCount == SidChores.PerDay, "today's list has " + SidChores.PerDay + " notes (" + string.Join(", ", b.NoteIds) + ")");
            var today = SidChores.Today().Select(e => e.id).ToList();
            Check(SidChores.Pick(SidSave.Settings.PlayerId, SidSave.State.day).SequenceEqual(today), "the list is the seeded pick for this player and day");
            yield return Capture("10-board", 0.6f);
            Check(!b.BoardView.GetComponentsInChildren<Button>(true).Any(x => x.name.Contains("All") || x.name.Contains("Today's list")), "no All chores / Today's list toggle (SH-068)");
            var notToday = SidChoreCatalog.All.First(e => !today.Contains(e.id));
            Check(!b.Launch(notToday) && !b.InGame, "a chore that isn't on today's list can't be started (" + notToday.id + ")");
            b.TestCloseCard(); yield return new WaitForSecondsRealtime(0.3f);
            SidChoreBoard.AuditAnyChore = true;    // the audit plays every chore

            // ---- leaving part-way asks first
            b.TestIntro(today[0]);
            yield return Capture("12-start-card", 0.6f);
            Check(b.TestStart() && b.InGame, "Start launches the chore");
            yield return new WaitForSecondsRealtime(0.8f);
            b.TestBack();
            yield return new WaitForSecondsRealtime(0.4f);
            Check(b.ModalOpen && b.InGame, "leaving part-way asks first");
            yield return Capture("13-leave-card", 0.3f);
            Check(b.TestConfirmLeave() && !b.InGame, "Leave goes back to the board");
            yield return new WaitForSecondsRealtime(0.4f);

            // ---- every chore: starts, plays to the end, ticks off
            int n = 20;
            foreach (var e in SidChoreCatalog.All)
            {
                b = SidChoreBoard.Current;
                if (!b) { Check(false, "board still open before " + e.id); break; }
                b.TestIntro(e.id);
                yield return new WaitForSecondsRealtime(0.25f);
                b.TestStart();
                yield return new WaitForSecondsRealtime(1.2f);
                bool built = b.InGame && b.Game != null && b.Game.GetType() == e.make().GetType();
                Check(built, e.id + " starts (" + (b.Game != null ? b.Game.GetType().Name : "none") + ")");
                yield return Capture((n++) + "-" + e.id + "-start", 0.6f);
                if (!built) { b.ShowBoard(); continue; }
                string note = "";
                try { note = b.Game.AutoPlay(); } catch (Exception ex) { Check(false, e.id + " auto-play threw " + ex.Message); }
                yield return WaitFor(() => b.Game == null || b.Game.IsCompleted && b.ModalOpen, 12);
                Check(b.Game != null && b.Game.IsCompleted && b.ModalOpen, e.id + " finishes with \"Chore done!\" (" + note + ")");
                yield return Capture((n++) + "-" + e.id + "-done", 0.6f);
                if (today.Contains(e.id)) Check(SidChores.IsDone(e.id), e.id + " ticked off today's list");
                Check(b.TestToBoard(), e.id + ": back to the board");
                yield return new WaitForSecondsRealtime(0.4f);
            }
            b = SidChoreBoard.Current;
            Check(SidChores.AllDone && SidChores.DoneCount == SidChores.PerDay, "all of today's notes are ticked (" + SidChores.DoneCount + "/" + SidChores.TodayCount + ")");
            yield return Capture("60-board-all-done", 0.6f);

            // ---- a washer left running
            b.TestIntro("laundry"); yield return new WaitForSecondsRealtime(0.2f); b.TestStart();
            yield return new WaitForSecondsRealtime(1f);
            var laundry = b.Game as ChoreLaundry;
            Check(laundry != null && laundry.TestStartWash(), "laundry: sorted, loaded, cycle set and started");
            yield return Capture("61-laundry-washing", 1.5f);
            b.TestBack(); yield return new WaitForSecondsRealtime(0.4f);
            Check(b.ModalOpen && b.TestConfirmLeave(), "laundry: Leave it running");
            yield return new WaitForSecondsRealtime(0.5f);
            Check(SidChores.Laundry.Active && SidChores.LaundrySecondsLeft() > 0, "the wash keeps its clock (" + SidChores.Clock(SidChores.LaundrySecondsLeft()) + " left)");
            yield return Capture("62-board-washing", 0.4f);
            SidChores.Laundry.startedUtc -= TimeSpan.FromMinutes(20).Ticks;    // twenty minutes later...
            b.TestIntro("laundry"); yield return new WaitForSecondsRealtime(0.2f); b.TestStart();
            yield return new WaitForSecondsRealtime(1f);
            laundry = b.Game as ChoreLaundry;
            Check(laundry != null && laundry.TestFinished, "laundry: back later, the wash has finished");
            yield return Capture("63-laundry-finished", 0.5f);
            laundry?.AutoPlay();
            yield return WaitFor(() => b.Game == null || b.Game.IsCompleted && b.ModalOpen, 8);
            Check(b.Game != null && b.Game.IsCompleted && !SidChores.Laundry.Active, "laundry: opening the door finishes it and empties the washer");
            b.TestToBoard(); yield return new WaitForSecondsRealtime(0.4f);

            // ---- a router left starting up (SH-068)
            b.TestIntro("resetWifi"); yield return new WaitForSecondsRealtime(0.2f); b.TestStart();
            yield return new WaitForSecondsRealtime(1f);
            var wifi = b.Game as ChoreWifi;
            Check(wifi != null && wifi.TestBoot(), "wifi: switched off, cable in, switched on: starting up");
            yield return new WaitForSecondsRealtime(0.5f);
            yield return Capture("64-wifi-booting", 0.4f);
            b.TestBack(); yield return new WaitForSecondsRealtime(0.4f);
            Check(b.ModalOpen && b.TestConfirmLeave(), "wifi: Leave it running");
            yield return new WaitForSecondsRealtime(0.5f);
            Check(SidChores.WifiSecondsLeft() > 0, "the router keeps its clock (" + SidChores.Clock(SidChores.WifiSecondsLeft()) + " left)");
            yield return Capture("65-board-wifi-restarting", 0.4f);
            SidSave.State.choreWifiUtc -= TimeSpan.FromMinutes(3).Ticks;    // three minutes later...
            b.TestIntro("resetWifi"); yield return new WaitForSecondsRealtime(0.2f); b.TestStart();
            yield return WaitFor(() => b.Game == null || b.Game.IsCompleted && b.ModalOpen, 6);
            Check(b.Game is ChoreWifi && b.Game.IsCompleted && SidChores.WifiSecondsLeft() < 0, "wifi: back later, it's online and the chore finishes");
            yield return Capture("66-wifi-collected", 0.4f);
            b.TestToBoard(); yield return new WaitForSecondsRealtime(0.4f);
            SidChoreBoard.AuditAnyChore = false;

            // ---- closing the board
            var close = b.BoardView.GetComponentsInChildren<Button>().FirstOrDefault(x => x.name == "Button Close");
            Check(close, "the board has a Close button");
            close?.onClick.Invoke();
            yield return new WaitForSecondsRealtime(0.6f);
            Check(!SidChoreBoard.IsOpen && game.Mode == SidGame.GameMode.Play, "Close gives the controls back");
            Check(board.Prompt.Contains("all done"), "prompt now reads \"" + board.Prompt + "\"");
            SidCamera.I.Shot(root.position + front * 2.3f + Vector3.up * 0.15f, root.position, 50);
            yield return Capture("70-board-on-wall-ticked", 1f);
            SidCamera.I.mode = SidCamera.CamMode.Follow;

            // ---- a new day, a new list
            SidSave.State.day++;
            var next = SidChores.Today().Select(e => e.id).ToList();
            Check(SidChores.DoneCount == 0 && next.Count == SidChores.PerDay, "a new day brings a fresh list (" + string.Join(", ", next) + ")");
            Check(board.Prompt.Contains("(0/5)"), "the prompt resets for the new day (\"" + board.Prompt + "\")");
            Finish();
        }

        void Finish()
        {
            Check(errors == 0, "runtime has no errors (" + errors + ")");
            results.Add("RESULT " + (failures == 0 ? "PASS" : "FAIL") + " failures=" + failures + " errors=" + errors);
            File.WriteAllLines(Path.Combine(folder, "checks.txt"), results);
            Application.Quit(failures == 0 ? 0 : 1);
        }
    }
}
