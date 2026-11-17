using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using UnityEngine;
using UnityEngine.UI;

namespace SidneyHarbor.Game
{
    /// <summary>Opt-in multi-process acceptance test. Requires an isolated save and a shared coordination folder.</summary>
    public sealed class SidPlayerIdentityAudit : MonoBehaviour
    {
        string role, folder, phase = ""; bool classic; int failures, errors;
        readonly List<string> checks = new List<string>();
        static readonly Vector3 Center = new Vector3(-90, .2f, -58);
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (SidSave.Arg("-sidneyIdentityAudit") != null && SidSave.Arg("-sidneySaveDir") != null)
                new GameObject("Player identity acceptance audit").AddComponent<SidPlayerIdentityAudit>();
        }
        void Awake()
        {
            role = SidSave.Arg("-sidneyIdentityAudit"); folder = SidSave.Arg("-sidneyIdentityOut");
            classic = SidSave.Arg("-sidneyIdentityTransport") == "classic";
            Directory.CreateDirectory(folder); Application.logMessageReceived += Log;
            StartCoroutine(Run());
        }
        void OnDestroy() => Application.logMessageReceived -= Log;
        void Log(string message, string trace, LogType type)
        { if (type == LogType.Error || type == LogType.Exception) { errors++; checks.Add("ERROR " + message); Flush(); Application.Quit(1); } }
        void Flush() => File.WriteAllLines(Path.Combine(folder, role + "-checks.txt"), checks);
        void Check(bool ok, string label) { checks.Add((ok ? "PASS " : "FAIL ") + label); if (!ok) failures++; Flush(); }
        static readonly string[] Steps = { "stop", "host-left", "depart", "cluster", "rename", "move" };
        void Command(string value) { phase = value; File.WriteAllText(Path.Combine(folder, "phase-" + value), "ready"); }
        string ReadPhase() { foreach (var step in Steps) if (File.Exists(Path.Combine(folder, "phase-" + step))) return step; return ""; }
        bool Ready(string player)
        {
            try
            {
                var path = Path.Combine(folder, player + "-checks.txt");
                return File.Exists(path) && File.ReadAllText(path).Contains("PASS session and local identity ready");
            }
            catch (IOException) { return false; }
        }
        IEnumerator Until(Func<bool> ready, string label, float timeout = 45)
        {
            float deadline = Time.unscaledTime + timeout;
            while (!ready() && Time.unscaledTime < deadline) yield return new WaitForSecondsRealtime(.15f);
            Check(ready(), label);
        }
        Text[] Labels(bool map) => SidUI.RootRT.GetComponentsInChildren<Text>().Where(t => map
            ? t.transform.parent.name.StartsWith("Map label ") && t.transform.parent.parent.name == "Online players"
            : t.name == "Username" && t.GetComponentInParent<SidPlayerNames>()).ToArray();
        bool Names(bool map, int count) => Labels(map).Length == count && Labels(map).All(t => !t.supportRichText && !string.IsNullOrWhiteSpace(t.text));
        void CheckSeparated(bool map)
        {
            var labels = Labels(map); var corners = new Vector3[4]; var rects = new List<Rect>();
            Check(labels.All(t => t.cachedTextGenerator.verts.Count > 4), (map ? "map" : "world") + " usernames contain rendered glyph geometry");
            foreach (var label in labels)
            {
                ((RectTransform)label.transform.parent).GetWorldCorners(corners);
                var rect = Rect.MinMaxRect(corners[0].x, corners[0].y, corners[2].x, corners[2].y);
                Check(rect.xMin >= -1 && rect.xMax <= Screen.width + 1 && rect.yMin >= -1 && rect.yMax <= Screen.height + 1, (map ? "map" : "world") + " name fits screen: " + label.text);
                rects.Add(rect);
            }
            for (int i = 0; i < rects.Count; i++) for (int j = i + 1; j < rects.Count; j++)
                Check(!rects[i].Overlaps(rects[j]), (map ? "map" : "world") + " clustered names do not overlap " + i + "/" + j);
        }
        IEnumerator Shot(string name)
        {
            yield return new WaitForSecondsRealtime(.5f); yield return new WaitForEndOfFrame();
            var texture = ScreenCapture.CaptureScreenshotAsTexture();
            File.WriteAllBytes(Path.Combine(folder, name + ".png"), texture.EncodeToPNG()); Destroy(texture);
        }
        void Position(Vector3 position)
        {
            var player = SidPlayer.I; if (!player) return;
            player.frozen = true; player.Teleport(position, 0);
        }
        void Camera()
        {
            var pos = Center + new Vector3(2, 4, -9); var look = Center + Vector3.up * 1.1f;
            SidCamera.I.transform.position = pos; SidCamera.I.transform.LookAt(look); SidCamera.I.Shot(pos, look, 55);
        }
        IEnumerator Run()
        {
            if (classic)
            {
                yield return new WaitForSecondsRealtime(3);
                SidSave.Settings.playerName = role == "host" ? "Harbour host" : role == "visitor" ? "Isla visitor" : role == "late" ? "Late guest" : "New guest";
                SidNet.ShowLobby(); SidWindows.CloseTop();
                if (role == "host") { SidNet.I.Host(); SidGame.I.NewGame(SidSave.Settings.playerName, new SidLook { modelId = SidLooks.DefaultModel }); }
                else SidNet.I.Join(new IPEndPoint(IPAddress.Loopback, SidNet.GamePort));
            }
            yield return Until(() => SidGame.I && SidGame.I.Started && SidPlayerIdentity.Players.Any(p => p.Local && p.HasPosition), "session and local identity ready", 100);
            Position(Center + Vector3.right * (role == "host" ? 0 : role == "visitor" ? 2 : -2));
            Camera(); yield return new WaitForSecondsRealtime(1);
            if (role != "host") { yield return Visitor(); yield break; }
            File.WriteAllText(Path.Combine(folder, "need-visitor"), "ready");
            yield return Until(() => SidPlayerIdentity.Players.Count == 2 && SidPlayerIdentity.Players.All(p => p.HasPosition), "first visitor joins live roster");
            yield return new WaitForSecondsRealtime(7); Camera();
            Check(Names(false, 2), "both usernames persist beyond old four-second bark lifetime");
            Check(SidUI.RootRT.GetComponentsInChildren<SidPlayerNames>().Single().GetComponentsInChildren<Graphic>().All(g => !g.raycastTarget), "nameplates never intercept gameplay input");
            yield return Shot("world-two-players");
            SidPhone.Open("map"); yield return new WaitForSecondsRealtime(.5f);
            Check(Names(true, 2), "open map shows own username and visitor");
            Check(Labels(true).Any(t => t.text.EndsWith(" (you)")), "local map marker is explicitly identified");
            File.WriteAllText(Path.Combine(folder, "need-late"), "ready");
            yield return Until(() => SidPlayerIdentity.Players.Count == 3 && SidPlayerIdentity.Players.All(p => p.HasPosition), "late joiner enters server");
            yield return Until(() => Names(true, 3), "late joiner appears without reopening map");
            Check(SidUI.RootRT.GetComponentsInChildren<Transform>().Count(t => t.name == "Online player marker") == 2, "exactly two remote person markers, plus blue local arrow");
            Command("move");
            var moving = SidPlayerIdentity.Players.First(p => !p.Local && p.Name == "Isla visitor"); var before = moving.MapPosition;
            var markerBefore = Labels(true).First(t => t.text == moving.Name).transform.parent.position;
            yield return new WaitForSecondsRealtime(2.5f);
            Check(Vector3.Distance(before, moving.MapPosition) > .5f, "existing network stream updates moving visitor position");
            Check(Vector3.Distance(markerBefore, Labels(true).First(t => t.text == moving.Name).transform.parent.position) > .2f, "open map marker follows network movement");
            Command("rename");
            yield return Until(() => moving.Name == "<Isla> visitor", "username changes propagate through existing transport");
            yield return Until(() => Labels(true).Any(t => t.text == "<Isla> visitor" && !t.supportRichText), "map renders username literally, without markup interpretation");
            Command("cluster"); Position(Center);
            yield return new WaitForSecondsRealtime(2);
            foreach (var resolution in new[] { new Vector2Int(1280, 720), new Vector2Int(1920, 1080), new Vector2Int(1024, 768) })
            {
                Screen.SetResolution(resolution.x, resolution.y, false); yield return new WaitForSecondsRealtime(.8f);
                var map = SidUI.RootRT.GetComponentInChildren<SidMapView>(); map.Focus(Center); yield return new WaitForSecondsRealtime(.4f);
                Check(Names(true, 3), "all clustered players named on map " + resolution); CheckSeparated(true);
                yield return Shot("map-cluster-" + resolution.x + "x" + resolution.y);
                SidPhone.Close(); Camera(); yield return new WaitForSecondsRealtime(.4f); yield return new WaitForEndOfFrame();
                Check(Names(false, 3), "all clustered players named in world " + resolution); CheckSeparated(false);
                yield return Shot("world-cluster-" + resolution.x + "x" + resolution.y); SidPhone.Open("map");
            }
            SidPhone.Close(); Camera(); yield return new WaitForSecondsRealtime(.5f); yield return new WaitForEndOfFrame();
            Check(Names(false, 3), "all three clustered characters have nameplates"); CheckSeparated(false);
            Check(Labels(false).Any(t => t.text == "<Isla> visitor"), "world nameplate also updates username");
            SidHUD.I.Bark(moving.Target, "Hello from the harbour!", 2);
            yield return new WaitForSecondsRealtime(.3f); CheckSeparated(false);
            yield return Shot("world-cluster-and-chat");
            SidCamera.I.firstPerson = true; yield return null; yield return null;
            Check(Labels(false).All(t => t.text != "Harbour host"), "first-person view hides own obstructing nameplate");
            SidCamera.I.firstPerson = false; Camera();
            SidPhone.Open("map"); Command("depart");
            yield return Until(() => SidPlayerIdentity.Players.Count == 2, "departed guest removed from roster", 25);
            yield return Until(() => Names(true, 2) && Labels(true).All(t => t.text != "Late guest"), "departed guest removed from open map");
            SidPhone.Close(); Camera(); yield return new WaitForSecondsRealtime(.3f); yield return new WaitForEndOfFrame();
            Check(Names(false, 2) && Labels(false).All(t => t.text != "Late guest"), "departed guest nameplate removed");
            Check(SidUI.RootRT.GetComponentsInChildren<Transform>().Count(t => t.name == "Minimap player marker") == 1, "minimap shows exactly the one remote player left (departed guest removed, no duplicates)");
            SidPhone.Open("map"); File.WriteAllText(Path.Combine(folder, "need-rejoin"), "ready");
            yield return Until(() => SidPlayerIdentity.Players.Count == 3 && Names(true, 3), "fresh client rejoins an already open map", 60);
            yield return Until(() => Ready("rejoin"), "rejoined client finishes entering town before server shutdown", 60);
            Check(Labels(true).Any(t => t.text == "New guest") && Labels(true).All(t => t.text != "Late guest"), "rejoin has new identity with no stale marker");
            // Existing route/view controls must still work while online identities are visible.
            var view = SidUI.RootRT.GetComponentInChildren<SidMapView>(); view.ResetView(); Check(Mathf.Abs(view.Zoom - 1) < .01f, "Whole town reset preserved");
            view.Focus(Center); Check(view.Zoom >= 2.2f, "map focus/zoom preserved");
            Command("host-left"); if (classic) Destroy(SidNet.I.gameObject); else SidOnline.Leave();
            yield return Until(() => SidPlayerIdentity.Players.Count == 0, "ending session removes every network identity", 25);
            yield return Until(() => Names(true, 1) && Labels(true)[0].text == "You", "offline map retains only original local arrow");
            SidPhone.Close(); Camera(); yield return new WaitForSecondsRealtime(.3f); yield return new WaitForEndOfFrame();
            Check(Labels(false).Length == 0, "offline gameplay has no stale network nameplates");
            Check(errors == 0, "zero runtime errors"); Command("stop"); Finish();
        }
        IEnumerator Visitor()
        {
            while (ReadPhase() != "stop")
            {
                var next = ReadPhase();
                if (next != phase)
                {
                    phase = next;
                    if (phase == "rename" && role == "visitor") SidSave.Settings.playerName = "<Isla> visitor";
                    if (phase == "cluster") Position(Center);
                    if (phase == "depart" && role == "late") { Check(errors == 0, "guest exits without runtime errors"); Finish(); yield break; }
                }
                if (phase == "move" && role == "visitor") Position(SidPlayer.I.transform.position + Vector3.right * Time.unscaledDeltaTime * 2);
                yield return null;
            }
            yield return Until(() => SidPlayerIdentity.Players.Count == 0, "host departure clears visitor's session identities", 25);
            Check(errors == 0, "visitor remains functional through host departure"); Finish();
        }
        void Finish() { checks.Add("RESULT " + (failures == 0 ? "PASS" : "FAIL") + " failures=" + failures); Flush(); Application.Quit(failures == 0 ? 0 : 1); }
    }
}
