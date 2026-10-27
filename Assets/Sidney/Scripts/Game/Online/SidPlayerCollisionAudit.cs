using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using UnityEngine;

namespace SidneyHarbor.Game
{
    [DefaultExecutionOrder(50)]
    public sealed class SidPlayerCollisionAudit : MonoBehaviour
    {
        string role, dir, phase = "";
        int index, failures;
        double start;
        bool driving, jumped, measuring;
        bool classic;
        readonly List<SidPlayerContacts.Body> legacyBodies = new List<SidPlayerContacts.Body>();
        float minimum = 10, largestStep;
        float visualMinimum = 10;
        Vector3 previous;
        readonly List<string> checks = new List<string>();
        StreamWriter trace;
        // The north/south road centre is x=-95. Keep the fixture clear of the
        // shop columns and curb so their recovery cannot masquerade as a player contact.
        static readonly Vector3 Center = new Vector3(-95, .2f, -58);
        static readonly string[] Cases = { "walk", "reverse", "head-on", "crowd", "jump", "overlap" };
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (SidSave.Arg("-sidneyCollisionAudit") != null && SidSave.Arg("-sidneySaveDir") != null)
                new GameObject("Player contact audit").AddComponent<SidPlayerCollisionAudit>();
        }
        void Awake()
        {
            role = SidSave.Arg("-sidneyCollisionAudit"); index = role == "host" ? 0 : role == "visitor" ? 1 : 2;
            classic = SidSave.Arg("-sidneyCollisionTransport") == "classic";
            dir = SidSave.Arg("-sidneyCollisionOut"); Directory.CreateDirectory(dir);
            trace = new StreamWriter(Path.Combine(dir, role + "-motion.csv"));
            trace.WriteLine("case,time,dt,x,y,z,ackX,ackY,ackZ,peer,id,px,py,pz,height,radius");
            Application.logMessageReceived += Log; StartCoroutine(Run());
        }
        void OnDestroy() { Application.logMessageReceived -= Log; trace?.Dispose(); }
        void Log(string message, string trace, LogType type)
        { if (type == LogType.Exception || type == LogType.Error) { Check(false, message + " " + trace); Application.Quit(1); } }
        void Check(bool ok, string text)
        {
            checks.Add((ok ? "PASS " : "FAIL ") + text); if (!ok) failures++;
            File.WriteAllLines(Path.Combine(dir, role + "-checks.txt"), checks);
        }
        bool FileReady(string name) => File.Exists(Path.Combine(dir, name));
        void Signal(string name) => File.WriteAllText(Path.Combine(dir, name), "ready");
        IEnumerator Until(Func<bool> ready, string label, float timeout = 60)
        {
            float end = Time.unscaledTime + timeout;
            while (!ready() && Time.unscaledTime < end) yield return new WaitForSecondsRealtime(.1f);
            Check(ready(), label);
            if (!ready()) { Application.Quit(1); throw new Exception(label); }
        }
        IEnumerator Run()
        {
            if (classic)
            {
                yield return new WaitForSecondsRealtime(3);
                SidSave.Settings.playerName = role;
                SidNet.ShowLobby(); SidWindows.CloseTop();
                if (index == 0) { SidNet.I.Host(); SidGame.I.NewGame(role, new SidLook { modelId = SidLooks.DefaultModel }); }
                else SidNet.I.Join(new IPEndPoint(IPAddress.Loopback, int.Parse(SidSave.Arg("-sidneyCollisionClassicPort") ?? "47115")));
            }
            yield return Until(() => SidGame.I && SidGame.I.Started && (classic ? SidNet.I && SidNet.I.Connected : SidNetPlayer.Local && SidNetPlayer.Local.MotionReady), "Local player ready", 100);
            SidSave.Settings.fps = 30; Application.targetFrameRate = 30;
            SidPlayer.I.frozen = true;
            foreach (var npc in SidNPC.All.ToArray()) if (npc) npc.gameObject.SetActive(false);
            if (SidTraffic.I)
            {
                SidTraffic.I.enabled = false;
                foreach (var car in SidTraffic.I.Cars) if (car) car.gameObject.SetActive(false);
            }
            yield return Until(() => classic ? LegacyCount() == 3 : SidNetPlayer.All.Count == 3 && SidNetPlayer.All.All(p => p.MotionReady && p.Current.Has(SidNetPlayer.Active)), "Three physical players ready", 120);
            if (role == "rejoin")
            {
                SidPlayer.I.Teleport(Center, 0); yield return new WaitForSecondsRealtime(2);
                Check(SidPlayerContacts.ClearLocal(SidPlayer.I.transform.position), "Rejoining at occupied spawn receives a free position");
                Signal("rejoin-ready");
                yield return Until(() => classic ? !SidNet.I.Connected : !SidOnline.InSession, "Rejoining player observes host departure");
                Application.Quit(failures == 0 ? 0 : 1); yield break;
            }
            if (!Application.isBatchMode)
            {
                Screen.SetResolution(1100, 760, false); yield return new WaitForSecondsRealtime(.7f);
                Screen.SetResolution(1024, 768, false); yield return new WaitForSecondsRealtime(.7f);
                SidCamera.I.Shot(Center + new Vector3(4, 5, -8), Center + Vector3.up * .8f, 48);
            }
            foreach (var test in Cases)
            {
                if (index == 0) { File.WriteAllText(Path.Combine(dir, "case.txt"), test); }
                yield return Until(() => ReadCase() == test, "Phase " + test);
                // Clear the previous fixture before assigning the next positions. A
                // legitimate occupied-spawn correction must not move the stationary target.
                SidPlayer.I.Teleport(Center + new Vector3(index * 3, 0, 12), 0);
                yield return new WaitForSecondsRealtime(1.2f); Signal(role + "-staged-" + test);
                yield return Until(() => FileReady("host-staged-" + test) && FileReady("visitor-staged-" + test) && FileReady("third-staged-" + test), "Previous positions cleared");
                Setup(test); Signal(role + "-ready-" + test);
                if (index == 0)
                {
                    yield return Until(() => FileReady("visitor-ready-" + test) && FileReady("third-ready-" + test), "Peers placed for " + test);
                    File.WriteAllText(Path.Combine(dir, "start-" + test), DateTime.UtcNow.AddSeconds(1.2).Ticks.ToString());
                }
                yield return Until(() => FileReady("start-" + test), "Shared start " + test);
                start = new DateTime(long.Parse(File.ReadAllText(Path.Combine(dir, "start-" + test))), DateTimeKind.Utc).Subtract(DateTime.UnixEpoch).TotalSeconds;
                driving = true;
                while (Now() < start + 3.5) yield return null;
                driving = false; measuring = false;
                yield return new WaitForSecondsRealtime(1.3f);
                Check(minimum >= -.025f, test + " authoritative capsule separation min=" + minimum.ToString("0.0000"));
                Check(largestStep < .85f, test + " no large movement correction step=" + largestStep.ToString("0.000"));
                Check(SidPlayer.I.Navigation.MaxContactCorrection <= .121f, "Reconciliation remains bounded: " + SidPlayer.I.Navigation.MaxContactCorrection.ToString("0.000"));
                Check(visualMinimum >= -.025f, test + " rendered capsules remain separate min=" + visualMinimum.ToString("0.000"));
                var ack = classic ? SidNet.I.ContactAcceptedPosition : SidNetPlayer.Local.AcceptedPosition;
                Check((SidPlayer.I.transform.position - ack).magnitude < .15f, test + " owner settled on acknowledged position local=" + SidPlayer.I.transform.position.ToString("F3") + " accepted=" + ack.ToString("F3"));
                if (test == "walk" && index == 0) Check(SidPlayer.I.transform.position.x < Center.x, "Walking cannot cross stationary visitor");
                if (test == "reverse" && index == 1) Check(SidPlayer.I.transform.position.x > Center.x, "Running cannot cross stationary host");
                if (test == "jump" && index == 0) Check(SidPlayer.I.transform.position.x < Center.x, "Jump cannot pass through avatar");
                if (test == "crowd" && !Application.isBatchMode) { yield return new WaitForEndOfFrame(); ScreenCapture.CaptureScreenshot(Path.Combine(dir, role + "-crowd.png")); }
                Signal(role + "-done-" + test);
                if (index == 0) yield return Until(() => FileReady("visitor-done-" + test) && FileReady("third-done-" + test), "Peers completed " + test);
            }
            if (index == 2) { Leave(); yield return new WaitForSecondsRealtime(.5f); Application.Quit(failures == 0 ? 0 : 1); yield break; }
            yield return Until(() => classic ? LegacyCount() == 2 : SidNetPlayer.All.Count == 2, "Leaving player removes collider and roster entry");
            if (index == 0) Signal("ready-rejoin");
            yield return Until(() => FileReady("rejoin-ready"), "Rejoining player registered with fresh collision body", 120);
            Check(SidPlayerContacts.Blocks > 0 || index == 1, "Contact solver exercised");
            if (index == 0)
            {
                Signal("host-done");
                yield return Until(() => FileReady("visitor-finished"), "Visitor completed");
                Leave();
            }
            else { Signal("visitor-finished"); yield return Until(() => classic ? !SidNet.I.Connected : !SidOnline.InSession, "Host departure clears session"); }
            Application.Quit(failures == 0 ? 0 : 1);
        }
        string ReadCase() { try { return File.ReadAllText(Path.Combine(dir, "case.txt")); } catch (IOException) { return ""; } }
        int LegacyCount() { legacyBodies.Clear(); SidNet.I.ContactBodies(legacyBodies); return legacyBodies.Count + 1; }
        void Leave() { if (classic) SidNet.I.SendMessage("Close"); else SidOnline.Leave(); }
        static double Now() => DateTime.UtcNow.Subtract(DateTime.UnixEpoch).TotalSeconds;
        void Setup(string value)
        {
            phase = value; jumped = false; minimum = visualMinimum = 10; largestStep = 0; measuring = false;
            Vector3 offset = index == 0 ? Vector3.left * 2 : index == 1 ? Vector3.right * 2 : Vector3.forward * 4;
            if (value == "walk" || value == "jump") { if (index == 1) offset = Vector3.zero; }
            if (value == "reverse" && index == 0) offset = Vector3.zero;
            if (value == "crowd" && index == 2) offset = Vector3.back * 2;
            if (value == "overlap") offset = Vector3.zero;
            SidPlayer.I.Teleport(Center + offset, 0); previous = SidPlayer.I.transform.position;
        }
        void Update()
        {
            if (!driving || !SidPlayer.I) return;
            double t = Now() - start;
            if (t < 0) return;
            if (t < 2.5)
            {
                var wish = Vector3.zero; float speed = 5.2f;
                if (phase == "walk") { if (index == 0) { wish = Vector3.right; speed = 2.3f; } }
                else if (phase == "reverse") { if (index == 1) wish = Vector3.left; }
                else if (phase == "head-on" || phase == "crowd") wish = index == 0 ? Vector3.right : index == 1 ? Vector3.left : phase == "crowd" ? Vector3.forward : Vector3.zero;
                else if (phase == "jump" && index == 0)
                { wish = Vector3.right; if (!jumped) { SidPlayer.I.TestJump(); jumped = true; } }
                SidPlayer.I.Navigation.MoveBody(wish * speed * Time.deltaTime);
            }
            if (t > .6)
            {
                if (measuring) largestStep = Mathf.Max(largestStep, (SidPlayer.I.transform.position - previous).magnitude);
                previous = SidPlayer.I.transform.position; measuring = true;
                if (index == 0)
                {
                    legacyBodies.Clear();
                    if (classic) { SidNet.I.ContactBodies(legacyBodies); legacyBodies.Add(SidPlayerContacts.Shape(SidNet.I.ContactId, SidPlayer.I.transform.position)); }
                    else foreach (var p in SidNetPlayer.All) if (p.MotionReady) legacyBodies.Add(SidPlayerContacts.Shape(p.OwnerClientId, p.AcceptedPosition));
                    for (int i = 0; i < legacyBodies.Count; i++) for (int j = i + 1; j < legacyBodies.Count; j++)
                    {
                        minimum = Mathf.Min(minimum, SidPlayerContacts.Separation(legacyBodies[i], legacyBodies[j], out _));
                    }
                }
            }
        }
        void LateUpdate()
        {
            if (!driving) return;
            var at = SidPlayer.I.transform.position;
            var accepted = classic ? SidNet.I.ContactAcceptedPosition : SidNetPlayer.Local.AcceptedPosition;
            var shape = SidPlayerContacts.Shape(SidPlayerContacts.LocalId, at);
            foreach (var peer in SidPlayerContacts.Peers())
                trace.WriteLine(string.Join(",", phase, (Now() - start).ToString("F3", System.Globalization.CultureInfo.InvariantCulture),
                    Time.deltaTime, at.x, at.y, at.z, accepted.x, accepted.y, accepted.z, "contact", peer.id,
                    peer.feet.x, peer.feet.y, peer.feet.z, shape.height, shape.radius));
            trace.Flush();
            if (Now() < start + .6) return;
            var players = SidPlayerIdentity.Players.Where(p => p.Active && p.HasPosition && p.Body && !p.Hidden).ToArray();
            for (int i = 0; i < players.Length; i++) for (int j = i + 1; j < players.Length; j++)
            {
                var a = SidPlayerContacts.Shape((ulong)i, players[i].Local ? SidPlayer.I.transform.position : players[i].Body.transform.position);
                var b = SidPlayerContacts.Shape((ulong)j, players[j].Local ? SidPlayer.I.transform.position : players[j].Body.transform.position);
                visualMinimum = Mathf.Min(visualMinimum, SidPlayerContacts.Separation(a, b, out _));
            }
        }
    }
}
