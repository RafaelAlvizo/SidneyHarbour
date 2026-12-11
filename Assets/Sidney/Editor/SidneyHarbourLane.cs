using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using SidneyHarbor.Game;
using Object = UnityEngine.Object;

namespace SidneyHarbor.EditorTools
{
    // Bring the shipped scene, with its installed housing and venue interiors, up to
    // date using the same layout, street, garden and neighbourhood producers as a town build.
    internal static partial class SidneyInfillStreets
    {
        [MenuItem("Sidney Harbor/Install Needle Street")]
        public static void Install()
        {
            var scene = EditorSceneManager.OpenScene("Assets/Sidney/Scenes/Sidney.unity");
            var town = GameObject.Find("Sidney (town)").transform;
            var layout = SidneyTownBuilder.LoadLayout();
            var roads = Footprints(layout);
            var props = town.Find("Props");
            SidneyTownBuilder.Root = town; SidneyTownBuilder.PropsRoot = props;
            SidneyCozyTown.LoadData(); SidCozyData.Load(); SidneySurface.Reload();
            var oldApartment = Object.FindObjectsByType<SidStore>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                .SingleOrDefault(s => s.id == "flats_13");
            if (oldApartment) Object.DestroyImmediate(oldApartment.gameObject);
            var story = town.GetComponentsInChildren<Transform>(true).First(t => t.name == "Storybook buildings");
            foreach (Transform t in story.Cast<Transform>().Where(t => OnRoad(roads, t.position)).ToArray())
                Object.DestroyImmediate(t.gameObject);
            var housing = Object.FindAnyObjectByType<SidHousing>();
            foreach (var plot in housing.plots.Where(p => roads.Any(r => r.Contains(p.center))).ToArray())
            {
                foreach (var g in plot.existingYard.Where(g => g).ToList()) Object.DestroyImmediate(g);
                if (plot.existingHouse) Object.DestroyImmediate(plot.existingHouse);
                if (plot.room) Object.DestroyImmediate(plot.room.gameObject);
                housing.plots.Remove(plot);
                foreach (var other in housing.plots.Where(p => p.partner == plot.id))
                {
                    other.partner = ""; other.pairCenter = other.pairSize = Vector2.zero; other.pairYard.Clear();
                    other.types.RemoveAll(id => housing.types.Any(h => h.id == id && h.lots > 1 && !other.Fits(h)));
                }
            }
            var plots = (Dictionary<string, object>)SidneyJson.Parse(File.ReadAllText("Assets/Sidney/Resources/sidney_plots.json"));
            housing.renamed = plots.L("renamedPlots").OfType<Dictionary<string, object>>()
                .Select(p => new SidPlotRename { from = p.S("from"), to = p.S("to") }).ToList();
            housing.neighborhoodBackdropHomes.RemoveAll(g => !g);
            var cols = town.Find("Colliders");
            foreach (var t in cols.Cast<Transform>().Where(t => OnRoad(roads, t.position) && t.name == "Collider solid").ToList())
                Object.DestroyImmediate(t.gameObject);

            // The estate mesh has a repaired render copy and a simplified collision copy.
            var grace = Object.FindAnyObjectByType<SidGraceHouse>(FindObjectsInactive.Include);
            var estate = grace.building;
            var kit = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Sidney/Town/Cozy/" + estate.name + ".fbx");
            var meshes = kit.GetComponentsInChildren<MeshFilter>(true);
            foreach (var f in estate.GetComponentsInChildren<MeshFilter>(true))
            {
                var source = meshes.Single(m => m.name == f.name);
                f.sharedMesh = source.sharedMesh;
            }
            SidneyScenePolish.RepairKit(estate);
            foreach (var f in estate.GetComponentsInChildren<MeshFilter>(true))
                f.GetComponent<MeshCollider>().sharedMesh = SidneyMeshRepair.CollisionMesh(f);

            var buildings = town.GetComponentsInChildren<Transform>(true).First(t => t.name == "Cozy buildings");
            var cozy = buildings.parent;
            var park = layout.L("parks").OfType<Dictionary<string, object>>().Single(p => p.S("id") == "stitchery-garden");
            var pc = SidneyJson.ToV2(park.L("center")); var ps = SidneyJson.ToV2(park.L("size"));
            var garden = new Rect(pc - ps / 2, ps);
            var dressing = GameObject.Find("Garden dressing");
            if (dressing)
                foreach (var t in dressing.transform.Cast<Transform>().Where(t => OnRoad(roads, t.position)).ToArray())
                    Object.DestroyImmediate(t.gameObject);
            var surface = town.Find("Street surface");
            Grade(town);
            var areas = roads.Append(garden).Select(r => Rect.MinMaxRect(r.xMin-3, r.yMin-3, r.xMax+3, r.yMax+3)).ToList();
            SidneySurface.Tiles(surface, areas);
            var lines = surface.Find("Lane lines"); if (lines) Object.DestroyImmediate(lines.gameObject);
            SidneySurface.LaneLines(surface);
            var streets = Object.FindObjectsByType<SidSignal>(FindObjectsInactive.Include, FindObjectsSortMode.None).First().transform.parent;
            var streetParent = streets.parent;
            Object.DestroyImmediate(streets.gameObject);
            SidneyStreets.Streets(streetParent);

            var store = Object.FindAnyObjectByType<SidStitchery>(FindObjectsInactive.Include).store;
            var poi = layout.L("pois").OfType<Dictionary<string, object>>().Single(p => p.S("id") == SidStitchery.StoreId);
            var facade = buildings.Find(poi.S("venue"));
            var front = poi.V3("front");
            front.y = SidneyCozyTown.GroundOnly(front.x, front.z, front.y);
            var facing = Quaternion.Euler(0, poi.F("yaw") + 180, 0);
            var turn = facing * Quaternion.Inverse(facade.rotation);
            store.transform.SetPositionAndRotation(front + turn * (store.transform.position - facade.position), turn * store.transform.rotation);
            facade.SetPositionAndRotation(front, facing);

            InstallHomes(town, cozy, buildings, layout);
            foreach (var name in new[] { "Pocket gardens", "String lights" })
            {
                var old = cozy.Find(name); if (old) Object.DestroyImmediate(old.gameObject);
            }
            // Strings and lawns can also carry physics. Remove obsolete dressing before grounding the replacements.
            foreach (var t in props.Cast<Transform>().Where(t => OnRoad(roads, t.position) ||
                (t.name == "a_board" && garden.Contains(new Vector2(t.position.x, t.position.z - 2)))).ToArray())
                Object.DestroyImmediate(t.gameObject);
            Physics.SyncTransforms();
            SidneyCozyTown.Gardens(cozy); SidneyCozyTown.StringLights(cozy);
            foreach (var p in layout.L("props").OfType<Dictionary<string, object>>().Where(p => garden.Contains(XZ(p.V3("pos")))))
            {
                var pos = p.V3("pos"); string id = p.S("id");
                if (props.Cast<Transform>().Any(t => t.name == id && Vector2.Distance(XZ(t.position), XZ(pos)) < 0.1f)) continue;
                var go = (GameObject)PrefabUtility.InstantiatePrefab(SidneyTownBuilder.Prefab(SidneyTownBuilder.PrefabPath(p)));
                go.name = id; go.transform.SetParent(props, false);
                go.transform.SetPositionAndRotation(pos, Quaternion.Euler(0, p.F("yaw"), 0));
                go.transform.localScale = Vector3.one * p.F("scale", 1);
                SidneyTownBuilder.Configure(go, id, p);
                foreach (var it in go.GetComponents<HarborInteractable>()) Object.DestroyImmediate(it);
                if (id == "bench")
                    foreach (var side in new[] { -0.45f, 0.45f })
                        SidneyPolish.Seat(go.transform, new Vector3(side, 0, -0.04f), 180);
            }
            Physics.SyncTransforms();
            SidneyStreetLights.Place(props);
            Physics.SyncTransforms();
            var walkerSpots = Object.FindAnyObjectByType<SidWalkerSpots>();
            walkerSpots.spots = SidneyCozyTown.WalkerSpots().ToArray();
            foreach (var walker in Object.FindObjectsByType<SidWalker>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                walker.transform.position = Pavement(walker.transform.position, roads);
            Physics.SyncTransforms();
            var nav = Object.FindAnyObjectByType<SidNavMesh>();
            var hidden = SidneyHousing.PrepareNavBake();
            try { nav.data = SidneyGameBuilder.BakeNavMesh(); }
            finally { SidneyHousing.RestoreNavBake(hidden); }
            EditorUtility.SetDirty(nav); EditorUtility.SetDirty(housing);
            EditorSceneManager.MarkSceneDirty(scene); EditorSceneManager.SaveScene(scene); AssetDatabase.SaveAssets();
            if (SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null)
            {
                EditorSceneManager.OpenScene(scene.path);
                SidneyGameBuilder.RenderMap(null);
            }
            Debug.Log("Needle Street installed");
        }

        internal static Rect? EastResidentialBlock(Dictionary<string, object> layout)
        {
            var street = layout.L("infillStreets")?.OfType<Dictionary<string, object>>().FirstOrDefault(s => s.Has("eastHomes"));
            if (street == null) return null;
            var row = street.D("eastHomes");
            var interval = SidneyJson.ToV2(row.L("frontage"));
            float front = street.F("x") + street.F("roadHalf") + street.F("sidewalk");
            return Rect.MinMaxRect(front, interval.x, front + row.F("depth"), interval.y);
        }

        static void InstallHomes(Transform town, Transform cozy, Transform buildings, Dictionary<string, object> layout)
        {
            var block = EastResidentialBlock(layout);
            var grace = Object.FindAnyObjectByType<SidGraceHouse>(FindObjectsInactive.Include);
            if (block.HasValue)
            {
                SidneyRebuild.ClearOpenLots(town, block.Value);
                var props = town.Find("Props");
                var listed = layout.L("props").Concat(SidneyCozyTown.Data.L("props")).OfType<Dictionary<string, object>>().ToLookup(p => p.S("id"));
                foreach (var root in new[] { props, GameObject.Find("Garden dressing")?.transform }.Where(t => t))
                    foreach (Transform t in root.Cast<Transform>().Where(t => block.Value.Contains(XZ(t.position)) &&
                        listed.Contains(t.name) && !listed[t.name].Any(p => Vector2.Distance(XZ(p.V3("pos")), XZ(t.position)) < 0.6f)).ToArray())
                        Object.DestroyImmediate(t.gameObject);
                SidneyPolish.UpdateGraceFrontage(town, grace, layout);
            }
            Physics.SyncTransforms();
            UpdateHomes(cozy, buildings);
            Physics.SyncTransforms();
            if (block.HasValue) SidneyPolish.GhRefreshViews(grace);
        }

        [MenuItem("Sidney Harbor/Install Needle Street waterfront homes")]
        public static void InstallWaterfrontHomes()
        {
            var scene = EditorSceneManager.OpenScene("Assets/Sidney/Scenes/Sidney.unity");
            var town = GameObject.Find("Sidney (town)").transform;
            SidneyTownBuilder.Root = town;
            var layout = SidneyTownBuilder.LoadLayout();
            SidneyCozyTown.LoadData(); SidCozyData.Load(); SidneySurface.Reload();
            var buildings = town.GetComponentsInChildren<Transform>(true).First(t => t.name == "Cozy buildings");
            InstallHomes(town, buildings.parent, buildings, layout);
            Physics.SyncTransforms();
            var nav = Object.FindAnyObjectByType<SidNavMesh>();
            var hidden = SidneyHousing.PrepareNavBake();
            try { nav.data = SidneyGameBuilder.BakeNavMesh(); }
            finally { SidneyHousing.RestoreNavBake(hidden); }
            EditorUtility.SetDirty(nav);
            EditorSceneManager.MarkSceneDirty(scene); EditorSceneManager.SaveScene(scene); AssetDatabase.SaveAssets();
            if (SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null)
            {
                EditorSceneManager.OpenScene(scene.path);
                SidneyGameBuilder.RenderMap(null);
            }
        }

        static Vector2 XZ(Vector3 p) => new Vector2(p.x, p.z);
        static bool OnRoad(List<Rect> roads, Vector3 p) => roads.Any(r => r.Contains(XZ(p)));

        static void UpdateHomes(Transform cozy, Transform buildings)
        {
            var homes = SidneyNeighbourHomes.ReadHomes(SidneyCozyTown.Data);
            var yards = cozy.GetComponentsInChildren<SidNeighbourYard>(true);
            foreach (var existing in buildings.GetComponentsInChildren<SidNeighbourHome>(true))
            {
                int i = homes.FindIndex(h => h.id == existing.name && h.lotC == existing.lotCenter && h.lotS == existing.lotSize && h.lotYaw == existing.lotYaw &&
                    Vector2.Distance(XZ(h.pos), XZ(existing.transform.position)) < 0.01f && Mathf.Abs(Mathf.DeltaAngle(h.yaw, existing.transform.eulerAngles.y)) < 0.01f);
                if (i >= 0) { homes.RemoveAt(i); continue; }
                foreach (var yard in yards.Where(y => y && y.home == existing)) Object.DestroyImmediate(yard.gameObject);
                Object.DestroyImmediate(existing.gameObject);
            }
            Physics.SyncTransforms();
            if (homes.Count > 0) SidneyNeighbourHomes.FinishCollision(SidneyNeighbourHomes.Build(cozy, buildings, homes));
        }
    }
}
