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
    /// <summary>Morning Tide Coffee House, in place of Beacon Bakery on Beacon Avenue (the approved Coffee Shop concept,
    /// ArtSource/CoffeeShop/Concepts).  One producer for the whole venue (TOWN_RULES §4):
    /// · the building: the bakery's shop POI hands its lot to the venue ("venue": cozy_cafe_0, "front": the facade line).
    ///   SidneyRebuild cuts the old building out of the merged chunk meshes (its venue lots; CutVenueLots on the saved
    ///   scene) and this places the venue kit (make_buildings.py cafe_house: walnut shopfront, striped awnings, cream
    ///   portico with the arched door, the chocolate mansard with two dormers and the arched sign frontispiece);
    /// · the street front: the "Morning Tide / Coffee House" sign face, the two display windows (WIN-2: cakes, muffins,
    ///   bread and cupcakes on shelves behind the glass), terracotta planters of hydrangeas by the door, two rattan bistro
    ///   sets, the chalkboard A-frame, the doormat, the door and its badge;
    /// · the room below the town (a SidRoom like every shop), laid out as the approved floor plan inside the building's
    ///   own footprint, its two windows where the facade has its display windows (WIN-3): the coffee counter with the
    ///   espresso machine, the cake and the register; the curved pastry case with croissants, doughnuts, cupcakes, tarts,
    ///   muffins and the cookie stand under its cloche; the lounge (caramel sofa, two cream armchairs, a coffee table on a
    ///   rug); round tables with tub armchairs; square tables and window tables with bentwood chairs; hydrangeas and lattes
    ///   on the tables; brass pendants and sconces, coffee paintings, the arched menu board, plants;
    /// · interaction points (SidKind.CoffeeShop): every seat, the pastry case, the menu board; the counter (the existing
    ///   "cafe" shop window: Rosa's menu, her counter shift); zones (SidCoffeeShopZone) for the ordering and social
    ///   gameplay to come.
    /// Runs inside SidneyPolish.Run on every town build and, for the saved scene, from InstallCafe (idempotent).</summary>
    public static partial class SidneyPolish
    {
        const string CafeRootName = SidCoffeeShop.VenueName;
        const string CafeModels = "Assets/Sidney/CoffeeShop/Models/";
        const string CafeTex = "Assets/Sidney/CoffeeShop/Textures/";
        const string CafeMats = "Assets/Sidney/CoffeeShop/Materials/";
        const string CafeGen = "Assets/Sidney/Town/Generated/CoffeeShop";
        const float CafeRoomY = -92f;                       // below the restaurant (-80), the arcade (-68) and every other room
        static readonly List<string> CafeLog = new List<string>();
        static Dictionary<string, object> cafeProps, cafeFurn;
        static readonly Dictionary<string, Material> cafeMeshyMats = new Dictionary<string, Material>();
        static Material cafeSign, cafeDay, cafeDusk, cafeHalo, cafeRug, cafeMat, cafeGlowMat, cafeChalk, cafeMenu, cafeAFrame;
        static Material[] cafePaintings;

        // ------------------------------------------------------------------ entry points
        [MenuItem("Sidney Harbor/Install Morning Tide Coffee House (saved scene)")]
        public static void InstallCafe()
        {
            CafeLog.Clear();
            Directory.CreateDirectory("Reports/Sidney/CoffeeShop");
            try
            {
                var scene = EditorSceneManager.OpenScene("Assets/Sidney/Scenes/Sidney.unity", OpenSceneMode.Single);
                var town = GameObject.Find("Sidney (town)");
                if (!town) throw new Exception("Sidney (town) not found in the saved scene");
                SidneyTownBuilder.Root = town.transform;
                SidneyTownBuilder.LoadLayout();
                SidneyCozyTown.LoadData();
                toy = SidneyCozyTown.ToyMat("M_InteriorToy", Color.white);
                glow = SidneyCozyTown.StdMat("M_InteriorGlow", SidUI.Hex("#FFF3D6"), new Color(2.4f, 1.9f, 1.2f));
                glass = SidneyCozyTown.StdMat("M_DisplayGlass", SidUI.Hex("#DDEFF4"), new Color(0.12f, 0.16f, 0.18f));
                signFont = AssetDatabase.LoadAssetAtPath<Font>("Assets/Sidney/Resources/Fonts/Nunito-ExtraBold.ttf");
                if (rng == null) rng = new System.Random(909);
                MarkerArt();
                var game = GameObject.Find("Sidney Game");
                var portals = game ? game.transform.Find("Lived-in pass/Rooms behind doors") : null;
                if (!portals) throw new Exception("Sidney Game/Lived-in pass/Rooms behind doors not found");
                // the old building goes: its triangles in the chunk meshes, its shell colliders, Beacon Bakery's street
                // front and room (the counter is kept and moves into the new room), its pavement chairs
                SidneyRebuild.Log.Clear();
                int cut = SidneyRebuild.CutVenueLots(town.transform);
                CafeLog.Add("old building: " + cut + " triangles cut from the chunk meshes");
                CafeLog.AddRange(SidneyRebuild.Log);
                CafeClearOld(town.transform, game.transform);
                Physics.SyncTransforms();
                Cafe(portals);
                EditorSceneManager.MarkSceneDirty(scene); EditorSceneManager.SaveScene(scene); AssetDatabase.SaveAssets();
                CafeLog.Add("OK");
            }
            catch (Exception e) { CafeLog.Add("EXCEPTION " + e); Debug.LogException(e); }
            File.WriteAllLines("Reports/Sidney/CoffeeShop/install.txt", CafeLog);
            foreach (var l in CafeLog) Debug.Log("SIDNEY_CAFE " + l);
            if (Application.isBatchMode) EditorApplication.Exit(CafeLog.LastOrDefault() == "OK" ? 0 : 1);
        }

        static Dictionary<string, object> CafePoi() => SidneyTownBuilder.Layout.L("pois").Cast<Dictionary<string, object>>()
            .FirstOrDefault(p => p.S("kind") == "shop" && p.S("id") == SidCoffeeShop.StoreId && p.Has("venue"));

        /// <summary>The venue's frame on the street: its front point (the facade line, on the ground) and facing.</summary>
        static Matrix4x4 CafeFrontFrame(Dictionary<string, object> poi)
        {
            var at = poi.Has("front") ? poi.V3("front") : poi.V3("door");
            at.y = SidneyCozyTownGround(at.x, at.z);
            return Matrix4x4.TRS(at, Quaternion.Euler(0, poi.F("yaw") + 180f, 0), Vector3.one);
        }

        /// <summary>The saved scene only: what Beacon Bakery left (its store root with the street front and the room, the
        /// layout shell colliders, the pavement chairs and tables).  A rebuild never makes them (the shop passes skip a
        /// venue POI, the data has no shell colliders any more).  The shop counter is kept for the new room.</summary>
        static void CafeClearOld(Transform town, Transform game)
        {
            var poi = CafePoi(); if (poi == null) throw new Exception("no cafe shop POI with a venue in sidney_layout.json");
            var F = CafeFrontFrame(poi); var inv = F.inverse;
            var sz = poi.L("size"); float hw = (float)(double)sz[0] / 2 + 0.8f, depth = (float)(double)sz[1] + 1.2f;
            bool InFootprint(Vector3 p) { var l = inv.MultiplyPoint3x4(p); return Mathf.Abs(l.x) < hw && l.z < 0.4f && l.z > -depth; }
            bool OnPavement(Vector3 p) { var l = inv.MultiplyPoint3x4(p); return Mathf.Abs(l.x) < hw + 1f && l.z >= -0.5f && l.z < 5.0f; }
            var counter = Object.FindObjectsByType<SidInteractable>(FindObjectsInactive.Include, FindObjectsSortMode.None).FirstOrDefault(i => i.kind == SidKind.Shop && i.id == SidCoffeeShop.StoreId);
            if (counter) counter.transform.SetParent(game, true);
            foreach (var st in Object.FindObjectsByType<SidStore>(FindObjectsInactive.Include, FindObjectsSortMode.None).Where(s => s.id == SidCoffeeShop.StoreId && s.label != CafeRootName).ToList())
            { CafeLog.Add("removed " + st.label + " (street front and room)"); Object.DestroyImmediate(st.gameObject); }
            var cols = town.Find("Colliders");
            if (cols)
                foreach (var t in cols.Cast<Transform>().Where(t => t.name.StartsWith("Collider") && InFootprint(t.position)).ToList())
                { CafeLog.Add("removed shell collider at " + t.position.ToString("F1")); Object.DestroyImmediate(t.gameObject); }
            var shops = game.Find("Shop interiors");
            if (shops)
                foreach (var t in shops.Cast<Transform>().Where(t => (t.name == "furn_chair" || t.name == "furn_side_table") && OnPavement(t.position)).ToList())
                { CafeLog.Add("removed the bakery's pavement " + t.name + " at " + t.position.ToString("F1")); Object.DestroyImmediate(t.gameObject); }
        }

        // ------------------------------------------------------------------ the venue
        internal static void Cafe(Transform portals)
        {
            var poi = CafePoi();
            if (poi == null) { Log.Add("coffee shop: no cafe shop POI with a venue"); CafeLog.Add("no venue POI"); return; }
            foreach (var old in portals.Cast<Transform>().Where(t => t.name == CafeRootName).ToList()) Object.DestroyImmediate(old.gameObject);
            var keepDir = emitDir; int keepCount = meshCount;
            if (AssetDatabase.IsValidFolder(CafeGen)) AssetDatabase.DeleteAsset(CafeGen);
            Directory.CreateDirectory(CafeGen); Directory.CreateDirectory(CafeMats);
            AssetDatabase.Refresh();
            emitDir = CafeGen; meshCount = 0;
            try
            {
                CafeAssets();
                string kitId = poi.S("venue");
                var building = CafeBuilding(kitId, CafeFrontFrame(poi));
                var meta = BuildingMeta(kitId);
                var root = new GameObject(CafeRootName).transform; root.SetParent(portals);
                var f = building.forward; f.y = 0; f.Normalize();
                var room = CafeRoom(root, building.position - f * 6f, Quaternion.LookRotation(f).eulerAngles.y, out var arrive, out var roomRoot, out var keeper, out var machine);
                CafeFront(root, building, meta, arrive, out var outside, out var patio);
                var exit = Door(roomRoot, room.L(0, 1.0f, room.hd - 0.35f), "Back out to " + SidneyTownBuilder.ShopStreet(SidCoffeeShop.StoreId), "Leave", outside, false, 1.8f);
                foreach (var z in roomRoot.GetComponentsInChildren<SidCoffeeShopZone>(true).Where(z => z.kind == SidCoffeeShopZone.Kind.Entrance)) z.points = new[] { exit };
                var st = root.gameObject.AddComponent<SidStore>(); st.id = SidCoffeeShop.StoreId; st.label = CafeRootName; st.kind = SidStore.Kind.Shop;
                st.outside = outside; st.room = roomRoot.GetComponent<SidRoom>(); st.keeperSpot = SidCast.ForShop(SidCoffeeShop.StoreId) != null ? keeper : null;
                var venue = root.gameObject.AddComponent<SidCoffeeShop>(); venue.store = st; venue.machine = machine;
                venue.windowViews = roomRoot.GetComponentsInChildren<Renderer>(true).Where(r => r.name == "Window view").ToArray();
                venue.dayView = cafeDay; venue.duskView = cafeDusk;
                var its = root.GetComponentsInChildren<SidInteractable>(true);
                Log.Add("coffee shop: " + CafeRootName + " in " + building.name + " at " + building.position.ToString("F1") + ", " + its.Count(i => i.id == "seat") + " seats, room at y " + CafeRoomY);
                CafeLog.Add("venue " + building.name + " at " + building.position.ToString("F2") + " yaw " + building.eulerAngles.y.ToString("F0")
                    + "; seats inside " + its.Count(i => i.kind == SidKind.CoffeeShop && i.id == "seat") + ", outside " + its.Count(i => i.kind == SidKind.Seat)
                    + "; zones " + root.GetComponentsInChildren<SidCoffeeShopZone>(true).Length + "; extras " + roomRoot.GetComponentsInChildren<SidExtra>(true).Length
                    + "; lights " + roomRoot.GetComponentsInChildren<Light>(true).Length + "; room " + roomRoot.position.ToString("F1") + "; keeper " + (st.keeperSpot ? "Rosa" : "none"));
            }
            finally { emitDir = keepDir; meshCount = keepCount; }
        }

        /// <summary>The venue kit on its lot (Cozy buildings, so it counts as kit architecture everywhere), its collision:
        /// a box inside the walls and the window boxes and planters along the front.</summary>
        static Transform CafeBuilding(string kitId, Matrix4x4 F)
        {
            var town = SidneyTownBuilder.Root;
            var cozy = town.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == "Cozy buildings");
            if (!cozy) { cozy = new GameObject("Cozy buildings").transform; cozy.SetParent(town); }
            foreach (var old in cozy.Cast<Transform>().Where(t => t.name == kitId).ToList()) Object.DestroyImmediate(old.gameObject);
            string path = "Assets/Sidney/Town/Cozy/" + kitId + ".fbx";
            RemapKit(path);
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (!prefab) throw new Exception("missing " + path);
            var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab); go.name = kitId;
            go.transform.SetParent(cozy, false);
            go.transform.SetPositionAndRotation(F.GetColumn(3), F.rotation); go.transform.localScale = Vector3.one;
            var meta = BuildingMeta(kitId);
            float w = meta.F("w"), d = meta.F("d"), eave = meta.F("eave", 4.7f);
            var col = go.AddComponent<BoxCollider>(); col.center = new Vector3(0, eave / 2, -d / 2); col.size = new Vector3(w - 0.1f, eave, d);
            var roof = go.AddComponent<BoxCollider>(); roof.center = new Vector3(0, eave + 1.3f, -d / 2 - 0.6f); roof.size = new Vector3(w - 2.4f, 2.6f, d - 3.6f);
            foreach (var bay in meta.L("bays").Cast<List<object>>())
            {
                float x0 = (float)(double)bay[0], x1 = (float)(double)bay[1];
                var wb = go.AddComponent<BoxCollider>(); wb.center = new Vector3((x0 + x1) / 2, 0.33f, 0.24f); wb.size = new Vector3(x1 - x0 - 0.2f, 0.66f, 0.5f);
            }
            foreach (var r in go.GetComponentsInChildren<MeshRenderer>()) { r.shadowCastingMode = ShadowCastingMode.On; r.reflectionProbeUsage = ReflectionProbeUsage.Off; }
            foreach (var t in go.GetComponentsInChildren<Transform>(true))
                GameObjectUtility.SetStaticEditorFlags(t.gameObject, StaticEditorFlags.BatchingStatic | StaticEditorFlags.OccludeeStatic | StaticEditorFlags.OccluderStatic);
            SidneyScenePolish.RepairKit(go.transform);
            CafeLog.Add("venue building " + kitId + " at " + go.transform.position.ToString("F2"));
            return go.transform;
        }

        // ------------------------------------------------------------------ materials and models
        static Material CMat(string name, string shader)
        {
            string path = CafeMats + name + ".mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            var sh = Shader.Find(shader); if (!sh) throw new Exception("missing shader " + shader);
            if (!m) { m = new Material(sh); AssetDatabase.CreateAsset(m, path); } else m.shader = sh;
            m.name = name; m.enableInstancing = true;
            EditorUtility.SetDirty(m);
            return m;
        }
        /// <summary>A Meshy model's material: Standard with the delivered colour, normal and metallic/smoothness maps.</summary>
        static Material CafeLit(string gid)
        {
            string P = Pascal(gid);
            var m = CMat("M_" + P, "Standard");
            m.SetTexture("_MainTex", Tex(CafeModels + "T_" + P + ".png")); m.color = Color.white;
            var n = Tex(CafeModels + "T_" + P + "_N.png");
            m.SetTexture("_BumpMap", n); m.SetFloat("_BumpScale", 0.8f);
            if (n) m.EnableKeyword("_NORMALMAP"); else m.DisableKeyword("_NORMALMAP");
            var ms = Tex(CafeModels + "T_" + P + "_MS.png");
            m.SetTexture("_MetallicGlossMap", ms); m.SetFloat("_GlossMapScale", 0.85f); m.SetFloat("_SmoothnessTextureChannel", 0);
            if (ms) m.EnableKeyword("_METALLICGLOSSMAP"); else m.DisableKeyword("_METALLICGLOSSMAP");
            m.SetFloat("_Glossiness", 0.35f); m.SetFloat("_Metallic", 0f);
            m.DisableKeyword("_EMISSION"); m.SetColor("_EmissionColor", Color.black);
            return m;
        }
        static Material CafeTexLit(string name, string tex, float smooth, Color? emit = null)
        {
            var m = CMat(name, "Standard");
            var t = Tex(CafeTex + tex + ".png");
            m.SetTexture("_MainTex", t); m.color = Color.white;
            m.SetFloat("_Glossiness", smooth); m.SetFloat("_Metallic", 0f);
            m.DisableKeyword("_NORMALMAP"); m.DisableKeyword("_METALLICGLOSSMAP");
            if (emit.HasValue) { m.EnableKeyword("_EMISSION"); m.SetTexture("_EmissionMap", t); m.SetColor("_EmissionColor", emit.Value); m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None; }
            else { m.DisableKeyword("_EMISSION"); m.SetColor("_EmissionColor", Color.black); }
            return m;
        }

        static void CafeAssets()
        {
            cafeProps = (Dictionary<string, object>)SidneyJson.Parse(File.ReadAllText(CafeModels + "cafe_props.json"));
            cafeFurn = (Dictionary<string, object>)SidneyJson.Parse(File.ReadAllText(CafeModels + "cafe_furniture.json"));
            cafeMeshyMats.Clear();
            foreach (var gid in cafeProps.Keys)
            {
                var mat = CafeLit(gid); cafeMeshyMats[gid] = mat;
                RemapModel(CafeModels + gid + ".fbx", mat);
            }
            // the furniture's own materials (lamps lit day and night, the chalk boards, the menu, the paintings)
            cafeGlowMat = CMat("M_CafeGlow", "Standard");
            cafeGlowMat.color = SidUI.Hex("#FFE9C2"); cafeGlowMat.EnableKeyword("_EMISSION"); cafeGlowMat.SetColor("_EmissionColor", new Color(2.3f, 1.75f, 1.05f));
            cafeGlowMat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None; cafeGlowMat.SetFloat("_Glossiness", 0.3f);
            cafeChalk = CMat("M_CafeChalk", "Standard"); cafeChalk.color = SidUI.Hex("#2F2A26"); cafeChalk.SetFloat("_Glossiness", 0.08f);
            cafeChalk.DisableKeyword("_EMISSION"); cafeChalk.SetTexture("_MainTex", null);
            cafeMenu = CafeTexLit("M_CafeMenu", "T_CafeMenu", 0.06f, new Color(0.12f, 0.11f, 0.1f));
            cafeAFrame = CafeTexLit("M_CafeAFrame", "T_CafeAFrame", 0.06f);
            cafePaintings = Enumerable.Range(0, 3).Select(i => CafeTexLit("M_CafePainting_" + i, "T_CafePainting_" + i, 0.3f)).ToArray();
            cafeRug = CafeTexLit("M_CafeRug", "T_CafeRug", 0.02f);
            cafeMat = CafeTexLit("M_CafeMat", "T_CafeMat", 0.02f);
            cafeSign = RestNeonCafe("M_CafeSign", Tex(CafeTex + "T_CafeSign.png"), Color.white, 1.12f, 0.82f);
            cafeDay = RestNeonCafe("M_CafeWindowDay", Tex(CafeTex + "T_CafeWindowDay.png"), Color.white, 1.0f, 1f);
            cafeDusk = RestNeonCafe("M_CafeWindowDusk", Tex(CafeTex + "T_CafeWindowDusk.png"), Color.white, 0.95f, 1f);
            var halo = Tex("Assets/Sidney/Arcade/Textures/T_ArcadeGlow.png");
            cafeHalo = CMat("M_CafeHalo", "Sidney/Glow"); cafeHalo.SetTexture("_MainTex", halo); cafeHalo.SetColor("_Color", new Color(1f, 0.66f, 0.3f) * 0.5f); cafeHalo.SetFloat("_Pulse", 1);
            AssetDatabase.SaveAssets();
            foreach (var id in cafeFurn.Keys) RemapCafe(CafeModels + id + ".fbx");
        }
        static Material RestNeonCafe(string name, Texture tex, Color tint, float boost, float day)
        {
            var m = CMat(name, "Sidney/Neon");
            m.SetTexture("_MainTex", tex); m.SetColor("_Color", tint); m.SetFloat("_Boost", boost); m.SetFloat("_Day", day);
            m.SetFloat("_Scan", 0); m.SetFloat("_Pulse", 1); m.SetFloat("_Cull", 2);
            return m;
        }
        /// <summary>The furniture FBXs keep the kit's material names: the shared town materials, and the coffee shop's own.</summary>
        static void RemapCafe(string path)
        {
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            var imp = AssetImporter.GetAtPath(path) as ModelImporter; if (!imp) return;
            var own = new Dictionary<string, Material> { { "M_CafeGlow", cafeGlowMat }, { "M_CafeChalk", cafeChalk }, { "M_CafeMenu", cafeMenu }, { "M_CafeAFrame", cafeAFrame }, { "M_CafePainting", cafePaintings[0] } };
            var map = imp.GetExternalObjectMap(); bool changed = false;
            foreach (var m in AssetDatabase.LoadAllAssetsAtPath(path).OfType<Material>().Select(m => m.name).ToList())
            {
                var target = own.TryGetValue(m, out var o) ? o : AssetDatabase.LoadAssetAtPath<Material>("Assets/Sidney/Materials/" + m + ".mat");
                if (!target) continue;
                var key = new AssetImporter.SourceAssetIdentifier(typeof(Material), m);
                if (map.TryGetValue(key, out var have) && have == target) continue;
                imp.AddRemap(key, target); changed = true;
            }
            if (changed) imp.SaveAndReimport();
        }

        static float FurnF(string id, string key, float fallback)
        {
            if (cafeFurn != null && cafeFurn.TryGetValue(id, out var o) && o is Dictionary<string, object> d && d.TryGetValue(key, out var v) && v is double x) return (float)x;
            return fallback;
        }
        static List<Vector2> FurnSits(string id)
        {
            var list = new List<Vector2>();
            if (cafeFurn != null && cafeFurn.TryGetValue(id, out var o) && o is Dictionary<string, object> d && d.TryGetValue("sit", out var v) && v is List<object> l)
                foreach (var p in l.Cast<List<object>>()) list.Add(new Vector2((float)(double)p[0], (float)(double)p[1]));
            if (list.Count == 0) list.Add(Vector2.zero);
            return list;
        }

        /// <summary>One of the coffee shop's models (furniture or Meshy), a box collider from its bounds (x/z shrunk by
        /// <paramref name="shrink"/>, height capped by <paramref name="maxH"/>).</summary>
        static GameObject CModel(string id, Transform parent, Vector3 pos, Quaternion rot, float scale = 1f, bool collider = true, float shrink = 1f, float maxH = 99f)
        {
            var pf = AssetDatabase.LoadAssetAtPath<GameObject>(CafeModels + id + ".fbx");
            if (!pf) { Log.Add("coffee shop: missing model " + id); CafeLog.Add("missing model " + id); return null; }
            var go = (GameObject)PrefabUtility.InstantiatePrefab(pf); go.transform.SetParent(parent, true);
            go.transform.SetPositionAndRotation(pos, rot); go.transform.localScale = Vector3.one * scale;
            cafeMeshyMats.TryGetValue(id, out var mat);
            foreach (var r in go.GetComponentsInChildren<MeshRenderer>()) { if (mat) r.sharedMaterial = mat; r.reflectionProbeUsage = ReflectionProbeUsage.Off; }
            if (collider)
            {
                var inv = go.transform.worldToLocalMatrix; var lb = new Bounds(); bool any = false;
                foreach (var mf in go.GetComponentsInChildren<MeshFilter>())
                {
                    if (!mf.sharedMesh) continue; var m = inv * mf.transform.localToWorldMatrix; var mb = mf.sharedMesh.bounds;
                    for (int k = 0; k < 8; k++) { var c = mb.center + Vector3.Scale(mb.extents, new Vector3((k & 1) == 0 ? -1 : 1, (k & 2) == 0 ? -1 : 1, (k & 4) == 0 ? -1 : 1)); var p = m.MultiplyPoint3x4(c); if (!any) { lb = new Bounds(p, Vector3.zero); any = true; } else lb.Encapsulate(p); }
                }
                if (any)
                {
                    float top = Mathf.Min(lb.max.y, lb.min.y + maxH / Mathf.Max(0.01f, scale));
                    var bc = go.AddComponent<BoxCollider>(); bc.center = new Vector3(lb.center.x, (lb.min.y + top) / 2, lb.center.z); bc.size = new Vector3(lb.size.x * shrink, top - lb.min.y, lb.size.z * shrink);
                }
            }
            foreach (var t in go.GetComponentsInChildren<Transform>(true)) GameObjectUtility.SetStaticEditorFlags(t.gameObject, StaticEditorFlags.BatchingStatic | StaticEditorFlags.OccludeeStatic);
            return go;
        }

        static Light CLight(Transform parent, string name, Vector3 pos, Color c, float range, float intensity, bool important = false)
        {
            var g = new GameObject(name); g.transform.SetParent(parent, false); g.transform.position = pos;
            var l = g.AddComponent<Light>(); l.type = LightType.Point; l.color = c; l.range = range; l.intensity = intensity; l.shadows = LightShadows.None;
            l.renderMode = important ? LightRenderMode.ForcePixel : LightRenderMode.Auto;
            return l;
        }

        /// <summary>A seat (SidKind.CoffeeShop "seat"): the seat point on the floor, facing the way you sit, and E around it.</summary>
        static SidInteractable CSeat(Transform parent, Vector3 seatPos, Quaternion facing, string label, float top, float radius)
        {
            var sp = new GameObject("SeatPoint").transform; sp.SetParent(parent, true); sp.SetPositionAndRotation(seatPos, facing);
            var g = new GameObject(label); g.transform.SetParent(parent, true); g.transform.position = seatPos + Vector3.up * 0.55f;
            var it = g.AddComponent<SidInteractable>(); it.kind = SidKind.CoffeeShop; it.id = "seat"; it.label = label; it.verb = "Sit"; it.key = "E";
            it.radius = radius; it.seat = sp; it.seatTop = top;
            return it;
        }
        static SidInteractable CPoint(Transform parent, string id, string label, string verb, Vector3 pos, float radius)
        {
            var g = new GameObject(label + " (" + id + ")"); g.transform.SetParent(parent, true); g.transform.position = pos;
            var it = g.AddComponent<SidInteractable>(); it.kind = SidKind.CoffeeShop; it.id = id; it.label = label; it.verb = verb; it.key = "E"; it.radius = radius;
            return it;
        }
        static SidCoffeeShopZone CZone(Transform parent, string name, SidCoffeeShopZone.Kind kind, Matrix4x4 F, Vector3 centre, Vector3 size, IEnumerable<SidInteractable> points)
        {
            var g = new GameObject("Zone " + name); g.transform.SetParent(parent, false);
            g.transform.SetPositionAndRotation(F.MultiplyPoint3x4(centre), F.rotation);
            var z = g.AddComponent<SidCoffeeShopZone>(); z.kind = kind; z.size = size; z.points = points.Where(p => p).ToArray();
            return z;
        }
        static SidExtra CExtra(Transform parent, string prefabId, SidInteractable seat, bool eat)
        {
            var pf = SidneyCharacters.Prefab(prefabId); if (!pf) { CafeLog.Add("missing character " + prefabId); return null; }
            var go = (GameObject)PrefabUtility.InstantiatePrefab(pf); go.transform.SetParent(parent);
            go.transform.position = seat.seat.position - seat.seat.forward * 0.05f;
            go.transform.rotation = Quaternion.LookRotation(Vector3.ProjectOnPlane(seat.seat.forward, Vector3.up));
            var ex = go.AddComponent<SidExtra>(); ex.body = go.GetComponent<SidCharacter>(); ex.seat = seat; ex.eat = eat;
            seat.occupied = true;
            var col = go.AddComponent<CapsuleCollider>(); col.height = 1.5f; col.radius = 0.25f; col.center = new Vector3(0, 0.75f, 0);
            return ex;
        }

        // ------------------------------------------------------------------ little toy-mesh bakes (display windows)
        static void Loaf(MB mb, Vector3 at, float yaw)
        {
            var q = Quaternion.Euler(0, yaw, 0);
            mb.Sphere(at + Vector3.up * 0.055f, 0.1f, H("#C98B4B"), 10, new Vector3(1.35f, 0.62f, 0.85f));
            for (int k = -1; k <= 1; k++) mb.Box(at + q * new Vector3(k * 0.07f, 0.112f, 0), new Vector3(0.012f, 0.008f, 0.1f), H("#F1D9A8"), q * Quaternion.Euler(0, 30, 0));
        }
        static void Cupcake(MB mb, Vector3 at, string frost)
        {
            mb.Cyl(at, 0.032f, 0.045f, H("#F2C1CF"), 10, null, 0.04f);
            mb.Sphere(at + Vector3.up * 0.065f, 0.042f, H(frost), 8, new Vector3(1, 0.8f, 1));
            mb.Sphere(at + Vector3.up * 0.105f, 0.014f, H("#D8402F"), 6);
        }

        // ------------------------------------------------------------------ the street front
        static void CafeFront(Transform root, Transform b, Dictionary<string, object> meta, Transform arrive, out Transform outside, out SidCoffeeShopZone patio)
        {
            var front = new GameObject("Street front").transform; front.SetParent(root);
            var FB = Matrix4x4.TRS(b.position, b.rotation, Vector3.one);
            var fwd = b.forward; fwd.y = 0; fwd.Normalize();
            var right = Vector3.Cross(Vector3.up, fwd);
            Vector3 W(float x, float y, float z) => FB.MultiplyPoint3x4(new Vector3(x, y, z));
            float G(float x, float z) { var p = W(x, 0, z); return SidneyCozyTownGround(p.x, p.z) - b.position.y; }
            Quaternion R(float yaw) => FB.rotation * Quaternion.Euler(0, yaw, 0);
            // ---- the sign face on the frontispiece board; it glows a little after dark
            var sg = meta.L("sign").Select(v => (float)(double)v).ToArray();
            float sy = meta.F("sign_y", 0.584f);
            var face = Card(front, "Sign face", W(sg[0], sg[1], sy + 0.003f), fwd, Vector3.up, sg[2], sg[3], cafeSign);
            face.shadowCastingMode = ShadowCastingMode.Off;
            var signLight = CLight(front, "Sign light", W(0, sg[1] + 0.1f, sy + 1.6f), new Color(1f, 0.84f, 0.6f), 4.2f, 0);
            signLight.enabled = false; signLight.gameObject.AddComponent<SidneyLamp>().lightSource = signLight;
            var canopy = CLight(front, "Canopy light", W(0, 2.9f, 0.7f), new Color(1f, 0.8f, 0.55f), 4.5f, 0);
            canopy.enabled = false; canopy.gameObject.AddComponent<SidneyLamp>().lightSource = canopy;

            // ---- display windows: a shallow lit display behind the glass (WIN-2): two shelves of cakes, muffins, bread, cupcakes
            float bayDepth = meta.F("bay_depth", 0.6f);
            var bz = meta.L("bay_z").Select(v => (float)(double)v).ToArray();
            var bays = meta.L("bays").Cast<List<object>>().Select(p => new Vector2((float)(double)p[0], (float)(double)p[1])).ToList();
            var disp = new MB(); var bulbs = new MB();
            int bi = 0;
            foreach (var bay in bays)
            {
                float x0 = bay.x, x1 = bay.y, cx = (x0 + x1) / 2, ww = x1 - x0, y0 = bz[0], y1 = bz[1], zb = -bayDepth;
                Color wall = H("#C08A55"), walnut = H("#5E3A22");          // a warm honey backdrop, not a pale box behind the glass
                disp.Box(new Vector3(cx, (y0 + y1) / 2, zb + 0.02f), new Vector3(ww, y1 - y0, 0.03f), wall);
                disp.Box(new Vector3(cx, y0 + 0.3f, zb + 0.04f), new Vector3(ww, 0.6f, 0.02f), walnut);
                disp.Box(new Vector3(cx, y0 + 0.01f, zb / 2), new Vector3(ww, 0.02f, -zb), H("#7A4D2E"));
                disp.Box(new Vector3(cx, y1 - 0.01f, zb / 2), new Vector3(ww, 0.02f, -zb), H("#EADBC0"));
                foreach (var ex in new[] { x0 + 0.01f, x1 - 0.01f }) disp.Box(new Vector3(ex, (y0 + y1) / 2, zb / 2), new Vector3(0.02f, y1 - y0, -zb), wall * 0.95f);
                // a walnut step at the back and an upper shelf on brass brackets
                disp.Box(new Vector3(cx, y0 + 0.13f, zb + 0.16f), new Vector3(ww - 0.1f, 0.26f, 0.26f), walnut);
                float sh = y0 + 0.85f;
                disp.Box(new Vector3(cx, sh, zb + 0.15f), new Vector3(ww - 0.1f, 0.035f, 0.26f), H("#7A4D2E"));
                for (float x = x0 + 0.4f; x < x1 - 0.2f; x += (ww - 0.8f) / 2) disp.Box(new Vector3(x, sh - 0.08f, zb + 0.07f), new Vector3(0.02f, 0.14f, 0.1f), H("#D2A04A"));
                // the goods: the Meshy cake (left window) / cookies (right window) on the step, muffins in a row, loaves and cupcakes up top
                CModel(bi == 0 ? "cafe_cake" : "cafe_cookies", front, W(cx - ww * 0.22f, y0 + 0.02f, -0.3f), R(0), 1.6f, false);
                for (int k = 0; k < 4; k++) CModel("cafe_muffin", front, W(cx + 0.2f + k * 0.2f, y0 + 0.26f, zb + 0.16f), R(k * 40), 1.6f, false);
                CModel("cafe_cake", front, W(cx + ww * 0.3f, y0 + 0.02f, -0.3f), R(40), 1.3f, false);
                CModel("cafe_hydrangea", front, W(bi == 0 ? x0 + 0.3f : x1 - 0.3f, y0 + 0.02f, -0.28f), R(bi * 90), 1.4f, false);
                for (int k = 0; k < 3; k++) Loaf(disp, new Vector3(x0 + 0.5f + k * 0.34f, sh + 0.02f, zb + 0.15f), 10 + k * 25);
                for (int k = 0; k < 4; k++) Cupcake(disp, new Vector3(x1 - 0.35f - k * 0.2f, sh + 0.02f, zb + 0.15f), k % 2 == 0 ? "#FBEFF2" : "#F2B5C8");
                // fairy lights along the top
                for (int k = 0; k <= 9; k++)
                {
                    float u = k / 9f, x = Mathf.Lerp(x0 + 0.15f, x1 - 0.15f, u), y = y1 - 0.18f - 0.12f * 4 * u * (1 - u);
                    bulbs.Sphere(new Vector3(x, y, -0.3f), 0.022f, Color.white, 6);
                    if (k < 9) { float u2 = (k + 1) / 9f; Tube(disp, new Vector3(x, y + 0.02f, -0.3f), new Vector3(Mathf.Lerp(x0 + 0.15f, x1 - 0.15f, u2), y1 - 0.18f - 0.12f * 4 * u2 * (1 - u2) + 0.02f, -0.3f), 0.005f); }
                }
                CLight(front, "Display light", W(cx, y1 - 0.4f, -0.25f), new Color(1f, 0.8f, 0.52f), 2.8f, 1.5f);
                bi++;
            }
            Emit(disp, "Display windows", front, FB);
            Emit(bulbs, "Display fairy lights", front, FB, cafeGlowMat, false);

            // ---- on the pavement: hydrangea planters by the door, two rattan bistro sets, the chalkboard A-frame, the mat
            float planterScale = 0.8f;
            foreach (var ex in new[] { -1f, 1f })
            {
                var pz = 0.9f; var px = ex * 1.95f;
                var pl = CModel("cafe_planter", front, W(px, G(px, pz), pz), R(0), planterScale, true, 0.9f);
                if (pl) pl.name = "Planter";
                CModel("cafe_hydrangea", front, W(px, G(px, pz) + FurnF("cafe_planter", "rim", 0.56f) * planterScale - 0.3f, pz), R(ex * 30), 3.0f, false);
            }
            var outdoor = new List<SidInteractable>();
            float bistroTop = FurnF("cafe_bistro_chair", "seat_top", 0.49f), tableTop = FurnF("cafe_bistro_table", "top", 0.735f);
            foreach (var (tx, tz) in new[] { (-3.4f, 1.5f), (4.3f, 1.5f) })
            {
                var t = CModel("cafe_bistro_table", front, W(tx, G(tx, tz), tz), R(0), 1f, true, 0.7f);
                if (t) t.name = "Bistro table";
                CModel("cafe_latte", front, W(tx - 0.12f, G(tx, tz) + tableTop, tz + 0.05f), R(200), 1f, false);
                CModel("cafe_hydrangea", front, W(tx + 0.1f, G(tx, tz) + tableTop, tz - 0.06f), R(30), 0.75f, false);
                foreach (var s in new[] { -1f, 1f })
                {
                    float cx = tx + s * 0.6f;
                    var chairRot = R(s > 0 ? -90 : 90);
                    var ch = CModel("cafe_bistro_chair", front, W(cx, G(cx, tz), tz), chairRot, 1f, true, 0.7f, 0.55f);
                    if (ch) ch.name = "Bistro chair";
                    // the town's own seat kind: townsfolk who come for a coffee (SidNPC "cafe") sit here too
                    var seat = Seat(front, front.InverseTransformPoint(W(cx, G(cx, tz), tz)), (FB.rotation * Quaternion.Euler(0, s > 0 ? -90 : 90, 0)).eulerAngles.y - front.eulerAngles.y, "Bistro chair", bistroTop);
                    outdoor.Add(seat);
                }
            }
            var af = CModel("cafe_aframe", front, W(-2.55f, G(-2.55f, 1.55f), 1.55f), R(18), 1f, true, 0.9f);       // on your right as you face the door (the concept's)
            if (af) af.name = "Chalkboard A-frame";
            Card(front, "Doormat", W(0, G(0, 0.95f) + 0.012f, 0.95f), Vector3.up, -fwd, 1.5f, 0.75f, cafeMat).shadowCastingMode = ShadowCastingMode.Off;
            patio = CZone(front, "pavement seats", SidCoffeeShopZone.Kind.Patio, FB, new Vector3(0, 0, 1.5f), new Vector3(11.5f, 3f, 2.4f), outdoor);

            // ---- the door, the badge
            var door = b.TransformPoint(new Vector3(0, 0, 0.07f)); door.y = SidneyCozyTownGround(door.x, door.z);
            outside = Spot(front, "Outside " + CafeRootName, door + fwd * 1.8f + Vector3.up * 0.05f, Quaternion.LookRotation(fwd).eulerAngles.y);
            Door(front, door + fwd * 0.6f + Vector3.up * 1.0f, CafeRootName, "Go inside", arrive, true, 2.2f);
            Marker(front, door + Vector3.up * 2.75f + fwd * 2.4f, SidStore.Kind.Shop);
            CafeLog.Add("street front: sign, display bays " + bays.Count + ", planters 2, bistro sets 2 (" + outdoor.Count + " seats), A-frame, doormat");
        }

        // ------------------------------------------------------------------ the room
        static Room CafeRoom(Transform root, Vector3 above, float yaw, out Transform arrive, out Transform roomRoot, out Transform keeper, out Transform machine)
        {
            roomRoot = new GameObject("Room").transform; roomRoot.SetParent(root); roomRoot.gameObject.AddComponent<SidRoom>();
            float hw = FurnF("cafe_room", "hw", 5.9f), hd = FurnF("cafe_room", "hd", 4.9f), h = FurnF("cafe_room", "h", 3.9f);
            var r = new Room { frame = Matrix4x4.TRS(new Vector3(above.x, CafeRoomY, above.z), Quaternion.Euler(0, yaw, 0), Vector3.one), hw = hw, hd = hd, height = h, doorX = 0 };
            roomRoot.position = r.frame.GetColumn(3); roomRoot.rotation = r.frame.rotation;
            var shell = CModel("cafe_room", roomRoot, roomRoot.position, roomRoot.rotation, 1f, false);
            if (shell) { shell.name = "Coffee shop shell"; foreach (var mr in shell.GetComponentsInChildren<MeshRenderer>()) mr.shadowCastingMode = ShadowCastingMode.TwoSided; }
            var F = r.frame; float t = 0.14f;
            Wall(roomRoot, F, new Vector3(0, -0.06f, 0), new Vector3(hw * 2 + t * 2, 0.12f, hd * 2 + t * 2), "Floor");
            Wall(roomRoot, F, new Vector3(0, h + 0.06f, 0), new Vector3(hw * 2 + t * 2, 0.12f, hd * 2 + t * 2), "Ceiling");
            foreach (var sx in new[] { -1f, 1f }) Wall(roomRoot, F, new Vector3(sx * (hw + t / 2), h / 2, 0), new Vector3(t, h, hd * 2));
            foreach (var sz in new[] { -1f, 1f }) Wall(roomRoot, F, new Vector3(0, h / 2, sz * (hd + t / 2)), new Vector3(hw * 2 + t * 2, h, t));
            arrive = Spot(roomRoot, "Arrive", r.L(0, 0.05f, hd - 1.6f), r.Yaw(180));
            FurnishCafe(roomRoot, r, out keeper, out machine);
            return r;
        }

        static void FurnishCafe(Transform parent, Room r, out Transform keeper, out Transform machine)
        {
            float hw = r.hw, hd = r.hd, h = r.height;
            var F = r.frame; var rot = F.rotation;
            // the plan below is written with the lounge at -x; the approved floor plan has it on your left as you come
            // in (+x, the door is at +z), so every position and direction is mirrored across the room's middle
            const float M = -1f;
            Vector3 Wd(float x, float y, float z) => F.MultiplyPoint3x4(new Vector3(M * x, y, z));
            Vector3 Dir(Vector3 local) => rot * new Vector3(M * local.x, local.y, local.z);
            Quaternion Face(Vector3 localDir) => rot * Quaternion.LookRotation(new Vector3(M * localDir.x, localDir.y, localDir.z));
            var halos = new MB();
            float chairTop = FurnF("cafe_chair", "seat_top", 0.5f), armTop = FurnF("cafe_armchair", "seat_top", 0.47f), sofaTop = FurnF("cafe_sofa", "seat_top", 0.48f);
            float tableTop = FurnF("cafe_table_round", "top", 0.745f), sqTop = FurnF("cafe_table_square", "top", 0.745f), counterTop = FurnF("cafe_counter", "top", 1.05f);
            var tableSeats = new List<SidInteractable>(); var loungeSeats = new List<SidInteractable>();

            // ================= the coffee counter and the pastry case along the back
            var counterC = new Vector3(-1.2f, 0, -hd + 1.25f);
            var counter = CModel("cafe_counter", parent, Wd(counterC.x, 0, counterC.z), rot, 1f, true);
            if (counter) counter.name = "Coffee counter";
            var esp = CModel("cafe_espresso", parent, Wd(counterC.x - 0.95f, counterTop, counterC.z - 0.08f), rot, 1f, false);
            machine = esp ? esp.transform : null;
            if (esp) esp.name = "Espresso machine";
            // on the counter (the model's own things: cup stacks by the machine, syrups, the tip jar, the bell, the register):
            // the strawberry cake in the middle, a vase of hydrangeas, two lattes waiting by the register
            CModel("cafe_cake", parent, Wd(counterC.x, counterTop, counterC.z + 0.02f), Face(Vector3.forward), 1f, false);
            CModel("cafe_hydrangea", parent, Wd(counterC.x + 0.55f, counterTop, counterC.z + 0.1f), Face(new Vector3(0.3f, 0, 1)), 0.9f, false);
            CModel("cafe_latte", parent, Wd(counterC.x + 1.15f, counterTop, counterC.z + 0.28f), Face(new Vector3(-1, 0, 0.4f)), 1f, false);
            CModel("cafe_latte", parent, Wd(counterC.x + 0.82f, counterTop, counterC.z + 0.3f), Face(new Vector3(-0.6f, 0, 1)), 1f, false);
            var caseC = new Vector3(2.35f, 0, -hd + 1.25f);
            var pcase = CModel("cafe_pastry_case", parent, Wd(caseC.x, 0, caseC.z), rot, 1f, true);
            if (pcase) pcase.name = "Pastry case";
            float shelfY = FurnF("cafe_pastry_case", "top", 1.42f);
            // muffins on the glass shelf (right half), a plate of muffins and the cookie stand under its cloche on top
            for (int k = 0; k < 6; k++) CModel("cafe_muffin", parent, Wd(caseC.x + 0.12f + k * 0.18f, 1.178f, caseC.z - 0.12f + (k % 2) * 0.06f), Face(new Vector3(Mathf.Sin(k), 0, 1)), 1f, false);
            var top = shelfY + 0.04f;
            CModel("cafe_cookies", parent, Wd(caseC.x + 0.85f, top, caseC.z - 0.12f), rot, 1f, false);
            CModel("cafe_cloche", parent, Wd(caseC.x + 0.85f, top + 0.118f, caseC.z - 0.12f), rot, 1f, false);
            CModel("cafe_cake", parent, Wd(caseC.x - 0.65f, top, caseC.z - 0.12f), Face(new Vector3(0.3f, 0, 1)), 1f, false);
            for (int k = 0; k < 3; k++) CModel("cafe_muffin", parent, Wd(caseC.x + 0.05f + k * 0.11f, top, caseC.z - 0.14f + (k == 1 ? 0.07f : 0)), Face(Vector3.forward), 1f, false);
            CLight(parent, "Pastry case light", Wd(caseC.x, 1.35f, caseC.z + 0.05f), new Color(1f, 0.85f, 0.62f), 1.8f, 0.8f);
            // the barista's spot (Rosa) behind the register, the order point in front of it
            keeper = Spot(parent, "Keeper", Wd(counterC.x + 1.4f, 0.02f, -hd + 0.45f), r.Yaw(0));
            var orderGo = new GameObject("Counter " + CafeRootName); orderGo.transform.SetParent(parent, false); orderGo.transform.position = Wd(counterC.x + 1.5f, 1.0f, counterC.z + 0.75f);
            var existing = Object.FindObjectsByType<SidInteractable>(FindObjectsInactive.Include, FindObjectsSortMode.None).FirstOrDefault(i => i.kind == SidKind.Shop && i.id == SidCoffeeShop.StoreId);
            SidInteractable order;
            if (existing) { Object.DestroyImmediate(orderGo); order = existing; order.transform.SetParent(parent, true); order.transform.position = Wd(counterC.x + 1.5f, 1.0f, counterC.z + 0.75f); order.gameObject.name = "Counter " + CafeRootName; }
            else order = orderGo.AddComponent<SidInteractable>();
            order.kind = SidKind.Shop; order.id = SidCoffeeShop.StoreId; order.label = CafeRootName; order.verb = "Order"; order.radius = 1.5f;
            var pastry = CPoint(parent, "pastry", "Pastry case", "Look", Wd(caseC.x + 0.2f, 1.0f, caseC.z + 0.75f), 1.3f);
            var menuPt = CPoint(parent, "menu", "Menu board", "Read", Wd(counterC.x - 1.0f, 1.2f, counterC.z + 0.75f), 1.2f);
            // the menu board over the counter, a wall shelf over the pastry case, pendants
            CModel("cafe_menu_board", parent, Wd(counterC.x, 2.42f, -hd + 0.02f), rot, 1f, false);
            CModel("cafe_wall_shelf", parent, Wd(caseC.x, 2.25f, -hd + 0.02f), rot, 1f, false);
            CModel("cafe_plant_small", parent, Wd(caseC.x + 0.55f, 2.27f, -hd + 0.15f), rot, 0.9f, false);
            var pendants = new[] { new Vector3(counterC.x - 1.1f, 0, counterC.z + 0.1f), new Vector3(counterC.x + 0.9f, 0, counterC.z + 0.1f), new Vector3(caseC.x, 0, caseC.z + 0.25f),
                                   new Vector3(-4.0f, 0, -0.4f), new Vector3(-1.3f, 0, 0.45f), new Vector3(1.1f, 0, 0.45f) };
            float drop = FurnF("cafe_pendant", "drop", 1.06f);
            foreach (var p in pendants)
            {
                var pd = CModel("cafe_pendant", parent, Wd(p.x, h, p.z), rot, 1f, false);
                if (pd) pd.name = "Pendant";
                CLight(parent, "Pendant light", Wd(p.x, h - drop - 0.12f, p.z), new Color(1f, 0.79f, 0.52f), 4.6f, 1.05f);
            }

            // ================= the lounge: the caramel sofa along the wall, two cream armchairs, a coffee table on a rug
            var sofaC = new Vector3(-hw + 0.5f, 0, -0.4f);
            var sofaRot = Face(Vector3.right);
            var sofa = CModel("cafe_sofa", parent, Wd(sofaC.x, 0, sofaC.z), sofaRot, 1f, true, 0.95f, 0.6f);
            if (sofa) sofa.name = "Sofa";
            foreach (var sp in FurnSits("cafe_sofa"))
                loungeSeats.Add(CSeat(parent, Wd(sofaC.x, 0, sofaC.z) + sofaRot * new Vector3(sp.x, 0, sp.y), sofaRot, "Sofa", sofaTop, 0.9f));
            var ct = new Vector3(-4.0f, 0, -0.4f);
            CModel("cafe_coffee_table", parent, Wd(ct.x, 0, ct.z), rot, 1f, true, 0.8f);
            CModel("cafe_hydrangea", parent, Wd(ct.x + 0.08f, FurnF("cafe_coffee_table", "top", 0.45f), ct.z), Face(Vector3.forward), 1f, false);
            CModel("cafe_latte", parent, Wd(ct.x - 0.2f, FurnF("cafe_coffee_table", "top", 0.45f), ct.z + 0.18f), Face(Vector3.left), 1f, false);
            Card(parent, "Lounge rug", Wd(-4.35f, 0.006f, -0.4f), Dir(Vector3.up), Dir(Vector3.forward), 2.4f, 3.0f, cafeRug).shadowCastingMode = ShadowCastingMode.Off;
            foreach (var (z, dirz) in new[] { (-1.6f, 1f), (0.8f, -1f) })
            {
                var q = Face(new Vector3(0, 0, dirz));
                var ac = CModel("cafe_armchair", parent, Wd(-3.85f, 0, z), q, 1f, true, 0.85f, 0.6f);
                if (ac) ac.name = "Armchair";
                foreach (var sp in FurnSits("cafe_armchair")) loungeSeats.Add(CSeat(parent, Wd(-3.85f, 0, z) + q * new Vector3(sp.x, 0, sp.y), q, "Armchair", armTop, 0.9f));
            }

            // ================= the round tables in the middle (tub armchairs facing each other)
            var rounds = new[] { new Vector3(-1.3f, 0, 0.45f), new Vector3(1.1f, 0, 0.45f) };
            foreach (var tc in rounds)
            {
                CModel("cafe_table_round", parent, Wd(tc.x, 0, tc.z), rot, 1f, true, 0.8f);
                CModel("cafe_hydrangea", parent, Wd(tc.x, tableTop, tc.z), Face(Vector3.forward), 1f, false);
                CModel("cafe_latte", parent, Wd(tc.x + 0.16f, tableTop, tc.z - 0.2f), Face(Vector3.right), 1f, false);
                foreach (var dz in new[] { -1f, 1f })
                {
                    var q = Face(new Vector3(0, 0, -dz));
                    var at = Wd(tc.x, 0, tc.z + dz * 0.78f);
                    var ac = CModel("cafe_armchair", parent, at, q, 1f, true, 0.85f, 0.6f);
                    if (ac) ac.name = "Armchair";
                    tableSeats.Add(CSeat(parent, at + q * new Vector3(0, 0, FurnSits("cafe_armchair")[0].y), q, "Armchair", armTop, 0.9f));
                }
            }

            // ================= square tables on the right and window tables at the front (bentwood chairs left and right)
            var squares = new[] { new Vector3(hw - 1.55f, 0, -1.0f), new Vector3(hw - 1.55f, 0, 1.45f) };
            var windows = new[] { new Vector3(-3.7f, 0, hd - 1.45f), new Vector3(3.7f, 0, hd - 1.45f) };
            foreach (var tc in squares.Concat(windows))
            {
                bool sq = squares.Contains(tc);
                CModel(sq ? "cafe_table_square" : "cafe_table_round", parent, Wd(tc.x, 0, tc.z), rot, sq ? 1f : 0.85f, true, 0.85f);
                float tt = sq ? sqTop : tableTop;
                CModel("cafe_hydrangea", parent, Wd(tc.x, tt, tc.z), Face(Vector3.forward), 0.9f, false);
                CModel("cafe_latte", parent, Wd(tc.x - 0.2f, tt, tc.z + 0.12f), Face(Vector3.back), 1f, false);
                foreach (var dx in new[] { -1f, 1f })
                {
                    var q = Face(new Vector3(-dx, 0, 0));
                    var at = Wd(tc.x + dx * 0.62f, 0, tc.z);
                    var ch = CModel("cafe_chair", parent, at, q, 1f, true, 0.75f, 0.55f);
                    if (ch) ch.name = "Bentwood chair";
                    tableSeats.Add(CSeat(parent, at + q * new Vector3(0, 0, FurnSits("cafe_chair")[0].y), q, "Chair", chairTop, 0.85f));
                }
            }

            // ================= walls: paintings, sconces, plants in the corners; the street through the windows; the mat
            int pi = 0;
            void Painting(Vector3 at, Vector3 n)
            {
                var fr = CModel("cafe_frame", parent, Wd(at.x, at.y, at.z), Face(n), 1f, false);
                if (!fr) return;
                fr.name = "Painting";
                var mr = fr.GetComponentInChildren<MeshRenderer>();
                if (mr) { var mats = mr.sharedMaterials; for (int k = 0; k < mats.Length; k++) if (mats[k] && mats[k].name.StartsWith("M_CafePainting")) mats[k] = cafePaintings[pi % cafePaintings.Length]; mr.sharedMaterials = mats; }
                pi++;
            }
            void Sconce(Vector3 at, Vector3 n)
            {
                CModel("cafe_sconce", parent, Wd(at.x, at.y, at.z), Face(n), 1f, false);
                Card(parent, "Sconce glow", Wd(at.x, at.y + 0.17f, at.z) + Dir(n) * 0.015f, Dir(n), Dir(Vector3.up), 1.0f, 1.0f, cafeHalo);
            }
            foreach (var z in new[] { -3.25f, 0f, 3.25f }) { Painting(new Vector3(-hw, 2.05f, z), Vector3.right); Painting(new Vector3(hw, 2.05f, z), Vector3.left); }
            foreach (var z in new[] { -1.6f, 1.6f }) { Sconce(new Vector3(-hw + 0.1f, 2.15f, z), Vector3.right); Sconce(new Vector3(hw - 0.1f, 2.15f, z), Vector3.left); }
            Painting(new Vector3(-4.45f, 2.05f, -hd), Vector3.forward); Painting(new Vector3(5.0f, 2.05f, -hd), Vector3.forward);
            foreach (var x in new[] { -3.7f, 4.2f }) Sconce(new Vector3(x, 2.35f, -hd), Vector3.forward);
            foreach (var (x, z) in new[] { (-hw + 0.5f, -hd + 0.5f), (hw - 0.5f, -hd + 0.5f), (-hw + 0.5f, hd - 0.5f), (hw - 0.5f, hd - 0.5f) })
                CModel("cafe_plant_tall", parent, Wd(x, 0, z), Face(new Vector3(-x, 0, -z)), 1f, true, 0.45f);
            var bays = cafeFurn.TryGetValue("cafe_room", out var ro) && ((Dictionary<string, object>)ro).TryGetValue("bays", out var bo) ? ((List<object>)bo).Cast<List<object>>().Select(p => new Vector2((float)(double)p[0], (float)(double)p[1])).ToList() : new List<Vector2> { new Vector2(-5.6f, -1.85f), new Vector2(1.85f, 5.6f) };
            var wz = cafeFurn.TryGetValue("cafe_room", out var ro2) && ((Dictionary<string, object>)ro2).TryGetValue("wz", out var wo) ? ((List<object>)wo).Select(v => (float)(double)v).ToArray() : new[] { 0.62f, 3.0f };
            foreach (var bay in bays)
            {
                float cx = (bay.x + bay.y) / 2;
                Card(parent, "Window view", Wd(cx, (wz[0] + wz[1]) / 2, hd + 0.04f), Dir(Vector3.back), Dir(Vector3.up), bay.y - bay.x, wz[1] - wz[0], cafeDay);
                CModel("cafe_plant_small", parent, Wd(bay.x + 0.35f, wz[0] + 0.0f, hd - 0.15f), rot, 0.8f, false);
                CLight(parent, "Window daylight", Wd(cx, 2.0f, hd - 0.9f), new Color(0.95f, 0.96f, 1f), 4.2f, 0.45f);
            }
            Card(parent, "Doormat", Wd(0, 0.008f, hd - 0.75f), Dir(Vector3.up), Dir(Vector3.back), 1.5f, 0.75f, cafeMat).shadowCastingMode = ShadowCastingMode.Off;
            CLight(parent, "Fill light", Wd(-2.6f, h - 0.5f, 0.6f), new Color(1f, 0.87f, 0.7f), 9f, 0.45f);
            CLight(parent, "Fill light", Wd(2.8f, h - 0.5f, 0.6f), new Color(1f, 0.87f, 0.7f), 9f, 0.45f);
            Emit(halos, "Halos", parent, F, cafeHalo, false);

            // ================= townsfolk with a coffee: on the sofa, at a window table, at a square table
            if (loungeSeats.Count > 0) CExtra(parent, "folk_6", loungeSeats[0], true);
            var win = tableSeats.Where(s => s.label == "Chair").ToList();
            if (win.Count > 5) { CExtra(parent, "folk_12", win[4], true); CExtra(parent, "folk_15", win[1], false); }

            // ================= zones for the gameplay to come
            CZone(parent, "counter", SidCoffeeShopZone.Kind.Counter, F, new Vector3(counterC.x, 0, counterC.z), new Vector3(4.4f, 3f, 2.8f), new[] { order, menuPt });
            CZone(parent, "pastry case", SidCoffeeShopZone.Kind.PastryCase, F, new Vector3(caseC.x, 0, caseC.z), new Vector3(3.2f, 3f, 2.8f), new[] { pastry });
            CZone(parent, "tables", SidCoffeeShopZone.Kind.Tables, F, new Vector3(1.2f, 0, 0.9f), new Vector3(8.6f, 3f, 6.6f), tableSeats);
            CZone(parent, "lounge", SidCoffeeShopZone.Kind.Lounge, F, new Vector3(-4.4f, 0, -0.4f), new Vector3(3.0f, 3f, 3.6f), loungeSeats);
            CZone(parent, "entrance", SidCoffeeShopZone.Kind.Entrance, F, new Vector3(0, 0, hd - 1.0f), new Vector3(2.6f, 3f, 2.0f), Enumerable.Empty<SidInteractable>());
            CafeLog.Add("room: seats " + (tableSeats.Count + loungeSeats.Count) + " (tables " + tableSeats.Count + ", lounge " + loungeSeats.Count + "), pendants " + pendants.Length
                + ", lights " + parent.GetComponentsInChildren<Light>(true).Length);
        }
    }
}
