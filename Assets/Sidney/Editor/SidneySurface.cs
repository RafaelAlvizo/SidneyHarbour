using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEditor;
using SidneyHarbor.Game;

namespace SidneyHarbor.EditorTools
{
    /// <summary>v0.7 street surface: a clean new layer of road, kerbs and pavement laid over the old town
    /// ground (planned by Tools/art_scripts/town/plan_surface.py into Town/Generated/surface_plan.bytes).
    /// Roads sit a little lower than raised kerbs and pavements so it's always clear what is street and
    /// what is sidewalk; the old raised parking lots become paved plazas; holes in the old road mesh are
    /// covered; and the Beacon roundabout gets a proper round island with a ring road all the way round.</summary>
    public static class SidneySurface
    {
        public const byte None = 0, Road = 1, Kerb = 2, Pave = 3, Round = 4;
        public const float RoadY = 0.06f, KerbY = 0.19f, PaveY = 0.18f;
        public static readonly Vector3 RbCenter = new Vector3(-26, 0, 0);
        public const float RbIsland = 4.6f, RbRoad = 10.6f, RbKerb = 10.9f, RbZone = 12.75f, RbOuter = 13.0f;
        public static List<string> Log = new List<string>();

        static byte[] plan; static float x0, z0, res; static int nx, nz;

        public static bool Load()
        {
            if (plan != null) return true;
            var path = "Assets/Sidney/Town/Generated/surface_plan.bytes";
            if (!File.Exists(path)) { Log.Add("surface plan missing"); return false; }
            var b = File.ReadAllBytes(path);
            if (b.Length < 24 || b[0] != 'S' || b[1] != 'U') { Log.Add("surface plan bad header"); return false; }
            x0 = BitConverter.ToSingle(b, 4); z0 = BitConverter.ToSingle(b, 8); res = BitConverter.ToSingle(b, 12);
            nx = BitConverter.ToInt32(b, 16); nz = BitConverter.ToInt32(b, 20);
            plan = new byte[nx * nz]; Array.Copy(b, 24, plan, 0, plan.Length);
            return true;
        }

        static byte At(int i, int j) => i < 0 || j < 0 || i >= nx || j >= nz ? None : plan[j * nx + i];
        /// <summary>Surface class under a world point (the roundabout is answered analytically).</summary>
        public static byte ClassAt(Vector3 p)
        {
            if (!Load()) return None;
            float r = Vector2.Distance(new Vector2(p.x, p.z), new Vector2(RbCenter.x, RbCenter.z));
            if (r < RbZone)
            {
                if (r < RbIsland) return Kerb;          // the island counts as 'not road, not pavement'
                if (r < RbRoad || OutsideIsRoad(Mathf.Atan2(p.z - RbCenter.z, p.x - RbCenter.x))) return Road;
                return r < RbKerb ? Kerb : Pave;
            }
            return At(Mathf.FloorToInt((p.x - x0) / res), Mathf.FloorToInt((p.z - z0) / res));
        }
        public static bool IsRoad(Vector3 p) { var c = ClassAt(p); return c == Road || c == Kerb && !InIsland(p); }
        public static bool InIsland(Vector3 p) => Vector2.Distance(new Vector2(p.x, p.z), new Vector2(RbCenter.x, RbCenter.z)) < RbIsland;
        /// <summary>Top of the new surface at a point, or NaN where the old ground shows.</summary>
        public static float Top(Vector3 p)
        {
            switch (ClassAt(p)) { case Road: return RoadY; case Kerb: return InIsland(p) ? float.NaN : KerbY; case Pave: return PaveY; default: return float.NaN; }
        }
        static bool OutsideIsRoad(float a)
        {
            var q = RbCenter + new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * (RbZone + 0.6f);
            var c = At(Mathf.FloorToInt((q.x - x0) / res), Mathf.FloorToInt((q.z - z0) / res));
            return c == Road || c == Kerb;
        }

        // ------------------------------------------------------------ mesh building
        class Builder
        {
            public readonly List<Vector3> v = new List<Vector3>(); public readonly List<Vector3> n = new List<Vector3>();
            public readonly List<Vector2> uv = new List<Vector2>(); public readonly List<Color> c = new List<Color>(); public readonly List<int> t = new List<int>();
            public Color tint = Color.white;
            public void Quad(Vector3 a, Vector3 b, Vector3 cc, Vector3 d, Vector3 normal, bool wall = false)
            {
                int i = v.Count;
                foreach (var p in new[] { a, b, cc, d })
                {
                    v.Add(p); n.Add(normal); c.Add(tint);
                    uv.Add(wall ? new Vector2((p.x + p.z) * 0.5f, p.y * 0.5f) : new Vector2(p.x * 0.25f, p.z * 0.25f));
                }
                // wind so the face looks along +normal
                var cr = Vector3.Cross(b - a, cc - a);
                if (Vector3.Dot(cr, normal) >= 0) t.AddRange(new[] { i, i + 1, i + 2, i, i + 2, i + 3 });
                else t.AddRange(new[] { i, i + 2, i + 1, i, i + 3, i + 2 });
            }
            public Mesh ToMesh(string name)
            {
                var m = new Mesh { name = name, indexFormat = IndexFormat.UInt32 };
                m.SetVertices(v); m.SetNormals(n); m.SetUVs(0, uv); m.SetColors(c); m.SetTriangles(t, 0);
                m.RecalculateTangents(); m.RecalculateBounds();
                return m;
            }
        }

        static float Height(byte c) => c == Road ? RoadY : c == Kerb ? KerbY : c == Pave ? PaveY : -0.06f;

        public static void Build(Transform root)
        {
            Log.Clear();
            if (!Load()) return;
            var parent = new GameObject("Street surface").transform; parent.SetParent(root);
            Directory.CreateDirectory("Assets/Sidney/Town/Generated/Surface");
            foreach (var f in Directory.GetFiles("Assets/Sidney/Town/Generated/Surface", "*.asset")) AssetDatabase.DeleteAsset(f.Replace('\\', '/'));
            var mats = new Dictionary<byte, Material> { [Road] = Mat("M_StreetRoad"), [Kerb] = Mat("M_StreetKerb"), [Pave] = Mat("M_StreetPave") };
            const int Tile = 256;          // 64 m tiles: culling + one collider each
            int meshes = 0, quads = 0;
            for (int tj = 0; tj < nz; tj += Tile)
                for (int ti = 0; ti < nx; ti += Tile)
                    foreach (var cls in new[] { Road, Kerb, Pave })
                    {
                        var b = new Builder();
                        quads += Greedy(b, cls, ti, tj, Math.Min(ti + Tile, nx), Math.Min(tj + Tile, nz));
                        if (b.t.Count == 0) continue;
                        var mesh = b.ToMesh("Surface_" + cls + "_" + ti + "_" + tj);
                        AssetDatabase.CreateAsset(mesh, "Assets/Sidney/Town/Generated/Surface/" + mesh.name + ".asset");
                        Add(parent, mesh, mats[cls]);
                        meshes++;
                    }
            Roundabout(parent, mats);
            LaneLines(parent);
            Log.Add("surface meshes " + meshes + " quads " + quads);
        }

        static Material Mat(string name)
        {
            // cozy toy palette: soft blue-grey road, pale stone kerbs, warm cream pavers (matches the references)
            string path = SidneyMaterials.Folder + "/" + name + ".mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!m) { m = new Material(Shader.Find("Sidney/Lit")); AssetDatabase.CreateAsset(m, path); }
            m.shader = Shader.Find("Sidney/Lit");
            string tex = name == "M_StreetRoad" ? "T_Asphalt_D" : name == "M_StreetKerb" ? "T_ConcreteSmooth_D" : "T_Cobble_D";
            string nrm = name == "M_StreetRoad" ? "T_Asphalt_N" : name == "M_StreetKerb" ? "T_ConcreteSmooth_N" : "T_Cobble_N";
            m.SetTexture("_MainTex", SidneyMaterials.FindTexture(tex)); m.SetColor("_Color", Color.white);
            var n = SidneyMaterials.FindTexture(nrm); m.SetTexture("_BumpMap", n); m.SetFloat("_BumpScale", n ? 0.6f : 0);
            m.SetFloat("_Glossiness", name == "M_StreetRoad" ? 0.25f : 0.15f); m.SetFloat("_Metallic", 0); m.SetFloat("_AOStrength", 1); m.SetFloat("_Macro", 0);
            string hex = name == "M_StreetRoad" ? "#7C8399" : name == "M_StreetKerb" ? "#F3EEE4" : "#EADCC6";
            ColorUtility.TryParseHtmlString(hex, out var c); c.a = name == "M_StreetRoad" ? 0.88f : 0.8f;
            m.SetColor("_CozyColor", c); m.SetFloat("_Lift", 0.1f); m.SetFloat("_Detail", name == "M_StreetPave" ? 0.45f : 0.25f);
            m.SetFloat("_Sat", 1.15f); m.SetFloat("_Fill", 0.1f); m.SetFloat("_Rim", 0.05f);
            // Update 2.0 rain: road and pavement collect small puddles (SidWeather / Sidney/Lit); the kerbs do not
            m.SetFloat("_Puddles", name == "M_StreetRoad" ? 1f : name == "M_StreetPave" ? .8f : 0f);
            m.enableInstancing = true;
            EditorUtility.SetDirty(m);
            return m;
        }

        static void Add(Transform parent, Mesh mesh, Material mat)
        {
            var go = new GameObject(mesh.name); go.transform.SetParent(parent);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>(); mr.sharedMaterial = mat; mr.shadowCastingMode = ShadowCastingMode.Off; mr.reflectionProbeUsage = ReflectionProbeUsage.Off;
            go.AddComponent<MeshCollider>().sharedMesh = mesh;
            GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.BatchingStatic | StaticEditorFlags.OccludeeStatic);
        }

        /// <summary>Greedy rectangles of one class (top faces) plus the vertical faces wherever a
        /// neighbour sits lower.  Returns the number of top quads.</summary>
        static int Greedy(Builder b, byte cls, int i0, int j0, int i1, int j1)
        {
            float h = Height(cls);
            int w = i1 - i0, hgt = j1 - j0;
            var used = new bool[w * hgt];
            int count = 0;
            for (int j = j0; j < j1; j++)
                for (int i = i0; i < i1; i++)
                {
                    if (used[(j - j0) * w + (i - i0)] || At(i, j) != cls) continue;
                    int ie = i; while (ie + 1 < i1 && At(ie + 1, j) == cls && !used[(j - j0) * w + (ie + 1 - i0)]) ie++;
                    int je = j;
                    while (je + 1 < j1)
                    {
                        bool ok = true;
                        for (int k = i; k <= ie && ok; k++) ok = At(k, je + 1) == cls && !used[(je + 1 - j0) * w + (k - i0)];
                        if (!ok) break; je++;
                    }
                    for (int jj = j; jj <= je; jj++) for (int k = i; k <= ie; k++) used[(jj - j0) * w + (k - i0)] = true;
                    float xa = x0 + i * res, xb = x0 + (ie + 1) * res, za = z0 + j * res, zb = z0 + (je + 1) * res;
                    b.Quad(new Vector3(xa, h, za), new Vector3(xa, h, zb), new Vector3(xb, h, zb), new Vector3(xb, h, za), Vector3.up);
                    count++;
                }
            // side faces: merged runs along each cell edge where the neighbour is lower
            // (a run is broken wherever the neighbour's height changes, so every face reaches exactly down to it)
            float Lower(int i, int j) { float lo = Height(At(i, j)); return lo < h - 0.001f ? lo : float.NaN; }
            for (int j = j0; j < j1; j++)
                foreach (var dj in new[] { -1, 1 })
                {
                    int run = -1; float runLo = 0;
                    for (int i = i0; i <= i1; i++)
                    {
                        float lo = i < i1 && At(i, j) == cls ? Lower(i, j + dj) : float.NaN;
                        bool edge = !float.IsNaN(lo);
                        if (run >= 0 && (!edge || lo != runLo))
                        {
                            float z = z0 + (dj > 0 ? j + 1 : j) * res;
                            b.Quad(new Vector3(x0 + run * res, h, z), new Vector3(x0 + i * res, h, z), new Vector3(x0 + i * res, runLo, z), new Vector3(x0 + run * res, runLo, z), new Vector3(0, 0, dj), true);
                            run = -1;
                        }
                        if (edge && run < 0) { run = i; runLo = lo; }
                    }
                }
            for (int i = i0; i < i1; i++)
                foreach (var di in new[] { -1, 1 })
                {
                    int run = -1; float runLo = 0;
                    for (int j = j0; j <= j1; j++)
                    {
                        float lo = j < j1 && At(i, j) == cls ? Lower(i + di, j) : float.NaN;
                        bool edge = !float.IsNaN(lo);
                        if (run >= 0 && (!edge || lo != runLo))
                        {
                            float x = x0 + (di > 0 ? i + 1 : i) * res;
                            b.Quad(new Vector3(x, h, z0 + run * res), new Vector3(x, h, z0 + j * res), new Vector3(x, runLo, z0 + j * res), new Vector3(x, runLo, z0 + run * res), new Vector3(di, 0, 0), true);
                            run = -1;
                        }
                        if (edge && run < 0) { run = j; runLo = lo; }
                    }
                }
            return count;
        }

        // ------------------------------------------------------------ the roundabout
        static void Roundabout(Transform parent, Dictionary<byte, Material> mats)
        {
            var road = new Builder(); var kerb = new Builder(); var pave = new Builder(); var grass = new Builder();
            const int N = 96;
            var c = RbCenter;
            Vector3 P(float a, float r, float y) => new Vector3(c.x + Mathf.Cos(a) * r, y, c.z + Mathf.Sin(a) * r);
            const float IslandY = 0.3f, MoundY = 0.62f;
            for (int k = 0; k < N; k++)
            {
                float a0 = k * Mathf.PI * 2 / N, a1 = (k + 1) * Mathf.PI * 2 / N, am = (a0 + a1) / 2;
                var outward = new Vector3(Mathf.Cos(am), 0, Mathf.Sin(am));
                // island: stone kerb ring, then grass, then a raised flower mound round the clock
                kerb.Quad(P(a0, RbIsland - 0.35f, KerbY + 0.05f), P(a1, RbIsland - 0.35f, KerbY + 0.05f), P(a1, RbIsland, KerbY + 0.05f), P(a0, RbIsland, KerbY + 0.05f), Vector3.up);
                kerb.Quad(P(a0, RbIsland, KerbY + 0.05f), P(a1, RbIsland, KerbY + 0.05f), P(a1, RbIsland, RoadY), P(a0, RbIsland, RoadY), outward, true);
                grass.Quad(P(a0, RbIsland - 0.35f, IslandY), P(a1, RbIsland - 0.35f, IslandY), P(a1, 2.6f, IslandY), P(a0, 2.6f, IslandY), Vector3.up);
                grass.Quad(P(a0, RbIsland - 0.35f, IslandY), P(a1, RbIsland - 0.35f, IslandY), P(a1, RbIsland - 0.35f, KerbY + 0.05f), P(a0, RbIsland - 0.35f, KerbY + 0.05f), outward, true);
                grass.Quad(P(a0, 2.6f, IslandY), P(a1, 2.6f, IslandY), P(a1, 2.2f, MoundY), P(a0, 2.2f, MoundY), (Vector3.up + outward).normalized);
                grass.Quad(P(a0, 2.2f, MoundY), P(a1, 2.2f, MoundY), P(a1, 0.01f, MoundY + 0.08f), P(a0, 0.01f, MoundY + 0.08f), Vector3.up);
                // ring road
                bool open = OutsideIsRoad(am);
                road.Quad(P(a0, RbIsland, RoadY), P(a1, RbIsland, RoadY), P(a1, open ? RbOuter : RbRoad, RoadY), P(a0, open ? RbOuter : RbRoad, RoadY), Vector3.up);
                if (!open)
                {
                    kerb.Quad(P(a0, RbRoad, KerbY), P(a1, RbRoad, KerbY), P(a1, RbKerb, KerbY), P(a0, RbKerb, KerbY), Vector3.up);
                    kerb.Quad(P(a0, RbRoad, KerbY), P(a1, RbRoad, KerbY), P(a1, RbRoad, RoadY), P(a0, RbRoad, RoadY), -outward, true);
                    pave.Quad(P(a0, RbKerb, PaveY), P(a1, RbKerb, PaveY), P(a1, RbOuter, PaveY), P(a0, RbOuter, PaveY), Vector3.up);
                }
            }
            road.tint = Color.white;
            foreach (var (b, m, name) in new[] { (road, mats[Road], "Roundabout road"), (kerb, mats[Kerb], "Roundabout kerbs"), (pave, mats[Pave], "Roundabout pavement"), (grass, SidneyCozyTown.Mat("M_Grass"), "Roundabout island") })
            {
                var mesh = b.ToMesh(name.Replace(" ", "_"));
                AssetDatabase.CreateAsset(mesh, "Assets/Sidney/Town/Generated/Surface/" + mesh.name + ".asset");
                Add(parent, mesh, m);
            }
            Log.Add("roundabout: island r" + RbIsland + ", ring road to r" + RbRoad);
        }

        // ------------------------------------------------------------ lane markings
        /// <summary>Double yellow lines down Beacon Avenue, dashed white centre lines elsewhere (the old
        /// painted lines are under the new road).</summary>
        static void LaneLines(Transform parent)
        {
            SidCozyData.Load();
            var adj = new Dictionary<string, List<string>>();
            foreach (var (a, b) in SidCozyData.Edges)
            {
                if (!adj.ContainsKey(a)) adj[a] = new List<string>(); if (!adj.ContainsKey(b)) adj[b] = new List<string>();
                adj[a].Add(b); adj[b].Add(a);
            }
            var v = new List<Vector3>(); var col = new List<Color>(); var tri = new List<int>();
            void Strip(Vector3 p0, Vector3 p1, float width, Color cl)
            {
                var side = Vector3.Cross(Vector3.up, (p1 - p0).normalized) * width / 2;
                // quality pass: these quads were wound facing down, so back-face culling hid every lane line
                // in town; and 2 cm (not 1.2) above the asphalt keeps them clear of depth fighting further off
                int i = v.Count; float y = RoadY + 0.02f;
                foreach (var p in new[] { p0 - side, p0 + side, p1 + side, p1 - side }) { v.Add(new Vector3(p.x, y, p.z)); col.Add(cl); }
                tri.AddRange(new[] { i, i + 2, i + 1, i, i + 3, i + 2 });
            }
            var yellow = SidUI.Hex("#F6C945"); var white = SidUI.Hex("#F7F4EC");
            int n = 0;
            foreach (var (a, b) in SidCozyData.Edges)
            {
                var pa = SidCozyData.Nodes[a]; var pb = SidCozyData.Nodes[b]; var dir = (pb - pa).normalized; float L = Vector3.Distance(pa, pb);
                float sa = SidTraffic.CrosswalkStart(SidTraffic.CrossHalf(a, -dir, adj)) + SidTraffic.CrosswalkWidth + 1.5f;
                float sb = SidTraffic.CrosswalkStart(SidTraffic.CrossHalf(b, dir, adj)) + SidTraffic.CrosswalkWidth + 1.5f;
                if (adj[b].Count <= 1 && (pb - RbCenter).magnitude < 20) sb = (pb - RbCenter).magnitude > RbRoad ? 0 : RbRoad - (pb - RbCenter).magnitude + 1.5f;
                if (L - sa - sb < 2) continue;
                var side = Vector3.Cross(Vector3.up, dir);
                bool beacon = Mathf.Abs(pa.z) < 0.5f && Mathf.Abs(pb.z) < 0.5f;
                if (beacon) { Strip(pa + dir * sa + side * 0.13f, pb - dir * sb + side * 0.13f, 0.12f, yellow); Strip(pa + dir * sa - side * 0.13f, pb - dir * sb - side * 0.13f, 0.12f, yellow); }
                else for (float d = sa; d + 2.4f < L - sb; d += 5f) Strip(pa + dir * d, pa + dir * (d + 2.4f), 0.14f, white);
                n++;
            }
            var mesh = new Mesh { name = "Lane_lines", indexFormat = IndexFormat.UInt32 };
            mesh.SetVertices(v); mesh.SetColors(col); mesh.SetTriangles(tri, 0); mesh.SetUVs(0, v.Select(q => new Vector2(q.x, q.z)).ToList());
            mesh.RecalculateNormals(); mesh.RecalculateBounds();
            AssetDatabase.CreateAsset(mesh, "Assets/Sidney/Town/Generated/Surface/Lane_lines.asset");
            var go = new GameObject("Lane lines"); go.transform.SetParent(parent);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>(); mr.sharedMaterial = SidneyCozyTown.ToyMat("M_Zebra", Color.white); mr.shadowCastingMode = ShadowCastingMode.Off;
            Log.Add("lane lines on " + n + " street legs");
        }

        // ------------------------------------------------------------ helpers for the other passes
        /// <summary>Lift props that were authored on the old ground up onto the new surface.</summary>
        public static int LiftOntoSurface(params Transform[] roots)
        {
            int n = 0;
            foreach (var root in roots)
            {
                if (!root) continue;
                foreach (Transform t in root)
                {
                    float top = Top(t.position);
                    if (float.IsNaN(top)) continue;
                    var p = t.position;
                    if (p.y < top - 0.001f && p.y > top - 0.35f) { p.y = top; t.position = p; n++; }
                }
            }
            return n;
        }
    }
}
