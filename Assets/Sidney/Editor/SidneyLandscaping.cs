using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using SidneyHarbor.Game;
using Object = UnityEngine.Object;

namespace SidneyHarbor.EditorTools
{
    public static class SidneyLandscaping
    {
        const string Scene = "Assets/Sidney/Scenes/Sidney.unity";
        const string Reports = "Reports/Sidney/Landscaping";
        static string PathOf(Transform t) => t.parent ? PathOf(t.parent) + "/" + t.name : t.name;
        static Bounds BoundsOf(Transform t)
        {
            var rs = t.GetComponentsInChildren<Renderer>(true);
            var b = new Bounds(t.position, Vector3.zero);
            if (rs.Length > 0) { b = rs[0].bounds; foreach (var r in rs.Skip(1)) b.Encapsulate(r.bounds); }
            return b;
        }
        // Measure the trunk below fence height, rather than a fixed radius or the crown.
        static Bounds TrunkBounds(Transform t)
        {
            Bounds b = new Bounds(t.position + Vector3.up, new Vector3(.8f, 2, .8f)); bool found = false;
            float ceiling = t.position.y + 1.8f;
            foreach (var mf in t.GetComponentsInChildren<MeshFilter>(true))
            {
                var mesh = mf.sharedMesh; var renderer = mf.GetComponent<MeshRenderer>();
                if (!mesh || !SidneyMeshRepair.CanRead(mesh) || !renderer) continue;
                var vertices = mesh.vertices; var mats = renderer.sharedMaterials;
                void Add(Vector3 p) { if (!found) { b = new Bounds(p, Vector3.zero); found = true; } else b.Encapsulate(p); }
                for (int sub = 0; sub < mesh.subMeshCount && sub < mats.Length; sub++)
                {
                    if (!mats[sub] || !mats[sub].name.Contains("Bark")) continue;
                    var tri = mesh.GetTriangles(sub);
                    for (int k = 0; k < tri.Length; k += 3)
                    {
                        var points = new[] { mf.transform.TransformPoint(vertices[tri[k]]), mf.transform.TransformPoint(vertices[tri[k + 1]]), mf.transform.TransformPoint(vertices[tri[k + 2]]) };
                        for (int i = 0; i < 3; i++)
                        {
                            var a = points[i]; var c = points[(i + 1) % 3];
                            if (a.y <= ceiling) Add(a);
                            if ((a.y < ceiling && c.y > ceiling) || (c.y < ceiling && a.y > ceiling)) Add(Vector3.Lerp(a, c, (ceiling - a.y) / (c.y - a.y)));
                        }
                    }
                }
            }
            return b;
        }
        static bool WildTreeTouchesPaving(Transform t)
        {
            // Wild forest scenery outside the street plan has no sidewalks or town support colliders.
            // Include a wild tree in this repair whenever any part of its base intersects mapped paving.
            var b = TrunkBounds(t); b.Expand(1.5f);
            for (float x = b.min.x; x <= b.max.x + .25f; x += .25f)
                for (float z = b.min.z; z <= b.max.z + .25f; z += .25f)
                    if (SidneySurface.ClassAt(new Vector3(Mathf.Min(x, b.max.x), 0, Mathf.Min(z, b.max.z))) != SidneySurface.None) return true;
            return false;
        }
        static bool Plant(Transform t) => t.name.StartsWith("street_tree") || t.name.StartsWith("park_tree") || t.name.StartsWith("garden_tree") || t.name.StartsWith("wild_tree")
            || t.name.StartsWith("tree_") || t.name.StartsWith("shrub") || t.name.StartsWith("hedge") || t.name.StartsWith("flowerbed") || t.name.StartsWith("planter");
        static bool Surface(Collider c) => c && (SidneyScenePolish.IsGround(c) || c.name == "Lawn");
        static bool Support(Vector3 p, out RaycastHit hit)
        {
            hit = default; float best = float.NegativeInfinity;
            foreach (var h in Physics.RaycastAll(p + Vector3.up * .45f, Vector3.down, 1.5f, ~((1 << 2) | (1 << 4) | (1 << 8)), QueryTriggerInteraction.Ignore))
                if (Surface(h.collider) && GroundMaterial(h) && h.normal.y > .9f && h.point.y > -.5f && h.point.y > best) { hit = h; best = h.point.y; }
            return !float.IsNegativeInfinity(best);
        }
        static string MaterialAt(RaycastHit h)
        {
            var r = h.collider.GetComponent<MeshRenderer>(); if (!r) return "";
            var mats = r.sharedMaterials; int sub = 0;
            if (h.collider is MeshCollider mesh && h.triangleIndex >= 0)
            {
                int at = h.triangleIndex * 3;
                for (; sub < mesh.sharedMesh.subMeshCount; sub++) { int count = (int)mesh.sharedMesh.GetIndexCount(sub); if (at < count) break; at -= count; }
            }
            return sub < mats.Length && mats[sub] ? mats[sub].name : "";
        }
        internal static bool Grass(RaycastHit h) => MaterialAt(h).StartsWith("M_Grass") || MaterialAt(h).StartsWith("M_ForestFloor");
        static bool GroundMaterial(RaycastHit h)
        {
            string m = MaterialAt(h);
            return Grass(h) || m.StartsWith("M_Street") || m.StartsWith("M_Asphalt") || m.StartsWith("M_Concrete") || m.StartsWith("M_Pavers") || m.StartsWith("M_RoadPaint");
        }
        public static void ApplyPlants()
        {
            var scene = EditorSceneManager.OpenScene(Scene);
            var log = FixPlants();
            if (log.Any(s => s.StartsWith("MOVE ") || s.StartsWith("ALIGN ") || s.StartsWith("RESIZE "))) RebuildNavigation();
            EditorSceneManager.MarkSceneDirty(scene); EditorSceneManager.SaveScene(scene); AssetDatabase.SaveAssets();
            Directory.CreateDirectory(Reports); File.WriteAllLines(Reports + "/plants.txt", log);
        }
        static void RebuildNavigation()
        {
            var nav = Object.FindAnyObjectByType<SidNavMesh>();
            if (!nav || !nav.data) throw new InvalidOperationException("Existing navigation asset is required.");
            var hidden = SidneyHousing.PrepareNavBake();
            try
            {
                var settings = NavMesh.GetSettingsByID(0);
                settings.agentRadius = .3f; settings.agentHeight = 1.7f; settings.agentClimb = .4f; settings.agentSlope = 40;
                settings.overrideVoxelSize = true; settings.voxelSize = .15f; settings.overrideTileSize = true; settings.tileSize = 128;
                var bounds = new Bounds(new Vector3(-100, 12, -20), new Vector3(560, 44, 560));
                var sources = new List<NavMeshBuildSource>();
                NavMeshBuilder.CollectSources(bounds, ~0, NavMeshCollectGeometry.PhysicsColliders, 0, new List<NavMeshBuildMarkup>(), sources);
                sources.RemoveAll(s => s.component && (s.component.GetComponent<SidNPC>() || s.component.GetComponent<CharacterController>()
                    || s.component.GetComponentInParent<SidVehicle>() || s.component.GetComponentInParent<SidWalker>() || s.component.GetComponentInParent<SidExtra>()));
                sources.AddRange(SidneyStreets.RoadBlockers());
                var data = NavMeshBuilder.BuildNavMeshData(settings, sources, bounds, Vector3.zero, Quaternion.identity);
                if (!data) throw new InvalidOperationException("Navigation rebuild failed.");
                // Retain the existing GUID and every scene reference to the navigation asset.
                EditorUtility.CopySerialized(data, nav.data); EditorUtility.SetDirty(nav.data); Object.DestroyImmediate(data);
            }
            finally { SidneyHousing.RestoreNavBake(hidden); }
        }
        public static List<string> FixPlants(bool apply = true, bool treesOnly = false)
        {
            var log = new List<string>();
            SidCozyData.Load(); Physics.SyncTransforms();
            var housing = Object.FindAnyObjectByType<SidHousing>();
            var roots = Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                .Where(t => !PathOf(t).Contains("/Beyond the edge/") && !PathOf(t).Contains("/Mountains/"))
                .Where(t => Plant(t) && t.position.y > -.5f && t.position.y < 2 && !SidFoliage.UnderBuilding(t))
                .Where(t => !t.GetComponentsInParent<Transform>(true).Any(p => p != t && Plant(p)))
                .Where(t => !t.name.StartsWith("wild_tree") || WildTreeTouchesPaving(t))
                .OrderBy(t => t.position.x).ThenBy(t => t.position.z).ToArray();
            var doors = Object.FindObjectsByType<SidStore>(FindObjectsInactive.Include, FindObjectsSortMode.None).Select(s => s.DoorPosition)
                .Concat(housing ? housing.plots.Select(p => p.World(0, p.size.y / 2 + 1.1f)) : Enumerable.Empty<Vector3>()).Where(p => p.y > -2).ToArray();
            var probeObject = new GameObject("Landscaping clearance probe"); probeObject.transform.position = Vector3.down * 10000;
            var probe = probeObject.AddComponent<BoxCollider>(); probe.isTrigger = true;
            var bounds = roots.ToDictionary(t => t, BoundsOf);
            var trunks = roots.Where(t => t.name.Contains("tree")).ToDictionary(t => t, TrunkBounds);
            var homeSpaces = housing ? housing.plots.SelectMany(lot => lot.types.Select(id => housing.Type(id)).Where(type => type != null).Select(type =>
                (lot, body: Rect.MinMaxRect(-type.BodyCentreX + type.boundsMin.x, lot.FrontZ(type) + type.boundsMin.z,
                    -type.BodyCentreX + type.boundsMax.x, lot.FrontZ(type) + type.boundsMax.z),
                    pathX: -type.BodyCentreX + type.StepsCentreX, pathStart: lot.FrontZ(type) + type.stepsFront))).ToArray() : null;
            int moved = 0, aligned = 0, resized = 0, unresolved = 0;
            foreach (var t in roots.Where(t => !treesOnly || t.name.Contains("tree")))
            {
                if (!t) continue;
                var original = t.position; var originalRotation = t.rotation; var originalScale = t.localScale;
                bool tree = t.name.Contains("tree");
                var plot = housing ? housing.plots.Where(p => p.Contains(original) && (!tree || p.existingYard.Any(g => g && (g.transform == t || t.IsChildOf(g.transform))))).OrderBy(p => (p.World(0, 0) - original).sqrMagnitude).FirstOrDefault() : null;
                // Align rectangular garden beds with the lot before measuring their footprint.
                bool rectangular = !tree && plot != null && (t.name.Contains("long") || t.name.StartsWith("planter"));
                if (rectangular && apply) { t.rotation = plot.Rotation; Physics.SyncTransforms(); }
                var b = BoundsOf(t);
                var trunk = tree ? trunks[t] : b;
                var ext = tree ? new Vector3(Mathf.Max(.4f, trunk.extents.x + .15f), .95f, Mathf.Max(.4f, trunk.extents.z + .15f)) : new Vector3(Mathf.Max(.25f, b.extents.x), Mathf.Min(.95f, Mathf.Max(.25f, b.extents.y)), Mathf.Max(.25f, b.extents.z));
                var offset = (tree ? trunk.center : b.center) - original; offset.y = 0;
                var nearbyHomes = homeSpaces?.Where(h => h.lot.Contains(original, 24 + Mathf.Max(ext.x, ext.z))
                    && !h.lot.existingYard.Any(g => g && (g.transform == t || t.IsChildOf(g.transform)))).ToArray();
                string reason = "";
                bool Valid(Vector3 p, out float y)
                {
                    y = original.y; reason = "plot boundary";
                    if (plot != null && !plot.Contains(p, -.1f)) return false;
                    reason = "entry corridor";
                    if (plot != null) { var local = plot.Local(p); if (local.y >= 0 && Mathf.Abs(local.x) < ext.x + .9f) return false; }
                    reason = "support height";
                    if (!Support(p, out var floor) || Mathf.Abs(floor.point.y - original.y) > .85f) return false;
                    y = floor.point.y;
                    bool curbPlanting = false;
                    if (!tree && !Grass(floor)) foreach (var e in SidCozyData.Edges)
                    {
                        var a = SidCozyData.Nodes[e.a]; var d = SidCozyData.Nodes[e.b] - a;
                        if (d.sqrMagnitude < .01f) continue;
                        var q = a + d * Mathf.Clamp01(Vector3.Dot(p - a, d) / d.sqrMagnitude);
                        float distance = Vector2.Distance(new Vector2(p.x, p.z), new Vector2(q.x, q.z)) - SidTraffic.HalfWidth(e.a, e.b);
                        if (distance > Mathf.Max(ext.x, ext.z) + .15f && distance < 1.5f) curbPlanting = true;
                    }
                    reason = "paved surface";
                    if (!Grass(floor) && !curbPlanting) return false;
                    // Keep a small inset from coplanar lawn/paving triangle boundaries so a saved
                    // position cannot alternate support classification after grounding/reloading.
                    if (!curbPlanting) foreach (var inset in new[] { Vector3.right * .1f, Vector3.left * .1f, Vector3.forward * .1f, Vector3.back * .1f })
                        if (!Support(p + inset, out var edge) || !Grass(edge)) return false;
                    foreach (var off in new[] { Vector3.zero, new Vector3(ext.x, 0, ext.z), new Vector3(-ext.x, 0, ext.z), new Vector3(ext.x, 0, -ext.z), new Vector3(-ext.x, 0, -ext.z) })
                    {
                        var q = p + offset + off;
                        byte cls = SidneySurface.ClassAt(q);
                        reason = "footprint surface";
                        if (cls == SidneySurface.Road || cls == SidneySurface.Kerb) return false;
                        if (!Support(q, out var support) || Mathf.Abs(support.point.y - y) > .15f) return false;
                    }
                    var center = p + offset; center.y = y + ext.y + .08f;
                    // Public planting must not move into the footprint or entrance of a future home.
                    // Retained yard objects already have the housing system's explicit visibility ownership.
                    reason = "future home/path clearance";
                    if (nearbyHomes != null) foreach (var home in nearbyHomes)
                    {
                        var local = home.lot.Local(center); var right = home.lot.Right; var forward = home.lot.Forward;
                        float x = Mathf.Abs(right.x) * ext.x + Mathf.Abs(right.z) * ext.z;
                        float z = Mathf.Abs(forward.x) * ext.x + Mathf.Abs(forward.z) * ext.z;
                        if (local.x + x > home.body.xMin && local.x - x < home.body.xMax
                            && local.y + z > home.body.yMin && local.y - z < home.body.yMax) return false;
                        if (Mathf.Abs(local.x - home.pathX) < x + .7f && local.y + z > home.pathStart
                            && local.y - z < home.lot.size.y / 2 + .2f) return false;
                    }
                    reason = "door clearance";
                    if (doors.Any(d => Vector2.Distance(new Vector2(d.x, d.z), new Vector2(center.x, center.z)) < Mathf.Max(ext.x, ext.z) + 1)) return false;
                    reason = "other planting";
                    foreach (var other in roots)
                    {
                        if (!other || other == t || Mathf.Abs(other.position.y - y) > 1) continue;
                        var ob = bounds[other];
                        bool otherTree = trunks.TryGetValue(other, out var otherTrunk);
                        var half = otherTree ? new Vector3(Mathf.Max(.4f, otherTrunk.extents.x + .15f), 1, Mathf.Max(.4f, otherTrunk.extents.z + .15f)) : ob.extents;
                        var oc = otherTree ? otherTrunk.center : ob.center;
                        if (Mathf.Abs(oc.x - center.x) < ext.x + half.x + .05f && Mathf.Abs(oc.z - center.z) < ext.z + half.z + .05f) return false;
                    }
                    probe.size = ext * 2; reason = "solid obstacle";
                    foreach (var c in Physics.OverlapBox(center, ext, Quaternion.identity, ~((1 << 2) | (1 << 4) | (1 << 8)), QueryTriggerInteraction.Ignore))
                    {
                        if (c.transform.IsChildOf(t) || c.GetComponentInParent<SidNPC>() || c.GetComponentInParent<SidWalker>() || c.GetComponentInParent<SidPlayer>()) continue;
                        if (!Physics.ComputePenetration(probe, center, Quaternion.identity, c, c.transform.position, c.transform.rotation, out var away, out float depth) || depth < .02f) continue;
                        if (Surface(c) && away.y > .8f && depth < .1f) continue;
                        reason += ": " + PathOf(c.transform); return false;
                    }
                    // A tree's entire low trunk footprint, including its clearance margin, must
                    // stand on grass/soil. Sample at the surface grid resolution to catch narrow paths
                    // between corners; pavement is never an allowed fallback for a street tree.
                    if (tree)
                    {
                        reason = "tree footprint crosses pavement/path";
                        // Leave 0.6 m beyond the physical footprint: a tree in a tiny grass
                        // cutout within the sidewalk must also move onto a continuous lawn.
                        float lawnX = ext.x + .6f, lawnZ = ext.z + .6f;
                        int nx = Mathf.CeilToInt(lawnX * 2 / .25f), nz = Mathf.CeilToInt(lawnZ * 2 / .25f);
                        for (int ix = 0; ix <= nx; ix++) for (int iz = 0; iz <= nz; iz++)
                        {
                            var q = p + offset + new Vector3(Mathf.Lerp(-lawnX, lawnX, (float)ix / nx), 0, Mathf.Lerp(-lawnZ, lawnZ, (float)iz / nz));
                            byte cls = SidneySurface.ClassAt(q);
                            if (cls == SidneySurface.Road || cls == SidneySurface.Kerb || !Support(q, out var soil)
                                || !Grass(soil) || (cls == SidneySurface.Pave && soil.collider.name != "Lawn") || Mathf.Abs(soil.point.y - y) > .15f) return false;
                        }
                    }
                    return true;
                }
                bool valid = Valid(original, out float ground); string initialReason = reason; var target = original;
                if (!valid && !apply) { unresolved++; log.Add("FAIL " + reason + " | " + PathOf(t) + " " + original.ToString("F3")); continue; }
                void Search()
                {
                    float limit = plot != null ? 10 : tree ? 40 : 20;
                    for (float radius = .25f; radius <= limit && !valid; radius += .25f)
                        for (int k = 0; k < 24 && !valid; k++)
                        {
                            var p = original + Quaternion.Euler(0, k * 15, 0) * Vector3.forward * radius;
                            if (Valid(p, out ground)) { target = p; valid = true; }
                        }
                }
                Search();
                // Fit oversized decorative planting to available space; retain its object and references.
                // Trees and interactive objects keep their authored size.
                if (!valid && apply && !tree && !t.GetComponentInChildren<SidInteractable>(true))
                    foreach (float scale in new[] { .8f, .6f, .4f })
                    {
                        t.localScale = originalScale * scale; Physics.SyncTransforms(); b = BoundsOf(t);
                        ext = new Vector3(Mathf.Max(.25f, b.extents.x), Mathf.Min(.95f, Mathf.Max(.25f, b.extents.y)), Mathf.Max(.25f, b.extents.z));
                        offset = b.center - original; offset.y = 0;
                        valid = Valid(original, out ground); target = original; Search();
                        if (valid) { resized++; log.Add("RESIZE " + PathOf(t) + " factor=" + scale); break; }
                    }
                if (!valid)
                {
                    if (tree && apply)
                    {
                        Object.DestroyImmediate(probeObject);
                        throw new InvalidOperationException("No safe grass location for tree: " + PathOf(t) + " at " + original + ". Scene generation stopped; pavement fallback is forbidden.");
                    }
                    if (apply) { t.rotation = originalRotation; t.localScale = originalScale; Physics.SyncTransforms(); }
                    unresolved++;
                    log.Add("REVIEW " + initialReason + " | " + PathOf(t) + " " + original.ToString("F3") + " size=" + b.size.ToString("F2") + " active=" + t.gameObject.activeInHierarchy + " plot=" + (plot != null ? plot.id + " " + plot.size : "none"));
                    continue;
                }
                float baseOffset = Mathf.Max(0, b.min.y - original.y);
                target.y = ground - baseOffset;
                if (Vector3.Distance(target, original) > .04f)
                {
                    if (apply) t.position = target; moved++;
                    log.Add("MOVE " + PathOf(t) + " " + original.ToString("F3") + " -> " + target.ToString("F3"));
                }
                if (apply && Quaternion.Angle(originalRotation, t.rotation) > 1) { aligned++; log.Add("ALIGN " + PathOf(t)); }
                if (apply) { PrefabUtility.RecordPrefabInstancePropertyModifications(t); bounds[t] = BoundsOf(t); if (tree) trunks[t] = TrunkBounds(t); } Physics.SyncTransforms();
            }
            Object.DestroyImmediate(probeObject);
            log.Insert(0, "Checked=" + roots.Count(t => !treesOnly || t.name.Contains("tree")) + " moved/grounded=" + moved + " aligned=" + aligned + " resized=" + resized + " unresolved=" + unresolved);
            return log;
        }
        public static void VerifyMissingGrassRejection()
        {
            EditorSceneManager.OpenScene(Scene);
            var fixture = new GameObject("tree_missing_grass_fixture"); fixture.transform.position = new Vector3(3000, .15f, 3000);
            bool rejected = false;
            try { FixPlants(true, true); }
            catch (InvalidOperationException e) when (e.Message.StartsWith("No safe grass location for tree: tree_missing_grass_fixture")) { rejected = true; }
            finally { Object.DestroyImmediate(fixture); }
            if (!rejected) throw new InvalidOperationException("A tree without any safe grass location was not rejected.");
            File.WriteAllText(Reports + "/SidewalkTrees/no-fallback.txt", "PASS generation rejects an unplaceable tree instead of retaining/using pavement; fixture was temporary and scene was not saved.\n");
        }
        public static void InspectHomeTrees()
        {
            EditorSceneManager.OpenScene(Scene);
            var lines = new List<string>();
            foreach (var mf in Object.FindObjectsByType<MeshFilter>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                var r = mf.GetComponent<MeshRenderer>(); if (!r || !mf.sharedMesh) continue;
                var p = r.bounds.center;
                if (Mathf.Abs(p.x + 111.8f) < 14 && Mathf.Abs(p.z - 175.5f) < 13)
                    lines.Add(PathOf(mf.transform) + " root=" + mf.transform.position.ToString("F3") + " bounds=" + r.bounds.ToString("F3") + " mesh=" + AssetDatabase.GetAssetPath(mf.sharedMesh) + " materials=" + string.Join(",", r.sharedMaterials.Where(m => m).Select(m => m.name)));
            }
            var housing = Object.FindAnyObjectByType<SidHousing>(); var type = housing.Type("sagebrook");
            foreach (var mf in type.prefab.GetComponentsInChildren<MeshFilter>(true))
                lines.Add("SAGE " + PathOf(mf.transform) + " " + mf.sharedMesh.bounds.ToString("F3") + " " + string.Join(",", mf.GetComponent<MeshRenderer>().sharedMaterials.Select(m => m.name)));
            File.WriteAllLines(Reports + "/SidewalkTrees/home-inspection.txt", lines);
        }
        public static void RepairSidewalkTrees()
        {
            const string folder = Reports + "/SidewalkTrees";
            Directory.CreateDirectory(folder);
            var scene = EditorSceneManager.OpenScene(Scene);
            var before = FixPlants(false, true);
            File.WriteAllLines(folder + "/before.txt", before);
            var camera = Camera.main;
            SidneyPipelineTest.Shot(camera, new Vector3(-105, 3, 164), new Vector3(-112, 2, 175), "Landscaping/SidewalkTrees/before.png", 62, 1280, 720);
            var changes = FixPlants(true, true);
            File.WriteAllLines(folder + "/changes.txt", changes);
            if (changes.Any(s => s.StartsWith("REVIEW "))) throw new InvalidOperationException("Tree relocation needs review; scene not saved.");
            if (changes.Any(s => s.StartsWith("MOVE "))) RebuildNavigation();
            EditorSceneManager.MarkSceneDirty(scene); EditorSceneManager.SaveScene(scene); AssetDatabase.SaveAssets();
            // Validate serialized positions and run the same repair again: it must be a no-op.
            EditorSceneManager.OpenScene(Scene);
            var check = FixPlants(false, true);
            File.WriteAllLines(folder + "/validation.txt", check);
            var repeat = FixPlants(true, true);
            File.WriteAllLines(folder + "/repeat.txt", repeat);
            if (check.Any(s => s.StartsWith("FAIL ") || s.StartsWith("MOVE "))
                || repeat.Any(s => s.StartsWith("MOVE ") || s.StartsWith("REVIEW ")))
                throw new InvalidOperationException("Tree placement is not clear/stable after reload.");
            File.AppendAllText(folder + "/validation.txt", "\nPASS every checked trunk footprint is fully on grass/soil, outside roads, sidewalks and entrances; repeat repair makes no moves.\n");
            SidneyPipelineTest.Shot(Camera.main, new Vector3(-105, 3, 164), new Vector3(-112, 2, 175), "Landscaping/SidewalkTrees/after.png", 62, 1280, 720);
        }
        public static void ApplyAndReview()
        {
            ApplyPlants(); Review();
        }
        public static void Review()
        {
            EditorSceneManager.OpenScene(Scene); Directory.CreateDirectory(Reports + "/after");
            var log = FixPlants(false);
            File.WriteAllLines(Reports + "/validation.txt", log);
            if (log.Any(s => s.StartsWith("FAIL ") || s.StartsWith("MOVE ")))
                throw new InvalidOperationException("Plant clearance/grounding validation failed; see " + Reports + "/validation.txt");
            foreach (string name in new[] { "Sidney/Lit", "Sidney/Foliage" })
            {
                var shader = Shader.Find(name);
                if (!shader || ShaderUtil.ShaderHasError(shader)) throw new InvalidOperationException("Shader failed: " + name);
            }
            var camera = Camera.main;
            var fade = camera.gameObject.AddComponent<SidFoliageFade>();
            var plants = Object.FindObjectsByType<SidFoliage>(FindObjectsSortMode.None).SelectMany(f => f.Renderers).Where(r => r).Distinct().ToArray();
            var modes = plants.Select(r => r.shadowCastingMode).ToArray();
            fade.RefreshPlants();
            bool intact = plants.Select((r, i) => r.shadowCastingMode == modes[i]).All(b => b) && SidFoliageFade.Hidden.Count == 0;
            if (!intact) throw new InvalidOperationException("Foliage renderers were hidden.");
            var tree = plants.OrderBy(r => Vector3.Distance(r.transform.position, new Vector3(-132, 0, -90))).First();
            var center = tree.bounds.center;
            camera.transform.position = center;
            fade.RefreshPlants();
            if (!SidFoliageFade.IsCandidate(tree)) throw new InvalidOperationException("Close tree is not marked for lens clipping.");
            var block = new MaterialPropertyBlock(); tree.GetPropertyBlock(block);
            if (block.GetFloat("_SidneyFoliageClip") < .5f) throw new InvalidOperationException("Tree lens clipping is not enabled.");
            if (plants.Any(r => !r.enabled || r.shadowCastingMode == UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly))
                throw new InvalidOperationException("Foliage renderer disappeared at close range.");
            SidneyPipelineTest.Shot(camera, center + new Vector3(0, -.5f, 1.5f), center, "Landscaping/after/close-tree.png", 70, 1280, 720);
            fade.ClearPlants();
            tree.GetPropertyBlock(block);
            if (block.GetFloat("_SidneyFoliageClip") != 0) throw new InvalidOperationException("Lens clipping did not reset.");
            Object.DestroyImmediate(fade);
            var shots = new[] {
                ("beach-end", new Vector3(-9, 3, -4), new Vector3(-37, 4, -16)),
                ("front-gardens", new Vector3(-140, 4, -83), new Vector3(-130, 2, -93)),
                ("beacon-overview", new Vector3(-45, 35, 12), new Vector3(-45, 0, -15))
            };
            foreach (var s in shots) SidneyPipelineTest.Shot(camera, s.Item2, s.Item3, "Landscaping/after/" + s.Item1 + ".png", 62, 1280, 720);
            File.AppendAllText(Reports + "/validation.txt", "\nPASS foliage stays rendered; close-range clipping preserves shadow modes.\n");
        }
        public static void Inspect()
        {
            EditorSceneManager.OpenScene(Scene);
            Directory.CreateDirectory(Reports);
            var log = new List<string>();
            var region = new Bounds(new Vector3(-35, 8, 0), new Vector3(100, 30, 110));
            foreach (var r in Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (region.Intersects(r.bounds) && r.bounds.size.y > 2)
                    log.Add("BEACON " + PathOf(r.transform) + " bounds=" + r.bounds.ToString("F3") + " materials=" + string.Join(",", r.sharedMaterials.Where(m => m).Select(m => m.name)));
            foreach (var f in Object.FindObjectsByType<SidFoliage>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                log.Add("PLANT " + PathOf(f.transform) + " pos=" + f.transform.position.ToString("F3") + " bounds=" + BoundsOf(f.transform).ToString("F3") + " surface=" + SidneySurface.ClassAt(f.transform.position));
            foreach (var name in new[] { "Garden dressing", "Pocket gardens" })
                foreach (var root in Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None).Where(t => t.name == name))
                    foreach (Transform child in root)
                        log.Add("GARDEN " + PathOf(child) + " pos=" + child.position.ToString("F3") + " bounds=" + BoundsOf(child).ToString("F3"));
            File.WriteAllLines(Reports + "/inspect.txt", log);
            var cam = Camera.main;
            var shots = new[] {
                ("beacon-south", new Vector3(-54, 3, -3), new Vector3(-35, 4, -18)),
                ("beacon-north", new Vector3(-54, 3, 3), new Vector3(-35, 4, 18)),
                ("beach-end", new Vector3(-9, 3, -4), new Vector3(-37, 4, -16)),
                ("beacon-overview", new Vector3(-45, 35, 12), new Vector3(-45, 0, -15)),
                ("front-gardens", new Vector3(-140, 4, -83), new Vector3(-130, 2, -93))
            };
            foreach (var s in shots) SidneyPipelineTest.Shot(cam, s.Item2, s.Item3, "Landscaping/before/" + s.Item1 + ".png", 62, 1280, 720);
        }
    }
}
