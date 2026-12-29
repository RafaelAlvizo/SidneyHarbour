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
    /// <summary>Renders review pictures of The Star Theater from the saved scene (Reports/Sidney/Theater/shots), its two fixed
    /// views as the game frames them, and checks the lot (BLD-1) and that the hall can be walked: a capsule swept over a grid of
    /// the floor, flood-filled from the door, must reach every seat and point.
    /// Run: -executeMethod SidneyHarbor.EditorTools.SidneyTheaterShots.Run (with graphics)</summary>
    public static class SidneyTheaterShots
    {
        const string Out = "Reports/Sidney/Theater/shots";

        [MenuItem("Sidney Harbor/Star Theater review shots (saved scene)")]
        public static void Run()
        {
            var lines = new List<string>();
            try
            {
                Directory.CreateDirectory(Out);
                EditorSceneManager.OpenScene("Assets/Sidney/Scenes/Sidney.unity", OpenSceneMode.Single);
                var venueRoot = GameObject.FindObjectsByType<SidTheater>(FindObjectsInactive.Include, FindObjectsSortMode.None).FirstOrDefault();
                if (!venueRoot) throw new Exception("no SidTheater in the saved scene");
                var room = venueRoot.transform.Find("Room");
                var building = GameObject.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None).First(t => t.name == "cozy_theater_0");
                var camGo = new GameObject("ShotCam"); var cam = camGo.AddComponent<Camera>(); cam.fieldOfView = 55; cam.nearClipPlane = 0.1f; cam.farClipPlane = 400; cam.clearFlags = CameraClearFlags.Skybox;
                var fwd = building.forward;
                var b = building.position; var right = building.right;
                Shot(cam, "ext-front", b + fwd * 26 + Vector3.up * 5.5f, b + Vector3.up * 5.2f, 46);
                Shot(cam, "ext-front-near", b + fwd * 13 + Vector3.up * 2.2f, b + Vector3.up * 4.6f, 62);
                Shot(cam, "ext-from-west", b + right * 24 + fwd * 13 + Vector3.up * 4f, b + Vector3.up * 3.8f - fwd * 2, 52);
                Shot(cam, "ext-from-east", b - right * 24 + fwd * 13 + Vector3.up * 4f, b + Vector3.up * 3.8f - fwd * 2, 52);
                Shot(cam, "ext-row", b + fwd * 40 + right * 6 + Vector3.up * 15f, b + Vector3.up * 2f, 55);
                Shot(cam, "ext-back", b - fwd * 42 - right * 10 + Vector3.up * 9f, b - fwd * 19 + Vector3.up * 3f);
                Shot(cam, "ext-plan", b - fwd * 6 + Vector3.up * 60, b, 45, true);
                if (room)
                {
                    room.gameObject.SetActive(true);
                    var F = room.localToWorldMatrix; Vector3 W(float x, float y, float z) => F.MultiplyPoint3x4(new Vector3(x, y, z));
                    // indoors the game's rooms keep their own light: no sun, a fixed warm ambient (SidneyDayCycle)
                    SidneyDayCycle.Apply(12, RenderSettings.sun, new SidneyDayCycle.Sky { interior = 1 });
                    Shot(cam, "int-from-door", W(0, 1.7f, 6.6f), W(0, 2.6f, -6f), 70);
                    Shot(cam, "int-foyer", W(0, 2.4f, -1.0f), W(0, 1.2f, 6f), 75);
                    Shot(cam, "int-seats", W(-9.6f, 3.4f, 2.4f), W(2f, 0.8f, -2.4f), 65);
                    Shot(cam, "int-snacks", W(4.2f, 1.9f, 6.9f), W(6.4f, 1.0f, 3.7f), 62);
                    Shot(cam, "int-desk", W(-4.2f, 1.9f, 6.9f), W(-6.4f, 1.0f, 3.7f), 62);
                    var view = room.GetComponent<SidLocationView>();
                    foreach (var r in view.cutaway) if (r) r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly;
                    foreach (var r in view.frame) if (r) r.enabled = true;
                    cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = view.backdrop; cam.nearClipPlane = 0.3f;
                    view.Pose(16f / 9, out var pos, out var rot); Pose(cam, "view-hall", pos, rot, view.fov);
                    lines.Add("hall view from " + room.InverseTransformPoint(pos).ToString("F1") + " (room space)");
                    view.ClosePose(16f / 9, out pos, out rot); Pose(cam, "view-screen", pos, rot, view.closeFov);
                    lines.Add("screen view from " + room.InverseTransformPoint(pos).ToString("F1") + " (room space)");
                    Walkability(room, lines);
                }
                Rules(building, lines);
                UnityEngine.Object.DestroyImmediate(camGo);
                lines.Add("OK");
            }
            catch (Exception e) { lines.Add("EXCEPTION " + e); Debug.LogException(e); }
            File.WriteAllLines("Reports/Sidney/Theater/shots.txt", lines);
            foreach (var l in lines) Debug.Log("SIDNEY_THEATERSHOT " + l);
            if (Application.isBatchMode) EditorApplication.Exit(lines.LastOrDefault() == "OK" ? 0 : 1);
        }

        /// <summary>BLD-1: the footprint against the surface plan (road, kerb, pavement cells).</summary>
        static void Rules(Transform building, List<string> lines)
        {
            if (!SidneySurface.Load()) { lines.Add("surface plan not loadable"); return; }
            foreach (var (b, w, d, name) in new[] { (building, 21.6f, 19.5f, "theater") })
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
            => Pose(cam, name, at, top ? Quaternion.LookRotation(Vector3.down, Vector3.forward) : Quaternion.LookRotation(look - at), fov);
        static void Pose(Camera cam, string name, Vector3 at, Quaternion rot, float fov)
        {
            const int W = 1600, H = 900;
            cam.transform.SetPositionAndRotation(at, rot); cam.fieldOfView = fov; cam.aspect = (float)W / H;
            var rt = new RenderTexture(W, H, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 }; cam.targetTexture = rt; cam.Render();
            RenderTexture.active = rt; var tex = new Texture2D(W, H, TextureFormat.RGB24, false); tex.ReadPixels(new Rect(0, 0, W, H), 0, 0); tex.Apply();
            File.WriteAllBytes(Out + "/" + name + ".png", tex.EncodeToPNG());
            RenderTexture.active = null; cam.targetTexture = null; UnityEngine.Object.DestroyImmediate(rt); UnityEngine.Object.DestroyImmediate(tex);
        }

        /// <summary>Flood-fill a 0.25 m grid of the room floor with the player's capsule (radius 0.3, height 1.7), from the
        /// arrival point; report how many cells are free and which interaction points/seats were reached.</summary>
        static void Walkability(Transform room, List<string> lines)
        {
            Physics.SyncTransforms();
            var arrive = room.Find("Arrive"); var F = room.localToWorldMatrix;
            const float step = 0.25f, hw = 10.4f, hd = 7.3f; int nx = (int)(2 * hw / step), nz = (int)(2 * hd / step);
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
