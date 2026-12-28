using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using UnityEngine;
using D = System.Collections.Generic.Dictionary<string, object>;

namespace SidneyHarbor.Game
{
    /// <summary>Town invitations: invite friends to the online town you're in, and they join with one click instead of a
    /// code.  An invitation sits on the server beside friend requests (social/&lt;to&gt;/invites/&lt;from&gt;, with the
    /// sender's copy in social/&lt;from&gt;/invited/&lt;to&gt;: SidFriendsClient) and carries the town's code, which neither
    /// player sees or types.  It is good for <see cref="LifetimeMs"/>, and only while its sender is still in that town and
    /// the town has room.  Accepting checks the invitation on the server (still there, the same one) and the sender's
    /// presence (online, in that town by <see cref="TownKey"/>, not full) before joining (SidOnline.JoinInvite); the
    /// host's approval and Lobby still have the last word on room.  Leaving a town takes your invitations to it back;
    /// you can't invite more friends than the town has room for.  Checked every <see cref="PollSeconds"/> while signed
    /// in.  Drawn by SidInviteView (the banner, the invitation window, Invite friends).</summary>
    public class SidInvites : MonoBehaviour
    {
        public sealed class Invite
        {
            /// <summary>Incoming: <see cref="from"/> sent it and <see cref="name"/> is their nametag.  Outgoing (our copy):
            /// <see cref="to"/> received it and <see cref="name"/> is theirs; <see cref="answer"/> is what they chose.</summary>
            public string from = "", to = "", name = "", code = "", access = "", id = "", answer = "";
            public int players, capacity;
            public long at;                    // ms since 1970, server clock
            public long ExpiresAt => at + LifetimeMs;

            internal static Invite From(string key, D e, bool incoming) => new Invite
            {
                from = incoming ? key : "", to = incoming ? "" : key, name = e.S("name"), code = e.S("code"), access = e.S("access"),
                id = e.S("id"), answer = e.S("answer"), players = e.I("players"), capacity = e.I("capacity"),
                at = e.TryGetValue("at", out var a) && a is double ms ? (long)ms : 0,
            };
        }

        /// <summary>A friend's presence as read when an invitation from them is accepted.</summary>
        public sealed class Presence
        {
            public bool online, hasTown;      // hasTown: written by a build (and rules) that publish the town
            public long at;
            public string code = "", town = "";
            public int players, capacity;
        }

        /// <summary>What checking an invitation found.</summary>
        public enum Verdict { Ok, NotFriend, Withdrawn, AlreadyHere, Expired, SenderOffline, SenderLeft, Full }

        public static SidInvites I;
        public const long LifetimeMs = 10 * 60 * 1000;
        public const float PollSeconds = 8;
        /// <summary>Invitations changed (arrived, answered, sent, taken back), or an acceptance started or finished.</summary>
        public static event Action Changed;

        static float nextPoll;
        static bool polling, sending, firstPoll = true;
        static string lastCode, lastUid;
        static readonly HashSet<string> announced = new HashSet<string>(), told = new HashSet<string>(), dismissed = new HashSet<string>();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            I = null; Changed = null; nextPoll = 0; polling = sending = false; firstPoll = true; lastCode = lastUid = null; AcceptingFrom = null;
            announced.Clear(); told.Clear(); dismissed.Clear();
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (I) return;
            var go = new GameObject("Sidney Invites");
            DontDestroyOnLoad(go);
            I = go.AddComponent<SidInvites>();
            go.AddComponent<SidInviteView>();
        }

        static void Raise() { try { Changed?.Invoke(); } catch (Exception e) { Debug.LogException(e); } }
        static SidFriendsClient C => SidFriends.Client;
        static long Now => C != null ? C.ServerNowMs : SidFriendsClient.NowMs;

        // ------------------------------------------------------------ questions
        /// <summary>Invitations to us that can still be answered, newest first: from a friend you haven't blocked, not
        /// expired.</summary>
        public static IEnumerable<Invite> Incoming => C == null || !SidOnline.PlayTogetherAvailable ? Enumerable.Empty<Invite>()      // (SH-088: none are shown while Play Together is closed)
            : C.Invites.Values.Where(Usable).OrderByDescending(i => i.at).ToList();
        public static int IncomingCount => Incoming.Count();
        /// <summary>The newest invitation not put off with Later: the one the banner shows.</summary>
        public static Invite Newest => Incoming.FirstOrDefault(i => !dismissed.Contains(i.id));
        /// <summary>The sender of the invitation being checked or joined right now (null when none is).</summary>
        public static string AcceptingFrom { get; private set; }

        static bool Usable(Invite i) => !string.IsNullOrEmpty(i.code) && Now < i.ExpiresAt && SidFriends.IsFriend(i.from) && !SidSocial.IsBlocked(i.from);

        /// <summary>Our invitation to <paramref name="uid"/> for the town we're in, while it waits for an answer.</summary>
        public static Invite SentTo(string uid)
        {
            if (C == null || string.IsNullOrEmpty(uid) || !C.Invited.TryGetValue(uid, out var i)) return null;
            return Pending(i) ? i : null;
        }
        static bool Pending(Invite i) => string.IsNullOrEmpty(i.answer) && Now < i.ExpiresAt && !string.IsNullOrEmpty(CurrentCode) && i.code == CurrentCode && !InTown(i.to);

        /// <summary>The Relay town we're in (also while it passes to a new host), or null.</summary>
        static string CurrentCode => SidOnline.Kind == SidOnline.Link.Relay ? SidOnline.Code : null;

        /// <summary>That player is in this town with us.</summary>
        public static bool InTown(string uid) => !string.IsNullOrEmpty(uid) && SidNetPlayer.All.Any(p => p && p.IsSpawned && !p.IsOwner && p.AccountId == uid);

        /// <summary>Places left for invitations: the town's size, less who's here and the invitations still waiting.</summary>
        public static int Room => !SidOnline.InSession ? 0 : Mathf.Max(0, SidOnline.MaxPlayers - SidOnline.PlayerCount - WaitingCount);
        public static int WaitingCount => C == null ? 0 : C.Invited.Values.Count(Pending);

        /// <summary>Whether you can invite friends right now; <paramref name="why"/> says why not.</summary>
        public static bool CanInvite(out string why)
        {
            why = null;
            if (!SidOnline.PlayTogetherAvailable) why = SidOnline.PlayTogetherClosedNote;        // SH-088
            else if (SidAccount.Automated || !SidAccount.SignedIn) why = "Sign in with an account to invite friends.";
            else if (C == null) why = string.IsNullOrEmpty(SidFriends.Problem) ? "Friends are still loading..." : SidFriends.Problem;
            else if (!SidOnline.InSession) why = "Open or join an online town first (Play on the title screen), then invite friends to it.";
            else if (SidOnline.Kind != SidOnline.Link.Relay) why = "Invitations are for online towns.";
            return why == null;
        }

        /// <summary>A friend's name as your friends list has it (an invitation's own name could be anything).</summary>
        public static string SenderName(Invite i)
        {
            var f = SidFriends.Friends.FirstOrDefault(p => p.uid == i.from);
            return f != null ? f.name : string.IsNullOrEmpty(i.name) ? "A friend" : i.name;
        }

        /// <summary>"Private town · 3 of 8 players" (as it was when the invitation was sent).</summary>
        public static string Describe(Invite i)
        {
            var kind = i.access == "public" ? "Public town" : "Private town";
            return i.capacity > 0 ? kind + " · " + Mathf.Max(1, i.players) + " of " + i.capacity + " players" : kind;
        }

        /// <summary>"expires in 7 min", "expires in under a minute".</summary>
        public static string ExpiresIn(Invite i)
        {
            long left = i.ExpiresAt - Now;
            if (left <= 0) return "expired";
            return left < 60000 ? "expires in under a minute" : "expires in " + Mathf.CeilToInt(left / 60000f) + " min";
        }

        /// <summary>A key for a town from its code, published in presence so friends can tell which town you're in (the
        /// code itself is only published while there's room).  "" for no town.</summary>
        public static string TownKey(string code)
        {
            if (string.IsNullOrEmpty(code)) return "";
            using (var sha = SHA256.Create())
            {
                var hash = sha.ComputeHash(Encoding.UTF8.GetBytes("SidneyTown|" + code.Trim().ToUpperInvariant()));
                var sb = new StringBuilder();
                for (int k = 0; k < 6; k++) sb.Append(hash[k].ToString("x2"));
                return sb.ToString();
            }
        }

        /// <summary>Can this invitation take us into its town?  <paramref name="onServer"/> is the invitation as the server
        /// has it now (null: gone), <paramref name="sender"/> the sender's presence now (null: never online),
        /// <paramref name="myCode"/> the town we're in.  Everything but Ok means: don't connect.</summary>
        public static Verdict Check(Invite inv, Invite onServer, Presence sender, long now, string myCode, bool friend)
        {
            if (!friend) return Verdict.NotFriend;
            if (inv == null || onServer == null || onServer.id != inv.id || string.IsNullOrEmpty(onServer.code)) return Verdict.Withdrawn;
            if (!string.IsNullOrEmpty(myCode) && myCode == onServer.code) return Verdict.AlreadyHere;
            if (now >= onServer.ExpiresAt) return Verdict.Expired;
            if (sender == null || !sender.online || now - sender.at > SidFriends.OnlineWindowMs) return Verdict.SenderOffline;
            if (sender.hasTown)
            {
                if (sender.town != TownKey(onServer.code)) return Verdict.SenderLeft;
                if (sender.capacity > 0 && sender.players >= sender.capacity) return Verdict.Full;
            }
            // an older presence only shows the code while there's room: a different one means they moved on
            else if (!string.IsNullOrEmpty(sender.code) && sender.code != onServer.code) return Verdict.SenderLeft;
            return Verdict.Ok;
        }

        /// <summary>The player's message for a verdict other than Ok.</summary>
        public static string Explain(Verdict v, string friend, Presence sender)
        {
            switch (v)
            {
                case Verdict.NotFriend: return "That invitation isn't from one of your friends any more.";
                case Verdict.Withdrawn: return friend + " took that invitation back, or sent you a newer one.";
                case Verdict.AlreadyHere: return "You're already in " + friend + "'s town.";
                case Verdict.Expired: return "That invitation from " + friend + " has expired. Ask them to invite you again.";
                case Verdict.SenderOffline: return friend + " has gone offline, so their invitation can't be used. Ask them to invite you again when they're back.";
                case Verdict.SenderLeft: return friend + " has left that town, so their invitation has ended.";
                case Verdict.Full: return friend + "'s town is full" + (sender != null && sender.capacity > 0 ? " (" + sender.capacity + " of " + sender.capacity + " players)" : "") + ". Try again when someone leaves.";
                default: return "";
            }
        }

        static SidOnline.Problem ProblemOf(Verdict v) => v == Verdict.Full ? SidOnline.Problem.Full
            : v == Verdict.Expired ? SidOnline.Problem.Expired
            : v == Verdict.SenderOffline || v == Verdict.SenderLeft ? SidOnline.Problem.Closed
            : SidOnline.Problem.Other;

        // ------------------------------------------------------------ sending
        /// <summary>Invite these friends to the town we're in (never more than it has room for).  done(null) or a message.</summary>
        public static void Send(IEnumerable<SidFriends.Person> friends, Action<string> done = null)
        {
            var list = (friends ?? Enumerable.Empty<SidFriends.Person>()).Where(f => f != null && !InTown(f.uid)).ToList();
            CanInvite(out var why);
            if (why != null) { }
            else if (sending) why = "Still sending your last invitations...";
            else if (list.Count == 0) why = "Choose a friend to invite.";
            else if (Room <= 0) why = WaitingCount > 0 ? "No room for more invitations: " + WaitingCount + (WaitingCount == 1 ? " friend you invited hasn't" : " friends you invited haven't") + " answered yet." : "Your town is full (" + SidOnline.MaxPlayers + " of " + SidOnline.MaxPlayers + " players).";
            else if (list.Count > Room) why = "Your town has room for " + Room + " more (counting invitations still waiting). Choose up to " + Room + (Room == 1 ? " friend." : " friends.");
            if (why != null) { SidHUD.I?.Toast(why, SidUI.Coral, 5); done?.Invoke(why); return; }
            I.StartCoroutine(I.SendRoutine(C, list, done));
        }

        IEnumerator SendRoutine(SidFriendsClient c, List<SidFriends.Person> list, Action<string> done)
        {
            sending = true; Raise();
            var sent = new List<string>(); string problem = null;
            string code = SidOnline.Code, access = SidOnline.IsPublic ? "public" : "private";
            foreach (var f in list)
            {
                string err = "(no answer)";
                yield return c.Invite(f.uid, f.name, code, access, SidOnline.PlayerCount, SidOnline.MaxPlayers, e => err = e);
                if (err == null) sent.Add(f.name); else problem = problem ?? err;
                if (c != C || SidOnline.Code != code) { problem = problem ?? "You left the town before every invitation went out."; break; }
            }
            sending = false; Raise();
            SidOnline.Log("invited " + sent.Count + " of " + list.Count + " friends to town " + code);
            if (sent.Count > 0) SidHUD.I?.Toast((sent.Count == 1 ? "Invitation sent to " + sent[0] : "Invitations sent to " + Join(sent)) + ". It lasts " + LifetimeMs / 60000 + " minutes.", SidUI.Sea, 4);
            if (problem != null) SidHUD.I?.Toast(problem, SidUI.Coral, 5);
            done?.Invoke(sent.Count == list.Count ? null : problem);
        }

        static string Join(List<string> names) => names.Count <= 1 ? string.Join("", names) : string.Join(", ", names.Take(names.Count - 1)) + " and " + names[names.Count - 1];

        /// <summary>Take back our invitation to <paramref name="uid"/>.</summary>
        public static void Withdraw(string uid)
        {
            var c = C; if (c == null) return;
            I.StartCoroutine(c.Withdraw(uid, err => { if (err != null) SidHUD.I?.Toast(err, SidUI.Coral, 5); Raise(); }));
        }

        // ------------------------------------------------------------ answering
        /// <summary>Accept: check the invitation and its town, then join it (SidInviteView has already asked before
        /// leaving the town we're in).</summary>
        public static void Accept(Invite inv)
        {
            if (inv == null || C == null || AcceptingFrom != null) return;
            if (!SidOnline.PlayTogetherAvailable) { SidHUD.I?.Toast(SidOnline.PlayTogetherClosedNote, SidUI.Sea, 4); return; }      // SH-088
            if (SidOnline.Busy) { SidHUD.I?.Toast("Still joining a town. Try again in a moment.", SidUI.Coral, 4); return; }
            I.StartCoroutine(I.AcceptRoutine(C, inv));
        }

        IEnumerator AcceptRoutine(SidFriendsClient c, Invite inv)
        {
            AcceptingFrom = inv.from; Raise();
            string friend = SenderName(inv);
            if (!(SidGame.I && SidGame.I.Started)) SidOnline.ShowPlay();       // on the title screen the Play window shows the progress
            SidOnline.Report("Checking " + friend + "'s invitation…", SidOnline.Problem.None);
            Invite onServer = null; Presence sender = null; string err = null;
            yield return c.ReadInvite(inv.from, (x, e) => { onServer = x; err = e; });
            if (err == null) yield return c.ReadPresenceOf(inv.from, (x, e) => { sender = x; err = e; });
            if (c != C) { AcceptingFrom = null; Raise(); yield break; }       // signed out meanwhile
            if (err != null)
            {
                SidOnline.Report("Couldn't check " + friend + "'s invitation. " + err, SidOnline.Problem.Offline);
                AcceptingFrom = null; Raise(); yield break;
            }
            var verdict = Check(inv, onServer, sender, c.ServerNowMs, SidOnline.InSession ? SidOnline.Code : null, SidFriends.IsFriend(inv.from));
            SidOnline.Log("invitation from " + inv.from + ": " + verdict);
            if (verdict != Verdict.Ok)
            {
                SidOnline.Report(Explain(verdict, friend, sender), ProblemOf(verdict));
                // a full town may have room later; nothing else can become usable again
                if (verdict == Verdict.AlreadyHere) yield return c.Answer(inv.from, true, e => { });
                else if (verdict != Verdict.Full) yield return c.Drop(inv.from, e => { });
                AcceptingFrom = null; Raise(); yield break;
            }
            bool left = false;
            if (SidOnline.InSession)
            {
                SidOnline.Leave(); left = true;
                float until = Time.unscaledTime + 6;
                while (SidOnline.Net && SidOnline.Net.IsListening && Time.unscaledTime < until) yield return null;
            }
            SidOnline.JoinInvite(onServer.code, inv.from, friend);
            yield return null;
            while (SidOnline.Busy) yield return null;
            if (SidOnline.InSession && SidOnline.Code == onServer.code)
            {
                SidOnline.Log("joined " + inv.from + "'s town through their invitation");
                yield return c.Answer(inv.from, true, e => { });
            }
            // a town that has closed can't be joined again; a full one or a hiccup can be tried again
            else if (SidOnline.LastProblem == SidOnline.Problem.Closed) yield return c.Drop(inv.from, e => { });
            // the game is online only: the town we left for this invitation is gone, so back to the title's Play window
            if (left && !SidOnline.InSession && SidGame.I && SidGame.I.Started)
                SidOnline.ToTitle(string.IsNullOrEmpty(SidOnline.Status) ? "Couldn't join " + friend + "'s town." : SidOnline.Status, SidOnline.LastProblem);
            AcceptingFrom = null; Raise();
        }

        /// <summary>Decline: the invitation goes, and its sender is told.</summary>
        public static void Decline(Invite inv)
        {
            var c = C; if (inv == null || c == null) return;
            string friend = SenderName(inv);
            dismissed.Add(inv.id); Raise();
            I.StartCoroutine(c.Answer(inv.from, false, err =>
            {
                if (err != null) { dismissed.Remove(inv.id); SidHUD.I?.Toast(err, SidUI.Coral, 5); }
                else SidHUD.I?.Toast("You declined " + friend + "'s invitation.", SidUI.Sea, 3);
                Raise();
            }));
        }

        /// <summary>Later: off the banner, still in People &amp; friends (and Y) until it expires.</summary>
        public static void Dismiss(Invite inv) { if (inv != null) { dismissed.Add(inv.id); Raise(); } }

        // ------------------------------------------------------------ keeping up to date
        void Update()
        {
            var c = C;
            if (c == null)
            {
                if (lastUid != null) { lastUid = null; lastCode = null; firstPoll = true; announced.Clear(); told.Clear(); dismissed.Clear(); Raise(); }
                return;
            }
            if (lastUid != c.Uid) { lastUid = c.Uid; firstPoll = true; nextPoll = 0; announced.Clear(); told.Clear(); dismissed.Clear(); }
            // leaving a town (or moving to another) takes its invitations back; a host change keeps the same code
            var code = CurrentCode;
            if (code != lastCode)
            {
                var left = lastCode; lastCode = code;
                if (!string.IsNullOrEmpty(left)) StartCoroutine(WithdrawTown(c, left));
                Raise();
            }
            if (!polling && Time.unscaledTime >= nextPoll) StartCoroutine(Poll(c));
        }

        IEnumerator WithdrawTown(SidFriendsClient c, string code)
        {
            foreach (var to in c.Invited.Where(kv => kv.Value.code == code && string.IsNullOrEmpty(kv.Value.answer)).Select(kv => kv.Key).ToList())
                yield return c.Withdraw(to, e => { if (e != null) SidOnline.Log("couldn't take back the invitation to " + to + ": " + e); });
            Raise();
        }

        static string Signature(SidFriendsClient c) => string.Join(",", c.Invites.Values.Select(i => i.from + i.id).OrderBy(s => s, StringComparer.Ordinal))
            + "|" + string.Join(",", c.Invited.Values.Select(i => i.to + i.id + i.answer).OrderBy(s => s, StringComparer.Ordinal));

        IEnumerator Poll(SidFriendsClient c)
        {
            polling = true;
            string before = Signature(c), err = null;
            yield return c.LoadInvites(c.Invited.Count > 0, e => err = e);
            nextPoll = Time.unscaledTime + (err == null ? PollSeconds : 20);
            if (c == C && err == null && SidFriends.Loaded) { yield return Tidy(c); Announce(c); }
            polling = false;
            if (c == C && before != Signature(c)) Raise();
        }

        /// <summary>Answers to our invitations become a message; stale ones on either side are cleared away.</summary>
        IEnumerator Tidy(SidFriendsClient c)
        {
            long now = c.ServerNowMs;
            foreach (var i in c.Invites.Values.ToList())
                if (now >= i.ExpiresAt + 60000 || !SidFriends.IsFriend(i.from) || SidSocial.IsBlocked(i.from)) yield return c.Drop(i.from, e => { });
            foreach (var i in c.Invited.Values.ToList())
            {
                if (!string.IsNullOrEmpty(i.answer))
                {
                    if (told.Add(i.id) && SidGame.I && SidGame.I.Started)
                    {
                        bool yes = i.answer == "accepted";
                        SidHUD.I?.Toast(yes ? i.name + " accepted your invitation!" : i.name + " declined your invitation.", yes ? SidUI.Sea : SidUI.Coral, 5);
                    }
                    yield return c.ClearInvited(i.to, e => { });
                }
                else if (now >= i.ExpiresAt || i.code != CurrentCode) yield return c.Withdraw(i.to, e => { });
            }
        }

        /// <summary>New invitations: a chime and a line in the chat (the banner shows them).</summary>
        void Announce(SidFriendsClient c)
        {
            foreach (var i in Incoming)
            {
                if (!announced.Add(i.id)) continue;
                var who = SenderName(i);
                SidOnline.Log("invitation from " + i.from + " to town " + TownKey(i.code));
                if (SidGame.I && SidGame.I.Started) SidChat.Note(who + " invited you to their town. Press Y to answer.");
                if (!firstPoll || (SidGame.I && SidGame.I.Started)) SidAudio.Play("chat", 0.5f, true);
            }
            firstPoll = false;
        }
    }
}
