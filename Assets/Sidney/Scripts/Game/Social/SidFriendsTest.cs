using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using D = System.Collections.Generic.Dictionary<string, object>;

namespace SidneyHarbor.Game
{
    /// <summary>End-to-end check of friends against the real Firebase project (only with -sidneyFriendsTest).  Makes three
    /// throwaway accounts (sidtest-...@example.com, nametags "Ft&lt;id&gt;a/b/c"), then with one SidFriendsClient per account:
    /// search, request, accept, decline, cancel, a request both ways, presence (online, offline, hidden from
    /// non-friends), remove, block (and requests refused while blocked), unblock, the database rules refusing
    /// writes into other people's lists, and the lists surviving a fresh start.  Everything it made is deleted at the end,
    /// whatever happened.  Writes checks.txt to -sidneyFriendsOut (default Reports/Sidney/FriendsAudit), then quits.
    /// Run by Tools/test_friends_on_d.ps1.</summary>
    public class SidFriendsTest : MonoBehaviour
    {
        class Account { public string email, password, uid, token, nametag; public SidFriendsClient client; }
        readonly List<Account> made = new List<Account>();
        readonly List<string> lines = new List<string>();
        int passed, failed;
        string outDir, err;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (!Environment.GetCommandLineArgs().Contains("-sidneyFriendsTest")) return;
            var go = new GameObject("Friends test"); DontDestroyOnLoad(go); go.AddComponent<SidFriendsTest>();
        }

        void Check(bool ok, string what)
        {
            lines.Add((ok ? "PASS " : "FAIL ") + what);
            if (ok) passed++; else failed++;
            Debug.Log("friends test: " + lines[lines.Count - 1]);
        }

        IEnumerator Start()
        {
            outDir = SidSave.Arg("-sidneyFriendsOut") ?? Path.Combine(SidSave.ReportsDir, "FriendsAudit");
            Directory.CreateDirectory(outDir);
            float started = Time.realtimeSinceStartup;
            var scenario = Scenario();
            while (true)
            {
                object step;
                try { if (!scenario.MoveNext()) break; step = scenario.Current; }
                catch (Exception e) { Check(false, "exception: " + e); break; }
                if (Time.realtimeSinceStartup - started > 420) { Check(false, "the scenario ran past 7 minutes"); break; }
                yield return step;
            }
            yield return Cleanup();
            lines.Insert(0, "Friends test " + DateTime.Now.ToString("yyyy-MM-dd HH:mm") + " · project " + (SidFirebase.Cfg != null ? SidFirebase.Cfg.projectId : "(none)") + " · " + passed + " passed, " + failed + " failed");
            File.WriteAllLines(Path.Combine(outDir, "checks.txt"), lines);
            Debug.Log("friends test: done, " + passed + " passed, " + failed + " failed");
            yield return new WaitForSecondsRealtime(0.5f);
            Application.Quit();
        }

        // ------------------------------------------------------------ helpers
        IEnumerator Run(Func<Action<string>, IEnumerator> op) { err = "(no answer)"; yield return op(e => err = e); }
        static IEnumerator TokenOf(Account a, Action<string, string> done) { done(a.token, a.token == null ? "no token" : null); yield break; }

        IEnumerator Make(string id, string letter)
        {
            var a = new Account { email = "sidtest-" + id + "-" + letter + "@example.com", password = "Sid-" + Guid.NewGuid().ToString("N").Substring(0, 12), nametag = "Ft" + id + letter };
            SidFirebase.Reply r = null;
            yield return SidFirebase.Auth("signUp", new D { { "email", a.email }, { "password", a.password }, { "returnSecureToken", true } }, x => r = x);
            if (!r.Ok) { Check(false, "account " + letter + " created (" + r.error + ")"); yield break; }
            a.uid = r.Json.S("localId"); a.token = r.Json.S("idToken");
            made.Add(a);
            var key = SidNametag.Key(a.nametag);
            var claim = new D
            {
                { "nametags/" + key, new D { { "uid", a.uid }, { "name", a.nametag }, { "at", SidFirebase.ServerTime } } },
                { "users/" + a.uid + "/nametag", a.nametag }, { "users/" + a.uid + "/nametagKey", key }, { "users/" + a.uid + "/createdAt", SidFirebase.ServerTime },
                { "ageGate/" + a.uid, new D { { "adultSince", 1L }, { "at", SidFirebase.ServerTime } } },
            };
            yield return SidFirebase.Db("PATCH", "", a.token, claim, x => r = x);
            if (!r.Ok && r.error == "PERMISSION_DENIED")
            {
                // as the game does (SidAccount): a database whose published rules don't know ageGate yet still takes the profile without it
                claim.Remove("ageGate/" + a.uid);
                yield return SidFirebase.Db("PATCH", "", a.token, claim, x => r = x);
                if (r.Ok) Debug.LogWarning("friends test: account " + letter + " was only accepted without its age record: the published rules differ from Docs/firebase/database.rules.json");
            }
            Check(r.Ok, "account " + letter + " has nametag " + a.nametag + (r.Ok ? "" : " (" + r.error + ")"));
            a.client = new SidFriendsClient(a.uid, a.nametag, done => TokenOf(a, done), this);
        }

        IEnumerator Raw(Account who, string method, string path, object body, Action<SidFirebase.Reply> got) => SidFirebase.Db(method, path, who.token, body, got);

        // ------------------------------------------------------------ the scenario
        IEnumerator Scenario()
        {
            InvitationRules();
            if (!SidFirebase.Configured) { Check(false, "Firebase config present: " + SidFirebase.ConfigProblem); yield break; }
            string id = Guid.NewGuid().ToString("N").Substring(0, 6);
            foreach (var letter in new[] { "a", "b", "c" }) yield return Make(id, letter);
            if (made.Count < 3) yield break;
            Account A = made[0], B = made[1], C = made[2];
            var a = A.client; var b = B.client; var c = C.client;

            // the server knows friends
            yield return Run(d => a.Load(d));
            if (a.RulesMissing) { Check(false, "the server rules include friends (publish Docs/firebase/database.rules.json)"); yield break; }
            Check(err == null && a.Friends.Count == 0 && a.Incoming.Count == 0, "a new account starts with no friends or requests" + (err != null ? " (" + err + ")" : ""));

            // find players
            List<SidFriends.Person> found = null;
            yield return a.Search("Ft" + id, (f, e) => { found = f; err = e; });
            Check(err == null && found != null && found.Any(p => p.uid == B.uid) && found.Any(p => p.uid == C.uid) && found.All(p => p.uid != A.uid),
                "search by the start of a nametag finds the others, not yourself" + (err != null ? " (" + err + ")" : found != null ? " (" + found.Count + " found)" : ""));
            yield return a.Search(B.nametag.ToUpperInvariant(), (f, e) => { found = f; err = e; });
            Check(err == null && found != null && found.Count == 1 && found[0].uid == B.uid && found[0].name == B.nametag, "search ignores case and returns the nametag as written");
            yield return a.Search("F", (f, e) => { found = f; err = e; });
            Check(err != null && found == null, "a one-letter search asks for more");

            // request and accept
            yield return Run(d => a.Request(B.uid, B.nametag, d));
            Check(err == null && a.Outgoing.ContainsKey(B.uid), "a asks b to be friends" + (err != null ? " (" + err + ")" : ""));
            yield return Run(d => a.Request(B.uid, B.nametag, d));
            Check(err != null && err.Contains("already asked"), "asking twice is caught");
            yield return Run(d => b.Load(d));
            Check(b.Incoming.ContainsKey(A.uid) && b.Incoming[A.uid].name == A.nametag, "b sees a's request with a's nametag");
            yield return Run(d => b.Accept(A.uid, d));
            Check(err == null, "b accepts" + (err != null ? " (" + err + ")" : ""));
            yield return Run(d => a.Load(d)); yield return Run(d => b.Load(d));
            Check(a.Friends.ContainsKey(B.uid) && b.Friends.ContainsKey(A.uid) && a.Outgoing.Count == 0 && b.Incoming.Count == 0, "a and b are friends on both sides and the request is gone");

            // presence
            yield return Run(d => b.WritePresence(true, "Testing friends", "TEST42", d));
            Check(err == null, "b says it's online");
            yield return Run(d => a.LoadPresence(d));
            var pb = a.Friends[B.uid];
            Check(pb.online && pb.where == "Testing friends" && pb.code == "TEST42", "a sees b online, where b is and b's session code");
            SidFirebase.Reply r = null;
            yield return Raw(C, "GET", "presence/" + B.uid, null, x => r = x);
            Check(r.error == "PERMISSION_DENIED", "c (not a friend) can't read b's presence");
            yield return Run(d => b.WritePresence(false, "", "", d));
            yield return Run(d => a.LoadPresence(d));
            Check(!a.Friends[B.uid].online, "b going offline shows");

            // decline, cancel
            yield return Run(d => a.Request(C.uid, C.nametag, d));
            yield return Run(d => c.Load(d));
            Check(c.Incoming.ContainsKey(A.uid), "c receives a's request");
            yield return Run(d => c.Decline(A.uid, d));
            yield return Run(d => a.Load(d)); yield return Run(d => c.Load(d));
            Check(err == null && a.Outgoing.Count == 0 && c.Incoming.Count == 0 && !a.Friends.ContainsKey(C.uid), "c declines: no friendship, the request is gone on both sides");
            yield return Run(d => a.Request(C.uid, C.nametag, d));
            yield return Run(d => a.Cancel(C.uid, d));
            yield return Run(d => c.Load(d));
            Check(err == null && c.Incoming.Count == 0, "a cancels a request before c answers");

            // a request both ways becomes a friendship
            yield return Run(d => c.Request(A.uid, A.nametag, d));
            yield return Run(d => a.Load(d));
            yield return Run(d => a.Request(C.uid, C.nametag, d));
            yield return Run(d => c.Load(d));
            Check(a.Friends.ContainsKey(C.uid) && c.Friends.ContainsKey(A.uid), "asking someone who already asked you makes you friends");
            yield return Run(d => a.Remove(C.uid, d));
            yield return Run(d => c.Load(d));
            Check(err == null && !a.Friends.ContainsKey(C.uid) && !c.Friends.ContainsKey(A.uid), "remove ends the friendship on both sides");

            // block
            yield return Run(d => b.Block(A.uid, A.nametag, d));
            yield return Run(d => a.Load(d)); yield return Run(d => b.Load(d));
            Check(err == null && b.Blocked.ContainsKey(A.uid) && !b.Friends.ContainsKey(A.uid) && !a.Friends.ContainsKey(B.uid), "b blocks a: the friendship ends on both sides");
            yield return Run(d => a.Request(B.uid, B.nametag, d));
            Check(err != null, "a can't send b a request while blocked (" + err + ")");
            yield return Run(d => b.Load(d));
            Check(!b.Incoming.ContainsKey(A.uid), "nothing reached b's requests");

            // the rules keep everyone to their own lists
            yield return Raw(C, "PATCH", "", new D { { "social/" + A.uid + "/friends/" + C.uid, new D { { "name", C.nametag }, { "at", SidFirebase.ServerTime } } } }, x => r = x);
            Check(r.error == "PERMISSION_DENIED", "c can't add itself to a's friends without a request");
            yield return Raw(C, "PATCH", "", new D { { "social/" + B.uid + "/blocked/" + A.uid, null } }, x => r = x);
            Check(r.error == "PERMISSION_DENIED", "c can't change b's block list");
            yield return Raw(C, "GET", "social/" + A.uid, null, x => r = x);
            Check(r.error == "PERMISSION_DENIED", "c can't read a's lists");
            yield return Raw(C, "PATCH", "", new D { { "social/" + B.uid + "/inbox/" + A.uid, new D { { "name", "Fake" }, { "at", SidFirebase.ServerTime } } } }, x => r = x);
            Check(r.error == "PERMISSION_DENIED", "c can't send a request in a's name");

            // unblock, friends again, and it all survives a fresh start
            yield return Run(d => b.Unblock(A.uid, d));
            yield return Run(d => a.Request(B.uid, B.nametag, d));
            Check(err == null, "after unblocking, a can ask again" + (err != null ? " (" + err + ")" : ""));
            yield return Run(d => b.Load(d));
            yield return Run(d => b.Accept(A.uid, d));
            var fresh = new SidFriendsClient(A.uid, A.nametag, d => TokenOf(A, d), this);
            yield return Run(d => fresh.Load(d));
            Check(err == null && fresh.Friends.ContainsKey(B.uid) && fresh.Friends[B.uid].name == B.nametag, "a fresh start (another computer) loads the same friends");

            yield return Invitations(A, B, C);
        }

        // ------------------------------------------------------------ town invitations (SidInvites)
        static SidInvites.Invite Sample(string code, long at) => new SidInvites.Invite { from = "f", code = code, id = "id-" + code + at, at = at, access = "private", players = 2, capacity = 8 };
        static SidInvites.Presence InTown(string code, int players, int capacity, long at) => new SidInvites.Presence { online = true, hasTown = true, at = at, town = SidInvites.TownKey(code), players = players, capacity = capacity };

        /// <summary>What accepting an invitation decides, without the server: every way it must refuse to connect.</summary>
        void InvitationRules()
        {
            Check(SidInvites.TownKey("BJ8MHQ") == SidInvites.TownKey("bj8mhq ") && SidInvites.TownKey("BJ8MHQ").Length == 12 && SidInvites.TownKey("BJ8MHQ") != SidInvites.TownKey("BJ8MHR") && SidInvites.TownKey("") == "",
                "a town's key comes from its code (case and spaces aside), differs between towns, and is empty outside one");
            long now = 1_800_000_000_000;
            var inv = Sample("TOWNAA", now - 60000);
            var copy = Sample("TOWNAA", now - 60000);
            var here = InTown("TOWNAA", 3, 8, now - 5000);
            SidInvites.Verdict V(SidInvites.Invite onServer, SidInvites.Presence p, long at, string mine = null, bool friend = true) => SidInvites.Check(inv, onServer, p, at, mine, friend);
            Check(V(copy, here, now) == SidInvites.Verdict.Ok, "a fresh invitation to a town its sender is in, with room, is good");
            Check(V(copy, here, inv.at + SidInvites.LifetimeMs + 1) == SidInvites.Verdict.Expired, "after " + SidInvites.LifetimeMs / 60000 + " minutes it has expired");
            Check(V(null, here, now) == SidInvites.Verdict.Withdrawn, "one no longer on the server (taken back, or answered elsewhere) can't connect");
            Check(V(Sample("TOWNAA", now - 1000), here, now) == SidInvites.Verdict.Withdrawn, "one replaced by a newer invitation can't connect");
            Check(V(copy, InTown("TOWNBB", 3, 8, now - 5000), now) == SidInvites.Verdict.SenderLeft, "one whose sender has moved to another town can't connect");
            Check(V(copy, new SidInvites.Presence { online = true, hasTown = true, at = now - 5000 }, now) == SidInvites.Verdict.SenderLeft, "one whose sender has left online play can't connect");
            Check(V(copy, InTown("TOWNAA", 8, 8, now - 5000), now) == SidInvites.Verdict.Full, "one to a full town can't connect");
            Check(V(copy, InTown("TOWNAA", 3, 8, now - SidFriends.OnlineWindowMs - 1), now) == SidInvites.Verdict.SenderOffline, "one whose sender went quiet (a crash) can't connect");
            Check(V(copy, null, now) == SidInvites.Verdict.SenderOffline, "one whose sender was never online can't connect");
            Check(V(copy, here, now, friend: false) == SidInvites.Verdict.NotFriend, "one from someone no longer a friend can't connect");
            Check(V(copy, here, now, "TOWNAA") == SidInvites.Verdict.AlreadyHere, "one to the town you're already in says so");
            Check(V(copy, new SidInvites.Presence { online = true, at = now - 5000, code = "TOWNAA" }, now) == SidInvites.Verdict.Ok
                && V(copy, new SidInvites.Presence { online = true, at = now - 5000, code = "TOWNBB" }, now) == SidInvites.Verdict.SenderLeft,
                "a presence without the town (older rules) still catches a sender in another town");
            foreach (SidInvites.Verdict v in Enum.GetValues(typeof(SidInvites.Verdict)))
                if (v != SidInvites.Verdict.Ok) Check(!string.IsNullOrEmpty(SidInvites.Explain(v, "Mia", InTown("TOWNAA", 8, 8, now))), "the player is told why for " + v);
        }

        static D InviteBody(string name, string code, object at) => new D { { "name", name }, { "code", code }, { "access", "private" }, { "players", 2 }, { "capacity", 8 }, { "id", Guid.NewGuid().ToString("N").Substring(0, 16) }, { "at", at } };

        /// <summary>Invitations between real accounts: a and c each in a town of their own, b invited to both.</summary>
        IEnumerator Invitations(Account A, Account B, Account C)
        {
            var a = A.client; var b = B.client; var c = C.client;
            string keyA = SidInvites.TownKey("TOWNAA"), keyC = SidInvites.TownKey("TOWNCC");
            yield return Run(d => a.WritePresence(true, "In an online town", "TOWNAA", (keyA, 2, 8), d));
            if (a.TownRefused) { Check(false, "the server rules include town invitations (publish Docs/firebase/database.rules.json)"); yield break; }
            Check(err == null, "a's presence names its town, how many are in it and its size");
            yield return Run(d => a.Load(d));

            // send, receive, check
            yield return Run(d => a.Invite(B.uid, B.nametag, "TOWNAA", "private", 2, 8, d));
            Check(err == null && a.Invited.ContainsKey(B.uid), "a invites b to its town" + (err != null ? " (" + err + ")" : ""));
            yield return Run(d => b.LoadInvites(false, d));
            b.Invites.TryGetValue(A.uid, out var got);
            Check(got != null && got.code == "TOWNAA" && got.name == A.nametag && got.access == "private" && got.players == 2 && got.capacity == 8 && got.id == a.Invited[B.uid].id,
                "b receives it with a's nametag and the town (private, 2 of 8)");
            Check(got != null && Math.Abs(got.at - b.ServerNowMs) < 120000, "the invitation carries the server's time");
            SidInvites.Invite onServer = null; SidInvites.Presence pa = null;
            IEnumerator Look(SidFriendsClient who, string from)
            {
                onServer = null; pa = null;
                yield return who.ReadInvite(from, (x, e) => { onServer = x; err = e; });
                yield return who.ReadPresenceOf(from, (x, e) => { pa = x; err = err ?? e; });
            }
            yield return Look(b, A.uid);
            var v = SidInvites.Check(got, onServer, pa, b.ServerNowMs, null, true);
            Check(err == null && v == SidInvites.Verdict.Ok, "b's check: a is online, in that town, with room (" + v + ")");

            // decline
            yield return Run(d => b.Answer(A.uid, false, d));
            yield return Run(d => b.LoadInvites(false, d)); yield return Run(d => a.LoadInvites(true, d));
            Check(err == null && !b.Invites.ContainsKey(A.uid) && a.Invited.TryGetValue(B.uid, out var declined) && declined.answer == "declined", "b declines: it leaves b's list and a sees \"declined\"");
            yield return Run(d => a.ClearInvited(B.uid, d));

            // replaced, then taken back
            yield return Run(d => a.Invite(B.uid, B.nametag, "TOWNAA", "private", 2, 8, d));
            yield return Run(d => b.LoadInvites(false, d)); b.Invites.TryGetValue(A.uid, out var older);
            yield return Run(d => a.Invite(B.uid, B.nametag, "TOWNAA", "private", 2, 8, d));
            yield return Look(b, A.uid);
            Check(older != null && SidInvites.Check(older, onServer, pa, b.ServerNowMs, null, true) == SidInvites.Verdict.Withdrawn, "a newer invitation makes the older one unusable");
            yield return Run(d => a.Withdraw(B.uid, d));
            yield return Look(b, A.uid);
            Check(err == null && onServer == null && SidInvites.Check(older, onServer, pa, b.ServerNowMs, null, true) == SidInvites.Verdict.Withdrawn, "a takes it back: b's copy is gone and can't connect");

            // the town changes under an invitation
            yield return Run(d => a.Invite(B.uid, B.nametag, "TOWNAA", "private", 2, 8, d));
            yield return Run(d => b.LoadInvites(false, d)); b.Invites.TryGetValue(A.uid, out got);
            yield return Run(d => a.WritePresence(true, "In an online town", "", (keyA, 8, 8), d));
            yield return Look(b, A.uid);
            Check(got != null && SidInvites.Check(got, onServer, pa, b.ServerNowMs, null, true) == SidInvites.Verdict.Full, "a's town fills up: the invitation reports a full town");
            yield return Run(d => a.WritePresence(true, "Playing in their own town", "", ("", 0, 0), d));
            yield return Look(b, A.uid);
            Check(got != null && SidInvites.Check(got, onServer, pa, b.ServerNowMs, null, true) == SidInvites.Verdict.SenderLeft, "a leaves the town: the invitation has ended");
            yield return Run(d => a.WritePresence(false, "", "", ("", 0, 0), d));
            yield return Look(b, A.uid);
            Check(got != null && SidInvites.Check(got, onServer, pa, b.ServerNowMs, null, true) == SidInvites.Verdict.SenderOffline, "a goes offline: the invitation can't be used");

            // accept
            yield return Run(d => a.WritePresence(true, "In an online town", "TOWNAA", (keyA, 3, 8), d));
            yield return Look(b, A.uid);
            Check(got != null && SidInvites.Check(got, onServer, pa, b.ServerNowMs, null, true) == SidInvites.Verdict.Ok, "back in town with room: the invitation is good again");
            yield return Run(d => b.Answer(A.uid, true, d));
            yield return Run(d => b.LoadInvites(false, d)); yield return Run(d => a.LoadInvites(true, d));
            Check(err == null && !b.Invites.ContainsKey(A.uid) && a.Invited.TryGetValue(B.uid, out var accepted) && accepted.answer == "accepted", "b accepts: it leaves b's list and a sees \"accepted\"");
            yield return Run(d => a.ClearInvited(B.uid, d));

            // two towns at once: c (b's friend too) is somewhere else
            yield return Run(d => c.Request(B.uid, B.nametag, d));
            yield return Run(d => b.Load(d));
            yield return Run(d => b.Accept(C.uid, d));
            yield return Run(d => c.Load(d));
            yield return Run(d => c.WritePresence(true, "In an online town", "TOWNCC", (keyC, 1, 8), d));
            yield return Run(d => a.Invite(B.uid, B.nametag, "TOWNAA", "private", 3, 8, d));
            yield return Run(d => c.Invite(B.uid, B.nametag, "TOWNCC", "public", 1, 8, d));
            Check(err == null, "c invites b to another town" + (err != null ? " (" + err + ")" : ""));
            yield return Run(d => b.LoadInvites(false, d));
            b.Invites.TryGetValue(A.uid, out var fromA); b.Invites.TryGetValue(C.uid, out var fromC);
            Check(fromA != null && fromC != null && fromA.code == "TOWNAA" && fromC.code == "TOWNCC" && fromC.access == "public", "b holds both invitations, each to its own sender's town");
            yield return Look(b, C.uid);
            var presenceC = pa;
            Check(fromC != null && SidInvites.Check(fromC, onServer, presenceC, b.ServerNowMs, null, true) == SidInvites.Verdict.Ok, "c's invitation checks out against c's town");
            yield return Look(b, A.uid);
            Check(fromA != null && SidInvites.Check(fromA, onServer, pa, b.ServerNowMs, null, true) == SidInvites.Verdict.Ok
                && SidInvites.Check(fromA, onServer, presenceC, b.ServerNowMs, null, true) == SidInvites.Verdict.SenderLeft,
                "a's checks out against a's town, and never against c's");

            // the rules
            SidFirebase.Reply r = null;
            yield return Raw(C, "PATCH", "", new D { { "social/" + A.uid + "/invites/" + C.uid, InviteBody(C.nametag, "TOWNCC", SidFirebase.ServerTime) } }, x => r = x);
            Check(r.error == "PERMISSION_DENIED", "c can't invite a (not friends)");
            yield return Raw(C, "PATCH", "", new D { { "social/" + B.uid + "/invites/" + A.uid, InviteBody(A.nametag, "TOWNCC", SidFirebase.ServerTime) } }, x => r = x);
            Check(r.error == "PERMISSION_DENIED", "c can't send an invitation in a's name");
            yield return Raw(A, "PATCH", "", new D { { "social/" + B.uid + "/invites/" + A.uid, InviteBody(A.nametag, "TOWNAA", 1000.0) } }, x => r = x);
            Check(r.error == "PERMISSION_DENIED", "an invitation can't be backdated or made to last longer");
            yield return Raw(C, "PATCH", "", new D { { "social/" + A.uid + "/invited/" + B.uid + "/answer", "accepted" } }, x => r = x);
            Check(r.error == "PERMISSION_DENIED", "c can't answer a's invitation for b");
            yield return Raw(C, "GET", "social/" + B.uid + "/invites", null, x => r = x);
            Check(r.error == "PERMISSION_DENIED", "c can't read b's invitations");
            yield return Raw(A, "GET", "presence/" + C.uid, null, x => r = x);
            Check(r.error == "PERMISSION_DENIED", "a can't see which town c is in (not friends)");

            yield return Run(d => a.Withdraw(B.uid, d));
            yield return Run(d => c.Withdraw(B.uid, d));
            yield return Run(d => b.LoadInvites(false, d));
            Check(err == null && b.Invites.Count == 0, "taking both back leaves b with none");
        }

        IEnumerator Cleanup()
        {
            int deleted = 0;
            foreach (var a in made)
            {
                if (a.token == null) continue;
                if (a.client != null) yield return a.client.Load(e => { });          // what it holds now, to clear from the others too
                var social = a.client != null ? a.client.CleanupPatch() : new D { { "social/" + a.uid, null }, { "presence/" + a.uid, null } };
                SidFirebase.Reply r = null;
                yield return SidFirebase.Db("PATCH", "", a.token, social, x => r = x);
                if (!r.Ok) Debug.LogWarning("friends test: cleanup of " + a.nametag + " social: " + r.error);
                yield return SidFirebase.Db("PUT", "rewards/" + a.uid + "/gone", a.token, SidFirebase.ServerTime, x => { });
                yield return SidFirebase.Db("PATCH", "", a.token, new D { { "users/" + a.uid, null }, { "nametags/" + SidNametag.Key(a.nametag), null } }, x => r = x);
                yield return SidFirebase.Auth("delete", new D { { "idToken", a.token } }, x => r = x);
                if (r.Ok) deleted++;
            }
            Check(deleted == made.Count, "deleted the " + made.Count + " test accounts and their data");
        }
    }
}
