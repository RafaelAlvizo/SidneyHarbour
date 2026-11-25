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
    /// <summary>The Restaurant &amp; Bar (the dancing place), in place of Golden Lantern Kitchen on Beacon Avenue.  One producer
    /// for the whole venue (TOWN_RULES §4):
    /// · the building: the storefront NewShops gives the town's food place becomes the venue kit cozy_restaurant_0
    ///   (make_buildings.py restaurant_house: the approved slate-blue facade, arched door, balconies, spoon-and-fork
    ///   pediment), same footprint, front and facing;
    /// · the street front: the "Restaurant &amp; Bar" sign with its bulbs and lamps, lit display windows (curtains, a little
    ///   candlelit table: WIN-2, a shallow display), wine barrels, the Meshy dancing-couple A-frame and a chalk menu,
    ///   floor lanterns, the doormat, the door and its badge;
    /// · the room below the town (a SidRoom like every shop), laid out as the approved floor plan: the dining room (seven
    ///   round tables, 28 teal chairs), the curved bar with six stools and a back bar of bottles, the dance floor with its
    ///   mirror ball, the stage with curtains, a lighting rig, the drum kit and the guitar; chandeliers, sconces, paintings,
    ///   plants, coat stands; townsfolk dining, at the bar, behind it and dancing;
    /// · interaction points (SidKind.Restaurant): every chair and stool, the dance floor, the instruments; the bar's
    ///   Order counter; zones (SidRestaurantZone) for the dining, dancing and music gameplay to come.
    /// Runs inside SidneyPolish.Run (NewShops) on every town build and, for the saved scene, from InstallRestaurant
    /// (idempotent: the old venue, or Golden Lantern Kitchen, is removed and rebuilt; meshes in Generated/Restaurant).</summary>
    public static partial class SidneyPolish
    {
        const string RestRootName = SidRestaurant.VenueName;
        static readonly string[] RestOldRootNames = { "Restaurant & Bar" };        // earlier installs, before the venue had its name
        const string RestModels = "Assets/Sidney/Restaurant/Models/";
        const string RestTex = "Assets/Sidney/Restaurant/Textures/";
        const string RestMats = "Assets/Sidney/Restaurant/Materials/";
        const string RestGen = "Assets/Sidney/Town/Generated/Restaurant";
        const string RestKit = "cozy_restaurant_0";
        const float RestRoomY = -80f;                      // below the arcade (-68) and every shop and house room
        const float RestHW = 9.0f, RestHD = 6.75f, RestH = 4.4f, StageTop = 0.33f;      // stage: three 0.11 m risers (the interior step limit is 0.12)
        static readonly List<string> RestLog = new List<string>();
        static Dictionary<string, object> restProps;

        // ------------------------------------------------------------------ entry points
        [MenuItem("Sidney Harbor/Install Restaurant & Bar (saved scene)")]
        public static void InstallRestaurant()
        {
            RestLog.Clear();
            Directory.CreateDirectory("Reports/Sidney/Restaurant");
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
                Physics.SyncTransforms();
                var building = SavedRestaurantBuilding(portals, town.transform);
                if (!building) throw new Exception("no building for the Restaurant & Bar (neither " + RestKit + " nor Golden Lantern Kitchen's)");
                Restaurant(portals, building);
                FrontageFromData(town.transform, KitBuildings(town.transform).First(t => t.name == RestKit));
                EditorSceneManager.MarkSceneDirty(scene); EditorSceneManager.SaveScene(scene); AssetDatabase.SaveAssets();
                RestLog.Add("OK");
            }
            catch (Exception e) { RestLog.Add("EXCEPTION " + e); Debug.LogException(e); }
            File.WriteAllLines("Reports/Sidney/Restaurant/install.txt", RestLog);
            foreach (var l in RestLog) Debug.Log("SIDNEY_RESTAURANT " + l);
            if (Application.isBatchMode) EditorApplication.Exit(RestLog.LastOrDefault() == "OK" ? 0 : 1);
        }

        /// <summary>The saved scene's bins and a-boards in front of the venue follow the layout data (sidney_layout.json, the
        /// props' owner: the generic shop a-board that stood in front of the venue's own menu board was taken out of the
        /// data, the bin moved off the facade to the kerb past the cherry tree).  A rebuild places them from the same data
        /// (SidneyTownBuilder.Props); this brings the saved scene in line without one.</summary>
        static void FrontageFromData(Transform town, Transform b)
        {
            var props = town.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == "Props" && t.parent == town);
            if (!props || !b) { RestLog.Add("frontage: no Props root"); return; }
            var meta = BuildingMeta(RestKit); float hw = meta.F("w") / 2 + 1.5f;
            bool InFront(Vector3 p) { var l = b.InverseTransformPoint(p); return Mathf.Abs(l.x) < hw && l.z > -0.2f && l.z < 5.5f; }
            var ids = new[] { "a_board", "bin" };
            foreach (var t in props.GetComponentsInChildren<Transform>(true).Where(t => ids.Contains(t.name) && InFront(t.position)).ToList())
            { RestLog.Add("frontage: removed " + t.name + " at " + t.position.ToString("F1")); Object.DestroyImmediate(t.gameObject); }
            foreach (var o in SidneyTownBuilder.Layout.L("props"))
            {
                var p = o as Dictionary<string, object>; if (p == null || !ids.Contains(p.S("id")) || !InFront(p.V3("pos"))) continue;
                var prefab = SidneyTownBuilder.Prefab(SidneyTownBuilder.PrefabPath(p)); if (!prefab) continue;
                var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab); go.name = p.S("id");
                go.transform.SetParent(props, false);
                var at = p.V3("pos"); at.y = SidneyCozyTownGround(at.x, at.z);
                go.transform.SetPositionAndRotation(at, Quaternion.Euler(0, p.F("yaw"), 0)); go.transform.localScale = Vector3.one * p.F("scale", 1);
                SidneyTownBuilder.Configure(go, p.S("id"), p);
                RestLog.Add("frontage: placed " + go.name + " from the data at " + at.ToString("F1"));
            }
        }

        static IEnumerable<Transform> KitBuildings(Transform town) =>
            town.GetComponentsInChildren<Transform>(true).Where(t => t.name == "Storybook buildings" || t.name == "Cozy buildings").SelectMany(p => p.Cast<Transform>());

        /// <summary>The saved scene: the venue building if it is already there, otherwise the storefront Golden Lantern
        /// Kitchen was in (the kit building whose front is nearest its door).  Golden Lantern's street front and room go.</summary>
        static Transform SavedRestaurantBuilding(Transform portals, Transform town)
        {
            var kits = KitBuildings(town).ToList();
            var building = kits.FirstOrDefault(t => t.name == RestKit);
            foreach (var old in portals.Cast<Transform>().Where(t => t.name == "Golden Lantern Kitchen").ToList())
            {
                var st = old.GetComponent<SidStore>();
                var door = st && st.outside ? st.outside.position : old.position;
                if (!building)
                    building = kits.Where(k => k.name.StartsWith("cozy_shop") && !k.GetComponent<SidDecorativeFacade>()).OrderBy(k => Vector3.ProjectOnPlane(k.position - door, Vector3.up).magnitude)
                        .FirstOrDefault(k => Vector3.ProjectOnPlane(k.position - door, Vector3.up).magnitude < 4f);
                RestLog.Add("removed Golden Lantern Kitchen (street front and room) at " + door.ToString("F1"));
                Object.DestroyImmediate(old.gameObject);
            }
            return building;
        }

        /// <summary>The venue kit in place of the storefront it takes over: same front point, facing and parent (the
        /// lot's own sizing does not apply: the venue kit is drawn for this footprint, 8 x 14 m).</summary>
        static Transform SwapToRestaurantKit(Transform b)
        {
            if (b.name == RestKit) { SidneyScenePolish.RepairKit(b); return b; }
            string path = "Assets/Sidney/Town/Cozy/" + RestKit + ".fbx";
            RemapKit(path);
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (!prefab) throw new Exception("missing " + path);
            var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab); go.name = RestKit;
            go.transform.SetParent(b.parent, false);
            go.transform.SetPositionAndRotation(b.position, b.rotation); go.transform.localScale = Vector3.one;
            go.transform.SetSiblingIndex(b.GetSiblingIndex());
            var meta = BuildingMeta(RestKit);
            float w = meta.F("w"), d = meta.F("d"), h = meta.F("h");
            var col = go.AddComponent<BoxCollider>(); col.center = new Vector3(0, h / 2, -d / 2); col.size = new Vector3(w, h, d);
            foreach (var r in go.GetComponentsInChildren<MeshRenderer>()) { r.shadowCastingMode = ShadowCastingMode.On; r.reflectionProbeUsage = ReflectionProbeUsage.Off; }
            foreach (var t in go.GetComponentsInChildren<Transform>(true))
                GameObjectUtility.SetStaticEditorFlags(t.gameObject, StaticEditorFlags.BatchingStatic | StaticEditorFlags.OccludeeStatic | StaticEditorFlags.OccluderStatic);
            RestLog.Add("venue building " + RestKit + " replaces " + b.name + " at " + b.position.ToString("F2") + " (scale was " + b.localScale.ToString("F2") + ")");
            Log.Add("restaurant: " + RestKit + " replaces " + b.name + " at " + b.position.ToString("F1"));
            Object.DestroyImmediate(b.gameObject);
            SidneyScenePolish.RepairKit(go.transform);
            return go.transform;
        }

        // ------------------------------------------------------------------ the venue
        /// <summary>Build the venue in <paramref name="building"/> (the storefront NewShops picked for the town's
        /// restaurant, or the venue kit already there).</summary>
        internal static void Restaurant(Transform portals, Transform building)
        {
            foreach (var old in portals.Cast<Transform>().Where(t => t.name == RestRootName || RestOldRootNames.Contains(t.name)).ToList()) Object.DestroyImmediate(old.gameObject);
            var keepDir = emitDir; int keepCount = meshCount;
            if (AssetDatabase.IsValidFolder(RestGen)) AssetDatabase.DeleteAsset(RestGen);
            Directory.CreateDirectory(RestGen); Directory.CreateDirectory(RestMats);
            AssetDatabase.Refresh();
            emitDir = RestGen; meshCount = 0;
            try
            {
                building = SwapToRestaurantKit(building);
                RestaurantAssets();
                var meta = BuildingMeta(RestKit);
                var root = new GameObject(RestRootName).transform; root.SetParent(portals);
                var f = building.forward; f.y = 0; f.Normalize();
                var room = RestaurantRoom(root, building.position - f * 5f, Quaternion.LookRotation(f).eulerAngles.y, out var arrive, out var roomRoot);
                RestaurantFront(root, building, meta, arrive, out var outside);
                var exit = Door(roomRoot, room.L(0, 1.0f, room.hd - 0.35f), "Back out to Beacon Avenue", "Leave", outside, false, 1.8f);
                var entrance = roomRoot.GetComponentsInChildren<SidRestaurantZone>(true).FirstOrDefault(z => z.kind == SidRestaurantZone.Kind.Entrance);
                if (entrance) entrance.points = new[] { exit };
                var st = root.gameObject.AddComponent<SidStore>(); st.id = SidRestaurant.StoreId; st.label = RestRootName; st.kind = SidStore.Kind.Shop;
                st.outside = outside; st.room = roomRoot.GetComponent<SidRoom>();
                var venue = root.gameObject.AddComponent<SidRestaurant>(); venue.store = st;
                var its = roomRoot.GetComponentsInChildren<SidInteractable>(true);
                Log.Add("restaurant: " + RestRootName + " in " + building.name + " at " + building.position.ToString("F1") + ", " + its.Count(i => i.id == "seat") + " seats, room at y " + RestRoomY);
                RestLog.Add("venue in " + building.name + " at " + building.position.ToString("F2") + "; seats " + its.Count(i => i.id == "seat")
                    + " (chairs " + its.Count(i => i.id == "seat" && i.label == "Dining chair") + ", stools " + its.Count(i => i.id == "seat" && i.label == "Bar stool") + ")"
                    + "; dance points " + its.Count(i => i.id == "dance") + "; music points " + its.Count(i => i.id == "music") + "; zones " + roomRoot.GetComponentsInChildren<SidRestaurantZone>(true).Length
                    + "; extras " + roomRoot.GetComponentsInChildren<SidExtra>(true).Length + "; room " + roomRoot.position.ToString("F1"));
            }
            finally { emitDir = keepDir; meshCount = keepCount; }
        }

        // ------------------------------------------------------------------ materials and models
        static Material restSign, restWindow, restCandle, restLensMat, restBeam, restHalo, restHaloCool, restDance, restSpots, restBoardMenu, restBoardStage, restClear;
        static Material[] restPaintings;
        static readonly Dictionary<string, Material> restModelMats = new Dictionary<string, Material>();

        static string Pascal(string id) => string.Concat(id.Split('_').Select(p => char.ToUpperInvariant(p[0]) + p.Substring(1)));

        static Material RMat(string name, string shader)
        {
            string path = RestMats + name + ".mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            var sh = Shader.Find(shader); if (!sh) throw new Exception("missing shader " + shader);
            if (!m) { m = new Material(sh); AssetDatabase.CreateAsset(m, path); } else m.shader = sh;
            m.name = name; m.enableInstancing = true;
            EditorUtility.SetDirty(m);
            return m;
        }

        /// <summary>A Meshy model's material: Standard with the delivered colour, normal and metallic/smoothness maps.</summary>
        static Material RestLit(string gid)
        {
            string P = Pascal(gid);
            var m = RMat("M_" + P, "Standard");
            m.SetTexture("_MainTex", Tex(RestModels + "T_" + P + ".png")); m.color = Color.white;
            var n = Tex(RestModels + "T_" + P + "_N.png");
            m.SetTexture("_BumpMap", n); m.SetFloat("_BumpScale", 0.8f);
            if (n) m.EnableKeyword("_NORMALMAP"); else m.DisableKeyword("_NORMALMAP");
            var ms = Tex(RestModels + "T_" + P + "_MS.png");
            m.SetTexture("_MetallicGlossMap", ms); m.SetFloat("_GlossMapScale", 0.85f); m.SetFloat("_SmoothnessTextureChannel", 0);
            if (ms) m.EnableKeyword("_METALLICGLOSSMAP"); else m.DisableKeyword("_METALLICGLOSSMAP");
            m.SetFloat("_Glossiness", 0.35f); m.SetFloat("_Metallic", 0f);
            m.DisableKeyword("_EMISSION"); m.SetColor("_EmissionColor", Color.black);
            return m;
        }
        static Material RestTexLit(string name, string tex, float smooth)
        {
            var m = RMat(name, "Standard");
            m.SetTexture("_MainTex", Tex(RestTex + tex + ".png")); m.color = Color.white;
            m.SetFloat("_Glossiness", smooth); m.SetFloat("_Metallic", 0f);
            m.DisableKeyword("_NORMALMAP"); m.DisableKeyword("_METALLICGLOSSMAP"); m.DisableKeyword("_EMISSION");
            return m;
        }
        static Material RestNeon(string name, Texture tex, Color tint, float boost, float day = 1f)
        {
            var m = RMat(name, "Sidney/Neon");
            m.SetTexture("_MainTex", tex); m.SetColor("_Color", tint); m.SetFloat("_Boost", boost); m.SetFloat("_Day", day);
            m.SetFloat("_Scan", 0); m.SetFloat("_Pulse", 1); m.SetFloat("_Cull", 2);
            return m;
        }
        static Material RestGlowMat(string name, Texture tex, Color c)
        {
            var m = RMat(name, "Sidney/Glow");
            m.SetTexture("_MainTex", tex); m.SetColor("_Color", c); m.SetFloat("_Pulse", 1);
            return m;
        }

        static void RestaurantAssets()
        {
            restProps = (Dictionary<string, object>)SidneyJson.Parse(File.ReadAllText(RestModels + "restaurant_props.json"));
            restModelMats.Clear();
            foreach (var gid in restProps.Keys)
            {
                var mat = RestLit(gid); restModelMats[gid] = mat;
                RemapModel(RestModels + gid + ".fbx", mat);
            }
            var halo = Tex("Assets/Sidney/Arcade/Textures/T_ArcadeGlow.png");
            restSign = RestNeon("M_RestSign", Tex(RestTex + "T_RestSign.png"), Color.white, 1.18f, 0.84f);
            restWindow = RestNeon("M_RestWindowView", Tex(RestTex + "T_RestWindowView.png"), Color.white, 0.95f);
            restCandle = RestNeon("M_RestCandle", null, new Color(1f, 0.62f, 0.25f), 1.9f);
            restLensMat = RestNeon("M_RestStageLens", null, new Color(0.9f, 0.5f, 1f), 2.6f);
            restBeam = RestGlowMat("M_RestBeam", Tex(RestTex + "T_RestBeam.png"), new Color(0.6f, 0.35f, 1f) * 0.22f);
            restHalo = RestGlowMat("M_RestHaloWarm", halo, new Color(1f, 0.6f, 0.25f) * 0.55f);
            restHaloCool = RestGlowMat("M_RestHaloStage", halo, new Color(0.7f, 0.35f, 1f) * 0.45f);
            restDance = RMat("M_RestDanceFloor", "Sidney/DanceFloor");
            restDance.SetColor("_ColorA", new Color(1f, 0.3f, 0.75f) * 0.95f); restDance.SetColor("_ColorB", new Color(0.55f, 0.32f, 1f) * 0.95f);
            restDance.SetColor("_ColorC", new Color(0.3f, 0.7f, 1f) * 0.9f); restDance.SetFloat("_Beams", 12); restDance.SetFloat("_Speed", 0.05f);
            restDance.SetFloat("_Strength", 0.85f); restDance.SetFloat("_Corner", 0.16f);
            restSpots = RMat("M_RestDiscoSpots", "Sidney/DiscoSpots");
            restSpots.SetColor("_Color", new Color(1.5f, 1.35f, 1.5f)); restSpots.SetVector("_Scale", new Vector4(2.4f, 2.4f, 0, 0));
            restSpots.SetFloat("_Speed", 0.3f); restSpots.SetFloat("_Fill", 0.3f); restSpots.SetFloat("_Size", 0.2f);
            restBoardMenu = RestTexLit("M_RestMenuBoard", "T_RestMenuBoard", 0.08f);
            restBoardStage = RestTexLit("M_RestStageBoard", "T_RestStageBoard", 0.08f);
            restPaintings = Enumerable.Range(0, 3).Select(i => RestTexLit("M_RestPainting_" + i, "T_RestPainting_" + i, 0.25f)).ToArray();
            restClear = AssetDatabase.LoadAssetAtPath<Material>("Assets/Sidney/Materials/M_GlassClear.mat");
            AssetDatabase.SaveAssets();
        }

        /// <summary>A model's measured size (restaurant_props.json "size": Blender x, y (depth), z (height)).</summary>
        static float PropSize(string gid, int axis, float fallback)
        {
            if (restProps != null && restProps.TryGetValue(gid, out var o) && o is Dictionary<string, object> d && d.TryGetValue("size", out var v) && v is List<object> l && l.Count > axis) return (float)(double)l[axis];
            return fallback;
        }
        static float PropF(string gid, string key, float fallback)
        {
            if (restProps != null && restProps.TryGetValue(gid, out var o) && o is Dictionary<string, object> d && d.TryGetValue(key, out var v) && v is double x) return (float)x;
            return fallback;
        }

        /// <summary>One of the Meshy models (its own material), a box collider from its bounds (shrunk by <paramref name="shrink"/>).</summary>
        static GameObject RModel(string id, Transform parent, Vector3 pos, Quaternion rot, float scale = 1f, bool collider = true, float shrink = 1f)
        {
            var pf = AssetDatabase.LoadAssetAtPath<GameObject>(RestModels + id + ".fbx");
            if (!pf) { Log.Add("restaurant: missing model " + id); RestLog.Add("missing model " + id); return null; }
            var go = (GameObject)PrefabUtility.InstantiatePrefab(pf); go.transform.SetParent(parent, true);
            go.transform.SetPositionAndRotation(pos, rot); go.transform.localScale = Vector3.one * scale;
            restModelMats.TryGetValue(id, out var mat);
            foreach (var r in go.GetComponentsInChildren<MeshRenderer>()) { if (mat) r.sharedMaterial = mat; r.reflectionProbeUsage = ReflectionProbeUsage.Off; }
            if (collider)
            {
                var inv = go.transform.worldToLocalMatrix; var lb = new Bounds(); bool any = false;
                foreach (var mf in go.GetComponentsInChildren<MeshFilter>())
                {
                    if (!mf.sharedMesh) continue; var m = inv * mf.transform.localToWorldMatrix; var mb = mf.sharedMesh.bounds;
                    for (int k = 0; k < 8; k++) { var c = mb.center + Vector3.Scale(mb.extents, new Vector3((k & 1) == 0 ? -1 : 1, (k & 2) == 0 ? -1 : 1, (k & 4) == 0 ? -1 : 1)); var p = m.MultiplyPoint3x4(c); if (!any) { lb = new Bounds(p, Vector3.zero); any = true; } else lb.Encapsulate(p); }
                }
                if (any) { var bc = go.AddComponent<BoxCollider>(); bc.center = lb.center; bc.size = new Vector3(lb.size.x * shrink, lb.size.y, lb.size.z * shrink); }
            }
            foreach (var t in go.GetComponentsInChildren<Transform>(true)) GameObjectUtility.SetStaticEditorFlags(t.gameObject, StaticEditorFlags.BatchingStatic | StaticEditorFlags.OccludeeStatic);
            return go;
        }

        static Light RLight(Transform parent, string name, Vector3 pos, Color c, float range, float intensity, bool important, LightType type = LightType.Point)
        {
            var g = new GameObject(name); g.transform.SetParent(parent, false); g.transform.position = pos;
            var l = g.AddComponent<Light>(); l.type = type; l.color = c; l.range = range; l.intensity = intensity; l.shadows = LightShadows.None;
            l.renderMode = important ? LightRenderMode.ForcePixel : LightRenderMode.Auto;
            return l;
        }

        /// <summary>A seat interaction (dining chair, bar stool): the seat point (floor level, facing) and E around it.</summary>
        static SidInteractable RSeat(Transform parent, Vector3 seatPos, Quaternion facing, string label, float top, float radius)
        {
            var sp = new GameObject("SeatPoint").transform; sp.SetParent(parent, true); sp.SetPositionAndRotation(seatPos, facing);
            var g = new GameObject(label); g.transform.SetParent(parent, true); g.transform.position = seatPos + Vector3.up * 0.55f;
            var it = g.AddComponent<SidInteractable>(); it.kind = SidKind.Restaurant; it.id = "seat"; it.label = label; it.verb = "Sit"; it.key = "E";
            it.radius = radius; it.seat = sp; it.seatTop = top;
            return it;
        }
        static SidInteractable RPoint(Transform parent, string id, string label, string verb, Vector3 pos, float radius)
        {
            var g = new GameObject(label + " (" + id + ")"); g.transform.SetParent(parent, true); g.transform.position = pos;
            var it = g.AddComponent<SidInteractable>(); it.kind = SidKind.Restaurant; it.id = id; it.label = label; it.verb = verb; it.key = "E"; it.radius = radius;
            return it;
        }
        static SidExtra RExtra(Transform parent, string prefabId, Vector3 pos, Quaternion rot, SidInteractable seat = null, bool eat = false, bool work = false, bool dance = false)
        {
            var pf = SidneyCharacters.Prefab(prefabId); if (!pf) { RestLog.Add("missing character " + prefabId); return null; }
            var go = (GameObject)PrefabUtility.InstantiatePrefab(pf); go.transform.SetParent(parent);
            go.transform.position = seat ? seat.seat.position - seat.seat.forward * 0.05f : pos;
            go.transform.rotation = seat ? Quaternion.LookRotation(Vector3.ProjectOnPlane(seat.seat.forward, Vector3.up)) : rot;
            var ex = go.AddComponent<SidExtra>(); ex.body = go.GetComponent<SidCharacter>(); ex.seat = seat; ex.eat = eat; ex.work = work; ex.dance = dance;
            if (seat) seat.occupied = true;
            var col = go.AddComponent<CapsuleCollider>(); col.height = 1.5f; col.radius = 0.25f; col.center = new Vector3(0, 0.75f, 0);
            return ex;
        }
        static SidRestaurantZone Zone(Transform parent, string name, SidRestaurantZone.Kind kind, Matrix4x4 F, Vector3 centre, Vector3 size, IEnumerable<SidInteractable> points)
        {
            var g = new GameObject("Zone " + name); g.transform.SetParent(parent, false);
            g.transform.SetPositionAndRotation(F.MultiplyPoint3x4(centre), F.rotation);
            var z = g.AddComponent<SidRestaurantZone>(); z.kind = kind; z.size = size; z.points = points.Where(p => p).ToArray();
            return z;
        }

        /// <summary>A quad against a surface for the mirror-ball sparkles: UV0 0..1 (edge fade), UV1 in metres (the spots).</summary>
        static Renderer SpotsCard(Transform parent, string name, Vector3 pos, Vector3 normal, Vector3 up, float w, float h)
        {
            var mesh = new Mesh { name = name };
            mesh.SetVertices(new List<Vector3> { new Vector3(-w / 2, -h / 2, 0), new Vector3(w / 2, -h / 2, 0), new Vector3(w / 2, h / 2, 0), new Vector3(-w / 2, h / 2, 0) });
            mesh.SetUVs(0, new List<Vector2> { new Vector2(0, 0), new Vector2(1, 0), new Vector2(1, 1), new Vector2(0, 1) });
            mesh.SetUVs(1, new List<Vector2> { new Vector2(0, 0), new Vector2(w, 0), new Vector2(w, h), new Vector2(0, h) });
            mesh.SetTriangles(new[] { 0, 2, 1, 0, 3, 2 }, 0); mesh.RecalculateNormals(); mesh.RecalculateBounds();
            AssetDatabase.CreateAsset(mesh, RestGen + "/" + (meshCount++) + "_" + San(name) + ".asset");
            var g = new GameObject(name); g.transform.SetParent(parent, true);
            g.transform.SetPositionAndRotation(pos, Quaternion.LookRotation(-normal, up));
            g.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = g.AddComponent<MeshRenderer>(); r.sharedMaterial = restSpots; r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false;
            r.reflectionProbeUsage = ReflectionProbeUsage.Off; r.lightProbeUsage = LightProbeUsage.Off;
            return r;
        }

        /// <summary>The soft cone of light under a stage can: apex at the lamp (UV v = 1), opening along +Z.</summary>
        static Renderer BeamCone(Transform parent, float length, float radius)
        {
            const int seg = 18;
            var v = new List<Vector3>(); var uv = new List<Vector2>(); var t = new List<int>();
            for (int k = 0; k <= seg; k++)
            {
                float a = k * Mathf.PI * 2 / seg;
                v.Add(new Vector3(Mathf.Cos(a) * 0.07f, Mathf.Sin(a) * 0.07f, 0.06f)); uv.Add(new Vector2(k / (float)seg, 1));
                v.Add(new Vector3(Mathf.Cos(a) * radius, Mathf.Sin(a) * radius, length)); uv.Add(new Vector2(k / (float)seg, 0));
            }
            for (int k = 0; k < seg; k++) { int i = k * 2; t.AddRange(new[] { i, i + 1, i + 3, i, i + 3, i + 2 }); }
            var mesh = new Mesh { name = "Beam" }; mesh.SetVertices(v); mesh.SetUVs(0, uv); mesh.SetTriangles(t, 0); mesh.RecalculateNormals(); mesh.RecalculateBounds();
            AssetDatabase.CreateAsset(mesh, RestGen + "/" + (meshCount++) + "_Beam.asset");
            var g = new GameObject("Beam"); g.transform.SetParent(parent, false);
            g.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = g.AddComponent<MeshRenderer>(); r.sharedMaterial = restBeam; r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false;
            r.reflectionProbeUsage = ReflectionProbeUsage.Off; r.lightProbeUsage = LightProbeUsage.Off;
            return r;
        }

        // ------------------------------------------------------------------ small pieces (toy meshes, frame space)
        static readonly string[] PlankCols = { "#B87A4B", "#AE7043", "#C2875A", "#A9693E", "#B98050", "#B47548" };
        static readonly string[] BottleCols = { "#3E6B3A", "#A8632A", "#5A1E2A", "#2F5A40", "#C99A4A", "#7A3A20", "#D9E4E2" };

        /// <summary>A round dining table with its cloth (pedestal, top, skirt); the cloth top is at 0.765.</summary>
        static void DiningTable(MB mb, Vector3 c, float r = 0.58f)
        {
            Color cloth = H("#F6EEDF"), dark = H("#4E3020");
            mb.Cyl(c, 0.3f, 0.04f, dark, 16); mb.Cyl(c + Vector3.up * 0.04f, 0.06f, 0.36f, dark, 10);
            mb.Cyl(c + Vector3.up * 0.38f, r + 0.05f, 0.36f, cloth * 0.97f, 30, null, r + 0.005f);      // skirt (a little flare)
            mb.Cyl(c + Vector3.up * 0.38f, r + 0.052f, 0.03f, H("#E9DCC4"), 30, null, r + 0.05f);         // hem
            mb.Cyl(c + Vector3.up * 0.74f, r + 0.01f, 0.025f, cloth, 30);
        }
        /// <summary>A place setting facing <paramref name="dir"/> (from the table centre towards the chair).</summary>
        static void PlaceSetting(MB mb, MB glassMb, Vector3 tc, Vector3 dir)
        {
            float y = 0.766f; var q = Quaternion.LookRotation(dir); var side = Vector3.Cross(Vector3.up, dir);
            var plate = tc + dir * 0.36f + Vector3.up * y;
            mb.Cyl(plate, 0.13f, 0.012f, H("#FBF8F2"), 18); mb.Cyl(plate + Vector3.up * 0.012f, 0.085f, 0.002f, H("#EFE7DA"), 18);
            mb.Box(plate - side * 0.17f + Vector3.up * 0.004f, new Vector3(0.022f, 0.006f, 0.19f), H("#C9CCD1"), q);   // fork
            mb.Box(plate + side * 0.17f + Vector3.up * 0.004f, new Vector3(0.018f, 0.006f, 0.2f), H("#C9CCD1"), q);    // knife
            var g = tc + dir * 0.24f + side * 0.2f + Vector3.up * y;
            glassMb.Cyl(g, 0.032f, 0.005f, Color.white, 10); glassMb.Cyl(g, 0.006f, 0.1f, Color.white, 6);
            glassMb.Cyl(g + Vector3.up * 0.1f, 0.03f, 0.08f, Color.white, 12, null, 0.042f);
        }
        static void CandleLantern(MB mb, MB lit, Vector3 at, float s = 1f)
        {
            Color brass = H("#C99A43");
            mb.Cyl(at, 0.06f * s, 0.02f * s, brass, 12);
            lit.Sphere(at + Vector3.up * 0.085f * s, 0.07f * s, Color.white, 12, new Vector3(1, 1.05f, 1));
            for (int k = 0; k < 6; k++)
            {
                var q = Quaternion.Euler(0, k * 30, 0);
                mb.Box(at + Vector3.up * 0.085f * s, new Vector3(0.006f * s, 0.15f * s, 0.152f * s), brass, q);       // the lattice
            }
            mb.Cyl(at + Vector3.up * 0.15f * s, 0.035f * s, 0.025f * s, brass, 10);
        }
        static void Bottle(MB mb, Vector3 at, Color c, float h = 0.28f, float r = 0.038f)
        {
            mb.Cyl(at, r, h * 0.66f, c, 8); mb.Cyl(at + Vector3.up * h * 0.66f, r, h * 0.12f, c, 8, null, r * 0.35f);
            mb.Cyl(at + Vector3.up * h * 0.78f, r * 0.33f, h * 0.22f, c * 0.9f, 6);
            mb.Box(at + Vector3.up * h * 0.33f + new Vector3(0, 0, r * 0.98f), new Vector3(r * 1.3f, h * 0.24f, 0.004f), H("#F2E6CC"));
        }
        /// <summary>A white hydrangea in a cream pot (the concept's plants), <paramref name="h"/> tall.</summary>
        static void Hydrangea(MB mb, Vector3 at, float h, int seed)
        {
            var r = new System.Random(seed); float pr = 0.2f * h / 1.1f;
            mb.Cyl(at, pr * 0.8f, pr * 1.5f, H("#EFE6D6"), 16, null, pr); mb.Cyl(at + Vector3.up * pr * 1.5f, pr * 1.08f, 0.05f, H("#E2D6C2"), 16);
            var top = at + Vector3.up * pr * 1.55f;
            Leaves(mb, top, new Vector3(pr * 2.1f, h * 0.45f, pr * 2.1f), 26, seed);
            for (int k = 0; k < 7; k++)
            {
                float a = (float)(r.NextDouble() * Math.PI * 2), d = (float)r.NextDouble() * pr * 1.6f;
                var c = top + new Vector3(Mathf.Cos(a) * d, h * (0.3f + 0.25f * (float)r.NextDouble()), Mathf.Sin(a) * d);
                for (int j = 0; j < 7; j++)
                    mb.Sphere(c + new Vector3((float)r.NextDouble() - 0.5f, (float)r.NextDouble() - 0.3f, (float)r.NextDouble() - 0.5f) * 0.11f, 0.045f,
                        H(j % 3 == 0 ? "#F4F1E6" : j % 3 == 1 ? "#FFFFFF" : "#E9EEDC"), 6);
            }
        }
        static void Barrel(MB mb, Vector3 at, float h = 0.95f)
        {
            Color oak = H("#9A5F33"), band = H("#3A3436");
            mb.Cyl(at, 0.31f, h * 0.3f, oak, 18, null, 0.37f);
            mb.Cyl(at + Vector3.up * h * 0.3f, 0.37f, h * 0.4f, oak * 1.04f, 18);
            mb.Cyl(at + Vector3.up * h * 0.7f, 0.37f, h * 0.3f, oak, 18, null, 0.31f);
            foreach (var (y, rr) in new[] { (0.1f, 0.33f), (0.32f, 0.375f), (0.66f, 0.375f), (0.88f, 0.33f) })
                mb.Cyl(at + Vector3.up * (h * y - 0.02f), rr + 0.008f, 0.045f, band, 18);
            mb.Cyl(at + Vector3.up * (h - 0.02f), 0.3f, 0.025f, H("#7A4A2B"), 18);
            for (int k = 0; k < 9; k++)
            {
                var q = Quaternion.Euler(0, k * 20, 0);
                mb.Box(at + Vector3.up * h * 0.5f, new Vector3(0.006f, h * 0.98f, 0.76f), oak * 0.82f, q);        // stave seams
            }
        }

        // ------------------------------------------------------------------ the street front
        static void RestaurantFront(Transform root, Transform b, Dictionary<string, object> meta, Transform arrive, out Transform outside)
        {
            var front = new GameObject("Street front").transform; front.SetParent(root);
            var FB = Matrix4x4.TRS(b.position, b.rotation, Vector3.one);
            var fwd = b.forward; fwd.y = 0; fwd.Normalize();
            var candles = new List<Renderer>();
            Vector3 W(float x, float y, float z) => FB.MultiplyPoint3x4(new Vector3(x, y, z));
            float G(float x, float z) { var p = W(x, 0, z); return SidneyCozyTownGround(p.x, p.z) - b.position.y; }       // pavement height in the frame
            // ---- the sign, on the band between the door arch and the upper floor
            var sg = meta.TryGetValue("sign", out var so) ? ((List<object>)so).Select(v => (float)(double)v).ToArray() : new[] { 0f, 3.9f, 3.3f, 1.18f };
            float sx = sg[0], sy = sg[1], sw = sg[2], sh = sg[3];
            var signMb = new MB(); var bulbs = new MB();
            signMb.Box(new Vector3(sx, sy, 0.25f), new Vector3(sw + 0.2f, sh + 0.2f, 0.1f), H("#C99A43"));
            signMb.Box(new Vector3(sx, sy, 0.27f), new Vector3(sw + 0.08f, sh + 0.08f, 0.1f), H("#3A3436"));
            foreach (var ex in new[] { -1f, 1f })
            {
                signMb.Box(new Vector3(sx + ex * (sw / 2 + 0.06f), sy, 0.18f), new Vector3(0.08f, 0.5f, 0.14f), H("#2B2B33"));          // brackets
                // gooseneck lamps over the sign
                Tube(signMb, new Vector3(sx + ex * 1.1f, sy + sh / 2 + 0.38f, 0.08f), new Vector3(sx + ex * 1.1f, sy + sh / 2 + 0.5f, 0.42f), 0.03f);
                signMb.Cyl(new Vector3(sx + ex * 1.1f, sy + sh / 2 + 0.36f, 0.42f), 0.1f, 0.14f, H("#2B2B33"), 12, null, 0.04f);
                bulbs.Sphere(new Vector3(sx + ex * 1.1f, sy + sh / 2 + 0.37f, 0.42f), 0.05f, Color.white, 8);
                signMb.Box(new Vector3(sx + ex * 1.1f, sy + sh / 2 + 0.38f, 0.06f), new Vector3(0.12f, 0.16f, 0.04f), H("#2B2B33"));
            }
            for (int k = 0; k < 5; k++)
            {
                float x = sx - sw / 2 + 0.25f + k * (sw - 0.5f) / 4;
                bulbs.Sphere(new Vector3(x, sy + sh / 2 + 0.1f, 0.31f), 0.045f, Color.white, 8);
                bulbs.Sphere(new Vector3(x, sy - sh / 2 - 0.1f, 0.31f), 0.045f, Color.white, 8);
            }
            foreach (var ex in new[] { -1f, 1f }) bulbs.Sphere(new Vector3(sx + ex * (sw / 2 + 0.1f), sy, 0.31f), 0.045f, Color.white, 8);
            Emit(signMb, "Sign board", front, FB);
            Emit(bulbs, "Sign bulbs", front, FB, glow, false);
            var face = Card(front, "Sign face", W(sx, sy, 0.326f), fwd, Vector3.up, sw, sh, restSign);
            face.shadowCastingMode = ShadowCastingMode.Off;
            var signLight = RLight(front, "Sign light", W(sx, sy + 0.2f, 1.3f), new Color(1f, 0.82f, 0.55f), 3.8f, 0, false);
            signLight.enabled = false; var lamp = signLight.gameObject.AddComponent<SidneyLamp>(); lamp.lightSource = signLight;

            // ---- display windows: a shallow lit display behind the glass (curtains, a little candlelit table): WIN-2
            float bayDepth = meta.TryGetValue("bay_depth", out var bd) ? (float)(double)bd : 0.6f;
            var bz = meta.TryGetValue("bay_z", out var bzo) ? ((List<object>)bzo).Select(v => (float)(double)v).ToArray() : new[] { 0.55f, 2.95f };
            var bays = meta.TryGetValue("bays", out var bo) ? ((List<object>)bo).Cast<List<object>>().Select(p => new Vector2((float)(double)p[0], (float)(double)p[1])).ToList() : new List<Vector2>();
            var disp = new MB(); var dispGlass = new MB(); var dispLit = new MB(); var dispBulbs = new MB();
            foreach (var bay in bays)
            {
                float x0 = bay.x, x1 = bay.y, cx = (x0 + x1) / 2, ww = x1 - x0, y0 = bz[0], y1 = bz[1], zb = -bayDepth;
                Color wall = H("#F1DEC0");
                disp.Box(new Vector3(cx, (y0 + y1) / 2, zb + 0.02f), new Vector3(ww, y1 - y0, 0.03f), wall);
                disp.Box(new Vector3(cx, y0 + 0.28f, zb + 0.04f), new Vector3(ww, 0.5f, 0.02f), H("#7B4B2C"));
                disp.Box(new Vector3(cx, y0 + 0.01f, zb / 2), new Vector3(ww, 0.02f, -zb), H("#9A6440"));
                disp.Box(new Vector3(cx, y1 - 0.01f, zb / 2), new Vector3(ww, 0.02f, -zb), H("#E9D7B8"));
                foreach (var ex in new[] { x0 + 0.01f, x1 - 0.01f }) disp.Box(new Vector3(ex, (y0 + y1) / 2, zb / 2), new Vector3(0.02f, y1 - y0, -zb), wall * 0.95f);
                // curtains drawn back to each side, a navy valance with a gold edge
                foreach (var side in new[] { -1f, 1f })
                {
                    float edge = side < 0 ? x0 + 0.04f : x1 - 0.04f;
                    for (int k = 0; k < 4; k++)
                    {
                        float x = edge - side * (0.05f + k * 0.085f);
                        disp.Box(new Vector3(x, (y0 + y1) / 2 + 0.05f, -0.16f - (k % 2) * 0.03f), new Vector3(0.09f, y1 - y0 - 0.12f, 0.04f), H(k % 2 == 0 ? "#F6EBD8" : "#EADBC1"));
                    }
                    disp.Sphere(new Vector3(edge - side * 0.2f, y0 + 1.0f, -0.12f), 0.035f, H("#D9A441"), 8);
                }
                disp.Box(new Vector3(cx, y1 - 0.13f, -0.1f), new Vector3(ww - 0.04f, 0.2f, 0.06f), H("#2E3A66"));
                disp.Box(new Vector3(cx, y1 - 0.235f, -0.07f), new Vector3(ww - 0.04f, 0.02f, 0.02f), H("#D9A441"));
                // the bistro table, candle, glasses and a bottle
                var tc = new Vector3(cx, y0 + 0.02f, -0.34f);
                disp.Cyl(tc, 0.14f, 0.02f, H("#3A2A20"), 12); disp.Cyl(tc, 0.025f, 0.66f, H("#3A2A20"), 8);
                disp.Cyl(tc + Vector3.up * 0.42f, 0.25f, 0.27f, H("#F6EEDF") * 0.97f, 20, null, 0.23f);
                disp.Cyl(tc + Vector3.up * 0.68f, 0.235f, 0.02f, H("#F6EEDF"), 20);
                CandleLantern(disp, dispLit, tc + Vector3.up * 0.7f, 0.9f);
                foreach (var gx in new[] { -0.12f, 0.12f })
                {
                    var g = tc + new Vector3(gx, 0.7f, 0.08f);
                    dispGlass.Cyl(g, 0.03f, 0.005f, Color.white, 10); dispGlass.Cyl(g, 0.006f, 0.09f, Color.white, 6); dispGlass.Cyl(g + Vector3.up * 0.09f, 0.028f, 0.075f, Color.white, 12, null, 0.04f);
                }
                Bottle(disp, tc + new Vector3(0.1f, 0.7f, -0.1f), H("#3E6B3A"), 0.26f, 0.032f);
                // fairy lights along the top
                for (int k = 0; k <= 8; k++)
                {
                    float u = k / 8f, x = Mathf.Lerp(x0 + 0.12f, x1 - 0.12f, u), y = y1 - 0.3f - 0.14f * 4 * u * (1 - u);
                    dispBulbs.Sphere(new Vector3(x, y, -0.4f), 0.028f, Color.white, 6);
                    if (k < 8) { float u2 = (k + 1) / 8f; Tube(disp, new Vector3(x, y + 0.02f, -0.4f), new Vector3(Mathf.Lerp(x0 + 0.12f, x1 - 0.12f, u2), y1 - 0.3f - 0.14f * 4 * u2 * (1 - u2) + 0.02f, -0.4f), 0.006f); }
                }
                RLight(front, "Display light", W(cx, y1 - 0.5f, -0.3f), new Color(1f, 0.78f, 0.5f), 2.2f, 0.9f, false);
                candles.Add(Card(front, "Display candle glow", W(cx, y0 + 0.82f, -0.3f), fwd, Vector3.up, 0.6f, 0.6f, restHalo));
            }
            Emit(disp, "Display windows", front, FB);
            if (restClear) Emit(dispGlass, "Display glasses", front, FB, restClear, false);
            Emit(dispLit, "Display candles", front, FB, restCandle, false);
            Emit(dispBulbs, "Display fairy lights", front, FB, glow, false);

            // ---- on the pavement: barrels, A-frames, floor lanterns, the doormat
            var street = new MB(); var streetLit = new MB();
            foreach (var ex in new[] { -1f, 1f })
            {
                var at = new Vector3(ex * 3.0f, G(ex * 3.0f, 0.5f), 0.5f);
                Barrel(street, at);
                Wall(front, FB, at + Vector3.up * 0.48f, new Vector3(0.78f, 0.96f, 0.78f), "Barrel");
                if (ex < 0)
                {
                    Bottle(street, at + new Vector3(-0.12f, 0.95f, 0.04f), H("#3E6B3A")); Bottle(street, at + new Vector3(0.0f, 0.95f, -0.1f), H("#5A1E2A"));
                    CandleLantern(street, streetLit, at + new Vector3(0.14f, 0.95f, 0.08f), 1.4f);
                }
                else PottedPlant(street, at + Vector3.up * 0.95f, 0.75f, 41);
                // a floor lantern between the A-frame and the barrel
                var lp = new Vector3(ex * 2.3f, G(ex * 2.3f, 0.35f), 0.35f);
                street.Box(lp + Vector3.up * 0.02f, new Vector3(0.26f, 0.04f, 0.26f), H("#2B2B33"));
                foreach (var cx in new[] { -0.11f, 0.11f }) foreach (var cz in new[] { -0.11f, 0.11f })
                        street.Box(lp + new Vector3(cx, 0.22f, cz), new Vector3(0.03f, 0.4f, 0.03f), H("#2B2B33"));
                street.Box(lp + Vector3.up * 0.43f, new Vector3(0.3f, 0.04f, 0.3f), H("#2B2B33"));
                street.Cyl(lp + Vector3.up * 0.45f, 0.12f, 0.1f, H("#2B2B33"), 4, Quaternion.Euler(0, 45, 0), 0.02f);
                streetLit.Cyl(lp + Vector3.up * 0.1f, 0.05f, 0.2f, Color.white, 10);
                Wall(front, FB, lp + Vector3.up * 0.25f, new Vector3(0.3f, 0.5f, 0.3f), "Lantern");
            }
            // doormat
            float mg = G(0, 0.55f);
            street.Box(new Vector3(0, mg + 0.008f, 0.6f), new Vector3(1.7f, 0.016f, 0.8f), H("#6E4A2E"));
            street.Box(new Vector3(0, mg + 0.014f, 0.6f), new Vector3(1.52f, 0.016f, 0.64f), H("#B98A55"));
            // the chalk menu A-frame (right of the door)
            var menuAt = new Vector3(1.78f, G(1.78f, 0.75f), 0.75f); var mq = Quaternion.Euler(0, -12, 0);
            var aframe = new MB(); Color oak2 = H("#C46A2B");
            foreach (var ex in new[] { -0.36f, 0.36f })
            {
                aframe.Box(menuAt + mq * new Vector3(ex, 0.56f, 0.12f), new Vector3(0.06f, 1.14f, 0.05f), oak2, mq * Quaternion.Euler(-12, 0, 0));
                aframe.Box(menuAt + mq * new Vector3(ex, 0.54f, -0.12f), new Vector3(0.05f, 1.1f, 0.04f), oak2 * 0.85f, mq * Quaternion.Euler(12, 0, 0));
            }
            aframe.Box(menuAt + mq * new Vector3(0, 1.06f, 0.0f), new Vector3(0.78f, 0.07f, 0.06f), oak2, mq);
            aframe.Box(menuAt + mq * new Vector3(0, 0.25f, 0.075f), new Vector3(0.72f, 0.05f, 0.04f), oak2, mq * Quaternion.Euler(-12, 0, 0));
            aframe.Box(menuAt + mq * new Vector3(0, 0.62f, 0.09f), new Vector3(0.66f, 0.76f, 0.02f), H("#2E3330"), mq * Quaternion.Euler(-12, 0, 0));
            Emit(aframe, "Menu A-frame", front, FB);
            var boardRot = FB.rotation * mq * Quaternion.Euler(-12, 0, 0);
            var boardN = boardRot * Vector3.forward;
            var board = Card(front, "Menu board", FB.MultiplyPoint3x4(menuAt + mq * new Vector3(0, 0.62f, 0.09f)) + boardN * 0.012f, boardN, boardRot * Vector3.up, 0.54f, 0.72f, restBoardMenu);
            board.shadowCastingMode = ShadowCastingMode.On; board.receiveShadows = true;
            Wall(front, FB, menuAt + Vector3.up * 0.55f, new Vector3(0.82f, 1.1f, 0.4f), "Menu A-frame");
            // the Meshy dancing-couple A-frame (left of the door)
            var signAt = new Vector3(-1.78f, G(-1.78f, 0.75f), 0.75f);
            var dsign = RModel("rest_dance_sign", front, W(signAt.x, signAt.y, signAt.z), FB.rotation * Quaternion.Euler(0, 12, 0), 1f, true, 0.9f);
            if (dsign) dsign.name = "Dancing couple sign";
            Emit(street, "Street dressing", front, FB);
            Emit(streetLit, "Street lantern glow", front, FB, restCandle, false);

            // ---- the door, the badge
            var door = b.TransformPoint(new Vector3(0, 0, 0.07f)); door.y = SidneyCozyTownGround(door.x, door.z);
            outside = Spot(front, "Outside " + RestRootName, door + fwd * 1.7f + Vector3.up * 0.05f, Quaternion.LookRotation(fwd).eulerAngles.y);
            Door(front, door + fwd * 0.55f + Vector3.up * 1.0f, RestRootName, "Go inside", arrive, true, 2.2f);
            Marker(front, door + Vector3.up * 3.0f + fwd * 2.5f, SidStore.Kind.Shop);
            var fx = front.gameObject.AddComponent<SidRestaurantLights>(); fx.candles = candles.Where(r => r).ToArray();
            RestLog.Add("street front: sign, display bays " + bays.Count + ", barrels 2, A-frames 2 (dancing couple, menu), lanterns 2");
        }

        // ------------------------------------------------------------------ the room
        static Room RestaurantRoom(Transform root, Vector3 above, float yaw, out Transform arrive, out Transform roomRoot)
        {
            roomRoot = new GameObject("Room").transform; roomRoot.SetParent(root); roomRoot.gameObject.AddComponent<SidRoom>();
            var r = new Room { frame = Matrix4x4.TRS(new Vector3(above.x, RestRoomY, above.z), Quaternion.Euler(0, yaw, 0), Vector3.one), hw = RestHW, hd = RestHD, height = RestH, doorX = 0 };
            roomRoot.position = r.frame.GetColumn(3); roomRoot.rotation = r.frame.rotation;
            RestShell(roomRoot, r);
            arrive = Spot(roomRoot, "Arrive", r.L(0, 0.05f, r.hd - 1.7f), r.Yaw(180));
            FurnishRestaurant(roomRoot, r);
            return r;
        }

        /// <summary>Walls (cream plaster over a dark wood wainscot, wood pilasters), a plank floor, a beamed ceiling, the
        /// front wall with the door and two windows where the facade has its display windows.  Its own mesh name, so the
        /// shop interior pass (SidneyInteriorPolish, which rewrites "Shell") leaves it alone.</summary>
        static void RestShell(Transform parent, Room r)
        {
            float hw = r.hw, hd = r.hd, h = r.height, t = 0.14f;
            var F = r.frame;
            // collision: floor, ceiling, four walls
            Wall(parent, F, new Vector3(0, -0.06f, 0), new Vector3(hw * 2 + t * 2, 0.12f, hd * 2 + t * 2), "Floor");
            Wall(parent, F, new Vector3(0, h + 0.06f, 0), new Vector3(hw * 2 + t * 2, 0.12f, hd * 2 + t * 2), "Ceiling");
            foreach (var sx in new[] { -1f, 1f }) Wall(parent, F, new Vector3(sx * (hw + t / 2), h / 2, 0), new Vector3(t, h, hd * 2));
            foreach (var sz in new[] { -1f, 1f }) Wall(parent, F, new Vector3(0, h / 2, sz * (hd + t / 2)), new Vector3(hw * 2 + t * 2, h, t));
            var mb = new MB(); var rr = new System.Random(31);
            Color plaster = H("#EEDCBF"), wains = H("#7B4B2C"), panel = H("#8A5734"), rail = H("#5E3820"), ceiling = H("#F4E5CB"), beam = H("#7A4A2B");
            // floor planks
            mb.Box(new Vector3(0, -0.075f, 0), new Vector3(hw * 2, 0.03f, hd * 2), H("#5E3A22"));
            const float pw = 0.2f;
            for (float x = -hw; x < hw - 0.01f; x += pw)
            {
                float z = -hd + (float)rr.NextDouble() * 0.8f;
                mb.Box(new Vector3(x + pw / 2, -0.03f, (-hd + z) / 2), new Vector3(pw - 0.008f, 0.06f, z + hd - 0.008f), H(PlankCols[rr.Next(PlankCols.Length)]));
                while (z < hd)
                {
                    float len = Mathf.Min(hd - z, 1.2f + (float)rr.NextDouble() * 1.6f);
                    mb.Box(new Vector3(x + pw / 2, -0.03f, z + len / 2), new Vector3(pw - 0.008f, 0.06f, len - 0.008f), H(PlankCols[rr.Next(PlankCols.Length)]) * (0.94f + 0.08f * (float)rr.NextDouble()));
                    z += len;
                }
            }
            // a wall: plaster, wainscot with raised panels, chair rail, skirting, crown (u along the wall, inner face at d)
            void WallRun(Func<float, float, Vector3> P, Quaternion q, float u0, float u1, bool panels = true)
            {
                float len = u1 - u0, uc = (u0 + u1) / 2;
                if (len < 0.02f) return;
                mb.Box(P(uc, h / 2) + q * new Vector3(0, 0, -t / 2), new Vector3(len, h, t), plaster, q);
                mb.Box(P(uc, 0.56f) + q * new Vector3(0, 0, 0.012f), new Vector3(len, 1.12f, 0.025f), wains, q);
                if (panels)
                    for (float u = u0 + 0.12f; u + 0.66f < u1 - 0.05f; u += 0.82f)
                        mb.Box(P(u + 0.33f, 0.6f) + q * new Vector3(0, 0, 0.03f), new Vector3(0.62f, 0.62f, 0.014f), panel, q);
                mb.Box(P(uc, 1.15f) + q * new Vector3(0, 0, 0.035f), new Vector3(len, 0.07f, 0.05f), rail, q);
                mb.Box(P(uc, 0.07f) + q * new Vector3(0, 0, 0.035f), new Vector3(len, 0.14f, 0.05f), rail, q);
                mb.Box(P(uc, h - 0.08f) + q * new Vector3(0, 0, 0.045f), new Vector3(len, 0.16f, 0.07f), beam, q);
            }
            // side walls (inner face x = ±hw, facing in) and the back wall
            foreach (var sx in new[] { -1f, 1f })
            {
                var q = Quaternion.LookRotation(new Vector3(-sx, 0, 0));
                WallRun((u, y) => new Vector3(sx * hw, y, u), q, -hd, hd);
                for (float z = -hd + 1.5f; z < hd - 0.5f; z += 3.0f)        // wood pilasters
                {
                    mb.Box(new Vector3(sx * (hw - 0.04f), h / 2, z), new Vector3(0.09f, h, 0.32f), panel);
                    mb.Box(new Vector3(sx * (hw - 0.07f), h - 0.32f, z), new Vector3(0.12f, 0.12f, 0.42f), beam);
                    mb.Box(new Vector3(sx * (hw - 0.07f), 0.16f, z), new Vector3(0.12f, 0.32f, 0.4f), beam);
                }
            }
            WallRun((u, y) => new Vector3(u, y, -hd), Quaternion.LookRotation(Vector3.forward), -hw, hw);
            // front wall (facing back into the room), broken round the door and the two windows
            var fq = Quaternion.LookRotation(Vector3.back);
            float dw = 1.0f, wx0 = 1.45f, wx1 = 3.55f, wy0 = 0.55f, wy1 = 2.95f, dy = 3.1f;
            Vector3 FP(float u, float y) => new Vector3(u, y, hd);
            foreach (var (u0, u1) in new[] { (-hw, -wx1), (-wx0, -dw), (dw, wx0), (wx1, hw) }) WallRun(FP, fq, u0, u1, u1 - u0 > 0.9f);
            void Patch(float u0, float u1, float y0, float y1, bool wood)
            {
                mb.Box(FP((u0 + u1) / 2, (y0 + y1) / 2) + new Vector3(0, 0, t / 2), new Vector3(u1 - u0, y1 - y0, t), wood ? wains : plaster);
                if (!wood && y1 >= h - 0.01f) mb.Box(FP((u0 + u1) / 2, h - 0.08f) + new Vector3(0, 0, -0.045f), new Vector3(u1 - u0, 0.16f, 0.07f), beam);
            }
            foreach (var s in new[] { -1f, 1f })
            {
                float a = s < 0 ? -wx1 : wx0, bb = s < 0 ? -wx0 : wx1;
                Patch(a, bb, 0, wy0, true); Patch(a, bb, wy1, h, false);
            }
            Patch(-dw, dw, dy, h, false);
            // ceiling and beams (a coffered grid)
            mb.Box(new Vector3(0, h + 0.06f, 0), new Vector3(hw * 2 + t * 2, 0.12f, hd * 2 + t * 2), ceiling);
            for (float z = -hd + 1.35f; z < hd - 0.5f; z += 2.7f) mb.Box(new Vector3(0, h - 0.13f, z), new Vector3(hw * 2, 0.26f, 0.24f), beam);
            for (float x = -6f; x <= 6.01f; x += 3f) mb.Box(new Vector3(x, h - 0.09f, 0), new Vector3(0.18f, 0.18f, hd * 2), beam * 1.08f);
            Emit(mb, "Restaurant shell", parent, F);
            // the front windows (they line up with the facade's two display windows) and the inside of the door
            var win = new MB(); var view = new MB();
            Color frame = H("#7A4A2B"), cream = H("#F2E4CC");
            foreach (var s in new[] { -1f, 1f })
            {
                float cx = s * (wx0 + wx1) / 2, ww = wx1 - wx0;
                view.Box(new Vector3(cx, (wy0 + wy1) / 2, hd + 0.03f), new Vector3(ww, wy1 - wy0, 0.01f), Color.white);
                win.Box(new Vector3(cx, wy0 - 0.05f, hd - 0.1f), new Vector3(ww + 0.3f, 0.08f, 0.26f), cream);                     // sill
                win.Box(new Vector3(cx, wy1 + 0.07f, hd - 0.04f), new Vector3(ww + 0.3f, 0.14f, 0.1f), cream);
                foreach (var ex in new[] { -1f, 1f }) win.Box(new Vector3(cx + ex * (ww / 2 + 0.07f), (wy0 + wy1) / 2, hd - 0.04f), new Vector3(0.14f, wy1 - wy0, 0.1f), cream);
                for (int k = 1; k < 3; k++)
                {
                    win.Box(new Vector3(cx - ww / 2 + k * ww / 3, (wy0 + wy1) / 2, hd + 0.01f), new Vector3(0.05f, wy1 - wy0, 0.05f), frame);
                    win.Box(new Vector3(cx, wy0 + k * (wy1 - wy0) / 3, hd + 0.01f), new Vector3(ww, 0.05f, 0.05f), frame);
                }
                // curtains: sheer cream drapes tied back, a teal valance
                foreach (var side in new[] { -1f, 1f })
                {
                    float edge = cx + side * (ww / 2 + 0.12f);
                    for (int k = 0; k < 5; k++)
                        win.Box(new Vector3(edge - side * k * 0.08f, (wy0 + wy1 + 0.6f) / 2, hd - 0.14f - (k % 2) * 0.03f), new Vector3(0.09f, wy1 - wy0 + 0.6f, 0.04f), H(k % 2 == 0 ? "#F6EBD8" : "#E9D9BD"));
                    win.Sphere(new Vector3(edge - side * 0.18f, 1.35f, hd - 0.18f), 0.04f, H("#D9A441"), 8);
                }
                win.Box(new Vector3(cx, wy1 + 0.38f, hd - 0.16f), new Vector3(ww + 0.9f, 0.32f, 0.08f), H("#2F5E66"));
                win.Box(new Vector3(cx, wy1 + 0.21f, hd - 0.13f), new Vector3(ww + 0.9f, 0.03f, 0.03f), H("#D9A441"));
            }
            // the door: a wood double door with glass, an arched cream surround, brass handles
            Color dwood = H("#8A5534");
            foreach (var s in new[] { -1f, 1f })
            {
                win.Box(new Vector3(s * 0.45f, 1.45f, hd - 0.02f), new Vector3(0.86f, 2.9f, 0.06f), dwood);
                view.Box(new Vector3(s * 0.45f, 1.95f, hd - 0.055f), new Vector3(0.5f, 1.2f, 0.01f), Color.white);
                win.Box(new Vector3(s * 0.45f, 0.62f, hd - 0.06f), new Vector3(0.56f, 0.7f, 0.02f), dwood * 1.1f);
                win.Box(new Vector3(s * 0.12f, 1.25f, hd - 0.1f), new Vector3(0.03f, 0.42f, 0.04f), H("#E2B95A"));
                win.Box(new Vector3(s * (dw + 0.1f), 1.55f, hd - 0.05f), new Vector3(0.22f, 3.1f, 0.12f), cream);
            }
            win.Box(new Vector3(0, dy + 0.08f, hd - 0.05f), new Vector3(dw * 2 + 0.42f, 0.18f, 0.12f), cream);
            win.Box(new Vector3(0, dy + 0.24f, hd - 0.06f), new Vector3(0.3f, 0.32f, 0.14f), cream);
            Emit(win, "Front windows and door", parent, F);
            Emit(view, "Window view", parent, F, restWindow, false);
        }

        static void FurnishRestaurant(Transform parent, Room r)
        {
            float hw = r.hw, hd = r.hd, h = r.height;
            var F = r.frame; var rot = F.rotation;
            Vector3 Wd(float x, float y, float z) => F.MultiplyPoint3x4(new Vector3(x, y, z));
            Vector3 Dir(Vector3 local) => rot * local;
            var mb = new MB(); var glassMb = new MB(); var lit = new MB(); var bulbs = new MB();
            var candles = new List<Renderer>(); var warm = new List<Light>(); var beat = new List<Renderer>();
            var chairSeats = new List<SidInteractable>(); var stoolSeats = new List<SidInteractable>();
            float chairTop = PropF("rest_dining_chair", "seat_top", 0.495f), stoolTop = PropF("rest_bar_stool", "seat_top", 0.76f);
            Color brass = H("#C99A43"), dark = H("#2B2B33"), wood = H("#8A5634"), woodDark = H("#5E3820");

            // ================= the dining room: seven round tables, four teal chairs each
            var tables = new[] { new Vector3(7.0f, 0, 0.3f), new Vector3(3.9f, 0, 0.3f), new Vector3(7.0f, 0, 3.6f), new Vector3(3.9f, 0, 3.6f),
                                 new Vector3(-7.55f, 0, -1.2f), new Vector3(-7.55f, 0, 2.2f), new Vector3(-3.4f, 0, 4.0f) };
            var tableSeats = new List<SidInteractable>[tables.Length];
            for (int ti = 0; ti < tables.Length; ti++)
            {
                var tc = tables[ti]; tableSeats[ti] = new List<SidInteractable>();
                DiningTable(mb, tc);
                Wall(parent, F, tc + Vector3.up * 0.4f, new Vector3(1.2f, 0.8f, 1.2f), "Table");
                CandleLantern(mb, lit, tc + Vector3.up * 0.766f);
                candles.Add(Card(parent, "Candle glow", Wd(tc.x, 0.9f, tc.z), Dir(Vector3.up), Dir(Vector3.forward), 0.7f, 0.7f, restHalo));
                mb.Cyl(tc + new Vector3(0.1f, 0.766f, 0.12f), 0.016f, 0.07f, H("#F4F1EA"), 8); mb.Cyl(tc + new Vector3(0.14f, 0.766f, 0.1f), 0.016f, 0.07f, H("#3B3B44"), 8);
                for (int k = 0; k < 4; k++)
                {
                    float a = (45 + 90 * k) * Mathf.Deg2Rad;
                    var dir = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
                    PlaceSetting(mb, glassMb, tc, dir);
                    var cp = tc + dir * 0.86f; var face = rot * Quaternion.LookRotation(-dir);
                    var chair = RModel("rest_dining_chair", parent, Wd(cp.x, 0, cp.z), face, 1f, true, 0.8f);
                    if (chair) chair.name = "Dining chair " + (ti + 1) + "." + (k + 1);
                    var seat = RSeat(parent, Wd(cp.x, 0, cp.z) - Dir(dir) * 0.04f, face, "Dining chair", chairTop, 0.95f);
                    chairSeats.Add(seat); tableSeats[ti].Add(seat);
                }
            }

            // ================= the bar: the curved counter, six stools, the back bar
            var barC = new Vector3(4.4f, 0, -3.85f);
            var counter = RModel("rest_bar_counter", parent, Wd(barC.x, 0, barC.z), rot, 1f, true);
            if (counter) counter.name = "Bar counter";
            for (int k = 0; k < 6; k++)
            {
                var sp = new Vector3(barC.x + (k - 2.5f) * 0.62f, 0, barC.z + 0.64f + 0.33f);
                var st = RModel("rest_bar_stool", parent, Wd(sp.x, 0, sp.z), rot * Quaternion.Euler(0, 180, 0), 1f, true, 0.8f);
                if (st) st.name = "Bar stool " + (k + 1);
                stoolSeats.Add(RSeat(parent, Wd(sp.x, 0, sp.z), rot * Quaternion.Euler(0, 180, 0), "Bar stool", stoolTop, 0.85f));
            }
            // on the counter: two brass taps, a bowl of lemons, the till, glasses
            foreach (var dx in new[] { -0.35f, 0.35f })
            {
                var tp = barC + new Vector3(dx, 1.1f, -0.42f);
                mb.Cyl(tp, 0.05f, 0.04f, brass, 12); mb.Cyl(tp + Vector3.up * 0.04f, 0.022f, 0.32f, brass, 10);
                mb.Box(tp + new Vector3(0, 0.33f, 0.05f), new Vector3(0.05f, 0.04f, 0.14f), brass);
                mb.Cyl(tp + new Vector3(0, 0.36f, 0.0f), 0.018f, 0.16f, H("#F2E6CC"), 8);
                mb.Box(tp + new Vector3(0, 0.25f, 0.11f), new Vector3(0.03f, 0.08f, 0.03f), brass);
            }
            var bowl = barC + new Vector3(-1.55f, 1.1f, 0.05f);
            mb.Cyl(bowl, 0.06f, 0.02f, H("#2F5E66"), 14); mb.Cyl(bowl + Vector3.up * 0.02f, 0.16f, 0.07f, H("#2F5E66"), 16, null, 0.18f);
            for (int k = 0; k < 6; k++) mb.Sphere(bowl + new Vector3(Mathf.Cos(k * 1.05f) * 0.08f, 0.1f + (k % 2) * 0.03f, Mathf.Sin(k * 1.05f) * 0.08f), 0.05f, H("#F4D23C"), 8, new Vector3(1, 0.9f, 1.25f));
            Register(mb, barC + new Vector3(1.5f, 1.1f, -0.25f), Quaternion.Euler(0, 180, 0));
            foreach (var gx in new[] { -0.9f, -0.75f, 0.85f, 1.0f })
            {
                var g = barC + new Vector3(gx, 1.1f, 0.18f);
                glassMb.Cyl(g, 0.032f, 0.005f, Color.white, 10); glassMb.Cyl(g, 0.006f, 0.1f, Color.white, 6); glassMb.Cyl(g + Vector3.up * 0.1f, 0.03f, 0.08f, Color.white, 12, null, 0.042f);
            }
            CandleLantern(mb, lit, barC + new Vector3(0, 1.1f, 0.2f));
            candles.Add(Card(parent, "Candle glow", Wd(barC.x, 1.25f, barC.z + 0.2f), Dir(Vector3.up), Dir(Vector3.forward), 0.6f, 0.6f, restHalo));
            // the back bar: a cabinet, a mirrored back, three shelves of bottles, a glass rack, a cornice of little lights
            float bbx = 4.5f, bbw = 4.6f, bbz = -hd;
            mb.Box(new Vector3(bbx, 0.47f, bbz + 0.28f), new Vector3(bbw, 0.94f, 0.56f), H("#6E4129"));
            mb.Box(new Vector3(bbx, 0.96f, bbz + 0.29f), new Vector3(bbw + 0.06f, 0.05f, 0.6f), H("#C9935C"));
            for (float x = bbx - bbw / 2 + 0.35f; x < bbx + bbw / 2 - 0.2f; x += 0.58f)
            {
                mb.Box(new Vector3(x, 0.47f, bbz + 0.565f), new Vector3(0.5f, 0.72f, 0.02f), H("#7E4C30"));
                mb.Sphere(new Vector3(x + 0.18f, 0.6f, bbz + 0.58f), 0.02f, brass, 6);
            }
            Wall(parent, F, new Vector3(bbx, 0.48f, bbz + 0.28f), new Vector3(bbw, 0.96f, 0.56f), "Back bar");
            mb.Box(new Vector3(bbx, 1.75f, bbz + 0.03f), new Vector3(bbw - 0.3f, 1.55f, 0.03f), H("#B9C9CC"));                      // mirror
            foreach (var ex in new[] { -1f, 1f }) mb.Box(new Vector3(bbx + ex * (bbw / 2 - 0.08f), 1.85f, bbz + 0.18f), new Vector3(0.14f, 1.8f, 0.34f), wood);
            mb.Box(new Vector3(bbx, 2.82f, bbz + 0.2f), new Vector3(bbw + 0.1f, 0.18f, 0.4f), woodDark);                              // cornice
            mb.Box(new Vector3(bbx, 2.95f, bbz + 0.2f), new Vector3(bbw + 0.2f, 0.08f, 0.46f), wood);
            for (float x = bbx - bbw / 2 + 0.4f; x < bbx + bbw / 2 - 0.3f; x += 0.55f) bulbs.Sphere(new Vector3(x, 2.71f, bbz + 0.3f), 0.035f, Color.white, 6);
            var shelfR = new System.Random(5);
            foreach (var sy in new[] { 1.28f, 1.72f, 2.16f })
            {
                mb.Box(new Vector3(bbx, sy, bbz + 0.17f), new Vector3(bbw - 0.3f, 0.04f, 0.3f), wood);
                for (float x = bbx - bbw / 2 + 0.28f; x < bbx + bbw / 2 - 0.25f; x += 0.1f + (float)shelfR.NextDouble() * 0.04f)
                {
                    if (shelfR.NextDouble() < 0.1) { x += 0.08f; continue; }
                    float bh = 0.22f + (float)shelfR.NextDouble() * 0.1f;
                    Bottle(mb, new Vector3(x, sy + 0.02f, bbz + 0.16f), H(BottleCols[shelfR.Next(BottleCols.Length)]), bh, 0.032f + (float)shelfR.NextDouble() * 0.008f);
                }
                // a warm strip under each shelf
                bulbs.Box(new Vector3(bbx, sy - 0.03f, bbz + 0.25f), new Vector3(bbw - 0.4f, 0.012f, 0.02f), Color.white);
            }
            // the hanging glass rack under the cornice
            mb.Box(new Vector3(bbx - 0.9f, 2.58f, bbz + 0.3f), new Vector3(1.9f, 0.03f, 0.3f), wood);
            for (float x = bbx - 1.75f; x < bbx - 0.05f; x += 0.16f)
                foreach (var gz in new[] { 0.22f, 0.38f })
                {
                    var g = new Vector3(x, 2.56f, bbz + gz);
                    glassMb.Cyl(g + Vector3.down * 0.09f, 0.042f, 0.08f, Color.white, 10, null, 0.03f); glassMb.Cyl(g + Vector3.down * 0.01f, 0.006f, 0.01f, Color.white, 6);
                    glassMb.Cyl(g + Vector3.down * 0.18f, 0.006f, 0.09f, Color.white, 6);
                }
            // espresso machine and plants on the back bar
            var esp = new Vector3(bbx + 1.6f, 0.985f, bbz + 0.3f);
            mb.Box(esp + Vector3.up * 0.2f, new Vector3(0.5f, 0.4f, 0.36f), H("#C9CCD1")); mb.Box(esp + new Vector3(0, 0.42f, 0), new Vector3(0.52f, 0.04f, 0.38f), H("#8D9298"));
            mb.Cyl(esp + new Vector3(-0.1f, 0.12f, 0.2f), 0.03f, 0.06f, dark, 8); mb.Cyl(esp + new Vector3(0.1f, 0.12f, 0.2f), 0.03f, 0.06f, dark, 8);
            Hydrangea(mb, new Vector3(bbx - bbw / 2 + 0.3f, 2.99f, bbz + 0.2f), 0.55f, 61);
            Hydrangea(mb, new Vector3(bbx + bbw / 2 - 0.3f, 2.99f, bbz + 0.2f), 0.55f, 62);
            beat.Add(Card(parent, "Back bar glow", Wd(bbx, 1.8f, bbz + 0.05f), Dir(Vector3.forward), Dir(Vector3.up), bbw * 0.9f, 1.7f, restHalo));
            warm.Add(RLight(parent, "Back bar light", Wd(bbx, 2.2f, bbz + 1.0f), new Color(1f, 0.72f, 0.42f), 4.5f, 1.1f, true));
            warm.Add(RLight(parent, "Bar counter glow", Wd(barC.x, 0.35f, barC.z + 1.1f), new Color(1f, 0.66f, 0.3f), 2.4f, 0.8f, false));
            // the order point at the end of the bar nearest the room
            var orderGo = new GameObject("Counter " + RestRootName); orderGo.transform.SetParent(parent, false); orderGo.transform.position = Wd(barC.x - 2.35f, 1.0f, barC.z + 0.35f);
            var order = orderGo.AddComponent<SidInteractable>(); order.kind = SidKind.Shop; order.id = SidRestaurant.StoreId; order.label = RestRootName; order.verb = "Order"; order.radius = 1.6f;
            RExtra(parent, "folk_11", Wd(bbx - 0.4f, 0, barC.z - 1.15f), rot, work: true);

            // ================= the stage: a raised platform with a rounded front, curtains, a lighting rig, the instruments
            float scx = -5.25f, shw = 3.7f, sBack = -hd, sFront = -4.45f, bulge = 0.55f; int slices = 22;
            var stage = new MB(); var trim = new MB();
            for (int k = 0; k < slices; k++)
            {
                float x0 = scx - shw + k * 2 * shw / slices, x1 = x0 + 2 * shw / slices, xm = (x0 + x1) / 2;
                float zf = sFront + bulge * Mathf.Sqrt(Mathf.Max(0, 1 - Mathf.Pow((xm - scx) / shw, 2)));
                stage.Box(new Vector3(xm, StageTop / 2 - 0.01f, (sBack + zf) / 2), new Vector3(x1 - x0 + 0.004f, StageTop - 0.02f, zf - sBack), H("#5C3520"));
                stage.Box(new Vector3(xm, StageTop - 0.01f, (sBack + zf) / 2 - 0.02f), new Vector3(x1 - x0 + 0.004f, 0.02f, zf - sBack - 0.04f), H(k % 2 == 0 ? "#A86B3F" : "#B07447"));
                trim.Box(new Vector3(xm, StageTop - 0.005f, zf - 0.02f), new Vector3(x1 - x0 + 0.01f, 0.03f, 0.05f), brass);
                trim.Box(new Vector3(xm, 0.03f, zf + 0.01f), new Vector3(x1 - x0 + 0.01f, 0.06f, 0.03f), H("#3E2416"));
            }
            Wall(parent, F, new Vector3(scx, StageTop / 2, (sBack + sFront) / 2), new Vector3(2 * shw, StageTop, sFront - sBack), "Stage");
            Wall(parent, F, new Vector3(scx, StageTop / 2, sFront + bulge * 0.42f), new Vector3(2 * shw * 0.78f, StageTop, bulge * 0.84f), "Stage front");
            // steps up at the end nearest the bar (three 0.11 m risers, under the interior step height)
            float stx = scx + shw;
            for (int k = 0; k < 2; k++)
            {
                float top = StageTop - 0.11f * (k + 1), x0 = stx + k * 0.34f, x1 = x0 + 0.34f;
                stage.Box(new Vector3((x0 + x1) / 2, top / 2, -5.45f), new Vector3(0.34f, top, 1.2f), H("#5C3520"));
                stage.Box(new Vector3((x0 + x1) / 2, top - 0.01f, -5.45f), new Vector3(0.34f, 0.02f, 1.2f), H("#A86B3F"));
                trim.Box(new Vector3(x1 - 0.015f, top - 0.005f, -5.45f), new Vector3(0.03f, 0.03f, 1.2f), brass);
                Wall(parent, F, new Vector3((x0 + x1) / 2, top / 2, -5.45f), new Vector3(0.34f, top, 1.2f), "Stage step");
            }
            Emit(stage, "Stage", parent, F);
            Emit(trim, "Stage trim", parent, F);
            // curtains: deep purple pleats across the back, a valance with a gold fringe, gathered side drapes
            var curtain = new MB(); var cr = new System.Random(8);
            for (float x = scx - shw + 0.1f; x < scx + shw - 0.05f; x += 0.2f)
            {
                bool fold = Mathf.RoundToInt((x - scx) / 0.2f) % 2 == 0;
                curtain.Box(new Vector3(x, (StageTop + h - 0.3f) / 2, sBack + (fold ? 0.16f : 0.1f)), new Vector3(0.21f, h - 0.3f - StageTop, 0.08f),
                    H(fold ? "#4B3383" : "#3A2766") * (0.92f + 0.12f * (float)cr.NextDouble()));
            }
            curtain.Box(new Vector3(scx, h - 0.33f, sBack + 0.3f), new Vector3(2 * shw + 0.2f, 0.52f, 0.12f), H("#2C1E52"));
            for (float x = scx - shw; x < scx + shw; x += 0.4f) curtain.Sphere(new Vector3(x + 0.2f, h - 0.62f, sBack + 0.37f), 0.2f, H("#2C1E52"), 10, new Vector3(1, 0.45f, 0.3f));
            curtain.Box(new Vector3(scx, h - 0.6f, sBack + 0.37f), new Vector3(2 * shw + 0.2f, 0.04f, 0.04f), brass);
            foreach (var ex in new[] { -1f, 1f })
            {
                float x = scx + ex * (shw - 0.3f);
                for (int k = 0; k < 4; k++)
                    curtain.Box(new Vector3(x + ex * (k - 1.5f) * 0.06f, (StageTop + h - 0.3f) / 2, sBack + 0.28f + k * 0.05f), new Vector3(0.12f, h - 0.3f - StageTop, 0.07f), H(k % 2 == 0 ? "#4B3383" : "#3A2766"));
                curtain.Sphere(new Vector3(x, 1.5f, sBack + 0.48f), 0.05f, brass, 8);
            }
            Emit(curtain, "Stage curtains", parent, F);
            beat.Add(Card(parent, "Curtain glow", Wd(scx, 2.4f, sBack + 0.22f), Dir(Vector3.forward), Dir(Vector3.up), 2 * shw, 3.4f, restHaloCool));
            // the drum kit, the guitar on its stand, a speaker, a mic stand, hydrangeas at the ends
            var drums = RModel("rest_drum_kit", parent, Wd(scx + 0.2f, StageTop, -5.6f), rot, 1f, true, 0.85f);
            if (drums) drums.name = "Drum kit";
            var guitar = RModel("rest_guitar", parent, Wd(scx + 2.45f, StageTop, -5.25f), rot * Quaternion.Euler(0, -18, 0), 1f, true, 0.8f);
            if (guitar) guitar.name = "Acoustic guitar";
            var spk = new Vector3(scx - 2.55f, StageTop, -5.1f);
            mb.Box(spk + Vector3.up * 0.47f, new Vector3(0.6f, 0.94f, 0.46f), H("#24242A"));
            mb.Cyl(spk + new Vector3(0, 0.33f, 0.231f), 0.19f, 0.02f, H("#3E3E46"), 18, Quaternion.Euler(90, 0, 0));
            mb.Cyl(spk + new Vector3(0, 0.72f, 0.231f), 0.08f, 0.02f, H("#3E3E46"), 14, Quaternion.Euler(90, 0, 0));
            mb.Cyl(spk + new Vector3(0, 0.33f, 0.24f), 0.07f, 0.02f, H("#1A1A1E"), 12, Quaternion.Euler(90, 0, 0));
            Wall(parent, F, spk + Vector3.up * 0.47f, new Vector3(0.6f, 0.94f, 0.46f), "Speaker");
            var mic = new Vector3(scx + 1.15f, StageTop, -4.75f);
            mb.Cyl(mic, 0.13f, 0.02f, dark, 12); mb.Cyl(mic, 0.012f, 1.42f, dark, 6); mb.Sphere(mic + Vector3.up * 1.48f, 0.045f, H("#9AA0A8"), 8, new Vector3(1, 1.3f, 1));
            Hydrangea(mb, new Vector3(scx - shw + 0.45f, StageTop, -4.55f), 0.95f, 71);
            Hydrangea(mb, new Vector3(scx + shw - 0.45f, StageTop, -4.55f), 0.95f, 72);
            // the lighting rig: a truss across the front, six cans sweeping coloured beams over the stage
            var rigZ = -4.6f; float rigY = h - 0.62f;
            mb.Box(new Vector3(scx, rigY, rigZ), new Vector3(2 * shw - 0.4f, 0.1f, 0.1f), dark);
            mb.Box(new Vector3(scx, rigY - 0.18f, rigZ), new Vector3(2 * shw - 0.4f, 0.05f, 0.05f), dark);
            foreach (var ex in new[] { -1f, 1f }) mb.Cyl(new Vector3(scx + ex * (shw - 0.5f), rigY, rigZ), 0.02f, h - rigY, dark, 6);
            var cans = new List<Transform>(); var beams = new List<Renderer>(); var lenses = new List<Renderer>(); var stageLights = new List<Light>();
            for (int k = 0; k < 6; k++)
            {
                float x = scx - shw + 0.75f + k * (2 * shw - 1.5f) / 5;
                var pos = Wd(x, rigY - 0.12f, rigZ);
                var aim = Wd(scx + (x - scx) * 0.45f, StageTop + 0.6f, -5.7f);
                var pivot = new GameObject("Stage can " + (k + 1)).transform; pivot.SetParent(parent, true);
                pivot.SetPositionAndRotation(pos, Quaternion.LookRotation(aim - pos, Dir(Vector3.up)));
                var can = new MB();
                can.Cyl(new Vector3(0, 0, -0.26f), 0.11f, 0.3f, dark, 14, Quaternion.Euler(90, 0, 0));
                can.Cyl(new Vector3(0, 0, 0.04f), 0.12f, 0.025f, H("#3A3A44"), 14, Quaternion.Euler(90, 0, 0));
                can.Box(new Vector3(0, 0.14f, -0.12f), new Vector3(0.03f, 0.18f, 0.03f), dark);
                Emit(can, "Can body", pivot, Matrix4x4.TRS(pivot.position, pivot.rotation, Vector3.one), null, false);
                var lens = new MB(); lens.Cyl(new Vector3(0, 0, 0.05f), 0.085f, 0.012f, Color.white, 14, Quaternion.Euler(90, 0, 0));
                var lensGo = Emit(lens, "Can lens", pivot, Matrix4x4.TRS(pivot.position, pivot.rotation, Vector3.one), restLensMat, false);
                if (lensGo) lenses.Add(lensGo.GetComponent<Renderer>());
                beams.Add(BeamCone(pivot, Vector3.Distance(pos, aim) * 1.05f, 0.75f));
                cans.Add(pivot);
                if (k == 1 || k == 4)
                {
                    var sl = RLight(pivot, "Stage spot", pos, new Color(0.7f, 0.4f, 1f), 7.5f, 3.2f, true, LightType.Spot);
                    sl.transform.rotation = pivot.rotation; sl.spotAngle = 48; stageLights.Add(sl);
                }
            }
            RLight(parent, "Stage wash", Wd(scx, 2.6f, -5.1f), new Color(0.62f, 0.4f, 1f), 5.5f, 0.9f, false);
            // the stage's chalkboard: live music is coming
            var easel = new Vector3(scx + shw + 1.05f, 0, -3.95f); var eq = Quaternion.Euler(0, -25, 0);
            foreach (var ex in new[] { -0.3f, 0.3f }) mb.Box(easel + eq * new Vector3(ex, 0.75f, 0), new Vector3(0.05f, 1.5f, 0.05f), H("#C46A2B"), eq * Quaternion.Euler(-8, 0, 0));
            mb.Box(easel + eq * new Vector3(0, 0.72f, -0.32f), new Vector3(0.05f, 1.45f, 0.05f), H("#A85A24"), eq * Quaternion.Euler(14, 0, 0));
            mb.Box(easel + eq * new Vector3(0, 0.55f, 0.06f), new Vector3(0.66f, 0.05f, 0.08f), H("#C46A2B"), eq);
            var eRot = rot * eq * Quaternion.Euler(-8, 0, 0);
            Card(parent, "Live music board", Wd(easel.x, 0, easel.z) + eRot * new Vector3(0, 1.0f, 0.04f) + Vector3.up * 0.0f, eRot * Vector3.forward, eRot * Vector3.up, 0.58f, 0.8f, restBoardStage);
            Wall(parent, F, easel + Vector3.up * 0.7f, new Vector3(0.7f, 1.4f, 0.5f), "Easel");
            var music = new[]
            {
                RPoint(parent, "music", "Drum kit", "Play", Wd(scx + 0.2f, 1.1f, -4.9f), 1.9f),
                RPoint(parent, "music", "Acoustic guitar", "Play", Wd(scx + 2.45f, 1.0f, -4.75f), 1.4f),
            };

            // ================= the dance floor: parquet in a brass-edged rounded rectangle, light on it, a mirror ball
            var D = new Vector3(-2.55f, 0, -0.85f); float dw = 5.8f, dd = 4.2f, corner = 0.7f;
            bool InFloor(float x, float z) { var q = new Vector2(Mathf.Abs(x - D.x) - (dw / 2 - corner), Mathf.Abs(z - D.z) - (dd / 2 - corner)); return Vector2.Max(q, Vector2.zero).magnitude + Mathf.Min(Mathf.Max(q.x, q.y), 0) < corner; }
            var parquet = new MB();
            for (float x = D.x - dw / 2; x < D.x + dw / 2 - 0.01f; x += 0.4f)
                for (float z = D.z - dd / 2; z < D.z + dd / 2 - 0.01f; z += 0.4f)
                {
                    if (!InFloor(x + 0.2f, z + 0.2f)) continue;
                    bool even = (Mathf.RoundToInt((x - D.x) / 0.4f) + Mathf.RoundToInt((z - D.z) / 0.4f)) % 2 == 0;
                    parquet.Box(new Vector3(x + 0.2f, 0.004f, z + 0.2f), new Vector3(0.392f, 0.012f, 0.392f), H(even ? "#6B4128" : "#8C5A36"));
                }
            for (int k = 0; k < 120; k++)
            {
                float u = k / 120f * Mathf.PI * 2; float c = Mathf.Cos(u), s = Mathf.Sin(u);
                // a superellipse-ish edge that follows the rounded rectangle
                float px = Mathf.Sign(c) * Mathf.Pow(Mathf.Abs(c), 0.35f) * dw / 2, pz = Mathf.Sign(s) * Mathf.Pow(Mathf.Abs(s), 0.35f) * dd / 2;
                parquet.Box(new Vector3(D.x + px * 0.995f, 0.012f, D.z + pz * 0.995f), new Vector3(0.09f, 0.016f, 0.09f), brass, Quaternion.Euler(0, -u * Mathf.Rad2Deg, 0));
            }
            Emit(parquet, "Dance floor", parent, F);
            var floorLight = Card(parent, "Dance floor light", Wd(D.x, 0.03f, D.z), Dir(Vector3.up), Dir(Vector3.forward), dw, dd, restDance);
            floorLight.sharedMaterial.SetFloat("_Aspect", dw / dd); beat.Add(floorLight);
            // the mirror ball on a chain, turning (SidRestaurantLights)
            var ballPivot = new GameObject("Mirror ball").transform; ballPivot.SetParent(parent, true); ballPivot.SetPositionAndRotation(Wd(D.x, h - 0.85f, D.z), rot);
            mb.Cyl(new Vector3(D.x, h - 0.62f, D.z), 0.012f, 0.62f, H("#9AA0A8"), 6);
            mb.Cyl(new Vector3(D.x, h - 0.02f, D.z), 0.08f, 0.02f, H("#9AA0A8"), 10);
            var ball = new MB(); var sparkle = new MB(); var br = new System.Random(12); const float R = 0.26f;
            for (int i = 1; i < 10; i++)
            {
                float th = i * Mathf.PI / 10; int n = Mathf.Max(6, Mathf.RoundToInt(22 * Mathf.Sin(th)));
                for (int j = 0; j < n; j++)
                {
                    float ph = (j + (i % 2) * 0.5f) * Mathf.PI * 2 / n;
                    var nrm = new Vector3(Mathf.Sin(th) * Mathf.Cos(ph), Mathf.Cos(th), Mathf.Sin(th) * Mathf.Sin(ph));
                    var tile = br.NextDouble() < 0.12 ? sparkle : ball;
                    float g = 0.55f + 0.4f * (float)br.NextDouble();
                    tile.Box(nrm * R, new Vector3(0.062f, 0.062f, 0.012f), new Color(g, g, g * 1.03f), Quaternion.LookRotation(nrm));
                }
            }
            ball.Sphere(Vector3.zero, R - 0.008f, H("#5A5E66"), 12);
            Emit(ball, "Mirror ball tiles", ballPivot, Matrix4x4.TRS(ballPivot.position, ballPivot.rotation, Vector3.one), null, false);
            Emit(sparkle, "Mirror ball sparkles", ballPivot, Matrix4x4.TRS(ballPivot.position, ballPivot.rotation, Vector3.one), glow, false);
            // its sparkles drifting over the walls and the ceiling
            beat.Add(SpotsCard(parent, "Sparkles right wall", Wd(-hw + 0.02f, 2.7f, 0.9f), Dir(Vector3.right), Dir(Vector3.up), 9.0f, 2.6f));
            beat.Add(SpotsCard(parent, "Sparkles left wall", Wd(hw - 0.02f, 2.7f, 0.9f), Dir(Vector3.left), Dir(Vector3.up), 9.0f, 2.6f));
            beat.Add(SpotsCard(parent, "Sparkles back wall", Wd(0.4f, 2.6f, -hd + 0.02f), Dir(Vector3.forward), Dir(Vector3.up), 3.2f, 2.8f));
            beat.Add(SpotsCard(parent, "Sparkles front wall", Wd(0, 3.6f, hd - 0.02f), Dir(Vector3.back), Dir(Vector3.up), 16f, 1.4f));
            beat.Add(SpotsCard(parent, "Sparkles ceiling", Wd(D.x, h - 0.27f, D.z), Dir(Vector3.down), Dir(Vector3.forward), 9f, 7f));
            var movers = new[]
            {
                RLight(parent, "Dance light pink", Wd(D.x + 1.4f, 2.3f, D.z), new Color(1f, 0.35f, 0.8f), 4.8f, 1.6f, true),
                RLight(parent, "Dance light blue", Wd(D.x - 1.4f, 2.3f, D.z), new Color(0.35f, 0.65f, 1f), 4.8f, 1.6f, true),
            };
            var dancePoints = new List<SidInteractable>();
            foreach (var (dx, dz) in new[] { (-1.35f, -0.95f), (1.35f, -0.95f), (-1.35f, 0.95f), (1.35f, 0.95f) })
                dancePoints.Add(RPoint(parent, "dance", "Dance floor", "Dance", Wd(D.x + dx, 1.0f, D.z + dz), 1.75f));
            // three townsfolk already dancing
            // (on the half away from the bar, facing each other: the walkways round the floor stay open)
            RExtra(parent, "folk_3", Wd(-4.4f, 0.02f, 0.5f), rot * Quaternion.Euler(0, 110, 0), dance: true);
            RExtra(parent, "folk_10", Wd(-3.1f, 0.02f, 0.9f), rot * Quaternion.Euler(0, -120, 0), dance: true);
            RExtra(parent, "folk_17", Wd(-4.0f, 0.02f, -0.5f), rot * Quaternion.Euler(0, 20, 0), dance: true);

            // ================= chandeliers (the approved Meshy pendant) with a lit diffuser and a warm light each
            var chandeliers = new[] { new Vector3(5.45f, 0, 1.95f), new Vector3(4.4f, 0, -3.5f), new Vector3(-7.55f, 0, 0.5f), new Vector3(-3.4f, 0, 4.0f) };
            float shadeH = PropSize("rest_chandelier", 2, 0.955f);
            foreach (var c in chandeliers)
            {
                var ch = RModel("rest_chandelier", parent, Wd(c.x, h, c.z), rot, 1f, false);
                if (ch) ch.name = "Chandelier";
                lit.Cyl(new Vector3(c.x, h - shadeH + 0.06f, c.z), 0.4f, 0.02f, Color.white, 24);
                warm.Add(RLight(parent, "Chandelier light", Wd(c.x, h - shadeH - 0.1f, c.z), new Color(1f, 0.8f, 0.55f), 7.5f, 1.25f, false));
            }
            warm.Add(RLight(parent, "Fill light", Wd(4.5f, h - 0.6f, 1.2f), new Color(1f, 0.86f, 0.68f), 13f, 0.5f, false));
            warm.Add(RLight(parent, "Fill light", Wd(-4.5f, h - 0.6f, 1.6f), new Color(1f, 0.82f, 0.7f), 13f, 0.45f, false));

            // ================= walls: sconces, paintings, coat stands, plants, the entrance runner
            void Sconce(Vector3 at, Vector3 n)
            {
                var q = Quaternion.LookRotation(n);
                mb.Box(at + q * new Vector3(0, 0, 0.02f), new Vector3(0.12f, 0.22f, 0.04f), brass, q);
                mb.Box(at + q * new Vector3(0, -0.02f, 0.12f), new Vector3(0.03f, 0.03f, 0.22f), brass, q);
                mb.Box(at + q * new Vector3(0, 0.17f, 0.24f), new Vector3(0.2f, 0.03f, 0.2f), brass, q);
                mb.Cyl(at + q * new Vector3(0, 0.18f, 0.24f), 0.13f, 0.08f, brass, 4, q * Quaternion.Euler(0, 45, 0), 0.02f);
                lit.Box(at + q * new Vector3(0, 0.06f, 0.24f), new Vector3(0.15f, 0.2f, 0.15f), Color.white, q);
                mb.Box(at + q * new Vector3(0, -0.05f, 0.24f), new Vector3(0.18f, 0.03f, 0.18f), brass, q);
                candles.Add(Card(parent, "Sconce glow", Wd(at.x, at.y + 0.1f, at.z) + Dir(n) * 0.01f, Dir(n), Dir(Vector3.up), 1.1f, 1.1f, restHalo));
            }
            foreach (var z in new[] { -1.5f, 1.5f, 4.5f }) Sconce(new Vector3(hw, 2.35f, z), Vector3.left);
            foreach (var z in new[] { -1.5f, 1.5f, 4.5f }) Sconce(new Vector3(-hw, 2.35f, z), Vector3.right);
            foreach (var x in new[] { -5.0f, 5.0f, -1.22f, 1.22f }) Sconce(new Vector3(x, 2.4f, hd), Vector3.back);
            foreach (var x in new[] { -1.1f, 1.7f }) Sconce(new Vector3(x, 2.35f, -hd), Vector3.forward);
            void Painting(Vector3 at, Vector3 n, float w, float hh, int i)
            {
                var q = Quaternion.LookRotation(n);
                mb.Box(at + q * new Vector3(0, 0, 0.03f), new Vector3(w + 0.14f, hh + 0.14f, 0.05f), brass, q);
                mb.Box(at + q * new Vector3(0, 0, 0.045f), new Vector3(w + 0.04f, hh + 0.04f, 0.04f), H("#6B4A2A"), q);
                Card(parent, "Painting", Wd(at.x, at.y, at.z) + Dir(n) * 0.071f, Dir(n), Dir(Vector3.up), w, hh, restPaintings[i % restPaintings.Length]);
            }
            Painting(new Vector3(hw, 2.45f, 3.0f), Vector3.left, 1.3f, 0.95f, 0);
            Painting(new Vector3(-hw, 2.45f, 0.5f), Vector3.right, 1.3f, 0.95f, 1);
            Painting(new Vector3(0.3f, 2.25f, -hd), Vector3.forward, 1.1f, 0.8f, 2);
            var coat1 = RModel("rest_coat_stand", parent, Wd(hw - 0.5f, 0, -1.6f), rot * Quaternion.Euler(0, -90, 0), 1f, true, 0.7f);
            var coat2 = RModel("rest_coat_stand", parent, Wd(-1.55f, 0, hd - 0.55f), rot * Quaternion.Euler(0, 180, 0), 1f, true, 0.7f);
            if (coat1) coat1.name = "Coat stand (bar)"; if (coat2) coat2.name = "Coat stand (door)";
            foreach (var (p, s, seed) in new[] { (new Vector3(hw - 0.55f, 0, hd - 0.55f), 1.1f, 81), (new Vector3(-hw + 0.55f, 0, hd - 0.55f), 1.1f, 82), (new Vector3(1.55f, 0, hd - 0.5f), 0.9f, 83),
                                                 (new Vector3(hw - 0.5f, 0, -2.75f), 0.95f, 84), (new Vector3(-0.35f, 0, -hd + 0.45f), 0.95f, 85), (new Vector3(-hw + 0.5f, 0, -3.3f), 0.9f, 86) })
            {
                Hydrangea(mb, p, s, seed);
                Wall(parent, F, p + Vector3.up * 0.3f, new Vector3(0.5f, 0.6f, 0.5f), "Plant");
            }
            var rug = new MB();
            rug.Box(new Vector3(0, 0.004f, hd - 1.15f), new Vector3(2.2f, 0.01f, 2.1f), H("#7A2E2E"));
            rug.Box(new Vector3(0, 0.007f, hd - 1.15f), new Vector3(1.9f, 0.01f, 1.8f), H("#9E3B34"));
            rug.Box(new Vector3(0, 0.009f, hd - 1.15f), new Vector3(1.7f, 0.01f, 1.6f), H("#C9A36A"));
            rug.Box(new Vector3(0, 0.011f, hd - 1.15f), new Vector3(1.5f, 0.01f, 1.4f), H("#9E3B34"));
            Emit(rug, "Entrance rug", parent, F, null, false);

            // ================= townsfolk: dining, at the bar
            RExtra(parent, "folk_2", Vector3.zero, Quaternion.identity, tableSeats[0][0], eat: true);
            RExtra(parent, "folk_5", Vector3.zero, Quaternion.identity, tableSeats[0][2], eat: true);
            RExtra(parent, "folk_8", Vector3.zero, Quaternion.identity, tableSeats[3][1], eat: true);
            RExtra(parent, "folk_13", Vector3.zero, Quaternion.identity, tableSeats[5][1], eat: true);
            RExtra(parent, "folk_16", Vector3.zero, Quaternion.identity, tableSeats[5][3], eat: true);
            RExtra(parent, "folk_19", Vector3.zero, Quaternion.identity, tableSeats[6][0], eat: true);
            RExtra(parent, "folk_7", Vector3.zero, Quaternion.identity, stoolSeats[1]);
            RExtra(parent, "folk_14", Vector3.zero, Quaternion.identity, stoolSeats[4]);

            Emit(mb, "Restaurant fittings", parent, F);
            if (restClear) Emit(glassMb, "Restaurant glasses", parent, F, restClear, false);
            Emit(lit, "Restaurant candles and lamps", parent, F, restCandle, false);
            Emit(bulbs, "Restaurant bulbs", parent, F, glow, false);

            // ================= zones for the gameplay to come
            Zone(parent, "dining (left)", SidRestaurantZone.Kind.Dining, F, new Vector3(5.45f, 0, 1.95f), new Vector3(6.4f, 3f, 5.8f), tableSeats.Take(4).SelectMany(s => s));
            Zone(parent, "dining (right)", SidRestaurantZone.Kind.Dining, F, new Vector3(-7.55f, 0, 0.5f), new Vector3(2.8f, 3f, 6.2f), tableSeats.Skip(4).Take(2).SelectMany(s => s));
            Zone(parent, "dining (front)", SidRestaurantZone.Kind.Dining, F, new Vector3(-3.4f, 0, 4.0f), new Vector3(2.6f, 3f, 2.6f), tableSeats[6]);
            Zone(parent, "bar", SidRestaurantZone.Kind.Bar, F, new Vector3(4.4f, 0, -4.4f), new Vector3(5.2f, 3f, 4.6f), stoolSeats.Concat(new[] { order }));
            Zone(parent, "dance floor", SidRestaurantZone.Kind.DanceFloor, F, D, new Vector3(dw, 3f, dd), dancePoints);
            Zone(parent, "stage", SidRestaurantZone.Kind.Stage, F, new Vector3(scx, StageTop, (sBack + sFront) / 2), new Vector3(2 * shw, 3.5f, sFront - sBack + bulge), music);
            Zone(parent, "entrance", SidRestaurantZone.Kind.Entrance, F, new Vector3(0, 0, hd - 1.2f), new Vector3(3f, 3f, 2.4f), Enumerable.Empty<SidInteractable>());

            var fx = parent.gameObject.AddComponent<SidRestaurantLights>();
            fx.discoBall = ballPivot; fx.cans = cans.ToArray(); fx.beams = beams.Where(x => x).ToArray(); fx.lenses = lenses.Where(x => x).ToArray();
            fx.stageLights = stageLights.ToArray(); fx.movers = movers; fx.floorCentre = Wd(D.x, 0, D.z); fx.floorRadius = 1.6f;
            fx.beat = beat.Where(x => x).ToArray(); fx.candles = candles.Where(x => x).ToArray();
            fx.warm = warm.Where(x => x).ToArray(); fx.warmBase = fx.warm.Select(l => l.intensity).ToArray();
            RestLog.Add("room: tables " + tables.Length + ", chairs " + chairSeats.Count + ", stools " + stoolSeats.Count + ", chandeliers " + chandeliers.Length
                + ", stage cans " + cans.Count + ", candles/sconces " + fx.candles.Length + ", lights " + parent.GetComponentsInChildren<Light>(true).Length);
        }
    }
}
