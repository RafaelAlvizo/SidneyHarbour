using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace SidneyHarbor.EditorTools
{
    /// <summary>Retires the old angular sidewalk only beneath the replacement circular street surface.</summary>
    public static class SidneyRoundaboutPolish
    {
        const string Folder = "Assets/Sidney/Town/Generated/ScenePolish";
        const float Radius = 12.8f, UnderlayY = -0.04f;
        const int Sides = 96;

        struct Vertex
        {
            public Vector3 p, n;
            public Vector4 tangent;
            public Vector2 uv;
            public Color color;
            public static Vertex Lerp(Vertex a, Vertex b, float t) => new Vertex {
                p = Vector3.Lerp(a.p, b.p, t), n = Vector3.Lerp(a.n, b.n, t).normalized,
                tangent = Vector4.Lerp(a.tangent, b.tangent, t), uv = Vector2.Lerp(a.uv, b.uv, t), color = Color.Lerp(a.color, b.color, t)
            };
        }

        [MenuItem("Sidney Harbor/Repair roundabout surface overlap")]
        public static void Refresh()
        {
            var scene = EditorSceneManager.OpenScene("Assets/Sidney/Scenes/Sidney.unity", OpenSceneMode.Single);
            Apply(GameObject.Find("Sidney (town)").transform);
            var navigation = UnityEngine.Object.FindAnyObjectByType<Game.SidNavMesh>();
            if (navigation) navigation.data = SidneyGameBuilder.BakeNavMesh();
            EditorSceneManager.MarkSceneDirty(scene); EditorSceneManager.SaveScene(scene); AssetDatabase.SaveAssets();
            if (Application.isBatchMode) EditorApplication.Exit(0);
        }

        public static void Apply(Transform town)
        {
            Directory.CreateDirectory(Folder);
            int repaired = 0, pieces = 0;
            foreach (var mf in town.GetComponentsInChildren<MeshFilter>(true).Where(m => m.name.StartsWith("Ground_")))
            {
                var src = mf.sharedMesh; var renderer = mf.GetComponent<MeshRenderer>();
                if (!src || !src.isReadable || !renderer || src.name.EndsWith("_roundabout_clear")
                    || AssetDatabase.GetAssetPath(src).EndsWith("_RoundaboutClear.asset")) continue;
                var bounds = renderer.bounds;
                if (bounds.min.x > SidneySurface.RbCenter.x + Radius || bounds.max.x < SidneySurface.RbCenter.x - Radius || bounds.min.z > Radius || bounds.max.z < -Radius) continue;
                var positions = src.vertices; var normals = src.normals; var uv = src.uv; var colors = src.colors; var tangents = src.tangents;
                var world = mf.transform.localToWorldMatrix; var inverse = world.inverse;
                var output = new List<Vertex>(); var submeshes = new List<int[]>(); int modified = 0;
                Vertex V(int i) => new Vertex { p = world.MultiplyPoint3x4(positions[i]), n = normals.Length == positions.Length ? normals[i] : Vector3.up,
                    uv = uv.Length == positions.Length ? uv[i] : Vector2.zero, color = colors.Length == positions.Length ? colors[i] : Color.white,
                    tangent = tangents.Length == positions.Length ? tangents[i] : new Vector4(1, 0, 0, 1) };
                void Emit(List<Vertex> polygon, List<int> indices, bool lower)
                {
                    if (polygon.Count < 3) return;
                    if (lower)
                        for (int i = 0; i < polygon.Count; i++) { var v = polygon[i]; v.p.y = Mathf.Min(v.p.y, UnderlayY); polygon[i] = v; }
                    for (int i = 1; i + 1 < polygon.Count; i++)
                    {
                        if (Vector3.Cross(polygon[i].p - polygon[0].p, polygon[i + 1].p - polygon[0].p).sqrMagnitude < 0.000000001f) continue;
                        foreach (var v in new[] { polygon[0], polygon[i], polygon[i + 1] }) { indices.Add(output.Count); output.Add(v); }
                    }
                }
                for (int sm = 0; sm < src.subMeshCount; sm++)
                {
                    var indices = new List<int>(); var triangles = src.GetTriangles(sm);
                    for (int t = 0; t < triangles.Length; t += 3)
                    {
                        var polygon = new List<Vertex> { V(triangles[t]), V(triangles[t + 1]), V(triangles[t + 2]) };
                        float minX = polygon.Min(v => v.p.x), maxX = polygon.Max(v => v.p.x), minZ = polygon.Min(v => v.p.z), maxZ = polygon.Max(v => v.p.z);
                        // quality pass: the old ForestFloor mound in the island stands 0.55-0.59 m high, above the old
                        // 0.45 m limit, and poked a brown ring through the new island grass (IslandY 0.3)
                        bool candidate = polygon.Max(v => v.p.y) < 0.8f && polygon.Max(v => v.p.y) > UnderlayY && polygon.Min(v => v.p.y) > -0.5f
                            && minX < SidneySurface.RbCenter.x + Radius && maxX > SidneySurface.RbCenter.x - Radius && minZ < Radius && maxZ > -Radius;
                        if (!candidate) { Emit(polygon, indices, false); continue; }
                        var inside = polygon;
                        var outside = new List<List<Vertex>>();
                        for (int k = 0; k < Sides && inside.Count > 0; k++)
                        {
                            float angle = k * Mathf.PI * 2 / Sides;
                            var normal = new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle));
                            Split(inside, normal, out var keep, out var discard);
                            if (discard.Count >= 3) outside.Add(discard);
                            inside = keep;
                        }
                        if (inside.Count < 3) { Emit(polygon, indices, false); continue; }
                        foreach (var piece in outside) Emit(piece, indices, false);
                        Emit(inside, indices, true); modified++;
                    }
                    submeshes.Add(indices.ToArray());
                }
                if (modified == 0) continue;
                var mesh = new Mesh { name = src.name + "_roundabout_clear", indexFormat = IndexFormat.UInt32 };
                mesh.SetVertices(output.Select(v => inverse.MultiplyPoint3x4(v.p)).ToList()); mesh.SetNormals(output.Select(v => v.n).ToList());
                mesh.SetTangents(output.Select(v => v.tangent).ToList()); mesh.SetColors(output.Select(v => v.color).ToList()); mesh.SetUVs(0, output.Select(v => v.uv).ToList());
                mesh.subMeshCount = submeshes.Count;
                for (int sm = 0; sm < submeshes.Count; sm++) mesh.SetTriangles(submeshes[sm], sm);
                mesh.RecalculateBounds();
                string path = Folder + "/" + mf.name + "_RoundaboutClear.asset";
                var existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
                if (existing) { EditorUtility.CopySerialized(mesh, existing); UnityEngine.Object.DestroyImmediate(mesh); mesh = existing; }
                else AssetDatabase.CreateAsset(mesh, path);
                mf.sharedMesh = mesh;
                var collider = mf.GetComponent<MeshCollider>(); if (collider) collider.sharedMesh = mesh;
                EditorUtility.SetDirty(mesh); repaired++; pieces += modified;
            }
            RepairApproachSeam(town);
            Physics.SyncTransforms();
            Debug.Log("SIDNEY_ROUNDABOUT cleared " + pieces + " old raised ground triangles beneath the circular overlay in " + repaired + " meshes.");
        }

        internal static void RepairApproachSeam(Transform town)
        {
            // Three unclassified 25 cm cells remain between the western approach and radial sector 57.
            // Infill only that join, with a short capped curb bevel; existing walkable paving stays intact.
            const string name = "Surface_Roundabout_Approach_Seam";
            foreach (var old in town.GetComponentsInChildren<Transform>(true).Where(t => t.name == name).ToArray()) UnityEngine.Object.DestroyImmediate(old.gameObject);
            var bytes = File.ReadAllBytes("Assets/Sidney/Town/Generated/surface_plan.bytes");
            float x0 = BitConverter.ToSingle(bytes, 4), z0 = BitConverter.ToSingle(bytes, 8), cell = BitConverter.ToSingle(bytes, 12);
            int columns = BitConverter.ToInt32(bytes, 16);
            var vertices = new List<Vector3>(); var normals = new List<Vector3>(); var uv = new List<Vector2>();
            var road = new List<int>(); var kerb = new List<int>();
            void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 normal, List<int> indices)
            {
                int start = vertices.Count;
                foreach (var p in new[] { a, b, c, d }) { vertices.Add(p); normals.Add(normal); uv.Add(new Vector2(p.x * 0.25f, p.z * 0.25f)); }
                if (Vector3.Dot(Vector3.Cross(b - a, c - a), normal) >= 0) indices.AddRange(new[] { start, start + 1, start + 2, start, start + 2, start + 3 });
                else indices.AddRange(new[] { start, start + 2, start + 1, start, start + 3, start + 2 });
            }
            int filled = 0;
            for (int j = Mathf.FloorToInt((-8.5f - z0) / cell); j < Mathf.CeilToInt((-7.0f - z0) / cell); j++)
                for (int i = Mathf.FloorToInt((-37.0f - x0) / cell); i < Mathf.CeilToInt((-35.5f - x0) / cell); i++)
                {
                    // the narrowed plan (SidneySurface.Narrow), not the scanned one
                    if (SidneySurface.ClassAt(new Vector3(x0 + (i + .5f) * cell, 0, z0 + (j + .5f) * cell)) != SidneySurface.None) continue;
                    // flush with the road and exactly one cell: the 2.5 cm overhang 2 mm up overlapped the
                    // neighbouring road cells and flickered from a distance
                    float xa = x0 + i * cell, xb = xa + cell, za = z0 + j * cell, zb = za + cell;
                    float y = SidneySurface.RoadY;
                    Quad(new Vector3(xa, y, za), new Vector3(xa, y, zb), new Vector3(xb, y, zb), new Vector3(xb, y, za), Vector3.up, road);
                    filled++;
                }
            // Join the straight kerb to the end of the radial paving, covering its previously open side: only while the
            // approach's kerb still ends there (the narrower streets of Nov 2026 moved Beacon Avenue's kerb in, and paving now
            // fills that corner of the plan)
            var a0 = new Vector3(-36.5f, SidneySurface.KerbY, -8.0f);
            var under = SidneySurface.ClassAt(a0 + new Vector3(0.05f, 0, 0.1f));
            if (under == SidneySurface.Kerb || under == SidneySurface.None)
            {
                float angle = 58 * Mathf.PI * 2 / 96;
                var a1 = SidneySurface.RbCenter + new Vector3(Mathf.Cos(angle) * SidneySurface.RbOuter, SidneySurface.KerbY, Mathf.Sin(angle) * SidneySurface.RbOuter);
                var a2 = a1 + new Vector3(0.155f, 0, -0.205f);
                var a3 = new Vector3(-36.5f, SidneySurface.KerbY, -8.25f);
                Quad(a0, a1, a2, a3, Vector3.up, kerb);
                var lower0 = a0; lower0.y = SidneySurface.RoadY;
                var lower1 = a1; lower1.y = SidneySurface.RoadY;
                var facing = Vector3.Cross(a1 - a0, Vector3.up).normalized;
                Quad(a0, lower0, lower1, a1, facing, kerb);
            }
            var mesh = new Mesh { name = name };
            mesh.SetVertices(vertices); mesh.SetNormals(normals); mesh.SetUVs(0, uv); mesh.SetColors(Enumerable.Repeat(Color.white, vertices.Count).ToList());
            mesh.subMeshCount = 2; mesh.SetTriangles(road, 0); mesh.SetTriangles(kerb, 1); mesh.RecalculateTangents(); mesh.RecalculateBounds();
            string path = Folder + "/" + name + ".asset";
            var existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (existing) { EditorUtility.CopySerialized(mesh, existing); UnityEngine.Object.DestroyImmediate(mesh); mesh = existing; }
            else AssetDatabase.CreateAsset(mesh, path);
            var go = new GameObject(name); go.transform.SetParent(town.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == "Street surface") ?? town, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = go.AddComponent<MeshRenderer>(); renderer.sharedMaterials = new[] { AssetDatabase.LoadAssetAtPath<Material>("Assets/Sidney/Materials/M_StreetRoad.mat"), AssetDatabase.LoadAssetAtPath<Material>("Assets/Sidney/Materials/M_StreetKerb.mat") };
            renderer.shadowCastingMode = ShadowCastingMode.Off; renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
            go.AddComponent<MeshCollider>().sharedMesh = mesh;
            EditorUtility.SetDirty(mesh);
            Debug.Log("SIDNEY_ROUNDABOUT filled " + filled + " unclassified approach cells and capped the local curb join.");
        }

        static void Split(List<Vertex> input, Vector3 normal, out List<Vertex> inside, out List<Vertex> outside)
        {
            inside = new List<Vertex>(); outside = new List<Vertex>();
            for (int i = 0; i < input.Count; i++)
            {
                var a = input[i]; var b = input[(i + 1) % input.Count];
                float da = Vector3.Dot(a.p - SidneySurface.RbCenter, normal) - Radius;
                float db = Vector3.Dot(b.p - SidneySurface.RbCenter, normal) - Radius;
                bool aIn = da <= 0, bIn = db <= 0;
                (aIn ? inside : outside).Add(a);
                if (aIn == bIn) continue;
                var point = Vertex.Lerp(a, b, da / (da - db)); inside.Add(point); outside.Add(point);
            }
        }
    }
}
