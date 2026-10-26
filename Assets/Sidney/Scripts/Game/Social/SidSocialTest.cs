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
    /// <summary>Automated check of chat and proximity voice with three copies of the game on one PC (only with
    /// -sidneySocialTest host|visitor|third|third2; run by Tools/test_social_on_d.ps1 with -sidneyVoiceTone, so a generated
    /// voice stands in for the microphone).  The host leads: it sends "!pN" chat lines and every copy does its part:
    /// chat both ways, the host's rate limit, a chat mute, voice near (heard, loud), far (never sent there), two
    /// talkers at once, a voice mute and a muted microphone, a block, then the third player's game is killed and
    /// started again (it rejoins and the host's mute still applies to it), and a graceful leave.  Each copy writes
    /// &lt;role&gt;-checks.txt (and the host a few screenshots) to -sidneySocialTestOut.</summary>
    public class SidSocialTest : MonoBehaviour
    {
        string role, dir;
        readonly List<string> checks = new List<string>(), events = new List<string>();
        int fails, seenLines;
        float t0;
        readonly Dictionary<string, Func<IEnumerator>> commands = new Dictionary<string, Func<IEnumerator>>();
        bool done;
        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
        static readonly int GroundMask = ~((1 << 2) | (1 << 4) | (1 << 8));

        static string Arg(string flag)
        {
            var a = Environment.GetCommandLineArgs();
            int i = Array.FindIndex(a, x => string.Equals(x, flag, StringComparison.OrdinalIgnoreCase));
            return i >= 0 && i + 1 < a.Length ? a[i + 1] : null;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (Arg("-sidneySocialTest") == null) return;
            var go = new GameObject("Social test"); DontDestroyOnLoad(go); go.AddComponent<SidSocialTest>();
        }

        void Awake()
        {
            role = Arg("-sidneySocialTest");
            dir = Arg("-sidneySocialTestOut") ?? Path.Combine(Application.dataPath, "..", "SocialTest");
            Directory.CreateDirectory(dir);
            Application.logMessageReceived += (c, st, type) => { if (type == LogType.Exception || type == LogType.Error) Event("ERR " + c.Split('\n')[0]); };
            StartCoroutine(Run());
        }

        float Now() => Time.unscaledTime - t0;
        void Event(string e) { events.Add(Now().ToString("0.0", Inv) + " " + e); SidOnline.Log("[social test " + role + "] " + e); }
        void Check(bool ok, string what) { checks.Add((ok ? "PASS " : "FAIL ") + what); if (!ok) fails++; Event((ok ? "PASS " : "FAIL ") + what); Write(false); }

        static SidNetPlayer Named(string name) => SidNetPlayer.All.FirstOrDefault(p => p && p.IsSpawned && !p.IsOwner && p.PlayerName == name);
        static IEnumerable<SidChat.Line> From(string name) => SidChat.Lines.Where(l => l.kind == SidChat.Kind.Player && l.name == name);
        static bool Said(string name, string text) => From(name).Any(l => l.text == text);
        static float Dist(SidNetPlayer p) => p && SidPlayer.I ? Vector3.Distance(SidPlayer.I.transform.position, p.transform.position) : -1;

        IEnumerator Run()
        {
            t0 = Time.unscaledTime;
            if (role == "mic") { yield return MicCheck(); Finish(); yield break; }
            float give = Time.unscaledTime + 150;
            while (!(SidOnline.InSession && SidGame.I && SidGame.I.Started && SidGame.I.Mode == SidGame.GameMode.Play && SidNetPlayer.Local) && Time.unscaledTime < give) yield return null;
            if (!SidOnline.InSession || !SidNetPlayer.Local) { Check(false, "joined a session within 150 s"); Finish(); yield break; }
            Check(true, "joined the session as " + SidSave.Settings.playerName + (SidOnline.IsHost ? " (host)" : ""));
            if (SidPlayer.I) SidPlayer.I.frozen = true;
            yield return role == "host" ? Host() : Guest();
            Finish();
        }

        void Finish()
        {
            if (done) return;
            done = true;
            var errors = events.Where(e => e.Contains(" ERR ")).ToList();
            Check(errors.Count == 0, "no errors or exceptions logged" + (errors.Count > 0 ? " (" + errors.Count + ", first: " + errors[0] + ")" : ""));
            Write(true);
            StartCoroutine(Quit());
        }

        /// <summary>The checks so far (after every check, so a copy that is killed on purpose still leaves its results).</summary>
        void Write(bool final)
        {
            var lines = new List<string> { "Social test · " + role + " · " + DateTime.Now.ToString("yyyy-MM-dd HH:mm", Inv) + " · " + (checks.Count - fails) + " passed, " + fails + " failed" + (final ? "" : " (so far)"), "" };
            lines.AddRange(checks); lines.Add(""); lines.Add("Events:"); lines.AddRange(events);
            lines.Add(""); lines.Add("Voice: sent " + SidVoice.Sent + ", received " + SidVoice.Received + ", routed " + SidVoice.RoutedPackets + " packets to " + SidVoice.RoutedListeners + " listeners");
            try { File.WriteAllLines(Path.Combine(dir, role + "-checks.txt"), lines); } catch (Exception e) { Debug.LogWarning("social test: " + e.Message); }
        }

        /// <summary>-sidneySocialTest mic: this computer's real microphone through the Voice chat window on the title
        /// screen (no session, nothing sent or stored): it is listed, records, switches device and is let go again.</summary>
        IEnumerator MicCheck()
        {
            while (!SidGame.I) yield return null;
            yield return new WaitForSecondsRealtime(5);
            SidVoiceSettings.Open();
            yield return new WaitForSecondsRealtime(3);
            Check(SidVoice.Devices.Length > 0, "microphones listed: " + string.Join(", ", SidVoice.Devices));
            float lo = 0, hi = -90; float end = Time.unscaledTime + 3;
            while (Time.unscaledTime < end) { lo = Mathf.Min(lo, SidVoice.Level); hi = Mathf.Max(hi, SidVoice.Level); yield return null; }
            Check(SidVoice.State == SidVoice.Mic.Live, "the default microphone records (state " + SidVoice.State + ", level " + lo.ToString("0", Inv) + " to " + hi.ToString("0", Inv) + " dBFS)");
            yield return Shot("mic_settings");
            if (SidVoice.Devices.Length > 0)
            {
                var name = SidVoice.Devices[0];
                SidVoice.UseDevice(name);
                yield return new WaitForSecondsRealtime(2.5f);
                Check(SidVoice.State == SidVoice.Mic.Live && SidVoice.Device == name, "switching to \"" + name + "\" records from it (state " + SidVoice.State + ")");
                SidVoice.UseDevice("");
                yield return new WaitForSecondsRealtime(2.5f);
                Check(SidVoice.State == SidVoice.Mic.Live && SidVoice.Device == "", "back on the system default (state " + SidVoice.State + ")");
            }
            SidWindows.CloseAll();
            yield return new WaitForSecondsRealtime(1);
            Check(SidVoice.State == SidVoice.Mic.Off && !SidVoice.Testing, "closing the window lets go of the microphone");
        }
        IEnumerator Quit() { yield return new WaitForSecondsRealtime(1.5f); Application.Quit(); }

        IEnumerator Say(string text) { SidChat.Send(text); Event("said " + text); yield return new WaitForSecondsRealtime(0.25f); }

        IEnumerator Shot(string name)
        {
            yield return new WaitForSecondsRealtime(0.5f);
            yield return new WaitForEndOfFrame();
            ScreenCapture.CaptureScreenshot(Path.Combine(dir, role + "_" + name + ".png"));
            yield return null; yield return null;
            Event("screenshot " + name);
        }

        /// <summary>Stand <paramref name="dist"/> metres from the host on open ground, facing them.</summary>
        void PlaceFromHost(float dist, float angle)
        {
            var h = SidNetPlayer.Host; if (!h || !SidGame.I) return;
            var hp = h.transform.position;
            for (int k = 0; k < 16; k++)
            {
                var c = hp + Quaternion.Euler(0, angle + k * 22.5f, 0) * Vector3.forward * dist;
                if (!Physics.Raycast(new Vector3(c.x, hp.y + 3, c.z), Vector3.down, out var hit, 8, GroundMask, QueryTriggerInteraction.Ignore) || hit.normal.y < 0.7f) continue;
                if (Physics.CheckCapsule(hit.point + Vector3.up * 0.4f, hit.point + Vector3.up * 1.45f, 0.28f, GroundMask, QueryTriggerInteraction.Ignore)) continue;
                var face = hp - hit.point; face.y = 0;
                SidGame.I.PlaceAt(new SidSpawn { pos = hit.point + Vector3.up * 0.05f, yaw = Quaternion.LookRotation(face.sqrMagnitude > 0.01f ? face : Vector3.forward).eulerAngles.y });
                Event("placed " + dist + " m from the host (" + (angle + k * 22.5f) + "°)");
                return;
            }
            SidGame.I.PlaceAt(new SidSpawn { pos = hp + Quaternion.Euler(0, angle, 0) * Vector3.forward * dist, yaw = 0 });
            Event("placed " + dist + " m from the host without ground under foot");
        }

        IEnumerator Talk(float seconds)
        {
            SidVoice.TestHoldTalk = true; Event("talking for " + seconds + " s");
            yield return new WaitForSecondsRealtime(seconds);
            SidVoice.TestHoldTalk = false;
        }

        /// <summary>Watch a speaker for a while: how often they were heard talking, and how loud at most.</summary>
        IEnumerator Listen(string name, float seconds, Action<int, float, float> result)
        {
            int talking = 0; float gain = 0, dist = 0; float end = Time.unscaledTime + seconds;
            while (Time.unscaledTime < end)
            {
                var p = Named(name);
                if (p && SidVoice.IsTalking(p)) { talking++; gain = Mathf.Max(gain, p.Speaker ? p.Speaker.Gain : 0); }
                if (p) dist = Dist(p);
                yield return null;
            }
            result(talking, gain, dist);
        }

        // ------------------------------------------------------------ host: leads the test
        IEnumerator Send(string cmd, float after) { yield return Say(cmd); yield return new WaitForSecondsRealtime(after); }

        IEnumerator Host()
        {
            float give = Time.unscaledTime + 150;
            while ((!Named("visitor") || !Named("visitor").Visible || !Named("third") || !Named("third").Visible) && Time.unscaledTime < give) yield return null;
            Check(Named("visitor") && Named("third"), "visitor and third arrived in town");
            if (!Named("visitor") || !Named("third")) yield break;
            yield return new WaitForSecondsRealtime(4);
            var visitor = Named("visitor"); var third = Named("third");
            string thirdId = third.SocialId, visitorId = visitor.SocialId;

            // 1 chat both ways
            yield return Send("!p1", 4);
            Check(Said("visitor", "hello from visitor") && Said("third", "hello from third"), "chat: lines from both visitors arrived with their names");
            Check(SidChat.Lines.Any(l => l.kind == SidChat.Kind.Me && l.text == "!p1"), "chat: our own line came back from the host path");
            Check(SidChat.Lines.Count(l => l.kind == SidChat.Kind.Note && l.text.Contains("arrived in town")) >= 2, "chat: arrivals noted in the chat");

            // 2 rate limit
            yield return Send("!p2", 4);
            int spam = From("visitor").Count(l => l.text.StartsWith("spam"));
            Check(spam >= 5 && spam <= 6, "chat: rate limit passed " + spam + " of 8 rapid lines (5 expected)");

            // 3 chat mute
            SidSocial.SetChatMuted(thirdId, "third", true);
            yield return Send("!p3", 4);
            var muted = From("third").LastOrDefault(l => l.text == "after mute");
            Check(muted != null && !SidChat.Shown(muted), "chat mute: third's line arrived but is hidden");
            var still = From("visitor").LastOrDefault(l => l.text == "visitor still here");
            Check(still != null && SidChat.Shown(still), "chat mute: visitor's line still shows");
            SidChat.Open(); yield return Shot("chatbox"); if (SidChatView.InputOpen) SidWindows.CloseTop();

            // 4 voice near
            yield return Say("!p4");
            yield return new WaitForSecondsRealtime(2);
            int heard = 0; float gain = 0, dist = 0;
            StartCoroutine(Shot("talking"));
            yield return Listen("visitor", 4, (t, g, d) => { heard = t; gain = g; dist = d; });
            Check(heard > 20 && gain > 0.5f, "voice near: visitor heard at " + dist.ToString("0.0", Inv) + " m, gain " + gain.ToString("0.00", Inv) + " (" + heard + " frames)");
            yield return new WaitForSecondsRealtime(1);

            // 5 voice far: the host never even receives it
            int receivedBefore = SidVoice.Received;
            SidVoice.RoutedBy.TryGetValue(visitor.OwnerClientId, out var routedBefore);
            yield return Say("!p5");
            yield return new WaitForSecondsRealtime(2.5f);
            yield return Listen("visitor", 4, (t, g, d) => { heard = t; gain = g; dist = d; });
            SidVoice.RoutedBy.TryGetValue(visitor.OwnerClientId, out var routedAfter);
            int packets = routedAfter.x - routedBefore.x, reached = routedAfter.y - routedBefore.y;
            Check(dist > SidNetPlayer.VoiceRange + 3, "voice far: visitor stood " + dist.ToString("0.0", Inv) + " m away (range " + SidNetPlayer.VoiceRange + " m)");
            Check(heard == 0 && packets > 20 && reached == 0, "voice far: " + packets + " packets from the visitor reached " + reached + " listeners; heard " + heard + " frames");
            yield return new WaitForSecondsRealtime(1);

            // 6 two talkers at once
            yield return Say("!p6");
            yield return new WaitForSecondsRealtime(2);
            int both = 0; float end = Time.unscaledTime + 4;
            while (Time.unscaledTime < end) { if (SidVoice.IsTalking(Named("visitor")) && SidVoice.IsTalking(Named("third"))) both++; yield return null; }
            Check(both > 20, "voice: visitor and third heard at the same time (" + both + " frames)");
            Check(SidVoiceSpeaker.All.Count(s => s) >= 2, "voice: one speaker per talking player");
            yield return new WaitForSecondsRealtime(1);

            // 7 a voice mute, and a muted microphone
            SidSocial.SetVoiceMuted(visitorId, "visitor", true);
            yield return Say("!p7");
            yield return new WaitForSecondsRealtime(1.5f);
            int mutedTalk = 0; float mutedGain = 0; bool badge = false, thirdTalk = false, thirdMicOff = false;
            end = Time.unscaledTime + 3;
            while (Time.unscaledTime < end)
            {
                var v = Named("visitor"); var th = Named("third");
                if (v && SidVoice.IsTalking(v)) { mutedTalk++; mutedGain = Mathf.Max(mutedGain, v.Speaker.Gain); }
                badge |= SidPlayerIdentity.Players.Any(p => !p.Local && p.Name == "visitor" && p.Voice == SidPlayerIdentity.VoiceBadge.TalkingMuted);
                if (th) { thirdTalk |= SidVoice.IsTalking(th); thirdMicOff |= th.MicMuted; }
                yield return null;
            }
            Check(mutedTalk > 10 && mutedGain == 0, "voice mute: visitor still shows as talking (" + mutedTalk + " frames) but plays at gain " + mutedGain);
            Check(badge, "voice mute: the nameplate shows talking-but-muted");
            Check(thirdMicOff && !thirdTalk, "muted microphone: third shows mic muted and sends nothing");
            SidPeople.Open("town"); yield return Shot("people"); SidWindows.CloseAll();
            SidSocial.ShowCard(Named("visitor")); yield return Shot("card"); SidWindows.CloseAll();
            SidVoiceSettings.Open(); yield return Shot("voice_settings"); SidWindows.CloseAll();
            SidSocial.SetVoiceMuted(visitorId, "visitor", false);
            yield return new WaitForSecondsRealtime(1);

            // 8 the visitor blocks the third (checked on the visitor)
            yield return Send("!p8", 7);

            // 9 the third's game is killed (the test script does it) and started again
            File.WriteAllText(Path.Combine(dir, "phase9.txt"), Now().ToString(Inv));
            yield return Say("!p9");
            float gone = Time.unscaledTime + 45;
            while (Named("third") && Time.unscaledTime < gone) yield return null;
            Check(!Named("third"), "reconnect: the dropped player left the session (" + (45 - (gone - Time.unscaledTime)).ToString("0", Inv) + " s)");
            Check(SidChat.Lines.Any(l => l.kind == SidChat.Kind.Note && l.text == "third went home."), "reconnect: chat noted the departure");
            float back = Time.unscaledTime + 150;
            while (!(Named("third") && Named("third").Visible) && Time.unscaledTime < back) yield return null;
            Check(Named("third") && Named("third").SocialId == thirdId, "reconnect: the same player came back");
            yield return new WaitForSecondsRealtime(4);

            // 10 after the rejoin: the chat mute still applies; their voice is heard again
            yield return Say("!p10");
            yield return new WaitForSecondsRealtime(1.5f);
            yield return Listen("third", 4, (t, g, d) => { heard = t; gain = g; dist = d; });
            var again = From("third").LastOrDefault(l => l.text == "back again");
            Check(again != null && !SidChat.Shown(again), "reconnect: the chat mute still hides the rejoined player");
            Check(heard > 20 && gain > 0.3f, "reconnect: the rejoined player's voice is heard (" + heard + " frames, gain " + gain.ToString("0.00", Inv) + ")");
            SidSocial.SetChatMuted(thirdId, "third", false);
            Check(again != null && SidChat.Shown(again), "unmute: the hidden line shows again");

            // the end: guests leave on their own
            yield return Say("!done");
            float leave = Time.unscaledTime + 30;
            while ((Named("visitor") || Named("third")) && Time.unscaledTime < leave) yield return null;
            Check(SidChat.Lines.Count(l => l.kind == SidChat.Kind.Note && l.text == "visitor went home.") == 1, "graceful leave: visitor's departure noted once");
        }

        // ------------------------------------------------------------ visitors: follow the host's lead
        IEnumerator Guest()
        {
            bool visitor = role == "visitor", third = role.StartsWith("third");
            commands["!p1"] = () => Seq(Say("hello from " + role), Wait(2), Do(() =>
                Check(Said("host", "!p1") && (visitor ? Said("third", "hello from third") : Said("visitor", "hello from visitor")), "chat: the host's and the other visitor's lines arrived")));
            commands["!p2"] = () => visitor ? Spam() : Wait(0);
            commands["!p3"] = () => visitor ? Seq(Say("visitor still here"), Wait(2.5f), Do(() =>
                { var l = From("third").LastOrDefault(x => x.text == "after mute"); Check(l != null && SidChat.Shown(l), "chat mute is the host's alone: third's line shows here"); }))
                : Say("after mute");
            commands["!p4"] = () => visitor ? Seq(Do(() => PlaceFromHost(3, 90)), Wait(1.5f), Talk(4.5f))
                : Seq(Do(() => PlaceFromHost(5, 270)), Wait(1.5f), Listen("visitor", 4.5f, (t, g, d) =>
                    Check(t > 20 && g > 0.1f && g < 0.75f, "voice: the visitor heard here at " + d.ToString("0.0", Inv) + " m, quieter (gain " + g.ToString("0.00", Inv) + ")")));
            commands["!p5"] = () => visitor ? Seq(Do(() => PlaceFromHost(42, 90)), Wait(1.5f), Talk(5))
                : Seq(Wait(1.5f), Listen("visitor", 5, (t, g, d) => Check(t == 0, "voice far: the visitor (" + d.ToString("0.0", Inv) + " m) isn't heard here")));
            commands["!p6"] = () => Seq(Do(() => PlaceFromHost(visitor ? 4 : 5, visitor ? 90 : 270)), Wait(1.5f), Talk(5));
            commands["!p7"] = () => visitor ? Seq(Wait(0.5f), Talk(4)) : MutedMic();
            commands["!p8"] = () => visitor ? BlockThird() : Seq(Wait(1), Say("third says hi while blocked"), Talk(3));
            commands["!p10"] = () => third ? Seq(Do(() => PlaceFromHost(4, 270)), Wait(1), Say("back again"), Talk(4.5f)) : Wait(0);
            float give = Time.unscaledTime + 420;
            while (Time.unscaledTime < give)
            {
                var lines = SidChat.Lines;
                for (; seenLines < lines.Count; seenLines++)
                {
                    var l = lines[seenLines];
                    if (l.kind != SidChat.Kind.Player || !l.from || l.from.OwnerClientId != NetworkManager.ServerClientId || !l.text.StartsWith("!")) continue;
                    Event("host says " + l.text);
                    if (l.text == "!done") yield break;
                    if (commands.TryGetValue(l.text, out var c)) yield return c();
                    lines = SidChat.Lines;
                }
                if (!SidOnline.InSession) { Check(false, "still in the session (it ended early)"); yield break; }
                yield return null;
            }
            Check(false, "the host finished within 7 minutes");
        }

        IEnumerator Spam()
        {
            int refusedBefore = SidChat.Lines.Count(l => l.kind == SidChat.Kind.Note && l.text.StartsWith("Slow down"));
            for (int i = 1; i <= 8; i++) { SidChat.Send("spam " + i); yield return null; }
            yield return new WaitForSecondsRealtime(2.5f);
            int refused = SidChat.Lines.Count(l => l.kind == SidChat.Kind.Note && l.text.StartsWith("Slow down")) - refusedBefore;
            int mine = SidChat.Lines.Count(l => l.kind == SidChat.Kind.Me && l.text.StartsWith("spam"));
            Check(refused >= 2 && mine >= 5 && mine <= 6, "chat: the host refused " + refused + " of 8 rapid lines and passed " + mine);
        }

        IEnumerator MutedMic()
        {
            SidSave.Settings.micMuted = true;
            yield return new WaitForSecondsRealtime(0.6f);
            int before = SidVoice.Sent;
            yield return Talk(3);
            Check(SidVoice.Sent == before, "muted microphone: nothing sent while holding talk (" + (SidVoice.Sent - before) + " packets)");
            SidSave.Settings.micMuted = false;
        }

        IEnumerator BlockThird()
        {
            var th = Named("third"); string id = th ? th.SocialId : "";
            SidSocial.Block(id, "third");
            int talk = 0; float end = Time.unscaledTime + 6;
            while (Time.unscaledTime < end) { if (SidVoice.IsTalking(Named("third"))) talk++; yield return null; }
            var l = From("third").LastOrDefault(x => x.text == "third says hi while blocked");
            Check(l != null && !SidChat.Shown(l), "block: the blocked player's chat is hidden");
            Check(talk == 0, "block: the blocked player isn't heard (" + talk + " frames)");
            Check(SidPlayerIdentity.Players.All(p => p.Name != "third" || p.Voice == SidPlayerIdentity.VoiceBadge.None), "block: no voice mark on their nameplate");
            SidSocial.Unblock(id, "third");
            Check(!SidSocial.IsBlocked(id), "unblock: they're no longer blocked");
        }

        IEnumerator Seq(params IEnumerator[] steps) { foreach (var s in steps) yield return s; }
        IEnumerator Wait(float s) { yield return new WaitForSecondsRealtime(s); }
        IEnumerator Do(Action a) { a(); yield break; }
    }
}
