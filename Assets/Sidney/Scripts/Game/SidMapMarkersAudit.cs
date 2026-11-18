using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>Opt-in solo check of the player markers (-sidneyMapMarkersAudit [dir]): one marker for you on the phone map and the
    /// minimap, never a stray remote one, the marker follows you, reopening the map never duplicates it, and inside a shop it
    /// stays on the town map at the shop street door instead of the staged room below the town.</summary>
    public sealed class SidMapMarkersAudit : MonoBehaviour
    {
        readonly List<string> results = new List<string>();
        string folder; int failures, errors;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (Environment.GetCommandLineArgs().Contains("-sidneyMapMarkersAudit") && !FindAnyObjectByType<SidMapMarkersAudit>())
                new GameObject("Map markers audit").AddComponent<SidMapMarkersAudit>();
        }
        void Awake()
        {
            var args = Environment.GetCommandLineArgs(); int i = Array.IndexOf(args, "-sidneyMapMarkersAudit");
            folder = i >= 0 && i + 1 < args.Length && !args[i + 1].StartsWith("-") ? args[i + 1] : Path.GetFullPath(Path.Combine(Application.dataPath, "..", "MapMarkersAudit"));
            Directory.CreateDirectory(folder);
            Application.logMessageReceived += (m, s, t) => { if (t == LogType.Error || t == LogType.Exception) { errors++; results.Add("ERROR " + m); } };
            StartCoroutine(Run());
        }
        void Check(bool ok, string name) { results.Add((ok ? "PASS " : "FAIL ") + name); if (!ok) failures++; File.WriteAllLines(Path.Combine(folder, "checks.txt"), results); }
        void Finish() { results.Add("RESULT " + (failures + errors == 0 ? "PASS" : "FAIL") + " failures=" + failures + " errors=" + errors); File.WriteAllLines(Path.Combine(folder, "checks.txt"), results); Application.Quit(failures + errors == 0 ? 0 : 1); }
        static int Count(string name) => SidUI.RootRT.GetComponentsInChildren<Transform>().Count(t => t.name == name);
        static SidMapView View() => SidUI.RootRT.GetComponentInChildren<SidMapView>();
        static Vector2 YouAt(SidMapView v) => ((RectTransform)v.GetComponentsInChildren<Transform>().First(t => t.name == "Map marker You")).anchoredPosition;
        static bool Near(Vector3 a, Vector3 b, float r) => Vector2.Distance(new Vector2(a.x, a.z), new Vector2(b.x, b.z)) <= r;

        IEnumerator InOut(SidGame game, SidPlayer player, SidStore store, string label)
        {
            if (!store || !store.outside || !store.room) { Check(false, label + ": store with a door and a room exists"); yield break; }
            player.Teleport(store.outside.position, store.outside.eulerAngles.y + 180);
            yield return new WaitForSecondsRealtime(0.5f);
            Check(Near(SidMapMarkers.LocalMapPoint().Value, player.transform.position, 0.05f), label + ": outside, the marker is where you stand");
            var door = player.Target;
            if (door) game.Interact(door);
            yield return new WaitForSecondsRealtime(1.8f);
            bool inside = player.InInterior && SidRoom.Current == store.room;
            Check(inside, label + ": inside the shop");
            var at = SidMapMarkers.LocalMapPoint().Value;
            Check(Near(at, store.DoorPosition, 0.05f), label + ": inside, the marker stays at the street door of the shop (" + at.ToString("F1") + ")");
            Check(player.transform.position.y < -50 && Mathf.Abs(at.y - player.transform.position.y) > 40, label + ": and not at the staged room below the town (y " + player.transform.position.y.ToString("F0") + ")");
            var uv = SidMapMarkers.UV(at);
            Check(uv.x > 0 && uv.x < 1 && uv.y > 0 && uv.y < 1, label + ": inside, the marker is on the atlas");
            SidPhone.Open("map"); yield return new WaitForSecondsRealtime(0.6f);
            var v = View(); Check(v && Count("Map marker You") == 1, label + ": phone map shows one marker for you while inside");
            if (v) { var pos = YouAt(v); yield return new WaitForSecondsRealtime(0.3f); Check(Vector2.Distance(pos, YouAt(v)) < 0.01f, label + ": the marker rests at the door while you stand inside"); }
            SidPhone.Close(); yield return new WaitForSecondsRealtime(0.3f);
            var exit = SidInteractable.All.FirstOrDefault(i => i && i.kind == SidKind.Door && i.target == store.outside && SidRoom.Of(i.transform) == store.room);
            if (exit) game.Interact(exit);
            yield return new WaitForSecondsRealtime(1.8f);
            Check(!player.InInterior && !SidRoom.Current, label + ": back outside");
            Check(Near(SidMapMarkers.LocalMapPoint().Value, player.transform.position, 0.05f), label + ": outside again, the marker follows your real position");
        }

        IEnumerator Run()
        {
            yield return new WaitForSecondsRealtime(5);
            var game = SidGame.I; game.NewGame("Marker check", new SidLook());
            yield return new WaitForSecondsRealtime(6);
            var player = SidPlayer.I; SidWorld.I.clockRunning = false; SidSave.State.minutes = 14 * 60;
            Check(SidPlayerIdentity.Players.All(p => p.Local), "solo: no remote players in the roster (" + SidPlayerIdentity.Players.Count + ")");
            Check(SidMapMarkers.LocalMapPoint().HasValue && Near(SidMapMarkers.LocalMapPoint().Value, player.transform.position, 0.05f), "solo: your map point is where you stand");
            yield return new WaitForSecondsRealtime(1);
            Check(Count("You") == 1, "minimap: exactly one marker for you (" + Count("You") + ")");
            Check(Count("Minimap player marker") == 0 && Count("Online player marker") == 0, "minimap and atlas: no remote player markers in solo");

            // the phone map: one marker, follows you, reopening never duplicates
            for (int k = 0; k < 3; k++)
            {
                SidPhone.Open("map"); yield return new WaitForSecondsRealtime(0.6f);
                var v = View();
                Check(v && Count("Map marker You") == 1 && Count("Online player marker") == 0, "phone map, open #" + (k + 1) + ": exactly one marker for you, no stray players");
                if (k == 1 && v)
                {
                    var before = YouAt(v);
                    SidPhone.Close(); yield return null;
                    player.Teleport(player.transform.position + new Vector3(60, 0, 25), 0); yield return new WaitForSecondsRealtime(0.4f);
                    SidPhone.Open("map"); yield return new WaitForSecondsRealtime(0.6f); v = View();
                    var after = v ? YouAt(v) : before;
                    Check(Vector2.Distance(before, after) > 5, "phone map: the marker follows you after a walk of 65 m (" + Vector2.Distance(before, after).ToString("F0") + " px)");
                    Check(Near(SidMapMarkers.LocalMapPoint().Value, player.transform.position, 0.05f), "phone map: the map point equals your new position");
                    var a = YouAt(v); player.Teleport(player.transform.position + new Vector3(-40, 0, 0), 0); yield return new WaitForSecondsRealtime(0.4f);
                    Check(Vector2.Distance(a, YouAt(v)) > 3, "phone map: the marker moves while the map stays open");
                }
                SidPhone.Close(); yield return new WaitForSecondsRealtime(0.3f);
                Check(Count("Map marker You") == 0, "phone map, closed #" + (k + 1) + ": its marker is gone with it (no leftovers)");
            }
            Check(Count("You") == 1, "minimap after closing and reopening the map: still exactly one marker for you");

            // beside a crowded shop door, the arrow must stay exactly on the player at every zoom (it used to slide away to dodge labels)
            var crowded = SidStore.Get("cafe");     // a shop door with the shop, activity and taxi pins all around it
            var home = crowded ? (Vector3?)crowded.DoorPosition : null;
            Check(home.HasValue, "crowded shop door found for the zoom check");
            if (home.HasValue)
            {
                player.Teleport(home.Value + new Vector3(0, 0, -3), 0); yield return new WaitForSecondsRealtime(0.6f);
                SidPhone.Open("map"); yield return new WaitForSecondsRealtime(0.8f);
                var v = View();
                foreach (var z in new[] { 1f, 2.6f, 1.6f, 1.6f })
                {
                    if (v) { v.ZoomBy(z); v.Focus(player.transform.position); }
                    yield return new WaitForSecondsRealtime(0.4f);
                    Check(v && v.PlayerOffset() < 0.5f, "next to crowded markers at zoom " + (v ? v.Zoom.ToString("F1") : "?") + ": your arrow is exactly on your position (" + (v ? v.PlayerOffset().ToString("F2") : "?") + " px off)");
                }
                SidPhone.Close(); yield return new WaitForSecondsRealtime(0.3f);
            }

            yield return InOut(game, player, SidStore.Get(SidStitchery.StoreId), "The Stitchery");
            yield return InOut(game, player, SidStore.Get(SidBank.StoreId), "The Bank");
            Check(Count("You") == 1, "minimap at the end: exactly one marker for you");
            Check(errors == 0, "zero runtime errors");
            Finish();
        }
    }
}
