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
    /// <summary>The Sidney Harbour Department Store at the west end of Beacon Avenue's south side, on the three lots the town-plan
    /// proposal cleared (cozy_shoprow_4, cozy_shoprow_2, cozy_shop_3 at x -249 / -259.8 / -269.8, front line z -12.5; see
    /// Reports/Sidney/DepartmentStore/README.md).  One producer for the whole venue (TOWN_RULES §4), built the way the Library, the
    /// Bank and the Stitchery are:
    /// · the building: the shop POI "dept" hands the three lots to the venue ("venue": cozy_dept_0, "front": the facade line); the
    ///   three old layout boxes are gone from the data, so no storybook kit is put there any more, and SidneyRebuild cuts the old
    ///   buildings out of the merged chunk meshes (venue lots; CutVenueLots on the saved scene).  This removes what the saved scene
    ///   still holds (the three kits, their shell colliders, the old a-board) and builds the two-storey store itself
    ///   (SidneyDeptStoreFront.cs): six display windows under awnings in the sections' colours, a recessed glass entrance under a
    ///   terracotta canopy and the store's cloud sign;
    /// · the room below the town (SidneyDeptStoreRoom.cs), 30 x 22 m, laid out after the five approved section images: gardening
    ///   along the left wall, cleaning and appliances along the back, furniture along the right wall, grocery in the middle;
    /// · the models: the design team's Meshy deliveries (make_dept_props.py) and the fixtures drawn for the rest
    ///   (make_dept_furniture.py), in Assets/Sidney/DepartmentStore;
    /// · one shop point per section (SidKind.DepartmentStore, id = the section) under its cloud sign, and the zones.
    /// Runs inside SidneyPolish.Run on every town build and, for the saved scene, from InstallDeptStore (idempotent).</summary>
    public static partial class SidneyPolish
    {
        const string DpRootName = SidDepartmentStore.VenueName;
        const string DpKit = "cozy_dept_0";
        const string DpGen = "Assets/Sidney/Town/Generated/DepartmentStore";
        const string DpDir = "Assets/Sidney/DepartmentStore/";
        const string DpModels = DpDir + "Models/", DpTex = DpDir + "Textures/", DpMats = DpDir + "Materials/", DpRes = "Assets/Sidney/Resources/DepartmentStore/";
        const float DpRoomY = -140f;                        // below the stitchery (-128), the bank (-116), the library (-104), the café (-92)...
        static readonly List<string> DpLog = new List<string>();
        static Dictionary<string, object> dpProps, dpFurn;
        static readonly Dictionary<string, Material> dpMeshyMats = new Dictionary<string, Material>();
        static readonly Dictionary<string, Material> dpSigns = new Dictionary<string, Material>();
        static Material dpGlow, dpGardenDay, dpGardenDusk, dpWindow, dpHalo;
        static Material[] dpPaintings;
        static readonly Dictionary<string, Material> dpRugs = new Dictionary<string, Material>();
        static readonly string[] DpSections = { SidDeptCatalog.Furniture, SidDeptCatalog.Appliances, SidDeptCatalog.Cleaning, SidDeptCatalog.Gardening, SidDeptCatalog.Grocery };

        // ------------------------------------------------------------------ entry points
        [MenuItem("Sidney Harbor/Install Department Store (saved scene)")]
        public static void InstallDeptStore()
        {
            DpLog.Clear();
            Directory.CreateDirectory("Reports/Sidney/DepartmentStore");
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
                SidneyRebuild.Log.Clear();
                int cut = SidneyRebuild.CutVenueLots(town.transform);
                DpLog.Add("old buildings: " + cut + " triangles cut from the chunk meshes (all venue lots; 0 once they are empty)");
                DpLog.AddRange(SidneyRebuild.Log);
                DpClearOld(town.transform);
                Physics.SyncTransforms();
                DeptStore(portals);
                EditorSceneManager.MarkSceneDirty(scene); EditorSceneManager.SaveScene(scene); AssetDatabase.SaveAssets();
                DpLog.Add("OK");
            }
            catch (Exception e) { DpLog.Add("EXCEPTION " + e); Debug.LogException(e); }
            File.WriteAllLines("Reports/Sidney/DepartmentStore/install.txt", DpLog);
            foreach (var l in DpLog) Debug.Log("SIDNEY_DEPT " + l);
            if (Application.isBatchMode) EditorApplication.Exit(DpLog.LastOrDefault() == "OK" ? 0 : 1);
        }

        /// <summary>The store's venue only, in the saved scene (its room, its street front, the sections' points and its fixed
        /// view), without the whole-lot steps of InstallDeptStore (cutting the old buildings out of the chunk meshes, clearing
        /// the lots, putting the building up again): for changes inside the store, such as the static POV of SH-040.  The
        /// building, its lot and its footprint stay exactly as they are.</summary>
        [MenuItem("Sidney Harbor/Rebuild Department Store venue only (saved scene)")]
        public static void InstallDeptStoreVenue()
        {
            DpLog.Clear();
            Directory.CreateDirectory("Reports/Sidney/DepartmentStore");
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
                var before = portals.Cast<Transform>().FirstOrDefault(t => t.name == DpRootName);
                var beforeStore = before ? before.GetComponent<SidStore>() : null;
                DpLog.Add("venue before: " + (before ? "room " + (beforeStore && beforeStore.room ? beforeStore.room.transform.position.ToString("F2") : "none")
                    + ", street door " + (beforeStore && beforeStore.outside ? beforeStore.outside.position.ToString("F2") : "none") : "none"));
                Physics.SyncTransforms();
                dpKeepBuilding = true;
                try { DeptStore(portals); } finally { dpKeepBuilding = false; }
                Physics.SyncTransforms();
                var after = portals.Cast<Transform>().FirstOrDefault(t => t.name == DpRootName);
                var afterStore = after ? after.GetComponent<SidStore>() : null;
                if (!afterStore || !afterStore.room || !afterStore.room.GetComponent<SidLocationView>() || !afterStore.room.GetComponent<SidLocationView>().exit)
                    throw new Exception("the rebuilt store has no fixed view with a way out");
                if (beforeStore && beforeStore.room && afterStore.room && Vector3.Distance(beforeStore.room.transform.position, afterStore.room.transform.position) > 0.01f)
                    throw new Exception("the room moved: " + afterStore.room.transform.position.ToString("F2"));
                EditorSceneManager.MarkSceneDirty(scene); EditorSceneManager.SaveScene(scene); AssetDatabase.SaveAssets();
                DpLog.Add("OK");
            }
            catch (Exception e) { DpLog.Add("EXCEPTION " + e); Debug.LogException(e); }
            File.WriteAllLines("Reports/Sidney/DepartmentStore/install-venue.txt", DpLog);
            foreach (var l in DpLog) Debug.Log("SIDNEY_DEPT " + l);
            if (Application.isBatchMode) EditorApplication.Exit(DpLog.LastOrDefault() == "OK" ? 0 : 1);
        }
        static bool dpKeepBuilding;

        static Dictionary<string, object> DpPoi() => SidneyTownBuilder.Layout.L("pois").Cast<Dictionary<string, object>>()
            .FirstOrDefault(p => p.S("kind") == "shop" && p.S("id") == SidDepartmentStore.StoreId && p.Has("venue"));

        /// <summary>The saved scene only: what the three cleared lots still hold (the storybook kits cozy_shoprow_4, cozy_shoprow_2 and
        /// cozy_shop_3, the layout shell colliders of the three old buildings, the a-board on the pavement).  A rebuild never makes
        /// them: the data no longer has the three boxes or the a-board.  The tall apartment block to the west (its box ends at
        /// x -274.8, front-local x 15.8) and the street lamps stay.</summary>
        static void DpClearOld(Transform town)
        {
            var poi = DpPoi(); if (poi == null) throw new Exception("no dept shop POI with a venue in sidney_layout.json");
            var F = CafeFrontFrame(poi); var inv = F.inverse;
            bool InFootprint(Vector3 p) { var l = inv.MultiplyPoint3x4(p); return Mathf.Abs(l.x) < 15.7f && l.z < 0.4f && l.z > -18.6f; }
            bool OnFrontage(Vector3 p) { var l = inv.MultiplyPoint3x4(p); return Mathf.Abs(l.x) < 15.7f && l.z >= -0.5f && l.z < 3.0f; }
            foreach (var t in town.GetComponentsInChildren<Transform>(true).Where(t => t.name.StartsWith("cozy_") && t.parent && t.parent.name.IndexOf("building", StringComparison.OrdinalIgnoreCase) >= 0).ToList())
            {
                if (!t) continue;
                var l = inv.MultiplyPoint3x4(t.position);
                if (t.name == DpKit) { Object.DestroyImmediate(t.gameObject); DpLog.Add("removed the earlier department store building"); continue; }
                if (Mathf.Abs(l.z) < 3.5f && Mathf.Abs(l.x) < 15.5f && !t.name.StartsWith("cozy_apartment"))
                { DpLog.Add("removed the storybook building " + t.name + " at " + t.position.ToString("F2")); Object.DestroyImmediate(t.gameObject); }
                else if (Mathf.Abs(l.x) < 24f && Mathf.Abs(l.z) < 6f) DpLog.Add("kept " + t.name + " at " + t.position.ToString("F2") + ", front-local " + l.ToString("F2"));
            }
            var cols = town.Find("Colliders");
            if (cols)
                foreach (var t in cols.Cast<Transform>().Where(t => t.name.StartsWith("Collider") && InFootprint(t.position)).ToList())
                {
                    var bc = t.GetComponent<BoxCollider>(); var l = inv.MultiplyPoint3x4(t.position);
                    if (bc && Mathf.Abs(l.x) + bc.size.x * Mathf.Abs(t.lossyScale.x) / 2 > 16.0f) { DpLog.Add("kept collider " + t.name + " at " + t.position.ToString("F1") + " (reaches past the lot)"); continue; }
                    DpLog.Add("removed shell collider at " + t.position.ToString("F1")); Object.DestroyImmediate(t.gameObject);
                }
            foreach (var t in town.GetComponentsInChildren<Transform>(true).Where(t => t && t.name.StartsWith("a_board") && OnFrontage(t.position)).ToList())
            { DpLog.Add("removed " + t.name + " on the old shops' pavement at " + t.position.ToString("F1")); Object.DestroyImmediate(t.gameObject); }
        }

        // ------------------------------------------------------------------ the venue
        internal static void DeptStore(Transform portals)
        {
            var poi = DpPoi();
            if (poi == null) { Log.Add("department store: no dept shop POI with a venue"); DpLog.Add("no venue POI"); return; }
            foreach (var old in portals.Cast<Transform>().Where(t => t.name == DpRootName).ToList()) Object.DestroyImmediate(old.gameObject);
            var keepDir = emitDir; int keepCount = meshCount;
            // (the venue-only rebuild keeps the building on its lot as it is, and so the meshes it is made of: the room's and
            // the street front's are numbered on from them, as a whole install numbers them)
            var kept = dpKeepBuilding ? SidneyTownBuilder.Root.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == DpKit && t.parent && t.parent.name == "Cozy buildings") : null;
            if (dpKeepBuilding && !kept) throw new Exception("the store's building " + DpKit + " is not in the saved scene: run Install Department Store first");
            int firstMesh = 0;
            if (kept)
            {
                var own = new HashSet<string>(kept.GetComponentsInChildren<MeshFilter>(true).Where(m => m.sharedMesh).Select(m => AssetDatabase.GetAssetPath(m.sharedMesh)).Where(a => a.StartsWith(DpGen + "/")));
                foreach (var path in AssetDatabase.FindAssets("t:Mesh", new[] { DpGen }).Select(AssetDatabase.GUIDToAssetPath).Distinct().ToList())
                {
                    if (!own.Contains(path)) { AssetDatabase.DeleteAsset(path); continue; }
                    string file = Path.GetFileName(path); int us = file.IndexOf('_');
                    if (us > 0 && int.TryParse(file.Substring(0, us), out int n)) firstMesh = Mathf.Max(firstMesh, n + 1);
                }
                DpLog.Add("kept the venue building " + kept.name + " at " + kept.position.ToString("F2") + " and its " + own.Count + " meshes; the venue's meshes start at " + firstMesh);
            }
            else if (AssetDatabase.IsValidFolder(DpGen)) AssetDatabase.DeleteAsset(DpGen);
            Directory.CreateDirectory(DpGen); Directory.CreateDirectory(DpMats); Directory.CreateDirectory(BkMats);
            AssetDatabase.Refresh();
            emitDir = DpGen; meshCount = firstMesh;
            try
            {
                CafeAssets();               // the café's street views, door mat, sconce and halo
                BkAssets();                 // the shared venue glass and glow
                DpAssets();
                libRng = new System.Random(4242);
                var building = kept ? kept : DpBuilding(CafeFrontFrame(poi));
                var root = new GameObject(DpRootName).transform; root.SetParent(portals);
                var f = building.forward; f.y = 0; f.Normalize();
                var room = DpRoom(root, building.position - f * 9f, Quaternion.LookRotation(f).eulerAngles.y, out var arrive, out var roomRoot);
                DpFront(root, building, arrive, out var outside);
                var exit = Door(roomRoot, room.L(0, 1.0f, room.hd - 0.35f), "Back out to Beacon Avenue", "Leave", outside, false, 2.0f);
                roomRoot.GetComponent<SidLocationView>().exit = exit;
                foreach (var z in roomRoot.GetComponentsInChildren<SidDeptZone>(true).Where(z => string.IsNullOrEmpty(z.section))) z.points = new[] { exit };
                var st = root.gameObject.AddComponent<SidStore>(); st.id = SidDepartmentStore.StoreId; st.label = DpRootName; st.kind = SidStore.Kind.Shop;
                st.outside = outside; st.room = roomRoot.GetComponent<SidRoom>();
                var venue = root.gameObject.AddComponent<SidDepartmentStore>(); venue.store = st;
                var views = roomRoot.GetComponentsInChildren<Renderer>(true).Where(r => r.name == "Window view").ToArray();
                venue.streetViews = views.Where(r => r.sharedMaterial == cafeDay).ToArray();
                venue.gardenViews = views.Where(r => r.sharedMaterial == dpGardenDay).ToArray();
                venue.streetDay = cafeDay; venue.streetDusk = cafeDusk; venue.gardenDay = dpGardenDay; venue.gardenDusk = dpGardenDusk;
                var its = root.GetComponentsInChildren<SidInteractable>(true);
                Log.Add("department store: " + DpRootName + " in " + building.name + " at " + building.position.ToString("F1") + ", " + its.Count(i => i.kind == SidKind.DepartmentStore) + " shop points, room at y " + DpRoomY);
                DpLog.Add("venue " + building.name + " at " + building.position.ToString("F2") + " yaw " + building.eulerAngles.y.ToString("F0")
                    + "; shop points " + string.Join(", ", its.Where(i => i.kind == SidKind.DepartmentStore).Select(i => i.id + " (" + i.label + ")"))
                    + "; seats outside " + its.Count(i => i.kind == SidKind.Seat)
                    + "; zones " + root.GetComponentsInChildren<SidDeptZone>(true).Length
                    + "; lights " + roomRoot.GetComponentsInChildren<Light>(true).Length + "; room " + roomRoot.position.ToString("F1"));
            }
            finally { emitDir = keepDir; meshCount = keepCount; }
        }

        // ------------------------------------------------------------------ materials and models
        static Material DpMat(string name, string shader)
        {
            string path = DpMats + name + ".mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            var sh = Shader.Find(shader); if (!sh) throw new Exception("missing shader " + shader);
            if (!m) { m = new Material(sh); AssetDatabase.CreateAsset(m, path); } else m.shader = sh;
            m.name = name; m.enableInstancing = true;
            EditorUtility.SetDirty(m);
            return m;
        }
        /// <summary>A Meshy model's material: Standard with the delivered colour, normal and metallic/smoothness maps.</summary>
        static Material DpLit(string gid)
        {
            string P = Pascal(gid);
            var m = DpMat("M_" + P, "Standard");
            m.SetTexture("_MainTex", Tex(DpModels + "T_" + P + ".png")); m.color = Color.white;
            var n = Tex(DpModels + "T_" + P + "_N.png");
            if (n) { var ti = AssetImporter.GetAtPath(DpModels + "T_" + P + "_N.png") as TextureImporter; if (ti && ti.textureType != TextureImporterType.NormalMap) { ti.textureType = TextureImporterType.NormalMap; ti.SaveAndReimport(); n = Tex(DpModels + "T_" + P + "_N.png"); } }
            m.SetTexture("_BumpMap", n); m.SetFloat("_BumpScale", 0.8f);
            if (n) m.EnableKeyword("_NORMALMAP"); else m.DisableKeyword("_NORMALMAP");
            var ms = Tex(DpModels + "T_" + P + "_MS.png");
            m.SetTexture("_MetallicGlossMap", ms); m.SetFloat("_GlossMapScale", 0.8f); m.SetFloat("_SmoothnessTextureChannel", 0);
            if (ms) m.EnableKeyword("_METALLICGLOSSMAP"); else m.DisableKeyword("_METALLICGLOSSMAP");
            m.SetFloat("_Glossiness", 0.3f); m.SetFloat("_Metallic", 0f);
            m.DisableKeyword("_EMISSION"); m.SetColor("_EmissionColor", Color.black);
            return m;
        }
        static Material DpTexLit(string name, string texPath, float smooth, Color? emit = null)
        {
            var m = DpMat(name, "Standard");
            var t = Tex(texPath);
            m.SetTexture("_MainTex", t); m.color = Color.white;
            m.SetFloat("_Glossiness", smooth); m.SetFloat("_Metallic", 0f);
            m.DisableKeyword("_NORMALMAP"); m.DisableKeyword("_METALLICGLOSSMAP");
            if (emit.HasValue) { m.EnableKeyword("_EMISSION"); m.SetTexture("_EmissionMap", t); m.SetColor("_EmissionColor", emit.Value); m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None; }
            else { m.DisableKeyword("_EMISSION"); m.SetColor("_EmissionColor", Color.black); }
            return m;
        }

        /// <summary>A painted window view (the shader the café's views use: unlit, lit evenly day and night).</summary>
        static Material DpNeon(string name, Texture tex, float boost)
        {
            var m = DpMat(name, "Sidney/Neon");
            m.SetTexture("_MainTex", tex); m.SetColor("_Color", Color.white); m.SetFloat("_Boost", boost); m.SetFloat("_Day", 1f);
            m.SetFloat("_Scan", 0); m.SetFloat("_Pulse", 1); m.SetFloat("_Cull", 2);
            return m;
        }

        static void DpAssets()
        {
            dpProps = (Dictionary<string, object>)SidneyJson.Parse(File.ReadAllText(DpModels + "dept_props.json"));
            dpFurn = (Dictionary<string, object>)SidneyJson.Parse(File.ReadAllText(DpModels + "dept_furniture.json"));
            dpMeshyMats.Clear();
            foreach (var gid in dpProps.Keys)
            {
                var mat = DpLit(gid); dpMeshyMats[gid] = mat;
                RemapModel(DpModels + gid + ".fbx", mat);
            }
            dpGlow = DpMat("M_DeptGlow", "Standard");
            dpGlow.color = SidUI.Hex("#FFE9C2"); dpGlow.EnableKeyword("_EMISSION"); dpGlow.SetColor("_EmissionColor", new Color(2.3f, 1.8f, 1.15f));
            dpGlow.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None; dpGlow.SetFloat("_Glossiness", 0.3f);
            dpSigns.Clear();
            foreach (var s in DpSections.Concat(new[] { "store" }))
            {
                string P = char.ToUpperInvariant(s[0]) + s.Substring(1);
                var tp = DpRes + "T_DeptSign_" + P + ".png";
                var ti = AssetImporter.GetAtPath(tp) as TextureImporter;
                if (ti && (ti.maxTextureSize != 2048 || ti.anisoLevel != 4)) { ti.maxTextureSize = 2048; ti.anisoLevel = 4; ti.SaveAndReimport(); }
                dpSigns[s] = DpTexLit("M_DeptSign_" + P, tp, 0.25f, s == "store" ? new Color(0.85f, 0.8f, 0.74f) : new Color(0.55f, 0.52f, 0.5f));      // the street sign glows a little more (it is read at night)
            }
            dpPaintings = Enumerable.Range(0, 4).Select(i => DpTexLit("M_DeptPainting_" + i, DpTex + "T_DeptPainting_" + i + ".png", 0.3f)).ToArray();
            dpRugs.Clear();
            foreach (var r in new[] { "Cream", "Olive", "Beige", "Sand" }) dpRugs[r] = DpTexLit("M_DeptRug_" + r, DpTex + "T_DeptRug_" + r + ".png", 0.03f);
            dpGardenDay = DpNeon("M_DeptGardenDay", Tex(DpTex + "T_DeptGardenDay.png"), 1.0f);
            dpGardenDusk = DpNeon("M_DeptGardenDusk", Tex(DpTex + "T_DeptGardenDusk.png"), 0.95f);
            dpWindow = AssetDatabase.LoadAssetAtPath<Material>("Assets/Sidney/Materials/M_Window.mat");
            dpHalo = cafeHalo;
            AssetDatabase.SaveAssets();
            foreach (var id in dpFurn.Keys) DpRemap(DpModels + id + ".fbx");
        }

        /// <summary>The fixtures keep the kit's material names: the shared town materials, and the store's own (the always-lit glow,
        /// the sign faces).</summary>
        static void DpRemap(string path)
        {
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            var imp = AssetImporter.GetAtPath(path) as ModelImporter; if (!imp) return;
            var own = new Dictionary<string, Material> { { "M_DeptGlow", dpGlow } };
            foreach (var kv in dpSigns) own["M_DeptSign_" + char.ToUpperInvariant(kv.Key[0]) + kv.Key.Substring(1)] = kv.Value;
            var map = imp.GetExternalObjectMap(); bool changed = false;
            foreach (var m in AssetDatabase.LoadAllAssetsAtPath(path).OfType<Material>().Select(m => m.name).ToList())
            {
                var target = own.TryGetValue(m, out var o) ? o : AssetDatabase.LoadAssetAtPath<Material>("Assets/Sidney/Materials/" + m + ".mat");
                if (!target) { DpLog.Add("no material for " + m + " in " + path); continue; }
                var key = new AssetImporter.SourceAssetIdentifier(typeof(Material), m);
                if (map.TryGetValue(key, out var have) && have == target) continue;
                imp.AddRemap(key, target); changed = true;
            }
            if (changed) imp.SaveAndReimport();
        }

        /// <summary>A model's size from its json (x across, y depth, z height in Blender terms) as Unity (x across, y height, z depth).</summary>
        static Vector3 DpSize(string id)
        {
            Dictionary<string, object> d = null;
            if (dpProps != null && dpProps.TryGetValue(id, out var o)) d = o as Dictionary<string, object>;
            else if (dpFurn != null && dpFurn.TryGetValue(id, out var o2)) d = o2 as Dictionary<string, object>;
            if (d == null || !d.TryGetValue("size", out var sv) || !(sv is List<object> l) || l.Count < 3) return Vector3.one * 0.5f;
            return new Vector3((float)(double)l[0], (float)(double)l[2], (float)(double)l[1]);
        }
        static float DpF(string id, string key, float fallback)
        {
            if (dpFurn != null && dpFurn.TryGetValue(id, out var o) && o is Dictionary<string, object> d && d.TryGetValue(key, out var v) && v is double x) return (float)x;
            return fallback;
        }

        /// <summary>One of the store's models (Meshy or fixture), a box collider from its bounds (x/z shrunk by <paramref name="shrink"/>,
        /// height capped by <paramref name="maxH"/>).</summary>
        static GameObject DpModel(string id, Transform parent, Vector3 pos, Quaternion rot, float scale = 1f, bool collider = true, float shrink = 1f, float maxH = 99f)
        {
            var pf = AssetDatabase.LoadAssetAtPath<GameObject>(DpModels + id + ".fbx");
            if (!pf) { Log.Add("department store: missing model " + id); DpLog.Add("missing model " + id); return null; }
            var go = (GameObject)PrefabUtility.InstantiatePrefab(pf); go.transform.SetParent(parent, true);
            go.transform.SetPositionAndRotation(pos, rot); go.transform.localScale = Vector3.one * scale;
            dpMeshyMats.TryGetValue(id, out var mat);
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

        // ------------------------------------------------------------------ interaction points and zones
        static SidInteractable DpShopPoint(Transform parent, string section, Vector3 pos, float radius = 2.2f)
        {
            var s = SidDeptCatalog.Get(section);
            var g = new GameObject("Shop " + s.name + " (" + section + ")"); g.transform.SetParent(parent, true); g.transform.position = pos;
            var it = g.AddComponent<SidInteractable>(); it.kind = SidKind.DepartmentStore; it.id = section; it.label = s.name; it.verb = SidDepartmentStore.ShopVerb; it.key = "E"; it.radius = radius;
            return it;
        }
        static SidDeptZone DpZone(Transform parent, string name, string section, Matrix4x4 F, Vector3 centre, Vector3 size, IEnumerable<SidInteractable> points)
        {
            var g = new GameObject("Zone " + name); g.transform.SetParent(parent, false);
            g.transform.SetPositionAndRotation(F.MultiplyPoint3x4(centre), F.rotation);
            var z = g.AddComponent<SidDeptZone>(); z.section = section; z.size = size; z.points = points.Where(p => p).ToArray();
            return z;
        }
    }
}
