using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>Opt-in checks for SH-099 (-sidneyDecorAudit folder, with an isolated -sidneySaveDir; -sidneyDecorTypes
    /// "primrose,house1" limits the houses): decorating works and places things where they belong, in every room of every house
    /// model.  Things stand on every kind of top (tables, dressers, shelves inside a piece), and on what stands there; they
    /// travel and go back in the bag together; the cursor picks the lamp and not the table under it; a chair slides under a
    /// table; pictures hang where you point, find the middle of a wall and of the dresser below, on every wall of every
    /// room; rugs lie under furniture; ceiling lamps hang from the ceiling, over doorways too; paint shows its own colour;
    /// undo, the room buttons and "Go to store" do what they say.  Writes checks.txt and pictures, then quits (0 = pass).</summary>
    public sealed class SidDecorAudit : MonoBehaviour
    {
        readonly List<string> lines = new List<string>();
        string folder, tag = "";
        int failures, errors;
        SidGame Game => SidGame.I;
        SidHousing Housing => SidHousing.I;
        bool Playing => Game && Game.Started && Game.Mode == SidGame.GameMode.Play;
        SidHomeContext Ctx => SidDecor.Ctx;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (SidSave.Arg("-sidneyDecorAudit") != null && SidSave.Arg("-sidneySaveDir") != null)
                new GameObject("SH-099 checks").AddComponent<SidDecorAudit>();
        }
        void Awake()
        {
            folder = Path.GetFullPath(SidSave.Arg("-sidneyDecorAudit"));
            Directory.CreateDirectory(folder);
            Application.logMessageReceived += Log;
            StartCoroutine(Guarded()); StartCoroutine(Watchdog());
        }
        void OnDestroy() { Application.logMessageReceived -= Log; }
        void Log(string message, string stack, LogType type)
        {
            if (type != LogType.Error && type != LogType.Exception) return;
            errors++; Write("ERROR " + message + (type == LogType.Exception ? " " + string.Join(" | ", stack.Split('\n').Take(3)) : ""));
        }
        void Write(string line) { lines.Add(line); try { File.WriteAllLines(Path.Combine(folder, "checks.txt"), lines); } catch { } }
        bool Check(bool ok, string label) { if (!ok) failures++; Write((ok ? "PASS " : "FAIL ") + tag + label); return ok; }
        void Info(string label) => Write("INFO " + tag + label);
        IEnumerator Until(System.Func<bool> predicate, float seconds = 30)
        {
            float end = Time.realtimeSinceStartup + seconds;
            while (!predicate() && Time.realtimeSinceStartup < end) yield return null;
        }
        IEnumerator Watchdog() { yield return new WaitForSecondsRealtime(540); Check(false, "finished within nine minutes"); Finish(); }
        void Finish()
        {
            Write("RESULT " + (failures == 0 && errors == 0 ? "PASS" : "FAIL") + " failures=" + failures + " errors=" + errors);
            Application.Quit(failures == 0 && errors == 0 ? 0 : 1);
        }
        IEnumerator Guarded()
        {
            var stack = new Stack<IEnumerator>(); stack.Push(Run());
            while (stack.Count > 0)
            {
                object step;
                try { if (!stack.Peek().MoveNext()) { stack.Pop(); continue; } step = stack.Peek().Current; }
                catch (System.Exception e) { errors++; Write("ERROR the checks stopped: " + e.GetType().Name + " " + e.Message + " " + string.Join(" | ", (e.StackTrace ?? "").Split('\n').Take(4))); break; }
                if (step is IEnumerator inner) { stack.Push(inner); continue; }
                yield return step;
            }
            Finish();
        }
        IEnumerator Shot(string name, float wait = 0.7f)
        {
            yield return new WaitForSecondsRealtime(wait);
            yield return new WaitForEndOfFrame();
            var shot = ScreenCapture.CaptureScreenshotAsTexture();
            File.WriteAllBytes(Path.Combine(folder, name + ".jpg"), shot.EncodeToJPG(85));
            Destroy(shot);
            yield return null;
        }

        // ------------------------------------------------------------ hands
        Camera Cam => SidCamera.I.cam;
        /// <summary>Point the (test) mouse at a spot of the home's frame and let decorate mode see it for a few frames.</summary>
        IEnumerator Point(Vector3 local, int frames = 3)
        {
            SidDecor.TestMouse = true; SidDecor.TestMousePos = Cam.WorldToScreenPoint(Ctx.ToWorld(local));
            for (int i = 0; i < frames; i++) yield return null;
        }
        IEnumerator Click() { SidDecor.TestMouseDown = SidDecor.TestMouseHeld = true; yield return null; SidDecor.TestMouseHeld = false; yield return null; yield return null; }
        IEnumerator Still(float seconds = 1.2f)
        {   // wait for the camera to arrive, or the cursor points through a moving picture
            float end = Time.realtimeSinceStartup + seconds + 2; var p = Cam.transform.position; float still = 0;
            while (Time.realtimeSinceStartup < end && still < 0.15f) { yield return null; var q = Cam.transform.position; still = (q - p).magnitude < 0.0005f ? still + Time.unscaledDeltaTime : 0; p = q; }
        }
        void Give(string id, int n = 1) { int have = SidSave.State.Count(id); if (have < n) SidSave.State.Add(id, n - have); }
        void Hands() { SidDecor.TestMouse = SidDecor.TestMouseHeld = SidDecor.TestMouseDown = SidDecor.TestNoAim = false; if (SidDecor.Held) SidDecor.I.CancelHeld(); }
        SidFurniture At(string uid) => uid != null ? SidDecor.Find(uid) : null;
        static string F(Vector3 v) => v.x.ToString("0.00") + "," + v.y.ToString("0.00") + "," + v.z.ToString("0.00");
        Rect Room { get { var v = SidRoomView.Of(Ctx); return v ? v.CurrentRect : Ctx.layout.rooms[0]; } }
        string RoomName { get { var v = SidRoomView.Of(Ctx); return v ? v.CurrentName : "house"; } }

        /// <summary>Set a piece on the floor of this room, the first free place from its middle outwards (at one of the yaws).</summary>
        string OnFloor(string id, params float[] yaws)
        {
            var r = Room; if (yaws.Length == 0) yaws = new[] { 0f, 90, 180, 270 };
            string why = null;
            for (float ring = 0; ring < r.size.magnitude / 2; ring += 0.2f)
                for (int k = 0; k < (ring == 0 ? 1 : 16); k++)
                {
                    float a = k * Mathf.PI / 8; var p = r.center + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * ring; if (!r.Contains(p)) continue;
                    foreach (var y in yaws)
                    {
                        var at = new Vector3(p.x, 0, p.y);
                        why = SidDecor.IsValidAt(id, at, y); if (why != null) continue;
                        Give(id); return SidDecor.TestPlace(id, at, y);
                    }
                }
            Info("no free floor for " + id + " in the " + RoomName + ": " + why);
            return null;
        }
        /// <summary>Stand a piece on a host's top (the level nearest y), the first place that works.</summary>
        string OnTop(string id, SidFurniture host, float y, out string why)
        {
            why = "no top";
            var t = SidDecorPlacement.TopAt(host.Item, y); if (t == null) return null;
            var r = t.Rect; const float step = 0.05f; var it = SidCatalog.Get(id); var b = SidHome.ModelBounds(id);
            var spots = new List<Vector2>();
            for (float x = r.center.x - Mathf.Floor(r.width / 0.1f) * step; x <= r.xMax; x += step) for (float z = r.center.y - Mathf.Floor(r.height / 0.1f) * step; z <= r.yMax; z += step) spots.Add(new Vector2(x, z));
            foreach (var p in spots.OrderBy(q => (q - r.center).sqrMagnitude))
                foreach (float turn in new[] { 0f, 90 })
                {
                    var bc = SidDecorPlacement.Rot(b.center.x, b.center.z, turn); var lp = p - bc;
                    var no = SidDecorPlacement.Stands(b, SidDecorShapes.Get(id), t, lp, turn, host.Item.name); if (no != null) { why = no; continue; }
                    var w = SidDecorPlacement.Rot(lp.x, lp.y, host.lyaw); var at = new Vector3(host.lpos.x + w.x, host.lpos.y + t.y, host.lpos.z + w.y);
                    why = SidDecor.IsValidAt(id, at, host.lyaw + turn, "surface"); if (why != null) continue;
                    Give(id); var uid = SidDecor.TestPlace(id, at, host.lyaw + turn, "surface"); if (uid != null && SidDecorPlacement.HostOf(At(uid)) == host) return uid;
                    why = "stands on something else"; if (uid != null) SidDecor.TestStore(uid);
                }
            return null;
        }
        void Clear(HashSet<string> keep)
        {
            foreach (var f in SidHome.Pieces.Where(f => f && f.home == Ctx && !keep.Contains(f.uid)).ToArray()) SidHome.PutAway(f);
            Physics.SyncTransforms();
        }

        // ------------------------------------------------------------ the run
        IEnumerator Run()
        {
            yield return new WaitForSecondsRealtime(4);
            Check(SidDecorShapes.Count > 140, "the furniture's measured shapes are in the build (" + SidDecorShapes.Count + ")");
            foreach (var it in SidCatalog.Items.Values.Where(i => i.furniture && !SidGardenRules.IsPlanter(i.id)))
            {
                var s = SidDecorShapes.Get(it.id);
                if (s == null) { Check(false, it.id + " has a measured shape"); continue; }
                if (it.IsHost && s.tops.Count > 0 && !s.tops.Any(t => Mathf.Abs(t.y - it.surfaceTop) < 0.03f)) Check(false, it.id + ": a measured top at the catalogue's height " + it.surfaceTop);
            }
            Game.NewGame("SH-099 test", new SidLook { modelId = SidLooks.DefaultModel });
            yield return Until(() => Playing, 150);
            if (!Check(Playing, "a fresh adventure starts")) yield break;
            SidWorld.I.clockRunning = false; SidSave.State.minutes = 660; SidSave.State.coins = 50000;
            yield return new WaitForSecondsRealtime(1.5f);
            if (SidTutorial.Busy) { SidTutorial.Abandon(); yield return null; }
            var free = Housing.plots.FirstOrDefault(p => p != null && p.types.Contains("primrose") && Housing.IsFree(p.id));
            if (Housing.Mine == null && free != null) Housing.TestClaim(free.id, "primrose");
            yield return Until(() => Housing.Mine != null && !Housing.Building, 60);
            string only = SidSave.Arg("-sidneyDecorTypes");
            var ids = (only ?? "primrose,sagebrook,rosehip,house1,house2,house3").Split(',');
            bool first = true;
            foreach (var id in ids)
            {
                tag = id + ": ";
                var type = Housing.Type(id); if (type == null) { Check(false, "is a house model"); continue; }
                var lot = Housing.plots.FirstOrDefault(p => p != null && p.frame && p.arrive && p.types.Contains(id) && p.Takes(type) && p.InteriorFor(type.interior) != null);
                if (lot == null) { Check(false, "has a lot"); continue; }
                if (Housing.InsideHouse) { Housing.TestExit(); yield return Until(() => Playing && !Housing.InsideHouse, 10); }
                var h = Housing.TestModel(lot.id, id);
                yield return new WaitForSecondsRealtime(1.2f);
                if (!Check(h != null && Housing.Mine == h, "stands on " + lot.id)) continue;
                yield return House(id, first);
                if (first) yield return Wardrobe(lot.id, id);
                first = false;
            }
            tag = "";
            yield return Store();
        }

        IEnumerator Decorate()
        {
            yield return Until(() => SidDecor.I && SidDecor.I.CanBegin && Playing, 5);
            SidHome.Enter();
            yield return Until(() => SidDecor.Active && SidDecor.Ui != null, 5);
            yield return Still();
        }

        IEnumerator House(string id, bool full)
        {
            Check(Housing.TestEnter(), "the front door opens");
            yield return Until(() => Playing && Housing.InsideHouse, 12);
            yield return new WaitForSecondsRealtime(1f);
            yield return Decorate();
            if (!Check(SidDecor.Active, "decorating starts")) yield break;
            var ctx = Ctx; var keep = new HashSet<string>(ctx.items.Select(p => p.uid));
            foreach (var w in ctx.layout.walls) if (Mathf.Abs(w.inward.x) < 0.99f && Mathf.Abs(w.inward.y) < 0.99f) Info("a slanted wall: " + w.a + " " + w.b);
            if (SidDecor.Ui != null) Check(SidDecor.Ui.RoomTabCount == ctx.layout.rooms.Count, "a button for each of its " + ctx.layout.rooms.Count + " rooms");
            if (SidSave.Arg("-sidneyDecorOnly") == "outside") { yield return Front(id, full); SidDecor.TestEnd(); yield return Until(() => Playing, 5); yield return FrontKept(id, full); yield break; }
            for (int room = 0; room < ctx.layout.rooms.Count; room++)
            {
                var view = SidRoomView.Of(ctx);
                if (view && view.Current != room) { SidDecor.I.GoToRoom(room); yield return null; yield return Still(); }
                tag = id + "/" + RoomName + ": ";
                if (!Check(!view || view.Current == room && SidDecor.Active, "the room button leads there")) continue;
                yield return OneRoom(id, room, keep);
                Clear(keep);
            }
            tag = id + ": ";
            if (full) { yield return Tops(keep); Clear(keep); yield return Together(id, keep); Clear(keep); yield return UndoIt(keep); Clear(keep); yield return Carry(keep); Clear(keep); }
            yield return PaintIt(id);
            yield return Colours(id); Clear(keep); yield return Doormat(id); yield return Front(id, full);
            if (full) { yield return Buttons(id); Clear(keep); }
            SidDecor.TestEnd(); yield return Until(() => Playing, 5);
            Check(!SidDecor.Active, "Done ends decorating");
            yield return FrontKept(id, full);
        }

        /// <summary>In each room: a table with a lamp on it, a rug under both, a picture on every wall long enough, a ceiling lamp;
        /// by the mouse where it matters.</summary>
        IEnumerator OneRoom(string id, int room, HashSet<string> keep)
        {
            Hands(); var ctx = Ctx; var L = ctx.layout; var r = Room;
            // a side table by hand: from the tray, pointed at the floor, clicked
            var table = At(OnFloor("dept_liv_round_side_table")) ?? At(OnFloor("furn_nightstand"));
            if (Check(table, "a little table goes on the floor"))
            {
                Give("furn_table_lamp"); SidDecor.TestChoose("furn_table_lamp"); yield return null;
                var top = SidDecorPlacement.TopsOf(table.Item)[0];
                yield return Point(table.lpos + Vector3.up * top.y, 4);
                var held = SidDecor.Held; yield return Click();
                Check(held && !SidDecor.Held && SidDecorPlacement.HostOf(held) == table && Mathf.Abs(held.transform.position.y - ctx.ToWorld(table.lpos + Vector3.up * top.y).y) < 0.01f, "a lamp pointed at the table stands on it");
                if (held && !SidDecor.Held)
                {
                    // the cursor on the lamp's shade: the lamp, not the table
                    yield return Point(held.lpos + Vector3.up * (held.bounds.max.y * 0.8f)); 
                    Check(SidDecor.TestHover == held.uid, "the cursor on the lamp picks the lamp");
                    yield return Point(table.lpos + Vector3.up * (top.y * 0.5f));
                    Check(SidDecor.TestHover == table.uid || SidDecor.TestHover != held.uid, "the cursor on the table does not pick the lamp");
                }
                Hands();
                // a rug under it all
                string rugWhy = null; bool rug = false;
                foreach (var rid in new[] { "furn_rug_round", "dept_bed_ivory_oval_rug", "dept_liv_cream_tribal_rug" })
                    for (float a = 0; a < 360 && !rug; a += 45)
                    {
                        var d = SidDecorPlacement.Rot(0, 0.5f, a); var at = table.lpos + new Vector3(d.x, 0, d.y);
                        rugWhy = SidDecor.IsValidAt(rid, at, 0); if (rugWhy == null) rug = SidDecor.TestPlace(rid, at, 0) != null;
                    }
                if (Mathf.Min(r.width, r.height) > 2.4f) Check(rug, "a rug lies under the table (" + rugWhy + ")"); else Info("too small for a rug: " + rugWhy);
            }
            // a picture on every wall of the room, where the cursor points
            int walls = 0, hung = 0; var bad = new List<string>();
            for (int i = 0; i < L.walls.Count; i++)
            {
                var w = L.walls[i]; var u = SidDecorPlacement.Dir(w); var mid = (w.a + w.b) / 2; var inside = mid + w.inward * 0.3f;
                if (!r.Contains(inside) || w.Length < 1.0f) continue;
                walls++;
                // turn to face it
                float want = SidDecorPlacement.YawOf(-w.inward); int k = Mathf.RoundToInt(Mathf.Repeat(want, 360) / 90) % 4;
                SidDecor.I.TestView(k); yield return Still();
                Give("furn_wall_art_2"); SidDecor.TestChoose("furn_wall_art_2"); yield return null;
                var b = SidHome.ModelBounds("furn_wall_art_2");
                bool done = false; string why = null;
                foreach (float part in new[] { 0.5f, 0.3f, 0.7f, 0.15f, 0.85f })
                {
                    float s = w.Length * part; var face = w.a + u * s;
                    yield return Point(new Vector3(face.x, 1.6f, face.y));
                    var f = SidDecor.Held; if (!f) { why = "nothing in hand"; break; }
                    bool ok = SidDecor.TestFits(out why, out var pose);
                    if (!ok) continue;
                    yield return Click();
                    if (SidDecor.Held) { why = "the click didn't hang it"; continue; }
                    int on = SidDecorPlacement.WallOf(ctx, f.lpos, f.lyaw);
                    float gap = Vector2.Dot(new Vector2(f.lpos.x, f.lpos.z) - w.a, w.inward) + b.min.z;
                    float along = Vector2.Dot(new Vector2(f.lpos.x, f.lpos.z) - w.a, u);
                    done = on == i && gap > 0 && gap < 0.02f && Mathf.Abs(Mathf.DeltaAngle(f.lyaw, SidDecorPlacement.YawOf(w.inward))) < 0.1f && Mathf.Abs(along - s) < 0.75f;
                    if (!done) why = "wall " + on + "/" + i + " gap " + gap.ToString("0.000") + " along " + along.ToString("0.00") + " for " + s.ToString("0.00");
                    break;
                }
                Hands();
                if (done) hung++; else bad.Add(i + " (" + w.Length.ToString("0.0") + " m): " + why);
            }
            Check(walls > 0 && hung >= walls - bad.Count(x => x.Contains("doorway") || x.Contains("Not enough wall") || x.Contains("window") || x.Contains("in the way on that wall")), "a picture hangs flat where you point on its walls (" + hung + " of " + walls + ")" + (bad.Count > 0 ? ": " + string.Join("; ", bad) : ""));
            if (hung < walls) Info("walls without a picture: " + string.Join("; ", bad));
            // a ceiling lamp over the middle, and over a doorway
            string lampId = "dept_bed_ginkgo_ceiling_lamp"; var c = new Vector3(r.center.x, 0, r.center.y); string lw = null; string lamp = null;
            foreach (var o in new[] { Vector3.zero, Vector3.right, Vector3.left, Vector3.forward, Vector3.back }) { lw = SidDecor.IsValidAt(lampId, c + o * 0.8f, 0); if (lw == null) { Give(lampId); lamp = SidDecor.TestPlace(lampId, c + o * 0.8f, 0); break; } }
            if (Check(lamp != null, "a ceiling lamp hangs near the middle (" + lw + ")"))
            {
                yield return null; yield return null; var f = At(lamp); var rb = f.GetComponentsInChildren<Renderer>()[0].bounds; foreach (var x in f.GetComponentsInChildren<Renderer>()) rb.Encapsulate(x.bounds);
                Check(Mathf.Abs(ctx.ToLocal(rb.max).y - L.ceiling) < 0.03f && Mathf.Abs(f.box.bounds.max.y - rb.max.y) < 0.05f, "it meets the ceiling, and its box goes with it (" + ctx.ToLocal(rb.max).y.ToString("0.00") + " of " + L.ceiling.ToString("0.00") + ")");
            }
            yield return WayThrough(id, room);
            SidDecor.I.TestView(0); yield return Still();
            yield return Shot(id + "-" + room + "-" + RoomName.Replace(' ', '-'), 0.2f);
        }

        /// <summary>The way that stays free, while a floor piece is in hand: one path per room, no boxes over each other, and it says
        /// the same as the rules (a hand's width of rounding at its edge).</summary>
        IEnumerator WayThrough(string id, int room)
        {
            var ctx = Ctx; var r = Room; Hands(); Check(SidDecor.TestPath == null, "no path on the floor with empty hands");
            SidDecor.I.TestView(0); yield return Still(); SidDecor.TestHoldAt("furn_armchair", new Vector3(r.center.x, 0, r.center.y), 180); yield return null; yield return null;
            var path = SidDecor.TestPath; var areas = SidDecorKeepClear.Areas(ctx.layout); bool any = areas.Any(k => Mathf.Min(k.xMax, r.xMax) - Mathf.Max(k.xMin, r.xMin) > 0.2f && Mathf.Min(k.yMax, r.yMax) - Mathf.Max(k.yMin, r.yMin) > 0.2f);
            if (Check(path != null && path.Parts == (any ? 1 : 0), "with a floor piece in hand the way to keep free is one path (" + (path != null ? path.Parts : -1) + " of " + (any ? 1 : 0) + ")") && any)
            {
                int spots = 0, off = 0; string where = null;
                for (float x = r.xMin + 0.05f; x < r.xMax; x += 0.1f) for (float z = r.yMin + 0.05f; z < r.yMax; z += 0.1f)
                {
                    float rule = 9; foreach (var k in areas) { float dx = Mathf.Max(k.xMin - x, x - k.xMax), dz = Mathf.Max(k.yMin - z, z - k.yMax); rule = Mathf.Min(rule, dx > 0 && dz > 0 ? Mathf.Sqrt(dx * dx + dz * dz) : Mathf.Max(dx, dz)); }
                    var edge = path.Edge(new Vector2(x, z)); spots++; if (edge == null || rule < -0.06f && edge > 0.03f || rule > 0.2f && edge < -0.03f) { off++; where = x.ToString("0.0") + "," + z.ToString("0.0") + " rule " + rule.ToString("0.00") + " path " + edge; }
                }
                Check(off <= spots / 200, "the path lies where the rules say (" + off + " of " + spots + " spots differ" + (where != null ? ", " + where : "") + ")");
            }
            yield return Shot(id + "-path-" + room, 0.35f); Hands(); yield return null;
        }
        /// <summary>The doormat is a piece of furniture like any other: by the front door to begin with, chosen, turned, moved, coloured,
        /// put away and set out again, with no tab among the room's colours.</summary>
        IEnumerator Doormat(string id)
        {
            var ctx = Ctx; var ui = SidDecor.Ui; var d = SidDecor.I; var s = SidSave.State; Hands(); const string item = SidDoormat.Item;
            List<SidFurniture> Mats() => SidHome.Pieces.Where(f => f && f.home == ctx && f.item == item).ToList();
            bool door = SidDoormat.Spot(ctx.frame, out var spot);
            if (door && Mats().Count == 0 && s.Count(item) == 1 && ctx.items.All(p => p.item != item)) { SidDye.Take(item); SidDecor.TestPlace(item, spot, 0); yield return null; }     // (the design before put it away, and away it stays)
            var m = Mats().FirstOrDefault();
            if (!Check(door && Mats().Count == 1 && m.mount == "rug" && (m.lpos - spot).magnitude < 0.01f && ctx.items.Count(p => p.item == item) == 1, "the home has one doormat, inside its front door")) yield break;
            Check(ctx.frame.GetComponentsInChildren<MeshRenderer>().All(r => !SidDoormat.BuiltIn(r)), "and it is the only one drawn");
            var rv = SidRoomView.Of(ctx); if (rv) d.GoToRoom(rv.RoomAt(m.lpos)); ui.SetGroup("rugs"); yield return Still(); Check(ui.HomeIds.Contains(item) && !SidHomePaint.Names.Contains("Doormat"), "it is among the rugs in your home, and no part of the room's colours");
            bool found = false; for (int k = 0; k < 4 && !found; k++) { d.TestView(k); yield return Still(); yield return Point(new Vector3(spot.x, 0.02f, spot.z), 2); yield return new WaitForSecondsRealtime(0.2f); found = SidDecor.TestHover == m.uid; }
            if (!Check(found, "the cursor finds it")) yield break;
            yield return Click(); Check(SidDecor.Selected == m && ui.BubbleButton("Put away") && ui.BubbleButton("Colour") && ui.BubbleButton("Move") && ui.BubbleButton("Turn right"), "a click brings the buttons every piece has"); yield return Shot(id + "-doormat", 0.4f);
            float was = m.lyaw; ui.BubbleButton("Turn right").onClick.Invoke(); yield return null; Check(Mathf.Abs(Mathf.DeltaAngle(was, m.lyaw)) > 45, "it turns"); d.Undo(); yield return null; m = Mats().First();
            bool moved = false; for (int k = 0; k < 24 && !moved; k++) { var r = SidDecorPlacement.Rot(0, 0.8f + k / 8 * 0.5f, k * 45); moved = SidDecor.TestMove(m.uid, spot + new Vector3(r.x, 0, r.y), 0); }
            m = Mats().First(); Check(moved && (m.lpos - spot).magnitude > 0.4f, "it moves (" + SidDecor.LastTestError + ")");
            var blue = SidUI.Hex("#34557A"); d.PaintPiece(m, 0, blue); yield return null; Check(SidDye.Can(m) && SidDye.Get(m.placed.variant, 0) == blue && m.GetComponent<SidDyed>(), "it takes a colour as furniture does"); d.Select(m); ui.BubbleButton("Colour").onClick.Invoke(); yield return null; Check(ui.Colours && ui.Piece == m, "chosen from its Colour button"); yield return Shot(id + "-doormat-colours", 0.4f);
            d.PaintLook(SidHomePaint.Looks[2], -1); yield return null; Check(SidDye.Get(Mats().First().placed.variant, 0) == blue, "a ready-made look leaves it alone"); d.Undo(); yield return null; ui.SetGroup("rugs"); yield return null;
            m = Mats().First(); int bag = s.Count(item); d.Select(m); yield return null; ui.BubbleButton("Put away").onClick.Invoke(); yield return null; Check(Mats().Count == 0 && s.Count(item) == bag + 1 && ui.ShownIds.Contains(item), "put away: in the bag, ready to place"); yield return Shot(id + "-doormat-away", 0.3f);
            d.Undo(); yield return null; Check(Mats().Count == 1 && s.Count(item) == bag, "undo lays it out again"); SidDecor.TestStore(Mats().First().uid); yield return null;
            var kept = JsonUtility.FromJson<SidHouse>(JsonUtility.ToJson(Housing.Owned)); SidDoormat.Ensure(kept, ctx.frame, false); Check(kept.mat && kept.items.All(p => p.item != item) && SidDoormat.Spot(ctx.frame, out _) && ctx.frame.GetComponentsInChildren<MeshRenderer>().All(r => !SidDoormat.BuiltIn(r)), "and it stays away");
            string back = SidDecor.TestPlace(item, spot, 0); yield return null; Check(back != null && Mats().Count == 1 && s.Count(item) == bag && SidDye.Get(Mats().First().placed.variant, 0) == blue, "set out by the front door again, in the colour it had (" + SidDecor.LastTestError + ")"); yield return Shot(id + "-doormat-back", 0.4f);
            var moving = new SidHouse { mat = true, items = new List<SidPlaced> { new SidPlaced { uid = "m", item = item, local = true, lx = spot.x + 3, lz = spot.z + 2, lyaw = 90, mount = "rug" } } }; SidDoormat.Ensure(moving, ctx.frame, false); float off = new Vector2(moving.items[0].lx - spot.x - 3, moving.items[0].lz - spot.z - 2).magnitude; Check(moving.items.Count == 1 && off < 0.01f && moving.items[0].lyaw == 90, "it stays where you put it (" + off.ToString("0.000000") + " m off)");
            SidDoormat.Ensure(moving, ctx.frame, true); off = moving.items.Count == 1 ? new Vector2(moving.items[0].lx - spot.x, moving.items[0].lz - spot.z).magnitude : 99; Check(off < 0.01f && moving.items[0].lyaw == 0, "and goes to the front door of a new house (" + off.ToString("0.000000") + " m off)");
            // saves from while the mat was part of the house
            SidHouse Old(params SidPaint[] p) => new SidHouse { paints = p.ToList() }; var h1 = Old(new SidPaint { part = "mat", room = 0, color = blue }); SidDoormat.Ensure(h1, ctx.frame, false); Check(h1.paints.Count == 0 && h1.items.Count == 1 && SidDye.Get(h1.items[0].variant, 0) == blue, "a painted doormat of an older save keeps its colour");
            int n = s.Count(item); var h2 = Old(new SidPaint { part = "nomat" }); SidDoormat.Ensure(h2, ctx.frame, false); Check(h2.paints.Count == 0 && h2.items.Count == 0 && s.Count(item) == n + 1, "and one that was put away waits in the bag"); s.Add(item, -1);
            d.Deselect(); SidDecor.TestMouse = false; yield return null;
        }
        /// <summary>The outside: its button beside the rooms, daylight at the front of the house, every part found by the cursor and
        /// painted by a click, ready-made looks, undo, and back to the room.</summary>
        IEnumerator Front(string id, bool full)
        {
            Hands(); var ctx = Ctx; var d = SidDecor.I; var ui = SidDecor.Ui; int room = d.RoomNow; ui.SetGroup(SidDecorUI.All); yield return null; SidDecor.TestForgetUndo();
            float clock = SidSave.State.minutes; SidSave.State.minutes = 22 * 60 + 30; SidWeather.I.TestSetWeather(3, true); yield return new WaitForSecondsRealtime(0.3f);
            if (!Check(ui.OutsideButton && !SidDecor.Outside, "an Outside button stands beside the rooms")) yield break;
            var feet = SidPlayer.I.transform.position; ui.OutsideButton.onClick.Invoke(); yield return null; yield return null; yield return new WaitForSecondsRealtime(0.4f);
            var model = SidHouseFront.Model(ctx); var box = SidHouseFront.Box(model); var view = SidDecorUI.FreeView(out _); bool seen = true;
            for (int k = 0; k < 8; k++) { var sp = Cam.WorldToViewportPoint(model.TransformPoint(box.center + Vector3.Scale(box.extents, new Vector3((k & 1) == 0 ? -1 : 1, (k & 2) == 0 ? -1 : 1, (k & 4) == 0 ? -1 : 1)))); seen &= sp.z > 0 && sp.x > view.xMin - 0.01f && sp.x < view.xMax + 0.01f && sp.y > view.yMin - 0.01f && sp.y < view.yMax + 0.01f; }
            Check(SidDecor.Outside && seen && ui.Colours && ui.RoomShown == "Outside" && (SidPlayer.I.transform.position - feet).magnitude < 0.1f, "it shows the whole house from its street, above the drawer, while you stay indoors (" + ui.RoomShown + ")");
            Check(!SidWeather.I.InRoom && SidWeather.I.Night < 0.01f && SidWeather.I.DropsAlive == 0, "by daylight and dry, though it is a rainy night (" + SidWeather.I.Describe() + ")");
            yield return Shot(id + "-outside", 0.6f);
            Check(SidDecor.TestFront.TestInTheWay(Cam.transform.position) == 0, "no tree stands in front of the house (" + SidDecor.TestFront.TestHidden + " out of sight)");
            float whole = SidHouseFront.TestDoorWhole(ctx); Check(whole > 0.75f, "the front door is one piece, panels and edges and all but its hinges (" + whole.ToString("0.00") + ")");
            // every part, by the mouse
            int has = ui.PartsHere; var want = new List<int> { SidHomePaint.OutWall, SidHomePaint.OutRoof, SidHomePaint.OutTrim, SidHomePaint.OutDoor, SidHomePaint.OutStone };
            if (id != "primrose" && id != "rosehip") want.Add(SidHomePaint.OutShutter); if (id == "house2" || id == "house3") want.Add(SidHomePaint.OutGarage);
            Check(want.All(p => (has & (1 << p)) != 0) && (has & ((1 << SidHomePaint.Outside) - 1)) == 0 && Enumerable.Range(0, SidHomePaint.All).Count(p => (has & (1 << p)) != 0) == want.Count, "its parts: " + string.Join(", ", Enumerable.Range(0, SidHomePaint.All).Where(p => (has & (1 << p)) != 0).Select(p => SidHomePaint.Names[p])));
            var colour = SidUI.Hex("#8E5BB5"); int slot = SidHouseFront.Slot(ctx); var meshes = model.GetComponentsInChildren<MeshFilter>().Select(m => m.sharedMesh).ToArray();
            foreach (int p in want)
            {
                string name = SidHomePaint.Names[p]; var spot = Vector3.back;
                for (int turn = 0; turn < 3 && spot.z < 0; turn++) { if (turn > 0) { d.TurnView(turn == 1 ? 1 : -1); if (turn == 2) d.TurnView(-1); yield return Still(); } spot = SidHouseFront.TestSpot(ctx, Cam, view, p); }
                if (!Check(spot.z > 0, "the " + name + " can be seen and clicked")) continue;
                var before = Enumerable.Range(0, SidHomePaint.All).Select(q => SidHouseFront.TestDrawn(model, id, q)).ToArray();
                SidDecor.TestMouse = true; spot.z = 0; SidDecor.TestMousePos = spot; yield return new WaitForSecondsRealtime(0.12f); yield return null;
                Check(SidDecor.TestFrontPart == p && Off(SidHouseFront.TestDrawn(model, id, p), before[p]) < 0.001f, "pointing at the " + name + " names it and changes nothing");
                yield return Click(); Check(ui.PartShown == p, "a click on it brings its colours");
                SidHomePaint.Preview(ctx, p, slot, Color.green); bool tried = Off(SidHouseFront.TestDrawn(model, id, p), before[p]) > 0.1f; d.StopTrying(); Check(tried && Off(SidHouseFront.TestDrawn(model, id, p), before[p]) < 0.001f, "a colour being mixed shows, and goes when it isn't kept");
                d.PaintPart(p, slot, colour); yield return null; var now = SidHouseFront.TestDrawn(model, id, p); bool rest = Enumerable.Range(0, SidHomePaint.All).All(q => q == p || Off(SidHouseFront.TestDrawn(model, id, q), before[q]) < 0.001f);
                Check(Off(now, colour) < 0.12f && rest, "the " + name + " take" + (name.EndsWith("s") ? "" : "s") + " a colour, and nothing else does (" + ColorUtility.ToHtmlStringRGB(now) + ")");
                if (full) yield return Shot(id + "-outside-" + name.Replace(' ', '-'), 0.25f);
                d.Undo(); yield return null; Check(SidDecor.Outside && Off(SidHouseFront.TestDrawn(model, id, p), before[p]) < 0.001f, "undo takes it off again");
            }
            SidDecor.TestMouse = false; ui.ShowPart(-1); d.TurnView(0); yield return null;
            foreach (var look in SidHouseFront.Looks)
            {
                if (look.name == "Original") continue; d.PaintFront(look); yield return null;
                Check(want.All(p => SidHomePaint.Get(ctx, p, slot) == look[p]), "the look " + look.name); if (full || look.name == "Seaside" || look.name == "Red barn" || look.name == "Modern") yield return Shot(id + "-outside-look-" + look.name.Replace(' ', '-'), 0.35f);
            }
            Check(model.GetComponentsInChildren<MeshFilter>().Select(m => m.sharedMesh).SequenceEqual(meshes), "the shared model itself is untouched"); Check(SidHomePaint.Valid(Housing.Owned.paints, c => true) && Housing.Owned.paints.Count <= SidHomePaint.MaxPaints, "an online host accepts it");
            for (int side = -1; side <= 1; side += 2) { for (int k = 0; k < 5; k++) d.TurnView(side); yield return Still(); Check(SidDecor.TestFront.TestInTheWay(Cam.transform.position) == 0, "nor from the side"); yield return Shot(id + "-outside-side" + (side < 0 ? "-left" : "-right"), 0.2f); }
            d.ToggleAbove(); yield return Still(); yield return Shot(id + "-outside-above", 0.2f); d.ToggleAbove();
            // back in, and an undo from in there shows what it takes back
            d.GoToRoom(room); yield return null; yield return null; yield return new WaitForSecondsRealtime(0.3f); Check(!FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None).Any(r => r.forceRenderingOff && SidFoliage.IsPlantRenderer(r) && r.transform.position.y > -20), "the trees are back in the street"); Check(!SidDecor.Outside && d.RoomNow == room && ui.RoomShown != "Outside" && !ui.Colours && SidWeather.I.InRoom, "the room's button leads back in, to My items (" + ui.RoomShown + ")");
            d.PaintPart(SidHomePaint.Wall, room, colour); d.Undo(); yield return null; Check(!SidDecor.Outside, "undo of something in the room stays in the room"); d.Undo(); yield return null; Check(SidDecor.Outside, "undo of something outside shows the outside");
            d.PaintFront(SidHouseFront.Looks[1]); ui.SetGroup("seating"); SidDecorUI u = ui; yield return null; d.GoInside(); yield return Still(); Check(!SidDecor.Outside && Cam.transform.position.y < -20, "and back in the room");
            SidSave.State.minutes = clock; SidWeather.I.TestSetWeather(1, true); yield return null;
        }
        /// <summary>The colours are there when you step out, and every design remembers its own.</summary>
        IEnumerator FrontKept(string id, bool full)
        {
            var look = SidHouseFront.Looks[1]; Housing.TestExit(); yield return Until(() => Playing && !Housing.InsideHouse, 10); yield return new WaitForSecondsRealtime(0.8f);
            Check(Off(SidHouseFront.TestDrawn(Housing.Mine.model, id, SidHomePaint.OutWall), look[SidHomePaint.OutWall]) < 0.05f, "the house on the street has its new colours"); yield return Shot(id + "-street", 0.3f); if (!full) yield break;
            string lot = Housing.Mine.plot.id, other = id == "sagebrook" ? "primrose" : "sagebrook"; var kept = JsonUtility.FromJson<SidHouse>(JsonUtility.ToJson(Housing.Owned)); Check(kept.paints.Any(p => p.part == "out_wall"), "the colours are saved with the house");
            var h = Housing.TestModel(lot, other); yield return new WaitForSecondsRealtime(0.8f); if (h == null) { Info("no " + other + " on this lot"); yield break; }
            Check(SidHouseFront.TestDrawn(h.model, other, SidHomePaint.OutWall) != Color.clear && h.model.GetComponentsInChildren<MeshRenderer>().All(r => !r.additionalVertexStreams), "another design stands in its own colours");
            h = Housing.TestModel(lot, id); yield return new WaitForSecondsRealtime(0.8f); Check(Off(SidHouseFront.TestDrawn(h.model, id, SidHomePaint.OutWall), look[SidHomePaint.OutWall]) < 0.05f, "and this one comes back in the colours you gave it");
        }
        /// <summary>The wardrobe can go in the bag and stays there; the bed and the TV stay in the home; pieces stay where you put them.</summary>
        IEnumerator Wardrobe(string lot, string type)
        {
            SidHousing.House h = Housing.Mine; var s = SidSave.State; string Role(SidPlaced p) => SidHomeEssentials.Role(p.item); bool Has(string role) => Housing.Owned.items.Any(p => Role(p) == role);
            var pieces = SidHome.Pieces.Where(f => f && f.home == h.ctx).ToList(); SidFurniture Of(string role) => pieces.First(f => SidHomeEssentials.Role(f.item) == role);
            SidHouse Without(string role) { var c = JsonUtility.FromJson<SidHouse>(JsonUtility.ToJson(Housing.Owned)); c.items.RemoveAll(p => Role(p) == role); return c; }
            Check(SidHouseSecurity.ValidateDecor(h.ctx, Without(null), Without("wardrobe")) == null, "an online host accepts a home without a wardrobe"); Check(SidHouseSecurity.ValidateDecor(h.ctx, Without(null), Without("bed")) != null, "but not one without a bed");
            pieces = SidHome.Pieces.Where(f => f && f.home == h.ctx).ToList();
            var w = Of("wardrobe"); string item = w.item; int bag = s.Count(item); Check(!SidHome.CanPutAway(Of("bed"), out _) && !SidHome.CanPutAway(Of("tv"), out _), "the bed and the TV stay");
            Check(SidDecor.TestStore(w.uid) && !Has("wardrobe") && s.Count(item) == bag + 1, "the wardrobe goes in the bag (" + SidDecor.LastTestError + ")");
            var tv = Housing.Owned.items.First(p => Role(p) == "tv"); var L = h.ctx.layout; int bedroom = SidHomeEssentials.RoomFor(L, "bed"); tv.lx = L.rooms[bedroom].center.x; tv.lz = L.rooms[bedroom].center.y;
            if (Housing.InsideHouse) { Housing.TestExit(); yield return Until(() => Playing && !Housing.InsideHouse, 10); }
            h = Housing.TestModel(lot, type); yield return new WaitForSecondsRealtime(0.6f);
            Check(h != null && !Has("wardrobe") && s.Count(item) == bag + 1, "the house stands again without it"); Check(SidHomeEssentials.CentreInRoom(h.ctx.layout, bedroom, Housing.Owned.items.First(p => Role(p) == "tv")), "and a TV you moved to the bedroom is still there");
            int All() => s.inventory.Where(x => x != null && SidHomeEssentials.Role(x.id) == "wardrobe").Sum(x => x.count);      // (it may bring another wardrobe that waits in the bag)
            int had = All(); Housing.Owned.furnished = false; h = Housing.TestModel(lot, type); yield return new WaitForSecondsRealtime(0.6f);
            Check(Has("wardrobe") && All() == had - 1, "a house from before gets its wardrobe out of the bag once (" + had + " to " + All() + ")"); Check(SidHomeEssentials.CentreInRoom(h.ctx.layout, SidHomeEssentials.LivingRoom(h.ctx.layout), Housing.Owned.items.First(p => Role(p) == "tv")), "and its TV in the living room");
        }

        /// <summary>Every piece with a top holds a small thing on each of its levels, and the thing stands on the board.</summary>
        IEnumerator Tops(HashSet<string> keep)
        {
            SidDecor.I.GoToRoom(0); yield return Still();
            int hosts = 0, levels = 0, held = 0; var none = new List<string>();
            var small = new[] { "furn_lantern", "furn_vase_flowers", "dept_kit_dutch_oven", "dept_sew_pink_arch_lamp", "dept_kit_knife_block", "dept_sew_steam_iron" }
                .Concat(SidCatalog.Items.Values.Where(i => i.furniture && (i.mount == "surface" || i.mount == "any")).Select(i => i.id)).Distinct().ToArray();
            foreach (var it in SidCatalog.Items.Values.Where(i => i.furniture && SidDecorPlacement.Holds(i) && !SidGardenRules.GardenOnly(i)).ToList())
            {
                SidFurniture host = null;
                if (it.mount == "wall")
                {
                    string uid = null;
                    foreach (var w in Ctx.layout.walls.OrderByDescending(w => w.Length))
                    {
                        for (float s = 0.2f; s < 0.85f && uid == null; s += 0.1f)
                        {
                            var p = Vector2.Lerp(w.a, w.b, s) + w.inward * 0.1f; var at = new Vector3(p.x, it.wallY, p.y);
                            if (SidDecor.IsValidAt(it.id, at, 0) == null) { Give(it.id); uid = SidDecor.TestPlace(it.id, at, 0); }
                        }
                        if (uid != null) break;
                    }
                    host = At(uid);
                }
                else if (it.mount == "surface" || it.mount == "any") { Give(it.id); var carrier = At(OnFloor("furn_dining_table")); if (carrier) host = At(OnTop(it.id, carrier, 0.76f, out _)); }
                else host = At(OnFloor(it.id));
                if (!host) { none.Add(it.id + " (no place for it)"); Clear(keep); continue; }
                hosts++; Physics.SyncTransforms();
                foreach (var t in SidDecorPlacement.TopsOf(it))
                {
                    levels++; string got = null, why = null;
                    foreach (var s in small) { if (s == it.id) continue; got = OnTop(s, host, t.y, out why); if (got != null) break; }
                    if (got != null) held++; else none.Add(it.id + " at " + t.y.ToString("0.00") + " (" + why + ")");
                }
                Clear(keep);
                yield return null;
            }
            Check(none.Count == 0, held + " of " + levels + " tops on " + hosts + " pieces hold something small" + (none.Count > 0 ? "; not: " + string.Join(", ", none) : ""));
        }

        /// <summary>Things on things: carried along, put away together, checked where they go; a chair under a table; a dresser and
        /// the picture over it; a sofa that turns its back to the wall; the shelf inside a TV stand, by the mouse.</summary>
        IEnumerator Together(string id, HashSet<string> keep)
        {
            Hands(); SidDecor.I.GoToRoom(0); SidDecor.I.TestView(0); yield return Still(); var ctx = Ctx;
            var table = At(OnFloor("furn_dining_table"));
            if (Check(table, "a dining table in the living room"))
            {
                var oven = At(OnTop("dept_kit_chibi_microwave", table, 0.76f, out var w1)); string w2 = null;
                var plant = oven ? At(OnTop("furn_vase_flowers", oven, 0.325f, out w2)) : null;
                Check(oven && plant, "a microwave on the table and flowers on the microwave (" + (w1 ?? w2) + ")");
                if (oven && plant)
                {
                    var before = plant.lpos - table.lpos; bool moved = false;
                    foreach (var d in new[] { new Vector3(0.3f, 0, 0), new Vector3(-0.3f, 0, 0), new Vector3(0, 0, 0.3f), new Vector3(0, 0, -0.3f) }) if (SidDecor.TestMove(table.uid, table.lpos + d, table.lyaw)) { moved = true; break; }
                    Check(moved && (plant.lpos - table.lpos - before).magnitude < 0.001f && (plant.transform.position - ctx.ToWorld(plant.lpos)).magnitude < 0.001f, "moving the table carries both (" + SidDecor.LastTestError + ")");
                    int bag = SidSave.State.Count("furn_vase_flowers"), n = ctx.items.Count;
                    // by hand: picked up and put away
                    yield return Point(table.lpos + new Vector3(0, 0.74f, 0) + Quaternion.Euler(0, table.lyaw, 0) * new Vector3(-0.6f, 0, 0.3f));
                    for (int k = 0; k < 14 && SidDecor.TestHover != table.uid; k++) yield return Point(table.lpos + Quaternion.Euler(0, table.lyaw, 0) * new Vector3(-0.7f + 0.1f * k, 0.74f, 0.3f));
                    yield return Click();                       // (chosen: its buttons show)
                    Check(!SidDecor.Held && SidDecor.Selected == table && SidDecor.Ui.Bubble.gameObject.activeSelf, "a click on the table chooses it and shows its buttons");
                    SidDecor.Ui.BubbleButton("Move")?.onClick.Invoke(); yield return null;
                    Check(SidDecor.Held == table, "Move puts it in the hand");
                    if (SidDecor.Held != table) { Hands(); SidDecor.TestPickAt(table.uid, table.lpos, table.lyaw); }
                    SidDecor.I.PutAwayHeld(); yield return null;
                    Check(ctx.items.Count == n - 3 && SidSave.State.Count("furn_vase_flowers") == bag + 1, "putting the table away takes both along to the bag (" + (n - ctx.items.Count) + " pieces)");
                }
            }
            Hands(); Clear(keep);
            // a chair slides under the table: its seat under the top
            table = At(OnFloor("furn_dining_table", 0, 90)); var chair = SidHome.ModelBounds("furn_chair");
            if (table)
            {
                string best = null; float tuck = 0;
                foreach (var side in new[] { 1f, -1f }) foreach (float along in new[] { 0f, 0.3f, -0.3f })
                    for (float into = 0.35f; into >= 0 && best == null; into -= 0.05f)
                    {
                        var d = SidDecorPlacement.Rot(along, side * (table.bounds.size.z / 2 + chair.size.z / 2 - into), table.lyaw); var at = table.lpos + new Vector3(d.x, 0, d.y);
                        if (SidDecor.IsValidAt("furn_chair", at, table.lyaw + (side > 0 ? 180 : 0)) != null) continue;
                        Give("furn_chair"); best = SidDecor.TestPlace("furn_chair", at, table.lyaw + (side > 0 ? 180 : 0)); tuck = into;
                    }
                Check(best != null && tuck >= 0.1f, "a chair slides under a table (" + tuck.ToString("0.00") + " m)");
                yield return Shot("chair-under-table", 0.3f);
            }
            Clear(keep);
            // furniture by the wall, from the tray with the mouse
            int inRoom = 0; int RoomOf(SidWallSeg w) => ctx.layout.rooms.FindIndex(q => q.Contains((w.a + w.b) / 2 + w.inward * 0.3f));
            var wall = ctx.layout.walls.Where(w => RoomOf(w) >= 0 && (w.openings == null || w.openings.Count == 0)).OrderByDescending(w => w.Length).FirstOrDefault();
            if (Check(wall.Length > 1.5f, "a wall without doors or windows to furnish"))
            {
                inRoom = RoomOf(wall); if (SidRoomView.Of(ctx)) SidDecor.I.GoToRoom(inRoom);
                SidDecor.I.TestView(Mathf.RoundToInt(Mathf.Repeat(SidDecorPlacement.YawOf(-wall.inward), 360) / 90) % 4); yield return Still();
                foreach (var pid in new[] { "furn_dresser", "dept_liv_console_table" })
                {
                    Give(pid); SidDecor.TestChoose(pid); yield return null; bool set = false; string why = null; SidFurniture f = null;
                    foreach (float part in new[] { 0.5f, 0.35f, 0.65f, 0.2f, 0.8f })
                    {
                        var p = Vector2.Lerp(wall.a, wall.b, part) + wall.inward * 0.35f;
                        yield return Point(new Vector3(p.x, 0, p.y)); f = SidDecor.Held;
                        if (!SidDecor.TestFits(out why, out _)) continue;
                        yield return Click(); set = !SidDecor.Held; break;
                    }
                    Hands();
                    if (!Check(set && f, pid + " goes against that wall with the mouse (" + why + ")")) continue;
                    float back = Vector2.Dot(new Vector2(f.lpos.x, f.lpos.z) - wall.a, wall.inward) + f.bounds.min.z;
                    Check(Mathf.Abs(Mathf.DeltaAngle(f.lyaw, SidDecorPlacement.YawOf(wall.inward))) < 1 && back > 0 && back < 0.03f, pid + " turns its back to the wall and stands flush (" + back.ToString("0.000") + ")");
                    // the picture over it finds its middle
                    Give("furn_wall_art"); SidDecor.TestChoose("furn_wall_art"); yield return null;
                    var m = SidDecorPlacement.Rot(f.bounds.center.x, f.bounds.center.z, f.lyaw); var u = SidDecorPlacement.Dir(wall);
                    float over = Vector2.Dot(new Vector2(f.lpos.x + m.x, f.lpos.z + m.y) - wall.a, u); var face = wall.a + u * (over + 0.06f);
                    yield return Point(new Vector3(face.x, 2.0f, face.y)); var art = SidDecor.Held;
                    bool fits = SidDecor.TestFits(out var artWhy, out _); yield return Shot("picture-over-" + pid, 0.2f);
                    if (fits) yield return Click();
                    float artAt = art ? Vector2.Dot(new Vector2(art.lpos.x, art.lpos.z) - wall.a, u) : -1;
                    Check(fits && !SidDecor.Held && Mathf.Abs(artAt - over) < 0.011f, "a picture over the " + pid + " hangs over its middle (" + artAt.ToString("0.00") + " / " + over.ToString("0.00") + ", " + (artWhy ?? "fits") + ")");
                    if (art && !SidDecor.Held)
                    {
                        // picking it up doesn't move it; a click puts it straight back
                        var was = art.lpos; yield return Point(new Vector3(art.lpos.x, art.lpos.y + art.bounds.center.y + 0.1f, art.lpos.z) + new Vector3(u.x, 0, u.y) * 0.15f); yield return Click();
                        bool picked = SidDecor.Held == art; yield return null; yield return null; yield return Click();
                        Check(picked && !SidDecor.Held && (art.lpos - was).magnitude < 0.001f, "picking the picture up and clicking again leaves it exactly where it was");
                        yield return Point(new Vector3(was.x, was.y + art.bounds.center.y, was.z)); yield return Click();
                        yield return Point(new Vector3(was.x, was.y + art.bounds.center.y + 0.25f, was.z) + new Vector3(u.x, 0, u.y) * 0.4f); yield return Click();
                        Check(!SidDecor.Held && Mathf.Abs(art.lpos.y - was.y) < 0.4f && (art.lpos - was).magnitude > 0.15f, "dragged up and along, it hangs there (" + F(art.lpos - was) + ")");
                    }
                    Hands(); Clear(keep);
                }
            }
            if (SidRoomView.Of(ctx)) SidDecor.I.GoToRoom(0);
            // the TV stand's shelf and the dresser's top, pointed at
            var stand = At(OnFloor("dept_liv_walnut_tv_stand", 180)); 
            if (stand)
            {
                SidDecor.I.TestView(0); yield return Still();
                Give("furn_lantern"); SidDecor.TestChoose("furn_lantern"); yield return null; yield return Shot("tops-glow", 0.4f);
                yield return Point(stand.lpos + new Vector3(0, 0.6f, 0)); var it = SidDecor.Held; bool f1 = SidDecor.TestFits(out var why1, out var pose);
                Check(f1 && pose.host == stand && Mathf.Abs(pose.pos.y - 0.6f) < 0.02f, "a lantern pointed at the TV stand's top goes there (" + (why1 ?? F(pose.pos)) + ")");
                yield return Point(stand.lpos + new Vector3(0, 0.2f, -stand.bounds.max.z)); f1 = SidDecor.TestFits(out why1, out pose);
                Check(pose.host == stand, "pointed at its front, it goes on the stand (" + (why1 ?? F(pose.pos)) + ")");
            }
            Hands();
        }

        IEnumerator UndoIt(HashSet<string> keep)
        {
            var ctx = Ctx; var d = SidDecor.I; int n = ctx.items.Count, bag;
            Give("furn_dining_table"); bag = SidSave.State.Count("furn_dining_table");
            var spot = OnFloor("furn_dining_table"); if (spot == null) yield break; var at = At(spot).lpos; float yaw = At(spot).lyaw; SidDecor.TestStore(spot);
            SidDecor.TestForgetUndo(); d.Undo(); yield return null;      // (what these checks did without a hand is not in the undo list)
            Check(ctx.items.Count == n, "undo with nothing to undo changes nothing");
            SidDecor.TestHoldAt("furn_dining_table", at, yaw); yield return null; yield return null; SidDecor.TestCommit(); yield return null;
            var f = SidHome.Pieces.FirstOrDefault(x => x && x.home == ctx && x.item == "furn_dining_table");
            Check(f && SidSave.State.Count("furn_dining_table") == bag - 1, "a table set down");
            var wall0 = ctx.getWallTint(); d.Paint(SidHome.WallPaints[3], true); yield return null;
            if (f) { Hands(); SidDecor.TestPickAt(f.uid, f.lpos, f.lyaw); d.PutAwayHeld(); yield return null; }
            Check(ctx.items.Count == n && SidSave.State.Count("furn_dining_table") == bag, "painted, then the table put away");
            d.Undo(); yield return null;
            f = SidHome.Pieces.FirstOrDefault(x => x && x.home == ctx && x.item == "furn_dining_table");
            Check(f && (f.lpos - at).magnitude < 0.001f && SidSave.State.Count("furn_dining_table") == bag - 1, "undo brings the table back to its place, out of the bag");
            d.Undo(); yield return null; Check(ctx.getWallTint() == wall0, "undo takes the paint off");
            d.Undo(); yield return null; Check(ctx.items.Count == n && SidSave.State.Count("furn_dining_table") == bag && !d.CanUndo, "undo puts the table back in the bag");
            SidDecor.TestNoAim = false;
        }

        /// <summary>A piece picked up in one room and set down in another.</summary>
        IEnumerator Carry(HashSet<string> keep)
        {
            var ctx = Ctx; if (ctx.layout.rooms.Count < 2 || !SidRoomView.Of(ctx)) yield break;
            Hands(); SidDecor.I.GoToRoom(0); yield return Still();
            var t = At(OnFloor("dept_liv_round_side_table")); if (!t) yield break;
            var lamp = At(OnTop("furn_lantern", t, 0.6f, out _));
            SidDecor.TestMouse = true; SidDecor.TestPickAt(t.uid, t.lpos, t.lyaw); SidDecor.TestNoAim = false; yield return null;
            SidDecor.I.GoToRoom(1); yield return null; yield return Still();
            var r = Room; bool set = false; string why = null;
            for (int k = 0; k < 12 && !set; k++)
            {
                float a = k * Mathf.PI / 6; var p = r.center + new Vector2(Mathf.Cos(a) * r.width, Mathf.Sin(a) * r.height) * 0.28f;
                yield return Point(new Vector3(p.x, 0, p.y)); if (!SidDecor.TestFits(out why, out _)) continue;
                yield return Click(); set = !SidDecor.Held;
            }
            var v = SidRoomView.Of(ctx);
            Check(set && v.RoomAt(t.lpos) == 1 && lamp && SidDecorPlacement.HostOf(lamp) == t && t.GetComponentsInChildren<Renderer>().All(x => !x.forceRenderingOff && x.enabled) && lamp.GetComponentsInChildren<Renderer>().All(x => !x.forceRenderingOff && x.enabled),
                "a table with its lantern is carried to another room and shows there (" + why + ")");
            yield return Shot("carried-to-another-room", 0.3f);
            Hands();
        }

        /// <summary>Walls and floors take the colours of the swatches in every house model.</summary>
        IEnumerator PaintIt(string id)
        {
            Hands(); if (SidRoomView.Of(Ctx)) { SidDecor.I.GoToRoom(0); } SidDecor.I.TestView(0); yield return Still();
            SidDecor.Ui.SetGroup("paint"); yield return null;
            yield return Shot(id + "-paint-original", 0.2f);
            int walls = 0, floors = 0, unread = 0;
            SidDecor.I.Paint(SidHome.WallPaints[3], true); SidDecor.I.Paint(SidHome.FloorPaints[2], false); yield return null;
            var block = new MaterialPropertyBlock();
            foreach (Transform c in Ctx.frame)
            {
                var mr = c.GetComponent<MeshRenderer>(); if (!mr || !mr.sharedMaterial) continue; string m = mr.sharedMaterial.name;
                bool wall = m.StartsWith("M_InteriorHouse"), floor = m.StartsWith("M_FloorHouse"); if (!wall && !floor) continue;
                mr.GetPropertyBlock(block, 0); var want = wall ? SidHome.WallPaints[3] : SidHome.FloorPaints[2];
                if (block.GetFloat("_Paint") < 0.99f || (block.GetColor("_Color") - want).maxColorComponent > 0.01f) { Check(false, mr.name + " takes the paint"); continue; }
                if (wall) walls++; else { floors++; if (block.GetFloat("_PaintLum") < 0.02f) unread++; }
            }
            Check(walls >= 4 && floors >= 1 && unread == 0, walls + " wall parts and " + floors + " floor parts take the colours" + (unread > 0 ? ", " + unread + " floors unreadable" : ""));
            // what the screen shows on the back wall: blue, whatever the plaster underneath is
            yield return new WaitForEndOfFrame();
            yield return Shot(id + "-paint-blue-walnut", 0.2f);
            SidDecor.I.Paint(SidHome.WallPaints[9], true); SidDecor.I.Paint(SidHome.FloorPaints[4], false); yield return Shot(id + "-paint-sage-maple", 0.2f);
            SidDecor.I.Paint(SidHome.WallPaints[13], true); SidDecor.I.Paint(SidHome.FloorPaints[8], false); yield return Shot(id + "-paint-teal-white", 0.2f);
            SidDecor.I.Paint(Color.white, true); SidDecor.I.Paint(Color.white, false); yield return null;
            Check(Ctx.frame.GetComponentsInChildren<MeshRenderer>(true).Where(r => r.transform.parent == Ctx.frame && r.sharedMaterial && r.sharedMaterial.name.StartsWith("M_InteriorHouse")).All(r => { r.GetPropertyBlock(block, 0); return block.GetFloat("_Paint") < 0.01f; }), "Original gives the house's own colours back");
        }

        /// <summary>Every part of the room takes a colour (and shows it), in this room or the whole house; looks; undo; a colour being
        /// mixed shows and goes again; pointing changes nothing; furniture moves there as anywhere; furniture takes colours, keeps them in the bag, and gives them back.</summary>
        IEnumerator Colours(string id)
        {
            var ctx = Ctx; var d = SidDecor.I; var ui = SidDecor.Ui; Hands(); SidDecor.TestForgetUndo(); int room = d.RoomNow;
            ui.ShowPart(-1); yield return null; yield return Shot(id + "-colours-looks", 0.3f);
            var had = new List<string>(); var colour = SidUI.Hex("#8E5BB5");
            for (int p = 0; p < SidHomePaint.Count; p++)
            {
                if ((ui.PartsHere & (1 << p)) == 0) continue; had.Add(SidHomePaint.Ids[p]);
                ui.ShowPart(p); yield return null; Check(ui.PartShown == p, "the Colours page shows " + SidHomePaint.Names[p]);
                if (p == SidHomePaint.Wall || p == SidHomePaint.Floor) { d.PaintPart(p, room, colour); Check(SidHomePaint.Get(ctx, p, room) == colour, SidHomePaint.Names[p] + " take a colour in this room"); d.Undo(); Check(SidHomePaint.Get(ctx, p, room) == Color.white, "undo takes it off again"); continue; }
                var was = SidHomePaint.TestDrawn(ctx, p, room); SidHomePaint.Preview(ctx, p, room, colour); var tried = SidHomePaint.TestDrawn(ctx, p, room); d.StopTrying();
                Check(Off(tried, was) > 0.1f && Off(SidHomePaint.TestDrawn(ctx, p, room), was) < 0.001f, SidHomePaint.Names[p] + ": a colour being mixed shows, and goes when it isn't kept");
                d.PaintPart(p, room, colour); yield return null; var now = SidHomePaint.TestDrawn(ctx, p, room);
                Check(Off(now, was) > 0.1f && now.b > now.g && now.r > now.g, SidHomePaint.Names[p] + " take a colour (" + ColorUtility.ToHtmlStringRGB(was) + " -> " + ColorUtility.ToHtmlStringRGB(now) + ")");
                d.Undo(); yield return null; Check(Off(SidHomePaint.TestDrawn(ctx, p, room), was) < 0.001f, "undo takes it off again");
            }
            Info("parts to paint here: " + string.Join(", ", had)); Check(had.Contains("wall") && had.Contains("trim") && had.Contains("floor"), "walls, trim and floor can be painted");
            // what the cursor points at is what would be painted
            foreach (var look in new[] { 3, 1, 8 })
            {
                ui.ShowPart(-1); d.PaintLook(SidHomePaint.Looks[look], room); yield return null; yield return Shot(id + "-look-" + SidHomePaint.Looks[look].name, 0.3f);
            }
            if (ctx.layout.rooms.Count > 1 && room >= 0)
            {
                int other = room == 0 ? 1 : 0;
                Check(SidHomePaint.Get(ctx, SidHomePaint.Wall, other) == Color.white, "a look for this room leaves the others alone");
                d.PaintPart(SidHomePaint.Wall, -1, colour); Check(SidHomePaint.Get(ctx, SidHomePaint.Wall, other) == colour && SidHomePaint.Get(ctx, SidHomePaint.Wall, room) == colour, "Whole house paints every room"); d.Undo();
            }
            var json = JsonUtility.ToJson(new SidHouse { paints = SidHomePaint.Copy(ctx.getPaints()) }); var back = JsonUtility.FromJson<SidHouse>(json);
            Check(back.paints.Count == ctx.getPaints().Count && back.paints.Count > 0 && SidHomePaint.Valid(back.paints, c => true), "the colours are saved with the house (" + back.paints.Count + ")");
            d.PaintLook(SidHomePaint.Looks[0], -1); yield return null; Check(!ctx.getPaints().Any(p => !p.part.StartsWith("out_")) && ctx.getWallTint() == Color.white && ctx.getFloorTint() == Color.white, "Original, for the whole house, brings everything back");
            ui.ShowPart(SidHomePaint.Wall); yield return Shot(id + "-colours-walls", 0.3f);
            // the mouse on the lower wall, a curtain, the trim
            SidDecor.TestMouse = true; var found = new HashSet<int>(); var cam = SidCamera.I.cam;
            for (int k = 0; k < 160 && found.Count < 5; k++) { SidDecor.TestMousePos = new Vector3(Screen.width * (0.2f + 0.6f * (k % 20) / 19f), Screen.height * (0.4f + 0.45f * (k / 20) / 7f)); int hit = SidHomePaint.Pick(ctx, cam.ScreenPointToRay(SidDecor.TestMousePos), out _, out _); if (hit >= 0) found.Add(hit); }
            Check(found.Count >= 3, "the cursor finds the parts of the room: " + string.Join(", ", found.Select(f => SidHomePaint.Ids[f])));
            yield return new WaitForSecondsRealtime(0.1f); yield return Shot(id + "-colours-pointing", 0.2f); SidDecor.TestMouse = false;
            yield return OnlyByClick(id); yield return MoveOnColours(id); yield return StarCoins();
            // furniture
            var sofa = At(OnFloor("furn_sofa")) ?? At(OnFloor("dept_liv_orange_sofa")) ?? At(OnFloor("furn_armchair"));
            if (!Check(sofa, "something to sit on, to colour")) yield break;
            ui.ShowPiece(sofa); yield return null; Check(SidDye.Can(sofa) && ui.PartShown == -2, "a piece of furniture on the Colours page");
            yield return Shot(id + "-colours-furniture", 0.3f);
            var teal = SidUI.Hex("#2E9C93"); d.PaintPiece(sofa, 0, teal); yield return null; var worn = sofa.GetComponent<SidDyed>();
            Check(worn && SidDye.Get(sofa.placed.variant, 0) == teal && sofa.GetComponentsInChildren<Renderer>().Any(r => r.sharedMaterials.Any(m => m && m.HasProperty("_DyeTo1") && m.GetVector("_DyeTo1").w > 0.5f)), "it takes the colour (" + sofa.placed.variant + ")");
            yield return Shot(id + "-sofa-teal", 0.3f); string item = sofa.item, wore = sofa.placed.variant;
            SidDecor.TestStore(sofa.uid); yield return null; SidDecor.TestChoose(item); yield return null;
            Check(SidDecor.Held && SidDecor.Held.placed.variant == wore, "put away and taken out again, it still has its colour"); if (SidDecor.Held) { yield return Shot(id + "-sofa-in-hand", 0.3f); SidDecor.I.CancelHeld(); }
            var l = SidSave.State.dyedBag; Check(l.Count(x => x.StartsWith(item + "=")) == 1, "and back in the bag, too"); l.Clear();
            ui.SetGroup(SidDecorUI.All); yield return null;
        }
        /// <summary>Everything the home is drawn in now: the walls' and floors' colours, the layers over the trim, the furniture's dyes.</summary>
        string Drawn()
        {
            var ctx = Ctx; var block = new MaterialPropertyBlock(); int h = 17, n = 0;
            foreach (var r in ctx.frame.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (r.transform.parent != ctx.frame) continue; n++;
                r.GetPropertyBlock(block, 0); h = unchecked((h * 31 + block.GetColor("_Color").GetHashCode()) * 31 + block.GetFloat("_Paint").GetHashCode());
                if (r.additionalVertexStreams) foreach (var c in r.additionalVertexStreams.colors) h = unchecked(h * 31 + c.GetHashCode());
            }
            foreach (var f in SidHome.Pieces) if (f && f.home == ctx) foreach (var r in f.GetComponentsInChildren<Renderer>()) foreach (var m in r.sharedMaterials) if (m && m.HasProperty("_DyeTo1")) h = unchecked(h * 31 + m.GetVector("_DyeTo1").GetHashCode());
            return n + ":" + h;
        }
        /// <summary>The cursor over the whole room, every paint and every look: no colour changes until one is clicked.</summary>
        IEnumerator OnlyByClick(string id)
        {
            var ui = SidDecor.Ui; var ctx = Ctx; int room = SidDecor.I.RoomNow; ui.ShowPart(SidHomePaint.Wall); yield return null;
            string was = Drawn(); int moved = 0; SidDecor.TestMouse = true;
            for (int k = 0; k < 60; k++)
            {
                SidDecor.TestMousePos = new Vector3(Screen.width * (0.15f + 0.7f * (k % 12) / 11f), Screen.height * (0.36f + 0.46f * (k / 12) / 4f)); yield return new WaitForSecondsRealtime(0.045f); yield return null;
                if (Drawn() != was) moved++;
            }
            Check(moved == 0, "the cursor over the room changes no colour (" + moved + " of 60 places did)"); SidDecor.TestMouse = false;
            int over = 0, all = 0; var e = new UnityEngine.EventSystems.PointerEventData(UnityEngine.EventSystems.EventSystem.current);
            foreach (int page in new[] { SidHomePaint.Wall, -1 })
            {
                ui.ShowPart(page); yield return null;
                foreach (var hit in SidUI.RootRT.GetComponentsInChildren<SidDecorHit>()) if (hit.name.StartsWith("Swatch ") || hit.name.StartsWith("Look ")) { all++; hit.OnPointerEnter(e); if (Drawn() != was) over++; hit.OnPointerExit(e); }
            }
            Check(all > 15 && over == 0, "nor does the cursor over the paints and looks (" + over + " of " + all + " did)");
            ui.ShowPart(SidHomePaint.Wall); yield return null; var sw = SidUI.RootRT.GetComponentsInChildren<SidDecorHit>().First(x => x.name == "Swatch 9");
            sw.button.onClick.Invoke(); yield return null; Check(Drawn() != was && SidHomePaint.Get(ctx, SidHomePaint.Wall, room) != Color.white, "a click on a paint colours the walls");
            SidDecor.I.Undo(); yield return null; Check(Drawn() == was, "undo brings exactly the same room back");
        }
        /// <summary>On the Colours page a piece is clicked, dragged, turned and coloured, and the page stays.</summary>
        IEnumerator MoveOnColours(string id)
        {
            var ctx = Ctx; var d = SidDecor.I; var ui = SidDecor.Ui; Hands(); ui.ShowPart(SidHomePaint.Wall);
            var f = At(OnFloor("furn_armchair")) ?? At(OnFloor("furn_sofa")); if (!Check(f, "a seat to move on the Colours page")) yield break;
            for (int k = 0; k < 12 && SidDecor.TestHover != f.uid; k++) yield return Point(f.lpos + Quaternion.Euler(0, f.lyaw, 0) * (f.bounds.center + new Vector3(((k % 4) - 1.5f) * 0.12f, (k / 4 - 1) * 0.2f, 0)));
            if (!Check(SidDecor.TestHover == f.uid, "the cursor finds the " + f.Item.name)) yield break;
            yield return Click(); Check(SidDecor.Selected == f && ui.Colours && ui.Piece == f && ui.Bubble.gameObject.activeInHierarchy && ui.BubbleButton("Turn right") && ui.BubbleButton("Move") && !ui.BubbleButton("Colour"), "a click on it: its buttons beside it, its colours in the drawer");
            yield return Shot(id + "-colours-piece", 0.4f);
            float yaw = f.lyaw; ui.BubbleButton("Turn right").onClick.Invoke(); yield return null; Check(Mathf.Abs(Mathf.DeltaAngle(yaw, f.lyaw)) > 80 && ui.Colours, "it turns there");
            for (int k = 0; k < 12 && SidDecor.TestHover != f.uid; k++) yield return Point(f.lpos + Quaternion.Euler(0, f.lyaw, 0) * (f.bounds.center + new Vector3(((k % 4) - 1.5f) * 0.12f, (k / 4 - 1) * 0.2f, 0)));
            var was = f.lpos; var from = SidDecor.TestMousePos; var r = ctx.layout.rooms[Mathf.Max(0, d.RoomNow)]; bool ok = false;
            SidDecor.TestMouseDown = SidDecor.TestMouseHeld = true; yield return null;
            for (int k = 0; k < 24 && !ok; k++)
            {
                float a = k * Mathf.PI / 6; var p = r.center + new Vector2(Mathf.Cos(a) * r.width, Mathf.Sin(a) * r.height) * (k < 12 ? 0.25f : 0.12f); yield return Point(new Vector3(p.x, 0.3f, p.y));
                ok = SidDecor.Held == f && SidDecor.TestFits(out _, out var pose) && (pose.pos - was).magnitude > 0.4f && (SidDecor.TestMousePos - from).magnitude > 40;
            }
            SidDecor.TestMouseHeld = false; yield return null; yield return null;
            Check(ok && !SidDecor.Held && (f.lpos - was).magnitude > 0.4f, "dragged to another spot there (" + (f.lpos - was).magnitude.ToString("0.0") + " m)"); Check(ui.Colours && ui.Piece == f && SidDecor.Selected == f, "and the page still shows its colours"); SidDecor.TestMouse = false;
            string dye = f.placed.variant; SidUI.RootRT.GetComponentsInChildren<SidDecorHit>().First(x => x.name == "Swatch 9").button.onClick.Invoke(); yield return null;
            Check(f.placed.variant != dye && SidDecor.Selected == f, "one click gives it a colour, its buttons stay"); yield return Shot(id + "-colours-piece-moved", 0.4f);
            string uid = f.uid; ui.BubbleButton("Put away").onClick.Invoke(); yield return null; Check(!SidDecor.Find(uid) && ui.Colours && ui.Piece == null, "put away there; the page asks for another piece"); yield return Shot(id + "-colours-no-piece", 0.3f);
            ui.SetGroup(SidDecorUI.All); yield return null; SidSave.State.dyedBag.Clear();
        }
        /// <summary>A new star pays its coins once, and the header says how much the next one brings.</summary>
        IEnumerator StarCoins()
        {
            // a home five points short of its first star, never paid: painting the walls earns it
            var ctx = Ctx; var s = SidSave.State; var ui = SidDecor.Ui; int purse = s.coins; string wasPaid = JsonUtility.ToJson(s); var own = Housing.Owned; string design = own.type; string key = "cozybase:house="; var flags = new List<string>(s.flags);
            int score = SidHome.CozyScore(ctx.items, SidHomePaint.Any(ctx, SidHomePaint.Wall), SidHomePaint.Any(ctx, SidHomePaint.Floor));
            s.flags.RemoveAll(x => x.StartsWith(key)); s.SetFlag(key + (score - SidHome.Stars[0] + 5)); s.cozyPaid.Clear(); s.cozyStars = 0; ui.ShowPart(SidHomePaint.Wall); yield return null;
            Check(SidHome.NextStarCoins(ctx) == SidEconomy.CozyStar && ui.StarLine == "5 cozy to go +" + SidEconomy.CozyStar, "the header shows what the first star pays: " + ui.StarLine); yield return Shot("star-next", 0.3f);
            void Paint(int k) => SidUI.RootRT.GetComponentsInChildren<SidDecorHit>().First(x => x.name == "Swatch " + k).button.onClick.Invoke();
            Paint(4); yield return null; Check(s.coins - purse == SidEconomy.CozyStar && SidHome.PaidStars(ctx) == 1 && ui.StarLine.EndsWith("+" + 2 * SidEconomy.CozyStar), "painting the walls earns the star and its " + (s.coins - purse) + " coins; next: " + ui.StarLine); yield return Shot("star-earned", 0.35f);
            SidDecor.I.Undo(); yield return null; int now = s.coins; Check(SidHome.NextStarCoins(ctx) == 0 && !ui.StarLine.Contains("+"), "undone, the star is gone and offers nothing twice: " + ui.StarLine);
            Paint(4); yield return null; Check(s.coins == now, "earned again, it pays nothing more"); SidDecor.I.Undo();
            // another house pays its stars again, once; back in the first one they stay paid; an old save's stars stay with its house
            Paint(4); yield return null; now = s.coins; own.type = "another-design"; ui.Refresh(); Check(SidHome.PaidStars(ctx) == 0, "a new house has paid no star yet");
            SidHome.RewardCozy(ctx); int first = s.coins - now; now = s.coins; SidHome.RewardCozy(ctx); Check(first == SidEconomy.CozyStar && s.coins == now, "the new house pays its star, once (" + first + ")");
            own.type = design; SidHome.RewardCozy(ctx); Check(s.coins == now && SidHome.PaidStars(ctx) == 1, "back in the first design it pays nothing twice"); SidDecor.I.Undo();
            var old = new SidState { cozyStars = 3 }; SidHome.CarryStars(old, design); SidHome.CarryStars(old, "another-design");
            Check(old.cozyPaid.Count == 1 && old.cozyPaid[0].house == design && old.cozyPaid[0].stars == 3 && JsonUtility.FromJson<SidState>(JsonUtility.ToJson(old)).cozyPaid[0].stars == 3, "stars paid in an older save count for the house they were earned in");
            var back = JsonUtility.FromJson<SidState>(wasPaid); s.flags = flags; s.cozyPaid = back.cozyPaid; s.cozyStars = back.cozyStars; s.coins = purse; ui.Refresh();
        }
        static float Off(Color a, Color b) => Mathf.Abs(a.r - b.r) + Mathf.Abs(a.g - b.g) + Mathf.Abs(a.b - b.b);

        /// <summary>A chosen piece's buttons, what is out in the home on the tray, dragging from it, the empty shelf.</summary>
        IEnumerator Buttons(string id)
        {
            Hands(); var ctx = Ctx; var d = SidDecor.I; var ui = SidDecor.Ui; if (SidRoomView.Of(ctx)) d.GoToRoom(0); d.TestView(0); yield return Still();
            Check(!ui.Bubble.parent.GetComponentsInChildren<Transform>(true).Any(t => t.name == "Controls"), "no list of keys on the screen");
            var table = At(OnFloor("furn_dining_table")); if (!Check(table, "a table to turn")) yield break;
            var lamp = At(OnTop("furn_table_lamp", table, 0.76f, out _)); d.Select(table); yield return null; yield return Shot(id + "-piece-buttons", 0.5f);
            Vector2 Mid(SidFurniture f) { var c = SidDecorPlacement.Rot(f.bounds.center.x, f.bounds.center.z, f.lyaw); return new Vector2(f.lpos.x + c.x, f.lpos.z + c.y); }
            var m0 = Mid(table); float y0 = table.lyaw; var rel = lamp ? Quaternion.Euler(0, -table.lyaw, 0) * (lamp.lpos - table.lpos) : Vector3.zero;
            ui.BubbleButton("Turn right").onClick.Invoke(); yield return null; float by = Mathf.DeltaAngle(y0, table.lyaw);
            Check(Mathf.Abs(Mathf.Abs(by) % 90) < 0.5f && Mathf.Abs(by) > 80 && (Mid(table) - m0).magnitude < 0.45f && SidDecor.Selected == table, "Turn right turns it where it stands (" + by.ToString("0") + " degrees, " + (Mid(table) - m0).magnitude.ToString("0.00") + " m aside)");
            if (lamp) Check((Quaternion.Euler(0, -table.lyaw, 0) * (lamp.lpos - table.lpos) - rel).magnitude < 0.01f && SidDecorPlacement.HostOf(lamp) == table, "the lamp on it turns along");
            ui.BubbleButton("Turn left").onClick.Invoke(); yield return null; Check(SidDecorPlacement.Check(ctx, table.Item, table.bounds, new SidPose { pos = table.lpos, yaw = table.lyaw, mount = table.mount, wall = -1 }, table, lamp ? new List<SidFurniture> { lamp } : null) == null, "and back, still where it may stand");
            // the bag and the home, side by side
            Give("furn_lantern"); ui.SetGroup(SidDecorUI.All); yield return null;
            Check(ui.HomeIds.Contains("furn_dining_table") && ui.HomeIds.Contains("furn_table_lamp") && ui.ShownIds.Contains("furn_lantern") && ui.HomeIds.Distinct().Count() == ctx.items.Select(p => p.item).Distinct().Count(), "My items shows what is in the bag (" + ui.ShownIds.Count + ") and all that is out in the home (" + ui.HomeIds.Count + ")");
            yield return Shot(id + "-my-items", 0.3f); ui.Expand(true); yield return null; yield return Shot(id + "-my-items-all", 0.4f); Check(ui.Expanded, "See all opens the whole collection"); ui.Expand(false);
            d.Deselect(); if (SidRoomView.Of(ctx)) d.GoToRoom(1); yield return Still(); d.FindPiece("furn_dining_table"); yield return Still();
            Check(SidDecor.Selected == table && SidRoomView.Allows(ctx, table.lpos), "a tile of something set out leads to it, in its room");
            // dragged out of the tray and let go over the room
            SidDecor.TestMouse = true; SidDecor.TestMouseHeld = true; SidDecor.TestMousePos = new Vector3(Screen.width / 2f, 40); int bag = SidSave.State.Count("furn_lantern");
            bool took = d.DragNew("furn_lantern"); yield return null; Check(took && SidDecor.Held, "a tile dragged out comes into the hand"); yield return Shot(id + "-dragging", 0.2f);
            var top = SidDecorPlacement.TopsOf(table.Item)[0]; bool down = false;
            for (int k = 0; k < 8 && !down; k++) { var at = table.lpos + Quaternion.Euler(0, table.lyaw, 0) * new Vector3(-0.6f + 0.17f * k, top.y, 0.15f); SidDecor.TestMousePos = SidCamera.I.cam.WorldToScreenPoint(ctx.ToWorld(at)); yield return null; yield return null; down = SidDecor.TestFits(out _, out var p) && p.host == table; }
            SidDecor.TestMouseHeld = false; yield return null; yield return null; Check(down && !SidDecor.Held && SidSave.State.Count("furn_lantern") == bag - 1, "let go over the table, it stands there"); 
            d.Deselect(); d.Undo(); yield return null; Check(SidSave.State.Count("furn_lantern") == bag, "undo puts it back in the bag"); SidDecor.TestMouse = false;
            // nothing owned of a kind
            string none = SidDecorUI.Groups.FirstOrDefault(g => g != "paint" && g != SidDecorUI.All && ui.TabOf(g) && !SidCatalog.Items.Values.Any(i => i.furniture && i.group == g && (SidSave.State.Count(i.id) > 0 || ui.PlacedHere(i.id) > 0)));
            if (none != null) { ui.SetGroup(none); yield return null; Check(ui.EmptyNote != null && ui.EmptyNote.Contains("Department Store") && ui.EmptyStoreButton.gameObject.activeInHierarchy, "nothing owned: " + ui.EmptyNote); yield return Shot(id + "-nothing-owned", 0.3f); }
            else Info("something owned of every kind");
            ui.SetGroup(SidDecorUI.All); SidDecor.TestForgetUndo();
        }

        IEnumerator Store()
        {
            if (!Housing.InsideHouse) { Housing.TestEnter(); yield return Until(() => Playing && Housing.InsideHouse, 12); yield return new WaitForSecondsRealtime(1); }
            yield return Decorate(); var ui = SidDecor.Ui; if (!Check(ui != null, "decorating again")) yield break;
            foreach (var id in new[] { "furn_lantern", "furn_wall_art", "furn_rug_round", "dept_bed_ginkgo_ceiling_lamp", "furn_dresser", "dept_kit_dutch_oven" }) Give(id);
            ui.SetGroup(SidDecorUI.All); yield return null;
            Check(ui.ShownIds.Count >= 6, "the All tab shows everything in the bag (" + ui.ShownIds.Count + ")");
            yield return Shot("tray-all", 0.3f);
            ui.StoreButton.onClick.Invoke(); yield return null; yield return null;
            Check(SidWindows.HasOpen, "Go to store asks first"); yield return Shot("store-question", 0.5f);
            var yes = SidUI.RootRT.GetComponentsInChildren<UnityEngine.UI.Button>().LastOrDefault(b => b.GetComponentsInChildren<UnityEngine.UI.Text>().Any(x => x.text == "Go there"));
            if (yes) yes.onClick.Invoke();
            yield return Until(() => Playing && !SidDecor.Active && !Housing.InsideHouse, 15); yield return new WaitForSecondsRealtime(1.5f);
            var store = SidStore.Get(SidDepartmentStore.StoreId);
            Check(Playing && store && !Housing.InsideHouse && Vector3.Distance(SidPlayer.I.transform.position, store.DoorPosition) < 8, "and then you are at the Department Store");
            yield return Shot("at-the-store", 0.5f);
        }
    }
}
