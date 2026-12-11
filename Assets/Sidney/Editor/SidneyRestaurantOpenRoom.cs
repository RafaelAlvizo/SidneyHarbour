using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using SidneyHarbor.Game;

namespace SidneyHarbor.EditorTools
{
    /// <summary>The Harbour Lights' room for its fixed view (SidRestaurantView): the room's own shell (the "Restaurant
    /// shell" mesh SidneyRestaurant built for it in the town scene) without its ceiling (the slab and the coffered beams)
    /// and without its front wall (the wall round the door and the two windows, the mouldings on it), so a camera in
    /// front of the room and above it looks straight in.  The floor, the side walls with their pilasters and the back
    /// wall keep everything, the faces of the side walls' front ends included.  Nothing is redrawn: the copy has the
    /// shell's own vertices and colours, only fewer triangles, and is saved as Resources/HarbourLights/room_open.asset.
    /// The scene is only read, never saved (the game shows the copy instead of the shell while the view is on).  Run
    /// again whenever the town build remakes the restaurant.</summary>
    public static class SidneyRestaurantOpenRoom
    {
        const string Scene = "Assets/Sidney/Scenes/Sidney.unity";
        const string ShellName = "Restaurant shell";
        const string Target = "Assets/Sidney/Resources/" + SidRestaurantView.OpenRoom + ".asset";
        /// <summary>How far down from the ceiling its beams reach, how far in from the front wall its mouldings reach, and
        /// how thick the mouldings and pilasters on the walls that stay are.</summary>
        const float CeilingDepth = 0.3f, FrontDepth = 0.2f, WallBand = 0.14f;

        [MenuItem("Sidney Harbor/The Harbour Lights/Build the open room (fixed view)")]
        public static void Build()
        {
            var log = new List<string>();
            bool ok = false;
            try
            {
                if (EditorSceneManager.GetActiveScene().path != Scene) EditorSceneManager.OpenScene(Scene, OpenSceneMode.Single);
                var store = UnityEngine.Object.FindObjectsByType<SidStore>(FindObjectsInactive.Include, FindObjectsSortMode.None).FirstOrDefault(s => s.id == SidRestaurant.StoreId && s.room);
                if (!store) throw new Exception("no \"" + SidRestaurant.StoreId + "\" store with a room in " + Scene);
                var room = store.room.transform;
                var shell = room.Find(ShellName); var mf = shell ? shell.GetComponent<MeshFilter>() : null;
                if (!mf || !mf.sharedMesh) throw new Exception(store.label + ": the room has no \"" + ShellName + "\" mesh");
                var src = mf.sharedMesh;
                // the room's size, from its collision boxes (as the view reads it); room space is the shell's own
                float hw = 0, hd = 0, h = 0;
                foreach (Transform t in room)
                {
                    var b = t.GetComponent<BoxCollider>(); if (!b || t.GetComponent<Renderer>()) continue;
                    var at = shell.InverseTransformPoint(t.position);
                    if (t.name == "Ceiling") h = at.y - b.size.y / 2;
                    else if (t.name == "Wall" && b.size.x < b.size.z) hw = Mathf.Max(hw, Mathf.Abs(at.x) - b.size.x / 2);
                    else if (t.name == "Wall" && at.z > 0) hd = Mathf.Max(hd, at.z - b.size.z / 2);
                }
                if (hw < 1 || hd < 1 || h < 1) throw new Exception("the room's collision boxes do not give its size (" + hw + " x " + hd + " x " + h + ")");
                var p = src.vertices; var normals = src.normals;
                if (p.Length == 0) throw new Exception("the shell's mesh could not be read");
                var n = normals.Length == p.Length ? normals : null;
                var bounds = new Bounds(p[0], Vector3.zero); foreach (var v in p) bounds.Encapsulate(v);
                log.Add(store.label + ": room " + (hw * 2).ToString("F1") + " x " + (hd * 2).ToString("F1") + " x " + h.ToString("F1") + " m; shell " + AssetDatabase.GetAssetPath(src) + ", " + p.Length
                    + " vertices, bounds " + bounds.min.ToString("F2") + " .. " + bounds.max.ToString("F2"));
                if (Mathf.Abs(bounds.max.x - hw) > 0.3f || Mathf.Abs(bounds.max.z - hd) > 0.3f || Mathf.Abs(bounds.max.y - h) > 0.3f)
                    throw new Exception("the shell is not the size of the room");

                var open = UnityEngine.Object.Instantiate(src);
                open.name = "room_open";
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
                        bool sideBand = minX >= hw - WallBand || maxX <= -(hw - WallBand);
                        bool backBand = maxZ <= -hd + WallBand;
                        // the ceiling: everything up in its plane (the slab, the beams), but not the tops and crown
                        // mouldings of the walls that stay
                        if (minY > h - CeilingDepth && !sideBand && !backBand) { cutCeiling++; continue; }
                        // the front wall: everything in its plane, but not the floor under it and not the front ends of
                        // the side walls and of their mouldings (the faces that look at the camera)
                        if (minZ > hd - FrontDepth && maxY > 0.02f)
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
                if (cutCeiling < 8 || cutFront < 40 || kept < 100) throw new Exception("the cut does not look right");

                Directory.CreateDirectory(Path.GetDirectoryName(Target));
                AssetDatabase.Refresh();
                var existing = AssetDatabase.LoadAssetAtPath<Mesh>(Target);
                if (existing) { EditorUtility.CopySerialized(open, existing); existing.name = "room_open"; EditorUtility.SetDirty(existing); UnityEngine.Object.DestroyImmediate(open); }
                else AssetDatabase.CreateAsset(open, Target);
                AssetDatabase.SaveAssets();
                log.Add("saved " + Target);
                log.Add("OK");
                ok = true;
            }
            catch (Exception e) { log.Add("EXCEPTION " + e); Debug.LogException(e); }
            Directory.CreateDirectory("Reports/Sidney/HarbourLights");
            File.WriteAllLines("Reports/Sidney/HarbourLights/open-room.txt", log);
            foreach (var line in log) Debug.Log("SIDNEY_HARBOURLIGHTS_OPEN " + line);
            if (Application.isBatchMode) EditorApplication.Exit(ok ? 0 : 1);
        }
    }
}
