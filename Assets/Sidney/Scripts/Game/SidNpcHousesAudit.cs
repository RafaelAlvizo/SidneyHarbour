using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.AI;

namespace SidneyHarbor.Game
{
    /// <summary>Opt-in acceptance checks for the NPC placeholder houses (-sidneyNpcHousesAudit folder, with an isolated
    /// -sidneySaveDir): both Design Team designs are installed (not buildable), the plan puts one on every lot that offers
    /// them, spread systematically along each street, and keeps the showcase lots (House 1-3) as they are; a new life's lots
    /// stand open while it chooses; once the first house is built every free NPC lot shows its planned design (and never
    /// the town house underneath), each one inside its lot, grounded, solid, carved out of the navmesh, overlapping
    /// nothing; the player's own lot shows only the player's house; the same after a reload; an older save shows the NPC
    /// designs too.  The plan does not depend on which lots players take (every number of taken lots leaves the others'
    /// designs alone).  Writes checks.txt, metrics.txt and screenshots to the folder, then quits (exit code 0 = pass).</summary>
    public sealed class SidNpcHousesAudit : MonoBehaviour
    {
        static readonly string[] Showcases = { "R_-27000_-9537", "R_-26102_-14576", "R_-28820_-14499" };      // House 1, 2, 3
        readonly List<string> lines = new List<string>(), metrics = new List<string>();
        string folder;
        int failures, errors;
        bool finished;
        SidGame Game => SidGame.I;
        SidHousing Housing => SidHousing.I;
        bool Playing => Game && Game.Started && Game.Mode == SidGame.GameMode.Play;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (SidSave.Arg("-sidneyNpcHousesAudit") != null && SidSave.Arg("-sidneySaveDir") != null)
                new GameObject("NPC houses checks").AddComponent<SidNpcHousesAudit>();
        }
        void Awake()
        {
            folder = Path.GetFullPath(SidSave.Arg("-sidneyNpcHousesAudit"));
            Directory.CreateDirectory(folder);
            Application.logMessageReceived += Log;
            StartCoroutine(Run());
            StartCoroutine(Watchdog());
        }
        void OnDestroy() { Application.logMessageReceived -= Log; }
        void Log(string message, string stack, LogType type)
        {
            if (type != LogType.Error && type != LogType.Exception) return;
            errors++; Write("ERROR " + message);
        }
        void Write(string line) { lines.Add(line); File.WriteAllLines(Path.Combine(folder, "checks.txt"), lines); }
        void Metric(string line) { metrics.Add(line); File.WriteAllLines(Path.Combine(folder, "metrics.txt"), metrics); Write("INFO " + line); }
        void Check(bool ok, string label) { if (!ok) failures++; Write((ok ? "PASS " : "FAIL ") + label); }
        IEnumerator Until(System.Func<bool> predicate, float seconds = 30)
        {
            float end = Time.realtimeSinceStartup + seconds;
            while (!predicate() && Time.realtimeSinceStartup < end) yield return null;
        }
        IEnumerator Watchdog()
        {
            yield return new WaitForSecondsRealtime(420);
            if (!finished) { Check(false, "NPC houses tour completes within seven minutes"); Finish(); }
        }
        void Finish()
        {
            finished = true;
            Write("RESULT " + (failures == 0 && errors == 0 ? "PASS" : "FAIL") + " failures=" + failures + " errors=" + errors);
            Application.Quit(failures == 0 && errors == 0 ? 0 : 1);
        }
        IEnumerator Fresh(string name)
        {
            if (Game.Started) { Game.QuitToMenu(); yield return new WaitForSecondsRealtime(1); }
            Game.NewGame(name, new SidLook { modelId = SidLooks.DefaultModel });
            yield return Until(() => Playing);
            if (!Playing) yield break;
            SidWorld.I.clockRunning = false;
            SidSave.State.minutes = 660;
            yield return new WaitForSecondsRealtime(1);
        }
        IEnumerator Shot(string name, Vector3 from, Vector3 at, float fov = 50)
        {
            SidCamera.I.Shot(from, at, fov); yield return new WaitForSecondsRealtime(1.2f);
            var cam = SidCamera.I.cam;
            var previous = cam.targetTexture; var active = RenderTexture.active;
            var rt = RenderTexture.GetTemporary(Screen.width, Screen.height, 24, RenderTextureFormat.ARGB32);
            cam.targetTexture = rt; cam.Render(); RenderTexture.active = rt;
            var t = new Texture2D(Screen.width, Screen.height, TextureFormat.RGB24, false); t.ReadPixels(new Rect(0, 0, t.width, t.height), 0, 0); t.Apply();
            cam.targetTexture = previous; RenderTexture.active = active; RenderTexture.ReleaseTemporary(rt);
            File.WriteAllBytes(Path.Combine(folder, name + ".png"), t.EncodeToPNG()); Destroy(t);
            SidCamera.I.mode = SidCamera.CamMode.Follow; SidCamera.I.Snap();
        }

        IEnumerator Run()
        {
            yield return new WaitForSecondsRealtime(4);
            if (!Housing || !Housing.Ready) { Check(false, "housing is installed"); Finish(); yield break; }
            if (System.Environment.GetCommandLineArgs().Contains("-sidneyNoNpcHouses")) { yield return Baseline(); Finish(); yield break; }
            // ---------------------------------------------------------------- the designs and the plan
            var designs = Housing.npcTypes;
            Check(designs.Count == 2 && designs.All(t => t != null && t.prefab) && designs.Select(t => t.prefab.name).OrderBy(n => n).SequenceEqual(new[] { "cozy_npc_0", "cozy_npc_1" }),
                "both NPC designs are installed (" + string.Join(", ", designs.Where(t => t != null).Select(t => t.id + " = " + (t.prefab ? t.prefab.name : "no model") + ", " + t.label)) + ")");
            Check(designs.All(t => Housing.Type(t.id) == null && Housing.plots.All(p => !p.types.Contains(t.id))), "the NPC designs are no player's house (never offered to build)");
            Check(designs.All(t => t.measured && t.colliders.Count > 3 && Mathf.Abs(t.PorchDepth - 2.92f) < 0.03f && t.Width <= 10.3f && t.BackDepth <= 8.9f),
                "the designs were measured from their models: the cottages' porch (2.92 m), within the buildable envelope (" + string.Join("; ", designs.Select(t => t.id + " " + t.Width.ToString("F2") + " x " + (t.BackDepth + t.PorchDepth).ToString("F2") + " m, " + t.colliders.Count + " boxes")) + ")");
            var plan = Housing.NpcPlan;
            var count = designs.ToDictionary(t => t.id, t => plan.Values.Count(v => v == t));
            Metric("NPC plan " + Housing.NpcSignature + ": " + plan.Count + " lots (" + string.Join(", ", count.Select(kv => kv.Key + " " + kv.Value)) + ") of " + Housing.plots.Count + " installed lots");
            Check(plan.Count > 100, "the NPC designs stand on most residential lots (" + plan.Count + ")");
            Check(count.Values.All(c => c >= plan.Count * 0.4f), "both designs are spread over the lots (" + string.Join(", ", count.Select(kv => kv.Key + " " + kv.Value)) + ")");
            Check(plan.All(kv => Housing.Plot(kv.Key) != null && Housing.Plot(kv.Key).npcTypes.Contains(kv.Value.id) && Housing.Plot(kv.Key).Fits(kv.Value)), "every planned design is one its lot offers and fits the lot");
            Check(Showcases.All(id => Housing.Plot(id) != null && !plan.ContainsKey(id) && Housing.Plot(id).existingHouse), "the showcase lots (House 1, 2, 3) keep their own houses: " + string.Join(", ", Showcases));
            var online = Housing.plots.Where(Housing.OnlinePlot).ToList();
            Check(online.All(p => plan.ContainsKey(p.id) || Showcases.Contains(p.id)), "every lot players can live on online has an NPC design, except the showcases (" + online.Count(p => plan.ContainsKey(p.id)) + " of " + online.Count + ")");
            // systematic spread: along each side of a street the designs alternate
            int neighbours = 0, same = 0;
            foreach (var p in plan.Keys.Select(Housing.Plot))
            {
                var next = plan.Keys.Select(Housing.Plot).Where(q => q != p && q.street == p.street && Mathf.Abs(Mathf.DeltaAngle(q.yaw, p.yaw)) < 5
                    && Mathf.Abs(Vector3.Dot(new Vector3(q.center.x - p.center.x, 0, q.center.y - p.center.y), p.Forward)) < 4
                    && Vector3.Dot(new Vector3(q.center.x - p.center.x, 0, q.center.y - p.center.y), p.Right) > 0.5f)
                    .OrderBy(q => Vector2.Distance(q.center, p.center)).FirstOrDefault();
                if (next == null || Vector2.Distance(next.center, p.center) > 25) continue;
                neighbours++; if (plan[next.id] == plan[p.id]) same++;
            }
            Check(neighbours > 50 && same <= neighbours / 10, "next-door NPC lots alternate the designs (" + (neighbours - same) + " of " + neighbours + " next-door pairs differ)");
            // the plan never depends on who lives where: take any number of lots and the other lots keep their designs
            var rng = new System.Random(7);
            var ids = plan.Keys.ToList(); bool stable = true;
            foreach (int taken in new[] { 0, 1, 2, 3, 8, 16, 32, ids.Count / 2, ids.Count - 1, ids.Count })
            {
                var occupied = new HashSet<string>(ids.OrderBy(_ => rng.Next()).Take(taken));
                var shown = ids.Where(id => !occupied.Contains(id)).ToDictionary(id => id, id => Housing.NpcType(Housing.Plot(id)));
                stable &= shown.Count == ids.Count - taken && shown.All(kv => kv.Value == plan[kv.Key]);
            }
            Check(stable, "with 0, 1, 2, 3, 8, 16, 32, half, all but one and all of the NPC lots taken by players, every other lot keeps its own design");
            Check(!string.IsNullOrEmpty(Housing.NpcSignature) && Housing.NpcSignature.StartsWith(plan.Count + "-"), "the plan digest players are checked with at the door: " + Housing.NpcSignature);

            // ---------------------------------------------------------------- a new life: lots open while choosing
            yield return Fresh("NPC houses");
            if (!Playing) { Check(false, "a new life starts"); Finish(); yield break; }
            Check(Housing.Neighborhood && !SidSave.State.neighborhoodPopulated && plan.Keys.All(id => Housing.NpcStanding(id) == null) && Housing.StandingHouseCount == 0,
                "a new life's lots stand open while it chooses (no NPC house, no town house)");
            Check(plan.Keys.All(id => !(Housing.Plot(id).existingHouse && Housing.Plot(id).existingHouse.activeSelf)), "no town house shows on an NPC lot");
            var me = SidPlayer.I.transform.position;
            var lot = plan.Keys.Select(Housing.Plot).Where(p => Housing.IsFree(p.id)).OrderBy(p => Vector2.Distance(p.center, new Vector2(me.x, me.z))).FirstOrDefault();
            Check(lot != null, "a free NPC lot to build on (" + lot?.id + ")");
            if (lot == null) { Finish(); yield break; }
            var watch = Stopwatch.StartNew();
            bool claimed = Housing.TestClaim(lot.id, "");
            watch.Stop();
            Check(claimed, "built our first house on " + lot.id + " (" + lot.label + ")");
            Metric("building the first house and filling the town took " + watch.ElapsedMilliseconds + " ms (one frame)");
            yield return Until(() => Housing.Mine != null && !Housing.Building);
            yield return new WaitForSecondsRealtime(1);
            TownChecks("first house built", lot);

            // ---------------------------------------------------------------- screenshots
            yield return Shots(lot);

            // ---------------------------------------------------------------- reload
            var before = plan.Keys.ToDictionary(id => id, id => Housing.NpcStanding(id)?.id);
            Game.SaveNow(false); Game.QuitToMenu(); yield return new WaitForSecondsRealtime(1);
            Game.Continue(); yield return Until(() => Playing && Housing.Mine != null); yield return new WaitForSecondsRealtime(1);
            Check(Housing.Mine != null && Housing.Mine.plot == lot, "our house is back on " + lot.id + " after a reload");
            Check(plan.Keys.All(id => Housing.NpcStanding(id)?.id == before[id]), "every NPC lot shows the same design after a reload");
            TownChecks("after a reload", lot);
            Check(SidSave.State.neighbors.All(n => n.type != null && Housing.NpcDesign(n.type) == null), "the save never records an NPC design (neighbours keep their own entries)");

            // ---------------------------------------------------------------- an older save (before the neighbourhood)
            if (Game.Started) { Game.QuitToMenu(); yield return new WaitForSecondsRealtime(.8f); }
            var legacy = new SidState { schema = 3, coins = 777 };
            SidSave.State = legacy; SidSave.Save();
            Game.Continue(); yield return Until(() => Playing, 30); yield return new WaitForSecondsRealtime(1);
            // (an older save has no neighbourhood: the lots with a town house of their own have residents, the vacant lots stand open)
            var resident = plan.Where(kv => Housing.Plot(kv.Key).existingHouse).ToList();
            Check(!Housing.Neighborhood && resident.Count > 0 && resident.All(kv => Housing.NpcStanding(kv.Key) == kv.Value && !Housing.Plot(kv.Key).existingHouse.activeSelf),
                "an older save shows the NPC designs on every NPC lot that had a town house (" + resident.Count(kv => Housing.NpcStanding(kv.Key) == kv.Value) + " of " + resident.Count + "), not the town houses");
            Check(Housing.plots.Where(p => p.existingHouse && !plan.ContainsKey(p.id)).All(p => p.existingHouse.activeSelf), "an older save keeps the other lots' own town houses (showcases)");
            Check(errors == 0, "no Unity errors or exceptions during the tour");
            Finish();
        }

        /// <summary>The town once a house stands: every free NPC lot shows its design and nothing else, inside its lot, on
        /// the ground, solid, carved out of the navmesh, overlapping no other house; our own lot only our house.</summary>
        void TownChecks(string when, SidHousePlot mine)
        {
            var plan = Housing.NpcPlan;
            var shown = plan.Where(kv => kv.Key != mine.id).ToList();
            Check(shown.All(kv => Housing.NpcStanding(kv.Key) == kv.Value), when + ": every other NPC lot shows its planned design (" + shown.Count(kv => Housing.NpcStanding(kv.Key) == kv.Value) + " of " + shown.Count + ")");
            Check(plan.Keys.All(id => !Housing.Plot(id).existingHouse || !Housing.Plot(id).existingHouse.activeSelf), when + ": no town house shows on an NPC lot (no lot shows two houses)");
            Check(Housing.NpcStanding(mine.id) == null && Housing.Mine != null && Housing.Mine.plot == mine && Housing.Mine.root.activeInHierarchy, when + ": our own lot shows only our house");
            var runtime = Housing.transform.Find("Housing (runtime)");
            var roots = runtime.Cast<Transform>().Where(t => t.gameObject.activeSelf && t.name.StartsWith(SidHousing.NpcHousePrefix, System.StringComparison.Ordinal)).ToList();
            var standing = shown.Select(kv => Housing.StandingRoot(kv.Key)).Where(go => go).Select(go => go.transform).ToList();
            Check(roots.Count == shown.Count && standing.Distinct().Count() == shown.Count && roots.All(standing.Contains), when + ": one NPC house per lot, none twice (" + roots.Count + " standing)");
            Check(Showcases.All(id => Housing.Plot(id).existingHouse.activeSelf || Housing.CoveredBy(Housing.Plot(id)) != null), when + ": the showcase houses stand");
            Check(Housing.PlotIds.All(Housing.HouseStands), when + ": no lot looks empty");
            // geometry, per house
            int outside = 0, floating = 0, solid = 0, carved = 0; var floaters = new List<string>();
            var boxes = new List<(string id, Vector3 c, Vector3 half, Quaternion q)>();
            float worst = 0; string worstId = "";
            foreach (var kv in shown)
            {
                var p = Housing.Plot(kv.Key); var t = kv.Value; var root = Housing.StandingRoot(p.id);
                if (!root) continue;
                // the model's own meshes (its foundations and path are the lot's), corner by corner, in the lot's frame
                var model = root.transform.Find(t.prefab.name);
                foreach (var mf in (model ? model : root.transform).GetComponentsInChildren<MeshFilter>())
                {
                    if (!mf.sharedMesh) continue; var b = mf.sharedMesh.bounds;
                    for (int k = 0; k < 8; k++)
                    {
                        var w = mf.transform.TransformPoint(new Vector3((k & 1) == 0 ? b.min.x : b.max.x, (k & 2) == 0 ? b.min.y : b.max.y, (k & 4) == 0 ? b.min.z : b.max.z));
                        var l = p.Local(w);
                        float over = Mathf.Max(Mathf.Abs(l.x) - p.size.x / 2, Mathf.Abs(l.y) - p.size.y / 2);
                        if (over > worst) { worst = over; worstId = p.id; }
                    }
                }
                var support = SidHouseGrounding.Measure(p, t);
                if (Mathf.Abs(root.transform.position.y - support.baseY) > 0.005f || !support.fits) { floating++; floaters.Add(p.id + " " + (root.transform.position.y - support.baseY).ToString("+0.000;-0.000") + " m"); }
                if (root.GetComponentsInChildren<BoxCollider>().Length >= t.colliders.Count) solid++;
                var ob = root.GetComponent<NavMeshObstacle>(); if (ob && ob.carving && ob.enabled) carved++;
                var c = root.transform.position + root.transform.rotation * new Vector3((t.boundsMin.x + t.boundsMax.x) / 2, 0, (t.boundsMin.z + t.boundsMax.z) / 2);
                boxes.Add((p.id, c, new Vector3((t.boundsMax.x - t.boundsMin.x) / 2, 1, (t.boundsMax.z - t.boundsMin.z) / 2), root.transform.rotation));
            }
            outside = worst > 0.02f ? 1 : 0;
            Check(outside == 0, when + ": every NPC house stands inside its lot (worst corner " + worst.ToString("F2") + " m past the edge" + (worstId.Length > 0 ? ", " + worstId : "") + ")");
            Check(floating == 0, when + ": every NPC house sits on its measured ground with full foundations (" + floating + " not" + (floaters.Count > 0 ? ": " + string.Join(", ", floaters.Take(8)) : "") + ")");
            Check(solid == shown.Count && carved == shown.Count, when + ": every NPC house is solid and carved out of the navmesh (" + solid + " solid, " + carved + " carved of " + shown.Count + ")");
            // overlaps: against each other, our house and the showcase houses (oriented boxes on the ground)
            var others = new List<(string id, Vector3 c, Vector3 half, Quaternion q)>();
            if (Housing.Mine != null)
            {
                var t = Housing.Mine.type; var r = Housing.Mine.root.transform;
                others.Add(("our house", r.position + r.rotation * new Vector3((t.boundsMin.x + t.boundsMax.x) / 2, 0, (t.boundsMin.z + t.boundsMax.z) / 2), new Vector3((t.boundsMax.x - t.boundsMin.x) / 2, 1, (t.boundsMax.z - t.boundsMin.z) / 2), r.rotation));
            }
            foreach (var id in Showcases)
            {
                var go = Housing.Plot(id)?.existingHouse; if (!go || !go.activeInHierarchy) continue;
                var bb = new Bounds(go.transform.position, Vector3.zero); bool any = false;
                foreach (var mf in go.GetComponentsInChildren<MeshFilter>())
                {
                    if (!mf.sharedMesh || mf.transform != go.transform && mf.transform.parent != go.transform) continue;
                    var b = mf.sharedMesh.bounds;
                    for (int k = 0; k < 8; k++) { var w = go.transform.InverseTransformPoint(mf.transform.TransformPoint(new Vector3((k & 1) == 0 ? b.min.x : b.max.x, 0, (k & 4) == 0 ? b.min.z : b.max.z))); if (!any) { bb = new Bounds(w, Vector3.zero); any = true; } else bb.Encapsulate(w); }
                }
                others.Add(("showcase " + id, go.transform.TransformPoint(bb.center), new Vector3(bb.extents.x, 1, bb.extents.z), go.transform.rotation));
            }
            int overlaps = 0; var named = new List<string>();
            for (int i = 0; i < boxes.Count; i++)
            {
                for (int j = i + 1; j < boxes.Count; j++) if (Depth(boxes[i], boxes[j]) > 0.05f) { overlaps++; named.Add(boxes[i].id + "/" + boxes[j].id); }
                foreach (var o in others) if (Depth(boxes[i], o) > 0.05f) { overlaps++; named.Add(boxes[i].id + "/" + o.id); }
            }
            Check(overlaps == 0, when + ": no NPC house overlaps another house (" + boxes.Count + " NPC houses against each other, our house and the showcases)" + (named.Count > 0 ? ": " + string.Join(", ", named.Take(6)) : ""));
        }

        static float Depth((string id, Vector3 c, Vector3 half, Quaternion q) a, (string id, Vector3 c, Vector3 half, Quaternion q) b)
        {
            Vector2 Ax(Quaternion q, Vector3 v) { var w = q * v; return new Vector2(w.x, w.z).normalized; }
            var aa = new[] { Ax(a.q, Vector3.right), Ax(a.q, Vector3.forward) }; var ba = new[] { Ax(b.q, Vector3.right), Ax(b.q, Vector3.forward) };
            var d = new Vector2(b.c.x - a.c.x, b.c.z - a.c.z); float depth = float.MaxValue;
            foreach (var axis in aa.Concat(ba))
            {
                float ra = a.half.x * Mathf.Abs(Vector2.Dot(aa[0], axis)) + a.half.z * Mathf.Abs(Vector2.Dot(aa[1], axis));
                float rb = b.half.x * Mathf.Abs(Vector2.Dot(ba[0], axis)) + b.half.z * Mathf.Abs(Vector2.Dot(ba[1], axis));
                depth = Mathf.Min(depth, ra + rb - Mathf.Abs(Vector2.Dot(d, axis)));
            }
            return depth;
        }

        /// <summary>A street of NPC houses, each design close up (front three-quarters and back), the lot we built on, and
        /// a frame-time sample over the street.</summary>
        IEnumerator Shots(SidHousePlot mine)
        {
            var plan = Housing.NpcPlan;
            // a row of at least four NPC lots side by side, best with our house in it
            var lots = plan.Keys.Select(Housing.Plot).ToList();
            SidHousePlot RowStart(SidHousePlot p)
            {
                var row = lots.Where(q => q.street == p.street && Mathf.Abs(Mathf.DeltaAngle(q.yaw, p.yaw)) < 5 && Mathf.Abs(Vector3.Dot(new Vector3(q.center.x - p.center.x, 0, q.center.y - p.center.y), p.Forward)) < 4).ToList();
                return row.Count >= 4 ? p : null;
            }
            var street = RowStart(mine) ?? lots.FirstOrDefault(p => RowStart(p) != null) ?? mine;
            var f = street.Forward; var r = street.Right;
            var c = street.World(0, 0);
            yield return Shot("01-street", c + f * (street.size.y / 2 + 9) + r * 16 + Vector3.up * 7, c - r * 6 + Vector3.up * 2.5f, 55);
            yield return Shot("02-street-other-way", c + f * (street.size.y / 2 + 9) - r * 16 + Vector3.up * 7, c + r * 6 + Vector3.up * 2.5f, 55);
            foreach (var t in Housing.npcTypes)
            {
                var p = lots.Where(q => plan[q.id] == t && Housing.NpcStanding(q.id) == t).OrderBy(q => Vector2.Distance(q.center, mine.center)).FirstOrDefault();
                if (p == null) continue;
                var root = Housing.StandingRoot(p.id).transform;
                var front = root.position + root.forward * 2.5f + Vector3.up * 2.2f;
                yield return Shot("10-" + t.id + "-front", root.position + root.forward * 15f + Vector3.up * 2.6f, front, 45);
                yield return Shot("11-" + t.id + "-three-quarter", root.position + root.forward * 11f + root.right * 9f + Vector3.up * 5f, root.position - root.forward * 3f + Vector3.up * 2f, 50);
                yield return Shot("12-" + t.id + "-back", root.position - root.forward * 20f - root.right * 3f + Vector3.up * 4f, root.position - root.forward * 4f + Vector3.up * 2f, 50);
                yield return Shot("13-" + t.id + "-side", root.position + root.right * 16f - root.forward * 2f + Vector3.up * 3f, root.position - root.forward * 3f + Vector3.up * 2f, 45);
                // close up under the entry, looking up at its arch (where surfaces sharing a place would flicker)
                yield return Shot("14-" + t.id + "-entry-close", root.position + root.forward * 4.2f + root.right * 0.6f + Vector3.up * 1.5f, root.position + root.forward * 1.2f + Vector3.up * 3.0f, 60);
                yield return Shot("15-" + t.id + "-side-close", root.position + root.right * 9f + root.forward * 3f + Vector3.up * 2f, root.position + root.right * 3f - root.forward * 2f + Vector3.up * 3f, 55);
            }
            var m = mine.World(0, 0);
            yield return Shot("20-our-lot", m + mine.Forward * (mine.size.y / 2 + 10) + mine.Right * 10 + Vector3.up * 6, m + Vector3.up * 2, 55);
            yield return Shot("21-overview", m + mine.Forward * 40 + Vector3.up * 45, m - mine.Forward * 10, 55);
            yield return FrameTimes(mine);
        }

        /// <summary>Frame times from three fixed views of the lot we built on and its street (the same views with and
        /// without the NPC houses: -sidneyNoNpcHouses), after the town has settled.</summary>
        IEnumerator FrameTimes(SidHousePlot mine)
        {
            yield return new WaitForSecondsRealtime(5);
            var m = mine.World(0, 0); var f = mine.Forward; var r = mine.Right;
            var views = new[] { ("street", m + f * (mine.size.y / 2 + 9) + r * 16 + Vector3.up * 7, m - r * 6 + Vector3.up * 2.5f),
                                ("overview", m + f * 40 + Vector3.up * 45, m - f * 10),
                                ("eye level", m + f * (mine.size.y / 2 + 5) - r * 4 + Vector3.up * 1.7f, m - r * 30 + Vector3.up * 1.5f) };
            foreach (var (name, from, at) in views)
            {
                SidCamera.I.Shot(from, at, 55);
                yield return new WaitForSecondsRealtime(2);
                var times = new List<float>();
                for (int i = 0; i < 240; i++) { yield return null; times.Add(Time.unscaledDeltaTime * 1000f); }
                times.Sort();
                Metric("frame time " + name + (System.Environment.GetCommandLineArgs().Contains("-sidneyNoNpcHouses") ? " (baseline: town houses, no NPC designs)" : " (NPC houses)")
                    + ": mean " + times.Average().ToString("F1") + " ms, median " + times[times.Count / 2].ToString("F1") + " ms, p95 " + times[(int)(times.Count * 0.95f)].ToString("F1") + " ms ("
                    + Screen.width + "x" + Screen.height + ", quality " + QualitySettings.GetQualityLevel() + ", " + UnityEngine.Rendering.OnDemandRendering.renderFrameInterval + ")");
            }
            SidCamera.I.mode = SidCamera.CamMode.Follow; SidCamera.I.Snap();
        }

        /// <summary>-sidneyNoNpcHouses: the same new life, the same first house (P8, or the nearest free lot) and the same
        /// frame-time views with the town's own houses instead of the NPC designs.</summary>
        IEnumerator Baseline()
        {
            yield return Fresh("NPC baseline");
            var lot = Housing.Plot("P8") ?? Housing.plots.FirstOrDefault(p => Housing.IsFree(p.id));
            var watch = Stopwatch.StartNew();
            bool claimed = lot != null && Housing.TestClaim(lot.id, "");
            watch.Stop();
            Check(claimed && Housing.NpcPlan.Count == 0, "baseline: built on " + lot?.id + " with no NPC designs");
            Metric("baseline: building the first house and filling the town took " + watch.ElapsedMilliseconds + " ms (one frame)");
            yield return Until(() => Housing.Mine != null && !Housing.Building);
            yield return FrameTimes(lot);
        }
    }
}
