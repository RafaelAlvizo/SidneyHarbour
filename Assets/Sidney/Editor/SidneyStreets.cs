using System.IO;
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Rendering;
using UnityEditor;
using SidneyHarbor.Game;

namespace SidneyHarbor.EditorTools
{
    /// <summary>v0.8 town dressing: zebra crossings and walk-only-there navigation, traffic lights,
    /// a sweep that clears furniture off the roads, mountains and forested islands on the horizon,
    /// boats on the water, and butterflies / cherry petals.</summary>
    public static class SidneyStreets
    {
        const string PropDir = "Assets/Sidney/Props/";
        public static List<string> Log = new List<string>();
        static readonly int GroundMask = ~((1 << 2) | (1 << 4));

        static Dictionary<string, List<string>> Adj()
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
        /// <summary>Flip every triangle if the first one doesn't face the way we want.</summary>
        static void FaceTowards(List<int> tri, List<Vector3> v, Func<Vector3, Vector3> wantAt)
        {
            if (tri.Count < 3) return;
            var n = Vector3.zero; var at = Vector3.zero;
            for (int i = 0; i < tri.Count; i += 3)
            {
                var c = Vector3.Cross(v[tri[i + 1]] - v[tri[i]], v[tri[i + 2]] - v[tri[i]]);
                if (c.sqrMagnitude > n.sqrMagnitude) { n = c; at = (v[tri[i]] + v[tri[i + 1]] + v[tri[i + 2]]) / 3; }
            }
            if (Vector3.Dot(n, wantAt(at)) >= 0) return;
            for (int i = 0; i < tri.Count; i += 3) { int t = tri[i + 1]; tri[i + 1] = tri[i + 2]; tri[i + 2] = t; }
        }
        static float Ground(float x, float z, float fallback = 0.1f)
        {
            var hits = Physics.RaycastAll(new Vector3(x, 40, z), Vector3.down, 80, GroundMask, QueryTriggerInteraction.Ignore);
            float best = float.NegativeInfinity;
            foreach (var h in hits) if (SidneyScenePolish.IsGround(h.collider) && h.normal.y > .6f) best = Mathf.Max(best, h.point.y);
            return float.IsNegativeInfinity(best) ? fallback : best;
        }

        /// <summary>Paved stretches of every street leg: [from, to] distances from node a, excluding the
        /// zebra crossing near each end.  (center, forward, halfWidth, length)</summary>
        static IEnumerable<(Vector3 c, Vector3 dir, float hw, float len)> RoadPieces(Dictionary<string, List<string>> adj)
        {
            foreach (var (a, b) in SidCozyData.Edges)
            {
                var pa = SidCozyData.Nodes[a]; var pb = SidCozyData.Nodes[b];
                var dir = (pb - pa).normalized; float L = Vector3.Distance(pa, pb);
                float hw = SidTraffic.HalfWidth(a, b);
                float sa = Crossing(a, b, adj) ? SidTraffic.CrosswalkStart(SidTraffic.CrossHalf(a, -dir, adj)) : -.5f;
                float sb = Crossing(b, a, adj) ? SidTraffic.CrosswalkStart(SidTraffic.CrossHalf(b, dir, adj)) : -.5f;
                float w = SidTraffic.CrosswalkWidth;
                float wa = Crossing(a, b, adj) ? w : 0, wb = Crossing(b, a, adj) ? w : 0;
                foreach (var (d0, d1) in new[] { (-0.5f, sa), (sa + wa, L - sb - wb), (L - sb, L + 0.5f) })
                    if (d1 - d0 > 0.2f) yield return (pa + dir * ((d0 + d1) / 2), dir, hw, d1 - d0);
            }
        }

        /// <summary>Navmesh 'not walkable' boxes over the roads: townsfolk keep to the pavements and
        /// cross only at the zebra crossings.</summary>
        public static List<NavMeshBuildSource> RoadBlockers()
        {
            var adj = Adj(); var list = new List<NavMeshBuildSource>();
            foreach (var (c, dir, hw, len) in RoadPieces(adj))
            {
                var p = c; p.y = Ground(c.x, c.z);
                list.Add(new NavMeshBuildSource
                {
                    shape = NavMeshBuildSourceShape.ModifierBox, area = 1,
                    transform = Matrix4x4.TRS(p, Quaternion.LookRotation(dir), Vector3.one),
                    size = new Vector3(hw * 2 - 0.4f, 6f, len)
                });
            }
            Log.Add("road blockers " + list.Count);
            return list;
        }

        // ------------------------------------------------------------ zebra crossings + traffic lights
        static bool Crossing(string node, string neighbor, Dictionary<string, List<string>> adj)
        {
            if (!adj.TryGetValue(node, out var connected) || connected.Count < 3) return false;
            var p = SidCozyData.Nodes[node]; var direction = (SidCozyData.Nodes[neighbor] - p).normalized;
            float start = SidTraffic.CrosswalkStart(SidTraffic.CrossHalf(node, -direction, adj));
            var across = Vector3.Cross(Vector3.up, direction);
            float width = SidTraffic.HalfWidth(node, neighbor);
            foreach (float along in new[] { start + .2f, start + SidTraffic.CrosswalkWidth - .2f })
                foreach (float offset in new[] { -width + .65f, 0, width - .65f })
                    if (SidneySurface.ClassAt(p + direction * along + across * offset) != SidneySurface.Road) return false;
            return true;
        }

        public static void RebuildCrosswalks(Transform root)
        {
            var parent = root.Find("Streets");
            if (!parent) { parent = new GameObject("Streets").transform; parent.SetParent(root); }
            foreach (var old in parent.GetComponentsInChildren<MeshFilter>(true).Where(m => m.name == "Zebra crossings").ToArray())
                UnityEngine.Object.DestroyImmediate(old.gameObject);
            Crosswalks(parent, Adj());
        }

        static void Crosswalks(Transform parent, Dictionary<string, List<string>> adj)
        {
            // Only supported legs of actual intersections. Dead ends and plaza entrances are pedestrian space.
            var v = new List<Vector3>(); var col = new List<Color>(); var tri = new List<int>();
            void Quad(Vector3 c, Vector3 along, Vector3 across, float l, float w)
            {
                int i = v.Count;
                foreach (var (sa, sw) in new[] { (-1, -1), (-1, 1), (1, 1), (1, -1) })
                {
                    var p = c + along * (sa * l / 2) + across * (sw * w / 2); p.y = SidneySurface.RoadY + 0.025f;
                    v.Add(p); col.Add(new Color(0.97f, 0.96f, 0.93f));
                }
                tri.AddRange(new[] { i, i + 1, i + 2, i, i + 2, i + 3 });
            }
            int bands = 0;
            foreach (var node in adj.Keys)
                foreach (var nb in adj[node])
                {
                    if (!Crossing(node, nb, adj)) continue;
                    var p = SidCozyData.Nodes[node]; var dir = (SidCozyData.Nodes[nb] - p).normalized;
                    float hw = SidTraffic.HalfWidth(node, nb);
                    float s = SidTraffic.CrosswalkStart(SidTraffic.CrossHalf(node, -dir, adj));
                    var across = Vector3.Cross(Vector3.up, dir);
                    var mid = p + dir * (s + SidTraffic.CrosswalkWidth / 2);
                    for (float x = -hw + 0.6f; x <= hw - 0.5f; x += 0.95f) Quad(mid + across * x, dir, across, SidTraffic.CrosswalkWidth - 0.3f, 0.5f);
                    bands++;
                }
            FaceTowards(tri, v, _ => Vector3.up);
            var mesh = new Mesh { indexFormat = IndexFormat.UInt32 }; mesh.SetVertices(v); mesh.SetColors(col); mesh.SetTriangles(tri, 0);
            mesh.SetUVs(0, v.Select(q => new Vector2(q.x, q.z)).ToList()); mesh.RecalculateNormals(); mesh.RecalculateBounds();
            AssetDatabase.DeleteAsset("Assets/Sidney/Town/Generated/Crosswalks.asset"); AssetDatabase.CreateAsset(mesh, "Assets/Sidney/Town/Generated/Crosswalks.asset");
            var zg = new GameObject("Zebra crossings"); zg.transform.SetParent(parent);
            zg.AddComponent<MeshFilter>().sharedMesh = mesh;
            var zr = zg.AddComponent<MeshRenderer>(); zr.sharedMaterial = SidneyCozyTown.ToyMat("M_Zebra", Color.white); zr.shadowCastingMode = ShadowCastingMode.Off;
            Log.Add("zebra crossings " + bands);
        }

        public static void Streets(Transform root)
        {
            var adj = Adj();
            var parent = new GameObject("Streets").transform; parent.SetParent(root);
            Crosswalks(parent, adj);
            // traffic lights at every junction where three or more streets meet
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PropDir + "traffic_light.fbx");
            if (!prefab) { Log.Add("missing traffic_light.fbx"); return; }
            var mats = new[]
            {
                SidneyCozyTown.StdMat("M_SignalRed", SidUI.Hex("#FF5A48"), new Color(4.2f, 0.7f, 0.5f)), SidneyCozyTown.StdMat("M_SignalAmber", SidUI.Hex("#FFC23A"), new Color(4f, 2.4f, 0.4f)),
                SidneyCozyTown.StdMat("M_SignalGreen", SidUI.Hex("#4FE38A"), new Color(0.6f, 3.6f, 1.4f)),
                SidneyCozyTown.StdMat("M_SignalRedOff", SidUI.Hex("#4A2622"), Color.black), SidneyCozyTown.StdMat("M_SignalAmberOff", SidUI.Hex("#4A3F22"), Color.black),
                SidneyCozyTown.StdMat("M_SignalGreenOff", SidUI.Hex("#22402E"), Color.black)
            };
            int junctions = 0, poles = 0;
            foreach (var node in adj.Keys.Where(n => adj[n].Count >= 3).OrderBy(n => n))
            {
                var jp = SidCozyData.Nodes[node];
                var jg = new GameObject("Signal " + node); jg.transform.SetParent(parent); jg.transform.position = jp;
                var sig = jg.AddComponent<SidSignal>(); sig.node = node; sig.offset = (junctions * 7.3f) % 30f;
                sig.redOn = mats[0]; sig.amberOn = mats[1]; sig.greenOn = mats[2]; sig.redOff = mats[3]; sig.amberOff = mats[4]; sig.greenOff = mats[5];
                var lamps = new List<Renderer>(); var axes = new List<int>();
                foreach (var nb in adj[node])
                {
                    var inDir = (jp - SidCozyData.Nodes[nb]).normalized;
                    var pole = (GameObject)PrefabUtility.InstantiatePrefab(prefab); pole.transform.SetParent(jg.transform);
                    var (pos, rot) = SignalPose(node, nb, adj);
                    pole.transform.SetPositionAndRotation(pos, rot);
                    var cap = pole.AddComponent<CapsuleCollider>(); cap.radius = 0.14f; cap.height = 4.8f; cap.center = new Vector3(0, 2.4f, 0);
                    var rs = pole.GetComponentsInChildren<Renderer>();
                    foreach (var nm in new[] { "Lamp_R", "Lamp_Y", "Lamp_G" }) lamps.Add(rs.FirstOrDefault(r => r.name.StartsWith(nm)));
                    axes.Add(SidSignal.Axis(inDir));
                    poles++;
                }
                sig.lamps = lamps.ToArray(); sig.poleAxis = axes.ToArray();
                junctions++;
            }
            Log.Add("traffic lights: junctions " + junctions + " poles " + poles);
        }

        /// <summary>Where the signal pole of the leg node-nb stands: on the pavement just behind the kerb, past the crossing,
        /// on the right of the traffic arriving along that leg.</summary>
        static (Vector3 pos, Quaternion rot) SignalPose(string node, string nb, Dictionary<string, List<string>> adj)
        {
            var jp = SidCozyData.Nodes[node];
            var inDir = (jp - SidCozyData.Nodes[nb]).normalized; var right = Vector3.Cross(Vector3.up, inDir);
            float hw = SidTraffic.HalfWidth(node, nb), s = SidTraffic.CrosswalkStart(SidTraffic.CrossHalf(node, inDir, adj));
            var pos = jp - inDir * (s + SidTraffic.CrosswalkWidth + 0.8f) + right * (hw + 0.9f);
            return (new Vector3(pos.x, Ground(pos.x, pos.z), pos.z), Quaternion.LookRotation(-inDir));
        }

        /// <summary>The saved scene: stand every junction's existing signal poles where SignalPose puts them now (after the
        /// streets changed width).  The signals keep their state and lamps; only the poles move.  Returns the poles placed.</summary>
        public static int PlaceSignals(Transform streets)
        {
            var adj = Adj(); int placed = 0;
            foreach (var sig in streets.GetComponentsInChildren<SidSignal>(true))
            {
                if (!adj.TryGetValue(sig.node, out var legs)) { Log.Add("REVIEW signal " + sig.node + ": not a node of the street graph"); continue; }
                var poles = sig.transform.Cast<Transform>().Where(t => t.name.StartsWith("traffic_light", StringComparison.Ordinal)).ToList();
                if (poles.Count != legs.Count) { Log.Add("REVIEW signal " + sig.node + ": " + poles.Count + " poles for " + legs.Count + " legs; left as they are"); continue; }
                for (int k = 0; k < legs.Count; k++) { var (pos, rot) = SignalPose(sig.node, legs[k], adj); poles[k].SetPositionAndRotation(pos, rot); placed++; }
            }
            Log.Add("signal poles placed " + placed);
            return placed;
        }

        /// <summary>Anything that ended up standing in the roadway (benches, café chairs, boards, planters,
        /// trees, lamps…) is removed.  Parked cars and the street furniture of the roads themselves stay.</summary>
        public static void ClearRoads(params Transform[] roots)
        {
            var adj = Adj();
            var pieces = SidCozyData.Edges.Select(e => (a: SidCozyData.Nodes[e.a], b: SidCozyData.Nodes[e.b], hw: SidTraffic.HalfWidth(e.a, e.b))).ToList();
            string[] movable = { "bench", "picnic", "a_board", "furn_", "bin", "planter", "flowerbed", "street_tree", "park_tree", "garden_tree", "shrub", "hedge", "sidney_lamp", "boulder", "driftwood", "life_ring", "mailbox", "tree_" };
            int n = 0;
            foreach (var root in roots)
            {
                if (!root) continue;
                foreach (Transform t in root.Cast<Transform>().ToList())
                {
                    if (!movable.Any(m => t.name.StartsWith(m))) continue;
                    var p = t.position; p.y = 0;
                    bool onRoad = pieces.Any(e =>
                    {
                        var d = e.b - e.a; float u = Mathf.Clamp01(Vector3.Dot(p - e.a, d) / d.sqrMagnitude);
                        return Vector3.Distance(p, e.a + d * u) < e.hw - 0.4f;
                    });
                    if (onRoad) { UnityEngine.Object.DestroyImmediate(t.gameObject); n++; }
                }
            }
            Log.Add("cleared from roads " + n);
        }

        // ------------------------------------------------------------ the world beyond: mountains and islands
        public static void Backdrop(Transform root)
        {
            var parent = new GameObject("Mountains").transform; parent.SetParent(root);
            // Sidney/Backdrop: lit, with its own gentle aerial haze instead of the scene fog (which washes them out)
            string mpath = "Assets/Sidney/Town/Generated/M_Mountains.mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(mpath);
            if (!mat) { mat = new Material(Shader.Find("Sidney/Backdrop")); AssetDatabase.CreateAsset(mat, mpath); }
            mat.shader = Shader.Find("Sidney/Backdrop"); mat.SetColor("_Color", Color.white); mat.SetFloat("_Haze", 0.055f); EditorUtility.SetDirty(mat);
            var center = new Vector3(-120, 0, 0);
            var rng = new System.Random(48);
            float Noise(float a, float f, float seed) => Mathf.PerlinNoise(Mathf.Cos(a) * f + seed, Mathf.Sin(a) * f + seed * 0.7f);
            void Ring(string name, float R, float depth, float h0, float h1, Color lo, Color hi, Func<float, bool> keep, float peakAt = -1, float peakH = 0, float snow = 9999)
            {
                int N = 360; var v = new List<Vector3>(); var c = new List<Color>(); var tri = new List<int>();
                float seed = (float)rng.NextDouble() * 50;
                for (int i = 0; i <= N; i++)
                {
                    float a = i / (float)N * Mathf.PI * 2;
                    var dir = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
                    float n1 = Noise(a, 2.2f, seed), n2 = Noise(a, 7f, seed + 9);
                    float h = Mathf.Lerp(h0, h1, Mathf.Pow(n1, 1.4f)) + n2 * (h1 - h0) * 0.18f;
                    if (peakAt >= 0) { float d = Mathf.DeltaAngle(a * Mathf.Rad2Deg, peakAt) / 9f; h += peakH * Mathf.Exp(-d * d); }
                    if (!keep(a)) h = -25;
                    var front = center + dir * R; front.y = -25;
                    var top = center + dir * (R + depth * 0.5f); top.y = h;
                    var back = center + dir * (R + depth); back.y = -25;
                    v.Add(front); v.Add(top); v.Add(back);
                    Color ht = Color.Lerp(lo, hi, Mathf.Clamp01(h / Mathf.Max(1, h1)));
                    if (h > snow) ht = Color.Lerp(ht, new Color(0.97f, 0.97f, 1f), 0.85f);
                    c.Add(lo); c.Add(ht); c.Add(lo);
                }
                for (int i = 0; i < N; i++)
                {
                    int k = i * 3, m = (i + 1) * 3;
                    tri.AddRange(new[] { k, k + 1, m + 1, k, m + 1, m });                 // the slope facing the town
                }
                FaceTowards(tri, v, q => { var d = center - q; d.y = 0; return d.normalized; });
                var mesh = new Mesh { indexFormat = IndexFormat.UInt32 }; mesh.SetVertices(v); mesh.SetColors(c); mesh.SetTriangles(tri, 0);
                mesh.RecalculateNormals(); mesh.RecalculateBounds();
                AssetDatabase.DeleteAsset("Assets/Sidney/Town/Generated/" + name + ".asset"); AssetDatabase.CreateAsset(mesh, "Assets/Sidney/Town/Generated/" + name + ".asset");
                var go = new GameObject(name); go.transform.SetParent(parent);
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                var mr = go.AddComponent<MeshRenderer>(); mr.sharedMaterial = mat; mr.shadowCastingMode = ShadowCastingMode.Off; mr.receiveShadows = false;
            }
            // near forested hills behind the town (not over the sea to the east), a blue-green range, and far
            // hazy peaks all round with one big snowy volcano over the strait, like Mount Baker
            Ring("Hills near", 820, 260, 40, 140, SidUI.Hex("#24582F"), SidUI.Hex("#3F7D3E"), a => Mathf.Cos(a) < 0.25f);
            Ring("Range mid", 1600, 500, 120, 340, SidUI.Hex("#2B5646"), SidUI.Hex("#4F7F6A"), a => true);
            Ring("Peaks far", 2900, 900, 260, 720, SidUI.Hex("#46658F"), SidUI.Hex("#7E98BC"), a => true, peakAt: -20f, peakH: 650, snow: 860);
            // forested islands out in the strait
            var forest = SidneyCozyTown.Mat("M_Forest"); int trees = 0;
            foreach (var (pos, size) in new[] { (new Vector3(420, -14, -230), new Vector3(170, 34, 110)), (new Vector3(600, -14, 140), new Vector3(240, 42, 140)), (new Vector3(360, -15, 330), new Vector3(120, 30, 80)), (new Vector3(820, -16, -420), new Vector3(300, 50, 160)) })
            {
                var h = GameObject.CreatePrimitive(PrimitiveType.Sphere); h.name = "Island"; h.transform.SetParent(parent);
                h.transform.position = pos; h.transform.localScale = size;
                var r = h.GetComponent<Renderer>(); r.sharedMaterial = forest; r.shadowCastingMode = ShadowCastingMode.Off;
                UnityEngine.Object.DestroyImmediate(h.GetComponent<Collider>());
                for (int k = 0; k < 26; k++)
                {
                    float a = (float)rng.NextDouble() * Mathf.PI * 2, rr = Mathf.Sqrt((float)rng.NextDouble()) * 0.8f;
                    var lp = new Vector3(Mathf.Cos(a) * rr * size.x / 2, 0, Mathf.Sin(a) * rr * size.z / 2);
                    float hy = pos.y + size.y / 2 * Mathf.Sqrt(Mathf.Max(0, 1 - rr * rr));
                    var tp = AssetDatabase.LoadAssetAtPath<GameObject>(PropDir + "tree_fir_" + rng.Next(3) + ".fbx"); if (!tp) break;
                    var t = (GameObject)PrefabUtility.InstantiatePrefab(tp); t.transform.SetParent(parent);
                    t.transform.position = new Vector3(pos.x + lp.x, hy - 1.2f, pos.z + lp.z); t.transform.localScale = Vector3.one * (2.5f + (float)rng.NextDouble() * 1.5f);
                    foreach (var mr in t.GetComponentsInChildren<MeshRenderer>()) mr.shadowCastingMode = ShadowCastingMode.Off;
                    trees++;
                }
            }
            Log.Add("mountains 3 rings, islands 4 with " + trees + " firs");
        }

        // ------------------------------------------------------------ backyards and rooftop gardens
        /// <summary>Fills empty lawns (backyards, verges) with trees, shrubs, flower beds and the odd bench,
        /// and turns big bare flat roofs into little rooftop gardens.</summary>
        public static void Dress(Transform root, Vector3 keepClear)
        {
            var parent = new GameObject("Garden dressing").transform; parent.SetParent(root);
            var map = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Sidney/Resources/sidney_map.png");
            var pieces = SidCozyData.Edges.Select(e => (a: SidCozyData.Nodes[e.a], b: SidCozyData.Nodes[e.b], hw: SidTraffic.HalfWidth(e.a, e.b))).ToList();
            float RoadDist(Vector3 p)
            {
                p.y = 0; float best = 999;
                foreach (var e in pieces) { var d = e.b - e.a; float u = Mathf.Clamp01(Vector3.Dot(p - e.a, d) / d.sqrMagnitude); best = Mathf.Min(best, Vector3.Distance(p, e.a + d * u) - e.hw); }
                return best;
            }
            bool Grass(Vector3 p)
            {
                if (!map || !map.isReadable) return true;
                var c = map.GetPixelBilinear((p.x + 420f) / 640f, (p.z + 300f) / 560f);
                return c.g > c.r + 0.04f && c.g > c.b + 0.05f;
            }
            GameObject P(string id) => AssetDatabase.LoadAssetAtPath<GameObject>(PropDir + id + ".fbx");
            var rng = new System.Random(808);
            string[] trees = { "tree_maple_0", "tree_maple_1", "tree_maple_2", "tree_oak_0", "tree_oak_1", "tree_cherry_0", "tree_cherry_1", "tree_cherry_2", "tree_arbutus_0", "tree_fir_1" };
            string[] small = { "shrub_0", "shrub_1", "shrub_2", "flowerbed_round", "planter_large", "shrub_1", "furn_garden_bench", "furn_birdbath" };
            var placed = new List<Vector3>();
            GameObject Put(string id, Vector3 at, float scale, bool collider)
            {
                var pf = P(id); if (!pf) return null;
                var go = (GameObject)PrefabUtility.InstantiatePrefab(pf); go.transform.SetParent(parent); go.name = id;
                go.transform.position = at; go.transform.rotation = Quaternion.Euler(0, rng.Next(360), 0); go.transform.localScale = Vector3.one * scale;
                foreach (var r in go.GetComponentsInChildren<MeshRenderer>()) r.reflectionProbeUsage = ReflectionProbeUsage.Off;
                if (collider) { var c = go.AddComponent<CapsuleCollider>(); c.radius = 0.35f / scale; c.height = 3f / scale; c.center = new Vector3(0, 1.5f / scale, 0); }
                foreach (var t in go.GetComponentsInChildren<Transform>(true)) GameObjectUtility.SetStaticEditorFlags(t.gameObject, StaticEditorFlags.BatchingStatic);
                if (id == "furn_garden_bench") SidSeats.Furnish(go.transform);         // solid, with seats where there is room
                placed.Add(at);
                return go;
            }
            // lawns
            int yard = 0;
            for (float x = -385; x < -25; x += 6.5f)
                for (float z = -200; z < 200; z += 6.5f)
                {
                    var p = new Vector3(x + (float)rng.NextDouble() * 4 - 2, 0, z + (float)rng.NextDouble() * 4 - 2);
                    if (rng.NextDouble() > 0.42 || yard > 520) continue;
                    if ((p - new Vector3(keepClear.x, 0, keepClear.z)).magnitude < 16) continue;
                    if (RoadDist(p) < 4.2f || !Grass(p)) continue;
                    if (!Physics.Raycast(new Vector3(p.x, 60, p.z), Vector3.down, out var hit, 120, GroundMask, QueryTriggerInteraction.Ignore)) continue;
                    if (!(hit.collider is MeshCollider) || hit.point.y > 1.5f || hit.normal.y < 0.9f) continue;      // something already stands here
                    p.y = hit.point.y;
                    if (Physics.CheckSphere(p + Vector3.up * 2.2f, 2.0f, GroundMask, QueryTriggerInteraction.Ignore)) continue;
                    if (placed.Any(q => (q - p).sqrMagnitude < 16)) continue;
                    bool tree = rng.NextDouble() < 0.5;
                    if (tree) Put(trees[rng.Next(trees.Length)], p, 0.8f + (float)rng.NextDouble() * 0.45f, true);
                    else Put(small[rng.Next(small.Length)], p, 0.9f + (float)rng.NextDouble() * 0.3f, false);
                    yard++;
                }
            // rooftop gardens on big flat roofs
            var roofs = new Dictionary<Collider, List<Vector3>>();
            for (float x = -390; x < 0; x += 3.5f)
                for (float z = -210; z < 210; z += 3.5f)
                {
                    if (!Physics.Raycast(new Vector3(x, 80, z), Vector3.down, out var hit, 160, GroundMask, QueryTriggerInteraction.Ignore)) continue;
                    if (hit.point.y < 6f || hit.point.y > 30f || hit.normal.y < 0.97f || hit.collider is MeshCollider && hit.collider.name.StartsWith("Ground")) continue;
                    if (hit.collider.transform.parent && (hit.collider.transform.parent.name == "Cozy buildings" || hit.collider.transform.parent.name == "Storybook buildings")) continue;     // the kit has its own roofs and roof gardens
                    if (!roofs.TryGetValue(hit.collider, out var l)) roofs[hit.collider] = l = new List<Vector3>();
                    l.Add(hit.point);
                }
            string[] roofItems = { "planter_large", "planter_large", "shrub_0", "shrub_2", "flowerbed_long", "furn_garden_bench", "tree_cherry_1", "planter" };
            int gardens = 0, roofProps = 0;
            foreach (var kv in roofs.Where(k => k.Value.Count >= 25))     // only big flat-roofed blocks
            {
                var pts = kv.Value.OrderBy(_ => rng.Next()).ToList();
                var b = kv.Key.bounds; var mine = new List<Vector3>();
                foreach (var p in pts)
                {
                    if (mine.Count >= 7) break;
                    if (Mathf.Abs(p.x - b.center.x) > b.extents.x - 1.5f || Mathf.Abs(p.z - b.center.z) > b.extents.z - 1.5f) continue;
                    if (mine.Any(q => (q - p).sqrMagnitude < 9)) continue;
                    var id = roofItems[rng.Next(roofItems.Length)];
                    if (Put(id, p, id.StartsWith("tree") ? 0.55f : 1f, false)) { mine.Add(p); roofProps++; }
                }
                if (mine.Count > 0) gardens++;
            }
            Log.Add("garden dressing: yard pieces " + yard + ", rooftop gardens " + gardens + " (" + roofProps + " pieces)");
            Meadow(parent, RoadDist, Grass, keepClear);
        }

        /// <summary>Little grass tufts and flower clumps dotted over every lawn, merged into one mesh per
        /// 64 m tile and material (thousands of them cost a handful of draw calls).</summary>
        static void Meadow(Transform parent, Func<Vector3, float> roadDist, Func<Vector3, bool> grass, Vector3 keepClear)
        {
            var kinds = new List<(GameObject prefab, float weight)>();
            foreach (var id in new[] { "grass_tuft_0", "grass_tuft_1", "grass_tuft_2", "flower_clump_0", "flower_clump_1", "flower_clump_2" })
            {
                var pf = AssetDatabase.LoadAssetAtPath<GameObject>(PropDir + id + ".fbx");
                if (pf) kinds.Add((pf, id.StartsWith("grass") ? 3f : 1f));
            }
            if (kinds.Count == 0) { Log.Add("meadow: no tuft props"); return; }
            float total = kinds.Sum(k => k.weight);
            var rng = new System.Random(4411);
            var tiles = new Dictionary<(int, int, Material), List<CombineInstance>>();
            int n = 0;
            for (float x = -392; x < 10; x += 1.6f)
                for (float z = -255; z < 255; z += 1.6f)
                {
                    var p = new Vector3(x + (float)rng.NextDouble() * 1.6f, 0, z + (float)rng.NextDouble() * 1.6f);
                    if (rng.NextDouble() > 0.55) continue;
                    if (roadDist(p) < 2.2f || !grass(p)) continue;
                    if (!Physics.Raycast(new Vector3(p.x, 60, p.z), Vector3.down, out var hit, 120, GroundMask, QueryTriggerInteraction.Ignore)) continue;
                    if (!(hit.collider is MeshCollider) || hit.normal.y < 0.85f || hit.point.y > 1.2f || hit.point.y < -0.5f) continue;
                    if (!hit.collider.name.StartsWith("Ground") && hit.collider.name != "Lawn") continue;
                    p.y = hit.point.y;
                    if (Physics.CheckSphere(p + Vector3.up * 0.45f, 0.3f, GroundMask, QueryTriggerInteraction.Ignore)) continue;
                    double pick = rng.NextDouble() * total; var kind = kinds[0].prefab;
                    foreach (var k in kinds) { if (pick < k.weight) { kind = k.prefab; break; } pick -= k.weight; }
                    var m = Matrix4x4.TRS(p, Quaternion.Euler(0, rng.Next(360), 0), Vector3.one * (0.8f + (float)rng.NextDouble() * 0.5f));
                    foreach (var mf in kind.GetComponentsInChildren<MeshFilter>())
                    {
                        var mr = mf.GetComponent<MeshRenderer>(); if (!mr || !mf.sharedMesh) continue;
                        var local = kind.transform.worldToLocalMatrix * mf.transform.localToWorldMatrix;
                        for (int s = 0; s < mf.sharedMesh.subMeshCount && s < mr.sharedMaterials.Length; s++)
                        {
                            var key = (Mathf.FloorToInt(p.x / 64), Mathf.FloorToInt(p.z / 64), mr.sharedMaterials[s]);
                            if (!tiles.TryGetValue(key, out var list)) tiles[key] = list = new List<CombineInstance>();
                            list.Add(new CombineInstance { mesh = mf.sharedMesh, subMeshIndex = s, transform = m * local });
                        }
                    }
                    n++;
                }
            var root = new GameObject("Meadow tufts").transform; root.SetParent(parent);
            Directory.CreateDirectory("Assets/Sidney/Town/Generated/Meadow");
            foreach (var f in Directory.GetFiles("Assets/Sidney/Town/Generated/Meadow", "*.asset")) AssetDatabase.DeleteAsset(f.Replace(Path.DirectorySeparatorChar, '/'));
            int meshes = 0;
            foreach (var kv in tiles)
            {
                var mesh = new Mesh { indexFormat = IndexFormat.UInt32, name = "Meadow_" + kv.Key.Item1 + "_" + kv.Key.Item2 + "_" + meshes };
                mesh.CombineMeshes(kv.Value.ToArray(), true, true);
                AssetDatabase.CreateAsset(mesh, "Assets/Sidney/Town/Generated/Meadow/" + mesh.name + ".asset");
                var go = new GameObject(mesh.name); go.transform.SetParent(root);
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                var r = go.AddComponent<MeshRenderer>(); r.sharedMaterial = kv.Key.Item3; r.shadowCastingMode = ShadowCastingMode.Off; r.reflectionProbeUsage = ReflectionProbeUsage.Off;
                GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.OccludeeStatic);
                meshes++;
            }
            Log.Add("meadow tufts " + n + " in " + meshes + " meshes");
        }

        // ------------------------------------------------------------ boats out on the water
        /// <summary>Boats sailing lazy loops out on the strait.  Each loop is checked against the shore, the
        /// marina, the wharf, the fishing pier and the islands so nobody sails through anything.</summary>
        public static void Boats(Transform root, float seaY)
        {
            var parent = new GameObject("Boats at sea").transform; parent.SetParent(root);
            var shore = SidneyTownBuilder.Layout.L("shore").Select(p => SidneyJson.ToV2((List<object>)p)).OrderBy(p => p.y).ToList();
            float ShoreX(float z)
            {
                if (shore.Count == 0) return 0;
                if (z <= shore[0].y) return shore[0].x;
                for (int i = 0; i + 1 < shore.Count; i++)
                    if (z <= shore[i + 1].y) return Mathf.Lerp(shore[i].x, shore[i + 1].x, Mathf.InverseLerp(shore[i].y, shore[i + 1].y, z));
                return shore[shore.Count - 1].x;
            }
            var blocked = new[] { Rect.MinMaxRect(-30, 118, 150, 270), Rect.MinMaxRect(-10, -36, 108, 24), Rect.MinMaxRect(-15, -94, 178, -64) };       // marina, wharf, fishing pier
            var islands = new[] { (new Vector2(420, -230), new Vector2(100, 70)), (new Vector2(600, 140), new Vector2(135, 85)), (new Vector2(360, 330), new Vector2(75, 55)), (new Vector2(820, -420), new Vector2(165, 95)) };
            bool Free(Vector2 p, float shoreGap)
            {
                if (p.x < ShoreX(p.y) + shoreGap) return false;
                foreach (var r in blocked) if (r.Contains(p)) return false;
                foreach (var (c, e) in islands) { var d = (p - c); if ((d.x * d.x) / (e.x * e.x) + (d.y * d.y) / (e.y * e.y) < 1) return false; }
                return true;
            }
            // (kind, how close to shore it may sail, loop size range)
            var fleet = new List<(string id, float gap, float rMin, float rMax)>();
            void Add(string id, int count, float gap, float rMin, float rMax) { if (AssetDatabase.LoadAssetAtPath<GameObject>(PropDir + id + ".fbx")) for (int k = 0; k < count; k++) fleet.Add((id, gap, rMin, rMax)); }
            Add("boat_sail", 7, 30, 30, 110); Add("boat_sail_1", 4, 30, 30, 110); Add("boat_sail_2", 3, 30, 30, 110);
            Add("boat_fishing", 4, 30, 25, 80); Add("boat_cruiser", 4, 40, 40, 120); Add("boat_ferry", 1, 60, 150, 240);
            Add("boat_kayak", 3, 14, 10, 22); Add("boat_small_0", 2, 18, 12, 30); Add("boat_small_1", 2, 18, 12, 30);
            var rng = new System.Random(5150);
            int n = 0;
            for (int i = 0; i < fleet.Count; i++)
            {
                var (id, gap, rMin, rMax) = fleet[i];
                Vector3 center = Vector3.zero; float rx = 0, rz = 0; bool ok = false;
                for (int attempt = 0; attempt < 400 && !ok; attempt++)
                {
                    float big = (float)rng.NextDouble();
                    rx = Mathf.Lerp(rMin, rMax, big); rz = rx * (id == "boat_ferry" ? 0.12f : 0.45f + 0.35f * (float)rng.NextDouble());
                    // small craft potter about near the shore, the big boats further out
                    float near = id == "boat_kayak" || id.StartsWith("boat_small") ? 40 : 120;
                    center = new Vector3(60 + (float)rng.NextDouble() * (near + 380 * big), 0, -380 + (float)rng.NextDouble() * 760);
                    ok = true;
                    for (int k = 0; k < 48 && ok; k++)
                    {
                        float a = k / 48f * Mathf.PI * 2;
                        ok = Free(new Vector2(center.x + Mathf.Cos(a) * rx, center.z + Mathf.Sin(a) * rz), gap);
                    }
                }
                if (!ok) continue;
                var bp = AssetDatabase.LoadAssetAtPath<GameObject>(PropDir + id + ".fbx");
                var b = (GameObject)PrefabUtility.InstantiatePrefab(bp); b.transform.SetParent(parent); b.name = id;
                var s = b.AddComponent<SidSailing>();
                SidneyBoatCollision.Configure(b);
                float speed = id == "boat_kayak" ? 1.2f : id.StartsWith("boat_sail") ? 3.2f : id == "boat_ferry" ? 4.5f : 3.8f;     // m/s along the loop
                float perimeter = Mathf.PI * (3 * (rx + rz) - Mathf.Sqrt((3 * rx + rz) * (rx + 3 * rz)));
                s.center = center; s.rx = rx; s.rz = rz; s.period = perimeter / speed * (rng.Next(2) == 0 ? 1 : -1); s.phase = (float)rng.NextDouble(); s.seaY = seaY + 0.1f;
                foreach (var r in b.GetComponentsInChildren<MeshRenderer>()) r.shadowCastingMode = ShadowCastingMode.Off;
                n++;
            }
            Log.Add("boats at sea " + n + " of " + fleet.Count);
        }

        // ------------------------------------------------------------ butterflies and cherry petals
        public static void Critters(Transform root, IEnumerable<Vector3> flowerSpots, IEnumerable<Vector3> treeSpots)
        {
            var parent = new GameObject("Butterflies and petals").transform; parent.SetParent(root);
            var sh = Shader.Find("Legacy Shaders/Particles/Alpha Blended") ?? Shader.Find("Particles/Standard Unlit");
            Material PMat(string name, string tex)
            {
                string path = "Assets/Sidney/Town/Generated/" + name + ".mat";
                var m = AssetDatabase.LoadAssetAtPath<Material>(path);
                if (!m) { m = new Material(sh); AssetDatabase.CreateAsset(m, path); }
                m.shader = sh; m.mainTexture = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Sidney/Resources/UI/" + tex + ".png");
                if (m.HasProperty("_TintColor")) m.SetColor("_TintColor", new Color(0.5f, 0.5f, 0.5f, 0.5f));
                EditorUtility.SetDirty(m); return m;
            }
            var bmat = PMat("M_Butterfly", "icon_butterfly"); var pmat = PMat("M_Petal", "icon_petal");
            var flap = new AnimationCurve(); for (int k = 0; k <= 60; k++) flap.AddKey(k / 60f, k % 2 == 0 ? 1f : 0.3f);
            var grad = new Gradient(); grad.SetKeys(new[] { new GradientColorKey(SidUI.Hex("#FFD3E6"), 0), new GradientColorKey(SidUI.Hex("#FFF2A8"), 0.35f), new GradientColorKey(SidUI.Hex("#CFE8FF"), 0.7f), new GradientColorKey(Color.white, 1) },
                                                   new[] { new GradientAlphaKey(1, 0), new GradientAlphaKey(1, 1) });
            var fade = new Gradient(); fade.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(Color.white, 1) }, new[] { new GradientAlphaKey(0, 0), new GradientAlphaKey(1, 0.1f), new GradientAlphaKey(1, 0.85f), new GradientAlphaKey(0, 1) });
            ParticleSystem Make(string name, Vector3 at, Material m)
            {
                var go = new GameObject(name); go.transform.SetParent(parent); go.transform.position = at;
                var ps = go.AddComponent<ParticleSystem>();
                var r = go.GetComponent<ParticleSystemRenderer>(); r.sharedMaterial = m; r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false;
                return ps;
            }
            int nb = 0;
            foreach (var p in flowerSpots.Take(36))
            {
                var ps = Make("Butterflies", p + Vector3.up * 0.8f, bmat);
                var main = ps.main; main.startLifetime = 12; main.startSpeed = 0.25f; main.startSize = 0.3f; main.maxParticles = 3; main.simulationSpace = ParticleSystemSimulationSpace.World;
                main.startColor = new ParticleSystem.MinMaxGradient(grad) { mode = ParticleSystemGradientMode.RandomColor };
                main.startRotation = new ParticleSystem.MinMaxCurve(0, Mathf.PI * 2);
                var em = ps.emission; em.rateOverTime = 0.35f;
                var shape = ps.shape; shape.shapeType = ParticleSystemShapeType.Sphere; shape.radius = 1.6f;
                var noise = ps.noise; noise.enabled = true; noise.strength = 0.9f; noise.frequency = 0.45f; noise.scrollSpeed = 0.3f;
                var sz = ps.sizeOverLifetime; sz.enabled = true; sz.separateAxes = true; sz.x = new ParticleSystem.MinMaxCurve(1, flap); sz.y = new ParticleSystem.MinMaxCurve(1, AnimationCurve.Constant(0, 1, 1)); sz.z = new ParticleSystem.MinMaxCurve(1, AnimationCurve.Constant(0, 1, 1));
                var col = ps.colorOverLifetime; col.enabled = true; col.color = fade;
                nb++;
            }
            int np = 0;
            foreach (var p in treeSpots.Take(24))
            {
                var ps = Make("Petals", p + Vector3.up * 4.5f, pmat);
                var main = ps.main; main.startLifetime = 7; main.startSpeed = 0; main.startSize = new ParticleSystem.MinMaxCurve(0.08f, 0.14f); main.maxParticles = 25; main.gravityModifier = 0.03f;
                main.simulationSpace = ParticleSystemSimulationSpace.World; main.startColor = new ParticleSystem.MinMaxGradient(SidUI.Hex("#FFC6DA"), SidUI.Hex("#FFE6F0"));
                main.startRotation = new ParticleSystem.MinMaxCurve(0, Mathf.PI * 2);
                var em = ps.emission; em.rateOverTime = 2.5f;
                var shape = ps.shape; shape.shapeType = ParticleSystemShapeType.Box; shape.scale = new Vector3(5, 1, 5);
                var noise = ps.noise; noise.enabled = true; noise.strength = 0.5f; noise.frequency = 0.4f;
                var rot = ps.rotationOverLifetime; rot.enabled = true; rot.z = new ParticleSystem.MinMaxCurve(-2f, 2f);
                var col = ps.colorOverLifetime; col.enabled = true; col.color = fade;
                np++;
            }
            Log.Add("butterfly clouds " + nb + " petal showers " + np);
        }
    }
}
