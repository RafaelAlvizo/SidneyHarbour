using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine.Rendering;
using SidneyHarbor.Game;
using Object = UnityEngine.Object;

namespace SidneyHarbor.EditorTools
{
    /// <summary>Audits authored residential entrances and the physical fence geometry around them.</summary>
    public static class SidneyResidentialAccessFix
    {
        const string ScenePath = "Assets/Sidney/Scenes/Sidney.unity";
        const string ReportDir = "Reports/Sidney/Update2";
        static readonly CultureInfo C = CultureInfo.InvariantCulture;
        static string N(float f) => f.ToString("R", C);
        sealed class FenceSeed
        {
            public string mesh, reason;
            public bool alongX;
            public float line, min, max, width;
            public Quaternion rotation;
            public float groundY;
        }

        static bool IsBoundary(string name) =>
            name.Contains("WhiteBoundaries") ||
            name.StartsWith("White garden fence ", StringComparison.Ordinal);

        static Bounds RenderBounds(Transform t)
        {
            var rs = t.GetComponentsInChildren<Renderer>(true);
            if (rs.Length == 0) return new Bounds();
            var b = rs[0].bounds;
            foreach (var r in rs.Skip(1)) b.Encapsulate(r.bounds);
            return b;
        }

        static string PathOf(Transform t)
        {
            var names = new List<string>();
            while (t) { names.Add(t.name.Replace(',', ' ')); t = t.parent; }
            names.Reverse();
            return string.Join("/", names);
        }

        static bool IsDecorName(string n)
        {
            n = n.ToLowerInvariant();
            return n.Contains("bench") || n.Contains("plant") || n.Contains("flower") ||
                n.Contains("shrub") || n.Contains("bush") || n.Contains("pot") ||
                n.Contains("mailbox") || n.Contains("birdbath") || n.Contains("tree") ||
                n.Contains("hedge") || n.Contains("boulder") || n.Contains("rock") ||
                n.Contains("bin") || n.Contains("crate") || n.Contains("barrel") ||
                n.Contains("picnic");
        }

        static bool InLane(Transform house, Bounds b, float halfWidth, float front)
        {
            if (b.size == Vector3.zero) return false;
            float minX = float.PositiveInfinity, maxX = float.NegativeInfinity;
            float minZ = float.PositiveInfinity, maxZ = float.NegativeInfinity;
            foreach (float x in new[] { b.min.x, b.max.x })
                foreach (float z in new[] { b.min.z, b.max.z })
                {
                    var p = house.InverseTransformPoint(new Vector3(x, b.center.y, z));
                    minX = Mathf.Min(minX, p.x); maxX = Mathf.Max(maxX, p.x);
                    minZ = Mathf.Min(minZ, p.z); maxZ = Mathf.Max(maxZ, p.z);
                }
            return maxX > -halfWidth && minX < halfWidth && maxZ > -.45f && minZ < front;
        }

        [MenuItem("Sidney Harbor/Update 2.0/Survey residential entrances and fence remnants")]
        public static void Survey()
        {
            EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            Physics.SyncTransforms();
            var housing = Object.FindAnyObjectByType<SidHousing>();
            if (!housing || housing.plots.Count != 142)
                throw new InvalidOperationException("Expected 142 installed residential plots.");
            Directory.CreateDirectory(ReportDir);
            var fenceRows = new List<string> { "plot,zone,source,worldX,worldZ,localX,localZ,height" };
            var decorRows = new List<string> { "plot,name,rootPath,worldX,worldZ,localX,localZ,width,depth,colliders" };
            var houseRows = new List<string> { "plot,house,worldX,worldZ,yaw,minX,maxX,minZ,maxZ" };
            var candidates = Object.FindObjectsByType<Transform>(FindObjectsInactive.Include,
                    FindObjectsSortMode.None)
                .Where(t => IsDecorName(t.name) && t.GetComponentsInChildren<Renderer>(true).Length > 0)
                .Select(t => (prop: t, bounds: RenderBounds(t)))
                .ToArray();
            var sites = housing.plots.Where(p => p.existingHouse).ToList();
            var covered = new HashSet<GameObject>(sites.Select(p => p.existingHouse));
            var extraHouses = Object.FindObjectsByType<Transform>(FindObjectsInactive.Include,
                    FindObjectsSortMode.None)
                .Where(t => t.parent && (t.parent.name == "Storybook buildings" ||
                    t.parent.name == "Cozy buildings") &&
                    (t.name.StartsWith("cozy_house_", StringComparison.Ordinal) ||
                     t.name.StartsWith("cozy_cottage_", StringComparison.Ordinal)))
                .Concat(Object.FindObjectsByType<Transform>(FindObjectsInactive.Include,
                    FindObjectsSortMode.None).Where(t => t.name == "Hazel's seaside cottage"))
                .Where(t => !covered.Contains(t.gameObject));
            foreach (var extra in extraHouses)
            {
                covered.Add(extra.gameObject);
                sites.Add(new SidHousePlot { id = "EXTRA_" + extra.name + "_" +
                    Mathf.RoundToInt(extra.position.x * 100) + "_" +
                    Mathf.RoundToInt(extra.position.z * 100), groundY = .15f,
                    existingHouse = extra.gameObject });
            }
            int houses = 0;
            foreach (var plot in sites)
            {
                var house = plot.existingHouse.transform;
                var ext = SidneyRebuild.LocalExtent(house);
                houseRows.Add(string.Join(",", plot.id, house.name, N(house.position.x), N(house.position.z),
                    N(house.eulerAngles.y), N(ext.min.x), N(ext.max.x), N(ext.min.z), N(ext.max.z)));
                houses++;
                void CheckFence(float x, float z, string zone)
                {
                    var origin = house.TransformPoint(new Vector3(x, 0, z));
                    origin.y = plot.groundY + 2.5f;
                    foreach (var hit in Physics.RaycastAll(origin, Vector3.down, 2.6f, ~0,
                                 QueryTriggerInteraction.Ignore))
                    {
                        if (!IsBoundary(hit.collider.name)) continue;
                        if (hit.point.y <= plot.groundY + .18f ||
                            hit.point.y >= plot.groundY + 1.5f) continue;
                        fenceRows.Add(string.Join(",", plot.id, zone, hit.collider.name,
                            N(hit.point.x), N(hit.point.z), N(x), N(z), N(hit.point.y)));
                        break;
                    }
                }
                for (float x = ext.min.x + .12f; x < ext.max.x - .12f; x += .25f)
                    for (float z = ext.min.z + .12f; z < ext.max.z - .12f; z += .25f)
                        CheckFence(x, z, "house");
                for (float x = -1f; x <= 1.01f; x += .25f)
                    for (float z = 0; z <= 7.51f; z += .25f)
                        CheckFence(x, z, "entrance");

                foreach (var candidate in candidates)
                {
                    var prop = candidate.prop; var b = candidate.bounds;
                    if ((b.center - house.position).sqrMagnitude > 16f * 16f) continue;
                    if (prop == house || prop.IsChildOf(house) && prop.name == house.name) continue;
                    if (!InLane(house, b, .9f, 7.5f)) continue;
                    if (b.max.y < plot.groundY + .12f || b.min.y > plot.groundY + 2.4f) continue;
                    var local = house.InverseTransformPoint(b.center);
                    decorRows.Add(string.Join(",", plot.id, prop.name.Replace(',', ' '),
                        PathOf(prop), N(b.center.x), N(b.center.z), N(local.x), N(local.z),
                        N(b.size.x), N(b.size.z), prop.GetComponentsInChildren<Collider>(true).Length));
                }
            }
            File.WriteAllLines(ReportDir + "/residential-access-houses.csv", houseRows);
            File.WriteAllLines(ReportDir + "/residential-access-fence-hits.csv", fenceRows);
            File.WriteAllLines(ReportDir + "/residential-access-decor-hits.csv", decorRows);
            Debug.Log("SIDNEY_ACCESS_SURVEY houses=" + houses + " fence_hits=" + (fenceRows.Count - 1) +
                " decor_hits=" + (decorRows.Count - 1));
        }

        [MenuItem("Sidney Harbor/Update 2.0/Survey buildable house entrances")]
        public static void SurveyBuildEntrances()
        {
            EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            var housing = Object.FindAnyObjectByType<SidHousing>();
            if (!housing || housing.plots.Count != 142) throw new InvalidOperationException("Housing plots missing");
            Directory.CreateDirectory(ReportDir);
            var rows = new List<string> { "plot,type,prop,path,worldX,worldZ,doorX,doorZ,laneX,laneZ,width,depth" };
            var candidates = Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                .Where(t => IsDecorName(t.name) && t.GetComponentsInChildren<Renderer>(true).Length > 0)
                .Select(t => (prop: t, bounds: RenderBounds(t))).ToArray();
            foreach (var plot in housing.plots)
                foreach (var type in housing.types.Where(t => plot.types.Contains(t.id)))
                {
                    var origin = plot.HousePosition(type, plot.groundY);
                    var door = origin + plot.Rotation * new Vector3(type.doorLocal.x, 0, type.doorLocal.y);
                    float start = type.stepsFront + .25f;
                    foreach (var item in candidates)
                    {
                        var b = item.bounds;
                        if ((new Vector2(b.center.x - door.x, b.center.z - door.z)).sqrMagnitude > 15 * 15) continue;
                        if (b.max.y < plot.groundY + .1f || b.min.y > plot.groundY + 2.2f) continue;
                        float minX = float.PositiveInfinity, maxX = float.NegativeInfinity;
                        float minZ = float.PositiveInfinity, maxZ = float.NegativeInfinity;
                        foreach (float x in new[] { b.min.x, b.max.x })
                            foreach (float z in new[] { b.min.z, b.max.z })
                            {
                                var l = Quaternion.Inverse(plot.Rotation) * (new Vector3(x, 0, z) - door);
                                minX = Mathf.Min(minX, l.x); maxX = Mathf.Max(maxX, l.x);
                                minZ = Mathf.Min(minZ, l.z); maxZ = Mathf.Max(maxZ, l.z);
                            }
                        if (maxX < -.85f || minX > .85f || maxZ < -.25f || minZ > 7.5f) continue;
                        var local = Quaternion.Inverse(plot.Rotation) * (b.center - door);
                        rows.Add(string.Join(",", plot.id, type.id, item.prop.name, PathOf(item.prop),
                            N(b.center.x), N(b.center.z), N(door.x), N(door.z), N(local.x), N(local.z),
                            N(b.size.x), N(b.size.z)));
                    }
                }
            File.WriteAllLines(ReportDir + "/residential-build-entrance-props.csv", rows);
            Debug.Log("SIDNEY_BUILD_ENTRANCES prop_hits=" + (rows.Count - 1));
        }

        [MenuItem("Sidney Harbor/Update 2.0/Inspect residential fence segments")]
        public static void InspectFenceSegments()
        {
            Survey();
            var lines = File.ReadAllLines(ReportDir + "/residential-access-fence-hits.csv").Skip(1)
                .Select(s => s.Split(','))
                .GroupBy(a => a[0] + "|" + a[2]);
            var rows = new List<string> { "house,mesh,axis,line,triMin,triMax,triPerpMin,triPerpMax,yMin,yMax" };
            var joins = new List<string> { "house,axis,line,junction,spanMin,spanMax" };
            foreach (var group in lines)
            {
                var samples = group.ToArray();
                var xs = samples.Select(a => float.Parse(a[3], C)).ToArray();
                var zs = samples.Select(a => float.Parse(a[4], C)).ToArray();
                bool alongX = xs.Max() - xs.Min() > zs.Max() - zs.Min();
                float line = alongX ? zs.Average() : xs.Average();
                float seedMin = alongX ? xs.Min() : zs.Min();
                float seedMax = alongX ? xs.Max() : zs.Max();
                var mf = Object.FindObjectsByType<MeshFilter>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                    .FirstOrDefault(m => m.name == samples[0][2]);
                if (!mf) throw new InvalidOperationException("Missing " + samples[0][2]);
                var mesh = mf.sharedMesh; var vs = mesh.vertices;
                for (int sub = 0; sub < mesh.subMeshCount; sub++)
                {
                    var tris = mesh.GetTriangles(sub);
                    for (int i = 0; i < tris.Length; i += 3)
                    {
                        var p = new[] { mf.transform.TransformPoint(vs[tris[i]]), mf.transform.TransformPoint(vs[tris[i + 1]]), mf.transform.TransformPoint(vs[tris[i + 2]]) };
                        float a0 = p.Min(v => alongX ? v.x : v.z), a1 = p.Max(v => alongX ? v.x : v.z);
                        float b0 = p.Min(v => alongX ? v.z : v.x), b1 = p.Max(v => alongX ? v.z : v.x);
                        if (Mathf.Max(Mathf.Abs(b0 - line), Mathf.Abs(b1 - line)) > .45f ||
                            a1 < seedMin - 3 || a0 > seedMax + 3 || a1 - a0 < .4f) continue;
                        rows.Add(string.Join(",", samples[0][0], mf.name, alongX ? "x" : "z", N(line),
                            N(a0), N(a1), N(b0), N(b1), N(p.Min(v => v.y)), N(p.Max(v => v.y))));
                    }
                    for (int i = 0; i < tris.Length; i += 3)
                    {
                        var p = new[] { mf.transform.TransformPoint(vs[tris[i]]), mf.transform.TransformPoint(vs[tris[i + 1]]), mf.transform.TransformPoint(vs[tris[i + 2]]) };
                        float a0 = p.Min(v => alongX ? v.x : v.z), a1 = p.Max(v => alongX ? v.x : v.z);
                        float b0 = p.Min(v => alongX ? v.z : v.x), b1 = p.Max(v => alongX ? v.z : v.x);
                        if (a1-a0 > .45f || b1-b0 < 1f || b0 > line+.4f || b1 < line-.4f ||
                            a1 < seedMin-5 || a0 > seedMax+5) continue;
                        joins.Add(string.Join(",", samples[0][0], alongX ? "x" : "z", N(line), N((a0+a1)/2), N(b0), N(b1)));
                    }
                }
            }
            File.WriteAllLines(ReportDir + "/residential-fence-segments.csv", rows);
            File.WriteAllLines(ReportDir + "/residential-fence-junctions.csv", joins);
            Debug.Log("SIDNEY_FENCE_SEGMENTS " + (rows.Count - 1));
        }

        static IEnumerable<FenceSeed> HouseFenceSeeds(SidHousing housing)
        {
            var sites = housing.plots.Where(p => p.existingHouse).Select(p => (p.id, house: p.existingHouse.transform, p.groundY)).ToList();
            var covered = new HashSet<GameObject>(sites.Select(p => p.house.gameObject));
            var extras = Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                .Where(t => t.parent && (t.parent.name == "Storybook buildings" || t.parent.name == "Cozy buildings") &&
                    (t.name.StartsWith("cozy_house_") || t.name.StartsWith("cozy_cottage_")))
                .Concat(Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                    .Where(t => t.name == "Hazel's seaside cottage"));
            foreach (var t in extras)
                if (covered.Add(t.gameObject)) sites.Add(("EXTRA_" + t.name, t, .15f));
            foreach (var site in sites)
            {
                var ext = SidneyRebuild.LocalExtent(site.house);
                var groups = new Dictionary<string, List<Vector3>>();
                void Probe(float x, float z)
                {
                    var p = site.house.TransformPoint(new Vector3(x, 0, z));
                    p.y = site.groundY + 2.5f;
                    foreach (var hit in Physics.RaycastAll(p, Vector3.down, 2.6f, ~0, QueryTriggerInteraction.Ignore))
                        if (hit.collider.name.Contains("WhiteBoundaries") && hit.point.y > site.groundY + .18f &&
                            hit.point.y < site.groundY + 1.5f)
                        {
                            if (!groups.TryGetValue(hit.collider.name, out var list)) groups[hit.collider.name] = list = new List<Vector3>();
                            list.Add(hit.point); break;
                        }
                }
                for (float x = ext.min.x + .12f; x < ext.max.x - .12f; x += .25f)
                    for (float z = ext.min.z + .12f; z < ext.max.z - .12f; z += .25f) Probe(x, z);
                for (float x = -1f; x <= 1f; x += .25f)
                    for (float z = 0; z <= 7.5f; z += .25f) Probe(x, z);
                foreach (var group in groups)
                {
                    var hits = group.Value;
                    bool alongX = hits.Max(v => v.x) - hits.Min(v => v.x) > hits.Max(v => v.z) - hits.Min(v => v.z);
                    yield return new FenceSeed { mesh = group.Key, reason = site.id, alongX = alongX,
                        line = alongX ? hits.Average(v => v.z) : hits.Average(v => v.x),
                        min = hits.Min(v => alongX ? v.x : v.z), max = hits.Max(v => alongX ? v.x : v.z),
                        width = .21f, rotation = site.house.rotation, groundY = site.groundY };
                }
            }
        }

        static IEnumerable<FenceSeed> FormerDividerSeeds(SidHousing housing)
        {
            var data = (Dictionary<string, object>)SidneyJson.Parse(File.ReadAllText("Assets/Sidney/Resources/sidney_plots.json"));
            foreach (var entry in (data.L("approvedBoundaryCuts") ?? new List<object>()).Cast<Dictionary<string, object>>())
            {
                string id = entry.S("plot");
                var plot = housing.plots.FirstOrDefault(p => p.id == id);
                if (plot == null) throw new InvalidOperationException("Missing plot " + id);
                Vector2 center;
                if (id.StartsWith("R_", StringComparison.Ordinal))
                {
                    var parts = id.Split('_');
                    center = new Vector2(int.Parse(parts[1], C) / 100f, int.Parse(parts[2], C) / 100f);
                }
                else
                {
                    var pd = data.L("plots").Cast<Dictionary<string, object>>().Single(p => p.S("id") == id);
                    center = SidneyJson.ToV2(pd.L("center"));
                }
                var lo = SidneyJson.ToV2(entry.L("min")); var hi = SidneyJson.ToV2(entry.L("max"));
                var points = new List<Vector3>();
                foreach (float x in new[] { lo.x, hi.x }) foreach (float z in new[] { lo.y, hi.y })
                    points.Add(new Vector3(center.x, 0, center.y) + plot.Rotation * new Vector3(x, 0, z));
                bool alongX = points.Max(p => p.x) - points.Min(p => p.x) > points.Max(p => p.z) - points.Min(p => p.z);
                yield return new FenceSeed { mesh = entry.S("mesh"), reason = "former divider " + id,
                    alongX = alongX, line = alongX ? points.Average(p => p.z) : points.Average(p => p.x),
                    min = points.Min(p => alongX ? p.x : p.z), max = points.Max(p => alongX ? p.x : p.z),
                    width = .55f };
            }
        }

        static int RemoveFenceSegments(MeshFilter mf, List<FenceSeed> seeds)
        {
            var source = mf.sharedMesh;
            if (!source || !source.isReadable) throw new InvalidOperationException("Unreadable fence mesh " + mf.name);
            var vs = source.vertices;
            var world = vs.Select(mf.transform.TransformPoint).ToArray();
            var runs = new List<FenceSeed>();
            foreach (var seed in seeds)
            {
                float lo = float.PositiveInfinity, hi = float.NegativeInfinity;
                for (int sub = 0; sub < source.subMeshCount; sub++)
                {
                    var tri = source.GetTriangles(sub);
                    for (int i = 0; i < tri.Length; i += 3)
                    {
                        var p = new[] { world[tri[i]], world[tri[i + 1]], world[tri[i + 2]] };
                        float a0 = p.Min(v => seed.alongX ? v.x : v.z), a1 = p.Max(v => seed.alongX ? v.x : v.z);
                        if (a1 < seed.min - 3 || a0 > seed.max + 3 || a1 - a0 < .35f) continue;
                        if (p.Any(v => Mathf.Abs((seed.alongX ? v.z : v.x) - seed.line) > seed.width)) continue;
                        lo = Mathf.Min(lo, a0); hi = Mathf.Max(hi, a1);
                    }
                }
                if (hi <= lo) continue;
                runs.Add(new FenceSeed { mesh = seed.mesh, reason = seed.reason, alongX = seed.alongX,
                    line = seed.line, min = lo, max = hi, width = seed.width });
            }
            if (runs.Count == 0) return 0;
            var output = new List<int>[source.subMeshCount]; int removed = 0;
            for (int sub = 0; sub < source.subMeshCount; sub++)
            {
                var tri = source.GetTriangles(sub); var keep = new List<int>(tri.Length);
                for (int i = 0; i < tri.Length; i += 3)
                {
                    var a = world[tri[i]]; var b = world[tri[i + 1]]; var c = world[tri[i + 2]];
                    bool cut = false;
                    foreach (var run in runs)
                    {
                        float p0 = Mathf.Min(run.alongX ? a.z : a.x, run.alongX ? b.z : b.x, run.alongX ? c.z : c.x);
                        float p1 = Mathf.Max(run.alongX ? a.z : a.x, run.alongX ? b.z : b.x, run.alongX ? c.z : c.x);
                        if (p0 < run.line - run.width || p1 > run.line + run.width) continue;
                        float x0 = Mathf.Min(run.alongX ? a.x : a.z, run.alongX ? b.x : b.z, run.alongX ? c.x : c.z);
                        float x1 = Mathf.Max(run.alongX ? a.x : a.z, run.alongX ? b.x : b.z, run.alongX ? c.x : c.z);
                        if (x0 < run.min - .025f || x1 > run.max + .025f) continue;
                        if (x1 - x0 < .25f && (x0 < run.min + .2f || x1 > run.max - .2f))
                        {
                            var normal = Vector3.Cross(b - a, c - a).normalized;
                            float axial = run.alongX ? normal.x : normal.z;
                            if (x0 < run.min + .2f && axial > -.5f || x1 > run.max - .2f && axial < .5f) continue;
                        }
                        cut = true; break;
                    }
                    if (cut) removed++;
                    else { keep.Add(tri[i]); keep.Add(tri[i + 1]); keep.Add(tri[i + 2]); }
                }
                output[sub] = keep;
            }
            if (removed == 0) return 0;
            var dst = Object.Instantiate(source);
            dst.name = mf.name + "_access_corrected";
            for (int sub = 0; sub < output.Length; sub++) dst.SetTriangles(output[sub], sub);
            dst.RecalculateBounds();
            const string folder = "Assets/Sidney/Town/Generated/HousingGates";
            string path = folder + "/" + dst.name + ".asset";
            var saved = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (saved) { EditorUtility.CopySerialized(dst, saved); Object.DestroyImmediate(dst); dst = saved; }
            else AssetDatabase.CreateAsset(dst, path);
            mf.sharedMesh = dst;
            foreach (var mc in mf.GetComponents<MeshCollider>()) mc.sharedMesh = dst;
            EditorUtility.SetDirty(mf);
            Debug.Log("SIDNEY_ACCESS_FENCE " + mf.name + " removed=" + removed + " runs=" +
                string.Join(";", runs.Select(r => r.reason + " " + (r.alongX ? "x" : "z") + " " + N(r.min) + ".." + N(r.max))));
            return removed;
        }

        static int ClearRemainingGateCaps(SidHousing housing)
        {
            int total = 0;
            foreach (var seed in HouseFenceSeeds(housing).Where(s => s.max - s.min < .35f))
            {
                // A lone hit after a full side run is removed is a front wall or cap in the doorway.
                // Open a pedestrian-width gap through that wall while leaving the adjoining run outside it.
                var point = seed.alongX ? new Vector3(seed.min, 0, seed.line) : new Vector3(seed.line, 0, seed.min);
                var gate = new SidneyHousing.GateBox { origin = point, rot = seed.rotation,
                    min = new Vector3(-.8f, 0, -.28f), max = new Vector3(.8f, 3f, .28f) };
                var mf = Object.FindObjectsByType<MeshFilter>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                    .Single(m => m.name == seed.mesh);
                var dst = gate.Cut(mf.sharedMesh, mf.transform.localToWorldMatrix, out int gone, out _);
                if (gone == 0) { Object.DestroyImmediate(dst); continue; }
                dst.name = mf.name + "_access_corrected";
                string path = "Assets/Sidney/Town/Generated/HousingGates/" + dst.name + ".asset";
                var saved = AssetDatabase.LoadAssetAtPath<Mesh>(path);
                if (saved) { EditorUtility.CopySerialized(dst, saved); Object.DestroyImmediate(dst); dst = saved; }
                else AssetDatabase.CreateAsset(dst, path);
                mf.sharedMesh = dst;
                foreach (var mc in mf.GetComponents<MeshCollider>()) mc.sharedMesh = dst;
                EditorUtility.SetDirty(mf);
                total += gone;
                Debug.Log("SIDNEY_ACCESS_GATE " + seed.reason + " " + seed.mesh + " triangles=" + gone);
            }
            Physics.SyncTransforms();
            return total;
        }

        /// <summary>Corrects scene-owned fence meshes and their colliders. Safe to call again after a housing rebuild.</summary>
        internal static int ApplyOpenScene()
        {
            var housing = Object.FindAnyObjectByType<SidHousing>();
            // Housing.Install creates 141 plots; SidneyCottageLot.Apply adds P8 afterward.
            if (!housing || housing.plots.Count < 141 || housing.plots.Count > 142)
                throw new InvalidOperationException("Expected 141 or 142 residential plots");
            Physics.SyncTransforms();
            var seeds = HouseFenceSeeds(housing).Concat(FormerDividerSeeds(housing)).ToList();
            int total = 0;
            foreach (var group in seeds.GroupBy(s => s.mesh))
            {
                var mf = Object.FindObjectsByType<MeshFilter>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                    .Single(m => m.name == group.Key);
                total += RemoveFenceSegments(mf, group.ToList());
            }
            Physics.SyncTransforms();
            total += ClearRemainingGateCaps(housing);
            total += ClearEntranceProps(housing);
            total += ClearCriticalMailboxPosts(housing);
            return total;
        }

        [MenuItem("Sidney Harbor/Update 2.0/Correct residential access")]
        public static void Apply()
        {
            var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            int removed = ApplyOpenScene();
            if (removed > 0)
            {
                EditorSceneManager.MarkSceneDirty(scene);
                EditorSceneManager.SaveScene(scene);
                AssetDatabase.SaveAssets();
            }
            Directory.CreateDirectory(ReportDir);
            File.WriteAllText(ReportDir + "/residential-access-result.txt", "access edits=" + removed + Environment.NewLine);
            Debug.Log("SIDNEY_ACCESS_APPLY edits=" + removed);
        }

        static bool MovableEntranceProp(string name)
        {
            name = name.ToLowerInvariant();
            return name.Contains("bench") || name.Contains("flowerbed") || name.Contains("flower_clump") ||
                name.Contains("planter") || name.Contains("plant_tall") || name.Contains("plant_small") ||
                name.Contains("shrub") || name.Contains("bush") || name.Contains("picnic") ||
                name.Contains("birdbath") || name.Contains("pot");
        }

        static bool DeepLaneOverlap(Collider col, Vector3 door, Quaternion rotation,
            float halfWidth, float start, float end, float minimum)
        {
            return DeepLaneOverlap(col.bounds, door, rotation, halfWidth, start, end, minimum);
        }

        static bool DeepLaneOverlap(Bounds b, Vector3 door, Quaternion rotation,
            float halfWidth, float start, float end, float minimum)
        {
            float minX = float.PositiveInfinity, maxX = float.NegativeInfinity;
            float minZ = float.PositiveInfinity, maxZ = float.NegativeInfinity;
            foreach (float x in new[] { b.min.x, b.max.x })
                foreach (float z in new[] { b.min.z, b.max.z })
                {
                    var p = Quaternion.Inverse(rotation) * (new Vector3(x, 0, z) - door);
                    minX = Mathf.Min(minX, p.x); maxX = Mathf.Max(maxX, p.x);
                    minZ = Mathf.Min(minZ, p.z); maxZ = Mathf.Max(maxZ, p.z);
                }
            return Mathf.Min(maxX, halfWidth) - Mathf.Max(minX, -halfWidth) >= minimum &&
                Mathf.Min(maxZ, end) - Mathf.Max(minZ, start) >= minimum;
        }

        static Vector2 VisualLaneOverlap(GameObject prop, EntranceLane lane)
        {
            var inverse = Quaternion.Inverse(lane.rotation);
            var overlap = Vector2.zero;
            foreach (var r in prop.GetComponentsInChildren<Renderer>(true))
            {
                if (!r.enabled || !r.gameObject.activeInHierarchy) continue;
                var b = r.localBounds;
                float minX = float.PositiveInfinity, maxX = float.NegativeInfinity;
                float minZ = float.PositiveInfinity, maxZ = float.NegativeInfinity;
                float minY = float.PositiveInfinity, maxY = float.NegativeInfinity;
                for (int i = 0; i < 8; i++)
                {
                    var local = new Vector3((i & 1) == 0 ? b.min.x : b.max.x,
                        (i & 2) == 0 ? b.min.y : b.max.y,
                        (i & 4) == 0 ? b.min.z : b.max.z);
                    var world = r.transform.TransformPoint(local);
                    var p = inverse * (world - lane.door);
                    minX = Mathf.Min(minX, p.x); maxX = Mathf.Max(maxX, p.x);
                    minZ = Mathf.Min(minZ, p.z); maxZ = Mathf.Max(maxZ, p.z);
                    minY = Mathf.Min(minY, world.y); maxY = Mathf.Max(maxY, world.y);
                }
                if (maxY < lane.plot.groundY + .08f || minY > lane.plot.groundY + 2.2f) continue;
                var width = Mathf.Max(0, Mathf.Min(maxX, lane.halfWidth) - Mathf.Max(minX, -lane.halfWidth));
                var depth = Mathf.Max(0, Mathf.Min(maxZ, lane.end) - Mathf.Max(minZ, lane.start));
                if (Mathf.Min(width, depth) > Mathf.Min(overlap.x, overlap.y)) overlap = new Vector2(width, depth);
            }
            return overlap;
        }

        [MenuItem("Sidney Harbor/Update 2.0/Survey visual entrance props")]
        public static void SurveyVisualEntranceProps()
        {
            EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            var housing = Object.FindAnyObjectByType<SidHousing>();
            var lanes = EntranceLanes(housing);
            var roots = Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                .Where(t => MovableEntranceProp(t.name))
                .Select(t => PrefabUtility.GetOutermostPrefabInstanceRoot(t.gameObject) ?? t.gameObject)
                .Where(go => MovableEntranceProp(go.name))
                .Distinct()
                .Select(go => (go, bounds: RenderBounds(go.transform)))
                .Where(v => v.bounds.size != Vector3.zero)
                .ToArray();
            var rows = new List<string> { "plot,house,prop,x,z,doorX,doorZ,laneHalfWidth,overlapX,overlapZ" };
            foreach (var lane in lanes)
                foreach (var item in roots)
                {
                    if ((new Vector2(item.bounds.center.x - lane.door.x,
                            item.bounds.center.z - lane.door.z)).sqrMagnitude > 20 * 20) continue;
                    if (item.bounds.max.y < lane.plot.groundY + .08f ||
                        item.bounds.min.y > lane.plot.groundY + 2.2f) continue;
                    if (lane.house && item.go.transform.IsChildOf(lane.house)) continue;
                    var overlap = VisualLaneOverlap(item.go, lane);
                    if (overlap.x < lane.minimum || overlap.y < lane.minimum) continue;
                    rows.Add(string.Join(",", lane.plot.id, lane.house ? lane.house.name : "",
                        item.go.name, N(item.bounds.center.x), N(item.bounds.center.z),
                        N(lane.door.x), N(lane.door.z), N(lane.halfWidth), N(overlap.x), N(overlap.y)));
                }
            Directory.CreateDirectory(ReportDir);
            File.WriteAllLines(ReportDir + "/residential-visual-entrance-props.csv", rows.Distinct());
            Debug.Log("SIDNEY_VISUAL_ENTRANCES hits=" + (rows.Count - 1));
        }

        [MenuItem("Sidney Harbor/Update 2.0/Survey authored door glass")]
        public static void SurveyAuthoredDoorGlass()
        {
            EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            var housing = Object.FindAnyObjectByType<SidHousing>();
            var rows = new List<string> { "plot,house,material,localX,localZ,sizeX,sizeZ" };
            foreach (var plot in housing.plots.Where(p => p.existingHouse))
            {
                var house = plot.existingHouse.transform;
                foreach (var mf in house.GetComponentsInChildren<MeshFilter>(true))
                {
                    var mr = mf.GetComponent<MeshRenderer>(); var mesh = mf.sharedMesh;
                    if (!mr || !mesh) continue;
                    for (int sub = 0; sub < mesh.subMeshCount && sub < mr.sharedMaterials.Length; sub++)
                    {
                        var mat = mr.sharedMaterials[sub];
                        if (!mat || !mat.name.Contains("Window")) continue;
                        var b = mesh.GetSubMesh(sub).bounds;
                        var map = house.worldToLocalMatrix * mf.transform.localToWorldMatrix;
                        var p = map.MultiplyPoint3x4(b.center);
                        rows.Add(string.Join(",", plot.id, house.name, mat.name,
                            N(p.x), N(p.z), N(b.size.x), N(b.size.z)));
                    }
                }
            }
            Directory.CreateDirectory(ReportDir);
            File.WriteAllLines(ReportDir + "/residential-authored-door-glass.csv", rows);
            Debug.Log("SIDNEY_AUTHORED_GLASS rows=" + (rows.Count - 1));
        }

        [MenuItem("Sidney Harbor/Update 2.0/Preview corrected entrances")]
        public static void PreviewCorrectedEntrances()
        {
            EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            Directory.CreateDirectory("Reports/Sidney/ResidentialAccess");
            var housing = Object.FindAnyObjectByType<SidHousing>();
            var cam = SidneyLook.Setup(Camera.main ? Camera.main : Object.FindAnyObjectByType<Camera>());
            foreach (var id in new[] { "R_-20000_9363", "R_-18180_-9561", "R_-13000_-9528" })
            {
                var plot = housing.Plot(id);
                if (plot == null || !plot.existingHouse) continue;
                var door = plot.existingHouse.transform.TransformPoint(AuthoredDoorLocal(plot.existingHouse.transform));
                var pos = door + plot.Forward * 9f + Vector3.up * 2.1f;
                SidneyLook.SetTime(11f, pos);
                SidneyPipelineTest.Shot(cam, pos, door + Vector3.up * 1.4f,
                    "ResidentialAccess/entrance-" + id + ".png", 54, 1280, 720);
            }
        }

        sealed class EntranceLane
        {
            public SidHousePlot plot;
            public Transform house;
            public Vector3 door, center;
            public Quaternion rotation;
            public float halfWidth, start, end, minimum;
            public bool authored;
        }

        static Vector3 AuthoredDoorLocal(Transform house)
        {
            foreach (var mf in house.GetComponentsInChildren<MeshFilter>(true))
            {
                var mr = mf.GetComponent<MeshRenderer>(); var mesh = mf.sharedMesh;
                if (!mr || !mesh) continue;
                for (int sub = 0; sub < mesh.subMeshCount && sub < mr.sharedMaterials.Length; sub++)
                {
                    var mat = mr.sharedMaterials[sub];
                    if (!mat || !mat.name.StartsWith("M_ShopWindow", StringComparison.Ordinal)) continue;
                    var b = mesh.GetSubMesh(sub).bounds;
                    var p = (house.worldToLocalMatrix * mf.transform.localToWorldMatrix)
                        .MultiplyPoint3x4(b.center);
                    return new Vector3(p.x, 0, p.z);
                }
            }
            return Vector3.zero;
        }

        static List<EntranceLane> EntranceLanes(SidHousing housing)
        {
            var lanes = new List<EntranceLane>();
            void Add(SidHousePlot plot, Transform house, Vector3 door, Quaternion rotation,
                     float halfWidth, float start, float end, bool authored = false)
            {
                var center = door + rotation * new Vector3(0, 0, (start + end) / 2);
                center.y = plot.groundY + .95f;
                lanes.Add(new EntranceLane { plot = plot, house = house, door = door, center = center,
                    rotation = rotation, halfWidth = halfWidth, start = start, end = end,
                    minimum = halfWidth > 1f ? .2f : .05f, authored = authored });
            }
            foreach (var plot in housing.plots)
                foreach (var type in housing.types.Where(t => plot.types.Contains(t.id)))
                {
                    var origin = plot.HousePosition(type, plot.groundY);
                    var door = origin + plot.Rotation * new Vector3(type.doorLocal.x, 0, type.doorLocal.y);
                    Add(plot, plot.existingHouse ? plot.existingHouse.transform : null, door, plot.Rotation,
                        .65f, .1f, Mathf.Min(plot.size.y / 2 - plot.FrontZ(type) + .1f, 7.5f));
                    Add(plot, plot.existingHouse ? plot.existingHouse.transform : null, door, plot.Rotation,
                        1.15f, -.2f, Mathf.Min(type.stepsFront + 1.1f, 4.2f));
                }
            var covered = new HashSet<GameObject>(housing.plots.Where(p => p.existingHouse).Select(p => p.existingHouse));
            var authored = housing.plots.Where(p => p.existingHouse).Select(p => p.existingHouse.transform)
                .Concat(Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                    .Where(t => t.parent && (t.parent.name == "Storybook buildings" || t.parent.name == "Cozy buildings") &&
                        (t.name.StartsWith("cozy_house_") || t.name.StartsWith("cozy_cottage_")) && !covered.Contains(t.gameObject)))
                .Concat(Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                    .Where(t => t.name == "Hazel's seaside cottage"));
            foreach (var house in authored.Distinct())
            {
                var pseudo = new SidHousePlot { id = "authored " + house.name,
                    center = new Vector2(house.position.x, house.position.z), yaw = house.eulerAngles.y,
                    size = new Vector2(13, 15), groundY = house.position.y, existingHouse = house.gameObject };
                var door = house.TransformPoint(AuthoredDoorLocal(house));
                var plot = housing.plots.FirstOrDefault(p => p.existingHouse == house.gameObject) ?? pseudo;
                Add(plot, house, door, house.rotation, .65f, 0, 7.5f, true);
                Add(plot, house, door, house.rotation, 1.15f, 0, 4.2f, true);
            }
            return lanes;
        }

        static Dictionary<GameObject, (SidHousePlot plot, Vector3 door)> EntranceProps(
            SidHousing housing, List<EntranceLane> lanes = null)
        {
            if (lanes == null) lanes = EntranceLanes(housing);
            var result = new Dictionary<GameObject, (SidHousePlot, Vector3)>();
            var hiddenWhileBuilt = new HashSet<GameObject>(housing.plots.SelectMany(p => p.buildOnlyYard).Where(go => go));
            foreach (var lane in lanes)
                foreach (var col in Physics.OverlapBox(lane.center,
                             new Vector3(lane.halfWidth, .83f, (lane.end - lane.start) / 2),
                             lane.rotation, ~0, QueryTriggerInteraction.Ignore))
                {
                    if (!DeepLaneOverlap(col, lane.door, lane.rotation, lane.halfWidth,
                            lane.start, lane.end, lane.minimum)) continue;
                    var root = PrefabUtility.GetOutermostPrefabInstanceRoot(col.gameObject) ?? col.gameObject;
                    if (!MovableEntranceProp(root.name) || hiddenWhileBuilt.Contains(root) || result.ContainsKey(root) ||
                        lane.house && root.transform.IsChildOf(lane.house)) continue;
                    result[root] = (lane.plot, lane.door);
                }
            var visible = Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                .Where(t => MovableEntranceProp(t.name))
                .Select(t => PrefabUtility.GetOutermostPrefabInstanceRoot(t.gameObject) ?? t.gameObject)
                .Where(go => go.activeInHierarchy && MovableEntranceProp(go.name) &&
                    !go.name.StartsWith("mailbox", StringComparison.OrdinalIgnoreCase) &&
                    !hiddenWhileBuilt.Contains(go))
                .Distinct()
                .Select(go => (go, bounds: RenderBounds(go.transform)))
                .Where(v => v.bounds.size != Vector3.zero)
                .ToArray();
            foreach (var lane in lanes)
                foreach (var item in visible)
                {
                    if (result.ContainsKey(item.go) && !lane.authored) continue;
                    if (lane.house && item.go.transform.IsChildOf(lane.house)) continue;
                    if ((new Vector2(item.bounds.center.x - lane.door.x,
                            item.bounds.center.z - lane.door.z)).sqrMagnitude > 20 * 20) continue;
                    var overlap = VisualLaneOverlap(item.go, lane);
                    if (overlap.x < lane.minimum || overlap.y < lane.minimum) continue;
                    result[item.go] = (lane.plot, lane.door);
                }
            return result;
        }

        static bool RelocationClear(GameObject prop, List<EntranceLane> lanes, List<GameObject> visible)
        {
            var b = RenderBounds(prop.transform);
            if (b.size == Vector3.zero) return false;
            foreach (float x in new[] { b.min.x + .1f, b.max.x - .1f })
                foreach (float z in new[] { b.min.z + .1f, b.max.z - .1f })
                    if (SidneySurface.ClassAt(new Vector3(x, 0, z)) != SidneySurface.None) return false;
            foreach (var hit in Physics.OverlapBox(b.center, b.extents + new Vector3(.04f, 0, .04f),
                         Quaternion.identity, ~0, QueryTriggerInteraction.Ignore))
            {
                if (hit.transform.IsChildOf(prop.transform) || hit.name.StartsWith("Ground_", StringComparison.Ordinal) ||
                    hit.name.StartsWith("Terrain", StringComparison.Ordinal)) continue;
                if (hit.bounds.max.y < b.min.y + .12f) continue;
                return false;
            }
            foreach (var lane in lanes)
            {
                if ((new Vector2(lane.door.x - b.center.x, lane.door.z - b.center.z)).sqrMagnitude > 20 * 20) continue;
                foreach (var col in prop.GetComponentsInChildren<Collider>(true))
                    if (col.enabled && DeepLaneOverlap(col, lane.door, lane.rotation, lane.halfWidth,
                            lane.start, lane.end, lane.minimum)) return false;
                var overlap = VisualLaneOverlap(prop, lane);
                if (overlap.x >= lane.minimum && overlap.y >= lane.minimum) return false;
            }
            foreach (var other in visible)
            {
                if (!other || other == prop) continue;
                var o = RenderBounds(other.transform);
                if (Mathf.Min(b.max.x, o.max.x) - Mathf.Max(b.min.x, o.min.x) > .15f &&
                    Mathf.Min(b.max.z, o.max.z) - Mathf.Max(b.min.z, o.min.z) > .15f &&
                    Mathf.Min(b.max.y, o.max.y) - Mathf.Max(b.min.y, o.min.y) > .15f) return false;
            }
            return true;
        }

        static int ClearEntranceProps(SidHousing housing)
        {
            if (!SidneySurface.Load()) throw new InvalidOperationException("Surface plan missing for entrance prop relocation");
            int moved = 0, removed = 0;
            var lanes = EntranceLanes(housing);
            var visible = Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                .Where(t => MovableEntranceProp(t.name))
                .Select(t => PrefabUtility.GetOutermostPrefabInstanceRoot(t.gameObject) ?? t.gameObject)
                .Where(go => go.activeInHierarchy && MovableEntranceProp(go.name))
                .Distinct().ToList();
            foreach (var item in EntranceProps(housing, lanes).ToList())
            {
                var prop = item.Key;
                if (!prop) continue;
                var plot = item.Value.plot;
                var original = prop.transform.position;
                float side = Vector3.Dot(original - item.Value.door, plot.Right) < 0 ? -1 : 1;
                bool found = false;
                foreach (var offset in new[] { plot.Right * side * .45f, plot.Right * side * .8f,
                             plot.Right * side * 1.2f, plot.Right * side * 1.6f,
                             plot.Right * side * 2.2f, plot.Right * side * 2.8f,
                             -plot.Forward * .9f, -plot.Forward * 1.5f,
                             plot.Right * side * .8f - plot.Forward * .9f,
                             plot.Right * side * 1.2f - plot.Forward * 1.5f,
                             -plot.Right * side * 1.6f, -plot.Right * side * 2.4f })
                {
                    prop.transform.position = original + offset;
                    Physics.SyncTransforms();
                    if (!RelocationClear(prop, lanes, visible)) continue;
                    PrefabUtility.RecordPrefabInstancePropertyModifications(prop.transform);
                    moved++; found = true;
                    Debug.Log("SIDNEY_ACCESS_PROP moved " + prop.name + " " + N(original.x) + "," + N(original.z) +
                        " -> " + N(prop.transform.position.x) + "," + N(prop.transform.position.z));
                    break;
                }
                if (found) continue;
                prop.transform.position = original;
                Physics.SyncTransforms();
                Debug.Log("SIDNEY_ACCESS_PROP removed " + prop.name + " " + N(original.x) + "," + N(original.z));
                foreach (var p in housing.plots) p.existingYard.Remove(prop);
                Object.DestroyImmediate(prop);
                removed++;
            }
            int stale = housing.plots.Sum(p => p.existingYard.RemoveAll(go => !go));
            if (stale > 0) EditorUtility.SetDirty(housing);
            Debug.Log("SIDNEY_ACCESS_PROPS moved=" + moved + " removed=" + removed + " stale_refs=" + stale);
            return moved + removed + stale;
        }

        static int ClearCriticalMailboxPosts(SidHousing housing)
        {
            int authoredMoves = SyncAuthoredMailboxPositions(housing);
            var lanes = EntranceLanes(housing)
                .Where(l => l.authored && l.halfWidth < 1f && housing.plots.Contains(l.plot)).ToList();
            var props = Object.FindObjectsByType<Transform>(FindObjectsInactive.Exclude, FindObjectsSortMode.None)
                .Where(t => t.name == "mailbox_post" && t.parent && t.parent.name == "Props")
                .Select(t => t.gameObject).ToList();
            var visible = Object.FindObjectsByType<Transform>(FindObjectsInactive.Exclude, FindObjectsSortMode.None)
                .Where(t => MovableEntranceProp(t.name))
                .Select(t => PrefabUtility.GetOutermostPrefabInstanceRoot(t.gameObject) ?? t.gameObject)
                .Distinct().ToList();
            bool Crowded(GameObject post, EntranceLane lane)
            {
                var bounds = RenderBounds(post.transform); bounds.Expand(new Vector3(.3f, 0, .3f));
                return visible.Any(other => other && other.name.Contains("bench", StringComparison.OrdinalIgnoreCase) &&
                    bounds.Intersects(RenderBounds(other.transform)));
            }
            int moved = 0;
            foreach (var post in props)
            {
                var lane = lanes.FirstOrDefault(l =>
                {
                    var o = VisualLaneOverlap(post, l);
                    return (o.x > .25f && o.y > .2f || Crowded(post, l)) &&
                        housing.AuthoredMailbox(l.plot) == post.transform;
                });
                if (lane == null) continue;
                var original = post.transform.position;
                float side = lane.plot.Local(original).x < 0 ? -1f : 1f;
                bool found = false;
                foreach (float direction in new[] { -side, side })
                {
                    foreach (float distance in new[] { 1.2f, 1.5f, 1.8f, 2.2f, 2.6f, 3f })
                    {
                        post.transform.position = original + lane.plot.Right * direction * distance;
                        Physics.SyncTransforms();
                        if (Crowded(post, lane) || !RelocationClear(post, lanes, visible) ||
                            housing.AuthoredMailbox(lane.plot) != post.transform) continue;
                        PrefabUtility.RecordPrefabInstancePropertyModifications(post.transform);
                        moved++; found = true;
                        Debug.Log("SIDNEY_ACCESS_MAILBOX moved " + lane.plot.id + " " + N(original.x) + "," + N(original.z) +
                            " -> " + N(post.transform.position.x) + "," + N(post.transform.position.z));
                        break;
                    }
                    if (found) break;
                }
                if (found) continue;
                post.transform.position = original;
                Physics.SyncTransforms();
                throw new InvalidOperationException("No clear lawn location for entrance mailbox " + lane.plot.id);
            }
            return moved + authoredMoves;
        }

        // These authored props keep their existing identity and interaction. Their canonical positions
        // are also used by TownBuilder.Props, so a scene rebuild retains the requested frontage layout.
        static int SyncAuthoredMailboxPositions(SidHousing housing)
        {
            var layout = (Dictionary<string, object>)SidneyJson.Parse(File.ReadAllText("Assets/Sidney/Resources/sidney_layout.json"));
            var sources = layout.L("props").OfType<Dictionary<string, object>>()
                .Where(p => p.S("id") == "mailbox_post" && (p.S("housing_plot") != "" || p.ContainsKey("mailbox_frontage"))).ToArray();
            var owners = housing.plots.Select(p => (plot: p, post: housing.AuthoredMailbox(p))).ToArray();
            var posts = GameObject.Find("Sidney (town)").transform.Find("Props").Cast<Transform>().Where(t => t.name == "mailbox_post").ToArray();
            var resolved = sources.Select(source =>
            {
                var plot = housing.Plot(source.S("housing_plot"));
                if (source.S("housing_plot") != "" && plot == null) throw new InvalidOperationException("Unknown mailbox plot.");
                var post = plot != null ? owners.First(o => o.plot == plot).post : posts.OrderBy(p => (p.position - source.V3("pos")).sqrMagnitude).FirstOrDefault();
                if (!post || plot == null && ((post.position - source.V3("pos")).sqrMagnitude > 16 || owners.Any(o => o.post == post)))
                    throw new InvalidOperationException("Missing or ambiguous source mailbox: " + source.S("housing_plot"));
                return (source, post);
            }).ToArray();
            if (resolved.Select(r => r.post).Distinct().Count() != resolved.Length) throw new InvalidOperationException("Duplicate source mailbox assignment.");
            var edits = new List<(Transform post, Vector3 original)>();
            try
            {
                foreach (var item in resolved)
                {
                    var post = item.post;
                    var target = item.source.V3("pos");
                    if ((post.position - target).sqrMagnitude < .000001f) continue;
                    edits.Add((post, post.position)); post.position = target;
                }
                Physics.SyncTransforms(); mailboxGeometry = null;
                var lanes = EntranceLanes(housing);
                var visible = Object.FindObjectsByType<Transform>(FindObjectsInactive.Exclude, FindObjectsSortMode.None)
                    .Where(t => MovableEntranceProp(t.name)).Select(t => PrefabUtility.GetOutermostPrefabInstanceRoot(t.gameObject) ?? t.gameObject)
                    .Distinct().ToList();
                SidneySurface.Load();
                foreach (var item in resolved)
                {
                    var source = item.source; var post = item.post;
                    if (MailboxGeometryBlocked(post.gameObject) || !RelocationClear(post.gameObject, lanes, visible))
                        throw new InvalidOperationException("Authored mailbox position is obstructed: " + source.S("housing_plot", "scenery"));
                    if (MailboxFenceGap(post.gameObject) + .001f < source.F("fence_clearance"))
                        throw new InvalidOperationException("Authored mailbox is too close to its fence: " + source.S("housing_plot", "scenery"));
                }
                if (owners.Any(o => housing.AuthoredMailbox(o.plot) != o.post))
                    throw new InvalidOperationException("An authored mailbox changed plot ownership.");
                foreach (var edit in edits) PrefabUtility.RecordPrefabInstancePropertyModifications(edit.post);
                return edits.Count;
            }
            catch
            {
                foreach (var edit in edits) edit.post.position = edit.original;
                Physics.SyncTransforms(); mailboxGeometry = null;
                throw;
            }
        }

        [MenuItem("Sidney Harbor/Update 2.0/Apply authored mailbox frontage")]
        public static void ApplyMailboxFrontage()
        {
            var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            var housing = Object.FindAnyObjectByType<SidHousing>();
            int before = GameObject.Find("Sidney (town)").transform.Find("Props").Cast<Transform>().Count(t => t.name == "mailbox_post");
            int changed = SyncAuthoredMailboxPositions(housing);
            int repeated = ClearCriticalMailboxPosts(housing);
            if (repeated != 0) throw new InvalidOperationException("Mailbox frontage is not idempotent.");
            int after = GameObject.Find("Sidney (town)").transform.Find("Props").Cast<Transform>().Count(t => t.name == "mailbox_post");
            if (before != after) throw new InvalidOperationException("Mailbox count changed.");
            EditorSceneManager.MarkSceneDirty(scene); EditorSceneManager.SaveScene(scene);
            Debug.Log("SIDNEY_MAILBOX_APPLY moved=" + changed + " repeated=" + repeated + " posts=" + before + "->" + after);
        }

        public static void ProbeMailboxFrontage()
        {
            EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            Physics.SyncTransforms(); SidneySurface.Load(); mailboxGeometry = null;
            var housing = Object.FindAnyObjectByType<SidHousing>();
            var layout = (Dictionary<string, object>)SidneyJson.Parse(File.ReadAllText("Assets/Sidney/Resources/sidney_layout.json"));
            var sources = layout.L("props").OfType<Dictionary<string, object>>()
                .Where(p => p.S("id") == "mailbox_post" && p.S("housing_plot") != "").ToArray();
            var lanes = EntranceLanes(housing);
            var visible = Object.FindObjectsByType<Transform>(FindObjectsInactive.Exclude, FindObjectsSortMode.None)
                .Where(t => MovableEntranceProp(t.name)).Select(t => PrefabUtility.GetOutermostPrefabInstanceRoot(t.gameObject) ?? t.gameObject)
                .Distinct().ToList();
            MailboxGeometry();
            var rows = new List<string> { "plot,x,y,z,meshBlocked,relocationClear,ownerRetained" };
            foreach (var source in sources)
            {
                var plot = housing.Plot(source.S("housing_plot")); var post = housing.AuthoredMailbox(plot);
                var original = post.position;
                bool found = false;
                foreach (float depth in new[] { 0f, .3f, -.3f, -.6f })
                {
                    foreach (float side in new[] { 0f, -.35f, .35f, -.7f, .7f, -1.05f, 1.05f, -1.4f, 1.4f, -1.8f, 1.8f })
                    {
                        post.position = source.V3("pos") + plot.Right * side + plot.Forward * depth;
                        Physics.SyncTransforms();
                        bool mesh = MailboxGeometryBlocked(post.gameObject);
                        bool clear = RelocationClear(post.gameObject, lanes, visible);
                        bool owner = housing.AuthoredMailbox(plot) == post;
                        if (depth == 0 && side == 0) Debug.Log("SIDNEY_MAILBOX_TARGET " + plot.id + " " + MailboxObstructionDetails(post.gameObject, lanes, visible));
                        rows.Add(string.Join(",", plot.id, N(post.position.x), N(post.position.y), N(post.position.z), mesh, clear, owner));
                        if (mesh || !clear || !owner) continue;
                        Debug.Log("SIDNEY_MAILBOX_CANDIDATE " + rows.Last()); found = true; break;
                    }
                    if (found) break;
                }
                post.position = original; Physics.SyncTransforms();
                if (!found) Debug.LogError("No candidate for " + plot.id);
            }
            File.WriteAllLines("LocalToolData/MailboxFrontage/candidates.csv", rows);
        }

        static string MailboxObstructionDetails(GameObject post, List<EntranceLane> lanes, List<GameObject> visible)
        {
            var b = RenderBounds(post.transform); var expanded = b; expanded.Expand(new Vector3(.2f, 0, .2f));
            expanded.SetMinMax(new Vector3(expanded.min.x, post.transform.position.y + .12f, expanded.min.z), expanded.max);
            var mesh = MailboxGeometry().FirstOrDefault(t => !t.owner.IsChildOf(post.transform) && t.bounds.Intersects(expanded) && TriangleInBox(t.a, t.b, t.c, expanded));
            var hits = Physics.OverlapBox(b.center, b.extents + new Vector3(.04f, 0, .04f), Quaternion.identity, ~0, QueryTriggerInteraction.Ignore)
                .Where(c => !c.transform.IsChildOf(post.transform) && !c.name.StartsWith("Ground_", StringComparison.Ordinal) && c.bounds.max.y >= b.min.y + .12f).Select(c => c.name);
            var overlaps = lanes.Where(l => { var o = VisualLaneOverlap(post, l); return o.x >= l.minimum && o.y >= l.minimum; }).Select(l => l.plot.id + ":" + l.halfWidth);
            var props = visible.Where(other => other && other != post && b.Intersects(RenderBounds(other.transform))).Select(o => o.name);
            return "mesh=" + (mesh != null ? PathOf(mesh.owner) : "none") + " colliders=" + string.Join("|", hits) + " lanes=" + string.Join("|", overlaps) + " props=" + string.Join("|", props);
        }

        [MenuItem("Sidney Harbor/Update 2.0/Survey mailbox frontage")]
        public static void SurveyMailboxFrontage()
        {
            EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            mailboxGeometry = null;
            Physics.SyncTransforms(); SidneySurface.Load();
            var housing = Object.FindAnyObjectByType<SidHousing>();
            var rows = new List<string> { "plot,label,x,y,z,localX,localZ,gateX,gateZ,boundsX,boundsZ,blocked,hits" };
            var posts = GameObject.Find("Sidney (town)").transform.Find("Props").Cast<Transform>()
                .Where(t => t.name == "mailbox_post").ToArray();
            var owners = housing.plots.Select(p => (plot: p, post: housing.AuthoredMailbox(p))).ToArray();
            foreach (var post in posts)
            {
                var plot = owners.FirstOrDefault(p => p.post == post).plot;
                var b = RenderBounds(post);
                var local = plot != null ? plot.Local(post.position) : Vector2.zero;
                var gate = plot != null ? plot.World(0, plot.size.y / 2) : Vector3.zero;
                var hits = Physics.OverlapBox(b.center, b.extents + Vector3.one * .05f,
                    Quaternion.identity, ~0, QueryTriggerInteraction.Ignore)
                    .Where(c => !c.transform.IsChildOf(post) && c.bounds.max.y > post.position.y + .2f)
                    .Select(c => c.name).Distinct();
                rows.Add(string.Join(",", plot?.id ?? "unmapped", plot?.label ?? "", N(post.position.x), N(post.position.y), N(post.position.z),
                    N(local.x), N(local.y), N(gate.x), N(gate.z), N(b.size.x), N(b.size.z), MailboxGeometryBlocked(post.gameObject), string.Join("|", hits)));
            }
            Directory.CreateDirectory("LocalToolData/MailboxFrontage");
            File.WriteAllLines("LocalToolData/MailboxFrontage/survey.csv", rows);
            Debug.Log("SIDNEY_MAILBOX_FRONTAGE posts=" + posts.Length);
        }

        static bool MailboxGeometryBlocked(GameObject post)
        {
            var b = RenderBounds(post.transform); b.Expand(new Vector3(.2f, 0, .2f));
            b.SetMinMax(new Vector3(b.min.x, post.transform.position.y + .12f, b.min.z), b.max);
            return MailboxGeometry().Any(t => !t.owner.IsChildOf(post.transform) && t.bounds.Intersects(b) &&
                TriangleInBox(t.a, t.b, t.c, b));
        }

        static bool IsMailboxFence(MailboxTriangle t)
        {
            bool boundary = IsBoundary(t.owner.name) || t.material.StartsWith("M_WhiteBoundary", StringComparison.Ordinal) ||
                t.owner.name.StartsWith("Ground_", StringComparison.Ordinal) && t.material == "M_Trim";
            var normal = Vector3.Cross(t.b - t.a, t.c - t.a);
            return boundary && t.bounds.max.y > .5f && Mathf.Abs(normal.y) < normal.magnitude * .3f;
        }

        static float MailboxFenceGap(GameObject post)
        {
            var b = RenderBounds(post.transform);
            b.SetMinMax(new Vector3(b.min.x, post.transform.position.y + .12f, b.min.z), b.max);
            var fences = MailboxGeometry().Where(IsMailboxFence).ToArray();
            float min = 0, max = 2;
            for (int i = 0; i < 12; i++)
            {
                float gap = (min + max) / 2; var area = b; area.Expand(new Vector3(gap * 2, 0, gap * 2));
                if (fences.Any(t => t.bounds.Intersects(area) && TriangleInBox(t.a, t.b, t.c, area))) max = gap;
                else min = gap;
            }
            return min;
        }

        public static void PlanSidneyMailboxClearance()
        {
            EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            Physics.SyncTransforms(); SidneySurface.Load(); mailboxGeometry = null;
            var housing = Object.FindAnyObjectByType<SidHousing>();
            var layout = (Dictionary<string, object>)SidneyJson.Parse(File.ReadAllText("Assets/Sidney/Resources/sidney_layout.json"));
            var sources = layout.L("props").OfType<Dictionary<string, object>>().ToArray();
            var lanes = EntranceLanes(housing);
            var visible = Object.FindObjectsByType<Transform>(FindObjectsInactive.Exclude, FindObjectsSortMode.None)
                .Where(t => MovableEntranceProp(t.name)).Select(t => PrefabUtility.GetOutermostPrefabInstanceRoot(t.gameObject) ?? t.gameObject).Distinct().ToList();
            var fences = MailboxGeometry().Where(IsMailboxFence).ToArray();
            var rows = new List<string> { "source,plot,oldX,oldY,oldZ,x,y,z,gapBefore,gapAfter" };
            var checks = new List<string>();
            var owners = housing.plots.Select(p => (plot: p, post: housing.AuthoredMailbox(p))).ToArray();
            var sites = owners.Where(p => p.post && p.plot.label.StartsWith("Sidney Avenue", StringComparison.Ordinal)).ToList();
            var posts = GameObject.Find("Sidney (town)").transform.Find("Props").Cast<Transform>().Where(t => t.name == "mailbox_post");
            foreach (var post in posts.Where(p => !owners.Any(o => o.post == p)))
            {
                var street = owners.Where(o => o.post).OrderBy(o => (o.post.position - post.position).sqrMagnitude).First();
                if (!street.plot.label.StartsWith("Sidney Avenue", StringComparison.Ordinal)) continue;
                var lane = lanes.Where(l => l.authored && l.house).OrderBy(l => (l.door - post.position).sqrMagnitude).First();
                var frame = (lane.door - post.position).sqrMagnitude <= 144 ? lane.plot :
                    new SidHousePlot { center = new Vector2(post.position.x, post.position.z), size = new Vector2(13, 15),
                        yaw = post.eulerAngles.y, groundY = post.position.y };
                int source = Enumerable.Range(0, sources.Length).Where(i => sources[i].S("id") == "mailbox_post")
                    .OrderBy(i => (sources[i].V3("pos") - post.position).sqrMagnitude).First();
                sites.Add((new SidHousePlot { id = "layout:" + source, center = frame.center, size = frame.size,
                    yaw = frame.yaw, groundY = frame.groundY }, post));
            }
            foreach (var site in sites)
            {
                var plot = site.plot; var post = site.post;
                var original = post.position; var local = plot.Local(original);
                var segments = fences.Select(t => (t, a: plot.Local(t.a), b: plot.Local(t.b), c: plot.Local(t.c)))
                    .Where(t => Mathf.Abs(Vector3.Dot(Vector3.Cross(t.t.b - t.t.a, t.t.c - t.t.a).normalized, plot.Forward)) > .85f &&
                        Mathf.Min(t.a.x, Mathf.Min(t.b.x, t.c.x)) < local.x + 3 && Mathf.Max(t.a.x, Mathf.Max(t.b.x, t.c.x)) > local.x - 3)
                    .Select(t => (min: Mathf.Min(t.a.y, Mathf.Min(t.b.y, t.c.y)), max: Mathf.Max(t.a.y, Mathf.Max(t.b.y, t.c.y))))
                    .Where(t => Mathf.Abs((t.min + t.max) / 2 - local.y) < 2.5f).ToArray();
                if (segments.Length == 0) continue;
                var nearest = segments.OrderBy(t => Mathf.Abs((t.min + t.max) / 2 - local.y)).First();
                float line = segments.Where(t => Mathf.Abs(t.min - nearest.min) < .2f).Min(t => t.min);
                var bounds = RenderBounds(post); float frontOffset = float.NegativeInfinity;
                foreach (float x in new[] { bounds.min.x, bounds.max.x })
                    foreach (float z in new[] { bounds.min.z, bounds.max.z })
                        frontOffset = Mathf.Max(frontOffset, plot.Local(new Vector3(x, original.y, z)).y - local.y);
                float before = MailboxFenceGap(post.gameObject);
                if (before >= .55f && local.y + frontOffset <= line - .55f)
                { checks.Add(plot.id + " retained gap=" + N(before)); continue; }
                int source = Array.FindIndex(sources, s => s.S("housing_plot") == plot.id);
                if (source < 0) source = Enumerable.Range(0, sources.Length).Where(i => sources[i].S("id") == "mailbox_post")
                    .OrderBy(i => Vector2.Distance(new Vector2(sources[i].V3("pos").x, sources[i].V3("pos").z), new Vector2(original.x, original.z))).First();
                if (Vector2.Distance(new Vector2(sources[source].V3("pos").x, sources[source].V3("pos").z), new Vector2(original.x, original.z)) > .76f && sources[source].S("housing_plot") != plot.id)
                    throw new InvalidOperationException("Ambiguous source mailbox: " + plot.id);
                bool found = false;
                foreach (float inset in new[] { .6f, .8f, 1f })
                {
                    foreach (float side in new[] { 0f, -.35f, .35f, -.7f, .7f, -1.05f, 1.05f, -1.4f, 1.4f, -1.8f, 1.8f, -2.4f, 2.4f, -2.8f, 2.8f, -3.2f, 3.2f })
                    {
                        post.position = plot.World(local.x + side, line - frontOffset - inset, original.y);
                        Physics.SyncTransforms();
                        float after = MailboxFenceGap(post.gameObject);
                        if (after < .55f || MailboxGeometryBlocked(post.gameObject) || !RelocationClear(post.gameObject, lanes, visible) ||
                            housing.plots.Contains(plot) && housing.AuthoredMailbox(plot) != post) continue;
                        if (!housing.plots.Contains(plot) && owners.Any(o => housing.AuthoredMailbox(o.plot) != o.post)) continue;
                        rows.Add(string.Join(",", source, plot.id, N(original.x), N(original.y), N(original.z), N(post.position.x), N(post.position.y), N(post.position.z), N(before), N(after)));
                        found = true; break;
                    }
                    if (found) break;
                }
                post.position = original; Physics.SyncTransforms();
                if (!found) checks.Add("UNRESOLVED " + plot.id + " gap=" + N(before));
            }
            Directory.CreateDirectory("LocalToolData/MailboxFrontage");
            File.WriteAllLines("LocalToolData/MailboxFrontage/clearance-plan.csv", rows);
            File.WriteAllLines("LocalToolData/MailboxFrontage/clearance-checks.txt", checks);
            Debug.Log("SIDNEY_MAILBOX_CLEARANCE proposed=" + (rows.Count - 1) + " unresolved=" + checks.Count(c => c.StartsWith("UNRESOLVED")));
        }

        sealed class MailboxTriangle
        {
            public Transform owner;
            public string material;
            public Vector3 a, b, c;
            public Bounds bounds;
        }
        static List<MailboxTriangle> mailboxGeometry;
        static List<MailboxTriangle> MailboxGeometry()
        {
            if (mailboxGeometry != null) return mailboxGeometry;
            var areas = Object.FindObjectsByType<Transform>(FindObjectsInactive.Exclude, FindObjectsSortMode.None)
                .Where(t => t.name == "mailbox_post" && t.parent && t.parent.name == "Props")
                .Select(t => { var b = RenderBounds(t); b.Expand(new Vector3(8, 1, 8)); return b; }).ToArray();
            mailboxGeometry = new List<MailboxTriangle>();
            foreach (var mf in Object.FindObjectsByType<MeshFilter>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            {
                var r = mf.GetComponent<Renderer>(); var mesh = mf.sharedMesh;
                if (!r || !r.enabled || !mesh || !areas.Any(a => a.Intersects(r.bounds))) continue;
                var verts = mesh.vertices;
                var matrix = mf.transform.localToWorldMatrix;
                for (int i = 0; i < verts.Length; i++) verts[i] = matrix.MultiplyPoint3x4(verts[i]);
                for (int sub = 0; sub < mesh.subMeshCount; sub++)
                {
                var indices = mesh.GetTriangles(sub);
                var material = sub < r.sharedMaterials.Length && r.sharedMaterials[sub] ? r.sharedMaterials[sub].name : "";
                for (int i = 0; i < indices.Length; i += 3)
                {
                    var a = verts[indices[i]]; var b = verts[indices[i + 1]]; var c = verts[indices[i + 2]];
                    var bounds = new Bounds(a, Vector3.zero); bounds.Encapsulate(b); bounds.Encapsulate(c);
                    if (bounds.max.y < .27f || bounds.min.y > 1.8f || !areas.Any(area => area.Intersects(bounds))) continue;
                    mailboxGeometry.Add(new MailboxTriangle { owner = mf.transform, material = material, a = a, b = b, c = c, bounds = bounds });
                }
                }
            }
            return mailboxGeometry;
        }

        static bool TriangleInBox(Vector3 a, Vector3 b, Vector3 c, Bounds box)
        {
            a -= box.center; b -= box.center; c -= box.center;
            bool Separated(Vector3 axis)
            {
                float p = Vector3.Dot(a, axis), q = Vector3.Dot(b, axis), r = Vector3.Dot(c, axis);
                var e = box.extents;
                float radius = e.x * Mathf.Abs(axis.x) + e.y * Mathf.Abs(axis.y) + e.z * Mathf.Abs(axis.z);
                return Mathf.Min(p, Mathf.Min(q, r)) > radius || Mathf.Max(p, Mathf.Max(q, r)) < -radius;
            }
            var edges = new[] { b - a, c - b, a - c };
            if (Separated(Vector3.right) || Separated(Vector3.up) || Separated(Vector3.forward) ||
                Separated(Vector3.Cross(edges[0], edges[1]))) return false;
            foreach (var edge in edges)
                if (Separated(Vector3.Cross(edge, Vector3.right)) || Separated(Vector3.Cross(edge, Vector3.up)) ||
                    Separated(Vector3.Cross(edge, Vector3.forward))) return false;
            return true;
        }

        public static void PreviewMailboxFrontage()
        {
            SurveyMailboxFrontage();
            var housing = Object.FindAnyObjectByType<SidHousing>();
            var cam = Camera.main ? Camera.main : Object.FindAnyObjectByType<Camera>();
            var sun = Object.FindObjectsByType<Light>(FindObjectsSortMode.None).FirstOrDefault(l => l.type == LightType.Directional);
            SidneyDayCycle.Apply(11f, sun, .35f);
            var layout = (Dictionary<string, object>)SidneyJson.Parse(File.ReadAllText("Assets/Sidney/Resources/sidney_layout.json"));
            var selected = layout.L("props").OfType<Dictionary<string, object>>()
                .Where(p => p.S("id") == "mailbox_post" && p.S("housing_plot") != "")
                .Select(p => p.S("housing_plot")).ToHashSet();
            var before = (File.Exists("LocalToolData/MailboxFrontage/before.csv")
                    ? File.ReadAllLines("LocalToolData/MailboxFrontage/before.csv") : Array.Empty<string>()).Skip(1)
                .Select(line => line.Split(',')).Where(p => selected.Contains(p[0])).ToDictionary(p => p[0], p =>
                    new Vector3(float.Parse(p[2], C), float.Parse(p[3], C), float.Parse(p[4], C)));
            Directory.CreateDirectory("Reports/Sidney/ResidentialAccess");
            foreach (var plot in housing.plots.Where(p => selected.Contains(p.id)))
            {
                var post = housing.AuthoredMailbox(plot); if (!post) continue;
                var anchor = before.TryGetValue(plot.id, out var oldPosition) ? oldPosition : post.position;
                var target = anchor + Vector3.up * .8f;
                SidneyPipelineTest.Shot(cam, anchor + plot.Forward * 5.2f + Vector3.up * 3.2f,
                    target, "ResidentialAccess/mailbox-" + plot.id + ".png", 57, 640, 440);
            }
        }

        public static void SurveyMailboxFenceSeparation()
        {
            EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            Physics.SyncTransforms(); mailboxGeometry = null;
            var housing = Object.FindAnyObjectByType<SidHousing>();
            var geometry = MailboxGeometry();
            var cam = Camera.main ? Camera.main : Object.FindAnyObjectByType<Camera>();
            var sun = Object.FindObjectsByType<Light>(FindObjectsSortMode.None).FirstOrDefault(l => l.type == LightType.Directional);
            SidneyDayCycle.Apply(11f, sun, .35f);
            var rows = new List<string> { "plot,postX,postZ,object,material,minX,maxX,minY,maxY,minZ,maxZ" };
            foreach (var plot in housing.plots.Where(p => p.label.StartsWith("Sidney Avenue", StringComparison.Ordinal)))
            {
                var post = housing.AuthoredMailbox(plot); if (!post) continue;
                var area = RenderBounds(post); area.Expand(new Vector3(2.8f, 0, 2.8f));
                foreach (var group in geometry.Where(t => !t.owner.IsChildOf(post) && t.bounds.Intersects(area) && TriangleInBox(t.a, t.b, t.c, area))
                    .GroupBy(t => (t.owner, t.material)))
                {
                    var b = group.First().bounds; foreach (var tri in group.Skip(1)) b.Encapsulate(tri.bounds);
                    rows.Add(string.Join(",", plot.id, N(post.position.x), N(post.position.z), group.Key.owner.name, group.Key.material,
                        N(b.min.x), N(b.max.x), N(b.min.y), N(b.max.y), N(b.min.z), N(b.max.z)));
                }
                if (new[] { "R_-20000_9363", "R_-14820_9334", "R_-18180_9491" }.Contains(plot.id))
                    SidneyPipelineTest.Shot(cam, post.position + plot.Right * 3.5f + plot.Forward * 1.4f + Vector3.up * 2.5f,
                        post.position + Vector3.up * .6f, Path.GetFullPath("LocalToolData/MailboxFrontage/side-before-" + plot.id + ".png"), 55, 960, 640);
            }
            File.WriteAllLines("LocalToolData/MailboxFrontage/fence-neighbours.csv", rows);
            Debug.Log("SIDNEY_MAILBOX_NEIGHBOURS rows=" + (rows.Count - 1));
        }

        public static void ApplyAndPreviewMailboxFrontage()
        {
            ApplyMailboxFrontage();
            PreviewMailboxFrontage();
        }

        public static void BuildMailboxFrontagePlayer()
        {
            ApplyMailboxFrontage();
            PlanSidneyMailboxClearance();
            if (File.ReadAllLines("LocalToolData/MailboxFrontage/clearance-plan.csv").Length > 1 ||
                File.ReadAllLines("LocalToolData/MailboxFrontage/clearance-checks.txt").Any(line => line.StartsWith("UNRESOLVED", StringComparison.Ordinal)))
                throw new InvalidOperationException("Sidney Avenue still has mailbox fence clearance violations.");
            SidneyGameBuilder.PlayerOnly();
        }

        [MenuItem("Sidney Harbor/Update 2.0/Survey physical entrance obstructions")]
        public static void SurveyEntranceObstructions()
        {
            EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            Physics.SyncTransforms();
            var housing = Object.FindAnyObjectByType<SidHousing>();
            if (!housing || housing.plots.Count != 142) throw new InvalidOperationException("Housing plots missing");
            var rows = new List<string> { "plot,prop,path,x,z,doorX,doorZ,localX,localZ" };
            foreach (var item in EntranceProps(housing))
            {
                var b = RenderBounds(item.Key.transform);
                var plot = item.Value.plot; var door = item.Value.door;
                var l = Quaternion.Inverse(plot.Rotation) * (b.center - door);
                rows.Add(string.Join(",", plot.id, item.Key.name, PathOf(item.Key.transform),
                    N(b.center.x), N(b.center.z), N(door.x), N(door.z), N(l.x), N(l.z)));
            }
            Directory.CreateDirectory(ReportDir);
            File.WriteAllLines(ReportDir + "/residential-entrance-obstructions.csv", rows);
            Debug.Log("SIDNEY_ENTRANCE_OBSTRUCTIONS " + (rows.Count - 1));
        }

        [MenuItem("Sidney Harbor/Update 2.0/Verify residential access")]
        public static void Verify()
        {
            Survey();
            int fenceHits = File.ReadAllLines(ReportDir + "/residential-access-fence-hits.csv").Length - 1;
            SurveyEntranceObstructions();
            int propHits = File.ReadAllLines(ReportDir + "/residential-entrance-obstructions.csv").Length - 1;
            var housing = Object.FindAnyObjectByType<SidHousing>();
            int missingPlots = housing.plots.Count(p => p.types.Count == 0 || !p.frame || !p.arrive);
            int mismatchedColliders = 0, dividerFaces = 0;
            var meshFilters = Object.FindObjectsByType<MeshFilter>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            foreach (var mf in meshFilters.Where(m => m.name.Contains("WhiteBoundaries")))
                foreach (var mc in mf.GetComponents<MeshCollider>())
                    if (mc.sharedMesh != mf.sharedMesh) mismatchedColliders++;
            foreach (var seed in FormerDividerSeeds(housing))
            {
                var mf = meshFilters.Single(m => m.name == seed.mesh);
                var vs = mf.sharedMesh.vertices;
                for (int sub = 0; sub < mf.sharedMesh.subMeshCount; sub++)
                {
                    var tri = mf.sharedMesh.GetTriangles(sub);
                    for (int i = 0; i < tri.Length; i += 3)
                    {
                        var p = new[] { mf.transform.TransformPoint(vs[tri[i]]),
                            mf.transform.TransformPoint(vs[tri[i + 1]]), mf.transform.TransformPoint(vs[tri[i + 2]]) };
                        if (p.Any(v => Mathf.Abs((seed.alongX ? v.z : v.x) - seed.line) > seed.width)) continue;
                        float a0 = p.Min(v => seed.alongX ? v.x : v.z), a1 = p.Max(v => seed.alongX ? v.x : v.z);
                        if (a1 - a0 > .25f && a1 > seed.min + .25f && a0 < seed.max - .25f) dividerFaces++;
                    }
                }
            }
            string result = "plots=" + housing.plots.Count + " missing=" + missingPlots + Environment.NewLine +
                "authored houses=" + (File.ReadAllLines(ReportDir + "/residential-access-houses.csv").Length - 1) + Environment.NewLine +
                "fence footprint/entry hits=" + fenceHits + Environment.NewLine +
                "entrance prop visual/physical hits=" + propHits + Environment.NewLine +
                "former divider faces=" + dividerFaces + Environment.NewLine +
                "fence collider mismatches=" + mismatchedColliders + Environment.NewLine;
            File.WriteAllText(ReportDir + "/residential-access-validation.txt", result);
            Debug.Log("SIDNEY_ACCESS_VERIFY " + result.Replace(Environment.NewLine, " "));
            if (housing.plots.Count != 142 || missingPlots > 0 || fenceHits > 0 || propHits > 0 ||
                dividerFaces > 0 || mismatchedColliders > 0)
                throw new InvalidOperationException("Residential access validation failed; see " + ReportDir + "/residential-access-validation.txt");
        }
    }
}
