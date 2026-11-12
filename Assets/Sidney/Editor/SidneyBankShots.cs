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
    /// <summary>Renders review pictures of the Sidney Harbour Bank from the saved scene (Reports/Sidney/Bank/shots) and checks
    /// that the room can be walked: a capsule swept over a grid of the floor, flood-filled from the door, must reach every
    /// seat and interaction point.  Run: -executeMethod SidneyHarbor.EditorTools.SidneyBankShots.Run</summary>
    public static class SidneyBankShots
    {
        const string Out = "Reports/Sidney/Bank/shots";

        [MenuItem("Sidney Harbor/Bank review shots (saved scene)")]
        public static void Run()
        {
            var lines = new List<string>();
            try
            {
                Directory.CreateDirectory(Out);
                EditorSceneManager.OpenScene("Assets/Sidney/Scenes/Sidney.unity", OpenSceneMode.Single);
                var venueRoot = GameObject.FindObjectsByType<SidBank>(FindObjectsInactive.Include, FindObjectsSortMode.None).FirstOrDefault();
                if (!venueRoot) throw new Exception("no SidBank in the saved scene");
                var room = venueRoot.transform.Find("Room");
                var building = GameObject.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None).First(t => t.name == "cozy_bank_0");
                var camGo = new GameObject("ShotCam"); var cam = camGo.AddComponent<Camera>(); cam.fieldOfView = 55; cam.nearClipPlane = 0.1f; cam.farClipPlane = 400; cam.clearFlags = CameraClearFlags.Skybox;
                var fwd = building.forward;
                // exterior: across Beacon Avenue, close, from either side along the pavement, the door
                var b = building.position; var right = building.right;
                Shot(cam, "ext-front-far", b + fwd * 20 + Vector3.up * 4.6f, b + Vector3.up * 3.4f - fwd * 3, 60);
                Shot(cam, "ext-front-near", b + fwd * 10 + Vector3.up * 2.2f, b + Vector3.up * 3.2f, 62);
                Shot(cam, "ext-west-corner", b + right * 20 + fwd * 8 + Vector3.up * 3.2f, b - right * 2 + Vector3.up * 2.8f - fwd * 1, 60);
                Shot(cam, "ext-east-corner", b - right * 20 + fwd * 8 + Vector3.up * 3.2f, b + right * 2 + Vector3.up * 2.8f - fwd * 1, 60);
                Shot(cam, "ext-door", b + fwd * 5.5f + Vector3.up * 1.7f, b + Vector3.up * 2.4f, 58);
                Shot(cam, "ext-atm", b - right * 4f + fwd * 4f + Vector3.up * 1.6f, b - right * 7.3f + Vector3.up * 1.6f, 58);
                Shot(cam, "ext-sign", b + fwd * 8f + Vector3.up * 4.8f, b + Vector3.up * 5.4f, 45);
                Shot(cam, "ext-street-row", b + fwd * 26 + right * 8 + Vector3.up * 9f, b + Vector3.up * 2f - right * 2, 55);
                Shot(cam, "ext-back", b - fwd * 26 + Vector3.up * 6f, b - fwd * 17.4f + Vector3.up * 3f);
                // interior (room space: x = -u, z = -5.3 + distance from the back wall)
                if (room)
                {
                    room.gameObject.SetActive(true);
                    var F = room.localToWorldMatrix; Vector3 W(float x, float y, float z) => F.MultiplyPoint3x4(new Vector3(x, y, z));
                    Shot(cam, "int-from-door", W(0, 1.7f, 4.8f), W(0, 1.3f, -3f), 72);
                    Shot(cam, "int-overview-high", W(0, 3.6f, 5.0f), W(0, 0.5f, -1.5f), 78);
                    Shot(cam, "int-tellers", W(-1.6f, 1.6f, 0.9f), W(-1.6f, 1.5f, -5f), 64);
                    Shot(cam, "int-tellers-close", W(-1.0f, 1.5f, -0.6f), W(-1.6f, 1.2f, -3.0f), 55);
                    Shot(cam, "int-waiting", W(0, 2.2f, 5.0f), W(-0.25f, 0.5f, 2.0f), 62);
                    Shot(cam, "int-service", W(0.9f, 1.8f, 1.0f), W(5.2f, 0.9f, 2.3f), 62);
                    Shot(cam, "int-atms", W(0.2f, 1.7f, 2.4f), W(-6.6f, 1.2f, 3.2f), 62);
                    Shot(cam, "int-consult-door", W(3.0f, 1.7f, -0.6f), W(4.5f, 1.5f, -3.0f), 62);
                    Shot(cam, "int-consult", W(6.3f, 2.4f, -2.2f), W(5.0f, 0.8f, -3.2f), 70);
                    Shot(cam, "int-entrance", W(0, 1.7f, -1.0f), W(0, 1.8f, 5.3f), 70);
                    Shot(cam, "int-plan-top", W(0, 4.1f, 0.01f), W(0, 0, 0), 112, true);
                    Walkability(room, lines);
                }
                Rules(building, lines);
                UnityEngine.Object.DestroyImmediate(camGo);
                lines.Add("OK");
            }
            catch (Exception e) { lines.Add("EXCEPTION " + e); Debug.LogException(e); }
            File.WriteAllLines("Reports/Sidney/Bank/shots.txt", lines);
            foreach (var l in lines) Debug.Log("SIDNEY_BANKSHOT " + l);
            if (Application.isBatchMode) EditorApplication.Exit(lines.LastOrDefault() == "OK" ? 0 : 1);
        }

        /// <summary>BLD-1: the footprint against the surface plan (road, kerb, pavement cells).</summary>
        static void Rules(Transform building, List<string> lines)
        {
            if (!SidneySurface.Load()) { lines.Add("surface plan not loadable"); return; }
            foreach (var (b, w, d, name) in new[] { (building, 17.0f, 17.4f, "bank") })
            {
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
            const float step = 0.25f, hw = 7.2f, hd = 5.3f; int nx = (int)(2 * hw / step), nz = (int)(2 * hd / step);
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
