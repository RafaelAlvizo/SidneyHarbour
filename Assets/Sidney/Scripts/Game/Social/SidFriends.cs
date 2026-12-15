using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Networking;
using D = System.Collections.Generic.Dictionary<string, object>;

namespace SidneyHarbor.Game
{
    /// <summary>Friends for the signed-in account, kept on the server so they're there on any computer: find players by
    /// nametag, send / accept / decline / cancel friend requests, remove and block, and see who is online.  While you're
    /// signed in the game says you're here every minute (presence: where you are, and your session code when friends can
    /// join you) and checks for news every half minute (every ten seconds while the People window is open): new requests,
    /// accepted ones, friends coming online.  A friend counts as online while their presence is under 2½ minutes old,
    /// so a game that crashed or lost its connection drops off by itself.  Needs an account; automated runs have none.</summary>
    public class SidFriends : MonoBehaviour
    {
        public enum Relation { None, Friend, Sent, Received, Blocked, Me }
        public sealed class Person
        {
            public string uid = "", name = "", where = "", code = "", town = "";
            public string presenceName;       // the nametag their presence last showed (newer than a saved one)
            public long since, lastSeen;      // ms since 1970, server clock
            public bool online;
        }

        public static SidFriends I;
        public const float HeartbeatSeconds = 60, PollSeconds = 30, PollOpenSeconds = 10;
        public const long OnlineWindowMs = 150000;

        static SidFriendsClient client;
        static bool polling, beating, firstLoad, quitting, toldRequests;
        static float nextPoll, nextBeat;
        static string lastWhere, lastCode, lastTown;
        static readonly HashSet<string> seenIncoming = new HashSet<string>(), wasOnline = new HashSet<string>();
        static readonly Dictionary<string, float> onlineToast = new Dictionary<string, float>();

        /// <summary>Friends can be used now (signed in, online, and the server answered).</summary>
        public static bool Available => client != null && Ready;
        /// <summary>The signed-in account's server lists (town invitations use them too: SidInvites).</summary>
        internal static SidFriendsClient Client => Available ? client : null;
        static bool Ready => !SidAccount.Automated && SidAccount.Current == SidAccount.Status.Ready && !SidAccount.Offline;
        /// <summary>Why friends aren't working ("" when they are).</summary>
        public static string Problem { get; private set; } = "";
        /// <summary>The lists have been read from the server at least once since signing in.</summary>
        public static bool Loaded { get; private set; }
        /// <summary>The lists or someone's presence changed.</summary>
        public static event Action Changed;
        /// <summary>The People window is open: check more often.</summary>
        public static bool Watching;

        public static IEnumerable<Person> Friends => client == null ? Enumerable.Empty<Person>() : client.Friends.Values.OrderByDescending(f => f.online).ThenBy(f => f.name, StringComparer.OrdinalIgnoreCase);
        public static IEnumerable<Person> Incoming => client == null ? Enumerable.Empty<Person>() : client.Incoming.Values.OrderByDescending(p => p.since);
        public static IEnumerable<Person> Outgoing => client == null ? Enumerable.Empty<Person>() : client.Outgoing.Values.OrderByDescending(p => p.since);
        public static IEnumerable<Person> Blocked => client == null ? Enumerable.Empty<Person>() : client.Blocked.Values.OrderBy(p => p.name, StringComparer.OrdinalIgnoreCase);
        public static int OnlineCount => client == null ? 0 : client.Friends.Values.Count(f => f.online);
        public static int RequestCount => client == null ? 0 : client.Incoming.Count;

        public static Relation RelationTo(string uid) => client == null ? Relation.None : client.RelationTo(uid);
        public static bool IsFriend(string uid) => client != null && !string.IsNullOrEmpty(uid) && client.Friends.ContainsKey(uid);
        public static bool IsBlocked(string uid) => client != null && !string.IsNullOrEmpty(uid) && client.Blocked.ContainsKey(uid);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            I = null; client = null; polling = beating = firstLoad = quitting = toldRequests = Watching = false; Loaded = false; Problem = ""; Changed = null; lastToken = null;
            nextPoll = nextBeat = 0; lastWhere = lastCode = lastTown = null; seenIncoming.Clear(); wasOnline.Clear(); onlineToast.Clear();
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (I) return;
            I = new GameObject("Sidney Friends").AddComponent<SidFriends>();
            DontDestroyOnLoad(I.gameObject);
        }

        static void Raise() { try { Changed?.Invoke(); } catch (Exception e) { Debug.LogException(e); } SidSocial.Raise(); }

        // ------------------------------------------------------------ operations (done(null) or a message for the player)
        public static void SendRequest(string uid, string name, Action<string> done) => Run((c, d) => c.Request(uid, name, d), done, "Friend request sent to " + name + ".");
        public static void Accept(string uid, Action<string> done) => Run((c, d) => c.Accept(uid, d), done, null);
        public static void Decline(string uid, Action<string> done) => Run((c, d) => c.Decline(uid, d), done, null);
        public static void Cancel(string uid, Action<string> done) => Run((c, d) => c.Cancel(uid, d), done, null);
        public static void Remove(string uid, Action<string> done) => Run((c, d) => c.Remove(uid, d), done, null);
        public static void Block(string uid, string name, Action<string> done) => Run((c, d) => c.Block(uid, name, d), done, null);
        public static void Unblock(string uid, Action<string> done) => Run((c, d) => c.Unblock(uid, d), done, null);
        public static void Search(string text, Action<List<Person>, string> done)
        {
            if (!Available) { done(null, Why()); return; }
            I.StartCoroutine(client.Search(text, done));
        }
        /// <summary>A player's outfit (look) and nationality, for their portrait and flag on the phone's Friends pages; done(null, null) when
        /// friends aren't available or the profile can't be read.</summary>
        public static void PublicStats(string uid, Action<string, string> done)
        {
            if (!Available || !I) { done(null, null); return; }
            I.StartCoroutine(client.PublicStats(uid, done));
        }
        /// <summary>Check the server now (the People window's refresh, and after a change).</summary>
        public static void Refresh() => nextPoll = 0;

        static string Why() => SidAccount.Automated ? "Friends need an account (automated runs have none)."
            : !SidAccount.SignedIn ? "Sign in with an account to have friends."
            : SidAccount.Offline ? SidFirebase.Friendly(new SidFirebase.Reply { error = "NETWORK" })
            : !string.IsNullOrEmpty(Problem) ? Problem : "Friends are still loading...";

        static void Run(Func<SidFriendsClient, Action<string>, IEnumerator> op, Action<string> done, string toast)
        {
            if (!Available || !I) { done?.Invoke(Why()); return; }
            I.StartCoroutine(I.RunOp(client, op, done, toast));
        }
        IEnumerator RunOp(SidFriendsClient c, Func<SidFriendsClient, Action<string>, IEnumerator> op, Action<string> done, string toast)
        {
            string err = null; bool finished = false;
            yield return op(c, e => { err = e; finished = true; });
            if (!finished) err = "Something went wrong. Please try again.";
            if (err == null && toast != null) SidHUD.I?.Toast(toast, SidUI.Sea, 3);
            if (err == null) foreach (var p in c.Incoming.Keys) seenIncoming.Add(p);
            Raise();
            nextPoll = Mathf.Min(nextPoll, Time.unscaledTime + 2);
            done?.Invoke(err);
        }

        /// <summary>The account is being deleted: the paths to clear along with it (SidAccount.DeleteRoutine).</summary>
        internal static D CleanupPatch(string uid) => client != null && client.Uid == uid ? client.CleanupPatch()
            : new D { { "social/" + uid, null }, { "presence/" + uid, null } };

        // ------------------------------------------------------------ keeping up to date
        void Update()
        {
            bool ready = Ready && !string.IsNullOrEmpty(SidAccount.Uid);
            if (ready && (client == null || client.Uid != SidAccount.Uid))
            {
                client = new SidFriendsClient(SidAccount.Uid, SidAccount.Nametag, SidAccount.Token, this);
                Loaded = false; firstLoad = true; Problem = ""; nextPoll = nextBeat = 0; lastWhere = lastCode = lastTown = null;
                seenIncoming.Clear(); wasOnline.Clear();
                Raise();
            }
            else if (!ready && client != null)
            {
                if (!SidAccount.Offline && SidAccount.SignedIn) StartCoroutine(client.WritePresence(false, "", "", e => { }));   // signed out: say goodbye
                client = null; Loaded = false; Raise();
            }
            if (client == null) return;
            client.Name = SidAccount.Nametag;
            // requests that came in while you were on the title screen: say so once you're in town
            if (Loaded && !toldRequests && SidGame.I && SidGame.I.Started && SidGame.I.Mode == SidGame.GameMode.Play)
            {
                toldRequests = true;
                if (RequestCount > 0) SidHUD.I?.Toast(RequestCount == 1 ? "You have a friend request · P to answer" : "You have " + RequestCount + " friend requests · P to answer", SidUI.Coral, 6);
            }
            var where = Where(out var code);
            var town = Town();
            string townSig = town.key + "/" + town.players + "/" + town.capacity;
            if (where != lastWhere || code != lastCode || townSig != lastTown) nextBeat = Mathf.Min(nextBeat, Time.unscaledTime + 1);
            if (!beating && Time.unscaledTime >= nextBeat) StartCoroutine(Beat(where, code, town, townSig));
            if (!polling && Time.unscaledTime >= nextPoll) StartCoroutine(Poll());
        }

        IEnumerator Beat(string where, string code, (string key, int players, int capacity) town, string townSig)
        {
            beating = true; var c = client;
            string err = null;
            yield return c.WritePresence(true, where, code, town, e => err = e);
            if (err == null) { lastWhere = where; lastCode = code; lastTown = townSig; }
            nextBeat = Time.unscaledTime + (err == null ? HeartbeatSeconds : 20);
            beating = false;
        }

        /// <summary>Everything the window shows, to redraw only when something changed.</summary>
        static string Signature(SidFriendsClient c)
        {
            var sb = new System.Text.StringBuilder();
            foreach (var set in new[] { c.Friends, c.Incoming, c.Outgoing, c.Blocked })
            {
                foreach (var p in set.Values.OrderBy(p => p.uid, StringComparer.Ordinal)) sb.Append(p.uid).Append(p.name).Append(p.online).Append(p.where).Append(p.code).Append(';');
                sb.Append('|');
            }
            return sb.ToString();
        }

        IEnumerator Poll()
        {
            polling = true; var c = client;
            string err = null, before = Signature(c), problem = Problem; bool wasLoaded = Loaded;
            yield return c.Load(e => err = e);
            if (c != client) { polling = false; yield break; }          // signed out meanwhile
            if (err != null)
            {
                Problem = c.RulesMissing ? SidFriendsClient.RulesMessage : err;
                nextPoll = Time.unscaledTime + (c.RulesMissing ? 120 : 20);
                polling = false; Raise(); yield break;
            }
            Problem = "";
            yield return c.LoadPresence(e => { });
            if (c != client) { polling = false; yield break; }
            Announce(c);
            Loaded = true; firstLoad = false;
            nextPoll = Time.unscaledTime + (Watching ? PollOpenSeconds : PollSeconds);
            polling = false;
            if (!wasLoaded || problem != Problem || before != Signature(c)) Raise();
        }

        /// <summary>Tell the player what's new since the last check.</summary>
        void Announce(SidFriendsClient c)
        {
            bool playing = SidGame.I && SidGame.I.Started;
            var fresh = c.Incoming.Values.Where(p => !seenIncoming.Contains(p.uid)).ToList();
            if (firstLoad)
            {
                if (fresh.Count > 0 && playing) toldRequests = true;
                if (fresh.Count > 0 && playing) SidHUD.I?.Toast(fresh.Count == 1 ? fresh[0].name + " sent you a friend request · P to answer" : "You have " + fresh.Count + " friend requests · P to answer", SidUI.Coral, 6);
            }
            else
            {
                foreach (var p in fresh) { SidHUD.I?.Toast(p.name + " sent you a friend request · P to answer", SidUI.Coral, 6); SidAudio.Play("chat", 0.5f, true); }
                foreach (var f in c.Friends.Values)
                {
                    if (!f.online || wasOnline.Contains(f.uid)) continue;
                    if (onlineToast.TryGetValue(f.uid, out var t) && Time.unscaledTime - t < 600) continue;
                    onlineToast[f.uid] = Time.unscaledTime;
                    if (playing) SidHUD.I?.Toast(f.name + " is online" + (string.IsNullOrEmpty(f.code) ? "" : " and hosting: join from People (P)"), SidUI.Sea, 4);
                }
            }
            foreach (var p in c.Incoming.Keys) seenIncoming.Add(p);
            wasOnline.Clear(); foreach (var f in c.Friends.Values) if (f.online) wasOnline.Add(f.uid);
            if (firstLoad) foreach (var f in c.Friends.Values) if (f.online) onlineToast[f.uid] = Time.unscaledTime;
        }

        /// <summary>What friends see beside your name, and the session code they can join with (only when there's room).</summary>
        static string Where(out string code)
        {
            code = "";
            var g = SidGame.I;
            if (SidOnline.InSession)
            {
                if (SidOnline.Kind == SidOnline.Link.Relay && SidNetPlayer.All.Count < SidOnline.MaxPlayers) code = SidOnline.Code ?? "";
                // who hosts is never shown: a town passes from player to player (SidOnline host migration)
                return SidOnline.IsPublic ? "In a public town" : "In an online town";
            }
            return g && g.Started ? "Playing in their own town" : "On the title screen";
        }

        /// <summary>The online town we're in, for friends checking an invitation from us: a key made from its code (the
        /// code itself is only published while there's room), how many are in it and its size.</summary>
        static (string key, int players, int capacity) Town()
        {
            if (!SidOnline.InSession || SidOnline.Kind != SidOnline.Link.Relay) return ("", 0, 0);
            return (SidInvites.TownKey(SidOnline.Code), SidOnline.PlayerCount, SidOnline.MaxPlayers);
        }

        // the game is closing: a last presence write that says we've gone (best effort, at most 1.5 s)
        void OnApplicationQuit()
        {
            quitting = true;
            var c = client;
            if (c == null || !Ready || !SidFirebase.Configured) return;
            try
            {
                var body = SidFirebase.Json(new D { { "online", false }, { "at", SidFirebase.ServerTime } });
                string url = SidFirebase.Cfg.databaseURL + "/" + SidFirebase.Root + "/presence/" + SidFirebase.Seg(c.Uid) + ".json?auth=" + Uri.EscapeDataString(lastToken ?? "");
                if (string.IsNullOrEmpty(lastToken)) return;
                using (var req = new UnityWebRequest(url, "PATCH"))
                {
                    req.uploadHandler = new UploadHandlerRaw(System.Text.Encoding.UTF8.GetBytes(body));
                    req.SetRequestHeader("Content-Type", "application/json");
                    req.downloadHandler = new DownloadHandlerBuffer();
                    req.timeout = 2;
                    var op = req.SendWebRequest();
                    var until = DateTime.UtcNow.AddMilliseconds(1500);
                    while (!op.isDone && DateTime.UtcNow < until) System.Threading.Thread.Sleep(10);
                }
            }
            catch (Exception e) { Debug.LogWarning("friends: goodbye not sent (" + e.Message + ")"); }
        }

        // the quit handler can't wait for a token refresh, so keep the latest one at hand
        static string lastToken;
        IEnumerator KeepToken()
        {
            while (true)
            {
                if (client != null && Ready && !quitting) yield return SidAccount.Token((t, e) => { if (t != null) lastToken = t; });
                yield return new WaitForSecondsRealtime(string.IsNullOrEmpty(lastToken) ? 5 : 240);
            }
        }
        void Start() => StartCoroutine(KeepToken());
    }
}
