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
    /// <summary>Takes three things out of The Stitchery that stood between the fixed camera and the shop (SidStitcheryView):
    /// the two maroon banners hung under the front beam (a spool, a pair of scissors) and the two little shelves of
    /// thread spools over the right-hand window platform, which floated in the air once the front wall was opened.
    /// They are part of the room's merged meshes ("Stitchery decor", "Stitchery woodwork", "Stitchery merchandise"),
    /// so their triangles are removed from those mesh assets where they are saved: the scene is only read, never saved,
    /// and everything else in those meshes stays exactly as it was.  SidneyStitcheryRoom no longer builds them, so a
    /// town build agrees.  Running it again finds nothing left to remove.</summary>
    public static class SidneyStitcheryClearView
    {
        const string Scene = "Assets/Sidney/Scenes/Sidney.unity";

        [MenuItem("Sidney Harbor/The Stitchery/Remove the banners and the floating thread shelves")]
        public static void Apply()
        {
            var log = new List<string>();
            bool ok = false;
            try
            {
                if (EditorSceneManager.GetActiveScene().path != Scene) EditorSceneManager.OpenScene(Scene, OpenSceneMode.Single);
                var store = UnityEngine.Object.FindObjectsByType<SidStore>(FindObjectsInactive.Include, FindObjectsSortMode.None).FirstOrDefault(s => s.id == SidStitchery.StoreId && s.room);
                if (!store) throw new Exception("no \"" + SidStitchery.StoreId + "\" store with a room in " + Scene);
                var room = store.room.transform;
                // the room's half depth, from its front wall's collision box (room space is the room's own: +z at the door)
                float hd = 0;
                foreach (Transform t in room)
                {
                    var b = t.GetComponent<BoxCollider>(); if (!b || t.GetComponent<Renderer>() || t.name != "Wall") continue;
                    var at = room.InverseTransformPoint(t.position);
                    if (b.size.x > b.size.z && at.z > 0) hd = Mathf.Max(hd, at.z - b.size.z / 2);
                }
                if (hd < 1) throw new Exception("the room's front wall was not found");
                // room space (SidneyStitcheryRoom draws in plan space: x = -u, z = -hd + db)
                // the banners: 0.9 m wide at x = +/-3.6, 1.6 m in from the front wall, from 2.7 m up to their rods and hangers
                var banners = new[]
                {
                    new Bounds(new Vector3(3.6f, 3.6f, hd - 1.5f), new Vector3(1.2f, 2.0f, 0.9f)),
                    new Bounds(new Vector3(-3.6f, 3.6f, hd - 1.5f), new Vector3(1.2f, 2.0f, 0.9f)),
                };
                // the thread shelves: two boards 1.7 m long at 1.5 m and 1.95 m up, 0.2 m to 0.6 m in from the front wall,
                // with eleven spools standing on each
                var shelves = new[] { new Bounds(new Vector3(-3.25f, 1.8f, hd - 0.4f), new Vector3(1.9f, 0.7f, 0.5f)) };
                int total = 0;
                total += Cut(room, "Stitchery decor", banners, "the two banners", log);
                total += Cut(room, "Stitchery woodwork", shelves, "the two thread shelves", log);
                total += Cut(room, "Stitchery merchandise", shelves, "the spools on them", log);
                AssetDatabase.SaveAssets();
                log.Add(total > 0 ? "removed " + total + " triangles in all" : "nothing left to remove (already clear)");
                log.Add("OK");
                ok = true;
            }
            catch (Exception e) { log.Add("EXCEPTION " + e); Debug.LogException(e); }
            Directory.CreateDirectory("Reports/Sidney/Stitchery");
            File.WriteAllLines("Reports/Sidney/Stitchery/clear-view.txt", log);
            foreach (var line in log) Debug.Log("SIDNEY_STITCHERY_CLEAR " + line);
            if (Application.isBatchMode) EditorApplication.Exit(ok ? 0 : 1);
        }

        /// <summary>Remove from one of the room's meshes every triangle that lies wholly inside one of the boxes.</summary>
        static int Cut(Transform room, string child, Bounds[] boxes, string what, List<string> log)
        {
            var go = room.Find(child); var mf = go ? go.GetComponent<MeshFilter>() : null;
            var mesh = mf ? mf.sharedMesh : null;
            if (!mesh) throw new Exception("the room has no \"" + child + "\" mesh");
            string path = AssetDatabase.GetAssetPath(mesh);
            if (string.IsNullOrEmpty(path)) throw new Exception("\"" + child + "\" is not a saved mesh");
            var toRoom = room.worldToLocalMatrix * mf.transform.localToWorldMatrix;
            var p = mesh.vertices.Select(v => toRoom.MultiplyPoint3x4(v)).ToArray();
            if (p.Length == 0) throw new Exception("\"" + child + "\" could not be read");
            bool Inside(Vector3 v) { foreach (var b in boxes) if (b.Contains(v)) return true; return false; }
            int cut = 0, kept = 0;
            for (int s = 0; s < mesh.subMeshCount; s++)
            {
                var tris = mesh.GetTriangles(s); var keep = new List<int>(tris.Length);
                for (int i = 0; i < tris.Length; i += 3)
                {
                    if (Inside(p[tris[i]]) && Inside(p[tris[i + 1]]) && Inside(p[tris[i + 2]])) { cut++; continue; }
                    keep.Add(tris[i]); keep.Add(tris[i + 1]); keep.Add(tris[i + 2]); kept++;
                }
                if (keep.Count != tris.Length) mesh.SetTriangles(keep, s, false);
            }
            if (cut > 0) { mesh.RecalculateBounds(); EditorUtility.SetDirty(mesh); }
            log.Add(child + " (" + path + "): " + what + ", " + cut + " triangles removed, " + kept + " kept");
            return cut;
        }
    }
}
