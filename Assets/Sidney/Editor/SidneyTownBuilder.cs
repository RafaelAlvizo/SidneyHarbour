using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEditor;
using SidneyHarbor;
using SidneyHarbor.Game;

namespace SidneyHarbor.EditorTools
{
    /// <summary>Assembles the Sidney town from the Blender chunks (Assets/Sidney/Town), the prop
    /// prefabs (Assets/Sidney/Props) and the layout file exported alongside them.</summary>
    public static class SidneyTownBuilder
    {
        const string TownDir = "Assets/Sidney/Town", PropDir = "Assets/Sidney/Props";
        static readonly Dictionary<string, GameObject> prefabCache = new Dictionary<string, GameObject>();
        public static Dictionary<string, object> Layout;
        public static Transform Root, PropsRoot, CollidersRoot;
        static System.Random rng = new System.Random(1902);

        public static Dictionary<string, object> LoadLayout()
        {
            var ta = AssetDatabase.LoadAssetAtPath<TextAsset>("Assets/Sidney/Resources/sidney_layout.json");
            if (!ta) throw new Exception("sidney_layout.json missing");
            return Layout = (Dictionary<string, object>)SidneyJson.Parse(ta.text);
        }

        /// <summary>The street a shop stands on, for its way out: "Beacon Avenue" unless its place in the data names another (ST-6).</summary>
        internal static string ShopStreet(string id)
        {
            var poi = (Layout ?? LoadLayout()).L("pois").OfType<Dictionary<string, object>>().FirstOrDefault(p => p.S("kind") == "shop" && p.S("id") == id);
            return SidneyHarbor.Game.SidMapMarkers.FullStreet(poi?.S("street"));
        }

        internal static GameObject Prefab(string path)
        {
            if (prefabCache.TryGetValue(path, out var p)) return p;
            p = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (!p) Debug.LogWarning("Sidney prefab missing: " + path);
            prefabCache[path] = p;
            return p;
        }

        public static GameObject Build()
        {
            prefabCache.Clear();
            rng = new System.Random(1902);
            SidneyMaterials.Build();
            // the town chunks stay readable (SidneyRebuild cuts the replaced buildings out of them; see the postprocessor)
            foreach (var f in Directory.GetFiles(TownDir, "Sidney_*.fbx"))
            {
                var imp = AssetImporter.GetAtPath(f.Replace('\\', '/')) as ModelImporter;
                if (imp && !imp.isReadable && !f.Contains("Land") && !f.Contains("Backdrop")) imp.SaveAndReimport();
            }
            SidneyMaterials.Remap(TownDir);
            SidneyMaterials.Remap(PropDir);
            LoadLayout();
            StylisedPicnicTable();
            var root = new GameObject("Sidney (town)");
            Root = root.transform;
            var chunks = Town(root.transform);
            Physics.SyncTransforms();
            // v0.7: a clean road / kerb / pavement layer and the round roundabout
            SidneyInfillStreets.Grade(root.transform);
            SidneySurface.Build(root.transform);
            foreach (var l in SidneySurface.Log) Debug.Log("SIDNEY_SURFACE " + l);
            CollidersRoot = new GameObject("Colliders").transform; CollidersRoot.SetParent(Root);
            Colliders();
            PropsRoot = new GameObject("Props").transform; PropsRoot.SetParent(Root);
            SidneyCozyTown.LoadData();
            Physics.SyncTransforms();
            Props();
            SidneyCozyTown.Build(root.transform);
            // v0.7: the old mixed-style buildings make way for the storybook kit
            Physics.SyncTransforms();
            var storybook = new GameObject("Storybook buildings").transform; storybook.SetParent(root.transform);
            SidneyRebuild.Buildings(chunks, storybook);
            foreach (var l in SidneyRebuild.Log) Debug.Log("SIDNEY_REBUILD " + l);
            // open water by data (sidney_layout.json "sea": the Port Sidney Marina and the Pier Hotel's platform, ticket 14J)
            SidneySeaAreas.Apply(root.transform);
            foreach (var l in SidneySeaAreas.Log) Debug.Log("SIDNEY_SEA " + l);
            Boundaries();
            SidneyNavigationCollision.ClearPaths(root.transform, Layout);
            return root;
        }

        // ------------------------------------------------------------------ chunks
        static Transform Town(Transform parent)
        {
            var townRoot = new GameObject("Town chunks").transform; townRoot.SetParent(parent);
            bool flip = false; bool probed = false;
            foreach (var path in Directory.GetFiles(TownDir, "Sidney_*.fbx").Select(p => p.Replace('\\', '/')).OrderBy(p => p))
            {
                var prefab = Prefab(path); if (!prefab) continue;
                var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
                go.transform.SetParent(townRoot, false);
                var probe = go.transform.GetComponentsInChildren<Transform>().FirstOrDefault(t => t.name.StartsWith("AxisProbe"));
                if (probe && !probed)
                {
                    var r = probe.GetComponent<Renderer>();
                    var c = r ? r.bounds.center : probe.position;
                    flip = c.x < 0 && c.z < 0;
                    probed = true;
                    Debug.Log("SIDNEY_AXIS_PROBE " + c + (flip ? " -> rotating chunks 180" : " -> ok"));
                }
                if (flip) go.transform.rotation = Quaternion.Euler(0, 180, 0);
                foreach (var t in go.GetComponentsInChildren<Transform>(true))
                {
                    if (t.name.StartsWith("AxisProbe")) { UnityEngine.Object.DestroyImmediate(t.gameObject); continue; }
                    var mr = t.GetComponent<MeshRenderer>(); if (!mr) continue;
                    string n = t.name;
                    if (n.StartsWith("Water"))
                    {
                        t.gameObject.layer = 4;
                        mr.shadowCastingMode = ShadowCastingMode.Off; mr.receiveShadows = true;
                        GameObjectUtility.SetStaticEditorFlags(t.gameObject, StaticEditorFlags.BatchingStatic);
                        continue;
                    }
                    if (n.StartsWith("Backdrop") || n.StartsWith("Land"))
                    {
                        mr.shadowCastingMode = n.StartsWith("Land") ? ShadowCastingMode.On : ShadowCastingMode.Off;
                        GameObjectUtility.SetStaticEditorFlags(t.gameObject, StaticEditorFlags.BatchingStatic);
                        continue;
                    }
                    if (n.StartsWith("Home_"))
                    {
                        // the player's cottage: kept dynamic so the cut-away camera can hide roof / walls
                        mr.shadowCastingMode = ShadowCastingMode.On;
                        continue;
                    }
                    if (n.StartsWith("Ground"))
                    {
                        var mc = t.gameObject.AddComponent<MeshCollider>(); mc.sharedMesh = t.GetComponent<MeshFilter>().sharedMesh;
                        mr.shadowCastingMode = ShadowCastingMode.On;
                    }
                    if (n.StartsWith("Details")) mr.shadowCastingMode = ShadowCastingMode.On;
                    GameObjectUtility.SetStaticEditorFlags(t.gameObject, StaticEditorFlags.BatchingStatic | StaticEditorFlags.OccluderStatic | StaticEditorFlags.OccludeeStatic | StaticEditorFlags.ReflectionProbeStatic);
                }
            }
            return townRoot;
        }

        // ------------------------------------------------------------------ colliders
        static void Colliders()
        {
            int n = 0;
            foreach (var o in Layout.L("colliders"))
            {
                var d = o as Dictionary<string, object>; if (d == null) continue;
                string kind = d.S("kind", "solid");
                var go = new GameObject("Collider " + kind);
                go.transform.SetParent(CollidersRoot, false);
                if (d.Has("line"))
                {
                    var l = d.L("line");
                    var a = SidneyJson.ToV2(l[0] as List<object>); var b = SidneyJson.ToV2(l[1] as List<object>);
                    float y = d.F("y"), h = d.F("h", 1.2f);
                    var mid = (a + b) * .5f; var dir = b - a;
                    go.transform.position = new Vector3(mid.x, y + h * .5f, mid.y);
                    go.transform.rotation = Quaternion.LookRotation(new Vector3(dir.x, 0, dir.y));
                    var bc = go.AddComponent<BoxCollider>(); bc.size = new Vector3(.25f, h, dir.magnitude + .1f);
                    // shore walls only keep townsfolk (navmesh) and cars out of the sea; the player can jump in and swim
                    if (kind == "shore") go.layer = 8;
                }
                else
                {
                    var c = d.V3("c"); var s = d.V3("s");
                    go.transform.position = c;
                    go.transform.rotation = Quaternion.Euler(d.F("tilt"), d.F("yaw"), 0);
                    var bc = go.AddComponent<BoxCollider>(); bc.size = s;
                }
                GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.BatchingStatic);
                n++;
            }
            Debug.Log("SIDNEY_COLLIDERS " + n);
        }

        static void Boundaries()
        {
            var b = Layout.L("bounds");
            if (b == null) return;
            float x0 = (float)(double)b[0], z0 = (float)(double)b[1], x1 = (float)(double)b[2], z1 = (float)(double)b[3];
            // Continue below the sea floor: the same walls must contain swimmers.
            void Wall(Vector3 c, Vector3 s) { var g = new GameObject("Town edge"); g.transform.SetParent(CollidersRoot); c.y = -20; s.y = 80; g.transform.position = c; g.AddComponent<BoxCollider>().size = s; }
            Wall(new Vector3(x0, 10, (z0 + z1) / 2), new Vector3(1, 20, z1 - z0));
            Wall(new Vector3((x0 + x1) / 2, 10, z0), new Vector3(x1 - x0, 20, 1));
            Wall(new Vector3((x0 + x1) / 2, 10, z1), new Vector3(x1 - x0, 20, 1));
            Wall(new Vector3(x1, 10, (z0 + z1) / 2), new Vector3(1, 20, z1 - z0));
        }

        // ------------------------------------------------------------------ props
        static readonly string[] Cars = { "sedan", "suv", "van", "hatchback-sports", "delivery", "sedan-sports" };

        internal static string PrefabPath(Dictionary<string, object> p)
        {
            string id = p.S("id");
            int v = p.I("variant");
            switch (id)
            {
                case "sidney_lamp": return PropDir + "/sidney_lamp_basket.fbx";     // every lamp gets a hanging flower basket
                case "street_tree": case "garden_tree": case "park_tree": case "wild_tree":
                    {
                        string sp = p.S("species", "maple");
                        int count = sp == "maple" || sp == "cherry" || sp == "fir" ? 3 : sp == "autumn" ? 1 : 2;
                        return PropDir + "/tree_" + sp + "_" + rng.Next(count) + ".fbx";
                    }
                case "boat": return PropDir + "/boat_" + (v % 4) + ".fbx";
                case "boat_small": return PropDir + "/boat_small_" + (v % 3) + ".fbx";
                case "parked_car": return PropDir + "/car_" + (v % 12) + ".fbx";
                case "coast_rock": return "Assets/Harbor/Resources/City/coast_rocks_02.fbx";
                case "picnic_table": return AssetDatabase.LoadAssetAtPath<GameObject>(PicnicPrefab) ? PicnicPrefab : "Assets/Harbor/Resources/City/wooden_picnic_table.fbx";
                case "shrub": return PropDir + "/shrub_" + (v % 3) + ".fbx";
                case "boulder": return PropDir + "/boulder_" + rng.Next(4) + ".fbx";
                default: return PropDir + "/" + id + ".fbx";
            }
        }

        static void Props()
        {
            var lampsRoot = new GameObject("Lamps").transform; lampsRoot.SetParent(PropsRoot);
            int n = 0;
            foreach (var o in Layout.L("props"))
            {
                var p = o as Dictionary<string, object>; if (p == null) continue;
                string id = p.S("id");
                if (id == "parked_car" && SidneyCozyTown.Removed(p.V3("pos"))) continue;
                var prefab = Prefab(PrefabPath(p)); if (!prefab) continue;
                var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
                go.name = id;
                go.transform.SetParent(id == "sidney_lamp" ? lampsRoot : PropsRoot, false);
                go.transform.position = p.V3("pos");
                go.transform.rotation = Quaternion.Euler(0, p.F("yaw"), 0);
                float s = p.F("scale", 1);
                go.transform.localScale = id == "hedge" ? new Vector3(p.F("length", 3), 1, 1) : Vector3.one * s;
                Configure(go, id, p);
                n++;
            }
            Debug.Log("SIDNEY_PROPS " + n + ", lifted onto the new street surface " + SidneySurface.LiftOntoSurface(PropsRoot, lampsRoot));
        }

        internal static void Configure(GameObject go, string id, Dictionary<string, object> p)
        {
            bool dynamicProp = id == "boat" || id == "boat_small";
            foreach (var r in go.GetComponentsInChildren<Renderer>())
            {
                if (!dynamicProp) GameObjectUtility.SetStaticEditorFlags(r.gameObject, StaticEditorFlags.BatchingStatic | StaticEditorFlags.OccludeeStatic);
                if (id == "flowerbed_round" || id == "flowerbed_long" || id == "a_board" || id == "mailbox_post" || id == "driftwood") r.shadowCastingMode = ShadowCastingMode.Off;
            }
            switch (id)
            {
                case "sidney_lamp":
                    Capsule(go, .14f, 4.4f);
                    var lamp = go.AddComponent<SidneyLamp>();
                    var lightGo = new GameObject("Lamp light"); lightGo.transform.SetParent(go.transform, false); lightGo.transform.localPosition = new Vector3(0, 4.0f, 0);
                    var l = lightGo.AddComponent<Light>(); l.type = LightType.Point; l.range = 14; l.color = new Color(1, .8f, .55f); l.intensity = 1.6f; l.shadows = LightShadows.None; l.renderMode = LightRenderMode.Auto; l.enabled = false;
                    lamp.lightSource = l;
                    break;
                case "bench":
                    Box(go, new Vector3(0, .45f, 0), new Vector3(1.9f, .9f, .6f));
                    var seat = go.AddComponent<HarborInteractable>(); seat.kind = InteractionKind.Seat; seat.id = "seat"; seat.label = "Sit and enjoy the view";
                    break;
                case "planter": Box(go, new Vector3(0, .35f, 0), new Vector3(1.35f, .7f, .65f)); break;
                case "planter_large": Capsule(go, .72f, 1.2f); break;
                case "bin": Capsule(go, .3f, 1f); break;
                case "heritage_clock": Capsule(go, .38f, 4.6f); break;
                case "flagpole": Box(go, new Vector3(0, .5f, 0), new Vector3(1, 1, 1)); Capsule(go, .1f, 11); break;
                case "noticeboard":
                    Box(go, new Vector3(0, 1.3f, 0), new Vector3(2.1f, 2.6f, .35f));
                    var it = go.AddComponent<HarborInteractable>(); it.kind = InteractionKind.Board; it.id = "board"; it.label = "Read the harbour noticeboard";
                    break;
                case "sidney_sign": Box(go, new Vector3(0, 1.1f, 0), new Vector3(4.6f, 2.2f, 1.0f)); break;
                case "hedge": Box(go, new Vector3(0, .55f, 0), new Vector3(1f, 1.1f, .9f)); SidFoliage.Tag(go); break;
                case "shrub": SidFoliage.Tag(go); break;
                case "parked_car": Box(go, new Vector3(0, .75f, 0), new Vector3(1.9f, 1.5f, 4.5f)); break;
                case "picnic_table": Box(go, new Vector3(0, .4f, 0), new Vector3(1.9f, .8f, 1.8f)); break;
                case "street_tree": case "garden_tree": case "park_tree": case "wild_tree":
                    Capsule(go, .32f, 5);
                    { var lod = go.AddComponent<LODGroup>(); lod.SetLODs(new[] { new LOD(.01f, go.GetComponentsInChildren<Renderer>()) }); lod.RecalculateBounds(); }
                    // Update 2.0: the camera's foliage fade takes only marked plants (it used to take every building with a flower box)
                    SidFoliage.Tag(go);
                    break;
                case "boat": case "boat_small": go.AddComponent<HarborFloat>(); SidneyBoatCollision.Configure(go); break;
                case "beacon_light": Capsule(go, .9f, 6); break;
                case "life_ring": Capsule(go, .1f, 1.8f); break;
            }
        }

        // ------------------------------------------------------------------ cohesion (Update 2.0)
        const string PicnicPrefab = "Assets/Sidney/Town/Generated/Props/picnic_table.prefab";

        /// <summary>A storybook picnic table (wood planks on A-frame legs, the town's M_Wood on Sidney/Lit) instead of the
        /// photo-scanned one (6.7k vertices with a glossy scan texture, the one photographic prop among the toy-like
        /// street furniture). Same footprint as before: top 1.8 x 0.75 m at 0.74 m, benches centred 0.55 m either side at
        /// 0.44 m, so the seats, the 1.9 x 0.8 x 1.8 collider and the placement all still fit.</summary>
        static void StylisedPicnicTable()
        {
            var wood = AssetDatabase.LoadAssetAtPath<Material>(SidneyMaterials.Folder + "/M_Wood.mat");
            if (!wood) { Debug.LogWarning("SIDNEY picnic table: M_Wood missing, keeping the scanned table"); return; }
            var v = new List<Vector3>(); var n = new List<Vector3>(); var c = new List<Color>(); var uv = new List<Vector2>(); var tri = new List<int>();
            void Box(Vector3 centre, Vector3 size, Quaternion rot, float shade)
            {
                var h = size * 0.5f;
                foreach (var d in new[] { Vector3.right, Vector3.left, Vector3.up, Vector3.down, Vector3.forward, Vector3.back })
                {
                    var a = Mathf.Abs(d.y) > 0.5f ? Vector3.right : Vector3.up; var b = Vector3.Cross(d, a);
                    int i = v.Count; var nn = rot * d;
                    float s = shade * (d.y > 0.5f ? 1f : d.y < -0.5f ? 0.8f : 0.93f);
                    for (int k = 0; k < 4; k++)
                    {
                        float sa = k == 1 || k == 2 ? 1 : -1, sb = k >= 2 ? 1 : -1;
                        var local = Vector3.Scale(d, h) + Vector3.Scale(a, h) * sa + Vector3.Scale(b, h) * sb;
                        v.Add(centre + rot * local); n.Add(nn); c.Add(new Color(s, s, s, 1));
                        uv.Add(new Vector2(Vector3.Dot(local, a) * 1.5f, Vector3.Dot(local, b) * 1.5f));      // grain along the long side
                    }
                    bool outward = Vector3.Dot(Vector3.Cross(v[i + 1] - v[i], v[i + 2] - v[i]), nn) > 0;
                    if (outward) tri.AddRange(new[] { i, i + 1, i + 2, i, i + 2, i + 3 }); else tri.AddRange(new[] { i, i + 2, i + 1, i, i + 3, i + 2 });
                }
            }
            for (int k = -2; k <= 2; k++) Box(new Vector3(0, 0.7175f, k * 0.152f), new Vector3(1.8f, 0.045f, 0.14f), Quaternion.identity, 1f);   // top planks
            foreach (float side in new[] { -1f, 1f })
                foreach (float off in new[] { -0.0675f, 0.0675f }) Box(new Vector3(0, 0.42f, side * 0.55f + off), new Vector3(1.8f, 0.04f, 0.13f), Quaternion.identity, 0.97f);   // bench planks
            foreach (float x in new[] { -0.62f, 0.62f })
            {
                foreach (float side in new[] { -1f, 1f })
                    Box(new Vector3(x, 0.36f, side * 0.365f), new Vector3(0.07f, 0.81f, 0.09f), Quaternion.Euler(side * -27.2f, 0, 0), 0.86f);       // A-frame legs
                Box(new Vector3(x, 0.67f, 0), new Vector3(0.06f, 0.05f, 0.7f), Quaternion.identity, 0.86f);         // top bearer
                Box(new Vector3(x, 0.375f, 0), new Vector3(0.06f, 0.05f, 1.36f), Quaternion.identity, 0.86f);       // bench bearer
            }
            Box(new Vector3(0, 0.3f, 0), new Vector3(1.24f, 0.05f, 0.06f), Quaternion.identity, 0.86f);              // stretcher
            var mesh = new Mesh { name = "picnic_table_storybook" };
            mesh.SetVertices(v); mesh.SetNormals(n); mesh.SetColors(c); mesh.SetUVs(0, uv); mesh.SetTriangles(tri, 0);
            mesh.RecalculateTangents(); mesh.RecalculateBounds();
            Directory.CreateDirectory(Path.GetDirectoryName(PicnicPrefab));
            string meshPath = Path.ChangeExtension(PicnicPrefab, ".asset");
            AssetDatabase.DeleteAsset(meshPath); AssetDatabase.CreateAsset(mesh, meshPath);
            var go = new GameObject("picnic_table");
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>(); mr.sharedMaterial = wood; mr.reflectionProbeUsage = ReflectionProbeUsage.Off;
            PrefabUtility.SaveAsPrefabAsset(go, PicnicPrefab);
            UnityEngine.Object.DestroyImmediate(go);
            prefabCache.Remove(PicnicPrefab);
        }

        static void Capsule(GameObject go, float r, float h) { var c = go.AddComponent<CapsuleCollider>(); c.radius = r; c.height = h; c.center = new Vector3(0, h / 2, 0); }
        static void Box(GameObject go, Vector3 c, Vector3 s) { var b = go.AddComponent<BoxCollider>(); b.center = c; b.size = s; }
    }
}
