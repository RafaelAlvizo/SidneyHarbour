using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using SidneyHarbor.Game;
using Object = UnityEngine.Object;

namespace SidneyHarbor.EditorTools
{
    /// <summary>The name over a shop that lives in a kit storefront (Harbour Homes Realty, Saanich Motors).
    ///
    /// It used to hang 3.75 m over the door.  A kit's door is at one end of its shopfront, so the board stuck out past the
    /// corner of the building, and at that height it stood behind the fascia's cornice, which cut the words in two.
    ///
    /// A kit shopfront already has the place for a name: the board on its fascia, over the awning (make_buildings.py's
    /// shopfront; the kit fills it with blocks for lettering).  The shop's sign now covers that board exactly: centred on
    /// the shopfront, as wide and as tall as the kit's board, proud of its lettering and of the cornice above.
    ///
    /// Used by the town build (ShopDoorOutside) and, for the saved scene, by ShopSigns (idempotent).</summary>
    public static partial class SidneyPolish
    {
        const string ShopSignDir = "Assets/Sidney/Town/Generated/ShopSigns";
        /// <summary>How far the sign's frame reaches past the kit's board on every side.</summary>
        const float FasciaCover = 0.03f;
        /// <summary>From the back of a Sign's frame to the plane its lettering stands on (Sign: a 3 cm frame behind a 6 cm board).</summary>
        const float SignDepth = 0.095f;

        /// <summary>Where a sign hangs and how big it is: the middle of its face, the height of its letters, its board.</summary>
        struct SignPlace { public Vector3 pos; public float height, boardW, boardH; }

        /// <summary>The name boards on a kit shopfront's fascia, one per shopfront: centre x, centre height, how far its
        /// lettering stands out from the wall, width and height, in the kit's own measures (make_buildings.py's metadata).</summary>
        static List<float[]> KitSigns(string kitId)
        {
            if (kitSigns == null)
            {
                kitSigns = new Dictionary<string, List<float[]>>();
                var all = (Dictionary<string, object>)SidneyJson.Parse(AssetDatabase.LoadAssetAtPath<TextAsset>("Assets/Sidney/Resources/sidney_buildings_meta.json").text);
                foreach (var kv in all)
                    if (kv.Value is Dictionary<string, object> m && m.TryGetValue("signs", out var raw) && raw is List<object> list)
                        kitSigns[kv.Key] = list.Cast<List<object>>().Select(b => b.Select(v => Convert.ToSingle(v, CultureInfo.InvariantCulture)).ToArray()).Where(b => b.Length >= 5).ToList();
            }
            return kitSigns.TryGetValue(kitId, out var boards) ? boards : null;
        }
        static Dictionary<string, List<float[]>> kitSigns;

        /// <summary>The sign over the fascia board of the shopfront this door is in: it covers the kit's board, with letters
        /// as tall as the board allows and no wider than it.  Null for a kit without such a board (the apartment blocks).</summary>
        static SignPlace? FasciaSign(Transform building, Vector3 door, string text)
        {
            if (string.IsNullOrEmpty(text)) return null;
            var boards = KitSigns(building.name);
            if (boards == null || boards.Count == 0) return null;
            float doorX = building.InverseTransformPoint(door).x;
            var b = boards.OrderBy(s => Mathf.Abs(s[0] - doorX)).First();
            var scale = building.lossyScale; var f = building.forward; f.y = 0; f.Normalize();
            // (Sign: the frame is 5 cm wider than the board all round; the letters fill the board's height, or its width)
            float boardW = b[3] * scale.x + 2 * FasciaCover - 0.1f, boardH = b[4] * scale.y + 2 * FasciaCover - 0.1f;
            float height = Mathf.Min(boardH / 1.9f, boardW / (text.Length * 0.62f + 1.2f));
            return new SignPlace { pos = building.TransformPoint(new Vector3(b[0], b[1], b[2])) + f * SignDepth, height = height, boardW = boardW, boardH = boardH };
        }

        // ------------------------------------------------------------------ entry point (saved scene)
        [MenuItem("Sidney Harbor/Shop signs on the fascia (saved scene)")]
        public static void ShopSigns()
        {
            var log = new List<string>();
            Directory.CreateDirectory("Reports/Sidney/ShopSigns");
            try
            {
                var scene = EditorSceneManager.OpenScene("Assets/Sidney/Scenes/Sidney.unity", OpenSceneMode.Single);
                var town = GameObject.Find("Sidney (town)");
                if (!town) throw new Exception("Sidney (town) not found in the saved scene");
                toy = AssetDatabase.LoadAssetAtPath<Material>("Assets/Sidney/Town/Generated/M_InteriorToy.mat");
                signFont = AssetDatabase.LoadAssetAtPath<Font>("Assets/Sidney/Resources/Fonts/Nunito-ExtraBold.ttf");
                if (!toy || !signFont) throw new Exception("the sign's material or font is missing: build the town first");
                Directory.CreateDirectory(ShopSignDir); AssetDatabase.Refresh();
                var keepDir = emitDir; int keepCount = meshCount;
                emitDir = ShopSignDir; meshCount = 0;
                try
                {
                    var kits = town.GetComponentsInChildren<Transform>(true).Where(t => t.name.StartsWith("cozy_shop") && KitSigns(t.name) != null && KitDoors(t.name) != null).ToList();
                    var stores = Object.FindObjectsByType<SidStore>(FindObjectsInactive.Include, FindObjectsSortMode.None);
                    var meta = (Dictionary<string, object>)SidneyJson.Parse(AssetDatabase.LoadAssetAtPath<TextAsset>("Assets/Sidney/Resources/sidney_buildings_meta.json").text);
                    foreach (var spec in ClosedShops)
                    {
                        var store = stores.FirstOrDefault(s => s.id == spec.id);
                        if (!store || !store.outside) { log.Add("SKIP " + spec.label + ": no such shop in the scene"); continue; }
                        // the kit it lives in: the one whose door (ShopDoorOutside: the door nearest the middle) is 1.7 m behind
                        // the shop's spot on the pavement
                        Transform kit = null; var front = Vector3.zero;
                        foreach (var k in kits)
                        {
                            var d = KitDoors(k.name).OrderBy(p => Mathf.Abs(p.x)).First();
                            var at = k.TransformPoint(new Vector3(d.x, 0, d.y + 0.045f)); var kf = k.forward; kf.y = 0; kf.Normalize();
                            var gap = at + kf * 1.7f - store.outside.position; gap.y = 0;
                            if (gap.magnitude < 0.5f) { kit = k; front = at; break; }
                        }
                        if (!kit) { log.Add("FAIL " + spec.label + ": no kit storefront behind its door at " + store.outside.position.ToString("F1")); continue; }
                        var place = FasciaSign(kit, front, spec.sign);
                        if (!place.HasValue) { log.Add("FAIL " + spec.label + ": " + kit.name + " has no fascia board"); continue; }
                        var f = kit.forward; f.y = 0; f.Normalize();
                        // the sign as it is goes (with the mesh the town build or an earlier run of this pass gave its board)
                        int slot = -1;
                        foreach (var old in store.transform.Cast<Transform>().Where(t => t.name == "Sign " + spec.sign).ToList())
                        {
                            if (slot < 0) slot = old.GetSiblingIndex();
                            log.Add(spec.label + ": the sign was at " + kit.InverseTransformPoint(old.position).ToString("F2") + " in " + kit.name + "'s own measures (" + old.position.ToString("F2") + ")");
                            foreach (var mf in old.GetComponentsInChildren<MeshFilter>(true))
                            {
                                string path = mf.sharedMesh ? AssetDatabase.GetAssetPath(mf.sharedMesh) : null;
                                if (!string.IsNullOrEmpty(path) && path.StartsWith(GenDir + "/") && Path.GetFileName(path).EndsWith("_Board.asset")) { AssetDatabase.DeleteAsset(path); log.Add(spec.label + ": removed the old board's mesh " + path); }
                            }
                            Object.DestroyImmediate(old.gameObject);
                        }
                        var sign = Sign(store.transform, spec.sign, place.Value.pos, Quaternion.LookRotation(-f), place.Value.height, spec.ink, spec.board, place.Value.boardW, place.Value.boardH);
                        if (slot >= 0) sign.transform.SetSiblingIndex(slot);
                        // where it ended up, in the kit's own frame (x across the front, y up, z out from the wall), in metres
                        var m = kit.worldToLocalMatrix; var sc = kit.lossyScale;
                        var c = Vector3.Scale(m.MultiplyPoint3x4(sign.transform.position), sc);
                        float half = Convert.ToSingle(meta.D(kit.name)["w"], CultureInfo.InvariantCulture) / 2 * sc.x;
                        float w = place.Value.boardW + 0.1f, h = place.Value.boardH + 0.1f;
                        log.Add(spec.label + ": in " + kit.name + " at " + kit.position.ToString("F1") + ", the front " + (2 * half).ToString("F2") + " m wide; sign " + w.ToString("F2") + " x " + h.ToString("F2") + " m, letters " + place.Value.height.ToString("F2")
                            + " m, its middle " + c.x.ToString("F2") + " m from the middle of the front, " + c.y.ToString("F2") + " m up, " + c.z.ToString("F2") + " m out");
                        log.Add((Mathf.Abs(c.x) + w / 2 <= half ? "PASS " : "FAIL ") + spec.label + ": the sign is within the shopfront (" + (half - Mathf.Abs(c.x) - w / 2).ToString("F2") + " m from its nearer end)");
                    }
                }
                finally { emitDir = keepDir; meshCount = keepCount; }
                bool ok = !log.Any(l => l.StartsWith("FAIL")) && log.Count(l => l.StartsWith("PASS")) == ClosedShops.Length;
                if (ok) { EditorSceneManager.MarkSceneDirty(scene); EditorSceneManager.SaveScene(scene); AssetDatabase.SaveAssets(); }
                log.Add(ok ? "OK" : "NOT SAVED");
            }
            catch (Exception e) { log.Add("EXCEPTION " + e); Debug.LogException(e); }
            File.WriteAllLines("Reports/Sidney/ShopSigns/install.txt", log);
            foreach (var l in log) Debug.Log("SIDNEY_SHOPSIGNS " + l);
            if (Application.isBatchMode) EditorApplication.Exit(log.LastOrDefault() == "OK" ? 0 : 1);
        }
    }
}
