using System.Collections;
using System.IO;
using System.Linq;
using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>The Mystery Club routines of the online test (Tools/test_online_on_d.ps1 -Scenario mystery | mystery3 |
    /// mysteryrejoin): a whole case played by two or three copies of the game, through the same requests the screens
    /// send, checking what the host decides at every step.
    /// <list type="bullet">
    /// <item>mystery: host + visitor.  A team of two: roles at random (Observer + Analyst, Interviewer + Analyst), each
    /// shares their clue and places their two dispatch slips; a clue for someone else's role and someone else's slip are
    /// refused; one wrong answer on the case board (no penalty) then the right one; a wrong crate check is refused, the
    /// right crate opens with all three checks; a wrong engraving is refused; the compass goes back to Maria; both get
    /// the case's coins and the Harbour Helpers badge, then leave the team.</item>
    /// <item>mystery3: three players; once the case is open the third leaves, its lead waits (orphaned) until the host
    /// takes it over from the phone's Mystery tab, and the two finish the case.</item>
    /// <item>mysteryrejoin: the visitor's game is killed mid-case (Tools script); the host keeps its place; the visitor
    /// comes back with the same save (script mysteryback), takes its place again and the case is finished.</item>
    /// </list>
    /// Screenshots of the club board, the briefing, each lead's puzzle, the case board, the crates and the finale are
    /// taken on the host.</summary>
    public partial class SidOnlineTest
    {
        static MysTeam MTeam => SidMystery.Team;
        static MysCase MCase => SidMystery.Case;
        int mysteryCoins;

        IEnumerator MysteryWaitGuests()
        {
            int expected = int.TryParse(Arg("-sidneyOnlineTestGuests"), out var n) ? n : 1;
            float give = Time.unscaledTime + 150;
            while (SidNetPlayer.All.Count(p => p && !p.IsOwner && p.Visible) < expected && Time.unscaledTime < give) yield return null;
            Check(SidNetPlayer.All.Count(p => p && !p.IsOwner && p.Visible) >= expected, expected + " visitor(s) in town");
            t0 = Time.unscaledTime;
        }

        IEnumerator MysteryShot(string tag, System.Action open)
        {
            try { open?.Invoke(); } catch (System.Exception e) { Event("ERR opening " + tag + ": " + e.Message); }
            yield return new WaitForSecondsRealtime(1.4f);
            ScreenCapture.CaptureScreenshot(Path.Combine(dir, role + "_" + tag + ".png"));
            yield return new WaitForSecondsRealtime(0.6f);
            Check(MysScreen.Top != null && MysScreen.Top.Alive, "the " + tag + " screen opened");
            MysScreen.CloseTop();
            yield return new WaitForSecondsRealtime(0.3f);
        }

        void MysteryPlace(Vector3 at, SidRoom room = null)
        {
            var pl = SidPlayer.I; if (!pl) return;
            if (pl.IsSeated) pl.Stand();
            SidGame.I.PlaceAt(new SidSpawn { pos = at + Vector3.up * 0.05f, yaw = pl.transform.eulerAngles.y, room = room, interior = room });
        }

        void MysteryToLibrary()
        {
            var lib = SidMysteryWorld.Library;
            if (lib && lib.room) MysteryPlace(lib.room.transform.TransformPoint(new Vector3(3.6f, 0, 3.2f)), lib.room);
        }

        /// <summary>The leader: make the team and wait for the others to join.</summary>
        IEnumerator MysteryLead(int size)
        {
            Check(SidMysteryCases.Current != null && SidMysteryCases.Current.id == "harbour_compass", "this week's case is on the club board (" + (SidMysteryCases.Current?.id ?? "none") + ")");
            yield return EnterLibrary();
            yield return Until(() => SidMystery.I && SidMystery.I.world && SidMystery.I.world.HasActor("maria") && SidMystery.I.world.Has("display") && SidMystery.I.world.Has("basket"), 20);
            Check(waited, "Maria, the display case, the packing table and the basket are in the library");
            Check(SidMystery.I.world.Has("sign"), "the club's sign stands outside the library");
            yield return new WaitForSecondsRealtime(2.5f);       // the door's transition is over (a mode change closes windows)
            yield return MysteryShot("mystery_club_board", () => SidMystery.UseBoard());
            mysteryCoins = SidSave.State.coins;
            SidMystery.Request(MysOp.Create);
            yield return Until(() => MTeam != null && MTeam.Phase == MysPhase.Lobby, 15); Check(waited, "made a Mystery Club team");
            File.WriteAllText(Path.Combine(dir, "mystery-team.txt"), MTeam?.id ?? "");
            yield return Until(() => MTeam != null && MTeam.members.Count >= size, 120); Check(waited, "the team has " + size + " investigators");
            SidMystery.Request(MysOp.Start);
            yield return Until(() => SidMystery.Refusals > 0, 5);
            Check(SidMystery.LastRefusal != null && SidMystery.LastRefusal.Contains("ready"), "can't start before everyone is ready (" + SidMystery.LastRefusal + ")");
            SidMystery.Request(MysOp.Ready, 1);
            yield return Until(() => MTeam != null && MTeam.members.All(m => m.ready), 60); Check(waited, "everyone is ready");
            yield return MysteryShot("mystery_lobby", () => MysScreens.Club());
            SidMystery.Request(MysOp.Start);
        }

        /// <summary>A visitor: join the leader's team once it shows up in the town's teams.</summary>
        IEnumerator MysteryJoin()
        {
            yield return new WaitForSecondsRealtime(3);
            mysteryCoins = SidSave.State.coins;
            yield return Until(() => SidMystery.Town != null && SidMystery.Town.teams.Any(t => t.Phase == MysPhase.Lobby), 120);
            Check(waited, "saw a team gathering on the club board");
            var team = SidMystery.Town?.teams.FirstOrDefault(t => t.Phase == MysPhase.Lobby);
            if (team != null) SidMystery.Request(MysOp.Join, 0, team.id);
            yield return Until(() => MTeam != null, 15); Check(waited, "joined the team");
            yield return new WaitForSecondsRealtime(1);
            SidMystery.Request(MysOp.Ready, 1);
        }

        /// <summary>Everyone: the case from the briefing to the badge.</summary>
        IEnumerator MysteryCase(bool lead, bool shots, string dropAt = null)
        {
            yield return Until(() => MTeam != null && MTeam.Phase >= MysPhase.Briefing, 90); Check(waited, "the case started (briefing)");
            var me = SidMystery.Me;
            Check(me != null && me.roles != 0, "got a role at random: " + MysRoles.Names(SidMystery.MyRoles));
            int all = 0; foreach (var m in MTeam.members) { Check((all & m.roles & ~MysRoles.Bit(MysRole.Analyst)) == 0, "no role held twice (" + m.name + ")"); all |= m.roles; }
            Check(all == MysRoles.All, "every role is held (" + MysRoles.Names(all) + ")");
            if (MTeam.members.Count == 2) Check(MTeam.Two && MTeam.members.All(m => MysRoles.Has(m.roles, MysRole.Analyst)), "two investigators share the Analyst's grid");
            yield return Until(() => MysScreen.IsOpen("briefing"), 5); Check(waited, "the briefing opened by itself");
            if (shots) { yield return new WaitForSecondsRealtime(2); ScreenCapture.CaptureScreenshot(Path.Combine(dir, role + "_mystery_briefing.png")); yield return new WaitForSecondsRealtime(0.5f); }
            SidMystery.Request(MysOp.Briefed);
            yield return Until(() => MTeam != null && MTeam.Phase == MysPhase.Investigate, 60); Check(waited, "everyone finished the briefing: investigating");
            yield return new WaitForSecondsRealtime(1.5f);
            var lib = SidMysteryWorld.Library;
            Check(lib && SidRoom.Current == lib.room, "the team starts together at the library entrance");
            if (dropAt == "investigate") { File.WriteAllText(Path.Combine(dir, role + "-mystery-drop.txt"), "now"); Event("waiting to be dropped"); yield return new WaitForSecondsRealtime(60); yield break; }
            if (dropAt == "leave")
            {
                // the way a player quits: Quit (here from town, so the chat window opens for it), then the answer
                MysChat.AskQuit();
                yield return new WaitForSecondsRealtime(0.5f);
                Check(MysChat.Asking && MTeam != null, "Quit asks first: still on the team");
                MysChat.ConfirmQuit();
                yield return Until(() => MTeam == null, 10); Check(waited, "quit the case mid-way: off the team");
                yield return new WaitForSecondsRealtime(0.5f);
                Check(!MysChat.Reading && !MysChat.Asking && SidGame.I.Mode == SidGame.GameMode.Play, "back in town after quitting");
                yield break;
            }
            if (dropAt == "waitrejoin")
            {
                yield return Until(() => MTeam != null && MTeam.members.Any(m => !m.connected), 120); Check(waited, "the dropped visitor's place is kept on the team");
                Check(MTeam != null && MTeam.Phase == MysPhase.Investigate, "the case waits for them (still investigating)");
                Check(SidMystery.Goal().text != null && SidMystery.Goal().text.Contains("Waiting for"), "the goal card says whose lead is waiting");
                yield return Until(() => MTeam != null && MTeam.members.All(m => m.connected), 150); Check(waited, "the visitor came back and took its place again");
            }
            yield return MysteryInvestigate(lead, shots);
            yield return MysteryBoard(lead, shots);
            yield return MysteryRecover(lead, shots);
            yield return MysteryFinish(lead, shots);
        }

        IEnumerator MysteryInvestigate(bool lead, bool shots)
        {
            var cs = MCase; var w = SidMystery.I.world;
            // the team's chat: our line comes back through the host as ours
            string hello = "Hello from the " + role + "!";
            SidMystery.Say(hello);
            yield return Until(() => SidMystery.Chat.Any(l => l.mine && !l.note && l.text == hello), 10); Check(waited, "our line in the team chat went through the host");
            Check(SidChat.Lines.Any(l => l.text == hello && l.name.EndsWith("(team)")), "the team's line also shows in the town's chat feed, marked as the team's");
            // somebody else's clue is refused
            var notMine = MysRoles.Order.FirstOrDefault(r => !SidMystery.Has(r));
            if (!SidMystery.Has(notMine))
            {
                int before = SidMystery.Refusals;
                SidMystery.Request(MysOp.Clue, (int)notMine);
                yield return Until(() => SidMystery.Refusals > before, 5);
                Check(waited, "the host refused sharing the " + MysRoles.Name(notMine) + "'s clue for them");
            }
            float end = Time.unscaledTime + 150;
            while (MTeam != null && MTeam.Phase == MysPhase.Investigate && Time.unscaledTime < end)
            {
                foreach (var r in MysRoles.Order)
                {
                    if (!SidMystery.Has(r) || MysRoles.Has(MTeam.clues, r)) continue;
                    if (r == MysRole.Observer)
                    {
                        MysteryToLibrary(); yield return new WaitForSecondsRealtime(1);
                        Check(w.Has("basket") && w.PointAt("basket").HasValue, "the recycling basket is there for the Observer");
                        if (shots) { yield return MysteryShot("mystery_look_display", () => MysScreens.Look("display")); yield return MysteryShot("mystery_label", () => MysPuzzles.Label()); }
                        int before = SidMystery.Refusals;
                        SidMystery.Request(MysOp.Clue, (int)r, ((MCase.rightBird + 1) % MCase.birds.Length).ToString());
                        yield return Until(() => SidMystery.Refusals > before, 5); Check(waited && !MysRoles.Has(MTeam.clues, r), "the wrong bird on the label is turned down");
                        SidMystery.Request(MysOp.Clue, (int)r, MCase.rightBird.ToString());
                    }
                    else if (r == MysRole.Interviewer)
                    {
                        yield return Until(() => w.HasActor("worker"), 10); Check(waited, "the delivery worker waits at Fresh Market");
                        var at = w.PointAt("worker"); if (at.HasValue) MysteryPlace(at.Value - Vector3.up + (SidMysteryWorld.Market ? SidMysteryWorld.Market.outside.forward : Vector3.forward) * 1.4f);
                        yield return new WaitForSecondsRealtime(1);
                        if (shots) { ScreenCapture.CaptureScreenshot(Path.Combine(dir, role + "_mystery_market.png")); yield return new WaitForSecondsRealtime(0.5f); yield return MysteryShot("mystery_interview", () => MysPuzzles.Interview()); }
                        SidMystery.Request(MysOp.Clue, (int)r, MCase.rightQuestion.ToString());
                    }
                    else
                    {
                        yield return Until(() => w.Has("clerk"), 10); Check(waited, "the dispatch desk is set up in Beacon Plaza");
                        var at = w.PointAt("clerk"); if (at.HasValue) MysteryPlace(at.Value - Vector3.up);
                        yield return new WaitForSecondsRealtime(1);
                        if (shots) yield return MysteryShot("mystery_dispatch", () => MysPuzzles.Dispatch());
                        // someone else's slip is refused (two players: the other half of the grid)
                        int other = Enumerable.Range(0, 4).FirstOrDefault(i => MTeam.SlipOwner(i)?.key != SidMystery.MyKey && (MTeam.slips & (1 << i)) == 0);
                        if (MTeam.SlipOwner(other)?.key != SidMystery.MyKey && (MTeam.slips & (1 << other)) == 0)
                        {
                            int before = SidMystery.Refusals; SidMystery.Request(MysOp.Slip, other);
                            yield return Until(() => SidMystery.Refusals > before, 5); Check(waited, "the host refused placing a teammate's slip");
                        }
                        for (int i = 0; i < 4; i++) if (MTeam.SlipOwner(i)?.key == SidMystery.MyKey && (MTeam.slips & (1 << i)) == 0) { SidMystery.Request(MysOp.Slip, i); yield return new WaitForSecondsRealtime(0.4f); }
                        yield return Until(() => MTeam != null && MTeam.slips == 15, 90); Check(waited, "the dispatch grid is complete (" + MTeam?.SlipCount + "/4)");
                        SidMystery.Request(MysOp.Clue, (int)r);
                    }
                    yield return Until(() => MTeam != null && MysRoles.Has(MTeam.clues, r), 10); Check(waited, "shared the " + MysRoles.Name(r) + "'s clue");
                }
                // a lead whose player left: take it over (phone, Mystery tab)
                if (lead && MTeam != null && MTeam.orphanRoles != 0)
                {
                    var take = MysRoles.Order.First(x => MysRoles.Has(MTeam.orphanRoles, x));
                    Event("taking over the " + MysRoles.Name(take) + " lead");
                    SidMystery.Request(MysOp.Reassign, (int)take);
                    yield return Until(() => SidMystery.Has(take), 10); Check(waited, "took over the " + MysRoles.Name(take) + " lead left by a teammate");
                }
                yield return null;
            }
            yield return Until(() => MTeam != null && MTeam.Phase == MysPhase.Board, 120); Check(waited, "all three clues shared: on to the case board");
        }

        IEnumerator MysteryBoard(bool lead, bool shots)
        {
            var cs = MCase;
            SidMystery.SayQuick(3);          // "Great work, team!": everyone is here, so everyone hears it
            MysteryToLibrary(); yield return new WaitForSecondsRealtime(1);
            foreach (var r in MysRoles.Order) if (SidMystery.Has(r)) SidMystery.Request(MysOp.Pin, (int)r);
            yield return Until(() => MTeam != null && MTeam.pins == MysRoles.All, 60); Check(waited, "all three clues pinned on the case board");
            if (lead)
            {
                if (shots) yield return MysteryShot("mystery_case_board", () => MysBoard.CaseBoard());
                int wrong = cs.answer ^ 1;
                SidMystery.Request(MysOp.Pick, wrong); yield return Until(() => MTeam.pick == wrong, 5);
                SidMystery.Request(MysOp.Agree, 1);
                yield return Until(() => MTeam != null && MTeam.tries >= 1, 40); Check(waited, "a wrong answer, agreed by everyone, is turned down");
                Check(MTeam.Phase == MysPhase.Board && MTeam.pick == -1, "the board stays open after a wrong answer (no penalty)");
                SidMystery.Request(MysOp.Pick, cs.answer); yield return Until(() => MTeam.pick == cs.answer, 5);
                SidMystery.Request(MysOp.Agree, 1);
            }
            else
            {
                float end = Time.unscaledTime + 60;
                while (MTeam != null && MTeam.Phase == MysPhase.Board && Time.unscaledTime < end)
                {
                    if (MTeam.pick >= 0 && SidMystery.Me != null && !SidMystery.Me.agree) { SidMystery.Request(MysOp.Agree, 1); yield return new WaitForSecondsRealtime(0.5f); }
                    yield return null;
                }
            }
            yield return Until(() => MTeam != null && MTeam.Phase == MysPhase.Recover, 60); Check(waited, "the team agreed on " + cs.cells[cs.answer].placeName + ", crate " + cs.AnswerCrate);
        }

        IEnumerator MysteryRecover(bool lead, bool shots)
        {
            var cs = MCase; var w = SidMystery.I.world;
            yield return Until(() => w.Has("crates") && w.HasActor("attendant"), 10); Check(waited, "the attendant and the crates are on Beacon Wharf");
            var at = w.PointAt("crates"); if (at.HasValue) MysteryPlace(at.Value - Vector3.up * 0.6f + Vector3.right * 2.5f);
            yield return new WaitForSecondsRealtime(1);
            int right = cs.RightCrate;
            if (lead)
            {
                if (shots) { ScreenCapture.CaptureScreenshot(Path.Combine(dir, role + "_mystery_wharf.png")); yield return new WaitForSecondsRealtime(0.5f); }
                int wrong = Enumerable.Range(0, cs.crates.Length).First(i => i != right && cs.crates[i].time != cs.AnswerTime);
                SidMystery.Request(MysOp.Crate, wrong); yield return Until(() => MTeam.crate == wrong, 5);
                if (SidMystery.Has(MysRole.Interviewer)) { SidMystery.Request(MysOp.Check, (int)MysRole.Interviewer); yield return new WaitForSecondsRealtime(1.5f); Check(MTeam.checks == 0, "the wrong crate's time stamp doesn't pass the check"); }
                SidMystery.Request(MysOp.Crate, right);
            }
            yield return Until(() => MTeam != null && MTeam.crate == right, 20); Check(waited, "the team chose crate " + cs.AnswerCrate);
            if (lead && shots) yield return MysteryShot("mystery_crates", () => MysBoard.Crates());
            foreach (var r in MysRoles.Order) if (SidMystery.Has(r)) { SidMystery.Request(MysOp.Check, (int)r); yield return new WaitForSecondsRealtime(0.3f); }
            yield return Until(() => MTeam != null && MTeam.opened, 30); Check(waited, "all three checks passed: the crate is open");
            if (lead)
            {
                yield return new WaitForSecondsRealtime(1.5f);
                if (shots) { ScreenCapture.CaptureScreenshot(Path.Combine(dir, role + "_mystery_crate_open.png")); yield return new WaitForSecondsRealtime(0.5f); }
                int before = SidMystery.Refusals;
                SidMystery.Request(MysOp.Wave, (cs.rightEngraving + 1) % cs.engravings.Length);
                yield return Until(() => SidMystery.Refusals > before, 5); Check(waited && !MTeam.wave, "the wrong engraving is turned down");
                SidMystery.Request(MysOp.Wave, cs.rightEngraving);
            }
            yield return Until(() => MTeam != null && MTeam.Phase == MysPhase.Return, 30); Check(waited, "the compass matched the exhibition photo: recovered");
        }

        IEnumerator MysteryFinish(bool lead, bool shots)
        {
            if (lead) { MysteryToLibrary(); yield return new WaitForSecondsRealtime(1); SidMystery.Request(MysOp.Deliver); }
            yield return Until(() => MTeam != null && MTeam.Phase == MysPhase.Complete, 30); Check(waited, "the compass is back with Maria: case solved");
            Check(SidMystery.Chat.Any(l => !l.mine && !l.note), "heard a teammate in the team chat (" + SidMystery.Chat.Count(l => !l.mine && !l.note) + " lines)");
            Check(MTeam != null && MTeam.members.All(m => SidMysteryArt.FaceOf(m) != null), "every teammate's avatar illustration is found");
            yield return Until(() => MysScreen.IsOpen("finale"), 5); Check(waited, "the finale opened");
            if (shots) { yield return new WaitForSecondsRealtime(2.5f); ScreenCapture.CaptureScreenshot(Path.Combine(dir, role + "_mystery_finale.png")); yield return new WaitForSecondsRealtime(0.5f); }
            var s = SidSave.State;
            Check(s.coins == mysteryCoins + MCase.coins, "paid " + MCase.coins + " coins for the first solve (" + mysteryCoins + " -> " + s.coins + ")");
            Check(s.badges.Contains(MCase.badge), "earned the " + MCase.badge + " badge");
            Check(s.Flag("mystery:" + MCase.id) && string.IsNullOrEmpty(s.mysteryTeam), "the case is marked solved and the team copy cleared");
            MysScreen.CloseTop();
            yield return new WaitForSecondsRealtime(2);
            SidMystery.Request(MysOp.Leave);
            yield return Until(() => MTeam == null, 10); Check(waited, "left the team: back to town");
        }

        // ------------------------------------------------------------------------------------------------ routines
        IEnumerator MysteryHostRoutine()
        {
            yield return MysteryWaitGuests();
            int size = (int.TryParse(Arg("-sidneyOnlineTestGuests"), out var n) ? n : 1) + 1;
            bool rejoin = Arg("-sidneyOnlineTestRejoin") != null;
            yield return MysteryLead(size);
            yield return MysteryCase(true, true, rejoin ? "waitrejoin" : null);
            float until = Time.unscaledTime + 30;
            while (SidNetPlayer.All.Count > 1 && Time.unscaledTime < until) yield return null;
        }

        IEnumerator MysteryGuestRoutine()
        {
            yield return MysteryJoin();
            yield return MysteryCase(false, false, Arg("-sidneyOnlineTestRejoin") != null ? "investigate" : null);
            yield return new WaitForSecondsRealtime(3);
        }

        IEnumerator MysteryThirdRoutine()
        {
            yield return MysteryJoin();
            yield return MysteryCase(false, false, "leave");
            yield return new WaitForSecondsRealtime(3);
        }

        /// <summary>The visitor again after its game was killed: the same save, the same key: its place on the team.</summary>
        IEnumerator MysteryBackRoutine()
        {
            yield return Until(() => MTeam != null, 30); Check(waited, "back in town: the host put us back on our team");
            Check(MTeam != null && MTeam.Phase == MysPhase.Investigate && SidMystery.Me != null && SidMystery.Me.roles != 0, "with our role (" + MysRoles.Names(SidMystery.MyRoles) + ") still waiting for us");
            mysteryCoins = SidSave.State.coins;
            yield return MysteryInvestigate(false, false);
            yield return MysteryBoard(false, false);
            yield return MysteryRecover(false, false);
            yield return MysteryFinish(false, false);
            yield return new WaitForSecondsRealtime(3);
        }
    }
}
