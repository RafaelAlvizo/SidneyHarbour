using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Collections.Generic;
using System.Globalization;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using SidneyHarbor.Game;
using Object = UnityEngine.Object;

namespace SidneyHarbor.EditorTools
{
    public static class SidneyHousingElevationAudit
    {
        const string ScenePath = "Assets/Sidney/Scenes/Sidney.unity";
        const string Output = "LocalToolData/ResidentialElevation";
        static string N(float v) => v.ToString("R", CultureInfo.InvariantCulture);
        static readonly Dictionary<Mesh, int[]> TriangleEnds = new Dictionary<Mesh, int[]>();

        static Bounds MapBounds(Bounds b, Matrix4x4 matrix)
        {
            var result = new Bounds(matrix.MultiplyPoint3x4(b.min), Vector3.zero);
            for (int i = 0; i < 8; i++) result.Encapsulate(matrix.MultiplyPoint3x4(new Vector3(
                (i & 1) == 0 ? b.min.x : b.max.x, (i & 2) == 0 ? b.min.y : b.max.y, (i & 4) == 0 ? b.min.z : b.max.z)));
            return result;
        }

        static bool GroundCollider(Collider c) => !c.GetComponentInParent<SidRoom>() && (c.name == "Lawn" && c.GetComponent<Renderer>() || c is MeshCollider &&
            (c.name.StartsWith("Ground", StringComparison.Ordinal) || c.name.StartsWith("Surface", StringComparison.Ordinal) || c.name.StartsWith("Land", StringComparison.Ordinal)));

        static string MaterialAt(RaycastHit hit)
        {
            var mc = hit.collider as MeshCollider;
            var renderer = hit.collider.GetComponent<Renderer>();
            if (!mc || !mc.sharedMesh || !renderer || hit.triangleIndex < 0) return "terrain";
            var mesh = mc.sharedMesh;
            if (!TriangleEnds.TryGetValue(mesh, out var ends))
            {
                int count = 0; ends = new int[mesh.subMeshCount];
                for (int i = 0; i < ends.Length; i++) { count += (int)mesh.GetIndexCount(i) / 3; ends[i] = count; }
                TriangleEnds.Add(mesh, ends);
            }
            int sub = Array.FindIndex(ends, end => hit.triangleIndex < end);
            var mats = renderer.sharedMaterials;
            return sub >= 0 && sub < mats.Length && mats[sub] ? mats[sub].name : "unknown";
        }

        static float Terrain(Vector3 p, out string source)
        {
            float best = float.NegativeInfinity; source = "missing";
            foreach (var hit in Physics.RaycastAll(p + Vector3.up * 10, Vector3.down, 20, ~((1 << 2) | (1 << 4) | (1 << 8)), QueryTriggerInteraction.Ignore))
            {
                if (!GroundCollider(hit.collider) || hit.normal.y < .65f) continue;
                var material = MaterialAt(hit);
                if (material.StartsWith("M_Trim", StringComparison.Ordinal) || material.StartsWith("M_Wood", StringComparison.Ordinal) || material.Contains("Boundary")) continue;
                if (hit.point.y <= best) continue;
                best = hit.point.y; source = hit.collider.name + "/" + material;
            }
            return best;
        }

        static (float min, float max, int missing, string source) Sample(Transform house, Vector3 bodyMin, Vector3 bodyMax, float reference)
        {
            float min = float.PositiveInfinity, max = float.NegativeInfinity; int missing = 0; string source = "";
            int nx = Mathf.CeilToInt((bodyMax.x - bodyMin.x) / .35f), nz = Mathf.CeilToInt((bodyMax.z - bodyMin.z) / .35f);
            for (int i = 0; i <= nx; i++) for (int j = 0; j <= nz; j++)
            {
                var p = house.TransformPoint(new Vector3(Mathf.Lerp(bodyMin.x + .03f, bodyMax.x - .03f, i / (float)nx), 0,
                    Mathf.Lerp(bodyMin.z + .03f, bodyMax.z - .03f, j / (float)nz)));
                p.y = reference;
                float y = Terrain(p, out var material);
                if (float.IsNegativeInfinity(y)) { missing++; continue; }
                min = Mathf.Min(min, y);
                if (y > max) { max = y; source = material; }
            }
            return (min, max, missing, source);
        }

        [MenuItem("Sidney Harbor/Update 2.0/Audit residential terrain elevation")]
        public static void Survey()
        {
            EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single); Physics.SyncTransforms();
            Directory.CreateDirectory(Output); TriangleEnds.Clear();
            var housing = Object.FindAnyObjectByType<SidHousing>();
            var baseHeight = typeof(SidHousing).GetMethod("BaseHeight", BindingFlags.Instance | BindingFlags.NonPublic);
            var rows = new List<string> { "plot,type,baseY,terrainMin,terrainMax,embed,missing,topSource" };
            var surfaces = new List<string> { "model,material,minY,maxY" };
            var authored = new List<string> { "house,x,z,baseY,terrainMin,terrainMax,embed,wallStart,missing,topSource" };
            var interiors = new List<string> { "plot,floorY,terrainColliderHits,frameY,arriveY" };
            var entrances = new List<string> { "plot,type,baseY,deckY,firstStepY,approachY,firstRise,source" };
            var probe = new GameObject("Elevation audit probe").transform;
            foreach (var plot in housing.plots)
            {
                foreach (var type in housing.types.Where(t => plot.types.Contains(t.id)))
                {
                    float y = (float)baseHeight.Invoke(housing, new object[] { plot, type });
                    probe.SetPositionAndRotation(plot.HousePosition(type, y), plot.Rotation);
                    var ground = Sample(probe, type.bodyMin, type.bodyMax, plot.groundY);
                    rows.Add(string.Join(",", plot.id, type.id, N(y), N(ground.min), N(ground.max), N(ground.max - y), ground.missing, ground.source));
                    var step = type.colliders.Where(b => b.center.z > 0 && b.size.x > .8f && b.max.y <= type.deckTop + .01f).OrderBy(b => b.max.y).First();
                    var approach = probe.TransformPoint(new Vector3(type.StepsCentreX, 0, type.stepsFront + .08f)); approach.y = plot.groundY;
                    float approachY = Terrain(approach, out var approachSource);
                    entrances.Add(string.Join(",", plot.id, type.id, N(y), N(y + type.deckTop), N(y + step.max.y), N(approachY), N(y + step.max.y - approachY), approachSource));
                }
                var hits = Physics.OverlapBox(plot.frame.TransformPoint(new Vector3(0, 1.4f, 0)), new Vector3(5.3f, 1.35f, 4.7f),
                    plot.frame.rotation, ~0, QueryTriggerInteraction.Ignore).Count(GroundCollider);
                interiors.Add(string.Join(",", plot.id, N(plot.frame.position.y), hits, N(plot.frame.position.y), N(plot.arrive.position.y)));
            }
            Object.DestroyImmediate(probe.gameObject);
            var houses = Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                .Where(t => t.parent && (t.parent.name == "Storybook buildings" || t.parent.name == "Cozy buildings") &&
                    (t.name.StartsWith("cozy_house_", StringComparison.Ordinal) || t.name.StartsWith("cozy_cottage_", StringComparison.Ordinal)))
                .Concat(Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None).Where(t => t.name == "Hazel's seaside cottage")).Distinct().ToArray();
            var measured = new HashSet<Mesh>();
            foreach (var house in houses)
            {
                var body = SidneyRebuild.LocalExtent(house); float wall = float.PositiveInfinity;
                foreach (var mf in house.GetComponentsInChildren<MeshFilter>(true))
                {
                    var mr = mf.GetComponent<MeshRenderer>(); var mesh = mf.sharedMesh; if (!mr || !mesh) continue;
                    var map = house.worldToLocalMatrix * mf.transform.localToWorldMatrix;
                    var mats = mr.sharedMaterials;
                    for (int sub = 0; sub < mesh.subMeshCount && sub < mats.Length; sub++)
                    {
                        if (!mats[sub]) continue;
                        var b = MapBounds(mesh.GetSubMesh(sub).bounds, map); var lo = b.min; var hi = b.max;
                        if (measured.Add(mesh) || !surfaces.Any(s => s.StartsWith(mesh.name + "," + mats[sub].name + ",", StringComparison.Ordinal)))
                            surfaces.Add(string.Join(",", mesh.name, mats[sub].name, N(lo.y), N(hi.y)));
                        if (mats[sub].name.StartsWith("M_Plaster", StringComparison.Ordinal))
                        { body = new Bounds((lo + hi) / 2, hi - lo); wall = Mathf.Min(wall, house.TransformPoint(lo).y); }
                    }
                }
                var ground = Sample(house, body.min, body.max, house.position.y);
                authored.Add(string.Join(",", house.name, N(house.position.x), N(house.position.z), N(house.position.y), N(ground.min), N(ground.max),
                    N(ground.max - house.position.y), N(wall), ground.missing, ground.source));
            }
            File.WriteAllLines(Output + "/buildable-before.csv", rows);
            File.WriteAllLines(Output + "/authored-before.csv", authored);
            File.WriteAllLines(Output + "/model-surfaces.csv", surfaces);
            File.WriteAllLines(Output + "/interiors-before.csv", interiors);
            File.WriteAllLines(Output + "/entrances-before.csv", entrances);
            Debug.Log("SIDNEY_ELEVATION_SURVEY buildable=" + (rows.Count - 1) + " authored=" + houses.Length + " interiors=" + (interiors.Count - 1));
        }

        public static void Propose()
        {
            EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single); Physics.SyncTransforms();
            Directory.CreateDirectory(Output);
            var housing = Object.FindAnyObjectByType<SidHousing>();
            var rows = new List<string> { "plot,type,baseY,minGround,maxGround,missing,extraSteps,extraDepth,fits,firstRise" };
            foreach (var plot in housing.plots)
                foreach (var type in housing.types.Where(t => plot.types.Contains(t.id)))
                {
                    var support = SidHouseGrounding.Measure(plot, type);
                    float first = type.colliders.Where(b => b.center.z > 0 && b.size.x > .8f && b.max.y <= type.deckTop + .01f).Min(b => b.max.y);
                    rows.Add(string.Join(",", plot.id, type.id, N(support.baseY), N(support.minY), N(support.maxY), support.missing,
                        support.steps.Count, N(support.extraDepth), support.fits, N((support.baseY + first - support.approachY) / (support.steps.Count + 1))));
                }
            var authored = new List<string> { "house,x,z,oldY,newY,minGround,missing,extraSteps,fits" };
            foreach (var house in Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                .Where(t => t.parent && (t.parent.name == "Storybook buildings" || t.parent.name == "Cozy buildings") &&
                    (t.name.StartsWith("cozy_house_", StringComparison.Ordinal) || t.name.StartsWith("cozy_cottage_", StringComparison.Ordinal))))
            {
                var type = SidneyHousing.AuthoredType(house); if (type == null) continue;
                var support = SidneyHousing.AuthoredSupport(house, type, housing.plots.FirstOrDefault(p => p.existingHouse == house.gameObject));
                authored.Add(string.Join(",", house.name, N(house.position.x), N(house.position.z), N(house.position.y), N(support.baseY), N(support.minY), support.missing, support.steps.Count, support.fits));
            }
            File.WriteAllLines(Output + "/proposed-built.csv", rows); File.WriteAllLines(Output + "/proposed-authored.csv", authored);
            Debug.Log("SIDNEY_ELEVATION_PROPOSE built=" + (rows.Count - 1) + " authored=" + (authored.Count - 1));
        }

        static string ApprovedLayout(SidHousing housing)
        {
            var rows = housing.plots.Select(p => string.Join("|", p.id, p.center.ToString("F5"), p.size.ToString("F5"), N(p.yaw),
                N(p.groundY), string.Join("/", p.types), p.frame.position.ToString("F5"), p.arrive.position.ToString("F5"))).ToList();
            rows.AddRange(GameObject.Find("Sidney (town)").transform.Find("Props").Cast<Transform>()
                .Where(p => p.name == "mailbox_post").Select(p => "mailbox|" + p.position.ToString("F5") + "|" + p.rotation.ToString("F5")));
            rows.AddRange(Object.FindObjectsByType<MeshFilter>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                .Where(m => m.name.StartsWith("Ground", StringComparison.Ordinal) || m.name.StartsWith("White garden fence", StringComparison.Ordinal))
                .Select(m => m.name + "|" + AssetDatabase.GetAssetPath(m.sharedMesh) + "|" + m.transform.position.ToString("F5") + "|" + m.transform.rotation.ToString("F5")));
            return string.Join("\n", rows.OrderBy(r => r, StringComparer.Ordinal));
        }

        public static void ApplyAndVerify()
        {
            EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            Directory.CreateDirectory(Output);
            File.WriteAllText(Output + "/approved-layout-before.txt", ApprovedLayout(Object.FindAnyObjectByType<SidHousing>()));
            SidneyHousing.RefreshResidentialElevation();
            Verify();
        }

        public static void Verify()
        {
            EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single); Physics.SyncTransforms(); TriangleEnds.Clear();
            var housing = Object.FindAnyObjectByType<SidHousing>();
            var issues = new List<string>(); var rows = new List<string> { "plot,type,baseY,terrainMax,foundationBottom,extraSteps,rise" };
            if (housing.plots.Count != 142) issues.Add("Approved plot count changed.");
            if (ApprovedLayout(housing) != File.ReadAllText(Output + "/approved-layout-before.txt")) issues.Add("Approved plot, interior, fence or mailbox data changed.");
            var probe = new GameObject("Elevation verification probe").transform;
            foreach (var plot in housing.plots)
                foreach (var type in housing.types.Where(t => plot.types.Contains(t.id)))
                {
                    var support = SidHouseGrounding.Measure(plot, type);
                    probe.SetPositionAndRotation(plot.HousePosition(type, support.baseY), plot.Rotation);
                    var terrain = Sample(probe, type.bodyMin, type.bodyMax, plot.groundY);
                    float bottom = support.baseY + support.foundations.Min(b => b.min.y);
                    float first = type.colliders.Where(b => b.center.z > 0 && b.size.x > .8f && b.max.y <= type.deckTop + .01f).Min(b => b.max.y);
                    float rise = (support.baseY + first - support.approachY) / (support.steps.Count + 1);
                    string id = plot.id + "/" + type.id;
                    if (terrain.max > support.baseY + .005f) issues.Add(id + " terrain enters the model base");
                    if (bottom > terrain.min + .005f) issues.Add(id + " foundation has no ground contact");
                    if (!support.fits) issues.Add(id + " added entrance steps exceed the approved plot");
                    if (support.missing > 0) issues.Add(id + " missing terrain support samples=" + support.missing);
                    if (rise > .35f || rise < -.01f) issues.Add(id + " inaccessible entrance riser=" + N(rise));
                    rows.Add(string.Join(",", plot.id, type.id, N(support.baseY), N(terrain.max), N(bottom), support.steps.Count, N(rise)));
                    var hits = Physics.OverlapBox(plot.frame.TransformPoint(new Vector3(0, 1.4f, 0)), new Vector3(5.3f, 1.35f, 4.7f), plot.frame.rotation, ~0, QueryTriggerInteraction.Ignore);
                    if (hits.Any(GroundCollider)) issues.Add(id + " terrain intersects the interior");
                }
            Object.DestroyImmediate(probe.gameObject);
            int authored = 0;
            var authoredRows = new List<string> { "house,x,z,baseY,terrainMin,terrainMax,extraSteps" };
            foreach (var house in Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                .Where(t => t.parent && (t.parent.name == "Storybook buildings" || t.parent.name == "Cozy buildings") &&
                    (t.name.StartsWith("cozy_house_", StringComparison.Ordinal) || t.name.StartsWith("cozy_cottage_", StringComparison.Ordinal))))
            {
                var type = SidneyHousing.AuthoredType(house); if (type == null) continue;
                var support = SidneyHousing.AuthoredSupport(house, type, housing.plots.FirstOrDefault(p => p.existingHouse == house.gameObject));
                var terrain = Sample(house, type.bodyMin, type.bodyMax, house.position.y);
                if (Mathf.Abs(house.position.y - support.baseY) > .005f || terrain.max > house.position.y + .005f)
                    issues.Add(house.name + " at " + house.position.ToString("F2") + " has incorrect terrain elevation");
                if (!house.Cast<Transform>().Any(t => t.name.StartsWith(SidHouseGrounding.SupportName, StringComparison.Ordinal))) issues.Add(house.name + " missing physical foundation support");
                if (!support.fits || support.missing > 0) issues.Add(house.name + " invalid entrance or terrain support");
                authoredRows.Add(string.Join(",", house.name, N(house.position.x), N(house.position.z), N(house.position.y), N(support.minY), N(support.maxY), support.steps.Count));
                authored++;
            }
            // This named residence has its own design and producer; verify its existing support without changing it.
            foreach (var house in Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None).Where(t => t.name == "Hazel's seaside cottage"))
            {
                var body = SidneyRebuild.LocalExtent(house);
                var terrain = Sample(house, body.min, body.max, house.position.y);
                if (terrain.missing > 0 || Mathf.Abs(terrain.max - house.position.y) > .005f)
                    issues.Add(house.name + " has incorrect terrain elevation");
                authoredRows.Add(string.Join(",", house.name, N(house.position.x), N(house.position.z), N(house.position.y), N(terrain.min), N(terrain.max), 0));
                authored++;
            }
            File.WriteAllLines(Output + "/verified-built.csv", rows);
            File.WriteAllLines(Output + "/verified-authored.csv", authoredRows);
            File.WriteAllLines(Output + "/verification.txt", new[] { "plots=" + housing.plots.Count + " model_placements=" + (rows.Count - 1) + " authored=" + authored + " issues=" + issues.Count }.Concat(issues));
            Debug.Log("SIDNEY_ELEVATION_VERIFY plots=" + housing.plots.Count + " model_placements=" + (rows.Count - 1) + " authored=" + authored + " issues=" + issues.Count);
            if (issues.Count > 0) throw new InvalidOperationException(string.Join("\n", issues));
        }

        public static void ComparisonShots()
        {
            Directory.CreateDirectory("Reports/Sidney/ResidentialElevation");
            var baseline = File.ReadAllLines(Output + "/baseline/authored-before.csv").Skip(1).Select(s => s.Split(',')).ToArray();
            EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            var housing = Object.FindAnyObjectByType<SidHousing>(); var cam = Camera.main;
            var sun = Object.FindObjectsByType<Light>(FindObjectsSortMode.None).FirstOrDefault(l => l.type == LightType.Directional);
            SidneyDayCycle.Apply(11f, sun, .35f);
            foreach (var id in new[] { "R_-20900_-20860", "R_-36760_-13000", "R_-14820_9334" })
            {
                var plot = housing.Plot(id); var house = plot.existingHouse.transform; var position = house.position;
                var row = baseline.First(r => r[0] == house.name && Mathf.Abs(float.Parse(r[1], CultureInfo.InvariantCulture) - position.x) < .01f &&
                    Mathf.Abs(float.Parse(r[2], CultureInfo.InvariantCulture) - position.z) < .01f);
                float oldY = float.Parse(row[3], CultureInfo.InvariantCulture);
                var anchor = new Vector3(position.x, plot.groundY, position.z);
                var at = anchor + house.forward * 7 + house.right * 5 + Vector3.up * 3.2f; var look = anchor + Vector3.up * .9f;
                var generated = house.Cast<Transform>().Where(t => t.name.StartsWith(SidHouseGrounding.SupportName, StringComparison.Ordinal)).ToArray();
                try
                {
                    house.position = new Vector3(position.x, oldY, position.z);
                    foreach (var child in generated) child.gameObject.SetActive(false);
                    SidneyPipelineTest.Shot(cam, at, look, "ResidentialElevation/before-" + id + ".png", 55, 1280, 800);
                }
                finally { house.position = position; foreach (var child in generated) child.gameObject.SetActive(true); }
                SidneyPipelineTest.Shot(cam, at, look, "ResidentialElevation/after-" + id + ".png", 55, 1280, 800);
            }
            // Comparison poses reconstruct the recorded baseline only for rendering; the saved scene stays corrected.
        }

        public static void BuildPlayer()
        {
            Verify(); ComparisonShots();
            SidneyGameBuilder.PlayerOnly();
        }

        public static void Regression()
        {
            Verify();
            var housing = Object.FindAnyObjectByType<SidHousing>();
            int regenerated = 0;
            foreach (var house in Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                .Where(t => t.parent && (t.parent.name == "Storybook buildings" || t.parent.name == "Cozy buildings") &&
                    (t.name.StartsWith("cozy_house_", StringComparison.Ordinal) || t.name.StartsWith("cozy_cottage_", StringComparison.Ordinal))).ToArray())
            {
                var type = SidneyHousing.AuthoredType(house); if (type == null) continue;
                var copy = (GameObject)PrefabUtility.InstantiatePrefab(type.prefab);
                try
                {
                    copy.transform.SetPositionAndRotation(new Vector3(house.position.x, .15f, house.position.z), house.rotation);
                    copy.transform.localScale = house.lossyScale;
                    var plot = housing.plots.FirstOrDefault(p => p.existingHouse == house.gameObject);
                    SidneyHousing.AlignResidentialBuilding(copy.transform, plot);
                    if (Mathf.Abs(copy.transform.position.y - house.position.y) > .005f || SidneyHousing.AlignResidentialBuilding(copy.transform, plot))
                        throw new InvalidOperationException("Fresh residential producer does not reproduce " + house.name);
                    regenerated++;
                }
                finally { Object.DestroyImmediate(copy); }
            }
            File.WriteAllText(Output + "/producer-regression.txt", "fresh residential prefabs=" + regenerated + " repeated changes=0 issues=0\n");
            SidneyPlotBoundaryFix.ValidateInstalled();
            SidneyResidentialAccessFix.Verify();
            // Run last: this existing validator exits the editor in batch mode.
            SidneyValidate.Run();
        }
    }
}
