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
                if (Time.realtimeSinceStartup - started > 300) { Check(false, "the scenario ran past 5 minutes"); break; }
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
            yield return SidFirebase.Db("PATCH", "", a.token, new D
            {
                { "nametags/" + key, new D { { "uid", a.uid }, { "name", a.nametag }, { "at", SidFirebase.ServerTime } } },
                { "users/" + a.uid + "/nametag", a.nametag }, { "users/" + a.uid + "/nametagKey", key }, { "users/" + a.uid + "/createdAt", SidFirebase.ServerTime },
            }, x => r = x);
            Check(r.Ok, "account " + letter + " has nametag " + a.nametag + (r.Ok ? "" : " (" + r.error + ")"));
            a.client = new SidFriendsClient(a.uid, a.nametag, done => TokenOf(a, done), this);
        }

        IEnumerator Raw(Account who, string method, string path, object body, Action<SidFirebase.Reply> got) => SidFirebase.Db(method, path, who.token, body, got);

        // ------------------------------------------------------------ the scenario
        IEnumerator Scenario()
        {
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
                yield return SidFirebase.Db("PATCH", "", a.token, new D { { "users/" + a.uid, null }, { "nametags/" + SidNametag.Key(a.nametag), null } }, x => r = x);
                yield return SidFirebase.Auth("delete", new D { { "idToken", a.token } }, x => r = x);
                if (r.Ok) deleted++;
            }
            Check(deleted == made.Count, "deleted the " + made.Count + " test accounts and their data");
        }
    }
}
