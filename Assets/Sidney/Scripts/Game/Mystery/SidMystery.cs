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
    /// its own team's phase (opening the briefing, placing the team at the library, the finale), always knows the one
    /// next step (<see cref="Step"/>) and shows it on the club's card under the coins with the team and the way there
    /// (the route, a marker at the edge of the screen), keeps the team's chat, answers the club's interaction points
    /// and pays the reward once per case.</summary>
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
        RectTransform card; string cardKey; Text whereText;
        RectTransform way, wayArrow; Text wayText;
        SidRoom exitRoom; Vector3? exitAt; float exitT;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            I = null; Town = null; Team = null; Case = null; Changed = null; Noted = null; Chatted = null; lookedDisplay = lookedTable = false; soloQueue.Clear();
            Chat.Clear(); Unread = 0;
        }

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
            Chat.Clear(); Unread = 0;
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
            string name = me ? "You" : who;
            var tint = MysRoles.Tint((MysRole)Mathf.Clamp(arg, 0, 2));
            switch (kind)
            {
                case MysNote.Joined:
                    if (!me) Toast(who + " joined the team" + (string.IsNullOrEmpty(text) ? "!" : " as the " + text + "."), SidUI.Sage);
                    Log(key, who, me ? "You joined the team." : who + " joined the team.");
                    SidAudio.Play(SidAudio.Done, 0.4f);
                    break;
                case MysNote.Left:
                    if (!me) Toast(who + " left the team." + (OnCase && arg != 0 ? " Their " + text + " lead needs someone: phone, Mystery tab." : ""), SidUI.Coral);
                    if (!me) Log(key, who, who + " left the team.");
                    break;
                case MysNote.Lost: Toast(who + " lost their connection. Their place is kept.", SidUI.Coral); Log(key, who, who + " lost their connection."); break;
                case MysNote.Back: if (!me) { Toast(who + " is back!", SidUI.Sage); Log(key, who, who + " is back."); } break;
                case MysNote.Clue:
                    Toast(name + " found the " + text + "'s clue!  Clues " + Team.ClueCount + "/3", tint);
                    Log(key, who, name + " found the " + text + "'s clue!  " + Team.ClueCount + "/3");
                    SidAudio.Play("chime_soft", 0.6f);
                    break;
                case MysNote.Slip: if (!me) SidAudio.Play("paper", 0.3f); break;
                case MysNote.Wrong: SidAudio.Play("ui_error", 0.4f); Log("", "", "Not that place. Look at the clues again!"); break;
                case MysNote.Solved: SidAudio.Play("success", 0.7f); Log("", "", "Solved on the board! Next stop: " + (cs?.recoverPlaceName ?? "the wharf") + "."); break;
                case MysNote.CheckOk: SidAudio.Play("tick", 0.5f); break;
                case MysNote.CheckBad: if (me) SidAudio.Play("ui_error", 0.4f); break;
                case MysNote.Opened: SidAudio.Play("pop", 0.7f); if (I && I.world) I.world.OpenCrate(); Log("", "", "The crate is open!"); break;
                case MysNote.Recovered: Toast("The " + (cs != null ? cs.item : "item") + " is safe! Back to Maria.", SidUI.Gold); Log("", "", "The " + (cs != null ? cs.item : "item") + " is safe!"); break;
                case MysNote.Reassigned: Toast(name + " took over the " + text + " lead.", tint); Log(key, who, name + " took over the " + text + " lead."); break;
                case MysNote.Say: Heard(key, who, arg >= 0 ? QuickLine(arg) : text, me); break;
                case MysNote.Ping:
                    if (!me)
                    {
                        Toast(who + " pinged their spot on your map.", SidUI.Lilac);
                        if (SidHUD.I) SidHUD.I.AddPin(at, SidUI.Lilac, who);
                        SidAudio.Play("pop", 0.4f);
                    }
                    Log(key, who, name + " pinged their spot on the map.");
                    break;
            }
            Noted?.Invoke(kind, who, text, arg, me);
        }

        // ------------------------------------------------------------------------------------------------ the team's chat
        /// <summary>One line of the team's chat: something a teammate said, or a note about the case (a clue found...).</summary>
        public sealed class ChatLine { public string key = "", who = "", text = ""; public bool mine, note; public float time; }
        /// <summary>The team's chat since we joined (SidMysteryChat.cs draws it: in every club screen, and with T in town).</summary>
        public static readonly List<ChatLine> Chat = new List<ChatLine>();
        public static event Action<ChatLine> Chatted;
        /// <summary>Lines that arrived while the chat was shut.</summary>
        public static int Unread;
        const int KeepChat = 80;

        /// <summary>The quick lines (append only: their number goes over the network).</summary>
        public static readonly string[] QuickLines = { "On my way!", "Found my clue!", "Need a hand?", "Great work, team!", "Meet at the library?", "I'm ready!", "What do you think?", "Let's go!" };
        public static string QuickLine(int i) => i >= 0 && i < QuickLines.Length ? QuickLines[i] : "...";

        /// <summary>Say something to the team (typed).  It shows once the host passes it back.</summary>
        public static bool Say(string text)
        {
            text = SidChat.Clean(text);
            if (text.Length == 0 || Team == null) return false;
            if (text.Length > SidMysteryHost.MaxSay) text = text.Substring(0, SidMysteryHost.MaxSay);
            return Request(MysOp.Say, -1, text);
        }
        /// <summary>One of the quick lines.</summary>
        public static bool SayQuick(int i) => Team != null && i >= 0 && i < QuickLines.Length && Request(MysOp.Say, i);

        internal static SidNetPlayer PlayerOf(string key)
        {
            if (string.IsNullOrEmpty(key)) return null;
            foreach (var p in SidNetPlayer.All) if (p && p.Key == key) return p;
            return null;
        }

        static void Heard(string key, string who, string text, bool me)
        {
            text = SidChat.Clean(text);
            if (text.Length == 0) return;
            var from = PlayerOf(key);
            if (!me && from && SidSocial.HidesChat(from.SocialId)) return;       // someone you muted or blocked
            Add(new ChatLine { key = key ?? "", who = me && SidSave.Settings != null && !string.IsNullOrEmpty(SidSave.Settings.playerName) ? SidSave.Settings.playerName : who, text = text, mine = me });
            // out in town it is a chat line like any other (the feed bottom left, a bubble over their head)
            SidChat.Team(from, who, text, me);
            if (me) { if (SidPlayer.I) SidHUD.I?.Bark(SidPlayer.I.transform, text, 6); }
            else
            {
                if (from && from.Avatar && from.Visible) SidHUD.I?.Bark(from.transform, text, 6);
                SidAudio.Play("chat", 0.4f, true);
            }
        }

        /// <summary>A note about the case in the team's chat.</summary>
        static void Log(string key, string who, string text) => Add(new ChatLine { key = key ?? "", who = who ?? "", text = text, note = true });

        static void Add(ChatLine line)
        {
            line.time = Time.unscaledTime;
            Chat.Add(line);
            if (Chat.Count > KeepChat) Chat.RemoveRange(0, Chat.Count - KeepChat);
            if (!line.mine && !line.note && !MysChat.Reading) Unread++;
            try { Chatted?.Invoke(line); } catch (Exception e) { Debug.LogException(e); }
        }

        /// <summary>The chat is being read: nothing is unread any more.</summary>
        public static void ReadAll() { Unread = 0; }

        /// <summary>The host's last refusal (the online test reads it).</summary>
        public static string LastRefusal { get; private set; }
        public static int Refusals { get; private set; }
        internal static void Refused(string why) { LastRefusal = why; Refusals++; Toast(why, SidUI.Coral); SidAudio.Play("ui_error", 0.3f, true); Noted?.Invoke(0, "", why, -1, true); }

        static void Toast(string s, Color c) => SidHUD.I?.Toast(s, c, 4.5f);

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
            if (fresh) { lookedDisplay = lookedTable = false; Chat.Clear(); Unread = 0; }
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
                        Log("", "", "The case is open. Good luck, investigators!");
                        if (MysScreen.IsOpen("briefing")) MysScreen.CloseTop();
                        ToLibraryEntrance();
                        Toast("The case is open! Your next step is on the card on the left.", SidUI.Gold);
                    }
                    break;
                case MysPhase.Board:
                    if (was >= 0) { Toast("All three clues are in! Back to Maria's case board.", SidUI.Gold); Log("", "", "All three clues are in! Back to Maria's case board."); }
                    break;
                case MysPhase.Recover:
                    if (was >= 0 && !MysScreen.IsOpen("board")) Toast("Solved on the board! Next stop: " + (Case?.recoverPlaceName ?? "the wharf") + ".", SidUI.Gold);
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
            UpdateCard();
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

        /// <summary>The one next thing to do, in a few words, and where.</summary>
        public struct MysStep
        {
            public string text;        // "Talk to Rory, the delivery worker"
            public string place;       // "Fresh Market"
            public string wait;        // who or what we are waiting for, if anything
            public Vector3? where;     // the spot itself
            public SidRoom room;       // the room it is in (null: out in town)
            public bool Has => text != null;
        }

        /// <summary>What this player does next.  Every phase of a case has exactly one answer, so the card, the marker,
        /// the route, the phone and Maria all say the same thing.</summary>
        public static MysStep Step()
        {
            if (Team == null || !I) return default;
            var cs = Case; var w = I.world;
            var lib = SidMysteryWorld.Library; var libRoom = lib ? lib.room : null;
            MysStep AtLibrary(string text, string point) => new MysStep { text = text, place = "Sidney Library", where = w.PointAt(point), room = libRoom };
            switch (Team.Phase)
            {
                case MysPhase.Lobby:
                {
                    var me = Me; int n = Team.members.Count;
                    bool all = n >= SidMysteryHost.MinTeam && Team.members.All(m => m.ready && m.connected);
                    string text = me != null && !me.ready ? "Press I'm ready! at the club board"
                        : n < SidMysteryHost.MinTeam ? "Wait for a teammate to join"
                        : all ? (Team.leader == MyKey ? "Start the case at the club board" : "Wait for the leader to start the case") : "Wait for everyone to be ready";
                    var s = AtLibrary(text, "maria"); s.wait = n + " of 3 investigators on the team."; return s;
                }
                case MysPhase.Briefing: return AtLibrary("Listen to Maria's briefing", "maria");
                case MysPhase.Investigate:
                {
                    string paused = Paused();
                    foreach (var r in MysRoles.Order)
                    {
                        if (!Has(r) || MysRoles.Has(Team.clues, r)) continue;
                        var lead = cs?.Lead(r);
                        switch (r)
                        {
                            case MysRole.Observer:
                            {
                                var s = !lookedDisplay ? AtLibrary("Look at the empty display case", "display")
                                    : !lookedTable ? AtLibrary("Check the packing table", "table") : AtLibrary("Search the recycling basket", "basket");
                                s.wait = paused; return s;
                            }
                            case MysRole.Interviewer:
                                return new MysStep { text = "Talk to " + (lead?.npc ?? "the delivery worker") + (string.IsNullOrEmpty(lead?.npcRole) ? "" : ", the " + lead.npcRole), place = lead?.Short ?? "Fresh Market", where = w.PointAt("worker"), wait = paused };
                            default:
                            {
                                bool full = Team.slips == 15;
                                // (a team of two shares the grid: with our own slips in, the rest is our partner's)
                                bool mineIn = !full && Enumerable.Range(0, 4).All(i => (Team.slips & (1 << i)) != 0 || Team.SlipOwner(i)?.key != MyKey);
                                if (mineIn) continue;
                                string who = lead?.npc ?? "the dispatch clerk";
                                return new MysStep { text = full ? "Share the finished grid with the team" : Team.Two ? "Place your two dispatch slips with " + who : "Sort the dispatch slips with " + who, place = lead?.Short ?? "Beacon Plaza", where = w.PointAt("clerk"), wait = paused };
                            }
                        }
                    }
                    // our own work is done: back to the library, where the team meets
                    var busy = Team.members.Where(m => m.key != MyKey && MysRoles.Order.Any(r => MysRoles.Has(m.roles, r) && !MysRoles.Has(Team.clues, r))).Select(m => m.name).ToList();
                    var wait = AtLibrary("Your clue is in! Meet your team at the library", "maria");
                    wait.wait = (busy.Count > 0 ? "Waiting for " + string.Join(" and ", busy) + "'s clue." : "") + paused;
                    return wait;
                }
                case MysPhase.Board: { var s = AtLibrary("Solve the case together at Maria's board", "maria"); s.wait = Paused(); return s; }
                case MysPhase.Recover:
                    return new MysStep { text = Team.opened ? "Find the " + (cs?.item ?? "item") + " in the open crate" : "Check the crates with your team", place = cs?.recoverPlaceName ?? "Beacon Wharf", where = w.PointAt("crates"), wait = Paused() };
                case MysPhase.Return: return AtLibrary("Bring the " + (cs?.item ?? "item") + " back to Maria", "maria");
            }
            return default;
        }

        /// <summary>The step as the game's goal (SidQuests asks: the minimap's goal pin, the phone, the route).  Its place
        /// is where to head for out in town: the door of the building the step is in.</summary>
        public static SidQuests.Goal Goal()
        {
            var st = Step();
            if (!st.Has) return default;
            var cs = Case;
            Vector3? to = st.where;
            if (st.room && SidRoom.Current != st.room) { var store = StoreOf(st.room); if (store) to = store.DoorPosition; }
            return new SidQuests.Goal { title = "Mystery Club · " + (cs != null ? cs.title : "the case"), text = st.text + (string.IsNullOrEmpty(st.place) ? "." : " (" + st.place + ").") + (string.IsNullOrEmpty(st.wait) ? "" : "\n" + st.wait.Trim()), where = to };
        }

        /// <summary>The club's own card shows the step while we are on a team, so the game's goal card stays away
        /// (one place to look, not two).</summary>
        public static bool HudOwnsGoal => Team != null && Team.Phase < MysPhase.Complete && I;
        /// <summary>The club's card on the HUD while it shows (the HUD stacks its chips under it).</summary>
        internal static RectTransform HudCard => I && I.card && I.card.gameObject.activeInHierarchy ? I.card : null;

        static SidStore StoreOf(SidRoom room) { foreach (var s in SidStore.All) if (s && s.room == room) return s; return null; }

        /// <summary>" Waiting for Ben (Interviewer)..." when a role's player has dropped or left.</summary>
        static string Paused()
        {
            if (Team == null) return "";
            var gone = Team.members.Where(m => !m.connected && m.roles != 0).Select(m => m.name + " (" + MysRoles.Names(m.roles) + ")").ToList();
            if (Team.orphanRoles != 0) gone.Add("someone to take the " + MysRoles.Names(Team.orphanRoles) + " lead");
            return gone.Count == 0 ? "" : " Waiting for " + string.Join(", ", gone) + ": take over on the phone's Mystery tab.";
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
                    else if (OnCase && p == MysPhase.Investigate) SidHUD.I?.Toast(NotYours(MysRole.Observer), SidUI.Sea, 3);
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
                    else if (OnCase) { I.world.Bark("worker", "I'm waiting for your team's Interviewer. Happy to answer their questions!"); SidHUD.I?.Toast(NotYours(MysRole.Interviewer), SidUI.Sea, 3); }
                    else I.world.Bark("worker", "Morning! Busy day for deliveries.");
                    break;
                case "clerk": case "dispatch":
                    if (OnCase && p == MysPhase.Investigate && Has(MysRole.Analyst)) MysPuzzles.Dispatch();
                    else if (OnCase) { I.world.Bark("clerk", "These dispatch slips are for your team's Analyst."); SidHUD.I?.Toast(NotYours(MysRole.Analyst), SidUI.Sea, 3); }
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

        /// <summary>"That's Ana's lead (Interviewer). Yours is on the card on the left."</summary>
        static string NotYours(MysRole r)
        {
            var holder = Team?.Holder(r);
            return (holder != null ? "That's " + holder.name + "'s lead (" + MysRoles.Name(r) + ")." : "That's the " + MysRoles.Name(r) + "'s lead.") + " Yours is on the card on the left.";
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

        // ------------------------------------------------------------------------------------------------ the club's card
        const float CardW = 396;

        /// <summary>The club's card under the coins while we are on a team: the next step and where it is, the team
        /// (who has which role, who is done) and the way into the team's chat.  With it, a marker at the edge of the
        /// screen points the way while the place is far off or out of sight.</summary>
        void UpdateCard()
        {
            bool show = HudOwnsGoal && SidGame.I && SidGame.I.Mode == SidGame.GameMode.Play && SidUI.RootRT && !SidTutorial.Active;
            if (!show)
            {
                if (card) card.gameObject.SetActive(false);
                if (way) way.gameObject.SetActive(false);
                return;
            }
            var st = Step();
            string key = Team.id + "|" + Team.revision + "|" + Team.phase + "|" + st.text + "|" + st.wait + "|" + st.place + "|" + Unread + "|" + SidUI.Scale;
            if (!card || cardKey != key) { cardKey = key; BuildCard(st); }
            card.gameObject.SetActive(true);
            // where to head for right now: the spot, or the door on the way to it
            var pl = SidPlayer.I; var to = Heading(st, out bool viaDoor);
            float dist = pl && to.HasValue ? SidJobs.Flat(pl.transform.position - to.Value).magnitude : 0;
            if (whereText)
            {
                bool there = st.room ? SidRoom.Current == st.room : !(pl && pl.InInterior);
                string far = viaDoor ? "leave by the door" : !there ? RoundMetres(routeMine && SidRoute.Active ? Mathf.Max(dist, SidRoute.Remaining) : dist) : dist < 4 ? "right here" : RoundMetres(dist);
                whereText.text = (string.IsNullOrEmpty(st.place) ? "" : st.place + "  ·  ") + far;
            }
            UpdateWaypoint(to, dist);
        }

        static string RoundMetres(float m) => (m < 20 ? Mathf.RoundToInt(m) : Mathf.RoundToInt(m / 5f) * 5) + " m";

        /// <summary>Where the step is from here: the spot itself when we are in the same space, else the door that leads
        /// towards it (the way out of the room we are in, or the door of the building it is in).</summary>
        Vector3? Heading(MysStep st, out bool viaDoor)
        {
            viaDoor = false;
            if (!st.where.HasValue) return null;
            var pl = SidPlayer.I; var here = SidRoom.Current;
            bool inside = pl && pl.InInterior;
            if (inside && here && st.room == here) return st.where;
            if (inside)
            {
                viaDoor = true;
                if (exitRoom != here || Time.unscaledTime > exitT)
                {
                    exitRoom = here; exitT = Time.unscaledTime + 1f; exitAt = null;
                    if (here) foreach (var it in SidInteractable.All) if (it && it.kind == SidKind.Door && SidRoom.Of(it.transform) == here) { exitAt = it.transform.position; break; }
                }
                return exitAt;
            }
            if (st.room) { var store = StoreOf(st.room); if (store) return store.DoorPosition; }
            return st.where;
        }

        void BuildCard(MysStep st)
        {
            if (card) Destroy(card.gameObject);
            whereText = null;
            var p = SidUI.Panel(SidUI.RootRT, new Color(1, 0.985f, 0.955f, 0.96f), SidUI.RoundLg, "Mystery card", true);
            p.raycastTarget = false;
            card = (RectTransform)p.transform;
            card.anchorMin = card.anchorMax = card.pivot = new Vector2(0, 1); card.anchoredPosition = new Vector2(SidHUD.Inset, SidHUD.UnderQuest);       // under the HUD's quest card (SH-051)
            card.sizeDelta = new Vector2(CardW, 100);
            // the head: the club, and how far the case has come
            ArcUI.Panel(card, MysUI.Teal, 0, 0, CardW, 50, SidUI.RoundLg, "Head");
            ArcUI.Panel(card, MysUI.Teal, 0, 26, CardW, 24, null, "Head foot").sprite = null;
            ArcUI.Emoji(card, "magnifier", 30, 25, 30);
            ArcUI.Txt(card, "MYSTERY CLUB", 18, SidUI.Heavy, Color.white, TextAnchor.MiddleLeft, 54, 0, 190, 50);
            string progress = Team.Phase == MysPhase.Investigate ? "Clues " + Team.ClueCount + "/3" : Team.Phase == MysPhase.Lobby ? "Team " + Team.members.Count + "/3" : "Step " + (MysUI.StepOf(Team.Phase) + 1) + " of " + MysUI.Steps.Length;
            ArcUI.Txt(card, progress, 18, SidUI.Heavy, Color.white, TextAnchor.MiddleRight, CardW - 190, 0, 172, 50);
            // the next step
            float y = 62, tw = CardW - 40;
            ArcUI.Txt(card, "YOUR NEXT STEP", 15, SidUI.Heavy, MysUI.Teal, TextAnchor.UpperLeft, 20, y, tw, 22); y += 24;
            var step = ArcUI.Txt(card, st.Has ? st.text : "", 25, SidUI.Bold, SidUI.Ink, TextAnchor.UpperLeft, 20, y, tw, 30);
            float sh = SidUI.TextHeight(step, tw); step.rectTransform.sizeDelta = new Vector2(tw, sh); y += sh + 6;
            if (st.where.HasValue)
            {
                var pin = ArcUI.Panel(card, MysUI.Gold, 20, y + 3, 20, 20, SidUI.Circle, "Pin"); ArcUI.Panel(pin.transform, Color.white, 6, 6, 8, 8, SidUI.Circle, "Dot");
                whereText = ArcUI.Txt(card, st.place ?? "", 19, SidUI.Heavy, MysUI.Teal, TextAnchor.UpperLeft, 48, y, tw - 28, 26);
                whereText.horizontalOverflow = HorizontalWrapMode.Overflow;
                y += 30;
            }
            if (!string.IsNullOrEmpty(st.wait))
            {
                var wt = ArcUI.Txt(card, st.wait.Trim(), 18, SidUI.Body, SidUI.InkSoft, TextAnchor.UpperLeft, 20, y, tw, 24);
                float wh = SidUI.TextHeight(wt, tw); wt.rectTransform.sizeDelta = new Vector2(tw, wh); y += wh + 4;
            }
            y += 6; ArcUI.Panel(card, MysUI.Line, 20, y, tw, 2, null, "Rule").sprite = null; y += 10;
            // the team
            foreach (var m in Team.members) { TeamRow(m.name + (m.key == MyKey ? " (you)" : ""), m, m.roles, m.connected, y); y += 46; }
            if (Team.orphanRoles != 0) { TeamRow("Needs someone", null, Team.orphanRoles, false, y); y += 46; }
            // the team's chat
            y += 4; ArcUI.Panel(card, MysUI.Line, 20, y, tw, 2, null, "Rule").sprite = null; y += 10;
            var cap = ArcUI.Panel(card, SidUI.Hex("#F1E3C8"), 20, y, 34, 30, SidUI.Round, "Key");
            ArcUI.Txt(cap.transform, "T", 18, SidUI.Heavy, SidUI.Ink, TextAnchor.MiddleCenter, 0, 0, 34, 30);
            ArcUI.Txt(card, "Team chat" + (MysChat.CanQuit ? "<color=#9A8E7E>  ·  Quit</color>" : ""), 19, SidUI.Bold, SidUI.Ink, TextAnchor.MiddleLeft, 64, y, 200, 30);
            if (Unread > 0)
            {
                var dot = ArcUI.Panel(card, MysUI.Bad, CardW - 20 - 110, y, 110, 30, SidUI.Pill, "Unread");
                ArcUI.Txt(dot.transform, Unread + " new", 17, SidUI.Heavy, Color.white, TextAnchor.MiddleCenter, 0, 0, 110, 30);
                ArcFx.Pulse(dot, 0.05f, 4f);
            }
            y += 30 + 14;
            card.sizeDelta = new Vector2(CardW, y);
        }

        void TeamRow(string who, MysMember m, int roles, bool connected, float y)
        {
            var first = MysRoles.Order.FirstOrDefault(r => MysRoles.Has(roles, r));
            var tint = roles == 0 ? SidUI.Hex("#CFC6B8") : MysRoles.Tint(first);
            if (m != null) MysUI.Avatar(card, m, tint, 40, y + 21, 40);
            else { var d = ArcUI.Panel(card, tint, 20, y + 1, 40, 40, SidUI.Circle, "Role"); ArcUI.Emoji(d.transform, MysRoles.Emoji(first), 20, 20, 26); }
            bool lobby = Team.Phase == MysPhase.Lobby;
            bool done = lobby ? m != null && m.ready : roles != 0 && MysRoles.Order.Where(r => MysRoles.Has(roles, r)).All(r => MysRoles.Has(Team.clues, r) || Team.Phase > MysPhase.Investigate);
            float tw = CardW - 72 - (done ? 56 : 20);
            var name = ArcUI.Txt(card, who + (connected ? "" : "  · away"), 19, SidUI.Bold, connected ? SidUI.Ink : SidUI.InkSoft, TextAnchor.LowerLeft, 72, y, tw, 22);
            name.horizontalOverflow = HorizontalWrapMode.Overflow; ArcUI.Fit(name, 13);
            var role = ArcUI.Txt(card, lobby ? (done ? "Ready" : "Getting ready") : MysRoles.Names(roles), 16, SidUI.Heavy, lobby ? SidUI.InkSoft : Color.Lerp(tint, SidUI.Ink, 0.25f), TextAnchor.UpperLeft, 72, y + 22, tw, 20);
            role.horizontalOverflow = HorizontalWrapMode.Overflow; ArcUI.Fit(role, 12);
            if (done)
            {
                var c = ArcUI.Panel(card, MysUI.Good, CardW - 20 - 28, y + 7, 28, 28, SidUI.Circle, "Done");
                ArcUI.Icon(c.transform, "check", Color.white, 14, 14, 18);
            }
        }

        // ------------------------------------------------------------------------------------------------ the way there
        void BuildWaypoint()
        {
            way = SidUI.New("Mystery waypoint", SidUI.RootRT);
            way.anchorMin = way.anchorMax = new Vector2(0.5f, 0.5f); way.sizeDelta = new Vector2(62, 62);
            way.SetAsFirstSibling();           // under the HUD's cards
            var bub = SidUI.Panel(way, MysUI.Gold, SidUI.Circle, "Bubble", true); ((RectTransform)bub.transform).Fill(); bub.raycastTarget = false;
            var face = SidUI.Panel(way, Color.white, SidUI.Circle, "Face"); ((RectTransform)face.transform).Fill(5); face.raycastTarget = false;
            var em = SidUI.Icon(way, SidArcadeArt.Emoji("magnifier"), Color.white, 36);
            var er = (RectTransform)em.transform; er.anchorMin = er.anchorMax = er.pivot = new Vector2(0.5f, 0.5f); er.anchoredPosition = Vector2.zero; er.sizeDelta = new Vector2(36, 36);
            var arrowSprite = Resources.Load<Sprite>("UI/icon_arrow");
            wayArrow = SidUI.New("Arrow", way); wayArrow.anchorMin = wayArrow.anchorMax = new Vector2(0.5f, 0.5f); wayArrow.sizeDelta = new Vector2(132, 132);
            var ai = SidUI.Icon(wayArrow, arrowSprite ? arrowSprite : SidUI.Circle, MysUI.Gold, 28); ((RectTransform)ai.transform).At(new Vector2(0.5f, 1), Vector2.zero, new Vector2(28, 28));
            wayText = SidUI.Label(way, "", 19, SidUI.Heavy, Color.white, TextAnchor.UpperCenter);
            var o = wayText.gameObject.AddComponent<Outline>(); o.effectColor = new Color(0.16f, 0.12f, 0.08f, 0.85f); o.effectDistance = new Vector2(1.5f, -1.5f);
            ((RectTransform)wayText.transform).Place(new Vector2(-1.5f, -0.8f), new Vector2(2.5f, 0f), Vector2.zero, Vector2.zero);
            wayText.horizontalOverflow = HorizontalWrapMode.Overflow;
        }

        /// <summary>The marker that leads to the step: over the place while it is in view and far off, at the edge of
        /// the screen with an arrow while it is not.  Close by, the magnifier floating over the spot takes over.</summary>
        void UpdateWaypoint(Vector3? target, float dist)
        {
            var cam = Camera.main;
            bool on = target.HasValue && cam && SidPlayer.I && dist > 3.5f && !SidPlayer.I.InVehicle;
            if (on && !way) BuildWaypoint();
            if (!way) return;
            if (!on) { way.gameObject.SetActive(false); return; }
            var sp = cam.WorldToScreenPoint(target.Value + Vector3.up * (1.5f + Mathf.Sin(Time.unscaledTime * 3.5f) * 0.08f));
            bool behind = sp.z < 0; if (behind) { sp.x = Screen.width - sp.x; sp.y = Screen.height - sp.y; }
            float m = 96;
            bool off = behind || sp.x < m || sp.x > Screen.width - m || sp.y < m || sp.y > Screen.height - m;
            if (!off && dist < 14f) { way.gameObject.SetActive(false); return; }
            var c = new Vector2(Screen.width / 2f, Screen.height / 2f);
            var v = new Vector2(sp.x, sp.y) - c;
            if (off)
            {
                if (behind && v.sqrMagnitude < 1) v = Vector2.down;
                float sx = (Screen.width / 2f - m) / Mathf.Max(1e-3f, Mathf.Abs(v.x)), sy = (Screen.height / 2f - m) / Mathf.Max(1e-3f, Mathf.Abs(v.y));
                v *= Mathf.Min(sx, sy);
            }
            way.gameObject.SetActive(true);
            RectTransformUtility.ScreenPointToLocalPointInRectangle(SidUI.RootRT, c + v, null, out var lp);
            way.anchoredPosition = lp;
            wayArrow.gameObject.SetActive(off);
            if (off) wayArrow.localRotation = Quaternion.Euler(0, 0, Mathf.Atan2(v.y, v.x) * Mathf.Rad2Deg - 90);
            wayText.text = RoundMetres(dist);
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
