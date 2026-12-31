using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using Unity.Services.Authentication;
using Unity.Services.Core;
using Unity.Services.Multiplayer;
using UnityEngine;
using UnityEngine.UI;

namespace SidneyHarbor.Game
{
    /// <summary>Online play with Netcode for GameObjects: up to <see cref="MaxPlayers"/> people in one Sidney.
    /// Two kinds of online town, both through Unity Multiplayer Services (Relay: no port forwarding):
    /// <b>public</b> towns listed in the lobby for anyone to join (each row is a town's name, a short id so two towns
    /// that share a name stay distinct, and how many places are left; a full town stays listed). Starting a new public
    /// town is its own button. Quick match (<see cref="FindPublicTown"/>, -sidneyOnlinePublic) still joins one with room
    /// or opens one. <b>Private</b> towns are only reachable with their session code (they never appear in that list, and their
    /// host turns away anyone who arrives from it).  Friends on one Wi-Fi/LAN can also play without the
    /// internet: a same-network town announces itself and shows up in the lobby (SidLanBeacon), so nobody types an IP.  The
    /// host is the server; every machine keeps its own SidPlayer, camera and save, and a SidNetPlayer per player shows
    /// the others.  The host's clock and weather are everyone's.  The game is online only: the title's Play opens the
    /// lobby, and a game that loses its town goes back to the title (<see cref="ToTitle"/>).</summary>
    public partial class SidOnline : MonoBehaviour
    {
        public static SidOnline I;

        // ------------------------------------------------------------ SH-088: Play Together is closed for now
        /// <summary>SH-088: Play Together (visiting other players' towns, opening yours to them, joining a friend, town
        /// invitations) is switched off until further notice.  Nothing of it was removed: set this back to true and it all
        /// works as before.  Single Player (<see cref="PlayPrivate"/>, a private town of your own) does not depend on it.</summary>
        public static readonly bool PlayTogetherEnabled = false;
        static bool? playTogetherForced;
        /// <summary>May a multiplayer session start right now?  Off for players while <see cref="PlayTogetherEnabled"/> is
        /// false.  The automated online tests keep the whole system exercised: -sidneyPlayTogether (and its own audit's
        /// -sidneyPlayTogetherAudit), or any of the -sidneyOnline... quick starts they launch their copies with, switches it
        /// on for that run only.</summary>
        public static bool PlayTogetherAvailable
        {
            get
            {
                if (PlayTogetherEnabled) return true;
                if (!playTogetherForced.HasValue)
                    playTogetherForced = Environment.GetCommandLineArgs().Any(a => a.StartsWith("-sidneyPlayTogether", StringComparison.OrdinalIgnoreCase)
                        || a.StartsWith("-sidneyOnline", StringComparison.OrdinalIgnoreCase));
                return playTogetherForced.Value;
            }
        }
        /// <summary>What a player is told wherever Play Together would have started.</summary>
        public const string PlayTogetherClosedNote = "Play Together is taking a break for now. It will be back soon!";
        /// <summary>Every way into a multiplayer session asks this first: true (with a word to the player in town) while Play
        /// Together is closed.</summary>
        static bool PlayTogetherClosed(string what)
        {
            if (PlayTogetherAvailable) return false;
            Log("refused (" + what + "): Play Together is switched off for now");
            if (SidGame.I && SidGame.I.Started) SidHUD.I?.Toast(PlayTogetherClosedNote, SidUI.Sea, 4);
            return true;
        }

        /// <summary>Players per private town (and per LAN game), host included.  8 suits a client-hosted town: the
        /// host's upload grows with players² (30 Hz movement + pose for each player to every other one, plus forwarded
        /// voice) and every machine draws an avatar, a car and a house interior per player.  Relay and Lobby would allow
        /// 100.  -sidneyOnlineCapacity N sets both sizes (tests).</summary>
        public static int PrivateCapacity = 8;
        /// <summary>Players per public town, host included (the matchmaking size).</summary>
        public static int PublicCapacity = 8;
        /// <summary>The most either size may be set to: guest house interiors take room slots 0..N-1 below the town and
        /// an owner's not-yet-shared interior takes slot 20 + its place (SidHouseSession), so N must stay under 20; 16
        /// also keeps a home connection's upload reasonable for the host.</summary>
        public const int CapacityCeiling = 16;
        public const ushort DefaultPort = 7777;
        /// <summary>Sent with every connection request; bump it whenever SidNetPlayer's synced data changes so an
        /// older build is turned away with a clear reason instead of misreading the newer one.  Public matchmaking
        /// only finds towns running this same protocol.</summary>
        public const string Protocol = "SidneyOnline/23";      // 23: decorating by the pieces' real shapes (the host checks a house with the same rules: things on dresser tops and shelves, chairs under tables; an older host would refuse them); 22: the Star Theater's show clock (SidNetPlayer.showClock); 21: the Library, the Coffee House, The Stitchery and the Arcade on streets off Beacon Avenue (an older build still has them there); 20: automatic lot reservations, shared design changes and parking from town view; 19: Needle Street, neighbourhood streets and public vehicle parking. 18: shared town vehicles and owner-only personal cars. 2: shared cars, seats and car security; 3: host-checked chat, proximity voice, account ids; 4: sleeping together; server-validated houses, access and visitor permissions; 5: public and private towns, up to CapacityCeiling players, the join route in the connection data; 6: host-validated player contacts; 7: Harbour Office join tickets (the host checks who is knocking, and drops sessions a moderator ends), and a lot per player, chosen on each visit and handed out by the host; 8: host migration (a town carries on when its host leaves; returning players show their live session); 9: the shared town clock, the pause menu in the pose, the new bedtime rule; 10: dedicated interior seating action included in visit access; 11: continuous nights without forced sleep; 12: NPC placeholder houses on the free lots (the host also checks the NPC plan, SidHousing.NpcSignature); 13: jobs (each player's shift and customer request, matched and checked by the host); 14: one garden per house (its record travels with the house; the host applies every gardening action and decorates gardens like rooms); 15: the Harbor Arcade on Beacon Avenue (an older build still has it on First Street, so players would not see it in the same place); 16: the shops on Beacon Avenue only (neighbour homes where the storefronts off it stood, the waterfront apartment blocks gone: an older build shows the old town); 17: the Mystery Club (host-run teams and cases, SidNetPlayerMystery)
        public enum Link { None, Relay, Direct }
        /// <summary>Who may come in: anyone matched by Play public, only people with the code, or a same-network game.</summary>
        public enum Access { None, Public, Private, Lan }
        /// <summary>Why the last attempt to play online failed (None after a success), for the lobby's message and tests.</summary>
        public enum Problem { None, BadCode, Full, Private, Version, Offline, Busy, Other, Closed, Expired }

        public static Link Kind => I ? I.kind : Link.None;
        public static Access Town => I ? I.access : Access.None;
        public static bool IsPublic => InSession && I.access == Access.Public;
        public static bool InSession => I && I.kind != Link.None && I.net && I.net.IsListening;
        bool personalTown;
        internal static bool PersonalTown => IsHost && I.personalTown;
        public static bool IsHost => InSession && I.net.IsServer;
        /// <summary>How many players fit in this town (host included); outside a town, the size of a new private one.</summary>
        public static int MaxPlayers => InSession ? I.capacity : Room(false);
        /// <summary>How many players are in this town now, you included (0 outside a town).</summary>
        public static int PlayerCount => InSession ? Mathf.Max(1, SidNetPlayer.All.Count(p => p && p.IsSpawned)) : 0;
        /// <summary>Joining or opening a town right now.</summary>
        public static bool Busy => I && I.busy;
        /// <summary>The Relay session code friends type to join; in a same-network town, the host's address (never shown to
        /// players: those towns are found by SidLanBeacon).</summary>
        public static string Code => I ? I.code : null;
        public static NetworkManager Net => I ? I.net : null;
        public static string Status => I ? I.status : "";
        public static Problem LastProblem => I ? I.problem : Problem.None;
        /// <summary>Session codes need this build linked to a Unity Cloud project (ProjectSettings cloudProjectId)
        /// with Relay and Lobby enabled; LAN play works without it.</summary>
        public static bool RelayAvailable => !string.IsNullOrEmpty(Application.cloudProjectId);

        // how a visitor got here, sent after the protocol in the connection data: a private town refuses "public"
        const string RoutePublic = "public", RouteCode = "code", RouteLan = "lan", RouteInvite = "invite";

        NetworkManager net; UnityTransport transport; ISession session;
        Link kind; Access access; int capacity; string code; bool busy, hosting;
        // the account of the friend whose invitation brought us here: we arrive beside them rather than the host
        // host: visitors whose Harbour Office join ticket checked out (client id -> account, session), and when to look
        // again whether a moderator has ended one of those sessions
        readonly Dictionary<ulong, (string uid, string sid)> verified = new Dictionary<ulong, (string, string)>();
        float nextRevokeCheck;
        Problem problem;
        GameObject lobby, badge; string status = "";
        /// <summary>The lobby asked for a fresh public-town query (a join just checked the list, or failed).</summary>
        bool publicListStale;
        /// <summary>A query the join button already ran, so the list can show those counts without asking again.</summary>
        PublicQuery freshPublic;
        /// <summary>Play Together's Cancel / Back: the visit or opening under way stops at its next step (a town it reached
        /// meanwhile is left again), without a problem being reported.</summary>
        bool cancelAttempt;
        static Mutex profileLock;

        /// <summary>One pass of the public-town browser.</summary>
        sealed class PublicQuery
        {
            public List<ISessionInfo> towns;
            public bool more;
        }

        static int Room(bool isPublic) => Mathf.Clamp(isPublic ? PublicCapacity : PrivateCapacity, 2, CapacityCeiling);

        static SidOnline Ensure()
        {
            if (!I) { I = new GameObject("Sidney Online").AddComponent<SidOnline>(); DontDestroyOnLoad(I.gameObject); }
            return I;
        }

        void Awake() { Application.wantsToQuit += WantsToQuit; }
        void OnDestroy() { Application.wantsToQuit -= WantsToQuit; if (I == this) I = null; }

        public static void Log(string line) => Debug.Log("SidOnline: " + line);

        // ------------------------------------------------------------ command line (testing / quick starts)
        static string Arg(string flag)
        {
            var args = Environment.GetCommandLineArgs();
            int i = Array.FindIndex(args, a => string.Equals(a, flag, StringComparison.OrdinalIgnoreCase));
            return i < 0 ? null : i + 1 < args.Length && !args[i + 1].StartsWith("-") ? args[i + 1] : "";
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (!Environment.GetCommandLineArgs().Any(a => a.StartsWith("-sidneyOnline", StringComparison.OrdinalIgnoreCase))) return;
            Ensure().StartCoroutine(I.AutoStart());
        }

        /// <summary>-sidneyOnlinePublic | -sidneyOnlineHost (a private town) | -sidneyOnlineJoin CODE | -sidneyOnlineHostLan [port] |
        /// -sidneyOnlineJoinLan IP[:port] (tests) | -sidneyOnlineFindLan (the first same-network town heard), with
        /// -sidneyOnlineName NAME, -sidneyOnlineCapacity N (both town sizes) and -sidneyOnlinePool NAME (public matchmaking
        /// among these copies only): skip the lobby once the title screen is up.</summary>
        IEnumerator AutoStart()
        {
            while (!SidGame.I) yield return null;
            yield return new WaitForSecondsRealtime(1.5f);
            var name = Arg("-sidneyOnlineName");
            if (!string.IsNullOrEmpty(name)) SidSave.Settings.playerName = name;
            string v;
            if (int.TryParse(Arg("-sidneyOnlineCapacity"), out var size)) PrivateCapacity = PublicCapacity = size;
            if (!string.IsNullOrEmpty(v = Arg("-sidneyOnlineJoin"))) JoinRelay(v);
            else if (Arg("-sidneyOnlinePublic") != null) PlayPublic();
            else if (Arg("-sidneyOnlineHost") != null) HostRelay();
            else if ((v = Arg("-sidneyOnlineHostLan")) != null) HostDirect(ushort.TryParse(v, out var port) ? port : DefaultPort);
            else if (!string.IsNullOrEmpty(v = Arg("-sidneyOnlineJoinLan"))) JoinDirect(v);
            else if (Arg("-sidneyOnlineFindLan") != null) yield return FindLan();
        }

        /// <summary>-sidneyOnlineFindLan: join the first same-network town that announces itself within 30 s, the way a
        /// player clicks it in the lobby.</summary>
        IEnumerator FindLan()
        {
            Say("Looking for towns on your network…");
            float until = Time.unscaledTime + 30;
            SidLanBeacon.Town? found = null;
            while (found == null && Time.unscaledTime < until)
            {
                SidLanBeacon.Listen();
                var towns = SidLanBeacon.Towns;
                if (towns.Count > 0) found = towns[0]; else yield return new WaitForSecondsRealtime(0.25f);
            }
            SidLanBeacon.StopListening();
            if (found == null) { Say("No town answered on your network.", Problem.Offline); yield break; }
            Log("heard same-network town " + found.Value.name + " at " + found.Value.address);
            JoinDirect(found.Value.address.ToString(), found.Value.name);
        }

        // ------------------------------------------------------------ lobby
        /// <summary>Public towns (Unity session query), kept up to date while Play Together is open (every 5 s, or at once
        /// after a refresh or a failed visit): the result goes to <see cref="OpenTowns"/>, which the screen draws.  Full
        /// towns stay listed (the count says why Visit is off); closed and password towns are left out, players can't
        /// do anything with them.</summary>
        IEnumerator ListPublic(GameObject root)
        {
            openTowns = new List<OpenTown>(); townsKnown = false; townsProblem = null; townsLoading = false; townsVersion++;
            if (!RelayAvailable) { townsKnown = true; townsVersion++; yield break; }     // nothing to list: the empty state
            string faultShown = null;
            float next = 0, lastAsked = -10;
            while (root)
            {
                while (root && busy) yield return null;
                if (!root) yield break;
                if (!publicListStale && freshPublic == null && Time.unscaledTime < next) { yield return null; continue; }
                // Lobby limits how often the list may be asked for: a refresh straight after a query waits a moment
                while (root && freshPublic == null && Time.unscaledTime < lastAsked + 1.5f) yield return null;
                if (!root) yield break;
                publicListStale = false;
                Task<PublicQuery> task = null;
                PublicQuery result = null;
                townsLoading = true;
                if (freshPublic != null) { result = freshPublic; freshPublic = null; }
                else
                {
                    lastAsked = Time.unscaledTime;
                    task = QueryPublicTowns();
                    while (root && !task.IsCompleted) yield return null;
                    if (!root) { townsLoading = false; _ = Observe(task); yield break; }
                    if (task.IsFaulted) result = null; else result = task.Result;
                }
                townsLoading = false;
                float wait = 5f;
                if (result == null)
                {
                    var fault = task != null && task.IsFaulted ? task.Exception.GetBaseException() : new Exception("The town list didn't come back.");
                    var why = Explain(fault, null, null, out var message);
                    if (why == Problem.Busy) wait = 15f;
                    var line = "Couldn't refresh the town list. " + message;
                    if (line != faultShown) { faultShown = line; Log(line); }
                    townsProblem = message;
                }
                else
                {
                    faultShown = null; townsProblem = null; townsKnown = true;
                    openTowns = (result.towns ?? new List<ISessionInfo>()).Where(t => Joinable(t) || IsFull(t)).Select(ToOpenTown).ToList();
                }
                townsVersion++;
                next = Time.unscaledTime + wait;
            }
            townsLoading = false;
        }

        /// <summary>A friend's Join, the end of the tutorial, a lost town and the tests: Play Together, straight to the list
        /// of towns.  The game is online only: there is no solo play.</summary>
        public static void ShowPlay() => ShowLobby(false);
        /// <summary>The title's Play Together button: the same window, opening on its "How Play Together Works" page
        /// until the player chooses Never Show Again.</summary>
        public static void ShowPlayFromTitle() => ShowLobby(true);

        /// <summary>The title's Single Player: open a private town straight away, one only people with its code can join.
        /// The loading screen covers the connection attempt. ShowProblem handles connection and access failures.</summary>
        public static void PlayPrivate()
        {
            Ensure();
            if (InSession) { SidHUD.I?.Toast("Leave this online session first (Esc, Exit Game, Back to Title).", SidUI.Coral, 4); return; }
            if (I.busy) return;                                  // already opening one: a second click does nothing
            if (!RelayAvailable)
            {
                const string noRelay = "Online towns need this build linked to a Unity Cloud project with Relay enabled.";
                I.Say(noRelay, Problem.Offline);
                I.ShowProblem(noRelay, Problem.Offline);
                return;
            }
            I.HostRelay(personal: true);
        }

        /// <summary>A query that outlives the lobby must not surface as an unobserved task error.</summary>
        static async Task Observe(Task task) { try { await task; } catch (Exception e) { Log("public list stopped: " + e.Message); } }

        async Task<PublicQuery> QueryPublicTowns()
        {
            await SignIn();
            var query = new QuerySessionsOptions { Count = 20 };
            query.FilterOptions.Add(new FilterOption(FilterField.StringIndex1, Protocol, FilterOperation.Equal));
            query.FilterOptions.Add(new FilterOption(FilterField.StringIndex2, RoutePublic, FilterOperation.Equal));
            query.FilterOptions.Add(new FilterOption(FilterField.StringIndex3, Pool, FilterOperation.Equal));
            // Include full towns on the same page. Two consecutive queries hit Lobby's rate limit.
            query.FilterOptions.Add(new FilterOption(FilterField.AvailableSlots, "0", FilterOperation.GreaterOrEqual));
            query.SortOptions.Add(new SortOption(SortOrder.Descending, SortField.AvailableSlots));
            var found = await MultiplayerService.Instance.QuerySessionsAsync(query);
            var sessions = found.Sessions ?? new List<ISessionInfo>();
            var towns = sessions.Where(ListedPublic).OrderBy(s => !Joinable(s)).ThenByDescending(OpenSeats)
                .ThenBy(s => s.Name ?? "", StringComparer.OrdinalIgnoreCase).ThenBy(s => s.Id, StringComparer.Ordinal).ToList();
            Log("public towns listed: " + towns.Count + " (with room: " + towns.Count(Joinable) + ")");
            return new PublicQuery { towns = towns, more = sessions.Count >= query.Count && !string.IsNullOrEmpty(found.ContinuationToken) };
        }

        static bool ListedPublic(ISessionInfo s)
        {
            if (s == null || string.IsNullOrEmpty(s.Id)) return false;
            if (s.Properties == null) return true;          // the query already filtered on the public indexes
            if (s.Properties.TryGetValue("proto", out var proto) && proto.Value != Protocol) return false;
            if (s.Properties.TryGetValue("access", out var access) && access.Value != RoutePublic) return false;
            if (s.Properties.TryGetValue("pool", out var pool) && pool.Value != Pool) return false;
            return true;
        }

        static int OpenSeats(ISessionInfo s)
        {
            int max = Mathf.Max(0, s.MaxPlayers);
            return Mathf.Clamp(s.AvailableSlots, 0, max > 0 ? max : Mathf.Max(0, s.AvailableSlots));
        }

        /// <summary>A listed town can be joined right now: room left, not locked, and no password (those use the code).</summary>
        static bool Joinable(ISessionInfo s) => s.MaxPlayers > 0 && OpenSeats(s) > 0 && !s.IsLocked && !s.HasPassword;

        static void Occupancy(ISessionInfo s, out int here, out int open, out int max)
        {
            max = Mathf.Max(0, s.MaxPlayers);
            open = OpenSeats(s);
            here = max > 0 ? max - open : 0;
        }

        static string PublicSignature(ISessionInfo s)
        {
            Occupancy(s, out _, out var open, out var max);
            return s.Id + "/" + s.Name + "/" + open + "/" + max + "/" + (s.IsLocked ? 1 : 0) + "/" + (s.HasPassword ? 1 : 0);
        }

        /// <summary>Last four letters or digits of the session id, so two towns with the same host name stay distinct.</summary>
        static string TownTag(string id)
        {
            var chars = new string((id ?? "").Where(char.IsLetterOrDigit).ToArray());
            if (chars.Length == 0) return "----";
            return (chars.Length <= 4 ? chars : chars.Substring(chars.Length - 4)).ToUpperInvariant();
        }

        static string TownTitle(ISessionInfo s)
        {
            var name = (s.Name ?? "").Trim().Replace("\r", " ").Replace("\n", " ");
            if (name.Length == 0) name = "Public Sidney";
            return name + "  ·  " + TownTag(s.Id);
        }

        /// <summary>Quick match, used by -sidneyOnlinePublic and the Harbour Office test: a public town with room (the
        /// busiest one first), or a new one. The lobby lists towns and joins the one the player clicks.</summary>
        public static void FindPublicTown()
        {
            Ensure();
            if (PlayTogetherClosed("quick match")) return;
            if (InSession) { SidHUD.I?.Toast("Leave this online session first (Esc, Exit Game, Back to Title).", SidUI.Coral, 4); return; }
            I.PlayPublic();
        }

        /// <summary>Join a friend's online town by its session code (the Join button in the friends list).</summary>
        public static void JoinByCode(string code)
        {
            Ensure();
            if (PlayTogetherClosed("join a friend")) return;
            if (InSession) { SidHUD.I?.Toast("Leave this online session first (Esc, Exit Game, Back to Title).", SidUI.Coral, 4); return; }
            SidHUD.I?.Toast("Joining your friend's town...", SidUI.Sea, 3);
            I.JoinRelay(code);
        }

        /// <summary>Accept a friend's town invitation (SidInvites has checked it): join their town by the code it carries,
        /// nothing typed. The invitation identifies the friend who sent it.</summary>
        public static void JoinInvite(string code, string friendUid, string friendName)
        {
            Ensure();
            if (PlayTogetherClosed("an invitation")) return;
            if (InSession) { SidHUD.I?.Toast("Leave this online session first (Esc, Exit Game, Back to Title).", SidUI.Coral, 4); return; }
            var name = string.IsNullOrEmpty(friendName) ? "your friend" : friendName;
            if (!I.lobby) SidHUD.I?.Toast("Joining " + name + "'s town…", SidUI.Sea, 3);
            I.JoinRelay(code, name);
        }

        /// <summary>A note for Play Together (one of its toasts) or, when it isn't open, a toast in town: an invitation
        /// being checked, or why it can't be used.</summary>
        internal static void Report(string message, Problem why)
        {
            Ensure();
            I.Say(message, why);
            if (I.lobby) Notify(message, why);
            else SidHUD.I?.Toast(message, why != Problem.None ? SidUI.Coral : SidUI.Sea, why != Problem.None ? 6 : 3);
        }

        /// <summary>The title shows no notifications, so a problem there (a failed Single Player, say) is told by Play Together
        /// instead; in a town it is a toast.</summary>
        void ShowProblem(string message, Problem why)
        {
            if (lobby) { Notify(message, why); return; }
            if (SidGame.I && SidGame.I.Mode == SidGame.GameMode.Menu)
            {
                // (while Play Together is closed its window never opens: the title says it in a small window of its own)
                if (!PlayTogetherAvailable) TitleNote(message);
                else { ShowLobby(false); Notify(message, why); }
            }
            else SidHUD.I?.Toast(message, SidUI.Coral, 6);
        }

        /// <summary>SH-088: a problem told on the title while Play Together is closed (a Single Player town that could not
        /// open, or one that was lost): a plain window with the message and OK, where Play Together's toast used to say it.</summary>
        static void TitleNote(string message)
        {
            if (string.IsNullOrEmpty(message)) return;
            const string name = "Your town";
            if (SidUI.RootRT == null || SidUI.RootRT.Find("Modal " + name)) return;         // (one at a time)
            GameObject root = null;
            var body = SidUI.Modal(name, out root, 760, 380, null, SidWindows.CloseTop);
            SidWindows.Track(root);
            var col = SidUI.VStack(body, 16, 0, TextAnchor.MiddleCenter); col.Fill();
            SidUI.Label(col, message, 23, SidUI.Body, SidUI.Ink, TextAnchor.MiddleCenter, "Town note").rectTransform.Size(0, 150);
            SidUI.Button(col, "OK", SidWindows.CloseTop, SidUI.Style.Primary, 23, 220, 62);
        }

        void CloseLobby()
        {
            if (!lobby) return;
            if (SidWindows.IsTracked(lobby)) SidWindows.CloseTop(); else Destroy(lobby);
            lobby = null; freshPublic = null;
        }

        /// <summary>Progress and problems of the last attempt (<see cref="Status"/>, <see cref="LastProblem"/>, the log).</summary>
        void Say(string s, Problem why = Problem.None)
        {
            status = s; problem = why; Log(s);
        }

        /// <summary>Stop at the next step if Play Together's Cancel / Back was pressed (see <see cref="cancelAttempt"/>).</summary>
        void StopIfCancelled() { if (cancelAttempt) throw new OperationCanceledException("cancelled from Play Together"); }

        // ------------------------------------------------------------ network manager
        /// <summary>The Netcode manager is made on first use (no scene changes): host-authoritative, scene management
        /// off (everyone already has the town loaded), the player prefab from Resources.  <paramref name="route"/> is
        /// how this machine is about to arrive (sent to the host with the protocol).</summary>
        void Prepare(string route, string ticket = "")
        {
            if (!net)
            {
                var prefab = Resources.Load<GameObject>("Online/SidNetPlayer");
                if (!prefab) throw new Exception("Resources/Online/SidNetPlayer is missing (menu Sidney Harbor/Online/Create network player prefab).");
                var go = new GameObject("Sidney Netcode");
                go.SetActive(false);                       // configured before NetworkManager wakes up (a root object: it
                                                           // refuses to be nested, and keeps itself across scene loads)
                transport = go.AddComponent<UnityTransport>();
                transport.ConnectTimeoutMS = 1000; transport.MaxConnectAttempts = 15;    // a wrong address fails in ~15 s
                transport.DisconnectTimeoutMS = 10000;                                    // a vanished peer is noticed in 10 s
                // the host's send/receive queues hold every connection's packets for a frame: room for a full town
                transport.MaxPacketQueueSize = Mathf.Max(transport.MaxPacketQueueSize, CapacityCeiling * 16);
                net = go.AddComponent<NetworkManager>();
                net.NetworkConfig = new NetworkConfig
                {
                    NetworkTransport = transport, PlayerPrefab = prefab, TickRate = 30,
                    ConnectionApproval = true, EnableSceneManagement = false, ClientConnectionBufferTimeout = 15,
                };
                go.SetActive(true);
                if (!net.NetworkConfig.Prefabs.Contains(prefab)) net.AddNetworkPrefab(prefab);
                net.ConnectionApprovalCallback = Approve;
                net.OnClientConnectedCallback += ClientConnected;
                net.OnClientDisconnectCallback += id => verified.Remove(id);
                net.OnClientStopped += _ => Ended(net.DisconnectReason);
                net.OnTransportFailure += () => Log("transport failure");
            }
            net.NetworkConfig.ConnectionData = Encoding.UTF8.GetBytes(Protocol + "|" + route + "|" + (ticket ?? "") + "|" + (SidLiveLink.SessionId ?? "") + "|" + NpcPlan);
        }

        /// <summary>A Harbour Office join ticket for the next knock ("" without the admin link: automated runs, offline).
        /// Throws with the reason when the account may not join (a ban, a timeout, maintenance).</summary>
        Task<string> Ticket()
        {
            var tcs = new TaskCompletionSource<string>();
            StartCoroutine(SidLiveLink.JoinTicket((t, why) => { if (why != null) tcs.TrySetException(new Exception(why)); else tcs.TrySetResult(t ?? ""); }));
            return tcs.Task;
        }

        /// <summary>Banned, timed out or closed for maintenance: say so instead of opening the door.</summary>
        bool Refused()
        {
            var why = SidModeration.PlayRefusal();
            if (why == null) return false;
            Say(why.Replace("\n", " "), Problem.Other);
            ShowProblem(why.Replace("\n", " "), Problem.Other);
            return true;
        }

        /// <summary>Netcode needs a moment to finish shutting down after a failed attempt before it can start again.</summary>
        async Task Settle()
        {
            for (int i = 0; i < 100 && net && (net.ShutdownInProgress || net.IsListening); i++) await Task.Delay(50);
        }

        /// <summary>The NPC placeholder plan of this build (SidHousing.NpcSignature; "" without housing data).</summary>
        static string NpcPlan => SidHousing.I ? SidHousing.I.NpcSignature ?? "" : "";

        /// <summary>Host: let a player in only with the same protocol, while there's room, and (in a private town) only
        /// if they came with the code: the session search already hides private towns, this is the second lock.</summary>
        void Approve(NetworkManager.ConnectionApprovalRequest req, NetworkManager.ConnectionApprovalResponse res)
        {
            bool self = req.ClientNetworkId == NetworkManager.ServerClientId;
            string payload = req.Payload != null ? Encoding.UTF8.GetString(req.Payload) : "";
            var parts = payload.Split('|');
            string version = parts[0], route = parts.Length > 1 ? parts[1] : "", ticket = parts.Length > 2 ? parts[2] : "", sid = parts.Length > 3 ? parts[3] : "";
            string npcPlan = parts.Length > 4 ? parts[4] : "";
            res.CreatePlayerObject = true;
            // SH-088: while Play Together is closed a town is its owner's alone, whatever way a visitor found
            if (!self && !PlayTogetherAvailable) { res.Approved = false; res.Reason = PlayTogetherClosedNote; }
            else if (!self && version != Protocol) { res.Approved = false; res.Reason = "That town runs a different version of Sidney Harbour (" + version + " vs " + Protocol + "). Update both games."; }
            // every screen must show the same NPC house on the same lot: a player whose plot data plans them differently
            // (another build of the town) is told to update, like another protocol
            else if (!self && npcPlan != NpcPlan) { res.Approved = false; res.Reason = "That town runs a different version of Sidney Harbour (its neighbours' houses differ from yours: " + npcPlan + " vs " + NpcPlan + "). Update both games."; }
            else if (!self && route == RoutePublic && access != Access.Public) { res.Approved = false; res.Reason = "That town is private: only people with its code can join."; }
            else if (!self && net.ConnectedClientsIds.Count >= capacity) { res.Approved = false; res.Reason = "That town is full (" + capacity + " of " + capacity + " players)."; }
            // every player needs a lot of their own (the town has far more than CapacityCeiling, but never let it run out)
            else if (!self && SidHousing.I && net.ConnectedClientsIds.Count >= SidHousing.I.OnlinePlotCount) { res.Approved = false; res.Reason = "That town is full: every lot has a player's house."; }
            else if (!self && SidLiveLink.Running)
            {
                // a signed-in host checks who is knocking with the Harbour Office: the ticket names the account and its
                // session, the database only issues it to accounts that may play, and it works once
                if (string.IsNullOrEmpty(ticket) && string.IsNullOrEmpty(sid)) { res.Approved = false; res.Reason = "Sign in to your Sidney Harbour account to join this town."; }
                else { res.Pending = true; StartCoroutine(VerifyVisitor(req.ClientNetworkId, ticket, sid, res)); return; }
            }
            else res.Approved = true;
            Log("approval for client " + req.ClientNetworkId + " (" + (route.Length > 0 ? route : "?") + "): " + (res.Approved ? "ok" : res.Reason));
        }

        IEnumerator VerifyVisitor(ulong client, string ticket, string claimedSid, NetworkManager.ConnectionApprovalResponse res)
        {
            string who = null, sid = null, why = "That join ticket isn't valid any more. Try joining again.";
            if (!string.IsNullOrEmpty(ticket)) yield return SidLiveLink.VerifyTicket(ticket, (u, s, w) => { who = u; sid = s; why = w; });
            // after a host change everyone reconnects with the ticket they first came with (used up by then): a player
            // whose live session says it is in this very town is let back in
            if (why != null && why != "offline" && !string.IsNullOrEmpty(claimedSid) && !string.IsNullOrEmpty(code))
            {
                string member = null, problem = null;
                yield return SidLiveLink.VerifyMember(claimedSid, code, (u, w) => { member = u; problem = w; });
                if (member != null) { who = member; sid = claimedSid; why = null; }
                else if (problem == "offline") why = "offline";
            }
            if (why == "offline") { res.Approved = true; Log("approval for client " + client + ": ok (the Harbour Office couldn't be reached, so unverified)"); }
            else if (why != null) { res.Approved = false; res.Reason = why; Log("approval for client " + client + ": " + why); }
            else { res.Approved = true; verified[client] = (who, sid); Log("approval for client " + client + ": ok (account " + who + ")"); }
            res.Pending = false;
        }

        /// <summary>Host: every 15 s, drop visitors whose session a moderator has ended, or whose game claims another
        /// account than the one their ticket proved.</summary>
        void CheckVisitors()
        {
            if (!net || !net.IsServer || verified.Count == 0 || Time.unscaledTime < nextRevokeCheck) return;
            nextRevokeCheck = Time.unscaledTime + 15;
            foreach (var kv in verified.ToList())
            {
                ulong client = kv.Key; var (who, sid) = kv.Value;
                var p = SidNetPlayer.All.FirstOrDefault(x => x && x.IsSpawned && x.OwnerClientId == client);
                if (p && !string.IsNullOrEmpty(p.AccountId) && p.AccountId != who) { Remove(client, "Your game reported a different account than it signed in with."); continue; }
                StartCoroutine(SidLiveLink.SessionRevokedCheck(sid, revoked => { if (revoked && verified.ContainsKey(client)) Remove(client, "A moderator removed you from this town."); }));
            }
        }
        void Remove(ulong client, string reason)
        {
            verified.Remove(client);
            if (net && net.IsServer && net.ConnectedClientsIds.Contains(client)) { Log("removing client " + client + ": " + reason); net.DisconnectClient(client, reason); }
        }

        void ClientConnected(ulong id)
        {
            Log("client " + id + " connected (local " + net.LocalClientId + ", " + net.ConnectedClientsIds.Count + " in session)");
            if (net.IsServer && id != net.LocalClientId && SidNetPlayer.Local) SidNetPlayer.Local.SendWeather();
        }

        /// <summary>Netcode stopped on this machine (we left, the host left, or the connection dropped).  In a Relay town
        /// that only means the host went away: the town carries on with another host (host migration) unless
        /// <paramref name="final"/> or the reason is one of the host's own (a moderator, a full town, another version).</summary>
        void Ended(string reason) => Ended(reason, false);
        void Ended(string reason, bool final)
        {
            if (kind == Link.None) return;                 // we left on purpose: Leave already tidied up
            // our own reasons (a full town, another version) read well; Netcode's generic ones ("[Disconnect Event]...") don't
            bool plain = !string.IsNullOrEmpty(reason) && !reason.StartsWith("[");
            // the host going away ("Disconnected due to host shutting down", a dropped transport) isn't the end of a Relay
            // town: another player takes it over.  Only the host's own refusals (a moderator, full, version...) are final.
            bool hostGone = !plain || reason.IndexOf("host shutting down", StringComparison.OrdinalIgnoreCase) >= 0;
            if (!final && hostGone && session != null && kind == Link.Relay) { BeginMigration(reason ?? "connection lost"); return; }
            bool wasPublic = access == Access.Public;
            var s = session; session = null; kind = Link.None; access = Access.None; code = null; migrating = false;
            if (s != null) _ = LeaveQuietly(s);
            HideBadge();
            Log("session ended: " + reason);
            SidChat.Note(wasPublic ? "The public town closed." : "The online session ended.");
            string why = plain ? reason.TrimEnd('.') : "the connection dropped";
            // the game is online only: without a town there is nothing to carry on in, so back to the title and its Play window
            if (SidGame.I && SidGame.I.Starting) ToTitle("Your time in that town ended: " + why + ".", plain ? Classify(reason) : Problem.Closed);
            else if (plain) Say("Couldn't join. " + char.ToUpperInvariant(reason[0]) + reason.Substring(1), Classify(reason));
            else Say("Couldn't reach that town. It may have just closed.", Problem.Offline);
        }

        static async Task LeaveQuietly(ISession s)
        {
            try { await s.LeaveAsync(); } catch (Exception e) { Log("leave: " + e.Message); }
        }

        /// <summary>The game is online only: a game that has lost its town (the session ended, or a join after leaving
        /// one failed) saves and goes back to the title, where the Play window says why and lists the towns again.
        /// <paramref name="why"/> colours the message (None: a plain note).</summary>
        internal static void ToTitle(string message, Problem why)
        {
            Ensure();
            if (I.toTitle) return;
            I.toTitle = true;
            I.StartCoroutine(I.ToTitleRoutine(message, why));
        }
        bool toTitle;

        IEnumerator ToTitleRoutine(string message, Problem why)
        {
            var g = SidGame.I;
            // a game still fading in finishes first; a minigame or conversation ends first too (at most a minute)
            while (g && g.Starting && !g.Started) yield return null;
            float until = Time.unscaledTime + 60;
            while (g && g.Started && Time.unscaledTime < until && !InSession
                   && !(g.Mode == SidGame.GameMode.Play || g.Mode == SidGame.GameMode.Paused || g.Mode == SidGame.GameMode.Window || g.Mode == SidGame.GameMode.Phone))
                yield return null;
            toTitle = false;
            if (InSession || Busy) yield break;            // back in a town meanwhile (an invitation, a quick rejoin)
            if (g && g.Started)
            {
                if (g.Mode == SidGame.GameMode.Paused) SidMenu.HidePause();
                while (SidWindows.HasOpen) SidWindows.CloseTop();
                g.QuitToMenu();                            // saves on the way out
                // a door, a wake-up or a sleep cut short may have left the screen dark
                if (SidHUD.I) SidHUD.I.StartCoroutine(SidHUD.I.Fade(0, 0.3f));
                yield return null; yield return null;      // the title builds itself first
            }
            if (!PlayTogetherAvailable)
            {
                // SH-088: no list of towns to choose from: the title says what happened, and Single Player opens the town again
                Say(message + " Choose Single Player to open your town again.", why);
                TitleNote(message + " Choose Single Player to open your town again.");
                yield break;
            }
            ShowLobby(false);
            Say(message + " Choose a town to keep playing.", why);
            Notify(message + " Choose a town to keep playing.", why);
        }

        /// <summary>Leave the session; your save carries on.  The game is online only, so players leave through Back to
        /// title (or just before joining another town, SidInvites); automated runs also call this directly.</summary>
        public static void Leave()
        {
            if (!I || I.kind == Link.None) return;
            var me = I; var s = me.session;
            me.personalTown = false;
            me.session = null; me.kind = Link.None; me.access = Access.None; me.code = null;
            me.HideBadge();
            Log("leaving the session");
            SidChat.Note("You left the online session.");
            if (s != null) _ = LeaveQuietly(s);              // Multiplayer Services shuts Netcode down itself
            else if (me.net && me.net.IsListening) me.net.Shutdown();
            SidHUD.I?.Toast("You left the online session.", SidUI.Sea, 3);
        }

        /// <summary>Closing the game while in a Relay town: leave the session properly first (at most 3 s), so the town
        /// passes to another player at once instead of waiting for Lobby to notice this game is gone.</summary>
        bool WantsToQuit()
        {
            if (quitReady || session == null || kind != Link.Relay) return true;
            StartCoroutine(LeaveThenQuit());
            return false;
        }
        bool quitReady;
        IEnumerator LeaveThenQuit()
        {
            var s = session;
            session = null; kind = Link.None; access = Access.None; code = null;
            var leaving = LeaveQuietly(s);
            float until = Time.unscaledTime + 3;
            while (!leaving.IsCompleted && Time.unscaledTime < until) yield return null;
            quitReady = true;
            if (net && net.IsListening) net.Shutdown();
            Application.Quit();
        }

        void OnApplicationQuit()
        {
            if (kind == Link.None) return;
            kind = Link.None;
            if (session != null) _ = LeaveQuietly(session);
            if (net && net.IsListening) net.Shutdown();
        }

        // ------------------------------------------------------------ Relay sessions (Unity Multiplayer Services)
        Task signIn;

        // Opening the lobby starts a query. A player can press Create or Join before its sign-in finishes.
        Task SignIn()
        {
            if (signIn == null || signIn.IsCompleted) signIn = SignInToServices();
            return signIn;
        }

        async Task SignInToServices()
        {
            if (!RelayAvailable) throw new Exception("this build isn't linked to a Unity Cloud project yet (see Docs/ONLINE.md)");
            if (UnityServices.State != ServicesInitializationState.Initialized)
            {
                var options = new InitializationOptions();
                options.SetProfile(Profile());
                await UnityServices.InitializeAsync(options);
            }
            if (!AuthenticationService.Instance.IsSignedIn) await AuthenticationService.Instance.SignInAnonymouslyAsync();
            Log("signed in as " + AuthenticationService.Instance.PlayerId);
        }

        /// <summary>Every copy of the game running on one computer needs its own anonymous player (a session refuses the
        /// same player twice): the first copy is profile 0, a second copy 1, and so on.</summary>
        static string Profile()
        {
            var forced = Arg("-sidneyOnlineProfile");
            if (!string.IsNullOrEmpty(forced)) return new string(forced.Where(char.IsLetterOrDigit).Take(30).ToArray());
            for (int i = 0; i < 8; i++)
            {
                var m = new Mutex(false, "SidneyHarbourOnlineProfile" + i);
                bool mine;
                try { mine = m.WaitOne(0); } catch (AbandonedMutexException) { mine = true; }
                if (mine) { profileLock = m; return "sidney" + i; }
                m.Dispose();
            }
            return "sidney" + Guid.NewGuid().ToString("N").Substring(0, 8);
        }

        /// <summary>Searchable session properties: the protocol (string index 1), public or private (2) and the
        /// matchmaking pool (3).  A private session can't be found by a search at all; the tag is one more lock.</summary>
        static Dictionary<string, SessionProperty> Tags(bool isPublic) => new Dictionary<string, SessionProperty>
        {
            ["proto"] = new SessionProperty(Protocol, VisibilityPropertyOptions.Public, PropertyIndex.String1),
            ["access"] = new SessionProperty(isPublic ? RoutePublic : "private", VisibilityPropertyOptions.Public, PropertyIndex.String2),
            ["pool"] = new SessionProperty(Pool, VisibilityPropertyOptions.Public, PropertyIndex.String3),
        };
        /// <summary>Public towns are matched within a pool: "town" for everyone, or -sidneyOnlinePool NAME so automated
        /// tests only find each other.</summary>
        static string Pool { get { var p = Arg("-sidneyOnlinePool"); return string.IsNullOrEmpty(p) ? "town" : p; } }

        SessionOptions Options(bool isPublic)
        {
            var name = (SidSave.Settings.playerName ?? "Sidney").Trim();
            capacity = Room(isPublic); access = isPublic ? Access.Public : Access.Private;     // before the host approves itself
            return new SessionOptions
            {
                MaxPlayers = capacity, IsPrivate = !isPublic, SessionProperties = Tags(isPublic),
                Name = (name.Length > 0 ? name : "Sidney") + (isPublic ? "'s public Sidney" : "'s Sidney"),
            }.WithRelayNetwork().WithHostMigration(new MigrationData());
        }

        // ------------------------------------------------------------ host migration
        // A Relay town lives as long as anyone is in it: when its host leaves (or their game drops), Multiplayer Services
        // makes another player the host, that game restarts the network as host with a new Relay allocation, and
        // everyone else's game reconnects to it.  Players aren't told who hosts.  The town's clock and weather already
        // follow the host on every machine, so the new host simply carries on with its own; car seats start empty again.
        // Returning players are let back in with their live Harbour Office session (their join ticket is used up).
        bool migrating; float migrateUntil, migratedAt = -100;
        /// <summary>The town is passing to a new host right now.</summary>
        public static bool Migrating => I && I.migrating;
        /// <summary>Just after a host change everyone respawns: no "has come to visit" for players who never left.</summary>
        public static bool QuietArrivals => I && (I.migrating || Time.unscaledTime - I.migratedAt < 20);

        /// <summary>What the last host leaves for the next one (uploaded to the session every few seconds): the town's day
        /// and time, which every machine follows anyway; it keeps the clock steady if the new host's had drifted.</summary>
        sealed class MigrationData : IMigrationDataHandler
        {
            public byte[] Generate()
            {
                var s = SidSave.State;
                return Encoding.UTF8.GetBytes(s == null ? "" : s.day.ToString(CultureInfo.InvariantCulture) + "|" + s.minutes.ToString(CultureInfo.InvariantCulture));
            }
            public void Apply(byte[] data)
            {
                var parts = Encoding.UTF8.GetString(data ?? new byte[0]).Split('|');
                if (parts.Length == 2 && int.TryParse(parts[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out var day) && float.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out var minutes))
                    pendingClock = (day, minutes);
            }
        }
        static (int day, float minutes)? pendingClock;
        /// <summary>Joining with host migration too: only a game that joined with it can take the town over.</summary>
        static JoinSessionOptions JoinOptions() => new JoinSessionOptions().WithHostMigration(new MigrationData());

        void BeginMigration(string why)
        {
            if (migrating) return;
            // a host that left properly hands over within seconds; one whose game crashed is noticed by Lobby later
            // (measured: 135 s), so wait well past that before giving the town up
            migrating = true; migrateUntil = Time.unscaledTime + 240;
            Log("the town is passing to another host (" + why + ")");
            if (SidGame.I && SidGame.I.Started) SidHUD.I?.Toast("Reconnecting to the town…", SidUI.Sea, 4);
        }

        void MigrationTick()
        {
            if (pendingClock.HasValue && SidSave.State != null && SidGame.I && SidGame.I.Started)
            {
                var (day, minutes) = pendingClock.Value; pendingClock = null;
                if (day >= SidSave.State.day) { SidSave.State.day = day; SidSave.State.minutes = minutes; }
            }
            if (!migrating) return;
            if (net && net.IsListening && (net.IsServer || net.IsConnectedClient))
            {
                migrating = false; migratedAt = Time.unscaledTime; hosting = net.IsServer; verified.Clear();
                Log("the town carried on" + (hosting ? " with this game as its host" : "") + " (code " + code + ")");
                if (hosting && SidNetPlayer.Local) SidNetPlayer.Local.SendWeather();
            }
            else if (Time.unscaledTime > migrateUntil) { migrating = false; Ended("the town closed", true); }
        }

        /// <summary>Play private: open a town of our own that only people with its code can join.</summary>
        async void HostRelay(bool personal = false)
        {
            if (!personal && PlayTogetherClosed("open a private town")) return;      // (Single Player's own town is not Play Together)
            if (busy || InSession || Refused()) return;
            personalTown = personal;
            busy = true;
            SidTitleScreen.Current?.Refresh();
            try
            {
                Progress("Signing in to Unity Gaming Services…");
                await SignIn();
                Prepare(RouteCode);
                Progress("Opening your private town…");
                var s = await MultiplayerService.Instance.CreateSessionAsync(Options(false));
                Attach(s);
                Began(true);
            }
            catch (Exception e) { Failed("Couldn't open a private town", e, null); }
            finally { busy = false; SidTitleScreen.Current?.Refresh(); }
        }

        /// <summary>Lobby status line; on the title (no lobby) the hint under the play buttons follows via Refresh.</summary>
        void Progress(string s)
        {
            Say(s);
            if (!lobby) SidTitleScreen.Current?.Refresh();
        }

        /// <summary>Open a new public town without joining one that already has room. It shows up in other players' lists.</summary>
        async void HostPublic()
        {
            if (PlayTogetherClosed("open your town")) return;
            if (InSession) { SidHUD.I?.Toast("Leave this online session first (Esc, Exit Game, Back to Title).", SidUI.Coral, 4); return; }
            if (busy || Refused()) return;
            if (!RelayAvailable) { const string no = "Online towns need this build linked to a Unity Cloud project with Relay enabled."; Say(no, Problem.Offline); ShowProblem(no, Problem.Offline); return; }
            busy = true; cancelAttempt = false; heading = null;
            try
            {
                Say("Signing in to Unity Gaming Services…");
                await SignIn();
                StopIfCancelled();
                Prepare(RoutePublic);
                Say("Starting a new public town for you…");
                await Settle();
                StopIfCancelled();
                var s = await MultiplayerService.Instance.CreateSessionAsync(Options(true));
                if (cancelAttempt) { await LeaveQuietly(s); StopIfCancelled(); }      // opened just as Back was pressed: close it again
                Attach(s);
                Began(true);
            }
            catch (Exception e) when (cancelAttempt) { access = Access.None; Say(""); Log("opening a town cancelled (" + e.Message + ")"); }
            catch (Exception e) { Failed("Couldn't open a public town", e, null); }
            finally { busy = false; cancelAttempt = false; }
        }

        /// <summary>Join the town this row was showing. The list is checked again first, and a town that filled or closed
        /// since the row was drawn is refused as that — never swapped for a different town.</summary>
        async void JoinListed(string id, string title)
        {
            if (PlayTogetherClosed("visit a town")) return;
            if (InSession) { SidHUD.I?.Toast("Leave this online session first (Esc, Exit Game, Back to Title).", SidUI.Coral, 4); return; }
            if (busy || Refused()) return;
            if (string.IsNullOrEmpty(id)) return;
            if (!RelayAvailable) { const string no = "Online towns need this build linked to a Unity Cloud project with Relay enabled."; Say(no, Problem.Offline); ShowProblem(no, Problem.Offline); return; }
            busy = true; cancelAttempt = false; heading = title;
            PublicQuery seen = null;
            bool useSnapshot = false;
            try
            {
                Say("Signing in to Unity Gaming Services…");
                await SignIn();
                StopIfCancelled();
                Say("Checking " + title + "…");
                // the row can be a few seconds old: if this town is still on the list and now full, closed, or
                // passworded, stop here. If the page no longer includes it, still knock — a full page only keeps the
                // towns with the most room, so absence is not proof it closed.
                try { seen = await QueryPublicTowns(); }
                catch (Exception e) { Log("list check: " + e.Message); }
                StopIfCancelled();
                var match = seen != null && seen.towns != null ? seen.towns.FirstOrDefault(t => t.Id == id) : null;
                if (match != null && !Joinable(match))
                {
                    useSnapshot = true;
                    Occupancy(match, out var fullHere, out _, out var fullMax);
                    string why = match.IsLocked ? "That town is closed to new players."
                        : match.HasPassword ? "That town isn't open to visitors."
                        : "That town is full (" + fullHere + " of " + fullMax + " players).";
                    throw new Exception(why);
                }
                await Settle();
                Prepare(RoutePublic, await Ticket());
                StopIfCancelled();
                if (match != null)
                {
                    Occupancy(match, out var here, out _, out var max);
                    Say("Joining " + TownTitle(match) + " (" + here + " of " + max + " here)…");
                }
                else Say("Joining " + title + "…");
                var s = await MultiplayerService.Instance.JoinSessionByIdAsync(id, JoinOptions());
                if (cancelAttempt && s != null) { await LeaveQuietly(s); StopIfCancelled(); }     // arrived just as Cancel was pressed: leave again
                if (s == null || s.Id != id || s.IsPrivate || net == null || !net.IsConnectedClient)
                {
                    string why = s != null && s.IsPrivate ? "That town is private: only people with its code can join."
                        : s != null && s.Id != id ? "That was a different town than the one you chose."
                        : net != null ? net.DisconnectReason : "";
                    if (s != null) await LeaveQuietly(s);
                    throw new Exception(string.IsNullOrEmpty(why) ? "That town turned us away." : why);
                }
                Attach(s);
                Began(false);
            }
            catch (Exception e) when (cancelAttempt) { Say(""); Log("visit to " + title + " cancelled (" + e.Message + ")"); }
            catch (Exception e)
            {
                var rootEx = e;
                while (rootEx is AggregateException a && a.InnerException != null) rootEx = a.InnerException;
                if (rootEx is SessionException se && se.Error == SessionError.SessionNotFound)
                    Failed("Couldn't join " + title, new Exception("That town just closed. Choose another one."), null);
                else Failed("Couldn't join " + title, e, null);
            }
            finally { if (useSnapshot && seen != null && !InSession) freshPublic = seen; publicListStale = true; busy = false; cancelAttempt = false; heading = null; }
        }

        /// <summary>Play public: join a public town that has room (the busiest one first, so towns fill up), or open a
        /// new public town when none has.  No code involved; private towns are never candidates. The lobby joins a
        /// chosen row instead (<see cref="JoinListed"/>); this remains the quick match.</summary>
        async void PlayPublic()
        {
            if (PlayTogetherClosed("quick match")) return;
            if (busy || InSession || Refused()) return;
            busy = true;
            try
            {
                Say("Signing in to Unity Gaming Services…");
                await SignIn();
                Prepare(RoutePublic);
                Say("Looking for a public town with room…");
                var s = await FindPublic();
                if (s != null) { Attach(s); Began(false); return; }
                Say("Starting a new public town for you…");
                await Settle();
                s = await MultiplayerService.Instance.CreateSessionAsync(Options(true));
                Attach(s);
                Began(true);
            }
            catch (Exception e) { Failed("Couldn't play public", e, null); }
            finally { busy = false; }
        }

        async Task<ISession> FindPublic()
        {
            var query = new QuerySessionsOptions { Count = 10 };
            query.FilterOptions.Add(new FilterOption(FilterField.StringIndex1, Protocol, FilterOperation.Equal));
            query.FilterOptions.Add(new FilterOption(FilterField.StringIndex2, RoutePublic, FilterOperation.Equal));
            query.FilterOptions.Add(new FilterOption(FilterField.StringIndex3, Pool, FilterOperation.Equal));
            query.FilterOptions.Add(new FilterOption(FilterField.AvailableSlots, "0", FilterOperation.Greater));
            query.SortOptions.Add(new SortOption(SortOrder.Ascending, SortField.AvailableSlots));
            var found = await MultiplayerService.Instance.QuerySessionsAsync(query);
            Log("public towns with room: " + found.Sessions.Count);
            // a town can fill up or close between the search and the knock: try a few (joins are rate limited)
            int tried = 0;
            foreach (var info in found.Sessions.Take(3))
            {
                if (tried++ > 0) await Task.Delay(3000);
                if (!busy) return null;
                Say("Joining a public town (" + (info.MaxPlayers - info.AvailableSlots) + " of " + info.MaxPlayers + " players)…");
                try
                {
                    await Settle();
                    Prepare(RoutePublic, await Ticket());            // a fresh ticket for each town we knock at
                    var s = await MultiplayerService.Instance.JoinSessionByIdAsync(info.Id, JoinOptions());
                    if (net.IsConnectedClient && !s.IsPrivate) return s;
                    Log("public town " + info.Id + " turned us away: " + (s.IsPrivate ? "it is private" : net.DisconnectReason));
                    await LeaveQuietly(s);
                }
                catch (SessionException e) { Log("public town " + info.Id + ": " + e.Error + " " + e.Message); }
            }
            return null;
        }

        /// <summary>Join a town by its code: a private town (Play private), or the town a friend is in.  With
        /// <paramref name="friend"/> the code came in that friend's invitation: the messages name them, not the code.</summary>
        async void JoinRelay(string typed, string friend = null)
        {
            if (PlayTogetherClosed("join by code")) return;
            if (busy || InSession || Refused()) return;
            var c = new string((typed ?? "").Where(char.IsLetterOrDigit).ToArray()).ToUpperInvariant();
            if (c.Length < 4)
            {
                if (friend != null) Say("That invitation doesn't lead to a town any more. Ask " + friend + " to invite you again.", Problem.Closed);
                else Say("Type the code your friend shared: 6 letters and numbers, like BJ8MHQ.", Problem.BadCode);
                return;
            }
            busy = true; cancelAttempt = false; heading = friend != null ? friend + "'s town" : null;
            try
            {
                Say("Signing in to Unity Gaming Services…");
                await SignIn();
                StopIfCancelled();
                await Settle();
                Prepare(friend != null ? RouteInvite : RouteCode, await Ticket());
                StopIfCancelled();
                Say(friend != null ? "Joining " + friend + "'s town…" : "Knocking on the door of town " + c + "…");
                ISession s = null;
                for (int attempt = 0; s == null; attempt++)
                {
                    try { s = await MultiplayerService.Instance.JoinSessionByCodeAsync(c, JoinOptions()); }
                    catch (SessionException e) when (e.Error == SessionError.SessionConflict && attempt < 6 && !cancelAttempt)
                    {
                        // our last visit (a crash or a dropped connection) is still on the member list until the host
                        // notices it is gone and clears it (see Dropped): wait a moment and knock again
                        Log("join: " + e.Message + " (attempt " + (attempt + 1) + ")");
                        Say("Your last visit to this town is still being closed. Trying again…");
                        await Task.Delay(5000);
                        if (!busy) return;
                        StopIfCancelled();
                    }
                }
                if (cancelAttempt) { await LeaveQuietly(s); StopIfCancelled(); }       // arrived just as Cancel was pressed: leave again
                if (!net.IsConnectedClient) { var why = net.DisconnectReason; await LeaveQuietly(s); throw new Exception(string.IsNullOrEmpty(why) ? "Its host didn't answer: they may have just left, or a firewall is blocking the game." : why); }
                Attach(s);
                Began(false);
            }
            catch (Exception e) when (cancelAttempt) { Say(""); Log("joining " + (friend ?? c) + " cancelled (" + e.Message + ")"); }
            catch (Exception e) { Failed(friend != null ? "Couldn't join " + friend + "'s town" : "Couldn't join " + c, e, friend != null ? null : c, friend); }
            finally { busy = false; cancelAttempt = false; heading = null; }
        }

        /// <summary>This player's Unity Services id while signed in to them (Relay sessions), otherwise "".</summary>
        internal static string ServicesId => UnityServices.State == ServicesInitializationState.Initialized && AuthenticationService.Instance.IsSignedIn ? AuthenticationService.Instance.PlayerId ?? "" : "";

        /// <summary>Host: a player's game dropped out of the Relay session (crashed, lost its connection).  Take them
        /// off the session's member list now, so their place is free and they can come back with the code; until then the
        /// session refuses them as "already a member".  A player who left properly is already off the list.</summary>
        internal static void Dropped(string servicesId)
        {
            var s = I ? I.session : null;
            if (s == null || !s.IsHost || string.IsNullOrEmpty(servicesId) || !s.Players.Any(p => p.Id == servicesId)) return;
            _ = RemoveQuietly(s, servicesId);
        }
        static async Task RemoveQuietly(ISession s, string playerId)
        {
            try { await s.AsHost().RemovePlayerAsync(playerId); Log("took dropped player " + playerId + " off the session"); }
            catch (Exception e) { Log("couldn't take " + playerId + " off the session: " + e.Message); }
        }

        void Attach(ISession s)
        {
            session = s; kind = Link.Relay; code = s.Code;
            access = s.IsPrivate ? Access.Private : Access.Public; capacity = s.MaxPlayers > 0 ? s.MaxPlayers : Room(!s.IsPrivate);
            s.RemovedFromSession += () => { if (session == s) Ended("you were removed from the session", true); };
            s.Deleted += () => { if (session == s) Ended("the town closed", true); };
            s.SessionHostChanged += id => { if (session == s) BeginMigration(id == ServicesId ? "this game takes over" : "another player takes over"); };
            s.SessionMigrated += () => { if (session == s) Log("session migrated to its new host"); };
            Log("session " + s.Id + " code " + s.Code + (s.IsHost ? " (host)" : ""));
        }

        // ------------------------------------------------------------ LAN / direct IP
        /// <summary>Harbour Office tests (SidAdminTest, signed-in copies): host a same-network town listening on
        /// <paramref name="listen"/> only, or join one; <paramref name="ticket"/> replaces the join ticket (a forged one).</summary>
        internal static void TestHostLan(ushort port, string listen) { Ensure(); I.testListen = listen; I.HostDirect(port); }
        internal static void TestJoinLan(string address, string ticket = null) { Ensure(); I.testTicket = ticket; I.JoinDirect(address); }
        /// <summary>Visitors whose join ticket this host verified (tests).</summary>
        internal static int VerifiedVisitors => I ? I.verified.Count : 0;
        string testListen, testTicket;

        void HostDirect(ushort port)
        {
            if (PlayTogetherClosed("host on the network")) return;
            if (busy || InSession || Refused()) return;
            try
            {
                Prepare(RouteLan);
                // listen on every network card (-sidneyOnlineListen 127.0.0.1 keeps a local test off the network)
                var listen = testListen ?? Arg("-sidneyOnlineListen");
                transport.SetConnectionData("127.0.0.1", port, string.IsNullOrEmpty(listen) ? "0.0.0.0" : listen);
                access = Access.Lan; capacity = Room(false);
                if (!net.StartHost()) throw new Exception("port " + port + " is busy (is another copy hosting?)");
                kind = Link.Direct; code = LanAddress() + (port != DefaultPort ? ":" + port : "");
                Began(true);
            }
            catch (Exception e) { if (net && net.IsListening) net.Shutdown(); kind = Link.None; access = Access.None; Failed("Couldn't host", e, null); }
        }

        /// <summary>Join a same-network town: one the lobby heard announce itself (SidLanBeacon, <paramref name="town"/>
        /// is its name), or an address from -sidneyOnlineJoinLan / the tests.  Players never type an address.</summary>
        void JoinDirect(string address, string town = null)
        {
            if (PlayTogetherClosed("join on the network")) return;
            if (busy || InSession) return;
            var text = (address ?? "").Trim();
            ushort port = DefaultPort; string host = text;
            int colon = text.LastIndexOf(':');
            if (colon > 0 && ushort.TryParse(text.Substring(colon + 1), out var p)) { port = p; host = text.Substring(0, colon); }
            if (!IPAddress.TryParse(host, out var ip))
            {
                try { ip = Dns.GetHostAddresses(host).FirstOrDefault(a => a.AddressFamily == AddressFamily.InterNetwork); } catch { ip = null; }
                if (ip == null) { Say("Couldn't find that town on your network any more. Ask the host to check it is still open.", Problem.BadCode); return; }
            }
            if (Refused()) return;
            lanTown = string.IsNullOrEmpty(town) ? null : town;
            StartCoroutine(JoinDirectWith(ip, port));
        }
        /// <summary>The name of the same-network town being joined, for messages (the address stays out of sight).</summary>
        string lanTown;

        IEnumerator JoinDirectWith(IPAddress ip, ushort port)
        {
            busy = true;
            string ticket = "", no = null;
            if (testTicket != null) { ticket = testTicket; testTicket = null; }
            else yield return SidLiveLink.JoinTicket((t, why) => { ticket = t ?? ""; no = why; });
            busy = false;
            if (no != null) { Say(no.Replace("\n", " "), Problem.Other); yield break; }
            try
            {
                Prepare(RouteLan, ticket);
                transport.SetConnectionData(ip.ToString(), port);
                if (!net.StartClient()) throw new Exception("Netcode refused to start");
                kind = Link.Direct; access = Access.Lan; capacity = Room(false); code = ip + (port != DefaultPort ? ":" + port : "");
                StartCoroutine(WaitForDirect());
            }
            catch (Exception e) { kind = Link.None; access = Access.None; Failed("Couldn't join", e, null); }
        }

        IEnumerator WaitForDirect()
        {
            busy = true;
            Say("Knocking on the door of " + (lanTown ?? "the town on your network") + "…");
            while (kind == Link.Direct && net.IsListening && !net.IsConnectedClient) yield return null;
            busy = false;
            if (kind == Link.Direct && net.IsConnectedClient) Began(false);
            else if (kind == Link.Direct) Ended("No town answered on your network.");      // Ended has usually said so already
        }

        /// <summary>Host of a same-network town: tell the lobbies on the network it is here, so friends see it and join
        /// with one click instead of typing this PC's address.</summary>
        void AnnounceLan()
        {
            if (kind != Link.Direct || !net || !net.IsServer) return;
            var name = (SidSave.Settings.playerName ?? "").Trim();
            var data = transport.ConnectionData;
            SidLanBeacon.Announce((name.Length > 0 ? name : "Sidney") + "'s Sidney", net.ConnectedClientsIds.Count, capacity, data.Port, data.ServerListenAddress);
        }

        static string LanAddress()
        {
            try
            {
                var found = NetworkInterface.GetAllNetworkInterfaces()
                    .Where(n => n.OperationalStatus == OperationalStatus.Up && n.NetworkInterfaceType != NetworkInterfaceType.Loopback)
                    .SelectMany(n => n.GetIPProperties().UnicastAddresses).Select(a => a.Address)
                    .Where(a => a.AddressFamily == AddressFamily.InterNetwork && !IPAddress.IsLoopback(a)).ToList();
                var lan = found.FirstOrDefault(a => { var b = a.GetAddressBytes(); return b[0] == 192 && b[1] == 168 || b[0] == 10 || b[0] == 172 && b[1] >= 16 && b[1] < 32; });
                return (lan ?? found.FirstOrDefault())?.ToString() ?? "127.0.0.1";
            }
            catch { return "127.0.0.1"; }
        }

        void Failed(string what, Exception e, string typedCode, string friend = null)
        {
            Debug.LogWarning("SidOnline: " + what + ": " + e);
            var why = Explain(e, typedCode, friend, out var msg);
            Say(what + ". " + msg, why);
            // Play Together says it in plain words (it names the town itself); a toast in town keeps the whole line
            if (lobby) Notify(msg, why);
            else ShowProblem(what + ". " + msg, why);                             // started from the friends list or Single Player
            if (!InSession) { personalTown = false; HideBadge(); access = Access.None; }
        }

        /// <summary>What went wrong, in words a player can act on: a code no town uses, a full town, no connection to
        /// Unity's services, and so on.  Multiplayer Services reports most of these as a SessionException whose message
        /// comes from Lobby ("...session is full", "...not found"); the host's own refusals arrive as Netcode reasons.</summary>
        static Problem Explain(Exception e, string typedCode, string friend, out string message)
        {
            while (e is AggregateException a && a.InnerException != null) e = a.InnerException;
            var raw = e.Message ?? "";
            var error = e is SessionException se ? se.Error : SessionError.None;
            bool Says(string s) => raw.IndexOf(s, StringComparison.OrdinalIgnoreCase) >= 0;
            var problem = Classify(raw);
            if (problem == Problem.Full) message = Says("That town is full") ? raw : "That town is full. Try again in a little while, or ask someone inside to make room.";
            else if (problem != Problem.Other) message = raw;              // the host's own reasons read well already
            else if (friend != null && (error == SessionError.SessionNotFound || Says("not found") || Says("join code") || Says("invalid code")))
            { problem = Problem.Closed; message = friend + "'s town has closed. Ask them to invite you again."; }
            else if (typedCode != null && (error == SessionError.SessionNotFound || Says("not found") || Says("join code") || Says("invalid code")))
            { problem = Problem.BadCode; message = "No town uses the code " + typedCode + ". Check it with your friend (6 letters and numbers) and try again."; }
            else if (error == SessionError.RateLimitExceeded || Says("too many requests") || Says("rate limit"))
            { problem = Problem.Busy; message = "Too many tries in a row. Wait a few seconds, then try again."; }
            else if (error == SessionError.NetworkSetupFailed || error == SessionError.NetworkManagerStartFailed || error == SessionError.AllocationNotFound)
            { problem = Problem.Offline; message = "Couldn't connect to that town: its host may have just left, or your connection dropped. Try again."; }            else if (e is RequestFailedException rf && (rf.ErrorCode == CommonErrorCodes.TransportError || rf.ErrorCode == CommonErrorCodes.Timeout || rf.ErrorCode == CommonErrorCodes.ServiceUnavailable)
                || Says("resolve") || Says("cannot connect") || Says("unreachable") || Says("timed out") || Says("timeout") || Says("no internet") || Says("network error"))
            { problem = Problem.Offline; message = "Couldn't reach Unity's online services. Check your internet connection, then try again."; }
            else message = "Something went wrong: " + raw.TrimEnd('.') + ".";
            return problem;
        }

        /// <summary>The kind of refusal behind a reason (the host's own, or Lobby's): full, private, another version.</summary>
        static Problem Classify(string reason)
        {
            bool Says(string s) => (reason ?? "").IndexOf(s, StringComparison.OrdinalIgnoreCase) >= 0;
            return Says("is full") || Says("lobby full") || Says("session full") || Says("at capacity") ? Problem.Full
                : Says("is private") ? Problem.Private
                : Says("different version") ? Problem.Version
                : Says("answer") || Says("just closed") ? Problem.Offline    // "No town answered...", "Its host didn't answer...", "That town just closed..."
                : Problem.Other;
        }

        // ------------------------------------------------------------ in town
        /// <summary>The session is up: close the lobby and step into town (your own save, or a new life).</summary>
        void Began(bool asHost)
        {
            // Entering a town is a transition into play, not a return to the title (which leaves the session). The title stays
            // up (its buttons ignore clicks while the game is starting) until SidGame.Begin has faded the screen to black and
            // swaps it for the town: changing the mode here would drop the title a moment early and flash the bare 3D scene.
            CloseLobby();
            status = ""; problem = Problem.None;
            hosting = asHost;
            Log((asHost ? "hosting" : "joined") + " (" + kind + ", " + access + ", " + capacity + " players) code " + code + " as client " + net.LocalClientId);
            if (SidGame.I && !SidGame.I.Started)
            {
                if (SidSave.HasSave) SidGame.I.Continue(); else SidGame.I.NewGame(SidSave.Settings.playerName, new SidLook());
            }
            string town = access == Access.Public ? "a public town" : access == Access.Private ? "a private town" : "an online town";
            // the same words for whoever opened the town: players aren't told who hosts it
            if (!PersonalTown) SidChat.Note("You joined " + town + ". Press T to chat, hold V to talk to players nearby, Tab to see who's here.");
        }

        void Update()
        {
            MigrationTick();
            if (kind == Link.None) { if (badge) HideBadge(); verified.Clear(); SidLanBeacon.StopAnnouncing(); return; }
            CheckVisitors();
            AnnounceLan();
        }

        /// <summary>Removes a leftover town badge (the badge was replaced by the Tab panel, SidTownPanel).</summary>
        void HideBadge() { if (badge) Destroy(badge); badge = null; }

        // ------------------------------------------------------------ chat (T)
        /// <summary>The chat box (SidChat); the T key reaches it through SidNet.OpenChat.</summary>
        public static void OpenChat() => SidChat.Open();
    }
}
