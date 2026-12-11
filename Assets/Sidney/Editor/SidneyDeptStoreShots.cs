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
    /// <summary>Renders review pictures of the department store from the saved scene (Reports/Sidney/DepartmentStore/shots) and
    /// checks that the sales floor can be walked: a capsule swept over a grid of the floor, flood-filled from the arrival point, must
    /// reach every shop point; and BLD-1 for the footprint.  Run: -executeMethod SidneyHarbor.EditorTools.SidneyDeptStoreShots.Run
    /// (with graphics).</summary>
    public static class SidneyDeptStoreShots
    {
        const string Out = "Reports/Sidney/DepartmentStore/shots";

        [MenuItem("Sidney Harbor/Department Store review shots (saved scene)")]
        public static void Run()
        {
            var lines = new List<string>();
            try
            {
                Directory.CreateDirectory(Out);
                EditorSceneManager.OpenScene("Assets/Sidney/Scenes/Sidney.unity", OpenSceneMode.Single);
                var venueRoot = GameObject.FindObjectsByType<SidDepartmentStore>(FindObjectsInactive.Include, FindObjectsSortMode.None).FirstOrDefault();
                if (!venueRoot) throw new Exception("no SidDepartmentStore in the saved scene");
                var room = venueRoot.transform.Find("Room");
                var building = GameObject.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None).First(t => t.name == "cozy_dept_0");
                var camGo = new GameObject("ShotCam"); var cam = camGo.AddComponent<Camera>(); cam.fieldOfView = 55; cam.nearClipPlane = 0.1f; cam.farClipPlane = 600; cam.clearFlags = CameraClearFlags.Skybox;
                var fwd = building.forward; var b = building.position; var right = building.right;
                bool only(string n) => Environment.GetCommandLineArgs().Contains("-deptInteriorOnly") ? n.StartsWith("int") : true;
                if (only("ext"))
                {
                    Shot(cam, "ext-front-far", b + fwd * 17 + Vector3.up * 5f, b + Vector3.up * 5.0f - fwd * 2, 62);
                    Shot(cam, "ext-front-near", b + fwd * 11 + Vector3.up * 2.0f, b + Vector3.up * 4.0f, 70);
                    Shot(cam, "ext-east-corner", b - right * 26 + fwd * 14 + Vector3.up * 4f, b - right * 4 + Vector3.up * 4f, 60);
                    Shot(cam, "ext-west-angle", b + right * 20 + fwd * 12 + Vector3.up * 3f, b - right * 3 + Vector3.up * 3.5f, 60);
                    Shot(cam, "ext-entrance", b + fwd * 6f + Vector3.up * 1.8f, b + Vector3.up * 2.6f, 62);
                    Shot(cam, "ext-windows-left", b - right * 9 + fwd * 5.5f + Vector3.up * 1.7f, b - right * 9 + Vector3.up * 2.2f, 62);
                    Shot(cam, "ext-windows-right", b + right * 9 + fwd * 5.5f + Vector3.up * 1.7f, b + right * 9 + Vector3.up * 2.2f, 62);
                    Shot(cam, "ext-aerial", b + fwd * 40 + Vector3.up * 30f - right * 10, b - fwd * 8, 50);
                    Shot(cam, "ext-back", b - fwd * 34 + Vector3.up * 8f, b - fwd * 17.8f + Vector3.up * 4f);
                }
                if (room)
                {
                    room.gameObject.SetActive(true);
                    var F = room.localToWorldMatrix; Vector3 PL(float u, float y, float db) => F.MultiplyPoint3x4(new Vector3(-u, y, -11f + db));
                    Shot(cam, "int-from-door", PL(0, 1.75f, 21.3f), PL(0, 1.5f, 8f), 74);
                    Shot(cam, "int-overview-high", PL(-1, 4.3f, 21.6f), PL(0, 0.4f, 9f), 84);
                    Shot(cam, "int-furniture", PL(4.5f, 1.8f, 14f), PL(13f, 1.0f, 12f), 72);
                    Shot(cam, "int-furniture-living", PL(6f, 1.7f, 20.5f), PL(13.5f, 0.9f, 16f), 70);
                    Shot(cam, "int-furniture-back", PL(7f, 1.8f, 10.5f), PL(12f, 0.9f, 3f), 72);
                    Shot(cam, "int-appliances", PL(3.4f, 1.7f, 10.5f), PL(3.4f, 1.4f, 0f), 72);
                    Shot(cam, "int-cleaning", PL(-5f, 1.7f, 10.5f), PL(-5f, 1.4f, 0f), 72);
                    Shot(cam, "int-gardening", PL(-5f, 1.8f, 12f), PL(-14f, 1.2f, 9f), 72);
                    Shot(cam, "int-gardening-back", PL(-8f, 1.8f, 17f), PL(-12.5f, 1.0f, 3f), 70);
                    Shot(cam, "int-grocery", PL(0, 1.7f, 19.5f), PL(0, 1.2f, 12.5f), 66);
                    Shot(cam, "int-grocery-side", PL(6f, 2.2f, 17.5f), PL(0, 1.0f, 12.5f), 66);
                    Shot(cam, "int-towards-door", PL(0, 1.8f, 7.5f), PL(0, 1.6f, 22f), 72);
                    Shot(cam, "int-plan-top", PL(0, 4.4f, 11f), PL(0, 0, 11f), 150, true);
                    Walkability(room, lines);
                }
                Rules(building, lines);
                UnityEngine.Object.DestroyImmediate(camGo);
                lines.Add("OK");
            }
            catch (Exception e) { lines.Add("EXCEPTION " + e); Debug.LogException(e); }
            File.WriteAllLines("Reports/Sidney/DepartmentStore/shots.txt", lines);
            foreach (var l in lines) Debug.Log("SIDNEY_DEPTSHOT " + l);
            if (Application.isBatchMode) EditorApplication.Exit(lines.LastOrDefault() == "OK" ? 0 : 1);
        }

        /// <summary>The store's fixed view (SidLocationView, SH-040) as the game frames it, rendered from the saved scene without
        /// running the game: the door wall, the ceiling and what hangs from them taken away, the diorama frame on, the camera
        /// where the view puts it for a 16:9 screen.  Writes Reports/Sidney/DepartmentStore/shots/int-fixed-view.png and, next to
        /// it, fixed-view.txt: where each section's marker and shop point fall in the picture (viewport).  Nothing is saved.
        /// Run: -executeMethod SidneyHarbor.EditorTools.SidneyDeptStoreShots.FixedView (with graphics).</summary>
        [MenuItem("Sidney Harbor/Department Store fixed view picture (saved scene)")]
        public static void FixedView()
        {
            var lines = new List<string>();
            try
            {
                Directory.CreateDirectory(Out);
                EditorSceneManager.OpenScene("Assets/Sidney/Scenes/Sidney.unity", OpenSceneMode.Single);
                var venueRoot = GameObject.FindObjectsByType<SidDepartmentStore>(FindObjectsInactive.Include, FindObjectsSortMode.None).FirstOrDefault();
                if (!venueRoot) throw new Exception("no SidDepartmentStore in the saved scene");
                var room = venueRoot.transform.Find("Room");
                var view = room ? room.GetComponent<SidLocationView>() : null;
                if (!view) throw new Exception("the store's room has no SidLocationView: run the venue install first");
                room.gameObject.SetActive(true);
                foreach (var r in view.cutaway) if (r) r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly;
                foreach (var r in view.frame) if (r) r.enabled = true;
                var camGo = new GameObject("ShotCam"); var cam = camGo.AddComponent<Camera>();
                cam.nearClipPlane = 0.3f; cam.farClipPlane = 400; cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = view.backdrop; cam.fieldOfView = view.fov;
                const int W = 1600, H = 900;
                view.Pose((float)W / H, out var pos, out var rot);
                cam.transform.SetPositionAndRotation(pos, rot); cam.aspect = (float)W / H;
                var rt = new RenderTexture(W, H, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 }; cam.targetTexture = rt; cam.Render();
                RenderTexture.active = rt; var tex = new Texture2D(W, H, TextureFormat.RGB24, false); tex.ReadPixels(new Rect(0, 0, W, H), 0, 0); tex.Apply();
                File.WriteAllBytes(Out + "/int-fixed-view.png", tex.EncodeToPNG());
                string V(Vector3 world) { var p = cam.WorldToViewportPoint(world); return p.x.ToString("F4") + " " + p.y.ToString("F4"); }
                lines.Add("camera " + pos.ToString("F2") + " pitch " + view.pitch + " lens " + view.fov + " cutaway " + view.cutaway.Length + " frame " + view.frame.Length);
                for (int i = 0; i < view.markers.Length; i++)
                    if (view.markers[i]) lines.Add("marker " + view.markers[i].id + " " + V(view.MarkerWorld(i)) + " point " + V(view.markers[i].transform.position - Vector3.up));
                var arrive = room.Find("Arrive"); if (arrive) lines.Add("arrive " + V(arrive.position));
                foreach (var c in view.FrameCorners()) lines.Add("corner " + V(c));
                RenderTexture.active = null; cam.targetTexture = null; UnityEngine.Object.DestroyImmediate(rt); UnityEngine.Object.DestroyImmediate(tex); UnityEngine.Object.DestroyImmediate(camGo);
                lines.Add("OK");
            }
            catch (Exception e) { lines.Add("EXCEPTION " + e); Debug.LogException(e); }
            File.WriteAllLines("Reports/Sidney/DepartmentStore/fixed-view.txt", lines);
            foreach (var l in lines) Debug.Log("SIDNEY_DEPTSHOT " + l);
            if (Application.isBatchMode) EditorApplication.Exit(lines.LastOrDefault() == "OK" ? 0 : 1);
        }

        /// <summary>The department store audit in the editor's Play Mode: opens the saved scene and enters Play Mode; SidDeptStoreAudit
        /// boots from the command line (-sidneyDeptAudit [dir] -deptExitEditor) and leaves Play Mode and the editor when done.  Run
        /// with Tools/run_unity_on_d.ps1 -NoQuit -Graphics -Method SidneyHarbor.EditorTools.SidneyDeptStoreShots.PlayModeAudit.</summary>
        public static void PlayModeAudit()
        {
            EditorSceneManager.OpenScene("Assets/Sidney/Scenes/Sidney.unity", OpenSceneMode.Single);
            Debug.Log("SIDNEY_DEPT entering Play Mode for the department store audit");
            EditorApplication.isPlaying = true;
        }

        /// <summary>BLD-1: the footprint against the surface plan (road, kerb, pavement cells).</summary>
        static void Rules(Transform building, List<string> lines)
        {
            if (!SidneySurface.Load()) { lines.Add("surface plan not loadable"); return; }
            float w = 31.2f, d = 17.8f;
            var counts = new Dictionary<byte, int>(); int n = 0; var worst = "";
            for (float x = -w / 2 + 0.125f; x < w / 2; x += 0.25f)
                for (float z = -d + 0.125f; z <= 0.01f; z += 0.25f)
                {
                    var p = building.TransformPoint(new Vector3(x, 0, z)); byte c = SidneySurface.ClassAt(p); n++;
                    counts[c] = (counts.TryGetValue(c, out var k) ? k : 0) + 1;
                    if (c != SidneySurface.None && worst == "") worst = "first at " + p.ToString("F2");
                }
            lines.Add("BLD-1 department store: " + n + " footprint samples; " + string.Join(", ", counts.Select(kv => "class " + kv.Key + " x" + kv.Value)) + (worst != "" ? "; " + worst : ""));
            // what lies just outside the east and west walls and in front (the pavement)
            foreach (var (name, lp) in new[] { ("east of the east wall", new Vector3(16.2f, 0, -6f)), ("west of the west wall", new Vector3(-16.2f, 0, -6f)), ("front pavement", new Vector3(0, 0, 2f)), ("behind", new Vector3(0, 0, -18.6f)) })
                lines.Add("surface " + name + ": class " + SidneySurface.ClassAt(building.TransformPoint(lp)));
        }

        static void Shot(Camera cam, string name, Vector3 at, Vector3 look, float fov = 55, bool top = false)
        {
            cam.transform.position = at; cam.fieldOfView = fov;
            if (top) cam.transform.rotation = Quaternion.LookRotation(Vector3.down, (look - at).sqrMagnitude > 0 ? Vector3.forward : Vector3.forward); else cam.transform.LookAt(look);
            int W = 1600, H = 900;
            var rt = new RenderTexture(W, H, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 }; cam.targetTexture = rt; cam.Render();
            RenderTexture.active = rt; var tex = new Texture2D(W, H, TextureFormat.RGB24, false); tex.ReadPixels(new Rect(0, 0, W, H), 0, 0); tex.Apply();
            File.WriteAllBytes(Out + "/" + name + ".png", tex.EncodeToPNG());
            RenderTexture.active = null; cam.targetTexture = null; UnityEngine.Object.DestroyImmediate(rt); UnityEngine.Object.DestroyImmediate(tex);
        }

        /// <summary>Flood-fill a 0.25 m grid of the floor with the player's capsule (radius 0.3, height 1.7), from the arrival point;
        /// report how many cells are free and which interaction points were reached.</summary>
        static void Walkability(Transform room, List<string> lines)
        {
            Physics.SyncTransforms();
            var arrive = room.Find("Arrive"); var F = room.localToWorldMatrix;
            const float step = 0.25f, hw = 15f, hd = 11f; int nx = (int)(2 * hw / step), nz = (int)(2 * hd / step);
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
            // an ASCII map of the floor (# blocked, . reachable, o free but cut off, letters: the shop points)
            var map = new char[nz, nx];
            for (int i = 0; i < nx; i++) for (int j = 0; j < nz; j++) map[j, i] = !free[i, j] ? '#' : seen[i, j] ? '.' : 'o';
            foreach (var it in room.GetComponentsInChildren<SidInteractable>(true))
            {
                var l = inv.MultiplyPoint3x4(it.seat ? it.seat.position : it.transform.position);
                int cx = (int)((l.x + hw) / step), cz = (int)((l.z + hd) / step); bool ok = false; float rr = Mathf.Max(it.radius, 0.8f);
                for (int i = Mathf.Max(0, cx - 10); i <= Mathf.Min(nx - 1, cx + 10) && !ok; i++)
                    for (int j = Mathf.Max(0, cz - 10); j <= Mathf.Min(nz - 1, cz + 10) && !ok; j++)
                        if (seen[i, j] && Vector2.Distance(new Vector2(-hw + (i + 0.5f) * step, -hd + (j + 0.5f) * step), new Vector2(l.x, l.z)) <= Mathf.Min(rr, 1.8f)) ok = true;
                lines.Add((ok ? "reachable   " : "UNREACHABLE ") + it.kind + "/" + it.id + " " + it.label + " at u " + (-l.x).ToString("F1") + " db " + (l.z + hd).ToString("F1"));
                if (cx >= 0 && cx < nx && cz >= 0 && cz < nz) map[cz, cx] = it.kind == SidKind.DepartmentStore ? char.ToUpperInvariant(it.id[0]) : 'D';
            }
            var rows = new List<string>();
            for (int j = nz - 1; j >= 0; j -= 2) { var sb = new System.Text.StringBuilder(); for (int i = nx - 1; i >= 0; i--) sb.Append(map[j, i]); rows.Add(sb.ToString()); }
            File.WriteAllLines(Out + "/../walk-map.txt", rows);
        }
    }
}
