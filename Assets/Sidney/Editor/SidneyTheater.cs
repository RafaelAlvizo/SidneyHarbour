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
    /// <summary>The Star Theater, on the north side of Beacon Avenue at the roundabout, where the decorative yellow storefront
    /// (cozy_shoprow_2) stood.  One producer for the whole venue (TOWN_RULES §4), built the way the bank and the department
    /// store are: the shop POI in sidney_layout.json hands the lot over ("venue": cozy_theater_0, "front": the facade line).
    /// · the models are ours, made in Blender from the two concept images (ArtSource/StarTheater/Concepts) by
    ///   Tools/art_scripts/art/make_theater.py, with their measures in theater.json; the pictures by make_theater_textures.py;
    /// · this file: the lot, the building, the steps and the street front, the materials;
    /// · SidneyTheaterRoom.cs: the hall below the town (stage, 16:9 screen, 40 seats, foyer) and its fixed view;
    /// · the show itself is SidTheater / SidTheaterProgramme at run time.
    /// Runs inside SidneyPolish.Run on every town build and, for the saved scene, from InstallTheater (idempotent).</summary>
    public static partial class SidneyPolish
    {
        const string ThRootName = SidTheater.VenueName, ThKit = "cozy_theater_0";
        const string ThGen = "Assets/Sidney/Town/Generated/StarTheater", ThMats = "Assets/Sidney/StarTheater/Materials/",
            ThModels = "Assets/Sidney/StarTheater/Models/", ThTex = "Assets/Sidney/StarTheater/Textures/";
        const float ThRoomY = -164f;                        // below every other room
        static readonly List<string> ThLog = new List<string>();
        static Dictionary<string, object> thInfo;
        static readonly Dictionary<string, Material> thOwn = new Dictionary<string, Material>();
        static Material thScreen;

        // ------------------------------------------------------------------ entry point (saved scene)
        [MenuItem("Sidney Harbor/Install The Star Theater (saved scene)")]
        public static void InstallTheater()
        {
            ThLog.Clear();
            Directory.CreateDirectory("Reports/Sidney/Theater");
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
                ThLog.Add("old buildings: " + cut + " triangles cut from the chunk meshes (all venue lots; 0 once they are empty)");
                ThLog.AddRange(SidneyRebuild.Log);
                ThClearOld(town.transform);
                Physics.SyncTransforms();
                Theater(portals);
                Physics.SyncTransforms();
                ThSurvey(town.transform);
                EditorSceneManager.MarkSceneDirty(scene); EditorSceneManager.SaveScene(scene); AssetDatabase.SaveAssets();
                ThLog.Add("OK");
            }
            catch (Exception e) { ThLog.Add("EXCEPTION " + e); Debug.LogException(e); }
            File.WriteAllLines("Reports/Sidney/Theater/install.txt", ThLog);
            foreach (var l in ThLog) Debug.Log("SIDNEY_THEATER " + l);
            if (Application.isBatchMode) EditorApplication.Exit(ThLog.LastOrDefault() == "OK" ? 0 : 1);
        }

        static Dictionary<string, object> ThPoi() => SidneyTownBuilder.Layout.L("pois").Cast<Dictionary<string, object>>()
            .FirstOrDefault(p => p.S("kind") == "shop" && p.S("id") == SidTheater.StoreId && p.Has("venue"));

        // the lot in the front frame (+x is the viewer's left as they face the building, +z the street)
        const float ThLotHalf = 10.9f, ThLotDepth = 20f;

        /// <summary>The saved scene only: what the lot still holds (the storybook building, its shell collider, a-boards on the
        /// pavement).  A rebuild never makes them.  Harbour Homes Realty next door ends 0.6 m west of the theater's side wall
        /// and is not touched: only things whose own middle is on the lot go.</summary>
        static void ThClearOld(Transform town)
        {
            var poi = ThPoi(); if (poi == null) throw new Exception("no theater shop POI with a venue in sidney_layout.json");
            var inv = CafeFrontFrame(poi).inverse;
            // (the old storefront's front line stood 2.5 m further out than the theater's)
            bool OnLot(Vector3 p) { var l = inv.MultiplyPoint3x4(p); return Mathf.Abs(l.x) < ThLotHalf && l.z < 3.2f && l.z > -ThLotDepth; }
            foreach (var t in town.GetComponentsInChildren<Transform>(true).Where(t => t.name.StartsWith("cozy_") && t.parent && t.parent.name.IndexOf("building", StringComparison.OrdinalIgnoreCase) >= 0).ToList())
            {
                if (!t || !OnLot(t.position)) continue;
                ThLog.Add("removed the " + (t.name == ThKit ? "earlier theater" : "storybook") + " building " + t.name + " at " + t.position.ToString("F2")); Object.DestroyImmediate(t.gameObject);
            }
            var cols = town.Find("Colliders");
            if (cols)
                foreach (var t in cols.Cast<Transform>().Where(t => t.name.StartsWith("Collider") && OnLot(t.position)).ToList())
                { ThLog.Add("removed shell collider at " + t.position.ToString("F1")); Object.DestroyImmediate(t.gameObject); }
            foreach (var t in town.GetComponentsInChildren<Transform>(true).Where(t => t && t.name.StartsWith("a_board") && OnLot(t.position)).ToList())
            { ThLog.Add("removed " + t.name + " at " + t.position.ToString("F1")); Object.DestroyImmediate(t.gameObject); }
        }

        /// <summary>What else of the town stands on the lot or before its steps (for the report: nothing should).</summary>
        static void ThSurvey(Transform town)
        {
            var inv = CafeFrontFrame(ThPoi()).inverse; int n = 0;
            foreach (var r in Object.FindObjectsByType<Renderer>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            {
                if (r.bounds.size.x > 30 || r.bounds.size.z > 30 || r.bounds.center.y < -5) continue;
                var l = inv.MultiplyPoint3x4(r.bounds.center);
                if (Mathf.Abs(l.x) > ThLotHalf || l.z > 4.5f || l.z < -ThLotDepth || r.bounds.max.y < 0.35f) continue;
                if (r.GetComponentsInParent<Transform>(true).Any(t => t.name == ThKit || t.name == ThRootName)) continue;
                if (n++ < 25) ThLog.Add("REVIEW also on the lot: " + r.name + " (" + (r.transform.parent ? r.transform.parent.name : "-") + ") front-local " + l.ToString("F1"));
            }
            ThLog.Add("survey: " + n + " other things on the lot or before the steps");
        }

        // ------------------------------------------------------------------ the venue
        internal static void Theater(Transform portals)
        {
            var poi = ThPoi();
            if (poi == null) { Log.Add("theater: no theater shop POI with a venue"); ThLog.Add("no venue POI"); return; }
            foreach (var old in portals.Cast<Transform>().Where(t => t.name == ThRootName).ToList()) Object.DestroyImmediate(old.gameObject);
            var keepDir = emitDir; int keepCount = meshCount;
            if (AssetDatabase.IsValidFolder(ThGen)) AssetDatabase.DeleteAsset(ThGen);
            Directory.CreateDirectory(ThGen); Directory.CreateDirectory(ThMats);
            AssetDatabase.Refresh();
            emitDir = ThGen; meshCount = 0;
            try
            {
                ThAssets();
                var building = ThBuilding(CafeFrontFrame(poi));
                var root = new GameObject(ThRootName).transform; root.SetParent(portals);
                var f = building.forward; f.y = 0; f.Normalize();
                var venue = root.gameObject.AddComponent<SidTheater>();
                var room = ThRoom(root, venue, building.position - f * 9f, Quaternion.LookRotation(f).eulerAngles.y, out var arrive, out var roomRoot);
                ThFront(root, building, arrive, out var outside);
                var exit = Door(roomRoot, room.L(0, 1.0f, room.hd - 0.35f), "Back out to Beacon Avenue", "Leave", outside, false, 2.0f);
                roomRoot.GetComponent<SidLocationView>().exit = exit;
                var st = root.gameObject.AddComponent<SidStore>(); st.id = SidTheater.StoreId; st.label = ThRootName; st.kind = SidStore.Kind.Shop;
                st.outside = outside; st.room = roomRoot.GetComponent<SidRoom>();
                venue.store = st;
                int seats = root.GetComponentsInChildren<SidInteractable>(true).Count(i => i.kind == SidKind.Theater && i.id == "seat");
                Log.Add("theater: " + ThRootName + " at " + building.position.ToString("F1") + ", " + seats + " seats, room at y " + ThRoomY);
                ThLog.Add("venue " + building.name + " at " + building.position.ToString("F2") + " yaw " + building.eulerAngles.y.ToString("F0") + "; seats " + seats
                    + "; lights " + roomRoot.GetComponentsInChildren<Light>(true).Length + "; room " + roomRoot.position.ToString("F1"));
            }
            finally { emitDir = keepDir; meshCount = keepCount; }
        }

        // ------------------------------------------------------------------ measures (theater.json; Blender x, y, z = Unity x, z, y)
        static Dictionary<string, object> ThD(string id) => (Dictionary<string, object>)thInfo[id];
        static float ThF(string id, string key) => (float)(double)ThD(id)[key];
        static float[] ThL(string id, string key) => ((List<object>)ThD(id)[key]).Select(v => (float)(double)v).ToArray();

        // ------------------------------------------------------------------ materials and models
        static Material ThMat(string name, string shader)
        {
            string path = ThMats + name + ".mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            var sh = Shader.Find(shader); if (!sh) throw new Exception("missing shader " + shader);
            if (!m) { m = new Material(sh); AssetDatabase.CreateAsset(m, path); } else m.shader = sh;
            m.name = name; m.enableInstancing = true;
            EditorUtility.SetDirty(m);
            return m;
        }
        static Material ThGlowMat(string name, float glowBy, float day = 1, float house = 0)
        {
            var m = ThMat(name, "Sidney/ShowGlow");
            m.SetColor("_Color", Color.white); m.SetFloat("_Glow", glowBy); m.SetFloat("_GlowDay", day); m.SetFloat("_House", house);
            return m;
        }

        static void ThAssets()
        {
            thInfo = (Dictionary<string, object>)SidneyJson.Parse(File.ReadAllText(ThModels + "theater.json"));
            thOwn.Clear();
            thOwn["M_TheaterGlow"] = ThGlowMat("M_TheaterGlow", 2.1f);
            thOwn["M_TheaterGlobe"] = ThGlowMat("M_TheaterGlobe", 1.9f, 1, 0.75f);
            thOwn["M_TheaterWarm"] = ThGlowMat("M_TheaterWarm", 0.62f);
            thOwn["M_TheaterMonitor"] = ThGlowMat("M_TheaterMonitor", 1.0f, 1, 0.6f);
            thOwn["M_TheaterLetter"] = ThGlowMat("M_TheaterLetter", 0.95f, 0.45f);
            foreach (var pic in new[] { "Camera", "Ballerina", "Masks", "Inside1", "Inside2" })
            {
                string path = ThTex + "T_TheaterPic_" + pic + ".png";
                AssetDatabase.ImportAsset(path);
                var ti = AssetImporter.GetAtPath(path) as TextureImporter;
                if (!ti) throw new Exception("missing picture " + path);
                if (ti.maxTextureSize != 2048 || ti.anisoLevel != 4) { ti.maxTextureSize = 2048; ti.anisoLevel = 4; ti.SaveAndReimport(); }
                var m = ThMat("M_TheaterPic_" + pic, "Standard");
                var t = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
                m.SetTexture("_MainTex", t); m.color = Color.white; m.SetFloat("_Glossiness", 0.25f); m.SetFloat("_Metallic", 0);
                m.EnableKeyword("_EMISSION"); m.SetTexture("_EmissionMap", t); m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
                m.SetColor("_EmissionColor", Color.white * (pic == "Camera" ? 0.55f : 0.35f));
                thOwn[m.name] = m;
            }
            // (the popcorn tub: the Meshy model with its colours baked, make_theater_popcorn.py)
            string corn = ThTex + "T_TheaterPopcorn.png"; AssetDatabase.ImportAsset(corn);
            var cornTex = AssetDatabase.LoadAssetAtPath<Texture2D>(corn); if (!cornTex) throw new Exception("missing picture " + corn);
            var cornMat = ThMat("M_TheaterPopcorn", "Standard");
            cornMat.SetTexture("_MainTex", cornTex); cornMat.color = Color.white; cornMat.SetFloat("_Glossiness", 0.2f); cornMat.SetFloat("_Metallic", 0);
            thOwn[cornMat.name] = cornMat;
            const string idlePath = "Assets/Sidney/Resources/StarTheater/Idle.png";
            AssetDatabase.ImportAsset(idlePath);
            var idle = AssetImporter.GetAtPath(idlePath) as TextureImporter;
            if (idle && (idle.maxTextureSize != 2048 || idle.npotScale != TextureImporterNPOTScale.None || idle.wrapMode != TextureWrapMode.Clamp))
            { idle.maxTextureSize = 2048; idle.npotScale = TextureImporterNPOTScale.None; idle.wrapMode = TextureWrapMode.Clamp; idle.anisoLevel = 4; idle.SaveAndReimport(); }
            thScreen = ThMat("M_TheaterScreen", "Sidney/Neon");
            thScreen.SetTexture("_MainTex", AssetDatabase.LoadAssetAtPath<Texture2D>(idlePath)); thScreen.SetColor("_Color", Color.white);
            thScreen.SetFloat("_Boost", 0.92f); thScreen.SetFloat("_Day", 1); thScreen.SetFloat("_Scan", 0); thScreen.SetFloat("_Pulse", 1); thScreen.SetFloat("_Cull", 2);
            AssetDatabase.SaveAssets();
            foreach (var id in thInfo.Keys) if (File.Exists(ThModels + id + ".fbx")) ThRemap(ThModels + id + ".fbx");
        }

        /// <summary>The models name their materials: the theater's own, or the shared town ones.</summary>
        static void ThRemap(string path)
        {
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            var imp = AssetImporter.GetAtPath(path) as ModelImporter; if (!imp) return;
            var map = imp.GetExternalObjectMap(); bool changed = false;
            foreach (var m in AssetDatabase.LoadAllAssetsAtPath(path).OfType<Material>().Select(m => m.name).Distinct().ToList())
            {
                var target = thOwn.TryGetValue(m, out var o) ? o : AssetDatabase.LoadAssetAtPath<Material>("Assets/Sidney/Materials/" + m + ".mat");
                if (!target) { ThLog.Add("no material for " + m + " in " + path); continue; }
                var key = new AssetImporter.SourceAssetIdentifier(typeof(Material), m);
                if (map.TryGetValue(key, out var have) && have == target) continue;
                imp.AddRemap(key, target); changed = true;
            }
            if (changed) imp.SaveAndReimport();
        }

        static GameObject ThModel(string id, Transform parent, Vector3 pos, Quaternion rot, float scale = 1, bool isStatic = true)
        {
            var pf = AssetDatabase.LoadAssetAtPath<GameObject>(ThModels + id + ".fbx");
            if (!pf) throw new Exception("missing model " + id + " (run Tools/art_scripts/art/make_theater.py)");
            var go = (GameObject)PrefabUtility.InstantiatePrefab(pf); go.transform.SetParent(parent, true);
            go.transform.SetPositionAndRotation(pos, rot); go.transform.localScale = Vector3.one * scale;
            foreach (var r in go.GetComponentsInChildren<MeshRenderer>()) r.reflectionProbeUsage = ReflectionProbeUsage.Off;
            if (isStatic) foreach (var t in go.GetComponentsInChildren<Transform>(true)) GameObjectUtility.SetStaticEditorFlags(t.gameObject, StaticEditorFlags.BatchingStatic | StaticEditorFlags.OccludeeStatic);
            return go;
        }

        // ------------------------------------------------------------------ the building and its street front
        static Transform ThBuilding(Matrix4x4 F)
        {
            var town = SidneyTownBuilder.Root;
            var cozy = town.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == "Cozy buildings");
            if (!cozy) { cozy = new GameObject("Cozy buildings").transform; cozy.SetParent(town); }
            foreach (var old in cozy.Cast<Transform>().Where(t => t.name == ThKit).ToList()) Object.DestroyImmediate(old.gameObject);
            var go = new GameObject(ThKit).transform; go.SetParent(cozy, false);
            go.SetPositionAndRotation(F.GetColumn(3), F.rotation);
            ThModel("theater_building", go, go.position, go.rotation);
            var steps = ThModel("theater_steps", go, go.position, go.rotation);
            foreach (var mf in steps.GetComponentsInChildren<MeshFilter>()) mf.gameObject.AddComponent<MeshCollider>().sharedMesh = mf.sharedMesh;
            // collision: the middle block behind the doors, the two wings behind their windows
            const string b = "theater_building";
            float w = ThF(b, "w"), d = ThF(b, "d"), main = ThF(b, "main"), h = ThF(b, "main_h"), wing = ThF(b, "wing_h"), door = ThF(b, "door_y"), wy = ThF(b, "wing_y");
            var c = go.gameObject.AddComponent<BoxCollider>(); c.center = new Vector3(0, h / 2, (door - d) / 2); c.size = new Vector3(main * 2, h, d + door);
            foreach (var s in new[] { -1f, 1f })
            {
                var cw = go.gameObject.AddComponent<BoxCollider>(); float ww = w / 2 - main;
                cw.center = new Vector3(s * (main + ww / 2), wing / 2, (wy - d) / 2); cw.size = new Vector3(ww, wing, d + wy);
            }
            foreach (var t in go.GetComponentsInChildren<Transform>(true))
                GameObjectUtility.SetStaticEditorFlags(t.gameObject, StaticEditorFlags.BatchingStatic | StaticEditorFlags.OccludeeStatic | StaticEditorFlags.OccluderStatic);
            ThLog.Add("venue building " + ThKit + " at " + go.position.ToString("F2"));
            return go;
        }

        static void ThFront(Transform root, Transform b, Transform arrive, out Transform outside)
        {
            var front = new GameObject("Street front").transform; front.SetParent(root);
            var F = Matrix4x4.TRS(b.position, b.rotation, Vector3.one); var fwd = b.forward;
            Vector3 W(float x, float y, float z) => F.MultiplyPoint3x4(new Vector3(x, y, z));
            float G(Vector3 p) => SidneyCozyTownGround(p.x, p.z);
            float step = ThF("theater_building", "step");
            var canopy = ThL("theater_building", "canopy"); var display = ThL("theater_building", "display"); var booth = ThL("theater_building", "booth");

            // the display window (WIN-2: a shallow lit display, never a room): a film reel and a tub of popcorn
            ThModel("theater_reel", front, W(display[0] + 0.85f, display[1], display[2] - 0.05f), b.rotation);
            ThModel("theater_popcorn", front, W(display[0] - 0.85f, display[1], display[2]), b.rotation, 1.7f);
            CLight(front, "Display light", W(display[0], display[1] + 1.6f, display[2] + 0.35f), new Color(1f, 0.84f, 0.58f), 3.4f, 1.2f);
            // the clipped trees either side of the steps
            foreach (var s in new[] { -1f, 1f })
            {
                var p = W(s * 5.35f, 0, 0.95f); p.y = G(p);
                var t = ThModel("theater_topiary", front, p, b.rotation);
                var c = t.AddComponent<CapsuleCollider>(); c.radius = 0.42f; c.height = 1.8f; c.center = new Vector3(0, 0.9f, 0);
            }

            // night: under the canopy, the marquee over it, the ticket window, the side lamps
            void Night(string name, Vector3 at, Color col, float range)
            { var l = CLight(front, name, at, col, range, 0); l.enabled = false; l.gameObject.AddComponent<SidneyLamp>().lightSource = l; }
            var warm = new Color(1f, 0.8f, 0.52f);
            foreach (var x in new[] { -3f, 3f }) Night("Canopy light", W(x, canopy[2] - 0.5f, canopy[1] * 0.6f), warm, 6.5f);
            Night("Marquee light", W(0, 7.2f, 3.2f), new Color(1f, 0.74f, 0.5f), 7.5f);
            Night("Ticket window light", W(booth[0], 2.7f, booth[1] + 1.1f), warm, 4.5f);
            Night("Display lamp light", W(display[0], 2.9f, 1.0f), warm, 4.5f);

            // the way in: at the top of the steps; out on the pavement before them
            var at = W(0, 0, 3.7f); at.y = G(at) + 0.05f;
            outside = Spot(front, "Outside " + ThRootName, at, Quaternion.LookRotation(fwd).eulerAngles.y);
            Door(front, W(0, step + 1.0f, 0.55f), ThRootName, "Go inside", arrive, true, 2.8f);
            Marker(front, W(0, 3.45f, canopy[1] + 0.45f), SidStore.Kind.Shop);
        }
    }
}
