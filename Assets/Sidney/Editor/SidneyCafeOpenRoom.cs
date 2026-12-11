using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using SidneyHarbor.Game;

namespace SidneyHarbor.EditorTools
{
    /// <summary>The coffee shop's room for its fixed view (SidCoffeeShopView): the room's own model (cafe_room.fbx) without
    /// its ceiling (the plaster, the beams, the recessed lights) and without its front wall (the wall round the door and
    /// the windows, the door, the window casings and sills), so a camera in front of the room and above it looks straight
    /// in.  The side walls and the back wall keep everything: their plaster, panelling, mouldings and the faces of their
    /// front ends.  Nothing is redrawn: the copy has the model's own vertices, colours and materials, only fewer
    /// triangles, and is saved as Resources/CoffeeShop/cafe_room_open.asset.  The scene is not touched (the game shows
    /// the copy instead of the shell while the view is on).  Run again whenever make_cafe_furniture.py rebuilds the room.</summary>
    public static class SidneyCafeOpenRoom
    {
        const string Source = "Assets/Sidney/CoffeeShop/Models/cafe_room.fbx";
        const string Target = "Assets/Sidney/Resources/" + SidCoffeeShopView.OpenRoomMesh + ".asset";

        [MenuItem("Sidney Harbor/Coffee House/Build the open room (fixed view)")]
        public static void Build()
        {
            var log = new List<string>();
            bool ok = false;
            try
            {
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(Source);
                if (!prefab) throw new Exception("missing " + Source);
                var filters = prefab.GetComponentsInChildren<MeshFilter>(true).Where(f => f.sharedMesh).ToArray();
                if (filters.Length != 1) throw new Exception(Source + " has " + filters.Length + " meshes (one expected)");
                var mf = filters[0]; var src = mf.sharedMesh;
                // room space: the model stands on the room's own frame (SidneyCafe.CafeRoom)
                var toRoom = prefab.transform.worldToLocalMatrix * mf.transform.localToWorldMatrix;
                var verts = src.vertices; var normals = src.normals;
                if (verts.Length == 0) throw new Exception("the room's mesh could not be read");
                var p = verts.Select(v => toRoom.MultiplyPoint3x4(v)).ToArray();
                var n = normals.Length == verts.Length ? normals.Select(v => toRoom.MultiplyVector(v).normalized).ToArray() : null;
                float hw = SidCoffeeShopView.HalfWidth, hd = SidCoffeeShopView.HalfDepth, h = SidCoffeeShopView.Height;
                var b = new Bounds(p[0], Vector3.zero); foreach (var v in p) b.Encapsulate(v);
                log.Add("room mesh " + src.name + ": " + verts.Length + " vertices, bounds " + b.min.ToString("F2") + " .. " + b.max.ToString("F2"));
                if (Mathf.Abs(b.max.x - (hw + 0.14f)) > 0.1f || Mathf.Abs(b.max.z - (hd + 0.14f)) > 0.1f || Mathf.Abs(b.max.y - (h + 0.12f)) > 0.1f)
                    throw new Exception("the room is not the size the view expects (" + hw + " x " + hd + " x " + h + "): update SidCoffeeShopView");

                var open = UnityEngine.Object.Instantiate(src);
                open.name = "cafe_room_open";
                int cutCeiling = 0, cutFront = 0, kept = 0;
                for (int s = 0; s < src.subMeshCount; s++)
                {
                    var tris = src.GetTriangles(s); var keep = new List<int>(tris.Length);
                    for (int i = 0; i < tris.Length; i += 3)
                    {
                        Vector3 a = p[tris[i]], c = p[tris[i + 1]], d = p[tris[i + 2]];
                        float minX = Mathf.Min(a.x, c.x, d.x), maxX = Mathf.Max(a.x, c.x, d.x);
                        float minY = Mathf.Min(a.y, c.y, d.y), maxY = Mathf.Max(a.y, c.y, d.y), minZ = Mathf.Min(a.z, c.z, d.z), maxZ = Mathf.Max(a.z, c.z, d.z);
                        // what belongs to a side wall or to the back wall: all of it within that wall's own band
                        bool sideBand = minX >= hw - 0.10f || maxX <= -(hw - 0.10f);
                        bool backBand = maxZ <= -hd + 0.10f;
                        // the ceiling: everything up in its plane (the slab, the beams, the lights), but not the tops and
                        // crown mouldings of the walls that stay
                        if (minY > h - 0.23f && !sideBand && !backBand) { cutCeiling++; continue; }
                        // the front wall: everything in its plane, but not the floor under it (its boards run to the room's
                        // front edge) and not the front ends of the side walls and of their mouldings (the faces that look
                        // at the camera)
                        if (minZ > hd - 0.30f && maxY > 0.02f)
                        {
                            var face = n != null ? (n[tris[i]] + n[tris[i + 1]] + n[tris[i + 2]]).normalized : Vector3.Cross(c - a, d - a).normalized;
                            if (!(sideBand && face.z > 0.5f)) { cutFront++; continue; }
                        }
                        keep.Add(tris[i]); keep.Add(tris[i + 1]); keep.Add(tris[i + 2]); kept++;
                    }
                    open.SetTriangles(keep, s, false);
                }
                open.RecalculateBounds();
                log.Add("triangles: kept " + kept + ", ceiling " + cutCeiling + ", front wall " + cutFront + "; submeshes " + open.subMeshCount);
                if (cutCeiling < 20 || cutFront < 100 || kept < 1000) throw new Exception("the cut does not look right");

                Directory.CreateDirectory(Path.GetDirectoryName(Target));
                AssetDatabase.Refresh();
                var existing = AssetDatabase.LoadAssetAtPath<Mesh>(Target);
                if (existing) { EditorUtility.CopySerialized(open, existing); EditorUtility.SetDirty(existing); UnityEngine.Object.DestroyImmediate(open); }
                else AssetDatabase.CreateAsset(open, Target);
                AssetDatabase.SaveAssets();
                log.Add("saved " + Target);
                log.Add("OK");
                ok = true;
            }
            catch (Exception e) { log.Add("EXCEPTION " + e); Debug.LogException(e); }
            Directory.CreateDirectory("Reports/Sidney/CoffeeShop");
            File.WriteAllLines("Reports/Sidney/CoffeeShop/open-room.txt", log);
            foreach (var l in log) Debug.Log("SIDNEY_CAFE_OPEN " + l);
            if (Application.isBatchMode) EditorApplication.Exit(ok ? 0 : 1);
        }
    }
}
