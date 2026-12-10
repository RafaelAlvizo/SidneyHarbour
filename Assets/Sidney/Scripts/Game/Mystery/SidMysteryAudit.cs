using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace SidneyHarbor.Game
{
    /// <summary>Opt-in Mystery Club walk-through (-sidneyMysteryAudit [dir]): one player plays a whole case alone in the
    /// club's review mode (all three roles), through the same requests and screens a team uses, and a screenshot is
    /// taken of every screen and of every place in town the case sets up.  It checks that each step of the case can be
    /// reached and that the host's rules answer as the script says (a wrong question, a wrong square on the board, a
    /// wrong crate, a wrong engraving).  The multiplayer rules are checked by the online scenarios
    /// (Tools/test_online_on_d.ps1 -Scenario mystery | mystery3 | mysteryrejoin).
    /// -mysteryQuick skips the screenshots.  -mysteryBackdrops also saves the clean pictures of the library, the market,
    /// the plaza and the wharf that Tools/art_scripts/art/make_mystery_art.py turns into the screens' backdrops.
    /// checks.txt and the pictures go to the folder given (default LocalToolData/MysteryAudit next to the build).</summary>
    public sealed class SidMysteryAudit : MonoBehaviour
    {
        readonly List<string> results = new List<string>();
        string folder; int failures, errors, shot; bool quick, backdrops;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (Environment.GetCommandLineArgs().Contains("-sidneyMysteryAudit") && !FindAnyObjectByType<SidMysteryAudit>())
                new GameObject("Mystery audit").AddComponent<SidMysteryAudit>();
        }

        void Awake()
        {
            var args = Environment.GetCommandLineArgs();
            int i = Array.IndexOf(args, "-sidneyMysteryAudit");
            folder = i >= 0 && i + 1 < args.Length && !args[i + 1].StartsWith("-") ? args[i + 1]
                : Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "..", "LocalToolData", "MysteryAudit"));
            Directory.CreateDirectory(folder);
            quick = args.Contains("-mysteryQuick"); backdrops = args.Contains("-mysteryBackdrops");
            SidMysteryHost.Solo = true;
            Application.logMessageReceived += (message, stack, type) => { if (type == LogType.Error || type == LogType.Exception) { errors++; results.Add("ERROR " + message + " | " + (stack ?? "").Split('\n').FirstOrDefault()); } };
            StartCoroutine(Guarded());
        }

        IEnumerator Guarded()
        {
            // a watchdog: whatever happens, the run ends and says how far it got
            StartCoroutine(Watchdog());
            yield return Run();
            Finish();
        }

        IEnumerator Watchdog()
        {
            yield return new WaitForSecondsRealtime(585);
            results.Add("FAIL watchdog: the walk-through did not finish in time"); failures++;
            Finish();
        }

        void Check(bool ok, string name)
        {
            results.Add((ok ? "PASS " : "FAIL ") + name);
            if (!ok) failures++;
            File.WriteAllLines(Path.Combine(folder, "checks.txt"), results);
        }

        IEnumerator Capture(string name, float delay = 0.9f)
        {
            if (quick) { yield return new WaitForSecondsRealtime(0.1f); yield break; }
            yield return new WaitForSecondsRealtime(delay);
            yield return new WaitForEndOfFrame();
            var tex = ScreenCapture.CaptureScreenshotAsTexture();
            File.WriteAllBytes(Path.Combine(folder, (++shot).ToString("00") + "-" + name + ".png"), tex.EncodeToPNG());
            Destroy(tex);
            yield return null;
        }

        static void Cam(Vector3 pos, Vector3 look, float fov = 50)
        {
            SidCamera.I.Shot(pos, look, fov);
            SidCamera.I.transform.position = pos; SidCamera.I.transform.LookAt(look); SidCamera.I.cam.fieldOfView = fov;
        }
        static void CamBack() { if (SidCamera.I) SidCamera.I.mode = SidCamera.CamMode.Follow; }

        bool waited;
        IEnumerator Until(Func<bool> done, float seconds)
        {
            float end = Time.unscaledTime + seconds; waited = false;
            while (Time.unscaledTime < end) { if (done()) { waited = true; yield break; } yield return null; }
            waited = done();
        }

        static MysTeam T => SidMystery.Team;

        /// <summary>Press the button of the open club screen whose label starts with <paramref name="label"/>.</summary>
        static bool Click(string label)
        {
            var top = MysScreen.Top; if (top == null || !top.Alive) return false;
            foreach (var b in top.Root.GetComponentsInChildren<Button>(false))
            {
                if (!b.interactable) continue;
                var t = b.GetComponentsInChildren<Text>(true).FirstOrDefault(x => !string.IsNullOrEmpty(x.text));
                if (t && t.text.StartsWith(label, StringComparison.OrdinalIgnoreCase)) { b.onClick.Invoke(); return true; }
            }
            return false;
        }

        static void Place(Vector3 at, float yaw, SidRoom room = null)
        {
            var pl = SidPlayer.I; if (!pl) return;
            if (pl.IsSeated) pl.Stand();
            SidGame.I.PlaceAt(new SidSpawn { pos = at + Vector3.up * 0.05f, yaw = yaw, room = room, interior = room });
        }

        IEnumerator Run()
        {
            yield return new WaitForSecondsRealtime(5);
            var game = SidGame.I;
            // (a player's own character, as character creation leaves it: its illustration is their picture in the club)
            var look = new SidLook();
            var worn = SidAvatarCatalog.Character("autumn_charm") ?? SidAvatarCatalog.Default;
            if (worn != null) { look.modelId = SidAppearance.Of(worn.id).Key; look.created = true; look.appearanceVersion = 2; }
            game.NewGame("Kim", look);
            yield return new WaitForSecondsRealtime(6);
            SidWorld.I.clockRunning = false; SidSave.State.minutes = 11 * 60;
            var cs = SidMysteryCases.Current;
            Check(cs != null, "a case is on the club board (" + (cs?.id ?? "none") + ")");
            Check(SidMystery.I && SidMystery.Available, "the club can be played in review mode");
            if (cs == null || !SidMystery.I) yield break;
            var w = SidMystery.I.world;
            var lib = SidMysteryWorld.Library;
            Check(lib && lib.room && lib.outside, "the Sidney Library is in town");
            if (!lib) yield break;
            int coins = SidSave.State.coins;

            // ---- the street: the club's sign by the library door
            var o = lib.outside;
            SidPlayer.I.Teleport(o.position + o.forward * 2.5f, o.eulerAngles.y + 180);
            yield return Until(() => w.Has("sign"), 12);
            Check(w.Has("sign"), "the club's sign stands outside the library");
            var sign = w.PointAt("sign") ?? o.position;
            Cam(o.position + o.forward * 7.5f + o.right * 2.5f + Vector3.up * 1.9f, o.position + Vector3.up * 1.5f, 50);
            yield return Capture("street-library", 1.5f);
            Cam(sign + o.forward * 2.6f + o.right * 0.5f + Vector3.up * 0.5f, sign, 40);
            yield return Capture("street-club-sign", 0.8f);

            // ---- the library: the club's corner
            var room = lib.room.transform;
            Place(room.TransformPoint(new Vector3(3.2f, 0, 2.2f)), room.eulerAngles.y + 60, lib.room);
            yield return Until(() => w.HasActor("maria") && w.Has("display") && w.Has("table") && w.Has("basket"), 20);
            Check(waited, "Maria, the display case, the packing table and the basket are in the library");
            yield return new WaitForSecondsRealtime(2.5f);
            Cam(room.TransformPoint(new Vector3(1.6f, 1.75f, 0.4f)), room.TransformPoint(new Vector3(5.9f, 1.15f, 3.9f)), 55);
            yield return Capture("library-club-corner");
            var dc = (w.PointAt("display") ?? room.position) - Vector3.up * 0.2f;
            Cam(dc + (room.TransformPoint(new Vector3(3.6f, 1.5f, 1.4f)) - dc).normalized * 2.4f, dc, 42);
            yield return Capture("library-display-case");
            var tb = w.PointAt("table") ?? room.position;
            Cam(tb + (room.TransformPoint(new Vector3(-3.0f, 2.0f, 2.8f)) - tb).normalized * 3.2f, tb - Vector3.up * 0.2f, 45);
            yield return Capture("library-packing-table");
            Cam(room.TransformPoint(new Vector3(0f, 2.6f, -4.2f)), room.TransformPoint(new Vector3(0f, 1.0f, 3.5f)), 70);
            yield return Capture("library-whole-room");
            CamBack();
            yield return Capture("library-player-view", 1.5f);
            if (backdrops) yield return Backdrops(lib);

            // ---- the club board: make a team, ready, start
            Place(room.TransformPoint(new Vector3(3.2f, 0, 2.2f)), room.eulerAngles.y + 60, lib.room);
            yield return new WaitForSecondsRealtime(1f);
            SidMystery.UseBoard();
            yield return Capture("club-board", 2.4f);
            Check(MysScreen.IsOpen("club"), "the club board opens");
            Check(Click("Start a team"), "Start a team is the board's one big button");
            yield return Until(() => T != null && T.Phase == MysPhase.Lobby, 5); Check(waited, "made a team");
            yield return Capture("club-lobby");
            yield return Chat();
            yield return Avatars();
            SidMystery.UseBoard();
            yield return new WaitForSecondsRealtime(1.2f);
            Check(Click("I'm ready"), "I'm ready! is offered");
            yield return Until(() => T != null && T.members.All(m => m.ready), 5);
            yield return Capture("club-lobby-ready");
            Check(Click("Start the case"), "the leader can start once everyone is ready");
            yield return Until(() => T != null && T.Phase == MysPhase.Briefing, 5); Check(waited, "the case started");
            Check(SidMystery.MyRoles == MysRoles.All, "review mode: one investigator holds all three roles");

            // ---- the briefing: the mystery, what we know, the leads, the roles dealt
            yield return Until(() => MysScreen.IsOpen("briefing"), 5); Check(waited, "the briefing opened by itself");
            yield return Capture("briefing-1-the-mystery", 3.6f);
            Click("Next");
            yield return Capture("briefing-2-what-we-know", 3.8f);
            Click("Next");
            yield return Capture("briefing-3-next-step", 3.8f);
            Check(Click("Deal the roles"), "the briefing ends with the roles being dealt");
            yield return Capture("briefing-4-cards-dealt", 1.0f);
            yield return Capture("briefing-5-cards-turning", 0.9f);
            yield return Capture("briefing-6-roles", 2.4f);
            yield return Until(() => Click("Start Investigation"), 6); Check(waited, "Start Investigation after the roles are shown");
            yield return Until(() => T != null && T.Phase == MysPhase.Investigate, 8); Check(waited, "after the briefing: investigating");
            yield return new WaitForSecondsRealtime(1.5f);
            Check(SidRoom.Current == lib.room, "the case starts at the library entrance");
            var first = SidMystery.Step();
            Check(first.Has && first.text.IndexOf("display case", StringComparison.OrdinalIgnoreCase) >= 0, "the next-step card names one thing to do (" + first.text + ")");
            Check(SidMystery.HudOwnsGoal && SidQuests.Current().Has && SidQuests.Current().title.IndexOf("home", StringComparison.OrdinalIgnoreCase) < 0, "on a case the club's step leads, even before a home is chosen");
            yield return Capture("investigate-start-hud", 1.5f);
            // out in town: T opens the team's chat as a small window
            MysChat.Open();
            yield return Capture("town-team-chat", 1.2f);
            Check(MysChat.Reading, "T opens the team chat in town");
            MysChat.Close();
            yield return new WaitForSecondsRealtime(0.6f);
            Check(!MysChat.Reading && SidGame.I.Mode == SidGame.GameMode.Play, "closing the chat gives the town back");

            // ---- the Observer's lead (library): two close looks, then the torn label
            yield return Lead("display", room, new Vector3(5.2f, 0, 2.2f));
            foreach (var what in new[] { "display", "table" })
            {
                SidMystery.Use(Point(what));
                MysLens.Held = what == "display" ? new Vector2(640, 330) : new Vector2(700, 300);
                yield return Capture("observer-look-" + what, 1.6f);
                Check(MysScreen.IsOpen("look"), "the close look at the " + what + " opens");
                if (what == "display")
                {
                    // the quiet way out, on every club screen: it asks first, and Keep playing changes nothing
                    Check(Click("Quit"), "a small Quit sits beside the Chat button");
                    yield return Capture("quit-asks-first", 0.8f);
                    Check(MysChat.Asking, "Quit asks before leaving the case");
                    Check(Click("Keep playing"), "Keep playing is the big answer");
                    yield return new WaitForSecondsRealtime(0.3f);
                    Check(!MysChat.Asking && T != null && MysScreen.IsOpen("look"), "keeping on changes nothing");
                }
                for (int i = 0; i < 3 && MysAuto.Step != null; i++) { MysAuto.Step(); if (i != 1) yield return Capture("observer-look-" + what + "-find" + (i + 1), 1.2f); else yield return new WaitForSecondsRealtime(0.5f); }
                Check(what == "display" ? SidMystery.lookedDisplay : SidMystery.lookedTable, "three finds complete the look at the " + what);
                Check(Click("Noted"), "Noted! closes the look");
                MysLens.Held = null;
                yield return new WaitForSecondsRealtime(0.5f);
            }
            SidMystery.Use(Point("basket"));
            yield return Capture("observer-label-puzzle", 1.8f);
            Check(MysScreen.IsOpen("label"), "the torn label puzzle opens at the basket");
            MysAuto.Step?.Invoke(); yield return Capture("observer-label-one-half", 1.2f);
            MysAuto.Step?.Invoke(); yield return Capture("observer-label-whole", 1.6f);
            int refusals = SidMystery.Refusals;
            SidMystery.Request(MysOp.Clue, (int)MysRole.Observer, "0");
            yield return Until(() => SidMystery.Refusals > refusals, 4); Check(waited, "the wrong bird is refused by the host");
            MysAuto.Step?.Invoke(); yield return Capture("observer-clue-found", 1.6f);
            Check(Click("Share with the team"), "Share with the team is offered with the clue");
            yield return Until(() => MysRoles.Has(T.clues, MysRole.Observer), 5); Check(waited, "the Observer's clue is shared");
            MysScreen.CloseTop(); yield return new WaitForSecondsRealtime(2.2f);

            // ---- the Interviewer's lead (Fresh Market)
            var market = SidMysteryWorld.Market;
            Check(market && market.outside, "Fresh Market is in town");
            Check(w.HasActor("worker"), "the delivery worker waits at Fresh Market");
            Check(w.Grounded("worker"), "the delivery worker stands on solid ground");
            var wk = w.PointAt("worker") ?? market.outside.position;
            var mo = market.outside;
            SidPlayer.I.Teleport(wk + mo.forward * 1.6f, mo.eulerAngles.y + 180);
            yield return new WaitForSecondsRealtime(1.2f);
            Cam(wk + mo.forward * 5.5f + mo.right * 2.2f + Vector3.up * 1.7f, wk + Vector3.up * 0.9f, 45);
            yield return Capture("market-delivery-worker", 1.5f);
            Cam(wk + mo.forward * 2.6f - mo.right * 1.2f + Vector3.up * 1.2f, wk + mo.right * 0.4f + Vector3.up * 0.6f, 45);
            yield return Capture("market-hand-truck", 0.8f);
            CamBack();
            yield return Capture("market-player-view", 1.5f);
            SidMystery.Use(Point("worker"));
            yield return Capture("interview-open", 2.6f);
            Check(MysScreen.IsOpen("interview"), "the interview opens");
            Check(Click(cs.questions[(cs.rightQuestion + 2) % 3].ask), "three question buttons, no typing");
            yield return Capture("interview-wrong-question", 4.5f);
            Check(!MysRoles.Has(T.clues, MysRole.Interviewer), "a wrong question shares nothing");
            yield return Until(() => Click(cs.questions[cs.rightQuestion].ask), 8); Check(waited, "the questions come back; one asks about the timeline");
            yield return Capture("interview-slip", 4.5f);
            MysAuto.Step?.Invoke();
            yield return Capture("interview-slip-circled", 0.6f);
            yield return Capture("interview-clue-found", 1.6f);
            Check(Click("Share with the team"), "the clue is offered after the time is found on the slip");
            yield return Until(() => MysRoles.Has(T.clues, MysRole.Interviewer), 5); Check(waited, "the Interviewer's clue is shared");
            MysScreen.CloseTop(); yield return new WaitForSecondsRealtime(2.2f);

            // ---- the Analyst's lead (Beacon Plaza)
            Check(w.HasActor("clerk"), "the dispatch clerk waits in Beacon Plaza");
            Check(w.Grounded("clerk"), "the dispatch clerk stands on solid ground");
            var ck = w.PointAt("clerk") ?? Vector3.zero;
            var nb = SidMysteryWorld.Noticeboard;
            var away = nb ? (ck - nb.position) : Vector3.forward; away.y = 0; away = away.sqrMagnitude > 0.01f ? away.normalized : Vector3.forward;
            SidPlayer.I.Teleport(ck + away * 2.0f, Quaternion.LookRotation(-away).eulerAngles.y);
            yield return new WaitForSecondsRealtime(1.2f);
            Cam(ck + away * 6f + Vector3.Cross(Vector3.up, away) * 2.5f + Vector3.up * 1.9f, ck + Vector3.up * 1.0f, 45);
            yield return Capture("plaza-dispatch-stand", 1.5f);
            Cam(ck + away * 3.2f - Vector3.Cross(Vector3.up, away) * 1.2f + Vector3.up * 1.6f, ck + Vector3.up * 0.9f, 42);
            yield return Capture("plaza-dispatch-stand-close", 0.8f);
            CamBack();
            yield return Capture("plaza-player-view", 1.5f);
            SidMystery.Use(Point("clerk"));
            yield return Capture("dispatch-open", 1.8f);
            Check(MysScreen.IsOpen("dispatch"), "the dispatch grid opens");
            for (int i = 0; i < 4; i++) { MysAuto.Step?.Invoke(); if (i % 2 == 0) yield return Capture("dispatch-slip" + (i + 1), 0.9f); else yield return new WaitForSecondsRealtime(0.6f); }
            yield return Until(() => T.slips == 15, 5); Check(waited, "four slips placed on the grid");
            yield return Capture("dispatch-complete", 0.5f);
            yield return Capture("dispatch-clue-found", 1.6f);
            Check(Click("Share with the team"), "the finished grid can be shared");
            yield return Until(() => T.Phase == MysPhase.Board, 6); Check(waited, "all three clues in: the case board");
            MysScreen.CloseTop(); yield return new WaitForSecondsRealtime(2.2f);
            yield return Capture("hud-all-clues", 0.5f);

            // ---- the case board (library)
            Place(room.TransformPoint(new Vector3(4.2f, 0, 2.6f)), room.eulerAngles.y + 45, lib.room);
            yield return new WaitForSecondsRealtime(2f);
            SidMystery.UseBoard();
            yield return Capture("board-empty", 3.2f);
            Check(MysScreen.IsOpen("board"), "the case board opens");
            for (int i = 0; i < 3; i++) { MysAuto.Step?.Invoke(); if (i != 1) yield return Capture("board-pin-" + (i + 1), 1.1f); else yield return new WaitForSecondsRealtime(0.5f); }
            Check(T.pins == MysRoles.All, "the three clues are pinned");
            int wrong = (cs.answer + 1) % 4;
            SidMystery.Request(MysOp.Pick, wrong);
            yield return Capture("board-picked-wrong", 1.0f);
            SidMystery.Request(MysOp.Agree, 1);
            yield return Until(() => T.tries > 0, 5); Check(waited, "a wrong square: Maria gives a hint, nothing is lost");
            yield return Capture("board-wrong-hint", 2.5f);
            Check(T.Phase == MysPhase.Board, "the board stays open after a wrong answer");
            MysAuto.Step?.Invoke();
            yield return Capture("board-picked-right", 1.0f);
            MysAuto.Step?.Invoke();
            yield return Until(() => T.Phase == MysPhase.Recover, 5); Check(waited, "the right square: the wharf unlocks");
            yield return Capture("board-solved", 3.4f);
            Click("Next");
            yield return Capture("board-solved-2", 3.4f);
            Check(Click("To " + cs.recoverPlaceName), "the answer sends the team to " + cs.recoverPlaceName);
            yield return new WaitForSecondsRealtime(1.5f);

            // ---- the recovery (Beacon Wharf)
            yield return Until(() => w.Has("crates") && w.HasActor("attendant"), 8);
            Check(waited, "the crates and the attendant are on Beacon Wharf");
            Check(w.Grounded("attendant"), "the harbour attendant stands on the wharf's deck (not over the water)");
            var cr = w.PointAt("crates") ?? Vector3.zero;
            var wharf = SidMysteryWorld.Wharf; var wo = wharf && wharf.outside ? wharf.outside : null;
            var back = wo ? wo.position - cr : Vector3.forward; back.y = 0; back = back.sqrMagnitude > 0.01f ? back.normalized : Vector3.forward;
            SidPlayer.I.Teleport(cr + back * 2.4f - Vector3.up * 0.3f, Quaternion.LookRotation(-back).eulerAngles.y);
            yield return new WaitForSecondsRealtime(1.5f);
            Cam(cr + back * 6.5f + Vector3.Cross(Vector3.up, back) * 3f + Vector3.up * 2.4f, cr + Vector3.up * 0.5f, 45);
            yield return Capture("wharf-crates", 1.5f);
            Cam(cr + back * 3.4f + Vector3.up * 1.3f, cr + Vector3.up * 0.4f, 45);
            yield return Capture("wharf-crates-close", 0.8f);
            var at = w.PointAt("attendant") ?? cr;
            Cam(at + Vector3.up * 13f + back * 0.5f, at, 55);
            yield return Capture("wharf-from-above", 0.8f);
            Cam(at + Vector3.Cross(Vector3.up, back) * 5.5f + back * 3.5f + Vector3.up * 1.6f, at + Vector3.up * 0.8f, 45);
            yield return Capture("wharf-attendant-on-deck", 0.8f);
            Cam(at - Vector3.Cross(Vector3.up, back) * 5.5f + back * 3.5f + Vector3.up * 1.6f, at + Vector3.up * 0.8f, 45);
            yield return Capture("wharf-attendant-other-side", 0.8f);
            CamBack();
            yield return Capture("wharf-player-view", 1.5f);
            SidMystery.Use(Point("attendant"));
            yield return Capture("wharf-attendant", 3.0f);
            Check(Click("Check the crates"), "the attendant lets the team check the crates");
            yield return Capture("crates-choose", 1.6f);
            Check(MysScreen.IsOpen("crates"), "the crates screen opens");
            int right = cs.RightCrate, other = Enumerable.Range(0, cs.crates.Length).First(i => i != right && cs.crates[i].bird != cs.AnswerBird);
            SidMystery.Request(MysOp.Crate, other);
            yield return new WaitForSecondsRealtime(0.6f);
            SidMystery.Request(MysOp.Check, (int)MysRole.Observer);
            yield return Capture("crates-wrong-check", 1.4f);
            Check(T.checks == 0, "a wrong crate fails the Observer's check");
            MysAuto.Step?.Invoke();
            yield return new WaitForSecondsRealtime(0.6f);
            Check(T.crate == right, "the team points at the right crate");
            for (int i = 0; i < 3; i++) { MysAuto.Step?.Invoke(); if (i == 1) yield return Capture("crates-checks", 1.0f); else yield return new WaitForSecondsRealtime(0.6f); }
            yield return Until(() => T.opened, 5); Check(waited, "three checks open the crate");
            yield return Capture("crate-close-up", 2.5f);
            MysScreen.CloseTop(); yield return new WaitForSecondsRealtime(0.5f);
            Cam(cr + back * 3.2f + Vector3.up * 2.0f, cr + Vector3.up * 0.6f, 45);
            yield return Capture("wharf-crate-open-3d", 1.6f);
            CamBack();
            SidMystery.Use(Point("crates"));
            yield return new WaitForSecondsRealtime(1.2f);
            refusals = SidMystery.Refusals;
            SidMystery.Request(MysOp.Wave, (cs.rightEngraving + 1) % cs.engravings.Length);
            yield return Until(() => SidMystery.Refusals > refusals, 4); Check(waited, "a wrong engraving is refused");
            MysAuto.Step?.Invoke();
            yield return Until(() => T.Phase == MysPhase.Return, 5); Check(waited, "the engraving matches: the compass is recovered");
            yield return Capture("recovered", 3.0f);
            Check(Click("Back to Maria"), "Back to Maria! closes the recovery");
            yield return new WaitForSecondsRealtime(1.2f);

            // ---- back to Maria
            Place(room.TransformPoint(new Vector3(4.2f, 0, 2.6f)), room.eulerAngles.y + 45, lib.room);
            yield return new WaitForSecondsRealtime(2f);
            SidMystery.UseBoard(true);
            yield return Until(() => T != null && T.Phase == MysPhase.Complete, 6); Check(waited, "the compass is back with Maria: case complete");
            yield return Until(() => MysScreen.IsOpen("finale"), 5); Check(waited, "the finale opens");
            yield return Capture("finale-1", 3.2f);
            Click("Next");
            yield return Capture("finale-2", 3.2f);
            Check(Click("Our reward"), "the finale ends with the reward");
            yield return Capture("finale-3-badge", 2.0f);
            Check(SidSave.State.badges.Contains(cs.badge), "the " + cs.badge + " badge is earned");
            Check(SidSave.State.coins == coins + cs.coins, "the first solve pays " + cs.coins + " coins (" + (SidSave.State.coins - coins) + ")");
            MysScreen.CloseTop(); yield return new WaitForSecondsRealtime(0.8f);
            Cam(dc + (room.TransformPoint(new Vector3(3.6f, 1.5f, 1.4f)) - dc).normalized * 2.0f, dc, 42);
            yield return Capture("library-compass-on-show", 1.5f);
            CamBack();
            SidPhone.Open("mystery");
            yield return Capture("phone-mystery-tab", 1.5f);
            SidWindows.CloseTop(); yield return new WaitForSecondsRealtime(0.5f);
            SidMystery.Request(MysOp.Leave);
            yield return Until(() => T == null, 5); Check(waited, "left the team: back to town");
        }

        /// <summary>Clean pictures of the four places (no HUD, nobody in the way) for the screens' backdrops.</summary>
        IEnumerator Backdrops(SidStore lib)
        {
            var room = lib.room.transform;
            var world = SidMystery.I ? SidMystery.I.world : null;
            if (world) world.ShowPeople(false);
            Place(room.TransformPoint(new Vector3(-6.5f, 0, -4.2f)), room.eulerAngles.y, lib.room);
            yield return new WaitForSecondsRealtime(1.5f);
            Cam(room.TransformPoint(new Vector3(-1.2f, 1.9f, -3.9f)), room.TransformPoint(new Vector3(1.0f, 1.25f, 4.0f)), 62);
            yield return Clean("backdrop-library");
            var market = SidMysteryWorld.Market;
            if (market && market.outside)
            {
                var mo = market.outside;
                SidPlayer.I.Teleport(mo.position + mo.forward * 16f + mo.right * 9f, mo.eulerAngles.y + 180);
                yield return new WaitForSecondsRealtime(2f);
                Cam(mo.position + mo.forward * 8.5f + mo.right * 6.5f + Vector3.up * 2.0f, mo.position + mo.right * 1.5f + Vector3.up * 2.0f, 50);
                yield return Clean("backdrop-market");
            }
            var nb = SidMysteryWorld.Noticeboard;
            if (nb)
            {
                var f = nb.forward; f.y = 0; f = f.sqrMagnitude > 0.01f ? f.normalized : Vector3.forward;
                SidPlayer.I.Teleport(nb.position + f * 16f + Vector3.Cross(Vector3.up, f) * 9f, 0);
                yield return new WaitForSecondsRealtime(2f);
                Cam(nb.position + f * 9f + Vector3.Cross(Vector3.up, f) * 2f + Vector3.up * 2.3f, nb.position + Vector3.up * 1.6f, 50);
                yield return Clean("backdrop-plaza");
            }
            var wharf = SidMysteryWorld.Wharf;
            if (wharf)
            {
                var wo = wharf.outside ? wharf.outside : wharf.transform;
                SidPlayer.I.Teleport(wo.position + wo.forward * 3f - wo.right * 14f, wo.eulerAngles.y);
                yield return new WaitForSecondsRealtime(2f);
                Cam(wo.position + wo.forward * 10f + wo.right * 4f + Vector3.up * 2.6f, wo.position + Vector3.up * 1.6f, 52);
                yield return Clean("backdrop-wharf");
            }
            if (world) world.ShowPeople(true);
            CamBack();
        }

        IEnumerator Clean(string name)
        {
            yield return new WaitForSecondsRealtime(1.2f);
            if (SidUI.Root) SidUI.Root.enabled = false;
            yield return null;
            yield return new WaitForEndOfFrame();
            var tex = ScreenCapture.CaptureScreenshotAsTexture();
            File.WriteAllBytes(Path.Combine(folder, name + ".png"), tex.EncodeToPNG());
            Destroy(tex);
            if (SidUI.Root) SidUI.Root.enabled = true;
            yield return null;
        }

        /// <summary>The team's chat on a club screen: a quick line pops up under its speaker, the chat opens over the
        /// screen, a typed line arrives, and the host slows a flood down.</summary>
        IEnumerator Chat()
        {
            int before = SidMystery.Chat.Count;
            Check(SidMystery.SayQuick(5), "a quick line can be sent");
            yield return Until(() => SidMystery.Chat.Count > before, 4); Check(waited, "the team hears the quick line");
            yield return Capture("chat-line-pops-up", 0.6f);
            MysChat.Open();
            yield return new WaitForSecondsRealtime(0.4f);
            Check(MysChat.Reading, "the chat opens inside the club screen");
            before = SidMystery.Chat.Count;
            Check(SidMystery.Say("Hello team!  <b>Shall we</b> start?"), "a typed line can be sent");
            yield return Until(() => SidMystery.Chat.Count > before, 4);
            Check(waited && SidMystery.Chat.Last().text == "Hello team! <b>Shall we</b> start?" && SidMystery.Chat.Last().mine, "the typed line arrives cleaned, as ours");
            yield return Capture("chat-open", 0.8f);
            Check(MysScreen.IsOpen("club"), "the club screen stays open under the chat");
            yield return new WaitForSecondsRealtime(4f);
            int refusals = SidMystery.Refusals;
            for (int i = 0; i < 7; i++) SidMystery.SayQuick(3);
            yield return Until(() => SidMystery.Refusals > refusals, 4); Check(waited, "a flood of lines is slowed down by the host");
            MysChat.Close();
            yield return new WaitForSecondsRealtime(0.4f);
            Check(!MysChat.Reading, "the chat closes; the screen is still there");
            MysScreen.CloseTop();
            yield return new WaitForSecondsRealtime(0.5f);
        }

        /// <summary>Every playable character's picture as the club shows it (the role cards, the team, the chat).</summary>
        IEnumerator Avatars()
        {
            var looks = SidAvatarCatalog.Characters.Select(c => (c.name, SidAppearance.Of(c.id).Key)).ToList();
            looks.Add(("Catalog look", SidLooks.DefaultModel));
            var s = MysScreen.Open("avatars");
            var root = MysUI.Scene(s, "library", -1);
            var p = MysUI.Panel(root, 40, 150, MysScreen.W - 80, 590, "Avatar illustrations");
            int pictured = 0; float x = 160;
            foreach (var (name, look) in looks)
            {
                var f = SidMysteryArt.Face(look);
                if (f) pictured++;
                MysUI.Portrait(p, f, name, MysUI.Teal, x, 230, 240);
                ArcUI.Fit(ArcUI.Txt(p, name, 22, ArcUI.Heavy, MysUI.Navy, TextAnchor.MiddleCenter, x - 135, 360, 270, 40), 12);
                MysUI.Portrait(p, f, name, MysUI.Teal, x - 50, 470, 56);
                MysUI.Portrait(p, f, name, MysUI.Teal, x + 30, 470, 100);
                x += 290;
            }
            Check(pictured == looks.Count, "every playable character has a picture for the club (" + pictured + " of " + looks.Count + ")");
            Check(SidMysteryArt.Face(SidMysteryArt.LookOf(SidMystery.MyKey)) != null, "our own avatar illustration is found");
            yield return Capture("avatar-illustrations", 1.0f);
            MysScreen.CloseTop();
            yield return new WaitForSecondsRealtime(0.5f);
        }

        static SidInteractable Point(string id) => SidInteractable.All.FirstOrDefault(i => i && i.kind == SidKind.Mystery && i.id == id);

        IEnumerator Lead(string point, Transform room, Vector3 local)
        {
            Place(room.TransformPoint(local), room.eulerAngles.y + 60, SidMysteryWorld.Library.room);
            yield return new WaitForSecondsRealtime(1.2f);
        }

        bool finished;
        void Finish()
        {
            if (finished) return; finished = true;
            Check(errors == 0, "runtime has no errors (" + errors + ")");
            results.Add("RESULT " + (failures == 0 ? "PASS" : "FAIL") + " failures=" + failures + " errors=" + errors);
            File.WriteAllLines(Path.Combine(folder, "checks.txt"), results);
            Application.Quit(failures == 0 ? 0 : 1);
        }
    }

}
