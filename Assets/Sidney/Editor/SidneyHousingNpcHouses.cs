using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using SidneyHarbor.Game;
using Object = UnityEngine.Object;

namespace SidneyHarbor.EditorTools
{
    /// <summary>NPC placeholder houses: the Design Team's two NPC designs ("NPC House Models": Garden Cottage, Harbour
    /// Townhouse; make_buildings.py npc_garden_cottage / npc_harbour_townhouse → Town/Cozy/cozy_npc_0/1.fbx), listed in
    /// Resources/sidney_plots.json "npcTypes".  The installer measures them like the buildable houses (MeasureType: porch,
    /// steps, walls, colliders) and offers each one on every lot where it fits and stands wholly inside the ground (house
    /// and front path) of a house type the lot already offers (those passed the full scene checks: Inside).  A lot whose
    /// town house is a Design Team showcase (a "named" kit that is not an NPC design: House 1-3) gets none and keeps it.
    /// Nothing is placed in the scene: SidHousing stands the planned design on each free lot at runtime (NpcType).
    /// Run by Install and InstallHouseTypes too (they make the plots again), so the offers survive a housing re-install.</summary>
    public static partial class SidneyHousing
    {
        const string NpcReportDir = "Reports/Sidney/NpcHouses";

        /// <summary>NPC houses on the saved scene: measure the designs, offer them per lot, check that no NPC house can
        /// overlap another house, save.  Idempotent.  Then PlayerOnly.</summary>
        [MenuItem("Sidney Harbor/Update 2.0/Install NPC houses")]
        public static void InstallNpcHouses()
        {
            Report.Clear(); Shots.Clear();
            Report.Add("SidneyHousing.InstallNpcHouses " + DateTime.Now.ToString("yyyy-MM-dd HH:mm"));
            var data = (Dictionary<string, object>)SidneyJson.Parse(File.ReadAllText(PlotsPath));
            var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            var housing = Object.FindAnyObjectByType<SidHousing>();
            if (!housing || housing.plots.Count == 0 || housing.types.Count == 0) throw new Exception("SidneyHousing: install housing before the NPC houses.");
            Physics.SyncTransforms();
            int offered = OfferNpcHouses(housing, data, true);
            EditorUtility.SetDirty(housing);
            EditorSceneManager.MarkSceneDirty(scene); EditorSceneManager.SaveScene(scene); AssetDatabase.SaveAssets();
            Directory.CreateDirectory(NpcReportDir);
            File.WriteAllLines(NpcReportDir + "/install.txt", Report);
            foreach (var l in Report) Debug.Log("SIDNEY_NPC " + l);
            if (offered == 0) throw new Exception("SidneyHousing: no lot takes an NPC house (see " + NpcReportDir + "/install.txt)");
        }

        /// <summary>Measure the NPC designs into housing.npcTypes and fill every lot's npcTypes.  Returns the number of lots
        /// that take at least one design.  check: also measure every possible NPC house against its neighbours.</summary>
        static int OfferNpcHouses(SidHousing housing, Dictionary<string, object> data, bool check)
        {
            var entries = (data.L("npcTypes") ?? new List<object>()).OfType<Dictionary<string, object>>().ToList();
            foreach (var d in entries)
                if (SidneyRebuild.RemapToShared("Assets/Sidney/Town/Cozy/" + d.S("prefab") + ".fbx")) Report.Add("npc design " + d.S("id") + ": materials now point at the shared Sidney materials");
            var npc = entries.Select(MeasureType).ToList();
            foreach (var t in npc) t.lots = 1;
            housing.npcTypes = npc;
            var showcases = ShowcaseKits();
            // The game takes the raised garden beds out of the ground meshes when it starts (SidYardClear.ClearBakedBeds): where
            // one lies under or beside an NPC house its ground is measured in the game instead (the beds still stand here).
            List<Bounds> beds = new List<Bounds>();
            try { SidYardClear.ClearBakedBeds(housing.plots, true, beds); }
            catch (Exception e) { Report.Add("raised beds not read (" + e.Message + "): every NPC house's ground is measured in the game"); beds = null; }
            int lots = 0, inGame = 0;
            var count = npc.ToDictionary(t => t.id, t => 0);
            foreach (var plot in housing.plots)
            {
                plot.npcTypes = new List<string>(); plot.npcGround = new List<SidNpcGround>();
                string tag = "  " + plot.id + " " + plot.label + ": ";
                if (!plot.frame || !plot.arrive || !plot.room) { Report.Add(tag + "no NPC house (the lot has no interior: not a lot anyone lives on)"); continue; }
                string kit = plot.existingHouse ? KitName(plot.existingHouse) : null;
                if (kit != null && showcases.Contains(kit)) { Report.Add(tag + "keeps its showcase house " + kit + " (no NPC house)"); continue; }
                var why = new List<string>();
                foreach (var t in npc)
                {
                    if (!plot.Fits(t)) { why.Add(t.id + " does not fit the lot (" + t.Width.ToString("F2") + " x " + (t.BackDepth + t.PorchDepth).ToString("F2") + " m on " + plot.size.x.ToString("F2") + " x " + plot.size.y.ToString("F2") + ")"); continue; }
                    var host = plot.types.Select(id => housing.types.FirstOrDefault(u => u.id == id)).FirstOrDefault(u => u != null && u.lots < 2 && plot.Fits(u) && Inside(plot, t, u));
                    if (host == null) { why.Add(t.id + " stands inside no house the lot offers"); continue; }
                    plot.npcTypes.Add(t.id); count[t.id]++;
                    var ground = SidHouseGrounding.Measure(plot, t);
                    var hb = HouseBox(plot, t, plot.groundY, 1.0f);
                    var area = new Bounds(hb.c, Vector3.zero);
                    for (int k = 0; k < 8; k++) area.Encapsulate(hb.c + hb.q * Vector3.Scale(hb.half, new Vector3((k & 1) == 0 ? -1 : 1, (k & 2) == 0 ? -1 : 1, (k & 4) == 0 ? -1 : 1)));
                    area.size = new Vector3(area.size.x, 100, area.size.z);
                    if (beds != null && !beds.Any(b => { var g = b; g.Expand(new Vector3(1.4f, 2f, 1.4f)); return g.Intersects(area); }))
                        plot.npcGround.Add(new SidNpcGround { type = t.id, support = ground });
                    else { inGame++; why.Add(t.id + " ground measured in the game (a raised bed there goes when the game starts)"); }
                    if (!ground.fits || ground.missing > 0) why.Add(t.id + " ground: " + (ground.fits ? "" : "its steps need more room than the lawn has; ") + ground.missing + " samples without ground");
                }
                if (plot.npcTypes.Count > 0) lots++;
                Report.Add(tag + (plot.npcTypes.Count > 0 ? "NPC " + string.Join("/", plot.npcTypes) : "no NPC house") + (why.Count > 0 ? " (" + string.Join("; ", why) + ")" : ""));
            }
            Report.Add("npc designs " + string.Join(", ", npc.Select(t => t.id + " (" + t.prefab.name + ", " + t.Width.ToString("F2") + " x " + (t.BackDepth + t.PorchDepth).ToString("F2") + " m, on " + count[t.id] + " lots)"))
                + "; " + lots + " of " + housing.plots.Count + " lots take an NPC house (" + inGame + " designs' ground measured in the game); " + housing.plots.Count(p => p.existingHouse && showcases.Contains(KitName(p.existingHouse))) + " showcase lots keep their house");
            if (check) CheckNpcOverlaps(housing);
            return lots;
        }

        /// <summary>Design Team designs that stand on a lot as its town house ("named" kits that are not NPC designs).</summary>
        static HashSet<string> ShowcaseKits()
        {
            var set = new HashSet<string>();
            var meta = (Dictionary<string, object>)SidneyJson.Parse(File.ReadAllText("Assets/Sidney/Resources/sidney_buildings_meta.json"));
            foreach (var kv in meta)
            {
                var m = kv.Value as Dictionary<string, object>;
                if (m != null && m.B("named") && !m.B("npc") && !m.B("venue")) set.Add(kv.Key);
            }
            return set;
        }

        static string KitName(GameObject go)
        {
            var source = PrefabUtility.GetCorrespondingObjectFromSource(go);
            string path = source ? AssetDatabase.GetAssetPath(source) : "";
            if (!string.IsNullOrEmpty(path)) return Path.GetFileNameWithoutExtension(path);
            var n = go.name; int i = n.IndexOf(" (", StringComparison.Ordinal);
            return i > 0 ? n.Substring(0, i) : n;
        }

        /// <summary>Every NPC house that can stand (each lot's design box, both designs where it takes both) against every
        /// other one and against the town houses that stay (showcases, lots without an NPC design, the constrained
        /// backdrop homes), as oriented boxes on the ground (TOWN_RULES BLD-4: no overlap beyond 0.05 m).</summary>
        static void CheckNpcOverlaps(SidHousing housing)
        {
            var boxes = new List<(string what, string lot, Vector2 c, Vector2 half, float yaw)>();
            foreach (var p in housing.plots)
                foreach (var id in p.npcTypes)
                {
                    var t = housing.npcTypes.First(x => x.id == id);
                    var b = HouseBox(p, t, p.groundY, 0f);
                    boxes.Add((id + " on " + p.id, p.id, new Vector2(b.c.x, b.c.z), new Vector2(b.half.x, b.half.z), p.yaw));
                }
            var town = new List<(string what, string lot, Vector2 c, Vector2 half, float yaw)>();
            void Town(GameObject go, string lot)
            {
                if (!go) return;
                var e = SidneyRebuild.LocalExtent(go.transform);
                var c = go.transform.position + go.transform.rotation * e.center;
                town.Add((go.name + (lot != null ? " on " + lot : ""), lot, new Vector2(c.x, c.z), new Vector2(e.extents.x, e.extents.z), go.transform.eulerAngles.y));
            }
            foreach (var p in housing.plots) if (p.npcTypes.Count == 0 && p.existingHouse) Town(p.existingHouse, p.id);
            foreach (var go in housing.neighborhoodBackdropHomes) Town(go, null);
            int npcPairs = 0, townPairs = 0;
            for (int i = 0; i < boxes.Count; i++)
            {
                for (int j = i + 1; j < boxes.Count; j++)
                    if (boxes[i].lot != boxes[j].lot && Overlap(boxes[i], boxes[j]) > 0.05f) { npcPairs++; Report.Add("  OVERLAP " + boxes[i].what + " and " + boxes[j].what + " by " + Overlap(boxes[i], boxes[j]).ToString("F2") + " m"); }
                foreach (var h in town)
                    if (Overlap(boxes[i], h) > 0.05f) { townPairs++; Report.Add("  OVERLAP " + boxes[i].what + " and " + h.what + " by " + Overlap(boxes[i], h).ToString("F2") + " m"); }
            }
            Report.Add("overlap check (BLD-4): " + boxes.Count + " possible NPC houses against each other and " + town.Count + " town houses that stay: "
                + npcPairs + " NPC/NPC and " + townPairs + " NPC/town overlaps beyond 0.05 m");
        }

        /// <summary>How deep two oriented rectangles on the ground overlap (separating axes; 0 or less: apart).</summary>
        static float Overlap((string what, string lot, Vector2 c, Vector2 half, float yaw) a, (string what, string lot, Vector2 c, Vector2 half, float yaw) b)
        {
            Vector2[] Axes(float yaw) { float r = yaw * Mathf.Deg2Rad; return new[] { new Vector2(Mathf.Cos(r), -Mathf.Sin(r)), new Vector2(Mathf.Sin(r), Mathf.Cos(r)) }; }
            var aa = Axes(a.yaw); var ba = Axes(b.yaw);
            float depth = float.MaxValue;
            foreach (var axis in aa.Concat(ba))
            {
                float ra = a.half.x * Mathf.Abs(Vector2.Dot(aa[0], axis)) + a.half.y * Mathf.Abs(Vector2.Dot(aa[1], axis));
                float rb = b.half.x * Mathf.Abs(Vector2.Dot(ba[0], axis)) + b.half.y * Mathf.Abs(Vector2.Dot(ba[1], axis));
                float d = ra + rb - Mathf.Abs(Vector2.Dot(b.c - a.c, axis));
                depth = Mathf.Min(depth, d);
            }
            return depth;
        }
    }
}
