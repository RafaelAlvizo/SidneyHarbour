using System;
using System.Collections;
using System.IO;
using System.Linq;
using UnityEngine;
using D = System.Collections.Generic.Dictionary<string, object>;

namespace SidneyHarbor.Game
{
    /// <summary>The Harbour Office end-to-end test's hands and eyes inside the game (only with
    /// <c>-sidneyAdminTest &lt;config.json&gt;</c>, run by SidneyAdmin/tests/game-e2e.mjs against the Firebase emulators,
    /// together with -sidneyFirebaseConfig and -sidneySaveDir).  It signs in with the test account, starts a game when
    /// asked, and every half second writes what the integration is doing (session, radio, weather, moderation, where the
    /// player stands) to a status file.  The test script drives the admin side and reads that file; requests to the game
    /// (start playing, go to the title, move away, take a screenshot, quit) arrive through a small commands file.  Like a
    /// real player it confirms Harbour Office cards after a moment.  Nothing here runs in a normal game.</summary>
    public class SidAdminTest : MonoBehaviour
    {
        [Serializable] sealed class Config { public string email = "", password = "", status = "", commands = "", shots = ""; public bool autoConfirm = true; }

        Config cfg;
        int lastSeq = -1;
        float cardSince = -1;
        string note = "";

        /// <summary>Also called from SidGame.Start: a build can miss a new [RuntimeInitializeOnLoadMethod] in its generated
        /// list (it happened to the first Harbour Office build), so startup doesn't rely on that alone.</summary>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        internal static void Boot()
        {
            if (FindAnyObjectByType<SidAdminTest>()) return;              // already running (Boot is called twice)
            var args = Environment.GetCommandLineArgs();
            int i = Array.FindIndex(args, a => string.Equals(a, "-sidneyAdminTest", StringComparison.OrdinalIgnoreCase));
            if (i < 0 || i + 1 >= args.Length || !File.Exists(args[i + 1])) return;
            var go = new GameObject("Sidney Admin Test");
            DontDestroyOnLoad(go);
            var t = go.AddComponent<SidAdminTest>();
            t.cfg = JsonUtility.FromJson<Config>(File.ReadAllText(args[i + 1]));
        }

        IEnumerator Start()
        {
            while (!SidGame.I || SidAccount.Current == SidAccount.Status.Restoring) yield return null;
            yield return new WaitForSecondsRealtime(1f);
            if (!SidAccount.SignedIn)
            {
                string err = null; bool done = false;
                SidAccount.SignIn(cfg.email, cfg.password, false, e => { err = e; done = true; });
                while (!done) yield return null;
                note = err == null ? "signed in" : "sign-in failed: " + err;
            }
            StartCoroutine(Loop());
        }

        IEnumerator Loop()
        {
            while (true)
            {
                Commands();
                AutoConfirm();
                WriteStatus();
                yield return new WaitForSecondsRealtime(0.5f);
            }
        }

        // ------------------------------------------------------------ requests from the test script
        void Commands()
        {
            if (string.IsNullOrEmpty(cfg.commands) || !File.Exists(cfg.commands)) return;
            D c;
            try { c = SidneyJson.Parse(File.ReadAllText(cfg.commands)) as D; } catch { return; }
            if (c == null) return;
            int seq = c.I("seq", -1);
            if (seq == lastSeq) return;
            lastSeq = seq;
            var g = SidGame.I;
            switch (c.S("do"))
            {
                case "play":
                    if (g && !g.Started)
                    {
                        if (SidSave.HasSave) g.Continue(); else g.NewGame(SidSave.Settings.playerName, new SidLook());
                    }
                    break;
                case "title": if (g && g.Started) g.QuitToMenu(); break;
                case "wander":
                    // walk off somewhere far from home (the send-home check)
                    if (g && g.Started && SidPlayer.I) g.PlaceAt(new SidSpawn { pos = SidPlayer.I.transform.position + new Vector3(40, 0, 25), yaw = 0 });
                    break;
                case "shot":
                    if (!string.IsNullOrEmpty(cfg.shots)) { Directory.CreateDirectory(cfg.shots); ScreenCapture.CaptureScreenshot(Path.Combine(cfg.shots, c.S("name", "shot") + ".png")); }
                    break;
                case "hostLan": SidOnline.TestHostLan((ushort)c.I("port", 7797), "127.0.0.1"); break;
                case "joinLan": SidOnline.TestJoinLan(c.S("address", "127.0.0.1:7797"), c.Has("ticket") ? c.S("ticket") : null); break;
                case "leaveOnline": SidOnline.Leave(); break;
                case "playPublic": SidOnline.FindPublicTown(); break;
                case "openTab": SidTownPanel.Open(); break;
                case "chat": SidChatCommands.Run(c.S("text")); break;          // an admin chat command, as if typed in the chat box
                case "quit": Application.Quit(); break;
            }
        }

        /// <summary>Like a player: read a Harbour Office card for a moment, then press its button.</summary>
        void AutoConfirm()
        {
            var open = SidModeration.OpenCard;
            if (!cfg.autoConfirm || !open) { cardSince = -1; return; }
            if (cardSince < 0) { cardSince = Time.unscaledTime; return; }
            if (Time.unscaledTime - cardSince > 2.5f && SidWindows.IsTracked(open)) { SidWindows.CloseTop(); cardSince = -1; }
        }

        // ------------------------------------------------------------ what the game is doing
        void WriteStatus()
        {
            if (string.IsNullOrEmpty(cfg.status)) return;
            var g = SidGame.I; var w = SidWorld.I; var wx = SidWeather.I; var r = SidRadio.I; var pl = SidPlayer.I;
            var pos = pl ? pl.transform.position : Vector3.zero;
            var s = new D
            {
                { "t", SidFirebase.LocalNow }, { "note", note },
                { "account", SidAccount.Current.ToString() }, { "uid", SidAccount.Uid ?? "" },
                { "linkRunning", SidLiveLink.Running }, { "session", SidLiveLink.SessionId ?? "" }, { "heartbeatOk", SidLiveLink.HeartbeatOk },
                { "staffLevel", SidLiveLink.StaffLevel }, { "serverClockKnown", SidFirebase.ServerClockKnown }, { "serverNow", SidFirebase.ServerNow },
                { "started", g && g.Started }, { "mode", g ? g.Mode.ToString() : "" },
                { "blocked", SidModeration.Blocked }, { "blockedMessage", SidModeration.BlockedMessage ?? "" },
                { "maintenanceBlocks", SidHarbourOffice.MaintenanceBlocks }, { "maintenanceCountdown", Math.Round(SidHarbourOffice.MaintenanceCountdown, 1) },
                { "lastCard", SidModeration.LastCard }, { "cardsShown", SidModeration.CardsShown }, { "cardOpen", SidModeration.OpenCard != null },
                { "lastAnnouncement", SidHarbourOffice.LastAnnouncement },
                { "online", SidOnline.InSession }, { "isHost", SidOnline.IsHost }, { "townPlayers", SidNetPlayer.All.Count(p => p && p.IsSpawned) },
                { "verifiedVisitors", SidOnline.VerifiedVisitors }, { "townCode", SidOnline.Code ?? "" }, { "migrating", SidOnline.Migrating }, { "tabOpen", SidTownPanel.IsOpen }, { "onlineStatus", SidOnline.Status ?? "" }, { "onlineProblem", SidOnline.LastProblem.ToString() },
                { "radio", r == null ? null : new D { { "status", r.Current.ToString().ToLowerInvariant() }, { "detail", r.Detail }, { "rev", r.Rev }, { "pos", Math.Round(r.Position, 2) },
                    { "audible", r.Audible }, { "clip", r.ClipName }, { "gameMusicDuck", SidAudio.I ? Math.Round(SidAudio.I.RadioDuck, 2) : 0 } } },
                { "weather", w == null ? null : new D { { "admin", w.AdminWeather }, { "choice", w.WeatherChoice }, { "saved", w.SavedWeatherChoice },
                    { "targetRain", wx ? Math.Round(wx.TargetRain, 3) : -1 }, { "rain", wx ? Math.Round(wx.Rain, 3) : -1 }, { "state", wx ? wx.State.ToString() : "" } } },
                { "player", new D { { "x", Math.Round(pos.x, 2) }, { "y", Math.Round(pos.y, 2) }, { "z", Math.Round(pos.z, 2) } } },
                { "home", HomeLabel() },
                { "coins", g && g.Started ? SidSave.State.coins : -1 }, { "clockMinutes", g && g.Started ? Math.Round(SidSave.State.minutes, 1) : -1 },
                { "rewardsAdded", SidModeration.RewardsAdded }, { "lastReward", SidModeration.LastReward },
                { "commandReplies", SidChatCommands.Replies }, { "lastCommandReply", SidChatCommands.LastReply }, { "commandsAvailable", SidChatCommands.Available },
            };
            try
            {
                var tmp = cfg.status + ".tmp";
                File.WriteAllText(tmp, SidFirebase.Json(s));
                if (File.Exists(cfg.status)) File.Delete(cfg.status);
                File.Move(tmp, cfg.status);
            }
            catch (Exception e) { Debug.LogWarning("admin test: status not written (" + e.Message + ")"); }
        }

        static object HomeLabel()
        {
            var h = SidGame.HomeSpawn != null ? SidGame.HomeSpawn() : null;
            if (h.HasValue) return new D { { "kind", "house" }, { "x", Math.Round(h.Value.pos.x, 2) }, { "z", Math.Round(h.Value.pos.z, 2) } };
            var mail = SidWorld.I ? SidWorld.I.Poi("home_spot", "mailbox") : null;
            var p = mail != null ? mail.V3("pos") : Vector3.zero;
            return new D { { "kind", "bevan" }, { "x", Math.Round(p.x, 2) }, { "z", Math.Round(p.z + 2.2f, 2) } };
        }
    }
}
