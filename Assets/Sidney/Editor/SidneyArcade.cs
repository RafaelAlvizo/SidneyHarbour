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
    /// <summary>The Harbor Arcade (Part 1: the place and its machines).  One producer for the whole venue:
    /// · its kit building (cozy_arcade_0) on Beacon Avenue, north side, between Second and Third Street (moved from
    ///   First Street in Nov 2026, Reports/Sidney/ArcadeRelocation): the arcade's shop POI in sidney_layout.json hands
    ///   that storefront lot to the venue ("venue": the kit, "front": the facade line), as Morning Tide's does.
    ///   SidneyRebuild cuts the old building out of the merged chunk meshes (venue lots; CutVenueLots on the saved scene)
    ///   and picks no storybook kit for the lot; this places the arcade's kit there;
    /// · the street front of that building: the Meshy "Harbor Arcade · Game Room" banner on the sign band, lit display
    ///   bays with real cabinets behind clear glass (WIN-2: a shallow display, no fake room), an invader doormat, the
    ///   door and its map badge;
    /// · the room below the town (a SidRoom like every shop): purple walls, neon, bunting, a prize counter with
    ///   shelves and a gumball machine, claw machines, two islands of back-to-back cabinets on rugs, wall rows, posters;
    /// · twenty cabinets with stools: E (SidKind.Arcade) seats you and opens SidArcadeMachine (the minigame menu).
    /// Runs inside SidneyPolish.Run on every town build and, for the saved scene, from InstallArcade (idempotent:
    /// the old venue is removed and rebuilt; its meshes live in their own Generated/Arcade folder).</summary>
    public static partial class SidneyPolish
    {
        const string ArcadeRootName = "Harbor Arcade";
        const string ArcadeStoreId = "arcade";
        const string ArcadeStreet = "Beacon Avenue";
        const string ArcadeModels = "Assets/Sidney/Arcade/Models/";
        const string ArcadeMats = "Assets/Sidney/Arcade/Materials/";
        const string ArcadeGen = "Assets/Sidney/Town/Generated/Arcade";
        const string ArcadeKitPrefix = "cozy_arcade_";
        const float ArcadeRoomY = -68f;                    // below every shop (-32..-53) and house (-38..-58) room
        const float CabW = 0.87f, CabD = 1.125f, StoolGap = 0.40f, SeatTop = 0.64f;
        static readonly List<string> ArcadeLog = new List<string>();
        static bool arcadeKeepBuilding;

        // ------------------------------------------------------------------ entry points
        [MenuItem("Sidney Harbor/Install Harbor Arcade (saved scene)")]
        public static void InstallArcade()
        {
            ArcadeLog.Clear();
            Directory.CreateDirectory("Reports/Sidney/Arcade");
            try
            {
                var scene = EditorSceneManager.OpenScene("Assets/Sidney/Scenes/Sidney.unity", OpenSceneMode.Single);
                var town = GameObject.Find("Sidney (town)");
                if (!town) throw new Exception("Sidney (town) not found in the saved scene");
                SidneyTownBuilder.Root = town.transform;
                SidneyTownBuilder.LoadLayout();
                SidneyCozyTown.LoadData();
                // the lot: the old building's triangles in the chunk meshes (every venue lot; 0 once they are empty), then
                // what a rebuild would no longer make (the storybook building on the lot, its shell collider, its a-board,
                // and the arcade's earlier building on First Street)
                SidneyRebuild.Log.Clear();
                int cut = SidneyRebuild.CutVenueLots(town.transform);
                ArcadeLog.Add("old building: " + cut + " triangles cut from the chunk meshes (all venue lots; 0 once they are empty)");
                ArcadeLog.AddRange(SidneyRebuild.Log);
                ArcadeClearOld(town.transform);
                // the shared polish materials the venue uses (the same assets Run makes)
                toy = SidneyCozyTown.ToyMat("M_InteriorToy", Color.white);
                glow = SidneyCozyTown.StdMat("M_InteriorGlow", SidUI.Hex("#FFF3D6"), new Color(2.4f, 1.9f, 1.2f));
                glass = SidneyCozyTown.StdMat("M_DisplayGlass", SidUI.Hex("#DDEFF4"), new Color(0.12f, 0.16f, 0.18f));
                signFont = AssetDatabase.LoadAssetAtPath<Font>("Assets/Sidney/Resources/Fonts/Nunito-ExtraBold.ttf");
                if (rng == null) rng = new System.Random(909);
                MarkerArt();
                var game = GameObject.Find("Sidney Game");
                var lived = game ? game.transform.Find("Lived-in pass/Rooms behind doors") : null;
                if (!lived) throw new Exception("Sidney Game/Lived-in pass/Rooms behind doors not found");
                Physics.SyncTransforms();
                Arcade(lived);
                Physics.SyncTransforms();
                // parked cars keep clear of the new door (CAR-2: no car within 9 m of a venue's door, FrontsVenue)
                ArcadeLog.AddRange(SidneyTownEnvironment.RefreshParkingInScene().Select(l => "parking: " + l));
                // the navmesh: the townsfolk walk round the arcade on Beacon Avenue and across its former lot
                var nav = Object.FindAnyObjectByType<SidNavMesh>();
                if (!nav) throw new Exception("no navigation loader in the saved scene");
                var hidden = SidneyHousing.PrepareNavBake();
                try { nav.data = SidneyGameBuilder.BakeNavMesh(); }
                finally { SidneyHousing.RestoreNavBake(hidden); }
                EditorUtility.SetDirty(nav);
                ArcadeLog.Add("navmesh baked again");
                EditorSceneManager.MarkSceneDirty(scene); EditorSceneManager.SaveScene(scene); AssetDatabase.SaveAssets();
                // the map is a picture of the town from above: drawn again after saving (it sets the time of day)
                SidneyGameBuilder.RenderMap(null);
                ArcadeLog.Add("map drawn again");
                ArcadeLog.Add("OK");
            }
            catch (Exception e) { ArcadeLog.Add("EXCEPTION " + e); Debug.LogException(e); }
            File.WriteAllLines("Reports/Sidney/Arcade/install.txt", ArcadeLog);
            foreach (var l in ArcadeLog) Debug.Log("SIDNEY_ARCADE " + l);
            if (Application.isBatchMode) EditorApplication.Exit(ArcadeLog.LastOrDefault() == "OK" ? 0 : 1);
        }

        /// <summary>The arcade's venue only, in the saved scene (its room, street front, cabinets and fixed view), without the
        /// whole-lot steps of InstallArcade (cutting the lot, parking, the navmesh, the map): for changes inside the
        /// venue, such as the fixed view of SH-034.  The building, its lot and its footprint stay exactly as they are.</summary>
        [MenuItem("Sidney Harbor/Rebuild Harbor Arcade venue only (saved scene)")]
        public static void InstallArcadeVenue()
        {
            ArcadeLog.Clear();
            Directory.CreateDirectory("Reports/Sidney/Arcade");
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
                var lived = game ? game.transform.Find("Lived-in pass/Rooms behind doors") : null;
                if (!lived) throw new Exception("Sidney Game/Lived-in pass/Rooms behind doors not found");
                var before = lived.Cast<Transform>().FirstOrDefault(t => t.name == ArcadeRootName);
                var kitBefore = before ? GameObject.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None).FirstOrDefault(t => t.name.StartsWith(ArcadeKitPrefix)) : null;
                ArcadeLog.Add("venue before: " + (before ? before.position.ToString("F2") : "none") + ", kit " + (kitBefore ? kitBefore.name + " at " + kitBefore.position.ToString("F2") : "none"));
                Physics.SyncTransforms();
                arcadeKeepBuilding = true;
                try { Arcade(lived); } finally { arcadeKeepBuilding = false; }
                Physics.SyncTransforms();
                EditorSceneManager.MarkSceneDirty(scene); EditorSceneManager.SaveScene(scene); AssetDatabase.SaveAssets();
                ArcadeLog.Add("OK");
            }
            catch (Exception e) { ArcadeLog.Add("EXCEPTION " + e); Debug.LogException(e); }
            File.WriteAllLines("Reports/Sidney/Arcade/install-venue.txt", ArcadeLog);
            foreach (var l in ArcadeLog) Debug.Log("SIDNEY_ARCADE " + l);
            if (Application.isBatchMode) EditorApplication.Exit(ArcadeLog.LastOrDefault() == "OK" ? 0 : 1);
        }

        static Dictionary<string, object> ArcadePoi() => SidneyTownBuilder.Layout.L("pois").Cast<Dictionary<string, object>>()
            .FirstOrDefault(p => p.S("kind") == "shop" && p.S("id") == ArcadeStoreId && p.Has("venue"));

        /// <summary>The saved scene only: what a rebuild no longer makes.  On the new lot: the storybook building that stood
        /// there (a top-level "cozy_*" object under a buildings folder whose pivot, the middle of its front wall, is on the
        /// lot's front line), its layout shell collider and any a-board on its pavement.  On First Street: the arcade's
        /// earlier kit building (the data no longer places one there; its street front and room go with the venue root,
        /// which Arcade rebuilds).  Every other venue's building is left alone.</summary>
        static void ArcadeClearOld(Transform town)
        {
            var poi = ArcadePoi(); if (poi == null) throw new Exception("no arcade shop POI with a venue in sidney_layout.json");
            var F = CafeFrontFrame(poi); var inv = F.inverse;
            var sz = poi.L("size"); float hw = (float)(double)sz[0] / 2 + 0.8f, depth = (float)(double)sz[1] + 1.2f;
            bool InFootprint(Vector3 p) { var l = inv.MultiplyPoint3x4(p); return Mathf.Abs(l.x) < hw && l.z < 0.4f && l.z > -depth; }
            bool OnFrontage(Vector3 p) { var l = inv.MultiplyPoint3x4(p); return Mathf.Abs(l.x) < hw + 0.5f && l.z >= -0.5f && l.z < 4.5f; }
            string[] venues = { ArcadeKitPrefix, "cozy_cafe", "cozy_library", "cozy_bank", "cozy_restaurant", "cozy_stitchery", "cozy_dept" };
            foreach (var t in town.GetComponentsInChildren<Transform>(true).Where(t => t.name.StartsWith("cozy_") && t.parent && t.parent.name.IndexOf("building", StringComparison.OrdinalIgnoreCase) >= 0).ToList())
            {
                if (!t) continue;
                if (t.name.StartsWith(ArcadeKitPrefix)) { ArcadeLog.Add("removed the arcade's earlier building " + t.name + " at " + t.position.ToString("F2")); Object.DestroyImmediate(t.gameObject); continue; }
                var l = inv.MultiplyPoint3x4(t.position);
                if (Mathf.Abs(l.x) < 12f && Mathf.Abs(l.z) < 8f) ArcadeLog.Add("candidate " + t.name + " (parent " + t.parent.name + ") at " + t.position.ToString("F2") + ", front-local " + l.ToString("F2"));
                if (Mathf.Abs(l.x) < 1.6f && Mathf.Abs(l.z) < 3.5f && !venues.Any(v => t.name.StartsWith(v)))
                { ArcadeLog.Add("removed the lot's old building " + t.name + " at " + t.position.ToString("F2")); Object.DestroyImmediate(t.gameObject); }
            }
            var cols = town.Find("Colliders");
            if (cols)
                foreach (var t in cols.Cast<Transform>().Where(t => t.name.StartsWith("Collider") && InFootprint(t.position)).ToList())
                { ArcadeLog.Add("removed shell collider at " + t.position.ToString("F1")); Object.DestroyImmediate(t.gameObject); }
            foreach (var t in town.GetComponentsInChildren<Transform>(true).Where(t => t && t.name.StartsWith("a_board") && OnFrontage(t.position)).ToList())
            { ArcadeLog.Add("removed " + t.name + " on the lot's pavement at " + t.position.ToString("F1")); Object.DestroyImmediate(t.gameObject); }
        }

        /// <summary>The venue kit on its lot, under Cozy buildings (so it counts as kit architecture everywhere), with the
        /// collision every kit building gets from the town build (SidneyPolish.Collision: its walls, porch and sign as a
        /// mesh, flower boxes and lantern glass left out, and a slimmer box inside the walls), shadows and static flags,
        /// and the kit repair (one-sided glass, duplicate faces removed).</summary>
        static Transform ArcadeBuilding(string kitId, Matrix4x4 F)
        {
            var town = SidneyTownBuilder.Root;
            var cozy = town.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == "Cozy buildings");
            if (!cozy) { cozy = new GameObject("Cozy buildings").transform; cozy.SetParent(town); }
            foreach (var old in cozy.Cast<Transform>().Where(t => t.name.StartsWith(ArcadeKitPrefix)).ToList()) Object.DestroyImmediate(old.gameObject);
            string path = "Assets/Sidney/Town/Cozy/" + kitId + ".fbx";
            RemapKit(path);
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (!prefab) throw new Exception("missing " + path);
            var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab); go.name = kitId;
            go.transform.SetParent(cozy, false);
            go.transform.SetPositionAndRotation(F.GetColumn(3), F.rotation); go.transform.localScale = Vector3.one;
            var meta = BuildingMeta(kitId);
            float w = meta.F("w"), d = meta.F("d"), h = meta.F("eave", 7.7f);
            foreach (var r in go.GetComponentsInChildren<MeshRenderer>()) { r.shadowCastingMode = ShadowCastingMode.On; r.reflectionProbeUsage = ReflectionProbeUsage.Off; }
            foreach (var t in go.GetComponentsInChildren<Transform>(true))
                GameObjectUtility.SetStaticEditorFlags(t.gameObject, StaticEditorFlags.BatchingStatic | StaticEditorFlags.OccludeeStatic);
            SidneyScenePolish.RepairKit(go.transform);
            foreach (var mf in go.GetComponentsInChildren<MeshFilter>(true).Where(m => m.sharedMesh && Enumerable.Range(0, m.sharedMesh.subMeshCount).Any(i => m.sharedMesh.GetIndexCount(i) >= 3)))
            {
                var mc = mf.GetComponent<MeshCollider>(); if (!mc) mc = mf.gameObject.AddComponent<MeshCollider>();
                mc.sharedMesh = SidneyMeshRepair.CollisionMesh(mf);
            }
            var box = go.AddComponent<BoxCollider>();
            box.size = new Vector3(Mathf.Max(1, w - 1.2f), h * 0.6f, Mathf.Max(1, d - 1.2f)); box.center = new Vector3(0, box.size.y / 2, -d / 2);
            ArcadeLog.Add("venue building " + kitId + " at " + go.transform.position.ToString("F2") + " yaw " + go.transform.eulerAngles.y.ToString("F0"));
            return go.transform;
        }

        /// <summary>Point a kit FBX's materials at the shared Sidney materials of the same name (as the town build's
        /// SidneyMaterials.Remap does for the whole Town folder).</summary>
        static void RemapKit(string path)
        {
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            var imp = AssetImporter.GetAtPath(path) as ModelImporter; if (!imp) return;
            bool changed = false;
            foreach (var m in AssetDatabase.LoadAllAssetsAtPath(path).OfType<Material>())
            {
                var shared = AssetDatabase.LoadAssetAtPath<Material>("Assets/Sidney/Materials/" + m.name + ".mat");
                if (shared) { imp.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), m.name), shared); changed = true; }
            }
            if (changed) imp.SaveAndReimport();
        }

        // ------------------------------------------------------------------ the venue
        internal static void Arcade(Transform parent)
        {
            var poi = ArcadePoi();
            if (poi == null) { Log.Add("arcade: no arcade shop POI with a venue in sidney_layout.json"); ArcadeLog.Add("no venue POI"); return; }
            foreach (var old in parent.Cast<Transform>().Where(t => t.name == ArcadeRootName).ToList()) Object.DestroyImmediate(old.gameObject);
            var keepDir = emitDir;
            if (AssetDatabase.IsValidFolder(ArcadeGen)) AssetDatabase.DeleteAsset(ArcadeGen);
            Directory.CreateDirectory(ArcadeGen); Directory.CreateDirectory(ArcadeMats);
            AssetDatabase.Refresh();
            emitDir = ArcadeGen;
            try
            {
                ArcadeAssets();
                // (the venue-only rebuild keeps the kit building on its lot as it is)
                var kept = arcadeKeepBuilding ? SidneyTownBuilder.Root.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == poi.S("venue") && t.parent && t.parent.name == "Cozy buildings") : null;
                if (kept) ArcadeLog.Add("kept the venue building " + kept.name + " at " + kept.position.ToString("F2"));
                var building = kept ? kept : ArcadeBuilding(poi.S("venue"), CafeFrontFrame(poi));
                var meta = BuildingMeta(building.name);
                var root = new GameObject(ArcadeRootName).transform; root.SetParent(parent);
                var f = building.forward; f.y = 0; f.Normalize();
                // the room under the building, then the street front that leads into it
                var room = ArcadeRoom(root, building.position - f * 5f, Quaternion.LookRotation(f).eulerAngles.y, out var arrive, out var roomRoot);
                Front(root, building, meta, arrive, out var outside);
                var exit = Door(roomRoot, room.L(0, 1.0f, room.hd - 0.35f), "Back out to " + ArcadeStreet, "Leave", outside, false, 1.8f);
                roomRoot.GetComponent<SidLocationView>().exit = exit;
                var st = root.gameObject.AddComponent<SidStore>(); st.id = ArcadeStoreId; st.label = ArcadeRootName; st.kind = SidStore.Kind.Shop;
                st.outside = outside; st.room = roomRoot.GetComponent<SidRoom>();
                var arcade = root.gameObject.AddComponent<SidArcade>(); arcade.store = st;
                int machines = roomRoot.GetComponentsInChildren<SidInteractable>(true).Count(i => i.kind == SidKind.Arcade);
                Log.Add("arcade: Harbor Arcade in " + building.name + " at " + building.position.ToString("F1") + ", " + machines + " machines, room at y " + ArcadeRoomY);
                ArcadeLog.Add("venue in " + building.name + " at " + building.position.ToString("F1") + "; machines " + machines + "; room " + roomRoot.position.ToString("F1"));
            }
            finally { emitDir = keepDir; }
        }

        static Dictionary<string, object> BuildingMeta(string kit)
        {
            var all = (Dictionary<string, object>)SidneyJson.Parse(AssetDatabase.LoadAssetAtPath<TextAsset>("Assets/Sidney/Resources/sidney_buildings_meta.json").text);
            return all.TryGetValue(kit, out var m) ? (Dictionary<string, object>)m : new Dictionary<string, object>();
        }

        // ------------------------------------------------------------------ materials and models
        static Material arcCabinet, arcStool, arcSignBanner, arcSignStacked, arcInvader, arcClear;
        static Material[] arcCabinetVariants, arcScreens, arcPosters;
        static Material neonPink, neonPurple, neonCyan, neonGold, neonWarm, glowPink, glowPurple, glowCyan;
        static Dictionary<string, object> arcProps;

        static Material ArcMat(string name, string shader)
        {
            string path = ArcadeMats + name + ".mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            var sh = Shader.Find(shader); if (!sh) throw new Exception("missing shader " + shader);
            if (!m) { m = new Material(sh); AssetDatabase.CreateAsset(m, path); } else m.shader = sh;
            m.name = name; m.enableInstancing = true;
            EditorUtility.SetDirty(m);
            return m;
        }
        static Texture2D Tex(string path) { AssetDatabase.ImportAsset(path); return AssetDatabase.LoadAssetAtPath<Texture2D>(path); }

        /// <summary>The Meshy models keep their painted atlas: Standard with the delivered normal map, as the Meshy
        /// town expansion does (Sidney/Lit keeps only a texture's average colour, made for the tinted tiling town
        /// textures, which turned the purple-and-gold cabinets into flat single colours).</summary>
        static Material LitMat(string name, string tex)
        {
            var m = ArcMat(name, "Standard");
            m.SetTexture("_MainTex", Tex(ArcadeModels + tex + ".png"));
            var parts = tex.Split('_');
            var n = Tex(ArcadeModels + parts[0] + "_" + parts[1] + "_N.png");
            m.SetTexture("_BumpMap", n); m.SetFloat("_BumpScale", 0.7f);
            if (n) m.EnableKeyword("_NORMALMAP"); else m.DisableKeyword("_NORMALMAP");
            m.color = Color.white; m.SetFloat("_Glossiness", 0.38f); m.SetFloat("_Metallic", 0f);
            m.DisableKeyword("_EMISSION"); m.SetColor("_EmissionColor", Color.black);
            return m;
        }
        static Material NeonMat(string name, Texture tex, Color tint, float boost, float day = 1f, float scan = 0f, bool twoSided = false)
        {
            var m = ArcMat(name, "Sidney/Neon");
            m.SetTexture("_MainTex", tex); m.SetColor("_Color", tint); m.SetFloat("_Boost", boost); m.SetFloat("_Day", day);
            m.SetFloat("_Scan", scan); m.SetFloat("_ScanRows", 160); m.SetFloat("_Pulse", 1); m.SetFloat("_Cull", twoSided ? 0 : 2);
            return m;
        }
        static Material GlowMat(string name, Color c)
        {
            var m = ArcMat(name, "Sidney/Glow");
            m.SetTexture("_MainTex", Tex("Assets/Sidney/Arcade/Textures/T_ArcadeGlow.png")); m.SetColor("_Color", c); m.SetFloat("_Pulse", 1);
            return m;
        }

        static void ArcadeAssets()
        {
            arcCabinet = LitMat("M_ArcadeCabinet", "T_ArcadeCabinet");
            arcCabinetVariants = new[] { arcCabinet }.Concat(new[] { "Red", "Teal", "Pink", "Sun" }
                .Select(v => LitMat("M_ArcadeCabinet_" + v, "T_ArcadeCabinet_" + v))).ToArray();
            arcStool = LitMat("M_ArcadeStool", "T_ArcadeStool");
            // the signs and the invader are light sources: unlit and bright, a little softer by day out on the street
            arcSignBanner = NeonMat("M_ArcadeSignBanner", Tex(ArcadeModels + "T_ArcadeSignBanner.png"), Color.white, 1.45f, 0.72f);
            arcSignStacked = NeonMat("M_ArcadeSignStacked", Tex(ArcadeModels + "T_ArcadeSignStacked.png"), Color.white, 1.5f);
            arcInvader = NeonMat("M_ArcadeNeonInvader", Tex(ArcadeModels + "T_ArcadeNeonInvader.png"), Color.white, 2.6f);
            arcClear = AssetDatabase.LoadAssetAtPath<Material>("Assets/Sidney/Materials/M_GlassClear.mat");
            arcScreens = Enumerable.Range(0, 5).Select(i => NeonMat("M_ArcadeScreen_" + i, Tex("Assets/Sidney/Arcade/Screens/T_ArcadeAttract_" + i + ".png"), Color.white, 1.7f, 1f, 0.28f, true)).ToArray();
            // posters: a single frame of each attract loop in a backlit frame (not animated, not blooming)
            arcPosters = Enumerable.Range(0, 5).Select(i =>
            {
                var m = NeonMat("M_ArcadePoster_" + i, Tex("Assets/Sidney/Arcade/Screens/T_ArcadeAttract_" + i + ".png"), Color.white, 0.95f, 1f, 0f, true);
                m.mainTextureScale = new Vector2(0.25f, 0.5f); m.mainTextureOffset = new Vector2(0.25f * (i % 4), 0.5f);
                return m;
            }).ToArray();
            neonPink = NeonMat("M_ArcadeNeonPink", null, new Color(1f, 0.28f, 0.82f), 3.2f);
            neonPurple = NeonMat("M_ArcadeNeonPurple", null, new Color(0.62f, 0.34f, 1f), 3.2f);
            neonCyan = NeonMat("M_ArcadeNeonCyan", null, new Color(0.28f, 0.88f, 1f), 3.0f);
            neonGold = NeonMat("M_ArcadeNeonGold", null, new Color(1f, 0.78f, 0.3f), 2.8f);
            neonWarm = NeonMat("M_ArcadeNeonWarm", null, new Color(1f, 0.93f, 0.8f), 2.2f);
            glowPink = GlowMat("M_ArcadeGlowPink", new Color(1f, 0.25f, 0.75f) * 0.55f);
            glowPurple = GlowMat("M_ArcadeGlowPurple", new Color(0.55f, 0.3f, 1f) * 0.5f);
            glowCyan = GlowMat("M_ArcadeGlowCyan", new Color(0.25f, 0.8f, 1f) * 0.45f);
            foreach (var (id, mat) in new[] { ("arcade_cabinet", arcCabinet), ("arcade_stool", arcStool), ("arcade_sign_banner", arcSignBanner), ("arcade_sign_stacked", arcSignStacked), ("arcade_neon_invader", arcInvader) })
                RemapModel(ArcadeModels + id + ".fbx", mat);
            arcProps = (Dictionary<string, object>)SidneyJson.Parse(File.ReadAllText(ArcadeModels + "arcade_props.json"));
            AssetDatabase.SaveAssets();
        }

        static void RemapModel(string path, Material mat)
        {
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            var imp = AssetImporter.GetAtPath(path) as ModelImporter; if (!imp) return;
            var names = AssetDatabase.LoadAllAssetsAtPath(path).OfType<Material>().Select(m => m.name).ToList();
            var map = imp.GetExternalObjectMap();
            bool changed = false;
            foreach (var n in names)
            {
                var key = new AssetImporter.SourceAssetIdentifier(typeof(Material), n);
                if (map.TryGetValue(key, out var have) && have == mat) continue;
                imp.AddRemap(key, mat); changed = true;
            }
            if (changed) imp.SaveAndReimport();
        }

        /// <summary>One of the Meshy models, collider from its own bounds (it turns with the piece).</summary>
        static GameObject Model(string id, Transform parent, Vector3 pos, Quaternion rot, Material mat = null, float scale = 1f, bool collider = true)
        {
            var pf = AssetDatabase.LoadAssetAtPath<GameObject>(ArcadeModels + id + ".fbx");
            if (!pf) { Log.Add("arcade: missing model " + id); ArcadeLog.Add("missing model " + id); return null; }
            var go = (GameObject)PrefabUtility.InstantiatePrefab(pf); go.transform.SetParent(parent, true);
            go.transform.SetPositionAndRotation(pos, rot); go.transform.localScale = Vector3.one * scale;
            foreach (var r in go.GetComponentsInChildren<MeshRenderer>()) { if (mat) r.sharedMaterial = mat; r.reflectionProbeUsage = ReflectionProbeUsage.Off; }
            if (collider)
            {
                var inv = go.transform.worldToLocalMatrix; var lb = new Bounds(); bool any = false;
                foreach (var mf in go.GetComponentsInChildren<MeshFilter>())
                {
                    if (!mf.sharedMesh) continue; var m = inv * mf.transform.localToWorldMatrix; var mb = mf.sharedMesh.bounds;
                    for (int k = 0; k < 8; k++) { var c = mb.center + Vector3.Scale(mb.extents, new Vector3((k & 1) == 0 ? -1 : 1, (k & 2) == 0 ? -1 : 1, (k & 4) == 0 ? -1 : 1)); var p = m.MultiplyPoint3x4(c); if (!any) { lb = new Bounds(p, Vector3.zero); any = true; } else lb.Encapsulate(p); }
                }
                if (any) { var bc = go.AddComponent<BoxCollider>(); bc.center = lb.center; bc.size = lb.size; }
            }
            foreach (var t in go.GetComponentsInChildren<Transform>(true)) GameObjectUtility.SetStaticEditorFlags(t.gameObject, StaticEditorFlags.BatchingStatic | StaticEditorFlags.OccludeeStatic);
            return go;
        }

        /// <summary>A flat card (Unity quad: UV 0..1) facing <paramref name="normal"/>; used for glow halos, screens, posters.</summary>
        static Renderer Card(Transform parent, string name, Vector3 pos, Vector3 normal, Vector3 up, float w, float h, Material mat)
        {
            var q = GameObject.CreatePrimitive(PrimitiveType.Quad); q.name = name;
            Object.DestroyImmediate(q.GetComponent<Collider>());
            q.transform.SetParent(parent, true);
            q.transform.SetPositionAndRotation(pos, Quaternion.LookRotation(-normal, up));
            q.transform.localScale = new Vector3(w, h, 1);
            var r = q.GetComponent<MeshRenderer>(); r.sharedMaterial = mat; r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false;
            r.reflectionProbeUsage = ReflectionProbeUsage.Off; r.lightProbeUsage = LightProbeUsage.Off;
            return r;
        }

        static void Tube(MB mb, Vector3 a, Vector3 b, float t = 0.045f)
        {
            var d = b - a; if (d.sqrMagnitude < 1e-6f) return;
            mb.Box((a + b) / 2, new Vector3(t, t, d.magnitude + t), Color.white, Quaternion.LookRotation(d));
        }

        static Light AccentLight(Transform parent, Vector3 pos, Color c, float range, float intensity)
        {
            var g = new GameObject("Arcade light"); g.transform.SetParent(parent, false); g.transform.position = pos;
            var l = g.AddComponent<Light>(); l.type = LightType.Point; l.color = c; l.range = range; l.intensity = intensity; l.shadows = LightShadows.None;
            l.renderMode = LightRenderMode.ForcePixel;
            return l;
        }

        /// <summary>The attract screen laid over a cabinet's painted one (plane measured in make_arcade_props.py).</summary>
        static Renderer Screen(GameObject cabinet, int game)
        {
            if (arcProps == null || !arcProps.TryGetValue("arcade_cabinet", out var o)) return null;
            var s = ((Dictionary<string, object>)o).TryGetValue("screen", out var so) ? so as Dictionary<string, object> : null;
            if (s == null) return null;
            var c = s.L("center"); var n = s.L("normal");
            // Blender (x, y fwd, z up) -> Unity (x, y up, z fwd)
            var lc = new Vector3((float)(double)c[0], (float)(double)c[2], (float)(double)c[1]);
            var ln = new Vector3((float)(double)n[0], (float)(double)n[2], (float)(double)n[1]).normalized;
            float w = (float)s.F("width") * 0.97f, h = (float)s.F("height") * 0.97f;
            var t = cabinet.transform;
            var normal = t.TransformDirection(ln); var up = t.TransformDirection(Vector3.ProjectOnPlane(Vector3.up, ln).normalized);
            return Card(t, "Attract screen", t.TransformPoint(lc + ln * 0.008f), normal, up, w, h, arcScreens[game % arcScreens.Length]);
        }

        /// <summary>A cabinet with its stool, attract screen and E interaction.  local: the cabinet's floor point and
        /// facing (its front) in the frame; the stool stands in front, the player sits facing the screen.</summary>
        static GameObject Cabinet(Transform parent, Matrix4x4 frame, Vector3 local, float localYaw, int index, List<Renderer> screens, bool stool = true)
        {
            var rot = frame.rotation * Quaternion.Euler(0, localYaw, 0);
            var pos = frame.MultiplyPoint3x4(local);
            var cab = Model("arcade_cabinet", parent, pos, rot, arcCabinetVariants[index % arcCabinetVariants.Length]);
            if (!cab) return null;
            cab.name = "Arcade cabinet " + (index + 1);
            var scr = Screen(cab, index); if (scr) screens.Add(scr);
            if (!stool) return cab;
            var fwd = rot * Vector3.forward;
            var stoolPos = pos + fwd * (CabD / 2 + StoolGap);
            var st = Model("arcade_stool", parent, stoolPos, rot, arcStool);
            if (st) st.name = "Arcade stool " + (index + 1);
            // the seat: on the stool, facing the cabinet; E anywhere around the stool
            var sp = new GameObject("SeatPoint").transform; sp.SetParent(parent, true); sp.SetPositionAndRotation(stoolPos, Quaternion.LookRotation(-fwd, Vector3.up));
            var g = new GameObject("Machine " + (index + 1)); g.transform.SetParent(parent, true); g.transform.position = stoolPos + Vector3.up * 0.9f;
            var it = g.AddComponent<SidInteractable>(); it.kind = SidKind.Arcade; it.id = SidArcade.MachineId; it.label = "Arcade machine"; it.verb = "Play";
            it.key = "E"; it.radius = 1.25f; it.seat = sp; it.seatTop = SeatTop;
            // the cabinet and its stool are clickable themselves (from the fixed view the prompt point is a stool's
            // width from the screen you click on); the bubble floats over the cabinet
            var cp = cab.AddComponent<SidClickProxy>(); cp.use = it; cp.anchor = true;
            if (st) { var spx = st.AddComponent<SidClickProxy>(); spx.use = it; spx.anchor = false; }
            return cab;
        }

        static readonly string[] Invader = { "00100000100", "00010001000", "00111111100", "01101110110", "11111111111", "10111111101", "10100000101", "00011011000" };
        /// <summary>A pixel invader built from little blocks, lying flat (rug, mat) or standing (end panels); frame space.</summary>
        static void PixelInvader(MB mb, Vector3 centre, float px, Color col, bool flat, float thick = 0.006f, float faceYaw = 0)
        {
            var q = Quaternion.Euler(0, faceYaw, 0);
            for (int j = 0; j < Invader.Length; j++)
                for (int i = 0; i < Invader[j].Length; i++)
                {
                    if (Invader[j][i] != '1') continue;
                    float x = (i - 5) * px, y = (3.5f - j) * px;
                    var off = flat ? new Vector3(x, 0, -y) : new Vector3(x, y, 0);
                    mb.Box(centre + q * off, flat ? new Vector3(px, thick, px) : new Vector3(px, px, thick), col, q);
                }
        }

        // ------------------------------------------------------------------ the street front
        static void Front(Transform root, Transform b, Dictionary<string, object> meta, Transform arrive, out Transform outside)
        {
            var front = new GameObject("Street front").transform; front.SetParent(root);
            var frame = Matrix4x4.TRS(b.position, b.rotation, Vector3.one);
            var screens = new List<Renderer>(); var neon = new List<Renderer>(); var lights = new List<Light>();
            float bayDepth = meta.TryGetValue("bay_depth", out var bd) ? (float)(double)bd : 1.2f;
            var bz = meta.TryGetValue("bay_z", out var bzo) ? ((List<object>)bzo).Select(v => (float)(double)v).ToArray() : new[] { 0.62f, 3.05f };
            var sz = meta.TryGetValue("sign_z", out var szo) ? ((List<object>)szo).Select(v => (float)(double)v).ToArray() : new[] { 3.05f, 4.6f };
            var bays = meta.TryGetValue("bays", out var bo) ? ((List<object>)bo).Cast<List<object>>().Select(p => new Vector2((float)(double)p[0], (float)(double)p[1])).ToList() : new List<Vector2>();
            // the banner on the sign band, a magenta halo behind it
            float signY = sz[0] + 0.36f;
            var banner = Model("arcade_sign_banner", front, frame.MultiplyPoint3x4(new Vector3(0, signY, 0.105f)), b.rotation, arcSignBanner, 1f, false);
            if (banner) neon.Add(banner.GetComponentInChildren<Renderer>());
            neon.Add(Card(front, "Sign glow", frame.MultiplyPoint3x4(new Vector3(0, signY + 0.55f, 0.1f)), b.forward, Vector3.up, 5.6f, 1.9f, glowPink));
            // display bays: a purple box behind the glass with lit machines in it
            int cabIndex = 1;
            for (int k = 0; k < bays.Count; k++)
            {
                float x0 = bays[k].x, x1 = bays[k].y, cx = (x0 + x1) / 2, ww = x1 - x0, y0 = bz[0], y1 = bz[1], zb = -bayDepth;
                var mb = new MB();
                Color wall = H("#3B2C6B"), floor = H("#B9875A");
                mb.Box(new Vector3(cx, (y0 + y1) / 2, zb + 0.02f), new Vector3(ww, y1 - y0, 0.04f), wall);
                mb.Box(new Vector3(cx, y0 + 0.012f, zb / 2), new Vector3(ww, 0.024f, -zb), floor);
                mb.Box(new Vector3(cx, y1 - 0.012f, zb / 2), new Vector3(ww, 0.024f, -zb), H("#2A2050"));
                foreach (var sx in new[] { x0 + 0.012f, x1 - 0.012f }) mb.Box(new Vector3(sx, (y0 + y1) / 2, zb / 2), new Vector3(0.024f, y1 - y0, -zb), wall * 0.9f);
                Emit(mb, "Display bay " + (k + 1), front, frame, null, false);
                var tube = new MB(); Tube(tube, new Vector3(x0 + 0.12f, y1 - 0.1f, -0.14f), new Vector3(x1 - 0.12f, y1 - 0.1f, -0.14f), 0.035f);
                var tubeGo = Emit(tube, "Display neon " + (k + 1), front, frame, k == 0 ? neonPink : neonCyan, false);
                if (tubeGo) neon.Add(tubeGo.GetComponent<Renderer>());
                neon.Add(Card(front, "Display glow", frame.MultiplyPoint3x4(new Vector3(cx, (y0 + y1) / 2 + 0.2f, zb + 0.05f)), b.forward, Vector3.up, ww * 1.1f, (y1 - y0) * 1.1f, k == 0 ? glowPurple : glowCyan));
                float cz = zb + 0.03f + CabD / 2;
                if (k == 0)
                {
                    // two cabinets with the neon invader between them
                    foreach (var x in new[] { x0 + 0.05f + CabW / 2 + 0.25f, x1 - 0.05f - CabW / 2 - 0.25f })
                        Cabinet(front, frame, new Vector3(x, y0, cz), 0, cabIndex++, screens, false);
                    var inv = Model("arcade_neon_invader", front, frame.MultiplyPoint3x4(new Vector3(cx, y0 + 1.3f, zb + 0.05f)), b.rotation, arcInvader, 0.55f, false);
                    if (inv) neon.Add(inv.GetComponentInChildren<Renderer>());
                }
                else
                {
                    var cmb = new MB(); var cglass = new MB(); var cglow = new MB();
                    ClawMachine(cmb, cglass, cglow, new Vector3(x0 + 0.12f + 0.53f, y0, zb + 0.03f + 0.48f), H("#F07AB6"), 0);
                    Emit(cmb, "Display claw machine", front, frame);
                    if (arcClear) Emit(cglass, "Display claw glass", front, frame, arcClear, false);
                    var cg = Emit(cglow, "Display claw marquee", front, frame, neonWarm, false); if (cg) neon.Add(cg.GetComponent<Renderer>());
                    Cabinet(front, frame, new Vector3(x1 - 0.05f - CabW / 2 - 0.15f, y0, cz), 0, cabIndex++, screens, false);
                }
                var l = AccentLight(front, frame.MultiplyPoint3x4(new Vector3(cx, y1 - 0.35f, zb / 2)), k == 0 ? new Color(0.85f, 0.45f, 1f) : new Color(0.5f, 0.8f, 1f), 3.6f, 1.5f);
                lights.Add(l);
            }
            // the doorway: invader doormat, the door into the room, the floating badge
            var fwd = b.forward; fwd.y = 0; fwd.Normalize();
            var door = b.TransformPoint(new Vector3(0, 0, 0.07f)); door.y = SidneyCozyTownGround(door.x, door.z);
            outside = Spot(front, "Outside Harbor Arcade", door + fwd * 1.7f + Vector3.up * 0.05f, Quaternion.LookRotation(fwd).eulerAngles.y);
            Door(front, door + fwd * 0.55f + Vector3.up * 1.0f, "Harbour Arcade", "Go inside", arrive, true, 2.2f);
            var mat = new MB();
            mat.Box(Vector3.zero, new Vector3(1.7f, 0.02f, 0.85f), H("#E05BC1"));
            mat.Box(new Vector3(0, 0.006f, 0), new Vector3(1.56f, 0.02f, 0.71f), H("#4B2E83"));
            PixelInvader(mat, new Vector3(0, 0.017f, 0), 0.045f, H("#5FE1F2"), true);
            float gy = SidneyCozyTownGround(door.x + fwd.x * 0.6f, door.z + fwd.z * 0.6f);
            Emit(mat, "Arcade doormat", front, Matrix4x4.TRS(new Vector3(door.x, gy + 0.012f, door.z) + fwd * 0.6f, Quaternion.LookRotation(fwd), Vector3.one), null, false);
            Marker(front, door + Vector3.up * 2.85f + fwd * 2.6f, SidStore.Kind.Shop);       // under the banner's "Game Room" tab
            var fx = front.gameObject.AddComponent<SidArcadeLights>();
            fx.screens = screens.Where(r => r).ToArray(); fx.screenPhase = fx.screens.Select((_, i) => i * 0.31f).ToArray();
            fx.neon = neon.Where(r => r).ToArray(); fx.lights = lights.ToArray(); fx.lightBase = lights.Select(l => l.intensity).ToArray();
            ArcadeLog.Add("street front: banner " + (banner ? "yes" : "no") + ", display bays " + bays.Count + ", screens " + fx.screens.Length);
        }

        // ------------------------------------------------------------------ claw machine (toy mesh)
        static void ClawMachine(MB body, MB glassMb, MB marquee, Vector3 at, Color col, int seed)
        {
            float w = 1.02f, d = 0.92f;
            Color light = Color.Lerp(col, Color.white, 0.35f), dark = col * 0.7f; dark.a = 1;
            body.Box(at + new Vector3(0, 0.45f, 0), new Vector3(w, 0.9f, d), col);
            body.Box(at + new Vector3(0, 0.45f, d / 2 + 0.005f), new Vector3(w - 0.12f, 0.78f, 0.01f), light);
            body.Box(at + new Vector3(0.22f, 0.32f, d / 2 + 0.02f), new Vector3(0.3f, 0.26f, 0.04f), H("#2A2238"));          // prize door
            body.Box(at + new Vector3(-0.25f, 0.55f, d / 2 + 0.02f), new Vector3(0.12f, 0.16f, 0.03f), H("#C9C3D6"));         // coin slot
            body.Box(at + new Vector3(0, 0.93f, d / 2 + 0.1f), new Vector3(w, 0.06f, 0.24f), dark);                            // control ledge
            body.Cyl(at + new Vector3(-0.2f, 0.96f, d / 2 + 0.1f), 0.012f, 0.13f, H("#2B2B33"), 6);
            body.Sphere(at + new Vector3(-0.2f, 1.1f, d / 2 + 0.1f), 0.04f, H("#E8413C"), 8);
            body.Cyl(at + new Vector3(0.15f, 0.96f, d / 2 + 0.1f), 0.05f, 0.03f, H("#F2C14E"), 10);
            foreach (var sx in new[] { -1f, 1f }) foreach (var sz in new[] { -1f, 1f })
                    body.Box(at + new Vector3(sx * (w / 2 - 0.03f), 1.38f, sz * (d / 2 - 0.03f)), new Vector3(0.06f, 0.96f, 0.06f), col);
            body.Box(at + new Vector3(0, 1.98f, 0), new Vector3(w, 0.26f, d), col);
            body.Box(at + new Vector3(0, 2.13f, 0), new Vector3(w + 0.04f, 0.04f, d + 0.04f), dark);
            marquee.Box(at + new Vector3(0, 1.98f, d / 2 + 0.006f), new Vector3(w - 0.16f, 0.14f, 0.012f), Color.white);
            // prizes: a heap of plush (bunnies, bears, chicks)
            var r = new System.Random(77 + seed);
            string[] plush = { "#FFFFFF", "#F6C1D8", "#F2D27A", "#A9D8F0", "#C9B4F2", "#F5A97F" };
            for (int i = 0; i < 9; i++)
            {
                float px = (float)(r.NextDouble() - 0.5) * (w - 0.3f), pz = (float)(r.NextDouble() - 0.5) * (d - 0.35f), py = 0.98f + (i / 4) * 0.1f;
                var c = H(plush[r.Next(plush.Length)]);
                var p = at + new Vector3(px, py, pz);
                body.Sphere(p, 0.09f, c, 8, new Vector3(1, 0.85f, 1));
                body.Sphere(p + new Vector3(0, 0.11f, 0.02f), 0.075f, c, 8);
                bool bunny = i % 3 == 0;
                foreach (var ex in new[] { -1f, 1f })
                    body.Sphere(p + new Vector3(ex * 0.045f, bunny ? 0.22f : 0.17f, 0.02f), bunny ? 0.025f : 0.03f, c, 6, bunny ? new Vector3(1, 2.4f, 1) : Vector3.one);
                body.Sphere(p + new Vector3(0, 0.1f, 0.09f), 0.012f, H("#3A2E3A"), 4);
            }
            // the claw on its gantry
            body.Box(at + new Vector3(0, 1.83f, 0), new Vector3(w - 0.12f, 0.03f, 0.04f), H("#C9C3D6"));
            body.Cyl(at + new Vector3(0.1f, 1.55f, 0), 0.008f, 0.28f, H("#C9C3D6"), 5);
            body.Cyl(at + new Vector3(0.1f, 1.5f, 0), 0.05f, 0.06f, H("#B8B2C4"), 8);
            for (int k = 0; k < 3; k++)
            {
                var q = Quaternion.Euler(0, k * 120, 0);
                body.Box(at + new Vector3(0.1f, 1.43f, 0) + q * new Vector3(0, 0, 0.045f), new Vector3(0.015f, 0.12f, 0.015f), H("#C9C3D6"), q * Quaternion.Euler(18, 0, 0));
            }
            glassMb.Box(at + new Vector3(0, 1.38f, 0), new Vector3(w - 0.08f, 0.94f, d - 0.08f), Color.white);
        }

        // ------------------------------------------------------------------ the room
        static Room ArcadeRoom(Transform root, Vector3 above, float yaw, out Transform arrive, out Transform roomRoot)
        {
            roomRoot = new GameObject("Room").transform; roomRoot.SetParent(root); roomRoot.gameObject.AddComponent<SidRoom>();
            var r = new Room { frame = Matrix4x4.TRS(new Vector3(above.x, ArcadeRoomY, above.z), Quaternion.Euler(0, yaw, 0), Vector3.one), hw = 8.6f, hd = 6.5f, height = 4.2f, doorX = 0 };
            roomRoot.position = r.frame.GetColumn(3); roomRoot.rotation = r.frame.rotation;
            Shell(roomRoot, r, "arcade", open: false, cutaway: true);
            arrive = Spot(roomRoot, "Arrive", r.L(0, 0.05f, r.hd - 3.4f), r.Yaw(180));
            FurnishArcade(roomRoot, r);
            ArcadeView(roomRoot, r);
            return r;
        }

        /// <summary>The arcade's fixed view (SH-034, SidLocationView): the room box and frame for the camera, the door wall
        /// and ceiling it takes away, the diorama frame it shows, and its name and hint (shown as you come in).  No action
        /// buttons: the cabinets are clicked themselves (a "Play" bubble over the one under the pointer), and the room
        /// fills the screen.  The way out is filled in by Arcade once the door exists.</summary>
        static void ArcadeView(Transform roomRoot, Room r)
        {
            var v = roomRoot.gameObject.AddComponent<SidLocationView>();
            v.title = ArcadeRootName; v.hint = "Click any machine to play"; v.emoji = "joystick"; v.accent = H("#7A4FD0");
            v.actions = new string[0];
            v.halfWidth = r.hw; v.halfDepth = r.hd; v.height = r.height;
            var (ec, es) = DioramaEntrance(r); v.entranceCentre = ec; v.entranceSize = es;
            v.framePoints = DioramaCorners(r);
            // (a long lens from a little lower: the room reads almost square-on and fills a wide screen edge to edge)
            v.pitch = 34; v.fov = 20;
            v.backdrop = H("#130F17");
            Renderer R(string name) { var t = roomRoot.Find(name); return t ? t.GetComponent<Renderer>() : null; }
            v.cutaway = new[] { R("Shell front wall"), R("Shell ceiling") }.Where(x => x).ToArray();
            v.frame = new[] { R("Diorama frame") }.Where(x => x).ToArray();
            ArcadeLog.Add("fixed view: cutaway " + v.cutaway.Length + " (front wall, ceiling), frame " + v.frame.Length + ", pitch " + v.pitch + ", lens " + v.fov);
            if (v.cutaway.Length != 2 || v.frame.Length != 1) throw new Exception("the arcade's cutaway shell pieces are missing");
        }

        static void FurnishArcade(Transform parent, Room r)
        {
            float hw = r.hw, hd = r.hd, h = r.height;
            var F = r.frame; var rot = F.rotation;
            Vector3 Wd(float x, float y, float z) => F.MultiplyPoint3x4(new Vector3(x, y, z));
            Vector3 Dir(Vector3 local) => rot * local;
            var screens = new List<Renderer>(); var neon = new List<Renderer>(); var lights = new List<Light>();
            var mb = new MB(); var glassMb = new MB(); var marquee = new MB();
            Color wood = H("#B97A4B"), cream = H("#F6EEDF"), purple = H("#5B3E9A"), gold = H("#E9B949");
            int cab = 0;

            // --- side walls: four cabinets each, stools in front
            foreach (var sx in new[] { -1f, 1f })
                for (int k = 0; k < 4; k++)
                {
                    float z = -2.65f + k * 0.98f;
                    Cabinet(parent, F, new Vector3(sx * (hw - CabD / 2 - 0.005f), 0, z), -sx * 90, cab++, screens);
                }
            // --- two islands of back-to-back cabinets (three a side) on purple rugs, planters at the front ends
            var rugs = new MB();
            foreach (var cx in new[] { -3.25f, 3.25f })
            {
                for (int k = 0; k < 3; k++)
                {
                    float z = -2.45f + k * 0.98f;
                    Cabinet(parent, F, new Vector3(cx + CabD / 2 + 0.01f, 0, z), 90, cab++, screens);
                    Cabinet(parent, F, new Vector3(cx - CabD / 2 - 0.01f, 0, z), -90, cab++, screens);
                }
                // end panels: purple with a gold edge; the front one carries a cream pixel invader
                foreach (var (z, front) in new[] { (-2.45f - CabW / 2 - 0.07f, false), (-0.49f + CabW / 2 + 0.07f, true) })
                {
                    mb.Box(new Vector3(cx, 0.97f, z), new Vector3(2.32f, 1.94f, 0.12f), purple);
                    mb.Box(new Vector3(cx, 1.96f, z), new Vector3(2.38f, 0.06f, 0.16f), gold);
                    foreach (var ex in new[] { -1f, 1f }) mb.Box(new Vector3(cx + ex * 1.17f, 0.97f, z), new Vector3(0.05f, 1.94f, 0.16f), gold);
                    if (front) PixelInvader(mb, new Vector3(cx, 1.3f, z + 0.065f), 0.075f, H("#F4E9D6"), false, 0.012f);
                    Wall(parent, F, new Vector3(cx, 0.97f, z), new Vector3(2.32f, 1.94f, 0.14f), "Island end");
                }
                // planter with greenery at the front end
                float pz = -0.49f + CabW / 2 + 0.13f + 0.28f;
                mb.Box(new Vector3(cx, 0.22f, pz), new Vector3(1.9f, 0.44f, 0.5f), H("#C79A63"));
                mb.Box(new Vector3(cx, 0.45f, pz), new Vector3(1.94f, 0.04f, 0.54f), H("#A97C4B"));
                Leaves(mb, new Vector3(cx, 0.47f, pz), new Vector3(0.9f, 0.32f, 0.2f), 34, (int)(cx * 10) + 50);
                Wall(parent, F, new Vector3(cx, 0.35f, pz), new Vector3(1.9f, 0.7f, 0.5f), "Planter");
                // rug under the island and its stools
                rugs.Box(new Vector3(cx, 0.006f, -1.47f), new Vector3(4.55f, 0.012f, 4.6f), gold);
                rugs.Box(new Vector3(cx, 0.009f, -1.47f), new Vector3(4.35f, 0.012f, 4.4f), purple);
                // the island's screens throw a cool glow on the players
                lights.Add(AccentLight(parent, Wd(cx, 1.7f, -1.47f), new Color(0.5f, 0.62f, 1f), 4.2f, 0.65f));
            }
            // --- entrance rug: "Harbor Arcade" with an invader each side
            rugs.Box(new Vector3(0, 0.006f, hd - 2.0f), new Vector3(4.6f, 0.012f, 1.9f), H("#E05BC1"));
            rugs.Box(new Vector3(0, 0.009f, hd - 2.0f), new Vector3(4.4f, 0.012f, 1.7f), H("#4B2E83"));
            PixelInvader(rugs, new Vector3(-1.75f, 0.016f, hd - 2.0f), 0.05f, H("#5FE1F2"), true, 0.004f, 180);
            PixelInvader(rugs, new Vector3(1.75f, 0.016f, hd - 2.0f), 0.05f, H("#F07AD0"), true, 0.004f, 180);
            Emit(rugs, "Rugs", parent, F, null, false);
            RugWords(parent, Wd(0, 0.02f, hd - 2.0f), rot);

            // --- back wall: prize counter (left), staff door (middle), claw machines and a prize shelf (right)
            // (the frame's +x is on your left as you walk in from the door)
            float cz = -hd + 1.05f;
            Counter(mb, new Vector3(5.3f, 0, cz), 3.6f, wood, cream, Quaternion.identity);
            Wall(parent, F, new Vector3(5.3f, 0.5f, cz), new Vector3(3.7f, 1.0f, 0.75f), "Counter");
            mb.Cyl(new Vector3(5.3f, 0.55f, cz + 0.305f), 0.21f, 0.035f, gold, 20, Quaternion.Euler(90, 0, 0));
            mb.Cyl(new Vector3(5.3f, 0.55f, cz + 0.34f), 0.15f, 0.012f, H("#F7D774"), 20, Quaternion.Euler(90, 0, 0));
            foreach (var x in new[] { 6.25f, 4.75f })
            {
                mb.Box(new Vector3(x, 1.03f, cz), new Vector3(0.22f, 0.04f, 0.16f), H("#2F2A3A"));
                mb.Box(new Vector3(x, 1.12f, cz - 0.02f), new Vector3(0.05f, 0.16f, 0.05f), H("#2F2A3A"));
                mb.Box(new Vector3(x, 1.32f, cz), new Vector3(0.5f, 0.32f, 0.05f), H("#2F2A3A"));
                mb.Box(new Vector3(x, 1.32f, cz + 0.028f), new Vector3(0.44f, 0.26f, 0.01f), H("#4C6C9C"));
            }
            // gumball machine at the end of the counter
            var gb = new Vector3(3.75f, 1.0f, cz);
            mb.Cyl(gb, 0.12f, 0.06f, H("#C9333A"), 14); mb.Cyl(gb + Vector3.up * 0.06f, 0.07f, 0.16f, H("#D8403F"), 14, null, 0.09f);
            mb.Box(gb + new Vector3(0, 0.12f, 0.075f), new Vector3(0.06f, 0.05f, 0.03f), H("#D9D4E2"));
            for (int k = 0; k < 22; k++)
            {
                float a = k * 2.4f, rr = 0.03f + (k % 5) * 0.022f, y = 0.27f + (k % 7) * 0.035f;
                mb.Sphere(gb + new Vector3(Mathf.Cos(a) * rr, y, Mathf.Sin(a) * rr), 0.028f, H(FruitCols[k % FruitCols.Length]), 6);
            }
            mb.Cyl(gb + Vector3.up * 0.47f, 0.07f, 0.05f, H("#C9333A"), 12);
            glassMb.Sphere(gb + Vector3.up * 0.34f, 0.15f, Color.white, 14);
            // prize shelves behind the counter: gift boxes and plush
            Shelving(mb, new Vector3(5.3f, 0, -hd + 0.22f), 3.4f, 1.95f, 0.36f, wood, Prizes, 3);
            Wall(parent, F, new Vector3(5.3f, 0.98f, -hd + 0.22f), new Vector3(3.4f, 1.95f, 0.36f), "Prize shelves");
            // the neon invader over the counter, a pink halo behind it
            var inv = Model("arcade_neon_invader", parent, Wd(5.3f, 2.25f, -hd + 0.02f), rot, arcInvader, 1f, false);
            if (inv) neon.Add(inv.GetComponentInChildren<Renderer>());
            neon.Add(Card(parent, "Invader glow", Wd(5.3f, 2.7f, -hd + 0.015f), Dir(Vector3.forward), Dir(Vector3.up), 2.4f, 1.9f, glowPink));
            // staff door with a plant either side
            mb.Box(new Vector3(0, 1.15f, -hd + 0.03f), new Vector3(1.1f, 2.3f, 0.05f), H("#2C3263"));
            mb.Box(new Vector3(0, 2.35f, -hd + 0.05f), new Vector3(1.32f, 0.1f, 0.07f), H("#F4EEF8"));
            foreach (var ex in new[] { -1f, 1f }) mb.Box(new Vector3(ex * 0.61f, 1.17f, -hd + 0.05f), new Vector3(0.1f, 2.36f, 0.07f), H("#F4EEF8"));
            mb.Sphere(new Vector3(0.38f, 1.05f, -hd + 0.09f), 0.04f, H("#D9B45A"), 8);
            mb.Box(new Vector3(0, 1.75f, -hd + 0.06f), new Vector3(0.7f, 0.18f, 0.01f), H("#F4EEF8"));
            foreach (var ex in new[] { -1f, 1f })
            {
                PottedPlant(mb, new Vector3(ex * 1.2f, 0, -hd + 0.45f), 0.9f, ex > 0 ? 3 : 4);
                Wall(parent, F, new Vector3(ex * 1.2f, 0.45f, -hd + 0.45f), new Vector3(0.5f, 0.9f, 0.5f), "Plant");
            }
            // claw machines
            string[] clawCols = { "#F07AB6", "#F5C04A", "#6C8CF0" };
            for (int k = 0; k < 3; k++)
            {
                var at = new Vector3(-2.75f - k * 1.15f, 0, -hd + 0.55f);
                ClawMachine(mb, glassMb, marquee, at, H(clawCols[k]), k + 1);
                Wall(parent, F, at + new Vector3(0, 1.07f, 0), new Vector3(1.04f, 2.14f, 0.94f), "Claw machine");
            }
            lights.Add(AccentLight(parent, Wd(-3.9f, 2.0f, -hd + 1.5f), new Color(1f, 0.7f, 0.85f), 3.5f, 0.6f));
            // prize shelf in the corner, a plant on top
            Shelving(mb, new Vector3(-7.55f, 0, -hd + 0.22f), 1.4f, 1.95f, 0.36f, wood, Prizes, 3);
            Wall(parent, F, new Vector3(-7.55f, 0.98f, -hd + 0.22f), new Vector3(1.4f, 1.95f, 0.36f), "Corner shelf");
            PottedPlant(mb, new Vector3(-7.55f, 1.97f, -hd + 0.26f), 0.45f, 11);
            // the neon gift over the claw machines
            var gift = new MB(); float gx = -3.9f, gy = 3.05f, gzz = -hd + 0.04f;
            Tube(gift, new Vector3(gx - 0.36f, gy - 0.3f, gzz), new Vector3(gx + 0.36f, gy - 0.3f, gzz));
            Tube(gift, new Vector3(gx - 0.36f, gy - 0.3f, gzz), new Vector3(gx - 0.36f, gy + 0.12f, gzz));
            Tube(gift, new Vector3(gx + 0.36f, gy - 0.3f, gzz), new Vector3(gx + 0.36f, gy + 0.12f, gzz));
            Tube(gift, new Vector3(gx - 0.43f, gy + 0.12f, gzz), new Vector3(gx + 0.43f, gy + 0.12f, gzz));
            Tube(gift, new Vector3(gx - 0.43f, gy + 0.26f, gzz), new Vector3(gx + 0.43f, gy + 0.26f, gzz));
            Tube(gift, new Vector3(gx - 0.43f, gy + 0.12f, gzz), new Vector3(gx - 0.43f, gy + 0.26f, gzz));
            Tube(gift, new Vector3(gx + 0.43f, gy + 0.12f, gzz), new Vector3(gx + 0.43f, gy + 0.26f, gzz));
            Tube(gift, new Vector3(gx, gy - 0.3f, gzz), new Vector3(gx, gy + 0.26f, gzz));
            Tube(gift, new Vector3(gx, gy + 0.26f, gzz), new Vector3(gx - 0.22f, gy + 0.46f, gzz));
            Tube(gift, new Vector3(gx - 0.22f, gy + 0.46f, gzz), new Vector3(gx - 0.05f, gy + 0.26f, gzz));
            Tube(gift, new Vector3(gx, gy + 0.26f, gzz), new Vector3(gx + 0.22f, gy + 0.46f, gzz));
            Tube(gift, new Vector3(gx + 0.22f, gy + 0.46f, gzz), new Vector3(gx + 0.05f, gy + 0.26f, gzz));
            foreach (var ex in new[] { -1f, 1f })
                for (int k = 0; k < 3; k++)
                {
                    float a = (k - 1) * 0.5f;
                    var o = new Vector3(gx + ex * (0.62f + Mathf.Cos(a) * 0.04f), gy + Mathf.Sin(a) * 0.32f, gzz);
                    Tube(gift, o, o + new Vector3(ex * Mathf.Cos(a) * 0.18f, Mathf.Sin(a) * 0.18f, 0));
                }
            var giftGo = Emit(gift, "Neon gift", parent, F, neonPink, false); if (giftGo) neon.Add(giftGo.GetComponent<Renderer>());
            neon.Add(Card(parent, "Gift glow", Wd(gx, gy, -hd + 0.015f), Dir(Vector3.forward), Dir(Vector3.up), 2.0f, 1.5f, glowPink));
            // bunting in two swags across the back wall
            // (they leave the middle to the arcade's sign over the staff door)
            Bunting(parent, r, new Vector3(-hw + 0.3f, h - 0.35f, -hd + 0.08f), new Vector3(-1.55f, h - 0.35f, -hd + 0.08f));
            Bunting(parent, r, new Vector3(1.55f, h - 0.35f, -hd + 0.08f), new Vector3(hw - 0.3f, h - 0.35f, -hd + 0.08f));
            // the stacked "Harbor Arcade" sign over the staff door, facing the room and the fixed view (SH-034: the door wall
            // it used to hang on is taken away in that view), a cyan glow behind it
            var stacked = Model("arcade_sign_stacked", parent, Wd(0, 2.56f, -hd + 0.02f), rot, arcSignStacked, 0.82f, false);
            if (stacked) neon.Add(stacked.GetComponentInChildren<Renderer>());
            neon.Add(Card(parent, "Sign glow", Wd(0, 3.13f, -hd + 0.012f), Dir(Vector3.forward), Dir(Vector3.up), 2.8f, 1.7f, glowCyan));

            // --- neon along the top of the side walls and up the front corners, with glow on the walls behind
            var pinkTube = new MB(); var purpleTube = new MB();
            Tube(pinkTube, new Vector3(hw - 0.06f, h - 0.3f, -hd + 0.4f), new Vector3(hw - 0.06f, h - 0.3f, hd - 0.4f));
            Tube(pinkTube, new Vector3(hw - 0.06f, 0.35f, hd - 0.3f), new Vector3(hw - 0.06f, h - 0.6f, hd - 0.3f));
            Tube(purpleTube, new Vector3(-hw + 0.06f, h - 0.3f, -hd + 0.4f), new Vector3(-hw + 0.06f, h - 0.3f, hd - 0.4f));
            Tube(purpleTube, new Vector3(-hw + 0.06f, 0.35f, hd - 0.3f), new Vector3(-hw + 0.06f, h - 0.6f, hd - 0.3f));
            foreach (var (m, mat, glowMat, sx) in new[] { (pinkTube, neonPink, glowPink, 1f), (purpleTube, neonPurple, glowPurple, -1f) })
            {
                var go = Emit(m, sx > 0 ? "Neon left" : "Neon right", parent, F, mat, false); if (go) neon.Add(go.GetComponent<Renderer>());
                var inward = Dir(new Vector3(-sx, 0, 0));
                neon.Add(Card(parent, "Neon glow top", Wd(sx * (hw - 0.012f), h - 0.3f, 0), inward, Dir(Vector3.up), 2 * hd - 0.4f, 1.1f, glowMat));
                neon.Add(Card(parent, "Neon glow corner", Wd(sx * (hw - 0.012f), (h - 0.25f) / 2, hd - 0.3f), inward, Dir(Vector3.up), 1.1f, h - 0.6f, glowMat));
                lights.Add(AccentLight(parent, Wd(sx * (hw - 1.2f), h - 0.8f, -0.5f), sx > 0 ? new Color(1f, 0.35f, 0.8f) : new Color(0.62f, 0.4f, 1f), 7.5f, 0.85f));
            }
            // --- posters and sconces above the wall rows
            int poster = 0;
            foreach (var sx in new[] { -1f, 1f })
            {
                var inward = Dir(new Vector3(-sx, 0, 0));
                foreach (var z in new[] { -2.17f, -0.21f })
                {
                    var c = new Vector3(sx * (hw - 0.03f), 2.75f, z);
                    mb.Box(c, new Vector3(0.05f, 0.86f, 1.08f), H("#1E1838"));
                    mb.Box(c + new Vector3(-sx * 0.02f, 0, 0), new Vector3(0.03f, 0.92f, 1.14f), gold);
                    Card(parent, "Poster", Wd(c.x - sx * 0.04f, c.y, c.z), inward, Dir(Vector3.up), 0.98f, 0.76f, arcPosters[poster++ % arcPosters.Length]);
                }
                foreach (var z in new[] { -3.25f, -1.19f, 0.8f })
                {
                    var c = new Vector3(sx * (hw - 0.02f), 2.7f, z);
                    mb.Box(c, new Vector3(0.04f, 0.16f, 0.1f), H("#2B2B33"));
                    mb.Box(c + new Vector3(-sx * 0.12f, 0.05f, 0), new Vector3(0.24f, 0.03f, 0.03f), H("#2B2B33"));
                    var bulb = new MB(); bulb.Sphere(c + new Vector3(-sx * 0.24f, -0.02f, 0), 0.08f, Color.white, 10);
                    Emit(bulb, "Sconce bulb", parent, F, glow, false);
                    mb.Cyl(c + new Vector3(-sx * 0.24f, 0.0f, 0), 0.13f, 0.1f, H("#2B2B33"), 12, null, 0.05f);
                }
            }
            // --- by the door: plants in the corners and either side of it; a hanging plant
            foreach (var ex in new[] { -1f, 1f })
            {
                PottedPlant(mb, new Vector3(ex * (hw - 0.6f), 0, hd - 0.6f), 1.15f, ex > 0 ? 5 : 6);
                Wall(parent, F, new Vector3(ex * (hw - 0.6f), 0.55f, hd - 0.6f), new Vector3(0.6f, 1.1f, 0.6f), "Plant");
                PottedPlant(mb, new Vector3(ex * 2.6f, 0, hd - 0.45f), 0.6f, ex > 0 ? 7 : 8);
                Wall(parent, F, new Vector3(ex * 2.6f, 0.3f, hd - 0.45f), new Vector3(0.4f, 0.6f, 0.4f), "Plant");
            }
            var hang = new Vector3(hw - 0.7f, h - 1.2f, -hd + 0.7f);
            mb.Cyl(hang + Vector3.up * 0.25f, 0.006f, 0.95f, H("#3B3B44"), 4);
            mb.Cyl(hang, 0.2f, 0.25f, H("#C97A52"), 12, null, 0.16f);
            Leaves(mb, hang + Vector3.up * 0.3f, new Vector3(0.24f, 0.12f, 0.24f), 16, 21);
            for (int k = 0; k < 7; k++)
            {
                float a = k * 0.9f;
                var o = hang + new Vector3(Mathf.Cos(a) * 0.17f, 0.2f, Mathf.Sin(a) * 0.17f);
                for (int j = 0; j < 4 + k % 3; j++) mb.Sphere(o + new Vector3(Mathf.Cos(a) * j * 0.03f, -j * 0.13f, Mathf.Sin(a) * j * 0.03f), 0.055f, H(j % 2 == 0 ? "#5FAE4E" : "#7FCB63"), 6, new Vector3(1, 0.7f, 1));
            }

            Emit(mb, "Arcade fittings", parent, F);
            if (arcClear) Emit(glassMb, "Arcade glass", parent, F, arcClear, false);
            var mq = Emit(marquee, "Claw marquees", parent, F, neonWarm, false); if (mq) neon.Add(mq.GetComponent<Renderer>());
            lights.Add(AccentLight(parent, Wd(0, 3.5f, -hd + 1.2f), new Color(0.35f, 0.8f, 1f), 6f, 0.55f));
            var fx = parent.gameObject.AddComponent<SidArcadeLights>();
            fx.screens = screens.Where(x => x).ToArray(); fx.screenPhase = fx.screens.Select((_, i) => (i * 0.618f) % 1f).ToArray();
            fx.neon = neon.Where(x => x).ToArray(); fx.lights = lights.ToArray(); fx.lightBase = lights.Select(l => l.intensity).ToArray();
            ArcadeLog.Add("room: cabinets " + cab + ", screens " + fx.screens.Length + ", neon pieces " + fx.neon.Length + ", accent lights " + lights.Count);
        }

        static readonly string[] LeafCols = { "#3F8A3E", "#4E9A45", "#5FAE4E", "#6CBE57", "#7FCB63" };
        /// <summary>A soft dome of leaf clusters (toy style): many small squashed blobs in a few greens.</summary>
        static void Leaves(MB mb, Vector3 centre, Vector3 extent, int count, int seed)
        {
            var r = new System.Random(seed);
            for (int k = 0; k < count; k++)
            {
                var d = new Vector3((float)(r.NextDouble() * 2 - 1), (float)r.NextDouble(), (float)(r.NextDouble() * 2 - 1));
                if (d.x * d.x + d.z * d.z > 1) d = new Vector3(d.x * 0.7f, d.y, d.z * 0.7f);
                var p = centre + Vector3.Scale(d, extent);
                float sz = 0.07f + (float)r.NextDouble() * 0.06f;
                mb.Sphere(p, sz, H(LeafCols[Mathf.Clamp((int)(d.y * 3) + r.Next(2), 0, LeafCols.Length - 1)]), 12, new Vector3(1.25f, 0.8f, 1.1f));
            }
        }
        /// <summary>A terracotta pot with a bushy plant; h = overall height.</summary>
        static void PottedPlant(MB mb, Vector3 at, float h, int seed)
        {
            float pr = Mathf.Clamp(h * 0.2f, 0.11f, 0.22f), ph = pr * 1.35f;
            mb.Cyl(at, pr * 0.78f, ph, H("#C97A52"), 14, null, pr);
            mb.Cyl(at + Vector3.up * ph, pr * 1.08f, 0.05f, H("#B66A45"), 14);
            mb.Cyl(at + Vector3.up * (ph - 0.01f), pr * 0.95f, 0.03f, H("#5A3E2B"), 12);
            float bush = h - ph;
            if (h > 0.8f) mb.Cyl(at + Vector3.up * ph, 0.025f, bush * 0.5f, H("#6B4A32"), 6);
            Leaves(mb, at + Vector3.up * (ph + (h > 0.8f ? bush * 0.3f : 0.02f)), new Vector3(pr * 1.9f, bush * (h > 0.8f ? 0.75f : 0.95f), pr * 1.9f), h > 0.8f ? 34 : 20, seed);
        }

        /// <summary>Shelf filling for the prize shelves: wrapped gift boxes and little plush.</summary>
        static void Prizes(MB mb, Vector3 at, float len, float room)
        {
            float x = -len / 2 + 0.12f; int k = 0;
            while (x < len / 2 - 0.12f)
            {
                var p = at + new Vector3(x, 0, 0.02f);
                if (k % 3 == 2)
                {
                    var c = H(new[] { "#FFFFFF", "#F6C1D8", "#F2D27A", "#A9D8F0" }[k % 4]);
                    mb.Sphere(p + Vector3.up * 0.09f, 0.085f, c, 8); mb.Sphere(p + Vector3.up * 0.2f, 0.07f, c, 8);
                    foreach (var ex in new[] { -1f, 1f }) mb.Sphere(p + new Vector3(ex * 0.045f, 0.29f, 0), 0.022f, c, 6, new Vector3(1, 2.2f, 1));
                    x += 0.24f;
                }
                else
                {
                    float s = 0.16f + (k % 2) * 0.06f;
                    var c = H(new[] { "#F07AB6", "#6C8CF0", "#F5C04A", "#7FD1B9", "#C9A7F2" }[k % 5]);
                    mb.Box(p + Vector3.up * s / 2, new Vector3(s, s, s * 0.9f), c);
                    mb.Box(p + Vector3.up * s / 2, new Vector3(0.025f, s + 0.005f, s * 0.92f), H("#FFF6E6"));
                    mb.Box(p + Vector3.up * (s + 0.02f), new Vector3(0.08f, 0.04f, 0.04f), H("#FFF6E6"));
                    x += s + 0.08f;
                }
                k++;
            }
        }

        /// <summary>Pennant bunting hanging in a gentle swag between two points (frame space).</summary>
        static void Bunting(Transform parent, Room r, Vector3 a, Vector3 b)
        {
            var v = new List<Vector3>(); var c = new List<Color>(); var t = new List<int>(); var n = new List<Vector3>();
            string[] cols = { "#F07AB6", "#F5C04A", "#5FE1F2", "#9C6CF0", "#7FD17A", "#FF8A5B" };
            int count = Mathf.Max(4, Mathf.RoundToInt(Vector3.Distance(a, b) / 0.55f));
            Vector3 P(float u) => Vector3.Lerp(a, b, u) + Vector3.down * (0.35f * 4 * u * (1 - u));
            void Tri(Vector3 p0, Vector3 p1, Vector3 p2, Color col)
            {
                int i = v.Count; var nn = Vector3.Cross(p1 - p0, p2 - p0).normalized;
                v.Add(p0); v.Add(p1); v.Add(p2); for (int k = 0; k < 3; k++) { c.Add(col); n.Add(nn); }
                t.Add(i); t.Add(i + 1); t.Add(i + 2);
                int j = v.Count; v.Add(p0); v.Add(p2); v.Add(p1); for (int k = 0; k < 3; k++) { c.Add(col * 0.85f); n.Add(-nn); }
                t.Add(j); t.Add(j + 1); t.Add(j + 2);
            }
            for (int i = 0; i < count; i++)
            {
                float u0 = (i + 0.12f) / count, u1 = (i + 0.88f) / count;
                var p0 = P(u0); var p1 = P(u1); var tip = (p0 + p1) / 2 + Vector3.down * 0.34f + Vector3.forward * 0.02f;
                var col = H(cols[i % cols.Length]); col.a = 1;
                Tri(p0, p1, tip, col);
            }
            var mesh = new Mesh { name = "Bunting" };
            mesh.SetVertices(v); mesh.SetColors(c); mesh.SetNormals(n); mesh.SetTriangles(t, 0); mesh.SetUVs(0, v.Select(p => new Vector2(p.x, p.y)).ToList()); mesh.RecalculateBounds();
            AssetDatabase.CreateAsset(mesh, ArcadeGen + "/" + (meshCount++) + "_Bunting.asset");
            var go = new GameObject("Bunting"); go.transform.SetParent(parent, false);
            go.transform.SetPositionAndRotation(r.frame.GetColumn(3), r.frame.rotation);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>(); mr.sharedMaterial = toy; mr.shadowCastingMode = ShadowCastingMode.Off;
            var cord = new MB();
            for (int i = 0; i < 24; i++) Tube(cord, P(i / 24f), P((i + 1) / 24f), 0.012f);
            Emit(cord, "Bunting cord", parent, r.frame, null, false);
        }

        static void RugWords(Transform parent, Vector3 at, Quaternion roomRot)
        {
            if (!signFont) return;
            foreach (var (words, col, dz, size) in new[] { ("Harbour", H("#FFFFFF"), -0.28f, 0.42f), ("Arcade", H("#F5D447"), 0.26f, 0.46f) })
            {
                var g = new GameObject("Rug lettering " + words); g.transform.SetParent(parent, true);
                // flat on the rug, reading the right way for someone walking in from the door
                g.transform.SetPositionAndRotation(at + roomRot * new Vector3(0, 0, dz), roomRot * Quaternion.Euler(90, 180, 0));
                var tm = g.AddComponent<TextMesh>(); tm.text = words; tm.font = signFont; tm.fontSize = 112; tm.characterSize = size / 11.2f;
                tm.anchor = TextAnchor.MiddleCenter; tm.alignment = TextAlignment.Center; tm.color = col;
                var mr = g.GetComponent<MeshRenderer>(); mr.sharedMaterial = signFont.material; mr.shadowCastingMode = ShadowCastingMode.Off;
                g.AddComponent<SidSignText>();
            }
        }
    }
}
