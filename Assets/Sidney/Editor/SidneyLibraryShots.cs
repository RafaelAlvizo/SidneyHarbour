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
    /// <summary>Renders review pictures of the Sidney Library from the saved scene (Reports/Sidney/Library/shots) and checks
    /// that the room can be walked: a capsule swept over a grid of the floor, flood-filled from the door, must reach every
    /// seat and interaction point.  Run: -executeMethod SidneyHarbor.EditorTools.SidneyLibraryShots.Run</summary>
    public static class SidneyLibraryShots
    {
        const string Out = "Reports/Sidney/Library/shots";

        [MenuItem("Sidney Harbor/Library review shots (saved scene)")]
        public static void Run()
        {
            var lines = new List<string>();
            try
            {
                Directory.CreateDirectory(Out);
                EditorSceneManager.OpenScene("Assets/Sidney/Scenes/Sidney.unity", OpenSceneMode.Single);
                var venueRoot = GameObject.FindObjectsByType<SidLibrary>(FindObjectsInactive.Include, FindObjectsSortMode.None).FirstOrDefault();
                if (!venueRoot) throw new Exception("no SidLibrary in the saved scene");
                var room = venueRoot.transform.Find("Room");
                var building = GameObject.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None).First(t => t.name == "cozy_library_0");
                var camGo = new GameObject("ShotCam"); var cam = camGo.AddComponent<Camera>(); cam.fieldOfView = 55; cam.nearClipPlane = 0.1f; cam.farClipPlane = 400; cam.clearFlags = CameraClearFlags.Skybox;
                var fwd = building.forward;
                // exterior: across Beacon Avenue, close, and from along the pavement towards the cross street
                var b = building.position;
                Shot(cam, "ext-front-far", b + fwd * 17 + Vector3.up * 4.2f - building.right * 0f, b + Vector3.up * 3.6f - fwd * 3);
                Shot(cam, "ext-front-near", b + fwd * 9 + Vector3.up * 2.2f, b + Vector3.up * 3.3f);
                Shot(cam, "ext-east-corner", b + building.right * 12 + fwd * 7 + Vector3.up * 3.5f, b + Vector3.up * 3.0f - fwd * 4);
                Shot(cam, "ext-with-cafe", b - building.right * 6 + fwd * 15 + Vector3.up * 4f, b - building.right * 6 + Vector3.up * 3.5f);
                Shot(cam, "ext-door", b + fwd * 4.5f + Vector3.up * 1.7f, b + Vector3.up * 2.0f);
                Shot(cam, "ext-back", b - fwd * 24 + Vector3.up * 5f, b - fwd * 17.6f + Vector3.up * 3f);
                // interior
                if (room)
                {
                    room.gameObject.SetActive(true);
                    var F = room.localToWorldMatrix; Vector3 W(float x, float y, float z) => F.MultiplyPoint3x4(new Vector3(x, y, z));
                    Shot(cam, "int-from-door", W(0, 1.7f, 4.6f), W(0, 1.3f, -3f));
                    Shot(cam, "int-overview-high", W(0, 3.6f, 4.7f), W(0, 0.5f, -1.5f), 75);
                    Shot(cam, "int-back-wall", W(0, 1.7f, 1.5f), W(0, 1.8f, -5f));
                    Shot(cam, "int-lounge", W(5.0f, 1.8f, -0.5f), W(6.4f, 0.6f, 0.2f));
                    Shot(cam, "int-desk", W(-1.5f, 1.8f, 2.0f), W(-5.8f, 0.8f, 2.0f));
                    Shot(cam, "int-west-wall", W(2.0f, 1.8f, 1.0f), W(-7.8f, 1.6f, -1.5f));
                    Shot(cam, "int-island", W(0, 1.5f, 4.0f), W(0, 0.8f, 1.0f));
                    Shot(cam, "int-plan-top", W(0, 11.5f, 0.01f), W(0, 0, 0), 62, true);
                    Walkability(room, lines);
                }
                Rules(building, lines);
                UnityEngine.Object.DestroyImmediate(camGo);
                lines.Add("OK");
            }
            catch (Exception e) { lines.Add("EXCEPTION " + e); Debug.LogException(e); }
            File.WriteAllLines("Reports/Sidney/Library/shots.txt", lines);
            foreach (var l in lines) Debug.Log("SIDNEY_LIBSHOT " + l);
            if (Application.isBatchMode) EditorApplication.Exit(lines.LastOrDefault() == "OK" ? 0 : 1);
        }

        /// <summary>BLD-1 / BLD-4: the footprint against the surface plan (road, kerb, pavement cells), and against Morning Tide's.</summary>
        static void Rules(Transform building, List<string> lines)
        {
            if (!SidneySurface.Load()) { lines.Add("surface plan not loadable"); return; }
            var cafe = GameObject.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None).FirstOrDefault(t => t.name == "cozy_cafe_0");
            foreach (var (b, w, d, name) in new[] { (building, 10.2f, 17.6f, "library"), (cafe, 12.5f, 17.6f, "morning tide (reference)") })
            {
                if (!b) { lines.Add("BLD-1 " + name + ": not found"); continue; }
                var counts = new Dictionary<byte, int>(); int n = 0; var worst = "";
                for (float x = -w / 2 + 0.125f; x < w / 2; x += 0.25f)
                    for (float z = -d + 0.125f; z <= 0.01f; z += 0.25f)
                    {
                        var p = b.TransformPoint(new Vector3(x, 0, z)); byte c = SidneySurface.ClassAt(p); n++;
                        counts[c] = (counts.TryGetValue(c, out var k) ? k : 0) + 1;
                        if (c != SidneySurface.None && worst == "") worst = "first at " + p.ToString("F2");
                    }
                lines.Add("BLD-1 " + name + ": " + n + " footprint samples; " + string.Join(", ", counts.Select(kv => "class " + kv.Key + " x" + kv.Value)) + (worst != "" ? "; " + worst : ""));
            }
            if (cafe)
            {
                Bounds Of(Transform t, float w, float d) { var bb = new Bounds(t.TransformPoint(new Vector3(0, 2, -d / 2)), Vector3.zero); foreach (var sx in new[] { -1, 1 }) foreach (var sz in new[] { 0f, -d }) bb.Encapsulate(t.TransformPoint(new Vector3(sx * w / 2, 2, sz))); return bb; }
                var a = Of(building, 10.2f, 17.6f); var c2 = Of(cafe, 12.5f, 17.6f);
                float ox = Mathf.Min(a.max.x, c2.max.x) - Mathf.Max(a.min.x, c2.min.x), oz = Mathf.Min(a.max.z, c2.max.z) - Mathf.Max(a.min.z, c2.min.z);
                lines.Add("BLD-4 library vs Morning Tide: x range " + a.min.x.ToString("F2") + ".." + a.max.x.ToString("F2") + " vs " + c2.min.x.ToString("F2") + ".." + c2.max.x.ToString("F2") + ": overlap " + ox.ToString("F2") + " m in x, " + oz.ToString("F2") + " m in z (gap if negative)");
            }
        }

        static void Shot(Camera cam, string name, Vector3 at, Vector3 look, float fov = 55, bool top = false)
        {
            cam.transform.position = at; cam.fieldOfView = fov;
            if (top) cam.transform.rotation = Quaternion.LookRotation(Vector3.down, Vector3.forward); else cam.transform.LookAt(look);
            var rt = new RenderTexture(1400, 900, 24, RenderTextureFormat.ARGB32); cam.targetTexture = rt; cam.Render();
            RenderTexture.active = rt; var tex = new Texture2D(1400, 900, TextureFormat.RGB24, false); tex.ReadPixels(new Rect(0, 0, 1400, 900), 0, 0); tex.Apply();
            File.WriteAllBytes(Out + "/" + name + ".png", tex.EncodeToPNG());
            RenderTexture.active = null; cam.targetTexture = null; UnityEngine.Object.DestroyImmediate(rt); UnityEngine.Object.DestroyImmediate(tex);
        }

        /// <summary>Flood-fill a 0.25 m grid of the room floor with the player's capsule (radius 0.3, height 1.7), from the
        /// arrival point; report how many cells are free and which interaction points/seats were reached.</summary>
        static void Walkability(Transform room, List<string> lines)
        {
            Physics.SyncTransforms();
            var arrive = room.Find("Arrive"); var F = room.localToWorldMatrix;
            const float step = 0.25f, hw = 8f, hd = 5f; int nx = (int)(2 * hw / step), nz = (int)(2 * hd / step);
            bool Free(int ix, int iz)
            {
                var p = F.MultiplyPoint3x4(new Vector3(-hw + (ix + 0.5f) * step, 0, -hd + (iz + 0.5f) * step));
                return !Physics.CheckCapsule(p + Vector3.up * 0.35f, p + Vector3.up * 1.4f, 0.3f, ~0, QueryTriggerInteraction.Ignore);
            }
            var free = new bool[nx, nz]; int nfree = 0;
            for (int i = 0; i < nx; i++) for (int j = 0; j < nz; j++) { free[i, j] = Free(i, j); if (free[i, j]) nfree++; }
            var inv = room.worldToLocalMatrix; var al = inv.MultiplyPoint3x4(arrive.position);
            int sx = Mathf.Clamp((int)((al.x + hw) / step), 0, nx - 1), sz = Mathf.Clamp((int)((al.z + hd) / step), 0, nz - 1);
            var seen = new bool[nx, nz]; var q = new Queue<(int, int)>(); if (free[sx, sz]) { seen[sx, sz] = true; q.Enqueue((sx, sz)); }
            int reached = 0;
            while (q.Count > 0)
            {
                var (x, z) = q.Dequeue(); reached++;
                foreach (var (dx, dz) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) })
                { int a = x + dx, b = z + dz; if (a < 0 || b < 0 || a >= nx || b >= nz || seen[a, b] || !free[a, b]) continue; seen[a, b] = true; q.Enqueue((a, b)); }
            }
            lines.Add("walkability: " + nfree + " free cells of " + nx * nz + " (" + step + " m grid), " + reached + " reachable from the arrival point (" + free[sx, sz] + " at start)");
            foreach (var it in room.GetComponentsInChildren<SidInteractable>(true))
            {
                var l = inv.MultiplyPoint3x4(it.seat ? it.seat.position : it.transform.position);
                int cx = (int)((l.x + hw) / step), cz = (int)((l.z + hd) / step); bool ok = false; float rr = Mathf.Max(it.radius, 0.8f);
                for (int i = Mathf.Max(0, cx - 8); i <= Mathf.Min(nx - 1, cx + 8) && !ok; i++)
                    for (int j = Mathf.Max(0, cz - 8); j <= Mathf.Min(nz - 1, cz + 8) && !ok; j++)
                        if (seen[i, j] && Vector2.Distance(new Vector2(-hw + (i + 0.5f) * step, -hd + (j + 0.5f) * step), new Vector2(l.x, l.z)) <= Mathf.Min(rr, 1.6f)) ok = true;
                lines.Add((ok ? "reachable   " : "UNREACHABLE ") + it.kind + "/" + it.id + " " + it.label + " at " + l.ToString("F1"));
            }
        }
    }
}
