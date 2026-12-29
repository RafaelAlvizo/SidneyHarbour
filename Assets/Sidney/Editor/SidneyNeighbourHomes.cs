using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using SidneyHarbor.Game;
using Object = UnityEngine.Object;

namespace SidneyHarbor.EditorTools
{
    /// <summary>Beacon Avenue consolidation (Nov 2026, Reports/Sidney/BeaconConsolidation): Sidney Harbour's shops stand on
    /// Beacon Avenue only, and every storefront that stood off it is a neighbour's home now.
    ///
    /// The data: sidney_cozy.json "homes" (Tools/art_scripts/town/plan_neighbour_homes.py; plan_town.py runs it too): each
    /// home is an NPC design (sidney_plots.json "npcTypes": Garden Cottage cozy_npc_0, Harbour Townhouse cozy_npc_1) on a lot
    /// of its own, a rectangle from the back of the pavement, 17 m deep, with the porch 3 m behind the lot front (BLD-3).
    /// The waterfront lots are layout colliders with "open" (SidneyRebuild cuts the old apartment block out and builds
    /// nothing) and "homes" (the planner puts the homes there).
    ///
    /// The producer, <see cref="Build"/>, run by SidneyCozyTown.Build: the kit building at its own size under "Cozy
    /// buildings" (the same box a cozy building gets; SidneyPolish's kit collision follows), a lawn on a paved lot, a paved
    /// front path from the pavement to the porch steps, and hedges along every lot line (one hedge where two lots share a
    /// line), open for a 1.4 m gate in line with the door (GATE-1).  Nobody can buy or enter these houses: they are no
    /// housing plots (SidneyHousing only makes plots of cozy_house / cozy_cottage kits north of Sidney Avenue and south of
    /// Bevan Avenue).  <see cref="Install"/> does the same on the saved scene; <see cref="Check"/> measures the rules.</summary>
    public static class SidneyNeighbourHomes
    {
        public const string YardsRoot = "Neighbour home yards";
        public const float GateWidth = 1.4f, PathWidth = 1.4f, Setback = 3.0f;
        const string CozyDir = "Assets/Sidney/Town/Cozy/";
        const string ReportDir = "Reports/Sidney/BeaconConsolidation";
        public static readonly List<string> Log = new List<string>();
        static readonly int GroundMask = ~((1 << 2) | (1 << 4));

        public class Home
        {
            public string id, type, street, was; public Vector3 pos; public float yaw;
            public Vector2 lotC, lotS; public float lotYaw;
            public Quaternion Rot => Quaternion.Euler(0, lotYaw, 0);
            public Vector3 Fwd => Rot * Vector3.forward;
            public Vector3 Right => Rot * Vector3.right;
            /// <summary>A point of the lot (x along the street, z towards it; 0 the lot's middle).</summary>
            public Vector3 L(float x, float z) => new Vector3(lotC.x, 0, lotC.y) + Rot * new Vector3(x, 0, z);
            public float FrontZ => lotS.y / 2;
        }

        public static List<Home> ReadHomes(Dictionary<string, object> data)
        {
            var list = new List<Home>();
            foreach (var o in data.L("homes") ?? new List<object>())
            {
                var h = (Dictionary<string, object>)o; var lot = h.D("lot");
                list.Add(new Home
                {
                    id = h.S("id"), type = h.S("type"), street = h.S("street"), was = h.S("was"), pos = h.V3("pos"), yaw = h.F("yaw"),
                    lotC = SidneyJson.ToV2(lot.L("c")), lotS = SidneyJson.ToV2(lot.L("s")), lotYaw = lot.F("yaw"),
                });
            }
            return list;
        }

        static Dictionary<string, Dictionary<string, object>> metaCache;
        static Dictionary<string, object> Meta(string id)
        {
            if (metaCache == null)
            {
                metaCache = new Dictionary<string, Dictionary<string, object>>();
                var ta = AssetDatabase.LoadAssetAtPath<TextAsset>("Assets/Sidney/Resources/sidney_buildings_meta.json");
                foreach (var kv in (Dictionary<string, object>)SidneyJson.Parse(ta.text)) if (kv.Value is Dictionary<string, object> m) metaCache[kv.Key] = m;
            }
            return metaCache.TryGetValue(id, out var r) ? r : null;
        }

        static float Ground(Vector3 p) => SidneyCozyTown.GroundOnly(p.x, p.z, 0.15f);

        // ================================================================================================ producer
        /// <summary>The homes, their yards and hedges, from sidney_cozy.json "homes".  buildings: the "Cozy buildings" parent.</summary>
        public static List<SidNeighbourHome> Build(Transform cozy, Transform buildings, List<Home> selected = null)
        {
            Log.Clear(); metaCache = null;
            var made = new List<SidNeighbourHome>();
            if (SidneyCozyTown.Data == null || !buildings) { Log.Add("no cozy data or no Cozy buildings: no homes"); return made; }
            var homes = selected ?? ReadHomes(SidneyCozyTown.Data);
            if (homes.Count == 0) { Log.Add("no homes in sidney_cozy.json"); return made; }
            var yards = cozy.Find(YardsRoot);
            if (!yards) { yards = new GameObject(YardsRoot).transform; yards.SetParent(cozy, false); }
            var grass = SidneyCozyTown.Mat("M_Grass"); var curb = SidneyCozyTown.Mat("M_ConcreteSmooth"); var paving = SidneyCozyTown.Mat("M_Pavers");
            foreach (var id in homes.Select(h => h.id).Distinct()) SidneyRebuild.RemapToShared(CozyDir + id + ".fbx");
            var hedgeLines = new List<(Vector3 a, Vector3 b, SidNeighbourYard yard)>();
            var gates = new List<(Vector3 c, Vector3 dir)>();
            int lawns = 0;
            for (int i = 0; i < homes.Count; i++)
            {
                var h = homes[i];
                var m = Meta(h.id); var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(CozyDir + h.id + ".fbx");
                if (m == null || !prefab) { Log.Add("REVIEW home " + i + " names " + h.id + ", which has no model or meta"); continue; }
                float w = m.F("w"), d = m.F("d"), ht = m.F("h"), porch = m.F("porch"), back = m.F("back", d);
                var rot = Quaternion.Euler(0, h.yaw, 0); var fwd = rot * Vector3.forward; var right = rot * Vector3.right;
                // on the ground under its walls: the highest of their corners, so no corner sinks (SidHouseGrounding does the same)
                float y = float.NegativeInfinity;
                foreach (var q in new[] { new Vector2(-w / 2, 0), new Vector2(w / 2, 0), new Vector2(-w / 2, -back), new Vector2(w / 2, -back), new Vector2(0, porch) })
                    y = Mathf.Max(y, Ground(h.pos + right * q.x + fwd * q.y));
                var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab); go.name = h.id;
                go.transform.SetParent(buildings, false);
                go.transform.SetPositionAndRotation(new Vector3(h.pos.x, y, h.pos.z), rot);
                go.transform.localScale = Vector3.one;
                foreach (var c in go.GetComponentsInChildren<Collider>(true)) Object.DestroyImmediate(c);
                // the box every cozy building gets (SidneyCozyTown.Buildings); SidneyPolish's kit collision adds the exact mesh
                var box = go.AddComponent<BoxCollider>(); box.center = new Vector3(0, ht / 2, -d / 2); box.size = new Vector3(w, ht, d);
                foreach (var r in go.GetComponentsInChildren<MeshRenderer>()) { r.shadowCastingMode = ShadowCastingMode.On; r.reflectionProbeUsage = ReflectionProbeUsage.Off; }
                foreach (var t in go.GetComponentsInChildren<Transform>(true))
                    GameObjectUtility.SetStaticEditorFlags(t.gameObject, StaticEditorFlags.BatchingStatic | StaticEditorFlags.OccludeeStatic | StaticEditorFlags.OccluderStatic);
                var home = go.AddComponent<SidNeighbourHome>();
                home.street = h.street; home.design = h.type; home.was = h.was;
                home.lotCenter = h.lotC; home.lotSize = h.lotS; home.lotYaw = h.lotYaw; home.gateWidth = GateWidth;
                float stepsX = m.F("stepsX");
                var gate = h.L(stepsX, h.FrontZ); gate.y = Ground(gate); home.gate = gate;
                var steps = h.pos + right * stepsX + fwd * porch; steps.y = Ground(steps); home.steps = steps;
                made.Add(home);

                // ---- the yard
                var yard = new GameObject("Yard " + i + " (" + h.street + ")").transform; yard.SetParent(yards, false);
                var owner = yard.gameObject.AddComponent<SidNeighbourYard>(); owner.home = home;
                float W = h.lotS.x, D = h.lotS.y, front = h.FrontZ;
                // the porch steps in the lot's frame (the house stands in the middle of the lot's width, facing its front)
                var stepsLocal = Quaternion.Euler(0, -h.lotYaw, 0) * (steps - new Vector3(h.lotC.x, steps.y, h.lotC.y));
                var pivotLocal = Quaternion.Euler(0, -h.lotYaw, 0) * (h.pos - new Vector3(h.lotC.x, h.pos.y, h.lotC.y));
                float px = stepsLocal.x;
                // a lawn where the lot is paved ground (the downtown blocks were paved right through): the front path stays paving
                bool paved = SidneySurface.ClassAt(h.L(0, 0)) == SidneySurface.Pave;
                if (paved)
                {
                    float e = 0.05f;
                    Lawn(yard, h, -W / 2 + e, px - PathWidth / 2, -D / 2 + e, front - e, grass, curb);
                    Lawn(yard, h, px + PathWidth / 2, W / 2 - e, -D / 2 + e, front - e, grass, curb);
                    Lawn(yard, h, px - PathWidth / 2, px + PathWidth / 2, -D / 2 + e, pivotLocal.z + 0.1f, grass, curb);
                    lawns += 3;
                }
                // the front path: pavers from the foot of the steps out to the pavement (on through the verge or the lawn in front
                // of the lot, until the street's own paving: SidneySurface)
                float reach = 0;
                for (float s = 0; s <= 2.5f; s += 0.25f)
                {
                    var c = SidneySurface.ClassAt(h.L(px, front + s + 0.1f));
                    reach = s;
                    if (c == SidneySurface.Pave || c == SidneySurface.Road || c == SidneySurface.Kerb || c == SidneySurface.Round) break;
                }
                float z0 = stepsLocal.z, z1 = front + reach;
                var path = GameObject.CreatePrimitive(PrimitiveType.Cube); path.name = "Front path"; path.transform.SetParent(yard, false);
                var pc = h.L(px, (z0 + z1) / 2); pc.y = Mathf.Max(Ground(h.L(px, z0)), Ground(h.L(px, z1))) + 0.015f;
                path.transform.SetPositionAndRotation(pc, h.Rot); path.transform.localScale = new Vector3(PathWidth, 0.03f, Mathf.Max(0.1f, z1 - z0));
                path.GetComponent<Renderer>().sharedMaterial = paving;
                Object.DestroyImmediate(path.GetComponent<Collider>());
                Static(path);
                // the lot lines: the front (with the gate in line with the door), the two sides and the back
                hedgeLines.Add((h.L(-W / 2, front), h.L(W / 2, front), owner));
                hedgeLines.Add((h.L(-W / 2, -D / 2), h.L(-W / 2, front), owner));
                hedgeLines.Add((h.L(W / 2, -D / 2), h.L(W / 2, front), owner));
                hedgeLines.Add((h.L(-W / 2, -D / 2), h.L(W / 2, -D / 2), owner));
                gates.Add((h.L(px, front), h.Right));
            }
            Physics.SyncTransforms();
            int pieces = Hedges(hedgeLines, gates, made, out int carved);
            Log.Add("neighbour homes: " + made.Count + " (" + string.Join(", ", made.GroupBy(x => x.street).OrderBy(g => g.Key).Select(g => g.Key + " " + g.Count())) + "); "
                + lawns + " lawns, " + made.Count + " front paths, " + pieces + " hedge runs, " + carved + " hedge gaps left round things that stand on a lot line");
            foreach (var l in Log) Debug.Log("SIDNEY_HOMES " + l);
            return made;
        }

        internal static void FinishCollision(IEnumerable<SidNeighbourHome> homes)
        {
            foreach (var home in homes)
            {
                var go = home.gameObject;
                SidneyScenePolish.RepairKit(go.transform);
                foreach (var mf in go.GetComponentsInChildren<MeshFilter>(true).Where(m => m.sharedMesh && m.name != SidHouseGrounding.ApproachName
                    && Enumerable.Range(0, m.sharedMesh.subMeshCount).Any(i => m.sharedMesh.GetIndexCount(i) >= 3)))
                    mf.gameObject.AddComponent<MeshCollider>().sharedMesh = SidneyMeshRepair.CollisionMesh(mf);
                var box = go.GetComponent<BoxCollider>();
                if (box) { var s = box.size; box.size = new Vector3(Mathf.Max(1, s.x - 1.2f), s.y * 0.6f, Mathf.Max(1, s.z - 1.2f)); box.center = new Vector3(box.center.x, box.size.y / 2, box.center.z); }
            }
        }

        static void Static(GameObject g) { foreach (var t in g.GetComponentsInChildren<Transform>(true)) GameObjectUtility.SetStaticEditorFlags(t.gameObject, StaticEditorFlags.BatchingStatic | StaticEditorFlags.OccludeeStatic); }

        /// <summary>A lawn on the lot (x0..x1 along the street, z0..z1 towards it), raised 0.12 m with a concrete edge, as the
        /// pocket gardens are (SidneyCozyTown.Gardens).</summary>
        static void Lawn(Transform yard, Home h, float x0, float x1, float z0, float z1, Material grass, Material curb)
        {
            if (x1 - x0 < 0.2f || z1 - z0 < 0.2f) return;
            var c = h.L((x0 + x1) / 2, (z0 + z1) / 2);
            float y = Ground(c);
            var lawn = GameObject.CreatePrimitive(PrimitiveType.Cube); lawn.name = "Lawn"; lawn.transform.SetParent(yard, false);
            lawn.transform.SetPositionAndRotation(new Vector3(c.x, y + 0.06f, c.z), h.Rot); lawn.transform.localScale = new Vector3(x1 - x0 - 0.2f, 0.12f, z1 - z0 - 0.2f);
            lawn.GetComponent<Renderer>().sharedMaterial = grass;
            var edge = GameObject.CreatePrimitive(PrimitiveType.Cube); edge.name = "Lawn edge"; edge.transform.SetParent(yard, false);
            edge.transform.SetPositionAndRotation(new Vector3(c.x, y + 0.05f, c.z), h.Rot); edge.transform.localScale = new Vector3(x1 - x0, 0.1f, z1 - z0);
            edge.GetComponent<Renderer>().sharedMaterial = curb;
            Object.DestroyImmediate(edge.GetComponent<Collider>());
            Static(lawn); Static(edge);
        }

        /// <summary>The hedges: every lot line once (two lots sharing a line share one hedge; a lot's front and its corner
        /// neighbour's side along the same street make one run), with the gates left open.  A run stops 0.3 m short of anything
        /// that already stands on its line (a lamp, a tree, a sign post) and goes on beyond it (FEN-5: never through it).</summary>
        static int Hedges(List<(Vector3 a, Vector3 b, SidNeighbourYard yard)> lines, List<(Vector3 c, Vector3 dir)> gates, List<SidNeighbourHome> homes, out int carved)
        {
            carved = 0;
            // the lots' lines run along x or z (their yaw is a multiple of 90): group them by the line they lie on
            // (lines within 5 cm of each other are one line: two lots' shared side is computed from each lot's own frame)
            var groups = new Dictionary<(bool alongX, int key), List<(float u0, float u1, SidNeighbourYard yard)>>();
            var lineAt = new Dictionary<(bool alongX, int key), float>();
            foreach (var (a, b, yard) in lines.OrderBy(l => Mathf.Abs(l.b.x - l.a.x) > Mathf.Abs(l.b.z - l.a.z) ? (l.a.z + l.b.z) / 2 : (l.a.x + l.b.x) / 2))
            {
                bool alongX = Mathf.Abs(b.x - a.x) > Mathf.Abs(b.z - a.z);
                float line = alongX ? (a.z + b.z) / 2 : (a.x + b.x) / 2;
                var key = lineAt.Where(kv => kv.Key.alongX == alongX && Mathf.Abs(kv.Value - line) < 0.05f).Select(kv => kv.Key).DefaultIfEmpty((alongX, lineAt.Count)).First();
                if (!lineAt.ContainsKey(key)) lineAt[key] = line;
                float u0 = alongX ? Mathf.Min(a.x, b.x) : Mathf.Min(a.z, b.z), u1 = alongX ? Mathf.Max(a.x, b.x) : Mathf.Max(a.z, b.z);
                if (!groups.TryGetValue(key, out var list)) groups[key] = list = new List<(float, float, SidNeighbourYard)>();
                list.Add((u0, u1, yard));
            }
            var prefabPath = SidneyTownBuilder.PrefabPath(new Dictionary<string, object> { { "id", "hedge" } });
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
            if (!prefab) { Log.Add("REVIEW no hedge model at " + prefabPath + ": no hedges"); return 0; }
            int pieces = 0;
            foreach (var kv in groups.OrderBy(k => k.Key.alongX).ThenBy(k => k.Key.key))
            {
                bool alongX = kv.Key.alongX; float line = lineAt[kv.Key];
                // the union of the runs on this line
                var runs = new List<(float u0, float u1, SidNeighbourYard yard)>();
                foreach (var r in kv.Value.OrderBy(r => r.u0))
                {
                    if (runs.Count > 0 && r.u0 <= runs[runs.Count - 1].u1 + 0.05f) { var last = runs[runs.Count - 1]; runs[runs.Count - 1] = (last.u0, Mathf.Max(last.u1, r.u1), last.yard); }
                    else runs.Add(r);
                }
                // the gates on this line
                var cuts = new List<(float u0, float u1)>();
                foreach (var (c, dir) in gates)
                {
                    float off = alongX ? c.z : c.x; if (Mathf.Abs(off - line) > 0.05f) continue;
                    if (alongX != Mathf.Abs(dir.x) > Mathf.Abs(dir.z)) continue;
                    float u = alongX ? c.x : c.z; cuts.Add((u - GateWidth / 2, u + GateWidth / 2));
                }
                Vector3 At(float u) => alongX ? new Vector3(u, 0, line) : new Vector3(line, 0, u);
                // anything that stands on the line already: a gap round it (0.3 m clear)
                foreach (var (u0, u1, _) in runs)
                {
                    var mid = At((u0 + u1) / 2); float len = u1 - u0;
                    var half = alongX ? new Vector3(len / 2, 0.5f, 0.45f) : new Vector3(0.45f, 0.5f, len / 2);
                    foreach (var col in Physics.OverlapBox(mid + Vector3.up * (Ground(mid) + 0.7f), half, Quaternion.identity, GroundMask, QueryTriggerInteraction.Ignore))
                    {
                        if (SidneyScenePolish.IsGround(col) || col.GetComponentInParent<SidNeighbourYard>() || col.GetComponentInParent<SidNeighbourHome>()) continue;
                        if (SidneyRebuild.InKit(col.transform)) { Log.Add("  REVIEW the lot line " + (alongX ? "z " : "x ") + line.ToString("F2") + " touches the building " + Name(col) + ": hedge kept"); continue; }
                        if (col.name == "Lawn" || col.name.StartsWith("Lawn") || col.transform.name == "Lawn") continue;
                        if (col.GetComponentInParent<SidNPC>() || col.GetComponentInParent<SidWalker>()) continue;
                        var bb = col.bounds; if (bb.size.y < 0.35f) continue;            // kerbs, steps, low edging: a hedge stands over them
                        float b0 = alongX ? bb.min.x : bb.min.z, b1 = alongX ? bb.max.x : bb.max.z;
                        cuts.Add((b0 - 0.3f, b1 + 0.3f)); carved++;
                        Log.Add("  hedge gap on the lot line " + (alongX ? "z " : "x ") + line.ToString("F2") + " round " + Name(col) + " at " + bb.center.ToString("F1"));
                    }
                }
                foreach (var (u0, u1, yard) in runs)
                {
                    var spans = new List<(float, float)> { (u0, u1) };
                    foreach (var (c0, c1) in cuts)
                    {
                        var next = new List<(float, float)>();
                        foreach (var (s0, s1) in spans)
                        {
                            if (c1 <= s0 || c0 >= s1) { next.Add((s0, s1)); continue; }
                            if (c0 > s0) next.Add((s0, c0));
                            if (c1 < s1) next.Add((c1, s1));
                        }
                        spans = next;
                    }
                    foreach (var (s0, s1) in spans)
                    {
                        if (s1 - s0 < 0.6f) continue;
                        var mid = At((s0 + s1) / 2); mid.y = Ground(mid);
                        var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab); go.name = "hedge";
                        go.transform.SetParent(yard.transform, false);
                        go.transform.SetPositionAndRotation(mid, Quaternion.Euler(0, alongX ? 0 : 90, 0));
                        go.transform.localScale = new Vector3(s1 - s0, 1, 1);
                        SidneyTownBuilder.Configure(go, "hedge", new Dictionary<string, object> { { "id", "hedge" }, { "length", (double)(s1 - s0) } });
                        pieces++;
                    }
                }
            }
            return pieces;
        }

        static string Name(Component c) { var t = c.transform; var s = t.name; if (t.parent) s = t.parent.name + "/" + s; return s; }

        // ================================================================================================ saved scene
        /// <summary>The consolidation on the saved scene, without a rebuild (a rebuild would strip every pass that came
        /// after the build: housing, landscaping, the venues).  In order: the waterfront lots' apartment blocks go
        /// (SidneyRebuild.RunBuildingsUpdate: their "open" lots, the same cut a build makes); every shop-house goes; the
        /// pocket gardens and their string lights are drawn again from the data, and their dressing moves with them
        /// (prop-moves.json, written by the planner); the town dressing standing on a home's lot or front path goes; the
        /// homes, yards and hedges are built (<see cref="Build"/>) with the kit collision a build gives them; the navmesh
        /// and the map are made again.  Idempotent: a second run finds no shop-house, rebuilds the same homes and moves
        /// nothing.  Then PlayerOnly.</summary>
        [MenuItem("Sidney Harbor/Beacon Avenue consolidation/Install on the saved scene")]
        public static void Install()
        {
            var log = new List<string> { "SidneyNeighbourHomes.Install " + DateTime.Now.ToString("yyyy-MM-dd HH:mm") };
            bool ok = false;
            try
            {
                // 1. the waterfront apartment blocks ("open" lots): the Buildings Update installer (it opens and saves the scene)
                bool upd = SidneyRebuild.RunBuildingsUpdate(true);
                log.Add("waterfront lots (SidneyRebuild.RunBuildingsUpdate, Reports/Sidney/BuildingsUpdate/saved-scene-install.txt): " + (upd ? "OK" : "FAILED"));
                log.AddRange(SidneyRebuild.Log.Where(l => l.Contains("removed") || l.StartsWith("summary") || l.StartsWith("scene") || l.Contains("REVIEW")).Select(l => "  " + l.Trim()));
                if (!upd) throw new Exception("the Buildings Update installer failed");

                var scene = EditorSceneManager.OpenScene("Assets/Sidney/Scenes/Sidney.unity", OpenSceneMode.Single);
                var town = GameObject.Find("Sidney (town)"); if (!town) throw new Exception("Sidney (town) not found");
                SidneyTownBuilder.Root = town.transform;
                SidneyTownBuilder.LoadLayout();
                SidneyTownBuilder.PropsRoot = town.transform.Find("Props");
                SidneyCozyTown.LoadData(); SidCozyData.Load(); SidneySurface.Reload();
                var buildings = town.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == "Cozy buildings");
                if (!buildings) throw new Exception("no 'Cozy buildings' in the saved scene");
                var cozy = buildings.parent;
                Physics.SyncTransforms();

                // 2. the shop-houses, and the homes and yards of an earlier run
                var shops = buildings.Cast<Transform>().Where(t => t.name.StartsWith("cozy_shop", StringComparison.Ordinal)).ToList();
                foreach (var t in shops) log.Add("  removed shop-house " + t.name + " at " + t.position.ToString("F1") + " facing " + Mathf.Repeat(t.eulerAngles.y, 360).ToString("F0"));
                foreach (var t in shops) Object.DestroyImmediate(t.gameObject);
                var old = buildings.Cast<Transform>().Where(t => t.GetComponent<SidNeighbourHome>()).ToList();
                foreach (var t in old) Object.DestroyImmediate(t.gameObject);
                foreach (var t in cozy.Cast<Transform>().Where(t => t.name == YardsRoot).ToList()) Object.DestroyImmediate(t.gameObject);
                log.Add("shop-houses removed: " + shops.Count + "; homes from an earlier run rebuilt: " + old.Count);

                // 3. the pocket gardens and their string lights, from the data
                foreach (var n in new[] { "Pocket gardens", "String lights" })
                    foreach (var t in cozy.Cast<Transform>().Where(t => t.name == n).ToList()) Object.DestroyImmediate(t.gameObject);
                SidneyCozyTown.Gardens(cozy); SidneyCozyTown.StringLights(cozy);
                log.Add("pocket gardens: " + SidneyCozyTown.Data.L("grass").Count + ", string light spans: " + SidneyCozyTown.Data.L("lights").Count + " (drawn again from the data)");
                Physics.SyncTransforms();

                // 4. the gardens' dressing moves with them (the planner's record of old -> new positions)
                var props = SidneyTownBuilder.PropsRoot;
                int moved = 0, already = 0, missing = 0;
                var movesPath = ReportDir + "/prop-moves.json";
                if (File.Exists(movesPath))
                    foreach (var o in (List<object>)SidneyJson.Parse(File.ReadAllText(movesPath)))
                    {
                        var mv = (Dictionary<string, object>)o; string id = mv.S("id");
                        var from = SidneyJson.ToV2(mv.L("from")); var to = SidneyJson.ToV2(mv.L("to"));
                        List<Transform> At(Vector2 p) => props.Cast<Transform>().Where(t => t.name == id && new Vector2(t.position.x - p.x, t.position.z - p.y).magnitude < 0.3f).ToList();
                        // (every copy: a few props stand twice on one spot; one already at its new spot is done)
                        var found = At(from).Where(t => new Vector2(t.position.x - to.x, t.position.z - to.y).magnitude > 0.05f).ToList();
                        if (found.Count == 0) { if (At(to).Count > 0) already++; else missing++; continue; }
                        foreach (var t0 in found)
                        {
                            float dy = t0.position.y - SidneyCozyTown.GroundOnly(t0.position.x, t0.position.z, t0.position.y);
                            t0.position = new Vector3(to.x, SidneyCozyTown.GroundOnly(to.x, to.y, t0.position.y) + dy, to.y); moved++;
                            log.Add("  moved " + id + " (" + from.x.ToString("F1") + ", " + from.y.ToString("F1") + ") -> (" + to.x.ToString("F1") + ", " + to.y.ToString("F1") + ")");
                        }
                    }
                log.Add("garden dressing moved with its garden: " + moved + (already > 0 ? ", already in place " + already : "") + (missing > 0 ? ", REVIEW not found " + missing : ""));
                Physics.SyncTransforms();

                // 5. the town dressing on a home's lot or front path goes (the planner took it out of the data: LOT-4)
                var homes = ReadHomes(SidneyCozyTown.Data);
                var clear = new[] { "park_tree", "garden_tree", "street_tree", "wild_tree", "tree_", "shrub", "bench", "picnic", "planter", "flowerbed", "boulder", "bin", "a_board", "mailbox_post", "hedge", "flower_clump", "grass_tuft", "Raised bed", "raised" };
                bool OnLot(Vector3 p, float pad) => homes.Any(h =>
                {
                    var l = Quaternion.Euler(0, -h.lotYaw, 0) * (p - new Vector3(h.lotC.x, p.y, h.lotC.y));
                    return (Mathf.Abs(l.x) <= h.lotS.x / 2 + pad && Mathf.Abs(l.z) <= h.lotS.y / 2 + pad)
                        || (Mathf.Abs(l.x) <= PathWidth / 2 + 0.6f && l.z > 0 && l.z <= h.lotS.y / 2 + 1.5f);      // the path out to the pavement
                });
                // a lot with its hedge lines (0.5 m out), as a box on the ground: what reaches into it with its collision stands on the
                // lot or in a hedge (some dressing stands away from its data position after the build's passes)
                var lotBoxes = homes.Select(h =>
                {
                    var a = h.L(-h.lotS.x / 2, -h.lotS.y / 2); var b = h.L(h.lotS.x / 2, h.lotS.y / 2);
                    var bb = new Bounds(); bb.SetMinMax(new Vector3(Mathf.Min(a.x, b.x) - 0.5f, -5, Mathf.Min(a.z, b.z) - 0.5f), new Vector3(Mathf.Max(a.x, b.x) + 0.5f, 50, Mathf.Max(a.z, b.z) + 0.5f));
                    return bb;
                }).ToList();
                bool Reaches(Transform t) => t.GetComponentsInChildren<Collider>(true).Any(c => c.enabled && lotBoxes.Any(b => b.Intersects(c.bounds)));
                int cleared = 0;
                foreach (var root in new[] { props, GameObject.Find("Garden dressing")?.transform, GameObject.Find("Cottage polish")?.transform })
                {
                    if (!root) continue;
                    foreach (Transform t in root.Cast<Transform>().ToList())
                    {
                        if (!OnLot(t.position, 0.3f) && !(clear.Any(c => t.name.StartsWith(c, StringComparison.OrdinalIgnoreCase)) && Reaches(t))) continue;
                        if (clear.Any(c => t.name.StartsWith(c, StringComparison.OrdinalIgnoreCase)))
                        { log.Add("  cleared " + t.name + " at " + t.position.ToString("F1") + " (" + root.name + ")"); Object.DestroyImmediate(t.gameObject); cleared++; }
                        else if (t.name != "Lamps" && t.GetComponentsInChildren<Renderer>().Length > 0)
                            log.Add("  REVIEW " + t.name + " at " + t.position.ToString("F1") + " (" + root.name + ") stands on a home's lot: left");
                    }
                }
                log.Add("town dressing cleared from the homes' lots and paths: " + cleared);
                Physics.SyncTransforms();

                // 6. the homes, with the collision a build gives every kit building (SidneyPolish: the exact mesh without its
                // flower boxes, and a slimmer box inside the walls)
                var made = Build(cozy, buildings);
                log.AddRange(Log);
                FinishCollision(made);
                Physics.SyncTransforms();

                // 7. the navmesh (townsfolk walk round the homes and their hedges), save, then the map
                var nav = Object.FindAnyObjectByType<SidNavMesh>();
                if (!nav) throw new Exception("no navigation loader in the saved scene");
                var hidden = SidneyHousing.PrepareNavBake();
                try { nav.data = SidneyGameBuilder.BakeNavMesh(); }
                finally { SidneyHousing.RestoreNavBake(hidden); }
                EditorUtility.SetDirty(nav);
                log.Add("navmesh baked again");
                EditorSceneManager.MarkSceneDirty(scene); EditorSceneManager.SaveScene(scene); AssetDatabase.SaveAssets();
                SidneyGameBuilder.RenderMap(null);
                log.Add("map drawn again");
                ok = true;
                log.Add("OK");
            }
            catch (Exception e) { log.Add("EXCEPTION " + e); Debug.LogException(e); }
            Directory.CreateDirectory(ReportDir);
            File.WriteAllLines(ReportDir + "/install.txt", log);
            foreach (var l in log) Debug.Log("SIDNEY_HOMES " + l);
            if (Application.isBatchMode) EditorApplication.Exit(ok ? 0 : 1);
        }

        // ================================================================================================ checks
        static readonly List<string> Lines = new List<string>();
        static int fails;
        static void CheckLine(bool ok, string what) { Lines.Add((ok ? "PASS " : "FAIL ") + what); if (!ok) fails++; }
        static void Info(string what) => Lines.Add("INFO " + what);

        /// <summary>The streets of the town graph by name: Beacon Avenue's nodes lie on z = 0.</summary>
        internal static string StreetOf(Vector3 p, out float distance)
        {
            distance = float.MaxValue; string best = null;
            foreach (var (ea, eb) in SidCozyData.Edges)
            {
                var a = SidCozyData.Nodes[ea]; var b = SidCozyData.Nodes[eb];
                var ab = b - a; ab.y = 0; var ap = p - a; ap.y = 0;
                float t = Mathf.Clamp01(Vector3.Dot(ap, ab) / Mathf.Max(1e-4f, ab.sqrMagnitude));
                float d = (ap - ab * t).magnitude;
                if (d >= distance) continue;
                distance = d;
                if (Mathf.Abs(a.z - b.z) < 0.5f)
                {
                    float z = a.z;
                    best = Mathf.Abs(z) < 0.5f ? "Beacon Ave" : Mathf.Abs(z - 80) < 0.5f ? "Sidney Ave" : Mathf.Abs(z + 80) < 0.5f ? "Bevan Ave" : Mathf.Abs(z - 160) < 0.5f ? "Mount Baker Ave" : Mathf.Abs(z + 160) < 0.5f ? "Oakville Ave" : "avenue z " + z;
                }
                else
                {
                    float x = a.x;
                    best = Mathf.Abs(x + 305) < 1 ? "Fourth St" : Mathf.Abs(x + 235) < 1 ? "Third St" : Mathf.Abs(x + 165) < 1 ? "Second St" : Mathf.Abs(x + 95) < 1 ? "First St" : "street x " + x;
                }
            }
            return best;
        }

        /// <summary>Where a shop's street door is: Beacon Avenue, or Beacon Wharf, the pier at the seaward end of Beacon
        /// Avenue past its roundabout (kept as part of the shopping street: the Fish Market and The Wharf Cafe, approved
        /// 26 Nov 2026).  Anything else is off Beacon Avenue.</summary>
        /// <summary>ST-6: shops stand on Beacon Avenue or Beacon Wharf; one whose place in the data names another street stands there.</summary>
        static bool InPlace(Vector3 at, string district, Dictionary<string, object> layout)
        {
            if (district == "Beacon Ave" || district == "Beacon Wharf") return true;
            return layout.L("pois").OfType<Dictionary<string, object>>().Any(p => p.S("kind") == "shop" && p.S("street") != ""
                && Vector2.Distance(new Vector2(at.x, at.z), new Vector2(p.V3("front").x, p.V3("front").z)) < 9f && district.StartsWith(p.S("street")));
        }

        internal static string District(Vector3 door, Vector3 roundabout)
        {
            // the distance to Beacon Avenue itself (a corner shop's door can lie nearer a cross street's centre line)
            float beacon = float.MaxValue;
            foreach (var (ea, eb) in SidCozyData.Edges)
            {
                var a = SidCozyData.Nodes[ea]; var b = SidCozyData.Nodes[eb];
                if (Mathf.Abs(a.z) > 0.5f || Mathf.Abs(b.z) > 0.5f) continue;
                var ab = b - a; ab.y = 0; var ap = door - a; ap.y = 0;
                float t = Mathf.Clamp01(Vector3.Dot(ap, ab) / Mathf.Max(1e-4f, ab.sqrMagnitude));
                beacon = Mathf.Min(beacon, (ap - ab * t).magnitude);
            }
            if (beacon < 16f) return "Beacon Ave";       // the shopfronts stand 12.5 m from its centre line
            var street = StreetOf(door, out float d);
            if (door.x > roundabout.x + 8f && Mathf.Abs(door.z) < 30f) return "Beacon Wharf";
            return street + " (" + d.ToString("F0") + " m)";
        }

        struct Rect2 { public Vector2 c, u, v; public float hu, hv; public string name; }
        static Rect2 Footprint(Transform b)
        {
            var e = SidneyRebuild.LocalExtent(b); var s = b.lossyScale;
            var c = b.TransformPoint(new Vector3(e.center.x, 0, e.center.z));
            return new Rect2 { c = new Vector2(c.x, c.z), u = new Vector2(b.right.x, b.right.z).normalized, v = new Vector2(b.forward.x, b.forward.z).normalized,
                hu = e.extents.x * s.x, hv = e.extents.z * s.z, name = b.name };
        }
        static float Overlap(Rect2 a, Rect2 b)
        {
            float best = float.MaxValue;
            foreach (var axis in new[] { a.u, a.v, b.u, b.v })
            {
                float ra = a.hu * Mathf.Abs(Vector2.Dot(a.u, axis)) + a.hv * Mathf.Abs(Vector2.Dot(a.v, axis));
                float rb = b.hu * Mathf.Abs(Vector2.Dot(b.u, axis)) + b.hv * Mathf.Abs(Vector2.Dot(b.v, axis));
                best = Mathf.Min(best, ra + rb - Mathf.Abs(Vector2.Dot(b.c - a.c, axis)));
            }
            return best;
        }

        /// <summary>The rules over the saved scene, and review pictures from fixed cameras (the same before and after).
        /// Changes nothing.  -beaconShotTag before|after (default after); pictures need -Graphics.</summary>
        [MenuItem("Sidney Harbor/Beacon Avenue consolidation/Site check and shots (saved scene)")]
        public static void Check()
        {
            Lines.Clear(); fails = 0;
            var args = Environment.GetCommandLineArgs();
            int ti = Array.IndexOf(args, "-beaconShotTag");
            string tag = ti >= 0 && ti + 1 < args.Length ? args[ti + 1] : "after";
            bool ok = false;
            try
            {
                EditorSceneManager.OpenScene("Assets/Sidney/Scenes/Sidney.unity", OpenSceneMode.Single);
                var town = GameObject.Find("Sidney (town)")?.transform; if (!town) throw new Exception("Sidney (town) not found");
                SidneyTownBuilder.Root = town;
                var layout = SidneyTownBuilder.LoadLayout();
                SidneyCozyTown.LoadData(); SidCozyData.Load(); SidneySurface.Reload();
                Physics.SyncTransforms();
                Lines.Add("tag " + tag);
                Commerce(town, layout);
                if (tag != "before") Homes(town);
                Shots(tag);
                ok = true;
            }
            catch (Exception e) { Lines.Add("EXCEPTION " + e); Debug.LogException(e); }
            Lines.Add("RESULT " + (ok && fails == 0 ? "PASS" : "FAIL") + " failures=" + fails);
            Directory.CreateDirectory(ReportDir);
            File.WriteAllLines(ReportDir + "/site-check-" + tag + ".txt", Lines);
            foreach (var l in Lines) Debug.Log("SIDNEY_HOMES_SITE " + l);
            if (Application.isBatchMode) EditorApplication.Exit(ok ? 0 : 1);
        }

        static readonly HashSet<SidKind> ShopKinds = new HashSet<SidKind> { SidKind.Shop, SidKind.Market, SidKind.Florist, SidKind.Cafe, SidKind.Thimble, SidKind.Arcade, SidKind.Restaurant,
            SidKind.CoffeeShop, SidKind.Library, SidKind.Bank, SidKind.Stitchery, SidKind.DepartmentStore, SidKind.Theater };

        static void Commerce(Transform town, Dictionary<string, object> layout)
        {
            var roundabout = layout.L("pois").Cast<Dictionary<string, object>>().FirstOrDefault(p => p.S("id") == "roundabout")?.V3("pos") ?? new Vector3(-26, 0, 0);
            // every storefront building: the shop, shop-row, apartment (shop ground floor) and venue kits
            var kits = town.GetComponentsInChildren<Transform>(true).Where(t => t.parent && (t.parent.name == "Storybook buildings" || t.parent.name == "Cozy buildings") && t.gameObject.activeInHierarchy).ToList();
            var commercial = kits.Where(t => t.name.StartsWith("cozy_shop") || t.name.StartsWith("cozy_apartment") || (Meta(t.name)?.B("venue") ?? false)).ToList();
            var off = new List<string>();
            foreach (var t in commercial)
            {
                var f = t.forward; f.y = 0; f.Normalize();
                var at = District(t.position + f * 3f, roundabout);
                if (!InPlace(t.position + f * 3f, at, layout)) off.Add(t.name + " at " + t.position.ToString("F1") + " on " + at);
            }
            CheckLine(off.Count == 0, "every storefront building stands on Beacon Avenue or the street its place in the data names: " + commercial.Count + " (shop, shop-row, mixed-use apartment and venue kits)" + (off.Count > 0 ? "; off it: " + off.Count + ": " + string.Join("; ", off.Take(12)) + (off.Count > 12 ? " ..." : "") : ""));
            Info("storefront buildings by kind: " + string.Join(", ", commercial.GroupBy(t => t.name.StartsWith("cozy_shoprow") ? "shoprow" : t.name.StartsWith("cozy_shop") ? "shop" : t.name.StartsWith("cozy_apartment") ? "apartment" : "venue").OrderBy(g => g.Key).Select(g => g.Key + " " + g.Count())));
            // every store and shop counter: its street door
            var stores = Object.FindObjectsByType<SidStore>(FindObjectsInactive.Include, FindObjectsSortMode.None).Where(s => s.kind != SidStore.Kind.Home).OrderBy(s => s.id).ToList();
            var offStores = new List<string>();
            foreach (var s in stores)
            {
                var at = District(s.DoorPosition, roundabout);
                Info("store " + s.id + " (" + s.label + ", " + s.kind + "): door " + s.DoorPosition.ToString("F1") + " on " + at);
                if (!InPlace(s.DoorPosition, at, layout)) offStores.Add(s.label + " on " + at);
            }
            CheckLine(offStores.Count == 0, "every store, counter and apartment lobby opens onto Beacon Avenue, Beacon Wharf or its own street: " + stores.Count + (offStores.Count > 0 ? "; off it: " + string.Join("; ", offStores) : ""));
            // every shop interaction at street level (rooms lie far below the town)
            var points = Object.FindObjectsByType<SidInteractable>(FindObjectsInactive.Include, FindObjectsSortMode.None).Where(i => i.transform.position.y > -5f && ShopKinds.Contains(i.kind)).ToList();
            var offPoints = points.Where(i => { var at = District(i.transform.position, roundabout); return !InPlace(i.transform.position, at, layout); }).Select(i => i.kind + " " + i.label + " at " + i.transform.position.ToString("F1")).ToList();
            CheckLine(offPoints.Count == 0, "every shop prompt at street level is on Beacon Avenue, Beacon Wharf or its shop's street: " + points.Count + (offPoints.Count > 0 ? "; off it: " + string.Join("; ", offPoints) : ""));
            var doors = Object.FindObjectsByType<SidInteractable>(FindObjectsInactive.Include, FindObjectsSortMode.None).Where(i => i.kind == SidKind.Door && i.transform.position.y > -5f && i.transform.position.y < 4f).ToList();
            var offDoors = doors.Where(i => i.verb == "Go inside" || i.verb == "Enter the lobby").Where(i => { var at = District(i.transform.position, roundabout); return !InPlace(i.transform.position, at, layout); })
                .Select(i => i.label + " at " + i.transform.position.ToString("F1")).ToList();
            CheckLine(offDoors.Count == 0, "every shop and lobby street door is on Beacon Avenue or its shop's street: " + doors.Count(i => i.verb == "Go inside" || i.verb == "Enter the lobby") + (offDoors.Count > 0 ? "; off it: " + string.Join("; ", offDoors) : ""));
            // the map: shop POIs (markers, directions) and taxi places
            var pois = layout.L("pois").Cast<Dictionary<string, object>>().Where(p => p.S("kind") == "shop").ToList();
            var offPois = pois.Where(p => { var door = p.Has("door") ? p.V3("door") : p.V3("pos"); return !InPlace(door, District(door, roundabout), layout); }).Select(p => p.S("label")).ToList();
            CheckLine(offPois.Count == 0, "every shop in the town data (map markers, directions) is on Beacon Avenue, Beacon Wharf or the street it names: " + pois.Count + (offPois.Count > 0 ? "; off it: " + string.Join(", ", offPois) : ""));
        }

        static void Homes(Transform town)
        {
            var data = ReadHomes(SidneyCozyTown.Data);
            var homes = Object.FindObjectsByType<SidNeighbourHome>(FindObjectsInactive.Include, FindObjectsSortMode.None).OrderBy(h => h.street).ThenBy(h => h.lotCenter.x).ThenBy(h => h.lotCenter.y).ToList();
            CheckLine(homes.Count == data.Count && data.Count > 0, "a home on every planned lot: " + homes.Count + " of " + data.Count + " (" + string.Join(", ", homes.GroupBy(h => h.street).OrderBy(g => g.Key).Select(g => g.Key + " " + g.Count())) + ")");
            CheckLine(homes.All(h => h.gameObject.activeInHierarchy), "every home stands (active)");
            var placed = data.Count(d => homes.Any(h => h.name == d.id && new Vector2(h.transform.position.x - d.pos.x, h.transform.position.z - d.pos.z).magnitude < 0.05f && Mathf.Abs(Mathf.DeltaAngle(h.transform.eulerAngles.y, d.yaw)) < 0.5f));
            CheckLine(placed == data.Count, "each home stands where the data puts it (" + placed + "/" + data.Count + ")");
            Info("designs: " + string.Join(", ", homes.GroupBy(h => h.name + " (" + h.design + ")").Select(g => g.Key + " " + g.Count())));
            CheckLine(!homes.Any(h => h.GetComponentInChildren<SidInteractable>(true)) && !Object.FindObjectsByType<SidStore>(FindObjectsInactive.Include, FindObjectsSortMode.None).Any(s => homes.Any(h => h.Contains(s.DoorPosition, 0.5f))),
                "no home has a shop, store door or prompt (no store door on any home's lot)");
            var housing = Object.FindAnyObjectByType<SidHousing>();
            if (housing)
            {
                var clash = housing.plots.Where(p => p != null && homes.Any(h => h.Contains(new Vector3(p.center.x, 0, p.center.y), p.size.magnitude / 2 * 0.5f))).Select(p => p.id).ToList();
                CheckLine(clash.Count == 0, "no housing plot overlaps a home's lot (" + housing.plots.Count + " plots)" + (clash.Count > 0 ? ": " + string.Join(", ", clash) : ""));
            }
            var folk = Object.FindObjectsByType<SidNPC>(FindObjectsInactive.Include, FindObjectsSortMode.None).Where(n => n.homeDoor != Vector3.zero && homes.Any(h => h.Contains(n.homeDoor))).Select(n => n.name).ToList();
            if (folk.Count > 0) Info("townsfolk whose home door is on a home's lot (they walk to it): " + string.Join(", ", folk));

            // BLD-4: no overlap with any other building
            var kits = town.GetComponentsInChildren<Transform>(true).Where(t => t.parent && (t.parent.name == "Storybook buildings" || t.parent.name == "Cozy buildings") && t.gameObject.activeInHierarchy).ToList();
            var foot = kits.ToDictionary(t => t, Footprint);
            var solids = town.GetComponentsInChildren<BoxCollider>(true).Where(c => c.name.StartsWith("Collider solid") && c.size.y >= 2.5f && c.gameObject.activeInHierarchy).ToList();
            float worst = float.NegativeInfinity; string worstWhat = "";
            int bld4 = 0, bld1 = 0, lotFit = 0, bld2 = 0, bld3 = 0;
            var bld1Detail = new List<string>(); var paveCells = 0; var cells = 0;
            foreach (var h in homes)
            {
                var me = foot[h.transform];
                foreach (var kv in foot)
                {
                    if (kv.Key == h.transform) continue;
                    float o = Overlap(me, kv.Value); if (o > worst) { worst = o; worstWhat = h.name + " " + h.transform.position.ToString("F1") + " / " + kv.Key.name + " " + kv.Key.position.ToString("F1"); }
                    if (o > 0.05f) bld4++;
                }
                foreach (var c in solids)
                {
                    var r = new Rect2 { c = new Vector2(c.bounds.center.x, c.bounds.center.z), u = new Vector2(c.transform.right.x, c.transform.right.z).normalized, v = new Vector2(c.transform.forward.x, c.transform.forward.z).normalized,
                        hu = c.size.x * c.transform.lossyScale.x / 2, hv = c.size.z * c.transform.lossyScale.z / 2, name = c.name };
                    float o = Overlap(me, r); if (o > 0.05f) { bld4++; if (o > worst) { worst = o; worstWhat = h.name + " / " + c.name + " " + c.bounds.center.ToString("F1"); } }
                }
                // BLD-1: the footprint (walls, porch, steps) against the surface plan
                bool bad = false;
                var e = SidneyRebuild.LocalExtent(h.transform);
                for (float x = e.min.x + 0.125f; x < e.max.x; x += 0.25f)
                    for (float z = e.min.z + 0.125f; z < e.max.z; z += 0.25f)
                    {
                        var p = h.transform.TransformPoint(new Vector3(x, 0, z)); var cls = SidneySurface.ClassAt(p); cells++;
                        if (cls == SidneySurface.Road || cls == SidneySurface.Kerb || cls == SidneySurface.Round) bad = true;
                        if (cls == SidneySurface.Pave) paveCells++;
                    }
                if (bad) { bld1++; bld1Detail.Add(h.name + " " + h.transform.position.ToString("F1")); }
                // the house inside its lot (0.5 m clear of every lot line)
                var lotInset = new[] { e.min, e.max, new Vector3(e.min.x, 0, e.max.z), new Vector3(e.max.x, 0, e.min.z) }.Select(q => h.Local(h.transform.TransformPoint(new Vector3(q.x, 0, q.z))))
                    .All(l => Mathf.Abs(l.x) <= h.lotSize.x / 2 - 0.5f && Mathf.Abs(l.z) <= h.lotSize.y / 2 - 0.5f);
                if (!lotInset) lotFit++;
                // BLD-2: facing a street (Road within 15 m ahead of the door), or the waterfront walkway's paving (within 4 m of the lot)
                var f = h.transform.forward; f.y = 0; f.Normalize();
                bool faces = false;
                for (float s = 0; s <= 15f && !faces; s += 0.25f) { var cls = SidneySurface.ClassAt(h.steps + f * s); faces = cls == SidneySurface.Road || cls == SidneySurface.Round; }
                if (!faces && h.street == "Waterfront Walkway")
                    for (float s = 0; s <= Setback + 4f && !faces; s += 0.25f) faces = SidneySurface.ClassAt(h.steps + f * s) == SidneySurface.Pave;
                if (!faces) bld2++;
                // BLD-3: the porch front 2.5-6 m behind the pavement (the lot front lies 0.75 m behind the narrowed pavement's back
                // edge; on the waterfront the walkway's paving)
                float setback = Vector3.Dot(h.gate - h.steps, f) + (h.street == "Waterfront Walkway" ? 1.0f : 0.75f);
                if (setback < 2.5f || setback > 6f) bld3++;
            }
            CheckLine(bld4 == 0, "BLD-4 no home overlaps another building or an old building's box by more than 0.05 m (worst " + worst.ToString("F2") + " m: " + worstWhat + ")");
            CheckLine(bld1 == 0, "BLD-1 no home stands on road, kerb or roundabout cells" + (bld1 > 0 ? ": " + string.Join(", ", bld1Detail.Take(10)) : ""));
            Info("BLD-1 / B23: " + paveCells + " of " + cells + " footprint samples read 'pavement' in the scanned plan: the downtown blocks were scanned as paving right through (the shop lots they replace read the same)");
            CheckLine(lotFit == 0, "every home stands inside its own lot, 0.5 m clear of its lines (" + (homes.Count - lotFit) + "/" + homes.Count + ")");
            CheckLine(bld2 == 0, "BLD-2 every home faces its street (road within 15 m of its steps), or on the waterfront its walkway (" + (homes.Count - bld2) + "/" + homes.Count + ")");
            CheckLine(bld3 == 0, "BLD-3 porch front 2.5-6 m behind the pavement (" + (homes.Count - bld3) + "/" + homes.Count + ")");

            // GATE-1 / GATE-2 / FEN-1 / FEN-5 and nothing else on the lots
            int gateBlocked = 0, pathBlocked = 0, openLines = 0, strays = 0, doubles = 0;
            var doubleDetail = new List<string>();
            var gateDetail = new List<string>(); var pathDetail = new List<string>(); var lineDetail = new List<string>(); var strayDetail = new List<string>();
            var hedges = Object.FindObjectsByType<BoxCollider>(FindObjectsInactive.Include, FindObjectsSortMode.None).Where(c => c.name == "hedge" && c.GetComponentInParent<SidNeighbourYard>(true)).ToList();
            var yardsRoot = Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None).FirstOrDefault(t => t.name == YardsRoot);
            int yardObjects = yardsRoot ? yardsRoot.childCount : 0, yardMarkers = Object.FindObjectsByType<SidNeighbourYard>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length;
            int hedgeObjects = yardsRoot ? yardsRoot.GetComponentsInChildren<Transform>(true).Count(t => t.name == "hedge" && t.parent && t.parent.parent == yardsRoot) : 0;
            CheckLine(yardObjects == homes.Count && yardMarkers == homes.Count && hedgeObjects == hedges.Count, "every home has its yard, and every yard and hedge is marked as the home's (" + yardObjects + " yards, " + yardMarkers + " marked; " + hedgeObjects + " hedges, " + hedges.Count + " with their yard)");
            Info("hedge runs in the yards: " + hedges.Count + " (" + Object.FindObjectsByType<SidNeighbourYard>(FindObjectsInactive.Include, FindObjectsSortMode.None).Sum(y => y.transform.Cast<Transform>().Count(t => t.name == "hedge")) + " hedge objects)");
            bool Mine(Collider c, SidNeighbourHome h) => c.GetComponentInParent<SidNeighbourHome>() == h || c.GetComponentInParent<SidNeighbourYard>();
            bool Ignorable(Collider c) => SidneyScenePolish.IsGround(c) || c.isTrigger || c.GetComponentInParent<SidNPC>() || c.GetComponentInParent<SidWalker>() || c.GetComponentInParent<SidPlayer>();
            foreach (var h in homes)
            {
                var rot = h.LotRotation; var f = rot * Vector3.forward; var r = rot * Vector3.right;
                // the gate: open in the hedge (nothing above knee height within its width)
                var gc = h.gate;
                var inGate = Physics.OverlapBox(gc + Vector3.up * 0.9f, new Vector3(0.45f, 0.5f, 0.3f), rot, ~0, QueryTriggerInteraction.Ignore).Where(c => !Ignorable(c)).ToList();
                if (inGate.Count > 0) { gateBlocked++; gateDetail.Add(h.name + " " + h.gate.ToString("F1") + ": " + string.Join(", ", inGate.Select(Name))); }
                // the path: a player's capsule from the pavement in front of the gate to the foot of the steps
                var from = h.gate + f * 1.2f + Vector3.up * 0.95f; var to = h.steps + f * 0.2f + Vector3.up * 0.95f; to.y = Mathf.Max(to.y, from.y);
                var hits = Physics.CapsuleCastAll(from + Vector3.up * 0.55f, from - Vector3.up * 0.55f, 0.3f, (to - from).normalized, (to - from).magnitude, ~0, QueryTriggerInteraction.Ignore)
                    .Where(x => !Ignorable(x.collider) && !(x.collider.name == "Lawn") && x.distance > 0).ToList();
                if (hits.Count > 0) { pathBlocked++; pathDetail.Add(h.name + " " + h.gate.ToString("F1") + ": " + string.Join(", ", hits.Select(x => Name(x.collider)).Distinct())); }
                // FEN-1: walk the lot's lines (front, both sides, back) at 0.25 m: a hedge, the gate, or a building wall closes them
                int gaps = 0; float run = 0, worstGap = 0;
                var lines = new[] { (new Vector2(-1, 1), new Vector2(1, 1)), (new Vector2(-1, -1), new Vector2(-1, 1)), (new Vector2(1, -1), new Vector2(1, 1)), (new Vector2(-1, -1), new Vector2(1, -1)) };
                foreach (var (a, b) in lines)
                {
                    run = 0;
                    for (float t = 0; t <= 1.0001f; t += 0.25f / Mathf.Max(h.lotSize.x, h.lotSize.y))
                    {
                        var q = Vector2.Lerp(a, b, t); var lp = new Vector3(q.x * h.lotSize.x / 2, 0, q.y * h.lotSize.y / 2);
                        var wp = new Vector3(h.lotCenter.x, 0, h.lotCenter.y) + rot * lp; wp.y = SidneyCozyTown.GroundOnly(wp.x, wp.z, 0.15f);
                        bool gateHere = q.y > 0.99f && Mathf.Abs(lp.x - h.Local(h.gate).x) <= h.gateWidth / 2 + 0.05f;
                        bool closed = gateHere || Physics.OverlapSphere(wp + Vector3.up * 0.6f, 0.2f, ~0, QueryTriggerInteraction.Ignore).Any(c => !Ignorable(c) && c.name != "Lawn");
                        if (closed) { if (run > 0.15f) { gaps++; worstGap = Mathf.Max(worstGap, run); } run = 0; }
                        else run += 0.25f;
                    }
                    if (run > 0.15f) { gaps++; worstGap = Mathf.Max(worstGap, run); }
                }
                if (gaps > 0) { openLines++; lineDetail.Add(h.name + " " + h.transform.position.ToString("F1") + ": " + gaps + " gap(s), widest " + worstGap.ToString("F2") + " m"); }
                // nothing but the home's own things on its lot (town dressing, an old box, a stray prop)
                var on = Physics.OverlapBox(new Vector3(h.lotCenter.x, h.transform.position.y + 1.6f, h.lotCenter.y), new Vector3(h.lotSize.x / 2 - 0.6f, 1.4f, h.lotSize.y / 2 - 0.6f), rot, ~0, QueryTriggerInteraction.Ignore)
                    .Where(c => !Ignorable(c) && !Mine(c, h) && c.name != "Lawn").ToList();
                if (on.Count > 0) { strays++; strayDetail.Add(h.name + " " + h.transform.position.ToString("F1") + ": " + string.Join(", ", on.Select(Name).Distinct().Take(5))); }
            }
            for (int i = 0; i < hedges.Count; i++)
                for (int j = i + 1; j < hedges.Count; j++)
                {
                    var a = hedges[i]; var b = hedges[j];
                    if (Physics.ComputePenetration(a, a.transform.position, a.transform.rotation, b, b.transform.position, b.transform.rotation, out _, out float dist) && dist > 0.3f
                        && Mathf.Abs(Vector3.Dot(a.transform.right, b.transform.right)) > 0.9f)
                    { doubles++; if (doubleDetail.Count < 8) doubleDetail.Add(a.bounds.center.ToString("F1") + " len " + a.transform.lossyScale.x.ToString("F1") + " / " + b.bounds.center.ToString("F1") + " len " + b.transform.lossyScale.x.ToString("F1") + " (" + dist.ToString("F2") + " m)"); }
                }
            CheckLine(gateBlocked == 0, "GATE-1 every home's gate is open (1.4 m in its front hedge, in line with the door)" + (gateBlocked > 0 ? ": " + string.Join("; ", gateDetail.Take(8)) : ""));
            CheckLine(pathBlocked == 0, "GATE-2 a player fits along every front path from the pavement to the porch steps" + (pathBlocked > 0 ? ": " + string.Join("; ", pathDetail.Take(8)) : ""));
            CheckLine(openLines == 0, "FEN-1 every lot's boundary is closed (hedges and the gate) on all four sides" + (openLines > 0 ? ": " + string.Join("; ", lineDetail.Take(10)) : ""));
            CheckLine(doubles == 0, "FEN-5 no two hedges run along each other (" + hedges.Count + " hedge runs)" + (doubles > 0 ? ": " + doubles + ": " + string.Join("; ", doubleDetail) : ""));
            CheckLine(strays == 0, "nothing but its own house, lawn and hedges stands on a home's lot" + (strays > 0 ? ": " + string.Join("; ", strayDetail.Take(10)) : ""));
            // the shop-houses are gone, and the arcade's former lot holds a home
            CheckLine(!kits.Any(t => t.name.StartsWith("cozy_shop") && t.parent.name == "Cozy buildings"), "no shop-house is left among the cozy buildings");
            var former = SidneyArcadeRelocation.FormerPivot + Quaternion.Euler(0, SidneyArcadeRelocation.FormerYaw, 0) * new Vector3(0, 0, -SidneyArcadeRelocation.FormerD / 2);
            var there = homes.FirstOrDefault(h => h.Contains(former));
            CheckLine(there, "the Harbor Arcade's former lot on First Street holds a home" + (there ? ": " + there.name + " (" + there.design + ") at " + there.transform.position.ToString("F1") + ", facing " + there.street : ""));
            CheckLine(!kits.Any(t => t.name.StartsWith("cozy_arcade") && Vector3.Distance(t.position, former) < 30f), "nothing of the arcade is left near its former lot");
        }

        // ================================================================================================ pictures
        static void Shots(string tag)
        {
            string dir = ReportDir + "/shots-" + tag;
            Directory.CreateDirectory(dir);
            SidneyLook.SetTime(13f);
            var camGo = new GameObject("ShotCam"); var cam = camGo.AddComponent<Camera>(); cam.nearClipPlane = 0.1f; cam.farClipPlane = 600; cam.clearFlags = CameraClearFlags.Skybox;
            // fixed cameras: the same pictures before and after
            Shot(cam, dir, "01-sidney-ave-south-side", new Vector3(-215, 6, 92), new Vector3(-200, 3, 66), 55);
            Shot(cam, dir, "02-bevan-ave-north-side", new Vector3(-128, 7, -81), new Vector3(-145, 3, -64), 55);
            Shot(cam, dir, "03-second-st-block-end", new Vector3(-167, 5, 27), new Vector3(-150, 2.5f, 47), 58);
            Shot(cam, dir, "04-former-arcade-lot-first-st", new Vector3(-88, 5.5f, -40), new Vector3(-106, 2, -48), 58);
            Shot(cam, dir, "05-waterfront-walkway", new Vector3(-12, 3.5f, -60), new Vector3(-30, 2.5f, -110), 55);
            Shot(cam, dir, "06-pavement-level-sidney-ave", new Vector3(-255, 1.7f, 74.5f), new Vector3(-240, 1.6f, 71), 60);
            Shot(cam, dir, "07-top-block-sidney-beacon", new Vector3(-200, 75, 40), new Vector3(-200, 0, 40), 55, true);
            Shot(cam, dir, "08-top-waterfront", new Vector3(-35, 110, -140), new Vector3(-35, 0, -140), 50, true);
            Shot(cam, dir, "09-beacon-ave-shops", new Vector3(-120, 5, 0), new Vector3(-150, 3, -14), 60);
            Object.DestroyImmediate(camGo);
        }

        internal static void Shot(Camera cam, string dir, string name, Vector3 at, Vector3 look, float fov, bool top = false)
        {
            cam.transform.position = at; cam.fieldOfView = fov;
            if (top) cam.transform.rotation = Quaternion.LookRotation(Vector3.down, Vector3.forward); else cam.transform.LookAt(look);
            var rt = new RenderTexture(1400, 900, 24, RenderTextureFormat.ARGB32); cam.targetTexture = rt; cam.Render();
            RenderTexture.active = rt; var tex = new Texture2D(1400, 900, TextureFormat.RGB24, false); tex.ReadPixels(new Rect(0, 0, 1400, 900), 0, 0); tex.Apply();
            File.WriteAllBytes(dir + "/" + name + ".png", tex.EncodeToPNG());
            RenderTexture.active = null; cam.targetTexture = null; Object.DestroyImmediate(rt); Object.DestroyImmediate(tex);
        }
    }
}
