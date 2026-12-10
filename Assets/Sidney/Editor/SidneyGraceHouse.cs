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
    /// <summary>Grace's House (ticket 14J, Dec 2026; Reports/Sidney/GraceHouse/README.md): the home of Grace Mitchell, the town's
    /// dressmaker, on the waterfront side of Needle Street, where the storybook cottage (cozy_cottage_8) and the two
    /// old buildings Buildings Update 1.0 cleared stood.  A visitable home: nobody can buy it, everyone can go in (alone or online),
    /// and Grace is in, in her studio, in the evening.
    ///
    /// The data: a layout POI {"kind": "estate", "id": "grace"} (the kit cozy_grace_0, its pivot and yaw, the owner); the kit's meta
    /// gives the lot ("site", in the model's frame).  plan_grace_house.py writes it, with the approved removals.
    ///
    /// The producer, <see cref="GraceHouse"/>, run by SidneyPolish.Run on every town build and by <see cref="InstallGraceHouse"/> on
    /// the saved scene (idempotent; the root is made again):
    /// · the house, garden, fences and front walk (one model, make_buildings.py / grace_house.py) at its own size, on the ground,
    ///   with its collision (SidneyMeshRepair.CollisionMesh: no plants, no lantern glass);
    /// · the lot cleared of what the old lots left in it: the old garden dividers (the town's white boundaries and the chunks' baked
    ///   fences) inside the site, keeping the lines it shares with its neighbours (west and back), and the two-lot dividers;
    /// · the rooms below the town (SidneyGraceHouseRooms.cs) and the doors: the front door, and the French doors onto the terrace;
    /// · a map place (SidStore, Kind.Residence), the door badge, and Grace's home: her home door is the front gate path, and once
    ///   home she stands in her studio (SidNPC.homeInside).</summary>
    public static partial class SidneyPolish
    {
        const string GhGen = "Assets/Sidney/Town/Generated/GraceHouse";
        const string GhSiteGen = "Assets/Sidney/Town/Generated/GraceHouseSite";
        const float GhRoomY = -152f;                  // below the department store (-140), the stitchery (-128) ...
        static readonly List<string> GhLog = new List<string>();

        internal class GhData
        {
            public Dictionary<string, object> poi;
            public string id, label, owner, kit;
            public Vector2 pivot; public float yaw;
            public float x0, x1, y0, y1;              // the lot in the model frame (x right, y = towards the street)
            public float floor = 0.55f, w, d;
            public Vector2 door;
            public Quaternion Rot => Quaternion.Euler(0, yaw, 0);
            /// <summary>A point in the model frame (x, height, y towards the front) in the world, at the house's ground height.</summary>
            public Vector3 W(float x, float h, float y, float ground) => new Vector3(pivot.x, ground, pivot.y) + Rot * new Vector3(x, h, y);
            public bool OnSite(Vector3 p, float margin = 0f)
            {
                var l = Quaternion.Inverse(Rot) * (p - new Vector3(pivot.x, 0, pivot.y));
                return l.x > x0 - margin && l.x < x1 + margin && l.z > y0 - margin && l.z < y1 + margin;
            }
        }

        internal static GhData GhLoad()
        {
            var layout = SidneyTownBuilder.Layout ?? SidneyTownBuilder.LoadLayout();
            var poi = layout.L("pois").OfType<Dictionary<string, object>>().FirstOrDefault(p => p.S("kind") == "estate" && p.S("id") == SidGraceHouse.EstateId);
            if (poi == null) return null;
            var g = new GhData { poi = poi, id = poi.S("id"), label = poi.S("label"), owner = poi.S("owner"), kit = poi.S("kit") };
            var pos = poi.V3("pos"); g.pivot = new Vector2(pos.x, pos.z); g.yaw = poi.F("yaw");
            var ta = AssetDatabase.LoadAssetAtPath<TextAsset>("Assets/Sidney/Resources/sidney_buildings_meta.json");
            var meta = ta ? ((Dictionary<string, object>)SidneyJson.Parse(ta.text)).TryGetValue(g.kit, out var mo) ? mo as Dictionary<string, object> : null : null;
            if (meta == null) throw new Exception("Grace's House: the kit " + g.kit + " has no entry in sidney_buildings_meta.json");
            var site = meta.L("site").Select(v => Convert.ToSingle(v)).ToArray();
            g.x0 = site[0]; g.x1 = site[1]; g.y0 = site[2]; g.y1 = site[3];
            g.floor = meta.Has("floor") ? meta.F("floor") : 0.55f; g.w = meta.F("w"); g.d = meta.F("d");
            var door = (meta.L("doors")?.FirstOrDefault() as List<object>) ?? new List<object> { 0.0, 0.08 };
            g.door = new Vector2(Convert.ToSingle(door[0]), Convert.ToSingle(door[1]));
            return g;
        }

        // ------------------------------------------------------------------ the saved scene
        /// <summary>Ticket 14J on the saved scene, in order: (1) the storybook house(s) standing on the estate's lot go and their
        /// housing plot loses its house; (2) SidneyHousing.InstallHouseTypes takes that plot away (with its rooms below the town) and
        /// pairs the neighbouring lots again; (3) SidneyRebuild.RunBuildingsUpdate cuts the data's "open" lots out of the chunk meshes
        /// (the Pier Hotel); (4) the sea areas (SidneySeaAreas), the props the data no longer lists on the lot and in the open water,
        /// the marina's references, then the estate itself (GraceHouse); (5) the navmesh and the map.  Idempotent.  Then PlayerOnly.</summary>
        [MenuItem("Sidney Harbor/Install Grace's House (saved scene)")]
        public static void InstallGraceHouse()
        {
            GhLog.Clear();
            GhLog.Add("SidneyPolish.InstallGraceHouse " + DateTime.Now.ToString("yyyy-MM-dd HH:mm"));
            Directory.CreateDirectory("Reports/Sidney/GraceHouse");
            bool ok = false;
            try
            {
                // (1) the lot's old house
                var scene = EditorSceneManager.OpenScene("Assets/Sidney/Scenes/Sidney.unity", OpenSceneMode.Single);
                var town = GameObject.Find("Sidney (town)"); if (!town) throw new Exception("Sidney (town) not found");
                SidneyTownBuilder.Root = town.transform; SidneyTownBuilder.LoadLayout();
                var g = GhLoad(); if (g == null) throw new Exception("no estate POI 'grace' in sidney_layout.json (run Tools/art_scripts/town/plan_grace_house.py)");
                var housing = Object.FindAnyObjectByType<SidHousing>();
                int houses = 0;
                foreach (var t in town.GetComponentsInChildren<Transform>(true).Where(t => t.name.StartsWith("cozy_", StringComparison.Ordinal) && t.parent
                    && (t.parent.name == "Storybook buildings" || t.parent.name == "Cozy buildings") && g.OnSite(t.position, -0.5f)).ToList())
                {
                    if (housing)
                        foreach (var p in housing.plots.Where(p => p.existingHouse == t.gameObject))
                        {
                            foreach (var y in p.existingYard.Where(y => y).ToList()) { GhLog.Add("  plot " + p.id + ": its yard piece " + y.name + " at " + y.transform.position.ToString("F2") + " goes with it"); Object.DestroyImmediate(y); }
                            p.existingYard.Clear(); p.buildOnlyYard.Clear(); p.existingHouse = null;
                            GhLog.Add("plot " + p.id + " (" + p.label + ") lost its house: the lot is Grace's House's now");
                        }
                    if (housing) housing.neighborhoodBackdropHomes.Remove(t.gameObject);
                    GhLog.Add("removed the storybook house " + t.name + " (" + t.parent.name + ") at " + t.position.ToString("F2"));
                    Object.DestroyImmediate(t.gameObject); houses++;
                }
                if (housing) EditorUtility.SetDirty(housing);
                GhLog.Add("step 1: " + houses + " house(s) removed from the lot");
                EditorSceneManager.MarkSceneDirty(scene); EditorSceneManager.SaveScene(scene);

                // (2) the housing plots: the lot without a house goes, the neighbours pair again
                SidneyHousing.InstallHouseTypes();
                GhLog.Add("step 2: housing plots measured again (Reports/Sidney/Update2/housing-house-types.txt)");

                // (3) the "open" lots: the Pier Hotel cut out of the chunk meshes
                if (!SidneyRebuild.RunBuildingsUpdate(true)) throw new Exception("SidneyRebuild.RunBuildingsUpdate failed (Reports/Sidney/BuildingsUpdate/saved-scene-install.txt)");
                GhLog.AddRange(SidneyRebuild.Log.Where(l => l.Contains("open ground") || l.StartsWith("summary") || l.StartsWith("REVIEW") || l.Contains("removed")).Select(l => "  " + l));
                GhLog.Add("step 3: the data's open lots done");

                // (4) open water, the props the data no longer lists, the marina's references, the estate
                scene = EditorSceneManager.OpenScene("Assets/Sidney/Scenes/Sidney.unity", OpenSceneMode.Single);
                town = GameObject.Find("Sidney (town)"); SidneyTownBuilder.Root = town.transform;
                var layout = SidneyTownBuilder.LoadLayout();
                SidneyCozyTown.LoadData(); SidCozyData.Load();
                Physics.SyncTransforms();
                SidneySeaAreas.Apply(town.transform);
                GhLog.AddRange(SidneySeaAreas.Log.Select(l => "  " + l));
                GhClearScene(town.transform, layout, g);
                var game = GameObject.Find("Sidney Game");
                var portals = game ? game.transform.Find("Lived-in pass/Rooms behind doors") : null;
                if (!portals) throw new Exception("Sidney Game/Lived-in pass/Rooms behind doors not found");
                GhInitMaterials();
                Physics.SyncTransforms();
                GraceHouse(portals);
                Physics.SyncTransforms();
                // the street lights again (one stood on the Pier Hotel's roof; the free-spot test sees the house and its fence)
                SidneyTownBuilder.PropsRoot = town.transform.Find("Props");
                SidneyStreetLights.Log.Clear(); SidneyStreetLights.Place(SidneyTownBuilder.PropsRoot);
                GhLog.AddRange(SidneyStreetLights.Log.Where(l => !l.StartsWith("PASS")).Take(12).Select(l => "  street lights: " + l));
                Physics.SyncTransforms();
                EditorSceneManager.MarkSceneDirty(scene); EditorSceneManager.SaveScene(scene); AssetDatabase.SaveAssets();

                // (5) the navmesh (townsfolk walk round the house and the new shore) and the map
                var nav = Object.FindAnyObjectByType<SidNavMesh>();
                if (!nav) throw new Exception("no navigation loader in the saved scene");
                var hidden = SidneyHousing.PrepareNavBake();
                try { nav.data = SidneyGameBuilder.BakeNavMesh(); }
                finally { SidneyHousing.RestoreNavBake(hidden); }
                EditorUtility.SetDirty(nav);
                GhLog.Add("navmesh baked again");
                EditorSceneManager.MarkSceneDirty(scene); EditorSceneManager.SaveScene(scene); AssetDatabase.SaveAssets();
                if (SystemInfo.graphicsDeviceType != GraphicsDeviceType.Null) { SidneyGameBuilder.RenderMap(null); GhLog.Add("map drawn again"); }
                else GhLog.Add("REVIEW map NOT drawn again: run with -Graphics (B25: a headless render writes a blank map)");
                ok = true;
                GhLog.Add("OK");
            }
            catch (Exception e) { GhLog.Add("EXCEPTION " + e); Debug.LogException(e); }
            File.WriteAllLines("Reports/Sidney/GraceHouse/install.txt", GhLog);
            foreach (var l in GhLog) Debug.Log("SIDNEY_GRACE " + l);
            if (Application.isBatchMode) EditorApplication.Exit(ok ? 0 : 1);
        }

        /// <summary>The materials and art the venue producers share (as InstallStitchery sets them up).</summary>
        static void GhInitMaterials()
        {
            SidneyCozyTown.LoadData();
            toy = SidneyCozyTown.ToyMat("M_InteriorToy", Color.white);
            glow = SidneyCozyTown.StdMat("M_InteriorGlow", SidUI.Hex("#FFF3D6"), new Color(2.4f, 1.9f, 1.2f));
            glass = SidneyCozyTown.StdMat("M_DisplayGlass", SidUI.Hex("#DDEFF4"), new Color(0.12f, 0.16f, 0.18f));
            signFont = AssetDatabase.LoadAssetAtPath<Font>("Assets/Sidney/Resources/Fonts/Nunito-ExtraBold.ttf");
            if (rng == null) rng = new System.Random(909);
            MarkerArt();
        }

        /// <summary>The saved scene only: what the data no longer lists.  Layout props (by id and position) on the estate's lot and in
        /// the open water; the marina's boats (also the ones another pass dressed as harbour boats: every HarborFloat in open water);
        /// the gangway's ramp and rail colliders; and the marina's postcard point, which moves with its data.  A rebuild never makes them.</summary>
        static void GhClearScene(Transform town, Dictionary<string, object> layout, GhData g)
        {
            var areas = SidneySeaAreas.Load(layout);
            var listed = layout.L("props").OfType<Dictionary<string, object>>().Select(p => (id: p.S("id"), pos: p.V3("pos"))).ToList();
            var ids = new HashSet<string>(listed.Select(p => p.id));
            bool Listed(Transform t) => listed.Any(p => p.id == t.name && new Vector2(p.pos.x - t.position.x, p.pos.z - t.position.z).magnitude < 0.6f);
            int props = 0, boats = 0, cols = 0;
            var propRoot = town.Find("Props");
            if (propRoot)
                // (every prop the layout made is a child of Props (lamps of Props/Lamps): one the data no longer lists, whatever its id was -
                // the breakwater's end light, the boats - goes when it stands on the lot or in the open water)
                foreach (var t in propRoot.GetComponentsInChildren<Transform>(true).Where(t => t && t.parent && (t.parent == propRoot && t.childCount < 40 || t.parent.name == "Lamps" && t.parent.parent == propRoot && ids.Contains(t.name))).ToList())
                {
                    if (!t) continue;
                    bool site = g.OnSite(t.position), sea = SidneySeaAreas.InSea(areas, t.position);
                    if (!site && !sea || Listed(t)) continue;
                    GhLog.Add("  removed " + t.name + " at " + t.position.ToString("F2") + " (" + (site ? "the estate's lot" : "open water") + "; no longer in sidney_layout.json)");
                    Object.DestroyImmediate(t.gameObject); props++;
                }
            // MBX-3: one mailbox for the lot. The old lots' posts were moved out onto the plaza by earlier passes (their data entries
            // are gone): any unlisted post on the lot or its frontage, out to 6 m in front of it, goes
            if (propRoot)
                foreach (var t in propRoot.Cast<Transform>().Where(t => t.name == "mailbox_post" && !Listed(t)).ToList())
                {
                    var l = Quaternion.Inverse(g.Rot) * (t.position - new Vector3(g.pivot.x, 0, g.pivot.y));
                    if (l.x < g.x0 || l.x > g.x1 || l.z < g.y0 || l.z > g.y1 + 6f) continue;
                    GhLog.Add("  removed the old lot's mailbox at " + t.position.ToString("F2") + " (no longer in sidney_layout.json; the estate's own stands by its gate)");
                    Object.DestroyImmediate(t.gameObject); props++;
                }
            foreach (var f in Object.FindObjectsByType<HarborFloat>(FindObjectsInactive.Include, FindObjectsSortMode.None).Where(f => f && SidneySeaAreas.InSea(areas, f.transform.position) && f.transform.position.z > 60).ToList())
            {
                if (!f) continue;
                var go = PrefabUtility.GetOutermostPrefabInstanceRoot(f.gameObject) ?? f.gameObject;
                GhLog.Add("  removed the moored boat " + go.name + " at " + go.transform.position.ToString("F1") + " (open water)");
                Object.DestroyImmediate(go); boats++;
            }
            var colRoot = town.Find("Colliders");
            if (colRoot)
                foreach (var t in colRoot.Cast<Transform>().Where(t => (t.name.StartsWith("Collider ramp", StringComparison.Ordinal) || t.name.StartsWith("Collider rail", StringComparison.Ordinal))
                    && SidneySeaAreas.InSea(areas, t.position)).ToList())
                { GhLog.Add("  removed " + t.name + " at " + t.position.ToString("F1") + " (open water)"); Object.DestroyImmediate(t.gameObject); cols++; }
            // the old lots' garden dividers inside the site and the two-lot dividers (a full build cuts them in GraceHouse too)
            // (the marina postcard and the taxi stand's call point carry the place's name)
            var postcard = layout.L("pois").OfType<Dictionary<string, object>>().FirstOrDefault(p => p.S("kind") == "postcard" && p.S("id") == "marina");
            foreach (var it in Object.FindObjectsByType<SidInteractable>(FindObjectsInactive.Include, FindObjectsSortMode.None).Where(i => i.id == "marina"))
            {
                if (it.kind == SidKind.Landmark && postcard != null)
                {
                    it.transform.position = postcard.V3("pos") + Vector3.up * 1.0f; it.label = postcard.S("label");
                    GhLog.Add("  postcard point 'marina' now '" + it.label + "' at " + it.transform.position.ToString("F1"));
                    EditorUtility.SetDirty(it);
                }
                else if (it.label != null && it.label.Contains("Port Sidney Marina")) { it.label = it.label.Replace("Port Sidney Marina", "Harbour Promenade"); EditorUtility.SetDirty(it); GhLog.Add("  taxi point 'marina' renamed: " + it.label); }
            }
            foreach (var t in Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None).Where(t => t && t.name.Contains("Port Sidney Marina")).ToList())
            { t.name = t.name.Replace("Port Sidney Marina", "Harbour Promenade"); GhLog.Add("  renamed " + t.name); }
            // collision-only ground the marina passes made (its deck collision): it goes with the deck
            foreach (var mc in town.GetComponentsInChildren<MeshCollider>(true).Where(c => c && c.name.StartsWith("Ground", StringComparison.Ordinal) && !c.GetComponent<MeshRenderer>()
                && SidneySeaAreas.InSea(areas, c.bounds.center) && SidneySeaAreas.InSea(areas, c.bounds.min) && SidneySeaAreas.InSea(areas, c.bounds.max)).ToList())
            { GhLog.Add("  removed the collision-only " + mc.name + " at " + mc.bounds.center.ToString("F1") + " (open water)"); Object.DestroyImmediate(mc.gameObject); cols++; }
            // the props the data lists on the lot that the saved scene does not have yet (the estate's trees and mailbox)
            int added = 0;
            if (propRoot)
                foreach (var p in layout.L("props").OfType<Dictionary<string, object>>().Where(p => g.OnSite(p.V3("pos"))))
                {
                    string id = p.S("id"); var pos = p.V3("pos");
                    if (propRoot.Cast<Transform>().Any(t => t.name == id && new Vector2(t.position.x - pos.x, t.position.z - pos.z).magnitude < 0.6f)) continue;
                    string path = id.EndsWith("_tree", StringComparison.Ordinal) ? "Assets/Sidney/Props/tree_" + p.S("species", "maple") + "_0.fbx" : "Assets/Sidney/Props/" + id + ".fbx";
                    var prefab = SidneyTownBuilder.Prefab(path); if (!prefab) { GhLog.Add("  REVIEW no model " + path + " for " + id); continue; }
                    var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab); go.name = id;
                    go.transform.SetParent(propRoot, false);
                    go.transform.SetPositionAndRotation(pos, Quaternion.Euler(0, p.F("yaw"), 0)); go.transform.localScale = Vector3.one * p.F("scale", 1);
                    SidneyTownBuilder.Configure(go, id, p);
                    GhLog.Add("  added " + id + " at " + pos.ToString("F2") + " (listed in sidney_layout.json on the lot)"); added++;
                }
            GhLog.Add("scene clean-up: " + props + " props, " + boats + " moored boats, " + cols + " gangway and deck colliders removed; " + added + " props of the lot added");
        }

        internal static void UpdateGraceFrontage(Transform town, SidGraceHouse house, Dictionary<string, object> layout)
        {
            var g = GhLoad();
            var old = house.building.position;
            var turn = g.Rot * Quaternion.Inverse(house.building.rotation);
            var target = g.W(0, old.y, 0, 0);
            GhClearScene(town, layout, g);
            // Doors, destinations, map pin and both furnished floors belong to this root.
            // Keep their references intact while moving their shared frame.
            foreach (Transform part in house.transform)
                part.SetPositionAndRotation(target + turn * (part.position - old), turn * part.rotation);
            house.upperFloorDelta = turn * house.upperFloorDelta;
            house.groundFloorDelta = turn * house.groundFloorDelta;
            for (int i = 0; i < house.outward.Length; i++) house.outward[i] = turn * house.outward[i];
            var exit = house.GetComponentsInChildren<SidInteractable>(true).Single(i => i.kind == SidKind.Door && i.target == house.store.outside);
            exit.label = "Back out to " + g.poi.S("street");
            foreach (var npc in Object.FindObjectsByType<SidNPC>(FindObjectsInactive.Include, FindObjectsSortMode.None).Where(n => n.castId == g.owner))
                npc.homeDoor = house.store.outside.position;
            Physics.SyncTransforms();
            GhClearSite(town, g);
            GhSettleProps(town, g);
            Physics.SyncTransforms();
        }

        // ------------------------------------------------------------------ the producer
        internal static void GraceHouse(Transform portals)
        {
            var g = GhLoad();
            if (g == null) { Log.Add("grace's house: no estate POI"); GhLog.Add("no estate POI"); return; }
            foreach (var old in portals.Cast<Transform>().Where(t => t.name == SidGraceHouse.RootName).ToList()) Object.DestroyImmediate(old.gameObject);
            var keepDir = emitDir; int keepCount = meshCount;
            if (AssetDatabase.IsValidFolder(GhGen)) AssetDatabase.DeleteAsset(GhGen);
            Directory.CreateDirectory(GhGen);
            AssetDatabase.Refresh();
            emitDir = GhGen; meshCount = 0;
            try
            {
                CafeAssets();               // the café's models and materials (hydrangeas, plants, pendants, armchairs), reused
                BkAssets();                 // the shared venue materials
                var town = SidneyTownBuilder.Root ? SidneyTownBuilder.Root : GameObject.Find("Sidney (town)")?.transform;
                var root = new GameObject(SidGraceHouse.RootName).transform; root.SetParent(portals);
                // the ground under the house: the lot's paving and lawn (the lowest of a few samples under the front of the house, so
                // nothing floats; the model's lawn sheet covers the old paving's few centimetres)
                var samples = new[] { new Vector2(-6, -1), new Vector2(0, -1), new Vector2(6, -1), new Vector2(-6, -12), new Vector2(6, -12), new Vector2(g.door.x, 2) }
                    .Select(p => { var w = g.W(p.x, 0, p.y, 0); return SidneyCozyTownGround(w.x, w.z); }).ToList();
                float ground = Mathf.Clamp(samples.Min(), 0.05f, 0.3f);
                GhLog.Add("ground under the house: " + string.Join(", ", samples.Select(s => s.ToString("F3"))) + " -> pivot y " + ground.ToString("F3"));
                var building = GhBuilding(root, g, ground);
                GhClearSite(town, g);
                GhSettleProps(town, g);
                // the rooms below the town, their doors and the way in and out
                var F = Matrix4x4.TRS(new Vector3(g.pivot.x, GhRoomY, g.pivot.y), g.Rot, Vector3.one);
                var rooms = GhRooms(root, F, out var roomRoot, out var spots);
                GhBakeViews(g, ground);
                var house = root.gameObject.AddComponent<SidGraceHouse>();
                // the front door: on the porch; out onto the front walk, facing the street
                var outside = Spot(root, "Outside " + g.label, g.W(g.door.x, 0.08f, 4.5f, ground), g.yaw);
                Door(root, g.W(g.door.x, g.floor + 0.8f, 2.9f, ground), g.label, "Visit", spots["arrive"], true, 2.4f);
                Door(roomRoot, spots["exitDoor"].position, "Back out to " + g.poi.S("street"), "Leave", outside, false, 1.8f);
                // the French doors to the terrace: in from the terrace, out onto it
                var terrace = Spot(root, "Terrace " + g.label, g.W(7.6f, 0.32f, -14.6f, ground), g.yaw + 180f);
                Door(root, g.W(7.6f, 1.3f, -13.9f, ground), g.label + " (the terrace doors)", "Visit", spots["backArrive"], true, 2.0f);
                Door(roomRoot, spots["backExitDoor"].position, "Out to the terrace", "Go out", terrace, false, 1.6f);
                Marker(root, g.W(g.door.x, g.floor + 2.9f, 1.6f, ground), SidStore.Kind.Home);
                var st = root.gameObject.AddComponent<SidStore>(); st.id = SidGraceHouse.StoreId; st.label = g.label; st.kind = SidStore.Kind.Residence;
                st.outside = outside; st.room = roomRoot.GetComponent<SidRoom>();
                house.store = st; house.building = building.transform; house.terrace = terrace;
                // the see-through windows: a point in the rooms (ground floor, or the upper floor 40 m east of it) and the same point in the house
                house.roomFrame = roomRoot; house.upperFloorX = GhUpperX;
                house.groundFloorDelta = new Vector3(0, ground + g.floor - GhRoomY, 0);
                house.upperFloorDelta = new Vector3(0, ground + g.floor + 3.0f - GhRoomY, 0) - g.Rot * new Vector3(GhUpperX, 0, 0);
                house.views = roomRoot.GetComponentsInChildren<Renderer>(true).Where(r => r.name == "Window view").ToArray();
                house.viewDay = ghViewDay; house.viewDusk = ghViewDusk;
                house.baked = house.views.Any(r => r.sharedMaterial && r.sharedMaterial.shader && r.sharedMaterial.shader.name == "Sidney/WindowView");
                // the daylight: each window's floor patch and the way out of it (the sun shines in when it stands on that side)
                house.patches = ghWindows.Select(w => w.patch).ToArray();
                house.outward = ghWindows.Select(w => g.Rot * (w.side.alongX ? new Vector3(0, 0, -w.side.n) : new Vector3(-w.side.n, 0, 0))).ToArray();
                house.daylights = roomRoot.GetComponentsInChildren<Light>(true).Where(l => l.name.StartsWith("Window daylight", StringComparison.Ordinal)).ToArray();
                house.pendants = roomRoot.GetComponentsInChildren<Light>(true).Where(l => l.name == "Pendant light").ToArray();
                // Grace: her home door is her front walk; at home she is in her studio
                int folk = 0;
                foreach (var npc in Object.FindObjectsByType<SidNPC>(FindObjectsInactive.Include, FindObjectsSortMode.None).Where(n => n.castId == g.owner))
                {
                    npc.homeDoor = outside.position; npc.homeInside = spots["owner"]; EditorUtility.SetDirty(npc); folk++;
                    GhLog.Add("resident " + npc.castId + ": home door " + npc.homeDoor.ToString("F2") + ", at home in the studio " + spots["owner"].position.ToString("F1"));
                }
                if (folk == 0) GhLog.Add("REVIEW no townsperson '" + g.owner + "' in the scene to live here");
                var its = root.GetComponentsInChildren<SidInteractable>(true);
                Log.Add("grace's house: " + building.name + " at " + building.transform.position.ToString("F2") + ", " + its.Count(i => i.kind == SidKind.Seat) + " seats, rooms at y " + GhRoomY);
                GhLog.Add("estate " + g.kit + " at " + building.transform.position.ToString("F3") + " yaw " + g.yaw + "; doors " + its.Count(i => i.kind == SidKind.Door)
                    + " (front in/out, terrace in/out, stairs up/down); seats " + its.Count(i => i.kind == SidKind.Seat) + "; points " + its.Count(i => i.kind == SidKind.Visit)
                    + "; lights " + roomRoot.GetComponentsInChildren<Light>(true).Length + "; rooms " + rooms);
            }
            finally { emitDir = keepDir; meshCount = keepCount; }
        }

        /// <summary>The lot's layout props (its trees, its mailbox) stand on the estate's lawn sheet, not in it (FUR-4).</summary>
        static void GhSettleProps(Transform town, GhData g)
        {
            var props = town ? town.Find("Props") : null; if (!props) return;
            Physics.SyncTransforms();
            foreach (var t in props.Cast<Transform>().Where(t => g.OnSite(t.position)))
            {
                var hits = Physics.RaycastAll(new Vector3(t.position.x, t.position.y + 2f, t.position.z), Vector3.down, 4f, ~0, QueryTriggerInteraction.Ignore)
                    .Where(h => h.collider.GetComponentInParent<SidGraceHouse>() || h.collider.name.StartsWith("Ground", StringComparison.Ordinal)).ToList();
                if (hits.Count == 0) continue;
                float y = hits.Max(h => h.point.y);
                if (Mathf.Abs(y - t.position.y) > 0.005f && Mathf.Abs(y - t.position.y) < 0.3f) { t.position = new Vector3(t.position.x, y, t.position.z); GhLog.Add("  " + t.name + " at " + t.position.ToString("F2") + " stands on the lawn"); }
            }
        }

        /// <summary>The model on its lot: own size, never stretched; collision without plants and lantern glass.</summary>
        static GameObject GhBuilding(Transform root, GhData g, float ground)
        {
            string path = "Assets/Sidney/Town/Cozy/" + g.kit + ".fbx";
            if (SidneyRebuild.RemapToShared(path)) GhLog.Add(g.kit + ": its materials now point at the shared Sidney materials");
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (!prefab) throw new Exception("Grace's House: no model " + path);
            var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab); go.name = g.kit;
            go.transform.SetParent(root, false);
            go.transform.SetPositionAndRotation(new Vector3(g.pivot.x, ground, g.pivot.y), g.Rot);
            go.transform.localScale = Vector3.one;
            foreach (var r in go.GetComponentsInChildren<MeshRenderer>()) { r.shadowCastingMode = ShadowCastingMode.On; r.reflectionProbeUsage = ReflectionProbeUsage.Off; }
            foreach (var t in go.GetComponentsInChildren<Transform>(true))
                GameObjectUtility.SetStaticEditorFlags(t.gameObject, StaticEditorFlags.BatchingStatic | StaticEditorFlags.OccludeeStatic | StaticEditorFlags.OccluderStatic);
            SidneyScenePolish.RepairKit(go.transform);
            foreach (var mf in go.GetComponentsInChildren<MeshFilter>(true).Where(m => m.sharedMesh))
                mf.gameObject.AddComponent<MeshCollider>().sharedMesh = SidneyMeshRepair.CollisionMesh(mf);
            // the house's body (walls, roofs, windows) on a layer of its own: the window camera of the rooms below looks out through it
            foreach (var t in go.GetComponentsInChildren<Transform>(true).Where(t => t.name.EndsWith("_body", StringComparison.Ordinal)))
                foreach (var c in t.GetComponentsInChildren<Transform>(true)) c.gameObject.layer = SidGraceHouse.ExteriorLayer;
            return go;
        }

        /// <summary>The old lots' garden dividers inside the estate's lot: triangles of the town's white boundaries (and of the
        /// chunks' baked fence wood, before a build turns it white, and their low concrete or stone garden walls: anything of those
        /// materials standing more than 0.45 m off the ground) whose centre lies on the lot, 0.4 m in from its west and back
        /// lines (they are the neighbours' too and stay) and out to its street and promenade sides (the estate's own picket fence
        /// stands there); and the two-lot dividers on it.  Data-driven by the lot; idempotent.</summary>
        static void GhClearSite(Transform town, GhData g)
        {
            if (!town) return;
            int tris = 0, meshes = 0, dividers = 0;
            var yards = SidneyInfillStreets.EastResidentialBlock(SidneyTownBuilder.Layout);
            var bounds = new Bounds(g.W(g.x0, 0, g.y0, 0), Vector3.zero);
            foreach (float x in new[] { g.x0, g.x1 }) foreach (float z in new[] { g.y0, g.y1 })
                bounds.Encapsulate(g.W(x, 0, z, 0));
            if (yards.HasValue)
            {
                var r = yards.Value;
                bounds.Encapsulate(new Vector3(r.xMin, 0, r.yMin));
                bounds.Encapsulate(new Vector3(r.xMax, 0, r.yMax));
            }
            bool InYard(Vector3 p) => yards.HasValue && yards.Value.Contains(new Vector2(p.x, p.z));
            bool Inner(Vector3 w)
            {
                var l = Quaternion.Inverse(g.Rot) * (w - new Vector3(g.pivot.x, 0, g.pivot.y));
                return (InYard(w) || l.x > g.x0 + 0.4f && l.x < g.x1 + 0.6f && l.z > g.y0 + 0.4f && l.z < g.y1 + 0.6f) && w.y > 0.05f && w.y < 2.6f;
            }
            foreach (var mf in town.GetComponentsInChildren<MeshFilter>(true).ToList())
            {
                if (!mf || !mf.sharedMesh) continue;
                if (mf.name.StartsWith("Two-lot divider ", StringComparison.Ordinal) && (InYard(mf.transform.position) || g.OnSite(mf.GetComponent<Renderer>() ? mf.GetComponent<Renderer>().bounds.center : mf.transform.position)))
                { GhLog.Add("removed the two-lot divider " + mf.name + " on the lot"); Object.DestroyImmediate(mf.gameObject); dividers++; continue; }
                bool boundary = mf.name.Contains("WhiteBoundar") || mf.transform.parent && mf.transform.parent.name == "White residential boundaries";
                bool chunk = mf.name.StartsWith("Ground_", StringComparison.Ordinal);
                if (!boundary && !chunk) continue;
                var mr = mf.GetComponent<MeshRenderer>(); if (!mr) continue;
                var b = mr.bounds;
                if (b.max.x < bounds.min.x - 2 || b.min.x > bounds.max.x + 2 || b.max.z < bounds.min.z - 2 || b.min.z > bounds.max.z + 2) continue;
                var src = mf.sharedMesh; if (!src.isReadable) continue;
                var mats = mr.sharedMaterials; var v = src.vertices; var M = mf.transform.localToWorldMatrix;
                int removed = 0; var subs = new List<int[]>();
                for (int s = 0; s < src.subMeshCount; s++)
                {
                    var tri = src.GetTriangles(s);
                    string mat = s < mats.Length && mats[s] ? mats[s].name : "";
                    bool fence = boundary || mat.StartsWith("M_Wood", StringComparison.Ordinal) || mat.Contains("Boundary") || mat.Contains("Picket");
                    // the old lots' low garden walls (concrete, stone or brick standing up off the ground in the chunk)
                    bool wallMat = chunk && (mat.StartsWith("M_Concrete", StringComparison.Ordinal) || mat.StartsWith("M_Stone", StringComparison.Ordinal) || mat.Contains("Brick"));
                    if (!fence && !wallMat) { subs.Add(tri); continue; }
                    var keep = new List<int>(tri.Length);
                    for (int k = 0; k + 2 < tri.Length; k += 3)
                    {
                        var p0 = M.MultiplyPoint3x4(v[tri[k]]); var p1 = M.MultiplyPoint3x4(v[tri[k + 1]]); var p2 = M.MultiplyPoint3x4(v[tri[k + 2]]);
                        var w = (p0 + p1 + p2) / 3f;
                        bool raised = Mathf.Max(p0.y, Mathf.Max(p1.y, p2.y)) > 0.45f;
                        if (Inner(w) && (fence || raised)) { removed++; continue; }
                        keep.Add(tri[k]); keep.Add(tri[k + 1]); keep.Add(tri[k + 2]);
                    }
                    subs.Add(keep.ToArray());
                }
                if (removed == 0) continue;
                var dst = Object.Instantiate(src); dst.name = San(mf.name) + "_grace";
                dst.indexFormat = src.indexFormat; dst.subMeshCount = subs.Count;
                for (int s = 0; s < subs.Count; s++) dst.SetTriangles(subs[s], s);
                // (its own folder: GraceHouse makes GhGen again on every run, and the chunks keep these meshes)
                Directory.CreateDirectory(GhSiteGen);
                string p = GhSiteGen + "/" + dst.name + ".asset";
                var saved = AssetDatabase.LoadAssetAtPath<Mesh>(p);
                if (saved) { EditorUtility.CopySerialized(dst, saved); Object.DestroyImmediate(dst); dst = saved; }
                else AssetDatabase.CreateAsset(dst, p);
                mf.sharedMesh = dst;
                foreach (var mc in mf.GetComponents<MeshCollider>()) { mc.sharedMesh = null; mc.sharedMesh = dst; }
                EditorUtility.SetDirty(mf);
                tris += removed; meshes++;
                GhLog.Add("lot: " + removed + " old garden divider triangles of " + mf.name + " cut");
            }
            GhLog.Add("lot cleared: " + tris + " old divider triangles in " + meshes + " meshes, " + dividers + " two-lot dividers");
        }
    }
}
