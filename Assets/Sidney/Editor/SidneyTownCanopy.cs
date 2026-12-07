using System.Collections.Generic;
using System.Linq;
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
    [BuildCallbackVersion(2)]
    public sealed class SidneyTownCanopy : IProcessSceneWithReport
    {
        const string ScenePath = "Assets/Sidney/Scenes/Sidney.unity";
        const string PropsPath = "Assets/Sidney/Props/";

        const string PlantingRoot = "SH-23 Avenue Planting";
        const float CornerClearance = 12f;
        const float TreeSpacing = 6.5f;

        public int callbackOrder => -200;

        public void OnProcessScene(Scene scene, BuildReport report)
        {
            if (scene.path != ScenePath || (report != null && !BuildPipeline.isBuildingPlayer)) return;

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
                    if (a != b && !SidTraffic.IsBeacon(a, b))
                        streets.Add(new Street(a, b));
            }

            foreach (var tree in trees)
            {
                var street = tree.name == "street_tree"
                    ? streets.FirstOrDefault(edge => edge.Arch && edge.TowardRoad(tree.position, out _))
                    : null;
                if (DressTree(tree, models, arches, street) && tree.gameObject.activeInHierarchy)
                    street.ArchedTrees.Add(tree.position);
            }

            int added = 0;
            if (SidneySurface.Load())
            {
                var housing = roots.Select(root => root.GetComponentInChildren<SidHousing>(true)).FirstOrDefault(h => h);
                var occupied = transforms.Where(t => t.name.Contains("_tree") || t.name.StartsWith("tree_"))
                    .Select(t => t.position).ToList();
                Physics.SyncTransforms();
                foreach (var street in streets)
                    added += FillStreet(street, planting.transform, housing, occupied, models, arches);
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

            Debug.Log($"SH-23 canopy: {added} infill trees and {streets.Sum(street => street.ArchedTrees.Count)} avenue trees with roadward crowns.");
        }

        sealed class Street
        {
            public readonly Vector3 Start, Along, Side;
            public readonly float Length, HalfWidth;
            public readonly bool Arch;
            public readonly string Species;
            public readonly List<Vector3> ArchedTrees = new List<Vector3>();

            public Street(string a, string b)
            {
                Start = SidCozyData.Nodes[a];
                var end = SidCozyData.Nodes[b];
                Length = Vector3.Distance(Start, end);
                Along = (end - Start).normalized;
                Side = Vector3.Cross(Along, Vector3.up);
                HalfWidth = SidTraffic.HalfWidth(a, b);
                // Mount Baker and Oakville use repeated broadleaf rows, with open junctions.
                Arch = Mathf.Approximately(Start.z, end.z) && Mathf.Abs(Start.z) == 160f;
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
            var meshes = tree.GetComponentsInChildren<MeshFilter>(true);
            if (meshes.Length != 1 || !meshes[0].sharedMesh ||
                !meshes[0].TryGetComponent<MeshRenderer>(out var renderer)) return false;

            // Keep the baked trunk obstacle in place while changing the canopy above it.
            var colliders = tree.GetComponentsInChildren<Collider>(true);
            var trunk = tree.GetComponent<CapsuleCollider>();
            if (colliders.Length != (trunk ? 1 : 0) || (trunk && trunk.direction != 1)) return false;

            Vector3 position = tree.position;
            var rng = new System.Random(Mathf.RoundToInt(position.x * 100) * 397 ^ Mathf.RoundToInt(position.z * 100));
            float height = Mathf.Lerp(1.18f, 1.36f, (float)rng.NextDouble());
            if (street != null || (tree.name != "park_tree" && position.x < -30f && Mathf.Abs(position.z) > 16f))
            {
                // Give adjacent residential blocks a repeated oak or maple canopy with occasional accents.
                int block = Mathf.FloorToInt(position.x / 75f) + Mathf.FloorToInt(position.z / 75f);
                int choice = rng.Next(10);
                string species = street?.Species ?? (choice < 6 ? (block % 2 == 0 ? "oak" : "maple")
                    : choice < 8 ? "cherry" : choice == 8 ? "arbutus" : "fir");
                int variants = species == "oak" || species == "arbutus" ? 2 : 3;
                var model = Model(species, rng.Next(variants), models);

                if (model && model.sharedMesh && model.TryGetComponent<MeshRenderer>(out var source) &&
                    model.sharedMesh.bounds.size.y > 0f)
                {
                    // Measure the gain against the original tree, including when the replacement is a fir.
                    height *= meshes[0].sharedMesh.bounds.size.y / model.sharedMesh.bounds.size.y;
                    meshes[0].sharedMesh = model.sharedMesh;
                    renderer.sharedMaterials = source.sharedMaterials;
                }
            }

            var scale = tree.localScale;
            scale.y *= height;
            tree.localScale = scale;
            if (trunk)
            {
                var center = trunk.center;
                center.y /= height;
                trunk.center = center;
                trunk.height /= height;
            }
            bool arched = street != null && street.TowardRoad(position, out var roadward)
                && ArchMesh(meshes[0], roadward, arches);
            if (tree.TryGetComponent<LODGroup>(out var lod)) lod.RecalculateBounds();
            return arched;
        }

        static int FillStreet(Street street, Transform parent, SidHousing housing, List<Vector3> occupied,
            Dictionary<string, MeshFilter> models, Dictionary<(Mesh, int), Mesh> arches)
        {
            if (!housing) return 0;

            // Use both frontages, with a stagger so opposing trunks do not read as a grid.
            int added = 0;
            for (int side = -1; side <= 1; side += 2)
            {
                for (float along = CornerClearance + (side == 1 ? 5f : 0f); along <= street.Length - CornerClearance; along += 10f)
                {
                    Vector3 edge = street.Start + street.Along * along;
                    for (float setback = 3.6f; setback <= 5.2f; setback += .4f)
                    {
                        Vector3 p = edge + street.Side * (side * (street.HalfWidth + setback));
                        if (occupied.Any(t => (new Vector2(t.x - p.x, t.z - p.z)).sqrMagnitude < TreeSpacing * TreeSpacing)
                            || housing.plots.Any(plot => plot.Contains(p, .85f))
                            || !TryPlantingGround(parent.gameObject.scene, ref p)) continue;

                        if (AddTree(street, parent, p, models, arches))
                        {
                            occupied.Add(p);
                            added++;
                        }
                        break;
                    }
                }
            }
            return added;
        }

        const int PlantingMask = ~((1 << 2) | (1 << 4) | (1 << 8));

        static bool TryPlantingGround(Scene scene, ref Vector3 p)
        {
            // Check continuous lawn around the trunk at the mapped surface's resolution.
            for (int x = -4; x <= 4; x++)
                for (int z = -4; z <= 4; z++)
                {
                    var surface = SidneySurface.ClassAt(p + new Vector3(x * .25f, 0, z * .25f));
                    if (surface != SidneySurface.None && surface != SidneySurface.Verge) return false;
                }

            var physics = scene.GetPhysicsScene();
            if (!GrassAt(physics, scene, p, out float height)) return false;
            foreach (var direction in new[] { Vector3.right, Vector3.left, Vector3.forward, Vector3.back })
                if (!GrassAt(physics, scene, p + direction * .85f, out float edge) || Mathf.Abs(edge - height) > .15f)
                    return false;

            p.y = height;
            // Clear fences, street furniture and buildings above the planting position.
            var hits = new Collider[16];
            int count = physics.OverlapBox(p + Vector3.up * 2.65f, new Vector3(.9f, 2.5f, .9f), hits,
                Quaternion.identity, PlantingMask, QueryTriggerInteraction.Ignore);
            if (count == hits.Length) return false;
            for (int i = 0; i < count; i++)
                if (hits[i].gameObject.scene == scene && !SidneyScenePolish.IsGround(hits[i])) return false;
            return true;
        }

        static bool GrassAt(PhysicsScene physics, Scene scene, Vector3 p, out float height)
        {
            height = 0f;
            if (!physics.Raycast(p + Vector3.up * .9f, Vector3.down, out var hit, 1.4f,
                    PlantingMask, QueryTriggerInteraction.Ignore)
                || hit.collider.gameObject.scene != scene || hit.normal.y < .9f
                || !SidneyScenePolish.IsGround(hit.collider) || !SidneyLandscaping.Grass(hit)) return false;
            height = hit.point.y;
            return true;
        }

        static bool AddTree(Street street, Transform parent, Vector3 p, Dictionary<string, MeshFilter> models,
            Dictionary<(Mesh, int), Mesh> arches)
        {
            int seed = Mathf.RoundToInt(p.x * 100) * 397 ^ Mathf.RoundToInt(p.z * 100);
            var rng = new System.Random(seed);
            bool arch = street.Arch && street.TowardRoad(p, out _);
            bool oakBlock = (Mathf.FloorToInt(p.x / 75f) + Mathf.FloorToInt(p.z / 75f)) % 2 == 0;
            string species = arch ? street.Species : rng.Next(5) == 0 ? "arbutus" : oakBlock ? "oak" : "maple";
            var model = Model(species, rng.Next(species == "maple" ? 3 : 2), models);
            if (!model || !model.sharedMesh || !model.TryGetComponent<MeshRenderer>(out var source)) return false;

            var tree = new GameObject("street_tree (infill)");
            tree.transform.SetParent(parent, false);
            tree.transform.position = p;
            tree.transform.rotation = Quaternion.Euler(0, rng.Next(16) * 22.5f, 0);
            var visual = new GameObject(species);
            visual.transform.SetParent(tree.transform, false);
            float size = Mathf.Lerp(.85f, 1.05f, (float)rng.NextDouble());
            visual.transform.localScale = new Vector3(size, size * 1.26f, size);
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
