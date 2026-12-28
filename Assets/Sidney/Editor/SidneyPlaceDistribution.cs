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
    /// <summary>The town's places spread out (SH-087): the saved scene brought up to the data that
    /// Tools/art_scripts/town/plan_places.py writes.
    ///
    /// Venues whose shop POI has a "lot" stand on a nearby street instead of Beacon Avenue.  Each one is carried there whole:
    /// its building, its street front and the room below keep their places relative to each other, so nothing inside a
    /// venue is built again (the refits made after the venue passes stay as they are).  Then the homes, hedges, gardens,
    /// dressing, lamps, parked cars, walkers, navmesh and map follow, each from its own producer.  Idempotent: a second run
    /// moves nothing.</summary>
    public static class SidneyPlaceDistribution
    {
        const string ReportDir = "Reports/Sidney/PlaceDistribution", ScenePath = "Assets/Sidney/Scenes/Sidney.unity";
        static readonly List<string> Log = new List<string>();

        static Vector2 XZ(Vector3 p) => new Vector2(p.x, p.z);
        static Rect Around(Vector2 c, Vector2 s, float pad = 0) => new Rect(c - s / 2 - Vector2.one * pad, s + Vector2.one * pad * 2);

        /// <summary>The shops that stand on a lot of their own off Beacon Avenue, from the data.</summary>
        internal static List<Dictionary<string, object>> Moved(Dictionary<string, object> layout) =>
            layout.L("pois").OfType<Dictionary<string, object>>().Where(p => p.S("kind") == "shop" && p.Has("venue") && p.Has("lot")).ToList();

        static Rect LotOf(Dictionary<string, object> poi)
        {
            var lot = poi.D("lot"); var s = SidneyJson.ToV2(lot.L("s"));
            bool turned = Mathf.Abs(Mathf.DeltaAngle(lot.F("yaw"), 90)) < 1 || Mathf.Abs(Mathf.DeltaAngle(lot.F("yaw"), 270)) < 1;
            return Around(SidneyJson.ToV2(lot.L("c")), turned ? new Vector2(s.y, s.x) : s);
        }

        [MenuItem("Sidney Harbor/Place distribution/Install on the saved scene")]
        public static void Install()
        {
            Log.Clear(); Directory.CreateDirectory(ReportDir);
            bool ok = false;
            try
            {
                var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
                var town = GameObject.Find("Sidney (town)").transform;
                SidneyTownBuilder.Root = town;
                var layout = SidneyTownBuilder.LoadLayout();
                var props = SidneyTownBuilder.PropsRoot = town.Find("Props");
                SidneyCozyTown.LoadData(); SidCozyData.Load(); SidneySurface.Reload();
                var buildings = town.GetComponentsInChildren<Transform>(true).First(t => t.name == "Cozy buildings");
                var cozy = buildings.parent;
                var moved = Moved(layout);
                var beaconBefore = SidneyTownOverhaul.BeaconBuildings();
                Physics.SyncTransforms();

                // 1. the homes whose lots changed go, with every home of the same hedged row (neighbours share their hedges)
                var homes = SidneyNeighbourHomes.ReadHomes(SidneyCozyTown.Data);
                var redo = StaleHomes(cozy, buildings, homes, out var keep);
                foreach (var yard in cozy.GetComponentsInChildren<SidNeighbourYard>(true).Where(y => redo.Contains(y.home)).ToList()) Object.DestroyImmediate(yard.gameObject);
                foreach (var h in redo) Object.DestroyImmediate(h.gameObject);
                Physics.SyncTransforms();

                // 2. the venues move, whole
                foreach (var poi in moved) Move(buildings, poi);
                Physics.SyncTransforms();

                // 3. lawns and string lights from the data, then the dressing of the ground that changed
                foreach (var name in new[] { "Pocket gardens", "String lights" }) { var old = cozy.Find(name); if (old) Object.DestroyImmediate(old.gameObject); }
                Physics.SyncTransforms();
                SidneyCozyTown.Gardens(cozy); SidneyCozyTown.StringLights(cozy);
                Physics.SyncTransforms();
                Dressing(layout, props, moved);
                Physics.SyncTransforms();

                // 4. the homes that go back up
                homes.RemoveAll(h => keep.Any(k => Same(h, k)));
                if (homes.Count > 0) SidneyNeighbourHomes.FinishCollision(SidneyNeighbourHomes.Build(cozy, buildings, homes));
                Log.Add("homes: " + redo.Count + " taken down, " + homes.Count + " built, " + keep.Count + " left as they were");
                Physics.SyncTransforms();

                // 5. lamps, parked cars (CAR-2: clear of the doors), the walkers' spots
                SidneyStreetLights.Place(props);
                Physics.SyncTransforms();
                Log.AddRange(SidneyTownEnvironment.RefreshParkingInScene().Select(l => "parking: " + l));
                var spots = Object.FindAnyObjectByType<SidWalkerSpots>();
                spots.spots = SidneyCozyTown.WalkerSpots().ToArray(); EditorUtility.SetDirty(spots);
                MoveWalkers(moved);
                Physics.SyncTransforms();

                // 6. the navmesh, the scene, the map
                var nav = Object.FindAnyObjectByType<SidNavMesh>();
                var hidden = SidneyHousing.PrepareNavBake();
                try { nav.data = SidneyGameBuilder.BakeNavMesh(); }
                finally { SidneyHousing.RestoreNavBake(hidden); }
                EditorUtility.SetDirty(nav);
                Rebaseline(beaconBefore);
                EditorSceneManager.MarkSceneDirty(scene); EditorSceneManager.SaveScene(scene); AssetDatabase.SaveAssets();
                if (SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null)
                {
                    EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
                    SidneyGameBuilder.RenderMap(null);
                    Log.Add("map drawn again");
                }
                else Log.Add("REVIEW no graphics device: the map was not drawn again (run with -Graphics)");
                ok = true; Log.Add("OK");
            }
            catch (Exception e) { Log.Add("EXCEPTION " + e); Debug.LogException(e); }
            File.WriteAllLines(ReportDir + "/install.txt", Log);
            foreach (var l in Log) Debug.Log("SIDNEY_PLACES " + l);
            if (Application.isBatchMode) EditorApplication.Exit(ok ? 0 : 1);
        }

        // ------------------------------------------------------------ the homes
        static bool Same(SidneyNeighbourHomes.Home h, SidNeighbourHome e) => h.id == e.name && h.lotC == e.lotCenter && h.lotS == e.lotSize && h.lotYaw == e.lotYaw &&
            Vector2.Distance(XZ(h.pos), XZ(e.transform.position)) < 0.01f && Mathf.Abs(Mathf.DeltaAngle(h.yaw, e.transform.eulerAngles.y)) < 0.01f;

        static Rect LotOf(SidNeighbourHome h)
        {
            bool turned = Mathf.Abs(Mathf.Sin(h.lotYaw * Mathf.Deg2Rad)) > 0.5f;
            return Around(h.lotCenter, turned ? new Vector2(h.lotSize.y, h.lotSize.x) : h.lotSize);
        }

        /// <summary>The homes the data no longer has where they stand, and every home hedged together with one of them.</summary>
        static HashSet<SidNeighbourHome> StaleHomes(Transform cozy, Transform buildings, List<SidneyNeighbourHomes.Home> homes, out List<SidNeighbourHome> keep)
        {
            var all = buildings.GetComponentsInChildren<SidNeighbourHome>(true).ToList();
            var redo = new HashSet<SidNeighbourHome>(all.Where(e => !homes.Any(h => Same(h, e))));
            bool Touch(SidNeighbourHome a, SidNeighbourHome b) { var r = LotOf(a); r = new Rect(r.position - Vector2.one * 0.6f, r.size + Vector2.one * 1.2f); return r.Overlaps(LotOf(b)); }
            for (bool more = true; more;)
            {
                var next = all.Where(e => !redo.Contains(e) && redo.Any(r => Touch(r, e))).ToList();
                more = next.Count > 0; foreach (var n in next) redo.Add(n);
            }
            keep = all.Where(e => !redo.Contains(e)).ToList();
            return redo;
        }

        // ------------------------------------------------------------ the venues
        static void Move(Transform buildings, Dictionary<string, object> poi)
        {
            var store = Object.FindObjectsByType<SidStore>(FindObjectsInactive.Include, FindObjectsSortMode.None).Single(s => s.id == poi.S("id"));
            var facade = buildings.Find(poi.S("venue"));
            var front = poi.V3("front"); front.y = SidneyCozyTown.GroundOnly(front.x, front.z, front.y);
            var facing = Quaternion.Euler(0, poi.F("yaw") + 180, 0);
            var was = facade.position;
            var turn = facing * Quaternion.Inverse(facade.rotation);
            store.transform.SetPositionAndRotation(front + turn * (store.transform.position - facade.position), turn * store.transform.rotation);
            facade.SetPositionAndRotation(front, facing);
            var exit = store.room.GetComponentsInChildren<SidInteractable>(true).Single(i => i.kind == SidKind.Door && i.target == store.outside);
            exit.label = "Back out to " + SidMapMarkers.FullStreet(poi.S("street"));
            EditorUtility.SetDirty(exit);
            Log.Add(store.label + ": " + was.ToString("F2") + " -> " + front.ToString("F2") + " facing " + facing.eulerAngles.y.ToString("F0") + "; exit \"" + exit.label + "\"");
        }

        // ------------------------------------------------------------ the dressing
        /// <summary>Benches, trees and beds on the ground that changed (the venues' lots, the gardens beside them, the gardens on the
        /// lots they left) match the data: what it no longer lists there goes, what is missing is put there.</summary>
        static void Dressing(Dictionary<string, object> layout, Transform props, List<Dictionary<string, object>> moved)
        {
            var parks = layout.L("parks").OfType<Dictionary<string, object>>().Where(p => p.S("id").StartsWith("beacon-garden")).Select(p => Around(SidneyJson.ToV2(p.L("center")), SidneyJson.ToV2(p.L("size")))).ToList();
            var lots = moved.Select(LotOf).ToList();
            // a garden that gave way to a venue's lot starts half a metre from it; its dressing stood up to 2.6 m further out
            var beside = SidneyCozyTown.Data.L("grass").OfType<Dictionary<string, object>>().Select(g => Around(SidneyJson.ToV2(g.L("c")), SidneyJson.ToV2(g.L("s"))))
                .Where(g => lots.Any(l => new Rect(l.position - Vector2.one * 0.8f, l.size + Vector2.one * 1.6f).Overlaps(g))).Select(g => new Rect(g.position - Vector2.one * 2.6f, g.size + Vector2.one * 5.2f)).ToList();
            var area = parks.Concat(lots).Concat(beside).ToList();
            var yards = SidneyNeighbourHomes.ReadHomes(SidneyCozyTown.Data).Select(h => Around(h.lotC, Mathf.Abs(Mathf.Sin(h.lotYaw * Mathf.Deg2Rad)) > 0.5f ? new Vector2(h.lotS.y, h.lotS.x) : h.lotS)).ToList();
            bool In(Vector2 p) => area.Any(r => r.Contains(p)) && !yards.Any(y => y.Contains(p));
            var listed = layout.L("props").Concat(SidneyCozyTown.Data.L("props")).OfType<Dictionary<string, object>>().Where(p => In(XZ(p.V3("pos"))) && p.S("id") != "parked_car").ToList();
            var kinds = new HashSet<string> { "park_tree", "garden_tree", "street_tree", "wild_tree", "shrub", "bench", "picnic_table", "planter", "planter_large", "flowerbed_round", "flowerbed_long", "boulder", "bin", "a_board", "hedge" };
            int gone = 0, made = 0;
            foreach (var root in new[] { props, GameObject.Find("Garden dressing")?.transform }.Where(t => t))
                foreach (var t in root.Cast<Transform>().Where(t => kinds.Contains(t.name) && In(XZ(t.position)) && !listed.Any(p => p.S("id") == t.name && Vector2.Distance(XZ(p.V3("pos")), XZ(t.position)) < 0.6f)).ToList())
                { Log.Add("  dressing out: " + t.name + " " + t.position.ToString("F1") + " (" + root.name + ")"); Object.DestroyImmediate(t.gameObject); gone++; }
            Physics.SyncTransforms();
            foreach (var p in listed)
            {
                var pos = p.V3("pos"); string id = p.S("id");
                if (!kinds.Contains(id) || props.Cast<Transform>().Any(t => t.name == id && Vector2.Distance(XZ(t.position), XZ(pos)) < 0.6f)) continue;
                var go = (GameObject)PrefabUtility.InstantiatePrefab(SidneyTownBuilder.Prefab(SidneyTownBuilder.PrefabPath(p)));
                go.name = id; go.transform.SetParent(props, false);
                pos.y = SidneyCozyTown.GroundOnly(pos.x, pos.z, pos.y);
                go.transform.SetPositionAndRotation(pos, Quaternion.Euler(0, p.F("yaw"), 0));
                go.transform.localScale = Vector3.one * p.F("scale", 1);
                SidneyTownBuilder.Configure(go, id, p);
                foreach (var it in go.GetComponents<HarborInteractable>()) Object.DestroyImmediate(it);
                if (id == "bench") foreach (var side in new[] { -0.45f, 0.45f }) SidneyPolish.Seat(go.transform, new Vector3(side, 0, -0.04f), 180);
                Log.Add("  dressing in: " + id + " " + pos.ToString("F1")); made++;
            }
            Log.Add("dressing: " + gone + " out, " + made + " in, over " + area.Count + " areas");
        }

        /// <summary>Townsfolk start where nothing stands: anyone on a venue's new lot steps out in front of it.</summary>
        static void MoveWalkers(List<Dictionary<string, object>> moved)
        {
            var folk = Object.FindObjectsByType<SidWalker>(FindObjectsInactive.Include, FindObjectsSortMode.None).Select(w => w.transform)
                .Concat(Object.FindObjectsByType<SidNPC>(FindObjectsInactive.Include, FindObjectsSortMode.None).Select(n => n.transform)).Where(t => t.position.y > -5).ToList();
            foreach (var poi in moved)
                foreach (var t in folk.Where(t => LotOf(poi).Contains(XZ(t.position))))
                {
                    var f = Quaternion.Euler(0, poi.F("yaw") + 180, 0) * Vector3.forward; var at = poi.V3("front") + f * 2.2f; at.y = SidneyCozyTown.GroundOnly(at.x, at.z, at.y);
                    Log.Add("townsperson " + t.name + " " + t.position.ToString("F1") + " -> " + at.ToString("F1")); t.position = at;
                }
        }

        /// <summary>The record of Beacon Avenue's buildings (TOWN_RULES §6.8) changes with this approved move, and says how.</summary>
        static void Rebaseline(string[] before)
        {
            var after = SidneyTownOverhaul.BeaconBuildings();
            var lines = before.Except(after).Select(l => "- " + l).Concat(after.Except(before).Select(l => "+ " + l)).ToList();
            if (lines.Count == 0) return;
            File.WriteAllLines(ReportDir + "/beacon-buildings-changes.txt", lines);
            File.WriteAllLines("Reports/Sidney/TownOverhaul/beacon-buildings-before.txt", after);
            Log.Add("Beacon Avenue building record: " + lines.Count + " lines changed (beacon-buildings-changes.txt)");
        }

        // ------------------------------------------------------------ the check
        static int fails;
        static void Pass(bool ok, string what) { Log.Add((ok ? "PASS " : "FAIL ") + what); if (!ok) fails++; }

        /// <summary>The saved scene against the data and the rules, and review pictures (needs -Graphics).  Changes nothing.</summary>
        [MenuItem("Sidney Harbor/Place distribution/Check and shots (saved scene)")]
        public static void Check()
        {
            Log.Clear(); fails = 0; Directory.CreateDirectory(ReportDir);
            bool ok = false;
            try
            {
                EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
                var town = GameObject.Find("Sidney (town)").transform; SidneyTownBuilder.Root = town;
                var layout = SidneyTownBuilder.LoadLayout();
                SidneyCozyTown.LoadData(); SidCozyData.Load(); SidneySurface.Reload(); Physics.SyncTransforms();
                var roundabout = SidCozyData.Roundabout;
                var nav = Object.FindAnyObjectByType<SidNavMesh>(); if (nav && nav.data) UnityEngine.AI.NavMesh.AddNavMeshData(nav.data);      // (in the game it loads itself)
                var kits = town.GetComponentsInChildren<Transform>().Where(t => t.parent && (t.parent.name == "Storybook buildings" || t.parent.name == "Cozy buildings")).ToList();
                var homes = Object.FindObjectsByType<SidNeighbourHome>(FindObjectsSortMode.None);
                var stores = Object.FindObjectsByType<SidStore>(FindObjectsInactive.Include, FindObjectsSortMode.None).ToList();
                var cars = Object.FindObjectsByType<Transform>(FindObjectsSortMode.None).Where(t => t.name.StartsWith("parked_car")).ToList();
                var moved = Moved(layout);
                Pass(moved.Count == 4, "four places stand on a street of their own: " + string.Join(", ", moved.Select(p => p.S("label") + " (" + p.S("street") + ")")));
                foreach (var poi in moved)
                {
                    string name = poi.S("label"), full = SidMapMarkers.FullStreet(poi.S("street"));
                    var store = stores.Single(s => s.id == poi.S("id")); var kit = kits.SingleOrDefault(k => k.name == poi.S("venue"));
                    Pass(kit && Vector2.Distance(XZ(kit.position), XZ(poi.V3("front"))) < 0.02f && Mathf.Abs(Mathf.DeltaAngle(kit.eulerAngles.y, poi.F("yaw") + 180)) < 0.1f, name + ": its building stands on its lot " + (kit ? kit.position.ToString("F2") + " facing " + kit.eulerAngles.y.ToString("F0") : "(none)"));
                    if (!kit) continue;
                    Pass(Vector3.Distance(store.outside.position, kit.position) < 2.5f && Vector3.Angle(store.outside.forward, kit.forward) < 1, name + ": the street door and the spot outside it came along " + store.outside.position.ToString("F2"));
                    Pass(SidneyNeighbourHomes.District(store.outside.position, roundabout).StartsWith(poi.S("street")), name + ": its door is on " + full + " (" + SidneyNeighbourHomes.District(store.outside.position, roundabout) + ")");
                    var exit = store.room.GetComponentsInChildren<SidInteractable>(true).First(i => i.kind == SidKind.Door && i.target == store.outside);
                    Pass(exit.label == "Back out to " + full, name + ": the way out says \"" + exit.label + "\"");
                    var e = SidneyRebuild.LocalExtent(kit); int road = 0, n = 0; var lot = LotOf(poi); int outsideLot = 0;
                    for (float x = e.min.x + .1f; x < e.max.x; x += .25f) for (float z = e.min.z + .1f; z < 0; z += .25f)
                    { var p = kit.TransformPoint(new Vector3(x, 0, z)); byte c = SidneySurface.ClassAt(p); n++; if (c == SidneySurface.Road || c == SidneySurface.Kerb || c == SidneySurface.Round) road++; if (!lot.Contains(XZ(p))) outsideLot++; }
                    Pass(road == 0 && outsideLot == 0, "BLD-1 " + name + ": the building (" + e.size.x.ToString("F1") + " x " + e.size.z.ToString("F1") + " m) keeps to its lot, off road and kerb (" + n + " samples, road " + road + ", outside " + outsideLot + ")");
                    float roadAt = -1; for (float s = 0; s <= 15; s += .25f) if (SidneySurface.ClassAt(kit.position + kit.forward * s) == SidneySurface.Road) { roadAt = s; break; }
                    Pass(roadAt > 0, "BLD-2 " + name + " faces its street: road " + roadAt.ToString("F2") + " m from the door");
                    var close = homes.Where(h => { var r = LotOf(h); return new Rect(r.position + Vector2.one * .05f, r.size - Vector2.one * .1f).Overlaps(lot); }).Select(h => h.name + " " + h.transform.position.ToString("F0")).ToList();
                    Pass(close.Count == 0, name + ": no home's lot reaches into its lot" + (close.Count > 0 ? ": " + string.Join(", ", close) : ""));
                    var overlap = kits.Where(k => k != kit && Vector3.Distance(k.position, kit.position) < 40).Where(k => WallsOf(k).Overlaps(WallsOf(kit))).Select(k => k.name + " " + k.position.ToString("F0")).ToList();
                    Pass(overlap.Count == 0, "BLD-4 " + name + ": clear of every other building" + (overlap.Count > 0 ? ": " + string.Join(", ", overlap) : ""));
                    var near = cars.Where(c => Vector2.Distance(XZ(c.position), XZ(store.outside.position)) < 9).ToList();
                    Pass(near.Count == 0, "CAR-2 " + name + ": no parked car within 9 m of the door" + (near.Count > 0 ? " (" + near.Count + ")" : ""));
                    Pass(UnityEngine.AI.NavMesh.SamplePosition(store.outside.position, out _, 0.6f, UnityEngine.AI.NavMesh.AllAreas), name + ": the walkers' navmesh reaches the door");
                    var row = store.room.GetComponentInChildren<Renderer>(true); if (row) Log.Add("INFO " + name + ": room at " + store.room.transform.position.ToString("F1"));
                }
                // the lots they left
                var parks = layout.L("parks").OfType<Dictionary<string, object>>().Where(p => p.S("id").StartsWith("beacon-garden")).ToList();
                Pass(parks.Count == 3, "three small gardens on the lots left on Beacon Avenue: " + string.Join(", ", parks.Select(p => p.S("name"))));
                foreach (var p in parks)
                {
                    var r = Around(SidneyJson.ToV2(p.L("center")), SidneyJson.ToV2(p.L("size")));
                    var on = kits.Where(k => WallsOf(k).Overlaps(new Rect(r.position + Vector2.one * .3f, r.size - Vector2.one * .6f))).Select(k => k.name).ToList();
                    Pass(on.Count == 0, p.S("name") + ": no building on it" + (on.Count > 0 ? ": " + string.Join(", ", on) : ""));
                    var seats = Object.FindObjectsByType<SidInteractable>(FindObjectsSortMode.None).Where(i => i.kind == SidKind.Seat && r.Contains(XZ(i.transform.position)) && i.transform.position.y > -5).ToList();
                    Pass(seats.Count >= 4, p.S("name") + ": benches to sit on (" + seats.Count + " seats)");
                    var left = Object.FindObjectsByType<SidInteractable>(FindObjectsSortMode.None).Where(i => i.kind == SidKind.Door && r.Contains(XZ(i.transform.position)) && i.transform.position.y > -5).ToList();
                    Pass(left.Count == 0, p.S("name") + ": no shop door left behind");
                }
                // how the places spread
                var doors = stores.Where(s => s.kind != SidStore.Kind.Home && s.kind != SidStore.Kind.Residence && s.kind != SidStore.Kind.Apartment).ToList();
                float Nearest(SidStore s) => doors.Where(o => o != s).Min(o => Vector3.Distance(o.DoorPosition, s.DoorPosition));
                foreach (var s in doors.OrderBy(s => s.DoorPosition.x)) Log.Add("INFO " + s.label + ": door " + s.DoorPosition.ToString("F0") + ", nearest other place " + Nearest(s).ToString("F0") + " m, " + Mathf.Abs(s.DoorPosition.z).ToString("F0") + " m from Beacon Avenue");
                int street = doors.Count(s => Mathf.Abs(s.DoorPosition.z) < 16);
                Pass(street >= 6 && doors.Count - street >= 4, street + " places near the main street, " + (doors.Count - street) + " on other streets");
                if (SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null)
                {
                    string dir = ReportDir + "/shots"; Directory.CreateDirectory(dir); SidneyLook.SetTime(13f);
                    var go = new GameObject("ShotCam"); var cam = go.AddComponent<Camera>(); cam.nearClipPlane = .1f; cam.farClipPlane = 600; cam.clearFlags = CameraClearFlags.Skybox;
                    foreach (var poi in moved)
                    {
                        var f = Quaternion.Euler(0, poi.F("yaw") + 180, 0) * Vector3.forward; var side = Vector3.Cross(Vector3.up, f); var at = poi.V3("front");
                        SidneyNeighbourHomes.Shot(cam, dir, poi.S("id") + "-front", at + f * 14 + Vector3.up * 3, at + Vector3.up * 3, 60);
                        SidneyNeighbourHomes.Shot(cam, dir, poi.S("id") + "-street", at + f * 9 + side * 20 + Vector3.up * 3, at + Vector3.up * 2.5f, 60);
                        SidneyNeighbourHomes.Shot(cam, dir, poi.S("id") + "-behind", at - f * 20 + side * 22 + Vector3.up * 26, at - f * 10, 60);
                    }
                    foreach (var p in parks)
                    {
                        var c = SidneyJson.ToV2(p.L("center")); float s = Mathf.Sign(c.y); var mid = new Vector3(c.x, .2f, c.y);
                        SidneyNeighbourHomes.Shot(cam, dir, p.S("id") + "-front", new Vector3(c.x, 4.5f, 0), mid + Vector3.up, 65);
                        SidneyNeighbourHomes.Shot(cam, dir, p.S("id") + "-inside", new Vector3(c.x + 1, 2.2f, s * 31.5f), new Vector3(c.x, 1.5f, s * 12), 70);
                        SidneyNeighbourHomes.Shot(cam, dir, p.S("id") + "-top", mid + Vector3.up * 45, mid, 50, true);
                    }
                    SidneyNeighbourHomes.Shot(cam, dir, "town-from-above", new Vector3(-190, 330, 0), Vector3.zero, 45, true);
                    Object.DestroyImmediate(go);
                }
                ok = true;
            }
            catch (Exception e) { Log.Add("EXCEPTION " + e); Debug.LogException(e); }
            Log.Add("RESULT " + (ok && fails == 0 ? "PASS" : "FAIL") + " failures=" + fails);
            File.WriteAllLines(ReportDir + "/check.txt", Log);
            foreach (var l in Log) Debug.Log("SIDNEY_PLACES " + l);
            if (Application.isBatchMode) EditorApplication.Exit(ok ? 0 : 1);
        }

        /// <summary>A building's walls on the ground (its extent, drawn in by the eaves), as a world rectangle.</summary>
        static Rect WallsOf(Transform kit)
        {
            var e = SidneyRebuild.LocalExtent(kit); var a = kit.TransformPoint(new Vector3(e.min.x + .5f, 0, e.min.z + .5f)); var b = kit.TransformPoint(new Vector3(e.max.x - .5f, 0, e.max.z - .5f));
            return Rect.MinMaxRect(Mathf.Min(a.x, b.x), Mathf.Min(a.z, b.z), Mathf.Max(a.x, b.x), Mathf.Max(a.z, b.z));
        }
    }
}
