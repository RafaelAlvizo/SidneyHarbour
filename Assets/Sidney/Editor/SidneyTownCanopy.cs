using System.Collections.Generic;
using System.Linq;
using System.IO;
using UnityEditor.SceneManagement;
using SidneyHarbor.Game;
using Unity.Collections;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.AI;
using UnityEngine.Rendering;

namespace SidneyHarbor.EditorTools
{
    // Process the existing scene before SidneyBuildInstancing, including when building the player only.
    [BuildCallbackVersion(3)]
    public sealed class SidneyTownCanopy : IProcessSceneWithReport
    {
        const string ScenePath = "Assets/Sidney/Scenes/Sidney.unity";
        const string PropsPath = "Assets/Sidney/Props/";

        const string PlanPath = "Assets/Sidney/Town/Generated/canopy_planting.bytes";
        [System.Serializable]
        sealed class Site
        {
            public Vector3 position;
            public string from, to;
            public float crownRadius;
            public bool garden;
        }
        [System.Serializable]
        sealed class Plan
        {
            public List<Site> sites = new List<Site>();
        }

        [MenuItem("Sidney Harbor/Town/Recalculate canopy planting")]
        public static void Recalculate()
        {
            // Work on the saved town without saving the transient trees or the review camera.
            if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            var scene = EditorSceneManager.OpenScene(ScenePath);
            try
            {
                Survey(scene);
            }
            finally { EditorSceneManager.OpenScene(ScenePath); }
        }

        internal static void Survey(Scene scene)
        {
            var plan = new Plan();
            Apply(scene, plan);
            if (!plan.sites.Any(s => !string.IsNullOrEmpty(s.from)) || !plan.sites.Any(s => string.IsNullOrEmpty(s.from)))
                throw new System.InvalidOperationException("No valid street or grove planting sites found.");
            File.WriteAllText(PlanPath, JsonUtility.ToJson(plan));
            AssetDatabase.ImportAsset(PlanPath);
        }

        const string PlantingRoot = "SH-23 Avenue Planting";
        const float CornerClearance = 12f;
        const float TreeSpacing = 5.6f;
        const float StreetCrownRadius = 4.5f, GroveCrownRadius = 7f, GardenCrownRadius = 2.7f;
        static readonly float[] GardenDepths = { .35f, -.34f, .16f, -.13f };
        static readonly float[] Setbacks = { 3.8f, 5f, 7.5f, 10f, 13f };
        static readonly Vector3[] SoilProbes = { Vector3.right, Vector3.left, Vector3.forward, Vector3.back,
            new Vector3(1, 0, 1), new Vector3(1, 0, -1), new Vector3(-1, 0, 1), new Vector3(-1, 0, -1) };

        public int callbackOrder => -200;

        public void OnProcessScene(Scene scene, BuildReport report)
        {
            if (scene.path != ScenePath || (report != null && !BuildPipeline.isBuildingPlayer)) return;

            Apply(scene, null);
        }

        static void Apply(Scene scene, Plan survey)
        {
            var roots = scene.GetRootGameObjects();
            if (roots.Any(root => root.name == PlantingRoot)) return;

            var transforms = roots.SelectMany(root => root.GetComponentsInChildren<Transform>(true)).ToArray();
            var trees = transforms.Where(t => t.name == "street_tree" || t.name == "garden_tree" || t.name == "park_tree").ToArray();
            var models = new Dictionary<string, MeshFilter>();
            var arches = new Dictionary<(Mesh, int), Mesh>();
            var planting = new GameObject(PlantingRoot);
            SceneManager.MoveGameObjectToScene(planting, scene);

            var streets = new List<Street>();
            if (SidCozyData.Load())
            {
                foreach (var (a, b) in SidCozyData.Edges)
                    if (a != b)
                        streets.Add(new Street(a, b));
            }

            foreach (var t in transforms)
                if (t.name == "wild_tree" && t.TryGetComponent<LODGroup>(out var forestLod)) forestLod.RecalculateBounds();

            foreach (var tree in trees)
            {
                var street = tree.name == "street_tree"
                    ? streets.FirstOrDefault(edge => edge.Arch && edge.TowardRoad(tree.position, out _))
                    : null;
                if (DressTree(tree, models, arches, street) && tree.gameObject.activeInHierarchy)
                    street.ArchedTrees.Add(tree.position);
            }

            int streetCount = 0, groveCount = 0, gardenCount = 0;
            var savedPlan = survey == null ? AssetDatabase.LoadAssetAtPath<TextAsset>(PlanPath) : null;
            if (savedPlan)
            {
                // Player-build scene copies need no active physics world. Replay the surveyed
                // sites and rebuild their shared visuals, trunk obstacles and drifting leaves.
                var edges = streets.ToDictionary(edge => (edge.From, edge.To));
                foreach (var site in JsonUtility.FromJson<Plan>(savedPlan.text).sites)
                {
                    Street street = null;
                    if (!string.IsNullOrEmpty(site.from) && !edges.TryGetValue((site.from, site.to), out street)) continue;
                    if (!AddTree(street, planting.transform, site.position, site.crownRadius, site.garden, models, arches))
                        throw new System.InvalidOperationException("Missing tree model at " + site.position);
                    if (street != null) streetCount++; else if (site.garden) gardenCount++; else groveCount++;
                }
            }
            else if (SidneySurface.Load())
            {
                var housing = roots.Select(root => root.GetComponentInChildren<SidHousing>(true)).FirstOrDefault(h => h);
                var layout = SidneyTownBuilder.LoadLayout();
                var sites = new PlantingSites(scene, housing, transforms, layout.F("seaY"));
                Physics.SyncTransforms();
                bool Plant(ref Vector3 p, Street street, float spacing, float preferredRadius, bool garden = false)
                {
                    if (!sites.TrySite(ref p, spacing, preferredRadius, out float radius) ||
                        !AddTree(street, planting.transform, p, radius, garden, models, arches)) return false;
                    survey?.sites.Add(new Site { position = p, from = street?.From, to = street?.To, crownRadius = radius, garden = garden });
                    sites.Occupy(p);
                    return true;
                }
                foreach (var street in streets)
                {
                    float step = street.Arch ? 7f : Mathf.Lerp(13.5f, 7.2f, Density(street.Start + street.Along * street.Length * .5f));
                    for (int side = -1; side <= 1; side += 2)
                    {
                        for (float along = CornerClearance + (side == 1 ? .45f * step : 0f);
                             along <= street.Length - CornerClearance; along += step)
                        {
                            var kerb = street.Start + street.Along * along + street.Side * (side * street.HalfWidth);
                            foreach (float setback in Setbacks)
                            {
                                var p = kerb + street.Side * (side * setback);
                                if (!Plant(ref p, street, TreeSpacing, StreetCrownRadius)) continue;
                                streetCount++;
                                break;
                            }
                        }
                    }
                }

                // Sample both sides of the front and back garden. Mature blocks can support
                // several neighbours sharing a canopy, while other blocks retain open lawns.
                void Garden(Vector2 centre, Vector2 size, Quaternion rotation, float groundY)
                {
                    var middle = new Vector3(centre.x, groundY, centre.y);
                    var random = TreeRandom(middle);
                    float density = Density(middle);
                    if (random.NextDouble() > .46f + density * .54f) return;
                    int remaining = density > .64f ? 3 : 2;
                    float firstSide = random.Next(2) == 0 ? -1f : 1f;
                    foreach (float depth in GardenDepths)
                        for (int side = -1; side <= 1; side += 2)
                        {
                            var p = middle + rotation * new Vector3(side * firstSide * (size.x * .5f - 2.2f), 0, depth * size.y);
                            if (!Plant(ref p, null, TreeSpacing, StreetCrownRadius, true)) continue;
                            gardenCount++;
                            if (--remaining == 0) return;
                        }
                }
                if (housing)
                    foreach (var lot in housing.plots) Garden(lot.center, lot.size, lot.Rotation, lot.groundY);
                foreach (var home in sites.Neighbours)
                    Garden(home.lotCenter, home.lotSize, home.LotRotation, home.gate.y);

                // Across the playable land, including the park, outskirts and waterfront lawns.
                // One jittered candidate per cell, thinned in openings and tighter in groves.
                var limits = layout.L("bounds");
                var town = Rect.MinMaxRect((float)(double)limits[0], (float)(double)limits[1],
                    (float)(double)limits[2], (float)(double)limits[3]);
                var rng = new System.Random(2307);
                const float cell = 7.25f;
                for (float x = town.xMin; x < town.xMax; x += cell)
                    for (float z = town.yMin; z < town.yMax; z += cell)
                    {
                        var p = new Vector3(x + (float)rng.NextDouble() * cell, 0, z + (float)rng.NextDouble() * cell);
                        float density = Density(p);
                        if (p.x >= town.xMax || p.z >= town.yMax ||
                            rng.NextDouble() > Mathf.Lerp(.28f, .98f, density)) continue;
                        if (!Plant(ref p, null, Mathf.Lerp(9.5f, 6.15f, density), GroveCrownRadius)) continue;
                        groveCount++;
                    }
            }

            var leafMaterial = AssetDatabase.LoadAssetAtPath<Material>("Assets/Sidney/Materials/M_LeafBlob.mat");
            if (leafMaterial && streets.Any(street => street.ArchedTrees.Count > 0))
            {
                var material = new Material(leafMaterial) { name = "Avenue leaf ochre" };
                material.SetColor("_Color", new Color(.69f, .31f, .08f));
                material.SetFloat("_Cull", (float)CullMode.Off);
                var leaf = CreateLeafMesh();
                foreach (var street in streets.Where(edge => edge.ArchedTrees.Count > 0))
                    AddLeaves(street, planting.transform, leaf, material);
            }

            Debug.Log($"SH-23 canopy: {streetCount} street trees, {gardenCount} garden trees, {groveCount} grove trees and {streets.Sum(street => street.ArchedTrees.Count)} avenue trees with roadward crowns.");
        }

        sealed class Street
        {
            public readonly string From, To;
            public readonly Vector3 Start, Along, Side;
            public readonly float Length, HalfWidth;
            public readonly bool Arch;
            public readonly string Species;
            public readonly List<Vector3> ArchedTrees = new List<Vector3>();

            public Street(string a, string b)
            {
                From = a;
                To = b;
                Start = SidCozyData.Nodes[a];
                var end = SidCozyData.Nodes[b];
                Length = Vector3.Distance(Start, end);
                Along = (end - Start).normalized;
                Side = Vector3.Cross(Along, Vector3.up);
                HalfWidth = SidTraffic.HalfWidth(a, b);
                // Mount Baker and Oakville use repeated broadleaf rows, with open junctions.
                bool avenue = Mathf.Approximately(Start.z, end.z);
                Arch = avenue ? Mathf.Abs(Start.z) == 160f || Mathf.Abs(Start.z) == 80f && Mathf.Min(Start.x, end.x) < -160
                    : Mathf.Approximately(Start.x, end.x) && Mathf.Abs((Start.z + end.z) * .5f) > 80;
                Species = Arch ? (Start.z > 0 ? "oak" : "maple") : null;
            }

            public bool TowardRoad(Vector3 p, out Vector3 direction)
            {
                Vector3 offset = p - Start;
                float along = Vector3.Dot(offset, Along);
                float across = Vector3.Dot(offset, Side);
                direction = -Mathf.Sign(across) * Side;
                return along >= CornerClearance && along <= Length - CornerClearance
                    && Mathf.Abs(across) >= HalfWidth + SidneySurface.SidewalkWidth
                    && Mathf.Abs(across) <= HalfWidth + 5f;
            }
        }

        static MeshFilter Model(string species, int variant, Dictionary<string, MeshFilter> models)
        {
            string path = PropsPath + "tree_" + species + "_" + variant + ".fbx";
            if (!models.TryGetValue(path, out var model))
            {
                var asset = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                model = asset ? asset.GetComponentInChildren<MeshFilter>() : null;
                models.Add(path, model);
            }

            return model;
        }

        static bool DressTree(Transform tree, Dictionary<string, MeshFilter> models,
            Dictionary<(Mesh, int), Mesh> arches, Street street)
        {
            var filter = tree.GetComponentInChildren<MeshFilter>(true);
            if (!filter || !filter.sharedMesh || !filter.TryGetComponent<MeshRenderer>(out var renderer)) return false;
            var position = tree.position;
            var rng = TreeRandom(position);

            // Authored trees already have metre-scale trunks and age-specific crowns. Swap only
            // the visual mesh: housing ownership, collision, scene references and navigation stay intact.
            if (tree.name != "park_tree")
            {
                var species = street?.Species ?? SpeciesAt(position, rng, tree.name == "garden_tree");
                var model = Model(species, rng.Next(VariantCount(species)), models);
                if (model && model.TryGetComponent<MeshRenderer>(out var source))
                {
                    filter.sharedMesh = model.sharedMesh;
                    renderer.sharedMaterials = source.sharedMaterials;
                }
            }
            bool arched = street != null && street.TowardRoad(position, out var roadward)
                && ArchMesh(filter, roadward, arches);
            if (tree.TryGetComponent<LODGroup>(out var lod)) lod.RecalculateBounds();
            return arched;
        }

        static System.Random TreeRandom(Vector3 p) =>
            new System.Random(Mathf.RoundToInt(p.x * 100) * 397 ^ Mathf.RoundToInt(p.z * 100));

        // Coherent patches keep one or two species recurring across neighbouring gardens.
        static float Density(Vector3 p) => Mathf.SmoothStep(0, 1,
            Mathf.InverseLerp(.32f, .69f, Mathf.PerlinNoise(32.1f + p.x / 91f, 71.4f + p.z / 91f)));

        static string SpeciesAt(Vector3 p, System.Random rng, bool garden)
        {
            int pick = rng.Next(100);
            if (garden && pick < 30) return pick < 17 ? "cherry" : "plum";
            if (pick < 64)
            {
                float band = Mathf.PerlinNoise(17.2f + p.x / 78f, 46.7f + p.z / 78f);
                if (band < .36f) return "fir";
                if (band < .49f) return "oak";
                if (band < .63f) return "maple";
                return garden ? "plum" : "arbutus";
            }
            if (pick < 76) return "cherry";
            if (pick < 85) return "plum";
            if (pick < 94) return "arbutus";
            if (pick == 99) return "autumn";
            return "fir";
        }

        static int VariantCount(string species) =>
            species == "cherry" || species == "maple" || species == "fir" ? 3 : species == "autumn" ? 1 : 2;

        sealed class PlantingSites
        {
            readonly Scene scene;
            readonly float seaLevel;
            readonly SidHousing housing;
            public readonly SidNeighbourHome[] Neighbours;
            readonly List<(SidHousePlot lot, Rect body, float doorX, float steps)> futureHomes =
                new List<(SidHousePlot, Rect, float, float)>();
            readonly Dictionary<Vector2Int, List<Vector3>> occupied = new Dictionary<Vector2Int, List<Vector3>>();
            readonly Collider[] hits = new Collider[32];
            const float Bin = 16f;

            public PlantingSites(Scene scene, SidHousing housing, Transform[] transforms, float seaLevel)
            {
                this.scene = scene;
                this.seaLevel = seaLevel;
                this.housing = housing;
                Neighbours = scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<SidNeighbourHome>(true)).ToArray();
                if (housing)
                    foreach (var plot in housing.plots)
                        foreach (string id in plot.types.Concat(plot.npcTypes).Distinct())
                        {
                            var type = housing.Type(id);
                            if (type == null) continue;
                            var lot = plot.Site(type);
                            float front = lot.FrontZ(type), x = -type.BodyCentreX;
                            futureHomes.Add((lot, Rect.MinMaxRect(x + type.boundsMin.x, front + type.boundsMin.z,
                                x + type.boundsMax.x, front + type.boundsMax.z), x + type.StepsCentreX, front + type.stepsFront));
                        }
                foreach (var t in transforms)
                    if (t.name.Contains("_tree") || t.name.StartsWith("tree_")) Occupy(t.position);
            }

            static Vector2Int BinAt(Vector3 p) => new Vector2Int(Mathf.FloorToInt(p.x / Bin), Mathf.FloorToInt(p.z / Bin));

            public void Occupy(Vector3 p)
            {
                var key = BinAt(p);
                if (!occupied.TryGetValue(key, out var points)) occupied[key] = points = new List<Vector3>();
                points.Add(p);
            }

            public bool TrySite(ref Vector3 p, float spacing, float preferredRadius, out float crownRadius)
            {
                crownRadius = preferredRadius;
                var key = BinAt(p);
                for (int x = -1; x <= 1; x++)
                    for (int z = -1; z <= 1; z++)
                        if (occupied.TryGetValue(key + new Vector2Int(x, z), out var points))
                            foreach (var q in points)
                                if ((q.x - p.x) * (q.x - p.x) + (q.z - p.z) * (q.z - p.z) < spacing * spacing) return false;
                foreach (var node in SidCozyData.Nodes.Values)
                    if ((node - p).sqrMagnitude < CornerClearance * CornerClearance) return false;
                if (!housing) return false;
                foreach (var home in Neighbours)
                {
                    if (!home.Contains(p, 2f)) continue;
                    if (home.UsesFrontageAt(p)) return false;
                    var local = home.Local(p);
                    var gate = home.Local(home.gate);
                    if (Mathf.Abs(local.x - gate.x) <= home.gateWidth / 2 + 1f &&
                        local.z >= home.Local(home.steps).z - 1f && local.z <= gate.z + 1f) return false;
                }
                foreach (var home in futureHomes)
                {
                    if (!home.lot.Contains(p, crownRadius + 1f)) continue;
                    var local = home.lot.Local(p);
                    if (Mathf.Abs(local.x - home.doorX) < 1.7f && local.y >= home.steps - 1f &&
                        local.y <= home.lot.size.y / 2 + 1f) return false;
                    float dx = Mathf.Max(0, Mathf.Max(home.body.xMin - local.x, local.x - home.body.xMax));
                    float dz = Mathf.Max(0, Mathf.Max(home.body.yMin - local.y, local.y - home.body.yMax));
                    crownRadius = Mathf.Min(crownRadius, Mathf.Sqrt(dx * dx + dz * dz) - .25f);
                    if (crownRadius < GardenCrownRadius) return false;
                }
                return TryPlantingGround(scene, ref p, hits, ref crownRadius) && p.y > seaLevel;
            }
        }

        const int PlantingMask = ~((1 << 2) | (1 << 4) | (1 << 8));

        static bool TryPlantingGround(Scene scene, ref Vector3 p, Collider[] hits, ref float crownRadius)
        {
            var physics = scene.GetPhysicsScene();
            if (!GrassAt(physics, scene, p, out float height, out _)) return false;
            // The surface plan predates raised garden lawns. On mapped paving require
            // actual continuous lawn over every cell, including the trunk's soil margin.
            for (int x = -4; x <= 4; x++)
                for (int z = -4; z <= 4; z++)
                {
                    var q = p + new Vector3(x * .25f, 0, z * .25f);
                    byte surface = SidneySurface.ClassAt(q);
                    if (surface == SidneySurface.Road || surface == SidneySurface.Kerb || surface == SidneySurface.Round) return false;
                    if (surface == SidneySurface.Pave && (!GrassAt(physics, scene, q, out float h, out bool lawn) ||
                        !lawn || Mathf.Abs(h - height) > .15f)) return false;
                }
            foreach (var direction in SoilProbes)
                if (!GrassAt(physics, scene, p + direction * 1.05f, out float edge, out _) || Mathf.Abs(edge - height) > .15f)
                    return false;

            p.y = height;
            // Clear fences, street furniture and buildings above the planting position.

            int count = physics.OverlapBox(p + Vector3.up * 2.65f, new Vector3(1.45f, 2.5f, 1.45f), hits,
                Quaternion.identity, PlantingMask, QueryTriggerInteraction.Ignore);
            if (count == hits.Length) return false;
            for (int i = 0; i < count; i++)
                if (hits[i].gameObject.scene == scene && !Ground(hits[i])) return false;
            // The crown also needs room beside upper storeys, not just beside the trunk.
            if (CrownFits(physics, scene, p, hits, crownRadius)) return true;
            crownRadius = GardenCrownRadius;
            return CrownFits(physics, scene, p, hits, crownRadius);
        }

        static bool CrownFits(PhysicsScene physics, Scene scene, Vector3 p, Collider[] hits, float radius)
        {
            int count = physics.OverlapBox(p + Vector3.up * 10.5f, new Vector3(radius, 8f, radius), hits,
                Quaternion.identity, PlantingMask, QueryTriggerInteraction.Ignore);
            if (count == hits.Length) return false;
            for (int i = 0; i < count; i++)
                if (hits[i].gameObject.scene == scene && !Ground(hits[i]) && !hits[i].GetComponentInParent<SidFoliage>())
                    return false;
            return true;
        }

        static bool Ground(Collider c) => SidneyScenePolish.IsGround(c) || c.name == "Lawn";

        static bool GrassAt(PhysicsScene physics, Scene scene, Vector3 p, out float height, out bool lawn)
        {
            height = 0f; lawn = false;
            if (!physics.Raycast(p + Vector3.up * 18f, Vector3.down, out var hit, 24f, PlantingMask, QueryTriggerInteraction.Ignore)
                || hit.collider.gameObject.scene != scene || hit.normal.y < .9f || !Ground(hit.collider)
                || !SidneyLandscaping.Grass(hit)) return false;
            height = hit.point.y;
            lawn = hit.collider.name == "Lawn";
            return true;
        }

        static bool AddTree(Street street, Transform parent, Vector3 p, float clearance, bool garden, Dictionary<string, MeshFilter> models,
            Dictionary<(Mesh, int), Mesh> arches)
        {
            var rng = TreeRandom(p);
            bool arch = street != null && street.Arch && street.TowardRoad(p, out _);
            string species = arch ? street.Species : SpeciesAt(p, rng, garden || street != null);
            if (!arch && clearance < 3.5f)
                species = rng.Next(3) == 0 ? "plum" : "cherry";
            var model = Model(species, rng.Next(VariantCount(species)), models);
            if (!model || !model.sharedMesh || !model.TryGetComponent<MeshRenderer>(out var source)) return false;

            var tree = new GameObject(street != null ? "street_tree (infill)" : garden ? "garden_tree (infill)" : "grove_tree (infill)");
            tree.transform.SetParent(parent, false);
            tree.transform.position = p;
            tree.transform.rotation = Quaternion.Euler(0, rng.Next(16) * 22.5f, 0);
            var visual = new GameObject(species);
            visual.transform.SetParent(tree.transform, false);
            float size = Mathf.Lerp(.86f, 1.12f, (float)rng.NextDouble());
            // Keep the crown inside the surveyed upper-storey clearance. The avenue
            // deformation then carries its upper branches out over the carriageway.
            Bounds bounds = model.sharedMesh.bounds;
            float radius = new Vector2(Mathf.Max(Mathf.Abs(bounds.min.x), Mathf.Abs(bounds.max.x)),
                Mathf.Max(Mathf.Abs(bounds.min.z), Mathf.Abs(bounds.max.z))).magnitude;
            float spread = Mathf.Min(size, clearance / Mathf.Max(radius, .01f));
            visual.transform.localScale = new Vector3(spread, size, spread);
            var filter = visual.AddComponent<MeshFilter>();
            filter.sharedMesh = model.sharedMesh;
            var renderer = visual.AddComponent<MeshRenderer>();
            renderer.sharedMaterials = source.sharedMaterials;
            if (arch && street.TowardRoad(p, out var roadward) && ArchMesh(filter, roadward, arches))
                street.ArchedTrees.Add(p);

            var trunk = tree.AddComponent<CapsuleCollider>();
            trunk.radius = .42f;
            trunk.height = 2.4f;
            trunk.center = Vector3.up * 1.2f;
            var obstacle = tree.AddComponent<NavMeshObstacle>();
            obstacle.shape = NavMeshObstacleShape.Capsule;
            obstacle.center = trunk.center;
            obstacle.radius = trunk.radius;
            obstacle.height = trunk.height;
            obstacle.carving = true;

            var lod = tree.AddComponent<LODGroup>();
            lod.SetLODs(new[] { new LOD(.01f, new Renderer[] { renderer }) });
            lod.RecalculateBounds();
            SidFoliage.Tag(tree);
            return true;
        }

        static bool ArchMesh(MeshFilter filter, Vector3 roadward, Dictionary<(Mesh, int), Mesh> arches)
        {
            var source = filter.sharedMesh;
            if (source.bounds.size.y <= 0f) return false;

            // Quantize local directions so instances share their bent meshes despite varying tree yaw.
            Vector3 local = filter.transform.InverseTransformVector(roadward);
            int sector = Mathf.RoundToInt(Mathf.Atan2(local.z, local.x) * (8f / Mathf.PI)) & 15;
            var key = (source, sector);
            if (!arches.TryGetValue(key, out var mesh))
            {
                float angle = sector * Mathf.PI / 8f;
                mesh = BendCrown(source, new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * 5.2f);
                arches.Add(key, mesh);
            }
            filter.sharedMesh = mesh;
            return true;
        }

        static Mesh BendCrown(Mesh source, Vector3 reach)
        {
            using var data = MeshUtility.AcquireReadOnlyMeshData(source);
            var input = data[0];
            using var positions = new NativeArray<Vector3>(input.vertexCount, Allocator.Temp);
            using var normals = new NativeArray<Vector3>(input.vertexCount, Allocator.Temp);
            input.GetVertices(positions);
            input.GetNormals(normals);

            BendVertices(positions, normals, source.bounds, reach);

            var mesh = new Mesh { name = source.name + " avenue crown", indexFormat = source.indexFormat };
            mesh.SetVertices(positions);
            mesh.SetNormals(normals);
            if (input.HasVertexAttribute(VertexAttribute.Color))
            {
                using var colors = new NativeArray<Color32>(input.vertexCount, Allocator.Temp);
                input.GetColors(colors);
                mesh.SetColors(colors);
            }
            if (input.HasVertexAttribute(VertexAttribute.TexCoord0))
            {
                using var uv = new NativeArray<Vector2>(input.vertexCount, Allocator.Temp);
                input.GetUVs(0, uv);
                mesh.SetUVs(0, uv);
            }
            mesh.subMeshCount = input.subMeshCount;
            for (int sub = 0; sub < input.subMeshCount; sub++)
            {
                var section = input.GetSubMesh(sub);
                using var indices = new NativeArray<int>(section.indexCount, Allocator.Temp);
                input.GetIndices(indices, sub);
                mesh.SetIndices(indices.ToArray(), section.topology, sub, false);
            }
            mesh.RecalculateBounds();
            if (input.HasVertexAttribute(VertexAttribute.TexCoord0)) mesh.RecalculateTangents();
            return mesh;
        }

        static void BendVertices(NativeArray<Vector3> positions, NativeArray<Vector3> normals, Bounds bounds, Vector3 reach)
        {
            float bottom = bounds.min.y;
            float height = bounds.size.y;
            for (int i = 0; i < positions.Length; i++)
            {
                var p = positions[i];
                // Keep the lower trunk upright and ease into the lean through the upper branches.
                float t = Mathf.Clamp01((p.y - bottom - .32f * height) / (.46f * height));
                positions[i] = p + reach * (t * t * (3f - 2f * t));
                var n = normals[i];
                n.y -= Vector3.Dot(reach, n) * (6f * t * (1f - t) / (.46f * height));
                normals[i] = n.normalized;
            }
        }

        static Mesh CreateLeafMesh()
        {
            // A small folded broadleaf silhouette, shared by every emitter.
            var mesh = new Mesh
            {
                name = "Falling broadleaf",
                vertices = new[]
                {
                    new Vector3(0, .07f, 0),
                    new Vector3(-.32f, 0, -.42f), new Vector3(-.5f, 0, .07f), new Vector3(-.23f, 0, .34f),
                    new Vector3(0, 0, .57f),
                    new Vector3(.29f, 0, .29f), new Vector3(.46f, 0, -.03f), new Vector3(.27f, 0, -.38f),
                    new Vector3(0, 0, -.6f)
                },
                triangles = new[] { 0, 1, 2, 0, 2, 3, 0, 3, 4, 0, 4, 5, 0, 5, 6, 0, 6, 7, 0, 7, 8, 0, 8, 1 }
            };
            mesh.uv = mesh.vertices.Select(v => new Vector2(v.x + .5f, v.z + .5f)).ToArray();
            mesh.RecalculateNormals();
            mesh.RecalculateTangents();
            return mesh;
        }

        static void AddLeaves(Street street, Transform parent, Mesh leaf, Material material)
        {
            // Group nearby crowns into small roadside volumes with gaps at junctions.
            foreach (var cluster in street.ArchedTrees.GroupBy(p =>
                (side: Mathf.Sign(Vector3.Dot(p - street.Start, street.Side)),
                 section: Mathf.FloorToInt(Vector3.Dot(p - street.Start, street.Along) / 24f))))
            {
                float first = cluster.Min(p => Vector3.Dot(p - street.Start, street.Along));
                float last = cluster.Max(p => Vector3.Dot(p - street.Start, street.Along));
                var leaves = new GameObject("Drifting avenue leaves");
                leaves.SetActive(false);
                leaves.transform.SetParent(parent, false);
                leaves.transform.SetPositionAndRotation(
                    street.Start + street.Along * ((first + last) / 2f)
                        + street.Side * (cluster.Key.side * street.HalfWidth * .8f)
                        + Vector3.up * (cluster.Average(p => p.y) + 5.4f),
                    Quaternion.LookRotation(street.Along));

                var particles = leaves.AddComponent<ParticleSystem>();
                var main = particles.main;
                main.loop = true;
                main.playOnAwake = true;
                main.cullingMode = ParticleSystemCullingMode.Pause;
                main.startSpeed = 0f;
                main.startLifetime = new ParticleSystem.MinMaxCurve(4.85f, 5.15f);
                main.startSize = new ParticleSystem.MinMaxCurve(.14f, .24f);
                main.startRotation3D = true;
                main.startRotationX = new ParticleSystem.MinMaxCurve(0f, 2f * Mathf.PI);
                main.startRotationY = main.startRotationX;
                main.startRotationZ = main.startRotationX;
                main.maxParticles = 16;

                var shape = particles.shape;
                shape.shapeType = ParticleSystemShapeType.Box;
                shape.scale = new Vector3(3.3f, .15f, Mathf.Max(7f, last - first + 5f));

                var emission = particles.emission;
                emission.rateOverTime = Mathf.Min(2.4f, .8f + .4f * cluster.Count());

                var velocity = particles.velocityOverLifetime;
                velocity.enabled = true;
                velocity.space = ParticleSystemSimulationSpace.Local;
                // Local +X points opposite street.Side. Drift from the sidewalk toward the lane.
                velocity.x = cluster.Key.side * .6f;
                velocity.y = -1.04f;
                velocity.z = .35f;

                var noise = particles.noise;
                noise.enabled = true;
                noise.quality = ParticleSystemNoiseQuality.Low;
                noise.strength = .28f;
                noise.frequency = .6f;

                var spin = particles.rotationOverLifetime;
                spin.enabled = true;
                spin.separateAxes = true;
                spin.x = new ParticleSystem.MinMaxCurve(-2.1f, 1.5f);
                spin.y = new ParticleSystem.MinMaxCurve(-1.6f, 1.6f);
                spin.z = new ParticleSystem.MinMaxCurve(-1.4f, 2f);

                var size = particles.sizeOverLifetime;
                size.enabled = true;
                size.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(
                    new Keyframe(0f, .6f), new Keyframe(.12f, 1f), new Keyframe(.83f, 1f), new Keyframe(1f, 0f)));

                var renderer = leaves.GetComponent<ParticleSystemRenderer>();
                renderer.renderMode = ParticleSystemRenderMode.Mesh;
                renderer.mesh = leaf;
                renderer.enableGPUInstancing = false;
                renderer.SetActiveVertexStreams(new List<ParticleSystemVertexStream>
                {
                    ParticleSystemVertexStream.Position, ParticleSystemVertexStream.Normal,
                    ParticleSystemVertexStream.Tangent, ParticleSystemVertexStream.Color, ParticleSystemVertexStream.UV
                });
                renderer.sharedMaterial = material;
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                leaves.SetActive(true);
            }
        }
    }
}
