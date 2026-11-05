using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace SidneyHarbor.EditorTools
{
    /// <summary>Repair confirmed inward-wound furniture surfaces without changing source FBXs,
    /// source materials or interactions. The fig's atlas UVs are rebased onto its recovered leaf mask.</summary>
    public static class SidneyStableFurnitureMeshes
    {
        const string Folder = "Assets/Sidney/Resources/StableFurniture";

        public static void Build()
        {
            Directory.CreateDirectory(Folder);
            SidneyIndoorLeafMask.Build();
            foreach (string id in new[] { "furn_plant_tall", "furn_plant_small" })
            {
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Sidney/Props/" + id + ".fbx");
                var filter = prefab ? prefab.GetComponentInChildren<MeshFilter>(true) : null;
                var renderer = filter ? filter.GetComponent<MeshRenderer>() : null;
                if (!filter || !renderer || !filter.sharedMesh) throw new InvalidOperationException("Plant model missing: " + id);
                var source = filter.sharedMesh;
                var materials = renderer.sharedMaterials;
                int ceramic = Array.FindIndex(materials, m => m && m.name == "M_Ceramic");
                int soil = Array.FindIndex(materials, m => m && m.name == "M_ForestFloor");
                if (ceramic < 0 || soil < 0 || ceramic >= source.subMeshCount || soil >= source.subMeshCount)
                    throw new InvalidOperationException("Plant material layout changed: " + id);

                var positions = source.vertices;
                var normals = source.normals;
                var tangents = source.tangents;
                if (normals.Length != positions.Length) throw new InvalidOperationException("Plant normals missing: " + id);
                var pot = source.GetTriangles(ceramic);
                var dirt = source.GetTriangles(soil);
                var potVertices = new HashSet<int>(pot);
                var soilVertices = new HashSet<int>(dirt);
                if (potVertices.Overlaps(soilVertices)) throw new InvalidOperationException("Plant pot shares ceramic and soil vertices: " + id);

                float rimY = potVertices.Max(i => positions[i].y);
                var openPot = new List<int>(pot.Length);
                int removedCap = 0;
                for (int i = 0; i < pot.Length; i += 3)
                {
                    int a = pot[i], b = pot[i + 1], c = pot[i + 2];
                    // The imported ceramic disk covers the soil, while its back-facing
                    // winding makes that disk disappear from above. Remove this hidden
                    // disk so the pot is genuinely open and its soil remains visible.
                    if (Mathf.Abs(positions[a].y - rimY) < 0.0001f &&
                        Mathf.Abs(positions[b].y - rimY) < 0.0001f &&
                        Mathf.Abs(positions[c].y - rimY) < 0.0001f) { removedCap++; continue; }
                    openPot.Add(a); openPot.Add(c); openPot.Add(b);
                }
                if (removedCap != 14) throw new InvalidOperationException("Plant rim geometry changed: " + id + " top triangles=" + removedCap);
                for (int i = 0; i < dirt.Length; i += 3) (dirt[i + 1], dirt[i + 2]) = (dirt[i + 2], dirt[i + 1]);

                var repaired = UnityEngine.Object.Instantiate(source);
                repaired.name = id + "_stable";
                repaired.SetTriangles(openPot, ceramic, false);
                repaired.SetTriangles(dirt, soil, false);
                foreach (int index in potVertices.Concat(soilVertices).Distinct())
                {
                    normals[index] = -normals[index];
                    if (tangents.Length == positions.Length) tangents[index].w = -tangents[index].w;
                }
                repaired.normals = normals;
                if (tangents.Length == positions.Length) repaired.tangents = tangents;
                if (id == "furn_plant_tall")
                {
                    int leaves = Array.FindIndex(materials, m => m && m.name == "M_Leaves");
                    if (leaves < 0 || leaves >= source.subMeshCount)
                        throw new InvalidOperationException("Fig leaf material slot changed");
                    var uv = source.uv;
                    foreach (int index in source.GetTriangles(leaves).Distinct())
                    {
                        if (uv[index].x < .5f || uv[index].x > .75f || uv[index].y < 0 || uv[index].y > .25f)
                            throw new InvalidOperationException("Fig leaf atlas coordinates changed");
                        uv[index] = new Vector2((uv[index].x - .5f) * 4, uv[index].y * 4);
                    }
                    repaired.uv = uv;
                }
                repaired.RecalculateBounds();
                Save(id, repaired);
                Debug.Log("Stable plant mesh " + id + ": reversed ceramic and soil winding, removed " + removedCap + " hidden cap triangles");
            }
            foreach (string id in new[] { "furn_floor_lamp", "furn_table_lamp", "beacon_light", "furn_birdbath", "furn_side_table" })
                BuildInvertedMesh(id);
            AssetDatabase.SaveAssets();
        }

        static void BuildInvertedMesh(string id)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Sidney/Props/" + id + ".fbx");
            var filter = prefab ? prefab.GetComponentInChildren<MeshFilter>(true) : null;
            var renderer = filter ? filter.GetComponent<MeshRenderer>() : null;
            var source = filter ? filter.sharedMesh : null;
            int expectedVertices = id == "furn_floor_lamp" ? 234 : id == "furn_table_lamp" ? 172 :
                id == "beacon_light" ? 168 : id == "furn_birdbath" ? 264 : 262;
            if (!source || source.vertexCount != expectedVertices)
                throw new InvalidOperationException("Inverted prop mesh layout changed: " + id);
            int water = id == "furn_birdbath" && renderer
                ? Array.FindIndex(renderer.sharedMaterials, m => m && m.name == "M_WaterStill") : -1;
            if (id == "furn_birdbath" && (water < 0 || water >= source.subMeshCount))
                throw new InvalidOperationException("Birdbath water material slot changed");
            int stone = id == "furn_birdbath" && renderer
                ? Array.FindIndex(renderer.sharedMaterials, m => m && m.name == "M_Stone") : -1;
            if (id == "furn_birdbath" && (stone < 0 || stone >= source.subMeshCount))
                throw new InvalidOperationException("Birdbath stone material slot changed");
            var repaired = UnityEngine.Object.Instantiate(source);
            repaired.name = id + "_stable";
            var normals = source.normals;
            var tangents = source.tangents;
            if (normals.Length != source.vertexCount) throw new InvalidOperationException("Prop normals missing: " + id);
            var vertices = new HashSet<int>();
            var positions = source.vertices;
            for (int sub = 0; sub < source.subMeshCount; sub++)
            {
                var triangles = source.GetTriangles(sub);
                var corrected = new List<int>(triangles.Length);
                for (int i = 0; i < triangles.Length; i += 3)
                {
                    int a = triangles[i], b = triangles[i + 1], c = triangles[i + 2];
                    corrected.Add(a); corrected.Add(c); corrected.Add(b);
                }
                foreach (int index in corrected) vertices.Add(index);
                repaired.SetTriangles(corrected, sub, false);
            }
            float waterLift = 0;
            if (stone >= 0)
            {
                var stoneIndices = source.GetTriangles(stone);
                var waterIndices = source.GetTriangles(water);
                if (new HashSet<int>(stoneIndices).Overlaps(waterIndices))
                    throw new InvalidOperationException("Birdbath stone and water share vertices");
                float stoneTop = stoneIndices.Max(i => positions[i].y);
                float waterTop = waterIndices.Max(i => positions[i].y);
                waterLift = stoneTop - waterTop + .002f;
                if (waterLift < .001f || waterLift > .03f)
                    throw new InvalidOperationException("Birdbath water clearance changed: " + waterLift);
                foreach (int index in waterIndices.Distinct()) positions[index].y += waterLift;
                repaired.vertices = positions;
            }
            foreach (int index in vertices)
            {
                normals[index] = -normals[index];
                if (tangents.Length == source.vertexCount) tangents[index].w = -tangents[index].w;
            }
            repaired.normals = normals;
            if (tangents.Length == source.vertexCount) repaired.tangents = tangents;
            repaired.RecalculateBounds();
            Save(id, repaired);
            Debug.Log("Stable prop mesh " + id + ": reversed inward-facing triangles across " +
                source.subMeshCount + " material slots, birdbath water clearance " + waterLift.ToString("F4") + "m");
        }

        static void Save(string id, Mesh repaired)
        {
            string path = Folder + "/" + id + "_stable.asset";
            var existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (existing)
            {
                EditorUtility.CopySerialized(repaired, existing);
                EditorUtility.SetDirty(existing);
                UnityEngine.Object.DestroyImmediate(repaired);
            }
            else AssetDatabase.CreateAsset(repaired, path);
        }
    }
}
