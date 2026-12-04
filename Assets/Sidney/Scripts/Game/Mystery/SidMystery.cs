using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace SidneyHarbor.Game
{
    /// <summary>The Sidney Harbour Mystery Club on this player's screen (Docs/MYSTERY_CLUB.md).  Maria runs the club from
    /// the Sidney Library: two or three players make a team at the club board, get a role at random (Observer,
    /// Interviewer, Analyst), each follows their own lead around town to one clue, then they compare the evidence on the
    /// case board, agree on where to look, recover the item together and bring it back for the club's badge.
    /// The host keeps every team (SidMysteryHost, SidNetPlayerMystery.cs); this side receives the town's teams, follows
    /// its own team's phase (opening the briefing, placing the team at the library, the finale), shows the goal card,
    /// the route and the team tracker, answers the club's interaction points and pays the reward once per case.</summary>
    public class SidMystery : MonoBehaviour
    {
        public static SidMystery I;
        public static MysTown Town { get; private set; }
        public static MysTeam Team { get; private set; }
        public static MysCase Case { get; private set; }
        /// <summary>The town's teams or ours changed (screens redraw).</summary>
        public static event Action Changed;
        /// <summary>A note for our team arrived (kind, who, text, arg, whether it was about us).</summary>
        public static event Action<MysNote, string, string, int, bool> Noted;

        /// <summary>This case's Observer steps done on this screen (the display, the packing table).</summary>
        internal static bool lookedDisplay, lookedTable;
        internal SidMysteryWorld world;

        SidNetPlayer lastLocal; float helloAt = -1; int lastPhase = -1; string lastTeamId; string rewardedTeam;
        RectTransform tracker; string trackerKey;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { I = null; Town = null; Team = null; Case = null; Changed = null; Noted = null; lookedDisplay = lookedTable = false; soloQueue.Clear(); }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (I || !SidGame.I) return;           // only in the town scene
            if (Environment.GetCommandLineArgs().Any(a => string.Equals(a, "-sidneyMysterySolo", StringComparison.OrdinalIgnoreCase))) SidMysteryHost.Solo = true;
            new GameObject("Sidney Mystery Club").AddComponent<SidMystery>();
        }

        void Awake()
        {
            I = this;
            world = gameObject.AddComponent<SidMysteryWorld>();
            SidGame.Handlers[SidKind.Mystery] = Use;
            SidGame.OnModeChanged += ModeChanged;
        }

        void OnDestroy()
        {
            SidGame.OnModeChanged -= ModeChanged;
            if (SidGame.Handlers.TryGetValue(SidKind.Mystery, out var h) && h == (Action<SidInteractable>)Use) SidGame.Handlers.Remove(SidKind.Mystery);
            if (I == this) I = null;
        }

        void ModeChanged(SidGame.GameMode was, SidGame.GameMode now)
        {
            if (now == SidGame.GameMode.Menu) { Forget(); MysScreen.CloseTop(); }
        }

        // ------------------------------------------------------------------------------------------------ who we are
        public static string MyKey
        {
            get
            {
                var k = SidNetPlayer.Local ? SidNetPlayer.Local.Key : null;
                if (string.IsNullOrEmpty(k)) k = SidSave.Settings != null ? SidSave.Settings.PlayerId : null;
                if (string.IsNullOrEmpty(k) && SidNetPlayer.Local) k = "client:" + SidNetPlayer.Local.OwnerClientId;
                return k ?? "";
            }
        }
        public static MysMember Me => Team?.Member(MyKey);
        public static int MyRoles => Me?.roles ?? 0;
        public static bool Has(MysRole r) => MysRoles.Has(MyRoles, r);
        public static MysPhase Phase => Team != null ? Team.Phase : MysPhase.Lobby;
        /// <summary>We are in an online town (the club needs company).</summary>
        public static bool Online => SidOnline.InSession && SidNetPlayer.Local && SidNetPlayer.Local.IsSpawned;
        public static bool OnCase => Team != null && Team.Phase > MysPhase.Lobby && Team.Phase < MysPhase.Complete;
        public static MysCase Showing => Case ?? SidMysteryCases.Current;

        /// <summary>Review mode outside an online town (the audit, -sidneyMysterySolo in a local game): this game is its
        /// own host, and one player holds all three roles.</summary>
        public static bool SoloLocal => SidMysteryHost.Solo && !SidOnline.InSession;
        /// <summary>The club can be played here: an online town, or the review mode.</summary>
        public static bool Available => Online || SoloLocal;

        public static bool Request(MysOp op, int a = 0, string s = "")
        {
            if (SoloLocal) { soloQueue.Enqueue((op, a, s ?? "")); return true; }
            if (!Online) { SidHUD.I?.Toast("The Mystery Club meets in online towns. Choose Play on the title screen to play with friends.", SidUI.Sea, 5); return false; }
            return SidNetPlayer.MysteryRequest(op, a, s);
        }

        static readonly Queue<(MysOp op, int a, string s)> soloQueue = new Queue<(MysOp, int, string)>();

        /// <summary>Review mode: apply the queued requests with the host's own rules (a frame later, like an answer from a
        /// host would arrive), then show the result the way the network would have delivered it.</summary>
        void LocalHost()
        {
            int n = soloQueue.Count;
            while (n-- > 0 && soloQueue.Count > 0)
            {
                var (op, a, s) = soloQueue.Dequeue();
                var notes = new List<SidMysteryHost.Note>();
                string why; bool changed;
                string name = SidSave.Settings != null && !string.IsNullOrEmpty(SidSave.Settings.playerName) ? SidSave.Settings.playerName : "Investigator";
                try { why = SidMysteryHost.Apply(op, 0, MyKey, name, a, s, notes, out changed); }
                catch (Exception e) { Debug.LogException(e); continue; }
                if (why != null) Refused(why);
                if (changed) Receive(SidMysteryHost.Json());
                foreach (var note in notes) Notice(note.team, note.kind, note.who, note.key ?? "", note.text, note.arg, Vector3.zero);
            }
        }

        void Forget()
        {
            Town = null; Team = null; Case = null; lastPhase = -1; lastTeamId = null;
            lookedDisplay = lookedTable = false;
            world?.Refresh();              // the case's people and props leave with the team
            Changed?.Invoke();
        }

        // ------------------------------------------------------------------------------------------------ the host's word
        internal static void Receive(string json)
        {
            MysTown town;
            try { town = JsonUtility.FromJson<MysTown>(json); } catch (Exception e) { Debug.LogWarning("mystery: bad town snapshot: " + e.Message); return; }
            if (town == null || town.teams == null) return;
            Town = town;
            string key = MyKey;
            var mine = town.teams.FirstOrDefault(t => t.members != null && t.members.Any(m => m.key == key));
            Team = mine;
            Case = mine != null ? SidMysteryCases.Get(mine.caseId) : null;
            if (I) I.Follow();
            Changed?.Invoke();
        }

        internal static void Notice(string team, MysNote kind, string who, string key, string text, int arg, Vector3 at)
        {
            if (Team == null || Team.id != team) return;
            bool me = !string.IsNullOrEmpty(key) && key == MyKey;
            var cs = Case;
            switch (kind)
            {
                case MysNote.Joined: if (!me) Toast(who + " joined the team" + (string.IsNullOrEmpty(text) ? "!" : " and took over " + text + "."), SidUI.Sage); SidAudio.Play("bell", 0.4f); break;
                case MysNote.Left: if (!me) Toast(who + " left the team." + (OnCase && arg != 0 ? " Their " + text + " lead is waiting for someone to take it over (phone, Mystery tab)." : ""), SidUI.Coral); break;
                case MysNote.Lost: Toast(who + " lost their connection. Their " + text + " work waits for them to come back.", SidUI.Coral); break;
                case MysNote.Back: if (!me) Toast(who + " is back on the case!", SidUI.Sage); break;
                case MysNote.Clue:
                    Toast((me ? "You" : who) + " shared the " + text + "'s clue! Clues " + (Team.ClueCount) + "/3", MysRoles.Tint((MysRole)Mathf.Clamp(arg, 0, 2)));
                    SidAudio.Play("chime_soft", 0.6f);
                    break;
                case MysNote.Slip: if (!me) SidAudio.Play("paper", 0.3f); break;
                case MysNote.Wrong: SidAudio.Play("ui_error", 0.4f); break;
                case MysNote.Solved: SidAudio.Play("success", 0.7f); break;
                case MysNote.CheckOk: SidAudio.Play("tick", 0.5f); break;
                case MysNote.CheckBad: if (me) SidAudio.Play("ui_error", 0.4f); break;
                case MysNote.Opened: SidAudio.Play("pop", 0.7f); if (I && I.world) I.world.OpenCrate(); break;
                case MysNote.Recovered: Toast("The " + (cs != null ? cs.item : "item") + " is safe! Bring it back to Maria.", SidUI.Gold); break;
                case MysNote.Reassigned: Toast((me ? "You" : who) + " took over the " + text + " lead.", MysRoles.Tint((MysRole)Mathf.Clamp(arg, 0, 2))); break;
                case MysNote.Say:
                    if (!me) { Toast(who + ": " + QuickLine(arg), SidUI.Lilac); SidAudio.Play("chat", 0.4f); }
                    break;
                case MysNote.Ping:
                    if (!me)
                    {
                        Toast(who + " pinged their spot on your map.", SidUI.Lilac);
                        if (SidHUD.I) SidHUD.I.AddPin(at, SidUI.Lilac, who);
                        SidAudio.Play("pop", 0.4f);
                    }
                    break;
            }
            Noted?.Invoke(kind, who, text, arg, me);
        }

        /// <summary>The host's last refusal (the online test reads it).</summary>
        public static string LastRefusal { get; private set; }
        public static int Refusals { get; private set; }
        internal static void Refused(string why) { LastRefusal = why; Refusals++; Toast(why, SidUI.Coral); SidAudio.Play("ui_error", 0.3f, true); Noted?.Invoke(0, "", why, -1, true); }

        static void Toast(string s, Color c) => SidHUD.I?.Toast(s, c, 4.5f);

        public static readonly string[] QuickLines = { "On my way!", "Found my clue!", "Need a hand?", "Great work, team!", "Meet at the library?" };
        public static string QuickLine(int i) => i >= 0 && i < QuickLines.Length ? QuickLines[i] : "...";

        /// <summary>Our team's phase moved: the screens and the world follow.</summary>
        void Follow()
        {
            if (Team == null)
            {
                if (lastTeamId != null && Online) MysScreen.CloseTop();
                lastPhase = -1; lastTeamId = null; world?.Refresh();
                return;
            }
            bool fresh = Team.id != lastTeamId;
            int was = fresh ? -1 : lastPhase, now = Team.phase;
            lastTeamId = Team.id; lastPhase = now;
            if (fresh) { lookedDisplay = lookedTable = false; }
            SaveCopy();
            world?.Refresh();
            if (was == now) return;
            var p = (MysPhase)now;
            switch (p)
            {
                case MysPhase.Lobby:
                    if (was >= (int)MysPhase.Complete) { lookedDisplay = lookedTable = false; }
                    break;
                case MysPhase.Briefing:
                    if (!(Me?.briefed ?? false)) MysScreens.Briefing();
                    break;
                case MysPhase.Investigate:
                    if (was == (int)MysPhase.Briefing)
                    {
                        if (MysScreen.IsOpen("briefing")) MysScreen.CloseTop();
                        ToLibraryEntrance();
                        Toast("The case is open! Follow your lead: the goal card shows the way. Clues 0/3", SidUI.Gold);
                    }
                    break;
                case MysPhase.Board:
                    if (was >= 0) Toast("All three clues are in! Maria is waiting at the case board in the library.", SidUI.Gold);
                    break;
                case MysPhase.Recover:
                    if (was >= 0 && !MysScreen.IsOpen("board")) Toast("Solved on the board! Head to " + (Case?.recoverPlaceName ?? "the wharf") + ".", SidUI.Gold);
                    break;
                case MysPhase.Return:
                    break;
                case MysPhase.Complete:
                    if (was >= 0 && was < (int)MysPhase.Complete) { var (first, coins) = Reward(); MysBoard.Finale(first, coins); }
                    break;
            }
        }

        static bool Inside(SidStore s) => s && s.room && SidRoom.Current == s.room;

        /// <summary>The case starts with the whole team together at the library's entrance (from wherever the briefing found them).</summary>
        static void ToLibraryEntrance()
        {
            var pl = SidPlayer.I; var lib = SidMysteryWorld.Library;
            if (!pl || !lib || !lib.room || !SidGame.I) return;
            if (pl.InVehicle || pl.RidingIn) { Toast("Meet your team at the Sidney Library.", SidUI.Sea); return; }
            if (pl.IsSeated) pl.Stand();
            int i = Team != null ? Mathf.Max(0, Team.members.FindIndex(m => m.key == MyKey)) : 0;
            var room = lib.room.transform;
            var at = room.TransformPoint(new Vector3((i - 1) * 0.9f, 0.05f, 3.3f));
            SidGame.I.PlaceAt(new SidSpawn { pos = at, yaw = room.eulerAngles.y + 180, room = lib.room, interior = true });
        }

        void SaveCopy()
        {
            var s = SidSave.State; if (s == null) return;
            s.mysteryTeam = OnCase ? JsonUtility.ToJson(Team) : null;
        }

        /// <summary>The case is solved: coins and the badge the first time this case is solved, practice afterwards.</summary>
        (bool first, int coins) Reward()
        {
            var s = SidSave.State; var cs = Case;
            if (s == null || cs == null || Team == null) return (false, 0);
            string run = Team.id + ":" + Team.caseId + ":" + Team.started;      // one run of a case (a replay is another run)
            if (s.mysteryRewarded.Contains(run) || rewardedTeam == run) return (false, 0);
            rewardedTeam = run;
            s.mysteryRewarded.Add(run);
            if (s.mysteryRewarded.Count > 40) s.mysteryRewarded.RemoveAt(0);
            s.mysteriesSolved++;
            bool first = !s.Flag("mystery:" + cs.id);
            int coins = 0;
            if (first) { s.SetFlag("mystery:" + cs.id); coins = Mathf.Max(0, cs.coins); s.coins += coins; }
            if (!string.IsNullOrEmpty(cs.badge) && !s.badges.Contains(cs.badge)) s.badges.Add(cs.badge);
            s.mysteryTeam = null;
            try { SidSave.Save(); } catch (Exception e) { Debug.LogException(e); }
            SidOnline.Log("mystery: case " + cs.id + " solved (" + (first ? coins + " coins" : "practice") + ")");
            return (first, coins);
        }

        // ------------------------------------------------------------------------------------------------ every frame
        void Update()
        {
            var local = SidNetPlayer.Local;
            if (local != lastLocal)
            {
                lastLocal = local;
                if (local) { SidMysteryHost.Reset(); Forget(); helloAt = Time.unscaledTime + 1.5f; }
                else { Forget(); MysScreen.CloseTop(); }
            }
            if (helloAt > 0 && Time.unscaledTime > helloAt && Online)
            {
                helloAt = -1;
                SidNetPlayer.MysteryRequest(MysOp.Hello, 0, SidSave.State != null ? SidSave.State.mysteryTeam ?? "" : "");
            }
            if (soloQueue.Count > 0) { if (SoloLocal) LocalHost(); else soloQueue.Clear(); }
            Guide();
            UpdateTracker();
        }

        // ------------------------------------------------------------------------------------------------ goal and route
        Vector3? guided; string guidedLabel; bool routeMine;

        void Guide()
        {
            var g = Team != null && Team.Phase != MysPhase.Complete ? Goal() : default;
            var to = g.Has ? g.where : null;
            if (!to.HasValue || (SidPlayer.I && SidPlayer.I.InInterior))
            {
                if (routeMine && SidRoute.Active && SidRoute.Label == guidedLabel) SidRoute.End();
                guided = null; guidedLabel = null; routeMine = false;
                return;
            }
            if (guided.HasValue && guidedLabel == g.title && SidJobs.Flat(guided.Value - to.Value).magnitude < 6f) return;
            guided = to; guidedLabel = g.title;
            SidRoute.Start(to.Value, g.title);
            routeMine = true;
        }

        /// <summary>The goal card while we are on a team (SidQuests asks).</summary>
        public static SidQuests.Goal Goal()
        {
            if (Team == null || !I) return default;
            var cs = Case; var w = I.world;
            var lib = SidMysteryWorld.Library;
            Vector3? libDoor = lib && !Inside(lib) ? lib.DoorPosition : (Vector3?)null;
            string head = "Mystery Club · " + (cs != null ? cs.title : "the case");
            switch (Team.Phase)
            {
                case MysPhase.Lobby:
                {
                    int n = Team.members.Count, ready = Team.members.Count(m => m.ready);
                    return new SidQuests.Goal { title = "Mystery Club team", text = n + " of 3 investigators, " + ready + " ready. Open the club board in the Sidney Library to start (2 or 3 players).", where = libDoor };
                }
                case MysPhase.Briefing:
                    return new SidQuests.Goal { title = head, text = "Maria is briefing the team. Read the case, then press Let's investigate." };
                case MysPhase.Investigate:
                {
                    string paused = Paused();
                    foreach (var r in MysRoles.Order)
                    {
                        if (!Has(r) || MysRoles.Has(Team.clues, r)) continue;
                        var lead = cs?.Lead(r);
                        string role = MysRoles.Name(r) + ": ";
                        switch (r)
                        {
                            case MysRole.Observer:
                                if (lib && !Inside(lib)) return new SidQuests.Goal { title = head, text = role + "go back into the Sidney Library and search its packing area." + paused, where = libDoor };
                                if (!lookedDisplay) return new SidQuests.Goal { title = head, text = role + "look closely at the empty display case." + paused, where = w.PointAt("display") };
                                if (!lookedTable) return new SidQuests.Goal { title = head, text = role + "check the packing table by the west wall." + paused, where = w.PointAt("table") };
                                return new SidQuests.Goal { title = head, text = role + "search the recycling basket for the torn label." + paused, where = w.PointAt("basket") };
                            case MysRole.Interviewer:
                                return new SidQuests.Goal { title = head, text = role + (lead?.goal ?? "talk to the delivery worker.") + paused, where = w.PointAt("worker") };
                            default:
                                bool full = Team.slips == 15;
                                return new SidQuests.Goal { title = head, text = role + (full ? "the grid is complete: share it with the team." : Team.Two ? "place your two dispatch slips on the grid at " + (lead?.placeName ?? "the noticeboard") + "." : lead?.goal ?? "sort the dispatch slips.") + paused, where = w.PointAt("clerk") };
                        }
                    }
                    var missing = MysRoles.Order.Where(r => !MysRoles.Has(Team.clues, r)).Select(r => MysRoles.Name(r)).ToList();
                    return new SidQuests.Goal { title = head + " · Clues " + Team.ClueCount + "/3", text = "Your clue is shared! Waiting for the " + string.Join(" and ", missing) + ". Cheer them on from the phone's Mystery tab." + paused };
                }
                case MysPhase.Board:
                    return new SidQuests.Goal { title = head, text = "All three clues are in. Meet Maria at the case board in the library and decide together where to look." + Paused(), where = libDoor ?? w.PointAt("maria") };
                case MysPhase.Recover:
                    if (!Team.opened) return new SidQuests.Goal { title = head, text = "Go to " + (cs?.recoverPlaceName ?? "the wharf") + " and check the crates with " + (cs?.attendant ?? "the attendant") + ". Each investigator checks their own clue." + Paused(), where = w.PointAt("crates") };
                    return new SidQuests.Goal { title = head, text = "The crate is open! Look closely: match the engraving on the " + (cs?.item ?? "item") + " to the exhibition photo.", where = w.PointAt("crates") };
                case MysPhase.Return:
                    return new SidQuests.Goal { title = head, text = "Bring the " + (cs?.item ?? "item") + " back to Maria at the Sidney Library.", where = libDoor ?? w.PointAt("maria") };
            }
            return default;
        }

        /// <summary>" Waiting for Ben (Interviewer)..." when a role's player has dropped or left.</summary>
        static string Paused()
        {
            if (Team == null) return "";
            var gone = Team.members.Where(m => !m.connected && m.roles != 0).Select(m => m.name + " (" + MysRoles.Names(m.roles) + ")").ToList();
            if (Team.orphanRoles != 0) gone.Add("someone to take the " + MysRoles.Names(Team.orphanRoles) + " lead");
            return gone.Count == 0 ? "" : "\nWaiting for " + string.Join(", ", gone) + ". Take over in the phone's Mystery tab.";
        }

        // ------------------------------------------------------------------------------------------------ interaction
        /// <summary>E at one of the club's points (SidKind.Mystery), or at the library's community board.</summary>
        public static void Use(SidInteractable it)
        {
            if (!it || !I) return;
            var cs = Case; var p = Phase;
            switch (it.id)
            {
                case "maria": case "board": case "sign":
                    UseBoard(it.id == "maria");
                    break;
                case "display":
                    if (OnCase && p == MysPhase.Investigate && Has(MysRole.Observer)) { lookedDisplay = true; MysScreens.Look("display"); }
                    else if (p == MysPhase.Return) UseBoard(true);
                    else SidHUD.I?.Toast(Solved(cs) ? "The " + (cs?.item ?? "compass") + " is back where it belongs, gleaming under the glass." : "An empty display case. A card reads: 'Coming soon: the Harbour Compass'.", SidUI.Gold, 4);
                    break;
                case "table":
                    if (OnCase && p == MysPhase.Investigate && Has(MysRole.Observer)) { lookedTable = true; MysScreens.Look("table"); }
                    else SidHUD.I?.Toast("The library's packing table: tape, string and a stamp pad for parcels.", SidUI.Gold, 4);
                    break;
                case "basket":
                    if (OnCase && p == MysPhase.Investigate && Has(MysRole.Observer))
                    {
                        if (MysRoles.Has(Team.clues, MysRole.Observer)) { SidHUD.I?.Toast("You've already shared the packing label.", SidUI.Sea, 3); return; }
                        MysPuzzles.Label();
                    }
                    else SidHUD.I?.Toast("A recycling basket full of paper scraps.", SidUI.Gold, 3);
                    break;
                case "worker":
                    if (OnCase && p == MysPhase.Investigate && Has(MysRole.Interviewer))
                    {
                        if (MysRoles.Has(Team.clues, MysRole.Interviewer)) { I.world.Bark("worker", "Good luck with the case!"); return; }
                        MysPuzzles.Interview();
                    }
                    else if (OnCase) { I.world.Bark("worker", "I'm waiting for your team's Interviewer. Happy to answer their questions!"); SidHUD.I?.Toast("This lead is the Interviewer's.", SidUI.Sea, 3); }
                    else I.world.Bark("worker", "Morning! Busy day for deliveries.");
                    break;
                case "clerk": case "dispatch":
                    if (OnCase && p == MysPhase.Investigate && Has(MysRole.Analyst)) MysPuzzles.Dispatch();
                    else if (OnCase) { I.world.Bark("clerk", "These dispatch slips are for your team's Analyst."); SidHUD.I?.Toast("This lead is the Analyst's.", SidUI.Sea, 3); }
                    else I.world.Bark("clerk", "Dispatch records, all in order... mostly.");
                    break;
                case "attendant":
                    if (OnCase && p == MysPhase.Recover) MysBoard.Attendant();
                    else I.world.Bark("attendant", p == MysPhase.Return || Solved(cs) ? "Glad that compass found its way home!" : "Mind the crates, they're heavy!");
                    break;
                case "crates":
                    if (OnCase && p == MysPhase.Recover) MysBoard.Crates();
                    else SidHUD.I?.Toast("Wooden crates waiting for the wharf's displays.", SidUI.Gold, 3);
                    break;
            }
        }

        static bool Solved(MysCase cs) => cs != null && SidSave.State != null && SidSave.State.Flag("mystery:" + cs.id) || Phase >= MysPhase.Return;

        /// <summary>The club board (or Maria): the right screen for where our team is.</summary>
        public static void UseBoard(bool maria = false)
        {
            var p = Phase;
            if (Team == null || p == MysPhase.Lobby || p == MysPhase.Complete) { MysScreens.Club(); return; }
            switch (p)
            {
                case MysPhase.Briefing: MysScreens.Briefing(); break;
                case MysPhase.Investigate: MysScreens.Maria(); break;
                case MysPhase.Board: MysBoard.CaseBoard(); break;
                case MysPhase.Recover: MysScreens.Maria(); break;
                case MysPhase.Return: Request(MysOp.Deliver); break;
            }
        }

        // ------------------------------------------------------------------------------------------------ the tracker
        /// <summary>The team tracker under the coins: the case, clues and each investigator's role and progress.</summary>
        void UpdateTracker()
        {
            bool show = OnCase && SidGame.I && SidGame.I.Mode == SidGame.GameMode.Play && SidUI.RootRT && !SidTutorial.Active;
            if (!show) { if (tracker) tracker.gameObject.SetActive(false); return; }
            string key = Team.id + "|" + Team.revision + "|" + Team.phase;
            if (tracker && trackerKey == key) { tracker.gameObject.SetActive(true); return; }
            trackerKey = key;
            if (tracker) Destroy(tracker.gameObject);
            var cs = Case;
            int rows = Team.members.Count + (Team.orphanRoles != 0 ? 1 : 0);
            float h = 96 + rows * 52;
            var p = SidUI.Panel(SidUI.RootRT, new Color(1, 0.985f, 0.955f, 0.94f), SidUI.RoundLg, "Mystery tracker", true);
            tracker = ((RectTransform)p.transform).At(new Vector2(0, 1), new Vector2(32, -316), new Vector2(360, h));
            tracker.pivot = new Vector2(0, 1); tracker.anchoredPosition = new Vector2(32, -316);
            p.raycastTarget = false;
            var head = SidUI.Panel(tracker, MysUI.Teal, SidUI.RoundLg, "Head"); ((RectTransform)head.transform).Place(new Vector2(0, 1), new Vector2(1, 1), new Vector2(0, -50), Vector2.zero);
            var ht = SidUI.Label(head.transform, "MYSTERY CLUB · " + PhaseLabel(Team.Phase), 18, SidUI.Heavy, Color.white, TextAnchor.MiddleLeft);
            ((RectTransform)ht.transform).Place(Vector2.zero, Vector2.one, new Vector2(18, 0), new Vector2(-70, 0));
            var clue = SidUI.Label(head.transform, Team.ClueCount + "/3", 22, SidUI.Heavy, Color.white, TextAnchor.MiddleRight);
            ((RectTransform)clue.transform).Place(Vector2.zero, Vector2.one, new Vector2(0, 0), new Vector2(-16, 0));
            var title = SidUI.Label(tracker, cs != null ? cs.title : "", 20, SidUI.Bold, SidUI.InkSoft, TextAnchor.MiddleLeft);
            ((RectTransform)title.transform).Place(new Vector2(0, 1), new Vector2(1, 1), new Vector2(18, -88), new Vector2(-12, -54));
            float y = -96;
            foreach (var m in Team.members)
            {
                AddRow(m.name + (m.key == MyKey ? " (you)" : ""), m.roles, m.connected, y);
                y -= 52;
            }
            if (Team.orphanRoles != 0) AddRow("Needs someone", Team.orphanRoles, false, y);
        }

        void AddRow(string who, int roles, bool connected, float y)
        {
            var row = SidUI.New("Row", tracker); row.Place(new Vector2(0, 1), new Vector2(1, 1), new Vector2(12, y - 46), new Vector2(-12, y));
            var first = MysRoles.Order.FirstOrDefault(r => MysRoles.Has(roles, r));
            var dot = SidUI.Icon(row, SidUI.Circle, roles == 0 ? SidUI.Hex("#CFC6B8") : MysRoles.Tint(first), 30); ((RectTransform)dot.transform).At(new Vector2(0, 0.5f), new Vector2(8, 0), new Vector2(30, 30));
            var em = SidUI.Icon(dot.transform, SidArcadeArt.Emoji(MysRoles.Emoji(first)), Color.white, 22); ((RectTransform)em.transform).At(new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(22, 22));
            bool done = roles != 0 && MysRoles.Order.Where(r => MysRoles.Has(roles, r)).All(r => MysRoles.Has(Team.clues, r) || Team.Phase > MysPhase.Investigate);
            var t = SidUI.Label(row, "<b>" + MysRoles.Names(roles) + "</b>  " + who + (connected ? "" : "  · away"), 18, SidUI.Body, connected ? SidUI.Ink : SidUI.InkSoft, TextAnchor.MiddleLeft);
            ((RectTransform)t.transform).Place(Vector2.zero, Vector2.one, new Vector2(48, 0), new Vector2(-40, 0));
            t.horizontalOverflow = HorizontalWrapMode.Wrap; t.resizeTextForBestFit = true; t.resizeTextMinSize = 12; t.resizeTextMaxSize = 18;
            if (done)
            {
                var c = SidUI.Icon(row, SidUI.Circle, MysUI.Good, 26); ((RectTransform)c.transform).At(new Vector2(1, 0.5f), new Vector2(-16, 0), new Vector2(26, 26));
                var ck = SidUI.Icon(c.transform, SidArcadeArt.Icon("check"), Color.white, 18); ((RectTransform)ck.transform).At(new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(18, 18));
            }
        }

        public static string PhaseLabel(MysPhase p)
        {
            switch (p)
            {
                case MysPhase.Lobby: return "Team forming";
                case MysPhase.Briefing: return "Briefing";
                case MysPhase.Investigate: return "Investigating";
                case MysPhase.Board: return "Case board";
                case MysPhase.Recover: return "Recovery";
                case MysPhase.Return: return "Return";
                default: return "Solved";
            }
        }
    }
}
