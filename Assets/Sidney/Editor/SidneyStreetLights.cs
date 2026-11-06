using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using SidneyHarbor.Game;

namespace SidneyHarbor.EditorTools
{
    /// <summary>Night lighting pass (November 2026): the street lights the residential streets and the park paths were
    /// missing.  Beacon Avenue, the waterfront walkway, the marina and the fishing pier had lamps from the layout data;
    /// every other avenue and cross street was dark after dusk.
    ///
    /// The rule (TOWN_RULES LGT-1..3), applied to every street of the street graph and every park path of the layout,
    /// never to a coordinate:
    ///   * streets: the same heritage lamp as the layout's (<see cref="SidneyTownBuilder.Configure"/>), on the pavement just
    ///     behind the kerb (clear of the frontage: gates, front paths, mailboxes and fences sit at the back of the
    ///     pavement), alternating sides, evenly spaced along each block (target 22 m, so one side has a lamp every
    ///     block-half), never within <see cref="JunctionClear"/> of a junction (the zebra crossings and their landings)
    ///     and never within <see cref="DuplicateClear"/> of a lamp that is already there (Beacon Avenue keeps its own).
    ///     Streets continue past the last graph node as far as the surface plan has road (the dead-end stubs).
    ///   * park paths (layout <c>paths</c> park_inner, promenade_park): a lamp every ~20 m on the lawn beside the path,
    ///     alternating sides.
    ///   * a spot that is taken (a tree, a parked car, a sign, a bench, an awning...) moves to the other side of the
    ///     street, or slides along it by up to a fifth of one side's spacing (FUR-2); if no free spot is found it is left
    ///     out and logged.
    /// Owner: this class places only the lamps under Props/Lamps/<see cref="RootName"/>; it never moves the layout's lamps.
    /// Idempotent: the root is rebuilt from scratch each run.  Runs in the scene build (before the navmesh bake) and on
    /// the saved scene through <see cref="Install"/>.</summary>
    public static class SidneyStreetLights
    {
        public const string RootName = "Street lighting";
        public const float Spacing = 22f, PathSpacing = 20f, JunctionClear = 12f, CornerClear = 9f, DuplicateClear = 10f, KerbInset = 0.45f;
        public static readonly List<string> Log = new List<string>();
        const string Report = "Reports/Sidney/NightLighting";
        static readonly int GroundMask = ~((1 << 2) | (1 << 4) | (1 << 8));

        [MenuItem("Sidney Harbor/Install night street lighting (saved scene)")]
        public static void Install()
        {
            Log.Clear();
            Directory.CreateDirectory(Report);
            try
            {
                var scene = EditorSceneManager.OpenScene("Assets/Sidney/Scenes/Sidney.unity", OpenSceneMode.Single);
                var town = GameObject.Find("Sidney (town)");
                if (!town) throw new Exception("Sidney (town) not found in the saved scene");
                SidneyTownBuilder.Root = town.transform;
                SidneyTownBuilder.PropsRoot = town.transform.Find("Props");
                if (!SidneyTownBuilder.PropsRoot) throw new Exception("Sidney (town)/Props not found");
                SidneyTownBuilder.LoadLayout();
                Physics.SyncTransforms();
                Place(SidneyTownBuilder.PropsRoot);
                Physics.SyncTransforms();
                Log.AddRange(Check(SidneyTownBuilder.PropsRoot));
                EditorSceneManager.MarkSceneDirty(scene); EditorSceneManager.SaveScene(scene); AssetDatabase.SaveAssets();
                Log.Add("scene saved");
            }
            catch (Exception e) { Log.Add("EXCEPTION " + e); Debug.LogException(e); }
            File.WriteAllLines(Report + "/install.txt", Log);
        }

        /// <summary>Validation only (no changes): the LGT checks over the whole town in the saved scene.</summary>
        public static void Validate()
        {
            Log.Clear();
            Directory.CreateDirectory(Report);
            try
            {
                EditorSceneManager.OpenScene("Assets/Sidney/Scenes/Sidney.unity", OpenSceneMode.Single);
                var town = GameObject.Find("Sidney (town)");
                SidneyTownBuilder.Root = town.transform; SidneyTownBuilder.PropsRoot = town.transform.Find("Props");
                SidneyTownBuilder.LoadLayout();
                Physics.SyncTransforms();
                Log.AddRange(Check(SidneyTownBuilder.PropsRoot));
            }
            catch (Exception e) { Log.Add("EXCEPTION " + e); }
            File.WriteAllLines(Report + "/validate.txt", Log);
        }

        // ------------------------------------------------------------ the producer
        struct Street { public Vector3 a, b; public bool junctionA, junctionB, endA, endB; public string line; }

        /// <summary>The far glow of every street lamp (SidneyLamp.Halo loads it from Resources at runtime).</summary>
        public const string HaloMaterial = "Assets/Sidney/Resources/Fx/M_LampHalo.mat";
        public static void EnsureHaloMaterial()
        {
            var shader = Shader.Find("Sidney/LampHalo");
            if (!shader) { Log.Add("FAIL Sidney/LampHalo shader missing"); return; }
            Directory.CreateDirectory(Path.GetDirectoryName(HaloMaterial));
            var m = AssetDatabase.LoadAssetAtPath<Material>(HaloMaterial);
            if (!m) { m = new Material(shader) { name = "M_LampHalo" }; AssetDatabase.CreateAsset(m, HaloMaterial); }
            m.shader = shader; m.enableInstancing = true;
            EditorUtility.SetDirty(m);
            AssetDatabase.SaveAssets();
        }

        public static void Place(Transform props)
        {
            EnsureHaloMaterial();
            var lampsRoot = props.Find("Lamps");
            if (!lampsRoot) { lampsRoot = new GameObject("Lamps").transform; lampsRoot.SetParent(props, false); }
            var old = lampsRoot.Find(RootName);
            if (old) UnityEngine.Object.DestroyImmediate(old.gameObject);
            Physics.SyncTransforms();
            var root = new GameObject(RootName).transform; root.SetParent(lampsRoot, false);
            CollectStanding();
            var prefab = SidneyTownBuilder.Prefab("Assets/Sidney/Props/sidney_lamp_basket.fbx");
            if (!prefab) { Log.Add("FAIL lamp model missing"); return; }
            // every lamp already standing (the layout's, the venues' street lamps): the new ones never double them
            var existing = lampsRoot.GetComponentsInChildren<SidneyLamp>(true).Where(l => l.lightSource && l.lightSource.range >= 9)
                .Select(l => Flat(l.transform.position)).ToList();
            int placed = 0, slid = 0, missing = 0, skippedDup = 0;
            var placedPts = new List<Vector2>();

            void Make(Vector3 p, float yaw)
            {
                var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
                go.name = "sidney_lamp";
                go.transform.SetParent(root, false);
                go.transform.SetPositionAndRotation(p, Quaternion.Euler(0, yaw, 0));
                SidneyTownBuilder.Configure(go, "sidney_lamp", new Dictionary<string, object>());
                placedPts.Add(Flat(p)); placed++;
                foreach (var r in go.GetComponentsInChildren<Renderer>()) standing.Add((r.bounds, "new lamp"));
            }

            // ---- streets
            foreach (var group in Streets().GroupBy(s => s.line))
            {
                int parity = 0;
                foreach (var st in group.OrderBy(s => Mathf.Min(s.a.x + s.a.z, s.b.x + s.b.z)))
                {
                    var dir = (st.b - st.a); float len = dir.magnitude; dir /= len;
                    var across = Vector3.Cross(Vector3.up, dir);
                    float s0 = st.junctionA ? JunctionClear : st.endA ? 2f : CornerClear;
                    float s1 = len - (st.junctionB ? JunctionClear : st.endB ? 2f : CornerClear);
                    float run = s1 - s0;
                    if (run < 4) continue;
                    int m = run < 8 ? 1 : Mathf.Max(2, Mathf.RoundToInt(run / Spacing) + 1);
                    float step = m > 1 ? run / (m - 1) : 0;
                    for (int j = 0; j < m; j++, parity++)
                    {
                        float s = m == 1 ? (s0 + s1) / 2 : s0 + j * step;
                        int side = parity % 2 == 0 ? 1 : -1;
                        // the nearest free spot: the planned side first, then the other side at the same place, then
                        // further along (FUR-2: within ±20 % of a side's spacing, which is twice the street's as the
                        // lamps alternate).  Staying close to the plan keeps the junctions lit (LGT-1).
                        bool done = false, dup = false;
                        foreach (float slide in Slides(Spacing * 2 * 0.2f))
                        {
                            float ss = s + slide;
                            if (ss < s0 - 0.01f || ss > s1 + 0.01f) continue;
                            foreach (int sd in new[] { side, -side })
                            {
                                var centre = st.a + dir * ss;
                                if (!KerbEdge(centre, across * sd, dir, out var spot)) continue;
                                var f = Flat(spot);
                                // a lamp already standing near the planned spot lights it (Beacon Avenue, the promenade):
                                // leave the spot out; a lamp near a fallback spot only rules that fallback out
                                if (existing.Concat(placedPts).Any(q => (q - f).sqrMagnitude < DuplicateClear * DuplicateClear))
                                {
                                    if (Mathf.Abs(slide) < 0.01f && sd == side) { dup = true; break; }
                                    continue;
                                }
                                if (Blocked(spot)) continue;
                                Make(spot, Quaternion.LookRotation(-across * sd).eulerAngles.y);
                                if (Mathf.Abs(slide) > 0.01f || sd != side) slid++;
                                done = true; break;
                            }
                            if (done || dup) break;
                        }
                        if (dup) skippedDup++;
                        else if (!done)
                        {
                            missing++;
                            var why = KerbEdge(st.a + dir * s, across * side, dir, out var at) ? Blocker(at) ?? "?" : "no pavement behind the kerb";
                            Log.Add("no free kerb-side spot on " + st.line + " at " + Fmt(st.a + dir * s) + " (" + why + ")");
                        }
                    }
                }
            }

            // ---- park paths
            var paths = SidneyTownBuilder.Layout.D("paths");
            foreach (var key in new[] { "park_inner", "promenade_park" })
            {
                if (paths == null || !paths.TryGetValue(key, out var raw)) continue;
                var pts = ((List<object>)raw).Cast<List<object>>().Select(SidneyJson.ToV3).ToList();
                float total = 0; for (int i = 1; i < pts.Count; i++) total += Vector3.Distance(Flat3(pts[i - 1]), Flat3(pts[i]));
                int m = Mathf.Max(2, Mathf.RoundToInt(total / PathSpacing) + 1);
                for (int j = 0; j < m; j++)
                {
                    float target = total * (j + 0.5f) / m;
                    bool done = false, dup = false;
                    int planned = j % 2 == 0 ? 1 : -1;
                    foreach (int sd in new[] { planned, -planned })
                    {
                        foreach (float slide in Slides(PathSpacing * 0.2f))
                        {
                            if (!AlongPath(pts, target + slide, out var c, out var tangent)) continue;
                            var across = Vector3.Cross(Vector3.up, tangent) * sd;
                            var spot = c + across * 2.45f;           // the path is 3.3 m wide (SidneyTownEnvironment.ContinuousParkPath)
                            if (SidneySurface.ClassAt(spot) != SidneySurface.None) continue;
                            if (!Ground(spot, out float y)) continue;
                            spot.y = y;
                            var f = Flat(spot);
                            if (existing.Concat(placedPts).Any(q => (q - f).sqrMagnitude < DuplicateClear * DuplicateClear))
                            {
                                if (Mathf.Abs(slide) < 0.01f && sd == planned) { dup = true; break; }
                                continue;
                            }
                            if (Blocked(spot)) continue;
                            Make(spot, Quaternion.LookRotation(-across).eulerAngles.y);
                            if (Mathf.Abs(slide) > 0.01f) slid++;
                            done = true; break;
                        }
                        if (done || dup) break;
                    }
                    if (dup) skippedDup++;
                    else if (!done) { missing++; Log.Add("no free spot beside " + key + " at " + (target).ToString("0") + " m"); }
                }
            }
            Log.Add("street lighting: " + placed + " lamps placed (" + slid + " slid off a taken spot), " + skippedDup + " spots already lit by an existing lamp, " + missing + " spots with no free place");
        }

        static IEnumerable<float> Slides(float max)
        {
            yield return 0;
            for (float d = 0.5f; d <= max + 0.01f; d += 0.5f) { yield return d; yield return -d; }
        }

        /// <summary>The street graph's edges, collinear runs grouped into lines, each continued past a dead-end node as far
        /// as the surface plan still has road.</summary>
        static List<Street> Streets()
        {
            var adj = Adjacency();
            var list = new List<Street>();
            foreach (var (a, b) in SidCozyData.Edges)
            {
                var pa = SidCozyData.Nodes[a]; var pb = SidCozyData.Nodes[b];
                // a node on no other edge is a road end (lit right up to it), unless it is the roundabout (a junction)
                bool RoadEnd(string n) => adj[n].Count == 1 && Vector3.Distance(SidCozyData.Nodes[n], SidCozyData.Roundabout) > SidCozyData.RoundaboutR + 8;
                bool Junction(string n) => adj[n].Count >= 3 || (adj[n].Count == 1 && !RoadEnd(n));
                list.Add(new Street { a = pa, b = pb, junctionA = Junction(a), junctionB = Junction(b), endA = RoadEnd(a), endB = RoadEnd(b), line = LineName(pa, pb) });
                // a node with nothing beyond it along this edge: follow the road on (the dead-end stubs)
                int extended = 0;
                foreach (var (n, from) in new[] { (b, a), (a, b) })
                {
                    var p = SidCozyData.Nodes[n]; var d = (p - SidCozyData.Nodes[from]).normalized;
                    if (adj[n].Any(o => Vector3.Dot((SidCozyData.Nodes[o] - p).normalized, d) > 0.9f)) continue;
                    float end = 0;
                    for (float s = 1; s < 120; s += 1) { if (SidneySurface.ClassAt(p + d * s) != SidneySurface.Road) break; end = s; }
                    if (end < 15) continue;
                    // the street runs on past this node: no end clearance there on either piece
                    var last = list[list.Count - 1 - extended];
                    if (n == b) last.endB = false; else last.endA = false;
                    list[list.Count - 1 - extended] = last;
                    list.Add(new Street { a = p, b = p + d * end, junctionA = Junction(n), endB = true, line = LineName(pa, pb) }); extended++;
                }
            }
            return list;
        }

        static Dictionary<string, List<string>> Adjacency()
        {
            SidCozyData.Load();
            var adj = new Dictionary<string, List<string>>();
            foreach (var (a, b) in SidCozyData.Edges)
            {
                if (!adj.ContainsKey(a)) adj[a] = new List<string>();
                if (!adj.ContainsKey(b)) adj[b] = new List<string>();
                adj[a].Add(b); adj[b].Add(a);
            }
            return adj;
        }

        /// <summary>Both kerb ends of every zebra crossing (SidneyStreets.Crosswalks: the legs of junctions of degree 3+),
        /// as short segments along the kerb.</summary>
        static List<(Vector2 a, Vector2 b)> Landings()
        {
            var adj = Adjacency(); var list = new List<(Vector2, Vector2)>();
            foreach (var kv in adj)
            {
                if (kv.Value.Count < 3) continue;
                var p = SidCozyData.Nodes[kv.Key];
                foreach (var nb in kv.Value)
                {
                    var dir = (SidCozyData.Nodes[nb] - p).normalized; var across = Vector3.Cross(Vector3.up, dir);
                    float start = SidTraffic.CrosswalkStart(SidTraffic.CrossHalf(kv.Key, -dir, adj)), hw = SidTraffic.HalfWidth(kv.Key, nb);
                    foreach (float sd in new[] { -1f, 1f })
                        list.Add((Flat(p + dir * start + across * sd * hw), Flat(p + dir * (start + SidTraffic.CrosswalkWidth) + across * sd * hw)));
                }
            }
            return list;
        }

        static float SegDist(Vector2 p, Vector2 a, Vector2 b)
        {
            var ab = b - a; float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / Mathf.Max(ab.sqrMagnitude, 1e-5f));
            return Vector2.Distance(p, a + ab * t);
        }

        static string LineName(Vector3 a, Vector3 b) => Mathf.Abs(a.z - b.z) < 0.5f ? "avenue z=" + a.z.ToString("0") : "street x=" + a.x.ToString("0");

        /// <summary>The pavement spot just behind the kerb on one side of a street point: first pavement cell after the road,
        /// plus <see cref="KerbInset"/>, with pavement continuing a metre either way along the street.</summary>
        static bool KerbEdge(Vector3 centre, Vector3 outward, Vector3 along, out Vector3 spot)
        {
            spot = default;
            bool kerb = false, road = false;
            for (float o = 3f; o < 11f; o += 0.25f)
            {
                var q = centre + outward * o;
                var c = SidneySurface.ClassAt(q);
                if (c == SidneySurface.Kerb || c == SidneySurface.Round) { kerb = true; continue; }
                if (c == SidneySurface.Road) { if (kerb) return false; road = true; continue; }
                // the first pavement cell out from the road (behind the kerb; a few street ends have no kerb cells)
                if (c != SidneySurface.Pave || !(kerb || road)) return false;
                spot = centre + outward * (o + KerbInset);
                foreach (var t in new[] { -1f, 1f, 0f })
                    if (SidneySurface.ClassAt(spot + along * t) != SidneySurface.Pave) return false;
                float y = SidneySurface.Top(spot); if (float.IsNaN(y)) return false;
                spot.y = y;
                return true;
            }
            return false;
        }

        /// <summary>Anything standing within reach of a lamp pole at p: colliders and visible objects (trees, parked cars,
        /// signs, benches, awnings, mailboxes...), the ground and flat paving excepted.</summary>
        static List<(Bounds b, string name)> standing;
        static void CollectStanding()
        {
            standing = new List<(Bounds, string)>();
            foreach (var r in UnityEngine.Object.FindObjectsByType<Renderer>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            {
                if (r is ParticleSystemRenderer || !r.enabled) continue;
                var b = r.bounds;
                if (b.size.y < 0.35f || b.extents.x > 15 || b.extents.z > 15 || b.max.y < 0.3f || b.min.y > 6f) continue;
                standing.Add((b, NameOf(r.transform)));
            }
        }
        static string NameOf(Transform t) => t.parent ? (t.parent.parent ? t.parent.parent.name + "/" : "") + t.parent.name + "/" + t.name : t.name;
        /// <summary>What stands in the way of a lamp pole at p (null if nothing).</summary>
        static string Blocker(Vector3 p)
        {
            foreach (var c in Physics.OverlapCapsule(p + Vector3.up * 0.4f, p + Vector3.up * 3.8f, 0.55f, ~0, QueryTriggerInteraction.Ignore))
            {
                var b = c.bounds;
                if (b.size.y < 0.45f || b.extents.x > 25 || b.extents.z > 25) continue;
                return "collider " + NameOf(c.transform);
            }
            var probe = new Bounds(p + Vector3.up * 2f, new Vector3(1.7f, 3.2f, 1.7f));
            if (standing == null) CollectStanding();
            foreach (var (b, name) in standing) if (b.Intersects(probe)) return name;
            return null;
        }
        static bool Blocked(Vector3 p) => Blocker(p) != null;

        static bool Ground(Vector3 p, out float y)
        {
            y = 0;
            foreach (var h in Physics.RaycastAll(new Vector3(p.x, 30, p.z), Vector3.down, 60, GroundMask, QueryTriggerInteraction.Ignore).OrderBy(h => h.distance))
            {
                if (h.collider.GetComponentInParent<SidneyLamp>()) continue;             // a lamp of this pass (the check)
                if (h.collider.bounds.size.y > 1.2f && h.collider.bounds.extents.x < 25) return false;   // something standing there
                y = h.point.y; return true;
            }
            return false;
        }

        static bool AlongPath(List<Vector3> pts, float dist, out Vector3 at, out Vector3 tangent)
        {
            at = default; tangent = default;
            if (dist < 0) return false;
            for (int i = 1; i < pts.Count; i++)
            {
                var a = Flat3(pts[i - 1]); var b = Flat3(pts[i]); float l = Vector3.Distance(a, b);
                if (dist <= l) { at = Vector3.Lerp(a, b, l > 0 ? dist / l : 0); tangent = (b - a).normalized; return true; }
                dist -= l;
            }
            return false;
        }

        static Vector2 Flat(Vector3 p) => new Vector2(p.x, p.z);
        static Vector3 Flat3(Vector3 p) => new Vector3(p.x, 0, p.z);
        static string Fmt(Vector3 p) => "(" + p.x.ToString("0.0") + ", " + p.z.ToString("0.0") + ")";

        // ------------------------------------------------------------ the checks (TOWN_RULES LGT-1..3, FUR-1/2/5)
        public static List<string> Check(Transform props)
        {
            var o = new List<string>();
            var lamps = props.GetComponentsInChildren<SidneyLamp>(true).Where(l => l.lightSource && l.lightSource.range >= 9).ToList();
            var pts = lamps.Select(l => Flat(l.transform.position)).ToList();
            var ours = props.Find("Lamps/" + RootName);
            var mine = ours ? ours.GetComponentsInChildren<SidneyLamp>(true).ToList() : new List<SidneyLamp>();
            o.Add("street lamps in town: " + lamps.Count + " (this pass: " + mine.Count + ")");
            // LGT-1: no point of any street (graph + stubs) or park path further than 16 m from a street lamp
            int samples = 0, dark = 0, worstRun = 0;
            foreach (var st in Streets())
            {
                var d = st.b - st.a; float len = d.magnitude; int run = 0;
                for (float s = 0; s <= len; s += 2)
                {
                    var p = Flat(st.a + d / len * s); samples++;
                    if (pts.Any(q => (q - p).sqrMagnitude < 16f * 16f)) { if (run >= 2) o.Add("  dark " + run + " m on " + st.line + " ending at " + Fmt(st.a + d / len * s)); run = 0; continue; }
                    dark++; run += 2; worstRun = Mathf.Max(worstRun, run);
                }
                if (run >= 2) o.Add("  dark " + run + " m on " + st.line + " to its end " + Fmt(st.b));
            }
            // ... and every walk: the waterfront walkway, the park paths, the fishing pier (layout paths)
            var walks = SidneyTownBuilder.Layout.D("paths");
            foreach (var key in new[] { "promenade_south", "park_inner", "promenade_park", "fishing_pier" })
            {
                if (walks == null || !walks.TryGetValue(key, out var raw)) continue;
                var wp = ((List<object>)raw).Cast<List<object>>().Select(SidneyJson.ToV3).ToList();
                int run = 0;
                for (int i = 1; i < wp.Count; i++)
                {
                    var a = Flat(wp[i - 1]); var b = Flat(wp[i]); int m = Mathf.Max(1, Mathf.CeilToInt(Vector2.Distance(a, b) / 2f));
                    for (int k = i == 1 ? 0 : 1; k <= m; k++)
                    {
                        var p = Vector2.Lerp(a, b, k / (float)m); samples++;
                        if (pts.Any(q => (q - p).sqrMagnitude < 16f * 16f)) { if (run >= 2) o.Add("  dark " + run + " m on " + key + " ending at (" + p.x.ToString("0.0") + ", " + p.y.ToString("0.0") + ")"); run = 0; continue; }
                        dark++; run += 2; worstRun = Mathf.Max(worstRun, run);
                    }
                }
                if (run >= 2) o.Add("  dark " + run + " m on " + key + " to its end");
            }
            o.Add((dark == 0 ? "PASS" : "FAIL") + " LGT-1 every street and walk point within 16 m of a street lamp: " + dark + " of " + samples + " samples dark, longest dark stretch " + worstRun + " m");
            // FUR-2 / LGT-2: on the pavement or park ground, never road or kerb; FUR-1: 2 m from crosswalk landings (the junction clearance)
            int onRoad = mine.Count(l => { var c = SidneySurface.ClassAt(l.transform.position); return c == SidneySurface.Road || c == SidneySurface.Kerb || c == SidneySurface.Round; });
            o.Add((onRoad == 0 ? "PASS" : "FAIL") + " FUR-2 no new lamp on road or kerb (" + onRoad + ")");
            int nearLanding = mine.Count(l => Landings().Any(seg => SegDist(Flat(l.transform.position), seg.a, seg.b) < 2f));
            o.Add((nearLanding == 0 ? "PASS" : "FAIL") + " XW-4 no new lamp within 2 m of a crosswalk landing (" + nearLanding + ")");
            // FUR-5: no duplicates
            int dups = 0;
            for (int i = 0; i < lamps.Count; i++) for (int j = i + 1; j < lamps.Count; j++) if ((pts[i] - pts[j]).sqrMagnitude < 4f * 4f) dups++;
            o.Add((dups == 0 ? "PASS" : "FAIL") + " FUR-5 no two street lamps within 4 m (" + dups + ")");
            // FUR-4: grounded
            int floating = 0;
            foreach (var l in mine)
            {
                var p = l.transform.position; float y = SidneySurface.Top(p);
                if (float.IsNaN(y)) Ground(p, out y);
                if (Mathf.Abs(y - p.y) > 0.05f) { floating++; o.Add("  not grounded: " + Fmt(p) + " y " + p.y.ToString("0.00") + " ground " + y.ToString("0.00")); }
            }
            o.Add((floating == 0 ? "PASS" : "FAIL") + " FUR-4 every new lamp stands on the ground (" + floating + ")");
            return o;
        }
    }
}
