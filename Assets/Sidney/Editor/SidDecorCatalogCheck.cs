using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using SidneyHarbor.Game;

namespace SidneyHarbor.EditorTools
{
    /// <summary>Update 2.0 decorating: checks Resources/sidney_catalog.json against the furniture models. Every
    /// Props/furn_*.fbx must have an entry (so it shows in the tray) and every entry a model; the measured box
    /// must still match the mesh (placement, collisions and table tops are computed from it); groups and mounts
    /// must be ones the tray and placement know; tops must lie on the model; icons should exist.  Only furn_*
    /// models are furniture - buildings, people and props never reach the tray.  Read-only: writes
    /// Reports/Sidney/Update2/decor-catalog.txt; in batch mode exits 1 when something is wrong.
    /// Run: -executeMethod SidneyHarbor.EditorTools.SidDecorCatalogCheck.Run</summary>
    public static class SidDecorCatalogCheck
    {
        static readonly string[] Groups = { "beds", "seating", "tables", "storage", "lighting", "plants", "wall", "rugs", "kitchen_bath", "misc" };
        static readonly string[] Mounts = { "floor", "rug", "wall", "surface", "any" };
        static readonly string[] Roles = { "", "bed", "sewing", "sink", "stove", "fridge" };

        [MenuItem("Sidney Harbor/Update 2.0/Check furniture catalog")]
        public static void Run() => Check();

        /// <summary>Like Run, but first rewrites each entry's box / footprint / height from the imported meshes (the
        /// catalogue was measured outside Unity; this makes it match Unity's import exactly).  Only those three
        /// values change, in place, line by line.</summary>
        [MenuItem("Sidney Harbor/Update 2.0/Re-measure furniture catalog")]
        public static void Remeasure()
        {
            const string path = "Assets/Sidney/Resources/sidney_catalog.json";
            var lines = File.ReadAllLines(path); int changed = 0;
            for (int i = 0; i < lines.Length; i++)
            {
                var m = System.Text.RegularExpressions.Regex.Match(lines[i], "\"id\": \"(furn_[a-z0-9_]+)\"");
                if (!m.Success) continue;
                var go = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Sidney/Props/" + m.Groups[1].Value + ".fbx");
                if (!go) continue;
                var b = Measure(go, out bool any); if (!any) continue;
                string F(float v) => System.Math.Round(v, 3).ToString("0.0##", System.Globalization.CultureInfo.InvariantCulture);
                string was = lines[i];
                lines[i] = System.Text.RegularExpressions.Regex.Replace(lines[i], "\"box\": \\[[^\\]]*\\]", "\"box\": [" + string.Join(", ", new[] { b.min.x, b.min.y, b.min.z, b.max.x, b.max.y, b.max.z }.Select(F)) + "]");
                lines[i] = System.Text.RegularExpressions.Regex.Replace(lines[i], "\"footprint\": \\[[^\\]]*\\]", "\"footprint\": [" + F(b.size.x) + ", " + F(b.size.z) + "]");
                lines[i] = System.Text.RegularExpressions.Regex.Replace(lines[i], "\"height\": [-0-9.]+", "\"height\": " + F(b.max.y));
                if (lines[i] != was) changed++;
            }
            File.WriteAllText(path, string.Join("\n", lines) + "\n");
            AssetDatabase.ImportAsset(path);
            Debug.Log("decor catalogue: re-measured " + changed + " entries from the imported models");
            Check();
        }

        static void Check()
        {
            var lines = new List<string>(); int errors = 0, warnings = 0;
            void Err(string s) { lines.Add("FAIL " + s); errors++; }
            void Warn(string s) { lines.Add("WARN " + s); warnings++; }
            var ta = AssetDatabase.LoadAssetAtPath<TextAsset>("Assets/Sidney/Resources/sidney_catalog.json");
            var items = new Dictionary<string, Dictionary<string, object>>();
            if (!ta) Err("Assets/Sidney/Resources/sidney_catalog.json is missing");
            else foreach (var o in ((Dictionary<string, object>)SidneyJson.Parse(ta.text)).L("items")) { var d = (Dictionary<string, object>)o; items[d.S("id")] = d; }
            var models = Directory.GetFiles("Assets/Sidney/Props", "furn_*.fbx").Select(p => p.Replace('\\', '/')).ToList();
            foreach (var path in models)
            {
                string id = Path.GetFileNameWithoutExtension(path);
                var go = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if (!go) { Err(id + ": the model doesn't import"); continue; }
                if (!items.TryGetValue(id, out var d)) { Err(id + ": no catalogue entry, so it never shows in the decorate tray"); continue; }
                var b = Measure(go, out bool any);
                if (!any) { Err(id + ": no meshes"); continue; }
                var box = d.L("box")?.Select(x => x is double v ? (float)v : 0f).ToArray();
                if (box == null || box.Length != 6) Err(id + ": no measured box [minx,miny,minz,maxx,maxy,maxz]");
                else
                {
                    var lo = new Vector3(box[0], box[1], box[2]); var hi = new Vector3(box[3], box[4], box[5]);
                    float off = Mathf.Max((lo - b.min).magnitude, (hi - b.max).magnitude);
                    if (off > 0.03f) Err(id + ": box is " + off.ToString("0.000") + " m from the mesh; measured " + V(b.min) + " .. " + V(b.max));
                }
                string group = d.S("group"), mount = d.S("mount"), role = d.S("essential");
                if (!Groups.Contains(group)) Err(id + ": unknown group '" + group + "'");
                if (!Mounts.Contains(mount)) Err(id + ": unknown mount '" + mount + "'");
                if (!Roles.Contains(role)) Err(id + ": unknown essential role '" + role + "'");
                if (mount == "wall" && b.size.z > 0.2f) Warn(id + ": a wall piece " + b.size.z.ToString("0.00") + " m deep");
                float top = d.F("surfaceTop");
                if (top > 0.05f)
                {
                    var r = d.L("surfaceRect");
                    if (r == null || r.Count != 4) Err(id + ": a surfaceTop without a surfaceRect");
                    else if ((float)(double)r[0] < b.min.x - 0.02f || (float)(double)r[2] > b.max.x + 0.02f || (float)(double)r[1] < b.min.z - 0.02f || (float)(double)r[3] > b.max.z + 0.02f) Err(id + ": its usable top reaches past the model");
                    if (top > b.max.y + 0.02f) Err(id + ": surfaceTop above the model");
                }
                if (d.I("price") <= 0 && string.IsNullOrEmpty(role)) Warn(id + ": free and not essential (it can't be bought, so once put away it only comes back from the bag)");
                if (!File.Exists("Assets/Sidney/Resources/Icons/" + id + ".png")) Warn(id + ": no tray icon (Resources/Icons/" + id + ".png); a drawn placeholder is used");
                foreach (var v in d.L("variants") ?? new List<object>()) if (!(v is string s) || !models.Any(m => m.EndsWith("/" + s + ".fbx"))) Err(id + ": variant " + v + " has no model");
                lines.Add("ok   " + id + "  " + group + "/" + mount + "  " + V(b.min) + " .. " + V(b.max));
            }
            foreach (var id in items.Keys) if (!models.Any(m => m.EndsWith("/" + id + ".fbx"))) Err(id + ": in the catalogue but there's no Props/" + id + ".fbx");
            lines.Insert(0, "decor catalogue check: " + models.Count + " models, " + items.Count + " entries, " + errors + " problems, " + warnings + " warnings");
            Directory.CreateDirectory("Reports/Sidney/Update2");
            File.WriteAllLines("Reports/Sidney/Update2/decor-catalog.txt", lines);
            Debug.Log(string.Join("\n", lines));
            if (Application.isBatchMode) EditorApplication.Exit(errors > 0 ? 1 : 0);
        }

        /// <summary>The model's bounds in its own space, exactly as SidHome.ModelBounds measures them at runtime.</summary>
        static Bounds Measure(GameObject prefab, out bool any)
        {
            var b = new Bounds(); any = false;
            var root = prefab.transform.worldToLocalMatrix;
            foreach (var mf in prefab.GetComponentsInChildren<MeshFilter>(true))
            {
                var mesh = mf.sharedMesh; if (!mesh) continue;
                var m = root * mf.transform.localToWorldMatrix; var mb = mesh.bounds;
                for (int k = 0; k < 8; k++)
                {
                    var c = mb.center + Vector3.Scale(mb.extents, new Vector3((k & 1) == 0 ? -1 : 1, (k & 2) == 0 ? -1 : 1, (k & 4) == 0 ? -1 : 1));
                    var p = m.MultiplyPoint3x4(c);
                    if (!any) { b = new Bounds(p, Vector3.zero); any = true; } else b.Encapsulate(p);
                }
            }
            return b;
        }
        static string V(Vector3 v) => "(" + v.x.ToString("0.000") + ", " + v.y.ToString("0.000") + ", " + v.z.ToString("0.000") + ")";
    }
}
