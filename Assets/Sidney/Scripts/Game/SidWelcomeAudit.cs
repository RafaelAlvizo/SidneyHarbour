using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>Opt-in (-sidneyWelcomeAudit &lt;dir&gt; -sidneySaveDir &lt;dir&gt;) checks of the Welcome Mail and its one-time welcome gift (SidAccount.WelcomeCoins),
    /// with the database answered by a copy of the rules for rewards/&lt;uid&gt;/welcome (write once, own account, accounts made after
    /// the cutoff): a new account, repeated opening, two sessions, a new sign-in on another computer, another town, an existing
    /// account, a failed request and a dropped connection.  Also checks the neighbours (the fisherman at the fishing port) after
    /// the story text was removed.</summary>
    public sealed class SidWelcomeAudit : MonoBehaviour
    {
        readonly List<string> lines = new List<string>();
        string folder; int failures, errors; bool finished;
        // the pretend server
        readonly Dictionary<string, Dictionary<string, object>> server = new Dictionary<string, Dictionary<string, object>>();
        readonly Dictionary<string, long> createdAt = new Dictionary<string, long>();
        string mode = "ok";                   // ok | down | dropAfterWrite | norules | oldrules
        int puts;
        readonly Dictionary<string, long> marks = new Dictionary<string, long>();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (SidSave.Arg("-sidneyWelcomeAudit") != null && SidSave.Arg("-sidneySaveDir") != null)
                new GameObject("Welcome gift checks").AddComponent<SidWelcomeAudit>();
        }
        void Awake()
        {
            folder = Path.GetFullPath(SidSave.Arg("-sidneyWelcomeAudit")); Directory.CreateDirectory(folder);
            Application.logMessageReceived += Log;
            StartCoroutine(Run()); StartCoroutine(Watchdog());
        }
        void OnDestroy() { Application.logMessageReceived -= Log; SidAccount.TestDb = null; }
        void Log(string m, string s, LogType t) { if (t == LogType.Error || t == LogType.Exception) { errors++; Write("ERROR " + m); } }
        void Write(string line) { lines.Add(line); File.WriteAllLines(Path.Combine(folder, "checks.txt"), lines); }
        void Check(bool ok, string label) { if (!ok) failures++; Write((ok ? "PASS " : "FAIL ") + label); }
        IEnumerator Watchdog() { yield return new WaitForSecondsRealtime(240); if (!finished) { Check(false, "completes within four minutes"); Finish(); } }
        void Finish() { if (finished) return; finished = true; Write("RESULT " + (failures == 0 && errors == 0 ? "PASS" : "FAIL") + " failures=" + failures + " errors=" + errors); Application.Quit(failures == 0 && errors == 0 ? 0 : 1); }

        // ------------------------------------------------------------ the pretend database (the rules of rewards/<uid>/welcome)
        SidFirebase.Reply Db(string method, string path, object body)
        {
            if (mode == "down") return new SidFirebase.Reply { error = "NETWORK", message = "offline" };
            string uid = path.Split('/')[1];
            if (mode == "norules" && path.StartsWith("rewards/")) return new SidFirebase.Reply { status = 401, error = "PERMISSION_DENIED", message = "Permission denied" };   // rewards rules not published
            if (path.StartsWith("users/"))                                                                         // the published rules: the owner may write stats/welcomeAt
            {
                if (method == "GET") return new SidFirebase.Reply { status = 200, text = marks.TryGetValue(path, out var mk) ? mk.ToString() : "null" };
                puts++; marks[path] = SidFirebase.ServerNow; return new SidFirebase.Reply { status = 200, text = "{}" };
            }
            if (method == "GET")
                return new SidFirebase.Reply { status = 200, text = server.TryGetValue(path, out var v) ? "{\"at\":" + v["at"] + ",\"coins\":" + v["coins"] + "}" : "null" };
            puts++;
            int coins = body is Dictionary<string, object> d && d.TryGetValue("coins", out var c) && c is int ci ? ci : -1;
            bool allowed = !server.ContainsKey(path)                                                              // write once
                && createdAt.TryGetValue(uid, out var made) && made >= SidAccount.WelcomeCutoffMs                  // accounts made after the cutoff
                && (coins == SidAccount.WelcomeCoins && mode != "oldrules" || coins == SidAccount.WelcomeCoinsBeforeRescale);   // the rules accept both; "oldrules" = before the rescale
            if (!allowed) return new SidFirebase.Reply { status = 401, error = "PERMISSION_DENIED", message = "Permission denied" };
            server[path] = new Dictionary<string, object> { { "at", SidFirebase.ServerNow }, { "coins", coins } };
            if (mode == "dropAfterWrite") return new SidFirebase.Reply { error = "NETWORK", message = "dropped" };      // it landed, the answer didn't
            return new SidFirebase.Reply { status = 200, text = "{}" };
        }

        // ------------------------------------------------------------ helpers
        IEnumerator Until(System.Func<bool> p, float s = 30) { float end = Time.realtimeSinceStartup + s; while (!p() && Time.realtimeSinceStartup < end) yield return null; }
        IEnumerator StartTown(string name)
        {
            if (SidGame.I.Started) { SidGame.I.QuitToMenu(); yield return new WaitForSecondsRealtime(1); }
            SidGame.I.NewGame(name, new SidLook());
            yield return Until(() => SidGame.I.Started && SidGame.I.Mode == SidGame.GameMode.Play, 60);
            yield return new WaitForSecondsRealtime(2);
        }
        void OpenMail() { if (SidGame.I.Mode != SidGame.GameMode.Play) { SidWindows.CloseAll(); SidGame.I.Resume(); } SidGame.I.Interact(FindMailboxTarget()); }
        SidInteractable FindMailboxTarget()
        {
            var home = SidHousing.I ? SidHousing.I.Mine : null;
            if (home != null && home.mailbox) return home.mailbox;
            var t = new GameObject("Test mailbox").AddComponent<SidInteractable>(); t.kind = SidKind.Mailbox; return t;
        }
        IEnumerator Open() { OpenMail(); for (int i = 0; i < 6; i++) yield return null; }
        void Close() { SidWindows.CloseAll(); SidGame.I.Resume(); }
        static string LetterText()
        {
            var r = SidUI.RootRT; if (!r) return "";
            return string.Join("\n", r.GetComponentsInChildren<UnityEngine.UI.Text>(true).Where(t => t.gameObject.activeInHierarchy).Select(t => t.text));
        }
        int Coins => SidSave.State.coins;
        void SignIn(string uid, long made, long auth) { createdAt[uid] = made; SidAccount.TestSignIn(uid, made, auth); }

        IEnumerator Run()
        {
            yield return new WaitForSecondsRealtime(4);
            SidAccount.TestDb = Db;
            long newer = SidAccount.WelcomeCutoffMs + 60000, older = SidAccount.WelcomeCutoffMs - 86400000L;

            // ---- a brand-new account
            yield return StartTown("Welcome one");
            int start = Coins;
                        SignIn("newbie", newer, newer);
            Check(SidAccount.WelcomeLetterDue && SidAccount.WelcomeNewAccount && !SidAccount.WelcomeClaimed, "a new account has the Welcome Mail waiting");
            yield return Open();
            Check(SidGame.I.Mode == SidGame.GameMode.Window, "opening the mailbox opens the Welcome Mail");
            Check(Coins == start + SidAccount.WelcomeCoins, "the reward is exactly " + SidAccount.WelcomeCoins + " coins (" + start + " -> " + Coins + ")");
            string text = LetterText();
            Check(text.Contains(SidAccount.WelcomeCoins + " coins") && text.Contains("Welcome"), "the letter tells the player about the " + SidAccount.WelcomeCoins + "-coin reward");
            Check(SidAccount.WelcomeClaimed && !SidAccount.WelcomeUnpaid && server.ContainsKey("rewards/newbie/welcome"), "the claim is recorded on the account (server) and the payment is settled");
            Close();

            // ---- opening it again, and again
            for (int i = 0; i < 5; i++) { yield return Open(); Close(); }
            Check(Coins == start + SidAccount.WelcomeCoins, "reopening the mail five times pays nothing more (" + Coins + ")");
            Check(puts == 1, "only one write reached the server (" + puts + ")");
            yield return Open(); Check(LetterText().Contains("already in your purse"), "a re-read letter says the gift was already collected"); Close();

            // ---- two sessions at once / another computer that does not know yet
            SidAccount.TestSignIn("newbie", newer, newer);          // a fresh local copy: no memory of the claim
            int before = Coins;
            SidAccount.WelcomeResult res = SidAccount.WelcomeResult.Failed; { bool got = false; SidAccount.ClaimWelcome((r, m) => { res = r; got = true; }); yield return Until(() => got, 5); }
            Check(res == SidAccount.WelcomeResult.AlreadyClaimed && Coins == before, "a second session or computer asking again is told it was claimed, no coins (" + res + ")");
            yield return Open(); Close();
            Check(Coins == before && SidAccount.WelcomeClaimed, "logging out and back in does not make the gift claimable again (" + Coins + ")");

            // ---- another town with the same account
            yield return StartTown("Welcome two");
            SidAccount.TestSignIn("newbie", newer, newer);
            int second = Coins; yield return Open(); Close();
            Check(Coins == second, "joining another town gives no second gift (" + second + " -> " + Coins + ")");
            Check(server.Count(k => k.Key.Contains("newbie")) == 1 && puts >= 1, "the server still holds exactly one gift record for the account after the other town (" + puts + " attempts, the later ones refused)");

            // ---- an account that existed before
            SignIn("veteran", older, older);
            Check(!SidAccount.WelcomeLetterDue && !SidAccount.WelcomeNewAccount, "an existing account has no Welcome Mail");
            int vet = Coins; yield return Open(); Close();
            Check(Coins == vet, "an existing account gets no coins from its mailbox");
            res = SidAccount.WelcomeResult.Granted; { bool got = false; SidAccount.ClaimWelcome((r, m) => { res = r; got = true; }); yield return Until(() => got, 5); }
            Check(res == SidAccount.WelcomeResult.NotEligible && Coins == vet, "and a direct claim is refused for it (" + res + ")");
            Check(Db("PUT", "rewards/veteran/welcome", new Dictionary<string, object> { { "coins", SidAccount.WelcomeCoins } }).error == "PERMISSION_DENIED", "the server rules refuse the existing account's write too");
            Check(Db("PUT", "rewards/newbie/welcome", new Dictionary<string, object> { { "coins", SidAccount.WelcomeCoins } }).error == "PERMISSION_DENIED", "and a second write for a new account");
            Check(Db("PUT", "rewards/other/welcome", new Dictionary<string, object> { { "coins", SidAccount.WelcomeCoins } }).error == "PERMISSION_DENIED", "and an account the database does not know");

            // ---- the request fails: nothing is paid, and it is delivered once when it works
            SignIn("late", newer, newer); mode = "down";
            int late = Coins; yield return Open();
            Check(Coins == late && SidGame.I.Mode == SidGame.GameMode.Window && LetterText().Contains("couldn't deliver"), "no connection: no coins, the letter explains it is held (" + Coins + ")");
            Close(); mode = "ok";
            yield return Open(); Close();
            Check(Coins == late + SidAccount.WelcomeCoins, "once the connection is back the gift is delivered (" + late + " -> " + Coins + ")");
            yield return Open(); Close();
            Check(Coins == late + SidAccount.WelcomeCoins, "and not again");

            // ---- the answer is lost after the server wrote the gift: still exactly once
            SignIn("flaky", newer, newer); mode = "dropAfterWrite";
            int flaky = Coins; yield return Open(); Close(); mode = "ok";
            Check(Coins == flaky + SidAccount.WelcomeCoins, "a dropped answer after the write still pays once (" + flaky + " -> " + Coins + ")");
            yield return Open(); Close();
            Check(Coins == flaky + SidAccount.WelcomeCoins, "and never twice");

            // ---- the game closed after the server paid but before the coins were saved
            SignIn("crash", newer, newer);
            res = SidAccount.WelcomeResult.Failed; { bool got = false; SidAccount.ClaimWelcome((r, m) => { res = r; got = true; }); yield return Until(() => got, 5); }
            int crash = Coins;
            Check(res == SidAccount.WelcomeResult.Granted && SidAccount.WelcomeUnpaid, "the server pays before the coins are saved");
            yield return Open(); Close();
            Check(Coins == crash + SidAccount.WelcomeCoins && !SidAccount.WelcomeUnpaid, "the unsaved payment is made good once, when the mail is opened (" + crash + " -> " + Coins + ")");
            yield return Open(); Close();
            Check(Coins == crash + SidAccount.WelcomeCoins, "and only once");

            // ---- the rewards rules are not published yet: the claim is kept on the account itself, still once
            SignIn("plain", newer, newer); mode = "norules";
            int plain = Coins; yield return Open(); Close();
            Check(Coins == plain + SidAccount.WelcomeCoins && marks.ContainsKey("users/plain/stats/welcomeAt"), "without the rewards rules the gift is still paid and recorded on the account (" + plain + " -> " + Coins + ")");
            for (int i = 0; i < 3; i++) { yield return Open(); Close(); }
            Check(Coins == plain + SidAccount.WelcomeCoins, "and reopening pays nothing more");
            SidAccount.TestSignIn("plain", newer, newer);           // another computer: no local memory
            yield return Open(); Close();
            Check(Coins == plain + SidAccount.WelcomeCoins, "another computer is told it was claimed (" + Coins + ")");
            mode = "ok";

            // ---- the rules published before the economy rescale (they only accept 100): the gift still arrives, in full, once
            SignIn("oldrules", newer, newer); mode = "oldrules";
            int old = Coins; yield return Open(); Close();
            Check(Coins == old + SidAccount.WelcomeCoins && server.TryGetValue("rewards/oldrules/welcome", out var rec) && (int)rec["coins"] == SidAccount.WelcomeCoinsBeforeRescale,
                "with the older rules the claim is written as before and the full " + SidAccount.WelcomeCoins + " coins are paid (" + old + " -> " + Coins + ")");
            for (int i = 0; i < 3; i++) { yield return Open(); Close(); }
            Check(Coins == old + SidAccount.WelcomeCoins, "and reopening pays nothing more");
            mode = "ok";

            // ---- the neighbours stay, the fisherman at the port first
            var hal = SidCast.Get("hal");
            Check(hal != null && hal.shop == "fishmarket" && hal.day.Any(s => s.act == Act.Fish), "Hal, the fisherman, is still in the cast with his fish market and fishing hours");
            Check(SidCast.People.Count >= 14, "the whole cast is still there (" + SidCast.People.Count + ")");
            var npcs = SidNPC.All.Where(n => n).ToList();
            Check(npcs.Any(n => n.person.id == "hal"), "Hal is standing in town (" + npcs.Count + " neighbours)");
            Check(npcs.All(n => !string.IsNullOrEmpty(n.Greeting(false)) && !string.IsNullOrEmpty(n.Greeting(true))), "every neighbour still greets");
            var fishing = FindObjectsByType<SidInteractable>(FindObjectsInactive.Include).Where(t => t.kind == SidKind.Fishing).ToList();
            Check(fishing.Count > 0, "the fishing spots are still there (" + fishing.Count + ")");
            Check(SidCast.ForShop("books") != null && SidCast.ForShop("market") != null && SidCast.ForShop("flowers") != null, "the shopkeepers still run their shops");
            Check(SidCast.People.All(p => string.IsNullOrEmpty(p.name) == false && p.day != null && p.day.Length > 0), "every neighbour keeps a name and a daily schedule");
            Finish();
        }
    }
}
