using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>Opt-in checks for the option pins inside your own home (-sidneyHomePinsAudit folder, with an isolated
    /// -sidneySaveDir; -sidneyHomePinsLot / -sidneyHomePinsType pick the house).  Builds the home, furnishes each room a
    /// little, then in every room: no "Home Options" pin (the corner buttons do that), one pin per piece of furniture,
    /// each over its own piece in the room shown, no pins for plain seats, and a pin with one action runs it on the first
    /// click.  Writes checks.txt and a picture of each room, then quits (exit code 0 = pass).</summary>
    public sealed class SidHomePinsAudit : MonoBehaviour
    {
        readonly List<string> lines = new List<string>();
        string folder;
        int failures, errors;
        SidGame Game => SidGame.I;
        SidHousing Housing => SidHousing.I;
        bool Playing => Game && Game.Started && Game.Mode == SidGame.GameMode.Play;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (SidSave.Arg("-sidneyHomePinsAudit") != null && SidSave.Arg("-sidneySaveDir") != null)
                new GameObject("Home pins checks").AddComponent<SidHomePinsAudit>();
        }
        void Awake()
        {
            folder = Path.GetFullPath(SidSave.Arg("-sidneyHomePinsAudit"));
            Directory.CreateDirectory(folder);
            Application.logMessageReceived += Log;
            StartCoroutine(Guarded());
            StartCoroutine(Watchdog());
        }
        void OnDestroy() { Application.logMessageReceived -= Log; }
        void Log(string message, string stack, LogType type)
        {
            if (type != LogType.Error && type != LogType.Exception) return;
            errors++; Write("ERROR " + message + (type == LogType.Exception ? " " + stack.Split('\n').FirstOrDefault() : ""));
        }
        void Write(string line) { lines.Add(line); try { File.WriteAllLines(Path.Combine(folder, "checks.txt"), lines); } catch { } }
        void Check(bool ok, string label) { if (!ok) failures++; Write((ok ? "PASS " : "FAIL ") + label); }
        void Info(string label) => Write("INFO " + label);
        IEnumerator Until(System.Func<bool> predicate, float seconds = 30)
        {
            float end = Time.realtimeSinceStartup + seconds;
            while (!predicate() && Time.realtimeSinceStartup < end) yield return null;
        }
        IEnumerator Watchdog() { yield return new WaitForSecondsRealtime(600); Check(false, "finished within ten minutes"); Finish(); }
        void Finish()
        {
            Write("RESULT " + (failures == 0 && errors == 0 ? "PASS" : "FAIL") + " failures=" + failures + " errors=" + errors);
            Application.Quit(failures == 0 && errors == 0 ? 0 : 1);
        }
        IEnumerator Guarded()
        {
            var run = Run();
            while (true)
            {
                object step;
                try { if (!run.MoveNext()) break; step = run.Current; }
                catch (System.Exception e) { errors++; Write("ERROR the checks stopped: " + e.GetType().Name + " " + e.Message + " " + (e.StackTrace ?? "").Split('\n').FirstOrDefault()); break; }
                yield return step;
            }
            Finish();
        }
        IEnumerator Shot(string name, float wait = 0.6f)
        {
            yield return new WaitForSecondsRealtime(wait);
            yield return new WaitForEndOfFrame();
            var shot = ScreenCapture.CaptureScreenshotAsTexture();
            File.WriteAllBytes(Path.Combine(folder, name + ".png"), shot.EncodeToPNG());
            Destroy(shot);
            yield return null;
        }

        static readonly string[] Extras = { "furn_sofa", "furn_stove", "furn_armchair", "furn_kitchen_counter", "furn_chair", "furn_sewing_table", "furn_piano" };

        IEnumerator Run()
        {
            yield return new WaitForSecondsRealtime(4);
            Game.NewGame("Home pins test", new SidLook { modelId = SidLooks.DefaultModel });
            yield return Until(() => Playing, 150);
            Check(Playing, "a fresh adventure starts");
            if (!Playing) yield break;
            SidWorld.I.clockRunning = false; SidSave.State.minutes = 660;
            yield return new WaitForSecondsRealtime(1);
            string lot = SidSave.Arg("-sidneyHomePinsLot"), type = SidSave.Arg("-sidneyHomePinsType") ?? "";
            if (Housing.Mine == null || !string.IsNullOrEmpty(lot))
            {
                if (string.IsNullOrEmpty(lot)) lot = Housing.plots.FirstOrDefault(p => p != null && p.types.Contains("primrose") && Housing.IsFree(p.id))?.id;
                yield return Until(() => !Housing.Building, 20);
                bool claimed = lot != null && Housing.TestClaim(lot, type);
                Check(claimed, "claim " + lot + " / " + type);
                if (!claimed && lot != null)
                    Info("why not: availability " + Housing.Availability(lot) + ", type " + (Housing.Type(type)?.id ?? "missing") + ", building " + Housing.Building +
                        ", mine " + (Housing.Mine != null ? Housing.Mine.type.id + " on " + Housing.Mine.plot.id : "none") + ", free " + Housing.IsFree(lot) +
                        ", takes " + (Housing.Plot(lot) != null && Housing.Type(type) != null && Housing.Plot(lot).Takes(Housing.Type(type))));
            }
            else Info("the adventure came with a home: " + Housing.Mine.type.id);
            yield return new WaitForSecondsRealtime(1);
            if (SidTutorial.Busy) { SidTutorial.Abandon(); yield return null; }
            SidSave.State.coins = Mathf.Max(SidSave.State.coins, 100000);   // (enough for any house on the home lot)
            SidSave.Settings.reduceMotion = true;
            yield return Until(() => Housing.Mine != null && !Housing.Building, 60);
            // a different house on the home lot, as the phone's My House does (the starter lot takes the one-lot types)
            var want = string.IsNullOrEmpty(type) ? null : Housing.Type(type);
            if (want != null && Housing.Mine != null && Housing.Mine.type != want)
            {
                Info("the home lot " + Housing.Mine.plot.id + " takes " + string.Join("/", Housing.Mine.plot.types));
                if (!SidSave.State.ownedHouseDesigns.Contains(want.id)) SidSave.State.ownedHouseDesigns.Add(want.id);
                Check(Housing.Mine.plot.types.Contains(want.id) && Housing.CanUseDesign(want), "the home lot can have " + want.id);
                Housing.Renovate(want, null);
                yield return new WaitForSecondsRealtime(1);
                yield return Until(() => Housing.Mine != null && !Housing.Building && Housing.Mine.type == want, 60);
                Check(Housing.Mine != null && Housing.Mine.type == want, "the home is now " + want.id);
            }
            var home = Housing.Mine;
            Check(home != null, "a home is built" + (home != null ? " (" + home.type.id + ")" : ""));
            if (home == null) yield break;
            yield return new WaitForSecondsRealtime(1);
            Check(Housing.TestEnter(), "the front door opens");
            yield return Until(() => Playing && SidLocationView.Active && SidLocationView.Active.home != null, 15);
            yield return new WaitForSecondsRealtime(1.5f);
            var ctx = home.ctx;
            var hud = SidLocationHud.I;
            var pins = hud.Pins;
            Check(hud.Actions.Select(a => a.action.label).SequenceEqual(new[] { "Decorate", "Avatar", "Rooms" }), "the corner buttons: Decorate, Avatar, Rooms");

            int rooms = Mathf.Max(1, ctx.layout.rooms.Count);
            Info(home.type.id + " has " + rooms + " rooms: " + string.Join(", ", Enumerable.Range(0, rooms).Select(i => SidHomeRooms.Name(ctx, i))));
            for (int r = 0; r < rooms; r++)
            {
                SidHomeRooms.Visit(ctx, r);
                yield return new WaitForSecondsRealtime(1.2f);
                var view = SidRoomView.Of(ctx);
                int shown = view ? view.Current : 0;
                string name = SidHomeRooms.Name(ctx, shown);
                if (shown != r) { Info("could not stand in room " + r + " (" + SidHomeRooms.Name(ctx, r) + "), in " + name); continue; }
                // a piece of furniture in this room, as a player decorating would add
                string extra = Extras[r % Extras.Length], uid = null;
                var rect = ctx.layout.rooms[r];
                foreach (var w in ctx.layout.walls)
                {
                    for (float k = 0.3f; k <= 0.7f && uid == null; k += 0.2f)
                    {
                        var at = Vector2.Lerp(w.a, w.b, k) + w.inward * 0.5f;
                        if (!rect.Contains(at)) continue;
                        uid = SidDecor.TestPlace(extra, new Vector3(at.x, 0, at.y), Mathf.Atan2(w.inward.x, w.inward.y) * Mathf.Rad2Deg);
                    }
                    if (uid != null) break;
                }
                Info(name + ": placed " + extra + (uid != null ? "" : " — no room (" + SidDecor.LastTestError + ")"));
                yield return new WaitForSecondsRealtime(1.0f);
                // the pins rebuild when the room changes; nudge them for the new piece
                pins.enabled = false; yield return null; pins.enabled = true;
                yield return new WaitForSecondsRealtime(1.6f);

                var cam = SidCamera.I.cam;
                var furniture = Object.FindObjectsByType<SidFurniture>(FindObjectsSortMode.None).Where(f => f.home == ctx).ToList();
                foreach (var p in pins.pins)
                {
                    var t = p.data.target;
                    var f = t ? t.GetComponentInParent<SidFurniture>() : null;
                    var pl = ctx.ToLocal(p.data.point);
                    Info(name + " pin '" + p.data.label + "' (" + p.data.choices.Length + " choices: " + string.Join(" / ", p.data.choices.Select(c => c.label)) + ")" +
                        (p.Shown ? " shown" : " hidden") + " at " + pl.ToString("F2") + " room " + (view ? view.RoomAt(pl) : -1) +
                        (t ? " · " + t.kind + " '" + t.label + "' spot room " + (view ? view.RoomAt(ctx.ToLocal(t.transform.position)) : -1) : "") +
                        (f ? " · piece " + f.item + " room " + (view ? view.RoomAt(ctx.ToLocal(f.transform.position)) : -1) : ""));
                }
                Check(!pins.pins.Any(p => p.data.label == "Home Options"), name + ": no Home Options pin in the room (" + pins.pins.Count + " pins)");
                Check(!pins.pins.Any(p => p.data.target && p.data.target.kind == SidKind.Seat && !p.data.target.GetComponentInParent<SidFurniture>()?.GetComponentsInChildren<SidInteractable>().Any(i => i.kind != SidKind.Seat) == true),
                    name + ": no pins for plain seats (a click on the chair sits)");
                var byPiece = pins.pins.Where(p => p.data.target && p.data.target.GetComponentInParent<SidFurniture>()).GroupBy(p => p.data.target.GetComponentInParent<SidFurniture>()).ToList();
                Check(byPiece.All(g => g.Count() == 1), name + ": one pin per piece (" + string.Join(", ", byPiece.Where(g => g.Count() > 1).Select(g => g.Key.item)) + ")");
                foreach (var g in byPiece)
                {
                    var f = g.Key; var p = g.First();
                    var b = new Bounds(f.transform.TransformPoint(f.bounds.center), Vector3.zero);
                    for (int c = 0; c < 8; c++)
                        b.Encapsulate(f.transform.TransformPoint(new Vector3((c & 1) == 0 ? f.bounds.min.x : f.bounds.max.x, (c & 2) == 0 ? f.bounds.min.y : f.bounds.max.y, (c & 4) == 0 ? f.bounds.min.z : f.bounds.max.z)));
                    var flat = new Vector2(p.data.point.x - Mathf.Clamp(p.data.point.x, b.min.x, b.max.x), p.data.point.z - Mathf.Clamp(p.data.point.z, b.min.z, b.max.z));
                    bool inRoom = view && view.RoomAt(ctx.ToLocal(f.transform.TransformPoint(f.bounds.center))) == shown;
                    Check(inRoom, name + ": the " + f.item + " pin '" + p.data.label + "' belongs to a piece in this room");
                    Check(flat.magnitude < 0.05f && p.data.point.y >= b.max.y - 0.05f && p.data.point.y < b.max.y + 0.6f,
                        name + ": the " + f.item + " pin sits over the piece (" + flat.magnitude.ToString("F2") + " m off, " + (p.data.point.y - b.max.y).ToString("F2") + " m above)");
                }
                foreach (var f in furniture.Where(f => view && view.RoomAt(ctx.ToLocal(f.transform.TransformPoint(f.bounds.center))) != shown))
                    Check(!byPiece.Any(g => g.Key == f), name + ": no pin for the " + f.item + " in another room");
                yield return Shot("room-" + r + "-" + name.Replace(' ', '-').ToLowerInvariant());

                // a TV whose use spot reaches into the next room still switches on from its own room
                var tvPin = pins.pins.FirstOrDefault(p => p.Shown && p.data.target && p.data.target.kind == SidKind.Tv);
                if (tvPin != null && view && view.RoomAt(ctx.ToLocal(tvPin.data.target.transform.position)) != shown)
                {
                    tvPin.button.onClick.Invoke();
                    yield return Until(() => SidTv.IsOpen, 5);
                    Check(SidTv.IsOpen && view.Current == shown, name + ": Watch TV turns on the TV from this room (its spot is in " +
                        SidHomeRooms.Name(ctx, view.RoomAt(ctx.ToLocal(tvPin.data.target.transform.position))) + ")");
                    if (SidTv.IsOpen) SidTv.Current.Quit();
                    yield return Until(() => Playing, 5);
                }
                // one action: the first click does it, no options card
                var single = pins.pins.FirstOrDefault(p => p.Shown && p.data.choices.Length == 1 && p.data.target && p.data.target.kind != SidKind.Bed && p.data.target.kind != SidKind.Door && p.data.target.kind != SidKind.Tv);
                if (single != null)
                {
                    int orders = SidPlayer.I.Click.Orders;
                    single.button.onClick.Invoke();
                    yield return null;
                    Check(pins.Selected == null && !pins.Sheet && SidPlayer.I.Click.Orders > orders, name + ": '" + single.data.label + "' goes straight to it (no options card)");
                    SidPlayer.I.Click.Stop();
                    yield return Until(() => Playing, 3);
                }
                var multi = pins.pins.FirstOrDefault(p => p.Shown && p.data.choices.Length > 1);
                if (multi != null)
                {
                    multi.button.onClick.Invoke();
                    yield return new WaitForSecondsRealtime(0.4f);
                    Check(pins.Selected == multi && pins.Sheet, name + ": '" + multi.data.label + "' offers its " + multi.data.choices.Length + " actions");
                    yield return Shot("room-" + r + "-options", 0.2f);
                    pins.Close();
                    yield return null;
                }
            }
        }
    }
}
