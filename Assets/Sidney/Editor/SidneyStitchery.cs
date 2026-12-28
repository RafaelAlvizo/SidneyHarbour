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
    /// <summary>The Stitchery, on the corner of Beacon Avenue and Needle Street (the approved Stitchery concept:
    /// exterior, interior and room layout; see Reports/Sidney/Stitchery/README.md).  One producer for the whole venue
    /// (TOWN_RULES §4), built the way the Library and the Bank are:
    /// · the building: the shop POI hands Coastal Threads' lot to the venue ("venue": cozy_stitchery_0, "front": the facade
    ///   line).  SidneyRebuild cuts the old building out of the merged chunk meshes (venue lots; CutVenueLots on the saved
    ///   scene); this removes what it left (a kit building, shell colliders, the old shop's store root, its counter point, its
    ///   a-board) and builds the venue itself from vertex-coloured boxes (<see cref="MB"/>), no Blender;
    /// · the street front (SidneyStitcheryFront.cs): a cottage with a recessed porch, two striped awnings over display
    ///   windows (WIN-2: shallow lit displays, never a room), a maroon double door and the gable sign;
    /// · the room below the town (SidneyStitcheryRoom.cs), laid out as the approved room plan;
    /// · interaction points (SidKind.Stitchery) and zones (SidStitcheryZone) for the shopping and embroidery gameplay to come.
    /// Runs inside SidneyPolish.Run on every town build and, for the saved scene, from InstallStitchery (idempotent).</summary>
    public static partial class SidneyPolish
    {
        const string StRootName = SidStitchery.VenueName;
        const string StKit = "cozy_stitchery_0";
        const string StGen = "Assets/Sidney/Town/Generated/Stitchery";
        const float StRoomY = -128f;                        // below the bank (-116), the library (-104), the café (-92), the restaurant (-80), the arcade (-68)
        const float StW = 8.1f, StD = 17.4f, StE = 3.6f;
        static readonly List<string> StLog = new List<string>();
        static Material stUphLav;

        // palette (the approved concept: sage siding, cream shingles, white trim, slate-blue roof, maroon doors, sign and awnings,
        // honey wood, peach walls, lavender rugs)
        static readonly Color StSage = H("#9BA98A"), StSageDk = H("#7F8F70"), StShingle = H("#E6DDB9"), StTrim = H("#FBF6EA"), StRoof = H("#4A4F6E"), StRoofLt = H("#60668A"),
            StMaroon = H("#7B3B4C"), StMaroonDk = H("#5E2B3A"), StMaroonLt = H("#A25469"), StCream = H("#F7EAD0"), StWood = H("#D9A15F"), StWoodDk = H("#B97B3C"), StWoodLt = H("#E8BC7C"),
            StLav = H("#C8B9E2"), StLavDk = H("#A793CC"), StPeach = H("#F3D8BC"), StGlassCol = H("#C6DDE6"), StBrass = H("#C79A3B");
        static readonly string[] StRainbow = { "#E8556B", "#F0894A", "#F4C542", "#A8D26B", "#5DBB8A", "#4FB3C8", "#5B8DE0", "#8E6FD6", "#C26AD0", "#F08CB5", "#F7B6C5", "#EBDDA8" };

        // ------------------------------------------------------------------ entry points
        [MenuItem("Sidney Harbor/Install The Stitchery (saved scene)")]
        public static void InstallStitchery()
        {
            StLog.Clear();
            Directory.CreateDirectory("Reports/Sidney/Stitchery");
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
                StLog.Add("old building: " + cut + " triangles cut from the chunk meshes (all venue lots; 0 once they are empty)");
                StLog.AddRange(SidneyRebuild.Log);
                StClearOld(town.transform, game.transform);
                Physics.SyncTransforms();
                Stitchery(portals);
                EditorSceneManager.MarkSceneDirty(scene); EditorSceneManager.SaveScene(scene); AssetDatabase.SaveAssets();
                StLog.Add("OK");
            }
            catch (Exception e) { StLog.Add("EXCEPTION " + e); Debug.LogException(e); }
            File.WriteAllLines("Reports/Sidney/Stitchery/install.txt", StLog);
            foreach (var l in StLog) Debug.Log("SIDNEY_STITCHERY " + l);
            if (Application.isBatchMode) EditorApplication.Exit(StLog.LastOrDefault() == "OK" ? 0 : 1);
        }

        static Dictionary<string, object> StPoi() => SidneyTownBuilder.Layout.L("pois").Cast<Dictionary<string, object>>()
            .FirstOrDefault(p => p.S("kind") == "shop" && p.S("id") == SidStitchery.StoreId && p.Has("venue"));

        /// <summary>The saved scene only: what Coastal Threads left on its lot (its kit building, the layout shell colliders, the old
        /// shop's store root, rooms and shop point, the a-board on the pavement).  A rebuild never makes them (the data has no shell
        /// colliders, and the lot belongs to a venue).  Seaside Florist's shared wall (x −39.8, the front-local −4.15 line) stays.</summary>
        static void StClearOld(Transform town, Transform game)
        {
            var poi = StPoi(); if (poi == null) throw new Exception("no stitchery shop POI with a venue in sidney_layout.json");
            var F = CafeFrontFrame(poi); var inv = F.inverse;
            var sz = poi.L("size"); float depth = (float)(double)sz[1] + 1.2f;
            bool InFootprint(Vector3 p) { var l = inv.MultiplyPoint3x4(p); return l.x > -4.0f && l.x < 4.5f && l.z < 0.4f && l.z > -depth; }
            bool OnFrontage(Vector3 p) { var l = inv.MultiplyPoint3x4(p); return l.x > -4.0f && l.x < 4.5f && l.z >= -0.5f && l.z < 4.5f; }
            foreach (var st in Object.FindObjectsByType<SidStore>(FindObjectsInactive.Include, FindObjectsSortMode.None).Where(s => s.id == "wardrobe" || (s.id == SidStitchery.StoreId && s.label != StRootName)).ToList())
            { StLog.Add("removed the old shop " + st.label + " (" + st.id + "): street front and room"); Object.DestroyImmediate(st.gameObject); }
            foreach (var it in Object.FindObjectsByType<SidInteractable>(FindObjectsInactive.Include, FindObjectsSortMode.None).Where(i => i.kind == SidKind.Shop && i.id == "wardrobe").ToList())
            { StLog.Add("removed the shop point " + it.name); Object.DestroyImmediate(it.gameObject); }
            foreach (var t in town.GetComponentsInChildren<Transform>(true).Where(t => t.name.StartsWith("cozy_") && t.parent && t.parent.name.IndexOf("building", StringComparison.OrdinalIgnoreCase) >= 0).ToList())
            {
                if (!t) continue;
                var l = inv.MultiplyPoint3x4(t.position);
                if (Mathf.Abs(l.x) < 16f && Mathf.Abs(l.z) < 8f) StLog.Add("candidate " + t.name + " (parent " + t.parent.name + ") at " + t.position.ToString("F2") + ", front-local " + l.ToString("F2"));
                if (t.name == StKit) { Object.DestroyImmediate(t.gameObject); StLog.Add("removed the earlier stitchery building"); continue; }
                if (Mathf.Abs(l.z) < 3.5f && l.x > -4.0f && l.x < 4.5f && !t.name.StartsWith("cozy_cafe") && !t.name.StartsWith("cozy_library") && !t.name.StartsWith("cozy_bank"))
                { StLog.Add("removed the old building " + t.name + " at " + t.position.ToString("F2")); Object.DestroyImmediate(t.gameObject); }
            }
            var cols = town.Find("Colliders");
            if (cols)
                foreach (var t in cols.Cast<Transform>().Where(t => t.name.StartsWith("Collider") && InFootprint(t.position)).ToList())
                { StLog.Add("removed shell collider at " + t.position.ToString("F1")); Object.DestroyImmediate(t.gameObject); }
            foreach (var t in town.GetComponentsInChildren<Transform>(true).Where(t => t && t.name.StartsWith("a_board") && OnFrontage(t.position)).ToList())
            { StLog.Add("removed " + t.name + " on the old shop's pavement at " + t.position.ToString("F1")); Object.DestroyImmediate(t.gameObject); }
        }

        // ------------------------------------------------------------------ the venue
        internal static void Stitchery(Transform portals)
        {
            var poi = StPoi();
            if (poi == null) { Log.Add("stitchery: no stitchery shop POI with a venue"); StLog.Add("no venue POI"); return; }
            foreach (var old in portals.Cast<Transform>().Where(t => t.name == StRootName).ToList()) Object.DestroyImmediate(old.gameObject);
            var keepDir = emitDir; int keepCount = meshCount;
            if (AssetDatabase.IsValidFolder(StGen)) AssetDatabase.DeleteAsset(StGen);
            Directory.CreateDirectory(StGen); Directory.CreateDirectory(BkMats);
            AssetDatabase.Refresh();
            emitDir = StGen; meshCount = 0;
            try
            {
                CafeAssets();               // the café's furniture models and materials, reused (chairs, tables, plants, planters, sconces)
                BkAssets();                 // the shared venue materials (warm glow, glass, upholstery) the bank made
                stUphLav = BkUpholstery("M_StitcheryUpholsteryLavender", "#BBA8DA");
                libRng = new System.Random(3131);
                var building = StBuilding(CafeFrontFrame(poi));
                var root = new GameObject(StRootName).transform; root.SetParent(portals);
                var f = building.forward; f.y = 0; f.Normalize();
                var room = StRoom(root, building.position - f * 6f, Quaternion.LookRotation(f).eulerAngles.y, out var arrive, out var roomRoot);
                StFront(root, building, arrive, out var outside);
                var exit = Door(roomRoot, room.L(0, 1.0f, room.hd - 0.35f), "Back out to " + SidneyTownBuilder.ShopStreet(SidStitchery.StoreId), "Leave", outside, false, 1.8f);
                foreach (var z in roomRoot.GetComponentsInChildren<SidStitcheryZone>(true).Where(z => z.kind == SidStitcheryZone.Kind.Entrance)) z.points = new[] { exit };
                var st = root.gameObject.AddComponent<SidStore>(); st.id = SidStitchery.StoreId; st.label = StRootName; st.kind = SidStore.Kind.Shop;
                st.outside = outside; st.room = roomRoot.GetComponent<SidRoom>();
                var venue = root.gameObject.AddComponent<SidStitchery>(); venue.store = st;
                venue.streetViews = roomRoot.GetComponentsInChildren<Renderer>(true).Where(r => r.name == "Window view").ToArray();
                venue.streetDay = cafeDay; venue.streetDusk = cafeDusk;
                var its = root.GetComponentsInChildren<SidInteractable>(true);
                Log.Add("stitchery: " + StRootName + " in " + building.name + " at " + building.position.ToString("F1") + ", " + its.Count(i => i.kind == SidKind.Stitchery && i.id == "seat") + " seats, room at y " + StRoomY);
                StLog.Add("venue " + building.name + " at " + building.position.ToString("F2") + " yaw " + building.eulerAngles.y.ToString("F0")
                    + "; seats inside " + its.Count(i => i.kind == SidKind.Stitchery && i.id == "seat") + ", outside " + its.Count(i => i.kind == SidKind.Seat)
                    + "; points " + string.Join(", ", its.Where(i => i.kind == SidKind.Stitchery && i.id != "seat").GroupBy(i => i.id).Select(g => g.Key + " " + g.Count()))
                    + "; zones " + root.GetComponentsInChildren<SidStitcheryZone>(true).Length
                    + "; lights " + roomRoot.GetComponentsInChildren<Light>(true).Length + "; room " + roomRoot.position.ToString("F1"));
                StStreetFurniture();
            }
            finally { emitDir = keepDir; meshCount = keepCount; }
        }

        /// <summary>Beacon Avenue street furniture, tidied with the Stitchery (idempotent; the layout JSON carries the same two edits for a rebuild):
        /// the bench beside Seaside Florist is gone, the bin outside Needle &amp; Thread is two metres further west, and the wharf taxi stand
        /// (sign and sittable bench) leaves the Stitchery's door for the pavement to the east, so no two benches overlap there.</summary>
        static void StStreetFurniture()
        {
            var props = SidneyTownBuilder.Root ? SidneyTownBuilder.Root.Find("Props") : null;
            if (props)
            {
                foreach (var t in props.Cast<Transform>().Where(t => t.name == "bench" && Vector2.Distance(new Vector2(t.position.x, t.position.z), new Vector2(-56.896f, -9.3f)) < 0.3f).ToList())
                { StLog.Add("street: bench beside Seaside Florist removed at " + t.position.ToString("F2")); Object.DestroyImmediate(t.gameObject); }
                foreach (var t in props.Cast<Transform>().Where(t => t.name == "bin" && Vector2.Distance(new Vector2(t.position.x, t.position.z), new Vector2(-127.431f, 8.6f)) < 0.3f).ToList())
                { t.position = new Vector3(-129.6f, t.position.y, t.position.z); StLog.Add("street: Needle & Thread bin moved to " + t.position.ToString("F2")); }
            }
            var stands = GameObject.Find("Taxi stands");
            var wharf = stands ? stands.transform.Find("Taxi stand wharf") : null;
            if (wharf)
            {
                var target = new Vector3(-32.2f, wharf.position.y, -11.11f);                       // the bench (1.4 m along the stand's x) sits centred on x -30.8
                if ((wharf.position - target).sqrMagnitude > 0.0004f) { wharf.position = target; StLog.Add("street: wharf taxi stand moved to " + target.ToString("F2")); }
            }
        }

        // ------------------------------------------------------------------ interaction points and zones
        static SidInteractable StSeat(Transform parent, Vector3 seatPos, Quaternion facing, string label, float top, float radius)
        {
            var sp = new GameObject("SeatPoint").transform; sp.SetParent(parent, true); sp.SetPositionAndRotation(seatPos, facing);
            var g = new GameObject(label); g.transform.SetParent(parent, true); g.transform.position = seatPos + Vector3.up * 0.55f;
            var it = g.AddComponent<SidInteractable>(); it.kind = SidKind.Stitchery; it.id = "seat"; it.label = label; it.verb = "Sit"; it.key = "E";
            it.radius = radius; it.seat = sp; it.seatTop = top;
            return it;
        }
        static SidInteractable StPoint(Transform parent, string id, string label, string verb, Vector3 pos, float radius)
        {
            var g = new GameObject(label + " (" + id + ")"); g.transform.SetParent(parent, true); g.transform.position = pos;
            var it = g.AddComponent<SidInteractable>(); it.kind = SidKind.Stitchery; it.id = id; it.label = label; it.verb = verb; it.key = "E"; it.radius = radius;
            return it;
        }
        static SidStitcheryZone StZone(Transform parent, string name, SidStitcheryZone.Kind kind, Matrix4x4 F, Vector3 centre, Vector3 size, IEnumerable<SidInteractable> points)
        {
            var g = new GameObject("Zone " + name); g.transform.SetParent(parent, false);
            g.transform.SetPositionAndRotation(F.MultiplyPoint3x4(centre), F.rotation);
            var z = g.AddComponent<SidStitcheryZone>(); z.kind = kind; z.size = size; z.points = points.Where(p => p).ToArray();
            return z;
        }
    }
}
