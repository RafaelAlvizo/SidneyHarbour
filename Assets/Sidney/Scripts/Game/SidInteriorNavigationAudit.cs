using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>Opt-in physics regressions, using an isolated save and the real player motor.</summary>
    public sealed class SidInteriorNavigationAudit : MonoBehaviour
    {
        string folder;
        readonly List<string> lines = new List<string>();
        int failures, errors;
        SidPlayer Player => SidPlayer.I;
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (SidSave.Arg("-sidneyInteriorNavigationAudit") != null && SidSave.Arg("-sidneySaveDir") != null)
                new GameObject("Interior navigation audit").AddComponent<SidInteriorNavigationAudit>();
        }
        void Start()
        {
            folder = Path.GetFullPath(SidSave.Arg("-sidneyInteriorNavigationAudit"));
            Directory.CreateDirectory(folder);
            Application.logMessageReceived += Log;
            StartCoroutine(Run()); StartCoroutine(Watchdog());
        }
        void OnDestroy() { Application.logMessageReceived -= Log; }
        void Log(string text, string stack, LogType type)
        { if (type == LogType.Error || type == LogType.Exception) { errors++; Write("ERROR " + text); } }
        void Write(string text) { lines.Add(text); File.WriteAllLines(Path.Combine(folder, "checks.txt"), lines); }
        void Check(bool ok, string text) { if (!ok) failures++; Write((ok ? "PASS " : "FAIL ") + text); }
        IEnumerator Watchdog() { yield return new WaitForSecondsRealtime(420); Check(false, "finished within seven minutes"); Finish(); }
        void Finish() { Write("RESULT " + (failures + errors == 0 ? "PASS" : "FAIL") + " failures=" + failures + " errors=" + errors); Application.Quit(failures + errors == 0 ? 0 : 1); }
        IEnumerator Until(System.Func<bool> test)
        { float end = Time.realtimeSinceStartup + 30; while (!test() && Time.realtimeSinceStartup < end) yield return null; }

        IEnumerator Run()
        {
            yield return new WaitForSecondsRealtime(4);
            if (SidSave.Arg("-sidneyReplayStuck") != null)
            {
                yield return ReplayStuck(); Finish(); yield break;
            }
            SidGame.I.NewGame("Interior navigation", new SidLook { modelId = SidLooks.DefaultModel });
            yield return Until(() => SidGame.I.Started && SidGame.I.Mode == SidGame.GameMode.Play);
            Check(Player && SidGame.I.Started, "game starts");
            if (!Player) { Finish(); yield break; }
            Player.enabled = false;
            Synthetic();
            PlacementRules();
            Player.enabled = true;
            for (int house = 0; house < 2; house++)
            {
                if (house > 0)
                {
                    SidGame.I.QuitToMenu(); yield return new WaitForSecondsRealtime(1);
                    SidGame.I.NewGame("Interior navigation second house", new SidLook { modelId = SidLooks.DefaultModel });
                    yield return Until(() => SidGame.I.Started && SidGame.I.Mode == SidGame.GameMode.Play);
                }
                var housing = SidHousing.I;
                var plots = housing.PlotIds.ToList();
                var plot = plots[house == 0 ? 0 : plots.Count - 1];
                Check(housing.TestClaim(plot, ""), "claim furnished house " + plot);
                Check(housing.TestEnter(), "enter house through real door " + plot);
                yield return Until(() => housing.InsideHouse && SidGame.I.Mode == SidGame.GameMode.Play);
                Check(housing.InsideHouse, "house loads " + plot);
                Player.enabled = false;
                Physics.SyncTransforms();
                if (housing.HouseContext != null) AuditHome(housing.HouseContext);
                Player.enabled = true;
                Check(housing.TestExit(), "exit house " + plot);
                yield return Until(() => !Player.InInterior && SidGame.I.Mode == SidGame.GameMode.Play);
                Check(!Player.InInterior, "door returns to outdoors " + plot);
            }
            // every shop and lobby: in through its street door, everything inside within reach, back out to the pavement
            var streetDoors = SidInteractable.All.Where(d => d && d.kind == SidKind.Door && d.interior && d.target && !SidRoom.Of(d.transform)
                && SidRoom.Of(d.target) && !d.target.GetComponentInParent<SidInteriorLayout>()).GroupBy(d => SidRoom.Of(d.target)).Select(g => g.First()).ToList();
            Check(streetDoors.Count > 0, "non-house interiors are available (" + streetDoors.Count + ")");
            foreach (var door in streetDoors) yield return AuditRoom(door);
            Finish();
        }

        IEnumerator AuditRoom(SidInteractable door)
        {
            var room = SidRoom.Of(door.target); var store = door.GetComponentInParent<SidStore>();
            string name = store ? store.label : room.name;
            SidGame.I.Interact(door);
            yield return Until(() => Player.InInterior && SidRoom.Current == room && SidGame.I.Mode == SidGame.GameMode.Play);
            Check(Player.InInterior && SidRoom.Current == room, "enter through the street door: " + name);
            if (SidRoom.Current != room) yield break;
            Player.enabled = false; Physics.SyncTransforms();
            var entry = Player.transform.position;
            Check(Player.Navigation.Floor(entry, entry.y, out _), "standing clearance on arrival: " + name);
            // flood the floor from the arrival spot with the real standing capsule
            var shell = room.GetComponentsInChildren<MeshRenderer>().FirstOrDefault(r => r.name == "Shell");
            var area = shell ? shell.bounds : new Bounds(entry, new Vector3(20, 4, 20));
            const float cell = 0.25f;
            int nx = Mathf.CeilToInt(area.size.x / cell), nz = Mathf.CeilToInt(area.size.z / cell);
            var points = new Vector3[nx * nz]; var free = new bool[points.Length]; var seen = new bool[points.Length];
            int start = -1; float best = float.MaxValue;
            for (int z = 0; z < nz; z++) for (int x = 0; x < nx; x++)
            {
                int i = z * nx + x;
                var at = new Vector3(area.min.x + (x + .5f) * cell, entry.y, area.min.z + (z + .5f) * cell);
                free[i] = Player.Navigation.Floor(at, entry.y, out points[i]);
                float d = Vector3.ProjectOnPlane(at - entry, Vector3.up).sqrMagnitude;
                if (free[i] && d < best) { best = d; start = i; }
            }
            if (start >= 0)
            {
                var queue = new Queue<int>(); queue.Enqueue(start); seen[start] = true;
                while (queue.Count > 0)
                {
                    int i = queue.Dequeue(), x = i % nx, z = i / nx;
                    foreach (int j in new[] { x > 0 ? i - 1 : -1, x + 1 < nx ? i + 1 : -1, z > 0 ? i - nx : -1, z + 1 < nz ? i + nx : -1 })
                        if (j >= 0 && free[j] && !seen[j] && Mathf.Abs(points[j].y - points[i].y) < .35f) { seen[j] = true; queue.Enqueue(j); }
                }
            }
            bool Reach(SidInteractable it) => Enumerable.Range(0, seen.Length).Any(i =>
            { if (!seen[i]) return false; var d = it.transform.position - points[i]; d.y *= .5f; return d.magnitude <= it.radius; });
            var inside = room.GetComponentsInChildren<SidInteractable>().ToList();
            // (job points are left out: the till's serve point is behind the counter, where only a cashier stands)
            foreach (var it in inside.Where(t => t.kind != SidKind.Seat && t.kind != SidKind.Job))
                Check(Reach(it), "reach '" + (string.IsNullOrEmpty(it.label) ? it.verb : it.label) + "' from the door: " + name);
            var sealedOff = Enumerable.Range(0, free.Length).Where(i => free[i] && !seen[i]).ToList();
            var frame = shell ? shell.transform : room.transform;
            // shops: the staff strip behind a counter can be closed off by the shopkeeper standing in it; nobody arrives
            // there, so a pocket that small is reported, and only a real piece of the shop floor cut off fails
            string pocket = sealedOff.Count + string.Concat(sealedOff.Take(12).Select(i => " " + frame.InverseTransformPoint(points[i]).ToString("F2")));
            if (sealedOff.Count * cell * cell <= 1.5f) { if (sealedOff.Count > 0) Write("INFO small pocket out of reach in " + name + ": " + pocket); }
            else Check(false, "no floor cut off from the door: " + name + " (" + pocket + ")");
            foreach (var seat in inside.Where(s => s.seat && !s.occupied))
            {
                if (!Player.Navigation.FindStanding(seat.seat.position, entry.y, entry, null, out var approach)) { Check(false, "approach floor beside " + seat.label + ": " + name); continue; }
                Player.Navigation.Place(approach); Player.SitOn(seat); Player.Stand();
                Check(!Player.IsSeated && Player.Navigation.Clear(Player.transform.position), "seat exits onto clear floor: " + seat.label + " in " + name);
            }
            Player.Navigation.Place(entry); Player.enabled = true;
            var exit = inside.FirstOrDefault(d => d.kind == SidKind.Door && store && d.target == store.outside);
            Check(exit, "a way back out to the street: " + name);
            if (!exit) yield break;
            SidGame.I.Interact(exit);
            yield return Until(() => !Player.InInterior && SidGame.I.Mode == SidGame.GameMode.Play);
            Physics.SyncTransforms();
            Check(!Player.InInterior && SidRoom.Current == null && Vector3.Distance(Player.transform.position, store.outside.position) < .6f
                && Player.Navigation.Clear(Player.transform.position), "out onto clear pavement in front of the door: " + name);
        }

        IEnumerator ReplayStuck()
        {
            Check(SidSave.Load(), "load isolated copy of player save");
            var stuck = SidSave.State.position;
            SidGame.I.Continue();
            yield return Until(() => SidGame.I.Started && SidGame.I.Mode == SidGame.GameMode.Play);
            Check(SidHousing.I.TestEnter(), "enter saved house");
            yield return Until(() => SidHousing.I.InsideHouse && SidGame.I.Mode == SidGame.GameMode.Play);
            Player.enabled = false; Physics.SyncTransforms();
            var home = SidHousing.I.HouseContext;
            Write("INFO saved feet local=" + home.ToLocal(stuck).ToString("F3") + " floor=" + home.frame.position.y);
            foreach (var c in Physics.OverlapSphere(stuck + Vector3.up * .6f, 1.2f, ~0, QueryTriggerInteraction.Ignore))
                Write("INFO nearby " + c.name + " bounds=" + c.bounds);
            var cc = Player.GetComponent<CharacterController>();
            int escaped = 0;
            bool inside = home.Contains(stuck);
            if (!inside) Write("INFO the save was made outside the house: no stuck position to replay");
            for (int k = 0; k < 8 && inside; k++)
            {
                Player.Navigation.Place(stuck);
                float vertical = 0; float maxMove = 0;
                var direction = Quaternion.Euler(0, 45 * k, 0) * Vector3.forward;
                for (int frame = 0; frame < 180; frame++)
                {
                    vertical = cc.isGrounded && vertical <= .5f ? -2 : vertical - 18f / 60;
                    Player.Navigation.Move(direction, 2, vertical, 1f / 60, true);
                    maxMove = Mathf.Max(maxMove, Vector3.ProjectOnPlane(Player.transform.position - stuck, Vector3.up).magnitude);
                }
                bool free = Player.Navigation.Clear(Player.transform.position, .04f) && Player.transform.position.y < home.frame.position.y + .2f;
                if (free) escaped++;
                Write("INFO direction=" + k + " escaped=" + free + " displacement=" + maxMove.ToString("F3") + " local=" + home.ToLocal(Player.transform.position).ToString("F3") + " vy=" + vertical + " grounded=" + cc.isGrounded);
            }
            if (inside) Check(escaped == 8, "all eight movement directions release the saved elevated wedge onto clear floor (" + escaped + "/8)");
            var house = SidSave.State.houses.Find(h => h.plotId == home.id);
            Check(house != null && house.interior == SidHouseInterior.Version, "saved furniture moved into the current interior");
            var bed = house?.items.Find(p => p.item == "furn_bed_double");
            if (bed != null) Write("INFO saved bed local=" + bed.LocalPos.ToString("F2"));
            AuditHome(home);
            Player.Navigation.Place(home.entrance.pos); Player.enabled = true;
            var wake = SidGame.BedSpawn?.Invoke();
            if (wake.HasValue)
            {
                SidGame.I.PlaceAt(wake.Value);
                yield return new WaitForSecondsRealtime(1.5f);
                // the audit window is hidden: render the game camera off screen
                var cam = Camera.main; var rt = new RenderTexture(960, 540, 24);
                cam.targetTexture = rt; cam.Render(); RenderTexture.active = rt;
                var shot = new Texture2D(960, 540, TextureFormat.RGB24, false); shot.ReadPixels(new Rect(0, 0, 960, 540), 0, 0); shot.Apply();
                cam.targetTexture = null; RenderTexture.active = null; rt.Release();
                File.WriteAllBytes(Path.Combine(folder, "wake-up.png"), shot.EncodeToPNG());
            }
        }

        static BoxCollider Box(Transform root, string name, Vector3 center, Vector3 size)
        {
            var go = new GameObject(name); go.transform.SetParent(root, false); go.transform.localPosition = center;
            var box = go.AddComponent<BoxCollider>(); box.size = size; return box;
        }
        void Walk(Vector3 direction, int frames, float dt = 1f / 60)
        { for (int i = 0; i < frames; i++) Player.Navigation.Move(direction, 2.3f, -2, dt, true); }
        void WalkWithGravity(Vector3 direction, int frames)
        {
            var cc = Player.GetComponent<CharacterController>(); float vertical = 0;
            for (int i = 0; i < frames; i++)
            {
                vertical = cc.isGrounded && vertical <= .5f ? -2 : Mathf.Max(-25, vertical - 18f / 60);
                Player.Navigation.Move(direction, 2, vertical, 1f / 60, true);
            }
        }
        void Synthetic()
        {
            var root = new GameObject("Navigation fixtures").transform; root.position = new Vector3(2000, 20, 2000);
            Box(root, "floor", new Vector3(0, -0.15f, 0), new Vector3(16, 0.3f, 16));
            Box(root, "bed", new Vector3(-0.9f, 0.5f, 0), new Vector3(1, 1, 3));
            Box(root, "dresser", new Vector3(0.9f, 0.7f, 0), new Vector3(1, 1.4f, 3));
            Box(root, "end wall", new Vector3(0, 1.5f, 2.5f), new Vector3(8, 3, 0.2f));
            Physics.SyncTransforms();
            foreach (int fps in new[] { 30, 60, 120 })
            {
                Player.Navigation.Place(root.position + new Vector3(0, 0.025f, -2.5f));
                Player.transform.rotation = Quaternion.Euler(0, 180, 0);
                Walk(Vector3.forward, fps, 1f / fps);
                Check(Player.transform.position.z > root.position.z - 0.4f, "walk between bed and dresser at " + fps + " fps while facing away");
                var before = Player.transform.position;
                Walk(Vector3.back, fps, 1f / fps);
                Check(Player.transform.position.z < before.z - 2, "reverse out of furniture gap at " + fps + " fps");
            }
            Player.Navigation.Place(root.position + new Vector3(0, 0.025f, 2.06f));
            Walk(new Vector3(1, 0, 1), 35);
            Check(Player.transform.position.x > root.position.x + 0.5f && Player.transform.position.z < root.position.z + 2.2f, "slide along wall without crossing it");
            var stopped = Player.transform.position; Walk(Vector3.zero, 10);
            Check(Vector3.ProjectOnPlane(Player.transform.position - stopped, Vector3.up).magnitude < 0.005f, "releasing movement stops horizontal drift");
            Player.Navigation.Place(root.position + new Vector3(-0.2f, 0.025f, 0));
            Walk(Vector3.back, 90);
            Check(Player.Navigation.Clear(Player.transform.position, 0.04f) && Player.transform.position.z < root.position.z - 1.8f, "escape an existing furniture overlap");
            Check(!Player.Navigation.Floor(root.position + Vector3.right * 30, root.position.y, out _), "standing search rejects missing floor");
            var overhead = Box(root, "low ceiling", new Vector3(4, 1.5f, 0), new Vector3(1, 0.2f, 1));
            var sofa = Box(root, "sofa", new Vector3(4, 0.4f, -3), new Vector3(2, 0.8f, 1));
            Box(root, "coffee table", new Vector3(4, 0.4f, -2.1f), new Vector3(2, 0.8f, 0.6f));
            var seat = sofa.gameObject.AddComponent<SidInteractable>(); seat.kind = SidKind.Seat;
            seat.seat = new GameObject("Seat point").transform; seat.seat.SetParent(sofa.transform, false);
            seat.seat.localPosition = new Vector3(0, -0.4f, 0); seat.seatTop = 0.45f;
            Physics.SyncTransforms();
            Check(!Player.Navigation.Clear(root.position + new Vector3(4, 0.025f, 0)), "standing capsule rejects low ceiling");
            var approach = root.position + new Vector3(2.5f, 0.025f, -2.7f);
            Player.Navigation.Place(approach); Player.SitOn(seat); Player.Stand();
            Check(!Player.IsSeated && Vector3.Distance(Player.transform.position, approach) < 0.08f && Player.Navigation.Clear(Player.transform.position), "stand from sofa beside coffee table on clear approach floor");
            Player.Navigation.Place(approach + Vector3.up);
            Player.SitOn(seat); Player.Stand();
            Check(!Player.IsSeated && Mathf.Abs(Player.transform.position.y - approach.y) < .08f, "standing uses seat floor height even when seated from an elevated approach");
            Player.Navigation.Place(approach); Player.SitOn(seat);
            var crowd = Box(root, "crowd", new Vector3(4, 1, -3), new Vector3(6, 2, 6)); Physics.SyncTransforms();
            Player.Stand();
            Check(!Player.IsSeated && Player.GetComponent<CharacterController>().enabled, "standing never keeps the player in a seat with no free floor");
            DestroyImmediate(crowd.gameObject); Physics.SyncTransforms();
            Player.Navigation.Place(root.position + new Vector3(2, .025f, 2.08f));
            var wallStart = Player.transform.position; int recoveries = Player.Navigation.Recoveries;
            WalkWithGravity(Vector3.forward, 120);
            Check(Player.Navigation.Recoveries == recoveries && Vector3.ProjectOnPlane(Player.transform.position - wallStart, Vector3.up).magnitude < .08f,
                "pushing a normal wall does not teleport the player");
            Player.Navigation.Move(Vector3.zero, 0, -2, 1f / 60, false);
            Check(Mathf.Abs(Player.GetComponent<CharacterController>().stepOffset - 0.35f) < 0.001f, "outdoor stair height restored");
            root.gameObject.SetActive(false); Destroy(root.gameObject);
        }

        void AuditHome(SidHomeContext home)
        {
            // Flood the actual furnished floor with the player's full standing capsule.
            const float cell = 0.2f;
            var rooms = home.layout.rooms;
            float xmin = rooms.Min(r => r.xMin), zmin = rooms.Min(r => r.yMin);
            int nx = Mathf.CeilToInt((rooms.Max(r => r.xMax) - xmin) / cell);
            int nz = Mathf.CeilToInt((rooms.Max(r => r.yMax) - zmin) / cell);
            var free = new bool[nx * nz]; var seen = new bool[free.Length]; var points = new Vector3[free.Length];
            int start = -1; float best = float.MaxValue;
            for (int z = 0; z < nz; z++) for (int x = 0; x < nx; x++)
            {
                int i = z * nx + x;
                var near = home.ToWorld(new Vector3(xmin + (x + .5f) * cell, 0, zmin + (z + .5f) * cell));
                free[i] = Player.Navigation.Floor(near, home.frame.position.y, out points[i]);
                float d = (near - home.entrance.pos).sqrMagnitude;
                if (free[i] && d < best) { start = i; best = d; }
            }
            Check(start >= 0 && best < 1, "clear entrance " + home.id);
            if (start < 0) return;
            var queue = new Queue<int>(); queue.Enqueue(start); seen[start] = true;
            int edges = 0, blocked = 0;
            while (queue.Count > 0)
            {
                int i = queue.Dequeue(); int x = i % nx, z = i / nx;
                foreach (int j in new[] { x > 0 ? i - 1 : -1, x + 1 < nx ? i + 1 : -1, z > 0 ? i - nx : -1, z + 1 < nz ? i + nx : -1 })
                {
                    if (j < 0 || !free[j] || seen[j]) continue;
                    // Exercise both directions across every explored edge, including corners.
                    bool reached = true;
                    foreach (bool reverse in new[] { false, true })
                    {
                        var from = points[reverse ? j : i]; var to = points[reverse ? i : j];
                        Player.Navigation.Place(from);
                        var delta = to - from; delta.y = 0;
                        Player.Navigation.Move(delta, delta.magnitude * 60, -2, 1f / 60, true);
                        reached &= Vector3.ProjectOnPlane(Player.transform.position - to, Vector3.up).magnitude < 0.06f;
                    }
                    edges++;
                    if (!reached) { blocked++; continue; }
                    seen[j] = true; queue.Enqueue(j);
                }
            }
            Write("INFO " + home.id + " traversed edges=" + edges + " blocked corner edges=" + blocked);
            var sealedOff = Enumerable.Range(0, free.Length).Where(i => free[i] && !seen[i]).ToList();
            Check(sealedOff.Count == 0, "no standing spot is cut off from the front door " + home.id + " (" + sealedOff.Count
                + string.Concat(sealedOff.Take(12).Select(i => " " + SidDecorPlacement.XZ(home.ToLocal(points[i])).ToString("F1"))) + ")");
            for (int r = 0; r < rooms.Count; r++)
                Check(Enumerable.Range(0, seen.Length).Any(i => seen[i] && rooms[r].Contains(SidDecorPlacement.XZ(home.ToLocal(points[i])))), "reachable room " + home.id + "/" + home.layout.roomNames[r]);
            var seats = home.furnitureRoot.GetComponentsInChildren<SidInteractable>().Where(s => s.seat).ToArray();
            foreach (var seat in seats)
            {
                int at = Enumerable.Range(0, seen.Length).Where(i => seen[i]).OrderBy(i => (points[i] - seat.seat.position).sqrMagnitude).First();
                Player.Navigation.Place(points[at]); Player.SitOn(seat); Player.Stand();
                Check(!Player.IsSeated && Player.Navigation.Clear(Player.transform.position), "safe seat exit " + seat.transform.parent.name + " in " + home.id);
            }
            foreach (var f in SidHome.Pieces.Where(f => f && f.home == home && (f.item.Contains("bed") || f.item.Contains("dresser"))))
                Check(Enumerable.Range(0, seen.Length).Any(i => seen[i] && Vector3.Distance(points[i], f.box.ClosestPoint(points[i])) < 0.65f), "reachable " + f.item + " in " + home.id);
            var bed = SidHome.Pieces.FirstOrDefault(f => f && f.home == home && f.item.Contains("bed"));
            if (bed)
            {
                int side = Enumerable.Range(0, seen.Length).Where(i => seen[i]).OrderBy(i => (points[i] - bed.transform.position).sqrMagnitude).First();
                var intoBed = Vector3.ProjectOnPlane(bed.transform.position - points[side], Vector3.up).normalized;
                Player.Navigation.Place(points[side] + intoBed * 0.3f + Vector3.up * 0.45f);
                Walk(-intoBed, 60);
                Check(Player.Navigation.Clear(Player.transform.position, 0.04f) && Player.transform.position.y < home.frame.position.y + 0.15f,
                    "recover from elevated bed-edge overlap " + home.id);
            }
            for (int direction = 0; direction < 8; direction++)
            {
                var wake = SidGame.BedSpawn?.Invoke();
                Check(wake.HasValue, "bed supplies a supported wake position " + home.id + "/" + direction);
                if (!wake.HasValue) break;
                // the flood above is the real capsule walking from the front door: a sealed nook never joins it
                if (direction == 0)
                    Check(Enumerable.Range(0, seen.Length).Any(i => seen[i] && Vector3.ProjectOnPlane(points[i] - wake.Value.pos, Vector3.up).magnitude < .25f),
                        "wake position is reachable from the front door " + home.id + " local=" + home.ToLocal(wake.Value.pos).ToString("F2"));
                SidGame.I.PlaceAt(wake.Value); Physics.SyncTransforms();
                WalkWithGravity(Quaternion.Euler(0, direction * 45, 0) * Vector3.forward, 90);
                Check(Player.Navigation.Clear(Player.transform.position, .04f) && Player.transform.position.y < home.frame.position.y + .2f,
                    "move after waking without a furniture wedge " + home.id + "/" + direction);
            }
            if (bed)
            {
                var bb = bed.box.bounds;
                var blocker = new GameObject("Bedside blocker").AddComponent<BoxCollider>();
                blocker.transform.position = new Vector3(bb.center.x, home.frame.position.y + .6f, bb.center.z);
                blocker.size = new Vector3(bb.size.x + 2, .8f, bb.size.z + 2); Physics.SyncTransforms();
                var hemmed = SidGame.BedSpawn?.Invoke();
                Check(hemmed.HasValue && Player.Navigation.Clear(hemmed.Value.pos) && hemmed.Value.pos.y < home.frame.position.y + .2f,
                    "bed hemmed in on every side still wakes onto clear floor " + home.id);
                DestroyImmediate(blocker.gameObject); Physics.SyncTransforms();
            }
            Player.Navigation.Place(home.entrance.pos);
        }

        void PlacementRules()
        {
            var frame = new GameObject("Placement route fixture").transform;
            frame.position = new Vector3(2200, 20, 2200);
            var layout = frame.gameObject.AddComponent<SidInteriorLayout>();
            layout.rooms.Add(new Rect(-4, -4, 8, 4)); layout.roomNames.Add("Living room");
            layout.rooms.Add(new Rect(-4, 0, 8, 4)); layout.roomNames.Add("Bedroom");
            layout.walls.Add(new SidWallSeg { a = new Vector2(-4, 0), b = new Vector2(4, 0), inward = Vector2.up, height = 2.7f,
                openings = new List<SidOpening> { new SidOpening { from = 3.55f, to = 4.45f, bottom = 0, top = 2.1f, door = true } } });
            var home = new SidHomeContext { frame = frame, layout = layout, entrance = new SidSpawn { pos = frame.position + Vector3.back * 2 } };
            var box = new Bounds(new Vector3(0, .5f, 0), new Vector3(1, 1, .3f));
            var pose = new SidPose { mount = "floor", pos = new Vector3(2, 0, 1) };
            SidDecorReach.Invalidate();
            Check(SidDecorReach.Cuts(home, null, box, pose, null, null) == null, "decorating allows furniture beside a clear doorway");
            pose.pos = Vector3.zero;
            Check(SidDecorReach.Cuts(home, null, box, pose, null, null) == "the bedroom", "decorating rejects sealing the bedroom off from the entrance");
            pose.pos = new Vector3(.65f, 0, 0);
            Check(SidDecorReach.Cuts(home, null, box, pose, null, null) == "the bedroom", "decorating rejects a gap without full capsule clearance");
            SidDecorReach.Invalidate(); Destroy(frame.gameObject);
        }
    }
}
