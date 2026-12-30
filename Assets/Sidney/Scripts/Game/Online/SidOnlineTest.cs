using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Unity.Netcode;
using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>Automated online check for several copies of the built game on one machine (Tools/test_online_on_d.ps1):
    /// -sidneyOnlineTest ROLE -sidneyOnlineTestOut DIR [-sidneyOnlineTestScript host|walker] [-sidneyOnlineTestSeconds N]
    /// [-sidneyOnlineTestQuitAt N], together with the usual -sidneyOnlineHostLan / -sidneyOnlineJoinLan.
    /// It plays a fixed routine (walking, jogging, emotes, sitting, a teleport, a chat line), logs where this player and
    /// every remote avatar are against Netcode server time (ROLE-samples.csv, compared by Tools/online_test_report.py),
    /// checks ownership / camera / duplicates (ROLE-checks.txt), takes screenshots of the others, then quits.
    /// The car routines (carhost / carguest / carthird) are in SidOnlineTestCars.cs, the sleeping-together routines
    /// (sleephost / sleepguest / sleepstay / sleepthird / nighthost / nightguest) in SidOnlineTestSleep.cs, the public / private town routines
    /// (srvhold / srvprobe / srvopen / srvpublic) in SidOnlineTestServers.cs, the homes routines (homehost / homeguest) in
    /// SidOnlineTestHomes.cs, the Restaurant & Bar routines (restohost / restoguest) in SidOnlineTestRestaurant.cs, the coffee shop routines (cafehost / cafeguest) in SidOnlineTestCafe.cs, the car-bump routines (bumphost / bumpguest / bumpthird) in SidOnlineTestBump.cs, the photo mode routines (photohost / photoguest) in SidOnlineTestPhoto.cs, the fishing routines (fishhost / fishguest) in SidOnlineTestFishing.cs.</summary>
    [DefaultExecutionOrder(-50)]          // drives the walk before SidNetPlayer (order 0) reads it in LateUpdate
    public partial class SidOnlineTest : MonoBehaviour
    {
        string role, dir, script; float seconds = 60, quitAt = -1;
        readonly List<string> samples = new List<string>(), checks = new List<string>(), events = new List<string>();
        float t0 = -1, sampleTimer; int fails;
        // scripted walking
        Vector3 walkCenter, walkDir; float walkSpeed, walkRadius, walkAngle; bool circle, line; float lineSign = 1, lineTravel;
        readonly HashSet<string> seen = new HashSet<string>();
        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        static string Arg(string flag)
        {
            var a = Environment.GetCommandLineArgs();
            int i = Array.FindIndex(a, x => string.Equals(x, flag, StringComparison.OrdinalIgnoreCase));
            return i >= 0 && i + 1 < a.Length ? a[i + 1] : null;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (Arg("-sidneyOnlineTest") == null) return;
            Application.runInBackground = true;      // several copies share one desktop: only one can have focus
            var go = new GameObject("Online test"); DontDestroyOnLoad(go); go.AddComponent<SidOnlineTest>();
        }

        void Awake()
        {
            role = Arg("-sidneyOnlineTest") ?? "player";
            dir = Arg("-sidneyOnlineTestOut") ?? Path.Combine(Application.dataPath, "..", "OnlineTest");
            script = Arg("-sidneyOnlineTestScript") ?? (role == "host" ? "host" : "walker");
            if (float.TryParse(Arg("-sidneyOnlineTestSeconds"), NumberStyles.Float, Inv, out var s)) seconds = s;
            if (float.TryParse(Arg("-sidneyOnlineTestQuitAt"), NumberStyles.Float, Inv, out var q)) quitAt = q;
            Directory.CreateDirectory(dir);
            Application.logMessageReceived += (c, st, type) => { if (type == LogType.Exception || type == LogType.Error) Event("ERR " + c.Split('\n')[0]); };
            samples.Add("t,server,who,client,name,x,y,z,yaw,anim,flags,visible,model,avatarAnim");
            StartCoroutine(Run());
        }

        void Event(string e) { events.Add(Now().ToString("0.00", Inv) + " " + e); SidOnline.Log("[test " + role + "] " + e); }
        float Now() => t0 < 0 ? 0 : Time.unscaledTime - t0;
        void Check(bool ok, string what) { checks.Add((ok ? "PASS " : "FAIL ") + what); if (!ok) fails++; }

        IEnumerator Run()
        {
            if (script == "lobby") { yield return LobbyShots(); yield break; }
            if (script == "friendvisit") { yield return FriendVisit(); yield break; }
            if (script == "srvprobe") { yield return ProbeRoutine(); yield break; }      // starts on the title screen (SidOnlineTestServers.cs)
            var lobbyAction = Arg("-sidneyOnlineTestLobby");
            if (lobbyAction != null) yield return EnterFromLobby(lobbyAction);
            if (script == "nightsolo")
            {
                float deadline = Time.unscaledTime + 90;
                while (!(SidGame.I && SidGame.I.Started && SidGame.I.Mode == SidGame.GameMode.Play) && Time.unscaledTime < deadline) yield return null;
                if (!SidGame.I || !SidGame.I.Started) { Check(false, "solo game started"); Write(true); Application.Quit(); yield break; }
                t0 = Time.unscaledTime;
                yield return NightSoloRoutine();
                Check(!events.Any(e => e.Contains(" ERR ")), "no errors or exceptions logged");
                Write(true); Application.Quit(); yield break;
            }
            // the session and our own game must both be up
            float give = Time.unscaledTime + (script == "boats" ? 360 : 90);       // four copies loading on one machine are slow
            while (!(SidOnline.InSession && SidGame.I && SidGame.I.Started && SidGame.I.Mode == SidGame.GameMode.Play && SidNetPlayer.Local) && Time.unscaledTime < give) yield return null;
            if (!SidOnline.InSession || !SidNetPlayer.Local) { Check(false, "joined a session within 90 s"); Finish(); yield break; }
            t0 = Time.unscaledTime;
            Event("in session " + SidOnline.Kind + " " + SidOnline.Code + " as client " + SidOnline.Net.LocalClientId + (SidOnline.IsHost ? " (host)" : ""));
            Check(true, "joined a session (" + SidOnline.Kind + ", client " + SidOnline.Net.LocalClientId + ")");
            try { File.WriteAllText(Path.Combine(dir, role + "-code.txt"), SidOnline.Code ?? ""); } catch { }    // the test script hands a Relay code to the visitors
            if (SidPlayer.I) SidPlayer.I.frozen = true;            // no keyboard here: the routine drives the player
            yield return script == "host" ? HostRoutine() : script == "boats" ? BoatRoutine() : script == "carhost" ? CarHostRoutine() : script == "carguest" ? CarGuestRoutine() : script == "carthird" ? CarThirdRoutine() : script == "callhost" ? CallHostRoutine() : script == "callguest" ? CallGuestRoutine()
                : script == "lighthost" ? LightHostRoutine() : script == "lightguest" ? LightGuestRoutine()
                : script == "photohost" ? PhotoHostRoutine() : script == "photoguest" ? PhotoGuestRoutine()
                : script == "fishhost" ? FishHostRoutine() : script == "fishguest" ? FishGuestRoutine()
                : script == "overviewhost" ? OverviewHostRoutine() : script == "overviewguest" ? OverviewGuestRoutine()
                : script == "gardenhost" ? GardenHostRoutine() : script == "gardenguest" ? GardenGuestRoutine() : script == "gardenrepro" ? GardenReproRoutine() : script == "gardenmine" ? GardenMineRoutine() : script == "gardenmouse" ? GardenMouseRoutine() : script == "gardenlate" ? GardenLateRoutine()
                : script == "sleephost" ? SleepHostRoutine() : script == "sleepguest" ? SleepGuestRoutine() : script == "sleepstay" ? SleepStayRoutine() : script == "sleepthird" ? SleepThirdRoutine()
                : script == "nighthost" ? NightHostRoutine() : script == "nightguest" ? NightGuestRoutine()
                : script == "homehost" ? HomeHostRoutine() : script == "homeguest" ? HomeGuestRoutine()
                : script == "npchost" ? NpcHostRoutine() : script == "npcthird" ? NpcThirdRoutine()
                : script == "restohost" ? RestaurantHostRoutine() : script == "restoguest" ? RestaurantGuestRoutine()
                : script == "theaterhost" ? TheaterHostRoutine() : script == "theaterguest" ? TheaterGuestRoutine() : script == "cafehost" ? CafeHostRoutine() : script == "cafeguest" ? CafeGuestRoutine()
                : script == "libhost" ? LibraryHostRoutine() : script == "libguest" ? LibraryGuestRoutine()
                : script == "arcadehost" ? ArcadeHostRoutine() : script == "arcadeguest" ? ArcadeGuestRoutine()
                : script == "beaconhost" ? BeaconHostRoutine() : script == "beaconguest" ? BeaconGuestRoutine()
                : script == "bankhost" ? BankHostRoutine() : script == "bankguest" ? BankGuestRoutine()
                : script == "stitchhost" ? StitcheryHostRoutine() : script == "stitchguest" ? StitcheryGuestRoutine()
                : script == "gracehost" ? GraceHostRoutine() : script == "graceguest" ? GraceGuestRoutine()
                : script == "mysteryhost" ? MysteryHostRoutine() : script == "mysteryguest" ? MysteryGuestRoutine() : script == "mysterythird" ? MysteryThirdRoutine() : script == "mysteryback" ? MysteryBackRoutine()
                : script == "bumphost" ? BumpHostRoutine() : script == "bumpguest" ? BumpGuestRoutine() : script == "bumpthird" ? BumpThirdRoutine()
                : script == "srvhold" ? HoldRoutine() : script == "srvopen" ? OpenRoutine() : script == "srvpublic" ? PublicGuestRoutine() : WalkerRoutine();
            Finish();
        }

        IEnumerator At(float t) { while (Now() < t) yield return null; }

        /// <summary>-sidneyOnlineTestScript lobby: the title screen and Play Together (its How it works page, the live town list, the
        /// "Your town is open!" dialog), as screenshots.</summary>
        IEnumerator LobbyShots()
        {
            while (!SidGame.I) yield return null;
            yield return new WaitForSecondsRealtime(6);
            ScreenCapture.CaptureScreenshot(Path.Combine(dir, role + "_title.png"));
            yield return new WaitForSecondsRealtime(0.5f);
            SidOnline.ShowPlayFromTitle();
            yield return new WaitForSecondsRealtime(1.5f);
            ScreenCapture.CaptureScreenshot(Path.Combine(dir, role + "_play_together_intro.png"));
            yield return new WaitForSecondsRealtime(0.5f);
            Check(SidWindows.HasOpen && SidPlayTogetherScreen.Current, "Play Together opened");
            SidWindows.CloseTop();
            yield return new WaitForSecondsRealtime(0.5f);
            SidOnline.ShowLobby();
            yield return new WaitForSecondsRealtime(4f);                  // the town list comes back
            ScreenCapture.CaptureScreenshot(Path.Combine(dir, role + "_play_together.png"));
            yield return new WaitForSecondsRealtime(0.5f);
            Check(SidPlayTogetherScreen.Current && SidPlayTogetherScreen.Current.CurrentView == SidPlayTogetherScreen.View.Main, "it opens on the town list");
            Check(SidPlayTogetherScreen.Press("open-mine") || SidPlayTogetherScreen.Press("empty-open"), "Open Your Town is there");
            yield return new WaitForSecondsRealtime(0.8f);
            ScreenCapture.CaptureScreenshot(Path.Combine(dir, role + "_play_together_opened.png"));
            yield return new WaitForSecondsRealtime(0.4f);
            Check(SidPlayTogetherScreen.Press("opened-back"), "Back leaves the town closed");
            yield return new WaitForSecondsRealtime(0.4f);
            Check(SidWindows.HasOpen, "Play Together is still open");
            SidWindows.CloseTop();
            yield return new WaitForSecondsRealtime(0.5f);
            Check(!SidWindows.HasOpen && !SidOnline.InSession && SidGame.I.Mode == SidGame.GameMode.Menu, "closing it returns to the title, offline");
            Check(!events.Any(e => e.Contains(" ERR ")), "no errors or exceptions logged");
            Write(true);
            Application.Quit();
        }

        IEnumerator HostRoutine()
        {
            // the routine starts once the first visitor is in town (it is timed from then on)
            float give = Time.unscaledTime + 120;
            while (!SidNetPlayer.All.Any(p => p && !p.IsOwner && p.Visible) && Time.unscaledTime < give) yield return null;
            t0 = Time.unscaledTime;
            Event("first visitor in town: routine starts");
            yield return At(10); Emote(1, "wave");
            yield return At(14); Emote(3, "dance on");
            yield return At(21); Emote(3, "dance off");
            yield return At(23); yield return Shoot("a");
            yield return At(26); SidPlayer.I.frozen = false; Event("sit on ground: " + SidPlayer.I.SitOnGround()); SidPlayer.I.frozen = true;
            yield return At(31); SidPlayer.I.Stand(); Event("stand");
            yield return At(33); SidPlayer.I.TestJump(); Event("jump");
            yield return At(36); StartCircle(1.9f, 4f); Event("walk circle");
            yield return At(44); StopWalk(); Event("stop");
            yield return At(46); yield return Shoot("b");
            yield return At(Mathf.Max(48, seconds));
            // stay until the visitors have gone (or a little longer), so their goodbyes are seen
            float until = Time.unscaledTime + 25;
            while (SidNetPlayer.All.Count > 1 && Time.unscaledTime < until && (quitAt < 0 || Now() < quitAt)) yield return null;
            if (quitAt > 0) yield return At(quitAt);
        }

        IEnumerator WalkerRoutine()
        {
            yield return At(6); StartCircle(2.4f, 5f); Event("walk circle 2.4 m/s");
            yield return At(16); StopWalk(); Emote(1, "wave");
            yield return At(19); if (SidNetPlayer.Local) { SidNetPlayer.Local.SendChat("hello from " + role); Event("chat sent"); }
            yield return At(20); StartLine(5.2f); Event("jog line 5.2 m/s");
            yield return At(27); StopWalk(); Emote(2, "hand held out for a handshake");
            yield return At(30); yield return Shoot("a");
            yield return At(33); { var far = FreeSpot(SidPlayer.I.transform.position, 25f); SidPlayer.I.Teleport(far, SidPlayer.I.transform.eulerAngles.y); Event("teleport to " + far.ToString("0.0")); }
            yield return At(37); if (SidNetPlayer.Host) { var h = SidNetPlayer.Host.transform; SidPlayer.I.Teleport(h.position + h.right * 1.5f + Vector3.up * 0.05f, h.eulerAngles.y + 180); Event("teleport back beside host"); }
            yield return At(40); Emote(3, "dance on");
            yield return At(43);
            {
                // a different outfit from the wardrobe: friends should see the new body (this copy's own test save only)
                var other = SidCharacterCatalog.Wearable.FirstOrDefault(e => e.ok && e.id != SidLooks.DefaultModel && !string.IsNullOrEmpty(e.resource));
                if (other != null) Event("wear " + other.id + ": " + SidPlayer.I.TestWear(other.id));
            }
            yield return At(46); yield return Shoot("b");
            yield return At(48); Emote(3, "dance off");
            if (quitAt > 0) { yield return At(quitAt); Event("quitting on purpose"); }
            else
            {
                yield return At(seconds);
                // a visitor whose host has left keeps playing alone for a moment, then stops
                float until = Time.unscaledTime + 30;
                while (SidOnline.InSession && Time.unscaledTime < until) yield return null;
                yield return new WaitForSecondsRealtime(4);
                Check(SidGame.I && SidGame.I.Started && SidPlayer.I, "still playing after the session ended");
            }
        }

        static readonly int GroundMask = ~((1 << 2) | (1 << 4) | (1 << 8));
        /// <summary>Open, level ground about <paramref name="dist"/> metres away (the routine's teleport target).</summary>
        static Vector3 FreeSpot(Vector3 from, float dist)
        {
            for (int k = 0; k < 16; k++)
            {
                var c = from + Quaternion.Euler(0, k * 22.5f, 0) * Vector3.forward * dist;
                if (!Physics.Raycast(c + Vector3.up * 4f, Vector3.down, out var hit, 8f, GroundMask, QueryTriggerInteraction.Ignore) || hit.normal.y < 0.9f) continue;
                if (Physics.CheckCapsule(hit.point + Vector3.up * 0.4f, hit.point + Vector3.up * 1.6f, 0.35f, GroundMask, QueryTriggerInteraction.Ignore)) continue;
                if (SidWorld.I && hit.point.y < SidWorld.I.seaY + 0.1f) continue;
                return hit.point + Vector3.up * 0.05f;
            }
            return from + Vector3.up * 0.05f;
        }

        void Emote(int slot, string what) { SidPlayer.I.frozen = false; SidPlayer.I.PlayEmote(slot); SidPlayer.I.frozen = true; Event(what); }
        void StartCircle(float speed, float radius)
        {
            var t = SidPlayer.I.transform;
            walkRadius = radius; walkSpeed = speed; walkAngle = 0; circle = true; line = false;
            walkRight = t.right; walkDir = t.forward;
            walkCenter = t.position + walkRight * radius;       // the circle starts where we stand
        }
        Vector3 walkRight;
        void StartLine(float speed) { walkSpeed = speed; line = true; circle = false; lineTravel = 0; lineSign = 1; walkDir = SidPlayer.I.transform.forward; }
        void StopWalk() { circle = line = false; walkSpeed = 0; }

        void LateUpdate()
        {
            var pl = SidPlayer.I;
            if (t0 < 0 || !pl) return;
            float dt = Time.deltaTime;
            if ((circle || line) && walkSpeed > 0 && !pl.IsSeated)
            {
                var cc = pl.GetComponent<CharacterController>();
                Vector3 step;
                if (circle)
                {
                    walkAngle += walkSpeed / walkRadius * dt;
                    var target = walkCenter + (-walkRight * Mathf.Cos(walkAngle) + walkDir * Mathf.Sin(walkAngle)) * walkRadius;
                    step = target - pl.transform.position; step.y = 0;
                    step = Vector3.ClampMagnitude(step, walkSpeed * dt * 1.5f);      // blocked by a wall: no lunge once free
                }
                else
                {
                    lineTravel += walkSpeed * dt;
                    if (lineTravel > 9f) { lineTravel = 0; lineSign = -lineSign; }
                    step = walkDir * lineSign * walkSpeed * dt;
                }
                if (step.sqrMagnitude > 1e-6f) { cc.Move(step); pl.transform.rotation = Quaternion.LookRotation(step.normalized, Vector3.up); }
                var an = pl.body ? pl.body.animator : null;
                if (an) { an.SetFloat("Speed", walkSpeed / 1.6f); an.speed = Mathf.Lerp(1f, 1.6f, Mathf.Clamp01(walkSpeed / 1.2f)); }
            }
            Sample();
        }

        void Sample()
        {
            sampleTimer -= Time.unscaledDeltaTime;
            if (sampleTimer > 0) return;
            sampleTimer = 0.05f;
            var net = SidOnline.Net;
            if (!net || !net.IsListening) return;
            string t = Now().ToString("0.000", Inv), st = net.ServerTime.Time.ToString("0.000", Inv);
            var me = SidPlayer.I.transform;
            samples.Add(string.Join(",", t, st, "self", net.LocalClientId.ToString(), Clean(SidSave.Settings.playerName), F(me.position.x), F(me.position.y), F(me.position.z), F(me.eulerAngles.y),
                F(SidNetPlayer.Local ? SidNetPlayer.Local.Current.anim : 0), SidNetPlayer.Local ? SidNetPlayer.Local.Current.flags.ToString() : "0", "1", Clean(SidPlayer.I.ModelId), ""));
            foreach (var p in SidNetPlayer.All)
            {
                if (!p || p.IsOwner) continue;
                var a = p.Avatar; var pt = p.transform;
                bool vis = a && a.GetComponentsInChildren<Renderer>().Any(r => r.enabled);
                samples.Add(string.Join(",", t, st, "remote", p.OwnerClientId.ToString(), Clean(p.PlayerName), F(pt.position.x), F(pt.position.y), F(pt.position.z), F(pt.eulerAngles.y),
                    F(p.Current.anim), p.Current.flags.ToString(), vis ? "1" : "0", Clean(p.ModelId), a && a.animator ? F(a.animator.GetFloat("Speed")) : ""));
                if (a && seen.Add("avatar " + p.OwnerClientId)) Event("avatar for client " + p.OwnerClientId + " (" + p.PlayerName + ") wearing " + p.ModelId);
                if (a && a.castId != SidLooks.DefaultModel && seen.Add("outfit " + p.OwnerClientId + " " + a.castId)) Event("client " + p.OwnerClientId + " now shown wearing " + a.castId);
                foreach (var (flag, label) in new[] { (SidNetPlayer.Dancing, "dancing"), (SidNetPlayer.GroundSit, "sitting"), (SidNetPlayer.Airborne, "jumping") })
                    if (p.Current.Has(flag) && seen.Add(label + " " + p.OwnerClientId)) Event("saw client " + p.OwnerClientId + " " + label);
            }
            // ownership and camera, all the time
            int owned = SidNetPlayer.All.Count(p => p && p.IsOwner);
            var ids = SidNetPlayer.All.Where(p => p).Select(p => p.OwnerClientId).ToList();
            if (owned != 1 && seen.Add("owned " + owned)) Event("PROBLEM: " + owned + " player objects owned here");
            if (ids.Count != ids.Distinct().Count() && seen.Add("dup")) Event("PROBLEM: duplicate player objects " + string.Join(" ", ids));
            if (SidCamera.I && SidCamera.I.mode == SidCamera.CamMode.Follow && SidCamera.I.target != SidPlayer.I.transform && !SidVehicle.Inside && !SidPlayer.I.Aboard && seen.Add("cam")) Event("PROBLEM: camera follows " + (SidCamera.I.target ? SidCamera.I.target.name : "nothing"));
            if (seen.Add("count " + ids.Count)) Event("players in session: " + ids.Count + " [" + string.Join(" ", ids) + "]");
            foreach (var id in ids) if (present.Add(id) && id != net.LocalClientId) Event("client " + id + " joined");
            foreach (var gone in present.Where(id => !ids.Contains(id)).ToList()) { present.Remove(gone); Event("client " + gone + " left"); }
            // keep the files current: a copy that is killed on purpose (dropped connection test) still leaves its data
            flushTimer -= 0.05f;
            if (flushTimer <= 0) { flushTimer = 5f; Write(false); }
        }
        readonly HashSet<ulong> present = new HashSet<ulong>();
        float flushTimer = 5f;

        static string F(float v) => v.ToString("0.000", Inv);
        static string Clean(string s) => (s ?? "").Replace(",", " ");

        /// <summary>Look at the nearest friend from behind our own shoulder and save a screenshot.</summary>
        IEnumerator Shoot(string tag)
        {
            var friend = SidNetPlayer.All.Where(p => p && !p.IsOwner && p.Avatar).OrderBy(p => (p.transform.position - SidPlayer.I.transform.position).sqrMagnitude).FirstOrDefault();
            var cam = SidCamera.I;
            if (friend && cam)
            {
                var me = SidPlayer.I.transform.position + Vector3.up * 1.2f; var them = friend.transform.position + Vector3.up * 0.9f;
                var back = (me - them); back.y = 0; back = back.sqrMagnitude > 0.01f ? back.normalized : -SidPlayer.I.transform.forward;
                float d = Mathf.Clamp(Vector3.Distance(me, them), 2f, 12f);
                var pos = them + back * (d + 3.5f) + Vector3.up * 1.6f + Vector3.Cross(Vector3.up, back) * 1.2f;
                cam.Shot(pos, (me + them) * 0.5f, 50); cam.transform.position = pos; cam.transform.LookAt((me + them) * 0.5f);
            }
            yield return new WaitForSecondsRealtime(1.2f);
            var file = Path.Combine(dir, role + "_" + tag + ".png");
            ScreenCapture.CaptureScreenshot(file);
            Event("screenshot " + Path.GetFileName(file) + (friend ? " of " + friend.PlayerName : " (no friend in view)"));
            yield return new WaitForSecondsRealtime(0.4f);
            if (cam) { cam.mode = SidCamera.CamMode.Follow; cam.target = SidPlayer.I.transform; cam.Snap(); }
        }

        void Finish()
        {
            if (checks.Count > 0 || events.Count > 0)
            {
                Check(!events.Any(e => e.Contains("PROBLEM")), "one owned player object, no duplicates, camera on our own player");
                int remotes = seen.Count(s => s.StartsWith("avatar "));
                Check(remotes > 0, "saw " + remotes + " remote avatar(s)");
                Check(!events.Any(e => e.Contains(" ERR ")), "no errors or exceptions logged");
            }
            Write(true);
            SidOnline.Log("[test " + role + "] finished, " + fails + " failed checks");
            Application.Quit();
        }

        bool written;      // the final result is on disk: a flush during quitting must not turn it back into "incomplete"
        void Write(bool final)
        {
            if (written) return;
            written = final;
            try
            {
                File.WriteAllLines(Path.Combine(dir, role + "-samples.csv"), samples);
                File.WriteAllLines(Path.Combine(dir, role + "-events.txt"), events);
                File.WriteAllLines(Path.Combine(dir, role + "-checks.txt"), checks.Concat(new[] { !final ? "RESULT INCOMPLETE (still running or killed)" : fails == 0 ? "RESULT PASS" : "RESULT FAIL (" + fails + ")" }));
            }
            catch (Exception e) { if (final) Debug.LogWarning("online test: " + e.Message); }
        }
    }
}
