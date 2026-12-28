using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.AI;
using UnityEditor;
using SidneyHarbor.Game;

namespace SidneyHarbor.EditorTools
{
    /// <summary>The cozy town pass (Resources/sidney_cozy.json, planned by art/plan_town.py):
    /// fills the empty lots with pastel shop-houses and cottages, pocket gardens, backyard
    /// life, bunting and string lights, woodland and hills beyond the edges,
    /// taxi stands, the player's own car and the traffic manager.</summary>
    public static class SidneyCozyTown
    {
        const string CozyDir = "Assets/Sidney/Town/Cozy/", PropDir = "Assets/Sidney/Props/";
        public static Dictionary<string, object> Data;
        static HashSet<long> removed = new HashSet<long>();
        public static List<string> Log = new List<string>();
        static System.Random rng;
        static readonly int GroundMask = ~((1 << 2) | (1 << 4));

        public static void LoadData()
        {
            Log.Clear(); removed.Clear(); Data = null;
            var ta = AssetDatabase.LoadAssetAtPath<TextAsset>("Assets/Sidney/Resources/sidney_cozy.json");
            if (!ta) { Log.Add("cozy: sidney_cozy.json missing"); return; }
            Data = (Dictionary<string, object>)SidneyJson.Parse(ta.text);
            foreach (var o in Data.L("remove")) { var l = (List<object>)o; removed.Add(Key((float)(double)l[0], (float)(double)l[1])); }
        }
        static long Key(float x, float z) => ((long)Mathf.RoundToInt(x * 2) << 32) ^ (uint)Mathf.RoundToInt(z * 2);
        public static bool Removed(Vector3 p)
        {
            for (int dx = -1; dx <= 1; dx++) for (int dz = -1; dz <= 1; dz++) if (removed.Contains(Key(p.x + dx * 0.5f, p.z + dz * 0.5f))) return true;
            return false;
        }

        static float Ground(float x, float z, float fallback = 0.1f)
        {
            return GroundOnly(x, z, fallback);
        }
        internal static float GroundOnly(float x, float z, float fallback = 0.1f)
        {
            // Only terrain and authored paving can support street dressing. A mesh collider
            // also exists on roofs, trees and benches; accepting those stacks props on props.
            var hits = Physics.RaycastAll(new Vector3(x, 40, z), Vector3.down, 80, GroundMask, QueryTriggerInteraction.Ignore);
            float best = float.NegativeInfinity;
            foreach (var h in hits)
                if (SidneyScenePolish.IsGround(h.collider) && h.normal.y > 0.5f) best = Mathf.Max(best, h.point.y);
            return float.IsNegativeInfinity(best) ? fallback : best;
        }
        static GameObject Load(string path) => AssetDatabase.LoadAssetAtPath<GameObject>(path);
        /// <summary>A vertex-coloured toon material (Sidney/Toy) saved next to the generated meshes.</summary>
        public static Material ToyMat(string name, Color tint)
        {
            string path = "Assets/Sidney/Town/Generated/" + name + ".mat";
            Directory.CreateDirectory("Assets/Sidney/Town/Generated");
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!m) { m = new Material(Shader.Find("Sidney/Toy")); AssetDatabase.CreateAsset(m, path); }
            m.shader = Shader.Find("Sidney/Toy");
            m.SetColor("_Color", tint); m.SetFloat("_Rim", 0.2f); m.SetFloat("_Gloss", 0.05f);
            EditorUtility.SetDirty(m);
            return m;
        }

        public static Material Mat(string name) => SidneyMaterials.All.TryGetValue(name, out var m) ? m : AssetDatabase.LoadAssetAtPath<Material>("Assets/Sidney/Materials/" + name + ".mat");

        public static void Build(Transform root)
        {
            if (Data == null) return;
            rng = new System.Random(2026);
            Physics.SyncTransforms();
            var cozy = new GameObject("Cozy town").transform; cozy.SetParent(root);
            Gardens(cozy);
            Physics.SyncTransforms(); // Include the generated lawn surfaces when grounding residential buildings.
            Buildings(cozy);
            Props();
            // the neighbour homes on the lots that held storefronts off Beacon Avenue (sidney_cozy.json "homes")
            Physics.SyncTransforms();
            SidneyNeighbourHomes.Build(cozy, cozy.Find("Cozy buildings"));
            Far(cozy);
            Bunting(cozy);
            StringLights(cozy);
            TaxiStands(cozy);
            foreach (var l in Log) Debug.Log("SIDNEY_COZY " + l);
        }

        static void Static(GameObject g, bool occluder = false)
        {
            foreach (var t in g.GetComponentsInChildren<Transform>(true))
                GameObjectUtility.SetStaticEditorFlags(t.gameObject, StaticEditorFlags.BatchingStatic | StaticEditorFlags.OccludeeStatic | (occluder ? StaticEditorFlags.OccluderStatic : (StaticEditorFlags)0));
        }

        // ------------------------------------------------------------ buildings
        static void Buildings(Transform cozy)
        {
            var parent = new GameObject("Cozy buildings").transform; parent.SetParent(cozy);
            int n = 0;
            foreach (var o in Data.L("buildings"))
            {
                var b = (Dictionary<string, object>)o;
                var prefab = Load(CozyDir + b.S("id") + ".fbx"); if (!prefab) { Log.Add("missing " + b.S("id")); continue; }
                var p = b.V3("pos");
                var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab); go.transform.SetParent(parent);
                go.transform.position = new Vector3(p.x, GroundOnly(p.x, p.z), p.z);
                go.transform.rotation = Quaternion.Euler(0, b.F("yaw"), 0);
                if (b.S("id").StartsWith("cozy_house_", StringComparison.Ordinal) || b.S("id").StartsWith("cozy_cottage_", StringComparison.Ordinal))
                    SidneyHousing.AlignResidentialBuilding(go.transform);
                var sz = b.L("size"); float w = (float)(double)sz[0], d = (float)(double)sz[1], h = (float)(double)sz[2];
                var col = go.AddComponent<BoxCollider>(); col.center = new Vector3(0, h / 2, -d / 2); col.size = new Vector3(w, h, d);
                foreach (var r in go.GetComponentsInChildren<MeshRenderer>()) { r.shadowCastingMode = ShadowCastingMode.On; r.reflectionProbeUsage = ReflectionProbeUsage.Off; }
                Static(go, true);
                n++;
            }
            Log.Add("buildings " + n);
        }

        // ------------------------------------------------------------ pocket gardens
        internal static void Gardens(Transform cozy)
        {
            var parent = new GameObject("Pocket gardens").transform; parent.SetParent(cozy);
            var grass = Mat("M_Grass"); var curb = Mat("M_ConcreteSmooth");
            var parks = SidneyTownBuilder.Layout.L("parks") ?? new List<object>();
            foreach (var park in parks.OfType<Dictionary<string, object>>().Where(p => p.B("pave"))) ParkPaving(parent, park);
            Physics.SyncTransforms();
            var lawns = Data.L("grass").Concat(parks.OfType<Dictionary<string, object>>().SelectMany(park => park.L("lawns")));
            foreach (var o in lawns)
            {
                var g = (Dictionary<string, object>)o;
                var c = SidneyJson.ToV2(g.L("c")); var s = SidneyJson.ToV2(g.L("s"));
                float y = GroundOnly(c.x, c.y);
                var lawn = GameObject.CreatePrimitive(PrimitiveType.Cube); lawn.name = "Lawn"; lawn.transform.SetParent(parent);
                lawn.transform.position = new Vector3(c.x, y + 0.06f, c.y); lawn.transform.localScale = new Vector3(s.x - 0.5f, 0.12f, s.y - 0.5f);
                lawn.GetComponent<Renderer>().sharedMaterial = grass;
                var edge = GameObject.CreatePrimitive(PrimitiveType.Cube); edge.name = "Curb"; edge.transform.SetParent(parent);
                edge.transform.position = new Vector3(c.x, y + 0.05f, c.y); edge.transform.localScale = new Vector3(s.x, 0.1f, s.y);
                edge.GetComponent<Renderer>().sharedMaterial = curb;
                UnityEngine.Object.DestroyImmediate(edge.GetComponent<Collider>());
                Static(lawn); Static(edge);
            }
        }

        /// <summary>A small garden on a lot whose old building stood on ground the surface plan never paved ("pave" in the data): the
        /// street's own paving there, level with the pavement round it.</summary>
        static void ParkPaving(Transform parent, Dictionary<string, object> park)
        {
            if (!SidneySurface.Load()) { Log.Add("REVIEW " + park.S("name") + ": no surface plan, so no paving"); return; }
            const float cell = 0.25f, top = 0.18f, round = 1.5f;
            var c = SidneyJson.ToV2(park.L("center")); var s = SidneyJson.ToV2(park.L("size")) / 2 + Vector2.one * round;
            float x0 = Mathf.Floor((c.x - s.x) / cell) * cell, z0 = Mathf.Floor((c.y - s.y) / cell) * cell; int nx = Mathf.CeilToInt(2 * s.x / cell), nz = Mathf.CeilToInt(2 * s.y / cell);
            // the scanned plan: the finished one counts every park as paved, also where the ground mesh has none
            bool Bare(int i, int j) => i < nx && SidneySurface.ScannedAt(new Vector3(x0 + (i + 0.5f) * cell, 0, z0 + (j + 0.5f) * cell)) == 0;
            var v = new List<Vector3>(); var t = new List<int>();
            for (int j = 0; j < nz; j++)
                for (int i = 0; i < nx; i++)
                {
                    if (!Bare(i, j)) continue;
                    int from = i; while (Bare(i, j)) i++;
                    float a = x0 + from * cell, b = x0 + i * cell, z = z0 + j * cell; int k = v.Count;
                    v.Add(new Vector3(a, top, z)); v.Add(new Vector3(a, top, z + cell)); v.Add(new Vector3(b, top, z + cell)); v.Add(new Vector3(b, top, z));
                    t.AddRange(new[] { k, k + 1, k + 2, k, k + 2, k + 3 });
                }
            string path = "Assets/Sidney/Town/Generated/Paving_" + park.S("id") + ".asset";
            var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(path); bool made = mesh; if (!made) mesh = new Mesh { name = "Paving " + park.S("id") };
            if (v.Count == 0) return;
            mesh.Clear(); mesh.SetVertices(v); mesh.SetNormals(v.Select(_ => Vector3.up).ToList()); mesh.SetUVs(0, v.Select(p => new Vector2(p.x, p.z) * 0.25f).ToList());
            mesh.SetColors(v.Select(_ => Color.white).ToList()); mesh.SetTriangles(t, 0); mesh.RecalculateTangents(); mesh.RecalculateBounds();
            if (made) EditorUtility.SetDirty(mesh); else { Directory.CreateDirectory("Assets/Sidney/Town/Generated"); AssetDatabase.CreateAsset(mesh, path); }
            var go = new GameObject("Ground garden paving"); go.transform.SetParent(parent);
            go.AddComponent<MeshFilter>().sharedMesh = mesh; go.AddComponent<MeshCollider>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>(); mr.sharedMaterial = SidneySurface.Mat("M_StreetPave"); mr.shadowCastingMode = ShadowCastingMode.Off;
            Static(go);
            Log.Add(park.S("name") + ": paving over " + (v.Count / 4) + " strips");
        }

        // ------------------------------------------------------------ props (benches, trees, flower beds...)
        static void Props()
        {
            int n = 0;
            foreach (var o in Data.L("props"))
            {
                var p = (Dictionary<string, object>)o;
                string id = p.S("id");
                var prefab = SidneyTownBuilder.Prefab(SidneyTownBuilder.PrefabPath(p)); if (!prefab) continue;
                var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
                go.name = id; go.transform.SetParent(SidneyTownBuilder.PropsRoot, false);
                var pos = p.V3("pos");
                go.transform.position = new Vector3(pos.x, GroundOnly(pos.x, pos.z) + (id == "flowerbed_round" ? 0.05f : 0), pos.z);
                go.transform.rotation = Quaternion.Euler(0, p.F("yaw"), 0);
                go.transform.localScale = Vector3.one * p.F("scale", 1);
                SidneyTownBuilder.Configure(go, id, p);
                n++;
            }
            Log.Add("props " + n);
        }

        // ------------------------------------------------------------ the town beyond: trees, meadows and hills
        static void Far(Transform cozy)
        {
            var parent = new GameObject("Beyond the edge").transform; parent.SetParent(cozy);
            var meadowMat = Mat("M_Terrain"); var hillMat = Mat("M_Forest");
            void Meadow(Rect r)
            {
                var m = GameObject.CreatePrimitive(PrimitiveType.Quad); m.name = "Meadow"; m.transform.SetParent(parent);
                // below the Sidney_Land tiles that already cover this ground (at -0.06 the two fought in seams)
                m.transform.position = new Vector3(r.center.x, -0.35f, r.center.y); m.transform.rotation = Quaternion.Euler(90, 0, 0);
                m.transform.localScale = new Vector3(r.width, r.height, 1);
                m.GetComponent<Renderer>().sharedMaterial = meadowMat; UnityEngine.Object.DestroyImmediate(m.GetComponent<Collider>());
                Static(m);
            }
            var b = SidneyTownBuilder.Layout.L("bounds");
            float x0 = (float)(double)b[0], z0 = (float)(double)b[1], z1 = (float)(double)b[3];
            Meadow(Rect.MinMaxRect(-1800, -1800, x0 + 1, 1800));
            Meadow(Rect.MinMaxRect(x0, z1 - 1, -30, 1800));
            Meadow(Rect.MinMaxRect(x0, -1800, -30, z0 + 1));
            int n = 0;
            foreach (var o in Data.L("far"))
            {
                var f = (Dictionary<string, object>)o;
                if (f.S("id") != "tree") continue;
                var p = f.V3("pos");
                string species = f.S("species", "maple");
                int variants = species == "oak" || species == "arbutus" ? 2 : species == "autumn" ? 1 : 3;
                var prefab = Load(PropDir + "tree_" + species + "_" + rng.Next(variants) + ".fbx");
                if (!prefab) continue;
                var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab); go.transform.SetParent(parent);
                go.transform.position = new Vector3(p.x, Mathf.Max(-0.06f, Ground(p.x, p.z, -0.06f)), p.z);
                go.transform.rotation = Quaternion.Euler(0, f.F("yaw"), 0);
                foreach (var r in go.GetComponentsInChildren<MeshRenderer>()) { r.shadowCastingMode = ShadowCastingMode.Off; r.reflectionProbeUsage = ReflectionProbeUsage.Off; }
                n++;
            }
            // rolling green hills ringing the town (west, north and south)
            var hills = new List<(Vector3 c, Vector3 s)>();
            for (int i = 0; i < 9; i++) hills.Add((new Vector3(-780 - (i % 2) * 140, -18, -650 + i * 165), new Vector3(420, 120 + (i * 37 % 60), 300)));
            for (int i = 0; i < 6; i++) hills.Add((new Vector3(-700 + i * 130, -18, 620 + (i % 2) * 120), new Vector3(300, 90 + (i * 29 % 50), 260)));
            for (int i = 0; i < 6; i++) hills.Add((new Vector3(-700 + i * 125, -18, -640 - (i % 2) * 110), new Vector3(300, 85 + (i * 31 % 50), 260)));
            foreach (var (c, s) in hills)
            {
                var h = GameObject.CreatePrimitive(PrimitiveType.Sphere); h.name = "Hill"; h.transform.SetParent(parent);
                h.transform.position = c; h.transform.localScale = s;
                var r = h.GetComponent<Renderer>(); r.sharedMaterial = hillMat; r.shadowCastingMode = ShadowCastingMode.Off;
                UnityEngine.Object.DestroyImmediate(h.GetComponent<Collider>());
                // a few cartoon firs on each hill
                for (int k = 0; k < 10; k++)
                {
                    float a = (float)rng.NextDouble() * Mathf.PI * 2, rr = (float)rng.NextDouble() * 0.75f;
                    var lp = new Vector3(Mathf.Cos(a) * rr * s.x / 2, 0, Mathf.Sin(a) * rr * s.z / 2);
                    float hy = c.y + s.y / 2 * Mathf.Sqrt(Mathf.Max(0, 1 - rr * rr));
                    var tp = Load(PropDir + "tree_fir_" + rng.Next(3) + ".fbx"); if (!tp) break;
                    var t = (GameObject)PrefabUtility.InstantiatePrefab(tp); t.transform.SetParent(parent);
                    t.transform.position = c + lp + Vector3.up * (hy - c.y - 1.5f); t.transform.localScale = Vector3.one * (2.2f + (float)rng.NextDouble());
                    foreach (var rr2 in t.GetComponentsInChildren<MeshRenderer>()) rr2.shadowCastingMode = ShadowCastingMode.Off;
                }
            }
            Log.Add("far " + n + " hills " + hills.Count);
        }

        // ------------------------------------------------------------ bunting between the Beacon Avenue lamps
        static readonly Color[] FlagColors = { SidUI.Hex("#F07A6A"), SidUI.Hex("#FFD45E"), SidUI.Hex("#7FD1B9"), SidUI.Hex("#7FB8F0"), SidUI.Hex("#C3A8F0"), SidUI.Hex("#FFFFFF"), SidUI.Hex("#F59AB5") };

        static void Bunting(Transform cozy)
        {
            var lamps = SidneyTownBuilder.PropsRoot.GetComponentsInChildren<SidneyLamp>(true).Select(l => l.transform).Where(t => Mathf.Abs(t.position.z) < 15 && t.position.x < -32).ToList();
            var north = lamps.Where(t => t.position.z > 0).OrderBy(t => t.position.x).ToList();
            var south = lamps.Where(t => t.position.z < 0).OrderBy(t => t.position.x).ToList();
            var spans = new List<(Vector3 a, Vector3 b)>();
            Vector3 Top(Transform t) => t.position + Vector3.up * 4.25f;
            foreach (var n in north)
            {
                var s = south.OrderBy(t => Mathf.Abs(t.position.x - n.position.x)).FirstOrDefault();
                if (s && Mathf.Abs(s.position.x - n.position.x) < 8) spans.Add((Top(n), Top(s)));
            }
            foreach (var side in new[] { north, south })
                for (int i = 0; i + 1 < side.Count; i++)
                    if (side[i + 1].position.x - side[i].position.x < 34) spans.Add((Top(side[i]), Top(side[i + 1])));
            var mesh = FlagMesh(spans, 0.9f);
            var go = new GameObject("Bunting"); go.transform.SetParent(cozy);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>(); mr.sharedMaterial = ToyMat("M_Bunting", Color.white); mr.shadowCastingMode = ShadowCastingMode.Off;
            Directory.CreateDirectory("Assets/Sidney/Town/Generated");
            AssetDatabase.DeleteAsset("Assets/Sidney/Town/Generated/Bunting.asset");
            AssetDatabase.CreateAsset(mesh, "Assets/Sidney/Town/Generated/Bunting.asset");
            Log.Add("bunting spans " + spans.Count);
        }

        /// <summary>Strings of little triangular flags hanging on sagging lines (double-sided).</summary>
        static Mesh FlagMesh(List<(Vector3 a, Vector3 b)> spans, float sagPerTen)
        {
            var v = new List<Vector3>(); var c = new List<Color>(); var tri = new List<int>(); var uv = new List<Vector2>();
            void Tri(Vector3 p0, Vector3 p1, Vector3 p2, Color col)
            {
                // front and back get their own vertices so the normals don't cancel out (that made them black)
                for (int side = 0; side < 2; side++)
                {
                    int i = v.Count; v.Add(p0); v.Add(p1); v.Add(p2); c.Add(col); c.Add(col); c.Add(col * 0.88f);
                    uv.Add(Vector2.zero); uv.Add(Vector2.right); uv.Add(Vector2.up);
                    if (side == 0) { tri.Add(i); tri.Add(i + 1); tri.Add(i + 2); } else { tri.Add(i); tri.Add(i + 2); tri.Add(i + 1); }
                }
            }
            int ci = 0;
            foreach (var (a, b) in spans)
            {
                float len = Vector3.Distance(a, b); float sag = sagPerTen * len / 10f;
                Vector3 P(float t) => Vector3.Lerp(a, b, t) + Vector3.down * sag * 4 * t * (1 - t);
                var dir = (b - a).normalized; var side = Vector3.Cross(Vector3.up, dir).normalized * 0.012f;
                // the cord
                int segs = Mathf.CeilToInt(len / 1.2f);
                for (int s = 0; s < segs; s++)
                {
                    var p0 = P(s / (float)segs); var p1 = P((s + 1) / (float)segs);
                    Tri(p0, p1, p1 + Vector3.down * 0.03f, SidUI.Hex("#F4EFE6")); Tri(p0, p1 + Vector3.down * 0.03f, p0 + Vector3.down * 0.03f, SidUI.Hex("#F4EFE6"));
                }
                int flags = Mathf.FloorToInt(len / 0.62f);
                for (int f = 1; f < flags; f++)
                {
                    float t0 = (f - 0.32f) / flags, t1 = (f + 0.32f) / flags;
                    var p0 = P(t0); var p1 = P(t1); var tip = (p0 + p1) * 0.5f + Vector3.down * 0.42f;
                    Tri(p0, p1, tip, FlagColors[ci++ % FlagColors.Length]);
                }
            }
            var m = new Mesh { indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            m.SetVertices(v); m.SetColors(c); m.SetTriangles(tri, 0); m.SetUVs(0, uv);
            m.RecalculateNormals(); m.RecalculateTangents(); m.RecalculateBounds();
            return m;
        }

        // ------------------------------------------------------------ string lights over the pocket gardens
        internal static void StringLights(Transform cozy)
        {
            var parent = new GameObject("String lights").transform; parent.SetParent(cozy);
            var wood = Mat("M_WoodDark");
            var v = new List<Vector3>(); var c = new List<Color>(); var tri = new List<int>();
            int count = 0;
            foreach (var o in Data.L("lights"))
            {
                var l = (List<object>)o; var a = SidneyJson.ToV3((List<object>)l[0]); var b = SidneyJson.ToV3((List<object>)l[1]);
                foreach (var e in new[] { a, b })
                {
                    float gy = GroundOnly(e.x, e.z);
                    var pole = GameObject.CreatePrimitive(PrimitiveType.Cylinder); pole.name = "Light pole"; pole.transform.SetParent(parent);
                    pole.transform.position = new Vector3(e.x, gy + 2.2f, e.z); pole.transform.localScale = new Vector3(0.12f, 2.2f, 0.12f);
                    pole.GetComponent<Renderer>().sharedMaterial = wood;
                    var cc = pole.GetComponent<CapsuleCollider>(); if (cc) UnityEngine.Object.DestroyImmediate(cc);
                    pole.AddComponent<CapsuleCollider>();
                    Static(pole);
                }
                float ya = GroundOnly(a.x, a.z) + 4.3f, yb = GroundOnly(b.x, b.z) + 4.3f;
                a.y = ya; b.y = yb;
                float len = Vector3.Distance(a, b);
                int bulbs = Mathf.FloorToInt(len / 0.9f);
                for (int k = 1; k < bulbs; k++)
                {
                    float t = k / (float)bulbs;
                    var p = Vector3.Lerp(a, b, t) + Vector3.down * 0.5f * 4 * t * (1 - t) - Vector3.up * 0.12f;
                    // tiny octahedron bulb
                    int i = v.Count; float r = 0.07f;
                    v.Add(p + Vector3.up * r); v.Add(p - Vector3.up * r); v.Add(p + Vector3.right * r); v.Add(p - Vector3.right * r); v.Add(p + Vector3.forward * r); v.Add(p - Vector3.forward * r);
                    for (int q = 0; q < 6; q++) c.Add(Color.white);
                    int[] f = { 0, 2, 4, 0, 4, 3, 0, 3, 5, 0, 5, 2, 1, 4, 2, 1, 3, 4, 1, 5, 3, 1, 2, 5 };
                    foreach (var x in f) tri.Add(i + x);
                    count++;
                }
                // the wire (thin, cream)
                int segs = 10;
                for (int s = 0; s < segs; s++)
                {
                    float t0 = s / (float)segs, t1 = (s + 1) / (float)segs;
                    var p0 = Vector3.Lerp(a, b, t0) + Vector3.down * 2f * t0 * (1 - t0); var p1 = Vector3.Lerp(a, b, t1) + Vector3.down * 2f * t1 * (1 - t1);
                    int i = v.Count; v.Add(p0); v.Add(p1); v.Add(p1 + Vector3.down * 0.025f); v.Add(p0 + Vector3.down * 0.025f);
                    for (int q = 0; q < 4; q++) c.Add(new Color(0.35f, 0.3f, 0.28f));
                    tri.AddRange(new[] { i, i + 1, i + 2, i, i + 2, i + 3, i, i + 2, i + 1, i, i + 3, i + 2 });
                }
            }
            var m = new Mesh { indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            m.SetVertices(v); m.SetColors(c); m.SetTriangles(tri, 0); m.SetUVs(0, v.Select(q => new Vector2(q.x, q.z)).ToList()); m.RecalculateNormals(); m.RecalculateTangents(); m.RecalculateBounds();
            AssetDatabase.DeleteAsset("Assets/Sidney/Town/Generated/StringLights.asset");
            Directory.CreateDirectory("Assets/Sidney/Town/Generated");
            AssetDatabase.CreateAsset(m, "Assets/Sidney/Town/Generated/StringLights.asset");
            var go = new GameObject("Bulbs"); go.transform.SetParent(parent);
            go.AddComponent<MeshFilter>().sharedMesh = m;
            var mr = go.AddComponent<MeshRenderer>(); mr.sharedMaterial = Mat("M_LampGlow"); mr.shadowCastingMode = ShadowCastingMode.Off;
            Log.Add("string light bulbs " + count);
        }

        // ------------------------------------------------------------ taxi stands
        static void TaxiStands(Transform cozy)
        {
            var parent = new GameObject("Taxi stands").transform; parent.SetParent(cozy);
            var prefab = Load(PropDir + "taxi_stand.fbx");
            foreach (var o in Data.L("places"))
            {
                var p = (Dictionary<string, object>)o;
                var st = SidneyJson.ToV2(p.L("stand"));
                // the sign stands on the kerb a couple of metres from the waiting spot
                var look = SidneyJson.ToV2(p.L("look"));
                var dir = (look - st).normalized; if (dir.sqrMagnitude < 0.1f) dir = Vector2.up;
                var at = st + dir * 1.6f;
                var go = prefab ? (GameObject)PrefabUtility.InstantiatePrefab(prefab) : new GameObject("Taxi stand");
                go.name = "Taxi stand " + p.S("id"); go.transform.SetParent(parent);
                go.transform.position = new Vector3(at.x, GroundOnly(at.x, at.y), at.y);
                go.transform.rotation = Quaternion.LookRotation(new Vector3(-dir.x, 0, -dir.y));
                var cap = go.AddComponent<CapsuleCollider>(); cap.radius = 0.15f; cap.height = 2.6f; cap.center = new Vector3(0, 1.3f, 0);
                var it = new GameObject("Call").AddComponent<SidInteractable>(); it.transform.SetParent(go.transform, false); it.transform.localPosition = new Vector3(0, 1.2f, 0.4f);
                it.kind = SidKind.Taxi; it.id = p.S("id"); it.label = "Taxi stand"; it.verb = "Call a taxi"; it.radius = 2.4f;
            }
        }

        // ------------------------------------------------------------ runtime pieces: player car, traffic, walkers
        public static void Runtime(Transform gameRoot)
        {
            if (Data == null) return;
            // the player's car, parked outside the cottage
            var pc = Data.D("playerCar"); var pp = SidneyJson.ToV2(pc.L("pos"));
            var carPrefab = Load(PropDir + "vehicle_player.fbx");
            if (carPrefab)
            {
                var car = (GameObject)PrefabUtility.InstantiatePrefab(carPrefab); car.name = "Your car"; car.transform.SetParent(gameRoot);
                car.transform.position = new Vector3(pp.x, GroundOnly(pp.x, pp.y), pp.y);
                car.transform.rotation = Quaternion.Euler(0, pc.F("yaw"), 0);
                foreach (var t in car.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = 2;
                var bc = car.AddComponent<BoxCollider>(); bc.center = new Vector3(0, 0.95f, 0); bc.size = new Vector3(1.75f, 1.6f, 3.5f);
                var rb = car.AddComponent<Rigidbody>(); rb.isKinematic = true;
                var v = car.AddComponent<SidVehicle>(); v.playerCar = true; v.halfExtents = new Vector3(0.86f, 0.6f, 1.72f); v.wheelBase = 2.16f; v.wheelRadius = 0.34f;
                var door = new GameObject("Driver door").AddComponent<SidInteractable>(); door.transform.SetParent(car.transform, false); door.transform.localPosition = new Vector3(-1.2f, 0.9f, 0.1f);
                door.kind = SidKind.Vehicle; door.id = "player_car"; door.label = "Your car"; door.verb = "Drive"; door.radius = 2.6f;
                v.door = door;
                Log.Add("player car at " + car.transform.position);
            }
            // traffic
            var traffic = new GameObject("Traffic").AddComponent<SidTraffic>(); traffic.transform.SetParent(gameRoot);
            var cars = new List<GameObject>();
            for (int i = 0; i < 12; i++) { var c = Load(PropDir + "car_" + i + ".fbx"); if (c) cars.Add(c); }
            var taxi = Load(PropDir + "vehicle_taxi.fbx"); if (taxi) { cars.Add(taxi); cars.Add(taxi); }
            var van = Load(PropDir + "vehicle_delivery.fbx"); if (van) cars.Add(van);
            traffic.carPrefabs = cars.ToArray(); traffic.count = SidTraffic.AmbientLimit;
            traffic.brakeMat = StdMat("M_BrakeLight", SidUI.Hex("#FF3B30"), new Color(3.2f, 0.35f, 0.25f));
            traffic.signalMat = StdMat("M_Indicator", SidUI.Hex("#FFB02E"), new Color(3.0f, 1.5f, 0.2f));
            // taxis on call
            var taxiSvc = gameRoot.gameObject.AddComponent<SidTaxi>(); taxiSvc.taxiPrefab = taxi;
            // seagulls wheeling over the harbour and the marina
            var gulls = new GameObject("Seagulls").AddComponent<SidGulls>(); gulls.transform.SetParent(gameRoot);
            gulls.white = StdMat("M_GullWhite", SidUI.Hex("#F7F5F0"), Color.black); gulls.grey = StdMat("M_GullGrey", SidUI.Hex("#A7B0B9"), Color.black); gulls.beak = StdMat("M_GullBeak", SidUI.Hex("#F0A33E"), Color.black);
            gulls.centres = new[] { new Vector3(20, 12, -20), new Vector3(45, 14, 40), new Vector3(5, 13, -110), new Vector3(10, 15, 170), new Vector3(110, 16, -80) };
            TitleStage(gameRoot);
            // boats sailing lazy loops out on the strait
            SidneyStreets.Boats(gameRoot, SidneyTownBuilder.Layout.F("seaY", -1.7f));
            // ambient townsfolk strolling between pleasant spots
            var spots = WalkerSpots();
            var streets = SidneyInfillStreets.Footprints(SidneyTownBuilder.Layout);
            var spotGo = new GameObject("Walker spots"); spotGo.transform.SetParent(gameRoot);
            spotGo.AddComponent<SidWalkerSpots>().spots = spots.ToArray();
            var walkRoot = new GameObject("Townsfolk").transform; walkRoot.SetParent(gameRoot);
            int nw = 0;
            for (int i = 0; i < 100; i++)
            {
                var prefab = SidneyCharacters.Prefab("folk_" + (i % 20)); if (!prefab) continue;
                var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab); go.transform.SetParent(walkRoot);
                var sp = spots[rng.Next(spots.Count)] + new Vector3((float)rng.NextDouble() * 4 - 2, 0, (float)rng.NextDouble() * 4 - 2);
                sp = SidneyInfillStreets.Pavement(sp, streets);
                go.transform.position = new Vector3(sp.x, GroundOnly(sp.x, sp.z), sp.z);
                go.transform.rotation = Quaternion.Euler(0, rng.Next(360), 0);
                var agent = go.AddComponent<NavMeshAgent>(); agent.radius = 0.28f; agent.height = 1.5f; agent.speed = 1.1f; agent.obstacleAvoidanceType = ObstacleAvoidanceType.LowQualityObstacleAvoidance; agent.enabled = false;
                var w = go.AddComponent<SidWalker>(); w.body = go.GetComponent<SidCharacter>(); w.agent = agent; w.jogger = i % 7 == 3;
                (w.walkSpeed, w.jogSpeed) = SidneyStride.For(go);
                w.nightOwl = i % 3 == 1;          // about a third stay out for an evening stroll
                var cap = go.AddComponent<CapsuleCollider>(); cap.height = 1.5f; cap.radius = 0.25f; cap.center = new Vector3(0, 0.75f, 0);
                nw++;
            }
            Log.Add("townsfolk " + nw + " spots " + spots.Count);
        }
    
        internal static List<Vector3> WalkerSpots()
        {
            var spots = new List<Vector3>();
            var lay = SidneyTownBuilder.Layout;
            foreach (var o in lay.L("pois")) { var p = (Dictionary<string, object>)o; if (p.S("kind") == "shop" && p.Has("door")) spots.Add(p.V3("door") + Vector3.up * 0.1f); if (p.S("kind") == "npc_spot" || p.S("kind") == "postcard") spots.Add(p.V3("pos")); }
            foreach (var key in new[] { "promenade_park", "promenade_south", "park_inner" }) { var path = lay.D("paths").L(key); if (path != null) for (int i = 0; i < path.Count; i += 4) spots.Add(SidneyJson.ToV3((List<object>)path[i])); }
            foreach (var o in Data.L("grass")) { var g = (Dictionary<string, object>)o; var c = SidneyJson.ToV2(g.L("c")); spots.Add(new Vector3(c.x, 0.2f, c.y)); }
            for (float x = -350; x < -50; x += 30) { spots.Add(new Vector3(x, 0.2f, 11.5f)); spots.Add(new Vector3(x + 15, 0.2f, -11.5f)); }
            // and the pavements along every street, so people stroll the whole town
            SidCozyData.Load();
            foreach (var (ea, eb) in SidCozyData.Edges)
            {
                var pa = SidCozyData.Nodes[ea]; var pb = SidCozyData.Nodes[eb]; var dir = (pb - pa).normalized; var side = Vector3.Cross(Vector3.up, dir);
                float hw = SidTraffic.HalfWidth(ea, eb) + 1.6f, L = Vector3.Distance(pa, pb);
                for (float d = 14; d < L - 14; d += 22) { spots.Add(pa + dir * d + side * hw + Vector3.up * 0.2f); spots.Add(pa + dir * (d + 11) - side * hw + Vector3.up * 0.2f); }
            }
            var streets = SidneyInfillStreets.Footprints(lay);
            return spots.Select(p => SidneyInfillStreets.Pavement(p, streets)).Distinct().ToList();
        }

        public static Material StdMat(string name, Color c, Color emission)
        {
            string path = "Assets/Sidney/Town/Generated/" + name + ".mat";
            Directory.CreateDirectory("Assets/Sidney/Town/Generated");
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!m) { m = new Material(Shader.Find("Standard")); AssetDatabase.CreateAsset(m, path); }
            m.shader = Shader.Find("Standard"); m.color = c; m.SetFloat("_Glossiness", 0.35f);
            if (emission.maxColorComponent > 0) { m.EnableKeyword("_EMISSION"); m.SetColor("_EmissionColor", emission); m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None; }
            else m.DisableKeyword("_EMISSION");
            m.enableInstancing = true;
            EditorUtility.SetDirty(m);
            return m;
        }

        /// <summary>The title-screen set: a stone wall on the south promenade with the sea behind,
        /// display copies of both heroes, the car spot and the camera framings.</summary>
        static void TitleStage(Transform gameRoot)
        {
            var root = new GameObject("Title stage").transform; root.SetParent(gameRoot);
            const float X = -9f, Z = -98f;
            root.position = new Vector3(X, GroundOnly(X, Z), Z); root.rotation = Quaternion.Euler(0, 270, 0);
            var setPrefab = Load(PropDir + "menu_set.fbx");
            if (setPrefab)
            {
                var set = (GameObject)PrefabUtility.InstantiatePrefab(setPrefab); set.transform.SetParent(root, false);
                foreach (var r in set.GetComponentsInChildren<MeshRenderer>()) r.reflectionProbeUsage = ReflectionProbeUsage.Off;
                Static(set);
                var wall = new GameObject("Wall collider").AddComponent<BoxCollider>(); wall.transform.SetParent(root, false);
                wall.center = new Vector3(0, 0.31f, -0.4f); wall.size = new Vector3(3.6f, 0.62f, 0.8f);
            }
            else Log.Add("missing menu_set.fbx");
            Transform Marker(string name, Vector3 local, float yaw)
            {
                var t = new GameObject(name).transform; t.SetParent(root, false); t.localPosition = local; t.localRotation = Quaternion.Euler(0, yaw, 0); return t;
            }
            var stage = root.gameObject.AddComponent<SidMenuStage>();
            stage.seat = Marker("Seat", new Vector3(-0.45f, 0.26f, -0.2f), 0);
            stage.carSpot = Marker("Car spot", new Vector3(-3.7f, 0, 2.1f), 32);
            stage.standSpots = new[] { Marker("Stand Leo", new Vector3(-1.1f, 0, 1.4f), 20), Marker("Stand Mia", new Vector3(-2.25f, 0, 1.3f), 26) };
            stage.titleCam = Marker("Title camera", new Vector3(1.4f, 1.25f, 4.6f), 0); stage.titleLook = Marker("Title look", new Vector3(-0.9f, 0.95f, 0f), 0);
            stage.selectCam = Marker("Select camera", new Vector3(1.0f, 1.3f, 6.6f), 0); stage.selectLook = Marker("Select look", new Vector3(-0.45f, 0.75f, 1.2f), 0);
            ConfigureTitleHeroes(stage);
            Log.Add("title stage at " + root.position + " heroes " + stage.heroes.Length);
        }

        /// <summary>Update the hero display without rebuilding the harbour set or town.</summary>
        public static void ConfigureTitleHeroes(SidMenuStage stage)
        {
            var root = stage.transform;
            // Update 2.0: only the catalog heroes (Alex) keep a display copy; older ones (Leo, Mia) leave the set.
            // Other looks the player wears are spawned on the stage at runtime from the wardrobe catalog.
            foreach (var stale in root.GetComponentsInChildren<SidCharacter>(true).Where(h => h.name.StartsWith("Display ") && !SidLooks.Heroes.Any(x => x.id == h.castId)).ToList())
                UnityEngine.Object.DestroyImmediate(stale.gameObject);
            var shown = new List<SidCharacter>();
            var markers = stage.standSpots != null ? stage.standSpots.ToList() : new List<Transform>();
            foreach (var (id, name, _) in SidLooks.Heroes)
            {
                var hp = SidneyCharacters.Prefab(id);
                if (!hp) throw new System.InvalidOperationException("Missing title hero " + id);
                var character = root.GetComponentsInChildren<SidCharacter>(true).FirstOrDefault(h => h.castId == id);
                if (!character)
                {
                    var h = (GameObject)PrefabUtility.InstantiatePrefab(hp); h.transform.SetParent(root, false); h.name = "Display " + id;
                    character = h.GetComponent<SidCharacter>();
                }
                character.gameObject.SetActive(false);
                shown.Add(character);
                if (markers.Count < shown.Count)
                {
                    var marker = new GameObject("Stand " + name).transform;
                    marker.SetParent(root, false); marker.localPosition = new Vector3(-1.1f - (shown.Count - 1) * 1.15f, 0, 1.3f);
                    marker.localRotation = Quaternion.Euler(0, 26, 0); markers.Add(marker);
                }
            }
            stage.heroes = shown.ToArray();
            stage.standSpots = markers.ToArray();
        }
}
}
