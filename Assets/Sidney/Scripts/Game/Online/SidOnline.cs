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
    /// the others.  The host's clock and weather are everyone's.  Nothing here runs until the lobby is opened (or an
    /// -sidneyOnline* flag is passed), so single player is untouched.</summary>
    public class SidOnline : MonoBehaviour
    {
        public static SidOnline I;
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
        public const string Protocol = "SidneyOnline/10";      // 2: shared cars, seats and car security; 3: host-checked chat, proximity voice, account ids; 4: sleeping together; server-validated houses, access and visitor permissions; 5: public and private towns, up to CapacityCeiling players, the join route in the connection data; 6: host-validated player contacts; 7: Harbour Office join tickets (the host checks who is knocking, and drops sessions a moderator ends), and a lot per player, chosen on each visit and handed out by the host; 8: host migration (a town carries on when its host leaves; returning players show their live session); 9: the shared town clock, the pause menu in the pose, the new bedtime rule; 10: dedicated interior seating action included in visit access
        public enum Link { None, Relay, Direct }
        /// <summary>Who may come in: anyone matched by Play public, only people with the code, or a same-network game.</summary>
        public enum Access { None, Public, Private, Lan }
        /// <summary>Why the last attempt to play online failed (None after a success), for the lobby's message and tests.</summary>
        public enum Problem { None, BadCode, Full, Private, Version, Offline, Busy, Other }

        public static Link Kind => I ? I.kind : Link.None;
        public static Access Town => I ? I.access : Access.None;
        public static bool IsPublic => InSession && I.access == Access.Public;
        public static bool InSession => I && I.kind != Link.None && I.net && I.net.IsListening;
        public static bool IsHost => InSession && I.net.IsServer;
        /// <summary>How many players fit in this town (host included); outside a town, the size of a new private one.</summary>
        public static int MaxPlayers => InSession ? I.capacity : Room(false);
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
        const string RoutePublic = "public", RouteCode = "code", RouteLan = "lan";

        NetworkManager net; UnityTransport transport; ISession session;
        Link kind; Access access; int capacity; string code; bool busy, hosting, arrivalPending; float arrivalDeadline;
        // host: visitors whose Harbour Office join ticket checked out (client id -> account, session), and when to look
        // again whether a moderator has ended one of those sessions
        readonly Dictionary<ulong, (string uid, string sid)> verified = new Dictionary<ulong, (string, string)>();
        float nextRevokeCheck;
        Problem problem;
        GameObject lobby, badge; Text statusLabel, publicHeading; string status = "";
        /// <summary>The lobby asked for a fresh public-town query (a join just checked the list, or failed).</summary>
        bool publicListStale;
        /// <summary>A query the join button already ran, so the list can show those counts without asking again.</summary>
        PublicQuery freshPublic;
        GameObject[] lobbyPages;
        Button[] lobbyTabs;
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

        void Awake() { SidGame.OnModeChanged += ModeChanged; Application.wantsToQuit += WantsToQuit; }
        void OnDestroy() { SidGame.OnModeChanged -= ModeChanged; Application.wantsToQuit -= WantsToQuit; if (I == this) I = null; }

        /// <summary>Back to the title screen ends the session (it is how the pause menu leaves).</summary>
        void ModeChanged(SidGame.GameMode was, SidGame.GameMode now) { if (now == SidGame.GameMode.Menu && kind != Link.None) Leave(); }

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
        public static void ShowLobby()
        {
            Ensure();
            if (I.lobby && I.lobby.activeSelf) return;
            if (InSession) { I.Say("You're already in a session: " + Code); }
            I.freshPublic = null; I.publicListStale = false; I.publicHeading = null; I.lobbyPages = null; I.lobbyTabs = null;
            int pub = Room(true);
            var body = SidUI.Modal("Play together", out var root, 1240, 860, "A little seaside life, better together.    ·    Up to " + pub + " players    ·    Keep your own save.", SidWindows.CloseTop);
            I.lobby = root;
            SidWindows.Track(root);                        // Esc closes the lobby too
            var col = SidUI.VStack(body, 12); col.Fill();
            var tabRow = SidUI.HStack(col, 10); tabRow.Size(0, 62);
            I.lobbyTabs = new[]
            {
                LobbyTab(tabRow, "Public towns", "people", 0),
                LobbyTab(tabRow, "Private town", "door", 1),
                LobbyTab(tabRow, "Local network", "home", 2),
            };
            var stage = SidUI.New("Pages", col); stage.Flex(1, 1);
            I.lobbyPages = new[] { I.BuildPublicPage(stage, root), I.BuildPrivatePage(stage), I.BuildLocalPage(stage, root) };
            foreach (var page in I.lobbyPages) ((RectTransform)page.transform).Fill();
            I.SelectLobbyPage(0);
            if (!RelayAvailable)
            {
                foreach (var block in new[] { I.lobbyPages[1] }) { var g = block.AddComponent<CanvasGroup>(); g.alpha = 0.45f; g.interactable = false; }
                SidUI.Label(col, "Online towns need this build linked to a Unity Cloud project with Relay enabled (see Docs/ONLINE.md). The Local network tab works now.", 19, SidUI.Body, SidUI.Coral).rectTransform.Size(0, 48);
            }
            I.statusLabel = SidUI.Label(col, I.status, 20, SidUI.Bold, I.problem != Problem.None ? SidUI.Coral : SidUI.Sea);
            I.statusLabel.rectTransform.Size(0, 36);
            var foot = SidUI.HStack(col, 16); foot.Size(0, 58);
            SidUI.Button(foot, "Back", SidWindows.CloseTop, SidUI.Style.Secondary, 22, 160, 54);
            SidUI.Label(foot, "Your progress stays with you.", 20, SidUI.Body, SidUI.InkSoft).rectTransform.Flex();
        }

        static Button LobbyTab(Transform parent, string label, string icon, int page)
        {
            var b = SidUI.Button(parent, label, () => I.SelectLobbyPage(page), SidUI.Style.Secondary, 22, 0, 58);
            ((RectTransform)b.transform).Flex(1);
            var face = b.targetGraphic.transform;
            var sp = Resources.Load<Sprite>("UI/icon_" + icon);
            if (sp)
            {
                var ic = SidUI.Icon(face, sp, SidUI.Ink, 26);
                ((RectTransform)ic.transform).At(new Vector2(0, 0.5f), new Vector2(18, 0), new Vector2(26, 26));
            }
            var t = b.GetComponentInChildren<Text>();
            if (t) { t.alignment = TextAnchor.MiddleCenter; ((RectTransform)t.transform).Place(Vector2.zero, Vector2.one, new Vector2(sp ? 36 : 12, 4), new Vector2(-8, -4)); }
            return b;
        }

        void SelectLobbyPage(int page)
        {
            for (int i = 0; i < 3; i++)
            {
                if (lobbyPages != null && i < lobbyPages.Length && lobbyPages[i]) lobbyPages[i].SetActive(i == page);
                if (lobbyTabs == null || i >= lobbyTabs.Length || !lobbyTabs[i]) continue;
                SidUI.SetChoice(lobbyTabs[i], i == page);
                foreach (var img in lobbyTabs[i].GetComponentsInChildren<Image>(true))
                    if (img.gameObject.name == "Icon") img.color = i == page ? Color.white : SidUI.Ink;
            }
        }

        GameObject BuildPublicPage(Transform stage, GameObject root)
        {
            var page = SidUI.HStack(stage, 16, 0, TextAnchor.UpperLeft, true); page.name = "Public page";
            var left = SidUI.VStack(page, 8); left.Flex(1.5f, 1);
            var head = SidUI.HStack(left, 8); head.Size(0, 56);
            SidUI.Label(head, "Find a town", 30, SidUI.Heavy, SidUI.Ink).rectTransform.Flex();
            var refresh = SidUI.Button(head, "", () => publicListStale = true, SidUI.Style.Secondary, 18, 52, 52);
            refresh.name = "Button Refresh";
            var arrow = Resources.Load<Sprite>("UI/icon_arrow");
            if (arrow)
            {
                var ic = SidUI.Icon(refresh.targetGraphic.transform, arrow, SidUI.Sea, 22);
                var ir = (RectTransform)ic.transform; ir.At(new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(22, 22)); ir.localRotation = Quaternion.Euler(0, 0, 90);
            }
            publicHeading = SidUI.Label(left, "Join an open town and make new friends!", 20, SidUI.Body, SidUI.InkSoft);
            publicHeading.rectTransform.Size(0, 28);
            var view = SidUI.Scroll(left, out var towns); view.Size(0, 180).Flex(1, 1);
            var layout = towns.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.spacing = 10; layout.childControlWidth = layout.childControlHeight = true; layout.childForceExpandWidth = true; layout.childForceExpandHeight = false;
            SidUI.Fit(towns);
            StartCoroutine(ListPublic(towns, root));

            var right = SidUI.VStack(page, 12); right.Size(340, 0); right.Flex(0, 1);
            var card = SidUI.Panel(right, SidUI.Cream, SidUI.RoundLg, "Create card");
            ((RectTransform)card.transform).Size(0, 320);
            var inner = SidUI.VStack(card.transform, 8, 16); inner.Fill();
            var hero = SidUI.Panel(inner, SidUI.Sky, SidUI.Round, "Hero");
            ((RectTransform)hero.transform).Size(0, 112);
            var disc = SidUI.Icon(hero.transform, SidUI.Circle, SidUI.Gold, 78);
            ((RectTransform)disc.transform).At(new Vector2(0.5f, 0.5f), new Vector2(0, 6), new Vector2(78, 78));
            var home = Resources.Load<Sprite>("UI/icon_home");
            if (home) { var h = SidUI.Icon(disc.transform, home, Color.white, 40); ((RectTransform)h.transform).At(new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(40, 40)); }
            SidUI.Label(inner, "Make room for friends", 26, SidUI.Heavy, SidUI.Ink, TextAnchor.MiddleCenter).rectTransform.Size(0, 36);
            SidUI.Label(inner, "Start a public town for anyone to join.", 18, SidUI.Body, SidUI.InkSoft, TextAnchor.MiddleCenter).rectTransform.Size(0, 48);
            SidUI.Button(inner, "Create public town", () => HostPublic(), SidUI.Style.Primary, 22, 0, 56);
            if (!RelayAvailable) { var g = card.gameObject.AddComponent<CanvasGroup>(); g.alpha = 0.45f; g.interactable = false; }
            var invite = SidUI.Panel(right, SidUI.PaperDark, SidUI.Round, "Invite card");
            ((RectTransform)invite.transform).Size(0, 148);
            var inviteCol = SidUI.VStack(invite.transform, 4, 16); inviteCol.Fill();
            SidUI.Label(inviteCol, "Have an invite code?", 22, SidUI.Heavy, SidUI.Ink).rectTransform.Size(0, 30);
            SidUI.Label(inviteCol, "Join a private town instead.", 18, SidUI.Body, SidUI.InkSoft).rectTransform.Size(0, 26);
            SidUI.Button(inviteCol, "Join a private town", () => SelectLobbyPage(1), SidUI.Style.Ghost, 20, 0, 40);
            return page.gameObject;
        }

        GameObject BuildPrivatePage(Transform stage)
        {
            var page = SidUI.VStack(stage, 12); page.name = "Private page";
            SidUI.Label(page, "A town only your friends can find", 30, SidUI.Heavy, SidUI.Ink).rectTransform.Size(0, 42);
            SidUI.Label(page, "Private towns never appear in the public list. Share the code from the town panel (Tab), or type one you were given.", 20, SidUI.Body, SidUI.InkSoft, TextAnchor.UpperLeft).rectTransform.Size(0, 56);
            var createRow = SidUI.HStack(page, 0); createRow.Size(0, 64);
            SidUI.Button(createRow, "Create a private town", () => HostRelay(), SidUI.Style.Primary, 24, 360, 60);
            SidUI.Label(page, "Have a code?", 22, SidUI.Heavy, SidUI.Ink).rectTransform.Size(0, 32);
            var row = SidUI.HStack(page, 10); row.Size(0, 60);
            var codeField = Field(row, "Enter code", 240);
            codeField.characterLimit = 12;
            codeField.onValidateInput = (text, at, c) => char.IsLetterOrDigit(c) ? char.ToUpperInvariant(c) : '\0';
            ((RectTransform)SidUI.Button(row, "Join with code", () => JoinRelay(codeField.text), SidUI.Style.Secondary, 22, 0, 60).transform).Flex();
            return page.gameObject;
        }

        GameObject BuildLocalPage(Transform stage, GameObject root)
        {
            var page = SidUI.VStack(stage, 12); page.name = "Local page";
            SidUI.Label(page, "Same Wi-Fi or LAN", 30, SidUI.Heavy, SidUI.Ink).rectTransform.Size(0, 42);
            SidUI.Label(page, "No internet needed. Towns on your network show up here. Nobody types an address.", 20, SidUI.Body, SidUI.InkSoft, TextAnchor.UpperLeft).rectTransform.Size(0, 48);
            var hostRow = SidUI.HStack(page, 0); hostRow.Size(0, 64);
            SidUI.Button(hostRow, "Host on this network", () => HostDirect(DefaultPort), SidUI.Style.Primary, 22, 360, 60);
            var nearby = SidUI.VStack(page, 8); nearby.Flex(1, 1);
            StartCoroutine(ListNearby(nearby, root));
            SidUI.Button(page, "Classic co-op (older builds)", () => { CloseLobby(); SidNet.ShowLobby(); }, SidUI.Style.Ghost, 20, 0, 48);
            return page.gameObject;
        }

        /// <summary>The lobby's same-network towns (SidLanBeacon), one button each, kept up to date while the lobby is
        /// open; the buttons are only rebuilt when the towns change, so a click never lands on a button being replaced.</summary>
        IEnumerator ListNearby(RectTransform row, GameObject root)
        {
            string shown = null;
            while (root)
            {
                SidLanBeacon.Listen();                     // again each time: a lobby closed just before this one stops it
                var towns = SidLanBeacon.Towns.Take(8).ToList();
                var now = string.Join(",", towns.Select(t => t.id + "/" + t.players + "/" + t.capacity));
                if (now != shown)
                {
                    shown = now;
                    SidUI.Clear(row);
                    if (towns.Count == 0) SidUI.Label(row, "Looking for towns on your network…", 20, SidUI.Body, SidUI.InkSoft).rectTransform.Size(0, 48);
                    foreach (var t in towns)
                    {
                        var town = t;
                        var label = "Join " + town.name + " · " + town.players + "/" + town.capacity;
                        ((RectTransform)SidUI.Button(row, label, () => JoinDirect(town.address.ToString(), town.name), SidUI.Style.Secondary, 22, 0, 60).transform).Flex();
                    }
                }
                yield return new WaitForSecondsRealtime(0.5f);
            }
            SidLanBeacon.StopListening();
        }

        /// <summary>Public towns (Unity session query), one row each, refreshed while the lobby is open. Rows are rebuilt
        /// only when the set or a town's capacity changes, so a click never lands on a button that was just replaced.
        /// Full, closed and password towns stay visible: the count is how the player tells them apart.</summary>
        IEnumerator ListPublic(RectTransform list, GameObject root)
        {
            if (!RelayAvailable)
            {
                SidUI.Label(list, "Public towns show up here once this build can reach Unity's online services.", 22, SidUI.Body, SidUI.InkSoft, TextAnchor.UpperLeft).rectTransform.Size(0, 80);
                yield break;
            }
            string shown = null, faultShown = null;
            SidUI.Label(list, "Looking for public towns…", 22, SidUI.Body, SidUI.InkSoft, TextAnchor.UpperLeft).rectTransform.Size(0, 48);
            float next = 0;
            while (root)
            {
                while (root && busy) yield return null;
                if (!root) yield break;
                if (!publicListStale && freshPublic == null && Time.unscaledTime < next) { yield return null; continue; }
                publicListStale = false;
                Task<PublicQuery> task = null;
                PublicQuery result = null;
                if (freshPublic != null) { result = freshPublic; freshPublic = null; }
                else
                {
                    task = QueryPublicTowns();
                    while (root && !task.IsCompleted) yield return null;
                    if (!root) { _ = Observe(task); yield break; }
                    if (task.IsFaulted) result = null; else result = task.Result;
                }
                float wait = 5f;
                if (result == null)
                {
                    var fault = task != null && task.IsFaulted ? task.Exception.GetBaseException() : new Exception("The town list didn't come back.");
                    var why = Explain(fault, null, out var message);
                    if (why == Problem.Busy) wait = 15f;
                    var line = "Couldn't refresh the town list. " + message;
                    if (!busy && line != faultShown) { faultShown = line; Say(line, why); }
                    if (shown == null)
                    {
                        shown = "error";
                        SidUI.Clear(list);
                        SidUI.Label(list, message, 22, SidUI.Body, SidUI.Coral, TextAnchor.UpperLeft).rectTransform.Size(0, 90);
                    }
                }
                else
                {
                    faultShown = null;
                    if (result.towns == null) result.towns = new List<ISessionInfo>();
                    if (!busy && (status.StartsWith("Looking for public") || status.StartsWith("Couldn't refresh the town list"))) Say("");
                    var sig = (result.more ? "+" : "") + string.Join(",", result.towns.Select(PublicSignature));
                    if (sig != shown)
                    {
                        shown = sig;
                        PaintPublicList(list, result.towns, result.more);
                    }
                }
                next = Time.unscaledTime + wait;
            }
        }

        /// <summary>A query that outlives the lobby must not surface as an unobserved task error.</summary>
        static async Task Observe(Task task) { try { await task; } catch (Exception e) { Log("public list stopped: " + e.Message); } }

        async Task<PublicQuery> QueryPublicTowns()
        {
            await SignIn();
            var open = await QueryPublicPage(true);
            var towns = open.towns;
            // a full page of towns with room hides the full ones; otherwise show those too, so a closed town stays visible
            bool more = open.raw >= 20 && !string.IsNullOrEmpty(open.token);
            if (!more)
            {
                try
                {
                    var full = await QueryPublicPage(false);
                    var seenIds = new HashSet<string>(towns.Select(t => t.Id));
                    towns.AddRange(full.towns.Where(t => seenIds.Add(t.Id)));
                    if (full.raw >= 20 && !string.IsNullOrEmpty(full.token)) more = true;
                }
                catch (Exception e) { Log("full towns: " + e.Message); }
            }
            towns = towns.OrderBy(s => !Joinable(s)).ThenByDescending(s => OpenSeats(s)).ThenBy(s => s.Name ?? "", StringComparer.OrdinalIgnoreCase).ThenBy(s => s.Id, StringComparer.Ordinal).ToList();
            Log("public towns listed: " + towns.Count + " (with room: " + towns.Count(Joinable) + ")");
            return new PublicQuery { towns = towns, more = more };
        }

        /// <summary>One page of public towns on this protocol and pool. <paramref name="withRoom"/> is towns with a free
        /// place (most room first); otherwise towns the service already reports as full.</summary>
        async Task<(List<ISessionInfo> towns, int raw, string token)> QueryPublicPage(bool withRoom)
        {
            var query = new QuerySessionsOptions { Count = 20 };
            query.FilterOptions.Add(new FilterOption(FilterField.StringIndex1, Protocol, FilterOperation.Equal));
            query.FilterOptions.Add(new FilterOption(FilterField.StringIndex2, RoutePublic, FilterOperation.Equal));
            query.FilterOptions.Add(new FilterOption(FilterField.StringIndex3, Pool, FilterOperation.Equal));
            query.FilterOptions.Add(new FilterOption(FilterField.AvailableSlots, "0", withRoom ? FilterOperation.Greater : FilterOperation.Equal));
            query.SortOptions.Add(new SortOption(withRoom ? SortOrder.Descending : SortOrder.Ascending, SortField.AvailableSlots));
            var found = await MultiplayerService.Instance.QuerySessionsAsync(query);
            var sessions = found.Sessions ?? new List<ISessionInfo>();
            return (sessions.Where(ListedPublic).ToList(), sessions.Count, found.ContinuationToken);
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

        void PaintPublicList(RectTransform list, List<ISessionInfo> towns, bool more)
        {
            SidUI.Clear(list);
            int room = towns.Count(Joinable);
            if (publicHeading) publicHeading.text = towns.Count == 0 ? "No public towns yet. Create one, and it will show up here."
                : room == 0 ? "Every town on the list is full right now."
                : "Join an open town and make new friends!";
            if (towns.Count == 0)
            {
                SidUI.Label(list, "No public towns are open right now.", 22, SidUI.Body, SidUI.InkSoft, TextAnchor.UpperLeft).rectTransform.Size(0, 48);
                return;
            }
            var people = Resources.Load<Sprite>("UI/icon_people");
            var home = Resources.Load<Sprite>("UI/icon_home");
            foreach (var info in towns)
            {
                var town = info;
                Occupancy(town, out var here, out _, out var max);
                bool can = Joinable(town);
                var item = SidUI.Panel(list, Color.white, SidUI.Round, "Town " + TownTag(town.Id));
                ((RectTransform)item.transform).Size(0, 96);
                var row = SidUI.HStack(item.transform, 12, 10, TextAnchor.MiddleLeft); row.Fill();
                var thumb = SidUI.Panel(row, SidUI.SoftTint(town.Id), SidUI.Round, "Thumb");
                ((RectTransform)thumb.transform).Size(112, 74);
                if (home) { var mark = SidUI.Icon(thumb.transform, home, Color.white, 36); ((RectTransform)mark.transform).At(new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(36, 36)); }
                var text = SidUI.VStack(row, 2); text.Flex(); text.gameObject.AddComponent<RectMask2D>();
                var title = SidUI.Label(text, TownTitle(town), 22, SidUI.Heavy, SidUI.Ink);
                title.supportRichText = false; title.horizontalOverflow = HorizontalWrapMode.Wrap; title.verticalOverflow = VerticalWrapMode.Truncate;
                title.rectTransform.Size(0, 30);
                var meta = SidUI.HStack(text, 6); meta.Size(0, 24);
                if (people) { var ic = SidUI.Icon(meta, people, SidUI.InkSoft, 16); ((RectTransform)ic.transform).Size(16, 16); }
                var count = max <= 0 ? "Size unknown" : here + "  /  " + max + " players";
                var detail = SidUI.Label(meta, count, 18, SidUI.Bold, can ? SidUI.InkSoft : SidUI.Coral);
                detail.supportRichText = false; detail.rectTransform.Flex();
                CapacityBars(row, here, max);
                string action = can ? "Join" : town.IsLocked ? "Closed" : town.HasPassword ? "Code" : "Full";
                var id = town.Id; var label = TownTitle(town);
                var join = SidUI.Button(row, action, () => JoinListed(id, label), can ? SidUI.Style.Primary : SidUI.Style.Secondary, 22, 118, 52);
                var colors = join.colors; colors.disabledColor = new Color(0.86f, 0.82f, 0.76f, 1f); join.colors = colors;
                join.interactable = can;
            }
            if (more) SidUI.Label(list, "More towns are open than fit here. These have the most room.", 18, SidUI.Body, SidUI.InkSoft, TextAnchor.UpperLeft).rectTransform.Size(0, 36);
        }

        /// <summary>Four little bars beside a town: fuller towns light more of them, next to the player count.</summary>
        static void CapacityBars(Transform parent, int here, int max)
        {
            var box = SidUI.HStack(parent, 3, 0, TextAnchor.LowerCenter); box.Size(34, 40);
            int filled = max <= 0 ? 0 : Mathf.Clamp(Mathf.CeilToInt(here / (float)max * 4f), here > 0 ? 1 : 0, 4);
            for (int i = 0; i < 4; i++)
            {
                var bar = SidUI.Panel(box, i < filled ? SidUI.Sage : SidUI.Hex("#E6D9C8"), SidUI.Pill, "Meter");
                ((RectTransform)bar.transform).Size(6, 10 + i * 6);
            }
        }

        /// <summary>Quick match, used by -sidneyOnlinePublic and the Harbour Office test: a public town with room (the
        /// busiest one first), or a new one. The lobby lists towns and joins the one the player clicks.</summary>
        public static void FindPublicTown()
        {
            Ensure();
            if (InSession) { SidHUD.I?.Toast("Leave this online session first (Esc, Back to title).", SidUI.Coral, 4); return; }
            I.PlayPublic();
        }

        /// <summary>Join a friend's online town by its session code (the Join button in the friends list).</summary>
        public static void JoinByCode(string code)
        {
            Ensure();
            if (InSession) { SidHUD.I?.Toast("Leave this online session first (Esc, Back to title).", SidUI.Coral, 4); return; }
            SidHUD.I?.Toast("Joining your friend's town...", SidUI.Sea, 3);
            I.JoinRelay(code);
        }

        static InputField Field(Transform parent, string hint, float width)
        {
            var field = SidUI.Panel(parent, Color.white, SidUI.Round, "Field"); ((RectTransform)field.transform).Size(width, 60);
            var input = field.gameObject.AddComponent<InputField>();
            var it = SidUI.Label(field.transform, "", 26, SidUI.Bold, SidUI.Ink); ((RectTransform)it.transform).Fill(14);
            var ph = SidUI.Label(field.transform, hint, 24, SidUI.Body, new Color(0.6f, 0.55f, 0.5f)); ((RectTransform)ph.transform).Fill(14);
            it.supportRichText = false; it.horizontalOverflow = ph.horizontalOverflow = HorizontalWrapMode.Overflow;
            input.textComponent = it; input.placeholder = ph;
            return input;
        }

        void CloseLobby()
        {
            if (!lobby) return;
            if (SidWindows.IsTracked(lobby)) SidWindows.CloseTop(); else Destroy(lobby);
            lobby = null; statusLabel = null; publicHeading = null; freshPublic = null; lobbyPages = null; lobbyTabs = null;
        }

        /// <summary>The lobby's status line: progress in blue, a problem (<paramref name="why"/>) in coral.</summary>
        void Say(string s, Problem why = Problem.None)
        {
            status = s; problem = why; Log(s);
            if (statusLabel) { statusLabel.text = s; statusLabel.color = why != Problem.None ? SidUI.Coral : SidUI.Sea; }
        }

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
            net.NetworkConfig.ConnectionData = Encoding.UTF8.GetBytes(Protocol + "|" + route + "|" + (ticket ?? "") + "|" + (SidLiveLink.SessionId ?? ""));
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
            if (!lobby) SidHUD.I?.Toast(why.Replace("\n", " "), SidUI.Coral, 6);
            return true;
        }

        /// <summary>Netcode needs a moment to finish shutting down after a failed attempt before it can start again.</summary>
        async Task Settle()
        {
            for (int i = 0; i < 100 && net && (net.ShutdownInProgress || net.IsListening); i++) await Task.Delay(50);
        }

        /// <summary>Host: let a player in only with the same protocol, while there's room, and (in a private town) only
        /// if they came with the code: the session search already hides private towns, this is the second lock.</summary>
        void Approve(NetworkManager.ConnectionApprovalRequest req, NetworkManager.ConnectionApprovalResponse res)
        {
            bool self = req.ClientNetworkId == NetworkManager.ServerClientId;
            string payload = req.Payload != null ? Encoding.UTF8.GetString(req.Payload) : "";
            var parts = payload.Split('|');
            string version = parts[0], route = parts.Length > 1 ? parts[1] : "", ticket = parts.Length > 2 ? parts[2] : "", sid = parts.Length > 3 ? parts[3] : "";
            res.CreatePlayerObject = true;
            if (!self && version != Protocol) { res.Approved = false; res.Reason = "That town runs a different version of Sidney Harbour (" + version + " vs " + Protocol + "). Update both games."; }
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
            var s = session; session = null; kind = Link.None; access = Access.None; code = null; arrivalPending = false; migrating = false;
            if (s != null) _ = LeaveQuietly(s);
            HideBadge();
            Log("session ended: " + reason);
            SidChat.Note(wasPublic ? "The public town closed." : "The online session ended.");
            string why = plain ? reason.TrimEnd('.') : "the connection dropped";
            if (SidGame.I && SidGame.I.Started) SidHUD.I?.Toast((wasPublic ? "Disconnected from the public town: " : "The online session ended: ") + why + ". You're playing on your own now.", SidUI.Coral, 6);
            else if (plain) Say("Couldn't join. " + char.ToUpperInvariant(reason[0]) + reason.Substring(1), Classify(reason));
            else Say("Couldn't join: no town answered. Check the code, and that the host is still playing.", Problem.Offline);
        }

        static async Task LeaveQuietly(ISession s)
        {
            try { await s.LeaveAsync(); } catch (Exception e) { Log("leave: " + e.Message); }
        }

        /// <summary>Leave the session (back to playing alone; the town and your save carry on).</summary>
        public static void Leave()
        {
            if (!I || I.kind == Link.None) return;
            var me = I; var s = me.session;
            me.session = null; me.kind = Link.None; me.access = Access.None; me.code = null; me.arrivalPending = false;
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
        async Task SignIn()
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
        async void HostRelay()
        {
            if (busy || InSession || Refused()) return;
            busy = true;
            try
            {
                Say("Signing in to Unity Gaming Services…");
                await SignIn();
                Prepare(RouteCode);
                Say("Opening your private town…");
                var s = await MultiplayerService.Instance.CreateSessionAsync(Options(false));
                Attach(s);
                Began(true);
            }
            catch (Exception e) { Failed("Couldn't open a private town", e, null); }
            finally { busy = false; }
        }

        /// <summary>Open a new public town without joining one that already has room. It shows up in other players' lists.</summary>
        async void HostPublic()
        {
            if (InSession) { SidHUD.I?.Toast("Leave this online session first (Esc, Back to title).", SidUI.Coral, 4); return; }
            if (busy || Refused()) return;
            if (!RelayAvailable) { Say("Online towns need this build linked to a Unity Cloud project with Relay enabled.", Problem.Offline); return; }
            busy = true;
            try
            {
                Say("Signing in to Unity Gaming Services…");
                await SignIn();
                Prepare(RoutePublic);
                Say("Starting a new public town for you…");
                await Settle();
                var s = await MultiplayerService.Instance.CreateSessionAsync(Options(true));
                Attach(s);
                Began(true);
            }
            catch (Exception e) { Failed("Couldn't open a public town", e, null); }
            finally { busy = false; }
        }

        /// <summary>Join the town this row was showing. The list is checked again first, and a town that filled or closed
        /// since the row was drawn is refused as that — never swapped for a different town.</summary>
        async void JoinListed(string id, string title)
        {
            if (InSession) { SidHUD.I?.Toast("Leave this online session first (Esc, Back to title).", SidUI.Coral, 4); return; }
            if (busy || Refused()) return;
            if (string.IsNullOrEmpty(id)) return;
            if (!RelayAvailable) { Say("Online towns need this build linked to a Unity Cloud project with Relay enabled.", Problem.Offline); return; }
            busy = true;
            PublicQuery seen = null;
            bool useSnapshot = false;
            try
            {
                Say("Signing in to Unity Gaming Services…");
                await SignIn();
                Say("Checking " + title + "…");
                // the row can be a few seconds old: if this town is still on the list and now full, closed, or
                // passworded, stop here. If the page no longer includes it, still knock — a full page only keeps the
                // towns with the most room, so absence is not proof it closed.
                try { seen = await QueryPublicTowns(); }
                catch (Exception e) { Log("list check: " + e.Message); }
                var match = seen != null && seen.towns != null ? seen.towns.FirstOrDefault(t => t.Id == id) : null;
                if (match != null && !Joinable(match))
                {
                    useSnapshot = true;
                    Occupancy(match, out var fullHere, out _, out var fullMax);
                    string why = match.IsLocked ? "That town is closed to new players."
                        : match.HasPassword ? "That town needs a code. Use Join with code."
                        : "That town is full (" + fullHere + " of " + fullMax + " players).";
                    throw new Exception(why);
                }
                await Settle();
                Prepare(RoutePublic, await Ticket());
                if (match != null)
                {
                    Occupancy(match, out var here, out _, out var max);
                    Say("Joining " + TownTitle(match) + " (" + here + " of " + max + " here)…");
                }
                else Say("Joining " + title + "…");
                var s = await MultiplayerService.Instance.JoinSessionByIdAsync(id, JoinOptions());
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
            catch (Exception e)
            {
                var rootEx = e;
                while (rootEx is AggregateException a && a.InnerException != null) rootEx = a.InnerException;
                if (rootEx is SessionException se && se.Error == SessionError.SessionNotFound)
                    Failed("Couldn't join " + title, new Exception("That town just closed. Choose another one."), null);
                else Failed("Couldn't join " + title, e, null);
            }
            finally { if (useSnapshot && seen != null && !InSession) freshPublic = seen; publicListStale = true; busy = false; }
        }

        /// <summary>Play public: join a public town that has room (the busiest one first, so towns fill up), or open a
        /// new public town when none has.  No code involved; private towns are never candidates. The lobby joins a
        /// chosen row instead (<see cref="JoinListed"/>); this remains the quick match.</summary>
        async void PlayPublic()
        {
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

        /// <summary>Join a town by its code: a private town (Play private), or the town a friend is in.</summary>
        async void JoinRelay(string typed)
        {
            if (busy || InSession || Refused()) return;
            var c = new string((typed ?? "").Where(char.IsLetterOrDigit).ToArray()).ToUpperInvariant();
            if (c.Length < 4) { Say("Type the code your friend shared: 6 letters and numbers, like BJ8MHQ.", Problem.BadCode); return; }
            busy = true;
            try
            {
                Say("Signing in to Unity Gaming Services…");
                await SignIn();
                await Settle();
                Prepare(RouteCode, await Ticket());
                Say("Knocking on the door of town " + c + "…");
                ISession s = null;
                for (int attempt = 0; s == null; attempt++)
                {
                    try { s = await MultiplayerService.Instance.JoinSessionByCodeAsync(c, JoinOptions()); }
                    catch (SessionException e) when (e.Error == SessionError.SessionConflict && attempt < 6)
                    {
                        // our last visit (a crash or a dropped connection) is still on the member list until the host
                        // notices it is gone and clears it (see Dropped): wait a moment and knock again
                        Log("join: " + e.Message + " (attempt " + (attempt + 1) + ")");
                        Say("Your last visit to this town is still being closed. Trying again…");
                        await Task.Delay(5000);
                        if (!busy) return;
                    }
                }
                if (!net.IsConnectedClient) { var why = net.DisconnectReason; await LeaveQuietly(s); throw new Exception(string.IsNullOrEmpty(why) ? "Its host didn't answer: they may have just left, or a firewall is blocking the game." : why); }
                Attach(s);
                Began(false);
            }
            catch (Exception e) { Failed("Couldn't join " + c, e, c); }
            finally { busy = false; }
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

        void Failed(string what, Exception e, string typedCode)
        {
            Debug.LogWarning("SidOnline: " + what + ": " + e);
            var why = Explain(e, typedCode, out var msg);
            Say(what + ". " + msg, why);
            if (!lobby) SidHUD.I?.Toast(what + ". " + msg, SidUI.Coral, 6);      // started from the friends list
            if (!InSession) { HideBadge(); access = Access.None; }
        }

        /// <summary>What went wrong, in words a player can act on: a code no town uses, a full town, no connection to
        /// Unity's services, and so on.  Multiplayer Services reports most of these as a SessionException whose message
        /// comes from Lobby ("...session is full", "...not found"); the host's own refusals arrive as Netcode reasons.</summary>
        static Problem Explain(Exception e, string typedCode, out string message)
        {
            while (e is AggregateException a && a.InnerException != null) e = a.InnerException;
            var raw = e.Message ?? "";
            var error = e is SessionException se ? se.Error : SessionError.None;
            bool Says(string s) => raw.IndexOf(s, StringComparison.OrdinalIgnoreCase) >= 0;
            var problem = Classify(raw);
            if (problem == Problem.Full) message = Says("That town is full") ? raw : "That town is full. Try again in a little while, or ask someone inside to make room.";
            else if (problem != Problem.Other) message = raw;              // the host's own reasons read well already
            else if (typedCode != null && (error == SessionError.SessionNotFound || Says("not found") || Says("join code") || Says("invalid code")))
            { problem = Problem.BadCode; message = "No town uses the code " + typedCode + ". Check it with your friend (6 letters and numbers) and try again."; }
            else if (error == SessionError.RateLimitExceeded || Says("too many requests") || Says("rate limit"))
            { problem = Problem.Busy; message = "Too many tries in a row. Wait a few seconds, then try again."; }
            else if (error == SessionError.NetworkSetupFailed || error == SessionError.NetworkManagerStartFailed || error == SessionError.AllocationNotFound)
            { problem = Problem.Offline; message = "Couldn't connect to that town: its host may have just left, or your connection dropped. Try again."; }
            else if (e is RequestFailedException rf && (rf.ErrorCode == CommonErrorCodes.TransportError || rf.ErrorCode == CommonErrorCodes.Timeout || rf.ErrorCode == CommonErrorCodes.ServiceUnavailable)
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
            // Entering a town is a transition into play, not a return to the title (which leaves the session).
            if (SidGame.I && !SidGame.I.Started) SidGame.I.SetMode(SidGame.GameMode.Cutscene);
            CloseLobby();
            status = ""; problem = Problem.None;
            hosting = asHost; arrivalPending = !asHost; arrivalDeadline = -1;
            Log((asHost ? "hosting" : "joined") + " (" + kind + ", " + access + ", " + capacity + " players) code " + code + " as client " + net.LocalClientId);
            if (SidGame.I && !SidGame.I.Started)
            {
                if (SidSave.HasSave) SidGame.I.Continue(); else SidGame.I.NewGame(SidSave.Settings.playerName, new SidLook());
            }
            string town = access == Access.Public ? "a public town" : access == Access.Private ? "a private town" : "an online town";
            // the same words for whoever opened the town: players aren't told who hosts it
            SidChat.Note("You joined " + town + ". Press T to chat, hold V to talk to players nearby, Tab to see who's here.");
            if (asHost) StartCoroutine(Welcome());
        }

        /// <summary>The first player in a town gets the same welcome a visitor gets on arrival.</summary>
        IEnumerator Welcome()
        {
            while (InSession && SidGame.I && !SidGame.I.Started) yield return null;
            yield return new WaitForSecondsRealtime(2.5f);
            if (!InSession) yield break;
            SidHUD.I?.Toast(access == Access.Lan ? "You're in a same-network town: friends on your Wi-Fi or LAN find it under Play together." : "Welcome to " + (access == Access.Public ? "a public town" : "your private town") + "! Press Tab to see who's here" + (access == Access.Private ? " and the code for friends." : "."), SidUI.Sea, 7);
        }

        void Update()
        {
            MigrationTick();
            if (kind == Link.None) { if (badge) HideBadge(); verified.Clear(); SidLanBeacon.StopAnnouncing(); return; }
            CheckVisitors();
            AnnounceLan();
            var g = SidGame.I;
            if (arrivalPending && g && g.Started && g.Mode == SidGame.GameMode.Play)
            {
                if (arrivalDeadline < 0) arrivalDeadline = Time.unscaledTime + 8f;
                var host = SidNetPlayer.Host;
                if (host && host.Visible)
                {
                    arrivalPending = false;
                    if (host.Current.Has(SidNetPlayer.Interior)) SidHUD.I?.Toast("You've arrived in town! Press Tab to see who's here.", SidUI.Coral, 6);
                    else ArriveBeside(host);
                }
                else if (Time.unscaledTime > arrivalDeadline) arrivalPending = false;
            }
        }

        static readonly int GroundMask = ~((1 << 2) | (1 << 4) | (1 << 8));
        /// <summary>A visitor arrives on the pavement next to the host, facing them.</summary>
        void ArriveBeside(SidNetPlayer host)
        {
            var t = host.transform; var hp = t.position;
            var right = t.right; var back = -t.forward;
            var tries = new[] { right * 1.5f, -right * 1.5f, back * 1.6f, t.forward * 1.6f, right * 2.6f, -right * 2.6f };
            int first = (int)(net.LocalClientId % (ulong)tries.Length);
            var pos = hp + Vector3.up * 0.05f;
            for (int k = 0; k < tries.Length; k++)
            {
                var c = hp + tries[(first + k) % tries.Length];
                if (!Physics.Raycast(c + Vector3.up * 1.6f, Vector3.down, out var hit, 3.5f, GroundMask, QueryTriggerInteraction.Ignore) || hit.normal.y < 0.8f) continue;
                if (Physics.CheckCapsule(hit.point + Vector3.up * 0.4f, hit.point + Vector3.up * 1.45f, 0.28f, GroundMask, QueryTriggerInteraction.Ignore)) continue;
                pos = hit.point + Vector3.up * 0.05f; break;
            }
            var face = hp - pos; face.y = 0;
            float yaw = face.sqrMagnitude > 0.01f ? Quaternion.LookRotation(face).eulerAngles.y : t.eulerAngles.y;
            SidGame.I.PlaceAt(new SidSpawn { pos = pos, yaw = yaw });
            Log("arrived beside " + host.PlayerName + " at " + pos.ToString("0.0"));
            SidHUD.I?.Toast("You've arrived in town! Press Tab to see who's here.", SidUI.Coral, 5);
        }

        /// <summary>Removes a leftover town badge (the badge was replaced by the Tab panel, SidTownPanel).</summary>
        void HideBadge() { if (badge) Destroy(badge); badge = null; }

        // ------------------------------------------------------------ chat (T)
        /// <summary>The chat box (SidChat); the T key reaches it through SidNet.OpenChat.</summary>
        public static void OpenChat() => SidChat.Open();
    }
}
