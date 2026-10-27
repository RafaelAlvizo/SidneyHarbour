using System;
using System.Collections;
using System.Collections.Generic;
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
    /// Host and join with a short session code through Unity Multiplayer Services (Relay: no port forwarding), or
    /// directly by IP on a LAN.  The host is the server; every machine keeps its own SidPlayer, camera and save, and
    /// a SidNetPlayer per player shows the others.  The host's clock and weather are everyone's.  Nothing here runs
    /// until the lobby is opened (or an -sidneyOnline* flag is passed), so single player is untouched.</summary>
    public class SidOnline : MonoBehaviour
    {
        public static SidOnline I;
        public const int MaxPlayers = 3;
        public const ushort DefaultPort = 7777;
        /// <summary>Sent with every connection request; bump it whenever SidNetPlayer's synced data changes so an
        /// older build is turned away with a clear reason instead of misreading the newer one.</summary>
        public const string Protocol = "SidneyOnline/4";      // 2: shared cars, seats and car security; 3: host-checked chat, proximity voice, account ids; 4: sleeping together; server-validated houses, access and visitor permissions
        public enum Link { None, Relay, Direct }

        public static Link Kind => I ? I.kind : Link.None;
        public static bool InSession => I && I.kind != Link.None && I.net && I.net.IsListening;
        public static bool IsHost => InSession && I.net.IsServer;
        /// <summary>What friends type to join: the Relay session code, or the host's LAN address.</summary>
        public static string Code => I ? I.code : null;
        public static NetworkManager Net => I ? I.net : null;
        /// <summary>Session codes need this build linked to a Unity Cloud project (ProjectSettings cloudProjectId)
        /// with Relay and Lobby enabled; LAN play works without it.</summary>
        public static bool RelayAvailable => !string.IsNullOrEmpty(Application.cloudProjectId);

        NetworkManager net; UnityTransport transport; ISession session;
        Link kind; string code; bool busy, hosting, arrivalPending; float arrivalDeadline;
        GameObject lobby, badge; Text statusLabel, badgeText; string status = "";
        static Mutex profileLock;

        static SidOnline Ensure()
        {
            if (!I) { I = new GameObject("Sidney Online").AddComponent<SidOnline>(); DontDestroyOnLoad(I.gameObject); }
            return I;
        }

        void Awake() { SidGame.OnModeChanged += ModeChanged; }
        void OnDestroy() { SidGame.OnModeChanged -= ModeChanged; if (I == this) I = null; }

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

        /// <summary>-sidneyOnlineHost | -sidneyOnlineJoin CODE | -sidneyOnlineHostLan [port] | -sidneyOnlineJoinLan IP[:port],
        /// with -sidneyOnlineName NAME: skip the lobby once the title screen is up.</summary>
        IEnumerator AutoStart()
        {
            while (!SidGame.I) yield return null;
            yield return new WaitForSecondsRealtime(1.5f);
            var name = Arg("-sidneyOnlineName");
            if (!string.IsNullOrEmpty(name)) SidSave.Settings.playerName = name;
            string v;
            if (!string.IsNullOrEmpty(v = Arg("-sidneyOnlineJoin"))) JoinRelay(v);
            else if (Arg("-sidneyOnlineHost") != null) HostRelay();
            else if ((v = Arg("-sidneyOnlineHostLan")) != null) HostDirect(ushort.TryParse(v, out var port) ? port : DefaultPort);
            else if (!string.IsNullOrEmpty(v = Arg("-sidneyOnlineJoinLan"))) JoinDirect(v);
        }

        // ------------------------------------------------------------ lobby
        public static void ShowLobby()
        {
            Ensure();
            if (I.lobby && I.lobby.activeSelf) return;
            if (InSession) { I.Say("You're already in a session: " + Code); }
            var body = SidUI.Modal("Play together", out var root, 1060, 900, "Up to " + MaxPlayers + " players in one Sidney · everyone keeps their own save", SidWindows.CloseTop);
            I.lobby = root;
            SidWindows.Track(root);                        // Esc closes the lobby too
            var col = SidUI.VStack(body, 12); col.Fill();
            SidUI.Label(col, "<b>Online</b> — host, then share the code. Friends anywhere type it in to join (Unity Relay, no port forwarding).", 22, SidUI.Body, SidUI.InkSoft).rectTransform.Size(0, 62);
            var hostButton = SidUI.Button(col, "Host an online session", () => I.HostRelay(), SidUI.Style.Primary, 26, 0, 64);
            var codeRow = SidUI.HStack(col, 12); codeRow.Size(0, 62);
            var codeField = Field(codeRow, "Session code", 420);
            codeField.characterLimit = 16;
            var joinButton = SidUI.Button(codeRow, "Join with code", () => I.JoinRelay(codeField.text), SidUI.Style.Primary, 24, 280, 60);
            if (!RelayAvailable)
            {
                hostButton.interactable = joinButton.interactable = codeField.interactable = false;
                foreach (var g in new[] { hostButton.gameObject, codeRow.gameObject }) g.AddComponent<CanvasGroup>().alpha = 0.4f;   // look unavailable too
                SidUI.Label(col, "Session codes need this build linked to a Unity Cloud project with Relay enabled (see Docs/ONLINE.md). Same-network play below works now.", 19, SidUI.Body, SidUI.Coral).rectTransform.Size(0, 52);
            }
            SidUI.Label(col, "<b>Same network</b> — host on your Wi-Fi or LAN, or join the host's IP address (UDP port " + DefaultPort + ").", 22, SidUI.Body, SidUI.InkSoft).rectTransform.Size(0, 62);
            SidUI.Button(col, "Host on this network", () => I.HostDirect(DefaultPort), SidUI.Style.Secondary, 24, 0, 60);
            var ipRow = SidUI.HStack(col, 12); ipRow.Size(0, 62);
            var ipField = Field(ipRow, "Host IP, e.g. 192.168.1.20", 420);
            SidUI.Button(ipRow, "Join by IP", () => I.JoinDirect(ipField.text), SidUI.Style.Secondary, 24, 280, 60);
            I.statusLabel = SidUI.Label(col, I.status, 22, SidUI.Bold, SidUI.Sea);
            I.statusLabel.rectTransform.Size(0, 58);
            SidUI.Button(col, "Classic co-op (older builds)", () => { I.CloseLobby(); SidNet.ShowLobby(); }, SidUI.Style.Ghost, 20, 0, 50);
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
            lobby = null; statusLabel = null;
        }

        void Say(string s)
        {
            status = s; Log(s);
            if (statusLabel) statusLabel.text = s;
        }

        // ------------------------------------------------------------ network manager
        /// <summary>The Netcode manager is made on first use (no scene changes): host-authoritative, scene management
        /// off (everyone already has the town loaded), the player prefab from Resources.</summary>
        void Prepare()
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
                net.OnClientStopped += _ => Ended(net.DisconnectReason);
                net.OnTransportFailure += () => Log("transport failure");
            }
            net.NetworkConfig.ConnectionData = Encoding.UTF8.GetBytes(Protocol);
        }

        void Approve(NetworkManager.ConnectionApprovalRequest req, NetworkManager.ConnectionApprovalResponse res)
        {
            bool self = req.ClientNetworkId == NetworkManager.ServerClientId;
            string payload = req.Payload != null ? Encoding.UTF8.GetString(req.Payload) : "";
            res.CreatePlayerObject = true;
            if (!self && payload != Protocol) { res.Approved = false; res.Reason = "That town runs a different version of Sidney Harbour (" + payload + " vs " + Protocol + "). Update both games."; }
            else if (!self && net.ConnectedClientsIds.Count >= MaxPlayers) { res.Approved = false; res.Reason = "That town is full (" + MaxPlayers + " players)."; }
            else res.Approved = true;
            Log("approval for client " + req.ClientNetworkId + ": " + (res.Approved ? "ok" : res.Reason));
        }

        void ClientConnected(ulong id)
        {
            Log("client " + id + " connected (local " + net.LocalClientId + ", " + net.ConnectedClientsIds.Count + " in session)");
            if (net.IsServer && id != net.LocalClientId && SidNetPlayer.Local) SidNetPlayer.Local.SendClock();
        }

        /// <summary>Netcode stopped on this machine (we left, the host left, or the connection dropped).</summary>
        void Ended(string reason)
        {
            if (kind == Link.None) return;                 // we left on purpose: Leave already tidied up
            bool wasHost = hosting;
            var s = session; session = null; kind = Link.None; code = null; arrivalPending = false;
            if (s != null) _ = LeaveQuietly(s);
            HideBadge();
            Log("session ended: " + reason);
            SidChat.Note(wasHost ? "Your online session closed." : "The online session ended.");
            // our own reasons (a full town, another version) read well; Netcode's generic ones ("[Disconnect Event]...") don't
            bool plain = !string.IsNullOrEmpty(reason) && !reason.StartsWith("[");
            string why = plain ? reason : wasHost ? "the session closed" : "the host left or the connection dropped";
            if (SidGame.I && SidGame.I.Started) SidHUD.I?.Toast((wasHost ? "Your online session closed" : "The online session ended: " + why) + ". You're playing on your own now.", SidUI.Coral, 6);
            else Say("Couldn't join: " + (plain ? reason : "no town answered (check the code or address, and that the host is still playing)"));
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
            me.session = null; me.kind = Link.None; me.code = null; me.arrivalPending = false;
            me.HideBadge();
            Log("leaving the session");
            SidChat.Note("You left the online session.");
            if (s != null) _ = LeaveQuietly(s);              // Multiplayer Services shuts Netcode down itself
            else if (me.net && me.net.IsListening) me.net.Shutdown();
            SidHUD.I?.Toast("You left the online session.", SidUI.Sea, 3);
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

        async void HostRelay()
        {
            if (busy || InSession) return;
            busy = true;
            try
            {
                Say("Signing in to Unity Gaming Services…");
                await SignIn();
                Prepare();
                Say("Opening your town to friends…");
                var name = (SidSave.Settings.playerName ?? "Sidney").Trim();
                var options = new SessionOptions { MaxPlayers = MaxPlayers, IsPrivate = true, Name = (name.Length > 0 ? name : "Sidney") + "'s Sidney" }.WithRelayNetwork();
                var s = await MultiplayerService.Instance.CreateSessionAsync(options);
                Attach(s);
                Began(true);
            }
            catch (Exception e) { Failed("Couldn't host", e); }
            finally { busy = false; }
        }

        async void JoinRelay(string typed)
        {
            if (busy || InSession) return;
            var c = new string((typed ?? "").Where(char.IsLetterOrDigit).ToArray()).ToUpperInvariant();
            if (c.Length < 4) { Say("Type the code your friend shared."); return; }
            busy = true;
            try
            {
                Say("Signing in to Unity Gaming Services…");
                await SignIn();
                Prepare();
                Say("Knocking on the door of session " + c + "…");
                ISession s = null;
                for (int attempt = 0; s == null; attempt++)
                {
                    try { s = await MultiplayerService.Instance.JoinSessionByCodeAsync(c); }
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
                if (!net.IsConnectedClient) { var why = net.DisconnectReason; await LeaveQuietly(s); throw new Exception(string.IsNullOrEmpty(why) ? "the host didn't answer" : why); }
                Attach(s);
                Began(false);
            }
            catch (Exception e) { Failed("Couldn't join " + c, e); }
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
            s.RemovedFromSession += () => { if (session == s) Ended("you were removed from the session"); };
            s.Deleted += () => { if (session == s) Ended("the host closed the session"); };
            Log("session " + s.Id + " code " + s.Code + (s.IsHost ? " (host)" : ""));
        }

        // ------------------------------------------------------------ LAN / direct IP
        void HostDirect(ushort port)
        {
            if (busy || InSession) return;
            try
            {
                Prepare();
                // listen on every network card (-sidneyOnlineListen 127.0.0.1 keeps a local test off the network)
                var listen = Arg("-sidneyOnlineListen");
                transport.SetConnectionData("127.0.0.1", port, string.IsNullOrEmpty(listen) ? "0.0.0.0" : listen);
                if (!net.StartHost()) throw new Exception("port " + port + " is busy (is another copy hosting?)");
                kind = Link.Direct; code = LanAddress() + (port != DefaultPort ? ":" + port : "");
                Began(true);
            }
            catch (Exception e) { if (net && net.IsListening) net.Shutdown(); kind = Link.None; Failed("Couldn't host", e); }
        }

        void JoinDirect(string typed)
        {
            if (busy || InSession) return;
            var text = (typed ?? "").Trim();
            ushort port = DefaultPort; string host = text;
            int colon = text.LastIndexOf(':');
            if (colon > 0 && ushort.TryParse(text.Substring(colon + 1), out var p)) { port = p; host = text.Substring(0, colon); }
            if (!IPAddress.TryParse(host, out var ip))
            {
                try { ip = Dns.GetHostAddresses(host).FirstOrDefault(a => a.AddressFamily == AddressFamily.InterNetwork); } catch { ip = null; }
                if (ip == null) { Say("That doesn't look like an address. Ask the host for the IP shown at the top of their screen."); return; }
            }
            try
            {
                Prepare();
                transport.SetConnectionData(ip.ToString(), port);
                if (!net.StartClient()) throw new Exception("Netcode refused to start");
                kind = Link.Direct; code = ip + (port != DefaultPort ? ":" + port : "");
                StartCoroutine(WaitForDirect());
            }
            catch (Exception e) { kind = Link.None; Failed("Couldn't join", e); }
        }

        IEnumerator WaitForDirect()
        {
            busy = true;
            Say("Knocking on the door at " + code + "…");
            while (kind == Link.Direct && net.IsListening && !net.IsConnectedClient) yield return null;
            busy = false;
            if (kind == Link.Direct && net.IsConnectedClient) Began(false);
            else if (kind == Link.Direct) Ended("no town answered at " + code);      // Ended has usually said so already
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

        void Failed(string what, Exception e)
        {
            Debug.LogWarning("SidOnline: " + what + ": " + e);
            var msg = e is AggregateException a && a.InnerException != null ? a.InnerException.Message : e.Message;
            Say(what + ": " + msg);
            if (!lobby) SidHUD.I?.Toast(what + ": " + msg, SidUI.Coral, 6);      // started from the friends list
            if (!InSession) HideBadge();
        }

        // ------------------------------------------------------------ in town
        /// <summary>The session is up: close the lobby and step into town (your own save, or a new life).</summary>
        void Began(bool asHost)
        {
            // Entering a town is a transition into play, not a return to the title (which leaves the session).
            if (SidGame.I && !SidGame.I.Started) SidGame.I.SetMode(SidGame.GameMode.Cutscene);
            CloseLobby();
            status = "";
            hosting = asHost; arrivalPending = !asHost; arrivalDeadline = -1;
            Log((asHost ? "hosting" : "joined") + " (" + kind + ") code " + code + " as client " + net.LocalClientId);
            if (SidGame.I && !SidGame.I.Started)
            {
                if (SidSave.HasSave) SidGame.I.Continue(); else SidGame.I.NewGame(SidSave.Settings.playerName, new SidLook());
            }
            ShowBadge();
            SidChat.Note(asHost ? "You opened your town. Press T to chat; hold V to talk to players nearby." : "You joined an online town. Press T to chat; hold V to talk to players nearby.");
            if (asHost) StartCoroutine(HostWelcome());
        }

        IEnumerator HostWelcome()
        {
            while (InSession && SidGame.I && !SidGame.I.Started) yield return null;
            yield return new WaitForSecondsRealtime(2.5f);
            if (InSession) SidHUD.I?.Toast(kind == Link.Relay ? "Your town is open! Friends join with code " + code + " (Esc, then click the badge to copy it)." : "Your town is open on this network: friends join " + code + ".", SidUI.Sea, 8);
        }

        void Update()
        {
            if (kind == Link.None) { if (badge) HideBadge(); return; }
            var g = SidGame.I;
            if (arrivalPending && g && g.Started && g.Mode == SidGame.GameMode.Play)
            {
                if (arrivalDeadline < 0) arrivalDeadline = Time.unscaledTime + 8f;
                var host = SidNetPlayer.Host;
                if (host && host.Visible)
                {
                    arrivalPending = false;
                    if (host.Current.Has(SidNetPlayer.Interior)) SidHUD.I?.Toast(host.PlayerName + " is indoors right now. You'll see them when they step outside.", SidUI.Sea, 6);
                    else ArriveBeside(host);
                }
                else if (Time.unscaledTime > arrivalDeadline) arrivalPending = false;
            }
            if (badge)
            {
                bool show = g && g.Started && (g.Mode == SidGame.GameMode.Play || g.Mode == SidGame.GameMode.Paused);
                if (badge.activeSelf != show) badge.SetActive(show);
                // above the pause menu's shade, so it can be clicked there (the cursor is locked while playing)
                if (show && g.Mode == SidGame.GameMode.Paused && badge.transform.GetSiblingIndex() != badge.transform.parent.childCount - 1) badge.transform.SetAsLastSibling();
                if (show && badgeText) badgeText.text = (kind == Link.Relay ? "Online · code " : "Same network · ") + code + " · " + SidNetPlayer.All.Count + "/" + MaxPlayers + " here";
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
            SidHUD.I?.Toast("You've arrived in " + host.PlayerName + "'s town!", SidUI.Coral, 5);
        }

        void ShowBadge()
        {
            if (badge) return;
            var b = SidUI.Button(SidUI.RootRT, "", () =>
            {
                GUIUtility.systemCopyBuffer = code ?? "";
                SidHUD.I?.Toast("Copied " + code + " — paste it to your friends.", SidUI.Sea, 3);
            }, SidUI.Style.Secondary, 20, 560, 50);
            badge = b.gameObject; badge.name = "Online badge";
            var le = badge.GetComponent<LayoutElement>(); if (le) le.ignoreLayout = true;
            ((RectTransform)badge.transform).At(new Vector2(0.5f, 1), new Vector2(0, -30), new Vector2(560, 50));
            badgeText = badge.GetComponentInChildren<Text>();
            badge.SetActive(false);
        }
        void HideBadge() { if (badge) Destroy(badge); badge = null; badgeText = null; }

        // ------------------------------------------------------------ chat (T)
        /// <summary>The chat box (SidChat); the T key reaches it through SidNet.OpenChat.</summary>
        public static void OpenChat() => SidChat.Open();
    }
}
