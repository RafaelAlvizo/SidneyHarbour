using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using SidneyHarbor.Game;
using Object = UnityEngine.Object;

namespace SidneyHarbor.EditorTools
{
    /// <summary>The Sidney Library, directly east of Morning Tide Coffee House on Beacon Avenue (the approved Library concept:
    /// exterior, interior and floor plan; see Reports/Sidney/Library/README.md).  One producer for the whole venue
    /// (TOWN_RULES §4), built the way Morning Tide is:
    /// · the building: the library's shop POI hands its lot to the venue ("venue": cozy_library_0, "front": the facade line).
    ///   SidneyRebuild cuts the old corner building out of the merged chunk meshes (venue lots; CutVenueLots on the saved
    ///   scene); this removes what it left (its storybook kit building, its shell collider, its a-board) and builds the
    ///   venue itself.  No Blender is needed: the building is drawn here from vertex-coloured boxes (<see cref="MB"/>), as
    ///   the shops' street fronts and furniture are;
    /// · the street front: the arched sign board, the display windows (WIN-2: a shallow lit bookshelf display, never a
    ///   room), the arched door with its striped awning and lanterns, hydrangea planters, a bench, the chalkboard;
    /// · the room below the town (SidneyLibraryRoom.cs), laid out as the approved floor plan;
    /// · interaction points (SidKind.Library) and zones (SidLibraryZone) for the library gameplay to come.
    /// Runs inside SidneyPolish.Run on every town build and, for the saved scene, from InstallLibrary (idempotent).</summary>
    public static partial class SidneyPolish
    {
        const string LibRootName = SidLibrary.VenueName;
        const string LibKit = "cozy_library_0";
        const string LibGen = "Assets/Sidney/Town/Generated/Library";
        const string LibMats = "Assets/Sidney/Library/Materials/";
        const string LibTex = "Assets/Sidney/Library/Textures/";
        const float LibRoomY = -104f;                       // below the café (-92), the restaurant (-80), the arcade (-68) and every other room
        const float LibW = 10.2f, LibD = 17.6f, LibEave = 4.5f;
        static readonly List<string> LibLog = new List<string>();
        static Material libGlow, libSkyDay, libSkyDusk, libUph, libGlassMat;

        // palette (the approved concept: peach stucco, cream trim, sage green roof, door, awning and sign, gold, warm wood)
        static readonly Color LWall = H("#F0D2AA"), LTrim = H("#FBEBD1"), LStone = H("#D6BF9C"), LGreen = H("#587C64"), LGreenDk = H("#3F604D"),
            LGold = H("#E0A02E"), LRoof = H("#4E7B6C"), LRib = H("#648F80"), LBrass = H("#C79A3B"), LWood = H("#C98038"), LWoodDk = H("#A9632B"),
            LWoodLt = H("#E39A48"), LCream = H("#F7E9CF"), LBrick = H("#E2C3A0");
        static readonly string[] LSpines = { "#F2A3A3", "#A9CBA0", "#9DB6DB", "#F4D589", "#C9AEDD", "#EBD3B0", "#E8876F", "#7FB5A6", "#D98AA6", "#B7C97A" };

        // ------------------------------------------------------------------ entry points
        [MenuItem("Sidney Harbor/Install Sidney Library (saved scene)")]
        public static void InstallLibrary()
        {
            LibLog.Clear();
            Directory.CreateDirectory("Reports/Sidney/Library");
            try
            {
                var scene = EditorSceneManager.OpenScene("Assets/Sidney/Scenes/Sidney.unity", OpenSceneMode.Single);
                var town = GameObject.Find("Sidney (town)");
                if (!town) throw new Exception("Sidney (town) not found in the saved scene");
                SidneyTownBuilder.Root = town.transform;
                SidneyTownBuilder.LoadLayout();
                SidneyCozyTown.LoadData();
                toy = SidneyCozyTown.ToyMat("M_InteriorToy", Color.white);
                glow = SidneyCozyTown.StdMat("M_InteriorGlow", SidUI.Hex("#FFF3D6"), new Color(2.4f, 1.9f, 1.2f));
                glass = SidneyCozyTown.StdMat("M_DisplayGlass", SidUI.Hex("#DDEFF4"), new Color(0.12f, 0.16f, 0.18f));
                signFont = AssetDatabase.LoadAssetAtPath<Font>("Assets/Sidney/Resources/Fonts/Nunito-ExtraBold.ttf");
                if (rng == null) rng = new System.Random(909);
                MarkerArt();
                var game = GameObject.Find("Sidney Game");
                var portals = game ? game.transform.Find("Lived-in pass/Rooms behind doors") : null;
                if (!portals) throw new Exception("Sidney Game/Lived-in pass/Rooms behind doors not found");
                SidneyRebuild.Log.Clear();
                int cut = SidneyRebuild.CutVenueLots(town.transform);
                LibLog.Add("old building: " + cut + " triangles cut from the chunk meshes (all venue lots; 0 once they are empty)");
                LibLog.AddRange(SidneyRebuild.Log);
                LibClearOld(town.transform, game.transform);
                Physics.SyncTransforms();
                Library(portals);
                EditorSceneManager.MarkSceneDirty(scene); EditorSceneManager.SaveScene(scene); AssetDatabase.SaveAssets();
                LibLog.Add("OK");
            }
            catch (Exception e) { LibLog.Add("EXCEPTION " + e); Debug.LogException(e); }
            File.WriteAllLines("Reports/Sidney/Library/install.txt", LibLog);
            foreach (var l in LibLog) Debug.Log("SIDNEY_LIBRARY " + l);
            if (Application.isBatchMode) EditorApplication.Exit(LibLog.LastOrDefault() == "OK" ? 0 : 1);
        }

        static Dictionary<string, object> LibPoi() => SidneyTownBuilder.Layout.L("pois").Cast<Dictionary<string, object>>()
            .FirstOrDefault(p => p.S("kind") == "shop" && p.S("id") == SidLibrary.StoreId && p.Has("venue"));

        /// <summary>The saved scene only: what the old corner building left on the lot (its storybook kit building, its
        /// layout shell collider, the a-board on its pavement).  A rebuild never makes them (the data has no collider, no
        /// a-board, and the lot is a venue lot, so no kit is picked for it).</summary>
        static void LibClearOld(Transform town, Transform game)
        {
            var poi = LibPoi(); if (poi == null) throw new Exception("no library shop POI with a venue in sidney_layout.json");
            var F = CafeFrontFrame(poi); var inv = F.inverse;
            var sz = poi.L("size"); float hw = (float)(double)sz[0] / 2 + 0.8f, depth = (float)(double)sz[1] + 1.2f;
            bool InFootprint(Vector3 p) { var l = inv.MultiplyPoint3x4(p); return Mathf.Abs(l.x) < hw && l.z < 0.4f && l.z > -depth; }
            bool OnFrontage(Vector3 p) { var l = inv.MultiplyPoint3x4(p); return Mathf.Abs(l.x) < hw + 0.5f && l.z >= -0.5f && l.z < 4.5f; }
            // the kit building of the old corner shop: a top-level "cozy_*" object under a buildings folder whose pivot (the
            // centre of its front wall) is on the lot's front line
            foreach (var t in town.GetComponentsInChildren<Transform>(true).Where(t => t.name.StartsWith("cozy_") && t.parent && t.parent.name.IndexOf("building", StringComparison.OrdinalIgnoreCase) >= 0).ToList())
            {
                if (!t) continue;
                var l = inv.MultiplyPoint3x4(t.position);
                if (Mathf.Abs(l.x) < 12f && Mathf.Abs(l.z) < 8f) LibLog.Add("candidate " + t.name + " (parent " + t.parent.name + ") at " + t.position.ToString("F2") + ", front-local " + l.ToString("F2"));
                if (t.name == LibKit) { Object.DestroyImmediate(t.gameObject); LibLog.Add("removed the earlier library building"); continue; }
                if (Mathf.Abs(l.x) < 1.6f && Mathf.Abs(l.z) < 3.5f && !t.name.StartsWith("cozy_cafe"))
                { LibLog.Add("removed the old corner building " + t.name + " at " + t.position.ToString("F2")); Object.DestroyImmediate(t.gameObject); }
            }
            var cols = town.Find("Colliders");
            if (cols)
                foreach (var t in cols.Cast<Transform>().Where(t => t.name.StartsWith("Collider") && InFootprint(t.position)).ToList())
                { LibLog.Add("removed shell collider at " + t.position.ToString("F1")); Object.DestroyImmediate(t.gameObject); }
            foreach (var t in town.GetComponentsInChildren<Transform>(true).Where(t => t && t.name.StartsWith("a_board") && OnFrontage(t.position)).ToList())
            { LibLog.Add("removed " + t.name + " on the old shop's pavement at " + t.position.ToString("F1")); Object.DestroyImmediate(t.gameObject); }
        }

        // ------------------------------------------------------------------ the venue
        internal static void Library(Transform portals)
        {
            var poi = LibPoi();
            if (poi == null) { Log.Add("library: no library shop POI with a venue"); LibLog.Add("no venue POI"); return; }
            foreach (var old in portals.Cast<Transform>().Where(t => t.name == LibRootName).ToList()) Object.DestroyImmediate(old.gameObject);
            var keepDir = emitDir; int keepCount = meshCount;
            if (AssetDatabase.IsValidFolder(LibGen)) AssetDatabase.DeleteAsset(LibGen);
            Directory.CreateDirectory(LibGen); Directory.CreateDirectory(LibMats); Directory.CreateDirectory(LibTex);
            AssetDatabase.Refresh();
            emitDir = LibGen; meshCount = 0;
            try
            {
                CafeAssets();               // the café's furniture models and materials, reused (armchairs, tables, plants, planters, sconces)
                LibAssets();
                libRng = new System.Random(1717);
                var building = LibBuilding(CafeFrontFrame(poi));
                var root = new GameObject(LibRootName).transform; root.SetParent(portals);
                var f = building.forward; f.y = 0; f.Normalize();
                var room = LibRoom(root, building.position - f * 6f, Quaternion.LookRotation(f).eulerAngles.y, out var arrive, out var roomRoot);
                LibFront(root, building, arrive, out var outside);
                var exit = Door(roomRoot, room.L(0, 1.0f, room.hd - 0.35f), "Back out to " + SidneyTownBuilder.ShopStreet(SidLibrary.StoreId), "Leave", outside, false, 1.8f);
                foreach (var z in roomRoot.GetComponentsInChildren<SidLibraryZone>(true).Where(z => z.kind == SidLibraryZone.Kind.Entrance)) z.points = new[] { exit };
                var st = root.gameObject.AddComponent<SidStore>(); st.id = SidLibrary.StoreId; st.label = LibRootName; st.kind = SidStore.Kind.Shop;
                st.outside = outside; st.room = roomRoot.GetComponent<SidRoom>();
                var venue = root.gameObject.AddComponent<SidLibrary>(); venue.store = st;
                var views = roomRoot.GetComponentsInChildren<Renderer>(true).Where(r => r.name == "Window view").ToArray();
                venue.streetViews = views.Where(r => r.sharedMaterial == cafeDay || r.sharedMaterial == cafeDusk).ToArray();
                venue.skyViews = views.Where(r => r.sharedMaterial == libSkyDay || r.sharedMaterial == libSkyDusk).ToArray();
                venue.streetDay = cafeDay; venue.streetDusk = cafeDusk; venue.skyDay = libSkyDay; venue.skyDusk = libSkyDusk;
                var its = root.GetComponentsInChildren<SidInteractable>(true);
                Log.Add("library: " + LibRootName + " in " + building.name + " at " + building.position.ToString("F1") + ", " + its.Count(i => i.kind == SidKind.Library && i.id == "seat") + " seats, room at y " + LibRoomY);
                LibLog.Add("venue " + building.name + " at " + building.position.ToString("F2") + " yaw " + building.eulerAngles.y.ToString("F0")
                    + "; seats inside " + its.Count(i => i.kind == SidKind.Library && i.id == "seat") + ", outside " + its.Count(i => i.kind == SidKind.Seat)
                    + "; shelves " + its.Count(i => i.kind == SidKind.Library && i.id == "shelf") + "; zones " + root.GetComponentsInChildren<SidLibraryZone>(true).Length
                    + "; lights " + roomRoot.GetComponentsInChildren<Light>(true).Length + "; room " + roomRoot.position.ToString("F1"));
            }
            finally { emitDir = keepDir; meshCount = keepCount; }
        }

        // ------------------------------------------------------------------ materials and the window views
        static Material LMat(string name, string shader)
        {
            string path = LibMats + name + ".mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            var sh = Shader.Find(shader); if (!sh) throw new Exception("missing shader " + shader);
            if (!m) { m = new Material(sh); AssetDatabase.CreateAsset(m, path); } else m.shader = sh;
            m.name = name; m.enableInstancing = true;
            EditorUtility.SetDirty(m);
            return m;
        }

        static void LibAssets()
        {
            libGlow = LMat("M_LibraryGlow", "Standard");
            libGlow.color = SidUI.Hex("#FFE9C2"); libGlow.EnableKeyword("_EMISSION"); libGlow.SetColor("_EmissionColor", new Color(2.3f, 1.75f, 1.05f));
            libGlow.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None; libGlow.SetFloat("_Glossiness", 0.3f);
            // the armchairs: the café's tub armchair in the concept's olive upholstery
            var src = AssetDatabase.LoadAssetAtPath<Material>("Assets/Sidney/Materials/M_Upholstery.mat");
            if (src)
            {
                libUph = LMat("M_LibraryUpholstery", src.shader.name);
                libUph.CopyPropertiesFromMaterial(src);
                if (libUph.HasProperty("_Color")) libUph.SetColor("_Color", H("#C9C27E"));
                EditorUtility.SetDirty(libUph);
            }
            var shared = AssetDatabase.LoadAssetAtPath<Material>("Assets/Sidney/Materials/M_GlassClear.mat");
            libGlassMat = AssetDatabase.LoadAssetAtPath<Material>(SidneyScenePolish.KitGlassPath) ?? shared;
            // the painted views through the side and back windows (the sea, the headland and the lighthouse), day and evening
            libSkyDay = LibNeon("M_LibraryViewDay", LibView("T_LibraryViewDay", false), 1.0f, 1f);
            libSkyDusk = LibNeon("M_LibraryViewDusk", LibView("T_LibraryViewDusk", true), 0.95f, 1f);
            AssetDatabase.SaveAssets();
        }

        static Material LibNeon(string name, Texture tex, float boost, float day)
        {
            var m = LMat(name, "Sidney/Neon");
            m.SetTexture("_MainTex", tex); m.SetColor("_Color", Color.white); m.SetFloat("_Boost", boost); m.SetFloat("_Day", day);
            m.SetFloat("_Scan", 0); m.SetFloat("_Pulse", 1); m.SetFloat("_Cull", 2);
            return m;
        }

        /// <summary>A small painted view for the windows: sky, sea, a green headland and the lighthouse.</summary>
        static Texture2D LibView(string name, bool dusk)
        {
            const int W = 256, Hh = 256;
            var px = new Color32[W * Hh];
            Color top = dusk ? H("#3E4A7A") : H("#7DC0EE"), hor = dusk ? H("#F2A26B") : H("#E2F3FA");
            Color sea = dusk ? H("#3F5E86") : H("#5FB0D6"), hill = dusk ? H("#2F4A45") : H("#5E9560"), hill2 = dusk ? H("#3A5A52") : H("#79AE6E");
            for (int y = 0; y < Hh; y++)
                for (int x = 0; x < W; x++)
                {
                    float u = x / (float)W, v = y / (float)Hh;
                    Color c = Color.Lerp(hor, top, Mathf.Clamp01((v - 0.42f) / 0.55f));
                    if (v < 0.40f) c = Color.Lerp(sea, Color.Lerp(sea, hor, 0.5f), Mathf.Clamp01((0.40f - v) / 0.40f) * 0.35f);
                    // headland on the left, a farther one on the right
                    float h1 = 0.40f + 0.16f * Mathf.Exp(-Mathf.Pow((u - 0.18f) / 0.22f, 2)); if (v < h1 && v > 0.33f) c = hill;
                    float h2 = 0.40f + 0.07f * Mathf.Exp(-Mathf.Pow((u - 0.86f) / 0.18f, 2)); if (v < h2 && v > 0.37f) c = hill2;
                    // the lighthouse on the point
                    float lx = 0.62f; if (Mathf.Abs(u - lx) < 0.035f * (1.1f - (v - 0.40f)) && v > 0.40f && v < 0.80f) c = ((int)((v - 0.40f) / 0.10f)) % 2 == 0 ? H("#F8F4EC") : H("#D9534A");
                    if (Mathf.Abs(u - lx) < 0.032f && v >= 0.80f && v < 0.84f) c = H("#FFE9A8");
                    if (Mathf.Abs(u - lx) < 0.042f && v >= 0.84f && v < 0.87f) c = H("#D9534A");
                    // a cloud and a few gulls
                    float cd = Mathf.Pow((u - 0.3f) / 0.16f, 2) + Mathf.Pow((v - 0.78f) / 0.05f, 2); if (cd < 1) c = Color.Lerp(c, dusk ? H("#F6C79A") : Color.white, 0.8f);
                    px[y * W + x] = c;
                }
            var tex = new Texture2D(W, Hh, TextureFormat.RGBA32, false); tex.SetPixels32(px); tex.Apply();
            string path = LibTex + name + ".png";
            File.WriteAllBytes(path, tex.EncodeToPNG()); Object.DestroyImmediate(tex);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            var imp = AssetImporter.GetAtPath(path) as TextureImporter;
            if (imp) { imp.mipmapEnabled = false; imp.wrapMode = TextureWrapMode.Clamp; imp.SaveAndReimport(); }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        // ------------------------------------------------------------------ mesh helpers
        static void LR(MB mb, float x0, float x1, float y0, float y1, float z0, float z1, Color c) =>
            mb.Box(new Vector3((x0 + x1) / 2, (y0 + y1) / 2, (z0 + z1) / 2), new Vector3(x1 - x0, y1 - y0, z1 - z0), c);
        static void BoxM(MB mb, Matrix4x4 M, Vector3 c, Vector3 s, Color col) => mb.Box(M.MultiplyPoint3x4(c), s, col, M.rotation);
        static void CylM(MB mb, Matrix4x4 M, Vector3 baseC, float r, float h, Color col, int seg = 16, float rTop = -1) => mb.Cyl(M.MultiplyPoint3x4(baseC), r, h, col, seg, M.rotation, rTop);

        /// <summary>A stepped half-ellipse in the xy plane (slab thickness z0..z1): the arched pediment, the vault faces.</summary>
        static void LDisc(MB mb, float cx, float cy, float rx, float ry, float z0, float z1, Color col, int n = 10)
        {
            float h = ry / n;
            for (int i = 0; i < n; i++)
            {
                float ym = (i + 0.5f) * h, k = 1f - (ym / ry) * (ym / ry), hwid = rx * Mathf.Sqrt(Mathf.Max(0.0001f, k));
                mb.Box(new Vector3(cx, cy + (i + 0.5f) * h, (z0 + z1) / 2), new Vector3(hwid * 2, h * 1.02f, z1 - z0), col);
            }
        }
        /// <summary>The corners outside a half-ellipse arch, filled with wall (the opening's arched top).</summary>
        static void LArchCorners(MB mb, Matrix4x4 M, float x0, float x1, float ys, float ry, float z0, float z1, Color col, int n = 7)
        {
            float cx = (x0 + x1) / 2, rx = (x1 - x0) / 2, h = ry / n;
            for (int i = 0; i < n; i++)
            {
                float ym = (i + 0.5f) * h, k = 1f - (ym / ry) * (ym / ry), hx = rx * Mathf.Sqrt(Mathf.Max(0f, k));
                if (cx - hx - x0 > 0.001f) BoxM(mb, M, new Vector3((x0 + cx - hx) / 2, ys + (i + 0.5f) * h, (z0 + z1) / 2), new Vector3(cx - hx - x0, h * 1.02f, z1 - z0), col);
                if (x1 - (cx + hx) > 0.001f) BoxM(mb, M, new Vector3((x1 + cx + hx) / 2, ys + (i + 0.5f) * h, (z0 + z1) / 2), new Vector3(x1 - cx - hx, h * 1.02f, z1 - z0), col);
            }
        }
        /// <summary>A half-ellipse band (the arch's frame) made of short tilted boxes.</summary>
        static void LArc(MB mb, Matrix4x4 M, float cx, float cy, float rx, float ry, float thick, float z0, float z1, Color col, int seg = 12)
        {
            for (int k = 0; k < seg; k++)
            {
                float a0 = Mathf.PI * k / seg, a1 = Mathf.PI * (k + 1) / seg;
                var p0 = new Vector2(cx + rx * Mathf.Cos(a0), cy + ry * Mathf.Sin(a0)); var p1 = new Vector2(cx + rx * Mathf.Cos(a1), cy + ry * Mathf.Sin(a1));
                var mid = (p0 + p1) / 2; var d = p1 - p0; float ang = Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg;
                mb.Box(M.MultiplyPoint3x4(new Vector3(mid.x, mid.y, (z0 + z1) / 2)), new Vector3(d.magnitude + thick * 0.6f, thick, z1 - z0), col, M.rotation * Quaternion.Euler(0, 0, ang));
            }
        }

        /// <summary>An arched window drawn on a wall surface (no opening cut): the frame, sill, mullion and transom, plus either
        /// stepped glass (the outside) or wall-coloured corners over a view card (the inside).  <paramref name="M"/> maps the
        /// window's own space (x along the wall, y up, z out of the wall) into the mesh's space.</summary>
        static void LWindowDecal(MB mb, Matrix4x4 M, float hwd, float yb, float ys, float ry, Color frame, Color wallCol, Color? glassCol)
        {
            if (glassCol.HasValue)
            {
                var g = glassCol.Value;
                BoxM(mb, M, new Vector3(0, (yb + ys) / 2, 0.012f), new Vector3(hwd * 2, ys - yb, 0.02f), g);
                if (ry > 0) { int n = 6; float h = ry / n; for (int i = 0; i < n; i++) { float ym = (i + 0.5f) * h, hx = hwd * Mathf.Sqrt(Mathf.Max(0.0001f, 1f - (ym / ry) * (ym / ry))); BoxM(mb, M, new Vector3(0, ys + (i + 0.5f) * h, 0.012f), new Vector3(hx * 2, h * 1.02f, 0.02f), g); } }
            }
            else if (ry > 0) LArchCorners(mb, M, -hwd, hwd, ys, ry, 0.012f, 0.045f, wallCol);
            float top = ys + ry;
            foreach (var s in new[] { -1f, 1f }) BoxM(mb, M, new Vector3(s * hwd, (yb + ys) / 2, 0.07f), new Vector3(0.08f, ys - yb + 0.04f, 0.1f), frame);
            BoxM(mb, M, new Vector3(0, yb - 0.035f, 0.1f), new Vector3(hwd * 2 + 0.2f, 0.07f, 0.16f), LTrim);
            if (ry > 0) LArc(mb, M, 0, ys, hwd, ry, 0.08f, 0.02f, 0.12f, frame);
            else BoxM(mb, M, new Vector3(0, ys + 0.03f, 0.07f), new Vector3(hwd * 2 + 0.08f, 0.08f, 0.1f), frame);
            BoxM(mb, M, new Vector3(0, (yb + top) / 2, 0.08f), new Vector3(0.05f, top - yb, 0.07f), frame);
            BoxM(mb, M, new Vector3(0, yb + (ys - yb) * 0.62f, 0.08f), new Vector3(hwd * 2, 0.045f, 0.07f), frame);
        }

        /// <summary>The books on one shelf tier of a bookcase: spines out, a few leaning, a gap or two.</summary>
        static void LBooks(MB mb, Matrix4x4 M, float x0, float x1, float yFloor, float maxH, float zc, float depth, bool faceBack = false)
        {
            float x = x0 + 0.03f; int guard = 0;
            while (x < x1 - 0.05f && guard++ < 80)
            {
                float bw = 0.022f + (float)libRng.NextDouble() * 0.03f, bh = Mathf.Min(maxH, 0.17f + (float)libRng.NextDouble() * 0.15f);
                var col = H(LSpines[libRng.Next(LSpines.Length)]);
                if (libRng.NextDouble() < 0.06) { x += 0.06f; continue; }
                bool lean = libRng.NextDouble() < 0.05;
                var rot = lean ? Quaternion.Euler(0, 0, -14) : Quaternion.identity;
                mb.Box(M.MultiplyPoint3x4(new Vector3(x + bw / 2, yFloor + bh / 2, zc)), new Vector3(bw, bh, depth), col, M.rotation * rot);
                x += bw + (lean ? 0.07f : 0.004f);
            }
        }

        /// <summary>A wall bookcase (front toward +z in M's space, its back at -d/2): plinth, sides, shelves, books.</summary>
        static void LBookcase(MB mb, Matrix4x4 M, float w, float h, float d, int tiers, bool backPanel = true)
        {
            BoxM(mb, M, new Vector3(0, 0.05f, 0), new Vector3(w, 0.1f, d), LWoodDk);
            foreach (var s in new[] { -1f, 1f }) BoxM(mb, M, new Vector3(s * (w / 2 - 0.02f), h / 2, 0), new Vector3(0.04f, h, d), LWood);
            BoxM(mb, M, new Vector3(0, h - 0.025f, 0), new Vector3(w + 0.04f, 0.05f, d + 0.05f), LWoodLt);
            if (backPanel) BoxM(mb, M, new Vector3(0, h / 2, -d / 2 + 0.01f), new Vector3(w - 0.04f, h - 0.1f, 0.02f), LWoodDk * 0.85f);
            float gap = (h - 0.15f) / tiers;
            for (int i = 0; i < tiers; i++)
            {
                float y = 0.1f + i * gap;
                BoxM(mb, M, new Vector3(0, y + 0.015f, 0), new Vector3(w - 0.08f, 0.03f, d - 0.04f), LWood);
                LBooks(mb, M, -w / 2 + 0.04f, w / 2 - 0.04f, y + 0.03f, gap - 0.07f, 0.02f, d * 0.7f);
            }
        }
    }
}
