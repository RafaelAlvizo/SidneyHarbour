using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using UnityEditor;
using UnityEditor.SceneManagement;
using SidneyHarbor.Game;
using Object = UnityEngine.Object;

namespace SidneyHarbor.EditorTools
{
    /// <summary>Applies and verifies the residential placement rectangles and approved divider cuts.</summary>
    public static class SidneyPlotBoundaryFix
    {
        const string ScenePath = "Assets/Sidney/Scenes/Sidney.unity";
        const string DataPath = "Assets/Sidney/Resources/sidney_plots.json";
        const string ReportDir = "Reports/Sidney/Update2";
        static readonly CultureInfo C = CultureInfo.InvariantCulture;
        static string N(float value) => value.ToString("R", C);

        [MenuItem("Sidney Harbor/Update 2.0/Apply physical plot boundaries")]
        public static void Apply()
        {
            var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            Physics.SyncTransforms();
            var housing = Object.FindAnyObjectByType<SidHousing>();
            if (!housing || housing.plots.Count != 142)
                throw new InvalidOperationException("Expected 142 installed housing plots.");
            var data = (Dictionary<string, object>)SidneyJson.Parse(File.ReadAllText(DataPath));
            var adjustments = SidneyHousing.BoundaryAdjustments(data);
            var byId = housing.plots.ToDictionary(p => p.id);
            var originals = housing.plots.ToDictionary(p => p.id, p => new SidHousePlot
            {
                id = p.id, center = p.center, size = p.size, yaw = p.yaw, groundY = p.groundY
            });
            if (adjustments.Keys.Any(id => !byId.ContainsKey(id)))
                throw new InvalidOperationException("Unknown plot adjustment ID.");
            var changed = new List<string>();
            foreach (var plot in housing.plots)
            {
                var beforeCenter = plot.center; var beforeSize = plot.size;
                SidneyHousing.ApplyBoundaryAdjustment(plot, adjustments);
                if (!plot.types.All(id => housing.types.Any(t => t.id == id && plot.Fits(t))))
                    throw new InvalidOperationException("A house model no longer fits " + plot.id);
                if (plot.center != beforeCenter || plot.size != beforeSize) changed.Add(plot.id);
            }
            foreach (var plot in housing.plots)
                SidneyHousing.AssignBuildOnlyYard(plot, housing.types, data);
            int removed = SidneyHousing.CutApprovedDividers(data, originals);
            EditorUtility.SetDirty(housing);
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            AssetDatabase.SaveAssets();
            var report = new List<string> { "plots=" + housing.plots.Count + " adjusted=" + changed.Count +
                " approved_divider_triangles_removed=" + removed, "adjusted_ids=" + string.Join(",", changed) };
            File.WriteAllLines(ReportDir + "/physical-boundary-apply.txt", report);
            Debug.Log("SIDNEY_PHYSICAL_APPLY " + report[0]);
        }

        [MenuItem("Sidney Harbor/Update 2.0/Validate installed physical plots")]
        public static void ValidateInstalled()
        {
            EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            Physics.SyncTransforms();
            var housing = Object.FindAnyObjectByType<SidHousing>();
            if (!housing) throw new InvalidOperationException("SidHousing is missing.");
            var data = (Dictionary<string, object>)SidneyJson.Parse(File.ReadAllText(DataPath));
            var adjustments = SidneyHousing.BoundaryAdjustments(data);
            var plots = housing.plots;
            var issues = new List<string>();
            var hits = new List<string> { "plot,x,z,source" };
            if (plots.Count != 142 || plots.Select(p => p.id).Distinct().Count() != 142)
                issues.Add("plot count or IDs changed");
            int online = plots.Count(p => housing.types.All(t => p.types.Contains(t.id) && p.Fits(t)));
            if (online != 124) issues.Add("multiplayer plot count changed: " + online);

            foreach (var plot in plots)
            {
                if (adjustments.TryGetValue(plot.id, out var entry) &&
                    (Vector2.Distance(plot.center, SidneyJson.ToV2(entry.L("center"))) > .002f ||
                     Vector2.Distance(plot.size, SidneyJson.ToV2(entry.L("size"))) > .002f))
                    issues.Add(plot.id + " installed rectangle differs from housing data");
                float hx = plot.size.x / 2, hz = plot.size.y / 2;
                foreach (string typeId in plot.types)
                {
                    var type = housing.types.FirstOrDefault(t => t.id == typeId);
                    if (type == null || !plot.Fits(type))
                    {
                        issues.Add(plot.id + " no longer fits " + typeId);
                        continue;
                    }
                    float x0 = -type.BodyCentreX + type.boundsMin.x;
                    float x1 = -type.BodyCentreX + type.boundsMax.x;
                    float z0 = plot.FrontZ(type) + type.boundsMin.z;
                    float z1 = plot.FrontZ(type) + type.boundsMax.z;
                    if (x0 < -hx + .07f || x1 > hx - .07f || z0 < -hz + .09f || z1 > hz - .34f)
                        issues.Add(plot.id + "/" + typeId + " model outside area");
                }

                int wallHits = 0;
                for (float x = -hx + .12f; x < hx - .12f; x += .1f)
                    for (float z = -hz + .12f; z < hz - .12f; z += .1f)
                    {
                        string source = RaisedBoundary(plot, x, z);
                        if (source == null) continue;
                        wallHits++;
                        hits.Add(plot.id + "," + N(x) + "," + N(z) + "," + source);
                    }
                if (wallHits > 0) issues.Add(plot.id + " raised wall inside area: " + wallHits + " cells");

                bool road = false;
                for (float x = -hx + .25f; x < hx - .25f && !road; x += .5f)
                    for (float z = -hz + .25f; z < hz - .25f; z += .5f)
                        if (SidneySurface.IsRoad(plot.World(x, z)))
                        {
                            issues.Add(plot.id + " touches road"); road = true; break;
                        }
                bool ground = true;
                for (int i = 0; i <= 6 && ground; i++)
                    for (int j = 0; j <= 6; j++)
                    {
                        var at = plot.World((i / 6f - .5f) * plot.size.x,
                            (j / 6f - .5f) * plot.size.y);
                        bool found = Physics.RaycastAll(new Vector3(at.x, 40, at.z), Vector3.down, 80f,
                            ~((1 << 2) | (1 << 4) | (1 << 8)), QueryTriggerInteraction.Ignore)
                            .Any(h => (h.collider.name.StartsWith("Ground") ||
                                       h.collider.name.StartsWith("Surface") ||
                                       h.collider.name.StartsWith("Land")) &&
                                      h.normal.y > .65f && h.point.y <= at.y + .5f &&
                                      h.point.y >= at.y - .75f);
                        if (!found)
                        {
                            issues.Add(plot.id + " no ground"); ground = false; break;
                        }
                    }
            }

            for (int i = 0; i < plots.Count; i++)
                for (int j = i + 1; j < plots.Count; j++)
                {
                    var a = Box(plots[i]); var b = Box(plots[j]);
                    if (Mathf.Min(a.xMax, b.xMax) - Mathf.Max(a.xMin, b.xMin) > .05f &&
                        Mathf.Min(a.yMax, b.yMax) - Mathf.Max(a.yMin, b.yMin) > .05f)
                        issues.Add(plots[i].id + " overlaps " + plots[j].id);
                }

            var tableEntries = (data.L("buildOnlyYard") ?? new List<object>())
                .Cast<Dictionary<string, object>>()
                .ToDictionary(entry => entry.S("plot"), entry => entry.S("name"));
            foreach (var plot in plots)
            {
                int expected = tableEntries.ContainsKey(plot.id) ? 1 : 0;
                if (plot.buildOnlyYard.Count != expected ||
                    (expected == 1 && (!plot.buildOnlyYard[0] ||
                     plot.buildOnlyYard[0].name != tableEntries[plot.id] ||
                     !plot.buildOnlyYard[0].activeSelf)))
                    issues.Add(plot.id + " build-only yard prop reference is missing or inactive");
            }
            if (tableEntries.Count != 3 ||
                plots.SelectMany(p => p.buildOnlyYard).Where(go => go).Distinct().Count() != 3)
                issues.Add("build-only table count changed");
            var toggleYard = typeof(SidHousing).GetMethod("SetBuildOnlyYard",
                System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic);
            if (toggleYard == null) issues.Add("build-only table runtime toggle is missing");
            else foreach (var plot in plots.Where(p => p.buildOnlyYard.Count == 1))
            {
                var table = plot.buildOnlyYard[0];
                if (!table) continue;
                var colliders = table.GetComponentsInChildren<Collider>(true);
                if (colliders.Length == 0) issues.Add(plot.id + " table has no collider");
                try
                {
                    toggleYard.Invoke(null, new object[] { plot, true });
                    if (table.activeSelf || colliders.Any(c => c.gameObject.activeInHierarchy))
                        issues.Add(plot.id + " table remains solid while a house stands");
                }
                finally { toggleYard.Invoke(null, new object[] { plot, false }); }
                if (!table.activeSelf) issues.Add(plot.id + " table did not return to the empty plot");
            }

            var town = GameObject.Find("Sidney (town)");
            foreach (var name in data.L("approvedBoundaryCuts").Cast<Dictionary<string, object>>()
                         .Select(entry => entry.S("mesh")).Distinct())
            {
                var matches = town.GetComponentsInChildren<MeshFilter>(true)
                    .Where(m => m.name == name).ToArray();
                if (matches.Length != 1 || !matches[0].sharedMesh ||
                    !(matches[0].sharedMesh.name.Contains("_boundary_corrected") ||
                      matches[0].sharedMesh.name.Contains("_access_corrected")) ||
                    matches[0].GetComponent<MeshCollider>()?.sharedMesh != matches[0].sharedMesh)
                    issues.Add(name + " approved boundary cut or collider is missing");
            }

            var output = new List<string> { "plots=" + plots.Count + " online=" + online +
                " adjusted=" + adjustments.Count + " build_only_tables=" + tableEntries.Count +
                " issues=" + issues.Count };
            output.AddRange(issues);
            File.WriteAllLines(ReportDir + "/physical-installed-check.txt", output);
            File.WriteAllLines(ReportDir + "/physical-installed-check-hits.csv", hits);
            Debug.Log("SIDNEY_PHYSICAL_INSTALLED " + output[0]);
            if (issues.Count > 0)
                throw new InvalidOperationException("Installed physical plots failed: " + issues.Count);
        }

        static Rect Box(SidHousePlot plot)
        {
            var a = plot.World(-plot.size.x / 2, -plot.size.y / 2);
            var b = plot.World(plot.size.x / 2, plot.size.y / 2);
            return Rect.MinMaxRect(Mathf.Min(a.x, b.x), Mathf.Min(a.z, b.z),
                Mathf.Max(a.x, b.x), Mathf.Max(a.z, b.z));
        }

        static string RaisedBoundary(SidHousePlot plot, float x, float z)
        {
            var at = plot.World(x, z, plot.groundY + 2.5f);
            foreach (var hit in Physics.RaycastAll(at, Vector3.down, 2.6f, ~0,
                         QueryTriggerInteraction.Ignore))
            {
                string name = hit.collider.name;
                if (!name.Contains("WhiteBoundaries") &&
                    !name.StartsWith("White garden fence ", StringComparison.Ordinal)) continue;
                if (hit.point.y <= plot.groundY + .18f ||
                    hit.point.y >= plot.groundY + 1.5f) continue;
                return name;
            }
            return null;
        }
    }
}
