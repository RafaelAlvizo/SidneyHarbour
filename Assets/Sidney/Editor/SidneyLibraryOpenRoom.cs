using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using SidneyHarbor.Game;

namespace SidneyHarbor.EditorTools
{
    /// <summary>The Sidney Library's room for its fixed view (SidLibraryView): the room's own meshes (the shell, the
    /// window frames, the pictures on the walls: Town/Generated/Library) without the ceiling (the slab, the beams under
    /// it, the flush lights) and without the front wall (the wall, the door, the two street windows and anything that
    /// hangs on it), so a camera in front of the room and above it looks straight in.  The side walls and the back
    /// wall keep everything: their plaster, panelling, rails, windows and the faces of their front ends; the columns keep
    /// their capitals.  Nothing is redrawn: each copy has the mesh's own vertices and colours, only fewer triangles, and
    /// is saved in Resources/Library.  The scene is not touched (the game shows the copies instead of the meshes while
    /// the view is on).  Run again whenever the library's room is rebuilt.</summary>
    public static class SidneyLibraryOpenRoom
    {
        const string SourceDir = "Assets/Sidney/Town/Generated/Library";
        const string Report = "Reports/Sidney/Library/open-room.txt";
        static string Target(string part) => "Assets/Sidney/Resources/" + SidLibraryView.OpenMesh(part) + ".asset";

        [MenuItem("Sidney Harbor/Library/Build the open room (fixed view)")]
        public static void Build()
        {
            var log = new List<string>();
            bool ok = false;
            try
            {
                float hw = SidLibraryView.HalfWidth, hd = SidLibraryView.HalfDepth, h = SidLibraryView.Height;
                var meshes = AssetDatabase.FindAssets("t:Mesh", new[] { SourceDir }).Select(AssetDatabase.GUIDToAssetPath).ToArray();
                for (int k = 0; k < SidLibraryView.OpenParts.Length; k++)
                {
                    string part = SidLibraryView.OpenParts[k];
                    // (the room's meshes are saved as <number>_<name without spaces>.asset: SidneyPolish.Emit)
                    string tail = "_" + part.Replace(" ", "") + ".asset";
                    var found = meshes.Where(m => m.EndsWith(tail, StringComparison.Ordinal)).ToArray();
                    if (found.Length != 1) throw new Exception(found.Length + " meshes named *" + tail + " in " + SourceDir + " (one expected)");
                    var src = AssetDatabase.LoadAssetAtPath<Mesh>(found[0]);
                    // room space: the meshes stand on the room's own frame (SidneyLibraryRoom: Emit at the frame)
                    var p = src ? src.vertices : new Vector3[0]; var n = src ? src.normals : new Vector3[0];
                    if (p.Length == 0) throw new Exception(found[0] + " could not be read");
                    var b = new Bounds(p[0], Vector3.zero); foreach (var v in p) b.Encapsulate(v);
                    log.Add(part + " (" + found[0] + "): " + p.Length + " vertices, bounds " + b.min.ToString("F2") + " .. " + b.max.ToString("F2"));
                    if (k == 0 && (Mathf.Abs(b.max.x - (hw + 0.1f)) > 0.05f || Mathf.Abs(b.min.x + hw + 0.1f) > 0.05f || Mathf.Abs(b.max.z - (hd + 0.1f)) > 0.05f || Mathf.Abs(b.max.y - (h + 0.1f)) > 0.05f))
                        throw new Exception("the room is not the size the view expects (" + hw + " x " + hd + " x " + h + "): update SidLibraryView");
                    if (b.max.x > hw + 0.2f || b.min.x < -hw - 0.2f || b.max.z > hd + 0.2f || b.min.z < -hd - 0.2f) throw new Exception(part + " is not in the room's own space");

                    var open = UnityEngine.Object.Instantiate(src);
                    open.name = Path.GetFileNameWithoutExtension(Target(part));
                    int cutCeiling = 0, cutFront = 0, kept = 0;
                    for (int s = 0; s < src.subMeshCount; s++)
                    {
                        var tris = src.GetTriangles(s); var keep = new List<int>(tris.Length);
                        for (int i = 0; i < tris.Length; i += 3)
                        {
                            Vector3 a = p[tris[i]], c = p[tris[i + 1]], d = p[tris[i + 2]];
                            float minX = Mathf.Min(a.x, c.x, d.x), maxX = Mathf.Max(a.x, c.x, d.x);
                            float minY = Mathf.Min(a.y, c.y, d.y), maxY = Mathf.Max(a.y, c.y, d.y), minZ = Mathf.Min(a.z, c.z, d.z), maxZ = Mathf.Max(a.z, c.z, d.z);
                            var face = n.Length == p.Length ? (n[tris[i]] + n[tris[i + 1]] + n[tris[i + 2]]).normalized : Vector3.Cross(c - a, d - a).normalized;
                            // what belongs to a side wall or to the back wall: all of it within that wall's own band
                            bool sideBand = minX >= hw - 0.10f || maxX <= -(hw - 0.10f);
                            bool backBand = maxZ <= -hd + 0.10f;
                            // the ceiling: everything up in its plane (the slab, the beams under it, the flush lights, the
                            // crown rail of the front wall), but not the tops and crown rails of the walls that stay, and
                            // not the tops of the columns' capitals (the beams stood on them)
                            bool capitalTop = face.y > 0.9f && maxY < h - 0.25f;
                            // (only the shell has any of the ceiling in it: the arch of the big back window reaches as high)
                            if (k == 0 && minY > h - 0.32f && !sideBand && !backBand && !capitalTop) { cutCeiling++; continue; }
                            // the front wall: everything in its plane (the wall, the door, the windows, the notice board),
                            // but not the floor under it (its boards run to the room's front edge) and not the front ends
                            // of the side walls and of their panelling (the faces that look at the camera)
                            if (minZ > hd - 0.30f && maxY > 0.02f && !(sideBand && face.z > 0.5f)) { cutFront++; continue; }
                            keep.Add(tris[i]); keep.Add(tris[i + 1]); keep.Add(tris[i + 2]); kept++;
                        }
                        open.SetTriangles(keep, s, false);
                    }
                    open.RecalculateBounds();
                    log.Add("  triangles: kept " + kept + ", ceiling " + cutCeiling + ", front wall " + cutFront + "; submeshes " + open.subMeshCount);
                    // (the shell and the window frames have a piece of the front wall in them; the pictures hang on the
                    // walls that stay, so their copy may be whole)
                    if (k == 0 ? (cutCeiling < 40 || cutFront < 40 || kept < 500) : (kept < 10 || (k == 1 && cutFront < 10))) throw new Exception("the cut of " + part + " does not look right");

                    string target = Target(part);
                    Directory.CreateDirectory(Path.GetDirectoryName(target));
                    AssetDatabase.Refresh();
                    var existing = AssetDatabase.LoadAssetAtPath<Mesh>(target);
                    if (existing) { string name = open.name; EditorUtility.CopySerialized(open, existing); existing.name = name; EditorUtility.SetDirty(existing); UnityEngine.Object.DestroyImmediate(open); }
                    else AssetDatabase.CreateAsset(open, target);
                    log.Add("  saved " + target);
                }
                AssetDatabase.SaveAssets();
                log.Add("OK");
                ok = true;
            }
            catch (Exception e) { log.Add("EXCEPTION " + e); Debug.LogException(e); }
            Directory.CreateDirectory(Path.GetDirectoryName(Report));
            File.WriteAllLines(Report, log);
            foreach (var l in log) Debug.Log("SIDNEY_LIBRARY_OPEN " + l);
            if (Application.isBatchMode) EditorApplication.Exit(ok ? 0 : 1);
        }
    }
}
