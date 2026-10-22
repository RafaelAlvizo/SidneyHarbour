using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using UnityEngine;
using UnityEditor;
using UnityEditor.SceneManagement;
using SidneyHarbor.Game;
using Object = UnityEngine.Object;

namespace SidneyHarbor.EditorTools
{
    /// <summary>Retire the starter cottage on Bevan Avenue (a new life used to start with it and then gain a second
    /// home on the plot you chose).  Apply removes the cottage from the saved scene - its town chunk, wall and floor
    /// colliders, porch and garden dressing, door marker and mailbox prompt - and makes its lot plot P8 of
    /// Resources/sidney_plots.json, built like every other vacant lot.  The garden beds out back stay as the community
    /// garden.  Idempotent.  Run SidneyTownOverhaul.Navigation afterwards (the lawn becomes walkable), then PlayerOnly.</summary>
    public static class SidneyCottageLot
    {
        const string ScenePath = "Assets/Sidney/Scenes/Sidney.unity";
        const string ReportDir = "Reports/Sidney/CottageLot";
        const string PlotId = "P8";
        // the cottage's walls and porch steps (world xz) and the whole corner lot it stood on
        static readonly Rect Footprint = Rect.MinMaxRect(-117.3f, -106.5f, -106.3f, -91.7f);
        static readonly Rect Lot = Rect.MinMaxRect(-124f, -118f, -99f, -86f);
        static readonly List<string> Report = new List<string>();

        [MenuItem("Sidney Harbor/Update 2.0/Retire the starter cottage")]
        public static void Apply()
        {
            Report.Clear();
            Report.Add("SidneyCottageLot.Apply " + DateTime.Now.ToString("yyyy-MM-dd HH:mm"));
            var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            RemoveCottage();
            Physics.SyncTransforms();
            var plot = SidneyHousing.AddVacantPlot(PlotId);
            Report.Add("plot " + plot.id + " " + plot.label + ": ground " + plot.groundY.ToString("F2") + ", houses " + string.Join("/", plot.types) + ", interior at y " + plot.room.transform.position.y.ToString("F0"));
            RefreshPlotText();
            var cleared = SidneyHousing.ClearFloatingRemnants(Report);
            Report.Add("floating remnants removed: " + cleared + " triangles");
            EditorSceneManager.MarkSceneDirty(scene); EditorSceneManager.SaveScene(scene); AssetDatabase.SaveAssets();
            Directory.CreateDirectory(ReportDir);
            File.WriteAllLines(ReportDir + "/apply.txt", Report);
            foreach (var l in Report) Debug.Log("SIDNEY_COTTAGE_LOT " + l);
        }

        static string Path(Transform t) { var s = t.name; while (t.parent) { t = t.parent; s = t.name + "/" + s; } return s; }
        static bool In(Rect r, Vector3 p) => r.Contains(new Vector2(p.x, p.z));
        static void Remove(GameObject go, string why)
        {
            if (!go) return;
            Report.Add("removed " + Path(go.transform) + " (" + why + ")");
            Object.DestroyImmediate(go);
        }

        static void RemoveCottage()
        {
            var town = GameObject.Find("Sidney (town)"); var game = GameObject.Find("Sidney Game");
            if (!town || !game) throw new Exception("SidneyCottageLot: the scene has no town or game root.");
            Remove(town.transform.Find("Town chunks/Sidney_Home")?.gameObject, "the cottage's walls, floor and roof");
            // the layout's boxes for its walls, floor, porch, railings and steps
            var colliders = town.transform.Find("Colliders");
            if (colliders)
                foreach (var go in colliders.GetComponentsInChildren<BoxCollider>(true).Select(c => c.gameObject).Distinct().ToList())
                {
                    var cols = go.GetComponents<Collider>();
                    if (cols.Length > 0 && cols.All(c => In(Footprint, c.bounds.center) && c.bounds.max.y < 4.5f)) Remove(go, "cottage collider " + cols[0].bounds.center.ToString("F2"));
                }
            // porch furniture, lanterns, pictures, pendants and front-garden dressing; children elsewhere are kept
            var lived = game.transform.Find("Lived-in pass");
            var polish = lived ? lived.Find("Cottage polish") : null;
            if (polish)
            {
                foreach (var c in polish.Cast<Transform>().ToList())
                    if (In(Lot, c.position) || c.GetComponentsInChildren<Renderer>(true).Any(r => In(Lot, r.bounds.center))) Remove(c.gameObject, "cottage dressing");
                    else Report.Add("kept " + Path(c) + " @" + c.position.ToString("F1") + " (not on the lot)");
                if (polish.childCount == 0) Remove(polish.gameObject, "empty");
            }
            Remove(lived ? lived.Find("Your cottage (marker)")?.gameObject : null, "the cottage's door badge and store");
            var mailbox = game.transform.Find("Interactables/Mailbox");
            var mailIt = mailbox ? mailbox.GetComponent<SidInteractable>() : null;
            if (mailIt && mailIt.kind == SidKind.Mailbox && In(Lot, mailbox.position)) Remove(mailbox.gameObject, "the cottage's mailbox prompt; a house on the lot reuses the post");
            // the flower borders along the cottage front would cut across the new lot's fence and path
            var props = town.transform.Find("Props");
            if (props)
                foreach (Transform t in props.Cast<Transform>().ToList())
                    if (t.name.StartsWith("flowerbed_long", StringComparison.Ordinal) && Mathf.Abs(t.position.z + 91.9f) < 0.6f && t.position.x > -120f && t.position.x < -104f)
                        Remove(t.gameObject, "cottage front border");
        }

        /// <summary>Labels and blurbs are copied into the scene at install time: keep them in step with the json.</summary>
        static void RefreshPlotText()
        {
            var housing = Object.FindAnyObjectByType<SidHousing>();
            var data = (Dictionary<string, object>)SidneyJson.Parse(File.ReadAllText("Assets/Sidney/Resources/sidney_plots.json"));
            foreach (var pd in data.L("plots").Cast<Dictionary<string, object>>())
            {
                var p = housing.Plot(pd.S("id")); if (p == null) continue;
                if (p.label != pd.S("label") || p.blurb != pd.S("blurb")) { p.label = pd.S("label"); p.blurb = pd.S("blurb"); Report.Add("plot text refreshed: " + p.id); }
            }
            EditorUtility.SetDirty(housing);
        }

        /// <summary>Views of lots as a new life sees them (every lot's house hidden), low from the pavement and from
        /// above, into Reports/Sidney/CottageLot/lots/&lt;-sidneyShotsTag&gt;-*.png.  Never saves the scene.</summary>
        public static void Shots()
        {
            EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            var cam = Camera.main ? Camera.main : Object.FindAnyObjectByType<Camera>();
            SidneyLook.Setup(cam); cam.nearClipPlane = 0.2f;
            string tag = SidSave.Arg("-sidneyShotsTag") ?? "now";
            Directory.CreateDirectory("Reports/Sidney/CottageLot/lots");
            var hs = Object.FindAnyObjectByType<SidHousing>();
            var hidden = SidneyHousing.PrepareNavBake();
            foreach (var id in new[] { "R_-14820_-9548", "R_-25180_-17518", "R_-8310_19100", PlotId })
            {
                var p = hs.Plot(id); if (p == null) continue;
                foreach (var (name, pos, look) in new[] {
                    ("low", p.World(0, p.size.y / 2 - 1f, p.groundY + 1.4f), p.World(0, -3f, p.groundY + 3.6f)),
                    ("high", p.World(-7f, p.size.y / 2 + 10f, p.groundY + 7f), p.World(0, 0, p.groundY + 1.5f)) })
                {
                    SidneyLook.SetTime(13, pos);
                    SidneyPipelineTest.Shot(cam, pos, look, "CottageLot/lots/" + tag + "-" + id + "-" + name + ".png", 60, 1280, 720);
                }
            }
            SidneyHousing.RestoreNavBake(hidden);
            // and with the town's houses standing (a populated neighbourhood)
            foreach (var id in new[] { "R_-14820_-9548", "R_-25180_-17518" })
            {
                var p = hs.Plot(id); if (p == null) continue;
                var pos = p.World(-7f, p.size.y / 2 + 10f, p.groundY + 7f);
                SidneyLook.SetTime(13, pos);
                SidneyPipelineTest.Shot(cam, pos, p.World(0, 0, p.groundY + 3f), "CottageLot/lots/" + tag + "-" + id + "-house.png", 60, 1280, 720);
            }
        }

        /// <summary>A text dump of the plots and everything on the corner lot (Reports/Sidney/CottageLot/inspect.txt).</summary>
        public static void Inspect()
        {
            EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            Directory.CreateDirectory(ReportDir);
            var rows = new List<string>();
            var hs = Object.FindAnyObjectByType<SidHousing>();
            rows.Add("plots " + hs.plots.Count + " types " + hs.types.Count + " starter " + hs.starter.Count);
            foreach (var p in hs.plots.OrderBy(p => Vector2.Distance(p.center, new Vector2(-111.8f, -100.7f))).Take(8))
                rows.Add("plot " + p.id + " " + p.label + " c=" + p.center.ToString("F2") + " s=" + p.size.ToString("F2") + " yaw=" + p.yaw + " g=" + p.groundY.ToString("F2")
                    + " types=" + string.Join("/", p.types) + " existing=" + (p.existingHouse ? Path(p.existingHouse.transform) : "-")
                    + " nOnly=" + p.neighborhoodOnly + " room=" + (p.room ? Path(p.room.transform) + "@" + p.room.transform.position.ToString("F1") : "-"));
            var area = new Bounds(new Vector3(-111.5f, 5, -102), new Vector3(25, 20, 32));
            foreach (var t in Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                var r = t.GetComponent<Renderer>(); var c = t.GetComponent<Collider>();
                Bounds b;
                if (r) b = r.bounds; else if (c) b = c.bounds; else if (t.GetComponent<SidInteractable>() || t.GetComponent<SidStore>()) b = new Bounds(t.position, Vector3.zero); else continue;
                if (!area.Intersects(b) || b.size.x > 60 || b.size.z > 60) continue;
                rows.Add((t.gameObject.activeInHierarchy ? "" : "(off) ") + Path(t) + " b=" + b.center.ToString("F2") + " s=" + b.size.ToString("F2")
                    + (r ? " R" : "") + (c ? " C:" + c.GetType().Name + (c.isTrigger ? "T" : "") : ""));
            }
            foreach (var it in Object.FindObjectsByType<SidInteractable>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (it.kind == SidKind.Mailbox || (it.id ?? "").StartsWith("home"))
                    rows.Add("interactable " + it.kind + " " + it.id + " " + Path(it.transform) + " @" + it.transform.position.ToString("F1"));
            foreach (var st in Object.FindObjectsByType<SidStore>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (st.kind == SidStore.Kind.Home) rows.Add("store " + st.id + " " + Path(st.transform));
            // what is left in the air over each lot once its own house and yard are hidden (as a new life sees it)
            var hidden = SidneyHousing.PrepareNavBake();
            Physics.SyncTransforms();
            var renderers = Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None);
            foreach (var p in hs.plots)
            {
                foreach (var r in renderers)
                {
                    if (!r || !r.enabled || r is ParticleSystemRenderer) continue;
                    var b = r.bounds;
                    if (b.size.x > 30 || b.size.z > 30 || b.min.y < p.groundY + 1.2f || !p.Contains(b.center, 0.5f)) continue;
                    if (r.GetComponentInParent<SidFoliage>() || r.name.ToLowerInvariant().Contains("tree")) continue;
                    rows.Add("floating " + p.id + " " + Path(r.transform) + " b=" + b.center.ToString("F2") + " s=" + b.size.ToString("F2") + " mats=" + string.Join(",", r.sharedMaterials.Select(m => m ? m.name : "-")));
                }
            }
            // merged meshes (town chunks, boundaries): triangles over a lot, entirely in the air
            foreach (var mf in Object.FindObjectsByType<MeshFilter>(FindObjectsSortMode.None))
            {
                var mr = mf.GetComponent<MeshRenderer>(); var mesh = mf.sharedMesh;
                if (!mr || !mr.enabled || !mesh || !mesh.isReadable || (mr.bounds.size.x <= 30 && mr.bounds.size.z <= 30)) continue;
                var v = mesh.vertices; var m = mf.transform.localToWorldMatrix;
                for (int sub = 0; sub < mesh.subMeshCount; sub++)
                {
                    var tri = mesh.GetTriangles(sub);
                    foreach (var p in hs.plots)
                    {
                        if (!mr.bounds.Intersects(new Bounds(new Vector3(p.center.x, 5, p.center.y), new Vector3(16, 12, 16)))) continue;
                        int n = 0; var tb = new Bounds();
                        for (int t = 0; t < tri.Length; t += 3)
                        {
                            Vector3 a = m.MultiplyPoint3x4(v[tri[t]]), b = m.MultiplyPoint3x4(v[tri[t + 1]]), c = m.MultiplyPoint3x4(v[tri[t + 2]]);
                            if (Mathf.Min(a.y, Mathf.Min(b.y, c.y)) < p.groundY + 1.2f) continue;
                            var mid = (a + b + c) / 3;
                            if (!p.Contains(mid, 0.3f)) continue;
                            if (n++ == 0) tb = new Bounds(mid, Vector3.zero); else tb.Encapsulate(mid);
                        }
                        if (n > 0) rows.Add("floating-tris " + p.id + " " + Path(mf.transform) + " sub " + sub + " (" + (sub < mr.sharedMaterials.Length && mr.sharedMaterials[sub] ? mr.sharedMaterials[sub].name : "-") + ") n=" + n + " b=" + tb.center.ToString("F2") + " s=" + tb.size.ToString("F2"));
                    }
                }
            }
            SidneyHousing.RestoreNavBake(hidden);
            File.WriteAllLines(ReportDir + "/inspect.txt", rows);
        }
    }
}
