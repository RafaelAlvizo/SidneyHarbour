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
    /// <summary>The Sidney Harbour Bank, on the north side of Beacon Avenue where Woods &amp; Co. and the house beside it stood (the
    /// approved Bank concept: exterior, interior and floor plan; see Reports/Sidney/Bank/README.md).  One producer for the whole
    /// venue (TOWN_RULES §4), built the way the Library and Morning Tide are:
    /// · the building: the bank's shop POI hands both lots to the venue ("venue": cozy_bank_0, "front": the facade line, 16.5 m
    ///   wide + 1.1 m = the two lots, 17.6 m).  SidneyRebuild cuts the old buildings out of the merged chunk meshes (venue lots;
    ///   CutVenueLots on the saved scene); this removes what they left (a kit building, shell colliders, the old shop's store
    ///   root, its counter point) and builds the venue itself from vertex-coloured boxes (<see cref="MB"/>), no Blender;
    /// · the street front (SidneyBankFront.cs): the arched pediment with the sign board, display windows (WIN-2: shallow lit
    ///   displays, never a room), the arched double door, lanterns, an ATM under a navy awning, planters, a bench;
    /// · the room below the town (SidneyBankRoom.cs), laid out as the approved floor plan;
    /// · interaction points (SidKind.Bank) and zones (SidBankZone) for the banking gameplay to come.
    /// Runs inside SidneyPolish.Run on every town build and, for the saved scene, from InstallBank (idempotent).</summary>
    public static partial class SidneyPolish
    {
        const string BkRootName = SidBank.VenueName;
        const string BkKit = "cozy_bank_0";
        const string BkGen = "Assets/Sidney/Town/Generated/Bank";
        const string BkMats = "Assets/Sidney/Bank/Materials/";
        const float BkRoomY = -116f;                        // below the library (-104), the café (-92), the restaurant (-80), the arcade (-68)
        const float BkW = 17.0f, BkD = 17.4f, BkE = 4.6f;
        static readonly List<string> BkLog = new List<string>();
        static Material bkGlow, bkScreen, bkUph, bkUphBlue, bkUphNavy, bkGlassMat;

        // palette (the approved concept: warm cream stucco, ivory trim, slate-blue roof, doors and sign, brass and gold, honey wood)
        static readonly Color BkWall = H("#F1DDB4"), BkTrim = H("#FBF0D6"), BkStone = H("#D8C6A2"), BkRoof = H("#55657F"), BkRoofLt = H("#6C7D98"),
            BkNavy = H("#4B607E"), BkNavyDk = H("#34475F"), BkGold = H("#D9A93A"), BkBrass = H("#C79A3B"), BkWood = H("#A9672F"), BkWoodDk = H("#7A4520"),
            BkWoodLt = H("#CF9150"), BkCream = H("#F7EAD0"), BkMarble = H("#F0E7D3"), BkGlassCol = H("#9DBAC8");

        // ------------------------------------------------------------------ entry points
        [MenuItem("Sidney Harbor/Install Sidney Harbour Bank (saved scene)")]
        public static void InstallBank()
        {
            BkLog.Clear();
            Directory.CreateDirectory("Reports/Sidney/Bank");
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
                BkLog.Add("old buildings: " + cut + " triangles cut from the chunk meshes (all venue lots; 0 once they are empty)");
                BkLog.AddRange(SidneyRebuild.Log);
                BkClearOld(town.transform, game.transform);
                Physics.SyncTransforms();
                Bank(portals);
                EditorSceneManager.MarkSceneDirty(scene); EditorSceneManager.SaveScene(scene); AssetDatabase.SaveAssets();
                BkLog.Add("OK");
            }
            catch (Exception e) { BkLog.Add("EXCEPTION " + e); Debug.LogException(e); }
            File.WriteAllLines("Reports/Sidney/Bank/install.txt", BkLog);
            foreach (var l in BkLog) Debug.Log("SIDNEY_BANK " + l);
            if (Application.isBatchMode) EditorApplication.Exit(BkLog.LastOrDefault() == "OK" ? 0 : 1);
        }

        static Dictionary<string, object> BkPoi() => SidneyTownBuilder.Layout.L("pois").Cast<Dictionary<string, object>>()
            .FirstOrDefault(p => p.S("kind") == "shop" && p.S("id") == SidBank.StoreId && p.Has("venue"));

        /// <summary>The saved scene only: what Woods &amp; Co. and the house beside it left on the two lots (their storybook kit
        /// buildings, the layout shell colliders, the old shop's store root, rooms and counter point, the a-board on the
        /// pavement).  A rebuild never makes them (the data has no shell colliders, and the lots belong to a venue).</summary>
        static void BkClearOld(Transform town, Transform game)
        {
            var poi = BkPoi(); if (poi == null) throw new Exception("no bank shop POI with a venue in sidney_layout.json");
            var F = CafeFrontFrame(poi); var inv = F.inverse;
            var sz = poi.L("size"); float depth = (float)(double)sz[1] + 1.2f;
            // the venue lots are x -8.8 .. +8.8 in the front frame.  Needle & Thread's east wall sits on the +8.8 line and is not ours
            bool InFootprint(Vector3 p) { var l = inv.MultiplyPoint3x4(p); return l.x > -9.1f && l.x < 8.6f && l.z < 0.4f && l.z > -depth; }
            bool OnFrontage(Vector3 p) { var l = inv.MultiplyPoint3x4(p); return l.x > -9.1f && l.x < 8.6f && l.z >= -0.5f && l.z < 4.5f; }
            // the old shop: its store root (street front and room), its counter point and its keeper's spot
            foreach (var st in Object.FindObjectsByType<SidStore>(FindObjectsInactive.Include, FindObjectsSortMode.None).Where(s => s.id == "furniture" || (s.id == SidBank.StoreId && s.label != BkRootName)).ToList())
            { BkLog.Add("removed the old shop " + st.label + " (" + st.id + "): street front and room"); Object.DestroyImmediate(st.gameObject); }
            foreach (var it in Object.FindObjectsByType<SidInteractable>(FindObjectsInactive.Include, FindObjectsSortMode.None).Where(i => i.kind == SidKind.Shop && i.id == "furniture").ToList())
            { BkLog.Add("removed the shop point " + it.name); Object.DestroyImmediate(it.gameObject); }
            // the kit buildings of the old lots: a top-level "cozy_*" object under a buildings folder whose pivot (the middle of
            // its front wall) is on the lots' front line
            foreach (var t in town.GetComponentsInChildren<Transform>(true).Where(t => t.name.StartsWith("cozy_") && t.parent && t.parent.name.IndexOf("building", StringComparison.OrdinalIgnoreCase) >= 0).ToList())
            {
                if (!t) continue;
                var l = inv.MultiplyPoint3x4(t.position);
                if (Mathf.Abs(l.x) < 16f && Mathf.Abs(l.z) < 8f) BkLog.Add("candidate " + t.name + " (parent " + t.parent.name + ") at " + t.position.ToString("F2") + ", front-local " + l.ToString("F2"));
                if (t.name == BkKit) { Object.DestroyImmediate(t.gameObject); BkLog.Add("removed the earlier bank building"); continue; }
                if (Mathf.Abs(l.z) < 3.5f && l.x > -9.1f && l.x < 8.6f && !t.name.StartsWith("cozy_cafe") && !t.name.StartsWith("cozy_library"))
                { BkLog.Add("removed the old building " + t.name + " at " + t.position.ToString("F2")); Object.DestroyImmediate(t.gameObject); }
            }
            var cols = town.Find("Colliders");
            if (cols)
                foreach (var t in cols.Cast<Transform>().Where(t => t.name.StartsWith("Collider") && InFootprint(t.position)).ToList())
                { BkLog.Add("removed shell collider at " + t.position.ToString("F1")); Object.DestroyImmediate(t.gameObject); }
            foreach (var t in town.GetComponentsInChildren<Transform>(true).Where(t => t && t.name.StartsWith("a_board") && OnFrontage(t.position)).ToList())
            { BkLog.Add("removed " + t.name + " on the old shop's pavement at " + t.position.ToString("F1")); Object.DestroyImmediate(t.gameObject); }
        }

        // ------------------------------------------------------------------ the venue
        internal static void Bank(Transform portals)
        {
            var poi = BkPoi();
            if (poi == null) { Log.Add("bank: no bank shop POI with a venue"); BkLog.Add("no venue POI"); return; }
            foreach (var old in portals.Cast<Transform>().Where(t => t.name == BkRootName).ToList()) Object.DestroyImmediate(old.gameObject);
            var keepDir = emitDir; int keepCount = meshCount;
            if (AssetDatabase.IsValidFolder(BkGen)) AssetDatabase.DeleteAsset(BkGen);
            Directory.CreateDirectory(BkGen); Directory.CreateDirectory(BkMats);
            AssetDatabase.Refresh();
            emitDir = BkGen; meshCount = 0;
            try
            {
                CafeAssets();               // the café's furniture models and materials, reused (armchairs, tables, plants, planters, sconces)
                BkAssets();
                libRng = new System.Random(2323);
                var building = BkBuilding(CafeFrontFrame(poi));
                var root = new GameObject(BkRootName).transform; root.SetParent(portals);
                var f = building.forward; f.y = 0; f.Normalize();
                var room = BkRoom(root, building.position - f * 6f, Quaternion.LookRotation(f).eulerAngles.y, out var arrive, out var roomRoot);
                BkFront(root, building, arrive, out var outside);
                var exit = Door(roomRoot, room.L(0, 1.0f, room.hd - 0.35f), "Back out to Beacon Avenue", "Leave", outside, false, 1.8f);
                foreach (var z in roomRoot.GetComponentsInChildren<SidBankZone>(true).Where(z => z.kind == SidBankZone.Kind.Entrance)) z.points = new[] { exit };
                var st = root.gameObject.AddComponent<SidStore>(); st.id = SidBank.StoreId; st.label = BkRootName; st.kind = SidStore.Kind.Shop;
                st.outside = outside; st.room = roomRoot.GetComponent<SidRoom>();
                var venue = root.gameObject.AddComponent<SidBank>(); venue.store = st;
                venue.streetViews = roomRoot.GetComponentsInChildren<Renderer>(true).Where(r => r.name == "Window view").ToArray();
                venue.streetDay = cafeDay; venue.streetDusk = cafeDusk;
                var its = root.GetComponentsInChildren<SidInteractable>(true);
                Log.Add("bank: " + BkRootName + " in " + building.name + " at " + building.position.ToString("F1") + ", " + its.Count(i => i.kind == SidKind.Bank && i.id == "seat") + " seats, room at y " + BkRoomY);
                BkLog.Add("venue " + building.name + " at " + building.position.ToString("F2") + " yaw " + building.eulerAngles.y.ToString("F0")
                    + "; seats inside " + its.Count(i => i.kind == SidKind.Bank && i.id == "seat") + ", outside " + its.Count(i => i.kind == SidKind.Seat)
                    + "; tellers " + its.Count(i => i.kind == SidKind.Bank && i.id == "teller") + ", atms " + its.Count(i => i.kind == SidKind.Bank && i.id == "atm")
                    + ", service " + its.Count(i => i.kind == SidKind.Bank && i.id == "service") + ", consult " + its.Count(i => i.kind == SidKind.Bank && i.id == "consult")
                    + "; zones " + root.GetComponentsInChildren<SidBankZone>(true).Length
                    + "; lights " + roomRoot.GetComponentsInChildren<Light>(true).Length + "; room " + roomRoot.position.ToString("F1"));
            }
            finally { emitDir = keepDir; meshCount = keepCount; }
        }

        // ------------------------------------------------------------------ materials
        static Material BMat(string name, string shader)
        {
            string path = BkMats + name + ".mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            var sh = Shader.Find(shader); if (!sh) throw new Exception("missing shader " + shader);
            if (!m) { m = new Material(sh); AssetDatabase.CreateAsset(m, path); } else m.shader = sh;
            m.name = name; m.enableInstancing = true;
            EditorUtility.SetDirty(m);
            return m;
        }

        static Material BkUpholstery(string name, string hex)
        {
            var src = AssetDatabase.LoadAssetAtPath<Material>("Assets/Sidney/Materials/M_Upholstery.mat");
            if (!src) return null;
            var m = BMat(name, src.shader.name);
            m.CopyPropertiesFromMaterial(src);
            if (m.HasProperty("_Color")) m.SetColor("_Color", H(hex));
            EditorUtility.SetDirty(m);
            return m;
        }

        static void BkAssets()
        {
            bkGlow = BMat("M_BankGlow", "Standard");
            bkGlow.color = SidUI.Hex("#FFE9C2"); bkGlow.EnableKeyword("_EMISSION"); bkGlow.SetColor("_EmissionColor", new Color(2.3f, 1.75f, 1.05f));
            bkGlow.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None; bkGlow.SetFloat("_Glossiness", 0.3f);
            bkScreen = BMat("M_BankScreen", "Standard");
            bkScreen.color = SidUI.Hex("#8FC8EE"); bkScreen.EnableKeyword("_EMISSION"); bkScreen.SetColor("_EmissionColor", new Color(0.35f, 0.75f, 1.5f));
            bkScreen.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None; bkScreen.SetFloat("_Glossiness", 0.5f);
            bkUph = BkUpholstery("M_BankUpholsteryCream", "#F2E2C4");           // the waiting-area armchairs: cream
            bkUphBlue = BkUpholstery("M_BankUpholsteryBlue", "#8FA8C6");        // the consultation chairs: soft blue
            bkUphNavy = BkUpholstery("M_BankUpholsteryNavy", "#56627E");        // the ATM-corner chairs and the staff chairs: slate
            var shared = AssetDatabase.LoadAssetAtPath<Material>("Assets/Sidney/Materials/M_GlassClear.mat");
            bkGlassMat = AssetDatabase.LoadAssetAtPath<Material>(SidneyScenePolish.KitGlassPath) ?? shared;
            AssetDatabase.SaveAssets();
        }

        /// <summary>Swaps a café model's upholstery for one of the bank's.</summary>
        static void BkTint(GameObject go, Material uph)
        {
            if (!go || !uph) return;
            foreach (var r in go.GetComponentsInChildren<MeshRenderer>())
            {
                var mats = r.sharedMaterials; bool swap = false;
                for (int i = 0; i < mats.Length; i++) if (mats[i] && mats[i].name == "M_Upholstery") { mats[i] = uph; swap = true; }
                if (swap) r.sharedMaterials = mats;
            }
        }

        // ------------------------------------------------------------------ interaction points and zones
        static SidInteractable BkSeat(Transform parent, Vector3 seatPos, Quaternion facing, string label, float top, float radius)
        {
            var sp = new GameObject("SeatPoint").transform; sp.SetParent(parent, true); sp.SetPositionAndRotation(seatPos, facing);
            var g = new GameObject(label); g.transform.SetParent(parent, true); g.transform.position = seatPos + Vector3.up * 0.55f;
            var it = g.AddComponent<SidInteractable>(); it.kind = SidKind.Bank; it.id = "seat"; it.label = label; it.verb = "Sit"; it.key = "E";
            it.radius = radius; it.seat = sp; it.seatTop = top;
            return it;
        }
        static SidInteractable BkPoint(Transform parent, string id, string label, string verb, Vector3 pos, float radius)
        {
            var g = new GameObject(label + " (" + id + ")"); g.transform.SetParent(parent, true); g.transform.position = pos;
            var it = g.AddComponent<SidInteractable>(); it.kind = SidKind.Bank; it.id = id; it.label = label; it.verb = verb; it.key = "E"; it.radius = radius;
            return it;
        }
        static SidBankZone BkZone(Transform parent, string name, SidBankZone.Kind kind, Matrix4x4 F, Vector3 centre, Vector3 size, IEnumerable<SidInteractable> points)
        {
            var g = new GameObject("Zone " + name); g.transform.SetParent(parent, false);
            g.transform.SetPositionAndRotation(F.MultiplyPoint3x4(centre), F.rotation);
            var z = g.AddComponent<SidBankZone>(); z.kind = kind; z.size = size; z.points = points.Where(p => p).ToArray();
            return z;
        }
    }
}
