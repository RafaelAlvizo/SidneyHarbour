using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using SidneyHarbor.Game;
using Object = UnityEngine.Object;

namespace SidneyHarbor.EditorTools
{
    /// <summary>The department store's purchasable items, from Blender to the game (the producer of everything under
    /// Assets/Sidney/Resources/DepartmentStore/Items and /Previews and of Resources/DepartmentStore/dept_items.json):
    /// · reads the master list (Tools/art_scripts/art/dept_items/spec.json: id, name, section, room, category, mount...) and the
    ///   Blender export's data (Assets/Sidney/DepartmentStore/Items/Models/dept_items_*.json: surfaces, seats, what it does);
    /// · imports each model (Assets/Sidney/DepartmentStore/Items/Models/&lt;id&gt;.fbx) at real scale, maps its material names onto
    ///   the shared town materials (vertex-coloured Sidney/Lit) and makes a textured material for every TX_&lt;texture&gt; picture;
    /// · saves a prefab per item, Resources/DepartmentStore/Items/&lt;id&gt;.prefab (a hanging piece gets its model under "Hang" at
    ///   SidDeptItems.CeilingHeight and a SidDeptCeilingMount), and measures its bounds;
    /// · renders a transparent preview, Resources/DepartmentStore/Previews/&lt;id&gt;.png, in the game's own lighting;
    /// · writes the runtime manifest the game reads (SidDeptItems) and a report (Reports/Sidney/DepartmentStore/items-install.txt).
    /// Idempotent; run it after make_dept_items.py:
    ///   Tools/run_unity_on_d.ps1 -Method SidneyHarbor.EditorTools.SidneyDeptItems.Install -Graphics</summary>
    public static class SidneyDeptItems
    {
        const string Spec = "Tools/art_scripts/art/dept_items/spec.json";
        const string Dir = "Assets/Sidney/DepartmentStore/Items/";
        const string Models = Dir + "Models/", Textures = Dir + "Textures/", Mats = Dir + "Materials/";
        const string Res = "Assets/Sidney/Resources/DepartmentStore/";
        const string PrefabDir = Res + "Items/", PreviewDir = Res + "Previews/";
        const string ManifestPath = Res + "dept_items.json";
        const string Report = "Reports/Sidney/DepartmentStore/items-install.txt";
        const int PreviewSize = 384;
        static readonly List<string> Log = new List<string>();

        [MenuItem("Sidney Harbor/Department Store/Install Items (models, prefabs, previews)")]
        public static void Install() => Run(true);
        [MenuItem("Sidney Harbor/Department Store/Install Items without previews")]
        public static void InstallNoPreviews() => Run(false);

        static void Run(bool previews)
        {
            Log.Clear();
            Directory.CreateDirectory(Path.GetDirectoryName(Report));
            bool ok = false;
            try
            {
                foreach (var d in new[] { Mats, PrefabDir, PreviewDir }) Directory.CreateDirectory(d);
                AssetDatabase.Refresh();
                var spec = (Dictionary<string, object>)SidneyJson.Parse(File.ReadAllText(Spec));
                var items = spec.L("items").Cast<Dictionary<string, object>>().OrderBy(i => i.I("order")).ToList();
                var meta = new Dictionary<string, Dictionary<string, object>>();
                foreach (var f in Directory.GetFiles(Models, "dept_items_*.json"))
                    foreach (var kv in (Dictionary<string, object>)SidneyJson.Parse(File.ReadAllText(f)))
                        meta[kv.Key] = kv.Value as Dictionary<string, object>;
                ImportTextures();
                var built = new List<(Dictionary<string, object> spec, Dictionary<string, object> meta, GameObject prefab, Bounds box)>();
                int missing = 0;
                foreach (var it in items)
                {
                    string id = it.S("id");
                    string fbx = Models + id + ".fbx";
                    if (!File.Exists(fbx)) { Log.Add("MISSING model " + fbx); missing++; continue; }
                    meta.TryGetValue(id, out var m);
                    var model = ImportModel(fbx);
                    if (!model) { Log.Add("FAILED import " + fbx); missing++; continue; }
                    var (prefab, box) = MakePrefab(id, it.S("mount"), model);
                    built.Add((it, m, prefab, box));
                    CheckAxes(id, it.S("mount"), m, box);
                }
                AssetDatabase.SaveAssets();
                if (previews) RenderPreviews(built.Select(b => (b.spec.S("id"), b.spec.S("mount"), b.prefab)).ToList());
                WriteManifest(built.Select(b => (b.spec, b.meta, b.box)).ToList());
                AssetDatabase.SaveAssets(); AssetDatabase.Refresh();
                Log.Insert(0, "items " + built.Count + " of " + items.Count + (missing > 0 ? ", MISSING " + missing : "") + (previews ? ", previews rendered" : ", previews skipped"));
                ok = missing == 0;
                Log.Add(ok ? "OK" : "INCOMPLETE");
            }
            catch (Exception e) { Log.Add("EXCEPTION " + e); Debug.LogException(e); }
            File.WriteAllLines(Report, Log);
            foreach (var l in Log) Debug.Log("SIDNEY_DEPT_ITEMS " + l);
            if (Application.isBatchMode && !ok) EditorApplication.Exit(1);
        }

        // ------------------------------------------------------------------ textures, materials, models
        static void ImportTextures()
        {
            if (!Directory.Exists(Textures)) return;
            foreach (var f in Directory.GetFiles(Textures, "*.png"))
            {
                var p = f.Replace('\\', '/');
                AssetDatabase.ImportAsset(p, ImportAssetOptions.ForceSynchronousImport);
                var ti = AssetImporter.GetAtPath(p) as TextureImporter; if (!ti) continue;
                // Repeat: some prints tile (quilt UVs in metres); the pictures use UV 0..1 and don't mind
                bool change = ti.textureType != TextureImporterType.Default || !ti.mipmapEnabled || ti.maxTextureSize != 1024 || ti.anisoLevel != 4 || !ti.sRGBTexture || ti.wrapMode != TextureWrapMode.Repeat;
                if (!change) continue;
                ti.textureType = TextureImporterType.Default; ti.mipmapEnabled = true; ti.maxTextureSize = 1024; ti.anisoLevel = 4; ti.sRGBTexture = true;
                ti.wrapMode = TextureWrapMode.Repeat; ti.textureCompression = TextureImporterCompression.Compressed;
                ti.SaveAndReimport();
            }
        }

        /// <summary>A picture's material: TX_&lt;texture&gt; shows Items/Textures/&lt;texture&gt;.png (Standard, matte).</summary>
        static Material TexMat(string name)
        {
            string path = Mats + name + ".mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!m) { m = new Material(Shader.Find("Standard")); AssetDatabase.CreateAsset(m, path); }
            var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(Textures + name.Substring(3) + ".png");
            if (!tex) Log.Add("no texture for " + name);
            m.shader = Shader.Find("Standard");
            m.SetTexture("_MainTex", tex); m.color = Color.white;
            m.SetFloat("_Glossiness", 0.12f); m.SetFloat("_Metallic", 0f);
            m.DisableKeyword("_EMISSION"); m.SetColor("_EmissionColor", Color.black);
            m.enableInstancing = true;
            EditorUtility.SetDirty(m);
            return m;
        }

        static GameObject ImportModel(string path)
        {
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            var imp = AssetImporter.GetAtPath(path) as ModelImporter; if (!imp) return null;
            bool reimport = false;
            if (Math.Abs(imp.globalScale - 1f) > 1e-4f || !imp.useFileScale || imp.importAnimation || imp.importCameras || imp.importLights || imp.isReadable
                || imp.materialImportMode != ModelImporterMaterialImportMode.ImportStandard || imp.meshCompression != ModelImporterMeshCompression.Low || imp.addCollider)
            {
                imp.globalScale = 1f; imp.useFileScale = true; imp.importAnimation = false; imp.importCameras = false; imp.importLights = false;
                imp.isReadable = false; imp.materialImportMode = ModelImporterMaterialImportMode.ImportStandard; imp.meshCompression = ModelImporterMeshCompression.Low;
                imp.addCollider = false; imp.animationType = ModelImporterAnimationType.None;
                reimport = true;
            }
            var map = imp.GetExternalObjectMap();
            foreach (var name in AssetDatabase.LoadAllAssetsAtPath(path).OfType<Material>().Select(x => x.name).Distinct().ToList())
            {
                var target = name.StartsWith("TX_") ? TexMat(name) : AssetDatabase.LoadAssetAtPath<Material>("Assets/Sidney/Materials/" + name + ".mat");
                if (!target) { Log.Add("no material for " + name + " in " + path); continue; }
                var key = new AssetImporter.SourceAssetIdentifier(typeof(Material), name);
                if (map.TryGetValue(key, out var have) && have == target) continue;
                imp.AddRemap(key, target); reimport = true;
            }
            if (reimport) imp.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<GameObject>(path);
        }

        /// <summary>The item's prefab (root = the item id, pivot on the floor / on the wall / under a hanging piece) and its bounds.</summary>
        static (GameObject, Bounds) MakePrefab(string id, string mount, GameObject model)
        {
            var root = new GameObject(id);
            var inst = (GameObject)PrefabUtility.InstantiatePrefab(model);
            PrefabUtility.UnpackPrefabInstance(inst, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            inst.name = "Model";
            if (mount == "ceiling")
            {
                var hang = new GameObject("Hang").transform; hang.SetParent(root.transform, false); hang.localPosition = new Vector3(0, SidDeptItems.CeilingHeight, 0);
                inst.transform.SetParent(hang, false);
                root.AddComponent<SidDeptCeilingMount>().hang = hang;
            }
            else inst.transform.SetParent(root.transform, false);
            foreach (var r in root.GetComponentsInChildren<Renderer>(true))
            {
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On; r.receiveShadows = true;
                r.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.BlendProbes;
                r.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.BlendProbes;
            }
            var box = new Bounds(); bool first = true;
            foreach (var r in root.GetComponentsInChildren<Renderer>(true)) { if (first) { box = r.bounds; first = false; } else box.Encapsulate(r.bounds); }
            var prefab = PrefabUtility.SaveAsPrefabAsset(root, PrefabDir + id + ".prefab");
            Object.DestroyImmediate(root);
            return (prefab, box);
        }

        /// <summary>Blender +Y (the front) must come out as Unity +Z and Blender x as Unity x: compare the measured bounds with
        /// the export's.</summary>
        static void CheckAxes(string id, string mount, Dictionary<string, object> m, Bounds b)
        {
            float[] Arr(string k) => m?.L(k)?.Select(x => x is double v ? (float)v : 0f).ToArray();
            var mn = Arr("min"); var mx = Arr("max");
            string line = id + "  " + mount + "  size " + b.size.ToString("F2") + "  min " + b.min.ToString("F2") + "  max " + b.max.ToString("F2") + (m != null && m.ContainsKey("tris") ? "  tris " + m.I("tris") : "");
            if (mn != null && mx != null && mn.Length == 3 && mx.Length == 3 && mount != "ceiling")
            {
                bool xOk = Mathf.Abs(b.min.x - mn[0]) < 0.02f && Mathf.Abs(b.max.x - mx[0]) < 0.02f;
                bool zOk = Mathf.Abs(b.min.z - mn[1]) < 0.02f && Mathf.Abs(b.max.z - mx[1]) < 0.02f;
                bool yOk = Mathf.Abs(b.min.y - mn[2]) < 0.02f && Mathf.Abs(b.max.y - mx[2]) < 0.02f;
                if (!(xOk && yOk && zOk)) line += "  AXES? blender min " + string.Join(",", mn.Select(v => v.ToString("F2"))) + " max " + string.Join(",", mx.Select(v => v.ToString("F2")));
            }
            Log.Add(line);
        }

        // ------------------------------------------------------------------ previews
        static void RenderPreviews(List<(string id, string mount, GameObject prefab)> items)
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var cam = SidneyLook.Setup(null);
            SidneyLook.SetTime(14f);
            RenderSettings.fog = false;
            // lamps, screens and candles lit in their pictures (the material glows only at night in town)
            var glow = AssetDatabase.LoadAssetAtPath<Material>("Assets/Sidney/Materials/M_LampGlow.mat");
            float nightOnly = glow ? glow.GetFloat("_NightOnly") : 0;
            if (glow) glow.SetFloat("_NightOnly", 0);
            var layer = cam.GetComponent<UnityEngine.Rendering.PostProcessing.PostProcessLayer>(); if (layer) layer.enabled = false;
            try
            {
                foreach (var (id, mount, prefab) in items)
                {
                    if (!prefab) continue;
                    var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
                    go.transform.position = Vector3.zero; go.transform.rotation = Quaternion.identity;
                    var b = new Bounds(); bool first = true;
                    foreach (var r in go.GetComponentsInChildren<Renderer>()) { if (first) { b = r.bounds; first = false; } else b.Encapsulate(r.bounds); }
                    // the front faces +z: look at it from the front, a little from the right and above (a rug from higher up,
                    // a wall piece nearly straight on, a hanging piece slightly from below)
                    var dir = mount == "wall" ? new Vector3(0.38f, 0.12f, 1f) : mount == "rug" ? new Vector3(0.3f, 1.05f, 0.8f) : mount == "ceiling" ? new Vector3(0.5f, -0.22f, 1f) : new Vector3(0.62f, 0.5f, 1f);
                    dir.Normalize();
                    float fov = 26f;
                    float radius = b.extents.magnitude;
                    float dist = radius / Mathf.Sin(fov * 0.5f * Mathf.Deg2Rad) * 1.02f;
                    cam.nearClipPlane = Mathf.Max(0.01f, dist * 0.05f); cam.farClipPlane = dist * 6f;
                    Shoot(cam, b.center + dir * dist, b.center, fov, PreviewDir + id + ".png");
                    Object.DestroyImmediate(go);
                }
            }
            finally { if (glow) { glow.SetFloat("_NightOnly", nightOnly); EditorUtility.SetDirty(glow); } }
            AssetDatabase.Refresh();
            foreach (var (id, _, _) in items)
            {
                var p = PreviewDir + id + ".png";
                var ti = AssetImporter.GetAtPath(p) as TextureImporter; if (!ti) continue;
                ti.textureType = TextureImporterType.Default; ti.alphaIsTransparency = true; ti.mipmapEnabled = false; ti.maxTextureSize = 512;
                ti.wrapMode = TextureWrapMode.Clamp; ti.textureCompression = TextureImporterCompression.Compressed; ti.npotScale = TextureImporterNPOTScale.None;
                ti.SaveAndReimport();
            }
        }

        /// <summary>Render twice, on black and on white, and take the alpha from the difference (deferred shading writes no alpha
        /// of its own, and keying out one colour would eat dark models).</summary>
        static void Shoot(Camera cam, Vector3 pos, Vector3 look, float fov, string file)
        {
            int S = PreviewSize;
            cam.transform.position = pos; cam.transform.LookAt(look); cam.fieldOfView = fov;
            cam.clearFlags = CameraClearFlags.SolidColor;
            Color32[] Grab(Color bg)
            {
                cam.backgroundColor = bg;
                var rt = new RenderTexture(S, S, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 };
                cam.targetTexture = rt; cam.Render(); cam.Render();
                RenderTexture.active = rt;
                var t = new Texture2D(S, S, TextureFormat.RGBA32, false); t.ReadPixels(new Rect(0, 0, S, S), 0, 0); t.Apply();
                var px = t.GetPixels32();
                RenderTexture.active = null; cam.targetTexture = null; Object.DestroyImmediate(rt); Object.DestroyImmediate(t);
                return px;
            }
            var onBlack = Grab(new Color(0, 0, 0, 0)); var onWhite = Grab(new Color(1, 1, 1, 0));
            var outPx = new Color32[onBlack.Length];
            for (int i = 0; i < outPx.Length; i++)
            {
                var k = onBlack[i]; var w = onWhite[i];
                float a = 1f - ((w.r - k.r) + (w.g - k.g) + (w.b - k.b)) / (3f * 255f);
                a = Mathf.Clamp01(a);
                if (a < 0.02f) { outPx[i] = new Color32(0, 0, 0, 0); continue; }
                outPx[i] = new Color32((byte)Mathf.Clamp(k.r / a, 0, 255), (byte)Mathf.Clamp(k.g / a, 0, 255), (byte)Mathf.Clamp(k.b / a, 0, 255), (byte)Mathf.RoundToInt(a * 255));
            }
            var tex = new Texture2D(S, S, TextureFormat.RGBA32, false); tex.SetPixels32(outPx); tex.Apply();
            File.WriteAllBytes(file, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
        }

        // ------------------------------------------------------------------ the runtime manifest
        static void WriteManifest(List<(Dictionary<string, object> spec, Dictionary<string, object> meta, Bounds box)> items)
        {
            var sb = new StringBuilder();
            sb.Append("{\n \"note\": \"Written by SidneyDeptItems.Install from Tools/art_scripts/art/dept_items/spec.json and the Blender export. The asset side of the department store items; prices and availability are in Firebase (sidneyHarbor/store/items).\",\n \"version\": 1,\n \"items\": [\n");
            string F(float v) => v.ToString("0.###", CultureInfo.InvariantCulture);
            string Q(string s) => SidFirebase.Json(s ?? "");
            for (int i = 0; i < items.Count; i++)
            {
                var (s, m, b) = items[i];
                string id = s.S("id");
                var parts = new List<string>
                {
                    "\"id\": " + Q(id), "\"name\": " + Q(s.S("name")), "\"section\": " + Q(s.S("section")), "\"room\": " + Q(s.S("room")),
                    "\"category\": " + Q(s.S("category")), "\"description\": " + Q(s.S("description")), "\"order\": " + s.I("order"),
                    "\"mount\": " + Q(s.S("mount")), "\"group\": " + Q(s.S("group")),
                    "\"prefab\": " + Q("DepartmentStore/Items/" + id), "\"preview\": " + Q("DepartmentStore/Previews/" + id),
                    "\"box\": [" + string.Join(", ", new[] { b.min.x, b.min.y, b.min.z, b.max.x, b.max.y, b.max.z }.Select(F)) + "]",
                };
                if (m != null)
                {
                    float st = m.F("surfaceTop");
                    var r = m.L("surfaceRect")?.Select(x => x is double v ? (float)v : 0f).ToArray();
                    if (st > 0.05f && r != null && r.Length == 4) { parts.Add("\"surfaceTop\": " + F(st)); parts.Add("\"surfaceRect\": [" + string.Join(", ", r.Select(F)) + "]"); }      // Blender (x, y) is Unity (x, z)
                    var use = m.S("use");
                    if (!string.IsNullOrEmpty(use)) parts.Add("\"use\": " + Q(use));
                    var seats = m.L("seats")?.OfType<List<object>>().Where(x => x.Count >= 3).ToList();
                    if (seats != null && seats.Count > 0) parts.Add("\"seats\": [" + string.Join(", ", seats.Select(x => "[" + string.Join(", ", x.Take(3).Select(v => F(v is double d ? (float)d : 0f))) + "]")) + "]");
                    if (m.ContainsKey("tris")) parts.Add("\"tris\": " + m.I("tris"));
                }
                sb.Append("  {").Append(string.Join(", ", parts)).Append(i < items.Count - 1 ? "},\n" : "}\n");
            }
            sb.Append(" ]\n}\n");
            File.WriteAllText(ManifestPath, sb.ToString());
            AssetDatabase.ImportAsset(ManifestPath, ImportAssetOptions.ForceSynchronousImport);
            // the game reads it back the same way
            var check = new List<SidDeptItemDef>(); SidDeptItems.Parse(sb.ToString(), check);
            Log.Add("manifest " + ManifestPath + ": " + check.Count + " items (" + string.Join(", ", check.GroupBy(c => c.section).Select(g => g.Key + " " + g.Count())) + ")");
        }
    }
}
