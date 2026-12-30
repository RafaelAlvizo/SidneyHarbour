using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Rendering;
using UnityEditor;
using SidneyHarbor.Game;

namespace SidneyHarbor.EditorTools
{
    /// <summary>v0.9 "Lived-in" pass, run at the end of the scene build (before the navmesh):
    /// · real collision for the old town blocks and the storybook kit (no more walking into walls, porches, the bandshell);
    /// · front paths kept clear (the cottage flower bed no longer blocks the porch steps), a furnished porch and cosier cottage;
    /// · taxi-stand benches moved off the road and turned to face it; beach driftwood / rocks / boats settled onto the sand;
    /// · proper shop interiors (walls, ceilings, lights, trade-specific displays) instead of neighbouring facades;
    /// · three new places behind doors (the Restaurant & Bar, SidneyRestaurant.cs, in place of Golden Lantern Kitchen;
    ///   Harbour Homes Realty, Saanich Motors);
    /// · tall apartment blocks you can enter: a lobby, then the lift up to the roof garden, with residents up there;
    /// · seats know how high they are, so people sit on them instead of in them.</summary>
    public static partial class SidneyPolish
    {
        public static List<string> Log = new List<string>();
        const string GenDir = "Assets/Sidney/Town/Generated/Polish";
        const string PropDir = "Assets/Sidney/Props/";
        static readonly int GroundMask = ~((1 << 2) | (1 << 4) | (1 << 8));
        const int TempLayer = 31;
        static int meshCount;
        static Material toy, glow, sky, glass;
        static Font signFont; static Material signMat;
        static System.Random rng;

        static GameObject Prop(string id) => AssetDatabase.LoadAssetAtPath<GameObject>(PropDir + id + ".fbx");

        public static void Run(Transform gameRoot, Transform shopRoot, Vector3 homeDoor)
        {
            Log.Clear(); meshCount = 0; rng = new System.Random(909);
            if (AssetDatabase.IsValidFolder(GenDir)) AssetDatabase.DeleteAsset(GenDir);
            if (AssetDatabase.IsValidFolder(InteriorDir)) AssetDatabase.DeleteAsset(InteriorDir);      // the in-place interior pass's meshes
            Directory.CreateDirectory(GenDir);
            AssetDatabase.Refresh();
            toy = SidneyCozyTown.ToyMat("M_InteriorToy", Color.white);
            glow = SidneyCozyTown.StdMat("M_InteriorGlow", SidUI.Hex("#FFF3D6"), new Color(2.4f, 1.9f, 1.2f));
            sky = SidneyCozyTown.StdMat("M_WindowDaylight", SidUI.Hex("#CFE8F6"), new Color(0.75f, 0.92f, 1.1f));
            glass = SidneyCozyTown.StdMat("M_DisplayGlass", SidUI.Hex("#DDEFF4"), new Color(0.12f, 0.16f, 0.18f));
            signFont = AssetDatabase.LoadAssetAtPath<Font>("Assets/Sidney/Resources/Fonts/Nunito-ExtraBold.ttf");
            Directory.CreateDirectory("Assets/Sidney/Resources/Fx");
            signMat = AssetDatabase.LoadAssetAtPath<Material>("Assets/Sidney/Resources/Fx/M_SignText.mat");
            var signShader = Shader.Find("Sidney/SignText");
            if (signShader) { if (!signMat) { signMat = new Material(signShader); AssetDatabase.CreateAsset(signMat, "Assets/Sidney/Resources/Fx/M_SignText.mat"); } else signMat.shader = signShader; EditorUtility.SetDirty(signMat); }
            MusicNotes();
            MarkerArt();
            var root = new GameObject("Lived-in pass").transform; root.SetParent(gameRoot);
            Physics.SyncTransforms();
            Collision();
            Physics.SyncTransforms();
            Entrances(homeDoor);
            Home(root, homeDoor);
            TaxiStands();
            Beach();
            Physics.SyncTransforms();
            Shops(shopRoot);
            var portals = new GameObject("Rooms behind doors").transform; portals.SetParent(root);
            NewShops(portals);
            Arcade(portals);                // Harbor Arcade (SidneyArcade.cs): on Beacon Avenue, from its shop POI's "venue"
            Cafe(portals);                  // Morning Tide Coffee House (SidneyCafe.cs): in place of Beacon Bakery, from its shop POI's "venue"
            Library(portals);               // Sidney Library (SidneyLibrary.cs): next to Morning Tide, from its shop POI's "venue"
            Stitchery(portals);             // The Stitchery (SidneyStitchery.cs): in place of Coastal Threads, from its shop POI's "venue"
            DeptStore(portals);             // Sidney Harbour Department Store (SidneyDeptStore.cs): on the three lots the town-plan proposal cleared, from its shop POI's "venue"
            Bank(portals);                  // Sidney Harbour Bank (SidneyBank.cs): in place of Woods & Co. and the house beside it, from its shop POI's "venue"
            Theater(portals);               // The Star Theater (SidneyTheater.cs): by the roundabout on Beacon Avenue, from its shop POI's "venue"
            GraceHouse(portals);            // Grace's House (SidneyGraceHouse.cs): Grace Mitchell's home on Needle Street, from the layout's "estate" POI
            Apartments(portals);
            HomeAndCounterMarkers(root, homeDoor);
            Physics.SyncTransforms();
            BenchViews();
            Physics.SyncTransforms();
            SeatHeights();
            Culling();
            AssetDatabase.SaveAssets();
            EditorUtility.UnloadUnusedAssetsImmediate(); GC.Collect();
            foreach (var l in Log) Debug.Log("SIDNEY_POLISH " + l);
        }

        // =====================================================================================================
        // little mesh builder: vertex-coloured boxes, cylinders and spheres merged into one mesh (Sidney/Toy)
        // =====================================================================================================
        public class MB
        {
            public readonly List<Vector3> v = new List<Vector3>(); readonly List<Vector3> n = new List<Vector3>(); readonly List<Color> c = new List<Color>(); readonly List<int> t = new List<int>();
            public int Count => v.Count;
            void Tri(int a, int b, int d) { t.Add(a); t.Add(b); t.Add(d); }
            public void Box(Vector3 center, Vector3 size, Color col, Quaternion? rot = null)
            {
                var q = rot ?? Quaternion.identity; var h = size * 0.5f;
                Vector3[] dirs = { Vector3.right, Vector3.left, Vector3.up, Vector3.down, Vector3.forward, Vector3.back };
                foreach (var d in dirs)
                {
                    var u = Mathf.Abs(d.y) > 0.5f ? Vector3.right : Vector3.up; var w = Vector3.Cross(d, u);
                    var fc = Vector3.Scale(d, h); var uu = Vector3.Scale(u, h); var ww = Vector3.Scale(w, h);
                    int i = v.Count; var nn = q * d;
                    // slight shading per face so boxes read as solid
                    var cc = col * (d.y > 0.5f ? 1.06f : d.y < -0.5f ? 0.8f : Mathf.Abs(d.x) > 0.5f ? 0.93f : 0.98f); cc.a = 1;
                    foreach (var p in new[] { fc - uu - ww, fc + uu - ww, fc + uu + ww, fc - uu + ww }) { v.Add(center + q * p); n.Add(nn); c.Add(cc); }
                    Tri(i, i + 1, i + 2); Tri(i, i + 2, i + 3);
                    // make sure the winding faces outwards
                    var e1 = v[i + 1] - v[i]; var e2 = v[i + 2] - v[i];
                    if (Vector3.Dot(Vector3.Cross(e1, e2), nn) < 0) { int k = t.Count; (t[k - 6 + 1], t[k - 6 + 2]) = (t[k - 6 + 2], t[k - 6 + 1]); (t[k - 3 + 1], t[k - 3 + 2]) = (t[k - 3 + 2], t[k - 3 + 1]); }
                }
            }
            public void Cyl(Vector3 baseCenter, float r, float h, Color col, int seg = 12, Quaternion? rot = null, float rTop = -1)
            {
                var q = rot ?? Quaternion.identity; if (rTop < 0) rTop = r;
                int start = v.Count;
                for (int k = 0; k < seg; k++)
                {
                    float a0 = k * Mathf.PI * 2 / seg, a1 = (k + 1) * Mathf.PI * 2 / seg;
                    var d0 = new Vector3(Mathf.Cos(a0), 0, Mathf.Sin(a0)); var d1 = new Vector3(Mathf.Cos(a1), 0, Mathf.Sin(a1));
                    int i = v.Count;
                    v.Add(baseCenter + q * (d0 * r)); v.Add(baseCenter + q * (d1 * r)); v.Add(baseCenter + q * (d1 * rTop + Vector3.up * h)); v.Add(baseCenter + q * (d0 * rTop + Vector3.up * h));
                    n.Add(q * d0); n.Add(q * d1); n.Add(q * d1); n.Add(q * d0);
                    for (int j = 0; j < 4; j++) c.Add(col * 0.96f);
                    Tri(i, i + 2, i + 1); Tri(i, i + 3, i + 2);
                    // caps
                    int j0 = v.Count;
                    v.Add(baseCenter + q * (Vector3.up * h)); v.Add(baseCenter + q * (d0 * rTop + Vector3.up * h)); v.Add(baseCenter + q * (d1 * rTop + Vector3.up * h));
                    v.Add(baseCenter); v.Add(baseCenter + q * (d1 * r)); v.Add(baseCenter + q * (d0 * r));
                    for (int j = 0; j < 3; j++) { n.Add(q * Vector3.up); c.Add(col * 1.05f); }
                    for (int j = 0; j < 3; j++) { n.Add(q * Vector3.down); c.Add(col * 0.8f); }
                    Tri(j0, j0 + 2, j0 + 1); Tri(j0 + 3, j0 + 5, j0 + 4);
                }
            }
            /// <summary>A flat convex polygon facing <paramref name="normal"/> (a fan from its first corner; every triangle is wound to face it).</summary>
            public void Poly(IList<Vector3> pts, Vector3 normal, Color col)
            {
                int i = v.Count, m = pts.Count; col.a = 1; normal = normal.normalized;
                var cc = col * (normal.y > 0.5f ? 1.06f : normal.y < -0.5f ? 0.8f : 0.96f); cc.a = 1;
                foreach (var p in pts) { v.Add(p); n.Add(normal); c.Add(cc); }
                for (int k = 1; k < m - 1; k++)
                {
                    if (Vector3.Dot(Vector3.Cross(pts[k] - pts[0], pts[k + 1] - pts[0]), normal) >= 0) Tri(i, i + k, i + k + 1);
                    else Tri(i, i + k + 1, i + k);
                }
            }
            /// <summary>A flat polygon facing up: a fan from <paramref name="centre"/> to <paramref name="ring"/> (in increasing angle order, seen from above).</summary>
            public void Fan(Vector3 centre, IList<Vector3> ring, Color col)
            {
                int i = v.Count, m = ring.Count; col.a = 1;
                v.Add(centre); n.Add(Vector3.up); c.Add(col * 1.05f);
                for (int k = 0; k < m; k++) { v.Add(ring[k]); n.Add(Vector3.up); c.Add(col * 1.05f); }
                for (int k = 0; k < m; k++) Tri(i, i + 1 + (k + 1) % m, i + 1 + k);
            }
            public void Sphere(Vector3 center, float r, Color col, int seg = 8, Vector3? scale = null)
            {
                var s = scale ?? Vector3.one; int rings = Mathf.Max(3, seg / 2);
                int start = v.Count;
                for (int y = 0; y <= rings; y++)
                    for (int x = 0; x <= seg; x++)
                    {
                        float th = y * Mathf.PI / rings, ph = x * Mathf.PI * 2 / seg;
                        var d = new Vector3(Mathf.Sin(th) * Mathf.Cos(ph), Mathf.Cos(th), Mathf.Sin(th) * Mathf.Sin(ph));
                        v.Add(center + Vector3.Scale(d * r, s)); n.Add(d); var cc = col * Mathf.Lerp(0.85f, 1.05f, d.y * 0.5f + 0.5f); cc.a = 1; c.Add(cc);
                    }
                for (int y = 0; y < rings; y++)
                    for (int x = 0; x < seg; x++)
                    {
                        int a = start + y * (seg + 1) + x, b = a + seg + 1;
                        Tri(a, a + 1, b); Tri(a + 1, b + 1, b);
                    }
            }
            readonly Dictionary<int, Vector2> uv = new Dictionary<int, Vector2>();
            /// <summary>A picture (a part of the material's texture) on a rectangle: seen from the front, <paramref name="right"/>
            /// and <paramref name="up"/> run from its middle to its right and top edges.</summary>
            public void Picture(Vector3 centre, Vector3 right, Vector3 up, Rect part)
            {
                int i = v.Count; var normal = Vector3.Cross(up, right).normalized;
                foreach (var (x, y) in new[] { (-1, -1), (-1, 1), (1, 1), (1, -1) })
                {
                    uv[v.Count] = new Vector2(x < 0 ? part.xMin : part.xMax, y < 0 ? part.yMin : part.yMax);
                    v.Add(centre + right * x + up * y); n.Add(normal); c.Add(Color.white);
                }
                Tri(i, i + 1, i + 2); Tri(i, i + 2, i + 3);
            }
            public Mesh Build(string name)
            {
                var m = new Mesh { name = name, indexFormat = IndexFormat.UInt32 };
                m.SetVertices(v); m.SetNormals(n); m.SetColors(c); m.SetTriangles(t, 0);
                m.SetUVs(0, v.Select((p, i) => uv.TryGetValue(i, out var at) ? at : new Vector2(p.x, p.z)).ToList());
                m.RecalculateBounds();
                return m;
            }
        }

        static GameObject Emit(MB mb, string name, Transform parent, Matrix4x4 frame, Material mat = null, bool shadows = true)
        {
            if (mb.Count == 0) return null;
            var go = Reuse(parent, name); if (!go) go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.SetPositionAndRotation(frame.GetColumn(3), frame.rotation);
            var mesh = mb.Build(name);
            string path = emitDir + "/" + (meshCount++) + "_" + San(name) + ".asset";
            // the in-place pass refills its earlier mesh at the same path, so a rerun keeps the same asset
            var earlier = emitDir == GenDir ? null : AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (earlier) { EditorUtility.CopySerialized(mesh, earlier); earlier.name = Path.GetFileNameWithoutExtension(path); EditorUtility.SetDirty(earlier); UnityEngine.Object.DestroyImmediate(mesh); mesh = earlier; }
            else AssetDatabase.CreateAsset(mesh, path);
            var mf = go.GetComponent<MeshFilter>(); if (!mf) mf = go.AddComponent<MeshFilter>();
            mf.sharedMesh = mesh;
            var mr = go.GetComponent<MeshRenderer>(); if (!mr) mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat ? mat : toy;
            mr.shadowCastingMode = shadows ? ShadowCastingMode.On : ShadowCastingMode.Off; mr.reflectionProbeUsage = ReflectionProbeUsage.Off;
            GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.BatchingStatic | StaticEditorFlags.OccludeeStatic);
            return go;
        }
        static string San(string s) => new string(s.Where(ch => char.IsLetterOrDigit(ch) || ch == '_').ToArray());
        static Color H(string hex) => SidUI.Hex(hex);

        static void Wall(Transform parent, Matrix4x4 frame, Vector3 center, Vector3 size, string name = "Wall")
        {
            var g = Reuse(parent, name); if (!g) g = new GameObject(name);
            g.transform.SetParent(parent, false);
            g.transform.SetPositionAndRotation(frame.MultiplyPoint3x4(center), frame.rotation);
            var b = g.GetComponent<BoxCollider>(); if (!b) b = g.AddComponent<BoxCollider>();
            b.size = size; b.enabled = true;
        }

        static GameObject Put(string id, Transform parent, Vector3 pos, float yaw, bool collider = true, float scale = 1)
        {
            var pf = Prop(id); if (!pf) { Log.Add("missing prop " + id); return null; }
            var go = (GameObject)PrefabUtility.InstantiatePrefab(pf); go.transform.SetParent(parent);
            go.transform.position = pos; go.transform.rotation = Quaternion.Euler(0, yaw, 0); go.transform.localScale = Vector3.one * scale;
            foreach (var r in go.GetComponentsInChildren<MeshRenderer>()) r.reflectionProbeUsage = ReflectionProbeUsage.Off;
            if (collider)
            {
                var b = new Bounds(pos, Vector3.zero); foreach (var r in go.GetComponentsInChildren<Renderer>()) b.Encapsulate(r.bounds);
                var bc = go.AddComponent<BoxCollider>(); bc.center = go.transform.InverseTransformPoint(b.center);
                var s = go.transform.InverseTransformVector(b.size); bc.size = new Vector3(Mathf.Abs(s.x), Mathf.Abs(s.y), Mathf.Abs(s.z));
            }
            foreach (var t in go.GetComponentsInChildren<Transform>(true)) GameObjectUtility.SetStaticEditorFlags(t.gameObject, StaticEditorFlags.BatchingStatic | StaticEditorFlags.OccludeeStatic);
            return go;
        }

        /// <summary>A seat on a prop: <paramref name="local"/> is the seat centre at floor level in the prop's space, yaw its facing.</summary>
        public static SidInteractable Seat(Transform parent, Vector3 local, float yaw, string label = "Bench", float top = 0.47f)
        {
            var sp = new GameObject("SeatPoint").transform; sp.SetParent(parent, false); sp.localPosition = local; sp.localRotation = Quaternion.Euler(0, yaw, 0);
            var g = new GameObject("Seat"); g.transform.SetParent(parent, false); g.transform.localPosition = local + Quaternion.Euler(0, yaw, 0) * Vector3.forward * 0.45f;
            var it = g.AddComponent<SidInteractable>(); it.kind = SidKind.Seat; it.id = "seat"; it.label = label; it.verb = "Sit"; it.radius = 1.3f; it.seat = sp; it.seatTop = top;
            return it;
        }

        static SidInteractable Door(Transform parent, Vector3 pos, string label, string verb, Transform target, bool interior, float radius = 2.0f)
        {
            var g = new GameObject("Door " + label); g.transform.SetParent(parent, false); g.transform.position = pos;
            var it = g.AddComponent<SidInteractable>(); it.kind = SidKind.Door; it.id = "door"; it.label = label; it.verb = verb; it.radius = radius; it.target = target; it.interior = interior;
            return it;
        }
        static Transform Spot(Transform parent, string name, Vector3 pos, float yaw)
        {
            var t = new GameObject(name).transform; t.SetParent(parent, false); t.position = pos; t.rotation = Quaternion.Euler(0, yaw, 0); return t;
        }

        static GameObject Sign(Transform parent, string text, Vector3 pos, Quaternion rot, float height, Color ink, Color board, float boardW = -1, float boardH = -1)
        {
            var root = new GameObject("Sign " + text); root.transform.SetParent(parent, false); root.transform.SetPositionAndRotation(pos, rot);
            if (boardW < 0) boardW = text.Length * height * 0.62f + height * 1.2f;
            if (boardH < 0) boardH = height * 1.9f;
            var mb = new MB();
            mb.Box(new Vector3(0, 0, 0.04f), new Vector3(boardW, boardH, 0.06f), board);
            mb.Box(new Vector3(0, 0, 0.07f), new Vector3(boardW + 0.1f, boardH + 0.1f, 0.03f), board * 0.7f);
            Emit(mb, "Board", root.transform, Matrix4x4.TRS(pos, rot, Vector3.one));
            if (signFont)
                foreach (var back in new[] { false, true })
                {
                    // lettering on both faces, so it reads the right way round from either side
                    var tg = new GameObject("Text"); tg.transform.SetParent(root.transform, false);
                    tg.transform.localPosition = new Vector3(0, 0, back ? 0.105f : -0.005f); tg.transform.localRotation = Quaternion.Euler(0, back ? 180 : 0, 0);
                    var tm = tg.AddComponent<TextMesh>(); tm.text = text; tm.font = signFont; tm.fontSize = 96; tm.characterSize = height / 9.6f;
                    tm.anchor = TextAnchor.MiddleCenter; tm.alignment = TextAlignment.Center; tm.color = ink;
                    var mr = tg.GetComponent<MeshRenderer>(); mr.sharedMaterial = signFont.material; mr.shadowCastingMode = ShadowCastingMode.Off;
                    tg.AddComponent<SidSignText>();          // swaps in the depth-tested sign material at runtime
                }
            return root;
        }

        static void PointLight(Transform parent, Vector3 pos, float range, float intensity, Color col)
        {
            var g = new GameObject("Light"); g.transform.SetParent(parent, false); g.transform.position = pos;
            var l = g.AddComponent<Light>(); l.type = LightType.Point; l.range = range; l.intensity = intensity; l.color = col; l.shadows = LightShadows.None;
        }

        // =====================================================================================================
        // music-note sprite for dancing (Resources/Fx/M_MusicNotes)
        // =====================================================================================================
        static void MusicNotes()
        {
            const int S = 64;
            var tex = new Texture2D(S, S, TextureFormat.RGBA32, false);
            var px = new Color32[S * S];
            float Disc(float x, float y, float cx, float cy, float rx, float ry, float rot)
            {
                float dx = x - cx, dy = y - cy; float c = Mathf.Cos(rot), s = Mathf.Sin(rot);
                float u = (dx * c + dy * s) / rx, w = (-dx * s + dy * c) / ry; return 1 - Mathf.Sqrt(u * u + w * w);
            }
            for (int y = 0; y < S; y++)
                for (int x = 0; x < S; x++)
                {
                    float a = 0;
                    // two beamed eighth notes: heads, stems and the beam
                    a = Mathf.Max(a, Mathf.Clamp01(Disc(x, y, 18, 15, 9, 6.5f, 0.45f) * 6));
                    a = Mathf.Max(a, Mathf.Clamp01(Disc(x, y, 44, 21, 9, 6.5f, 0.45f) * 6));
                    if (x >= 24 && x <= 27 && y >= 15 && y <= 54) a = 1;
                    if (x >= 50 && x <= 53 && y >= 21 && y <= 58) a = 1;
                    float beamY = 50 + (x - 24) * (6f / 29f);
                    if (x >= 24 && x <= 53 && y >= beamY && y <= beamY + 6) a = 1;
                    px[y * S + x] = new Color32(255, 255, 255, (byte)(a * 255));
                }
            tex.SetPixels32(px); tex.Apply();
            Directory.CreateDirectory("Assets/Sidney/Resources/Fx");
            File.WriteAllBytes("Assets/Sidney/Resources/Fx/T_MusicNotes.png", tex.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(tex);
            AssetDatabase.ImportAsset("Assets/Sidney/Resources/Fx/T_MusicNotes.png");
            var imp = (TextureImporter)AssetImporter.GetAtPath("Assets/Sidney/Resources/Fx/T_MusicNotes.png");
            if (imp) { imp.alphaIsTransparency = true; imp.mipmapEnabled = true; imp.wrapMode = TextureWrapMode.Clamp; imp.SaveAndReimport(); }
            const string mp = "Assets/Sidney/Resources/Fx/M_MusicNotes.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(mp);
            var sh = Shader.Find("Particles/Standard Unlit") ?? Shader.Find("Legacy Shaders/Particles/Alpha Blended");
            if (!m) { m = new Material(sh); AssetDatabase.CreateAsset(m, mp); } else m.shader = sh;
            m.SetTexture("_MainTex", AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Sidney/Resources/Fx/T_MusicNotes.png"));
            if (m.HasProperty("_Mode")) m.SetFloat("_Mode", 2);        // fade
            m.SetOverrideTag("RenderType", "Transparent");
            m.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha); m.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha); m.SetInt("_ZWrite", 0);
            m.EnableKeyword("_ALPHABLEND_ON"); m.renderQueue = 3000;
            EditorUtility.SetDirty(m);
            Log.Add("music notes material " + (sh ? sh.name : "none"));
        }

        // =====================================================================================================
        // collision
        // =====================================================================================================
        static void Collision()
        {
            int chunk = 0, kit = 0, props = 0;
            var town = SidneyTownBuilder.Root;
            // the old town blocks (shops, bandshell, wharf sheds...): exact mesh collision on top of the coarse boxes
            foreach (var mf in town.GetComponentsInChildren<MeshFilter>(true).Where(m => m.name.StartsWith("Buildings_")))
            {
                if (!mf.sharedMesh || mf.GetComponent<Collider>()) continue;
                if (!Enumerable.Range(0, mf.sharedMesh.subMeshCount).Any(i => mf.sharedMesh.GetIndexCount(i) >= 3)) continue;
                var mc = mf.gameObject.AddComponent<MeshCollider>(); mc.sharedMesh = mf.sharedMesh; chunk++;
            }
            // the storybook kit: porches, steps, balconies and the walkable roof gardens instead of a plain box
            foreach (var parentName in new[] { "Storybook buildings", "Cozy buildings" })
            {
                var parent = town.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == parentName); if (!parent) continue;
                foreach (Transform b in parent)
                {
                    var box = b.GetComponent<BoxCollider>();
                    var mfs = b.GetComponentsInChildren<MeshFilter>(true).Where(m => m.sharedMesh && Enumerable.Range(0, m.sharedMesh.subMeshCount).Any(i => m.sharedMesh.GetIndexCount(i) >= 3)
                        && m.name != SidHouseGrounding.ApproachName).ToList();     // (a named house's front path and driveway: flat ground, never a wall)
                    if (mfs.Count == 0) continue;
                    // Update 2.0: a collision copy without flower boxes and lantern glass (no snagging on window boxes, a third fewer triangles)
                    foreach (var mf in mfs) { var mc = mf.gameObject.AddComponent<MeshCollider>(); mc.sharedMesh = SidneyMeshRepair.CollisionMesh(mf); }
                    // keep a slimmer box inside the walls so nobody can slip through a gap in the shell
                    if (box) { var s = box.size; box.size = new Vector3(Mathf.Max(1, s.x - 1.2f), s.y * 0.6f, Mathf.Max(1, s.z - 1.2f)); box.center = new Vector3(box.center.x, box.size.y / 2, box.center.z); }     // well below any roof deck
                    kit++;
                }
            }
            // props that had none
            foreach (Transform p in SidneyTownBuilder.PropsRoot)
            {
                if (p.GetComponent<Collider>()) continue;
                if (p.name.StartsWith("flowerbed_long")) { var b = p.gameObject.AddComponent<BoxCollider>(); var bb = LocalBounds(p); b.center = new Vector3(bb.center.x, 0.25f, bb.center.z); b.size = new Vector3(bb.size.x - 0.1f, 0.5f, bb.size.z - 0.1f); props++; }
                else if (p.name.StartsWith("flowerbed_round")) { var c = p.gameObject.AddComponent<CapsuleCollider>(); var bb = LocalBounds(p); c.radius = Mathf.Min(bb.extents.x, bb.extents.z) * 0.9f; c.height = 0.5f; c.center = new Vector3(0, 0.25f, 0); props++; }
                else if (p.name.StartsWith("mailbox") || p.name.StartsWith("a_board") || p.name.StartsWith("bollard") || p.name.StartsWith("life_ring")) { var c = p.gameObject.AddComponent<CapsuleCollider>(); c.radius = 0.18f; c.height = 1.2f; c.center = new Vector3(0, 0.6f, 0); props++; }
                else if (p.name.StartsWith("driftwood") || p.name.StartsWith("boulder") || p.name.StartsWith("picnic")) { var b = p.gameObject.AddComponent<BoxCollider>(); var bb = LocalBounds(p); b.center = bb.center; b.size = bb.size * 0.9f; props++; }
            }
            Log.Add("collision: old blocks " + chunk + " mesh colliders, kit buildings " + kit + ", props " + props);
        }

        static Bounds LocalBounds(Transform t)
        {
            var b = new Bounds(); bool first = true;
            foreach (var mf in t.GetComponentsInChildren<MeshFilter>(true))
            {
                if (!mf.sharedMesh) continue;
                var mb = mf.sharedMesh.bounds;
                for (int i = 0; i < 8; i++)
                {
                    var corner = mb.center + Vector3.Scale(mb.extents, new Vector3((i & 1) * 2 - 1, ((i >> 1) & 1) * 2 - 1, ((i >> 2) & 1) * 2 - 1));
                    var p = t.InverseTransformPoint(mf.transform.TransformPoint(corner));
                    if (first) { b = new Bounds(p, Vector3.zero); first = false; } else b.Encapsulate(p);
                }
            }
            return b;
        }

        // =====================================================================================================
        // front paths: nothing planted across a front door
        // =====================================================================================================
        struct Lane { public Vector3 a, b; public float half; }
        static readonly string[] Clearable = { "flowerbed", "shrub", "hedge", "planter", "garden_tree", "tree_", "furn_birdbath", "furn_garden_bench", "bench", "boulder", "flower_clump", "picnic" };

        static void Entrances(Vector3 homeDoor)
        {
            var lanes = new List<Lane>();
            // the cottage: porch steps straight down to the gate
            lanes.Add(new Lane { a = homeDoor + Vector3.back * 0.3f, b = homeDoor + Vector3.forward * 7.5f, half = 1.15f });
            // every storybook house and cottage: a path from the porch to the pavement
            var town = SidneyTownBuilder.Root;
            foreach (var parentName in new[] { "Storybook buildings", "Cozy buildings" })
            {
                var parent = town.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == parentName); if (!parent) continue;
                foreach (Transform b in parent)
                {
                    if (!(b.name.StartsWith("cozy_house") || b.name.StartsWith("cozy_cottage") || b.name.StartsWith("cozy_npc") || b.name.StartsWith("cozy_shop") || b.name.StartsWith("cozy_arcade") || b.name.StartsWith("cozy_restaurant") || b.name.StartsWith("cozy_apartment"))) continue;
                    var f = b.forward; f.y = 0; f.Normalize();
                    // (cozy_npc: the neighbour homes on the old storefront lots off Beacon Avenue, SidneyNeighbourHomes)
                    bool home = b.name.StartsWith("cozy_house") || b.name.StartsWith("cozy_cottage") || b.name.StartsWith("cozy_npc");
                    lanes.Add(new Lane { a = b.position + f * 0.2f, b = b.position + f * (home ? 7f : 3.5f), half = home ? 1.1f : 1.6f });
                }
            }
            int removed = 0, trimmed = 0;
            var roots = new[] { SidneyTownBuilder.PropsRoot, GameObject.Find("Garden dressing")?.transform };
            foreach (var root in roots)
            {
                if (!root) continue;
                foreach (Transform t in root.Cast<Transform>().ToList())
                {
                    if (!Clearable.Any(c => t.name.StartsWith(c))) continue;
                    var bb = WorldBounds(t); if (bb.size == Vector3.zero) continue;
                    foreach (var lane in lanes)
                    {
                        if (!LaneHits(lane, bb, t)) continue;
                        if (t.name.StartsWith("flowerbed_long") && Split(t, lane)) trimmed++;
                        else { UnityEngine.Object.DestroyImmediate(t.gameObject); removed++; }
                        break;
                    }
                }
            }
            Log.Add("front paths: " + lanes.Count + " kept clear, removed " + removed + ", flower beds split " + trimmed);
        }

        static Bounds WorldBounds(Transform t)
        {
            var rs = t.GetComponentsInChildren<Renderer>(); if (rs.Length == 0) return new Bounds();
            var b = rs[0].bounds; foreach (var r in rs) b.Encapsulate(r.bounds); return b;
        }

        static bool LaneHits(Lane lane, Bounds bb, Transform t)
        {
            // sample the prop's footprint (in its own frame) against the lane rectangle
            var lb = LocalBounds(t);
            var d = lane.b - lane.a; d.y = 0; float len = d.magnitude; if (len < 0.01f) return false; d /= len;
            var side = Vector3.Cross(Vector3.up, d);
            for (float u = 0; u <= 1.001f; u += 0.125f)
                for (float w = 0; w <= 1.001f; w += 0.25f)
                {
                    var lp = new Vector3(Mathf.Lerp(lb.min.x, lb.max.x, u), 0, Mathf.Lerp(lb.min.z, lb.max.z, w));
                    var p = t.TransformPoint(lp) - lane.a; p.y = 0;
                    float along = Vector3.Dot(p, d), across = Vector3.Dot(p, side);
                    if (along > -0.2f && along < len && Mathf.Abs(across) < lane.half) return true;
                }
            return false;
        }

        /// <summary>Cut a long flower bed in two around the path (each half scaled down along its length).</summary>
        static bool Split(Transform bed, Lane lane)
        {
            var lb = LocalBounds(bed);
            var d = lane.b - lane.a; d.y = 0; d.Normalize(); var side = Vector3.Cross(Vector3.up, d);
            // where along the bed's local X does the lane run?
            var axis = bed.TransformDirection(Vector3.right); axis.y = 0; axis.Normalize();
            if (Mathf.Abs(Vector3.Dot(axis, side)) < 0.5f) return false;              // bed runs along the path: just remove it
            float cx = Vector3.Dot(lane.a - bed.position, axis) / Mathf.Max(0.01f, bed.lossyScale.x);
            float halfLocal = lane.half / Mathf.Max(0.3f, Mathf.Abs(Vector3.Dot(axis, side))) / Mathf.Max(0.01f, bed.lossyScale.x);
            var pieces = new List<(float a, float b)> { (lb.min.x, cx - halfLocal - 0.1f), (cx + halfLocal + 0.1f, lb.max.x) };
            var prefab = PrefabUtility.GetCorrespondingObjectFromSource(bed.gameObject);
            int made = 0;
            foreach (var (a, b) in pieces)
            {
                float len = b - a; if (len < 1.4f || !prefab) continue;
                var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab); go.transform.SetParent(bed.parent); go.name = bed.name;
                float s = len / lb.size.x;
                go.transform.rotation = bed.rotation;
                go.transform.localScale = new Vector3(bed.localScale.x * s, bed.localScale.y, bed.localScale.z);
                go.transform.position = bed.TransformPoint(new Vector3(a - lb.min.x * s, 0, 0));
                var col = go.AddComponent<BoxCollider>(); col.center = new Vector3(lb.center.x, 0.25f, lb.center.z); col.size = new Vector3(lb.size.x - 0.1f, 0.5f, lb.size.z - 0.1f);
                foreach (var tr in go.GetComponentsInChildren<Transform>(true)) GameObjectUtility.SetStaticEditorFlags(tr.gameObject, StaticEditorFlags.BatchingStatic);
                made++;
            }
            UnityEngine.Object.DestroyImmediate(bed.gameObject);
            return true;
        }

        // =====================================================================================================
        // the player's cottage: front garden, furnished porch, cosier rooms
        // =====================================================================================================
        static void Home(Transform root, Vector3 door)
        {
            var w = SidneyTownBuilder.Layout.L("pois").Cast<Dictionary<string, object>>().FirstOrDefault(p => p.S("kind") == "home");
            if (w == null) return;
            var home = new GameObject("Cottage polish").transform; home.SetParent(root);
            var center = w.V3("center"); var sz = w.L("size"); float hw = (float)(double)sz[0] / 2, hd = (float)(double)sz[1] / 2; float floor = w.F("floor");
            // --- porch: rocking chairs, a little table, lanterns and potted plants by the steps
            var porchY = floor;
            if (Physics.Raycast(door + Vector3.up * 2 + Vector3.right * 2.5f + Vector3.forward * 0.4f, Vector3.down, out var ph, 4, GroundMask, QueryTriggerInteraction.Ignore)) porchY = ph.point.y;
            var porchZ = door.z + 0.55f;
            foreach (var (x, yaw) in new[] { (door.x + 3.0f, -12f), (door.x + 4.6f, 12f) })
            {
                var chair = Put("furn_rocking_chair", home, new Vector3(x, porchY, porchZ), yaw);
                if (chair) Seat(chair.transform, new Vector3(0, 0, 0.05f), 0, "Porch chair");
            }
            Put("furn_side_table", home, new Vector3(door.x + 3.8f, porchY, porchZ + 0.1f), 0);
            Put("furn_plant_small", home, new Vector3(door.x + 5.6f, porchY, porchZ + 0.15f), 30, false);
            foreach (var sx in new[] { -1.45f, 1.45f })
            {
                Put("furn_plant_tall", home, new Vector3(door.x + sx, porchY, door.z + 0.75f), sx > 0 ? 40 : 200, true, 0.8f);
            }
            // porch lanterns either side of the door, lit at dusk
            foreach (var sx in new[] { -0.95f, 0.95f })
            {
                var lp = new Vector3(door.x + sx, porchY + 1.95f, door.z + 0.12f);
                var mb = new MB();
                mb.Box(Vector3.zero, new Vector3(0.18f, 0.03f, 0.18f), H("#3B3B44"));
                mb.Box(new Vector3(0, -0.34f, 0), new Vector3(0.2f, 0.03f, 0.2f), H("#3B3B44"));
                mb.Box(new Vector3(0, 0, -0.08f), new Vector3(0.04f, 0.04f, 0.16f), H("#3B3B44"));
                var frame = Emit(mb, "Porch lantern", home, Matrix4x4.TRS(lp, Quaternion.identity, Vector3.one));
                var gb = new MB(); gb.Box(new Vector3(0, -0.17f, 0), new Vector3(0.15f, 0.3f, 0.15f), Color.white);
                var bulb = Emit(gb, "Porch lantern glass", home, Matrix4x4.TRS(lp, Quaternion.identity, Vector3.one), glow, false);
                var lg = new GameObject("Porch light"); lg.transform.SetParent(home); lg.transform.position = lp + new Vector3(0, -0.2f, 0.3f);
                var l = lg.AddComponent<Light>(); l.type = LightType.Point; l.range = 6; l.color = new Color(1, 0.8f, 0.55f); l.shadows = LightShadows.None; l.enabled = false;
                var lamp = lg.AddComponent<SidneyLamp>(); lamp.lightSource = l; lamp.bulb = bulb ? bulb.GetComponent<Renderer>() : null;
            }
            // doormat
            var mat = new MB(); mat.Box(Vector3.zero, new Vector3(1.0f, 0.02f, 0.6f), H("#B5784A")); mat.Box(new Vector3(0, 0.005f, 0), new Vector3(0.8f, 0.02f, 0.42f), H("#D9A066"));
            Emit(mat, "Doormat", home, Matrix4x4.TRS(new Vector3(door.x, porchY + 0.012f, door.z + 0.55f), Quaternion.identity, Vector3.one), null, false);
            // --- the front garden: flowers lining the path, a bench under the tree, a little birdbath
            float yGarden = SidneyCozyTownGround(door.x, door.z + 3.5f);
            for (int k = 0; k < 3; k++)
                foreach (var sx in new[] { -1.3f, 1.3f })
                {
                    var p = new Vector3(door.x + sx, 0, door.z + 3.4f + k * 1.15f); p.y = SidneyCozyTownGround(p.x, p.z);
                    Put("flower_clump_" + ((k + (sx > 0 ? 1 : 0)) % 3), home, p, rng.Next(360), false, 0.9f);
                }
            var bench = Put("furn_garden_bench", home, new Vector3(door.x + 4.6f, yGarden, door.z + 4.2f), 270);
            if (bench) Seat(bench.transform, new Vector3(-0.3f, 0, 0.02f), 0, "Bench", 0.445f);
            if (bench) Seat(bench.transform, new Vector3(0.3f, 0, 0.02f), 0, "Bench", 0.445f);
            Put("furn_birdbath", home, new Vector3(door.x - 4.2f, yGarden, door.z + 4.0f), 0);
            // --- inside: pendant lights, framed pictures on the walls, a coat rack by the door
            var inside = new Vector3(center.x, floor, center.z);
            float ceil = floor + 2.7f;
            if (Physics.Raycast(inside + Vector3.up * 1.2f, Vector3.up, out var ch, 4, GroundMask, QueryTriggerInteraction.Ignore)) ceil = ch.point.y;
            foreach (var off in new[] { new Vector3(-hw * 0.45f, 0, -hd * 0.3f), new Vector3(hw * 0.45f, 0, hd * 0.25f), new Vector3(-hw * 0.4f, 0, hd * 0.35f) })
            {
                var p = inside + off; p.y = ceil;
                var mb = new MB();
                mb.Cyl(new Vector3(0, -0.5f, 0), 0.008f, 0.5f, H("#3B3B44"), 6);
                mb.Cyl(new Vector3(0, -0.72f, 0), 0.26f, 0.22f, H("#E8D9BE"), 14, null, 0.08f);
                Emit(mb, "Pendant", home, Matrix4x4.TRS(p, Quaternion.identity, Vector3.one), null, false);
                var gb = new MB(); gb.Sphere(new Vector3(0, -0.73f, 0), 0.07f, Color.white, 8);
                Emit(gb, "Pendant bulb", home, Matrix4x4.TRS(p, Quaternion.identity, Vector3.one), glow, false);
                var lg = new GameObject("Room light"); lg.transform.SetParent(home); lg.transform.position = p + Vector3.down * 0.9f;
                var l = lg.AddComponent<Light>(); l.type = LightType.Point; l.range = 6.5f; l.intensity = 0.9f; l.color = new Color(1, 0.86f, 0.68f); l.shadows = LightShadows.None;
            }
            int frames = 0;
            var art = new[] { H("#7FB8C9"), H("#E9A27C"), H("#9CC48A"), H("#E7C25D"), H("#C7A2D6") };
            for (int k = 0; k < 8; k++)
            {
                float a = k * 45f + 22.5f; var dir = Quaternion.Euler(0, a, 0) * Vector3.forward;
                var o = inside + Vector3.up * 1.55f;
                if (!Physics.Raycast(o, dir, out var hit, Mathf.Max(hw, hd) + 1, GroundMask, QueryTriggerInteraction.Ignore) || hit.distance < 1.2f || Mathf.Abs(hit.normal.y) > 0.2f) continue;
                if (Physics.Raycast(hit.point + hit.normal * 0.05f + Vector3.up * 0.6f, -hit.normal, 0.3f, GroundMask) == false) continue;      // a window or doorway
                var rot = Quaternion.LookRotation(-hit.normal);
                var mb = new MB(); var col = art[frames % art.Length];
                mb.Box(new Vector3(0, 0, -0.015f), new Vector3(0.62f, 0.48f, 0.03f), H("#8A5A36"));
                mb.Box(new Vector3(0, 0, -0.032f), new Vector3(0.5f, 0.36f, 0.01f), H("#F7F0E1"));
                mb.Box(new Vector3(0, -0.04f, -0.038f), new Vector3(0.38f, 0.16f, 0.01f), col);
                mb.Sphere(new Vector3(0.1f, 0.07f, -0.04f), 0.045f, H("#FFE7A0"), 6, new Vector3(1, 1, 0.2f));
                Emit(mb, "Picture", home, Matrix4x4.TRS(hit.point + hit.normal * 0.005f, rot, Vector3.one), null, false);
                frames++;
            }
            Log.Add("cottage: porch furnished, garden path lined, " + frames + " pictures, ceiling at " + (ceil - floor).ToString("0.0") + " m");
        }
        static float SidneyCozyTownGround(float x, float z)
        {
            var hits = Physics.RaycastAll(new Vector3(x, 40, z), Vector3.down, 80, GroundMask, QueryTriggerInteraction.Ignore);
            float best = float.NegativeInfinity;
            foreach (var h in hits) if (h.collider is MeshCollider && (h.collider.name.StartsWith("Ground") || h.collider.name.StartsWith("Surface") || h.collider.name.StartsWith("Land"))) best = Mathf.Max(best, h.point.y);
            return float.IsNegativeInfinity(best) ? 0.15f : best;
        }

        // =====================================================================================================
        // taxi stands: on the pavement, bench facing the road, never in it
        // =====================================================================================================
        static void TaxiStands()
        {
            var parent = GameObject.Find("Taxi stands"); if (!parent) return;
            int moved = 0;
            var footprint = new List<Vector3> { new Vector3(0, 0, 0), new Vector3(-0.6f, 0, 0), new Vector3(-0.85f, 0, 0) };
            for (float x = 0.6f; x <= 2.25f; x += 0.4f) foreach (var z in new[] { -0.45f, 0.35f }) footprint.Add(new Vector3(x, 0, z));
            // shop and house doors: keep the stands (and their benches) out of the way
            var doors = SidneyTownBuilder.Layout.L("pois").Cast<Dictionary<string, object>>().Where(p => p.Has("door")).Select(p => p.V3("door")).ToList();
            foreach (var pn in new[] { "Storybook buildings", "Cozy buildings" })
            {
                var bp = SidneyTownBuilder.Root.GetComponentsInChildren<Transform>(true).FirstOrDefault(x => x.name == pn);
                if (bp) foreach (Transform b in bp) doors.Add(b.position);
            }
            foreach (var t in parent.transform.Cast<Transform>().Where(x => x.name.StartsWith("Taxi stand")).ToList())
            {
                var orig = t.position; float bestScore = float.MaxValue; Vector3 bestPos = orig; Quaternion bestRot = t.rotation; float bestMirror = 1;
              for (int pass = 0; pass < 2 && bestScore == float.MaxValue; pass++)
                for (float r = 0; r <= (pass == 0 ? 7f : 14f); r += 0.5f)
                    for (int k = 0; k < (r == 0 ? 1 : 16); k++)
                    {
                        float a = k * Mathf.PI / 8; var p = orig + new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * r;
                        if (!RoadNear(p, pass == 0 ? 7f : 10f, out var toRoad, out float roadDist) || roadDist < 0.6f || roadDist > (pass == 0 ? 5f : 9f)) continue;
                        var rot = Quaternion.LookRotation(toRoad);
                        foreach (var mirror in new[] { 1f, -1f })
                        {
                            bool ok = true;
                            foreach (var f in footprint)
                            {
                                var q = p + rot * new Vector3(f.x * mirror, 0, f.z);
                                if (SidneySurface.IsRoad(q) || SidneySurface.IsRoad(q + toRoad * 0.3f) || SidneySurface.InIsland(q)) { ok = false; break; }
                            }
                            if (!ok) continue;
                            var mid = p + rot * new Vector3(0.7f * mirror, 0, 0);
                            if (doors.Any(dp => new Vector2(dp.x - mid.x, dp.z - mid.z).magnitude < 3.2f)) continue;
                            // nothing solid where the sign, pot and bench go
                            var c = p + rot * new Vector3(0.7f * mirror, 0.7f, 0);
                            bool blocked = Physics.OverlapBox(c, new Vector3(1.75f, 0.55f, 0.5f), rot, GroundMask, QueryTriggerInteraction.Ignore)
                                .Any(col => !col.transform.IsChildOf(t) && !(col is MeshCollider mc && (mc.name.StartsWith("Ground") || mc.name.StartsWith("Surface") || mc.name.StartsWith("Land"))) && !col.GetComponentInParent<SidWalker>() && !col.GetComponentInParent<SidNPC>());
                            if (blocked) continue;
                            float score = r + Mathf.Abs(roadDist - 1.4f) * 0.8f + (mirror < 0 ? 0.1f : 0);
                            if (score < bestScore) { bestScore = score; bestPos = p; bestRot = rot; bestMirror = mirror; }
                        }
                    }
                if (bestScore == float.MaxValue) { Log.Add("taxi stand " + t.name + ": no clear pavement spot, left at " + orig); continue; }
                bestPos.y = SidneyCozyTownGround(bestPos.x, bestPos.z);
                t.SetPositionAndRotation(bestPos, bestRot);
                t.localScale = new Vector3(bestMirror, 1, 1);
                var previousBench = t.Find("Taxi bench collider"); if (previousBench) UnityEngine.Object.DestroyImmediate(previousBench.gameObject);
                var bcg = new GameObject("Taxi bench collider"); bcg.transform.SetParent(t, false); bcg.transform.localPosition = new Vector3(1.4f, 0.42f, -0.06f);
                var bc = bcg.AddComponent<BoxCollider>(); bc.size = new Vector3(1.55f, 0.84f, 0.62f);
                // the bench is a real bench now (the parent's mirror flips the seat points along with it)
                Seat(t, new Vector3(1.05f, 0, 0.02f), 0, "Bench", 0.505f);
                Seat(t, new Vector3(1.75f, 0, 0.02f), 0, "Bench", 0.505f);
                moved++;
            }
            Log.Add("taxi stands placed on the pavement: " + moved);
        }

        static bool RoadNear(Vector3 p, float range, out Vector3 dir, out float dist)
        {
            dir = Vector3.forward; dist = float.MaxValue;
            for (int k = 0; k < 16; k++)
            {
                var d = Quaternion.Euler(0, k * 22.5f, 0) * Vector3.forward;
                for (float r = 0.25f; r <= range; r += 0.25f)
                    if (SidneySurface.IsRoad(p + d * r)) { if (r < dist) { dist = r; dir = d; } break; }
            }
            if (dist == float.MaxValue) return false;
            // square up with the kerb: snap to the closest axis of the street grid if close
            var snapped = Mathf.Round(Quaternion.LookRotation(dir).eulerAngles.y / 90f) * 90f;
            if (Mathf.Abs(Mathf.DeltaAngle(snapped, Quaternion.LookRotation(dir).eulerAngles.y)) < 25) dir = Quaternion.Euler(0, snapped, 0) * Vector3.forward;
            return true;
        }

        // =====================================================================================================
        // beach: driftwood and rocks resting on the sand, no boats perched on rocks
        // =====================================================================================================
        static void Beach()
        {
            float sea = SidneyTownBuilder.Layout.F("seaY", -1.7f);
            int settled = 0, removed = 0;
            float GroundAt(Vector3 p)
            {
                float best = float.NegativeInfinity;
                foreach (var h in Physics.RaycastAll(new Vector3(p.x, 40, p.z), Vector3.down, 120, GroundMask, QueryTriggerInteraction.Ignore))
                    if (h.collider is MeshCollider && !h.collider.name.StartsWith("Buildings")) best = Mathf.Max(best, h.point.y);
                return best;
            }
            foreach (Transform t in SidneyTownBuilder.PropsRoot.Cast<Transform>().ToList())
            {
                bool drift = t.name.StartsWith("driftwood"), rock = t.name.StartsWith("boulder") || t.name.StartsWith("rock_round"), boat = t.name.StartsWith("boat");
                if (!drift && !rock && !boat) continue;
                var lb = LocalBounds(t);
                var pts = new List<Vector3>();
                for (int i = 0; i < 9; i++) pts.Add(t.TransformPoint(new Vector3(Mathf.Lerp(lb.min.x, lb.max.x, (i % 3) / 2f), 0, Mathf.Lerp(lb.min.z, lb.max.z, (i / 3) / 2f))));
                var hs = pts.Select(GroundAt).ToList();
                if (boat)
                {
                    // a floating boat needs water under it; one sitting on rocks or sand goes
                    if (hs.Count(h => h > sea - 0.45f) >= 3 && !t.GetComponentInChildren<SidVehicle>()) { UnityEngine.Object.DestroyImmediate(t.gameObject); removed++; }
                    continue;
                }
                float lo = hs.Where(h => !float.IsNegativeInfinity(h)).DefaultIfEmpty(float.NegativeInfinity).Min();
                float hi = hs.Max();
                if (float.IsNegativeInfinity(lo)) continue;
                if (drift && hs[4] < sea + 0.05f)
                {
                    // washed out to sea: bring it up the beach instead
                    if (!Ashore(t, sea, GroundAt)) { UnityEngine.Object.DestroyImmediate(t.gameObject); removed++; continue; }
                    settled++; continue;
                }
                if (drift)
                {
                    // lie along the slope, half sunk into the sand
                    var a = t.TransformPoint(new Vector3(lb.min.x, 0, lb.center.z)); var b = t.TransformPoint(new Vector3(lb.max.x, 0, lb.center.z));
                    float ya = GroundAt(a), yb = GroundAt(b);
                    var along = new Vector3(b.x - a.x, yb - ya, b.z - a.z);
                    var xAxis = t.right; if (Vector3.Dot(xAxis, along) < 0) along = -along;
                    t.rotation = Quaternion.FromToRotation(xAxis, along.normalized) * t.rotation;
                    t.position = new Vector3(t.position.x, (ya + yb) / 2 - 0.06f, t.position.z);
                }
                else t.position = new Vector3(t.position.x, lo - Mathf.Clamp(lb.size.y * t.lossyScale.y * 0.18f, 0.05f, 0.4f), t.position.z);
                settled++;
            }
            Log.Add("beach: settled " + settled + " driftwood / rocks, removed " + removed + " (boats on land, logs out at sea)");
        }

        static bool Ashore(Transform t, float sea, Func<Vector3, float> ground)
        {
            var p = t.position;
            for (float r = 1; r <= 14; r += 1)
                for (int k = 0; k < 12; k++)
                {
                    var q = p + Quaternion.Euler(0, k * 30, 0) * Vector3.forward * r;
                    float g = ground(q);
                    if (g < sea + 0.15f || g > sea + 2.2f || SidneySurface.IsRoad(q)) continue;
                    t.position = new Vector3(q.x, g - 0.05f, q.z);
                    return true;
                }
            return false;
        }

        // =====================================================================================================
        // shop interiors
        // =====================================================================================================
        internal class Room
        {
            public Matrix4x4 frame;            // origin: floor centre, +Z towards the street / door
            public float hw, hd, height;       // half width, half depth, ceiling height
            public float doorX;                // local x of the door
            public Vector3 L(float x, float y, float z) => frame.MultiplyPoint3x4(new Vector3(x, y, z));
            public float Yaw(float local) => frame.rotation.eulerAngles.y + local;
        }

        static readonly Dictionary<string, (string wall, string lower, string ceiling, string trim)> Palette = new Dictionary<string, (string, string, string, string)>
        {
            { "supplies", ("#F6E3E1", "#B9727A", "#FBF4EC", "#FFFFFF") },
            { "market", ("#EAF2DA", "#6E9E62", "#FBF8EE", "#FFFFFF") },
            { "books", ("#E9DCC4", "#7A5236", "#F4EBDB", "#5F3E28") },
            { "cafe", ("#F3E3CA", "#8C5E3C", "#FBF3E6", "#FFFFFF") },
            { "flowers", ("#E5F0E8", "#7FAF96", "#FBFAF5", "#FFFFFF") },
            { "wardrobe", ("#E4E8F2", "#4F6A8F", "#FAFAFC", "#FFFFFF") },
            { "furniture", ("#F1E6D6", "#9A6A44", "#FBF5EC", "#FFFFFF") },
            { "realestate", ("#E8EEF0", "#5E7D86", "#FBFCFC", "#FFFFFF") },
            { "dealership", ("#EDF1F4", "#3F5C7A", "#FAFBFC", "#FFFFFF") },
            { "lobby", ("#F2E9DA", "#8B6A4E", "#FBF6EE", "#FFFFFF") },
            { "arcade", ("#4A3A7C", "#2E2456", "#3B2F66", "#A88BE8") },      // Harbor Arcade: deep purple, lilac trim
        };

        static void Shops(Transform shopRoot)
        {
            // v0.10: every shop is a room behind its door (E to go in), loaded only while you're inside.
            // At street level the doorway gets a proper closed door and the shop window a little display.
            // a shop the data hands to a named venue (Beacon Bakery's lot: Morning Tide Coffee House, SidneyCafe.cs) is built by that venue's producer
            var pois = SidneyTownBuilder.Layout.L("pois").Cast<Dictionary<string, object>>().Where(p => p.S("kind") == "shop" && p.S("id") != "fishmarket" && p.Has("inside") && !p.Has("venue")).ToList();
            ClearShopSignBunting(SidneyTownBuilder.Root, pois);
            PrepareStorefronts(pois);
            var counters = UnityEngine.Object.FindObjectsByType<SidInteractable>(FindObjectsInactive.Include, FindObjectsSortMode.None).Where(i => i.kind == SidKind.Shop).ToList();
            foreach (var p in pois)
            {
                string fn = p.S("id"), label = p.S("label");
                var inside = p.V3("inside"); var door = p.V3("door"); var sz = p.L("size");
                float w = (float)(double)sz[0], d = (float)(double)sz[1];
                // Doors are deliberately off-centre. Their lateral offset must never rotate the facade.
                var fwd = Quaternion.Euler(0, p.F("yaw") + 180f, 0) * Vector3.forward;
                var rot = Quaternion.LookRotation(fwd); var right = rot * Vector3.right;
                float floorY = inside.y;
                if (Physics.Raycast(inside + Vector3.up * 1.5f, Vector3.down, out var fh, 3, GroundMask, QueryTriggerInteraction.Ignore)) floorY = fh.point.y;
                float doorX = Vector3.Dot(door - inside, right);
                float facadeDepth = FrontageDepth(fn, d / 2);
                var front = inside + fwd * facadeDepth + right * doorX; front.y = floorY;
                var store = new GameObject(label).transform; store.SetParent(shopRoot);
                WindowDisplay(store, new Vector3(inside.x, floorY, inside.z), rot, w, facadeDepth * 2, doorX, fn);
                StorefrontSign(store, p, new Vector3(inside.x, floorY, inside.z), rot, w, facadeDepth);
                DoorPanel(store, front + fwd * 0.06f, rot, fn, 1.9f);
                Wall(store, Matrix4x4.TRS(front, rot, Vector3.one), new Vector3(0, 1.45f, -0.15f), new Vector3(2.3f, 2.9f, 0.45f), "Door blocker");
                // the room itself, somewhere quiet below the town
                float rw = Mathf.Clamp(w, 8.5f, 11f), rd = 12f;
                var room = ClosedRoom(store, inside, rot.eulerAngles.y, rw, rd, 3.5f, fn, out var arrive, out var roomRoot, -rw * 0.2f);
                float counterZ = -room.hd + 0.95f;
                Furnish(roomRoot, room, fn, counterZ, p);
                FinishRoom(roomRoot, room, fn);
                // (the Bookstore's counter stands sideways at the front on the left: SidneyBookstoreRefit)
                bool books = fn == SidBookstore.StoreId;
                var turn = books ? BookCounterTurn(room) : Quaternion.identity;
                var behind = books ? BookCounter(room) + turn * Vector3.back * BookKeeper : new Vector3(0, 0, counterZ);
                var before = books ? BookCounter(room) + turn * Vector3.forward * BookCustomer : behind + new Vector3(0, 0, 1.5f);
                var keeper = Spot(roomRoot, "Keeper", room.L(behind.x, 0.02f, behind.z), room.Yaw(turn.eulerAngles.y));
                var counter = counters.FirstOrDefault(i => i.id == fn);
                if (counter) { counter.transform.SetParent(roomRoot, true); counter.transform.position = room.L(before.x, 1.0f, before.z); counter.radius = 2.4f; }
                Entrance(store, front, fwd, label, null, Color.white, Color.white, SidStore.Kind.Shop, arrive, out var outside);
                Door(roomRoot, room.L(room.doorX, 1.0f, room.hd - 0.35f), "Back out to the street", "Leave", outside, false, 1.8f);
                var st = store.gameObject.AddComponent<SidStore>(); st.id = fn; st.label = label; st.kind = SidStore.Kind.Shop; st.outside = outside;
                st.room = roomRoot.GetComponent<SidRoom>(); st.keeperSpot = SidCast.ForShop(fn) != null ? keeper : null;
            }
            Log.Add("shops behind doors: " + pois.Count + " (window displays + closed doors at street level)");
        }

        /// <summary>The shop window at street level: a shallow lit display (backdrop, side panels, a platform of the
        /// shop's wares) so the glass looks into a shop instead of an empty space.</summary>
        static void WindowDisplay(Transform store, Vector3 floorCenter, Quaternion rot, float w, float d, float doorX, string fn)
        {
            var pal = Palette.TryGetValue(fn, out var pp) ? pp : Palette["lobby"];
            var mb = new MB(); float hw = w / 2 - 0.28f, zf = d / 2 - 0.08f, zb = d / 2 - 1.65f, H3 = 3.46f;
            Color wall = H(pal.wall), lower = H(pal.lower), trim = H(pal.trim), wood = H("#A9774C");
            mb.Box(new Vector3(0, H3 / 2, zb - 0.06f), new Vector3(hw * 2, H3, 0.12f), wall);
            mb.Box(new Vector3(0, 0.5f, zb + 0.015f), new Vector3(hw * 2, 1.0f, 0.03f), lower);
            mb.Box(new Vector3(0, 1.02f, zb + 0.03f), new Vector3(hw * 2, 0.05f, 0.05f), trim);
            foreach (var sx in new[] { -1f, 1f }) mb.Box(new Vector3(sx * hw, H3 / 2, (zb + zf) / 2), new Vector3(0.1f, H3, zf - zb + 0.1f), wall);
            mb.Box(new Vector3(0, H3, (zb + zf) / 2), new Vector3(hw * 2, 0.1f, zf - zb + 0.1f), H(pal.ceiling));
            mb.Box(new Vector3(0, 0.025f, (zb + zf) / 2), new Vector3(hw * 2, 0.05f, zf - zb + 0.1f), H("#C9AF8A"));
            // platforms either side of the door with the shop's wares
            foreach (var side in new[] { -1f, 1f })
            {
                float x0 = side < 0 ? -hw + 0.15f : doorX + 1.2f, x1 = side < 0 ? doorX - 1.2f : hw - 0.15f;
                if (x1 - x0 < 0.8f) continue;
                float cx = (x0 + x1) / 2, len = x1 - x0, cz = zb + 0.75f;
                mb.Box(new Vector3(cx, 0.36f, cz), new Vector3(len, 0.72f, 0.9f), wood);
                mb.Box(new Vector3(cx, 0.735f, cz), new Vector3(len + 0.04f, 0.03f, 0.94f), trim);
                for (float x = x0 + 0.3f; x < x1 - 0.2f; x += 0.6f)
                {
                    var at = new Vector3(x, 0.75f, cz + (Mathf.Repeat(x * 3.1f, 1f) - 0.5f) * 0.2f);
                    switch (fn)
                    {
                        case "books": for (int k = 0; k < 4; k++) mb.Box(at + new Vector3(0, 0.03f + k * 0.055f, 0), new Vector3(0.36f - k * 0.03f, 0.05f, 0.26f), H(BookCols[Ix(x * 7 + k, BookCols.Length)]), Quaternion.Euler(0, k * 12, 0)); break;
                        case "supplies": mb.Cyl(at + new Vector3(-0.2f, 0.08f, 0), 0.08f, 0.42f, H(FabricCols[Ix(x * 5, FabricCols.Length)]), 10, Quaternion.Euler(0, 0, -90)); mb.Cyl(at + new Vector3(0.12f, 0, 0.18f), 0.05f, 0.1f, H(FabricCols[Ix(x * 3 + 2, FabricCols.Length)]), 8); break;
                        case "market": Crate(mb, at, Quaternion.identity, H(FruitCols[Ix(x * 5, FruitCols.Length)])); break;
                        case "cafe": mb.Cyl(at, 0.13f, 0.02f, H("#FBF7EF"), 12); mb.Cyl(at + Vector3.up * 0.02f, 0.11f, 0.1f, H((int)(x * 3) % 2 == 0 ? "#F2B5B5" : "#E9C79A"), 12); mb.Sphere(at + Vector3.up * 0.14f, 0.03f, H("#D8402F"), 6); break;
                        case "flowers": FlowerBucket(mb, at, H(FruitCols[Ix(x * 5, FruitCols.Length)])); break;
                        case "wardrobe": mb.Box(at + Vector3.up * 0.04f, new Vector3(0.4f, 0.08f, 0.3f), H(FabricCols[Ix(x * 5, FabricCols.Length)])); mb.Box(at + Vector3.up * 0.11f, new Vector3(0.38f, 0.06f, 0.28f), H(FabricCols[Ix(x * 7 + 3, FabricCols.Length)])); break;
                        case "furniture": DisplayLamp(mb, at, H("#E8D8B7")); break;
                        default: mb.Box(at + Vector3.up * 0.15f, new Vector3(0.3f, 0.3f, 0.3f), H(BookCols[Ix(x * 5, BookCols.Length)])); break;
                    }
                }
            }
            // Actual merchandise, consistently matching the shop the player can enter.
            DisplayBackdrop(mb, fn, hw, zb, doorX, wood);
            var frame = Matrix4x4.TRS(floorCenter, rot, Vector3.one);
            Emit(mb, "Window display", store, frame);
            var lamp = new MB(); lamp.Box(new Vector3(0, H3 - 0.1f, zb + 0.35f), new Vector3(hw * 2 - 0.4f, 0.05f, 0.12f), Color.white);
            Emit(lamp, "Window light", store, frame, glow, false);
            PointLight(store, frame.MultiplyPoint3x4(new Vector3(0, 2.6f, zb + 0.9f)), Mathf.Max(5, hw * 1.6f), 0.65f, H("#FFEBCB"));
            if (fn == "wardrobe")
                foreach (var mx in new[] { -hw * 0.55f, hw * 0.55f })
                {
                    if (Mathf.Abs(mx - doorX) < 1.2f) continue;
                    var mq = new MB(); var at = new Vector3(mx, 0.75f, zb + 0.75f);
                    mq.Cyl(at, 0.2f, 0.04f, H("#6E4A30"), 10); mq.Cyl(at + Vector3.up * 0.04f, 0.025f, 0.85f, H("#6E4A30"), 6);
                    mq.Sphere(at + Vector3.up * 1.25f, 0.25f, H(FabricCols[Ix(mx * 3 + 9, FabricCols.Length)]), 10, new Vector3(1, 1.5f, 0.8f));
                    mq.Sphere(at + Vector3.up * 1.72f, 0.13f, H("#EFE3D0"), 10);
                    Emit(mq, "Mannequin", store, frame);
                }
        }

        static int Ix(float v, int n) => (int)Mathf.Abs(v) % n;      // a safe palette index for negative coordinates too

        static void FlowerBucket(MB mb, Vector3 at, Color flower)
        {
            mb.Cyl(at, 0.15f, 0.3f, H("#B9C3C9"), 12, null, 0.18f);
            for (int k = 0; k < 7; k++)
            {
                var o = new Vector3(Mathf.Cos(k * 0.9f) * 0.09f, 0, Mathf.Sin(k * 0.9f) * 0.09f);
                mb.Cyl(at + o * 0.6f + Vector3.up * 0.28f, 0.008f, 0.3f, H("#5C9E3D"), 4);
                mb.Sphere(at + o + Vector3.up * (0.6f + (k % 3) * 0.05f), 0.065f, flower * (0.9f + (k % 3) * 0.06f), 6);
            }
        }

        /// <summary>A painted (double) door with glass panes, a frame and brass knobs; front faces +Z of rot.</summary>
        static void DoorPanel(Transform parent, Vector3 at, Quaternion rot, string key, float width = 1.5f)
        {
            var pal = Palette.TryGetValue(key, out var pp) ? pp : Palette["lobby"];
            var mb = new MB(); Color body = H(pal.lower), trim = H(pal.trim);
            float hw = width / 2;
            mb.Box(new Vector3(0, 1.27f, 0), new Vector3(width, 2.54f, 0.07f), body);
            mb.Box(new Vector3(0, 2.62f, 0.02f), new Vector3(width + 0.22f, 0.14f, 0.1f), trim);
            foreach (var sx in new[] { -1f, 1f }) mb.Box(new Vector3(sx * (hw + 0.05f), 1.3f, 0.02f), new Vector3(0.1f, 2.62f, 0.1f), trim);
            mb.Box(new Vector3(0, 1.27f, 0.04f), new Vector3(0.03f, 2.5f, 0.02f), body * 0.8f);
            foreach (var sx in new[] { -1f, 1f })
            {
                mb.Box(new Vector3(sx * hw * 0.5f, 0.55f, 0.045f), new Vector3(hw * 0.7f, 0.6f, 0.02f), body * 1.08f);
                mb.Sphere(new Vector3(sx * 0.1f, 1.1f, 0.07f), 0.035f, H("#D9B45A"), 8);
            }
            Emit(mb, "Door", parent, Matrix4x4.TRS(at, rot, Vector3.one));
            var g = new MB();
            foreach (var sx in new[] { -1f, 1f }) g.Box(new Vector3(sx * hw * 0.5f, 1.65f, 0.04f), new Vector3(hw * 0.68f, 1.1f, 0.01f), Color.white);
            Emit(g, "Door glass", parent, Matrix4x4.TRS(at, rot, Vector3.one), DoorGlazing(), false);
        }

        /// <summary>Walls with wainscoting, skirting and crown moulding, a ceiling, pendant lights.  The back wall's windows
        /// come later (BackWindows), once the room is furnished and it is known where they can go.
        /// open: the street side is left to the shop front (its facade and windows); closed rooms get a fourth wall.
        /// cutaway: a room seen from a location's fixed view (SidLocationView): the door wall ("Shell front wall") and the
        /// ceiling with its beams ("Shell ceiling") are meshes of their own, so the view can take them away, and the room
        /// gets its diorama frame (DioramaFrame); no pendant lamps hang from the ceiling it has no longer.</summary>
        static void Shell(Transform parent, Room r, string key, bool open, bool cutaway = false)
        {
            float hw = r.hw, hd = r.hd, h = r.height, t = 0.12f;
            float frontZ = open ? hd + 0.02f : hd;
            float len = frontZ + hd;
            float zc = (frontZ - hd) / 2;
            foreach (var sx in new[] { -1f, 1f }) Wall(parent, r.frame, new Vector3(sx * (hw + t / 2), h / 2, zc), new Vector3(t, h, len));
            Wall(parent, r.frame, new Vector3(0, h / 2, -hd - t / 2), new Vector3(hw * 2 + t * 2, h, t));
            if (!open)
            {
                Wall(parent, r.frame, new Vector3(0, h / 2, hd + t / 2), new Vector3(hw * 2 + t * 2, h, t));
                Wall(parent, r.frame, new Vector3(0, -0.06f, 0), new Vector3(hw * 2 + t * 2, 0.12f, hd * 2 + t * 2), "Floor");
            }
            // Update 2.0: the ceiling collides too, so the camera stays inside the room instead of rising through it
            Wall(parent, r.frame, new Vector3(0, h + 0.06f, zc), new Vector3(hw * 2 + t * 2, 0.12f, len + (open ? 0 : t * 2)), "Ceiling");
            if (cutaway)
            {
                MB front = new MB(), top = new MB();
                Emit(ShellMesh(r, key, open, front, top), "Shell", parent, r.frame);
                Emit(front, "Shell front wall", parent, r.frame);
                Emit(top, "Shell ceiling", parent, r.frame);
                DioramaFrame(parent, r);
            }
            else Emit(ShellMesh(r, key, open), "Shell", parent, r.frame);
            // pendant lights down the room
            var lamps = new MB(); var bulbs = new MB();
            for (float z = -hd + 1.8f; z < frontZ - 1.2f && !cutaway; z += 3.2f)
                foreach (var x in hw > 3.4f ? new[] { -hw * 0.45f, hw * 0.45f } : new[] { 0f })
                {
                    lamps.Cyl(new Vector3(x, h - 0.7f, z), 0.006f, 0.7f, H("#3B3B44"), 5);
                    lamps.Cyl(new Vector3(x, h - 0.92f, z), 0.24f, 0.22f, H("#2F4F4F") * 1.4f, 14, null, 0.07f);
                    bulbs.Sphere(new Vector3(x, h - 0.93f, z), 0.07f, Color.white, 8);
                }
            Emit(lamps, "Pendants", parent, r.frame, null, false);
            Emit(bulbs, "Pendant bulbs", parent, r.frame, glow, false);
            for (float z = -hd + 2.2f; z < frontZ - 0.5f; z += 5.5f)
                PointLight(parent, r.L(0, h - 1.1f, z), Mathf.Max(hw * 2, 6.5f) * 1.1f, 0.85f, new Color(1f, 0.88f, 0.72f));
        }

        /// <summary>Where a cutaway room's entrance planks lie (room frame: centre, size), in front of its door
        /// (<paramref name="width"/>: a single door's 1.7 m, more for a double door).</summary>
        internal static (Vector3 centre, Vector3 size) DioramaEntrance(Room r, float width = 1.7f) => (new Vector3(r.doorX, -0.04f, r.hd + 0.12f + 0.62f), new Vector3(width, 0.16f, 1.24f));
        /// <summary>The points of a cutaway room's frame (room frame) its fixed view keeps in the picture, besides the room
        /// box: the outer edge of the corner posts and of the wall caps, and the front of the entrance planks.  The
        /// plinth under the floor and the planks' joists are left out on purpose: they may run off the bottom of the
        /// screen, so the room itself can be as big as the screen allows.  <paramref name="bulk"/>: as DioramaFrame.</summary>
        internal static Vector3[] DioramaCorners(Room r, float entrance = 1.7f, float bulk = 1f)
        {
            float ox = r.hw + 0.12f + 0.11f * bulk, oz = r.hd + 0.12f + 0.11f * bulk, top = r.height + 0.16f * bulk;
            var e = DioramaEntrance(r, entrance);
            return new[]
            {
                new Vector3(-ox, 0, oz), new Vector3(ox, 0, oz), new Vector3(-ox, top, oz), new Vector3(ox, top, oz),
                new Vector3(-ox, top, -oz), new Vector3(ox, top, -oz),
                e.centre + new Vector3(-e.size.x / 2, 0, e.size.z / 2), e.centre + new Vector3(e.size.x / 2, 0, e.size.z / 2),
            };
        }

        /// <summary>A cutaway room's diorama frame, seen only from its fixed view (SidLocationView turns it on): warm wood
        /// capping the cut tops of the three walls, posts at the open front corners, a plinth under the floor with a
        /// lighter lip along its edge, and a few entrance planks in front of the door (clicking them leads out).
        /// No colliders: nothing here is walked on or bumped into.
        /// <paramref name="entrance"/>: the planks' width; <paramref name="bulk"/>: how heavy the wood is (1 for a shop
        /// the size of the arcade; a hall seen from further away gets more, so its frame reads as well);
        /// <paramref name="columns"/>: free-standing columns (room frame: x, z, half width) whose cut tops get a cap too.</summary>
        static void DioramaFrame(Transform parent, Room r, float entrance = 1.7f, float bulk = 1f, IEnumerable<Vector3> columns = null)
        {
            var mb = new MB();
            float hw = r.hw, hd = r.hd, h = r.height, t = 0.12f, cap = 0.16f * bulk, over = 0.11f * bulk;
            float ox = hw + t + over, oz = hd + t + over, cw = t + over * 2;
            Color wood = H("#9A6640"), woodLight = H("#C08A57"), woodDark = H("#5E3B26"), plank = H("#B57E4E"), groove = H("#7E5434");
            // caps on the side walls and the back wall, a lighter strip along their top
            foreach (var sx in new[] { -1f, 1f })
            {
                mb.Box(new Vector3(sx * (hw + t / 2), h + cap / 2, 0), new Vector3(cw, cap, 2 * oz), wood);
                mb.Box(new Vector3(sx * (hw + t / 2), h + cap + 0.01f, 0), new Vector3(cw - 0.06f, 0.02f, 2 * oz - 0.06f), woodLight);
            }
            mb.Box(new Vector3(0, h + cap / 2, -hd - t / 2), new Vector3(2 * hw + 2 * t, cap, cw), wood);
            mb.Box(new Vector3(0, h + cap + 0.01f, -hd - t / 2), new Vector3(2 * hw + 2 * t - 0.06f, 0.02f, cw - 0.06f), woodLight);
            // posts at the open front corners, from the plinth to the caps
            foreach (var sx in new[] { -1f, 1f })
                mb.Box(new Vector3(sx * (hw + t / 2), (h + cap - 0.46f) / 2, hd + t / 2), new Vector3(cw + 0.02f, h + cap + 0.46f, cw + 0.02f), wood);
            // the cut tops of the columns that held the ceiling up
            if (columns != null)
                foreach (var c in columns)
                {
                    float cs = 2 * c.z + over * 1.2f;
                    mb.Box(new Vector3(c.x, h + cap / 2, c.y), new Vector3(cs, cap, cs), wood);
                    mb.Box(new Vector3(c.x, h + cap + 0.01f, c.y), new Vector3(cs - 0.06f, 0.02f, cs - 0.06f), woodLight);
                }
            // the plinth under the floor, its lip at floor level
            mb.Box(new Vector3(0, -0.29f, 0), new Vector3(2 * ox, 0.34f, 2 * oz), woodDark);
            mb.Box(new Vector3(0, -0.09f, hd + t + over / 2), new Vector3(2 * ox, 0.06f, over + 0.02f), woodLight);
            // the entrance: planks out from the door, on two joists
            var (ec, es) = DioramaEntrance(r, entrance);
            int planks = Mathf.Max(4, Mathf.RoundToInt(es.x / 0.425f));
            mb.Box(ec + new Vector3(0, -0.04f, 0), new Vector3(es.x, 0.08f, es.z), plank);
            for (int k = 1; k < planks; k++) mb.Box(ec + new Vector3(-es.x / 2 + k * es.x / planks, 0.002f, 0), new Vector3(0.018f, 0.004f, es.z - 0.02f), groove);
            foreach (var sx in new[] { -1f, 1f }) mb.Box(ec + new Vector3(sx * (es.x / 2 - 0.12f), -0.26f, 0), new Vector3(0.14f, 0.36f, es.z - 0.1f), woodDark);
            var go = Emit(mb, "Diorama frame", parent, r.frame);
            if (go) go.GetComponent<MeshRenderer>().enabled = false;          // (SidLocationView shows it in the fixed view)
        }

        /// <summary>The room's walls, floor and ceiling as one mesh (room frame): the same wainscot, chair rail, skirting
        /// and crown on every wall, the door wall included (broken round the door frame).  With <paramref name="frontMb"/> and
        /// <paramref name="topMb"/> the door wall and the ceiling (with its beams) go into those instead (a cutaway room).</summary>
        static MB ShellMesh(Room r, string key, bool open, MB frontMb = null, MB topMb = null)
        {
            var pal = Palette.TryGetValue(key, out var pp) ? pp : Palette["lobby"];
            Color wall = H(pal.wall), lower = H(pal.lower), ceiling = H(pal.ceiling), trim = H(pal.trim);
            var mb = new MB();
            float hw = r.hw, hd = r.hd, h = r.height, t = 0.12f;
            float frontZ = open ? hd + 0.02f : hd;
            float len = frontZ + hd;
            float zc = (frontZ - hd) / 2;
            // side walls and back wall (inner faces at ±hw / -hd)
            void Panel(Vector3 c, Vector3 s, Color col) => mb.Box(c, s, col);
            foreach (var sx in new[] { -1f, 1f })
            {
                Panel(new Vector3(sx * (hw + t / 2), h / 2, zc), new Vector3(t, h, len), wall);
                Panel(new Vector3(sx * (hw - 0.012f), 0.52f, zc), new Vector3(0.025f, 1.04f, len - 0.02f), lower);         // wainscot
                Panel(new Vector3(sx * (hw - 0.03f), 1.06f, zc), new Vector3(0.05f, 0.06f, len - 0.02f), trim);            // chair rail
                Panel(new Vector3(sx * (hw - 0.03f), 0.06f, zc), new Vector3(0.06f, 0.12f, len - 0.02f), trim * 0.92f);    // skirting
                Panel(new Vector3(sx * (hw - 0.04f), h - 0.06f, zc), new Vector3(0.08f, 0.12f, len - 0.02f), trim);        // crown
            }
            Panel(new Vector3(0, h / 2, -hd - t / 2), new Vector3(hw * 2 + t * 2, h, t), wall);
            Panel(new Vector3(0, 0.52f, -hd + 0.012f), new Vector3(hw * 2 - 0.02f, 1.04f, 0.025f), lower);
            Panel(new Vector3(0, 1.06f, -hd + 0.03f), new Vector3(hw * 2 - 0.02f, 0.06f, 0.05f), trim);
            Panel(new Vector3(0, 0.06f, -hd + 0.03f), new Vector3(hw * 2 - 0.02f, 0.12f, 0.06f), trim * 0.92f);
            Panel(new Vector3(0, h - 0.06f, -hd + 0.04f), new Vector3(hw * 2 - 0.02f, 0.12f, 0.08f), trim);
            if (!open)
            {
                // closed rooms: front wall with the door opening (door at doorX, 1.4 wide, 2.5 high)
                var wallMb = frontMb ?? mb;
                void DoorWall(Vector3 c, Vector3 s, Color col) => wallMb.Box(c, s, col);
                float dl = r.doorX - 0.75f, dr = r.doorX + 0.75f;
                DoorWall(new Vector3((-hw + dl) / 2 - t / 2, h / 2, hd + t / 2), new Vector3(dl + hw + t, h, t), wall);
                DoorWall(new Vector3((dr + hw) / 2 + t / 2, h / 2, hd + t / 2), new Vector3(hw - dr + t, h, t), wall);
                DoorWall(new Vector3(r.doorX, (2.5f + h) / 2, hd + t / 2), new Vector3(1.5f, h - 2.5f, t), wall);
                DoorWall(new Vector3((-hw + dl) / 2, 0.52f, hd - 0.012f), new Vector3(dl + hw, 1.04f, 0.025f), lower);
                DoorWall(new Vector3((dr + hw) / 2, 0.52f, hd - 0.012f), new Vector3(hw - dr, 1.04f, 0.025f), lower);
                // chair rail and skirting either side of the door frame (its casing is 0.81 out from the door's middle)
                float fl = r.doorX - 0.81f, fr = r.doorX + 0.81f;
                foreach (var (x0, x1) in new[] { (-hw + 0.01f, fl), (fr, hw - 0.01f) })
                {
                    if (x1 - x0 < 0.05f) continue;
                    DoorWall(new Vector3((x0 + x1) / 2, 1.06f, hd - 0.03f), new Vector3(x1 - x0, 0.06f, 0.05f), trim);
                    DoorWall(new Vector3((x0 + x1) / 2, 0.06f, hd - 0.03f), new Vector3(x1 - x0, 0.12f, 0.06f), trim * 0.92f);
                }
                DoorWall(new Vector3(0, h - 0.06f, hd - 0.04f), new Vector3(hw * 2 - 0.02f, 0.12f, 0.08f), trim);
                // the door itself (closed, painted) with frame and a brass knob
                DoorWall(new Vector3(r.doorX, 1.25f, hd - 0.02f), new Vector3(1.4f, 2.5f, 0.05f), lower * 0.85f);
                DoorWall(new Vector3(r.doorX, 2.55f, hd - 0.04f), new Vector3(1.62f, 0.1f, 0.07f), trim);
                DoorWall(new Vector3(r.doorX - 0.76f, 1.27f, hd - 0.04f), new Vector3(0.1f, 2.55f, 0.07f), trim);
                DoorWall(new Vector3(r.doorX + 0.76f, 1.27f, hd - 0.04f), new Vector3(0.1f, 2.55f, 0.07f), trim);
                wallMb.Sphere(new Vector3(r.doorX + 0.5f, 1.05f, hd - 0.08f), 0.045f, H("#D9B45A"), 8);
                // a floor of its own (closed rooms float in the dark below the town)
                Panel(new Vector3(0, -0.06f, 0), new Vector3(hw * 2 + t * 2, 0.12f, hd * 2 + t * 2), H("#C99A68"));
                for (float x = -hw + 0.6f; x < hw; x += 0.6f) Panel(new Vector3(x, 0.001f, 0), new Vector3(0.012f, 0.002f, hd * 2), H("#B38556"));
            }
            // ceiling with a few beams
            var topOf = topMb ?? mb;
            topOf.Box(new Vector3(0, h + 0.06f, zc), new Vector3(hw * 2 + t * 2, 0.12f, len + (open ? 0 : t * 2)), ceiling);
            for (float z = -hd + 1.6f; z < frontZ - 0.8f; z += 2.6f) topOf.Box(new Vector3(0, h - 0.07f, z), new Vector3(hw * 2, 0.14f, 0.16f), Color.Lerp(ceiling, lower, 0.35f));
            return mb;
        }

        // ------------------------------------------------------------ fittings shared by the shops
        static void Shelving(MB mb, Vector3 c, float len, float hgt, float depth, Color wood, Action<MB, Vector3, float, float> fillShelf, int shelves = 4, Quaternion? rot = null)
        {
            var q = rot ?? Quaternion.identity;
            mb.Box(c + q * new Vector3(0, hgt / 2, -depth / 2 + 0.02f), new Vector3(len, hgt, 0.04f), wood * 0.85f, q);   // back panel
            foreach (var sx in new[] { -1f, 1f }) mb.Box(c + q * new Vector3(sx * len / 2, hgt / 2, 0), new Vector3(0.04f, hgt, depth), wood, q);
            for (int s = 0; s <= shelves; s++)
            {
                float y = 0.12f + s * (hgt - 0.16f) / shelves;
                mb.Box(c + q * new Vector3(0, y, 0), new Vector3(len, 0.035f, depth), wood, q);
                if (s < shelves && fillShelf != null) fillShelf(mb, c + q * new Vector3(0, y + 0.0175f, 0), len - 0.08f, (hgt - 0.16f) / shelves - 0.05f);
            }
        }

        static readonly string[] BookCols = { "#C8584B", "#3F6E8C", "#E2B04A", "#5C8D5A", "#8E5B8A", "#E7DCC4", "#2F4858", "#D97C4A", "#9BB7C9", "#B5654A" };
        static readonly string[] FabricCols = { "#F2B5B5", "#9FCFC4", "#2F4A6B", "#E2B04A", "#A9BC9B", "#8E3B4F", "#9EC1DF", "#F4E9D6", "#D9825B", "#C9A7D6" };
        static readonly string[] FruitCols = { "#D8402F", "#F29A2E", "#F7D046", "#7DB84A", "#8E3B6E", "#E95D7A", "#5C9E3D", "#F4C542" };

        static Action<MB, Vector3, float, float> Books(Quaternion q) => (mb, at, len, room) =>
        {
            float x = -len / 2;
            while (x < len / 2 - 0.04f)
            {
                float bw = 0.03f + (float)rng.NextDouble() * 0.035f, bh = room * (0.62f + (float)rng.NextDouble() * 0.33f);
                if (rng.NextDouble() < 0.07) { x += bw * 2; continue; }
                mb.Box(at + q * new Vector3(x + bw / 2, bh / 2, 0.02f), new Vector3(bw, bh, 0.2f), H(BookCols[rng.Next(BookCols.Length)]), q);
                x += bw + 0.004f;
            }
        };

        static void Counter(MB mb, Vector3 c, float len, Color body, Color top, Quaternion q, float h = 1.0f)
        {
            mb.Box(c + q * new Vector3(0, h / 2 - 0.03f, 0), new Vector3(len, h - 0.06f, 0.6f), body, q);
            mb.Box(c + q * new Vector3(0, h - 0.03f, 0.02f), new Vector3(len + 0.08f, 0.06f, 0.7f), top, q);
            for (float x = -len / 2 + 0.3f; x < len / 2 - 0.1f; x += 0.5f) mb.Box(c + q * new Vector3(x, h / 2 - 0.03f, 0.305f), new Vector3(0.36f, h - 0.3f, 0.02f), body * 1.08f, q);
        }

        static void Register(MB mb, Vector3 at, Quaternion q)
        {
            mb.Box(at + q * new Vector3(0, 0.08f, 0), new Vector3(0.38f, 0.16f, 0.32f), H("#E9E1D3"), q);
            mb.Box(at + q * new Vector3(0, 0.24f, -0.06f), new Vector3(0.3f, 0.18f, 0.04f), H("#3B4A57"), q * Quaternion.Euler(-15, 0, 0));
        }

        static void Crate(MB mb, Vector3 c, Quaternion q, Color fruit, float tilt = 0)
        {
            var qq = q * Quaternion.Euler(tilt, 0, 0);
            mb.Box(c, new Vector3(0.6f, 0.04f, 0.4f), H("#C89A64"), qq);
            foreach (var sx in new[] { -1f, 1f }) mb.Box(c + qq * new Vector3(sx * 0.3f, 0.07f, 0), new Vector3(0.03f, 0.14f, 0.4f), H("#B3844F"), qq);
            foreach (var sz in new[] { -1f, 1f }) mb.Box(c + qq * new Vector3(0, 0.07f, sz * 0.2f), new Vector3(0.6f, 0.14f, 0.03f), H("#B3844F"), qq);
            for (int i = 0; i < 12; i++)
            {
                float x = -0.22f + (i % 4) * 0.147f, z = -0.13f + (i / 4) * 0.13f;
                mb.Sphere(c + qq * new Vector3(x + (float)(rng.NextDouble() - 0.5) * 0.03f, 0.1f, z), 0.065f, fruit * (0.9f + (float)rng.NextDouble() * 0.15f), 6);
            }
        }

        static void Furnish(Transform parent, Room r, string fn, float counterZ, Dictionary<string, object> poi)
        {
            var mb = new MB(); var q = Quaternion.identity; var back = Quaternion.Euler(0, 180, 0);
            float hw = r.hw, hd = r.hd;
            float aisle = Mathf.Clamp(r.doorX, -hw + 1.2f, hw - 1.2f);
            float far = aisle > 0 ? -1 : 1;                                       // the side away from the door
            float zCounter = Mathf.Clamp(counterZ + 0.85f, -hd + 1.3f, hd - 3);
            float zFront = hd - 1.8f;                                             // keep the shop window / door area clear
            Color wood = H("#A9774C"), dark = H("#6E4A30"), cream = H("#F3EBDD");
            // the counter (keeper stands behind it at the poi), with a register
            bool food = fn == "cafe" || fn == "market";
            bool sideways = fn == SidBookstore.StoreId;
            var till = sideways ? BookCounter(r) : new Vector3(0, 0, zCounter); var turned = sideways ? BookCounterTurn(r) : q;
            float across = Mathf.Min(2.9f, hw * 2 - 1.3f);
            Counter(mb, till, Mathf.Min(2.8f, hw * 2 - 1.4f), food ? H("#7FA88A") : wood, food ? H("#F4F1EA") : H("#E8D8BF"), turned);
            Register(mb, till + turned * new Vector3(0.75f, 1.0f, 0.05f), turned * back);
            Wall(parent, r.frame, till + Vector3.up * 0.5f, sideways ? new Vector3(BookCounterDeep, 1.0f, across) : new Vector3(across, 1.0f, 0.7f), "Counter");
            // wall units along both sides, from behind the counter to the window
            float wallLen = zFront - (zCounter + 1.0f);
            float wallMid = (zFront + zCounter + 1.0f) / 2;
            var leftQ = Quaternion.Euler(0, 90, 0); var rightQ = Quaternion.Euler(0, -90, 0);
            void SideUnits(Action<MB, Vector3, float, float> fill, Color w, float hgt = 2.1f, int shelves = 4)
            {
                if (wallLen < 1.5f) return;
                Shelving(mb, new Vector3(-hw + 0.25f, 0, wallMid), wallLen, hgt, 0.45f, w, fill == null ? null : (Action<MB, Vector3, float, float>)((m, at, len, room) => fill(m, at, len, room)), shelves, leftQ);
                Shelving(mb, new Vector3(hw - 0.25f, 0, wallMid), wallLen, hgt, 0.45f, w, fill, shelves, rightQ);
                Wall(parent, r.frame, new Vector3(-hw + 0.25f, hgt / 2, wallMid), new Vector3(0.46f, hgt, wallLen));
                Wall(parent, r.frame, new Vector3(hw - 0.25f, hgt / 2, wallMid), new Vector3(0.46f, hgt, wallLen));
            }
            // behind the counter: a back-wall display
            float backZ = -hd + 0.3f;
            switch (fn)
            {
                case "books":
                {
                    // the Bookstore: wall-to-wall books, Thea Dueck's collection on two tables, and a globe (no seats)
                    var show = new MB(); var fronts = new MB(); int shown = 0;
                    SideUnits((m, at, len, room) => Books(Quaternion.LookRotation(Vector3.Cross(Vector3.up, at.x < 0 ? Vector3.forward : Vector3.back)))(m, at, len, room), dark, 2.6f, 5);
                    Shelving(mb, new Vector3(-hw * 0.55f, 0, backZ), hw * 0.8f, 2.6f, 0.4f, dark, Books(q), 5);
                    Shelving(mb, new Vector3(hw * 0.55f, 0, backZ), hw * 0.8f, 2.6f, 0.4f, dark, Books(q), 5);
                    for (float z = zCounter + 2.2f; z < zFront - 0.6f; z += 3.0f)
                    {
                        var tc = new Vector3(far * 0.6f, 0, z);
                        mb.Box(tc + new Vector3(0, 0.74f, 0), new Vector3(1.0f, 0.05f, 1.8f), wood);
                        foreach (var lx in new[] { -0.42f, 0.42f }) foreach (var lz in new[] { -0.8f, 0.8f }) mb.Box(tc + new Vector3(lx, 0.37f, lz), new Vector3(0.06f, 0.72f, 0.06f), dark);
                        TheaDisplay(show, fronts, tc, shown++);
                        Wall(parent, r.frame, tc + new Vector3(0, 0.4f, 0), new Vector3(1.0f, 0.8f, 1.8f), "Table");
                    }
                    Emit(show, BookDisplay, parent, r.frame);
                    Emit(fronts, BookCovers, parent, r.frame, TheaCovers(), false);
                    Put("furn_floor_lamp", parent, r.L(-far * (hw - 0.9f), 0, zCounter + 1.2f), r.Yaw(0));
                    // globe on a stand
                    var gl = new Vector3(far * (hw - 1.2f), 0, zCounter + 1.1f);
                    mb.Cyl(gl, 0.2f, 0.04f, dark, 10); mb.Cyl(gl + Vector3.up * 0.04f, 0.03f, 0.8f, dark, 6);
                    mb.Sphere(gl + Vector3.up * 1.05f, 0.24f, H("#7FB2C9"), 12); mb.Sphere(gl + new Vector3(0.05f, 1.12f, -0.12f), 0.12f, H("#8DBF6E"), 6, new Vector3(1, 1, 0.6f));
                    Put("furn_rug_rect", parent, r.L(far * 0.6f, 0.01f, (zCounter + zFront) / 2), r.Yaw(90), false);
                    Put("furn_plant_tall", parent, r.L(CornerPlant(r).x, 0, CornerPlant(r).y), r.Yaw(0));
                    break;
                }
                case "supplies":
                {
                    // fabric bolts on the walls, a cutting table, spool wall, dress form, quilts on show, yarn baskets
                    SideUnits(null, wood, 2.1f, 4);
                    // (bolts placed explicitly so they lie along the shelf)
                    foreach (var sx in new[] { -1f, 1f })
                        for (int s = 0; s < 4; s++)
                        {
                            float y = 0.12f + s * (2.1f - 0.16f) / 4 + 0.08f;
                            for (float z = wallMid - wallLen / 2 + 0.15f; z < wallMid + wallLen / 2 - 0.12f; z += 0.2f)
                                mb.Cyl(new Vector3(sx * (hw - 0.25f) + 0.18f, y, z), 0.075f, 0.36f, H(FabricCols[rng.Next(FabricCols.Length)]), 10, Quaternion.Euler(0, 0, 90));
                        }
                    // cutting table with a length of fabric, ruler and scissors
                    var ct = new Vector3(far * 0.7f, 0, zCounter + 2.6f);
                    mb.Box(ct + new Vector3(0, 0.88f, 0), new Vector3(1.2f, 0.06f, 2.4f), H("#D9C2A0"));
                    foreach (var lx in new[] { -0.52f, 0.52f }) foreach (var lz in new[] { -1.1f, 1.1f }) mb.Box(ct + new Vector3(lx, 0.43f, lz), new Vector3(0.07f, 0.86f, 0.07f), wood);
                    mb.Box(ct + new Vector3(0, 0.25f, 0), new Vector3(1.1f, 0.03f, 2.3f), wood);
                    for (int k = 0; k < 4; k++) mb.Box(ct + new Vector3(-0.3f + k * 0.2f, 0.32f, 0), new Vector3(0.18f, 0.12f, 1.9f), H(FabricCols[k * 2 % FabricCols.Length]) * 0.95f);
                    mb.Box(ct + new Vector3(0, 0.915f, 0.2f), new Vector3(0.9f, 0.012f, 1.5f), H("#F2B5B5"));
                    mb.Box(ct + new Vector3(0.35f, 0.93f, -0.3f), new Vector3(0.05f, 0.01f, 0.9f), H("#F4E9A8"));
                    Wall(parent, r.frame, ct + new Vector3(0, 0.45f, 0), new Vector3(1.2f, 0.9f, 2.4f), "Cutting table");
                    // spool wall behind the counter
                    var sw = new Vector3(0, 0, backZ);
                    mb.Box(sw + new Vector3(0, 1.7f, 0.02f), new Vector3(Mathf.Min(3.2f, hw * 1.6f), 1.5f, 0.04f), H("#E9D8BD"));
                    for (int row = 0; row < 6; row++)
                        for (float x = -Mathf.Min(1.5f, hw * 0.75f) + 0.12f; x < Mathf.Min(1.5f, hw * 0.75f) - 0.08f; x += 0.16f)
                            mb.Cyl(sw + new Vector3(x, 1.02f + row * 0.24f, 0.08f), 0.045f, 0.1f, H(FabricCols[rng.Next(FabricCols.Length)]), 8, Quaternion.Euler(90, 0, 0));
                    // dress form
                    var df = new Vector3(-far * (hw - 1.1f), 0, zFront - 0.6f);
                    mb.Cyl(df, 0.22f, 0.04f, dark, 10); mb.Cyl(df + Vector3.up * 0.04f, 0.025f, 0.9f, dark, 6);
                    mb.Sphere(df + Vector3.up * 1.3f, 0.26f, H("#EFE3D0"), 10, new Vector3(1, 1.5f, 0.8f));
                    mb.Cyl(df + Vector3.up * 1.62f, 0.05f, 0.14f, H("#EFE3D0"), 8);
                    mb.Sphere(df + Vector3.up * 1.15f, 0.27f, H("#9FCFC4"), 10, new Vector3(1.05f, 1.0f, 0.85f));
                    // yarn baskets
                    foreach (var z in new[] { zCounter + 1.4f, zFront - 1.6f })
                    {
                        var yb = new Vector3(-far * 0.4f + aisle * 0, 0, z);
                        if (Mathf.Abs(yb.x - aisle) < 0.9f) yb.x = aisle - far * 1.0f;
                        mb.Cyl(yb, 0.3f, 0.35f, H("#C9A26E"), 12, null, 0.34f);
                        for (int k = 0; k < 6; k++) mb.Sphere(yb + new Vector3(Mathf.Cos(k) * 0.14f, 0.38f + (k % 2) * 0.05f, Mathf.Sin(k) * 0.14f), 0.1f, H(FabricCols[(k + 3) % FabricCols.Length]), 8);
                    }
                    Put("furn_wall_quilt", parent, r.L(0, 0, backZ + 0.05f) + Vector3.up * 0f, r.Yaw(0), false);
                    Put("furn_sewing_table", parent, r.L(far * 0.7f, 0, zFront - 0.9f), r.Yaw(180));
                    Put("furn_quilt_rack", parent, r.L(-far * (hw - 1.0f), 0, zCounter + 1.6f), r.Yaw(far > 0 ? 90 : -90));
                    break;
                }
                case "market":
                {
                    // produce crates on tilted stands, a chilled cabinet, bread shelves, a chalkboard
                    SideUnits((m, at, len, room) =>
                    {
                        for (float x = -len / 2 + 0.12f; x < len / 2 - 0.1f; x += 0.16f)
                        {
                            bool jar = rng.NextDouble() < 0.5;
                            var dir = at.x < 0 ? Vector3.forward : Vector3.back;
                            if (jar) m.Cyl(at + dir * x, 0.055f, 0.16f, H(FruitCols[rng.Next(FruitCols.Length)]), 8);
                            else m.Box(at + dir * x + Vector3.up * 0.11f, new Vector3(0.12f, 0.22f, 0.12f), H(BookCols[rng.Next(BookCols.Length)]));
                        }
                    }, H("#F2EEE6"), 1.9f, 4);
                    for (float z = zCounter + 1.9f; z < zFront - 0.4f; z += 2.4f)
                    {
                        var st = new Vector3(far * 0.75f, 0, z);
                        mb.Box(st + new Vector3(0, 0.36f, 0), new Vector3(1.4f, 0.72f, 1.8f), H("#9C7148"));
                        foreach (var sx in new[] { -0.36f, 0.36f })
                            foreach (var sz in new[] { -0.5f, 0, 0.5f })
                                Crate(mb, st + new Vector3(sx, 0.76f, sz * 1.0f), Quaternion.Euler(0, 90, 0), H(FruitCols[rng.Next(FruitCols.Length)]), 0);
                        Wall(parent, r.frame, st + new Vector3(0, 0.45f, 0), new Vector3(1.4f, 0.9f, 1.8f), "Produce");
                        // little price flags
                        mb.Box(st + new Vector3(0, 1.1f, 0.85f), new Vector3(0.3f, 0.2f, 0.02f), H("#2F3A33"));
                        mb.Cyl(st + new Vector3(0, 0.72f, 0.85f), 0.01f, 0.28f, wood, 5);
                    }
                    // chilled cabinet on the back wall
                    var fr = new Vector3(-hw * 0.45f, 0, backZ + 0.1f);
                    mb.Box(fr + new Vector3(0, 1.0f, 0), new Vector3(hw * 0.8f, 2.0f, 0.6f), H("#E8ECEE"));
                    var fmb = new MB(); fmb.Box(fr + new Vector3(0, 1.1f, 0.3f), new Vector3(hw * 0.75f, 1.5f, 0.01f), Color.white); Emit(fmb, "Fridge light", parent, r.frame, sky, false);
                    for (int s = 0; s < 4; s++) for (float x = -hw * 0.35f; x < hw * 0.35f; x += 0.16f) mb.Cyl(fr + new Vector3(x, 0.45f + s * 0.36f, 0.12f), 0.05f, 0.22f, s % 2 == 0 ? H("#FBFBF7") : H(FruitCols[rng.Next(FruitCols.Length)]), 8);
                    // bread shelf
                    var bs = new Vector3(hw * 0.45f, 0, backZ + 0.1f);
                    Shelving(mb, bs, hw * 0.8f, 1.8f, 0.5f, wood, (m, at, len, room) =>
                    {
                        for (float x = -len / 2 + 0.15f; x < len / 2 - 0.1f; x += 0.28f) m.Sphere(at + new Vector3(x, 0.07f, 0), 0.12f, H("#C98B4B"), 8, new Vector3(1.2f, 0.6f, 0.8f));
                    }, 3);
                    // chalkboard
                    var cb = new MB(); cb.Box(new Vector3(0, 2.75f, backZ + 0.03f), new Vector3(1.6f, 0.8f, 0.04f), H("#2F3A33"));
                    for (int k = 0; k < 4; k++) cb.Box(new Vector3(-0.2f + (k % 2) * 0.1f, 2.95f - k * 0.15f, backZ + 0.06f), new Vector3(0.9f - (k % 2) * 0.3f, 0.025f, 0.005f), H("#F3EBDD"));
                    cb.Box(new Vector3(0, 2.75f, backZ + 0.02f), new Vector3(1.7f, 0.9f, 0.03f), wood);
                    Emit(cb, "Chalkboard", parent, r.frame, null, false);
                    // baskets by the door
                    foreach (var k in new[] { 0, 1 }) mb.Cyl(new Vector3(-far * (hw - 0.8f), 0, zFront - 0.3f - k * 0.7f), 0.28f, 0.32f, H("#C9A26E"), 12, null, 0.3f);
                    break;
                }
                case "cafe":
                {
                    // the coffee place: espresso bar, pastry case, menu boards, tables with cups
                    var bar = new Vector3(0, 1.0f, zCounter - 0.1f);
                    mb.Box(bar + new Vector3(-0.6f, 0.2f, -0.05f), new Vector3(0.6f, 0.4f, 0.42f), H("#C7CCD1"));
                    mb.Box(bar + new Vector3(-0.6f, 0.43f, -0.05f), new Vector3(0.64f, 0.06f, 0.46f), H("#A9B0B6"));
                    foreach (var gx in new[] { -0.75f, -0.45f }) { mb.Cyl(bar + new Vector3(gx, 0.08f, 0.17f), 0.035f, 0.1f, H("#3B3B44"), 8); mb.Cyl(bar + new Vector3(gx, 0.0f, 0.2f), 0.04f, 0.06f, H("#FBF7EF"), 8); }
                    mb.Cyl(bar + new Vector3(-0.2f, 0, -0.05f), 0.1f, 0.42f, H("#3B3B44"), 10);
                    mb.Sphere(bar + new Vector3(-0.2f, 0.47f, -0.05f), 0.11f, H("#6E4A30"), 8);
                    // pastry case (glass front, cakes on two shelves)
                    var pc = new Vector3(0.75f, 1.0f, zCounter + 0.05f);
                    mb.Box(pc + new Vector3(0, 0.01f, 0), new Vector3(0.95f, 0.02f, 0.5f), H("#FBF7EF"));
                    mb.Box(pc + new Vector3(0, 0.24f, 0), new Vector3(0.95f, 0.02f, 0.46f), H("#FBF7EF"));
                    for (int k = 0; k < 3; k++)
                    {
                        mb.Cyl(pc + new Vector3(-0.3f + k * 0.3f, 0.02f, 0), 0.1f, 0.09f, H(k == 1 ? "#F2B5B5" : "#E9C79A"), 12);
                        mb.Sphere(pc + new Vector3(-0.3f + k * 0.3f, 0.12f, 0), 0.025f, H("#D8402F"), 6);
                        mb.Sphere(pc + new Vector3(-0.3f + k * 0.3f, 0.29f, 0), 0.06f, H("#C98B4B"), 8, new Vector3(1.3f, 0.7f, 1));
                    }
                    var gmb = new MB(); gmb.Box(pc + new Vector3(0, 0.25f, 0.26f), new Vector3(0.97f, 0.5f, 0.01f), Color.white); Emit(gmb, "Pastry glass", parent, r.frame, glass, false);
                    // cups stacked on the bar
                    for (int k = 0; k < 4; k++) mb.Cyl(bar + new Vector3(0.1f + k * 0.0f, 0.005f + k * 0.075f, -0.15f), 0.05f, 0.07f, H("#FBF7EF"), 10, null, 0.06f);
                    // menu boards over the back wall
                    var mbd = new MB();
                    foreach (var mx in new[] { -0.9f, 0.9f })
                    {
                        mbd.Box(new Vector3(mx, 2.6f, backZ + 0.03f), new Vector3(1.4f, 0.9f, 0.04f), H("#2F3A33"));
                        mbd.Box(new Vector3(mx, 2.6f, backZ + 0.015f), new Vector3(1.5f, 1.0f, 0.03f), wood);
                        for (int k = 0; k < 5; k++) mbd.Box(new Vector3(mx - 0.1f, 2.93f - k * 0.15f, backZ + 0.055f), new Vector3(0.9f, 0.025f, 0.005f), H("#F3EBDD"));
                        for (int k = 0; k < 5; k++) mbd.Box(new Vector3(mx + 0.5f, 2.93f - k * 0.15f, backZ + 0.055f), new Vector3(0.15f, 0.025f, 0.005f), H("#F2C46B"));
                    }
                    Emit(mbd, "Menu boards", parent, r.frame, null, false);
                    // coffee-bag shelf behind
                    Shelving(mb, new Vector3(0, 0, backZ + 0.05f), Mathf.Min(2.4f, hw * 1.4f), 1.7f, 0.35f, wood, (m, at, len, room) =>
                    {
                        for (float x = -len / 2 + 0.12f; x < len / 2 - 0.1f; x += 0.2f) m.Box(at + new Vector3(x, 0.13f, 0), new Vector3(0.13f, 0.26f, 0.09f), H(rng.NextDouble() < 0.5 ? "#8C5E3C" : "#C9A26E"));
                    }, 3);
                    // tables with coffee cups and saucers (cups sit just above the table top: no flicker)
                    for (float z = zCounter + 2.2f; z < zFront - 0.3f; z += 2.6f)
                        foreach (var tx in new[] { far * 0.9f, far * (hw - 1.0f), -far * (hw - 1.0f) })
                        {
                            if (Mathf.Abs(tx - aisle) < 1.6f) continue;
                            var tb = Put("furn_side_table", parent, r.L(tx, 0, z), 0);
                            float top = 0.62f;
                            if (tb) { var bb = WorldBounds(tb.transform); top = bb.max.y - r.frame.GetColumn(3).y; }
                            mb.Cyl(new Vector3(tx - 0.1f, top + 0.002f, z), 0.075f, 0.01f, H("#FBF7EF"), 12);
                            mb.Cyl(new Vector3(tx - 0.1f, top + 0.012f, z), 0.04f, 0.07f, H("#FBF7EF"), 10, null, 0.048f);
                            mb.Cyl(new Vector3(tx - 0.1f, top + 0.074f, z), 0.042f, 0.004f, H("#6E4A30"), 10);
                            mb.Cyl(new Vector3(tx + 0.12f, top + 0.002f, z + 0.05f), 0.07f, 0.012f, H("#FBF7EF"), 12);
                            mb.Sphere(new Vector3(tx + 0.12f, top + 0.045f, z + 0.05f), 0.04f, H("#C98B4B"), 8, new Vector3(1.3f, 0.7f, 1));
                            foreach (var s in new[] { -1f, 1f })
                            {
                                var ch = Put("furn_chair", parent, r.L(tx + s * 0.75f, 0, z), r.Yaw(s > 0 ? -90 : 90));
                                if (ch) Seat(ch.transform, Vector3.zero, 0, "Cafe chair");
                            }
                        }
                    // a long window bench along the other wall
                    Put("furn_plant_tall", parent, r.L(CornerPlant(r).x, 0, CornerPlant(r).y), r.Yaw(0));
                    Put("furn_plant_tall", parent, r.L(far * (hw - 0.6f), 0, zCounter + 1.0f), 90);
                    break;
                }
                case "flowers":
                {
                    // the florist: tiered stands of buckets, hanging plants, a workbench with wrapping paper
                    void Bucket(Vector3 at, Color flower)
                    {
                        mb.Cyl(at, 0.15f, 0.3f, H("#B9C3C9"), 12, null, 0.18f);
                        for (int k = 0; k < 7; k++)
                        {
                            var o = new Vector3(Mathf.Cos(k * 0.9f) * 0.09f, 0, Mathf.Sin(k * 0.9f) * 0.09f);
                            mb.Cyl(at + o * 0.6f + Vector3.up * 0.28f, 0.008f, 0.3f, H("#5C9E3D"), 4);
                            mb.Sphere(at + o + Vector3.up * (0.6f + (k % 3) * 0.05f), 0.065f, flower * (0.9f + (k % 3) * 0.06f), 6);
                        }
                    }
                    foreach (var sx in new[] { -1f, 1f })
                        for (float z = zCounter + 1.4f; z < zFront - 0.2f; z += 0.9f)
                        {
                            float x = sx * (hw - 0.45f);
                            mb.Box(new Vector3(x, 0.25f, z), new Vector3(0.6f, 0.04f, 0.8f), wood);
                            mb.Box(new Vector3(x - sx * 0.0f, 0.65f, z), new Vector3(0.36f, 0.04f, 0.8f), wood);
                            Bucket(new Vector3(x - sx * 0.12f, 0.27f, z - 0.2f), H(FruitCols[rng.Next(FruitCols.Length)]));
                            Bucket(new Vector3(x - sx * 0.12f, 0.27f, z + 0.2f), H(BookCols[rng.Next(BookCols.Length)]));
                            Bucket(new Vector3(x + sx * 0.05f, 0.67f, z), H(FabricCols[rng.Next(FabricCols.Length)]));
                        }
                    Wall(parent, r.frame, new Vector3(-(hw - 0.45f), 0.5f, wallMid), new Vector3(0.62f, 1.0f, wallLen));
                    Wall(parent, r.frame, new Vector3(hw - 0.45f, 0.5f, wallMid), new Vector3(0.62f, 1.0f, wallLen));
                    // workbench + paper roll
                    var wb = new Vector3(far * 0.5f, 0, zCounter + 2.4f);
                    mb.Box(wb + new Vector3(0, 0.88f, 0), new Vector3(0.9f, 0.06f, 1.8f), wood);
                    foreach (var lx in new[] { -0.4f, 0.4f }) foreach (var lz in new[] { -0.8f, 0.8f }) mb.Box(wb + new Vector3(lx, 0.43f, lz), new Vector3(0.06f, 0.86f, 0.06f), dark);
                    mb.Cyl(wb + new Vector3(0, 0.95f, -0.75f), 0.07f, 0.8f, H("#F2D7DC"), 12, Quaternion.Euler(0, 0, 90));
                    mb.Box(wb + new Vector3(0, 0.912f, 0.1f), new Vector3(0.7f, 0.006f, 0.9f), H("#F2D7DC"));
                    Bucket(wb + new Vector3(0.1f, 0.91f, 0.3f), H("#E95D7A"));
                    Wall(parent, r.frame, wb + new Vector3(0, 0.45f, 0), new Vector3(0.9f, 0.9f, 1.8f), "Workbench");
                    // hanging plants, over the flower stands (out of the pendant lamps' row)
                    for (float z = zCounter + 1.6f; z < zFront; z += 2.2f)
                        foreach (var x in new[] { -HangingPlantX(r), HangingPlantX(r) })
                        {
                            mb.Cyl(new Vector3(x, r.height - 0.8f, z), 0.006f, 0.8f, H("#C9A26E"), 4);
                            mb.Cyl(new Vector3(x, r.height - 1.05f, z), 0.16f, 0.22f, H("#E7A07F"), 10, null, 0.2f);
                            mb.Sphere(new Vector3(x, r.height - 0.95f, z), 0.24f, H("#6CBE52"), 8, new Vector3(1.1f, 0.8f, 1.1f));
                            for (int k = 0; k < 4; k++) mb.Sphere(new Vector3(x + Mathf.Cos(k * 1.6f) * 0.2f, r.height - 1.15f - k * 0.08f, z + Mathf.Sin(k * 1.6f) * 0.2f), 0.08f, H("#5C9E3D"), 6);
                        }
                    Put("furn_plant_tall", parent, r.L(CornerPlant(r).x, 0, CornerPlant(r).y), r.Yaw(0));
                    Put("furn_vase_flowers", parent, r.L(-0.9f, 1.0f, zCounter), 0, false);
                    break;
                }
                case "wardrobe":
                {
                    // clothing: rails of garments, folded stacks, mannequins, a mirror and a fitting room
                    void Rail(Vector3 at, float len, Quaternion rq)
                    {
                        foreach (var sx in new[] { -1f, 1f }) mb.Cyl(at + rq * new Vector3(sx * len / 2, 0, 0), 0.02f, 1.55f, H("#C9A24A"), 6);
                        mb.Cyl(at + rq * new Vector3(-len / 2, 1.55f, 0), 0.018f, len, H("#C9A24A"), 6, rq * Quaternion.Euler(0, 0, -90));
                        for (float x = -len / 2 + 0.1f; x < len / 2 - 0.08f; x += 0.12f)
                        {
                            var gc = H(FabricCols[rng.Next(FabricCols.Length)]);
                            mb.Box(at + rq * new Vector3(x, 1.12f, 0), new Vector3(0.05f, 0.75f, 0.42f), gc, rq);
                            mb.Box(at + rq * new Vector3(x, 1.48f, 0), new Vector3(0.05f, 0.06f, 0.3f), gc * 0.9f, rq);
                        }
                    }
                    for (float z = zCounter + 1.4f; z < zFront - 0.3f; z += 1.0f)
                    {
                        Rail(new Vector3(-(hw - 0.4f), 0, z), 0.9f, Quaternion.Euler(0, 90, 0));
                        Rail(new Vector3(hw - 0.4f, 0, z), 0.9f, Quaternion.Euler(0, 90, 0));
                    }
                    Wall(parent, r.frame, new Vector3(-(hw - 0.4f), 0.8f, wallMid), new Vector3(0.5f, 1.6f, wallLen));
                    Wall(parent, r.frame, new Vector3(hw - 0.4f, 0.8f, wallMid), new Vector3(0.5f, 1.6f, wallLen));
                    // display table with folded stacks
                    var dt = new Vector3(far * 0.6f, 0, zCounter + 2.3f);
                    mb.Box(dt + new Vector3(0, 0.78f, 0), new Vector3(1.1f, 0.05f, 1.6f), H("#E8D8BF"));
                    mb.Box(dt + new Vector3(0, 0.38f, 0), new Vector3(1.0f, 0.76f, 1.5f), wood);
                    for (int k = 0; k < 6; k++)
                        for (int s = 0; s < 4; s++)
                            mb.Box(dt + new Vector3(-0.27f + (k % 2) * 0.54f, 0.82f + s * 0.055f, -0.5f + (k / 2) * 0.5f), new Vector3(0.38f, 0.05f, 0.3f), H(FabricCols[(k * 3 + s) % FabricCols.Length]));
                    Wall(parent, r.frame, dt + new Vector3(0, 0.45f, 0), new Vector3(1.1f, 0.9f, 1.6f), "Display");
                    // mannequins in the window
                    foreach (var mx in new[] { -hw * 0.5f, hw * 0.5f })
                    {
                        var mq = new Vector3(mx, 0, hd - 0.7f);
                        if (Mathf.Abs(mx - aisle) < 0.9f) continue;
                        mb.Cyl(mq, 0.2f, 0.04f, dark, 10); mb.Cyl(mq + Vector3.up * 0.04f, 0.025f, 0.85f, dark, 6);
                        mb.Sphere(mq + Vector3.up * 1.25f, 0.25f, H(FabricCols[rng.Next(FabricCols.Length)]), 10, new Vector3(1, 1.5f, 0.8f));
                        mb.Sphere(mq + Vector3.up * 1.72f, 0.13f, H("#EFE3D0"), 10);
                        mb.Cyl(mq + Vector3.up * 1.82f, 0.17f, 0.03f, H("#C8584B"), 12); mb.Cyl(mq + Vector3.up * 1.84f, 0.1f, 0.09f, H("#C8584B"), 12);
                    }
                    // mirror and a curtained fitting room at the back
                    var mir = new MB(); mir.Box(new Vector3(-hw * 0.55f, 1.3f, backZ + 0.04f), new Vector3(0.75f, 1.75f, 0.01f), Color.white); Emit(mir, "Mirror", parent, r.frame, glass, false);
                    mb.Box(new Vector3(-hw * 0.55f, 1.3f, backZ + 0.02f), new Vector3(0.88f, 1.88f, 0.04f), H("#C9A24A"));
                    var fx = hw * 0.55f;
                    mb.Box(new Vector3(fx, 1.1f, backZ + 0.55f), new Vector3(1.2f, 2.2f, 0.04f), H("#C8584B"));
                    mb.Cyl(new Vector3(fx - 0.65f, 2.25f, backZ + 0.55f), 0.02f, 1.3f, H("#C9A24A"), 6, Quaternion.Euler(0, 0, -90));
                    Wall(parent, r.frame, new Vector3(fx, 1.1f, backZ + 0.55f), new Vector3(1.2f, 2.2f, 0.1f), "Fitting room");
                    Put("furn_bench", parent, r.L(far * 0.6f, 0, zFront - 0.8f), r.Yaw(180));
                    break;
                }
                case "furniture":
                {
                    // Woods & Co.: little room settings to wander through
                    float z0 = zCounter + 1.8f;
                    var sofa = Put("furn_sofa", parent, r.L(far * (hw - 1.0f), 0, z0 + 0.4f), r.Yaw(far > 0 ? -90 : 90));
                    if (sofa) { Seat(sofa.transform, new Vector3(-0.45f, 0, 0.05f), 0, "Sofa"); Seat(sofa.transform, new Vector3(0.45f, 0, 0.05f), 0, "Sofa"); }
                    Put("furn_rug_round", parent, r.L(far * (hw - 2.3f), 0.01f, z0 + 0.4f), 0, false);
                    Put("furn_coffee_table", parent, r.L(far * (hw - 2.2f), 0, z0 + 0.4f), r.Yaw(0));
                    Put("furn_floor_lamp", parent, r.L(far * (hw - 0.6f), 0, z0 - 0.9f), 0);
                    var arm = Put("furn_armchair_mustard", parent, r.L(far * (hw - 3.3f), 0, z0 + 0.4f), r.Yaw(far > 0 ? 90 : -90));
                    if (arm) Seat(arm.transform, new Vector3(0, 0, 0.05f), 0, "Armchair");
                    float z1 = z0 + 3.4f;
                    if (z1 < zFront - 1.0f)
                    {
                        Put("furn_dining_table", parent, r.L(far * (hw - 1.6f), 0, z1), r.Yaw(0));
                        foreach (var s in new[] { -1f, 1f }) { var ch = Put("furn_chair_sage", parent, r.L(far * (hw - 1.6f) + s * 0.95f, 0, z1), r.Yaw(s > 0 ? -90 : 90)); if (ch) Seat(ch.transform, Vector3.zero, 0, "Chair"); }
                    }
                    Put("furn_bed_double", parent, r.L(-far * (hw - 1.3f), 0, z0 + 0.8f), r.Yaw(far > 0 ? 90 : -90));
                    Put("furn_nightstand", parent, r.L(-far * (hw - 0.45f), 0, z0 - 0.6f), r.Yaw(far > 0 ? 90 : -90));
                    var rk = Put("furn_rocking_chair", parent, r.L(-far * (hw - 1.0f), 0, z1 + 0.3f), r.Yaw(far > 0 ? 120 : -120));
                    if (rk) Seat(rk.transform, new Vector3(0, 0, 0.05f), 0, "Rocking chair");
                    Put("furn_clock", parent, r.L(-far * (hw - 0.4f), 0, zFront - 0.6f), r.Yaw(far > 0 ? 90 : -90));
                    Put("furn_wall_art", parent, r.L(far * (hw - 0.05f), ArtPivot, z0 + 0.4f), r.Yaw(far > 0 ? -90 : 90), false);
                    Put("furn_wall_art_2", parent, r.L(-far * (hw - 0.05f), ArtPivot, z1), r.Yaw(far > 0 ? 90 : -90), false);
                    Put("furn_bookshelf", parent, r.L(-hw * 0.5f, 0, backZ + 0.1f), r.Yaw(0));
                    Put("furn_dresser", parent, r.L(hw * 0.5f, 0, backZ + 0.15f), r.Yaw(0));
                    break;
                }
            }
            // every shop: a doormat inside the door and a rug along the aisle
            var rug = new MB();
            rug.Box(new Vector3(aisle, 0.006f, hd - 0.6f), new Vector3(1.3f, 0.012f, 0.8f), H("#9C7148"));
            rug.Box(new Vector3(aisle, 0.008f, (zCounter + hd) / 2), new Vector3(1.1f, 0.012f, Mathf.Max(1, hd - zCounter - 2.4f)), Color.Lerp(H(Palette.TryGetValue(fn, out var pal) ? pal.lower : "#9C7148"), Color.white, 0.35f));
            Emit(rug, "Rugs", parent, r.frame, null, false);
            Emit(mb, "Fittings", parent, r.frame);
        }

        // =====================================================================================================
        // rooms behind doors: three new shops and apartment lobbies (built in the dark below the town)
        // =====================================================================================================
        static int roomSlot;
        static Room ClosedRoom(Transform parent, Vector3 above, float yaw, float w, float d, float h, string key, out Transform exitSpot, out Transform roomRoot, float doorX = 0)
        {
            roomRoot = new GameObject("Room").transform; roomRoot.SetParent(parent); roomRoot.gameObject.AddComponent<SidRoom>();
            var origin = new Vector3(above.x, -32f - 7f * (roomSlot++ % 4), above.z);
            var room = new Room { frame = Matrix4x4.TRS(origin, Quaternion.Euler(0, yaw, 0), Vector3.one), hw = w / 2, hd = d / 2, height = h, doorX = doorX };
            Shell(roomRoot, room, key, open: false);
            exitSpot = Spot(roomRoot, "Arrive", room.L(doorX, 0.05f, Mathf.Max(-room.hd + 1, room.hd - 3.6f)), room.Yaw(180));
            return room;
        }

        /// <summary>Townsfolk who live in a room: standing at work, sitting, eating.</summary>
        static void Extra(Transform parent, Room room, string prefabId, Vector3 local, float localYaw, SidInteractable seat = null, bool eat = false, bool work = false)
        {
            var pf = SidneyCharacters.Prefab(prefabId); if (!pf) return;
            var go = (GameObject)PrefabUtility.InstantiatePrefab(pf); go.transform.SetParent(parent);
            go.transform.position = seat ? seat.seat.position - seat.seat.forward * 0.05f : room.L(local.x, local.y, local.z);
            go.transform.rotation = seat ? Quaternion.LookRotation(Vector3.ProjectOnPlane(seat.seat.forward, Vector3.up)) : Quaternion.Euler(0, room.Yaw(localYaw), 0);
            var ex = go.AddComponent<SidExtra>(); ex.body = go.GetComponent<SidCharacter>(); ex.seat = seat; ex.eat = eat; ex.work = work;
            if (seat) seat.occupied = true;
            var col = go.AddComponent<CapsuleCollider>(); col.height = 1.5f; col.radius = 0.25f; col.center = new Vector3(0, 0.75f, 0);
        }

        /// <summary>A kit building's front door: an applied door on the facade, then the usual entrance dressing.</summary>
        static void ShopDoorOutside(Transform parent, Transform building, string label, string sign, Color ink, Color board, Transform inside, out Transform outside, SidStore.Kind kind, string key)
        {
            var f = building.forward; f.y = 0; f.Normalize();
            var front = building.position + f * 0.06f;
            // quality pass: on the kit's own door (the one nearest the middle), not the middle of the facade, where
            // the closed door used to land on a shop window, half sunk into the stall riser and window frames
            var doors = KitDoors(building.name);
            if (doors != null && doors.Count > 0)
            {
                var d = doors.OrderBy(p => Mathf.Abs(p.x)).First();
                front = building.TransformPoint(new Vector3(d.x, 0, d.y + 0.045f));
            }
            front.y = SidneyCozyTownGround(front.x, front.z);
            DoorPanel(parent, front, Quaternion.LookRotation(f), key, kind == SidStore.Kind.Apartment ? 1.6f : 1.5f);
            // a kit shopfront carries the name on its fascia (SidneyShopSigns.cs); a kit without one keeps it over the door
            Entrance(parent, front, f, label, sign, ink, board, kind, inside, out outside, FasciaSign(building, front, sign));
        }

        /// <summary>Door centres (x across the facade, front depth) of a kit building, from make_buildings.py's metadata.</summary>
        static List<Vector2> KitDoors(string kitId)
        {
            if (kitDoors == null)
            {
                kitDoors = new Dictionary<string, List<Vector2>>();
                var all = (Dictionary<string, object>)SidneyJson.Parse(AssetDatabase.LoadAssetAtPath<TextAsset>("Assets/Sidney/Resources/sidney_buildings_meta.json").text);
                foreach (var kv in all)
                    if (kv.Value is Dictionary<string, object> m && m.TryGetValue("doors", out var raw) && raw is List<object> list)
                        kitDoors[kv.Key] = list.Cast<List<object>>().Select(p => new Vector2((float)(double)p[0], (float)(double)p[1])).ToList();
            }
            return kitDoors.TryGetValue(kitId, out var doors) ? doors : null;
        }
        static Dictionary<string, List<Vector2>> kitDoors;

        static readonly Dictionary<SidStore.Kind, Material> markerMats = new Dictionary<SidStore.Kind, Material>();

        /// <summary>Doormat, a lantern either side (lit at dusk), the E prompt, the sign and a floating badge over a door
        /// whose doorway is at <paramref name="front"/> facing <paramref name="f"/>.</summary>
        static void Entrance(Transform parent, Vector3 front, Vector3 f, string label, string sign, Color ink, Color board, SidStore.Kind kind, Transform inside, out Transform outside, SignPlace? fascia = null)
        {
            var rot = Quaternion.LookRotation(f); var right = rot * Vector3.right;
            outside = Spot(parent, "Outside " + label, front + f * 1.7f + Vector3.up * 0.05f, rot.eulerAngles.y);
            Door(parent, front + f * 0.55f + Vector3.up * 1.0f, label, kind == SidStore.Kind.Apartment ? "Enter the lobby" : "Go inside", inside, true, 2.2f);
            if (!string.IsNullOrEmpty(sign) && fascia.HasValue) Sign(parent, sign, fascia.Value.pos, Quaternion.LookRotation(-f), fascia.Value.height, ink, board, fascia.Value.boardW, fascia.Value.boardH);
            else if (!string.IsNullOrEmpty(sign)) Sign(parent, sign, front + Vector3.up * 3.75f + f * 0.14f, Quaternion.LookRotation(-f), 0.26f, ink, board);
            // doormat on the pavement
            var mat = new MB(); mat.Box(Vector3.zero, new Vector3(1.4f, 0.02f, 0.7f), H("#B5784A")); mat.Box(new Vector3(0, 0.006f, 0), new Vector3(1.18f, 0.02f, 0.5f), kind == SidStore.Kind.Apartment ? H("#5E8C9A") : H("#D9A066"));
            float gy = SidneyCozyTownGround(front.x + f.x * 0.5f, front.z + f.z * 0.5f);
            Emit(mat, "Doormat", parent, Matrix4x4.TRS(new Vector3(front.x, gy + 0.012f, front.z) + f * 0.5f, rot, Vector3.one), null, false);
            // a lantern either side of the door
            foreach (var sx in new[] { -1.05f, 1.05f })
            {
                var lp = front + right * sx + f * 0.16f + Vector3.up * 2.05f;
                var lb = new MB();
                lb.Box(new Vector3(0, 0.02f, 0), new Vector3(0.2f, 0.035f, 0.2f), H("#3B3B44")); lb.Box(new Vector3(0, -0.36f, 0), new Vector3(0.22f, 0.035f, 0.22f), H("#3B3B44"));
                lb.Box(new Vector3(0, 0, -0.1f), new Vector3(0.045f, 0.045f, 0.2f), H("#3B3B44"));
                Emit(lb, "Door lantern", parent, Matrix4x4.TRS(lp, rot, Vector3.one), null, false);
                var gb = new MB(); gb.Box(new Vector3(0, -0.17f, 0), new Vector3(0.16f, 0.32f, 0.16f), Color.white);
                var bulb = Emit(gb, "Door lantern glass", parent, Matrix4x4.TRS(lp, rot, Vector3.one), glow, false);
                var lg = new GameObject("Door light"); lg.transform.SetParent(parent); lg.transform.position = lp - Vector3.up * 0.2f + f * 0.35f;
                var l = lg.AddComponent<Light>(); l.type = LightType.Point; l.range = 5.5f; l.color = new Color(1, 0.8f, 0.55f); l.shadows = LightShadows.None; l.enabled = false;
                var lamp = lg.AddComponent<SidneyLamp>(); lamp.lightSource = l; lamp.bulb = bulb ? bulb.GetComponent<Renderer>() : null;
            }
            Marker(parent, front + Vector3.up * 3.15f + f * 2.4f, kind);       // beyond the awning lip, below the shop's fascia lettering
        }

        static void Marker(Transform parent, Vector3 at, SidStore.Kind kind)
        {
            if (!markerMats.TryGetValue(kind, out var m) || !m) return;
            var q = GameObject.CreatePrimitive(PrimitiveType.Quad); q.name = "Door marker";
            UnityEngine.Object.DestroyImmediate(q.GetComponent<Collider>());
            q.transform.SetParent(parent); q.transform.position = at; q.transform.localScale = Vector3.one * 0.9f;
            var r = q.GetComponent<Renderer>(); r.sharedMaterial = m; r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false;
            var dm = q.AddComponent<SidDoorMarker>(); dm.size = kind == SidStore.Kind.Apartment ? 0.58f : 0.68f;
            q.transform.localScale = Vector3.one * dm.size;
        }

        // ---------------------------------------------------------------- badge art (Resources/Fx/T_Marker_*.png, M_Marker_*.mat)
        static void MarkerArt()
        {
            markerMats.Clear();
            var sh = Shader.Find("Sidney/Marker");
            foreach (var kind in new[] { SidStore.Kind.Shop, SidStore.Kind.Apartment, SidStore.Kind.Home })
            {
                const int S = 128;
                var px = new Color32[S * S];
                Color fill = kind == SidStore.Kind.Shop ? H("#E9A931") : kind == SidStore.Kind.Apartment ? H("#4F8FA0") : H("#E8705E");
                float cx = 64, cy = 74, R = 50;
                for (int y = 0; y < S; y++)
                    for (int x = 0; x < S; x++)
                    {
                        float dx = x + 0.5f - cx, dy = y + 0.5f - cy, dist = Mathf.Sqrt(dx * dx + dy * dy);
                        Color c = new Color(0, 0, 0, 0);
                        // pin: badge circle with a white rim, and a little pointer below
                        float tri = (y >= 6 && y <= 30) ? Mathf.Abs(x + 0.5f - 64) - (y - 6) * 0.6f : 99;
                        if (dist < R + 6 || tri < 0) c = Color.white;
                        if (dist < R || tri < -5) c = fill;
                        if (dist < R + 7.5f && dist >= R + 6) c = new Color(0, 0, 0, 0.18f);       // soft outline
                        // glyph
                        float gx = x + 0.5f - cx, gy = y + 0.5f - cy;
                        bool g = false;
                        if (kind == SidStore.Kind.Shop)
                        {
                            g = gx > -20 && gx < 20 && gy > -22 && gy < 12;                              // bag
                            float hr = Mathf.Sqrt(gx * gx + (gy - 12) * (gy - 12));
                            if (gy > 12 && hr > 9 && hr < 14) g = true;                                  // handle
                            if (gx > -16 && gx < 16 && gy > 2 && gy < 6) g = false;                      // fold line
                        }
                        else if (kind == SidStore.Kind.Apartment)
                        {
                            g = gx > -18 && gx < 18 && gy > -26 && gy < 24;                              // tower
                            for (int wy = 0; wy < 4; wy++) for (int wx = 0; wx < 3; wx++)
                                    if (gx > -13 + wx * 10 && gx < -7 + wx * 10 && gy > 13 - wy * 10 && gy < 19 - wy * 10) g = false;
                            if (gx > -4 && gx < 4 && gy > -26 && gy < -14) g = false;                  // door
                        }
                        else
                        {
                            g = gx > -17 && gx < 17 && gy > -24 && gy < 2;                               // house body
                            if (gy >= 2 && gy < 24 && Mathf.Abs(gx) < 24 - (gy - 2) * 1.05f) g = true;   // roof
                            if (gx > -5 && gx < 5 && gy > -24 && gy < -8) g = false;                   // door
                        }
                        if (g && dist < R) c = Color.white;
                        px[y * S + x] = c;
                    }
                var tex = new Texture2D(S, S, TextureFormat.RGBA32, false); tex.SetPixels32(px); tex.Apply();
                string name = kind == SidStore.Kind.Shop ? "Shop" : kind == SidStore.Kind.Apartment ? "Apartment" : "Home";
                string path = "Assets/Sidney/Resources/Fx/T_Marker_" + name + ".png";
                File.WriteAllBytes(path, tex.EncodeToPNG()); UnityEngine.Object.DestroyImmediate(tex);
                AssetDatabase.ImportAsset(path);
                var imp = (TextureImporter)AssetImporter.GetAtPath(path);
                if (imp) { imp.textureType = TextureImporterType.Sprite; imp.alphaIsTransparency = true; imp.mipmapEnabled = true; imp.wrapMode = TextureWrapMode.Clamp; imp.SaveAndReimport(); }
                string mp = "Assets/Sidney/Resources/Fx/M_Marker_" + name + ".mat";
                var m = AssetDatabase.LoadAssetAtPath<Material>(mp);
                if (!m) { m = new Material(sh ? sh : Shader.Find("Sprites/Default")); AssetDatabase.CreateAsset(m, mp); }
                if (sh) m.shader = sh;
                m.mainTexture = AssetDatabase.LoadAssetAtPath<Texture2D>(path); m.enableInstancing = true;
                EditorUtility.SetDirty(m);
                markerMats[kind] = m;
            }
        }

        /// <summary>Your cottage door and the fish market's open-air counter get badges (and map pins) too.</summary>
        static void HomeAndCounterMarkers(Transform root, Vector3 homeDoor)
        {
            var homeGo = new GameObject("Your cottage (marker)"); homeGo.transform.SetParent(root);
            var outside = Spot(homeGo.transform, "Outside your cottage", homeDoor + Vector3.forward * 1.8f, 0);
            Marker(homeGo.transform, homeDoor + Vector3.up * 2.9f + Vector3.forward * 0.6f, SidStore.Kind.Home);
            var hs = homeGo.AddComponent<SidStore>(); hs.id = "home"; hs.label = "Your cottage"; hs.kind = SidStore.Kind.Home; hs.outside = outside;
            var fish = SidneyTownBuilder.Layout.L("pois").Cast<Dictionary<string, object>>().FirstOrDefault(p => p.S("kind") == "shop" && p.S("id") == "fishmarket");
            if (fish != null)
            {
                var at = fish.Has("outside_counter") ? fish.V3("outside_counter") : fish.V3("door");
                var g = new GameObject("Fish Market (marker)"); g.transform.SetParent(root);
                var o = Spot(g.transform, "Fish counter", at, 0);
                Marker(g.transform, at + Vector3.up * 3.0f, SidStore.Kind.Shop);
                var fs = g.AddComponent<SidStore>(); fs.id = "fishmarket"; fs.label = fish.S("label", "Fish Market"); fs.kind = SidStore.Kind.Counter; fs.outside = o;
            }
        }

        static void NewShops(Transform root)
        {
            var town = SidneyTownBuilder.Root;
            var story = town.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == "Storybook buildings");
            var cozy = town.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == "Cozy buildings");
            var existingDoors = SidneyTownBuilder.Layout.L("pois").Cast<Dictionary<string, object>>().Where(p => p.S("kind") == "shop" && p.Has("door")).Select(p => p.V3("door")).ToList();
            // (and the doors of the shops that moved off the avenue, SH-087: the storefronts beside their old lots stay as they are)
            existingDoors.AddRange(SidneyTownBuilder.Layout.L("colliders").OfType<Dictionary<string, object>>().Where(c => c.Has("shopDoor")).Select(c => c.V3("shopDoor")));
            var cands = new List<Transform>();
            foreach (var parent in new[] { story, cozy })
                // a decorative storefront (SidDecorativeFacade: Beacon Avenue's smaller storefronts, Buildings Update 1.0) is
                // scenery only — it never becomes a shop with a room, a door and a counter
                if (parent) foreach (Transform b in parent) if ((b.name.StartsWith("cozy_shop") || b.name.StartsWith("cozy_shoprow")) && !b.GetComponent<SidDecorativeFacade>()) cands.Add(b);
            // prefer the shopping streets near Beacon Avenue, well clear of the existing shop doors
            var picked = new List<Transform>();
            foreach (var b in cands.OrderBy(b => Mathf.Abs(b.position.z) < 32 && b.position.x < -34 ? Mathf.Abs(b.position.x + 95) : 1000 + Vector3.Distance(b.position, new Vector3(-95, 0, 0))))
            {
                if (existingDoors.Any(d => Vector3.Distance(d, b.position) < 9)) continue;
                if (picked.Any(p => Vector3.Distance(p.position, b.position) < 24)) continue;
                picked.Add(b); if (picked.Count == 3) break;
            }
            // the first storefront (nearest the middle of the Beacon Avenue shops) is the town's restaurant: the Restaurant &
            // Bar venue (SidneyRestaurant.cs) swaps in its own kit there; the next two are the realty and the dealership
            if (picked.Count > 0) Restaurant(root, picked[0]);
            var specs = ClosedShops;
            for (int i = 1; i < picked.Count && i - 1 < specs.Length; i++)
            {
                var s = specs[i - 1]; var b = picked[i];
                var parent = new GameObject(s.label).transform; parent.SetParent(root);
                var f = b.forward; f.y = 0; f.Normalize();
                float yaw = Quaternion.LookRotation(f).eulerAngles.y;
                var room = ClosedRoom(parent, b.position - f * 5f, yaw, s.w, s.d, s.id == "dealership" ? 4.6f : 3.4f, s.id, out var arrive, out var roomRoot);
                ShopDoorOutside(parent, b, s.label, s.sign, s.ink, s.board, arrive, out var outside, SidStore.Kind.Shop, s.id);
                Door(roomRoot, room.L(0, 1.0f, room.hd - 0.35f), "Back outside", "Leave", outside, false, 1.8f);
                FurnishClosed(roomRoot, room, s.id);
                FinishRoom(roomRoot, room, s.id);
                var st = parent.gameObject.AddComponent<SidStore>(); st.id = s.id; st.label = s.label; st.kind = SidStore.Kind.Shop; st.outside = outside; st.room = roomRoot.GetComponent<SidRoom>();
                Log.Add("new shop " + s.label + " in " + b.name + " at " + b.position.ToString("F0"));
            }
            if (picked.Count < 3) Log.Add("new shops: only " + picked.Count + " buildings free");
        }

        /// <summary>The shops that move into a kit storefront: their name on the street, its colours, and the room's size.</summary>
        static readonly (string id, string label, string sign, Color ink, Color board, float w, float d)[] ClosedShops =
        {
            (id: "realestate", label: "Harbour Homes Realty", sign: "Harbour Homes Realty", ink: H("#FFFFFF"), board: H("#3F6E7A"), w: 10f, d: 8f),
            (id: "dealership", label: "Saanich Motors", sign: "Saanich Motors", ink: H("#FFFFFF"), board: H("#2F4A6B"), w: 16f, d: 12f),
        };

        static void FurnishClosed(Transform parent, Room r, string id)
        {
            var mb = new MB(); var q = Quaternion.identity; var back = Quaternion.Euler(0, 180, 0);
            float hw = r.hw, hd = r.hd; Color wood = H("#A9774C"), dark = H("#6E4A30");
            SidInteractable Counter(string label, Vector3 at)
            {
                var g = new GameObject("Counter " + label); g.transform.SetParent(parent, false); g.transform.position = r.L(at.x, 1.0f, at.z + 0.6f);
                var it = g.AddComponent<SidInteractable>(); it.kind = SidKind.Shop; it.id = id; it.label = label; it.verb = "Talk"; it.radius = 2.6f;
                return it;
            }
            switch (id)
            {
                case "realestate":
                {
                    // desks, listing boards with little houses, a waiting sofa, a model house on a plinth
                    foreach (var dx in new[] { -hw * 0.45f, hw * 0.45f })
                    {
                        var dc = new Vector3(dx, 0, -hd + 1.8f);
                        mb.Box(dc + new Vector3(0, 0.74f, 0), new Vector3(1.6f, 0.05f, 0.8f), H("#F4F1EA"));
                        mb.Box(dc + new Vector3(-0.7f, 0.36f, 0), new Vector3(0.06f, 0.72f, 0.75f), dark); mb.Box(dc + new Vector3(0.7f, 0.36f, 0), new Vector3(0.06f, 0.72f, 0.75f), dark);
                        mb.Box(dc + new Vector3(0.3f, 0.95f, -0.15f), new Vector3(0.5f, 0.32f, 0.03f), H("#2F3A44"));
                        mb.Box(dc + new Vector3(0.3f, 0.78f, -0.1f), new Vector3(0.18f, 0.06f, 0.12f), H("#C7CCD1"));
                        mb.Box(dc + new Vector3(-0.4f, 0.775f, 0.05f), new Vector3(0.3f, 0.02f, 0.22f), H("#FBF7EF"));
                        Wall(parent, r.frame, dc + Vector3.up * 0.4f, new Vector3(1.6f, 0.8f, 0.8f), "Desk");
                        var ch = Put("furn_chair_sage", parent, r.L(dx, 0, -hd + 2.75f), r.Yaw(180));
                        if (ch) Seat(ch.transform, Vector3.zero, 0, "Chair");
                    }
                    var agentSeat = Seat(parent, Vector3.zero, 0, "Desk chair", 0.47f);
                    agentSeat.seat.position = r.L(-hw * 0.45f, 0, -hd + 1.1f); agentSeat.seat.rotation = Quaternion.Euler(0, r.Yaw(0), 0); agentSeat.transform.position = agentSeat.seat.position + Vector3.up * 0.5f;
                    mb.Cyl(new Vector3(-hw * 0.45f, 0, -hd + 1.1f), 0.22f, 0.45f, H("#3F5C7A"), 10);
                    Extra(parent, r, "folk_5", Vector3.zero, 0, agentSeat, work: true);
                    Extra(parent, r, "folk_14", new Vector3(hw * 0.45f, 0, -hd + 1.05f), 0, work: true);
                    // listing boards
                    Emit(Listings(r), "Listings", parent, r.frame, null, false);
                    // model house on a plinth
                    var mh = new Vector3(0, 0, -0.9f);
                    mb.Box(mh + new Vector3(0, 0.45f, 0), new Vector3(0.9f, 0.9f, 0.9f), H("#F4F1EA"));
                    mb.Box(mh + new Vector3(0, 1.05f, 0), new Vector3(0.5f, 0.3f, 0.4f), H("#F2D7A0"));
                    ModelHouseRoof(mb, mh);
                    mb.Box(mh + new Vector3(0, 0.91f, 0), new Vector3(0.75f, 0.02f, 0.65f), H("#7DB84A"));
                    Wall(parent, r.frame, mh + Vector3.up * 0.45f, new Vector3(0.9f, 0.9f, 0.9f), "Plinth");
                    var (sofaAt, sofaYaw) = RealtySofa(r);
                    var sofa = Put("furn_sofa_navy", parent, r.L(sofaAt.x, 0, sofaAt.z), r.Yaw(sofaYaw));
                    if (sofa) { Seat(sofa.transform, new Vector3(-0.4f, 0, 0.05f), 0, "Sofa"); Seat(sofa.transform, new Vector3(0.4f, 0, 0.05f), 0, "Sofa"); }
                    Put("furn_plant_tall", parent, r.L(-hw + 0.6f, 0, hd - 0.7f), 0);
                    Put("furn_plant_tall", parent, r.L(hw - 0.6f, 0, -hd + 0.6f), 0);
                    Counter("Harbour Homes Realty", new Vector3(-hw * 0.45f, 0, -hd + 1.8f));
                    break;
                }
                case "dealership":
                {
                    // a bright showroom: three cars on display, balloons, a sales desk
                    var floorMb = new MB();
                    for (float x = -hw + 1; x < hw; x += 2) for (float z = -hd + 1; z < hd; z += 2) floorMb.Box(new Vector3(x, 0.004f, z), new Vector3(1.96f, 0.008f, 1.96f), ((int)((x + hw) / 2 + (z + hd) / 2) % 2 == 0) ? H("#EEF1F4") : H("#DCE3EA"));
                    Emit(floorMb, "Showroom floor", parent, r.frame, null, false);
                    var cars = new[] { "car_3", "car_7", "car_10" };
                    for (int k = 0; k < 3; k++)
                    {
                        var at = new Vector3(-hw + 3.2f + k * (hw * 2 - 6.4f) / 2f, 0, k == 1 ? -0.8f : 0.6f);
                        mb.Cyl(at, 2.4f, 0.1f, H("#C7CCD1"), 24);
                        var car = Put(cars[k], parent, r.L(at.x, 0.1f, at.z), r.Yaw(25 - k * 25));
                        if (car) foreach (var t in car.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = 0;
                        // balloons
                        for (int b = 0; b < 3; b++)
                        {
                            var bp = at + new Vector3(1.6f + b * 0.15f, 0, -1.4f + b * 0.1f);
                            mb.Cyl(bp, 0.06f, 0.05f, H("#3B3B44"), 6); mb.Cyl(bp, 0.004f, 1.7f + b * 0.15f, H("#FFFFFF"), 4);
                            mb.Sphere(bp + Vector3.up * (1.85f + b * 0.15f), 0.18f, H(FruitCols[(k * 3 + b) % FruitCols.Length]), 10, new Vector3(1, 1.2f, 1));
                        }
                    }
                    // sales desk + chairs
                    var dc = new Vector3(hw - 2.2f, 0, -hd + 1.6f);
                    mb.Box(dc + new Vector3(0, 0.5f, 0), new Vector3(2.2f, 1.0f, 0.7f), H("#2F4A6B")); mb.Box(dc + new Vector3(0, 1.02f, 0), new Vector3(2.3f, 0.05f, 0.8f), H("#F4F1EA"));
                    Wall(parent, r.frame, dc + Vector3.up * 0.5f, new Vector3(2.3f, 1.0f, 0.8f), "Desk");
                    Extra(parent, r, "folk_9", new Vector3(hw - 2.2f, 0, -hd + 0.9f), 0, work: true);
                    foreach (var cx in new[] { -0.5f, 0.5f }) { var ch = Put("furn_chair", parent, r.L(hw - 2.2f + cx, 0, -hd + 2.5f), r.Yaw(180)); if (ch) Seat(ch.transform, Vector3.zero, 0, "Chair"); }
                    // banners
                    var bn = new MB();
                    for (int k = 0; k < 4; k++) bn.Box(new Vector3(-hw + 2 + k * (hw * 2 - 4) / 3f, r.height - 0.9f, -hd + 0.05f), new Vector3(0.8f, 1.2f, 0.02f), H(k % 2 == 0 ? "#2F4A6B" : "#E2B04A"));
                    Emit(bn, "Banners", parent, r.frame, null, false);
                    Put("furn_plant_tall", parent, r.L(-hw + 0.6f, 0, -hd + 0.6f), 0);
                    Put("furn_plant_tall", parent, r.L(hw - 0.6f, 0, hd - 0.6f), 0);
                    Extra(parent, r, "folk_16", new Vector3(-hw + 4.6f, 0, 1.9f), 200);
                    Extra(parent, r, "folk_2", new Vector3(-hw + 5.4f, 0, 1.6f), 160);
                    Counter("Saanich Motors", dc);
                    break;
                }
            }
            Emit(mb, "Fittings", parent, r.frame);
        }

        static void SidneyPolishCounter(MB mb, Vector3 c, float len, Color body, Color top) => Counter(mb, c, len, body, top, Quaternion.identity);

        // =====================================================================================================
        // apartment blocks: lobby, lift, roof garden (with residents)
        // =====================================================================================================
        static void Apartments(Transform root)
        {
            var town = SidneyTownBuilder.Root;
            var story = town.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == "Storybook buildings");
            if (!story) return;
            var meta = (Dictionary<string, object>)SidneyJson.Parse(AssetDatabase.LoadAssetAtPath<TextAsset>("Assets/Sidney/Resources/sidney_buildings_meta.json").text);
            int n = 0, residents = 0;
            var used = new List<Vector3>();
            foreach (Transform b in story)
            {
                if (!b.name.StartsWith("cozy_apartment") || !meta.ContainsKey(b.name)) continue;
                if (used.Any(u => Vector3.Distance(u, b.position) < 12)) continue;
                var m = (Dictionary<string, object>)meta[b.name];
                float W = m.F("w") * b.localScale.x, D = m.F("d") * b.localScale.z, roofH = (m.F("h") - 3.6f) * b.localScale.y;
                var f = b.forward; f.y = 0; f.Normalize(); var right = Vector3.Cross(Vector3.up, f);
                float deck = b.position.y + roofH + 0.1f;
                // find a clear, flat spot on the roof deck near the middle-front
                Vector3 arrive = Vector3.zero; float best = float.MaxValue; var clear = new List<Vector3>();
                for (float x = -W / 2 + 1.5f; x <= W / 2 - 1.5f; x += 1f)
                    for (float z = 1.5f; z <= D - 1.5f; z += 1f)
                    {
                        var p = b.position + right * x - f * z;
                        if (!Physics.Raycast(new Vector3(p.x, deck + 6, p.z), Vector3.down, out var hit, 9, GroundMask, QueryTriggerInteraction.Ignore)) continue;
                        if (Mathf.Abs(hit.point.y - deck) > 0.45f || hit.normal.y < 0.9f) continue;
                        var c = hit.point + Vector3.up * 0.95f;
                        if (Physics.CheckCapsule(c - Vector3.up * 0.55f, c + Vector3.up * 0.6f, 0.35f, GroundMask, QueryTriggerInteraction.Ignore)) continue;
                        clear.Add(hit.point);
                        float score = Mathf.Abs(x) * 0.6f + Mathf.Abs(z - D * 0.35f);
                        if (score < best) { best = score; arrive = hit.point; }
                    }
                if (best == float.MaxValue) { Log.Add("apartment " + b.name + ": no clear roof spot"); continue; }
                used.Add(b.position);
                var parent = new GameObject("Apartments " + n).transform; parent.SetParent(root);
                var roofSpot = Spot(parent, "Roof arrive", arrive + Vector3.up * 0.05f, Quaternion.LookRotation(f).eulerAngles.y);
                // a safety rail of invisible walls round the roof edge (the parapet is low enough to hop)
                float rh = 2.6f; var yC = deck + rh / 2;
                void Edge(Vector3 a, Vector3 c2)
                {
                    var g = new GameObject("Roof edge"); g.transform.SetParent(parent); var mid = (a + c2) / 2; g.transform.position = new Vector3(mid.x, yC, mid.z);
                    g.transform.rotation = Quaternion.LookRotation(c2 - a); var bc = g.AddComponent<BoxCollider>(); bc.size = new Vector3(0.3f, rh, (c2 - a).magnitude);
                }
                var c0 = b.position - right * W / 2; var c1 = b.position + right * W / 2; var c2b = c1 - f * D; var c3 = c0 - f * D;
                Edge(c0, c1); Edge(c1, c2b); Edge(c2b, c3); Edge(c3, c0);
                // lobby (a room of its own below the town)
                var lobbyHolder = new GameObject("Lobby").transform; lobbyHolder.SetParent(parent);
                var room = ClosedRoom(lobbyHolder, b.position - f * (D / 2), Quaternion.LookRotation(f).eulerAngles.y, 9, 7, 3.3f, "lobby", out var lobbyArrive, out var lobby);
                string flats = FlatNames[n % FlatNames.Length];
                ShopDoorOutside(parent, b, flats, "Lobby", H("#FFFFFF"), H("#5E7D86"), lobbyArrive, out var outside, SidStore.Kind.Apartment, "lobby");
                Door(lobby, room.L(0, 1.0f, room.hd - 0.35f), "Out to the street", "Leave", outside, false, 1.8f);
                Lobby(lobby, room, roofSpot, n);
                FinishRoom(lobby, room, "lobby");
                var st = parent.gameObject.AddComponent<SidStore>(); st.id = "flats_" + (n >= 13 ? n + 1 : n); st.label = flats; st.kind = SidStore.Kind.Apartment; st.outside = outside; st.room = lobby.GetComponent<SidRoom>();
                // the lift back down on the roof: a little lift-house door
                var down = Spot(lobby, "Lobby from roof", room.L(-room.hw + 1.4f, 0.05f, -room.hd + 1.6f), room.Yaw(0));
                Door(parent, arrive + Vector3.up * 1.0f, "Lift to the lobby", "Go down", down, true, 1.8f);
                var postAt = arrive + right * 0.9f;
                var post = new MB(); post.Cyl(Vector3.zero, 0.05f, 2.25f, H("#3B3B44"), 8); post.Cyl(Vector3.zero, 0.16f, 0.06f, H("#3B3B44"), 10);
                Emit(post, "Lift sign post", parent, Matrix4x4.TRS(postAt, Quaternion.identity, Vector3.one));
                Sign(parent, "Lift down", postAt + Vector3.up * 2.4f, Quaternion.LookRotation(-f), 0.2f, H("#FFFFFF"), H("#5E7D86"));
                // roof bench and a few residents enjoying the garden
                var spots = clear.Where(p => Vector3.Distance(p, arrive) > 3).OrderBy(_ => rng.Next()).ToList();
                if (spots.Count > 0)
                {
                    var bp = spots[0];
                    var bench = Put("furn_garden_bench", parent, bp, Quaternion.LookRotation(f).eulerAngles.y);
                    if (bench)
                    {
                        Physics.SyncTransforms();
                        if (Physics.OverlapBox(bp + Vector3.up * 0.5f, new Vector3(0.7f, 0.4f, 0.35f), bench.transform.rotation, GroundMask, QueryTriggerInteraction.Ignore).Any(c => !c.transform.IsChildOf(bench.transform) && !(c is MeshCollider mc && Mathf.Abs(c.bounds.max.y - bp.y) > 0.6f) && !c.name.StartsWith("Roof edge")))
                        { UnityEngine.Object.DestroyImmediate(bench); }
                        else { Seat(bench.transform, new Vector3(-0.3f, 0, 0.02f), 0, "Roof bench", 0.445f); Seat(bench.transform, new Vector3(0.3f, 0, 0.02f), 0, "Roof bench", 0.445f); }
                    }
                }
                var center = b.position - f * (D / 2); center.y = deck;
                for (int k = 0; k < 2 && k + 1 < spots.Count; k++)
                {
                    var pf = SidneyCharacters.Prefab("folk_" + ((n * 5 + k * 7 + 3) % 20)); if (!pf) continue;
                    var go = (GameObject)PrefabUtility.InstantiatePrefab(pf); go.transform.SetParent(parent);
                    go.transform.position = spots[k + 1]; go.transform.rotation = Quaternion.Euler(0, rng.Next(360), 0);
                    var agent = go.AddComponent<NavMeshAgent>(); agent.radius = 0.28f; agent.height = 1.5f; agent.speed = 1.0f; agent.obstacleAvoidanceType = ObstacleAvoidanceType.LowQualityObstacleAvoidance; agent.enabled = false;
                    var wk = go.AddComponent<SidWalker>(); wk.body = go.GetComponent<SidCharacter>(); wk.agent = agent; wk.areaCenter = center; wk.areaRadius = Mathf.Min(W, D) / 2 - 1.5f; wk.nightOwl = k == 0;
                    (wk.walkSpeed, wk.jogSpeed) = SidneyStride.For(go);
                    var col = go.AddComponent<CapsuleCollider>(); col.height = 1.5f; col.radius = 0.25f; col.center = new Vector3(0, 0.75f, 0);
                    residents++;
                }
                n++;
            }
            Log.Add("apartments: " + n + " enterable blocks (lobby + roof garden), " + residents + " residents on the roofs");
        }

        static readonly string[] FlatNames = { "Seaview Apartments", "Harbour Lofts", "Beacon Flats", "Marina Court", "Bevan House", "Tulista Terrace", "Roberts Bay Rooms",
            "Lochside Lofts", "Saanich View", "Orchard Court", "Gulf Islands House", "Shoal Harbour Flats", "Iroquois Court", "Ocean Terrace" };

        static void Lobby(Transform parent, Room r, Transform roofSpot, int index)
        {
            var mb = new MB(); float hw = r.hw, hd = r.hd; var dark = H("#6E4A30");
            // the lift: brass doors in the back wall
            var lx = -hw + 1.4f;
            mb.Box(new Vector3(lx, 1.2f, -hd + 0.05f), new Vector3(1.5f, 2.4f, 0.06f), H("#C9A24A"));
            mb.Box(new Vector3(lx - 0.33f, 1.1f, -hd + 0.09f), new Vector3(0.62f, 2.1f, 0.03f), H("#B9BEC4"));
            mb.Box(new Vector3(lx + 0.33f, 1.1f, -hd + 0.09f), new Vector3(0.62f, 2.1f, 0.03f), H("#B9BEC4"));
            mb.Sphere(new Vector3(lx + 0.95f, 1.15f, -hd + 0.08f), 0.05f, H("#F2C46B"), 8);
            var ind = new MB(); ind.Box(new Vector3(lx, 2.55f, -hd + 0.09f), new Vector3(0.6f, 0.14f, 0.02f), Color.white); Emit(ind, "Lift indicator", parent, r.frame, glow, false);
            Door(parent, r.L(lx, 1.0f, -hd + 0.6f), "Lift to the roof garden", "Ride up", roofSpot, false, 1.8f);
            // wall of mailboxes
            for (int row = 0; row < 4; row++)
                for (int col = 0; col < 5; col++)
                {
                    var c = new Vector3(hw - 0.04f, 0.9f + row * 0.32f, -hd + 1.2f + col * 0.42f);
                    mb.Box(c, new Vector3(0.06f, 0.28f, 0.38f), H("#C9A24A"));
                    mb.Box(c + new Vector3(-0.035f, 0.06f, 0), new Vector3(0.01f, 0.03f, 0.16f), H("#3B3B44"));
                }
            // reception corner: sofa, rug, plant, a resident reading
            var sofa = Put("furn_sofa", parent, r.L(-hw + 1.2f, 0, 0.9f), r.Yaw(90));
            if (sofa)
            {
                var s1 = Seat(sofa.transform, new Vector3(-0.45f, 0, 0.05f), 0, "Sofa"); Seat(sofa.transform, new Vector3(0.45f, 0, 0.05f), 0, "Sofa");
                if (index % 2 == 0) Extra(parent, r, "folk_" + ((index * 7 + 6) % 20), Vector3.zero, 0, s1, eat: index % 4 == 0);
            }
            Put("furn_rug_round", parent, r.L(-hw + 2.6f, 0.01f, 0.9f), 0, false);
            Put("furn_coffee_table", parent, r.L(-hw + 2.5f, 0, 0.9f), r.Yaw(90));
            Put("furn_plant_tall", parent, r.L(-hw + PlantInset, 0, hd - PlantInset), r.Yaw(0));
            Put("furn_plant_tall", parent, r.L(hw - PlantInset, 0, hd - PlantInset), r.Yaw(0));
            Put("furn_wall_art", parent, r.L(0.9f, ArtPivot, -hd + 0.05f), r.Yaw(0), false);
            Put("furn_clock", parent, r.L(hw - 0.5f, 0, hd - 1.6f), r.Yaw(-90));
            if (index % 2 == 1) Extra(parent, r, "folk_" + ((index * 3 + 12) % 20), new Vector3(1.4f, 0, 0.6f), 210);
            Emit(mb, "Lobby fittings", parent, r.frame);
        }

        // =====================================================================================================
        // culling: small props fade out of the draw list with distance (LODGroups); grass tufts, flower clumps
        // and the butterflies go on the Detail layer, which the camera culls beyond ~85 m (SidPerf)
        // =====================================================================================================
        static void Culling()
        {
            int groups = 0, detail = 0;
            void DetailLayer(Transform t) { foreach (var c in t.GetComponentsInChildren<Transform>(true)) { if (c.GetComponent<Collider>()) continue; c.gameObject.layer = SidPerf.DetailLayer; detail++; } }
            foreach (var n in new[] { "Meadow tufts", "Butterflies and petals" }) { var g = GameObject.Find(n); if (g) DetailLayer(g.transform); }
            var roots = new List<Transform> { SidneyTownBuilder.PropsRoot };
            foreach (var n in new[] { "Garden dressing", "Cottage polish", "Pocket gardens" }) { var g = GameObject.Find(n); if (g) roots.Add(g.transform); }
            foreach (var root in roots)
                foreach (Transform t in root)
                {
                    if (t.name.StartsWith("flower_clump") || t.name.StartsWith("grass_tuft")) { DetailLayer(t); continue; }
                    if (t.GetComponent<LODGroup>() || t.GetComponentInChildren<SidneyLamp>() || t.name == "Meadow tufts") continue;
                    var rs = t.GetComponentsInChildren<Renderer>().Where(r => !(r is ParticleSystemRenderer)).ToArray();
                    if (rs.Length == 0) continue;
                    var b = rs[0].bounds; foreach (var r in rs) b.Encapsulate(r.bounds);
                    if (b.size.magnitude > 30) continue;                 // big merged meshes: leave to frustum culling
                    var lg = t.gameObject.AddComponent<LODGroup>();
                    lg.SetLODs(new[] { new LOD(b.size.y < 1.2f ? 0.02f : 0.012f, rs) });
                    lg.RecalculateBounds();
                    // little things don't need to throw shadows
                    if (b.size.magnitude < 1.0f) foreach (var r in rs) r.shadowCastingMode = ShadowCastingMode.Off;
                    groups++;
                }
            Log.Add("culling: " + groups + " prop LOD groups, " + detail + " objects on the Detail layer");
        }

        // =====================================================================================================
        // benches: nothing standing right in front of the seat (a lamp post, a tree trunk, a bin)
        // =====================================================================================================
        static void BenchViews()
        {
            int moved = 0;
            bool Clear(Vector3 p, Vector3 facing, Transform self)
            {
                foreach (var h in Physics.SphereCastAll(p + Vector3.up * 0.7f, 0.3f, facing, 1.5f, GroundMask, QueryTriggerInteraction.Ignore))
                {
                    if (h.transform.IsChildOf(self) || h.distance < 0.35f) continue;
                    if (h.collider is MeshCollider mc && (mc.name.StartsWith("Ground") || mc.name.StartsWith("Surface") || mc.name.StartsWith("Land"))) continue;
                    if (h.collider.GetComponentInParent<SidWalker>() || h.collider.GetComponentInParent<SidNPC>()) continue;
                    return false;
                }
                return true;
            }
            foreach (Transform t in SidneyTownBuilder.PropsRoot.Cast<Transform>().ToList())
            {
                if (!t.name.StartsWith("bench")) continue;
                var facing = -t.forward; facing.y = 0; facing.Normalize();          // the street bench sitter faces the prop's -Z
                if (Clear(t.position, facing, t)) continue;
                var along = t.right; along.y = 0; along.Normalize();
                foreach (var d in new[] { 0.8f, -0.8f, 1.4f, -1.4f, 2.0f, -2.0f })
                {
                    var p = t.position + along * d;
                    if (SidneySurface.IsRoad(p) || !Clear(p, facing, t)) continue;
                    if (Physics.OverlapBox(p + Vector3.up * 0.55f, new Vector3(0.9f, 0.3f, 0.25f), t.rotation, GroundMask, QueryTriggerInteraction.Ignore)
                        .Any(c => !c.transform.IsChildOf(t) && !(c is MeshCollider mc && (mc.name.StartsWith("Ground") || mc.name.StartsWith("Surface") || mc.name.StartsWith("Land"))))) continue;
                    t.position = p; moved++; Physics.SyncTransforms();
                    break;
                }
            }
            Log.Add("benches nudged clear of lamp posts / trunks: " + moved);
        }

        // =====================================================================================================
        // seats: measure each seat's real height so people sit on it, not in it
        // =====================================================================================================
        static void SeatHeights()
        {
            int measured = 0;
            var temps = new List<GameObject>(); probeCache.Clear();
            foreach (var it in UnityEngine.Object.FindObjectsByType<SidInteractable>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (it.kind != SidKind.Seat || !it.seat) continue;
                var owner = it.seat.parent; if (!owner || owner.GetComponentInParent<SidHome>()) continue;
                float top = MeasureTop(owner, it.seat.position, temps);
                if (top > 0.15f && top < 0.95f) { it.seatTop = top; measured++; }
            }
            foreach (var g in temps) if (g) UnityEngine.Object.DestroyImmediate(g);
            // the cottage's furniture is spawned at runtime: measure each sittable prefab once
            var home = UnityEngine.Object.FindAnyObjectByType<SidHome>();
            if (home && home.prefabs != null)
            {
                var ids = new List<string>(); var tops = new List<float>();
                foreach (var pf in home.prefabs)
                {
                    if (!pf) continue;
                    string id = pf.name;
                    if (!(id.Contains("sofa") || id.Contains("chair") || id.Contains("bench") || id.Contains("armchair"))) continue;
                    var go = (GameObject)PrefabUtility.InstantiatePrefab(pf); go.transform.position = new Vector3(0, -400, 0);
                    Physics.SyncTransforms();
                    var t2 = new List<GameObject>(); probeCache.Clear();
                    float top = MeasureTop(go.transform, go.transform.TransformPoint(new Vector3(id.Contains("sofa") ? 0.45f : 0, 0, 0.05f)), t2);
                    foreach (var g in t2) if (g) UnityEngine.Object.DestroyImmediate(g);
                    UnityEngine.Object.DestroyImmediate(go);
                    if (top > 0.15f && top < 0.95f) { ids.Add(id); tops.Add(top); }
                }
                home.seatIds = ids.ToArray(); home.seatTops = tops.ToArray();
                Log.Add("cottage seat heights: " + string.Join(", ", ids.Select((x, i) => x + " " + tops[i].ToString("0.00"))));
            }
            Log.Add("seat heights measured: " + measured);
        }

        static readonly Dictionary<Transform, List<Collider>> probeCache = new Dictionary<Transform, List<Collider>>();
        static float MeasureTop(Transform owner, Vector3 at, List<GameObject> temps)
        {
            if (!probeCache.TryGetValue(owner, out var mine))
            {
                mine = new List<Collider>();
                foreach (var mf in owner.GetComponentsInChildren<MeshFilter>(true))
                {
                    if (!mf.sharedMesh) continue;
                    var g = new GameObject("_seatprobe"); g.layer = TempLayer; g.transform.SetParent(mf.transform, false);
                    var mc = g.AddComponent<MeshCollider>(); mc.sharedMesh = mf.sharedMesh; mine.Add(mc); temps.Add(g);
                }
                probeCache[owner] = mine;
                Physics.SyncTransforms();
            }
            float best = -1; var baseY = at.y;
            foreach (var o in new[] { Vector3.zero, new Vector3(0.06f, 0, 0), new Vector3(-0.06f, 0, 0) })
                foreach (var h in Physics.RaycastAll(at + o + Vector3.up * 1.2f, Vector3.down, 1.5f, 1 << TempLayer, QueryTriggerInteraction.Collide))
                {
                    if (!mine.Contains(h.collider)) continue;
                    float top = h.point.y - baseY;
                    if (top < 0.95f && top > best) best = top;
                }
            return best;
        }
    }
}
