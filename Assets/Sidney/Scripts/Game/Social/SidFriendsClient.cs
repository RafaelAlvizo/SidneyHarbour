using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using D = System.Collections.Generic.Dictionary<string, object>;

namespace SidneyHarbor.Game
{
    /// <summary>One account's friends on the server (Realtime Database, see Docs/SOCIAL.md for the layout and
    /// Docs/firebase/database.rules.json for who may write what):
    /// social/&lt;uid&gt;/friends|inbox|sent|blocked/&lt;other uid&gt; = {name, at}, town invitations both ways
    /// (social/&lt;uid&gt;/invites/&lt;from&gt; and its sender's copy social/&lt;from&gt;/invited/&lt;uid&gt;, SidInvites) and
    /// presence/&lt;uid&gt; = {name, online, at, where, code, town, players, capacity}.
    /// Every change that touches both players (a request, accepting, unfriending, blocking) is one multi-path write, so
    /// it happens on both sides or not at all.  SidFriends runs one of these for the signed-in account; the friends test
    /// runs several side by side.  Operations are coroutines that end with done(null) or done(message for the player).</summary>
    public class SidFriendsClient
    {
        public readonly string Uid;
        /// <summary>This account's nametag, written into requests and presence.</summary>
        public string Name;
        public readonly Dictionary<string, SidFriends.Person> Friends = new Dictionary<string, SidFriends.Person>();
        public readonly Dictionary<string, SidFriends.Person> Incoming = new Dictionary<string, SidFriends.Person>();
        public readonly Dictionary<string, SidFriends.Person> Outgoing = new Dictionary<string, SidFriends.Person>();
        public readonly Dictionary<string, SidFriends.Person> Blocked = new Dictionary<string, SidFriends.Person>();
        /// <summary>Town invitations to us, by sender; and the ones we sent, by recipient.</summary>
        public readonly Dictionary<string, SidInvites.Invite> Invites = new Dictionary<string, SidInvites.Invite>();
        public readonly Dictionary<string, SidInvites.Invite> Invited = new Dictionary<string, SidInvites.Invite>();
        /// <summary>Server clock minus this computer's (ms), learnt from our own presence writes.</summary>
        public long ServerOffset { get; private set; }
        /// <summary>The last read failed because the server's rules predate friends.</summary>
        public bool RulesMissing { get; private set; }

        readonly Func<Action<string, string>, IEnumerator> token;
        readonly MonoBehaviour runner;

        public SidFriendsClient(string uid, string name, Func<Action<string, string>, IEnumerator> token, MonoBehaviour runner)
        {
            Uid = uid; Name = name; this.token = token; this.runner = runner;
        }

        public const string RulesMessage = "Friends need the updated Sidney Harbour server rules (Docs/firebase/database.rules.json).";
        public static long NowMs => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        public long ServerNowMs => NowMs + ServerOffset;

        IEnumerator Call(string method, string path, object body, Action<SidFirebase.Reply> done, IDictionary<string, string> query = null)
        {
            string tok = null, why = null;
            yield return token((t, e) => { tok = t; why = e; });
            if (tok == null) { done(new SidFirebase.Reply { error = "AUTH", message = why ?? "Please sign in again." }); yield break; }
            yield return SidFirebase.Db(method, path, tok, body, query, done);
        }

        static string Friendly(SidFirebase.Reply r, string denied = null)
        {
            if (r.Ok) return null;
            if (r.error == "AUTH") return r.message;
            if (r.error == "PERMISSION_DENIED") return denied ?? RulesMessage;
            return SidFirebase.Friendly(r);
        }
        static D Entry(string name) => new D { { "name", Short(name) }, { "at", SidFirebase.ServerTime } };
        static string Short(string name) { name = name ?? ""; return name.Length > SidNametag.Max ? name.Substring(0, SidNametag.Max) : name; }
        // paths inside a multi-path write are JSON keys, not URLs: account ids are plain letters and digits
        string Me(string section, string other) => "social/" + Uid + "/" + section + "/" + other;
        static string Them(string uid, string section, string other) => "social/" + uid + "/" + section + "/" + other;

        /// <summary>Who has this player: friend, a request either way, blocked?</summary>
        public SidFriends.Relation RelationTo(string uid)
        {
            if (string.IsNullOrEmpty(uid)) return SidFriends.Relation.None;
            if (uid == Uid) return SidFriends.Relation.Me;
            if (Blocked.ContainsKey(uid)) return SidFriends.Relation.Blocked;
            if (Friends.ContainsKey(uid)) return SidFriends.Relation.Friend;
            if (Incoming.ContainsKey(uid)) return SidFriends.Relation.Received;
            if (Outgoing.ContainsKey(uid)) return SidFriends.Relation.Sent;
            return SidFriends.Relation.None;
        }

        // ------------------------------------------------------------ reading
        /// <summary>Friends, requests both ways and blocks, in one read (presence is kept from the last time).</summary>
        public IEnumerator Load(Action<string> done)
        {
            SidFirebase.Reply r = null;
            yield return Call("GET", "social/" + SidFirebase.Seg(Uid), null, x => r = x);
            RulesMissing = r.error == "PERMISSION_DENIED";
            if (!r.Ok) { done(Friendly(r)); yield break; }
            var d = r.Value as D;
            Fill(Friends, d.D("friends"), true); Fill(Incoming, d.D("inbox"), false); Fill(Outgoing, d.D("sent"), false); Fill(Blocked, d.D("blocked"), false);
            FillInvites(Invites, d.D("invites"), true); FillInvites(Invited, d.D("invited"), false);
            done(null);
        }

        static void FillInvites(Dictionary<string, SidInvites.Invite> into, D from, bool incoming)
        {
            into.Clear();
            if (from == null) return;
            foreach (var kv in from) if (kv.Value is D e) into[kv.Key] = SidInvites.Invite.From(kv.Key, e, incoming);
        }

        /// <summary>Just the invitations (SidInvites checks these more often than the whole lists): the ones to us, and
        /// with <paramref name="sent"/> the answers to ours.</summary>
        public IEnumerator LoadInvites(bool sent, Action<string> done)
        {
            SidFirebase.Reply r = null;
            yield return Call("GET", "social/" + SidFirebase.Seg(Uid) + "/invites", null, x => r = x);
            if (!r.Ok) { done(Friendly(r)); yield break; }
            FillInvites(Invites, r.Value as D, true);
            if (sent)
            {
                yield return Call("GET", "social/" + SidFirebase.Seg(Uid) + "/invited", null, x => r = x);
                if (!r.Ok) { done(Friendly(r)); yield break; }
                FillInvites(Invited, r.Value as D, false);
            }
            done(null);
        }

        /// <summary>The invitation from <paramref name="from"/> as the server has it now (null: there is none).</summary>
        public IEnumerator ReadInvite(string from, Action<SidInvites.Invite, string> done)
        {
            SidFirebase.Reply r = null;
            yield return Call("GET", "social/" + SidFirebase.Seg(Uid) + "/invites/" + SidFirebase.Seg(from), null, x => r = x);
            if (!r.Ok) { done(null, Friendly(r)); yield break; }
            done(r.Value is D e ? SidInvites.Invite.From(from, e, true) : null, null);
        }

        /// <summary>A friend's presence as it is right now (null when they have never been online).</summary>
        public IEnumerator ReadPresenceOf(string uid, Action<SidInvites.Presence, string> done)
        {
            SidFirebase.Reply r = null;
            yield return Call("GET", "presence/" + SidFirebase.Seg(uid), null, x => r = x);
            if (!r.Ok) { done(null, Friendly(r, "You can only check a friend's town.")); yield break; }
            if (!(r.Value is D d)) { done(null, null); yield break; }
            done(new SidInvites.Presence
            {
                online = d.B("online"), hasTown = d.ContainsKey("town"), at = d.TryGetValue("at", out var a) && a is double ms ? (long)ms : 0,
                code = d.S("code"), town = d.S("town"), players = d.I("players"), capacity = d.I("capacity"),
            }, null);
        }

        static void Fill(Dictionary<string, SidFriends.Person> into, D from, bool keepPresence)
        {
            var old = new Dictionary<string, SidFriends.Person>(into);
            into.Clear();
            if (from == null) return;
            foreach (var kv in from)
            {
                if (!(kv.Value is D e)) continue;
                var p = keepPresence && old.TryGetValue(kv.Key, out var was) ? was : new SidFriends.Person { uid = kv.Key };
                // the name they last showed online is newer than the one saved with the friendship
                var n = e.S("name");
                p.name = !string.IsNullOrEmpty(p.presenceName) ? p.presenceName : string.IsNullOrEmpty(n) ? "Friend" : n;
                p.since = e.TryGetValue("at", out var at) && at is double ms ? (long)ms : 0;
                into[kv.Key] = p;
            }
        }

        /// <summary>Each friend's presence (online, where, their current nametag), all at once.</summary>
        public IEnumerator LoadPresence(Action<string> done)
        {
            var list = Friends.Values.ToList();
            int pending = list.Count;
            foreach (var f in list) runner.StartCoroutine(ReadPresence(f, () => pending--));
            float until = Time.realtimeSinceStartup + 30;
            while (pending > 0 && Time.realtimeSinceStartup < until) yield return null;
            done(null);
        }

        IEnumerator ReadPresence(SidFriends.Person f, Action finished)
        {
            SidFirebase.Reply r = null;
            yield return Call("GET", "presence/" + SidFirebase.Seg(f.uid), null, x => r = x);
            if (r.Ok && r.Value is D d)
            {
                long at = d.TryGetValue("at", out var a) && a is double ms ? (long)ms : 0;
                f.lastSeen = at;
                f.online = d.B("online") && ServerNowMs - at < SidFriends.OnlineWindowMs;
                f.where = f.online ? d.S("where") : "";
                f.code = f.online ? d.S("code") : "";
                f.town = f.online ? d.S("town") : "";
                var n = d.S("name"); if (!string.IsNullOrEmpty(n)) { f.name = n; f.presenceName = n; }
            }
            else if (r.Ok) { f.online = false; f.where = f.code = f.town = ""; }       // never been online since friends began
            finished();
        }

        /// <summary>Tell friends we're here (or, with online false, that we've gone).</summary>
        public IEnumerator WritePresence(bool online, string where, string code, Action<string> done) => WritePresence(online, where, code, ("", 0, 0), done);

        /// <summary>The same with the town we're in (<see cref="SidInvites.TownKey"/>, how many are in it and its size),
        /// which friends' games check an invitation against.</summary>
        public IEnumerator WritePresence(bool online, string where, string code, (string key, int players, int capacity) town, Action<string> done)
        {
            var body = new D { { "name", Short(Name) }, { "online", online }, { "at", SidFirebase.ServerTime }, { "where", Clip(where, 60) }, { "code", Clip(code, 16) } };
            bool withTown = !TownRefused;
            if (withTown) { body["town"] = Clip(town.key, 16); body["players"] = town.players; body["capacity"] = town.capacity; }
            long sent = NowMs;
            SidFirebase.Reply r = null;
            yield return Call("PATCH", "presence/" + SidFirebase.Seg(Uid), body, x => r = x);
            if (withTown && r.error == "PERMISSION_DENIED")
            {
                // server rules from before invitations: presence still works without the town
                TownRefused = true;
                Debug.LogWarning("friends: the server rules predate town invitations (publish Docs/firebase/database.rules.json)");
                body.Remove("town"); body.Remove("players"); body.Remove("capacity");
                yield return Call("PATCH", "presence/" + SidFirebase.Seg(Uid), body, x => r = x);
            }
            if (r.Ok && r.Value is D d && d.TryGetValue("at", out var a) && a is double ms)
                ServerOffset = (long)ms - (sent + NowMs) / 2;
            done(Friendly(r));
        }
        /// <summary>The server refused the town in our presence: its rules predate invitations.</summary>
        public bool TownRefused { get; private set; }
        static string Clip(string s, int n) { s = s ?? ""; return s.Length > n ? s.Substring(0, n) : s; }

        /// <summary>Players whose nametag starts with <paramref name="text"/> (at most ten, not counting you).</summary>
        /// <summary>Another player's public profile numbers (users/&lt;uid&gt;/stats, readable by any signed-in player): the outfit they
        /// wear (their portrait) and their nationality (a flag).  done(look, nationality), both null when it can't be read.</summary>
        public IEnumerator PublicStats(string uid, Action<string, string> done)
        {
            if (string.IsNullOrEmpty(uid)) { done(null, null); yield break; }
            SidFirebase.Reply r = null;
            yield return Call("GET", "users/" + SidFirebase.Seg(uid) + "/stats", null, x => r = x);
            if (r != null && r.Ok && r.Value is D d) done(d.I("progressVersion") >= SidSave.ProgressVersion ? d.S("look") : "", d.S("nationality"));
            else done(null, null);
        }

        public IEnumerator Search(string text, Action<List<SidFriends.Person>, string> done)
        {
            var clean = SidNametag.Clean(text);
            if (clean.Length < 2) { done(null, "Type at least two letters of their nametag."); yield break; }
            var key = SidNametag.Key(clean);
            var found = new List<SidFriends.Person>();
            SidFirebase.Reply r = null;
            var query = new Dictionary<string, string> { { "orderBy", "\"$key\"" }, { "startAt", SidFirebase.Json(key) }, { "endAt", SidFirebase.Json(key + "") }, { "limitToFirst", "11" } };
            yield return Call("GET", "nametags", null, x => r = x, query);
            if (r.error == "PERMISSION_DENIED")
            {
                // rules without the search permission: an exact nametag still works
                yield return Call("GET", "nametags/" + SidFirebase.Seg(key), null, x => r = x);
                if (r.Ok && r.Value is D one) Add(found, one);
            }
            else if (r.Ok && r.Value is D many) foreach (var kv in many.OrderBy(k => k.Key, StringComparer.Ordinal)) if (kv.Value is D e) Add(found, e);
            if (!r.Ok) { done(null, Friendly(r)); yield break; }
            done(found.Take(10).ToList(), null);
        }
        void Add(List<SidFriends.Person> found, D e)
        {
            var uid = e.S("uid");
            if (string.IsNullOrEmpty(uid) || uid == Uid || found.Exists(p => p.uid == uid)) return;
            found.Add(new SidFriends.Person { uid = uid, name = e.S("name") });
        }

        // ------------------------------------------------------------ changes
        public IEnumerator Request(string to, string toName, Action<string> done)
        {
            switch (RelationTo(to))
            {
                case SidFriends.Relation.Me: done("That's you!"); yield break;
                case SidFriends.Relation.Friend: done("You're already friends."); yield break;
                case SidFriends.Relation.Blocked: done("You blocked this player. Unblock them first."); yield break;
                case SidFriends.Relation.Sent: done("You've already asked. They'll see your request when they play."); yield break;
                case SidFriends.Relation.Received: yield return Accept(to, done); yield break;      // they asked first
            }
            var patch = new D { { Them(to, "inbox", Uid), Entry(Name) }, { Me("sent", to), Entry(toName) } };
            SidFirebase.Reply r = null;
            yield return Call("PATCH", "", patch, x => r = x);
            if (r.Ok) Outgoing[to] = new SidFriends.Person { uid = to, name = toName, since = ServerNowMs };
            done(Friendly(r, RulesMissing ? null : "That player isn't taking friend requests right now."));
        }

        public IEnumerator Accept(string from, Action<string> done)
        {
            if (!Incoming.TryGetValue(from, out var p)) { done("That request isn't there any more."); yield break; }
            var patch = new D
            {
                { Me("friends", from), Entry(p.name) }, { Them(from, "friends", Uid), Entry(Name) },
                { Me("inbox", from), null }, { Them(from, "sent", Uid), null },
            };
            SidFirebase.Reply r = null;
            yield return Call("PATCH", "", patch, x => r = x);
            if (r.Ok) { Incoming.Remove(from); p.since = ServerNowMs; Friends[from] = p; }
            done(Friendly(r));
        }

        public IEnumerator Decline(string from, Action<string> done) => Write(new D { { Me("inbox", from), null }, { Them(from, "sent", Uid), null } }, () => Incoming.Remove(from), done);
        public IEnumerator Cancel(string to, Action<string> done) => Write(new D { { Me("sent", to), null }, { Them(to, "inbox", Uid), null } }, () => Outgoing.Remove(to), done);
        public IEnumerator Remove(string other, Action<string> done) => Write(new D { { Me("friends", other), null }, { Them(other, "friends", Uid), null } }, () => Friends.Remove(other), done);
        public IEnumerator Unblock(string other, Action<string> done) => Write(new D { { Me("blocked", other), null } }, () => Blocked.Remove(other), done);

        /// <summary>Block: no friendship, no requests either way, and they can't send new ones.</summary>
        public IEnumerator Block(string other, string name, Action<string> done)
        {
            if (other == Uid) { done("That's you!"); yield break; }
            var patch = new D
            {
                { Me("blocked", other), Entry(name) },
                { Me("friends", other), null }, { Them(other, "friends", Uid), null },
                { Me("inbox", other), null }, { Them(other, "sent", Uid), null },
                { Me("sent", other), null }, { Them(other, "inbox", Uid), null },
            };
            yield return Write(patch, () =>
            {
                Friends.Remove(other); Incoming.Remove(other); Outgoing.Remove(other);
                Blocked[other] = new SidFriends.Person { uid = other, name = name, since = ServerNowMs };
            }, done);
        }

        IEnumerator Write(D patch, Action applied, Action<string> done)
        {
            SidFirebase.Reply r = null;
            yield return Call("PATCH", "", patch, x => r = x);
            if (r.Ok) applied();
            done(Friendly(r));
        }

        // ------------------------------------------------------------ town invitations (SidInvites)
        /// <summary>Invite a friend to the town we're in: their invitation and our copy in one write.  A newer invitation
        /// to the same friend replaces the old one (its id changes, so the old one can't be used).</summary>
        public IEnumerator Invite(string to, string toName, string code, string access, int players, int capacity, Action<string> done)
        {
            if (RelationTo(to) != SidFriends.Relation.Friend) { done("You can only invite your friends."); yield break; }
            var id = Guid.NewGuid().ToString("N").Substring(0, 16);
            var patch = new D
            {
                { Them(to, "invites", Uid), new D { { "name", Short(Name) }, { "code", Clip(code, 16) }, { "access", access }, { "players", players }, { "capacity", capacity }, { "id", id }, { "at", SidFirebase.ServerTime } } },
                { Me("invited", to), new D { { "name", Short(toName) }, { "code", Clip(code, 16) }, { "id", id }, { "at", SidFirebase.ServerTime } } },
            };
            SidFirebase.Reply r = null;
            yield return Call("PATCH", "", patch, x => r = x);
            if (r.Ok) Invited[to] = new SidInvites.Invite { to = to, name = toName, code = code, id = id, at = ServerNowMs };
            else if (r.error == "PERMISSION_DENIED") Debug.LogWarning("invites: refused for " + to + " (not friends both ways, blocked, or rules that predate invitations)");
            done(Friendly(r, Short(toName) + " can't get invitations from you right now."));
        }

        /// <summary>Take an invitation back (we left that town, or changed our mind).</summary>
        public IEnumerator Withdraw(string to, Action<string> done) => Write(new D { { Them(to, "invites", Uid), null }, { Me("invited", to), null } }, () => Invited.Remove(to), done);

        /// <summary>Answer an invitation: it is gone from our list, and its sender's copy says what we chose.  When the
        /// sender has already taken theirs back, the answer has nowhere to go and only ours is removed.</summary>
        public IEnumerator Answer(string from, bool accepted, Action<string> done)
        {
            SidFirebase.Reply r = null;
            yield return Call("PATCH", "", new D { { Me("invites", from), null }, { Them(from, "invited", Uid) + "/answer", accepted ? "accepted" : "declined" } }, x => r = x);
            if (!r.Ok && r.error == "PERMISSION_DENIED") yield return Call("PATCH", "", new D { { Me("invites", from), null } }, x => r = x);
            if (r.Ok) Invites.Remove(from);
            done(Friendly(r));
        }

        /// <summary>Forget an invitation to us without answering (expired, from someone who is no longer a friend).</summary>
        public IEnumerator Drop(string from, Action<string> done) => Write(new D { { Me("invites", from), null } }, () => Invites.Remove(from), done);
        /// <summary>Forget our copy of an invitation once its answer has been seen.</summary>
        public IEnumerator ClearInvited(string to, Action<string> done) => Write(new D { { Me("invited", to), null } }, () => Invited.Remove(to), done);

        /// <summary>Everything to delete when this account goes: our lists, our presence, and us in other people's lists.</summary>
        public D CleanupPatch()
        {
            var patch = new D { { "social/" + Uid, null }, { "presence/" + Uid, null } };
            foreach (var f in Friends.Keys) patch[Them(f, "friends", Uid)] = null;
            foreach (var t in Outgoing.Keys) patch[Them(t, "inbox", Uid)] = null;
            foreach (var t in Incoming.Keys) patch[Them(t, "sent", Uid)] = null;
            foreach (var t in Invited.Keys) patch[Them(t, "invites", Uid)] = null;
            foreach (var f in Invites.Keys) patch[Them(f, "invited", Uid)] = null;
            return patch;
        }
    }
}
